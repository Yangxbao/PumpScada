# PumpScada · 智慧加压站 SCADA 上位机

<p>
  <img alt=".NET" src="https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet">
  <img alt="WinForms" src="https://img.shields.io/badge/UI-WinForms%20%2B%20GDI%2B-0078D6">
  <img alt="Protocol" src="https://img.shields.io/badge/Protocol-Modbus%20TCP-0A84FF">
  <img alt="Storage" src="https://img.shields.io/badge/Storage-SQLite-003B57?logo=sqlite">
  <img alt="License" src="https://img.shields.io/badge/License-MIT-green">
</p>

一个可以直接跑起来、也可以直接开源出去的 **C# 上位机 / SCADA 监控系统**示例：自绘工业风界面、Modbus TCP 通讯、PLC 数据点表、报警引擎、历史曲线、SQLite 归档，**不依赖任何第三方 UI 控件库**。

没有 PLC 也能完整体验：内置工艺仿真，还自带一个 Modbus TCP 从站，可以把"真实通讯链路"跑通。

> 适合人群：正在学 C# 上位机 / 工控软件、想做一个拿得出手的 GitHub 项目的同学。

---

## 界面预览

![主界面](docs/images/screenshot.png)

上图是仿真模式下 1920×1080 以上分辨率、150% 缩放的实拍；重新截一张覆盖 `docs/images/screenshot.png` 即可更新。

界面结构：

| 区域 | 内容 |
| --- | --- |
| 顶栏 | 系统标题、登录状态、PLC 连接状态、实时时钟 |
| 导航 | 监控总览 / 历史曲线 / 报警记录 / 参数设置 |
| 总览 | 指针仪表、工艺流程图（泵 / 水箱 / 阀门 / 流动管线）、系统状态灯、实时参数、报警摘要 |
| 底部 | 温度、压力仪表条 |
| 状态栏 | 采集周期、读次数、错误数、历史库条数、最近一条日志 |

---

## 功能特性

**监控**

- 指针式仪表盘：自绘刻度、双色报警色带、指针平滑动画、数字显示
- 工艺流程图：水泵叶轮随运行状态旋转，水箱液位带波纹动画，管线虚线随介质流动
- PLC 状态、运行状态、报警状态三色指示灯，故障时闪烁
- 采集周期可配置（默认 500 ms），断线自动重连，连续 3 次失败判定为通讯中断

**通讯**

- 手写 Modbus TCP 主站，只依赖 `System.Net.Sockets`，报文结构在代码注释里写清楚了
- 一次轮询读一整块连续寄存器，减少通讯次数（真实项目里的常规做法）
- `IPlcClient` 抽象：仿真设备 / Modbus 设备可以随时替换，界面层完全无感知
- 附带 Modbus TCP 从站仿真器，无需 PLC 即可测试真实协议链路

**报警**

- 高高限 / 高限 / 低限 / 低低限四级阈值
- 报警死区（回差），避免数值在阈值附近抖动导致报警刷屏
- 报警产生 / 恢复自动入库，支持按时间范围查询、CSV 导出

**数据**

- 按点位表 `tags.json` 做原始值 → 工程值换算（`value = raw * scale + offset`）
- 历史数据定时写入 SQLite，查询时自动抽稀到指定点数，避免曲线卡死
- 历史数据保留天数可配置，启动时自动清理
- 曲线页支持实时滚动、暂停、历史回放、CSV 导出

**工程化**

- 三层结构：`Core`（通讯/业务）、`Controls`（自绘控件）、`App`（界面）
- 界面全部代码构建，不依赖 `.Designer.cs`，方便 diff 和二次开发
- 写操作需要登录（默认 `admin / 123456`），记录操作日志
- GitHub Actions 自动编译

---

## 快速开始

### 环境

- Windows 10 / 11
- .NET 8 SDK（或 VS 2022 17.8+）
- 不需要安装数据库、不需要 PLC

### 运行

```bash
git clone https://github.com/<your-name>/PumpScada.git
cd PumpScada
dotnet run --project src/PumpScada.App
```

或者直接用 Visual Studio 打开 `PumpScada.sln`，把 `PumpScada.App` 设为启动项目，F5。

首次启动会在 exe 目录下生成 `data/history.db`，默认是 **仿真模式**，界面上的数值会自己动。

