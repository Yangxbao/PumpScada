using PumpScada.Core.Models;

namespace PumpScada.Core.Simulation;

/// <summary>
/// 加压站工艺仿真核心。
/// 它只维护一块寄存器区，按物料平衡 + 一阶惯性做简化计算。
/// 因此既可以被进程内仿真客户端直接读写，也可以被 Modbus 从站包装成真实的 502 端口设备，
/// 这样"没有 PLC"和"有 PLC"跑的是同一套上位机代码。
/// </summary>
public sealed class PumpStationSimulator
{
    /// <summary>水箱满量程（m），对应仪表量程 0~3。</summary>
    public const double TankFullScale = 3.0;

    private static readonly Dictionary<ushort, double> Scales = new()
    {
        [RegisterMap.InletPressure] = 100,
        [RegisterMap.OutletPressure] = 100,
        [RegisterMap.InletTemp1] = 100,
        [RegisterMap.InletTemp2] = 100,
        [RegisterMap.OutletTemp] = 100,
        [RegisterMap.Tank1Level] = 100,
        [RegisterMap.Tank1Pressure] = 100,
        [RegisterMap.Tank2Level] = 100,
        [RegisterMap.Tank2Pressure] = 100,
        [RegisterMap.FlowRate] = 10
    };

    private readonly ushort[] _registers = new ushort[128];
    private readonly Random _random = new(20240601);
    private readonly object _sync = new();

    private double _tank1 = 1.62;
    private double _tank2 = 1.35;
    private double _inletTemp1 = 22.53;
    private double _inletTemp2 = 24.85;
    private double _outletTemp = 26.27;
    private double _inletPressure = 1.98;
    private double _outletPressure = 3.55;
    private double _flow;
    private double _pump1Hours;
    private double _pump2Hours;
    private int _pump1FaultTimer;
    private int _pump2FaultTimer;
    private int _circ1FaultTimer;
    private int _circ2FaultTimer;

    public PumpStationSimulator()
    {
        _registers[RegisterMap.CmdInletValve] = 1;
        _registers[RegisterMap.CmdOutletValve] = 1;
        _registers[RegisterMap.CmdPump1] = 1;
        _registers[RegisterMap.CmdPump2] = 0;
        _registers[RegisterMap.CmdCircPump1] = 1;
        _registers[RegisterMap.CircPump1State] = 0;
        _registers[RegisterMap.CircPump2State] = 0;
        PushToRegisters();
    }

    /// <summary>寄存器区，索引即寄存器地址。</summary>
    public ushort[] Registers => _registers;

    /// <summary>外部读写寄存器区时用它加锁，保证一帧数据不会读到"算了一半"的状态。</summary>
    public object SyncRoot => _sync;

    /// <summary>推进仿真，seconds 建议 0.1~1 秒；内部做限幅，防止调试时一次跳太大。</summary>
    public void Step(double seconds)
    {
        if (seconds <= 0) return;
        seconds = Math.Min(seconds, 2.0);

        lock (_sync)
        {
            bool pump1 = _registers[RegisterMap.CmdPump1] == 1;
            bool pump2 = _registers[RegisterMap.CmdPump2] == 1;
            bool circ1 = _registers[RegisterMap.CmdCircPump1] == 1;
            bool circ2 = _registers[RegisterMap.CmdCircPump2] == 1;
            bool inletValve = _registers[RegisterMap.CmdInletValve] == 1;
            bool outletValve = _registers[RegisterMap.CmdOutletValve] == 1;

            // 故障中的设备不接受启动命令
            if (TickFault(ref _pump1FaultTimer, RegisterMap.CmdPump1, RegisterMap.Pump1State)) pump1 = false;
            if (TickFault(ref _pump2FaultTimer, RegisterMap.CmdPump2, RegisterMap.Pump2State)) pump2 = false;
            if (TickFault(ref _circ1FaultTimer, RegisterMap.CmdCircPump1, RegisterMap.CircPump1State)) circ1 = false;
            if (TickFault(ref _circ2FaultTimer, RegisterMap.CmdCircPump2, RegisterMap.CircPump2State)) circ2 = false;

            // 干转保护：液位过低，循环泵跳闸
            if (circ1 && _tank1 < 0.12)
            {
                _registers[RegisterMap.CmdCircPump1] = 0;
                circ1 = false;
                _circ1FaultTimer = 6;
            }

            if (circ2 && _tank2 < 0.12)
            {
                _registers[RegisterMap.CmdCircPump2] = 0;
                circ2 = false;
                _circ2FaultTimer = 6;
            }

            // 进水泵偶发跳闸，演示"设备故障"报警
            if (pump1 && _random.NextDouble() < 0.002 * seconds) { _registers[RegisterMap.CmdPump1] = 0; _pump1FaultTimer = 5; }
            if (pump2 && _random.NextDouble() < 0.002 * seconds) { _registers[RegisterMap.CmdPump2] = 0; _pump2FaultTimer = 5; }

            // 物料平衡：两台水箱接同一根进/出水总管，进出水按 50/50 分配；
            // 液位接近满/空时用浮球阀特性自动限流，避免模型一直顶到极限。
            double inflow = inletValve ? (pump1 ? 50 : 0) + (pump2 ? 50 : 0) : 0;
            double outflow = outletValve ? (circ1 ? 45 : 0) + (circ2 ? 45 : 0) : 0;

            double net1 = inflow * 0.5 * FillFactor(_tank1) - outflow * 0.5 * DrainFactor(_tank1);
            double net2 = inflow * 0.5 * FillFactor(_tank2) - outflow * 0.5 * DrainFactor(_tank2);

            _tank1 = Math.Clamp(_tank1 + net1 * 0.0016 * seconds, 0, TankFullScale);
            _tank2 = Math.Clamp(_tank2 + net2 * 0.0016 * seconds, 0, TankFullScale);

            // 出口压力：静扬程 + 运行泵叠加，一阶惯性跟随，避免数值突跳
            double targetOutlet = 1.55
                                  + (circ1 ? 1.45 : 0)
                                  + (circ2 ? 1.45 : 0)
                                  + _tank1 * 0.25
                                  + _tank2 * 0.12;
            _outletPressure += (targetOutlet - _outletPressure) * Math.Min(1, 0.35 * seconds);
            _outletPressure = Math.Clamp(_outletPressure + Noise(0.012), 0, 9.99);

            // 进口压力：开泵越多抽吸越厉害
            double targetInlet = 2.05 - (pump1 ? 0.10 : 0) - (pump2 ? 0.22 : 0);
            _inletPressure += (targetInlet - _inletPressure) * Math.Min(1, 0.5 * seconds);
            _inletPressure = Math.Clamp(_inletPressure + Noise(0.010), 0, 9.99);

            double targetFlow = outletValve ? (inflow + (circ1 ? 45 : 0) + (circ2 ? 45 : 0)) / 2.0 : 0;
            _flow += (targetFlow - _flow) * Math.Min(1, 0.5 * seconds);
            _flow = Math.Clamp(_flow + Noise(0.4), 0, 200);

            // 温度：环境温度 + 负荷温升，缓慢随机游走
            double load = (_flow / 100.0) * 3.0;
            _inletTemp1 = Math.Clamp(Walk(_inletTemp1, 22.5 + load, seconds, 0.05), 0, 99);
            _inletTemp2 = Math.Clamp(Walk(_inletTemp2, 24.8 + load, seconds, 0.05), 0, 99);
            _outletTemp = Math.Clamp(Walk(_outletTemp, _inletTemp1 + 3.6 + load * 0.6, seconds, 0.06), 0, 120);

            if (pump1) _pump1Hours += seconds / 3600.0;
            if (pump2) _pump2Hours += seconds / 3600.0;

            PushToRegisters();
        }
    }

