using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Tests.Analyzers;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Loader;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.CodeAnalysis;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// Loader 与 Core 边界行为回归：直接驱动真实 CoreBridge 加载/卸载可回收上下文并验证入口重载兼容与共享程序集分类。
public sealed class LoaderCoreBridgeParityTests
{
    private delegate IDisposable CoreEntryInitializeDelegate(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IFramework framework,
        IClientState clientState,
        IPlayerState playerState,
        IDataManager dataManager,
        ITextureProvider textureProvider,
        IPluginLog log,
        IObjectTable objectTable,
        IPartyList partyList,
        ITargetManager targetManager,
        ICondition condition,
        IJobGauges jobGauges,
        IChatGui chatGui,
        IToastGui toastGui,
        IBuddyList buddyList,
        IKeyState keyState,
        IGameInteropProvider gameInteropProvider,
        IDutyState dutyState,
        IDtrBar dtrBar,
        string? runtimeRoot,
        string? releaseVersion);

    [Fact]
    public void CoreBridgeLoadsAndUnloadsCurrentCoreEntrySignatureAndPropagatesRuntimeArguments()
    {
        // 编译期锚定真实 CoreEntry.Initialize 22 参数签名：任何签名增删都会直接触发编译失败，无需私有反射。
        CoreEntryInitializeDelegate compileTimeAnchor = CoreEntry.Initialize;
        Assert.NotNull(compileTimeAnchor);

        using var runtimeDir = new TemporaryDirectory();
        var coreDir = Path.Combine(runtimeDir.Path, "Core");
        Directory.CreateDirectory(coreDir);
        var markerPath = Path.Combine(runtimeDir.Path, "bridge-trace.txt");

        EmitSyntheticCoreAssembly(
            Path.Combine(coreDir, "AEAssist4.dll"),
            $$"""
            using System;
            using System.IO;
            using Dalamud.Plugin;
            using Dalamud.Plugin.Services;

            namespace AEAssist4;

            public sealed class CoreEntry : IDisposable
            {
                private readonly string _markerPath;

                private CoreEntry(string markerPath) => _markerPath = markerPath;

                public static IDisposable Initialize(
                    IDalamudPluginInterface pluginInterface,
                    ICommandManager commandManager,
                    IFramework framework,
                    IClientState clientState,
                    IPlayerState playerState,
                    IDataManager dataManager,
                    ITextureProvider textureProvider,
                    IPluginLog log,
                    IObjectTable objectTable,
                    IPartyList partyList,
                    ITargetManager targetManager,
                    ICondition condition,
                    IJobGauges jobGauges,
                    IChatGui chatGui,
                    IToastGui toastGui,
                    IBuddyList buddyList,
                    IKeyState keyState,
                    IGameInteropProvider gameInteropProvider,
                    IDutyState dutyState,
                    IDtrBar dtrBar,
                    string? runtimeRoot,
                    string? releaseVersion)
                {
                    var marker = "{{markerPath.Replace("\\", "\\\\")}}";
                    File.WriteAllText(marker, $"init|{pluginInterface.InternalName}|{runtimeRoot}|{releaseVersion}");
                    return new CoreEntry(marker);
                }

                public void Dispose() => File.AppendAllText(_markerPath, "|disposed");
            }
            """);

        using var host = new MockDalamudHost(new SimulatedCombatWorld());
        var bridge = CreateBridge(host);

        Assert.True(bridge.Load(runtimeDir.Path, "1.2.3"));
        Assert.Equal($"init|AEAssist4|{Path.GetFullPath(runtimeDir.Path)}|1.2.3", File.ReadAllText(markerPath));

        bridge.Unload();
        Assert.Equal($"init|AEAssist4|{Path.GetFullPath(runtimeDir.Path)}|1.2.3|disposed", File.ReadAllText(markerPath));
    }

    [Fact]
    public void CoreBridgeFallsBackToLegacyNineteenServiceSignatureAndRollsBackFailedLoad()
    {
        using var legacyDir = new TemporaryDirectory();
        var coreDir = Path.Combine(legacyDir.Path, "Core");
        Directory.CreateDirectory(coreDir);
        var markerPath = Path.Combine(legacyDir.Path, "legacy-trace.txt");

        EmitSyntheticCoreAssembly(
            Path.Combine(coreDir, "AEAssist4.dll"),
            $$"""
            using System;
            using System.IO;
            using Dalamud.Plugin;
            using Dalamud.Plugin.Services;

            namespace AEAssist4;

            public sealed class CoreEntry : IDisposable
            {
                private readonly string _markerPath;

                private CoreEntry(string markerPath) => _markerPath = markerPath;

                public static IDisposable? Initialize(
                    IDalamudPluginInterface pluginInterface,
                    ICommandManager commandManager,
                    IFramework framework,
                    IClientState clientState,
                    IPlayerState playerState,
                    IDataManager dataManager,
                    ITextureProvider textureProvider,
                    IPluginLog log,
                    IObjectTable objectTable,
                    IPartyList partyList,
                    ITargetManager targetManager,
                    ICondition condition,
                    IJobGauges jobGauges,
                    IChatGui chatGui,
                    IToastGui toastGui,
                    IBuddyList buddyList,
                    IKeyState keyState,
                    IGameInteropProvider gameInteropProvider,
                    IDutyState dutyState)
                {
                    var marker = "{{markerPath.Replace("\\", "\\\\")}}";
                    if (File.Exists(marker) && File.ReadAllText(marker) == "fail")
                        return null;
                    File.WriteAllText(marker, "legacy-loaded");
                    return new CoreEntry(marker);
                }

                public void Dispose() => File.AppendAllText(_markerPath, "|disposed");
            }
            """);

        using var host = new MockDalamudHost(new SimulatedCombatWorld());
        var bridge = CreateBridge(host);

        File.WriteAllText(markerPath, "fail");
        Assert.False(bridge.Load(legacyDir.Path, "1.0.0"));

        File.Delete(markerPath);
        Assert.True(bridge.Load(legacyDir.Path, "1.0.0"));
        bridge.Unload();
        Assert.Equal("legacy-loaded|disposed", File.ReadAllText(markerPath));
    }

