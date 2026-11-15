# 机械臂联动控制网关 (Arm Gateway)

WPF C# 网关程序：与机械臂建立 TCP 长连接，机械臂动作时联动发送 UDP/TCP 指令给屏幕/视频播放器同步播放视频。同时支持外部三方设备通过 UDP 文本触发码远程触发动作。

> 东莞项目 20260128 配套软件 · v1.3.1 · © 金泰集团

## 版本

**v1.3.1**（2026-11-15）· 相对 v1.2.0 主要变更：

- **调度中枢重构**：从单一视频联动全面升级为**多外设时序联动**（`DeviceLinkCommand`），支持条屏1/2/3、沙盘5路灯光PLC、机械臂播放屏等全属性独立配置与调度。
- **到位延时控制**：新增 `ArmMoveDurationMs` 及多时机控制（`WithArmStart` 并发触发、`AfterArmComplete` 到位后触发、`CustomDelay` 自定义延时）。
- **厂家真机协议精确对齐**：
  - 启动机械臂：写寄存器 `00 00 00 00 00 06 01 06 4E 23 00 01`，支持启动后预热等待倒计时；
  - 停止机械臂：写寄存器 `4E 24 = 1`，底层自动连发两遍（间隔 50ms）；
  - 视频 1~6（M10~M15）：写线圈 `00 A0~A5 = FF 00`，2 秒后底层自动发停止位恢复线圈 `00 00`；
  - 心跳保活：单字节 HEX `01` 单向保活心跳实测有效，长效防止 TCP 长连接被局域网或设备挂起。
- **专属高科技应用图标**：制作并生成标准 Windows DIB 16/32/48/64/128 多分辨率 `app.ico`，应用至 PE 头、主窗口及托盘。
- **开机与托盘管理**：设置界面提供「启动时自动最小化到托盘」CheckBox 配置项，即改即存，支持启动直接入托盘。
- **商业授权注册接入**：全面接入 `KingtimeLicense.Wpf` 与 `KingtimeLicense.Wpf.Dialog`（项目编号 `26_DG_YGADSJ`），实现启动强制鉴权与未授权弹窗。
- **自动化测试**：新增至 17 个端到端自动化测试并全部通过。

**v1.2.0**（2026-10-19）· 相对 v1.1.0 主要变更：

- **动作模型重构**：每个动作从「1 条机械臂指令 + N 条联动指令」改为「**N 步机械臂指令序列（1..10 步）** + **0/1 条视频播放器联动指令**」，可表达「先发 play-video N → 3s 后发 stop-video N + 同时给视频播放器发 play N」这种复合动作。
- **强制走模板**：动作里的机械臂步骤必须从机械臂库的指令模板中选，不再有"原始 HEX/JSON 模式"。
- **视频联动独立 IP 配置**：联动指令自带 `TargetIp` / `TargetPort` / `Transport` / `DataFormat`，可发到与机械臂不同 IP 的视频播放器。
- **Payload `{N}` 占位符**：视频联动的负载内容支持 `{Name}` 占位符，执行时从机械臂第 1 步同名参数值替换。
- **并行触发**：视频联动 Task 与机械臂第 1 步同时启动，不阻塞主流程；可配置失败策略（Continue / Abort / SkipVideo）。
- **老配置自动迁移**：v1.1 的 `ArmCommand` / `SyncedCommands` 字段保留在模型上（`[Obsolete]`），首次加载新版时自动合成 `ArmSteps` + `VideoCommand`，保存时只剩新结构。
- **UI 重写**：「动作配置」页拆为「机械臂步骤」（每步选模板 + 动态参数编辑 + 独立延时 + 失败策略 + 上下移/删除）和「视频播放器联动」（☑ 开关 + 折叠面板）两块。

**v1.1.0**（2026-10-18）· 相对 v1.0.0 主要变更：

