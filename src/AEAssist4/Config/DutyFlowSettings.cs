using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.DutyFlow;
using AEAssist4.Jobs;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Config;

/// <summary>副本流程宏观移动方式。</summary>
public enum DutyFlowMovementMode : byte
{
    /// <summary>默认使用 Navex 导航寻路与原生步行。</summary>
    Navex = 0,

    /// <summary>在副本内使用直接坐标传送（SetPos）跳至目标路点。</summary>
    SetPos = 1
}

/// <summary>Level-band rule mapping player level ranges to a target duty.</summary>
[Serializable]
public sealed class LevelBandDutyRule
{
    /// <summary>Minimum player level (inclusive).</summary>
    public int MinLevel { get; set; } = 1;

    /// <summary>Maximum player level (inclusive).</summary>
    public int MaxLevel { get; set; } = 100;

    /// <summary>Target TerritoryId (0 if matched by dutyKey).</summary>
    public uint TerritoryId { get; set; }

    /// <summary>Target ContentFinderCondition row ID.</summary>
    public uint ContentFinderConditionId { get; set; }

    /// <summary>Target duty key (matching *.flow.json).</summary>
    public string DutyKey { get; set; } = string.Empty;

    /// <summary>Checks whether the player level falls within this band.</summary>
    public bool MatchesLevel(int playerLevel) => playerLevel >= MinLevel && playerLevel <= MaxLevel;

    /// <summary>Normalizes bounds and strings.</summary>
    public void Normalize()
    {
        MinLevel = Math.Clamp(MinLevel, 1, 100);
        MaxLevel = Math.Clamp(MaxLevel, MinLevel, 100);
        DutyKey ??= string.Empty;
    }
}

/// <summary>用户自选的自动升级候选副本持久化项。</summary>
[Serializable]
public sealed class DutyFlowAutoLevelCandidate
{
    /// <summary>配置来源标识（如 <c>builtin</c>、<c>repo:...</c>、<c>pkg:...</c>、<c>pack:...</c>、<c>custom</c>，空串表示默认分层）。</summary>
    public string SourceId { get; set; } = string.Empty;

    /// <summary>目标副本地图 TerritoryId。</summary>
    public uint TerritoryId { get; set; }

    /// <summary>目标任务搜索器 ContentFinderConditionId（0 时使用流程文档默认值）。</summary>
    public uint ContentFinderConditionId { get; set; }

    /// <summary>目标副本键（DutyKey）。</summary>
    public string DutyKey { get; set; } = string.Empty;

    /// <summary>是否参与自动升级筛选。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>归一化字段字符串。</summary>
    public void Normalize()
    {
        SourceId = string.IsNullOrWhiteSpace(SourceId) ? string.Empty : SourceId.Trim();
        DutyKey = string.IsNullOrWhiteSpace(DutyKey) ? string.Empty : DutyKey.Trim();
    }

    /// <summary>转换为纯库 <see cref="DutyFlowCandidateSpec"/>。</summary>
    public DutyFlowCandidateSpec ToSpec() => new(SourceId, TerritoryId, ContentFinderConditionId, DutyKey, Enabled);
}

/// <summary>User duty-flow run plan (entry mode, roster, preparation, looting, and exit policies).</summary>
[Serializable]
public sealed class DutyRunPlan
{
    /// <summary>Default plan identifier.</summary>
    public const string DefaultPlanId = "default";

    /// <summary>Unique plan identifier.</summary>
    public string PlanId { get; set; } = DefaultPlanId;

    /// <summary>Display name (ASCII key or custom name).</summary>
    public string DisplayName { get; set; } = "default-plan";

    /// <summary>Duty entry mode (Trust / DutySupport / DutyFinder).</summary>
    public DutyEntryMode EntryMode { get; set; } = DutyEntryMode.DutySupport;

    /// <summary>NPC roster strategy (used only when EntryMode is Trust; defaults to GameDefault).</summary>
    public DutyRosterStrategy RosterStrategy { get; set; } = DutyRosterStrategy.GameDefault;

