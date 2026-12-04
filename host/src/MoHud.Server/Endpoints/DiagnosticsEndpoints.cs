using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using MoHud.Contracts;
using MoHud.Server.Diagnostics;

namespace MoHud.Server.Endpoints;

/// <summary>
/// 快照诊断与抓拍接口（/api/diagnostics/*）：独立路由文件，与导播广播接口解耦。
/// </summary>
public static class DiagnosticsEndpoints
{
    public static void MapDiagnosticsEndpoints(this WebApplication app)
    {
        app.MapGet("/api/diagnostics/status", (SnapshotRecorderService recorder) =>
            Results.Json(recorder.GetStatus()));

        app.MapPost("/api/diagnostics/config", (DiagnosticsConfigPatch patch, SnapshotRecorderService recorder) =>
        {
            recorder.UpdateConfig(patch);
            return Results.Json(recorder.GetStatus());
        });

        app.MapPost("/api/diagnostics/capture", async (
            DiagnosticCaptureRequest? req,
            SnapshotRecorderService recorder,
            CancellationToken ct) =>
        {
            var result = await recorder.CaptureAsync(req ?? new DiagnosticCaptureRequest(), ct).ConfigureAwait(false);
            return result.Ok
                ? Results.Json(result)
                : Results.Json(result, statusCode: StatusCodes.Status409Conflict);
        });

        app.MapPost("/api/diagnostics/open-dir", (IOverlayHostController host) =>
        {
            host.OpenDiagnosticsFolder();
            return Results.NoContent();
        });
    }
}
