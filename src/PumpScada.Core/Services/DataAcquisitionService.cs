using System.Diagnostics;
using PumpScada.Core.Communication;
using PumpScada.Core.Configuration;
using PumpScada.Core.Models;

namespace PumpScada.Core.Services;

public sealed class SnapshotEventArgs : EventArgs
{
    public SnapshotEventArgs(IReadOnlyDictionary<string, double> values, DateTime timestamp, double latencyMs, bool connected)
    {
        Values = values;
        Timestamp = timestamp;
        LatencyMs = latencyMs;
        Connected = connected;
    }

    public IReadOnlyDictionary<string, double> Values { get; }

    public DateTime Timestamp { get; }

    public double LatencyMs { get; }

    public bool Connected { get; }
}

/// <summary>
/// 数据采集服务：定时读一块寄存器 → 按点位表换算成工程值 → 抛给界面。
/// 断线自动重连，连续失败 3 次判定为通讯中断并通知界面。
/// </summary>
public sealed class DataAcquisitionService : IDisposable
{
    private readonly IPlcClient _client;
    private readonly TagCatalog _catalog;
    private readonly AppOptions _options;
    private readonly Dictionary<string, double> _values = new();
    private readonly object _valueLock = new();

    private CancellationTokenSource? _cts;
    private Task? _loop;
    private bool _running;

    public DataAcquisitionService(IPlcClient client, TagCatalog catalog, AppOptions options)
    {
        _client = client;
        _catalog = catalog;
        _options = options;
        _client.Log += (_, e) => Log?.Invoke(this, e);
    }

    public IPlcClient Client => _client;

    public bool IsConnected => _client.IsConnected;

    public double LastLatencyMs { get; private set; }

    public long ReadCount { get; private set; }

    public long ErrorCount { get; private set; }

    public DateTime? LastSuccessTime { get; private set; }

    public event EventHandler<SnapshotEventArgs>? SnapshotReady;

    public event EventHandler<string>? ConnectionStateChanged;

    public event EventHandler<PlcLogEventArgs>? Log;

    public void Start()
    {
        if (_running) return;

        _running = true;
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => LoopAsync(_cts.Token));
    }

    public async Task StopAsync()
    {
        if (!_running) return;

        _running = false;
        _cts?.Cancel();
        if (_loop is not null)
        {
            try { await _loop.ConfigureAwait(false); } catch { /* 忽略退出异常 */ }
        }

        _client.Disconnect();
    }

    private async Task LoopAsync(CancellationToken token)
    {
        var consecutiveErrors = 0;

        while (!token.IsCancellationRequested)
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                if (!_client.IsConnected)
                {
                    ConnectionStateChanged?.Invoke(this, "正在连接…");
                    await _client.ConnectAsync(token).ConfigureAwait(false);
                    if (!_client.IsConnected)
                    {
                        ErrorCount++;
                        ConnectionStateChanged?.Invoke(this, "连接失败");
                        await Task.Delay(2000, token).ConfigureAwait(false);
                        continue;
                    }

                    ConnectionStateChanged?.Invoke(this, "已连接");
                }

                var raw = await _client
                    .ReadHoldingRegistersAsync(_catalog.BlockStart, _catalog.BlockCount, token)
                    .ConfigureAwait(false);

                Map(raw);

                stopwatch.Stop();
                LastLatencyMs = stopwatch.Elapsed.TotalMilliseconds;
                LastSuccessTime = DateTime.Now;
                ReadCount++;
                consecutiveErrors = 0;

                SnapshotEventArgs args;
                lock (_valueLock)
                {
                    args = new SnapshotEventArgs(new Dictionary<string, double>(_values), DateTime.Now, LastLatencyMs, true);
                }

                SnapshotReady?.Invoke(this, args);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                ErrorCount++;
                consecutiveErrors++;
                Log?.Invoke(this, new PlcLogEventArgs($"采集失败（{consecutiveErrors}）：{ex.Message}", true));

                if (consecutiveErrors >= 3)
                {
                    _client.Disconnect();
                    consecutiveErrors = 0;
                    ConnectionStateChanged?.Invoke(this, "通讯中断，正在重连…");
                    await Task.Delay(1500, token).ConfigureAwait(false);
                    continue;
                }
            }

            try
            {
                await Task.Delay(_options.PollIntervalMs, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void Map(ushort[] raw)
    {
        lock (_valueLock)
        {
            foreach (var tag in _catalog.Tags)
            {
                if (tag.Address < _catalog.BlockStart) continue;

                var index = tag.Address - _catalog.BlockStart;
                if (index >= raw.Length) continue;

                _values[tag.Id] = tag.ToEngineering(raw[index]);
            }
        }
    }

    public bool TryGetValue(string tagId, out double value)
    {
        lock (_valueLock)
        {
            return _values.TryGetValue(tagId, out value);
        }
    }

    /// <summary>写单个点位（按工程值换算成原始值）。</summary>
    public Task WriteAsync(string tagId, double engineeringValue)
    {
        var tag = _catalog[tagId];
        return _client.WriteSingleRegisterAsync(tag.Address, tag.ToRaw(engineeringValue));
    }

    /// <summary>写控制命令：true = 启动/开阀，false = 停止/关阀。</summary>
    public Task WriteCommandAsync(ushort address, bool on)
        => _client.WriteSingleRegisterAsync(address, (ushort)(on ? 1 : 0));

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _client.Dispose();
    }
}
