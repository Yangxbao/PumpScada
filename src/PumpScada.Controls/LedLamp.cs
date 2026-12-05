using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace PumpScada.Controls;

/// <summary>
/// 指示灯：用于 PLC 连接状态、系统运行状态等。
/// </summary>
public class LedLamp : Control
{
    private bool _on;
    private bool _blink;
    private int _blinkPhase;
    private readonly System.Windows.Forms.Timer _timer;

    public LedLamp()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(18, 18);

        _timer = new System.Windows.Forms.Timer { Interval = 500 };
        _timer.Tick += (_, _) =>
        {
            _blinkPhase++;
            if (_blink) Invalidate();
        };
        _timer.Start();
    }

    [Category("数据")]
    public bool On
    {
        get => _on;
        set { _on = value; Invalidate(); }
    }

    [Category("数据")]
    public bool Blink
    {
        get => _blink;
        set { _blink = value; Invalidate(); }
    }

    [Category("外观")]
    public Color OnColor { get; set; } = Theme.Running;

    [Category("外观")]
    public Color OffColor { get; set; } = Color.FromArgb(70, 86, 105);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Prepare(g);

        var lit = _on && (!_blink || _blinkPhase % 2 == 0);
        var color = lit ? OnColor : OffColor;
        var size = Math.Min(Width, Height) - 4;
        var rect = new RectangleF((Width - size) / 2f, (Height - size) / 2f, size, size);

        if (lit)
        {
            using var glow = new Pen(Color.FromArgb(70, color), 3f);
            g.DrawEllipse(glow, rect.X - 2, rect.Y - 2, rect.Width + 4, rect.Height + 4);
        }

        using (var brush = new LinearGradientBrush(
                   Rectangle.Round(rect),
                   Color.FromArgb(255,
                       Math.Min(255, color.R + 70),
                       Math.Min(255, color.G + 70),
                       Math.Min(255, color.B + 70)),
                   color,
                   90f))
        {
            g.FillEllipse(brush, rect);
        }

        using var pen = new Pen(Color.FromArgb(160, Color.White), 0.8f);
        g.DrawEllipse(pen, rect);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Stop();
            _timer.Dispose();
        }

        base.Dispose(disposing);
    }
}