### 三种运行方式

| 模式 | 配置 | 说明 |
| --- | --- | --- |
| 内置仿真 | `"mode": "Simulator"` | 默认，工艺模型跑在进程内，最快看到效果 |
| 外部仿真从站 | `"mode": "ModbusTcp"`、`"port": 1502` | 先运行 `dotnet run --project tools/PumpScada.Simulator`，再启动上位机，走真实 Modbus 报文 |
| 真实 PLC | `"mode": "ModbusTcp"`、`"host": "192.168.0.10"` | 按 `docs/register-map.md` 把寄存器地址对上即可 |

> 仿真器默认监听 **1502**，因为 Windows 上监听 502 需要管理员权限；真实设备一般就是 502。

---

## 目录结构

```text
PumpScada/
├─ src/
│  ├─ PumpScada.Core/                 # 与界面无关的核心库（net8.0）
│  │  ├─ Models/                      # TagDefinition、AlarmRecord、RegisterMap
│  │  ├─ Communication/               # IPlcClient、ModbusTcpClient、SimulatedPlcClient
│  │  ├─ Simulation/                  # 加压站工艺仿真（寄存器级）
│  │  ├─ Services/                    # 采集、报警引擎、历史库
│  │  └─ Configuration/               # tags.json / appsettings.json
│  ├─ PumpScada.Controls/             # 自绘控件库（net8.0-windows）
│  │  ├─ AnalogGauge.cs               # 指针仪表
│  │  ├─ TankView.cs                  # 水箱液位
│  │  ├─ PumpView.cs                  # 水泵（叶轮旋转）
│  │  ├─ ValveView.cs                 # 阀门
│  │  ├─ TrendChart.cs                # 趋势曲线
│  │  ├─ ProcessFlowPanel.cs          # 工艺流程图 + 管线
│  │  └─ ...
│  └─ PumpScada.App/                  # WinForms 界面
│     ├─ Forms / Pages                # 总览、曲线、报警、设置
│     ├─ tags.json                    # 点位表
│     └─ appsettings.json             # 运行参数
├─ tools/PumpScada.Simulator/         # Modbus TCP 从站仿真器（控制台）
├─ docs/                              # 架构、寄存器表、路线图
└─ .github/workflows/build.yml        # CI
```

---

## 架构

```mermaid
flowchart LR
    PLC[(PLC / 仿真从站)] -- Modbus TCP 03/06 --> Client[IPlcClient]
    Client --> Acq[DataAcquisitionService<br/>轮询 + 断线重连]
    Acq -- 原始寄存器 --> Tags[TagCatalog<br/>tags.json 工程值换算]
    Tags -- 快照 --> UI[WinForms 界面<br/>仪表 / 流程图 / 曲线]
    Tags --> Alarm[AlarmEngine<br/>阈值 + 死区]
    Tags --> History[(SQLite<br/>历史数据)]
    Alarm --> History
    UI -- 写命令 --> Acq
```

设计上的几个关键点（也是面试/答辩时能讲的点）：

1. **点位驱动**：界面里不出现任何寄存器地址，全部通过 `TagId` 访问。换 PLC、改地址只改 `tags.json`。
2. **通讯可替换**：`IPlcClient` 只有 5 个成员，想接西门子 S7 / 三菱 MC 协议，新增一个实现类即可。
3. **线程模型**：采集在后台任务里跑，界面通过 `BeginInvoke` 回到 UI 线程；写操作走同一把通讯锁，避免报文交叉。
4. **报警防抖**：阈值判断 + 死区回差，报警只上报"状态变化"，不重复上报。
5. **自绘控件**：仪表、水箱、水泵、曲线全部用 GDI+ 画，无第三方依赖，缩放不糊。

更详细的说明见 [`docs/architecture.md`](docs/architecture.md)。

---

## 寄存器表（保持寄存器，从站地址 1）

