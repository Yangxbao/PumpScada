using System.Text;
using PumpScada.Controls;
using PumpScada.Core.Models;

namespace PumpScada.App.Pages;

/// <summary>
/// 报警中心：实时追加 + 历史查询 + 确认 + 抑制 + CSV 导出。
/// 报警由 AlarmEngine 产生，确认动作走 AppRuntime（带权限和审计）。
/// </summary>
public sealed class AlarmPage : UserControl
{
    private readonly AppRuntime _runtime;
    private readonly DataGridView _grid = new();
    private readonly ComboBox _rangeBox = UiFactory.ComboBox();
    private readonly CheckBox _activeOnly = new();
    private readonly Label _countLabel = UiFactory.Label("0 条", 9f, Theme.TextDim);
    private readonly Label _unackedLabel = UiFactory.Label("未确认 0 条", 9f, Theme.Warning);

    public AlarmPage(AppRuntime runtime)
    {
        _runtime = runtime;
        BackColor = Theme.Background;

        BuildLayout();
        LoadFromDatabase();

        _runtime.AlarmRaised += OnAlarmRaised;
        _runtime.AlarmCleared += OnAlarmCleared;
        _runtime.AlarmEngine.AlarmAcknowledged += OnAlarmAcknowledged;
    }

    private void BuildLayout()
    {
        var card = new PanelCard { Title = "报警中心", Subtitle = "确认只代表已知悉，不代表故障消失", Dock = DockStyle.Fill, Margin = new Padding(6) };

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 26f));

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent };

        _rangeBox.Items.AddRange(new object[] { "今天", "最近 7 天", "最近 30 天" });
        _rangeBox.SelectedIndex = 1;
        _rangeBox.Width = 110;

        var refreshButton = UiFactory.Button("刷新", true);
        refreshButton.Width = 70;
        refreshButton.Click += (_, _) => LoadFromDatabase();

        var ackButton = UiFactory.Button("确认选中");
        ackButton.Width = 100;
        ackButton.Click += (_, _) => AcknowledgeSelected();

        var ackAllButton = UiFactory.Button("一键确认");
        ackAllButton.Width = 100;
        ackAllButton.Click += (_, _) => AcknowledgeAll();

        var shelveButton = UiFactory.Button("抑制 10 分钟");
        shelveButton.Width = 128;
        shelveButton.Click += (_, _) => ShelveSelected();

        var exportButton = UiFactory.Button("导出");
        exportButton.Width = 70;
        exportButton.Click += OnExportClick;

        _activeOnly.Text = "只看未恢复";
        _activeOnly.AutoSize = true;
        _activeOnly.ForeColor = Theme.TextDim;
        _activeOnly.Font = Theme.Font(9f);
        _activeOnly.BackColor = Color.Transparent;
        _activeOnly.Margin = new Padding(10, 9, 4, 0);
        _activeOnly.CheckedChanged += (_, _) => LoadFromDatabase();

        toolbar.Controls.Add(UiFactory.Label("范围", 9f, Theme.TextDim));
        toolbar.Controls.Add(_rangeBox);
        toolbar.Controls.Add(_activeOnly);
        toolbar.Controls.Add(refreshButton);
        toolbar.Controls.Add(ackButton);
        toolbar.Controls.Add(ackAllButton);
        toolbar.Controls.Add(shelveButton);
        toolbar.Controls.Add(exportButton);

        BuildColumns();
        UiFactory.StyleGrid(_grid);
        _grid.Dock = DockStyle.Fill;

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
        footer.Controls.Add(_countLabel);
        footer.Controls.Add(_unackedLabel);

        table.Controls.Add(toolbar, 0, 0);
        table.Controls.Add(_grid, 0, 1);
        table.Controls.Add(footer, 0, 2);
        card.Controls.Add(table);

        Controls.Add(card);
    }

    private void BuildColumns()
    {
        _grid.Columns.Clear();
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "发生时间", FillWeight = 15 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "级别", FillWeight = 7 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "点位", FillWeight = 14 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "报警内容", FillWeight = 32 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "状态", FillWeight = 12 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "确认人", FillWeight = 9 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "恢复时间", FillWeight = 14 });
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
            record.StateText,
            string.IsNullOrEmpty(record.AckUser) ? "--" : record.AckUser,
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

    private void AcknowledgeSelected()
    {
        if (_grid.CurrentRow?.Tag is not AlarmRecord record) return;

        if (!_runtime.Acknowledge(record))
        {
            MessageBox.Show(this, "确认失败：请先登录操作员及以上账号，且该报警可能已被确认。", "提示",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        RefreshRow(record);
    }

    private void AcknowledgeAll()
    {
        var count = _runtime.AcknowledgeAll();
        if (count == 0)
        {
            MessageBox.Show(this, "没有需要确认的报警，或当前账号权限不足。", "提示",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is AlarmRecord record && record.IsAcknowledged) RefreshRow(record);
        }

        UpdateCount();
    }

    private void ShelveSelected()
    {
        if (_grid.CurrentRow?.Tag is not AlarmRecord record) return;
        _runtime.ShelveAlarm(record.TagId, 10);
        MessageBox.Show(this, $"{record.TagName} 的报警已抑制 10 分钟，期间不再产生新报警。", "已抑制",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void RefreshRow(AlarmRecord record)
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not AlarmRecord existing) continue;
            if (!ReferenceEquals(existing, record) && (existing.DbId != record.DbId || record.DbId == 0)) continue;

            row.Cells[4].Value = record.StateText;
            row.Cells[5].Value = string.IsNullOrEmpty(record.AckUser) ? "--" : record.AckUser;
            break;
        }
    }

    private void OnAlarmRaised(object? sender, AlarmRecord record)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnAlarmRaised(sender, record)));
            return;
        }

        if (_activeOnly.Checked) AddRow(record, 0);
        else AddRow(record, 0);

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

            row.Cells[4].Value = record.StateText;
            row.Cells[6].Value = record.ClearedAt?.ToString("MM-dd HH:mm:ss") ?? DateTime.Now.ToString("MM-dd HH:mm:ss");
            break;
        }

        UpdateCount();
    }

    private void OnAlarmAcknowledged(object? sender, AlarmRecord record)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnAlarmAcknowledged(sender, record)));
            return;
        }

        RefreshRow(record);
        UpdateCount();
    }

    private void UpdateCount()
    {
        var unacked = _grid.Rows.Cast<DataGridViewRow>()
            .Count(r => r.Tag is AlarmRecord { IsAcknowledged: false, IsActive: true });
        _countLabel.Text = $"共 {_grid.Rows.Count} 条";
        _unackedLabel.Text = $"活动未确认 {unacked} 条";
        _unackedLabel.ForeColor = unacked > 0 ? Theme.Warning : Theme.TextDim;
    }

    private void OnExportClick(object? sender, EventArgs e)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV 文件|*.csv",
            FileName = $"alarms_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var builder = new StringBuilder();
        builder.AppendLine("Time,Level,Tag,Message,State,AckUser,ClearedAt");

        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not AlarmRecord record) continue;
            builder.AppendLine($"{record.Time:yyyy-MM-dd HH:mm:ss},{record.LevelText},{record.TagName},{record.Message.Replace(",", "，")},{record.StateText},{record.AckUser},{record.ClearedAt:yyyy-MM-dd HH:mm:ss}");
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
            _runtime.AlarmEngine.AlarmAcknowledged -= OnAlarmAcknowledged;
        }

        base.Dispose(disposing);
    }
}

