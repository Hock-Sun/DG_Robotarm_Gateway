# 项目状态记录（CLAUDE.md）

> 最后更新：2026-11-15
> 覆盖范围：东莞项目（20260128）展厅软件群 — 机械臂核心调度网关（ArmGateway v1.3.1）

---

## 1. 项目状态

**当前状态：网关核心调度、外设时序联动、厂家真机协议对齐、专属图标与授权注册组件均已交付就绪。**

- **系统定位**：东莞展厅「机械臂挂屏展示」展项的核心中枢。接收中控 UDP 指令，调度机械臂 Modbus TCP 动作，并按时序分发联动指令至条屏、沙盘 5 路 PLC 及末端播放屏。
- **真机协议对齐**：
  1. **开机预热与启动**：启动机械臂写寄存器 `00 00 00 00 00 06 01 06 4E 23 00 01`，支持启动后预热等待倒计时。
  2. **急停两遍连发**：急停写寄存器 `4E 24 = 1`，底层自动以 50ms 间隔连发两遍。
  3. **视频点位触发与自恢复**：视频 1 ~ 视频 6（M10~M15）写线圈 `00 A0~A5 = FF 00`，2 秒后底层自动发停止位恢复线圈 `00 00`。
  4. **心跳保活**：单字节 HEX `01` 单向保活心跳实测有效，长效防止 TCP 长连接被局域网交换机或机械臂侧静默挂起。
- **商业授权与交付**：已全流程接入 `KingtimeLicense` 授权注册组件（东莞项目 `26_DG_YGADSJ`），生成并应用专属科技风应用图标，支持开机自启动与启动最小化到托盘。

---

## 2. 功能梳理（一段话）

本项目是东莞展厅「机械臂挂屏展示」展项的核心调度中枢：**① ArmGateway 网关**（WPF / .NET 9）—— 作为中控 UDP Server 接收中心控制指令（待机、大洲切换等），与机械臂保持 Modbus TCP 长连接并以单字节 HEX `01` 保活；动作支持「机械臂多步串行执行 + 到位延时等待 + 任意多外设联动扇出（3路条屏、5路沙盘PLC、机械臂播放屏等）」，支持并发立即触发与到位后延时触发；支持启动自动最小化到托盘；内嵌商业注册授权弹窗校验；**② ArmSimulator 机械臂模拟器** —— 独立 TCP 服务端 + 预置自动应答规则；**③ 自动化测试套件** —— 17 个端到端自动化测试覆盖编解码、回环通信、多外设时序调度与平滑迁移。

---

## 3. 当前进度盘点

### 3.1 已完成

| 功能模块 | 状态 | 说明 |
|---|---|---|
| **ArmGateway 总控网关** | ✅ v1.3.1 完成 | 升级为总控调度中枢；多外设联动列表（DeviceLinkCommand：条屏/沙盘PLC/播放屏/自定义）；到位延时控制（ArmMoveDurationMs）；发送时机控制（WithArmStart / AfterArmComplete / CustomDelay）；开机预热等待倒计时；单字节 HEX 01 单向保活心跳 |
| **机械臂真机协议对齐** | ✅ 完成 | 严格对齐厂家协议：启动 (`4E 23 = 1`)；急停连发两遍 (`4E 24 = 1` × 2)；视频 1~6（M10~M15，线圈 A0~A5，2 秒自动恢复 `00 00`） |
| **协议编解码修复** | ✅ 完成 | 修复 `ModbusTcpEncoder` 针对已携带 6 字节 MBAP 报文进行二次封装导致生成 18 字节残帧的 Bug，支持 12 字节标准帧透传 |
| **配置与属性持久化** | ✅ 完成 | 修复机械臂参数属性 `INotifyPropertyChanged` 缺失导致的无法编辑问题；UI 增加「💾 保存此机械臂配置」按钮；配置开关即改即存 |
| **专属应用图标** | ✅ 完成 | 制作并生成标准 Windows DIB 16/32/48/64/128 多分辨率 `app.ico`；已应用于 EXE PE 头、MainWindow 标题栏及 TrayService 系统托盘 |
| **托盘与自启动管理** | ✅ 完成 | 提供「启动时自动最小化到托盘」CheckBox 配置项；开机自启动与 HKCU 注册表 Run 项双向同步 |
| **KingtimeLicense 注册组件** | ✅ 完成 | 引入 `KingtimeLicense.Wpf` 与 `KingtimeLicense.Wpf.Dialog`（升级支持 `net9.0-windows`）；配置东莞项目 `26_DG_YGADSJ`；启动强制鉴权、未授权弹窗拦截、周期后台校验 |
| **ArmSimulator 模拟器** | ✅ 完成 | TCP 服务端、JSON/HEX 自动拆帧、预置应答规则、多客户端并发 |
| **SmokeTest 烟雾测试** | ✅ 17/17 通过 | 17 个自动化测试全部通过：覆盖编解码、回环通信、多设备时序调度、单字节 01 心跳保活、版本平滑迁移等 |

### 3.2 待真机/联调对接项

- 机械臂「运动到点位」指令 —— 目前厂家真机点位到位仅支持按固定延时触发，后续真机有查询到位协议时可进一步升级；
- 5 个终点动作（`goto-asia` / `goto-europe` / `goto-america` / `goto-oceania` / `goto-africa`）及待机动作与现场条屏、PLC 实物地址联调。

---

## 4. 关键文件与工程结构

| 路径 | 说明 |
|---|---|
| `ArmGateway/ArmGateway.csproj` | 主程序工程文件（.NET 9 WPF + WinForms NotifyIcon + License 引用） |
| `ArmGateway/app.ico` | 专属高精度 Windows DIB 多尺寸应用图标 |
| `ArmGateway/config.json` | 客户端授权配置文件（东莞项目 `26_DG_YGADSJ`） |
| `ArmGateway/Models/DeviceLinkCommand.cs` | 多外设联动指令数据模型（条屏/沙盘PLC/播放屏/时机控制） |
| `ArmGateway/Models/ActionConfig.cs` | 动作配置模型（支持步骤序列、到位延时、联动外设列表） |
| `ArmGateway/Services/ActionExecutor.cs` | 动作执行中枢（调度机械臂步骤、到位延时等待、多外设时序分流） |
| `ArmGateway/Services/ArmLibraryStore.cs` | 内置厂家协议库（启动、连发急停、视频1~6自恢复停止位） |
| `ArmGateway/Services/TrayService.cs` | 托盘图标与右键菜单交互服务（优先加载专属 app.ico） |
| `ArmGateway/App.xaml.cs` | 程序启动入口：接入 KingtimeLicense 弹窗授权校验 |
| `SmokeTest/Program.cs` | 17 项端到端自动化回归测试套件 |