    /// <summary>Duty selection mode (defaults to AutoByLevel for backward compatibility).</summary>
    public DutySelectionMode SelectionMode { get; set; } = DutySelectionMode.AutoByLevel;

    /// <summary>Target TerritoryId when SelectionMode is SpecificDuty (0 means unset).</summary>
    public uint TargetTerritoryId { get; set; }

    /// <summary>Target ContentFinderConditionId when SelectionMode is SpecificDuty (0 uses flow default).</summary>
    public uint TargetConditionId { get; set; }

    /// <summary>Target DutyKey when SelectionMode is SpecificDuty.</summary>
    public string TargetDutyKey { get; set; } = string.Empty;

    /// <summary>Target source identifier when SelectionMode is SpecificDuty (empty uses default layered precedence).</summary>
    public string TargetSourceId { get; set; } = string.Empty;

    /// <summary>自动升级模式默认满级上限（当前为 100 级）。</summary>
    public const int DefaultMaxLevel = DutyCyclePlan.DefaultMaxLevel;

    /// <summary>Target level cap for auto-leveling (1..100, default 100; legacy 0 migrates to 100).</summary>
    public int AutoLevelTargetLevel { get; set; } = DefaultMaxLevel;

    /// <summary>按顺序练级。关闭后保留列表和各职业自定义等级。</summary>
    public bool LevelJobQueueEnabled { get; set; }
    /// <summary>遇到未解锁或无法换装的职业时跳过，关闭则停止队列。</summary>
    public bool SkipUnavailableLevelJobs { get; set; } = true;
    public List<DutyLevelJob> LevelJobs { get; set; } = [];

    public static bool CanLevelJob(byte id) =>
        (JobId)id is not (JobId.BlueMage or JobId.Beastmaster) && JobCatalog.Has((JobId)id);

    /// <summary>User-curated candidate list for AutoLevelCandidates mode.</summary>
    public List<DutyFlowAutoLevelCandidate> AutoLevelCandidates { get; set; } = [];

    /// <summary>Fixed NPC member IDs (used only when RosterStrategy is FixedRoster).</summary>
    public List<byte> FixedTrustMemberIds { get; set; } = [];

    /// <summary>Level-band duty selection rules evaluated top-to-bottom.</summary>
    public List<LevelBandDutyRule> LevelBandRules { get; set; } = [];

    /// <summary>Upper bound of the run count offered in the UI.</summary>
    public const int MaxTargetRunCount = 99;

    /// <summary>Target run count (0 means loop continuously, chosen explicitly by the user).</summary>
    public int TargetRunCount { get; set; } = 1;

    /// <summary>Duty Finder option: unrestricted party.</summary>
    public bool UnrestrictedParty { get; set; }

    /// <summary>Duty Finder option: level sync.</summary>
    public bool LevelSync { get; set; }

    /// <summary>Duty Finder option: minimum item level.</summary>
    public bool MinimalItemLevel { get; set; }

    /// <summary>Duty Finder option: silence echo.</summary>
    public bool SilenceEcho { get; set; }

    /// <summary>Automatic loot roll rule.</summary>
    public DutyLootRule LootRule { get; set; } = DutyLootRule.NeedThenGreed;

    /// <summary>在副本内开启首领场地的宝箱。</summary>
    public bool OpenBossChests { get; set; } = true;

    /// <summary>在副本内开启沿途可达的非首领宝箱。</summary>
    public bool OpenNonBossChests { get; set; } = true;

    /// <summary>Whether to auto-equip recommended gear before queueing.</summary>
    public bool AutoEquipRecommendedGear { get; set; } = true;

    /// <summary>当前计划的循环战备和可选军团服务。</summary>
    public DutyLoopOptions LoopOptions { get; set; } = new();

    /// <summary>Automatic gear repair policy.</summary>
    public DutyRepairMode RepairMode { get; set; } = DutyRepairMode.SelfThenNpc;

