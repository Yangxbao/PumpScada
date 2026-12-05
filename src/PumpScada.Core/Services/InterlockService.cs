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
/// 液位不够会汽蚀、阀门没开会憋泵、两台泵同时启动会冲击电网。
/// 这些规则放在服务层，界面上的按钮只是个入口。
/// </summary>
public sealed class InterlockService
{
    /// <summary>循环泵允许启动的最低液位（m）。</summary>
    public double MinTankLevel { get; set; } = 0.6;

    /// <summary>出口压力上限（bar），超过则不允许再启泵。</summary>
    public double MaxOutletPressure { get; set; } = 6.0;

    public InterlockResult Check(string deviceKey, bool turnOn, IReadOnlyDictionary<string, double> snapshot)
    {
        if (!turnOn) return InterlockResult.Ok();

        double Value(string tag) => snapshot.TryGetValue(tag, out var v) ? v : 0;

        switch (deviceKey)
        {
            case "Pump1":
            case "Pump2":
            {
                if (Value("InletValve.State") < 0.5)
                {
                    return InterlockResult.Deny("进水阀未打开，启动进水泵会抽空管道");
                }

                if (Value("Tank1.Level") > 2.85 && Value("Tank2.Level") > 2.85)
                {
                    return InterlockResult.Deny("两台水箱均已接近满液位，禁止继续进水");
                }

                break;
            }

            case "CircPump1":
            {
                if (Value("Tank1.Level") < MinTankLevel)
                {
                    return InterlockResult.Deny($"1#水箱液位 {Value("Tank1.Level"):F2} m 低于 {MinTankLevel:F2} m，启动会汽蚀");
                }

                if (Value("CircPump2.State") > 0.5 && Value("Outlet.Pressure") > MaxOutletPressure)
                {
                    return InterlockResult.Deny($"出口压力 {Value("Outlet.Pressure"):F2} bar 已超限，禁止并泵");
                }

                if (Value("OutletValve.State") < 0.5)
                {
                    return InterlockResult.Deny("出水阀未打开，启动循环泵会憋压");
                }

                break;
            }

            case "CircPump2":
            {
                if (Value("Tank2.Level") < MinTankLevel)
                {
                    return InterlockResult.Deny($"2#水箱液位 {Value("Tank2.Level"):F2} m 低于 {MinTankLevel:F2} m，启动会汽蚀");
                }

                if (Value("CircPump1.State") > 0.5 && Value("Outlet.Pressure") > MaxOutletPressure)
                {
                    return InterlockResult.Deny($"出口压力 {Value("Outlet.Pressure"):F2} bar 已超限，禁止并泵");
                }

                if (Value("OutletValve.State") < 0.5)
                {
                    return InterlockResult.Deny("出水阀未打开，启动循环泵会憋压");
                }

                break;
            }

            case "OutletValve":
            {
                if (Value("CircPump1.State") > 0.5 || Value("CircPump2.State") > 0.5)
                {
                    // 允许关阀，但要在审计里留痕；这里不拦，避免操作员无法紧急隔离
                    return InterlockResult.Ok();
                }

                break;
            }
        }

        return InterlockResult.Ok();
    }
}
