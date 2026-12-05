namespace PumpScada.Core.Models;

public enum AuditCategory
{
    Login,
    Operation,
    Config,
    Alarm,
    System
}

/// <summary>
/// 操作审计记录。制药、水务这类行业要求"谁在什么时候动了什么"可追溯，
/// 所以每条写库操作都要留痕，且只能追加不能改。
/// </summary>
public sealed class AuditEntry
{
    public long DbId { get; set; }

    public DateTime Time { get; set; } = DateTime.Now;

    public string User { get; set; } = "system";

    public AuditCategory Category { get; set; }

    public string Action { get; set; } = string.Empty;

    public string Detail { get; set; } = string.Empty;

    public bool Success { get; set; } = true;

    public string CategoryText => Category switch
    {
        AuditCategory.Login => "登录",
        AuditCategory.Operation => "操作",
        AuditCategory.Config => "配置",
        AuditCategory.Alarm => "报警",
        _ => "系统"
    };

    public string TimeText => Time.ToString("MM-dd HH:mm:ss");

    public string ResultText => Success ? "成功" : "失败";
}
