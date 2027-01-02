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

/// <summary>通过动态加载钐镰客职业定义与宿主调度验证全链路循环、爆发、时间轴、减伤、命令与包洁净度。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class ReaperCombatRunTests
{
    private const ulong Enemy = 10;
    private const string PackageFolder = "ReaperAI";
    private const string RotationKey = "AEAssist.ACR.ReaperAI::ai.rpr";

    private const uint SliceId = 24373;
    private const uint WaxingSliceId = 24374;
    private const uint InfernalSliceId = 24375;
    private const uint SpinningScytheId = 24376;
    private const uint NightmareScytheId = 24377;
    private const uint ShadowOfDeathId = 24378;
    private const uint WhorlOfDeathId = 24379;
    private const uint SoulSliceId = 24380;
    private const uint SoulScytheId = 24381;
    private const uint GibbetId = 24382;
    private const uint GallowsId = 24383;
    private const uint GuillotineId = 24384;
    private const uint PlentifulHarvestId = 24385;
    private const uint HarpeId = 24386;
    private const uint SoulsowId = 24387;
    private const uint HarvestMoonId = 24388;
    private const uint BloodStalkId = 24389;
    private const uint UnveiledGibbetId = 24390;
    private const uint UnveiledGallowsId = 24391;
    private const uint GrimSwatheId = 24392;
    private const uint GluttonyId = 24393;
    private const uint EnshroudId = 24394;
    private const uint VoidReapingId = 24395;
    private const uint CrossReapingId = 24396;
    private const uint GrimReapingId = 24397;
    private const uint CommunioId = 24398;
    private const uint LemuresSliceId = 24399;
    private const uint LemuresScytheId = 24400;
    private const uint ArcaneCrestId = 24404;
    private const uint ArcaneCircleId = 24405;
    private const uint SacrificiumId = 36969;
    private const uint ExecutionersGibbetId = 36970;
    private const uint ExecutionersGallowsId = 36971;
    private const uint ExecutionersGuillotineId = 36972;
    private const uint PerfectioId = 36973;
    private const uint TrueNorthId = 7546;
    private const uint ArmsLengthId = 7548;
    private const uint FeintId = 7549;

    private const uint DeathsDesignStatus = 2586;
    private const uint SoulReaverStatus = 2587;
    private const uint EnhancedGibbetStatus = 2588;
    private const uint EnhancedGallowsStatus = 2589;
    private const uint EnshroudedStatus = 2593;
    private const uint SoulsowStatus = 2594;
    private const uint CrestOfTimeBorrowedStatus = 2597;
    private const uint ArcaneCircleStatus = 2599;
    private const uint EnhancedHarpeStatus = 2845;
    private const uint ExecutionerStatus = 3858;
    private const uint PerfectioParataStatus = 3860;
    private const uint IdealHostStatus = 3905;
    private const uint FeintStatus = 1195;

    [Fact]
    public void JobDefinitionExposesMatchingFactsHashGaugeModelClientTimelineFieldsAndProbe()
    {
        var pack = JobCatalog.For(JobId.Reaper)!;
        Assert.Equal("reaper", pack.Id);
        Assert.Equal(JobId.Reaper, pack.Job);
        Assert.Equal(JobGaugeKind.Reaper, pack.GaugeKind);

        Assert.Equal(AEAssist4.Jobs.Reaper.ReaperJobFacts.ComputeFactsHash(), pack.FactsHash);

        var model = pack.World.CreateGaugeModel();
        model.SetPayload(new(JobGaugeKind.Reaper, 1, null) { Reaper = new(50, 60, 2, 4, 15_000) });
        Assert.Equal(5, model.CustomGaugeFields.Count);
        Assert.True(model.TryReadCustomField(0, out var soul) && soul == 50);
        Assert.True(model.TryReadCustomField(1, out var shroud) && shroud == 60);
        Assert.True(model.TryReadCustomField(2, out var voidShroud) && voidShroud == 2);
        Assert.True(model.TryReadCustomField(3, out var lemure) && lemure == 4);
        Assert.True(model.TryReadCustomField(4, out var remaining) && remaining == 15_000);
        Assert.True(model.TryWriteCustomField(0, 80));
        var cloned = model.Clone();
        Assert.True(cloned.TryWriteCustomField(0, 10));
        Assert.True(model.TryReadCustomField(0, out var originalSoulAfterClone) && originalSoulAfterClone == 80);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Reaper, Level = 100, Role = JobRole.MeleeDps });
        world.DeclareRange(pack.World.ActionsForLevel(100));
        world.SetGauge(new(JobGaugeKind.Reaper, 1, null) { Reaper = new(70, 50, 1, 3, 12_500) });

        Assert.True(world.TryReadGauge(out var payload));
        Assert.True(pack.Client.TryReadTimelineField(payload, "soul", out var tlSoul) && tlSoul == 70);
        Assert.True(pack.Client.TryReadTimelineField(payload, "shroud", out var tlShroud) && tlShroud == 50);
        Assert.True(pack.Client.TryReadTimelineField(payload, "voidShroud", out var tlVoid) && tlVoid == 1);
        Assert.True(pack.Client.TryReadTimelineField(payload, "lemureShroud", out var tlLemure) && tlLemure == 3);
        Assert.True(pack.Client.TryReadTimelineField(payload, "enshroudedRemainingMs", out var tlRem) && tlRem == 12_500);
        Assert.False(pack.Client.TryReadTimelineField(default, "soul", out _));
        Assert.Equal(["soul", "shroud", "voidShroud", "lemureShroud", "enshroudedRemainingMs"], pack.Client.TimelineGaugeFields);
        Assert.Equal(5, pack.Client.StatsDebugFields.Count);

        var sink = new ProbeSink();
        pack.Client.CreateProbeTracker().Observe(new() { Trigger = JobProbeTrigger.Frame, HasGauge = true, Gauge = payload }, sink);
        Assert.Contains("gauge=Reaper | soul=70 | shroud=50 | voidShroud=1 | lemureShroud=3 | enshroudedRemainingMs=12500",
            Assert.Single(sink.Rows));
    }

    [Fact]
    public void EnhancedHarpeHellsGateReductionEnshroudCleanupAndPotionAreModeled()
    {
        var pack = JobCatalog.For(JobId.Reaper)!;
        var world = World(100);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(Enemy);

        // 1. Hell's Ingress grants Enhanced Harpe (2845), instant Harpe consumes 2845 and reduces Hell's Gate recast by 5s.
        Assert.True(world.TryUseAction(24401, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        Assert.True(world.TryGetStatus(EnhancedHarpeStatus, (uint)world.Player.ObjectId, out _));
        Assert.Equal(0L, world.GetCastTimeMs(HarpeId));
        world.Advance(900);
        var cdBeforeHarpe = world.GetCooldownMs(24401);
        Assert.True(world.TryUseAction(HarpeId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        var cdAfterHarpe = world.GetCooldownMs(24401);
        Assert.False(world.TryGetStatus(EnhancedHarpeStatus, (uint)world.Player.ObjectId, out _));
        Assert.InRange(cdBeforeHarpe - cdAfterHarpe, 4_900f, 5_100f);

        // Hardcast Harpe without Enhanced Harpe does not reduce Hell's Gate recast.
        world.Advance(2_600);
        var cdBeforeHardcast = world.GetCooldownMs(24401);
        Assert.True(world.GetCastTimeMs(HarpeId) > 0);
        Assert.True(world.TryUseAction(HarpeId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(1_500);
        var cdAfterHardcast = world.GetCooldownMs(24401);
        Assert.InRange(cdBeforeHardcast - cdAfterHardcast, 1_400f, 1_600f);

        // 2. EndEnshroud clears EnhancedVoidReaping (2590) and EnhancedCrossReaping (2591).
        world.Advance(2_500);
        world.SetGauge(new(JobGaugeKind.Reaper, 1, null) { Reaper = new(0, 50, 0, 0, 0) });
        Assert.True(world.TryUseAction(EnshroudId, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryUseAction(VoidReapingId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.True(world.TryGetStatus(2591u, (uint)world.Player.ObjectId, out _));
        world.Advance(1_600);
        Assert.True(world.TryUseAction(CommunioId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(1_500);
        Assert.False(world.TryGetStatus(2590u, (uint)world.Player.ObjectId, out _));
        Assert.False(world.TryGetStatus(2591u, (uint)world.Player.ObjectId, out _));

        // 3. Potion (Strength) + MedicatedModifier.
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.Strength.ActionId, potion.ActionId);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        world.Advance(1_000);
        Assert.True(world.TryUseAction(potion.ActionId, MemActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(1_500);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medRemaining));
        Assert.InRange(medRemaining, 28_000, 30_000);
    }

    [Theory]
    [InlineData(5, new uint[] { SliceId, WaxingSliceId, SliceId })]
    [InlineData(30, new uint[] { ShadowOfDeathId, SliceId, WaxingSliceId, InfernalSliceId })]
    [InlineData(60, new uint[] { ShadowOfDeathId, SoulSliceId, BloodStalkId })]
    [InlineData(100, new uint[] { ShadowOfDeathId, ArcaneCircleId, SoulSliceId, GluttonyId })]
    public void LevelSyncChoosesAvailableComboAndCoreActions(byte level, uint[] expectedSequence)
    {
        var world = World(level);
        var attempts = Run(world, 12_000);
        var ids = attempts.Select(a => a.ActualId).ToArray();
        var cursor = 0;
        foreach (var expected in expectedSequence)
        {
            var found = Array.IndexOf(ids, expected, cursor);
            Assert.True(found >= cursor, $"Expected action {expected} at/after index {cursor} for Lv{level}. Sequence: [{string.Join(", ", ids)}]");
            cursor = found + 1;
        }
    }

    [Fact]
    public void Lv100BurstExecutesArcaneCircleGluttonyPlentifulHarvestEnshroudSacrificiumCommunioAndPerfectio()
    {
        var world = World(100);
        var attempts = Run(world, 30_000);
        var ids = attempts.Select(a => a.ActualId).ToArray();

        Assert.Contains(ShadowOfDeathId, ids);
        Assert.Contains(SoulSliceId, ids);
        Assert.Contains(ArcaneCircleId, ids);
        Assert.Contains(GluttonyId, ids);
        Assert.Contains(ExecutionersGibbetId, ids);
        Assert.Contains(ExecutionersGallowsId, ids);
        Assert.Contains(PlentifulHarvestId, ids);
        Assert.Contains(EnshroudId, ids);
        Assert.Contains(VoidReapingId, ids);
        Assert.Contains(CrossReapingId, ids);
        Assert.Contains(SacrificiumId, ids);
        Assert.Contains(LemuresSliceId, ids);
        Assert.Contains(CommunioId, ids);
        Assert.Contains(PerfectioId, ids);
        Assert.True(world.TryGetStatus(DeathsDesignStatus, (uint)Enemy, out _));
    }

    [Fact]
    public void OutOfCombatSoulsowAndCountdownHarpePullWorkAndHonorCancellation()
    {
        var enabledWorld = World(100);
        enabledWorld.SetEncounter(enabledWorld.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 4_000 });
        var idle = Hostile(Enemy, 12f, dummy: true);
        enabledWorld.SetEntities([Self(), idle with { Snapshot = idle.Snapshot with { InCombat = false } }]);

        var enabledAttempts = Run(enabledWorld, 4_800);
        Assert.Contains(enabledAttempts, a => a.ActualId == SoulsowId && a.TargetObjectId == enabledWorld.Player.ObjectId);
        var pull = Assert.Single(enabledAttempts, a => a.ActualId == HarpeId && a.SubmittedAtMs < 4_000);
        Assert.Equal(Enemy, pull.TargetObjectId);

        var cancelledWorld = World(100);
        cancelledWorld.SetEncounter(cancelledWorld.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 4_000 });
        cancelledWorld.SetEntities([Self(), idle with { Snapshot = idle.Snapshot with { InCombat = false } }]);
        var cancelledAttempts = RunWithFrames(cancelledWorld, 4_800, (scenario, elapsed) =>
        {
            if (elapsed == 2_000)
                scenario.SetEncounter(scenario.Encounter with { CountdownRemainingMs = null });
        });
        Assert.DoesNotContain(cancelledAttempts, a => a.ActualId == HarpeId);
    }

    [Fact]
    public void OutOfMeleeRangeUsesHarvestMoonAndHarpe()
    {
        var world = World(100, distance: 12f);
        world.SetStatuses([
            new(world.Player.ObjectId, SoulsowStatus, world.Player.ObjectId, int.MaxValue, 1),
            new(Enemy, DeathsDesignStatus, world.Player.ObjectId, 20_000, 1)
        ]);

        var attempts = Run(world, 6_000);
        var gcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();
        Assert.Contains(HarvestMoonId, gcds);
        Assert.Contains(HarpeId, gcds);
        Assert.DoesNotContain(SliceId, gcds);
    }

    [Theory]
    [InlineData(94, SoulReaverStatus, 3, 2.5f, false, GuillotineId)]
    [InlineData(94, SoulReaverStatus, 3, 2.5f, true, GibbetId)]
    [InlineData(100, ExecutionerStatus, 3, 2.5f, false, ExecutionersGuillotineId)]
    [InlineData(100, ExecutionerStatus, 3, 2.5f, true, ExecutionersGibbetId)]
    // 离开近战范围但处于 8 码扇形内时，需至少 2 名目标才改打断首（单目标严禁把高威缢杀/绞决层数浪费在低威群攻上）。
    [InlineData(70, SoulReaverStatus, 2, 6f, false, GuillotineId)]
    [InlineData(100, ExecutionerStatus, 2, 6f, true, ExecutionersGuillotineId)]
    public void ReaverAndExecutionerSpendProcsByConeHitsEnhancementAndReach(
        byte level, uint proc, int enemies, float distance, bool enhanced, uint expected)
    {
        var world = World(level, enemies, distance);
        var player = world.Player.ObjectId;
        world.SetStatuses(enhanced
            ? [new(player, proc, player, 20_000, 1), new(player, EnhancedGibbetStatus, player, 30_000, 1)]
            : [new(player, proc, player, 20_000, 1)]);

        var attempts = Run(world, 1_500);
        Assert.Equal(expected, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void FourEnemiesUseAoeRotationAndDisablingAoeKeepsSingleTarget()
    {
        var aoeWorld = World(100, enemies: 4);
        var aoeAttempts = Run(aoeWorld, 42_000, aoeEnabled: true);
        var aoeIds = aoeAttempts.Select(a => a.ActualId).ToArray();
        Assert.Contains(SpinningScytheId, aoeIds);
        Assert.Contains(NightmareScytheId, aoeIds);
        Assert.Contains(WhorlOfDeathId, aoeIds);
        Assert.Contains(SoulScytheId, aoeIds);
        Assert.Contains(ExecutionersGuillotineId, aoeIds);
        Assert.Contains(GrimReapingId, aoeIds);
        Assert.Contains(LemuresScytheId, aoeIds);

        var stWorld = World(100, enemies: 4);
        var stAttempts = Run(stWorld, 30_000, aoeEnabled: false);
        var stIds = stAttempts.Select(a => a.ActualId).ToArray();
        Assert.Contains(ShadowOfDeathId, stIds);
        Assert.Contains(SoulSliceId, stIds);
        Assert.Contains(GluttonyId, stIds);
        Assert.Contains(PlentifulHarvestId, stIds);
        Assert.Contains(SacrificiumId, stIds);
        Assert.Contains(CommunioId, stIds);
        Assert.Contains(PerfectioId, stIds);
        Assert.DoesNotContain(stIds, id => id is SpinningScytheId or NightmareScytheId or WhorlOfDeathId
            or SoulScytheId or GuillotineId or ExecutionersGuillotineId or GrimSwatheId or GrimReapingId or LemuresScytheId);
    }

    [Fact]
    public void MitigationSelectsFeintFirstAndFallsBackToArcaneCrest()
    {
        var world = World(100);
        InRotation(world, (_, _, loaded) =>
        {
            var entries = loaded.Rotation.ActionCatalog.Entries.Where(e => e.CanonicalId is FeintId or ArcaneCrestId);
            var baseFrame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = new PlayerSnapshot(
                    1, JobId.Reaper, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
                    IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                    IsDead: false, InCombat: true, CurrentTargetObjectId: Enemy)
                {
                    HitboxRadiusYalms = 0.5f
                },
                CurrentTarget = new CurrentTargetSnapshot(Enemy),
                Entities = new[] { Hostile(Enemy, 3f, dummy: true).Snapshot },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key,
                    Availability = Availability.Available,
                    CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = true,
                    IsOffCooldown = true
                }).ToArray()
            };

            var feintDecision = loaded.Rotation.ResolveMitigation(baseFrame, new MitigationRequest(Enemy, 1_000, 3_000), 1);
            Assert.NotNull(feintDecision);
            Assert.Equal("feint", feintDecision.Value.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(Enemy), feintDecision.Value.Target);

            var coveredFrame = baseFrame with
            {
                Statuses = new[] { new StatusSnapshot(Enemy, FeintStatus, 22, 5_000, 1) }
            };
            var crestDecision = loaded.Rotation.ResolveMitigation(coveredFrame, new MitigationRequest(Enemy, 1_000, 3_000), 1);
            Assert.NotNull(crestDecision);
            Assert.Equal("arcane-crest", crestDecision.Value.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, crestDecision.Value.Target);

            var crestAlreadyUpFrame = coveredFrame with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(Enemy, FeintStatus, 22, 5_000, 1),
                    new StatusSnapshot(1, CrestOfTimeBorrowedStatus, 1, 4_000, 1)
                }
            };
            Assert.Null(loaded.Rotation.ResolveMitigation(crestAlreadyUpFrame, new MitigationRequest(Enemy, 1_000, 3_000), 1));
            return true;
        });
    }

    [Fact]
    public void StandardizedCommandsManifestAndPackageHygieneAndLocAreSymmetric()
    {
        var pack = JobCatalog.For(JobId.Reaper)!;
        var packageDir = PackageDirectory();
        var assemblyPath = Path.Combine(packageDir, "ReaperAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        Assert.Equal("ai.rpr", info.RotationId.Value);
        Assert.Equal("Reaper", info.Name);
        Assert.Equal([JobId.Reaper], info.SupportedJobs);

        var rotation = package.CreateRotation(info.RotationId);
        var manifest = AcrCapabilityExporter.FromRotation(info, rotation, pack);
        var frozen = rotation.Freeze();

        string[] expectedCommands = ["mit.party.feint", "mit.self.arcane_crest", "util.true_north", "util.anti_kb"];
        foreach (var cmd in expectedCommands)
        {
            Assert.Contains(cmd, manifest.CommandNames);
            Assert.True(frozen.CommandHandlers.ContainsKey(cmd), $"Missing command handler '{cmd}'.");
        }

        Assert.Contains(FrameworkBurst.Enable, manifest.MutationKeys);
        Assert.Contains(FrameworkBurst.Disable, manifest.MutationKeys);
        Assert.Equal(["enshroudedRemainingMs", "lemureShroud", "shroud", "soul", "voidShroud"], manifest.JobGaugeFields);

        var frame = BuildCommandFrame(frozen.ActionCatalog);
        var emptyContext = new NamedCommandContext(0, default);
        Assert.Equal("feint", frozen.CommandHandlers["mit.party.feint"](frame, emptyContext).Intent.ActionKey.Value);
        Assert.Equal("arcane-crest", frozen.CommandHandlers["mit.self.arcane_crest"](frame, emptyContext).Intent.ActionKey.Value);
        Assert.Equal("true-north", frozen.CommandHandlers["util.true_north"](frame, emptyContext).Intent.ActionKey.Value);
        Assert.Equal("arms-length", frozen.CommandHandlers["util.anti_kb"](frame, emptyContext).Intent.ActionKey.Value);

        Assert.True(File.Exists(Path.Combine(packageDir, "timeline-api.json")));
        Assert.True(File.Exists(Path.Combine(packageDir, "timeline-api.md")));

        var files = Directory.EnumerateFiles(packageDir, "*", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .ToArray();
        Assert.Contains("ReaperAI.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("AEAssist4.ACR.Common.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.CombatRoutine.Contracts.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.Jobs.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.ImGuiEx.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(files, f => f is not null && f.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase));

        var locDir = Path.Combine(RepositoryRoots.OutputRoot(), "acr", "src", "AEAssist.ACR.ReaperAI", "loc");
        using var zh = JsonDocument.Parse(File.ReadAllText(Path.Combine(locDir, "zh-CN.json")));
        using var en = JsonDocument.Parse(File.ReadAllText(Path.Combine(locDir, "en.json")));
        var zhKeys = zh.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var enKeys = en.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(zhKeys, enKeys);
        Assert.NotEmpty(zhKeys);
    }

    [Fact]
    public void HarvestMoonAlwaysSubmitsHostileHarvestMoonKeyNeverSelfSoulsow()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        // 模拟真机播魂种已替换为收获月：HarvestMoon 自身快照未就绪，但 Soulsow 解析为 HarvestMoonId。
        var frame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 12f,
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, 1, 30_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: state =>
            {
                if (state.CanonicalId == HarvestMoonId)
                    return state with { IsUsable = false };
                if (state.CanonicalId == SoulsowId)
                    return state with { ResolvedId = HarvestMoonId, IsUsable = true };
                if (state.CanonicalId is PerfectioId or PlentifulHarvestId or CommunioId)
                    return state with { IsUsable = false };
                return state;
            });

        var result = gcd(frame, ctx);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal("harvest-moon", result.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(Enemy), result.Intent.Target);

        // 当收获月与勾刃均被原生判定不可达时，不得回退到 Self 的 soulsow 提交。
        var blocked = new ReachabilityFrame(frame, (_, _) => false);
        var blockedResult = gcd(blocked, ctx);
        Assert.Equal(ResolverOutcome.NoDecision, blockedResult.Outcome);
    }

    [Fact]
    public void ZeroRemainingPermanentSoulsowStatusUsesHarvestMoonOutOfMeleeAndSkipsPullReprep()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var pull = frozen.ResolverHandlers["Pull:reaper-pull"];
        var ctx = new ResolverContext(1, default);

        static ActionStateSnapshot DisableOtherBurstGcds(ActionStateSnapshot state) =>
            state.CanonicalId is PerfectioId or PlentifulHarvestId or CommunioId
                ? state with { IsUsable = false }
                : state;

        // 1. 站定远离近战（12y），真机 SoulsowStatus 的 RemainingMs == 0：必须打出收获月，不得退化为勾刃。
        var stationaryFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 12f,
            moving: false,
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, 1, 0, 1) { IsPermanent = true },
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: DisableOtherBurstGcds);

        var stationaryResult = gcd(stationaryFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, stationaryResult.Outcome);
        Assert.Equal("harvest-moon", stationaryResult.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(Enemy), stationaryResult.Intent.Target);

        // 2. 移动中远离近战且 SoulsowStatus.RemainingMs == 0：同样优先打出瞬发收获月。
        var movingFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 12f,
            moving: true,
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, 1, 0, 1) { IsPermanent = true },
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: DisableOtherBurstGcds);

        var movingResult = gcd(movingFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, movingResult.Outcome);
        Assert.Equal("harvest-moon", movingResult.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(Enemy), movingResult.Intent.Target);

        // 3. 脱战状态已持有 SoulsowStatus（RemainingMs == 0），即使 Soulsow 快照被替换为 HarvestMoonId 也不得在 Pull 重复以 Self 提交。
        var pullFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: false,
            dutyState: DutyState.InProgress,
            isBetweenAreas: false,
            statuses: [new StatusSnapshot(1, SoulsowStatus, 1, 0, 1) { IsPermanent = true }],
            actionOverride: state => state.CanonicalId == SoulsowId
                ? state with { ResolvedId = HarvestMoonId, IsUsable = true }
                : state);

        Assert.Equal(ResolverOutcome.NoDecision, pull(pullFrame, ctx).Outcome);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0xE0000000UL)]
    public void SoulsowStatusWithMissingOrSentinelSourceStillBlocksPullAndTriggersHarvestMoon(ulong? sourceObjectId)
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var pull = frozen.ResolverHandlers["Pull:reaper-pull"];
        var ctx = new ResolverContext(1, default);

        // 1. 脱战持有 SoulsowStatus（RemainingMs == 0 且 SourceObjectId 为 null 或 0xE0000000）时，无论快照解析为播魂种或收获月，Pull 都不得提交。
        var pullUnmorphed = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: false,
            dutyState: DutyState.InProgress,
            isBetweenAreas: false,
            statuses: [new StatusSnapshot(1, SoulsowStatus, sourceObjectId, 0, 1) { IsPermanent = true }]);
        Assert.Equal(ResolverOutcome.NoDecision, pull(pullUnmorphed, ctx).Outcome);

        var pullMorphed = pullUnmorphed with
        {
            ActionStates = pullUnmorphed.ActionStates.ToArray().Select(state => state.CanonicalId == SoulsowId
                ? state with { ResolvedId = HarvestMoonId, IsUsable = true }
                : state).ToArray()
        };
        Assert.Equal(ResolverOutcome.NoDecision, pull(pullMorphed, ctx).Outcome);

        // 2. 战斗中远离近战（12y）且 SoulsowStatus 缺失来源时，仍应正确识别并打出收获月。
        var combatFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 12f,
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, sourceObjectId, 0, 1) { IsPermanent = true },
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: state => state.CanonicalId is PerfectioId or PlentifulHarvestId or CommunioId
                ? state with { IsUsable = false }
                : state);
        var combatResult = gcd(combatFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, combatResult.Outcome);
        Assert.Equal("harvest-moon", combatResult.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(Enemy), combatResult.Intent.Target);
    }

    [Fact]
    public void PullSkipsSoulsowWhenRecentlySubmittedBeforeStatusArrives()
    {
        var frozen = FreezeReaperRotation();
        var pull = frozen.ResolverHandlers["Pull:reaper-pull"];
        var ctx = new ResolverContext(1, default);

        var baseFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: false,
            dutyState: DutyState.InProgress,
            isBetweenAreas: false);

        var recentSoulsow = new ExecutionHistoryEntry(
            Sequence: 1,
            AttemptId: new(1, 1),
            RequestId: null,
            ActionKey: new("soulsow"),
            ActualId: SoulsowId,
            ActorObjectId: 1,
            TargetObjectId: 1,
            TargetLocationYalms: null,
            OccurredAtMs: baseFrame.Header.SampledAtMs - 500,
            State: ExecutionHistoryState.Submitted,
            Evidence: ExecutionEvidenceKind.RequestAccepted);

        var frameWithHistory = baseFrame with
        {
            ExecutionHistory = new ExecutionHistory(new[] { recentSoulsow })
        };

        Assert.Equal(ResolverOutcome.NoDecision, pull(frameWithHistory, ctx).Outcome);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OutOfCombatWithPermanentSoulsowStatusAndAutoSoulsowNeverAttemptsSoulsowOrHarvestMoon(bool proactiveAttack)
    {
        var world = World(100);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null, DutyState = DutyState.InProgress });
        world.SetEntities([Self()]);
        world.SetCurrentTarget(null);
        world.SetUserTargetObservation(TargetObservationOrigin.User, 0, null);
        // 模拟世界中 RemainingMs = null 表示永不过期的常驻状态，避免 Advance(100) 将 0ms 状态自动清除。
        world.SetStatuses([new(world.Player.ObjectId, SoulsowStatus, world.Player.ObjectId, null, 1)]);

        var attempts = InRotation(world, (host, combat, loaded) =>
        {
            loaded.Ui.PublishFrame();
            combat.IsAoeEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsProactiveAttackEnabled = proactiveAttack;
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < 2_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            return combat.Snapshot.Attempts.ToArray();
        });

        Assert.Empty(attempts);
    }

    [Fact]
    public void PullDoesNotTriggerSoulsowWhenDutyCompleteOrBetweenAreas()
    {
        var frozen = FreezeReaperRotation();
        var pull = frozen.ResolverHandlers["Pull:reaper-pull"];
        var ctx = new ResolverContext(1, default);

        var completeFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: false,
            dutyState: DutyState.Complete);
        Assert.Equal(ResolverOutcome.NoDecision, pull(completeFrame, ctx).Outcome);

        var betweenAreasFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: false,
            dutyState: DutyState.InProgress,
            isBetweenAreas: true);
        Assert.Equal(ResolverOutcome.NoDecision, pull(betweenAreasFrame, ctx).Outcome);

        var activeFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: false,
            dutyState: DutyState.InProgress,
            isBetweenAreas: false);
        var activeResult = pull(activeFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, activeResult.Outcome);
        Assert.Equal("soulsow", activeResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void NativeUnreachableSkipsMeleeAndProtectsReaverExecutionerAndEnshroudFromNormalGcds()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        ActionStateSnapshot DisableBurstProcs(ActionStateSnapshot state) =>
            state.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId
                ? state with { IsUsable = false }
                : state;

        // 1. 普通态 2m 近战原生不可达时跳过近战并降级勾刃，同时命令牵制拒绝释放。
        var baseNormal = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 2f,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: DisableBurstProcs);
        var normalUnreachable = new ReachabilityFrame(baseNormal, (key, _) => key.Value == "harpe" ? true : false);
        var normalResult = gcd(normalUnreachable, ctx);
        Assert.Equal(ResolverOutcome.Execute, normalResult.Outcome);
        Assert.Equal("harpe", normalResult.Intent.ActionKey.Value);

        var feintCmd = frozen.CommandHandlers["mit.party.feint"](
            new ReachabilityFrame(baseNormal, (_, _) => false),
            new NamedCommandContext(0, default));
        Assert.Equal(NamedCommandOutcome.Rejected, feintCmd.Outcome);

        // 2. 妖异之镰期间消耗技不可达（多目标近身）：严禁穿透到 WhorlOfDeath / SoulScythe / SpinningScythe。
        var reaverBase = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 0, 0, 0, 0),
            distance: 2f,
            extraHostileCount: 2,
            statuses:
            [
                new StatusSnapshot(1, SoulReaverStatus, 1, 20_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: DisableBurstProcs);
        var reaverBlocked = new ReachabilityFrame(reaverBase, (_, _) => false);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(reaverBlocked, ctx).Outcome);

        // 3. 处刑人期间消耗技不可达：严禁穿透到普通战技。
        var execBase = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 0, 0, 0, 0),
            distance: 2f,
            extraHostileCount: 2,
            statuses:
            [
                new StatusSnapshot(1, ExecutionerStatus, 1, 20_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: DisableBurstProcs);
        var execBlocked = new ReachabilityFrame(execBase, (_, _) => false);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(execBlocked, ctx).Outcome);

        // 4. 夜游魂附体期间消耗技不可达：严禁穿透到普通战技中断或空转。
        var enshroudBase = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 0, 0, 3, 12_000),
            distance: 2f,
            extraHostileCount: 2,
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 12_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: DisableBurstProcs);
        var enshroudBlocked = new ReachabilityFrame(enshroudBase, (_, _) => false);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(enshroudBlocked, ctx).Outcome);
    }

    [Fact]
    public void MovingDefersHardcastHarpeAndNonUrgentCommunioWhileAllowingEnhancedHarpe()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        ActionStateSnapshot DisableUnsetProcs(ActionStateSnapshot state) =>
            state.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId
                ? state with { IsUsable = false }
                : state;

        var movingNoProc = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 12f,
            moving: true,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: DisableUnsetProcs);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(movingNoProc, ctx).Outcome);

        var movingEnhancedHarpe = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 12f,
            moving: true,
            statuses:
            [
                new StatusSnapshot(1, EnhancedHarpeStatus, 1, 8_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: DisableUnsetProcs);
        var enhancedResult = gcd(movingEnhancedHarpe, ctx);
        Assert.Equal(ResolverOutcome.Execute, enhancedResult.Outcome);
        Assert.Equal("harpe", enhancedResult.Intent.ActionKey.Value);

        var movingNonUrgentCommunio = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 1, 10_000),
            distance: 12f,
            moving: true,
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 10_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: DisableUnsetProcs);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(movingNonUrgentCommunio, ctx).Outcome);
    }

    [Fact]
    public void DungeonDyingTrashHoldsBurstAndDeathsDesignAndReservesSoulSliceChargeWhileBossReleases()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var emptyCtx = new ResolverContext(1, default);

        ActionStateSnapshot ConfigureStates(ActionStateSnapshot state, byte soulSliceCharges, long nextChargeMs)
        {
            if (state.CanonicalId is PerfectioId or PlentifulHarvestId or CommunioId)
                return state with { IsUsable = false };

            if (state.CanonicalId is SoulSliceId or SoulScytheId)
            {
                return state with
                {
                    IsUsable = soulSliceCharges > 0,
                    CurrentCharges = soulSliceCharges,
                    MaximumCharges = 2,
                    NextChargeRemainingMs = nextChargeMs
                };
            }

            return state;
        }

        // 1. 4 人本残血小怪（15% HP）：跳过新补死亡烙印、收获月、1/2 层灵魂切割；oGCD 跳过神秘环、夜游魂衣与暴食。
        var dyingTrashGcdFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            statuses: [new StatusSnapshot(1, SoulsowStatus, 1, 30_000, 1)],
            actionOverride: state => ConfigureStates(state, 1, 20_000));
        var trashGcd = gcd(dyingTrashGcdFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, trashGcd.Outcome);
        Assert.Equal("slice", trashGcd.Intent.ActionKey.Value);

        var dyingTrashOgcdFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 50, 0, 0, 0),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: state =>
            {
                var updated = ConfigureStates(state, 1, 20_000);
                return updated.CanonicalId is BloodStalkId or UnveiledGibbetId or UnveiledGallowsId or GrimSwatheId
                    ? updated with { IsUsable = false }
                    : updated;
            });
        var trashOgcd = ogcd(dyingTrashOgcdFrame, emptyCtx);
        Assert.NotEqual("arcane-circle", trashOgcd.Intent.ActionKey.Value);
        Assert.NotEqual("enshroud", trashOgcd.Intent.ActionKey.Value);
        Assert.NotEqual("gluttony", trashOgcd.Intent.ActionKey.Value);

        // 2. 4 人本健康小怪：双层 SoulSlice 在 1/2 层保留，2/2 满层时交 1 留 1。
        var healthyOneCharge = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 100_000,
            targetMaxHp: 100_000,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 30_000, 1)],
            actionOverride: state => ConfigureStates(state, 1, 20_000));
        Assert.Equal("slice", gcd(healthyOneCharge, emptyCtx).Intent.ActionKey.Value);

        var healthyTwoCharges = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 100_000,
            targetMaxHp: 100_000,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 30_000, 1)],
            actionOverride: state => ConfigureStates(state, 2, 0));
        Assert.Equal("soul-slice", gcd(healthyTwoCharges, emptyCtx).Intent.ActionKey.Value);

        // 3. Boss 战（即使低血量）正常补死亡烙印、交神秘环与暴食。
        var bossGcdFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            isDungeon: true,
            inBossBattle: true,
            isBoss: true,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            actionOverride: state => ConfigureStates(state, 1, 20_000));
        Assert.Equal("shadow-of-death", gcd(bossGcdFrame, emptyCtx).Intent.ActionKey.Value);

        var bossOgcdFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 50, 0, 0, 0),
            isDungeon: true,
            inBossBattle: true,
            isBoss: true,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: state => ConfigureStates(state, 1, 20_000));
        Assert.Equal("arcane-circle", ogcd(bossOgcdFrame, emptyCtx).Intent.ActionKey.Value);
    }

    [Fact]
    public void CommunioAndPerfectioProtectAgainstMovingConsumptionAndEnshroudOverwrite()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 夜游魂 1 层且站定：即使目标缺少死亡烙印，也优先打出团契而非补死亡之影。
        var communioOverDdFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 1, 10_000),
            distance: 2.5f,
            moving: false,
            statuses: new[] { new StatusSnapshot(1, EnshroudedStatus, 1, 10_000, 1) },
            actionOverride: state => state.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId
                ? state with { IsUsable = false }
                : state);
        var communioResult = gcd(communioOverDdFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, communioResult.Outcome);
        Assert.Equal("communio", communioResult.Intent.ActionKey.Value);

        // 2. 夜游魂 1 层且移动中（非临期）：即使处于近战范围内，也禁止用虚空/交错收割吃掉最后 1 层导致失去团契。
        var movingMeleeLastStackFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 1, 10_000),
            distance: 2.5f,
            moving: true,
            statuses: new[]
            {
                new StatusSnapshot(1, EnshroudedStatus, 1, 10_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            },
            actionOverride: state => state.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId
                ? state with { IsUsable = false }
                : state);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(movingMeleeLastStackFrame, ctx).Outcome);

        // 3. 持有完人预备且死亡烙印处于续期窗口（<=5.5s）或持有夜游魂衣预备时：先出完人；神秘环冷却中时阻塞夜游魂衣/暴食/隐匿防顶完人。
        var perfectioProtectionStatuses = new[]
        {
            new StatusSnapshot(1, PerfectioParataStatus, 1, 20_000, 1),
            new StatusSnapshot(1, IdealHostStatus, 1, 20_000, 1),
            new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 3_000, 1)
        };
        var perfectioGcdFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(80, 50, 0, 0, 0),
            distance: 2.5f,
            statuses: perfectioProtectionStatuses,
            actionOverride: state => state.CanonicalId == ArcaneCircleId
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : state);
        var perfectioResult = gcd(perfectioGcdFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, perfectioResult.Outcome);
        Assert.Equal("perfectio", perfectioResult.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(perfectioGcdFrame, ctx).Outcome);

        // 4. 远离近战（10m）且目标无死亡烙印：立即优先打出 25m 完人，不空等近战补死亡之影而退化为勾刃。
        var rangedPerfectioFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 10f,
            statuses: new[] { new StatusSnapshot(1, PerfectioParataStatus, 1, 20_000, 1) },
            actionOverride: state => state.CanonicalId is PlentifulHarvestId or HarvestMoonId
                ? state with { IsUsable = false }
                : state);
        var rangedPerfectioResult = gcd(rangedPerfectioFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, rangedPerfectioResult.Outcome);
        Assert.Equal("perfectio", rangedPerfectioResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void AoeDisabledAtFiveYalmsStillAllowsEnshroud()
    {
        var frozen = FreezeReaperRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);
        var lifecycleCtx = new LifecycleContext(1, default);
        var frame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 0, 0, 0),
            distance: 4.5f,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: state => state.CanonicalId == ArcaneCircleId
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 3_000 }
                : state) with { AoeDisabled = true };
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var result = ogcd(frame, ctx);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal("enshroud", result.Intent.ActionKey.Value);
    }

    [Fact]
    public void GluttonyPrioritizesOverBloodStalkUnlessSoulAtCapAndPoolsPreBurstShroud()
    {
        var frozen = FreezeReaperRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 暴食就绪且神秘环未临近时，暴食优先于隐匿挥割。
        var gluttonyReadyFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(80, 20, 0, 0, 0),
            statuses: new[] { new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1) },
            actionOverride: state => state.CanonicalId == ArcaneCircleId
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 15_000 }
                : state);
        Assert.Equal("gluttony", ogcd(gluttonyReadyFrame, ctx).Intent.ActionKey.Value);

        // 2. 暴食冷却 <= 4.5s 且红魂 80 未满时，隐匿挥割让路等待暴食；红魂满 100 时立即泄魂防溢出。
        var gluttonySoonHoldFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(80, 20, 0, 0, 0),
            statuses: new[] { new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1) },
            actionOverride: state => state.CanonicalId switch
            {
                ArcaneCircleId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 15_000 },
                GluttonyId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_000 },
                _ => state
            });
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(gluttonySoonHoldFrame, ctx).Outcome);

        var soulAtCapFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(100, 20, 0, 0, 0),
            statuses: new[] { new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1) },
            actionOverride: state => state.CanonicalId switch
            {
                ArcaneCircleId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 15_000 },
                GluttonyId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_000 },
                _ => state
            });
        Assert.Equal("blood-stalk", ogcd(soulAtCapFrame, ctx).Intent.ActionKey.Value);

        // 3. 神秘环前 10s 保留 50 魂衣用于双附体；临近神秘环 <= 3.5s 时提前进入第一次夜游魂衣。
        var holdShroudFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(30, 50, 0, 0, 0),
            statuses: new[] { new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1) },
            actionOverride: state => state.CanonicalId switch
            {
                ArcaneCircleId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 10_000 },
                GluttonyId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 10_000 },
                _ => state
            });
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(holdShroudFrame, ctx).Outcome);

        var preBurstEnshroudFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(30, 50, 0, 0, 0),
            statuses: new[] { new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1) },
            actionOverride: state => state.CanonicalId switch
            {
                ArcaneCircleId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 3_000 },
                GluttonyId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 10_000 },
                _ => state
            });
        Assert.Equal("enshroud", ogcd(preBurstEnshroudFrame, ctx).Intent.ActionKey.Value);
    }

    [Fact]
    public void DualPresetsAndDungeonSaveBurstToggleWorkWithoutExtraHotkeys()
    {
        var frozen = FreezeReaperRotation();
        var ui = Assert.IsType<RotationUi>(frozen.Ui);
        Assert.Equal(4, ui.Hotkeys.Count);
        Assert.Equal("4.2.0", ui.Changelog[0].Version);

        var highEnd = Assert.Single(ui.Presets, p => p.Key == "preset.high_end");
        var dungeon = Assert.Single(ui.Presets, p => p.Key == "preset.dungeon");
        var mutations = ui.Mutations.ToDictionary(m => m.Key, StringComparer.Ordinal);

        Assert.Contains("mut.auto_enshroud.on", highEnd.MutationKeys);
        Assert.True(mutations["mut.auto_enshroud.on"].Value.Bool);

        Assert.Contains("mut.auto_enshroud.on", dungeon.MutationKeys);

        // 宿主关闭道中留爆发（DungeonSaveBurstDisabled = true）时，低血量副本目标允许补死亡烙印。
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var dyingFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            actionOverride: state => state.CanonicalId is PerfectioId or PlentifulHarvestId or CommunioId
                ? state with { IsUsable = false }
                : state) with { DungeonSaveBurstDisabled = true };

        Assert.Equal("shadow-of-death", gcd(dyingFrame, new ResolverContext(1, default)).Intent.ActionKey.Value);
    }

    [Fact]
    public void BurstPotionUsesStrengthPotionInBurstLandsMedicatedNoDoubleDrinkAndRespectsWeaveRoom()
    {
        var pack = JobCatalog.For(JobId.Reaper)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        var world = World(100);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);

        var medicatedObserved = false;
        var attempts = InRotation(world, (host, combat, loaded) =>
        {
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            loaded.Ui.PublishFrame();
            combat.IsAoeEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < 25_000; elapsed += 100)
            {
                world.Advance(100);
                if (world.Encounter.InCombat == true && world.Encounter.CombatElapsedMs is not null)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
                if (world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var rem) && rem > 0)
                    medicatedObserved = true;
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts
                .Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted)
                .ToArray();
        });

        var potionAttempt = Assert.Single(attempts, a => a.ActionKind == ActionKind.Potion);
        Assert.Equal(potion.ActionId, potionAttempt.ActualId);
        Assert.True(medicatedObserved, "Expected Medicated (49) status to land after drinking Strength potion.");

        var frozen = FreezeReaperRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var readyBase = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            isDummy: true,
            statuses: [new(1, ArcaneCircleStatus, 1, 18_000, 1)],
            actionOverride: s => s.ActionKey.Value == "potion"
                ? s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 });

        var shortWeave = readyBase with
        {
            ExecutionWindow = readyBase.ExecutionWindow with { CanSubmitGcd = false, CanSubmitOgcd = true, GcdRemainingMs = 700 }
        };
        frozen.Update?.Invoke(shortWeave, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:reaper-ogcd"](shortWeave, potionCtx).Outcome);

        var sufficientWeave = readyBase with
        {
            ExecutionWindow = readyBase.ExecutionWindow with { CanSubmitGcd = false, CanSubmitOgcd = true, GcdRemainingMs = 1_200 }
        };
        frozen.Update?.Invoke(sufficientWeave, lifecycleCtx);
        var allowed = frozen.ResolverHandlers["Ogcd:reaper-ogcd"](sufficientWeave with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
        Assert.Equal("potion", allowed.Intent.ActionKey.Value);
    }

    [Fact]
    public void PendingGluttonyAndEnshroudAndBloodStalkBlockOverlappingSoulShroudOgcdsAndNormalGcdsUntilEffectLands()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        static ActionStateSnapshot DisableBurstGcds(ActionStateSnapshot s) =>
            s.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId or CommunioId
                ? s with { IsUsable = false }
                : s;

        // 1. 50 红释放暴食进入冷却后（状态与量谱尚未来包）：禁止再交红刀，同时暂缓常规 GCD 防顶掉处刑人；处刑人落地后立刻恢复。
        var pendingGluttonyFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 15_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: state =>
            {
                var s = DisableBurstGcds(state);
                return s.CanonicalId switch
                {
                    GluttonyId => s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 60_000, CooldownRemainingMs = 59_400 },
                    ArcaneCircleId => s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 105_000 },
                    _ => s
                };
            });
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(pendingGluttonyFrame, ctx).Outcome);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(pendingGluttonyFrame, ctx).Outcome);

        var landedExecutionerFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 15_000, 1),
                new StatusSnapshot(1, ExecutionerStatus, 1, 30_000, 2),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: state =>
            {
                var s = DisableBurstGcds(state);
                return s.CanonicalId switch
                {
                    GluttonyId => s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 60_000, CooldownRemainingMs = 59_200 },
                    ArcaneCircleId => s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 105_000 },
                    _ => s
                };
            });
        var execGcd = gcd(landedExecutionerFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, execGcd.Outcome);
        Assert.Equal("executioners-gibbet", execGcd.Intent.ActionKey.Value);

        // 2. 夜游魂衣刚释放但 EnshroudedStatus 尚未落地：禁止在 50+ 红下抢交红刀/暴食，不阻断神秘环；落地后立即进收割循环。
        var pendingEnshroudBase = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(80, 50, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: state =>
            {
                var s = DisableBurstGcds(state);
                return s.CanonicalId switch
                {
                    EnshroudId => s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 5_000, CooldownRemainingMs = 4_400 },
                    ArcaneCircleId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                    _ => s
                };
            });
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(pendingEnshroudBase, ctx).Outcome);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(pendingEnshroudBase, ctx).Outcome);

        var landedEnshroudFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(80, 0, 0, 5, 30_000),
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 30_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: state =>
            {
                var s = DisableBurstGcds(state);
                return s.CanonicalId switch
                {
                    EnshroudId => s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 5_000, CooldownRemainingMs = 4_200 },
                    ArcaneCircleId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                    _ => s
                };
            });
        var enshroudGcd = gcd(landedEnshroudFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, enshroudGcd.Outcome);
        Assert.Equal("void-reaping", enshroudGcd.Intent.ActionKey.Value);

        var pendingEnshroudWithArcaneCircle = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(80, 50, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: state =>
            {
                var s = DisableBurstGcds(state);
                return s.CanonicalId == EnshroudId
                    ? s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 5_000, CooldownRemainingMs = 4_400 }
                    : s;
            });
        var acResult = ogcd(pendingEnshroudWithArcaneCircle, ctx);
        Assert.Equal(ResolverOutcome.Execute, acResult.Outcome);
        Assert.Equal("arcane-circle", acResult.Intent.ActionKey.Value);

        // 3. 红刀（或绞决爪）刚释放但妖异之镰尚未落地：禁止同时补夜游魂衣或暴食；一旦后续已打出绞决（消费完妖异之镰）立即解除宽限。
        var pendingBloodStalk = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 50, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: state =>
            {
                var s = DisableBurstGcds(state);
                return s.CanonicalId switch
                {
                    ArcaneCircleId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_000 },
                    BloodStalkId => s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 1_000, CooldownRemainingMs = 400 },
                    _ => s
                };
            });
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(pendingBloodStalk, ctx).Outcome);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(pendingBloodStalk, ctx).Outcome);

        var bloodStalkHistory = new ExecutionHistoryEntry(
            Sequence: 10,
            AttemptId: new(1, 10),
            RequestId: null,
            ActionKey: new("blood-stalk"),
            ActualId: BloodStalkId,
            ActorObjectId: 1,
            TargetObjectId: Enemy,
            TargetLocationYalms: null,
            OccurredAtMs: pendingBloodStalk.Header.SampledAtMs - 1_200,
            State: ExecutionHistoryState.Confirmed,
            Evidence: ExecutionEvidenceKind.ActionEffect);
        var gibbetFollowUp = new ExecutionHistoryEntry(
            Sequence: 11,
            AttemptId: new(1, 11),
            RequestId: null,
            ActionKey: new("gibbet"),
            ActualId: GibbetId,
            ActorObjectId: 1,
            TargetObjectId: Enemy,
            TargetLocationYalms: null,
            OccurredAtMs: pendingBloodStalk.Header.SampledAtMs - 600,
            State: ExecutionHistoryState.Confirmed,
            Evidence: ExecutionEvidenceKind.ActionEffect);

        var afterGibbetFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: state =>
            {
                var s = DisableBurstGcds(state);
                return s.CanonicalId == ArcaneCircleId
                    ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_000 }
                    : s;
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { bloodStalkHistory, gibbetFollowUp })
        };
        var enshroudAfterGibbet = ogcd(afterGibbetFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, enshroudAfterGibbet.Outcome);
        Assert.Equal("enshroud", enshroudAfterGibbet.Intent.ActionKey.Value);

        // 4. 若提交被服务器拒绝（且冷却未起转），不得阻塞后续正常判定。
        var rejectedBloodStalk = new ExecutionHistoryEntry(
            Sequence: 12,
            AttemptId: new(1, 12),
            RequestId: null,
            ActionKey: new("blood-stalk"),
            ActualId: BloodStalkId,
            ActorObjectId: 1,
            TargetObjectId: Enemy,
            TargetLocationYalms: null,
            OccurredAtMs: afterGibbetFrame.Header.SampledAtMs - 200,
            State: ExecutionHistoryState.Rejected,
            Evidence: ExecutionEvidenceKind.ActionEffect);
        var afterRejectedFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 50, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: state =>
            {
                var s = DisableBurstGcds(state);
                return s.CanonicalId == ArcaneCircleId
                    ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_000 }
                    : s;
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { rejectedBloodStalk })
        };
        var enshroudAfterReject = ogcd(afterRejectedFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, enshroudAfterReject.Outcome);
        Assert.Equal("enshroud", enshroudAfterReject.Intent.ActionKey.Value);

        // 5. 夜游魂衣已由虚无收割消费后，即使 Enshroud 5s 冷却尚在起转宽限内，也不得回退误判为 Pending。
        var enshroudHistory = new ExecutionHistoryEntry(
            Sequence: 14,
            AttemptId: new(1, 14),
            RequestId: null,
            ActionKey: new("enshroud"),
            ActualId: EnshroudId,
            ActorObjectId: 1,
            TargetObjectId: 1,
            TargetLocationYalms: null,
            OccurredAtMs: pendingEnshroudBase.Header.SampledAtMs - 1_200,
            State: ExecutionHistoryState.Confirmed,
            Evidence: ExecutionEvidenceKind.ActionEffect);
        var voidReapingFollowUp = new ExecutionHistoryEntry(
            Sequence: 15,
            AttemptId: new(1, 15),
            RequestId: null,
            ActionKey: new("void-reaping"),
            ActualId: VoidReapingId,
            ActorObjectId: 1,
            TargetObjectId: Enemy,
            TargetLocationYalms: null,
            OccurredAtMs: pendingEnshroudBase.Header.SampledAtMs - 600,
            State: ExecutionHistoryState.Confirmed,
            Evidence: ExecutionEvidenceKind.ActionEffect);
        var afterVoidReapingFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 0, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: state =>
            {
                var s = DisableBurstGcds(state);
                return s.CanonicalId switch
                {
                    EnshroudId => s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 5_000, CooldownRemainingMs = 3_800 },
                    ArcaneCircleId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                    _ => s
                };
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { enshroudHistory, voidReapingFollowUp })
        };
        var spenderAfterEnshroud = ogcd(afterVoidReapingFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, spenderAfterEnshroud.Outcome);
        Assert.Equal("gluttony", spenderAfterEnshroud.Intent.ActionKey.Value);

        // 6. 紧邻夜游魂切割后退出夜游魂附体时，共享 AvatarRecastGroup 的冷却起转不得被误判为血刀待落地。
        var lemuresHistory = new ExecutionHistoryEntry(
            Sequence: 16,
            AttemptId: new(1, 16),
            RequestId: null,
            ActionKey: new("lemures-slice"),
            ActualId: LemuresSliceId,
            ActorObjectId: 1,
            TargetObjectId: Enemy,
            TargetLocationYalms: null,
            OccurredAtMs: pendingBloodStalk.Header.SampledAtMs - 400,
            State: ExecutionHistoryState.Confirmed,
            Evidence: ExecutionEvidenceKind.ActionEffect);
        var afterLemuresExitFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: state =>
            {
                var s = DisableBurstGcds(state);
                return s.CanonicalId switch
                {
                    ArcaneCircleId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 70_000 },
                    GluttonyId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 20_000 },
                    BloodStalkId => s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 1_000, CooldownRemainingMs = 600 },
                    _ => s
                };
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { lemuresHistory })
        };
        var enshroudAfterLemures = ogcd(afterLemuresExitFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, enshroudAfterLemures.Outcome);
        Assert.Equal("enshroud", enshroudAfterLemures.Intent.ActionKey.Value);
    }

    [Fact]
    public void DualEnshroudedAndSoulReaverWithBlockedReapingsBreaksDeadlockViaNormalCombo()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        var conflictedFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 5, 25_000),
            distance: 2.5f,
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 25_000, 1),
                new StatusSnapshot(1, SoulReaverStatus, 1, 25_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: state => state.CanonicalId is VoidReapingId or CrossReapingId or GrimReapingId
                or GibbetId or GallowsId or GuillotineId or HarvestMoonId or PerfectioId or PlentifulHarvestId
                ? state with { IsUsable = false }
                : state);

        var result = gcd(conflictedFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal("slice", result.Intent.ActionKey.Value);
    }

    [Fact]
    public void PullWindowOpenWithoutPrePullCountdownEngagesDummy()
    {
        var frozen = FreezeReaperRotation();
        var pull = frozen.ResolverHandlers["Pull:reaper-pull"];
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var emptyCtx = new ResolverContext(1, default);

        // 1. 倒计时仍超出 1.4s 勾刃窗口（PrePullOpenMs == 2000）时，不提前进入常规战斗 GCD。
        var stillCountdownFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: false,
            isDummy: true,
            prePullOpenMs: 2_000,
            pullWindowOpen: true,
            statuses: [new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1)]);
        Assert.Equal(ResolverOutcome.NoDecision, pull(stillCountdownFrame, emptyCtx).Outcome);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(stillCountdownFrame, emptyCtx).Outcome);

        // 2. 倒计时进最后 100ms 开窗（PullWindowOpen == true 且 PrePullOpenMs is not > 0）：退出 Pull 并立即打常规起手 GCD。
        var pullWindowFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: false,
            isDummy: true,
            prePullOpenMs: null,
            pullWindowOpen: true,
            statuses: [new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1)]);
        Assert.Equal(ResolverOutcome.NoDecision, pull(pullWindowFrame, emptyCtx).Outcome);
        var gcdDecision = gcd(pullWindowFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
        Assert.Equal("shadow-of-death", gcdDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void GluttonyDefersDuringPlentifulBurstReadyAndIdealHostWhileRunningInOpenerBloodsownLock()
    {
        var frozen = FreezeReaperRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 2m 爆发期死亡祭祀已结束（无 BloodsownCircle）、持有死亡祭品预备大丰收时，暴食让位。
        var immortalReadyFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(80, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 14_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.ImmortalSacrificeStatus, 1, 20_000, 8),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId is ArcaneCircleId or EnshroudId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 105_000 }
                : s);
        Assert.NotEqual("gluttony", ogcd(immortalReadyFrame, ctx).Intent.ActionKey.Value);

        // 2. 持有夜游魂衣预备（IdealHost）时，暴食同样让位给第二次夜游魂衣 + 团契 + 完人。
        var idealHostFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(80, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 12_000, 1),
                new StatusSnapshot(1, IdealHostStatus, 1, 20_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId is ArcaneCircleId or EnshroudId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 105_000 }
                : s);
        Assert.NotEqual("gluttony", ogcd(idealHostFrame, ctx).Intent.ActionKey.Value);

        // 3. 0m 起手死亡祭祀（BloodsownCircle）尚余 > 2.5s 时，大丰收尚被锁定，暴食正常填充空窗。
        var openerBloodsownFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 17_500, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.BloodsownCircleStatus, 1, 3_500, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.ImmortalSacrificeStatus, 1, 27_500, 8),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 25_000, 1)
            ],
            actionOverride: s => s.CanonicalId == ArcaneCircleId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 117_500 }
                : s);
        var openerDecision = ogcd(openerBloodsownFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, openerDecision.Outcome);
        Assert.Equal("gluttony", openerDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void SacrificiumWaitsBrieflyForImminentArcaneCircleUnlessEnshroudExpiringOrInBurst()
    {
        var frozen = FreezeReaperRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 神秘环冷却剩余 1.5s、未在爆发中且夜游魂剩余 20s (> 4s)：暂缓祭牲等神秘环落位。
        var waitFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 5, 20_000),
            combatElapsedMs: 118_500,
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 20_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.OblatioStatus, 1, 20_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId switch
            {
                ArcaneCircleId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_500 },
                GluttonyId => s with { ResolvedId = SacrificiumId, IsUsable = true, IsOffCooldown = true },
                SacrificiumId => s with { IsUsable = true, IsOffCooldown = true },
                _ => s
            });
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(waitFrame, ctx).Outcome);

        // 2. 夜游魂剩余 <= 4s（或神秘环已开启）：立即打出祭牲不浪费。
        var expiringFrame = waitFrame with
        {
            JobGauge = new JobGaugePayload(JobGaugeKind.Reaper, 1, null) { Reaper = new ReaperGauge(0, 0, 0, 5, 3_500) }
        };
        var expiringDecision = ogcd(expiringFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, expiringDecision.Outcome);
        Assert.Equal("sacrificium", expiringDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void OpeningOutOfMeleeHoldsUnbuffedHarvestMoonBeforeDeathsDesign()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 开怪 0..3s 跑向近战位（distance=8y，目标无死亡烙印且移动中）：扣住无增伤收获月，等走近挂死亡之影。
        var openingWalkFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 8f,
            moving: true,
            combatElapsedMs: 1_000,
            statuses: [new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1)],
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId or CommunioId
                ? s with { IsUsable = false }
                : s);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(openingWalkFrame, ctx).Outcome);

        // 2. 一旦死亡烙印落地（或战斗已过 3s 仍无法进近战）：正常放出收获月。
        var withDdFrame = openingWalkFrame with
        {
            Statuses = new[]
            {
                new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 28_000, 1)
            },
            StatusIndex = default
        };
        var withDdDecision = gcd(withDdFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, withDdDecision.Outcome);
        Assert.Equal("harvest-moon", withDdDecision.Intent.ActionKey.Value);

        var afterThreeSecondsFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 8f,
            moving: true,
            combatElapsedMs: 3_500,
            statuses: [new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1)],
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId or CommunioId
                ? s with { IsUsable = false }
                : s);
        var delayedDecision = gcd(afterThreeSecondsFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, delayedDecision.Outcome);
        Assert.Equal("harvest-moon", delayedDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void SmartHarvestMoonHoldsInSingleTargetBurstAndPostBurstWindows()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        static ActionStateSnapshot DisableCoreGcds(ActionStateSnapshot state) => state.CanonicalId switch
        {
            ArcaneCircleId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 100_000 },
            PerfectioId or PlentifulHarvestId or CommunioId or SoulSliceId or SoulScytheId => state with { IsUsable = false },
            _ => state
        };

        // 1. 爆发窗内单目标近战：默认 smart 不得把收获月当成爆发填充 GCD，应继续基础连击。
        var inBurstFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1),
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 15_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 28_000, 1)
            ],
            actionOverride: DisableCoreGcds);
        var inBurstDecision = gcd(inBurstFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, inBurstDecision.Outcome);
        Assert.Equal("slice", inBurstDecision.Intent.ActionKey.Value);

        // 2. 爆发结束后（神秘环冷却约 100s）：即使满足旧 postBurstDump 的 >90s 条件，也不得提前丢收获月。
        var postBurstFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 28_000, 1)
            ],
            actionOverride: DisableCoreGcds);
        var postBurstDecision = gcd(postBurstFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, postBurstDecision.Outcome);
        Assert.Equal("slice", postBurstDecision.Intent.ActionKey.Value);

        // 3. 默认 smart 在双目标顺劈时仍应使用收获月。
        var cleaveFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            extraHostileCount: 1,
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 28_000, 1)
            ],
            actionOverride: DisableCoreGcds);
        var cleaveDecision = gcd(cleaveFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, cleaveDecision.Outcome);
        Assert.Equal("harvest-moon", cleaveDecision.Intent.ActionKey.Value);

        // 4. 单体近战爆发内即使近战 GCD 全部不可用，远程兜底也不得绕过策略提前消耗收获月。
        var fallbackFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            moving: true,
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1),
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 15_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 28_000, 1)
            ],
            actionOverride: state => state.CanonicalId switch
            {
                ArcaneCircleId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 100_000 },
                SliceId or WaxingSliceId or InfernalSliceId or SoulSliceId or SoulScytheId or HarpeId
                    or PerfectioId or PlentifulHarvestId or CommunioId => state with { IsUsable = false },
                _ => state
            });
        Assert.Equal(ResolverOutcome.NoDecision, gcd(fallbackFrame, ctx).Outcome);

        // 5. ranged 模式即使双目标也不主动顺劈，仍保持基础连击。
        var rangedOnlyCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["harvest-moon-mode"] = SettingValue.FromOptionKey("ranged")
        });
        var rangedCleaveDecision = gcd(cleaveFrame, rangedOnlyCtx);
        Assert.Equal(ResolverOutcome.Execute, rangedCleaveDecision.Outcome);
        Assert.Equal("slice", rangedCleaveDecision.Intent.ActionKey.Value);

        // 6. 可选 burst-gap 模式恢复旧的爆发空档行为：爆发内与非爆发期（距下波爆发 >90s）均提前施放。
        var burstGapCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["harvest-moon-mode"] = SettingValue.FromOptionKey("burst-gap")
        });
        var burstGapInBurstDecision = gcd(inBurstFrame, burstGapCtx);
        Assert.Equal(ResolverOutcome.Execute, burstGapInBurstDecision.Outcome);
        Assert.Equal("harvest-moon", burstGapInBurstDecision.Intent.ActionKey.Value);

        var burstGapPostBurstDecision = gcd(postBurstFrame, burstGapCtx);
        Assert.Equal(ResolverOutcome.Execute, burstGapPostBurstDecision.Outcome);
        Assert.Equal("harvest-moon", burstGapPostBurstDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void ArcaneCircleTakesPriorityOverEnshroudOgcdsAndSacrificiumPreservesLemuresSlots()
    {
        var frozen = FreezeReaperRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 夜游魂附体中神秘环就绪时，优先织入神秘环而非先交祭牲/夜游魂切割导致团辅延后。
        var enshroudAcReadyFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 2, 4, 18_000),
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 18_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.OblatioStatus, 1, 18_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId switch
            {
                GluttonyId => s with { ResolvedId = SacrificiumId, IsUsable = true, IsOffCooldown = true },
                SacrificiumId => s with { IsUsable = true, IsOffCooldown = true },
                BloodStalkId => s with { ResolvedId = LemuresSliceId, IsUsable = true, IsOffCooldown = true },
                LemuresSliceId => s with { IsUsable = true, IsOffCooldown = true },
                _ => s
            });
        var acDecision = ogcd(enshroudAcReadyFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, acDecision.Outcome);
        Assert.Equal("arcane-circle", acDecision.Intent.ActionKey.Value);

        // 2. 已进入首轮收割后（LemureShroud <= 4）且神秘环尚有 1.5s 冷却：立即打出祭牲，避免空留首格导致第二发夜游魂切割溢出。
        var midEnshroudWaitFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 1, 4, 18_000),
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 18_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.OblatioStatus, 1, 18_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId switch
            {
                ArcaneCircleId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_500 },
                GluttonyId => s with { ResolvedId = SacrificiumId, IsUsable = true, IsOffCooldown = true },
                SacrificiumId => s with { IsUsable = true, IsOffCooldown = true },
                _ => s
            });
        var sacDecision = ogcd(midEnshroudWaitFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, sacDecision.Outcome);
        Assert.Equal("sacrificium", sacDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void BloodStalkAndGluttonyDeferToExpiringBloodsownPlentifulHarvestAndPreBurstNeedShroud()
    {
        var frozen = FreezeReaperRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 死亡祭祀（BloodsownCircle）仅剩 <= 2.5s 时，暴食与血刀均让位给即将解锁的大丰收与第二次夜游魂衣。
        var expiringBloodsownWithGluttony = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(80, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 13_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.BloodsownCircleStatus, 1, 1_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.ImmortalSacrificeStatus, 1, 21_000, 8),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId is ArcaneCircleId or EnshroudId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 105_000 }
                : s);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(expiringBloodsownWithGluttony, ctx).Outcome);

        var expiringBloodsownBloodStalkOnly = expiringBloodsownWithGluttony with
        {
            ActionStates = expiringBloodsownWithGluttony.ActionStates.ToArray().Select(s =>
                s.CanonicalId == GluttonyId
                    ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                    : s).ToArray()
        };
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(expiringBloodsownBloodStalkOnly, ctx).Outcome);

        // 2. 临近 2 分钟神秘环（<= 10s）但魂衣不足 50 时，50 灵魂主动交血刀凑够 50 魂衣以便提前进魂衣打双附体。
        var needShroudPreBurst = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 40, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: s => s.CanonicalId switch
            {
                ArcaneCircleId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 6_000 },
                GluttonyId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                _ => s
            });
        var stalkDecision = ogcd(needShroudPreBurst, ctx);
        Assert.Equal(ResolverOutcome.Execute, stalkDecision.Outcome);
        Assert.Equal("blood-stalk", stalkDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void TwoTargetBurstUsesWhorlOfDeathLv94AvoidsNightmareScytheAndPerfectioGuardsExpiringDd()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 双目标爆发窗内缺死亡烙印时，优先使用死亡之涡同时挂双目标易伤。
        var twoTargetBurstFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 2.5f,
            extraHostileCount: 1,
            statuses: [new StatusSnapshot(1, ArcaneCircleStatus, 1, 15_000, 1)],
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId
                ? s with { IsUsable = false }
                : s);
        var whorlDecision = gcd(twoTargetBurstFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, whorlDecision.Outcome);
        Assert.Equal("whorl-of-death", whorlDecision.Intent.ActionKey.Value);

        // 2. Lv100 双目标持有 SpinningScythe 连击时，不再续打低效 NightmareScythe，切回单体高威力连击。
        var twoTargetComboBase = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 2.5f,
            extraHostileCount: 1,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 25_000, 1)],
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId or SoulSliceId or SoulScytheId
                ? s with { IsUsable = false }
                : s);
        var twoTargetComboFrame = twoTargetComboBase with
        {
            Player = twoTargetComboBase.Player with { Combo = new ComboSnapshot(SpinningScytheId, 20_000) }
        };
        var comboDecision = gcd(twoTargetComboFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, comboDecision.Outcome);
        Assert.Equal("slice", comboDecision.Intent.ActionKey.Value);

        // 3. 完人就绪且死亡烙印将在本 GCD 排队窗口内过期（200ms <= 400ms + 200ms）时，先补死亡之影再出完人。
        var expiringDdBeforePerfectio = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 2.5f,
            statuses:
            [
                new StatusSnapshot(1, PerfectioParataStatus, 1, 20_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 200, 1)
            ],
            actionOverride: s => s.CanonicalId is PlentifulHarvestId or HarvestMoonId
                ? s with { IsUsable = false }
                : s);
        expiringDdBeforePerfectio = expiringDdBeforePerfectio with
        {
            ExecutionWindow = expiringDdBeforePerfectio.ExecutionWindow with { GcdRemainingMs = 400 }
        };
        var ddBeforePerfectio = gcd(expiringDdBeforePerfectio, ctx);
        Assert.Equal(ResolverOutcome.Execute, ddBeforePerfectio.Outcome);
        Assert.Equal("shadow-of-death", ddBeforePerfectio.Intent.ActionKey.Value);
    }

    private static FrozenRotation FreezeReaperRotation()
    {
        var packageDir = PackageDirectory();
        var assemblyPath = Path.Combine(packageDir, "ReaperAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private static CombatFrame BuildReaperFrame(
        ActionCatalog catalog,
        ReaperGauge gauge,
        float distance = 2.5f,
        int extraHostileCount = 0,
        bool moving = false,
        bool inCombat = true,
        DutyState dutyState = DutyState.InProgress,
        bool isBetweenAreas = false,
        bool isDungeon = false,
        bool inBossBattle = false,
        bool isBoss = false,
        bool isDummy = false,
        uint targetHp = 100_000,
        uint targetMaxHp = 100_000,
        long? prePullOpenMs = null,
        bool pullWindowOpen = false,
        long? combatElapsedMs = null,
        StatusSnapshot[]? statuses = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.Reaper, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: Enemy);
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.Reaper, 100, 100_000, 100_000, 10_000, 10_000, false));
        harness.Gauge = new JobGaugePayload(JobGaugeKind.Reaper, 1, null) { Reaper = gauge };
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? (combatElapsedMs ?? 5_000) : null, prePullOpenMs, 1, 1,
            dutyState, 1, false, !isDungeon, false, 100)
        {
            IsDungeon = isDungeon,
            InBossBattle = inBossBattle,
            IsBetweenAreas = isBetweenAreas
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(Enemy);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 0.5f, 0f,
            false, false, null, null, true, true, false, inCombat, targetHp, targetMaxHp, 0, 0, null, IsDummy: isDummy)
        {
            IsBoss = isBoss
        });
        for (var i = 1; i <= extraHostileCount; i++)
        {
            var id = Enemy + (ulong)i;
            harness.Entities.Add(new EntitySnapshot(
                id, (uint)id, CombatEntityCategory.Hostile, new Vector3(distance, 0, i * 0.5f), 0.5f, 0f,
                false, false, null, null, true, true, false, inCombat, targetHp, targetMaxHp, 0, 0, null, IsDummy: false));
        }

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
                GcdDurationMs: 2_500,
                GcdRemainingMs: 0,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: 2,
                AllowedWeaves: 2,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: 2,
                CanSubmitGcd: true,
                OgcdQueueOpen: true,
                CanSubmitOgcd: true,
                SecondHalfOpen: false,
                ClosedForCycle: false,
                PrePullOpenMs: prePullOpenMs)
            {
                PullWindowOpen = pullWindowOpen
            }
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

    [Fact]
    public void ShroudBudgetProtectsDoubleEnshroudAndAllowsOddMinuteFillerWhenAffordable()
    {
        var frozen = FreezeReaperRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var defaultCtx = new ResolverContext(1, default);

        // 1. 距下次神秘环仅 28s、0 红魂 50 蓝魂：若此刻打填充附体会饿死 2m 双附体，必须保留 50 魂衣。
        var holdForBurstFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 25_000, 1)],
            actionOverride: state => state.CanonicalId switch
            {
                ArcaneCircleId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 28_000 },
                GluttonyId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 25_000 },
                _ => state
            });
        frozen.Update?.Invoke(holdForBurstFrame, lifecycleCtx);
        var heldResult = ogcd(holdForBurstFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.NoDecision, heldResult.Outcome);

        // 2. 奇数分钟距下次神秘环 70s 且暴食冷却中（25s）：预算确认可轻松攒回 50 魂衣，立即打出填充附体。
        var affordableFillerFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(20, 50, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 25_000, 1)],
            actionOverride: state => state.CanonicalId switch
            {
                ArcaneCircleId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 70_000 },
                GluttonyId => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 25_000 },
                _ => state
            });
        frozen.Update?.Invoke(affordableFillerFrame, lifecycleCtx);
        var fillerResult = ogcd(affordableFillerFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, fillerResult.Outcome);
        Assert.Equal("enshroud", fillerResult.Intent.ActionKey.Value);

        // 3. 关闭 auto-enshroud 开关时暂缓自动进入夜游魂衣。
        var holdEnshroudCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-enshroud"] = SettingValue.FromBool(false)
        });
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(affordableFillerFrame, holdEnshroudCtx).Outcome);
    }

    [Fact]
    public void FirstPositionalAutoMatchesPlayerSectorAndAutoTrueNorthRespectsLateWeaveAndFacing()
    {
        var frozen = FreezeReaperRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 无强化绞决/缢杀时，玩家站在背面（敌人朝 +X）自动选背面缢杀，站在侧面（敌人朝 +Z）自动选侧面绞决。
        var baseReaver = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, SoulReaverStatus, 1, 25_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 25_000, 1)
            ],
            actionOverride: state => state.CanonicalId switch
            {
                ArcaneCircleId or GluttonyId or EnshroudId or BloodStalkId
                    => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 },
                _ => state
            });

        // 默认敌人位于 (+2.5, 0, 0) 朝向 0 (+Z)，原点玩家位于侧面 → 选 Gibbet（侧面）。
        frozen.Update?.Invoke(baseReaver, lifecycleCtx);
        var flankPick = gcd(baseReaver, ctx);
        Assert.Equal(ResolverOutcome.Execute, flankPick.Outcome);
        Assert.Equal("gibbet", flankPick.Intent.ActionKey.Value);

        // 敌人转向 +X（π/2）后，原点玩家位于背面 → 选 Gallows（背面）。
        var rearReaver = baseReaver with
        {
            Entities = baseReaver.Entities.ToArray()
                .Select(e => e.ObjectId == Enemy ? e with { FacingRadians = MathF.PI * 0.5f } : e)
                .ToArray()
        };
        frozen.Update?.Invoke(rearReaver, lifecycleCtx);
        var rearPick = gcd(rearReaver, ctx);
        Assert.Equal(ResolverOutcome.Execute, rearPick.Outcome);
        Assert.Equal("gallows", rearPick.Intent.ActionKey.Value);

        // 2. 持有强化缢杀（必须打背）且玩家站在侧面（错误扇区）：
        //    GCD 前半段（1500ms）暂缓真北；末段（700ms）精准开启真北；已站背面则不浪费真北。
        var enhancedGallowsFlank = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, SoulReaverStatus, 1, 25_000, 1),
                new StatusSnapshot(1, EnhancedGallowsStatus, 1, 25_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 25_000, 1)
            ],
            actionOverride: state => state.CanonicalId switch
            {
                ArcaneCircleId or GluttonyId or EnshroudId or BloodStalkId
                    => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 },
                _ => state
            });

        var earlyWeaveWrongSector = enhancedGallowsFlank with
        {
            ExecutionWindow = enhancedGallowsFlank.ExecutionWindow with { CanSubmitGcd = false, CanSubmitOgcd = true, GcdRemainingMs = 1_500 }
        };
        frozen.Update?.Invoke(earlyWeaveWrongSector, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(earlyWeaveWrongSector, ctx).Outcome);

        var lateWeaveWrongSector = enhancedGallowsFlank with
        {
            ExecutionWindow = enhancedGallowsFlank.ExecutionWindow with { CanSubmitGcd = false, CanSubmitOgcd = true, GcdRemainingMs = 700 }
        };
        frozen.Update?.Invoke(lateWeaveWrongSector, lifecycleCtx);
        var tnResult = ogcd(lateWeaveWrongSector, ctx);
        Assert.Equal(ResolverOutcome.Execute, tnResult.Outcome);
        Assert.Equal("true-north", tnResult.Intent.ActionKey.Value);

        var lateWeaveRightSector = lateWeaveWrongSector with
        {
            Entities = lateWeaveWrongSector.Entities.ToArray()
                .Select(e => e.ObjectId == Enemy ? e with { FacingRadians = MathF.PI * 0.5f } : e)
                .ToArray()
        };
        frozen.Update?.Invoke(lateWeaveRightSector, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(lateWeaveRightSector, ctx).Outcome);

        var hostDisabled = lateWeaveWrongSector with { AutoTrueNorthEnabled = false };
        frozen.Update?.Invoke(hostDisabled, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(hostDisabled, ctx).Outcome);
    }

    [Fact]
    public void Potion28CadenceSkipsOpenerAndPoolsTripleEnshroudAtTwoMinutes()
    {
        var pack = JobCatalog.For(JobId.Reaper)!;
        var world = World(100);
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);

        var attempts = InRotation(world, (host, combat, loaded) =>
        {
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            Assert.True(loaded.Ui.SetSetting("potion-cadence", SettingValue.FromOptionKey("2-8")));
            loaded.Ui.PublishFrame();
            combat.IsAoeEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < 155_000; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                Assert.Equal(0u, world.LastFailureActionId);
            }

            return combat.Snapshot.Attempts
                .Where(a => a.State == ActionAttemptState.Confirmed)
                .OrderBy(a => a.SubmittedAtMs)
                .ToArray();
        });

        var potionCasts = attempts.Where(a => a.ActionKind == ActionKind.Potion).ToArray();
        Assert.Single(potionCasts);
        Assert.True(potionCasts[0].SubmittedAtMs >= 110_000, $"Expected 2-8 potion to skip opener and drink at ~2m, actual {potionCasts[0].SubmittedAtMs}ms.");

        var burst2mEnshrouds = attempts.Count(a => a.ActualId == EnshroudId && a.SubmittedAtMs is >= 112_000 and <= 152_000);
        Assert.True(burst2mEnshrouds >= 3, $"Expected triple Enshroud (>= 3) in 2m potion window, actual {burst2mEnshrouds}.");
    }

    [Fact]
    public void ForcedFrontPositionalWindowUsesAutoTrueNorthWithZeroWaste()
    {
        var world = World(100);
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
        world.SetEntities([Self(), boss]);

        var scenario = new MeleeEncounterScenario("rpr-forced-front")
        {
            ChaseBoss = true,
            FollowDesiredPositional = true,
            ForcedSectors = [new ForcedSectorWindow(0, 45_000, JobActionPositional.Front)],
            Imperfection = MovementImperfectionProfile.Ideal,
            MovementSeed = 11,
        };

        var report = InRotation(world, (host, combat, loaded) =>
        {
            Assert.DoesNotContain(loaded.Ui.Definition.Controls, c => c.Key == "auto-true-north");
            loaded.Ui.PublishFrame();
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
        Assert.True(report.TrueNorthCasts >= 1);
        Assert.True(report.PositionalTrueNorthSaves >= 1);
        Assert.Equal(0, report.TrueNorthWastedCasts);
    }

    [Fact]
    public void DowntimeSoulsowCastsDuringUntargetableAndProtectsActiveExecutioner()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 战斗中全图无可攻击目标（典型上天停手）且静止无魂种：自动读条播魂种白嫖收获月。
        var untargetableBase = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: true,
            moving: false);
        var untargetableFrame = untargetableBase with
        {
            CurrentTarget = default,
            Entities = untargetableBase.Entities.ToArray()
                .Select(e => e.ObjectId == Enemy ? e with { IsTargetable = false } : e)
                .ToArray()
        };
        var soulsowDecision = gcd(untargetableFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, soulsowDecision.Outcome);
        Assert.Equal("soulsow", soulsowDecision.Intent.ActionKey.Value);

        // 2. 上天瞬间若仍持有处刑人或妖异之镰，禁止施放播魂种以免顶掉高威力连段。
        var withExecutionerBase = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: true,
            moving: false,
            statuses: [new StatusSnapshot(1, ExecutionerStatus, 1, 25_000, 2)]);
        var withExecutioner = withExecutionerBase with
        {
            CurrentTarget = default,
            Entities = withExecutionerBase.Entities.ToArray()
                .Select(e => e.ObjectId == Enemy ? e with { IsTargetable = false } : e)
                .ToArray()
        };
        Assert.Equal(ResolverOutcome.NoDecision, gcd(withExecutioner, ctx).Outcome);

        // 3. 移动中或存在可选中敌人时不读战斗中播魂种。
        var movingUntargetable = untargetableFrame with
        {
            Player = untargetableFrame.Player with { IsMoving = true }
        };
        Assert.Equal(ResolverOutcome.NoDecision, gcd(movingUntargetable, ctx).Outcome);
    }

    [Fact]
    public void CommunioFallsBackToInstantReapingWhenDowntimeTooShortAndProtectsOblatio()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 距离停手仅剩 1.0s（不足以完成 1.3s 团契读条）：最后 1 层夜游魂回退瞬发收割避免断条浪费。
        var shortDowntimeFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 1, 10_000),
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 10_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ]) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 1_000 }
        };
        var instantFallback = gcd(shortDowntimeFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, instantFallback.Outcome);
        Assert.Equal("void-reaping", instantFallback.Intent.ActionKey.Value);

        // 2. 仍持有祭牲预备（Oblatio）且距离停手 2.4s（无完人预备）：先打收割留出祭牲插槽，不提前团契吞掉 700 威力祭牲。
        var oblatioProtectedFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 2, 10_000),
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 10_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.OblatioStatus, 1, 10_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ]) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 2_400 }
        };
        var reapBeforeSacrificium = gcd(oblatioProtectedFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, reapBeforeSacrificium.Outcome);
        Assert.Equal("void-reaping", reapBeforeSacrificium.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(6.48f, 2, false, true)]
    [InlineData(6.50f, 1, false, true)]
    [InlineData(6.51f, 1, false, false)]
    [InlineData(6.91f, 2, false, false)]
    [InlineData(6.91f, 3, false, false)]
    [InlineData(6.91f, 2, true, true)]
    public void WhorlOfDeathChecksPrimaryCoverageButCanStillMarkNearbyBoss(
        float centerDistance, int nearbyCount, bool nearbyBossNeedsMark, bool expectWhorl)
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var frame = BuildReaperFrame(
            frozen.ActionCatalog, default, distance: centerDistance, extraHostileCount: nearbyCount,
            statuses: [new StatusSnapshot(1, ArcaneCircleStatus, 1, 15_000, 1)],
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId
                ? s with { IsUsable = false }
                : s);

        // 主目标半径 1.5 码，中心距 6.5 码恰好擦边。自身圆不额外加玩家半径。
        var entities = frame.Entities.ToArray();
        entities[0] = entities[0] with { HitboxRadiusYalms = 1.5f };
        for (var i = 1; i < entities.Length; i++)
            entities[i] = entities[i] with { PositionYalms = new Vector3(0, 0, i), IsBoss = nearbyBossNeedsMark && i == 1 };
        frame = frame with
        {
            Player = frame.Player with { HitboxRadiusYalms = 0.5f },
            Entities = entities,
            EntityIndex = default
        };

        var decision = gcd(frame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        if (expectWhorl)
            Assert.Equal("whorl-of-death", decision.Intent.ActionKey.Value);
        else
            Assert.NotEqual("whorl-of-death", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void MidRangeOutOfMeleeUsesConeLemuresScytheWhorlOfDeathAndTwoTargetGluttony()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 夜游魂附体期间被迫远离至 6 码（超 3 码近战但在 8 码扇形内）：用夜游魂钐割消耗虚空魂不空转。
        var midRangeEnshroud = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 2, 3, 15_000),
            distance: 6.0f,
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 15_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId == ArcaneCircleId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s);
        var scytheDecision = ogcd(midRangeEnshroud, ctx);
        Assert.Equal(ResolverOutcome.Execute, scytheDecision.Outcome);
        Assert.Equal("lemures-scythe", scytheDecision.Intent.ActionKey.Value);

        // 2. 距离 4.5 码（超 3 码近战但在 5 码圆圈内）且目标缺死亡烙印：回退死亡之涡补齐 +10% 易伤。
        var midRangeNoDd = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 4.5f,
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId
                ? s with { IsUsable = false }
                : s);
        var whorlDecision = gcd(midRangeNoDd, ctx);
        Assert.Equal(ResolverOutcome.Execute, whorlDecision.Outcome);
        Assert.Equal("whorl-of-death", whorlDecision.Intent.ActionKey.Value);

        // 3. 距离 6 码双目标扇形内、灵魂 50 且暴食就绪：允许打出暴食 + 双处刑人断首顺劈。
        var midRangeTwoTargetGluttony = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 0, 0, 0, 0),
            distance: 6.0f,
            extraHostileCount: 1,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: s => s.CanonicalId is ArcaneCircleId or EnshroudId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s);
        var gluttonyDecision = ogcd(midRangeTwoTargetGluttony, ctx);
        Assert.Equal(ResolverOutcome.Execute, gluttonyDecision.Outcome);
        Assert.Equal("gluttony", gluttonyDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void EnhancedHarpeCountdownPullWaitsUntil300MsAndAllowsMoving()
    {
        var frozen = FreezeReaperRotation();
        var pull = frozen.ResolverHandlers["Pull:reaper-pull"];
        var ctx = new ResolverContext(1, default);

        // 1. 倒计时提前挂好强化勾刃（0s 瞬发）时，1200ms 处不得提前开怪。
        var earlyFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 15f,
            moving: true,
            inCombat: false,
            isBoss: true,
            prePullOpenMs: 1_200,
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1),
                new StatusSnapshot(1, EnhancedHarpeStatus, 1, 12_000, 1)
            ]);
        Assert.Equal(ResolverOutcome.NoDecision, pull(earlyFrame, ctx).Outcome);

        // 2. 倒计时进 250ms 时，即使正在移动也立即瞬发强化勾刃开怪。
        var pullFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 15f,
            moving: true,
            inCombat: false,
            isBoss: true,
            prePullOpenMs: 250,
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1),
                new StatusSnapshot(1, EnhancedHarpeStatus, 1, 10_000, 1)
            ]);
        var pullDecision = pull(pullFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, pullDecision.Outcome);
        Assert.Equal("harpe", pullDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void MovingEnshroudLastStackNearExpiryFallsBackToInstantReapingAndExpiringEnhancedHarpeWinsAtRange()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 移动中最后 1 层夜游魂且附体剩余仅 1.5s（无法站定读完 1.3s 团契）：放行瞬发收割避免过期拿 0 威力。
        var movingExpiringEnshroud = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 1, 1_500),
            moving: true,
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 1_500, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ]);
        var instantReaping = gcd(movingExpiringEnshroud, ctx);
        Assert.Equal(ResolverOutcome.Execute, instantReaping.Outcome);
        Assert.Equal("void-reaping", instantReaping.Intent.ActionKey.Value);

        // 2. 脱离近战同时持有播魂种与临期强化勾刃（<= 3s）：优先打出临期瞬发强化勾刃吃 -5s 位移减 CD，保留收获月。
        var expiringEnhancedHarpeAtRange = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 12f,
            moving: true,
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1),
                new StatusSnapshot(1, EnhancedHarpeStatus, 1, 2_200, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId
                ? s with { IsUsable = false }
                : s);
        var harpeFirst = gcd(expiringEnhancedHarpeAtRange, ctx);
        Assert.Equal(ResolverOutcome.Execute, harpeFirst.Outcome);
        Assert.Equal("harpe", harpeFirst.Intent.ActionKey.Value);
    }

    [Fact]
    public void MobilityNamedCommandsExecuteWhenReadyAndGuardRegressThreshold()
    {
        var frozen = FreezeReaperRotation();
        var emptyContext = new NamedCommandContext(0, default);
        var frame = BuildCommandFrame(frozen.ActionCatalog);

        var ingress = frozen.CommandHandlers["util.hells_ingress"](frame, emptyContext);
        Assert.Equal(NamedCommandOutcome.Execute, ingress.Outcome);
        Assert.Equal("hells-ingress", ingress.Intent.ActionKey.Value);

        var egress = frozen.CommandHandlers["util.hells_egress"](frame, emptyContext);
        Assert.Equal(NamedCommandOutcome.Execute, egress.Outcome);
        Assert.Equal("hells-egress", egress.Intent.ActionKey.Value);

        // 未持有地狱之门回退阈值状态（Threshold）时拒绝回退；持有状态时正常放行。
        Assert.Equal(NamedCommandOutcome.Rejected, frozen.CommandHandlers["util.regress"](frame, emptyContext).Outcome);

        var withThreshold = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            statuses: [new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.ThresholdStatus, 1, 8_000, 1)]);
        var regress = frozen.CommandHandlers["util.regress"](withThreshold, emptyContext);
        Assert.Equal(NamedCommandOutcome.Execute, regress.Outcome);
        Assert.Equal("regress", regress.Intent.ActionKey.Value);
    }

    [Fact]
    public void UnboundedArcaneCircleCooldownDoesNotOverflowAndEnshroudedPotionUsesBurstPotionGuard()
    {
        var frozen = FreezeReaperRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];

        // 1. 神秘环冷却为 long.MaxValue（如未解锁/极端哨兵值）且开启爆发药 + 2-8 节奏时，魂衣预算不得溢出，50 魂衣仍可安全开夜游魂衣。
        var pot28Ctx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true),
            ["potion-cadence"] = SettingValue.FromOptionKey("2-8"),
            ["burst-mode"] = SettingValue.FromOptionKey("auto"),
        });
        var unboundedAcFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 0, 0, 0),
            isBoss: true,
            combatElapsedMs: 60_000,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: s => s.CanonicalId switch
            {
                ArcaneCircleId => s with { IsUnlocked = true, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = long.MaxValue },
                GluttonyId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                _ => s
            });
        var unboundedDecision = ogcd(unboundedAcFrame, pot28Ctx);
        Assert.Equal(ResolverOutcome.Execute, unboundedDecision.Outcome);
        Assert.Equal("enshroud", unboundedDecision.Intent.ActionKey.Value);

        // 2. 夜游魂附体期间喝药必须统一走 BurstPotionGuard.CanUse：
        //    GcdRemainingMs=850ms 但延迟+安全余量=120ms（总需求 920ms）时不得卡 GCD 喝药；950ms 时允许喝药；非首领/木桩目标禁止喝药。
        var pot06Ctx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true),
            ["potion-cadence"] = SettingValue.FromOptionKey("0-6"),
        });
        var baseEnshroudPotion = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 0, 4, 15_000),
            isBoss: true,
            combatElapsedMs: 120_000,
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 15_000, 1),
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 16_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId is ArcaneCircleId or SacrificiumId or LemuresSliceId or LemuresScytheId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s);

        var tightWeaveFrame = baseEnshroudPotion with
        {
            ExecutionWindow = baseEnshroudPotion.ExecutionWindow with
            {
                GcdRemainingMs = 850,
                EstimatedLatencyMs = 80,
                SafetyMarginMs = 40
            }
        };
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(tightWeaveFrame, pot06Ctx).Outcome);

        var safeWeaveFrame = baseEnshroudPotion with
        {
            ExecutionWindow = baseEnshroudPotion.ExecutionWindow with
            {
                GcdRemainingMs = 950,
                EstimatedLatencyMs = 80,
                SafetyMarginMs = 40
            }
        };
        var potionDecision = ogcd(safeWeaveFrame with { AutoPotionEnabled = true }, pot06Ctx);
        Assert.Equal(ResolverOutcome.Execute, potionDecision.Outcome);
        Assert.Equal("potion", potionDecision.Intent.ActionKey.Value);

        var nonBossTargetFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 0, 4, 15_000),
            isDungeon: true,
            isBoss: false,
            isDummy: false,
            combatElapsedMs: 120_000,
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 15_000, 1),
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 16_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId is ArcaneCircleId or SacrificiumId or LemuresSliceId or LemuresScytheId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s) with
        {
            ExecutionWindow = baseEnshroudPotion.ExecutionWindow with { GcdRemainingMs = 950 }
        };
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(nonBossTargetFrame, pot06Ctx).Outcome);
    }

    [Fact]
    public void DowntimeSoulsowSkipsWhenAoeDisabledOrPerfectioExpiringOrShortWorldHint()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        var untargetableBase = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: true,
            moving: false);
        var untargetable = untargetableBase with
        {
            CurrentTarget = default,
            Entities = untargetableBase.Entities.ToArray()
                .Select(e => e.ObjectId == Enemy ? e with { IsTargetable = false } : e)
                .ToArray()
        };

        // 1. 收获月属于单体必打溅射技（DealsAreaDamage），AoeDisabled 时仍允许在停手期读条播魂种。
        var aoeDisabledSoulsow = gcd(untargetable with { AoeDisabled = true }, ctx);
        Assert.Equal(ResolverOutcome.Execute, aoeDisabledSoulsow.Outcome);
        Assert.Equal("soulsow", aoeDisabledSoulsow.Intent.ActionKey.Value);

        // 2. 持有临期完人预备（<= 10s）时禁止读条 5s 播魂种以免过期损失 1300 威力。
        var expiringPerfectioBase = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            inCombat: true,
            moving: false,
            statuses: [new StatusSnapshot(1, PerfectioParataStatus, 1, 8_000, 1)]);
        var expiringPerfectio = expiringPerfectioBase with
        {
            CurrentTarget = default,
            Entities = expiringPerfectioBase.Entities.ToArray()
                .Select(e => e.ObjectId == Enemy ? e with { IsTargetable = false } : e)
                .ToArray()
        };
        Assert.Equal(ResolverOutcome.NoDecision, gcd(expiringPerfectio, ctx).Outcome);

        // 3. WorldHints 明确指示停手剩余 < 5.5s 时跳过；>= 5.5s 时正常读条播魂种。
        var shortDowntime = untargetable with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 0, NextDowntimeEndInMs = 4_000 }
        };
        Assert.Equal(ResolverOutcome.NoDecision, gcd(shortDowntime, ctx).Outcome);

        var longDowntime = untargetable with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 0, NextDowntimeEndInMs = 6_000 }
        };
        var longDecision = gcd(longDowntime, ctx);
        Assert.Equal(ResolverOutcome.Execute, longDecision.Outcome);
        Assert.Equal("soulsow", longDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DeathsDesignRefreshBucketDistinguishes7500And8000InForecastMemo()
    {
        var frozen = FreezeReaperRotation();
        var targeting = frozen.AoeTargeting;
        Assert.NotNull(targeting);

        // 同帧（相同 FrameId）下两目标沿 +X 轴排列（2.5y 与 6.5y，共处大丰收 15y 直线但主目标 5y 圆圈仅含自身），
        // 死亡烙印剩余 7800ms 且持有大丰收预备：
        // refresh=7500 时不续烙印（前瞻出大丰收直线 AoE，返回有效选敌）；refresh=8000 时应续死亡之影（不再返回大丰收选敌）。
        var baseFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.ImmortalSacrificeStatus, 1, 20_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 7_800, 1),
                new StatusSnapshot(Enemy + 1, DeathsDesignStatus, 1, 7_800, 1)
            ],
            actionOverride: s => s.CanonicalId is ArcaneCircleId or GluttonyId or SacrificiumId or GrimSwatheId or LemuresScytheId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s);
        var lineSecondEnemy = Hostile(Enemy + 1, 6.5f, 0f).Snapshot;
        var frame = baseFrame with
        {
            Entities = baseFrame.Entities.ToArray().Append(lineSecondEnemy).ToArray(),
            ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 0 }
        };
        var enemies = frame.Entities.ToArray().Where(e => e.IsHostile == true).ToArray();
        var candidates = enemies.Select(e => new AoeTargetCandidate(e, 1.0)).ToArray();
        var aoeCtx = new AoeTargetingContext(candidates, enemies, ReadOnlyMemory<EntitySnapshot>.Empty, Enemy);

        var ctx7500 = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["deaths-design-refresh-ms"] = SettingValue.FromInt64(7_500)
        });
        var ctx8000 = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["deaths-design-refresh-ms"] = SettingValue.FromInt64(8_000)
        });

        var decision7500 = targeting!(frame, ctx7500, aoeCtx);
        var decision8000 = targeting!(frame, ctx8000, aoeCtx);

        Assert.True(decision7500.IsValid);
        Assert.Equal("plentiful-harvest", decision7500.ActionKey.Value);
        Assert.False(decision8000.IsValid);
    }

    [Fact]
    public void MobilityNamedCommandsRejectReplacedIngressEgressAndAllowRegressFallback()
    {
        var frozen = FreezeReaperRotation();
        var emptyContext = new NamedCommandContext(0, default);

        // 1. 当地狱入境/出境槽位被客户端替换为 RegressId（24403）时，util.hells_ingress / util.hells_egress 必须拒绝，防止误传回传送门。
        var replacedFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            statuses: [new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.ThresholdStatus, 1, 8_000, 1)],
            actionOverride: s => s.CanonicalId switch
            {
                AEAssist4.Jobs.Reaper.ReaperJobFacts.HellsIngressId or AEAssist4.Jobs.Reaper.ReaperJobFacts.HellsEgressId =>
                    s with { ResolvedId = AEAssist4.Jobs.Reaper.ReaperJobFacts.RegressId, IsUsable = true, IsOffCooldown = true },
                AEAssist4.Jobs.Reaper.ReaperJobFacts.RegressId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_000 },
                _ => s
            });

        Assert.Equal(NamedCommandOutcome.Rejected, frozen.CommandHandlers["util.hells_ingress"](replacedFrame, emptyContext).Outcome);
        Assert.Equal(NamedCommandOutcome.Rejected, frozen.CommandHandlers["util.hells_egress"](replacedFrame, emptyContext).Outcome);

        // 2. Regress 直接键不可用但客户端已将 HellsEgress 槽位替换为 RegressId 时，util.regress 应回退通过该替换槽位执行。
        var egressReplacedFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            statuses: [new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.ThresholdStatus, 1, 8_000, 1)],
            actionOverride: s => s.CanonicalId switch
            {
                AEAssist4.Jobs.Reaper.ReaperJobFacts.HellsEgressId =>
                    s with { ResolvedId = AEAssist4.Jobs.Reaper.ReaperJobFacts.RegressId, IsUsable = true, IsOffCooldown = true },
                AEAssist4.Jobs.Reaper.ReaperJobFacts.RegressId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_000 },
                _ => s
            });

        var fallbackRegress = frozen.CommandHandlers["util.regress"](egressReplacedFrame, emptyContext);
        Assert.Equal(NamedCommandOutcome.Execute, fallbackRegress.Outcome);
        Assert.Equal("hells-egress", fallbackRegress.Intent.ActionKey.Value);
    }

    [Fact]
    public void EnshroudedSacrificiumAndLemureTakePriorityOverPotion()
    {
        var frozen = FreezeReaperRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var pot06Ctx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true),
            ["potion-cadence"] = SettingValue.FromOptionKey("0-6"),
        });

        // 1. 附体内同时具备祭牲（Oblatio）、夜游魂切割（VoidShroud=2）与可饮用爆发药时，必须先打祭牲。
        var withSacrificium = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 2, 3, 15_000),
            isBoss: true,
            combatElapsedMs: 120_000,
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 15_000, 1),
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 16_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.OblatioStatus, 1, 15_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId == ArcaneCircleId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s) with
        {
            ExecutionWindow = BuildReaperFrame(frozen.ActionCatalog, new ReaperGauge(0, 50, 2, 3, 15_000)).ExecutionWindow with
            {
                GcdRemainingMs = 950,
                EstimatedLatencyMs = 80,
                SafetyMarginMs = 40
            }
        };

        var sacrificiumFirst = ogcd(withSacrificium, pot06Ctx);
        Assert.Equal(ResolverOutcome.Execute, sacrificiumFirst.Outcome);
        Assert.Equal("sacrificium", sacrificiumFirst.Intent.ActionKey.Value);

        // 2. 祭牲冷却中且持有 2 层虚空魂时，优先夜游魂切割，不能被爆发药插队吞掉。
        var withLemureOnly = withSacrificium with
        {
            ActionStates = withSacrificium.ActionStates.ToArray()
                .Select(s => s.CanonicalId == SacrificiumId
                    ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                    : s)
                .ToArray()
        };
        var lemureSecond = ogcd(withLemureOnly, pot06Ctx);
        Assert.Equal(ResolverOutcome.Execute, lemureSecond.Outcome);
        Assert.Equal("lemures-slice", lemureSecond.Intent.ActionKey.Value);

        // 3. 祭牲与夜游魂切割均不可用时，若存在空闲安全单插槽再补喝爆发药。
        var freeSlotPotion = withLemureOnly with
        {
            ActionStates = withLemureOnly.ActionStates.ToArray()
                .Select(s => s.CanonicalId is LemuresSliceId or LemuresScytheId
                    ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                    : s)
                .ToArray()
        };
        var potionThird = ogcd(freeSlotPotion with { AutoPotionEnabled = true }, pot06Ctx);
        Assert.Equal(ResolverOutcome.Execute, potionThird.Outcome);
        Assert.Equal("potion", potionThird.Intent.ActionKey.Value);
    }

    [Fact]
    public void Opener2gAnd3gArcaneCircleHoldSurvivesPrePullHarpeTiming()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];

        // 1. 2G 起手：即使带上 -1.4s 倒计时预拉勾刃使首 GCD 结束到达 CombatElapsedMs=2600ms，Soul<50 时神秘环仍需等待灵魂切割。
        var ctx2g = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["opener-arcane-gcd"] = SettingValue.FromOptionKey("2g")
        });
        var frame2gHold = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(10, 0, 0, 0, 0),
            combatElapsedMs: 2_600,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 28_000, 1)],
            actionOverride: s => s.CanonicalId is EnshroudId or GluttonyId or BloodStalkId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(frame2gHold, ctx2g).Outcome);

        var frame2gReady = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(60, 0, 0, 0, 0),
            combatElapsedMs: 3_600,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 27_000, 1)],
            actionOverride: s => s.CanonicalId is EnshroudId or GluttonyId or BloodStalkId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s);
        var ac2g = ogcd(frame2gReady, ctx2g);
        Assert.Equal(ResolverOutcome.Execute, ac2g.Outcome);
        Assert.Equal("arcane-circle", ac2g.Intent.ActionKey.Value);

        // 2. 3G 起手：CombatElapsedMs=4800ms 且未打切割连击起手时，先打切割顺延灵魂切割并继续暂缓神秘环；
        //    到 6200ms 持有切割连击时释放灵魂切割，随后灵魂>=50 立即开启神秘环。
        var ctx3g = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["opener-arcane-gcd"] = SettingValue.FromOptionKey("3g")
        });
        var frame3gSlice = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(10, 0, 0, 0, 0),
            combatElapsedMs: 4_800,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 26_000, 1)],
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId or EnshroudId or GluttonyId or BloodStalkId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s);
        var gcdSlice = gcd(frame3gSlice, ctx3g);
        Assert.Equal(ResolverOutcome.Execute, gcdSlice.Outcome);
        Assert.Equal("slice", gcdSlice.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(frame3gSlice, ctx3g).Outcome);

        var frame3gSoulSlice = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(20, 0, 0, 0, 0),
            combatElapsedMs: 6_200,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 26_000, 1)],
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId or EnshroudId or GluttonyId or BloodStalkId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s);
        frame3gSoulSlice = frame3gSoulSlice with
        {
            Player = frame3gSoulSlice.Player with { Combo = new ComboSnapshot(SliceId, 20_000) }
        };
        var gcdSoul = gcd(frame3gSoulSlice, ctx3g);
        Assert.Equal(ResolverOutcome.Execute, gcdSoul.Outcome);
        Assert.Equal("soul-slice", gcdSoul.Intent.ActionKey.Value);

        var frame3gAcReady = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(70, 0, 0, 0, 0),
            combatElapsedMs: 6_500,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 26_000, 1)],
            actionOverride: s => s.CanonicalId is EnshroudId or GluttonyId or BloodStalkId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s);
        var ac3g = ogcd(frame3gAcReady, ctx3g);
        Assert.Equal(ResolverOutcome.Execute, ac3g.Outcome);
        Assert.Equal("arcane-circle", ac3g.Intent.ActionKey.Value);
    }

    [Fact]
    public void ShroudBudgetDoesNotOvercountFullChargeSoulSliceOrPostBurstGluttony()
    {
        var frozen = FreezeReaperRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var defaultCtx = new ResolverContext(1, default);

        // 距下波神秘环 35s、暴食冷却 38s（爆发后 3s 才好，不能计入爆发前 50 魂衣重建），
        // 灵魂切割 2/2 满层（NextChargeRemainingMs=0）：最多只能打出 2 次灵魂切割 + 约 5 个连击（共 150 灵魂 -> 30 魂衣），
        // 不足以在 50 魂衣填充附体后重建 50 魂衣，因此必须保留 50 魂衣给 2m 双附体。
        var frame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 25_000, 1)],
            actionOverride: s => s.CanonicalId switch
            {
                ArcaneCircleId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 35_000 },
                GluttonyId => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 38_000 },
                SoulSliceId => s with { CurrentCharges = 2, MaximumCharges = 2, NextChargeRemainingMs = 0 },
                _ => s
            });
        frozen.Update?.Invoke(frame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(frame, defaultCtx).Outcome);
    }

    [Fact]
    public void AoeDisabledAllowsSingleTargetSplashFinishersAndPreservesOrderB()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 关闭 AoE 时大丰收仍作为单体必打溅射技正常施放，因此 Order B 应继续让位大丰收而不抢开 50 魂衣附体。
        var orderBFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.ImmortalSacrificeStatus, 1, 20_000, 1),
                new StatusSnapshot(1, ArcaneCircleStatus, 1, 15_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId is ArcaneCircleId or GluttonyId or BloodStalkId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s) with
        {
            AoeDisabled = true
        };
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(orderBFrame, ctx).Outcome);
        var plentifulDecision = gcd(orderBFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, plentifulDecision.Outcome);
        Assert.Equal("plentiful-harvest", plentifulDecision.Intent.ActionKey.Value);

        // 2. 关闭 AoE 时，团契、完人、收获月、祭牲与暴食等单体必打溅射技均不得被阻断。
        var communioFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 1, 10_000),
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 10_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ]) with
        {
            AoeDisabled = true
        };
        var communioDecision = gcd(communioFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, communioDecision.Outcome);
        Assert.Equal("communio", communioDecision.Intent.ActionKey.Value);

        var perfectioFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            statuses:
            [
                new StatusSnapshot(1, PerfectioParataStatus, 1, 15_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ]) with
        {
            AoeDisabled = true
        };
        var perfectioDecision = gcd(perfectioFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, perfectioDecision.Outcome);
        Assert.Equal("perfectio", perfectioDecision.Intent.ActionKey.Value);

        var harvestMoonFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 12f,
            statuses:
            [
                new StatusSnapshot(1, SoulsowStatus, 1, int.MaxValue, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId
                ? s with { IsUsable = false }
                : s) with
        {
            AoeDisabled = true
        };
        var harvestMoonDecision = gcd(harvestMoonFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, harvestMoonDecision.Outcome);
        Assert.Equal("harvest-moon", harvestMoonDecision.Intent.ActionKey.Value);

        var sacrificiumFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 4, 15_000),
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 15_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.OblatioStatus, 1, 15_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId == ArcaneCircleId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s) with
        {
            AoeDisabled = true
        };
        var sacrificiumDecision = ogcd(sacrificiumFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, sacrificiumDecision.Outcome);
        Assert.Equal("sacrificium", sacrificiumDecision.Intent.ActionKey.Value);

        var gluttonyFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 0, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: s => s.CanonicalId is ArcaneCircleId or EnshroudId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s) with
        {
            AoeDisabled = true
        };
        var gluttonyDecision = ogcd(gluttonyFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, gluttonyDecision.Outcome);
        Assert.Equal("gluttony", gluttonyDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void PreDowntimeDeathsDesignShiftedBurstEnshroudFirstAndCommunioGcdLeadWork()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. WorldHints 指示 3s 后停手、死亡烙印尚余 2s 且无高价值后续时，跳过 300p 死亡之影不浪费末拍。
        var preDowntimeDdFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(20, 10, 0, 0, 0),
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 2_000, 1)],
            actionOverride: s => s.CanonicalId is ArcaneCircleId or EnshroudId or GluttonyId or BloodStalkId or SoulSliceId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 3_000 }
        };
        var preDowntimeGcd = gcd(preDowntimeDdFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, preDowntimeGcd.Outcome);
        Assert.NotEqual("shadow-of-death", preDowntimeGcd.Intent.ActionKey.Value);

        // 2. 错峰停手复工后神秘环已就绪（CD=0）、魂衣 >= 50 且烙印充足时，神秘环先让位给夜游魂衣开启一附体以保全双附体 + 完人。
        var shiftedBurstFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 0, 0, 0),
            combatElapsedMs: 130_000,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 25_000, 1)],
            actionOverride: s => s.CanonicalId is GluttonyId or BloodStalkId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s);
        var shiftedOgcd = ogcd(shiftedBurstFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, shiftedOgcd.Outcome);
        Assert.Equal("enshroud", shiftedOgcd.Intent.ActionKey.Value);

        // 3. 团契读条判定计入 GcdLeadMs：队列余量 500ms + 1350ms 读条 > 1500ms 停手余量时改用瞬发收割防断条。
        var scheduler = new CombatScheduler();
        var communioLeadFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 1, 8_000),
            statuses:
            [
                new StatusSnapshot(1, EnshroudedStatus, 1, 8_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ]) with
        {
            ExecutionWindow = scheduler.CalculateWindow(new ExecutionHostState(5_000, 1, 500, 1_500, 0, false)),
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 1_500 }
        };
        var communioFallback = gcd(communioLeadFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, communioFallback.Outcome);
        Assert.NotEqual("communio", communioFallback.Intent.ActionKey.Value);
    }

    [Fact]
    public void CommunioHardcastGuardsDdProtectionProactiveArcaneCrestAndFeintFollowUpWork()
    {
        var frozen = FreezeReaperRotation();
        var lifecycle = new LifecycleContext(1, default);
        var ctx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];

        // 1. WorldHints.MaxCastTimeMs = 900ms < 1300ms 团契读条：禁止起手团契；附体临期（<=2.5s）直接倾泻瞬发收割防夜游魂过期。
        var tightCastCommunio = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 1, 2_000),
            isBoss: true,
            statuses:
            [
                new(1, EnshroudedStatus, 1, 2_000, 1),
                new(Enemy, DeathsDesignStatus, 1, 20_000, 1),
            ]) with
        {
            WorldHints = new WorldHints { IsAvailable = true, MaxCastTimeMs = 900 }
        };
        frozen.Update?.Invoke(tightCastCommunio, lifecycle);
        var urgentReaping = gcd(tightCastCommunio, ctx);
        Assert.Equal(ResolverOutcome.Execute, urgentReaping.Outcome);
        Assert.NotEqual("communio", urgentReaping.Intent.ActionKey.Value);

        // 2. 团契刚被 CastCancelled 且存在移动压力（IsPositionSafe == false）：450ms 内防抖不复读团契。
        var cancelEvent = new CombatEvent(CombatEventKind.CastCancelled, 1, CommunioId, 5_000, 0, 1);
        var cancelFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 1, 8_000),
            isBoss: true,
            statuses:
            [
                new(1, EnshroudedStatus, 1, 8_000, 1),
                new(Enemy, DeathsDesignStatus, 1, 20_000, 1),
            ]) with
        {
            Header = new(5_000, 1, 1),
            Events = new CombatEventBatch(4_900, 5_000, new EventLoss(EventLossKind.Complete, null), new[] { cancelEvent }),
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = false, MaxCastTimeMs = 2_000 }
        };
        frozen.Update?.Invoke(cancelFrame, lifecycle);
        var debouncedCommunio = gcd(cancelFrame with { Header = new(5_200, 1, 1) }, ctx);
        Assert.NotEqual("communio", debouncedCommunio.Outcome == ResolverOutcome.Execute ? debouncedCommunio.Intent.ActionKey.Value : string.Empty);

        // 3. 停手 5s 播魂种同样受 MaxCastTimeMs < 5000ms 约束。
        var shortCastSoulsowBase = BuildReaperFrame(frozen.ActionCatalog, new ReaperGauge(0, 0, 0, 0, 0), inCombat: true, moving: false);
        var shortCastSoulsow = shortCastSoulsowBase with
        {
            CurrentTarget = default,
            Entities = shortCastSoulsowBase.Entities.ToArray()
                .Select(e => e.ObjectId == Enemy ? e with { IsTargetable = false } : e)
                .ToArray(),
            WorldHints = new WorldHints { IsAvailable = true, MaxCastTimeMs = 3_000 }
        };
        Assert.Equal(ResolverOutcome.NoDecision, gcd(shortCastSoulsow, ctx).Outcome);

        // 4. 死亡烙印剩余 1200ms < GcdRemainingMs(1800)：暂缓隐匿挥割，防止锁定妖异之镰后绞决/缢杀裸吃断烙印。
        var shortDdBloodStalk = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 0, 0, 0, 0),
            isBoss: true,
            statuses: [new(Enemy, DeathsDesignStatus, 1, 1_200, 1)],
            actionOverride: s => s.CanonicalId is ArcaneCircleId or GluttonyId or EnshroudId or TrueNorthId or ArcaneCrestId
                || s.ActionKey.Value == "potion"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s) with
        {
            ExecutionWindow = BuildReaperFrame(frozen.ActionCatalog, new ReaperGauge(50, 0, 0, 0, 0)).ExecutionWindow with
            {
                GcdRemainingMs = 1_800,
                CanSubmitGcd = false,
                CanSubmitOgcd = true,
                RemainingWeaveCapacity = 2,
            }
        };
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(shortDdBloodStalk, ctx).Outcome);

        // 5. 夜游魂 >= 2 层切目标/断烙印且剩余 >= 7s：先补死亡之影再继续收割；且 3 层断烙印时暂缓祭牲等烙印落地。
        var enshroudTwoStackNoDd = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 2, 8_000),
            isBoss: true,
            statuses: [new(1, EnshroudedStatus, 1, 8_000, 1)]);
        var recoverDd = gcd(enshroudTwoStackNoDd, ctx);
        Assert.Equal(ResolverOutcome.Execute, recoverDd.Outcome);
        Assert.Equal("shadow-of-death", recoverDd.Intent.ActionKey.Value);

        var sacrificiumNoDd = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 3, 10_000),
            isBoss: true,
            statuses:
            [
                new(1, EnshroudedStatus, 1, 10_000, 1),
                new(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.OblatioStatus, 1, 10_000, 1),
            ],
            actionOverride: s => s.CanonicalId == ArcaneCircleId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(sacrificiumNoDd, ctx).Outcome);

        // 6. 团本残血单目标非首领小怪（8% HP）：不挂死亡之影，且濒临过期的 WaxingSlice 连击（2000ms）优先于非满层灵魂切割完成 InfernalSlice。
        var dyingRaidAdd = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 0, 0, 0, 0),
            inBossBattle: true,
            isBoss: false,
            isDummy: false,
            targetHp: 8_000,
            targetMaxHp: 100_000,
            actionOverride: s => s.CanonicalId is ArcaneCircleId or EnshroudId or BloodStalkId or TrueNorthId or ArcaneCrestId
                || s.ActionKey.Value == "potion"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s);
        var dyingAddGcd = gcd(dyingRaidAdd, ctx);
        Assert.Equal(ResolverOutcome.Execute, dyingAddGcd.Outcome);
        Assert.NotEqual("shadow-of-death", dyingAddGcd.Intent.ActionKey.Value);
        var dyingAddGluttonyFrame = dyingRaidAdd with
        {
            Statuses = new[] { new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1) }
        };
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(dyingAddGluttonyFrame, ctx).Outcome);

        var expiringWaxing = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(20, 0, 0, 0, 0),
            isBoss: true,
            statuses: [new(Enemy, DeathsDesignStatus, 1, 25_000, 1)],
            actionOverride: s => s.CanonicalId == SoulSliceId
                ? s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 20_000 }
                : s.CanonicalId == GluttonyId
                    ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                    : s) with
        {
            Player = BuildReaperFrame(frozen.ActionCatalog, new ReaperGauge(20, 0, 0, 0, 0)).Player with
            {
                Combo = new ComboSnapshot(WaxingSliceId, 2_000)
            }
        };
        var finishInfernal = gcd(expiringWaxing, ctx);
        Assert.Equal(ResolverOutcome.Execute, finishInfernal.Outcome);
        Assert.Equal("infernal-slice", finishInfernal.Intent.ActionKey.Value);

        // 7. 牵制与神秘纹同时就绪且余量充足（2500ms）：Mitigation 返回 Feint 时置 IsPreparation=true 防止遮蔽神秘纹。
        var mitFrame = BuildReaperFrame(frozen.ActionCatalog, new ReaperGauge(0, 0, 0, 0, 0), isBoss: true) with
        {
            Header = new(5_000, 1, 1),
            ExecutionWindow = BuildReaperFrame(frozen.ActionCatalog, new ReaperGauge(0, 0, 0, 0, 0)).ExecutionWindow with
            {
                GcdRemainingMs = 1_500,
                RemainingWeaveCapacity = 2,
                WeaveLockBudgetMs = 600,
                EstimatedLatencyMs = 50,
                SafetyMarginMs = 50,
            }
        };
        var feintMit = frozen.Mitigation!(mitFrame, ctx, new MitigationRequest(Enemy, 1_000, 7_500));
        Assert.NotNull(feintMit);
        Assert.Equal("feint", feintMit.Value.ActionKey.Value);
        Assert.True(feintMit.Value.IsPreparation);

        // 8. 主动神秘纹（独立于 AutoMitigationEnabled）：全屏 AoE 前自动穿插，受 auto-arcane-crest 开关控制，且无目标停手全屏同样生效。
        var proactiveCrestFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            isBoss: true,
            statuses: [new(Enemy, DeathsDesignStatus, 1, 25_000, 1)],
            actionOverride: s => s.CanonicalId == ArcaneCrestId
                ? s
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }) with
        {
            AutoMitigationEnabled = false,
            WorldHints = new WorldHints { IsAvailable = true, NextRaidwideInMs = 2_500 }
        };
        var proactiveCrest = ogcd(proactiveCrestFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, proactiveCrest.Outcome);
        Assert.Equal("arcane-crest", proactiveCrest.Intent.ActionKey.Value);

        var crestDisabledCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-arcane-crest"] = SettingValue.FromBool(false)
        });
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(proactiveCrestFrame, crestDisabledCtx).Outcome);

        var downtimeCrestFrame = proactiveCrestFrame with
        {
            CurrentTarget = default,
            Entities = proactiveCrestFrame.Entities.ToArray()
                .Select(e => e.ObjectId == Enemy ? e with { IsTargetable = false } : e)
                .ToArray()
        };
        var downtimeCrest = ogcd(downtimeCrestFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, downtimeCrest.Outcome);
        Assert.Equal("arcane-crest", downtimeCrest.Intent.ActionKey.Value);

        // 9. 夜游魂附体期间：不穿插主动神秘纹（避免挤占 1.5s 单插窗）；远距离圈剩余 <= 4.7s 时禁止勾刃锁死末段团契窗。
        var enshroudCrestFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 3, 12_000),
            isBoss: true,
            statuses:
            [
                new(1, EnshroudedStatus, 1, 12_000, 1),
                new(Enemy, DeathsDesignStatus, 1, 25_000, 1),
            ],
            actionOverride: s => s.CanonicalId == ArcaneCrestId
                ? s
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }) with
        {
            AutoMitigationEnabled = false,
            WorldHints = new WorldHints { IsAvailable = true, NextRaidwideInMs = 2_500 }
        };
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(enshroudCrestFrame, ctx).Outcome);

        var enshroudFarExpiring = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 2, 3_500),
            distance: 16f,
            isBoss: true,
            statuses:
            [
                new(1, EnshroudedStatus, 1, 3_500, 1),
                new(Enemy, DeathsDesignStatus, 1, 25_000, 1),
            ]);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(enshroudFarExpiring, ctx).Outcome);
    }

    private static SimulatedCombatWorld World(byte level = 100, int enemies = 1, float distance = 2.5f)
    {
        var pack = JobCatalog.For(JobId.Reaper)!;
        var world = new SimulatedCombatWorld();
        world.DeclareProcSeed(1);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Reaper, Level = 100, Role = JobRole.MeleeDps });
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        var hostiles = Enumerable.Range(0, enemies).Select(index =>
            Hostile(Enemy + (ulong)index, distance, z: index - 1, dummy: index == 0));
        world.SetEntities([Self(), .. hostiles]);
        return world;
    }

    private static ActionAttempt[] Run(
        SimulatedCombatWorld world,
        int durationMs,
        bool aoeEnabled = true) =>
        RunWithFrames(world, durationMs, null, aoeEnabled);

    private static ActionAttempt[] RunWithFrames(
        SimulatedCombatWorld world,
        int durationMs,
        Action<SimulatedCombatWorld, int>? beforeFrame,
        bool aoeEnabled = true) =>
        InRotation(world, (host, combat, loaded) =>
        {
            loaded.Ui.PublishFrame();
            combat.IsAoeEnabled = aoeEnabled;
            combat.IsBurstEnabled = true;
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < durationMs; elapsed += 100)
            {
                world.Advance(100);
                beforeFrame?.Invoke(world, elapsed + 100);
                if (world.Encounter.InCombat == true && world.Encounter.CombatElapsedMs is not null)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts
                .Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted)
                .ToArray();
        });

    private static T InRotation<T>(SimulatedCombatWorld world, Func<MockDalamudHost, ICombatRoutineService, LoadedRotation, T> run)
    {
        var pack = JobCatalog.For(JobId.Reaper)!;
        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
        });
        try
        {
            var manager = App.Resolve<RotationManager>();
            InstallPackageInto(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            App.Resolve<Configuration>().TargetSelector.Enabled = false;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            return run(host, combat, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation));
        }
        finally
        {
            core.Dispose();
        }
    }

    private static CombatFrame BuildCommandFrame(ActionCatalog catalog)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.Reaper, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: Enemy)
        {
            HitboxRadiusYalms = 0.5f
        };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.CurrentTarget = new CurrentTargetSnapshot(Enemy);
        harness.Entities.Clear();
        harness.Entities.Add(Hostile(Enemy, 3f, dummy: true).Snapshot);
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        return captured;
    }

    private static SimEntity Self() =>
        new(new(SimulatedPlayer.Default.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
            null, false, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null), "SimPlayer");

    private static SimEntity Hostile(ulong id, float x, float z = 0f, bool dummy = false) =>
        new(new(id, (uint)id, CombatEntityCategory.Hostile, new Vector3(x, 0, z), 0.5f, 0f,
            null, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: dummy),
            $"Actor {id}");

    [Fact]
    public void HardcastHarpeYieldsToMechanicsAutoApproachWhilePreservingForcedDisengageAndEnhancedHarpe()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        static ActionStateSnapshot DisableUnsetProcs(ActionStateSnapshot state) =>
            state.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId
                ? state with { IsUsable = false }
                : state;

        var baseFrame = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 10f,
            moving: false,
            statuses: [new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: DisableUnsetProcs);

        // 1. 机制避险正在自动步行贴近近战圈（IsMoveToAddOnly + RequiredMoveDistanceYalms > 0.35y）-> 让出静止读条勾刃。
        var autoApproachFrame = baseFrame with
        {
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.IsMoveToAddOnly,
                    RequiredMoveDistanceYalms = 7.0f,
                    RequiredMoveDurationMs = 1_167
                }
            }
        };
        Assert.Equal(ResolverOutcome.NoDecision, gcd(autoApproachFrame, ctx).Outcome);

        // 2. MovementPlan 首段标记 IsAddRangeOnly 贴近移动 -> 同样让出静止读条勾刃。
        var planApproachFrame = baseFrame with
        {
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                MovementPlan = MovementPlanIntent.Create(
                    nextUntargetableInMs: -1,
                    nextUntargetableDurationMs: 0,
                    horizonMs: 15_000,
                    targetabilityFlags: TargetabilityFlags.HasValidTarget,
                    intentFlags: MovementIntentFlags.IsAvailable,
                    segments:
                    [
                        new MovementSegment
                        {
                            StartEarliestMs = 0,
                            DeadlineMs = 1_200,
                            DistanceYalms = 7.0f,
                            MaxSingleStopMs = 15_000,
                            Probability = 1.0f,
                            Flags = MovementSegmentFlags.IsAddRangeOnly
                        }
                    ])
            }
        };
        Assert.Equal(ResolverOutcome.NoDecision, gcd(planApproachFrame, ctx).Outcome);

        // 3. 自动贴近期间持有瞬发强化勾刃（2845）-> 仍允许瞬发，不中断走位。
        var approachWithEnhancedHarpe = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 10f,
            moving: false,
            statuses:
            [
                new StatusSnapshot(1, EnhancedHarpeStatus, 1, 8_000, 1),
                new StatusSnapshot(Enemy, DeathsDesignStatus, 1, 20_000, 1)
            ],
            actionOverride: DisableUnsetProcs) with
        {
            WorldHints = autoApproachFrame.WorldHints
        };
        var enhancedDecision = gcd(approachWithEnhancedHarpe, ctx);
        Assert.Equal(ResolverOutcome.Execute, enhancedDecision.Outcome);
        Assert.Equal("harpe", enhancedDecision.Intent.ActionKey.Value);

        // 4. 真实强制远离（活跃机制期间站在场外安全点，IsMoveToAddOnly=false 且无需走位）-> 保持允许读条勾刃。
        var forcedDisengageFrame = baseFrame with
        {
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    RequiredMoveDistanceYalms = 0f,
                    RequiredMoveDurationMs = 0
                }
            }
        };
        var disengageDecision = gcd(forcedDisengageFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, disengageDecision.Outcome);
        Assert.Equal("harpe", disengageDecision.Intent.ActionKey.Value);

        // 5. Boss 即将停手上天（<= 2s）-> 允许抢拍读条勾刃。
        var imminentDowntimeFrame = autoApproachFrame with
        {
            WorldHints = autoApproachFrame.WorldHints with { NextDowntimeInMs = 1_500 }
        };
        var flushDecision = gcd(imminentDowntimeFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, flushDecision.Outcome);
        Assert.Equal("harpe", flushDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void EnshroudMandatoryWeaveDefersFeintAndBlocksNonLethalArcaneCrestWhileAllowingLethalOverride()
    {
        var frozen = FreezeReaperRotation();
        var ctx = new ResolverContext(1, default);

        CombatFrame BuildEnshroudMitFrame(
            byte lemure,
            byte voidShroud,
            long gcdRemMs = 1_100,
            int remainingWeaves = 1,
            uint playerHp = 100_000,
            StatusSnapshot[]? extraStatuses = null,
            Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
        {
            var statuses = new List<StatusSnapshot>
            {
                new(1, EnshroudedStatus, 1, 20_000, 1),
                new(Enemy, DeathsDesignStatus, 1, 25_000, 1),
            };
            if (extraStatuses is not null)
                statuses.AddRange(extraStatuses);

            var baseFrame = BuildReaperFrame(
                frozen.ActionCatalog,
                new ReaperGauge(0, 0, voidShroud, lemure, 20_000),
                isBoss: true,
                statuses: statuses.ToArray(),
                actionOverride: actionOverride);
            return baseFrame with
            {
                Header = new(5_000, 1, 1),
                Player = baseFrame.Player with { CurrentHp = playerHp, MaxHp = 100_000 },
                ExecutionWindow = baseFrame.ExecutionWindow with
                {
                    GcdDurationMs = 1_500,
                    GcdRemainingMs = gcdRemMs,
                    RemainingWeaveCapacity = remainingWeaves,
                    WeaveLockBudgetMs = 600,
                    EstimatedLatencyMs = 50,
                    SafetyMarginMs = 50,
                }
            };
        }

        // 1. 附体 2 虚空魂（必插夜游魂切割）且余量 2900ms 足以延后 1 GCD：牵制延后且神秘纹不抢槽，返回 null。
        var deferFeintFrame = BuildEnshroudMitFrame(lemure: 1, voidShroud: 2);
        Assert.Null(frozen.Mitigation!(deferFeintFrame, ctx, new MitigationRequest(Enemy, 36448, 7_900)));

        // 2. 附体 2 虚空魂且牵制已覆盖、非致死血量健康：禁止神秘纹抢占单插窗导致漏打夜游魂切割。
        var blockCrestFrame = BuildEnshroudMitFrame(
            lemure: 1,
            voidShroud: 2,
            extraStatuses: [new(Enemy, FeintStatus, 2, 10_000, 1)]);
        Assert.Null(frozen.Mitigation!(blockCrestFrame, ctx, new MitigationRequest(Enemy, 36448, 5_800)));

        // 3. 附体 1 虚空魂（空闲单插窗），但下一发收割后即为 2 虚空魂必插窗：牵制在空闲窗施放且 IsPreparation=false，防止下一发补神秘纹抢槽。
        var freeSlotBeforeMandatory = BuildEnshroudMitFrame(lemure: 2, voidShroud: 1);
        var feintInFreeSlot = frozen.Mitigation!(freeSlotBeforeMandatory, ctx, new MitigationRequest(Enemy, 36448, 7_200));
        Assert.NotNull(feintInFreeSlot);
        Assert.Equal("feint", feintInFreeSlot.Value.ActionKey.Value);
        Assert.False(feintInFreeSlot.Value.IsPreparation);

        // 4. 附体 2 虚空魂但团伤已迫近（余量 1500ms 无法再延后 1 GCD）：仍施放团队牵制，且不置 IsPreparation。
        var urgentFeint = frozen.Mitigation!(deferFeintFrame, ctx, new MitigationRequest(Enemy, 36448, 6_500));
        Assert.NotNull(urgentFeint);
        Assert.Equal("feint", urgentFeint.Value.ActionKey.Value);
        Assert.False(urgentFeint.Value.IsPreparation);

        // 5. 附体 2 虚空魂且预测致死或玩家低血量（<=40%）：允许神秘纹紧急越权自保。
        var lethalReq = new MitigationRequest(Enemy, 36448, 5_900)
        {
            Forecast = new IncomingDamageForecast(120_000, 110_000, 100_000, 3)
        };
        var lethalCrest = frozen.Mitigation!(blockCrestFrame, ctx, lethalReq);
        Assert.NotNull(lethalCrest);
        Assert.Equal("arcane-crest", lethalCrest.Value.ActionKey.Value);

        var criticalHpFrame = BuildEnshroudMitFrame(
            lemure: 1,
            voidShroud: 2,
            playerHp: 35_000,
            extraStatuses: [new(Enemy, FeintStatus, 2, 10_000, 1)]);
        var criticalCrest = frozen.Mitigation!(criticalHpFrame, ctx, new MitigationRequest(Enemy, 36448, 5_900));
        Assert.NotNull(criticalCrest);
        Assert.Equal("arcane-crest", criticalCrest.Value.ActionKey.Value);
    }

    [Fact]
    public void EnshroudLastStackMovingHoldsCommunioWithAmpleTimerAndSalvagesOnlyNearExpiry()
    {
        var frozen = FreezeReaperRotation();
        var lifecycle = new LifecycleContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 连续移动 3s（超过旧 1.6s 阈值），附体剩余 20s 且仅剩 1 层夜游魂：严格等待停步保住团契，禁止打第 5 发收割或勾刃/收获月。
        CombatFrame BuildMovingLastStackFrame(long sampledAtMs, int enshroudRemMs, bool moving) =>
            BuildReaperFrame(
                frozen.ActionCatalog,
                new ReaperGauge(0, 0, 0, 1, enshroudRemMs),
                distance: 2.5f,
                moving: moving,
                isBoss: true,
                statuses:
                [
                    new(1, EnshroudedStatus, 1, enshroudRemMs, 1),
                    new(1, SoulsowStatus, 1, int.MaxValue, 1),
                    new(1, EnhancedHarpeStatus, 1, 10_000, 1),
                    new(Enemy, DeathsDesignStatus, 1, 20_000, 1),
                ]) with
            {
                Header = new(sampledAtMs, 1, 1)
            };

        var moveStart = BuildMovingLastStackFrame(5_000, 23_000, moving: true);
        var moveMid = BuildMovingLastStackFrame(6_500, 21_500, moving: true);
        var moveSustained = BuildMovingLastStackFrame(8_000, 20_000, moving: true);
        frozen.Update?.Invoke(moveStart, lifecycle);
        frozen.Update?.Invoke(moveMid, lifecycle);
        frozen.Update?.Invoke(moveSustained, lifecycle);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(moveSustained, ctx).Outcome);

        // 2. 停步后立即读出团契。
        var stopped = BuildMovingLastStackFrame(8_200, 19_800, moving: false);
        frozen.Update?.Invoke(stopped, lifecycle);
        var communio = gcd(stopped, ctx);
        Assert.Equal(ResolverOutcome.Execute, communio.Outcome);
        Assert.Equal("communio", communio.Intent.ActionKey.Value);

        // 3. 移动中附体仅剩 1.5s（无法站定读完 1.3s 团契）：放行瞬发收割止损。
        var moveExpiring = BuildMovingLastStackFrame(26_500, 1_500, moving: true);
        frozen.Update?.Invoke(moveExpiring, lifecycle);
        var salvage = gcd(moveExpiring, ctx);
        Assert.Equal(ResolverOutcome.Execute, salvage.Outcome);
        Assert.Equal("void-reaping", salvage.Intent.ActionKey.Value);
    }

    [Fact]
    public void ExecutionerAndSoulReaverProtectAgainstOutOfMeleeRangedSkillsUntilUrgentOrExpiring()
    {
        var frozen = FreezeReaperRotation();
        var lifecycle = new LifecycleContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 处刑人（20s 充裕）短暂脱离近战（10y），同时持有收获月、临期强化勾刃、大丰收与非临期完人：全部拦截返回 NoDecision，禁止打断处刑人。
        var execOutOfMelee = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 10f,
            moving: false,
            isBoss: true,
            statuses:
            [
                new(1, ExecutionerStatus, 1, 20_000, 2),
                new(1, SoulsowStatus, 1, int.MaxValue, 1),
                new(1, EnhancedHarpeStatus, 1, 2_000, 1),
                new(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.ImmortalSacrificeStatus, 1, 25_000, 8),
                new(1, PerfectioParataStatus, 1, 20_000, 1),
                new(Enemy, DeathsDesignStatus, 1, 20_000, 1),
            ]);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(execOutOfMelee, ctx).Outcome);

        // 2. 妖异之镰（20s 充裕）脱离 8y 扇形持续 2s，同样禁止用收获月/勾刃/大丰收/完人打断妖异之镰。
        var reaverOutStart = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 10f,
            moving: false,
            isBoss: true,
            statuses:
            [
                new(1, SoulReaverStatus, 1, 20_000, 1),
                new(1, SoulsowStatus, 1, int.MaxValue, 1),
                new(1, EnhancedHarpeStatus, 1, 2_000, 1),
                new(1, AEAssist4.Jobs.Reaper.ReaperJobFacts.ImmortalSacrificeStatus, 1, 25_000, 8),
                new(1, PerfectioParataStatus, 1, 20_000, 1),
                new(Enemy, DeathsDesignStatus, 1, 20_000, 1),
            ]) with { Header = new(5_000, 1, 1) };
        var reaverOutSustained = reaverOutStart with { Header = new(7_500, 1, 1) };
        frozen.Update?.Invoke(reaverOutStart, lifecycle);
        frozen.Update?.Invoke(reaverOutSustained, lifecycle);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(reaverOutSustained, ctx).Outcome);

        // 3. 完人自身即将过期（3s <= 4.5s 且短于处刑人剩余 20s）：允许抢先打出 1300 威力完人。
        var urgentPerfectio = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 10f,
            isBoss: true,
            statuses:
            [
                new(1, ExecutionerStatus, 1, 20_000, 1),
                new(1, PerfectioParataStatus, 1, 3_000, 1),
                new(Enemy, DeathsDesignStatus, 1, 20_000, 1),
            ],
            actionOverride: s => s.CanonicalId is PlentifulHarvestId or HarvestMoonId
                ? s with { IsUsable = false }
                : s);
        var perfectioResult = gcd(urgentPerfectio, ctx);
        Assert.Equal(ResolverOutcome.Execute, perfectioResult.Outcome);
        Assert.Equal("perfectio", perfectioResult.Intent.ActionKey.Value);

        // 4. 处刑人自身临期（3s <= GcdMs + 1500）且远离 12y：放行收获月远程止损。
        var expiringExec = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            distance: 12f,
            isBoss: true,
            statuses:
            [
                new(1, ExecutionerStatus, 1, 3_000, 1),
                new(1, SoulsowStatus, 1, int.MaxValue, 1),
                new(Enemy, DeathsDesignStatus, 1, 20_000, 1),
            ],
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId
                ? s with { IsUsable = false }
                : s);
        var harvestSalvage = gcd(expiringExec, ctx);
        Assert.Equal(ResolverOutcome.Execute, harvestSalvage.Outcome);
        Assert.Equal("harvest-moon", harvestSalvage.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonUntimedLowHpBossHoldsBurstWhileDisabledToggleAndNonDungeonBossRelease()
    {
        var frozen = FreezeReaperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:reaper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:reaper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 4 人本无时间轴 Boss 仅剩 2% HP 且开启留爆发：跳过神秘环、夜游魂衣、暴食与死亡烙印刷新。
        var dyingBossOgcd = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 50, 0, 0, 0),
            isDungeon: true,
            inBossBattle: true,
            isBoss: true,
            targetHp: 2_000,
            targetMaxHp: 100_000,
            statuses: [new(Enemy, DeathsDesignStatus, 1, 20_000, 1)],
            actionOverride: s => s.CanonicalId is BloodStalkId or UnveiledGibbetId or UnveiledGallowsId or GrimSwatheId
                ? s with { IsUsable = false }
                : s);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(dyingBossOgcd, ctx).Outcome);

        var dyingBossGcd = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 0, 0, 0, 0),
            isDungeon: true,
            inBossBattle: true,
            isBoss: true,
            targetHp: 2_000,
            targetMaxHp: 100_000,
            actionOverride: s => s.CanonicalId is PerfectioId or PlentifulHarvestId or HarvestMoonId or SoulSliceId or SoulScytheId
                ? s with { IsUsable = false }
                : s);
        var dyingGcdResult = gcd(dyingBossGcd, ctx);
        Assert.Equal(ResolverOutcome.Execute, dyingGcdResult.Outcome);
        Assert.Equal("slice", dyingGcdResult.Intent.ActionKey.Value);

        // 2. 关闭 4 人本留爆发开关：2% HP Boss 正常释放神秘环与夜游魂衣。
        var toggleDisabled = dyingBossOgcd with { DungeonSaveBurstDisabled = true };
        var releasedAc = ogcd(toggleDisabled, ctx);
        Assert.Equal(ResolverOutcome.Execute, releasedAc.Outcome);
        Assert.Equal("arcane-circle", releasedAc.Intent.ActionKey.Value);

        var toggleDisabledEnshroud = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(0, 50, 0, 0, 0),
            isDungeon: true,
            inBossBattle: true,
            isBoss: true,
            targetHp: 2_000,
            targetMaxHp: 100_000,
            statuses:
            [
                new(1, ArcaneCircleStatus, 1, 15_000, 1),
                new(Enemy, DeathsDesignStatus, 1, 20_000, 1),
            ],
            actionOverride: s => s.CanonicalId == ArcaneCircleId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 90_000 }
                : s) with { DungeonSaveBurstDisabled = true };
        var releasedEnshroud = ogcd(toggleDisabledEnshroud, ctx);
        Assert.Equal(ResolverOutcome.Execute, releasedEnshroud.Outcome);
        Assert.Equal("enshroud", releasedEnshroud.Intent.ActionKey.Value);

        // 3. 非 4 人本（高难/团本）Boss 仅剩 2% HP：不误停爆发，正常释放神秘环。
        var raidBossLowHp = BuildReaperFrame(
            frozen.ActionCatalog,
            new ReaperGauge(50, 50, 0, 0, 0),
            isDungeon: false,
            inBossBattle: true,
            isBoss: true,
            targetHp: 2_000,
            targetMaxHp: 100_000,
            statuses: [new(Enemy, DeathsDesignStatus, 1, 20_000, 1)]);
        var raidAc = ogcd(raidBossLowHp, ctx);
        Assert.Equal(ResolverOutcome.Execute, raidAc.Outcome);
        Assert.Equal("arcane-circle", raidAc.Intent.ActionKey.Value);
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
}
