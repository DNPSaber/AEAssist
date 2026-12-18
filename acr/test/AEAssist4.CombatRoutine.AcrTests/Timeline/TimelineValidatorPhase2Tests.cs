using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>
/// Phase 2 工具链回归测试：覆盖跨职业优化注册表 <see cref="AcrOptimizationRegistry"/>、
/// 高难压力靶子 <see cref="AcrStressFixtures"/> 与 RDM/SMN 预言机非退化求解。
/// </summary>
public sealed class TimelineValidatorPhase2Tests
{
    [Fact]
    public void OptimizationRegistry_CoversAll23JobsAndSupportsArbitraryLengthTuningJson()
    {
        Assert.Equal(23, AcrOptimizationRegistry.Descriptors.Length);
        foreach (var job in new[]
        {
            "mnk", "blm", "pct", "nin", "vpr", "sam", "rpr", "rdm", "smn",
            "dnc", "mch", "bard", "drg", "war", "pld", "drk", "gnb",
            "whm", "sch", "ast", "sge", "blu", "bst",
        })
        {
            Assert.NotNull(AcrOptimizationRegistry.TryResolveDescriptor(job));
        }

        var tempFile = Path.Combine(Path.GetTempPath(), $"ae-opt-reg-{Guid.NewGuid():N}.json");
        try
        {
            // 任意维度数组不按 BLM 18 维截断。
            File.WriteAllText(tempFile, "[100.5, 2.5, 3.0, 4.0, 5.0, 6.0, 7.0, 8.0, 9.0, 10.0, 11.0, 12.0, 13.0, 14.0, 15.0, 16.0, 17.0, 18.0, 19.25, 20.75]");
            var loaded = AcrOptimizationRegistry.LoadTuningValues(tempFile, "pct");
            Assert.Equal(20, loaded.Length);
            Assert.Equal(19.25, loaded[18], 3);
            Assert.Equal(20.75, loaded[19], 3);
        }
        finally
        {
            if (File.Exists(tempFile))
                File.Delete(tempFile);
        }
    }

    [Fact]
    public void OptimizeAcr_EmitsValidResidualRulesForMonkAndNonMonkJobs()
    {
        var sampleRule = new ResidualRuleCandidate(
            RuleId: "r1.gcd.sample",
            Lane: "gcd",
            ActionKey: "bootshine",
            Predicates: [new ResidualPredicateSpec(0, "level", ">", 90f)]);

        var mnkCode = OptimizeAcrCommand.EmitResidualCs("mnk", explicitAcrDir: null, [sampleRule]);
        Assert.Contains("namespace AEAssist.ACR.MonkAI;", mnkCode);
        Assert.Contains("internal static class MonkResidualRules", mnkCode);
        Assert.Contains("in MonkGcdContext ctx", mnkCode);
        Assert.Contains("MonkResidualOverride.EvaluateGcdFeature(in ctx, 0)", mnkCode);

        var ninDesc = AcrOptimizationRegistry.ResolveDescriptor("nin");
        var ninRule = new ResidualRuleCandidate(
            RuleId: "nin.r1.gcd.sample",
            Lane: "gcd",
            ActionKey: "spinning-edge",
            Predicates: [new ResidualPredicateSpec(-1, "level", ">", 90f)]);
        var ninCode = OptimizeAcrCommand.EmitResidualCsWithMetadata(
            ninDesc,
            ["level"],
            ["level"],
            static (_, _) => 1,
            [ninRule]);
        Assert.Contains("namespace AEAssist.ACR.NinjaAI;", ninCode);
        Assert.Contains("internal static class NinjaResidualRules", ninCode);
        Assert.Contains("in NinjaGcdContext ctx", ninCode);
        Assert.Contains("NinjaResidualOverride.EvaluateGcdFeature(in ctx, 0)", ninCode);
    }

