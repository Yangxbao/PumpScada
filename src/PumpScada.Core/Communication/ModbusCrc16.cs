namespace PumpScada.Core.Communication;

/// <summary>
/// Modbus RTU 的 CRC16（多项式 0xA001，低字节在前）。
/// 抽成静态类是为了能单独写单元测试——这是 RTU 通讯最容易错的地方。
/// </summary>
public static class ModbusCrc16
{
    public static ushort Compute(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;

        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                if ((crc & 0x0001) != 0)
                {
                    crc = (ushort)((crc >> 1) ^ 0xA001);
                }
                else
                {
                    crc >>= 1;
                }
            }
        }

        return crc;
    }

    /// <summary>把 CRC 按 Modbus 规定的小端序追加到帧尾。</summary>
    public static byte[] Append(ReadOnlySpan<byte> data)
    {
        var crc = Compute(data);
        var frame = new byte[data.Length + 2];
        data.CopyTo(frame);
        frame[^2] = (byte)(crc & 0xFF);
        frame[^1] = (byte)(crc >> 8);
        return frame;
    }

    public static bool Validate(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < 4) return false;
        var crc = Compute(frame[..^2]);
        return frame[^2] == (byte)(crc & 0xFF) && frame[^1] == (byte)(crc >> 8);
    }
}
