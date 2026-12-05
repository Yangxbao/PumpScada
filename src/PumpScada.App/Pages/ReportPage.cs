using System.Text;
using PumpScada.Controls;

namespace PumpScada.App.Pages;

/// <summary>
/// 班次报表：当班水量 / 电耗 / 吨水电耗 / 泵运行时长 + 历史班次明细。
/// 数据来自 ShiftStatisticsService（实时积分）与 SQLite Shift 表（历史）。
/// </summary>
public sealed class ReportPage : UserControl
{
    private readonly AppRuntime _runtime;
    private readonly DataGridView _grid = new();
    private readonly Label _shiftLabel = UiFactory.Label(string.Empty, 9f, Theme.TextDim);
    private readonly Label[] _values = new Label[5];
    private readonly System.Windows.Forms.Timer _timer;

    public ReportPage(AppRuntime runtime)
    {
        _runtime = runtime;
        BackColor = Theme.Background;

        BuildLayout();
        RefreshData();

        _timer = new System.Windows.Forms.Timer { Interval = 3000 };
        _timer.Tick += (_, _) => RefreshData();
        _timer.Start();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 118f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));

        root.Controls.Add(BuildKpi(), 0, 0);

        var card = new PanelCard { Title = "班次明细", Subtitle = "早班 08:00-16:00 / 中班 16:00-24:00 / 夜班 00:00-08:00", Dock = DockStyle.Fill, Margin = new Padding(6, 0, 6, 6) };

        BuildColumns();
        UiFactory.StyleGrid(_grid);
        _grid.Dock = DockStyle.Fill;
        _grid.ReadOnly = true;
        card.Controls.Add(_grid);
        root.Controls.Add(card, 0, 1);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
        footer.Controls.Add(_shiftLabel);

        var exportButton = UiFactory.Button("导出班报 CSV");
        exportButton.Width = 120;
        exportButton.Click += OnExportClick;
        footer.Controls.Add(exportButton);

        var refreshButton = UiFactory.Button("刷新");
        refreshButton.Width = 70;
        refreshButton.Click += (_, _) => RefreshData();
        footer.Controls.Add(refreshButton);

        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);
    }

    private Control BuildKpi()
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };

        var captions = new[] { "当班水量", "当班电耗", "吨水电耗", "泵运行时长", "活动报警" };
        for (var i = 0; i < 5; i++)
        {
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));

            var card = new PanelCard { Title = captions[i], Subtitle = string.Empty, Dock = DockStyle.Fill, Margin = new Padding(6) };
            _values[i] = UiFactory.ValueLabel("--", 16f, Theme.Accent);
            _values[i].Dock = DockStyle.Fill;
            _values[i].TextAlign = ContentAlignment.MiddleCenter;
            card.Controls.Add(_values[i]);
            table.Controls.Add(card, i, 0);
        }

        return table;
    }

    private void BuildColumns()
    {
        _grid.Columns.Clear();
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "班次", FillWeight = 10 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "时间段", FillWeight = 24 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "处理水量", FillWeight = 14 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "平均流量", FillWeight = 14 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "电耗", FillWeight = 12 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "吨水电耗", FillWeight = 14 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "泵运行", FillWeight = 12 });
    }

    private void RefreshData()
    {
        if (IsDisposed) return;

        var current = _runtime.Shifts.Current;
        var (todayVolume, todayEnergy, todayHours) = _runtime.Shifts.TodayTotals();
        var stats = _runtime.AlarmEngine.GetStatistics();

        _values[0].Text = $"{current.Volume:F1} m³";
        _values[1].Text = $"{current.EnergyKwh:F2} kWh";
        _values[2].Text = $"{current.SpecificEnergy:F3}";
        _values[3].Text = $"{current.PumpHours:F2} h";
        _values[4].Text = $"{stats.Active} 条";
        _values[4].ForeColor = stats.Active > 0 ? Theme.Warning : Theme.Running;

        _shiftLabel.Text = $"当前 {current.ShiftName} {current.RangeText} · 今日累计水量 {todayVolume:F1} m³ / 电耗 {todayEnergy:F2} kWh / 泵时 {todayHours:F2} h";

        var rows = _runtime.Shifts.Query(DateTime.Today.AddDays(-7), DateTime.Now);
        _grid.Rows.Clear();

        foreach (var shift in rows)
        {
            var row = new DataGridViewRow();
            row.CreateCells(_grid,
                shift.ShiftName,
                shift.RangeText,
                shift.VolumeText,
                $"{shift.AverageFlow:F1} m³/h",
                shift.EnergyText,
                shift.SpecificText,
                $"{shift.PumpHours:F2} h");

            row.Tag = shift;
            _grid.Rows.Add(row);
        }
    }

    private void OnExportClick(object? sender, EventArgs e)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV 文件|*.csv",
            FileName = $"shift_report_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var builder = new StringBuilder();
        builder.AppendLine("Shift,Start,End,Volume(m3),AvgFlow(m3/h),Energy(kWh),SpecificEnergy(kWh/m3),PumpHours(h)");

        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not Core.Models.ShiftSummary shift) continue;
            builder.AppendLine($"{shift.ShiftName},{shift.Start:yyyy-MM-dd HH:mm},{shift.End:yyyy-MM-dd HH:mm},{shift.Volume:F2},{shift.AverageFlow:F2},{shift.EnergyKwh:F2},{shift.SpecificEnergy:F4},{shift.PumpHours:F2}");
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(true));
        _runtime.AddLog($"[导出] 班报已导出到 {dialog.FileName}");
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

