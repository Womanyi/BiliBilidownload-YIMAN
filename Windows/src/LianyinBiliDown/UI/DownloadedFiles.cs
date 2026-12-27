using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

/// <summary>首页底部可折叠条：标题 + 摘要 + 展开 / 收起箭头，默认折叠。</summary>
public sealed class CollapsibleBar : Control
{
    private bool _hover;
    private bool _expanded;

    public string Title { get; set; } = "已下载文件";
    public string Summary { get; set; } = "";
    public string IconGlyph { get; set; } = "\uE8B7";

    public event Action? Toggled;

    public bool Expanded
    {
        get => _expanded;
        set { if (_expanded == value) return; _expanded = value; Invalidate(); }
    }

    public CollapsibleBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = 42;
    }

    public void Toggle()
    {
        _expanded = !_expanded;
        Invalidate();
        Toggled?.Invoke();
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { Focus(); Toggle(); }
        base.OnMouseDown(e);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space) { Toggle(); e.Handled = true; }
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        var rect = new RectangleF(1, 1, Width - 3, Height - 5);
        if (rect.Width <= 1 || rect.Height <= 1) return;
        Theme.FillRound(g, _hover ? Theme.SurfaceSoft : Theme.Surface, rect, 14f);
        var border = _hover || Focused ? Theme.Alpha(Theme.AccentDeep, 130) : Theme.Border;
        Theme.DrawRound(g, border, rect, 14f, _hover || Focused ? 1.3f : 1f);
        Theme.Icon(g, IconGlyph, Theme.IconSmallFont, Theme.AccentDeep, new RectangleF(14, 0, 22, rect.Height));

        var titleSize = Theme.Measure(Title, Theme.BodyBold);
        var titleW = titleSize.Width + 4;
        Theme.Text(g, Title, Theme.BodyBold, Theme.Ink, new Rectangle(44, 0, titleW, (int)rect.Height),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        var summaryX = 44 + titleW + 12;
        var chevronW = 34;
        var summaryW = Math.Max(0, Width - summaryX - chevronW - 10);
        if (summaryW > 12 && !string.IsNullOrEmpty(Summary))
            Theme.Text(g, Summary, Theme.Small, Theme.InkSecondary, new Rectangle(summaryX, 0, summaryW, (int)rect.Height),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        Theme.Icon(g, _expanded ? "\uE70E" : "\uE70D", Theme.TinyIconFont, Theme.InkMuted, new RectangleF(Width - chevronW - 2, 0, 22, rect.Height));
    }
}

/// <summary>已下载文件列表与操作（刷新 / 打开下载目录 / 打开 / 删除）；供“已下载”页面与首页折叠区共用。</summary>
public sealed class DownloadedFilesView : UserControl
{
    private sealed class FileEntry
    {
        public string Path = "";
        public string Name = "";
        public long Size;
        public DateTime Modified;
    }

    private readonly IAppHost _host;
    private readonly LiangButton _refreshBtn, _openDirBtn;
    private readonly Label _summary;
    private readonly FlowLayoutPanel _list;
    private readonly List<Control> _cards = new();

    public event Action? FilesChanged;

