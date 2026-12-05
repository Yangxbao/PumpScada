using PumpScada.Core.Models;

namespace PumpScada.Core.Services;

/// <summary>
/// 设备台账服务：把"运行状态"积分成"运行小时 / 启停次数 / 故障次数"。
/// 这些指标直接对应检修计划，所以要周期性落库，程序重启也不丢。
/// </summary>
public sealed class DeviceRegistry
{
    private readonly HistoryRepository _repository;
    private readonly List<DeviceRuntime> _devices;
    private readonly Dictionary<string, DateTime> _lastUpdate = new();
    private DateTime _lastPersist = DateTime.MinValue;

    public DeviceRegistry(HistoryRepository repository, IEnumerable<(string Key, string Name, string TagId)> definitions)
    {
        _repository = repository;
        _devices = new List<DeviceRuntime>();

        var persisted = repository.QueryDevices().ToDictionary(d => d.Key, d => d, StringComparer.OrdinalIgnoreCase);

        foreach (var definition in definitions)
        {
            var device = persisted.TryGetValue(definition.Key, out var saved)
                ? saved
                : new DeviceRuntime { Key = definition.Key };

            device.Name = definition.Name;
            device.TagId = definition.TagId;
            _devices.Add(device);
            _lastUpdate[device.Key] = DateTime.MinValue;
        }
    }

    public IReadOnlyList<DeviceRuntime> Devices => _devices;

    public event EventHandler<DeviceRuntime>? StateChanged;

    public DeviceRuntime? Get(string key) => _devices.FirstOrDefault(d => d.Key == key);

    /// <summary>每个采集周期调用一次，按真实时间差累加运行秒数。</summary>
    public void OnSnapshot(IReadOnlyDictionary<string, double> values, DateTime timestamp)
    {
        foreach (var device in _devices)
        {
            if (!values.TryGetValue(device.TagId, out var raw)) continue;

            var state = (int)Math.Round(raw);
            var previousState = device.StateValue;
            var previousRunning = device.IsRunning;

            var last = _lastUpdate[device.Key];
            if (last != DateTime.MinValue && previousRunning)
            {
                var delta = (timestamp - last).TotalSeconds;
                if (delta is > 0 and < 60)
                {
                    device.TotalSeconds += delta;
                }
            }

            device.StateValue = state;
            device.IsRunning = state == 1;

            if (device.IsRunning && !previousRunning)
            {
                device.StartCount++;
                device.LastStart = timestamp;
                StateChanged?.Invoke(this, device);
            }
            else if (!device.IsRunning && previousRunning)
            {
                device.LastStop = timestamp;
                StateChanged?.Invoke(this, device);
            }

            if (state == 2 && previousState != 2)
            {
                device.FaultCount++;
                StateChanged?.Invoke(this, device);
            }

            _lastUpdate[device.Key] = timestamp;
        }

        if ((timestamp - _lastPersist).TotalSeconds >= 30)
        {
            _lastPersist = timestamp;
            Flush();
        }
    }

    public void Flush()
    {
        foreach (var device in _devices)
        {
            try
            {
                _repository.SaveDevice(device);
            }
            catch
            {
                // 台账写失败不影响实时监控
            }
        }
    }

    /// <summary>预览：某台设备按当前启停节奏，预计多久到保养期。</summary>
    public string MaintenanceHint(DeviceRuntime device)
        => device.MaintenanceDue
            ? "已到 2000h 保养点"
            : $"剩余 {2000 - device.TotalHours:F0} h";
}
