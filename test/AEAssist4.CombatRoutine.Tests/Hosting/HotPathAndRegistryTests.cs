using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 宿主热路径、ABI 联合体、实体索引与框架安全边界的业务回归测试。
[Collection(RuntimePerfCollection.Name)]
[Trait("gate", "perf")]
public sealed class HotPathAndRegistryTests
{
    [Fact]
    public void JobGaugePayloadUnionLayoutIsCompactAndPreservesSemantics()
    {
        var size = Unsafe.SizeOf<JobGaugePayload>();
        // 显式联合体布局下结构体尺寸应控制在 64 字节以内（避免 21 个可空槽位平铺膨胀）。
        Assert.InRange(size, 16, 64);

        var bard = new BardGauge(BardSong.WanderersMinuet, 30_000, 3, 80, BardCoda.Wanderer, BardCoda.Mage, BardCoda.None);
        var payload = new JobGaugePayload(JobGaugeKind.Bard, 1, bard);
        var (kind, schemaVersion, unpackedBard) = payload;
        Assert.Equal(JobGaugeKind.Bard, kind);
        Assert.Equal(1, schemaVersion);
        Assert.Equal(bard, unpackedBard);
        Assert.Null(payload.Warrior);
        Assert.Null(payload.WhiteMage);

        var modified = payload with { SchemaVersion = 2 };
        Assert.Equal(2, modified.SchemaVersion);
        Assert.Equal(bard, modified.Bard);
        Assert.NotEqual(payload, modified);

        var warrior = new JobGaugePayload(JobGaugeKind.Warrior, 1, null) { Warrior = new WarriorGauge(70) };
        var warriorCopy = new JobGaugePayload(JobGaugeKind.Warrior, 1, null) { Warrior = new WarriorGauge(70) };
        Assert.Equal(warrior, warriorCopy);
        Assert.Equal(warrior.GetHashCode(), warriorCopy.GetHashCode());
        Assert.Equal((byte)70, warrior.Warrior?.Beast);
        Assert.Null(warrior.Bard);
    }

    [Fact]
    public void EntityIndexMatchesLinearScanAndSurvivesBufferRotation()
    {
        var source = new EntitySource();
        source.Entities.Add(Entity(10, 100));
        source.Entities.Add(Entity(20, 200));
        source.Entities.Add(Entity(20, 201));
        source.Entities.Add(Entity(0, 999));

        var publisher = new CombatFramePublisher(source, new TargetMemory());
        CombatFrame first = default;
        Assert.True(publisher.TryPublish((in CombatFrame frame) => first = frame));
        Assert.False(first.EntityIndex.IsEmpty);

        // 第二帧切换双缓冲并换一批实体：第一帧的实体索引必须仍指向第一帧的数据。
        source.Entities.Clear();
        source.Entities.Add(Entity(30, 300));
        source.NowMs += 33;
        CombatFrame second = default;
        Assert.True(publisher.TryPublish((in CombatFrame frame) => second = frame));

        Assert.True(FrameQuery.TryFindEntity(first, 10, out var e10));
        Assert.Equal(100u, e10.DataId);
        Assert.True(FrameQuery.TryFindEntity(first, 20, out var e20));
        Assert.Equal(200u, e20.DataId);
        Assert.False(FrameQuery.TryFindEntity(first, 30, out _));
        Assert.False(FrameQuery.TryFindEntity(first, 0, out _));
        Assert.True(TargetSelection.TryFindEntity(first, 20, out var selected));
        Assert.Equal(e20, selected);
        Assert.False(TargetSelection.TryFindEntity(first, 0, out _));
        Assert.Equal(TargetAdmission.Missing, TargetSelection.Admit(second, 20));
        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(second, 30));

