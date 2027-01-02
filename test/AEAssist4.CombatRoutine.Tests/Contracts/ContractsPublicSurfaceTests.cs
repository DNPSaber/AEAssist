using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B04 公开表面快照验收：
/// 1) 旧 v2（B01 冻结 DLL）公开表面是当前表面的子集（仅允许版本常量值变化）；
/// 2) 当前公开表面与基线逐行一致（删除/改签名/新增表面都必须显式更新基线）；
/// 3) 旧公开接口不得新增需要作者实现的抽象成员（只允许带默认实现的加法成员）。
/// </summary>
public sealed class ContractsPublicSurfaceTests
{
    private const string OldContractsResource = "AEAssist4.CombatRoutine.Tests.Assets.legacy-contracts-v2.AEAssist4.CombatRoutine.Contracts.dll";
    private const string OldSurfaceResource = "AEAssist4.CombatRoutine.Tests.Assets.contracts-surface.LegacyContractsV2Surface.txt";
    private const string CurrentSurfaceResource = "AEAssist4.CombatRoutine.Tests.Assets.contracts-surface.CurrentContractsSurface.txt";
    private const string RegenerateCommand = "powershell -NoProfile -ExecutionPolicy Bypass -File test/AEAssist4.CombatRoutine.Tests/Assets/contracts-surface/generate-surface.ps1 -AssemblyPath Output/Release/AEAssist4/AEAssist4.CombatRoutine.Contracts.dll -OutputPath test/AEAssist4.CombatRoutine.Tests/Assets/contracts-surface/CurrentContractsSurface.txt";

    private static readonly HashSet<string> AuthorizedBreakingRemovals = new(StringComparer.Ordinal)
    {
        "property|AEAssist4.CombatRoutine.Contracts.ActionIntent|public bool AllowIdleOgcd { get; init; }",
        "property|AEAssist4.CombatRoutine.Contracts.CasterMoveCommitment|public int Reserved { get; init; }",
    };

    [Fact]
    public void CurrentPublicSurfaceMatchesBaselineLineByLine()
    {
        var expected = ContractsPublicSurface.ReadBaseline(ReadText(CurrentSurfaceResource));
        var actual = ContractsPublicSurface.Format(typeof(IRoutinePackage).Assembly);

        var missing = expected.Except(actual, StringComparer.Ordinal).ToArray();
        var added = actual.Except(expected, StringComparer.Ordinal).ToArray();
        if (missing.Length > 0 || added.Length > 0)
        {
            var detail = string.Join(Environment.NewLine, new[]
            {
                $"Contracts 公开表面与基线不一致：基线有而当前没有 {missing.Length} 行（删除/改签名），当前有而基线没有 {added.Length} 行（新增/改动）。",
                "若为预期内的加法演化或允许的版本常量变化，请审阅 diff 后显式刷新基线：",
                RegenerateCommand,
                "── 基线有、当前缺失/变更 ──",
                string.Join(Environment.NewLine, missing.Take(40)),
                "── 基线没有、当前新增/变更 ──",
                string.Join(Environment.NewLine, added.Take(40)),
            });
            Assert.Fail(detail);
        }

        Assert.NotEmpty(expected);
        Assert.True(expected.Length > 4000, $"表面基线行数异常（{expected.Length}），可能格式化器或嵌入资源损坏。");
    }

    [Fact]
    public void RecordGeneratedMembersAreIncludedInPublicSurface()
    {
        var surface = ContractsPublicSurface.Format(typeof(IRoutinePackage).Assembly);

        // 位置 record 的 Deconstruct、数组/结构相等与 <Clone>$；sealed record 的 private PrintMembers。
        Assert.Contains(surface, line => line.StartsWith("method|AEAssist4.CombatRoutine.Contracts.RotationInfo|public void Deconstruct(", StringComparison.Ordinal));
        Assert.Contains(surface, line => line.StartsWith("method|AEAssist4.CombatRoutine.Contracts.RotationInfo|public bool Equals(AEAssist4.CombatRoutine.Contracts.RotationInfo other)", StringComparison.Ordinal));
        Assert.Contains(surface, line => line.StartsWith("method|AEAssist4.CombatRoutine.Contracts.RotationInfo|public static bool op_Equality(", StringComparison.Ordinal));
        Assert.Contains(surface, line => line.StartsWith("method|AEAssist4.CombatRoutine.Contracts.RotationInfo|public AEAssist4.CombatRoutine.Contracts.RotationInfo <Clone>$()", StringComparison.Ordinal));
        Assert.Contains(surface, line => line.StartsWith("method|AEAssist4.CombatRoutine.Contracts.RotationInfo|private bool PrintMembers(System.Text.StringBuilder builder)", StringComparison.Ordinal));
        Assert.Contains(surface, line => line.StartsWith("method|AEAssist4.CombatRoutine.Contracts.WorldHints|public bool Equals(AEAssist4.CombatRoutine.Contracts.WorldHints other)", StringComparison.Ordinal));
        Assert.Contains(surface, line => line.StartsWith("method|AEAssist4.CombatRoutine.Contracts.WorldHints|private bool PrintMembers(System.Text.StringBuilder builder)", StringComparison.Ordinal));
        Assert.Contains(surface, line => line.StartsWith("method|AEAssist4.CombatRoutine.Contracts.CombatFrame|public void Deconstruct(", StringComparison.Ordinal));
        Assert.True(surface.Count(line => line.Contains("|private bool PrintMembers(System.Text.StringBuilder builder)", StringComparison.Ordinal)) >= 20,
            "record 生成的 PrintMembers 行数少于预期，表面格式化器可能漏收 private 合成成员。");
    }

