using AEAssist4.Jobs;
using System.Numerics;
using System.Reflection;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs.WhiteMage;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过真实包加载和宿主调度验证白魔从选招到提交的行为。</summary>
[Collection("CoreLogger Dalamud sink")]
public sealed class WhiteMageCombatRunTests
{
    private const ulong Enemy = 10;
    private const ulong FirstAlly = 20;

    [Theory]
    [InlineData(1, 119u, 0u)]
    [InlineData(46, 127u, 132u)]
    [InlineData(72, 16533u, 16532u)]
    [InlineData(100, 25859u, 16532u)]
    public void LevelSyncUsesNativeRanksAndKeepsDotOnEnemy(byte level, uint filler, uint dot)
    {
        var run = Run(World(level), 15_000);
        Assert.True(run.Any(a => a.ActualId == filler && a.TargetObjectId == Enemy),
            string.Join(", ", run.Select(a => $"{a.ActualId}@{a.SubmittedAtMs}:{a.TargetObjectId}")));
        if (dot != 0)
            Assert.Single(run, a => a.ActualId == dot && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void HolyWeighsNearbyEnemiesAndUsesSelfAsCenter()
    {
        var world = World();
        world.SetEntities([Self(), Hostile(Enemy, 3), Hostile(Enemy + 1, 5), Hostile(Enemy + 2, -5), Hostile(Enemy + 3, 23)]);
        world.SetEnemyList([Enemy, Enemy + 1, Enemy + 2, Enemy + 3]);
        var run = Run(world, 1800);
        Assert.Contains(run, a => a.ActualId == 25860u && a.TargetObjectId == world.Player.ObjectId);
        Assert.True(world.TotalPotency >= 450);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void HolyUsesTheSameDamageThresholdWithoutACurrentTarget(int enemyCount, bool expected)
    {
        var world = World();
        var enemies = Enumerable.Range(0, enemyCount).Select(index => Hostile(Enemy + (ulong)index, 3 + index)).ToArray();
        world.SetCurrentTarget(null);
        world.SetEntities([Self(), .. enemies]);
        world.SetEnemyList([]);

        var run = Run(world, 1800);

        Assert.Equal(expected, run.Any(attempt => attempt.ActualId == 25860u));
        Assert.Null(world.CurrentTargetObjectId);
    }

    [Theory]
    [InlineData(25, 140u)]
    [InlineData(26, 16531u)]
    public void EmergencyHealingOnlyInReachDoesNotChangeHostileTarget(byte hp, uint expected)
    {
        var near = Ally(FirstAlly, 2, hp, 13);
        var far = Ally(FirstAlly + 1, 3, 1, 40);
        var world = World(60, near, far);
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(1, 0, 1000) });
        var run = Run(world, 1200);
        Assert.Equal(expected, run.First(a => a.TargetObjectId == near.ObjectId).ActualId);
        Assert.DoesNotContain(run, a => a.TargetObjectId == far.ObjectId);
        Assert.Equal(Enemy, world.CurrentTargetObjectId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GroupHealUsesLiliesAndDispelTargetsTheActualDebuff(bool aoeEnabled)
    {
        var first = Ally(FirstAlly, 2, 63, 4);
        var world = World(100, first, Ally(FirstAlly + 1, 3, 62, 5), Ally(FirstAlly + 2, 4, 62, 6));
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(1, 0, 20_000) });
        world.SetStatuses([new StatusSnapshot(first.ObjectId, 999, Enemy, 15_000, 1) { CanDispel = true }]);
        var run = Run(world, 6000, aoeEnabled: aoeEnabled);
        Assert.Contains(run, a => a.ActualId == 7568u && a.TargetObjectId == first.ObjectId);
        Assert.Contains(run, a => a.ActualId == 16534u && a.TargetObjectId == world.Player.ObjectId);
        Assert.False(world.TryGetStatus(999, (uint)first.ObjectId, out _));
    }

    [Fact]
    public void DisablingFrameworkAoeHoldsWhiteMageAreaDamageEvenWithFullResources()
    {
        var world = World();
        world.SetEntities([Self(), Hostile(Enemy, 3), Hostile(Enemy + 1, 4), Hostile(Enemy + 2, 5)]);
        world.SetEnemyList([Enemy, Enemy + 1, Enemy + 2]);
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(3, 3, 20_000) });
        world.SetStatuses([new(world.Player.ObjectId, WhiteMageJobFacts.SacredSightStatus, world.Player.ObjectId, 12_000, 3)]);

        var attempts = Run(world, 12_000, aoeEnabled: false);

        Assert.DoesNotContain(attempts, a => a.ActualId is 139 or 25860);
        Assert.Contains(attempts, a => a.ActualId == 16535 && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == 3571);
        Assert.Contains(attempts, a => a.ActualId == 37009 && a.TargetObjectId == Enemy);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void AllyMitigationUsesTheHostSettingIndependentlyOfHealing(bool mitigate, bool heal)
    {
        var tank = Ally(FirstAlly, 2, 50, 5);
        var run = Run(World(100, tank), 3_500, mitigate, heal);
        var protection = run.Where(a => a.ActualId is 25861u or 7432u).ToArray();
        var recovery = run.Where(a => a.ActualId is 135u or 3570u or 16531u).ToArray();
        Assert.Equal(mitigate, protection.Length != 0);
        Assert.Equal(heal, recovery.Length != 0);
        Assert.All(protection.Concat(recovery), a => Assert.Equal(tank.ObjectId, a.TargetObjectId));
    }

    [Theory]
    [InlineData(0u, 55, true)]
    [InlineData(HealerStatusQuery.DarkKnightLivingDeadStatus, 55, true)]
    [InlineData(HealerStatusQuery.DarkKnightWalkingDeadStatus, 55, true)]
    [InlineData(HealerStatusQuery.DarkKnightWalkingDeadStatus, 56, false)]
    public void AllyMitigationProtectsLowestEligibleTankDespiteLowerHpPartyMembers(uint drkStatus, byte tankHp, bool expected)
    {
        var tank = Ally(FirstAlly, 2, tankHp, 5);
        var dps = Ally(FirstAlly + 1, 3, 35, 4) with { JobId = JobId.Monk, Role = JobRole.MeleeDps };
        var drk = Ally(FirstAlly + 2, 4, 15, 6) with { JobId = JobId.DarkKnight };
        var world = drkStatus == 0 ? World(100, tank, dps) : World(100, tank, dps, drk);
        if (drkStatus != 0)
            world.SetStatuses([new(drk.ObjectId, drkStatus, drk.ObjectId, 8_000, 1)]);

        var run = Run(world, 3_500, mitigate: true, heal: false);
        var protection = run.Where(a => a.ActualId is 25861u or 7432u).ToArray();
        Assert.Equal(expected, protection.Length != 0);
        Assert.All(protection, a => Assert.Equal(tank.ObjectId, a.TargetObjectId));
    }

