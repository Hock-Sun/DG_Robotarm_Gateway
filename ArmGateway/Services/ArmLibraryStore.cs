using System;
using System.IO;
using System.Linq;
using ArmGateway.Models.ArmLibrary;
using Newtonsoft.Json;

namespace ArmGateway.Services
{
    /// <summary>
    /// 机械臂库加载/保存（&lt;EXE_DIR&gt;/data/library.json，原子写）
    /// 首次启动时自动生成内置品牌"HC-QC-RX"
    /// </summary>
    public class ArmLibraryStore
    {
        private readonly LogService _log;
        private readonly string _libraryPath;

        public string LibraryPath => _libraryPath;

        public ArmLibraryStore(LogService log, string? overridePath = null)
        {
            _log = log;
            _libraryPath = overridePath ?? GetDefaultLibraryPath();
        }

        /// <summary>
        /// 如果新位置没有库文件但老 AppData 有，自动迁移。
        /// </summary>
        public void MigrateFromAppDataIfNeeded()
        {
            try
            {
                if (File.Exists(_libraryPath)) return;
                var oldPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "ArmGateway", "library.json");
                if (!File.Exists(oldPath)) return;
                File.Copy(oldPath, _libraryPath, overwrite: false);
                _log.Info($"已从老位置迁移库：{oldPath} → {_libraryPath}");
            }
            catch (Exception ex)
            {
                _log.Warn($"迁移库失败：{ex.Message}");
            }
        }

        public static string GetDefaultLibraryPath()
        {
            return Path.Combine(ConfigStore.GetDataDir(), "library.json");
        }

        /// <summary>
        /// 加载库；失败或文件不存在时返回带内置品牌的默认库
        /// </summary>
        public ArmLibrary Load()
        {
            try
            {
                if (!File.Exists(_libraryPath))
                {
                    _log.Info($"库文件不存在，使用内置库：{_libraryPath}");
                    return BuildDefaultLibrary();
                }

                var json = File.ReadAllText(_libraryPath);
                var lib = JsonConvert.DeserializeObject<ArmLibrary>(json);
                if (lib == null || lib.Brands == null)
                {
                    _log.Warn("库文件解析为空，使用内置库");
                    return BuildDefaultLibrary();
                }

                lib.Brands ??= new();
                foreach (var b in lib.Brands)
                {
                    b.Commands ??= new();
                    foreach (var c in b.Commands)
                    {
                        c.Parameters ??= new();
                    }
                }

                // 如果库为空，注入内置品牌
                if (lib.Brands.Count == 0)
                {
                    foreach (var def in BuildDefaultLibrary().Brands)
                        lib.Brands.Add(def);
                }

                _log.Success($"已加载库：{_libraryPath}（{lib.Brands.Count} 个品牌）");
                return lib;
            }
            catch (Exception ex)
            {
                _log.Error($"加载库失败，使用内置库：{ex.Message}");
                return BuildDefaultLibrary();
            }
        }

