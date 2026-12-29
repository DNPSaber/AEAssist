using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 进本冷启动 JIT 预热回归测试：覆盖 <see cref="MechanicsSolveDispatcher.PrewarmSolverAsync"/>、
/// <see cref="CombatJitPrewarmer"/>、<see cref="BossModRebornReflectionFallback.Prewarm"/>
/// 以及 <see cref="DutyEntryPrewarmService"/> 切图事件协调触发。
/// </summary>
public sealed class MechanicsSolveDispatcherWarmupTests
{
    private sealed class ZeroClock : AEAssist4.Mechanics.IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class StubRotation : IRotationCallbackHost
    {
        public string Name => "warmup-job";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs => [JobId.Bard];
        public IReadOnlyList<Command> NamedCommands { get; } = [];
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("warmup-job");
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }

    private sealed class FakeWorldState
    {
        public DateTime CurrentTime { get; set; }
    }

    private sealed class FakeAIHints
    {
        public readonly List<(float Center, float HalfWidth, DateTime Activation)> ForbiddenDirections = [];
    }

    private sealed class FakePrewarmActionManagerEx(FakeAIHints hints, FakeWorldState ws)
    {
        private static FakePrewarmActionManagerEx? Instance;
        private readonly FakeAIHints _hints = hints;
        private readonly FakeWorldState _ws = ws;

        public static void SetInstance(FakePrewarmActionManagerEx? value) => Instance = value;
    }

    [Fact]
    public async Task MechanicsSolveDispatcherPrewarmSolverAsyncCompletesIdempotentlyWithoutMutatingLiveState()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.AsyncSolverEnabled = false;

        using var dispatcher = new MechanicsSolveDispatcher(config, new ZeroClock());
        Assert.False(dispatcher.IsSolverPrewarmed);
        Assert.False(dispatcher.IsWorkspaceAllocated);
        Assert.Equal(MechanicsSolveMode.Idle, dispatcher.LastSolveMode);

        dispatcher.PrewarmSolverAsync();
        var task1 = dispatcher.SolverPrewarmTaskForTest;
        Assert.NotNull(task1);

        // 幂等二次调用不得启动重复任务。
        dispatcher.PrewarmSolverAsync();
        var task2 = dispatcher.SolverPrewarmTaskForTest;
        Assert.Same(task1, task2);

