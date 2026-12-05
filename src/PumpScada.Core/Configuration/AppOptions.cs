using System.Text.Json;

namespace PumpScada.Core.Configuration;

/// <summary>
/// 程序运行参数。appsettings.json 放在 exe 同级目录，改了重启即可生效。
/// </summary>
public sealed class AppOptions
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    /// <summary>Simulator = 内置仿真；ModbusTcp = 连真实 PLC / 仿真从站；ModbusRtu = 走 RS485 串口。</summary>
    public string Mode { get; set; } = "Simulator";

    public string Host { get; set; } = "127.0.0.1";

    public int Port { get; set; } = 502;

    public byte UnitId { get; set; } = 1;

    /// <summary>RTU 串口参数，Mode=ModbusRtu 时生效。</summary>
    public string SerialPort { get; set; } = "COM3";

    public int BaudRate { get; set; } = 9600;

    public string Parity { get; set; } = "None";

    public int DataBits { get; set; } = 8;

    public string StopBits { get; set; } = "One";

    /// <summary>轮询周期（毫秒），现场一般 200~1000。</summary>
    public int PollIntervalMs { get; set; } = 500;

    /// <summary>历史数据入库周期（秒）。</summary>
    public int SampleIntervalSeconds { get; set; } = 5;

    /// <summary>历史数据保留天数。</summary>
    public int HistoryRetentionDays { get; set; } = 30;

    /// <summary>报警声提示开关。</summary>
    public bool AlarmSound { get; set; } = true;

    /// <summary>是否把实时数据推送到外部平台（HTTP JSON），用于对接水务云。</summary>
    public bool TelemetryEnabled { get; set; }

    public string TelemetryUrl { get; set; } = "http://127.0.0.1:8080/api/telemetry";

    public int TelemetryIntervalSeconds { get; set; } = 30;

    /// <summary>单泵额定功率 kW，用于班次电耗估算。</summary>
    public double PumpPowerKw { get; set; } = 7.5;

    /// <summary>允许操作的账号，演示用。生产环境请换成数据库 + 密码哈希。</summary>
    public string OperatorUser { get; set; } = "admin";

    public string OperatorPassword { get; set; } = "123456";

    public bool IsSimulator => string.Equals(Mode, "Simulator", StringComparison.OrdinalIgnoreCase);

    public bool IsRtu => string.Equals(Mode, "ModbusRtu", StringComparison.OrdinalIgnoreCase);

    public static AppOptions Load(string path)
    {
        if (!File.Exists(path))
        {
            var options = new AppOptions();
            options.Save(path);
            return options;
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<AppOptions>(json, JsonOptions) ?? new AppOptions();
    }

    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}