    /// <summary>Durability percentage threshold triggering repair (1..99).</summary>
    public int RepairThresholdPercent { get; set; } = 20;

    /// <summary>Max horizontal search radius for repair NPCs (yalms).</summary>
    public float NpcRepairSearchRangeYalms { get; set; } = 50f;

    /// <summary>Whether to auto-extract materia from fully spiritbonded gear.</summary>
    public bool AutoExtractMateria { get; set; }

    /// <summary>Automatic food item ID (0 disables).</summary>
    public uint FoodItemId { get; set; }

    /// <summary>Refresh food when remaining duration falls below this many seconds.</summary>
    public int FoodRefreshRemainingSec { get; set; } = 300;

    /// <summary>Delay before leaving a completed duty (seconds).</summary>
    public float ExitDutyDelaySec { get; set; } = 5f;

    /// <summary>Timeout before aborting due to no progress (seconds).</summary>
    public float StuckAbortTimeoutSec { get; set; } = 180f;

    /// <summary>Whether to automatically skip skippable cutscenes.</summary>
    public bool AutoSkipCutscene { get; set; } = true;

    /// <summary>Converts to <see cref="AEAssist4.Framework.MemApi.DutyQueueOptions"/>.</summary>
    public AEAssist4.Framework.MemApi.DutyQueueOptions ToDutyQueueOptions() => new(
        UnrestrictedParty: UnrestrictedParty,
        MinimalItemLevel: MinimalItemLevel,
        SilenceEcho: SilenceEcho,
        LevelSync: LevelSync,
        ExplorerMode: false,
        LootRule: (byte)LootRule);

    /// <summary>Normalizes ranges and nullable collections.</summary>
    public void Normalize()
    {
        PlanId = string.IsNullOrWhiteSpace(PlanId) ? DefaultPlanId : PlanId.Trim();
        DisplayName = string.IsNullOrWhiteSpace(DisplayName) ? PlanId : DisplayName.Trim();
        if (!Enum.IsDefined(EntryMode))
            EntryMode = DutyEntryMode.DutySupport;
        if (!Enum.IsDefined(RosterStrategy))
            RosterStrategy = DutyRosterStrategy.GameDefault;
        if (!Enum.IsDefined(SelectionMode) || SelectionMode == DutySelectionMode.AutoLevelCandidates)
            SelectionMode = DutySelectionMode.AutoByLevel;
        if (!Enum.IsDefined(LootRule))
            LootRule = DutyLootRule.NeedThenGreed;
        if (!Enum.IsDefined(RepairMode))
            RepairMode = DutyRepairMode.SelfThenNpc;
        TargetDutyKey ??= string.Empty;
        TargetSourceId = string.IsNullOrWhiteSpace(TargetSourceId) ? string.Empty : TargetSourceId.Trim();
        AutoLevelTargetLevel = AutoLevelTargetLevel <= 0
            ? DefaultMaxLevel
            : Math.Clamp(AutoLevelTargetLevel, 1, DefaultMaxLevel);
        LevelJobs ??= [];
        Span<bool> seenJobs = stackalloc bool[byte.MaxValue + 1];
        seenJobs.Clear();
        for (var i = 0; i < LevelJobs.Count; i++)
        {
            var entry = LevelJobs[i];
            if (!CanLevelJob(entry.JobId) || seenJobs[entry.JobId])
            {
                LevelJobs.RemoveAt(i--);
                continue;
            }
            seenJobs[entry.JobId] = true;
            if (entry.TargetLevel is < 0 or > DefaultMaxLevel)
                LevelJobs[i] = entry with { TargetLevel = Math.Clamp(entry.TargetLevel, 0, DefaultMaxLevel) };
        }
        AutoLevelCandidates ??= [];
        var seenCandidates = new HashSet<(string SourceId, uint TerritoryId, string DutyKey)>();
        var uniqueCandidates = new List<DutyFlowAutoLevelCandidate>(AutoLevelCandidates.Count);
        for (var i = 0; i < AutoLevelCandidates.Count; i++)
        {
            var candidate = AutoLevelCandidates[i];
            if (candidate is null)
                continue;
            candidate.Normalize();
            if (candidate.TerritoryId == 0u && candidate.DutyKey.Length == 0)
                continue;
            var dedupKey = (
                candidate.SourceId.ToLowerInvariant(),
                candidate.TerritoryId,
                candidate.TerritoryId != 0u ? string.Empty : candidate.DutyKey.ToLowerInvariant());
            if (seenCandidates.Add(dedupKey))
                uniqueCandidates.Add(candidate);
        }
        AutoLevelCandidates = uniqueCandidates;
        FixedTrustMemberIds ??= [];
        LevelBandRules ??= [];
        for (var i = 0; i < LevelBandRules.Count; i++)
        {
            LevelBandRules[i] ??= new LevelBandDutyRule();
            LevelBandRules[i].Normalize();
        }

        TargetRunCount = Math.Clamp(TargetRunCount, 0, MaxTargetRunCount);
        RepairThresholdPercent = Math.Clamp(RepairThresholdPercent, 1, 99);
        LoopOptions ??= new();
        LoopOptions.Normalize();
        NpcRepairSearchRangeYalms = float.IsFinite(NpcRepairSearchRangeYalms)
            ? Math.Clamp(NpcRepairSearchRangeYalms, 5f, 60f)
            : 50f;
        FoodRefreshRemainingSec = Math.Clamp(FoodRefreshRemainingSec, 30, 1800);
        ExitDutyDelaySec = float.IsFinite(ExitDutyDelaySec)
            ? Math.Clamp(ExitDutyDelaySec, 0f, 30f)
            : 5f;
        StuckAbortTimeoutSec = float.IsFinite(StuckAbortTimeoutSec)
            ? Math.Clamp(StuckAbortTimeoutSec, 30f, 600f)
            : 180f;
    }
}

