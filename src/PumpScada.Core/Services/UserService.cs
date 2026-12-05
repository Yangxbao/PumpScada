using System.Security.Cryptography;
using System.Text;
using PumpScada.Core.Models;

namespace PumpScada.Core.Services;

/// <summary>
/// 账号服务：PBKDF2-SHA256 加盐哈希，明文密码不落库、不进日志。
/// 首次启动自动种入三个演示账号，方便直接体验权限差异。
/// </summary>
public sealed class UserService
{
    private const int Iterations = 60_000;
    private const int KeySize = 32;

    private readonly HistoryRepository _repository;

    public UserService(HistoryRepository repository)
    {
        _repository = repository;
        SeedDefaults();
    }

    public UserAccount? Current { get; private set; }

    public bool IsAuthenticated => Current is not null;

    public event EventHandler<UserAccount?>? CurrentUserChanged;

    public bool Can(Permission permission) => Current?.Can(permission) ?? false;

    public IReadOnlyList<UserAccount> Users => _repository.QueryUsers();

    public (bool Ok, string Message) SignIn(string userName, string password)
    {
        var user = _repository.FindUser(userName);
        if (user is null) return (false, "账号不存在");
        if (!user.Enabled) return (false, "账号已被停用");
        if (!Verify(password, user.PasswordHash, user.Salt)) return (false, "密码错误");

        user.LastLogin = DateTime.Now;
        _repository.TouchUserLogin(user.Id, user.LastLogin.Value);
        Current = user;
        CurrentUserChanged?.Invoke(this, user);
        return (true, $"{user.DisplayName}（{user.RoleText}）登录成功");
    }

    public void SignOut()
    {
        Current = null;
        CurrentUserChanged?.Invoke(this, null);
    }

    public (bool Ok, string Message) CreateUser(string userName, string displayName, string password, UserRole role)
    {
        if (string.IsNullOrWhiteSpace(userName)) return (false, "账号不能为空");
        if (password.Length < 6) return (false, "密码至少 6 位");
        if (_repository.FindUser(userName) is not null) return (false, "账号已存在");

        var (hash, salt) = CreateHash(password);
        _repository.InsertUser(new UserAccount
        {
            UserName = userName.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? userName.Trim() : displayName.Trim(),
            Role = role,
            PasswordHash = hash,
            Salt = salt,
            Enabled = true
        });

        return (true, $"账号 {userName} 已创建");
    }

    public (bool Ok, string Message) ResetPassword(string userName, string newPassword)
    {
        var user = _repository.FindUser(userName);
        if (user is null) return (false, "账号不存在");
        if (newPassword.Length < 6) return (false, "密码至少 6 位");

        var (hash, salt) = CreateHash(newPassword);
        _repository.UpdateUserPassword(user.Id, hash, salt);
        return (true, $"账号 {userName} 密码已重置");
    }

    public (bool Ok, string Message) SetEnabled(string userName, bool enabled)
    {
        var user = _repository.FindUser(userName);
        if (user is null) return (false, "账号不存在");
        if (!enabled && string.Equals(userName, Current?.UserName, StringComparison.OrdinalIgnoreCase))
        {
            return (false, "不能停用当前登录账号");
        }

        _repository.UpdateUserEnabled(user.Id, enabled);
        return (true, $"账号 {userName} 已{(enabled ? "启用" : "停用")}");
    }

    public static (string Hash, string Salt) CreateHash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            KeySize);

        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    public static bool Verify(string password, string hashBase64, string saltBase64)
    {
        if (string.IsNullOrEmpty(hashBase64) || string.IsNullOrEmpty(saltBase64)) return false;

        try
        {
            var salt = Convert.FromBase64String(saltBase64);
            var expected = Convert.FromBase64String(hashBase64);
            var actual = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password),
                salt,
                Iterations,
                HashAlgorithmName.SHA256,
                expected.Length);

            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch
        {
            return false;
        }
    }

    private void SeedDefaults()
    {
        if (_repository.QueryUsers().Count > 0) return;

        var defaults = new (string User, string Display, string Password, UserRole Role)[]
        {
            ("admin", "系统管理员", "123456", UserRole.Admin),
            ("engineer", "工艺工程师", "123456", UserRole.Engineer),
            ("operator", "值班操作员", "123456", UserRole.Operator),
            ("viewer", "只读观察员", "123456", UserRole.Viewer)
        };

        foreach (var item in defaults)
        {
            var (hash, salt) = CreateHash(item.Password);
            _repository.InsertUser(new UserAccount
            {
                UserName = item.User,
                DisplayName = item.Display,
                Role = item.Role,
                PasswordHash = hash,
                Salt = salt,
                Enabled = true
            });
        }
    }
}