    public DownloadedFilesView(IAppHost host)
    {
        _host = host;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;

        _summary = new Label
        {
            AutoSize = false, BackColor = Theme.Bg, ForeColor = Theme.InkSecondary, Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Text = "正在读取下载目录…"
        };
        _refreshBtn = new LiangButton { Text = "刷新列表", IconGlyph = "\uE72C", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        _openDirBtn = new LiangButton { Text = "打开下载目录", IconGlyph = "\uE8B7", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        _list = new FlowLayoutPanel
        {
            AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            BackColor = Theme.Bg, Padding = new Padding(0)
        };
        _refreshBtn.Click += (_, _) => RefreshFiles();
        _openDirBtn.Click += (_, _) => OpenDownloadDirectory();
        _list.Resize += (_, _) => ResizeCards();
        Controls.AddRange(new Control[] { _summary, _refreshBtn, _openDirBtn, _list });
    }

    public int FileCount => _cards.Count(c => c is CardPanel);
    public string SummaryText => _summary.Text;

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutControls();
    }

    private void LayoutControls()
    {
        if (Width < 100 || Height < 100) return;
        var w = Width;
        _openDirBtn.SetBounds(w - 118, 0, 118, 34);
        _refreshBtn.SetBounds(w - 118 - 8 - 98, 0, 98, 34);
        var summaryW = Math.Max(60, w - 118 - 8 - 98 - 14);
        _summary.SetBounds(2, 0, summaryW, 34);
        _list.SetBounds(0, 42, w, Math.Max(60, Height - 42));
        ResizeCards();
    }

    private void ResizeCards()
    {
        var width = Math.Max(300, _list.ClientSize.Width - (_list.VerticalScroll.Visible ? 20 : 6));
        foreach (var c in _cards) c.Width = width;
    }

    private void OpenDownloadDirectory()
    {
        try
        {
            var dir = _host.Settings.DownloadDirectory;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { _summary.ForeColor = Theme.Danger; _summary.Text = "无法打开下载目录：" + ex.Message; }
    }

    public void RefreshFiles()
    {
        foreach (var c in _cards) c.Dispose();
        _cards.Clear();
        _list.Controls.Clear();
        var dir = _host.Settings.DownloadDirectory;
        var files = new List<FileEntry>();
        var error = "";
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
        catch (Exception ex) { error = ex.Message; }
        files = files.OrderByDescending(f => f.Modified).ToList();
        _summary.ForeColor = error.Length > 0 ? Theme.Danger : Theme.InkSecondary;
        var total = files.Sum(f => f.Size);
        _summary.Text = error.Length > 0 ? "读取下载目录失败：" + error
            : files.Count > 0 ? $"共 {files.Count} 个文件 · 合计 {Humanize.Bytes(total)} · {dir}"
            : $"下载目录还是空的：{dir}";

        if (files.Count == 0 && error.Length == 0)
        {
            var hint = new Label
            {
                Text = "还没有下载完成的文件，去「下载」粘贴一个 B 站链接吧♪", AutoSize = false, Height = 46,
                BackColor = Theme.Bg, ForeColor = Theme.InkMuted, Font = Theme.Body,
                TextAlign = ContentAlignment.MiddleCenter, AutoEllipsis = true, Margin = new Padding(0, 4, 0, 0)
            };
            _list.Controls.Add(hint);
            _cards.Add(hint);
        }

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
            del.Click += (_, _) => ConfirmDelete(captured);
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
            _cards.Add(card);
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
        catch (Exception ex) { _summary.ForeColor = Theme.Danger; _summary.Text = "无法打开文件：" + ex.Message; }
    }

    private void ConfirmDelete(FileEntry file)
    {
        var confirm = MessageBox.Show(this, $"确定要删除这个文件吗？\n\n{file.Name}\n{Humanize.Bytes(file.Size)}\n\n删除后无法恢复。", AppInfo.Name,
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (confirm != DialogResult.Yes) return;
        DeleteCore(file);
    }

    private bool DeleteCore(FileEntry file)
    {
        try
        {
            if (File.Exists(file.Path)) File.Delete(file.Path);
            AppLog.Info("deleted downloaded file: " + file.Name);
            RefreshFiles();
            FilesChanged?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            _summary.ForeColor = Theme.Danger;
            _summary.Text = "删除失败：" + ex.Message;
            return false;
        }
    }

    /// <summary>界面冒烟测试：在下载目录中按文件名删除（不弹确认框）。</summary>
    public bool DeleteFileForTest(string fileName)
    {
        var path = Path.Combine(_host.Settings.DownloadDirectory, fileName);
        return DeleteCore(new FileEntry { Path = path, Name = fileName });
    }
}

/// <summary>侧边栏“已下载”页面：集中管理下载完成后的文件（打开 / 删除 / 打开下载目录 / 刷新）。</summary>
public sealed class DownloadedFilesPage : UserControl
{
    private readonly IAppHost _host;
    private readonly DownloadedFilesView _view;

    public DownloadedFilesPage(IAppHost host)
    {
        _host = host;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Dock = DockStyle.Fill;
        _view = new DownloadedFilesView(host);
        Controls.Add(_view);
        _view.FilesChanged += () => { };
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutControls();
    }

    private void LayoutControls()
    {
        if (Width < 100 || Height < 100) return;
        var padX = 28;
        var w = Math.Max(300, Width - padX * 2);
        _view.SetBounds(padX, 94, w, Math.Max(120, Height - 94 - 18));
    }

    public void OnShown() => RefreshFiles();
    public void RefreshFiles() => _view.RefreshFiles();
    public int FileCount => _view.FileCount;
    public DownloadedFilesView View => _view;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        Theme.Text(g, "已下载文件", Theme.H1, Theme.Ink, new Rectangle(28, 14, 420, 40), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        Theme.Text(g, "下载完成后的视频、音频、封面与弹幕都会收在这里 · 可直接打开或删除", Theme.Small, Theme.InkSecondary,
            new Rectangle(29, 48, Math.Max(200, Width - 60), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}
