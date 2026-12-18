using System.Runtime.InteropServices;
using System.Runtime.Loader;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// Phase 3 Batch 2（VPR / RPR / SAM / RDM / SMN）架构与注册契约回归测试：
/// 验证五职业值类型微前瞻快照严格满足 &lt;= 64 B、Route B 调参反射元数据可解析，
/// 以及 Route A 三职业通用残差规则特征表与源码生成器对接正确。
/// </summary>
public sealed class Batch2OptimizationRegressionTests
{
    [Theory]
    [InlineData("vpr", "AEAssist.ACR.ViperAI.ViperMiniState")]
    [InlineData("rpr", "AEAssist.ACR.ReaperAI.ReaperMiniState")]
    [InlineData("sam", "AEAssist.ACR.SamuraiAI.SamuraiMiniState")]
    [InlineData("rdm", "AEAssist.ACR.RedMageAI.RedMageMiniState")]
    [InlineData("smn", "AEAssist.ACR.SummonerAI.SummonerMiniState")]
    public void MiniStateStructs_RemainCompactValueTypesWithin64Bytes(string jobKey, string fullTypeName)
    {
        var desc = AcrOptimizationRegistry.ResolveDescriptor(jobKey);
        var asm = AcrOptimizationRegistry.TryLoadJobPackageAssembly(explicitAcrDir: null, desc);
        Assert.NotNull(asm);
        try
        {
            var miniType = asm!.GetType(fullTypeName, throwOnError: true)!;
            Assert.True(miniType.IsValueType, $"{fullTypeName} must be a value type.");
            var size = Marshal.SizeOf(miniType);
            Assert.InRange(size, 1, 64);
        }
        finally
        {
            if (asm is not null)
                AssemblyLoadContext.GetLoadContext(asm)?.Unload();
        }
    }

    [Fact]
    public void RedMageAndSummoner_ExposeRouteBTuningMetadataMatchingRegistry()
    {
        var rdmDesc = AcrOptimizationRegistry.ResolveDescriptor("rdm");
        var rdmAsm = AcrOptimizationRegistry.TryLoadJobPackageAssembly(explicitAcrDir: null, rdmDesc);
        Assert.NotNull(rdmAsm);
        try
        {
            Assert.True(AcrOptimizationRegistry.TryReadTuningMetadata(rdmAsm, rdmDesc, out var names, out var defaults));
            Assert.Equal(16, names.Length);
            Assert.Equal(names.Length, defaults.Length);
            Assert.Equal("UrgentProcMs", names[5]);
            Assert.Equal("MoveInstantMode", names[15]);
        }
        finally
        {
            if (rdmAsm is not null)
                AssemblyLoadContext.GetLoadContext(rdmAsm)?.Unload();
        }

        var smnDesc = AcrOptimizationRegistry.ResolveDescriptor("smn");
        var smnAsm = AcrOptimizationRegistry.TryLoadJobPackageAssembly(explicitAcrDir: null, smnDesc);
        Assert.NotNull(smnAsm);
        try
        {
            Assert.True(AcrOptimizationRegistry.TryReadTuningMetadata(smnAsm, smnDesc, out var names, out var defaults));
            Assert.Equal(14, names.Length);
            Assert.Equal(names.Length, defaults.Length);
            Assert.Equal("Ruin4InBuffPriorityMode", names[11]);
            Assert.Equal("EndgameSearchMaxGcds", names[13]);
        }
        finally
        {
            if (smnAsm is not null)
                AssemblyLoadContext.GetLoadContext(smnAsm)?.Unload();
        }
    }

    [Theory]
    [InlineData("vpr", 30, 24, "reawaken", "serpents-ire", "AEAssist.ACR.ViperAI", "ViperResidualRules", "ViperResidualOverride.EvaluateGcdFeature(in ctx, 25) <= 6f")]
    [InlineData("rpr", 34, 34, "communio", "arcane-circle", "AEAssist.ACR.ReaperAI", "ReaperResidualRules", "ReaperResidualOverride.EvaluateGcdFeature(in ctx, 30) <= 6f")]
    [InlineData("sam", 34, 35, "higanbana", "ikishoten", "AEAssist.ACR.SamuraiAI", "SamuraiResidualRules", "SamuraiResidualOverride.EvaluateGcdFeature(in ctx, 26) <= 6f")]
    public void RouteAJobs_ExposeResidualMetadataAndEmitValidCode(
        string jobKey,
        int expectedGcdFeatures,
        int expectedOgcdFeatures,
        string sampleGcdKey,
        string sampleOgcdKey,
        string expectedNamespace,
        string expectedClassName,
        string expectedPredicateCall)
    {
        var desc = AcrOptimizationRegistry.ResolveDescriptor(jobKey);
        var asm = AcrOptimizationRegistry.TryLoadJobPackageAssembly(explicitAcrDir: null, desc);
        Assert.NotNull(asm);
        try
        {
            var (gcdFeatures, ogcdFeatures, resolveCode) = AcrOptimizationRegistry.ResolveResidualMetadata(asm, desc);
            Assert.Equal(expectedGcdFeatures, gcdFeatures.Length);
            Assert.Equal(expectedOgcdFeatures, ogcdFeatures.Length);
            Assert.True(resolveCode("gcd", sampleGcdKey) > 0);
            Assert.True(resolveCode("ogcd", sampleOgcdKey) >= 100);
            Assert.True(resolveCode("suppress-ogcd", sampleOgcdKey) < 0);
        }
        finally
        {
            if (asm is not null)
                AssemblyLoadContext.GetLoadContext(asm)?.Unload();
        }

        var emitted = OptimizeAcrCommand.EmitResidualCs(
            jobKey,
            explicitAcrDir: null,
            [
                new ResidualRuleCandidate(
                    $"{jobKey}.test.gcd.{sampleGcdKey}",
                    "gcd",
                    sampleGcdKey,
                    [new ResidualPredicateSpec(-1, "fight_rem_gcds", "<=", 6f)]),
            ]);
        Assert.Contains($"namespace {expectedNamespace};", emitted);
        Assert.Contains($"internal static class {expectedClassName}", emitted);
        Assert.Contains(expectedPredicateCall, emitted);
    }
}
