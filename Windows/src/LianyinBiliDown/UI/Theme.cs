using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace LianyinBiliDown.UI;

public static class Theme
{
    public static readonly Color Bg = Color.FromArgb(247, 245, 252);
    public static readonly Color BgSoft = Color.FromArgb(250, 249, 254);
    public static readonly Color Surface = Color.White;
    public static readonly Color SurfaceSoft = Color.FromArgb(248, 246, 253);
    public static readonly Color Ink = Color.FromArgb(37, 32, 61);
    public static readonly Color InkSecondary = Color.FromArgb(119, 113, 146);
    public static readonly Color InkMuted = Color.FromArgb(165, 160, 186);
    public static readonly Color Border = Color.FromArgb(235, 231, 246);
    public static readonly Color BorderStrong = Color.FromArgb(219, 213, 237);
    public static readonly Color Accent = Color.FromArgb(250, 112, 158);
    public static readonly Color AccentEnd = Color.FromArgb(125, 105, 246);
    public static readonly Color AccentDeep = Color.FromArgb(101, 89, 232);
    public static readonly Color AccentSoft = Color.FromArgb(253, 236, 243);
    public static readonly Color PurpleSoft = Color.FromArgb(239, 235, 255);
    public static readonly Color Success = Color.FromArgb(31, 171, 134);
    public static readonly Color SuccessSoft = Color.FromArgb(230, 247, 241);
    public static readonly Color Danger = Color.FromArgb(229, 83, 108);
    public static readonly Color DangerSoft = Color.FromArgb(253, 235, 239);
    public static readonly Color Warning = Color.FromArgb(224, 146, 49);
    public static readonly Color WarningSoft = Color.FromArgb(254, 244, 228);
    public static readonly Color InfoSoft = Color.FromArgb(234, 241, 255);
    public static readonly Color Info = Color.FromArgb(74, 119, 230);
    public static readonly Color SideTop = Color.FromArgb(27, 22, 57);
    public static readonly Color SideBottom = Color.FromArgb(39, 30, 76);

    public const string UiFamily = "Microsoft YaHei UI";
    public const string IconFamily = "Segoe MDL2 Assets";

