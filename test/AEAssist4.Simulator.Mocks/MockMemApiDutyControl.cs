using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;
using DutyLevelJobIssue = AEAssist4.DutyFlow.DutyLevelJobIssue;

namespace AEAssist4.Simulator.Mocks;

/// <summary>
/// IMemApiDutyControl 的离线模拟实现：用于离线仿真测试亲信战友/剧情辅助器/解限排本、确认进退本、复活、战利品、剧情跳过与修理流程。
/// </summary>
public sealed class MockMemApiDutyControl(SimulatedCombatWorld world) : IMemApiDutyControl
{
    public bool AutoCutsceneSkipModuleLease { get; private set; }
    public int AutoCutsceneSkipUnloadFailures { get; set; }
    public int AutoCutsceneSkipReleaseAttempts { get; private set; }

    public bool SetAutoCutsceneSkipModuleLease(bool active)
    {
        if (active)
        {
            AutoCutsceneSkipModuleLease = true;
            return true;
        }

        AutoCutsceneSkipReleaseAttempts++;
        if (AutoCutsceneSkipUnloadFailures > 0)
        {
            AutoCutsceneSkipUnloadFailures--;
            return false;
        }

        AutoCutsceneSkipModuleLease = false;
        return true;
    }

    /// <summary>模拟游戏表中已确认的练级迷宫编号。</summary>
    public HashSet<uint> LevelingDungeons { get; } = [];

    /// <summary>模拟尚未解锁的副本 ContentFinderConditionId 集合。</summary>
    public HashSet<uint> LockedDuties { get; } = [];

    /// <summary>模拟各副本的装等要求（ContentFinderConditionId -> ItemLevelRequired）。</summary>
    public Dictionary<uint, int> DutyItemLevelRequirements { get; } = [];

    /// <summary>模拟玩家当前平均装等（0 表示未设置）。</summary>
    public int MockAverageItemLevel { get; set; }

    public Dictionary<byte, int> JobLevels { get; } = [];
    public Dictionary<byte, DutyLevelJobIssue> JobGearsetIssues { get; } = [];
    public Dictionary<byte, uint[]> MissingLevelGear { get; } = [];
    public List<byte> CheckedGearsetJobs { get; } = [];
    public List<byte> RequestedJobs { get; } = [];
    public bool CanChangeJob { get; set; } = true;

    public int? ReadJobLevel(byte jobId) => JobLevels.GetValueOrDefault(jobId,
        (byte)world.Player.Job == jobId ? world.Player.Level : 0);

    public DutyLevelJobIssue CheckLevelJobGearset(byte jobId)
    {
        CheckedGearsetJobs.Add(jobId);
        return JobGearsetIssues.GetValueOrDefault(jobId);
    }

    public uint[] ReadMissingLevelGear(byte jobId) => MissingLevelGear.GetValueOrDefault(jobId) ?? [];

    public bool? EquipLevelJob(byte jobId)
    {
        RequestedJobs.Add(jobId);
        return CanChangeJob;
    }

    /// <summary>记录 <see cref="InvalidateItemLevelCache"/> 被调用次数。</summary>
    public int InvalidateItemLevelCacheCount { get; private set; }

    public bool IsLevelingDungeon(uint contentFinderConditionId) => LevelingDungeons.Contains(contentFinderConditionId);

    public bool IsDutyUnlocked(uint contentFinderConditionId) => !LockedDuties.Contains(contentFinderConditionId);

    public int ReadAverageItemLevel() => MockAverageItemLevel;

    public int GetDutyItemLevelRequired(uint contentFinderConditionId) =>
        DutyItemLevelRequirements.TryGetValue(contentFinderConditionId, out var req) ? req : 0;

    public void InvalidateItemLevelCache() => InvalidateItemLevelCacheCount++;

    private readonly List<PendingLootItem> _pendingLoot = [];
    private readonly List<(int Index, LootRollAction Action)> _lootRolls = [];
    private byte[] _queuedTrustMembers = [];

    /// <summary>排本后是否立即进入待确认状态（便于单步测试自动确认流程）。</summary>
    public bool AutoReadyOnQueue { get; set; } = true;

    /// <summary>当前模拟排队状态。</summary>
    public DutyQueueState QueueState { get; set; } = DutyQueueState.Idle;

    /// <summary>当前是否弹出副本确认窗。</summary>
    public bool DutyConfirmOpen { get; set; }

    /// <summary>当前是否弹出复活确认窗。</summary>
    public bool RevivePromptOpen { get; set; }

