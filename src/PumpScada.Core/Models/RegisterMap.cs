namespace PumpScada.Core.Models;

/// <summary>
/// 智慧加压站 Modbus 保持寄存器地址表（从机地址 1，功能码 03/06）。
/// 约定：0~29 为采集区（只读），20~29 为控制命令区（可写），100~ 预留扩展。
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

    // ---------- 控制命令区（上位机写入，PLC 回读执行结果） ----------
    public const ushort CmdPump1 = 20;
    public const ushort CmdPump2 = 21;
    public const ushort CmdCircPump1 = 22;
    public const ushort CmdCircPump2 = 23;
    public const ushort CmdInletValve = 24;
    public const ushort CmdOutletValve = 25;

    /// <summary>一次轮询读取的寄存器块，地址必须连续。</summary>
    public const ushort BlockStart = 0;

    public const ushort BlockCount = 30;

    public const int PumpStopped = 0;
    public const int PumpRunning = 1;
    public const int PumpFault = 2;
}
