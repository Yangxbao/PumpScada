using System.Globalization;
using PumpScada.Controls;
using PumpScada.Core.Models;

namespace PumpScada.App.Pages;

/// <summary>
/// 参数设置页：通讯参数、报警阈值、运行日志。
/// 阈值改完点"保存"会写回 tags.json，报警引擎立即生效（下一次采集就开始用新阈值）。
/// </summary>
public sealed class SettingsPage : UserControl
{
    private readonly AppRuntime _runtime;
    private readonly ComboBox _modeBox = UiFactory.ComboBox();
    private readonly TextBox _hostBox = UiFactory.TextBox();
    private readonly TextBox _portBox = UiFactory.TextBox();
    private readonly TextBox _pollBox = UiFactory.TextBox();
    private readonly TextBox _sampleBox = UiFactory.TextBox();
    private readonly DataGridView _thresholdGrid = new();
    private readonly ListBox _logList = new();

    public SettingsPage(AppRuntime runtime)
    {
        _runtime = runtime;
        BackColor = Theme.Background;

        BuildLayout();
        LoadOptions();
        LoadThresholds();

        foreach (var log in _runtime.Logs) _logList.Items.Add(log);
        _runtime.LogAdded += OnLogAdded;
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 400f));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 62f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 38f));

        var commCard = BuildCommCard();
        var thresholdCard = BuildThresholdCard();
        var logCard = BuildLogCard();

        root.Controls.Add(commCard, 0, 0);
        root.Controls.Add(thresholdCard, 1, 0);
        root.Controls.Add(logCard, 0, 1);
        root.SetColumnSpan(logCard, 2);

        Controls.Add(root);
    }

    private PanelCard BuildCommCard()
    {
        var card = new PanelCard { Title = "通讯参数", Subtitle = "appsettings.json", Dock = DockStyle.Fill, Margin = new Padding(6) };

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 8, BackColor = Color.Transparent };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90f));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _modeBox.Items.AddRange(new object[] { "Simulator", "ModbusTcp" });
        _modeBox.Width = 170;

        _hostBox.Width = 170;
        _portBox.Width = 170;
        _pollBox.Width = 170;
        _sampleBox.Width = 170;

        AddRow(table, 0, "运行模式", _modeBox);
        AddRow(table, 1, "PLC 地址", _hostBox);
        AddRow(table, 2, "端口", _portBox);
        AddRow(table, 3, "轮询周期 ms", _pollBox);
        AddRow(table, 4, "入库周期 s", _sampleBox);

        var hint = UiFactory.Label("修改后需重启程序生效；仿真模式无需 PLC 即可运行。", 8f, Theme.TextDim);
        hint.MaximumSize = new Size(280, 0);
        table.Controls.Add(hint, 0, 5);
        table.SetColumnSpan(hint, 2);

        var saveButton = UiFactory.Button("保存通讯参数", true);
        saveButton.Width = 130;
        saveButton.Click += OnSaveOptionsClick;
        table.Controls.Add(saveButton, 0, 6);
        table.SetColumnSpan(saveButton, 2);

        card.Controls.Add(table);
        return card;
    }

    private static void AddRow(TableLayoutPanel table, int row, string caption, Control editor)
    {
        var label = UiFactory.Label(caption, 9f, Theme.TextDim);
        label.Dock = DockStyle.Fill;
        label.TextAlign = ContentAlignment.MiddleLeft;

        editor.Dock = DockStyle.Left;
        editor.Margin = new Padding(0, 4, 0, 4);

        table.Controls.Add(label, 0, row);
        table.Controls.Add(editor, 1, row);
    }

    private PanelCard BuildThresholdCard()
    {
        var card = new PanelCard { Title = "报警阈值", Subtitle = "留空表示不启用该级报警", Dock = DockStyle.Fill, Margin = new Padding(6) };

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent };
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));

        UiFactory.StyleGrid(_thresholdGrid);
        _thresholdGrid.ReadOnly = false;
        _thresholdGrid.EditMode = DataGridViewEditMode.EditOnEnter;
        _thresholdGrid.Dock = DockStyle.Fill;
        _thresholdGrid.Columns.Clear();
        _thresholdGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "点位", ReadOnly = true, FillWeight = 26 });
        _thresholdGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "单位", ReadOnly = true, FillWeight = 10 });
        _thresholdGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "低低限", FillWeight = 16 });
        _thresholdGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "低限", FillWeight = 16 });
        _thresholdGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "高限", FillWeight = 16 });
        _thresholdGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "高高限", FillWeight = 16 });
        _thresholdGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "死区", FillWeight = 12 });

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
        var saveButton = UiFactory.Button("保存阈值", true);
        saveButton.Width = 110;
        saveButton.Click += OnSaveThresholdsClick;

        var resetButton = UiFactory.Button("重新载入");
        resetButton.Width = 100;
        resetButton.Click += (_, _) => LoadThresholds();

        footer.Controls.Add(saveButton);
        footer.Controls.Add(resetButton);

        table.Controls.Add(_thresholdGrid, 0, 0);
        table.Controls.Add(footer, 0, 1);
        card.Controls.Add(table);
        return card;
    }

    private PanelCard BuildLogCard()
    {
        var card = new PanelCard { Title = "运行日志", Subtitle = "最近 300 条", Dock = DockStyle.Fill, Margin = new Padding(6) };

        _logList.Dock = DockStyle.Fill;
        _logList.BorderStyle = BorderStyle.None;
        _logList.BackColor = Color.FromArgb(8, 18, 32);
        _logList.ForeColor = Theme.TextDim;
        _logList.Font = Theme.Font(8.5f);
        _logList.IntegralHeight = false;

        card.Controls.Add(_logList);
        return card;
    }

    private void LoadOptions()
    {
        var options = _runtime.Options;
        _modeBox.SelectedItem = options.IsSimulator ? "Simulator" : "ModbusTcp";
        if (_modeBox.SelectedIndex < 0) _modeBox.SelectedIndex = 0;

        _hostBox.Text = options.Host;
        _portBox.Text = options.Port.ToString(CultureInfo.InvariantCulture);
        _pollBox.Text = options.PollIntervalMs.ToString(CultureInfo.InvariantCulture);
        _sampleBox.Text = options.SampleIntervalSeconds.ToString(CultureInfo.InvariantCulture);
    }

    private void LoadThresholds()
    {
        _thresholdGrid.Rows.Clear();

        foreach (var tag in _runtime.Catalog.Tags.Where(t => t.AlarmEnabled))
        {
            var index = _thresholdGrid.Rows.Add(
                tag.Name,
                tag.Unit,
                Format(tag.LowLow),
                Format(tag.Low),
                Format(tag.High),
                Format(tag.HighHigh),
                Format(tag.Deadband));

            _thresholdGrid.Rows[index].Tag = tag;
        }
    }

    private static string Format(double? value) => value?.ToString("F2", CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Format(double value) => value.ToString("F2", CultureInfo.InvariantCulture);

    private void OnSaveOptionsClick(object? sender, EventArgs e)
    {
        var options = _runtime.Options;
        options.Mode = _modeBox.SelectedItem?.ToString() ?? "Simulator";
        options.Host = _hostBox.Text.Trim();

        if (!int.TryParse(_portBox.Text, out var port) || port is <= 0 or > 65535)
        {
            MessageBox.Show(this, "端口必须是 1~65535 的整数。", "参数错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        options.Port = port;

        if (!int.TryParse(_pollBox.Text, out var poll) || poll < 100) poll = 500;
        if (!int.TryParse(_sampleBox.Text, out var sample) || sample < 1) sample = 5;
        options.PollIntervalMs = poll;
        options.SampleIntervalSeconds = sample;

        options.Save(Path.Combine(_runtime.BaseDirectory, "appsettings.json"));
        MessageBox.Show(this, "通讯参数已保存，重启程序后生效。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void OnSaveThresholdsClick(object? sender, EventArgs e)
    {
        // 改阈值属于工艺参数变更，必须工程师及以上，并且留审计
        if (!_runtime.Users.Can(Permission.EditTagConfig))
        {
            MessageBox.Show(this, "修改报警阈值需要工程师及以上权限，请用 engineer / admin 账号登录。",
                "权限不足", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _thresholdGrid.EndEdit();

        foreach (DataGridViewRow row in _thresholdGrid.Rows)
        {
            if (row.Tag is not TagDefinition tag) continue;

            tag.LowLow = Parse(row.Cells[2].Value?.ToString());
            tag.Low = Parse(row.Cells[3].Value?.ToString());
            tag.High = Parse(row.Cells[4].Value?.ToString());
            tag.HighHigh = Parse(row.Cells[5].Value?.ToString());
            tag.Deadband = Parse(row.Cells[6].Value?.ToString()) ?? 0.02;
        }

        _runtime.Catalog.Save(Path.Combine(_runtime.BaseDirectory, "tags.json"));
        _runtime.Audit.Write(AuditCategory.Config, "修改报警阈值", $"共 {_thresholdGrid.Rows.Count} 个点位写回 tags.json");
        _runtime.AddLog("[设置] 报警阈值已保存到 tags.json");
        MessageBox.Show(this, "阈值已保存，下一次采集立即生效。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static double? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private void OnLogAdded(object? sender, string message)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnLogAdded(sender, message)));
            return;
        }

        _logList.Items.Add($"{DateTime.Now:HH:mm:ss}  {message}");
        while (_logList.Items.Count > 300) _logList.Items.RemoveAt(0);
        _logList.TopIndex = _logList.Items.Count - 1;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _runtime.LogAdded -= OnLogAdded;
        base.Dispose(disposing);
    }
}
