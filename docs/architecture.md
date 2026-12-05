# 架构说明

## 1. 分层

```text
PumpScada.App          WinForms 界面，只做"展示 + 交互"
        │
PumpScada.Controls     纯自绘控件，不含业务逻辑
        │
PumpScada.Core         通讯、点位、采集、报警、存储（net8.0，可在控制台/服务里复用）
```

`Core` 不引用 WinForms，因此同一个采集+报警内核可以直接跑在 Windows 服务、ASP.NET Core 后端或控制台程序里。这是把它拆成独立项目的唯一原因，也是二次开发时最值钱的地方。

## 2. 数据流

```text
IPlcClient.ReadHoldingRegisters(0, 34)
        │  ushort[34]
        ▼
TagCatalog  ── 按 Address 找到 Tag，raw → 工程值
        │  Dictionary<TagId, double>
        ├──────────► SnapshotReady 事件 → 界面刷新
        ├──────────► AlarmEngine.Evaluate → 报警产生/恢复事件 → SQLite
        └──────────► 每 N 秒批量写 Sample 表
```

一次轮询只发一条 Modbus 报文（FC3 读连续 30 个寄存器）。真实项目里这一点很重要：寄存器地址尽量连续，能显著降低通讯负载。

## 3. 线程模型

| 位置 | 线程 |
| --- | --- |
| 采集循环 | 后台 Task（`DataAcquisitionService.LoopAsync`） |
| TCP 读写 | 后台 Task + `SemaphoreSlim` 串行化，防止请求/响应交叉 |
| 报警判断 | 采集线程（纯计算，很快） |
| SQLite 写入 | 采集线程，短事务，批量插入 |
| 界面刷新 | `Control.BeginInvoke` 回到 UI 线程 |
| 控件动画 | 各自的 `System.Windows.Forms.Timer`（指针 33ms、水箱 60ms、叶轮 50ms） |

要点：**后台线程绝不直接碰控件属性**。`AnalogGauge.Value`、`TankView.Value`、`PumpView.State` 都在 setter 里检测 `InvokeRequired` 并自动回投。

## 4. 通讯抽象

```csharp
public interface IPlcClient : IDisposable
{
    string Name { get; }
    bool IsConnected { get; }
    event EventHandler<PlcLogEventArgs>? Log;
    Task<bool> ConnectAsync(CancellationToken ct = default);
    void Disconnect();
    Task<ushort[]> ReadHoldingRegistersAsync(ushort start, ushort count, CancellationToken ct = default);
    Task WriteSingleRegisterAsync(ushort address, ushort value, CancellationToken ct = default);
}
```

- `SimulatedPlcClient`：内部持有 `PumpStationSimulator`，每 100 ms 推进一次工艺模型
- `ModbusTcpClient`：手写 MBAP + PDU，含事务号校验、异常码解析、超时控制

想接新协议时，实现这 5 个成员即可，`DataAcquisitionService` 一行都不用改。

## 5. Modbus TCP 报文

读保持寄存器（FC3）请求，共 12 字节：

```text
[00 01] [00 00] [00 06] [01] [03] [00 00] [00 1E]
 事务号  协议号  长度6  从站  功能码  起始地址  数量30
```

响应：

```text
[00 01] [00 00] [00 3F] [01] [03] [3C] [data...]
                          功能码 字节数=60
```

异常响应：功能码最高位置 1（如 `0x83`），第二字节为异常码（`0x02` = 非法数据地址）。

`tools/PumpScada.Simulator` 里实现的是从站侧：解析 MBAP → 处理 FC3/FC6 → 按同样格式回包。把它跑起来，把上位机切到 `ModbusTcp` 模式，你就能在 Wireshark 里看到完整报文。

## 6. 报警状态机

每个点位维护一个状态：

```text
Info ──数值越限──► High/Low/Critical（立即产生报警）
                    │
                    └──数值回到 阈值 ∓ 死区 以内──► Info（产生"恢复"事件）
```

- 升级（如 High → HighHigh）：立即产生新报警，旧的标记为恢复
- 降级/解除：必须越过死区，避免在阈值附近反复抖动

## 7. 历史数据

```sql
CREATE TABLE Sample (Id INTEGER PRIMARY KEY, TagId TEXT, Ts TEXT, Value REAL);
CREATE TABLE Alarm  (Id INTEGER PRIMARY KEY, Ts TEXT, ClearedTs TEXT, TagId TEXT,
                     TagName TEXT, Level INTEGER, Message TEXT, Value REAL);
```

- `Ts` 用 `yyyy-MM-dd HH:mm:ss.fff` 文本存储，可读、可按字符串排序、SQLite 索引友好
- 查询时若点数超过 `maxPoints`，按固定步长抽稀，界面最多画 1500 个点
- 启动时按 `historyRetentionDays` 清理过期数据（趋势页的"回放"就是从这张表读）

## 8. 自绘控件要点

