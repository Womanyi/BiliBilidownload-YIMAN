using System.Diagnostics;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LianyinBiliDown.UI;

/// <summary>内置预览：使用 B 站官方播放器网页，不下载临时文件；复用登录窗口的 WebView2 会话。</summary>
public sealed class PreviewForm : Form
{
    private readonly MediaInfo _media;
    private readonly EpisodeItem _episode;
    private readonly string _playerUrl;
    private WebView2? _webView;
    private CoreWebView2? _core;
    private readonly LiangButton _browserBtn, _reloadBtn, _closeBtn;
    private readonly TextBlock _status;
    private bool _closing, _ready;
    public bool IsReady => _ready;

    public PreviewForm(MediaInfo media, EpisodeItem episode)
    {
        _media = media;
        _episode = episode;
        _playerUrl = BuildPlayerUrl(media, episode);
        Text = "预览播放 · " + AppInfo.Name;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        ClientSize = new Size(1000, 680);
        BackColor = Theme.Bg;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.None;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        _status = new TextBlock
        {
            Font = Theme.Small, ForeColor = Theme.InkSecondary, BackColor = Theme.Bg,
            Text = "正在准备官方预览播放器…"
        };
        _status.SetBounds(20, 38, ClientSize.Width - 40, 22);
        _browserBtn = new LiangButton { Text = "在浏览器播放", IconGlyph = "\uE774", Style = LiangButtonStyle.Ghost, Font = Theme.SmallBold, Radius = 11 };
        _reloadBtn = new LiangButton { Text = "刷新", IconGlyph = "\uE72C", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        _closeBtn = new LiangButton { Text = "关闭", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        _closeBtn.SetBounds(ClientSize.Width - 20 - 86, ClientSize.Height - 52, 86, 36);
        _reloadBtn.SetBounds(_closeBtn.Left - 88, ClientSize.Height - 52, 80, 36);
        _browserBtn.SetBounds(_reloadBtn.Left - 130, ClientSize.Height - 52, 122, 36);
        _browserBtn.Click += (_, _) => OpenInBrowser();
        _reloadBtn.Click += (_, _) => { try { _webView?.CoreWebView2?.Reload(); } catch { } };
        _closeBtn.Click += (_, _) => Close();
        Controls.AddRange(new Control[] { _status, _browserBtn, _reloadBtn, _closeBtn });
        Shown += async (_, _) => await InitializeAsync();
        FormClosing += (_, _) => _closing = true;
        FormClosed += (_, _) => { try { _webView?.Dispose(); } catch { } };
    }

    private static string BuildPlayerUrl(MediaInfo media, EpisodeItem ep)
    {
        var q = new List<string>();
        var bvid = !string.IsNullOrWhiteSpace(ep.Bvid) ? ep.Bvid : media.Bvid;
        if (!string.IsNullOrWhiteSpace(bvid)) q.Add("bvid=" + Uri.EscapeDataString(bvid));
        if (ep.Aid > 0) q.Add("aid=" + ep.Aid);
        if (ep.Cid > 0) q.Add("cid=" + ep.Cid);
        if (ep.EpId > 0) q.Add("ep_id=" + ep.EpId);
        if (ep.Page > 1) q.Add("p=" + ep.Page);
        q.Add("autoplay=1");
        q.Add("high_quality=1");
        q.Add("danmaku=0");
        q.Add("as_wide=1");
        return "https://player.bilibili.com/player.html?" + string.Join("&", q);
    }

    private async Task InitializeAsync()
    {
        try
        {
            _webView = new WebView2 { DefaultBackgroundColor = Color.White };
            _webView.SetBounds(16, 66, ClientSize.Width - 32, ClientSize.Height - 66 - 62);
            Controls.Add(_webView);
            _webView.SendToBack();
            var runtime = AppPaths.WebViewRuntimeFolder;
            var env = await CoreWebView2Environment.CreateAsync(runtime, AppPaths.WebViewDataDir,
                new CoreWebView2EnvironmentOptions("--lang=zh-CN"));
            if (_closing) return;
            await _webView.EnsureCoreWebView2Async(env);
            if (_closing) return;
            _core = _webView.CoreWebView2;
            _core.Settings.AreDefaultContextMenusEnabled = false;
            _core.Settings.AreDevToolsEnabled = false;
            _core.Settings.IsStatusBarEnabled = false;
            _core.NavigationCompleted += (_, e) =>
            {
                if (_closing) return;
                _ready = e.IsSuccess;
                _status.Text = e.IsSuccess
                    ? "官方播放器已加载；若画面需要登录 / 会员，可直接在播放器内登录或改用浏览器播放。"
                    : "播放器加载失败，可点击“在浏览器播放”。";
                _status.ForeColor = e.IsSuccess ? Theme.InkSecondary : Theme.Warning;
            };
            _webView.Source = new Uri(_playerUrl);
            AppLog.Info("preview: " + _playerUrl);
        }
        catch (Exception ex)
        {
            AppLog.Warn("preview init: " + ex.Message);
            _status.Text = "内嵌播放器启动失败，可点击“在浏览器播放”。";
            _status.ForeColor = Theme.Warning;
            try { _webView?.Dispose(); _webView = null; } catch { }
        }
    }

    private void OpenInBrowser()
    {
        try
        {
            Process.Start(new ProcessStartInfo(_playerUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "无法打开系统浏览器：" + ex.Message + "\n\n" + _playerUrl, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
