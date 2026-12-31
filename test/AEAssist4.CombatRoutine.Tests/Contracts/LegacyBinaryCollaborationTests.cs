using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B04 旧二进制兼容验收：用未重编的旧 v1/v2 包（以 B01 冻结旧 Contracts 预编译并嵌入测试资源）验证
/// 实际装载、选择、旧 resolver/command 调用、热重载、卸载与 ALC 回收、旧会话回调为零；
/// 另验证 v3 声明但未注册新能力仍走旧回调、旧包不依赖 v3 新视图且旧 WorldHints 字段语义不变。
/// </summary>
[Collection(LegacyBinaryCollaborationTests.ProbeCollection)]
public sealed class LegacyBinaryCollaborationTests
{
    internal const string ProbeCollection = "Legacy package AppDomain probes";
    private const string TraceKey = "AEASSIST.B04.TRACE";
    private const string WeakKey = "AEASSIST.B04.WEAK";
    private const string V1Folder = "LegacyV1Package";
    private const string V2Folder = "LegacyV2Package";
    private const string V1Resource = "AEAssist4.CombatRoutine.Tests.Assets.legacy-packages.LegacyV1Package.dll";
    private const string V2Resource = "AEAssist4.CombatRoutine.Tests.Assets.legacy-packages.LegacyV2Package.dll";

