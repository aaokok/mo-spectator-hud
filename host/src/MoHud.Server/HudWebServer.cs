using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using MoHud.Contracts;
using MoHud.Server.Endpoints;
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

    public int Port { get; private set; }
    public string BaseUrl => $"http://127.0.0.1:{Port}";

    public async Task<int> StartAsync(
        HudServerPaths paths,
        SnapshotHub snapshotHub,
        ControlStore controlStore,
        AppLogStore logStore,
        IOverlayHostController hostController,
        int preferredPort = 8770,
        int maxPort = 8790)
    {
        Exception? lastErr = null;
        for (int port = preferredPort; port <= maxPort; port++)
        {
            try
            {
                var app = BuildApp(port, paths, snapshotHub, controlStore, logStore, hostController);
                await app.StartAsync();
                _app = app;
                Port = port;
                logStore.Add($"HTTP/SSE 服务就绪: {BaseUrl}");
                return port;
            }
            catch (Exception ex)
            {
                lastErr = ex;
            }
        }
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
    }

    private static WebApplication BuildApp(
        int port,
        HudServerPaths paths,
        SnapshotHub snapshotHub,
        ControlStore controlStore,
        AppLogStore logStore,
        IOverlayHostController hostController)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, port));

        builder.Services.AddSingleton(snapshotHub);
        builder.Services.AddSingleton(controlStore);
        builder.Services.AddSingleton(logStore);
        builder.Services.AddSingleton(hostController);

        var app = builder.Build();

        // 本地前端开发服务器（Vite）跨域调试支持
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Headers.TryGetValue("Origin", out var origin) &&
                LocalOriginFilter.IsTrustedLocalOrigin(origin.ToString()))
            {
                ctx.Response.Headers.AccessControlAllowOrigin = origin;
                ctx.Response.Headers.AccessControlAllowMethods = "GET, POST, OPTIONS";
                ctx.Response.Headers.AccessControlAllowHeaders = "Content-Type";
                if (HttpMethods.IsOptions(ctx.Request.Method))
                {
                    ctx.Response.StatusCode = StatusCodes.Status204NoContent;
                    return;
                }
            }
            await next();
        });

        app.MapLiveEndpoints();
        app.MapControlAndAppEndpoints();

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
