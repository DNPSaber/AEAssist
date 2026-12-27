using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// <see cref="CombatRoutinePackageAttribute.ContractVersion"/> 显式 ABI 版本握手测试：
/// 超出宿主支持区间 [<see cref="CombatRoutineContractVersion.MinSupported"/>, <see cref="CombatRoutineContractVersion.Current"/>]
/// 的包必须在构造入口类型前被拒绝、记录清晰诊断原因并卸载其可回收 ALC。
/// B04：支持区间为 [1, 3]；未写命名参数与无特性均按 v1（不因 Current 提升自动获得 v3 能力）。
/// </summary>
public sealed class ContractVersionHandshakeTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(99)]
    public void PackageWithOutOfRangeContractVersionIsRejectedBeforeEntryInstantiationAndUnloadsAlc(int declaredVersion)
    {
        var weakContext = CompileAndLoadPackage(
            folderName: $"incompat-{declaredVersion}",
            packageId: $"test.incompat.{declaredVersion}",
            contractVersionAttributeArgument: $", ContractVersion = {declaredVersion}",
            throwInEntryCtor: true,
            out var record,
            out var loadedCount,
            out var loadedContractVersion);

        Assert.Equal(0, loadedCount);
        Assert.Equal(0, loadedContractVersion);
        Assert.Equal(RotationLoadState.Failed, record.State);
        Assert.Equal(PackageResultReason.IncompatibleContractVersion, record.Reason);
        Assert.Contains($"Incompatible ContractVersion {declaredVersion}", record.Message, StringComparison.Ordinal);
        Assert.Contains($"[{CombatRoutineContractVersion.MinSupported}, {CombatRoutineContractVersion.Current}]", record.Message, StringComparison.Ordinal);
        Assert.Equal("[1, 3]", $"[{CombatRoutineContractVersion.MinSupported}, {CombatRoutineContractVersion.Current}]");
        Assert.Contains("[1, 3]", record.Message, StringComparison.Ordinal);

        Assert.NotNull(weakContext);
        CollectUntilUnloaded(weakContext);
        Assert.False(weakContext.IsAlive, "被版本握手拒绝的候选包 ALC 未被 GC 回收");
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData(", ContractVersion = 1", 1)]
    [InlineData(", ContractVersion = 2", 2)]
    [InlineData(", ContractVersion = 3", 3)]
    public void PackageWithSupportedOrDefaultContractVersionLoadsSuccessfully(string versionArgument, int expectedContractVersion)
    {
        var _ = CompileAndLoadPackage(
            folderName: "compat",
            packageId: "test.compat",
            contractVersionAttributeArgument: versionArgument,
            throwInEntryCtor: false,
            out var record,
            out var loadedCount,
            out var loadedContractVersion);

        Assert.Equal(1, loadedCount);
        Assert.Equal(expectedContractVersion, loadedContractVersion);
        Assert.Equal(RotationLoadState.Loaded, record.State);
        Assert.Equal(PackageResultReason.None, record.Reason);
    }

    [Fact]
    public void PackageWithoutCombatRoutinePackageAttributeStillLoadsForTestCompatibility()
    {
        var _ = CompileAndLoadPackage(
            folderName: "noattr",
            packageId: "test.noattr",
            contractVersionAttributeArgument: null,
            throwInEntryCtor: false,
            out var record,
            out var loadedCount,
            out var loadedContractVersion);

        Assert.Equal(1, loadedCount);
        Assert.Equal(1, loadedContractVersion);
        Assert.Equal(RotationLoadState.Loaded, record.State);
        Assert.Equal(PackageResultReason.None, record.Reason);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference? CompileAndLoadPackage(
        string folderName,
        string packageId,
        string? contractVersionAttributeArgument,
        bool throwInEntryCtor,
        out RotationLoadRecord record,
        out int loadedCount,
        out int loadedContractVersion)
    {
        using var root = new TemporaryDirectory();
        var pluginDir = Path.Combine(root.Path, "bin", "plugin");
        Directory.CreateDirectory(pluginDir);
        var pluginInterface = CreatePluginInterface(new FileInfo(Path.Combine(pluginDir, "AEAssist4.dll")), Path.Combine(root.Path, "config"));
        var created = CreateRotationManager(pluginInterface);
        using var services = created.Services;
        using var manager = created.Manager;

        var packageDir = Path.Combine(manager.AcrRootDirectory, folderName);
        Directory.CreateDirectory(packageDir);
        EmitPackageAssembly(
            Path.Combine(packageDir, folderName + ".dll"),
            packageId,
            contractVersionAttributeArgument,
            throwInEntryCtor);

        manager.Reload(folderName);

        loadedCount = manager.Snapshot.LoadedRotationCount;
        loadedContractVersion = manager.Snapshot.LoadedRotations.Count == 0 ? 0 : manager.Snapshot.LoadedRotations[0].ContractVersion;
        record = Assert.Single(manager.Snapshot.Records, item => item.FolderName == folderName);
        return manager.LastFailedCandidateContext;
    }

    private static void EmitPackageAssembly(
        string outputPath,
        string packageId,
        string? contractVersionAttributeArgument,
        bool throwInEntryCtor)
    {
        var ctorBody = throwInEntryCtor
            ? "throw new System.InvalidOperationException(\"Entry constructor must not run when ContractVersion is incompatible.\");"
            : string.Empty;
        var assemblyAttribute = contractVersionAttributeArgument is null
            ? string.Empty
            : $"[assembly: CombatRoutinePackage(\"{packageId}\"{contractVersionAttributeArgument})]";

        var source = $$"""
            using System.Collections.Generic;
            using AEAssist4.CombatRoutine.Contracts;

            {{assemblyAttribute}}

            namespace TestDynamicPackage;

            public sealed class Entry : IRoutinePackage
            {
                public Entry()
                {
                    {{ctorBody}}
                }

                public PackageId PackageId => new("{{packageId}}");

                public IReadOnlyList<RotationInfo> GetRotations() =>
                [
                    new RotationInfo(new("main"), "Test Rotation", "Test", [JobId.Bard], 1, 100)
                ];

                public Rotation CreateRotation(RotationId rotationId) =>
                    Rotation.Create()
                        .Resolver(ResolverLane.Gcd, "main", (_, _) => ResolverResult.NoDecision);
            }
            """;

        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var references = new MetadataReference[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Runtime.dll")),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Collections.dll")),
            MetadataReference.CreateFromFile(typeof(IRoutinePackage).Assembly.Location)
        };

        var compilation = CSharpCompilation.Create(
            Path.GetFileNameWithoutExtension(outputPath),
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var result = compilation.Emit(outputPath);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
    }

    private static (RotationManager Manager, ServiceProvider Services) CreateRotationManager(IDalamudPluginInterface pluginInterface)
    {
        var combatRoutine = (CombatRoutineService)RuntimeHelpers.GetUninitializedObject(typeof(CombatRoutineService));
        typeof(CombatRoutineService).GetField("_execution", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(combatRoutine, new CombatScheduler());
        typeof(CombatRoutineService).GetField("_frames", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(combatRoutine, new CombatFramePublisher(new EmptySnapshotSource(), new TargetMemory()));
        typeof(CombatRoutineService).GetField("_rejections", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(combatRoutine, new TargetRejectionMemory());
        typeof(CombatRoutineService).GetField("_targetAdmissionLog", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(combatRoutine, new TargetSelectionLog());

        var client = DispatchProxyStub.Create<IMemApiClient>((method, _) =>
            method.Name == "get_CurrentJob" ? (JobId?)JobId.Bard : DispatchProxyStub.Default(method.ReturnType));
        var commands = DispatchProxyStub.Create<ICommandManager>((method, _) =>
            method.Name is "AddHandler" or "RemoveHandler" ? false : DispatchProxyStub.Default(method.ReturnType));
        var chatGui = DispatchProxyStub.Create<IChatGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var toastGui = DispatchProxyStub.Create<IToastGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var services = new ServiceCollection().AddSingleton<IClock>(new Clock()).BuildServiceProvider();

        return (new RotationManager(
            combatRoutine,
            client,
            new RotationUiService(),
            new StubLocalization(),
            pluginInterface,
            commands,
            chatGui,
            toastGui,
            new Configuration(),
            services,
            new TimelineInterpreter()), services);
    }

    private static IDalamudPluginInterface CreatePluginInterface(FileInfo assemblyLocation, string configDir)
    {
        Directory.CreateDirectory(configDir);
        return DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "get_AssemblyLocation" => assemblyLocation,
            "GetPluginConfigDirectory" => configDir,
            "SavePluginConfig" => null,
            "get_UiLanguage" => "en",
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
    }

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

    // 供 RotationManager 构造使用的空帧来源。
    private sealed class EmptySnapshotSource : ICombatFrameSnapshotSource
    {
        public long MonotonicTimeMs => 0;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);
        public PlayerSnapshot? ReadPlayer() => null;
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) { count = 0; return false; }
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return false; }
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return false; }
        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss) { loss = default; return 0; }
    }
}
