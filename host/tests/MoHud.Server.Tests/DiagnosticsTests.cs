using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MoHud.Contracts;
using MoHud.Server;
using MoHud.Server.Diagnostics;
using MoHud.Server.State;
using Xunit;

namespace MoHud.Server.Tests;

public sealed class DiagnosticsTests
{
    private sealed record WriteToken(string Token);

    [Fact]
    public void TriggerPolicy_DetectsMatchStartRosterChangeAnomalyAndPeriodic()
    {
        var policy = new DefaultSnapshotTriggerPolicy();
        var cfg = new DiagnosticsConfig { Mode = "events", PeriodicIntervalSec = 10, LogMatchSummary = true };

        var snap1 = new HudSnapshot
        {
            Ok = true,
            Pid = 100,
            MatchId = "1:100:1",
            Phase = "match",
            Frame = 10,
            Map = "Arctic",
            Players =
            [
                new PlayerSnapshot { Index = 0, Name = "P1", Country = "UnitedStates", Faction = "UnitedStates", Side = 0 }
            ]
        };

        var d1 = policy.Evaluate(MakeRecord(snap1, 1, 1_000), cfg);
        Assert.True(d1.ShouldPersist);
        Assert.True(d1.ShouldLogSummary);
        Assert.True(d1.IsNewMatchSession);
        Assert.Contains("match_start", d1.Reasons);

        // 2 秒后无变化：不应触发
        var snap2 = snap1 with { Frame = 30 };
        var d2 = policy.Evaluate(MakeRecord(snap2, 2, 3_000), cfg);
        Assert.False(d2.ShouldPersist);
        Assert.False(d2.ShouldLogSummary);

        // 阵营异常变化：触发 roster_change + anomaly
        var snap3 = snap1 with
        {
            Frame = 45,
            Players =
            [
                new PlayerSnapshot { Index = 0, Name = "P1", Country = "UnknownCountry", Faction = "UnknownCountry", Side = 0 }
            ]
        };
        var d3 = policy.Evaluate(MakeRecord(snap3, 3, 5_000), cfg);
        Assert.True(d3.ShouldPersist);
        Assert.True(d3.ShouldLogSummary);
        Assert.Contains("roster_change", d3.Reasons);
        Assert.Contains("anomaly", d3.Reasons);

        // 达到 10 秒心跳间隔：触发 periodic
        var snap4 = snap3 with { Frame = 200 };
        var d4 = policy.Evaluate(MakeRecord(snap4, 4, 12_000), cfg);
        Assert.True(d4.ShouldPersist);
        Assert.False(d4.ShouldLogSummary);
        Assert.Contains("periodic", d4.Reasons);

        // 关闭模式：不落盘，但仍允许输出关键摘要
        var offCfg = cfg with { Mode = "off" };
        var snap5 = snap4 with { MatchId = "1:100:2", Frame = 5 };
        var d5 = policy.Evaluate(MakeRecord(snap5, 5, 13_000), offCfg);
        Assert.False(d5.ShouldPersist);
        Assert.True(d5.ShouldLogSummary);
    }

    [Fact]
    public void RingBuffer_WrapsAndResizesPreservingNewestFrames()
    {
        var ring = new SnapshotRingBuffer(10);
        for (int i = 1; i <= 15; i++)
            ring.Push(MakeRecord(new HudSnapshot { Frame = (uint)i }, i, i * 100));

        Assert.Equal(10, ring.Count);
        var items = ring.ToArray();
        Assert.Equal(6u, items[0].Snapshot.Frame);
        Assert.Equal(15u, items[^1].Snapshot.Frame);

        ring.Resize(12);
        Assert.Equal(10, ring.Count);
        Assert.Equal(12, ring.Capacity);
    }

    [Fact]
    public void RetentionManager_EnforcesFileCountAgeAndTotalByteLimits()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "mo_hud_diag_ret_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var mgr = new DiagnosticRetentionManager(tempDir);
            DateTime now = new(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);

            // 创建 5 个对局文件（其中 1 个超 10 天过期，且每个约 2MB）
            byte[] chunk = new byte[2 * 1024 * 1024];
            for (int i = 0; i < 5; i++)
            {
                string path = Path.Combine(mgr.MatchesDir, $"m{i}.jsonl");
                File.WriteAllBytes(path, chunk);
                File.SetLastWriteTimeUtc(path, i == 0 ? now.AddDays(-10) : now.AddMinutes(-5 + i));
            }
            string active = Path.Combine(mgr.MatchesDir, "m4.jsonl");