        await task1!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.True(dispatcher.IsSolverPrewarmed);
        // 隔离局部工作区绝不污染或提前分配活跃求解器实例状态。
        Assert.False(dispatcher.IsWorkspaceAllocated);
        Assert.Equal(MechanicsSolveMode.Idle, dispatcher.LastSolveMode);
        Assert.Equal(0, dispatcher.GuardFallbackCount);
    }

    [Fact]
    public async Task CombatJitPrewarmerPrewarmsCoreAndRotationAndDeduplicatesBySessionKey()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ae4-jit-prewarm-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            using var prewarmer = new CombatJitPrewarmer();

            prewarmer.PrewarmCoreAsync();
            var coreTask1 = prewarmer.LastCoreWarmupTaskForTest;
            Assert.NotNull(coreTask1);
            prewarmer.PrewarmCoreAsync();
            Assert.Same(coreTask1, prewarmer.LastCoreWarmupTaskForTest);

            await coreTask1!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.True(prewarmer.PreparedCoreMethodCount > 0);

            var identity = new RotationIdentity(new("pkg"), new("warmup-job"));
            var rotation = new StubRotation();
            var uiService = new RotationUiService();
            await using var uiSession = uiService.CreateSession(
                identity,
                rotation.SessionKey,
                Path.Combine(tempDir, "settings"),
                new RotationUi([], [], []),
                new HashSet<string>(StringComparer.Ordinal));
            var loaded = new LoadedRotation("pkg", "pkg.dll", rotation, uiSession, identity, rotation.SessionKey);

            prewarmer.PrewarmRotationAsync(loaded);
            var rotTask1 = prewarmer.LastRotationWarmupTaskForTest;
            Assert.NotNull(rotTask1);
            await rotTask1!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            var countAfterFirst = prewarmer.PreparedRotationMethodCount;
            Assert.True(countAfterFirst > 0);

            // 同 PackageSessionKey 重复触发直接去重，不再新建后台任务。
            prewarmer.PrewarmRotationAsync(loaded);
            Assert.Same(rotTask1, prewarmer.LastRotationWarmupTaskForTest);
            Assert.Equal(countAfterFirst, prewarmer.PreparedRotationMethodCount);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public void BossModRebornReflectionFallbackPrewarmEagerlyBindsDelegatesBeforeCombat()
    {
        var now = new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
        var fakeWs = new FakeWorldState { CurrentTime = now };
        var fakeHints = new FakeAIHints();
        fakeHints.ForbiddenDirections.Add((0f, 0.75f, now.AddSeconds(1.25)));
        FakePrewarmActionManagerEx.SetInstance(new FakePrewarmActionManagerEx(fakeHints, fakeWs));

        try
        {
            var fallback = new BossModRebornReflectionFallback(
                assemblyProvider: () => [typeof(FakePrewarmActionManagerEx).Assembly],
                actionManagerExTypeName: typeof(FakePrewarmActionManagerEx).FullName!,
                filterByBossModAssemblyName: false);

            Assert.False(fallback.IsBound);

            fallback.Prewarm();

            Assert.True(fallback.IsBound);
            var sec = fallback.TryReadForbiddenDirectionsNextActivation(1_000L);
            Assert.NotNull(sec);
            Assert.InRange(sec!.Value, 1.24f, 1.26f);
        }
        finally
        {
            FakePrewarmActionManagerEx.SetInstance(null);
        }
    }

    [Fact]
    public async Task DutyEntryPrewarmServiceTriggersAllSubsystemsOnTerritoryChangedAndUnsubscribesOnDispose()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ae4-duty-entry-prewarm-{Guid.NewGuid():N}");
        var dutiesDir = Path.Combine(tempDir, "duties");
        var cacheDir = Path.Combine(tempDir, "cache");
        Directory.CreateDirectory(dutiesDir);
        File.WriteAllText(Path.Combine(dutiesDir, "manifest.json"), """
            { "schemaVersion": 1, "duties": [] }
            """);

        try
        {
            Action<uint>? territoryChangedHandlers = null;
            uint currentTerritory = 0u;
            var clientState = DispatchProxyStub.Create<IClientState>((method, args) => method.Name switch
            {
                "get_TerritoryType" => currentTerritory,
                "get_IsPvP" => false,
                "add_TerritoryChanged" => AddHandler(ref territoryChangedHandlers, (Action<uint>)args![0]!),
                "remove_TerritoryChanged" => RemoveHandler(ref territoryChangedHandlers, (Action<uint>)args![0]!),
                _ => DispatchProxyStub.Default(method.ReturnType)
            });

            var pluginBin = Path.Combine(tempDir, "bin", "AEAssist4.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(pluginBin)!);
            var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
            {
                "get_AssemblyLocation" => new FileInfo(pluginBin),
                "GetPluginConfigDirectory" => tempDir,
                _ => DispatchProxyStub.Default(method.ReturnType)
            });

            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = dutiesDir;

            var frameworkDispatcher = new FrameworkDispatcher();
            frameworkDispatcher.MarkFrameworkThread();

            var clock = new ZeroClock();
            using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: cacheDir);
            using var solveDispatcher = new MechanicsSolveDispatcher(config, clock);
            using var jitPrewarmer = new CombatJitPrewarmer();
            using var timelineCoordinator = new TimelineSessionCoordinator(
                new EncounterTimelineLoader(pluginInterface),
                pluginInterface,
                new CombatTimelineService(),
                frameworkDispatcher,
                new Clock(),
                jitPrewarmer: jitPrewarmer);

            var service = new DutyEntryPrewarmService(
                clientState,
                config,
                encounterHost,
                solveDispatcher,
                timelineCoordinator,
                jitPrewarmer,
                frameworkDispatcher);

            Assert.NotNull(territoryChangedHandlers);

            // 模拟进入副本区域触发 TerritoryChanged。
            currentTerritory = 1040u;
            territoryChangedHandlers!.Invoke(1040u);

            var solverTask = solveDispatcher.SolverPrewarmTaskForTest;
            var jitTask = jitPrewarmer.LastCoreWarmupTaskForTest;
            var hostTask = encounterHost.ActivePrewarmTaskForTest;

            Assert.NotNull(solverTask);
            Assert.NotNull(jitTask);
            Assert.NotNull(hostTask);

            await Task.WhenAll(solverTask!, jitTask!, hostTask!).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            frameworkDispatcher.OnFrameworkUpdate();

            Assert.True(solveDispatcher.IsSolverPrewarmed);
            Assert.True(jitPrewarmer.PreparedCoreMethodCount > 0);
            Assert.True(encounterHost.IsCatalogLoaded);

            service.Dispose();
            Assert.Null(territoryChangedHandlers);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        static object? AddHandler(ref Action<uint>? target, Action<uint> handler)
        {
            target += handler;
            return null;
        }

        static object? RemoveHandler(ref Action<uint>? target, Action<uint> handler)
        {
            target -= handler;
            return null;
        }
    }
}
