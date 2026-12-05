using PumpScada.Controls;

namespace PumpScada.App;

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
        Size = new Size(400, 250);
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

        var hint = UiFactory.Label("控制设备前需要登录，演示账号 admin / 123456", 8f, Theme.TextDim);
        hint.Location = new Point(26, 48);

        var userLabel = UiFactory.Label("账号", 9f, Theme.TextDim);
        userLabel.Location = new Point(26, 84);

        _userBox = UiFactory.TextBox("admin");
        _userBox.Location = new Point(96, 80);
        _userBox.Width = 250;

        var passwordLabel = UiFactory.Label("密码", 9f, Theme.TextDim);
        passwordLabel.Location = new Point(26, 122);

        _passwordBox = UiFactory.TextBox("123456");
        _passwordBox.Location = new Point(96, 118);
        _passwordBox.Width = 250;
        _passwordBox.PasswordChar = '●';

        _errorLabel = UiFactory.Label(string.Empty, 8.5f, Theme.Critical);
        _errorLabel.Location = new Point(96, 152);

        var okButton = UiFactory.Button("登录", true);
        okButton.Location = new Point(180, 180);
        okButton.Click += OnLoginClick;

        var cancelButton = UiFactory.Button("取消");
        cancelButton.Location = new Point(272, 180);
        cancelButton.Click += (_, _) => DialogResult = DialogResult.Cancel;

        AcceptButton = okButton;
        CancelButton = cancelButton;

        Controls.AddRange(new Control[] { title, hint, userLabel, _userBox, passwordLabel, _passwordBox, _errorLabel, okButton, cancelButton });
    }

    private void OnLoginClick(object? sender, EventArgs e)
    {
        if (_runtime.Login(_userBox.Text.Trim(), _passwordBox.Text))
        {
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        _errorLabel.Text = "账号或密码错误。";
        _passwordBox.SelectAll();
        _passwordBox.Focus();
    }
}
