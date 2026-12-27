using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

public sealed class MainForm : Form, IAppHost
{
    private readonly NavSidebar _sidebar;
    private readonly Panel _content;
    private readonly WindowBar _windowBar;
    private readonly Panel _pageHost;
    private readonly AccountChip _accountChip;
    private readonly DownloadPage _downloadPage;
    private readonly QueuePage _queuePage;
    private readonly DownloadedFilesPage _downloadedPage;
    private readonly SettingsPage _settingsPage;
    private readonly AboutPage _aboutPage;
    private readonly LibraryPage _libraryPage;
    private readonly System.Windows.Forms.Timer _uiTimer;
    private readonly List<HttpClient> _retiredClients = new();

    private AppSettings _settings;
    private CredentialStore _credentials;
    private UserProfile? _profile;
    private HttpClient _apiHttp;
    private HttpClient _imageHttp;
    private HttpClient _downloadHttp;
    private BiliApiClient _api;
    private ImageLoader _images;
    private TaskManager _tasks;
    private string _currentPage = "download";
    private bool _loginOpen;
    private int _accountVersion;
    private Task<bool> _accountInitTask = Task.FromResult(true);

    public BiliApiClient Api => _api;
    public TaskManager Tasks => _tasks;
    public ImageLoader Images => _images;
    public CredentialStore Credentials => _credentials;
    public AppSettings Settings => _settings;
    internal DownloadPage PageDownload => _downloadPage;
    internal QueuePage PageQueue => _queuePage;
    internal DownloadedFilesPage PageDownloaded => _downloadedPage;
    internal LibraryPage PageLibrary => _libraryPage;
    internal Task<bool> WaitAccountReadyAsync() => _accountInitTask;
    internal LoginForm OpenLoginModeless() { var dlg = new LoginForm(this); dlg.Show(this); return dlg; }
    internal string AccountChipDebug => $"bounds={_accountChip.Bounds} visible={_accountChip.Visible} parent={_accountChip.Parent?.GetType().Name} content={_content.Bounds} bar={_windowBar.Bounds} z={_accountChip.Parent?.Controls.GetChildIndex(_accountChip)}";

