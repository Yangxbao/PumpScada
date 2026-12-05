using System.Drawing.Drawing2D;

namespace PumpScada.Controls;

/// <summary>
/// 工艺流程图：把泵、水箱、阀门这些图元按相对坐标摆好，
/// 再用 GDI+ 画管线，运行时管线里的虚线会向前流动，直观表示介质走向。
/// 图元本身不处理业务，点击事件交给页面统一处理。
/// </summary>
public sealed class ProcessFlowPanel : Panel
{
    private readonly System.Windows.Forms.Timer _timer;
    private float _dashOffset;
    private string _flowText = string.Empty;

    public ProcessFlowPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(6, 14, 26);

        Pump1 = new PumpView { Caption = "1#进水泵" };
        Pump2 = new PumpView { Caption = "2#进水泵" };
        Circ1 = new PumpView { Caption = "1#循环泵" };
        Circ2 = new PumpView { Caption = "2#循环泵" };
        Tank1 = new TankView { Caption = "1#水箱", Maximum = 3.0, Unit = "m" };
        Tank2 = new TankView { Caption = "2#水箱", Maximum = 3.0, Unit = "m" };
        InletValve = new ValveView { Caption = "进水阀" };
        OutletValve = new ValveView { Caption = "出水阀" };

        Controls.AddRange(new Control[] { Pump1, Pump2, Circ1, Circ2, Tank1, Tank2, InletValve, OutletValve });

