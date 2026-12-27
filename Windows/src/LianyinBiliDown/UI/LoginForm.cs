using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LianyinBiliDown.UI;

/// <summary>内嵌 WebView2 的 B 站网页登录窗口：扫码 / 账号密码 / 系统浏览器 + Cookie 导入。</summary>
public sealed class LoginForm : Form
{
    private readonly IAppHost _host;
    private WebView2 _webView;
    private readonly LiangButton _browserBtn, _pasteBtn, _doneBtn;
    private readonly System.Windows.Forms.Timer _pollTimer;
    private CoreWebView2Environment? _env;
    private CoreWebView2? _core;
    private string _status = "正在打开哔哩哔哩登录页面…";
    private Color _statusColor = Theme.InkSecondary;
    private bool _webReady, _checking, _accepting, _closing;
    private string _lastCheckedCookie = "";
    public UserProfile? LoggedInProfile { get; private set; }
    public bool IsWebReady => _webReady;
    public string CurrentStatus => _status;

    public LoginForm(IAppHost host)
    {
        _host = host;
        Text = "登录哔哩哔哩 · " + AppInfo.Name;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        ClientSize = new Size(780, 880);
        BackColor = Theme.Bg;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.None;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        _webView = new WebView2 { DefaultBackgroundColor = Color.White };
        _browserBtn = new LiangButton { Text = "系统浏览器登录", Style = LiangButtonStyle.Ghost, Font = Theme.SmallBold, Radius = 11 };
        _pasteBtn = new LiangButton { Text = "粘贴 Cookie 登录", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        _doneBtn = new LiangButton { Text = "完成登录", Style = LiangButtonStyle.Primary, Font = Theme.SmallBold, Radius = 11 };
        Controls.AddRange(new Control[] { _webView, _browserBtn, _pasteBtn, _doneBtn });

        _browserBtn.Click += (_, _) => OpenSystemBrowser();
        _pasteBtn.Click += async (_, _) => await PasteCookieAsync();
        _doneBtn.Click += async (_, _) => await TryAcceptAsync(manual: true);

        _pollTimer = new System.Windows.Forms.Timer { Interval = 1300 };
        _pollTimer.Tick += async (_, _) => await TryAcceptAsync(manual: false);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        LayoutControls();
        await InitializeWebViewAsync();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutControls();
    }

    private void LayoutControls()
    {
        if (_webView is null || _browserBtn is null || _pasteBtn is null || _doneBtn is null) return;
        var footer = 62;
        _webView.SetBounds(16, 70, ClientSize.Width - 32, ClientSize.Height - 70 - footer);
        var by = ClientSize.Height - footer + 13;
        _browserBtn.SetBounds(18, by, 134, 36);
        _pasteBtn.SetBounds(158, by, 136, 36);
        _doneBtn.SetBounds(ClientSize.Width - 18 - 108, by, 108, 36);
    }

    private void SetStatus(string text, Color? color = null)
    {
        _status = text;
        _statusColor = color ?? Theme.InkSecondary;
        if (IsHandleCreated) Invalidate(new Rectangle(0, 0, ClientSize.Width, 70));
    }

    private async Task InitializeWebViewAsync()
    {
        var runtimeFolder = AppPaths.WebViewRuntimeFolder;
        Directory.CreateDirectory(AppPaths.WebViewDataDir);
        var ok = await TryInitializeWithAsync(runtimeFolder);
        if (!ok && !_closing && runtimeFolder is not null)
        {
            // 内置固定版启动失败时，回退到系统已安装的 Evergreen 运行时并重新创建控件
            AppLog.Info("webview2: bundled runtime failed, falling back to system Evergreen runtime");
            try { _webView.Dispose(); } catch { }
            _webView = new WebView2 { DefaultBackgroundColor = Color.White };
            Controls.Add(_webView);
            _webView.SendToBack();
            LayoutControls();
            _core = null; _env = null; _webReady = false;
            ok = await TryInitializeWithAsync(null);
        }
        if (!ok)
        {
            if (_closing) return;
            SetStatus("内嵌登录页启动失败，请用下方“系统浏览器登录”或“粘贴 Cookie 登录”", Theme.Warning);
            _webView.Visible = false;
        }
        _closing = false;
    }

    private async Task<bool> TryInitializeWithAsync(string? runtimeFolder)
    {
        try
        {
            var options = new CoreWebView2EnvironmentOptions("--lang=zh-CN");
            var env = await CoreWebView2Environment.CreateAsync(runtimeFolder, AppPaths.WebViewDataDir, options);
            AppLog.Info($"webview2 environment created runtime={(runtimeFolder ?? "system-evergreen")} browserVersion={env.BrowserVersionString}");
            if (_closing) return false;
            await _webView.EnsureCoreWebView2Async(env);
            if (_closing) return false;
            _env = env;
            _core = _webView.CoreWebView2;
            _core.Settings.AreDefaultContextMenusEnabled = false;
            _core.Settings.AreDevToolsEnabled = false;
            _core.Settings.IsStatusBarEnabled = false;
            _core.Settings.IsZoomControlEnabled = true;
            _webView.ZoomFactor = 0.88;
            _core.NavigationCompleted += (_, e) =>
            {
                if (_closing) return;
                AppLog.Info($"login webview navigation ok={e.IsSuccess} status={e.WebErrorStatus}");
                if (!e.IsSuccess) SetStatus("登录页加载遇到问题，可点击下方“系统浏览器登录”。", Theme.Warning);
                else SetStatus("请在上方网页扫码或登录；成功后会自动识别并保存登录状态♪");
            };
            _core.SourceChanged += async (_, _) => { if (_webReady) await TryAcceptAsync(false); };
            _webReady = true;
            SetStatus("正在打开哔哩哔哩登录页面…");
            _webView.Source = new Uri("https://passport.bilibili.com/login");
            AppLog.Info($"webview2 ready runtime={(runtimeFolder ?? "system-evergreen")} version={env.BrowserVersionString}");
            _pollTimer.Start();
            _webView.Focus();
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"WebView2 init (runtime={runtimeFolder ?? "system-evergreen"}): {ex.Message}");
            return false;
        }
    }

