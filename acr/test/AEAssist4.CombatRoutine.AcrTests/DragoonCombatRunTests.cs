using System.Numerics;
using System.Runtime.Loader;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulation.Melee;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过动态包加载与宿主调度验证龙骑士 1–100 级循环、苍天龙血、爆发与减伤命令全链路行为。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class DragoonCombatRunTests
{
    private const ulong Enemy = 10;
    private const string PackageFolder = "DragoonAI";
    private const string RotationKey = "AEAssist.ACR.DragoonAI::ai.drg";

    private const uint TrueThrustId = 75;
    private const uint VorpalThrustId = 78;
    private const uint LifeSurgeId = 83;
    private const uint FullThrustId = 84;
    private const uint LanceChargeId = 85;
    private const uint DoomSpikeId = 86;
    private const uint DisembowelId = 87;
    private const uint ChaosThrustId = 88;
    private const uint PiercingTalonId = 90;
    private const uint JumpId = 92;
    private const uint DragonfireDiveId = 96;
    private const uint FangAndClawId = 3554;
    private const uint GeirskogulId = 3555;
    private const uint WheelingThrustId = 3556;
    private const uint BattleLitanyId = 3557;
    private const uint SonicThrustId = 7397;
    private const uint MirageDiveId = 7399;
    private const uint NastrondId = 7400;
    private const uint CoerthanTormentId = 16477;
    private const uint HighJumpId = 16478;
    private const uint RaidenThrustId = 16479;
    private const uint StardiverId = 16480;
    private const uint DraconianFuryId = 25770;
    private const uint HeavensThrustId = 25771;
    private const uint ChaoticSpringId = 25772;
    private const uint WyrmwindThrustId = 25773;
    private const uint DrakesbaneId = 36952;
    private const uint RiseOfTheDragonId = 36953;
    private const uint LanceBarrageId = 36954;
    private const uint SpiralBlowId = 36955;
    private const uint StarcrossId = 36956;
    private const uint TrueNorthId = 7546;
    private const uint ArmsLengthId = 7548;
    private const uint FeintId = 7549;

    private const uint LifeSurgeStatus = 116;
    private const uint BattleLitanyStatus = 786;
    private const uint FeintStatus = 1195;
    private const uint LanceChargeStatus = 1864;
    private const uint PowerSurgeStatus = 2720;
    private const uint StarcrossReadyStatus = 3846;

    [Fact]
    public void JobDefinitionExposesMatchingFactsHashGaugeClientTimelineFieldsAndProbe()
    {
        var pack = JobCatalog.For(JobId.Dragoon)!;
        Assert.Equal("dragoon", pack.Id);
        Assert.Equal(JobId.Dragoon, pack.Job);
        Assert.Equal(JobGaugeKind.Dragoon, pack.GaugeKind);

        Assert.Equal(AEAssist4.Jobs.Dragoon.DragoonJobFacts.ComputeFactsHash(), pack.FactsHash);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Dragoon, Level = 100, Role = JobRole.MeleeDps });
        world.DeclareRange(pack.World.ActionsForLevel(100));
        world.SetGauge(new(JobGaugeKind.Dragoon, 1, null)
        {
            Dragoon = new(1, 2, true, 15_000)
        });

        Assert.True(world.TryReadGauge(out var payload));
        Assert.True(pack.Client.TryReadTimelineField(payload, "eyeCount", out var eyes));
        Assert.Equal(1, eyes);
        Assert.True(pack.Client.TryReadTimelineField(payload, "firstmindsFocus", out var focus));
        Assert.Equal(2, focus);
        Assert.True(pack.Client.TryReadTimelineField(payload, "lifeActive", out var life));
        Assert.Equal(1, life);
        Assert.True(pack.Client.TryReadTimelineField(payload, "lifeRemainingMs", out var lifeMs));
        Assert.Equal(15_000, lifeMs);
        Assert.False(pack.Client.TryReadTimelineField(default, "firstmindsFocus", out _));

        var sink = new ProbeSink();
        pack.Client.CreateProbeTracker().Observe(new() { Trigger = JobProbeTrigger.Frame, HasGauge = true, Gauge = payload }, sink);
        Assert.Contains("gauge=Dragoon | eyeCount=1 | firstmindsFocus=2 | lifeActive=1 | lifeRemainingMs=15000",
            Assert.Single(sink.Rows));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(2_000, true)]
    public void IdleDummyOnlyReceivesPiercingTalonAtCountdownEnd(int? countdownMs, bool shouldPull)
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = countdownMs });
        var dummy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(0, 0, 12), 100_000, dummy: true);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000),
            dummy with { Snapshot = dummy.Snapshot with { InCombat = false } }
        ]);

        var attempts = Run(world, 1_900);
        if (!shouldPull)
        {
            Assert.Empty(attempts);
            return;
        }

        var opener = Assert.Single(attempts);
        Assert.Equal(PiercingTalonId, opener.ActualId);
        Assert.InRange(opener.SubmittedAtMs, 1_500, 1_999);
    }

    [Fact]
    public void PullWindowOpenWithoutCountdownPullUnblocksOpeningAttack()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var emptyCtx = new ResolverContext(1, default);
        var dummy = new EntitySnapshot[]
        {
            new(7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
                false, false, null, null, true, true, false, false, 100_000, 100_000, 0, 0, null, IsDummy: true)
        };
        var gcd = frozen.ResolverHandlers["Gcd:dragoon-gcd"];

        var idleFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0), inCombat: false, targetInCombat: false, entities: dummy);
        frozen.Update?.Invoke(idleFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(idleFrame, emptyCtx).Outcome);

        var activeCountdownFrame = idleFrame with
        {
            Encounter = idleFrame.Encounter with { CountdownRemainingMs = 800 },
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 800 },
        };
        frozen.Update?.Invoke(activeCountdownFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.StopLane, gcd(activeCountdownFrame, emptyCtx).Outcome);

        var pullWindowFrame = idleFrame with
        {
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = null }
        };
        frozen.Update?.Invoke(pullWindowFrame, lifecycleCtx);
        var decision = gcd(pullWindowFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("true-thrust", decision.Intent.ActionKey.Value);

        var zeroCountdownFrame = idleFrame with
        {
            Encounter = idleFrame.Encounter with { CountdownRemainingMs = 0 },
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 0 }
        };
        frozen.Update?.Invoke(zeroCountdownFrame, lifecycleCtx);
        var zeroDecision = gcd(zeroCountdownFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, zeroDecision.Outcome);
        Assert.Equal("true-thrust", zeroDecision.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(5, new uint[] { TrueThrustId, VorpalThrustId, TrueThrustId }, null)]
    [InlineData(35, new uint[] { TrueThrustId, DisembowelId, TrueThrustId }, LanceChargeId)]
    [InlineData(60, new uint[] { TrueThrustId, DisembowelId, ChaosThrustId, WheelingThrustId }, GeirskogulId)]
    [InlineData(100, new uint[] { TrueThrustId, SpiralBlowId, ChaoticSpringId, WheelingThrustId, DrakesbaneId }, GeirskogulId)]
    public void LevelSyncChoosesAvailableComboAndBurstActions(byte level, uint[] expectedGcds, uint? expectedOgcd)
    {
        var world = World(level);
        var attempts = Run(world, 15_000);
        var gcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();
        Assert.Equal(expectedGcds, gcds.Take(expectedGcds.Length));
        if (expectedOgcd is { } ogcd)
            Assert.Contains(attempts, a => a.ActualId == ogcd);
    }

    [Fact]
    public void AlternatingFiveStepLoopBuildsFirstmindsFocusAndFiresWyrmwindThrust()
    {
        var world = World();
        var attempts = Run(world, 32_000);
        var gcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();

        Assert.Equal(
            new[]
            {
                TrueThrustId, SpiralBlowId, ChaoticSpringId, WheelingThrustId, DrakesbaneId,
                RaidenThrustId, LanceBarrageId, HeavensThrustId, FangAndClawId, DrakesbaneId,
                RaidenThrustId
            },
            gcds.Take(11));

        Assert.Contains(attempts, a => a.ActualId == WyrmwindThrustId);
        Assert.True(world.TryGetStatus(PowerSurgeStatus, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void OpeningLifeSurgesBuffOnlyHeavyFinishers()
    {
        var attempts = Run(World(), 23_000);
        var boosted = attempts.Where(a => a.ActualId == LifeSurgeId)
            .Select(surge => attempts.First(a => a.ActionKind == ActionKind.Gcd && a.SubmittedAtMs > surge.SubmittedAtMs).ActualId);
        Assert.Equal(new[] { DrakesbaneId, HeavensThrustId }, boosted);
    }

    [Fact]
    public void LifeSurgeCoversCoerthanTormentBeyondMeleeRange()
    {
        var attempts = Run(World(enemies: 3, distance: 6f), 8_000, burstEnabled: false);
        var surge = Assert.Single(attempts, a => a.ActualId == LifeSurgeId);
        Assert.Equal(CoerthanTormentId, attempts.First(a => a.ActionKind == ActionKind.Gcd && a.SubmittedAtMs > surge.SubmittedAtMs).ActualId);
    }

    [Fact]
    public void GeirskogulActivatesLifeOfTheDragonAndEnablesNastrondStardiverStarcross()
    {
        var world = World();
        var attempts = Run(world, 25_000);

        Assert.Contains(attempts, a => a.ActualId == LanceChargeId);
        Assert.Contains(attempts, a => a.ActualId == BattleLitanyId);
        var geir = Assert.Single(attempts, a => a.ActualId == GeirskogulId);
        var nastrond = Assert.Single(attempts, a => a.ActualId == NastrondId);
        var stardiver = Assert.Single(attempts, a => a.ActualId == StardiverId);
        var starcross = Assert.Single(attempts, a => a.ActualId == StarcrossId);
        var dfd = Assert.Single(attempts, a => a.ActualId == DragonfireDiveId);
        var rise = Assert.Single(attempts, a => a.ActualId == RiseOfTheDragonId);
        var jump = Assert.Single(attempts, a => a.ActualId == HighJumpId);
        var mirage = Assert.Single(attempts, a => a.ActualId == MirageDiveId);

        Assert.True(geir.SubmittedAtMs < nastrond.SubmittedAtMs);
        Assert.True(geir.SubmittedAtMs < stardiver.SubmittedAtMs);
        Assert.True(stardiver.SubmittedAtMs < starcross.SubmittedAtMs);
        Assert.True(dfd.SubmittedAtMs < rise.SubmittedAtMs);
        Assert.True(jump.SubmittedAtMs < mirage.SubmittedAtMs);
        Assert.Contains(attempts, a => a.ActualId == LifeSurgeId);
    }

    [Fact]
    public void WorldAppliesLifeOfTheDragonDamageAndLifeSurgeGuaranteesOnlyCrit()
    {
        var world = World();
        world.SetHitRates(new SimulatedHitRates(0, 1.5, 0, 1.25));
        var target = ResolvedActionTarget.ForObjectId(Enemy);

        Assert.True(world.TryUseAction(TrueThrustId, MemActionKind.Action, target).Succeeded, world.LastFailureReason);
        var baseDamage = world.LastDamageAmount;
        world.Advance(2_500);

        Assert.True(world.TryUseAction(LifeSurgeId, MemActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded,
            world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryUseAction(TrueThrustId, MemActionKind.Action, target).Succeeded, world.LastFailureReason);
        Assert.True(world.LastDamageWasCritical);
        Assert.False(world.LastDamageWasDirectHit);
        Assert.True(world.LastDamageAmount > baseDamage);
        world.Advance(2_500);

        Assert.True(world.TryUseAction(GeirskogulId, MemActionKind.Action, target).Succeeded, world.LastFailureReason);
        Assert.True(world.TryReadGauge(out var payload));
        Assert.True(payload.Dragoon?.IsLifeOfTheDragonActive);
        world.Advance(1_000);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Dragoon.DragoonJobFacts.LifeOfTheDragonStatus, (uint)world.Player.ObjectId, out _));

        var weightedBefore = world.WeightedDirectPotency;
        Assert.True(world.TryUseAction(TrueThrustId, MemActionKind.Action, target).Succeeded, world.LastFailureReason);
        Assert.True(world.LastDamageAmount > baseDamage);
        Assert.Equal(230f * AEAssist4.Jobs.Dragoon.DragoonJobFacts.LifeOfTheDragonDamageMultiplier,
            world.WeightedDirectPotency - weightedBefore, precision: 2);
    }

    [Fact]
    public void WorldModelsLifeOfTheDragonDotSnapshotBloodbathPotionAndEnhancedPiercingTalon()
    {
        var pack = JobCatalog.For(JobId.Dragoon)!;
        var world = World();
        world.SetHitRates(new SimulatedHitRates(0, 1.5, 0, 1.25));
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(Enemy);

        // 1. Geirskogul applies Life of the Dragon (3177) alongside Nastrond Ready (3844), scaling Chaotic Spring DoT ticks by 1.15x.
        Assert.True(world.TryUseAction(GeirskogulId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Dragoon.DragoonJobFacts.LifeOfTheDragonStatus, (uint)world.Player.ObjectId, out var lifeRemainingMs));
        Assert.True(lifeRemainingMs > 19_000);
        Assert.True(world.TryUseAction(TrueThrustId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(2_500);
        Assert.True(world.TryUseAction(SpiralBlowId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(2_500);
        var weightedDotBefore = world.WeightedDotPotency;
        Assert.True(world.TryUseAction(ChaoticSpringId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(3_500);
        var dotDelta = world.WeightedDotPotency - weightedDotBefore;
        // Power Surge (1.10) * Life of the Dragon (1.15) * 45 potency per tick
        Assert.Equal(45f * 1.10f * 1.15f, dotDelta, precision: 2);

        // 2. Bloodbath applies status 84 for 20s.
        Assert.True(world.TryUseAction(AEAssist4.Jobs.Dragoon.DragoonJobFacts.BloodbathId, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Dragoon.DragoonJobFacts.BloodbathStatus, (uint)world.Player.ObjectId, out var bloodbathRemainingMs));
        Assert.InRange(bloodbathRemainingMs, 19_000, 20_000);

        // 3. Elusive Jump grants Enhanced Piercing Talon (1870), Piercing Talon deals 350 base potency and consumes 1870.
        Assert.True(world.TryUseAction(AEAssist4.Jobs.Dragoon.DragoonJobFacts.ElusiveJumpId, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(1_000);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Dragoon.DragoonJobFacts.EnhancedPiercingTalonStatus, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryUseAction(PiercingTalonId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.Contains(world.DamageLog, e => e.SourceId == PiercingTalonId && Math.Abs(e.Potency - 350f) < 0.01f);
        Assert.False(world.TryGetStatus(AEAssist4.Jobs.Dragoon.DragoonJobFacts.EnhancedPiercingTalonStatus, (uint)world.Player.ObjectId, out _));

        // 4. Potion (Strength 49234) applies status 49 (30s) and grants 1.10x damage.
        world.Advance(700);
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        Assert.True(world.TryUseAction(potion.ActionId, MemActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(1_600);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medicatedRemainingMs));
        Assert.InRange(medicatedRemainingMs, 28_000, 30_000);
    }

    [Theory]
    [InlineData(3, true, new uint[] { DoomSpikeId, SonicThrustId, CoerthanTormentId, DraconianFuryId })]
    [InlineData(2, true, new uint[] { TrueThrustId, SpiralBlowId, ChaoticSpringId })]
    [InlineData(3, false, new uint[] { TrueThrustId, SpiralBlowId, ChaoticSpringId })]
    public void LineAoeActivatesAtThreeTargetsAndRespectsAoeToggle(int enemyCount, bool aoeEnabled, uint[] expectedGcds)
    {
        var world = World(enemies: enemyCount);
        var attempts = Run(world, 12_000, aoeEnabled: aoeEnabled);
        var gcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();
        Assert.Equal(expectedGcds, gcds.Take(expectedGcds.Length));
    }

    [Fact]
    public void StandardizedCommandsAndFeintMitigationWorkAndRespectCoverage()
    {
        var pack = JobCatalog.For(JobId.Dragoon)!;
        var packageDir = PackageDirectory();
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(packageDir, "DragoonAI.dll"));
        var packageType = asm.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var rotation = package.CreateRotation(info.RotationId);
        var manifest = AcrCapabilityExporter.FromRotation(info, rotation, pack);
        var frozen = rotation.Freeze();

        string[] expectedCommands = ["mit.party.feint", "util.true_north", "util.anti_kb"];
        foreach (var cmd in expectedCommands)
        {
            Assert.Contains(cmd, manifest.CommandNames);
            Assert.True(frozen.CommandHandlers.ContainsKey(cmd), $"Missing command handler for '{cmd}'.");
            Assert.NotNull(frozen.Commands.Single(c => c.Name == cmd).Spec);
        }

        var world = World();
        InRotation(world, mitigate: true, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            world.Advance(100);
            host.MockFramework.TriggerFrame();
            var frame = combat.Snapshot.LastFrame;
            var emptyCtx = new NamedCommandContext(0, default);
            var callbackCtx = new TestCallbackContext();

            var feintCmd = frozen.CommandHandlers["mit.party.feint"](frame, emptyCtx);
            Assert.Equal(NamedCommandOutcome.Execute, feintCmd.Outcome);
            Assert.Equal("feint", feintCmd.Intent.ActionKey.Value);

            var tnCmd = frozen.CommandHandlers["util.true_north"](frame, emptyCtx);
            Assert.Equal(NamedCommandOutcome.Execute, tnCmd.Outcome);
            Assert.Equal("true-north", tnCmd.Intent.ActionKey.Value);

            var kbCmd = frozen.CommandHandlers["util.anti_kb"](frame, emptyCtx);
            Assert.Equal(NamedCommandOutcome.Execute, kbCmd.Outcome);
            Assert.Equal("arms-length", kbCmd.Intent.ActionKey.Value);

            var mitigation = frozen.Mitigation!(frame, callbackCtx,
                new MitigationRequest(Enemy, 1, frame.Header.SampledAtMs + 2_000));
            Assert.NotNull(mitigation);
            Assert.Equal("feint", mitigation.Value.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(Enemy), mitigation.Value.Target);

            var coveredFrame = frame with
            {
                Statuses = new StatusSnapshot[] { new(Enemy, FeintStatus, 2, 5_000, 1) },
                StatusIndex = default
            };
            Assert.Null(frozen.Mitigation(coveredFrame, callbackCtx,
                new MitigationRequest(Enemy, 1, frame.Header.SampledAtMs + 2_000)));
            return true;
        });
    }

    [Fact]
    public void PackageOutputIsCleanAndLocalizationKeysMatchSymmetrically()
    {
        var dir = PackageDirectory();
        Assert.True(Directory.Exists(dir), $"Built package directory not found: {dir}");
        Assert.True(File.Exists(Path.Combine(dir, "DragoonAI.dll")));
        Assert.True(File.Exists(Path.Combine(dir, "AEAssist4.ACR.Common.dll")));
        Assert.True(File.Exists(Path.Combine(dir, "timeline-api.md")));
        Assert.True(File.Exists(Path.Combine(dir, "timeline-api.json")));

        var files = Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .ToArray();
        Assert.DoesNotContain("AEAssist4.CombatRoutine.Contracts.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.Jobs.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.ImGuiEx.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(files, f => f is not null && f.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase));

        var srcDir = Path.Combine(RepositoryRoots.OutputRoot(), "acr", "src", "AEAssist.ACR.DragoonAI", "loc");
        using var zh = JsonDocument.Parse(File.ReadAllText(Path.Combine(srcDir, "zh-CN.json")));
        using var en = JsonDocument.Parse(File.ReadAllText(Path.Combine(srcDir, "en.json")));
        var zhKeys = zh.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var enKeys = en.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(zhKeys, enKeys);
        Assert.NotEmpty(zhKeys);
    }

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

    private static SimulatedCombatWorld World(byte level = 100, int enemies = 1, float distance = 2.5f)
    {
        var pack = JobCatalog.For(JobId.Dragoon)!;
        var world = new SimulatedCombatWorld();
        world.DeclareProcSeed(1);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Dragoon, Level = 100, Role = JobRole.MeleeDps });
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.DeclareRateModifiers([.. pack.World.RateModifiers]);
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);

        var hostiles = Enumerable.Range(0, enemies).Select(index =>
            Entity(Enemy + (ulong)index, CombatEntityCategory.Hostile, new Vector3(0, 0, distance + index * 1.5f), 100_000, dummy: index == 0));
        world.SetEntities([Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000), .. hostiles]);
        return world;
    }

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp, bool dummy = false) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, false, true, hp, Math.Max(100_000, hp),
            10_000, 10_000, null, IsDummy: dummy), $"Actor {id}");

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, bool mitigate = false,
        bool burstEnabled = true, bool aoeEnabled = true, ICombatTimeline? timeline = null) =>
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
        }, timeline);

    private static T InRotation<T>(SimulatedCombatWorld world, bool mitigate,
        Func<MockDalamudHost, ICombatRoutineService, IRotationCallbackHost, T> run, ICombatTimeline? timeline = null)
    {
        var pack = JobCatalog.For(JobId.Dragoon)!;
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
            host.MockFramework.TriggerFrame();
            return run(host, combat, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation).Rotation);
        }
        finally
        {
            core.Dispose();
        }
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

    [Fact]
    public void NativeUnreachableOverridesGeometryAtMeleeRangeAndFallsBackToPiercingTalon()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new DragoonGauge(0, 0, false, 0);
        var meleeEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);

        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, entities: [meleeEntity]);
        var wrapped = new ReachabilityFrame(frame, (key, _) => key.Value == "piercing-talon" ? true : false);
        frozen.Update?.Invoke(wrapped, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:dragoon-gcd"](wrapped, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("piercing-talon", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void AutoRangedFillerAndAutoDamageDashTogglesSuppressFallbackAndDives()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var defaultCtx = new ResolverContext(1, default);
        var fillerOffCtx = new ResolverContext(1, default,
            new Dictionary<string, SettingValue> { [MobilitySettingKeys.AutoRangedFiller] = SettingValue.FromBool(false) });
        var dashOffCtx = new ResolverContext(1, default,
            new Dictionary<string, SettingValue> { [MobilitySettingKeys.AutoDamageDash] = SettingValue.FromBool(false) });

        // 脱离近战且关闭 auto-ranged-filler 时抑制战斗中贯穿尖。
        var farEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 8f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);
        var rangedFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            entities: [farEntity]);
        frozen.Update?.Invoke(rangedFrame, lifecycleCtx);
        Assert.Equal("piercing-talon", frozen.ResolverHandlers["Gcd:dragoon-gcd"](rangedFrame, defaultCtx).Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:dragoon-gcd"](rangedFrame, fillerOffCtx).Outcome);

        // 关闭 auto-damage-dash 时同时抑制龙炎冲与坠星冲（包括龙血临期抢救路径）。
        var meleeEntity = farEntity with { PositionYalms = new Vector3(0f, 0f, 2f) };
        var diveFrame = BuildResolverFrame(
            frozen.ActionCatalog,
            new DragoonGauge(0, 0, true, 5_000),
            inCombat: true,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1), new(1, BattleLitanyStatus, 1, 15_000, 1)],
            canSubmitGcd: false,
            canSubmitOgcd: true,
            entities: [meleeEntity],
            actionOverride: state => state.CanonicalId is DragonfireDiveId or StardiverId
                ? state with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 });
        frozen.Update?.Invoke(diveFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](diveFrame, defaultCtx).Outcome);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](diveFrame, dashOffCtx).Outcome);
    }

    [Fact]
    public void PrecombatTeammatePullUsesRaidenThrustAndDraconianFuryWithDraconianFire()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new DragoonGauge(0, 0, false, 0);
        const uint draconianFireStatus = 1863;

        var singleFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false,
            statuses: [new(1, draconianFireStatus, 1, 20_000, 1)],
            targetInCombat: true);
        frozen.Update?.Invoke(singleFrame, lifecycleCtx);
        var singleDecision = frozen.ResolverHandlers["Gcd:dragoon-gcd"](singleFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, singleDecision.Outcome);
        Assert.Equal("raiden-thrust", singleDecision.Intent.ActionKey.Value);

        var pack = BuildLineHostilePack(3, inCombat: true);
        var packFuryFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false,
            statuses: [new(1, draconianFireStatus, 1, 20_000, 1)],
            entities: pack);
        frozen.Update?.Invoke(packFuryFrame, lifecycleCtx);
        var packFuryDecision = frozen.ResolverHandlers["Gcd:dragoon-gcd"](packFuryFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, packFuryDecision.Outcome);
        Assert.Equal("draconian-fury", packFuryDecision.Intent.ActionKey.Value);

        var packSpikeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false, entities: pack);
        frozen.Update?.Invoke(packSpikeFrame, lifecycleCtx);
        var packSpikeDecision = frozen.ResolverHandlers["Gcd:dragoon-gcd"](packSpikeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, packSpikeDecision.Outcome);
        Assert.Equal("doom-spike", packSpikeDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonTrashDyingPackHoldsBurstAndChaosDotAndReservesSecondLifeSurgeCharge()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new DragoonGauge(0, 0, false, 0);
        var dyingPack = BuildLineHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);
        var healthyPack = BuildLineHostilePack(3, inCombat: true, hp: 100_000, maxHp: 100_000);

        static ActionStateSnapshot LifeSurgeCharges(ActionStateSnapshot state, byte charges, long nextChargeMs = 0, bool burstOnCd = false)
        {
            if (state.ActionKey.Value == "life-surge")
                return state with { CurrentCharges = charges, MaximumCharges = 2, NextChargeRemainingMs = nextChargeMs };
            if (burstOnCd && state.ActionKey.Value is "lance-charge" or "battle-litany" or "geirskogul"
                or "stardiver" or "jump" or "mirage-dive" or "wyrmwind-thrust")
                return state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 45_000 };
            return state;
        }

        var dyingBurstFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            comboLastActionId: SonicThrustId,
            actionOverride: s => LifeSurgeCharges(s, 2));
        frozen.Update?.Invoke(dyingBurstFrame, lifecycleCtx);
        var dyingBurstDecision = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](dyingBurstFrame, resolverCtx);
        if (dyingBurstDecision.Outcome == ResolverOutcome.Execute)
        {
            Assert.DoesNotContain(dyingBurstDecision.Intent.ActionKey.Value,
                new[] { "lance-charge", "battle-litany", "geirskogul", "dragonfire-dive", "life-surge" });
        }

        var dyingDfdSurgeFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 12_000), inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            comboLastActionId: SonicThrustId,
            actionOverride: s => LifeSurgeCharges(s, 2, burstOnCd: true));
        frozen.Update?.Invoke(dyingDfdSurgeFrame, lifecycleCtx);
        var dyingDfdSurgeDecision = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](dyingDfdSurgeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, dyingDfdSurgeDecision.Outcome);

        var dyingSingle = BuildLineHostilePack(1, inCombat: true, hp: 20_000, maxHp: 100_000);
        var dyingDotFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: true, canSubmitOgcd: false,
            isDungeon: true, inBossBattle: false, entities: dyingSingle,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            comboLastActionId: TrueThrustId);
        frozen.Update?.Invoke(dyingDotFrame, lifecycleCtx);
        var dyingDotDecision = frozen.ResolverHandlers["Gcd:dragoon-gcd"](dyingDotFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, dyingDotDecision.Outcome);
        Assert.Equal("vorpal-thrust", dyingDotDecision.Intent.ActionKey.Value);

        var healthyOneChargeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: healthyPack,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            comboLastActionId: SonicThrustId,
            actionOverride: s =>
            {
                var modified = LifeSurgeCharges(s, 1, nextChargeMs: 30_000, burstOnCd: true);
                return modified.ActionKey.Value == "dragonfire-dive"
                    ? modified with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 45_000 }
                    : modified;
            });
        frozen.Update?.Invoke(healthyOneChargeFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](healthyOneChargeFrame, resolverCtx).Outcome);

        var healthyTwoChargeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: healthyPack,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            comboLastActionId: SonicThrustId,
            actionOverride: s =>
            {
                var modified = LifeSurgeCharges(s, 2, burstOnCd: true);
                return modified.ActionKey.Value == "dragonfire-dive"
                    ? modified with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 45_000 }
                    : modified;
            });
        frozen.Update?.Invoke(healthyTwoChargeFrame, lifecycleCtx);
        var healthyTwoDecision = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](healthyTwoChargeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, healthyTwoDecision.Outcome);
        Assert.Equal("life-surge", healthyTwoDecision.Intent.ActionKey.Value);

        var bossEntity = new EntitySnapshot[]
        {
            new(7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 200_000, 1_000_000, 0, 0, null)
            { IsBoss = true }
        };
        var bossFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: true, entities: bossEntity,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            comboLastActionId: LanceBarrageId,
            actionOverride: s => LifeSurgeCharges(s, 1, nextChargeMs: 30_000, burstOnCd: true));
        frozen.Update?.Invoke(bossFrame, lifecycleCtx);
        var bossDecision = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](bossFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, bossDecision.Outcome);
        Assert.Equal("life-surge", bossDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonTrashNeverUsesDragonfireDiveButBossStillDoes()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new DragoonGauge(0, 0, true, 12_000);

        // 除龙炎冲外全部能力技压进长冷却，隔离出龙炎冲这一条规则。
        static ActionStateSnapshot OnlyDragonfireDive(ActionStateSnapshot state) =>
            state.ActionKey.Value == "dragonfire-dive"
                ? state
                : state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 45_000 };

        var pack = BuildLineHostilePack(3, inCombat: true, hp: 100_000, maxHp: 100_000);
        var trashFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: pack,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            comboLastActionId: SonicThrustId,
            actionOverride: OnlyDragonfireDive);
        frozen.Update?.Invoke(trashFrame, lifecycleCtx);
        var trashDecision = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](trashFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, trashDecision.Outcome);

        // 同一组就绪条件放到四人本首领战：龙炎冲照常使用，证明门控只落在小怪阶段。
        var boss = new EntitySnapshot[]
        {
            new(7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 200_000, 1_000_000, 0, 0, null)
            { IsBoss = true }
        };
        var bossFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: true, entities: boss,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            comboLastActionId: SonicThrustId,
            actionOverride: OnlyDragonfireDive);
        frozen.Update?.Invoke(bossFrame, lifecycleCtx);
        var bossDecision = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](bossFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, bossDecision.Outcome);
        Assert.Equal("dragonfire-dive", bossDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void EmptyResolverContextFallsBackWithoutThrowing()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var emptyCtx = new ResolverContext(1, default);
        var gauge = new DragoonGauge(0, 0, false, 0);

        var combatFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: true, canSubmitOgcd: true,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)]);
        frozen.Update?.Invoke(combatFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Gcd:dragoon-gcd"](combatFrame, emptyCtx).Outcome);
        Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](combatFrame, emptyCtx).Outcome);
    }

    [Fact]
    public void FeintCommandRespectsNativeReachability()
    {
        var frozen = LoadFrozenRotation();
        var emptyCtx = new NamedCommandContext(0, default);
        var gauge = new DragoonGauge(0, 0, false, 0);

        var closeEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);
        var closeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, entities: new[] { closeEntity });
        var blockedFrame = new ReachabilityFrame(closeFrame, (key, _) => key.Value == "feint" ? false : null);
        Assert.Equal(NamedCommandOutcome.Rejected, frozen.CommandHandlers["mit.party.feint"](blockedFrame, emptyCtx).Outcome);

        var farEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 15f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);
        var farFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, entities: new[] { farEntity });
        var allowedFrame = new ReachabilityFrame(farFrame, (key, _) => key.Value == "feint" ? true : null);
        var executed = frozen.CommandHandlers["mit.party.feint"](allowedFrame, emptyCtx);
        Assert.Equal(NamedCommandOutcome.Execute, executed.Outcome);
        Assert.Equal("feint", executed.Intent.ActionKey.Value);
    }

    [Fact]
    public void MovementProtectionHoldsJumpsWhileMovingAndEnforcesStardiverSingleWeave()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var defaultCtx = new ResolverContext(1, default);
        var allowJumpMovingCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            ["hold-jump-moving"] = SettingValue.FromBool(false)
        });

        static ActionStateSnapshot CoreBuffsOnCooldown(ActionStateSnapshot s) =>
            s.ActionKey.Value is "lance-charge" or "battle-litany" or "geirskogul"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
                : s;

        var movingFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 15_000),
            inCombat: true, nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[]
            {
                new(1, PowerSurgeStatus, 1, 20_000, 1),
                new(1, LanceChargeStatus, 1, 15_000, 1),
                new(1, BattleLitanyStatus, 1, 15_000, 1)
            },
            actionOverride: CoreBuffsOnCooldown,
            isMoving: true);
        frozen.Update?.Invoke(movingFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](movingFrame, defaultCtx).Outcome);

        var allowMovingDecision = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](movingFrame, allowJumpMovingCtx);
        Assert.Equal(ResolverOutcome.Execute, allowMovingDecision.Outcome);
        Assert.Equal("stardiver", allowMovingDecision.Intent.ActionKey.Value);

        var expiringLifeMovingFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 4_000),
            inCombat: true, nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, PowerSurgeStatus, 1, 20_000, 1) },
            actionOverride: CoreBuffsOnCooldown,
            isMoving: true);
        frozen.Update?.Invoke(expiringLifeMovingFrame, lifecycleCtx);
        var rescueDecision = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](expiringLifeMovingFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, rescueDecision.Outcome);
        Assert.Equal("stardiver", rescueDecision.Intent.ActionKey.Value);

        // 2nd weave slot holds Stardiver; slot 2 after Stardiver holds non-urgent oGCDs for single-weave safety.
        var secondSlotFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 15_000),
            inCombat: true, nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[]
            {
                new(1, PowerSurgeStatus, 1, 20_000, 1),
                new(1, LanceChargeStatus, 1, 15_000, 1),
                new(1, BattleLitanyStatus, 1, 15_000, 1)
            },
            actionOverride: s => s.ActionKey.Value is "dragonfire-dive" or "jump"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
                : CoreBuffsOnCooldown(s),
            confirmedWeaveCount: 1);
        frozen.Update?.Invoke(secondSlotFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](secondSlotFrame, defaultCtx).Outcome);

        const uint nastrondReadyStatus = 3844;
        var postStardiverFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 15_000),
            inCombat: true, nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[]
            {
                new(1, PowerSurgeStatus, 1, 20_000, 1),
                new(1, LanceChargeStatus, 1, 15_000, 1),
                new(1, BattleLitanyStatus, 1, 15_000, 1),
                new(1, nastrondReadyStatus, 1, 15_000, 1)
            },
            actionOverride: s =>
            {
                if (s.ActionKey.Value == "stardiver")
                    return s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 29_200 };
                return CoreBuffsOnCooldown(s);
            },
            confirmedWeaveCount: 1);
        frozen.Update?.Invoke(postStardiverFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](postStardiverFrame, defaultCtx).Outcome);
    }

    [Fact]
    public void CoreBuffWaitAndMirageDiveAlignToLanceChargeAndGeirskogulWindows()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        const uint diveReadyStatus = 1243;
        const uint nastrondReadyStatus = 3844;

        var waitLitanyFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 18_000),
            inCombat: true, nowMs: 3_000, combatElapsedMs: 3_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[]
            {
                new(1, PowerSurgeStatus, 1, 28_000, 1),
                new(1, LanceChargeStatus, 1, 18_000, 1),
                new(1, nastrondReadyStatus, 1, 18_000, 1)
            },
            actionOverride: s => s.ActionKey.Value is "lance-charge" or "geirskogul"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 58_000 }
                : s);
        frozen.Update?.Invoke(waitLitanyFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](waitLitanyFrame, resolverCtx).Outcome);

        var alignMirageFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 53_000, combatElapsedMs: 53_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[]
            {
                new(1, PowerSurgeStatus, 1, 20_000, 1),
                new(1, diveReadyStatus, 1, 14_000, 1)
            },
            actionOverride: s => s.ActionKey.Value switch
            {
                "lance-charge" or "geirskogul" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 7_000 },
                "battle-litany" or "dragonfire-dive" or "jump" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 },
                _ => s
            });
        frozen.Update?.Invoke(alignMirageFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](alignMirageFrame, resolverCtx).Outcome);

        var urgentMirageFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 53_000, combatElapsedMs: 53_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[]
            {
                new(1, PowerSurgeStatus, 1, 20_000, 1),
                new(1, diveReadyStatus, 1, 4_000, 1)
            },
            actionOverride: s => s.ActionKey.Value switch
            {
                "lance-charge" or "geirskogul" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 7_000 },
                "battle-litany" or "dragonfire-dive" or "jump" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 },
                _ => s
            });
        frozen.Update?.Invoke(urgentMirageFrame, lifecycleCtx);
        var mirageDecision = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](urgentMirageFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, mirageDecision.Outcome);
        Assert.Equal("mirage-dive", mirageDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void OffTargetChaoticSpringAppliesDotWithoutSwitchingMainTarget()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new DragoonGauge(0, 0, false, 0);
        const uint chaoticSpringStatus = 2719;

        var twoBosses = new EntitySnapshot[]
        {
            new(7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 500_000, 500_000, 0, 0, null) { IsBoss = true },
            new(8, 8, CombatEntityCategory.Hostile, new Vector3(1.5f, 0f, 2f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 500_000, 500_000, 0, 0, null) { IsBoss = true }
        };

        var branchFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 15_000, combatElapsedMs: 15_000, canSubmitGcd: true, canSubmitOgcd: false,
            entities: twoBosses,
            statuses: new StatusSnapshot[]
            {
                new(1, PowerSurgeStatus, 1, 20_000, 1),
                new(7, chaoticSpringStatus, 1, 18_000, 1)
            },
            comboLastActionId: RaidenThrustId);
        frozen.Update?.Invoke(branchFrame, lifecycleCtx);
        var branchDecision = frozen.ResolverHandlers["Gcd:dragoon-gcd"](branchFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, branchDecision.Outcome);
        Assert.Equal("disembowel", branchDecision.Intent.ActionKey.Value);

        var dotFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 17_500, combatElapsedMs: 17_500, canSubmitGcd: true, canSubmitOgcd: false,
            entities: twoBosses,
            statuses: new StatusSnapshot[]
            {
                new(1, PowerSurgeStatus, 1, 27_000, 1),
                new(7, chaoticSpringStatus, 1, 15_500, 1)
            },
            comboLastActionId: SpiralBlowId);
        frozen.Update?.Invoke(dotFrame, lifecycleCtx);
        var dotDecision = frozen.ResolverHandlers["Gcd:dragoon-gcd"](dotFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, dotDecision.Outcome);
        Assert.Equal("chaos-thrust", dotDecision.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(8), dotDecision.Intent.Target);
    }

    [Fact]
    public void DungeonDyingPackHoldsWyrmwindThrustUnlessNextComboGrantsFocus()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new DragoonGauge(0, 2, false, 0);
        var dyingPack = BuildLineHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);

        static ActionStateSnapshot OnlyWyrmwindReady(ActionStateSnapshot s) =>
            s.ActionKey.Value == "wyrmwind-thrust"
                ? s
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 };

        var holdFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack,
            statuses: new StatusSnapshot[] { new(1, PowerSurgeStatus, 1, 20_000, 1) },
            comboLastActionId: VorpalThrustId,
            actionOverride: OnlyWyrmwindReady);
        frozen.Update?.Invoke(holdFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](holdFrame, resolverCtx).Outcome);

        var overcapFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack,
            statuses: new StatusSnapshot[] { new(1, PowerSurgeStatus, 1, 20_000, 1) },
            comboLastActionId: DrakesbaneId,
            actionOverride: OnlyWyrmwindReady);
        frozen.Update?.Invoke(overcapFrame, lifecycleCtx);
        var overcapDecision = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](overcapFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, overcapDecision.Outcome);
        Assert.Equal("wyrmwind-thrust", overcapDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void PresetsApplyHighEndAndDungeonSettingsWithoutExpandingHotkeys()
    {
        var result = InRotation(World(), mitigate: false, (_, _, _) =>
        {
            var loaded = Assert.IsType<LoadedRotation>(App.Resolve<RotationManager>().Snapshot.CurrentRotation);
            var controlsPane = Assert.Single(loaded.Ui.Definition.Panes, p => p.Kind == OverlayPaneKind.Controls);
            var hotkeysPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);

            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.dungeon");
            Assert.Contains(loaded.Ui.Definition.Changelog, c => c.Version == "4.2.0");

            Assert.True(loaded.Ui.ApplyPreset("preset.high_end"));
            loaded.Ui.PublishFrame();
            Assert.True(loaded.Ui.ContractSettings["hold-jump-moving"].Bool);

            Assert.True(loaded.Ui.ApplyPreset("preset.dungeon"));
            loaded.Ui.PublishFrame();
            Assert.True(loaded.Ui.ContractSettings["hold-jump-moving"].Bool);

            return (controlsPane.ItemKeys.ToArray(), hotkeysPane.ItemKeys.ToArray());
        });

        Assert.Equal(new[] { "auto-ranged-filler", "auto-damage-dash" }, result.Item1);
        Assert.Equal(new[] { "mit.party.feint", "util.true_north", "util.anti_kb" }, result.Item2);
    }

    [Fact]
    public void BurstPotionUsesStrengthPotionInBurstLandsMedicatedNoDoubleDrinkAndRespectsWeaveAndStardiver()
    {
        var pack = JobCatalog.For(JobId.Dragoon)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        var world = World();
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);

        var (attempts, sawMedicated) = InRotation(world, mitigate: false, (host, combat, _) =>
        {
            var loaded = Assert.IsType<LoadedRotation>(App.Resolve<RotationManager>().Snapshot.CurrentRotation);
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            loaded.Ui.PublishFrame();
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;

            var medicated = false;
            for (var elapsed = 0; elapsed < 25_000; elapsed += 100)
            {
                world.Advance(100);
                if (world.Encounter.InCombat == true && world.Encounter.CombatElapsedMs is not null)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
                if (world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var remaining)
                    && remaining > 0)
                {
                    medicated = true;
                }
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return (combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray(), medicated);
        });

        var potionAttempt = Assert.Single(attempts, a => a.ActionKind == ActionKind.Potion);
        Assert.Equal(potion.ActionId, potionAttempt.ActualId);
        Assert.True(sawMedicated, "Expected Medicated (49) status to land after drinking Strength potion.");

        var litany = Assert.Single(attempts, a => a.ActualId == BattleLitanyId);
        Assert.True(litany.SubmittedAtMs <= potionAttempt.SubmittedAtMs,
            $"Expected Battle Litany ({litany.SubmittedAtMs}ms) not to be delayed by Potion ({potionAttempt.SubmittedAtMs}ms).");

        // Verify short weave room (< 800ms), OpenerWaitingPowerSurge, and StardiverSingleWeaveBusy block Potion
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var dummyEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: true);

        static ActionStateSnapshot PotionOnlyReady(ActionStateSnapshot s) =>
            s.ActionKey.Value == "potion"
                ? s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 };

        var readyBase = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 120_000, combatElapsedMs: 120_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity],
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1), new(1, BattleLitanyStatus, 1, 18_000, 1)],
            actionOverride: PotionOnlyReady);

        var shortWeaveFrame = readyBase with
        {
            ExecutionWindow = readyBase.ExecutionWindow with { GcdRemainingMs = 700 }
        };
        frozen.Update?.Invoke(shortWeaveFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](shortWeaveFrame, potionCtx).Outcome);

        var sufficientWeaveFrame = readyBase with
        {
            ExecutionWindow = readyBase.ExecutionWindow with { GcdRemainingMs = 1_200 }
        };
        frozen.Update?.Invoke(sufficientWeaveFrame, lifecycleCtx);
        var allowed = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](sufficientWeaveFrame with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
        Assert.Equal("potion", allowed.Intent.ActionKey.Value);

        var waitingPowerSurgeFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 6_000, combatElapsedMs: 6_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity],
            statuses: [new(1, BattleLitanyStatus, 1, 18_000, 1)],
            actionOverride: PotionOnlyReady);
        frozen.Update?.Invoke(waitingPowerSurgeFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](waitingPowerSurgeFrame, potionCtx).Outcome);

        var stardiverBusyBase = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 15_000),
            inCombat: true, nowMs: 120_000, combatElapsedMs: 120_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity],
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1), new(1, BattleLitanyStatus, 1, 18_000, 1)],
            confirmedWeaveCount: 1,
            actionOverride: s => s.ActionKey.Value switch
            {
                "potion" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "stardiver" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 29_500 },
                _ => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
            });
        frozen.Update?.Invoke(stardiverBusyBase, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](stardiverBusyBase, potionCtx).Outcome);
    }

    [Fact]
    public void LifeSurgeDebounceAndSubmittedStardiverWeaveReservationBlockDoubleUse()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"];

        // 1. 2 层龙剑刚提交且状态 116 尚未回包时，1500ms 防抖阻止连续交第二层龙剑。
        var lifeSurgeDebounceFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            comboLastActionId: VorpalThrustId,
            statuses: new StatusSnapshot[] { new(1, PowerSurgeStatus, 1, 20_000, 1) },
            actionOverride: s => s.ActionKey.Value switch
            {
                "lance-charge" or "battle-litany" or "geirskogul" or "jump" or "dragonfire-dive"
                    => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                "life-surge" => s with { CurrentCharges = 1, MaximumCharges = 2, IsUsable = true, IsOffCooldown = true },
                _ => s
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("life-surge"), LifeSurgeId,
                    1, null, null, 9_500, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(lifeSurgeDebounceFrame, lifecycleCtx);
        var lifeSurgeDecision = ogcd(lifeSurgeDebounceFrame, resolverCtx);
        if (lifeSurgeDecision.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("life-surge", lifeSurgeDecision.Intent.ActionKey.Value);

        // 2. 坠星冲刚提交（SubmittedWeaveReservations == 1，ConfirmedWeaveCount == 0）时，StardiverSingleWeaveBusy 阻断同周期后续插槽。
        var stardiverSubmittedBase = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 15_000),
            inCombat: true, nowMs: 120_000, combatElapsedMs: 120_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, PowerSurgeStatus, 1, 20_000, 1), new(1, BattleLitanyStatus, 1, 18_000, 1) },
            actionOverride: s => s.ActionKey.Value switch
            {
                "jump" or "mirage-dive" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                _ => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
            });
        var stardiverSubmittedFrame = stardiverSubmittedBase with
        {
            ExecutionWindow = stardiverSubmittedBase.ExecutionWindow with
            {
                ConfirmedWeaveCount = 0,
                SubmittedWeaveReservations = 1,
                SubmittedReservations = 1,
                RemainingWeaveCapacity = 1
            },
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, new("stardiver"), StardiverId,
                    1, 7, null, 119_700, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(stardiverSubmittedFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(stardiverSubmittedFrame, resolverCtx).Outcome);
    }

    [Fact]
    public void DoesNotDelayBattleLitanyWhenPartyDragoonHasActiveLitany()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"];

        var frame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 125_000, combatElapsedMs: 125_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[]
            {
                new(1, PowerSurgeStatus, 1, 20_000, 1),
                new(1, BattleLitanyStatus, 2, 15_000, 1)
            });
        frozen.Update?.Invoke(frame, lifecycleCtx);
        var decision = ogcd(frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("battle-litany", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void OpenerAndEvenMinuteBurstPrioritizeBattleLitanyBeforeLanceChargeAndGeirskogul()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"];

        // 1. 起手早于 4.5s 且 Lance Charge 已开时，Geirskogul 等待即将就位的 Battle Litany（不抢跑于连祷之前）。
        var openerEarlyFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 3_500, combatElapsedMs: 3_500, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[]
            {
                new(1, PowerSurgeStatus, 1, 28_000, 1),
                new(1, LanceChargeStatus, 1, 19_000, 1)
            },
            actionOverride: s => s.ActionKey.Value == "lance-charge"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 59_000 }
                : s);
        frozen.Update?.Invoke(openerEarlyFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(openerEarlyFrame, resolverCtx).Outcome);

        // 2. 偶数分钟波次两者同时就绪时，Battle Litany 优先于 Lance Charge 落入第一插窗，避免连祷跨分钟漂移。
        var evenMinuteFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 125_000, combatElapsedMs: 125_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, PowerSurgeStatus, 1, 20_000, 1) });
        frozen.Update?.Invoke(evenMinuteFrame, lifecycleCtx);
        var evenDecision = ogcd(evenMinuteFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, evenDecision.Outcome);
        Assert.Equal("battle-litany", evenDecision.Intent.ActionKey.Value);

        // 3. 完整起手模拟中，Battle Litany 必先于 Geirskogul 释放。
        var attempts = Run(World(), 25_000);
        var litany = Assert.Single(attempts, a => a.ActualId == BattleLitanyId);
        var geirskogul = Assert.Single(attempts, a => a.ActualId == GeirskogulId);
        Assert.True(litany.SubmittedAtMs < geirskogul.SubmittedAtMs,
            $"Expected Battle Litany ({litany.SubmittedAtMs}ms) before Geirskogul ({geirskogul.SubmittedAtMs}ms).");
    }

    [Fact]
    public void LifeSurgePoolsNonCappingChargeForUpcomingBurstAndDumpsAtNearCap()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"];

        static ActionStateSnapshot BuildStates(ActionStateSnapshot s, long nextChargeMs, long lanceCdMs) => s.ActionKey.Value switch
        {
            "life-surge" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = nextChargeMs, IsUnlocked = true, IsUsable = true, IsOffCooldown = true },
            "lance-charge" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = lanceCdMs },
            "battle-litany" or "geirskogul" or "dragonfire-dive" or "jump" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 },
            _ => s
        };

        // 1. 爆发临近 (10s) 且第 2 层距满尚远 (30s) 时，平伤期保留 1 层龙剑进爆发。
        var holdFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 53_000, combatElapsedMs: 53_000, canSubmitGcd: false, canSubmitOgcd: true,
            comboLastActionId: LanceBarrageId,
            statuses: new StatusSnapshot[] { new(1, PowerSurgeStatus, 1, 20_000, 1) },
            actionOverride: s => BuildStates(s, nextChargeMs: 30_000, lanceCdMs: 10_000));
        frozen.Update?.Invoke(holdFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(holdFrame, resolverCtx).Outcome);

        // 2. 第 2 层即将在爆发前溢出 (nextChargeMs=5s <= 3*GCD 且 < lanceCdMs=10s) 时，立即释放防溢出。
        var nearCapFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 53_000, combatElapsedMs: 53_000, canSubmitGcd: false, canSubmitOgcd: true,
            comboLastActionId: LanceBarrageId,
            statuses: new StatusSnapshot[] { new(1, PowerSurgeStatus, 1, 20_000, 1) },
            actionOverride: s => BuildStates(s, nextChargeMs: 5_000, lanceCdMs: 10_000));
        frozen.Update?.Invoke(nearCapFrame, lifecycleCtx);
        var nearCapDecision = ogcd(nearCapFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, nearCapDecision.Outcome);
        Assert.Equal("life-surge", nearCapDecision.Intent.ActionKey.Value);

        // 3. 处于自身爆发 (Lance Charge) 或关闭爆发开关时立即释放。
        var inBurstFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 53_000, combatElapsedMs: 53_000, canSubmitGcd: false, canSubmitOgcd: true,
            comboLastActionId: LanceBarrageId,
            statuses: new StatusSnapshot[] { new(1, PowerSurgeStatus, 1, 20_000, 1), new(1, LanceChargeStatus, 1, 15_000, 1) },
            actionOverride: s => BuildStates(s, nextChargeMs: 30_000, lanceCdMs: 55_000));
        frozen.Update?.Invoke(inBurstFrame, lifecycleCtx);
        Assert.Equal("life-surge", ogcd(inBurstFrame, resolverCtx).Intent.ActionKey.Value);

        var burstDisabledFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 53_000, combatElapsedMs: 53_000, canSubmitGcd: false, canSubmitOgcd: true,
            comboLastActionId: LanceBarrageId,
            statuses: new StatusSnapshot[] { new(1, PowerSurgeStatus, 1, 20_000, 1) },
            actionOverride: s => BuildStates(s, nextChargeMs: 30_000, lanceCdMs: 10_000),
            burstDisabled: true);
        frozen.Update?.Invoke(burstDisabledFrame, lifecycleCtx);
        Assert.Equal("life-surge", ogcd(burstDisabledFrame, resolverCtx).Intent.ActionKey.Value);
    }

    [Fact]
    public void HighJumpTakesPriorityOverDragonfireDiveOnceLifeIsActive()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var frame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 16_000),
            inCombat: true, nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[]
            {
                new(1, PowerSurgeStatus, 1, 20_000, 1),
                new(1, LanceChargeStatus, 1, 15_000, 1),
                new(1, BattleLitanyStatus, 1, 15_000, 1)
            },
            actionOverride: s => s.ActionKey.Value switch
            {
                "lance-charge" or "battle-litany" or "geirskogul" or "stardiver" or "life-surge"
                    => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                "jump" or "dragonfire-dive"
                    => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                _ => s
            });
        frozen.Update?.Invoke(frame, lifecycleCtx);
        var decision = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("jump", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void HighJumpFiresOnCooldownAndOnlyShiftsIntoTheBurstGcd()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"];

        static ActionStateSnapshot BuildJumpStates(ActionStateSnapshot s) => s.ActionKey.Value switch
        {
            "jump" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
            "lance-charge" or "battle-litany" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 4_000 },
            "geirskogul" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 4_500 },
            _ => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
        };

        // 1. 核心爆发还在本 GCD 剩余时间 + 下一个 GCD 首插位之外（4s/4.5s）时，高跳在转好的当下就打，不再提前扣留。
        var readyFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 50_000, combatElapsedMs: 50_000, canSubmitGcd: false, canSubmitOgcd: true,
            gcdRemainingMs: 1_900,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            actionOverride: BuildJumpStates);
        frozen.Update?.Invoke(readyFrame, lifecycleCtx);
        var readyDecision = ogcd(readyFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, readyDecision.Outcome);
        Assert.Equal("jump", readyDecision.Intent.ActionKey.Value);

        // 1b. 核心爆发会在本 GCD 内/下一个 GCD 首插位前转好（2s）时，仍只顺延到同一批 GCD，不顺延整轮。
        var narrowFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 50_000, combatElapsedMs: 50_000, canSubmitGcd: false, canSubmitOgcd: true,
            gcdRemainingMs: 1_900,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "jump" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "lance-charge" or "battle-litany" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_000 },
                "geirskogul" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_500 },
                _ => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
            });
        frozen.Update?.Invoke(narrowFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(narrowFrame, resolverCtx).Outcome);

        // 1c. GCD 剩余 1s 时窗口只有 1.6s：核心爆发 2.5s 后转好不再扣留高跳（旧固定 3s 逻辑会扣留）。
        var lateGcdFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 50_000, combatElapsedMs: 50_000, canSubmitGcd: false, canSubmitOgcd: true,
            gcdRemainingMs: 1_000,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "jump" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "lance-charge" or "battle-litany" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_500 },
                "geirskogul" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_600 },
                _ => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
            });
        frozen.Update?.Invoke(lateGcdFrame, lifecycleCtx);
        Assert.Equal("jump", ogcd(lateGcdFrame, resolverCtx).Intent.ActionKey.Value);

        // 1d. 没有 GCD 周期（剩余 0）时退回 1.2s 窗口：1s 后转好的爆发仍会顺延高跳，1.4s 后转好的不会。
        var idleFallbackHoldFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 50_000, combatElapsedMs: 50_000, canSubmitGcd: false, canSubmitOgcd: true,
            gcdRemainingMs: 0,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "jump" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "lance-charge" or "battle-litany" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_000 },
                "geirskogul" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 4_000 },
                _ => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
            });
        frozen.Update?.Invoke(idleFallbackHoldFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(idleFallbackHoldFrame, resolverCtx).Outcome);

        var idleFallbackReadyFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 50_000, combatElapsedMs: 50_000, canSubmitGcd: false, canSubmitOgcd: true,
            gcdRemainingMs: 0,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "jump" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "lance-charge" or "battle-litany" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_400 },
                "geirskogul" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 4_000 },
                _ => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
            });
        frozen.Update?.Invoke(idleFallbackReadyFrame, lifecycleCtx);
        Assert.Equal("jump", ogcd(idleFallbackReadyFrame, resolverCtx).Intent.ActionKey.Value);

        // 1e. 团辅预测顺延上限保持原来的 2.5s：战斗连祷 2.8s 后转好时高跳立即打出（不会因整体 3s 上限被顺延）。
        var boss = new EntitySnapshot(7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null) { IsBoss = true };
        var raidHorizonFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 50_000, combatElapsedMs: 50_000, canSubmitGcd: false, canSubmitOgcd: true,
            gcdRemainingMs: 1_900, entities: [boss],
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "jump" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "battle-litany" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_800 },
                "lance-charge" or "geirskogul" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 5_000 },
                _ => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
            });
        frozen.Update?.Invoke(raidHorizonFrame, lifecycleCtx);
        Assert.Equal("jump", ogcd(raidHorizonFrame, resolverCtx).Intent.ActionKey.Value);

        // 2. 核心爆发当回合已经转好时：猛枪先占首插位，高跳在同一 GCD 的后续插槽跟上，不会因为等待而滑到下一个 GCD。
        var burstFirstFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 60_000, combatElapsedMs: 60_000, canSubmitGcd: false, canSubmitOgcd: true,
            gcdRemainingMs: 1_900,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "lance-charge" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "jump" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                _ => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
            });
        frozen.Update?.Invoke(burstFirstFrame, lifecycleCtx);
        Assert.Equal("lance-charge", ogcd(burstFirstFrame, resolverCtx).Intent.ActionKey.Value);

        var burstSecondFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 60_100, combatElapsedMs: 60_100, canSubmitGcd: false, canSubmitOgcd: true,
            gcdRemainingMs: 1_200, confirmedWeaveCount: 1,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1), new(1, LanceChargeStatus, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "jump" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "stardiver" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 10_000 },
                _ => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
            });
        frozen.Update?.Invoke(burstSecondFrame, lifecycleCtx);
        Assert.Equal("jump", ogcd(burstSecondFrame, resolverCtx).Intent.ActionKey.Value);
    }

    [Fact]
    public void PendingMirageDiveIsSpentBeforeNextHighJump()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"];

        // 合成帧：幻象冲预备与高跳同时就绪（真实循环中预备 15s 过期、高跳 30s 冷却，不会同时转好），
        // 用于覆盖异常冷却重置时的防覆盖保护：高跳让位，先把预备消费掉。
        var frame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 40_000, combatElapsedMs: 40_000, canSubmitGcd: false, canSubmitOgcd: true,
            gcdRemainingMs: 1_900,
            statuses:
            [
                new(1, PowerSurgeStatus, 1, 20_000, 1),
                new(1, AEAssist4.Jobs.Dragoon.DragoonJobFacts.DiveReadyStatus, 1, 12_000, 1)
            ],
            actionOverride: s => s.ActionKey.Value switch
            {
                "jump" or "mirage-dive" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                _ => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
            });
        frozen.Update?.Invoke(frame, lifecycleCtx);
        var decision = ogcd(frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("mirage-dive", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void MirageDiveDoesNotPreemptBurstAbilities()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"];
        const uint DiveReadyStatus = AEAssist4.Jobs.Dragoon.DragoonJobFacts.DiveReadyStatus;

        // 1. 有幻象冲预备时，坠星冲（干净首插位）仍先于幻象冲结算。
        var stardiverFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 16_000),
            inCombat: true, nowMs: 40_000, combatElapsedMs: 40_000, canSubmitGcd: false, canSubmitOgcd: true,
            gcdRemainingMs: 1_900,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1), new(1, DiveReadyStatus, 1, 12_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "stardiver" or "mirage-dive" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                _ => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
            });
        frozen.Update?.Invoke(stardiverFrame, lifecycleCtx);
        var stardiverDecision = ogcd(stardiverFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, stardiverDecision.Outcome);
        Assert.Equal("stardiver", stardiverDecision.Intent.ActionKey.Value);

        // 2. 坠星冲不可用时，龙炎冲同样先于幻象冲结算。
        var dragonfireFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 40_000, combatElapsedMs: 40_000, canSubmitGcd: false, canSubmitOgcd: true,
            gcdRemainingMs: 1_900,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1), new(1, DiveReadyStatus, 1, 12_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "dragonfire-dive" or "mirage-dive" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "jump" => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 },
                _ => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
            });
        frozen.Update?.Invoke(dragonfireFrame, lifecycleCtx);
        var dragonfireDecision = ogcd(dragonfireFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, dragonfireDecision.Outcome);
        Assert.Equal("dragonfire-dive", dragonfireDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void OffTargetChaoticSpringSkipsSecondaryTargetLeavingSoon()
    {
        static uint RunFirstGcdWithSecondaryTarget(params TimelineTarget[] secondary)
        {
            var world = World();
            world.SetEntities([
                Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000),
                Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2.5f), 100_000),
                Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(0.5f, 0f, 2.5f), 100_000)
            ]);
            Assert.True(world.TryUseAction(TrueThrustId, MemActionKind.Action, ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);
            world.Advance(2_500);
            world.SetStatuses([
                new(world.Player.ObjectId, PowerSurgeStatus, world.Player.ObjectId, 25_000, 1),
                new(Enemy, 2719, world.Player.ObjectId, 20_000, 1)
            ]);

            var schedule = new TimelineSchedule(
                lengthMs: 60_000,
                segments: [],
                dotBlacklist: [],
                targets: [
                    new TimelineTarget("primary", (uint)Enemy, TimelineTargetRole.Focus, 0, 60_000, [new TimelineInterval(0, 60_000)]),
                    .. secondary
                ],
                burstWindows: []);

            var attempts = Run(world, 3_000, timeline: new TestCombatTimeline(schedule));
            return attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId;
        }

        const uint secondaryId = (uint)(Enemy + 1);
        var brief = new TimelineTarget("secondary", secondaryId, TimelineTargetRole.Focus, 0, 60_000, [new TimelineInterval(0, 12_000)]);
        var lasting = new TimelineTarget("secondary", secondaryId, TimelineTargetRole.Focus, 0, 60_000, [new TimelineInterval(0, 60_000)]);
        Assert.Equal(LanceBarrageId, RunFirstGcdWithSecondaryTarget(brief));
        Assert.Equal(SpiralBlowId, RunFirstGcdWithSecondaryTarget(lasting));
        Assert.Equal(SpiralBlowId, RunFirstGcdWithSecondaryTarget(
            new TimelineTarget("first", secondaryId, TimelineTargetRole.Focus, 0, 1_000, []),
            new TimelineTarget("return", secondaryId, TimelineTargetRole.Focus, 2_000, 60_000, [])));
    }

    [Fact]
    public void PhaseGraphCheckpointDoesNotFalselySuppressDotOrTriggerAllTargetsUntargetable()
    {
        var graph = new TimelinePhaseGraph("p1-door", [
            new("p1-door", null, null, [], [], [], []),
            new("p1", null, null, [new(33_762, 31_184, TimelineWindowFlags.Untargetable)], [], [], []),
        ]);
        var schedule = new TimelineSchedule(
            lengthMs: 1_267_520,
            segments: [],
            dotBlacklist: [],
            targets: [new TimelineTarget("king_thordan", (uint)Enemy, TimelineTargetRole.Focus, 146_520, 324_844, [new(146_520, 180_282)])],
            burstWindows: [],
            events: [],
            phaseGraph: graph);

        var world = World();
        Assert.True(world.TryUseAction(TrueThrustId, MemActionKind.Action, ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);
        world.Advance(2_500);
        world.SetStatuses([new(world.Player.ObjectId, PowerSurgeStatus, world.Player.ObjectId, 25_000, 1)]);

        // 相位图跳门神后全局 Targets 时间尚未到来，龙骑仍须正常补樱花路线（SpiralBlow）而非被误判为即将不可选中而跳 DoT。
        var attempts = Run(world, 3_000, timeline: new TestCombatTimeline(schedule, new("p1", 5_000, 1)));
        Assert.Equal(SpiralBlowId, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void StardiverStrictOptionControlsNormalSingleWeaveWhilePreservingUrgentRescue()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var strictCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["stardiver-strict-single-weave"] = SettingValue.FromBool(true)
        });
        var ogcd = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"];
        var dummyEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: true);

        static ActionStateSnapshot StardiverOnly(ActionStateSnapshot s) =>
            s.ActionKey.Value == "stardiver"
                ? s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 };

        // 1. 上游意图：临期（<=4.5s）UrgentProcs 抢救允许跳过干净首插位，即便本 GCD 已有插入。
        var dirtyUrgent = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 4_000),
            inCombat: true, nowMs: 100_000, combatElapsedMs: 100_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity], confirmedWeaveCount: 1, gcdRemainingMs: 1_900,
            actionOverride: StardiverOnly);
        frozen.Update?.Invoke(dirtyUrgent, lifecycleCtx);
        var urgentRescue = ogcd(dirtyUrgent, strictCtx);
        Assert.Equal(ResolverOutcome.Execute, urgentRescue.Outcome);
        Assert.Equal("stardiver", urgentRescue.Intent.ActionKey.Value);

        // 1b. 上游意图：<=6s 的 StardiverBurst 紧急分支同样跳过 clean-weave（即便 UrgentProcs 阶段尚未触发）。
        var dirtyUrgentWindow = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 5_500),
            inCombat: true, nowMs: 100_500, combatElapsedMs: 100_500, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity], confirmedWeaveCount: 1, gcdRemainingMs: 1_900,
            actionOverride: StardiverOnly);
        frozen.Update?.Invoke(dirtyUrgentWindow, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcd(dirtyUrgentWindow, strictCtx).Outcome);

        // 1c. 宿主“允许第三插”（AllowTripleWeave）给出 3 插容量时，龙骑 ACR 不额外封顶；紧急抢救仍由宿主容量裁决。
        var tripleCapacityUrgent = dirtyUrgent with
        {
            ExecutionWindow = dirtyUrgent.ExecutionWindow with
            {
                GcdDurationMs = 3_000,
                GcdRemainingMs = 2_400,
                WeavesThatFit = 3,
                AllowedWeaves = 3,
                RemainingWeaveCapacity = 2
            }
        };
        frozen.Update?.Invoke(tripleCapacityUrgent, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcd(tripleCapacityUrgent, strictCtx).Outcome);

        // 2. 非紧急路径：干净首插但 GCD 剩余不足 1.7s，长动画锁会顶掉下一发战技，拒绝。
        var tooLateClean = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 15_000),
            inCombat: true, nowMs: 101_000, combatElapsedMs: 101_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity], gcdRemainingMs: 1_500,
            actionOverride: StardiverOnly);
        frozen.Update?.Invoke(tooLateClean, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(tooLateClean, strictCtx).Outcome);
        // 严格单插默认关闭：保持上游 1200ms 门槛，1500ms 仍允许。
        Assert.Equal(ResolverOutcome.Execute, ogcd(tooLateClean, resolverCtx).Outcome);

        // 3. 非紧急路径：干净首插且 GCD 剩余足够，正常使用。
        var cleanNormal = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 15_000),
            inCombat: true, nowMs: 102_000, combatElapsedMs: 102_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity], gcdRemainingMs: 1_900,
            actionOverride: StardiverOnly);
        frozen.Update?.Invoke(cleanNormal, lifecycleCtx);
        var normalDecision = ogcd(cleanNormal, strictCtx);
        Assert.Equal(ResolverOutcome.Execute, normalDecision.Outcome);
        Assert.Equal("stardiver", normalDecision.Intent.ActionKey.Value);

        // 3b. 宿主延迟/安全余量抬高门槛：延迟 250ms + 安全 100ms 时需 1850ms，1800ms 不足、1900ms 足够。
        var highLatency = cleanNormal with
        {
            ExecutionWindow = cleanNormal.ExecutionWindow with
            {
                GcdRemainingMs = 1_800,
                EstimatedLatencyMs = 250,
                SafetyMarginMs = 100
            }
        };
        frozen.Update?.Invoke(highLatency, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(highLatency, strictCtx).Outcome);
        var highLatencyEnough = highLatency with
        {
            ExecutionWindow = highLatency.ExecutionWindow with { GcdRemainingMs = 1_900 }
        };
        frozen.Update?.Invoke(highLatencyEnough, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcd(highLatencyEnough, strictCtx).Outcome);

        // 4. 本 GCD 已用坠星冲时，连猛枪/连祷/武神枪也不得在严格模式补插；默认模式仍保持上游行为。
        var buffsAfterStardiver = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, true, 15_000),
            inCombat: true, nowMs: 103_000, combatElapsedMs: 103_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity], confirmedWeaveCount: 1, gcdRemainingMs: 1_200,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1), new(1, LanceChargeStatus, 1, 15_000, 1), new(1, BattleLitanyStatus, 1, 15_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "stardiver" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 29_200 },
                "lance-charge" or "battle-litany" or "geirskogul" => s with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                _ => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
            });
        frozen.Update?.Invoke(buffsAfterStardiver, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(buffsAfterStardiver, strictCtx).Outcome);
        // 严格单插默认关闭：保持上游行为，猛枪仍可在同 GCD 触发。
        var upstreamBuff = ogcd(buffsAfterStardiver, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, upstreamBuff.Outcome);
        Assert.Equal("lance-charge", upstreamBuff.Intent.ActionKey.Value);

        // 5. 渡星冲预备仍在但苍天龙血已结束：不可用。
        var starcrossAfterLife = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 104_000, combatElapsedMs: 104_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity], gcdRemainingMs: 1_900,
            statuses: [new(1, StarcrossReadyStatus, 1, 15_000, 1)],
            actionOverride: s => s.ActionKey.Value == "starcross"
                ? s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 });
        frozen.Update?.Invoke(starcrossAfterLife, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(starcrossAfterLife, resolverCtx).Outcome);

        // 5b. 临期渡星冲（UrgentProcs）在无苍天龙血时同样不可用。
        var urgentStarcrossNoLife = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 105_000, combatElapsedMs: 105_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity], gcdRemainingMs: 1_900,
            statuses: [new(1, StarcrossReadyStatus, 1, 4_000, 1)],
            actionOverride: s => s.ActionKey.Value == "starcross"
                ? s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 });
        frozen.Update?.Invoke(urgentStarcrossNoLife, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(urgentStarcrossNoLife, resolverCtx).Outcome);
    }

    [Fact]
    public void HighJumpFiresBeforeImminentDowntimeAndPowerSurgeCoveringFightEndSkipsDisembowel()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"];

        // 1. 经 WorldHints 收到距停手 2.5s（DowntimeImminent 为真但 > 800ms 动画落地）时，高跳正常打出而非被误阻断。
        var preDowntimeJumpFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 65_500, combatElapsedMs: 65_500, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, PowerSurgeStatus, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "jump" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                _ => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
            }) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 2_500 }
        };
        frozen.Update?.Invoke(preDowntimeJumpFrame, lifecycleCtx);
        var jumpDecision = ogcd(preDowntimeJumpFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, jumpDecision.Outcome);
        Assert.Equal("jump", jumpDecision.Intent.ActionKey.Value);

        // 2. 终战剩余 7.5s 且龙枪剩余 10s（已覆盖至终战）时，精准刺后选前冲刺而非螺旋击。
        var world = World();
        Assert.True(world.TryUseAction(TrueThrustId, MemActionKind.Action, ResolvedActionTarget.ForObjectId(Enemy)).Succeeded);
        world.Advance(2_500);
        world.SetStatuses([new(world.Player.ObjectId, PowerSurgeStatus, world.Player.ObjectId, 10_000, 1)]);
        var schedule = new TimelineSchedule(lengthMs: 10_000, segments: [], dotBlacklist: [], targets: [], burstWindows: []);
        var attempts = Run(world, 3_000, timeline: new TestCombatTimeline(schedule));
        var firstGcd = attempts.First(a => a.ActionKind == ActionKind.Gcd);
        Assert.True(firstGcd.ActualId is VorpalThrustId or LanceBarrageId,
            $"Expected Vorpal/LanceBarrage when Power Surge covers fight end, got {firstGcd.ActualId}.");

        // 3. 牵制刚提交 500ms 内触发 1500ms 防抖，避免重复施放牵制。
        var feintFrame = BuildResolverFrame(frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 30_500, combatElapsedMs: 30_500, canSubmitGcd: false, canSubmitOgcd: true) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("feint"), FeintId,
                    1, 7, null, 30_000, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        var mitReq = new MitigationRequest(7, 1_000, 32_500);
        Assert.Null(frozen.Mitigation?.Invoke(feintFrame, resolverCtx, mitReq));
    }

    [Fact]
    public void SimulationRequiresLifeOfTheDragonForStarcrossReadyExecution()
    {
        var world = World();
        var enemy = ResolvedActionTarget.ForObjectId(Enemy);
        world.SetGauge(new(JobGaugeKind.Dragoon, 1, null)
        {
            Dragoon = new(0, 0, false, 0)
        });
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, StarcrossReadyStatus, world.Player.ObjectId, 10_000, 1)]);

        Assert.False(world.TryUseAction(StarcrossId, MemActionKind.Action, enemy).Succeeded);
        Assert.True(world.TryGetStatus(StarcrossReadyStatus, (uint)world.Player.ObjectId, out _));

        world.SetGauge(new(JobGaugeKind.Dragoon, 1, null)
        {
            Dragoon = new(0, 0, true, 5_000)
        });
        Assert.True(world.IsReady(StarcrossId));
        Assert.True(world.TryUseAction(StarcrossId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(100);
        Assert.False(world.TryGetStatus(StarcrossReadyStatus, (uint)world.Player.ObjectId, out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ForcedFrontPositionalWindowUsesHostAutoTrueNorthFallbackWhenEnabled(bool autoTrueNorth)
    {
        var world = World(level: 100);
        world.EnforcePositionals = true;
        world.EffectLandDelayMs = 150;
        var boss = new SimEntity(
            new EntitySnapshot(
                Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 5f), 2.0f, 0f,
                false, false, null, null, true, true, false, true,
                10_000_000, 10_000_000, 0, 0, 1, IsDummy: false)
            {
                IsBoss = true,
                IsOmnidirectional = false,
            },
            "Boss");
        world.SetEntities([Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000), boss]);

        var scenario = new MeleeEncounterScenario("drg-forced-front")
        {
            ChaseBoss = true,
            FollowDesiredPositional = true,
            ForcedSectors = [new ForcedSectorWindow(0, 45_000, JobActionPositional.Front)],
            Imperfection = MovementImperfectionProfile.Ideal,
            MovementSeed = 11,
        };

        var report = InRotation(world, mitigate: false, (host, combat, _) =>
        {
            App.Resolve<Configuration>().CombatRoutine.AutoTrueNorth = autoTrueNorth;
            combat.IsAoeEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsEnabled = true;
            var driver = new MeleeEncounterDriver(world, scenario);
            var service = Assert.IsType<CombatRoutineService>(combat);

            for (var elapsed = 0; elapsed < 45_000; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                driver.StepWithService(service, 100);
                host.MockFramework.TriggerFrame();
                Assert.Equal(0u, world.LastFailureActionId);
            }

            return driver.BuildReport();
        });

        Assert.True(report.PositionalAttempts >= 2);
        if (autoTrueNorth)
        {
            Assert.True(report.TrueNorthCasts >= 1);
            Assert.True(report.PositionalTrueNorthSaves >= 1);
            Assert.Equal(0, report.TrueNorthWastedCasts);
        }
        else
        {
            Assert.Equal(0, report.TrueNorthCasts);
        }
    }

    [Fact]
    public void PostRevivePowerSurgeDiveRejectionBackoffSafetyAndDyingAddGuardsWork()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:dragoon-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:dragoon-ogcd"];

        var bossEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: false)
        {
            IsBoss = true,
        };

        // 1. 150s 复活/长停手复工无龙枪（PowerSurge=0, combo=0）：暂缓猛枪/武神枪/高跳/龙炎冲，先补龙枪；但若队友团辅已在身允许交战斗连祷惠及全队。
        var postReviveNoRaid = BuildResolverFrame(
            frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 150_000, combatElapsedMs: 150_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            entities: [bossEntity],
            actionOverride: s => s.ActionKey.Value is "true-north" or "potion" or "life-surge"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s);
        frozen.Update?.Invoke(postReviveNoRaid, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(postReviveNoRaid, resolverCtx).Outcome);

        var postReviveWithRaidBuff = postReviveNoRaid with
        {
            Statuses = new[] { new StatusSnapshot(1, 141, 20, 15_000, 1) } // 队友团辅（战斗之声）
        };
        var litanyForParty = ogcd(postReviveWithRaidBuff, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, litanyForParty.Outcome);
        Assert.Equal("battle-litany", litanyForParty.Intent.ActionKey.Value);

        // 2. 坠星冲刚被 Rejected（200ms 前）：500ms 退避期内不刷屏重发，自动让位给下游高跳/死者之岸防饿死。
        var rejectedStardiver = new ExecutionHistoryEntry(
            Sequence: 1,
            AttemptId: new AttemptId(1, 1),
            RequestId: null,
            ActionKey: new ActionCatalogKey("stardiver"),
            ActualId: StardiverId,
            ActorObjectId: 1,
            TargetObjectId: 7,
            TargetLocationYalms: null,
            OccurredAtMs: 150_800,
            State: ExecutionHistoryState.Rejected,
            Evidence: ExecutionEvidenceKind.HostCancellation);
        var stardiverBackoffFrame = BuildResolverFrame(
            frozen.ActionCatalog, new DragoonGauge(0, 0, true, 4_000),
            inCombat: true, nowMs: 151_000, combatElapsedMs: 151_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            entities: [bossEntity],
            statuses:
            [
                new(1, PowerSurgeStatus, 1, 25_000, 1),
                new(1, LanceChargeStatus, 1, 15_000, 1),
                new(1, BattleLitanyStatus, 1, 15_000, 1),
                new(1, 3844u, 1, 12_000, 1), // NastrondReady
            ],
            actionOverride: s => s.ActionKey.Value is "battle-litany" or "lance-charge" or "geirskogul"
                or "life-surge" or "starcross" or "wyrmwind-thrust" or "true-north" or "potion"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { rejectedStardiver })
        };
        frozen.Update?.Invoke(stardiverBackoffFrame, lifecycleCtx);
        var fallbackAfterReject = ogcd(stardiverBackoffFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, fallbackAfterReject.Outcome);
        Assert.NotEqual("stardiver", fallbackAfterReject.Intent.ActionKey.Value);

        // 3. 脚下危险（IsPositionSafe == false）与脱离近战面对读条 Boss（IsDashSafe == null）：阻止坠星冲/龙炎冲/高跳自锁撞机制。
        var unsafePosFrame = stardiverBackoffFrame with
        {
            ExecutionHistory = default,
            Statuses = new StatusSnapshot[] { new(1, PowerSurgeStatus, 1, 25_000, 1) },
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = false }
        };
        frozen.Update?.Invoke(unsafePosFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(unsafePosFrame, resolverCtx).Outcome);

        var farCastingBoss = bossEntity with { PositionYalms = new Vector3(0f, 0f, 9f), IsCasting = true };
        var outOfMeleeCastingFrame = BuildResolverFrame(
            frozen.ActionCatalog, new DragoonGauge(0, 0, true, 12_000),
            inCombat: true, nowMs: 152_000, combatElapsedMs: 152_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            entities: [farCastingBoss],
            statuses: [new(1, PowerSurgeStatus, 1, 25_000, 1), new(1, LanceChargeStatus, 1, 15_000, 1)],
            actionOverride: s => s.ActionKey.Value is "stardiver" or "dragonfire-dive"
                ? s
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 });
        frozen.Update?.Invoke(outOfMeleeCastingFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(outOfMeleeCastingFrame, resolverCtx).Outcome);

        // 4. 团本/Boss 战内残血非首领小怪（8% HP，InBossBattle=true）：保留猛枪/连祷/武神枪/龙炎冲，且龙枪健康时不走 24s 樱花 DoT 分支。
        var dyingRaidAdd = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 8_000, 100_000, 0, 0, null, IsDummy: false)
        {
            IsBoss = false,
            IsPlayerCharacter = false,
        };
        var dyingAddOgcdFrame = BuildResolverFrame(
            frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 60_000, combatElapsedMs: 60_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            inBossBattle: true,
            entities: [dyingRaidAdd],
            statuses: [new(1, PowerSurgeStatus, 1, 22_000, 1)],
            actionOverride: s => s.ActionKey.Value is "lance-charge" or "battle-litany" or "geirskogul" or "dragonfire-dive"
                ? s
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 });
        frozen.Update?.Invoke(dyingAddOgcdFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(dyingAddOgcdFrame, resolverCtx).Outcome);

        var dyingAddBranchFrame = BuildResolverFrame(
            frozen.ActionCatalog, new DragoonGauge(0, 0, false, 0),
            inCombat: true, nowMs: 60_500, combatElapsedMs: 60_500,
            canSubmitGcd: true, canSubmitOgcd: false,
            inBossBattle: true,
            comboLastActionId: TrueThrustId,
            entities: [dyingRaidAdd],
            statuses: [new(1, PowerSurgeStatus, 1, 22_000, 1)]);
        frozen.Update?.Invoke(dyingAddBranchFrame, lifecycleCtx);
        var branchDecision = gcd(dyingAddBranchFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, branchDecision.Outcome);
        Assert.Equal("vorpal-thrust", branchDecision.Intent.ActionKey.Value);
    }

    private static FrozenRotation LoadFrozenRotation()
    {
        var assemblyPath = Path.Combine(PackageDirectory(), "DragoonAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = asm.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private static EntitySnapshot[] BuildLineHostilePack(int count, bool inCombat, uint hp = 100_000, uint maxHp = 100_000) =>
        Enumerable.Range(0, count).Select(i => new EntitySnapshot(
            (ulong)(7 + i), (uint)(1 + i), CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f + i * 1.5f), 0.5f, 0f,
            false, false, null, null, true, true, false, inCombat, hp, maxHp, 0, 0, null, IsDummy: false)).ToArray();

    private static CombatFrame BuildResolverFrame(
        ActionCatalog catalog,
        DragoonGauge gauge,
        bool inCombat,
        long nowMs = 5_000,
        StatusSnapshot[]? statuses = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = false,
        bool targetInCombat = true,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
        bool isDungeon = false,
        bool inBossBattle = false,
        EntitySnapshot[]? entities = null,
        long? combatElapsedMs = null,
        uint comboLastActionId = 0,
        bool isMoving = false,
        int confirmedWeaveCount = 0,
        bool burstDisabled = false,
        long? gcdRemainingMs = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        var resolvedEntities = entities ??
        [
            new EntitySnapshot(
                7, 7, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 2f), 0.5f, 0f,
                false, false, null, null, true, true, false, targetInCombat, 100_000, 100_000, 0, 0, null)
        ];
        var targetId = resolvedEntities.Length > 0 ? resolvedEntities[0].ObjectId : (ulong?)null;
        harness.Player = new PlayerSnapshot(
            1, JobId.Dragoon, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: isMoving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: targetId)
        {
            Combo = comboLastActionId > 0 ? new ComboSnapshot(comboLastActionId, 20_000) : null
        };
        harness.CurrentTarget = targetId is { } tid ? new CurrentTargetSnapshot(tid) : default;
        harness.Gauge = new(JobGaugeKind.Dragoon, 1, null) { Dragoon = gauge };
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? (combatElapsedMs ?? nowMs) : null, null, 1, 1,
            DutyState.InProgress, 1, false, !isDungeon, false, 100)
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
            BurstDisabled = burstDisabled,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_500,
                GcdRemainingMs: gcdRemainingMs ?? (canSubmitGcd ? 0 : 1_200),
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: canSubmitOgcd ? 2 : 0,
                AllowedWeaves: canSubmitOgcd ? 2 : 0,
                ConfirmedWeaveCount: confirmedWeaveCount,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: confirmedWeaveCount,
                RemainingWeaveCapacity: canSubmitOgcd ? Math.Max(0, 2 - confirmedWeaveCount) : 0,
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

    private sealed class TestCombatTimeline(TimelineSchedule? current, TimelinePhaseState phaseState = default) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => phaseState;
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
