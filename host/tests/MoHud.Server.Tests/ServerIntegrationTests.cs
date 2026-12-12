using System.Net;
using System.Net.Http.Json;
using System.Text;
using MoHud.Contracts;
using MoHud.Server;
using MoHud.Server.State;
using Xunit;

namespace MoHud.Server.Tests;

internal sealed class StubHostController : IOverlayHostController
{
    public AppStatus GetStatus() => new() { FeedMode = "mock", Port = 8788 };
    public Task SwitchFeedModeAsync(string mode, int? mockPerTeam = null, string? jsonPath = null) => Task.CompletedTask;
    public void SetOverlayState(bool? visible, bool? topmost) { }
    public HotkeyConfig UpdateHotkeys(bool? enabled, string? toggleVisible, string? toggleTopmost) => new();
    public void UpdateCursorRegions(IReadOnlyList<UiRect> regions) { }
    public IReadOnlyList<EnvCheckItem> RunEnvCheck() => [new("test", "Test", "ok", "OK")];
}

public sealed class ServerIntegrationTests
{
    private sealed record WriteToken(string Token);

    [Fact]
    public async Task Server_ControlPatch_CsrfGuard_AndLiveSse_WorkEndToEnd()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "mo_hud_v2_srv_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var hub = new SnapshotHub();
            var ctrlStore = new ControlStore(tempDir);
            var logs = new AppLogStore();
            var paths = new HudServerPaths(tempDir, tempDir, tempDir, tempDir);

            await using var server = new HudWebServer();
            int port = await server.StartAsync(paths, hub, ctrlStore, logs, new StubHostController(), 18770, 18790);

            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };

            using (var denied = await http.PostAsJsonAsync("/api/control/state", new { score_l = 99 }))
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            using (var invalidHost = new HttpRequestMessage(HttpMethod.Get, "/api/app/write-token"))
            {
                invalidHost.Headers.Host = $"localhost:{port + 1}";
                using var denied = await http.SendAsync(invalidHost);
                Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
            }
            var authorization = await http.GetFromJsonAsync<WriteToken>("/api/app/write-token");
            Assert.NotNull(authorization);
            http.DefaultRequestHeaders.Add("X-MoHud-Write-Token", authorization.Token);

            // 1. 合法本机 POST 更新比分与单位优先队列并持久化
            var patchRes = await http.PostAsJsonAsync("/api/control/state", new
            {
                score_l = 2,
                score_r = 1,
                match_name = "冬季总决赛",
                pinned_units = new[] { "APOC", "ARCHW", "KINGS", "ARCH2" }
            });
            Assert.Equal(HttpStatusCode.OK, patchRes.StatusCode);
            var updated = await patchRes.Content.ReadFromJsonAsync<ControlState>();
            Assert.NotNull(updated);
            Assert.Equal(2, updated!.ScoreLeft);
            Assert.Equal("冬季总决赛", updated.MatchName);
            Assert.Equal(["APOC", "ARCH", "KINGS"], updated.PinnedUnits);
            Assert.True(File.Exists(Path.Combine(tempDir, "control.json")));

            // 2. 跨站 Origin 写请求必须被 403 拦截
            using var evilReq = new HttpRequestMessage(HttpMethod.Post, "/api/control/state")
            {
                Content = new StringContent("{\"score_l\":99}", Encoding.UTF8, "application/json")
            };
            evilReq.Headers.Add("Origin", "https://evil.example.com");
            var evilRes = await http.SendAsync(evilReq);
            Assert.Equal(HttpStatusCode.Forbidden, evilRes.StatusCode);

            // 3. 统一多路复用 SSE (/api/stream) 单连接同时推送 snapshot 与 control
            hub.PublishSnapshot(new HudSnapshot { Ok = true, Phase = "match", Frame = 777, Map = "测试图" });
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var sseReq = new HttpRequestMessage(HttpMethod.Get, "/api/stream?cursor=1");
            using var sseRes = await http.SendAsync(sseReq, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            Assert.Equal("text/event-stream", sseRes.Content.Headers.ContentType?.MediaType);

            using var reader = new StreamReader(await sseRes.Content.ReadAsStreamAsync(cts.Token));
            bool gotSnapshot = false, gotControl = false;
            for (int i = 0; i < 12 && !(gotSnapshot && gotControl); i++)
            {
                string? evLine = await reader.ReadLineAsync(cts.Token);
                if (evLine is null) break;
                if (evLine == "event: snapshot")
                {
                    string? data = await reader.ReadLineAsync(cts.Token);
                    if (data is not null && data.Contains("\"frame\":777")) gotSnapshot = true;
                }
                else if (evLine == "event: control")
                {
                    string? data = await reader.ReadLineAsync(cts.Token);
                    if (data is not null && data.Contains("\"score_l\":2") && data.Contains("\"APOC\",\"ARCH\",\"KINGS\""))
                        gotControl = true;
                }
            }
            Assert.True(gotSnapshot, "unified /api/stream should emit snapshot event");
            Assert.True(gotControl, "unified /api/stream should emit control event");

            var patches = await Task.WhenAll(
                http.PostAsJsonAsync("/api/control/state", new { score_l = 7 }),
                http.PostAsJsonAsync("/api/control/state", new { score_r = 8 }));
            foreach (var response in patches)
            {
                using (response) Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
            var final = await http.GetFromJsonAsync<ControlState>("/api/control/state");
            Assert.NotNull(final);
            Assert.Equal(7, final.ScoreLeft);
            Assert.Equal(8, final.ScoreRight);
            var saved = System.Text.Json.JsonSerializer.Deserialize<ControlState>(File.ReadAllText(Path.Combine(tempDir, "control.json")));
            Assert.NotNull(saved);
            Assert.Equal(final.ScoreLeft, saved.ScoreLeft);
            Assert.Equal(final.ScoreRight, saved.ScoreRight);

            Assert.Equal(1, hub.CursorSubscriberCount);
            using var stopTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await server.DisposeAsync().AsTask().WaitAsync(stopTimeout.Token);
            Assert.Equal(0, hub.CursorSubscriberCount);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
