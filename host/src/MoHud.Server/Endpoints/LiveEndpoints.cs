using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using MoHud.Contracts;
using MoHud.Server.State;

namespace MoHud.Server.Endpoints;

/// <summary>
/// 实时数据、配置与光标 SSE 通道。
/// 核心使用 /api/stream 单连接多路复用，彻底规避浏览器 HTTP/1.1 同源 6 连接上限导致的图标加载阻塞。
/// </summary>
public static class LiveEndpoints
{
    public static void MapLiveEndpoints(this WebApplication app)
    {
        app.MapGet("/api/live/snapshot", (HttpContext ctx, SnapshotHub hub) =>
        {
            var (_, json, _, age) = hub.GetLatest();
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.Headers["X-HUD-Source-Age-Ms"] = age.ToString();
            return Results.Text(json, "application/json; charset=utf-8");
        });

        // 统一多路复用 SSE 流：单连接推送 snapshot / control / cursor / health
        app.MapGet("/api/stream", async (HttpContext ctx, SnapshotHub hub, ControlStore controlStore, IHostApplicationLifetime lifetime, CancellationToken reqCt) =>
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(reqCt, lifetime.ApplicationStopping);
            var ct = linkedCts.Token;
            bool wantCursor = string.Equals(ctx.Request.Query["cursor"], "1", StringComparison.Ordinal);
            PrepareSseHeaders(ctx);

            var (snapId, snapReader) = hub.SubscribeSnapshots();
            var (ctrlId, ctrlReader) = controlStore.Subscribe();
            Guid? cursorId = null;
            System.Threading.Channels.ChannelReader<string>? cursorReader = null;
            if (wantCursor)
            {
                var sub = hub.SubscribeCursor();
                cursorId = sub.Id;
                cursorReader = sub.Reader;
            }

            using var writeGate = new SemaphoreSlim(1, 1);
            async Task SendAsync(string eventName, string payload)
            {
                await writeGate.WaitAsync(ct);
                try
                {
                    await WriteSseEventAsync(ctx, eventName, payload, ct);
                }
                finally
                {
                    writeGate.Release();
                }
            }

            try
            {
                var tasks = new List<Task>(4)
                {
                    PumpChannelAsync(snapReader, "snapshot", SendAsync, ct),
                    PumpChannelAsync(ctrlReader, "control", SendAsync, ct),
                    PumpHeartbeatAsync(hub, SendAsync, ct)
                };
                if (cursorReader is not null)
                    tasks.Add(PumpChannelAsync(cursorReader, "cursor", SendAsync, ct));

                await Task.WhenAny(tasks);
                await linkedCts.CancelAsync();
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException) { }
            finally
            {
                hub.UnsubscribeSnapshots(snapId);
                controlStore.Unsubscribe(ctrlId);
                if (cursorId.HasValue) hub.UnsubscribeCursor(cursorId.Value);
            }
        });

        app.MapGet("/api/live/sse", async (HttpContext ctx, SnapshotHub hub, IHostApplicationLifetime lifetime, CancellationToken reqCt) =>
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(reqCt, lifetime.ApplicationStopping);
            var ct = linkedCts.Token;
            PrepareSseHeaders(ctx);
            var (subId, reader) = hub.SubscribeSnapshots();
            try
            {
                using var heartbeat = new PeriodicTimer(TimeSpan.FromSeconds(1));
                var readTask = reader.ReadAsync(ct).AsTask();
                var tickTask = heartbeat.WaitForNextTickAsync(ct).AsTask();

                while (!ct.IsCancellationRequested)
                {
                    var done = await Task.WhenAny(readTask, tickTask);
                    if (done == readTask)
                    {
                        string payload = await readTask;
                        await WriteSseEventAsync(ctx, "snapshot", payload, ct);
                        readTask = reader.ReadAsync(ct).AsTask();
                    }
                    else
                    {
                        await tickTask;
                        var (_, _, seq, age) = hub.GetLatest();
                        await WriteSseEventAsync(ctx, "health", $"{{\"seq\":{seq},\"age_ms\":{age}}}", ct);
                        tickTask = heartbeat.WaitForNextTickAsync(ct).AsTask();
                    }
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                hub.UnsubscribeSnapshots(subId);
            }
        });

        app.MapGet("/api/cursor/sse", async (HttpContext ctx, SnapshotHub hub, IHostApplicationLifetime lifetime, CancellationToken reqCt) =>
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(reqCt, lifetime.ApplicationStopping);
            var ct = linkedCts.Token;
            PrepareSseHeaders(ctx);
            var (subId, reader) = hub.SubscribeCursor();
            try
            {
                await foreach (string json in reader.ReadAllAsync(ct))
                {
                    await WriteSseEventAsync(ctx, "cursor", json, ct);
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                hub.UnsubscribeCursor(subId);
            }
        });

        app.MapPost("/api/cursor/regions", (IReadOnlyList<UiRect> regions, IOverlayHostController host) =>
        {
            host.UpdateCursorRegions(regions);
            return Results.NoContent();
        });
    }

    private static async Task PumpChannelAsync(
        System.Threading.Channels.ChannelReader<string> reader,
        string eventName,
        Func<string, string, Task> send,
        CancellationToken ct)
    {
        await foreach (string payload in reader.ReadAllAsync(ct))
        {
            await send(eventName, payload);
        }
    }

    private static async Task PumpHeartbeatAsync(
        SnapshotHub hub,
        Func<string, string, Task> send,
        CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(ct))
        {
            var (_, _, seq, age) = hub.GetLatest();
            await send("health", $"{{\"seq\":{seq},\"age_ms\":{age}}}");
        }
    }

    internal static void PrepareSseHeaders(HttpContext ctx)
    {
        ctx.Response.StatusCode = StatusCodes.Status200OK;
        ctx.Response.ContentType = "text/event-stream; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-cache, no-store";
        ctx.Response.Headers["X-Accel-Buffering"] = "no";
    }

    internal static async Task WriteSseEventAsync(HttpContext ctx, string eventName, string data, CancellationToken ct)
    {
        string frame = $"event: {eventName}\ndata: {data}\n\n";
        using var writeDeadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        writeDeadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            await ctx.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(frame), writeDeadline.Token);
            await ctx.Response.Body.FlushAsync(writeDeadline.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            ctx.Abort();
            throw;
        }
    }
}
