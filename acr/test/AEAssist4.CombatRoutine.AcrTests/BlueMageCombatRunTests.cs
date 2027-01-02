using System.Numerics;
using System.Runtime.Loader;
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

/// <summary>
/// 通过真实包加载和宿主调度验证青魔法师（Lv 1–80）无量谱约定、动态 24 格青魔书裁剪、
/// 月之笛爆发/副作用窗口、怒发冲冠快照 DoT、治疗驱散与减伤命令行为。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class BlueMageCombatRunTests
{
    private const ulong Enemy = 10;
    private const ulong FirstAlly = 20;
    private const string PackageFolder = "BlueMageAI";
    private const string PackageAssembly = "BlueMageAI.dll";
    private const string RotationKey = "AEAssist.ACR.BlueMageAI::ai.blu";

    private const uint WaterCannonId = 11385;
    private const uint SongOfTormentId = 11386;
    private const uint BristleId = 11393;
    private const uint SharpenedKnifeId = 11400;
    private const uint WhiteWindId = 11406;
    private const uint OffGuardId = 11411;
    private const uint MoonFluteId = 11415;
    private const uint DiamondbackId = 11424;
    private const uint EruptionId = 11427;
    private const uint SonicBoomId = 18308;
    private const uint ExuviationId = 18318;
    private const uint SurpanakhaId = 18323;
    private const uint TripleTridentId = 23264;
    private const uint NightbloomId = 23290;
    private const uint BreathOfMagicId = 34567;
    private const uint MortalFlameId = 34579;
    private const uint SeaShantyId = 34580;
    private const uint BeingMortalId = 34582;
    private const uint AddleId = 7560;
    private const uint LucidId = 7562;

    private const uint BleedingStatus = 1714;
    private const uint WaxingNocturneStatus = 1718;
    private const uint MortalFlameStatus = 3643;
    private const uint BreathOfMagicStatus = 3712;

    [Fact]
    public void BlueMageJobDefinitionDeclaresNoGameGaugeAndProbeHandlesMissingGauge()
    {
        var builtDir = BuiltPackageDirectory();
        var pack = Assert.IsAssignableFrom<IJobDefinition>(JobCatalog.For(JobId.BlueMage));
        Assert.Equal(JobId.BlueMage, pack.Job);
        Assert.Equal(JobGaugeKind.BlueMage, pack.GaugeKind);
        Assert.False(string.IsNullOrWhiteSpace(pack.FactsHash));

        Assert.False(pack.Client.TryReadGauge(new DummyGaugeSource(), out var payload));
        Assert.Equal(default, payload);
        Assert.False(pack.Client.TryReadTimelineField(default, "any", out _));
        Assert.Empty(pack.Client.StatsDebugFields);

        var model = pack.World.CreateGaugeModel();
        Assert.Equal(JobGaugeKind.BlueMage, model.Kind);
        var expectedEmpty = new JobGaugePayload(JobGaugeKind.BlueMage, 1, null);
        Assert.Equal(expectedEmpty, model.GetPayload());
        model.SetPayload(new JobGaugePayload(JobGaugeKind.Bard, 1, null));
        Assert.Equal(expectedEmpty, model.GetPayload());
        Assert.False(model.TryReadField(SimulatedGaugeFieldId.ActiveSong, out _));

        var sink = new ProbeSink();
        pack.Client.CreateProbeTracker().Observe(new() { Trigger = JobProbeTrigger.Frame, HasGauge = false, Gauge = default }, sink);
        Assert.Empty(sink.Rows);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(40)]
    [InlineData(60)]
    [InlineData(80)]
    public void LevelSyncUsesOnlyEquippedSpellsAndStillActs(byte level)
    {
        var world = CreateBlueMageWorld(level, allowedActionIds: [SonicBoomId]);
        var run = Run(world, 12_000, heal: false, burstEnabled: false);

        Assert.NotEmpty(run);
        Assert.All(run, attempt => Assert.Equal(SonicBoomId, attempt.ActualId));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(40)]
    [InlineData(60)]
    [InlineData(80)]
    public void LevelSyncUsesEquippedDotSpellAtCurrentLevel(byte level)
    {
        var world = CreateBlueMageWorld(level, allowedActionIds: [SongOfTormentId]);
        var run = Run(world, 12_000, heal: false, burstEnabled: false);

        Assert.NotEmpty(run);
        Assert.All(run, attempt => Assert.Equal(SongOfTormentId, attempt.ActualId));
    }

    [Fact]
    public void MoonFluteBurstAndPrimalOgcdsFireWithWaxingAndPauseDuringWaning()
    {
        var world = CreateBlueMageWorld(80);
        var run = Run(world, 58_000);

        Assert.Contains(run, a => a.ActualId == MoonFluteId);
        Assert.Contains(run, a => a.ActualId == NightbloomId);
        Assert.Contains(run, a => a.ActualId == SeaShantyId);
        Assert.Contains(run, a => a.ActualId == BeingMortalId);
        Assert.True(run.Count(a => a.ActualId == SurpanakhaId) >= 2, "Expected Surpanakha charges to weave during Moon Flute burst.");

        // 狂战士化（15s，于提交后 300ms 落地）结束后进入 15s 副作用锁窗，期间不得有任何技能出手；副作用结束后恢复常规循环。
        var fluteCastAt = run.First(a => a.ActualId == MoonFluteId).SubmittedAtMs;
        var waxingStartAt = fluteCastAt + 300;
        Assert.DoesNotContain(run, a => a.SubmittedAtMs >= waxingStartAt + 15_100 && a.SubmittedAtMs < waxingStartAt + 29_500);
        Assert.Contains(run, a => a.SubmittedAtMs >= waxingStartAt + 29_500 && a.ActualId is SharpenedKnifeId or SonicBoomId or SurpanakhaId);
    }

    [Fact]
    public void MoonFluteWaitsForReachableBurstAndSupportsBothEndsWithoutNightbloom()
    {
        const uint bothEnds = 23287;
        var distant = CreateBlueMageWorld(allowedActionIds: [SonicBoomId, MoonFluteId, NightbloomId, BristleId, SongOfTormentId]);
        distant.SetEntities([Self(), Hostile(Enemy, 18, dummy: true)]);
        var run = Run(distant, 12_000);
        Assert.DoesNotContain(run, a => a.ActualId is MoonFluteId or NightbloomId);
        Assert.Contains(run, a => a.ActualId == SongOfTormentId);

        var close = CreateBlueMageWorld(allowedActionIds: [SonicBoomId, MoonFluteId, bothEnds]);
        var burst = Run(close, 12_000);
        var flute = Assert.Single(burst, a => a.ActualId == MoonFluteId);
        Assert.Contains(burst, a => a.ActualId == bothEnds && a.SubmittedAtMs > flute.SubmittedAtMs);
    }

    [Fact]
    public void BlacklistedTargetNeverGetsNightbloomEvenWhenBothEndsIsMissing()
    {
        var world = CreateBlueMageWorld(allowedActionIds: [SonicBoomId, NightbloomId, SeaShantyId]);
        var timeline = new TimelineSchedule(60_000, [], [new TimelineDotBlacklistEntry((uint)Enemy, "skip")], [], []);
        world.SetSchedule(new FightSchedule(timeline));
        var run = Run(world, 10_000, timeline: new StaticCombatTimeline(timeline));
        Assert.Contains(run, a => a.ActualId == SeaShantyId);
        Assert.DoesNotContain(run, a => a.ActualId == NightbloomId);
    }

    [Fact]
    public void DynamicSpellbookSubsetSkipsUnslottedSpellsWithoutFailures()
    {
        var world = CreateBlueMageWorld(80, allowedActionIds: [SonicBoomId, BristleId, SongOfTormentId, EruptionId, LucidId]);
        var run = Run(world, 15_000);

        Assert.Contains(run, a => a.ActualId == BristleId);
        Assert.Contains(run, a => a.ActualId == SongOfTormentId);
        Assert.Contains(run, a => a.ActualId == EruptionId);
        Assert.Contains(run, a => a.ActualId == SonicBoomId);
        Assert.DoesNotContain(run, a => a.ActualId is MoonFluteId or NightbloomId or BreathOfMagicId or SharpenedKnifeId or SurpanakhaId);
        Assert.True(world.TryGetStatus(BleedingStatus, (uint)Enemy, out _));
    }

    [Fact]
    public void BristleSnapshotsLongDotsOnTarget()
    {
        var world = CreateBlueMageWorld(80, allowedActionIds: [SonicBoomId, BristleId, BreathOfMagicId, MortalFlameId]);
        var run = Run(world, 12_000);

        var firstBristle = run.First(a => a.ActualId == BristleId).SubmittedAtMs;
        var breath = run.First(a => a.ActualId == BreathOfMagicId).SubmittedAtMs;
        Assert.True(firstBristle <= breath, "Expected Bristle before Breath of Magic.");
        Assert.True(world.TryGetStatus(BreathOfMagicStatus, (uint)Enemy, out _));
        Assert.True(world.TryGetStatus(MortalFlameStatus, (uint)Enemy, out _));
    }

    [Fact]
    public void ExuviationCleansesDebuffAndWhiteWindHealsEmergencyParty()
    {
        var injuredA = Ally(FirstAlly, 2, 25, 4);
        var injuredB = Ally(FirstAlly + 1, 3, 28, 5);
        var world = CreateBlueMageWorld(80, allies: [injuredA, injuredB]);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, 999, Enemy, 15_000, 1) { CanDispel = true }]);

        var run = Run(world, 8_000, heal: true, burstEnabled: false);

        Assert.Contains(run, a => a.ActualId == ExuviationId);
        Assert.Contains(run, a => a.ActualId == WhiteWindId);
        Assert.False(world.TryGetStatus(999, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void DisablingFrameworkAoeHoldsOffensiveAoeAndUsesSingleTargetFiller()
    {
        var world = CreateBlueMageWorld(80);
        world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true), Hostile(Enemy + 1, 4, dummy: true), Hostile(Enemy + 2, 5, dummy: true)]);
        world.SetEnemyList([Enemy, Enemy + 1, Enemy + 2]);

        var run = Run(world, 26_000, burstEnabled: false, aoeEnabled: false);

        Assert.DoesNotContain(run, a => a.ActualId is NightbloomId or SurpanakhaId or BreathOfMagicId or SeaShantyId or BeingMortalId);
        Assert.Contains(run, a => a.ActualId is SharpenedKnifeId or SonicBoomId or WaterCannonId
            or 18305u or 34578u or 34576u or 34574u or 23265u);
        Assert.Contains(run, a => a.ActualId is 11429u or 18325u);
    }

    [Fact]
    public void TimelineDotBlacklistSkipsDotsAndBurstWindowHoldsMoonFlute()
    {
        var world = CreateBlueMageWorld(80);
        var timeline = new TimelineSchedule(
            35_000,
            [],
            [new TimelineDotBlacklistEntry((uint)Enemy, "blacklisted")],
            [],
            [new TimelineBurstWindow(10_000, 28_000, TimelineBurstMode.Allowed)]);
        world.SetSchedule(new FightSchedule(timeline));

        var run = Run(world, 16_000, timeline: new StaticCombatTimeline(timeline));

        Assert.DoesNotContain(run, a => a.ActualId is BreathOfMagicId or MortalFlameId or SongOfTormentId or NightbloomId);
        var flute = Assert.Single(run, a => a.ActualId == MoonFluteId);
        Assert.True(flute.SubmittedAtMs >= 9_500, $"Expected Moon Flute to wait for 10s allowed burst window, fired at {flute.SubmittedAtMs}ms.");
    }

    [Fact]
    public void PhaseGraphCheckpointAndStaticClockDriftDoNotBlockBlueMageRotation()
    {
        // 1. 相位图跳过门神后全局 Targets 尚未出现时，青魔仍正常施法与织入进攻能力技。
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
        var phaseWorld = CreateBlueMageWorld(80);
        var phaseRun = Run(phaseWorld, 15_000, timeline: new StaticCombatTimeline(phaseSchedule, new("p1", 5_000, 1)));
        Assert.Contains(phaseRun, a => a.ActionKind == ActionKind.Gcd);
        Assert.Contains(phaseRun, a => a.ActionKind == ActionKind.Ogcd);

        // 2. 静态非相位图时间轴时钟漂移（Boss 超出静态 despawnMs 仍存活且非停手）：不得阻断青魔正常输出。
        var driftSchedule = new TimelineSchedule(
            60_000,
            [],
            [],
            [new TimelineTarget("boss", (uint)Enemy, TimelineTargetRole.Focus, 0, 1_000, [new(0, 1_000)])],
            []);
        var driftWorld = CreateBlueMageWorld(80);
        var driftRun = Run(driftWorld, 15_000, timeline: new StaticCombatTimeline(driftSchedule));
        Assert.Contains(driftRun, a => a.ActionKind == ActionKind.Gcd && a.SubmittedAtMs >= 2_000);
        Assert.Contains(driftRun, a => a.ActionKind == ActionKind.Ogcd && a.SubmittedAtMs >= 2_000);
    }

    [Fact]
    public void MitigationAndStandardCommandsExecuteReadyActions()
    {
        var world = CreateBlueMageWorld(80);
        InRotation(world, mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var entries = rotation.ActionCatalog.Entries.Where(e => e.CanonicalId is AddleId or 18304u or DiamondbackId or ExuviationId or 7559u or 7561u);
            var enemy = Hostile(Enemy, 5).Snapshot;
            var frame = default(CombatFrame) with
            {
                Header = new(1_000, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.BlueMage,
                    IsDead = false,
                    ObjectId = SimulatedPlayer.Default.ObjectId,
                    Level = 80,
                    PositionYalms = Vector3.Zero,
                    HitboxRadiusYalms = 0.5f,
                    InCombat = true,
                    CurrentTargetObjectId = Enemy,
                    CurrentMp = 10_000,
                    MaxMp = 10_000
                },
                CurrentTarget = new CurrentTargetSnapshot(Enemy),
                Entities = new[] { Self().Snapshot, enemy },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key,
                    Availability = Availability.Available,
                    CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = true,
                    IsOffCooldown = true,
                    IsResourceSufficient = true,
                    TargetCompatibility = entry.TargetCompatibility,
                    RangeYalms = 25f
                }).ToArray()
            };

            var request = new MitigationRequest(Enemy, 0, 4_000);
            var mit = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, request, combat.Snapshot.Epoch));
            Assert.Equal("addle", mit.ActionKey.Value);

            var epoch = combat.Snapshot.Epoch;
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:blue-mage-gcd").Key;
            var gcdFrame = frame with
            {
                AutoMitigationEnabled = true,
                Encounter = default(EncounterSnapshot) with { InCombat = true, DutyState = DutyState.InProgress },
                ExecutionWindow = default(ExecutionWindow) with { CanSubmitGcd = true }
            };
            Assert.NotEqual("gobskin", rotation.Resolve(gcdFrame, gcd, epoch).Intent.ActionKey.Value);
            var stack = new MitigationRequest(0, 0, 4_000) { MarkerKind = DamageMarkerKind.Stack };
            Assert.Null(rotation.ResolveMitigation(frame, stack, epoch));
            var shield = rotation.Resolve(gcdFrame, gcd, epoch);
            Assert.Equal("gobskin", shield.Intent.ActionKey.Value);
            Assert.Equal(ActionKind.Gcd, shield.Intent.Kind);
            Assert.NotEqual("gobskin", rotation.Resolve(gcdFrame with { AutoMitigationEnabled = false }, gcd, epoch).Intent.ActionKey.Value);
            var late = gcdFrame with { Header = new(2_000, 1, 1) };
            Assert.NotEqual("gobskin", rotation.Resolve(late, gcd, epoch).Intent.ActionKey.Value);

            var weave = gcdFrame with { ExecutionWindow = default(ExecutionWindow) with { CanSubmitOgcd = true, GcdRemainingMs = 1_000 } };
            var instant = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(weave, stack, epoch));
            Assert.Equal("swiftcast", instant.ActionKey.Value);
            Assert.NotEqual("gobskin", rotation.Resolve(late, gcd, epoch).Intent.ActionKey.Value);
            var swift = late with { Statuses = new[] { new StatusSnapshot(frame.Player.ObjectId, 167, frame.Player.ObjectId, 9_000, 1) } };
            Assert.Equal("gobskin", rotation.Resolve(swift, gcd, epoch).Intent.ActionKey.Value);

            Assert.All(rotation.NamedCommands, cmd => Assert.NotNull(cmd.Spec));
            Assert.Equal(NamedCommandOutcome.Execute, rotation.InvokeNamedCommand(frame, "mit.party.addle", epoch).Outcome);
            Assert.Equal(NamedCommandOutcome.Execute, rotation.InvokeNamedCommand(frame, "mit.party.gobskin", epoch).Outcome);
            Assert.Equal(NamedCommandOutcome.Execute, rotation.InvokeNamedCommand(frame, "mit.self.diamondback", epoch).Outcome);
            Assert.Equal(NamedCommandOutcome.Execute, rotation.InvokeNamedCommand(frame, "util.cleanse.exuviation", epoch).Outcome);
            Assert.Equal(NamedCommandOutcome.Execute, rotation.InvokeNamedCommand(frame, "util.anti_kb", epoch).Outcome);
            return true;
        });
    }

    [Fact]
    public void EmptyResolverContextAndMovementSwiftcastAndReachabilityFollowPitfalls()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var emptyResolverCtx = new ResolverContext(1, default);

        // 1. P-10: 空 ResolverContext 构造下 Pull/Always/Gcd/Ogcd 均应安全回退默认值，不得抛出 SettingAccessException。
        var standardGcdFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: true, canSubmitGcd: true, canSubmitOgcd: false);
        frozen.Update?.Invoke(standardGcdFrame, lifecycleCtx);
        var gcdDecision = frozen.ResolverHandlers["Gcd:blue-mage-gcd"](standardGcdFrame, emptyResolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);

        var pullFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: false, canSubmitGcd: true, canSubmitOgcd: false);
        frozen.Update?.Invoke(pullFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Pull:blue-mage-pull"](pullFrame, emptyResolverCtx).Outcome);

        // 1b. 开怪准备窗 Fallback：PullWindowOpen = true 且 PrePullOpenMs 非 > 0 时，跳过 PickPrecombatGcd 直接放行起手攻击。
        var outOfCombatDummy = new EntitySnapshot[]
        {
            new(Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(3f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, false, 100_000, 100_000, 0, 0, null, IsDummy: true)
        };
        var precombatIdleFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, entities: outOfCombatDummy);
        frozen.Update?.Invoke(precombatIdleFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:blue-mage-gcd"](precombatIdleFrame, emptyResolverCtx).Outcome);

        var activeCountdownFrame = precombatIdleFrame with
        {
            Encounter = precombatIdleFrame.Encounter with { CountdownRemainingMs = 100 },
            ExecutionWindow = precombatIdleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 100 }
        };
        frozen.Update?.Invoke(activeCountdownFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:blue-mage-gcd"](activeCountdownFrame, emptyResolverCtx).Outcome);

        var pullWindowFrame = precombatIdleFrame with
        {
            ExecutionWindow = precombatIdleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = null }
        };
        frozen.Update?.Invoke(pullWindowFrame, lifecycleCtx);
        var pullWindowGcd = frozen.ResolverHandlers["Gcd:blue-mage-gcd"](pullWindowFrame, emptyResolverCtx);
        Assert.Equal(ResolverOutcome.Execute, pullWindowGcd.Outcome);
        Assert.Contains(pullWindowGcd.Intent.ActionKey.Value, new[] { "whistle", "bristle", "breath-of-magic", "moon-flute", "sonic-boom" });

        // 2. P-06 / P-13: 移动且近战可打瞬发哥布林乱拳时，oGCD（含复唱期前瞻）不应恐慌抢交即刻咏唱；超近战距且无瞬发 GCD 时由 Always 空闲通道触发即刻。
        var movingMeleeOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, moving: true, distanceYalms: 2f,
            actionOverride: state => state.ActionKey.Value is "moon-flute" or "nightbloom" or "both-ends" or "sea-shanty" or "being-mortal" or "phantom-flurry" or "surpanakha" or "shock-strike" or "glass-dance" or "quasar" or "j-kick" or "eruption" or "feather-rain"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000, CurrentCharges = 0 }
                : state);
        frozen.Update?.Invoke(movingMeleeOgcdFrame, lifecycleCtx);
        var movingMeleeOgcd = frozen.ResolverHandlers["Ogcd:blue-mage-ogcd"](movingMeleeOgcdFrame, emptyResolverCtx);
        AssertNotAction(movingMeleeOgcd, "swiftcast");

        var movingMeleeGcdFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, moving: true, distanceYalms: 2f,
            actionOverride: state => state.ActionKey.Value is "moon-flute" or "nightbloom" or "both-ends" or "sea-shanty" or "being-mortal" or "phantom-flurry" or "surpanakha" or "shock-strike" or "glass-dance" or "quasar" or "j-kick" or "eruption" or "feather-rain"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000, CurrentCharges = 0 }
                : state);
        frozen.Update?.Invoke(movingMeleeGcdFrame, lifecycleCtx);
        var movingMeleeGcd = frozen.ResolverHandlers["Gcd:blue-mage-gcd"](movingMeleeGcdFrame, emptyResolverCtx);
        Assert.Equal(ResolverOutcome.Execute, movingMeleeGcd.Outcome);
        Assert.Equal("goblin-punch", movingMeleeGcd.Intent.ActionKey.Value);

        var movingDistantIdleFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, moving: true, distanceYalms: 10f,
            actionOverride: state => state.ActionKey.Value is "eruption" or "feather-rain" or "shock-strike" or "glass-dance" or "quasar" or "j-kick" or "surpanakha" or "nightbloom" or "both-ends" or "sea-shanty" or "being-mortal" or "phantom-flurry"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000, CurrentCharges = 0 }
                : state);
        frozen.Update?.Invoke(movingDistantIdleFrame, lifecycleCtx);
        var idleSwift = frozen.ResolverHandlers["Always:blue-mage-idle-ogcd"](movingDistantIdleFrame, emptyResolverCtx);
        Assert.Equal(ResolverOutcome.Execute, idleSwift.Outcome);
        Assert.Equal("swiftcast", idleSwift.Intent.ActionKey.Value);
        Assert.True(idleSwift.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        // 3. P-11: 原生 IsActionTargetReachable 返回 false 拦截近战锋利菜刀时，即使距离 2m 也应立即降级到音爆，不得死锁。
        var meleeBlockedFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, distanceYalms: 2f,
            actionOverride: state => state.ActionKey.Value is "sharpened-knife" or "sonic-boom"
                ? state
                : state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000, CurrentCharges = 0 });
        var spyFrame = new ReachabilitySpyFrame(meleeBlockedFrame, (key, _) => key.Value == "sharpened-knife" ? false : null);
        frozen.Update?.Invoke(spyFrame, lifecycleCtx);
        var fallbackGcd = frozen.ResolverHandlers["Gcd:blue-mage-gcd"](spyFrame, emptyResolverCtx);
        Assert.Equal(ResolverOutcome.Execute, fallbackGcd.Outcome);
        Assert.Equal("sonic-boom", fallbackGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonDyingTrashHoldsBurstAndDotsWhileBossAndHighEndPass()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var defaultCtx = new ResolverContext(1, default);
        var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);

        // 1. 4 人本小怪残血波次（默认 dungeon-save-burst = true）：保留月之笛、长跳 DoT 与 90s/120s 蛮神大招/穿甲散弹/鬼宿脚。
        var dyingTrashGcdFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, isDungeon: true, inBossBattle: false, entities: dyingPack);
        frozen.Update?.Invoke(dyingTrashGcdFrame, lifecycleCtx);
        var trashGcd = frozen.ResolverHandlers["Gcd:blue-mage-gcd"](dyingTrashGcdFrame, defaultCtx);
        AssertNotAction(trashGcd, "moon-flute");
        AssertNotAction(trashGcd, "breath-of-magic");
        AssertNotAction(trashGcd, "mortal-flame");
        AssertNotAction(trashGcd, "song-of-torment");
        AssertNotAction(trashGcd, "matra-magic");
        AssertNotAction(trashGcd, "triple-trident");

        var dyingTrashOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, isDungeon: true, inBossBattle: false, entities: dyingPack,
            actionOverride: state => state.ActionKey.Value is "eruption" or "feather-rain"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : state);
        frozen.Update?.Invoke(dyingTrashOgcdFrame, lifecycleCtx);
        var trashOgcd = frozen.ResolverHandlers["Ogcd:blue-mage-ogcd"](dyingTrashOgcdFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.NoDecision, trashOgcd.Outcome);

        // 2. 4 人本 Boss 战（即便同样 20% 血量）：自动放行月之笛与月下彼岸花等爆发技能。
        var bossEntity = new EntitySnapshot[]
        {
            new(7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 2), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 20_000, 100_000, 0, 0, null)
            {
                IsBoss = true
            }
        };
        var bossGcdFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, isDungeon: true, inBossBattle: true, entities: bossEntity,
            actionOverride: state => state.ActionKey.Value is "breath-of-magic" or "mortal-flame"
                ? state with { Availability = Availability.Unavailable, IsUnlocked = false, IsUsable = false }
                : state.ActionKey.Value == "triple-trident"
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                    : state);
        frozen.Update?.Invoke(bossGcdFrame, lifecycleCtx);
        var bossGcd = frozen.ResolverHandlers["Gcd:blue-mage-gcd"](bossGcdFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, bossGcd.Outcome);
        Assert.Equal("moon-flute", bossGcd.Intent.ActionKey.Value);

        var bossOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, isDungeon: true, inBossBattle: true, entities: bossEntity,
            statuses: new[] { new StatusSnapshot(1, WaxingNocturneStatus, 1, 12_000, 1) });
        frozen.Update?.Invoke(bossOgcdFrame, lifecycleCtx);
        var bossOgcd = frozen.ResolverHandlers["Ogcd:blue-mage-ogcd"](bossOgcdFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, bossOgcd.Outcome);
        Assert.Equal("nightbloom", bossOgcd.Intent.ActionKey.Value);

        // 3. 宿主关闭道中留爆发（DungeonSaveBurstDisabled = true）：残血波次不再扣留月之笛与月下彼岸花。
        var highEndGcdFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, isDungeon: true, inBossBattle: false, entities: dyingPack,
            actionOverride: state => state.ActionKey.Value is "breath-of-magic" or "mortal-flame"
                ? state with { Availability = Availability.Unavailable, IsUnlocked = false, IsUsable = false }
                : state.ActionKey.Value == "triple-trident"
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                    : state) with { DungeonSaveBurstDisabled = true };
        frozen.Update?.Invoke(highEndGcdFrame, lifecycleCtx);
        var highEndGcd = frozen.ResolverHandlers["Gcd:blue-mage-gcd"](highEndGcdFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, highEndGcd.Outcome);
        Assert.Equal("moon-flute", highEndGcd.Intent.ActionKey.Value);

        var highEndOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, isDungeon: true, inBossBattle: false, entities: dyingPack,
            statuses: new[] { new StatusSnapshot(1, WaxingNocturneStatus, 1, 12_000, 1) },
            actionOverride: state => state.ActionKey.Value is "eruption" or "feather-rain"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : state) with { DungeonSaveBurstDisabled = true };
        frozen.Update?.Invoke(highEndOgcdFrame, lifecycleCtx);
        var highEndOgcd = frozen.ResolverHandlers["Ogcd:blue-mage-ogcd"](highEndOgcdFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, highEndOgcd.Outcome);
        Assert.Equal("nightbloom", highEndOgcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void DualPresetsAndChangelogConfigureHighEndAndDungeonModes()
    {
        var frozen = LoadFrozenRotation();
        var ui = Assert.IsType<RotationUi>(frozen.Ui);
        Assert.Equal("4.2.0", ui.Changelog[0].Version);
        Assert.Equal(5, ui.Hotkeys.Count);

        var controlsPane = Assert.Single(ui.Panes, p => p.Key == "controls");
        Assert.DoesNotContain("dungeon-save-burst", controlsPane.ItemKeys);
        Assert.DoesNotContain(ui.Controls, c => c.Key == "dungeon-save-burst");

        var highEnd = Assert.Single(ui.Presets, p => p.Key == "preset.high_end");
        var dungeon = Assert.Single(ui.Presets, p => p.Key == "preset.dungeon");

        Assert.Contains("mut.moon_flute.on", highEnd.MutationKeys);
        Assert.Contains("mut.heal.on", highEnd.MutationKeys);
        Assert.Contains("mut.cleanse.on", highEnd.MutationKeys);
        Assert.Contains("mut.final_sting.off", highEnd.MutationKeys);

        Assert.Contains("mut.moon_flute.on", dungeon.MutationKeys);

        var world = CreateBlueMageWorld(80);
        InRotation(world, mitigate: false, heal: true, (_, _, _) =>
        {
            var session = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.True(session.ApplyPreset("preset.high_end"));
            Assert.True(session.ApplyPreset("preset.dungeon"));
            return true;
        });
    }

    private static FrozenRotation LoadFrozenRotation()
    {
        var assemblyPath = Path.Combine(BuiltPackageDirectory(), PackageAssembly);
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private static EntitySnapshot[] BuildHostilePack(int count, bool inCombat, uint hp = 10_000_000, uint maxHp = 10_000_000) =>
        Enumerable.Range(0, count).Select(i => new EntitySnapshot(
            (ulong)(7 + i), (uint)(1 + i), CombatEntityCategory.Hostile, new Vector3(i, 0, 2), 0.5f, 0f,
            false, false, null, null, true, true, false, inCombat, hp, maxHp, 0, 0, null, IsDummy: false)).ToArray();

    private static CombatFrame BuildResolverFrame(
        ActionCatalog catalog,
        bool inCombat,
        long nowMs = 5_000,
        StatusSnapshot[]? statuses = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = false,
        bool moving = false,
        bool? ogcdQueueOpen = null,
        bool isDungeon = false,
        bool inBossBattle = false,
        float distanceYalms = 2f,
        EntitySnapshot[]? entities = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        var resolvedEntities = entities ?? new[]
        {
            new EntitySnapshot(
                7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, distanceYalms), 0.5f, 0f,
                false, false, null, null, true, true, false, inCombat, 10_000_000, 10_000_000, 0, 0, null)
        };
        var targetId = resolvedEntities.Length > 0 ? resolvedEntities[0].ObjectId : (ulong?)null;
        harness.Player = new PlayerSnapshot(
            1, JobId.BlueMage, 80, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: targetId)
        {
            HitboxRadiusYalms = 0.5f
        };
        harness.CurrentTarget = targetId is { } tid ? new CurrentTargetSnapshot(tid) : default;
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? nowMs : null, null, 1, 1,
            DutyState.InProgress, 1, false, !isDungeon, false, 80)
        {
            IsDungeon = isDungeon,
            InBossBattle = inBossBattle
        };
        harness.Entities.Clear();
        harness.Entities.AddRange(resolvedEntities);
        harness.Statuses.Clear();
        if (statuses is not null)
            harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        var catalogByKey = catalog.Entries.ToDictionary(static e => e.Key, static e => e);
        var overridden = captured.ActionStates.ToArray();
        for (var i = 0; i < overridden.Length; i++)
        {
            var entry = catalogByKey[overridden[i].ActionKey];
            var isGcd = entry.Kind == ActionKind.Gcd;
            var castTimeMs = entry.Kind == ActionKind.Ogcd || entry.Key.Value == "goblin-punch"
                ? 0L
                : entry.Key.Value is "sonic-boom" or "sharpened-knife" or "bristle" or "whistle" or "winged-reprobation"
                    or "magic-hammer" or "candy-cane" or "off-guard" or "peculiar-light"
                    ? 1_000L
                    : 2_000L;
            var charges = entry.Key.Value == "surpanakha" ? (byte)4 : (byte)1;
            var state = overridden[i] with
            {
                Availability = Availability.Available,
                IsUnlocked = true,
                IsUsable = !(isGcd && !canSubmitGcd),
                IsOffCooldown = true,
                CooldownRemainingMs = 0,
                IsResourceSufficient = true,
                CastTimeMs = castTimeMs,
                CurrentCharges = charges,
                MaximumCharges = charges,
            };
            overridden[i] = actionOverride is not null ? actionOverride(state) : state;
        }

        return captured with
        {
            ActionStates = overridden,
            ExecutionWindow = BuildExecutionWindow(canSubmitGcd, canSubmitOgcd, ogcdQueueOpen)
        };
    }

    private static ExecutionWindow BuildExecutionWindow(bool canSubmitGcd, bool canSubmitOgcd, bool? ogcdQueueOpen = null) =>
        new(
            GcdCycle: 1,
            GcdDurationMs: 2_500,
            GcdRemainingMs: canSubmitGcd ? 0 : 1_200,
            GcdQueueOpenMs: 500,
            AnimationLockRemainingMs: 0,
            EstimatedLatencyMs: 50,
            SafetyMarginMs: 100,
            WeaveLockBudgetMs: 600,
            WeavesThatFit: canSubmitOgcd ? 2 : 0,
            AllowedWeaves: canSubmitOgcd ? 2 : 0,
            ConfirmedWeaveCount: 0,
            SubmittedWeaveReservations: 0,
            SubmittedReservations: 0,
            RemainingWeaveCapacity: canSubmitOgcd ? 2 : 0,
            CanSubmitGcd: canSubmitGcd,
            OgcdQueueOpen: ogcdQueueOpen ?? canSubmitOgcd,
            CanSubmitOgcd: canSubmitOgcd,
            SecondHalfOpen: false,
            ClosedForCycle: false);

    private static void AssertNotAction(ResolverResult decision, string unexpectedKey)
    {
        if (decision.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual(unexpectedKey, decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void SimulationHooksStackBristleTingleHarmonizeAndExposePotionAndAoeSpecs()
    {
        var pack = JobCatalog.For(JobId.BlueMage)!;
        Assert.Equal(SimulatedPotions.Intelligence, pack.World.Potion);
        Assert.Contains(SimulatedPotions.MedicatedModifier, pack.World.DamageModifiers);

        var specs = pack.World.ActionsForLevel(80).ToDictionary(s => s.ActionId);
        Assert.Equal(AEAssist4.Jobs.BlueMage.BlueMageJobFacts.EruptionRadius, specs[EruptionId].AoeRadiusYalms);
        Assert.Equal(AEAssist4.Jobs.BlueMage.BlueMageJobFacts.EruptionRadius, specs[11426u].AoeRadiusYalms);
        Assert.True(specs[11426u].AoeAppliesTargetStatuses);
        Assert.True(specs[SurpanakhaId].AoeFromSelf);
        Assert.Equal(AEAssist4.Jobs.BlueMage.BlueMageJobFacts.BreathOfMagicRadius, specs[BreathOfMagicId].AoeRadiusYalms);

        Assert.True(specs.TryGetValue(11417u, out var mightyGuardSpec));
        Assert.Contains(mightyGuardSpec.AppliedStatuses!, s => s.StatusId == AEAssist4.Jobs.BlueMage.BlueMageJobFacts.MightyGuardStatus);
        Assert.Contains(specs[LucidId].AppliedStatuses!,
            s => s.StatusId == AEAssist4.Jobs.BlueMage.BlueMageJobFacts.LucidStatus
                 && s.DurationMs == AEAssist4.Jobs.BlueMage.BlueMageJobFacts.LucidDurationMs);
        Assert.Contains(specs[7561u].AppliedStatuses!,
            s => s.StatusId == AEAssist4.Jobs.BlueMage.BlueMageJobFacts.SwiftcastStatus
                 && s.DurationMs == AEAssist4.Jobs.BlueMage.BlueMageJobFacts.SwiftcastDurationMs);

        // 验证怒发冲冠/哔哩哔哩/口笛不再被 34576/34574/23285/11400/34563 的提前返回短路。
        var marcatoWorld = CreateBlueMageWorld(80);
        marcatoWorld.SetStatuses([
            new StatusSnapshot(marcatoWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.BristleStatus, marcatoWorld.Player.ObjectId, 30_000, 1),
            new StatusSnapshot(marcatoWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.WingedRedemptionStatus, marcatoWorld.Player.ObjectId, 10_000, 1),
        ]);
        Assert.True(marcatoWorld.TryUseAction(34574u,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);
        marcatoWorld.Advance(2_500);
        Assert.Equal(660, marcatoWorld.TotalPotency, 1);

        var matraWorld = CreateBlueMageWorld(80);
        matraWorld.DeclareHitScalings([.. pack.World.HitScalings]);
        matraWorld.SetStatuses([
            new StatusSnapshot(matraWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.BristleStatus, matraWorld.Player.ObjectId, 30_000, 1),
            new StatusSnapshot(matraWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.MimicryDpsStatus, matraWorld.Player.ObjectId, 600_000, 1),
        ]);
        Assert.True(matraWorld.TryUseAction(23285u,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);
        matraWorld.Advance(2_500);
        Assert.Equal(1200, matraWorld.TotalPotency, 1);

        var knifeWorld = CreateBlueMageWorld(80);
        knifeWorld.SetStatuses([
            new StatusSnapshot(knifeWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.TingleStatus, knifeWorld.Player.ObjectId, 15_000, 1),
            new StatusSnapshot(knifeWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.HarmonizeStatus, knifeWorld.Player.ObjectId, 30_000, 1),
            new StatusSnapshot(Enemy, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.StunStatus, knifeWorld.Player.ObjectId, 5_000, 1),
        ]);
        Assert.True(knifeWorld.TryUseAction(SharpenedKnifeId,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);
        knifeWorld.Advance(1_500);
        Assert.Equal(990, knifeWorld.TotalPotency, 1);

        var wingWorld = CreateBlueMageWorld(80);
        wingWorld.SetStatuses([
            new StatusSnapshot(wingWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.WingedReprobationStatus, wingWorld.Player.ObjectId, 600_000, 3),
            new StatusSnapshot(wingWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.TingleStatus, wingWorld.Player.ObjectId, 15_000, 1),
            new StatusSnapshot(wingWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.HarmonizeStatus, wingWorld.Player.ObjectId, 30_000, 1),
        ]);
        Assert.True(wingWorld.TryUseAction(34576u,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);
        wingWorld.Advance(1_500);
        Assert.Equal(900, wingWorld.TotalPotency, 1);

        var goblinWorld = CreateBlueMageWorld(80);
        goblinWorld.SetStatuses([
            new StatusSnapshot(goblinWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.MightyGuardStatus, goblinWorld.Player.ObjectId, 600_000, 1),
            new StatusSnapshot(goblinWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.TingleStatus, goblinWorld.Player.ObjectId, 15_000, 1),
            new StatusSnapshot(goblinWorld.Player.ObjectId, AEAssist4.Jobs.BlueMage.BlueMageJobFacts.HarmonizeStatus, goblinWorld.Player.ObjectId, 30_000, 1),
        ]);
        Assert.True(goblinWorld.TryUseAction(34563u,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);
        Assert.Equal(576, goblinWorld.TotalPotency, 1);
    }

    [Fact]
    public void PotionSettingIsOptInAndConsumesIntelligencePotionInMoonFluteWithWeaveRoom()
    {
        var defaultWorld = CreateBlueMageWorld(80);
        defaultWorld.Declare(SimulatedPotions.Intelligence);
        defaultWorld.SetPotionItemId(SimulatedPotions.IntelligencePotionItemId);
        var defaultRun = Run(defaultWorld, 20_000, potion: false);
        Assert.DoesNotContain(defaultRun, static a => a.ActualId == SimulatedPotions.IntelligencePotionItemId);

        var enabledWorld = CreateBlueMageWorld(80);
        enabledWorld.Declare(SimulatedPotions.Intelligence);
        enabledWorld.SetPotionItemId(SimulatedPotions.IntelligencePotionItemId);
        var enabledRun = Run(enabledWorld, 20_000, potion: true);
        Assert.Equal(1, enabledRun.Count(static a => a.ActualId == SimulatedPotions.IntelligencePotionItemId));
        Assert.True(enabledWorld.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)enabledWorld.Player.ObjectId, out _));

        // Direct weave-room check on loaded oGCD resolver: 600ms remaining blocks potion, 1200ms allows it.
        var builtDir = BuiltPackageDirectory();
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(builtDir, PackageAssembly));
        var packageType = asm.GetTypes().Single(static t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var frozen = package.CreateRotation(info.RotationId).Freeze();
        var ogcdKey = frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key;
        var ogcdHandler = frozen.ResolverHandlers[ogcdKey];

        var sim = CreateBlueMageWorld(80);
        sim.Declare(SimulatedPotions.Intelligence);
        sim.SetPotionItemId(SimulatedPotions.IntelligencePotionItemId);
        sim.SetEncounter(sim.Encounter with { InCombat = true, CombatElapsedMs = 5_000 });
        sim.SetStatuses([new StatusSnapshot(sim.Player.ObjectId, WaxingNocturneStatus, sim.Player.ObjectId, 14_000, 1)]);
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
    public void SurpanakhaPhantomFlurryAndSwiftcastPendingGuardsPreventInterruptions()
    {
        var builtDir = BuiltPackageDirectory();
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(builtDir, PackageAssembly));
        var packageType = asm.GetTypes().Single(static t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var frozen = package.CreateRotation(info.RotationId).Freeze();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:blue-mage-gcd").Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];
        var emptyCtx = new ResolverContext(1, default);

        var sim = CreateBlueMageWorld(80);
        sim.SetEncounter(sim.Encounter with { InCombat = true, CombatElapsedMs = 5_000 });
        var publisher = new CombatFramePublisher(sim, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var openWindow = new ExecutionWindow(
            GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
            AnimationLockRemainingMs: 0, EstimatedLatencyMs: 0, SafetyMarginMs: 0,
            WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
            ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
            RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true,
            CanSubmitOgcd: true, SecondHalfOpen: false, ClosedForCycle: false);

        // 1. Surpanakha recently submitted before SurpanakhaFuryStatus lands (on 1s recast) -> holds oGCD & GCD against Swiftcast/filler.
        ResolverResult ogcdUnderSurpanakha = ResolverResult.NoDecision;
        ResolverResult gcdUnderSurpanakha = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var states = frame.ActionStates.ToArray();
            for (var i = 0; i < states.Length; i++)
            {
                if (states[i].ActionKey.Value == "surpanakha")
                    states[i] = states[i] with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 3, MaximumCharges = 4, CooldownRemainingMs = 500 };
            }
            var surpFrame = frame with
            {
                ExecutionWindow = openWindow,
                ActionStates = states,
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(1, new(1, 1), null, new("surpanakha"), SurpanakhaId,
                        sim.Player.ObjectId, sim.Player.ObjectId, null, frame.Header.SampledAtMs - 200,
                        ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            ogcdUnderSurpanakha = ogcdHandler(surpFrame, emptyCtx);
            gcdUnderSurpanakha = gcdHandler(surpFrame, emptyCtx);
        }));
        Assert.Equal(ResolverOutcome.StopLane, ogcdUnderSurpanakha.Outcome);
        Assert.Equal(ResolverOutcome.NoDecision, gcdUnderSurpanakha.Outcome);

        // 2. Phantom Flurry starting -> ChannelGuard stops both GCD and oGCD lanes.
        ResolverResult gcdUnderPhantom = ResolverResult.NoDecision;
        ResolverResult ogcdUnderPhantom = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var phantomFrame = frame with
            {
                ExecutionWindow = openWindow,
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(2, new(1, 2), null, new("phantom-flurry"), 23288u,
                        sim.Player.ObjectId, sim.Player.ObjectId, null, frame.Header.SampledAtMs - 200,
                        ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            gcdUnderPhantom = gcdHandler(phantomFrame, emptyCtx);
            ogcdUnderPhantom = ogcdHandler(phantomFrame, emptyCtx);
        }));
        Assert.Equal(ResolverOutcome.StopLane, gcdUnderPhantom.Outcome);
        Assert.Equal(ResolverOutcome.StopLane, ogcdUnderPhantom.Outcome);

        // 3. Swiftcast recently submitted before SwiftcastStatus lands -> holds Goblin Punch (moving) and Sonic Boom (stationary).
        ResolverResult movingGcdUnderSwift = ResolverResult.NoDecision;
        ResolverResult stationaryGcdUnderSwift = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var swiftHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(3, new(1, 3), null, new("swiftcast"), 7561u,
                    sim.Player.ObjectId, sim.Player.ObjectId, null, frame.Header.SampledAtMs - 200,
                    ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            });
            var states = frame.ActionStates.ToArray();
            for (var i = 0; i < states.Length; i++)
            {
                var k = states[i].ActionKey.Value;
                if (k is not ("goblin-punch" or "sonic-boom" or "water-cannon"))
                    states[i] = states[i] with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 };
            }
            var baseSwiftFrame = frame with
            {
                ExecutionWindow = openWindow,
                ActionStates = states,
                ExecutionHistory = swiftHistory
            };
            stationaryGcdUnderSwift = gcdHandler(baseSwiftFrame, emptyCtx);
            var movingSwiftFrame = baseSwiftFrame with { Player = baseSwiftFrame.Player with { IsMoving = true } };
            movingGcdUnderSwift = gcdHandler(movingSwiftFrame, emptyCtx);
        }));
        Assert.NotEqual("sonic-boom", stationaryGcdUnderSwift.Intent.ActionKey.Value);
        Assert.NotEqual("goblin-punch", movingGcdUnderSwift.Intent.ActionKey.Value);
    }

    [Fact]
    public void PhantomFlurryFinisherDebouncesWhileChannelingAndClearsStallAfterStatusEnds()
    {
        const uint phantomFlurryId = 23288u;
        const uint phantomFlurryFinishId = 23289u;
        const uint phantomFlurryStatus = 2502u;

        var builtDir = BuiltPackageDirectory();
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(builtDir, PackageAssembly));
        var packageType = asm.GetTypes().Single(static t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var frozen = package.CreateRotation(info.RotationId).Freeze();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:blue-mage-gcd").Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];
        var emptyCtx = new ResolverContext(1, default);

        var sim = CreateBlueMageWorld(80);
        sim.SetEncounter(sim.Encounter with { InCombat = true, CombatElapsedMs = 8_000 });
        var publisher = new CombatFramePublisher(sim, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var openWindow = new ExecutionWindow(
            GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
            AnimationLockRemainingMs: 0, EstimatedLatencyMs: 0, SafetyMarginMs: 0,
            WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
            ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
            RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true,
            CanSubmitOgcd: true, SecondHalfOpen: false, ClosedForCycle: false);

        ResolverResult firstFinisher = ResolverResult.NoDecision;
        ResolverResult debouncedFinisher = ResolverResult.NoDecision;
        ResolverResult gcdAfterFinish = ResolverResult.NoDecision;
        ResolverResult ogcdAfterFinish = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var states = frame.ActionStates.ToArray();
            for (var i = 0; i < states.Length; i++)
            {
                if (states[i].ActionKey.Value == "phantom-flurry")
                    states[i] = states[i] with { ResolvedId = phantomFlurryFinishId, IsUnlocked = true, IsUsable = true };
            }

            // 1. 鬼宿脚剩余 ≤ 700ms 且尚未提交终结技时，应提交终结技。
            var readyToFinishFrame = frame with
            {
                ExecutionWindow = openWindow,
                ActionStates = states,
                Statuses = new[] { new StatusSnapshot(sim.Player.ObjectId, phantomFlurryStatus, sim.Player.ObjectId, 500, 1) },
                StatusIndex = default,
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(1, new(1, 1), null, new("phantom-flurry"), phantomFlurryId,
                        sim.Player.ObjectId, sim.Player.ObjectId, null, frame.Header.SampledAtMs - 4_500,
                        ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect)
                })
            };
            firstFinisher = ogcdHandler(readyToFinishFrame, emptyCtx);

            // 2. 终结技已提交但状态尚未清除前，防抖禁止同一窗重复提交终结技。
            var debouncedFinishFrame = readyToFinishFrame with
            {
                Statuses = new[] { new StatusSnapshot(sim.Player.ObjectId, phantomFlurryStatus, sim.Player.ObjectId, 400, 1) },
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(2, new(1, 2), null, new("phantom-flurry"), phantomFlurryFinishId,
                        sim.Player.ObjectId, sim.Player.ObjectId, null, frame.Header.SampledAtMs - 100,
                        ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            debouncedFinisher = ogcdHandler(debouncedFinishFrame, emptyCtx);

            // 3. 终结技落地并清除引导状态后，GCD 与 oGCD 立即恢复出招，不再白白等待 1200ms 通道防抖。
            var postFinishStates = frame.ActionStates.ToArray();
            for (var i = 0; i < postFinishStates.Length; i++)
            {
                if (postFinishStates[i].ActionKey.Value == "phantom-flurry")
                {
                    postFinishStates[i] = postFinishStates[i] with
                    {
                        ResolvedId = phantomFlurryId, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 115_000
                    };
                }
            }
            var clearedAfterFinishFrame = frame with
            {
                ExecutionWindow = openWindow,
                ActionStates = postFinishStates,
                Statuses = Array.Empty<StatusSnapshot>(),
                StatusIndex = default,
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(3, new(1, 3), null, new("phantom-flurry"), phantomFlurryFinishId,
                        sim.Player.ObjectId, sim.Player.ObjectId, null, frame.Header.SampledAtMs - 200,
                        ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect)
                })
            };
            gcdAfterFinish = gcdHandler(clearedAfterFinishFrame, emptyCtx);
            ogcdAfterFinish = ogcdHandler(clearedAfterFinishFrame, emptyCtx);
        }));

        Assert.Equal(ResolverOutcome.Execute, firstFinisher.Outcome);
        Assert.Equal("phantom-flurry", firstFinisher.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.StopLane, debouncedFinisher.Outcome);
        Assert.Equal(ResolverOutcome.Execute, gcdAfterFinish.Outcome);
        Assert.NotEqual(ResolverOutcome.StopLane, ogcdAfterFinish.Outcome);

        // 4. 减伤侧在鬼宿脚起手待落地期间不得插即刻，终结技结束后立即放行。
        InRotation(CreateBlueMageWorld(80), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var epoch = combat.Snapshot.Epoch;
            var entries = rotation.ActionCatalog.Entries.Where(e => e.CanonicalId is AddleId or 7561u or 18304u or 23288u);
            var enemy = Hostile(Enemy, 5).Snapshot;
            var baseMitFrame = default(CombatFrame) with
            {
                Header = new(5_000, 1, 1),
                AutoMitigationEnabled = true,
                Encounter = default(EncounterSnapshot) with { InCombat = true, DutyState = DutyState.InProgress },
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.BlueMage,
                    IsDead = false,
                    ObjectId = SimulatedPlayer.Default.ObjectId,
                    Level = 80,
                    PositionYalms = Vector3.Zero,
                    HitboxRadiusYalms = 0.5f,
                    InCombat = true,
                    CurrentTargetObjectId = Enemy,
                    CurrentMp = 10_000,
                    MaxMp = 10_000
                },
                CurrentTarget = new CurrentTargetSnapshot(Enemy),
                Entities = new[] { Self().Snapshot, enemy },
                ExecutionWindow = default(ExecutionWindow) with { CanSubmitOgcd = true, GcdRemainingMs = 1_000 },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key,
                    Availability = Availability.Available,
                    CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = entry.CanonicalId != AddleId,
                    IsOffCooldown = entry.CanonicalId != AddleId,
                    CooldownRemainingMs = entry.CanonicalId == AddleId ? 30_000 : 0,
                    IsResourceSufficient = true,
                    TargetCompatibility = entry.TargetCompatibility,
                    RangeYalms = 25f
                }).ToArray()
            };
            var stack = new MitigationRequest(0, 0, 8_000) { MarkerKind = DamageMarkerKind.Stack };

            var startingFlurryFrame = baseMitFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(1, new(1, 1), null, new("phantom-flurry"), phantomFlurryId,
                        baseMitFrame.Player.ObjectId, baseMitFrame.Player.ObjectId, null, 4_800,
                        ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            Assert.Null(rotation.ResolveMitigation(startingFlurryFrame, stack, epoch));

            var finishedFlurryFrame = baseMitFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(2, new(1, 2), null, new("phantom-flurry"), phantomFlurryFinishId,
                        baseMitFrame.Player.ObjectId, baseMitFrame.Player.ObjectId, null, 4_800,
                        ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect)
                })
            };
            var swift = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(finishedFlurryFrame, stack, epoch));
            Assert.Equal("swiftcast", swift.ActionKey.Value);
            return true;
        });
    }

    private sealed class ReachabilitySpyFrame(CombatFrame inner, Func<ActionCatalogKey, ulong, bool?> reachability) : ICombatFrame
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
        public WorldHints WorldHints => inner.WorldHints;
    }

    private static SimulatedCombatWorld CreateBlueMageWorld(
        byte level = 80,
        uint[]? allowedActionIds = null,
        PartyMemberSnapshot[]? allies = null)
    {
        var builtDir = BuiltPackageDirectory();
        var pack = JobCatalog.For(JobId.BlueMage)
            ?? throw new InvalidOperationException("BlueMage job definition is missing.");

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlueMage, Level = 80, Role = JobRole.MagicDps });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 80, SyncedLevel = level < 80 ? level : null });
        var specs = pack.World.ActionsForLevel(level);
        if (allowedActionIds is not null)
        {
            var set = allowedActionIds.ToHashSet();
            specs = specs.Where(s => set.Contains(s.ActionId)).ToArray();
        }

        world.DeclareRange(specs);
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        var party = allies ?? [];
        world.SetParty(party);
        world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true), .. party.Select(PartyEntity)]);
        return world;
    }

    private static ActionAttempt[] Run(
        SimulatedCombatWorld world,
        int duration,
        bool mitigate = false,
        bool heal = true,
        bool burstEnabled = true,
        bool aoeEnabled = true,
        ICombatTimeline? timeline = null,
        bool potion = false) =>
        InRotation(world, mitigate, heal, (host, combat, _) =>
        {
            combat.IsBurstEnabled = burstEnabled;
            combat.IsAoeEnabled = aoeEnabled;
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts, attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        }, timeline, potion);

    private static T InRotation<T>(
        SimulatedCombatWorld world,
        bool mitigate,
        bool heal,
        Func<MockDalamudHost, ICombatRoutineService, IRotationCallbackHost, T> run,
        ICombatTimeline? timeline = null,
        bool potion = false)
    {
        var builtDir = BuiltPackageDirectory();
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

                overrides.AddSingleton(timeline);
            }
        });
        try
        {
            var manager = App.Resolve<RotationManager>();
            InstallBuiltPackage(builtDir, manager.AcrRootDirectory, PackageFolder);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            var configuration = App.Resolve<Configuration>();
            configuration.TargetSelector.Enabled = false;
            configuration.CombatRoutine.AutoMitigation = mitigate;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            if (!heal)
                Assert.True(ui.SetControl("heal", SettingValue.FromBool(false)));
            configuration.CombatRoutine.AutoPotion = potion;
            ui.PublishFrame();
            host.MockFramework.TriggerFrame();
            return run(host, combat, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation).Rotation);
        }
        finally
        {
            core.Dispose();
        }
    }

    internal static string BuiltPackageDirectory()
    {
        var dir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        if (!File.Exists(Path.Combine(dir, PackageFolder + ".dll")))
            throw new FileNotFoundException($"Built package '{PackageFolder}' not found in {dir}");
        return dir;
    }

    internal static void InstallBuiltPackage(string sourceRoot, string acrRootDirectory, string folder)
    {
        var destination = Path.Combine(acrRootDirectory, folder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }
    }

    private static PartyMemberSnapshot Ally(ulong id, byte slot, uint hp, float x) =>
        new(slot, id, JobId.Paladin, 80, hp, 100, 10_000, 10_000, hp == 0)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(x, 0, 0), Role = JobRole.Tank };

    private static SimEntity Self() => Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100);

    private static SimEntity Hostile(ulong id, float x, bool dummy = false) =>
        Entity(id, CombatEntityCategory.Hostile, new Vector3(x, 0, 0), 100_000, dummy);

    private static SimEntity PartyEntity(PartyMemberSnapshot member) =>
        Entity(member.ObjectId, CombatEntityCategory.PartyMember, member.PositionYalms!.Value, member.CurrentHp!.Value);

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp, bool dummy = false) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, hp == 0, true, hp, Math.Max(100, hp),
            10_000, 10_000, null, IsDummy: dummy), $"Actor {id}");

    private sealed class DummyGaugeSource : IJobGaugeSource
    {
        public BardGauge Bard => default;
        public MachinistGauge Machinist => default;
        public WhiteMageGauge WhiteMage => default;
        public WarriorGauge Warrior => default;
        public PaladinGauge Paladin => default;
        public DarkKnightGauge DarkKnight => default;
        public GunbreakerGauge Gunbreaker => default;
        public ScholarGauge Scholar => default;
        public AstrologianGauge Astrologian => default;
        public SageGauge Sage => default;
        public MonkGauge Monk => default;
        public DragoonGauge Dragoon => default;
        public NinjaGauge Ninja => default;
        public SamuraiGauge Samurai => default;
        public ReaperGauge Reaper => default;
        public ViperGauge Viper => default;
        public DancerGauge Dancer => default;
        public BlackMageGauge BlackMage => default;
        public SummonerGauge Summoner => default;
        public RedMageGauge RedMage => default;
        public PictomancerGauge Pictomancer => default;
        public BeastmasterGauge Beastmaster => default;
    }

    private sealed class ProbeSink : IJobProbeSink
    {
        public List<string> Rows { get; } = [];
        public void Append(string channel, string line) => Rows.Add(line);
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }

    private sealed class StaticCombatTimeline(TimelineSchedule? current, TimelinePhaseState phaseState = default) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => phaseState;
    }
}
