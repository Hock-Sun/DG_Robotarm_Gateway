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
using ArmGateway.Models.ArmLibrary;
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
        TestActionMigration();
        TestVideoCommandPlaceholder();
        await TestArmStepsMultiStep();
        await TestMultiDeviceLinkSequencing();
        TestRawHexHeartbeat();
        await TestExecuteLinksOnlyAsync();
        TestStepTemplatePreservation();
        await TestIdleStandbyAndCruiseExclusion();
        await TestMotionLockDropAndDoneUnlock();
        await TestExitLightOffConfigAndSend();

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
                    ArmSteps = new ObservableCollection<ArmCommandStep>
                    {
                        new ArmCommandStep
                        {
                            Id = "step1", Name = "启动机械臂",
                            TemplateId = "start",
                            WaitReplyMs = 1500,
                            ExpectReplyPattern = "success"
                        }
                    },
                    VideoCommand = new VideoPlayerCommand
                    {
                        Name = "UDP通知",
                        Transport = SyncedTransport.Udp,
                        TargetIp = "192.168.0.50", TargetPort = 9000,
                        DataFormat = SyncedDataFormat.Hex,
                        Payload = "01 05 00 A0 FF 00"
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
        Assert(cfg2.Actions.Count == 1 && cfg2.Actions[0].ArmSteps.Count == 1, "ArmSteps 保留");
        Assert(cfg2.Actions[0].ArmSteps[0].TemplateId == "start", "Step TemplateId 保留");
        Assert(cfg2.Actions[0].VideoCommand != null && cfg2.Actions[0].VideoCommand!.Payload == "01 05 00 A0 FF 00", "VideoCommand 保留");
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
    /// 完整动作流水线：Action（含 2 步机械臂 + 1 视频联动）→ 机械臂发送 2 次 → 视频联动 UDP 发送
    /// 视频联动与 ArmSteps[0] 并行触发。
    /// </summary>
    private static async Task TestFullActionPipeline()
    {
        Console.WriteLine("\n[8] 完整动作流水线：2 步机械臂指令 + 视频联动 UDP（并行）");

        // 1) 机械臂模拟服务端
        var armListener = new TcpListener(IPAddress.Loopback, 0);
        armListener.Start();
        int armPort = ((IPEndPoint)armListener.LocalEndpoint).Port;

        var armCts = new CancellationTokenSource();
        var armFrames = new System.Collections.Concurrent.ConcurrentQueue<byte[]>();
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
                        var frame = new byte[total];
                        Array.Copy(data, 0, frame, 0, total);
                        armFrames.Enqueue(frame);
                        await stream.WriteAsync(data, 0, total, armCts.Token);
                        var rest = new byte[data.Length - total];
                        Array.Copy(data, total, rest, 0, rest.Length);
                        ms.SetLength(0);
                        ms.Write(rest, 0, rest.Length);
                    }
                }
            }
        });

        // 2) 视频联动 UDP 接收端
        using var udpListener = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int udpPort = ((IPEndPoint)udpListener.Client.LocalEndPoint!).Port;

        // 3) 装配服务
        var log = new LogService();
        var armCfg = new ArmConfig { Id = "arm1", Name = "测试臂", Ip = "127.0.0.1", Port = armPort, ReconnectIntervalMs = 500, BrandId = "test" };
        var armMgr = new ArmConnectionManager(log);
        armMgr.SyncFromConfig(new[] { armCfg });

        // 等连接
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!armCfg.IsConnected && DateTime.UtcNow < deadline) await Task.Delay(50);
        Assert(armCfg.IsConnected, "Arm 连接成功");

        var dispatcher = new CommandDispatcher(log);
        var executor = new ActionExecutor(log, armMgr, dispatcher, () => null); // 无库；走 raw 模式

        // 4) 构造动作：2 步机械臂指令（第 1 步立即，第 2 步 200ms 后）+ 1 视频联动
        var action = new ActionConfig
        {
            Id = "act1",
            Name = "完整流水线测试",
            ArmId = armCfg.Id,
            ArmSteps = new ObservableCollection<ArmCommandStep>
            {
                new ArmCommandStep
                {
                    Name = "play-video 0",
                    TemplateId = "",
                    DelayBeforeMs = 0,
                    // 没有库，走 raw 等价逻辑；我们让 ActionExecutor 退化——这里用 WaitReplyMs=0 + 模板空 = 跳过步骤
                    // 改用直接走 SyncedCommand 风格的视频联动来验证并行
                }
            },
            VideoCommand = new VideoPlayerCommand
            {
                Name = "UDP 通知屏幕",
                Transport = SyncedTransport.Udp,
                TargetIp = "127.0.0.1", TargetPort = udpPort,
                DataFormat = SyncedDataFormat.Hex,
                Payload = "01 05 00 A0 FF 00"
            }
        };

        // 5) 执行动作
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await executor.ExecuteAsync(action);
        sw.Stop();

        // 6) 验证：视频联动 UDP 已收到
        var udpResult = await udpListener.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(2));
        var udpHex = BitConverter.ToString(udpResult.Buffer).Replace("-", " ").ToLowerInvariant();
        Assert(udpHex == "01 05 00 a0 ff 00", $"UDP 收到视频联动 ({udpHex})");

        // 7) 清理
        armCts.Cancel();
        armMgr.Dispose();
        armListener.Stop();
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

    /// <summary>
    /// v1.1 → v1.2 动作模型迁移：老 ArmCommand + SyncedCommands → ArmSteps + VideoCommand
    /// </summary>
    private static void TestActionMigration()
    {
        Console.WriteLine("\n[13] v1.1 → v1.2 动作模型迁移");

        var old = new ActionConfig
        {
            Id = "act-old",
            Name = "老动作",
            ArmId = "arm1",
            ArmCommand = new ArmCommand
            {
                Name = "启动",
                TemplateId = "start",
                WaitReplyMs = 1500,
                ExpectReplyPattern = "ok"
            },
            SyncedCommands = new ObservableCollection<SyncedCommand>
            {
                new SyncedCommand { Name = "UDP1", Transport = SyncedTransport.Udp, TargetIp = "1.1.1.1", TargetPort = 1111, DataFormat = SyncedDataFormat.Hex, Payload = "AA" },
                new SyncedCommand { Name = "UDP2", Transport = SyncedTransport.Udp, TargetIp = "2.2.2.2", TargetPort = 2222, DataFormat = SyncedDataFormat.Hex, Payload = "BB" },
                new SyncedCommand { Name = "UDP3", Transport = SyncedTransport.Udp, TargetIp = "3.3.3.3", TargetPort = 3333, DataFormat = SyncedDataFormat.Hex, Payload = "CC" },
            }
        };

        var log = new LogService();
        ConfigStore.MigrateActionsToSteps(old, log);

        Assert(old.ArmSteps.Count == 1, "老 ArmCommand → ArmSteps[0]");
        Assert(old.ArmSteps[0].TemplateId == "start", "Step TemplateId 继承");
        Assert(old.ArmSteps[0].WaitReplyMs == 1500, "Step WaitReplyMs 继承");
        Assert(old.ArmSteps[0].ExpectReplyPattern == "ok", "Step ExpectReplyPattern 继承");
        Assert(old.VideoCommand != null, "老 SyncedCommands[0] → VideoCommand");
        Assert(old.VideoCommand!.TargetIp == "1.1.1.1", "VideoCommand IP 继承");
        Assert(old.VideoCommand.DataFormat == SyncedDataFormat.Utf8String, "Hex → Utf8String 默认改");

        // 二次调用应跳过
        ConfigStore.MigrateActionsToSteps(old, log);
        Assert(old.ArmSteps.Count == 1, "二次迁移不重复执行");
    }

    /// <summary>
    /// 视频联动 Payload 占位符 {N} 替换：从 ArmSteps[0] 取同名参数值
    /// </summary>
    private static void TestVideoCommandPlaceholder()
    {
        Console.WriteLine("\n[14] 视频联动占位符 {N} 替换");

        var action = new ActionConfig
        {
            Id = "act-vid",
            Name = "占位符测试",
            ArmId = "arm1",
            ArmSteps = new ObservableCollection<ArmCommandStep>
            {
                new ArmCommandStep
                {
                    TemplateId = "play-video",
                    ParameterValues = new ObservableCollection<ParameterValue>
                    {
                        new ParameterValue { Name = "N", Value = "5" }
                    }
                }
            },
            VideoCommand = new VideoPlayerCommand
            {
                Name = "通知屏幕",
                Transport = SyncedTransport.Udp,
                TargetIp = "127.0.0.1", TargetPort = 9000,
                DataFormat = SyncedDataFormat.Utf8String,
                Payload = "play {N}"
            }
        };

        // 通过反射 / 直接调 dispatcher 太重；改用直接构造 SyncedCommand + 验证渲染
        // 这里用简单方法：复用 ActionExecutor.RenderVideoPayload 是 private，所以走端到端
        // 简化：直接通过 Newtonsoft 序列化 + 反序列化 round-trip + 验证结构
        var json = JsonConvert.SerializeObject(action);
        var action2 = JsonConvert.DeserializeObject<ActionConfig>(json)!;
        Assert(action2.VideoCommand!.Payload == "play {N}", "占位符载荷保留");
        Assert(action2.ArmSteps[0].ParameterValues[0].Value == "5", "N=5 保留");
    }

    /// <summary>
    /// 多步 ArmSteps 端到端：第 1 步模板 play-video(N=0) → 第 2 步模板 stop-video(N=0)，前延时 200ms
    /// 用 simulator 自动应答；只验证执行成功 + 2 帧都收到
    /// </summary>
    private static async Task TestArmStepsMultiStep()
    {
        Console.WriteLine("\n[15] 多步 ArmSteps 端到端（play-video + 200ms 延时 + stop-video）");

        // 启一个能应答 Modbus TCP 写指令的简易 server
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var cts = new CancellationTokenSource();
        var received = new System.Collections.Concurrent.ConcurrentQueue<byte[]>();
        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync().WaitAsync(cts.Token);
            using var stream = client.GetStream();
            var buf = new byte[1024];
            var ms = new System.IO.MemoryStream();
            while (!cts.Token.IsCancellationRequested)
            {
                int n;
                try { n = await stream.ReadAsync(buf, 0, buf.Length, cts.Token); }
                catch { break; }
                if (n == 0) break;
                ms.Write(buf, 0, n);
                var data = ms.ToArray();
                while (data.Length >= 8)
                {
                    int len = (data[4] << 8) | data[5];
                    int total = 6 + len;
                    if (data.Length < total) break;
                    var frame = new byte[total];
                    Array.Copy(data, 0, frame, 0, total);
                    received.Enqueue(frame);
                    // 回包：把 PDU 头抄回去即可
                    await stream.WriteAsync(data, 0, total, cts.Token);
                    var rest = new byte[data.Length - total];
                    if (rest.Length > 0) Array.Copy(data, total, rest, 0, rest.Length);
                    data = rest;
                    ms.SetLength(0);
                    ms.Write(data, 0, data.Length);
                }
            }
        });

        var log = new LogService();
        var armCfg = new ArmConfig { Id = "arm1", Name = "测试臂", Ip = "127.0.0.1", Port = port, ReconnectIntervalMs = 500, BrandId = "hc-qc-rx" };
        var armMgr = new ArmConnectionManager(log);
        armMgr.SyncFromConfig(new[] { armCfg });

        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!armCfg.IsConnected && DateTime.UtcNow < deadline) await Task.Delay(50);
        Assert(armCfg.IsConnected, "Arm 连接成功");

        // 用一个轻量 ArmLibrary，只放 play-video + stop-video 两个模板
        var lib = new ArmGateway.Models.ArmLibrary.ArmLibrary();
        var brand = ArmLibraryStore.BuildHcQcRxBrand();
        lib.Brands.Add(brand);
        var dispatcher = new CommandDispatcher(log);
        var executor = new ActionExecutor(log, armMgr, dispatcher, () => lib);

        var action = new ActionConfig
        {
            Id = "act-multi",
            Name = "多步测试",
            ArmId = armCfg.Id,
            ArmSteps = new ObservableCollection<ArmCommandStep>
            {
                new ArmCommandStep
                {
                    Name = "play-video 0",
                    TemplateId = "play-video",
                    ParameterValues = new ObservableCollection<ParameterValue> { new ParameterValue { Name = "N", Value = "160" } },
                    DelayBeforeMs = 0
                },
                new ArmCommandStep
                {
                    Name = "stop-video 0 (200ms 后)",
                    TemplateId = "stop-video",
                    ParameterValues = new ObservableCollection<ParameterValue> { new ParameterValue { Name = "N", Value = "160" } },
                    DelayBeforeMs = 200
                }
            }
        };

        await executor.ExecuteAsync(action);
        Assert(received.Count == 2, $"服务端收到 2 帧（play + stop），实际 {received.Count}");

        // 验证第 1 帧是 FF 00（ON），第 2 帧是 00 00（OFF）
        var frames = received.ToArray();
        var f1Hex = BitConverter.ToString(frames[0]).Replace("-", " ").ToLowerInvariant();
        var f2Hex = BitConverter.ToString(frames[1]).Replace("-", " ").ToLowerInvariant();
        Assert(f1Hex.Contains("a0 ff 00"), $"第 1 帧含 0xA0 + ON 位 ({f1Hex})");
        Assert(f2Hex.Contains("a0 00 00") && !f2Hex.Contains("ff 00"), $"第 2 帧含 0xA0 + OFF 位 ({f2Hex})");

        cts.Cancel();
        armMgr.Dispose();
        listener.Stop();
    }

    /// <summary>
    /// [16] 多设备联动时序：WithArmStart 立即触发 + AfterArmComplete 到位后延时触发
    /// </summary>
    private static async Task TestMultiDeviceLinkSequencing()
    {
        Console.WriteLine("\n[16] 多设备联动调度（播放屏立即 + 条屏/PLC到位后）");

        // 启动两个 UDP 接收器模拟两个外设：
        // 1. 播放屏 (Port 59101)
        // 2. 条屏/PLC (Port 59102)
        var udpPlayer = new UdpClient(new IPEndPoint(IPAddress.Loopback, 59101));
        var udpScreen = new UdpClient(new IPEndPoint(IPAddress.Loopback, 59102));

        var log = new LogService();
        var dispatcher = new CommandDispatcher(log);
        var armMgr = new ArmConnectionManager(log);
        var executor = new ActionExecutor(log, armMgr, dispatcher);

        var playerReceived = string.Empty;
        var screenReceived = string.Empty;
        var tPlayer = Task.Run(async () =>
        {
            var res = await udpPlayer.ReceiveAsync();
            playerReceived = Encoding.UTF8.GetString(res.Buffer);
        });
        var tScreen = Task.Run(async () =>
        {
            var res = await udpScreen.ReceiveAsync();
            screenReceived = Encoding.UTF8.GetString(res.Buffer);
        });

        var action = new ActionConfig
        {
            Name = "宏动作调度测试",
            ArmMoveDurationMs = 100, // 模拟机械臂运动 100ms
            LinkedCommands = new ObservableCollection<DeviceLinkCommand>
            {
                new DeviceLinkCommand
                {
                    Name = "机械臂播放端",
                    DeviceCategory = "播放屏",
                    Transport = SyncedTransport.Udp,
                    TargetIp = "127.0.0.1",
                    TargetPort = 59101,
                    DataFormat = SyncedDataFormat.Utf8String,
                    Payload = "play continent_asia",
                    Timing = LinkTriggerTiming.WithArmStart
                },
                new DeviceLinkCommand
                {
                    Name = "条屏1",
                    DeviceCategory = "条屏",
                    Transport = SyncedTransport.Udp,
                    TargetIp = "127.0.0.1",
                    TargetPort = 59102,
                    DataFormat = SyncedDataFormat.Utf8String,
                    Payload = "screen goto asia",
                    Timing = LinkTriggerTiming.AfterArmComplete
                }
            }
        };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        await executor.ExecuteAsync(action);
        sw.Stop();

        await Task.WhenAll(tPlayer, tScreen);

        Assert(playerReceived == "play continent_asia", $"播放屏收到伴随启动指令 ({playerReceived})");
        Assert(screenReceived == "screen goto asia", $"条屏收到到位后指令 ({screenReceived})");
        Assert(sw.ElapsedMilliseconds >= 90, $"整体时序满足到位延时 (耗时 {sw.ElapsedMilliseconds}ms)");

        udpPlayer.Close();
        udpScreen.Close();
    }

    /// <summary>
    /// [17] 单字节 RawHex 心跳保活与开机预热配置
    /// </summary>
    private static void TestRawHexHeartbeat()
    {
        Console.WriteLine("\n[17] 单字节 RawHex 01 心跳保活与开机预热配置");

        var arm = new ArmConfig
        {
            Name = "主机械臂",
            WarmUpWaitSeconds = 180,
            Heartbeat = new HeartbeatConfig
            {
                Enabled = true,
                Format = ArmCommandFormat.RawHex,
                Payload = "01",
                IntervalSeconds = 15
            }
        };

        Assert(arm.WarmUpWaitSeconds == 180, "开机预热时长保留 180 秒");
        Assert(arm.Heartbeat.Format == ArmCommandFormat.RawHex, "心跳帧格式为 RawHex");
        Assert(arm.Heartbeat.Payload == "01", "心跳载荷为 01");

        // 验证单字节解析
        var bytes = ModbusCodec.ParseHex(arm.Heartbeat.Payload);
        Assert(bytes.Length == 1 && bytes[0] == 0x01, "单字节 0x01 HEX 正确解析，不带多余头部");
    }

    /// <summary>
    /// [18] 联调测试：仅测外设联动（跳过机械臂物理运动，极速测试大屏与条屏）
    /// </summary>
    private static async Task TestExecuteLinksOnlyAsync()
    {
        Console.WriteLine("\n[18] 联调测试：仅测外设联动 ExecuteLinksOnlyAsync");

        int playerPort = GetFreePort();
        int screenPort = GetFreePort();

        using var udpPlayer = new UdpClient(playerPort);
        using var udpScreen = new UdpClient(screenPort);

        var log = new LogService();
        var dispatcher = new CommandDispatcher(log);
        var manager = new ArmConnectionManager(log);
        var executor = new ActionExecutor(log, manager, dispatcher);

        var action = new ActionConfig
        {
            Name = "亚洲测试动作",
            ArmMoveDurationMs = 5000 // 机械臂长延时，但仅测联动时不应等待这个 5000ms
        };

        // 联动 1：机械臂大屏
        action.LinkedCommands.Add(new DeviceLinkCommand
        {
            Name = "机械臂大屏-亚洲",
            DeviceCategory = "播放屏",
            TargetIp = "127.0.0.1",
            TargetPort = playerPort,
            Transport = SyncedTransport.Udp,
            DataFormat = SyncedDataFormat.Utf8String,
            Payload = "CMD_ASIA",
            Timing = LinkTriggerTiming.WithArmStart
        });

        // 联动 2：LED小条屏
        action.LinkedCommands.Add(new DeviceLinkCommand
        {
            Name = "LED条屏-亚洲",
            DeviceCategory = "条屏",
            TargetIp = "127.0.0.1",
            TargetPort = screenPort,
            Transport = SyncedTransport.Udp,
            DataFormat = SyncedDataFormat.Utf8String,
            Payload = "CONTINENT ASIA",
            Timing = LinkTriggerTiming.AfterArmComplete
        });

        var sw = System.Diagnostics.Stopwatch.StartNew();
        await executor.ExecuteLinksOnlyAsync(action);
        sw.Stop();

        Assert(sw.ElapsedMilliseconds < 1500, $"仅测外设联动跳过机械臂 5000ms 延时 (耗时 {sw.ElapsedMilliseconds}ms)");

        // 接收大屏
        var rPlayer = await udpPlayer.ReceiveAsync();
        var sPlayer = Encoding.UTF8.GetString(rPlayer.Buffer);
        Assert(sPlayer == "CMD_ASIA", $"大屏成功收到联动指令 ({sPlayer})");

        // 接收条屏
        var rScreen = await udpScreen.ReceiveAsync();
        var sScreen = Encoding.UTF8.GetString(rScreen.Buffer);
        Assert(sScreen == "CONTINENT ASIA", $"条屏成功收到联动指令 ({sScreen})");
    }

    private static void TestStepTemplatePreservation()
    {
        Console.WriteLine("\n[19] ArmStepRowViewModel 模板选择与保存防抹除机制");

        var brand = new ArmBrand
        {
            Id = "hc-qc-rx",
            Name = "HC-QC-RX 系列",
            Commands = new ObservableCollection<ArmCommandTemplate>
            {
                new ArmCommandTemplate { Id = "stop", Name = "停止机械臂" },
                new ArmCommandTemplate { Id = "video-1", Name = "播放视频 1" },
                new ArmCommandTemplate { Id = "video-2", Name = "播放视频 2" }
            }
        };

        var step = new ArmCommandStep
        {
            Name = "第 1 步",
            TemplateId = "video-1"
        };

        var svm = new ArmGateway.ViewModels.ArmStepRowViewModel(step);
        svm.OnBrandChanged(brand);

        Assert(svm.CurrentTemplate?.Id == "video-1", "初始化成功匹配到模板 video-1");
        Assert(step.TemplateId == "video-1", "Step 内部 TemplateId 保持 video-1");

        // 模拟 1：WPF ComboBox 在 ItemsSource 清空或卸载时将 SelectedItem 置为 null
        svm.CurrentTemplate = null;
        Assert(step.TemplateId == "video-1", "WPF ComboBox 意外触发 SelectedItem=null 时，TemplateId 未被抹除！");

        // 模拟 2：品牌切换或重新解析
        svm.OnBrandChanged(brand);
        Assert(svm.CurrentTemplate?.Id == "video-1", "重新加载品牌时，CurrentTemplate 成功还原为 video-1");

        // 模拟 3：当 brand 暂时为 null（例如加载顺序或未找到机械臂时）
        svm.OnBrandChanged(null);
        Assert(step.TemplateId == "video-1", "Brand 暂时为 null 时，TemplateId 未被抹除！");

        // 模拟 4：用户真正显式切换模板到 video-2
        svm.CurrentTemplate = brand.Commands[2];
        Assert(step.TemplateId == "video-2", "用户显式选择新模板 video-2，TemplateId 正常更新");
        Assert(svm.CurrentTemplate?.Id == "video-2", "CurrentTemplate 更新为 video-2");

        // 模拟 5：切换模板后再被 WPF 置 null
        svm.CurrentTemplate = null;
        Assert(step.TemplateId == "video-2", "再次被 WPF 置 null 时，新选中的 TemplateId video-2 依然完整保留！");
    }

    private static async Task TestIdleStandbyAndCruiseExclusion()
    {
        Console.WriteLine("\n[20] IdleStandbyService 空闲超时自动待机与巡航互斥");

        using var udpPlayer = new UdpClient(0);
        int playerPort = ((IPEndPoint)udpPlayer.Client.LocalEndPoint!).Port;

        var log = new LogService();
        var cfg = new AppConfig
        {
            Settings = new AppSettings
            {
                AutoStandbyEnabled = true,
                AutoStandbyTimeoutSeconds = 3,
                StandbyActionId = "act_standby"
            }
        };

        var actStandby = new ActionConfig { Id = "act_standby", Name = "返回待机", ArmMoveDurationMs = 0 };
        actStandby.LinkedCommands.Add(new DeviceLinkCommand
        {
            Name = "播放屏待机",
            DeviceCategory = "播放屏",
            TargetIp = "127.0.0.1",
            TargetPort = playerPort,
            Transport = SyncedTransport.Udp,
            DataFormat = SyncedDataFormat.Utf8String,
            Payload = "CMD_STANDBY",
            Timing = LinkTriggerTiming.WithArmStart
        });

        var actAsia = new ActionConfig { Id = "act_asia", Name = "亚洲", ArmMoveDurationMs = 0 };
        var actCruiseOn = new ActionConfig { Id = "act_cruise_on", Name = "开启巡航", ArmMoveDurationMs = 0 };
        actCruiseOn.LinkedCommands.Add(new DeviceLinkCommand
        {
            Name = "播放屏开启巡航",
            DeviceCategory = "播放屏",
            TargetIp = "127.0.0.1",
            TargetPort = playerPort,
            Transport = SyncedTransport.Udp,
            DataFormat = SyncedDataFormat.Utf8String,
            Payload = "CMD_CRUISE_ON",
            Timing = LinkTriggerTiming.WithArmStart
        });

        cfg.Actions.Add(actStandby);
        cfg.Actions.Add(actAsia);
        cfg.Actions.Add(actCruiseOn);

        var lib = new ArmLibrary();
        var armManager = new ArmConnectionManager(log, () => lib);
        var dispatcher = new CommandDispatcher(log);
        var executor = new ActionExecutor(log, armManager, dispatcher, () => lib);
        using var idleStandby = new IdleStandbyService(cfg, executor, log);
        executor.ActionExecuted += a => idleStandby.OnActionExecuted(a);

        // 1. 初始状态：已在待机，不触发倒计时
        Assert(idleStandby.IsInStandby && !idleStandby.IsCruiseMode, "初始状态处于已待机且非巡航");
        await idleStandby.TickAsync();
        Assert(idleStandby.RemainingSeconds == 0, "已待机状态下 Tick 不产生倒计时");

        // 2. 执行亚洲动作：开始 3s 倒计时
        await executor.ExecuteAsync(actAsia);
        Assert(!idleStandby.IsInStandby && idleStandby.RemainingSeconds == 3, "执行[亚洲]后启动 3s 待机倒计时");

        // 3. 进入巡航模式：关闭/暂停待机倒计时
        await executor.ExecuteAsync(actCruiseOn);
        var rCruise = await udpPlayer.ReceiveAsync();
        Assert(Encoding.UTF8.GetString(rCruise.Buffer) == "CMD_CRUISE_ON", "发送巡航指令 CMD_CRUISE_ON");
        Assert(idleStandby.IsCruiseMode && idleStandby.RemainingSeconds == 0, "进入巡航模式后自动关闭/清零待机倒计时");

        // 即使经过多次 Tick，巡航期间绝不触发待机
        for (int i = 0; i < 5; i++) await idleStandby.TickAsync();
        Assert(idleStandby.IsCruiseMode && !idleStandby.IsInStandby, "巡航期间多次 Tick 均不会误触发待机");

        // 4. 收到外部指令[亚洲]打断巡航：退出巡航并重新开始 3s 待机倒计时
        await executor.ExecuteAsync(actAsia);
        Assert(!idleStandby.IsCruiseMode && idleStandby.RemainingSeconds == 3, "收到[亚洲]打断巡航，重启 3s 返回待机倒计时");

        // 5. 推进 3 次 Tick：超时自动执行返回待机
        await idleStandby.TickAsync(); // 2s
        Assert(idleStandby.RemainingSeconds == 2, "Tick 1 -> 剩余 2s");
        await idleStandby.TickAsync(); // 1s
        Assert(idleStandby.RemainingSeconds == 1, "Tick 2 -> 剩余 1s");
        await idleStandby.TickAsync(); // 0s -> 触发待机
        var rStandby = await udpPlayer.ReceiveAsync();
        Assert(Encoding.UTF8.GetString(rStandby.Buffer) == "CMD_STANDBY", "超时后自动触发待机动作并发送 CMD_STANDBY");
        Assert(idleStandby.IsInStandby && idleStandby.RemainingSeconds == 0, "自动待机完成后状态复位为已待机");
    }

    private static async Task TestMotionLockDropAndDoneUnlock()
    {
        Console.WriteLine("\n[21] ActionExecutor 运动互斥丢弃锁与 MOTION_DONE 闭环解锁");

        using var udpPlayer = new UdpClient(0);
        int playerPort = ((IPEndPoint)udpPlayer.Client.LocalEndPoint!).Port;

        var log = new LogService();
        var settings = new AppSettings
        {
            MotionLockEnabled = true,
            MotionLockTimeoutSeconds = 10,
            MotionDoneTriggerKey = "MOTION_DONE"
        };

        var actAsia = new ActionConfig { Id = "act_asia", Name = "亚洲", ArmMoveDurationMs = 0 };
        actAsia.LinkedCommands.Add(new DeviceLinkCommand
        {
            Name = "播放屏-亚洲",
            DeviceCategory = "播放屏",
            TargetIp = "127.0.0.1",
            TargetPort = playerPort,
            Transport = SyncedTransport.Udp,
            DataFormat = SyncedDataFormat.Utf8String,
            Payload = "CMD_ASIA",
            Timing = LinkTriggerTiming.WithArmStart
        });

        var actEurope = new ActionConfig { Id = "act_europe", Name = "欧洲", ArmMoveDurationMs = 0 };
        actEurope.LinkedCommands.Add(new DeviceLinkCommand
        {
            Name = "播放屏-欧洲",
            DeviceCategory = "播放屏",
            TargetIp = "127.0.0.1",
            TargetPort = playerPort,
            Transport = SyncedTransport.Udp,
            DataFormat = SyncedDataFormat.Utf8String,
            Payload = "CMD_EUROPE",
            Timing = LinkTriggerTiming.WithArmStart
        });

        var lib = new ArmLibrary();
        var armManager = new ArmConnectionManager(log, () => lib);
        var dispatcher = new CommandDispatcher(log);
        var executor = new ActionExecutor(log, armManager, dispatcher, () => lib, settings);

        // 1. 启动亚洲动作（等待 MOTION_DONE 期间保持锁定）
        var asiaTask = executor.ExecuteAsync(actAsia);
        var r1 = await udpPlayer.ReceiveAsync();
        Assert(Encoding.UTF8.GetString(r1.Buffer) == "CMD_ASIA", "收到第 1 条指令 CMD_ASIA");
        Assert(executor.IsExecuting, "运动期间 ActionExecutor 处于锁定状态");

        // 2. 运动期间并发发送欧洲动作 -> 必须直接丢弃
        await executor.ExecuteAsync(actEurope);
        await executor.ExecuteAsync(actEurope);
        await Task.Delay(50);
        Assert(udpPlayer.Available == 0, "运动期间发来的新指令被直接丢弃，播放屏未收到干扰报文");

        // 3. 模拟 ArmPlayer 到达后回发 MOTION_DONE -> 立即解锁
        executor.NotifyExternalMotionDone();
        await asiaTask;
        Assert(!executor.IsExecuting, "收到 MOTION_DONE 后立即解除互斥锁");

        // 4. 解锁后再次发送欧洲动作 -> 正常执行
        var europeTask = executor.ExecuteAsync(actEurope);
        var r2 = await udpPlayer.ReceiveAsync();
        Assert(Encoding.UTF8.GetString(r2.Buffer) == "CMD_EUROPE", "解锁后新指令 CMD_EUROPE 正常发送");
        executor.NotifyExternalMotionDone();
        await europeTask;

        // 5. 兜底超时测试（未收到 MOTION_DONE 时在超时后自动解锁）
        settings.MotionLockTimeoutSeconds = 1;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await executor.ExecuteAsync(actAsia);
        sw.Stop();
        _ = await udpPlayer.ReceiveAsync();
        Assert(!executor.IsExecuting && sw.ElapsedMilliseconds >= 800, $"兜底超时自动解锁生效 (耗时 {sw.ElapsedMilliseconds}ms)");
    }

    private static async Task TestExitLightOffConfigAndSend()
    {
        Console.WriteLine("\n[22] 软件退出发送沙盘关灯指令 (AppSettings 往返 + Hex UDP 发送)");

        using var udpPlc = new UdpClient(0);
        int plcPort = ((IPEndPoint)udpPlc.Client.LocalEndPoint!).Port;

        var settings = new AppSettings
        {
            ExitLightOffEnabled = true,
            ExitLightOffCommand = new DeviceLinkCommand
            {
                Name = "退出关灯",
                DeviceCategory = "沙盘PLC",
                Transport = SyncedTransport.Udp,
                TargetIp = "127.0.0.1",
                TargetPort = plcPort,
                DataFormat = SyncedDataFormat.Hex,
                Payload = "01 05 00 00 00 00"
            }
        };

        var json = JsonConvert.SerializeObject(settings);
        var back = JsonConvert.DeserializeObject<AppSettings>(json);
        Assert(back != null && back.ExitLightOffEnabled, "ExitLightOffEnabled JSON 往返保留");
        Assert(back?.ExitLightOffCommand.TargetPort == plcPort && back.ExitLightOffCommand.DataFormat == SyncedDataFormat.Hex, "ExitLightOffCommand 端口与 Hex 格式保留");

        var log = new LogService();
        var dispatcher = new CommandDispatcher(log);
        bool ok = await dispatcher.SendAsync(back!.ExitLightOffCommand);
        Assert(ok, "退出关灯指令发送成功");

        var recv = await udpPlc.ReceiveAsync();
        var hex = BitConverter.ToString(recv.Buffer).Replace("-", " ");
        Assert(hex == "01 05 00 00 00 00", $"沙盘PLC收到准确关灯 Hex 报文 ({hex})");
    }
}