    private async Task<string> ReadCookieHeaderAsync()
    {
        if (_core is null) return "";
        var pairs = new List<KeyValuePair<string, string>>();
        foreach (var uri in new[] { "https://www.bilibili.com", "https://passport.bilibili.com" })
        {
            try
            {
                var list = await _core.CookieManager.GetCookiesAsync(uri);
                foreach (var c in list)
                {
                    if (string.IsNullOrWhiteSpace(c.Name) || string.IsNullOrEmpty(c.Value)) continue;
                    pairs.Add(new KeyValuePair<string, string>(c.Name, c.Value));
                }
            }
            catch { }
        }
        return CookieParser.BuildFromPairs(pairs);
    }

    private async Task TryAcceptAsync(bool manual)
    {
        if (_accepting || _closing) return;
        if (!_webReady)
        {
            if (manual) SetStatus("内嵌登录页尚未就绪，请稍候或使用系统浏览器登录。", Theme.Warning);
            return;
        }
        if (_checking) return;
        _checking = true;
        try
        {
            var cookie = await ReadCookieHeaderAsync();
            if (string.IsNullOrEmpty(cookie))
            {
                if (manual) SetStatus("还没有检测到登录信息，请先在上方网页完成登录哦♪", Theme.InkSecondary);
                return;
            }
            if (!manual && cookie == _lastCheckedCookie) return;
            _lastCheckedCookie = cookie;
            SetStatus("已检测到登录信息，正在验证账号…", Theme.AccentDeep);
            var profile = await _host.Api.ValidateCookieAsync(cookie);
            if (_closing) return;
            if (profile.IsLogin)
            {
                _accepting = true;
                _pollTimer.Stop();
                _host.Credentials.Save(cookie, profile.Name);
                LoggedInProfile = profile;
                AppLog.Info($"login ok: {profile.Name}");
                DialogResult = DialogResult.OK;
                Close();
            }
            else
            {
                _lastCheckedCookie = "";
                SetStatus("还没有完成登录哦，扫码或输入账号密码后会自动识别♪", Theme.InkSecondary);
            }
        }
        catch (Exception ex)
        {
            _lastCheckedCookie = "";
            if (manual) SetStatus("验证账号时遇到问题：" + ex.Message, Theme.Warning);
            else SetStatus("等待账号验证中…若网页已登录，可点击“完成登录”。", Theme.InkSecondary);
        }
        finally { _checking = false; }
    }