        Assert.True(FrameQuery.TryFindEntity(second, 30, out var e30));
        Assert.Equal(300u, e30.DataId);
        Assert.False(FrameQuery.TryFindEntity(second, 10, out _));
    }

    [Fact]
    public void FrameworkDispatcherBoundsReentrantPostsAndBurstPerFrame()
    {
        var dispatcher = new FrameworkDispatcher();
        dispatcher.MarkFrameworkThread();

        // 重入自投递不应在同一帧死循环：本帧只跑进入时那 1 条，重入的新项留到下一帧。
        var reentrantRuns = 0;
        void Reentrant()
        {
            reentrantRuns++;
            if (reentrantRuns < 5)
                dispatcher.Post(Reentrant);
        }

        dispatcher.Post(Reentrant);
        dispatcher.OnFrameworkUpdate();
        Assert.Equal(1, reentrantRuns);

        dispatcher.OnFrameworkUpdate();
        Assert.Equal(2, reentrantRuns);

        // 洪峰上限截断：一次入队 200 条，单帧至多执行 128 条，其余下一帧继续。
        var burstDispatcher = new FrameworkDispatcher();
        burstDispatcher.MarkFrameworkThread();
        var burstCount = 0;
        for (var i = 0; i < 200; i++)
            burstDispatcher.Post(() => burstCount++);

        burstDispatcher.OnFrameworkUpdate();
        Assert.Equal(128, burstCount);

        burstDispatcher.OnFrameworkUpdate();
        Assert.Equal(200, burstCount);
    }

    [Fact]
    public void PackageInvocationRegistryGenericInvokeAllocatesZeroBytes()
    {
        var registry = new PackageInvocationRegistry();
        var session = PackageSessionKey.Create("zero-alloc-test");
        registry.RegisterSession(session, static () => { });
        Func<int, int> handler = static x => x + 1;
        var callbackId = registry.Register(session, PackageCallbackKind.Resolve, handler);

        Func<Delegate, int, int> invoker = static (cb, v) => ((Func<int, int>)cb)(v);
        for (var i = 0; i < 32; i++)
        {
            var warmup = registry.Invoke(callbackId, session, PackageCallbackKind.Resolve, in i, invoker);
            Assert.True(warmup.Succeeded);
            Assert.Equal(i + 1, warmup.Value);
        }

        var maxAllocated = 0L;
        for (var round = 0; round < 8; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 200; i++)
            {
                var res = registry.Invoke(callbackId, session, PackageCallbackKind.Resolve, in i, invoker);
                if (!res.Succeeded)
                    throw new InvalidOperationException("Unexpected failure.");
            }
            maxAllocated = Math.Max(maxAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, maxAllocated);
        registry.Close(session);
        Assert.Equal(0, registry.SessionCount);
    }

    [Fact]
    public void LocalizationServiceFallsBackGracefullyOnMalformedFormat()
    {
        var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) =>
            method.Name == "get_UiLanguage" ? "en" : DispatchProxyStub.Default(method.ReturnType));
        var host = DispatchProxyStub.Create<IDalamudHost>((method, _) =>
            method.Name == "get_PluginInterface" ? pluginInterface : DispatchProxyStub.Default(method.ReturnType));
        var dispatcher = new FrameworkDispatcher();
        dispatcher.MarkFrameworkThread();

        using var loc = new LocalizationService(host, dispatcher, new FakeClock());
        // 未命中的 key 本身带有非法格式花括号作为模板：不应抛 FormatException，应退回原文。
        var brokenTemplate = "broken {0 template {not-a-number}";
        var translated = loc.Translate(brokenTemplate, 42);
        Assert.Equal(brokenTemplate, translated);
    }

    [Fact]
    public void HotkeyFormatterAndCaptureAllocateZeroBytesOnCacheHits()
    {
        var chord = new HotkeyChord(0x42, Control: true, Shift: true);
        var formatted = HotkeyFormatter.Format(chord);
        var described = HotkeyFormatter.Describe(chord);
        Assert.Equal("C+S+B", formatted);
        Assert.Equal("Ctrl+Shift+B", described);
        Assert.Same(formatted, HotkeyFormatter.Format(chord));
        Assert.Same(described, HotkeyFormatter.Describe(chord));

        var capture = new HotkeyCapture();
        var keys = new HashSet<int> { 0x42 };
        capture.Observe(keys);

        var minAllocated = long.MaxValue;
        for (var round = 0; round < 8; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 200; i++)
                capture.Observe(keys);
            minAllocated = Math.Min(minAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, minAllocated);
    }

    [Fact]
    public void SchedulerDiagnosticsFormatsLazilyWithZeroHotPathAllocation()
    {
        var diagnostics = new SchedulerDiagnostics(enabled: true);
        diagnostics.RecordResolver("r1", ResolverOutcome.StopForFrame);
        diagnostics.RecordPlanRequest("burst", PlanRequestResult.Busy);
        diagnostics.RecordSubmitted(1, 42);
        diagnostics.RecordAttemptState(ActionAttemptState.Confirmed, 42);
        diagnostics.RecordSubmitError(ErrorCode.WindowUnavailable, "fire", "hotkey");
        diagnostics.RecordExternalAction(123);

        var minAllocated = long.MaxValue;
        for (var round = 0; round < 8; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 200; i++)
            {
                diagnostics.RecordResolver("r1", ResolverOutcome.StopForFrame);
                diagnostics.RecordPlanRequest("burst", PlanRequestResult.Busy);
                diagnostics.RecordSubmitted(1, 42);
                diagnostics.RecordAttemptState(ActionAttemptState.Confirmed, 42);
            }
            minAllocated = Math.Min(minAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, minAllocated);
        Assert.Equal(128, diagnostics.Diagnostics.Count);
        Assert.Equal("Resolver:r1:StopForFrame", diagnostics.Diagnostics[^4]);
        Assert.Equal("Plan:burst:Busy", diagnostics.Diagnostics[^3]);
        Assert.Equal("Submitted:1:42", diagnostics.Diagnostics[^2]);
        Assert.Equal("Confirmed:42", diagnostics.Diagnostics[^1]);

        var fresh = new SchedulerDiagnostics(enabled: true);
        fresh.RecordSubmitError(ErrorCode.WindowUnavailable, "fire", "hotkey");
        fresh.RecordExternalAction(123);
        Assert.Equal(["Error:WindowUnavailable:fire:hotkey", "External:123"], fresh.Diagnostics);
    }

    private static EntitySnapshot Entity(ulong objectId, uint dataId) =>
        new(objectId, dataId, CombatEntityCategory.Hostile, System.Numerics.Vector3.Zero, 1f, 0f,
            false, false, null, null, true, true, false, true, 100, 100, 0, 0, null);

    private sealed class FakeClock : IClock
    {
        public long ElapsedMs => 10_000;
        public long ElapsedMicroseconds => 10_000_000;
    }

    private sealed class EntitySource : ICombatFrameSnapshotSource
    {
        public readonly List<EntitySnapshot> Entities = [];
        public long NowMs = 100;

        public long MonotonicTimeMs => NowMs;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);
        public PlayerSnapshot? ReadPlayer() => new(1, JobId.Bard, 100, System.Numerics.Vector3.Zero, 0, 100, 100, 100, 100);

        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
        {
            count = Entities.Count;
            for (var i = 0; i < Math.Min(count, destination.Length); i++)
                destination[i] = Entities[i];
            return true;
        }

        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return true; }
        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss) { loss = new(EventLossKind.Complete, null); return 0; }
    }
}
