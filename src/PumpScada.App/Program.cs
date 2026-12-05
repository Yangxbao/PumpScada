using System.IO.Ports;
using Microsoft.Extensions.DependencyInjection;
using PumpScada.Core.Communication;
using PumpScada.Core.Configuration;
using PumpScada.Core.Services;
using PumpScada.Core.Simulation;

namespace PumpScada.App;

/// <summary>
/// 组合根：所有服务的生命周期在这里统一管理（DI 容器）。
/// 页面不 new 服务、不碰配置文件，只从 AppRuntime 上取。
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ShowFatal(e.ExceptionObject as Exception);

        ServiceProvider? provider = null;
        AppRuntime? runtime = null;

        try
        {
            provider = BuildServices();
            runtime = provider.GetRequiredService<AppRuntime>();

            using var form = new MainForm(runtime);
            runtime.Start();
            Application.Run(form);
        }
        catch (Exception ex)
        {
            ShowFatal(ex);
        }
        finally
        {
            runtime?.Dispose();
            provider?.Dispose();
        }
    }

    private static ServiceProvider BuildServices()
    {
        var baseDirectory = AppContext.BaseDirectory;
        var options = AppOptions.Load(Path.Combine(baseDirectory, "appsettings.json"));
        var catalog = TagCatalog.Load(Path.Combine(baseDirectory, "tags.json"));
        var simulator = options.IsSimulator ? new PumpStationSimulator() : null;

        var services = new ServiceCollection();

        services.AddSingleton(options);
        services.AddSingleton(catalog);
        services.AddSingleton(_ => new HistoryRepository(Path.Combine(baseDirectory, "data", "history.db")));

        services.AddSingleton<UserService>();
        services.AddSingleton<AuditService>();
        services.AddSingleton<InterlockService>();
        services.AddSingleton<AlarmEngine>();
        services.AddSingleton<ShiftStatisticsService>(sp => new ShiftStatisticsService(
            sp.GetRequiredService<HistoryRepository>())
        {
            PumpPowerKw = options.PumpPowerKw
        });

        services.AddSingleton<IPlcClient>(sp =>
        {
            if (simulator is not null)
            {
                return new SimulatedPlcClient(simulator);
            }

            if (options.IsRtu)
            {
                return new ModbusRtuClient(
                    options.SerialPort,
                    options.BaudRate,
                    Enum.TryParse<Parity>(options.Parity, true, out var parity) ? parity : Parity.None,
                    options.DataBits,
                    Enum.TryParse<StopBits>(options.StopBits, true, out var stopBits) ? stopBits : StopBits.One,
                    options.UnitId);
            }

            return new ModbusTcpClient(options.Host, options.Port, options.UnitId);
        });

        services.AddSingleton<DataAcquisitionService>(sp => new DataAcquisitionService(
            sp.GetRequiredService<IPlcClient>(),
            catalog,
            options));

        services.AddSingleton<ControlService>(sp => new ControlService(
            sp.GetRequiredService<DataAcquisitionService>(),
            sp.GetRequiredService<UserService>(),
            sp.GetRequiredService<InterlockService>(),
            sp.GetRequiredService<AuditService>(),
            () => sp.GetRequiredService<AppRuntime>().Snapshot));

        services.AddSingleton<DeviceRegistry>(sp => new DeviceRegistry(
            sp.GetRequiredService<HistoryRepository>(),
            BuildDeviceDefinitions(catalog)));

        services.AddSingleton(sp => new AppRuntime(
            options,
            catalog,
            sp.GetRequiredService<HistoryRepository>(),
            sp.GetRequiredService<UserService>(),
            sp.GetRequiredService<AuditService>(),
            sp.GetRequiredService<AlarmEngine>(),
            sp.GetRequiredService<DataAcquisitionService>(),
            sp.GetRequiredService<ControlService>(),
            sp.GetRequiredService<DeviceRegistry>(),
            sp.GetRequiredService<ShiftStatisticsService>(),
            sp.GetRequiredService<IPlcClient>(),
            simulator));

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = false,
            ValidateScopes = false
        });
    }

    /// <summary>设备台账的清单：点位 ID 直接复用 tags.json，改点位不用改代码。</summary>
    private static List<(string Key, string Name, string TagId)> BuildDeviceDefinitions(TagCatalog catalog)
    {
        var definitions = new List<(string, string, string)>
        {
            ("Pump1", "1#进水泵", "Pump1.State"),
            ("Pump2", "2#进水泵", "Pump2.State"),
            ("Pump3", "3#进水泵", "Pump3.State"),
            ("CircPump1", "1#循环泵", "CircPump1.State"),
            ("CircPump2", "2#循环泵", "CircPump2.State"),
            ("CircPump3", "3#循环泵", "CircPump3.State"),
            ("Pump4", "4#高区泵", "Pump4.State"),
            ("Pump5", "5#消防泵", "Pump5.State"),
            ("InletValve", "进水阀", "InletValve.State"),
            ("OutletValve", "低区出水阀", "OutletValve.State"),
            ("HighValve", "高区阀", "HighValve.State"),
            ("FireValve", "消防阀", "FireValve.State")
        };

        return definitions
            .Where(d => catalog.TryGet(d.Item3, out _))
            .ToList();
    }

    private static void ShowFatal(Exception? exception)
    {
        MessageBox.Show(
            $"程序发生异常：\r\n\r\n{exception?.Message}\r\n\r\n{exception?.StackTrace}",
            "PumpScada",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}

