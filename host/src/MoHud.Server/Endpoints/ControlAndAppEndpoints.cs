using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using MoHud.Contracts;
using MoHud.Server.Services;
using MoHud.Server.State;

namespace MoHud.Server.Endpoints;

internal static class LocalOriginFilter
{
    public static bool IsLoopbackHost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) || host == "127.0.0.1";

    public static bool IsLoopbackOrigin(string origin) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.Scheme == "http" &&
        IsLoopbackHost(uri.Host) && string.Equals(origin, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);

    public static bool HasWriteToken(HttpRequest request, string expected)
    {
        var actual = request.Headers["X-MoHud-Write-Token"];
        return actual.Count == 1 && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(actual.ToString()), System.Text.Encoding.ASCII.GetBytes(expected));
    }
}

public sealed record FeedModeRequest(
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("mock_per_team")] int? MockPerTeam = null,
    [property: JsonPropertyName("json_path")] string? JsonPath = null);

public sealed record OverlayToggleRequest(
    [property: JsonPropertyName("visible")] bool? Visible = null,
    [property: JsonPropertyName("topmost")] bool? Topmost = null);

public sealed record HotkeyUpdateRequest(
    [property: JsonPropertyName("enabled")] bool? Enabled = null,
    [property: JsonPropertyName("toggle_visible")] string? ToggleVisible = null,
    [property: JsonPropertyName("toggle_topmost")] string? ToggleTopmost = null);

/// <summary>
/// 控制台配置读写/SSE 广播与应用管理接口（/api/control/* 与 /api/app/*）。
/// </summary>
public static class ControlAndAppEndpoints
{
    public static void MapControlAndAppEndpoints(this WebApplication app)
    {
        app.MapGet("/api/control/state", (ControlStore store) => Results.Json(store.Get()));

        app.MapPost("/api/control/state", (JsonElement patch, ControlStore store, AppLogStore logs) =>
        {
            try
            {
                var updated = store.Patch(patch);
                logs.Add("控制台配置已更新");
                return Results.Json(updated);
            }
            catch (JsonException ex) { return Results.BadRequest(new { error = ex.Message }); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logs.Add($"控制台配置未保存：{ex.Message}", "WARN");
                return Results.Conflict(new { error = "控制台配置未保存，原文件未被覆盖。请检查日志。" });
            }
        });

        app.MapGet("/api/control/sse", async (HttpContext ctx, ControlStore store, Microsoft.Extensions.Hosting.IHostApplicationLifetime lifetime, CancellationToken reqCt) =>
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(reqCt, lifetime.ApplicationStopping);
            var ct = linked.Token;
            LiveEndpoints.PrepareSseHeaders(ctx);
            var (subId, reader) = store.Subscribe();
            try
            {
                await foreach (string json in reader.ReadAllAsync(ct))
                {
                    await LiveEndpoints.WriteSseEventAsync(ctx, "control", json, ct);
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                store.Unsubscribe(subId);
            }
        });

        app.MapGet("/api/app/status", (IOverlayHostController host) => Results.Json(host.GetStatus()));
        app.MapGet("/api/app/logs", (AppLogStore logs) => Results.Json(logs.GetAll()));
        app.MapGet("/api/app/envcheck", (IOverlayHostController host) => Results.Json(host.RunEnvCheck()));

        app.MapPost("/api/app/feed-mode", async (FeedModeRequest req, IOverlayHostController host) =>
        {
            try
            {
                await host.SwitchFeedModeAsync(req.Mode, req.MockPerTeam, req.JsonPath);
                return Results.Json(host.GetStatus());
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
            catch (InvalidDataException ex) { return Results.BadRequest(new { error = ex.Message }); }
            catch (ObjectDisposedException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
        });

        app.MapPost("/api/app/overlay", (OverlayToggleRequest req, IOverlayHostController host) =>
        {
            host.SetOverlayState(req.Visible, req.Topmost);
            return Results.Json(host.GetStatus());
        });

        app.MapPost("/api/app/hotkeys", (HotkeyUpdateRequest req, IOverlayHostController host) =>
        {
            var hk = host.UpdateHotkeys(req.Enabled, req.ToggleVisible, req.ToggleTopmost);
            return Results.Json(hk);
        });

        app.MapPost("/api/app/update/check", async (HttpContext ctx, UpdateCheckService updater, CancellationToken ct) =>
        {
            bool force = string.Equals(ctx.Request.Query["force"], "1", StringComparison.Ordinal)
                         || string.Equals(ctx.Request.Query["force"], "true", StringComparison.OrdinalIgnoreCase);
            var res = await updater.CheckAsync(force, ct).ConfigureAwait(false);
            return Results.Json(res);
        });
    }
}
