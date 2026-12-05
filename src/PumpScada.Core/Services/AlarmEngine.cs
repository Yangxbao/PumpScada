using PumpScada.Core.Configuration;
using PumpScada.Core.Models;

namespace PumpScada.Core.Services;

/// <summary>
/// 报警引擎：对带阈值的点位做高低限判断，带死区回差，避免数值抖动时刷屏。
/// 报警的"产生 / 恢复"通过事件抛出，界面只负责显示，入库由界面层统一接线。
/// </summary>
public sealed class AlarmEngine
{
    private readonly TagCatalog _catalog;
    private readonly Dictionary<string, TagState> _states = new();
    private readonly List<AlarmRecord> _active = new();
    private readonly object _sync = new();

    public AlarmEngine(TagCatalog catalog)
    {
        _catalog = catalog;
        foreach (var tag in catalog.Tags.Where(HasThreshold))
        {
            _states[tag.Id] = new TagState();
        }
    }

    public event EventHandler<AlarmRecord>? AlarmRaised;

    public event EventHandler<AlarmRecord>? AlarmCleared;

    public IReadOnlyList<AlarmRecord> ActiveAlarms
    {
        get
        {
            lock (_sync)
            {
                return _active.ToList();
            }
        }
    }

    public void Evaluate(IReadOnlyDictionary<string, double> values, DateTime timestamp)
    {
        foreach (var (tagId, state) in _states)
        {
            if (!values.TryGetValue(tagId, out var value)) continue;

            var tag = _catalog[tagId];
            var candidate = Classify(tag, value, out var threshold, out var highSide);

            if (candidate > state.Level)
            {
                if (state.Level != AlarmLevel.Info && state.Record is not null)
                {
                    ClearRecord(state, timestamp, "报警级别变化");
                }

                Raise(tag, value, candidate, threshold, highSide, timestamp, state);
                continue;
            }

            if (candidate < state.Level && IsCleared(state, value, tag.Deadband))
            {
                if (state.Record is not null)
                {
                    ClearRecord(state, timestamp, "恢复正常");
                }

                if (candidate != AlarmLevel.Info)
                {
                    Raise(tag, value, candidate, threshold, highSide, timestamp, state);
                }
            }
        }
    }

    private void Raise(TagDefinition tag, double value, AlarmLevel level, double threshold, bool highSide, DateTime timestamp, TagState state)
    {
        var record = new AlarmRecord
        {
            Time = timestamp,
            TagId = tag.Id,
            TagName = tag.Name,
            Level = level,
            Value = value,
            Unit = tag.Unit,
            Message = $"{tag.Name} {DescribeLevel(level, highSide)}报警：{tag.Format(value)} {tag.Unit}（阈值 {tag.Format(threshold)}）",
            IsActive = true
        };

        state.Level = level;
        state.Trigger = threshold;
        state.HighSide = highSide;
        state.Record = record;

        lock (_sync)
        {
            _active.Add(record);
        }

        AlarmRaised?.Invoke(this, record);
    }

    private void ClearRecord(TagState state, DateTime timestamp, string reason)
    {
        var record = state.Record;
        if (record is null) return;

        record.IsActive = false;
        record.ClearedAt = timestamp;
        if (reason != "报警级别变化")
        {
            record.Message = record.Message + " — 已恢复";
        }

        state.Record = null;
        state.Level = AlarmLevel.Info;
        state.Trigger = 0;

        lock (_sync)
        {
            _active.Remove(record);
        }

        AlarmCleared?.Invoke(this, record);
    }

    private static bool IsCleared(TagState state, double value, double deadband)
    {
        if (state.Level == AlarmLevel.Info) return true;

        return state.HighSide
            ? value < state.Trigger - deadband
            : value > state.Trigger + deadband;
    }

    private static AlarmLevel Classify(TagDefinition tag, double value, out double threshold, out bool highSide)
    {
        threshold = 0;
        highSide = true;

        if (tag.HighHigh is { } hh && value >= hh)
        {
            threshold = hh;
            return AlarmLevel.Critical;
        }

        if (tag.High is { } high && value >= high)
        {
            threshold = high;
            return AlarmLevel.High;
        }

        if (tag.LowLow is { } ll && value <= ll)
        {
            threshold = ll;
            highSide = false;
            return AlarmLevel.Critical;
        }

        if (tag.Low is { } low && value <= low)
        {
            threshold = low;
            highSide = false;
            return AlarmLevel.Low;
        }

        return AlarmLevel.Info;
    }

    private static bool HasThreshold(TagDefinition tag)
        => tag.AlarmEnabled && (tag.HighHigh.HasValue || tag.High.HasValue || tag.Low.HasValue || tag.LowLow.HasValue);

    private static string DescribeLevel(AlarmLevel level, bool highSide) => level switch
    {
        AlarmLevel.Critical => highSide ? "高高限" : "低低限",
        AlarmLevel.High => "高限",
        AlarmLevel.Low => "低限",
        _ => "提示"
    };

    private sealed class TagState
    {
        public AlarmLevel Level = AlarmLevel.Info;
        public double Trigger;
        public bool HighSide = true;
        public AlarmRecord? Record;
    }
}
