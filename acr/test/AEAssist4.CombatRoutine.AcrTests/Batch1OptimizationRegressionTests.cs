using System.Runtime.InteropServices;
using System.Runtime.Loader;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// Phase 3 Batch 1（PCT / NIN / MNK / BLM）架构与注册契约回归测试：
/// 验证四职业值类型微前瞻快照严格满足 &lt;= 64 B、Route A/B 反射发现接缝可由工具链直接解析，
/// 以及通用残差规则源码生成器与真实 NinjaAI / BlackMageAI / PictomancerAI 包零硬编码对接。
/// </summary>
public sealed class Batch1OptimizationRegressionTests
{
    [Theory]
    [InlineData("pct", "AEAssist.ACR.PictomancerAI.PictomancerMiniState")]
    [InlineData("nin", "AEAssist.ACR.NinjaAI.NinjaMiniState")]
    [InlineData("mnk", "AEAssist.ACR.MonkAI.MonkMiniState")]
    [InlineData("blm", "AEAssist.ACR.BlackMageAI.BlackMageMiniState")]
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
    public void PictomancerAndBlackMage_ExposeRouteBTuningMetadataMatchingRegistry()
    {
        var pctDesc = AcrOptimizationRegistry.ResolveDescriptor("pct");
        var pctAsm = AcrOptimizationRegistry.TryLoadJobPackageAssembly(explicitAcrDir: null, pctDesc);
        Assert.NotNull(pctAsm);
        try
        {
            Assert.True(AcrOptimizationRegistry.TryReadTuningMetadata(pctAsm, pctDesc, out var names, out var defaults));
            Assert.Equal(22, names.Length);
            Assert.Equal(names.Length, defaults.Length);
            Assert.Contains("CreatureCapGuardMs", string.Join(',', names), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (pctAsm is not null)
                AssemblyLoadContext.GetLoadContext(pctAsm)?.Unload();
        }

        var blmDesc = AcrOptimizationRegistry.ResolveDescriptor("blm");
        var blmAsm = AcrOptimizationRegistry.TryLoadJobPackageAssembly(explicitAcrDir: null, blmDesc);
        Assert.NotNull(blmAsm);
        try
        {
            Assert.True(AcrOptimizationRegistry.TryReadTuningMetadata(blmAsm, blmDesc, out var names, out var defaults));
            Assert.Equal(28, names.Length);
            Assert.Equal(names.Length, defaults.Length);
            Assert.Equal("EndgameSearchMaxGcds", names[18]);
            Assert.Equal("NonStandardTransposeMinGainPotency", names[19]);
            Assert.Equal("ShortFireBurstAlignmentSlackGcds", names[20]);
        }
        finally
        {
            if (blmAsm is not null)
                AssemblyLoadContext.GetLoadContext(blmAsm)?.Unload();
        }
    }

    [Fact]
    public void NinjaAI_ExposesRouteAResidualMetadataAndEmitsValidCode()
    {
        var ninDesc = AcrOptimizationRegistry.ResolveDescriptor("nin");
        var ninAsm = AcrOptimizationRegistry.TryLoadJobPackageAssembly(explicitAcrDir: null, ninDesc);
        Assert.NotNull(ninAsm);
        try
        {
            var (gcdFeatures, ogcdFeatures, resolveCode) = AcrOptimizationRegistry.ResolveResidualMetadata(ninAsm, ninDesc);
            Assert.Equal(33, gcdFeatures.Length);
            Assert.Equal(40, ogcdFeatures.Length);
            Assert.True(resolveCode("gcd", "raiton") > 0);
            Assert.True(resolveCode("ogcd", "potion") >= 100);
            Assert.True(resolveCode("suppress-ogcd", "mug") < 0);
        }
        finally
        {
            if (ninAsm is not null)
                AssemblyLoadContext.GetLoadContext(ninAsm)?.Unload();
        }

        var emitted = OptimizeAcrCommand.EmitResidualCs(
            "nin",
            explicitAcrDir: null,
            [
                new ResidualRuleCandidate(
                    "nin.test.gcd.raiton",
                    "gcd",
                    "raiton",
                    [new ResidualPredicateSpec(-1, "distance_yalms", ">", 5f)]),
            ]);
        Assert.Contains("namespace AEAssist.ACR.NinjaAI;", emitted);
        Assert.Contains("internal static class NinjaResidualRules", emitted);
        Assert.Contains("NinjaResidualOverride.EvaluateGcdFeature(in ctx, 28) > 5f", emitted);
    }
}
