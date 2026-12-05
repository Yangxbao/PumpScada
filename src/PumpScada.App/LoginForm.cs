using PumpScada.Controls;

namespace PumpScada.App;

/// <summary>
/// 登录窗口。账号来自数据库（PBKDF2 哈希），不再是配置文件里的明文对比。
/// 底部列出四个演示账号，方便现场演示不同角色的权限差异。
/// </summary>
public sealed class LoginForm : Form
{
    private readonly AppRuntime _runtime;
    private readonly TextBox _userBox;
    private readonly TextBox _passwordBox;
    private readonly Label _errorLabel;

    public LoginForm(AppRuntime runtime)
    {
        _runtime = runtime;

        Text = "操作员登录";
        Size = new Size(430, 288);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        Font = Theme.Font(9f);
        AutoScaleMode = AutoScaleMode.Dpi;

        var title = UiFactory.Label("操作员登录", 13f, Theme.Text, FontStyle.Bold);
        title.Location = new Point(24, 18);

        var hint = UiFactory.Label("账号存于 SQLite（PBKDF2 加盐哈希），密码统一 123456", 8f, Theme.TextDim);
        hint.Location = new Point(26, 48);

        var userLabel = UiFactory.Label("账号", 9f, Theme.TextDim);
        userLabel.Location = new Point(26, 88);

        _userBox = UiFactory.TextBox("admin");
        _userBox.Location = new Point(96, 84);
        _userBox.Width = 280;

        var passwordLabel = UiFactory.Label("密码", 9f, Theme.TextDim);
        passwordLabel.Location = new Point(26, 126);

        _passwordBox = UiFactory.TextBox("123456");
        _passwordBox.Location = new Point(96, 122);
        _passwordBox.Width = 280;
        _passwordBox.PasswordChar = '●';

        _errorLabel = UiFactory.Label(string.Empty, 8.5f, Theme.Critical);
        _errorLabel.Location = new Point(96, 154);

        var okButton = UiFactory.Button("登录", true);
        okButton.Location = new Point(196, 190);
        okButton.Click += OnLoginClick;

        var cancelButton = UiFactory.Button("取消");
        cancelButton.Location = new Point(292, 190);
        cancelButton.Click += (_, _) => DialogResult = DialogResult.Cancel;

        var accounts = UiFactory.Label(
            "演示账号：admin 管理员 · engineer 工程师 · operator 操作员 · viewer 观察员",
            7.5f,
            Theme.TextDim);
        accounts.Location = new Point(26, 240);

        AcceptButton = okButton;
        CancelButton = cancelButton;

        Controls.AddRange(new Control[]
        {
            title, hint, userLabel, _userBox, passwordLabel, _passwordBox, _errorLabel, okButton, cancelButton, accounts
        });
    }

    private void OnLoginClick(object? sender, EventArgs e)
    {
        var result = _runtime.Login(_userBox.Text.Trim(), _passwordBox.Text);
        if (result.Ok)
        {
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        _errorLabel.Text = result.Message;
        _passwordBox.SelectAll();
        _passwordBox.Focus();
    }
}
