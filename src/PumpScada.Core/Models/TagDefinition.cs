namespace PumpScada.Core.Models;

/// <summary>
/// 数据点（Tag）定义：把 PLC 的一个保持寄存器映射成一个带量纲的工程值。
/// 整个上位机只认 TagId，不认寄存器地址，换 PLC 或改地址时只改 tags.json。
/// </summary>
public sealed class TagDefinition
{
    /// <summary>唯一标识，代码里引用它，例如 "Tank1.Level"。</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>界面显示名，例如 "1#水箱液位"。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>单位，例如 "m"、"bar"、"℃"。</summary>
    public string Unit { get; set; } = string.Empty;

    /// <summary>保持寄存器地址（从 0 开始）。</summary>
    public ushort Address { get; set; }

    /// <summary>工程值 = 原始值 * Scale + Offset。</summary>
    public double Scale { get; set; } = 1;

    public double Offset { get; set; }

    /// <summary>显示小数位。</summary>
    public int Decimals { get; set; } = 2;

    /// <summary>仪表量程下限。</summary>
    public double Min { get; set; }

    /// <summary>仪表量程上限。</summary>
    public double Max { get; set; } = 100;

    /// <summary>是否参与报警判断。</summary>
    public bool AlarmEnabled { get; set; } = true;

    public double? LowLow { get; set; }
    public double? Low { get; set; }
    public double? High { get; set; }
    public double? HighHigh { get; set; }

    /// <summary>报警死区，防止数值在阈值附近抖动导致反复报警。</summary>
    public double Deadband { get; set; } = 0.02;

    /// <summary>
    /// 开关量取值文本，例如 { "0": "停止", "1": "运行", "2": "故障" }。
    /// 不为空时界面按状态显示，而不是显示数字。
    /// </summary>
    public Dictionary<string, string>? States { get; set; }

    /// <summary>是否开关量（开关量不做量程换算）。</summary>
    public bool IsState => States is { Count: > 0 };

    public double ToEngineering(ushort raw) => IsState ? raw : raw * Scale + Offset;

    public ushort ToRaw(double value)
    {
        if (IsState) return (ushort)Math.Round(value);
        var raw = Math.Round((value - Offset) / Scale);
        return (ushort)Math.Clamp(raw, 0, ushort.MaxValue);
    }

    public string Format(double value) => IsState ? GetStateText(value) : value.ToString("F" + Decimals);

    public string GetStateText(double value)
    {
        if (States is null) return value.ToString("F0");
        var key = ((int)Math.Round(value)).ToString();
        return States.TryGetValue(key, out var text) ? text : key;
    }

    /// <summary>按量程把值换算成 0~1 的比例，用于液位、进度条等。</summary>
    public double ToRatio(double value)
    {
        var span = Max - Min;
        if (Math.Abs(span) < double.Epsilon) return 0;
        return Math.Clamp((value - Min) / span, 0, 1);
    }
}