- **机械臂库**：新增「机械臂库」标签页，支持多品牌管理、指令集编辑、参数化模板（`{Name}` / `{Name:X2}` 占位符）、导入导出。内置 `HC-QC-RX` 品牌。
- **心跳包**：每条机械臂可独立配置心跳（启用/周期秒/格式/Payload），独立 `System.Threading.Timer` 周期发送，与控制指令并发不阻塞。
- **自动启动**：机械臂 TCP 连接成功且 `AutoStartOnConnect=true` 时，自动发送该品牌内置的"启动机械臂"指令。
- **协议举一反三**：通过参数化模板将协议中给的 4 条视频播放指令泛化为 N 条（0..15 → 线圈 0xA0..AF，框架可继续扩展）。`play-video` 模板内置 `FollowUpStopMs=3000` 策略：发完播放位后等 3 秒自动恢复停止位。
- **存储位置迁移**：`%APPDATA%\ArmGateway\` → `<EXE_DIR>/data/`，便于打包便携部署。首次启动时自动从老位置迁移 `config.json` / `library.json`。

## 项目结构

```
armgateway/
├── ArmGateway/                          # 主 WPF 程序
│   ├── Models/                          # 配置数据模型（Newtonsoft.Json 序列化）
│   │   ├── AppConfig.cs                 # 根配置对象
│   │   ├── AppSettings.cs               # 应用设置（开机自启动、自动最小化到托盘）
│   │   ├── ArmConfig.cs                 # 机械臂连接配置（含品牌 ID / 自动启动 / 心跳）
│   │   ├── ArmCommand.cs                # 发给机械臂的命令（v1.2 后仅作兼容保留）
│   │   ├── SyncedCommand.cs             # 联动指令（UDP/TCP），被 VideoPlayerCommand 继承
│   │   ├── ArmCommandStep.cs            # v1.2 一步机械臂指令（模板 + 参数 + 延时 + 失败策略）
│   │   ├── VideoPlayerCommand.cs        # v1.2 视频联动指令（0/1 条，并行触发，支持 {N} 占位符）
│   │   ├── ActionConfig.cs              # v1.2 动作 = N 个 ArmSteps + 0/1 个 VideoCommand
│   │   ├── ExternalTriggerConfig.cs     # 外部 UDP 触发监听 + 触发码→动作 映射
│   │   ├── HeartbeatConfig.cs           # 心跳包配置（启用/周期/格式/Payload）
│   │   ├── LogEntry.cs                  # 日志条目
│   │   └── ArmLibrary/                  # 机械臂库模型
│   │       ├── ProtocolKind.cs          # ModbusTcp / ModbusRtu / JsonRemote
│   │       ├── ArmBrand.cs              # 品牌定义
│   │       ├── ArmCommandTemplate.cs    # 指令模板（带参数）
│   │       └── ArmCommandParameter.cs   # 模板参数
│   ├── Services/                        # 核心服务（无 UI 依赖）
│   │   ├── LogService.cs                # 线程安全的日志收集
│   │   ├── ConfigStore.cs               # 配置加载/保存（<EXE>/data/config.json，自动从 AppData 迁移）
│   │   ├── ArmLibraryStore.cs           # 机械臂库加载/保存/导入/导出
│   │   ├── ModbusCodec.cs               # HEX ↔ Modbus TCP/RTU（含 CRC-16）
│   │   ├── ArmConnection.cs             # 单条机械臂 TCP 长连接（自动重连 + 协议帧拆解）
│   │   ├── ArmConnectionManager.cs      # 管理所有机械臂连接 + 自动启动 + 心跳
│   │   ├── HeartbeatService.cs          # 单条机械臂独立心跳 Timer（与控制并发）
│   │   ├── CommandDispatcher.cs         # 联动指令发送器（UDP/TCP）
│   │   ├── ActionExecutor.cs            # 动作执行：视频联动并行 + ArmSteps 串行 + {N} 占位符渲染
│   │   ├── ExternalUdpListener.cs       # 外部 UDP 文本触发监听
│   │   ├── StartupService.cs            # 开机自启动（写 HKCU 注册表 Run 项）
│   │   ├── TrayService.cs               # 系统托盘图标（NotifyIcon）封装
│   │   ├── AppInfo.cs                   # 从 csproj 元数据读版本/公司/版权
│   │   └── Protocols/                   # 协议编码器
│   │       ├── IProtocolEncoder.cs      # 编码器接口 + 工厂
│   │       └── TemplateRenderer.cs      # 模板占位符渲染
│   ├── ViewModels/                      # MVVM
│   ├── Views/                           # XAML 视图
│   ├── Converters/                      # 值转换器
│   ├── App.xaml(.cs) / MainWindow.xaml(.cs)
│   └── ArmGateway.csproj                # net9.0-windows, WPF, Newtonsoft.Json
├── ArmSimulator/                        # 机械臂模拟器（独立 WPF，与 ArmGateway 联调）
│   ├── Models/                          # SimulatorConfig / AutoReplyRule / ClientConnection / IncomingLog
│   ├── Services/
│   │   ├── ConfigStore.cs               # <EXE>/data/config.json
│   │   ├── SimulatorServer.cs           # TCP 服务端（多客户端 + 自动拆帧）
│   │   └── AutoReplyEngine.cs           # 自动应答规则匹配
│   ├── ViewModels/                      # MVVM
│   ├── Converters/
│   ├── App.xaml(.cs) / MainWindow.xaml(.cs)
│   └── ArmSimulator.csproj              # 链接 ArmGateway 的 ModbusCodec（共享协议编解码）
└── SmokeTest/                           # 控制台烟雾测试（独立工程，链接源文件）
    └── Program.cs                       # 15 个测试：协议编解码、TCP/UDP 回环、完整流水线、模拟器自动应答/多客户端、v1.2 迁移 / {N} 占位符 / 多步流水线
