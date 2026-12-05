namespace PumpScada.Core.Models;

public enum AlarmLevel
{
    Info = 0,
    Low = 1,
    High = 2,
    Critical = 3
}

/// <summary>
/// 一条报警记录。Active = true 表示当前仍然存在，ClearedAt 有值表示已经恢复。
/// </summary>
public sealed class AlarmRecord
{
    /// <summary>数据库主键，未入库时为 0。</summary>
    public long DbId { get; set; }

    public DateTime Time { get; set; }
    public string TagId { get; set; } = string.Empty;
    public string TagName { get; set; } = string.Empty;
    public AlarmLevel Level { get; set; }
    public string Message { get; set; } = string.Empty;
    public double Value { get; set; }
    public string Unit { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime? ClearedAt { get; set; }

    /// <summary>确认时间。ISA-18.2 里"报警发生"和"操作员确认"是两件事，必须分开记。</summary>
    public DateTime? AckAt { get; set; }

    public string AckUser { get; set; } = string.Empty;

    public bool IsAcknowledged => AckAt.HasValue;

    /// <summary>报警持续时间，用于统计"报警泛滥"。</summary>
    public TimeSpan Duration => (ClearedAt ?? DateTime.Now) - Time;

    public string AckText => AckAt.HasValue ? $"{AckUser} {AckAt:HH:mm:ss}" : "未确认";

    /// <summary>报警状态：活动未确认 / 活动已确认 / 已恢复未确认 / 已关闭。</summary>
    public string StateText => IsActive
        ? (IsAcknowledged ? "活动·已确认" : "活动·未确认")
        : (IsAcknowledged ? "已恢复" : "已恢复·未确认");

    public string LevelText => Level switch
    {
        AlarmLevel.Critical => "紧急",
        AlarmLevel.High => "高限",
        AlarmLevel.Low => "低限",
        _ => "提示"
    };

    public string ValueText => Unit.Length == 0 ? Value.ToString("F2") : $"{Value:F2} {Unit}";
}