    public static readonly Font H1 = new(UiFamily, 22f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font H2 = new(UiFamily, 14.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font H3 = new(UiFamily, 11f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font Body = new(UiFamily, 9.5f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font BodyBold = new(UiFamily, 9.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font Small = new(UiFamily, 8.5f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font SmallBold = new(UiFamily, 8.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font Tiny = new(UiFamily, 7.6f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font Number = new("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font NumberSmall = new("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font IconSmallFont = new(IconFamily, 9f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font IconFont = new(IconFamily, 11f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font IconLargeFont = new(IconFamily, 17f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font TinyIconFont = new(IconFamily, 7f, FontStyle.Regular, GraphicsUnit.Point);

    public static Color Alpha(Color c, int a) => Color.FromArgb(Math.Clamp(a, 0, 255), c.R, c.G, c.B);
    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    public static void Setup(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Max(1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRound(Graphics g, Color color, RectangleF r, float radius)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        using var path = Round(r, radius);
        using var b = new SolidBrush(color);
        g.FillPath(b, path);
    }

    public static void DrawRound(Graphics g, Color color, RectangleF r, float radius, float width = 1f)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        using var path = Round(r, Math.Max(0.5f, radius - width / 2));
        using var p = new Pen(color, width);
        g.DrawPath(p, path);
    }

    public static void GradientRound(Graphics g, Color c1, Color c2, RectangleF r, float radius, float angle = 0f)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        using var path = Round(r, radius);
        using var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), c1, c2, angle);
        g.FillPath(b, path);
    }

    public static void Text(Graphics g, string text, Font font, Color color, Rectangle bounds,
        TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis)
    {
        if (string.IsNullOrEmpty(text) || bounds.Width <= 0 || bounds.Height <= 0) return;
        TextRenderer.DrawText(g, text, font, bounds, color, flags);
    }

    public static Size Measure(string text, Font font)
    {
        return TextRenderer.MeasureText(text ?? "", font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }

    public static void Icon(Graphics g, string glyph, Font font, Color color, RectangleF bounds, bool centered = true)
    {
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoClip };
        if (!centered) sf.Alignment = StringAlignment.Near;
        using var b = new SolidBrush(color);
        var rect = new RectangleF(bounds.X, bounds.Y, Math.Max(1, bounds.Width), Math.Max(1, bounds.Height));
        g.DrawString(glyph, font, b, rect, sf);
    }

    public static Image? CropToFill(Image source, int width, int height)
    {
        if (width <= 0 || height <= 0) return null;
        var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var srcRatio = source.Width / (double)source.Height;
        var dstRatio = width / (double)height;
        RectangleF src;
        if (srcRatio > dstRatio)
        {
            var w = source.Height * dstRatio;
            src = new RectangleF((float)((source.Width - w) / 2), 0, (float)w, source.Height);
        }
        else
        {
            var h = source.Width / dstRatio;
            src = new RectangleF(0, (float)((source.Height - h) / 2), source.Width, (float)h);
        }
        g.DrawImage(source, new Rectangle(0, 0, width, height), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel);
        return bmp;
    }

    public static void DrawAvatar(Graphics g, RectangleF rect, Image? image, string fallbackText)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(rect);
        if (image is not null)
        {
            var state = g.Save();
            g.SetClip(path);
            var srcRatio = image.Width / (double)image.Height;
            var dstRatio = rect.Width / (double)rect.Height;
            RectangleF src;
            if (srcRatio > dstRatio)
            {
                var sw = (float)(image.Height * dstRatio);
                src = new RectangleF((float)((image.Width - sw) / 2), 0, sw, image.Height);
            }
            else
            {
                var sh = (float)(image.Width / dstRatio);
                src = new RectangleF(0, (float)((image.Height - sh) / 2), image.Width, sh);
            }
            g.DrawImage(image, rect, src, GraphicsUnit.Pixel);
            g.Restore(state);
        }
        else
        {
            using var b = new LinearGradientBrush(rect, Accent, AccentEnd, 45f);
            g.FillEllipse(b, rect);
            if (!string.IsNullOrWhiteSpace(fallbackText))
                Icon(g, fallbackText, new Font(UiFamily, rect.Height * 0.34f, FontStyle.Bold, GraphicsUnit.Pixel), Color.White, rect);
        }
    }

    public static void DrawBrandMark(Graphics g, RectangleF rect)
    {
        GradientRound(g, Color.FromArgb(100, 99, 255), Color.FromArgb(247, 111, 164), rect, rect.Width * 0.28f, 35f);
        var c = new PointF(rect.X + rect.Width * 0.50f, rect.Y + rect.Height * 0.50f);
        // white disc
        using (var wb = new SolidBrush(Color.FromArgb(248, 255, 255, 255)))
            g.FillEllipse(wb, rect.X + rect.Width * 0.18f, rect.Y + rect.Height * 0.18f, rect.Width * 0.64f, rect.Height * 0.64f);
        using var path = new GraphicsPath();
        var cx = c.X + rect.Width * 0.015f;
        var r = rect.Width * 0.135f;
        path.AddPolygon(new[]
        {
            new PointF(cx - r * 0.55f, c.Y - r * 0.95f),
            new PointF(cx - r * 0.55f, c.Y + r * 0.95f),
            new PointF(cx + r * 1.05f, c.Y)
        });
        using (var b = new LinearGradientBrush(new RectangleF(cx - r, c.Y - r, r * 2.2f, r * 2f), Color.FromArgb(105, 92, 235), Color.FromArgb(240, 92, 160), 25f))
        using (var pen = new Pen(b, Math.Max(1f, rect.Width * 0.045f)) { LineJoin = LineJoin.Round })
        {
            g.DrawPolygon(pen, path.PathPoints);
        }
        // sparkle
        using var star = new SolidBrush(Color.FromArgb(225, 255, 255, 255));
        var sx = rect.X + rect.Width * 0.78f; var sy = rect.Y + rect.Height * 0.22f; var sr = rect.Width * 0.055f;
        g.FillPolygon(star, new[] { new PointF(sx, sy - sr), new PointF(sx + sr * 0.28f, sy - sr * 0.28f), new PointF(sx + sr, sy), new PointF(sx + sr * 0.28f, sy + sr * 0.28f), new PointF(sx, sy + sr), new PointF(sx - sr * 0.28f, sy + sr * 0.28f), new PointF(sx - sr, sy), new PointF(sx - sr * 0.28f, sy - sr * 0.28f) });
    }
}
