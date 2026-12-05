using System.Drawing.Drawing2D;

namespace PumpScada.Controls;

/// <summary>
/// 工艺流程图（v4）：一个站里混着三套东西——低区储水与循环加压、屋顶水箱高区补水、消防保水。
///
/// 布置刻意做成"分批改出来的"样子：三台进水泵错位、三座主水箱尺寸与标高各不相同、
/// 出水管带台阶、支路带旁通，再补上变送器、流量计、止回阀、手阀、PLC 柜、桥架、集水坑、排水沟。
/// 画布固定 1700×860，运行时等比缩放居中。
/// </summary>
public sealed class ProcessFlowPanel : Panel
{
    private const float DesignWidth = 1700f;
    private const float DesignHeight = 860f;

    private readonly System.Windows.Forms.Timer _timer;
    private readonly Dictionary<string, RectangleF> _defaults = new();
    private Control? _dragTarget;
    private Rectangle _dragOrigin;
    private Point _dragStart;
    private bool _dragMoved;
    private float _dashOffset;
    private string _flowText = string.Empty;
    private string _manifoldText = string.Empty;
    private bool _surge;

    // ---- 低区：进水与三台进水泵 ----
    private RectangleF Pump1Rect = new(176, 112, 78, 92);
    private RectangleF Pump2Rect = new(248, 344, 78, 92);
    private RectangleF Pump3Rect = new(176, 592, 78, 92);

    // ---- 三座主水箱：不同批次，尺寸标高都不一样 ----
    private RectangleF Tank1Rect = new(432, 118, 98, 190);
    private RectangleF Tank2Rect = new(612, 186, 78, 148);
    private RectangleF Tank3Rect = new(786, 88, 108, 236);

    private RectangleF Circ1Rect = new(470, 496, 74, 90);
    private RectangleF Circ2Rect = new(634, 452, 74, 90);
    private RectangleF Circ3Rect = new(824, 508, 74, 90);

    private RectangleF InletValveRect = new(56, 430, 56, 36);
    private RectangleF OutletValveRect = new(1030, 532, 52, 34);

    /// <summary>稳压罐（立式气压罐），挂在出水总管支路上。</summary>
    private RectangleF SurgeTankRect = new(912, 316, 70, 118);

    // ---- 高区：屋顶水箱 + 高区加压泵 ----
    private RectangleF Tank4Rect = new(1150, 96, 92, 168);
    private RectangleF Pump4Rect = new(1068, 456, 74, 88);
    private RectangleF HighValveRect = new(1200, 330, 52, 30);

    // ---- 消防：消防水箱 + 消防泵 ----
    private RectangleF Tank5Rect = new(1090, 640, 130, 150);
    private RectangleF Pump5Rect = new(1270, 710, 74, 88);
    private RectangleF FireValveRect = new(1360, 733, 52, 30);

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
        Pump4 = new PumpView { Caption = "4#高区泵" };
        Pump5 = new PumpView { Caption = "5#消防泵" };

        Tank1 = new TankView { Caption = "1#水箱", Maximum = 3.0, Unit = "m" };
        Tank2 = new TankView { Caption = "2#水箱", Maximum = 3.0, Unit = "m" };
        Tank3 = new TankView { Caption = "3#水箱", Maximum = 3.0, Unit = "m" };
        Tank4 = new TankView { Caption = "4#高区水箱", Maximum = 3.0, Unit = "m" };
        Tank5 = new TankView { Caption = "5#消防水箱", Maximum = 3.0, Unit = "m" };

        InletValve = new ValveView { Caption = "进水阀" };
        OutletValve = new ValveView { Caption = "低区出水阀" };
        HighZoneValve = new ValveView { Caption = "高区阀" };
        FireValve = new ValveView { Caption = "消防阀" };

        Controls.AddRange(new Control[]
        {
            Pump1, Pump2, Pump3, Circ1, Circ2, Circ3, Pump4, Pump5,
            Tank1, Tank2, Tank3, Tank4, Tank5,
            InletValve, OutletValve, HighZoneValve, FireValve
        });

        // 设备键与布局文件里的键一一对应，也是拖拽时认设备的依据
        foreach (var (control, key) in new (Control Control, string Key)[]
                 {
                     (Pump1, "Pump1"), (Pump2, "Pump2"), (Pump3, "Pump3"),
                     (Pump4, "Pump4"), (Pump5, "Pump5"),
                     (Tank1, "Tank1"), (Tank2, "Tank2"), (Tank3, "Tank3"),
                     (Tank4, "Tank4"), (Tank5, "Tank5"),
                     (Circ1, "Circ1"), (Circ2, "Circ2"), (Circ3, "Circ3"),
                     (InletValve, "InletValve"), (OutletValve, "OutletValve"),
                     (HighZoneValve, "HighZoneValve"), (FireValve, "FireValve")
                 })
        {
            control.Name = key;
            control.MouseDown += DeviceMouseDown;
            control.MouseMove += DeviceMouseMove;
            control.MouseUp += DeviceMouseUp;
            _defaults[key] = GetRect(key);
        }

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

