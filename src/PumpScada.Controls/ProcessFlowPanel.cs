using System.Drawing.Drawing2D;

namespace PumpScada.Controls;

/// <summary>
/// 工艺流程图：把泵、水箱、阀门这些图元按"设计画布"坐标摆好，
/// 再用 GDI+ 画管线，运行时管线里的虚线会向前流动，直观表示介质走向。
/// 画布固定 1240×760，运行时等比缩放居中，窗口多大都不会散架。
/// </summary>
public sealed class ProcessFlowPanel : Panel
{
    private const float DesignWidth = 1240f;
    private const float DesignHeight = 760f;

    private readonly System.Windows.Forms.Timer _timer;
    private float _dashOffset;
    private string _flowText = string.Empty;
    private string _manifoldText = string.Empty;
    private bool _surge;

    public ProcessFlowPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(6, 14, 26);

        Pump1 = new PumpView { Caption = "1#进水泵" };
        Pump2 = new PumpView { Caption = "2#进水泵" };
        Pump3 = new PumpView { Caption = "3#进水泵" };
        Circ1 = new PumpView { Caption = "1#循环泵" };
        Circ2 = new PumpView { Caption = "2#循环泵" };
        Circ3 = new PumpView { Caption = "3#循环泵" };
        Tank1 = new TankView { Caption = "1#水箱", Maximum = 3.0, Unit = "m" };
        Tank2 = new TankView { Caption = "2#水箱", Maximum = 3.0, Unit = "m" };
        Tank3 = new TankView { Caption = "3#水箱", Maximum = 3.0, Unit = "m" };
        InletValve = new ValveView { Caption = "进水阀" };
        OutletValve = new ValveView { Caption = "出水阀" };

        Controls.AddRange(new Control[]
        {
            Pump1, Pump2, Pump3, Circ1, Circ2, Circ3,
            Tank1, Tank2, Tank3, InletValve, OutletValve
        });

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

    public PumpView Pump3 { get; }

    public PumpView Circ1 { get; }

    public PumpView Circ2 { get; }

    public PumpView Circ3 { get; }

    public TankView Tank1 { get; }

    public TankView Tank2 { get; }

    public TankView Tank3 { get; }

    public ValveView InletValve { get; }

    public ValveView OutletValve { get; }

    public string FlowText
    {
        get => _flowText;
        set { _flowText = value; Invalidate(); }
    }

    /// <summary>稳压罐压力文本，直接画在罐体上（没有单独控件，省一层嵌套）。</summary>
    public string ManifoldText
    {
        get => _manifoldText;
        set { _manifoldText = value; Invalidate(); }
    }

