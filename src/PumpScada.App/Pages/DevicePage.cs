using PumpScada.Controls;
using PumpScada.Core.Models;

namespace PumpScada.App.Pages;

/// <summary>
/// 设备台账：运行小时、启停次数、故障次数、保养倒计时。
/// 这里的启停按钮和流程图上的点击走同一条 ControlService 通道（权限 + 联锁 + 审计）。
/// </summary>
public sealed class DevicePage : UserControl
{
    private static readonly Dictionary<string, ushort> AddressMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pump1"] = Core.Models.RegisterMap.CmdPump1,
        ["Pump2"] = Core.Models.RegisterMap.CmdPump2,
        ["Pump3"] = Core.Models.RegisterMap.CmdPump3,
        ["CircPump1"] = Core.Models.RegisterMap.CmdCircPump1,
        ["CircPump2"] = Core.Models.RegisterMap.CmdCircPump2,
        ["CircPump3"] = Core.Models.RegisterMap.CmdCircPump3,
        ["Pump4"] = Core.Models.RegisterMap.CmdPump4,
        ["Pump5"] = Core.Models.RegisterMap.CmdPump5,
        ["InletValve"] = Core.Models.RegisterMap.CmdInletValve,
        ["OutletValve"] = Core.Models.RegisterMap.CmdOutletValve,
        ["HighValve"] = Core.Models.RegisterMap.CmdHighValve,
        ["FireValve"] = Core.Models.RegisterMap.CmdFireValve
    };

    private readonly AppRuntime _runtime;
    private readonly DataGridView _grid = new();
    private readonly Label _summary = UiFactory.Label(string.Empty, 9f, Theme.TextDim);
    private readonly System.Windows.Forms.Timer _timer;

    public DevicePage(AppRuntime runtime)
    {
        _runtime = runtime;
        BackColor = Theme.Background;

        BuildLayout();
        RefreshGrid();

        _timer = new System.Windows.Forms.Timer { Interval = 2000 };
        _timer.Tick += (_, _) => RefreshGrid();
        _timer.Start();

        _runtime.Devices.StateChanged += OnDeviceStateChanged;
    }

    private void BuildLayout()
    {
        var card = new PanelCard { Title = "设备台账", Subtitle = "运行小时满 2000h 提示保养", Dock = DockStyle.Fill, Margin = new Padding(6) };

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 26f));

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent };

        var startButton = UiFactory.Button("启动选中", true);
        startButton.Width = 92;
        startButton.Click += async (_, _) => await CommandAsync(true);

        var stopButton = UiFactory.Button("停止选中");
        stopButton.Width = 92;
        stopButton.Click += async (_, _) => await CommandAsync(false);

        var refreshButton = UiFactory.Button("刷新");
        refreshButton.Width = 70;
        refreshButton.Click += (_, _) => RefreshGrid();

        var hint = UiFactory.Label("点击表格行选中设备；启动前会自动校验液位、阀门等工艺联锁", 8.5f, Theme.TextDim);
        hint.Margin = new Padding(12, 10, 0, 0);

        toolbar.Controls.Add(startButton);
        toolbar.Controls.Add(stopButton);
        toolbar.Controls.Add(refreshButton);
        toolbar.Controls.Add(hint);

        BuildColumns();
        UiFactory.StyleGrid(_grid);
        _grid.Dock = DockStyle.Fill;
        _grid.ReadOnly = true;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.MultiSelect = false;

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
        footer.Controls.Add(_summary);

        table.Controls.Add(toolbar, 0, 0);
        table.Controls.Add(_grid, 0, 1);
        table.Controls.Add(footer, 0, 2);
        card.Controls.Add(table);

        Controls.Add(card);
    }

    private void BuildColumns()
    {
        _grid.Columns.Clear();
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "设备", FillWeight = 18 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "状态", FillWeight = 10 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "累计运行", FillWeight = 12 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "启停次数", FillWeight = 10 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "故障次数", FillWeight = 10 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "最近启动", FillWeight = 18 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "保养提示", FillWeight = 16 });
    }

    private void RefreshGrid()
    {
        if (IsDisposed) return;

        var selectedKey = _grid.CurrentRow?.Tag as string;
        _grid.Rows.Clear();

        foreach (var device in _runtime.Devices.Devices)
        {
            var row = new DataGridViewRow();
            row.CreateCells(_grid,
                device.Name,
                device.StateText,
                $"{device.TotalHours:F2} h",
                device.StartCount.ToString(),
                device.FaultCount.ToString(),
                device.LastStart?.ToString("MM-dd HH:mm") ?? "--",
                device.MaintenanceDue ? "已到保养点" : device.MaintenanceText);

            row.Tag = device.Key;
            row.DefaultCellStyle.ForeColor = device.StateValue switch
            {
                1 => Theme.Running,
                2 => Theme.Critical,
                _ => Theme.TextDim
            };

            _grid.Rows.Add(row);
            if (selectedKey == device.Key) _grid.CurrentCell = row.Cells[0];
        }

        var totalHours = _runtime.Devices.Devices.Sum(d => d.TotalHours);
        _summary.Text = $"共 {_runtime.Devices.Devices.Count} 台设备 · 累计运行 {totalHours:F1} h · " +
                        $"当前运行 {_runtime.Devices.Devices.Count(d => d.IsRunning)} 台";
    }

    private async Task CommandAsync(bool turnOn)
    {
        if (_grid.CurrentRow?.Tag is not string key)
        {
            MessageBox.Show(this, "请先在表格里选中一台设备。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var device = _runtime.Devices.Get(key);
        if (device is null || !AddressMap.TryGetValue(key, out var address)) return;

        var (ok, message) = await _runtime.ExecuteCommandAsync(address, turnOn, device.Name, key);
        if (!ok)
        {
            MessageBox.Show(this, message, "操作被拒绝", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _runtime.AddLog($"[操作] {message}");
    }

    private void OnDeviceStateChanged(object? sender, DeviceRuntime device)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnDeviceStateChanged(sender, device)));
            return;
        }

        _runtime.AddLog($"[台账] {device.Name} {device.StateText}，累计 {device.TotalHours:F2} h，启停 {device.StartCount} 次");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Stop();
            _timer.Dispose();
            _runtime.Devices.StateChanged -= OnDeviceStateChanged;
        }

        base.Dispose(disposing);
    }
}