    public PumpView Pump4 { get; }

    public PumpView Pump5 { get; }

    public PumpView Circ1 { get; }

    public PumpView Circ2 { get; }

    public PumpView Circ3 { get; }

    public TankView Tank1 { get; }

    public TankView Tank2 { get; }

    public TankView Tank3 { get; }

    public TankView Tank4 { get; }

    public TankView Tank5 { get; }

    public ValveView InletValve { get; }

    public ValveView OutletValve { get; }

    public ValveView HighZoneValve { get; }

    public ValveView FireValve { get; }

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

    // ===================== 布局编辑（工程师 / 管理员） =====================

    private bool _editMode;
    private bool _autoRoute;

    /// <summary>布局被改动并落位后触发，参数是设备键；界面据此存盘。</summary>
    public event EventHandler<string>? LayoutCommitted;

    /// <summary>编辑态：设备可拖动，鼠标变四向箭头。</summary>
    public bool EditMode
    {
        get => _editMode;
        set
        {
            if (_editMode == value) return;
            _editMode = value;
            Cursor = value ? Cursors.SizeAll : Cursors.Default;
            foreach (Control control in Controls) control.Cursor = Cursor;
            if (!value)
            {
                foreach (Control control in Controls) control.Invalidate();
            }

            Invalidate();
        }
    }

    /// <summary>是否按"设备锚点自动布线"重画管道（自定义布局时启用）。</summary>
    public bool AutoRoute
    {
        get => _autoRoute;
        set
        {
            if (_autoRoute == value) return;
            _autoRoute = value;
            Invalidate();
        }
    }

    public IReadOnlyDictionary<string, (float X, float Y, float Width, float Height)> CaptureLayout()
    {
        var result = new Dictionary<string, (float, float, float, float)>();
        foreach (var key in _defaults.Keys)
        {
            var rect = GetRect(key);
            result[key] = (rect.X, rect.Y, rect.Width, rect.Height);
        }

        return result;
    }

    /// <summary>套用一套外部布局（来自 JSON），未出现的设备保持默认。</summary>
    public void ApplyLayout(IEnumerable<KeyValuePair<string, (float X, float Y, float Width, float Height)>> layout)
    {
        foreach (var (key, box) in layout)
        {
            if (!_defaults.ContainsKey(key)) continue;
            SetRect(key, new RectangleF(box.X, box.Y, box.Width, box.Height));
        }

        AutoRoute = true;
        LayoutChildren();
        Invalidate();
    }

    /// <summary>恢复出厂排布：位置回到设计稿，管道回到手绘走线。</summary>
    public void ResetLayout()
    {
        foreach (var (key, rect) in _defaults) SetRect(key, rect);
        AutoRoute = false;
        LayoutChildren();
        Invalidate();
    }

    private RectangleF GetRect(string key) => key switch
    {
        "Pump1" => Pump1Rect,
        "Pump2" => Pump2Rect,
        "Pump3" => Pump3Rect,
        "Pump4" => Pump4Rect,
        "Pump5" => Pump5Rect,
        "Tank1" => Tank1Rect,
        "Tank2" => Tank2Rect,
        "Tank3" => Tank3Rect,
        "Tank4" => Tank4Rect,
        "Tank5" => Tank5Rect,
        "Circ1" => Circ1Rect,
        "Circ2" => Circ2Rect,
        "Circ3" => Circ3Rect,
        "InletValve" => InletValveRect,
        "OutletValve" => OutletValveRect,
        "HighZoneValve" => HighValveRect,
        "FireValve" => FireValveRect,
        _ => RectangleF.Empty
    };

    private void SetRect(string key, RectangleF rect)
    {
        switch (key)
        {
            case "Pump1": Pump1Rect = rect; break;
            case "Pump2": Pump2Rect = rect; break;
            case "Pump3": Pump3Rect = rect; break;
            case "Pump4": Pump4Rect = rect; break;
            case "Pump5": Pump5Rect = rect; break;
            case "Tank1": Tank1Rect = rect; break;
            case "Tank2": Tank2Rect = rect; break;
            case "Tank3": Tank3Rect = rect; break;
            case "Tank4": Tank4Rect = rect; break;
            case "Tank5": Tank5Rect = rect; break;
            case "Circ1": Circ1Rect = rect; break;
            case "Circ2": Circ2Rect = rect; break;
            case "Circ3": Circ3Rect = rect; break;
            case "InletValve": InletValveRect = rect; break;
            case "OutletValve": OutletValveRect = rect; break;
            case "HighZoneValve": HighValveRect = rect; break;
            case "FireValve": FireValveRect = rect; break;
        }
    }

