using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过宿主动态加载武僧职业定义与 MonkAI，验证身形功力、震脚必杀技、团辅、时间轴、减伤与标准命令。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class MonkCombatRunTests
{
    private const ulong Enemy = 10;
    private const string PackageFolder = "MonkAI";
    private const string RotationKey = "AEAssist.ACR.MonkAI::ai.mnk";

    private const uint BootshineId = 53;
    private const uint TrueStrikeId = 54;
    private const uint SnapPunchId = 56;
    private const uint TwinSnakesId = 61;
    private const uint ArmOfTheDestroyerId = 62;
    private const uint MantraId = 65;
    private const uint DemolishId = 66;
    private const uint PerfectBalanceId = 69;
    private const uint RockbreakerId = 70;
    private const uint DragonKickId = 74;
    private const uint ForbiddenChakraId = 3547;
    private const uint FormShiftId = 4262;
    private const uint RiddleOfEarthId = 7394;
    private const uint RiddleOfFireId = 7395;
    private const uint BrotherhoodId = 7396;
    private const uint FourPointFuryId = 16473;
    private const uint EnlightenmentId = 16474;
    private const uint SixSidedStarId = 16476;
    private const uint SteelPeakId = 25761;
    private const uint ThunderclapId = 25762;
    private const uint RiddleOfWindId = 25766;
    private const uint ShadowOfTheDestroyerId = 25767;
    private const uint RisingPhoenixId = 25768;
    private const uint PhantomRushId = 25769;
    private const uint SteeledMeditationId = 36940;
    private const uint InspiritedMeditationId = 36941;
    private const uint ForbiddenMeditationId = 36942;
    private const uint EnlightenedMeditationId = 36943;
    private const uint LeapingOpoId = 36945;
    private const uint RisingRaptorId = 36946;
    private const uint PouncingCoeurlId = 36947;
    private const uint ElixirBurstId = 36948;
    private const uint WindsReplyId = 36949;
    private const uint FiresReplyId = 36950;
    private const uint TrueNorthId = 7546;
    private const uint ArmsLengthId = 7548;
    private const uint FeintId = 7549;

    private const uint OpoOpoFormStatus = 107;
    private const uint RaptorFormStatus = 108;
    private const uint CoeurlFormStatus = 109;
    private const uint PerfectBalanceStatus = 110;
    private const uint RiddleOfEarthStatus = 1179;
    private const uint RiddleOfFireStatus = 1181;
    private const uint MeditativeBrotherhoodStatus = 1182;
    private const uint FeintStatus = 1195;
    private const uint FormlessFistStatus = 2513;
    private const uint WindsRuminationStatus = 3842;
    private const uint FiresRuminationStatus = 3843;

    [Theory]
    [InlineData(5, new uint[] { BootshineId, TrueStrikeId, BootshineId }, false)]
    [InlineData(35, new uint[] { BootshineId, TwinSnakesId, DemolishId }, false)]
    [InlineData(70, new uint[] { DragonKickId, TwinSnakesId, DemolishId }, true)]
    [InlineData(100, new uint[] { DragonKickId, TwinSnakesId, DemolishId }, true)]
    public void LevelSyncChoosesAvailableFormComboAndBurstActions(byte level, uint[] expected, bool expectBurst)
    {
        var world = World(level);
        if (level >= 50)
            world.PutOnRecast(PerfectBalanceId, 0);
        var attempts = Run(world, 10_000);
        var formGcds = attempts.Where(a => a.ActualId is BootshineId or TrueStrikeId or SnapPunchId
            or DragonKickId or TwinSnakesId or DemolishId or LeapingOpoId or RisingRaptorId or PouncingCoeurlId);
        Assert.Equal(expected, formGcds.Take(expected.Length).Select(a => a.ActualId));

        var hasRof = attempts.Any(a => a.ActualId == RiddleOfFireId);
        var hasBh = attempts.Any(a => a.ActualId == BrotherhoodId);
        Assert.Equal(expectBurst, hasRof && hasBh);
    }

    [Fact]
    public void FuryStacksAlternateBetweenBuildersAndSpenders()
    {
        var world = World(100);
        world.SetStatuses([new(world.Player.ObjectId, FormlessFistStatus, world.Player.ObjectId, 30_000, 1)]);
        world.PutOnRecast(PerfectBalanceId, 0);
        world.PutOnRecast(RiddleOfFireId, 0);
        world.PutOnRecast(BrotherhoodId, 0);
        world.PutOnRecast(RiddleOfWindId, 0);

        var attempts = Run(world, 14_500);
        var gcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();

        // 第 1 轮：双龙脚 -> 双掌打 -> 破碎拳（积攒 1/1/2 功力）
        // 第 2 轮：猿舞连击 -> 龙颚正拳 -> 豹袭崩拳（消耗 1/1/1 功力）
        Assert.Equal(
            new[] { DragonKickId, TwinSnakesId, DemolishId, LeapingOpoId, RisingRaptorId, PouncingCoeurlId },
            gcds.Take(6));
    }

    [Fact]
    public void PerfectBalanceBuildsLunarSolarAndPhantomRushInSequence()
    {
        var world = World(100);
        var attempts = Run(world, 85_000);

        var elixirIndex = Array.FindIndex(attempts, a => a.ActualId == ElixirBurstId);
        var phoenixIndex = Array.FindIndex(attempts, a => a.ActualId == RisingPhoenixId);
        var phantomIndex = Array.FindIndex(attempts, a => a.ActualId == PhantomRushId);

        Assert.True(elixirIndex >= 0, "Expected Elixir Burst to execute.");
        Assert.True(phoenixIndex > elixirIndex, "Expected Rising Phoenix after Elixir Burst.");
        Assert.True(phantomIndex > phoenixIndex, "Expected Phantom Rush after both Lunar and Solar Nadi are open.");
        Assert.Contains(attempts, a => a.ActualId == FiresReplyId);
        Assert.Contains(attempts, a => a.ActualId == WindsReplyId);
    }

    [Fact]
    public void ChakraSpenderFiresForbiddenChakraAtFiveAndEnlightenmentInAoe()
    {
        var single = World(100, enemies: 1);
        single.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });
        var singleAttempts = Run(single, 3_000);
        Assert.Contains(singleAttempts, a => a.ActualId == ForbiddenChakraId && a.TargetObjectId == Enemy);

        var aoe = World(100, enemies: 4);
        aoe.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });
        var aoeAttempts = Run(aoe, 3_000);
        Assert.Contains(aoeAttempts, a => a.ActualId == EnlightenmentId);
        Assert.Contains(aoeAttempts, a => a.ActualId == ShadowOfTheDestroyerId);
    }

    [Fact]
    public void ChakraLineIgnoresEnemiesBesideTheMonk()
    {
        var world = World();
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2, 0, 0), 100_000),
            Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 4), 100_000),
            Entity(Enemy + 2, CombatEntityCategory.Hostile, new Vector3(0, 0, -4), 100_000)
        ]);
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });
        var attempts = Run(world, 3_000);
        Assert.Contains(attempts, a => a.ActualId == ForbiddenChakraId);
        Assert.DoesNotContain(attempts, a => a.ActualId == EnlightenmentId);
    }

    [Theory]
    [InlineData(74, EnlightenmentId)]
    [InlineData(83, EnlightenmentId)]
    [InlineData(84, ForbiddenChakraId)]
    public void TwoAlignedTargetsRespectChakraPotencyAtSync(byte level, uint expected)
    {
        var world = World(level, enemies: 2);
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });
        var attempts = Run(world, 3_000);
        Assert.Equal(expected, attempts.First(a => a.ActualId is ForbiddenChakraId or EnlightenmentId).ActualId);
    }

    [Theory]
    [InlineData(35, 3, ArmOfTheDestroyerId, TwinSnakesId, RockbreakerId)]
    [InlineData(100, 3, ShadowOfTheDestroyerId, TwinSnakesId, DemolishId)]
    [InlineData(100, 4, ShadowOfTheDestroyerId, FourPointFuryId, RockbreakerId)]
    public void AreaComboChoosesEachFormByLevelAndPackSize(byte level, int enemies, uint first, uint second, uint third)
    {
        var world = World(level, enemies);
        if (level >= 50)
            world.PutOnRecast(PerfectBalanceId, 0);
        var attempts = Run(world, 7_000);
        Assert.Equal(new[] { first, second, third }, attempts.Where(a => a.ActionKind == ActionKind.Gcd)
            .Take(3).Select(a => a.ActualId));
    }

    [Fact]
    public void DisablingFrameworkAoeKeepsMonkOnSingleTargetInAPack()
    {
        var attempts = RunWithFrames(World(100, enemies: 4), 12_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.DoesNotContain(attempts, a => a.ActualId is ArmOfTheDestroyerId or ShadowOfTheDestroyerId
            or FourPointFuryId or RockbreakerId or EnlightenmentId);
        Assert.Contains(attempts, a => a.ActualId is DragonKickId or LeapingOpoId);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void DisablingFrameworkAoeExecutesAllBlitzesAndRepliesWithoutStalling(int enemies)
    {
        const uint HowlingFistId = 25763;
        var attempts = RunWithFrames(World(100, enemies), 85_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        var elixirIndex = Array.FindIndex(attempts, a => a.ActualId == ElixirBurstId);
        var phoenixIndex = Array.FindIndex(attempts, a => a.ActualId == RisingPhoenixId);
        var phantomIndex = Array.FindIndex(attempts, a => a.ActualId == PhantomRushId);

        Assert.True(elixirIndex >= 0, "Expected Elixir Burst to execute while AoE is disabled.");
        Assert.True(phoenixIndex > elixirIndex, "Expected Rising Phoenix after Elixir Burst while AoE is disabled.");
        Assert.True(phantomIndex > phoenixIndex, "Expected Phantom Rush after Rising Phoenix while AoE is disabled.");
        Assert.Contains(attempts, a => a.ActualId == FiresReplyId);
        Assert.Contains(attempts, a => a.ActualId == WindsReplyId);

        Assert.DoesNotContain(attempts, a => a.ActualId is ArmOfTheDestroyerId or ShadowOfTheDestroyerId
            or FourPointFuryId or RockbreakerId or EnlightenmentId or HowlingFistId);

        var gcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd).ToArray();
        var maxGapMs = 0L;
        for (var i = 1; i < gcds.Length; i++)
            maxGapMs = Math.Max(maxGapMs, gcds[i].SubmittedAtMs - gcds[i - 1].SubmittedAtMs);
        Assert.True(maxGapMs < 3_000, $"Expected no GCD dead zone >= 3000ms, got {maxGapMs}ms.");
    }

    [Fact]
    public void DisablingFrameworkAoeStillFiresSelfBlitzAtFiveYalmsWithoutAreaComboFallback()
    {
        var world = World(100, enemies: 1, distance: 4f);
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(0, MonkBeastChakra.OpoOpo, MonkBeastChakra.OpoOpo, MonkBeastChakra.OpoOpo, MonkNadi.None, 0, 0, 0, 15_000)
        });

        var attempts = RunWithFrames(world, 3_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.Contains(attempts, a => a.ActualId == ElixirBurstId);
        Assert.DoesNotContain(attempts, a => a.ActualId is ArmOfTheDestroyerId or ShadowOfTheDestroyerId);
    }

    [Fact]
    public void DisablingFrameworkAoeAtFiveYalmsStillFiresCoreBurstOgcds()
    {
        var attempts = RunWithFrames(World(100, enemies: 1, distance: 4.5f), 9_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.Contains(attempts, a => a.ActualId == BrotherhoodId);
        Assert.Contains(attempts, a => a.ActualId == RiddleOfFireId);
        Assert.DoesNotContain(attempts, a => a.ActualId is ArmOfTheDestroyerId or ShadowOfTheDestroyerId
            or FourPointFuryId or RockbreakerId or EnlightenmentId);
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void IdleWithoutTargetOnlyMeditatesWhenBelowCap(byte chakra, bool shouldMeditate)
    {
        var world = World(enemies: 0);
        world.SetCurrentTarget(null);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null });
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(chakra, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });

        var attempts = Run(world, 4_000);
        if (shouldMeditate)
            Assert.Equal(ForbiddenMeditationId, Assert.Single(attempts).ActualId);
        else
            Assert.Empty(attempts);
    }

    [Fact]
    public void PrePullMeditationFormShiftAndCountdownPullExecuteInOrder()
    {
        var world = World(100);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 6_000 });

        var attempts = Run(world, 6_500);
        Assert.Contains(attempts, a => a.ActualId == ForbiddenMeditationId && a.SubmittedAtMs < 6_000);
        Assert.Contains(attempts, a => a.ActualId == FormShiftId && a.SubmittedAtMs < 6_000);
        Assert.Contains(attempts, a => a.ActualId == DragonKickId && a.SubmittedAtMs is >= 5_500 and < 6_000);
    }

    [Fact]
    public void PullWindowOpenWithoutCountdownPullUnblocksOpeningAttack()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var noCountdownPullCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-meditation"] = SettingValue.FromBool(false),
            ["auto-form-shift"] = SettingValue.FromBool(false)
        });
        var fullChakraGauge = new MonkGauge(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var dummy = new EntitySnapshot[]
        {
            new(7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, false, 100_000, 100_000, 0, 0, null, IsDummy: true)
        };
        var gcd = frozen.ResolverHandlers["Gcd:monk-gcd"];

        var idleFrame = BuildResolverFrame(frozen.ActionCatalog, fullChakraGauge, inCombat: false, targetInCombat: false, entities: dummy,
            statuses: [new StatusSnapshot(1, FormlessFistStatus, 1, 30_000, 1)]);
        frozen.Update?.Invoke(idleFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(idleFrame, noCountdownPullCtx).Outcome);

        var activeCountdownFrame = idleFrame with
        {
            Encounter = idleFrame.Encounter with { CountdownRemainingMs = 800 },
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 800 },
        };
        frozen.Update?.Invoke(activeCountdownFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(activeCountdownFrame, noCountdownPullCtx).Outcome);

        var pullWindowFrame = idleFrame with
        {
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = null }
        };
        frozen.Update?.Invoke(pullWindowFrame, lifecycleCtx);
        var decision = gcd(pullWindowFrame, noCountdownPullCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("dragon-kick", decision.Intent.ActionKey.Value);

        var zeroCountdownFrame = idleFrame with
        {
            Encounter = idleFrame.Encounter with { CountdownRemainingMs = 0 },
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 0 }
        };
        frozen.Update?.Invoke(zeroCountdownFrame, lifecycleCtx);
        var zeroDecision = gcd(zeroCountdownFrame, noCountdownPullCtx);
        Assert.Equal(ResolverOutcome.Execute, zeroDecision.Outcome);
        Assert.Equal("dragon-kick", zeroDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void TimelineFightEndUsesSixSidedStarOnFinalGcd()
    {
        var world = World(100);
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });
        world.PutOnRecast(PerfectBalanceId, 0);
        world.PutOnRecast(RiddleOfFireId, 0);
        world.PutOnRecast(BrotherhoodId, 0);
        world.PutOnRecast(RiddleOfWindId, 0);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 100_000 });

        var schedule = new TimelineSchedule(
            lengthMs: 101_500,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);

        var attempts = RunWithTimeline(world, schedule, 1_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 100_000 + elapsed }));

        Assert.Contains(attempts, a => a.ActualId == SixSidedStarId && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void TimelineHpThresholdRetireUsesSixSidedStarBeforeUntargetable()
    {
        // 绝欧式血量退场：p1 在 Boss 血量 < 2% 且不可选中时转入 p1-end，p1-end 入口即停手窗。
        var retire = TimelinePhaseTrigger.All(new[]
        {
            TimelinePhaseTrigger.HpBelow(2f, entityDataId: 15708),
            TimelinePhaseTrigger.TargetableChanged(false, entityDataId: 15708),
        });
        var p1 = new TimelinePhase(
            "p1", null, null,
            Array.Empty<TimelinePhaseScript>(),
            Array.Empty<TimelineEncounterEvent>(),
            new[] { new TimelinePhaseTransition("p1-end", retire, 3) },
            Array.Empty<TimelinePhaseSyncPoint>());
        var p1End = new TimelinePhase(
            "p1-end", null, null,
            new[] { new TimelinePhaseScript(0, 3_000, TimelineWindowFlags.Untargetable) },
            Array.Empty<TimelineEncounterEvent>(),
            Array.Empty<TimelinePhaseTransition>(),
            Array.Empty<TimelinePhaseSyncPoint>());
        var schedule = new TimelineSchedule(
            300_000, [], [], [], [], [], new TimelinePhaseGraph("p1", new[] { p1, p1End }));

        var timeline = new StaticTimeline(schedule) { PhaseState = new TimelinePhaseState("p1", 0, 0) };
        var frozen = LoadFrozenRotation(timeline);
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new MonkGauge(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None,
            MonkNadi.None, 0, 0, 0, 0);
        const uint maxHp = 1_000_000;

        var sixSidedBeforeThreshold = false;
        for (long elapsed = 0; elapsed <= 9_000; elapsed += 100)
        {
            var hpPercent = Math.Max(0.5f, 10f - elapsed / 1_000f); // 10% → 0.5%，1% / s
            // 宿主按血量斜率规则发布预测：到阈值还剩 (hp - 2) 秒，超过 8 秒不发布。
            var remainingMs = (long)((hpPercent - 2f) * 1_000f);
            timeline.DowntimeForecast = hpPercent <= 2f
                ? new TimelineDowntimeForecast
                {
                    IsValid = true,
                    DowntimeAtMs = elapsed + 1,
                    WindowFlags = TimelineWindowFlags.Untargetable,
                    Source = TimelineDowntimeForecastSource.HpThreshold,
                    TargetPhaseId = "p1-end",
                }
                : remainingMs <= 8_000
                    ? new TimelineDowntimeForecast
                    {
                        IsValid = true,
                        DowntimeAtMs = elapsed + remainingMs,
                        WindowFlags = TimelineWindowFlags.Untargetable,
                        Source = TimelineDowntimeForecastSource.HpThreshold,
                        TargetPhaseId = "p1-end",
                    }
                    : default;

            var boss = new EntitySnapshot(
                7, 15708, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, true,
                (uint)(maxHp * hpPercent / 100f), maxHp, 0, 0, null)
            {
                IsBoss = true,
            };
            var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
                nowMs: 1_000 + elapsed, entities: [boss], combatElapsedMs: elapsed);
            frozen.Update?.Invoke(frame, lifecycleCtx);
            var decision = frozen.ResolverHandlers["Gcd:monk-gcd"](frame, resolverCtx);
            if (decision.Outcome == ResolverOutcome.Execute
                && decision.Intent.ActionKey.Value == "six-sided-star"
                && hpPercent > 2f)
            {
                sixSidedBeforeThreshold = true;
                break;
            }
        }

        Assert.True(sixSidedBeforeThreshold);
    }

    [Theory]
    [InlineData(3f, false, false, "feint")]
    [InlineData(15f, false, false, "riddle-of-earth")]
    [InlineData(15f, true, false, "mantra")]
    [InlineData(3f, false, true, "riddle-of-earth")]
    public void PartyMitigationSelectsFeintRiddleOfEarthAndMantra(
        float distance,
        bool roeOnCd,
        bool feintCovered,
        string? expected)
    {
        InRotation(World(100), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is FeintId or RiddleOfEarthId or MantraId);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Monk, IsDead = false, ObjectId = 1, Level = 100,
                    PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Party = new[]
                {
                    new PartyMemberSnapshot(2, 20, JobId.WhiteMage, 100, 100_000, 100_000, 10_000, 10_000, false)
                    {
                        PositionYalms = new Vector3(3, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
                    }
                },
                Entities = new[] { Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 100_000).Snapshot },
                EnemyList = new(Availability.Available, new[] { new EnemyListEntry(Enemy, 0) }),
                Statuses = feintCovered ? new[] { new StatusSnapshot(Enemy, FeintStatus, 11, 5_000, 1) } : Array.Empty<StatusSnapshot>(),
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key,
                    Availability = Availability.Available,
                    CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = !(entry.CanonicalId == RiddleOfEarthId && roeOnCd)
                }).ToArray()
            };

            var action = rotation.ResolveMitigation(frame, new MitigationRequest(Enemy, 1000, 2_500), 1);
            Assert.Equal(expected, action?.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void StandardizedCommandsAndOverlayPanesWork()
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        var assemblyPath = Path.Combine(packageDir, "MonkAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var rotation = package.CreateRotation(info.RotationId);
        var pack = JobCatalog.For(JobId.Monk)!;
        var manifest = AcrCapabilityExporter.FromRotation(info, rotation, pack);
        var frozen = rotation.Freeze();

        string[] expectedCommands = ["mit.party.feint", "mit.party.mantra", "mit.self.riddle_of_earth", "util.true_north", "util.anti_kb"];
        foreach (var cmd in expectedCommands)
        {
            Assert.Contains(cmd, manifest.CommandNames);
            Assert.True(frozen.CommandHandlers.ContainsKey(cmd), $"Missing command handler '{cmd}'.");
        }

        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.Monk, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: 7)
        {
            HitboxRadiusYalms = 0.5f
        };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(7, 7, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null));
        harness.ConfigureActions(frozen.ActionCatalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame frame = default;
        Assert.True(harness.Publish(f => frame = f));
        var ctx = new NamedCommandContext(0, default);

        Assert.Equal("feint", frozen.CommandHandlers["mit.party.feint"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("mantra", frozen.CommandHandlers["mit.party.mantra"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("riddle-of-earth", frozen.CommandHandlers["mit.self.riddle_of_earth"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("true-north", frozen.CommandHandlers["util.true_north"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("arms-length", frozen.CommandHandlers["util.anti_kb"](frame, ctx).Intent.ActionKey.Value);

        Assert.NotNull(frozen.Ui);
        var controlsPane = Assert.Single(frozen.Ui!.Panes, p => p.Kind == OverlayPaneKind.Controls);
        var hotkeysPane = Assert.Single(frozen.Ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);
        Assert.Empty(controlsPane.ItemKeys);
        Assert.Equal(5, hotkeysPane.ItemKeys.Count);
    }

    [Fact]
    public void MonkJobDefinitionExposesGaugeFieldsAndMatchingFactsHash()
    {
        var pack = JobCatalog.For(JobId.Monk)!;
        Assert.Equal("monk", pack.Id);
        Assert.Equal(JobId.Monk, pack.Job);
        Assert.Equal(JobGaugeKind.Monk, pack.GaugeKind);

        Assert.Equal(AEAssist4.Jobs.Monk.MonkJobFacts.ComputeFactsHash(), pack.FactsHash);

        string[] expectedFields =
        [
            "chakra", "beastChakra1", "beastChakra2", "beastChakra3", "nadi",
            "opoOpoFury", "raptorFury", "coeurlFury", "blitzRemainingMs"
        ];
        Assert.Equal(expectedFields, pack.World.CustomGaugeFields.Select(f => f.Name));
        Assert.Equal(expectedFields, pack.Client.TimelineGaugeFields);

        var model = pack.World.CreateGaugeModel();
        model.SetPayload(new JobGaugePayload(JobGaugeKind.Monk, 1, null)
        {
            Monk = new MonkGauge(3, MonkBeastChakra.OpoOpo, MonkBeastChakra.Raptor, MonkBeastChakra.None, MonkNadi.Lunar, 1, 0, 2, 12_000)
        });
        Assert.True(model.TryReadCustomField(0, out var chakra) && chakra == 3);
        Assert.True(model.TryReadCustomField(4, out var nadi) && nadi == 1);
        Assert.True(model.TryReadCustomField(7, out var coeurlFury) && coeurlFury == 2);
        Assert.True(model.TryWriteCustomField(0, 10));
        Assert.False(model.TryWriteCustomField(0, 11));
        var clone = model.Clone();
        Assert.True(clone.TryReadCustomField(0, out var clonedChakra) && clonedChakra == 10);
    }

    [Fact]
    public void MeditationChainsSixSidedStarStatusAndPotionAreModeled()
    {
        var pack = JobCatalog.For(JobId.Monk)!;
        var lv53 = pack.World.ActionsForLevel(53);
        var lv54 = pack.World.ActionsForLevel(54);
        var lv73 = pack.World.ActionsForLevel(73);
        var lv100 = pack.World.ActionsForLevel(100);

        Assert.Contains(lv53, a => a.ActionId == SteeledMeditationId);
        Assert.Contains(lv53, a => a.ActionId == InspiritedMeditationId);
        Assert.Contains(lv54, a => a.ActionId == ForbiddenMeditationId && a.CanonicalId == SteeledMeditationId);
        Assert.Contains(lv73, a => a.ActionId == InspiritedMeditationId);
        Assert.Contains(lv100, a => a.ActionId == ForbiddenMeditationId && a.CanonicalId == SteeledMeditationId);
        Assert.Contains(lv100, a => a.ActionId == EnlightenedMeditationId && a.CanonicalId == InspiritedMeditationId);

        Assert.True(AEAssist4.Jobs.Monk.MonkActions.Accepts(AEAssist4.Jobs.Monk.MonkActions.SteeledMeditation, ForbiddenMeditationId));
        Assert.False(AEAssist4.Jobs.Monk.MonkActions.Accepts(AEAssist4.Jobs.Monk.MonkActions.SteeledMeditation, EnlightenedMeditationId));
        Assert.True(AEAssist4.Jobs.Monk.MonkActions.Accepts(AEAssist4.Jobs.Monk.MonkActions.InspiritedMeditation, EnlightenedMeditationId));

        var world = World(100);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(Enemy);

        Assert.True(world.TryUseAction(SixSidedStarId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Monk.MonkJobFacts.SixSidedStarStatus, (uint)world.Player.ObjectId, out var sssRemaining));
        Assert.InRange(sssRemaining, 4_000, 5_000);

        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.Strength.ActionId, potion.ActionId);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        world.Advance(5_000);
        Assert.True(world.TryUseAction(potion.ActionId, MemActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(1_500);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medRemaining));
        Assert.InRange(medRemaining, 28_000, 30_000);
    }

    internal static void InstallMonkPackage(string acrRootDirectory)
    {
        var sourceRoot = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        if (!File.Exists(Path.Combine(sourceRoot, "MonkAI.dll")))
            throw new FileNotFoundException("Built MonkAI package assembly not found.", Path.Combine(sourceRoot, "MonkAI.dll"));

        var destination = Path.Combine(acrRootDirectory, PackageFolder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }
    }

    private static SimulatedCombatWorld World(byte level = 100, int enemies = 1, float distance = 2.5f)
    {
        var pack = JobCatalog.For(JobId.Monk)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Monk, Level = 100, Role = JobRole.MeleeDps });
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 0, IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        var hostiles = Enumerable.Range(0, enemies).Select(index =>
            Entity(Enemy + (ulong)index, CombatEntityCategory.Hostile, new Vector3(distance, 0, index - (enemies > 1 ? 1 : 0)), 100_000));
        world.SetEntities([Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100), .. hostiles]);
        return world;
    }

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, false, true, hp, Math.Max(100, hp),
            10_000, 10_000, null, IsDummy: id == Enemy), $"Actor {id}");

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, params (string Key, bool Enabled)[] toggles) =>
        RunWithFrames(world, duration, null, toggles);

    private static ActionAttempt[] RunWithFrames(SimulatedCombatWorld world, int duration,
        Action<SimulatedCombatWorld, int>? beforeFrame, params (string Key, bool Enabled)[] toggles) =>
        RunWithTimeline(world, null, duration, beforeFrame, toggles);

    private static ActionAttempt[] RunWithTimeline(SimulatedCombatWorld world, TimelineSchedule? timeline, int duration,
        Action<SimulatedCombatWorld, int>? beforeFrame, params (string Key, bool Enabled)[] toggles) =>
        InRotation(world, (host, loaded) =>
        {
            var ui = loaded.Ui;
            foreach (var (key, enabled) in toggles)
            {
                if (key == "potion")
                    App.Resolve<Configuration>().CombatRoutine.AutoPotion = enabled;
                else if (key is "auto-meditation" or "auto-form-shift")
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
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        }, timeline: timeline);

    private static ActionAttempt[] RunWithOpenerBlitz(SimulatedCombatWorld world, int duration, string openerBlitz) =>
        InRotation(world, (host, loaded) =>
        {
            Assert.True(loaded.Ui.SetSetting("opener-blitz", SettingValue.FromOptionKey(openerBlitz)));
            loaded.Ui.PublishFrame();
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        });

    private static T InRotation<T>(SimulatedCombatWorld world, Func<MockDalamudHost, LoadedRotation, T> run,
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
            InstallMonkPackage(manager.AcrRootDirectory);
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

    [Fact]
    public void NativeUnreachableOverridesGeometryAtMeleeRangeAndFallsBack()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new MonkGauge(3, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var meleeEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);

        var replyFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            statuses: [new(1, 3843, 1, 20_000, 1)],
            entities: [meleeEntity]);
        var replyWrapped = new ReachabilityFrame(replyFrame, (key, _) => key.Value == "fires-reply" ? true : false);
        frozen.Update?.Invoke(replyWrapped, lifecycleCtx);
        var replyDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](replyWrapped, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, replyDecision.Outcome);
        Assert.Equal("fires-reply", replyDecision.Intent.ActionKey.Value);

        var downtimeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            entities: [meleeEntity]);
        var downtimeWrapped = new ReachabilityFrame(downtimeFrame, (key, _) =>
            key.Value is "steeled-meditation" or "form-shift" ? null : false);
        frozen.Update?.Invoke(downtimeWrapped, lifecycleCtx);
        var downtimeDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](downtimeWrapped, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, downtimeDecision.Outcome);
        Assert.Equal("steeled-meditation", downtimeDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void PrecombatTeammatePullEngagesImmediatelyWithFullChakra()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var fullChakra = new MonkGauge(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        var singleFrame = BuildResolverFrame(frozen.ActionCatalog, fullChakra, inCombat: false,
            statuses: [new(1, FormlessFistStatus, 1, 20_000, 1)],
            targetInCombat: true);
        frozen.Update?.Invoke(singleFrame, lifecycleCtx);
        var singleDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](singleFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, singleDecision.Outcome);
        Assert.Equal("dragon-kick", singleDecision.Intent.ActionKey.Value);

        var packFrame = BuildResolverFrame(frozen.ActionCatalog, fullChakra, inCombat: false,
            entities: BuildHostilePack(3, inCombat: true));
        frozen.Update?.Invoke(packFrame, lifecycleCtx);
        var packDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](packFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, packDecision.Outcome);
        Assert.Equal("arm-of-the-destroyer", packDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void OutOfCombatPullStopsWhenDutyCompleteAndUsesFormShiftInDungeonAtFullChakra()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var emptyChakra = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var fullChakra = new MonkGauge(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        var completeFrame = BuildResolverFrame(frozen.ActionCatalog, emptyChakra, inCombat: false,
            dutyState: DutyState.Complete, isDungeon: true, entities: []);
        frozen.Update?.Invoke(completeFrame, lifecycleCtx);
        var completeDecision = frozen.ResolverHandlers["Pull:monk-pull"](completeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, completeDecision.Outcome);

        var dungeonRunFrame = BuildResolverFrame(frozen.ActionCatalog, fullChakra, inCombat: false,
            dutyState: DutyState.InProgress, isDungeon: true, entities: []);
        frozen.Update?.Invoke(dungeonRunFrame, lifecycleCtx);
        var formShiftDecision = frozen.ResolverHandlers["Pull:monk-pull"](dungeonRunFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, formShiftDecision.Outcome);
        Assert.Equal("form-shift", formShiftDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonTrashDyingPackHoldsBurstCooldownsAndReservesSecondPerfectBalanceCharge()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);
        var healthyPack = BuildHostilePack(3, inCombat: true, hp: 100_000, maxHp: 100_000);

        static ActionStateSnapshot PbCharges(ActionStateSnapshot state, byte charges, long nextChargeMs = 0, bool burstOnCd = false)
        {
            if (state.ActionKey.Value == "perfect-balance")
                return state with { CurrentCharges = charges, MaximumCharges = 2, NextChargeRemainingMs = nextChargeMs };
            if (burstOnCd && state.ActionKey.Value is "brotherhood" or "riddle-of-fire" or "riddle-of-wind")
                return state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 45_000 };
            return state;
        }

        var dyingAllReadyFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack,
            actionOverride: s => PbCharges(s, 2));
        frozen.Update?.Invoke(dyingAllReadyFrame, lifecycleCtx);
        var dyingAllDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](dyingAllReadyFrame, resolverCtx);
        if (dyingAllDecision.Outcome == ResolverOutcome.Execute)
        {
            Assert.DoesNotContain(dyingAllDecision.Intent.ActionKey.Value,
                new[] { "brotherhood", "riddle-of-fire", "riddle-of-wind", "perfect-balance" });
        }

        var dyingPbFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack,
            statuses: [new(1, RiddleOfFireStatus, 1, 15_000, 1)],
            actionOverride: s => PbCharges(s, 2, burstOnCd: true));
        frozen.Update?.Invoke(dyingPbFrame, lifecycleCtx);
        var dyingPbDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](dyingPbFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, dyingPbDecision.Outcome);

        var healthyOneChargeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: healthyPack,
            statuses: [new(1, RiddleOfFireStatus, 1, 15_000, 1)],
            actionOverride: s => PbCharges(s, 1, nextChargeMs: 30_000, burstOnCd: true));
        frozen.Update?.Invoke(healthyOneChargeFrame, lifecycleCtx);
        var healthyOneDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](healthyOneChargeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, healthyOneDecision.Outcome);

        var healthyTwoChargeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: healthyPack,
            statuses: [new(1, RiddleOfFireStatus, 1, 15_000, 1)],
            actionOverride: s => PbCharges(s, 2, burstOnCd: true));
        frozen.Update?.Invoke(healthyTwoChargeFrame, lifecycleCtx);
        var healthyTwoDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](healthyTwoChargeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, healthyTwoDecision.Outcome);
        Assert.Equal("perfect-balance", healthyTwoDecision.Intent.ActionKey.Value);

        var bossEntity = new EntitySnapshot[]
        {
            new(7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 200_000, 1_000_000, 0, 0, null)
            { IsBoss = true }
        };
        var bossFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: true, entities: bossEntity,
            statuses: [new(1, RiddleOfFireStatus, 1, 15_000, 1)],
            actionOverride: s => PbCharges(s, 1, nextChargeMs: 30_000, burstOnCd: true));
        frozen.Update?.Invoke(bossFrame, lifecycleCtx);
        var bossDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](bossFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, bossDecision.Outcome);
        Assert.Equal("perfect-balance", bossDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void EmptyResolverContextFallsBackWithoutThrowing()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var emptyCtx = new ResolverContext(1, default);
        var gauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        var pullFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false, entities: []);
        frozen.Update?.Invoke(pullFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Pull:monk-pull"](pullFrame, emptyCtx).Outcome);

        var combatFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: true, canSubmitOgcd: true);
        frozen.Update?.Invoke(combatFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Gcd:monk-gcd"](combatFrame, emptyCtx).Outcome);
        Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Ogcd:monk-ogcd"](combatFrame, emptyCtx).Outcome);
    }

    [Fact]
    public void ProtectPerfectBalanceAndBlitzRemainingGuardAvoidReplyOverwrites()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var baseGauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        // 震脚生效期间即使乾坤/绝空临期，也不得打断三枚兽形查克拉构建
        var duringPbFrame = BuildResolverFrame(frozen.ActionCatalog, baseGauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000,
            statuses: new StatusSnapshot[]
            {
                new(1, PerfectBalanceStatus, 1, 15_000, 2),
                new(1, FiresRuminationStatus, 1, 2_000, 1),
                new(1, WindsRuminationStatus, 1, 2_000, 1)
            });
        frozen.Update?.Invoke(duringPbFrame, lifecycleCtx);
        var duringPbDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](duringPbFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, duringPbDecision.Outcome);
        Assert.Equal("dragon-kick", duringPbDecision.Intent.ActionKey.Value);

        // 刚释放震脚 1s 窗口内（状态尚未回包前）阻止抢发乾坤/绝空，同时阻断 Phase 5 常规战技避免提前吞掉震脚
        var postPbGraceFrame = BuildResolverFrame(frozen.ActionCatalog, baseGauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000,
            statuses: new StatusSnapshot[] { new(1, FiresRuminationStatus, 1, 18_000, 1) },
            actionOverride: s => s.ActionKey.Value == "perfect-balance"
                ? s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 39_500 }
                : s);
        frozen.Update?.Invoke(postPbGraceFrame, lifecycleCtx);
        var postPbGraceDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](postPbGraceFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, postPbGraceDecision.Outcome);

        // 必杀技剩余时间未耗尽前不得重复开启震脚或抢发回应战技/常规连击
        var pendingBlitzGauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 15_000);
        var pendingBlitzOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, pendingBlitzGauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, RiddleOfFireStatus, 1, 15_000, 1) },
            actionOverride: s => s.ActionKey.Value is "brotherhood" or "riddle-of-fire" or "riddle-of-wind"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 45_000 }
                : s);
        frozen.Update?.Invoke(pendingBlitzOgcdFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:monk-ogcd"](pendingBlitzOgcdFrame, resolverCtx).Outcome);

        var pendingBlitzGcdFrame = BuildResolverFrame(frozen.ActionCatalog, pendingBlitzGauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000,
            statuses: new StatusSnapshot[] { new(1, FiresRuminationStatus, 1, 18_000, 1) });
        frozen.Update?.Invoke(pendingBlitzGcdFrame, lifecycleCtx);
        var pendingBlitzGcdDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](pendingBlitzGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, pendingBlitzGcdDecision.Outcome);
    }

    [Fact]
    public void ProtectPerfectBalanceHoldsRaptorFormAndTrueNorthChakraDebouncesWork()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:monk-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:monk-ogcd"];
        var baseGauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        // 1. P0 修复：猛豹/盗龙身形中刚释放震脚且状态尚未回包时，Phase 5 不得打出 twin-snakes 吃掉震脚。
        var raptorDuringPbGrace = BuildResolverFrame(frozen.ActionCatalog, baseGauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000,
            statuses: new StatusSnapshot[] { new(1, RaptorFormStatus, 1, 20_000, 1) }) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("perfect-balance"), PerfectBalanceId,
                    1, null, null, 9_800, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(raptorDuringPbGrace, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(raptorDuringPbGrace, resolverCtx).Outcome);

        // 2. 跨组斗气（steel-peak / howling-fist）1500ms 防抖与 2 层真北 1500ms 防抖。
        var chakraDebounceFrame = BuildResolverFrame(frozen.ActionCatalog,
            new MonkGauge(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0),
            inCombat: true, nowMs: 10_500, combatElapsedMs: 10_500, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, RiddleOfFireStatus, 1, 15_000, 1) },
            actionOverride: s => s.ActionKey.Value switch
            {
                "brotherhood" or "riddle-of-fire" or "riddle-of-wind" or "perfect-balance" or "steel-peak"
                    => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_000 },
                _ => s
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, new("steel-peak"), ForbiddenChakraId,
                    1, 7, null, 10_000, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(chakraDebounceFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(chakraDebounceFrame, resolverCtx).Outcome);

        var trueNorthCtx = new ResolverContext(1, default);
        var trueNorthDebounceFrame = BuildResolverFrame(frozen.ActionCatalog, baseGauge,
            inCombat: true, nowMs: 11_000, combatElapsedMs: 11_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, CoeurlFormStatus, 1, 20_000, 1) },
            actionOverride: s => s.ActionKey.Value switch
            {
                "brotherhood" or "riddle-of-fire" or "riddle-of-wind" or "perfect-balance"
                    => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                "true-north" => s with { CurrentCharges = 1, MaximumCharges = 2, IsUsable = true, IsOffCooldown = true },
                _ => s
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(3, new AttemptId(1, 3), null, new("true-north"), TrueNorthId,
                    1, null, null, 10_200, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(trueNorthDebounceFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(trueNorthDebounceFrame, trueNorthCtx).Outcome);
    }

    [Fact]
    public void AutoTrueNorthChecksPlayerSectorAndLateWeaveWindow()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:monk-ogcd"];
        var trueNorthCtx = new ResolverContext(1, default);
        // CoeurlFury == 0 时猛豹身形下一发为破碎拳（背面身位）。
        var rearGauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        CombatFrame BuildSectorFrame(float enemyFacingRadians, long gcdRemainingMs)
        {
            var frame = BuildResolverFrame(frozen.ActionCatalog, rearGauge, inCombat: true,
                nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
                statuses: [new StatusSnapshot(1, CoeurlFormStatus, 1, 20_000, 1)],
                entities:
                [
                    new EntitySnapshot(
                        7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, enemyFacingRadians,
                        false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null)
                ],
                actionOverride: s => s.ActionKey.Value switch
                {
                    "brotherhood" or "riddle-of-fire" or "riddle-of-wind" or "perfect-balance"
                        => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                    "true-north" => s with { CurrentCharges = 1, MaximumCharges = 2, IsUsable = true, IsOffCooldown = true },
                    _ => s
                });
            return frame with { ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = gcdRemainingMs } };
        }

        // 玩家位于 (0,0,0)，目标位于 (+2,0,0)：pi/2 -> 背面；-pi/2 -> 正面。
        var rearCorrect = BuildSectorFrame(MathF.PI * 0.5f, 700);
        frozen.Update?.Invoke(rearCorrect, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(rearCorrect, trueNorthCtx).Outcome);

        var frontEarly = BuildSectorFrame(-MathF.PI * 0.5f, 1_500);
        frozen.Update?.Invoke(frontEarly, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(frontEarly, trueNorthCtx).Outcome);

        var frontLate = BuildSectorFrame(-MathF.PI * 0.5f, 700);
        frozen.Update?.Invoke(frontLate, lifecycleCtx);
        var tn = ogcd(frontLate, trueNorthCtx);
        Assert.Equal(ResolverOutcome.Execute, tn.Outcome);
        Assert.Equal("true-north", tn.Intent.ActionKey.Value);

        var hostDisabled = frontLate with { AutoTrueNorthEnabled = false };
        frozen.Update?.Invoke(hostDisabled, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(hostDisabled, trueNorthCtx).Outcome);
    }

    [Fact]
    public void FullChakraYieldsWhenRiddleOfFireOrBrotherhoodIsWithinOneSecond()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var fullChakra = new MonkGauge(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        static ActionStateSnapshot BurstCooldown(ActionStateSnapshot state, long rofCdMs) =>
            state.ActionKey.Value switch
            {
                "riddle-of-fire" => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = rofCdMs },
                "brotherhood" or "riddle-of-wind" or "perfect-balance" =>
                    state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 45_000 },
                _ => state
            };

        var imminentRofFrame = BuildResolverFrame(frozen.ActionCatalog, fullChakra, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => BurstCooldown(s, 800));
        frozen.Update?.Invoke(imminentRofFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:monk-ogcd"](imminentRofFrame, resolverCtx).Outcome);

        var laterRofFrame = BuildResolverFrame(frozen.ActionCatalog, fullChakra, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => BurstCooldown(s, 1_500));
        frozen.Update?.Invoke(laterRofFrame, lifecycleCtx);
        var dumpDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](laterRofFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, dumpDecision.Outcome);
        Assert.Equal("steel-peak", dumpDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonBossNearlyDeadAndMovingThunderclapHoldRespectSettings()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var emptyCtx = new ResolverContext(1, default);
        var emptyGauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        // 无时间轴四人本 Boss 极残血（<= 5%）保留长冷却爆发与震脚
        var dyingBoss = new EntitySnapshot[]
        {
            new(7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 40_000, 1_000_000, 0, 0, null)
            { IsBoss = true }
        };
        var dyingBossFrame = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: true, entities: dyingBoss);
        frozen.Update?.Invoke(dyingBossFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:monk-ogcd"](dyingBossFrame, emptyCtx).Outcome);

        // 移动中倒计时开怪默认暂缓轻身步法突进，关闭开关后放行
        var distantBoss = new EntitySnapshot[]
        {
            new(7, 7, CombatEntityCategory.Hostile, new Vector3(10f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, false, 1_000_000, 1_000_000, 0, 0, null)
            { IsBoss = true }
        };
        var basePullFrame = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: false,
            entities: distantBoss);
        var movingPullFrame = basePullFrame with
        {
            Player = basePullFrame.Player with { IsMoving = true },
            ExecutionWindow = basePullFrame.ExecutionWindow with { PrePullOpenMs = 300 }
        };
        var pullHoldCtx = new ResolverContext(1, default);
        frozen.Update?.Invoke(movingPullFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Pull:monk-pull"](movingPullFrame, pullHoldCtx).Outcome);

        var pullAllowCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["hold-thunderclap-moving"] = SettingValue.FromBool(false)
        });
        var dashDecision = frozen.ResolverHandlers["Pull:monk-pull"](movingPullFrame, pullAllowCtx);
        Assert.Equal(ResolverOutcome.Execute, dashDecision.Outcome);
        Assert.Equal("thunderclap", dashDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DsrPhaseGraphCheckpointDoesNotSpamMeditationDuringUptime()
    {
        const uint thordanDataId = 12604;
        var graph = new TimelinePhaseGraph("p1-door", [
            new("p1-door", null, null, [], [], [], []),
            new("p1", null, null, [new(33_762, 31_184, TimelineWindowFlags.Untargetable)], [], [], []),
        ]);
        var schedule = new TimelineSchedule(
            lengthMs: 1_267_520,
            segments: [],
            dotBlacklist: [],
            targets: [new TimelineTarget("king_thordan", thordanDataId, TimelineTargetRole.Focus, 146_520, 324_844, [new(146_520, 180_282)])],
            burstWindows: [],
            events: [],
            phaseGraph: graph);

        // 1. 绝龙诗 P2 存档点（p1 活跃于 CombatElapsedMs=5s，静态 targetable 在 146.5s 之后）：
        // GCD 队列窗内（gcdRemainMs=450ms）且斗气 < 5 时仍须打出常规战技，绝不得误放阴阳斗气或演武。
        var timeline = new StaticTimeline(schedule) { PhaseState = new("p1", 5_000, 1) };
        var frozen = LoadFrozenRotation(timeline);
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var thordan = new EntitySnapshot(
            7, thordanDataId, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 7_439_000, 7_439_000, 0, 0, null)
        { IsBoss = true };
        var gauge = new MonkGauge(2, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        var uptimeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 5_000, combatElapsedMs: 5_000, entities: [thordan]);
        uptimeFrame = uptimeFrame with
        {
            Player = uptimeFrame.Player with { Level = 90 },
            Encounter = uptimeFrame.Encounter with { IsLevelSynced = true, SyncedLevel = 90 },
            ExecutionWindow = uptimeFrame.ExecutionWindow with { GcdRemainingMs = 450 }
        };
        frozen.Update?.Invoke(uptimeFrame, lifecycleCtx);
        var uptimeDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](uptimeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, uptimeDecision.Outcome);
        Assert.Equal("dragon-kick", uptimeDecision.Intent.ActionKey.Value);

        // 2. 真实进入 p1 阶段内不可选中窗口（PhaseElapsedMs=35s，托尔丹已不可选中）时，仍正常释放斗气。
        timeline.PhaseState = new("p1", 35_000, 1);
        var downtimeFrame = uptimeFrame with
        {
            Header = uptimeFrame.Header with { SampledAtMs = 35_000 },
            Encounter = uptimeFrame.Encounter with { CombatElapsedMs = 35_000 },
            ExecutionWindow = uptimeFrame.ExecutionWindow with { GcdRemainingMs = 0 },
            Entities = new[] { thordan with { IsTargetable = false } },
            EntityIndex = default
        };
        frozen.Update?.Invoke(downtimeFrame, lifecycleCtx);
        var downtimeDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](downtimeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, downtimeDecision.Outcome);
        Assert.Equal("steeled-meditation", downtimeDecision.Intent.ActionKey.Value);

        // 3. Lv90 15 秒完整模拟：跳过门神后首 15 秒全程输出战技，零阴阳斗气、零演武。
        var world = World(level: 90);
        var liveThordan = new SimEntity(new(
            Enemy, thordanDataId, CombatEntityCategory.Hostile, new Vector3(2.5f, 0f, 0f), 0.5f, 0f,
            null, false, null, null, true, true, false, true, 1_000_000, 1_000_000, 10_000, 10_000, null)
        { IsBoss = true }, "King Thordan");
        world.SetEntities([Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100), liveThordan]);
        var attempts = RunWithTimeline(world, schedule, 15_000, null);
        Assert.Contains(attempts, a => a.ActualId is DragonKickId or BootshineId or TwinSnakesId or TrueStrikeId or DemolishId or SnapPunchId);
        Assert.DoesNotContain(attempts, a => a.ActualId is SteeledMeditationId or ForbiddenMeditationId or FormShiftId);
    }

    [Fact]
    public void DsrTransitionUntargetableWindowWithLiveTargetDoesNotSpamMeditation()
    {
        const uint spearDataId = 11810;
        const uint nidhoggDataId = 12612;
        const uint hraesvelgrDataId = 12613;
        var graph = new TimelinePhaseGraph("p4-end", [
            new("p4-end", null, null, [new(0, 26_772, TimelineWindowFlags.Untargetable)], [], [], []),
            new("p5-end", null, null, [new(0, 10_289, TimelineWindowFlags.Untargetable)], [], [], []),
            new("locked", null, null, [new(0, 10_000, TimelineWindowFlags.ActionLocked)], [], [], []),
            new("p4", null, null, [], [], [], []),
        ]);
        var schedule = new TimelineSchedule(1_267_520, [], [], [], [], [], graph);
        var timeline = new StaticTimeline(schedule) { PhaseState = new("p4-end", 4_300, 1) };
        var frozen = LoadFrozenRotation(timeline);
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var spear = new EntitySnapshot(
            10, spearDataId, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 500_000, 500_000, 0, 0, null)
        { IsBoss = true };
        var lowChakraGauge = new MonkGauge(2, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        // 1. p4-end 覆盖整个战女神之枪阶段且标记为 untargetable 时，只要枪存活可选中且非无敌，仍正常打战技且不误阻断带动画锁的 oGCD。
        var spearGcdFrame = BuildResolverFrame(frozen.ActionCatalog, lowChakraGauge, inCombat: true,
            nowMs: 4_300, combatElapsedMs: 4_300, entities: [spear]);
        spearGcdFrame = spearGcdFrame with
        {
            Player = spearGcdFrame.Player with { Level = 90 },
            Encounter = spearGcdFrame.Encounter with { IsLevelSynced = true, SyncedLevel = 90 },
            ExecutionWindow = spearGcdFrame.ExecutionWindow with { GcdRemainingMs = 450 }
        };
        frozen.Update?.Invoke(spearGcdFrame, lifecycleCtx);
        var spearGcd = frozen.ResolverHandlers["Gcd:monk-gcd"](spearGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, spearGcd.Outcome);
        Assert.Equal("dragon-kick", spearGcd.Intent.ActionKey.Value);

        var fullChakraGauge = new MonkGauge(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var spearOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, fullChakraGauge, inCombat: true,
            nowMs: 4_350, combatElapsedMs: 4_350, canSubmitGcd: false, canSubmitOgcd: true, entities: [spear],
            actionOverride: s => s.ActionKey.Value is "perfect-balance" or "riddle-of-fire" or "brotherhood" or "riddle-of-wind"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
                : s);
        spearOgcdFrame = spearOgcdFrame with
        {
            Player = spearOgcdFrame.Player with { Level = 90 },
            Encounter = spearOgcdFrame.Encounter with { IsLevelSynced = true, SyncedLevel = 90 },
            ExecutionWindow = spearOgcdFrame.ExecutionWindow with { AnimationLockRemainingMs = 200 }
        };
        frozen.Update?.Invoke(spearOgcdFrame, lifecycleCtx);
        var spearOgcd = frozen.ResolverHandlers["Ogcd:monk-ogcd"](spearOgcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, spearOgcd.Outcome);
        Assert.Equal("steel-peak", spearOgcd.Intent.ActionKey.Value);

        // 2. p5-end 停手窗尚未结束但双龙已可选中时，同样继续打战技而不循环释放阴阳斗气。
        timeline.PhaseState = new("p5-end", 6_000, 2);
        var nidhogg = new EntitySnapshot(
            11, nidhoggDataId, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 4_400_000, 4_400_000, 0, 0, null)
        { IsBoss = true };
        var hraesvelgr = new EntitySnapshot(
            12, hraesvelgrDataId, CombatEntityCategory.Hostile, new Vector3(9f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 4_400_000, 4_400_000, 0, 0, null)
        { IsBoss = true };
        var dragonsFrame = BuildResolverFrame(frozen.ActionCatalog, lowChakraGauge, inCombat: true,
            nowMs: 6_000, combatElapsedMs: 6_000, entities: [nidhogg, hraesvelgr]);
        dragonsFrame = dragonsFrame with
        {
            Player = dragonsFrame.Player with { Level = 90 },
            Encounter = dragonsFrame.Encounter with { IsLevelSynced = true, SyncedLevel = 90 },
            ExecutionWindow = dragonsFrame.ExecutionWindow with { GcdRemainingMs = 450 }
        };
        frozen.Update?.Invoke(dragonsFrame, lifecycleCtx);
        var dragonsGcd = frozen.ResolverHandlers["Gcd:monk-gcd"](dragonsFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, dragonsGcd.Outcome);
        Assert.Equal("dragon-kick", dragonsGcd.Intent.ActionKey.Value);

        // 3. 对照：全局行动锁（action-locked）即使目标存活可选中仍须进入停手准备。
        timeline.PhaseState = new("locked", 2_000, 3);
        var lockedFrame = BuildResolverFrame(frozen.ActionCatalog, lowChakraGauge, inCombat: true,
            nowMs: 2_000, combatElapsedMs: 2_000, entities: [spear]);
        lockedFrame = lockedFrame with
        {
            Player = lockedFrame.Player with { Level = 90 },
            Encounter = lockedFrame.Encounter with { IsLevelSynced = true, SyncedLevel = 90 },
            ExecutionWindow = lockedFrame.ExecutionWindow with { GcdRemainingMs = 0 }
        };
        frozen.Update?.Invoke(lockedFrame, lifecycleCtx);
        var lockedGcd = frozen.ResolverHandlers["Gcd:monk-gcd"](lockedFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, lockedGcd.Outcome);
        Assert.Equal("steeled-meditation", lockedGcd.Intent.ActionKey.Value);

        // 4. 对照：untargetable 窗内目标无敌时，仍须进入停手准备。
        timeline.PhaseState = new("p4-end", 5_000, 4);
        var invulnFrame = BuildResolverFrame(frozen.ActionCatalog, lowChakraGauge, inCombat: true,
            nowMs: 5_000, combatElapsedMs: 5_000, entities: [spear with { IsInvincible = true }]);
        invulnFrame = invulnFrame with
        {
            Player = invulnFrame.Player with { Level = 90 },
            Encounter = invulnFrame.Encounter with { IsLevelSynced = true, SyncedLevel = 90 },
            ExecutionWindow = invulnFrame.ExecutionWindow with { GcdRemainingMs = 0 }
        };
        frozen.Update?.Invoke(invulnFrame, lifecycleCtx);
        var invulnGcd = frozen.ResolverHandlers["Gcd:monk-gcd"](invulnFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, invulnGcd.Outcome);
        Assert.Equal("steeled-meditation", invulnGcd.Intent.ActionKey.Value);

        // 5. 对照：不在当前 untargetable 窗内但 WorldHints 预告即将停手（<= queueLeadMs）时，仍允许预入队阴阳斗气。
        timeline.PhaseState = new("p4", 35_000, 5);
        var preQueueFrame = BuildResolverFrame(frozen.ActionCatalog, lowChakraGauge, inCombat: true,
            nowMs: 35_000, combatElapsedMs: 35_000, entities: [spear]) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 100 }
        };
        preQueueFrame = preQueueFrame with
        {
            Player = preQueueFrame.Player with { Level = 90 },
            Encounter = preQueueFrame.Encounter with { IsLevelSynced = true, SyncedLevel = 90 },
            ExecutionWindow = preQueueFrame.ExecutionWindow with { GcdRemainingMs = 450 }
        };
        frozen.Update?.Invoke(preQueueFrame, lifecycleCtx);
        var preQueueGcd = frozen.ResolverHandlers["Gcd:monk-gcd"](preQueueFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, preQueueGcd.Outcome);
        Assert.Equal("steeled-meditation", preQueueGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void StaticScheduleClockDriftDoesNotNullLiveTargetOrSpamMeditation()
    {
        const uint bossDataId = 12604;
        var gauge = new MonkGauge(2, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var boss = new EntitySnapshot(
            7, bossDataId, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 500_000, 1_000_000, 0, 0, null)
        { IsBoss = true };

        // 非相位图静态轴时钟漂移（Boss 尚未到静态 spawnMs 或已超静态 despawnMs，但实时仍存活可选中且非停手）：不得清空目标误放斗气。
        foreach (var targetSpec in new[]
        {
            new TimelineTarget("early-spawn", bossDataId, TimelineTargetRole.Focus, 146_520, 300_000, [new(146_520, 300_000)]),
            new TimelineTarget("late-despawn", bossDataId, TimelineTargetRole.Focus, 0, 3_000, [new(0, 3_000)])
        })
        {
            var schedule = new TimelineSchedule(300_000, [], [], [targetSpec], []);
            var frozen = LoadFrozenRotation(new StaticTimeline(schedule));
            var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
                nowMs: 5_000, combatElapsedMs: 5_000, entities: [boss]);
            frame = frame with { ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = 450 } };
            frozen.Update?.Invoke(frame, new LifecycleContext(1, default));
            var decision = frozen.ResolverHandlers["Gcd:monk-gcd"](frame, new ResolverContext(1, default));
            Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
            Assert.Equal("dragon-kick", decision.Intent.ActionKey.Value);
        }

        // 静态轴正常预告目标即将于 200ms 后离场（<= 450ms GCD 队列窗）时，预入队仍避开目标转入斗气准备。
        var imminentLeaveSchedule = new TimelineSchedule(
            60_000, [], [], [new TimelineTarget("leaving", bossDataId, TimelineTargetRole.Focus, 0, 5_200, [new(0, 5_200)])], []);
        var imminentFrozen = LoadFrozenRotation(new StaticTimeline(imminentLeaveSchedule));
        var imminentFrame = BuildResolverFrame(imminentFrozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 5_000, combatElapsedMs: 5_000, entities: [boss]);
        imminentFrame = imminentFrame with { ExecutionWindow = imminentFrame.ExecutionWindow with { GcdRemainingMs = 450 } };
        imminentFrozen.Update?.Invoke(imminentFrame, new LifecycleContext(1, default));
        var imminentDecision = imminentFrozen.ResolverHandlers["Gcd:monk-gcd"](imminentFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, imminentDecision.Outcome);
        Assert.Equal("steeled-meditation", imminentDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void ProtectPerfectBalanceOutOfMeleeAndMicroDisengageAvoidSpuriousMeditation()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:monk-gcd"];

        // 1. 震脚期间短暂拉出近战圈（3.8y，仍在 5y 范围圈内）且震脚时间充裕时：保持震脚保护，不落入 AoE 连击/回应战技/斗气破坏兽形。
        var outOfMeleeBoss = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(4.8f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);
        var gauge = new MonkGauge(2, MonkBeastChakra.OpoOpo, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var pbOutOfMeleeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, entities: [outOfMeleeBoss],
            statuses:
            [
                new(1, PerfectBalanceStatus, 1, 15_000, 2),
                new(1, FiresRuminationStatus, 1, 10_000, 1)
            ]);
        frozen.Update?.Invoke(pbOutOfMeleeFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(pbOutOfMeleeFrame, resolverCtx).Outcome);

        // 2. 震脚即将于 1 个 GCD 内过期且仍够不到近战时，解除保护允许远程回应战技抢救。
        var pbExpiringFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_200, combatElapsedMs: 10_200, entities: [outOfMeleeBoss],
            statuses:
            [
                new(1, PerfectBalanceStatus, 1, 1_500, 2),
                new(1, FiresRuminationStatus, 1, 10_000, 1)
            ]);
        frozen.Update?.Invoke(pbExpiringFrame, lifecycleCtx);
        var salvageDecision = gcd(pbExpiringFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, salvageDecision.Outcome);
        Assert.Equal("fires-reply", salvageDecision.Intent.ActionKey.Value);

        // 3. 曾贴身输出后短暂微退至 4.0y（< 450ms）不立即误放斗气；持续离圈（>= 450ms）后正常斗气准备。
        var meleeBoss = outOfMeleeBoss with { PositionYalms = new Vector3(2.5f, 0f, 0f) };
        var cleanGauge = new MonkGauge(2, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var contactFrame = BuildResolverFrame(frozen.ActionCatalog, cleanGauge, inCombat: true,
            nowMs: 12_000, combatElapsedMs: 12_000, entities: [meleeBoss]);
        frozen.Update?.Invoke(contactFrame, lifecycleCtx);

        var microDisengageBoss = outOfMeleeBoss with { PositionYalms = new Vector3(5.0f, 0f, 0f) };
        var microDisengageFrame = BuildResolverFrame(frozen.ActionCatalog, cleanGauge, inCombat: true,
            nowMs: 12_150, combatElapsedMs: 12_150, entities: [microDisengageBoss]);
        frozen.Update?.Invoke(microDisengageFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(microDisengageFrame, resolverCtx).Outcome);

        var sustainedDisengageFrame = BuildResolverFrame(frozen.ActionCatalog, cleanGauge, inCombat: true,
            nowMs: 12_700, combatElapsedMs: 12_700, entities: [microDisengageBoss]);
        frozen.Update?.Invoke(sustainedDisengageFrame, lifecycleCtx);
        var sustainedDecision = gcd(sustainedDisengageFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, sustainedDecision.Outcome);
        Assert.Equal("steeled-meditation", sustainedDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void PresetsApplyHighEndAndDungeonSettingsWithoutExpandingHotkeys()
    {
        InRotation(World(100), (_, loaded) =>
        {
            var hotkeysPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);
            Assert.Equal(5, hotkeysPane.ItemKeys.Count);

            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.dungeon");

            Assert.True(loaded.Ui.ApplyPreset("preset.high_end"));
            loaded.Ui.PublishFrame();
            Assert.True(loaded.Ui.ContractSettings["hold-thunderclap-moving"].Bool);

            Assert.True(loaded.Ui.ApplyPreset("preset.dungeon"));
            loaded.Ui.PublishFrame();
            Assert.True(loaded.Ui.ContractSettings["hold-thunderclap-moving"].Bool);
            return true;
        });
    }

    [Fact]
    public void BurstPotionUsesStrengthPotionInBurstLandsMedicatedNoDoubleDrinkAndRespectsWeaveRoom()
    {
        var pack = JobCatalog.For(JobId.Monk)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        var world = World(100);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);

        var medicatedObserved = false;
        var attempts = RunWithFrames(world, 25_000, (scenario, _) =>
        {
            if (scenario.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)scenario.Player.ObjectId, out var rem) && rem > 0)
                medicatedObserved = true;
        }, ("potion", true));

        var potionAttempt = Assert.Single(attempts, a => a.ActionKind == ActionKind.Potion);
        Assert.Equal(potion.ActionId, potionAttempt.ActualId);
        Assert.True(medicatedObserved, "Expected Medicated (49) status to land after drinking Strength potion.");

        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var dummyEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: true);
        var readyBase = BuildResolverFrame(frozen.ActionCatalog,
            new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0),
            inCombat: true, nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity],
            statuses: [new(1, RiddleOfFireStatus, 1, 18_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "potion" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "brotherhood" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 110_000 },
                _ => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
            });

        var shortWeave = readyBase with { ExecutionWindow = readyBase.ExecutionWindow with { GcdRemainingMs = 700 } };
        frozen.Update?.Invoke(shortWeave, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:monk-ogcd"](shortWeave, potionCtx).Outcome);

        var sufficientWeave = readyBase with { ExecutionWindow = readyBase.ExecutionWindow with { GcdRemainingMs = 1_200 } };
        frozen.Update?.Invoke(sufficientWeave, lifecycleCtx);
        var allowed = frozen.ResolverHandlers["Ogcd:monk-ogcd"](sufficientWeave with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
        Assert.Equal("potion", allowed.Intent.ActionKey.Value);
    }

    [Fact]
    public void OpoOpoFormBootshineLeapingOpoAndShadowGuaranteeCritAndPreserveAccumulator()
    {
        var world = World(100);
        // CriticalHit=3200 => CriticalHitRate=0.25, CriticalHitMultiplier=1.60；DirectHit=420 => 0%。
        world.SetCombatStats(new SimulatedCombatStats(3_200, 420, 440));
        var target = ResolvedActionTarget.ForObjectId(Enemy);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);

        // 先在魔猿身形下用双龙脚获得 1 层猴功力，并推进常规暴击累加器到 0.75（3 次非暴击：0.25 -> 0.50 -> 0.75）。
        world.SetStatuses([new(world.Player.ObjectId, OpoOpoFormStatus, world.Player.ObjectId, 30_000, 1)]);
        Assert.True(world.TryUseAction(DragonKickId, MemActionKind.Action, target).Succeeded);
        Assert.False(world.LastDamageWasCritical); // acc = 0.25
        world.Advance(2_500);

        Assert.True(world.TryUseAction(DragonKickId, MemActionKind.Action, target).Succeeded);
        Assert.False(world.LastDamageWasCritical); // acc = 0.50
        world.Advance(2_500);

        Assert.True(world.TryUseAction(DragonKickId, MemActionKind.Action, target).Succeeded);
        Assert.False(world.LastDamageWasCritical); // acc = 0.75
        world.Advance(2_500);

        // 在魔猿身形下打猿舞连击（基础 260 + 猴功力 200 = 460）：必然暴击，且期望威力按 1.60 暴击倍率计入。
        world.SetStatuses([new(world.Player.ObjectId, OpoOpoFormStatus, world.Player.ObjectId, 30_000, 1)]);
        var ratedBefore = world.TotalRatedPotency;
        Assert.True(world.TryUseAction(LeapingOpoId, MemActionKind.Action, target).Succeeded);
        Assert.True(world.LastDamageWasCritical);
        Assert.Equal(460.0 * 1.60, world.TotalRatedPotency - ratedBefore, 6);
        world.Advance(2_500);

        // 第 4 次常规技能累加 0.75 + 0.25 = 1.0，必须仍触发暴击，证明必暴未清零常规暴击节拍。
        Assert.True(world.TryUseAction(DragonKickId, MemActionKind.Action, target).Succeeded);
        Assert.True(world.LastDamageWasCritical);
        world.Advance(2_500);

        // 无魔猿/无相/震脚时，猿舞连击不再必暴。
        world.SetStatuses([]);
        var normalRatedBefore = world.TotalRatedPotency;
        Assert.True(world.TryUseAction(LeapingOpoId, MemActionKind.Action, target).Succeeded);
        Assert.False(world.LastDamageWasCritical);
        Assert.Equal(260.0 * (1.0 + 0.25 * 0.60), world.TotalRatedPotency - normalRatedBefore, 6);
        world.Advance(2_500);

        // 无相身形下的破坏神脚也必然暴击。
        world.SetStatuses([new(world.Player.ObjectId, FormlessFistStatus, world.Player.ObjectId, 30_000, 1)]);
        Assert.True(world.TryUseAction(ShadowOfTheDestroyerId, MemActionKind.Action, self).Succeeded);
        Assert.True(world.LastDamageWasCritical);
    }

    [Fact]
    public void BrotherhoodRaisesChakraCapToTenAndTruncatesExcessOnExpiryAndBlitzGrantsChakra()
    {
        var world = World(100);
        var target = ResolvedActionTarget.ForObjectId(Enemy);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);

        // 1. 金兰期间必暴猿舞连击应同时吃到斗气之魂 II（+1）与金兰自身/队友开脉（>=2 格），总斗气突破 5 格。
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(4, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });
        world.SetStatuses([
            new(world.Player.ObjectId, OpoOpoFormStatus, world.Player.ObjectId, 30_000, 1),
            new(world.Player.ObjectId, MeditativeBrotherhoodStatus, world.Player.ObjectId, 20_000, 1)
        ]);
        Assert.True(world.TryUseAction(LeapingOpoId, MemActionKind.Action, target).Succeeded);
        Assert.True(world.TryReadCustomGaugeField(0, out var chakraAfterOpo));
        Assert.True(chakraAfterOpo >= 6, $"Expected chakra >= 6 under Brotherhood, got {chakraAfterOpo}");
        Assert.True(world.TryReadGauge(out var payloadAfterOpo));
        Assert.True(payloadAfterOpo.Monk.HasValue);
        Assert.Equal(chakraAfterOpo, payloadAfterOpo.Monk.Value.Chakra);

        // 2. 金兰期间必杀技（如爆裂脚）也可通过金兰开脉继续涨斗气至突破旧 5 格上限（最高 10 格），且六合星可按 7 格全额消耗。
        world.Advance(2_500);
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(9, MonkBeastChakra.OpoOpo, MonkBeastChakra.OpoOpo, MonkBeastChakra.OpoOpo, MonkNadi.None, 0, 0, 0, 15_000)
        });
        Assert.True(world.TryUseAction(ElixirBurstId, MemActionKind.Action, self).Succeeded);
        Assert.True(world.TryReadCustomGaugeField(0, out var chakraAfterBlitz));
        Assert.Equal(10, chakraAfterBlitz);

        world.Advance(2_500);
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(7, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });
        var potencyBeforeSss = world.TotalPotency;
        Assert.True(world.TryUseAction(SixSidedStarId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(780d + 7d * 80d, world.TotalPotency - potencyBeforeSss, 6);
        Assert.True(world.TryReadCustomGaugeField(0, out var chakraAfterSss));
        Assert.Equal(0, chakraAfterSss);

        // 3. 金兰自然到期结束瞬间，超出 5 格的斗气直接截断归为 5 格；此后打必暴猿舞连击维持上限 5 不再上涨。
        world.Advance(5_000);
        world.SetStatuses([
            new(world.Player.ObjectId, MeditativeBrotherhoodStatus, world.Player.ObjectId, 500, 1),
            new(world.Player.ObjectId, OpoOpoFormStatus, world.Player.ObjectId, 30_000, 1)
        ]);
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(7, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });
        world.Advance(500);
        Assert.False(world.TryGetStatus(MeditativeBrotherhoodStatus, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryReadCustomGaugeField(0, out var chakraAfterExpiry));
        Assert.Equal(5, chakraAfterExpiry);
        Assert.True(world.TryReadGauge(out var payloadAfterExpiry));
        Assert.True(payloadAfterExpiry.Monk.HasValue);
        Assert.Equal(5, payloadAfterExpiry.Monk.Value.Chakra);

        Assert.True(world.TryUseAction(LeapingOpoId, MemActionKind.Action, target).Succeeded);
        Assert.True(world.TryReadCustomGaugeField(0, out var chakraAfterPostExpiryOpo));
        Assert.Equal(5, chakraAfterPostExpiryOpo);

        // 4. 提前移除金兰（非自然到期）时同样立即截断超出 5 格的斗气。
        world.Advance(2_500);
        world.SetStatuses([new(world.Player.ObjectId, MeditativeBrotherhoodStatus, world.Player.ObjectId, 20_000, 1)]);
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(7, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });
        Assert.False(world.IsReady(ForbiddenMeditationId));
        Assert.False(world.IsReady(EnlightenedMeditationId));
        Assert.True(world.RemoveNpcStatus(world.Player.ObjectId, MeditativeBrotherhoodStatus));
        Assert.True(world.TryReadCustomGaugeField(0, out var chakraAfterManualRemove));
        Assert.Equal(5, chakraAfterManualRemove);

        // 5. 金兰期间脱战施放阴阳斗气最多补满到 5 档，不能凭斗气积蓄技涨到 6~10 档。
        world.Advance(2_500);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null });
        world.SetStatuses([new(world.Player.ObjectId, MeditativeBrotherhoodStatus, world.Player.ObjectId, 20_000, 1)]);
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });
        Assert.True(world.TryUseAction(ForbiddenMeditationId, MemActionKind.Action, self).Succeeded);
        Assert.True(world.TryReadCustomGaugeField(0, out var chakraAfterOutOfCombatMeditation));
        Assert.Equal(5, chakraAfterOutOfCombatMeditation);
        world.Advance(2_500);
        Assert.False(world.IsReady(ForbiddenMeditationId));
    }

    [Fact]
    public void SkillSpeed959ScalesLevel100MonkGcdTo1940MsWith10MsFloor()
    {
        var pack = JobCatalog.For(JobId.Monk)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Monk, Level = 100, Role = JobRole.MeleeDps });
        world.SetSkillSpeed(959);
        world.DeclareRange(pack.World.ActionsForLevel(100));
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000)
        ]);
        world.SetCurrentTarget(Enemy);

        Assert.Equal(1_940d, world.GetRecastTime(DragonKickId).TotalMilliseconds, 6);
        Assert.Equal(1_940d, world.GetRecastTime(LeapingOpoId).TotalMilliseconds, 6);
        Assert.True(world.TryUseAction(DragonKickId, MemActionKind.Action, ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);
        Assert.Equal(1_940f, world.GetGCDDurationMs());
    }

    [Fact]
    public void Level80And90PotenciesThunderclapChargesAndPerfectBalanceGuardsMatchGameFacts()
    {
        var target = ResolvedActionTarget.ForObjectId(Enemy);

        // 80 级验证
        var w80 = World(80);
        var self80 = ResolvedActionTarget.ForObjectId(w80.Player.ObjectId);
        Assert.Equal(2, w80.MaxCharges(ThunderclapId));
        var p = w80.TotalPotency;
        Assert.True(w80.TryUseAction(DragonKickId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(240d, w80.TotalPotency - p, 6);
        w80.Advance(2_500);
        p = w80.TotalPotency;
        Assert.True(w80.TryUseAction(TwinSnakesId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(340d, w80.TotalPotency - p, 6);
        w80.Advance(2_500);
        p = w80.TotalPotency;
        Assert.True(w80.TryUseAction(DemolishId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(340d, w80.TotalPotency - p, 6);
        w80.Advance(2_500);
        p = w80.TotalPotency;
        Assert.True(w80.TryUseAction(BootshineId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(180d, w80.TotalPotency - p, 6);
        Assert.True(w80.LastDamageWasCritical); // 前置破碎拳切换到魔猿身形
        Assert.True(w80.TryReadCustomGaugeField(0, out var c80));
        Assert.Equal(1, c80); // 80 级已有斗气之魂 II，必暴稳定开 1 格斗气
        Assert.True(w80.TryWriteCustomGaugeField(0, 0));
        w80.Advance(2_500);
        p = w80.TotalPotency;
        Assert.True(w80.TryUseAction(SixSidedStarId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(710d, w80.TotalPotency - p, 6);
        w80.Advance(5_000);
        w80.SetStatuses([new(w80.Player.ObjectId, OpoOpoFormStatus, w80.Player.ObjectId, 30_000, 1)]);
        p = w80.TotalPotency;
        Assert.True(w80.TryUseAction(ArmOfTheDestroyerId, MemActionKind.Action, self80).Succeeded);
        Assert.Equal(120d, w80.TotalPotency - p, 6);
        w80.Advance(2_500);
        w80.SetStatuses([]);
        p = w80.TotalPotency;
        Assert.True(w80.TryUseAction(ArmOfTheDestroyerId, MemActionKind.Action, self80).Succeeded);
        Assert.Equal(110d, w80.TotalPotency - p, 6);

        // 90 级验证
        var w90 = World(90);
        Assert.Equal(3, w90.MaxCharges(ThunderclapId));
        p = w90.TotalPotency;
        Assert.True(w90.TryUseAction(DragonKickId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(280d, w90.TotalPotency - p, 6);
        w90.Advance(2_500);
        p = w90.TotalPotency;
        Assert.True(w90.TryUseAction(TwinSnakesId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(380d, w90.TotalPotency - p, 6);
        w90.Advance(2_500);
        p = w90.TotalPotency;
        Assert.True(w90.TryUseAction(DemolishId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(380d, w90.TotalPotency - p, 6);
        w90.Advance(2_500);
        p = w90.TotalPotency;
        Assert.True(w90.TryUseAction(SixSidedStarId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(710d, w90.TotalPotency - p, 6);

        // 震脚脱战不可用、身上已有任意 1 枚兽形查克拉时不可用
        var pbGuardWorld = World(100);
        pbGuardWorld.SetEncounter(pbGuardWorld.Encounter with { InCombat = false, CombatElapsedMs = null });
        Assert.False(pbGuardWorld.IsReady(PerfectBalanceId));
        pbGuardWorld.SetEncounter(pbGuardWorld.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        pbGuardWorld.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(0, MonkBeastChakra.OpoOpo, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });
        Assert.False(pbGuardWorld.IsReady(PerfectBalanceId));
    }

    [Fact]
    public void DelayedEffectLandingPreservesOpoGuaranteedCritAndChakraAcrossExpiryAndOgcdWeave()
    {
        var world = World(100);
        world.EffectLandDelayMs = 800;
        var target = ResolvedActionTarget.ForObjectId(Enemy);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);

        // 魔猿身形仅剩 150ms，战果延迟 800ms 落地（落地时魔猿身形早已到期）。
        world.SetStatuses([new(world.Player.ObjectId, OpoOpoFormStatus, world.Player.ObjectId, 150, 1)]);
        Assert.True(world.TryUseAction(LeapingOpoId, MemActionKind.Action, target).Succeeded);
        Assert.False(world.LastDamageWasCritical);

        // 600ms 动画锁结束后（此时魔猿身形已于 150ms 到期），在飞行中途穿插 0 威力能力技，不得清掉即将落地的战技暴击与开脉。
        world.Advance(600);
        Assert.True(world.TryUseAction(BrotherhoodId, MemActionKind.Action, self).Succeeded);

        world.Advance(200); // t=800ms，猿舞连击战果落地
        Assert.True(world.LastDamageWasCritical);
        Assert.True(world.TryReadCustomGaugeField(0, out var chakraAfterLanding));
        Assert.Equal(1, chakraAfterLanding);
    }

    [Fact]
    public void DefaultAnimationLockOverrideEnables1940MsDoubleWeaveWithoutClippingLongLocks()
    {
        var pack = JobCatalog.For(JobId.Monk)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Monk, Level = 100, Role = JobRole.MeleeDps });
        world.SetSkillSpeed(959);
        world.SetDefaultAnimationLockMs(550f);
        world.DeclareRange(pack.World.ActionsForLevel(100));
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000)
        ]);
        world.SetCurrentTarget(Enemy);

        var target = ResolvedActionTarget.ForObjectId(Enemy);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);

        // 1940ms GCD 内：t=0 打双龙脚（550ms 锁）、t=550 插义结金兰（550ms 锁）、t=1100 插红莲极意（550ms 锁），1940ms 准时接下一 GCD。
        Assert.True(world.TryUseAction(DragonKickId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(550f, world.AnimationLock);
        Assert.Equal(1_940d, world.GetRecastTime(DragonKickId).TotalMilliseconds, 6);

        world.Advance(550);
        Assert.Equal(0f, world.AnimationLock);
        Assert.True(world.TryUseAction(BrotherhoodId, MemActionKind.Action, self).Succeeded);
        Assert.Equal(550f, world.AnimationLock);

        world.Advance(550);
        Assert.Equal(0f, world.AnimationLock);
        Assert.True(world.TryUseAction(RiddleOfFireId, MemActionKind.Action, self).Succeeded);
        Assert.Equal(550f, world.AnimationLock);

        world.Advance(840); // 总计 1940ms
        Assert.Equal(0f, world.AnimationLock);
        Assert.True(world.TryUseAction(DragonKickId, MemActionKind.Action, target).Succeeded);

        // 长后摇技能（轻身步 800ms）不受默认动画锁覆盖影响。
        world.Advance(550);
        Assert.True(world.TryUseAction(ThunderclapId, MemActionKind.Action, target).Succeeded);
        Assert.Equal(800f, world.AnimationLock);
    }

    [Fact]
    public void RiddleOfWindAndWindsReplyWaitWhenRiddleOfFireIsReadyUnlessDungeonTrashHoldsBurst()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var bardParty = new[]
        {
            new PartyMemberSnapshot(1, 1, JobId.Monk, 100, 100_000, 100_000, 10_000, 10_000, false),
            new PartyMemberSnapshot(2, 20, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        var dummyTarget = new[]
        {
            new EntitySnapshot(7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: true)
        };

        // 4.8s 起手等待 5.0s 团辅窗时，疾风极意不得抢在红莲/金兰前提前交出。
        var openerWaitFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 4_800, combatElapsedMs: 4_800, canSubmitGcd: false, canSubmitOgcd: true,
            entities: dummyTarget,
            actionOverride: s => s.ActionKey.Value == "perfect-balance"
                ? s with { CurrentCharges = 0, MaximumCharges = 2, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
                : s) with
        {
            Party = bardParty
        };
        frozen.Update?.Invoke(openerWaitFrame, lifecycleCtx);
        var openerOgcd = frozen.ResolverHandlers["Ogcd:monk-ogcd"](openerWaitFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, openerOgcd.Outcome);

        // 红莲极意已就绪待开时，绝空拳短暂让路给红莲极意；但残血小怪扣留红莲时不阻塞绝空拳。
        var windsHoldFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000,
            statuses: [new(1, WindsRuminationStatus, 1, 12_000, 1)],
            entities: dummyTarget);
        frozen.Update?.Invoke(windsHoldFrame, lifecycleCtx);
        var windsHoldDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](windsHoldFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, windsHoldDecision.Outcome);
        Assert.Equal("dragon-kick", windsHoldDecision.Intent.ActionKey.Value);

        var dyingTrashFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000,
            isDungeon: true, inBossBattle: false,
            statuses: [new(1, WindsRuminationStatus, 1, 12_000, 1)],
            entities: BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000));
        frozen.Update?.Invoke(dyingTrashFrame, lifecycleCtx);
        var dyingTrashDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](dyingTrashFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, dyingTrashDecision.Outcome);
        Assert.Equal("winds-reply", dyingTrashDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DoubleLunarOpenerRespectsPartyRaidBuffsAndDungeonBoundary()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var lunarGauge = new MonkGauge(0, MonkBeastChakra.OpoOpo, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.Lunar, 0, 0, 0, 0);
        var bardParty = new[]
        {
            new PartyMemberSnapshot(1, 1, JobId.Monk, 100, 100_000, 100_000, 10_000, 10_000, false),
            new PartyMemberSnapshot(2, 20, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        StatusSnapshot[] pbStatuses = [new(1, PerfectBalanceStatus, 1, 18_000, 2)];

        // 非四人本且队内存在团辅职业时，起手 40s 内已开太阴仍走双太阴（魔猿），将梦幻斗舞对齐 2 分钟团辅。
        var raidOpenerFrame = BuildResolverFrame(frozen.ActionCatalog, lunarGauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, statuses: pbStatuses) with
        {
            Party = bardParty
        };
        frozen.Update?.Invoke(raidOpenerFrame, lifecycleCtx);
        var raidDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](raidOpenerFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, raidDecision.Outcome);
        Assert.Equal("dragon-kick", raidDecision.Intent.ActionKey.Value);

        // 四人本内即使有团辅职业，仍保持太阴 -> 太阳 -> 梦幻斗舞以抢先在短 Boss 战打出高威必杀。
        var dungeonFrame = BuildResolverFrame(frozen.ActionCatalog, lunarGauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, isDungeon: true, inBossBattle: true, statuses: pbStatuses) with
        {
            Party = bardParty
        };
        frozen.Update?.Invoke(dungeonFrame, lifecycleCtx);
        var dungeonDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](dungeonFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, dungeonDecision.Outcome);
        Assert.Equal("twin-snakes", dungeonDecision.Intent.ActionKey.Value);

        // 单人无团辅木桩保持太阴 -> 太阳循环。
        var soloFrame = BuildResolverFrame(frozen.ActionCatalog, lunarGauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, statuses: pbStatuses);
        frozen.Update?.Invoke(soloFrame, lifecycleCtx);
        var soloDecision = frozen.ResolverHandlers["Gcd:monk-gcd"](soloFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, soloDecision.Outcome);
        Assert.Equal("twin-snakes", soloDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void FinalGcdPrefersHigherPotencyFiresReplyOverSixSidedStar()
    {
        var world = World(100);
        world.SetStatuses([new(world.Player.ObjectId, FiresRuminationStatus, world.Player.ObjectId, 15_000, 1)]);
        world.PutOnRecast(PerfectBalanceId, 0);
        world.PutOnRecast(RiddleOfFireId, 0);
        world.PutOnRecast(BrotherhoodId, 0);
        world.PutOnRecast(RiddleOfWindId, 0);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 100_000 });

        var schedule = new TimelineSchedule(
            lengthMs: 101_500,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);

        var attempts = RunWithTimeline(world, schedule, 1_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 100_000 + elapsed }));

        Assert.Contains(attempts, a => a.ActualId == FiresReplyId && a.TargetObjectId == Enemy);
        Assert.DoesNotContain(attempts, a => a.ActualId == SixSidedStarId);
    }

    [Fact]
    public void PerfectBalancePreloadsAfterFirstGcdEvenWithDelayedTimelineBurstWindow()
    {
        var pack = JobCatalog.For(JobId.Monk)!;
        var world = World(100);
        world.DeclareParty(SimulatedPartySpec.Default);
        world.DeclareGaugeRules([.. pack.World.GaugeRules]);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, DutyState = DutyState.InProgress, IsHighEndDuty = true });
        PartyMemberSnapshot[] party =
        [
            new(1, world.Player.ObjectId, JobId.Monk, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.MeleeDps },
            new(2, 20, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        ];
        world.SetParty(party);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 10_000_000),
            new SimEntity(new EntitySnapshot(20, 0, CombatEntityCategory.PartyMember, new Vector3(0, 0, 1), 0.5f, 0f,
                null, null, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null)
            {
                Role = JobRole.RangedDps,
                IsPlayerCharacter = true,
            }, "PartyBard")
        ]);

        var schedule = new TimelineSchedule(
            lengthMs: 180_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows:
            [
                new TimelineBurstWindow(1_400, 25_400, TimelineBurstMode.Allowed),
                new TimelineBurstWindow(123_500, 149_100, TimelineBurstMode.Allowed)
            ]);

        var attempts = RunWithTimeline(world, schedule, 12_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = elapsed }));

        var firstGcd = attempts.First(a => a.ActionKind == ActionKind.Gcd);
        var firstPb = attempts.First(a => a.ActualId == PerfectBalanceId);
        Assert.Equal(DragonKickId, firstGcd.ActualId);
        Assert.True(firstPb.SubmittedAtMs > firstGcd.SubmittedAtMs, "Expected Perfect Balance after opener GCD 1.");
        Assert.DoesNotContain(attempts, a => a.ActualId is TwinSnakesId or DemolishId && a.SubmittedAtMs < firstPb.SubmittedAtMs);

        var brotherhood = Assert.Single(attempts, a => a.ActualId == BrotherhoodId);
        var riddleOfFire = Assert.Single(attempts, a => a.ActualId == RiddleOfFireId);
        Assert.True(brotherhood.SubmittedAtMs >= 4_800, $"Expected Brotherhood >= 4800ms, got {brotherhood.SubmittedAtMs}");
        Assert.True(riddleOfFire.SubmittedAtMs >= 4_800, $"Expected Riddle of Fire >= 4800ms, got {riddleOfFire.SubmittedAtMs}");
    }

    [Fact]
    public void PerfectBalanceHoldsAtRiddleOfFireTailWhenNextRofExistsAndReleasesAtFightEnd()
    {
        var longSchedule = new TimelineSchedule(
            lengthMs: 180_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows:
            [
                new TimelineBurstWindow(1_400, 25_400, TimelineBurstMode.Allowed),
                new TimelineBurstWindow(123_500, 149_100, TimelineBurstMode.Allowed)
            ]);
        var shortSchedule = new TimelineSchedule(
            lengthMs: 120_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows:
            [
                new TimelineBurstWindow(1_400, 25_400, TimelineBurstMode.Allowed)
            ]);

        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        StatusSnapshot[] rofTailStatuses = [new(1, RiddleOfFireStatus, 1, 3_000, 1)];

        static ActionStateSnapshot SetupTailActions(ActionStateSnapshot state, long nextPbChargeMs) =>
            state.ActionKey.Value switch
            {
                "perfect-balance" => state with
                {
                    CurrentCharges = 1,
                    MaximumCharges = 2,
                    NextChargeRemainingMs = nextPbChargeMs,
                    IsUsable = true,
                    IsOffCooldown = true
                },
                "riddle-of-fire" => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 43_000 },
                "brotherhood" or "riddle-of-wind" => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                _ => state
            };

        var longFrozen = LoadFrozenRotation(new StaticTimeline(longSchedule));
        var holdTailFrame = BuildResolverFrame(longFrozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 83_000, combatElapsedMs: 83_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: rofTailStatuses,
            actionOverride: s => SetupTailActions(s, nextPbChargeMs: 20_000));
        longFrozen.Update?.Invoke(holdTailFrame, lifecycleCtx);
        var holdTailDecision = longFrozen.ResolverHandlers["Ogcd:monk-ogcd"](holdTailFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, holdTailDecision.Outcome);

        var nearCapFrame = BuildResolverFrame(longFrozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 83_000, combatElapsedMs: 83_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: rofTailStatuses,
            actionOverride: s => SetupTailActions(s, nextPbChargeMs: 3_000));
        longFrozen.Update?.Invoke(nearCapFrame, lifecycleCtx);
        var nearCapDecision = longFrozen.ResolverHandlers["Ogcd:monk-ogcd"](nearCapFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, nearCapDecision.Outcome);
        Assert.Equal("perfect-balance", nearCapDecision.Intent.ActionKey.Value);

        var shortFrozen = LoadFrozenRotation(new StaticTimeline(shortSchedule));
        var fightEndFrame = BuildResolverFrame(shortFrozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 83_000, combatElapsedMs: 83_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: rofTailStatuses,
            actionOverride: s => SetupTailActions(s, nextPbChargeMs: 20_000));
        shortFrozen.Update?.Invoke(fightEndFrame, lifecycleCtx);
        var fightEndDecision = shortFrozen.ResolverHandlers["Ogcd:monk-ogcd"](fightEndFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, fightEndDecision.Outcome);
        Assert.Equal("perfect-balance", fightEndDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DoubleLunarOpenerHoldsOddMinuteTailAndLandsPhantomRushInTwoMinuteBurst()
    {
        var pack = JobCatalog.For(JobId.Monk)!;
        var world = World(100);
        world.DeclareParty(SimulatedPartySpec.Default);
        world.DeclareGaugeRules([.. pack.World.GaugeRules]);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, DutyState = DutyState.InProgress, IsHighEndDuty = true });
        PartyMemberSnapshot[] party =
        [
            new(1, world.Player.ObjectId, JobId.Monk, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.MeleeDps },
            new(2, 20, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        ];
        world.SetParty(party);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 10_000_000),
            new SimEntity(new EntitySnapshot(20, 0, CombatEntityCategory.PartyMember, new Vector3(0, 0, 1), 0.5f, 0f,
                null, null, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null)
            {
                Role = JobRole.RangedDps,
                IsPlayerCharacter = true,
            }, "PartyBard")
        ]);

        var schedule = new TimelineSchedule(
            lengthMs: 300_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows:
            [
                new TimelineBurstWindow(1_400, 25_400, TimelineBurstMode.Allowed),
                new TimelineBurstWindow(123_500, 149_100, TimelineBurstMode.Allowed)
            ]);

        RunWithTimeline(world, schedule, 155_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = elapsed }));

        var casts = world.UseLog.ToArray();
        var firstPb = casts.First(c => c.ActionId == PerfectBalanceId);
        Assert.DoesNotContain(casts, c => c.ActionId is TwinSnakesId or DemolishId && c.AtMs < firstPb.AtMs);

        var openerElixirs = casts.Where(c => c.ActionId == ElixirBurstId && c.AtMs < 30_000).ToArray();
        Assert.Equal(2, openerElixirs.Length);

        Assert.Contains(casts, c => c.ActionId == RisingPhoenixId && c.AtMs is >= 60_000 and <= 115_000);
        Assert.DoesNotContain(casts, c => c.ActionId == PhantomRushId && c.AtMs is >= 60_000 and <= 115_000);

        var twoMinRof = Assert.Single(casts, c => c.ActionId == RiddleOfFireId && c.AtMs is >= 120_000 and <= 135_000);
        var twoMinPhantom = Assert.Single(casts, c => c.ActionId == PhantomRushId && c.AtMs is >= 120_000 and <= 150_000);
        var twoMinElixir = Assert.Single(casts, c => c.ActionId == ElixirBurstId && c.AtMs is >= 120_000 and <= 150_000);
        Assert.InRange(twoMinPhantom.AtMs, twoMinRof.AtMs, twoMinRof.AtMs + 20_000);
        Assert.InRange(twoMinElixir.AtMs, twoMinRof.AtMs, twoMinRof.AtMs + 20_000);
    }

    [Fact]
    public void Level50PerfectBalanceContinuesFormComboWithoutBlitzDeadlock()
    {
        var world = World(50);
        var attempts = Run(world, 90_000);

        Assert.Contains(attempts, a => a.ActualId == PerfectBalanceId);
        var gcdTimes = attempts
            .Where(a => a.ActionKind == ActionKind.Gcd)
            .Select(a => a.SubmittedAtMs)
            .OrderBy(t => t)
            .ToArray();
        Assert.True(gcdTimes.Length >= 35, $"Expected continuous Lv50 GCDs across 90s, got {gcdTimes.Length}.");

        long maxGap = gcdTimes[0];
        for (var i = 1; i < gcdTimes.Length; i++)
            maxGap = Math.Max(maxGap, gcdTimes[i] - gcdTimes[i - 1]);
        maxGap = Math.Max(maxGap, 90_000 - gcdTimes[^1]);
        Assert.True(maxGap <= 4_000, $"Expected no Lv50 rotation stall after Perfect Balance, actual max gap {maxGap}ms.");
    }

    [Fact]
    public void HighSkillSpeedMicroRolloutScalesPreBurstAndAvoidsDoublePerfectBalanceAtRofTail()
    {
        var pack = JobCatalog.For(JobId.Monk)!;
        var world = World(100);
        world.SetSkillSpeed(2_000);
        Assert.True(world.GetGCDDurationMs() < 1_900f, $"Expected SkillSpeed 2000 GCD < 1900ms, got {world.GetGCDDurationMs()}.");
        world.DeclareParty(SimulatedPartySpec.Default);
        world.DeclareGaugeRules([.. pack.World.GaugeRules]);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, DutyState = DutyState.InProgress, IsHighEndDuty = true });
        PartyMemberSnapshot[] party =
        [
            new(1, world.Player.ObjectId, JobId.Monk, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.MeleeDps },
            new(2, 20, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        ];
        world.SetParty(party);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 10_000_000),
            new SimEntity(new EntitySnapshot(20, 0, CombatEntityCategory.PartyMember, new Vector3(0, 0, 1), 0.5f, 0f,
                null, null, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null)
            {
                Role = JobRole.RangedDps,
                IsPlayerCharacter = true,
            }, "PartyBard")
        ]);

        var schedule = new TimelineSchedule(
            lengthMs: 300_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows:
            [
                new TimelineBurstWindow(1_400, 25_400, TimelineBurstMode.Allowed),
                new TimelineBurstWindow(123_500, 149_100, TimelineBurstMode.Allowed)
            ]);

        RunWithTimeline(world, schedule, 155_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = elapsed }));

        var casts = world.UseLog.ToArray();
        Assert.Equal(2, casts.Count(c => c.ActionId == ElixirBurstId && c.AtMs < 30_000));
        Assert.Contains(casts, c => c.ActionId == RisingPhoenixId && c.AtMs is >= 60_000 and <= 115_000);
        Assert.DoesNotContain(casts, c => c.ActionId == PhantomRushId && c.AtMs is >= 60_000 and <= 115_000);

        var twoMinRof = Assert.Single(casts, c => c.ActionId == RiddleOfFireId && c.AtMs is >= 120_000 and <= 135_000);
        var twoMinPhantom = Assert.Single(casts, c => c.ActionId == PhantomRushId && c.AtMs is >= 120_000 and <= 150_000);
        var twoMinElixir = Assert.Single(casts, c => c.ActionId == ElixirBurstId && c.AtMs is >= 120_000 and <= 150_000);
        Assert.InRange(twoMinPhantom.AtMs, twoMinRof.AtMs, twoMinRof.AtMs + 20_000);
        Assert.InRange(twoMinElixir.AtMs, twoMinRof.AtMs, twoMinRof.AtMs + 20_000);

        // 微前瞻边界：同一 RoF 剩余 6.6s（1s GCD 剩余），高技速 1.76s 可完结必杀放行，标准 2.0s 或存在临期绝空拳则保留震脚。
        var frozen = LoadFrozenRotation(new StaticTimeline(schedule));
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        static ActionStateSnapshot TailCooldowns(ActionStateSnapshot state) =>
            state.ActionKey.Value switch
            {
                "perfect-balance" => state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 20_000, IsUsable = true, IsOffCooldown = true },
                "riddle-of-fire" => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 46_600 },
                "brotherhood" or "riddle-of-wind" => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                _ => state
            };

        var fastBase = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 80_000, combatElapsedMs: 80_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, RiddleOfFireStatus, 1, 6_600, 1)],
            actionOverride: TailCooldowns);
        var fastFrame = fastBase with { ExecutionWindow = fastBase.ExecutionWindow with { GcdDurationMs = 1_760, GcdRemainingMs = 1_000 } };
        frozen.Update?.Invoke(fastFrame, lifecycleCtx);
        var fastDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](fastFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, fastDecision.Outcome);
        Assert.Equal("perfect-balance", fastDecision.Intent.ActionKey.Value);

        var slowFrame = fastBase with { ExecutionWindow = fastBase.ExecutionWindow with { GcdDurationMs = 2_000, GcdRemainingMs = 1_000 } };
        frozen.Update?.Invoke(slowFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:monk-ogcd"](slowFrame, resolverCtx).Outcome);

        var urgentReplyFastBase = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 80_000, combatElapsedMs: 80_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, RiddleOfFireStatus, 1, 6_600, 1), new(1, WindsRuminationStatus, 1, 3_000, 1)],
            actionOverride: TailCooldowns);
        var urgentReplyFastFrame = urgentReplyFastBase with
        {
            ExecutionWindow = urgentReplyFastBase.ExecutionWindow with { GcdDurationMs = 1_760, GcdRemainingMs = 1_000 }
        };
        frozen.Update?.Invoke(urgentReplyFastFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:monk-ogcd"](urgentReplyFastFrame, resolverCtx).Outcome);
    }

    [Fact]
    public void PreBurstDowntimePhaseRecoversWithoutOvercapOrStall()
    {
        var pack = JobCatalog.For(JobId.Monk)!;
        var world = World(100);
        world.DeclareParty(SimulatedPartySpec.Default);
        world.DeclareGaugeRules([.. pack.World.GaugeRules]);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, DutyState = DutyState.InProgress, IsHighEndDuty = true });
        PartyMemberSnapshot[] party =
        [
            new(1, world.Player.ObjectId, JobId.Monk, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.MeleeDps },
            new(2, 20, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        ];
        world.SetParty(party);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 10_000_000),
            new SimEntity(new EntitySnapshot(20, 0, CombatEntityCategory.PartyMember, new Vector3(0, 0, 1), 0.5f, 0f,
                null, null, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null)
            {
                Role = JobRole.RangedDps,
                IsPlayerCharacter = true,
            }, "PartyBard")
        ]);

        var timeline = new TimelineSchedule(
            lengthMs: 155_000,
            segments: [new TimelineSegment(108_000, 116_000, TimelineWindowFlags.Untargetable)],
            dotBlacklist: [],
            targets: [],
            burstWindows:
            [
                new TimelineBurstWindow(1_400, 25_400, TimelineBurstMode.Allowed),
                new TimelineBurstWindow(123_500, 149_100, TimelineBurstMode.Allowed)
            ]);
        world.SetSchedule(new FightSchedule(timeline));

        RunWithTimeline(world, timeline, 155_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = elapsed }));

        var casts = world.UseLog.ToArray();
        Assert.DoesNotContain(casts, c => c.AtMs is >= 108_000 and < 116_000
            && c.ActionId is not (ForbiddenMeditationId or FormShiftId));
        Assert.Contains(casts, c => c.AtMs is >= 116_000 and < 120_000
            && c.ActionId is not (ForbiddenMeditationId or FormShiftId));
        Assert.Contains(casts, c => c.ActionId == RiddleOfFireId && c.AtMs is >= 120_000 and <= 135_000);
        Assert.Contains(casts, c => c.ActionId is PhantomRushId or ElixirBurstId or RisingPhoenixId && c.AtMs is >= 120_000 and <= 150_000);
    }

    [Fact]
    public void RangedDisconnectUsesIdleOgcdEnlightenmentAndMeditatesWithoutStalling()
    {
        var world = World(100, enemies: 1, distance: 7.0f);
        world.SetStatuses([new(world.Player.ObjectId, FormlessFistStatus, world.Player.ObjectId, 30_000, 1)]);
        world.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        });

        var attempts = Run(world, 12_000);
        Assert.True(attempts.Count(a => a.ActualId == EnlightenmentId) >= 2,
            $"Expected >= 2 Enlightenment casts during 12s 6y disconnect, got {attempts.Count(a => a.ActualId == EnlightenmentId)}.");
        Assert.True(attempts.Count(a => a.ActualId == ForbiddenMeditationId) >= 4,
            $"Expected >= 4 Forbidden Meditation casts to refill chakra at range, got {attempts.Count(a => a.ActualId == ForbiddenMeditationId)}.");

        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var fullChakra = new MonkGauge(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var idleOgcd = frozen.ResolverHandlers["Always:monk-idle-ogcd"];

        // 近战可达时 IdleOgcd 不得抢发常规爆发/震脚 oGCD。
        var meleeBase = BuildResolverFrame(frozen.ActionCatalog, fullChakra, inCombat: true,
            nowMs: 5_000, canSubmitGcd: true, canSubmitOgcd: false);
        var meleeIdleFrame = meleeBase with { ExecutionWindow = meleeBase.ExecutionWindow with { GcdRemainingMs = 0, OgcdQueueOpen = true } };
        Assert.True(meleeIdleFrame.ExecutionWindow.CanSubmitIdleOgcd);
        frozen.Update?.Invoke(meleeIdleFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, idleOgcd(meleeIdleFrame, resolverCtx).Outcome);

        // 离开近战且无 5 码命中时先防抖 3s，随后通过 IdleOgcd 放行万象斗气圈（OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle）。
        EntitySnapshot[] rangedTarget =
        [
            new(7, 7, CombatEntityCategory.Hostile, new Vector3(7f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null)
        ];
        var rangedStart = BuildResolverFrame(frozen.ActionCatalog, fullChakra, inCombat: true,
            nowMs: 10_000, canSubmitGcd: true, canSubmitOgcd: false, entities: rangedTarget);
        var rangedStartIdle = rangedStart with { ExecutionWindow = rangedStart.ExecutionWindow with { GcdRemainingMs = 0, OgcdQueueOpen = true } };
        frozen.Update?.Invoke(rangedStartIdle, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, idleOgcd(rangedStartIdle, resolverCtx).Outcome);

        var rangedAfterDebounce = BuildResolverFrame(frozen.ActionCatalog, fullChakra, inCombat: true,
            nowMs: 13_000, canSubmitGcd: true, canSubmitOgcd: false, entities: rangedTarget);
        var rangedReadyIdle = rangedAfterDebounce with { ExecutionWindow = rangedAfterDebounce.ExecutionWindow with { GcdRemainingMs = 0, OgcdQueueOpen = true } };
        frozen.Update?.Invoke(rangedReadyIdle, lifecycleCtx);
        var idleDecision = idleOgcd(rangedReadyIdle, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, idleDecision.Outcome);
        Assert.Equal("howling-fist", idleDecision.Intent.ActionKey.Value);
        Assert.True(idleDecision.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
    }

    [Fact]
    public void ShiftedTwoMinuteBurstAfterDowntimeFiresPotionBrotherhoodAndPerfectBalance()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var gauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var partyWithBuffer = new PartyMemberSnapshot[]
        {
            new(1, 1, JobId.Monk, 100, 100_000, 100_000, 10_000, 10_000, false),
            new(2, 20, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        var dummyTarget = new[]
        {
            new EntitySnapshot(7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true)
        };

        // 1. 起手 5s 观测到金兰 + 团辅，锚定首轮爆发起点；65s 脱出爆发期。
        var openerFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 5_000, combatElapsedMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: dummyTarget,
            statuses: [new(1, AEAssist4.Jobs.Monk.MonkJobFacts.BrotherhoodStatus, 1, 18_000, 1), new(1, 141, 20, 18_000, 1)]) with
        {
            Party = partyWithBuffer
        };
        frozen.Update?.Invoke(openerFrame, lifecycleCtx);

        var midFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 65_000, combatElapsedMs: 65_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: dummyTarget) with
        {
            Party = partyWithBuffer
        };
        frozen.Update?.Invoke(midFrame, lifecycleCtx);

        // 2. 经过 35s 停手偏移至 155s（155_000 % 120_000 = 35_000 > 25_000）：金兰、爆发药与震脚均应正常触发。
        var shiftedBrotherhoodFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 155_000, combatElapsedMs: 155_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: dummyTarget,
            statuses: [new(1, 141, 20, 18_000, 1)]) with
        {
            Party = partyWithBuffer
        };
        frozen.Update?.Invoke(shiftedBrotherhoodFrame, lifecycleCtx);
        var brotherhoodDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](shiftedBrotherhoodFrame, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, brotherhoodDecision.Outcome);
        Assert.Equal("brotherhood", brotherhoodDecision.Intent.ActionKey.Value);

        var shiftedPotionFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 156_000, combatElapsedMs: 156_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: dummyTarget,
            statuses: [new(1, AEAssist4.Jobs.Monk.MonkJobFacts.BrotherhoodStatus, 1, 19_000, 1), new(1, RiddleOfFireStatus, 1, 19_000, 1), new(1, 141, 20, 17_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "potion" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "brotherhood" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 119_000 },
                "riddle-of-fire" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 59_000 },
                _ => s
            }) with
        {
            Party = partyWithBuffer
        };
        frozen.Update?.Invoke(shiftedPotionFrame, lifecycleCtx);
        var potionDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](shiftedPotionFrame with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, potionDecision.Outcome);
        Assert.Equal("potion", potionDecision.Intent.ActionKey.Value);

        var shiftedPbFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 157_000, combatElapsedMs: 157_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: dummyTarget,
            statuses:
            [
                new(1, AEAssist4.Jobs.Monk.MonkJobFacts.BrotherhoodStatus, 1, 18_000, 1),
                new(1, RiddleOfFireStatus, 1, 18_000, 1),
                new(1, SimulatedPotions.MedicatedStatusId, 1, 28_000, 1),
                new(1, 141, 20, 16_000, 1)
            ],
            actionOverride: s => s.ActionKey.Value switch
            {
                "potion" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 269_000 },
                "brotherhood" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 118_000 },
                "riddle-of-fire" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 58_000 },
                "riddle-of-wind" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 88_000 },
                _ => s
            }) with
        {
            Party = partyWithBuffer
        };
        frozen.Update?.Invoke(shiftedPbFrame, lifecycleCtx);
        var pbDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](shiftedPbFrame, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, pbDecision.Outcome);
        Assert.Equal("perfect-balance", pbDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void ThreeTargetAoeSpendsExistingOpoOpoFuryWithLeapingOpoInComboAndPerfectBalance()
    {
        var comboWorld = World(100, enemies: 3);
        comboWorld.PutOnRecast(PerfectBalanceId, 0);
        comboWorld.PutOnRecast(RiddleOfFireId, 0);
        comboWorld.PutOnRecast(BrotherhoodId, 0);
        comboWorld.PutOnRecast(RiddleOfWindId, 0);
        comboWorld.SetStatuses([new(comboWorld.Player.ObjectId, OpoOpoFormStatus, comboWorld.Player.ObjectId, 30_000, 1)]);
        comboWorld.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 1, 0, 0, 0)
        });

        var comboAttempts = Run(comboWorld, 9_000);
        var comboGcds = comboAttempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();
        Assert.Equal(
            new[] { LeapingOpoId, TwinSnakesId, DemolishId, ShadowOfTheDestroyerId },
            comboGcds.Take(4));

        var pbWorld = World(100, enemies: 3);
        pbWorld.PutOnRecast(RiddleOfFireId, 0);
        pbWorld.PutOnRecast(BrotherhoodId, 0);
        pbWorld.PutOnRecast(RiddleOfWindId, 0);
        pbWorld.SetStatuses([new(pbWorld.Player.ObjectId, PerfectBalanceStatus, pbWorld.Player.ObjectId, 20_000, 3)]);
        pbWorld.SetGauge(new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 1, 0, 0, 0)
        });

        var pbAttempts = Run(pbWorld, 5_000);
        var pbGcds = pbAttempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();
        Assert.Equal(new[] { LeapingOpoId, ShadowOfTheDestroyerId }, pbGcds.Take(2));
    }

    [Fact]
    public void ResidualOgcdPreBurstSingleChargeAndChakraHoldForRiddleOfFire()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var emptyGauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        frozen.Enter?.Invoke(lifecycleCtx);

        // 1. 单充能震脚在红莲极意前 2.5 GCD 预开窗内触发预开震脚（mnk.r2.ogcd.pb-preburst-1charge）。
        var preBurstPbFrame = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: true,
            nowMs: 56_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "perfect-balance" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 20_000, IsUnlocked = true, IsUsable = true, IsOffCooldown = true },
                "riddle-of-fire" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 3_500 },
                "brotherhood" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 64_000 },
                "riddle-of-wind" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 34_000 },
                _ => s
            });
        frozen.Update?.Invoke(preBurstPbFrame, lifecycleCtx);
        var pbDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](preBurstPbFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, pbDecision.Outcome);
        Assert.Equal("perfect-balance", pbDecision.Intent.ActionKey.Value);

        // 2. 当红莲极意已转好或满 5 斗气需倾泻时，预开震脚不抢占高优爆发或铁山靠。
        var yieldToChakraGauge = new MonkGauge(5, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var yieldToChakraFrame = BuildResolverFrame(frozen.ActionCatalog, yieldToChakraGauge, inCombat: true,
            nowMs: 56_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "perfect-balance" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 20_000, IsUnlocked = true, IsUsable = true, IsOffCooldown = true },
                "riddle-of-fire" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 3_500 },
                "brotherhood" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 64_000 },
                "riddle-of-wind" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 34_000 },
                _ => s
            });
        frozen.Update?.Invoke(yieldToChakraFrame, lifecycleCtx);
        var chakraDecision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](yieldToChakraFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, chakraDecision.Outcome);
        Assert.Equal("steel-peak", chakraDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void ResidualOgcdSuppressesPerfectBalanceRightBeforeTimelineDowntime()
    {
        var timeline = new TimelineSchedule(
            lengthMs: 150_000,
            segments: [new TimelineSegment(68_000, 75_000, TimelineWindowFlags.Untargetable)],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);
        var frozen = LoadFrozenRotation(new StaticTimeline(timeline));
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var emptyGauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);

        frozen.Enter?.Invoke(lifecycleCtx);
        var preDowntimeFrame = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: true,
            nowMs: 63_000, combatElapsedMs: 63_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, RiddleOfFireStatus, 1, 10_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "perfect-balance" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 1_000, IsUnlocked = true, IsUsable = true, IsOffCooldown = true },
                "riddle-of-fire" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 43_000 },
                "brotherhood" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 },
                "riddle-of-wind" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 20_000 },
                _ => s
            });
        frozen.Update?.Invoke(preDowntimeFrame, lifecycleCtx);

        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:monk-ogcd"](preDowntimeFrame, resolverCtx).Outcome);
    }

    [Fact]
    public void ResidualOgcdPreBurstStillAppliesWhenAoeDisabledInPack()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var emptyGauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        frozen.Enter?.Invoke(lifecycleCtx);

        var frame = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: true,
            nowMs: 56_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: BuildHostilePack(4, true),
            actionOverride: s => s.ActionKey.Value switch
            {
                "perfect-balance" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 20_000, IsUnlocked = true, IsUsable = true, IsOffCooldown = true },
                "riddle-of-fire" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 3_500 },
                "brotherhood" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 64_000 },
                "riddle-of-wind" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 34_000 },
                _ => s
            }) with { AoeDisabled = true };
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Ogcd:monk-ogcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("perfect-balance", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void SolarPerfectBalanceOrdersGeneratorsPreRofAndHighFurySpendersInRof()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:monk-gcd"];

        // 持有太阴命轮 + 魔猿功力=1 + 盗龙功力=0 + 猛豹功力=1，准备太阳震脚（3 异形）。
        var solarGauge = new MonkGauge(
            0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None,
            MonkNadi.Lunar, OpoOpoFury: 1, RaptorFury: 0, CoeurlFury: 1, BlitzRemainingMs: 0);

        // 1. 红莲前（预开震脚）：优先消耗无功力低威铺垫技（双掌打 420），将必暴猿舞连击（640.55）留进红莲。
        var preRofFrame = BuildResolverFrame(frozen.ActionCatalog, solarGauge, inCombat: true,
            nowMs: 56_000, combatElapsedMs: 56_000, canSubmitGcd: true, canSubmitOgcd: false,
            statuses: [new(1, PerfectBalanceStatus, 3, 20_000, 1)]);
        frozen.Update?.Invoke(preRofFrame, lifecycleCtx);
        var preRofDecision = gcd(preRofFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, preRofDecision.Outcome);
        Assert.Equal("twin-snakes", preRofDecision.Intent.ActionKey.Value);

        // 2. 红莲极意生效中：优先前置最高威魔猿功力技（连击/猿舞连击）。
        var inRofFrame = BuildResolverFrame(frozen.ActionCatalog, solarGauge, inCombat: true,
            nowMs: 60_000, combatElapsedMs: 60_000, canSubmitGcd: true, canSubmitOgcd: false,
            statuses: [new(1, PerfectBalanceStatus, 3, 20_000, 1), new(1, RiddleOfFireStatus, 1, 18_000, 1)]);
        frozen.Update?.Invoke(inRofFrame, lifecycleCtx);
        var inRofDecision = gcd(inRofFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, inRofDecision.Outcome);
        Assert.Equal("bootshine", inRofDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void BrotherhoodHighChakraPreemptsPerfectBalanceAndWorldHintsDowntimeBlocksTwoTargetPb()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:monk-ogcd"];

        // 1. 义结金兰期间斗气 >= 8 时，防溢出斗气技优先于震脚释放，防止 10 斗气溢出。
        var highChakraGauge = new MonkGauge(
            8, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None,
            MonkNadi.None, 0, 0, 0, 0);
        var highChakraFrame = BuildResolverFrame(frozen.ActionCatalog, highChakraGauge, inCombat: true,
            nowMs: 125_000, combatElapsedMs: 125_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, RiddleOfFireStatus, 1, 15_000, 1), new(1, AEAssist4.Jobs.Monk.MonkJobFacts.BrotherhoodStatus, 1, 15_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "perfect-balance" => s with { CurrentCharges = 2, MaximumCharges = 2, IsUnlocked = true, IsUsable = true, IsOffCooldown = true },
                "riddle-of-fire" or "brotherhood" or "riddle-of-wind" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 },
                _ => s
            });
        frozen.Update?.Invoke(highChakraFrame, lifecycleCtx);
        var chakraDecision = ogcd(highChakraFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, chakraDecision.Outcome);
        Assert.Equal("steel-peak", chakraDecision.Intent.ActionKey.Value);

        // 2. 双目标无时间轴场景收到 WorldHints 停手预告（<= 4 GCD）时，原生震脚守卫阻止误开震脚。
        var twoTargets = new[]
        {
            new EntitySnapshot(10, 10, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null),
            new EntitySnapshot(11, 11, CombatEntityCategory.Hostile, new Vector3(1f, 0f, 2f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null)
        };
        var emptyGauge = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var worldHintDtFrame = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: true,
            nowMs: 63_000, combatElapsedMs: 63_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: twoTargets,
            statuses: [new(1, RiddleOfFireStatus, 1, 15_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "perfect-balance" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 5_000, IsUnlocked = true, IsUsable = true, IsOffCooldown = true },
                "riddle-of-fire" or "brotherhood" or "riddle-of-wind" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 },
                _ => s
            }) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 5_000 }
        };
        frozen.Update?.Invoke(worldHintDtFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(worldHintDtFrame, resolverCtx).Outcome);
    }

    [Theory]
    [InlineData("auto", true, "dragon-kick")]
    [InlineData("auto", false, "dragon-kick")]
    [InlineData("yin-yang", true, "twin-snakes")]
    [InlineData("yin-yang", false, "dragon-kick")]
    [InlineData("yang-yin", true, "twin-snakes")]
    [InlineData("yang-yin", false, "twin-snakes")]
    [InlineData("double-yin", true, "dragon-kick")]
    [InlineData("double-yin", false, "dragon-kick")]
    [InlineData("double-yang", true, "twin-snakes")]
    [InlineData("double-yang", false, "twin-snakes")]
    [InlineData("bogus", true, "dragon-kick")]
    [InlineData("bogus", false, "dragon-kick")]
    public void OpenerBlitzSettingOverridesFirstChakraBuild(string option, bool lunarOpen, string expected)
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var gauge = new MonkGauge(0, MonkBeastChakra.OpoOpo, MonkBeastChakra.None, MonkBeastChakra.None,
            lunarOpen ? MonkNadi.Lunar : MonkNadi.None, 0, 0, 0, 0);
        PartyMemberSnapshot[] bardParty =
        [
            new(1, 1, JobId.Monk, 100, 100_000, 100_000, 10_000, 10_000, false),
            new(2, 20, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        ];

        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000,
            statuses: [new(1, PerfectBalanceStatus, 1, 18_000, 2)]) with
        {
            Party = bardParty
        };
        frozen.Update?.Invoke(frame, lifecycleCtx);
        var resolverCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["opener-blitz"] = SettingValue.FromOptionKey(option)
        });
        var decision = frozen.ResolverHandlers["Gcd:monk-gcd"](frame, resolverCtx);

        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal(expected, decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void OpenerBlitzSettingIgnoredBelowMasterfulBlitzLevel()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var gauge = new MonkGauge(0, MonkBeastChakra.OpoOpo, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000,
            statuses: [new(1, PerfectBalanceStatus, 1, 18_000, 2)]);
        frame = frame with { Player = frame.Player with { Level = 50 } };
        frozen.Update?.Invoke(frame, lifecycleCtx);
        var resolverCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["opener-blitz"] = SettingValue.FromOptionKey("yang-yin")
        });
        var decision = frozen.ResolverHandlers["Gcd:monk-gcd"](frame, resolverCtx);

        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("dragon-kick", decision.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData("yin-yang", new uint[] { ElixirBurstId, RisingPhoenixId, PhantomRushId })]
    [InlineData("yang-yin", new uint[] { RisingPhoenixId, ElixirBurstId, PhantomRushId })]
    [InlineData("double-yin", new uint[] { ElixirBurstId, ElixirBurstId, RisingPhoenixId, PhantomRushId })]
    [InlineData("double-yang", new uint[] { RisingPhoenixId, RisingPhoenixId, ElixirBurstId, PhantomRushId })]
    public void OpenerBlitzSettingBuildsRequestedOpeningNadiSequence(string option, uint[] expected)
    {
        var world = World(100);
        RunWithOpenerBlitz(world, 155_000, option);
        var blitzIds = new HashSet<uint> { ElixirBurstId, RisingPhoenixId, PhantomRushId };
        var blitzCasts = world.UseLog
            .Where(c => blitzIds.Contains(c.ActionId))
            .OrderBy(c => c.AtMs)
            .ToArray();
        var observed = blitzCasts
            .Select(c => c.ActionId)
            .Take(expected.Length)
            .ToArray();

        Assert.True(expected.SequenceEqual(observed),
            $"{option}: expected [{string.Join(", ", expected)}], actual [{string.Join(", ", blitzCasts.Select(c => $"{c.ActionId}@{c.AtMs}"))}]");
    }

    private static DecisionTraceEntry[] CaptureTraces(FrozenRotation frozen)
    {
        var panel = Assert.IsAssignableFrom<PriorityDebugPanelBase>(
            Assert.Single(frozen.StandalonePanels, p => p is PriorityDebugPanelBase));
        var populate = typeof(PriorityDebugPanelBase).GetMethod(
            "PopulateSnapshot",
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            [typeof(IAcrPanelContext), typeof(PriorityDebugSnapshot)],
            modifiers: null);
        Assert.NotNull(populate);
        var snapshot = new PriorityDebugSnapshot(24);
        populate.Invoke(panel, [new TestEchoPanelContext(), snapshot]);
        return snapshot.Traces.ToArray();
    }

    private sealed class TestEchoPanelContext : IAcrPanelContext
    {
        public bool IsPoppedOut => false;
        public string Resolve(string textId) => textId;
        public string Resolve(string textId, params object?[] args) => string.Format(textId, args);
    }

    private static FrozenRotation LoadFrozenRotation(ICombatTimeline? timeline = null)
    {
        var assemblyPath = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, "MonkAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        if (timeline is not null && package is ICombatRoutinePackageHost packageHost)
            packageHost.Start(new TestHostAbilities(timeline));
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private sealed class TestHostAbilities(ICombatTimeline timeline) : ICombatRoutineHostAbilities
    {
        public ICombatRoutineHostServices Services { get; } = new HostServices(timeline);
        public IChatCommandHost Commands { get; } = new NoopCommands();
        public IInterPluginHost Ipc { get; } = new NoopIpc();
        public IGameChatHost Chat { get; } = new NoopChat();
        public IGameLogHost Log { get; } = new NoopLog();

        private sealed class HostServices(ICombatTimeline timeline) : ICombatRoutineHostServices
        {
            public T? Get<T>() where T : class => typeof(T) == typeof(ICombatTimeline) ? timeline as T : null;
            public object? Get(Type serviceType) => serviceType == typeof(ICombatTimeline) ? timeline : null;
        }

        private sealed class NoopCommands : IChatCommandHost
        {
            public ChatCommandRegistration Register(string command, ChatCommandHandler handler) => new NoopRegistration(command);
            public void Unregister(string command) { }

            private sealed class NoopRegistration(string command) : ChatCommandRegistration
            {
                public override string Command => command;
                public override void Dispose() { }
            }
        }

        private sealed class NoopIpc : IInterPluginHost
        {
            public IpcSubscription Subscribe(string channel, IpcMessageHandler handler) => new NoopSubscription(channel);
            public void Unsubscribe(IpcSubscription subscription) { }
            public void Send(string channel, string message) { }

            private sealed class NoopSubscription(string channel) : IpcSubscription
            {
                public override string Channel => channel;
                public override void Dispose() { }
            }
        }

        private sealed class NoopChat : IGameChatHost
        {
            public void Print(string message) { }
            public void ShowError(string message) { }
            public void ShowToast(string message) { }
        }

        private sealed class NoopLog : IGameLogHost
        {
            public void Debug(string message) { }
            public void Info(string message) { }
            public void Warning(string message) { }
            public void Error(string message) { }
        }
    }

    private static EntitySnapshot[] BuildHostilePack(int count, bool inCombat, uint hp = 100_000, uint maxHp = 100_000) =>
        Enumerable.Range(0, count).Select(i => new EntitySnapshot(
            (ulong)(7 + i), (uint)(1 + i), CombatEntityCategory.Hostile, new Vector3(2f, 0f, i - 1), 0.5f, 0f,
            false, false, null, null, true, true, false, inCombat, hp, maxHp, 0, 0, null, IsDummy: false)).ToArray();

    private static CombatFrame BuildResolverFrame(
        ActionCatalog catalog,
        MonkGauge gauge,
        bool inCombat,
        long nowMs = 5_000,
        StatusSnapshot[]? statuses = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = false,
        bool targetInCombat = true,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
        DutyState dutyState = DutyState.InProgress,
        bool isDungeon = false,
        bool inBossBattle = false,
        EntitySnapshot[]? entities = null,
        long? combatElapsedMs = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        var resolvedEntities = entities ??
        [
            new EntitySnapshot(
                7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, targetInCombat, 100_000, 100_000, 0, 0, null)
        ];
        var targetId = resolvedEntities.Length > 0 ? resolvedEntities[0].ObjectId : (ulong?)null;
        harness.Player = new PlayerSnapshot(
            1, JobId.Monk, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: targetId);
        harness.CurrentTarget = targetId is { } tid ? new CurrentTargetSnapshot(tid) : default;
        harness.Gauge = new(JobGaugeKind.Monk, 1, null) { Monk = gauge };
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? (combatElapsedMs ?? nowMs) : null, null, 1, 1,
            dutyState, 1, false, !isDungeon, false, 100)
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

        if (actionOverride is not null)
        {
            var overridden = captured.ActionStates.ToArray();
            for (var i = 0; i < overridden.Length; i++)
                overridden[i] = actionOverride(overridden[i]);
            captured = captured with { ActionStates = overridden };
        }

        return captured with
        {
            AutoTrueNorthEnabled = true,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 1_940,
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
                OgcdQueueOpen: canSubmitOgcd,
                CanSubmitOgcd: canSubmitOgcd,
                SecondHalfOpen: false,
                ClosedForCycle: false)
        };
    }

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
        public bool AutoTrueNorthEnabled => inner.AutoTrueNorthEnabled;
        public bool BurstDisabled => inner.BurstDisabled;
        public bool AoeDisabled => inner.AoeDisabled;
        public bool IsProactiveAttack => ((ICombatFrame)inner).IsProactiveAttack;
    }

    private sealed class StaticTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState { get; set; }
        public TimelineDowntimeForecast DowntimeForecast { get; set; }
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }
}
