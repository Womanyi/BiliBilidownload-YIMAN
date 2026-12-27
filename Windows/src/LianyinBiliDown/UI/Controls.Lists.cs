using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

/// <summary>剧集 / 分 P 列表：虚拟绘制，支持上千集、勾选与聚焦预览。</summary>
public sealed class EpisodeListView : ScrollableControl
{
    private sealed class Row
    {
        public bool IsHeader;
        public string HeaderText = "";
        public int EpIndex = -1;
        public int Y;
        public int H;
    }

    private List<EpisodeItem> _eps = new();
    private readonly List<Row> _rows = new();
    private readonly HashSet<string> _checked = new(StringComparer.Ordinal);
    private string _focusKey = "";
    private int _hoverRow = -1;
    private int _contentHeight;

    public event Action<EpisodeItem>? FocusChanged;
    public event Action? CheckChanged;

    public EpisodeListView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Color.White;
        AutoScroll = true;
        TabStop = true;
        DoubleBuffered = true;
    }

    public IReadOnlyCollection<string> CheckedKeys => _checked;
    public int EpisodeCount => _eps.Count;

    public void SetEpisodes(IEnumerable<EpisodeItem> episodes, IEnumerable<string> checkedKeys, string? focusKey)
    {
        _eps = episodes.ToList();
        _checked.Clear();
        foreach (var k in checkedKeys) _checked.Add(k);
        _focusKey = focusKey ?? "";
        AutoScrollPosition = new Point(0, 0);
        BuildRows();
        Invalidate();
    }

    public void SetCheckedKeys(IEnumerable<string> keys)
    {
        _checked.Clear();
        foreach (var k in keys) _checked.Add(k);
        Invalidate();
        CheckChanged?.Invoke();
    }

    public void SetFocusKey(string key)
    {
        _focusKey = key ?? "";
        Invalidate();
    }

    public void CheckMain(bool select)
    {
        foreach (var e in _eps)
        {
            if (!e.IsMain) continue;
            var trailer = e.Badge.Contains("预告") || e.Group.Contains("预告") || e.Group.Contains("花絮");
            if (trailer) continue;
            if (select) _checked.Add(e.Key); else _checked.Remove(e.Key);
        }
        Invalidate();
        CheckChanged?.Invoke();
    }

    public void CheckAll(bool select)
    {
        if (select) foreach (var e in _eps) _checked.Add(e.Key);
        else _checked.Clear();
        Invalidate();
        CheckChanged?.Invoke();
    }

    public List<EpisodeItem> GetCheckedEpisodes() => _eps.Where(e => _checked.Contains(e.Key)).ToList();
    public int CheckedCount => _eps.Count(e => _checked.Contains(e.Key));

    private void BuildRows()
    {
        _rows.Clear();
        var anyEmptyGroup = _eps.Any(e => !string.IsNullOrEmpty(e.Group));
        var groupCount = _eps.Select(e => string.IsNullOrEmpty(e.Group) ? "正片" : e.Group).Distinct().Count();
        var showHeaders = anyEmptyGroup && groupCount > 1;
        var y = 6;
        string? last = null;
        for (var i = 0; i < _eps.Count; i++)
        {
            var e = _eps[i];
            var group = string.IsNullOrEmpty(e.Group) ? "正片" : e.Group;
            if (showHeaders && group != last)
            {
                _rows.Add(new Row { IsHeader = true, HeaderText = group, Y = y, H = 34 });
                y += 34;
                last = group;
            }
            _rows.Add(new Row { EpIndex = i, Y = y, H = 48 });
            y += 48;
        }
        _contentHeight = y + 4;
        AutoScrollMinSize = new Size(0, _contentHeight);
    }

    private int HitRow(Point p)
    {
        var contentY = p.Y - AutoScrollPosition.Y;
        for (var i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            if (contentY >= r.Y && contentY < r.Y + r.H) return i;
        }
        return -1;
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        var max = Math.Max(0, _contentHeight - ClientSize.Height + 4);
        var cur = -AutoScrollPosition.Y;
        var next = Math.Clamp(cur - e.Delta, 0, max);
        AutoScrollPosition = new Point(0, next);
        Invalidate();
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var hit = HitRow(e.Location);
        if (hit >= 0 && _rows[hit].IsHeader) hit = -1;
        if (hit != _hoverRow)
        {
            _hoverRow = hit;
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverRow = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            var hit = HitRow(e.Location);
            if (hit >= 0)
            {
                var row = _rows[hit];
                if (row.IsHeader) return;
                var ep = _eps[row.EpIndex];
                var contentY = e.Y - AutoScrollPosition.Y;
                // 勾选框区域：左侧 18–56px
                if (e.X >= 16 && e.X <= 60)
                {
                    if (_checked.Contains(ep.Key)) _checked.Remove(ep.Key); else _checked.Add(ep.Key);
                    Invalidate();
                    CheckChanged?.Invoke();
                }
                else
                {
                    _focusKey = ep.Key;
                    Invalidate();
                    FocusChanged?.Invoke(ep);
                }
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        if (_eps.Count == 0) return;
        g.TranslateTransform(0, AutoScrollPosition.Y);
        var width = ClientSize.Width - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0);
        foreach (var row in _rows)
        {
            if (row.Y + row.H < -AutoScrollPosition.Y || row.Y > -AutoScrollPosition.Y + ClientSize.Height) continue;
            if (row.IsHeader)
            {
                using var bar = new LinearGradientBrush(new RectangleF(20, row.Y + 10, 4, 15), Theme.Accent, Theme.AccentEnd, 90f);
                Theme.FillRound(g, Theme.Accent, new RectangleF(20, row.Y + 10, 4, 15), 2);
                Theme.Text(g, row.HeaderText, Theme.SmallBold, Theme.InkSecondary, new Rectangle(32, row.Y + 4, Math.Max(50, width - 52), 26), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                continue;
            }
            var ep = _eps[row.EpIndex];
            var rect = new RectangleF(10, row.Y + 2, Math.Max(60, width - 26), row.H - 4);
            var isFocus = ep.Key == _focusKey;
            var isHover = row.EpIndex == _hoverRow;
            if (isFocus) { Theme.FillRound(g, Theme.PurpleSoft, rect, 11); Theme.DrawRound(g, Theme.Alpha(Theme.AccentEnd, 70), rect, 11, 1f); }
            else if (isHover) Theme.FillRound(g, Theme.SurfaceSoft, rect, 11);
            var checkRect = new RectangleF(rect.X + 14, rect.Y + (rect.Height - 20) / 2f, 20, 20);
            if (_checked.Contains(ep.Key))
            {
                Theme.GradientRound(g, Theme.Accent, Theme.AccentEnd, checkRect, 6f, 20f);
                using var pen = new Pen(Color.White, 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(pen, new[]
                {
                    new PointF(checkRect.X + 5.0f, checkRect.Y + 10.4f),
                    new PointF(checkRect.X + 8.5f, checkRect.Y + 13.8f),
                    new PointF(checkRect.X + 15.2f, checkRect.Y + 6.4f)
                });
            }
            else
            {
                Theme.FillRound(g, Color.White, checkRect, 6f);
                Theme.DrawRound(g, Theme.BorderStrong, checkRect, 6f, 1.3f);
            }
            var right = rect.Right - 16;
            var dur = ep.DurationText;
            if (!string.IsNullOrEmpty(dur))
            {
                var sz = Theme.Measure(dur, Theme.Small);
                var dw = Math.Max(36, sz.Width + 2);
                Theme.Text(g, dur, Theme.Small, Theme.InkMuted, new Rectangle((int)(right - dw), (int)rect.Y, (int)dw, (int)rect.Height), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                right -= dw + 12;
            }
            if (!string.IsNullOrWhiteSpace(ep.Badge))
            {
                var badgeFont = Theme.SmallBold;
                var sz = Theme.Measure(ep.Badge, badgeFont);
                var bw = sz.Width + 16;
                var pill = new RectangleF(right - bw, rect.Y + (rect.Height - 21) / 2f, bw, 21);
                var (bg, fg) = ep.Badge.Contains("会员") || ep.Badge.Contains("付费")
                    ? (Theme.PurpleSoft, Theme.AccentDeep)
                    : ep.Badge.Contains("限免") || ep.Badge.Contains("免费")
                        ? (Theme.SuccessSoft, Theme.Success)
                        : (Theme.InfoSoft, Theme.Info);
                Theme.FillRound(g, bg, pill, 10.5f);
                Theme.Text(g, ep.Badge, badgeFont, fg, Rectangle.Round(pill), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                right -= bw + 10;
            }
            var tRect = new Rectangle((int)(rect.X + 46), (int)rect.Y, Math.Max(20, (int)(right - rect.X - 46 - 4)), (int)rect.Height);
            Theme.Text(g, ep.EpisodeTitle, isFocus ? Theme.BodyBold : Theme.Body, isFocus ? Theme.Ink : Theme.Ink, tRect, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }
}

/// <summary>任务列表：卡片式虚拟绘制，带进度、速度、剩余时间及上下文操作。</summary>
public sealed class TaskListView : ScrollableControl
{
    private sealed record ActionItem(string Action, string Label, int Width);
    private sealed record ActionHit(RectangleF Rect, Guid TaskId, string Action);

    public event Action<Guid>? PauseRequested;
    public event Action<Guid>? ResumeRequested;
    public event Action<Guid>? RetryRequested;
    public event Action<Guid>? CancelRequested;
    public event Action<Guid>? RemoveRequested;
    public event Action<Guid>? OpenRequested;
    public event Action<Guid>? OpenFolderRequested;

    private readonly ImageLoader _images;
    private List<DownloadTask> _tasks = new();
    private readonly List<ActionHit> _hits = new();
    private string? _hoverKey;
    private Guid? _hoverTask;
    private int _contentHeight;
    private readonly System.Windows.Forms.Timer _animTimer;
    private const int RowHeight = 108;
    private const int RowGap = 12;
    private const int TopPad = 2;

    public TaskListView(ImageLoader images)
    {
        _images = images;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
        AutoScroll = true;
        TabStop = true;
        DoubleBuffered = true;
        _animTimer = new System.Windows.Forms.Timer { Interval = 90 };
        _animTimer.Tick += (_, _) =>
        {
            if (!Visible) return;
            if (_tasks.Any(t => t.Status is DownloadStatus.Resolving or DownloadStatus.Downloading or DownloadStatus.Merging))
                Invalidate();
        };
        _animTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _animTimer.Stop(); _animTimer.Dispose(); }
        base.Dispose(disposing);
    }

    public void SetTasks(List<DownloadTask> tasks)
    {
        _tasks = tasks;
        _contentHeight = tasks.Count == 0 ? 0 : TopPad + tasks.Count * (RowHeight + RowGap) + 8;
        AutoScrollMinSize = new Size(0, _contentHeight);
        Invalidate();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        var max = Math.Max(0, _contentHeight - ClientSize.Height + 4);
        var cur = -AutoScrollPosition.Y;
        AutoScrollPosition = new Point(0, Math.Clamp(cur - e.Delta, 0, max));
        Invalidate();
        base.OnMouseWheel(e);
    }

    private ActionHit? Hit(Point p)
    {
        var cy = p.Y - AutoScrollPosition.Y;
        foreach (var h in _hits)
            if (h.Rect.Contains(p.X, cy)) return h;
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var h = Hit(e.Location);
        var key = h is null ? null : h.TaskId + "|" + h.Action;
        if (key != _hoverKey)
        {
            _hoverKey = key;
            Cursor = h is not null ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverKey = null; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            var h = Hit(e.Location);
            if (h is not null)
            {
                switch (h.Action)
                {
                    case "pause": PauseRequested?.Invoke(h.TaskId); break;
                    case "resume": ResumeRequested?.Invoke(h.TaskId); break;
                    case "retry": RetryRequested?.Invoke(h.TaskId); break;
                    case "cancel": CancelRequested?.Invoke(h.TaskId); break;
                    case "remove": RemoveRequested?.Invoke(h.TaskId); break;
                    case "open": OpenRequested?.Invoke(h.TaskId); break;
                    case "folder": OpenFolderRequested?.Invoke(h.TaskId); break;
                }
                return;
            }
        }
        base.OnMouseDown(e);
    }

    private static List<ActionItem> ActionsFor(DownloadStatus status) => status switch
    {
        DownloadStatus.Queued => new() { new("cancel", "取消", 56) },
        DownloadStatus.Resolving or DownloadStatus.Downloading or DownloadStatus.Merging => new() { new("pause", "暂停", 56), new("cancel", "取消", 56) },
        DownloadStatus.Paused => new() { new("resume", "继续", 56), new("cancel", "取消", 56) },
        DownloadStatus.Completed => new() { new("open", "播放", 56), new("folder", "目录", 56), new("remove", "移除", 56) },
        DownloadStatus.Failed => new() { new("retry", "重试", 60), new("remove", "移除", 56) },
        DownloadStatus.Canceled => new() { new("retry", "重新下载", 82), new("remove", "移除", 56) },
        _ => new()
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        _hits.Clear();
        if (_tasks.Count == 0)
        {
            DrawEmpty(g);
            return;
        }
        g.TranslateTransform(0, AutoScrollPosition.Y);
        var width = Math.Max(300, ClientSize.Width - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 4) - 8);
        for (var i = 0; i < _tasks.Count; i++)
        {
            var y = TopPad + i * (RowHeight + RowGap);
            var rect = new RectangleF(4, y, width, RowHeight);
            if (y + RowHeight < -AutoScrollPosition.Y || y > -AutoScrollPosition.Y + ClientSize.Height) continue;
            DrawRow(g, _tasks[i], rect);
        }
    }

    private void DrawEmpty(Graphics g)
    {
        var cx = ClientSize.Width / 2f;
        var cy = Math.Max(150, ClientSize.Height / 2f - 30);
        var orb = new RectangleF(cx - 46, cy - 130, 92, 92);
        using (var glow = new SolidBrush(Color.FromArgb(20, Theme.AccentEnd)))
            g.FillEllipse(glow, orb.X - 16, orb.Y - 12, orb.Width + 32, orb.Height + 32);
        Theme.GradientRound(g, Theme.PurpleSoft, Theme.AccentSoft, orb, 46f, 35f);
        var disc = new RectangleF(cx - 22, cy - 106, 44, 44);
        using (var b = new LinearGradientBrush(disc, Theme.Accent, Theme.AccentEnd, 45f)) g.FillEllipse(b, disc);
        Theme.Icon(g, "\uE768", Theme.IconFont, Color.White, disc);
        Theme.Icon(g, "\uE734", Theme.TinyIconFont, Theme.Accent, new RectangleF(cx + 54, cy - 134, 20, 20));
        Theme.Icon(g, "\uE734", Theme.TinyIconFont, Theme.Alpha(Theme.AccentEnd, 150), new RectangleF(cx - 76, cy - 86, 14, 14));
        Theme.Text(g, "还没有下载任务", Theme.H2, Theme.Ink, new Rectangle((int)cx - 240, (int)cy - 22, 480, 30), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        Theme.Text(g, "去「下载」粘贴一个链接，把第一段喜欢收进来吧♪", Theme.Body, Theme.InkSecondary, new Rectangle((int)cx - 280, (int)cy + 12, 560, 26), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private void DrawRow(Graphics g, DownloadTask task, RectangleF rect)
    {
        var failed = task.Status == DownloadStatus.Failed;
        var done = task.Status == DownloadStatus.Completed;
        Theme.FillRound(g, Color.FromArgb(9, 42, 32, 84), new RectangleF(rect.X + 1, rect.Y + 3, rect.Width - 2, rect.Height), 17);
        Theme.FillRound(g, Color.White, rect, 17);
        Theme.DrawRound(g, failed ? Theme.Alpha(Theme.Danger, 80) : done ? Theme.Alpha(Theme.Success, 70) : Theme.Border, rect, 17, 1f);

        // 封面
        var cover = new RectangleF(rect.X + 16, rect.Y + 16, 136, 76);
        var state = g.Save();
        using (var path = Theme.Round(cover, 12)) g.SetClip(path);
        var img = _images.TryGetOrRequest(task.CoverUrl);
        if (img is not null)
        {
            var srcRatio = img.Width / (double)img.Height;
            var dstRatio = cover.Width / cover.Height;
            RectangleF src;
            if (srcRatio > dstRatio) { var w = (float)(img.Height * dstRatio); src = new RectangleF((float)((img.Width - w) / 2), 0, w, img.Height); }
            else { var h = (float)(img.Width / dstRatio); src = new RectangleF(0, (float)((img.Height - h) / 2), img.Width, h); }
            g.DrawImage(img, cover, src, GraphicsUnit.Pixel);
        }
        else
        {
            Theme.GradientRound(g, Color.FromArgb(236, 231, 255), Color.FromArgb(253, 232, 241), cover, 0f, 35f);
            Theme.Icon(g, task.Media.Kind == MediaKind.Pgc ? (task.Media.IsMovie ? "\uE8B2" : "\uE7F4") : "\uE714", Theme.IconLargeFont, Color.FromArgb(170, Theme.AccentDeep), cover);
        }
        var playDisc = new RectangleF(cover.X + cover.Width / 2f - 16, cover.Y + cover.Height / 2f - 16, 32, 32);
        using (var overlay = new SolidBrush(Color.FromArgb(img is null ? 28 : 105, 25, 20, 45))) g.FillEllipse(overlay, playDisc);
        Theme.Icon(g, "\uE768", Theme.IconSmallFont, Color.White, playDisc);
        g.Restore(state);

        var textX = rect.X + 170f;
        var statsW = 162f;
        var statsX = rect.Right - 16 - statsW;
        var titleRect = new Rectangle((int)textX, (int)rect.Y + 12, Math.Max(40, (int)(statsX - textX - 10)), 26);
        Theme.Text(g, task.DisplayTitle, Theme.H3, Theme.Ink, titleRect, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        // 右上角状态 / 百分比
        var statusColor = failed ? Theme.Danger : task.Status == DownloadStatus.Paused ? Theme.Warning : task.Status is DownloadStatus.Downloading or DownloadStatus.Resolving or DownloadStatus.Merging ? Theme.AccentDeep : Theme.InkSecondary;
        if (task.Status is DownloadStatus.Resolving or DownloadStatus.Downloading or DownloadStatus.Merging)
        {
            var pct = task.Status == DownloadStatus.Merging ? $"{task.MergePercent}%" : $"{(int)Math.Round(task.Progress * 100)}%";
            Theme.Text(g, pct, Theme.Number, Theme.AccentDeep, new Rectangle((int)statsX, (int)rect.Y + 10, (int)statsW, 26), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (task.SpeedBps > 0)
                Theme.Text(g, Humanize.Speed(task.SpeedBps), Theme.Small, Theme.InkSecondary, new Rectangle((int)statsX, (int)rect.Y + 36, (int)statsW, 20), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (task.Status == DownloadStatus.Downloading)
                Theme.Text(g, "预计剩余 " + task.EtaText, Theme.Tiny, Theme.InkMuted, new Rectangle((int)statsX, (int)rect.Y + 52, (int)statsW, 16), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        else
        {
            var label = task.Status switch { DownloadStatus.Completed => "已完成", DownloadStatus.Paused => "已暂停", DownloadStatus.Failed => "下载失败", DownloadStatus.Canceled => "已取消", DownloadStatus.Queued => "排队中", _ => "" };
            Theme.Text(g, label, Theme.BodyBold, statusColor, new Rectangle((int)statsX, (int)rect.Y + 14, (int)statsW, 24), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        // 状态说明行
        string statusLine;
        Color statusLineColor;
        if (failed) { statusLine = string.IsNullOrWhiteSpace(task.Error) ? "下载失败，可重试" : task.Error; statusLineColor = Theme.Danger; }
        else if (task.Status == DownloadStatus.Downloading)
        {
            var q = string.IsNullOrEmpty(task.ActualQuality) ? "" : "  ·  " + task.ActualQuality;
            statusLine = task.StageText + q;
            statusLineColor = Theme.InkSecondary;
        }
        else if (task.Status == DownloadStatus.Merging)
        {
            statusLine = task.StageText + "  ·  " + task.MergePercent + "%" + (string.IsNullOrEmpty(task.ActualQuality) ? "" : "  ·  " + task.ActualQuality);
            statusLineColor = Theme.InkSecondary;
        }
        else { statusLine = task.SubLine; statusLineColor = task.Status == DownloadStatus.Paused ? Theme.Warning : Theme.InkSecondary; }
        Theme.Text(g, statusLine, Theme.Small, statusLineColor, new Rectangle((int)textX, (int)rect.Y + 40, Math.Max(40, (int)(statsX - textX - 10)), 20), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        // 进度条
        var bar = new RectangleF(textX, rect.Y + 67, rect.Right - 16 - textX, 6);
        Theme.FillRound(g, Color.FromArgb(239, 235, 248), bar, 3);
        var progress = task.Status == DownloadStatus.Completed ? 1.0 : task.Status == DownloadStatus.Merging ? Math.Clamp(task.MergeProgress, 0, 1) : task.Progress;
        if (progress > 0)
        {
            var fillW = Math.Max(4f, (float)(bar.Width * progress));
            fillW = Math.Min(bar.Width, fillW);
            if (task.Status == DownloadStatus.Completed) Theme.GradientRound(g, Theme.Success, Color.FromArgb(104, 214, 184), new RectangleF(bar.X, bar.Y, fillW, bar.Height), 3f, 0f);
            else if (failed) Theme.GradientRound(g, Color.FromArgb(240, 137, 154), Theme.Danger, new RectangleF(bar.X, bar.Y, fillW, bar.Height), 3f, 0f);
            else Theme.GradientRound(g, Theme.Accent, Theme.AccentEnd, new RectangleF(bar.X, bar.Y, fillW, bar.Height), 3f, 0f);
        }

        // 底部说明 + 操作按钮
        var actions = ActionsFor(task.Status);
        var bx = rect.Right - 14f;
        var btnRects = new RectangleF[actions.Count];
        for (var i = actions.Count - 1; i >= 0; i--)
        {
            var a = actions[i];
            bx -= a.Width;
            btnRects[i] = new RectangleF(bx, rect.Y + 80, a.Width, 24);
            bx -= 6;
        }
        var infoRight = actions.Count > 0 ? bx : rect.Right - 16;
        var info = "";
        switch (task.Status)
        {
            case DownloadStatus.Downloading:
                info = $"{Humanize.Bytes(task.DownloadedBytes)} / {(task.TotalBytes > 0 ? Humanize.Bytes(task.TotalBytes) : "…")}";
                if (task.SpeedBps > 0 && task.TotalBytes > 0) info += $"  ·  剩余 {task.EtaText}";
                break;
            case DownloadStatus.Resolving: info = "正在与 B 站同步最新档位与下载地址…"; break;
            case DownloadStatus.Merging: info = $"FFmpeg 无损封装中 · 已完成 {task.MergePercent}%（仅封装，不重新编码）"; break;
            case DownloadStatus.Paused: info = $"{Humanize.Bytes(task.DownloadedBytes)} / {(task.TotalBytes > 0 ? Humanize.Bytes(task.TotalBytes) : "…")}  ·  已保留断点"; break;
            case DownloadStatus.Completed:
                try { info = $"{Humanize.Bytes(new FileInfo(task.OutputPath).Exists ? new FileInfo(task.OutputPath).Length : task.TotalBytes)}  ·  {task.CompletedAt:HH:mm} 完成"; } catch { info = "下载完成"; }
                break;
            case DownloadStatus.Failed: info = "可重试续传；下载地址过期时会自动重新获取"; break;
            case DownloadStatus.Queued: info = "等待空闲下载槽位…"; break;
            case DownloadStatus.Canceled: info = "已取消，临时文件已清理"; break;
        }
        Theme.Text(g, info, Theme.Tiny, Theme.InkMuted, new Rectangle((int)textX, (int)rect.Y + 80, Math.Max(40, (int)(infoRight - textX - 8)), 24), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        for (var i = 0; i < actions.Count; i++)
        {
            var a = actions[i]; var br = btnRects[i];
            var hovered = _hoverKey == task.Id + "|" + a.Action;
            var isDanger = a.Action == "cancel" || a.Action == "remove";
            Theme.FillRound(g, hovered ? (isDanger ? Theme.DangerSoft : Theme.AccentSoft) : Theme.SurfaceSoft, br, 9f);
            if (hovered) Theme.DrawRound(g, isDanger ? Theme.Alpha(Theme.Danger, 90) : Theme.Alpha(Theme.AccentDeep, 80), br, 9f, 1f);
            Theme.Text(g, a.Label, Theme.SmallBold, hovered ? (isDanger ? Theme.Danger : Theme.AccentDeep) : Theme.InkSecondary, Rectangle.Round(br), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            _hits.Add(new ActionHit(br, task.Id, a.Action));
        }
    }
}