    /// <summary>水锤状态：true 时出水总管变红高亮，一眼能看出超压。</summary>
    public bool Surge
    {
        get => _surge;
        set { _surge = value; Invalidate(); }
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
        if (width < 400 || height < 260) return;

        // 固定设计画布 + 等比缩放居中
        var scale = Math.Min(width / DesignWidth, height / DesignHeight);
        var offsetX = (width - DesignWidth * scale) / 2f;
        var offsetY = (height - DesignHeight * scale) / 2f;

        int X(float v) => (int)Math.Round(offsetX + v * scale);
        int Y(float v) => (int)Math.Round(offsetY + v * scale);
        int S(float v) => Math.Max(1, (int)Math.Round(v * scale));

        Pump1.Bounds = new Rectangle(X(150), Y(90), S(84), S(100));
        Pump2.Bounds = new Rectangle(X(150), Y(320), S(84), S(100));
        Pump3.Bounds = new Rectangle(X(150), Y(550), S(84), S(100));

        Tank1.Bounds = new Rectangle(X(430), Y(100), S(115), S(250));
        Tank2.Bounds = new Rectangle(X(640), Y(100), S(115), S(250));
        Tank3.Bounds = new Rectangle(X(850), Y(100), S(115), S(250));

        Circ1.Bounds = new Rectangle(X(440), Y(560), S(84), S(100));
        Circ2.Bounds = new Rectangle(X(650), Y(560), S(84), S(100));
        Circ3.Bounds = new Rectangle(X(860), Y(560), S(84), S(100));

        InletValve.Bounds = new Rectangle(X(28), Y(300), S(58), S(40));
        OutletValve.Bounds = new Rectangle(X(1105), Y(590), S(58), S(40));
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

        var inletActive = Pump1.State == PumpState.Running || Pump2.State == PumpState.Running || Pump3.State == PumpState.Running;
        var outletActive = Circ1.State == PumpState.Running || Circ2.State == PumpState.Running || Circ3.State == PumpState.Running;
        var inletValveOpen = InletValve.IsOpen;
        var outletValveOpen = OutletValve.IsOpen;

        float p1Y = Pump1.Top + Pump1.Height * 0.42f;
        float p2Y = Pump2.Top + Pump2.Height * 0.42f;
        float p3Y = Pump3.Top + Pump3.Height * 0.42f;

        // 进水总管：左侧进水管 → 竖管 → 三台进水泵
        var trunkX = Pump1.Left - 33;
        DrawPipe(g, new[]
        {
            new PointF(6, p1Y + (p2Y - p1Y) / 2f),
            new PointF(trunkX, p1Y + (p2Y - p1Y) / 2f)
        }, inletActive && inletValveOpen);

        DrawPipe(g, new[]
        {
            new PointF(trunkX, p1Y),
            new PointF(trunkX, p3Y)
        }, inletActive && inletValveOpen);

        foreach (var y in new[] { p1Y, p2Y, p3Y })
        {
            DrawPipe(g, new[] { new PointF(trunkX, y), new PointF(Pump1.Left, y) }, inletActive && inletValveOpen);
        }

        // 三台泵出口 → 进水母管（竖）→ 顶部横管 → 三个水箱顶部下料
        var outletTrunkX = Pump1.Right + 66;
        DrawPipe(g, new[]
        {
            new PointF(Pump1.Right, p1Y),
            new PointF(outletTrunkX, p1Y),
            new PointF(outletTrunkX, p3Y),
            new PointF(Pump3.Right, p3Y)
        }, inletActive && inletValveOpen);

        DrawPipe(g, new[] { new PointF(Pump2.Right, p2Y), new PointF(outletTrunkX, p2Y) }, Pump2.State == PumpState.Running && inletValveOpen);

        var topY = Tank1.Top - 52;
        DrawPipe(g, new[]
        {
            new PointF(outletTrunkX, p1Y),
            new PointF(outletTrunkX, topY),
            new PointF(Tank3.Left + Tank3.Width / 2f, topY)
        }, inletActive && inletValveOpen);

        foreach (var tank in new[] { Tank1, Tank2, Tank3 })
        {
            DrawPipe(g, new[]
            {
                new PointF(tank.Left + tank.Width / 2f, topY),
                new PointF(tank.Left + tank.Width / 2f, tank.Top + 6)
            }, inletActive && inletValveOpen);
        }

        // 水箱 → 循环泵
        foreach (var (tank, pump) in new[] { (Tank1, Circ1), (Tank2, Circ2), (Tank3, Circ3) })
        {
            DrawPipe(g, new[]
            {
                new PointF(tank.Left + tank.Width / 2f, tank.Bottom - 6),
                new PointF(tank.Left + tank.Width / 2f, pump.Top + 8)
            }, pump.State == PumpState.Running);
        }

        // 循环泵 → 出水总管 → 稳压罐 → 出水阀 → 用户
        var outletY = Circ1.Top + Circ1.Height * 0.42f;
        DrawPipe(g, new[]
        {
            new PointF(Circ1.Right, outletY),
            new PointF(OutletValve.Left, outletY)
        }, outletActive && outletValveOpen, _surge);

        DrawPipe(g, new[] { new PointF(Circ2.Right, outletY), new PointF(Circ2.Right + 42, outletY) }, Circ2.State == PumpState.Running && outletValveOpen, _surge);
        DrawPipe(g, new[] { new PointF(Circ3.Right, outletY), new PointF(Circ3.Right + 42, outletY) }, Circ3.State == PumpState.Running && outletValveOpen, _surge);

        DrawPipe(g, new[]
        {
            new PointF(OutletValve.Right, outletY),
            new PointF(Width - 10, outletY)
        }, outletValveOpen && outletActive, _surge);

        DrawSurgeTank(g, Circ3.Right + 78, outletY);
        DrawLabels(g);
    }

