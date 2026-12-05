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
IPlcClient.ReadHoldingRegisters(0, 30)
        │  ushort[30]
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
