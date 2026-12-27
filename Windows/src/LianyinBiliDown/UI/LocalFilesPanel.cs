using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

/// <summary>下载页内置的“本地 B 站缓存 / 已下载文件”面板：扫描缓存、FFmpeg 合成、打开目录与直接删除文件。</summary>
public sealed class LocalFilesPanel : UserControl
{
    private sealed class CacheState
    {
        public double Progress;
        public string Status = "等待合成";
        public bool Running;
        public bool Done;
        public bool Failed;
        public string Output = "";
    }

    private sealed class CacheRow
    {
        public LocalCacheItem Item = null!;
        public CardPanel Card = null!;
        public Label Title = null!;
        public Label Meta = null!;
        public Label Status = null!;
        public LiangButton Action = null!;
        public ThinProgress Bar = null!;
    }

    private sealed class FileEntry
    {
        public string Path = "";
        public string Name = "";
        public long Size;
        public DateTime Modified;
    }

    private readonly IAppHost _host;
    private readonly TextBlock _title;
    private readonly LiangButton _tabCache, _tabFiles;
    private readonly LiangButton _scanBtn, _chooseDirBtn, _openDirBtn, _refreshBtn, _closeBtn;
    private readonly Label _status;
    private readonly FlowLayoutPanel _list;
    private readonly List<CacheRow> _cacheRows = new();
    private readonly List<Control> _fileCards = new();
    private readonly Dictionary<string, CacheState> _states = new(StringComparer.OrdinalIgnoreCase);
    private List<LocalCacheItem> _cacheItems = new();
    private bool _cacheMode = true;
    private bool _scanning;

    public event Action? CloseRequested;

