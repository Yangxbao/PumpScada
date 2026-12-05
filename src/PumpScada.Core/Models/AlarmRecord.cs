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

    public string LevelText => Level switch
    {
        AlarmLevel.Critical => "紧急",
        AlarmLevel.High => "高限",
        AlarmLevel.Low => "低限",
        _ => "提示"
    };

    public string ValueText => Unit.Length == 0 ? Value.ToString("F2") : $"{Value:F2} {Unit}";
}
