using System.Runtime.InteropServices;
using System.Runtime.Loader;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// Phase 4（DNC / MCH / WAR / DRK）架构与注册契约回归测试：
/// 验证四职业值类型微前瞻快照严格满足 &lt;= 64 B、Route B 调参反射元数据可解析，
/// 以及 Route A 两坦克通用残差规则特征表与源码生成器对接正确。
/// </summary>
public sealed class Phase4OptimizationRegressionTests
{
    [Theory]
    [InlineData("dnc", "AEAssist.ACR.DancerAI.DancerMiniState")]
    [InlineData("mch", "AEAssist.ACR.MachinistAI.MachinistMiniState")]
    [InlineData("war", "AEAssist.ACR.WarriorAI.WarriorMiniState")]
    [InlineData("drk", "AEAssist.ACR.DarkKnightAI.DarkKnightMiniState")]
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
    public void DancerAndMachinist_ExposeRouteBTuningMetadataMatchingRegistry()
    {
        var dncDesc = AcrOptimizationRegistry.ResolveDescriptor("dnc");
        var dncAsm = AcrOptimizationRegistry.TryLoadJobPackageAssembly(explicitAcrDir: null, dncDesc);
        Assert.NotNull(dncAsm);
        try
        {
            Assert.True(AcrOptimizationRegistry.TryReadTuningMetadata(dncAsm, dncDesc, out var names, out var defaults));
            Assert.Equal(16, names.Length);
            Assert.Equal(names.Length, defaults.Length);
            Assert.Equal("StandardHoldBeforeTechBufferMs", names[2]);
            Assert.Equal("PreTechEspritHoldMs", names[15]);
        }
        finally
        {
            if (dncAsm is not null)
                AssemblyLoadContext.GetLoadContext(dncAsm)?.Unload();
        }

        var mchDesc = AcrOptimizationRegistry.ResolveDescriptor("mch");
        var mchAsm = AcrOptimizationRegistry.TryLoadJobPackageAssembly(explicitAcrDir: null, mchDesc);
        Assert.NotNull(mchAsm);
        try
        {
            Assert.True(AcrOptimizationRegistry.TryReadTuningMetadata(mchAsm, mchDesc, out var names, out var defaults));
            Assert.Equal(16, names.Length);
            Assert.Equal(names.Length, defaults.Length);
            Assert.Equal("TwoTargetChargeShotPoolWindowMs", names[4]);
            Assert.Equal("ReassembleSupportDeferMs", names[15]);
        }
        finally
        {
            if (mchAsm is not null)
                AssemblyLoadContext.GetLoadContext(mchAsm)?.Unload();
        }
    }

    [Theory]
    [InlineData("war", 34, 34, "primal-rend", "primal-wrath", "AEAssist.ACR.WarriorAI", "WarriorResidualRules", "WarriorResidualOverride.EvaluateGcdFeature(in ctx, 30) <= 6f")]
    [InlineData("drk", 30, 35, "bloodspiller", "living-shadow", "AEAssist.ACR.DarkKnightAI", "DarkKnightResidualRules", "DarkKnightResidualOverride.EvaluateGcdFeature(in ctx, 23) <= 6f")]
    public void RouteATanks_ExposeResidualMetadataAndEmitValidCode(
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