| 地址 | 点位 | 类型 | 换算 | 说明 |
| --- | --- | --- | --- | --- |
| 0 | 进水压力 | ushort | ×0.01 | bar |
| 1 | 出水压力 | ushort | ×0.01 | bar |
| 2 | 1#进水管温度 | ushort | ×0.01 | ℃ |
| 3 | 2#进水管温度 | ushort | ×0.01 | ℃ |
| 4 | 出水温度 | ushort | ×0.01 | ℃ |
| 5 | 1#水箱液位 | ushort | ×0.01 | m |
| 6 | 1#水箱压力 | ushort | ×0.01 | bar |
| 7 | 2#水箱液位 | ushort | ×0.01 | m |
| 8 | 2#水箱压力 | ushort | ×0.01 | bar |
| 9~12 | 两台进水泵、两台循环泵状态 | ushort | — | 0 停止 / 1 运行 / 2 故障 |
| 13~14 | 进水阀、出水阀状态 | ushort | — | 0 关 / 1 开 |
| 15 | 瞬时流量 | ushort | ×0.1 | m³/h |
| 16~17 | 泵累计运行时长 | ushort | — | h |
| 20~25 | 控制命令：1#泵、2#泵、1#循环泵、2#循环泵、进水阀、出水阀 | ushort | — | 写 1 启动 / 0 停止 |

完整说明见 [`docs/register-map.md`](docs/register-map.md)。

---

## tags.json 字段

| 字段 | 含义 |
| --- | --- |
| `id` | 唯一标识，代码里用它取数 |
| `name` | 界面显示名 |
| `address` | 保持寄存器地址 |
| `scale` / `offset` | 工程值 = 原始值 × scale + offset |
| `unit` / `decimals` | 单位与显示小数位 |
| `min` / `max` | 仪表量程 |
| `lowLow` / `low` / `high` / `highHigh` | 四级报警阈值，留空表示不启用 |
| `deadband` | 报警死区 |
| `states` | 开关量文本映射，如 `{"0":"停止","1":"运行","2":"故障"}` |
| `alarmEnabled` | 是否参与报警判断 |

---

## 改成你自己的项目

1. **换行业**：改 `tags.json` 的点位名、地址、量程，改 `ProcessFlowPanel` 里的图元摆放，界面上的工艺图就是你的了。
2. **换协议**：新建 `S7PlcClient : IPlcClient`，在 `AppRuntime` 里按配置选择实现；其余代码不用动。
3. **换存储**：`HistoryRepository` 是唯一碰数据库的类，把 SQLite 换成 SQL Server 只需换连接串和少量 SQL。
4. **加页面**：继承 `UserControl`，在 `MainForm.BuildPages()` 里注册，导航条加一项即可。

---

## Roadmap

- [ ] 报警确认 / 屏蔽 / 声光提示
- [ ] 配方与工艺参数下发（一次写多个寄存器，FC16）
- [ ] 用户权限分级（操作员 / 工程师 / 管理员）
- [ ] 报表导出（日/月报表，Excel）
- [ ] 组态化：拖拽图元、绑定点位、保存为画面文件
- [ ] 西门子 S7 协议实现（S7netplus 或手写 ISO-on-TCP）

欢迎在 Issues 里认领。

---

## 参考项目

写这个项目时参考了这些开源项目的设计思路，建议一起看：

- [SharpSCADA](https://github.com/GavinYellow/SharpSCADA) — C# 工控网关 + 轻量级组态软件，点位/驱动/归档的经典分层
- [AdvancedHMI](https://github.com/AdvancedHMI/AdvancedHMI) — 老牌开源 HMI 控件与驱动库，可以看它的 `ComComponent` 抽象
- [SunnyUI](https://github.com/yhuse/SunnyUI) — WinForm 开源控件库，工控仪表控件可以参考
- [HslControlsDemo](https://github.com/dathlin/HslControlsDemo) — 工业控件库示例（仪表、管道、阀门、传送带）
- [ZiScada](https://gitee.com/from_0_To_Dead_Automation/ZiScada) — WPF + MVVM + Modbus + SQLite 的同类实现
- [NModbus](https://github.com/NModbus/NModbus) — 如果不想手写报文，可以直接用这个库

---

## 贡献

1. Fork 本仓库
2. 新建分支 `feature/xxx`
3. 提交前确保 `dotnet build` 通过
4. 提 PR，描述清楚改了什么、为什么改

代码风格：文件级 `namespace`、可空引用类型开启、公共成员写中文注释、一个类只做一件事。

---

## License

[MIT](LICENSE)。商用、二开、拿去当毕业设计都可以，保留版权声明即可。
