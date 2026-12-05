using PumpScada.Core.Models;

namespace PumpScada.Core.Simulation;

/// <summary>
/// 加压站工艺仿真核心（v3：3 台进水泵 + 3 台循环泵 + 3 座水箱 + 稳压罐 + 泄压阀）。
///
/// 它只维护一块寄存器区，按物料平衡 + 一阶惯性做简化计算，
/// 因此既可以被进程内仿真客户端直接读写，也可以被 Modbus 从站包装成真实的 502 端口设备。
/// 额外提供了三个"工况扰动"：水锤冲击、管网停水、设备跳闸，用来演示报警与联锁。
/// </summary>
public sealed class PumpStationSimulator
{
    /// <summary>水箱满量程（m），对应仪表量程 0~3。</summary>
    public const double TankFullScale = 3.0;
    public const double RoofTankFull = 2.85;   // 4#屋顶水箱（高区）
    public const double FireTankFull = 2.95;   // 5#消防水箱

    /// <summary>单台进水泵额定流量 m³/h。</summary>
    public const double PumpFlow = 50;

    /// <summary>单台循环泵额定流量 m³/h。</summary>
    public const double CircFlow = 45;

    /// <summary>高区加压泵额定流量 m³/h。</summary>
    public const double HighZoneFlow = 32;

