using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Movement;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 副本流程的惰性宿主服务：每帧把 <see cref="DutyFlowWorldSensor"/> 的世界状态交给 <see cref="DutyCycleOrchestrator"/>，
/// 并把得到的移动意图发布给统一运动仲裁。自身不扫描队伍与敌人，也不直接调用任何移动接口。
/// </summary>
[Service]
public sealed class DutyFlowService : IFrameworkUpdate, IMacroMovementSource, IDisposable
{
    private const int MaxNearbyBuffer = 256;
    // 主城里事件 NPC 密集且不按距离排序，容量过小会漏掉修理 NPC。
    private const int MaxInteractables = 128;
    private const float InteractableScanRangeYalms = 60f;
    private const float CutsceneSkipIntervalSec = 1f;
    private const float RepairCloseTimeoutSec = 5f;
    private const float RepairCloseIntervalSec = 0.5f;

    private readonly Configuration _configuration;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly DutyFlowCatalog _catalog;
    private readonly DutyFlowEngine _flowEngine;
    private readonly DutyCycleOrchestrator _cycle;
    private readonly StuckWatchdog _watchdog;
    private readonly DutyFlowWorldSensor _world;
    private readonly IMemApiDuty _duty;
    private readonly IMemApiDutyControl _dutyControl;
    private readonly IMemApiAura _auras;
    private readonly IMemApiWorldInteraction _worldInteraction;
    private readonly IMemApiNpcRepair _npcRepair;
    private readonly IMemApiEventDialog _dialog;
    private readonly IClock _clock;

    private readonly DutyFlowActor[] _nearbyBuffer = new DutyFlowActor[MaxNearbyBuffer];
    private readonly WorldInteractableSnapshot[] _interactScratch = new WorldInteractableSnapshot[MaxInteractables];

    private bool _running;
    private DutyFoodIssue _loggedFoodIssue;
    private bool _skipCutscenes;
    private float _nextCutsceneSkipSec;
    private float _repairCloseDeadlineSec = float.NegativeInfinity;
    private float _nextRepairCloseSec;
    private bool _disposed;

    /// <summary>构造副本流程宿主服务。</summary>
    public DutyFlowService(
        Configuration configuration,
        DutyFlowCatalog catalog,
        DutyFlowEngine flowEngine,
        DutyCycleOrchestrator cycle,
        StuckWatchdog watchdog,
        DutyFlowWorldSensor world,
        IMemApiDuty duty,
        IMemApiDutyControl dutyControl,
        IMemApiAura auras,
        IMemApiWorldInteraction worldInteraction,
        IMemApiNpcRepair npcRepair,
        IMemApiEventDialog dialog,
        IClock clock,
        RuntimePathLayout? pathLayout = null)
    {
        _configuration = configuration;
        _catalog = catalog;
        _flowEngine = flowEngine;
        _cycle = cycle;
        _watchdog = watchdog;
        _world = world;
        _duty = duty;
        _dutyControl = dutyControl;
        _auras = auras;
        _worldInteraction = worldInteraction;
        _npcRepair = npcRepair;
        _dialog = dialog;
        _clock = clock;
        _pathLayout = pathLayout;

        // 自动排本只能由用户当次开启：上次退出时仍在运行的状态不跨重启恢复。
        _configuration.DutyFlow.Enabled = false;
    }

    /// <inheritdoc />
    public int Priority => UpdatePriorities.DutyFlowFrameUpdate;

    /// <inheritdoc />
    public MacroMovementRequest LatestMacroRequest { get; private set; } = MacroMovementRequest.None;

    /// <summary>当前循环状态。</summary>
    public DutyCycleState CycleState => _cycle.State;

    /// <summary>最近一次错误详情，无错误时为空串。</summary>
    public string ErrorDetail => _cycle.ErrorDetail;

    /// <summary>本轮排本前没有吃上食物的原因。</summary>
    public DutyFoodIssue FoodIssue => _cycle.FoodIssue;

    /// <summary>本次启动后已完成的次数。</summary>
    public int CompletedRuns => _cycle.CompletedRuns;

    /// <summary>当前流程节点下标。</summary>
    public int CurrentNodeIndex => _flowEngine.CurrentNodeIndex;

    /// <summary>当前流程节点总数。</summary>
    public int TotalNodes => _flowEngine.TotalNodes;

    /// <summary>读取流程数据并开始循环。</summary>
    public void StartCycle()
    {
        _configuration.DutyFlow.Enabled = true;
        LoadCatalog();
        var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
        _skipCutscenes = runPlan.AutoSkipCutscene;
        _watchdog.Config = StuckWatchdogConfig.Default with { AbortAfterSec = runPlan.StuckAbortTimeoutSec };
        _repairCloseDeadlineSec = float.NegativeInfinity;
        _cycle.Start(BuildCyclePlan(runPlan), _clock.ElapsedMs / 1000f);
        _running = true;
    }