    /// <summary>当前是否处于过场动画中。</summary>
    public bool InCutscene { get; set; }

    /// <summary>模拟已装备物品耐久摘要。</summary>
    public EquipmentDurabilitySummary Durability { get; set; } = new(12, 100, 0, false);

    public uint? LastQueuedTrustConditionId { get; private set; }
    public ReadOnlySpan<byte> LastQueuedTrustMembers => _queuedTrustMembers;
    public uint? LastQueuedDutySupportConditionId { get; private set; }
    public uint? LastQueuedRegularConditionId { get; private set; }
    public DutyQueueOptions LastRegularQueueOptions { get; private set; }
    public int CancelQueueCount { get; private set; }
    public int ConfirmDutyCount { get; private set; }
    public int LeaveDutyCount { get; private set; }
    public int ConfirmReviveCount { get; private set; }
    public int SkipCutsceneCount { get; private set; }
    public int SelfRepairCount { get; private set; }
    public bool DelaySelfRepair { get; set; }
    public bool DelaySelfRepairCleanup { get; set; }
    public bool SelfRepairPending { get; private set; }
    public bool SelfRepairClosing { get; private set; }
    public bool SelfRepairCancelling => SelfRepairClosing;
    public bool SelfRepairPaused { get; private set; }
    public void SetSelfRepairPaused(bool paused) => SelfRepairPaused = SelfRepairPending && paused;
    public void CancelSelfRepair()
    {
        SelfRepairPaused = false;
        SelfRepairClosing |= SelfRepairPending;
        SelfRepairPending = false;
    }
    public void ContinueSelfRepairCleanup()
    {
        if (!DelaySelfRepairCleanup)
            SelfRepairClosing = false;
    }
    public bool DelayRecommendedGear { get; set; }
    public bool RecommendedUpgradeAvailable { get; set; } = true;
    public bool BagGearSourceAvailable { get; set; } = true;
    public int BagGearCheckCount { get; private set; }
    public string? RecommendedGearFailure { get; private set; }
    public bool RecommendedGearPending { get; private set; }
    public bool RecommendedGearPaused { get; private set; }
    public int RecommendedGearCheckCount { get; private set; }
    public void SetRecommendedGearPaused(bool paused) => RecommendedGearPaused = RecommendedGearPending && paused;
    public void CancelRecommendedGear()
    {
        RecommendedGearFailure = null;
        RecommendedGearPaused = false;
        RecommendedGearPending = false;
    }
    public int EquipRecommendedGearCount { get; private set; }
    public IReadOnlyList<(int Index, LootRollAction Action)> LootRollHistory => _lootRolls;

    /// <summary>设置当前待掷骰战利品列表。</summary>
    public void SetPendingLoot(IEnumerable<PendingLootItem> items)
    {
        _pendingLoot.Clear();
        _pendingLoot.AddRange(items);
    }

    /// <summary>游戏是否真的受理剧情辅助器排本；为 false 时请求照常发出但始终排不进去，例如副本未解锁。</summary>
    public bool QueueSucceeds { get; set; } = true;

    public bool TryQueueTrustDuty(uint contentFinderConditionId, ReadOnlySpan<byte> preferredMemberIds = default)
    {
        if (contentFinderConditionId == 0 || world.IsSourceLost)
            return false;

        LastQueuedTrustConditionId = contentFinderConditionId;
        _queuedTrustMembers = preferredMemberIds.ToArray();
        QueueState = AutoReadyOnQueue ? DutyQueueState.Entering : DutyQueueState.Queued;
        return true;
    }

    public bool TryQueueDutySupport(uint contentFinderConditionId)
    {
        if (contentFinderConditionId == 0 || world.IsSourceLost)
            return false;

        LastQueuedDutySupportConditionId = contentFinderConditionId;
        if (!QueueSucceeds)
            return true;
        QueueState = AutoReadyOnQueue ? DutyQueueState.Entering : DutyQueueState.Queued;
        return true;
    }

    public bool TryQueueRegularDuty(uint contentFinderConditionId, in DutyQueueOptions options = default)
    {
        if (contentFinderConditionId == 0 || world.IsSourceLost)
            return false;

        LastQueuedRegularConditionId = contentFinderConditionId;
        LastRegularQueueOptions = options;
        _userQueueOptions ??= QueueOptions;
        QueueOptions = options;
        QueueState = AutoReadyOnQueue ? DutyQueueState.ConfirmReady : DutyQueueState.Queued;
        DutyConfirmOpen = AutoReadyOnQueue;
        return true;
    }

