using PumpScada.Core.Communication;
using PumpScada.Core.Configuration;
using PumpScada.Core.Models;
using PumpScada.Core.Services;
using PumpScada.Core.Simulation;

namespace PumpScada.App;

/// <summary>
/// 运行期容器：把配置、采集、报警、历史库、登录状态集中在一起，
/// 页面只拿它一个对象，避免到处 new 服务。
/// </summary>
public sealed class AppRuntime : IDisposable
{
    private DateTime _lastSampleTime = DateTime.MinValue;
    private readonly object _logSync = new();
    private readonly List<string> _logs = new();

    public AppRuntime(string baseDirectory)
    {
        BaseDirectory = baseDirectory;
        Options = AppOptions.Load(Path.Combine(baseDirectory, "appsettings.json"));
        Catalog = TagCatalog.Load(Path.Combine(baseDirectory, "tags.json"));
        History = new HistoryRepository(Path.Combine(baseDirectory, "data", "history.db"));

        IPlcClient client;
        if (Options.IsSimulator)
        {
            Simulator = new PumpStationSimulator();
            client = new SimulatedPlcClient(Simulator);
        }
        else
        {
            client = new ModbusTcpClient(Options.Host, Options.Port, Options.UnitId);
        }

        Acquisition = new DataAcquisitionService(client, Catalog, Options);
        AlarmEngine = new AlarmEngine(Catalog);

        Acquisition.SnapshotReady += OnSnapshotReady;
        Acquisition.ConnectionStateChanged += (_, state) => ConnectionState = state;
        Acquisition.Log += (_, e) => AddLog(e.Message);

        AlarmEngine.AlarmRaised += (_, record) =>
        {
            History.InsertAlarm(record);
            AddLog($"[报警] {record.Message}");
            AlarmRaised?.Invoke(this, record);
        };

        AlarmEngine.AlarmCleared += (_, record) =>
        {
            History.MarkAlarmCleared(record.DbId, record.ClearedAt ?? DateTime.Now);
            AddLog($"[恢复] {record.TagName} 报警恢复");
            AlarmCleared?.Invoke(this, record);
        };
    }

    public string BaseDirectory { get; }

    public AppOptions Options { get; }

    public TagCatalog Catalog { get; }

    public HistoryRepository History { get; }

    public DataAcquisitionService Acquisition { get; }

    public AlarmEngine AlarmEngine { get; }

    public PumpStationSimulator? Simulator { get; }

    public IReadOnlyDictionary<string, double> Snapshot { get; private set; } = new Dictionary<string, double>();

    public DateTime LastSnapshotTime { get; private set; }

    public string ConnectionState { get; private set; } = "未连接";

    public bool IsOperator { get; private set; }

    public string OperatorName { get; private set; } = "未登录";

    public event EventHandler<SnapshotEventArgs>? SnapshotReceived;

    public event EventHandler<AlarmRecord>? AlarmRaised;

    public event EventHandler<AlarmRecord>? AlarmCleared;

    public event EventHandler<string>? LogAdded;

    public void Start()
    {
        Acquisition.Start();
        Task.Run(() => History.Purge(Options.HistoryRetentionDays));
    }

    public bool Login(string user, string password)
    {
        if (!string.Equals(user, Options.OperatorUser, StringComparison.OrdinalIgnoreCase) ||
            password != Options.OperatorPassword)
        {
            return false;
        }

        IsOperator = true;
        OperatorName = user;
        AddLog($"[登录] 操作员 {user} 登录成功");
        return true;
    }

    public void Logout()
    {
        AddLog($"[登录] 操作员 {OperatorName} 已注销");
        IsOperator = false;
        OperatorName = "未登录";
    }

    public double Get(string tagId) => Snapshot.TryGetValue(tagId, out var value) ? value : 0;

    /// <summary>下发控制命令，未登录时直接拒绝。</summary>
    public async Task<(bool Ok, string Message)> ExecuteCommandAsync(ushort address, bool on, string deviceName)
    {
        if (!IsOperator) return (false, "请先登录操作员账号。");

        try
        {
            await Acquisition.WriteCommandAsync(address, on);
            var message = $"{deviceName} → {(on ? "启动/开阀" : "停止/关阀")}";
            AddLog($"[操作] {OperatorName} {message}");
            return (true, message);
        }
        catch (Exception ex)
        {
            AddLog($"[操作失败] {deviceName}：{ex.Message}");
            return (false, ex.Message);
        }
    }

    private void OnSnapshotReady(object? sender, SnapshotEventArgs e)
    {
        Snapshot = e.Values;
        LastSnapshotTime = e.Timestamp;

        AlarmEngine.Evaluate(e.Values, e.Timestamp);

        if ((e.Timestamp - _lastSampleTime).TotalSeconds >= Options.SampleIntervalSeconds)
        {
            _lastSampleTime = e.Timestamp;
            SaveSamples(e);
        }

        SnapshotReceived?.Invoke(this, e);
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
        History.Dispose();
    }
}
