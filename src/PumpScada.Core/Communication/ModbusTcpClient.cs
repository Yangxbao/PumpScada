using System.Net.Sockets;

namespace PumpScada.Core.Communication;

/// <summary>
/// 手写的 Modbus TCP 主站（只实现上位机最常用的 03 读保持寄存器 / 06 写单个寄存器）。
/// 不引入任何第三方通讯库，方便学习报文结构，也方便二次扩展 01/02/04/05/16 功能码。
///
/// 报文结构：
///   MBAP 头：事务号(2) + 协议号(2)=0 + 后续长度(2) + 从站号(1)
///   PDU    ：功能码(1) + 数据(n)
/// </summary>
public sealed class ModbusTcpClient : IPlcClient
{
    private readonly string _host;
    private readonly int _port;
    private readonly byte _unitId;
    private readonly int _timeoutMs;
    private readonly SemaphoreSlim _sync = new(1, 1);

    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private ushort _transactionId;
    private volatile bool _connected;

    public ModbusTcpClient(string host, int port = 502, byte unitId = 1, int timeoutMs = 1500)
    {
        _host = host;
        _port = port;
        _unitId = unitId;
        _timeoutMs = timeoutMs;
    }

    public string Name => $"Modbus TCP {_host}:{_port} / 从站 {_unitId}";

    public bool IsConnected => _connected && _tcp?.Connected == true;

    public event EventHandler<PlcLogEventArgs>? Log;

    public async Task<bool> ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (IsConnected) return true;

        try
        {
            CloseSocket();
            _tcp = new TcpClient { NoDelay = true };
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_timeoutMs);
            await _tcp.ConnectAsync(_host, _port, timeout.Token).ConfigureAwait(false);
            _stream = _tcp.GetStream();
            _connected = true;
            Log?.Invoke(this, new PlcLogEventArgs($"已连接 {Name}"));
            return true;
        }
        catch (Exception ex)
        {
            _connected = false;
            Log?.Invoke(this, new PlcLogEventArgs($"连接 {Name} 失败：{ex.Message}", true));
            return false;
        }
    }

    public void Disconnect()
    {
        _connected = false;
        CloseSocket();
        Log?.Invoke(this, new PlcLogEventArgs($"已断开 {Name}", true));
    }

    public async Task<ushort[]> ReadHoldingRegistersAsync(ushort start, ushort count, CancellationToken cancellationToken = default)
    {
        if (count is 0 or > 125)
            throw new ArgumentOutOfRangeException(nameof(count), "Modbus 一次最多读 125 个寄存器。");

        await _sync.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureConnected();

            var tid = NextTransactionId();
            var request = new byte[12];
            WriteHeader(request, tid, 6);
            request[7] = 0x03;
            request[8] = (byte)(start >> 8);
            request[9] = (byte)start;
            request[10] = (byte)(count >> 8);
            request[11] = (byte)count;

            await _stream!.WriteAsync(request, cancellationToken).ConfigureAwait(false);
            var pdu = await ReadPduAsync(tid, cancellationToken).ConfigureAwait(false);

            if (pdu[0] != 0x03)
                throw new IOException($"响应功能码不匹配：0x{pdu[0]:X2}");

            var byteCount = pdu[1];
            if (byteCount != count * 2)
                throw new IOException($"响应字节数不匹配：期望 {count * 2}，实际 {byteCount}");

            var values = new ushort[count];
            for (var i = 0; i < count; i++)
                values[i] = (ushort)((pdu[2 + i * 2] << 8) | pdu[3 + i * 2]);

            return values;
        }
        finally
        {
            _sync.Release();
        }
    }

    public async Task WriteSingleRegisterAsync(ushort address, ushort value, CancellationToken cancellationToken = default)
    {
        await _sync.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureConnected();

            var tid = NextTransactionId();
            var request = new byte[12];
            WriteHeader(request, tid, 6);
            request[7] = 0x06;
            request[8] = (byte)(address >> 8);
            request[9] = (byte)address;
            request[10] = (byte)(value >> 8);
            request[11] = (byte)value;

            await _stream!.WriteAsync(request, cancellationToken).ConfigureAwait(false);
            var pdu = await ReadPduAsync(tid, cancellationToken).ConfigureAwait(false);

            if (pdu[0] != 0x06)
                throw new IOException($"写寄存器响应异常：0x{pdu[0]:X2}");

            Log?.Invoke(this, new PlcLogEventArgs($"写入 {address} = {value} 成功"));
        }
        finally
        {
            _sync.Release();
        }
    }

    private void WriteHeader(byte[] frame, ushort transactionId, ushort length)
    {
        frame[0] = (byte)(transactionId >> 8);
        frame[1] = (byte)transactionId;
        frame[2] = 0;   // 协议标识
        frame[3] = 0;
        frame[4] = (byte)(length >> 8);
        frame[5] = (byte)length;
        frame[6] = _unitId;
    }

    private async Task<byte[]> ReadPduAsync(ushort expectedTransactionId, CancellationToken cancellationToken)
    {
        var header = new byte[7];
        await ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);

        var tid = (ushort)((header[0] << 8) | header[1]);
        if (tid != expectedTransactionId)
            throw new IOException($"事务号错位：期望 {expectedTransactionId}，实际 {tid}");

        if (header[6] != _unitId)
            throw new IOException($"从站号不匹配：期望 {_unitId}，实际 {header[6]}");

        var length = (header[4] << 8) | header[5];   // 含从站号的后续字节数
        if (length < 2 || length > 260)
            throw new IOException($"MBAP 长度字段非法：{length}");

        var pdu = new byte[length - 1];
        await ReadExactlyAsync(pdu, cancellationToken).ConfigureAwait(false);

        if ((pdu[0] & 0x80) != 0)
            throw new ModbusException(pdu[1]);

        return pdu;
    }

    private async Task ReadExactlyAsync(byte[] buffer, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeoutMs);
        await _stream!.ReadExactlyAsync(buffer.AsMemory(), timeout.Token).ConfigureAwait(false);
    }

    private ushort NextTransactionId() => ++_transactionId;

    private void EnsureConnected()
    {
        if (!IsConnected || _stream is null)
            throw new IOException("PLC 未连接。");
    }

    private void CloseSocket()
    {
        try { _stream?.Dispose(); } catch { /* 忽略 */ }
        try { _tcp?.Dispose(); } catch { /* 忽略 */ }
        _stream = null;
        _tcp = null;
    }

    public void Dispose()
    {
        _connected = false;
        CloseSocket();
        _sync.Dispose();
    }
}
