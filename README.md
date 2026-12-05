# PumpScada · 智慧加压站 SCADA 上位机

面向水务二次供水加压站的 C# 上位机工程：**.NET 8 + WinForms + GDI+ 全自绘**，手写 Modbus 协议栈，SQLite 归档，模拟真实 DCS 的报警、权限、联锁、台账与班报。

> 这个仓库不是"仪表盘 Demo"，而是按工控现场的真实工程分层做的：通信层可换协议、业务层有联锁和审计、数据层有时序归档 + 班次统计、界面层全自绘 + 权限控制 + 单元测试。

![主界面](docs/images/screenshot.png)

---

## 一、功能特性

### 1. 监控画面（GDI+ 全自绘，零第三方 UI 库）

- 指针仪表 `AnalogGauge`：270° 扫过、色带报警区、平滑缓冲动画、刻度自适应
- 工艺流程图 `ProcessFlowPanel`：**三套工艺并排**——低区（3 台进水泵 → 进水母管 → 3 座水箱 → 3 台循环泵 → 稳压罐 → 低区出水阀）、高区（出水总管取水 → 4#高区泵 → 4#屋顶水箱 → 高区阀 → 高区用户）、消防（出水总管 → 5#消防水箱 → 5#消防泵 → 消防阀 → 消防管网）。全链路自绘，运行时用 `DashOffset` 做流动动画，管线按运行状态变色，超压/水锤时整条出水管与稳压罐转红；5 台泵错位摆、5 座水箱高低胖瘦各不相同，配止回阀/手阀/流量计/PT/LT/PLC 柜/电缆桥架/集水坑，跑在 1700×860 的逻辑画布上等比缩放
- 水箱 `TankView`：圆角裁剪 + 双正弦波液面 + 百分比
- 泵 `PumpView`：叶轮旋转、三态配色、故障闪烁、点击启停
- 趋势图 `TrendChart`：多曲线、时间窗、自动量程、图例

| 监控总览（5 泵 5 罐 + 工况模拟） | 水锤冲击（出水母管超压） |
| --- | --- |
| ![总览](docs/images/page_overview.png) | ![曲线](docs/images/page_trend.png) |

### 1.5 工况模拟（把"事故"搬进界面）

仿真模式下，总览页有一条"工况模拟"操作栏，四颗按钮直接向工艺模型注入扰动，用来演示报警、联锁与超压保护的完整链路：

| 按钮 | 做了什么 | 界面上能看到什么 |
| --- | --- | --- |
| 水锤冲击 | 出口压力 8 秒内骤升 +3.2 bar，上升快、回落慢 | 出水管与稳压罐变红、右上角"⚠ 水锤冲击"、出水压力高高限报警、泄压阀自动动作 |
| 管网停水 | 进水中断 25 秒 | 进口压力塌陷、三罐液位持续下降、低液位报警；高区泵失压保护 |
| 循环泵跳闸 | 指定泵强制转故障态并撤销命令 | 泵体红色闪烁、设备故障报警、台账故障次数 +1 |
| 恢复工况 | 清空所有扰动计时 | 压力回落、报警自动恢复、曲线回到稳态 |

![水锤冲击](docs/images/page_surge.png)

### 2. 通信层（手写协议，不依赖第三方 Modbus 库）

| 实现 | 说明 |
| --- | --- |
| `ModbusTcpClient` | 手写 MBAP + PDU，FC03 / FC06，事务号与从站号校验、异常码解析、超时 CTS、自动重连 |
| `ModbusRtuClient` | RS485 串口 RTU，自算 CRC16（`ModbusCrc16`），按预期长度读满成帧 |
| `SimulatedPlcClient` | 进程内仿真，带 12~18ms 人为延时，方便观察"采集周期" |
| `tools/PumpScada.Simulator` | 独立 Modbus TCP **从站**，可被第三方 Modbus Poll / 组态软件当真实设备连 |

工艺仿真模型不是随机数：低区三罐物料平衡（进水/3 − 出水/3 → 液位）、高区屋顶水箱（高区泵 32 m³/h 补水 − 用户 21 m³/h 取水，低启高停自动控制）、消防水箱（3.2 m³/h 稳压补水，火警 60 m³/h 取水，液位 <0.6 m 保护停泵）、一阶惯性（压力跟随，升压快回落慢）、浮球阀限流、低液位汽蚀限流、超压自动泄压、泵随机跳闸，另加水锤/停水/跳闸三种可注入扰动。

