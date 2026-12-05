using System.Text;
using PumpScada.Controls;
using PumpScada.Core.Services;

namespace PumpScada.App.Pages;

/// <summary>
/// 历史曲线页：左侧勾选点位，右侧实时曲线，可暂停、清空、从 SQLite 回放、导出 CSV。
/// </summary>
public sealed class TrendPage : UserControl
{
    private static readonly Color[] Palette =
    {
        Color.FromArgb(0, 200, 255), Color.FromArgb(0, 225, 130), Color.FromArgb(255, 178, 32),
        Color.FromArgb(255, 96, 96), Color.FromArgb(170, 130, 255), Color.FromArgb(90, 220, 220)
    };

    private readonly AppRuntime _runtime;
    private readonly TrendChart _chart = new();
    private readonly CheckedListBox _tagList = new();
    private readonly ComboBox _rangeBox = UiFactory.ComboBox();
    private readonly Label _hint = UiFactory.Label("提示：一次只勾选同一单位的点位，纵轴才有意义。", 8f, Theme.TextDim);
    private readonly Dictionary<string, TrendSeries> _seriesMap = new();
    private readonly Button _pauseButton;
    private bool _paused;
    private DateTime _lastLivePoint = DateTime.MinValue;

    public TrendPage(AppRuntime runtime)
    {
        _runtime = runtime;
        BackColor = Theme.Background;
        _pauseButton = UiFactory.Button("暂停");

        BuildLayout();
        BuildSeries();

        _runtime.SnapshotReceived += OnSnapshot;
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230f));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var leftCard = new PanelCard { Title = "点位", Dock = DockStyle.Fill, Margin = new Padding(6) };
        var leftTable = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent };
        leftTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        leftTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));

        _tagList.Dock = DockStyle.Fill;
        _tagList.BorderStyle = BorderStyle.None;
        _tagList.BackColor = Color.FromArgb(8, 18, 32);
        _tagList.ForeColor = Theme.Text;
        _tagList.Font = Theme.Font(9f);
        _tagList.CheckOnClick = true;
        _tagList.IntegralHeight = false;
        _tagList.ItemCheck += OnItemCheck;

        var buttonRow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent };
        var clearButton = UiFactory.Button("清空");
        clearButton.Width = 72;
        clearButton.Click += (_, _) => _chart.ClearPoints();

        var exportButton = UiFactory.Button("导出");
        exportButton.Width = 72;
        exportButton.Click += OnExportClick;

        var historyButton = UiFactory.Button("回放");
        historyButton.Width = 72;
        historyButton.Click += OnLoadHistoryClick;

        buttonRow.Controls.AddRange(new Control[] { clearButton, exportButton, historyButton });
        leftTable.Controls.Add(_tagList, 0, 0);
        leftTable.Controls.Add(buttonRow, 0, 1);
        leftCard.Controls.Add(leftTable);

        var rightCard = new PanelCard { Title = "趋势曲线", Dock = DockStyle.Fill, Margin = new Padding(6) };
        var rightTable = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
        rightTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));
        rightTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        rightTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));

        _rangeBox.Items.AddRange(new object[] { "最近 5 分钟", "最近 30 分钟", "最近 1 小时", "最近 6 小时" });
        _rangeBox.SelectedIndex = 0;
        _rangeBox.Width = 140;
        _rangeBox.SelectedIndexChanged += (_, _) =>
        {
            _chart.Window = _rangeBox.SelectedIndex switch
            {
                1 => TimeSpan.FromMinutes(30),
                2 => TimeSpan.FromHours(1),
                3 => TimeSpan.FromHours(6),
                _ => TimeSpan.FromMinutes(5)
            };
        };

        _pauseButton.Width = 76;
        _pauseButton.Click += (_, _) =>
        {
            _paused = !_paused;
            _pauseButton.Text = _paused ? "继续" : "暂停";
        };

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent };
        toolbar.Controls.Add(UiFactory.Label("时间窗", 9f, Theme.TextDim));
        toolbar.Controls.Add(_rangeBox);
        toolbar.Controls.Add(_pauseButton);

        _chart.Dock = DockStyle.Fill;
        _chart.Margin = new Padding(0, 6, 0, 0);

        rightTable.Controls.Add(toolbar, 0, 0);
        rightTable.Controls.Add(_chart, 0, 1);
        rightTable.Controls.Add(_hint, 0, 2);
        rightCard.Controls.Add(rightTable);

        root.Controls.Add(leftCard, 0, 0);
        root.Controls.Add(rightCard, 1, 0);
        Controls.Add(root);
    }

    private void BuildSeries()
    {
        var index = 0;
        foreach (var tag in _runtime.Catalog.Tags.Where(t => !t.IsState))
        {
            var color = Palette[index++ % Palette.Length];
            var series = _chart.AddSeries($"{tag.Name}({tag.Unit})", color, visible: index <= 2);

            series.Visible = index <= 2;
            _seriesMap[tag.Id] = series;
            _tagList.Items.Add(new TagItem(tag.Id, tag.Name, series), series.Visible);
        }
    }

    private void OnItemCheck(object? sender, ItemCheckEventArgs e)
    {
        if (_tagList.Items[e.Index] is not TagItem item) return;

        // 注意：Add(item, checked) 也会触发这个事件，
        // 那时控件的窗口句柄还没创建，不能 BeginInvoke，直接改字段即可。
        item.Series.Visible = e.NewValue == CheckState.Checked;
        if (IsHandleCreated) _chart.RefreshChart();
    }

    private void OnSnapshot(object? sender, SnapshotEventArgs e)
    {
        if (_paused || IsDisposed || !IsHandleCreated) return;

        // 曲线每秒一个点即可，避免 500ms 轮询把点堆满
        if ((e.Timestamp - _lastLivePoint).TotalMilliseconds < 900) return;

        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => ApplySnapshot(e)));
            return;
        }

        ApplySnapshot(e);
    }

    private void ApplySnapshot(SnapshotEventArgs snapshot)
    {
        _lastLivePoint = snapshot.Timestamp;

        foreach (var pair in _seriesMap)
        {
            if (!pair.Value.Visible) continue;
            if (!snapshot.Values.TryGetValue(pair.Key, out var value)) continue;
            _chart.AddPoint(pair.Value, snapshot.Timestamp, value);
        }

        _chart.RefreshChart();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);

        // 页面隐藏时控件没有句柄，实时点收不进来；
        // 一显出来就先从 SQLite 补一段历史，曲线不会是空的。
        if (Visible) LoadHistory();
    }

    private void OnLoadHistoryClick(object? sender, EventArgs e) => LoadHistory();

    private void LoadHistory()
    {
        var to = DateTime.Now;
        var from = to - _chart.Window;

        _chart.ClearPoints();

        foreach (var pair in _seriesMap.Where(p => p.Value.Visible))
        {
            var samples = _runtime.History.QuerySamples(pair.Key, from, to, 800);
            foreach (var (timestamp, value) in samples)
            {
                _chart.AddPoint(pair.Value, timestamp, value);
            }
        }

        _chart.RefreshChart();
        _runtime.AddLog($"[查询] 已从历史库回放 {from:HH:mm:ss} ~ {to:HH:mm:ss} 的数据");
    }

    private void OnExportClick(object? sender, EventArgs e)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV 文件|*.csv",
            FileName = $"trend_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var builder = new StringBuilder();
        builder.AppendLine("TagId,TagName,Time,Value");

        foreach (var pair in _seriesMap.Where(p => p.Value.Visible))
        {
            var tag = _runtime.Catalog.Find(pair.Key);
            foreach (var (time, value) in pair.Value.Points)
            {
                builder.AppendLine($"{pair.Key},{tag?.Name},{time:yyyy-MM-dd HH:mm:ss.fff},{value:F3}");
            }
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(true));
        _runtime.AddLog($"[导出] 曲线数据已导出到 {dialog.FileName}");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _runtime.SnapshotReceived -= OnSnapshot;
        base.Dispose(disposing);
    }

    private sealed class TagItem
    {
        public TagItem(string id, string name, TrendSeries series)
        {
            Id = id;
            Name = name;
            Series = series;
        }

        public string Id { get; }

        public string Name { get; }

        public TrendSeries Series { get; }

        public override string ToString() => Name;
    }
}



