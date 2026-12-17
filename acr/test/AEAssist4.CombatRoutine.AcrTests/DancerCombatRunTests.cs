using System.Numerics;
using System.Runtime.Loader;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Dancer;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过真实包加载和宿主调度验证舞者从选伴、双色/四色起舞到爆发倾泻、减伤命令与包产物的全链路行为。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class DancerCombatRunTests
{
    private const ulong Enemy = 10;
    private const ulong FirstAlly = 20;
    private const string PackageFolder = "DancerAI";
    private const string RotationKey = "AEAssist.ACR.DancerAI::ai.dnc";

    private const uint CascadeId = 15989;
    private const uint FountainId = 15990;
    private const uint ReverseCascadeId = 15991;
    private const uint FountainfallId = 15992;
    private const uint WindmillId = 15993;
    private const uint BladeshowerId = 15994;
    private const uint StandardStepId = 15997;
    private const uint TechnicalStepId = 15998;
    private const uint DoubleStandardFinishId = 16192;
    private const uint QuadrupleTechnicalFinishId = 16196;
    private const uint SaberDanceId = 16005;
    private const uint ClosedPositionId = 16006;
    private const uint FanDanceId = 16007;
    private const uint FanDanceIIId = 16008;
    private const uint FanDanceIIIId = 16009;
    private const uint DevilmentId = 16011;
    private const uint ShieldSambaId = 16012;
    private const uint FlourishId = 16013;
    private const uint ImprovisationId = 16014;
    private const uint ImprovisedFinishId = 25789;
    private const uint CuringWaltzId = 16015;
    private const uint TillanaId = 25790;
    private const uint FanDanceIVId = 25791;
    private const uint StarfallDanceId = 25792;
    private const uint LastDanceId = 36983;
    private const uint FinishingMoveId = 36984;
    private const uint DanceOfTheDawnId = 36985;
    private const uint ArmsLengthId = 7548;
    private const uint HeadGrazeId = 7551;

    private const uint SilkenSymmetryStatus = 2693;
    private const uint SilkenFlowStatus = 2694;
    private const uint StandardFinishStatus = 1821;
    private const uint TechnicalFinishStatus = 1822;
    private const uint ClosedPositionStatus = 1823;
    private const uint ImprovisationStatus = 1827;
    private const uint ImprovisedFinishStatus = 2697;
    private const uint TacticianStatus = 1951;

    [Fact]
    public void JobDefinitionExposesMatchingFactsHashGaugeClientTimelineFieldsAndProbe()
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
        Assert.Equal("dancer", pack.Id);
        Assert.Equal(JobId.Dancer, pack.Job);
        Assert.Equal(JobGaugeKind.Dancer, pack.GaugeKind);

        Assert.Equal(AEAssist4.Jobs.Dancer.DancerJobFacts.ComputeFactsHash(), pack.FactsHash);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Dancer, Level = 100, Role = JobRole.RangedDps });
        world.DeclareRange(pack.World.ActionsForLevel(100));
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null)
        {
            Dancer = new(65, 3, 2, true, 15999)
        });

        Assert.True(world.TryReadGauge(out var payload));
        Assert.True(pack.Client.TryReadTimelineField(payload, "esprit", out var esprit));
        Assert.Equal(65, esprit);
        Assert.True(pack.Client.TryReadTimelineField(payload, "feathers", out var feathers));
        Assert.Equal(3, feathers);
        Assert.True(pack.Client.TryReadTimelineField(payload, "completedSteps", out var steps));
        Assert.Equal(2, steps);
        Assert.True(pack.Client.TryReadTimelineField(payload, "isDancing", out var dancing));
        Assert.Equal(1, dancing);
        Assert.True(pack.Client.TryReadTimelineField(payload, "nextStepActionId", out var nextStep));
        Assert.Equal(15999, nextStep);
        Assert.False(pack.Client.TryReadTimelineField(default, "esprit", out _));

        var sink = new ProbeSink();
        pack.Client.CreateProbeTracker().Observe(new() { Trigger = Jobs.JobProbeTrigger.Frame, HasGauge = true, Gauge = payload }, sink);
        Assert.Contains("gauge=Dancer | esprit=65 | feathers=3 | completedSteps=2 | isDancing=1 | nextStepActionId=15999",
            Assert.Single(sink.Rows));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(76)]
    [InlineData(100)]
    public void LevelSyncUsesNativeKitAndCompletesDancesCleanly(byte level)
    {
        var world = World(level, Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps));
        world.DeclareParty(SimulatedPartySpec.Default);

        var run = Run(world, 25_000);

        if (level < 15)
        {
            Assert.Contains(run, a => a.ActualId == CascadeId);
            Assert.DoesNotContain(run, a => a.ActualId == StandardStepId);
            return;
        }

        if (level < 70)
        {
            Assert.Contains(run, a => a.ActualId == StandardStepId);
            Assert.Contains(run, a => a.ActualId == DoubleStandardFinishId);
            Assert.DoesNotContain(run, a => a.ActualId == TechnicalStepId);
            return;
        }

        Assert.Contains(run, a => a.ActualId == ClosedPositionId && a.TargetObjectId == FirstAlly);
        Assert.Contains(run, a => a.ActualId == TechnicalStepId);
        Assert.Contains(run, a => a.ActualId == QuadrupleTechnicalFinishId);
        Assert.Contains(run, a => a.ActualId == DevilmentId);
        Assert.Contains(run, a => a.ActualId == FlourishId);
        Assert.Contains(run, a => a.ActualId == SaberDanceId || a.ActualId == DanceOfTheDawnId);
        Assert.True(world.PartyBuffDamage > 0, "Expected Technical Finish +5% party buff to contribute party buff damage.");

        if (level == 100)
        {
            Assert.Contains(run, a => a.ActualId == TillanaId);
            Assert.Contains(run, a => a.ActualId == StarfallDanceId);
            Assert.Contains(run, a => a.ActualId == FinishingMoveId);
            Assert.Contains(run, a => a.ActualId == LastDanceId);
            Assert.Contains(run, a => a.ActualId == DanceOfTheDawnId);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AutoClosedPositionFollowsMeleeOverRangedOverCasterOverTank(bool includeMelee)
    {
        PartyMemberSnapshot[] party = includeMelee
            ?
            [
                Ally(FirstAlly, 2, JobId.Paladin, JobRole.Tank),
                Ally(FirstAlly + 1, 3, JobId.WhiteMage, JobRole.Healer),
                Ally(FirstAlly + 2, 4, JobId.Pictomancer, JobRole.MagicDps),
                Ally(FirstAlly + 3, 5, JobId.Bard, JobRole.RangedDps),
                Ally(FirstAlly + 4, 6, JobId.Dragoon, JobRole.MeleeDps)
            ]
            :
            [
                Ally(FirstAlly, 2, JobId.Paladin, JobRole.Tank),
                Ally(FirstAlly + 1, 3, JobId.WhiteMage, JobRole.Healer),
                Ally(FirstAlly + 2, 4, JobId.Pictomancer, JobRole.MagicDps),
                Ally(FirstAlly + 3, 5, JobId.Bard, JobRole.RangedDps)
            ];

        var world = World(100, party);
        var run = Run(world, 10_000);

        var expectedTarget = includeMelee ? FirstAlly + 4 : FirstAlly + 3;
        var partnerCast = Assert.Single(run, a => a.ActualId == ClosedPositionId);
        Assert.Equal(expectedTarget, partnerCast.TargetObjectId);
        Assert.True(world.TryGetStatus(ClosedPositionStatus, (uint)world.Player.ObjectId, out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClosedPositionChecksTheChosenAllyWhenAnEnemyIsSelected(bool offCooldown)
    {
        var ally = Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps);
        InRotation(World(100, ally), mitigate: false, (_, combat, rotation) =>
        {
            var frame = combat.Snapshot.LastFrame with
            {
                CurrentTarget = new(Enemy),
                ActionIndex = default,
                ActionStates = new[] { default(ActionStateSnapshot) with
                {
                    ActionKey = DancerActions.ClosedPosition.Key, CanonicalId = ClosedPositionId,
                    Availability = Availability.Available, ResolvedId = ClosedPositionId,
                    IsUnlocked = true, IsUsable = false, IsOffCooldown = offCooldown, IsResourceSufficient = true
                } }
            };
            var key = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var result = rotation.Resolve(frame, key, combat.Snapshot.Epoch);
            Assert.Equal(offCooldown ? ResolverOutcome.Execute : ResolverOutcome.NoDecision, result.Outcome);
            if (offCooldown)
            {
                Assert.Equal(DancerActions.ClosedPosition.Key, result.Intent.ActionKey);
                Assert.Equal(ActionTarget.ForObjectId(FirstAlly), result.Intent.Target);
            }
            return true;
        });
    }

    [Fact]
    public void AutoClosedPositionPrefersCasterOverTankWhenNoMeleeOrRangedPresent()
    {
        var world = World(100,
            Ally(FirstAlly, 2, JobId.Paladin, JobRole.Tank),
            Ally(FirstAlly + 1, 3, JobId.WhiteMage, JobRole.Healer),
            Ally(FirstAlly + 2, 4, JobId.Pictomancer, JobRole.MagicDps));

        var run = Run(world, 10_000);

        var partnerCast = Assert.Single(run, a => a.ActualId == ClosedPositionId);
        Assert.Equal(FirstAlly + 2, partnerCast.TargetObjectId);
    }

    [Theory]
    [InlineData(1, true, false)]
    [InlineData(2, true, true)]
    [InlineData(3, true, true)]
    [InlineData(3, false, false)]
    public void AoeFillerRequiresTwoPlusNearbyTargetsAndRespectsAoeToggle(int enemyCount, bool aoeEnabled, bool expectAoeFiller)
    {
        var world = World(50);
        var enemies = Enumerable.Range(0, enemyCount).Select(i => Hostile(Enemy + (ulong)i, 3f + i * 0.5f)).ToArray();
        world.SetEntities([Self(), .. enemies]);
        world.SetEnemyList(enemies.Select(e => e.Snapshot.ObjectId).ToArray());
        // 冷却标准舞步以确保观测到基础连击分支（风车 vs 瀑泻）。
        world.PutOnRecast(StandardStepId, 20_000);

        var run = Run(world, 4_000, burstEnabled: false, aoeEnabled: aoeEnabled);

        Assert.Equal(expectAoeFiller, run.Any(a => a.ActualId is WindmillId or BladeshowerId));
        if (!expectAoeFiller)
            Assert.Contains(run, a => a.ActualId is CascadeId or FountainId);
    }

    [Fact]
    public void UsesLastDanceBeforeFinishingMoveGrantsAnother()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 0);
        world.SetStatuses([
            new StatusSnapshot(player, DancerJobFacts.LastDanceReadyStatus, player, 12_000, 1),
            new StatusSnapshot(player, DancerJobFacts.FinishingMoveReadyStatus, player, 25_000, 1),
        ]);

        Run(world, 7_000);

        Assert.Equal(new[] { LastDanceId, FinishingMoveId, LastDanceId },
            world.UseLog.Select(x => x.ActionId).Where(id => id is LastDanceId or FinishingMoveId));
    }

    [Fact]
    public void FlourishPreservesAnExistingFanDanceThreeAtLevel72()
    {
        var world = World(72);
        var player = world.Player.ObjectId;
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetStatuses([new StatusSnapshot(player, DancerJobFacts.ThreefoldFanDanceStatus, player, 10_000, 1)]);

        Run(world, 6_000);

        Assert.Equal(new[] { FanDanceIIIId, FlourishId, FanDanceIIIId },
            world.UseLog.Select(x => x.ActionId).Where(id => id is FanDanceIIIId or FlourishId).Take(3));
    }

    [Theory]
    [InlineData(70, 3, false, false, false)]
    [InlineData(80, 4, true, true, false)]
    [InlineData(50, 1, true, true, true)]
    public void PoolsEspritAndFeathersUntilBurstOrCapRisk(
        byte esprit, byte feathers, bool saber, bool fan, bool inBurst)
    {
        var world = World();
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(esprit, feathers, 0, false, 0) });
        if (inBurst)
            world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, TechnicalFinishStatus, world.Player.ObjectId, 10_000, 1)]);

        var run = Run(world, 2_200);

        Assert.Equal(saber, run.Any(a => a.ActualId == SaberDanceId));
        Assert.Equal(fan, run.Any(a => a.ActualId == FanDanceId));
    }

    [Fact]
    public void StandardizedCommandsAndMitigationBehaveProperly()
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
        var packageDir = PackageDirectory();
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(packageDir, "DancerAI.dll"));
        var packageType = asm.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var rotation = package.CreateRotation(info.RotationId);
        var manifest = AcrCapabilityExporter.FromRotation(info, rotation, pack);
        var frozen = rotation.Freeze();

        string[] expectedCommands = ["mit.party.shield_samba", "mit.party.improvisation", "mit.party.curing_waltz", "util.anti_kb", "util.interrupt"];
        foreach (var cmd in expectedCommands)
        {
            Assert.Contains(cmd, manifest.CommandNames);
            Assert.True(frozen.CommandHandlers.ContainsKey(cmd), $"Missing command handler for '{cmd}'.");
            Assert.NotNull(frozen.Commands.Single(c => c.Name == cmd).Spec);
        }

        // 未被远敏团减覆盖时自动减伤选择防守之桑巴；已被策动覆盖时跳过。
        var world = World(100, Ally(FirstAlly, 2, JobId.Warrior, JobRole.Tank));
        InRotation(world, mitigate: true, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            world.Advance(100);
            host.MockFramework.TriggerFrame();
            var frame = combat.Snapshot.LastFrame;
            var ctx = new TestCallbackContext();

            var action = frozen.Mitigation!(frame, ctx, new MitigationRequest(Enemy, 1, frame.Header.SampledAtMs + 2_000) { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = 1 });
            Assert.NotNull(action);
            Assert.Equal("shield-samba", action!.Value.ActionKey.Value);

            world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, TacticianStatus, FirstAlly, 10_000, 1)]);
            host.MockFramework.TriggerFrame();
            var covered = frozen.Mitigation!(combat.Snapshot.LastFrame, ctx, new MitigationRequest(Enemy, 1, combat.Snapshot.LastFrame.Header.SampledAtMs + 2_000) { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = 1 });
            Assert.Null(covered);
            return 0;
        });
    }

    [Fact]
    public void MitigationFallsBackToImprovisationWhenShieldSambaOnCooldown()
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(PackageDirectory(), "DancerAI.dll"));
        var packageType = asm.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var frozen = package.CreateRotation(info.RotationId).Freeze();

        var world = World(100, Ally(FirstAlly, 2, JobId.Warrior, JobRole.Tank));
        world.PutOnRecast(ShieldSambaId, 0);
        world.PutOnRecast(TechnicalStepId, 0);
        world.PutOnRecast(StandardStepId, 0);
        InRotation(world, mitigate: true, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            world.Advance(100);
            host.MockFramework.TriggerFrame();
            var frame = combat.Snapshot.LastFrame;
            var ctx = new TestCallbackContext();

            var request = new MitigationRequest(Enemy, 1, frame.Header.SampledAtMs + 2_000) { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = 1 };
            var improvAction = frozen.Mitigation!(frame, ctx, request);
            Assert.NotNull(improvAction);
            Assert.Equal("improvisation", improvAction!.Value.ActionKey.Value);
            Assert.True(improvAction.Value.IsPreparation);
            var late = request with { ImpactAtMs = frame.Header.SampledAtMs + 1_000 };
            Assert.False(frozen.Mitigation(frame, ctx, late)?.IsPreparation);

            // 停手引导即兴表演期间遇到团伤时，自动减伤打断引导并补即兴表演结束套盾。
            world.SetEntities([Self(), PartyEntity(Ally(FirstAlly, 2, JobId.Warrior, JobRole.Tank))]);
            world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, ImprovisationStatus, world.Player.ObjectId, 12_000, 1)]);
            world.Advance(1_000);
            host.MockFramework.TriggerFrame();
            var finishAction = frozen.Mitigation!(combat.Snapshot.LastFrame, ctx, request);
            Assert.NotNull(finishAction);
            Assert.Equal("improvised-finish", finishAction!.Value.ActionKey.Value);
            Assert.False(finishAction.Value.IsPreparation);
            return 0;
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AutoImprovisationWeavesInFillerAndRespectsToggle(bool autoImprovisation)
    {
        var world = World(100);
        // 跳过开场技巧舞步爆发期，直接进入纯填充窗口验证 120s 即兴表演双插与开关控制。
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            var loadedRotation = Assert.IsType<LoadedRotation>(App.Resolve<RotationManager>().Snapshot.CurrentRotation);
            loadedRotation.Ui.SetControl("auto-improvisation", SettingValue.FromBool(autoImprovisation));
            loadedRotation.Ui.PublishFrame();
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < 12_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            var ids = world.UseLog.Select(x => x.ActionId).ToArray();
            if (autoImprovisation)
            {
                var improvIndex = Array.IndexOf(ids, ImprovisationId);
                var finishIndex = Array.IndexOf(ids, ImprovisedFinishId);
                Assert.True(improvIndex >= 0, "Expected Improvisation to be used during filler.");
                Assert.True(finishIndex > improvIndex, "Expected Improvised Finish immediately after Improvisation.");
                Assert.True(world.TryGetStatus(ImprovisedFinishStatus, (uint)world.Player.ObjectId, out long _));
            }
            else
            {
                Assert.DoesNotContain(ImprovisationId, ids);
                Assert.DoesNotContain(ImprovisedFinishId, ids);
            }

            return 0;
        });
    }

    [Fact]
    public void DowntimeChannelsImprovisationAndFinishesWhenTargetBecomesAttackable()
    {
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 20_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        // Boss 暂时不可选中（停手空窗）。
        world.SetEntities([
            Self(),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: true) with
            {
                Snapshot = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: true).Snapshot with
                {
                    IsTargetable = false
                }
            }
        ]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            var loadedRotation = Assert.IsType<LoadedRotation>(App.Resolve<RotationManager>().Snapshot.CurrentRotation);
            loadedRotation.Ui.SetControl("auto-improvisation", SettingValue.FromBool(true));
            loadedRotation.Ui.PublishFrame();
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < 4_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Contains(world.UseLog, x => x.ActionId == ImprovisationId);
            Assert.True(world.TryGetStatus(ImprovisationStatus, (uint)world.Player.ObjectId, out long _));
            Assert.DoesNotContain(world.UseLog, x => x.ActionId == ImprovisedFinishId);

            // Boss 恢复可选中后立即接即兴表演结束套盾，再恢复常规战技。
            world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true)]);
            for (var elapsed = 0; elapsed < 3_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.Contains(world.UseLog, x => x.ActionId == ImprovisedFinishId);
            Assert.True(world.TryGetStatus(ImprovisedFinishStatus, (uint)world.Player.ObjectId, out long _));
            return 0;
        });
    }

    [Fact]
    public void SelectingAnIdleEnemyWithoutCountdownDoesNotStartADanceOrAttack()
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null });
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, inCombat: false)
        ]);

        Assert.Empty(Run(world, 2_000));
    }

    [Fact]
    public void PullWindowOpenWithoutCountdownPullUnblocksOpeningAttackAndPrioritizesDanceSteps()
    {
        var frozen = LoadFrozenDancerRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var noCountdownPullCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["countdown-pull"] = SettingValue.FromBool(false)
        });
        var gcd = frozen.ResolverHandlers["Gcd:dancer-gcd"];

        var sim = World(100);
        sim.SetEncounter(sim.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null });
        sim.SetEntities([
            Entity(sim.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: false)
        ]);
        var publisher = new CombatFramePublisher(sim, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        CombatFrame baseFrame = default;
        Assert.True(publisher.TryPublish(f => baseFrame = f));

        var idleFrame = baseFrame with { ExecutionWindow = OpenDancerWindow() };
        frozen.Update?.Invoke(idleFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(idleFrame, noCountdownPullCtx).Outcome);

        var activeCountdownFrame = idleFrame with
        {
            Encounter = idleFrame.Encounter with { CountdownRemainingMs = 100 },
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 100 }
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
        Assert.Contains(decision.Intent.ActionKey.Value, new[] { "technical-step", "standard-step", "cascade" });

        // 正在起舞时即使 PullWindowOpen，仍优先完成舞步。
        var dancingStates = pullWindowFrame.ActionStates.ToArray();
        for (var i = 0; i < dancingStates.Length; i++)
        {
            if (dancingStates[i].ActionKey.Value is "emboite" or "entrechat" or "jete" or "pirouette")
                dancingStates[i] = dancingStates[i] with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
        }
        var dancingPullFrame = pullWindowFrame with
        {
            ActionStates = dancingStates,
            JobGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 0, 0, true, 15999u) },
            Statuses = new StatusSnapshot[] { new(sim.Player.ObjectId, DancerJobFacts.StandardStepStatus, sim.Player.ObjectId, 14_000, 1) }
        };
        frozen.Update?.Invoke(dancingPullFrame, lifecycleCtx);
        var stepDecision = gcd(dancingPullFrame, noCountdownPullCtx);
        Assert.Equal(ResolverOutcome.Execute, stepDecision.Outcome);
        Assert.Equal("emboite", stepDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void CountdownOpenerWaitsWhenOutOfFinishRangeEarlyAndCompletesOnApproach()
    {
        var ally = Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps);
        var world = World(100, ally);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 16_000 });
        world.SetEntities([
            Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(20, 0, 0), 100_000, dummy: true, inCombat: false),
            PartyEntity(ally)
        ]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;

            for (long elapsed = 0; elapsed <= 16_400; elapsed += 200)
            {
                if (elapsed == 13_000)
                {
                    world.SetEntities([
                        Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
                        Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: false),
                        PartyEntity(ally)
                    ]);
                }

                world.Advance(200);
                if (elapsed >= 16_000 && world.Encounter.InCombat != true)
                {
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null });
                }
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            var ids = world.UseLog.Select(x => x.ActionId).ToArray();
            Assert.Contains(StandardStepId, ids);
            Assert.Contains(DoubleStandardFinishId, ids);
            Assert.True(world.TryGetStatus(StandardFinishStatus, (uint)world.Player.ObjectId, out long _));
            Assert.Equal(0u, world.LastFailureActionId);
            return 0;
        });
    }

    [Fact]
    public void CountdownOpenerPreDancesStandardStepAndPullsWithDoubleStandardFinish()
    {
        var ally = Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps);
        var world = World(100, ally);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 16_000 });
        world.SetEntities([
            Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: false),
            PartyEntity(ally)
        ]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;

            for (long elapsed = 0; elapsed <= 16_400; elapsed += 200)
            {
                world.Advance(200);
                if (elapsed >= 16_000 && world.Encounter.InCombat != true)
                {
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null });
                }
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            var ids = world.UseLog.Select(x => x.ActionId).ToArray();
            Assert.Contains(ClosedPositionId, ids);
            Assert.Contains(StandardStepId, ids);
            Assert.Contains(DoubleStandardFinishId, ids);
            Assert.True(world.TryGetStatus(StandardFinishStatus, (uint)world.Player.ObjectId, out long _));
            Assert.Equal(0u, world.LastFailureActionId);
            return 0;
        });
    }

    [Fact]
    public void PackageOutputHygieneAndSymmetricLocalizationMatchProductionContract()
    {
        var dir = PackageDirectory();
        Assert.True(File.Exists(Path.Combine(dir, "DancerAI.dll")));
        Assert.True(File.Exists(Path.Combine(dir, "AEAssist4.ACR.Common.dll")));
        Assert.True(File.Exists(Path.Combine(dir, "timeline-api.json")));
        Assert.True(File.Exists(Path.Combine(dir, "timeline-api.md")));

        var files = Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .ToArray();
        Assert.DoesNotContain("AEAssist4.CombatRoutine.Contracts.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.Jobs.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.ImGuiEx.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(files, f => f is not null && f.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase));

        var srcDir = Path.Combine(RepositoryRoots.OutputRoot(), "acr", "src", "AEAssist.ACR.DancerAI", "loc");
        using var zh = JsonDocument.Parse(File.ReadAllText(Path.Combine(srcDir, "zh-CN.json")));
        using var en = JsonDocument.Parse(File.ReadAllText(Path.Combine(srcDir, "en.json")));
        var zhKeys = zh.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var enKeys = en.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(zhKeys, enKeys);
        Assert.NotEmpty(zhKeys);
    }

    [Fact]
    public void SkipsFanDanceFourAtTwentyYalmsAndUsesTwentyFiveYalmFanDanceThree()
    {
        var world = World(100);
        var player = world.Player.ObjectId;
        world.SetEntities([Self(), Hostile(Enemy, 21f, dummy: true)]);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.SetStatuses([
            new StatusSnapshot(player, DancerJobFacts.FourfoldFanDanceStatus, player, 20_000, 1),
            new StatusSnapshot(player, DancerJobFacts.ThreefoldFanDanceStatus, player, 20_000, 1),
        ]);

        var run = Run(world, 1_500);

        Assert.DoesNotContain(run, static a => a.ActualId == FanDanceIVId);
        Assert.Contains(run, static a => a.ActualId == FanDanceIIIId);
    }

    [Fact]
    public void AttacksWhenProactiveAttackIsDisabledAndTankAlreadyEngagedTarget()
    {
        var world = World(100);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null });
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, inCombat: true),
        ]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            Assert.False(App.Resolve<Configuration>().CombatRoutine.ProactiveAttackEnabled);
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 1_500; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.NotEmpty(world.UseLog);
            return 0;
        });
    }

    [Fact]
    public void OutOfCombatPullAppliesClosedPositionWithAllowIdleOgcdAndSkipsWhenDutyComplete()
    {
        var frozen = LoadFrozenDancerRotation();
        var pullIndex = Array.FindIndex(frozen.Resolvers.ToArray(), static r => r.Lane == ResolverLane.Pull);
        var alwaysIndex = Array.FindIndex(frozen.Resolvers.ToArray(), static r => r.Lane == ResolverLane.Always);
        var gcdIndex = Array.FindIndex(frozen.Resolvers.ToArray(), static r => r.Lane == ResolverLane.Gcd);
        Assert.True(pullIndex >= 0, "Expected Dancer to register ResolverLane.Pull.");
        Assert.True(alwaysIndex > pullIndex && gcdIndex > alwaysIndex, "Expected Pull before Always and Gcd.");

        var pullHandler = frozen.ResolverHandlers[frozen.Resolvers[pullIndex].Key];
        var world = World(100, Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps));
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null, DutyState = DutyState.InProgress });

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult pullPartner = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var idleFrame = frame with { ExecutionWindow = OpenDancerWindow() with { CanSubmitOgcd = false } };
            pullPartner = pullHandler(idleFrame, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, pullPartner.Outcome);
        Assert.Equal("closed-position", pullPartner.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(FirstAlly), pullPartner.Intent.Target);
        Assert.True(pullPartner.Intent.AllowIdleOgcd);

        world.Advance(100);
        world.SetEncounter(world.Encounter with { InCombat = false, DutyState = DutyState.Complete });
        ResolverResult completeResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var idleFrame = frame with { ExecutionWindow = OpenDancerWindow() with { CanSubmitOgcd = false } };
            completeResult = pullHandler(idleFrame, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.NoDecision, completeResult.Outcome);
    }

    [Fact]
    public void SkipsImprovisationWhileMovingAndHoldsDanceFinishOutOfRangeUntilExpiring()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        // 1. 移动中双插窗口不开启 Improvisation。
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult movingOgcd = ResolverResult.NoDecision;
        ResolverResult stillOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var window = OpenDancerWindow() with { GcdRemainingMs = 2_000 };
            movingOgcd = ogcdHandler(frame with { Player = frame.Player with { IsMoving = true }, ExecutionWindow = window }, new ResolverContext(1, default));
            stillOgcd = ogcdHandler(frame with { Player = frame.Player with { IsMoving = false }, ExecutionWindow = window }, new ResolverContext(1, default));
        }));

        Assert.NotEqual("improvisation", movingOgcd.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, stillOgcd.Outcome);
        Assert.Equal("improvisation", stillOgcd.Intent.ActionKey.Value);

        // 2. 步满超 15m（且舞步 buff 未临期）时不空挥结束舞步；临期（<= 2.5s）才强制结束。
        world.Advance(100);
        world.SetEntities([Self(), Hostile(Enemy, 18f, dummy: true)]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 0, 2, true, 0) });
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.StandardStepStatus, world.Player.ObjectId, 10_000, 1)]);

        ResolverResult outOfRangeGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            outOfRangeGcd = gcdHandler(frame with { ExecutionWindow = OpenDancerWindow() }, new ResolverContext(1, default));
        }));
        Assert.Equal(ResolverOutcome.NoDecision, outOfRangeGcd.Outcome);

        world.Advance(100);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.StandardStepStatus, world.Player.ObjectId, 2_000, 1)]);
        ResolverResult expiringGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            expiringGcd = gcdHandler(frame with { ExecutionWindow = OpenDancerWindow() }, new ResolverContext(1, default));
        }));
        Assert.Equal(ResolverOutcome.Execute, expiringGcd.Outcome);
        Assert.Equal("double-standard-finish", expiringGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void SavesBurstCooldownsOnDyingDungeonTrashAndAcceptsEmptyResolverContext()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var world = World(100);
        world.SetEncounter(world.Encounter with { IsDungeon = true, InBossBattle = false, InCombat = true, CombatElapsedMs = 10_000 });
        world.SetEntities([
            Self(),
            new(new EntitySnapshot(Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 0.5f, 0,
                null, false, null, null, true, true, false, true, 20_000, 100_000, 10_000, 10_000, null, IsDummy: false) { IsBoss = false }, "Dungeon Trash"),
        ]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult trashGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenDancerWindow() };
            trashGcd = gcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, trashGcd.Outcome);
        Assert.NotEqual("technical-step", trashGcd.Intent.ActionKey.Value);
        Assert.NotEqual("standard-step", trashGcd.Intent.ActionKey.Value);

        // 技巧舞步进入冷却后，Devilment / Flourish / Improvisation 仍因残血小怪被保留。
        world.Advance(100);
        world.PutOnRecast(TechnicalStepId, 10_000);
        ResolverResult trashOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenDancerWindow() with { GcdRemainingMs = 2_000 } };
            trashOgcd = ogcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.NoDecision, trashOgcd.Outcome);

        // Boss 战同血量正常释放技巧舞步。
        world.Advance(100);
        world.PutOnRecast(TechnicalStepId, DancerJobFacts.TechnicalStepRecastMs);
        world.SetEncounter(world.Encounter with { IsDungeon = true, InBossBattle = true, InCombat = true, CombatElapsedMs = 10_000 });
        world.SetEntities([
            Self(),
            new(new EntitySnapshot(Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 0.5f, 0,
                null, false, null, null, true, true, false, true, 20_000, 100_000, 10_000, 10_000, null, IsDummy: false) { IsBoss = true }, "Boss"),
        ]);

        ResolverResult bossGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenDancerWindow() };
            bossGcd = gcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, bossGcd.Outcome);
        Assert.Equal("technical-step", bossGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void AutoInterruptUsesHeadGrazeWhenEnabledAndRespectsToggleCommandAndPresets()
    {
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.SetEntities([
            Self(),
            new(Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(12, 0, 0), 100_000).Snapshot with
            {
                IsCasting = true,
                IsCastInterruptible = true,
                CastActionId = 1000,
                CastRemainingMs = 2_000
            }, "Interruptible Enemy")
        ]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            var loaded = Assert.IsType<LoadedRotation>(App.Resolve<RotationManager>().Snapshot.CurrentRotation);
            var rotation = loaded.Rotation;
            var ogcdKey = rotation.ResolverRegistrations.Single(static r => r.Lane == ResolverLane.Ogcd).Key;

            var controlsPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Controls);
            Assert.DoesNotContain("auto-interrupt", controlsPane.ItemKeys);
            Assert.Contains("host.combat.auto-interrupt", controlsPane.ItemKeys);

            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.dungeon");

            Assert.True(loaded.Ui.ApplyPreset("preset.high_end"));
            loaded.Ui.PublishFrame();
            Assert.True(loaded.Ui.ContractSettings["countdown-pull"].Bool);
            Assert.False(loaded.Ui.ContractSettings["auto-pre-dance"].Bool);
            Assert.False(loaded.Ui.ContractSettings["dungeon-save-burst"].Bool);

            Assert.True(loaded.Ui.ApplyPreset("preset.dungeon"));
            loaded.Ui.PublishFrame();
            Assert.True(loaded.Ui.ContractSettings["auto-pre-dance"].Bool);
            Assert.True(loaded.Ui.ContractSettings["dungeon-save-burst"].Bool);

            combat.IsEnabled = true;
            world.Advance(100);
            host.MockFramework.TriggerFrame();
            var frame = combat.Snapshot.LastFrame with { ExecutionWindow = OpenDancerWindow() };

            // 自动打断统一由宿主共通技能接管，ACR 自身 oGCD 不再重复发出伤头；手动 util.interrupt 命令仍可执行并在不可打断时拒绝。
            Assert.NotEqual("head-graze", rotation.Resolve(frame, ogcdKey, combat.Snapshot.Epoch).Intent.ActionKey.Value);
            Assert.True(combat.IsAutoInterruptEnabled);
            combat.IsAutoInterruptEnabled = false;
            Assert.False(combat.IsAutoInterruptEnabled);

            var cmdOk = rotation.InvokeNamedCommand(frame, "util.interrupt", combat.Snapshot.Epoch);
            Assert.Equal(NamedCommandOutcome.Execute, cmdOk.Outcome);
            Assert.Equal("head-graze", cmdOk.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(Enemy), cmdOk.Intent.Target);

            var nonInterruptible = frame with
            {
                Entities = new[] { frame.Entities.Span[0], frame.Entities.Span[1] with { IsCastInterruptible = false } }
            };
            Assert.Equal(NamedCommandOutcome.Rejected, rotation.InvokeNamedCommand(nonInterruptible, "util.interrupt", combat.Snapshot.Epoch).Outcome);
            return 0;
        });
    }

    [Fact]
    public void ImprovisationChannelGuardHoldsNormalRotationWithoutBlockingImprovisedFinish()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, ImprovisationStatus, world.Player.ObjectId, 12_000, 1)]);
        world.SetEntities([
            Self(),
            new(Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000).Snapshot with
            {
                IsCasting = true,
                IsCastInterruptible = true,
                CastActionId = 1000,
                CastRemainingMs = 2_000
            }, "Caster")
        ]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult blockedGcd = ResolverResult.NoDecision;
        ResolverResult blockedOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var states = frame.ActionStates.ToArray();
            for (var i = 0; i < states.Length; i++)
            {
                if (states[i].ActionKey == DancerActions.ImprovisedFinish.Key)
                {
                    states[i] = states[i] with
                    {
                        IsUsable = false,
                        IsOffCooldown = false,
                        CooldownRemainingMs = 500
                    };
                }
            }

            var framed = frame with { ActionStates = states, ExecutionWindow = OpenDancerWindow() };
            blockedGcd = gcdHandler(framed, new ResolverContext(1, default));
            blockedOgcd = ogcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.StopLane, blockedGcd.Outcome);
        Assert.Equal(ResolverOutcome.StopLane, blockedOgcd.Outcome);

        // 当即兴表演结束就绪且存在可攻击目标时，不被 ChannelGuard 误阻断。
        world.Advance(100);
        ResolverResult finishOgcd = ResolverResult.NoDecision;
        ResolverResult finishIdleGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var states = frame.ActionStates.ToArray();
            for (var i = 0; i < states.Length; i++)
            {
                if (states[i].ActionKey == DancerActions.ImprovisedFinish.Key)
                {
                    states[i] = states[i] with
                    {
                        Availability = Availability.Available,
                        ResolvedId = ImprovisedFinishId,
                        IsUnlocked = true,
                        IsUsable = true,
                        IsOffCooldown = true,
                        IsResourceSufficient = true,
                        CooldownRemainingMs = 0
                    };
                }
            }

            var readyFrame = frame with { ActionStates = states, ExecutionWindow = OpenDancerWindow() };
            finishOgcd = ogcdHandler(readyFrame, new ResolverContext(1, default));

            var idleFrame = readyFrame with
            {
                ExecutionWindow = OpenDancerWindow() with { CanSubmitOgcd = false }
            };
            finishIdleGcd = gcdHandler(idleFrame, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, finishOgcd.Outcome);
        Assert.Equal("improvised-finish", finishOgcd.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, finishIdleGcd.Outcome);
        Assert.Equal("improvised-finish", finishIdleGcd.Intent.ActionKey.Value);
        Assert.True(finishIdleGcd.Intent.AllowIdleOgcd);
    }

    [Fact]
    public void TillanaAvoidsEspritOvercapAndFourFeathersDumpBeforeNonUrgentFanDanceFour()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.SetStatuses([
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.FlourishingFinishStatus, world.Player.ObjectId, 20_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.FourfoldFanDanceStatus, world.Player.ObjectId, 20_000, 1)
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(60, 4, 0, false, 0) });

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult saberFirst = ResolverResult.NoDecision;
        ResolverResult fanFirst = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenDancerWindow() };
            saberFirst = gcdHandler(framed, new ResolverContext(1, default));
            fanFirst = ogcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, saberFirst.Outcome);
        Assert.Equal("saber-dance", saberFirst.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, fanFirst.Outcome);
        Assert.Equal("fan-dance", fanFirst.Intent.ActionKey.Value);

        world.Advance(100);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(50, 4, 0, false, 0) });
        world.SetStatuses([
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.FlourishingFinishStatus, world.Player.ObjectId, 20_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.FourfoldFanDanceStatus, world.Player.ObjectId, 20_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.ThreefoldFanDanceStatus, world.Player.ObjectId, 20_000, 1)
        ]);

        ResolverResult tillanaNext = ResolverResult.NoDecision;
        ResolverResult fanThreeFirst = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenDancerWindow() };
            tillanaNext = gcdHandler(framed, new ResolverContext(1, default));
            fanThreeFirst = ogcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, tillanaNext.Outcome);
        Assert.Equal("tillana", tillanaNext.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, fanThreeFirst.Outcome);
        Assert.Equal("fan-dance-iii", fanThreeFirst.Intent.ActionKey.Value);
    }

    [Fact]
    public void UntimelinedDungeonBossAtOrBelowFivePercentHoldsLongCooldowns()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var world = World(100);
        world.SetEncounter(world.Encounter with { IsDungeon = true, InBossBattle = true, InCombat = true, CombatElapsedMs = 45_000 });
        world.SetEntities([
            Self(),
            new(new EntitySnapshot(Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 0.5f, 0,
                null, false, null, null, true, true, false, true, 4_000, 100_000, 10_000, 10_000, null, IsDummy: false) { IsBoss = true }, "Dying Boss"),
        ]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult bossGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            bossGcd = gcdHandler(frame with { ExecutionWindow = OpenDancerWindow() }, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, bossGcd.Outcome);
        Assert.NotEqual("technical-step", bossGcd.Intent.ActionKey.Value);
        Assert.NotEqual("standard-step", bossGcd.Intent.ActionKey.Value);

        world.Advance(100);
        world.PutOnRecast(TechnicalStepId, 10_000);
        ResolverResult bossOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            bossOgcd = ogcdHandler(frame with { ExecutionWindow = OpenDancerWindow() with { GcdRemainingMs = 2_000 } }, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.NoDecision, bossOgcd.Outcome);
    }

    [Fact]
    public void JobWorldExposesPotionAndSimulationAppliesDanceOfTheDawnReadyAndImprovisedFinishDuration()
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
        Assert.Equal(SimulatedPotions.Dexterity, pack.World.Potion);
        Assert.Contains(SimulatedPotions.MedicatedModifier, pack.World.DamageModifiers);

        var specs = pack.World.ActionsForLevel(100).ToDictionary(s => s.ActionId);
        Assert.Contains(specs[ImprovisedFinishId].AppliedStatuses!,
            s => s.StatusId == ImprovisedFinishStatus && s.DurationMs == DancerJobFacts.ImprovisedFinishDurationMs);
        Assert.Equal(30_000, DancerJobFacts.ImprovisedFinishDurationMs);
        Assert.Contains(DancerJobFacts.DanceOfTheDawnReadyStatus, specs[DanceOfTheDawnId].ConsumedStatuses!);
        Assert.Contains(DancerJobFacts.StandardStepStatus, specs[DoubleStandardFinishId].ConsumedStatuses!);
        Assert.Contains(DancerJobFacts.TechnicalStepStatus, specs[QuadrupleTechnicalFinishId].ConsumedStatuses!);

        var world = World(100);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(50, 0, 4, true, 0) });
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.TechnicalStepStatus, world.Player.ObjectId, 10_000, 1)]);
        Assert.True(world.TryUseAction(QuadrupleTechnicalFinishId,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);

        Assert.True(world.TryGetStatus(DancerJobFacts.DanceOfTheDawnReadyStatus, (uint)world.Player.ObjectId, out _));
        Assert.False(world.TryGetStatus(DancerJobFacts.DanceOfTheDawnAffinityStatus, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void PotionSettingIsOptInAndConsumesDexterityPotionDuringBurstWithWeaveRoom()
    {
        var defaultWorld = World(100);
        defaultWorld.Declare(SimulatedPotions.Dexterity);
        defaultWorld.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        var defaultRun = Run(defaultWorld, 20_000, potion: false);
        Assert.DoesNotContain(defaultRun, static a => a.ActualId == SimulatedPotions.DexterityPotionItemId);

        var enabledWorld = World(100);
        enabledWorld.Declare(SimulatedPotions.Dexterity);
        enabledWorld.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        var enabledRun = Run(enabledWorld, 20_000, potion: true);
        Assert.Equal(1, enabledRun.Count(static a => a.ActualId == SimulatedPotions.DexterityPotionItemId));
        Assert.True(enabledWorld.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)enabledWorld.Player.ObjectId, out _));

        // Direct weave-room check on loaded oGCD resolver: 600ms remaining blocks potion, 1200ms allows it.
        var frozen = LoadFrozenDancerRotation();
        var ogcdKey = frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key;
        var ogcdHandler = frozen.ResolverHandlers[ogcdKey];

        var sim = World(100);
        sim.Declare(SimulatedPotions.Dexterity);
        sim.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        sim.PutOnRecast(DevilmentId, 0);
        sim.SetStatuses([new StatusSnapshot(sim.Player.ObjectId, TechnicalFinishStatus, sim.Player.ObjectId, 18_000, 1)]);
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
            var tightWindow = OpenDancerWindow() with { GcdRemainingMs = 600 };
            tightResult = ogcdHandler(frame with { ExecutionWindow = tightWindow }, potionCtx);

            var openWindow = OpenDancerWindow() with { GcdRemainingMs = 1_200 };
            openResult = ogcdHandler(frame with { ExecutionWindow = openWindow }, potionCtx);
        }));

        Assert.NotEqual("potion", tightResult.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, openResult.Outcome);
        Assert.Equal("potion", openResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void PredictiveDanceStepsUseLocalDispatchAndGuardImprovisationFlourishDevilmentAndFeathers()
    {
        var frozen = LoadFrozenDancerRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcdKey = frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key;
        var ogcdKey = frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key;
        var gcd = frozen.ResolverHandlers[gcdKey];
        var ogcd = frozen.ResolverHandlers[ogcdKey];

        var sim = World(100);
        var publisher = new CombatFramePublisher(sim, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        CombatFrame baseFrame = default;
        Assert.True(publisher.TryPublish(f => baseFrame = f));

        // 1. 舞步以 ConfirmPolicy.LocalDispatch 提交，且在 1000ms 回滚窗内不重复按同一未回包的舞步。
        var dancingGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 0, 0, true, 15999u) };
        var stepActionStates = baseFrame.ActionStates.ToArray();
        for (var i = 0; i < stepActionStates.Length; i++)
        {
            if (stepActionStates[i].ActionKey.Value is "emboite" or "entrechat" or "jete" or "pirouette")
                stepActionStates[i] = stepActionStates[i] with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
        }
        var step1Frame = baseFrame with
        {
            Header = baseFrame.Header with { SampledAtMs = 5_000 },
            ActionStates = stepActionStates,
            JobGauge = dancingGauge,
            Statuses = new StatusSnapshot[] { new(sim.Player.ObjectId, DancerJobFacts.StandardStepStatus, sim.Player.ObjectId, 14_000, 1) },
            ExecutionWindow = OpenDancerWindow()
        };
        frozen.Update?.Invoke(step1Frame, lifecycleCtx);
        var step1Decision = gcd(step1Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, step1Decision.Outcome);
        Assert.Equal("emboite", step1Decision.Intent.ActionKey.Value);
        Assert.Equal(ConfirmPolicy.LocalDispatch, step1Decision.Intent.ConfirmPolicy);

        var step1PendingFrame = step1Frame with
        {
            Header = step1Frame.Header with { SampledAtMs = 5_200 },
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("emboite"), 15999u,
                    sim.Player.ObjectId, null, null, 5_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(step1PendingFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(step1PendingFrame, resolverCtx).Outcome);

        // 超过 1000ms 回滚窗仍未推进时安全回退重按。
        var step1RollbackFrame = step1PendingFrame with
        {
            Header = step1PendingFrame.Header with { SampledAtMs = 6_100 }
        };
        frozen.Update?.Invoke(step1RollbackFrame, lifecycleCtx);
        var rollbackDecision = gcd(step1RollbackFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, rollbackDecision.Outcome);
        Assert.Equal("emboite", rollbackDecision.Intent.ActionKey.Value);

        // 2. 即兴表演刚提交但状态 1827 尚未落地时，HoldIfChannelingOrStarting 阻断 GCD/oGCD。
        var improvStartFrame = baseFrame with
        {
            Header = baseFrame.Header with { SampledAtMs = 7_000 },
            ExecutionWindow = OpenDancerWindow(),
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, new("improvisation"), ImprovisationId,
                    sim.Player.ObjectId, null, null, 6_800, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(improvStartFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.StopLane, gcd(improvStartFrame, resolverCtx).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, ogcd(improvStartFrame, resolverCtx).Outcome);

        // 3. 百花争艳刚提交但结束动作未落地时，禁止重开标准舞步；探戈刚提交时，禁止重开标准舞步。
        var noTechOrFinish = baseFrame.ActionStates.ToArray();
        for (var i = 0; i < noTechOrFinish.Length; i++)
        {
            if (noTechOrFinish[i].ActionKey.Value is "technical-step" or "finishing-move" or "tillana" or "starfall-dance" or "last-dance" or "saber-dance" or "dance-of-the-dawn")
                noTechOrFinish[i] = noTechOrFinish[i] with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 };
        }
        var flourishPendingFrame = baseFrame with
        {
            Header = baseFrame.Header with { SampledAtMs = 8_000 },
            ActionStates = noTechOrFinish,
            ExecutionWindow = OpenDancerWindow(),
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(3, new AttemptId(1, 3), null, new("flourish"), FlourishId,
                    sim.Player.ObjectId, null, null, 7_700, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(flourishPendingFrame, lifecycleCtx);
        var flourishGcd = gcd(flourishPendingFrame, resolverCtx);
        Assert.NotEqual("standard-step", flourishGcd.Intent.ActionKey.Value);

        var devilmentPendingFrame = flourishPendingFrame with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(4, new AttemptId(1, 4), null, new("devilment"), DevilmentId,
                    sim.Player.ObjectId, null, null, 7_700, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(devilmentPendingFrame, lifecycleCtx);
        var devilmentGcd = gcd(devilmentPendingFrame, resolverCtx);
        Assert.NotEqual("standard-step", devilmentGcd.Intent.ActionKey.Value);

        // 4. 扇舞·破（1s CD）防抖/冷却期间，只有 1 枚幻扇且多目标时严禁降级打成扇舞·序双花。
        var aoeEntities = new EntitySnapshot[]
        {
            Hostile(Enemy, 2f).Snapshot,
            Hostile(Enemy + 1, 2.5f).Snapshot
        };
        var fanStates = baseFrame.ActionStates.ToArray();
        for (var i = 0; i < fanStates.Length; i++)
        {
            var key = fanStates[i].ActionKey.Value;
            if (key == "fan-dance-ii")
                fanStates[i] = fanStates[i] with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 700 };
            else if (key == "fan-dance")
                fanStates[i] = fanStates[i] with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
            else if (key is "devilment" or "flourish")
                fanStates[i] = fanStates[i] with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 };
        }
        var fanDoubleSpendFrame = baseFrame with
        {
            Header = baseFrame.Header with { SampledAtMs = 9_000 },
            Entities = aoeEntities,
            ActionStates = fanStates,
            JobGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 1, 0, false, 0) },
            Statuses = new StatusSnapshot[] { new(sim.Player.ObjectId, TechnicalFinishStatus, sim.Player.ObjectId, 15_000, 1) },
            ExecutionWindow = OpenDancerWindow(),
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(5, new AttemptId(1, 5), null, new("fan-dance-ii"), FanDanceIIId,
                    sim.Player.ObjectId, null, null, 8_700, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(fanDoubleSpendFrame, lifecycleCtx);
        var fanOgcd = ogcd(fanDoubleSpendFrame, resolverCtx);
        if (fanOgcd.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("fan-dance", fanOgcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void TimelineDancePrepLeadStartsTechnicalStepEarlyAndHoldsFarBurstWindows()
    {
        // 1. 距爆发窗 <= 6.5s 时提前起跳技巧舞步，避免无谓填充延后技巧舞步结束。
        var nearWindow = new StaticCombatTimeline(new TimelineSchedule(
            120_000, [], [], [], [new TimelineBurstWindow(4_200, 29_900, TimelineBurstMode.Allowed)]));
        var nearRun = Run(World(100), 2_000, timeline: nearWindow);
        Assert.Equal(TechnicalStepId, nearRun.First(a => a.ActionKind == ActionKind.Gcd).ActualId);

        // 2. 距爆发窗 > 6.5s 时继续保留技巧舞步，直到进入 6.5s 预跳窗口后再起跳。
        var farWindow = new StaticCombatTimeline(new TimelineSchedule(
            120_000, [], [], [], [new TimelineBurstWindow(15_000, 35_000, TimelineBurstMode.Allowed)]));
        var farRun = Run(World(100), 12_000, timeline: farWindow);
        var techCast = Assert.Single(farRun, a => a.ActualId == TechnicalStepId);
        Assert.InRange(techCast.SubmittedAtMs, 8_500, 12_000);
    }

    [Fact]
    public void BurstPotionSkipsBurstTailAndPrePullCountdownConsumesPotion()
    {
        // 1. 技巧舞步结束/进攻之探戈仅剩不足 10s 尾窗且非终战期时不浪费巧力药。
        var frozen = LoadFrozenDancerRotation();
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var sim = World(100);
        sim.Declare(SimulatedPotions.Dexterity);
        sim.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        sim.PutOnRecast(TechnicalStepId, 20_000);
        sim.PutOnRecast(DevilmentId, 0);
        sim.PutOnRecast(FlourishId, 0);
        sim.SetStatuses([new StatusSnapshot(sim.Player.ObjectId, TechnicalFinishStatus, sim.Player.ObjectId, 1_500, 1)]);

        var publisher = new CombatFramePublisher(sim, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true),
        });

        ResolverResult tailResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var openWindow = OpenDancerWindow() with { GcdRemainingMs = 1_500 };
            tailResult = ogcdHandler(frame with { ExecutionWindow = openWindow }, potionCtx);
        }));
        Assert.NotEqual("potion", tailResult.Intent.ActionKey.Value);

        // 2. 倒计时开启爆发药时于开怪前自动饮用巧力药并衔接双色标准舞步结束。
        var ally = Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps);
        var pullWorld = World(100, ally);
        pullWorld.Declare(SimulatedPotions.Dexterity);
        pullWorld.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        pullWorld.SetEncounter(pullWorld.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 16_000 });
        pullWorld.SetEntities([
            Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: false),
            PartyEntity(ally)
        ]);

        InRotation(pullWorld, mitigate: false, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;

            for (long elapsed = 0; elapsed <= 16_400; elapsed += 200)
            {
                pullWorld.Advance(200);
                if (elapsed >= 16_000 && pullWorld.Encounter.InCombat != true)
                    pullWorld.SetEncounter(pullWorld.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            var useLogIds = pullWorld.UseLog.Select(x => x.ActionId).ToArray();
            var potIndex = Array.IndexOf(useLogIds, SimulatedPotions.DexterityPotionItemId);
            var finishIndex = Array.IndexOf(useLogIds, DoubleStandardFinishId);
            Assert.True(potIndex >= 0, "Expected pre-pull Dexterity Potion when potion toggle is enabled.");
            Assert.True(finishIndex > potIndex, "Expected Double Standard Finish pull after pre-pull potion.");
            Assert.Equal(0u, pullWorld.LastFailureActionId);
            return 0;
        }, potion: true);
    }

    [Fact]
    public void StandardStepConsumesExistingLastDanceFirstAndRespectsWorldHintsDowntime()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];

        // 1. 技巧舞步冷却在 6.5s~9s 之间且已有落幕舞预备时，先打落幕舞再起标准舞步，不覆盖 540 威力。
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 112_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 112_000);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.LastDanceReadyStatus, world.Player.ObjectId, 20_000, 1)]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult beforeStandard = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            beforeStandard = gcdHandler(frame with { ExecutionWindow = OpenDancerWindow() }, new ResolverContext(1, default));
        }));
        Assert.Equal(ResolverOutcome.Execute, beforeStandard.Outcome);
        Assert.Equal("last-dance", beforeStandard.Intent.ActionKey.Value);

        // 2. 无轴战斗中 WorldHints 报告 4s 内即将停手时，止损保留标准舞步。
        world.Advance(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.SetStatuses([]);
        ResolverResult downtimeHold = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var hintFrame = frame with
            {
                ExecutionWindow = OpenDancerWindow(),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 4_000 }
            };
            downtimeHold = gcdHandler(hintFrame, new ResolverContext(1, default));
        }));
        Assert.Equal(ResolverOutcome.Execute, downtimeHold.Outcome);
        Assert.NotEqual("standard-step", downtimeHold.Intent.ActionKey.Value);
    }

    private static FrozenRotation LoadFrozenDancerRotation()
    {
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(PackageDirectory(), "DancerAI.dll"));
        var packageType = asm.GetTypes().Single(static t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private static ExecutionWindow OpenDancerWindow() => new(
        GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
        AnimationLockRemainingMs: 0, EstimatedLatencyMs: 0, SafetyMarginMs: 0,
        WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
        ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
        RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true,
        CanSubmitOgcd: true, SecondHalfOpen: false, ClosedForCycle: false);

    internal static string PackageDirectory() =>
        Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);

    internal static void InstallPackageInto(string acrRootDirectory)
    {
        var sourceRoot = PackageDirectory();
        var destination = Path.Combine(acrRootDirectory, PackageFolder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }
    }

    private static SimulatedCombatWorld World(byte level = 100, params PartyMemberSnapshot[] allies)
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
        var world = new SimulatedCombatWorld();
        world.DeclareProcSeed(1);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Dancer, Level = 100, Role = JobRole.RangedDps });
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.DeclareRateModifiers([.. pack.World.RateModifiers]);
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        world.SetParty(allies);
        world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true), .. allies.Select(PartyEntity)]);
        return world;
    }

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, bool mitigate = false,
        bool burstEnabled = true, bool aoeEnabled = true, ICombatTimeline? timeline = null, bool potion = false) =>
        InRotation(world, mitigate, (host, combat, _) =>
        {
            combat.IsBurstEnabled = burstEnabled;
            combat.IsAoeEnabled = aoeEnabled;
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                if (world.Encounter.InCombat == true && (timeline is not null || world.Encounter.CombatElapsedMs is not null))
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts, attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        }, timeline, potion);

    private static T InRotation<T>(SimulatedCombatWorld world, bool mitigate,
        Func<MockDalamudHost, ICombatRoutineService, IRotationCallbackHost, T> run, ICombatTimeline? timeline = null, bool potion = false)
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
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
            InstallPackageInto(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            var configuration = App.Resolve<Configuration>();
            configuration.TargetSelector.Enabled = false;
            configuration.CombatRoutine.AutoMitigation = mitigate;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.True(ui.SetControl("potion", SettingValue.FromBool(potion)));
            ui.PublishFrame();
            host.MockFramework.TriggerFrame();
            return run(host, combat, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation).Rotation);
        }
        finally
        {
            core.Dispose();
        }
    }

    private static PartyMemberSnapshot Ally(ulong id, byte slot, JobId job, JobRole role) =>
        new(slot, id, job, 100, 100_000, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(2 + slot, 0, 0), Role = role };

    private static SimEntity Self() => Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000);

    private static SimEntity Hostile(ulong id, float x, bool dummy = false) =>
        Entity(id, CombatEntityCategory.Hostile, new Vector3(x, 0, 0), 100_000, dummy);

    private static SimEntity PartyEntity(PartyMemberSnapshot member) =>
        Entity(member.ObjectId, CombatEntityCategory.PartyMember, member.PositionYalms!.Value, member.CurrentHp!.Value);

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp, bool dummy = false, bool inCombat = true) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, hp == 0, inCombat, hp, Math.Max(100_000, hp),
            10_000, 10_000, null, IsDummy: dummy), $"Actor {id}");

    private sealed class ProbeSink : Jobs.IJobProbeSink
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

    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    private sealed class TestCallbackContext : ICallbackContext
    {
        public long ExecutionEpoch => 0;
        public InvocationIdentity Invocation => default;
        public bool TryGetSetting(string key, out SettingValue value)
        {
            value = SettingValue.FromBool(true);
            return true;
        }
    }
}
