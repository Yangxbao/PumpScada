namespace PumpScada.Core.Models;

/// <summary>
/// 智慧加压站 Modbus 保持寄存器地址表（从机地址 1，功能码 03/06）。
/// 约定：0~33 为采集区（含命令回读），20~32 为控制命令区（可写）。
/// 现场扩设备时只在这里加常量，再同步 tags.json 即可。
/// </summary>
public static class RegisterMap
{
    // ---------- 采集区 ----------
    public const ushort InletPressure = 0;      // 0.01 bar
    public const ushort OutletPressure = 1;     // 0.01 bar
    public const ushort InletTemp1 = 2;         // 0.01 ℃
    public const ushort InletTemp2 = 3;         // 0.01 ℃
    public const ushort OutletTemp = 4;         // 0.01 ℃
    public const ushort Tank1Level = 5;         // 0.01 m
    public const ushort Tank1Pressure = 6;      // 0.01 bar
    public const ushort Tank2Level = 7;         // 0.01 m
    public const ushort Tank2Pressure = 8;      // 0.01 bar
    public const ushort Pump1State = 9;         // 0 停止 / 1 运行 / 2 故障
    public const ushort Pump2State = 10;
    public const ushort CircPump1State = 11;
    public const ushort CircPump2State = 12;
    public const ushort InletValveState = 13;   // 0 关 / 1 开
    public const ushort OutletValveState = 14;
    public const ushort FlowRate = 15;          // 0.1 m³/h
    public const ushort Pump1Hours = 16;        // 1 h
    public const ushort Pump2Hours = 17;

    // ---------- 扩展设备（v3 扩容：3 泵 3 罐 + 稳压罐 + 泄压阀） ----------
    public const ushort Tank3Level = 18;        // 0.01 m
    public const ushort Tank3Pressure = 19;     // 0.01 bar
    public const ushort Pump3State = 26;
    public const ushort CircPump3State = 27;
    public const ushort ManifoldPressure = 28;  // 稳压罐/出水母管压力 0.01 bar
    public const ushort SurgeFlag = 29;         // 1 = 水锤冲击中
    public const ushort Pump3Hours = 33;

    // ---------- v4：高区 + 消防两个分区 ----------
    public const ushort Tank4Level = 34;        // 4#高区水箱 0.01 m
    public const ushort Tank4Pressure = 35;     // 0.01 bar
    public const ushort Tank5Level = 36;        // 5#消防水箱 0.01 m
    public const ushort Tank5Pressure = 37;     // 0.01 bar
    public const ushort Pump4State = 38;        // 4#高区加压泵
    public const ushort Pump4Hours = 39;
    public const ushort Pump5State = 40;        // 5#消防泵
    public const ushort Pump5Hours = 41;
    public const ushort HighZonePressure = 42;  // 高区管网压力 0.01 bar

    // ---------- 控制命令区（上位机写入，PLC 回读执行结果） ----------
    public const ushort CmdPump1 = 20;
    public const ushort CmdPump2 = 21;
    public const ushort CmdCircPump1 = 22;
    public const ushort CmdCircPump2 = 23;
    public const ushort CmdInletValve = 24;
    public const ushort CmdOutletValve = 25;
    public const ushort CmdPump3 = 30;
    public const ushort CmdCircPump3 = 31;
    public const ushort CmdReliefValve = 32;    // 泄压阀：水锤时手动泄压
    public const ushort CmdPump4 = 43;          // 4#高区加压泵
    public const ushort CmdPump5 = 44;          // 5#消防泵
    public const ushort CmdHighValve = 45;      // 高区出水阀
    public const ushort CmdFireValve = 46;      // 消防出水阀

    /// <summary>一次轮询读取的寄存器块，地址必须连续。</summary>
    public const ushort BlockStart = 0;

    public const ushort BlockCount = 47;

    public const int PumpStopped = 0;
    public const int PumpRunning = 1;
    public const int PumpFault = 2;
}
