namespace PumpScada.Core.Models;

/// <summary>
/// 设备运行台账：累计运行小时、启停次数、故障次数。
/// 这些数据在真实项目里用来做检修计划（比如泵运行满 2000h 提醒保养），
/// 所以必须持久化，不能只放在内存里。
/// </summary>
public sealed class DeviceRuntime
{
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string TagId { get; set; } = string.Empty;

    /// <summary>累计运行秒数（数据库里存秒，显示时换算成小时）。</summary>
    public double TotalSeconds { get; set; }

    public int StartCount { get; set; }

    public int FaultCount { get; set; }

    public DateTime? LastStart { get; set; }

    public DateTime? LastStop { get; set; }

    /// <summary>当前是否运行（由快照状态推导，不落库）。</summary>
    public bool IsRunning { get; set; }

    /// <summary>当前状态原始值 0/1/2。</summary>
    public int StateValue { get; set; }

    public double TotalHours => TotalSeconds / 3600.0;

    /// <summary>保养预警：按 2000 小时一档。</summary>
    public bool MaintenanceDue => TotalHours >= 2000;

    public string MaintenanceText => MaintenanceDue
        ? "到期，安排保养"
        : $"剩余 {(2000 - TotalHours):F0} h";

    public string StateText => StateValue switch
    {
        1 => "运行",
        2 => "故障",
        _ => "停止"
    };
}
