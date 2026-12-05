using System.Net;
using System.Net.Sockets;

namespace PumpScada.Simulator;

/// <summary>
/// 极简 Modbus TCP 从站：把 <see cref="PumpScada.Core.Simulation.PumpStationSimulator"/> 的寄存器区
/// 通过 502 端口暴露出去，这样没有 PLC 也能完整测试"真实通讯链路"。
/// 只实现 03（读保持寄存器）和 06（写单个寄存器），够上位机用。
/// </summary>
public sealed class ModbusTcpSlave : IDisposable
{
    private readonly TcpListener _listener;
    private readonly PumpScada.Core.Simulation.PumpStationSimulator _simulator;
    private readonly byte _unitId;
    private readonly CancellationTokenSource _cts = new();

    public ModbusTcpSlave(int port, byte unitId, PumpScada.Core.Simulation.PumpStationSimulator simulator)
    {
        _unitId = unitId;
        _simulator = simulator;
        _listener = new TcpListener(IPAddress.Any, port);
    }

    public void Start()
    {
        _listener.Start();
        _ = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(token);
                _ = Task.Run(() => HandleClientAsync(client, token), token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[从站] 接受连接失败：{ex.Message}");
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken token)
    {
        var endpoint = client.Client.RemoteEndPoint?.ToString() ?? "未知";
        Console.WriteLine($"[从站] 上位机已连接：{endpoint}");

        using (client)
        {
            var stream = client.GetStream();
            var header = new byte[7];

            try
            {
                while (!token.IsCancellationRequested)
                {
                    await stream.ReadExactlyAsync(header, token);
                    var length = (header[4] << 8) | header[5];
                    if (length < 2 || length > 260) break;

                    var pdu = new byte[length - 1];
                    await stream.ReadExactlyAsync(pdu, token);

                    var response = Process(pdu);
                    var frame = new byte[7 + response.Length];
                    frame[0] = header[0];
                    frame[1] = header[1];
                    frame[2] = 0;
                    frame[3] = 0;
                    var frameLength = 1 + response.Length;
                    frame[4] = (byte)(frameLength >> 8);
                    frame[5] = (byte)frameLength;
                    frame[6] = _unitId;

                    Buffer.BlockCopy(response, 0, frame, 7, response.Length);
                    await stream.WriteAsync(frame, token);
                }
            }
            catch (Exception ex) when (ex is EndOfStreamException or IOException or OperationCanceledException)
            {
                // 上位机断开
            }
            finally
            {
                Console.WriteLine($"[从站] 连接已断开：{endpoint}");
            }
        }
    }

    private byte[] Process(byte[] pdu)
    {
        var function = pdu[0];

        switch (function)
        {
            case 0x03:
            {
                var start = (pdu[1] << 8) | pdu[2];
                var count = (pdu[3] << 8) | pdu[4];

                if (count is 0 or > 125 || start + count > _simulator.Registers.Length)
                    return ExceptionResponse(function, 0x02);

                var response = new byte[2 + count * 2];
                response[0] = 0x03;
                response[1] = (byte)(count * 2);

                lock (_simulator.SyncRoot)
                {
                    for (var i = 0; i < count; i++)
                    {
                        var value = _simulator.Registers[start + i];
                        response[2 + i * 2] = (byte)(value >> 8);
                        response[3 + i * 2] = (byte)value;
                    }
                }

                return response;
            }

            case 0x06:
            {
                var address = (pdu[1] << 8) | pdu[2];
                ushort value = (ushort)((pdu[3] << 8) | pdu[4]);

                if (address >= _simulator.Registers.Length)
                    return ExceptionResponse(function, 0x02);

                lock (_simulator.SyncRoot)
                {
                    _simulator.Registers[address] = value;
                }

                Console.WriteLine($"[从站] 收到写入：寄存器 {address} = {value}");
                return new[] { pdu[0], pdu[1], pdu[2], pdu[3], pdu[4] };
            }

            default:
                return ExceptionResponse(function, 0x01);
        }
    }

    private static byte[] ExceptionResponse(byte function, byte code) => new[] { (byte)(function | 0x80), code };

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        _cts.Dispose();
    }
}