    [Fact]
    public void SharedAssemblyClassificationSharesSerilogExcludesCommonAndDropsPlaceholder()
    {
        Assert.True(CollectiblePluginLoadContextBase.IsSharedAssemblyName("Serilog"));
        Assert.True(CollectiblePluginLoadContextBase.IsSharedAssemblyName("Serilog.Sinks.File"));
        Assert.True(CollectiblePluginLoadContextBase.IsSharedAssemblyName("TerraFX.Interop.Windows"));
        Assert.False(CollectiblePluginLoadContextBase.IsSharedAssemblyName("Terrafx.Placeholder"));
        Assert.False(PackageAssemblyLoadContext.IsSharedAssemblyName("AEAssist4.ACR.Common"));
        Assert.True(PackageAssemblyLoadContext.IsSharedAssemblyName("AEAssist4.Jobs"));
    }

    [Fact]
    public void CoreBridgeEntrySignaturesAndSharedPrefixesMatchCoreExactly()
    {
        var repoRoot = FindRepositoryRoot();
        var coreBridgePath = Path.Combine(repoRoot, "src", "AEAssist4.Loader", "CoreBridge.cs");
        var source = File.ReadAllText(coreBridgePath);

        var compilation = AnalyzerTestHarness.CreateCompilation(
            source,
            MetadataReference.CreateFromFile(typeof(IDalamudPluginInterface).Assembly.Location));

        using var peStream = new MemoryStream();
        var emitResult = compilation.Emit(peStream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));

        peStream.Position = 0;
        var alc = new AssemblyLoadContext("CoreBridgeParityTest", isCollectible: true);
        try
        {
            var assembly = alc.LoadFromStream(peStream);
            var bridgeType = assembly.GetType("AEAssist4.Loader.CoreBridge", throwOnError: true)!;

            var entrySignature = (Type[])bridgeType.GetField("EntrySignature", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!
                .GetValue(null)!;
            var entrySignatureWithRoot = (Type[])bridgeType.GetField("EntrySignatureWithRuntimeRoot", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!
                .GetValue(null)!;
            var entrySignatureWithVersion = (Type[])bridgeType.GetField("EntrySignatureWithReleaseVersion", BindingFlags.NonPublic | BindingFlags.Static)!
                .GetValue(null)!;
            var loaderSharedPrefixes = (string[])bridgeType.GetField("SharedAssemblyPrefixes", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!
                .GetValue(null)!;

            var initNoRoot = typeof(CoreEntry).GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static, null, entrySignature, null);
            var initWithRoot = typeof(CoreEntry).GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static, null, entrySignatureWithRoot, null);
            var initWithVersion = typeof(CoreEntry).GetMethod("Initialize", entrySignatureWithVersion);

            Assert.NotNull(initNoRoot);
            Assert.NotNull(initWithRoot);
            Assert.NotNull(initWithVersion);
            Assert.Equal(typeof(IDisposable), initNoRoot.ReturnType);
            Assert.Equal(typeof(IDisposable), initWithRoot.ReturnType);
            Assert.Equal(typeof(IDisposable), initWithVersion.ReturnType);
            Assert.Equal(CollectiblePluginLoadContextBase.HostRuntimeSharedPrefixes, loaderSharedPrefixes);
        }
        finally
        {
            alc.Unload();
        }
    }