    public LocalFilesPanel(IAppHost host)
    {
        _host = host;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Dock = DockStyle.Fill;

        _title = new TextBlock
        {
            Text = "本地 B 站缓存 · 已下载文件", Font = Theme.H3, ForeColor = Theme.Ink, BackColor = Theme.Surface,
            Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis
        };
        _tabCache = new LiangButton { Text = "B 站缓存", IconGlyph = "\uE7F4", Style = LiangButtonStyle.Primary, Font = Theme.SmallBold, Radius = 11 };
        _tabFiles = new LiangButton { Text = "已下载文件", IconGlyph = "\uE8B7", Style = LiangButtonStyle.Ghost, Font = Theme.SmallBold, Radius = 11 };
        _scanBtn = new LiangButton { Text = "扫描缓存", IconGlyph = "\uE721", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        _chooseDirBtn = new LiangButton { Text = "选择缓存目录", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        _openDirBtn = new LiangButton { Text = "打开下载目录", IconGlyph = "\uE8B7", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        _refreshBtn = new LiangButton { Text = "刷新列表", IconGlyph = "\uE72C", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        _closeBtn = new LiangButton { Text = "关闭", Style = LiangButtonStyle.Ghost, Font = Theme.SmallBold, Radius = 11 };
        _status = new Label
        {
            Text = "读取本机 B 站客户端缓存（entry.json + video.m4s / audio.m4s），无损合成为可播放的 MP4。",
            AutoSize = false, BackColor = Theme.Bg, ForeColor = Theme.InkMuted, Font = Theme.Tiny,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _list = new FlowLayoutPanel
        {
            AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            BackColor = Theme.Bg, Padding = new Padding(0)
        };
        Controls.AddRange(new Control[] { _title, _tabCache, _tabFiles, _scanBtn, _chooseDirBtn, _openDirBtn, _refreshBtn, _closeBtn, _status, _list });

        _tabCache.Click += (_, _) => SwitchTab(true);
        _tabFiles.Click += (_, _) => SwitchTab(false);
        _scanBtn.Click += async (_, _) => await ScanCacheAsync();
        _chooseDirBtn.Click += async (_, _) => await ChooseCacheDirAsync();
        _openDirBtn.Click += (_, _) => OpenDownloadDirectory();
        _refreshBtn.Click += async (_, _) => { if (_cacheMode) await ScanCacheAsync(); else RefreshFiles(); };
        _closeBtn.Click += (_, _) => CloseRequested?.Invoke();
        _list.Resize += (_, _) => ResizeCards();
    }

    public void OnShown()
    {
        SwitchTab(true);
        _ = ScanCacheAsync();
    }

    public int CacheCount => _cacheRows.Count;
    public int FileCount => _fileCards.Count;
    public string StatusText => _status.Text;
    public string TitleText => _title.Text;

    /// <summary>界面冒烟测试：仅扫描指定目录并显示缓存卡片。</summary>
    public async Task<int> TestScanDirectoryAsync(string root)
    {
        _cacheItems = await Task.Run(() => LocalCacheScanner.Scan(root));
        SwitchTab(true);
        _status.ForeColor = Theme.InkMuted;
        _status.Text = _cacheItems.Count > 0 ? $"测试扫描到 {_cacheItems.Count} 个本地缓存" : "测试目录没有缓存";
        return _cacheRows.Count;
    }

    public void TestShowFiles() => SwitchTab(false);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutControls();
    }

    private void LayoutControls()
    {
        if (Width < 100 || Height < 100) return;
        var w = Width;
        _title.SetBounds(20, 12, Math.Max(120, w - 110), 28);
        _closeBtn.SetBounds(w - 82, 8, 64, 32);
        _tabCache.SetBounds(18, 48, 100, 34);
        _tabFiles.SetBounds(124, 48, 108, 34);
        // 右侧操作按钮从右往左排
        var x = w - 18;
        void Place(Control c, int width) { x -= width; c.SetBounds(x, 48, width, 34); x -= 8; }
        Place(_openDirBtn, 122);
        Place(_refreshBtn, 94);
        Place(_scanBtn, 96);
        Place(_chooseDirBtn, 112);
        _status.SetBounds(20, 88, Math.Max(100, w - 40), 22);
        _list.SetBounds(14, 116, Math.Max(100, w - 28), Math.Max(80, Height - 124));
        ResizeCards();
    }

    private void ResizeCards()
    {
        var width = Math.Max(320, _list.ClientSize.Width - (_list.VerticalScroll.Visible ? 20 : 6));
        foreach (var r in _cacheRows) r.Card.Width = width;
        foreach (var c in _fileCards) c.Width = width;
    }

    private void SwitchTab(bool cacheMode)
    {
        _cacheMode = cacheMode;
        _tabCache.Style = cacheMode ? LiangButtonStyle.Primary : LiangButtonStyle.Ghost;
        _tabFiles.Style = cacheMode ? LiangButtonStyle.Ghost : LiangButtonStyle.Primary;
        _tabCache.Invalidate(); _tabFiles.Invalidate();
        _chooseDirBtn.Visible = cacheMode;
        _scanBtn.Visible = cacheMode;
        LayoutControls();
        if (cacheMode)
        {
            if (_cacheItems.Count > 0) BuildCacheCards();
            else _status.Text = "点击“扫描缓存”查找本机 B 站下载缓存；也可以选择自定义缓存目录。";
        }
        else RefreshFiles();
    }

    private void OpenDownloadDirectory()
    {
        try
        {
            var dir = _host.Settings.DownloadDirectory;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { _status.ForeColor = Theme.Danger; _status.Text = "无法打开下载目录：" + ex.Message; }
    }

    private async Task ChooseCacheDirAsync()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "选择 B 站缓存目录（包含 entry.json 或 video.m4s / audio.m4s 的文件夹）",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(_host.Settings.LocalCacheDirectory) ? _host.Settings.LocalCacheDirectory : ""
        };
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
        var s = _host.Settings.Clone();
        s.LocalCacheDirectory = dlg.SelectedPath;
        _host.UpdateSettings(s, true);
        await ScanCacheAsync();
    }

    public async Task ScanCacheAsync()
    {
        if (_scanning) return;
        _scanning = true;
        _scanBtn.Enabled = false;
        _status.ForeColor = Theme.AccentDeep;
        _status.Text = "正在扫描 B 站本地缓存…";
        try
        {
            var roots = new List<string>();
            if (!string.IsNullOrWhiteSpace(_host.Settings.LocalCacheDirectory)) roots.Add(_host.Settings.LocalCacheDirectory);
            roots.AddRange(LocalCacheScanner.CommonRoots(_host.Settings.DownloadDirectory));
            var items = await Task.Run(() => LocalCacheScanner.ScanMany(roots));
            if (IsDisposed) return;
            _cacheItems = items;
            _status.ForeColor = Theme.InkMuted;
            _status.Text = items.Count > 0
                ? $"找到 {items.Count} 个本地 B 站缓存，可逐个或批量无损合成。扫描范围：{string.Join("；", roots.Take(2))}{(roots.Count > 2 ? " 等" : "")}"
                : "没有找到 B 站本地缓存。可点击“选择缓存目录”手动指定（通常包含 entry.json、video.m4s、audio.m4s）。";
            BuildCacheCards();
        }
        catch (Exception ex)
        {
            _status.ForeColor = Theme.Danger;
            _status.Text = "扫描失败：" + ex.Message;
        }
        finally
        {
            _scanning = false;
            _scanBtn.Enabled = true;
        }
    }

    private void BuildCacheCards()
    {
        foreach (var r in _cacheRows) r.Card.Dispose();
        _cacheRows.Clear();
        _fileCards.Clear();
        _list.Controls.Clear();
        foreach (var item in _cacheItems)
        {
            if (!_states.TryGetValue(item.Id, out var state))
            {
                state = new CacheState();
                _states[item.Id] = state;
            }
            var card = new CardPanel { Radius = 16 };
            card.Height = 92;
            card.Margin = new Padding(0, 0, 0, 10);
            var title = new Label
            {
                Text = item.Title, AutoSize = false, BackColor = Theme.Surface, ForeColor = Theme.Ink, Font = Theme.BodyBold,
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
            };
            var meta = new Label
            {
                Text = $"{item.QualityText}  ·  {item.SizeText}  ·  视频轨 {item.VideoName}" + (item.HasAudio ? $" + 音频轨 {item.AudioName}" : "（无独立音频轨）"),
                AutoSize = false, BackColor = Theme.Surface, ForeColor = Theme.InkSecondary, Font = Theme.Small,
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
            };
            var status = new Label
            {
                Text = state.Status, AutoSize = false, BackColor = Theme.Surface, ForeColor = Theme.InkMuted, Font = Theme.Tiny,
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
            };
            var bar = new ThinProgress { BackColor = Theme.Surface, Value = state.Progress };
            var action = new LiangButton { Text = "合成", Style = LiangButtonStyle.Primary, Font = Theme.SmallBold, Radius = 11 };
            var row = new CacheRow { Item = item, Card = card, Title = title, Meta = meta, Status = status, Action = action, Bar = bar };
            action.Click += async (_, _) => await OnCacheActionAsync(row);
            card.Controls.AddRange(new Control[] { title, meta, status, bar, action });
            card.Resize += (_, _) => LayoutCacheRow(row);
            _list.Controls.Add(card);
            _cacheRows.Add(row);
            LayoutCacheRow(row);
            UpdateCacheRow(row);
        }
        ResizeCards();
    }

    private void LayoutCacheRow(CacheRow row)
    {
        var w = row.Card.Width;
        row.Title.SetBounds(16, 10, Math.Max(80, w - 132), 24);
        row.Meta.SetBounds(16, 34, Math.Max(80, w - 132), 20);
        row.Status.SetBounds(16, 54, Math.Max(80, w - 132), 18);
        row.Bar.SetBounds(16, 76, Math.Max(60, w - 136), 5);
        row.Action.SetBounds(w - 108, 26, 92, 36);
    }

    private void UpdateCacheRow(CacheRow row)
    {
        var state = _states[row.Item.Id];
        row.Status.Text = state.Status;
        row.Status.ForeColor = state.Failed ? Theme.Danger : state.Done ? Theme.Success : state.Running ? Theme.AccentDeep : Theme.InkMuted;
        row.Bar.Value = state.Progress;
        if (state.Running) { row.Action.Text = "合成中"; row.Action.Enabled = false; }
        else if (state.Done) { row.Action.Text = "打开"; row.Action.Enabled = true; }
        else { row.Action.Text = "合成"; row.Action.Enabled = true; }
    }

    private async Task OnCacheActionAsync(CacheRow row)
    {
        var state = _states[row.Item.Id];
        if (state.Running) return;
        if (state.Done)
        {
            try
            {
                if (File.Exists(state.Output)) Process.Start(new ProcessStartInfo(state.Output) { UseShellExecute = true });
                else { state.Done = false; state.Status = "输出文件已不存在，可重新合成。"; UpdateCacheRow(row); }
            }
            catch (Exception ex) { state.Status = "打开失败：" + ex.Message; UpdateCacheRow(row); }
            return;
        }
        state.Running = true;
        state.Failed = false;
        state.Progress = 0;
        state.Status = "准备无损合成…";
        UpdateCacheRow(row);
        var lastTick = 0L;
        try
        {
            var output = await LocalCacheMuxer.MergeAsync(row.Item, _host.Settings.DownloadDirectory, CancellationToken.None, p =>
            {
                state.Progress = Math.Clamp(p, 0, 1);
                var now = Environment.TickCount64;
                if (now - lastTick < 120 && p < 1) return;
                lastTick = now;
                if (!IsDisposed && IsHandleCreated)
                {
                    try { BeginInvoke(new Action(() => { if (!row.Card.IsDisposed) { state.Status = $"FFmpeg 合成中 {state.Progress * 100:0}% · 仅封装不重新编码"; UpdateCacheRow(row); } })); } catch { }
                }
            });
            state.Output = output;
            state.Done = true;
            state.Progress = 1;
            state.Status = "合成完成：" + output;
            _status.ForeColor = Theme.Success;
            _status.Text = "已合成：" + Path.GetFileName(output);
        }
        catch (Exception ex)
        {
            state.Failed = true;
            state.Status = "合成失败：" + ex.Message;
            AppLog.Warn("local cache merge failed: " + ex.Message);
        }
        finally
        {
            state.Running = false;
            if (!IsDisposed && IsHandleCreated)
            {
                try { BeginInvoke(new Action(() => { if (!row.Card.IsDisposed) UpdateCacheRow(row); })); } catch { }
            }
        }
    }

    public void RefreshFiles()
    {
        foreach (var r in _cacheRows) r.Card.Dispose();
        _cacheRows.Clear();
        foreach (var c in _fileCards) c.Dispose();
        _fileCards.Clear();
        _list.Controls.Clear();
        var dir = _host.Settings.DownloadDirectory;
        var files = new List<FileEntry>();
        try
        {
            if (Directory.Exists(dir))
            {
                foreach (var f in Directory.EnumerateFiles(dir))
                {
                    try
                    {
                        var info = new FileInfo(f);
                        files.Add(new FileEntry { Path = f, Name = info.Name, Size = info.Length, Modified = info.LastWriteTime });
                    }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            _status.ForeColor = Theme.Danger;
            _status.Text = "读取下载目录失败：" + ex.Message;
            return;
        }
        files = files.OrderByDescending(f => f.Modified).ToList();
        _status.ForeColor = Theme.InkMuted;
        _status.Text = files.Count > 0
            ? $"下载目录：{dir}  ·  共 {files.Count} 个文件，可直接打开或删除"
            : $"下载目录还是空的：{dir}";
        foreach (var file in files)
        {
            var card = new CardPanel { Radius = 15 };
            card.Height = 68;
            card.Margin = new Padding(0, 0, 0, 8);
            var name = new Label
            {
                Text = file.Name, AutoSize = false, BackColor = Theme.Surface, ForeColor = Theme.Ink, Font = Theme.BodyBold,
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
            };
            var meta = new Label
            {
                Text = $"{Humanize.Bytes(file.Size)}  ·  {file.Modified:yyyy-MM-dd HH:mm}",
                AutoSize = false, BackColor = Theme.Surface, ForeColor = Theme.InkSecondary, Font = Theme.Tiny,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var open = new LiangButton { Text = "打开", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 10 };
            var del = new LiangButton { Text = "删除", Style = LiangButtonStyle.Danger, Font = Theme.SmallBold, Radius = 10 };
            var captured = file;
            open.Click += (_, _) => OpenFile(captured.Path);
            del.Click += (_, _) => DeleteFile(captured);
            card.Controls.AddRange(new Control[] { name, meta, open, del });
            void LayoutFileCard()
            {
                var w = card.Width;
                del.SetBounds(w - 76, 16, 62, 34);
                open.SetBounds(w - 146, 16, 62, 34);
                name.SetBounds(16, 8, Math.Max(80, w - 168), 24);
                meta.SetBounds(16, 34, Math.Max(80, w - 168), 20);
            }
            card.Resize += (_, _) => LayoutFileCard();
            _list.Controls.Add(card);
            _fileCards.Add(card);
            LayoutFileCard();
        }
        ResizeCards();
    }

    private void OpenFile(string path)
    {
        try
        {
            if (!File.Exists(path)) { RefreshFiles(); return; }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { _status.ForeColor = Theme.Danger; _status.Text = "无法打开文件：" + ex.Message; }
    }

    private void DeleteFile(FileEntry file)
    {
        var confirm = MessageBox.Show(this, $"确定要删除这个文件吗？\n\n{file.Name}\n{Humanize.Bytes(file.Size)}\n\n删除后无法恢复。", AppInfo.Name,
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (confirm != DialogResult.Yes) return;
        try
        {
            if (File.Exists(file.Path)) File.Delete(file.Path);
            AppLog.Info("deleted file from download page: " + file.Name);
            RefreshFiles();
            _status.ForeColor = Theme.Success;
            _status.Text = "已删除：" + file.Name;
        }
        catch (Exception ex)
        {
            _status.ForeColor = Theme.Danger;
            _status.Text = "删除失败：" + ex.Message;
        }
    }
}

public sealed class ThinProgress : Control
{
    private double _value;
    public double Value
    {
        get => _value;
        set { _value = Math.Clamp(value, 0, 1); Invalidate(); }
    }

    public ThinProgress()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 5;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        var rect = new RectangleF(0, 0, Width, Height);
        Theme.FillRound(g, Color.FromArgb(239, 235, 248), rect, Height / 2f);
        if (_value > 0)
        {
            var w = Math.Max((float)Height, (float)(Width * _value));
            Theme.FillRound(g, Color.White, rect, Height / 2f);
            var fill = new RectangleF(0, 0, Math.Min(Width, w), Height);
            Theme.GradientRound(g, Theme.Accent, Theme.AccentEnd, fill, Height / 2f, 0f);
        }
    }
}
