using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ArmGateway.Models;
using ArmGateway.Models.ArmLibrary;
using ArmGateway.Services.Protocols;

namespace ArmGateway.Services
{
    /// <summary>
    /// 动作执行器：
    ///   1) 找到对应机械臂连接 → 发送 ArmCommand（按 Format 或 TemplateId 编码）→ 等待回复
    ///   2) 顺序遍历 SyncedCommands → DelayBefore → 发送 → DelayAfter
    /// 全程记录日志
    /// </summary>
    public class ActionExecutor
    {
        private readonly LogService _log;
        private readonly ArmConnectionManager _arms;
        private readonly CommandDispatcher _dispatcher;
        private readonly Func<ArmLibrary>? _libraryAccessor;

        public ActionExecutor(LogService log, ArmConnectionManager arms, CommandDispatcher dispatcher, Func<ArmLibrary>? libraryAccessor = null)
        {
            _log = log;
            _arms = arms;
            _dispatcher = dispatcher;
            _libraryAccessor = libraryAccessor;
        }

        public async Task ExecuteAsync(ActionConfig action, CancellationToken ct = default)
        {
            if (action == null) return;

            _log.Info($"═══ 执行动作 [{action.Name}] ═══");

            // 1) 机械臂指令
            var arm = _arms.GetById(action.ArmId);
            if (arm == null)
            {
                _log.Error($"动作 [{action.Name}]：找不到机械臂 {action.ArmId}");
            }
            else
            {
                await ExecuteArmCommandAsync(arm, action.ArmCommand, ct).ConfigureAwait(false);
            }

            // 2) 联动指令（按顺序串行）
            if (action.SyncedCommands != null)
            {
                for (int i = 0; i < action.SyncedCommands.Count; i++)
                {
                    var sc = action.SyncedCommands[i];
                    _log.Info($"[动作 {action.Name}] 联动指令 {i + 1}/{action.SyncedCommands.Count}：{sc.Name}");

                    if (sc.DelayBeforeMs > 0)
                    {
                        _log.Info($"  等待 {sc.DelayBeforeMs}ms 后发送...");
                        try { await Task.Delay(sc.DelayBeforeMs, ct).ConfigureAwait(false); }
                        catch (OperationCanceledException) { break; }
                    }

                    await _dispatcher.SendAsync(sc, ct).ConfigureAwait(false);

                    if (sc.DelayAfterMs > 0)
                    {
                        _log.Info($"  发送后等待 {sc.DelayAfterMs}ms");
                        try { await Task.Delay(sc.DelayAfterMs, ct).ConfigureAwait(false); }
                        catch (OperationCanceledException) { break; }
                    }
                }
            }

            _log.Success($"═══ 动作 [{action.Name}] 执行结束 ═══");
        }

