using System.Text.Json;
using System.Text.Json.Serialization;

namespace PumpScada.Core.Configuration;

/// <summary>工艺图上单个设备的逻辑坐标（设计画布 1700×860）。</summary>
public readonly record struct LayoutBox(float X, float Y, float Width, float Height);

/// <summary>
/// 工艺流程图布局方案：谁摆在哪儿、多大。
///
/// 真实组态软件里画面是可编辑的，工程师按现场管路走向拖设备；这里把结果存成 JSON，
/// 放在程序目录下，换台电脑拷过去也能还原同一张图。
/// </summary>
public sealed class FlowLayout
{
    public const float DesignWidth = 1700f;
    public const float DesignHeight = 860f;

    /// <summary>设备键 → 坐标。键与 ProcessFlowPanel 里的控件名一致。</summary>
    [JsonPropertyName("devices")]
    public Dictionary<string, LayoutBox> Devices { get; set; } = new();

    /// <summary>方案备注，界面上显示"XX 修改"用。</summary>
    [JsonPropertyName("note")]
    public string Note { get; set; } = string.Empty;

    [JsonPropertyName("updatedAt")]
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public FlowLayout Clone() => new()
    {
        Devices = Devices.ToDictionary(p => p.Key, p => p.Value),
        Note = Note,
        UpdatedAt = UpdatedAt
    };

    /// <summary>把坐标夹回画布内，防止手滑把设备拖出去再也点不到。</summary>
    public void ClampToCanvas()
    {
        foreach (var key in Devices.Keys.ToList())
        {
            var box = Devices[key];
            var width = Math.Clamp(box.Width, 24f, DesignWidth / 2f);
            var height = Math.Clamp(box.Height, 18f, DesignHeight / 2f);
            var x = Math.Clamp(box.X, 0f, DesignWidth - width);
            var y = Math.Clamp(box.Y, 0f, DesignHeight - height);
            Devices[key] = new LayoutBox(x, y, width, height);
        }
    }
}

/// <summary>布局方案的读写。读失败一律回落默认，不让一个坏文件把画面整崩。</summary>
public static class FlowLayoutStore
{
    public const string FileName = "flow-layout.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, FileName);

    public static FlowLayout? Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            var layout = JsonSerializer.Deserialize<FlowLayout>(json, Options);
            if (layout is null || layout.Devices.Count == 0) return null;
            layout.ClampToCanvas();
            return layout;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void Save(FlowLayout layout, string path)
    {
        layout.ClampToCanvas();
        layout.UpdatedAt = DateTime.Now;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(layout, Options));
    }

    public static void Delete(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }
}