### 3. 报警中心（对齐 ISA-18.2 的基本概念）

- 四级阈值（高高 / 高 / 低 / 低低）+ 死区回差，杜绝阈值附近抖动刷屏
- **确认（Ack）** 与恢复分离：确认只代表"人看到了"，故障消失才算恢复
- **报警抑制（Shelve）**：检修期间按点位屏蔽 10 分钟，到期自动恢复
- 报警统计：活动数 / 未确认数 / 紧急数，状态栏与首页 KPI 实时显示
- 历史查询、级别配色、CSV 导出

![报警中心](docs/images/page_alarm.png)

### 4. 权限与审计（工业现场硬要求）

- 四级角色：**观察员 → 操作员 → 工程师 → 管理员**，权限点 `ViewData / OperateDevice / AcknowledgeAlarm / EditTagConfig / ManageUser`
- 账号存 SQLite，密码 **PBKDF2-SHA256 + 每账号独立盐**，明文不落库、不进日志
- 所有启停、改阈值、确认报警、登录登出都写 **审计流水**（只追加不改写）

| 账号与审计 | 设备台账 |
| --- | --- |
| ![账号](docs/images/page_user.png) | ![台账](docs/images/page_device.png) |

### 5. 工艺联锁（不是想启就能启）

所有启停统一走 `ControlService`：**权限 → 联锁 → 下发 → 审计**，界面只是个入口，绕过界面也跳不过联锁。

| 设备 | 联锁条件 |
| --- | --- |
| 进水泵（3 台） | 进水阀必须开；三座水箱都接近满液位（>2.85 m）时禁止进水 |
| 循环泵（3 台） | 所属水箱液位 ≥ 0.6 m（防汽蚀）；出水阀必须开（防憋泵）；已有泵在跑且出口压力超 6 bar 禁止并泵 |
| 4#高区泵 | 出水母管压力 < 1.2 bar 拒启（防抽空）；4#屋顶水箱高于 2.62 m 拒启（防溢流）；高区阀未开拒启（防憋压） |
| 5#消防泵 | 消防水箱液位 < 0.60 m 拒启（防干转烧机封）；消防阀未开拒启 |

### 6. 设备台账与班次报表

- 设备台账：累计运行小时、启停次数、故障次数、最近启动时间、2000h 保养倒计时（每 30 s 落库）
- 班次统计：三班倒（08-16 / 16-24 / 00-08），流量积分成水量，按泵台数 × 7.5 kW 估算电耗，算出**吨水电耗 kWh/m³**
- 班报导出 CSV；换班时自动结班入库

![班报](docs/images/page_report.png)

### 7. 工程质量

- 三层结构 + **Microsoft.Extensions.DependencyInjection** 组合根，服务全部单例注入
- 点位表 `tags.json` 驱动：加点位不改代码
- **37 个单元测试**（xUnit）：CRC16 标准报文、报警死区/确认/抑制、联锁规则、角色权限、PBKDF2、班次积分
- GitHub Actions 自动 restore / build / test / publish

---

## 二、快速开始

### 环境

- Windows 10/11
- .NET SDK 8.0+（用 9.0 / 10.0 SDK 也能编译，工程已加 `RollForward=Major`）

### 运行

```bash
git clone https://github.com/<your-name>/PumpScada.git
cd PumpScada
dotnet run --project src/PumpScada.App
```

### 演示账号（密码统一 `123456`）

| 账号 | 角色 | 能做什么 |
| --- | --- | --- |
| `admin` | 管理员 | 全部功能，含账号管理 |
| `engineer` | 工程师 | 改报警阈值、操作设备 |
| `operator` | 操作员 | 启停设备、确认/抑制报警 |
| `viewer` | 观察员 | 只能看，按钮点了会被拒并记审计 |

### 三种通讯模式

| 模式 | 配置 | 说明 |
| --- | --- | --- |
| 内置仿真 | `"mode": "Simulator"` | 默认，进程内工艺模型 |
| 外部仿真从站 | `"mode": "ModbusTcp"`, `"port": 1502` | 先 `dotnet run --project tools/PumpScada.Simulator` |
| 真实 PLC / 串口 | `"mode": "ModbusTcp"` 或 `"mode": "ModbusRtu"` | RTU 配 `serialPort / baudRate / parity / dataBits / stopBits` |

