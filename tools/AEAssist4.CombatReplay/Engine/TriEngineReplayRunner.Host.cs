using System.Numerics;
using AEAssist4.ContentPacks;
using AEAssist4.CombatReplay.Waymarks;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>Binds the simulated host, rotation and timeline for one replay.</summary>
public sealed partial class TriEngineReplayRunner
{
    private sealed partial class ReplaySession
    {
        private IMemApiData _actionData = null!;
        private MockMemApiMovement? _mockMovement;
        private string _canonicalDutyKey = null!;
        private MechanicsCoordinator _coordinator = null!;
        private EncounterHost _encounterHost = null!;
        private CombatRoutineService _combatService = null!;
        private MechanicsWorldHintsChannel _hintsChannel = null!;
        private EncounterMechanicSink? _perceptionSink;
        private bool _acrLoaded;
        private string? _loadedRotationId;
        private CombatTimelineService _combatTimelineService = null!;
        private bool _timelineLoaded;
        private bool _timelineScriptLoaded;
        private bool _timelineScriptTripped;
        private bool _timelineStaged;
        private bool _isEncounterOnly;

        private void BindHost()
        {
            // 填充真实/离线动作几何表到 DI 的 MockMemApiData。
            _actionData = App.Resolve<IMemApiData>();
            if (_actionData is MockMemApiData mockData)
            {
                if (_dutyCatalog.Count > 0)
                    ReplayActionGeometryFactory.PopulateFromCatalog(mockData, _dutyCatalog, _timeline.TerritoryId);
                ReplayActionGeometryFactory.PopulateFromLuminaSqpack(mockData, _options.LuminaSqpackPath);
            }

            // 同步停步冲刷延迟到单一运动所有者 MockMemApiMovement。
            _mockMovement = App.Resolve<IMemApiMovement>() as MockMemApiMovement;
            if (_mockMovement is not null)
                _mockMovement.StopLagMs = _effectiveStopFlushFrames > 0 ? _effectiveStopFlushFrames * _stepMs : 0L;

            // 注入可选场地标点。
            if (App.Resolve<IMemApiFieldMarkers>() is MockMemApiFieldMarkers mockMarkers)
            {
                if (_hasActiveWaymarks)
                    mockMarkers.Load(_tape.Waymarks!.ToFieldMarkerStates());
                else
                    mockMarkers.ClearAll();
            }

            // 配置单一宿主 DI 的 Mechanics 模块（绝不再 new 第二份竞争实例）。
            var config = App.Resolve<Configuration>();
            config.Probe.Enabled = false;
            config.Mechanics.Enabled = _options.EnableTrust;
            config.Mechanics.ControlMovement = _options.EnableTrust;
            config.Mechanics.AutoApproachTargetInCombat = _options.AutoApproachTargetInCombat;
            config.Mechanics.EnableTimelineChoreography = _options.EnableTimelineChoreography;
            config.Mechanics.AsyncSolverEnabled = _options.AsyncSolverEnabled;
            config.Mechanics.Radar.Enabled = _options.EnableTrust; // Replay reads merged hazards from the radar snapshot.
            config.Mechanics.Coop.ForceHumanPartyMode = true;
            if (_options.MobilityPolicy is { } mobPolicy)
                config.Mechanics.MobilityPolicy = mobPolicy;
            if (_options.EnableDutyFlowApproach)
            {
                // 启动并立即暂停 DutyFlow 周期：既保持 DutyFlow.Enabled=true 供 CombatObjectiveBuilder 贴近攻击环，
                // 又让 DutyFlowService 每帧在 IsPaused 处 O(1) 早退，避免反复调用 StartCycle/LoadCatalog。
                var dutyFlow = App.Resolve<AEAssist4.DutyFlow.DutyFlowService>();
                dutyFlow.StartCycle();
                dutyFlow.PauseCycle();
                config.DutyFlow.Enabled = true;
                config.DutyFlow.EnableNonBossCombatMovement = true;
            }
            config.Mechanics.CustomDutiesDirectory = _effectiveDutiesDir ?? string.Empty;
            config.Mechanics.ActiveStrategyProfileId = NormalizeGlobalStrategyId(_effectivePresetId);
            _canonicalDutyKey = _timeline.TerritoryId != 0u
                && _dutyCatalog.TryGetByTerritoryId(_timeline.TerritoryId, out var matchedBundle)
                && !string.IsNullOrWhiteSpace(matchedBundle.DutyKey)
                ? matchedBundle.DutyKey
                : _resolvedModuleKey;
            if (_effectiveSelection is not null && !string.IsNullOrWhiteSpace(_canonicalDutyKey))
            {
                config.Mechanics.EncounterStrategies[_canonicalDutyKey] = CloneSelection(_effectiveSelection);
                if (!string.IsNullOrWhiteSpace(_resolvedModuleKey)
                    && !string.Equals(_resolvedModuleKey, _canonicalDutyKey, StringComparison.OrdinalIgnoreCase))
                {
                    config.Mechanics.EncounterStrategies[_resolvedModuleKey] = CloneSelection(_effectiveSelection);
                }
            }

            _coordinator = App.Resolve<MechanicsCoordinator>();
            _encounterHost = App.Resolve<EncounterHost>();
            _combatService = App.Resolve<CombatRoutineService>();
            _hintsChannel = App.Resolve<MechanicsWorldHintsChannel>();
            _perceptionSink = ResolvePerceptionSink(_coordinator.Perception);

            // 无条件锁定本机及 7 名队友的 8 人显式站位映射（即使 --no-acr 或未加载 ACR 也不发生槽位串位）。
            _combatService.PartyPositionOverride = _subPos;
            var partyOverrides = _coordinator.Perception.PartyPositionOverrides;
            partyOverrides.Clear();
            if (_subPos != PartyPosition.None)
                partyOverrides.ExplicitRosterByEntityId[_selfObjectId] = _subPos;
            foreach (var ally in _allyTracks)
            {
                if (ally.PartyPosition != PartyPosition.None)
                    partyOverrides.ExplicitRosterByEntityId[ally.ObjectId] = ally.PartyPosition;
            }
            _encounterHost.SetPartyPositionOverrides(partyOverrides);
        }

