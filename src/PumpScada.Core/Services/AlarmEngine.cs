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
    private readonly Dictionary<string, DateTime> _shelved = new(StringComparer.OrdinalIgnoreCase);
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

    public event EventHandler<AlarmRecord>? AlarmAcknowledged;

    /// <summary>确认报警。真实 DCS 里确认只表示"人看到了"，不代表故障消失。</summary>
    public bool Acknowledge(AlarmRecord record, string user)
    {
        lock (_sync)
        {
            var target = _active.FirstOrDefault(r => ReferenceEquals(r, record))
                         ?? _active.FirstOrDefault(r => r.DbId > 0 && r.DbId == record.DbId)
                         ?? record;

            if (target.IsAcknowledged) return false;

            target.AckAt = DateTime.Now;
            target.AckUser = user;
            AlarmAcknowledged?.Invoke(this, target);
            return true;
        }
    }

    /// <summary>一键确认全部活动报警，返回确认条数。</summary>
    public int AcknowledgeAll(string user)
    {
        var count = 0;
        foreach (var record in ActiveAlarms)
        {
            if (Acknowledge(record, user)) count++;
        }

        return count;
    }

    /// <summary>
    /// 报警抑制：检修期间某个点位会反复报警，先屏蔽一段时间，
    /// 到期自动恢复，避免"报警泛滥"淹没真正的问题。
    /// </summary>
    public void Shelve(string tagId, TimeSpan duration)
    {
        lock (_sync)
        {
            _shelved[tagId] = DateTime.Now.Add(duration);
        }
    }

    public void Unshelve(string tagId)
    {
        lock (_sync)
        {
            _shelved.Remove(tagId);
        }
    }

    public bool IsShelved(string tagId)
    {
        lock (_sync)
        {
            return _shelved.TryGetValue(tagId, out var until) && until > DateTime.Now;
        }
    }

    public IReadOnlyList<string> ShelvedTags
    {
        get
        {
            lock (_sync)
            {
                var now = DateTime.Now;
                return _shelved.Where(p => p.Value > now).Select(p => p.Key).ToList();
            }
        }
    }

    /// <summary>报警统计：按级别计数 + 未确认数量，用于首页 KPI 和班报。</summary>
    public (int Active, int Unacknowledged, int Critical, int High, int Low) GetStatistics()
    {
        var alarms = ActiveAlarms;
        return (
            alarms.Count,
            alarms.Count(a => !a.IsAcknowledged),
            alarms.Count(a => a.Level == AlarmLevel.Critical),
            alarms.Count(a => a.Level == AlarmLevel.High),
            alarms.Count(a => a.Level == AlarmLevel.Low));
    }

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

            // 被抑制的点位直接跳过判断，屏蔽期内的报警不产生也不参与恢复
            if (IsShelved(tagId)) continue;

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