        public bool Save(ArmLibrary library)
        {
            try
            {
                var json = JsonConvert.SerializeObject(library, Formatting.Indented);
                var tmp = _libraryPath + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(_libraryPath))
                    File.Replace(tmp, _libraryPath, null);
                else
                    File.Move(tmp, _libraryPath);
                _log.Success($"库已保存：{_libraryPath}");
                return true;
            }
            catch (Exception ex)
            {
                _log.Error($"保存库失败：{ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 把品牌定义导出为独立 JSON 文件（方便跨设备/团队共享）
        /// </summary>
        public bool ExportBrand(ArmBrand brand, string path)
        {
            try
            {
                var json = JsonConvert.SerializeObject(brand, Formatting.Indented);
                File.WriteAllText(path, json);
                return true;
            }
            catch (Exception ex)
            {
                _log.Error($"导出品牌失败：{ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 从 JSON 文件导入品牌
        /// </summary>
        public ArmBrand? ImportBrand(string path)
        {
            try
            {
                var json = File.ReadAllText(path);
                var brand = JsonConvert.DeserializeObject<ArmBrand>(json);
                if (brand == null) return null;
                brand.Id = Guid.NewGuid().ToString("N"); // 重新分配 ID 避免冲突
                brand.Commands ??= new();
                foreach (var c in brand.Commands) c.Parameters ??= new();
                return brand;
            }
            catch (Exception ex)
            {
                _log.Error($"导入品牌失败：{ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 内置品牌"HC-QC-RX"——来自东莞项目开发资料协议
        /// </summary>
        public static ArmLibrary BuildDefaultLibrary()
        {
            var lib = new ArmLibrary();
            lib.Brands.Add(BuildHcQcRxBrand());
            return lib;
        }

        public static ArmBrand BuildHcQcRxBrand()
        {
            var brand = new ArmBrand
            {
                Id = "hc-qc-rx",
                Name = "HC-QC-RX 系列",
                Description = "金泰现用机械臂（Modbus TCP + JSON 远程通讯双协议）",
                DefaultPort = 9760,
            };
            brand.SupportedProtocols.Add(ProtocolKind.ModbusTcp);
            brand.SupportedProtocols.Add(ProtocolKind.JsonRemote);

            // 1) 启动机械臂（FC06 写寄存器 0x4E23 = 1）
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "start",
                Name = "启动机械臂",
                Description = "FC06 写寄存器 0x4E23 = 1。需伺服上电才生效。收到回包即视为启动成功。",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 06 4E 23 00 01",
                WaitReplyMs = 1500,
                ExpectReplyPattern = "01 06 4E 23 00 01",
            });

            // 2) 急停（FC06 写寄存器 0x4E23 = 0，复位）
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "stop",
                Name = "急停",
                Description = "FC06 写寄存器 0x4E23 = 0。",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 06 4E 23 00 00",
                WaitReplyMs = 1500,
                ExpectReplyPattern = "01 06 4E 23 00 00",
            });

            // 3) 播放视频 N（参数化 N=160..175 → 线圈 0xA0..AF 完整字节）
            var playVideo = new ArmCommandTemplate
            {
                Id = "play-video",
                Name = "播放视频 N",
                Description = "FC05 写线圈 0xA0..AF = 1。N 取值 160..175（共 16 路，对应十六进制 A0..AF）。",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 05 00 {N:X2} FF 00",
                WaitReplyMs = 1000,
                ExpectReplyPattern = "01 05 00 {N:X2} FF 00",
                FollowUpStopMs = 3000,
                FollowUpPayloadTemplate = "00 00 00 00 00 06 01 05 00 {N:X2} 00 00",
            };
            playVideo.Parameters.Add(new ArmCommandParameter
            {
                Name = "N",
                Label = "视频号（十进制）",
                Type = "int",
                Min = 160,
                Max = 175,
                DefaultValue = "160",
                IntFormat = "X2",
                Description = "160=视频0 (A0)，175=视频15 (AF)"
            });
            brand.Commands.Add(playVideo);

            // 4) 停止视频 N（参数化 N）
            var stopVideo = new ArmCommandTemplate
            {
                Id = "stop-video",
                Name = "停止视频 N",
                Description = "FC05 写线圈 0xA0..AF = 0（手动恢复停止位）。",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 05 00 {N:X2} 00 00",
                WaitReplyMs = 1000,
                ExpectReplyPattern = "01 05 00 {N:X2} 00 00",
            };
            stopVideo.Parameters.Add(new ArmCommandParameter
            {
                Name = "N",
                Label = "视频号（十进制）",
                Type = "int",
                Min = 160,
                Max = 175,
                DefaultValue = "160",
                IntFormat = "X2",
                Description = "160..175"
            });
            brand.Commands.Add(stopVideo);

            // 5) 启动机械臂（Modbus RTU 串口版，带 CRC）
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "start-rtu",
                Name = "启动机械臂（RTU 串口）",
                Description = "Modbus RTU 帧，PDU 同 TCP，末尾带 CRC-16。",
                Protocol = ProtocolKind.ModbusRtu,
                PayloadTemplate = "01 06 4E 23 00 01",
                WaitReplyMs = 1500,
                ExpectReplyPattern = "01 06 4E 23 00 01",
            });

            // 6) 查询版本
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "query-version",
                Name = "查询版本",
                Description = "JSON 远程通讯，回应 queryEcho 携带版本串。",
                Protocol = ProtocolKind.JsonRemote,
                PayloadTemplate = "{\"cmdType\":\"query\",\"dsID\":\"MCRemoteMonitor\",\"queryAddr\":[\"version\"]}",
                WaitReplyMs = 2000,
                ExpectReplyPattern = "queryEcho",
            });

            return brand;
        }
    }
}
