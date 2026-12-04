using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using MoHud.Contracts;
using MoHud.Server.Diagnostics;
using MoHud.Server.Endpoints;
using MoHud.Server.Services;
using MoHud.Server.State;

namespace MoHud.Server;

public sealed record HudServerPaths(
    string AssetsDir,
    string OverlayDistDir,
    string ConsoleDistDir,
    string DataDir);

/// <summary>
/// 内嵌 ASP.NET Core 本地服务：端口自适应（8770..8790）、SSE 网关与静态资源分级缓存。
/// </summary>
public sealed class HudWebServer : IAsyncDisposable
{
    private WebApplication? _app;
    private SnapshotRecorderService? _ownedDiagnostics;
    private SnapshotHub? _ownedObserverHub;
    private Guid? _ownedObserverId;
    private UpdateCheckService? _ownedUpdater;

    public int Port { get; private set; }
    public string BaseUrl => $"http://127.0.0.1:{Port}";

    public async Task<int> StartAsync(
        HudServerPaths paths,
        SnapshotHub snapshotHub,
        ControlStore controlStore,
        AppLogStore logStore,
        IOverlayHostController hostController,
        int preferredPort = 8770,
        int maxPort = 8790,
        SnapshotRecorderService? diagnostics = null,
        UpdateCheckService? updateChecker = null)
    {
        SnapshotRecorderService activeDiagnostics;
        if (diagnostics is not null)
        {
            activeDiagnostics = diagnostics;
        }
        else
        {
            _ownedDiagnostics = new SnapshotRecorderService(paths.DataDir, logStore);
            _ownedObserverHub = snapshotHub;
            _ownedObserverId = snapshotHub.RegisterObserver(_ownedDiagnostics);
            activeDiagnostics = _ownedDiagnostics;
        }

        UpdateCheckService activeUpdater;
        if (updateChecker is not null)
        {
            activeUpdater = updateChecker;
        }
        else
        {
            _ownedUpdater = new UpdateCheckService();
            activeUpdater = _ownedUpdater;
        }

        Exception? lastErr = null;
        for (int port = preferredPort; port <= maxPort; port++)
        {
            WebApplication? app = null;
            try
            {
                app = BuildApp(port, paths, snapshotHub, controlStore, logStore, hostController, activeDiagnostics, activeUpdater);
                await app.StartAsync();
                _app = app;
                Port = port;
                logStore.Add($"HTTP/SSE 服务就绪: {BaseUrl}");
                return port;
            }
            catch (Exception ex)
            {
                lastErr = ex;
                if (app is not null) await app.DisposeAsync();
            }
        }
        await DisposeOwnedServicesAsync().ConfigureAwait(false);
        throw new InvalidOperationException($"端口 {preferredPort}-{maxPort} 全部不可用", lastErr);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            var app = _app;
            _app = null;
            try
            {
                using var stopCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(800));
                await app.StopAsync(stopCts.Token).ConfigureAwait(false);
            }
            catch { }
            try
            {
                await app.DisposeAsync().ConfigureAwait(false);
            }
            catch { }
        }
        await DisposeOwnedServicesAsync().ConfigureAwait(false);
    }

    private async ValueTask DisposeOwnedServicesAsync()
    {
        if (_ownedObserverHub is not null && _ownedObserverId is Guid id)
        {
            _ownedObserverHub.UnregisterObserver(id);
            _ownedObserverHub = null;
            _ownedObserverId = null;
        }
        if (_ownedDiagnostics is not null)
        {
            var diag = _ownedDiagnostics;
            _ownedDiagnostics = null;
            try { await diag.DisposeAsync().ConfigureAwait(false); } catch { }
        }
        if (_ownedUpdater is not null)
        {
            var updater = _ownedUpdater;
            _ownedUpdater = null;
            try { updater.Dispose(); } catch { }
        }
    }

    private static WebApplication BuildApp(
        int port,
        HudServerPaths paths,
        SnapshotHub snapshotHub,
        ControlStore controlStore,
        AppLogStore logStore,
        IOverlayHostController hostController,
        SnapshotRecorderService diagnostics,
        UpdateCheckService updateChecker)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, port));

        builder.Services.AddSingleton(snapshotHub);
        builder.Services.AddSingleton(controlStore);
        builder.Services.AddSingleton(logStore);
        builder.Services.AddSingleton(hostController);
        builder.Services.AddSingleton(diagnostics);
        builder.Services.AddSingleton(updateChecker);

        var app = builder.Build();

        var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var devOrigins = (Environment.GetEnvironmentVariable("MOHUD_DEV_ORIGINS") ?? "")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(LocalOriginFilter.IsLoopbackOrigin).ToHashSet(StringComparer.OrdinalIgnoreCase);
        app.Use(async (ctx, next) =>
        {
            var host = ctx.Request.Host;
            if (host.Port != ctx.Connection.LocalPort || !LocalOriginFilter.IsLoopbackHost(host.Host))
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            string origin = ctx.Request.Headers.Origin.ToString();
            bool dev = devOrigins.Contains(origin);
            bool trustedOrigin = dev || string.Equals(origin, $"http://{host.Value}", StringComparison.OrdinalIgnoreCase);
            if (dev)
            {
                ctx.Response.Headers.AccessControlAllowOrigin = origin;
                ctx.Response.Headers.Vary = "Origin";
                if (HttpMethods.IsOptions(ctx.Request.Method))
                {
                    ctx.Response.Headers.AccessControlAllowMethods = "GET, POST";
                    ctx.Response.Headers.AccessControlAllowHeaders = "Content-Type, X-MoHud-Write-Token";
                    ctx.Response.StatusCode = StatusCodes.Status204NoContent;
                    return;
                }
            }

            bool api = ctx.Request.Path.StartsWithSegments("/api");
            bool tokenRequest = ctx.Request.Path == "/api/app/write-token";
            if (api && (tokenRequest || !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method)))
            {
                if ((ctx.Request.Headers.ContainsKey("Origin") && !trustedOrigin) ||
                    (!tokenRequest && !LocalOriginFilter.HasWriteToken(ctx.Request, token)))
                {
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
            }
            await next();
        });
        app.MapGet("/api/app/write-token", (HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Json(new { token });
        });

        app.MapLiveEndpoints();
        app.MapControlAndAppEndpoints();
        app.MapDiagnosticsEndpoints();

        // 共享静态资源（图标长缓存 immutable，元数据字典 no-cache）
        MapStaticDir(app, Path.Combine(paths.AssetsDir, "icons"), "/icons", "public, max-age=86400, immutable");
        MapStaticDir(app, Path.Combine(paths.AssetsDir, "flags"), "/flags", "public, max-age=86400, immutable");
        MapStaticDir(app, Path.Combine(paths.AssetsDir, "custom_icons"), "/custom_icons", "no-cache");
        MapStaticDir(app, Path.Combine(paths.AssetsDir, "data"), "/data", "no-cache");

        // React 前端双应用静态托管（/overlay 与 /control）
        MapSpaDir(app, paths.OverlayDistDir, "/overlay");
        MapSpaDir(app, paths.ConsoleDistDir, "/control");

        app.MapGet("/", () => Results.Redirect("/control"));
        app.MapGet("/favicon.ico", () => Results.NoContent());

        return app;
    }

    private static void MapStaticDir(WebApplication app, string dir, string requestPath, string cacheControl)
    {
        if (!Directory.Exists(dir)) return;
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(dir),
            RequestPath = requestPath,
            OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = cacheControl
        });
    }

    private static void MapSpaDir(WebApplication app, string distDir, string routePrefix)
    {
        if (!Directory.Exists(distDir))
        {
            app.MapGet(routePrefix, () => Results.Text(
                $"前端尚未构建（缺少 {distDir}），请运行 scripts/build_all.ps1 或使用 Vite 开发服务器。",
                "text/plain; charset=utf-8",
                statusCode: StatusCodes.Status503ServiceUnavailable));
            return;
        }

        var provider = new PhysicalFileProvider(distDir);
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = provider,
            RequestPath = routePrefix,
            OnPrepareResponse = ctx =>
            {
                bool hashed = ctx.File.Name.Contains('-') && (ctx.File.Name.EndsWith(".js") || ctx.File.Name.EndsWith(".css"));
                ctx.Context.Response.Headers.CacheControl = hashed
                    ? "public, max-age=31536000, immutable"
                    : "no-cache, no-store, must-revalidate";
            }
        });

        app.MapGet(routePrefix, (HttpContext ctx) =>
        {
            string indexPath = Path.Combine(distDir, "index.html");
            if (!File.Exists(indexPath)) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
            ctx.Response.Headers.Pragma = "no-cache";
            ctx.Response.Headers.Expires = "0";
            return Results.File(indexPath, "text/html; charset=utf-8");
        });
    }
}