    private bool TickFault(ref int timer, ushort commandRegister, ushort stateRegister)
    {
        if (timer <= 0) return false;

        timer--;
        _registers[stateRegister] = RegisterMap.PumpFault;
        _registers[commandRegister] = 0;   // 故障期间不接受启动命令，需要先复位
        return true;
    }

    private void PushToRegisters()
    {
        SetScaled(RegisterMap.InletPressure, _inletPressure);
        SetScaled(RegisterMap.OutletPressure, _outletPressure);
        SetScaled(RegisterMap.InletTemp1, _inletTemp1);
        SetScaled(RegisterMap.InletTemp2, _inletTemp2);
        SetScaled(RegisterMap.OutletTemp, _outletTemp);
        SetScaled(RegisterMap.Tank1Level, _tank1);
        SetScaled(RegisterMap.Tank1Pressure, 0.55 + _tank1 * 0.68);
        SetScaled(RegisterMap.Tank2Level, _tank2);
        SetScaled(RegisterMap.Tank2Pressure, 0.50 + _tank2 * 0.66);
        SetScaled(RegisterMap.FlowRate, _flow);

        SetState(RegisterMap.Pump1State, RegisterMap.CmdPump1);
        SetState(RegisterMap.Pump2State, RegisterMap.CmdPump2);
        SetState(RegisterMap.CircPump1State, RegisterMap.CmdCircPump1);
        SetState(RegisterMap.CircPump2State, RegisterMap.CmdCircPump2);
        SetState(RegisterMap.InletValveState, RegisterMap.CmdInletValve);
        SetState(RegisterMap.OutletValveState, RegisterMap.CmdOutletValve);

        _registers[RegisterMap.Pump1Hours] = (ushort)Math.Min(65535, _pump1Hours);
        _registers[RegisterMap.Pump2Hours] = (ushort)Math.Min(65535, _pump2Hours);
    }

    private void SetState(ushort stateAddress, ushort commandAddress)
    {
        // 故障状态由 TickFault 维护，这里只在非故障时同步启停
        if (_registers[stateAddress] == RegisterMap.PumpFault) return;
        _registers[stateAddress] = (ushort)(_registers[commandAddress] == 1 ? 1 : 0);
    }

    private void SetScaled(ushort address, double engineeringValue)
    {
        var scale = Scales.TryGetValue(address, out var s) ? s : 100.0;
        var raw = Math.Round(engineeringValue * scale);
        _registers[address] = (ushort)Math.Clamp(raw, 0, ushort.MaxValue);
    }

    private double Noise(double amplitude) => (_random.NextDouble() - 0.5) * 2 * amplitude;

    /// <summary>浮球阀特性：接近满液位时自动关小进水，防止溢出。</summary>
    private static double FillFactor(double level)
        => level <= 2.5 ? 1.0 : Math.Clamp((TankFullScale - level) / (TankFullScale - 2.5), 0, 1);

    /// <summary>液位越低泵的抽水量越小，模拟吸入口汽蚀。</summary>
    private static double DrainFactor(double level)
        => Math.Clamp(level / 0.9, 0.15, 1.0);

    private double Walk(double current, double target, double seconds, double noise)
        => current + (target - current) * Math.Min(1, 0.08 * seconds) + Noise(noise * seconds);
}

