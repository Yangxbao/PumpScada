using PumpScada.Core.Configuration;
using Xunit;

namespace PumpScada.Tests;

/// <summary>工艺图布局方案的存取与保护：坏文件不崩、越界坐标被夹回画布。</summary>
public class FlowLayoutTests
{
    [Fact]
    public void Save_Then_Load_Restores_Every_Device()
    {
        var path = Path.Combine(Path.GetTempPath(), $"flow-{Guid.NewGuid():N}.json");
        try
        {
            var layout = new FlowLayout { Note = "engineer" };
            layout.Devices["Tank1"] = new LayoutBox(410, 130, 100, 180);
            layout.Devices["Pump4"] = new LayoutBox(1080, 470, 74, 88);

            FlowLayoutStore.Save(layout, path);
            var loaded = FlowLayoutStore.Load(path);

            Assert.NotNull(loaded);
            Assert.Equal(2, loaded!.Devices.Count);
            Assert.Equal(410, loaded.Devices["Tank1"].X, 3);
            Assert.Equal(88, loaded.Devices["Pump4"].Height, 3);
            Assert.Equal("engineer", loaded.Note);
        }
        finally
        {
            FlowLayoutStore.Delete(path);
        }
    }

    [Fact]
    public void Load_Returns_Null_When_File_Missing_Or_Broken()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"none-{Guid.NewGuid():N}.json");
        Assert.Null(FlowLayoutStore.Load(missing));

        var broken = Path.Combine(Path.GetTempPath(), $"broken-{Guid.NewGuid():N}.json");
        File.WriteAllText(broken, "{ this is not json");
        try
        {
            Assert.Null(FlowLayoutStore.Load(broken));
        }
        finally
        {
            File.Delete(broken);
        }
    }

    [Fact]
    public void ClampToCanvas_Keeps_Devices_Reachable()
    {
        var layout = new FlowLayout();
        layout.Devices["Tank3"] = new LayoutBox(-500, 5000, 108, 236);

        layout.ClampToCanvas();

        var box = layout.Devices["Tank3"];
        Assert.InRange(box.X, 0, FlowLayout.DesignWidth - box.Width);
        Assert.InRange(box.Y, 0, FlowLayout.DesignHeight - box.Height);
    }
}
