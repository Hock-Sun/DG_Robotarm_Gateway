using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ArmGateway.Models;
using ArmGateway.Services;
using ArmSimulator.Models;
using ArmSimulator.Services;
using Newtonsoft.Json;

namespace SmokeTest;

/// <summary>
/// 烟雾测试：验证核心协议编码、Modbus 编解码、JSON 配置读写、UDP 收发链路
/// </summary>
public class Program
{
    private static int _failures = 0;

    public static async Task<int> Main()
    {
        Console.WriteLine("═══════════ ArmGateway Smoke Tests ═══════════");

        TestModbusParseHex();
        TestModbusTcpWrap();
        TestModbusRtuWrap();
        TestJsonConfigRoundTrip();
        await TestTcpEchoRoundTrip();
        await TestUdpLoopback();
        await TestArmConnectionSendAndWait();
        await TestFullActionPipeline();
        TestStartupServiceRegistry();
        TestAppSettingsRoundTrip();
        await TestSimulatorServerAutoReply();
        await TestSimulatorServerMultiClient();

        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine("✅ 所有测试通过");
            return 0;
        }
        Console.WriteLine($"❌ {_failures} 个测试失败");
        return 1;
    }

    private static void Assert(bool cond, string name)
    {
        if (cond) Console.WriteLine($"  ✅ {name}");
        else { Console.WriteLine($"  ❌ {name}"); _failures++; }
    }

    private static void TestModbusParseHex()
    {
        Console.WriteLine("\n[1] ModbusCodec.ParseHex");
        var b = ModbusCodec.ParseHex("01 06 4E 23 00 01");
        Assert(b.Length == 6 && b[0] == 0x01 && b[1] == 0x06 && b[2] == 0x4E, "空格分隔 HEX");

        b = ModbusCodec.ParseHex("01,06,4E,23,00,01");
        Assert(b.Length == 6 && b[2] == 0x4E, "逗号分隔 HEX");

        b = ModbusCodec.ParseHex("0x01 0x06 0x4E 0x23");
        Assert(b.Length == 4 && b[0] == 0x01, "0x 前缀 HEX");

        try
        {
            ModbusCodec.ParseHex("01 0");
            Assert(false, "奇数长度应抛异常");
        }
        catch (ArgumentException)
        {
            Assert(true, "奇数长度应抛异常");
        }
    }

    private static void TestModbusTcpWrap()
    {
        Console.WriteLine("\n[2] ModbusCodec.WrapModbusTcp");
        var pdu = ModbusCodec.ParseHex("01 06 4E 23 00 01");
        var tcp = ModbusCodec.WrapModbusTcp(pdu);
        // 期望：00 00 00 00 00 06 01 06 4E 23 00 01
        var hex = BitConverter.ToString(tcp).Replace("-", " ").ToLowerInvariant();
        Assert(hex == "00 00 00 00 00 06 01 06 4e 23 00 01", $"TCP 帧封装正确 ({hex})");
    }

    private static void TestModbusRtuWrap()
    {
        Console.WriteLine("\n[3] ModbusCodec.WrapModbusRtu");
        var pdu = ModbusCodec.ParseHex("01 06 4E 23 00 01");
        var rtu = ModbusCodec.WrapModbusRtu(pdu);
        var hex = BitConverter.ToString(rtu).Replace("-", " ").ToLowerInvariant();
        // 与图2 对照：01 06 4E 23 00 01 AE E8
        Assert(hex == "01 06 4e 23 00 01 ae e8", $"RTU 帧封装 + CRC 正确 ({hex})");
    }

    private static void TestJsonConfigRoundTrip()
    {
        Console.WriteLine("\n[4] AppConfig JSON 序列化往返");
        var cfg = new AppConfig
        {
            Arms = new ObservableCollection<ArmConfig>
            {
                new ArmConfig { Id = "arm1", Name = "机械臂1", Ip = "192.168.0.222", Port = 9760 }
            },
            Actions = new ObservableCollection<ActionConfig>
            {
                new ActionConfig
                {
                    Id = "act1",
                    Name = "启动+播放视频1",
                    ArmId = "arm1",
                    ArmCommand = new ArmCommand
                    {
                        Id = "cmd1", Name = "启动机械臂",
                        Format = ArmCommandFormat.ModbusTcp,
                        Payload = "01 06 4E 23 00 01",
                        WaitReplyMs = 1500,
                        ExpectReplyPattern = "success"
                    },
                    SyncedCommands = new ObservableCollection<SyncedCommand>
                    {
                        new SyncedCommand
                        {
                            Id = "sc1", Name = "UDP通知",
                            Transport = SyncedTransport.Udp,
                            TargetIp = "192.168.0.50", TargetPort = 9000,
                            DataFormat = SyncedDataFormat.Hex,
                            Payload = "01 05 00 A0 FF 00"
                        }
                    }
                }
            },
            ExternalTrigger = new ExternalTriggerConfig
            {
                Enabled = true, BindIp = "0.0.0.0", Port = 9000,
                Mappings = new ObservableCollection<ExternalTriggerMapping>
                {
                    new ExternalTriggerMapping { TriggerKey = "play_1", ActionId = "act1" }
                }
            }
        };

        var json = JsonConvert.SerializeObject(cfg, Formatting.Indented);
        var tmp = Path.Combine(Path.GetTempPath(), "armgateway_smoke_test.json");
        File.WriteAllText(tmp, json);

        var json2 = File.ReadAllText(tmp);
        var cfg2 = JsonConvert.DeserializeObject<AppConfig>(json2);

        Assert(cfg2 != null, "反序列化非空");
        Assert(cfg2!.Arms.Count == 1 && cfg2.Arms[0].Ip == "192.168.0.222", "Arm 配置保留");
        Assert(cfg2.Actions.Count == 1 && cfg2.Actions[0].ArmCommand.Payload == "01 06 4E 23 00 01", "ArmCommand 保留");
        Assert(cfg2.Actions[0].SyncedCommands[0].Payload == "01 05 00 A0 FF 00", "SyncedCommand 保留");
        Assert(cfg2.ExternalTrigger.Mappings[0].TriggerKey == "play_1", "ExternalTriggerMapping 保留");

        File.Delete(tmp);
    }

    private static async Task TestTcpEchoRoundTrip()
    {
        Console.WriteLine("\n[5] TCP 回环：模拟机械臂 Modbus TCP 启动指令");
        // 启动一个 TCP 服务端：收到完整 MBAP 帧后回一个 echo
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            var buf = new byte[1024];
            var ms = new System.IO.MemoryStream();
            while (true)
            {
                int n = await stream.ReadAsync(buf, 0, buf.Length);
                if (n == 0) break;
                ms.Write(buf, 0, n);
                // 拆 MBAP 帧
                var data = ms.ToArray();
                if (data.Length >= 8)
                {
                    int len = (data[4] << 8) | data[5];
                    int total = 6 + len;
                    if (data.Length >= total)
                    {
                        // 回显
                        await stream.WriteAsync(data, 0, total);
                        await stream.FlushAsync();
                        ms.SetLength(0);
                    }
                }
            }
        });

        // 客户端：用 ArmConnection 风格的发送+等待
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port);
        using var ns = tcp.GetStream();
        var payload = ModbusCodec.WrapModbusTcp(ModbusCodec.ParseHex("01 06 4E 23 00 01"));
        await ns.WriteAsync(payload, 0, payload.Length);
        await ns.FlushAsync();

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var recv = new byte[1024];
        int got = await ns.ReadAsync(recv, 0, recv.Length);
        sw.Stop();

        listener.Stop();

        Assert(got == payload.Length, $"收到完整 MBAP 帧 ({got} 字节)");
        Assert(BitConverter.ToString(recv, 0, got).Replace("-", " ").ToLowerInvariant() ==
               "00 00 00 00 00 06 01 06 4e 23 00 01", "回显内容正确");
        Assert(sw.ElapsedMilliseconds < 1000, $"回环耗时合理 ({sw.ElapsedMilliseconds}ms)");
    }

    private static async Task TestUdpLoopback()
    {
        Console.WriteLine("\n[6] UDP 回环：触发码 → 文本解码");
        using var listener = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)listener.Client.LocalEndPoint!).Port;

        var receiveTask = listener.ReceiveAsync();
        await Task.Delay(50); // 等监听就绪

        using var sender = new UdpClient();
        var data = Encoding.UTF8.GetBytes("play_1");
        await sender.SendAsync(data, data.Length, new IPEndPoint(IPAddress.Loopback, port));

        var result = await receiveTask.WaitAsync(TimeSpan.FromSeconds(2));
        var text = Encoding.UTF8.GetString(result.Buffer).Trim();
        Assert(text == "play_1", $"UDP 接收正确 (\"{text}\")");
        listener.Close();
    }

    private static async Task TestArmConnectionSendAndWait()
    {
        Console.WriteLine("\n[7] ArmConnection.SendAndWaitAsync 端到端");
        // 启动模拟服务端
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverCts = new CancellationTokenSource();
        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync().WaitAsync(serverCts.Token);
            using var stream = client.GetStream();
            var buf = new byte[1024];
            var ms = new System.IO.MemoryStream();
            while (!serverCts.Token.IsCancellationRequested)
            {
                int n;
                try { n = await stream.ReadAsync(buf, 0, buf.Length, serverCts.Token); }
                catch { break; }
                if (n == 0) break;
                ms.Write(buf, 0, n);
                var data = ms.ToArray();
                if (data.Length >= 8)
                {
                    int len = (data[4] << 8) | data[5];
                    int total = 6 + len;
                    if (data.Length >= total)
                    {
                        // 回显 + 额外内容
                        var reply = new byte[total + 3];
                        Buffer.BlockCopy(data, 0, reply, 0, total);
                        reply[total] = 0xAA; reply[total + 1] = 0xBB; reply[total + 2] = 0xCC;
                        await stream.WriteAsync(reply, serverCts.Token);
                        await stream.FlushAsync(serverCts.Token);
                        ms.SetLength(0);
                    }
                }
            }
        });

        // 用 ArmConnection
        var log = new LogService();
        var arm = new ArmConfig { Id = "test", Name = "test-arm", Ip = "127.0.0.1", Port = port, ReconnectIntervalMs = 500 };
        var conn = new ArmConnection(arm, log);
        conn.Start();
        // 等连接
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!arm.IsConnected && DateTime.UtcNow < deadline)
            await Task.Delay(50);
        Assert(arm.IsConnected, "ArmConnection 连接成功");

        // 发送 Modbus TCP 启动指令，期望任意回复即成功
        var pdu = ModbusCodec.ParseHex("01 06 4E 23 00 01");
        var tcpFrame = ModbusCodec.WrapModbusTcp(pdu);
        var (ok1, reply1) = await conn.SendAndWaitAsync(tcpFrame, waitMs: 1500, expectPattern: "");
        Assert(ok1, "SendAndWait 收到任意回复即成功");
        Assert(reply1 != null && reply1.Length == 12, $"收到 MBAP 帧 ({reply1?.Length} 字节)");

        // 等服务端处理完
        await Task.Delay(100);

        // 再测一次：用期望模式匹配，应该匹配上回显中的内容
        var (ok2, reply2) = await conn.SendAndWaitAsync(tcpFrame, waitMs: 1500, expectPattern: "06 4e 23");
        Assert(ok2, "SendAndWait 命中期望模式");

        if (!ok2)
        {
            Console.WriteLine("  日志快照：");
            foreach (var e in log.Entries.TakeLast(10))
                Console.WriteLine($"    [{e.LevelText}] {e.Message}");
        }

        conn.Dispose();
        serverCts.Cancel();
        listener.Stop();
    }

    /// <summary>
    /// 完整动作流水线：Action → 机械臂发送 → 联动 UDP 发送 → 联动 TCP 发送
    /// </summary>
    private static async Task TestFullActionPipeline()
    {
        Console.WriteLine("\n[8] 完整动作流水线：ArmCommand + SyncedCommand(UDP+TCP)");

        // 1) 机械臂模拟服务端
        var armListener = new TcpListener(IPAddress.Loopback, 0);
        armListener.Start();
        int armPort = ((IPEndPoint)armListener.LocalEndpoint).Port;

        var armCts = new CancellationTokenSource();
        var armServerTask = Task.Run(async () =>
        {
            using var client = await armListener.AcceptTcpClientAsync().WaitAsync(armCts.Token);
            using var stream = client.GetStream();
            var buf = new byte[1024];
            var ms = new System.IO.MemoryStream();
            while (!armCts.Token.IsCancellationRequested)
            {
                int n;
                try { n = await stream.ReadAsync(buf, 0, buf.Length, armCts.Token); }
                catch { break; }
                if (n == 0) break;
                ms.Write(buf, 0, n);
                var data = ms.ToArray();
                if (data.Length >= 8)
                {
                    int len = (data[4] << 8) | data[5];
                    int total = 6 + len;
                    if (data.Length >= total)
                    {
                        // 模拟机械臂回复：简单回显
                        await stream.WriteAsync(data, 0, total, armCts.Token);
                        ms.SetLength(0);
                    }
                }
            }
        });

        // 2) UDP 联动接收端
        using var udpListener = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int udpPort = ((IPEndPoint)udpListener.Client.LocalEndPoint!).Port;
        var udpTask = udpListener.ReceiveAsync();

        // 3) TCP 联动接收端（作为联动目标设备的 TCP 服务端）
        var tcpListener = new TcpListener(IPAddress.Loopback, 0);
        tcpListener.Start();
        int tcpPort = ((IPEndPoint)tcpListener.LocalEndpoint).Port;
        var tcpCts = new CancellationTokenSource();
        var tcpData = new System.Collections.Concurrent.ConcurrentQueue<byte>();
        var tcpServerTask = Task.Run(async () =>
        {
            using var client = await tcpListener.AcceptTcpClientAsync().WaitAsync(tcpCts.Token);
            using var stream = client.GetStream();
            var buf = new byte[1024];
            while (!tcpCts.Token.IsCancellationRequested)
            {
                int n;
                try { n = await stream.ReadAsync(buf, 0, buf.Length, tcpCts.Token); }
                catch { break; }
                if (n == 0) break;
                for (int i = 0; i < n; i++) tcpData.Enqueue(buf[i]);
                tcpCts.CancelAfter(200); // 收齐就退出
            }
        });

        // 4) 装配服务
        var log = new LogService();
        var armCfg = new ArmConfig { Id = "arm1", Name = "测试臂", Ip = "127.0.0.1", Port = armPort, ReconnectIntervalMs = 500 };
        var armMgr = new ArmConnectionManager(log);
        armMgr.SyncFromConfig(new[] { armCfg });

        // 等连接
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!armCfg.IsConnected && DateTime.UtcNow < deadline) await Task.Delay(50);
        Assert(armCfg.IsConnected, "Arm 连接成功");

        var dispatcher = new CommandDispatcher(log);
        var executor = new ActionExecutor(log, armMgr, dispatcher);

        // 5) 构造动作：Modbus TCP 启动机械臂 + UDP 通知 + TCP 通知（不同 delay）
        var action = new ActionConfig
        {
            Id = "act1",
            Name = "完整流水线测试",
            ArmId = armCfg.Id,
            ArmCommand = new ArmCommand
            {
                Name = "启动机械臂",
                Format = ArmCommandFormat.ModbusTcp,
                Payload = "01 06 4E 23 00 01",
                WaitReplyMs = 1500,
                ExpectReplyPattern = "" // 任意回复即成功
            },
            SyncedCommands = new System.Collections.ObjectModel.ObservableCollection<SyncedCommand>
            {
                new SyncedCommand
                {
                    Name = "UDP 通知屏幕A",
                    Transport = SyncedTransport.Udp,
                    TargetIp = "127.0.0.1", TargetPort = udpPort,
                    DataFormat = SyncedDataFormat.Hex,
                    Payload = "01 05 00 A0 FF 00",
                    DelayBeforeMs = 0
                },
                new SyncedCommand
                {
                    Name = "TCP 通知屏幕B",
                    Transport = SyncedTransport.Tcp,
                    TargetIp = "127.0.0.1", TargetPort = tcpPort,
                    DataFormat = SyncedDataFormat.Hex,
                    Payload = "01 05 00 A1 FF 00",
                    DelayBeforeMs = 50
                }
            }
        };

        // 6) 执行动作
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await executor.ExecuteAsync(action);
        sw.Stop();

        // 7) 验证：UDP 收到联动指令
        var udpResult = await udpTask.WaitAsync(TimeSpan.FromSeconds(2));
        var udpHex = BitConverter.ToString(udpResult.Buffer).Replace("-", " ").ToLowerInvariant();
        Assert(udpHex == "01 05 00 a0 ff 00", $"UDP 收到联动指令 ({udpHex})");

        // TCP 收到联动指令
        await tcpServerTask;
        var tcpBytes = new byte[tcpData.Count];
        for (int i = 0; i < tcpBytes.Length; i++) tcpData.TryDequeue(out tcpBytes[i]);
        var tcpHex = BitConverter.ToString(tcpBytes).Replace("-", " ").ToLowerInvariant();
        Assert(tcpHex == "01 05 00 a1 ff 00", $"TCP 收到联动指令 ({tcpHex})");

        // 8) 清理
        armCts.Cancel();
        tcpCts.Cancel();
        armMgr.Dispose();
        armListener.Stop();
        tcpListener.Stop();
        udpListener.Close();
    }

    /// <summary>
    /// 开机自启动：测试注册表读写往返
    /// </summary>
    private static void TestStartupServiceRegistry()
    {
        Console.WriteLine("\n[9] StartupService 注册表读写");
        var log = new LogService();
        var svc = new StartupService(log);

        // 备份当前状态
        var beforeState = svc.IsRegistered();
        Console.WriteLine($"  当前注册表状态：{(beforeState ? "已注册" : "未注册")}");

        // 测试 enable
        Assert(svc.SetEnabled(true), "启用自启动");
        Assert(svc.IsRegistered(), "注册表查询为已注册");

        // 测试 disable
        Assert(svc.SetEnabled(false), "关闭自启动");
        Assert(!svc.IsRegistered(), "注册表查询为未注册");

        // 测试同步
        svc.SyncToDesired(true);
        Assert(svc.IsRegistered(), "SyncToDesired(true) 已注册");
        svc.SyncToDesired(false);
        Assert(!svc.IsRegistered(), "SyncToDesired(false) 未注册");

        // 恢复初始状态
        svc.SyncToDesired(beforeState);
    }

    /// <summary>
    /// AppSettings（AutoStart、AutoMinimizeToTray）配置序列化往返
    /// </summary>
    private static void TestAppSettingsRoundTrip()
    {
        Console.WriteLine("\n[10] AppSettings JSON 序列化往返");
        var cfg = new AppConfig
        {
            Settings = new AppSettings { AutoStart = true, AutoMinimizeToTray = true }
        };
        var json = JsonConvert.SerializeObject(cfg, Formatting.Indented);
        var tmp = Path.Combine(Path.GetTempPath(), "armgateway_settings_test.json");
        File.WriteAllText(tmp, json);
        var json2 = File.ReadAllText(tmp);
        var cfg2 = JsonConvert.DeserializeObject<AppConfig>(json2);

        Assert(cfg2 != null && cfg2.Settings != null, "AppSettings 反序列化非空");
        Assert(cfg2.Settings.AutoStart == true, "AutoStart 保留");
        Assert(cfg2.Settings.AutoMinimizeToTray == true, "AutoMinimizeToTray 保留");

        File.Delete(tmp);
    }

    /// <summary>
    /// 模拟器服务端：自动应答（Modbus TCP + JSON）
    /// </summary>
    private static async Task TestSimulatorServerAutoReply()
    {
        Console.WriteLine("\n[11] SimulatorServer 自动应答");

        // 用一个临时端口避免冲突
        int port = GetFreePort();
        var rules = new ObservableCollection<AutoReplyRule>
        {
            new AutoReplyRule
            {
                Name = "查询版本回包",
                MatchMode = MatchMode.ContainsText,
                MatchPattern = "queryAddr",
                ResponseFormat = ResponseFormat.Json,
                ResponsePayload = "{\"dsID\":\"MCRemoteMonitor\",\"cmdType\":\"queryEcho\",\"queryData\":[\"HC-QC-RX-2.0.2.7-beta56-BKT_1.0.2_lsw\"]}",
            },
            new AutoReplyRule
            {
                Name = "Modbus 启动回包",
                MatchMode = MatchMode.ContainsHex,
                MatchPattern = "01 06 4E 23 00 01",
                ResponseFormat = ResponseFormat.Hex,
                // 完整 MBAP 回包（与真实机械臂回包一致）
                ResponsePayload = "00 00 00 00 00 06 01 06 4E 23 00 01",
            },
        };

        using var server = new SimulatorServer();
        var engine = new AutoReplyEngine(rules, server);

        var received = new System.Collections.Concurrent.ConcurrentBag<(string label, byte[] data)>();
        server.FrameReceived += async (conn, frame) =>
        {
            received.Add((conn.RemoteEndPoint, frame.Data));
            // 模拟 MainViewModel 中的行为：调用自动应答
            await engine.TryReplyAsync(frame, conn);
        };

        server.Start("127.0.0.1", port);
        await Task.Delay(100);
        Assert(server.IsRunning, $"模拟器在 127.0.0.1:{port} 启动");

        // ---- 子场景 1：JSON 查询 ----
        using (var client = new TcpClient())
        {
            await client.ConnectAsync("127.0.0.1", port);
            var stream = client.GetStream();

            var jsonCmd = "{\"cmdType\":\"query\",\"dsID\":\"MCRemoteMonitor\",\"queryAddr\":[\"version\"]}\n";
            var sendBytes = Encoding.UTF8.GetBytes(jsonCmd);
            await stream.WriteAsync(sendBytes);

            // 读自动应答
            var resp = await ReadNBytesAsync(client, 2000);
            var respStr = Encoding.UTF8.GetString(resp).Trim();
            Assert(respStr.Contains("queryEcho"), $"JSON 查询自动应答 ({respStr.Substring(0, Math.Min(60, respStr.Length))}...)");
        }

        // ---- 子场景 2：Modbus TCP 启动帧 ----
        using (var client = new TcpClient())
        {
            await client.ConnectAsync("127.0.0.1", port);
            var stream = client.GetStream();

            var modbusPdu = ModbusCodec.ParseHex("01 06 4E 23 00 01");
            var modbusFrame = ModbusCodec.WrapModbusTcp(modbusPdu);
            await stream.WriteAsync(modbusFrame);

            // 模拟器应答的也是完整 MBAP 帧
            var resp = await ReadNBytesAsync(client, 2000);
            var hex = BitConverter.ToString(resp).Replace("-", " ").ToLowerInvariant();
            Assert(hex == "00 00 00 00 00 06 01 06 4e 23 00 01", $"Modbus TCP 自动应答 MBAP 帧 ({hex})");
        }

        await server.StopAsync();
        Assert(!server.IsRunning, "模拟器已停止");
    }

    /// <summary>
    /// 模拟器服务端：多客户端并发连接
    /// </summary>
    private static async Task TestSimulatorServerMultiClient()
    {
        Console.WriteLine("\n[12] SimulatorServer 多客户端并发");

        int port = GetFreePort();
        var rules = new ObservableCollection<AutoReplyRule>
        {
            new AutoReplyRule
            {
                Name = "全部回包",
                MatchMode = MatchMode.ContainsText,
                MatchPattern = "ping",
                ResponseFormat = ResponseFormat.Text,
                ResponsePayload = "pong",
            },
        };

        using var server = new SimulatorServer();
        var engine = new AutoReplyEngine(rules, server);
        server.FrameReceived += async (conn, frame) =>
        {
            await engine.TryReplyAsync(frame, conn);
        };

        int maxConnected = 0;
        int connectedCount = 0;
        server.ClientConnected += _ =>
        {
            Interlocked.Increment(ref connectedCount);
            int cur;
            do
            {
                cur = maxConnected;
                if (connectedCount <= cur) break;
            } while (Interlocked.CompareExchange(ref maxConnected, connectedCount, cur) != cur);
        };

        server.Start("127.0.0.1", port);
        await Task.Delay(100);

        int clientCount = 5;
        var tasks = new Task<bool>[clientCount];
        for (int i = 0; i < clientCount; i++)
        {
            int idx = i;
            tasks[i] = Task.Run(async () =>
            {
                using var c = new TcpClient();
                await c.ConnectAsync("127.0.0.1", port);
                var s = c.GetStream();
                await s.WriteAsync(Encoding.UTF8.GetBytes($"ping-{idx}\n"));
                var resp = await ReadNBytesAsync(c, 2000);
                return Encoding.UTF8.GetString(resp).Trim() == "pong";
            });
        }

        var results = await Task.WhenAll(tasks);
        int success = results.Count(r => r);
        Assert(success == clientCount, $"5 个客户端并发均收到自动应答 (成功 {success}/{clientCount})");
        Assert(maxConnected == clientCount, $"模拟器在峰值时注册了 {clientCount} 个客户端（实际峰值 {maxConnected}）");

        await server.StopAsync();
    }

    private static int GetFreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    private static async Task<byte[]> ReadNBytesAsync(TcpClient c, int timeoutMs)
    {
        var buf = new List<byte>();
        var stream = c.GetStream();
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (c.Available > 0)
            {
                var b = new byte[c.Available];
                int n = await stream.ReadAsync(b.AsMemory(0, b.Length));
                buf.AddRange(b.Take(n));
                // 给 50ms 等更多数据
                await Task.Delay(50);
                if (c.Available == 0) break;
            }
            else
            {
                await Task.Delay(20);
            }
        }
        return buf.ToArray();
    }
}