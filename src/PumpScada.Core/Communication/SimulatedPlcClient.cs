using PumpScada.Core.Simulation;

namespace PumpScada.Core.Communication;

/// <summary>
/// 进程内仿真客户端：不需要 PLC、不需要装任何驱动，开箱即可看到数据在动。
/// 它和 Modbus 客户端实现同一个 IPlcClient，所以界面层完全感知不到区别。
/// </summary>
public sealed class SimulatedPlcClient : IPlcClient
{
    private readonly PumpStationSimulator _simulator;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private volatile bool _connected;

    public SimulatedPlcClient(PumpStationSimulator simulator) => _simulator = simulator;

    public string Name => "内置仿真设备（Simulator）";

    public bool IsConnected => _connected;

    public PumpStationSimulator Simulator => _simulator;

    public event EventHandler<PlcLogEventArgs>? Log;

    public async Task<bool> ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (_connected) return true;

        await Task.Delay(200, cancellationToken).ConfigureAwait(false);
        _connected = true;
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => SimulationLoopAsync(_cts.Token));
        Log?.Invoke(this, new PlcLogEventArgs("仿真设备已连接，工艺模型开始运行。"));
        return true;
    }

    public void Disconnect()
    {
        if (!_connected) return;

        _connected = false;
        _cts?.Cancel();
        Log?.Invoke(this, new PlcLogEventArgs("仿真设备已断开。", true));
    }

    public async Task<ushort[]> ReadHoldingRegistersAsync(ushort start, ushort count, CancellationToken cancellationToken = default)
    {
        if (!_connected) throw new InvalidOperationException("仿真设备未连接。");
        if (count is 0 or > 125) throw new ArgumentOutOfRangeException(nameof(count), "一次读取 1~125 个寄存器。");

        // 模拟真实网络的往返延时
        await Task.Delay(12, cancellationToken).ConfigureAwait(false);

        var buffer = new ushort[count];
        lock (_simulator.SyncRoot)
        {
            Array.Copy(_simulator.Registers, start, buffer, 0, count);
        }

        return buffer;
    }

    public async Task WriteSingleRegisterAsync(ushort address, ushort value, CancellationToken cancellationToken = default)
    {
        if (!_connected) throw new InvalidOperationException("仿真设备未连接。");

        await Task.Delay(18, cancellationToken).ConfigureAwait(false);
        lock (_simulator.SyncRoot)
        {
            _simulator.Registers[address] = value;
        }

        Log?.Invoke(this, new PlcLogEventArgs($"写入寄存器 {address} = {value}"));
    }

    private async Task SimulationLoopAsync(CancellationToken token)
    {
        var last = DateTime.UtcNow;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                var now = DateTime.UtcNow;
                var seconds = (now - last).TotalSeconds;
                last = now;
                _simulator.Step(seconds);
            }
        }
        catch (OperationCanceledException)
        {
            // 正常退出
        }
    }

    public void Dispose() => Disconnect();
}
