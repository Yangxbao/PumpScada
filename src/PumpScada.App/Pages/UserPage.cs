using PumpScada.Controls;
using PumpScada.Core.Models;

namespace PumpScada.App.Pages;

/// <summary>
/// 账号与审计：用户管理（仅管理员可改）+ 操作审计流水。
/// 所有写操作都调 UserService，界面只做一次前置拦截，真正的权限校验在服务层。
/// </summary>
public sealed class UserPage : UserControl
{
    private readonly AppRuntime _runtime;
    private readonly DataGridView _userGrid = new();
    private readonly DataGridView _auditGrid = new();
    private readonly TextBox _nameBox = UiFactory.TextBox();
    private readonly TextBox _displayBox = UiFactory.TextBox();
    private readonly TextBox _passwordBox = UiFactory.TextBox();
    private readonly ComboBox _roleBox = UiFactory.ComboBox();
    private readonly Label _permissionHint = UiFactory.Label(string.Empty, 8.5f, Theme.TextDim);
    private readonly System.Windows.Forms.Timer _timer;

    public UserPage(AppRuntime runtime)
    {
        _runtime = runtime;
        BackColor = Theme.Background;

        BuildLayout();
        ReloadUsers();
        ReloadAudit();

        _runtime.UserChanged += (_, _) => UpdatePermission();

        _timer = new System.Windows.Forms.Timer { Interval = 5000 };
        _timer.Tick += (_, _) => ReloadAudit();
        _timer.Start();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));

        root.Controls.Add(BuildUserCard(), 0, 0);
        root.Controls.Add(BuildAuditCard(), 0, 1);

        Controls.Add(root);
    }

    private Control BuildUserCard()
    {
        var card = new PanelCard { Title = "账号管理", Subtitle = "密码 PBKDF2-SHA256 加盐存储", Dock = DockStyle.Fill, Margin = new Padding(6) };

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 26f));

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent };

        _nameBox.Width = 110;
        _nameBox.PlaceholderText = "账号";
        _displayBox.Width = 130;
        _displayBox.PlaceholderText = "显示名";
        _passwordBox.Width = 110;
        _passwordBox.PlaceholderText = "初始密码";
        _passwordBox.UseSystemPasswordChar = true;

        _roleBox.Items.AddRange(new object[] { "观察员", "操作员", "工程师", "管理员" });
        _roleBox.SelectedIndex = 1;
        _roleBox.Width = 100;

        var addButton = UiFactory.Button("新增账号", true);
        addButton.Width = 92;
        addButton.Click += (_, _) => AddUser();

        var resetButton = UiFactory.Button("重置密码");
        resetButton.Width = 92;
        resetButton.Click += (_, _) => ResetPassword();

        var toggleButton = UiFactory.Button("启用/停用");
        toggleButton.Width = 92;
        toggleButton.Click += (_, _) => ToggleEnabled();

        toolbar.Controls.Add(_nameBox);
        toolbar.Controls.Add(_displayBox);
        toolbar.Controls.Add(_passwordBox);
        toolbar.Controls.Add(_roleBox);
        toolbar.Controls.Add(addButton);
        toolbar.Controls.Add(resetButton);
        toolbar.Controls.Add(toggleButton);

        BuildUserColumns();
        UiFactory.StyleGrid(_userGrid);
        _userGrid.Dock = DockStyle.Fill;
        _userGrid.ReadOnly = true;
        _userGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _userGrid.MultiSelect = false;

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
        footer.Controls.Add(_permissionHint);

        table.Controls.Add(toolbar, 0, 0);
        table.Controls.Add(_userGrid, 0, 1);
        table.Controls.Add(footer, 0, 2);
        card.Controls.Add(table);

        return card;
    }

    private Control BuildAuditCard()
    {
        var card = new PanelCard { Title = "操作审计", Subtitle = "最近 300 条，登录 / 操作 / 配置 / 报警", Dock = DockStyle.Fill, Margin = new Padding(6) };

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent };
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 36f));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent };

        var refreshButton = UiFactory.Button("刷新");
        refreshButton.Width = 70;
        refreshButton.Click += (_, _) =>
        {
            ReloadUsers();
            ReloadAudit();
        };

        toolbar.Controls.Add(refreshButton);

        _auditGrid.Columns.Clear();
        _auditGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "时间", FillWeight = 14 });
        _auditGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "账号", FillWeight = 10 });
        _auditGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "类别", FillWeight = 8 });
        _auditGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "动作", FillWeight = 18 });
        _auditGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "详情", FillWeight = 42 });
        _auditGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "结果", FillWeight = 8 });

        UiFactory.StyleGrid(_auditGrid);
        _auditGrid.Dock = DockStyle.Fill;
        _auditGrid.ReadOnly = true;

        table.Controls.Add(toolbar, 0, 0);
        table.Controls.Add(_auditGrid, 0, 1);
        card.Controls.Add(table);

        return card;
    }

    private void BuildUserColumns()
    {
        _userGrid.Columns.Clear();
        _userGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "账号", FillWeight = 16 });
        _userGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "显示名", FillWeight = 18 });
        _userGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "角色", FillWeight = 12 });
        _userGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "状态", FillWeight = 10 });
        _userGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "最近登录", FillWeight = 24 });
    }

    private void ReloadUsers()
    {
        if (IsDisposed) return;

        _userGrid.Rows.Clear();
        foreach (var user in _runtime.Users.Users)
        {
            var row = new DataGridViewRow();
            row.CreateCells(_userGrid,
                user.UserName,
                user.DisplayName,
                user.RoleText,
                user.Enabled ? "启用" : "停用",
                user.LastLogin?.ToString("MM-dd HH:mm") ?? "--");
            row.Tag = user;
            row.DefaultCellStyle.ForeColor = user.Enabled ? Theme.Text : Theme.TextDim;
            _userGrid.Rows.Add(row);
        }

        UpdatePermission();
    }

    private void ReloadAudit()
    {
        if (IsDisposed) return;

        _auditGrid.Rows.Clear();
        foreach (var entry in _runtime.Audit.Query(DateTime.Today.AddDays(-7), DateTime.Now, 300))
        {
            var row = new DataGridViewRow();
            row.CreateCells(_auditGrid,
                entry.TimeText,
                entry.User,
                entry.CategoryText,
                entry.Action,
                entry.Detail,
                entry.ResultText);
            row.DefaultCellStyle.ForeColor = entry.Success ? Theme.Text : Theme.Warning;
            _auditGrid.Rows.Add(row);
        }
    }

    private void UpdatePermission()
    {
        var canManage = _runtime.Users.Can(Permission.ManageUser);
        _permissionHint.Text = canManage
            ? $"当前账号 {_runtime.OperatorName} 可管理账号"
            : "当前账号权限不足：账号管理需要管理员角色（演示账号 admin / 123456）";
        _permissionHint.ForeColor = canManage ? Theme.Running : Theme.Warning;
    }

    private void AddUser()
    {
        var role = (UserRole)_roleBox.SelectedIndex;
        var result = _runtime.Users.CreateUser(_nameBox.Text.Trim(), _displayBox.Text.Trim(), _passwordBox.Text, role);
        if (!result.Ok)
        {
            MessageBox.Show(this, result.Message, "新增失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _runtime.Audit.Write(AuditCategory.Config, "新增账号", $"{_nameBox.Text.Trim()} / {role}");
        _runtime.AddLog($"[账号] {result.Message}");
        _nameBox.Clear();
        _displayBox.Clear();
        _passwordBox.Clear();
        ReloadUsers();
    }

    private void ResetPassword()
    {
        if (_userGrid.CurrentRow?.Tag is not UserAccount user) return;
        if (string.IsNullOrWhiteSpace(_passwordBox.Text))
        {
            MessageBox.Show(this, "请先在“初始密码”框输入新密码（至少 6 位）。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var result = _runtime.Users.ResetPassword(user.UserName, _passwordBox.Text);
        MessageBox.Show(this, result.Message, "重置密码", MessageBoxButtons.OK,
            result.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);

        if (result.Ok)
        {
            _runtime.Audit.Write(AuditCategory.Config, "重置密码", user.UserName);
            _passwordBox.Clear();
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible)
        {
            ReloadUsers();
            ReloadAudit();
        }
    }

    private void ToggleEnabled()
    {
        if (_userGrid.CurrentRow?.Tag is not UserAccount user) return;

        var result = _runtime.Users.SetEnabled(user.UserName, !user.Enabled);
        if (!result.Ok)
        {
            MessageBox.Show(this, result.Message, "操作失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _runtime.Audit.Write(AuditCategory.Config, "启用/停用账号", $"{user.UserName} → {(!user.Enabled ? "启用" : "停用")}");
        ReloadUsers();
    }
}

