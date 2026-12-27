using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LianyinBiliDown.UI;

public sealed class TextBlock : Control
{
    public TextFormatFlags Flags { get; set; } = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis;

    public TextBlock()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        ForeColor = Theme.Ink;
        Font = Theme.Body;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        Theme.Setup(e.Graphics);
        Theme.Text(e.Graphics, Text, Font, ForeColor, ClientRectangle, Flags);
    }
}

public sealed class PillTag : Control
{
    private Color _back = Theme.AccentSoft;
    private Color _fore = Theme.AccentDeep;
    public Color BackFill { get => _back; set { _back = value; Invalidate(); } }
    public Color ForeColor2 { get => _fore; set { _fore = value; Invalidate(); } }

    public PillTag()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        Font = Theme.SmallBold;
        Height = 24;
        TabStop = false;
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        Theme.Setup(e.Graphics);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.FillRound(e.Graphics, _back, r, Height / 2f);
        Theme.Text(e.Graphics, Text, Font, _fore, new Rectangle(0, 0, Width, Height), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

public enum BannerKind { Info, Success, Warning, Error }

public sealed class NoticeBanner : Control
{
    private BannerKind _kind = BannerKind.Info;
    public BannerKind Kind { get => _kind; set { _kind = value; Invalidate(); } }

    public NoticeBanner()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Height = 34;
        TabStop = false;
    }

    public void Show(string text, BannerKind kind = BannerKind.Info)
    {
        _kind = kind;
        Text = text ?? "";
        Visible = !string.IsNullOrWhiteSpace(Text);
        Invalidate();
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        Theme.Setup(e.Graphics);
        var (bg, fg, glyph) = _kind switch
        {
            BannerKind.Success => (Theme.SuccessSoft, Theme.Success, "\uE73E"),
            BannerKind.Warning => (Theme.WarningSoft, Color.FromArgb(178, 111, 23), "\uE7BA"),
            BannerKind.Error => (Theme.DangerSoft, Theme.Danger, "\uE783"),
            _ => (Theme.InfoSoft, Color.FromArgb(67, 104, 199), "\uE946")
        };
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 2f);
        Theme.FillRound(e.Graphics, bg, r, 11f);
        Theme.DrawRound(e.Graphics, Theme.Alpha(fg, 38), r, 11f, 1f);
        Theme.Icon(e.Graphics, glyph, Theme.IconSmallFont, fg, new RectangleF(12, 0, 20, Height - 1));
        Theme.Text(e.Graphics, Text, Theme.Small, fg, new Rectangle(38, 0, Math.Max(10, Width - 50), Height - 1), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}

public sealed class CoverView : Control
{
    private Image? _image;
    private string _glyph = "\uE714";
    public Image? Image { get => _image; set { _image = value; Invalidate(); } }
    public string PlaceholderGlyph { get => _glyph; set { _glyph = value; Invalidate(); } }

    public CoverView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        var r = new RectangleF(0, 0, Width - 1, Height - 1);
        var state = g.Save();
        using (var path = Theme.Round(r, 14)) g.SetClip(path);
        if (_image is not null)
        {
            var srcRatio = _image.Width / (double)_image.Height;
            var dstRatio = r.Width / r.Height;
            RectangleF src;
            if (srcRatio > dstRatio) { var w = (float)(_image.Height * dstRatio); src = new RectangleF((float)((_image.Width - w) / 2), 0, w, _image.Height); }
            else { var h = (float)(_image.Width / dstRatio); src = new RectangleF(0, (float)((_image.Height - h) / 2), _image.Width, h); }
            g.DrawImage(_image, r, src, GraphicsUnit.Pixel);
            using var shade = new LinearGradientBrush(new RectangleF(0, Height - Height * 0.35f, Width, Height * 0.35f), Color.FromArgb(0, 25, 20, 45), Color.FromArgb(95, 25, 20, 45), 90f);
            g.FillRectangle(shade, 0, Height - Height * 0.35f, Width, Height * 0.35f);
        }
        else
        {
            Theme.GradientRound(g, Color.FromArgb(236, 230, 255), Color.FromArgb(254, 228, 240), r, 14, 35f);
            using var glow = new SolidBrush(Color.FromArgb(56, Color.White));
            g.FillEllipse(glow, -r.Width * 0.15f, -r.Height * 0.35f, r.Width * 0.8f, r.Width * 0.8f);
            Theme.Icon(g, _glyph, Theme.IconLargeFont, Theme.Alpha(Theme.AccentDeep, 150), new RectangleF(18, 14, 46, 46));
            // 装饰波纹与播放按钮
            using var pen = new Pen(Color.FromArgb(80, Theme.AccentDeep), 2f);
            for (var i = 0; i < 3; i++) g.DrawArc(pen, r.Width - 96 + i * 18, r.Height - 84 + i * 14, 150, 110, 185, 80);
            var disc = new RectangleF(r.Width - 72, r.Height - 54, 34, 34);
            using var b = new LinearGradientBrush(disc, Theme.Accent, Theme.AccentEnd, 40f);
            g.FillEllipse(b, disc);
            Theme.Icon(g, "\uE768", Theme.IconSmallFont, Color.White, disc);
        }
        g.Restore(state);
        Theme.DrawRound(g, Color.FromArgb(28, 50, 40, 95), new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), 14, 1f);
    }
}

public sealed class LiangComboBox : ComboBox
{
    public LiangComboBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        Font = Theme.Body;
        BackColor = Theme.SurfaceSoft;
        ForeColor = Theme.Ink;
        ItemHeight = 28;
        IntegralHeight = false;
        MaxDropDownItems = 10;
        DropDownWidth = 430;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var g = e.Graphics;
        var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        using (var bg = new SolidBrush(selected ? Theme.PurpleSoft : Color.FromArgb(250, 249, 254))) g.FillRectangle(bg, e.Bounds);
        if (selected)
        {
            using var accent = new SolidBrush(Theme.Accent);
            g.FillRectangle(accent, e.Bounds.X + 2, e.Bounds.Y + 6, 3, e.Bounds.Height - 12);
        }
        var text = Items[e.Index]?.ToString() ?? "";
        Theme.Text(g, text, Font, selected ? Theme.AccentDeep : Theme.Ink, new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}
