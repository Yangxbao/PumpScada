using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace PumpScada.Controls;

/// <summary>
/// 阀门控件：蝶阀图形 + 开/关颜色，点击可切换（由上层控权限）。
/// </summary>
public class ValveView : Control
{
    private bool _isOpen;
    private string _caption = string.Empty;

    public ValveView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        ForeColor = Theme.Text;
        Cursor = Cursors.Hand;
        Size = new Size(58, 40);
    }

    [Category("数据")]
    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => IsOpen = value));
                return;
            }

            _isOpen = value;
            Invalidate();
        }
    }

    [Category("数据")]
    public string Caption
    {
        get => _caption;
        set { _caption = value; Invalidate(); }
    }

    [Category("行为")]
    public bool CommandEnabled { get; set; } = true;

    public event EventHandler? CommandRequested;

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (CommandEnabled) CommandRequested?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Prepare(g);

        var color = _isOpen ? Theme.Running : Color.FromArgb(130, 150, 172);
        var center = new PointF(Width / 2f, Height / 2f - 2);
        var half = Math.Min(Width * 0.16f, 12f);

        using (var pipe = new Pen(Color.FromArgb(120, 160, 200), 4f))
        {
            g.DrawLine(pipe, 2, center.Y, Width - 2, center.Y);
        }

        var body = new[]
        {
            new PointF(center.X - half, center.Y - half),
            new PointF(center.X + half, center.Y - half),
            new PointF(center.X, center.Y),
            new PointF(center.X + half, center.Y + half),
            new PointF(center.X - half, center.Y + half),
            new PointF(center.X, center.Y)
        };

        using (var brush = new SolidBrush(Color.FromArgb(230, color)))
        {
            g.FillPolygon(brush, body);
        }

        using (var pen = new Pen(Color.FromArgb(240, 220, 240, 255), 1f))
        {
            g.DrawPolygon(pen, body);
        }

        // 阀杆与手轮
        using (var pen = new Pen(color, 2f))
        {
            g.DrawLine(pen, center.X, center.Y - half, center.X, center.Y - half - 8);
        }

        using (var pen = new Pen(color, 2f))
        {
            g.DrawEllipse(pen, center.X - 5, center.Y - half - 15, 10, 7);
        }

        if (!string.IsNullOrEmpty(_caption))
        {
            var size = g.MeasureString(_caption, Theme.Font(7.5f));
            using var brush = new SolidBrush(_isOpen ? Theme.Running : Theme.TextDim);
            g.DrawString(_caption, Theme.Font(7.5f), brush, (Width - size.Width) / 2f, Height - size.Height);
        }
    }
}
