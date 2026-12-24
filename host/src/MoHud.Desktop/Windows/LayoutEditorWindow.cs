using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Wpf;
using MoHud.Desktop.WebView;

namespace MoHud.Desktop.Windows;

/// <summary>
/// 独立的可视化画布与特效编辑器窗口：与主导播控制台并行操作，互不阻塞，关闭即释放 WebView2 内存。
/// </summary>
public sealed class LayoutEditorWindow : Window
{
    private readonly SharedWebViewHost _webViewHost;
    private readonly string _editorUrl;
    private readonly Action<string> _log;
    private readonly Grid _container;
    private WebView2? _webView;
    private bool _disposed;

    public LayoutEditorWindow(SharedWebViewHost webViewHost, string editorUrl, Action<string> log)
    {
        _webViewHost = webViewHost;
        _editorUrl = editorUrl;
        _log = log;

        Title = "MO Spectator HUD · 可视化画布与特效编辑器";
        Width = 1440;
        Height = 880;
        MinWidth = 1080;
        MinHeight = 680;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(2, 6, 23));

        _container = new Grid { Background = Background };
        Content = _container;

        Loaded += async (_, _) => await EnsureMountedAsync();
    }

    public void FocusExisting()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public void ForceClose()
    {
        UnmountWebView();
        if (IsLoaded) Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        UnmountWebView();
        base.OnClosing(e);
    }

    private async Task EnsureMountedAsync()
    {
        if (_webView is not null || _disposed) return;
        var wv = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(2, 6, 23) };
        _container.Children.Add(wv);
        _webView = wv;
        try
        {
            var env = await _webViewHost.GetEnvironmentAsync();
            await wv.EnsureCoreWebView2Async(env);
            wv.CoreWebView2.Settings.IsStatusBarEnabled = false;
            wv.CoreWebView2.WindowCloseRequested += (_, _) => Dispatcher.BeginInvoke(Close);
            wv.Source = new Uri(_editorUrl);
        }
        catch (Exception ex)
        {
            _log($"画布编辑器窗口加载失败: {ex.Message}");
        }
    }

    private void UnmountWebView()
    {
        if (_disposed) return;
        _disposed = true;
        if (_webView is null) return;
        _container.Children.Remove(_webView);
        _webView.Dispose();
        _webView = null;
    }
}