    [Theory]
    [InlineData(DamageMarkerKind.MultiHitStack, true, 25862u, "liturgy-of-the-bell")]
    [InlineData(DamageMarkerKind.Stack, true, 25862u, "asylum")]
    [InlineData(DamageMarkerKind.Stack, false, 25862u, "plenary-indulgence")]
    [InlineData(DamageMarkerKind.Stack, true, 25862u, "plenary-indulgence", false)]
    [InlineData(DamageMarkerKind.Stack, true, 25862u, "asylum", true, true)]
    [InlineData(DamageMarkerKind.None, true, 25862u, "liturgy-of-the-bell", true, true)]
    [InlineData(DamageMarkerKind.Spread, true, 25862u, "plenary-indulgence")]
    [InlineData(DamageMarkerKind.None, true, 25862u, "plenary-indulgence")]
    [InlineData(DamageMarkerKind.MultiHitStack, false, 25862u, "plenary-indulgence")]
    [InlineData(DamageMarkerKind.MultiHitStack, true, 28509u, "plenary-indulgence")]
    public void MitigationPreplacesGroundHealByMarkerOrFallsBackToPartyMitigation(
        DamageMarkerKind kind, bool heal, uint resolvedBell, string expected,
        bool asylumReady = true, bool multiHit = false)
    {
        var ally = Ally(FirstAlly, 2, 100, 5);
        InRotation(World(100, ally), mitigate: true, heal, (_, combat, rotation) =>
        {
            var entries = rotation.ActionCatalog.Entries.Where(entry => entry.CanonicalId is 3569 or 25862 or 7433);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.WhiteMage, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Party = new[] { ally },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId == 25862 ? resolvedBell : entry.CanonicalId,
                    IsUnlocked = true, IsUsable = entry.CanonicalId != 3569 || asylumReady
                }).ToArray()
            };
            var request = new MitigationRequest(0, 0, 2_500)
            {
                MarkerKind = kind, MarkerTargetObjectId = ally.ObjectId, IsMultiHit = multiHit
            };
            var action = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, request, combat.Snapshot.Epoch));
            Assert.Equal(expected, action.ActionKey.Value);
            var groundHeal = expected is "asylum" or "liturgy-of-the-bell";
            Assert.Equal(groundHeal ? ActionTarget.ForLocation(ally.PositionYalms!.Value) : ActionTarget.Self, action.Target);
            if (groundHeal)
            {
                var onSelf = request with { MarkerTargetObjectId = frame.Player.ObjectId };
                var placed = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, onSelf, combat.Snapshot.Epoch));
                Assert.Equal(expected, placed.ActionKey.Value);
                Assert.Equal(ActionTarget.ForLocation(Vector3.Zero), placed.Target);
            }
            return true;
        });
    }

    [Theory]
    [InlineData(100, 2_500, true)]
    [InlineData(100, 1_100, false)]
    [InlineData(90, 2_500, false)]
    public void MultiHitStackWithBellOnCooldownUsesTemperanceThenCaressAtFullHp(
        byte level, long leadMs, bool preparation)
    {
        InRotation(World(level), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var frame = StackMitigationFrame(rotation, level);
            var request = new MitigationRequest(0, 0, frame.Header.SampledAtMs + leadMs)
            {
                MarkerKind = DamageMarkerKind.MultiHitStack, MarkerTargetObjectId = 1
            };
            var epoch = combat.Snapshot.Epoch;
            var first = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, request, epoch));
            Assert.Equal("temperance", first.ActionKey.Value);
            Assert.Equal(preparation, first.IsPreparation);
            frame = frame with { ExecutionHistory = TemperanceHistory(first.ActionKey) };

            // 节制已生效但神爱抚还没解锁或状态尚未下发，不重复交减伤。
            frame = frame with
            {
                Header = new(1_200, 1, 1),
                Statuses = new[] { new StatusSnapshot(1, WhiteMageJobFacts.TemperanceStatus, 1, 19_500, 1) }
            };
            Assert.Null(rotation.ResolveMitigation(frame, request, epoch));
            if (level < 100)
                return true;

            frame = frame with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, WhiteMageJobFacts.TemperanceStatus, 1, 19_000, 1),
                    new StatusSnapshot(1, WhiteMageJobFacts.DivineGraceStatus, 1, 29_000, 1)
                }
            };
            if (preparation)
            {
                var second = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, request, epoch));
                Assert.Equal("divine-caress", second.ActionKey.Value);
                Assert.Equal(ActionTarget.Self, second.Target);
                Assert.False(second.IsPreparation);
            }
            else
            {
                // 标记已经过期，仍能依据执行记录补上神爱抚。
                var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
                var next = rotation.Resolve(frame with { Header = new(2_600, 1, 1) }, ogcd, epoch);
                Assert.Equal(ResolverOutcome.Execute, next.Outcome);
                Assert.Equal("divine-caress", next.Intent.ActionKey.Value);
                var expired = rotation.Resolve(frame with { Header = new(8_000, 1, 1) }, ogcd, epoch);
                Assert.NotEqual(ResolverOutcome.Execute, expired.Outcome);
            }
            return true;
        });
    }

    private static ExecutionHistory TemperanceHistory(ActionCatalogKey key) =>
        new(new[] { default(ExecutionHistoryEntry) with
        {
            Sequence = 1, ActorObjectId = 1, ActionKey = key, ActualId = 16536,
            OccurredAtMs = 500, State = ExecutionHistoryState.Confirmed
        } });

    [Fact]
    public void RaidwideTemperanceHoldsGcdUntilCaressEvenWithoutWeaveSpace()
    {
        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var frame = StackMitigationFrame(rotation, 100);
            var epoch = combat.Snapshot.Epoch;
            var always = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Always).Key;
            var request = new MitigationRequest(0, 45292, 12_000) { Severity = TimelineEventSeverity.High };
            var first = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, request, epoch));
            Assert.Equal("temperance", first.ActionKey.Value);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, always, epoch).Outcome);
            frame = frame with
            {
                Header = new(950, 1, 1), ExecutionHistory = TemperanceHistory(first.ActionKey),
                ExecutionWindow = default(ExecutionWindow) with { CanSubmitGcd = true, GcdRemainingMs = 413 }
            };
            Assert.Equal(ResolverOutcome.StopForFrame, rotation.Resolve(frame, always, epoch).Outcome);
            frame = frame with
            {
                Header = new(1_370, 1, 1),
                ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = 0, OgcdQueueOpen = true }
            };
            Assert.Equal(ResolverOutcome.StopForFrame, rotation.Resolve(frame, always, epoch).Outcome);
            frame = frame with { Statuses = new[] { new StatusSnapshot(1, WhiteMageJobFacts.DivineGraceStatus, 1, 29_000, 1) } };
            var next = rotation.Resolve(frame, always, epoch);
            Assert.Equal(ResolverOutcome.Execute, next.Outcome);
            Assert.Equal("divine-caress", next.Intent.ActionKey.Value);
            Assert.True(next.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame with { Header = new(3_100, 1, 1) }, always, epoch).Outcome);
            var firstEntry = frame.ExecutionHistory.Entries.Span[0];
            var second = firstEntry with { Sequence = 2, ActionKey = next.Intent.ActionKey, ActualId = 37011, OccurredAtMs = 1_370 };
            frame = frame with { ExecutionHistory = new(new[] { firstEntry, second }) };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, always, epoch).Outcome);
            return true;
        });
    }

    [Fact]
    public void CaressInFlightPassesThroughAlwaysLaneAndRetriesIfRejected()
    {
        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var epoch = combat.Snapshot.Epoch;
            var always = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Always).Key;
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var temperanceKey = new ActionCatalogKey("temperance");
            var caressKey = new ActionCatalogKey("divine-caress");

            var temperanceEntry = default(ExecutionHistoryEntry) with
            {
                Sequence = 1,
                ActorObjectId = 1,
                ActionKey = temperanceKey,
                ActualId = 16536,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Confirmed
            };
            var caressSubmitted = temperanceEntry with
            {
                Sequence = 2,
                ActionKey = caressKey,
                ActualId = 37011,
                OccurredAtMs = 1_370,
                State = ExecutionHistoryState.Submitted
            };

            // 神爱抚处于在途 Submitted 防抖期（即使当下无 oGCD 窗）也必须放行，不得返回 StopForFrame 锁死白魔全链路。
            var stackBase = StackMitigationFrame(rotation, 100);
            var inFlightFrame = stackBase with
            {
                Header = new(1_450, 1, 1),
                Player = stackBase.Player with { CurrentMp = 10_000, MaxMp = 10_000, CurrentTargetObjectId = Enemy },
                CurrentTarget = new(Enemy),
                Entities = new[] { Self().Snapshot, Hostile(Enemy, 3, dummy: true).Snapshot },
                Statuses = new[] { new StatusSnapshot(1, WhiteMageJobFacts.DivineGraceStatus, 1, 29_000, 1) },
                ExecutionWindow = default(ExecutionWindow) with { CanSubmitGcd = true, GcdRemainingMs = 0 },
                ActionStates = BuildLevel100States(rotation.ActionCatalog),
                ExecutionHistory = new(new[] { temperanceEntry, caressSubmitted })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(inFlightFrame, always, epoch).Outcome);
            var gcdDecision = rotation.Resolve(inFlightFrame, gcd, epoch);
            Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
            Assert.Equal("aero", gcdDecision.Intent.ActionKey.Value);

            // 若神爱抚随后被拒绝且节制仍在窗口内，Always 链路恢复接管并重新提交神爱抚。
            var caressRejected = caressSubmitted with
            {
                Sequence = 3,
                OccurredAtMs = 1_500,
                State = ExecutionHistoryState.Rejected
            };
            var retryFrame = inFlightFrame with
            {
                Header = new(1_520, 1, 1),
                ExecutionWindow = default(ExecutionWindow) with { RemainingWeaveCapacity = 2, CanSubmitOgcd = true },
                ExecutionHistory = new(new[] { temperanceEntry, caressSubmitted, caressRejected })
            };
            var retryDecision = rotation.Resolve(retryFrame, always, epoch);
            Assert.Equal(ResolverOutcome.Execute, retryDecision.Outcome);
            Assert.Equal(caressKey, retryDecision.Intent.ActionKey);
            return true;
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DelayCaressWaitsForGroupDamageEvenWhenEnabledAfterTemperance(bool enableAfterTemperance)
    {
        InRotation(World(), mitigate: true, heal: true, (host, combat, rotation) =>
        {
            void EnableDelay()
            {
                var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
                Assert.True(ui.SetSetting("delay_caress", SettingValue.FromBool(true)));
                ui.PublishFrame();
                host.MockFramework.TriggerFrame();
            }

            if (!enableAfterTemperance)
                EnableDelay();
            var frame = StackMitigationFrame(rotation, 100);
            var request = new MitigationRequest(0, 0, 3_000) { MarkerKind = DamageMarkerKind.MultiHitStack };
            var first = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, request, combat.Snapshot.Epoch));
            Assert.Equal("temperance", first.ActionKey.Value);
            Assert.Equal(enableAfterTemperance, first.IsPreparation);
            frame = frame with { ExecutionHistory = TemperanceHistory(first.ActionKey) };

            if (enableAfterTemperance)
                EnableDelay();
            var epoch = combat.Snapshot.Epoch;
            frame = frame with
            {
                Header = new(1_200, 1, 1),
                Statuses = new[]
                {
                    new StatusSnapshot(1, WhiteMageJobFacts.TemperanceStatus, 1, 19_000, 1),
                    new StatusSnapshot(1, WhiteMageJobFacts.DivineGraceStatus, 1, 29_000, 1)
                }
            };
            Assert.Null(rotation.ResolveMitigation(frame, request, epoch));
            var always = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Always).Key;
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, always, epoch).Outcome);
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            Assert.NotEqual(ResolverOutcome.Execute, rotation.Resolve(frame, ogcd, epoch).Outcome);
            frame = frame with
            {
                Header = new(3_100, 1, 1),
                Party = new[] { Ally(FirstAlly, 2, 80, 4), Ally(FirstAlly + 1, 3, 78, 5), Ally(FirstAlly + 2, 4, 81, 6) }
            };
            Assert.NotEqual(ResolverOutcome.Execute, rotation.Resolve(frame, ogcd, epoch).Outcome);
            frame = frame with
            {
                Header = new(3_500, 1, 1),
                Party = new[] { Ally(FirstAlly, 2, 80, 4), Ally(FirstAlly + 1, 3, 78, 5), Ally(FirstAlly + 2, 4, 80, 6) }
            };
            var next = rotation.Resolve(frame, ogcd, epoch);
            Assert.Equal(ResolverOutcome.Execute, next.Outcome);
            Assert.Equal("divine-caress", next.Intent.ActionKey.Value);
            return true;
        });
    }

    [Theory]
    [InlineData(DamageMarkerKind.MultiHitStack, true, true, "liturgy-of-the-bell")]
    [InlineData(DamageMarkerKind.MultiHitStack, false, false, "plenary-indulgence")]
    [InlineData(DamageMarkerKind.Stack, false, true, "asylum")]
    [InlineData(DamageMarkerKind.None, false, true, "plenary-indulgence")]
    public void OnlyMultiHitStackWithBellOnCooldownPromotesTemperance(
        DamageMarkerKind kind, bool bellReady, bool temperanceReady, string expected)
    {
        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var frame = StackMitigationFrame(rotation, 100, bellReady, temperanceReady);
            var request = new MitigationRequest(0, 0, 3_000)
            {
                MarkerKind = kind, MarkerTargetObjectId = 1, IsMultiHit = kind == DamageMarkerKind.None
            };
            var action = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, request, combat.Snapshot.Epoch));
            Assert.Equal(expected, action.ActionKey.Value);
            Assert.False(action.IsPreparation);
            return true;
        });
    }

    [Theory]
    [InlineData(9002u, 3_100, true, false)]  // 同一波，庇护所放在远处，只有冷却可见。
    [InlineData(0u, 3_400, true, false)]     // 纯标记的落点与时间轴有少量偏差。
    [InlineData(9001u, 3_100, true, true)]   // 同时落地的另一技能。
    [InlineData(9002u, 4_100, true, true)]   // 相同技能的下一波。
    [InlineData(9002u, 3_100, false, true)]  // 上一窗口的庇护所未成功施放。
    public void StackAsylumOnlySuppressesBellForTheSameConfirmedHit(
        uint markerAction, int timelineImpactMs, bool placed, bool expectBell)
    {
        InRotation(World(100), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var frame = StackMitigationFrame(rotation, 100, bellReady: true);
            var request = new MitigationRequest(0, markerAction, 3_600)
                { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = 1, IsMultiHit = markerAction != 0 };
            var epoch = combat.Snapshot.Epoch;
            var first = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, request, epoch));
            Assert.Equal("asylum", first.ActionKey.Value);
            var nextFrame = frame with
            {
                Header = new(1_500, 1, 1),
                Encounter = frame.Encounter with { CombatElapsedMs = 1_000 },
                ActionStates = frame.ActionStates.ToArray().Select(a => placed && a.CanonicalId == 3569
                    ? a with { IsUsable = false, CooldownRemainingMs = 89_000 } : a).ToArray()
            };
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var next = rotation.Resolve(nextFrame, ogcd, epoch);
            Assert.Equal(expectBell, next.Outcome == ResolverOutcome.Execute && next.Intent.ActionKey.Value == "liturgy-of-the-bell");
            return true;
        }, MultiHitTimeline(timelineImpactMs));
    }

    [Fact]
    public void PreviewDoesNotReserveBellForIncomingStack()
    {
        InRotation(World(100), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var frame = StackMitigationFrame(rotation, 100, bellReady: true);
            var epoch = combat.Snapshot.Epoch;
            var queued = frame with
            {
                ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = 400 },
                CurrentTarget = new CurrentTargetSnapshot(10),
                Entities = new[] { default(EntitySnapshot) with { ObjectId = 10, IsHostile = true, IsTargetable = true, IsDead = false } }
            };
            Assert.Equal(OutlookInvocationOutcome.NoPlan, rotation.InvokeOutlook(queued, epoch).Outcome);
            var nextFrame = frame with
            {
                Header = new(1_500, 1, 1),
                Statuses = new[] { new StatusSnapshot(1, WhiteMageJobFacts.BellStatus, 1, 19_000, 5) }
            };
            var request = new MitigationRequest(0, 9002u, 3_600)
                { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = 1 };
            var next = rotation.ResolveMitigation(nextFrame, request, epoch);
            Assert.Equal("asylum", Assert.IsType<MitigationAction>(next).ActionKey.Value);
            return true;
        }, MultiHitTimeline(3_100));
    }

    [Theory]
    [InlineData(9002u, true)]
    [InlineData(9001u, false)]
    public void EarlierTimelineBellOnlyCoversItsOwnStack(uint markerAction, bool covered)
    {
        InRotation(World(100), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var frame = StackMitigationFrame(rotation, 100, bellReady: true);
            var epoch = combat.Snapshot.Epoch;
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var first = rotation.Resolve(frame, ogcd, epoch);
            Assert.Equal(ResolverOutcome.Execute, first.Outcome);
            Assert.Equal("liturgy-of-the-bell", first.Intent.ActionKey.Value);

            var nextFrame = frame with
            {
                Header = new(1_500, 1, 1),
                Statuses = new[] { new StatusSnapshot(1, WhiteMageJobFacts.BellStatus, 1, 19_000, 5) }
            };
            var request = new MitigationRequest(0, markerAction, 3_600)
                { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = 1 };
            var next = rotation.ResolveMitigation(nextFrame, request, epoch);
            if (covered)
                Assert.Null(next);
            else
                Assert.Equal("asylum", Assert.IsType<MitigationAction>(next).ActionKey.Value);
            return true;
        }, MultiHitTimeline(3_100));
    }

    private static StaticCombatTimeline MultiHitTimeline(int impactMs) =>
        new(new TimelineSchedule(60_000, [], [], [], [],
            [new TimelineEncounterEvent("mh", 100, 9002, "Hit", impactMs - 100, impactMs,
                TimelineEncounterEventKind.MultiHit, TimelineDamageType.Magical, TimelineEventSeverity.High)]));

    private static CombatFrame PlenaryFrame(IRotationCallbackHost rotation, bool temperanceCooling = true)
    {
        var frame = StackMitigationFrame(rotation, 100, bellReady: false, temperanceReady: false);
        var spells = rotation.ActionCatalog.Entries.Where(e => e.CanonicalId is 16534 or 131 or 133 or 124)
            .Select(e => default(ActionStateSnapshot) with
            {
                ActionKey = e.Key, Availability = Availability.Available, CanonicalId = e.CanonicalId,
                ResolvedId = e.CanonicalId == 133 ? 37010u : e.CanonicalId, IsUnlocked = true, IsUsable = true,
                CastTimeMs = e.CanonicalId == 16534 ? 0 : 2_000
            });
        return frame with
        {
            Party = PlenaryParty(100, 100, 100),
            ActionStates = frame.ActionStates.ToArray().Select(s => s.CanonicalId == 16536 && temperanceCooling
                ? s with { CooldownRemainingMs = 45_000 } : s).Concat(spells).ToArray()
        };
    }

    private static PartyMemberSnapshot[] PlenaryParty(uint hp1, uint hp2, uint hp3, bool spread = false) =>
        [Ally(20, 2, hp1, 3), Ally(21, 3, hp2, spread ? -16 : 5), Ally(22, 4, hp3, spread ? 16 : 6)];

    [Theory]
    [InlineData(true, "afflatus-rapture")]
    [InlineData(false, "cure-iii")]
    public void OrdinaryPlenaryPrioritizesTriggeringSpellsAndDefersReactiveAsylum(bool lily, string expected)
    {
        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var epoch = combat.Snapshot.Epoch;
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var frame = PlenaryFrame(rotation) with
            {
                Party = PlenaryParty(78, 79, 80),
                JobGauge = new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new((byte)(lily ? 1 : 0), 0, 15_000) },
                Statuses = new[] { new StatusSnapshot(1, WhiteMageJobFacts.ConfessionStatus, 1, 8_000, 1) }
            };
            Assert.NotEqual(ResolverOutcome.Execute, rotation.Resolve(frame, ogcd, epoch).Outcome);
            frame = frame with { Header = new(1_000, 1, 1) };
            var heal = rotation.Resolve(frame, gcd, epoch);
            Assert.Equal(expected, heal.Intent.ActionKey.Value);
            Assert.NotEqual(ResolverOutcome.Execute, rotation.Resolve(frame, ogcd, epoch).Outcome);

            var confirmed = default(ExecutionHistoryEntry) with
            {
                Sequence = 1, ActorObjectId = 1, ActionKey = heal.Intent.ActionKey,
                OccurredAtMs = 3_000, State = ExecutionHistoryState.Confirmed
            };
            frame = frame with { Header = new(3_300, 1, 1), ExecutionHistory = new(new[] { confirmed }) };
            Assert.NotEqual(ResolverOutcome.Execute, rotation.Resolve(frame, ogcd, epoch).Outcome);
            Assert.NotEqual(ResolverOutcome.Execute, rotation.Resolve(frame, gcd, epoch).Outcome);

            var stack = new MitigationRequest(0, 0, 5_000) { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = 1 };
            Assert.Equal("asylum", Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, stack, epoch)).ActionKey.Value);
            frame = frame with { Header = new(9_000, 1, 1), Statuses = Array.Empty<StatusSnapshot>() };
            Assert.Equal("asylum", rotation.Resolve(frame, ogcd, epoch).Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void StackPlenaryWaitsForDamageAndRearmsAfterConfirmedHeal()
    {
        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var epoch = combat.Snapshot.Epoch;
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var frame = PlenaryFrame(rotation) with
            {
                JobGauge = new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(2, 0, 5_000) }
            };
            var request = new MitigationRequest(0, 0, 3_000) { MarkerKind = DamageMarkerKind.MultiHitStack };
            var first = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, request, epoch));
            Assert.Equal("plenary-indulgence", first.ActionKey.Value);
            Assert.False(first.IsPreparation);

            frame = frame with
            {
                Header = new(1_000, 1, 1),
                Statuses = new[] { new StatusSnapshot(1, WhiteMageJobFacts.ConfessionStatus, 1, 9_500, 1) }
            };
            Assert.Null(rotation.ResolveMitigation(frame, request, epoch));
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, gcd, epoch).Outcome);
            frame = frame with { Header = new(3_050, 1, 1), Party = PlenaryParty(89, 87, 100) };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, gcd, epoch).Outcome);
            frame = frame with { Header = new(3_100, 1, 1), Party = PlenaryParty(89, 87, 88) };
            var heal = rotation.Resolve(frame, gcd, epoch);
            Assert.Equal("afflatus-rapture", heal.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, heal.Intent.Target);

            var confirmed = default(ExecutionHistoryEntry) with
            {
                Sequence = 1, ActorObjectId = 1, ActionKey = heal.Intent.ActionKey,
                OccurredAtMs = 3_200, State = ExecutionHistoryState.Confirmed
            };
            frame = frame with { Header = new(3_300, 1, 1), ExecutionHistory = new(new[] { confirmed }) };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, gcd, epoch).Outcome);
            frame = frame with { Header = new(5_800, 1, 1), Party = PlenaryParty(74, 73, 72) };
            Assert.Equal("afflatus-rapture", rotation.Resolve(frame, gcd, epoch).Intent.ActionKey.Value);
            return true;
        });
    }

    [Theory]
    [InlineData(false, false, false, 6_000, "cure-iii")]
    [InlineData(true, false, false, 6_000, "medica-ii")]
    [InlineData(true, true, false, 6_000, "medica")]
    [InlineData(true, false, true, 6_000, null)]
    [InlineData(false, false, false, 1_000, null)]
    public void StackPlenaryWithoutLiliesChecksCoverageHotMovementAndCastTime(
        bool spread, bool hot, bool moving, long remaining, string? expected)
    {
        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var epoch = combat.Snapshot.Epoch;
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var frame = PlenaryFrame(rotation);
            var request = new MitigationRequest(0, 0, 3_000) { MarkerKind = DamageMarkerKind.MultiHitStack };
            Assert.NotNull(rotation.ResolveMitigation(frame, request, epoch));
            var statuses = new List<StatusSnapshot> { new(1, WhiteMageJobFacts.ConfessionStatus, 1, remaining, 1) };
            if (hot)
                statuses.Add(new(1, WhiteMageJobFacts.MedicaIIIStatus, 1, 10_000, 1));
            frame = frame with
            {
                Header = new(3_100, 1, 1), Player = frame.Player with { IsMoving = moving },
                Statuses = statuses.ToArray(), Party = PlenaryParty(90, 89, 90, spread)
            };
            var result = rotation.Resolve(frame, gcd, epoch);
            if (expected == null)
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            else
                Assert.Equal(expected, result.Intent.ActionKey.Value);
            return true;
        });
    }

    // 告解必须覆盖真正出手前的等待和读条；GCD 与动画锁同时倒数，不重复扣除。
    [Theory]
    [InlineData(0, 0, 2_100, false, 0, "cure-iii")]
    [InlineData(490, 0, 2_100, false, 0, null)]
    [InlineData(490, 400, 2_700, false, 0, "cure-iii")]
    [InlineData(0, 420, 2_450, false, 0, null)]
    [InlineData(490, 0, 500, true, 0, null)]
    [InlineData(490, 0, 650, true, 0, "afflatus-rapture")]
    [InlineData(490, 0, 650, false, 1_000, "cure-iii")]
    [InlineData(490, 0, 650, false, 300, null)]
    [InlineData(490, 0, 350, false, 1_000, null)]
    public void StackPlenaryBudgetsQueueAndAnimationLockBeforeCasting(
        int gcdMs, int lockMs, int remaining, bool lily, int swiftcastMs, string? expected)
    {
        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var epoch = combat.Snapshot.Epoch;
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var frame = PlenaryFrame(rotation);
            var request = new MitigationRequest(0, 0, 3_000) { MarkerKind = DamageMarkerKind.MultiHitStack };
            Assert.NotNull(rotation.ResolveMitigation(frame, request, epoch));
            var window = new CombatScheduler().CalculateWindow(new ExecutionHostState(8_100, 1, gcdMs, 2_500, lockMs, false));
            Assert.True(window.CanSubmitGcd);
            var statuses = new List<StatusSnapshot> { new(1, WhiteMageJobFacts.ConfessionStatus, 1, remaining, 1) };
            if (swiftcastMs > 0)
                statuses.Add(new(1, WhiteMageJobFacts.SwiftcastStatus, 1, swiftcastMs, 1));
            frame = frame with
            {
                Header = new(8_100, 1, 1), ExecutionWindow = window, Statuses = statuses.ToArray(),
                JobGauge = new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new((byte)(lily ? 1 : 0), 0, 5_000) },
                Party = PlenaryParty(90, 89, 90)
            };
            var result = rotation.Resolve(frame, gcd, epoch);
            if (expected is null)
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            else
                Assert.Equal(expected, result.Intent.ActionKey.Value);
            return true;
        });
    }

    [Theory]
    [InlineData(DamageMarkerKind.MultiHitStack, false, true, 1)]
    [InlineData(DamageMarkerKind.MultiHitStack, true, false, 1)]
    [InlineData(DamageMarkerKind.MultiHitStack, true, true, 2)]
    [InlineData(DamageMarkerKind.MultiHitStack, true, true, 0)]
    [InlineData(DamageMarkerKind.None, true, true, 1)]
    public void StackPlenaryRequiresBothCooldownsAutoHealAndOwnStatus(
        DamageMarkerKind marker, bool cooling, bool autoHeal, ulong source)
    {
        InRotation(World(), mitigate: true, heal: autoHeal, (_, combat, rotation) =>
        {
            var epoch = combat.Snapshot.Epoch;
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var frame = PlenaryFrame(rotation, cooling);
            var request = new MitigationRequest(0, 0, 3_000) { MarkerKind = marker, IsMultiHit = true };
            Assert.Equal("plenary-indulgence", Assert.IsType<MitigationAction>(
                rotation.ResolveMitigation(frame, request, epoch)).ActionKey.Value);
            frame = frame with
            {
                Header = new(3_100, 1, 1), Party = PlenaryParty(85, 85, 85),
                Statuses = source == 0 ? Array.Empty<StatusSnapshot>()
                    : new[] { new StatusSnapshot(1, WhiteMageJobFacts.ConfessionStatus, source, 7_000, 1) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, gcd, epoch).Outcome);
            return true;
        });
    }

    private static CombatFrame StackMitigationFrame(IRotationCallbackHost rotation, byte level,
        bool bellReady = false, bool temperanceReady = true) => default(CombatFrame) with
    {
        Header = new(500, 1, 1),
        AutoMitigationEnabled = true,
        Encounter = default(EncounterSnapshot) with { InCombat = true },
        Player = default(PlayerSnapshot) with
        {
            JobId = JobId.WhiteMage, IsDead = false, ObjectId = 1, Level = level, PositionYalms = Vector3.Zero,
            HitboxRadiusYalms = 0.5f, CurrentHp = 100, MaxHp = 100
        },
        ExecutionWindow = default(ExecutionWindow) with { RemainingWeaveCapacity = 2, CanSubmitOgcd = true },
        ActionStates = rotation.ActionCatalog.Entries.Where(e => e.CanonicalId is 3569 or 25862 or 7433 or 16536 or 37011)
            .Select(e => default(ActionStateSnapshot) with
            {
                ActionKey = e.Key, Availability = Availability.Available, CanonicalId = e.CanonicalId,
                ResolvedId = e.CanonicalId, IsUnlocked = e.CanonicalId != 37011 || level >= 100,
                IsUsable = e.CanonicalId switch { 25862 => bellReady, 16536 => temperanceReady, _ => true },
                CooldownRemainingMs = e.CanonicalId == 25862 && !bellReady ? 60_000 : 0
            }).ToArray()
    };

    [Fact]
    public void TimelinePreMitigatesTankBusterAndBellPrePlacesAndDetonatesNearExpiry()
    {
        var tank = Ally(FirstAlly, 2, 100, 4);
        var timeline = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [
                new TimelineEncounterEvent("tb-1", 1_000, 9001, "Buster", 2_500, 3_500,
                    TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High),
                new TimelineEncounterEvent("mh-1", 1_200, 9002, "MultiHit", 3_000, 4_200,
                    TimelineEncounterEventKind.MultiHit, TimelineDamageType.Magical, TimelineEventSeverity.High)
            ]);
        var world = World(100, tank);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 0 });
        var run = Run(world, 3_800, mitigate: true, heal: true, timeline: new StaticCombatTimeline(timeline));

        Assert.Contains(run, a => a.ActualId == 25861u && a.TargetObjectId == tank.ObjectId);
        Assert.Contains(run, a => a.ActualId == 25862u);

        InRotation(World(100, Ally(FirstAlly, 2, 70, 4), Ally(FirstAlly + 1, 3, 70, 5), Ally(FirstAlly + 2, 4, 72, 6)),
            mitigate: true, heal: true, (_, combat, rotation) =>
            {
                var bellEntry = rotation.ActionCatalog.Entries.Single(e => e.CanonicalId == 25862u);
                var allies = new[]
                {
                    Ally(FirstAlly, 2, 70, 4),
                    Ally(FirstAlly + 1, 3, 70, 5),
                    Ally(FirstAlly + 2, 4, 72, 6)
                };
                var frame = default(CombatFrame) with
                {
                    Header = new(500, 1, 1),
                    Player = new PlayerSnapshot(1, JobId.WhiteMage, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000, false, false, null, null, false, true, Enemy) { HitboxRadiusYalms = 0.5f },
                    Party = allies,
                    Entities = new[] { Self().Snapshot, PartyEntity(allies[0]).Snapshot, PartyEntity(allies[1]).Snapshot, PartyEntity(allies[2]).Snapshot },
                    Statuses = new[] { new StatusSnapshot(1, WhiteMageJobFacts.BellStatus, 1, 2_000, 2) },
                    ActionStates = new[]
                    {
                        default(ActionStateSnapshot) with
                        {
                            ActionKey = bellEntry.Key,
                            Availability = Availability.Available,
                            CanonicalId = bellEntry.CanonicalId,
                            ResolvedId = 28509u,
                            IsUnlocked = true,
                            IsUsable = true,
                            IsOffCooldown = true
                        }
                    },
                    ExecutionWindow = new ExecutionWindow(0, 2500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
                };

                var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
                var ogcdDecision = rotation.Resolve(frame, ogcdKey, combat.Snapshot.Epoch);
                Assert.Equal(ResolverOutcome.Execute, ogcdDecision.Outcome);
                Assert.Equal("liturgy-of-the-bell", ogcdDecision.Intent.ActionKey.Value);
                Assert.Equal(ActionTarget.Self, ogcdDecision.Intent.Target);

                var cmdResult = rotation.InvokeNamedCommand(frame, "mit.party.liturgy", combat.Snapshot.Epoch);
                Assert.Equal(NamedCommandOutcome.Execute, cmdResult.Outcome);
                Assert.Equal("liturgy-of-the-bell", cmdResult.Intent.ActionKey.Value);
                return true;
            });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RaisePreparesWithThinAirAndSwiftcastAndSkipsPendingRevive(bool inCombat)
    {
        var pending = Ally(FirstAlly, 2, 0, 5) with { Role = JobRole.Healer };
        var tank = Ally(FirstAlly + 1, 3, 0, 6) with { Role = JobRole.Tank };
        var alive = Ally(FirstAlly + 2, 4, 100, 6);
        var world = World(100, pending, tank, alive);
        world.SetPlayer(world.Player with { CurrentMp = 0 });
        world.SetEncounter(world.Encounter with { InCombat = inCombat });
        if (!inCombat)
            world.SetCurrentTarget(null);
        world.SetStatuses([new(pending.ObjectId, 148, alive.ObjectId, 30_000, 1)]);
        var run = Run(world, 10_000);
        var recovery = run.Where(a => a.ActualId is 7430u or 7561u or 125u).ToArray();
        Assert.Equal(new[] { 7430u, 7561u, 125u }, recovery.Select(a => a.ActualId));
        Assert.All(recovery, attempt => Assert.Equal("host.action", attempt.Source));
        Assert.Equal(tank.ObjectId, recovery[^1].TargetObjectId);
        Assert.True(world.TryGetStatus(148, (uint)tank.ObjectId, out _));
    }

    [Theory]
    [InlineData(true, 1, 3)]
    [InlineData(false, 0, 0)]
    public void FrameworkBurstControlsPresenceOfMindAndItsSacredSightStacks(bool burstEnabled, int presenceUses, int glareIvUses)
    {
        var run = Run(World(), 19_000, burstEnabled: burstEnabled);
        Assert.Equal(presenceUses, run.Count(a => a.ActualId == 136u));
        Assert.Equal(glareIvUses, run.Count(a => a.ActualId == 37009u));
        Assert.Contains(run, a => a.ActualId == 3571u);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(60, true)]
    public void WhiteMageUsesLucidDreamingOnlyThroughTheFrameworkThreshold(int threshold, bool expected)
    {
        var world = World();
        world.SetPlayer(world.Player with { CurrentMp = 5000 });
        var lucid = Run(world, 5000, lucidThreshold: threshold).Where(a => a.ActualId == 7562);

        if (!expected)
            Assert.Empty(lucid);
        else
            Assert.Equal("host.action.lucid-dreaming", Assert.Single(lucid).ActionKey.Value);
    }

    [Fact]
    public void LiliesChargeOnlyInCombatAndThreeHealsEnableMisery()
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = false });
        world.Advance(21_000);
        Assert.Equal(new WhiteMageGauge(0, 0, 20_000), Gauge(world));
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.Advance(60_000);
        Assert.Equal(new WhiteMageGauge(3, 0, 0), Gauge(world));

        for (var i = 1; i <= 3; i++)
        {
            Assert.True(world.TryUseAction(16531, Framework.MemApi.NativeActionKind.Action,
                Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
            Assert.Equal(i, Gauge(world).BloodLily);
            world.Advance(2500);
        }
        Assert.Equal(0, Gauge(world).Lily);
        var run = Run(world, 2000);
        Assert.Contains(run, a => a.ActualId == 16535u && a.TargetObjectId == Enemy);
        Assert.Equal(0, Gauge(world).BloodLily);
    }

    [Fact]
    public void SimulatedGaugeIsIsolatedAndVisibleToTimelineAndProbe()
    {
        var first = World();
        var second = World();
        first.Advance(21_000);
        Assert.Equal(0, Gauge(second).Lily);
        Assert.True(first.TryReadGauge(out var payload));
        var client = JobCatalog.For(JobId.WhiteMage)!.Client;
        Assert.True(client.TryReadTimelineField(payload, "lilyRemainingMs", out var remaining));
        Assert.Equal(19_000, remaining);
        Assert.False(client.TryReadTimelineField(default, "lilyRemainingMs", out _));

        var sink = new ProbeSink();
        client.CreateProbeTracker().Observe(new() { Trigger = Jobs.JobProbeTrigger.Frame, HasGauge = true, Gauge = payload }, sink);
        Assert.Contains("gauge=WhiteMage:lily=1,bloodLily=0,lilyRemainingMs=19000", Assert.Single(sink.Rows));
    }

    [Fact]
    public void LongFightMaintainsMpWithLucidDreamingAndAssize()
    {
        var world = World();
        world.SetPlayer(world.Player with { CurrentMp = 6_000 });

        var run = Run(world, 90_000, lucidThreshold: 70);

        // 90 秒长战应触发至少 2 次醒梦（60s CD）和至少 2 次法令（40s CD），并持续稳定输出不空蓝。
        Assert.True(run.Count(a => a.ActualId == 7562u) >= 2, "expected Lucid Dreaming to trigger repeatedly in a 90s fight");
        Assert.True(run.Count(a => a.ActualId == 3571u) >= 2, "expected Assize to restore MP repeatedly in a 90s fight");
        Assert.True(run.Count(a => a.ActualId == 25859u) >= 20, "expected sustained Glare III casts throughout the fight");
        Assert.True(world.Player.CurrentMp > 0, $"expected positive MP after sustained fight, got {world.Player.CurrentMp}");
    }

    [Fact]
    public void LowMpRaiseUsesThinAirForFreeCastAndLucidDreamingRecoversMp()
    {
        var deadTank = Ally(FirstAlly, 2, 0, 5) with { Role = JobRole.Tank };
        var world = World(100, deadTank);
        world.SetPlayer(world.Player with { CurrentMp = 1_000 });

        var run = Run(world, 15_000, lucidThreshold: 70);

        // 蓝量不足 2400 时，必须先开无中生有（7430）+ 即刻咏唱（7561）免费拉人（125），并开启醒梦（7562）持续回蓝。
        var raiseSequence = run.Where(a => a.ActualId is 7430u or 7561u or 125u).Select(a => a.ActualId).ToArray();
        Assert.Equal([7430u, 7561u, 125u], raiseSequence);
        Assert.Contains(run, a => a.ActualId == 7562u);
        Assert.True(world.Player.CurrentMp > 1_000, $"expected Lucid Dreaming to recover MP above 1000, got {world.Player.CurrentMp}");
    }

    [Theory]
    [InlineData(100, 16534u)]
    [InlineData(74, 16531u)]
    public void MovingSkipsCastTimeFillerAndSpendsInstantLilySpell(byte level, uint expectedLilySpell)
    {
        var world = World(level);
        world.SetPlayer(world.Player with { IsMoving = true });
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(1, 0, 10_000) });
        // 目标已有充足的天辉 DoT，移动期间不读条闪耀/神圣，转而用瞬发百合（狂喜/慰藉）续血百合。
        world.SetStatuses([new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, world.Player.ObjectId, 20_000, 1)]);

        var run = Run(world, 2_500);

        Assert.DoesNotContain(run, a => a.ActualId is 16533u or 25859u or 139u or 25860u);
        Assert.Contains(run, a => a.ActualId == expectedLilySpell);
    }

    [Theory]
    [InlineData(100, true, true, 3, 0, 1)]
    [InlineData(74, true, false, 3, 0, 1)]
    [InlineData(100, false, true, 3, 2, 1)]
    [InlineData(100, true, true, 2, 1, 0)]
    [InlineData(74, true, false, 1, 0, 0)]
    [InlineData(100, false, true, 2, 0, 0)]
    [InlineData(100, false, true, 3, 3, 0)]
    [InlineData(100, true, false, 3, 3, 1)]
    public void MovingLilyOffOnlySpendsAtCapWithBloodLilySpace(
        byte level, bool hasTarget, bool aoeEnabled, byte lily, byte bloodLily, int expectedSpent)
    {
        var world = World(level);
        world.SetPlayer(world.Player with { IsMoving = true });
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(lily, bloodLily, 15_000) });
        world.SetStatuses([new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, world.Player.ObjectId, 20_000, 1)]);
        if (!hasTarget)
        {
            world.SetCurrentTarget(null);
            world.SetEntities([Self()]);
            world.SetEnemyList([]);
        }

        // 跨过多个 GCD，验证满花消耗一朵后会保留剩下两朵。
        var run = Run(world, 6_000, aoeEnabled: aoeEnabled, movingLily: false);

        Assert.Equal(expectedSpent, run.Count(a => a.ActualId is 16531u or 16534u));
        Assert.Equal(lily - expectedSpent, Gauge(world).Lily);
    }

    [Theory]
    [InlineData(false, 0, 16531u)]
    [InlineData(false, 3, 16531u)]
    [InlineData(true, 0, 16534u)]
    [InlineData(true, 3, 16534u)]
    public void MovingLilyOffStillHealsInjuredAllies(bool group, byte blood, uint expectedSpell)
    {
        var world = group
            ? World(100, Ally(FirstAlly, 2, 63, 4), Ally(FirstAlly + 1, 3, 62, 5), Ally(FirstAlly + 2, 4, 62, 6))
            : World(100, Ally(FirstAlly, 2, 35, 5));
        world.SetPlayer(world.Player with { IsMoving = true });
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(1, blood, 20_000) });

        var run = Run(world, 2_500, movingLily: false);

        var target = group ? world.Player.ObjectId : FirstAlly;
        Assert.Contains(run, a => a.ActualId == expectedSpell && a.TargetObjectId == target);
    }

    [Theory]
    [InlineData(false, 2500, true)]
    [InlineData(false, 2501, false)]
    [InlineData(true, 2500, true)]
    [InlineData(true, 2501, false)]
    public void DisabledLilySpendingStillProtectsTheLastGcdBeforeCap(bool moving, long remaining, bool spend)
    {
        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var frame = BuildWhiteMageResolveFrame(rotation.ActionCatalog, moving, [],
                [Hostile(Enemy, 3).Snapshot], [new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 20_000, 1)],
                new WhiteMageGauge(2, 0, remaining), true, false);
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var result = rotation.Resolve(frame, gcd, combat.Snapshot.Epoch);
            Assert.Equal(spend, result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey == WhiteMageActions.Rapture.Key);
            return true;
        }, movingLily: false, buildBloodLily: false);
    }

    [Theory]
    [InlineData(15, 0, "cure-ii")]
    [InlineData(50, 0, "cure-ii")]
    [InlineData(51, 0, "stone")]
    [InlineData(15, 1, "afflatus-solace")]
    [InlineData(25, 1, "afflatus-solace")]
    [InlineData(35, 1, "afflatus-solace")]
    [InlineData(36, 1, "stone")]
    [InlineData(50, 1, "stone")]
    public void SingleTargetGcdHealingHonorsSeparateHpThresholds(byte hp, byte lilies, string expected)
    {
        var ally = Ally(FirstAlly, 2, hp, 4);
        InRotation(World(100, ally), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var frame = BuildWhiteMageResolveFrame(rotation.ActionCatalog, false, [ally],
                [Hostile(Enemy, 3).Snapshot], [new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 20_000, 1)],
                new WhiteMageGauge(lilies, 0, 15_000), canSubmitGcd: true, canSubmitOgcd: false);
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var result = rotation.Resolve(frame, gcd, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, result.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(expected == "stone" ? Enemy : ally.ObjectId), result.Intent.Target);
            return true;
        }, buildBloodLily: false);
    }

    [Theory]
    [InlineData(51, 0, 50, "cure-ii")]
    [InlineData(51, 0, 51, "stone")]
    [InlineData(100, 1, 25, "cure-ii")]
    [InlineData(100, 1, 26, "stone")]
    public void CureIIThresholdDependsOnLilyStockWhenSolaceUnavailable(byte level, byte lilies, byte hp, string expected)
    {
        var ally = Ally(FirstAlly, 2, hp, 4);
        InRotation(World(level, ally), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var frame = BuildWhiteMageResolveFrame(rotation.ActionCatalog, false, [ally],
                [Hostile(Enemy, 3).Snapshot], [], new WhiteMageGauge(lilies, 0, 15_000), true, false,
                new() { ["afflatus-solace"] = 10_000, ["aero"] = 10_000 });
            frame = frame with { Player = frame.Player with { Level = level } };
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            Assert.Equal(expected, rotation.Resolve(frame, gcd, combat.Snapshot.Epoch).Intent.ActionKey.Value);
            return true;
        }, buildBloodLily: false);
    }

    [Theory]
    [InlineData(50, true)]
    [InlineData(51, false)]
    [InlineData(55, false)]
    public void MovingRegenFallbackStopsAboveFiftyPercent(byte hp, bool expected)
    {
        var ally = Ally(FirstAlly, 2, hp, 4);
        InRotation(World(100, ally), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var frame = BuildWhiteMageResolveFrame(rotation.ActionCatalog, true, [ally],
                [Hostile(Enemy, 3).Snapshot], [], new WhiteMageGauge(0, 0, 15_000), true, false);
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var result = rotation.Resolve(frame, gcd, combat.Snapshot.Epoch);
            Assert.Equal(expected, result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey == WhiteMageActions.Regen.Key);
            return true;
        });
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void CastRestrictionsUseMovingLilyEvenWhenStationary(bool hold, bool enabled)
    {
        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var frame = BuildWhiteMageResolveFrame(rotation.ActionCatalog, false, [],
                [Hostile(Enemy, 3).Snapshot], [new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 20_000, 1)],
                new WhiteMageGauge(1, 0, 15_000), true, false);
            frame = hold ? frame with { HoldCasts = true }
                : frame with { WorldHints = frame.WorldHints with { MaxCastTimeMs = 0 } };
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var result = rotation.Resolve(frame, gcd, combat.Snapshot.Epoch);
            Assert.Equal(enabled, result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey == WhiteMageActions.Rapture.Key);
            return true;
        }, movingLily: enabled, buildBloodLily: !enabled);
    }

    [Theory]
    [InlineData(55)]
    [InlineData(56)]
    public void EsunaPrecedesRegularGroupHealingAtEitherSideOfSupportThreshold(byte hp)
    {
        var allies = new[] { Ally(FirstAlly, 2, hp, 4), Ally(FirstAlly + 1, 3, 60, 5), Ally(FirstAlly + 2, 4, 60, 6) };
        var world = World(100, allies);
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(1, 0, 15_000) });
        world.SetStatuses([new StatusSnapshot(FirstAlly, 999, Enemy, 15_000, 1) { CanDispel = true }]);
        var run = Run(world, 6_000);
        var firstGcd = run.First(a => a.Lane == ActionLane.Gcd);
        Assert.Equal(7568u, firstGcd.ActualId);
        Assert.Equal("host.action.esuna", firstGcd.ActionKey.Value);
        Assert.Equal(FirstAlly, firstGcd.TargetObjectId);
    }

    [Fact]
    public void CriticalBenedictionPrecedesGroupAbilitiesAndCastTimeHealing()
    {
        var allies = new[] { Ally(FirstAlly, 2, 14, 4), Ally(FirstAlly + 1, 3, 60, 5), Ally(FirstAlly + 2, 4, 60, 6) };
        InRotation(World(100, allies), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var frame = BuildWhiteMageResolveFrame(rotation.ActionCatalog, false, allies,
                [Hostile(Enemy, 3).Snapshot], [], new WhiteMageGauge(0, 0, 15_000), true, true);
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, gcd, combat.Snapshot.Epoch).Outcome);
            var rescue = rotation.Resolve(frame, ogcd, combat.Snapshot.Epoch);
            Assert.Equal("benediction", rescue.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly), rescue.Intent.Target);
            return true;
        });
    }

    [Fact]
    public void MovingWithoutLiliesRefreshesDiaEarlyInsteadOfCastingGlare()
    {
        var world = World();
        world.SetPlayer(world.Player with { IsMoving = true });
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 0, 19_000) });
        // 天辉剩余 6000ms（大于常态 2400ms，但在移动续 DoT 窗口 7500ms 内），移动时应切瞬发天辉而非卡死读条。
        world.SetStatuses([new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, world.Player.ObjectId, 6_000, 1)]);

        var run = Run(world, 2_000);

        Assert.DoesNotContain(run, a => a.ActualId == 25859u);
        Assert.Contains(run, a => a.ActualId == 16532u && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void MovingEmergencyHealFallsBackToInstantRegenWhenNoLilyIsAvailable()
    {
        var hurt = Ally(FirstAlly, 2, 30, 5);
        var world = World(100, hurt);
        world.SetPlayer(world.Player with { IsMoving = true });
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 0, 19_000) });

        var run = Run(world, 2_000);

        // 移动且无百合时无法读条救疗/治疗，应退化为瞬发再生（137）急救，且不读条救疗（135）/治疗（120）。
        Assert.DoesNotContain(run, a => a.ActualId is 135u or 120u);
        Assert.Contains(run, a => a.ActualId == 137u && a.TargetObjectId == hurt.ObjectId);
    }

    [Fact]
    public void MovingRaiseUsesSwiftcastAndPrioritizesHealerOverTankAndDps()
    {
        var deadDps = Ally(FirstAlly, 2, 0, 5) with { Role = JobRole.MeleeDps };
        var deadTank = Ally(FirstAlly + 1, 3, 0, 6) with { Role = JobRole.Tank };
        var deadHealer = Ally(FirstAlly + 2, 4, 0, 7) with { Role = JobRole.Healer };
        var world = World(100, deadDps, deadTank, deadHealer);
        world.SetPlayer(world.Player with { IsMoving = true });

        var run = Run(world, 6_000);

        var swiftcast = Assert.Single(run, a => a.ActualId == 7561u);
        var raise = Assert.Single(run, a => a.ActualId == 125u);
        Assert.True(swiftcast.SubmittedAtMs <= raise.SubmittedAtMs);
        Assert.Equal(deadHealer.ObjectId, raise.TargetObjectId);
        Assert.True(world.TryGetStatus(WhiteMageJobFacts.RaisePendingStatus, (uint)deadHealer.ObjectId, out _));
    }

    [Fact]
    public void CriticalLivingAllyDelaysSwiftcastRaiseUntilEmergencyHealIsHandled()
    {
        var deadTank = Ally(FirstAlly, 2, 0, 5) with { Role = JobRole.Tank };
        var criticalAlly = Ally(FirstAlly + 1, 3, 20, 6) with { Role = JobRole.MeleeDps };
        var world = World(100, deadTank, criticalAlly);

        var run = Run(world, 1_500);

        // 存在血线低于 35% 的存活队友时，必须先救急治疗（天赐/慰藉/救疗），不得在队友垂危时抢先拉人。
        Assert.DoesNotContain(run, a => a.ActualId == 125u);
        Assert.Contains(run, a => a.ActualId is 140u or 3570u or 16531u or 135u && a.TargetObjectId == criticalAlly.ObjectId);
    }

    [Fact]
    public void MultipleInjuredAlliesReceiveGroupHealingBeforeSingleTargetHealing()
    {
        var moderate = Ally(FirstAlly, 2, 48, 4);
        var critical = Ally(FirstAlly + 1, 3, 28, 5);
        var injured = Ally(FirstAlly + 2, 4, 32, 6);
        var world = World(100, moderate, critical, injured);
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(1, 0, 10_000) });

        var run = Run(world, 1_500);

        var first = run.First(a => a.ActualId is 16534u or 3571u or 140u or 3570u or 16531u or 135u);
        Assert.True(first.ActualId is 16534u or 3571u);
    }

    [Theory]
    [InlineData(true, true, "assize")]
    [InlineData(true, false, "afflatus-rapture")]
    [InlineData(false, true, "tetragrammaton")]
    [InlineData(false, false, "afflatus-solace")]
    public void GroupPriorityIsCombatOnlyForBothHealingLanes(bool combatActive, bool ability, string expected)
    {
        var allies = new[] { Ally(FirstAlly, 2, 30, 4), Ally(FirstAlly + 1, 3, 55, 5), Ally(FirstAlly + 2, 4, 60, 6) };
        InRotation(World(100, allies), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var frame = BuildWhiteMageResolveFrame(rotation.ActionCatalog, false, allies,
                [Hostile(Enemy, 3).Snapshot], [], new WhiteMageGauge(1, 0, 15_000), !ability, ability);
            frame = frame with { Encounter = frame.Encounter with { InCombat = combatActive } };
            var lane = ability ? ResolverLane.Ogcd : ResolverLane.Gcd;
            var key = rotation.ResolverRegistrations.Single(r => r.Lane == lane && (ability || r.Key == "Gcd:white-mage-gcd")).Key;
            var result = rotation.Resolve(frame, key, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, result.Intent.ActionKey.Value);
            return true;
        });
    }

    [Theory]
    [InlineData(14, 60, 0, false, "benediction")]
    [InlineData(25, 60, 1, false, "benediction")]
    [InlineData(26, 60, 1, true, "afflatus-rapture")]
    [InlineData(40, 75, 1, false, "stone")]
    public void OnlyEmergencyBenedictionDelaysReadyGcd(byte lowest, byte hp, byte lilies, bool weaveOpen, string expected)
    {
        var allies = new[] { Ally(FirstAlly, 2, lowest, 4), Ally(FirstAlly + 1, 3, hp, 5), Ally(FirstAlly + 2, 4, hp, 6) };
        InRotation(World(100, allies), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var frame = BuildWhiteMageResolveFrame(rotation.ActionCatalog, false, allies,
                [Hostile(Enemy, 3).Snapshot], [new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 20_000, 1)],
                new WhiteMageGauge(lilies, 0, 15_000), true, weaveOpen,
                weaveOpen ? new() { ["assize"] = 10_000, ["asylum"] = 10_000 } : null);
            frame = frame with { ExecutionWindow = frame.ExecutionWindow with { OgcdQueueOpen = true } };
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var result = rotation.Resolve(frame, gcd, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, result.Intent.ActionKey.Value);
            Assert.Equal(expected == "benediction", result.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
            return true;
        }, buildBloodLily: false);
    }

    [Fact]
    public void ClusteredModeratePartyDamageUsesCureIIIWhenLiliesAreEmptyAndHotIsActive()
    {
        var allyA = Ally(FirstAlly, 2, 55, 4);
        var allyB = Ally(FirstAlly + 1, 3, 58, 5);
        var allyC = Ally(FirstAlly + 2, 4, 60, 6);
        var world = World(100, allyA, allyB, allyC);
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 0, 19_000) });
        // 已有医养持续恢复且无百合，3 名非危急队友聚集在愈疗 10m 范围内时，应选择愈疗（131）。
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, WhiteMageJobFacts.MedicaIIIStatus, world.Player.ObjectId, 12_000, 1)]);

        var run = Run(world, 2_500);

        Assert.Contains(run, a => a.ActualId == 131u);
    }

    [Fact]
    public void PoolsMiseryForUpcomingRaidBuffWhenPartyBufferIsPresentAndCastsWhenActive()
    {
        var bard = new PartyMemberSnapshot(2, FirstAlly, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(4, 0, 0),
            Role = JobRole.RangedDps
        };
        var world = World(100, bard);
        world.SetPlayer(world.Player with { CurrentMp = 10_000 });
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 3, 20_000) });
        world.SetStatuses([new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, world.Player.ObjectId, 25_000, 1)]);

        // 开场 0..5s 处于 5s 爆发前摇期，有诗人在队且蓝量充足，苦难应憋住打闪耀；一旦进入 5s 神速/团辅期立即打出。
        var run = InRotation(world, false, true, (host, combat, _) =>
        {
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 8_000; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        });

        var misery = Assert.Single(run, a => a.ActualId == 16535u);
        Assert.True(misery.SubmittedAtMs >= 4_500, $"Expected Misery to pool for 5s opener burst, fired at {misery.SubmittedAtMs}ms.");
    }

    [Fact]
    public void ReadyPresenceOutsideDistantTimelineWindowDoesNotLockMisery()
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 3, 20_000) });
        var timeline = new TimelineSchedule(120_000, [], [], [],
            [new TimelineBurstWindow(50_000, 70_000, TimelineBurstMode.Allowed)]);
        world.SetSchedule(new FightSchedule(timeline));

        var run = Run(world, 2_000, timeline: new StaticCombatTimeline(timeline));

        Assert.Contains(run, a => a.ActualId == 16535u && a.TargetObjectId == Enemy);
        Assert.DoesNotContain(run, a => a.ActualId == 136u);
    }

    [Fact]
    public void CappedLiliesDoNotReplaceGlareWhenMiseryCannotFitBeforeFightEnd()
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(3, 0, 0) });
        var timeline = new TimelineSchedule(4_000, [], [], [], []);
        world.SetSchedule(new FightSchedule(timeline));

        var run = Run(world, 2_000, burstEnabled: false, timeline: new StaticCombatTimeline(timeline));

        Assert.Contains(run, a => a.ActualId == 25859u);
        Assert.DoesNotContain(run, a => a.ActualId is 16534u or 16531u);
    }

    [Fact]
    public void TimelineFightEndSkipsDotAndDumpsMiseryImmediately()
    {
        var bard = new PartyMemberSnapshot(2, FirstAlly, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(4, 0, 0),
            Role = JobRole.RangedDps
        };
        var world = World(100, bard);
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 3, 20_000) });
        var timeline = new TimelineSchedule(
            8_000,
            [],
            [],
            [],
            [new TimelineBurstWindow(12_000, 30_000, TimelineBurstMode.Allowed)]);
        world.SetSchedule(new FightSchedule(timeline));

        var run = Run(world, 3_500, timeline: new StaticCombatTimeline(timeline));

        Assert.DoesNotContain(run, a => a.ActualId == 16532u);
        Assert.Contains(run, a => a.ActualId == 16535u && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void TimelineBurstWindowsGatePresenceOfMindAndDotBlacklistSkipsDot()
    {
        var world = World();
        var timeline = new TimelineSchedule(
            30_000,
            [],
            [new TimelineDotBlacklistEntry((uint)Enemy, "blacklisted")],
            [],
            [new TimelineBurstWindow(10_000, 25_000, TimelineBurstMode.Allowed)]);
        world.SetSchedule(new FightSchedule(timeline));

        var run = Run(world, 15_000, timeline: new StaticCombatTimeline(timeline));

        Assert.DoesNotContain(run, a => a.ActualId == 16532u);
        var pom = Assert.Single(run, a => a.ActualId == 136u);
        Assert.True(pom.SubmittedAtMs >= 10_000, $"Expected PoM to wait until allowed burst window at 10s, fired at {pom.SubmittedAtMs}ms.");
    }

    [Fact]
    public void SacredSightRescuePrioritizesExpiringGlareIVBeforeMisery()
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 3, 20_000) });
        world.SetStatuses([
            new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, world.Player.ObjectId, 25_000, 1),
            new StatusSnapshot(world.Player.ObjectId, WhiteMageJobFacts.SacredSightStatus, world.Player.ObjectId, 3_000, 1)
        ]);

        var run = Run(world, 5_500);

        var glare4 = run.First(a => a.ActualId == 37009u);
        var misery = run.First(a => a.ActualId == 16535u);
        Assert.True(glare4.SubmittedAtMs <= misery.SubmittedAtMs, "Expected expiring Sacred Sight Glare IV to fire before Afflatus Misery.");
    }

    [Theory]
    [InlineData(false, false, 1, 0, 0)]
    [InlineData(true, false, 2, 0, 0)]
    [InlineData(false, false, 3, 0, 1)]
    [InlineData(false, false, 3, 3, 0)]
    [InlineData(false, true, 1, 0, 1)]
    [InlineData(true, true, 1, 0, 1)]
    public void StationaryBloodLilyUsesItsOwnToggleAndPreservesCapProtection(
        bool movingLily, bool buildBloodLily, byte lilies, byte blood, int spent)
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(lilies, blood, 15_000) });
        world.SetStatuses([new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, world.Player.ObjectId, 25_000, 1)]);

        var run = Run(world, 2_000, burstEnabled: false, movingLily: movingLily, buildBloodLily: buildBloodLily);

        Assert.Equal(spent, run.Count(a => a.ActualId is 16531u or 16534u));
    }

    [Fact]
    public void LivingDeadHoldsSingleTargetHealsWhileWalkingDeadRescuesFirst()
    {
        // 行尸走肉（810）待触发期间暂缓天赐、神名与单奶，转而救治其他低血量队友。
        var drkLivingDead = Ally(FirstAlly, 2, 15, 4) with { JobId = JobId.DarkKnight };
        var injuredDps = Ally(FirstAlly + 1, 3, 28, 5) with { JobId = JobId.Monk, Role = JobRole.MeleeDps };
        var livingDeadWorld = World(100, drkLivingDead, injuredDps);
        livingDeadWorld.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(1, 0, 10_000) });
        livingDeadWorld.SetStatuses([new StatusSnapshot(drkLivingDead.ObjectId, HealerStatusQuery.DarkKnightLivingDeadStatus, drkLivingDead.ObjectId, 8_000, 1)]);

        var livingDeadRun = Run(livingDeadWorld, 2_000);
        Assert.DoesNotContain(livingDeadRun, a => a.TargetObjectId == drkLivingDead.ObjectId);
        Assert.Contains(livingDeadRun, a => a.ActualId is 3570u or 16531u or 135u && a.TargetObjectId == injuredDps.ObjectId);

        // 死而不僵（811）列为最高优先级单奶急救（即使血量高于常规 25%/35% 阈值且存在更低血量队友），优先交天赐/神名/安慰之心。
        var drkWalkingDead = Ally(FirstAlly, 2, 50, 4) with { JobId = JobId.DarkKnight };
        var criticalDps = Ally(FirstAlly + 1, 3, 22, 5) with { JobId = JobId.Monk, Role = JobRole.MeleeDps };
        var walkingDeadWorld = World(100, drkWalkingDead, criticalDps);
        walkingDeadWorld.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(1, 0, 10_000) });
        walkingDeadWorld.SetStatuses([new StatusSnapshot(drkWalkingDead.ObjectId, HealerStatusQuery.DarkKnightWalkingDeadStatus, drkWalkingDead.ObjectId, 5_000, 1)]);

        var walkingDeadRun = Run(walkingDeadWorld, 1_500);
        var benediction = Assert.Single(walkingDeadRun, a => a.ActualId == 140u);
        Assert.Equal(drkWalkingDead.ObjectId, benediction.TargetObjectId);

        // 天赐冷却时优先用神名，不可插槽时用安慰之心（有百合）或救疗（无百合）抢救死而不僵。
        InRotation(World(100, drkWalkingDead, criticalDps), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var epoch = combat.Snapshot.Epoch;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var baseStates = BuildLevel100States(rotation.ActionCatalog);

            var frame = default(CombatFrame) with
            {
                Header = new(1_000, 1, 1),
                Encounter = default(EncounterSnapshot) with { InCombat = true },
                Player = new PlayerSnapshot(1, JobId.WhiteMage, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000,
                    false, false, null, null, false, true, Enemy) { HitboxRadiusYalms = 0.5f },
                CurrentTarget = new(Enemy),
                Party = new[] { drkWalkingDead, criticalDps },
                Entities = new[] { Self().Snapshot, Hostile(Enemy, 3, dummy: true).Snapshot, PartyEntity(drkWalkingDead).Snapshot, PartyEntity(criticalDps).Snapshot },
                Statuses = new[] { new StatusSnapshot(drkWalkingDead.ObjectId, HealerStatusQuery.DarkKnightWalkingDeadStatus, drkWalkingDead.ObjectId, 4_000, 1) },
                JobGauge = new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(1, 0, 10_000) },
                ExecutionWindow = new ExecutionWindow(0, 2_500, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, true, false, false, false, false),
                ActionStates = baseStates
            };

            var solace = rotation.Resolve(frame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, solace.Outcome);
            Assert.Equal("afflatus-solace", solace.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(drkWalkingDead.ObjectId), solace.Intent.Target);

            var noLilyFrame = frame with
            {
                JobGauge = new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 0, 10_000) }
            };
            var cureII = rotation.Resolve(noLilyFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, cureII.Outcome);
            Assert.Equal("cure-ii", cureII.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(drkWalkingDead.ObjectId), cureII.Intent.Target);

            var tetraFrame = frame with
            {
                ExecutionWindow = new ExecutionWindow(1_200, 2_500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false),
                ActionStates = baseStates.Select(s => s.CanonicalId == 140u
                    ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 90_000 }
                    : s).ToArray()
            };
            var tetra = rotation.Resolve(tetraFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, tetra.Outcome);
            Assert.Equal("tetragrammaton", tetra.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(drkWalkingDead.ObjectId), tetra.Intent.Target);
            return true;
        });
    }

    [Theory]
    [InlineData(true, false, false, false, false)]
    [InlineData(true, false, true, true, false)]
    [InlineData(false, false, false, true, true)]
    [InlineData(true, true, false, true, true)]
    public void DungeonSaveBurstHoldsBurstAndLowHpDotOnDyingTrashButBypassesBossAndEmergencyAssize(
        bool dungeonSaveBurst, bool isBossBattle, bool hurtParty, bool expectAssize, bool expectBurstAndDot)
    {
        var hp = hurtParty ? 75u : 100u;
        var allies = new[]
        {
            Ally(FirstAlly, 2, hp, 4),
            Ally(FirstAlly + 1, 3, hp, 5) with { JobId = JobId.Monk, Role = JobRole.MeleeDps },
            Ally(FirstAlly + 2, 4, hp, 6) with { JobId = JobId.Bard, Role = JobRole.RangedDps }
        };
        var world = World(100, allies);
        var enemySnapshot = Hostile(Enemy, 3, dummy: false).Snapshot with
        {
            CurrentHp = 2_000_000,
            MaxHp = 10_000_000,
            IsBoss = isBossBattle,
            InCombat = true
        };
        world.SetEntities([Self(), new SimEntity(enemySnapshot, "DungeonEnemy"), .. allies.Select(PartyEntity)]);
        world.SetEncounter(world.Encounter with
        {
            IsDungeon = true,
            InBossBattle = isBossBattle,
            InCombat = true,
            CombatElapsedMs = 6_000
        });
        world.SetGauge(new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 3, 20_000) });

        var run = InRotation(world, mitigate: false, heal: true, (host, combat, _) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            App.Resolve<Configuration>().CombatRoutine.DungeonSaveBurst = dungeonSaveBurst;
            ui.PublishFrame();
            host.MockFramework.TriggerFrame();

            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 4_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            return combat.Snapshot.Attempts
                .Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted)
                .ToArray();
        });

        Assert.Equal(expectAssize, run.Any(a => a.ActualId == 3571u));
        Assert.Equal(expectBurstAndDot, run.Any(a => a.ActualId == 136u));
        Assert.Equal(expectBurstAndDot, run.Any(a => a.ActualId == 16535u));
        Assert.Equal(expectBurstAndDot, run.Any(a => a.ActualId == 16532u));
        if (!expectBurstAndDot)
            Assert.Contains(run, a => a.ActualId == 25859u && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void DualPresetsIsolateHighEndAndDungeonAndSafeSettingReadHandlesEmptyContext()
    {
        InRotation(World(), mitigate: false, heal: true, (_, _, _) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.Contains(ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(ui.Definition.Presets, p => p.Key == "preset.dungeon");
            Assert.True(ui.ContractSettings["moving_lily"].Bool);
            Assert.True(ui.ContractSettings["build_blood_lily"].Bool);

            Assert.True(ui.ApplyPreset("preset.high_end"));
            ui.PublishFrame();
            Assert.False(ui.ContractSettings["heal"].Bool);
            Assert.False(ui.ContractSettings.ContainsKey("esuna"));
            Assert.False(ui.ContractSettings["moving_lily"].Bool);
            Assert.True(ui.ContractSettings["build_blood_lily"].Bool);
            Assert.False(ui.ContractSettings["delay_caress"].Bool);

            Assert.True(ui.ApplyPreset("preset.dungeon"));
            ui.PublishFrame();
            Assert.True(ui.ContractSettings["heal"].Bool);
            Assert.False(ui.ContractSettings.ContainsKey("esuna"));
            Assert.False(ui.ContractSettings["moving_lily"].Bool);
            Assert.False(ui.ContractSettings["build_blood_lily"].Bool);
            Assert.False(ui.ContractSettings["delay_caress"].Bool);
            Assert.True(ui.SetSetting("moving_lily", SettingValue.FromBool(true)));
            Assert.True(ui.SetSetting("build_blood_lily", SettingValue.FromBool(true)));
            ui.PublishFrame();
            Assert.True(ui.ContractSettings["moving_lily"].Bool);
            Assert.True(ui.ContractSettings["build_blood_lily"].Bool);
            Assert.True(ui.ApplyPreset("preset.dungeon"));
            ui.PublishFrame();
            Assert.False(ui.ContractSettings["moving_lily"].Bool);
            Assert.False(ui.ContractSettings["build_blood_lily"].Bool);
            Assert.True(ui.ApplyPreset("preset.high_end"));
            ui.PublishFrame();
            Assert.True(ui.ContractSettings["build_blood_lily"].Bool);
            return true;
        });

        // P-10 回归：未挂载任何设置字典的 ResolverContext(1, default) 下调用 GCD / oGCD / Mitigation 不得抛 SettingAccessException。
        var entryPath = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", "WhiteMageAI", "WhiteMageAI.dll");
        var alc = new PackageAssemblyLoadContext(entryPath, PackageSessionKey.Create("whm-p10-test"));
        try
        {
            var assembly = alc.ResolveManagedAssembly(new AssemblyName("WhiteMageAI"))!;
            var packageType = assembly.GetTypes().Single(t => !t.IsAbstract && typeof(IRoutinePackage).IsAssignableFrom(t));
            var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
            var info = Assert.Single(package.GetRotations());
            var frozen = package.CreateRotation(info.RotationId).Freeze();
            try
            {
                var gcdReg = Assert.Single(frozen.Resolvers, r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd");
                var ogcdReg = Assert.Single(frozen.Resolvers, r => r.Lane == ResolverLane.Ogcd);
                var frame = default(CombatFrame) with
                {
                    Header = new(1_000, 1, 1),
                    AutoMitigationEnabled = true,
                    Encounter = default(EncounterSnapshot) with { InCombat = true },
                    Player = new PlayerSnapshot(1, JobId.WhiteMage, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000,
                        false, false, null, null, false, true, Enemy) { HitboxRadiusYalms = 0.5f },
                    CurrentTarget = new(Enemy),
                    Entities = new[] { Self().Snapshot, Hostile(Enemy, 3, dummy: true).Snapshot },
                    JobGauge = new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 0, 20_000) },
                    ExecutionWindow = new ExecutionWindow(0, 2_500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, true, false, false, false),
                    ActionStates = BuildLevel100States(frozen.ActionCatalog)
                };
                var emptyContext = new ResolverContext(1, default);

                var gcdResult = frozen.ResolverHandlers[gcdReg.Key](frame, emptyContext);
                Assert.Equal(ResolverOutcome.Execute, gcdResult.Outcome);
                var ogcdResult = frozen.ResolverHandlers[ogcdReg.Key](frame, emptyContext);
                Assert.Equal(ResolverOutcome.Execute, ogcdResult.Outcome);
                var mitResult = frozen.Mitigation!(frame, emptyContext, new MitigationRequest(0, 0, 3_000) { MarkerKind = DamageMarkerKind.MultiHitStack });
                Assert.NotNull(mitResult);
            }
            finally
            {
                frozen.ClearDelegates();
            }
        }
        finally
        {
            alc.Unload();
        }
    }

    private static ActionStateSnapshot[] BuildLevel100States(ActionCatalog catalog) =>
        catalog.Entries.Select(e => default(ActionStateSnapshot) with
        {
            ActionKey = e.Key,
            Availability = Availability.Available,
            CanonicalId = e.CanonicalId,
            ResolvedId = e.CanonicalId switch
            {
                119u => 25859u,
                121u => 16532u,
                139u => 25860u,
                133u => 37010u,
                _ => e.CanonicalId
            },
            IsUnlocked = true,
            IsUsable = true,
            IsOffCooldown = true,
            RangeYalms = e.TargetCompatibility == ActionTargetCompatibility.Hostile ? 25f : 30f
        }).ToArray();

    [Fact]
    public void SimulationModelReflectsSpellSpeedSurecastAetherialShiftAndMindPotion()
    {
        var pack = JobCatalog.For(JobId.WhiteMage)!;
        Assert.Contains(WhiteMageActions.Catalog.Entries, e => e.CanonicalId == WhiteMageActions.AetherialShift.CanonicalId);

        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.MindPotionItemId, potion.ActionId);
        Assert.Contains(SimulatedPotions.MedicatedModifier, pack.World.DamageModifiers);

        var specs = pack.World.ActionsForLevel(100);
        Assert.True(specs.Single(s => s.ActionId == 25859u).UsesSpellSpeed);
        Assert.True(specs.Single(s => s.ActionId == 125u).UsesSpellSpeed);

        var world = World();
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        var self = Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId);

        Assert.True(world.TryUseAction(WhiteMageActions.Surecast.CanonicalId, Framework.MemApi.NativeActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(WhiteMageJobFacts.SurecastStatus, (uint)world.Player.ObjectId, out var surecastMs));
        Assert.InRange(surecastMs, 5_000, 6_000);

        Assert.True(world.TryUseAction(WhiteMageActions.AetherialShift.CanonicalId, Framework.MemApi.NativeActionKind.Action, self).Succeeded, world.LastFailureReason);
        Assert.Equal(60_000, (long)world.GetRecastTime(WhiteMageActions.AetherialShift.CanonicalId).TotalMilliseconds);

        world.Advance(700);
        Assert.True(world.TryUseAction(potion.ActionId, Framework.MemApi.NativeActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medicatedMs));
        Assert.InRange(medicatedMs, 29_000, 30_000);
    }

    [Fact]
    public void OptInPotionFiresInTwoMinutePresenceWindowAndRespectsWeaveRoom()
    {
        var pack = JobCatalog.For(JobId.WhiteMage)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);

        var defaultWorld = World();
        defaultWorld.SetEncounter(defaultWorld.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        defaultWorld.Declare(potion);
        defaultWorld.SetPotionItemId(potion.ActionId);
        defaultWorld.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        var defaultRun = Run(defaultWorld, 8_000);
        Assert.DoesNotContain(defaultRun, a => a.ActualId == potion.ActionId);

        var enabledWorld = World();
        enabledWorld.SetEncounter(enabledWorld.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        enabledWorld.Declare(potion);
        enabledWorld.SetPotionItemId(potion.ActionId);
        enabledWorld.DeclareDamageModifiers([.. pack.World.DamageModifiers]);

        var enabledRun = InRotation(enabledWorld, mitigate: false, heal: true, (host, combat, _) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            ui.PublishFrame();
            host.MockFramework.TriggerFrame();

            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 8_000; elapsed += 100)
            {
                enabledWorld.Advance(100);
                enabledWorld.SetEncounter(enabledWorld.Encounter with { CombatElapsedMs = enabledWorld.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, enabledWorld.LastFailureActionId);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        });

        Assert.Contains(enabledRun, a => a.ActualId == potion.ActionId);
        Assert.True(enabledWorld.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)enabledWorld.Player.ObjectId, out _));

        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;

            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var baseFrame = default(CombatFrame) with
            {
                Header = new(1_000, 1, 1),
                Encounter = new EncounterSnapshot(true, 1_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
                Player = new PlayerSnapshot(1, JobId.WhiteMage, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000,
                    false, false, null, null, false, true, Enemy) { HitboxRadiusYalms = 0.5f },
                CurrentTarget = new(Enemy),
                Entities = new[] { Self().Snapshot, Hostile(Enemy, 3, dummy: true).Snapshot },
                JobGauge = new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 0, 20_000) },
                ActionStates = BuildLevel100States(rotation.ActionCatalog)
            };

            var tightWindow = baseFrame with
            {
                ExecutionWindow = new ExecutionWindow(0, 2_500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var tightResult = rotation.Resolve(tightWindow, ogcdKey, combat.Snapshot.Epoch);
            Assert.NotEqual("potion", tightResult.Intent.ActionKey.Value);

            var openWindow = baseFrame with
            {
                AutoPotionEnabled = true,
                ExecutionWindow = new ExecutionWindow(0, 2_500, 1_200, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var openResult = rotation.Resolve(openWindow, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, openResult.Outcome);
            Assert.Equal("potion", openResult.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void PresenceOfMindPendingHoldsFillerAndEarlyDiaUntilSacredSightLands()
    {
        var tank = Ally(FirstAlly, 2, 100, 4);
        InRotation(World(100, tank), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var epoch = combat.Snapshot.Epoch;

            // 1. 神速咏唱刚提交（SacredSightStatus 尚未落地）：暂缓闪灼填充与提前天辉续跳。
            var pendingPresence = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, WhiteMageActions.Presence.Key, WhiteMageActions.Presence.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var holdFillerFrame = BuildWhiteMageResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [tank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 20_000, 1)],
                gauge: new WhiteMageGauge(1, 0, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingPresence })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(holdFillerFrame, gcdKey, epoch).Outcome);

            var holdEarlyDiaFrame = holdFillerFrame with
            {
                Statuses = new[] { new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 2_000, 1) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(holdEarlyDiaFrame, gcdKey, epoch).Outcome);

            // 移动中也不因填充被暂缓而抢花朵或提前刷天辉。
            var holdMovingDiaAndLily = holdFillerFrame with
            {
                Player = holdFillerFrame.Player with { IsMoving = true },
                Statuses = new[] { new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 5_000, 1) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(holdMovingDiaAndLily, gcdKey, epoch).Outcome);

            // 白羽状态落地后，立即打出白耀。
            var sacredSightLanded = holdFillerFrame with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 20_000, 1),
                    new StatusSnapshot(1, WhiteMageJobFacts.SacredSightStatus, 1, 29_500, 3)
                }
            };
            var glareResult = rotation.Resolve(sacredSightLanded, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, glareResult.Outcome);
            Assert.Equal(WhiteMageActions.GlareIV.Key, glareResult.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void BenedictionDebouncesTetraAndEmergencyGcdAndHotBenisonGuardsWork()
    {
        var criticalTank = Ally(FirstAlly, 2, 20, 4);
        InRotation(World(100, criticalTank), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            // 1. 天赐祝福刚提交到 criticalTank（血线尚未回满）：1500ms 内禁止神名与紧急单奶 GCD 抢奶同一目标。
            var pendingBenediction = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, WhiteMageActions.Benediction.Key, WhiteMageActions.Benediction.CanonicalId,
                1, criticalTank.ObjectId, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var afterBenedictionFrame = BuildWhiteMageResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [criticalTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 20_000, 1)],
                gauge: new WhiteMageGauge(1, 0, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["benediction"] = 180_000, ["aquaveil"] = 60_000, ["divine-benison"] = 30_000 }) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingBenediction })
            };
            var noTetraSameTarget = rotation.Resolve(afterBenedictionFrame, ogcdKey, epoch);
            Assert.NotEqual(WhiteMageActions.Tetra.Key, noTetraSameTarget.Intent.ActionKey);

            var gcdEmergencyFrame = afterBenedictionFrame with
            {
                ExecutionWindow = new ExecutionWindow(0, 2_500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, false, false, false, false)
            };
            var noSingleGcdSameTarget = rotation.Resolve(gcdEmergencyFrame, gcdKey, epoch);
            Assert.NotEqual(WhiteMageActions.Solace.Key, noSingleGcdSameTarget.Intent.ActionKey);
            Assert.NotEqual(WhiteMageActions.CureII.Key, noSingleGcdSameTarget.Intent.ActionKey);

            // 若存在另一名更紧急目标，神名仍可救急该目标。
            var secondEmergency = Ally(FirstAlly + 1, 3, 15, 5);
            var otherTargetEmergency = afterBenedictionFrame with
            {
                Party = new[] { criticalTank, secondEmergency },
                Entities = new[] { Self().Snapshot, Hostile(Enemy, 10, dummy: true).Snapshot, PartyEntity(criticalTank).Snapshot, PartyEntity(secondEmergency).Snapshot }
            };
            var tetraOtherTarget = rotation.Resolve(otherTargetEmergency, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, tetraOtherTarget.Outcome);
            Assert.Equal(WhiteMageActions.Tetra.Key, tetraOtherTarget.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(secondEmergency.ObjectId), tetraOtherTarget.Intent.Target);

            // 2. 礼仪之铃与庇护所 1500ms 防抖计入 hasActiveHot（非重伤群伤不抢群刷 GCD，也不重复下罩）。
            var group1 = Ally(FirstAlly, 2, 62, 4);
            var group2 = Ally(FirstAlly + 1, 3, 62, 5);
            var group3 = Ally(FirstAlly + 2, 4, 62, 6);
            var pendingBell = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, WhiteMageActions.Bell.Key, WhiteMageActions.Bell.CanonicalId,
                1, 1, Vector3.Zero, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var bellPendingFrame = BuildWhiteMageResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [group1, group2, group3],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 20_000, 1)],
                gauge: new WhiteMageGauge(0, 0, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false,
                cooldownsMs: new() { ["assize"] = 40_000 }) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingBell })
            };
            // hurt == 3 (<=65) 但 heavyGroupHurt == false 且 hasActiveHot == true（Bell 防抖），因此跳过治疗进输出。
            var gcdBellHotGuard = rotation.Resolve(bellPendingFrame, gcdKey, epoch);
            Assert.NotEqual(WhiteMageActions.CureIII.Key, gcdBellHotGuard.Intent.ActionKey);
            Assert.NotEqual(WhiteMageActions.Medica.Key, gcdBellHotGuard.Intent.ActionKey);

            var pendingAsylum = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, WhiteMageActions.Asylum.Key, WhiteMageActions.Asylum.CanonicalId,
                1, 1, Vector3.Zero, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var asylumPendingOgcd = bellPendingFrame with
            {
                ExecutionHistory = new(new[] { pendingAsylum }),
                ExecutionWindow = new ExecutionWindow(0, 2_500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var noDoubleAsylum = rotation.Resolve(asylumPendingOgcd, ogcdKey, epoch);
            Assert.NotEqual(WhiteMageActions.Asylum.Key, noDoubleAsylum.Intent.ActionKey);

            // 3. 神祝祷按目标防抖（1500ms）：对同一坦克不连交第 2 层充能。
            var midTank = Ally(FirstAlly, 2, 50, 4);
            var pendingBenison = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, WhiteMageActions.Benison.Key, WhiteMageActions.Benison.CanonicalId,
                1, midTank.ObjectId, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var benisonPendingFrame = BuildWhiteMageResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [midTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new WhiteMageGauge(0, 0, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["tetragrammaton"] = 60_000, ["aquaveil"] = 60_000, ["presence-of-mind"] = 120_000, ["assize"] = 40_000 }) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingBenison })
            };
            var noDoubleBenison = rotation.Resolve(benisonPendingFrame, ogcdKey, epoch);
            Assert.NotEqual(WhiteMageActions.Benison.Key, noDoubleBenison.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void AssizeWaitsForImminentPartyBurstWhenHealthyButFiresImmediatelyOnLowMpOrGroupHeal()
    {
        var bard = new PartyMemberSnapshot(2, FirstAlly, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(4, 0, 0),
            Role = JobRole.RangedDps
        };
        var injuredA = Ally(FirstAlly + 1, 3, 75, 4);
        var injuredB = Ally(FirstAlly + 2, 4, 75, 5);
        var injuredC = Ally(FirstAlly + 3, 5, 75, 6);

        InRotation(World(100, bard), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            var baseFrame = BuildWhiteMageResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [bard],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new WhiteMageGauge(0, 0, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["presence-of-mind"] = 120_000 }) with
            {
                Encounter = new EncounterSnapshot(true, 2_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };

            // 满蓝且全队满血时，距 5s 团辅窗不足 5s 应短暂保留法令等待进窗。
            var held = rotation.Resolve(baseFrame, ogcdKey, epoch);
            Assert.NotEqual(WhiteMageActions.Assize.Key, held.Intent.ActionKey);

            // 进入 5s 团辅窗后立即打出法令。
            var inBurst = baseFrame with
            {
                Encounter = baseFrame.Encounter with { CombatElapsedMs = 6_000 }
            };
            var burstAssize = rotation.Resolve(inBurst, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, burstAssize.Outcome);
            Assert.Equal(WhiteMageActions.Assize.Key, burstAssize.Intent.ActionKey);

            // 低蓝（< 5000）时跳过等待，立即交法令回蓝。
            var lowMp = baseFrame with
            {
                Player = baseFrame.Player with { CurrentMp = 4_000 }
            };
            var mpAssize = rotation.Resolve(lowMp, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, mpAssize.Outcome);
            Assert.Equal(WhiteMageActions.Assize.Key, mpAssize.Intent.ActionKey);

            // 至少 3 名队友需团血急救时，不受输出延后门控影响，立即交法令抬血。
            var hurtParty = baseFrame with
            {
                Party = new[] { bard, injuredA, injuredB, injuredC },
                Entities = new[] { Self().Snapshot, Hostile(Enemy, 10, dummy: true).Snapshot, PartyEntity(bard).Snapshot, PartyEntity(injuredA).Snapshot, PartyEntity(injuredB).Snapshot, PartyEntity(injuredC).Snapshot }
            };
            var healAssize = rotation.Resolve(hurtParty, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, healAssize.Outcome);
            Assert.Equal(WhiteMageActions.Assize.Key, healAssize.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void BurstWindowHoldsNonCappingLilyUnlessFinishingBloodLilyOrNearCap()
    {
        var bard = new PartyMemberSnapshot(2, FirstAlly, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(4, 0, 0),
            Role = JobRole.RangedDps
        };

        InRotation(World(100, bard), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.True(ui.SetSetting("build_blood_lily", SettingValue.FromBool(true)));
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var epoch = combat.Snapshot.Epoch;
            var selfId = Self().Snapshot.ObjectId;

            // 处于队友真实团辅窗（战斗之声 141）尾段：1 花 0 红花不浪费 GCD 打狂喜之心，改打闪灼。
            var inBurstLowBlood = BuildWhiteMageResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [bard],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses:
                [
                    new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 20_000, 1),
                    new StatusSnapshot(selfId, 141u, FirstAlly, 4_000, 1)
                ],
                gauge: new WhiteMageGauge(1, 0, 17_000),
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Encounter = new EncounterSnapshot(true, 23_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            var glareResult = rotation.Resolve(inBurstLowBlood, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, glareResult.Outcome);
            Assert.Equal(WhiteMageActions.Filler.Key, glareResult.Intent.ActionKey);

            // 若已有 2 朵红花且团辅剩余时间足够（6s >= 1 GCD + 1.5s），补出第 3 朵红花把苦难塞进团辅。
            var finishBlood = inBurstLowBlood with
            {
                Encounter = inBurstLowBlood.Encounter with { CombatElapsedMs = 20_000 },
                Statuses = new[]
                {
                    new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 20_000, 1),
                    new StatusSnapshot(selfId, 141u, FirstAlly, 6_000, 1)
                },
                JobGauge = new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(2, 2, 15_000) }
            };
            var finisherResult = rotation.Resolve(finishBlood, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, finisherResult.Outcome);
            Assert.Equal(WhiteMageActions.Rapture.Key, finisherResult.Intent.ActionKey);

            // 团辅消失后恢复平滑倾泻百合喂养红花。
            var outBurst = inBurstLowBlood with
            {
                Encounter = inBurstLowBlood.Encounter with { CombatElapsedMs = 25_500 },
                Statuses = new[] { new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 20_000, 1) }
            };
            var raptureResult = rotation.Resolve(outBurst, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, raptureResult.Outcome);
            Assert.Equal(WhiteMageActions.Rapture.Key, raptureResult.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void NearCapLilyInAoeRescuesBeforeDotRefreshEvenAtZeroBloodLily()
    {
        var ally = Ally(FirstAlly, 2, 100, 4);
        InRotation(World(100, ally), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.True(ui.SetSetting("build_blood_lily", SettingValue.FromBool(true)));
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var epoch = combat.Snapshot.Epoch;

            var nearCapAoe = BuildWhiteMageResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [ally],
                enemies: [Hostile(Enemy, 3).Snapshot, Hostile(Enemy + 1, 4).Snapshot, Hostile(Enemy + 2, 5).Snapshot],
                statuses: [new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, 1, 2_000, 1)],
                gauge: new WhiteMageGauge(2, 0, 2_000),
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Encounter = new EncounterSnapshot(true, 58_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };

            var rescueResult = rotation.Resolve(nearCapAoe, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, rescueResult.Outcome);
            Assert.Equal(WhiteMageActions.Rapture.Key, rescueResult.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void ThreeTargetBossMultiDotsDiaFinishesBloodLilyInBurstAndBanksLilyBeforeDowntime()
    {
        var ally = Ally(FirstAlly, 2, 100, 4);
        var timeline = new TimelineSchedule(
            90_000,
            [new TimelineSegment(50_000, 62_000, TimelineWindowFlags.Untargetable)],
            [],
            [],
            [new TimelineBurstWindow(5_000, 25_000, TimelineBurstMode.Allowed)]);

        InRotation(World(100, ally), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.True(ui.SetSetting("build_blood_lily", SettingValue.FromBool(true)));
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd").Key;
            var epoch = combat.Snapshot.Epoch;
            var selfId = Self().Snapshot.ObjectId;

            // 1. 3 目标首领下即使神圣可用，仍对未挂天辉的副目标施放天辉（935p > 450p）。
            var boss1 = Hostile(Enemy, 3, dummy: true).Snapshot;
            var boss2 = Hostile(Enemy + 1, 4, dummy: true).Snapshot;
            var boss3 = Hostile(Enemy + 2, 5, dummy: true).Snapshot;
            var threeTargetFrame = BuildWhiteMageResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [ally],
                enemies: [boss1, boss2, boss3],
                statuses: [new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, selfId, 25_000, 1)],
                gauge: new WhiteMageGauge(0, 0, 18_000),
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Encounter = new EncounterSnapshot(true, 10_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
                EnemyList = new EnemyListSnapshot(
                    Availability.Available,
                    new[]
                    {
                        new EnemyListEntry(Enemy, 100),
                        new EnemyListEntry(Enemy + 1, 100),
                        new EnemyListEntry(Enemy + 2, 100)
                    })
            };
            var multiDotResult = rotation.Resolve(threeTargetFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, multiDotResult.Outcome);
            Assert.Equal(WhiteMageActions.Dot.Key, multiDotResult.Intent.ActionKey);
            Assert.NotEqual(Enemy, multiDotResult.Intent.Target.Value);

            // 2. 3 目标团辅窗内已有 2 朵红花且剩余窗长足够落苦难（2800p），优先补第 3 朵红花。
            var threeTargetBurstFinisher = threeTargetFrame with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, selfId, 25_000, 1),
                    new StatusSnapshot(Enemy + 1, WhiteMageJobFacts.DiaStatus, selfId, 25_000, 1),
                    new StatusSnapshot(Enemy + 2, WhiteMageJobFacts.DiaStatus, selfId, 25_000, 1),
                    new StatusSnapshot(selfId, 141u, FirstAlly, 8_000, 1)
                },
                JobGauge = new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(1, 2, 15_000) }
            };
            var burstFinisherResult = rotation.Resolve(threeTargetBurstFinisher, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, burstFinisherResult.Outcome);
            Assert.Equal(WhiteMageActions.Rapture.Key, burstFinisherResult.Intent.ActionKey);

            // 3. 临近停手（20s 后停手）且蓝花未临满（1 花 15s）时保留蓝花到停手期白嫖红花，不提前在可读条时烧掉。
            var preDowntimeBank = BuildWhiteMageResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [ally],
                enemies: [boss1],
                statuses: [new StatusSnapshot(Enemy, WhiteMageJobFacts.DiaStatus, selfId, 25_000, 1)],
                gauge: new WhiteMageGauge(1, 0, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Encounter = new EncounterSnapshot(true, 30_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            var bankResult = rotation.Resolve(preDowntimeBank, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, bankResult.Outcome);
            Assert.Equal(WhiteMageActions.Filler.Key, bankResult.Intent.ActionKey);
            return true;
        }, timeline: new StaticCombatTimeline(timeline));
    }

    [Fact]
    public void BellDoesNotDetonateEarlyDuringFinalCastMarginOfIncomingRaidwide()
    {
        var raidwide = new TimelineEncounterEvent("rw", 4_000, 9101, "Raidwide", 3_000, 3_000,
            TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High);
        var timeline = new TimelineSchedule(120_000, [], [], [], [], [raidwide]);
        var injuredA = Ally(FirstAlly, 2, 75, 4);
        var injuredB = Ally(FirstAlly + 1, 3, 75, 5);
        var injuredC = Ally(FirstAlly + 2, 4, 75, 6);

        InRotation(World(100, injuredA, injuredB, injuredC), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            var castingBoss = Hostile(Enemy, 8).Snapshot with
            {
                IsBoss = true,
                IsCasting = true,
                CastActionId = 9101,
                CastRemainingMs = 400
            };
            var baseFrame = BuildWhiteMageResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [injuredA, injuredB, injuredC],
                enemies: [castingBoss],
                statuses: [new StatusSnapshot(1, WhiteMageJobFacts.BellStatus, 1, 1_500, 2)],
                gauge: new WhiteMageGauge(0, 0, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new()
                {
                    ["assize"] = 40_000,
                    ["asylum"] = 90_000,
                    ["presence-of-mind"] = 120_000
                }) with
            {
                Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };

            // 把 Bell 的 ResolvedId 设为二段引爆技能，验证团伤最后 400ms 内仍暂缓手动引爆。
            var bellDetonateStates = baseFrame.ActionStates.ToArray();
            for (var i = 0; i < bellDetonateStates.Length; i++)
            {
                if (bellDetonateStates[i].ActionKey == WhiteMageActions.Bell.Key)
                    bellDetonateStates[i] = bellDetonateStates[i] with { ResolvedId = 25863u };
            }
            var holdingFrame = baseFrame with { ActionStates = bellDetonateStates };

            var held = rotation.Resolve(holdingFrame, ogcdKey, epoch);
            Assert.NotEqual(WhiteMageActions.Bell.Key, held.Intent.ActionKey);

            // 无即将落地的团伤时（超过事件落点且 Boss 不再读条），临近到期的礼仪之铃正常手动引爆。
            var safeBoss = castingBoss with { IsCasting = false, CastActionId = null, CastRemainingMs = null };
            var safeFrame = holdingFrame with
            {
                Encounter = holdingFrame.Encounter with { CombatElapsedMs = 8_000 },
                Entities = new[]
                {
                    Self().Snapshot,
                    safeBoss,
                    PartyEntity(injuredA).Snapshot,
                    PartyEntity(injuredB).Snapshot,
                    PartyEntity(injuredC).Snapshot
                }
            };
            var detonated = rotation.Resolve(safeFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, detonated.Outcome);
            Assert.Equal(WhiteMageActions.Bell.Key, detonated.Intent.ActionKey);
            return true;
        }, timeline: new StaticCombatTimeline(timeline));
    }

    private static CombatFrame BuildWhiteMageResolveFrame(
        ActionCatalog catalog,
        bool isMoving,
        PartyMemberSnapshot[] allies,
        EntitySnapshot[] enemies,
        StatusSnapshot[] statuses,
        WhiteMageGauge gauge,
        bool canSubmitGcd,
        bool canSubmitOgcd,
        Dictionary<string, long>? cooldownsMs = null)
    {
        var states = new ActionStateSnapshot[catalog.Entries.Count];
        for (var i = 0; i < catalog.Entries.Count; i++)
        {
            var entry = catalog.Entries[i];
            var cdMs = cooldownsMs is not null && cooldownsMs.TryGetValue(entry.Key.Value, out var value) ? value : 0L;
            var spec = WhiteMageActionTable.Resolve(entry, 100);
            byte charges = entry.Key.Value switch
            {
                "tetragrammaton" or "divine-benison" => 2,
                _ => 1
            };
            states[i] = default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key,
                Availability = Availability.Available,
                CanonicalId = entry.CanonicalId,
                ResolvedId = spec?.ActionId ?? entry.CanonicalId,
                CastTimeMs = spec?.CastMs ?? 0,
                IsUnlocked = true,
                IsUsable = cdMs == 0,
                IsOffCooldown = cdMs == 0,
                CooldownRemainingMs = cdMs,
                IsResourceSufficient = true,
                CurrentCharges = cdMs == 0 ? charges : (byte)0,
                MaximumCharges = charges,
                NativeAcceptedTargetObjectId = entry.TargetCompatibility == ActionTargetCompatibility.Hostile ? Enemy : null
            };
        }

        var entities = new EntitySnapshot[1 + enemies.Length + allies.Length];
        entities[0] = Self().Snapshot;
        for (var i = 0; i < enemies.Length; i++)
            entities[1 + i] = enemies[i];
        for (var i = 0; i < allies.Length; i++)
            entities[1 + enemies.Length + i] = PartyEntity(allies[i]).Snapshot;

        return default(CombatFrame) with
        {
            Header = new(500, 1, 1),
            Player = new PlayerSnapshot(1, JobId.WhiteMage, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000,
                isMoving, false, null, null, false, true, Enemy)
            {
                Role = JobRole.Healer,
                HitboxRadiusYalms = 0.5f
            },
            CurrentTarget = new(Enemy),
            Party = allies,
            Entities = entities,
            Statuses = statuses,
            JobGauge = new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = gauge },
            ActionStates = states,
            Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
            ExecutionWindow = new ExecutionWindow(0, 2_500, canSubmitGcd ? 0 : 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, canSubmitGcd, canSubmitOgcd, canSubmitOgcd, false, false),
            AutoMitigationEnabled = true
        };
    }

    private static WhiteMageGauge Gauge(SimulatedCombatWorld world)
    {
        Assert.True(world.TryReadGauge(out var payload));
        return Assert.IsType<WhiteMageGauge>(payload.WhiteMage);
    }

    private static SimulatedCombatWorld World(byte level = 100, params PartyMemberSnapshot[] allies)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.WhiteMage, Level = 100, Role = JobRole.Healer });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(JobCatalog.For(JobId.WhiteMage)!.World.ActionsForLevel(level));
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        world.SetParty(allies);
        world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true), .. allies.Select(PartyEntity)]);
        return world;
    }

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, bool mitigate = false, bool heal = true,
        int? lucidThreshold = null, bool burstEnabled = true, bool aoeEnabled = true, ICombatTimeline? timeline = null,
        bool movingLily = true, bool buildBloodLily = true) =>
        InRotation(world, mitigate, heal, (host, combat, _) =>
        {
            App.Resolve<Configuration>().CombatRoutine.LucidDreamingMpThresholdPercent = lucidThreshold;
            combat.IsBurstEnabled = burstEnabled;
            combat.IsAoeEnabled = aoeEnabled;
            combat.IsEnabled = true;
            var trackElapsed = world.Encounter.CombatElapsedMs == 0;
            var hasPending = false;
            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                if (trackElapsed)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                var hadPending = hasPending;
                var beforeRequests = world.ActionRequests;
                var beforeTarget = world.CurrentTargetObjectId;
                host.MockFramework.TriggerFrame();
                if (hadPending
                    || world.ActionRequests != beforeRequests
                    || world.LastFailureActionId != 0
                    || world.CurrentTargetObjectId != beforeTarget)
                {
                    host.MockFramework.TriggerFrame();
                    hasPending = HasSubmittedAttempt(combat.Snapshot.Attempts);
                }
            }
            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts, attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        }, timeline, movingLily, buildBloodLily);

    private static bool HasSubmittedAttempt(IReadOnlyList<ActionAttempt> attempts)
    {
        for (var i = attempts.Count - 1; i >= 0; i--)
        {
            if (attempts[i].State == ActionAttemptState.Submitted)
                return true;
        }
        return false;
    }

    private static T InRotation<T>(SimulatedCombatWorld world, bool mitigate, bool heal,
        Func<MockDalamudHost, ICombatRoutineService, IRotationCallbackHost, T> run, ICombatTimeline? timeline = null,
        bool movingLily = true, bool buildBloodLily = true)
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

                overrides.AddSingleton(timeline);
            }
        });
        try
        {
            var configuration = App.Resolve<Configuration>();
            configuration.TargetSelector.Enabled = false;
            configuration.CombatRoutine.AutoMitigation = mitigate;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            // 先触发首帧在空临时目录上消耗掉一次性 _autoLoaded，再直接加载构建产物单包。
            host.MockFramework.TriggerFrame();
            var manager = App.Resolve<RotationManager>();
            var root = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", "WhiteMageAI");
            manager.ReloadAll([root]);
            Assert.True(manager.SelectRotationByKey("AEAssist.ACR.WhiteMageAI::ai.whm"));
            host.MockFramework.TriggerFrame();
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            if (!heal)
                Assert.True(ui.SetControl("heal", SettingValue.FromBool(false)));
            if (!movingLily)
                Assert.True(ui.SetSetting("moving_lily", SettingValue.FromBool(false)));
            if (!buildBloodLily)
                Assert.True(ui.SetSetting("build_blood_lily", SettingValue.FromBool(false)));
            ui.PublishFrame();
            host.MockFramework.TriggerFrame();
            return run(host, combat, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation).Rotation);
        }
        finally
        {
            core.Dispose();
        }
    }

    private static PartyMemberSnapshot Ally(ulong id, byte slot, uint hp, float x) =>
        new(slot, id, JobId.Paladin, 100, hp, 100, 10_000, 10_000, hp == 0)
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

    /// <summary>记录测试中产生的量谱探针行。</summary>
    private sealed class ProbeSink : Jobs.IJobProbeSink
    {
        public List<string> Rows { get; } = [];
        public void Append(string channel, string line) => Rows.Add(line);
    }

    /// <summary>离线帧不从键盘读取热键。</summary>
    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }

    /// <summary>为白魔时间轴集成单测提供静态时间轴快照。</summary>
    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }
}
