namespace PumpScada.Core.Models;

/// <summary>
/// 角色：真实工控上位机不会只有一个"操作员"，而是按岗位分权。
/// 数值越大权限越高，Can() 里用比较实现"至少需要某级"。
/// </summary>
public enum UserRole
{
    Viewer = 0,    // 只读，盯着看
    Operator = 1,  // 值班操作员，能启停设备、确认报警
    Engineer = 2,  // 工程师，能改点位配置、报警阈值
    Admin = 3      // 管理员，能管账号
}

/// <summary>权限点。界面控件按权限置灰，服务层再校验一次（前端置灰不可信）。</summary>
public enum Permission
{
    ViewData,
    OperateDevice,
    AcknowledgeAlarm,
    EditTagConfig,
    ManageUser
}

public sealed class UserAccount
{
    public long Id { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.Viewer;

    /// <summary>PBKDF2 派生的密码哈希（Base64）。明文密码不落库。</summary>
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>每个账号独立盐值（Base64）。</summary>
    public string Salt { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public DateTime? LastLogin { get; set; }

    public string RoleText => Role switch
    {
        UserRole.Admin => "管理员",
        UserRole.Engineer => "工程师",
        UserRole.Operator => "操作员",
        _ => "观察员"
    };

    public bool Can(Permission permission) => permission switch
    {
        Permission.ViewData => true,
        Permission.OperateDevice => Role >= UserRole.Operator,
        Permission.AcknowledgeAlarm => Role >= UserRole.Operator,
        Permission.EditTagConfig => Role >= UserRole.Engineer,
        Permission.ManageUser => Role >= UserRole.Admin,
        _ => false
    };
}