        private void LoadRotation()
        {
            // 可选加载真实 ACR 包（支持用户外部 ACR 目录叠加内置只读 ACR 目录，用户同名包优先）。
            _acrLoaded = false;
            _loadedRotationId = null;
            var hasUserAcr = !string.IsNullOrWhiteSpace(_options.AcrDirectory) && Directory.Exists(_options.AcrDirectory);
            var hasBundledAcr = !string.IsNullOrWhiteSpace(_options.BundledAcrDirectory) && Directory.Exists(_options.BundledAcrDirectory);
            if (_options.EnableAcr && (hasUserAcr || hasBundledAcr))
            {
                var manager = App.Resolve<RotationManager>();
                if (hasUserAcr)
                    manager.SetAcrRootDirectories(_options.AcrDirectory!, hasBundledAcr ? _options.BundledAcrDirectory : null);
                else
                    manager.SetAcrRootDirectory(_options.BundledAcrDirectory!);
                manager.ReloadAll();

                var candidates = manager.Snapshot.LoadedRotations;
                var picked = candidates.FirstOrDefault(r =>
                    !string.IsNullOrWhiteSpace(_options.RotationId)
                    && string.Equals(r.Identity.RotationId.Value, _options.RotationId, StringComparison.OrdinalIgnoreCase))
                    ?? candidates.FirstOrDefault(r => r.SupportedJobs.Contains(_subJob));

                if (picked is not null && manager.SelectRotationByKey(picked.Key))
                {
                    _acrLoaded = true;
                    _loadedRotationId = picked.Identity.RotationId.Value;
                    _combatService.IsEnabled = true;
                    _combatService.IsBurstEnabled = true;
                    _combatService.IsAoeEnabled = true;
                }
            }
        }

