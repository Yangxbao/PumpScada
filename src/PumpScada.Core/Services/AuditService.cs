using PumpScada.Core.Models;

namespace PumpScada.Core.Services;

/// <summary>
/// 审计服务：所有改变设备状态或配置的动作都要走这里。
/// 设计原则是"只写不改"——出了问题能还原当时的操作序列。
/// </summary>
public sealed class AuditService
{
    private readonly HistoryRepository _repository;
    private readonly UserService _users;

    public AuditService(HistoryRepository repository, UserService users)
    {
        _repository = repository;
        _users = users;
    }

    public event EventHandler<AuditEntry>? Written;

    public void Write(AuditCategory category, string action, string detail, bool success = true)
    {
        var entry = new AuditEntry
        {
            Time = DateTime.Now,
            User = _users.Current?.UserName ?? "anonymous",
            Category = category,
            Action = action,
            Detail = detail,
            Success = success
        };

        try
        {
            _repository.InsertAudit(entry);
        }
        catch
        {
            // 审计写失败不能拖垮生产流程，但要在界面日志里体现（由调用方兜底）
        }

        Written?.Invoke(this, entry);
    }

    public IReadOnlyList<AuditEntry> Query(DateTime from, DateTime to, int limit = 300)
        => _repository.QueryAudit(from, to, limit);
}
