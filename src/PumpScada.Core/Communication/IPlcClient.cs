namespace PumpScada.Core.Communication;

public sealed class PlcLogEventArgs : EventArgs
{
    public PlcLogEventArgs(string message, bool isError = false)
    {
        Message = message;
        IsError = isError;
    }

    public string Message { get; }

    public bool IsError { get; }
}

/// <summary>
/// PLC 通讯抽象。上层只依赖这个接口，因此"仿真设备"和"真实 Modbus 设备"可以随时互换。
/// 想接西门子 S7，只需要再写一个 S7PlcClient : IPlcClient。
/// </summary>
public interface IPlcClient : IDisposable
{
    string Name { get; }

    bool IsConnected { get; }

    event EventHandler<PlcLogEventArgs>? Log;

    Task<bool> ConnectAsync(CancellationToken cancellationToken = default);

    void Disconnect();

    Task<ushort[]> ReadHoldingRegistersAsync(ushort start, ushort count, CancellationToken cancellationToken = default);

    Task WriteSingleRegisterAsync(ushort address, ushort value, CancellationToken cancellationToken = default);
}

public sealed class ModbusException : Exception
{
    public ModbusException(byte exceptionCode)
        : base($"Modbus 异常响应，异常码 0x{exceptionCode:X2}（{Describe(exceptionCode)}）")
    {
        ExceptionCode = exceptionCode;
    }

    public byte ExceptionCode { get; }

    private static string Describe(byte code) => code switch
    {
        0x01 => "非法功能码",
        0x02 => "非法数据地址",
        0x03 => "非法数据值",
        0x04 => "从站设备故障",
        0x05 => "确认，处理中",
        0x06 => "从站设备忙",
        _ => "未知"
    };
}
