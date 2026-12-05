using PumpScada.Core.Communication;
using PumpScada.Core.Configuration;
using PumpScada.Core.Models;
using PumpScada.Core.Services;
using PumpScada.Core.Simulation;

namespace PumpScada.App;

/// <summary>
/// 运行期门面：所有服务由 DI 容器装配好后注入，页面只依赖它一个对象。
/// 这里不 new 任何服务，方便日后替换实现（比如把 SQLite 换成 SQL Server）。
/// </summary>
public sealed class AppRuntime : IDisposable
{
    private DateTime _lastSampleTime = DateTime.MinValue;
    private readonly object _logSync = new();
    private readonly List<string> _logs = new();

    public AppRuntime(
        AppOptions options,
        TagCatalog catalog,
        HistoryRepository history,
        UserService users,
        AuditService audit,
        AlarmEngine alarmEngine,
        DataAcquisitionService acquisition,
        ControlService control,
        DeviceRegistry devices,
        ShiftStatisticsService shifts,
        IPlcClient client,
        PumpStationSimulator? simulator)
    {
        Options = options;
        Catalog = catalog;
        History = history;
        Users = users;
        Audit = audit;
        AlarmEngine = alarmEngine;
        Acquisition = acquisition;
        Control = control;
        Devices = devices;
        Shifts = shifts;
        Client = client;
        Simulator = simulator;
        BaseDirectory = AppContext.BaseDirectory;

        Acquisition.SnapshotReady += OnSnapshotReady;
        Acquisition.ConnectionStateChanged += (_, state) => ConnectionState = state;
        Acquisition.Log += (_, e) => AddLog(e.Message);

        AlarmEngine.AlarmRaised += (_, record) =>
        {
            History.InsertAlarm(record);
            AddLog($"[报警] {record.LevelText} · {record.Message}");
            AlarmRaised?.Invoke(this, record);
        };

        AlarmEngine.AlarmCleared += (_, record) =>
        {
            History.MarkAlarmCleared(record.DbId, record.ClearedAt ?? DateTime.Now);
            AddLog($"[恢复] {record.TagName} 报警恢复");
            AlarmCleared?.Invoke(this, record);
        };

        Users.CurrentUserChanged += (_, user) =>
        {
            UserChanged?.Invoke(this, user);
        };
    }

    public string BaseDirectory { get; }

    public AppOptions Options { get; }

    public TagCatalog Catalog { get; }

    public HistoryRepository History { get; }

    public UserService Users { get; }

    public AuditService Audit { get; }

    public DataAcquisitionService Acquisition { get; }

    public ControlService Control { get; }

    public DeviceRegistry Devices { get; }

    public ShiftStatisticsService Shifts { get; }

    public AlarmEngine AlarmEngine { get; }

    public IPlcClient Client { get; }

    public PumpStationSimulator? Simulator { get; }

    public IReadOnlyDictionary<string, double> Snapshot { get; private set; } = new Dictionary<string, double>();

    public DateTime LastSnapshotTime { get; private set; }

    public string ConnectionState { get; private set; } = "未连接";

    public bool IsOperator => Users.Can(Permission.OperateDevice);

    public string OperatorName => Users.Current is { } user ? $"{user.DisplayName}（{user.RoleText}）" : "未登录";

    public event EventHandler<SnapshotEventArgs>? SnapshotReceived;

    public event EventHandler<AlarmRecord>? AlarmRaised;

    public event EventHandler<AlarmRecord>? AlarmCleared;

    public event EventHandler<UserAccount?>? UserChanged;

    public event EventHandler<string>? LogAdded;

    public void Start()
    {
        Acquisition.Start();
        Task.Run(() => History.Purge(Options.HistoryRetentionDays));
        Audit.Write(AuditCategory.System, "系统启动", $"通讯模式 {Options.Mode}，轮询 {Options.PollIntervalMs}ms");
    }

    public (bool Ok, string Message) Login(string user, string password)
    {
        var result = Users.SignIn(user, password);
        Audit.Write(AuditCategory.Login, result.Ok ? "登录成功" : "登录失败", $"{user}：{result.Message}", result.Ok);
        AddLog($"[登录] {user} → {result.Message}");
        return result;
    }

    public void Logout()
    {
        var name = Users.Current?.UserName ?? string.Empty;
        Audit.Write(AuditCategory.Login, "注销", name);
        Users.SignOut();
        AddLog($"[登录] {name} 已注销");
    }

