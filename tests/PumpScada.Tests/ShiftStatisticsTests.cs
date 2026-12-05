using PumpScada.Core.Services;
using Xunit;

namespace PumpScada.Tests;

public class ShiftStatisticsTests
{
    [Fact]
    public void ShiftName_Matches_Three_Shift_Calendar()
    {
        Assert.Equal("夜班", ShiftStatisticsService.ShiftNameOf(new DateTime(2026, 1, 1, 3, 0, 0)));
        Assert.Equal("早班", ShiftStatisticsService.ShiftNameOf(new DateTime(2026, 1, 1, 9, 0, 0)));
        Assert.Equal("中班", ShiftStatisticsService.ShiftNameOf(new DateTime(2026, 1, 1, 20, 0, 0)));
    }

    [Fact]
    public void Current_Summary_Accumulates_Volume_From_Flow()
    {
        using var temp = new TempDatabase();
        var shifts = new ShiftStatisticsService(temp.Repository);

        var start = DateTime.Now;
        shifts.Accumulate(60, 1, start);
        shifts.Accumulate(60, 1, start.AddSeconds(10));   // 60 m³/h × 10s = 0.1667 m³
        shifts.Accumulate(60, 1, start.AddSeconds(20));   // 再 0.1667 m³

        var summary = shifts.Current;
        Assert.InRange(summary.Volume, 0.30, 0.35);
        Assert.True(summary.PumpHours > 0);
        Assert.True(summary.SpecificEnergy > 0);
    }

    [Fact]
    public void Zero_Flow_Produces_Zero_Volume()
    {
        using var temp = new TempDatabase();
        var shifts = new ShiftStatisticsService(temp.Repository);

        var start = DateTime.Now;
        for (var i = 0; i < 5; i++) shifts.Accumulate(0, 0, start.AddSeconds(i * 5));

        Assert.Equal(0, shifts.Current.Volume, 3);
        Assert.Equal(0, shifts.Current.EnergyKwh, 3);
    }

    /// <summary>测试用临时库，用完即删，不污染用户数据目录。</summary>
    private sealed class TempDatabase : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"pumpscada_test_{Guid.NewGuid():N}.db");

        public TempDatabase()
        {
            Repository = new HistoryRepository(_path);
        }

        public HistoryRepository Repository { get; }

        public void Dispose()
        {
            Repository.Dispose();
            try
            {
                if (File.Exists(_path)) File.Delete(_path);
            }
            catch
            {
                // 文件被占用时忽略
            }
        }
    }
}
