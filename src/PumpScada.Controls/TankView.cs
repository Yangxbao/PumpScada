using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace PumpScada.Controls;

/// <summary>
/// 水箱/储罐控件：液位高度 + 水面波纹 + 百分比。
/// 波纹用一个 66ms 的定时器推动相位，肉眼看起来像在流动。
/// </summary>
public class TankView : Control
{
    private readonly System.Windows.Forms.Timer _timer;
    private float _phase;
    private double _value;
    private double _maximum = 3;
    private string _caption = string.Empty;
    private string _unit = "m";
    private int _decimals = 2;

    public TankView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        ForeColor = Theme.Text;

        _timer = new System.Windows.Forms.Timer { Interval = 60 };
        _timer.Tick += (_, _) =>
        {
            _phase += 0.16f;
            if (_phase > MathF.PI * 2) _phase -= MathF.PI * 2;
            Invalidate();
        };
        _timer.Start();
    }

    [Category("数据")]
    public double Value
    {
        get => _value;
        set
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => Value = value));
                return;
            }

            _value = value;
            Invalidate();
        }
    }

    [Category("数据")]
    public double Maximum
    {
        get => _maximum;
        set { _maximum = value <= 0 ? 1 : value; Invalidate(); }
    }

    [Category("数据")]
    public string Caption
    {
        get => _caption;
        set { _caption = value; Invalidate(); }
    }

    [Category("数据")]
    public string Unit
    {
        get => _unit;
        set { _unit = value; Invalidate(); }
    }

    [Category("数据")]
    public int Decimals
    {
        get => _decimals;
        set { _decimals = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Prepare(g);

        using (var brush = new SolidBrush(Theme.TextDim))
        {
            g.DrawString(_caption, Theme.Font(9f), brush, 4, 2);
        }

        var body = new RectangleF(10, 24, Width - 20, Height - 30);
        if (body.Width < 10 || body.Height < 20) return;

        var ratio = Math.Clamp(_value / _maximum, 0, 1);

        // 罐体
        using (var path = Theme.RoundedRect(body, 10))
        using (var brush = new LinearGradientBrush(
                   Rectangle.Round(body),
                   Color.FromArgb(44, 74, 112),
                   Color.FromArgb(8, 18, 34),
                   0f))
        {
            g.FillPath(brush, path);
        }

        var inner = RectangleF.Inflate(body, -3, -3);
        using (var path = Theme.RoundedRect(inner, 8))
        {
            var state = g.Save();
            g.SetClip(path, CombineMode.Intersect);

            using (var brush = new SolidBrush(Color.FromArgb(6, 12, 22)))
            {
                g.FillRectangle(brush, inner);
            }

            DrawLiquid(g, inner, ratio);

            g.Restore(state);
        }

        using (var pen = new Pen(Color.FromArgb(170, Theme.Accent), 1.6f))
        using (var path = Theme.RoundedRect(body, 10))
        {
            g.DrawPath(pen, path);
        }

        DrawTicks(g, body);
        DrawTexts(g, body, ratio);
    }

    private void DrawLiquid(Graphics g, RectangleF inner, double ratio)
    {
        if (ratio <= 0.001) return;

        var levelHeight = (float)(inner.Height * ratio);
        var surface = inner.Bottom - levelHeight;
        const float amplitude = 3.2f;

        using var path = new GraphicsPath();
        path.AddLine(inner.Left, inner.Bottom, inner.Left, surface);

        for (var x = 0f; x <= inner.Width; x += 3f)
        {
            var y = surface + (float)Math.Sin(x / 26f + _phase) * amplitude
                              + (float)Math.Sin(x / 11f - _phase * 1.3f) * amplitude * 0.35f;
            path.AddLine(inner.Left + x, y, inner.Left + x + 3f, y);
        }

        path.AddLine(inner.Right, surface, inner.Right, inner.Bottom);
        path.CloseFigure();

        using (var brush = new LinearGradientBrush(
                   new RectangleF(inner.X, surface, inner.Width, Math.Max(levelHeight, 1)),
                   Color.FromArgb(230, 0, 196, 220),
                   Color.FromArgb(235, 0, 78, 150),
                   90f))
        {
            g.FillPath(brush, path);
        }

        // 水面高光
        using var pen = new Pen(Color.FromArgb(220, 170, 250, 255), 1.6f);
        g.DrawPath(pen, path);

        // 左侧竖向反光
        using var highlight = new LinearGradientBrush(
            new RectangleF(inner.X + 4, inner.Y, inner.Width * 0.22f, inner.Height),
            Color.FromArgb(70, 255, 255, 255),
            Color.FromArgb(0, 255, 255, 255),
            0f);
        g.FillRectangle(highlight, inner.X + 4, inner.Y + 4, inner.Width * 0.18f, inner.Height - 8);
    }

    private void DrawTicks(Graphics g, RectangleF body)
    {
        using var pen = new Pen(Color.FromArgb(120, Theme.TextDim), 1f);
        for (var i = 0; i <= 10; i++)
        {
            var y = body.Bottom - body.Height * i / 10f;
            var length = i % 5 == 0 ? 10f : 5f;
            g.DrawLine(pen, body.Right - length - 2, y, body.Right - 2, y);
        }
    }

    private void DrawTexts(Graphics g, RectangleF body, double ratio)
    {
        var percent = (ratio * 100).ToString("F0") + "%";
        var percentFont = Theme.Font(Math.Clamp(body.Height * 0.11f, 10f, 22f), FontStyle.Bold);
        var size = g.MeasureString(percent, percentFont);

        using (var brush = new SolidBrush(Color.FromArgb(240, Color.White)))
        {
            g.DrawString(percent, percentFont, brush,
                body.X + (body.Width - size.Width) / 2f,
                body.Y + body.Height * 0.34f - size.Height / 2f);
        }

        var valueText = $"{_value.ToString("F" + _decimals)} {_unit}";
        var valueSize = g.MeasureString(valueText, Theme.Font(8f));
        using (var brush = new SolidBrush(Color.FromArgb(230, 210, 255, 255)))
        {
            g.DrawString(valueText, Theme.Font(8f), brush,
                body.X + (body.Width - valueSize.Width) / 2f,
                body.Bottom - valueSize.Height - 8);
        }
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