    public double Get(string tagId) => Snapshot.TryGetValue(tagId, out var value) ? value : 0;

    /// <summary>下发控制命令：权限 → 联锁 → 写入 → 审计，全在 ControlService 里。</summary>
    public Task<(bool Ok, string Message)> ExecuteCommandAsync(ushort address, bool on, string deviceName, string deviceKey)
        => Control.SetDeviceAsync(deviceKey, deviceName, address, on);

    /// <summary>确认报警。确认动作本身也要审计。</summary>
    public bool Acknowledge(AlarmRecord record)
    {
        var user = Users.Current?.UserName;
        if (user is null)
        {
            return false;
        }

        if (!Users.Can(Permission.AcknowledgeAlarm))
        {
            return false;
        }

        var ok = AlarmEngine.Acknowledge(record, user);
        if (ok)
        {
            History.AckAlarm(record.DbId, record.AckAt ?? DateTime.Now, user);
            Audit.Write(AuditCategory.Alarm, "确认报警", $"{record.TagName}：{record.Message}");
            AddLog($"[确认] {user} 确认报警 {record.TagName}");
        }

        return ok;
    }

    public int AcknowledgeAll()
    {
        var user = Users.Current?.UserName;
        if (user is null || !Users.Can(Permission.AcknowledgeAlarm)) return 0;

        var count = AlarmEngine.AcknowledgeAll(user);
        foreach (var record in AlarmEngine.ActiveAlarms.Where(a => a.IsAcknowledged))
        {
            History.AckAlarm(record.DbId, record.AckAt ?? DateTime.Now, user);
        }

        Audit.Write(AuditCategory.Alarm, "一键确认", $"确认 {count} 条活动报警");
        return count;
    }

    public void ShelveAlarm(string tagId, int minutes)
    {
        if (!Users.Can(Permission.OperateDevice)) return;
        AlarmEngine.Shelve(tagId, TimeSpan.FromMinutes(minutes));
        Audit.Write(AuditCategory.Alarm, "报警抑制", $"{tagId} 抑制 {minutes} 分钟");
        AddLog($"[抑制] {Catalog[tagId].Name} 报警抑制 {minutes} 分钟");
    }

    private void OnSnapshotReady(object? sender, SnapshotEventArgs e)
    {
        Snapshot = e.Values;
        LastSnapshotTime = e.Timestamp;

        AlarmEngine.Evaluate(e.Values, e.Timestamp);
        Devices.OnSnapshot(e.Values, e.Timestamp);

        var runningPumps = Count("Pump1.State") + Count("Pump2.State") + Count("CircPump1.State") + Count("CircPump2.State");
        Shifts.Accumulate(Get("Flow.Rate"), runningPumps, e.Timestamp);

        if ((e.Timestamp - _lastSampleTime).TotalSeconds >= Options.SampleIntervalSeconds)
        {
            _lastSampleTime = e.Timestamp;
            SaveSamples(e);
        }

        SnapshotReceived?.Invoke(this, e);

        int Count(string tag) => e.Values.TryGetValue(tag, out var v) && v >= 0.5 ? 1 : 0;
    }

    private void SaveSamples(SnapshotEventArgs snapshot)
    {
        try
        {
            var batch = snapshot.Values
                .Where(pair => Catalog.TryGet(pair.Key, out var tag) && !tag.IsState)
                .Select(pair => (pair.Key, snapshot.Timestamp, pair.Value))
                .ToList();

            if (batch.Count > 0) History.InsertSamples(batch);
        }
        catch (Exception ex)
        {
            AddLog($"[入库失败] {ex.Message}");
        }
    }

    public void AddLog(string message)
    {
        lock (_logSync)
        {
            _logs.Add($"{DateTime.Now:HH:mm:ss}  {message}");
            if (_logs.Count > 500) _logs.RemoveRange(0, 200);
        }

        LogAdded?.Invoke(this, message);
    }

    public IReadOnlyList<string> Logs
    {
        get
        {
            lock (_logSync)
            {
                return _logs.ToList();
            }
        }
    }

    public void Dispose()
    {
        Acquisition.SnapshotReady -= OnSnapshotReady;
        Acquisition.Dispose();
        Devices.Flush();
        Shifts.Close(DateTime.Now);
        History.Dispose();
    }
}
