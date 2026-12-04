using System.Net;
using System.Text;
using MoHud.Server.Services;
using Xunit;

namespace MoHud.Server.Tests;

public sealed class UpdateCheckTests
{
    [Theory]
    [InlineData("1.0.0", "1.0.1", true)]
    [InlineData("1.0.0", "v1.0.0", false)]
    [InlineData("1.0.0", "0.1.4", false)]
    [InlineData("1.0.0-alpha", "1.0.0", true)]
    [InlineData("1.0.0", "1.0.0-beta.1", false)]
    [InlineData("1.0.0", "v1.10.0", true)]
    [InlineData("1.0.0", "latest", null)]
    public void IsNewer_ComparesSemVerCorrectly(string local, string latest, bool? expected)
    {
        Assert.Equal(expected, UpdateCheckService.IsNewer(local, latest));
    }

    [Fact]
    public void ParseReleaseJson_SanitizesUntrustedUrlAndExtractsFields()
    {
        string json = """
        {
          "tag_name": "v1.1.0",
          "html_url": "https://evil.example.com/phish",
          "published_at": "2026-12-10T08:00:00Z",
          "body": "新特性说明",
          "prerelease": false
        }
        """;
        var res = UpdateCheckService.ParseReleaseJson(json, "1.0.0");
        Assert.True(res.Ok);
        Assert.True(res.HasUpdate);
        Assert.Equal("1.1.0", res.LatestVersion);
        Assert.Equal("https://github.com/aaokok/mo-spectator-hud/releases", res.Url);
        Assert.Equal("新特性说明", res.Notes);
    }

    [Fact]
    public async Task CheckAsync_UsesCacheAndSupportsForceRefreshAndSizeCap()
    {
        int calls = 0;
        using var handler = new StubHandler(_ =>
        {
            calls++;
            if (calls <= 2)
            {
                string body = """
                {
                  "tag_name": "v1.2.0",
                  "html_url": "https://github.com/aaokok/mo-spectator-hud/releases/tag/v1.2.0",
                  "published_at": "2026-12-15T00:00:00Z",
                  "body": "Release notes"
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
            }
            // 第三次返回超过 256 KB 的超大响应体
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(new string('A', UpdateCheckService.MaxBodyBytes + 64), Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        using var svc = new UpdateCheckService("1.0.0", UpdateCheckService.DefaultRepo, http);

        var first = await svc.CheckAsync(force: false);
        Assert.True(first.Ok);
        Assert.False(first.Cached);
        Assert.True(first.HasUpdate);
        Assert.Equal("https://github.com/aaokok/mo-spectator-hud/releases/tag/v1.2.0", first.Url);
        Assert.Equal(1, calls);

        var second = await svc.CheckAsync(force: false);
        Assert.True(second.Ok);
        Assert.True(second.Cached);
        Assert.Equal(1, calls);

        var forced = await svc.CheckAsync(force: true);
        Assert.True(forced.Ok);
        Assert.False(forced.Cached);
        Assert.Equal(2, calls);

        var oversized = await svc.CheckAsync(force: true);
        Assert.False(oversized.Ok);
        Assert.Contains("256 KB", oversized.Error);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