### 测试

```bash
dotnet test
```

---

## 三、目录结构

```
PumpScada/
├── src/
│   ├── PumpScada.Core/                 # 无 UI 依赖，可单测
│   │   ├── Communication/              # IPlcClient、Modbus TCP/RTU、CRC16、仿真客户端
│   │   ├── Configuration/              # AppOptions、TagCatalog
│   │   ├── Models/                     # Tag/Alarm/User/Audit/Device/Shift/RegisterMap
│   │   ├── Services/                   # 采集、报警引擎、联锁、控制、用户、审计、
│   │   │                               # 台账、班次统计、SQLite 仓储（partial 拆文件）
│   │   └── Simulation/                 # 加压站工艺模型
│   ├── PumpScada.Controls/             # 自绘控件库（仪表/水箱/泵/阀门/曲线/流程图/卡片）
│   └── PumpScada.App/                  # WinForms 壳
│       ├── Program.cs                  # DI 组合根
│       ├── AppRuntime.cs               # 运行期门面
│       └── Pages/                      # 总览 / 曲线 / 报警 / 台账 / 班报 / 账号 / 设置
├── tools/PumpScada.Simulator/          # Modbus TCP 从站仿真器
├── tests/PumpScada.Tests/              # xUnit 单元测试
└── docs/                               # 架构、寄存器表、Roadmap、截图
```

---

## 四、架构

```mermaid
flowchart LR
    subgraph UI[WinForms 界面层]
        P[7 个页面] --> R[AppRuntime]
    end
    R --> C[ControlService]
    R --> A[AlarmEngine]
    R --> D[DataAcquisitionService]
    C --> I[InterlockService]
    C --> AU[AuditService]
    A --> AU
    D --> PLC[IPlcClient]
    PLC --> TCP[Modbus TCP]
    PLC --> RTU[Modbus RTU]
    PLC --> SIM[内置仿真]
    R --> H[HistoryRepository]
    R --> DEV[DeviceRegistry]
    R --> SH[ShiftStatisticsService]
    H --> DB[(SQLite)]
```

**一次采集的数据流**：`IPlcClient` 读 47 个寄存器 → `TagCatalog` 换算工程值 → 快照事件 →
报警引擎判阈值 → 设备台账积分运行时长 → 班次统计积分水量 → 每 5 s 落库 → 页面刷新。

细节见 [docs/architecture.md](docs/architecture.md)。

---

## 五、改成你自己的项目

1. **换工艺**：改 `tags.json`（点位）、`RegisterMap`（地址）、`PumpStationSimulator`（仿真模型）
2. **换协议**：实现 `IPlcClient` 即可（S7 / OPC UA / MQTT 都行），其余代码不动
3. **换存储**：`HistoryRepository` 里把 SQLite 连接换成 SQL Server，SQL 基本不用改
4. **加页面**：`Pages/` 下新建 UserControl，`MainForm.BuildPages` 注册 + `NavBar.SetItems` 加一项

---

## 六、Roadmap

- [x] 手写 Modbus TCP / RTU 协议栈
- [x] 报警四级阈值 + 死区 + 确认 + 抑制
- [x] 角色权限（PBKDF2）与操作审计
- [x] 工艺联锁与统一控制通道
- [x] 设备台账（运行小时 / 启停 / 故障）
- [x] 班次水量、吨水电耗与班报导出
- [x] 单元测试与 CI
- [ ] OPC UA 客户端（`IPlcClient` 新实现）
- [ ] 报警短信 / 企业微信推送
- [ ] 报表 Web 端（Blazor 或 Vue）

---

## 七、参考项目

- [GavinYellow/SharpSCADA](https://github.com/GavinYellow/SharpSCADA)：C# 工控网关 + 轻量组态，点位/驱动/归档分层值得借鉴
- [AdvancedHMI](https://github.com/AdvancedHMI/AdvancedHMI)：老牌开源 HMI，驱动抽象思路清晰
- [SunnyUI](https://github.com/yhuse/SunnyUI)：WinForm 控件库，工控仪表可参考
- [dathlin/HslControlsDemo](https://github.com/dathlin/HslControlsDemo)：工业控件（管道/阀门/传送带）自绘范例
- [NModbus](https://github.com/NModbus/NModbus)：协议实现对照，本项目为教学目的手写

---

## 八、License

MIT