| 控件 | 关键实现 |
| --- | --- |
| `AnalogGauge` | 起始角 135°、扫过 270°；`PointOnCircle` 算刻度坐标；指针用多边形 + 渐变；数值回落用 0.22 的插值做平滑 |
| `TankView` | `SetClip` 裁剪成圆角罐体，液面用两条正弦叠加成波纹，60ms 推一次相位 |
| `PumpView` | `TranslateTransform` + `RotateTransform` 旋转 6 段圆弧当叶轮 |
| `TrendChart` | 时间轴按 `Window` 映射 X，数据自动算 Y 量程，画双线（粗透明 + 细实线）模拟发光 |
| `ProcessFlowPanel` | 相对坐标摆图元，`Pen.DashOffset` 递减实现"流动"效果 |

所有控件都开了 `OptimizedDoubleBuffer | AllPaintingInWmPaint | UserPaint`，避免闪烁。

---

## 九、v2 新增分层（权限 / 联锁 / 台账 / 班报）

v2 在原"采集—报警—归档"主链路上补了四个服务，职责边界如下：

| 服务 | 职责 | 关键约束 |
| --- | --- | --- |
| `UserService` | 账号、角色、PBKDF2 校验 | 明文密码不落库；首次启动种入 4 个演示账号 |
| `AuditService` | 写审计流水（登录/操作/配置/报警） | 只追加；写失败不阻断生产流程 |
| `InterlockService` | 工艺联锁规则 | 只拦"启动"；停泵永远允许（保证能紧急隔离） |
| `ControlService` | 统一控制通道 | 权限 → 联锁 → 下发 → 审计，四步缺一不可 |
| `DeviceRegistry` | 设备台账积分 | 按真实时间差累加，30s 落库，重启不丢 |
| `ShiftStatisticsService` | 班次水量/电耗 | 流量对时间积分，换班自动结班 |

### 控制链路时序

```mermaid
sequenceDiagram
    participant UI as 界面按钮
    participant C as ControlService
    participant U as UserService
    participant I as InterlockService
    participant D as DataAcquisitionService
    participant A as AuditService

    UI->>C: SetDeviceAsync(设备, 启动)
    C->>U: Can(OperateDevice)?
    alt 权限不足
        U-->>C: false
        C->>A: 写审计（失败）
        C-->>UI: 拒绝原因
    else 有权限
        C->>I: Check(设备, 快照)
        alt 联锁不满足
            I-->>C: Deny(原因)
            C->>A: 写审计（联锁拒绝）
            C-->>UI: 弹窗提示
        else 通过
            C->>D: WriteCommandAsync
            C->>A: 写审计（成功）
            C-->>UI: 指令已下发
        end
    end
```

### 报警状态机

```
正常 ──越限──> 活动·未确认 ──确认──> 活动·已确认
                    │                    │
                    └──────恢复──────────┴──> 已恢复（未确认 / 已确认）
```

`Shelve(tag, duration)` 在状态机之外生效：屏蔽期内该点位不参与判断，也不产生新记录。

### 数据库表

| 表 | 用途 | 索引 |
| --- | --- | --- |
| `Sample` | 时序采样（TagId, Ts, Value） | `IX_Sample_Tag_Ts` |
| `Alarm` | 报警记录，含 `AckTs / AckUser` | `IX_Alarm_Ts` |
| `User` | 账号（哈希 + 盐） | UserName 唯一 |
| `Audit` | 审计流水 | `IX_Audit_Ts` |
| `Device` | 设备台账 | Key 主键 |
| `Shift` | 班次统计 | `IX_Shift_Start` |

老版本库升级通过 `PRAGMA table_info` + `ALTER TABLE` 自动补列，不需要删库。

## 十、v3：工艺扩容与事故工况

v2 的链路是"2 泵 2 罐"，v3 把它扩成一条更接近真实二次供水泵站的链路，并把"事故"变成可演示的功能。

### 10.1 工艺链路

```text
市政管网 ──► 进水阀 ──► 进水总管 ──┬─► 1#进水泵 ─┐
                                  ├─► 2#进水泵 ─┼─► 进水母管 ─► 1#/2#/3# 水箱（各 1/3 流量）
                                  └─► 3#进水泵 ─┘                     │
                                                                     ▼
用户 ◄── 出水阀 ◄── 稳压罐 ◄── 出水总管 ◄─┬─ 1#循环泵 ◄── 1#水箱
                                        ├─ 2#循环泵 ◄── 2#水箱
                                        └─ 3#循环泵 ◄── 3#水箱
```

- 寄存器从 18 个扩到 **34 个**（新增 3# 罐液位/压力、3# 泵与 3# 循环泵状态、稳压罐压力、水锤标志、3# 泵运行小时、3# 泵/3# 循环泵/泄压阀命令）。
- `PumpStationSimulator` 改为三罐并联：进出水按 1/3 均分，各罐独立浮球阀限流与低液位汽蚀限流；出口压力按运行循环泵台数叠加，增加稳压罐压力（滞后于母管）与超压自动泄压。

