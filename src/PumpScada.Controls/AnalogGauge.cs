using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace PumpScada.Controls;

/// <summary>
/// 自绘指针式仪表盘（GDI+）。
/// 不用任何第三方控件库：外圈、刻度、指针、数字值全部用 Graphics 画出来，
/// 想改配色或加报警色带，只改这一个 OnPaint 即可。
/// </summary>
public class AnalogGauge : Control
{
    private const double StartAngle = 135.0;   // GDI+ 角度：0° 在 3 点钟方向，顺时针为正
    private const double SweepAngle = 270.0;

    private readonly System.Windows.Forms.Timer _animation;
    private double _value;
    private double _displayValue;
    private string _caption = string.Empty;
    private string _unit = string.Empty;
    private int _decimals = 2;

    public AnalogGauge()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        ForeColor = Theme.Text;

        _animation = new System.Windows.Forms.Timer { Interval = 33 };
        _animation.Tick += (_, _) =>
        {
            var delta = _value - _displayValue;
            if (Math.Abs(delta) < Math.Abs(Maximum - Minimum) * 0.0008)
            {
                _displayValue = _value;
                _animation.Stop();
            }
            else
            {
                _displayValue += delta * 0.22;
            }

            Invalidate();
        };
    }

    [Category("数据")]
    public double Minimum { get; set; }

    [Category("数据")]
    public double Maximum { get; set; } = 100;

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

            if (Math.Abs(_value - value) < 1e-9) return;

            _value = value;
            if (!_animation.Enabled) _animation.Start();
        }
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

    /// <summary>高限色带起点，null 表示不画。</summary>
    [Category("外观")]
    public double? WarningFrom { get; set; }

    /// <summary>高高限色带起点，null 表示不画。</summary>
    [Category("外观")]
    public double? DangerFrom { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Prepare(g);

        var dialSize = Math.Min(Width - 8, Height - 28);
        if (dialSize < 40) return;

        var dial = new RectangleF((Width - dialSize) / 2f, 2, dialSize, dialSize);
        var center = new PointF(dial.X + dial.Width / 2f, dial.Y + dial.Height / 2f);
        var radius = dial.Width / 2f;

        DrawRing(g, dial, center, radius);
        DrawTicks(g, center, radius);
        DrawZone(g, center, radius, WarningFrom, Theme.Warning);
        DrawZone(g, center, radius, DangerFrom, Theme.Critical);
        DrawNeedle(g, center, radius);
        DrawValueBox(g, dial);
        DrawCaption(g, 2 + dialSize + 2);
    }

    private void DrawCaption(Graphics g, float top)
    {
        if (string.IsNullOrEmpty(_caption)) return;

        var font = Theme.Font(8.5f);
        var size = g.MeasureString(_caption, font);
        using var brush = new SolidBrush(Theme.TextDim);
        g.DrawString(_caption, font, brush, (Width - size.Width) / 2f, Math.Min(top, Height - size.Height));
    }

    private void DrawRing(Graphics g, RectangleF dial, PointF center, float radius)
    {
        using (var brush = new LinearGradientBrush(
                   Rectangle.Round(dial),
                   Color.FromArgb(46, 96, 158),
                   Color.FromArgb(5, 14, 28),
                   60f))
        {
            g.FillEllipse(brush, dial);
        }

        using (var pen = new Pen(Color.FromArgb(150, Theme.AccentDim), 2f))
        {
            g.DrawEllipse(pen, dial);
        }

        var inner = RectangleF.Inflate(dial, -radius * 0.11f, -radius * 0.11f);
        using (var brush = new LinearGradientBrush(
                   Rectangle.Round(inner),
                   Color.FromArgb(18, 38, 66),
                   Color.FromArgb(2, 7, 15),
                   90f))
        {
            g.FillEllipse(brush, Rectangle.Round(inner));
        }

        using var glow = new Pen(Color.FromArgb(60, Theme.Accent), 1f);
        g.DrawEllipse(glow, inner);
    }

    private void DrawTicks(Graphics g, PointF center, float radius)
    {
        var outer = radius * 0.90f;
        var majorLength = radius * 0.13f;
        var minorLength = radius * 0.06f;

        for (var i = 0; i <= 50; i++)
        {
            var isMajor = i % 5 == 0;
            var angle = StartAngle + SweepAngle * i / 50.0;
            var length = isMajor ? majorLength : minorLength;

            var p1 = PointOnCircle(center, outer, angle);
            var p2 = PointOnCircle(center, outer - length, angle);

            using var pen = new Pen(
                isMajor ? Color.FromArgb(235, Theme.Text) : Color.FromArgb(110, Theme.TextDim),
                isMajor ? 2f : 1f);
            g.DrawLine(pen, p1, p2);

            if (!isMajor) continue;

            var labelRadius = outer - majorLength - radius * 0.14f;
            var labelPoint = PointOnCircle(center, labelRadius, angle);
            var text = FormatTick(Minimum + (Maximum - Minimum) * i / 50.0);
            var size = g.MeasureString(text, Theme.Font(8f));
            using var brush = new SolidBrush(Theme.TextDim);
            g.DrawString(text, Theme.Font(8f), brush,
                labelPoint.X - size.Width / 2f,
                labelPoint.Y - size.Height / 2f);
        }
    }

    private string FormatTick(double value)
    {
        var span = Math.Abs(Maximum - Minimum);
        return span >= 50 ? value.ToString("F0") : value.ToString("F1");
    }

    private void DrawZone(Graphics g, PointF center, float radius, double? from, Color color)
    {
        if (from is not { } start || Maximum <= Minimum) return;

        var ratio = Math.Clamp((start - Minimum) / (Maximum - Minimum), 0, 1);
        var startAngle = (float)(StartAngle + SweepAngle * ratio);
        var sweep = (float)(SweepAngle * (1 - ratio));
        if (sweep <= 0.5f) return;

        var rect = new RectangleF(center.X - radius * 0.86f, center.Y - radius * 0.86f, radius * 1.72f, radius * 1.72f);
        using var pen = new Pen(Color.FromArgb(170, color), radius * 0.05f);
        g.DrawArc(pen, rect, startAngle, sweep);
    }

    private void DrawNeedle(Graphics g, PointF center, float radius)
    {
        var span = Maximum - Minimum;
        var ratio = span <= 0 ? 0 : Math.Clamp((_displayValue - Minimum) / span, 0, 1);
        var angle = StartAngle + SweepAngle * ratio;
        var rad = angle * Math.PI / 180.0;

        var tip = new PointF(
            center.X + (float)(Math.Cos(rad) * radius * 0.78),
            center.Y + (float)(Math.Sin(rad) * radius * 0.78));

        var halfWidth = radius * 0.045f;
        var perpendicular = new PointF((float)-Math.Sin(rad), (float)Math.Cos(rad));
        var tail = new PointF(
            center.X - (float)(Math.Cos(rad) * radius * 0.12),
            center.Y - (float)(Math.Sin(rad) * radius * 0.12));

        var points = new[]
        {
            tip,
            new PointF(center.X + perpendicular.X * halfWidth, center.Y + perpendicular.Y * halfWidth),
            tail,
            new PointF(center.X - perpendicular.X * halfWidth, center.Y - perpendicular.Y * halfWidth)
        };

        using (var shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
        {
            var shadowPoints = points.Select(p => new PointF(p.X + 3, p.Y + 3)).ToArray();
            g.FillPolygon(shadow, shadowPoints);
        }

        using (var brush = new LinearGradientBrush(
                   new RectangleF(center.X - radius, center.Y - radius, radius * 2, radius * 2),
                   Color.FromArgb(255, 160, 60),
                   Color.FromArgb(226, 72, 32),
                   45f))
        {
            g.FillPolygon(brush, points);
        }

        using (var pen = new Pen(Color.FromArgb(230, 255, 210, 160), 1f))
        {
            g.DrawPolygon(pen, points);
        }

        var hub = radius * 0.075f;
        using (var brush = new LinearGradientBrush(
                   new RectangleF(center.X - hub, center.Y - hub, hub * 2, hub * 2),
                   Color.FromArgb(230, 240, 250),
                   Color.FromArgb(90, 120, 150),
                   60f))
        {
            g.FillEllipse(brush, center.X - hub, center.Y - hub, hub * 2, hub * 2);
        }
    }

    private void DrawValueBox(Graphics g, RectangleF dial)
    {
        var boxWidth = dial.Width * 0.70f;
        var boxHeight = Math.Max(20f, dial.Height * 0.13f);
        var box = new RectangleF(dial.X + (dial.Width - boxWidth) / 2f, dial.Bottom - boxHeight - dial.Height * 0.12f, boxWidth, boxHeight);

        using (var path = Theme.RoundedRect(box, 4f))
        using (var brush = new SolidBrush(Color.FromArgb(210, 3, 12, 22)))
        {
            g.FillPath(brush, path);
        }

        using (var pen = new Pen(Color.FromArgb(120, Theme.Running), 1f))
        using (var path = Theme.RoundedRect(box, 4f))
        {
            g.DrawPath(pen, path);
        }

        var text = _displayValue.ToString("F" + _decimals);
        var font = Theme.Font(Math.Max(9f, boxHeight * 0.55f), FontStyle.Bold);
        var size = g.MeasureString(text, font);
        using (var brush = new SolidBrush(Theme.Running))
        {
            g.DrawString(text, font, brush, box.X + (box.Width - size.Width) / 2f, box.Y + (box.Height - size.Height) / 2f);
        }
    }

    private static PointF PointOnCircle(PointF center, float radius, double angleDegrees)
    {
        var rad = angleDegrees * Math.PI / 180.0;
        return new PointF(
            center.X + (float)(Math.Cos(rad) * radius),
            center.Y + (float)(Math.Sin(rad) * radius));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animation.Stop();
            _animation.Dispose();
        }

        base.Dispose(disposing);
    }
}

