using System.ComponentModel;
using System.Windows;
using Microsoft.Web.WebView2.Wpf;
using MoHud.Desktop.WebView;

namespace MoHud.Desktop.Windows;

/// <summary>
/// 按需挂载式控制台窗：关闭至托盘时释放 WebView2 实例节省 ~60MB 内存，唤醒时秒重建且状态不丢。
/// </summary>
public partial class ControlWindow : Window
{
    private readonly SharedWebViewHost _webViewHost;
    private readonly string _controlUrl;
    private readonly Action<string> _log;
    private WebView2? _webView;
    private LayoutEditorWindow? _editorWindow;
    private bool _allowClose;

    public ControlWindow(SharedWebViewHost webViewHost, string controlUrl, Action<string> log)
    {
        InitializeComponent();
        _webViewHost = webViewHost;
        _controlUrl = controlUrl;
        _log = log;
        Loaded += async (_, _) => await EnsureMountedAsync();
    }

    public async void ShowAndFocus()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        await EnsureMountedAsync();
    }

    public void ForceClose()
    {
        _allowClose = true;
        try { _editorWindow?.ForceClose(); } catch { }
        _editorWindow = null;
        UnmountWebView();
        Close();
    }

    private void OpenOrFocusEditorWindow(string url)
    {
        if (_editorWindow is not null)
        {
            _editorWindow.FocusExisting();
            return;
        }
        var win = new LayoutEditorWindow(_webViewHost, url, _log);
        win.Closed += (_, _) =>
        {
            if (ReferenceEquals(_editorWindow, win)) _editorWindow = null;
        };
        _editorWindow = win;
        win.Show();
        win.Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            UnmountWebView();
            _log("控制台已缩至托盘并释放 WebView2 渲染内存");
            return;
        }
        base.OnClosing(e);
    }

    private async Task EnsureMountedAsync()
    {
        if (_webView is not null) return;
        var wv = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(241, 245, 249) };
        HostContainer.Children.Add(wv);
        _webView = wv;
        try
        {
            var env = await _webViewHost.GetEnvironmentAsync();
            await wv.EnsureCoreWebView2Async(env);
            wv.CoreWebView2.Settings.IsStatusBarEnabled = false;
            wv.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)) return;

                if (Uri.TryCreate(_controlUrl, UriKind.Absolute, out var baseUri)
                    && string.Equals(uri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase)
                    && uri.Port == baseUri.Port
                    && uri.AbsolutePath.StartsWith("/control", StringComparison.OrdinalIgnoreCase)
                    && uri.Query.Contains("editor=1", StringComparison.OrdinalIgnoreCase))
                {
                    e.Handled = true;
                    Dispatcher.BeginInvoke(() => OpenOrFocusEditorWindow(uri.AbsoluteUri));
                    return;
                }

                if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                {
                    e.Handled = true;
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri)
                        {
                            UseShellExecute = true
                        });
                    }
                    catch (Exception ex)
                    {
                        _log($"打开外部链接失败: {ex.Message}");
                    }
                }
            };
            wv.Source = new Uri(_controlUrl);
        }
        catch (Exception ex)
        {
            _log($"控制台 WebView2 加载失败: {ex.Message}");
        }
    }

    private void UnmountWebView()
    {
        if (_webView is null) return;
        HostContainer.Children.Remove(_webView);
        _webView.Dispose();
        _webView = null;
    }
}