    private void OpenSystemBrowser()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://passport.bilibili.com/login") { UseShellExecute = true });
            SetStatus("已在系统浏览器打开登录页；登录完成后，请点击“粘贴 Cookie 登录”。", Theme.InkSecondary);
        }
        catch (Exception ex) { SetStatus("无法打开系统浏览器：" + ex.Message, Theme.Warning); }
    }

    private async Task PasteCookieAsync()
    {
        using var dlg = new CookieImportDialog();
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var cookie = CookieParser.Normalize(dlg.RawText);
        if (string.IsNullOrEmpty(cookie))
        {
            SetStatus("没有识别到 SESSDATA 登录 Cookie，请确认复制了完整的浏览器 Cookie。", Theme.Warning);
            return;
        }
        SetStatus("正在验证导入的 Cookie…", Theme.AccentDeep);
        try
        {
            var profile = await _host.Api.ValidateCookieAsync(cookie);
            if (profile.IsLogin)
            {
                _accepting = true;
                _pollTimer.Stop();
                _host.Credentials.Save(cookie, profile.Name);
                LoggedInProfile = profile;
                AppLog.Info($"login ok (cookie import): {profile.Name}");
                DialogResult = DialogResult.OK;
                Close();
            }
            else SetStatus("这个 Cookie 已失效或不是登录态，请登录后重新复制。", Theme.Warning);
        }
        catch (Exception ex) { SetStatus("验证 Cookie 失败：" + ex.Message, Theme.Warning); }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _closing = true;
        _pollTimer.Stop();
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        try { _pollTimer.Dispose(); _webView.Dispose(); } catch { }
        base.OnFormClosed(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        // 顶部渐变细条
        using (var bar = new LinearGradientBrush(new RectangleF(0, 0, ClientSize.Width, 4), Theme.Accent, Theme.AccentEnd, 0f)) g.FillRectangle(bar, 0, 0, ClientSize.Width, 4);
        Theme.Text(g, "登录哔哩哔哩", Theme.H2, Theme.Ink, new Rectangle(20, 10, 300, 30), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        var tag = "安全网页登录 · 仅同步可用档位";
        var tw = Theme.Measure(tag, Theme.Small).Width;
        Theme.Text(g, tag, Theme.Small, Theme.InkMuted, new Rectangle(ClientSize.Width - tw - 22, 12, tw + 4, 26), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        Theme.Text(g, _status, Theme.Small, _statusColor, new Rectangle(21, 40, ClientSize.Width - 42, 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        using (var line = new Pen(Theme.Border, 1f)) g.DrawLine(line, 0, 68, ClientSize.Width, 68);
        using (var line = new Pen(Theme.Border, 1f)) g.DrawLine(line, 0, ClientSize.Height - 62, ClientSize.Width, ClientSize.Height - 62);
    }
}

internal sealed class CookieImportDialog : Form
{
    public string RawText => _box.Text.Trim();
    private readonly TextBox _box;

    public CookieImportDialog()
    {
        Text = "粘贴 Cookie 登录";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        ClientSize = new Size(580, 390);
        BackColor = Theme.Bg;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.None;

        var title = new TextBlock { Text = "粘贴浏览器 Cookie 或 cookies.txt", Font = Theme.H2, ForeColor = Theme.Ink, BackColor = Theme.Bg, Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding };
        title.SetBounds(22, 14, 530, 34);
        var hint = new TextBlock
        {
            Text = "在已登录 B 站的浏览器中复制 Cookie（需包含 SESSDATA），或粘贴 Netscape 格式的 cookies.txt。凭据仅保存在本机，并会用 Windows DPAPI 加密。",
            Font = Theme.Small, ForeColor = Theme.InkSecondary, BackColor = Theme.Bg,
            Flags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak
        };
        hint.SetBounds(23, 48, 534, 44);
        var panel = new Panel { BackColor = Theme.Surface, Padding = new Padding(0) };
        panel.SetBounds(22, 98, 536, 222);
        _box = new TextBox
        {
            Multiline = true, BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Ink,
            Font = new Font("Consolas", 9.5f, FontStyle.Regular, GraphicsUnit.Point), ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true, AcceptsTab = false, PlaceholderText = "SESSDATA=...; bili_jct=...; DedeUserID=...;"
        };
        _box.SetBounds(14, 12, 508, 198);
        panel.Controls.Add(_box);
        panel.Resize += (_, _) => _box.SetBounds(14, 12, panel.Width - 28, panel.Height - 24);

        var cancel = new LiangButton { Text = "取消", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        var ok = new LiangButton { Text = "验证并登录", Style = LiangButtonStyle.Primary, Font = Theme.SmallBold, Radius = 11 };
        cancel.SetBounds(324, 336, 96, 36);
        ok.SetBounds(430, 336, 128, 36);
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        ok.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        Controls.AddRange(new Control[] { title, hint, panel, cancel, ok });
        Shown += (_, _) => _box.Focus();
    }
}