/// <summary>Top-level persistent configuration for the pure-JSON DutyFlow automation module.</summary>
[Serializable]
public sealed class DutyFlowSettings
{
    /// <summary>SetPos 模式默认连续传送最小冷却秒数。</summary>
    public const float DefaultSetPosCooldownSec = 0.25f;

    /// <summary>SetPos 模式允许配置的最小冷却秒数。</summary>
    public const float MinSetPosCooldownSec = 0.10f;

    /// <summary>SetPos 模式允许配置的最大冷却秒数。</summary>
    public const float MaxSetPosCooldownSec = 2.0f;

    /// <summary>Whether automated duty flow is running; always reset to false on startup.</summary>
    public bool Enabled { get; set; }

    /// <summary>宏观移动方式（默认 Navex 寻路；可选副本内 SetPos 直接传送）。</summary>
    public DutyFlowMovementMode MovementMode { get; set; } = DutyFlowMovementMode.Navex;

    /// <summary>SetPos 模式下两次坐标传送之间的最小间隔秒数（0.10..2.00）。</summary>
    public float SetPosCooldownSec { get; set; } = DefaultSetPosCooldownSec;

    /// <summary>SetPos 模式下在落向战斗或远距离路点前先高空悬停拉取滞后的亲信 NPC（默认开启）。</summary>
    public bool SetPosPullNpc { get; set; } = true;

    /// <summary>Active run plan identifier.</summary>
    public string ActiveRunPlanId { get; set; } = DutyRunPlan.DefaultPlanId;

    /// <summary>All persisted run plans.</summary>
    public List<DutyRunPlan> RunPlans { get; set; } = [];

    /// <summary>Optional custom flows directory override (empty uses Duties/flows/).</summary>
    public string CustomFlowsDirectory { get; set; } = string.Empty;

    /// <summary>Whether to render the compact in-duty floating status island overlay (default off).</summary>
    public bool ShowInDutyOverlay { get; set; }

    /// <summary>Whether to render 3D in-scene waypoint, navigation polyline, and combat positioning debug guides inside duties (default off).</summary>
    public bool ShowWaypoints3D { get; set; }

