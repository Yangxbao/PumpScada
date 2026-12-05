using PumpScada.Controls;
using PumpScada.Core.Configuration;
using PumpScada.Core.Models;
using PumpScada.Core.Services;

namespace PumpScada.App.Pages;

/// <summary>
/// 监控总览页：仪表 + 工艺流程图 + 系统状态 + 工况模拟 + 底部仪表条。
/// 所有数值都来自 Snapshot，不在界面里写死任何工艺数据。
/// </summary>
public sealed class OverviewPage : UserControl
{
    private readonly AppRuntime _runtime;

    private readonly AnalogGauge _inletGauge = new() { Caption = "进水压力", Unit = "bar", Decimals = 2, Maximum = 10, WarningFrom = 6 };
    private readonly AnalogGauge _outletGauge = new() { Caption = "出水压力", Unit = "bar", Decimals = 2, Maximum = 10, WarningFrom = 4.6 };
    private readonly AnalogGauge _highGauge = new() { Caption = "高区压力", Unit = "bar", Decimals = 2, Maximum = 10, WarningFrom = 5.6 };
    private readonly ProcessFlowPanel _process = new();

    private readonly LedLamp _plcLamp = new();
    private readonly LedLamp _runLamp = new();
    private readonly LedLamp _alarmLamp = new() { OnColor = Theme.Fault };
    private readonly Label _plcText = UiFactory.Label("未连接", 9f, Theme.TextDim);
    private readonly Label _runText = UiFactory.Label("停机", 9f, Theme.TextDim);
    private readonly Label _alarmText = UiFactory.Label("无报警", 9f, Theme.TextDim);
    private readonly Label _modeText = UiFactory.Label("--", 9f);
    private readonly Label _disturbText = UiFactory.Label("工况正常", 9f, Theme.TextDim);

    private readonly Dictionary<string, Label> _paramValues = new();
    private readonly ListBox _alarmList = new();

    private readonly AnalogGauge[] _bottomGauges;
    private readonly string[] _bottomTags;

