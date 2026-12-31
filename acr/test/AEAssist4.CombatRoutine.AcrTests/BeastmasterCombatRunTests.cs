using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过宿主动态装载驯兽师包并验证 Lv 1–50 循环、兽心协作连击、控制面命令与减伤回调。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class BeastmasterCombatRunTests
{
    private const ulong Enemy = 10;
    private const string PackageFolder = "BeastmasterAI";
    private const string RotationKey = "AEAssist.ACR.BeastmasterAI::ai.bst";

    private const uint SmashId = 44879;
    private const uint CaptureId = 44880;
    private const uint Battlehorn1Id = 44881;
    private const uint BiteId = 44883;
    private const uint MountainBusterId = 44884;
    private const uint ShieldSplitterId = 44885;
    private const uint BeastTechId = 44886;
    private const uint ColdWindId = 44887;
    private const uint SpinningAxeId = 44888;
    private const uint GaleAxeId = 44889;
    private const uint ReleaseId = 44890;
    private const uint FinalStingId = 44891;
    private const uint Battlehorn2Id = 44892;
    private const uint ShieldBashId = 44893;
    private const uint Battlehorn3Id = 44894;
    private const uint BorrowId = 44895;
    private const uint CheeringId = 44904;
    private const uint EncouragementId = 44905;
    private const uint SignatureMoveId = 47093;

    private const uint KinshipStatusId = 4601;
    private const uint InstinctBeastStatusId = 4602;
    private const uint CapturableDebuffStatusId = 4626;

    [Fact]
    public void JobDefinitionMetadataCustomFieldsAndTimelineReadWork()
    {
        var pack = JobCatalog.For(JobId.Beastmaster)!;
        Assert.Equal("beastmaster", pack.Id);
        Assert.Equal(JobId.Beastmaster, pack.Job);
        Assert.Equal(JobGaugeKind.Beastmaster, pack.GaugeKind);
        Assert.Equal(24, pack.World.ActionsForLevel(50).Count);

        Assert.Equal(AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.ComputeFactsHash(), pack.FactsHash);

        var expectedFields = new (string Name, int Min, int Max)[]
        {
            ("tpGauge", 0, 250),
            ("petTpGauge", 0, 250),
            ("activeBattlehorn", 0, 3),
            ("currentAffinity", 0, 6),
            ("chainCount", 0, 10),
            ("naturalInstinct", 0, 3),
            ("masteredInstinct", 0, 3)
        };
        Assert.Equal(expectedFields.Length, pack.World.CustomGaugeFields.Count);
        for (var i = 0; i < expectedFields.Length; i++)
        {
            var meta = pack.World.CustomGaugeFields[i];
            Assert.Equal(i, meta.Slot);
            Assert.Equal(expectedFields[i].Name, meta.Name);
            Assert.Equal(expectedFields[i].Min, meta.MinValue);
            Assert.Equal(expectedFields[i].Max, meta.MaxValue);
        }

        var model = pack.World.CreateGaugeModel();
        var gauge = new BeastmasterGauge(250, 240, 150, 2, 1, BeastmasterAffinity.Rampant, 4, 0x12, 0x0B);
        Assert.True(pack.Client.TryReadGauge(new StubGaugeSource(gauge), out var payload));
        model.SetPayload(in payload);

        Assert.True(model.TryReadCustomField(0, out var tp) && tp == 250);
        Assert.True(model.TryReadCustomField(1, out var petTp) && petTp == 240);
        Assert.True(model.TryReadCustomField(2, out var horn) && horn == 2);
        Assert.True(model.TryReadCustomField(3, out var affinity) && affinity == (int)BeastmasterAffinity.Rampant);
        Assert.True(model.TryReadCustomField(4, out var chain) && chain == 4);
        Assert.True(model.TryReadCustomField(5, out var natural) && natural == 3);
        Assert.True(model.TryReadCustomField(6, out var mastered) && mastered == 2);

        Assert.True(model.TryWriteCustomField(5, 1));
        Assert.True(model.TryWriteCustomField(6, 3));
        var cloned = model.Clone();
        Assert.True(cloned.TryReadCustomField(5, out var clonedNatural) && clonedNatural == 1);
        Assert.True(cloned.TryReadCustomField(6, out var clonedMastered) && clonedMastered == 3);

        var readPayload = model.GetPayload();
        Assert.True(pack.Client.TryReadTimelineField(in readPayload, "naturalInstinct", out var tlNat) && tlNat == 1);
        Assert.True(pack.Client.TryReadTimelineField(in readPayload, "masteredInstinct", out var tlMast) && tlMast == 3);
        Assert.Equal(7, pack.Client.StatsDebugFields.Count);
    }

    [Fact]
    public void RallyWaitsForThreeStacksAtLevelCap()
    {
        foreach (var stacks in new byte[] { 1, 3 })
        {
            var world = World();
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
            {
                Beastmaster = new BeastmasterGauge(0, 0, 0, 1, 0, BeastmasterAffinity.None, 0, 0, (byte)(stacks << 2))
            });
            var attempts = Run(world, 3_000);
            Assert.Equal(stacks == 3, attempts.Any(a => a.ActualId == EncouragementId));
        }
    }

    [Theory]
    [InlineData(4599u, 44933u, true)]
    [InlineData(4600u, 44932u, true)]
    [InlineData(4600u, SmashId, false)]
    public void FullTpUsesOppositeAffinityAndRespectsAoe(uint status, uint expected, bool aoe)
    {
        var world = World();
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
        {
            Beastmaster = new BeastmasterGauge(250, 0, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0)
        });
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, status, world.Player.ObjectId, 7_000, 1)]);
        var attempts = RunWithTimeline(world, null, 2_000, (_, _) => App.Resolve<ICombatRoutineService>().IsAoeEnabled = aoe);
        Assert.Equal(expected, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Theory]
    [InlineData(MountainBusterId, 44930u)]
    [InlineData(ColdWindId, 44931u)]
    [InlineData(SpinningAxeId, 44932u)]
    [InlineData(GaleAxeId, 44933u)]
    public void FullTpAloneUpgradesAnAxeAndAppliesItsActualArea(uint canonical, uint upgraded)
    {
        var world = World();
        foreach (byte tp in new byte[] { 99, 100, 249, 250 })
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
            {
                Beastmaster = new BeastmasterGauge { TpGauge = tp }
            });
            Assert.Equal(tp == 250 ? upgraded : canonical, world.CheckActionChange(canonical));
            Assert.Equal(tp >= 100, world.AreUseConditionsMet(canonical));
            Assert.Equal(tp == 250, world.AreUseConditionsMet(upgraded));
        }

        var line = canonical == GaleAxeId;
        Assert.Equal(line ? 10f : 25f, world.GetActionRange(canonical));
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 10_000, 10_000, false),
            Entity(Enemy, CombatEntityCategory.Hostile, new(0, 0, 9), 10_000, 10_000, false),
            Entity(Enemy + 1, CombatEntityCategory.Hostile, new(0, 0, 1), 10_000, 10_000, false),
            Entity(Enemy + 2, CombatEntityCategory.Hostile, new(6, 0, 9), 10_000, 10_000, false),
            Entity(Enemy + 3, CombatEntityCategory.Hostile, new(2.1f, 0, 9), 10_000, 10_000, false)
        ]);
        Assert.True(world.TryUseAction(world.CheckActionChange(canonical), AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);

        var hits = world.DamageLog.Where(hit => hit.SourceId == upgraded).ToArray();
        Assert.Equal(1_200f, Assert.Single(hits, hit => hit.TargetObjectId == Enemy).Potency);
        ulong[] expected = line ? [Enemy, Enemy + 1] : [Enemy, Enemy + 2, Enemy + 3];
        Assert.Equal(expected, hits.Select(hit => hit.TargetObjectId).Order());
        Assert.Equal(canonical, world.CheckActionChange(canonical));
    }

    [Fact]
    public void CountdownSummonsBattlehornOnceAtThreeSecondsWithoutAnEnemyTarget()
    {
        var world = BeforePull(4_000);

        var summon = Assert.Single(Run(world, 3_900));
        Assert.Equal(Battlehorn1Id, summon.ActualId);
        Assert.Equal(world.Player.ObjectId, summon.TargetObjectId);
        Assert.Equal(1_000L, summon.SubmittedAtMs);
        Assert.True(world.TryReadGauge(out var gauge));
        Assert.True(gauge.Beastmaster is { ActiveBattlehorn: 1 });
    }

    [Fact]
    public void CountdownDoesNotReplaceAnActiveFamiliar()
    {
        var world = BeforePull(3_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
        {
            Beastmaster = new BeastmasterGauge { ActiveBattlehorn = 2 }
        });

        Assert.Empty(Run(world, 2_900));
    }

    [Fact]
    public void BattlehornComingOffCooldownAfterCountdownDoesNotTriggerAnIdleSummon()
    {
        var world = BeforePull(1_000);
        world.PutOnRecast(Battlehorn1Id, elapsedMs: 0);

        Assert.Empty(Run(world, 3_000));
    }

    private static SimulatedCombatWorld BeforePull(int countdownMs)
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = countdownMs });
        world.SetCurrentTarget(null);
        var self = world.Entities[0];
        world.SetEntities([self with { Snapshot = self.Snapshot with { InCombat = false } }]);
        return world;
    }

    [Fact]
    public void AutoSummonsBattlehorn1AndExecutes123ComboToBuildTpAndPetTp()
    {
        var world = World(50);
        var attempts = Run(world, 12_000);

        Assert.Contains(attempts, a => a.ActualId == Battlehorn1Id);
        var gcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();
        Assert.Contains(SmashId, gcds);
        Assert.Contains(BiteId, gcds);
        Assert.Contains(ShieldSplitterId, gcds);

        var firstSmashIndex = Array.IndexOf(gcds, SmashId);
        Assert.True(firstSmashIndex >= 0);
        Assert.True(gcds.Length >= firstSmashIndex + 3);
        Assert.Equal(new[] { SmashId, BiteId, ShieldSplitterId }, gcds.Skip(firstSmashIndex).Take(3));
    }

    [Fact]
    public void InstinctualComboSequencesAffinitiesAndWeavesSignatureMoveAndSupportOgcds()
    {
        var world = World(50);
        var attempts = Run(world, 45_000);

        var axes = attempts
            .Where(a => a.ActualId is MountainBusterId or ColdWindId or SpinningAxeId or GaleAxeId
                or 44930u or 44931u or 44932u or 44933u)
            .Select(a => a.ActualId)
            .ToArray();
        Assert.True(axes.Length >= 4,
            $"Expected >= 4 instinctual axes, got {axes.Length}. Log: {string.Join(", ", attempts.Select(a => $"{a.ActualId}@{a.SubmittedAtMs}"))}");
        Assert.True(axes[0] is MountainBusterId or 44930u, $"Unexpected opening axe: {axes[0]}");
        Assert.True(axes.Distinct().Count() >= 2, $"Expected multiple affinity axes in sequence, got [{string.Join(", ", axes)}].");
        Assert.True(attempts.Count(a => a.ActualId == SignatureMoveId) >= 2);
        Assert.Contains(attempts, a => a.ActualId == ReleaseId);
        Assert.Contains(attempts, a => a.ActualId == BorrowId);
        Assert.Contains(attempts, a => a.ActualId == ShieldBashId);
        Assert.Contains(attempts, a => a.ActualId == EncouragementId);
        Assert.Contains(attempts, a => a.ActualId == CheeringId);
    }

    [Theory]
    [InlineData(1, new uint[] { SmashId }, new uint[] { Battlehorn1Id })]
    [InlineData(4, new uint[] { SmashId, BiteId, MountainBusterId }, new uint[] { Battlehorn1Id })]
    [InlineData(12, new uint[] { SmashId, BiteId, ShieldSplitterId, MountainBusterId }, new uint[] { Battlehorn1Id, SignatureMoveId })]
    public void LevelSyncRestrictsActionsToCurrentLevel(byte level, uint[] expectedGcds, uint[] expectedOgcds)
    {
        var world = World(level);
        var attempts = Run(world, 22_000);

        foreach (var id in expectedGcds)
            Assert.Contains(attempts, a => a.ActualId == id);
        foreach (var id in expectedOgcds)
            Assert.Contains(attempts, a => a.ActualId == id);

        if (level < 12)
            Assert.DoesNotContain(attempts, a => a.ActualId == ShieldSplitterId);
        if (level < 28)
            Assert.DoesNotContain(attempts, a => a.ActualId == EncouragementId);
        if (level < 40)
            Assert.DoesNotContain(attempts, a => a.ActualId == CheeringId);
    }

    [Fact]
    public void StandardizedCommandsAndMitigationCallbackWorkAsSpecified()
    {
        var pack = JobCatalog.For(JobId.Beastmaster)!;
        var (info, _, frozen, manifest) = LoadPackageAndExport();

        Assert.Equal("ai.bst", info.RotationId.Value);
        Assert.Equal((byte)1, info.MinLevel);
        Assert.Equal((byte)50, info.MaxLevel);

        string[] expectedCommands = ["util.battlehorn_1", "util.battlehorn_2", "util.battlehorn_3", "mit.self.borrow"];
        foreach (var cmd in expectedCommands)
        {
            Assert.Contains(cmd, manifest.CommandNames);
            var registered = Assert.Single(frozen.Commands, c => c.Name == cmd);
            Assert.NotNull(registered.Spec);
            Assert.False(string.IsNullOrWhiteSpace(registered.Spec.Summary));
        }

        Assert.Contains("tpGauge", manifest.JobGaugeFields);
        Assert.Contains("petTpGauge", manifest.JobGaugeFields);

        var emptyCtx = new NamedCommandContext(0, default);
        var frame = BuildFrameForPack(frozen.ActionCatalog, KinshipStatusId);

        var horn2 = frozen.CommandHandlers["util.battlehorn_2"](frame, emptyCtx);
        Assert.Equal(NamedCommandOutcome.Execute, horn2.Outcome);
        Assert.Equal("battlehorn-2", horn2.Intent.ActionKey.Value);

        var borrowCmd = frozen.CommandHandlers["mit.self.borrow"](frame, emptyCtx);
        Assert.Equal(NamedCommandOutcome.Execute, borrowCmd.Outcome);
        Assert.Equal("borrow", borrowCmd.Intent.ActionKey.Value);

        Assert.NotNull(frozen.Mitigation);
        var request = new MitigationRequest(Enemy, 0u, frame.Header.SampledAtMs + 2_000) { MarkerKind = DamageMarkerKind.Stack };
        var borrowMit = frozen.Mitigation!(frame, new StubCallbackContext(), request);
        Assert.NotNull(borrowMit);
        Assert.Equal("borrow", borrowMit!.Value.ActionKey.Value);

        var beastTechFrame = BuildFrameForPack(frozen.ActionCatalog, InstinctBeastStatusId) with
        {
            AutoMitigationEnabled = true,
            ExecutionWindow = default(ExecutionWindow) with { CanSubmitGcd = true }
        };
        var gcd = frozen.ResolverHandlers[Assert.Single(frozen.Resolvers, r => r.Lane == ResolverLane.Gcd).Key];
        var context = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            ["auto-capture"] = SettingValue.FromBool(false),
            ["auto-beast-tech"] = SettingValue.FromBool(false)
        });
        // 借用后宿主已将本次机制去重，不依赖第二次回调。
        var followUp = gcd(beastTechFrame, context);
        Assert.Equal("beast-tech", followUp.Intent.ActionKey.Value);
        Assert.Equal(ActionKind.Gcd, followUp.Intent.Kind);
        Assert.Null(frozen.Mitigation(beastTechFrame, context, request));
        Assert.Equal("beast-tech", gcd(beastTechFrame, context).Intent.ActionKey.Value);
        Assert.NotEqual("beast-tech", gcd(beastTechFrame with { AutoMitigationEnabled = false }, context).Intent.ActionKey.Value);
        var late = beastTechFrame with { Header = new(request.ImpactAtMs - 500, 1, 1) };
        Assert.NotEqual("beast-tech", gcd(late, context).Intent.ActionKey.Value);

        Assert.NotNull(pack);
    }

    [Fact]
    public void OptInCaptureAndFinalStingStayOffByDefaultAndActivateWhenEnabled()
    {
        var defaultWorld = World(50, enemyHp: 20, enemyMaxHp: 100, isDummy: false);
        var defaultSchedule = new TimelineSchedule(lengthMs: 12_000, segments: [], dotBlacklist: [], targets: [], burstWindows: []);
        var defaultAttempts = RunWithTimeline(defaultWorld, defaultSchedule, 11_000, null);
        Assert.DoesNotContain(defaultAttempts, a => a.ActualId == CaptureId);
        Assert.DoesNotContain(defaultAttempts, a => a.ActualId == FinalStingId);

        var enabledWorld = World(50, enemyHp: 20, enemyMaxHp: 100, isDummy: false);
        var enabledAttempts = RunWithTimeline(
            enabledWorld,
            defaultSchedule,
            11_000,
            null,
            ("auto-capture", true),
            ("use-final-sting", true));
        Assert.Contains(enabledAttempts, a => a.ActualId == CaptureId);
        Assert.Contains(enabledAttempts, a => a.ActualId == FinalStingId);
    }

    [Fact]
    public void PhaseGraphCheckpointStaticDriftAndDyingDungeonBossRespectSharedRules()
    {
        // 1. 相位图跳过门神后全局 Targets 时间尚未到来：驯兽师仍正常推进 GCD/oGCD 循环。
        var graph = new TimelinePhaseGraph("p1-door", [
            new("p1-door", null, null, [], [], [], []),
            new("p1", null, null, [new(33_762, 31_184, TimelineWindowFlags.Untargetable)], [], [], []),
        ]);
        var phaseSchedule = new TimelineSchedule(
            1_267_520,
            [],
            [],
            [new TimelineTarget("king_thordan", (uint)Enemy, TimelineTargetRole.Focus, 146_520, 324_844, [new(146_520, 180_282)])],
            [],
            [],
            graph);
        var phaseWorld = World(level: 50, isDummy: false);
        var phaseRun = RunWithTimeline(phaseWorld, phaseSchedule, 8_000, null);
        Assert.Contains(phaseRun, a => a.ActualId is BiteId or ShieldSplitterId or SmashId);

        // 2. 静态非相位图时间轴时钟漂移（Boss 超出静态 despawnMs 仍存活且非停手）：不得在预入队窗阻断攻击。
        var driftSchedule = new TimelineSchedule(
            60_000,
            [],
            [],
            [new TimelineTarget("boss", (uint)Enemy, TimelineTargetRole.Focus, 0, 1_000, [new(0, 1_000)])],
            []);
        var driftWorld = World(level: 50, isDummy: false);
        var driftRun = RunWithTimeline(driftWorld, driftSchedule, 6_000, null);
        Assert.Contains(driftRun, a => a.ActionKind == ActionKind.Gcd && a.SubmittedAtMs >= 2_000);

        // 3. 无时间轴 4 人本残血 Boss（<=5% HP）保留爆发消耗技（SignatureMove / Encouragement / Cheering），基础近战连击照常。
        var bossWorld = World(level: 50, enemyHp: 4_000, enemyMaxHp: 100_000, isDummy: false);
        bossWorld.SetEncounter(bossWorld.Encounter with { IsDungeon = true, InBossBattle = true });
        bossWorld.SetEntities([
            Entity(bossWorld.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 10_000, 10_000, isDummy: false),
            new SimEntity(new(
                Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 0.5f, 0,
                null, false, null, null, true, true, false, true, 4_000, 100_000, 10_000, 10_000, null, IsDummy: false)
            { IsBoss = true }, "Dungeon Boss")
        ]);
        bossWorld.SetGauge(new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
        {
            Beastmaster = new BeastmasterGauge { ActiveBattlehorn = 1, TpGauge = 100, PetTpGauge = 100 }
        });
        var bossRun = Run(bossWorld, 4_000);
        Assert.Contains(bossRun, a => a.ActualId is BiteId or ShieldSplitterId or SmashId);
        Assert.DoesNotContain(bossRun, a => a.ActualId is SignatureMoveId or EncouragementId or CheeringId);

        // 4. 相位图停手窗（如 DSR 战女神之枪/双龙提前可选中）内仍有活体可选中敌人时，驯兽师不得被误拦截停手。
        var addGraph = new TimelinePhaseGraph("p4-end", [
            new("p4-end", null, null, [new(0, 26_772, TimelineWindowFlags.Untargetable)], [], [], []),
        ]);
        var addSchedule = new TimelineSchedule(1_267_520, [], [], [], [], [], addGraph);
        var addWorld = World(level: 50, isDummy: false);
        var addRun = RunWithTimeline(addWorld, addSchedule, 6_000, null);
        Assert.Contains(addRun, a => a.ActualId is BiteId or ShieldSplitterId or SmashId);
    }

    [Fact]
    public void EmptyResolverContextFallsBackToDeclaredDefaultsWithoutThrowing()
    {
        var (_, _, frozen, _) = LoadPackageAndExport();
        var always = frozen.ResolverHandlers[Assert.Single(frozen.Resolvers, r => r.Lane == ResolverLane.Always).Key];
        var gcd = frozen.ResolverHandlers[Assert.Single(frozen.Resolvers, r => r.Lane == ResolverLane.Gcd).Key];
        var ogcd = frozen.ResolverHandlers[Assert.Single(frozen.Resolvers, r => r.Lane == ResolverLane.Ogcd).Key];
        var emptyCtx = new ResolverContext(1, default);

        var summonFrame = BuildScenarioFrame(
            frozen.ActionCatalog,
            new BeastmasterGauge(0, 0, 0, 0, 0, BeastmasterAffinity.None, 0, 0, 0),
            window: default(ExecutionWindow) with { CanSubmitOgcd = true, OgcdQueueOpen = true, GcdRemainingMs = 0 });
        var summon = always(summonFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, summon.Outcome);
        Assert.Equal("battlehorn-1", summon.Intent.ActionKey.Value);

        // 非首领残血非副本目标下空上下文不得抛 SettingAccessException，且遵循默认开关（AutoCapture=false、AutoBeastTech=false、DungeonSaveBurst=true）。
        var gcdFrame = BuildScenarioFrame(
            frozen.ActionCatalog,
            new BeastmasterGauge(250, 0, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0),
            targetHp: 20_000,
            targetMaxHp: 100_000,
            statuses: new[] { new StatusSnapshot(1, InstinctBeastStatusId, 1, 30_000, 1) },
            window: default(ExecutionWindow) with { CanSubmitGcd = true });
        var gcdResult = gcd(gcdFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdResult.Outcome);
        Assert.Equal("gale-axe", gcdResult.Intent.ActionKey.Value);

        var ogcdFrame = BuildScenarioFrame(
            frozen.ActionCatalog,
            new BeastmasterGauge(0, 150, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0),
            window: default(ExecutionWindow) with { CanSubmitOgcd = true });
        var ogcdResult = ogcd(ogcdFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcdResult.Outcome);
        Assert.Equal("signature-move", ogcdResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void NativeUnreachableFalseBlocksMeleeEvenWithinRangeAndFallsBackToRangedOgcd()
    {
        var (_, _, frozen, _) = LoadPackageAndExport();
        var gcd = frozen.ResolverHandlers[Assert.Single(frozen.Resolvers, r => r.Lane == ResolverLane.Gcd).Key];
        var ogcd = frozen.ResolverHandlers[Assert.Single(frozen.Resolvers, r => r.Lane == ResolverLane.Ogcd).Key];
        var emptyCtx = new ResolverContext(1, default);

        // 目标几何距离 2.5m（在 3m 近战圈内），但原生返回 false 时近战 GCD 必须被拦截，不得被几何距离短路放行。
        var closeFrame = BuildScenarioFrame(
            frozen.ActionCatalog,
            new BeastmasterGauge(150, 150, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0),
            distance: 2.5f,
            window: default(ExecutionWindow) with { CanSubmitGcd = true, CanSubmitOgcd = true });
        var blockedMelee = new ReachabilityFrame(closeFrame, (action, targetId) =>
        {
            if (targetId != Enemy)
                return null;
            return action.Value is "smash" or "bite" or "shield-splitter"
                or "mountain-buster" or "cold-wind" or "spinning-axe" or "gale-axe"
                ? false
                : null;
        });

        Assert.Equal(ResolverOutcome.NoDecision, gcd(blockedMelee, emptyCtx).Outcome);

        var rangedOgcd = ogcd(blockedMelee, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, rangedOgcd.Outcome);
        Assert.Equal("signature-move", rangedOgcd.Intent.ActionKey.Value);

        // 大体型目标几何距离 8m 超出 3m，但原生判定可达（true）时允许出手。
        var farFrame = BuildScenarioFrame(
            frozen.ActionCatalog,
            new BeastmasterGauge(0, 0, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0),
            distance: 8f,
            window: default(ExecutionWindow) with { CanSubmitGcd = true });
        var largeHitbox = new ReachabilityFrame(farFrame, (action, targetId) =>
            targetId == Enemy && action.Value == "smash" ? true : null);
        var farGcd = gcd(largeHitbox, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, farGcd.Outcome);
        Assert.Equal("smash", farGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonSaveBurstHoldsBurstAndFinishersOnDyingTrashAndDualPresetsSwitchBehavior()
    {
        var (_, _, frozen, _) = LoadPackageAndExport();
        var ui = Assert.IsType<RotationUi>(frozen.Ui);
        Assert.Equal("4.2.0", ui.Changelog[0].Version);
        Assert.Equal(2, ui.Panes.Count);
        Assert.Equal(4, ui.Hotkeys.Count);
        Assert.Equal(4, frozen.Commands.Count);

        var highEnd = Assert.Single(ui.Presets, p => p.Key == "preset.high_end");
        var dungeon = Assert.Single(ui.Presets, p => p.Key == "preset.dungeon");
        Assert.Contains("mut.auto_capture.off", highEnd.MutationKeys);
        Assert.Contains("mut.final_sting.off", dungeon.MutationKeys);

        var gcd = frozen.ResolverHandlers[Assert.Single(frozen.Resolvers, r => r.Lane == ResolverLane.Gcd).Key];
        var ogcd = frozen.ResolverHandlers[Assert.Single(frozen.Resolvers, r => r.Lane == ResolverLane.Ogcd).Key];
        var defaultCtx = new ResolverContext(1, default);

        // 4 人本非首领残血小怪（15% HP）：默认/开启道中留爆发下保留大招、声援/鼓劲/释放/盾牌冲击与强化斧。
        var dyingTrash = BuildScenarioFrame(
            frozen.ActionCatalog,
            new BeastmasterGauge(150, 150, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0x0F),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            statuses: new[] { new StatusSnapshot(1, KinshipStatusId, 1, 30_000, 1) },
            window: default(ExecutionWindow) with { CanSubmitGcd = true, CanSubmitOgcd = true });

        Assert.Equal("smash", gcd(dyingTrash, defaultCtx).Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(dyingTrash, defaultCtx).Outcome);

        // 宿主关闭道中留爆发（DungeonSaveBurstDisabled = true）后正常打出强化斧与大招。
        var unheldTrash = dyingTrash with { DungeonSaveBurstDisabled = true };
        Assert.Equal("gale-axe", gcd(unheldTrash, defaultCtx).Intent.ActionKey.Value);
        Assert.Equal("signature-move", ogcd(unheldTrash, defaultCtx).Intent.ActionKey.Value);

        // 4 人本首领战即使血量 <= 15% 也不触发小怪保留，正常倾泻大招与强化斧。
        var dungeonBoss = BuildScenarioFrame(
            frozen.ActionCatalog,
            new BeastmasterGauge(150, 150, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0x0F),
            isDungeon: true,
            inBossBattle: true,
            isBoss: true,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            statuses: new[] { new StatusSnapshot(1, KinshipStatusId, 1, 30_000, 1) },
            window: default(ExecutionWindow) with { CanSubmitGcd = true, CanSubmitOgcd = true });

        Assert.Equal("gale-axe", gcd(dungeonBoss, defaultCtx).Intent.ActionKey.Value);
        Assert.Equal("signature-move", ogcd(dungeonBoss, defaultCtx).Intent.ActionKey.Value);

        // 验证宿主旋转 UI 会话内可正常应用双预设。
        var world = World();
        InRotation(world, (_, loaded) =>
        {
            Assert.True(loaded.Ui.ApplyPreset("preset.high_end"));
            Assert.True(loaded.Ui.ApplyPreset("preset.dungeon"));
            return 0;
        });
    }

    [Fact]
    public void SimulationHooksVerifyCollaborationMatchBeastTechBattlehornResetAndPotion()
    {
        var pack = JobCatalog.For(JobId.Beastmaster)!;
        Assert.Equal(SimulatedPotions.Strength, pack.World.Potion);
        Assert.Contains(SimulatedPotions.MedicatedModifier, pack.World.DamageModifiers);

        var specs = pack.World.ActionsForLevel(50).ToDictionary(s => s.ActionId);
        for (var i = 0; i < 4; i++)
        {
            var upgraded = specs[44930u + (uint)i];
            Assert.Equal((byte)50, upgraded.Level);
            Assert.Equal((byte)50, upgraded.ReplacementMinLevel);
        }

        // 验证兽心协作二式状态校验不再错配（Rampant/Eldritch 需 4600 死灭，Durant/Volant 需 4599 生息）。
        var collabWorld = World();
        collabWorld.SetGauge(new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
        {
            Beastmaster = new BeastmasterGauge(250, 0, 0, 1, 0, BeastmasterAffinity.Volant, 1, 0, 0)
        });
        collabWorld.SetStatuses([
            new StatusSnapshot(collabWorld.Player.ObjectId, AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.AffinityVolantStatus, collabWorld.Player.ObjectId, 7_000, 1),
            new StatusSnapshot(collabWorld.Player.ObjectId, AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.CollaborationLifeStatus, collabWorld.Player.ObjectId, 7_000, 1),
        ]);
        Assert.True(collabWorld.TryUseAction(MountainBusterId,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);
        Assert.Equal(1_200 + AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.CollaborationTier1BonusPotency, collabWorld.TotalPotency, 1);

        collabWorld.Advance(5_100);
        collabWorld.SetGauge(new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
        {
            Beastmaster = new BeastmasterGauge(250, 0, 0, 1, 0, BeastmasterAffinity.Volant, 1, 0, 0)
        });
        collabWorld.SetStatuses([
            new StatusSnapshot(collabWorld.Player.ObjectId, AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.AffinityVolantStatus, collabWorld.Player.ObjectId, 7_000, 1),
            new StatusSnapshot(collabWorld.Player.ObjectId, AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.CollaborationRuinStatus, collabWorld.Player.ObjectId, 7_000, 1),
        ]);
        Assert.True(collabWorld.TryUseAction(MountainBusterId,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);
        Assert.Equal(1_200 + AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.CollaborationTier1BonusPotency
            + 1_200 + AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.CollaborationTier2BonusPotency, collabWorld.TotalPotency, 1);

        // 验证 BeastTech 支持甲鳞本能(4607)->甲鳞肤(4623) 与草木本能(4605)->草木播种(4622)，及 Battlehorn II 重置 Release/Borrow 冷却。
        var techWorld = World();
        techWorld.SetStatuses([
            new StatusSnapshot(techWorld.Player.ObjectId, AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.InstinctScaleStatus, techWorld.Player.ObjectId, 30_000, 1),
        ]);
        Assert.True(techWorld.TryUseAction(BeastTechId,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(techWorld.Player.ObjectId)).Succeeded);
        Assert.True(techWorld.TryGetStatus(AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.ScaleSkinStatus, (uint)techWorld.Player.ObjectId, out _));

        techWorld.Advance(3_000);
        techWorld.SetStatuses([
            new StatusSnapshot(techWorld.Player.ObjectId, AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.InstinctPlantStatus, techWorld.Player.ObjectId, 30_000, 1),
        ]);
        Assert.True(techWorld.TryUseAction(BeastTechId,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(techWorld.Player.ObjectId)).Succeeded);
        Assert.True(techWorld.TryGetStatus(AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts.PlantSeedStatus, (uint)techWorld.Player.ObjectId, out _));

        techWorld.Advance(3_000);
        techWorld.PutOnRecast(ReleaseId, 0);
        techWorld.PutOnRecast(BorrowId, 0);
        Assert.True(techWorld.TryUseAction(Battlehorn2Id,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(techWorld.Player.ObjectId)).Succeeded);
        techWorld.Advance(1_100);
        Assert.True(techWorld.TryUseAction(BorrowId,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(techWorld.Player.ObjectId)).Succeeded);
    }

    [Fact]
    public void PotionSettingIsOptInAndConsumesStrengthPotionWithWeaveRoom()
    {
        var defaultWorld = World(50);
        defaultWorld.Declare(SimulatedPotions.Strength);
        defaultWorld.SetPotionItemId(SimulatedPotions.StrengthPotionItemId);
        defaultWorld.SetEncounter(defaultWorld.Encounter with { InCombat = true, CombatElapsedMs = 8_000 });
        var defaultRun = Run(defaultWorld, 15_000, ("potion", false));
        Assert.DoesNotContain(defaultRun, static a => a.ActualId == SimulatedPotions.StrengthPotionItemId);

        var enabledWorld = World(50);
        enabledWorld.Declare(SimulatedPotions.Strength);
        enabledWorld.SetPotionItemId(SimulatedPotions.StrengthPotionItemId);
        enabledWorld.SetEncounter(enabledWorld.Encounter with { InCombat = true, CombatElapsedMs = 8_000 });
        var enabledRun = Run(enabledWorld, 15_000, ("potion", true));
        Assert.Equal(1, enabledRun.Count(static a => a.ActualId == SimulatedPotions.StrengthPotionItemId));
        Assert.True(enabledWorld.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)enabledWorld.Player.ObjectId, out _));

        // Direct weave-room check on loaded oGCD resolver: 600ms remaining blocks potion, 1200ms allows it.
        var (_, _, frozen, _) = LoadPackageAndExport();
        var ogcdKey = frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key;
        var ogcdHandler = frozen.ResolverHandlers[ogcdKey];

        var sim = World(50);
        sim.Declare(SimulatedPotions.Strength);
        sim.SetPotionItemId(SimulatedPotions.StrengthPotionItemId);
        sim.SetEncounter(sim.Encounter with { InCombat = true, CombatElapsedMs = 8_000 });
        var publisher = new CombatFramePublisher(sim, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true),
        });

        ResolverResult tightResult = ResolverResult.NoDecision;
        ResolverResult openResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var openWindow = new ExecutionWindow(
                GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 1_200, GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0, EstimatedLatencyMs: 0, SafetyMarginMs: 0,
                WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
                ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
                RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true,
                CanSubmitOgcd: true, SecondHalfOpen: false, ClosedForCycle: false);
            var tightWindow = openWindow with { GcdRemainingMs = 600 };
            tightResult = ogcdHandler(frame with { ExecutionWindow = tightWindow, AutoPotionEnabled = true }, potionCtx);
            openResult = ogcdHandler(frame with { ExecutionWindow = openWindow, AutoPotionEnabled = true }, potionCtx);
        }));

        Assert.NotEqual("potion", tightResult.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, openResult.Outcome);
        Assert.Equal("potion", openResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void SignatureMoveAndBorrowPendingGuardsHoldAxesAndSmashUntilStatusesLand()
    {
        var (_, _, frozen, _) = LoadPackageAndExport();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 1. SignatureMove recently submitted before affinity lands -> InstinctualAxeRule stops lane so stale affinity is not used.
        var sigFrame = BuildScenarioFrame(
            frozen.ActionCatalog,
            new BeastmasterGauge(150, 0, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0)) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new(1, 1), null, new("signature-move"), SignatureMoveId,
                    1, Enemy, null, 4_800, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(sigFrame, lifecycleCtx);
        var sigGcd = gcdHandler(sigFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.StopLane, sigGcd.Outcome);

        // 2. Borrow recently submitted before Instinct status lands -> holds SmashRule so BeastTech is not skipped.
        var borrowFrame = BuildScenarioFrame(
            frozen.ActionCatalog,
            new BeastmasterGauge(0, 0, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0)) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(2, new(1, 2), null, new("borrow"), BorrowId,
                    1, 1, null, 4_800, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(borrowFrame, lifecycleCtx);
        var borrowGcd = gcdHandler(borrowFrame, resolverCtx);
        Assert.NotEqual("smash", borrowGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void CaptureRuleSkipsBossTargetAndTargetsNormalLowHpTrash()
    {
        var (_, _, frozen, _) = LoadPackageAndExport();
        var gcd = frozen.ResolverHandlers[Assert.Single(frozen.Resolvers, r => r.Lane == ResolverLane.Gcd).Key];
        var captureCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-capture"] = SettingValue.FromBool(true),
        });

        var bossTarget = BuildScenarioFrame(
            frozen.ActionCatalog,
            new BeastmasterGauge(0, 0, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0),
            isDungeon: false,
            inBossBattle: true,
            isBoss: true,
            targetHp: 20_000,
            targetMaxHp: 100_000,
            window: default(ExecutionWindow) with { CanSubmitGcd = true });
        frozen.Update?.Invoke(bossTarget, new LifecycleContext(1, default));
        var bossDecision = gcd(bossTarget, captureCtx);
        Assert.Equal(ResolverOutcome.Execute, bossDecision.Outcome);
        Assert.Equal("smash", bossDecision.Intent.ActionKey.Value);

        var normalTrash = BuildScenarioFrame(
            frozen.ActionCatalog,
            new BeastmasterGauge(0, 0, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            targetHp: 20_000,
            targetMaxHp: 100_000,
            window: default(ExecutionWindow) with { CanSubmitGcd = true });
        frozen.Update?.Invoke(normalTrash, new LifecycleContext(1, default));
        var trashDecision = gcd(normalTrash, captureCtx);
        Assert.Equal(ResolverOutcome.Execute, trashDecision.Outcome);
        Assert.Equal("capture", trashDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void OutOfMeleeDistanceBorrowsIdleInstinctAndKeepsGcdRollingWithBeastTech()
    {
        var world = World(50);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 10_000, 10_000, isDummy: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(4.5f, 0, 0), 10_000_000, 10_000_000, isDummy: true)
        ]);
        var attempts = Run(world, 30_000);
        Assert.Contains(attempts, static a => a.ActualId == BorrowId);
        Assert.True(attempts.Count(static a => a.ActualId == BeastTechId) >= 8,
            $"Expected >= 8 BeastTech casts out of melee range, got {attempts.Count(static a => a.ActualId == BeastTechId)}.");
    }

    private static string PackageSourceDir =>
        Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);

    private static void InstallBeastmasterPackage(string acrRootDirectory)
    {
        var destination = Path.Combine(acrRootDirectory, PackageFolder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(PackageSourceDir, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(PackageSourceDir, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }
    }

    private static SimulatedCombatWorld World(byte level = 50, uint enemyHp = 10_000_000, uint enemyMaxHp = 10_000_000, bool isDummy = true)
    {
        var pack = JobCatalog.For(JobId.Beastmaster)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Beastmaster, Level = level, Role = JobRole.MeleeDps });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 10_000, 10_000, isDummy: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), enemyHp, enemyMaxHp, isDummy: isDummy)
        ]);
        return world;
    }

    private static SimEntity Entity(
        ulong id,
        CombatEntityCategory category,
        Vector3 position,
        uint hp,
        uint maxHp,
        bool isDummy) =>
        new(new(
            id,
            (uint)id,
            category,
            position,
            0.5f,
            0,
            null,
            false,
            null,
            null,
            true,
            category == CombatEntityCategory.Hostile,
            false,
            true,
            hp,
            maxHp,
            10_000,
            10_000,
            null,
            IsDummy: isDummy), $"Actor {id}");

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, params (string Key, bool Enabled)[] toggles) =>
        RunWithTimeline(world, null, duration, null, toggles);

    private static ActionAttempt[] RunWithTimeline(
        SimulatedCombatWorld world,
        TimelineSchedule? timeline,
        int duration,
        Action<SimulatedCombatWorld, int>? beforeFrame,
        params (string Key, bool Enabled)[] toggles) =>
        InRotation(world, (host, loaded) =>
        {
            var ui = loaded.Ui;
            foreach (var (key, enabled) in toggles)
            {
                if (key == "potion")
                    App.Resolve<Configuration>().CombatRoutine.AutoPotion = enabled;
                else if (key == "auto-beast-tech")
                    Assert.True(ui.SetSetting(key, SettingValue.FromBool(enabled)));
                else if (key == "auto-summon-battlehorn")
                    continue;
                else
                    Assert.True(ui.SetControl(key, SettingValue.FromBool(enabled)));
            }
            ui.PublishFrame();
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                beforeFrame?.Invoke(world, elapsed + 100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(
                combat.Snapshot.Attempts,
                attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts
                .Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted)
                .ToArray();
        }, timeline);

    private static T InRotation<T>(
        SimulatedCombatWorld world,
        Func<MockDalamudHost, LoadedRotation, T> run,
        TimelineSchedule? timeline = null)
    {
        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
            if (timeline is not null)
            {
                for (var i = overrides.Count - 1; i >= 0; i--)
                {
                    if (overrides[i].ServiceType == typeof(ICombatTimeline))
                        overrides.RemoveAt(i);
                }

                overrides.AddSingleton<ICombatTimeline>(new StaticTimeline(timeline));
            }
        });
        try
        {
            var manager = App.Resolve<RotationManager>();
            InstallBeastmasterPackage(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            App.Resolve<Configuration>().TargetSelector.Enabled = false;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            return run(host, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation));
        }
        finally
        {
            core.Dispose();
        }
    }

    private static (RotationInfo Info, Rotation Rotation, FrozenRotation Frozen, AcrCapabilityManifest Manifest) LoadPackageAndExport()
    {
        var pack = JobCatalog.For(JobId.Beastmaster)!;
        var assemblyPath = Path.Combine(PackageSourceDir, "BeastmasterAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var context = new PackageAssemblyLoadContext(assemblyPath, PackageSessionKey.Create("bst-export-test"));
        try
        {
            var assembly = context.LoadFromAssemblyPath(assemblyPath);
            var entryType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract);
            var package = (IRoutinePackage)Activator.CreateInstance(entryType)!;
            var info = package.GetRotations().Single(r => r.SupportedJobs.Contains(JobId.Beastmaster));
            var rotation = package.CreateRotation(info.RotationId);
            var manifest = AcrCapabilityExporter.FromRotation(info, rotation, pack);
            var frozen = rotation.Freeze();
            return (info, rotation, frozen, manifest);
        }
        finally
        {
            context.Unload();
        }
    }

    private static CombatFrame BuildFrameForPack(ActionCatalog catalog, uint statusId)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.Beastmaster, 50, Vector3.Zero, 0f, 10_000, 10_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: Enemy)
        {
            HitboxRadiusYalms = 0.5f
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(Enemy);
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 50);
        harness.Gauge = new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
        {
            Beastmaster = new BeastmasterGauge(0, 0, 0, 1, 0, BeastmasterAffinity.None, 0, 0x11, 0)
        };
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 0.5f, 0,
            null, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null));
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.Beastmaster, 50, 10_000, 10_000, 10_000, 10_000, false)
        {
            Role = JobRole.MeleeDps,
            PositionYalms = Vector3.Zero,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true
        });
        harness.Statuses.Clear();
        harness.Statuses.Add(new StatusSnapshot(1, statusId, 1, 30_000, 1));
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        return captured;
    }

    private static CombatFrame BuildScenarioFrame(
        ActionCatalog catalog,
        BeastmasterGauge gauge,
        float distance = 2.5f,
        bool isDungeon = false,
        bool inBossBattle = false,
        bool? isBoss = false,
        bool isDummy = false,
        uint targetHp = 100_000,
        uint targetMaxHp = 100_000,
        StatusSnapshot[]? statuses = null,
        ExecutionWindow? window = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.Beastmaster, 50, Vector3.Zero, 0f, 10_000, 10_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: Enemy)
        {
            HitboxRadiusYalms = 0.5f
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(Enemy);
        harness.Encounter = new EncounterSnapshot(
            true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, !isDungeon, false, 50)
        {
            IsDungeon = isDungeon,
            InBossBattle = inBossBattle
        };
        harness.Gauge = new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
        {
            Beastmaster = gauge
        };
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 0.5f, 0,
            null, false, null, null, true, true, false, true, targetHp, targetMaxHp, 0, 0, null, IsDummy: isDummy)
        {
            IsBoss = isBoss
        });
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.Beastmaster, 50, 10_000, 10_000, 10_000, 10_000, false)
        {
            Role = JobRole.MeleeDps,
            PositionYalms = Vector3.Zero,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true
        });
        harness.Statuses.Clear();
        if (statuses is not null)
        {
            foreach (var status in statuses)
                harness.Statuses.Add(status);
        }

        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        return window is { } customWindow
            ? captured with { ExecutionWindow = customWindow }
            : captured;
    }

    /// <summary>覆盖原生可达性查询的只读帧包装器。</summary>
    private sealed class ReachabilityFrame(CombatFrame inner, Func<ActionCatalogKey, ulong, bool?> reachability) : ICombatFrame
    {
        public CombatFrameHeader Header => inner.Header;
        public PlayerSnapshot Player => inner.Player;
        public CurrentTargetSnapshot CurrentTarget => inner.CurrentTarget;
        public ReadOnlyMemory<PartyMemberSnapshot> Party => inner.Party;
        public ReadOnlyMemory<EntitySnapshot> Entities => inner.Entities;
        public ReadOnlyMemory<StatusSnapshot> Statuses => inner.Statuses;
        public JobGaugePayload? JobGauge => inner.JobGauge;
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates => inner.ActionStates;
        public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) => reachability(action, targetObjectId);
        public EncounterSnapshot Encounter => inner.Encounter;
        public ExecutionWindow ExecutionWindow => inner.ExecutionWindow;
        public CombatEventBatch Events => inner.Events;
        public ExecutionHistory ExecutionHistory => inner.ExecutionHistory;
        public PriorityRequestHistory PriorityRequestHistory => inner.PriorityRequestHistory;
        public TargetMemorySnapshot TargetMemory => inner.TargetMemory;
        public ActionStateIndex ActionIndex => inner.ActionIndex;
        public StatusIndex StatusIndex => inner.StatusIndex;
        public EntityIndex EntityIndex => inner.EntityIndex;
        public EnemyListSnapshot EnemyList => inner.EnemyList;
        public ReadOnlyMemory<BlockedTarget> BlockedTargets => inner.BlockedTargets;
        public AoeTargetingDecision AoeTargeting => inner.AoeTargeting;
        public bool AutoMitigationEnabled => inner.AutoMitigationEnabled;
        public bool BurstDisabled => inner.BurstDisabled;
        public bool AoeDisabled => inner.AoeDisabled;
        public bool IsProactiveAttack => ((ICombatFrame)inner).IsProactiveAttack;
        public WorldHints WorldHints => ((ICombatFrame)inner).WorldHints;
    }

    /// <summary>测试用职业量谱来源替身。</summary>
    private sealed class StubGaugeSource(BeastmasterGauge gauge) : IJobGaugeSource
    {
        public PaladinGauge Paladin => default;
        public WarriorGauge Warrior => default;
        public DarkKnightGauge DarkKnight => default;
        public GunbreakerGauge Gunbreaker => default;
        public MonkGauge Monk => default;
        public DragoonGauge Dragoon => default;
        public NinjaGauge Ninja => default;
        public SamuraiGauge Samurai => default;
        public ReaperGauge Reaper => default;
        public ViperGauge Viper => default;
        public BardGauge Bard => default;
        public MachinistGauge Machinist => default;
        public DancerGauge Dancer => default;
        public BlackMageGauge BlackMage => default;
        public SummonerGauge Summoner => default;
        public RedMageGauge RedMage => default;
        public PictomancerGauge Pictomancer => default;
        public WhiteMageGauge WhiteMage => default;
        public ScholarGauge Scholar => default;
        public AstrologianGauge Astrologian => default;
        public SageGauge Sage => default;
        public BeastmasterGauge Beastmaster => gauge;
    }

    /// <summary>测试用减伤回调上下文替身。</summary>
    private sealed class StubCallbackContext : ICallbackContext
    {
        public long ExecutionEpoch => 1;
        public InvocationIdentity Invocation => default;
        public bool TryGetSetting(string key, out SettingValue value)
        {
            value = default;
            return false;
        }
    }

    /// <summary>测试用静态时间轴替身。</summary>
    private sealed class StaticTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    /// <summary>离线环境热键空输入。</summary>
    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }
}