        private async Task ExecuteArmCommandAsync(ArmConnection arm, ArmCommand cmd, CancellationToken ct)
        {
            if (cmd == null)
            {
                _log.Warn($"[{arm.Name}] 机械臂指令为空，跳过");
                return;
            }

            // 1) 渲染：按 TemplateId 在库中找模板 → 用参数值渲染；否则用原始 Payload
            RenderedCommand rendered;
            try
            {
                rendered = ResolveAndRender(cmd, arm);
            }
            catch (Exception ex)
            {
                _log.Error($"[{arm.Name}] 命令解析失败：{ex.Message}");
                return;
            }

            if (rendered == null || string.IsNullOrWhiteSpace(rendered.RenderedPayload))
            {
                _log.Warn($"[{arm.Name}] 机械臂指令渲染后为空，跳过");
                return;
            }

            _log.Info($"[{arm.Name}] → {rendered.ProtocolKind} | {rendered.RenderedPayload}");

            byte[] payload;
            try
            {
                var encoder = ProtocolEncoderFactory.Create(rendered.ProtocolKind);
                payload = encoder.Encode(rendered.RenderedPayload);
            }
            catch (Exception ex)
            {
                _log.Error($"[{arm.Name}] 命令编码失败：{ex.Message}");
                return;
            }

            await arm.SendAndWaitAsync(payload, rendered.WaitReplyMs, rendered.ExpectReplyPattern, ct).ConfigureAwait(false);

            // 后续动作（停止位等）
            if (rendered.FollowUp != null)
            {
                try
                {
                    if (rendered.FollowUp.DelayMs > 0)
                    {
                        _log.Info($"  等待 {rendered.FollowUp.DelayMs}ms 后发送后续动作...");
                        await Task.Delay(rendered.FollowUp.DelayMs, ct).ConfigureAwait(false);
                    }
                    var followUpEncoder = ProtocolEncoderFactory.Create(rendered.FollowUp.ProtocolKind);
                    var followUpBytes = followUpEncoder.Encode(rendered.FollowUp.RenderedPayload);
                    _log.Info($"[{arm.Name}] 后续 → {rendered.FollowUp.RenderedPayload}");
                    await arm.SendAndWaitAsync(followUpBytes, 0, string.Empty, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    _log.Error($"[{arm.Name}] 后续动作失败：{ex.Message}");
                }
            }
        }

        private RenderedCommand ResolveAndRender(ArmCommand cmd, ArmConnection arm)
        {
            // 模板模式
            if (!string.IsNullOrEmpty(cmd.TemplateId) && _libraryAccessor != null)
            {
                var lib = _libraryAccessor();
                var brand = FindBrandForArm(lib, arm);
                var tpl = brand?.Commands.FirstOrDefault(c => c.Id == cmd.TemplateId);
                if (tpl == null)
                {
                    throw new InvalidOperationException($"机械臂 [{arm.Name}] 所属品牌中找不到模板 ID={cmd.TemplateId}");
                }

                var (main, errs) = TemplateRenderer.Render(tpl.PayloadTemplate, tpl.Parameters, cmd.ParameterValues);
                foreach (var e in errs) _log.Warn($"[{arm.Name}] 模板渲染：{e}");

                RenderedFollowUp? followUp = null;
                if (tpl.FollowUpStopMs > 0)
                {
                    string stopPayload;
                    if (!string.IsNullOrEmpty(tpl.FollowUpPayloadTemplate))
                    {
                        var (sp, e2) = TemplateRenderer.Render(tpl.FollowUpPayloadTemplate, tpl.Parameters, cmd.ParameterValues);
                        stopPayload = sp;
                        foreach (var e in e2) _log.Warn($"[{arm.Name}] 后续模板渲染：{e}");
                    }
                    else
                    {
                        // 默认用 ON→OFF 替换：把模板里所有 "FF 00" 替换为 "00 00"
                        stopPayload = main.Replace("FF 00", "00 00");
                    }
                    followUp = new RenderedFollowUp
                    {
                        ProtocolKind = tpl.Protocol,
                        RenderedPayload = stopPayload,
                        DelayMs = tpl.FollowUpStopMs,
                    };
                }

                return new RenderedCommand
                {
                    ProtocolKind = tpl.Protocol,
                    RenderedPayload = main,
                    WaitReplyMs = tpl.WaitReplyMs,
                    ExpectReplyPattern = tpl.ExpectReplyPattern,
                    FollowUp = followUp,
                };
            }

            // 原始模式
            return new RenderedCommand
            {
                ProtocolKind = cmd.Format switch
                {
                    ArmCommandFormat.Json => ProtocolKind.JsonRemote,
                    ArmCommandFormat.ModbusTcp => ProtocolKind.ModbusTcp,
                    ArmCommandFormat.ModbusRtu => ProtocolKind.ModbusRtu,
                    _ => ProtocolKind.JsonRemote,
                },
                RenderedPayload = cmd.Payload ?? string.Empty,
                WaitReplyMs = cmd.WaitReplyMs,
                ExpectReplyPattern = cmd.ExpectReplyPattern,
            };
        }

        private static ArmBrand? FindBrandForArm(ArmLibrary? lib, ArmConnection arm)
        {
            if (lib == null) return null;
            var armCfg = arm.Config;
            if (armCfg == null || string.IsNullOrEmpty(armCfg.BrandId)) return null;
            return lib.Brands.FirstOrDefault(b => b.Id == armCfg.BrandId);
        }

        // ===== 内部类型 =====
        private class RenderedCommand
        {
            public ProtocolKind ProtocolKind { get; set; }
            public string RenderedPayload { get; set; } = string.Empty;
            public int WaitReplyMs { get; set; }
            public string ExpectReplyPattern { get; set; } = string.Empty;
            public RenderedFollowUp? FollowUp { get; set; }
        }

        private class RenderedFollowUp
        {
            public ProtocolKind ProtocolKind { get; set; }
            public string RenderedPayload { get; set; } = string.Empty;
            public int DelayMs { get; set; }
        }
    }
}