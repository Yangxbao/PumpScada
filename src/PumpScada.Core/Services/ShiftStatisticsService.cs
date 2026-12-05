using PumpScada.Core.Models;

namespace PumpScada.Core.Services;

/// <summary>
/// 班次统计：把瞬时流量积分成班处理水量，按泵运行台数估算电耗，算出吨水电耗。
/// 三班倒：早班 08:00-16:00、中班 16:00-24:00、夜班 00:00-08:00。
/// </summary>
public sealed class ShiftStatisticsService
{
    /// <summary>单泵额定功率（kW），用来估算电耗。</summary>
    public double PumpPowerKw { get; set; } = 7.5;

    private readonly HistoryRepository _repository;
    private readonly object _sync = new();

    private ShiftSummary _current;
    private DateTime _lastTick = DateTime.MinValue;
    private string _currentKey = string.Empty;

    public ShiftStatisticsService(HistoryRepository repository)
    {
        _repository = repository;
        _current = NewSummary(DateTime.Now);
        _currentKey = BuildKey(_current.Start);
    }

    public ShiftSummary Current
    {
        get
        {
            lock (_sync)
            {
                _current.End = DateTime.Now;
                return _current;
            }
        }
    }

    public event EventHandler<ShiftSummary>? ShiftClosed;

    /// <summary>每来一个快照调用一次。</summary>
    public void Accumulate(double flow, int runningPumps, DateTime timestamp)
    {
        lock (_sync)
        {
            var key = BuildKey(timestamp);
            if (_currentKey != key)
            {
                Close(_lastTick == DateTime.MinValue ? timestamp : _lastTick);
                _current = NewSummary(timestamp);
                _currentKey = key;
            }

            if (_lastTick != DateTime.MinValue)
            {
                var seconds = (timestamp - _lastTick).TotalSeconds;
                if (seconds is > 0 and < 30)
                {
                    _current.Volume += Math.Max(0, flow) * seconds / 3600.0;
                    _current.EnergyKwh += PumpPowerKw * Math.Max(0, runningPumps) * seconds / 3600.0;
                    _current.PumpHours += Math.Max(0, runningPumps) * seconds / 3600.0;
                }
            }

            _current.End = timestamp;
            _lastTick = timestamp;
        }
    }

    /// <summary>当前班次结束（换班或程序退出）时落库。</summary>
    public void Close(DateTime endTime)
    {
        ShiftSummary summary;
        lock (_sync)
        {
            if (_current.Volume < 0.001 && _current.PumpHours < 0.001) return;
            _current.End = endTime;
            summary = _current;
        }

        try
        {
            _repository.InsertShift(summary);
        }
        catch
        {
            // 数据库被占用时丢一条班次统计比崩掉程序更可接受
        }

        ShiftClosed?.Invoke(this, summary);
    }

    public IReadOnlyList<ShiftSummary> Query(DateTime from, DateTime to) => _repository.QueryShifts(from, to);

    public (double Volume, double Energy, double PumpHours) TodayTotals()
    {
        var today = DateTime.Today;
        var list = _repository.QueryShifts(today, DateTime.Now, 10);
        return (list.Sum(s => s.Volume), list.Sum(s => s.EnergyKwh), list.Sum(s => s.PumpHours));
    }

    public static string ShiftNameOf(DateTime time) => time.Hour switch
    {
        >= 8 and < 16 => "早班",
        >= 16 => "中班",
        _ => "夜班"
    };

    private static string BuildKey(DateTime time)
        => $"{time:yyyyMMdd}-{ShiftNameOf(time)}";

    private static ShiftSummary NewSummary(DateTime time)
    {
        var start = time.Hour switch
        {
            >= 8 and < 16 => time.Date.AddHours(8),
            >= 16 => time.Date.AddHours(16),
            _ => time.Date
        };

        return new ShiftSummary
        {
            ShiftName = ShiftNameOf(time),
            Start = start,
            End = time
        };
    }
}
