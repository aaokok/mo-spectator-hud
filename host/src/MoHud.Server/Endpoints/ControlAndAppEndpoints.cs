using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using MoHud.Contracts;
using MoHud.Server.State;

namespace MoHud.Server.Endpoints;

/// <summary>
/// 本地写接口 CSRF 校验：拦截非本机 Origin 发起的跨站写请求。
/// </summary>
public static class LocalOriginFilter
{
    public static async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var req = ctx.HttpContext.Request;
        if (req.Headers.TryGetValue("Origin", out var originVals))
        {
            string origin = originVals.ToString();
            if (!string.IsNullOrEmpty(origin) && !IsTrustedLocalOrigin(origin))
                return Results.StatusCode(StatusCodes.Status403Forbidden);
        }
        return await next(ctx);
    }

    public static bool IsTrustedLocalOrigin(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
        string host = uri.Host.ToLowerInvariant();
        return host is "127.0.0.1" or "localhost" or "::1";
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
            var updated = store.Patch(patch);
            logs.Add("控制台配置已更新");
            return Results.Json(updated);
        }).AddEndpointFilter(LocalOriginFilter.InvokeAsync);

        app.MapGet("/api/control/sse", async (HttpContext ctx, ControlStore store, CancellationToken ct) =>
        {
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
            await host.SwitchFeedModeAsync(req.Mode, req.MockPerTeam, req.JsonPath);
            return Results.Json(host.GetStatus());
        }).AddEndpointFilter(LocalOriginFilter.InvokeAsync);

        app.MapPost("/api/app/overlay", (OverlayToggleRequest req, IOverlayHostController host) =>
        {
            host.SetOverlayState(req.Visible, req.Topmost);
            return Results.Json(host.GetStatus());
        }).AddEndpointFilter(LocalOriginFilter.InvokeAsync);

        app.MapPost("/api/app/hotkeys", (HotkeyUpdateRequest req, IOverlayHostController host) =>
        {
            var hk = host.UpdateHotkeys(req.Enabled, req.ToggleVisible, req.ToggleTopmost);
            return Results.Json(hk);
        }).AddEndpointFilter(LocalOriginFilter.InvokeAsync);
    }
}
