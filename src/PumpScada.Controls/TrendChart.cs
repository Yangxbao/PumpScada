using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace PumpScada.Controls;

/// <summary>
/// 趋势曲线控件（自绘，不依赖 Chart / OxyPlot）。
/// 支持多条曲线、自动量程、时间窗滚动、图例。
/// </summary>
public class TrendChart : Control
{
    private readonly List<TrendSeries> _series = new();

    public TrendChart()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.BackgroundDeep;
        ForeColor = Theme.Text;
    }

    [Category("数据")]
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(5);

    [Category("数据")]
    public string Unit { get; set; } = string.Empty;

    [Category("数据")]
    public double? FixedMinimum { get; set; }

    [Category("数据")]
    public double? FixedMaximum { get; set; }

    public IReadOnlyList<TrendSeries> Series => _series;

    public TrendSeries AddSeries(string name, Color color, bool visible = true)
    {
        var series = new TrendSeries(name, color) { Visible = visible };
        _series.Add(series);
        Invalidate();
        return series;
    }

    public void ClearPoints()
    {
        foreach (var series in _series) series.Points.Clear();
        Invalidate();
    }

    public void AddPoint(TrendSeries series, DateTime timestamp, double value)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => AddPoint(series, timestamp, value)));
            return;
        }

        series.Points.Add((timestamp, value));

        var limit = timestamp - Window - TimeSpan.FromMinutes(1);
        var remove = 0;
        while (remove < series.Points.Count && series.Points[remove].Time < limit) remove++;
        if (remove > 0) series.Points.RemoveRange(0, remove);
    }

    public void RefreshChart() => Invalidate();

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Prepare(g);

        using (var brush = new SolidBrush(Theme.BackgroundDeep))
        {
            g.FillRectangle(brush, ClientRectangle);
        }

        if (Width < 80 || Height < 60) return;

        var plot = new RectangleF(58, 26, Width - 78, Height - 66);
        var now = DateTime.Now;
        var start = now - Window;

        var visible = _series.Where(s => s.Visible && s.Points.Count > 0).ToList();
        var (min, max) = ResolveRange(visible);

        DrawGrid(g, plot, min, max, start, now);

        if (visible.Count == 0)
        {
            using var brush = new SolidBrush(Theme.TextDim);
            var text = "暂无数据，等待采集…";
            var size = g.MeasureString(text, Theme.Font(10f));
            g.DrawString(text, Theme.Font(10f), brush, plot.X + (plot.Width - size.Width) / 2f, plot.Y + plot.Height / 2f - 8);
            DrawLegend(g, plot);
            return;
        }

        foreach (var series in visible)
        {
            var points = series.Points
                .Where(p => p.Time >= start && p.Time <= now)
                .Select(p => new PointF(
                    plot.X + (float)((p.Time - start).TotalMilliseconds / (now - start).TotalMilliseconds * plot.Width),
                    plot.Y + plot.Height - (float)((p.Value - min) / (max - min) * plot.Height)))
                .ToArray();

            if (points.Length < 2) continue;

            using (var pen = new Pen(Color.FromArgb(60, series.Color), 4f))
            {
                g.DrawLines(pen, points);
            }

            using (var pen = new Pen(series.Color, 1.6f))
            {
                g.DrawLines(pen, points);
            }

            using (var brush = new SolidBrush(series.Color))
            {
                g.FillEllipse(brush, points[^1].X - 3, points[^1].Y - 3, 6, 6);
            }
        }

        DrawLegend(g, plot);
        DrawBorder(g, plot);
    }

    private (double Min, double Max) ResolveRange(List<TrendSeries> visible)
    {
        if (FixedMinimum.HasValue && FixedMaximum.HasValue)
            return (FixedMinimum.Value, FixedMaximum.Value);

        var values = visible.SelectMany(s => s.Points.Select(p => p.Value)).ToList();
        if (values.Count == 0) return (0, 100);

        var min = FixedMinimum ?? values.Min();
        var max = FixedMaximum ?? values.Max();
        if (Math.Abs(max - min) < 1e-6)
        {
            min -= 1;
            max += 1;
        }

        var padding = (max - min) * 0.12;
        return (min - padding, max + padding);
    }

    private void DrawGrid(Graphics g, RectangleF plot, double min, double max, DateTime start, DateTime end)
    {
        using var gridPen = new Pen(Color.FromArgb(32, 90, 140), 1f);
        using var axisPen = new Pen(Color.FromArgb(80, Theme.Border), 1f);

        for (var i = 0; i <= 4; i++)
        {
            var y = plot.Y + plot.Height * i / 4f;
            g.DrawLine(gridPen, plot.X, y, plot.Right, y);

            var value = max - (max - min) * i / 4.0;
            var text = value.ToString(Math.Abs(max - min) > 50 ? "F0" : "F1");
            var size = g.MeasureString(text, Theme.Font(7.5f));
            using var brush = new SolidBrush(Theme.TextDim);
            g.DrawString(text, Theme.Font(7.5f), brush, plot.X - size.Width - 6, y - size.Height / 2f);
        }

        for (var i = 0; i <= 5; i++)
        {
            var x = plot.X + plot.Width * i / 5f;
            g.DrawLine(gridPen, x, plot.Y, x, plot.Bottom);

            var time = start + TimeSpan.FromMilliseconds((end - start).TotalMilliseconds * i / 5.0);
            var text = time.ToString("HH:mm:ss");
            var size = g.MeasureString(text, Theme.Font(7.5f));
            using var brush = new SolidBrush(Theme.TextDim);
            g.DrawString(text, Theme.Font(7.5f), brush, x - size.Width / 2f, plot.Bottom + 4);
        }

        g.DrawLine(axisPen, plot.X, plot.Bottom, plot.Right, plot.Bottom);

        if (!string.IsNullOrEmpty(Unit))
        {
            using var brush = new SolidBrush(Theme.TextDim);
            g.DrawString(Unit, Theme.Font(7.5f), brush, 6, plot.Y - 16);
        }
    }

    private void DrawLegend(Graphics g, RectangleF plot)
    {
        var x = plot.X;
        const float y = 6;

        foreach (var series in _series.Where(s => s.Visible))
        {
            using (var brush = new SolidBrush(series.Color))
            {
                g.FillRectangle(brush, x, y + 4, 10, 4);
            }

            using (var brush = new SolidBrush(Theme.TextDim))
            {
                g.DrawString(series.Name, Theme.Font(8f), brush, x + 14, y - 2);
            }

            x += 14 + g.MeasureString(series.Name, Theme.Font(8f)).Width + 16;
        }
    }

    private void DrawBorder(Graphics g, RectangleF plot)
    {
        using var pen = new Pen(Color.FromArgb(90, Theme.Border), 1f);
        g.DrawRectangle(pen, plot.X, plot.Y, plot.Width, plot.Height);
    }
}

public sealed class TrendSeries
{
    public TrendSeries(string name, Color color)
    {
        Name = name;
        Color = color;
    }

    public string Name { get; }

    public Color Color { get; }

    public bool Visible { get; set; } = true;

    public List<(DateTime Time, double Value)> Points { get; } = new();
}