```

## 功能

### 1. 机械臂 TCP 长连接
- 默认端口 **9760**
- 三种协议格式共存：
  - **Modbus TCP HEX**（工业控制主流）：
    - 启动机械臂：`01 06 4E 23 00 01` → 完整 MBAP 帧 `00 00 00 00 00 06 01 06 4E 23 00 01`
    - 播放视频控制：`01 05 00 A0 FF 00` → `00 00 00 00 00 06 01 05 00 A0 FF 00`
  - **JSON ASCII**（远程通讯协议）：`{"cmdType":"query","dsID":"MCRemoteMonitor","queryAddr":["version"]}`
  - **Modbus RTU HEX**（串口，自动加 CRC-16）：`01 06 4E 23 00 01` → `01 06 4E 23 00 01 AE E8`
- 自动断线重连（可配置间隔）
- 接收帧同时按 `\n` 边界（适合 JSON）和 Modbus TCP MBAP 头长度（适合二进制）拆解
- **协议动作完成通知结论**：协议中"向机械臂发送启动指令，都收到回复即为启动成功"，只是请求-应答确认。**协议本身未提供运动完成（动作结束）的主动通知**，需配合固定延时策略（如"3 秒后恢复停止位"）。`ArmCommand.WaitReplyMs` 控制等待回复时长，`ExpectReplyPattern` 控制匹配模式。

### 2. 心跳包（v1.1.0 新增）
- 每条机械臂独立配置：启用 / 周期（秒） / 格式（ModbusTcp / ModbusRtu / Json） / Payload
- **与控制指令并发**：使用独立 `System.Threading.Timer` 周期触发，发送走 `SendOnlyAsync`（只发不等），与 `SendAndWaitAsync` 控制指令互不阻塞
- **机械臂可不回**：心跳只管发，不等待回复；未连接时跳过本轮发送
- 典型配置：周期 5 秒，Payload 写一个 Modbus 寄存器查询指令

### 3. 自动启动（v1.1.0 新增）
- 机械臂 TCP 连接成功 → 自动发送该品牌"启动机械臂"指令（`HC-QC-RX` 内置为 `00 00 00 00 00 06 01 06 4E 23 00 01`）
- 适用场景：软件启动时不需要人工介入机械臂开机流程
- 在「机械臂连接」编辑面板用 `AutoStartOnConnect` 复选框启用/禁用

### 4. 机械臂库（v1.1.0 新增）
「机械臂库」标签页支持：
- **多品牌管理**：增删品牌（每个品牌一个 ID、名称、默认端口、支持的协议）
- **指令集编辑**：每个品牌下增删指令，配置：协议 / 模板 / 参数 / 等待回复 / 期望回复模式
- **参数化模板**：`{Name}` 和 `{Name:X2}` 占位符，使用时填参数值自动渲染（例：`00 00 00 00 00 06 01 05 00 A{N:X2} FF 00` + N=5 → `00 00 00 00 00 06 01 05 00 A5 FF 00`）
- **导入导出**：品牌 JSON 文件可导出备份或跨设备共享
- **存储位置**：`<EXE>/data/library.json`，首次启动自动生成内置 `HC-QC-RX`

#### 内置品牌 `HC-QC-RX 系列`（6 条指令）
| ID | 名称 | 协议 | 说明 |
|----|------|------|------|
| `start` | 启动机械臂 | Modbus TCP | FC06 写寄存器 0x4E23 = 1 |
| `stop` | 急停 | Modbus TCP | FC06 写寄存器 0x4E23 = 0 |
| `play-video` | 播放视频 N | Modbus TCP | FC05 写线圈 0xA{N} = 1，N=0..15；3 秒后自动恢复停止位 |
| `stop-video` | 停止视频 N | Modbus TCP | FC05 写线圈 0xA{N} = 0（手动恢复） |
| `start-rtu` | 启动机械臂（RTU） | Modbus RTU | 带 CRC-16 |
| `query-version` | 查询版本 | JSON | 远程通讯协议 |

**协议举一反三**：协议图只给了 4 条视频播放指令（线圈 0xA0..AF），通过参数化模板（`{N:X2}`）可生成 16 条（0..15）；如需更多路数，编辑模板 + 改参数 `Max` 即可。

### 5. 动作配置（v1.2 重构：机械臂步骤序列 + 可选视频联动）
每个动作 = **N 个机械臂步骤（1..10）** + **0/1 个视频播放器联动指令**。
**执行流程**：
1. 视频联动（如启用）作为 `Task` **与第 1 步同时并行启动**（不阻塞主流程）。
2. 机械臂步骤**按序串行执行**：每步走模板渲染 + 协议编码 + `SendAndWait`；支持每步独立「前延时」和「失败策略」。
3. 等待视频联动 Task 结束。

**机械臂步骤**（每步必填）：
- 选模板：从动作所属机械臂品牌中选一条指令模板（如 `play-video` / `stop-video` / `start`）。
- 模板参数：根据模板定义动态生成输入项（int 类型显示范围提示，string 直接填）。
- 前延时：本步开始前等待毫秒（0 = 立即）。
- 失败策略：本步发送/等待失败时：
  - `Continue`（默认）：仅 log，继续下一步
  - `Abort`：中止整动作
  - `SkipVideo`：中止并取消已启动的视频联动
- 操作：↑↓ 调整顺序，✕ 删除

**视频联动**（可选，☑ 启用开关）：
- 联动名 / 目标 IP / 目标端口：可与机械臂不在同一网段（典型：机械臂 192.168.0.222、视频播放器 192.168.0.50）
- 传输方式：**UDP** / **TCP**
- 数据格式：**UTF-8 字符串** / **ASCII** / **JSON** / **HEX**
- 负载：支持 `{Name}` 占位符，执行时从**机械臂第 1 步同名参数值**替换（例：第 1 步 N=160 + 联动 Payload `play {N}` → 实际发 `play 160`）
- 发送前/后延时、TCP 连接超时、是否发送后关闭连接

**典型场景**：「点一下先发 play-video N=0，3 秒后自动 stop-video，同时给屏幕发 play 0」：

| 字段 | 值 |
|------|-----|
| 目标机械臂 | 机械臂1 |
| 第 1 步 | 模板 `play-video` · N=160 · 前延时 0 · 失败 → Continue |
| 第 2 步 | 模板 `stop-video` · N=160 · 前延时 3000 · 失败 → Continue |
| ☑ 启用视频联动 | UDP 192.168.0.50:9000 · 格式 UTF-8 · 负载 `play {N}` |

**v1.1 → v1.2 自动迁移**：首次加载老配置时，程序自动把 `ArmCommand` 合成 `ArmSteps[0]`、`SyncedCommands[0]` 合成 `VideoCommand`；多余联动项打 Warn 日志。老字段以 `[Obsolete]` 标记保留在 JSON 里，保存时只写新结构。

### 6. 外部三方设备 UDP 触发
- 网关在指定端口监听 UDP 数据包
- 收到 UTF-8/ASCII/GB2312 文本，去掉首尾空白后作为**触发码**
- 在映射表中查找对应动作，命中即执行（异步，不阻塞接收循环）

### 7. 系统设置
- **开机自启动**：勾选后立即写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\ArmGateway`，系统启动时自动运行本程序（无需管理员权限）。取消勾选自动清理。
- **自动最小化到托盘**：勾选后启动即最小化到系统托盘；窗口关闭按钮也变为最小化到托盘（不再退出程序）。通过托盘右键菜单 **显示主界面/退出** 控制窗口。

