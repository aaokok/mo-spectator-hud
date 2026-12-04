using System.IO;
using Microsoft.Web.WebView2.Core;

namespace MoHud.Desktop.WebView;

/// <summary>
/// 全局唯一 CoreWebView2Environment：浮层窗与控制台窗共享同一浏览器/GPU/网络底座，显著降低内存占用。
/// </summary>
public sealed class SharedWebViewHost
{
    private readonly string _userDataDir;
    private Task<CoreWebView2Environment>? _envTask;

    public SharedWebViewHost(string dataDir)
    {
        _userDataDir = Path.Combine(dataDir, "webview2");
        Directory.CreateDirectory(_userDataDir);
    }

    public Task<CoreWebView2Environment> GetEnvironmentAsync()
    {
        _envTask ??= CoreWebView2Environment.CreateAsync(userDataFolder: _userDataDir);
        return _envTask;
    }

    public static bool IsWebView2RuntimeInstalled(out string version)
    {
        try
        {
            version = CoreWebView2Environment.GetAvailableBrowserVersionString();
            return !string.IsNullOrWhiteSpace(version);
        }
        catch
        {
            version = "";
            return false;
        }
    }
}
