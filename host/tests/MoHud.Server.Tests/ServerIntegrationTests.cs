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

            // 1. 合法本机 POST 更新比分与提前单位队列并持久化
            var patchRes = await http.PostAsJsonAsync("/api/control/state", new
            {
                score_l = 2,
                score_r = 1,
                match_name = "冬季总决赛",
                pinned_units = new[] { "APOC", "KINGS" }
            });
            Assert.Equal(HttpStatusCode.OK, patchRes.StatusCode);
            var updated = await patchRes.Content.ReadFromJsonAsync<ControlState>();
            Assert.NotNull(updated);
            Assert.Equal(2, updated!.ScoreLeft);
            Assert.Equal("冬季总决赛", updated.MatchName);
            Assert.Equal(["APOC", "KINGS"], updated.PinnedUnits);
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
            using var sseReq = new HttpRequestMessage(HttpMethod.Get, "/api/stream");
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
                    if (data is not null && data.Contains("\"score_l\":2") && data.Contains("\"APOC\""))
                        gotControl = true;
                }
            }
            Assert.True(gotSnapshot, "unified /api/stream should emit snapshot event");
            Assert.True(gotControl, "unified /api/stream should emit control event");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