## 存储位置（v1.1.0 变更）

所有用户数据存到 **EXE 根目录**下的 `data/` 文件夹（便于打包便携部署）：

```
<EXE>/data/
├── config.json         # 主配置（机械臂、动作、外部触发、应用设置）
└── library.json        # 机械臂库（品牌、指令模板）
```

首次启动时若 `data/` 为空但 `%APPDATA%\ArmGateway\` 仍有老配置，**自动迁移**到新位置（Info 级日志提示）。

## 编译运行

```bash
# 构建
dotnet build ArmGateway/ArmGateway.csproj

# 运行
dotnet run --project ArmGateway/ArmGateway.csproj
# 或直接运行：
# ArmGateway/bin/Debug/net9.0-windows/ArmGateway.exe

# 烟雾测试（验证核心逻辑）
dotnet run --project SmokeTest/SmokeTest.csproj

# 机械臂模拟器（独立 WPF，与 ArmGateway 配合测试）
dotnet run --project ArmSimulator/ArmSimulator.csproj
```

## 使用步骤

1. **机械臂连接** 选项卡 → 新增机械臂，填 IP、端口（默认 9760）、品牌（选 `HC-QC-RX 系列`），可选启用 AutoConnect / 心跳 / 自动启动
2. **机械臂库** 选项卡（可选）：查看 / 编辑内置品牌的指令集，或新增自定义品牌
3. **动作配置** 选项卡 → 新增动作：
   - 选择目标机械臂（决定可用指令模板集）
   - 点「＋ 新增步骤」添加第一步，下拉选模板（如 `play-video`），填参数（如 N=160）
   - 可继续添加第二步（如「3 秒后停止」→ 模板 `stop-video`，前延时 3000ms）
   - 如需联动屏幕：☑ 启用视频播放器联动，填目标 IP/端口/Payload（支持 `{N}`）
4. **外部触发** 选项卡（可选）：
   - 启用监听，设置端口（默认 9000）
   - 添加映射（触发码 → 动作）
5. **保存配置** → 配置写入 `<EXE>/data/config.json`
6. 启动后日志会显示连接状态、发送/接收内容、动作执行流程、心跳周期
7. 点击动作的 **▶ 测试触发** 按钮可手动验证
8. 外部设备向网关 UDP 端口发送触发码即可远程触发（如发送 `play_1`）

## 协议示例配置（v1.2 模型）

### 动作 1：启动机械臂 + 联动通知屏幕 1 播放视频
| 字段 | 值 |
|------|-----|
| 目标机械臂 | 机械臂1 |
| 第 1 步 | 模板 `start`（`HC-QC-RX` 内置）· 前延时 0 · 失败 Continue |
| ☑ 启用视频联动 | UDP · 192.168.0.50:9000 · UTF-8 · Payload `play` |

### 动作 2：播放视频 N=0 → 3s 后停止 + 同步触发屏幕
| 字段 | 值 |
|------|-----|
| 目标机械臂 | 机械臂1 |
| 第 1 步 | 模板 `play-video` · N=160 · 前延时 0 · 失败 Continue |
| 第 2 步 | 模板 `stop-video` · N=160 · 前延时 3000 · 失败 Continue |
| ☑ 启用视频联动 | UDP · 192.168.0.50:9000 · UTF-8 · Payload `play {N}`（执行时 N=160 替换为字符串 `160`） |

### 动作 3：查询机械臂版本（无视频联动）
| 字段 | 值 |
|------|-----|
| 目标机械臂 | 机械臂1 |
| 第 1 步 | 模板 `query-version` · 前延时 0 · 失败 Continue |
| ☐ 启用视频联动 | 关闭 |

### 外部触发映射
| 触发码 | 目标动作 |
|--------|----------|
| `play_1` | 动作1（启动+屏幕1） |
| `play_2` | 类似动作1，UDP 目标端口不同 |
| `query_version` | 动作2（查询版本） |

外部设备发送：`echo "play_1" | nc -u 192.168.0.100 9000` （Windows 用 Python/自定义工具发 UDP）

## 验证

运行 `SmokeTest` 工程验证 15 个核心测试：
- HEX 解析（多种分隔符）
- Modbus TCP 帧封装（与协议图完全一致）
- Modbus RTU 帧封装 + CRC-16（与协议图完全一致：`01 06 4e 23 00 01 ae e8`）
- AppConfig JSON 序列化往返
- TCP 回环（模拟机械臂 Modbus 帧）
- UDP 回环（触发码接收）
- ArmConnection 端到端（含 MBAP 帧拆解鲁棒性测试）
- 完整动作流水线（2 步 ArmSteps + 视频联动 UDP 并行）
- StartupService 注册表读写往返（真实写 HKCU Run 项并清理）
- AppSettings 序列化往返（AutoStart、AutoMinimizeToTray）
- SimulatorServer 自动应答（JSON 查询回包、Modbus TCP MBAP 帧回包）
- SimulatorServer 多客户端并发（5 个客户端同时收到应答）
- **v1.1 → v1.2 动作模型迁移**（老 ArmCommand/SyncedCommands 自动合成 ArmSteps/VideoCommand）
- **视频联动 `{N}` 占位符**（ArmSteps[0] N=5 → UDP 实际发送 `play 5`）
- **多步 ArmSteps 端到端**（play-video + 200ms 延时 + stop-video，服务端收到 2 帧）

## 机械臂模拟器（ArmSimulator）

独立的 WPF 程序，作为 ArmGateway 的"对手方"用于联调测试。提供 TCP 服务端，监听指定端口（默认 9760），可同时接受多个客户端连接。

**核心功能**：
- 监听配置端口，接受任意 TCP 客户端（多客户端）
- 自动拆帧：同时按 `\n` 切分（适合 JSON）和 Modbus TCP MBAP 头长度切分（适合二进制）
- **手动发送响应**：选中客户端后，写入 HEX / JSON / 文本，立即发回
- **自动应答规则**：
  - 匹配模式：包含文本（UTF-8）/ 包含 HEX / 完全匹配 HEX
  - 响应格式：JSON / 文本 / HEX
  - 预置 3 个常用规则（JSON 查询版本、Modbus 启动、Modbus 视频控制）
- 实时通信日志：每条带时间、方向、客户端、内容、协议类型标注
- 配置保存到 `<EXE>/data/config.json`（v1.1.0 起迁移）

**联调步骤**：
1. 启动 ArmSimulator，端口设为 9760
2. 启动 ArmGateway，"机械臂连接"页新增 IP=127.0.0.1、Port=9760、品牌=HC-QC-RX、勾选「连接成功自动发送启动指令」、心跳周期 5 秒
3. 观察 ArmGateway「机械臂连接」页：连接成功 → 自动发出 start 指令 → 每 5 秒发一次心跳
4. ArmGateway 中点"动作配置"任意动作的"测试触发"按钮
5. 观察 ArmSimulator 中"通信日志"页：看到入站请求、自动应答出站
6. 观察 ArmGateway "运行日志"：SendAndWait 收到自动应答，标记成功

**协议注意**：Modbus TCP 自动应答需用**完整 MBAP 帧**作为响应（`00 00 00 00 00 06 01 06 4E 23 00 01`），与真实机械臂回包格式一致。预置规则已自动填好。

## 设计要点

- **线程安全**：所有服务支持跨线程调用；UI 通过 `SynchronizationContext` 接收日志更新
- **断线重连**：`ArmConnection` 内置自动重连循环，UI 状态实时更新
- **协议鲁棒性**：MBAP 帧拆解校验 UnitId (1-247) 和 FunctionCode (1-127) 防止误判
- **配置原子写**：`ConfigStore.Save` 通过 `.tmp` + `File.Replace` 避免半写状态
- **心跳并发**：`System.Threading.Timer` + `SendOnlyAsync`（不等回复），与控制指令互不阻塞
- **模板优先**：`{Name}` / `{Name:X2}` 占位符让一份协议定义适用于 N 路控制点
- **存储可移植**：数据存 EXE 根目录 `data/`，方便绿色版打包和团队共享
- **单实例**：未实现（如需可加 Mutex）
- **日志限制**：默认保留 5000 条最新日志

## 依赖

- .NET 9.0 Windows（net9.0-windows）
- Newtonsoft.Json 13.0.3
- WPF + Windows Forms（托盘用）
