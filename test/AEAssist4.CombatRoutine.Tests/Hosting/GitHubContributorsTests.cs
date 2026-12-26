using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 验证 GitHub 贡献者解析、头像魔数校验、条件缓存恢复与关于页纯布局计算。
public sealed class GitHubContributorsTests
{
    private static CancellationToken TestCancellation => TestContext.Current.CancellationToken;

    private static readonly byte[] MinimalPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];
    private static readonly byte[] MinimalJpg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];

    [Fact]
    public void ParseContributorsFiltersBotsAndUnsafeUrlsAndSortsByContributions()
    {
        const string json = """
        [
          null,
          {
            "id": 20,
            "login": "SecondAuthor",
            "contributions": 15,
            "avatar_url": "https://avatars.githubusercontent.com/u/20?v=4",
            "html_url": "https://github.com/SecondAuthor",
            "type": "User"
          },
          {
            "id": 99,
            "login": "dependabot[bot]",
            "contributions": 999,
            "avatar_url": "https://avatars.githubusercontent.com/in/29110?v=4",
            "html_url": "https://github.com/apps/dependabot",
            "type": "Bot"
          },
          {
            "id": 101,
            "login": "UnsafeUrls",
            "contributions": 200,
            "avatar_url": "http://evil.example.com/a.png",
            "html_url": "https://evil.example.com/u",
            "type": "User"
          },
          {
            "id": 10,
            "login": "TopAuthor",
            "contributions": 120,
            "avatar_url": "https://avatars.githubusercontent.com/u/10?v=4",
            "html_url": "https://github.com/TopAuthor",
            "type": "User"
          }
        ]
        """;

        var parsed = GitHubContributorsService.ParseContributors(Encoding.UTF8.GetBytes(json));

        Assert.Equal(2, parsed.Length);
        Assert.Equal("TopAuthor", parsed[0].Login);
        Assert.Equal(120, parsed[0].Contributions);
        Assert.Equal("SecondAuthor", parsed[1].Login);
        Assert.Equal(15, parsed[1].Contributions);
    }

    [Fact]
    public async Task RestoreIgnoresNullCacheItemsAndKeepsValidContributors()
    {
        using var dir = new TemporaryDirectory();
        using var handler = new StubHandler(_ => throw new InvalidOperationException());
        using var client = new HttpClient(handler, disposeHandler: false);
        using var service = new GitHubContributorsService(dir.Path, client);
        var path = Path.Combine(dir.Path, "GitHubContributors.json");
        await File.WriteAllTextAsync(path, """
            {"formatVersion":1,"revision":1,"payload":{"items":null}}
            """, TestCancellation);
        await service.RestoreFromCacheAsync(TestCancellation);
        Assert.Empty(service.Snapshot.Contributors);

        await File.WriteAllTextAsync(path, """
            {"formatVersion":1,"revision":2,"payload":{"items":[null,
              {"id":1,"login":"Alice","contributions":5,"avatarUrl":"https://avatars.githubusercontent.com/u/1","htmlUrl":"https://github.com/Alice"}]}}
            """, TestCancellation);
        await service.RestoreFromCacheAsync(TestCancellation);
        Assert.Equal("Alice", Assert.Single(service.Snapshot.Contributors).Login);
    }

    [Fact]
    public async Task FetchCachesListAndAvatarsAndHandlesConditionalNotModified()
    {
        using var dir = new TemporaryDirectory();
        const string apiJson = """
        [
          {
            "id": 1001,
            "login": "Alice",
            "contributions": 42,
            "avatar_url": "https://avatars.githubusercontent.com/u/1001?v=4",
            "html_url": "https://github.com/Alice",
            "type": "User"
          },
          {
            "id": 1002,
            "login": "Bob",
            "contributions": 12,
            "avatar_url": "https://avatars.githubusercontent.com/u/1002?v=4",
            "html_url": "https://github.com/Bob",
            "type": "User"
          }
        ]
        """;

        using var client1 = new HttpClient(new StubHandler(req =>
        {
            if (req.RequestUri == GitHubContributorsService.ContributorsApiUri)
            {
                var ok = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(apiJson, Encoding.UTF8, "application/json"),
                };
                ok.Headers.ETag = new EntityTagHeaderValue("\"contrib-v1\"");
                return ok;
            }

            if (req.RequestUri?.AbsoluteUri.Contains("/u/1001", StringComparison.Ordinal) == true)
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(MinimalPng) };

            if (req.RequestUri?.AbsoluteUri.Contains("/u/1002", StringComparison.Ordinal) == true)
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(MinimalJpg) };

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        using var service1 = new GitHubContributorsService(dir.Path, client1);
        Assert.True(await service1.FetchAndCacheAsync(TestCancellation));

        var snap1 = service1.Snapshot;
        Assert.False(snap1.IsLoading);
        Assert.Null(snap1.Failure);
        Assert.Equal(2, snap1.Contributors.Length);
        Assert.NotNull(snap1.Contributors[0].AvatarFilePath);
        Assert.EndsWith(".png", snap1.Contributors[0].AvatarFilePath, StringComparison.Ordinal);
        Assert.True(File.Exists(snap1.Contributors[0].AvatarFilePath));
        Assert.NotNull(snap1.Contributors[1].AvatarFilePath);
        Assert.EndsWith(".jpg", snap1.Contributors[1].AvatarFilePath, StringComparison.Ordinal);
        Assert.True(File.Exists(snap1.Contributors[1].AvatarFilePath));

        string? seenGraphIfNoneMatch = null;
        string? seenApiIfNoneMatch = null;
        using var client2 = new HttpClient(new StubHandler(req =>
        {
            if (req.RequestUri == GitHubContributorsService.ContributorsGraphDataUri)
            {
                seenGraphIfNoneMatch = req.Headers.IfNoneMatch.FirstOrDefault()?.ToString();
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (req.RequestUri == GitHubContributorsService.ContributorsApiUri)
            {
                seenApiIfNoneMatch = req.Headers.IfNoneMatch.FirstOrDefault()?.ToString();
                return new HttpResponseMessage(HttpStatusCode.NotModified);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        using var service2 = new GitHubContributorsService(dir.Path, client2);
        await service2.RestoreFromCacheAsync(TestCancellation);
        Assert.Equal(2, service2.Snapshot.Contributors.Length);
        Assert.Equal(snap1.Contributors[0].AvatarFilePath, service2.Snapshot.Contributors[0].AvatarFilePath);

        Assert.False(await service2.FetchAndCacheAsync(TestCancellation));
        Assert.Null(seenGraphIfNoneMatch);
        Assert.Equal("\"contrib-v1\"", seenApiIfNoneMatch);
        Assert.Equal(2, service2.Snapshot.Contributors.Length);
        Assert.Null(service2.Snapshot.Failure);
    }

    [Fact]
    public async Task RejectsInvalidAvatarPayloadAndPreservesCacheOnRateLimit()
    {
        using var dir = new TemporaryDirectory();
        const string apiJson = """
        [
          {
            "id": 77,
            "login": "Charlie",
            "contributions": 5,
            "avatar_url": "https://avatars.githubusercontent.com/u/77",
            "html_url": "https://github.com/Charlie",
            "type": "User"
          }
        ]
        """;

        var returnForbidden = false;
        using var client = new HttpClient(new StubHandler(req =>
        {
            if (returnForbidden)
                return new HttpResponseMessage(HttpStatusCode.Forbidden);

            if (req.RequestUri == GitHubContributorsService.ContributorsApiUri)
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(apiJson, Encoding.UTF8, "application/json") };

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.ASCII.GetBytes("not-an-image")) };
        }));

        using var service = new GitHubContributorsService(dir.Path, client);
        Assert.True(await service.FetchAndCacheAsync(TestCancellation));
        Assert.Single(service.Snapshot.Contributors);
        Assert.Null(service.Snapshot.Contributors[0].AvatarFilePath);

        returnForbidden = true;
        Assert.False(await service.FetchAndCacheAsync(TestCancellation));
        Assert.Single(service.Snapshot.Contributors);
        Assert.Contains("403", service.Snapshot.Failure, StringComparison.Ordinal);
        Assert.False(service.Snapshot.IsLoading);
    }

    [Fact]
    public void AboutLayoutComputesNonOverflowingGridAndValidatesUrls()
    {
        var grid = AboutLayout.ComputeContributorGrid(availableWidthPx: 680f, scale: 1f, itemCount: 7);
        Assert.True(grid.Columns >= 4);
        Assert.True(grid.Columns * grid.TileWidth + (grid.Columns - 1) * grid.GapX <= 680f);
        Assert.True(grid.TotalHeight > 0f);

        var narrow = AboutLayout.ComputeContributorGrid(availableWidthPx: 120f, scale: 1f, itemCount: 3);
        Assert.Equal(1, narrow.Columns);
        Assert.Equal(120f, narrow.TileWidth);

        var scaled = AboutLayout.ComputeContributorGrid(1020f, 1.5f, 7, minWidthPx: 260f, minHeightPx: 190.5f);
        Assert.Equal(3, scaled.Columns);
        Assert.True(scaled.TileWidth >= 260f);
        Assert.Equal(191f, scaled.TileHeight);
        Assert.Equal(3f * scaled.TileHeight + 2f * scaled.GapY, scaled.TotalHeight);

        Assert.True(AboutLayout.TryValidateExternalUrl("https://github.com/AEAssistDev/AEAssist", out _));
        Assert.False(AboutLayout.TryValidateExternalUrl("http://github.com/AEAssistDev/AEAssist", out _));
        Assert.False(AboutLayout.TryValidateExternalUrl("javascript:alert(1)", out _));
        Assert.Equal("A", AboutLayout.ComputeInitial(" anotherEnd"));
        Assert.Equal("?", AboutLayout.ComputeInitial("   "));

        var linkSize = IslandButton.ComputeLinkSize(new System.Numerics.Vector2(80f, 16f), hasLeadingGlyph: true, showExternalArrow: true, scale: 1f);
        Assert.True(linkSize.X > 100f);
        Assert.True(linkSize.Y >= 28f);
    }

    [Fact]
    public void ParseGraphContributorsFiltersBotsAndSortsByTotal()
    {
        const string graphJson = """
        [
          null,
          {
            "total": 1,
            "author": {
              "id": 151367874,
              "login": "Kirei1i",
              "avatar": "https://avatars.githubusercontent.com/u/151367874?s=60&v=4",
              "path": "/Kirei1i"
            }
          },
          {
            "total": 500,
            "author": {
              "id": 999,
              "login": "dependabot[bot]",
              "avatar": "https://avatars.githubusercontent.com/in/29110?s=60&v=4",
              "path": "/apps/dependabot"
            }
          },
          {
            "total": 427,
            "author": {
              "id": 29506629,
              "login": "AnotherEnd15",
              "avatar": "https://avatars.githubusercontent.com/u/29506629?s=60&v=4",
              "path": "/AnotherEnd15"
            }
          }
        ]
        """;

        var parsed = GitHubContributorsService.ParseGraphContributors(Encoding.UTF8.GetBytes(graphJson));
        Assert.Equal(2, parsed.Length);
        Assert.Equal("AnotherEnd15", parsed[0].Login);
        Assert.Equal(427, parsed[0].Contributions);
        Assert.Equal("https://github.com/AnotherEnd15", parsed[0].HtmlUrl);
        Assert.Equal("Kirei1i", parsed[1].Login);

        var resized = GitHubContributorsService.BuildAvatarDownloadUri("https://avatars.githubusercontent.com/u/29506629?s=60&v=4");
        Assert.Equal("https://avatars.githubusercontent.com/u/29506629?v=4&s=128", resized.AbsoluteUri);
        var added = GitHubContributorsService.BuildAvatarDownloadUri("https://avatars.githubusercontent.com/u/29506629");
        Assert.Equal("https://avatars.githubusercontent.com/u/29506629?s=128", added.AbsoluteUri);
    }

    [Fact]
    public async Task PrimaryGraphEndpointSucceedsEvenWhenRestApiIsRateLimited()
    {
        using var dir = new TemporaryDirectory();
        const string graphJson = """
        [
          {
            "total": 89,
            "author": {
              "id": 26338524,
              "login": "NiGuangOwO",
              "avatar": "https://avatars.githubusercontent.com/u/26338524?s=60&v=4",
              "path": "/NiGuangOwO"
            }
          }
        ]
        """;

        using var client = new HttpClient(new StubHandler(req =>
        {
            if (req.RequestUri == GitHubContributorsService.ContributorsGraphDataUri)
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(graphJson, Encoding.UTF8, "application/json") };
            if (req.RequestUri == GitHubContributorsService.ContributorsApiUri)
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            if (req.RequestUri?.AbsoluteUri == "https://avatars.githubusercontent.com/u/26338524?v=4&s=128")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(MinimalPng) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        using var service = new GitHubContributorsService(dir.Path, client);
        Assert.True(await service.FetchAndCacheAsync(TestCancellation));
        var contributor = Assert.Single(service.Snapshot.Contributors);
        Assert.Equal("NiGuangOwO", contributor.Login);
        Assert.Equal(89, contributor.Contributions);
        Assert.NotNull(contributor.AvatarFilePath);
        Assert.True(File.Exists(contributor.AvatarFilePath));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }
}
