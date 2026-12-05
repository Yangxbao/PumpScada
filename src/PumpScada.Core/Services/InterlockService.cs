using PumpScada.Core.Models;

namespace PumpScada.Core.Services;

/// <summary>联锁校验结果。Allow=false 时 Reason 直接弹给操作员看。</summary>
public readonly record struct InterlockResult(bool Allow, string Reason)
{
    public static InterlockResult Ok() => new(true, string.Empty);

    public static InterlockResult Deny(string reason) => new(false, reason);
}

/// <summary>
/// 工艺联锁：真实加压站里，泵的启停不是随便点的，
/// 液位不够会汽蚀、阀门没开会憋泵、并泵会冲击管网。
/// 这些规则放在服务层，界面上的按钮只是个入口。
/// </summary>
public sealed class InterlockService
{
    /// <summary>循环泵允许启动的最低液位（m）。</summary>
    public double MinTankLevel { get; set; } = 0.6;

    /// <summary>出口压力上限（bar），超过则不允许再启泵。</summary>
    public double MaxOutletPressure { get; set; } = 6.0;

    /// <summary>水箱满液位阈值（m），三罐全满则禁止再进水。</summary>
    public double HighTankLevel { get; set; } = 2.85;

    /// <summary>循环泵 → 所属水箱。</summary>
    private static readonly Dictionary<string, string> CircTankMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CircPump1"] = "Tank1.Level",
        ["CircPump2"] = "Tank2.Level",
        ["CircPump3"] = "Tank3.Level"
    };

    private static readonly string[] AllTanks = { "Tank1.Level", "Tank2.Level", "Tank3.Level" };
    private static readonly string[] AllCirc = { "CircPump1.State", "CircPump2.State", "CircPump3.State" };

    public InterlockResult Check(string deviceKey, bool turnOn, IReadOnlyDictionary<string, double> snapshot)
    {
        if (!turnOn) return InterlockResult.Ok();

        double Value(string tag) => snapshot.TryGetValue(tag, out var v) ? v : 0;

        // 进水泵：进水阀必须开，且不能三罐全满
        if (deviceKey.StartsWith("Pump", StringComparison.OrdinalIgnoreCase))
        {
            if (Value("InletValve.State") < 0.5)
            {
                return InterlockResult.Deny("进水阀未打开，启动进水泵会抽空管道");
            }

            if (AllTanks.All(t => Value(t) > HighTankLevel))
            {
                return InterlockResult.Deny("三座水箱均已接近满液位，禁止继续进水");
            }

            return InterlockResult.Ok();
        }

        // 循环泵：自身水箱液位、并泵压力、出水阀三个条件
        if (CircTankMap.TryGetValue(deviceKey, out var tankTag))
        {
            var level = Value(tankTag);
            if (level < MinTankLevel)
            {
                return InterlockResult.Deny($"{tankTag.Replace(".Level", "")} 液位 {level:F2} m 低于 {MinTankLevel:F2} m，启动会汽蚀");
            }

            var othersRunning = AllCirc.Where(t => !t.StartsWith(deviceKey, StringComparison.OrdinalIgnoreCase)).Any(t => Value(t) > 0.5);
            if (othersRunning && Value("Outlet.Pressure") > MaxOutletPressure)
            {
                return InterlockResult.Deny($"出口压力 {Value("Outlet.Pressure"):F2} bar 已超限，禁止并泵");
            }

            if (Value("OutletValve.State") < 0.5)
            {
                return InterlockResult.Deny("出水阀未打开，启动循环泵会憋压");
            }

            return InterlockResult.Ok();
        }

        // 4# 高区泵：母管要有压、屋顶水箱不能满、高区阀要开
        if (deviceKey.Equals("Pump4", StringComparison.OrdinalIgnoreCase))
        {
            if (Value("Outlet.Pressure") < 1.2)
            {
                return InterlockResult.Deny("出水母管压力不足，高区泵会抽空");
            }

            if (Value("Tank4.Level") > HighTankLevel)
            {
                return InterlockResult.Deny("4#高区水箱已满，禁止继续补水");
            }

            if (Value("HighValve.State") < 0.5)
            {
                return InterlockResult.Deny("高区阀未打开，启动高区泵会憋压");
            }

            return InterlockResult.Ok();
        }

        // 5# 消防泵：消防水位必须高于吸水口，否则泵会空转烧机封
        if (deviceKey.Equals("Pump5", StringComparison.OrdinalIgnoreCase))
        {
            if (Value("Tank5.Level") < 0.6)
            {
                return InterlockResult.Deny($"消防水箱液位 {Value("Tank5.Level"):F2} m 低于 0.60 m，消防泵禁止启动");
            }

            if (Value("FireValve.State") < 0.5)
            {
                return InterlockResult.Deny("消防阀未打开，启动消防泵无处排水");
            }

            return InterlockResult.Ok();
        }

        if (deviceKey == "OutletValve")
        {
            // 允许关阀，但要在审计里留痕；这里不拦，避免操作员无法紧急隔离
            return InterlockResult.Ok();
        }

        return InterlockResult.Ok();
    }
}

