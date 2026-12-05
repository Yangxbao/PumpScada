using PumpScada.Core.Models;

namespace PumpScada.Core.Services;

/// <summary>
/// 控制服务：界面上任何一次"启停"都必须经过这里，顺序是
/// 权限校验 → 工艺联锁 → 下发写入 → 审计留痕。
/// 这样即使有人绕过界面直接调服务，也跳不过联锁。
/// </summary>
public sealed class ControlService
{
    private readonly DataAcquisitionService _acquisition;
    private readonly UserService _users;
    private readonly InterlockService _interlock;
    private readonly AuditService _audit;
    private readonly Func<IReadOnlyDictionary<string, double>> _snapshot;

    public ControlService(
        DataAcquisitionService acquisition,
        UserService users,
        InterlockService interlock,
        AuditService audit,
        Func<IReadOnlyDictionary<string, double>> snapshot)
    {
        _acquisition = acquisition;
        _users = users;
        _interlock = interlock;
        _audit = audit;
        _snapshot = snapshot;
    }

    public async Task<(bool Ok, string Message)> SetDeviceAsync(
        string deviceKey, string deviceName, ushort address, bool turnOn)
    {
        var action = $"{deviceName} {(turnOn ? "启动" : "停止")}";
        var user = _users.Current?.UserName ?? "anonymous";

        if (!_users.Can(Permission.OperateDevice))
        {
            _audit.Write(AuditCategory.Operation, action, "权限不足：需要操作员及以上角色", false);
            return (false, "当前账号没有操作权限，请用操作员及以上账号登录");
        }

        var interlock = _interlock.Check(deviceKey, turnOn, _snapshot());
        if (!interlock.Allow)
        {
            _audit.Write(AuditCategory.Operation, action, $"联锁拒绝：{interlock.Reason}", false);
            return (false, $"联锁禁止：{interlock.Reason}");
        }

        try
        {
            await _acquisition.WriteCommandAsync(address, turnOn);
            _audit.Write(AuditCategory.Operation, action, $"寄存器 {address} = {(turnOn ? 1 : 0)}（{user}）");
            return (true, $"{action} 指令已下发");
        }
        catch (Exception ex)
        {
            _audit.Write(AuditCategory.Operation, action, $"下发失败：{ex.Message}", false);
            return (false, $"下发失败：{ex.Message}");
        }
    }
}
