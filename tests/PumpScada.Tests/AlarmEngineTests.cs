using PumpScada.Core.Configuration;
using PumpScada.Core.Models;
using PumpScada.Core.Services;
using Xunit;

namespace PumpScada.Tests;

public class AlarmEngineTests
{
    private static TagCatalog BuildCatalog()
    {
        var tags = new List<TagDefinition>
        {
            new()
            {
                Id = "Tank1.Level",
                Name = "1#水箱液位",
                Unit = "m",
                Decimals = 2,
                Min = 0,
                Max = 3,
                Low = 0.5,
                LowLow = 0.25,
                High = 2.75,
                HighHigh = 2.9,
                Deadband = 0.03
            }
        };

        return new TagCatalog(tags, 0, 30);
    }

    private static Dictionary<string, double> Values(double level)
        => new() { ["Tank1.Level"] = level };

    [Fact]
    public void Raises_High_Alarm_And_Event()
    {
        var engine = new AlarmEngine(BuildCatalog());
        AlarmRecord? raised = null;
        engine.AlarmRaised += (_, record) => raised = record;

        engine.Evaluate(Values(2.80), DateTime.Now);

        Assert.NotNull(raised);
        Assert.Equal(AlarmLevel.High, raised!.Level);
        Assert.Single(engine.ActiveAlarms);
        Assert.False(raised.IsAcknowledged);
    }

    [Fact]
    public void Deadband_Prevents_Flapping()
    {
        var engine = new AlarmEngine(BuildCatalog());
        var raisedCount = 0;
        var clearedCount = 0;
        engine.AlarmRaised += (_, _) => raisedCount++;
        engine.AlarmCleared += (_, _) => clearedCount++;

        engine.Evaluate(Values(2.80), DateTime.Now);   // 触发高限
        engine.Evaluate(Values(2.74), DateTime.Now);   // 落在死区内，不应恢复
        Assert.Equal(1, raisedCount);
        Assert.Equal(0, clearedCount);

        engine.Evaluate(Values(2.70), DateTime.Now);   // 低于 2.75-0.03，恢复
        Assert.Equal(1, clearedCount);
        Assert.Empty(engine.ActiveAlarms);
    }

    [Fact]
    public void Acknowledge_Marks_Record_With_User()
    {
        var engine = new AlarmEngine(BuildCatalog());
        engine.Evaluate(Values(3.00), DateTime.Now);
        var record = engine.ActiveAlarms[0];

        var ok = engine.Acknowledge(record, "operator");

        Assert.True(ok);
        Assert.True(record.IsAcknowledged);
        Assert.Equal("operator", record.AckUser);
        Assert.False(engine.Acknowledge(record, "operator")); // 重复确认返回 false
    }

    [Fact]
    public void Shelved_Tag_Does_Not_Raise()
    {
        var engine = new AlarmEngine(BuildCatalog());
        engine.Shelve("Tank1.Level", TimeSpan.FromMinutes(5));

        engine.Evaluate(Values(3.00), DateTime.Now);

        Assert.True(engine.IsShelved("Tank1.Level"));
        Assert.Empty(engine.ActiveAlarms);

        engine.Unshelve("Tank1.Level");
        engine.Evaluate(Values(3.00), DateTime.Now);
        Assert.Single(engine.ActiveAlarms);
    }

    [Fact]
    public void Statistics_Counts_Unacked_Critical()
    {
        var engine = new AlarmEngine(BuildCatalog());
        engine.Evaluate(Values(3.00), DateTime.Now);

        var stats = engine.GetStatistics();

        Assert.Equal(1, stats.Active);
        Assert.Equal(1, stats.Unacknowledged);
        Assert.Equal(1, stats.Critical);
    }
}
