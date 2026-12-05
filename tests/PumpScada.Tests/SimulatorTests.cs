using PumpScada.Core.Models;
using PumpScada.Core.Simulation;
using Xunit;

namespace PumpScada.Tests;

/// <summary>工艺仿真核心的行为测试：扩容后的三罐三泵链路 + 水锤扰动。</summary>
public class SimulatorTests
{
    private static double Read(PumpStationSimulator sim, ushort address) => sim.Registers[address] / 100.0;

    private static void Run(PumpStationSimulator sim, double seconds, double step = 0.5)
    {
        for (var t = 0.0; t < seconds; t += step) sim.Step(step);
    }

    [Fact]
    public void Simulator_Exposes_Three_Tanks_And_Three_Pumps()
    {
        var sim = new PumpStationSimulator();

        Assert.True(Read(sim, RegisterMap.Tank1Level) > 0);
        Assert.True(Read(sim, RegisterMap.Tank2Level) > 0);
        Assert.True(Read(sim, RegisterMap.Tank3Level) > 0);
        Assert.Equal(RegisterMap.PumpRunning, sim.Registers[RegisterMap.Pump1State]);
        Assert.Equal(RegisterMap.PumpRunning, sim.Registers[RegisterMap.CircPump1State]);
    }

    [Fact]
    public void Surge_Raises_Outlet_Pressure_And_Sets_Flag()
    {
        var sim = new PumpStationSimulator();
        Run(sim, 6);

        var baseline = Read(sim, RegisterMap.OutletPressure);
        sim.TriggerSurge(3.2, 8);
        Run(sim, 2);

        Assert.True(sim.Registers[RegisterMap.SurgeFlag] == 1);
        Assert.True(Read(sim, RegisterMap.OutletPressure) > baseline + 0.5,
            $"水锤后出口压力应明显上升：基准 {baseline:F2} bar");
    }

    [Fact]
    public void Surge_Clears_After_Duration()
    {
        var sim = new PumpStationSimulator();
        Run(sim, 4);

        sim.TriggerSurge(2.0, 4);
        Run(sim, 8);

        Assert.Equal(0, sim.Registers[RegisterMap.SurgeFlag]);
        Assert.Equal("工况正常", sim.DisturbanceText);
    }

    [Fact]
    public void Water_Cutoff_Drops_Tank_Levels()
    {
        var sim = new PumpStationSimulator();
        Run(sim, 4);

        var before = Read(sim, RegisterMap.Tank1Level);
        sim.TriggerWaterCutoff(20);
        Run(sim, 8);

        Assert.True(Read(sim, RegisterMap.Tank1Level) < before);
    }

    [Fact]
    public void Injected_Fault_Puts_Pump_In_Fault_State()
    {
        var sim = new PumpStationSimulator();
        Run(sim, 2);

        sim.InjectFault("CircPump3", 5);
        sim.Step(0.5);

        Assert.Equal(RegisterMap.PumpFault, sim.Registers[RegisterMap.CircPump3State]);
    }
}