    /// <summary>停止循环，取消排本，并释放流程数据与移动意图。</summary>
    public void StopCycle()
    {
        _configuration.DutyFlow.Enabled = false;
        _running = false;
        LatestMacroRequest = MacroMovementRequest.None;
        // 修理窗口要逐层关闭，停止后再用几帧关完，否则角色会一直停在占用状态。
        if (_cycle.IsNpcRepairWindowInUse)
        {
            _repairCloseDeadlineSec = _clock.ElapsedMs / 1000f + RepairCloseTimeoutSec;
            _nextRepairCloseSec = 0f;
        }

        _cycle.Stop();
        _dutyControl.RestoreQueueOptions();
        _catalog.Clear();
    }

    /// <inheritdoc />
    public void OnFrameworkUpdate()
    {
        LatestMacroRequest = MacroMovementRequest.None;
        if (_disposed)
            return;

        if (!_configuration.DutyFlow.Enabled || _configuration.ShouldDisableInPvp(_duty.IsPvP()))
        {
            if (_running)
                StopCycle();
            CloseRepairWindowAfterStop();
            return;
        }

        if (!_running)
            StartCycle();

        var nowSec = _clock.ElapsedMs / 1000f;
        var inCutscene = _dutyControl.IsInCutscene();
        if (inCutscene && _skipCutscenes && nowSec >= _nextCutsceneSkipSec)
        {
            _nextCutsceneSkipSec = nowSec + CutsceneSkipIntervalSec;
            _dutyControl.TrySkipCutscene();
        }

        if (!_world.TryTakeFrame(out var world))
            return;

        var flowCtx = new DutyFlowContext
        {
            NowSec = nowSec,
            TerritoryId = world.TerritoryId,
            InDuty = world.InDuty,
            InCombat = world.InCombat,
            IsDead = world.IsDead,
            IsBetweenAreas = _auras.IsBetweenAreas(),
            IsCutscene = inCutscene,
            IsDutyStarted = world.IsDutyStarted,
            IsDutyOver = world.IsDutyOver,
            IsPlayerBusy = world.IsCasting || _auras.IsPlayerOccupied(),
            IsYesNoOpen = world.InDuty && _dialog.IsOpen(),
            IsRevivePromptOpen = _dutyControl.IsRevivePromptOpen(),
            PlayerRole = world.PlayerRole,
            PlayerGameObjectId = world.PlayerId,
            PlayerPosition = world.PlayerPosition,
            PartyActors = _world.Party,
            NearbyActors = _nearbyBuffer.AsMemory(0, CollectNearbyActors())
        };

        var step = _cycle.Tick(new DutyCycleContext
        {
            PlayerLevel = world.PlayerLevel,
            FlowContext = flowCtx,
            Consumables = new DutyConsumableSnapshot(
                HasFoodBuff: world.FoodRemainingSec is not null,
                FoodRemainingSec: world.FoodRemainingSec ?? 0f,
                HasSpiritbondBuff: false,
                HasCompanyExpBuff: false),
            IsDutyPanelOpen = true
        });

        if (_cycle.FoodIssue != _loggedFoodIssue)
        {
            _loggedFoodIssue = _cycle.FoodIssue;
            if (_loggedFoodIssue != DutyFoodIssue.None)
                CoreLogger.Warning($"DutyFlow continues without food: {_loggedFoodIssue}");
        }

        if (step.State is DutyCycleState.Finished or DutyCycleState.Error)
        {
            FinishCycle(in step);
            return;
        }

        LatestMacroRequest = ToMacroRequest(step.MoveRequest);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_running)
            StopCycle();
    }

    private void CloseRepairWindowAfterStop()
    {
        if (float.IsNegativeInfinity(_repairCloseDeadlineSec))
            return;

        var nowSec = _clock.ElapsedMs / 1000f;
        if (nowSec < _nextRepairCloseSec)
            return;

        _nextRepairCloseSec = nowSec + RepairCloseIntervalSec;
        if (_npcRepair.TryClose() || nowSec >= _repairCloseDeadlineSec)
            _repairCloseDeadlineSec = float.NegativeInfinity;
    }

    /// <summary>循环自行结束时关闭开关但保留最终状态与错误，供界面说明停止原因。</summary>
    private void FinishCycle(in DutyCycleStepResult step)
    {
        _configuration.DutyFlow.Enabled = false;
        _running = false;
        _flowEngine.Stop();
        _dutyControl.RestoreQueueOptions();
        _catalog.Clear();
        if (step.State == DutyCycleState.Error)
            CoreLogger.Warning($"DutyFlow stopped: {step.ErrorDetail}");
        else
            CoreLogger.Info($"DutyFlow finished: runs={step.CompletedRuns}");
    }

    private void LoadCatalog()
    {
        var flowsDir = ResolveFlowsDirectory();
        if (string.IsNullOrWhiteSpace(flowsDir) || !Directory.Exists(flowsDir))
        {
            _catalog.Clear();
            CoreLogger.Warning($"DutyFlow data directory not found: {flowsDir}");
            return;
        }

        _catalog.LoadFromDirectory(flowsDir);
        foreach (var error in _catalog.LastErrors)
            CoreLogger.Warning($"DutyFlow data rejected: {error.FilePath}: {error.Message}");
    }

    private string? ResolveFlowsDirectory()
    {
        var custom = _configuration.DutyFlow.CustomFlowsDirectory;
        if (!string.IsNullOrWhiteSpace(custom))
            return custom.Trim();

        var dutiesDir = EncounterHost.ResolveDutiesDirectory(_pathLayout, _configuration.Mechanics.CustomDutiesDirectory);
        return string.IsNullOrWhiteSpace(dutiesDir) ? null : Path.Combine(dutiesDir, "flows");
    }

    /// <summary>合并帧内敌人与附近可交互物件；战斗帧不含门、钥匙等物件，因此物件仍从交互接口读取。</summary>
    private int CollectNearbyActors()
    {
        var enemies = _world.Enemies;
        enemies.CopyTo(_nearbyBuffer);
        var count = enemies.Length;

        var interactCount = _worldInteraction.CopyInteractables(_interactScratch, InteractableScanRangeYalms);
        for (var i = 0; i < interactCount && count < _nearbyBuffer.Length; i++)
        {
            ref readonly var item = ref _interactScratch[i];
            _nearbyBuffer[count++] = new DutyFlowActor
            {
                GameObjectId = item.EntityId,
                DataId = item.DataId,
                Kind = item.Kind switch
                {
                    WorldInteractableKind.Treasure => DutyFlowActorKind.Chest,
                    WorldInteractableKind.EventNpc => DutyFlowActorKind.Npc,
                    WorldInteractableKind.AreaExit => DutyFlowActorKind.Shortcut,
                    _ => DutyFlowActorKind.Interactable
                },
                Position = item.PositionYalms,
                IsInteractable = item.IsInteractable,
                IsRepairNpc = item.Kind == WorldInteractableKind.EventNpc && _npcRepair.IsRepairNpc(item.DataId)
            };
        }

        return count;
    }

    private static MacroMovementRequest ToMacroRequest(in DutyFlowMoveRequest move) =>
        move.IsActive
            ? new MacroMovementRequest(
                IsActive: true,
                Destination3D: move.TargetPosition,
                StopDistanceYalms: move.StopDistanceYalms,
                ForceReplan: move.ShouldReplan,
                ShouldJump: move.ShouldJump,
                DeflectDirection3D: new Vector3(move.DeflectDirectionXZ.X, 0f, move.DeflectDirectionXZ.Y))
            : MacroMovementRequest.None;

    private static DutyCyclePlan BuildCyclePlan(DutyRunPlan runPlan)
    {
        var cyclePlan = new DutyCyclePlan
        {
            EntryMode = runPlan.EntryMode,
            TargetRunCount = runPlan.TargetRunCount,
            ExitDutyDelaySec = runPlan.ExitDutyDelaySec,
            RosterStrategy = runPlan.RosterStrategy,
            LootRule = runPlan.LootRule,
            QueueOptions = new DutyQueueOptions
            {
                Unsynced = runPlan.UnrestrictedParty,
                MinimumItemLevel = runPlan.MinimalItemLevel,
                NoEcho = runPlan.SilenceEcho,
                LevelSync = runPlan.LevelSync
            },
            PrepOptions = new DutyPrepOptions
            {
                AutoEquipRecommendedGear = runPlan.AutoEquipRecommendedGear,
                RepairMode = runPlan.RepairMode,
                RepairThresholdPercent = runPlan.RepairThresholdPercent,
                RepairNpcSearchRangeYalms = runPlan.NpcRepairSearchRangeYalms,
                AutoExtractMateria = runPlan.AutoExtractMateria,
                FoodItemId = runPlan.FoodItemId,
                FoodRefreshRemainingSec = runPlan.FoodRefreshRemainingSec
            }
        };

        for (var i = 0; i < runPlan.FixedTrustMemberIds.Count; i++)
            cyclePlan.FixedTrustMemberIds.Add(runPlan.FixedTrustMemberIds[i]);

        for (var i = 0; i < runPlan.LevelBandRules.Count; i++)
        {
            var r = runPlan.LevelBandRules[i];
            cyclePlan.LevelBandRules.Add(new DutyLevelBandRule
            {
                MinLevel = r.MinLevel,
                MaxLevel = r.MaxLevel,
                TerritoryId = r.TerritoryId,
                ContentFinderConditionId = r.ContentFinderConditionId,
                DutyKey = r.DutyKey
            });
        }

        return cyclePlan;
    }
}
