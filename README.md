<div align="center">

# PumpScada

**智慧加压站 SCADA 上位机 · C# 工控方向的完整工程样板**

.NET 8 + WinForms + GDI+ 全自绘界面 · 手写 Modbus TCP/RTU 协议栈 · SQLite 时序归档 · 报警 / 权限 / 联锁 / 台账 / 班报一整套现场能力

[![build](https://github.com/Yangxbao/PumpScada/actions/workflows/build.yml/badge.svg)](https://github.com/Yangxbao/PumpScada/actions/workflows/build.yml)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![WinForms](https://img.shields.io/badge/UI-WinForms%20%2B%20GDI%2B-0b63a3)](https://learn.microsoft.com/dotnet/desktop/winforms/)
[![Modbus](https://img.shields.io/badge/Protocol-Modbus%20TCP%20%2F%20RTU-2ea043)](#-通信层手写协议栈)
[![SQLite](https://img.shields.io/badge/Storage-SQLite-003B57?logo=sqlite&logoColor=white)](#-数据层)
[![tests](https://img.shields.io/badge/tests-40%20passed-success)](#-工程质量)
[![License](https://img.shields.io/badge/License-MIT-yellow)](LICENSE)

<img src="docs/images/page_overview.png" alt="监控总览" width="100%">

</div>

> 这不是"拖控件 + 定时刷新"的课程作业。通信、仿真、报警、联锁、权限、归档、班报各自成层，界面全部 GDI+ 手绘，没有 SunnyUI、没有 HslControls、没有第三方 Modbus 库。

---

## 目录

- [为什么做这个项目](#-为什么做这个项目)
- [界面一览](#-界面一览)
- [核心特性](#-核心特性)
- [技术栈](#-技术栈)
- [架构设计](#-架构设计)
- [工艺仿真模型](#-工艺仿真模型)
- [快速开始](#-快速开始)
- [目录结构](#-目录结构)
- [工程质量](#-工程质量)
- [Roadmap](#-roadmap)
- [参考项目](#-参考项目)
- [License](#-license)

---

## 为什么做这个项目

学 C# 上位机，最容易卡在"会拖控件，但不知道真实工控软件长什么样"。这个仓库把一套二次供水加压站（小区泵房）的上位机**按现场交付标准**做完整：

- 现场设备是 PLC，上位机要**说协议**，所以手写了 Modbus TCP 与 RTU，而不是引用一个库了事；
- 现场有**事故**，所以做了水锤冲击、管网停水、泵组跳闸三种可注入扰动，配上报警、联锁、超压泄放；
- 现场要**追责**，所以有四级角色、PBKDF2 密码、只追加的审计流水；
- 现场要**交报表**，所以有设备台账（运行小时/启停/故障/保养倒计时）和三班倒水量电耗班报；
- 现场界面要**一眼看懂**，所以工艺流程图、仪表、水箱、泵、阀门全部自绘，1700×860 逻辑画布等比缩放。

---

## 界面一览

<table>
<tr>
<td width="50%"><img src="docs/images/page_surge.png" alt="水锤冲击"><br><sub><b>水锤冲击工况</b>：出水管与稳压罐整条转红，报警摘要实时弹出</sub></td>
<td width="50%"><img src="docs/images/page_trend.png" alt="趋势曲线"><br><sub><b>历史曲线</b>：多曲线叠加、时间窗切换、历史库回放</sub></td>
</tr>
<tr>
<td><img src="docs/images/page_alarm.png" alt="报警中心"><br><sub><b>报警中心</b>：四级阈值 + 死区 + 确认 / 抑制，状态与恢复分离</sub></td>
<td><img src="docs/images/page_device.png" alt="设备台账"><br><sub><b>设备台账</b>：运行小时、启停次数、故障次数、2000h 保养倒计时</sub></td>
</tr>
<tr>
<td><img src="docs/images/page_report.png" alt="班次报表"><br><sub><b>班次报表</b>：三班倒水量积分、吨水电耗、CSV 导出</sub></td>
<td><img src="docs/images/page_user.png" alt="账号审计"><br><sub><b>账号与审计</b>：四级角色、PBKDF2 加盐、操作流水</sub></td>
</tr>
</table>

---

## 核心特性

### 🏭 工艺链路：一个站里跑三套系统

```
低区：市政进水 → 进水阀 → 1#/2#/3# 进水泵 → 进水母管 → 1#/2#/3# 水箱
      → 1#/2#/3# 循环泵 → 台阶式出水总管 → 稳压罐(+检修旁通) → 低区出水阀 → 低区用户

高区：出水总管取水 → 手阀 → 4#高区泵 → 4#屋顶水箱 → 高区阀 → 高区用户

消防：出水总管取水 → 手阀 → 5#消防水箱 → 5#消防泵 → 消防阀 → 消防管网
```

- **5 台泵 + 5 座水箱**，尺寸、标高、容量各不相同，泵位错落摆放，不是一列对齐的示意图
- 管道有台阶、折弯、支路、旁通、立管爬升；配止回阀、手阀、流量计 FE、压力变送器 PT、液位变送器 LT、PLC 柜、电缆桥架、排水沟、集水坑、泵基础
- 运行时管线按设备状态变色，`DashOffset` 做流动动画，超压时整条出水干管转红

### ⚠️ 工况模拟：把事故搬进界面

| 按钮 | 注入的扰动 | 界面上能看到 |
| --- | --- | --- |
| 水锤冲击 | 出口压力 8 s 内骤升 +3.2 bar，升压快、回落慢 | 出水管 + 稳压罐转红、右上角"⚠ 水锤冲击"、高高限报警、泄压阀自动动作、高区压力同步被顶起 |
| 管网停水 | 进水中断 25 s | 进口压力塌陷、三罐液位持续下降、低液位报警、高区泵吸空保护 |
| 循环泵跳闸 | 指定泵强制故障并撤销命令 | 泵体红色闪烁、设备故障报警、台账故障次数 +1 |
| 恢复工况 | 清空所有扰动计时 | 压力回落、报警自动恢复、曲线回到稳态 |

### 🖱 工艺图布局编辑（工程师 / 管理员）

真实组态软件里画面是可编辑的：现场管路改了，工程师自己把设备拖到新位置，不用等开发改代码。

- 总览页「编辑布局」按钮，**只有工程师/管理员**（`Permission.EditTagConfig`）能进，操作员点下去直接拒绝并写审计
- 编辑态下 17 个设备（泵 / 水箱 / 阀门）都能拖，鼠标变四向箭头，松手即保存
- 存成 `flow-layout.json`（设计坐标 1700×860，不带像素），换分辨率、换机器拷过去都能还原
- 自定义布局启用**自动布线**：管线从设备锚点重新走线（横—竖—横），拖多远连线都不脱钩
- 「恢复默认」一键回到出厂排布，同时删掉布局文件；坐标越界会被夹回画布，不会把设备拖丢

### 🔌 通信层（手写协议栈）

| 实现 | 说明 |
| --- | --- |
| `ModbusTcpClient` | 手写 MBAP + PDU，FC03 / FC06，事务号校验、异常码解析、超时 CTS、断线自动重连 |
| `ModbusRtuClient` | RS485 RTU，自算 CRC16 查表实现，按预期长度循环读满整帧 |
| `SimulatedPlcClient` | 进程内仿真，带 12~18 ms 人为延时，方便观察采集周期与抖动 |
| `tools/PumpScada.Simulator` | 独立 Modbus TCP **从站**，可被 Modbus Poll / 组态王当真实设备连接 |

### 🚨 报警中心（对齐 ISA-18.2 的基本概念）

- 四级阈值（高高 / 高 / 低 / 低低）+ 死区回差，杜绝阈值附近反复刷屏
- **确认与恢复分离**：确认只代表"人看到了"，故障消失才恢复
- **抑制（Shelve）**：检修期间按点位屏蔽，到期自动解除
- 活动数 / 未确认数 / 紧急数实时统计，历史查询 + 级别配色 + CSV 导出

### 🔐 权限与审计

- 四级角色：观察员 → 操作员 → 工程师 → 管理员，权限点 `ViewData / OperateDevice / AcknowledgeAlarm / EditTagConfig / ManageUser`
- 账号存 SQLite，密码 **PBKDF2-SHA256 + 每账号独立盐**，明文不落库、不进日志
- 启停、改阈值、确认报警、登录登出全部写审计流水（只追加）

### ⛓ 工艺联锁（不是想启就能启）

所有启停统一走 `ControlService`：**权限 → 联锁 → 下发 → 审计**，绕过界面也跳不过联锁。

| 设备 | 联锁条件 |
| --- | --- |
| 进水泵 ×3 | 进水阀未开拒启；三座水箱都接近满液位（>2.85 m）拒启 |
| 循环泵 ×3 | 所属水箱 < 0.6 m 拒启（防汽蚀）；出水阀未开拒启（防憋泵）；已有泵运行且出口 > 6 bar 禁止并泵 |
| 4#高区泵 | 母管 < 1.2 bar 拒启（防抽空）；4#屋顶水箱 > 2.62 m 拒启（防溢流）；高区阀未开拒启（防憋压） |
| 5#消防泵 | 消防水箱 < 0.60 m 拒启（防干转烧机封）；消防阀未开拒启 |

### 📊 台账与班报

- 设备台账 10 台：累计运行小时、启停次数、故障次数、最近启动时间、2000 h 保养倒计时
- 班次统计：08-16 / 16-24 / 00-08 三班，流量积分成水量，按泵台数 × 7.5 kW 估算电耗，算出 **吨水电耗 kWh/m³**
- 换班自动结班入库，班报可导出 CSV

---

## 技术栈

| 层次 | 技术 | 说明 |
| --- | --- | --- |
| 运行时 | **.NET 8** (`net8.0-windows`) | 单文件发布友好，`RollForward=Major` 兼容 9/10 运行时 |
| 界面 | **WinForms + GDI+** | 全部控件自绘：`AnalogGauge` / `TankView` / `PumpView` / `ValveView` / `TrendChart` / `ProcessFlowPanel` |
| 通信 | **手写 Modbus TCP / RTU** | `IPlcClient` 抽象 + 三种实现，可换 S7 / OPC UA / MQTT |
| 串口 | `System.IO.Ports` 8.0.0 | RS485 RTU |
| 存储 | **Microsoft.Data.Sqlite** 8.0.8 | 采样、报警、账号、审计、台账、班次六张表 |
| 架构 | **Microsoft.Extensions.DependencyInjection** 8.0.1 | 组合根 `Program.cs`，服务全单例 |
| 配置 | `appsettings.json` + `tags.json` | 点位表驱动，加点位不改代码 |
| 测试 | **xUnit** 2.8.1 | 40 个用例：CRC16、报警状态机、联锁、权限、PBKDF2、班次积分、仿真模型 |
| CI | **GitHub Actions** | restore / build / test / publish，测试结果上传 |

---

## 架构设计

```mermaid
flowchart LR
    subgraph UI["WinForms 界面层"]
        P["7 个页面"] --> R["AppRuntime"]
    end
    R --> C["ControlService"]
    R --> A["AlarmEngine"]
    R --> D["DataAcquisitionService"]
    C --> I["InterlockService"]
    C --> AU["AuditService"]
    A --> AU
    D --> PLC["IPlcClient"]
    PLC --> TCP["Modbus TCP"]
    PLC --> RTU["Modbus RTU"]
    PLC --> SIM["SimulatedPlcClient"]
    R --> H["HistoryRepository"]
    R --> DEV["DeviceRegistry"]
    R --> SH["ShiftStatisticsService"]
    H --> DB[("SQLite")]
```

**一次采集的数据流**

`IPlcClient` 读 47 个寄存器 → `TagCatalog` 换算工程值 → 快照事件 → 报警引擎判阈值 → 设备台账积分运行时长 → 班次统计积分水量 → 每 5 s 落库 → 页面刷新。

**分层原则**

| 层 | 规则 |
| --- | --- |
| `PumpScada.Core` | 零 UI 依赖，可单测；协议、服务、模型、仿真都在这里 |
| `PumpScada.Controls` | 只认数据、不认业务；自绘控件库，可被任何 WinForms 项目复用 |
| `PumpScada.App` | 壳 + 页面 + DI 组合根，页面之间不互相引用 |

细节见 [docs/architecture.md](docs/architecture.md) 与 [docs/register-map.md](docs/register-map.md)。

---

## 工艺仿真模型

仿真器不是随机数发生器，而是一套简化的一阶物料 / 压力模型：

| 对象 | 模型 |
| --- | --- |
| 低区三罐 | `液位 += (进水/3 × 浮球阀系数 − 出水/3 × 汽蚀系数) × 时间`，液位接近满/空时自动限流 |
| 高区屋顶水箱 | 4# 泵 32 m³/h 补水 − 用户 21 m³/h 取水；液位 < 0.95 m 启泵、> 2.62 m 停泵（低启高停自动控制） |
| 消防水箱 | 平时 3.2 m³/h 稳压补水；火警 60 m³/h 取水；液位 < 0.60 m 保护停泵并置故障 |
| 出口压力 | `静态扬程 + Σ运行泵扬程 + 平均液位修正 + 水锤 − 泄压`，一阶惯性跟随，**升压快、回落慢** |
| 水锤 | 幅值 × 指数衰减，压力超过 5.4 bar 自动开泄压阀 6 s |
| 故障 | 泵随机跳闸（0.15%/s）、故障态期间拒绝启动命令、干转/吸空保护 |

---

## 快速开始

### 环境

- Windows 10 / 11
- .NET SDK 8.0+（9.0 / 10.0 也能编译）

### 运行

```bash
git clone https://github.com/Yangxbao/PumpScada.git
cd PumpScada
dotnet run --project src/PumpScada.App
```

启动即进仿真模式，直接能点"水锤冲击"看效果。

### 演示账号（密码统一 `123456`）

| 账号 | 角色 | 能做什么 |
| --- | --- | --- |
| `admin` | 管理员 | 全部功能，含账号管理 |
| `engineer` | 工程师 | 改报警阈值、操作设备 |
| `operator` | 操作员 | 启停设备、确认/抑制报警 |
| `viewer` | 观察员 | 只能看，点按钮会被拒并记审计 |

### 三种通讯模式

| 模式 | `appsettings.json` | 说明 |
| --- | --- | --- |
| 内置仿真 | `"mode": "Simulator"` | 默认，进程内工艺模型 |
| 外部仿真从站 | `"mode": "ModbusTcp"`, `"port": 1502` | 先跑 `dotnet run --project tools/PumpScada.Simulator` |
| 真实 PLC / 串口 | `"mode": "ModbusTcp"` / `"ModbusRtu"` | RTU 需配 `serialPort / baudRate / parity / dataBits / stopBits` |

### 测试

```bash
dotnet build PumpScada.sln -c Release
dotnet test  PumpScada.sln -c Release
```

---

## 目录结构

```
PumpScada/
├── src/
│   ├── PumpScada.Core/                 # 无 UI 依赖，纯业务
│   │   ├── Communication/              # IPlcClient、Modbus TCP/RTU、CRC16、仿真客户端
│   │   ├── Configuration/              # AppOptions、TagCatalog
│   │   ├── Models/                     # Tag / Alarm / User / Audit / Device / Shift / RegisterMap
│   │   ├── Services/                   # 采集、报警、联锁、控制、用户、审计、台账、班次、SQLite
│   │   └── Simulation/                 # 加压站工艺模型
│   ├── PumpScada.Controls/             # 自绘控件库：仪表 / 水箱 / 泵 / 阀门 / 曲线 / 流程图 / 卡片
│   └── PumpScada.App/                  # WinForms 壳
│       ├── Program.cs                  # DI 组合根
│       ├── AppRuntime.cs               # 运行期门面
│       └── Pages/                      # 总览 / 曲线 / 报警 / 台账 / 班报 / 账号 / 设置
├── tools/PumpScada.Simulator/          # 独立 Modbus TCP 从站
├── tests/PumpScada.Tests/              # xUnit 单元测试
└── docs/                               # 架构、寄存器表、Roadmap、截图
```

---

## 工程质量

- **40 个单元测试**全部通过：CRC16 标准报文、报警死区/确认/抑制状态机、联锁规则、角色权限、PBKDF2 校验、班次积分、仿真模型（水锤升压、停水降液位、消防泵低液位跳闸、高区泵升压）
- CI 每次 push 都跑 `restore → build → test → publish`
- 三层解耦，`Core` 不引用任何 UI 程序集
- 点位表外置，改工艺不改代码

---

## Roadmap

- [x] 手写 Modbus TCP / RTU 协议栈
- [x] 报警四级阈值 + 死区 + 确认 + 抑制
- [x] 角色权限（PBKDF2）与操作审计
- [x] 工艺联锁与统一控制通道
- [x] 设备台账（运行小时 / 启停 / 故障 / 保养）
- [x] 班次水量、吨水电耗与班报导出
- [x] 5 泵 5 罐三分区站型 + 事故工况模拟
- [x] 工艺图布局编辑（拖拽 + JSON 存盘 + 自动布线 + 权限控制）
- [x] 单元测试与 CI
- [ ] OPC UA 客户端（`IPlcClient` 新实现）
- [ ] 报警短信 / 企业微信 / 钉钉推送
- [ ] 报表 Web 端（Blazor 或 Vue）
- [ ] 组态化：拖拽编辑工艺图元 + 绑定点位

---

## 参考项目

- [GavinYellow/SharpSCADA](https://github.com/GavinYellow/SharpSCADA) — C# 工控网关 + 轻量组态，点位/驱动/归档分层值得借鉴
- [AdvancedHMI](https://github.com/AdvancedHMI/AdvancedHMI) — 老牌开源 HMI，驱动抽象清晰
- [dathlin/HslControlsDemo](https://github.com/dathlin/HslControlsDemo) — 工业控件（管道/阀门/传送带）自绘范例
- [NModbus](https://github.com/NModbus/NModbus) — 协议实现对照，本项目为教学目的手写
- [SunnyUI](https://github.com/yhuse/SunnyUI) — WinForm 控件库，仪表配色可参考

---

## License

[MIT](LICENSE) © Yangxbao

<div align="center"><sub>如果这个项目对你的 C# 上位机学习有帮助，点个 ⭐ 就是最好的支持</sub></div>