### 10.2 三类可注入扰动

`TriggerSurge / TriggerWaterCutoff / InjectFault / ClearDisturbances` 四个接口由界面的"工况模拟"栏直接调用：

```text
水锤冲击： outletTarget += amplitude × (剩余时间/总时长)，上升跟随 1.6、回落 0.35 → 冲击感
出口 >5.4 bar： 自动开泄压阀 6 s（超压保护），SurgeFlag=1，流程图管道与稳压罐转红
管网停水： 进水按 0 计算 25 s，进口压力 -1.5 bar，三罐液位持续下降
设备跳闸： 指定设备 Cmd=0 且进入 Fault 态，需人工复位
```

界面层只负责"发命令 + 看结果"，扰动状态通过 `Surge.Flag` 与 `Manifold.Pressure` 两个点位回到上位机，因此换成真实 PLC 时只需要 PLC 侧提供同样的两个点位，界面代码不用改。

### 10.3 联锁扩展

`InterlockService` 改为"按设备族匹配"：`Pump*` 共用进水侧规则（进水阀、三罐全满），`CircPump1/2/3` 通过 `CircTankMap` 绑定各自水箱，并泵判断改为"除自己外任意循环泵在运行且母管压力超限"。新增 6 条单测覆盖 3# 泵与 3# 循环泵，仿真扰动另加 5 条单测（水锤升降、停水掉液位、跳闸入故障态）。

## 十一、v4：五水箱三分区站型

v3 的"三泵三罐一条线"还是太规整，v4 直接把站型做复杂：一个站里同时跑三套工艺。

**低区**（原有）：市政进水 → 进水阀 → 三台进水泵（50 m³/h）→ 进水母管 → 1#/2#/3# 水箱（液位 1.6/1.4/1.2 m 不等，浮球阀限流）→ 三台循环泵（45 m³/h）→ 台阶式出水总管 → 稳压罐 + 检修旁通 → 低区出水阀 → 低区用户。

**高区**（新增）：出水总管取水 → 手阀 → 4#高区泵（32 m³/h）→ 沿 x=1105 立管上行 → 4#屋顶水箱（2.85 m 满量程，低 0.95 m 启泵、高 2.62 m 停泵）→ 高区阀 → 高区用户。高区压力 `1.62 + 2.30×泵运行 + 0.26×罐4液位 + 0.16×水锤`，母管压力低于 1.2 bar 时高区泵吸空保护停机。

**消防**（新增）：出水总管 → 手阀 → 5#消防水箱（2.95 m 满量程，平时 3.2 m³/h 稳压补水）→ 5#消防泵（60 m³/h）→ 消防阀 → 消防管网。液位低于 0.60 m 时消防泵保护停泵并置故障态，需人工复位——和真实消防泵"低液位禁止启动"的规范一致。

### 界面与数据层同步

- 画布 1240×760 → 1600×800（v3）→ **1700×860**；五座水箱尺寸/标高全不相同（98×190、78×148、108×236、92×168、130×150），五台泵错位摆，不再是一列对齐
- 增加止回阀、手阀、流量计 FE-201、压力变送器 PT-101/201/301、液位变送器 LT-101~105、PLC 柜、电缆桥架、排水沟、集水坑、泵基础
- 寄存器 34 → **47**，点位 34 → **36**；左侧压力卡从 2 块表变 3 块（进水/出水/高区），参数行 8 条
- 设备台账 6 → **10** 台（含 4#高区泵、5#消防泵、高区阀、消防阀）
- 联锁新增两族：4#高区泵（母管压力/罐4满液/高区阀）、5#消防泵（消防水位/消防阀）
- 单元测试 33 → **37** 个（新增高区/消防罐存在性、消防泵低液位跳闸、高区泵升压、水锤传导到高区）

## 十二、v5：工艺图布局编辑

现场管路改一次就要改一次画面。v5 把"画面"从写死的绘图代码里解放出来：

- `FlowLayout` / `FlowLayoutStore`（Core）：布局方案是 JSON，键为设备名，值为设计坐标 `(X, Y, Width, Height)`；读失败、空文件、越界坐标全部回落默认或被夹回画布，不让一个坏文件把界面搞崩
- `ProcessFlowPanel`：17 个设备矩形由实例字段持有，可整体套用外部布局；`EditMode` 下接管子控件的鼠标事件做拖拽（屏幕坐标反算设计坐标再存盘），松手抛 `LayoutCommitted`
- 自动布线：手绘走线依赖 1700×860 的设计稿，设备一挪就对不上；因此自定义布局时切到 `DrawAutoRouting`，按设备锚点（左侧进、右侧出、顶部进水、底部出水）逐段正交连接，状态色与流动动画照旧
- `OverviewPage`：工况模拟条加「编辑布局 / 恢复默认」，权限点 `EditTagConfig`（工程师、管理员），进入/退出/保存/恢复都写审计
- 单测 37 → **40**：布局存取往返、坏文件回落、越界夹取