    /// <summary>消防泵额定流量 m³/h。</summary>
    public const double FireFlow = 60;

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
        [RegisterMap.Tank3Level] = 100,
        [RegisterMap.Tank3Pressure] = 100,
        [RegisterMap.ManifoldPressure] = 100,
        [RegisterMap.Tank4Level] = 100,
        [RegisterMap.Tank4Pressure] = 100,
        [RegisterMap.Tank5Level] = 100,
        [RegisterMap.Tank5Pressure] = 100,
        [RegisterMap.HighZonePressure] = 100,
        [RegisterMap.FlowRate] = 10
    };

    private readonly ushort[] _registers = new ushort[128];
    private readonly Random _random = new();
    private readonly object _sync = new();

    private double _tank1 = 1.62;
    private double _tank2 = 1.35;
    private double _tank3 = 1.12;
    private double _tank4 = 1.35;      // 4# 高区水箱
    private double _tank5 = 2.62;      // 5# 消防水箱（平时保持满水）
    private double _highZonePressure = 4.05;
    private double _inletTemp1 = 22.53;
    private double _inletTemp2 = 24.85;
    private double _outletTemp = 26.27;
    private double _inletPressure = 1.98;
    private double _outletPressure = 3.55;
    private double _manifoldPressure = 3.70;
    private double _flow;
    private double _pump1Hours;
    private double _pump2Hours;
    private double _pump3Hours;
    private double _pump4Hours;
    private double _pump5Hours;

    private int _pump1FaultTimer;
    private int _pump2FaultTimer;
    private int _pump3FaultTimer;
    private int _circ1FaultTimer;
    private int _circ2FaultTimer;
    private int _circ3FaultTimer;
    private int _pump4FaultTimer;
    private int _pump5FaultTimer;

    // 扰动工况
    private double _surgeRemaining;      // 水锤剩余秒数
    private double _surgeAmplitude;      // 水锤峰值（bar）
    private double _cutoffRemaining;     // 管网停水剩余秒数
    private double _reliefRemaining;     // 泄压阀自动开启剩余秒数

    public PumpStationSimulator()
    {
        _registers[RegisterMap.CmdInletValve] = 1;
        _registers[RegisterMap.CmdOutletValve] = 1;
        _registers[RegisterMap.CmdPump1] = 1;
        _registers[RegisterMap.CmdCircPump1] = 1;
        _registers[RegisterMap.CmdHighValve] = 1;
        _registers[RegisterMap.CmdFireValve] = 1;
        PushToRegisters();
    }

    /// <summary>寄存器区，索引即寄存器地址。</summary>
    public ushort[] Registers => _registers;

    /// <summary>外部读写寄存器区时用它加锁，保证一帧数据不会读到"算了一半"的状态。</summary>
    public object SyncRoot => _sync;

    /// <summary>当前扰动描述，给界面显示用。</summary>
    public string DisturbanceText
    {
        get
        {
            lock (_sync)
            {
                if (_surgeRemaining > 0) return $"水锤冲击中（峰值 +{_surgeAmplitude:F1} bar）";
                if (_cutoffRemaining > 0) return $"管网停水中（剩 {_cutoffRemaining:F0}s）";
                if (_reliefRemaining > 0) return "泄压阀自动泄压中";
                return "工况正常";
            }
        }
    }

    // ---------------- 扰动注入 ----------------

    /// <summary>水锤冲击：出口压力在几秒内骤升，可触发高高限报警与联锁保护。</summary>
    public void TriggerSurge(double amplitudeBar = 3.2, double seconds = 8)
    {
        lock (_sync)
        {
            _surgeAmplitude = Math.Clamp(amplitudeBar, 0.5, 5);
            _surgeRemaining = Math.Clamp(seconds, 1, 30);
        }
    }

    /// <summary>管网停水：进水中断，液位持续下降。</summary>
    public void TriggerWaterCutoff(double seconds = 20)
    {
        lock (_sync)
        {
            _cutoffRemaining = Math.Clamp(seconds, 3, 120);
        }
    }

    /// <summary>设备跳闸：把指定设备打成故障态并撤销启动命令，需人工复位。</summary>
    public void InjectFault(string deviceKey, int seconds = 8)
    {
        lock (_sync)
        {
            switch (deviceKey)
            {
                case "Pump1": _registers[RegisterMap.CmdPump1] = 0; _pump1FaultTimer = seconds; break;
                case "Pump2": _registers[RegisterMap.CmdPump2] = 0; _pump2FaultTimer = seconds; break;
                case "Pump3": _registers[RegisterMap.CmdPump3] = 0; _pump3FaultTimer = seconds; break;
                case "CircPump1": _registers[RegisterMap.CmdCircPump1] = 0; _circ1FaultTimer = seconds; break;
                case "CircPump2": _registers[RegisterMap.CmdCircPump2] = 0; _circ2FaultTimer = seconds; break;
                case "CircPump3": _registers[RegisterMap.CmdCircPump3] = 0; _circ3FaultTimer = seconds; break;
                case "Pump4": _registers[RegisterMap.CmdPump4] = 0; _pump4FaultTimer = seconds; break;
                case "Pump5": _registers[RegisterMap.CmdPump5] = 0; _pump5FaultTimer = seconds; break;
            }
        }
    }

    /// <summary>清空所有扰动（水锤、停水、泄压）。</summary>
    public void ClearDisturbances()
    {
        lock (_sync)
        {
            _surgeRemaining = 0;
            _cutoffRemaining = 0;
            _reliefRemaining = 0;
        }
    }

    // ---------------- 仿真推进 ----------------

    /// <summary>推进仿真，seconds 建议 0.1~1 秒；内部做限幅，防止调试时一次跳太大。</summary>
    public void Step(double seconds)
    {
        if (seconds <= 0) return;
        seconds = Math.Min(seconds, 2.0);

        lock (_sync)
        {
            bool pump1 = _registers[RegisterMap.CmdPump1] == 1;
            bool pump2 = _registers[RegisterMap.CmdPump2] == 1;
            bool pump3 = _registers[RegisterMap.CmdPump3] == 1;
            bool circ1 = _registers[RegisterMap.CmdCircPump1] == 1;
            bool circ2 = _registers[RegisterMap.CmdCircPump2] == 1;
            bool circ3 = _registers[RegisterMap.CmdCircPump3] == 1;
            bool inletValve = _registers[RegisterMap.CmdInletValve] == 1;
            bool outletValve = _registers[RegisterMap.CmdOutletValve] == 1;
            bool reliefValve = _registers[RegisterMap.CmdReliefValve] == 1;
            bool pump4 = _registers[RegisterMap.CmdPump4] == 1;
            bool pump5 = _registers[RegisterMap.CmdPump5] == 1;
            bool highValve = _registers[RegisterMap.CmdHighValve] == 1;
            bool fireValve = _registers[RegisterMap.CmdFireValve] == 1;

            // 故障中的设备不接受启动命令
            if (TickFault(ref _pump1FaultTimer, RegisterMap.CmdPump1, RegisterMap.Pump1State)) pump1 = false;
            if (TickFault(ref _pump2FaultTimer, RegisterMap.CmdPump2, RegisterMap.Pump2State)) pump2 = false;
            if (TickFault(ref _pump3FaultTimer, RegisterMap.CmdPump3, RegisterMap.Pump3State)) pump3 = false;
            if (TickFault(ref _circ1FaultTimer, RegisterMap.CmdCircPump1, RegisterMap.CircPump1State)) circ1 = false;
            if (TickFault(ref _circ2FaultTimer, RegisterMap.CmdCircPump2, RegisterMap.CircPump2State)) circ2 = false;
            if (TickFault(ref _circ3FaultTimer, RegisterMap.CmdCircPump3, RegisterMap.CircPump3State)) circ3 = false;
            if (TickFault(ref _pump4FaultTimer, RegisterMap.CmdPump4, RegisterMap.Pump4State)) pump4 = false;
            if (TickFault(ref _pump5FaultTimer, RegisterMap.CmdPump5, RegisterMap.Pump5State)) pump5 = false;

            // 干转保护：液位过低，循环泵跳闸
            if (circ1 && _tank1 < 0.12) { _registers[RegisterMap.CmdCircPump1] = 0; circ1 = false; _circ1FaultTimer = 6; }
            if (circ2 && _tank2 < 0.12) { _registers[RegisterMap.CmdCircPump2] = 0; circ2 = false; _circ2FaultTimer = 6; }
            if (circ3 && _tank3 < 0.12) { _registers[RegisterMap.CmdCircPump3] = 0; circ3 = false; _circ3FaultTimer = 6; }

            // 进水泵偶发跳闸，演示"设备故障"报警
            if (pump1 && _random.NextDouble() < 0.0015 * seconds) { _registers[RegisterMap.CmdPump1] = 0; _pump1FaultTimer = 5; pump1 = false; }
            if (pump3 && _random.NextDouble() < 0.0015 * seconds) { _registers[RegisterMap.CmdPump3] = 0; _pump3FaultTimer = 5; pump3 = false; }

            // 扰动计时
            if (_surgeRemaining > 0) _surgeRemaining = Math.Max(0, _surgeRemaining - seconds);
            if (_cutoffRemaining > 0) _cutoffRemaining = Math.Max(0, _cutoffRemaining - seconds);
            if (_reliefRemaining > 0) _reliefRemaining = Math.Max(0, _reliefRemaining - seconds);

            // 偶发水锤（平均十几次运行才会碰上一次），让演示不那么"死"
            if (_surgeRemaining <= 0 && _random.NextDouble() < 0.00035 * seconds)
            {
                TriggerSurge(_random.NextDouble() * 1.4 + 1.6, 6 + _random.NextDouble() * 4);
            }

            bool waterAvailable = inletValve && _cutoffRemaining <= 0;

            // 物料平衡：三座水箱接同一根进/出水总管，进出水按 1/3 分配；
            // 液位接近满/空时用浮球阀特性自动限流。
            double inflow = waterAvailable ? (pump1 ? PumpFlow : 0) + (pump2 ? PumpFlow : 0) + (pump3 ? PumpFlow : 0) : 0;
            double outflow = outletValve ? (circ1 ? CircFlow : 0) + (circ2 ? CircFlow : 0) + (circ3 ? CircFlow : 0) : 0;

            _tank1 = Math.Clamp(_tank1 + (inflow / 3.0 * FillFactor(_tank1) - outflow / 3.0 * DrainFactor(_tank1)) * 0.0016 * seconds, 0, TankFullScale);
            _tank2 = Math.Clamp(_tank2 + (inflow / 3.0 * FillFactor(_tank2) - outflow / 3.0 * DrainFactor(_tank2)) * 0.0016 * seconds, 0, TankFullScale);
            _tank3 = Math.Clamp(_tank3 + (inflow / 3.0 * FillFactor(_tank3) - outflow / 3.0 * DrainFactor(_tank3)) * 0.0016 * seconds, 0, TankFullScale);

            int runningCirc = (circ1 ? 1 : 0) + (circ2 ? 1 : 0) + (circ3 ? 1 : 0);
            double avgLevel = (_tank1 + _tank2 + _tank3) / 3.0;

            // 出口压力：静扬程 + 运行泵叠加 + 水锤冲击 - 泄压
            double surge = _surgeRemaining > 0
                ? _surgeAmplitude * (_surgeRemaining / 8.0)
                : 0;
            double relief = reliefValve || _reliefRemaining > 0 ? 1.35 : 0;

            double targetOutlet = 1.55
                                  + runningCirc * 1.30
                                  + avgLevel * 0.22
                                  + surge
                                  - relief;

            // 水锤上升要"快"（冲击），回落要"慢"（惯性），这样压力表看起来才像真的
            var followRate = targetOutlet > _outletPressure ? 1.6 : 0.35;
            _outletPressure += (targetOutlet - _outletPressure) * Math.Min(1, followRate * seconds);
            _outletPressure = Math.Clamp(_outletPressure + Noise(0.015), 0, 9.99);

            // 超压保护：母管压力过高时自动开泄压阀 6 秒
            if (_outletPressure > 5.4 && _reliefRemaining <= 0)
            {
                _reliefRemaining = 6;
            }

            double count = runningCirc * 0.18;
            _manifoldPressure += ((_outletPressure + 0.12 + count + surge * 0.25 - relief) - _manifoldPressure) * Math.Min(1, 0.5 * seconds);
            _manifoldPressure = Math.Clamp(_manifoldPressure + Noise(0.012), 0, 9.99);

            // 进口压力：开泵越多抽吸越厉害；停水时压力塌陷
            double targetInlet = 2.05
                                 - (pump1 ? 0.10 : 0)
                                 - (pump2 ? 0.22 : 0)
                                 - (pump3 ? 0.16 : 0)
                                 - (_cutoffRemaining > 0 ? 1.5 : 0);
            _inletPressure += (targetInlet - _inletPressure) * Math.Min(1, 0.5 * seconds);
            _inletPressure = Math.Clamp(_inletPressure + Noise(0.010), 0, 9.99);

            double targetFlow = outletValve ? (inflow + runningCirc * CircFlow) / 2.0 : 0;
            if (_surgeRemaining > 0) targetFlow *= 1.15;    // 水锤伴随流量冲击
            _flow += (targetFlow - _flow) * Math.Min(1, 0.5 * seconds);
            _flow = Math.Clamp(_flow + Noise(0.4), 0, 250);

            // 温度：环境温度 + 负荷温升，缓慢随机游走
            double load = (_flow / 150.0) * 3.0;
            _inletTemp1 = Math.Clamp(Walk(_inletTemp1, 22.5 + load, seconds, 0.05), 0, 99);
            _inletTemp2 = Math.Clamp(Walk(_inletTemp2, 24.8 + load, seconds, 0.05), 0, 99);
            _outletTemp = Math.Clamp(Walk(_outletTemp, _inletTemp1 + 3.6 + load * 0.6, seconds, 0.06), 0, 120);

            // ---- 高区二次加压：从低区出水总管取水打到屋顶水箱 ----
            // 屋顶水箱液位自动控制（低启高停），避免高区断水
            if (!pump4 && highValve && _tank4 < 0.95 && _outletPressure > 1.3)
            {
                _registers[RegisterMap.CmdPump4] = 1;
                pump4 = true;
            }
            else if (pump4 && _tank4 > 2.62)
            {
                _registers[RegisterMap.CmdPump4] = 0;
                pump4 = false;
            }

            if (pump4 && _outletPressure < 1.2)
            {
                // 母管被抽空，高区泵吸水侧失压，保护停机
                _registers[RegisterMap.CmdPump4] = 0;
                _pump4FaultTimer = 6;
                pump4 = false;
            }

            double highInflow = pump4 ? HighZoneFlow : 0;
            double highOutflow = highValve ? 21.0 : 0;      // 高区用户用水量（宿舍热水/高位供水）
            if (highInflow > 0 && _tank4 > RoofTankFull) highInflow = 0;   // 屋顶水箱满管停泵（浮球阀关断）
            _tank4 = Math.Clamp(_tank4 + (highInflow * FillFactor(_tank4) / 3.0 - highOutflow * DrainFactor(_tank4)) * 0.0016 * seconds, 0, RoofTankFull);

            double targetHigh = 1.62
                                + (pump4 ? 2.30 : 0)
                                + _tank4 * 0.26
                                + surge * 0.16
                                - (_cutoffRemaining > 0 ? 0.85 : 0);
            var highFollow = targetHigh > _highZonePressure ? 1.25 : 0.40;
            _highZonePressure += (targetHigh - _highZonePressure) * Math.Min(1, highFollow * seconds);
            _highZonePressure = Math.Clamp(_highZonePressure + Noise(0.02), 0, 9.99);

            // ---- 消防贮水：平时微量补水保压，火警时大流量取水 ----
            if (pump5 && _tank5 < 0.6)
            {
                _registers[RegisterMap.CmdPump5] = 0;
                _pump5FaultTimer = 8;
                pump5 = false;
            }

            double fireInflow = _tank5 < FireTankFull ? 3.2 : 0;              // 稳压补水管
            double fireOutflow = pump5 && fireValve ? FireFlow : 0;
            _tank5 = Math.Clamp(_tank5 + (fireInflow * FillFactor(_tank5) / 6.0 - fireOutflow * DrainFactor(_tank5)) * 0.0016 * seconds, 0, FireTankFull);

            if (pump1) _pump1Hours += seconds / 3600.0;
            if (pump2) _pump2Hours += seconds / 3600.0;
            if (pump3) _pump3Hours += seconds / 3600.0;
            if (pump4) _pump4Hours += seconds / 3600.0;
            if (pump5) _pump5Hours += seconds / 3600.0;

            PushToRegisters(circ1, circ2, circ3);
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

    private void PushToRegisters(bool circ1 = false, bool circ2 = false, bool circ3 = false)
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
        SetScaled(RegisterMap.Tank3Level, _tank3);
        SetScaled(RegisterMap.Tank3Pressure, 0.48 + _tank3 * 0.64);
        SetScaled(RegisterMap.ManifoldPressure, _manifoldPressure);
        SetScaled(RegisterMap.FlowRate, _flow);
        SetScaled(RegisterMap.Tank4Level, _tank4);
        SetScaled(RegisterMap.Tank4Pressure, 0.60 + _tank4 * 0.72);
        SetScaled(RegisterMap.Tank5Level, _tank5);
        SetScaled(RegisterMap.Tank5Pressure, 0.42 + _tank5 * 0.58);
        SetScaled(RegisterMap.HighZonePressure, _highZonePressure);

        SetState(RegisterMap.Pump1State, RegisterMap.CmdPump1);
        SetState(RegisterMap.Pump2State, RegisterMap.CmdPump2);
        SetState(RegisterMap.Pump3State, RegisterMap.CmdPump3);
        SetState(RegisterMap.CircPump1State, RegisterMap.CmdCircPump1);
        SetState(RegisterMap.CircPump2State, RegisterMap.CmdCircPump2);
        SetState(RegisterMap.CircPump3State, RegisterMap.CmdCircPump3);
        SetState(RegisterMap.InletValveState, RegisterMap.CmdInletValve);
        SetState(RegisterMap.OutletValveState, RegisterMap.CmdOutletValve);
        SetState(RegisterMap.Pump4State, RegisterMap.CmdPump4);
        SetState(RegisterMap.Pump5State, RegisterMap.CmdPump5);
        _registers[RegisterMap.CmdHighValve] = (ushort)(_registers[RegisterMap.CmdHighValve] == 1 ? 1 : 0);
        _registers[RegisterMap.CmdFireValve] = (ushort)(_registers[RegisterMap.CmdFireValve] == 1 ? 1 : 0);

        _registers[RegisterMap.Pump1Hours] = (ushort)Math.Min(65535, _pump1Hours);
        _registers[RegisterMap.Pump2Hours] = (ushort)Math.Min(65535, _pump2Hours);
        _registers[RegisterMap.Pump3Hours] = (ushort)Math.Min(65535, _pump3Hours);
        _registers[RegisterMap.Pump4Hours] = (ushort)Math.Min(65535, _pump4Hours);
        _registers[RegisterMap.Pump5Hours] = (ushort)Math.Min(65535, _pump5Hours);

        _registers[RegisterMap.SurgeFlag] = (ushort)(_surgeRemaining > 0 ? 1 : 0);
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