    /// <summary>任务搜索器当前勾选的选项。</summary>
    public DutyQueueOptions QueueOptions { get; set; }

    private DutyQueueOptions? _userQueueOptions;

    public void RestoreQueueOptions()
    {
        QueueOptions = _userQueueOptions ?? QueueOptions;
        _userQueueOptions = null;
    }

    public bool TryCancelDutyQueue()
    {
        if (QueueState == DutyQueueState.Idle)
            return false;

        CancelQueueCount++;
        QueueState = DutyQueueState.Idle;
        DutyConfirmOpen = false;
        return true;
    }

    public DutyQueueState GetQueueState() => QueueState;

    public bool IsDutyConfirmOpen() => DutyConfirmOpen;

    public bool TryConfirmDuty()
    {
        if (!DutyConfirmOpen)
            return false;

        ConfirmDutyCount++;
        DutyConfirmOpen = false;
        QueueState = DutyQueueState.Entering;
        world.SetEncounter(world.Encounter with { DutyState = DutyState.InProgress });
        return true;
    }

    public bool TryLeaveDuty(bool forced = false)
    {
        if (!forced && world.Encounter.DutyState == DutyState.None)
            return false;

        LeaveDutyCount++;
        QueueState = DutyQueueState.Idle;
        DutyConfirmOpen = false;
        world.SetEncounter(world.Encounter with { DutyState = DutyState.None, InCombat = false, InBossBattle = false });
        return true;
    }

    public bool IsRevivePromptOpen() => RevivePromptOpen;

    public bool TryConfirmRevive()
    {
        if (!RevivePromptOpen)
            return false;

        ConfirmReviveCount++;
        RevivePromptOpen = false;
        if (world.Player.IsDead)
            world.SetPlayer(world.Player with { IsDead = false, CurrentHp = Math.Max(1u, world.Player.MaxHp) });
        return true;
    }

    public bool IsInCutscene() => InCutscene;

    public bool TrySkipCutscene()
    {
        if (!InCutscene)
            return false;

        SkipCutsceneCount++;
        InCutscene = false;
        return true;
    }

    public int CopyPendingLoot(Span<PendingLootItem> destination)
    {
        var count = Math.Min(_pendingLoot.Count, destination.Length);
        for (var i = 0; i < count; i++)
            destination[i] = _pendingLoot[i];
        return count;
    }

    public bool TryRollLoot(int lootIndex, LootRollAction action)
    {
        for (var i = 0; i < _pendingLoot.Count; i++)
        {
            if (_pendingLoot[i].Index != lootIndex || _pendingLoot[i].AlreadyRolled)
                continue;

            _pendingLoot[i] = _pendingLoot[i] with
            {
                AlreadyRolled = true,
                CanNeed = false,
                CanGreed = false,
                CanPass = false
            };
            _lootRolls.Add((lootIndex, action));
            return true;
        }

        return false;
    }

    public EquipmentDurabilitySummary ReadEquippedDurability(int thresholdPercent = 20)
    {
        var clamped = Math.Clamp(thresholdPercent, 0, 100);
        var below = Durability.LowestConditionPercent <= clamped
            ? Math.Max(1, Durability.ItemsBelowThresholdCount)
            : 0;
        return Durability with { ItemsBelowThresholdCount = Durability.EquippedItemCount == 0 ? 0 : below };
    }

    public bool TrySelfRepairEquipped()
    {
        if (world.IsSourceLost)
            return false;

        if (SelfRepairClosing)
            return false;

        SelfRepairPending = DelaySelfRepair;
        if (SelfRepairPending)
            return false;

        SelfRepairCount++;
        Durability = new EquipmentDurabilitySummary(Math.Max(1, Durability.EquippedItemCount), 100, 0, false);
        return true;
    }

    public bool TryEquipRecommendedGear() => TryEquipRecommendedGear(false);

    public bool TryEquipRecommendedGear(bool fromBags)
    {
        RecommendedGearFailure = null;
        if (!RecommendedGearPending)
        {
            RecommendedGearCheckCount++;
            if (fromBags) BagGearCheckCount++;
        }
        if (world.IsSourceLost || fromBags && !BagGearSourceAvailable)
        {
            RecommendedGearPending = false;
            if (fromBags) RecommendedGearFailure = "Backpack gear checks are unavailable.";
            return false;
        }
        RecommendedGearPending = DelayRecommendedGear;
        if (RecommendedGearPending || !RecommendedUpgradeAvailable)
            return false;

        EquipRecommendedGearCount++;
        return true;
    }
}