    /// <summary>稳压罐（气压罐）：画在出水总管上，压力越高罐内水位条越亮。</summary>
    private void DrawSurgeTank(Graphics g, float centerX, float pipeY)
    {
        var width = 86f;
        var height = Math.Max(70f, Height * 0.11f);
        var rect = new RectangleF(centerX - width / 2f, pipeY - height - 6f, width, height);

        using (var path = Theme.RoundedRect(rect, 10))
        using (var brush = new LinearGradientBrush(rect, Color.FromArgb(24, 62, 104), Color.FromArgb(8, 22, 40), 90f))
        {
            g.FillPath(brush, path);
            using var pen = new Pen(_surge ? Theme.Critical : Color.FromArgb(70, 130, 190), 1.6f);
            g.DrawPath(pen, path);
        }

        // 罐顶接管与总管相连
        using (var pen = new Pen(Color.FromArgb(70, 120, 180), 3f))
        {
            g.DrawLine(pen, centerX, rect.Bottom, centerX, pipeY);
        }

        using var text = new SolidBrush(_surge ? Theme.Critical : Theme.Text);
        var font = Theme.Font(8.5f, FontStyle.Bold);
        var title = "稳压罐";
        var titleSize = g.MeasureString(title, font);
        g.DrawString(title, font, text, centerX - titleSize.Width / 2f, rect.Y + 8);

        if (!string.IsNullOrEmpty(_manifoldText))
        {
            var size = g.MeasureString(_manifoldText, font);
            g.DrawString(_manifoldText, font, text, centerX - size.Width / 2f, rect.Y + rect.Height / 2f + 4);
        }
    }

    private void DrawGrid(Graphics g)
    {
        using var pen = new Pen(Color.FromArgb(16, 32, 56), 1f);
        for (var x = 0; x < Width; x += 32) g.DrawLine(pen, x, 0, x, Height);
        for (var y = 0; y < Height; y += 32) g.DrawLine(pen, 0, y, Width, y);
    }

    private void DrawLabels(Graphics g)
    {
        using var dim = new SolidBrush(Theme.TextDim);
        g.DrawString("进水总管", Theme.Font(8f), dim, 14, Pump1.Top + 10);
        g.DrawString("出水总管", Theme.Font(8f), dim, OutletValve.Left - 46, OutletValve.Top - 48);

        if (!string.IsNullOrEmpty(_flowText))
        {
            var font = Theme.Font(9f, FontStyle.Bold);
            var size = g.MeasureString(_flowText, font);
            using var brush = new SolidBrush(Theme.Accent);
            g.DrawString(_flowText, font, brush, Width - size.Width - 14, 6);
        }

        if (_surge)
        {
            var font = Theme.Font(10f, FontStyle.Bold);
            using var brush = new SolidBrush(Theme.Critical);
            g.DrawString("⚠ 水锤冲击 · 出口压力骤升", font, brush, Width - 300, 28);
        }
    }

    private void DrawPipe(Graphics g, PointF[] points, bool active, bool surge = false)
    {
        var color = active
            ? (surge ? Theme.Critical : Theme.Accent)
            : Color.FromArgb(70, 96, 122);

        using var casing = new Pen(Color.FromArgb(active ? 90 : 40, color), 9f)
        {
            LineJoin = LineJoin.Round,
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        g.DrawLines(casing, points);

        if (!active) return;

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

