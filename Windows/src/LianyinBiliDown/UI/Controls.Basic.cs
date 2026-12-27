using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

public enum LiangButtonStyle { Primary, Secondary, Ghost, Outline, Danger }

public sealed class LiangButton : Control
{
    private bool _hover, _down;
    public LiangButtonStyle Style { get; set; } = LiangButtonStyle.Primary;
    public string IconGlyph { get; set; } = "";
    public float Radius { get; set; } = 12f;

    public LiangButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        Font = Theme.BodyBold;
        Cursor = Cursors.Hand;
        TabStop = true;
        Size = new Size(112, 40);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Setup(g);
        var rect = new RectangleF(1, 1, Width - 3, Height - 3);
        if (rect.Width <= 1 || rect.Height <= 1) return;
        var enabled = Enabled;
        Color textColor;
        switch (Style)
        {
            case LiangButtonStyle.Primary:
                if (enabled)
                {
                    var c1 = _hover ? Theme.Mix(Theme.Accent, Color.White, 0.12f) : Theme.Accent;
                    var c2 = _hover ? Theme.Mix(Theme.AccentEnd, Color.White, 0.10f) : Theme.AccentEnd;
                    if (_down) { c1 = Theme.Mix(c1, Color.Black, 0.08f); c2 = Theme.Mix(c2, Color.Black, 0.08f); }
                    Theme.GradientRound(g, _down ? Theme.Mix(Theme.Accent, Color.Black, 0.06f) : Theme.Accent, _down ? Theme.Mix(Theme.AccentEnd, Color.Black, 0.06f) : Theme.AccentEnd, rect, Radius, 15f);
                    using var sh = new SolidBrush(Color.FromArgb(42, Theme.Accent));
                    // 柔和底光
                    using var glow = Theme.Round(new RectangleF(rect.X + 6, rect.Bottom - 5, rect.Width - 12, 8), 4);
                    g.FillPath(sh, glow);
                }
                else Theme.FillRound(g, Color.FromArgb(205, 198, 224), rect, Radius);
                textColor = enabled ? Color.White : Color.FromArgb(250, 248, 255);
                break;
            case LiangButtonStyle.Secondary:
                Theme.FillRound(g, !enabled ? Color.FromArgb(238, 235, 244) : (_hover ? Theme.Mix(Theme.AccentSoft, Theme.Accent, 0.10f) : Theme.AccentSoft), rect, Radius);
                textColor = enabled ? Theme.AccentDeep : Theme.InkMuted;
                break;
            case LiangButtonStyle.Ghost:
                if (_hover && enabled) Theme.FillRound(g, Theme.Alpha(Theme.AccentEnd, 18), rect, Radius);
                textColor = enabled ? Theme.AccentDeep : Theme.InkMuted;
                break;
            case LiangButtonStyle.Outline:
                Theme.FillRound(g, enabled ? (_hover ? Theme.SurfaceSoft : Color.White) : Theme.SurfaceSoft, rect, Radius);
                Theme.DrawRound(g, _hover && enabled ? Theme.Alpha(Theme.AccentEnd, 150) : Theme.Border, rect, Radius, 1f);
                textColor = enabled ? Theme.Ink : Theme.InkMuted;
                break;
            case LiangButtonStyle.Danger:
                Theme.FillRound(g, !enabled ? Theme.SurfaceSoft : (_hover ? Theme.Mix(Theme.DangerSoft, Theme.Danger, 0.12f) : Theme.DangerSoft), rect, Radius);
                textColor = enabled ? Theme.Danger : Theme.InkMuted;
                break;
            default:
                textColor = Theme.Ink;
                break;
        }
        if (Focused && enabled)
        {
            using var fp = new Pen(Theme.Alpha(Theme.AccentEnd, 150), 1.4f) { DashStyle = DashStyle.Dot };
            using var fr = Theme.Round(new RectangleF(2.5f, 2.5f, Width - 6, Height - 6), Math.Max(2, Radius - 2));
            g.DrawPath(fp, fr);
        }
        var text = Text ?? "";
        var iconFont = new Font(Theme.IconFamily, Math.Max(8f, Font.Size), FontStyle.Regular, GraphicsUnit.Point);
        var iconW = string.IsNullOrEmpty(IconGlyph) ? 0 : 16;
        var textSize = Theme.Measure(text, Font);
        var gap = iconW > 0 && text.Length > 0 ? 6 : 0;
        var total = iconW + gap + (int)textSize.Width;
        var x = (Width - total) / 2f;
        if (iconW > 0)
        {
            Theme.Icon(g, IconGlyph, iconFont, textColor, new RectangleF(x, 0, iconW, Height));
            x += iconW + gap;
        }
        if (text.Length > 0)
            Theme.Text(g, text, Font, textColor, new Rectangle((int)Math.Round(x), 0, (int)Math.Ceiling((double)textSize.Width) + 4, Height),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

public sealed class CardPanel : Panel
{
    public int Radius { get; set; } = 18;
    public Color Fill { get; set; } = Theme.Surface;
    public Color BorderColor { get; set; } = Theme.Border;
    public bool Shadow { get; set; } = true;

    public CardPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        var rect = new RectangleF(1, 1, Width - 2, Height - (Shadow ? 6 : 2));
        if (rect.Width <= 0 || rect.Height <= 0) return;
        if (Shadow)
        {
            Theme.FillRound(g, Color.FromArgb(10, 42, 32, 84), new RectangleF(rect.X + 1, rect.Y + 3, rect.Width - 2, rect.Height), Radius);
            Theme.FillRound(g, Color.FromArgb(10, 42, 32, 84), new RectangleF(rect.X + 3, rect.Y + 5, rect.Width - 6, rect.Height - 1), Radius);
        }
        Theme.FillRound(g, Fill, rect, Radius);
        Theme.DrawRound(g, BorderColor, rect, Radius, 1f);
    }
}

public sealed class PillTextBox : Panel
{
    private bool _focused;
    private Color _boxColor = Color.White;
    private Color _borderColor = Theme.Border;
    public TextBox Input { get; }
    public string LeftIconGlyph { get; set; } = "";
    public int LeftPadding { get; set; } = 16;
    public int RightPadding { get; set; } = 12;
    public float Radius { get; set; } = 12f;
    /// <summary>是否在输入框右侧显示一键清空按钮（×）。</summary>
    public bool ShowClear { get; set; }