    [Fact]
    public void StressFixtures_DriveMovementBuffDriftAddExecuteAndDisengage()
    {
        Assert.True(AcrStressFixtures.IsLongMoveWindow(25_000));
        Assert.False(AcrStressFixtures.IsLongMoveWindow(50_000));
        Assert.Equal(15.0f, AcrStressFixtures.DesiredHitboxDistance(150_000));
        Assert.Equal(2.5f, AcrStressFixtures.DesiredHitboxDistance(50_000));

        var buffSpec = AcrStressFixtures.CreatePartySpec(StressProfileKind.BuffDrift);
        Assert.NotNull(buffSpec.SupportWindows);
        Assert.Equal(4, buffSpec.SupportWindows!.Count);
        Assert.Null(AcrStressFixtures.CreatePartySpec(StressProfileKind.None).SupportWindows);

        var world = new SimulatedCombatWorld();
        var player = SimulatedPlayer.Default with { Job = JobId.BlackMage, Level = 100, Role = JobRole.MagicDps };
        world.SetPlayer(player);
        world.DeclareParty(buffSpec);
        PartyMemberSnapshot[] party =
        [
            new(1, 1UL, JobId.BlackMage, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.MagicDps },
            new(2, 1002UL, JobId.Dancer, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        ];
        world.SetParty(party);
        world.SetEntities(
        [
            new SimEntity(
                new EntitySnapshot(
                    1UL, 0u, CombatEntityCategory.PartyMember, Vector3.Zero, 0.5f, 0f,
                    false, false, null, null, true, false, false, false,
                    100_000, 100_000, 10_000, 10_000, null)
                {
                    Role = JobRole.MagicDps,
                    IsPlayerCharacter = true,
                },
                "SimPlayer"),
            new SimEntity(
                new EntitySnapshot(
                    1002UL, 0u, CombatEntityCategory.PartyMember, new Vector3(0f, 0f, 1f), 0.5f, 0f,
                    null, null, null, null, true, false, false, true,
                    100_000, 100_000, 10_000, 10_000, null)
                {
                    Role = JobRole.RangedDps,
                    IsPlayerCharacter = true,
                },
                "Party2"),
        ]);

        var driver = AcrStressFixtures.CreateDriver(StressProfileKind.AddExecute)!;
        driver.ApplySetup(world);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        world.Advance(40_000);
        driver.BeforeTick(world);

        Assert.True(world.TryGetEntity(AcrStressFixtures.AddObjectId, out var activeAdd));
        Assert.True(activeAdd.Snapshot.IsTargetable);
        Assert.False(activeAdd.Snapshot.IsDead);
        Assert.NotNull(activeAdd.Snapshot.CurrentHp);
        Assert.InRange(activeAdd.Snapshot.CurrentHp!.Value, 100_000u, 300_000u);

        // 选中 Add 后进入 Add 死亡窗外，驱动器应自动兜底把玩家当前目标切回 Boss。
        world.SetCurrentTarget(AcrStressFixtures.AddObjectId);
        world.Advance(20_000);
        driver.BeforeTick(world);

        Assert.True(world.TryGetEntity(AcrStressFixtures.AddObjectId, out var deadAdd));
        Assert.False(deadAdd.Snapshot.IsTargetable);
        Assert.True(deadAdd.Snapshot.IsDead);
        Assert.Equal(AcrStressFixtures.BossObjectId, world.CurrentTargetObjectId);
    }

    [Fact]
    [Trait("suite", "slow")]
    public void OracleSolver_MapsSummonerUpgradedIdsAndSolvesNonDegenerateRdmSmn()
    {
        var smnMap = AcrOracleSolver.BuildActionKeyMap(JobId.Summoner);
        Assert.Equal("ruin-iii", smnMap[3579u]);
        Assert.Equal("necrotize", smnMap[36990u]);

        FightSchedules.LoadDirectory(RepositoryRoots.HostSchedulesDirectory);
        var freeSchedule = FightSchedules.Resolve("free");

        var rdmOracle = AcrOracleSolver.Solve(new OracleWorldConfig(
            JobId: JobId.RedMage,
            Role: JobRole.MagicDps,
            Level: 100,
            Schedule: freeSchedule,
            TargetCount: 1,
            PotionEnabled: true,
            ProcSeed: 1,
            HorizonMs: 30_000,
            BeamWidth: 24));
        Assert.True(rdmOracle.Rpps > 400.0, $"Expected RDM 30s oracle rPPS > 400, got {rdmOracle.Rpps}.");

        var smnOracle = AcrOracleSolver.Solve(new OracleWorldConfig(
            JobId: JobId.Summoner,
            Role: JobRole.MagicDps,
            Level: 100,
            Schedule: freeSchedule,
            TargetCount: 1,
            PotionEnabled: true,
            ProcSeed: 1,
            HorizonMs: 30_000,
            BeamWidth: 24));
        Assert.True(smnOracle.Rpps > 380.0, $"Expected SMN 30s oracle rPPS > 380, got {smnOracle.Rpps}.");
        Assert.DoesNotContain(smnOracle.Steps, static s => s.ActionKey.StartsWith("id:", StringComparison.Ordinal));
    }
}
