using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace PumpScada.Controls;

public enum PumpState
{
    Stopped = 0,
    Running = 1,
    Fault = 2
}

/// <summary>
/// 水泵控件：外壳 + 六片叶轮，运行时叶轮旋转，故障时整机红灯闪烁。
/// 点击控件会抛出 CommandRequested，由上层决定"启动/停止"以及权限校验。
/// </summary>
public class PumpView : Control
{
    private readonly System.Windows.Forms.Timer _timer;
    private PumpState _state = PumpState.Stopped;
    private float _angle;
    private float _faultBlink;
    private string _caption = string.Empty;

    public PumpView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        ForeColor = Theme.Text;
        Cursor = Cursors.Hand;

        _timer = new System.Windows.Forms.Timer { Interval = 50 };
        _timer.Tick += (_, _) =>
        {
            if (_state == PumpState.Running)
            {
                _angle += 9f;
                if (_angle >= 360f) _angle -= 360f;
                Invalidate();
            }
            else if (_state == PumpState.Fault)
            {
                _faultBlink += 0.18f;
                Invalidate();
            }
        };
        _timer.Start();
    }

    [Category("数据")]
    public string Caption
    {
        get => _caption;
        set { _caption = value; Invalidate(); }
    }

    [Category("数据")]
    public PumpState State
    {
        get => _state;
        set
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => State = value));
                return;
            }

            if (_state == value) return;

            _state = value;
            _faultBlink = 0;
            Invalidate();
        }
    }

    /// <summary>是否允许点击操作（未登录或通讯中断时置 false）。</summary>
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

        var size = Math.Min(Width, Height - 20);
        if (size < 30) return;

        var center = new PointF(Width / 2f, size / 2f + 2);
        var radius = size / 2f - 3;

        var ringColor = _state switch
        {
            PumpState.Running => Theme.Running,
            PumpState.Fault => Theme.Fault,
            _ => Color.FromArgb(90, 110, 135)
        };

        // 状态外发光
        using (var glow = new Pen(Color.FromArgb(_state == PumpState.Fault ? (int)(120 + 100 * Math.Abs(Math.Sin(_faultBlink))) : 90, ringColor), 3f))
        {
            g.DrawEllipse(glow, center.X - radius, center.Y - radius, radius * 2, radius * 2);
        }

        // 外壳
        var shell = new RectangleF(center.X - radius * 0.94f, center.Y - radius * 0.94f, radius * 1.88f, radius * 1.88f);
        using (var brush = new LinearGradientBrush(Rectangle.Round(shell), Color.FromArgb(96, 122, 150), Color.FromArgb(20, 34, 52), 55f))
        {
            g.FillEllipse(brush, shell);
        }

        // 内腔
        var cavity = RectangleF.Inflate(shell, -radius * 0.18f, -radius * 0.18f);
        using (var brush = new LinearGradientBrush(Rectangle.Round(cavity), Color.FromArgb(26, 44, 68), Color.FromArgb(6, 12, 22), 90f))
        {
            g.FillEllipse(brush, cavity);
        }

        DrawImpeller(g, center, radius * 0.62f);

        // 中心轮毂
        var hub = radius * 0.14f;
        using (var brush = new LinearGradientBrush(
                   new RectangleF(center.X - hub, center.Y - hub, hub * 2, hub * 2),
                   Color.FromArgb(235, 245, 255),
                   Color.FromArgb(80, 105, 135),
                   60f))
        {
            g.FillEllipse(brush, center.X - hub, center.Y - hub, hub * 2, hub * 2);
        }

        // 状态灯
        var lamp = new PointF(center.X + radius * 0.68f, center.Y - radius * 0.68f);
        using (var brush = new SolidBrush(ringColor))
        {
            g.FillEllipse(brush, lamp.X - 4, lamp.Y - 4, 8, 8);
        }

        DrawCaption(g, ringColor);
    }

    private void DrawImpeller(Graphics g, PointF center, float radius)
    {
        var state = g.Save();
        g.TranslateTransform(center.X, center.Y);
        g.RotateTransform(_angle);

        using (var pen = new Pen(Color.FromArgb(215, 196, 214, 232), Math.Max(2.5f, radius * 0.14f)))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            for (var i = 0; i < 6; i++)
            {
                var rect = new RectangleF(-radius * 0.72f, -radius * 0.72f, radius * 1.44f, radius * 1.44f);
                g.DrawArc(pen, rect, i * 60, 42);
            }
        }

        g.Restore(state);
    }

    private void DrawCaption(Graphics g, Color statusColor)
    {
        var stateText = _state switch
        {
            PumpState.Running => "运行中",
            PumpState.Fault => "故障",
            _ => "已停止"
        };

        var font = Theme.Font(8f, FontStyle.Bold);
        var stateSize = g.MeasureString(stateText, font);
        var captionSize = string.IsNullOrEmpty(_caption) ? SizeF.Empty : g.MeasureString(_caption, font);

        using var brush = new SolidBrush(_state == PumpState.Stopped ? Theme.TextDim : statusColor);
        using var captionBrush = new SolidBrush(Theme.Text);

        // 双行显示：上行为设备名，下行为状态，避免名称+状态拼一行被控件宽度裁掉
        if (!string.IsNullOrEmpty(_caption))
        {
            g.DrawString(_caption, font, captionBrush, (Width - captionSize.Width) / 2f, Height - stateSize.Height - captionSize.Height - 1);
        }

        g.DrawString(stateText, font, brush, (Width - stateSize.Width) / 2f, Height - stateSize.Height - 1);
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