    public Color BoxColor
    {
        get => _boxColor;
        set { _boxColor = value; if (Input is not null) { Input.BackColor = value; } Invalidate(); }
    }

    public Color BorderColor
    {
        get => _borderColor;
        set { _borderColor = value; Invalidate(); }
    }

    public override string Text
    {
        get => Input.Text;
        set => Input.Text = value;
    }

    public string Placeholder
    {
        get => Input.PlaceholderText;
        set => Input.PlaceholderText = value;
    }

    public PillTextBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Input = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Font = Theme.Body,
            ForeColor = Theme.Ink,
            BackColor = _boxColor,
            AutoSize = false
        };
        Input.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        Input.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        Input.TextChanged += (_, e) => { OnTextChanged(e); if (ShowClear) Invalidate(); };
        Controls.Add(Input);
    }

    public void FocusInput() => Input.Focus();

    public void SelectAllInput() { Input.Focus(); Input.SelectAll(); }

    public void TestClearClick()
    {
        if (!ShowClear) return;
        Input.Text = "";
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var x = LeftPadding + (string.IsNullOrEmpty(LeftIconGlyph) ? 0 : 28);
        var h = Input.PreferredHeight;
        Input.SetBounds(x, Math.Max(0, (Height - h) / 2), Math.Max(10, Width - x - RightPadding - (ShowClear ? 32 : 0)), h);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        if (Input is not null) Input.Enabled = Enabled;
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Setup(g);
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (rect.Width <= 1 || rect.Height <= 1) return;
        Theme.FillRound(g, Enabled ? _boxColor : Theme.SurfaceSoft, rect, Radius);
        Theme.DrawRound(g, _focused ? Theme.Accent : _borderColor, rect, Radius, _focused ? 1.5f : 1f);
        if (!string.IsNullOrEmpty(LeftIconGlyph))
            Theme.Icon(g, LeftIconGlyph, Theme.IconSmallFont, _focused ? Theme.AccentDeep : Theme.InkMuted, new RectangleF(LeftPadding, 0, 20, Height));
        if (ShowClear && Input.TextLength > 0)
        {
            var clear = ClearRect();
            var hover = clear.Contains(PointToClient(Cursor.Position));
            Theme.Icon(g, "\uE711", Theme.TinyIconFont, hover ? Theme.AccentDeep : Theme.InkMuted, clear);
        }
    }

    private RectangleF ClearRect() => new(Width - RightPadding - 28, 0, 28, Height);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Cursor = ShowClear && Input.TextLength > 0 && ClearRect().Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Cursor = Cursors.Default;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && ShowClear && Input.TextLength > 0 && ClearRect().Contains(e.Location))
        {
            Input.Text = "";
            Input.Focus();
            Invalidate();
            return;
        }
        base.OnMouseDown(e);
    }
}

