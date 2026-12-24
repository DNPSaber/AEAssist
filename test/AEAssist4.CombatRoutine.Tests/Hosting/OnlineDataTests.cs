using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 验证在线载荷替换、条件请求和离线恢复都使用最近一次有效的版本。
public sealed class OnlineDataTests
{
    private static CancellationToken TestCancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RestoredCacheSuppliesTheEtagAndTheNextUpdateReplacesTheSet()
    {
        using var directory = new TemporaryDirectory();
        await using var resource = Resource(directory);
        using var initial = Client(request =>
        {
            Assert.Empty(request.Headers.IfNoneMatch);
            return Reply(HttpStatusCode.OK, "[100,200,200]", "W/\"first\"");
        });

        Assert.Null(resource.Current);
        Assert.True(await resource.RefreshAsync(initial, TestCancellation));
        var downloadedAt = Assert.IsType<DateTimeOffset>(resource.Snapshot.DownloadedAtUtc);
        Assert.Equal(downloadedAt, resource.Snapshot.CheckedAtUtc);

        await using var restored = Resource(directory);
        await restored.RestoreAsync(TestCancellation);
        var cached = Assert.IsType<ImmutableHashSet<uint>>(restored.Current);
        Assert.True(cached.SetEquals([100u, 200u]));
        Assert.Equal(downloadedAt, restored.Snapshot.DownloadedAtUtc);
        Assert.Null(restored.Snapshot.CheckedAtUtc);
        using var unchanged = Client(request =>
        {
            Assert.Equal("W/\"first\"", Assert.Single(request.Headers.IfNoneMatch).ToString());
            return new(HttpStatusCode.NotModified);
        });
        Assert.False(await restored.RefreshAsync(unchanged, TestCancellation));
        Assert.Same(cached, restored.Current);
        Assert.Equal(downloadedAt, restored.Snapshot.DownloadedAtUtc);
        Assert.NotNull(restored.Snapshot.CheckedAtUtc);
        Assert.False(restored.Snapshot.IsRefreshing);

        using var updated = Client(_ => Reply(HttpStatusCode.OK, "[200,300]", "\"second\""));
        Assert.True(await restored.RefreshAsync(updated, TestCancellation));
        Assert.True(restored.Current!.SetEquals([200u, 300u]));
        Assert.Contains(100u, cached);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", typeof(HttpRequestException))]
    [InlineData(HttpStatusCode.OK, "[", typeof(JsonException))]
    [InlineData(HttpStatusCode.OK, "[]", typeof(InvalidDataException))]
    [InlineData(HttpStatusCode.OK, "[100,0]", typeof(InvalidDataException))]
    public async Task FailedDownloadPreservesTheLiveAndCachedSnapshot(HttpStatusCode status, string body, Type failure)
    {
        using var directory = new TemporaryDirectory();
        await using var resource = Resource(directory);
        using var initial = Client(_ => Reply(HttpStatusCode.OK, "[100]", "\"first\""));
        Assert.True(await resource.RefreshAsync(initial, TestCancellation));
        var current = resource.Current;
        using var invalid = Client(_ => Reply(status, body, "\"bad\""));

        await Assert.ThrowsAsync(failure, () => resource.RefreshAsync(invalid, TestCancellation).AsTask());

        Assert.Same(current, resource.Current);
        Assert.NotEmpty(resource.Snapshot.Failure!);
        Assert.False(resource.Snapshot.IsRefreshing);
        Assert.NotNull(resource.Snapshot.CheckedAtUtc);
        await using var restored = Resource(directory);
        await restored.RestoreAsync(TestCancellation);
        Assert.Equal(100u, Assert.Single(restored.Current!));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("invalid")]
    public async Task InvalidCacheTagPreservesTheDataButRequestsAFreshCopy(string tag)
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "AoeActions.json"),
            $$$"""{"formatVersion":1,"revision":1,"payload":{"data":[100],"eTag":"{{{tag}}}"}}""", TestCancellation);
        await using var resource = Resource(directory);
        await resource.RestoreAsync(TestCancellation);
        Assert.Equal(100u, Assert.Single(resource.Current!));
        using var client = Client(request =>
        {
            Assert.Empty(request.Headers.IfNoneMatch);
            return Reply(HttpStatusCode.OK, "[200]", "\"second\"");
        });
        Assert.True(await resource.RefreshAsync(client, TestCancellation));
        Assert.Equal(200u, Assert.Single(resource.Current!));
    }

    [Fact]
    public async Task CacheSavedBeforeDownloadTimestampsStillProvidesActions()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "AoeActions.json"),
            """{"formatVersion":1,"revision":1,"payload":{"data":[100],"eTag":null}}""", TestCancellation);
        await using var restored = Resource(directory);

        await restored.RestoreAsync(TestCancellation);

        Assert.Equal(100u, Assert.Single(restored.Current!));
        Assert.Null(restored.Snapshot.DownloadedAtUtc);
    }

    [Theory]
    [InlineData("[\"\"]")]
    [InlineData("[null]")]
    [InlineData("[\"vfx/../eff/share\"]")]
    public async Task InvalidDamageMarkerUpdateLeavesTheLastUsablePrefixes(string invalid)
    {
        using var directory = new TemporaryDirectory();
        var url = new Uri("https://data.invalid/MultiHitSharedVfx.json");
        var cache = Path.Combine(directory.Path, "MultiHitSharedVfx.json");
        await using var resource = new OnlineJsonResource<ImmutableHashSet<string>>(url, cache, OnlineDataCenter.IsValidVfxList);
        using var initial = Client(_ => Reply(HttpStatusCode.OK, "[\"vfx/lockon/eff/com_share4a1\"]", "\"first\""));
        Assert.True(await resource.RefreshAsync(initial, TestCancellation));
        using var update = Client(_ => Reply(HttpStatusCode.OK, invalid, "\"bad\""));
        await Assert.ThrowsAsync<InvalidDataException>(() => resource.RefreshAsync(update, TestCancellation).AsTask());
        await using var restored = new OnlineJsonResource<ImmutableHashSet<string>>(url, cache, OnlineDataCenter.IsValidVfxList);
        await restored.RestoreAsync(TestCancellation);

        Assert.Equal("vfx/lockon/eff/com_share4a1", Assert.Single(resource.Current!));
        Assert.True(resource.Current!.SetEquals(restored.Current!));
    }

    [Fact]
    public void AsciiByteSpanVfxClassificationMatchesCaseInsensitivelyWithZeroHeapAllocation()
    {
        var multiHit = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/com_share4a1"]);
        var shared = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/com_share"]);
        var spread = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/x6r9_loc01_t0a1"]);
        var tankBuster = OnlineDataCenter.CompileVfxPrefixes(["vfx/lockon/eff/tank_lockon"]);

        Assert.Equal(DamageMarkerKind.MultiHitStack,
            OnlineDataCenter.ClassifyDamageVfx("VFX/LockOn/Eff/com_share4a1_t0.avfx"u8, multiHit, shared, spread, tankBuster));
        Assert.Equal(DamageMarkerKind.TankBuster,
            OnlineDataCenter.ClassifyDamageVfx("vfx/lockon/eff/TANK_LOCKON01.avfx"u8, multiHit, shared, spread, tankBuster));
        Assert.Equal(DamageMarkerKind.Spread,
            OnlineDataCenter.ClassifyDamageVfx("vfx/lockon/eff/x6r9_loc01_t0a1.avfx"u8, multiHit, shared, spread, tankBuster));
        Assert.Equal(DamageMarkerKind.Stack,
            OnlineDataCenter.ClassifyDamageVfx("vfx/lockon/eff/com_share2i.avfx"u8, multiHit, shared, spread, tankBuster));
        Assert.Equal(DamageMarkerKind.None,
            OnlineDataCenter.ClassifyDamageVfx("vfx/common/eff/footstep.avfx"u8, multiHit, shared, spread, tankBuster));
    }

    [Fact]
    public async Task NoCastingStatusTableDownloadsCachesRestoresAndParsesStructuredAndLegacyFormats()
    {
        using var directory = new TemporaryDirectory();
        await using var resource = NoCastingResource(directory);
        const string structuredPayload = """
            {
              "fullDuration": [639, 960],
              "onExpire": [
                3793,
                { "id": 3802, "leadMs": 1200, "note": "Vanguard Acceleration Bomb" }
              ]
            }
            """;

        using var initial = Client(request =>
        {
            Assert.Empty(request.Headers.IfNoneMatch);
            return Reply(HttpStatusCode.OK, structuredPayload, "\"v2-first\"");
        });

        Assert.Null(resource.Current);
        Assert.True(await resource.RefreshAsync(initial, TestCancellation));
        var table = Assert.IsType<NoCastingStatusTable>(resource.Current);
        Assert.Equal(4, table.Count);
        Assert.True(table.TryGetRule(639, out var pyretic));
        Assert.Equal(NoCastingStopMode.FullDuration, pyretic.Mode);
        Assert.Equal(0, pyretic.EffectiveLeadMs);
        Assert.True(table.TryGetRule(3793, out var accelDefault));
        Assert.Equal(NoCastingStopMode.OnExpire, accelDefault.Mode);
        Assert.Equal(NoCastingStatusRule.DefaultOnExpireLeadMs, accelDefault.EffectiveLeadMs);
        Assert.True(table.TryGetRule(3802, out var accelCustom));
        Assert.Equal(NoCastingStopMode.OnExpire, accelCustom.Mode);
        Assert.Equal(1200, accelCustom.EffectiveLeadMs);

        await using var restored = NoCastingResource(directory);
        await restored.RestoreAsync(TestCancellation);
        var cached = Assert.IsType<NoCastingStatusTable>(restored.Current);
        Assert.Equal(4, cached.Count);
        Assert.True(cached.TryGetRule(3802, out var cachedCustom));
        Assert.Equal(1200, cachedCustom.EffectiveLeadMs);

        using var unchanged = Client(request =>
        {
            Assert.Equal("\"v2-first\"", Assert.Single(request.Headers.IfNoneMatch).ToString());
            return new(HttpStatusCode.NotModified);
        });
        Assert.False(await restored.RefreshAsync(unchanged, TestCancellation));
        Assert.Same(cached, restored.Current);

        const string legacyAndMixedPayload = """
            [
              639,
              { "id": 3793, "mode": "onExpire", "leadMs": 1800 }
            ]
            """;
        using var updated = Client(_ => Reply(HttpStatusCode.OK, legacyAndMixedPayload, "\"v2-second\""));
        Assert.True(await restored.RefreshAsync(updated, TestCancellation));
        Assert.True(restored.Current!.TryGetRule(639, out var restoredPyretic));
        Assert.Equal(NoCastingStopMode.FullDuration, restoredPyretic.Mode);
        Assert.True(restored.Current.TryGetRule(3793, out var restoredAccel));
        Assert.Equal(NoCastingStopMode.OnExpire, restoredAccel.Mode);
        Assert.Equal(1800, restoredAccel.EffectiveLeadMs);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"fullDuration":[]}""")]
    [InlineData("""{"fullDuration":[0]}""")]
    [InlineData("""{"onExpire":[{"id":3793,"leadMs":-1}]}""")]
    [InlineData("""{"onExpire":[{"id":3793,"leadMs":10001}]}""")]
    [InlineData("""{"fullDuration":[3793],"onExpire":[3793]}""")]
    [InlineData("""{"unknownKey":[639]}""")]
    [InlineData("""{"fullDuration":[{"id":639,"leadMs":500}]}""")]
    [InlineData("""{"onExpire":[{"id":3793,"unknown":1}]}""")]
    public async Task InvalidNoCastingStatusTablePayloadIsRejectedAndPreservesCache(string invalidPayload)
    {
        using var directory = new TemporaryDirectory();
        await using var resource = NoCastingResource(directory);
        using var initial = Client(_ => Reply(HttpStatusCode.OK, """{"fullDuration":[639],"onExpire":[3793]}""", "\"first\""));
        Assert.True(await resource.RefreshAsync(initial, TestCancellation));
        var previous = resource.Current;

        using var invalid = Client(_ => Reply(HttpStatusCode.OK, invalidPayload, "\"bad\""));
        await Assert.ThrowsAnyAsync<Exception>(async () => await resource.RefreshAsync(invalid, TestCancellation));

        Assert.Same(previous, resource.Current);
    }

    [Fact]
    public async Task StaleVersion1NoCastingCacheIsIgnoredAndDoesNotSendLegacyEtag()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, OnlineDataCenter.NoCastingStatusFile),
            """{"formatVersion":1,"revision":1,"payload":{"data":[639,3793],"eTag":"\"old-repo-etag\""}}""",
            TestCancellation);

        await using var resource = NoCastingResource(directory);
        await resource.RestoreAsync(TestCancellation);
        Assert.Null(resource.Current);

        using var client = Client(request =>
        {
            Assert.Empty(request.Headers.IfNoneMatch);
            return Reply(HttpStatusCode.OK, """{"fullDuration":[639],"onExpire":[3793]}""", "\"new-repo\"");
        });
        Assert.True(await resource.RefreshAsync(client, TestCancellation));
        Assert.NotNull(resource.Current);
        Assert.Equal(2, resource.Current.Count);
    }

    [Fact]
    public void OnlineDataCenterNoCastingStatusHasNoBuiltinFallbackBeforeSyncOrCache()
    {
        using var directory = new TemporaryDirectory();
        using var pluginInterface = new MockPluginInterface(new MockUiBuilder(), directory.Path);
        using var center = new OnlineDataCenter(pluginInterface);
        Assert.Null(center.NoCastingStatusRules);
        Assert.Null(center.NoCastingStatus);

        var table = NoCastingStatusTable.Create(
        [
            new(639, NoCastingStopMode.FullDuration),
            new(3793, NoCastingStopMode.OnExpire)
        ]);
        Assert.True(table.TryGetRule(639, out var full));
        Assert.Equal(NoCastingStopMode.FullDuration, full.Mode);
        Assert.Equal(0, full.EffectiveLeadMs);
        Assert.True(table.TryGetRule(3793, out var onExpire));
        Assert.Equal(NoCastingStopMode.OnExpire, onExpire.Mode);
        Assert.Equal(NoCastingStatusRule.DefaultOnExpireLeadMs, onExpire.EffectiveLeadMs);
    }

    private static OnlineJsonResource<NoCastingStatusTable> NoCastingResource(TemporaryDirectory directory) =>
        new(new Uri("https://data.invalid/NoCastingStatusV2.json"),
            Path.Combine(directory.Path, OnlineDataCenter.NoCastingStatusFile),
            OnlineDataCenter.IsValidNoCastingStatusTable,
            cacheFormatVersion: 3);

    private static OnlineJsonResource<ImmutableHashSet<uint>> Resource(TemporaryDirectory directory) =>
        new(new Uri("https://data.invalid/AoeActions.json"), Path.Combine(directory.Path, "AoeActions.json"),
            static ids => ids.Count > 0 && !ids.Contains(0));

    private static HttpClient Client(Func<HttpRequestMessage, HttpResponseMessage> reply) => new(new StubHandler(reply));

    private static HttpResponseMessage Reply(HttpStatusCode status, string body, string etag)
    {
        var message = new HttpResponseMessage(status) { Content = new StringContent(body) };
        message.Headers.ETag = EntityTagHeaderValue.Parse(etag);
        return message;
    }

    // 只替换 HTTP 传输，响应解析与 JSON 缓存走生产代码。
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(reply(request));
    }
}
