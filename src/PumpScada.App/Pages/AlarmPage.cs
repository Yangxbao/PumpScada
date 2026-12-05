using System.Text;
using PumpScada.Controls;
using PumpScada.Core.Models;

namespace PumpScada.App.Pages;

/// <summary>
/// 报警记录页：实时追加 + 历史查询 + CSV 导出。
/// 报警由 AlarmEngine 产生，页面只做展示。
/// </summary>
public sealed class AlarmPage : UserControl
{
    private readonly AppRuntime _runtime;
    private readonly DataGridView _grid = new();
    private readonly ComboBox _rangeBox = UiFactory.ComboBox();
    private readonly CheckBox _activeOnly = new();
    private readonly Label _countLabel = UiFactory.Label("0 条", 9f, Theme.TextDim);

    public AlarmPage(AppRuntime runtime)
    {
        _runtime = runtime;
        BackColor = Theme.Background;

        BuildLayout();
        LoadFromDatabase();

        _runtime.AlarmRaised += OnAlarmRaised;
        _runtime.AlarmCleared += OnAlarmCleared;
    }

    private void BuildLayout()
    {
        var card = new PanelCard { Title = "报警记录", Subtitle = "阈值 / 死区可配置", Dock = DockStyle.Fill, Margin = new Padding(6) };

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 26f));

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent };

        _rangeBox.Items.AddRange(new object[] { "今天", "最近 7 天", "最近 30 天" });
        _rangeBox.SelectedIndex = 1;
        _rangeBox.Width = 120;

        var refreshButton = UiFactory.Button("刷新", true);
        refreshButton.Width = 76;
        refreshButton.Click += (_, _) => LoadFromDatabase();

        var exportButton = UiFactory.Button("导出");
        exportButton.Width = 76;
        exportButton.Click += OnExportClick;

        _activeOnly.Text = "只看未恢复";
        _activeOnly.AutoSize = true;
        _activeOnly.ForeColor = Theme.TextDim;
        _activeOnly.Font = Theme.Font(9f);
        _activeOnly.BackColor = Color.Transparent;
        _activeOnly.Margin = new Padding(12, 9, 4, 0);
        _activeOnly.CheckedChanged += (_, _) => LoadFromDatabase();

        toolbar.Controls.Add(UiFactory.Label("范围", 9f, Theme.TextDim));
        toolbar.Controls.Add(_rangeBox);
        toolbar.Controls.Add(_activeOnly);
        toolbar.Controls.Add(refreshButton);
        toolbar.Controls.Add(exportButton);

        BuildColumns();
        UiFactory.StyleGrid(_grid);
        _grid.Dock = DockStyle.Fill;

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
        footer.Controls.Add(_countLabel);

        table.Controls.Add(toolbar, 0, 0);
        table.Controls.Add(_grid, 0, 1);
        table.Controls.Add(footer, 0, 2);
        card.Controls.Add(table);

        Controls.Add(card);
    }

    private void BuildColumns()
    {
        _grid.Columns.Clear();
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "发生时间", FillWeight = 18 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "级别", FillWeight = 10 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "点位", FillWeight = 20 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "报警内容", FillWeight = 34 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "状态", FillWeight = 10 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "恢复时间", FillWeight = 16 });
    }

    private void LoadFromDatabase()
    {
        var days = _rangeBox.SelectedIndex switch
        {
            0 => 0,
            2 => 30,
            _ => 7
        };

        var from = days == 0 ? DateTime.Today : DateTime.Now.AddDays(-days);
        var records = _runtime.History.QueryAlarms(from, DateTime.Now, 3000);

        if (_activeOnly.Checked) records = records.Where(r => r.IsActive).ToList();

        _grid.Rows.Clear();
        foreach (var record in records)
        {
            AddRow(record);
        }

        UpdateCount();
    }

    private void AddRow(AlarmRecord record, int index = -1)
    {
        var row = new DataGridViewRow();
        row.CreateCells(_grid,
            record.Time.ToString("MM-dd HH:mm:ss"),
            record.LevelText,
            record.TagName,
            record.Message,
            record.IsActive ? "未恢复" : "已恢复",
            record.ClearedAt?.ToString("MM-dd HH:mm:ss") ?? "--");

        row.Tag = record;
        row.DefaultCellStyle.ForeColor = record.Level switch
        {
            AlarmLevel.Critical => Theme.Critical,
            AlarmLevel.High => Theme.Warning,
            AlarmLevel.Low => Theme.Accent,
            _ => Theme.TextDim
        };

        if (index < 0 || index >= _grid.Rows.Count)
            _grid.Rows.Add(row);
        else
            _grid.Rows.Insert(index, row);
    }

    private void OnAlarmRaised(object? sender, AlarmRecord record)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnAlarmRaised(sender, record)));
            return;
        }

        if (_activeOnly.Checked) return;

        AddRow(record, 0);
        UpdateCount();
    }

    private void OnAlarmCleared(object? sender, AlarmRecord record)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnAlarmCleared(sender, record)));
            return;
        }

        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not AlarmRecord existing) continue;
            if (existing.DbId != record.DbId || record.DbId == 0) continue;

            row.Cells[4].Value = "已恢复";
            row.Cells[5].Value = record.ClearedAt?.ToString("MM-dd HH:mm:ss") ?? DateTime.Now.ToString("MM-dd HH:mm:ss");
            break;
        }

        UpdateCount();
    }

    private void UpdateCount() => _countLabel.Text = $"共 {_grid.Rows.Count} 条";

    private void OnExportClick(object? sender, EventArgs e)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV 文件|*.csv",
            FileName = $"alarms_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var builder = new StringBuilder();
        builder.AppendLine("Time,Level,Tag,Message,Active,ClearedAt");

        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not AlarmRecord record) continue;
            builder.AppendLine($"{record.Time:yyyy-MM-dd HH:mm:ss},{record.LevelText},{record.TagName},{record.Message.Replace(",", "，")},{record.IsActive},{record.ClearedAt:yyyy-MM-dd HH:mm:ss}");
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(true));
        _runtime.AddLog($"[导出] 报警记录已导出到 {dialog.FileName}");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _runtime.AlarmRaised -= OnAlarmRaised;
            _runtime.AlarmCleared -= OnAlarmCleared;
        }

        base.Dispose(disposing);
    }
}

