using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// <see cref="EncounterHost"/> 与 <see cref="EncounterPerceptionPipeline"/> 进本异步预热、
/// 代次取消/ALC 清理、未编译完成开怪回退与 64 槽扩展事件环形缓冲补放回归测试。
/// </summary>
public sealed class EncounterHostPrewarmTests
{
    private sealed class ZeroClock : AEAssist4.Mechanics.IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private static string CreateTempDirectory(string prefix)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{prefix}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore transient file locks on Windows after ALC unload.
        }
    }

    private static void CreateSyntheticDutiesRoot(string packRoot)
    {
        var globalDutiesDir = Path.Combine(packRoot, "global", "duties");
        Directory.CreateDirectory(globalDutiesDir);

        File.WriteAllText(Path.Combine(globalDutiesDir, "manifest.json"), """
            {
              "schemaVersion": 1,
              "dataVersion": "1.0.0",
              "dutiesFile": "global/duties/metadata.json",
              "entries": [
                {
                  "dutyKey": "prewarm_alpha",
                  "territoryId": 99001,
                  "contentFinderConditionId": 0,
                  "hasCustomScript": true,
                  "scriptDirectory": null
                },
                {
                  "dutyKey": "prewarm_beta",
                  "territoryId": 99002,
                  "contentFinderConditionId": 0,
                  "hasCustomScript": true,
                  "scriptDirectory": null
                }
              ]
            }
            """);

        File.WriteAllText(Path.Combine(globalDutiesDir, "metadata.json"), """
            {
              "schemaVersion": 1,
              "duties": [
                {
                  "dutyKey": "prewarm_alpha",
                  "territoryId": 99001,
                  "name": "prewarm_alpha",
                  "defaultArena": {
                    "shape": 2,
                    "centerX": 100,
                    "centerZ": 100,
                    "halfWidthOrRadius": 18,
                    "halfLength": 18,
                    "rotationRad": 0,
                    "edgeInsetYalms": 0.5
                  }
                },
                {
                  "dutyKey": "prewarm_beta",
                  "territoryId": 99002,
                  "name": "prewarm_beta",
                  "defaultArena": {
                    "shape": 2,
                    "centerX": 200,
                    "centerZ": 200,
                    "halfWidthOrRadius": 22,
                    "halfLength": 22,
                    "rotationRad": 0,
                    "edgeInsetYalms": 0.5
                  }
                }
              ]
            }
            """);

        WriteSyntheticDutyScript(packRoot, "prewarm_alpha", 99001u, "PrewarmAlphaModule");
        WriteSyntheticDutyScript(packRoot, "prewarm_beta", 99002u, "PrewarmBetaModule");
    }

    private static void WriteSyntheticDutyScript(
        string packRoot,
        string dutyKey,
        uint territoryId,
        string className)
    {
        var scriptsDir = Path.Combine(packRoot, "duties", dutyKey, "scripts");
        Directory.CreateDirectory(scriptsDir);

        File.WriteAllText(Path.Combine(scriptsDir, $"{className}.cs"), $$"""
            using System.Collections.Generic;
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace SyntheticPrewarmDuties;

            public sealed class {{className}} : EcsEncounterModule
            {
                private sealed class EventRecorderComponent(EncounterModule owner) : EncounterComponent(owner)
                {
                    private readonly List<uint> _receivedLogIds = new();
                    private readonly List<ushort> _receivedTimelines = new();

                    public override void OnSystemLogMessage(uint messageId, uint param1, uint param2, uint param3, float nowSec)
                    {
                        _receivedLogIds.Add(messageId);
                    }

                    public override void OnActorPlayActionTimelineSync(in EncounterActor actor, ushort timelineId, float nowSec)
                    {
                        _receivedTimelines.Add(timelineId);
                    }

                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        // 将已收到的补放计数和首尾编号映射进圆形场地中心与半径，便于黑盒断言。
                        var count = _receivedLogIds.Count;
                        var firstId = count > 0 ? _receivedLogIds[0] : 0u;
                        var lastId = count > 0 ? _receivedLogIds[count - 1] : 0u;
                        var timelineCount = _receivedTimelines.Count;
                        var markerSpec = new ArenaBoundsSpec
                        {
                            Shape = ArenaShape.Circle,
                            CenterXZ = new Vector2(count, lastId),
                            HalfWidthOrRadius = firstId + 1000f + timelineCount * 0.01f
                        };
                        sink.SetArenaBounds(in markerSpec);
                    }
                }

                public override string DutyKey => "{{dutyKey}}";
                public override uint TerritoryId => {{territoryId}}u;

                public {{className}}()
                    : base(new ArenaBoundsSpec { Shape = ArenaShape.Rect, CenterXZ = new Vector2(100f, 100f), HalfWidthOrRadius = 18f, HalfLength = 18f })
                {
                    ActivatePersistentComponent(new EventRecorderComponent(this));
                }

                protected override void BuildBlueprint(DutyEcsBuilder builder) { }

                protected override void OnInitializeComponents()
                {
                    base.OnInitializeComponents();
                    ActivatePersistentComponent(new EventRecorderComponent(this));
                }
            }
            """);
    }

    private static CombatFrame MakeFrame(
        long sampledAtMs,
        ulong sessionId,
        uint territoryId,
        bool inCombat = true,
        bool isBetweenAreas = false,
        Vector3? playerPos = null) => new()
    {
        Header = new CombatFrameHeader
        {
            SampledAtMs = sampledAtMs,
            RuntimeSessionId = sessionId
        },
        Encounter = new EncounterSnapshot
        {
            TerritoryId = territoryId,
            IsBetweenAreas = isBetweenAreas
        },
        Player = new PlayerSnapshot
        {
            ObjectId = 1UL,
            PositionYalms = playerPos ?? new Vector3(100f, 0f, 100f),
            InCombat = inCombat
        }
    };

    [Fact]
    public async Task PrewarmTerritoryAsyncLoadsCatalogAndCompilesOffThreadViaFrameworkDispatcher()
    {
        var tempDir = CreateTempDirectory("eh_prewarm_async");
        var dutiesRoot = Path.Combine(tempDir, "duties");
        var cacheDir = Path.Combine(tempDir, "cache");
        CreateSyntheticDutiesRoot(dutiesRoot);

        try
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = dutiesRoot;

            var dispatcher = new FrameworkDispatcher();
            dispatcher.MarkFrameworkThread();

            using var host = new EncounterHost(config, computeClock: new ZeroClock(), scriptCacheDirectoryOverride: cacheDir, frameworkDispatcher: dispatcher);
            Assert.False(host.IsCatalogLoaded);

            host.PrewarmTerritoryAsync(99001u);
            var task = host.ActivePrewarmTaskForTest;
            Assert.NotNull(task);
            await task!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            // 后台任务完成后通过框架线程派发器原子提交。
            dispatcher.OnFrameworkUpdate();

            var info = host.GetDebugInfo();
            Assert.True(host.IsCatalogLoaded);
            Assert.Equal("prewarm_alpha", host.ActiveDutyKey);
            Assert.True(host.IsCustomScriptActive, $"state={info.ScriptState}, err={info.ScriptErrorSummary}");
            Assert.Equal(EncounterScriptState.Loaded, info.ScriptState);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    [Fact]
    public async Task TerritorySwitchMidPrewarmCancelsStaleGenerationAndLoadsOnlyLatestDuty()
    {
        var tempDir = CreateTempDirectory("eh_prewarm_cancel");
        var dutiesRoot = Path.Combine(tempDir, "duties");
        var cacheDir = Path.Combine(tempDir, "cache");
        CreateSyntheticDutiesRoot(dutiesRoot);

        try
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = dutiesRoot;

            var dispatcher = new FrameworkDispatcher();
            dispatcher.MarkFrameworkThread();

            using var host = new EncounterHost(config, computeClock: new ZeroClock(), scriptCacheDirectoryOverride: cacheDir, frameworkDispatcher: dispatcher);
            host.EnsureCatalogLoaded();

            // 连续快速切图 99001 -> 99002，旧代次应被取消/丢弃，仅最新目标生效。
            host.PrewarmTerritoryAsync(99001u);
            var firstTask = host.ActivePrewarmTaskForTest;
            host.PrewarmTerritoryAsync(99002u);
            var secondTask = host.ActivePrewarmTaskForTest;

            if (firstTask is not null)
                await firstTask.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.NotNull(secondTask);
            await secondTask!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            dispatcher.OnFrameworkUpdate();

            Assert.Equal("prewarm_beta", host.ActiveDutyKey);
            Assert.True(host.IsCustomScriptActive);
            Assert.Equal("PrewarmBetaModule", host.GetDebugInfo().HasScript ? host.ActiveDutyKey == "prewarm_beta" ? "PrewarmBetaModule" : host.ActiveModuleName : null);

            // 验证实际运行的模块确实是 Beta 而非 Alpha。
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(1.0f);
            var frame = MakeFrame(1_000L, 10UL, 99002u);
            Assert.True(host.EvaluateFrame(in frame, 1.0f, 10L, sink));
            Assert.Equal("PrewarmBetaModule", host.ActiveModuleName);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    [Fact]
    public async Task PullBeforeCompileReadyEmitsDefaultArenaAndReplaysBufferedRingEventsOnHotSwap()
    {
        var tempDir = CreateTempDirectory("eh_prewarm_replay");
        var dutiesRoot = Path.Combine(tempDir, "duties");
        var cacheDir = Path.Combine(tempDir, "cache");
        CreateSyntheticDutiesRoot(dutiesRoot);

        try
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = dutiesRoot;

            var dispatcher = new FrameworkDispatcher();
            dispatcher.MarkFrameworkThread();

            using var host = new EncounterHost(config, computeClock: new ZeroClock(), scriptCacheDirectoryOverride: cacheDir, frameworkDispatcher: dispatcher);
            host.EnsureCatalogLoaded();

            // 发起异步编译后立即开怪（尚未 Flush FrameworkDispatcher，脚本未激活）。
            host.PrewarmTerritoryAsync(99001u);

            var sinkBeforeReady = new EncounterMechanicSink();
            sinkBeforeReady.BeginFrame(10.0f);
            var f1 = MakeFrame(10_000L, 42UL, 99001u, inCombat: true);
            var scriptRan = host.EvaluateFrame(in f1, 10.0f, 42L, sinkBeforeReady);
            if (!scriptRan)
            {
                // 未就绪时零阻塞回退并同步下发 metadata DefaultArena（Rect 100,100）。
                Assert.True(sinkBeforeReady.HasArenaBounds);
                Assert.Equal(ArenaBoundsKind.Rect, sinkBeforeReady.ArenaBounds.Kind);
                Assert.Equal(new Vector2(100f, 100f), sinkBeforeReady.ArenaBounds.Center);
            }

            // 在脚本未激活窗口推入 70 条 SystemLogMessage（超出 64 槽上限）+ 1 条 ActionTimelineSync。
            // 为保证确定性覆盖环形缓冲边界，这里不驱动 dispatcher，先在未激活状态下直接推事件。
            using var host2 = new EncounterHost(config, computeClock: new ZeroClock(), scriptCacheDirectoryOverride: cacheDir, frameworkDispatcher: dispatcher);
            host2.EnsureCatalogLoaded();
            host2.PrewarmTerritoryAsync(99001u);
            var prewarmTask2 = host2.ActivePrewarmTaskForTest;
            Assert.NotNull(prewarmTask2);

            // 在首次 EvaluateFrame 激活模块之前推送 69 条 SystemLogMessage（id=1..69）+ 1 条 TimelineSync（总计 70 条 -> 保留后 64 条：log 7..69 共 63 条 + 1 条 timelineSync）。
            for (uint id = 1u; id <= 69u; id++)
            {
                var ev = new ExtendedCombatEvent
                {
                    Kind = ExtendedCombatEventKind.SystemLogMessage,
                    ActionId = id,
                    Param1 = id
                };
                host2.DispatchExtendedNativeEvent(in ev, 10.0f, out _);
            }
            host2.DispatchActorPlayActionTimelineSync(actorObjectId: 500UL, timelineId: 777, nowSec: 10.1f);
            Assert.Equal(64, host2.BufferedPrewarmEventCount);

            await prewarmTask2!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            dispatcher.OnFrameworkUpdate();

            var sinkAfterReady = new EncounterMechanicSink();
            sinkAfterReady.BeginFrame(10.5f);
            var f2 = MakeFrame(10_500L, 99UL, 99001u, inCombat: true);
            Assert.True(host2.EvaluateFrame(in f2, 10.5f, 99L, sinkAfterReady));
            Assert.Equal(0, host2.BufferedPrewarmEventCount);

            // 模块通过圆形标记编码：(count=63, lastId=69), radius = firstId(7) + 1000 + 1*0.01。
            Assert.Equal(ArenaBoundsKind.Circle, sinkAfterReady.ArenaBounds.Kind);
            Assert.Equal(63f, sinkAfterReady.ArenaBounds.Center.X);
            Assert.Equal(69f, sinkAfterReady.ArenaBounds.Center.Y);
            Assert.InRange(sinkAfterReady.ArenaBounds.Param1, 1007.005f, 1007.015f);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    [Fact]
    public async Task EncounterPerceptionPipelineTriggersEncounterHostPrewarmDuringBetweenAreas()
    {
        var tempDir = CreateTempDirectory("eh_pipeline_between_areas");
        var dutiesRoot = Path.Combine(tempDir, "duties");
        var cacheDir = Path.Combine(tempDir, "cache");
        CreateSyntheticDutiesRoot(dutiesRoot);

        try
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = dutiesRoot;

            var dispatcher = new FrameworkDispatcher();
            dispatcher.MarkFrameworkThread();

            using var host = new EncounterHost(config, computeClock: new ZeroClock(), scriptCacheDirectoryOverride: cacheDir, frameworkDispatcher: dispatcher);
            var pipeline = new EncounterPerceptionPipeline(
                config,
                host,
                new AutoHazardSensor(data: new MockMemApiData()));

            // 读图期间 IsBetweenAreas == true：管线会早退（IsFrameExecutable == false），但必须已触发异步预热。
            var loadingFrame = MakeFrame(500L, 1UL, 99001u, inCombat: false, isBetweenAreas: true, playerPos: null);
            pipeline.OnPreTargetFrame(in loadingFrame, isCombatPaused: false, isCombatStopped: false);

            Assert.False(pipeline.LastSnapshot.IsFrameExecutable);
            var prewarmTask = host.ActivePrewarmTaskForTest;
            Assert.NotNull(prewarmTask);
            await prewarmTask!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            dispatcher.OnFrameworkUpdate();

            Assert.True(host.IsCatalogLoaded);
            Assert.True(host.IsCustomScriptActive);
            Assert.Equal("prewarm_alpha", host.ActiveDutyKey);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    [Fact]
    public async Task DisposeDuringInFlightPrewarmDoesNotThrowOrLeak()
    {
        var tempDir = CreateTempDirectory("eh_prewarm_dispose");
        var dutiesRoot = Path.Combine(tempDir, "duties");
        var cacheDir = Path.Combine(tempDir, "cache");
        CreateSyntheticDutiesRoot(dutiesRoot);

        try
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = dutiesRoot;

            var dispatcher = new FrameworkDispatcher();
            dispatcher.MarkFrameworkThread();

            var host = new EncounterHost(config, computeClock: new ZeroClock(), scriptCacheDirectoryOverride: cacheDir, frameworkDispatcher: dispatcher);
            host.PrewarmTerritoryAsync(99001u);
            var task = host.ActivePrewarmTaskForTest;
            host.Dispose();

            if (task is not null)
                await task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            dispatcher.OnFrameworkUpdate();
            Assert.False(host.IsCustomScriptActive);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    [Fact]
    public void DutyDataBundlePureLoadAndApplyPreloadedAssetsPublishesDataBeforeLoadedFlag()
    {
        var tempDir = CreateTempDirectory("eh_bundle_preload");
        try
        {
            var strategiesPath = Path.Combine(tempDir, "strategies.json");
            var waymarksPath = Path.Combine(tempDir, "waymarks.json");
            File.WriteAllText(strategiesPath, """
                {
                  "schemaVersion": 1,
                  "strategies": [
                    {
                      "strategyId": "strat_alpha",
                      "dutyKey": "prewarm_alpha",
                      "displayName": "Alpha"
                    }
                  ]
                }
                """);
            File.WriteAllText(waymarksPath, """
                {
                  "schemaVersion": 1,
                  "dutyKey": "prewarm_alpha",
                  "presets": []
                }
                """);

            var metadata = new DutyMetadataEntry { DutyKey = "prewarm_alpha", TerritoryId = 99001u, Name = "prewarm_alpha" };
            var bundle = new DutyDataBundle("prewarm_alpha", metadata, strategiesPath, waymarksPath, hasCustomScript: true);
            Assert.False(bundle.IsStrategiesLoaded);
            Assert.False(bundle.IsWaymarksLoaded);

            // 后台纯静态解析不触碰共享 bundle 实例状态。
            var loadedStrategies = DutyDataBundle.LoadStrategiesFromFile(bundle.DutyKey, bundle.StrategiesPath);
            var loadedWaymarks = DutyDataBundle.LoadWaymarksFromFile(bundle.DutyKey, bundle.WaymarksPath);
            Assert.False(bundle.IsStrategiesLoaded);
            Assert.False(bundle.IsWaymarksLoaded);
            Assert.Single(loadedStrategies.Profiles);
            Assert.NotNull(loadedWaymarks);

            // 主线程提交后立即暴露完整已加载值。
            bundle.ApplyPreloadedAssets(loadedStrategies, loadedWaymarks);
            Assert.True(bundle.IsStrategiesLoaded);
            Assert.True(bundle.IsWaymarksLoaded);
            Assert.Single(bundle.Strategies.Profiles);
            Assert.Equal("strat_alpha", bundle.Strategies.Profiles[0].StrategyId);
            Assert.NotNull(bundle.Waymarks);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }
}