        _timer = new System.Windows.Forms.Timer { Interval = 60 };
        _timer.Tick += (_, _) =>
        {
            _dashOffset -= 1.2f;
            if (_dashOffset < -100) _dashOffset = 0;
            Invalidate();
        };
        _timer.Start();
    }

    public PumpView Pump1 { get; }

    public PumpView Pump2 { get; }

    public PumpView Circ1 { get; }

    public PumpView Circ2 { get; }

    public TankView Tank1 { get; }

    public TankView Tank2 { get; }

    public ValveView InletValve { get; }

    public ValveView OutletValve { get; }

    public string FlowText
    {
        get => _flowText;
        set { _flowText = value; Invalidate(); }
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        LayoutChildren();
    }

    private void LayoutChildren()
    {
        var width = Width;
        var height = Height;
        if (width < 320 || height < 240) return;

        // 固定一张 1000 x 560 的设计画布，再整体等比缩放居中，
        // 这样窗口拉多大，图元相对位置和管线走向都不会散架。
        const float designWidth = 1000f;
        const float designHeight = 560f;
        var scale = Math.Min(width / designWidth, height / designHeight);
        var offsetX = (width - designWidth * scale) / 2f;
        var offsetY = (height - designHeight * scale) / 2f;

        int X(float v) => (int)Math.Round(offsetX + v * scale);
        int Y(float v) => (int)Math.Round(offsetY + v * scale);
        int S(float v) => Math.Max(1, (int)Math.Round(v * scale));

        Pump1.Bounds = new Rectangle(X(140), Y(90), S(84), S(100));
        Pump2.Bounds = new Rectangle(X(140), Y(330), S(84), S(100));
        Tank1.Bounds = new Rectangle(X(420), Y(80), S(110), S(220));
        Tank2.Bounds = new Rectangle(X(660), Y(80), S(110), S(220));
        Circ1.Bounds = new Rectangle(X(430), Y(420), S(84), S(100));
        Circ2.Bounds = new Rectangle(X(670), Y(420), S(84), S(100));
        InletValve.Bounds = new Rectangle(X(30), Y(120), S(58), S(40));
        OutletValve.Bounds = new Rectangle(X(880), Y(450), S(58), S(40));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Prepare(g);

        using (var brush = new SolidBrush(BackColor))
        {
            g.FillRectangle(brush, ClientRectangle);
        }

        DrawGrid(g);

        var inletActive = Pump1.State == PumpState.Running || Pump2.State == PumpState.Running;
        var outletActive = Circ1.State == PumpState.Running || Circ2.State == PumpState.Running;
        var inletValveOpen = InletValve.IsOpen;
        var outletValveOpen = OutletValve.IsOpen;

        // 进水总管：左端水平段 → 竖直立管 → 两台进水泵
        var trunkX = Pump1.Left - 30;
        var p1Y = Pump1.Top + Pump1.Height * 0.42f;
        var p2Y = Pump2.Top + Pump2.Height * 0.42f;
        DrawPipe(g, new[]
        {
            new PointF(6, p1Y),
            new PointF(trunkX, p1Y),
            new PointF(trunkX, p2Y),
            new PointF(Pump2.Left, p2Y)
        }, inletActive && inletValveOpen);

        DrawPipe(g, new[]
        {
            new PointF(trunkX, p1Y),
            new PointF(Pump1.Left, p1Y)
        }, inletActive && inletValveOpen);

        // 进水泵 → 水箱
        DrawPipe(g, new[]
        {
            new PointF(Pump1.Right, p1Y),
            new PointF(Tank1.Left - 28, p1Y),
            new PointF(Tank1.Left - 28, Tank1.Top + Tank1.Height * 0.45f),
            new PointF(Tank1.Left + 12, Tank1.Top + Tank1.Height * 0.45f)
        }, Pump1.State == PumpState.Running && inletValveOpen);

        DrawPipe(g, new[]
        {
            new PointF(Pump2.Right, p2Y),
            new PointF(Tank2.Left - 30, p2Y),
            new PointF(Tank2.Left - 30, Tank2.Top + Tank2.Height * 0.45f),
            new PointF(Tank2.Left + 12, Tank2.Top + Tank2.Height * 0.45f)
        }, Pump2.State == PumpState.Running && inletValveOpen);

        // 水箱 → 循环泵
        DrawPipe(g, new[]
        {
            new PointF(Tank1.Left + Tank1.Width / 2f, Tank1.Bottom - 8),
            new PointF(Tank1.Left + Tank1.Width / 2f, Circ1.Top + 8)
        }, Circ1.State == PumpState.Running);

        DrawPipe(g, new[]
        {
            new PointF(Tank2.Left + Tank2.Width / 2f, Tank2.Bottom - 8),
            new PointF(Tank2.Left + Tank2.Width / 2f, Circ2.Top + 8)
        }, Circ2.State == PumpState.Running);

        // 循环泵 → 出水总管（一条直线，出水阀就压在这条线上）
        var outletY = Circ1.Top + Circ1.Height * 0.42f;
        DrawPipe(g, new[]
        {
            new PointF(Circ1.Right, outletY),
            new PointF(Circ2.Left, outletY)
        }, outletActive && outletValveOpen);

        DrawPipe(g, new[]
        {
            new PointF(Circ2.Right, outletY),
            new PointF(Width - 8, outletY)
        }, outletActive && outletValveOpen);

        DrawLabels(g);
    }

    private void DrawGrid(Graphics g)
    {
        using var pen = new Pen(Color.FromArgb(14, 40, 66), 1f);
        for (var x = 0; x < Width; x += 32) g.DrawLine(pen, x, 0, x, Height);
        for (var y = 0; y < Height; y += 32) g.DrawLine(pen, 0, y, Width, y);
    }

    private void DrawPipe(Graphics g, PointF[] points, bool active)
    {
        var color = active ? Color.FromArgb(210, Theme.Accent) : Color.FromArgb(110, 96, 118, 142);
        using (var casing = new Pen(Color.FromArgb(active ? 120 : 70, 12, 34, 58), 9f))
        {
            casing.LineJoin = LineJoin.Round;
            g.DrawLines(casing, points);
        }

        using var pen = new Pen(color, 3f)
        {
            DashPattern = new[] { 6f, 5f },
            DashOffset = _dashOffset,
            LineJoin = LineJoin.Round,
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        g.DrawLines(pen, points);
    }

    private void DrawLabels(Graphics g)
    {
        using var dim = new SolidBrush(Theme.TextDim);
        g.DrawString("进水总管", Theme.Font(8f), dim, 12, Pump1.Top + 8);
        g.DrawString("出水总管", Theme.Font(8f), dim, OutletValve.Left - 76, OutletValve.Top - 14);

        if (!string.IsNullOrEmpty(_flowText))
        {
            var font = Theme.Font(9f, FontStyle.Bold);
            var size = g.MeasureString(_flowText, font);
            using var brush = new SolidBrush(Theme.Accent);
            g.DrawString(_flowText, font, brush, Width - size.Width - 14, 6);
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

