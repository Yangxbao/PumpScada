namespace PumpScada.Core.Models;

/// <summary>
/// 班次统计。加压站考核的是"千吨水电耗"和"班处理水量"，
/// 所以按班次把瞬时流量积分成水量，再按运行泵功率估算电耗。
/// </summary>
public sealed class ShiftSummary
{
    public string ShiftName { get; set; } = string.Empty;

    public DateTime Start { get; set; }

    public DateTime End { get; set; }

    /// <summary>累计处理水量 m³（瞬时流量对时间积分）。</summary>
    public double Volume { get; set; }

    /// <summary>估算电耗 kWh。</summary>
    public double EnergyKwh { get; set; }

    /// <summary>泵累计运行小时（本班次）。</summary>
    public double PumpHours { get; set; }

    public double AverageFlow => Duration.TotalHours > 0 ? Volume / Duration.TotalHours : 0;

    /// <summary>吨水电耗 kWh/m³，水务行业核心指标。</summary>
    public double SpecificEnergy => Volume > 0.01 ? EnergyKwh / Volume : 0;

    public TimeSpan Duration => End > Start ? End - Start : TimeSpan.Zero;

    public string RangeText => $"{Start:MM-dd HH:mm} ~ {End:HH:mm}";

    public string VolumeText => $"{Volume:F1} m³";

    public string EnergyText => $"{EnergyKwh:F2} kWh";

    public string SpecificText => $"{SpecificEnergy:F3} kWh/m³";
}
