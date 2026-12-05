using PumpScada.Core.Models;
using PumpScada.Core.Simulation;
using PumpScada.Simulator;

var port = args.Length > 0 && int.TryParse(args[0], out var parsed) ? parsed : 1502;

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("======================================================");
Console.WriteLine("  PumpScada 设备仿真器 · 智慧加压站 Modbus TCP 从站");
Console.WriteLine("======================================================");
Console.WriteLine($"  监听端口 : {port}（默认 1502，避免 502 需要管理员权限）");
Console.WriteLine("  从站地址 : 1");
Console.WriteLine("  寄存器   : 0~29 采集区 / 20~25 控制命令区");
Console.WriteLine("  上位机   : appsettings.json 里 mode 改为 ModbusTcp、port 改为本端口");
Console.WriteLine("  退出     : Ctrl + C");
Console.WriteLine("------------------------------------------------------");

var simulator = new PumpStationSimulator();
using var slave = new ModbusTcpSlave(port, 1, simulator);
slave.Start();

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var tick = 0;
try
{
    using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
    var last = DateTime.UtcNow;

    while (await timer.WaitForNextTickAsync(cts.Token))
    {
        var now = DateTime.UtcNow;
        simulator.Step((now - last).TotalSeconds);
        last = now;

        if (++tick % 50 != 0) continue;

        ushort R(ushort address) => simulator.Registers[address];
        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss}] 液位 {R(RegisterMap.Tank1Level) / 100.0:F2}m / {R(RegisterMap.Tank2Level) / 100.0:F2}m   " +
            $"压力 {R(RegisterMap.InletPressure) / 100.0:F2}→{R(RegisterMap.OutletPressure) / 100.0:F2}bar   " +
            $"流量 {R(RegisterMap.FlowRate) / 10.0:F1}m³/h   泵1={R(RegisterMap.Pump1State)} 泵2={R(RegisterMap.Pump2State)} " +
            $"循环1={R(RegisterMap.CircPump1State)} 循环2={R(RegisterMap.CircPump2State)}");
    }
}
catch (OperationCanceledException)
{
    Console.WriteLine("仿真器已停止。");
}
