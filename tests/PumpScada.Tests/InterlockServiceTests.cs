using PumpScada.Core.Models;
using PumpScada.Core.Services;
using Xunit;

namespace PumpScada.Tests;

public class InterlockServiceTests
{
    private static Dictionary<string, double> Snapshot(
        double tank1 = 1.5,
        double tank2 = 1.5,
        double tank3 = 1.5,
        double inletValve = 1,
        double outletValve = 1,
        double outletPressure = 3.5,
        double circPump2 = 0)
        => new()
        {
            ["Tank1.Level"] = tank1,
            ["Tank2.Level"] = tank2,
            ["Tank3.Level"] = tank3,
            ["InletValve.State"] = inletValve,
            ["OutletValve.State"] = outletValve,
            ["Outlet.Pressure"] = outletPressure,
            ["CircPump2.State"] = circPump2,
            ["CircPump1.State"] = 0,
            ["CircPump3.State"] = 0
        };

    [Fact]
    public void Stop_Command_Is_Always_Allowed()
    {
        var service = new InterlockService();
        var result = service.Check("CircPump1", false, Snapshot(tank1: 0.1));
        Assert.True(result.Allow);
    }

    [Fact]
    public void CircPump_Denied_When_Level_Too_Low()
    {
        var service = new InterlockService();
        var result = service.Check("CircPump1", true, Snapshot(tank1: 0.4));

        Assert.False(result.Allow);
        Assert.Contains("汽蚀", result.Reason);
    }

    [Fact]
    public void CircPump_Denied_When_OutletValve_Closed()
    {
        var service = new InterlockService();
        var result = service.Check("CircPump2", true, Snapshot(outletValve: 0));

        Assert.False(result.Allow);
        Assert.Contains("憋压", result.Reason);
    }

    [Fact]
    public void InletPump_Denied_When_InletValve_Closed()
    {
        var service = new InterlockService();
        var result = service.Check("Pump1", true, Snapshot(inletValve: 0));

        Assert.False(result.Allow);
    }

    [Fact]
    public void InletPump_Denied_When_All_Tanks_Nearly_Full()
    {
        var service = new InterlockService();
        var result = service.Check("Pump1", true, Snapshot(tank1: 2.9, tank2: 2.9, tank3: 2.9));

        Assert.False(result.Allow);
    }

    [Fact]
    public void CircPump_Allowed_When_Conditions_Normal()
    {
        var service = new InterlockService();
        var result = service.Check("CircPump1", true, Snapshot());

        Assert.True(result.Allow);
    }

    [Fact]
    public void InletPump_Allowed_When_Third_Tank_Still_Has_Room()
    {
        var service = new InterlockService();
        var result = service.Check("Pump3", true, Snapshot(tank1: 2.9, tank2: 2.9, tank3: 1.2));

        Assert.True(result.Allow);
    }

    [Fact]
    public void CircPump3_Denied_When_Own_Tank_Low()
    {
        var service = new InterlockService();
        var result = service.Check("CircPump3", true, Snapshot(tank1: 2.0, tank2: 2.0, tank3: 0.35));

        Assert.False(result.Allow);
    }

    [Fact]
    public void CircPump3_Allowed_When_Conditions_Normal()
    {
        var service = new InterlockService();
        var result = service.Check("CircPump3", true, Snapshot());

        Assert.True(result.Allow);
    }
}

