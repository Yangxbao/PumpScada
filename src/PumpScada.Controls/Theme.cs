using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace PumpScada.Controls;

/// <summary>
/// 全局配色与字体。工业深蓝风格，所有自绘控件统一从这里取色。
/// </summary>
public static class Theme
{
    public static readonly Color Background = Color.FromArgb(7, 16, 32);
    public static readonly Color BackgroundDeep = Color.FromArgb(4, 9, 20);
    public static readonly Color Panel = Color.FromArgb(11, 26, 50);
    public static readonly Color PanelLight = Color.FromArgb(17, 38, 70);
    public static readonly Color Border = Color.FromArgb(24, 86, 150);
    public static readonly Color Accent = Color.FromArgb(0, 190, 255);
    public static readonly Color AccentDim = Color.FromArgb(0, 110, 170);
    public static readonly Color Text = Color.FromArgb(214, 235, 255);
    public static readonly Color TextDim = Color.FromArgb(120, 158, 196);
    public static readonly Color Running = Color.FromArgb(0, 225, 130);
    public static readonly Color Stopped = Color.FromArgb(120, 145, 170);
    public static readonly Color Fault = Color.FromArgb(255, 66, 66);
    public static readonly Color Warning = Color.FromArgb(255, 178, 32);
    public static readonly Color Critical = Color.FromArgb(255, 82, 82);

    private static readonly Dictionary<(float Size, FontStyle Style), Font> FontCache = new();

    /// <summary>字体缓存，避免每次 OnPaint 都 new Font 造成 GDI 句柄泄漏。</summary>
    public static Font Font(float size, FontStyle style = FontStyle.Regular)
    {
        var key = (size, style);
        if (FontCache.TryGetValue(key, out var font)) return font;

        font = new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
        FontCache[key] = font;
        return font;
    }

    public static void Prepare(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }

    public static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