            // 限制：最多 3 局、总容量 5MB、7 天过期 -> 应仅保留最新的 m3 + 活跃文件 m4（<= 5MB）
            var cfg = new DiagnosticsConfig { MaxMatchFiles = 3, MaxTotalMb = 5, RetentionDays = 7 };
            int deleted = mgr.Enforce(cfg, active, now);
            Assert.True(deleted >= 3);

            var remaining = Directory.GetFiles(mgr.MatchesDir, "*.jsonl").Select(p => Path.GetFileName(p)!).OrderBy(x => x).ToArray();
            Assert.Equal(["m3.jsonl", "m4.jsonl"], remaining);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Server_DiagnosticsEndpoints_RecordMatchSummaryAndManualCaptureEndToEnd()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "mo_hud_diag_srv_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var hub = new SnapshotHub();
            var ctrlStore = new ControlStore(tempDir);
            var logs = new AppLogStore(Path.Combine(tempDir, "logs"));
            var paths = new HudServerPaths(tempDir, tempDir, tempDir, tempDir);

            await using var server = new HudWebServer();
            int port = await server.StartAsync(paths, hub, ctrlStore, logs, new StubHostController(), 18791, 18810);

            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
            var token = await http.GetFromJsonAsync<WriteToken>("/api/app/write-token");
            Assert.NotNull(token);
            http.DefaultRequestHeaders.Add("X-MoHud-Write-Token", token!.Token);

            // 发布开局快照 -> 触发 match_start 写入 JSONL 与 mo_hud.log 摘要
            hub.PublishSnapshot(new HudSnapshot
            {
                Ok = true,
                Pid = 4321,
                MatchId = "1:4321:1",
                Phase = "match",
                Frame = 15,
                Map = "Arctic Circle",
                Players =
                [
                    new PlayerSnapshot
                    {
                        Index = 0,
                        Name = "CommanderA",
                        UiName = "选手甲",
                        Country = "Chinese",
                        Faction = "Chinese",
                        Side = 1,
                        Spawn = 0
                    }
                ]
            });

            // 轮询等待异步消费完成
            DiagnosticsStatus? status = null;
            for (int i = 0; i < 30; i++)
            {
                status = await http.GetFromJsonAsync<DiagnosticsStatus>("/api/diagnostics/status");
                if (status is { RecordedFrames: >= 1 }) break;
                await Task.Delay(50);
            }

            Assert.NotNull(status);
            Assert.True(status!.RecordedFrames >= 1);
            Assert.False(string.IsNullOrEmpty(status.ActiveMatchFile));
            Assert.Contains(logs.GetAll(), e => e.Message.Contains("[DIAG:match_start") && e.Message.Contains("country=Chinese"));

            // 手动抓拍 -> 生成 capture jsonl + replays/capture_*.json
            var capRes = await http.PostAsJsonAsync("/api/diagnostics/capture", new DiagnosticCaptureRequest
            {
                Note = "核对国旗",
                IncludeRingBuffer = true,
                ExportReplay = true
            });
            Assert.Equal(HttpStatusCode.OK, capRes.StatusCode);
            var cap = await capRes.Content.ReadFromJsonAsync<DiagnosticCaptureResult>();
            Assert.NotNull(cap);
            Assert.True(cap!.Ok);
            Assert.False(string.IsNullOrEmpty(cap.CaptureFile));
            Assert.False(string.IsNullOrEmpty(cap.ReplayFile));
            Assert.True(File.Exists(Path.Combine(tempDir, "diagnostics", "captures", cap.CaptureFile)));
            Assert.True(File.Exists(Path.Combine(tempDir, "replays", cap.ReplayFile)));

            // 更新配置并持久化
            var cfgRes = await http.PostAsJsonAsync("/api/diagnostics/config", new DiagnosticsConfigPatch
            {
                Mode = "full",
                MaxMatchFiles = 15,
                MaxTotalMb = 30
            });
            Assert.Equal(HttpStatusCode.OK, cfgRes.StatusCode);
            var updatedStatus = await cfgRes.Content.ReadFromJsonAsync<DiagnosticsStatus>();
            Assert.Equal("full", updatedStatus!.Config.Mode);
            Assert.Equal(15, updatedStatus.Config.MaxMatchFiles);
            Assert.Equal(30, updatedStatus.Config.MaxTotalMb);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    private static SnapshotRecord MakeRecord(HudSnapshot snap, long seq, long tsMs) =>
        new(snap, JsonSerializer.Serialize(snap), seq, tsMs);
}