    /// <summary>Whether to enable automatic in-combat positioning and engagement during 4-man non-boss dungeon pulls (and out-of-range boss arenas) while DutyFlow is running.</summary>
    public bool EnableNonBossCombatMovement { get; set; } = true;

    /// <summary>User-configured third-party Trust/DutyFlow configuration repository sources.</summary>
    public List<DutyFlowRepositorySourceEntry> RepositorySources { get; set; } = [];

    /// <summary>Installed third-party Trust/DutyFlow repository package IDs explicitly disabled by the user.</summary>
    public List<string> DisabledRepositoryPackages { get; set; } = [];

    /// <summary>Normalizes nullable collections and bounds.</summary>
    public DutyFlowSettings Normalize()
    {
        RunPlans ??= [];
        var seenPlanIds = new HashSet<string>(StringComparer.Ordinal);
        var uniquePlans = new List<DutyRunPlan>(RunPlans.Count);
        for (var i = 0; i < RunPlans.Count; i++)
        {
            var plan = RunPlans[i];
            if (plan is null)
                continue;
            plan.Normalize();
            if (seenPlanIds.Add(plan.PlanId))
                uniquePlans.Add(plan);
        }
        RunPlans = uniquePlans;

        if (RunPlans.Count == 0)
            RunPlans.Add(CreateDefaultRunPlan());

        ActiveRunPlanId ??= string.Empty;
        if (!RunPlans.Exists(p => string.Equals(p.PlanId, ActiveRunPlanId, StringComparison.Ordinal)))
            ActiveRunPlanId = RunPlans[0].PlanId;

        CustomFlowsDirectory ??= string.Empty;
        if (!Enum.IsDefined(MovementMode))
            MovementMode = DutyFlowMovementMode.Navex;
        SetPosCooldownSec = float.IsFinite(SetPosCooldownSec)
            ? Math.Clamp(SetPosCooldownSec, MinSetPosCooldownSec, MaxSetPosCooldownSec)
            : DefaultSetPosCooldownSec;

        RepositorySources ??= [];
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var uniqueSources = new List<DutyFlowRepositorySourceEntry>(RepositorySources.Count);
        for (var i = 0; i < RepositorySources.Count; i++)
        {
            var src = RepositorySources[i];
            if (src is null)
                continue;
            src.Normalize();
            if (src.Url.Length == 0)
                continue;
            if (seenUrls.Add(src.Url))
                uniqueSources.Add(src);
        }
        RepositorySources = uniqueSources;

        DisabledRepositoryPackages ??= [];
        var seenDisabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var uniqueDisabled = new List<string>(DisabledRepositoryPackages.Count);
        for (var i = 0; i < DisabledRepositoryPackages.Count; i++)
        {
            var rawId = DisabledRepositoryPackages[i];
            if (string.IsNullOrWhiteSpace(rawId))
                continue;
            var trimmedId = rawId.Trim();
            if (seenDisabled.Add(trimmedId))
                uniqueDisabled.Add(trimmedId);
        }
        DisabledRepositoryPackages = uniqueDisabled;

        return this;
    }

    /// <summary>Gets the active run plan (normalizing if needed).</summary>
    public DutyRunPlan GetActiveRunPlan()
    {
        Normalize();
        for (var i = 0; i < RunPlans.Count; i++)
        {
            if (string.Equals(RunPlans[i].PlanId, ActiveRunPlanId, StringComparison.Ordinal))
                return RunPlans[i];
        }

        return RunPlans[0];
    }

    /// <summary>Creates a clean default run plan without hard-coded legacy catalog references.</summary>
    public static DutyRunPlan CreateDefaultRunPlan()
    {
        var plan = new DutyRunPlan
        {
            PlanId = DutyRunPlan.DefaultPlanId,
            DisplayName = "default-plan",
            EntryMode = DutyEntryMode.DutySupport,
            SelectionMode = DutySelectionMode.AutoByLevel,
            RosterStrategy = DutyRosterStrategy.GameDefault
        };
        plan.Normalize();
        return plan;
    }
}
