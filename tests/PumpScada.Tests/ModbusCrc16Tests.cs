using PumpScada.Core.Communication;
using Xunit;

namespace PumpScada.Tests;

public class ModbusCrc16Tests
{
    [Fact]
    public void Compute_Matches_Standard_Vector()
    {
        // 标准报文：01 03 00 00 00 0A 的 CRC 应为 0xCDC5（低字节先发 → C5 CD）
        var frame = new byte[] { 0x01, 0x03, 0x00, 0x00, 0x00, 0x0A };
        Assert.Equal(0xCDC5, ModbusCrc16.Compute(frame));
    }

    [Fact]
    public void Append_Produces_Frame_Passing_Validation()
    {
        var frame = new byte[] { 0x01, 0x06, 0x00, 0x14, 0x00, 0x01 };
        var withCrc = ModbusCrc16.Append(frame);

        Assert.Equal(8, withCrc.Length);
        Assert.True(ModbusCrc16.Validate(withCrc));
    }

    [Fact]
    public void Validate_Rejects_Corrupted_Frame()
    {
        var frame = ModbusCrc16.Append(new byte[] { 0x01, 0x03, 0x00, 0x00, 0x00, 0x0A });
        frame[3] = 0xFF;

        Assert.False(ModbusCrc16.Validate(frame));
    }

    [Fact]
    public void Validate_Rejects_Too_Short_Frame()
    {
        Assert.False(ModbusCrc16.Validate(new byte[] { 0x01, 0x03 }));
    }
}
