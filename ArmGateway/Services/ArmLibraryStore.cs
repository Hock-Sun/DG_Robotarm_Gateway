using System;
using System.IO;
using System.Linq;
using ArmGateway.Models.ArmLibrary;
using Newtonsoft.Json;

namespace ArmGateway.Services
{
    /// <summary>
    /// 机械臂库加载/保存（<EXE_DIR>/data/library.json，原子写）
    /// 首次启动或库版本升级时自动生成/更新内置品牌"HC-QC-RX"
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
        /// 加载库；如果文件不存在或品牌为空/过时则自动注入/更新内置品牌
        /// </summary>
        public ArmLibrary Load()
        {
            try
            {
                if (!File.Exists(_libraryPath))
                {
                    _log.Info($"库文件不存在，使用内置库：{_libraryPath}");
                    var defaultLib = BuildDefaultLibrary();
                    Save(defaultLib);
                    return defaultLib;
                }

                var json = File.ReadAllText(_libraryPath);
                var lib = JsonConvert.DeserializeObject<ArmLibrary>(json);
                if (lib == null || lib.Brands == null)
                {
                    _log.Warn("库文件解析为空，使用内置库");
                    var defaultLib = BuildDefaultLibrary();
                    Save(defaultLib);
                    return defaultLib;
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

                // 检查并自动升级 HC-QC-RX 品牌协议（如旧版 stop 为 4E 23 则升级为 4E 24 双发，更新视频 1-6）
                var hcBrand = lib.Brands.FirstOrDefault(b => b.Id == "hc-qc-rx");
                if (hcBrand == null)
                {
                    lib.Brands.Add(BuildHcQcRxBrand());
                    Save(lib);
                }
                else
                {
                    var stopCmd = hcBrand.Commands.FirstOrDefault(c => c.Id == "stop");
                    if (stopCmd == null || stopCmd.PayloadTemplate.Contains("4E 23", StringComparison.OrdinalIgnoreCase))
                    {
                        _log.Info("检测到 HC-QC-RX 协议库需要更新为最新厂家实测规范，正在同步最新模板...");
                        var newHc = BuildHcQcRxBrand();
                        var idx = lib.Brands.IndexOf(hcBrand);
                        lib.Brands[idx] = newHc;
                        Save(lib);
                    }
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

        public ArmBrand? ImportBrand(string path)
        {
            try
            {
                var json = File.ReadAllText(path);
                var brand = JsonConvert.DeserializeObject<ArmBrand>(json);
                if (brand == null) return null;
                brand.Id = Guid.NewGuid().ToString("N");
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

        public static ArmLibrary BuildDefaultLibrary()
        {
            var lib = new ArmLibrary();
            lib.Brands.Add(BuildHcQcRxBrand());
            return lib;
        }

        /// <summary>
        /// 金泰 HC-QC-RX 厂家协议（实测核对完全版）：
        ///   1) 启动：00 00 00 00 00 06 01 06 4E 23 00 01
        ///   2) 停止：00 00 00 00 00 06 01 06 4E 24 00 01（自动连发两遍）
        ///   3) 视频 1 (M10)：00 00 00 00 00 06 01 05 00 A0 FF 00（2 秒后恢复 00 A0 00 00）
        ///   4) 视频 2 (M11)：00 00 00 00 00 06 01 05 00 A1 FF 00（2 秒后恢复 00 A1 00 00）
        ///   5) 视频 3 (M12)：00 00 00 00 00 06 01 05 00 A2 FF 00（2 秒后恢复 00 A2 00 00）
        ///   6) 视频 4 (M13)：00 00 00 00 00 06 01 05 00 A3 FF 00（2 秒后恢复 00 A3 00 00）
        ///   7) 视频 5 (M14)：00 00 00 00 00 06 01 05 00 A4 FF 00（2 秒后恢复 00 A4 00 00）
        ///   8) 视频 6 (M15)：00 00 00 00 00 06 01 05 00 A5 FF 00（2 秒后恢复 00 A5 00 00）
        ///   9) 视频 N（参数化）：线圈 00 A0..AF，2 秒后自动恢复停止位
        /// </summary>
        public static ArmBrand BuildHcQcRxBrand()
        {
            var brand = new ArmBrand
            {
                Id = "hc-qc-rx",
                Name = "HC-QC-RX 系列",
                Description = "金泰机械臂（Modbus TCP长连接，实测最新协议标准）",
                DefaultPort = 9760,
            };
            brand.SupportedProtocols.Add(ProtocolKind.ModbusTcp);

            // 1) 启动机械臂（FC06 写寄存器 0x4E23 = 1）
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "start",
                Name = "启动机械臂",
                Description = "TCP发送: 00 00 00 00 00 06 01 06 4E 23 00 01 (需伺服上电生效)",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 06 4E 23 00 01",
                WaitReplyMs = 1500,
                ExpectReplyPattern = "01 06 4E 23 00 01",
            });

            // 2) 停止机械臂（FC06 写寄存器 0x4E24 = 1，厂家规定需连发两遍）
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "stop",
                Name = "停止机械臂（连发两遍）",
                Description = "TCP发送: 00 00 00 00 00 06 01 06 4E 24 00 01（50ms后自动连发第二遍）",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 06 4E 24 00 01",
                WaitReplyMs = 1000,
                ExpectReplyPattern = "01 06 4E 24 00 01",
                FollowUpStopMs = 50,
                FollowUpPayloadTemplate = "00 00 00 00 00 06 01 06 4E 24 00 01"
            });

            // 3) 视频 1 (M10)
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "video-1",
                Name = "播放视频 1 (M10)",
                Description = "FC05 写线圈 0x00A0 = FF00，2秒后自动恢复停止位 0x00A0 = 0000",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 05 00 A0 FF 00",
                WaitReplyMs = 1000,
                ExpectReplyPattern = "01 05 00 A0 FF 00",
                FollowUpStopMs = 2000,
                FollowUpPayloadTemplate = "00 00 00 00 00 06 01 05 00 A0 00 00"
            });

            // 4) 视频 2 (M11)
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "video-2",
                Name = "播放视频 2 (M11)",
                Description = "FC05 写线圈 0x00A1 = FF00，2秒后自动恢复停止位 0x00A1 = 0000",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 05 00 A1 FF 00",
                WaitReplyMs = 1000,
                ExpectReplyPattern = "01 05 00 A1 FF 00",
                FollowUpStopMs = 2000,
                FollowUpPayloadTemplate = "00 00 00 00 00 06 01 05 00 A1 00 00"
            });

            // 5) 视频 3 (M12)
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "video-3",
                Name = "播放视频 3 (M12)",
                Description = "FC05 写线圈 0x00A2 = FF00，2秒后自动恢复停止位 0x00A2 = 0000",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 05 00 A2 FF 00",
                WaitReplyMs = 1000,
                ExpectReplyPattern = "01 05 00 A2 FF 00",
                FollowUpStopMs = 2000,
                FollowUpPayloadTemplate = "00 00 00 00 00 06 01 05 00 A2 00 00"
            });

            // 6) 视频 4 (M13)
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "video-4",
                Name = "播放视频 4 (M13)",
                Description = "FC05 写线圈 0x00A3 = FF00，2秒后自动恢复停止位 0x00A3 = 0000",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 05 00 A3 FF 00",
                WaitReplyMs = 1000,
                ExpectReplyPattern = "01 05 00 A3 FF 00",
                FollowUpStopMs = 2000,
                FollowUpPayloadTemplate = "00 00 00 00 00 06 01 05 00 A3 00 00"
            });

            // 7) 视频 5 (M14)
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "video-5",
                Name = "播放视频 5 (M14)",
                Description = "FC05 写线圈 0x00A4 = FF00，2秒后自动恢复停止位 0x00A4 = 0000",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 05 00 A4 FF 00",
                WaitReplyMs = 1000,
                ExpectReplyPattern = "01 05 00 A4 FF 00",
                FollowUpStopMs = 2000,
                FollowUpPayloadTemplate = "00 00 00 00 00 06 01 05 00 A4 00 00"
            });

            // 8) 视频 6 (M15)
            brand.Commands.Add(new ArmCommandTemplate
            {
                Id = "video-6",
                Name = "播放视频 6 (M15)",
                Description = "FC05 写线圈 0x00A5 = FF00，2秒后自动恢复停止位 0x00A5 = 0000",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 05 00 A5 FF 00",
                WaitReplyMs = 1000,
                ExpectReplyPattern = "01 05 00 A5 FF 00",
                FollowUpStopMs = 2000,
                FollowUpPayloadTemplate = "00 00 00 00 00 06 01 05 00 A5 00 00"
            });

            // 9) 通用参数化播放视频 N（N=160..175 对应 A0..AF）
            var playVideo = new ArmCommandTemplate
            {
                Id = "play-video",
                Name = "播放视频 N（通用参数）",
                Description = "FC05 写线圈 0xA0..AF = 1。N=160 对应视频1(A0)，N=165 对应视频6(A5)。",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 05 00 {N:X2} FF 00",
                WaitReplyMs = 1000,
                ExpectReplyPattern = "01 05 00 {N:X2} FF 00",
                FollowUpStopMs = -1
            };
            playVideo.Parameters.Add(new ArmCommandParameter
            {
                Name = "N",
                Label = "线圈值（十进制）",
                Type = "int",
                Min = 160,
                Max = 175,
                DefaultValue = "160",
                IntFormat = "X2",
                Description = "160=视频1 (A0)，161=视频2 (A1)，165=视频6 (A5)"
            });
            brand.Commands.Add(playVideo);

            // 10) 停止视频 N（手动恢复停止位）
            var stopVideo = new ArmCommandTemplate
            {
                Id = "stop-video",
                Name = "停止视频 N（手动恢复停止位）",
                Description = "FC05 写线圈 0xA0..AF = 0000（手动恢复停止位）。",
                Protocol = ProtocolKind.ModbusTcp,
                PayloadTemplate = "00 00 00 00 00 06 01 05 00 {N:X2} 00 00",
                WaitReplyMs = 1000,
                ExpectReplyPattern = "01 05 00 {N:X2} 00 00",
            };
            stopVideo.Parameters.Add(new ArmCommandParameter
            {
                Name = "N",
                Label = "线圈值（十进制）",
                Type = "int",
                Min = 160,
                Max = 175,
                DefaultValue = "160",
                IntFormat = "X2",
                Description = "160=视频1 (A0)，165=视频6 (A5)"
            });
            brand.Commands.Add(stopVideo);

            return brand;
        }
    }
}
