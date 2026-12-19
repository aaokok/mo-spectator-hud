using System.Windows;
using System.Windows.Interop;
using MoHud.Desktop.WebView;
using MoHud.Desktop.Win32;

namespace MoHud.Desktop.Windows;

/// <summary>
/// 透明点击穿透浮层窗：加载与 OBS 浏览器源同源的 React 渲染核，不抢占游戏焦点。
/// </summary>
public partial class OverlayWindow : Window
{
    private readonly SharedWebViewHost _webViewHost;
    private readonly string _overlayUrl;
    private bool _initialized;
    private PhysicalRect? _client;

    public nint Hwnd { get; private set; }

    public OverlayWindow(SharedWebViewHost webViewHost, string overlayUrl)
    {
        InitializeComponent();
        _webViewHost = webViewHost;
        _overlayUrl = overlayUrl;
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoadedAsync;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        Hwnd = new WindowInteropHelper(this).Handle;
        WindowInterop.ApplyClickThroughOverlayStyle(Hwnd);
    }

    private async void OnLoadedAsync(object sender, RoutedEventArgs e)
    {
        if (_initialized) return;
        _initialized = true;
        try
        {
            var env = await _webViewHost.GetEnvironmentAsync();
            await WebView.EnsureCoreWebView2Async(env);
            WebView.DefaultBackgroundColor = System.Drawing.Color.Transparent;
            WebView.ZoomFactor = 1.0;
            WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            WebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            WebView.CoreWebView2.Settings.IsZoomControlEnabled = false;
            WebView.NavigationCompleted += (_, _) => PublishClientSize();
            WebView.Source = new Uri(_overlayUrl);
        }
        catch { }
    }

    public void ForceClose()
    {
        try { WebView.Dispose(); } catch { }
        try { Close(); } catch { }
    }

    private void PublishClientSize()
    {
        if (_client is not { } rect || WebView.CoreWebView2 is not { } browser) return;
        browser.PostWebMessageAsJson(System.Text.Json.JsonSerializer.Serialize(
            new { type = "hud-client-size", width = rect.Width, height = rect.Height }));
    }

    public bool ApplyPhysicalBounds(PhysicalRect rect)
    {
        if (Hwnd == 0 || rect.Width <= 0 || rect.Height <= 0) return false;
        // Keep WPF's layout in sync with the native window. Otherwise on
        // re-show WebView2 can retain the previous match's viewport size.
        double dpi = WindowInterop.GetDpiScale(Hwnd);
        Width = rect.Width / dpi;
        Height = rect.Height / dpi;
        if (!WindowInterop.SetOverlayBounds(Hwnd, rect)) return false;
        var previous = _client;
        _client = rect;
        if (previous?.Width != rect.Width || previous?.Height != rect.Height)
            PublishClientSize();
        return true;
    }

    public void ApplyVisibility(bool visible, bool topmost)
    {
        Topmost = topmost;
        if (visible)
        {
            if (!IsVisible) Show();
            if (Hwnd != 0) WindowInterop.ShowNoActivate(Hwnd, topmost);
        }
        else if (IsVisible)
        {
            Hide();
        }
    }
}