    [Fact]
    public void OldV2PublicSurfaceIsSubsetOfCurrentSurface()
    {
        // 嵌入的旧 v2 DLL 必须就是 B01 冻结快照（来源/哈希见 Assets/legacy-contracts-v2/README.md）。
        Assert.Equal("10b9f66b6aae231fe547c9e3f018d0bea0225bcda70251c17c8c00ae4ca7b341", Sha256Hex(ReadBytes(OldContractsResource)));
        var oldSurface = ExtractOldV2Surface(out var weakAssembly);
        var recordedOld = ContractsPublicSurface.ReadBaseline(ReadText(OldSurfaceResource));

        // 基线必须确实来自嵌入的旧 v2 DLL（不是手工维护或当前程序集的产物）。
        Assert.Equal(recordedOld, oldSurface);

        var current = ContractsPublicSurface.Format(typeof(IRoutinePackage).Assembly);
        var oldSurfaceSet = new HashSet<string>(oldSurface, StringComparer.Ordinal);
        foreach (var removal in AuthorizedBreakingRemovals)
            Assert.Contains(removal, oldSurfaceSet);

        var missing = ContractsPublicSurface.FindMissing(oldSurface, current)
            .Where(line => !AuthorizedBreakingRemovals.Contains(line))
            .ToArray();
        Assert.True(missing.Length == 0,
            "旧 v2 公开面在旧表面中出现、但当前 Contracts 中缺失或改了签名（仅允许版本常量值变化）："
            + Environment.NewLine + string.Join(Environment.NewLine, missing.Take(60)));

        CollectUntilUnloaded(weakAssembly);
        Assert.False(weakAssembly.IsAlive, "旧 v2 Contracts DLL 的提取 ALC 未被 GC 回收");
    }

    [Fact]
    public void OnlyAllowedVersionConstantValueChangesBetweenOldV2AndCurrentSurface()
    {
        var oldSurface = ExtractOldV2Surface(out var weakAssembly);
        var current = ContractsPublicSurface.Format(typeof(IRoutinePackage).Assembly);

        // 直接引用当前常量。
        Assert.Equal(3, CombatRoutineContractVersion.Current);
        Assert.Equal(1, CombatRoutineContractVersion.MinSupported);

        // 旧表面记录 Current = 2；当前表面记录 Current = 3；MinSupported 两端都是 1。
        Assert.Contains("field|AEAssist4.CombatRoutine.Contracts.CombatRoutineContractVersion|public const int Current = 2", oldSurface);
        Assert.Contains("field|AEAssist4.CombatRoutine.Contracts.CombatRoutineContractVersion|public const int Current = 3", current);
        Assert.Contains("field|AEAssist4.CombatRoutine.Contracts.CombatRoutineContractVersion|public const int MinSupported = 1", oldSurface);
        Assert.Contains("field|AEAssist4.CombatRoutine.Contracts.CombatRoutineContractVersion|public const int MinSupported = 1", current);

        // 归一化后两端该字段完全一致，且不会被 FindMissing 误报。
        Assert.Empty(ContractsPublicSurface.FindMissing(
            ["field|AEAssist4.CombatRoutine.Contracts.CombatRoutineContractVersion|public const int Current = 2"],
            ["field|AEAssist4.CombatRoutine.Contracts.CombatRoutineContractVersion|public const int Current = 3"]));
        Assert.Equal(
            "field|AEAssist4.CombatRoutine.Contracts.CombatRoutineContractVersion|public const int Current = *",
            ContractsPublicSurface.NormalizeForSubset("field|AEAssist4.CombatRoutine.Contracts.CombatRoutineContractVersion|public const int Current = 2"));

        // 其他类型（例如 RotationInfo 的 ctor 默认值）的常量不允许被版本规则放过。
        Assert.NotEqual(
            "field|AEAssist4.CombatRoutine.Contracts.Other|public const int Current = *",
            ContractsPublicSurface.NormalizeForSubset("field|AEAssist4.CombatRoutine.Contracts.Other|public const int Current = 2"));

        CollectUntilUnloaded(weakAssembly);
    }

