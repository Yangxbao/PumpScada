using PumpScada.Controls;
using PumpScada.Core.Models;
using PumpScada.Core.Services;

namespace PumpScada.App.Pages;

/// <summary>
/// 监控总览页：仪表 + 工艺流程图 + 系统状态 + 底部仪表条。
/// 所有数值都来自 Snapshot，不在界面里写死任何工艺数据。
/// </summary>
public sealed class OverviewPage : UserControl
{
    private readonly AppRuntime _runtime;

    private readonly AnalogGauge _inletGauge = new() { Caption = "进水压力", Unit = "bar", Decimals = 2, Maximum = 10, WarningFrom = 6 };
    private readonly AnalogGauge _outletGauge = new() { Caption = "出水压力", Unit = "bar", Decimals = 2, Maximum = 10, WarningFrom = 6 };
    private readonly ProcessFlowPanel _process = new();

    private readonly LedLamp _plcLamp = new();
    private readonly LedLamp _runLamp = new();
    private readonly LedLamp _alarmLamp = new() { OnColor = Theme.Fault };
    private readonly Label _plcText = UiFactory.Label("未连接", 9f, Theme.TextDim);
    private readonly Label _runText = UiFactory.Label("停机", 9f, Theme.TextDim);
    private readonly Label _alarmText = UiFactory.Label("无报警", 9f, Theme.TextDim);
    private readonly Label _pumpStateText = UiFactory.Label("--", 9f);
    private readonly Label _flowText = UiFactory.Label("--", 9f);
    private readonly Label _modeText = UiFactory.Label("--", 9f);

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
            new AnalogGauge { Caption = "出口压力", Unit = "bar", Maximum = 10, Decimals = 2, WarningFrom = 6 }
        };

        _bottomTags = new[]
        {
            "Inlet.Temp1", "Inlet.Temp2", "Outlet.Temp",
            "Tank1.Pressure", "Tank2.Pressure", "Outlet.Pressure"
        };

        BuildLayout();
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
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300f));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 310f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 240f));

        root.Controls.Add(BuildPressureCard(), 0, 0);
        root.Controls.Add(BuildProcessCard(), 1, 0);
        root.Controls.Add(BuildRightColumn(), 2, 0);

        var bottomCard = BuildBottomCard();
        root.Controls.Add(bottomCard, 0, 1);
        root.SetColumnSpan(bottomCard, 3);

        Controls.Add(root);
    }

    private PanelCard BuildPressureCard()
    {
        var card = Card("压力 / 温度", "实时趋势");
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent };
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

        _inletGauge.Dock = DockStyle.Fill;
        _outletGauge.Dock = DockStyle.Fill;
        _inletGauge.Margin = new Padding(0);
        _outletGauge.Margin = new Padding(0);

        table.Controls.Add(_inletGauge, 0, 0);
        table.Controls.Add(_outletGauge, 0, 1);
        card.Controls.Add(table);
        return card;
    }

    private PanelCard BuildProcessCard()
    {
        var card = Card("工艺流程", "PLC 实时数据驱动");

        _process.Dock = DockStyle.Fill;
        _process.Margin = new Padding(0);

        _process.Pump1.CommandRequested += (_, _) => TogglePump(_process.Pump1, "Pump1.State", RegisterMap.CmdPump1, "1#进水泵");
        _process.Pump2.CommandRequested += (_, _) => TogglePump(_process.Pump2, "Pump2.State", RegisterMap.CmdPump2, "2#进水泵");
        _process.Circ1.CommandRequested += (_, _) => TogglePump(_process.Circ1, "CircPump1.State", RegisterMap.CmdCircPump1, "1#循环泵");
        _process.Circ2.CommandRequested += (_, _) => TogglePump(_process.Circ2, "CircPump2.State", RegisterMap.CmdCircPump2, "2#循环泵");

        _process.InletValve.CommandRequested += (_, _) => ToggleValve(_process.InletValve, "InletValve.State", RegisterMap.CmdInletValve, "进水阀");
        _process.OutletValve.CommandRequested += (_, _) => ToggleValve(_process.OutletValve, "OutletValve.State", RegisterMap.CmdOutletValve, "出水阀");

        card.Controls.Add(_process);
        return card;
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
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 7, BackColor = Color.Transparent };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));

        var rows = new (string Key, string Caption, string Format)[]
        {
            ("Tank1.Level", "1#水箱液位", "F2"),
            ("Tank2.Level", "2#水箱液位", "F2"),
            ("Flow.Rate", "瞬时流量", "F1"),
            ("Inlet.Temp1", "进水温度 1", "F2"),
            ("Outlet.Temp", "出水温度", "F2"),
            ("Outlet.Pressure", "出口压力", "F2")
        };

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
        _process.Pump1.CommandEnabled = false;
        _process.Pump2.CommandEnabled = false;
        _process.Circ1.CommandEnabled = false;
        _process.Circ2.CommandEnabled = false;
        _process.InletValve.CommandEnabled = false;
        _process.OutletValve.CommandEnabled = false;
    }

    public void SetCommandEnabled(bool enabled)
    {
        _process.Pump1.CommandEnabled = enabled;
        _process.Pump2.CommandEnabled = enabled;
        _process.Circ1.CommandEnabled = enabled;
        _process.Circ2.CommandEnabled = enabled;
        _process.InletValve.CommandEnabled = enabled;
        _process.OutletValve.CommandEnabled = enabled;
    }

    private async void TogglePump(PumpView view, string stateTag, ushort commandAddress, string name)
    {
        var running = view.State == PumpState.Running;
        var target = !running;
        var text = view.State == PumpState.Fault ? $"{name} 复位" : $"{name} {(target ? "启动" : "停止")}";

        var (ok, message) = await _runtime.ExecuteCommandAsync(commandAddress, target, text, stateTag.Replace(".State", "").Replace(".", ""));
        if (!ok) MessageBox.Show(this, message, "操作失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private async void ToggleValve(ValveView view, string stateTag, ushort commandAddress, string name)
    {
        var target = !view.IsOpen;
        var (ok, message) = await _runtime.ExecuteCommandAsync(commandAddress, target, $"{name} {(target ? "打开" : "关闭")}", stateTag.Replace(".State", "").Replace(".", ""));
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

        for (var i = 0; i < _bottomGauges.Length; i++)
        {
            _bottomGauges[i].Value = Get(_bottomTags[i]);
        }

        _process.Tank1.Value = Get("Tank1.Level");
        _process.Tank2.Value = Get("Tank2.Level");

        _process.Pump1.State = ToPumpState(Get("Pump1.State"));
        _process.Pump2.State = ToPumpState(Get("Pump2.State"));
        _process.Circ1.State = ToPumpState(Get("CircPump1.State"));
        _process.Circ2.State = ToPumpState(Get("CircPump2.State"));
        _process.InletValve.IsOpen = Get("InletValve.State") >= 0.5;
        _process.OutletValve.IsOpen = Get("OutletValve.State") >= 0.5;
        _process.FlowText = $"瞬时流量 {Get("Flow.Rate"):F1} m³/h";

        foreach (var pair in _paramValues)
        {
            var tag = _runtime.Catalog.Find(pair.Key);
            pair.Value.Text = tag is null ? "--" : $"{tag.Format(Get(pair.Key))} {tag.Unit}";
        }

        var anyRunning = _process.Pump1.State == PumpState.Running || _process.Pump2.State == PumpState.Running ||
                         _process.Circ1.State == PumpState.Running || _process.Circ2.State == PumpState.Running;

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



