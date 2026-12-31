using System.Numerics;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>自动升级候选列表准入评估、择优排序与外层状态机自动切本单元测试。</summary>
public sealed class DutyFlowAutoLevelCandidatesTests
{
    private sealed class StubFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities { get; set; } =
            DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    private sealed class StubPrepPort : IDutyPrepPort
    {
        public DutyDurabilitySnapshot ReadDurability(int thresholdPercent) => new(12, 100, 0, false);
        public DutyFlowPortResult EquipRecommendedGear() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult RequestSelfRepair() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult AdvanceNpcRepair(ulong npcObjectId) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult CloseNpcRepair() => DutyFlowPortResult.Succeeded;
        public bool IsRepairConfirmed(in DutyDurabilitySnapshot before, in DutyDurabilitySnapshot after) => true;
        public bool HasExtractableMateria() => false;
        public DutyFlowPortResult RequestExtractMateria() => DutyFlowPortResult.Succeeded;
        public bool IsMateriaExtractionConfirmed() => true;
        public DutyFlowPortResult TryUseConsumable(uint itemId, ulong playerGameObjectId) => DutyFlowPortResult.Succeeded;
    }

    private sealed class StubCyclePort : IDutyCyclePort
    {
        public bool IsLevelingDungeon(uint contentFinderConditionId) => false;
        public DutyFlowPortResult OpenDutyPanel(DutyEntryMode entryMode) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult QueueDuty(DutyEntryMode entryMode, uint contentFinderConditionId, ReadOnlySpan<byte> trustMemberIds, in DutyQueueOptions options) => DutyFlowPortResult.Succeeded;
        public DutyQueueState GetQueueState() => DutyQueueState.Idle;
        public void CancelQueue() { }
        public DutyFlowPortResult ConfirmDutyEntry() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult LeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
        public int CopyPendingLoot(Span<DutyPendingLootItem> destination) => 0;
        public DutyFlowPortResult RollLoot(int slotIndex, DutyLootAction action) => DutyFlowPortResult.Succeeded;
    }