    [Fact]
    public void OldPublicInterfacesDoNotGainAbstractMembers()
    {
        var (_, oldAssembly, _) = LoadOldV2Surface();
        var currentAssembly = typeof(IRoutinePackage).Assembly;

        var oldInterfaces = oldAssembly.GetExportedTypes().Where(type => type.IsInterface).ToArray();
        Assert.NotEmpty(oldInterfaces);

        // 关键作者实现接口必须出现在检查集合中（IRoutinePackage / ICombatRoutinePackageHost / ICustomUiTab / ICombatFrame 等）。
        foreach (var required in new[]
        {
            "AEAssist4.CombatRoutine.Contracts.IRoutinePackage",
            "AEAssist4.CombatRoutine.Contracts.ICombatRoutinePackageHost",
            "AEAssist4.CombatRoutine.Contracts.ICustomUiTab",
            "AEAssist4.CombatRoutine.Contracts.IAcrStandalonePanel",
            "AEAssist4.CombatRoutine.Contracts.ICombatFrame",
            "AEAssist4.CombatRoutine.Contracts.INamedValueSink",
        })
        {
            Assert.Contains(oldInterfaces, type => type.FullName == required);
        }

        var violations = new List<string>();
        foreach (var oldInterface in oldInterfaces)
        {
            var newInterface = currentAssembly.GetType(oldInterface.FullName!, throwOnError: false);
            if (newInterface is null || !newInterface.IsInterface)
            {
                violations.Add($"interface removed: {oldInterface.FullName}");
                continue;
            }

            foreach (var method in FindNewAbstractInterfaceMembers(oldInterface, newInterface))
                violations.Add($"{newInterface.FullName} gained abstract member: {DescribeMethod(method)}");
        }

        Assert.True(violations.Count == 0,
            "给作者实现的旧公开接口新增抽象成员属于破坏性演化（需默认实现或另立 major）："
            + Environment.NewLine + string.Join(Environment.NewLine, violations));

        // 负对照：把旧 IRoutinePackage 与新 ICustomUiTab 当作同一接口对，检测器必须报出新抽象成员。
        var routinePackageOld = oldInterfaces.Single(type => type.FullName == "AEAssist4.CombatRoutine.Contracts.IRoutinePackage");
        var customUiTabNew = currentAssembly.GetType("AEAssist4.CombatRoutine.Contracts.ICustomUiTab", throwOnError: true)!;
        Assert.NotEmpty(FindNewAbstractInterfaceMembers(routinePackageOld, customUiTabNew));
    }

    private static List<MethodInfo> FindNewAbstractInterfaceMembers(Type oldInterface, Type newInterface)
    {
        var oldKeys = InterfaceAbstractKeys(oldInterface);
        var added = new List<MethodInfo>();
        foreach (var method in newInterface.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            // 静态成员（含 static abstract / 常量）不是作者实例实现负担；带默认实现的成员为 non-abstract。
            if (method.IsStatic || !method.IsAbstract)
                continue;
            if (!oldKeys.Contains(MethodKey(method)))
                added.Add(method);
        }

        return added;
    }

    private static HashSet<string> InterfaceAbstractKeys(Type interfaceType)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var method in interfaceType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (method.IsStatic || !method.IsAbstract)
                continue;
            keys.Add(MethodKey(method));
        }

        return keys;
    }

    private static string MethodKey(MethodInfo method)
        => method.Name + "`" + method.GetGenericArguments().Length
            + "(" + string.Join(",", method.GetParameters().Select(parameter => parameter.ParameterType.ToString())) + ")"
            + ":" + method.ReturnType;

    private static string DescribeMethod(MethodInfo method)
        => $"{method.ReturnType.Name} {method.Name}({string.Join(", ", method.GetParameters().Select(parameter => parameter.ParameterType.Name + " " + parameter.Name))})";

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string[] ExtractOldV2Surface(out WeakReference weakAssembly)
        => ExtractOldV2Surface(out weakAssembly, out _);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string[] ExtractOldV2Surface(out WeakReference weakAssembly, out Assembly assembly)
    {
        var bytes = ReadBytes(OldContractsResource);
        var context = new AssemblyLoadContext("b04-old-contracts-" + Guid.NewGuid().ToString("N"), isCollectible: true);
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            assembly = context.LoadFromStream(stream);
            weakAssembly = new WeakReference(assembly);
            return ContractsPublicSurface.Format(assembly);
        }
        finally
        {
            context.Unload();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (string[] Surface, Assembly Assembly, WeakReference Weak) LoadOldV2Surface()
    {
        var surface = ExtractOldV2Surface(out var weak, out var assembly);
        return (surface, assembly, weak);
    }

    private static string ReadText(string resourceName)
    {
        using var stream = typeof(ContractsPublicSurfaceTests).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded resource '{resourceName}'. Available: {string.Join(", ", typeof(ContractsPublicSurfaceTests).Assembly.GetManifestResourceNames())}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static byte[] ReadBytes(string resourceName)
    {
        using var stream = typeof(ContractsPublicSurfaceTests).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded resource '{resourceName}'.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static string Sha256Hex(byte[] bytes)
        => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void CollectUntilUnloaded(WeakReference weak)
    {
        var retries = int.TryParse(Environment.GetEnvironmentVariable("AEASSIST_UNLOAD_GC_RETRIES"), out var configured)
            ? configured
            : 10;
        for (var attempt = 0; weak.IsAlive && attempt < retries; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }
}
