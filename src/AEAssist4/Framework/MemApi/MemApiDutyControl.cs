using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Enums;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using DutyLevelJobIssue = AEAssist4.DutyFlow.DutyLevelJobIssue;

namespace AEAssist4.Framework.MemApi;

/// <summary>
/// 副本进退本、亲信战友（AgentDawn）、剧情辅助器（AgentDawnStory）、任务搜索器（ContentsFinder）、
/// 复活确认、过场跳过、战利品掷骰与装备耐久/修理/最强装备 MemApi 适配器。
/// 所有原生 UI 与代理访问均经 FFXIVClientStructs 在本文件内封装，不扩展 IDalamudHost。
/// </summary>
[Service(typeof(IMemApiDutyControl))]
internal sealed unsafe partial class MemApiDutyControl(
    ICondition condition,
    IPlayerState playerState,
    IDataManager dataManager,
    IClock clock,
    IDalamudPluginInterface pluginInterface) : IMemApiDutyControl, IDisposable
{
    private enum RepairStep { Idle, Opening, Confirming, Applying, Closing, Cancelling }
    private RepairStep _repairStep;
    private readonly SelfRepairTimer _repairTimer = new();
    private long _repairNext;
    private ushort _repairWindow;
    private ulong _repairOwner;
    private int _repairBefore;
    private bool _awaitingRepairDialog;
    private const string DailyRoutinesInternalName = "DailyRoutines";
    // Daily Routines ModuleIDs.AutoCutsceneSkip for the installed module build.
    private const string AutoCutsceneSkipModuleName = "m_166f835b";
    private const int RestoreRetryDelayFrames = 60;
    private const int MaxRestoreRetries = 3;
    private const int MaxItemCondition = 30_000;
    private const int ConditionPerPercent = 300;
    private const int ContentsFinderConfirmCommenceCallback = 8;

    // 首次排本前玩家自己的任务搜索器选项，以及本插件最近一次写入的选项。
    private readonly Dictionary<uint, int> _dutyItemLevelRequiredCache = [];
    private int _averageItemLevelCache;
    private int _averageItemLevelCacheCalls;
    private int _averageItemLevelCacheLevel;
    private uint _averageItemLevelCacheClassJob;
    private DutyQueueOptions? _userQueueOptions;
    private DutyQueueOptions _appliedQueueOptions;

    // 亲信/剧情辅助器选本重试状态：上层每 1-5 秒才重试一次（QueueRetryIntervalSec
    // 节流、最多 12 次），每次调用推进一种索引策略即可，间隔足够原生切换落地；
    // 一次只试一种，避免同帧连呼两次 SelectContentEntry 互相覆盖（issue #189）。
    private DawnSelectState _trustSelectState;
    private DawnSelectState _storySelectState;
    private StoryQueueRetry _storyRetry;

    private bool _cutsceneSkipRequested;
    private bool _ownsAutoCutsceneSkipModule;
    private int _cutsceneSkipRestoreRetryFrames;
    private int _restoreRetriesRemaining;
    private string? _lastRestoreFailure;
    private bool _disposed;

    /// <inheritdoc />
    public bool SetAutoCutsceneSkipModuleLease(bool active)
    {
        if (_disposed)
            return true;

        if (active)
        {
            // 即使 DR 缺失、模块已启用或调用失败，本轮也只探测一次，尊重局内手动关闭。
            if (_cutsceneSkipRequested)
                return true;

            _cutsceneSkipRequested = true;
            _cutsceneSkipRestoreRetryFrames = 0;
            _restoreRetriesRemaining = MaxRestoreRetries;
            _lastRestoreFailure = null;
            // 退避期间恢复运行时沿用原租约，不重复加载。
            if (!_ownsAutoCutsceneSkipModule)
                TryEnableAutoCutsceneSkip();
            return true;
        }

        _cutsceneSkipRequested = false;
        if (!_ownsAutoCutsceneSkipModule)
            return true;
        if (_cutsceneSkipRestoreRetryFrames > 0)
        {
            _cutsceneSkipRestoreRetryFrames--;
            return false;
        }

        if (TryRestoreAutoCutsceneSkip())
        {
            _ownsAutoCutsceneSkipModule = false;
            _lastRestoreFailure = null;
            return true;
        }
        else if (_restoreRetriesRemaining > 0)
        {
            _restoreRetriesRemaining--;
            _cutsceneSkipRestoreRetryFrames = RestoreRetryDelayFrames;
            return false;
        }
        else
        {
            _ownsAutoCutsceneSkipModule = false;
            CoreLogger.Warning($"[DutyFlow] DR AutoCutsceneSkip restore retries exhausted ({_lastRestoreFailure ?? "unknown"}). Check the module state in Daily Routines.");
            _lastRestoreFailure = null;
            return true;
        }
    }

    private void TryEnableAutoCutsceneSkip()
    {
        try
        {
            if (!pluginInterface.InstalledPlugins.Any(static p => p.IsLoaded
                && string.Equals(p.InternalName, DailyRoutinesInternalName, StringComparison.OrdinalIgnoreCase)))
                return;

            var query = pluginInterface.GetIpcSubscriber<string, bool?>("DailyRoutines.IsModuleEnabled");
            if (!query.HasFunction)
            {
                CoreLogger.Warning("[DutyFlow] DailyRoutines.IsModuleEnabled unavailable.");
                return;
            }

            var enabled = query.InvokeFunc(AutoCutsceneSkipModuleName);
            if (enabled is null)
            {
                CoreLogger.Warning($"[DutyFlow] DR AutoCutsceneSkip module not found: {AutoCutsceneSkipModuleName}.");
                return;
            }
            if (enabled.Value)
                return;

            // 不能恢复时也不启用。两个调用均不更改 DR 持久化配置。
            var load = pluginInterface.GetIpcSubscriber<string, bool, bool>("DailyRoutines.LoadModule");
            var restore = pluginInterface.GetIpcSubscriber<string, bool, bool, bool>("DailyRoutines.UnloadModule");
            if (!load.HasFunction || !restore.HasFunction || !load.InvokeFunc(AutoCutsceneSkipModuleName, false))
            {
                CoreLogger.Warning("[DutyFlow] DR AutoCutsceneSkip temporary activation unavailable.");
                return;
            }

            _ownsAutoCutsceneSkipModule = true;
            CoreLogger.Info("[DutyFlow] Requested temporary DR AutoCutsceneSkip activation.");
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"[DutyFlow] DR AutoCutsceneSkip enable IPC failed: {ex.GetType().Name}");
        }
    }

    private bool TryRestoreAutoCutsceneSkip()
    {
        try
        {
            if (!pluginInterface.InstalledPlugins.Any(static p => p.IsLoaded
                && string.Equals(p.InternalName, DailyRoutinesInternalName, StringComparison.OrdinalIgnoreCase)))
                return true;

            // 每次重试前重新确认。查询通道缺失可重试，模块已关闭或不存在则结束租约。
            var query = pluginInterface.GetIpcSubscriber<string, bool?>("DailyRoutines.IsModuleEnabled");
            if (!query.HasFunction)
            {
                _lastRestoreFailure = "IsModuleEnabled unavailable";
                return false;
            }
            if (query.InvokeFunc(AutoCutsceneSkipModuleName) is not true)
                return true;

            var unload = pluginInterface.GetIpcSubscriber<string, bool, bool, bool>("DailyRoutines.UnloadModule");
            if (!unload.HasFunction)
            {
                _lastRestoreFailure = "UnloadModule unavailable";
                return false;
            }
            if (!unload.InvokeFunc(AutoCutsceneSkipModuleName, false, false))
            {
                _lastRestoreFailure = "UnloadModule returned false";
                return false;
            }

            CoreLogger.Info("[DutyFlow] Requested DR AutoCutsceneSkip restore.");
            return true;
        }
        catch (Exception ex)
        {
            BoundaryDiagnostics.Record(ex);
            // 由调用方统一限制重试次数并在最终失败时告警。
            _lastRestoreFailure = ex.GetType().Name;
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_ownsAutoCutsceneSkipModule && !TryRestoreAutoCutsceneSkip())
            CoreLogger.Warning($"[DutyFlow] Could not restore DR AutoCutsceneSkip on shutdown ({_lastRestoreFailure ?? "unknown"}). Check the module state in Daily Routines.");
        _ownsAutoCutsceneSkipModule = false;
        _lastRestoreFailure = null;
    }

    private struct DawnSelectState
    {
        public uint CfcId;
        public int Stage;
        public bool PreferTabFirst;

        public void Reset()
        {
            CfcId = 0;
            Stage = 0;
            PreferTabFirst = false;
        }
    }

    public bool TryQueueTrustDuty(uint contentFinderConditionId, ReadOnlySpan<byte> preferredMemberIds = default)
    {
        if (contentFinderConditionId == 0)
        {
            _trustSelectState.Reset();
            return false;
        }

        try
        {
            if (AgentDawn.MemberFunctionPointers.SetupDefaultParty == null
                || AgentDawn.MemberFunctionPointers.RegisterForDuty == null)
            {
                _trustSelectState.Reset();
                return false;
            }

            var agentModule = AgentModule.Instance();
            if (agentModule == null)
            {
                _trustSelectState.Reset();
                return false;
            }

            var agent = (AgentDawn*)agentModule->GetAgentByInternalId(AgentId.Dawn);
            if (agent == null)
            {
                _trustSelectState.Reset();
                return false;
            }

            if (!EnsureDawnAgentReady(agent))
            {
                _trustSelectState.Reset();
                return false;
            }

            var data = agent->Data;
            if (data == null)
            {
                _trustSelectState.Reset();
                return false;
            }

            var entries = data->ContentData.ContentEntries;
            var count = Math.Min((int)data->ContentData.ContentEntryCount, entries.Length);
            if (count <= 0)
            {
                _trustSelectState.Reset();
                return false;
            }

            var matchedIndex = -1;
            for (var i = 0; i < count; i++)
            {
                if (entries[i].ContentFinderConditionId == contentFinderConditionId && entries[i].IsTrustAvailable)
                {
                    matchedIndex = i;
                    break;
                }
            }

            if (matchedIndex < 0)
            {
                _trustSelectState.Reset();
                return false;
            }

            if (!SelectDawnContentEntry(agent, data, matchedIndex, contentFinderConditionId))
                return false;

            agent->SetupDefaultParty();

            if (!preferredMemberIds.IsEmpty)
                ApplyPreferredTrustMembers(agent, data, preferredMemberIds);

            agent->RegisterForDuty();
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            _trustSelectState.Reset();
            return false;
        }
    }

    public bool TryQueueDutySupport(uint contentFinderConditionId)
    {
        if (contentFinderConditionId == 0)
        {
            _storySelectState.Reset();
            return false;
        }

        try
        {
            if (AgentDawnStory.MemberFunctionPointers.SetupDefaultParty == null
                || AgentDawnStory.MemberFunctionPointers.RegisterForDuty == null)
            {
                _storySelectState.Reset();
                return false;
            }

            var agentModule = AgentModule.Instance();
            if (agentModule == null)
            {
                _storySelectState.Reset();
                return false;
            }

            var agent = (AgentDawnStory*)agentModule->GetAgentByInternalId(AgentId.DawnStory);
            if (agent == null)
            {
                _storySelectState.Reset();
                return false;
            }

            if (agent->VirtualTable == null || !CanOpenDutyAgent()
                || ContentsFinder.StaticAddressPointers.pInstance == null || ContentsFinder.Instance() == null
                || GetQueueState() != DutyQueueState.Idle)
                return false;

            if (_storyRetry.TryRecover(contentFinderConditionId))
            {
                _storySelectState.Reset();
                if (agent->IsAgentActive() && agent->VirtualTable->Hide != null)
                {
                    CoreLogger.Info($"[DutyFlow] Duty Support retry without queue, reopening once: cfc={contentFinderConditionId}");
                    agent->Hide();
                    return false;
                }
            }

            if (!EnsureDawnStoryAgentReady(agent))
            {
                _storySelectState.Reset();
                return false;
            }

            var data = agent->Data;
            if (data == null)
            {
                _storySelectState.Reset();
                return false;
            }

            var entries = data->ContentData.ContentEntries;
            var count = Math.Min((int)data->ContentData.ContentEntryCount, entries.Length);
            if (count <= 0)
            {
                _storySelectState.Reset();
                return false;
            }

            var matchedIndex = -1;
            for (var i = 0; i < count; i++)
            {
                if (entries[i].ContentFinderConditionId == contentFinderConditionId && !entries[i].IsNotYetSupported)
                {
                    matchedIndex = i;
                    break;
                }
            }

            if (matchedIndex < 0)
            {
                _storySelectState.Reset();
                return false;
            }

            if (!SelectDawnStoryContentEntry(agent, data, matchedIndex, contentFinderConditionId))
                return false;

            if (!playerState.IsLoaded || agent->Data != data)
                return false;

            var job = playerState.ClassJob.RowId;
            if (job is 0 or > byte.MaxValue)
                return false;

            // 职业字段正确不代表上次的 NPC 分工仍适用。清空旧成员，让游戏按当前副本重新分配。
            var before = DescribeStoryParty(ref data->PartyData);
            if (AgentDawnInterface.DawnPartyData.MemberFunctionPointers.ClearParty != null)
                data->PartyData.ClearParty();
            agent->SetupDefaultParty();
            if (agent->Data != data)
                return false;
            if (AgentDawnStory.MemberFunctionPointers.UpdateAddon != null)
                agent->UpdateAddon();
            if (agent->Data != data)
                return false;

            var full = AgentDawnInterface.DawnPartyData.MemberFunctionPointers.IsFull == null
                ? (bool?)null : data->PartyData.IsFull();
            var ready = data->PartyData.PlayerClassJobId == job && full != false
                && IsDawnContentSelected(&data->ContentData, agent->SelectedContentId,
                    entries[matchedIndex].DawnContentId, contentFinderConditionId);
            CoreLogger.Info($"[DutyFlow] Duty Support party: cfc={contentFinderConditionId}, job={job}, expansion={data->ContentData.SelectedExpansion}, entry={data->ContentData.SelectedContentEntry}, membersIndex={data->MemberData.CurrentMembersIndex}, before={before}, after={DescribeStoryParty(ref data->PartyData)}, full={full}, ready={ready}");
            if (!ready)
                return false;

            agent->RegisterForDuty();
            _storyRetry.Submitted(contentFinderConditionId);
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            _storySelectState.Reset();
            return false;
        }
    }

    public bool TryQueueRegularDuty(uint contentFinderConditionId, in DutyQueueOptions options = default)
    {
        if (contentFinderConditionId == 0)
            return false;

        try
        {
            if (ContentsFinder.StaticAddressPointers.pInstance == null
                || ContentsFinderQueueInfo.MemberFunctionPointers.QueueDuties == null)
            {
                return false;
            }

            var cf = ContentsFinder.Instance();
            if (cf == null)
                return false;

            var queueInfo = cf->GetQueueInfo();
            if (queueInfo == null)
                return false;

            _userQueueOptions ??= ReadQueueOptions(cf);
            WriteQueueOptions(cf, in options);
            _appliedQueueOptions = ReadQueueOptions(cf);

            var cfcId = contentFinderConditionId;
            queueInfo->QueueDuties(&cfcId, 1);
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    public void RestoreQueueOptions()
    {
        if (_userQueueOptions is not { } original)
            return;

        _userQueueOptions = null;
        try
        {
            if (ContentsFinder.StaticAddressPointers.pInstance == null)
                return;

            // 玩家期间自己改过选项时，以玩家的为准。
            var cf = ContentsFinder.Instance();
            if (cf != null && ReadQueueOptions(cf) == _appliedQueueOptions)
                WriteQueueOptions(cf, in original);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
        }
    }

    private static DutyQueueOptions ReadQueueOptions(ContentsFinder* cf) => new(
        cf->IsUnrestrictedParty,
        cf->IsMinimalIL,
        cf->IsSilenceEcho,
        cf->IsLevelSync,
        cf->IsExplorerMode,
        (byte)cf->LootRules);

    private static void WriteQueueOptions(ContentsFinder* cf, in DutyQueueOptions options)
    {
        cf->IsUnrestrictedParty = options.UnrestrictedParty;
        cf->IsMinimalIL = options.MinimalItemLevel;
        cf->IsSilenceEcho = options.SilenceEcho;
        cf->IsLevelSync = options.LevelSync;
        cf->IsExplorerMode = options.ExplorerMode;
        cf->LootRules = (ContentsFinder.LootRule)Math.Min(options.LootRule, (byte)ContentsFinder.LootRule.Lootmaster);
    }

    public bool TryCancelDutyQueue()
    {
        try
        {
            if (ContentsFinder.StaticAddressPointers.pInstance == null
                || ContentsFinderQueueInfo.MemberFunctionPointers.CancelQueue == null)
            {
                return false;
            }

            var cf = ContentsFinder.Instance();
            var queueInfo = cf != null ? cf->GetQueueInfo() : null;
            if (queueInfo == null)
                return false;

            queueInfo->CancelQueue();
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    public DutyQueueState GetQueueState()
    {
        try
        {
            if (ContentsFinder.StaticAddressPointers.pInstance == null)
                return DutyQueueState.Idle;

            var cf = ContentsFinder.Instance();
            if (cf == null)
                return DutyQueueState.Idle;

            var state = cf->QueueInfo.QueueState switch
            {
                ContentsFinderQueueState.Pending or ContentsFinderQueueState.Queued => DutyQueueState.Queued,
                ContentsFinderQueueState.Ready => DutyQueueState.ConfirmReady,
                ContentsFinderQueueState.Accepted or ContentsFinderQueueState.InContent => DutyQueueState.Entering,
                _ => DutyQueueState.Idle
            };
            _storyRetry.Observe(state);
            return state;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return DutyQueueState.Idle;
        }
    }

    public bool IsDutyConfirmOpen() => TryGetReadyAddon("ContentsFinderConfirm", out _);

    public bool TryConfirmDuty()
    {
        if (!TryGetReadyAddon("ContentsFinderConfirm", out var addon))
            return false;

        try
        {
            return addon->FireCallbackInt(ContentsFinderConfirmCommenceCallback);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    public bool TryLeaveDuty(bool forced = false)
    {
        try
        {
            if (EventFramework.MemberFunctionPointers.LeaveCurrentContent == null)
                return false;

            if (!forced
                && EventFramework.MemberFunctionPointers.CanLeaveCurrentContent != null
                && !EventFramework.CanLeaveCurrentContent())
            {
                return false;
            }

            EventFramework.LeaveCurrentContent(forced);
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    public bool IsRevivePromptOpen()
    {
        if (!condition[ConditionFlag.Unconscious])
            return false;

        return TryGetReviveConfirmDialog(out _) || TryGetReadyAddon("Revive", out _);
    }

    public bool TryConfirmRevive()
    {
        if (!condition[ConditionFlag.Unconscious])
            return false;

        try
        {
            if (TryGetReviveConfirmDialog(out var yesNo))
            {
                var dialog = (AddonSelectYesno*)yesNo;
                if (dialog->YesButton != null && !dialog->YesButton->IsEnabled)
                    return false;
                return yesNo->FireCallbackInt(NativeConfirmDialog.YesCallback);
            }
            if (TryGetReadyAddon("Revive", out var revive))
                return revive->FireCallbackInt(0);
            return false;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    // 仅当 SelectYesno 确实归属于 AgentRevive 时才视为复活确认框，防止误点返回入口/邀请/放弃战利品等无关对话框。
    private static bool TryGetReviveConfirmDialog(out AtkUnitBase* dialog)
    {
        dialog = null;
        try
        {
            var agentModule = AgentModule.Instance();
            var reviveAgent = agentModule != null ? agentModule->GetAgentByInternalId(AgentId.Revive) : null;
            if (reviveAgent == null || reviveAgent->AddonId == 0)
                return false;

            return NativeConfirmDialog.TryGet(reviveAgent->AddonId, out dialog);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    public bool IsInCutscene() =>
        condition[ConditionFlag.OccupiedInCutSceneEvent]
        || condition[ConditionFlag.WatchingCutscene]
        || condition[ConditionFlag.WatchingCutscene78];

    public bool TrySkipCutscene()
    {
        if (!IsInCutscene())
            return false;

        try
        {
            if (TryGetReadyAddon("CutSceneSelectString", out var skipAddon))
                return skipAddon->FireCallbackInt(0);
            return false;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    public int CopyPendingLoot(Span<PendingLootItem> destination)
    {
        if (destination.IsEmpty)
            return 0;

        try
        {
            if (Loot.StaticAddressPointers.pInstance == null)
                return 0;

            var loot = Loot.Instance();
            if (loot == null)
                return 0;

            var items = loot->Items;
            var written = 0;
            for (var i = 0; i < items.Length && written < destination.Length; i++)
            {
                ref readonly var item = ref items[i];
                if (item.ItemId == 0 || item.RollState == RollState.Unavailable)
                    continue;

                var alreadyRolled = item.RollState == RollState.Rolled || item.RollResult != RollResult.UnAwarded;
                var canNeed = !alreadyRolled && item.RollState == RollState.UpToNeed;
                var canGreed = !alreadyRolled && item.RollState is RollState.UpToNeed or RollState.UpToGreed;
                var canPass = !alreadyRolled && item.RollState is RollState.UpToNeed or RollState.UpToGreed or RollState.UpToPass;

                destination[written++] = new PendingLootItem(
                    Index: i,
                    ItemId: item.ItemId,
                    ChestObjectId: item.ChestObjectId,
                    CanNeed: canNeed,
                    CanGreed: canGreed,
                    CanPass: canPass,
                    AlreadyRolled: alreadyRolled);
            }

            return written;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return 0;
        }
    }

    public bool TryRollLoot(int lootIndex, LootRollAction action)
    {
        if (lootIndex is < 0 or >= 16)
            return false;

        if (!TryGetReadyAddon("NeedGreed", out var addon))
            return false;

        try
        {
            if (Loot.StaticAddressPointers.pInstance == null)
                return false;

            var loot = Loot.Instance();
            if (loot == null || lootIndex >= loot->Items.Length)
                return false;

            ref readonly var item = ref loot->Items[lootIndex];
            if (item.ItemId == 0
                || item.RollState is RollState.Unavailable or RollState.Rolled
                || item.RollResult != RollResult.UnAwarded)
            {
                return false;
            }

            var eligible = action switch
            {
                LootRollAction.Need => item.RollState == RollState.UpToNeed,
                LootRollAction.Greed => item.RollState is RollState.UpToNeed or RollState.UpToGreed,
                LootRollAction.Pass => item.RollState is RollState.UpToNeed or RollState.UpToGreed or RollState.UpToPass,
                _ => false
            };
            if (!eligible)
                return false;

            var values = stackalloc AtkValue[2];
            values[0].Type = AtkValueType.Int;
            values[0].Int = (int)action;
            values[1].Type = AtkValueType.Int;
            values[1].Int = lootIndex;
            return addon->FireCallback(2, values);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    public int GetDutyItemLevelRequired(uint contentFinderConditionId)
    {
        if (contentFinderConditionId == 0)
            return 0;
        if (_dutyItemLevelRequiredCache.TryGetValue(contentFinderConditionId, out var cached))
            return cached;

        // 查不到（GameData 未就绪等）不写缓存，避免把暂时的 0 记成永久无需求。
        if (dataManager.GameData?.GetExcelSheet<Lumina.Excel.Sheets.ContentFinderCondition>() is { } sheet
            && sheet.TryGetRow(contentFinderConditionId, out var row))
        {
            var required = (int)row.ItemLevelRequired;
            _dutyItemLevelRequiredCache[contentFinderConditionId] = required;
            return required;
        }

        return 0;
    }

    /// <inheritdoc />
    public bool IsLevelingDungeon(uint contentFinderConditionId)
    {
        // 练级随机也包含低等级讨伐战，需同时确认副本类型为迷宫。
        const uint dungeonContentType = 2;
        return contentFinderConditionId != 0
            && dataManager.GameData?.GetExcelSheet<Lumina.Excel.Sheets.ContentFinderCondition>() is { } sheet
            && sheet.TryGetRow(contentFinderConditionId, out var row)
            && row.LevelingRoulette && row.ContentType.RowId == dungeonContentType && row.ContentType.IsValid;
    }

    /// <inheritdoc />
    public bool IsDutyUnlocked(uint contentFinderConditionId)
    {
        if (contentFinderConditionId == 0)
            return true;

        try
        {
            if (dataManager.GameData?.GetExcelSheet<Lumina.Excel.Sheets.ContentFinderCondition>() is not { } sheet
                || !sheet.TryGetRow(contentFinderConditionId, out var row))
            {
                return true;
            }

            if (row.ContentLinkType != 1 || row.Content.RowId == 0)
                return true;

            if (UIState.StaticAddressPointers.pInstance == null)
                return true;

            var uiState = UIState.Instance();
            if (uiState == null)
                return true;

            return UIState.IsInstanceContentUnlocked(row.Content.RowId);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return true;
        }
    }

    /// <inheritdoc />
    public int? ReadJobLevel(byte jobId)
    {
        if (!playerState.IsLoaded) return null;
        try
        {
            if (dataManager.GameData?.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>() is not { } sheet ||
                !sheet.TryGetRow(jobId, out var job)) return null;
            return playerState.GetClassJobLevel(job);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>完整套装优先，其次为主手可用的残缺套装。各类内按装等选，装等相同优先靠前者。</summary>
    internal struct LevelGearsetChoice(byte jobId, bool collectMissing = false)
    {
        private int _bestLevel = -1;
        public int Index { get; private set; } = -1;
        public DutyLevelJobIssue Issue { get; private set; } = DutyLevelJobIssue.NoGearset;
        public uint[] MissingItems { get; private set; } = [];

        public void Consider(int index, ref RaptureGearsetModule.GearsetEntry set)
        {
            if (set.ClassJob != jobId || set.ItemLevel < 0 ||
                (set.Flags & RaptureGearsetModule.GearsetFlag.Exists) == 0) return;

            var items = set.Items;
            const int main = (int)RaptureGearsetModule.GearsetItemIndex.MainHand;
            var missingMain = (set.Flags & RaptureGearsetModule.GearsetFlag.MainHandMissing) != 0 ||
                items[main].ItemId == 0 || (items[main].Flags & RaptureGearsetModule.GearsetItemFlag.ItemMissing) != 0;
            var issue = missingMain ? DutyLevelJobIssue.MissingMainHand : DutyLevelJobIssue.None;
            Span<uint> missing = collectMissing ? stackalloc uint[items.Length] : [];
            var count = 0;
            for (var i = 0; i < items.Length; i++)
            {
                ref readonly var item = ref items[i];
                var absent = i == main ? missingMain : (item.Flags & RaptureGearsetModule.GearsetItemFlag.ItemMissing) != 0;
                if (item.ItemId == 0 || !absent) continue;
                if (!missingMain) issue = DutyLevelJobIssue.MissingGear;
                if (collectMissing) missing[count++] = ItemIdResolver.BaseItemId(item.ItemId);
            }
            if (issue == Issue && set.ItemLevel <= _bestLevel) return;
            if (issue != DutyLevelJobIssue.None && (Issue == DutyLevelJobIssue.None ||
                Issue == DutyLevelJobIssue.MissingGear && missingMain)) return;
            Index = issue == DutyLevelJobIssue.None ? index : -1;
            _bestLevel = set.ItemLevel;
            Issue = issue;
            if (collectMissing) MissingItems = missing[..count].ToArray();
        }
    }

    private static LevelGearsetChoice FindLevelGearset(RaptureGearsetModule* sets, byte jobId, bool collectMissing = false)
    {
        var choice = new LevelGearsetChoice(jobId, collectMissing);
        for (var i = 0; i < sets->Entries.Length; i++)
        {
            if (!sets->IsValidGearset(i)) continue;
            var set = sets->GetGearset(i);
            if (set != null) choice.Consider(i, ref *set);
        }
        return choice;
    }

    /// <inheritdoc />
    public DutyLevelJobIssue CheckLevelJobGearset(byte jobId) => InspectLevelGearset(jobId, false)?.Issue
        ?? DutyLevelJobIssue.Unavailable;

    /// <inheritdoc />
    public uint[] ReadMissingLevelGear(byte jobId) => InspectLevelGearset(jobId, true)?.MissingItems ?? [];

    private LevelGearsetChoice? InspectLevelGearset(byte jobId, bool collectMissing)
    {
        if (!CanOpenDutyAgent() || !playerState.IsLoaded || playerState.ContentId == 0) return null;
        try
        {
            var sets = RaptureGearsetModule.Instance();
            if (sets == null) return null;
            return FindLevelGearset(sets, jobId, collectMissing);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public bool? EquipLevelJob(byte jobId)
    {
        if (!CanOpenDutyAgent() || !playerState.IsLoaded || playerState.ContentId == 0 ||
            condition[ConditionFlag.InCombat] || condition[ConditionFlag.InDutyQueue] ||
            condition[ConditionFlag.Occupied] || condition[ConditionFlag.OccupiedInEvent] ||
            SelfRepairPending || SelfRepairCancelling || RecommendedGearPending)
            return null;
        try
        {
            if (ContentsFinder.StaticAddressPointers.pInstance == null || GetQueueState() != DutyQueueState.Idle ||
                TryGetReadyAddon("SelectYesno", out _)) return null;
            if (playerState.ClassJob.RowId == jobId) return true;
            var sets = RaptureGearsetModule.Instance();
            if (sets == null) return null;
            var best = FindLevelGearset(sets, jobId);
            if (best.Index < 0) return null;
            if (sets->EquipGearset(best.Index, 0) != 0) return false;
            InvalidateItemLevelCache();
            return true;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void InvalidateItemLevelCache()
    {
        _averageItemLevelCache = 0;
        _averageItemLevelCacheCalls = 0;
    }

    public int ReadAverageItemLevel()
    {
        // 选本上下文每帧都会读，缓存约 60 次调用再重算，避免逐帧查表；
        // 等级或职业变化（升级/切职业）时立即失效，避免读到旧职业/旧等级的平均装等。
        if (_averageItemLevelCache > 0
            && _averageItemLevelCacheLevel == playerState.Level
            && _averageItemLevelCacheClassJob == playerState.ClassJob.RowId
            && ++_averageItemLevelCacheCalls < 60)
            return _averageItemLevelCache;

        _averageItemLevelCacheCalls = 0;
        _averageItemLevelCacheLevel = playerState.Level;
        _averageItemLevelCacheClassJob = playerState.ClassJob.RowId;
        _averageItemLevelCache = ReadAverageItemLevelUncached();
        return _averageItemLevelCache;
    }

    private int ReadAverageItemLevelUncached()
    {
        try
        {
            if (InventoryManager.StaticAddressPointers.pInstance == null)
                return 0;

            var inventory = InventoryManager.Instance();
            if (inventory == null)
                return 0;

            var equipped = inventory->GetInventoryContainer(InventoryType.EquippedItems);
            if (equipped == null || !equipped->IsLoaded || equipped->Items == null || equipped->Size <= 0)
                return 0;

            if (dataManager.GameData?.GetExcelSheet<Lumina.Excel.Sheets.Item>() is not { } itemSheet)
                return 0;

            var scalingCap = 0;
            if (dataManager.GameData?.GetExcelSheet<Lumina.Excel.Sheets.ParamGrow>() is { } paramGrowSheet
                && paramGrowSheet.TryGetRow((uint)playerState.Level, out var paramGrow))
                scalingCap = paramGrow.ItemLevelSync;

            // 游戏平均装等口径：主手、副手、头、身、手、腿、脚、耳、颈、腕、戒指x2 共 12 个部位；
            // 无副手的职业主手计两次。腰带与灵魂水晶不计。
            ReadOnlySpan<int> slots = [0, 1, 2, 3, 4, 6, 7, 8, 9, 10, 11, 12];
            var total = 0;
            var mainHandLevel = 0;
            for (var i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                var level = 0;
                if (slot < equipped->Size)
                {
                    var itemId = equipped->Items[slot].ItemId;
                    if (itemId != 0 && itemSheet.TryGetRow(itemId, out var row))
                    {
                        level = (int)row.LevelItem.RowId;
                        // 成长装备（预购经验耳环等）的 LevelItem 是满级值，实际装等随当前等级成长，
                        // 以 ParamGrow 当前等级的 ItemLevelSync 封顶（实测 71 级耳坠表值 560、实际 400，
                        // 算得平均装等与游戏显示一致）。
                        if (scalingCap > 0 && IsScalingItem(row))
                            level = Math.Min(level, scalingCap);
                    }
                }

                if (slot == 0)
                    mainHandLevel = level;
                else if (slot == 1 && level == 0)
                    level = mainHandLevel;

                total += level;
            }

            return total / slots.Length;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return 0;
        }
    }

    // 成长装备（预购经验耳环等）的属性是 55/56 Main/Secondary Attribute，随等级与职业变化；
    // 普通装备是具体属性（力量/灵巧等），以此区分。
    private static bool IsScalingItem(Lumina.Excel.Sheets.Item row)
    {
        for (var i = 0; i < row.BaseParam.Count; i++)
        {
            var paramId = row.BaseParam[i].RowId;
            if (paramId is 55 or 56)
                return true;
        }

        return false;
    }

    public EquipmentDurabilitySummary ReadEquippedDurability(int thresholdPercent = 20)
    {
        var clampedThreshold = Math.Clamp(thresholdPercent, 0, 100);
        try
        {
            if (InventoryManager.StaticAddressPointers.pInstance == null)
                return default;

            var inventory = InventoryManager.Instance();
            if (inventory == null)
                return default;

            var equipped = inventory->GetInventoryContainer(InventoryType.EquippedItems);
            if (equipped == null || !equipped->IsLoaded || equipped->Items == null || equipped->Size <= 0)
                return default;

            var itemCount = 0;
            var lowestPercent = 100;
            var belowThreshold = 0;
            var hasBroken = false;

            for (var i = 0; i < equipped->Size; i++)
            {
                var item = equipped->Items[i];
                if (item.ItemId == 0)
                    continue;

                itemCount++;
                var conditionVal = Math.Clamp((int)item.Condition, 0, MaxItemCondition);
                var percent = conditionVal / ConditionPerPercent;
                if (percent < lowestPercent)
                    lowestPercent = percent;
                if (percent <= clampedThreshold)
                    belowThreshold++;
                if (conditionVal == 0)
                    hasBroken = true;
            }

            return itemCount == 0
                ? default
                : new EquipmentDurabilitySummary(itemCount, lowestPercent, belowThreshold, hasBroken);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return default;
        }
    }

    internal sealed class SelfRepairTimer
    {
        private long _started;
        private long? _pausedAt;

        public void Start(long now)
        {
            _started = now;
            _pausedAt = null;
        }

        public void SetPaused(bool paused, long now)
        {
            if (paused)
                _pausedAt ??= now;
            else if (_pausedAt is long since)
            {
                _started += Math.Max(0L, now - since);
                _pausedAt = null;
            }
        }

        public bool Expired(long now) => (_pausedAt ?? now) - _started >= 9000;
    }

    public void SetSelfRepairPaused(bool paused)
    {
        if (SelfRepairPending) _repairTimer.SetPaused(paused, clock.ElapsedMs);
    }

    public bool SelfRepairPending => _repairStep is not (RepairStep.Idle or RepairStep.Cancelling);

    public bool SelfRepairCancelling => _repairStep == RepairStep.Cancelling;

    public void CancelSelfRepair()
    {
        if (!SelfRepairPending) return;
        _repairStep = RepairStep.Cancelling;
        _repairNext = clock.ElapsedMs + 2500;
        ContinueSelfRepairCleanup();
    }

    public void ContinueSelfRepairCleanup()
    {
        if (_repairStep != RepairStep.Cancelling) return;
        try
        {
            ClosePendingSelfRepair();
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            ResetUnavailableSelfRepair();
        }
    }

    private void ResetUnavailableSelfRepair()
    {
        _repairStep = RepairStep.Idle;
        _repairWindow = 0;
        _awaitingRepairDialog = false;
    }

    private void ClosePendingSelfRepair()
    {
        if (clock.ElapsedMs >= _repairNext || !playerState.IsLoaded || _repairOwner != playerState.ContentId ||
            !CanOpenDutyAgent())
        {
            ResetUnavailableSelfRepair();
            return;
        }
        var agent = AgentRepair.Instance();
        var open = TryGetReadyAddon("Repair", out var window);
        // 已观察过的自修窗口若已关闭，立即结束清理，避免重启被 2.5 秒清理窗口阻塞。
        if (_repairWindow != 0 && (agent == null || (!open && !agent->IsAgentActive())))
        {
            ResetUnavailableSelfRepair();
            return;
        }
        // GeneralAction 6 已提交时窗口可能还没创建。只在有界清理期内等待当前角色的自修窗口。
        if (agent == null || !open || !agent->IsAgentActive() || agent->IsAddonRefreshPending) return;
        if (!CanCloseSelfRepairWindow(_repairWindow, window->Id, agent->GetAddonId(),
                agent->IsSelfRepairOpen, agent->NpcRepairCallback != null))
        {
            ResetUnavailableSelfRepair();
            return;
        }
        _repairWindow = window->Id;
        if (agent->DialogAddonId > 0)
        {
            // 只取消本次发起且尚未确认的自修，等原生确认框真正消失再关父窗口。
            if (_awaitingRepairDialog && NativeConfirmDialog.TryGet((uint)agent->DialogAddonId, out var dialog))
            {
                _awaitingRepairDialog = false;
                dialog->FireCallbackInt(NativeConfirmDialog.NoCallback);
            }
            return;
        }
        agent->Hide();
        ResetUnavailableSelfRepair();
    }

    internal static bool CanCloseSelfRepairWindow(ushort expected, ushort current, uint agentId, bool self, bool npc)
        => self && !npc && current != 0 && agentId == current && (expected == 0 || expected == current);

    // 直接调用 RepairManager 返回 true 也可能没有修理任何装备。通过原生窗口打开
    // 已装备页，每一步只发送一次，只确认本次修理关联的对话框，再由战备层复核耐久。
    public bool TrySelfRepairEquipped()
    {
        if (_repairStep == RepairStep.Cancelling)
        {
            ContinueSelfRepairCleanup();
            if (_repairStep == RepairStep.Cancelling) return false;
        }
        try
        {
            return AdvanceSelfRepair();
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 无法访问原生窗口时不再提交操作，也不递归调用依赖同一代理的清理路径。
            ResetUnavailableSelfRepair();
            return false;
        }
    }

    private bool AdvanceSelfRepair()
    {
        var now = clock.ElapsedMs;
        var agent = AgentRepair.Instance();
        if (!CanOpenDutyAgent() || condition[ConditionFlag.InCombat] || !playerState.IsLoaded
            || playerState.ContentId == 0 || agent == null ||
            (SelfRepairPending && (_repairTimer.Expired(now) || playerState.ContentId != _repairOwner)))
            return FailSelfRepair("unavailable or timed out");
        if (SelfRepairPending && now < _repairNext) return false;
        _repairNext = now + 150;
        var open = TryGetReadyAddon("Repair", out var window);
        if (_repairStep == RepairStep.Idle)
        {
            if (open || agent->IsAgentActive() || TryGetReadyAddon("SelectYesno", out _)) return false;
            var actions = ActionManager.Instance();
            if (actions == null || !actions->UseAction(ActionType.GeneralAction, 6)) return false;
            _repairTimer.Start(now);
            _awaitingRepairDialog = false;
            _repairWindow = 0;
            _repairOwner = playerState.ContentId;
            _repairBefore = ReadEquippedDurability().LowestConditionPercent;
            _repairStep = RepairStep.Opening;
            CoreLogger.Info($"[DutyFlow] Self repair opened, minimum durability={_repairBefore}%");
            return false;
        }
        if (!open)
        {
            if (_repairStep is not (RepairStep.Applying or RepairStep.Closing)) return false;
            _repairStep = RepairStep.Idle;
            _repairWindow = 0;
            return true;
        }
        if (!agent->IsAgentActive() || agent->IsAddonRefreshPending) return false;
        if (!agent->IsSelfRepairOpen || agent->NpcRepairCallback != null || window->Id == 0 || agent->GetAddonId() != window->Id ||
            (_repairWindow != 0 && _repairWindow != window->Id))
            return FailSelfRepair($"repair window changed (self={agent->IsSelfRepairOpen}, npc={agent->NpcRepairCallback != null}, agent={agent->GetAddonId()}, window={window->Id})");
        _repairWindow = window->Id;
        if (agent->Filter != AgentRepair.ItemFilter.Equipped)
            return FailSelfRepair($"wrong equipment filter: {agent->Filter}");
        if (_repairStep == RepairStep.Opening)
        {
            if (agent->DialogAddonId > 0 || TryGetReadyAddon("SelectYesno", out _)) return FailSelfRepair("unexpected dialog");
            var button = ((AddonRepair*)window)->RepairAllButton;
            if (button == null || !button->IsEnabled) return false;
            _repairStep = RepairStep.Confirming;
            _awaitingRepairDialog = true;
            window->FireCallbackInt(0);
        }
        else if (_repairStep == RepairStep.Confirming)
        {
            if (!NativeConfirmDialog.TryGet((uint)agent->DialogAddonId, out var dialog)) return false;
            _repairStep = RepairStep.Applying;
            _awaitingRepairDialog = false;
            dialog->FireCallbackInt(NativeConfirmDialog.YesCallback);
            CoreLogger.Info("[DutyFlow] Self repair submitted for equipped items");
        }
        else if (_repairStep == RepairStep.Applying)
        {
            var after = ReadEquippedDurability();
            if (after.EquippedItemCount == 0 || after.LowestConditionPercent <= _repairBefore
                || NativeConfirmDialog.TryGet((uint)agent->DialogAddonId, out _)) return false;
            _repairStep = RepairStep.Closing;
            agent->Hide();
        }
        return false;
    }

    private bool FailSelfRepair(string reason)
    {
        CoreLogger.Warning($"[DutyFlow] Self repair stopped at {_repairStep}: {reason}");
        CancelSelfRepair();
        return false;
    }

    private readonly GearPiece[] _gearBefore = new GearPiece[RecommendedGearUpgrade.Slots];
    private readonly GearPiece[] _gearExpected = new GearPiece[RecommendedGearUpgrade.Slots];
    private readonly SelfRepairTimer _gearTimer = new();
    private ulong _gearOwner;
    private uint _gearJob;
    private long _gearNext;
    public bool RecommendedGearPending { get; private set; }
    public bool RecommendedGearSubmitted { get; private set; }

    public void SetRecommendedGearPaused(bool paused)
    {
        if (RecommendedGearPending) _gearTimer.SetPaused(paused, clock.ElapsedMs);
    }

    public void CancelRecommendedGear()
    {
        RecommendedGearPending = RecommendedGearSubmitted = false;
        _gearOwner = 0;
        RecommendedGearFailure = null;
        _gearFromBags = false;
    }

    public bool TryEquipRecommendedGear() => TryEquipRecommendedGear(false);

    public bool TryEquipRecommendedGear(bool fromBags)
    {
        if (RecommendedGearPending && fromBags != _gearFromBags)
            return GearUnavailable("Gear source changed during an upgrade.");
        if (!RecommendedGearPending)
        {
            RecommendedGearFailure = null;
            _gearFromBags = fromBags;
        }
        var now = clock.ElapsedMs;
        try
        {
            if (!playerState.IsLoaded || playerState.ContentId == 0 || playerState.ClassJob.RowId == 0 ||
                !CanOpenDutyAgent() || condition[ConditionFlag.InCombat] || condition[ConditionFlag.Unconscious] ||
                condition[ConditionFlag.InDutyQueue] || condition[ConditionFlag.OccupiedInEvent] ||
                condition[ConditionFlag.Crafting] || condition[ConditionFlag.Gathering])
                return SkipGearCheck("player unavailable");
            var timedOut = false;
            if (RecommendedGearPending)
            {
                if (_gearOwner != playerState.ContentId || _gearJob != playerState.ClassJob.RowId)
                    return SkipGearCheck("character or job changed");
                // 背包查询可等到阶段超时。已发出的单件移动仍有独立确认期限。
                timedOut = (!fromBags || RecommendedGearSubmitted) && _gearTimer.Expired(now);
                if (!RecommendedGearSubmitted && timedOut)
                    return SkipGearCheck("timed out");
                if (!timedOut && now < _gearNext) return false;
            }

            _gearNext = now + 200;
            if (fromBags) return TryEquipFromBags(now, timedOut);
            var ui = UIModule.Instance();
            var recommend = ui != null ? ui->GetRecommendEquipModule() : null;
            if (recommend == null || RecommendEquipModule.MemberFunctionPointers.SetupForClassJob == null ||
                RecommendEquipModule.MemberFunctionPointers.EquipRecommendedGear == null)
                return SkipGearCheck("recommendation unavailable");

            if (!RecommendedGearPending)
            {
                _gearBefore[0] = default;
                _gearOwner = playerState.ContentId;
                _gearJob = playerState.ClassJob.RowId;
                _gearTimer.Start(now);
                RecommendedGearPending = true;
            }
            if (recommend->IsUpdating)
                return timedOut ? SkipGearCheck("timed out") : false;

            Span<GearPiece> current = stackalloc GearPiece[RecommendedGearUpgrade.Slots];
            if (!ReadGearPieces(current, null))
                return timedOut ? SkipGearCheck("timed out") : false;
            if (RecommendedGearSubmitted)
            {
                if (!RecommendedGearUpgrade.Matches(_gearExpected, current))
                    return timedOut ? SkipGearCheck("timed out") : false;
                _averageItemLevelCache = 0;
                CoreLogger.Info($"[DutyFlow] Verified recommended gear upgrade for job {_gearJob}, average item level={ReadAverageItemLevel()}");
                CancelRecommendedGear();
                return true;
            }
            if (_gearBefore[0].ItemId == 0)
            {
                if (!recommend->SetupForClassJob((byte)_gearJob)) return false;
                current.CopyTo(_gearBefore);
                return false;
            }
            if (recommend->ClassJob != _gearJob || !current.SequenceEqual(_gearBefore) ||
                !ReadGearPieces(_gearExpected, recommend))
                return SkipGearCheck("equipment changed or recommendation incomplete");
            if (!RecommendedGearUpgrade.IsUpgrade(current, _gearExpected))
                return SkipGearCheck("no strict upgrade");

            RecommendedGearSubmitted = true;
            recommend->EquipRecommendedGear();
            _averageItemLevelCache = 0;
            CoreLogger.Info($"[DutyFlow] Submitted recommended gear for job {_gearJob}, waiting for equipped slots");
            return false;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return SkipGearCheck("gear data unavailable");
        }
    }

    private bool SkipGearCheck(string reason)
    {
        if (_gearFromBags) RecommendedGearFailure = reason;
        RecommendedGearPending = false;
        CoreLogger.Info($"[DutyFlow] Recommended gear check ended: {reason}, submitted={RecommendedGearSubmitted}");
        return false;
    }

    private bool ReadGearPieces(Span<GearPiece> result, RecommendEquipModule* recommendation)
    {
        var inventory = InventoryManager.Instance();
        var equipped = inventory == null ? null : inventory->GetInventoryContainer(InventoryType.EquippedItems);
        if (equipped == null || !equipped->IsLoaded || equipped->Items == null || equipped->Size < result.Length ||
            dataManager.GameData?.GetExcelSheet<Lumina.Excel.Sheets.Item>() is not { } sheet)
            return false;
        var cap = dataManager.GameData.GetExcelSheet<Lumina.Excel.Sheets.ParamGrow>()?
            .GetRowOrDefault((uint)playerState.Level)?.ItemLevelSync ?? 0;
        result.Clear();
        for (var i = 0; i < result.Length; i++)
        {
            if (i == 5) continue;
            var item = recommendation == null ? &equipped->Items[i] : recommendation->RecommendedItems[i].Value;
            if (item == null || item->ItemId == 0)
            {
                // 灵魂水晶不属于游戏推荐换装的部位。
                if (i == 13 && recommendation != null) result[i] = _gearBefore[i];
                continue;
            }
            if (item->IsSymbolic || !sheet.TryGetRow(item->ItemId, out var row)) return false;
            var level = (int)row.LevelItem.RowId;
            if (IsScalingItem(row))
            {
                if (cap == 0) return false;
                level = Math.Min(level, cap);
            }
            result[i] = new GearPiece(item->ItemId, level, (item->Flags & InventoryItem.ItemFlags.HighQuality) != 0);
        }
        return result[0].ItemId != 0;
    }

    private static bool TryGetReadyAddon(string name, out AtkUnitBase* addon)
    {
        addon = null;
        try
        {
            var manager = RaptureAtkUnitManager.Instance();
            if (manager == null)
                return false;

            var candidate = manager->GetAddonByName(name);
            if (candidate == null || !candidate->IsVisible || !candidate->IsReady)
                return false;

            addon = candidate;
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    private bool CanOpenDutyAgent() =>
        !NativeReadinessGuard.IsBetweenAreas(condition)
        && !condition[ConditionFlag.BoundByDuty]
        && !condition[ConditionFlag.BoundByDuty56]
        && !condition[ConditionFlag.BoundByDuty95]
        && !IsInCutscene();

    private bool EnsureDawnAgentReady(AgentDawn* agent)
    {
        if (agent->VirtualTable == null)
            return false;

        if (agent->Data != null && agent->IsAgentActive() && agent->IsAddonReady())
            return true;

        if (!agent->IsAgentActive() && CanOpenDutyAgent() && agent->VirtualTable->Show != null)
            agent->Show();

        return false;
    }

    private static string DescribeStoryParty(ref AgentDawnInterface.DawnPartyData party)
    {
        var slots = party.PartyMembers;
        var result = $"job:{party.PlayerClassJobId}/count:{party.MemberCount}";
        for (var i = 0; i < slots.Length; i++)
            if (slots[i].MemberIndex != byte.MaxValue)
                result += $"/{i}={slots[i].MemberIndex}:{slots[i].Role}";
        return result;
    }

    // 只在提交后始终未观察到入队、且上层再次请求同一副本时恢复一次。
    internal struct StoryQueueRetry
    {
        private uint _submitted;
        private bool _recovered;

        public void Submitted(uint duty)
        {
            if (_submitted != duty)
                _recovered = false;
            _submitted = duty;
        }

        public void Observe(DutyQueueState state)
        {
            if (state != DutyQueueState.Idle)
                this = default;
        }

        public bool TryRecover(uint duty)
        {
            if (_submitted == 0 || _submitted != duty || _recovered)
                return false;
            _recovered = true;
            return true;
        }
    }

    private bool EnsureDawnStoryAgentReady(AgentDawnStory* agent)
    {
        if (agent->VirtualTable == null)
            return false;

        if (agent->Data != null && agent->IsAgentActive() && agent->IsAddonReady())
            return true;

        if (!agent->IsAgentActive() && CanOpenDutyAgent() && agent->VirtualTable->Show != null)
            agent->Show();

        return false;
    }

    private static void ApplyPreferredTrustMembers(AgentDawn* agent, AgentDawn.DawnData* data, ReadOnlySpan<byte> preferredMemberIds)
    {
        if (AgentDawnInterface.DawnMemberData.MemberFunctionPointers.GetMemberCount == null
            || AgentDawnInterface.DawnMemberData.MemberFunctionPointers.GetMembers == null
            || AgentDawnInterface.DawnPartyData.MemberFunctionPointers.ClearParty == null
            || AgentDawnInterface.DawnPartyData.MemberFunctionPointers.CanAddMember == null
            || AgentDawnInterface.DawnPartyData.MemberFunctionPointers.AddMember == null
            || AgentDawnInterface.DawnPartyData.MemberFunctionPointers.IsFull == null)
        {
            return;
        }

        var selectedIdx = data->ContentData.SelectedContentEntry;
        var memberCount = data->MemberData.GetMemberCount(selectedIdx);
        var members = data->MemberData.GetMembers(selectedIdx);
        if (memberCount == 0 || members == null)
            return;

        data->PartyData.ClearParty();
        for (var i = 0; i < preferredMemberIds.Length; i++)
        {
            if (data->PartyData.IsFull())
                break;

            var wantedId = preferredMemberIds[i];
            for (byte m = 0; m < memberCount; m++)
            {
                if (members[m].MemberId != wantedId)
                    continue;
                if (data->PartyData.CanAddMember(m, &members[m]))
                    data->PartyData.AddMember(m, &members[m]);
                break;
            }
        }

        if (!data->PartyData.IsFull())
            agent->SetupDefaultParty();

        if (AgentDawn.MemberFunctionPointers.UpdateAddon != null)
            agent->UpdateAddon();
    }

    // SelectContentEntry 的索引语意（ContentEntries 位置、条目自身的 Index 或
    // 资料片页签内索引）在 ClientStructs 中未注明：每次调用只试一种并回读
    // 确认真的切到目标副本，确认不了就回 false 让上层下一次重试（间隔 1-5 秒，
    // 足够原生切换落地）时换下一种，绝不拿面板默认显示的副本去排队（issue #189）。
    // 三种都试过仍未落地则从头再来一轮；成功、面板未就绪或异常路径状态
    // 必须清零，否则同副本第二轮会从残留阶段续跑、跳过前面的策略。
    private bool SelectDawnContentEntry(
        AgentDawn* agent, AgentDawn.DawnData* data, int matchedIndex, uint contentFinderConditionId)
    {
        if (AgentDawn.MemberFunctionPointers.SelectContentEntry == null)
        {
            _trustSelectState.Reset();
            return false;
        }

        var content = &data->ContentData;
        return SelectDawnEntry(
            ref _trustSelectState, content, () => agent->SelectedContentId, matchedIndex, contentFinderConditionId,
            index => agent->SelectContentEntry(index),
            () =>
            {
                if (AgentDawn.MemberFunctionPointers.UpdateAddon != null)
                    agent->UpdateAddon();
            });
    }

    private bool SelectDawnStoryContentEntry(
        AgentDawnStory* agent, AgentDawnStory.DawnStoryData* data, int matchedIndex, uint contentFinderConditionId)
    {
        if (AgentDawnStory.MemberFunctionPointers.SelectContentEntry == null)
        {
            _storySelectState.Reset();
            return false;
        }

        var content = &data->ContentData;
        return SelectDawnEntry(
            ref _storySelectState, content, () => agent->SelectedContentId, matchedIndex, contentFinderConditionId,
            index => agent->SelectContentEntry(index),
            () =>
            {
                if (AgentDawnStory.MemberFunctionPointers.UpdateAddon != null)
                    agent->UpdateAddon();
            });
    }

    private static bool SelectDawnEntry(
        ref DawnSelectState state, AgentDawnInterface.DawnContentData* content, Func<byte> getSelectedContentId,
        int matchedIndex, uint contentFinderConditionId,
        Action<uint> selectContentEntry, Action updateAddon)
    {
        var dawnContentId = content->ContentEntries[matchedIndex].DawnContentId;
        if (dawnContentId == 0)
        {
            state.Reset();
            return false;
        }

        if (IsDawnContentSelected(content, getSelectedContentId(), dawnContentId, contentFinderConditionId))
        {
            state.Reset();
            return true;
        }

        var hasTab = TryGetDawnTabIndex(content, dawnContentId, contentFinderConditionId, out var tabIndex, out var expansion);
        if (state.CfcId != contentFinderConditionId)
        {
            state.CfcId = contentFinderConditionId;
            state.Stage = 0;
            // 策略顺序在本轮开始时定死，避免跨次重试期间页签状态变化导致
            // attempt 与策略的对应错位、漏试或重复策略。只要能定位页签就优先
            // 页签内索引：同页签但 ListOffset > 0 时全局下标同样可能超出原生
            // 预期范围；失败仍会回退试位置与 Index。
            state.PreferTabFirst = hasTab;
        }

        // 策略顺序：能定位到资料片页签时优先切页签用页签内索引（2），避免把
        // 全局大索引盲传给可能只接受页签内索引的原生 SelectContentEntry，失败再
        // 依次回退试条目位置（0）与条目 Index（1）；定位不到页签时按 0→1→2 试
        // 探（页签仍不可用时自动跳过 2）。state.Stage 是本轮已试次数。
        Span<int> order = state.PreferTabFirst ? stackalloc int[] { 2, 0, 1 } : stackalloc int[] { 0, 1, 2 };
        while (true)
        {
            var attempt = state.Stage;
            state.Stage = attempt >= 2 ? 0 : attempt + 1;
            var stage = order[attempt];
            switch (stage)
            {
                case 0:
                    if (CoreLogger.IsDebugEnabled)
                        CoreLogger.Debug($"Dawn select stage=entry-position index={matchedIndex} cfc={contentFinderConditionId}");
                    selectContentEntry((uint)matchedIndex);
                    break;
                case 1:
                    var entryIndex = content->ContentEntries[matchedIndex].Index;
                    if (entryIndex == matchedIndex)
                        continue;
                    if (CoreLogger.IsDebugEnabled)
                        CoreLogger.Debug($"Dawn select stage=entry-index index={entryIndex} cfc={contentFinderConditionId}");
                    selectContentEntry(entryIndex);
                    break;
                default:
                    if (!hasTab)
                        continue;
                    if (CoreLogger.IsDebugEnabled)
                        CoreLogger.Debug($"Dawn select stage=tab expansion={expansion} index={tabIndex} cfc={contentFinderConditionId}");
                    var prevExpansion = content->SelectedExpansion;
                    var prevEntry = content->SelectedContentEntry;
                    // 面板旧选中索引与目标页签内索引相同时，原生 SelectContentEntry
                    // 可能按「索引未变」短路而不刷新 SelectedContentId；先写哨兵
                    // 值打破相等。若原生未消费（哨兵未被覆写，或非哨兵路径下选中
                    // 下标未变且 SelectedContentId 仍非目标）或抛异常，必须回滚
                    // SelectedExpansion 与哨兵值，且跳过 UpdateAddon，不把脏状态
                    // 留在原生结构里。
                    var wroteSentinel = prevEntry == tabIndex;
                    content->SelectedExpansion = (byte)expansion;
                    if (wroteSentinel)
                        content->SelectedContentEntry = byte.MaxValue;

                    try
                    {
                        selectContentEntry((uint)tabIndex);
                    }
                    catch
                    {
                        if (wroteSentinel && content->SelectedContentEntry == byte.MaxValue)
                            content->SelectedContentEntry = prevEntry;
                        content->SelectedExpansion = prevExpansion;
                        throw;
                    }

                    var unconsumed = wroteSentinel
                        ? content->SelectedContentEntry == byte.MaxValue
                        : content->SelectedContentEntry == prevEntry && getSelectedContentId() != dawnContentId;
                    if (unconsumed)
                    {
                        if (wroteSentinel)
                            content->SelectedContentEntry = prevEntry;
                        content->SelectedExpansion = prevExpansion;
                    }
                    else
                    {
                        updateAddon();
                    }

                    break;
            }

            break;
        }

        // 同步生效也要清状态，否则同副本第二轮会从残留阶段续跑；
        // SelectedContentId 在 select 后重新读取，保持严格回读。
        if (IsDawnContentSelected(content, getSelectedContentId(), dawnContentId, contentFinderConditionId))
        {
            state.Reset();
            return true;
        }

        return false;
    }

    private static bool TryGetDawnTabIndex(
        AgentDawnInterface.DawnContentData* content, byte dawnContentId, uint contentFinderConditionId,
        out int tabIndex, out int expansion)
    {
        tabIndex = -1;
        expansion = -1;
        var list = content->ContentList;
        var listCount = Math.Min((int)content->ContentEntryCount, list.Length);
        var expansions = content->Expansions;
        // 按资料片分段扫描，同时比对已锁定条目的 DawnContentId 与
        // ContentFinderConditionId，避免同 CFC 多条记录时定位到错误条目。
        for (var e = 0; e < content->ExpansionCount && e < expansions.Length; e++)
        {
            var offset = (int)expansions[e].ListOffset;
            var tabCount = (int)expansions[e].ContentEntries;
            if (offset < 0 || offset >= listCount || tabCount <= 0)
                continue;

            var end = (int)Math.Min((long)offset + tabCount, listCount);
            for (var pos = offset; pos < end; pos++)
            {
                var entry = list[pos].Value;
                if (entry != null
                    && entry->DawnContentId == dawnContentId
                    && entry->ContentFinderConditionId == contentFinderConditionId)
                {
                    tabIndex = pos - offset;
                    expansion = e;
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsDawnContentSelected(
        AgentDawnInterface.DawnContentData* content, byte selectedContentId, byte dawnContentId,
        uint contentFinderConditionId)
    {
        // SelectedContentId 是 agent 自身记录的当前选中条目，与目标条目的
        // DawnContentId 对不上就绝不算选中，避免下标记忆解析误判（实测面板
        // 停在 15 级本时旧版回读曾误判通过）。正常条目 DawnContentId 非 0，
        // 为 0 说明条目异常，直接视为不可确认。
        if (dawnContentId == 0 || selectedContentId != dawnContentId)
            return false;

        var selected = content->SelectedContentEntry;
        var entries = content->ContentEntries;
        if (selected < content->ContentEntryCount && selected < entries.Length
            && entries[selected].DawnContentId == dawnContentId
            && entries[selected].ContentFinderConditionId == contentFinderConditionId)
            return true;

        var list = content->ContentList;
        var listCount = Math.Min((int)content->ContentEntryCount, list.Length);
        if (selected < listCount)
        {
            var entry = list[selected].Value;
            if (entry != null
                && entry->DawnContentId == dawnContentId
                && entry->ContentFinderConditionId == contentFinderConditionId)
                return true;
        }

        // SelectedContentEntry 也可能是当前资料片页签内的相对索引，
        // 按 Expansions[SelectedExpansion].ListOffset 偏移后再查；
        // selected 必须小于当前资料片条数，否则会跨入后续资料片区间误命中。
        var expansions = content->Expansions;
        var expansion = content->SelectedExpansion;
        if (expansion < content->ExpansionCount && expansion < expansions.Length
            && selected < expansions[expansion].ContentEntries)
        {
            var pos = expansions[expansion].ListOffset + selected;
            if (pos >= 0 && pos < listCount)
            {
                var entry = list[pos].Value;
                if (entry != null
                    && entry->DawnContentId == dawnContentId
                    && entry->ContentFinderConditionId == contentFinderConditionId)
                    return true;
            }
        }

        return false;
    }
}