    [Fact]
    public void CoreBridgeIsolatesPrivateDependencyFromPoisonedDefaultResolvingAndPopulatesLastError()
    {
        using var runtimeDir = new TemporaryDirectory();
        using var poisonDir = new TemporaryDirectory();
        using var missingDir = new TemporaryDirectory();

        var coreDir = Path.Combine(runtimeDir.Path, "Core");
        Directory.CreateDirectory(coreDir);
        var depPath = Path.Combine(coreDir, "AEAssist4.TestPrivateDependency.dll");
        var poisonDepPath = Path.Combine(poisonDir.Path, "AEAssist4.TestPrivateDependency.dll");
        const string depSource = """
            namespace TestDep;

            public interface IPrivateServiceCollection
            {
            }
            """;
        EmitAssembly(depPath, "AEAssist4.TestPrivateDependency", depSource);
        File.Copy(depPath, poisonDepPath, overwrite: true);

        var markerPath = Path.Combine(runtimeDir.Path, "isolated-dep.txt");
        EmitSyntheticCoreAssembly(
            Path.Combine(coreDir, "AEAssist4.dll"),
            $$"""
            using System;
            using System.IO;
            using System.Runtime.Loader;
            using Dalamud.Plugin;
            using Dalamud.Plugin.Services;
            using TestDep;

            namespace AEAssist4;

            public sealed class CoreEntry : IDisposable
            {
                public static IDisposable Initialize(IPrivateServiceCollection services)
                    => throw new InvalidOperationException("Simulator overload should not be invoked by Loader.");

                public static IDisposable Initialize(
                    IDalamudPluginInterface pluginInterface,
                    ICommandManager commandManager,
                    IFramework framework,
                    IClientState clientState,
                    IPlayerState playerState,
                    IDataManager dataManager,
                    ITextureProvider textureProvider,
                    IPluginLog log,
                    IObjectTable objectTable,
                    IPartyList partyList,
                    ITargetManager targetManager,
                    ICondition condition,
                    IJobGauges jobGauges,
                    IChatGui chatGui,
                    IToastGui toastGui,
                    IBuddyList buddyList,
                    IKeyState keyState,
                    IGameInteropProvider gameInteropProvider,
                    IDutyState dutyState,
                    IDtrBar dtrBar,
                    string? runtimeRoot,
                    string? releaseVersion)
                {
                    var coreAlc = AssemblyLoadContext.GetLoadContext(typeof(CoreEntry).Assembly);
                    var depAlc = AssemblyLoadContext.GetLoadContext(typeof(IPrivateServiceCollection).Assembly);
                    var sameContext = ReferenceEquals(coreAlc, depAlc);
                    File.WriteAllText("{{markerPath.Replace("\\", "\\\\")}}", sameContext ? "isolated" : "leaked");
                    return new CoreEntry();
                }

                public void Dispose() { }
            }
            """,
            MetadataReference.CreateFromFile(depPath));

        var poisonAlc = new AssemblyLoadContext("PoisonCollectibleAlc", isCollectible: true);
        Assembly poisonedAssembly;
        using (var poisonStream = File.OpenRead(poisonDepPath))
        {
            poisonedAssembly = poisonAlc.LoadFromStream(poisonStream);
        }
        Assembly? ResolvePoisoned(AssemblyLoadContext _, AssemblyName name) =>
            string.Equals(name.Name, "AEAssist4.TestPrivateDependency", StringComparison.Ordinal)
                ? poisonedAssembly
                : null;

        AssemblyLoadContext.Default.Resolving += ResolvePoisoned;
        try
        {
            using var host = new MockDalamudHost(new SimulatedCombatWorld());
            var bridge = CreateBridge(host);

            Assert.False(bridge.Load(missingDir.Path, "1.0.9"));
            Assert.Contains("Core assembly not found", bridge.LastError, StringComparison.Ordinal);

            Assert.True(bridge.Load(runtimeDir.Path, "1.0.9"));
            Assert.Null(bridge.LastError);
            Assert.Equal("isolated", File.ReadAllText(markerPath));

            bridge.Unload();
        }
        finally
        {
            AssemblyLoadContext.Default.Resolving -= ResolvePoisoned;
            poisonAlc.Unload();
        }
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing AEAssist4.sln.");
    }

    private static CoreBridge CreateBridge(MockDalamudHost host) =>
        new(
            host.PluginInterface,
            host.CommandManager,
            host.Framework,
            host.ClientState,
            host.PlayerState,
            host.DataManager,
            host.TextureProvider,
            host.Log,
            host.ObjectTable,
            host.PartyList,
            host.TargetManager,
            host.Condition,
            host.JobGauges,
            host.ChatGui,
            host.ToastGui,
            host.BuddyList,
            host.KeyState,
            host.GameInteropProvider,
            host.DutyState,
            host.DtrBar);

    private static void EmitSyntheticCoreAssembly(string outputPath, string source, params MetadataReference[] extraReferences)
    {
        MetadataReference[] references =
        [
            MetadataReference.CreateFromFile(typeof(IDalamudPluginInterface).Assembly.Location),
            .. extraReferences,
        ];
        var compilation = AnalyzerTestHarness.CreateCompilation(source, references);
        var emitResult = compilation.Emit(outputPath, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));
    }

    private static void EmitAssembly(string outputPath, string assemblyName, string source, params MetadataReference[] extraReferences)
    {
        var compilation = AnalyzerTestHarness.CreateCompilation(source, assemblyName, extraReferences);
        var emitResult = compilation.Emit(outputPath, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));
    }
}
