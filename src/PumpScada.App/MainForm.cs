using PumpScada.App.Pages;
using PumpScada.Controls;
using PumpScada.Core.Services;

namespace PumpScada.App;

public sealed class MainForm : Form
{
    private readonly AppRuntime _runtime;
    private readonly NavBar _nav = new();
    private readonly Panel _content = new();
    private readonly Dictionary<int, Control> _pages = new();

    private readonly Label _clockLabel = UiFactory.Label(string.Empty, 9f, Theme.Text);
    private readonly Label _connectionLabel = UiFactory.Label("未连接", 9f, Theme.TextDim);
    private readonly LedLamp _connectionLamp = new();
    private readonly Label _userLabel = UiFactory.Label("未登录", 9f, Theme.TextDim);
    private readonly Label _latencyLabel = UiFactory.Label("周期 -- ms", 8.5f, Theme.TextDim);
    private readonly Label _alarmLabel = UiFactory.Label("报警 0", 8.5f, Theme.TextDim);
    private readonly Label _readLabel = UiFactory.Label("读次数 0", 8.5f, Theme.TextDim);
    private readonly Label _errorLabel = UiFactory.Label("错误 0", 8.5f, Theme.TextDim);
    private readonly Label _dbLabel = UiFactory.Label("历史库 --", 8.5f, Theme.TextDim);
    private readonly Label _lastLogLabel = UiFactory.Label(string.Empty, 8.5f, Theme.TextDim);
    private readonly Button _loginButton = UiFactory.Button("登录");

    private readonly System.Windows.Forms.Timer _clockTimer;

    public MainForm(AppRuntime runtime)
    {
        _runtime = runtime;

        Text = "智慧加压站 SCADA 监控系统 · PumpScada";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        Size = new Size(1280, 760);
        MinimumSize = new Size(1024, 680);
        WindowState = FormWindowState.Maximized;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Font(9f);
        DoubleBuffered = true;
        KeyPreview = true;

        BuildUi();

        _runtime.SnapshotReceived += OnSnapshotReceived;
        _runtime.LogAdded += OnLogAdded;

        _clockTimer = new System.Windows.Forms.Timer { Interval = 500 };
        _clockTimer.Tick += (_, _) => _clockLabel.Text = DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss");
        _clockTimer.Start();
        _clockLabel.Text = DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss");

        FormClosing += (_, _) =>
        {
            _clockTimer.Stop();
            _runtime.Dispose();
        };
    }