    private static DutyFlowDocument MakeDoc(
        uint territoryId,
        uint cfcId,
        string dutyKey,
        int minLevel,
        bool supportsTrust = true,
        bool supportsDutySupport = true,
        bool requiresDirectTeleport = false) => new()
    {
        TerritoryId = territoryId,
        ContentFinderConditionId = cfcId,
        DutyKey = dutyKey,
        DisplayName = dutyKey,
        MinLevel = minLevel,
        PartySize = 4,
        SupportsTrust = supportsTrust,
        SupportsDutySupport = supportsDutySupport,
        SupportsDutyFinder = true,
        RequiresDirectTeleport = requiresDirectTeleport,
        Nodes = [new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(10f, 1f, 0f) }]
    };

    [Fact]
    public void EvaluatorReportsAllBlockReasonsAndAppliesPriorityTieBreaks()
    {
        var docs = new Dictionary<(string Source, uint Terr), DutyFlowDocument>
        {
            [("builtin", 837u)] = MakeDoc(837u, 676u, "d01holminster", minLevel: 71),
            [("repo:ext", 837u)] = MakeDoc(837u, 676u, "d01holminster", minLevel: 71, requiresDirectTeleport: true),
            [("builtin", 821u)] = MakeDoc(821u, 649u, "d02dohn_mheg", minLevel: 73),
            [("builtin", 823u)] = MakeDoc(823u, 651u, "d03qitana_ravel", minLevel: 75),
            [("builtin", 952u)] = MakeDoc(952u, 783u, "d01tower_of_zot", minLevel: 81),
            [("builtin", 1040u)] = MakeDoc(1040u, 6u, "d06haukke", minLevel: 28, supportsTrust: false, supportsDutySupport: true),
        };

        var ilvlReq = new Dictionary<uint, int>
        {
            [676u] = 370,
            [649u] = 380,
            [651u] = 370,
            [783u] = 500,
        };
        var locked = new HashSet<uint> { 651u };

        var candidates = new List<DutyFlowCandidateSpec>
        {
            new("builtin", 837u, 676u, "d01holminster", Enabled: false),          // Disabled
            new("repo:missing", 999u, 999u, "missing_duty", Enabled: true),       // FlowMissing
            new("builtin", 1040u, 6u, "d06haukke", Enabled: true),                // EntryModeUnsupported (Trust)
            new("repo:ext", 837u, 676u, "d01holminster", Enabled: true),          // DirectTeleportRequired (no DirectTeleport cap)
            new("builtin", 952u, 783u, "d01tower_of_zot", Enabled: true),         // LevelTooLow (player 75 < 81)
            new("builtin", 821u, 649u, "d02dohn_mheg", Enabled: true),            // ItemLevelTooLow (player iLvl 375 < 380)
            new("builtin", 823u, 651u, "d03qitana_ravel", Enabled: true),         // NotUnlocked (cfc 651 locked)
            new("builtin", 837u, 676u, "d01holminster", Enabled: true),           // Eligible (Lv 71, iLvl 370) -> Selected!
        };

        var evals = new List<DutyFlowCandidateEvaluation>();
        var selectedIdx = DutyFlowCandidateEvaluator.EvaluateCandidates(
            candidates,
            spec => docs.TryGetValue((spec.SourceId, spec.TerritoryId), out var d) ? d : null,
            DutyEntryMode.Trust,
            playerLevel: 75,
            playerItemLevel: 375,
            autoLevelTargetLevel: 90,
            hostCapabilities: DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn,
            dutyItemLevelRequired: cfc => ilvlReq.TryGetValue(cfc, out var r) ? r : 0,
            isDutyUnlocked: cfc => !locked.Contains(cfc),
            destination: evals);

        Assert.Equal(7, selectedIdx);
        Assert.Equal(DutyFlowCandidateBlockReason.Disabled, evals[0].BlockReason);
        Assert.Equal(DutyFlowCandidateBlockReason.FlowMissing, evals[1].BlockReason);
        Assert.Equal(DutyFlowCandidateBlockReason.EntryModeUnsupported, evals[2].BlockReason);
        Assert.Equal(DutyFlowCandidateBlockReason.DirectTeleportRequired, evals[3].BlockReason);
        Assert.Equal(DutyFlowCandidateBlockReason.LevelTooLow, evals[4].BlockReason);
        Assert.Equal(DutyFlowCandidateBlockReason.ItemLevelTooLow, evals[5].BlockReason);
        Assert.Equal(DutyFlowCandidateBlockReason.NotUnlocked, evals[6].BlockReason);
        Assert.True(evals[7].IsEligible);
        Assert.True(evals[7].IsSelected);
        Assert.Equal(DutyFlowCandidateBlockReason.None, evals[7].BlockReason);
    }

    [Fact]
    public void EvaluatorTieBreaksByMinLevelThenItemLevelThenUserListOrder()
    {
        var docs = new Dictionary<(string Source, uint Terr), DutyFlowDocument>
        {
            [("repo:ext", 837u)] = MakeDoc(837u, 676u, "d01holminster", minLevel: 71, requiresDirectTeleport: true),
            [("builtin", 837u)] = MakeDoc(837u, 676u, "d01holminster", minLevel: 71),
            [("builtin", 1048u)] = MakeDoc(1048u, 830u, "t_w1d5_1048", minLevel: 71),
            [("builtin", 821u)] = MakeDoc(821u, 649u, "d02dohn_mheg", minLevel: 73),
        };
        var ilvlReq = new Dictionary<uint, int>
        {
            [676u] = 370,
            [830u] = 385, // higher required iLvl at same MinLevel=71
            [649u] = 380,
        };

        var caps = DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.DirectTeleport;

        // 1. Same MinLevel=71, same iLvl=370 -> earliest index in list wins (repo:pro before builtin).
        var order1 = new List<DutyFlowCandidateSpec>
        {
            new("repo:ext", 837u, 676u, "d01holminster"),
            new("builtin", 837u, 676u, "d01holminster"),
        };
        Assert.True(DutyFlowCandidateEvaluator.SelectBestCandidate(
            order1, s => docs[(s.SourceId, s.TerritoryId)], DutyEntryMode.DutySupport, 72, 400, 0, caps, c => ilvlReq[c], null, out var pick1));
        Assert.Equal("repo:ext", pick1.Spec.SourceId);

        // 2. Same MinLevel=71, higher required iLvl (385 vs 370) wins.
        var order2 = new List<DutyFlowCandidateSpec>
        {
            new("repo:ext", 837u, 676u, "d01holminster"),
            new("builtin", 1048u, 830u, "t_w1d5_1048"),
        };
        Assert.True(DutyFlowCandidateEvaluator.SelectBestCandidate(
            order2, s => docs[(s.SourceId, s.TerritoryId)], DutyEntryMode.DutySupport, 72, 400, 0, caps, c => ilvlReq[c], null, out var pick2));
        Assert.Equal(1048u, pick2.Spec.TerritoryId);

        // 3. Higher MinLevel (73 vs 71) beats higher iLvl at lower MinLevel.
        var order3 = new List<DutyFlowCandidateSpec>
        {
            new("builtin", 1048u, 830u, "t_w1d5_1048"),
            new("builtin", 821u, 649u, "d02dohn_mheg"),
        };
        Assert.True(DutyFlowCandidateEvaluator.SelectBestCandidate(
            order3, s => docs[(s.SourceId, s.TerritoryId)], DutyEntryMode.DutySupport, 73, 400, 0, caps, c => ilvlReq[c], null, out var pick3));
        Assert.Equal(821u, pick3.Spec.TerritoryId);
    }

    [Fact]
    public void OrchestratorAutoLevelCandidatesSwitchesAsPlayerLevelsAndStopsAtTargetLevel()
    {
        var flowPort = new StubFlowPort { Capabilities = DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn | DutyFlowCapabilities.DirectTeleport };
        var engine = new DutyFlowEngine(flowPort);
        var catalog = new DutyFlowCatalog();
        var prep = new PrepAndRecoveryPlanner(new StubPrepPort());
        var cyclePort = new StubCyclePort(); // IsLevelingDungeon returns false -> verifies user-curated candidates are NOT filtered by LevelingRoulette!
        var orchestrator = new DutyCycleOrchestrator(catalog, cyclePort, prep, engine);

        var docs = new Dictionary<(string, uint), DutyFlowDocument>
        {
            [("repo:ext", 837u)] = MakeDoc(837u, 676u, "d01holminster", minLevel: 71, requiresDirectTeleport: true),
            [("builtin", 821u)] = MakeDoc(821u, 649u, "d02dohn_mheg", minLevel: 73),
        };

        var plan = new DutyCyclePlan
        {
            EntryMode = DutyEntryMode.DutySupport,
            SelectionMode = DutySelectionMode.AutoLevelCandidates,
            AutoLevelTargetLevel = 75,
            TargetRunCount = 0,
            AutoLevelCandidates =
            [
                new DutyFlowCandidateSpec("repo:ext", 837u, 676u, "d01holminster"),
                new DutyFlowCandidateSpec("builtin", 821u, 649u, "d02dohn_mheg"),
            ]
        };

        // At Lv 72 -> selects repo:pro 837 (ignores IsLevelingDungeon=false).
        Assert.True(orchestrator.TrySelectDutyForLevel(
            plan, 72, 400, _ => 370, _ => true, s => docs[(s.SourceId, s.TerritoryId)],
            out var doc72, out var cfc72, out var src72, out var err72));
        Assert.Equal(string.Empty, err72);
        Assert.Equal(837u, doc72.TerritoryId);
        Assert.Equal(676u, cfc72);
        Assert.Equal("repo:ext", src72);

        // At Lv 73 -> upgrades to builtin 821.
        Assert.True(orchestrator.TrySelectDutyForLevel(
            plan, 73, 400, _ => 380, _ => true, s => docs[(s.SourceId, s.TerritoryId)],
            out var doc73, out var cfc73, out var src73, out _));
        Assert.Equal(821u, doc73.TerritoryId);
        Assert.Equal(649u, cfc73);
        Assert.Equal("builtin", src73);

        // At Lv 75 (AutoLevelTargetLevel reached) -> Tick transitions cleanly to Finished!
        orchestrator.Start(plan, nowSec: 0f);
        var step = orchestrator.Tick(new DutyCycleContext
        {
            PlayerLevel = 75,
            PlayerItemLevel = 420,
            DutyItemLevelRequired = _ => 380,
            IsDutyUnlocked = _ => true,
            ResolveCandidateFlow = s => docs[(s.SourceId, s.TerritoryId)],
            FlowContext = new DutyFlowContext { NowSec = 0.5f, InDuty = false, PlayerPosition = Vector3.Zero }
        });
        Assert.Equal(DutyCycleState.Finished, step.State);
    }

    [Fact]
    public void UnifiedAutoByLevelUsesCandidatesWhenConfiguredAndCapsAtLevel100ByDefault()
    {
        var flowPort = new StubFlowPort { Capabilities = DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn };
        var engine = new DutyFlowEngine(flowPort);
        var catalog = new DutyFlowCatalog();
        var prep = new PrepAndRecoveryPlanner(new StubPrepPort());
        var cyclePort = new StubCyclePort();
        var orchestrator = new DutyCycleOrchestrator(catalog, cyclePort, prep, engine);

        var docs = new Dictionary<(string, uint), DutyFlowDocument>
        {
            [("builtin", 837u)] = MakeDoc(837u, 676u, "d01holminster", minLevel: 71),
            [("builtin", 821u)] = MakeDoc(821u, 649u, "d02dohn_mheg", minLevel: 73),
        };

        // 合并后的自动升级模式（SelectionMode = AutoByLevel，TargetLevel = 0 按默认满级 100 处理）
        var plan = new DutyCyclePlan
        {
            EntryMode = DutyEntryMode.DutySupport,
            SelectionMode = DutySelectionMode.AutoByLevel,
            AutoLevelTargetLevel = 0,
            TargetRunCount = 0,
            AutoLevelCandidates =
            [
                new DutyFlowCandidateSpec("builtin", 837u, 676u, "d01holminster"),
                new DutyFlowCandidateSpec("builtin", 821u, 649u, "d02dohn_mheg"),
            ]
        };

        Assert.True(orchestrator.TrySelectDutyForLevel(
            plan, 74, 400, _ => 380, _ => true, s => docs[(s.SourceId, s.TerritoryId)],
            out var picked, out var cfc, out var src, out var err));
        Assert.Equal(string.Empty, err);
        Assert.Equal(821u, picked.TerritoryId);
        Assert.Equal(649u, cfc);
        Assert.Equal("builtin", src);

        // 满级 100 时即使 AutoLevelTargetLevel 遗留为 0，也应立即正常结束，不再排本。
        orchestrator.Start(plan, nowSec: 0f);
        var capped = orchestrator.Tick(new DutyCycleContext
        {
            PlayerLevel = 100,
            PlayerItemLevel = 700,
            DutyItemLevelRequired = _ => 380,
            IsDutyUnlocked = _ => true,
            ResolveCandidateFlow = s => docs[(s.SourceId, s.TerritoryId)],
            FlowContext = new DutyFlowContext { NowSec = 0.5f, InDuty = false, PlayerPosition = Vector3.Zero }
        });
        Assert.Equal(DutyCycleState.Finished, capped.State);
    }
}
