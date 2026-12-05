using System.IO.Ports;

namespace PumpScada.Core.Communication;

/// <summary>
/// Modbus RTU 串口客户端（RS485 两线制，现场最常用的接法）。
/// 和 TCP 版的区别：没有 MBAP 头，靠 3.5 字符间隔分帧、靠 CRC16 校验。
/// 这里用"按预期长度读满"代替精确的 3.5 字符定时，够用且稳定。
/// </summary>
public sealed class ModbusRtuClient : IPlcClient
{
    private readonly string _portName;
    private readonly int _baudRate;
    private readonly Parity _parity;
    private readonly int _dataBits;
    private readonly StopBits _stopBits;
    private readonly byte _slaveId;
    private readonly object _sync = new();

    private SerialPort? _port;
    private bool _disposed;

    public ModbusRtuClient(string portName, int baudRate = 9600, Parity parity = Parity.None,
        int dataBits = 8, StopBits stopBits = StopBits.One, byte slaveId = 1, int timeoutMs = 800)
    {
        _portName = portName;
        _baudRate = baudRate;
        _parity = parity;
        _dataBits = dataBits;
        _stopBits = stopBits;
        _slaveId = slaveId;
        TimeoutMs = timeoutMs;
    }

    public string Name => $"Modbus RTU {_portName}@{_baudRate}";

    public bool IsConnected => _port?.IsOpen == true;

    public int TimeoutMs { get; set; }

    public event EventHandler<PlcLogEventArgs>? Log;

    public Task<bool> ConnectAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            lock (_sync)
            {
                _port?.Dispose();
                _port = new SerialPort(_portName, _baudRate, _parity, _dataBits, _stopBits)
                {
                    ReadTimeout = TimeoutMs,
                    WriteTimeout = TimeoutMs
                };
                _port.Open();
            }

            Log?.Invoke(this, new PlcLogEventArgs($"串口 {_portName} 已打开（{_baudRate},{_dataBits},{_parity},{_stopBits}）"));
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            Log?.Invoke(this, new PlcLogEventArgs($"串口打开失败：{ex.Message}", true));
            return Task.FromResult(false);
        }
    }

    public void Disconnect()
    {
        lock (_sync)
        {
            try
            {
                _port?.Close();
                _port?.Dispose();
            }
            catch
            {
                // 关闭失败不影响上层重连
            }
            finally
            {
                _port = null;
            }
        }
    }

    public Task<ushort[]> ReadHoldingRegistersAsync(ushort start, ushort count, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            var request = new byte[6];
            request[0] = _slaveId;
            request[1] = 0x03;
            request[2] = (byte)(start >> 8);
            request[3] = (byte)(start & 0xFF);
            request[4] = (byte)(count >> 8);
            request[5] = (byte)(count & 0xFF);

            var expected = 5 + count * 2;
            var response = Transact(request, expected);

            if (response[1] == 0x83) throw new ModbusException(response[2]);

            var byteCount = response[2];
            if (byteCount != count * 2) throw new ModbusException(0x03);

            var values = new ushort[count];
            for (var i = 0; i < count; i++)
            {
                values[i] = (ushort)((response[3 + i * 2] << 8) | response[4 + i * 2]);
            }

            return values;
        }, cancellationToken);

    public Task WriteSingleRegisterAsync(ushort address, ushort value, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            var request = new byte[6];
            request[0] = _slaveId;
            request[1] = 0x06;
            request[2] = (byte)(address >> 8);
            request[3] = (byte)(address & 0xFF);
            request[4] = (byte)(value >> 8);
            request[5] = (byte)(value & 0xFF);

            var response = Transact(request, 8);
            if (response[1] == 0x86) throw new ModbusException(response[2]);
            if (!ModbusCrc16.Validate(response)) throw new ModbusException(0x04);
        }, cancellationToken);

    /// <summary>发一帧、收一帧。串口是独占资源，必须串行化。</summary>
    private byte[] Transact(byte[] request, int expectedLength)
    {
        lock (_sync)
        {
            var port = _port ?? throw new InvalidOperationException("串口未打开");
            if (!port.IsOpen) throw new InvalidOperationException("串口已关闭");

            port.DiscardInBuffer();
            port.Write(ModbusCrc16.Append(request), 0, request.Length + 2);

            var buffer = new byte[expectedLength];
            var offset = 0;
            while (offset < expectedLength)
            {
                var read = port.Read(buffer, offset, expectedLength - offset);
                if (read <= 0) throw new ModbusException(0x05);
                offset += read;
            }

            if (!ModbusCrc16.Validate(buffer))
            {
                throw new ModbusException(0x04);
            }

            return buffer;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Disconnect();
    }
}