    private void BuildUi()
    {
        SuspendLayout();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Theme.Background,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));

        root.Controls.Add(BuildHeader(), 0, 0);

        _nav.SetItems("监控总览", "历史曲线", "报警中心", "设备台账", "班次报表", "账号审计", "参数设置");
        _nav.Dock = DockStyle.Fill;
        _nav.SelectedIndexChanged += (_, _) => ShowPage(_nav.SelectedIndex);
        root.Controls.Add(_nav, 0, 1);

        _content.Dock = DockStyle.Fill;
        _content.BackColor = Theme.Background;
        _content.Padding = new Padding(14, 12, 14, 8);
        root.Controls.Add(_content, 0, 2);

        root.Controls.Add(BuildStatusBar(), 0, 3);

        Controls.Add(root);

        BuildPages();
        ShowPage(0, false);

        ResumeLayout();
    }

    private Panel BuildHeader()
    {
        var header = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel };
        header.Paint += (_, e) =>
        {
            var g = e.Graphics;
            Theme.Prepare(g);

            using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
                       header.ClientRectangle,
                       Color.FromArgb(16, 42, 76),
                       Color.FromArgb(6, 14, 28),
                       90f))
            {
                g.FillRectangle(brush, header.ClientRectangle);
            }

            using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
                       new Rectangle(18, 13, 42, 42),
                       Color.FromArgb(0, 140, 210),
                       Color.FromArgb(0, 60, 120),
                       60f))
            using (var path = Theme.RoundedRect(new RectangleF(18, 13, 42, 42), 8))
            {
                g.FillPath(brush, path);
            }

            using (var brush = new SolidBrush(Color.White))
            {
                var font = Theme.Font(13f, FontStyle.Bold);
                var size = g.MeasureString("PS", font);
                g.DrawString("PS", font, brush, 39 - size.Width / 2f, 34 - size.Height / 2f);
            }

            using var pen = new Pen(Color.FromArgb(120, Theme.Accent), 1.4f);
            g.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };

        var title = UiFactory.Label("智慧加压站 SCADA 监控系统", 14f, Theme.Text, FontStyle.Bold);
        title.Location = new Point(74, 10);

        var subtitle = UiFactory.Label("Pump Station SCADA  ·  C# / WinForms / GDI+ / Modbus TCP / SQLite", 8f, Theme.TextDim);
        subtitle.Location = new Point(76, 46);

        _clockLabel.AutoSize = false;
        _clockLabel.Size = new Size(178, 30);
        _clockLabel.TextAlign = ContentAlignment.MiddleRight;

        _userLabel.AutoSize = false;
        _userLabel.Size = new Size(120, 30);
        _userLabel.TextAlign = ContentAlignment.MiddleRight;

        _connectionLamp.Location = new Point(0, 7);
        _connectionLabel.Location = new Point(22, 7);

        var connectionPanel = new Panel { Width = 190, Height = 30, BackColor = Color.Transparent };
        connectionPanel.Controls.Add(_connectionLamp);
        connectionPanel.Controls.Add(_connectionLabel);

        _loginButton.Width = 76;
        _loginButton.Click += OnLoginClick;

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 640,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 18, 16, 0)
        };
        right.Controls.Add(_loginButton);
        right.Controls.Add(_clockLabel);
        right.Controls.Add(_userLabel);
        right.Controls.Add(connectionPanel);

        header.Controls.Add(right);
        header.Controls.Add(title);
        header.Controls.Add(subtitle);
        return header;
    }

    private Panel BuildStatusBar()
    {
        var bar = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(9, 20, 36) };

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            Width = 760,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(16, 6, 0, 0)
        };

        flow.Controls.Add(_latencyLabel);
        flow.Controls.Add(UiFactory.Label("│", 8.5f, Color.FromArgb(50, 80, 110)));
        flow.Controls.Add(_readLabel);
        flow.Controls.Add(UiFactory.Label("│", 8.5f, Color.FromArgb(50, 80, 110)));
        flow.Controls.Add(_errorLabel);
        flow.Controls.Add(UiFactory.Label("│", 8.5f, Color.FromArgb(50, 80, 110)));
        flow.Controls.Add(_dbLabel);
        flow.Controls.Add(UiFactory.Label("│", 8.5f, Color.FromArgb(50, 80, 110)));
        flow.Controls.Add(_alarmLabel);

        _lastLogLabel.AutoSize = false;
        _lastLogLabel.Dock = DockStyle.Fill;
        _lastLogLabel.TextAlign = ContentAlignment.MiddleRight;
        _lastLogLabel.Padding = new Padding(0, 0, 18, 0);

        bar.Controls.Add(_lastLogLabel);
        bar.Controls.Add(flow);
        return bar;
    }

    private void BuildPages()
    {
        var pages = new Control[]
        {
            new OverviewPage(_runtime),
            new TrendPage(_runtime),
            new AlarmPage(_runtime),
            new DevicePage(_runtime),
            new ReportPage(_runtime),
            new UserPage(_runtime),
            new SettingsPage(_runtime)
        };

        for (var i = 0; i < pages.Length; i++)
        {
            var page = pages[i];
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            _content.Controls.Add(page);
            _pages[i] = page;
        }
    }

    private void ShowPage(int index, bool updateNav = true)
    {
        if (index < 0 || index >= _pages.Count) return;

        foreach (var page in _pages.Values) page.Visible = false;
        _pages[index].Visible = true;
        _pages[index].BringToFront();
        if (updateNav) _nav.SelectedIndex = index;
    }

    private void OnLoginClick(object? sender, EventArgs e)
    {
        if (_runtime.IsOperator)
        {
            _runtime.Logout();
            UpdateLoginUi();
            return;
        }

        using var dialog = new LoginForm(_runtime);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            UpdateLoginUi();
            _runtime.AddLog($"[登录] {_runtime.OperatorName} 已登录，可以操作设备。");
        }
    }

    private void UpdateLoginUi()
    {
        _userLabel.Text = _runtime.Users.Current is { } user ? $"{user.UserName} · {user.RoleText}" : "未登录";
        _userLabel.ForeColor = _runtime.Users.IsAuthenticated ? Theme.Running : Theme.TextDim;
        _loginButton.Text = _runtime.Users.IsAuthenticated ? "注销" : "登录";

        if (_pages.TryGetValue(0, out var page) && page is OverviewPage overview)
        {
            overview.SetCommandEnabled(_runtime.IsOperator);
        }
    }

    private void OnSnapshotReceived(object? sender, SnapshotEventArgs e)
    {
        if (IsDisposed) return;

        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnSnapshotReceived(sender, e)));
            return;
        }

        _connectionLamp.On = e.Connected;
        _connectionLabel.Text = _runtime.Options.IsSimulator ? "仿真设备 · 已连接" : $"PLC {_runtime.Options.Host}";
        _connectionLabel.ForeColor = e.Connected ? Theme.Running : Theme.Critical;
        _latencyLabel.Text = $"采集周期 {e.LatencyMs:F0} ms";
        _readLabel.Text = $"读次数 {_runtime.Acquisition.ReadCount}";
        _errorLabel.Text = $"错误 {_runtime.Acquisition.ErrorCount}";
        _errorLabel.ForeColor = _runtime.Acquisition.ErrorCount > 0 ? Theme.Warning : Theme.TextDim;
        _dbLabel.Text = $"历史库 {_runtime.History.CountSamples()} 条";

        var stats = _runtime.AlarmEngine.GetStatistics();
        _alarmLabel.Text = $"活动报警 {stats.Active} · 未确认 {stats.Unacknowledged}";
        _alarmLabel.ForeColor = stats.Unacknowledged > 0 ? Theme.Critical : (stats.Active > 0 ? Theme.Warning : Theme.TextDim);
    }

    private void OnLogAdded(object? sender, string message)
    {
        if (IsDisposed) return;

        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnLogAdded(sender, message)));
            return;
        }

        _lastLogLabel.Text = $"{DateTime.Now:HH:mm:ss}  {message}";
    }
}