    [Fact]
    public void LegacyV1PackageLoadsSelectsInvokesHotReloadsUnloadsAndReclaimsAlc()
    {
        using var root = new TemporaryDirectory();
        InstallLegacyFixture(root.Path, V1Folder, V1Resource);
        var trace = new List<string>();
        var weak = new List<WeakReference>();
        AppDomain.CurrentDomain.SetData(TraceKey, trace);
        AppDomain.CurrentDomain.SetData(WeakKey, weak);
        try
        {
            JobId? currentJob = null;
            var client = DispatchProxyStub.Create<IMemApiClient>((method, _) => method.Name switch
            {
                "get_IsLoggedIn" => true,
                "get_CurrentJob" => currentJob,
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            using var harness = new RotationManagerTestHarness(acrRootDirectory: root.Path, client: client, initialJob: null);
            var manager = harness.Manager;

            // 装载：未标 ContractVersion 的旧 v1 包按 v1 接受；未选职前不触发任何包回调。
            manager.ReloadAll();
            var snapshot = manager.Snapshot;
            Assert.Equal(1, snapshot.LoadedRotationCount);
            var record = Assert.Single(snapshot.Records, item => item.FolderName == V1Folder);
            Assert.Equal(RotationLoadState.Loaded, record.State);
            Assert.Equal(PackageResultReason.None, record.Reason);
            var loaded = Assert.Single(snapshot.LoadedRotations);
            Assert.Equal(1, loaded.ContractVersion);
            Assert.Null(snapshot.CurrentRotation);
            Assert.Empty(trace);

            // 选择旧包：OnEnter 触发并登记其程序集弱引用。
            currentJob = JobId.Bard;
            Assert.True(manager.SelectRotationByKey("test.legacy.v1::main"));
            Assert.Same(loaded, manager.Snapshot.CurrentRotation);
            Assert.Equal(["v1.enter"], trace);
            var firstGeneration = Assert.Single(weak);
            var frame = Frame(JobId.Bard);

            // 旧 resolver / command / update 按旧 ABI 正常调用。
            var resolved = loaded.Rotation.Resolve(frame, "Gcd:legacy-gcd", 5);
            Assert.Equal(ResolverOutcome.Execute, resolved.Outcome);
            Assert.Equal("legacy-gcd", resolved.Intent.ActionKey.Value);
            Assert.Equal("legacy-v1", resolved.Intent.Source);
            Assert.Equal(NamedCommandResult.Completed, loaded.Rotation.InvokeNamedCommand(frame, "LegacyCommand", 5));
            loaded.Rotation.OnUpdate(frame, 5);
            Assert.Equal(["v1.enter", "v1.gcd", "v1.gcd.job=Bard", "v1.command", "v1.update"], trace);

            // 热重载：旧会话 Exit、新会话 Enter；旧回调租约不得再进入旧包。
            var oldProxy = loaded.Rotation;
            manager.Reload(V1Folder);
            Assert.Equal(1, manager.Snapshot.LoadedRotationCount);
            var reloaded = Assert.Single(manager.Snapshot.LoadedRotations);
            Assert.NotSame(loaded, reloaded);
            Assert.Same(reloaded, manager.Snapshot.CurrentRotation);
            Assert.Equal(2, weak.Count);
            var oldGeneration = weak[0];
            var newGeneration = weak[1];
            Assert.False(SameGeneration(oldGeneration, newGeneration), "热重载后应加载新代次程序集");
            Assert.Equal(["v1.enter", "v1.gcd", "v1.gcd.job=Bard", "v1.command", "v1.update", "v1.exit", "v1.enter"], trace);

            var traceCount = trace.Count;
            Assert.Equal(ResolverOutcome.NoDecision, oldProxy.Resolve(frame, "Gcd:legacy-gcd", 6).Outcome);
            Assert.Equal(NamedCommandResult.Rejected, oldProxy.InvokeNamedCommand(frame, "LegacyCommand", 6));
            oldProxy.OnUpdate(frame, 6);
            Assert.Equal(traceCount, trace.Count);

            // 新代理正常调用，只进入新代次。
            var resolvedAgain = reloaded.Rotation.Resolve(frame, "Gcd:legacy-gcd", 7);
            Assert.Equal(ResolverOutcome.Execute, resolvedAgain.Outcome);
            Assert.Equal("legacy-v1", resolvedAgain.Intent.Source);
            Assert.Equal(["v1.gcd", "v1.gcd.job=Bard"], trace.Skip(traceCount).ToArray());
            CollectUntilUnloaded(oldGeneration);
            Assert.False(oldGeneration.IsAlive, "热重载后旧 v1 包 ALC 未被 GC 回收");
            Assert.True(newGeneration.IsAlive, "当前新代次 v1 包程序集不应被回收");

            // 卸载：Exit 后旧会话回调为零、ALC 回收。
            var reloadedProxy = reloaded.Rotation;
            Assert.True(manager.Unload(V1Folder));
            Assert.Equal(0, manager.Snapshot.LoadedRotationCount);
            Assert.Null(manager.Snapshot.CurrentRotation);
            Assert.Equal("v1.exit", trace[^1]);
            traceCount = trace.Count;
            Assert.Equal(ResolverOutcome.NoDecision, reloadedProxy.Resolve(frame, "Gcd:legacy-gcd", 8).Outcome);
            Assert.Equal(NamedCommandResult.Rejected, reloadedProxy.InvokeNamedCommand(frame, "LegacyCommand", 8));
            reloadedProxy.OnUpdate(frame, 8);
            Assert.Equal(traceCount, trace.Count);
            CollectUntilUnloaded(newGeneration);
            Assert.False(newGeneration.IsAlive, "卸载后 v1 包 ALC 未被 GC 回收");
            Assert.Equal(traceCount, trace.Count);
        }
        finally
        {
            AppDomain.CurrentDomain.SetData(TraceKey, null);
            AppDomain.CurrentDomain.SetData(WeakKey, null);
        }
    }

    [Fact]
    public void LegacyV2PackageLoadsReadsOldWorldHintsAndCommandAndReclaimsAlc()
    {
        using var root = new TemporaryDirectory();
        InstallLegacyFixture(root.Path, V2Folder, V2Resource);
        var trace = new List<string>();
        var weak = new List<WeakReference>();
        AppDomain.CurrentDomain.SetData(TraceKey, trace);
        AppDomain.CurrentDomain.SetData(WeakKey, weak);
        try
        {
            JobId? currentJob = null;
            var client = DispatchProxyStub.Create<IMemApiClient>((method, _) => method.Name switch
            {
                "get_IsLoggedIn" => true,
                "get_CurrentJob" => currentJob,
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            using var harness = new RotationManagerTestHarness(acrRootDirectory: root.Path, client: client, initialJob: null);
            var manager = harness.Manager;

            manager.ReloadAll();
            var loaded = Assert.Single(manager.Snapshot.LoadedRotations);
            Assert.Equal(2, loaded.ContractVersion);
            Assert.Equal(RotationLoadState.Loaded, Assert.Single(manager.Snapshot.Records, item => item.FolderName == V2Folder).State);

            currentJob = JobId.Bard;
            Assert.True(manager.SelectRotationByKey("test.legacy.v2::main"));
            Assert.Equal(["v2.enter"], trace);
            var generation = Assert.Single(weak);

            // 旧包只读旧 WorldHints 字段与旧 ICombatFrame.HoldCasts：值按原语义原样透传，不要求新视图/新接口。
            var hints = new WorldHints
            {
                IsAvailable = true,
                MaxCastTimeMs = 1_500,
                NextDowntimeInMs = 8_200,
                ImminentSpecialMode = WorldSpecialMode.Pyretic,
                IsPositionSafe = false,
                IsDashSafe = true,
            };
            var frame = Frame(JobId.Bard, hints, holdCasts: true);
            var resolved = loaded.Rotation.Resolve(frame, "Gcd:legacy-gcd", 3);
            Assert.Equal(ResolverOutcome.Execute, resolved.Outcome);
            Assert.Equal("legacy-v2", resolved.Intent.Source);
            Assert.Equal(["v2.enter", "v2.gcd", "v2.gcd.job=Bard", "v2.gcd.hints=1|1500|8200|Pyretic|0|1", "v2.gcd.hold=1"], trace);

            // 缺省 WorldHints / 未 HoldCasts 时旧包的不可用标记仍按原语义提供。
            var defaultFrame = Frame(JobId.Bard);
            Assert.Equal(ResolverOutcome.Execute, loaded.Rotation.Resolve(defaultFrame, "Gcd:legacy-gcd", 4).Outcome);
            Assert.Equal("v2.gcd.hints=0|null|null|None|null|null", trace[^2]);
            Assert.Equal("v2.gcd.hold=0", trace[^1]);

            Assert.Equal(NamedCommandResult.Completed, loaded.Rotation.InvokeNamedCommand(frame, "legacy.cmd", 4));
            loaded.Rotation.OnUpdate(frame, 4);
            Assert.Equal("v2.command", trace[^2]);
            Assert.Equal("v2.update", trace[^1]);

            // 持旧代理卸载后回调为零、ALC 回收。
            var proxy = loaded.Rotation;
            Assert.True(manager.Unload(V2Folder));
            Assert.Equal(0, manager.Snapshot.LoadedRotationCount);
            Assert.Equal("v2.exit", trace[^1]);
            var traceCount = trace.Count;
            Assert.Equal(ResolverOutcome.NoDecision, proxy.Resolve(frame, "Gcd:legacy-gcd", 5).Outcome);
            Assert.Equal(NamedCommandResult.Rejected, proxy.InvokeNamedCommand(frame, "legacy.cmd", 5));
            proxy.OnUpdate(frame, 5);
            Assert.Equal(traceCount, trace.Count);
            CollectUntilUnloaded(generation);
            Assert.False(generation.IsAlive, "卸载后 v2 包 ALC 未被 GC 回收");
        }
        finally
        {
            AppDomain.CurrentDomain.SetData(TraceKey, null);
            AppDomain.CurrentDomain.SetData(WeakKey, null);
        }
    }

    [Fact]
    public void V3DeclaredPackageWithoutRegisteredCapabilitiesStillUsesOldCallbacks()
    {
        using var root = new TemporaryDirectory();
        const string folder = "TestB04V3NoCapability";
        var dir = Path.Combine(root.Path, folder);
        Directory.CreateDirectory(dir);
        EmitDynamicPackage(Path.Combine(dir, folder + ".dll"), BuildV3NoCapabilityPackageSource());
        var trace = new List<string>();
        var weak = new List<WeakReference>();
        AppDomain.CurrentDomain.SetData(TraceKey, trace);
        AppDomain.CurrentDomain.SetData(WeakKey, weak);
        try
        {
            JobId? currentJob = null;
            var client = DispatchProxyStub.Create<IMemApiClient>((method, _) => method.Name switch
            {
                "get_IsLoggedIn" => true,
                "get_CurrentJob" => currentJob,
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            using var harness = new RotationManagerTestHarness(acrRootDirectory: root.Path, client: client, initialJob: null);
            var manager = harness.Manager;
            manager.ReloadAll();

            var loaded = Assert.Single(manager.Snapshot.LoadedRotations);
            Assert.Equal(3, loaded.ContractVersion);
            Assert.Equal(3, loaded.Rotation.ContractVersion);
            // 声明 v3 但未显式注册候选/Outlook：不得启用新能力，也不得误报为支持。
            Assert.False(loaded.Rotation.SupportsCandidates("Gcd:legacy-gcd"));
            Assert.False(loaded.Rotation.SupportsOutlook);
            var frame = Frame(JobId.Bard);
            Assert.Equal(CandidateBuildOutcome.Unsupported, loaded.Rotation.BuildCandidates(frame, "Gcd:legacy-gcd", 1).Outcome);
            Assert.Equal(OutlookInvocationOutcome.Unsupported, loaded.Rotation.InvokeOutlook(frame, 1).Outcome);
            Assert.False(loaded.Rotation.NotifyCandidateAccepted("Gcd:legacy-gcd", new AcceptedCandidate(1, new AttemptId(0, 1), 1, new FrozenTarget(), 0)));

            currentJob = JobId.Bard;
            Assert.True(manager.SelectRotationByKey("test.b04.v3nocap::main"));
            Assert.Equal(["v3.enter"], trace);
            var generation = Assert.Single(weak);

            // v3 旧调用入口仍走旧回调与旧 WorldHints 字段。
            var hintsFrame = Frame(JobId.Bard, new WorldHints { IsAvailable = true, MaxCastTimeMs = 900 }, holdCasts: true);
            var resolved = loaded.Rotation.Resolve(hintsFrame, "Gcd:legacy-gcd", 4);
            Assert.Equal(ResolverOutcome.Execute, resolved.Outcome);
            Assert.Equal("v3-legacy", resolved.Intent.Source);
            Assert.Equal(["v3.gcd", "v3.gcd.hints=1|900"], trace.Skip(1).ToArray());
            Assert.Equal(NamedCommandResult.Completed, loaded.Rotation.InvokeNamedCommand(hintsFrame, "legacy.cmd", 4));
            loaded.Rotation.OnUpdate(hintsFrame, 4);
            Assert.Equal("v3.command", trace[^2]);
            Assert.Equal("v3.update", trace[^1]);

            var proxy = loaded.Rotation;
            Assert.True(manager.Unload(folder));
            Assert.Equal(0, manager.Snapshot.LoadedRotationCount);
            Assert.Equal("v3.exit", trace[^1]);
            var traceCount = trace.Count;
            Assert.Equal(ResolverOutcome.NoDecision, proxy.Resolve(hintsFrame, "Gcd:legacy-gcd", 5).Outcome);
            Assert.Equal(NamedCommandResult.Rejected, proxy.InvokeNamedCommand(hintsFrame, "legacy.cmd", 5));
            proxy.OnUpdate(hintsFrame, 5);
            Assert.Equal(traceCount, trace.Count);
            CollectUntilUnloaded(generation);
            Assert.False(generation.IsAlive, "卸载后 v3 无能力包 ALC 未被 GC 回收");
        }
        finally
        {
            AppDomain.CurrentDomain.SetData(TraceKey, null);
            AppDomain.CurrentDomain.SetData(WeakKey, null);
        }
    }

    private static FrameView Frame(JobId job, WorldHints? hints = null, bool holdCasts = false)
    {
        var frame = new CombatFrame { Player = new() { JobId = job } };
        if (hints is { } value)
            frame = frame with { WorldHints = value };
        var view = new FrameView();
        view.Update(in frame, holdCasts);
        return view;
    }

    private static void InstallLegacyFixture(string acrRoot, string folder, string resourceName)
    {
        var dir = Path.Combine(acrRoot, folder);
        Directory.CreateDirectory(dir);
        using var stream = typeof(LegacyBinaryCollaborationTests).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded legacy package resource '{resourceName}'.");
        using var file = File.Create(Path.Combine(dir, folder + ".dll"));
        stream.CopyTo(file);
    }

    private static void EmitDynamicPackage(string outputPath, string source)
    {
        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var references = new MetadataReference[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Runtime.dll")),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Collections.dll")),
            MetadataReference.CreateFromFile(typeof(IRoutinePackage).Assembly.Location),
        };
        var compilation = CSharpCompilation.Create(
            Path.GetFileNameWithoutExtension(outputPath),
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var result = compilation.Emit(outputPath);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
    }

    private static string BuildV3NoCapabilityPackageSource() => """
        using System;
        using System.Collections.Generic;
        using AEAssist4.CombatRoutine.Contracts;

        [assembly: CombatRoutinePackage("test.b04.v3nocap", ContractVersion = 3)]

        namespace TestB04V3NoCapability;

        public sealed class Entry : IRoutinePackage
        {
            public PackageId PackageId => new("test.b04.v3nocap");

            public IReadOnlyList<RotationInfo> GetRotations() => new RotationInfo[]
            {
                new RotationInfo(new RotationId("main"), "V3 No Capability", "Tests", new[] { JobId.Bard }, 1, 100),
            };

            public Rotation CreateRotation(RotationId rotationId) => Rotation.Create()
                .Resolver(ResolverLane.Gcd, "legacy-gcd", OldGcd)
                .Command("legacy.cmd", OldCommand)
                .OnEnter(Enter)
                .OnExit(Exit)
                .OnUpdate(Update);

            private static ResolverResult OldGcd(ICombatFrame frame, IResolverContext context)
            {
                Trace("v3.gcd");
                var hints = frame.WorldHints;
                Trace("v3.gcd.hints=" + (hints.IsAvailable ? "1" : "0")
                    + "|" + (hints.MaxCastTimeMs.HasValue ? hints.MaxCastTimeMs.Value.ToString() : "null"));
                return ResolverResult.Execute(new ActionIntent(new ActionCatalogKey("legacy-gcd"), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self, Source: "v3-legacy"));
            }

            private static NamedCommandResult OldCommand(ICombatFrame frame, INamedCommandContext context)
            {
                Trace("v3.command");
                return NamedCommandResult.Completed;
            }

            private static void Enter(ILifecycleContext context)
            {
                Trace("v3.enter");
                Register();
            }

            private static void Exit(ILifecycleContext context) => Trace("v3.exit");

            private static void Update(ICombatFrame frame, ILifecycleContext context) => Trace("v3.update");

            private static void Trace(string line)
            {
                if (AppDomain.CurrentDomain.GetData("AEASSIST.B04.TRACE") is List<string> lines)
                    lines.Add(line);
            }

            private static void Register()
            {
                if (AppDomain.CurrentDomain.GetData("AEASSIST.B04.WEAK") is List<WeakReference> weak)
                    weak.Add(new WeakReference(typeof(Entry).Assembly));
            }
        }
        """;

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

    // 在独立非内联帧里比较弱引用目标，避免测试方法栈上残留旧程序集的强引用而干扰 GC 回收断言。
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool SameGeneration(WeakReference left, WeakReference right)
        => ReferenceEquals(left.Target, right.Target);
}