    public OverviewPage(AppRuntime runtime)
    {
        _runtime = runtime;
        BackColor = Theme.Background;
        DoubleBuffered = true;

        _bottomGauges = new[]
        {
            new AnalogGauge { Caption = "1#进水管温度", Unit = "℃", Maximum = 60, Decimals = 2, WarningFrom = 38 },
            new AnalogGauge { Caption = "2#进水管温度", Unit = "℃", Maximum = 60, Decimals = 2, WarningFrom = 38 },
            new AnalogGauge { Caption = "出水管温度", Unit = "℃", Maximum = 60, Decimals = 2, WarningFrom = 38 },
            new AnalogGauge { Caption = "1#水箱压力", Unit = "bar", Maximum = 5, Decimals = 2 },
            new AnalogGauge { Caption = "2#水箱压力", Unit = "bar", Maximum = 5, Decimals = 2 },
            new AnalogGauge { Caption = "3#水箱压力", Unit = "bar", Maximum = 5, Decimals = 2 },
            new AnalogGauge { Caption = "稳压罐压力", Unit = "bar", Maximum = 10, Decimals = 2, WarningFrom = 5.2 },
            new AnalogGauge { Caption = "出口压力", Unit = "bar", Maximum = 10, Decimals = 2, WarningFrom = 4.6 }
        };

        _bottomTags = new[]
        {
            "Inlet.Temp1", "Inlet.Temp2", "Outlet.Temp",
            "Tank1.Pressure", "Tank2.Pressure", "Tank3.Pressure",
            "Manifold.Pressure", "Outlet.Pressure"
        };

        BuildLayout();

        // 布局：拖完即时存盘；启动时若存在自定义方案就套上并切到自动布线
        _process.LayoutCommitted += (_, _) => SaveLayout();
        LoadSavedLayout();
        WireCommands();

        _runtime.SnapshotReceived += OnSnapshot;
        _runtime.AlarmRaised += OnAlarmRaised;
        _runtime.AlarmCleared += OnAlarmCleared;
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300f));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 310f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 222f));

        root.Controls.Add(BuildPressureCard(), 0, 0);
        root.Controls.Add(BuildProcessCard(), 1, 0);
        root.Controls.Add(BuildRightColumn(), 2, 0);

        var simulatorBar = BuildSimulatorBar();
        root.Controls.Add(simulatorBar, 0, 1);
        root.SetColumnSpan(simulatorBar, 3);

        var bottomCard = BuildBottomCard();
        root.Controls.Add(bottomCard, 0, 2);
        root.SetColumnSpan(bottomCard, 3);

        Controls.Add(root);
    }

    private PanelCard BuildPressureCard()
    {
        var card = Card("压力 / 温度", "实时趋势");
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
        for (var i = 0; i < 3; i++) table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / 3f));

        _inletGauge.Dock = DockStyle.Fill;
        _outletGauge.Dock = DockStyle.Fill;
        _highGauge.Dock = DockStyle.Fill;
        _inletGauge.Margin = new Padding(0);
        _outletGauge.Margin = new Padding(0);
        _highGauge.Margin = new Padding(0);

        table.Controls.Add(_inletGauge, 0, 0);
        table.Controls.Add(_outletGauge, 0, 1);
        table.Controls.Add(_highGauge, 0, 2);
        card.Controls.Add(table);
        return card;
    }

    private PanelCard BuildProcessCard()
    {
        var card = Card("工艺流程", "低区 3 泵 3 罐 / 高区屋顶水箱 / 消防贮水");

        _process.Dock = DockStyle.Fill;
        _process.Margin = new Padding(0);

        _process.Pump1.CommandRequested += (_, _) => TogglePump(_process.Pump1, "Pump1.State", RegisterMap.CmdPump1, "1#进水泵");
        _process.Pump2.CommandRequested += (_, _) => TogglePump(_process.Pump2, "Pump2.State", RegisterMap.CmdPump2, "2#进水泵");
        _process.Pump3.CommandRequested += (_, _) => TogglePump(_process.Pump3, "Pump3.State", RegisterMap.CmdPump3, "3#进水泵");
        _process.Circ1.CommandRequested += (_, _) => TogglePump(_process.Circ1, "CircPump1.State", RegisterMap.CmdCircPump1, "1#循环泵");
        _process.Circ2.CommandRequested += (_, _) => TogglePump(_process.Circ2, "CircPump2.State", RegisterMap.CmdCircPump2, "2#循环泵");
        _process.Circ3.CommandRequested += (_, _) => TogglePump(_process.Circ3, "CircPump3.State", RegisterMap.CmdCircPump3, "3#循环泵");
        _process.Pump4.CommandRequested += (_, _) => TogglePump(_process.Pump4, "Pump4.State", RegisterMap.CmdPump4, "4#高区泵");
        _process.Pump5.CommandRequested += (_, _) => TogglePump(_process.Pump5, "Pump5.State", RegisterMap.CmdPump5, "5#消防泵");

        _process.InletValve.CommandRequested += (_, _) => ToggleValve(_process.InletValve, "InletValve.State", RegisterMap.CmdInletValve, "进水阀");
        _process.OutletValve.CommandRequested += (_, _) => ToggleValve(_process.OutletValve, "OutletValve.State", RegisterMap.CmdOutletValve, "低区出水阀");
        _process.HighZoneValve.CommandRequested += (_, _) => ToggleValve(_process.HighZoneValve, "HighValve.State", RegisterMap.CmdHighValve, "高区阀");
        _process.FireValve.CommandRequested += (_, _) => ToggleValve(_process.FireValve, "FireValve.State", RegisterMap.CmdFireValve, "消防阀");

        card.Controls.Add(_process);
        return card;
    }

    /// <summary>工况模拟条：只在仿真模式下可用，用来现场演示报警与联锁。</summary>
    private Control BuildSimulatorBar()
    {
        var card = Card("工况模拟", "仅仿真模式可用，注入扰动观察报警与联锁");

        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 7,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        for (var i = 0; i < 6; i++) bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, i < 4 ? 104f : 96f));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var surgeButton = UiFactory.Button("水锤冲击", true);
        var cutoffButton = UiFactory.Button("管网停水");
        var faultButton = UiFactory.Button("循环泵跳闸");
        var clearButton = UiFactory.Button("恢复工况");
        var layoutButton = UiFactory.Button("编辑布局");
        var resetLayoutButton = UiFactory.Button("恢复默认");
        foreach (var button in new[] { surgeButton, cutoffButton, faultButton, clearButton, layoutButton, resetLayoutButton })
        {
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(0, 2, 8, 2);
        }

        surgeButton.Click += (_, _) => Disturb("surge");
        cutoffButton.Click += (_, _) => Disturb("cutoff");
        faultButton.Click += (_, _) => Disturb("fault");
        clearButton.Click += (_, _) => Disturb("clear");
        layoutButton.Click += (_, _) => ToggleLayoutEdit(layoutButton);
        resetLayoutButton.Click += (_, _) => ResetLayout();

        bar.Controls.Add(surgeButton, 0, 0);
        bar.Controls.Add(cutoffButton, 1, 0);
        bar.Controls.Add(faultButton, 2, 0);
        bar.Controls.Add(clearButton, 3, 0);
        bar.Controls.Add(layoutButton, 4, 0);
        bar.Controls.Add(resetLayoutButton, 5, 0);

        _disturbText.Dock = DockStyle.Fill;
        _disturbText.TextAlign = ContentAlignment.MiddleLeft;
        _disturbText.Margin = new Padding(10, 0, 0, 0);
        bar.Controls.Add(_disturbText, 6, 0);

        var enabled = _runtime.Simulator is not null;
        foreach (var button in new[] { surgeButton, cutoffButton, faultButton, clearButton })
        {
            button.Enabled = enabled;
        }

        // 布局编辑是工程师/管理员权限（EditTagConfig），操作员与观察员点了也不会生效
        var canEditLayout = _runtime.Users.Can(Permission.EditTagConfig);
        layoutButton.Enabled = canEditLayout;
        resetLayoutButton.Enabled = canEditLayout;
        if (!canEditLayout)
        {
            var tip = new ToolTip();
            tip.SetToolTip(layoutButton, "需要工程师或管理员权限");
            tip.SetToolTip(resetLayoutButton, "需要工程师或管理员权限");
        }

        _disturbText.Text = enabled ? "工况正常" : "当前为真实 PLC 模式，扰动注入不可用";
        _disturbText.Margin = new Padding(14, 10, 0, 0);

        card.Controls.Add(bar);
        return card;
    }

    private void ToggleLayoutEdit(Button button)
    {
        if (!_runtime.Users.Can(Permission.EditTagConfig))
        {
            _runtime.Audit.Write(AuditCategory.Config, "编辑工艺图布局", "权限不足，已拒绝", false);
            _disturbText.Text = "权限不足：需要工程师或管理员";
            _disturbText.ForeColor = Theme.Warning;
            return;
        }

        _process.EditMode = !_process.EditMode;
        button.Text = _process.EditMode ? "完成编辑" : "编辑布局";
        _disturbText.Text = _process.EditMode
            ? "拖动设备调整摆放，松手即保存"
            : "布局已保存";
        _disturbText.ForeColor = _process.EditMode ? Theme.Accent : Theme.TextDim;
        _runtime.Audit.Write(AuditCategory.Config, "编辑工艺图布局",
            _process.EditMode ? "进入编辑模式" : "退出编辑模式");
    }

    private void ResetLayout()
    {
        if (!_runtime.Users.Can(Permission.EditTagConfig)) return;

        _process.ResetLayout();
        FlowLayoutStore.Delete(FlowLayoutStore.DefaultPath);
        _disturbText.Text = "已恢复出厂排布";
        _disturbText.ForeColor = Theme.TextDim;
        _runtime.Audit.Write(AuditCategory.Config, "工艺图布局", "恢复默认排布");
    }

    private void LoadSavedLayout()
    {
        if (FlowLayoutStore.Load(FlowLayoutStore.DefaultPath) is not { } layout) return;

        _process.ApplyLayout(layout.Devices.Select(pair => new KeyValuePair<string, (float X, float Y, float Width, float Height)>(
            pair.Key, (pair.Value.X, pair.Value.Y, pair.Value.Width, pair.Value.Height))));
    }

    private void SaveLayout()
    {
        var layout = new FlowLayout
        {
            Note = _runtime.OperatorName,
            UpdatedAt = DateTime.Now
        };
        foreach (var (key, box) in _process.CaptureLayout())
        {
            layout.Devices[key] = new LayoutBox(box.X, box.Y, box.Width, box.Height);
        }

        FlowLayoutStore.Save(layout, FlowLayoutStore.DefaultPath);
        _runtime.Audit.Write(AuditCategory.Config, "工艺图布局", "保存自定义排布");
    }

    private void Disturb(string kind)
    {
        if (_runtime.Simulator is not { } simulator) return;

        switch (kind)
        {
            case "surge":
                simulator.TriggerSurge(3.2, 8);
                _runtime.AddLog("[工况] 注入水锤冲击：出口压力骤升");
                break;
            case "cutoff":
                simulator.TriggerWaterCutoff(25);
                _runtime.AddLog("[工况] 模拟管网停水：进水中断 25s");
                break;
            case "fault":
                simulator.InjectFault("CircPump2", 10);
                _runtime.AddLog("[工况] 2#循环泵强制跳闸");
                break;
            default:
                simulator.ClearDisturbances();
                _runtime.AddLog("[工况] 扰动已清除，恢复稳态");
                break;
        }
    }

    private Control BuildRightColumn()
    {
        var column = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        column.RowStyles.Add(new RowStyle(SizeType.Absolute, 156f));
        column.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        column.RowStyles.Add(new RowStyle(SizeType.Absolute, 178f));
        column.Controls.Add(BuildStatusCard(), 0, 0);
        column.Controls.Add(BuildParamsCard(), 0, 1);
        column.Controls.Add(BuildAlarmCard(), 0, 2);
        return column;
    }

    private PanelCard BuildStatusCard()
    {
        var card = Card("系统状态");
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, BackColor = Color.Transparent };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30f));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (var i = 0; i < 4; i++) table.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));

        AddStatusRow(table, 0, _plcLamp, _plcText, "PLC 连接状态");
        AddStatusRow(table, 1, _runLamp, _runText, "系统运行状态");
        AddStatusRow(table, 2, _alarmLamp, _alarmText, "报警状态");
        AddStatusRow(table, 3, new LedLamp { On = true, OnColor = Theme.Accent }, _modeText, "运行模式");

        card.Controls.Add(table);
        _modeText.Text = _runtime.Options.IsSimulator ? "仿真模式" : "Modbus TCP";

        return card;
    }

    private static void AddStatusRow(TableLayoutPanel table, int row, LedLamp lamp, Label text, string caption)
    {
        lamp.Dock = DockStyle.Fill;
        var wrapper = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        lamp.Size = new Size(16, 16);
        lamp.Location = new Point(4, 6);
        wrapper.Controls.Add(lamp);

        text.Text = caption;
        text.ForeColor = Theme.TextDim;
        text.Dock = DockStyle.Fill;
        text.TextAlign = ContentAlignment.MiddleLeft;

        table.Controls.Add(wrapper, 0, row);
        table.Controls.Add(text, 1, row);
    }

    private PanelCard BuildParamsCard()
    {
        var card = Card("实时参数", "工程量");
        var rows = new (string Key, string Caption)[]
        {
            ("Tank1.Level", "1#水箱液位"),
            ("Tank2.Level", "2#水箱液位"),
            ("Tank3.Level", "3#水箱液位"),
            ("Tank4.Level", "4#高区液位"),
            ("Tank5.Level", "5#消防液位"),
            ("Outlet.Pressure", "出口压力"),
            ("HighZone.Pressure", "高区压力"),
            ("Manifold.Pressure", "稳压罐压力"),
            ("Surge.Flag", "水锤状态")
        };

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = rows.Length, BackColor = Color.Transparent };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));

        for (var i = 0; i < rows.Length; i++)
        {
            var caption = UiFactory.Label(rows[i].Caption, 8.5f, Theme.TextDim);
            caption.Dock = DockStyle.Fill;
            caption.TextAlign = ContentAlignment.MiddleLeft;

            var value = UiFactory.Label("--", 10f, Theme.Accent, FontStyle.Bold);
            value.Dock = DockStyle.Fill;
            value.TextAlign = ContentAlignment.MiddleRight;

            table.Controls.Add(caption, 0, i);
            table.Controls.Add(value, 1, i);
            _paramValues[rows[i].Key] = value;
        }

        card.Controls.Add(table);
        return card;
    }

    private PanelCard BuildAlarmCard()
    {
        var card = Card("报警摘要", "最近 6 条");

        _alarmList.Dock = DockStyle.Fill;
        _alarmList.BorderStyle = BorderStyle.None;
        _alarmList.BackColor = Color.FromArgb(8, 18, 32);
        _alarmList.ForeColor = Theme.Warning;
        _alarmList.Font = Theme.Font(8.5f);
        _alarmList.IntegralHeight = false;
        _alarmList.DrawMode = DrawMode.Normal;

        card.Controls.Add(_alarmList);
        return card;
    }

    private PanelCard BuildBottomCard()
    {
        var card = Card("仪表盘", "温度 / 压力");
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = _bottomGauges.Length,
            RowCount = 1,
            BackColor = Color.Transparent
        };

        for (var i = 0; i < _bottomGauges.Length; i++)
        {
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / _bottomGauges.Length));
            _bottomGauges[i].Dock = DockStyle.Fill;
            _bottomGauges[i].Margin = new Padding(2, 0, 2, 0);
            table.Controls.Add(_bottomGauges[i], i, 0);
        }

        card.Controls.Add(table);
        return card;
    }

    private static PanelCard Card(string title, string subtitle = "")
        => new() { Title = title, Subtitle = subtitle, Dock = DockStyle.Fill, Margin = new Padding(6) };

    private void WireCommands()
    {
        SetCommandEnabled(false);
    }

    public void SetCommandEnabled(bool enabled)
    {
        _process.Pump1.CommandEnabled = enabled;
        _process.Pump2.CommandEnabled = enabled;
        _process.Pump3.CommandEnabled = enabled;
        _process.Circ1.CommandEnabled = enabled;
        _process.Circ2.CommandEnabled = enabled;
        _process.Circ3.CommandEnabled = enabled;
        _process.Pump4.CommandEnabled = enabled;
        _process.Pump5.CommandEnabled = enabled;
        _process.InletValve.CommandEnabled = enabled;
        _process.OutletValve.CommandEnabled = enabled;
        _process.HighZoneValve.CommandEnabled = enabled;
        _process.FireValve.CommandEnabled = enabled;
    }

    private async void TogglePump(PumpView view, string stateTag, ushort commandAddress, string name)
    {
        var running = view.State == PumpState.Running;
        var target = !running;
        var text = view.State == PumpState.Fault ? $"{name} 复位" : $"{name} {(target ? "启动" : "停止")}";
        var key = stateTag.Replace(".State", "");

        var (ok, message) = await _runtime.ExecuteCommandAsync(commandAddress, target, text, key);
        if (!ok) MessageBox.Show(this, message, "操作失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private async void ToggleValve(ValveView view, string stateTag, ushort commandAddress, string name)
    {
        var target = !view.IsOpen;
        var key = stateTag.Replace(".State", "");
        var (ok, message) = await _runtime.ExecuteCommandAsync(commandAddress, target, $"{name} {(target ? "打开" : "关闭")}", key);
        if (!ok) MessageBox.Show(this, message, "操作失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void OnSnapshot(object? sender, SnapshotEventArgs e)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnSnapshot(sender, e)));
            return;
        }

        var values = e.Values;
        double Get(string id) => values.TryGetValue(id, out var v) ? v : 0;

        _inletGauge.Value = Get("Inlet.Pressure");
        _outletGauge.Value = Get("Outlet.Pressure");
        _highGauge.Value = Get("HighZone.Pressure");

        for (var i = 0; i < _bottomGauges.Length; i++)
        {
            _bottomGauges[i].Value = Get(_bottomTags[i]);
        }

        _process.Tank1.Value = Get("Tank1.Level");
        _process.Tank2.Value = Get("Tank2.Level");
        _process.Tank3.Value = Get("Tank3.Level");
        _process.Tank4.Value = Get("Tank4.Level");
        _process.Tank5.Value = Get("Tank5.Level");

        _process.Pump1.State = ToPumpState(Get("Pump1.State"));
        _process.Pump2.State = ToPumpState(Get("Pump2.State"));
        _process.Pump3.State = ToPumpState(Get("Pump3.State"));
        _process.Circ1.State = ToPumpState(Get("CircPump1.State"));
        _process.Circ2.State = ToPumpState(Get("CircPump2.State"));
        _process.Circ3.State = ToPumpState(Get("CircPump3.State"));
        _process.Pump4.State = ToPumpState(Get("Pump4.State"));
        _process.Pump5.State = ToPumpState(Get("Pump5.State"));

        _process.InletValve.IsOpen = Get("InletValve.State") >= 0.5;
        _process.OutletValve.IsOpen = Get("OutletValve.State") >= 0.5;
        _process.HighZoneValve.IsOpen = Get("HighValve.State") >= 0.5;
        _process.FireValve.IsOpen = Get("FireValve.State") >= 0.5;
        _process.FlowText = $"瞬时流量 {Get("Flow.Rate"):F1} m³/h";
        _process.ManifoldText = $"{Get("Manifold.Pressure"):F2} bar";

        var surge = Get("Surge.Flag") >= 0.5;
        _process.Surge = surge;

        foreach (var pair in _paramValues)
        {
            var tag = _runtime.Catalog.Find(pair.Key);
            if (tag is null)
            {
                pair.Value.Text = "--";
                continue;
            }

            pair.Value.Text = tag.IsState ? tag.GetStateText(Get(pair.Key)) : $"{tag.Format(Get(pair.Key))} {tag.Unit}";
            if (tag.Id == "Surge.Flag")
            {
                pair.Value.ForeColor = surge ? Theme.Critical : Theme.Running;
            }
        }

        _disturbText.Text = _runtime.Simulator?.DisturbanceText ?? "工况正常";
        _disturbText.ForeColor = surge ? Theme.Critical : Theme.TextDim;

        var anyRunning = _process.Pump1.State == PumpState.Running || _process.Pump2.State == PumpState.Running ||
                         _process.Pump3.State == PumpState.Running ||
                         _process.Circ1.State == PumpState.Running || _process.Circ2.State == PumpState.Running ||
                         _process.Circ3.State == PumpState.Running ||
                         _process.Pump4.State == PumpState.Running || _process.Pump5.State == PumpState.Running;

        _plcLamp.On = e.Connected;
        _plcText.Text = e.Connected ? $"PLC 连接状态 · 正常 ({e.LatencyMs:F0}ms)" : "PLC 连接状态 · 断开";
        _plcText.ForeColor = e.Connected ? Theme.Running : Theme.Critical;

        _runLamp.On = anyRunning;
        _runText.Text = anyRunning ? "系统运行状态 · 运行中" : "系统运行状态 · 停机";
        _runText.ForeColor = anyRunning ? Theme.Running : Theme.TextDim;

        var activeAlarms = _runtime.AlarmEngine.ActiveAlarms;
        _alarmLamp.On = activeAlarms.Count > 0;
        _alarmLamp.Blink = activeAlarms.Count > 0;
        _alarmText.Text = activeAlarms.Count > 0 ? $"报警状态 · {activeAlarms.Count} 条未恢复" : "报警状态 · 正常";
        _alarmText.ForeColor = activeAlarms.Count > 0 ? Theme.Critical : Theme.Running;
    }

    private void OnAlarmRaised(object? sender, AlarmRecord record)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnAlarmRaised(sender, record)));
            return;
        }

        _alarmList.Items.Insert(0, $"{record.Time:HH:mm:ss}  {record.Message}");
        while (_alarmList.Items.Count > 8) _alarmList.Items.RemoveAt(_alarmList.Items.Count - 1);
    }

    private void OnAlarmCleared(object? sender, AlarmRecord record)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnAlarmCleared(sender, record)));
            return;
        }

        _alarmList.Items.Insert(0, $"{DateTime.Now:HH:mm:ss}  {record.TagName} 报警恢复");
        while (_alarmList.Items.Count > 8) _alarmList.Items.RemoveAt(_alarmList.Items.Count - 1);
    }

    private static PumpState ToPumpState(double value) => (int)Math.Round(value) switch
    {
        1 => PumpState.Running,
        2 => PumpState.Fault,
        _ => PumpState.Stopped
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _runtime.SnapshotReceived -= OnSnapshot;
            _runtime.AlarmRaised -= OnAlarmRaised;
            _runtime.AlarmCleared -= OnAlarmCleared;
        }

        base.Dispose(disposing);
    }
}