        private void LoadTimeline()
        {
            // 先按 EncounterTimelineLoader 真实目录规范落盘并激活会话级回放时间轴覆写，
            // 再执行 PrewarmTerritoryForReplay，避免 SnapshotChanged 在预热后触发内容包刷新而清空已编译副本脚本。
            _combatTimelineService = App.Resolve<CombatTimelineService>();
            _timelineLoaded = false;
            _timelineScriptLoaded = false;
            _timelineScriptTripped = false;
            _timelineStaged = false;
            _isEncounterOnly = string.IsNullOrWhiteSpace(_options.JobTimelineJson);
            var effectiveEncounterTimeline = _options.EncounterTimelineJson;
            if (string.IsNullOrWhiteSpace(effectiveEncounterTimeline)
                && (_options.EnableTimeline || _options.EnableTrust)
                && _timeline.TerritoryId != 0u)
            {
                effectiveEncounterTimeline = ResolveAutoEncounterTimelinePath(_timeline.TerritoryId);
            }

            var shouldStageTimeline = (_options.EnableTimeline && (!_isEncounterOnly || !string.IsNullOrWhiteSpace(effectiveEncounterTimeline)))
                || (_options.EnableTrust && _isEncounterOnly && !string.IsNullOrWhiteSpace(effectiveEncounterTimeline));
            if (shouldStageTimeline)
            {
                _timelineStaged = TryStageAndActivateTimeline(
                    _tempConfigDir,
                    _timeline.TerritoryId,
                    _loadedRotationId ?? "replay",
                    effectiveEncounterTimeline,
                    _options.JobTimelineJson,
                    App.Resolve<EncounterTimelineLoader>(),
                    App.Resolve<IContentPackRuntime>(),
                    _combatService);
                if (!_timelineStaged)
                    Console.Error.WriteLine($"[CombatReplay] Warning: TryStageAndActivateTimeline returned false for territory={_timeline.TerritoryId}, acrId='{_loadedRotationId ?? "replay"}'.");
            }

            // 可选预热副本机制脚本（离线回放同步等待编译完成，确保首帧即激活 FruEncounterScript 等自定义脚本）。
            if (_options.EnableTrust)
            {
                var prewarmed = _timeline.TerritoryId != 0
                    && _encounterHost.PrewarmTerritoryForReplay(_timeline.TerritoryId, TimeSpan.FromSeconds(15));
                if (!prewarmed)
                {
                    var actorDataIds = _timeline.Actors
                        .Where(a => a.Kind != ReplayEntityKind.Player && a.DataId != 0u)
                        .Select(a => a.DataId)
                        .Distinct()
                        .ToArray();
                    if (_encounterHost.TryFindOverworldEntryForReplay(actorDataIds, out var owEntryKey))
                        _ = _encounterHost.PrewarmOverworldForReplay(owEntryKey, TimeSpan.FromSeconds(15));
                }
            }
        }
    }

    private static DutyStrategySelection? ResolveStrategySelection(TriEngineReplayOptions options)
    {
        if (options.StrategySelection is not null)
            return CloneSelection(options.StrategySelection);
        if (!string.IsNullOrWhiteSpace(options.StrategyPresetId))
            return new DutyStrategySelection { StrategyId = options.StrategyPresetId.Trim() };
        return null;
    }

    private static DutyStrategySelection CloneSelection(DutyStrategySelection src) => new()
    {
        StrategyId = src.StrategyId,
        OptionOverrides = src.OptionOverrides is not null
            ? new Dictionary<string, string>(src.OptionOverrides, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
    };

    private static string NormalizeGlobalStrategyId(string presetId) => presetId.ToLowerInvariant() switch
    {
        "moogle" or "cn" or "cnpug" or "cn-pug" or "guozhi" or "guozi" => MechanicsSettings.StrategyProfileMoogle,
        "wild" or "wildunified" => MechanicsSettings.StrategyProfileWildUnified,
        "naur" or "na" or "eu" or "napf" => MechanicsSettings.StrategyProfileNaPf,
        _ => MechanicsSettings.StrategyProfileGame8,
    };

    private sealed class TriReplayHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> EmptyKeys = [];

        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(
                IsFocused: true,
                IsTyping: false,
                IsPaused: isPaused,
                InCombat: inCombat,
                PressedKeys: EmptyKeys,
                Control: false,
                Shift: false,
                Alt: false);
    }

    private static EncounterMechanicSink? ResolvePerceptionSink(EncounterPerceptionPipeline perception) =>
        PerceptionSinkProperty?.GetValue(perception) as EncounterMechanicSink;

    private static FieldWaymarkSnapshot BuildFieldWaymarkSnapshot(WaymarkPresetDocument? waymarks)
    {
        var snapshot = default(FieldWaymarkSnapshot);
        if (waymarks is null || !waymarks.HasAnyActive)
            return snapshot;

        for (var i = 0; i < FieldWaymarkSnapshot.MaxSlots; i++)
        {
            var slot = waymarks.GetSlot(i);
            if (slot is { Active: true } && float.IsFinite(slot.X) && float.IsFinite(slot.Y) && float.IsFinite(slot.Z))
                snapshot = snapshot.With((FieldWaymarkSlot)i, new Vector3(slot.X, slot.Y, slot.Z));
        }

        return snapshot;
    }

    private sealed class ReplayComputeClock : AEAssist4.Mechanics.IComputeClock
    {
        private long _nowMs;

        public void SetNowMs(long nowMs) => _nowMs = nowMs;

        public long ElapsedMicroseconds => _nowMs * 1_000L;
    }
}