    public MainForm()
    {
        AppPaths.EnsureDirectories();
        TaskManager.CleanStaleTemp();

        _settings = SettingsStore.Load();
        _credentials = new CredentialStore();
        _credentials.Load();

        _apiHttp = HttpClientFactory.Create(_settings);
        _imageHttp = HttpClientFactory.Create(_settings);
        _downloadHttp = HttpClientFactory.Create(_settings, forDownload: true);
        _api = new BiliApiClient(_apiHttp, _credentials);
        _images = new ImageLoader(_imageHttp);
        _tasks = new TaskManager();
        _tasks.Initialize(_downloadHttp, () => _settings, ResolvePlanAsync);
        _tasks.TaskCompleted += t =>
        {
            AppLog.Info("completed event: " + t.DisplayTitle);
            try
            {
                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            _downloadPage.RefreshFilesSummary();
                            if (_currentPage == "downloaded") _downloadedPage.RefreshFiles();
                        }
                        catch { }
                    }));
                }
            }
            catch { }
        };
        _tasks.TaskFailed += (t, error) => AppLog.Warn("failed event: " + t.DisplayTitle + " | " + error);

        Text = AppInfo.Name;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1200, 810);
        MinimumSize = new Size(1040, 720);
        BackColor = Theme.Bg;
        ForeColor = Theme.Ink;
        FormBorderStyle = FormBorderStyle.None;
        KeyPreview = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        AutoScaleMode = AutoScaleMode.None;

        _content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
        _windowBar = new WindowBar { Dock = DockStyle.Top, Tagline = "把喜欢的画面与声音，轻轻收进记忆里 ♪" };
        _pageHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };

        _downloadPage = new DownloadPage(this);
        _queuePage = new QueuePage(this);
        _downloadedPage = new DownloadedFilesPage(this);
        _settingsPage = new SettingsPage(this);
        _aboutPage = new AboutPage(this);
        _libraryPage = new LibraryPage(this);
        _pageHost.Controls.AddRange(new Control[] { _downloadPage, _queuePage, _downloadedPage, _libraryPage, _settingsPage, _aboutPage });

        _accountChip = new AccountChip();
        _content.Controls.Add(_pageHost);
        _content.Controls.Add(_windowBar);

        _sidebar = new NavSidebar { Dock = DockStyle.Left };
        Controls.Add(_content);
        Controls.Add(_sidebar);
        Controls.Add(_accountChip);
        _accountChip.BringToFront();

        _sidebar.NavChanged += Navigate;
        _windowBar.MinimizeRequested += () => WindowState = FormWindowState.Minimized;
        _windowBar.MaximizeRequested += ToggleMaximize;
        _windowBar.CloseRequested += Close;
        _windowBar.DragRequested += StartDrag;
        _accountChip.Click += OnAccountChipClick;

        _content.Resize += (_, _) => LayoutOverlay();
        Resize += (_, _) => { UpdateWindowRegion(); _windowBar.IsMaximized = WindowState == FormWindowState.Maximized; _windowBar.Invalidate(); LayoutOverlay(); };
        Load += async (_, _) => { LayoutOverlay(); await _accountInitTask; };
        FormClosing += OnMainFormClosing;
        FormClosed += (_, _) => CleanupOnClose();

        _uiTimer = new System.Windows.Forms.Timer { Interval = 450 };
        _uiTimer.Tick += (_, _) => OnUiTick();
        _uiTimer.Start();

        Navigate("download");
        _accountInitTask = InitializeAccountAsync();
    }

    private void LayoutOverlay()
    {
        if (_content is null || _accountChip is null) return;
        _accountChip.SetBounds(_content.Left + _content.ClientSize.Width - _accountChip.Width - 16, _content.Top + _windowBar.Height + 10, _accountChip.Width, _accountChip.Height);
        _accountChip.BringToFront();
    }

    private void UpdateWindowRegion()
    {
        try
        {
            if (WindowState != FormWindowState.Normal) { if (Region is not null) { Region = null; } return; }
            using var path = Theme.Round(new RectangleF(0, 0, Width, Height), 14);
            var old = Region;
            Region = new Region(path);
            old?.Dispose();
        }
        catch { }
    }

    private void ToggleMaximize()
    {
        if (WindowState == FormWindowState.Normal)
        {
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            WindowState = FormWindowState.Maximized;
        }
        else WindowState = FormWindowState.Normal;
        _windowBar.IsMaximized = WindowState == FormWindowState.Maximized;
        _windowBar.Invalidate();
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private void StartDrag()
    {
        try
        {
            if (WindowState == FormWindowState.Maximized)
            {
                var cursor = Cursor.Position;
                var ratio = (cursor.X - Left) / (double)Math.Max(1, Width);
                WindowState = FormWindowState.Normal;
                Left = cursor.X - (int)(Width * Math.Clamp(ratio, 0.1, 0.9));
                Top = cursor.Y - 22;
                _windowBar.IsMaximized = false;
                _windowBar.Invalidate();
            }
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
        }
        catch { }
    }

    private const int WM_NCHITTEST = 0x84;
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
        {
            var lp = (long)m.LParam;
            var sx = unchecked((short)(lp & 0xFFFF));
            var sy = unchecked((short)((lp >> 16) & 0xFFFF));
            var p = PointToClient(new Point(sx, sy));
            const int edge = 7;
            var left = p.X <= edge; var right = p.X >= ClientSize.Width - edge;
            var top = p.Y <= edge; var bottom = p.Y >= ClientSize.Height - edge;
            if (left || right || top || bottom)
            {
                int ht = 0;
                if (left && top) ht = 13; else if (right && top) ht = 14; else if (left && bottom) ht = 16; else if (right && bottom) ht = 17;
                else if (left) ht = 10; else if (right) ht = 11; else if (top) ht = 12; else if (bottom) ht = 15;
                if (ht != 0) { m.Result = (IntPtr)ht; return; }
            }
        }
        base.WndProc(ref m);
    }

    // ------------------------------------------------------------------ IAppHost

    public void Navigate(string key)
    {
        _currentPage = key;
        _sidebar.SelectedKey = key;
        _downloadPage.Visible = key == "download";
        _queuePage.Visible = key == "queue";
        _downloadedPage.Visible = key == "downloaded";
        _libraryPage.Visible = key == "library";
        _settingsPage.Visible = key == "settings";
        _aboutPage.Visible = key == "about";
        if (key == "queue") _queuePage.RefreshFromManager();
        else if (key == "downloaded") _downloadedPage.OnShown();
        else if (key == "download") _downloadPage.RefreshFilesSummary();
        else if (key == "library") _libraryPage.OnAccountChanged();
        else if (key == "settings") _settingsPage.ReloadFromHost();
        Invalidate();
    }

    public async Task OpenDownloadLinkAsync(string link)
    {
        Navigate("download");
        await _downloadPage.LoadLinkAsync(link);
    }

    public void ShowLogin()
    {
        if (_loginOpen) return;
        _loginOpen = true;
        try
        {
            using var dlg = new LoginForm(this);
            var res = dlg.ShowDialog(this);
            if (res == DialogResult.OK && dlg.LoggedInProfile is not null)
            {
                _ = CompleteLoginAsync(dlg.LoggedInProfile);
            }
        }
        finally { _loginOpen = false; }
    }

    private async Task CompleteLoginAsync(UserProfile profile)
    {
        try
        {
            await ApplyAccountAsync(profile);
            _downloadPage.OnAccountChanged();
            _libraryPage.OnAccountChanged();
        }
        catch (Exception ex) { AppLog.Warn("apply login: " + ex.Message); }
    }

    private async Task<bool> InitializeAccountAsync()
    {
        if (!_credentials.HasCookie)
        {
            _accountChip.SetAccount(null, null);
            try { await _api.RefreshNavAsync(); } catch { /* 网络问题不影响进入界面 */ }
            return true;
        }
        _accountChip.SetAccount(null, null, true);
        try
        {
            var p = await _api.RefreshNavAsync();
            if (p.IsLogin) await ApplyAccountAsync(p);
            else { _credentials.Clear(); _profile = null; _accountChip.SetAccount(null, null); }
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("startup account: " + ex.Message);
            _accountChip.SetAccount(null, null);
            return false;
        }
    }

    private async Task ApplyAccountAsync(UserProfile profile)
    {
        var ver = ++_accountVersion;
        _profile = profile;
        _accountChip.SetAccount(profile, null, false);
        try
        {
            var img = await _images.LoadAsync(profile.Face);
            if (ver == _accountVersion && !IsDisposed && profile.IsLogin) _accountChip.SetAccount(profile, img);
        }
        catch { }
    }

    private void OnAccountChipClick(object? sender, EventArgs e)
    {
        if (_profile?.IsLogin == true && _credentials.HasCookie)
        {
            var menu = new ContextMenuStrip
            {
                ShowImageMargin = false, Font = Theme.Body, BackColor = Theme.Surface,
                Padding = new Padding(4, 6, 4, 6)
            };
            try { menu.Renderer = new ToolStripProfessionalRenderer(new MenuColorTable()); } catch { }
            var head = new ToolStripMenuItem($"{_profile.Name}  ·  LV{_profile.Level}" + (_profile.IsVip ? "  ·  大会员" : "")) { Enabled = false };
            var relogin = new ToolStripMenuItem("重新登录 / 切换账号");
            relogin.Click += (_, _) => ShowLogin();
            var logout = new ToolStripMenuItem("退出登录");
            logout.Click += (_, _) => Logout();
            menu.Items.AddRange(new ToolStripItem[] { head, new ToolStripSeparator(), relogin, logout });
            menu.Show(_accountChip, new Point(Math.Max(0, _accountChip.Width - 200), _accountChip.Height + 4));
        }
        else ShowLogin();
    }

    private void Logout()
    {
        _accountVersion++;
        _credentials.Clear();
        _profile = null;
        _accountChip.SetAccount(null, null);
        _downloadPage.OnAccountChanged();
        _libraryPage.OnAccountChanged();
        AppLog.Info("logout");
    }

    public void UpdateSettings(AppSettings newSettings, bool save)
    {
        var old = _settings;
        newSettings.Normalize();
        _settings = newSettings.Clone();
        if (save) SettingsStore.Save(_settings);
        var proxyChanged = old.ProxyMode != _settings.ProxyMode || old.ProxyUrl != _settings.ProxyUrl;
        if (proxyChanged)
        {
            var apiHttp = HttpClientFactory.Create(_settings);
            var imageHttp = HttpClientFactory.Create(_settings);
            var dlHttp = HttpClientFactory.Create(_settings, forDownload: true);
            _retiredClients.Add(_apiHttp); _retiredClients.Add(_imageHttp); _retiredClients.Add(_downloadHttp);
            _apiHttp = apiHttp; _imageHttp = imageHttp; _downloadHttp = dlHttp;
            _api.UpdateHttpClient(_apiHttp);
            _images.UpdateHttpClient(_imageHttp);
            _tasks.UpdateRuntime(_downloadHttp, () => _settings);
            AppLog.Info("proxy settings changed");
        }
        else
        {
            _tasks.UpdateConcurrency(_settings.MaxConcurrentTasks);
        }
        _queuePage.RefreshFromManager();
    }

    private async Task<ResolvedPlan> ResolvePlanAsync(DownloadTask task, CancellationToken ct)
    {
        var settings = _settings;
        var play = await _api.GetPlayInfoAsync(task.Media, task.Episode, ct);
        var plan = new ResolvedPlan
        {
            Media = task.Media, Episode = task.Episode, Play = play,
            AudioOnly = task.AudioOnly, IsPreview = play.IsPreview, Notice = play.Notice,
            OutputDirectory = settings.DownloadDirectory
        };
        if (play.HasDash)
        {
            plan.Video = task.AudioOnly ? null : play.FindVideo(task.QualityId, task.CodecPreference);
            plan.Audio = play.FindAudio(task.AudioId);
            if (!task.AudioOnly && plan.Video is null) throw new BiliApiException("当前账号没有返回可用的视频轨道，请登录或开通会员后重试。");
            if (task.AudioOnly && plan.Audio is null) throw new BiliApiException("当前内容没有可单独提取的音轨。");
        }
        else if (play.HasDirect)
        {
            plan.DirectParts = play.DirectParts;
        }
        else throw new BiliApiException("没有解析到可用的视频流，可能受账号权益或版权限制。");
        plan.OutputStem = FileRules.BuildOutputStem(settings.FileNameTemplate, task.Media, task.Episode, plan);
        return plan;
    }

    // ------------------------------------------------------------------ 定时刷新与退出

    private void OnUiTick()
    {
        if (IsDisposed) return;
        try
        {
            _tasks.SampleSpeeds();
            _queuePage.RefreshFromManager();
            var tasks = _tasks.Snapshot();
            var pending = tasks.Count(t => t.Status is not (DownloadStatus.Completed or DownloadStatus.Canceled));
            var badge = pending <= 0 ? "" : pending > 99 ? "99+" : pending.ToString();
            _sidebar.TaskBadge = badge;
            if (_currentPage == "queue") _queuePage.Invalidate();
        }
        catch (Exception ex) { AppLog.Warn("ui tick: " + ex.Message); }
    }

    private void OnMainFormClosing(object? sender, FormClosingEventArgs e)
    {
        var pending = _tasks.Snapshot().Count(t => t.Status is DownloadStatus.Queued or DownloadStatus.Resolving or DownloadStatus.Downloading or DownloadStatus.Merging);
        if (pending > 0)
        {
            var ans = MessageBox.Show(this, $"还有 {pending} 个任务正在进行或排队。\n退出后会暂停下载并在下次启动时清理临时缓存，确定要离开吗？", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (ans != DialogResult.Yes) { e.Cancel = true; return; }
        }
        try
        {
            _tasks.PauseAll();
            Task.Run(async () => await _tasks.ShutdownAsync(1000)).Wait(1400);
        }
        catch { }
        _uiTimer.Stop();
    }

    private void CleanupOnClose()
    {
        try { _uiTimer.Dispose(); } catch { }
        try { _tasks.Dispose(); } catch { }
        TaskManager.CleanStaleTemp();
        foreach (var c in _retiredClients.Concat(new[] { _apiHttp, _imageHttp, _downloadHttp })) { try { c.Dispose(); } catch { } }
        try { _images.Clear(); } catch { }
    }
}

internal sealed class MenuColorTable : ProfessionalColorTable
{
    public override Color MenuItemSelected => Theme.AccentSoft;
    public override Color MenuItemSelectedGradientBegin => Theme.AccentSoft;
    public override Color MenuItemSelectedGradientEnd => Theme.AccentSoft;
    public override Color MenuItemBorder => Theme.AccentSoft;
    public override Color MenuBorder => Theme.Border;
    public override Color ToolStripDropDownBackground => Theme.Surface;
    public override Color ImageMarginGradientBegin => Theme.Surface;
    public override Color ImageMarginGradientMiddle => Theme.Surface;
    public override Color ImageMarginGradientEnd => Theme.Surface;
    public override Color SeparatorDark => Theme.Border;
    public override Color SeparatorLight => Theme.Border;
}