public sealed class AccountChip : Control
{
    private bool _hover;
    private UserProfile? _profile;
    private Image? _avatar;
    private bool _busy;

    public AccountChip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Size = new Size(210, 48);
        TabStop = false;
    }

    public void SetAccount(UserProfile? profile, Image? avatar, bool busy = false)
    {
        _profile = profile;
        _avatar = avatar;
        _busy = busy;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Setup(g);
        var rect = new RectangleF(1, 1, Width - 3, Height - 4);
        Theme.FillRound(g, Color.FromArgb(12, 42, 32, 84), new RectangleF(rect.X + 1, rect.Y + 2, rect.Width - 2, rect.Height), 22);
        Theme.FillRound(g, _hover ? Theme.SurfaceSoft : Color.White, rect, 22);
        Theme.DrawRound(g, _hover ? Theme.Alpha(Theme.Accent, 150) : Theme.Border, rect, 22);
        var av = new RectangleF(rect.X + 8, rect.Y + (rect.Height - 32) / 2f, 32, 32);
        var name = _profile?.Name ?? "";
        Theme.DrawAvatar(g, av, _avatar, !string.IsNullOrEmpty(name) ? name[..1] : "♪");
        var loggedIn = _profile?.IsLogin == true;
        var title = _busy ? "正在验证登录…" : loggedIn ? name : "点击登录";
        string sub;
        if (_busy) sub = "与 B 站安全同步中";
        else if (loggedIn) sub = (_profile!.IsVip ? "大会员 · " : "") + $"LV{_profile.Level} · 已登录";
        else sub = "同步 4K · Hi-Res 画质";
        var textX = av.Right + 9;
        Theme.Text(g, title, Theme.BodyBold, Theme.Ink, new Rectangle((int)textX, (int)rect.Y + 5, Width - (int)textX - 34, 20), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        Theme.Text(g, sub, Theme.Tiny, loggedIn ? Theme.AccentDeep : Theme.InkSecondary, new Rectangle((int)textX, (int)rect.Y + 24, Width - (int)textX - 30, 16), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        Theme.Icon(g, "\uE76C", Theme.IconSmallFont, Theme.InkMuted, new RectangleF(rect.Right - 28, rect.Y, 22, rect.Height));
    }
}

public sealed class WindowBar : Control
{
    private int _hover = -1;
    public string Tagline { get; set; } = "把喜欢的画面与声音，轻轻收进记忆里";
    public bool IsMaximized { get; set; }
    public event Action? MinimizeRequested;
    public event Action? MaximizeRequested;
    public event Action? CloseRequested;
    public event Action? DragRequested;

    public WindowBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Height = 42;
    }

    private Rectangle ButtonRect(int index)
    {
        var w = 42; var h = 30; var top = (Height - h) / 2;
        return new Rectangle(Width - 12 - (3 - index) * (w + 2), top, w, h);
    }

    private int HitTest(Point p)
    {
        for (var i = 0; i < 3; i++) if (ButtonRect(i).Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var h = HitTest(e.Location);
        if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        var h = HitTest(e.Location);
        if (e.Button == MouseButtons.Left && h >= 0)
        {
            if (h == 0) MinimizeRequested?.Invoke();
            else if (h == 1) MaximizeRequested?.Invoke();
            else CloseRequested?.Invoke();
            return;
        }
        if (e.Button == MouseButtons.Left)
        {
            DragRequested?.Invoke();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && HitTest(e.Location) < 0) MaximizeRequested?.Invoke();
        base.OnMouseDoubleClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        // 左侧问候语
        using (var dot = new LinearGradientBrush(new RectangleF(26, 18, 6, 6), Theme.Accent, Theme.AccentEnd, 45f))
            g.FillEllipse(dot, 26, 18, 6, 6);
        Theme.Text(g, Tagline, Theme.Tiny, Theme.InkMuted, new Rectangle(40, 0, Math.Max(50, Width - 160), Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        for (var i = 0; i < 3; i++)
        {
            var r = ButtonRect(i);
            if (_hover == i) Theme.FillRound(g, i == 2 ? Theme.Danger : Color.FromArgb(236, 232, 247), new RectangleF(r.X, r.Y, r.Width, r.Height), 9);
            var color = _hover == i && i == 2 ? Color.White : (_hover == i ? Theme.Ink : Theme.InkSecondary);
            var glyph = i == 0 ? "\uE921" : i == 1 ? (IsMaximized ? "\uE923" : "\uE922") : "\uE8BB";
            Theme.Icon(g, glyph, Theme.IconSmallFont, color, new RectangleF(r.X, r.Y, r.Width, r.Height));
        }
    }
}

public sealed class NavSidebar : Control
{
    public sealed record NavEntry(string Key, string Label, string Glyph);
    public static readonly NavEntry[] Entries =
    {
        new("download", "下载", "\uE896"),
        new("queue", "任务队列", "\uE8FD"),
        new("downloaded", "已下载", "\uE8B7"),
        new("library", "稍后再看", "\uE81C"),
        new("settings", "设置", "\uE713"),
        new("about", "关于", "\uE946")
    };

    private string _selected = "download";
    private string _badge = "";
    private int _hover = -1;
    private bool _hoverAuthor;
    private float _highlightY = -1;
    private float _targetHighlightY = -1;
    private readonly System.Windows.Forms.Timer _navAnimTimer;
    private readonly List<(Rectangle rect, string key)> _navHits = new();
    public event Action<string>? NavChanged;

    public string SelectedKey
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            _targetHighlightY = 132 + Math.Max(0, Array.FindIndex(Entries, e => e.Key == value)) * 54;
            if (_highlightY < 0) _highlightY = _targetHighlightY;
            _navAnimTimer.Start();
            Invalidate();
        }
    }

    public string TaskBadge
    {
        get => _badge;
        set { if (_badge != value) { _badge = value; Invalidate(); } }
    }

    public NavSidebar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.SideBottom;
        Width = 212;
        TabStop = false;
        _navAnimTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _navAnimTimer.Tick += (_, _) =>
        {
            if (_targetHighlightY < 0) { _navAnimTimer.Stop(); return; }
            var delta = _targetHighlightY - _highlightY;
            if (Math.Abs(delta) < 0.6f)
            {
                _highlightY = _targetHighlightY;
                _navAnimTimer.Stop();
            }
            else _highlightY += delta * 0.28f;
            Invalidate(new Rectangle(0, 124, Width, 54 * Entries.Length + 12));
        };
    }

    private Rectangle NavRect(int i) => new(16, 132 + i * 54, Width - 32, 46);
    private Rectangle AuthorRect => new(16, Height - 134, Width - 32, 118);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var hover = -1;
        for (var i = 0; i < Entries.Length; i++) if (NavRect(i).Contains(e.Location)) { hover = i; break; }
        var author = AuthorRect.Contains(e.Location);
        if (hover != _hover || author != _hoverAuthor)
        {
            _hover = hover; _hoverAuthor = author;
            Cursor = hover >= 0 || author ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; _hoverAuthor = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            for (var i = 0; i < Entries.Length; i++)
            {
                if (NavRect(i).Contains(e.Location))
                {
                    NavChanged?.Invoke(Entries[i].Key);
                    return;
                }
            }
            if (AuthorRect.Contains(e.Location)) NavChanged?.Invoke("about");
        }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Setup(g);
        using (var bg = new LinearGradientBrush(ClientRectangle, Theme.SideTop, Theme.SideBottom, 90f)) g.FillRectangle(bg, ClientRectangle);
        // 星海涟漪装饰
        using (var glow = new SolidBrush(Color.FromArgb(34, 250, 112, 158)))
            g.FillEllipse(glow, -80, Height - 210, 250, 250);
        using (var p = new Pen(Color.FromArgb(26, 255, 255, 255), 1.4f))
        {
            for (var i = 0; i < 3; i++) g.DrawArc(p, 118 - 210 - i * 26, Height - 205 + i * 6, 420 + i * 52, 330 + i * 40, 195, 86);
        }
        Theme.DrawBrandMark(g, new RectangleF(24, 28, 42, 42));
        Theme.Text(g, "涟音", new Font(Theme.UiFamily, 17.5f, FontStyle.Bold, GraphicsUnit.Point), Color.White, new Rectangle(76, 24, 120, 30), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        Theme.Text(g, "BiliDown", new Font(Theme.UiFamily, 8.8f, FontStyle.Bold, GraphicsUnit.Point), Theme.Accent, new Rectangle(79, 52, 110, 18), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        Theme.Text(g, "把喜欢的，轻轻收藏。", Theme.Tiny, Color.FromArgb(124, 255, 255, 255), new Rectangle(26, 88, Width - 40, 20), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        var selectedIndex = Array.FindIndex(Entries, e => e.Key == _selected);
        if (selectedIndex < 0) selectedIndex = 0;
        if (_highlightY < 0) _highlightY = 132 + selectedIndex * 54;
        var highlightRect = new RectangleF(16, _highlightY, Width - 32, 46);
        Theme.GradientRound(g, Color.FromArgb(124, 250, 112, 158), Color.FromArgb(116, 125, 105, 246), highlightRect, 13, 10f);
        Theme.DrawRound(g, Color.FromArgb(44, 255, 255, 255), highlightRect, 13, 1f);
        using (var bar = new LinearGradientBrush(new RectangleF(highlightRect.X + 1, highlightRect.Y + 12, 4, 22), Theme.Accent, Color.FromArgb(168, 156, 255), 90f))
            Theme.FillRound(g, Theme.Accent, new RectangleF(highlightRect.X + 3, highlightRect.Y + 13, 4, 20), 2);

        for (var i = 0; i < Entries.Length; i++)
        {
            var r = NavRect(i);
            var active = Entries[i].Key == _selected;
            if (!active && _hover == i)
            {
                Theme.FillRound(g, Color.FromArgb(20, 255, 255, 255), new RectangleF(r.X, r.Y, r.Width, r.Height), 13);
            }
            var fg = active ? Color.White : Color.FromArgb(188, 255, 255, 255);
            Theme.Icon(g, Entries[i].Glyph, Theme.IconFont, fg, new RectangleF(r.X + 16, r.Y, 24, r.Height));
            Theme.Text(g, Entries[i].Label, active ? Theme.BodyBold : Theme.Body, fg, new Rectangle(r.X + 48, r.Y, r.Width - 70, r.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (Entries[i].Key == "queue" && !string.IsNullOrWhiteSpace(_badge))
            {
                var sz = Theme.Measure(_badge, Theme.SmallBold);
                var bw = Math.Max(24, sz.Width + 14);
                var pill = new RectangleF(r.Right - bw - 10, r.Y + (r.Height - 21) / 2f, bw, 21);
                Theme.FillRound(g, active ? Color.White : Theme.Accent, pill, 10.5f);
                Theme.Text(g, _badge, Theme.SmallBold, active ? Theme.AccentDeep : Color.White, Rectangle.Round(pill), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        // 作者卡片
        var ar = AuthorRect;
        Theme.FillRound(g, _hoverAuthor ? Color.FromArgb(28, 255, 255, 255) : Color.FromArgb(16, 255, 255, 255), new RectangleF(ar.X, ar.Y, ar.Width, ar.Height), 15);
        Theme.DrawRound(g, Color.FromArgb(26, 255, 255, 255), new RectangleF(ar.X, ar.Y, ar.Width, ar.Height), 15);
        var av = new RectangleF(ar.X + 13, ar.Y + 13, 34, 34);
        using (var b = new LinearGradientBrush(av, Theme.Accent, Theme.AccentEnd, 35f)) g.FillEllipse(b, av);
        Theme.Icon(g, "\uE77B", Theme.IconSmallFont, Color.White, av);
        Theme.Text(g, "ManYi（LuLu）", Theme.BodyBold, Color.White, new Rectangle(ar.X + 55, ar.Y + 11, ar.Width - 64, 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        Theme.Text(g, "作者 · 独立开发", Theme.Tiny, Color.FromArgb(160, 255, 255, 255), new Rectangle(ar.X + 55, ar.Y + 32, ar.Width - 64, 18), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        using (var line = new Pen(Color.FromArgb(26, 255, 255, 255), 1f)) g.DrawLine(line, ar.X + 13, ar.Y + 61, ar.Right - 13, ar.Y + 61);
        Theme.Icon(g, "\uE715", Theme.TinyIconFont, Color.FromArgb(170, 255, 255, 255), new RectangleF(ar.X + 13, ar.Y + 69, 18, 18));
        Theme.Text(g, AppInfo.Email, Theme.Tiny, Color.FromArgb(190, 255, 255, 255), new Rectangle(ar.X + 33, ar.Y + 67, ar.Width - 42, 20), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        Theme.Text(g, $"v{AppInfo.Version}  ·  2026  ·  点击查看关于", Theme.Tiny, Color.FromArgb(124, 255, 255, 255), new Rectangle(ar.X + 13, ar.Y + 91, ar.Width - 26, 18), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _navAnimTimer.Stop(); _navAnimTimer.Dispose(); }
        base.Dispose(disposing);
    }
}