    private void DeviceMouseDown(object? sender, MouseEventArgs e)
    {
        if (!_editMode || sender is not Control control || e.Button != MouseButtons.Left) return;
        _dragTarget = control;
        _dragOrigin = control.Bounds;
        _dragStart = Cursor.Position;
        _dragMoved = false;
    }

    private void DeviceMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_editMode || _dragTarget is null) return;

        var delta = new Size(Cursor.Position.X - _dragStart.X, Cursor.Position.Y - _dragStart.Y);
        if (!_dragMoved && Math.Abs(delta.Width) < 2 && Math.Abs(delta.Height) < 2) return;

        _dragMoved = true;
        var bounds = new Rectangle(_dragOrigin.X + delta.Width, _dragOrigin.Y + delta.Height,
            _dragOrigin.Width, _dragOrigin.Height);
        _dragTarget.Bounds = bounds;
        SyncRectFromBounds(_dragTarget);
        Invalidate();
    }

    private void DeviceMouseUp(object? sender, MouseEventArgs e)
    {
        if (_dragTarget is null) return;
        var control = _dragTarget;
        _dragTarget = null;
        if (!_dragMoved) return;

        SyncRectFromBounds(control);
        LayoutCommitted?.Invoke(this, control.Name);
    }

    /// <summary>把屏幕坐标反算回设计坐标，存盘时只存设计坐标，换分辨率也不会跑偏。</summary>
    private void SyncRectFromBounds(Control control)
    {
        var (scale, offsetX, offsetY) = GetTransform();
        if (scale <= 0) return;

        var rect = new RectangleF(
            (control.Left - offsetX) / scale,
            (control.Top - offsetY) / scale,
            control.Width / scale,
            control.Height / scale);
        SetRect(control.Name, rect);
    }

    private (float Scale, float OffsetX, float OffsetY) GetTransform()
    {
        if (Width < 400 || Height < 260) return (0, 0, 0);
        var scale = Math.Min(Width / DesignWidth, Height / DesignHeight);
        return (scale, (Width - DesignWidth * scale) / 2f, (Height - DesignHeight * scale) / 2f);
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

        var scale = Math.Min(width / DesignWidth, height / DesignHeight);
        var offsetX = (width - DesignWidth * scale) / 2f;
        var offsetY = (height - DesignHeight * scale) / 2f;

        int X(float v) => (int)Math.Round(offsetX + v * scale);
        int Y(float v) => (int)Math.Round(offsetY + v * scale);
        int W(float v) => Math.Max(1, (int)Math.Round(v * scale));
        int H(float v) => Math.Max(1, (int)Math.Round(v * scale));

        Place(Pump1, Pump1Rect);
        Place(Pump2, Pump2Rect);
        Place(Pump3, Pump3Rect);
        Place(Pump4, Pump4Rect);
        Place(Pump5, Pump5Rect);
        Place(Tank1, Tank1Rect);
        Place(Tank2, Tank2Rect);
        Place(Tank3, Tank3Rect);
        Place(Tank4, Tank4Rect);
        Place(Tank5, Tank5Rect);
        Place(Circ1, Circ1Rect);
        Place(Circ2, Circ2Rect);
        Place(Circ3, Circ3Rect);
        Place(InletValve, InletValveRect);
        Place(OutletValve, OutletValveRect);
        Place(HighZoneValve, HighValveRect);
        Place(FireValve, FireValveRect);

        void Place(Control control, RectangleF rect)
            => control.Bounds = new Rectangle(X(rect.X), Y(rect.Y), W(rect.Width), H(rect.Height));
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
        DrawFloorMarks(g);
        DrawCabinet(g);

        var inletActive = Pump1.State == PumpState.Running || Pump2.State == PumpState.Running || Pump3.State == PumpState.Running;
        var lowActive = Circ1.State == PumpState.Running || Circ2.State == PumpState.Running || Circ3.State == PumpState.Running;
        var inletValveOpen = InletValve.IsOpen;
        var outletValveOpen = OutletValve.IsOpen;

        float p1Y = Pump1.Top + Pump1.Height * 0.46f;
        float p2Y = Pump2.Top + Pump2.Height * 0.46f;
        float p3Y = Pump3.Top + Pump3.Height * 0.46f;

        if (!_autoRoute)
        {
        // ================= 低区进水 =================
        var valveInY = InletValve.Top + InletValve.Height / 2f;
        DrawPipe(g, new[] { new PointF(4, valveInY), new PointF(InletValve.Left, valveInY) }, inletActive && inletValveOpen);
        DrawPipe(g, new[] { new PointF(InletValve.Right, valveInY), new PointF(146, valveInY) }, inletActive && inletValveOpen);
        DrawPipe(g, new[] { new PointF(146, p3Y), new PointF(146, p1Y) }, inletActive && inletValveOpen);

        DrawPipe(g, new[] { new PointF(146, p1Y), new PointF(Pump1.Left, p1Y) }, Pump1.State == PumpState.Running);
        DrawPipe(g, new[] { new PointF(146, p2Y), new PointF(Pump2.Left, p2Y) }, Pump2.State == PumpState.Running);
        DrawPipe(g, new[] { new PointF(146, p3Y), new PointF(Pump3.Left, p3Y) }, Pump3.State == PumpState.Running);

        DrawHandValve(g, 170, p1Y, 12, inletValveOpen);
        DrawHandValve(g, 206, p2Y, 12, inletValveOpen);
        DrawHandValve(g, 170, p3Y, 12, inletValveOpen);

        // 泵出口 → 出水母管（x=372 立管）→ 顶部分配母管
        DrawPipe(g, new[] { new PointF(Pump1.Right, p1Y), new PointF(372, p1Y) }, Pump1.State == PumpState.Running);
        DrawPipe(g, new[] { new PointF(Pump2.Right, p2Y), new PointF(372, p2Y) }, Pump2.State == PumpState.Running);
        DrawPipe(g, new[] { new PointF(Pump3.Right, p3Y), new PointF(372, p3Y) }, Pump3.State == PumpState.Running);
        DrawPipe(g, new[] { new PointF(372, p3Y), new PointF(372, 64) }, inletActive);

        DrawCheckValve(g, Pump1.Right + 24, p1Y, 11);
        DrawCheckValve(g, Pump2.Right + 24, p2Y, 11);
        DrawCheckValve(g, Pump3.Right + 24, p3Y, 11);

        DrawPipe(g, new[] { new PointF(372, 64), new PointF(1004, 64) }, inletActive && inletValveOpen);

        var t1X = Tank1.Left + Tank1.Width / 2f;
        var t2X = Tank2.Left + Tank2.Width / 2f;
        var t3X = Tank3.Left + Tank3.Width / 2f;

        foreach (var (cx, top) in new[] { (t1X, Tank1.Top), (t2X, Tank2.Top), (t3X, Tank3.Top) })
        {
            DrawPipe(g, new[] { new PointF(cx, 64), new PointF(cx, top - 4) }, inletActive && inletValveOpen);
            DrawElbow(g, cx, 64, inletActive);
        }

        // ================= 水箱 → 循环泵（每段一个台阶） =================
        DrawPipe(g, new[]
        {
            new PointF(t1X, Tank1.Bottom - 4),
            new PointF(t1X, 470),
            new PointF(Circ1.Left + Circ1.Width / 2f, 470),
            new PointF(Circ1.Left + Circ1.Width / 2f, Circ1.Top + 6)
        }, Circ1.State == PumpState.Running);

        DrawPipe(g, new[]
        {
            new PointF(t2X, Tank2.Bottom - 4),
            new PointF(t2X, 424),
            new PointF(Circ2.Left + Circ2.Width / 2f, 424),
            new PointF(Circ2.Left + Circ2.Width / 2f, Circ2.Top + 6)
        }, Circ2.State == PumpState.Running);

        DrawPipe(g, new[]
        {
            new PointF(t3X, Tank3.Bottom - 4),
            new PointF(t3X, 482),
            new PointF(Circ3.Left + Circ3.Width / 2f, 482),
            new PointF(Circ3.Left + Circ3.Width / 2f, Circ3.Top + 6)
        }, Circ3.State == PumpState.Running);

        // ================= 低区出水（台阶管） =================
        var c1Y = Circ1.Top + Circ1.Height * 0.46f;
        var c2Y = Circ2.Top + Circ2.Height * 0.46f;
        var c3Y = Circ3.Top + Circ3.Height * 0.46f;

        DrawPipe(g, new[]
        {
            new PointF(Circ1.Right, c1Y), new PointF(596, c1Y), new PointF(596, c2Y), new PointF(Circ2.Left, c2Y)
        }, Circ1.State == PumpState.Running && outletValveOpen, _surge);

        DrawPipe(g, new[]
        {
            new PointF(Circ2.Right, c2Y), new PointF(770, c2Y), new PointF(770, c3Y), new PointF(Circ3.Left, c3Y)
        }, Circ2.State == PumpState.Running && outletValveOpen, _surge);

        var outY = c3Y;
        DrawPipe(g, new[] { new PointF(Circ3.Right, outY), new PointF(OutletValve.Left, outY) },
            lowActive && outletValveOpen, _surge);
        DrawPipe(g, new[] { new PointF(OutletValve.Right, outY), new PointF(1160, outY) },
            lowActive && outletValveOpen, _surge);
        DrawArrow(g, 1160, outY, lowActive && outletValveOpen);

        // 稳压罐支路 + 检修旁通
        DrawPipe(g, new[] { new PointF(947, outY), new PointF(947, SurgeTankRect.Bottom) }, lowActive && outletValveOpen, _surge);
        DrawPipe(g, new[]
        {
            new PointF(884, outY), new PointF(884, 452), new PointF(926, 452), new PointF(926, outY)
        }, lowActive && outletValveOpen, _surge);
        DrawHandValve(g, 905, 452, 10, outletValveOpen);

        DrawFlowMeter(g, 990, outY, 14, lowActive && outletValveOpen);

        // ================= 高区支路：出水总管 → 4#泵 → 屋顶水箱 =================
        var p4Y = Pump4.Top + Pump4.Height * 0.46f;
        DrawPipe(g, new[]
        {
            new PointF(966, outY), new PointF(966, 560), new PointF(1040, 560), new PointF(1040, p4Y), new PointF(Pump4.Left, p4Y)
        }, Pump4.State == PumpState.Running && outletValveOpen, _surge);
        DrawHandValve(g, 1004, 560, 10, outletValveOpen);

        var t4X = Tank4.Left + Tank4.Width / 2f;
        var p4x = Pump4.Left + Pump4.Width / 2f;
        DrawPipe(g, new[]
        {
            new PointF(p4x, Pump4.Top), new PointF(p4x, 44), new PointF(t4X, 44), new PointF(t4X, Tank4.Top - 4)
        }, Pump4.State == PumpState.Running);
        DrawCheckValve(g, p4x, Pump4.Top - 26, 10);

        // 屋顶水箱 → 高区阀 → 高区用户
        DrawPipe(g, new[]
        {
            new PointF(t4X, Tank4.Bottom - 4), new PointF(t4X, 345), new PointF(HighZoneValve.Left, 345)
        }, HighZoneValve.IsOpen && Tank4.Value > 0.05);
        DrawPipe(g, new[] { new PointF(HighZoneValve.Right, 345), new PointF(1326, 345) },
            HighZoneValve.IsOpen, _surge);
        DrawArrow(g, 1326, 345, HighZoneValve.IsOpen);

        // ================= 消防支路 =================
        var t5X = Tank5.Left + Tank5.Width / 2f;
        DrawPipe(g, new[]
        {
            new PointF(906, outY), new PointF(906, 610), new PointF(t5X, 610), new PointF(t5X, Tank5.Top - 4)
        }, outletValveOpen && lowActive);
        DrawHandValve(g, 1000, 610, 10, outletValveOpen);

        var p5Y = Pump5.Top + Pump5.Height * 0.46f;
        DrawPipe(g, new[]
        {
            new PointF(t5X, Tank5.Bottom - 4), new PointF(t5X, 812), new PointF(1200, 812), new PointF(1200, p5Y), new PointF(Pump5.Left, p5Y)
        }, Pump5.State == PumpState.Running);
        DrawPipe(g, new[] { new PointF(Pump5.Right, p5Y), new PointF(FireValve.Left, p5Y) },
            Pump5.State == PumpState.Running);
        DrawPipe(g, new[] { new PointF(FireValve.Right, p5Y), new PointF(1470, p5Y) }, FireValve.IsOpen);
        DrawArrow(g, 1470, p5Y, FireValve.IsOpen);

        // ================= 仪表 =================
        DrawTransmitter(g, 140, 286, "PT-101", 132, 330);
        DrawTransmitter(g, 1006, outY + 48, "PT-201", 1006, outY + 20);
        DrawTransmitter(g, 1104, 216, "PT-301", 1120, 250);
        DrawTransmitter(g, 360, 690, "LT-105", 372, 700, false);
        DrawTransmitter(g, t1X + Tank1.Width / 2f + 10, Tank1.Top + 20, "LT-101", 0, 0, false);
        DrawTransmitter(g, t2X + Tank2.Width / 2f + 10, Tank2.Top + 20, "LT-102", 0, 0, false);
        DrawTransmitter(g, t3X + Tank3.Width / 2f + 10, Tank3.Top + 20, "LT-103", 0, 0, false);
        DrawTransmitter(g, t4X + Tank4.Width / 2f + 10, Tank4.Top + 20, "LT-104", 0, 0, false);

        DrawSurgeTank(g);
        DrawLabels(g);
        }
        else
        {
            DrawAutoRouting(g);
        }
    }

    // ---------------- 图元 ----------------

    /// <summary>
    /// 自定义布局下的自动布线：不管设备被拖到哪儿，管线都从设备锚点重新走
    /// （两段折线，横 — 竖 — 横），保证"连线不脱钩"。
    /// </summary>
    private void DrawAutoRouting(Graphics g)
    {
        var inletOpen = InletValve.IsOpen;
        var outletOpen = OutletValve.IsOpen;
        var inletActive = Pump1.State == PumpState.Running || Pump2.State == PumpState.Running || Pump3.State == PumpState.Running;
        var lowActive = Circ1.State == PumpState.Running || Circ2.State == PumpState.Running || Circ3.State == PumpState.Running;

        PointF In(Control c) => new(c.Left, c.Top + c.Height / 2f);
        PointF Out(Control c) => new(c.Right, c.Top + c.Height / 2f);
        PointF TopC(Control c) => new(c.Left + c.Width / 2f, c.Top);
        PointF BotC(Control c) => new(c.Left + c.Width / 2f, c.Bottom);

        void Link(PointF a, PointF b, bool active, bool surge = false)
        {
            var midX = (a.X + b.X) / 2f;
            DrawPipe(g, new[] { a, new PointF(midX, a.Y), new PointF(midX, b.Y), b }, active, surge);
        }

        // 市政进水 → 三台进水泵
        foreach (var pump in new[] { Pump1, Pump2, Pump3 })
        {
            Link(Out(InletValve), In(pump), inletActive && inletOpen);
        }

        // 三台进水泵 → 三座水箱
        foreach (var (pump, tank) in new[] { (Pump1, Tank1), (Pump2, Tank2), (Pump3, Tank3) })
        {
            Link(Out(pump), TopC(tank), pump.State == PumpState.Running);
        }

        // 三座水箱 → 三台循环泵
        foreach (var (tank, circ) in new[] { (Tank1, Circ1), (Tank2, Circ2), (Tank3, Circ3) })
        {
            Link(BotC(tank), In(circ), circ.State == PumpState.Running);
        }

        // 三台循环泵 → 低区出水阀
        foreach (var circ in new[] { Circ1, Circ2, Circ3 })
        {
            Link(Out(circ), In(OutletValve), circ.State == PumpState.Running && outletOpen);
        }

        // 出水总管 → 高区（4#泵 → 屋顶水箱 → 高区阀）
        Link(In(OutletValve), In(Pump4), Pump4.State == PumpState.Running, _surge);
        Link(Out(Pump4), TopC(Tank4), Pump4.State == PumpState.Running);
        Link(BotC(Tank4), In(HighZoneValve), HighZoneValve.IsOpen && Tank4.Value > 0.05, _surge);

        // 出水总管 → 消防（水箱 → 5#泵 → 消防阀）
        Link(In(OutletValve), TopC(Tank5), outletOpen && lowActive);
        Link(BotC(Tank5), In(Pump5), Pump5.State == PumpState.Running);
        Link(Out(Pump5), In(FireValve), Pump5.State == PumpState.Running);

        // 用户侧出口箭头
        DrawArrow(g, OutletValve.Right + 24, OutletValve.Top + OutletValve.Height / 2f, outletOpen);
        DrawArrow(g, HighZoneValve.Right + 24, HighZoneValve.Top + HighZoneValve.Height / 2f, HighZoneValve.IsOpen);
        DrawArrow(g, FireValve.Right + 24, FireValve.Top + FireValve.Height / 2f, FireValve.IsOpen);

        using var hint = new SolidBrush(Color.FromArgb(120, 170, 210));
        g.DrawString("自定义布局 · 自动布线", Theme.Font(8f), hint, 10, DesignHeight - 24);
    }

    private void DrawSurgeTank(Graphics g)
    {
        var scale = Height / DesignHeight;
        var rect = new RectangleF(
            SurgeTankRect.X * (Width / DesignWidth),
            SurgeTankRect.Y * scale,
            SurgeTankRect.Width * (Width / DesignWidth),
            SurgeTankRect.Height * scale);

        using (var path = Theme.RoundedRect(rect, 26))
        using (var brush = new LinearGradientBrush(rect, Color.FromArgb(26, 64, 106), Color.FromArgb(8, 22, 40), 90f))
        {
            g.FillPath(brush, path);
            using var pen = new Pen(_surge ? Theme.Critical : Color.FromArgb(72, 132, 192), 1.6f);
            g.DrawPath(pen, path);
        }

        using (var pen = new Pen(Color.FromArgb(70, 120, 180), 3f))
        {
            g.DrawLine(pen, rect.X + rect.Width / 2, rect.Y - 8, rect.X + rect.Width / 2, rect.Y);
        }

        using var accent = new SolidBrush(_surge ? Theme.Critical : Theme.Text);
        var font = Theme.Font(8.5f, FontStyle.Bold);
        var title = "稳压罐";
        var titleSize = g.MeasureString(title, font);
        g.DrawString(title, font, accent, rect.X + (rect.Width - titleSize.Width) / 2, rect.Y + 8);

        if (!string.IsNullOrEmpty(_manifoldText))
        {
            var size = g.MeasureString(_manifoldText, font);
            g.DrawString(_manifoldText, font, accent, rect.X + (rect.Width - size.Width) / 2, rect.Y + rect.Height / 2);
        }

        using var gaugePen = new Pen(Color.FromArgb(90, 160, 220), 1.2f);
        var gy = rect.Y + rect.Height - 26;
        g.DrawEllipse(gaugePen, rect.X + rect.Width / 2 - 9, gy, 18, 18);
        g.DrawLine(gaugePen, rect.X + rect.Width / 2, gy + 9, rect.X + rect.Width / 2 + 4, gy + 3);
    }

    private void DrawCabinet(Graphics g)
    {
        var x = 1478f * (Width / DesignWidth);
        var y = 108f * (Height / DesignHeight);
        var w = 96f * (Width / DesignWidth);
        var h = 132f * (Height / DesignHeight);

        var rect = new RectangleF(x, y, w, h);
        using (var brush = new LinearGradientBrush(rect, Color.FromArgb(22, 46, 74), Color.FromArgb(10, 24, 40), 90f))
        using (var path = Theme.RoundedRect(rect, 6))
        {
            g.FillPath(brush, path);
            using var pen = new Pen(Color.FromArgb(56, 96, 136), 1.2f);
            g.DrawPath(pen, path);
        }

        using var line = new Pen(Color.FromArgb(46, 78, 110), 1f);
        g.DrawLine(line, rect.X + rect.Width / 2, rect.Y + 8, rect.X + rect.Width / 2, rect.Bottom - 8);
        for (var i = 1; i <= 3; i++)
        {
            var yy = rect.Y + rect.Height * i / 4f;
            g.DrawLine(line, rect.X + 8, yy, rect.Right - 8, yy);
        }

        var lampColors = new[] { Theme.Running, Theme.Warning, Color.FromArgb(120, 150, 180) };
        for (var i = 0; i < 3; i++)
        {
            using var lamp = new SolidBrush(lampColors[i]);
            g.FillEllipse(lamp, rect.X + 10 + i * 12, rect.Y + 8, 6, 6);
        }

        using var text = new SolidBrush(Theme.TextDim);
        g.DrawString("PLC 柜", Theme.Font(7.5f), text, rect.X + 6, rect.Bottom + 2);
    }

    /// <summary>地面：排水沟、集水坑、泵基础、电缆桥架。</summary>
    private void DrawFloorMarks(Graphics g)
    {
        var sx = Width / DesignWidth;
        var sy = Height / DesignHeight;

        using var groove = new Pen(Color.FromArgb(34, 58, 84), 1f) { DashStyle = DashStyle.Dash };
        var y = 830 * sy;
        g.DrawLine(groove, 30 * sx, y, 1080 * sx, y);
        g.DrawLine(groove, 30 * sx, y + 8 * sy, 1080 * sx, y + 8 * sy);

        using var hatch = new Pen(Color.FromArgb(26, 46, 70), 1f);
        for (var x = 40f; x < 1070f; x += 14f)
        {
            g.DrawLine(hatch, x * sx, y, (x + 7) * sx, y + 8 * sy);
        }

        using (var pit = new Pen(Color.FromArgb(44, 72, 100), 1f))
        {
            var rect = new RectangleF(420 * sx, 786 * sy, 92 * sx, 38 * sy);
            g.DrawRectangle(pit, rect.X, rect.Y, rect.Width, rect.Height);
            for (var x = rect.X; x < rect.Right; x += 8 * sx)
            {
                g.DrawLine(pit, x, rect.Y, x + 6 * sx, rect.Bottom);
            }
        }

        using (var pitText = new SolidBrush(Color.FromArgb(78, 104, 132)))
        {
            g.DrawString("集水坑", Theme.Font(7.5f), pitText, 516 * sx, 792 * sy);
            g.DrawString("排水沟", Theme.Font(7.5f), pitText, 1000 * sx, y - 4);
        }

        foreach (var pump in new[] { Pump1, Pump2, Pump3, Circ1, Circ2, Circ3, Pump4, Pump5 })
        {
            using var pen = new Pen(Color.FromArgb(40, 66, 94), 1.2f);
            var by = pump.Bottom - 2;
            g.DrawLine(pen, pump.Left - 4, by, pump.Right + 4, by);
            g.DrawLine(pen, pump.Left - 4, by, pump.Left - 10, by + 7);
            g.DrawLine(pen, pump.Right + 4, by, pump.Right + 10, by + 7);
        }

        // 电缆桥架：PLC 柜 → 泵区
        using (var tray = new Pen(Color.FromArgb(52, 78, 106), 1.4f) { DashStyle = DashStyle.DashDot })
        {
            g.DrawLine(tray, 1478 * sx, 100 * sy, 1340 * sx, 100 * sy);
            g.DrawLine(tray, 1340 * sx, 100 * sy, 1340 * sx, 840 * sy);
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
        var sx = Width / DesignWidth;
        var sy = Height / DesignHeight;
        using var dim = new SolidBrush(Theme.TextDim);

        g.DrawString("市政进水", Theme.Font(8f), dim, 6 * sx, 418 * sy);
        g.DrawString("进水母管", Theme.Font(8f), dim, 300 * sx, 44 * sy);
        g.DrawString("低区用户", Theme.Font(8f), dim, 1150 * sx, 474 * sy);
        g.DrawString("高区用户", Theme.Font(8f), dim, 1334 * sx, 300 * sy);
        g.DrawString("消防管网", Theme.Font(8f), dim, 1476 * sx, 726 * sy);
        g.DrawString("屋顶水箱（高区）", Theme.Font(7.5f), dim, 1148 * sx, 74 * sy);
        g.DrawString("消防贮水 · 火警启动", Theme.Font(7.5f), dim, 1090 * sx, 796 * sy);

        using var accent = new SolidBrush(Theme.Accent);
        if (!string.IsNullOrEmpty(_flowText))
        {
            var font = Theme.Font(9f, FontStyle.Bold);
            var size = g.MeasureString(_flowText, font);
            g.DrawString(_flowText, font, accent, Width - size.Width - 14, 6);
        }

        if (_surge)
        {
            var font = Theme.Font(10f, FontStyle.Bold);
            using var brush = new SolidBrush(Theme.Critical);
            g.DrawString("⚠ 水锤冲击 · 出水总管超压", font, brush, 560 * sx, 22 * sy);
        }
    }

    // ---------------- 管件 ----------------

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

        using (var joint = new SolidBrush(Color.FromArgb(active ? 150 : 60, color)))
        {
            for (var i = 1; i < points.Length - 1; i++)
            {
                g.FillEllipse(joint, points[i].X - 4, points[i].Y - 4, 8, 8);
            }
        }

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

    private void DrawElbow(Graphics g, float x, float y, bool active)
    {
        using var brush = new SolidBrush(active ? Color.FromArgb(150, Theme.Accent) : Color.FromArgb(60, 70, 96, 122));
        g.FillEllipse(brush, x - 5, y - 5, 10, 10);
    }

    private void DrawHandValve(Graphics g, float cx, float cy, float r, bool open)
    {
        var color = open ? Color.FromArgb(120, 170, 210) : Color.FromArgb(90, 104, 120);
        using var pen = new Pen(color, 1.8f);
        g.DrawLine(pen, cx - r, cy - r * 0.8f, cx + r, cy + r * 0.8f);
        g.DrawLine(pen, cx + r, cy - r * 0.8f, cx - r, cy + r * 0.8f);
        g.DrawLine(pen, cx, cy - r * 0.9f, cx, cy - r * 1.9f);
        g.DrawEllipse(pen, cx - r * 0.55f, cy - r * 2.5f, r * 1.1f, r * 1.1f);
    }

    private void DrawCheckValve(Graphics g, float cx, float cy, float r)
    {
        using var pen = new Pen(Color.FromArgb(120, 170, 210), 1.6f);
        g.DrawLine(pen, cx - r, cy - r, cx, cy);
        g.DrawLine(pen, cx - r, cy + r, cx, cy);
        g.DrawLine(pen, cx, cy - r, cx, cy + r);
    }

    private void DrawFlowMeter(Graphics g, float cx, float cy, float r, bool active)
    {
        var color = active ? Color.FromArgb(130, 190, 235) : Color.FromArgb(90, 110, 132);
        using var pen = new Pen(color, 1.6f);
        g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
        g.DrawLine(pen, cx - r, cy - r * 0.4f, cx + r, cy - r * 0.4f);
        g.DrawLine(pen, cx - r, cy + r * 0.4f, cx + r, cy + r * 0.4f);
        using var text = new SolidBrush(color);
        var label = "FE";
        var size = g.MeasureString(label, Theme.Font(6.5f));
        g.DrawString(label, Theme.Font(6.5f), text, cx - size.Width / 2, cy - size.Height / 2);
    }

    private void DrawTransmitter(Graphics g, float cx, float cy, string tag, float lineFromX, float lineFromY, bool withLine = true)
    {
        using var pen = new Pen(Color.FromArgb(96, 140, 178), 1.1f);
        using var fill = new SolidBrush(Color.FromArgb(16, 34, 56));
        const float r = 10f;
        g.FillEllipse(fill, cx - r, cy - r, r * 2, r * 2);
        g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);

        using var text = new SolidBrush(Color.FromArgb(150, 180, 205));
        var size = g.MeasureString(tag, Theme.Font(6.5f));
        g.DrawString(tag, Theme.Font(6.5f), text, cx - size.Width / 2, cy + r + 1);

        if (!withLine) return;

        using var lead = new Pen(Color.FromArgb(70, 104, 134), 1f) { DashStyle = DashStyle.Dot };
        g.DrawLine(lead, cx, cy + r, lineFromX, lineFromY);
    }

    private void DrawArrow(Graphics g, float x, float y, bool active)
    {
        using var brush = new SolidBrush(active ? Theme.Accent : Color.FromArgb(70, 96, 122));
        g.FillPolygon(brush, new[]
        {
            new PointF(x, y),
            new PointF(x - 12, y - 7),
            new PointF(x - 12, y + 7)
        });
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



