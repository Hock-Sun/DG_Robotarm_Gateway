using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ArmGateway.Models;
using ArmGateway.Models.ArmLibrary;
using ArmGateway.Services.Protocols;

namespace ArmGateway.Services
{
    /// <summary>
    /// 动作执行器（v1.3）：
    ///   - 机械臂步骤序列（按序串行执行）+ 预估运动到位延时（ArmMoveDurationMs）
    ///   - 多外设联动扇出（条屏1/2/3、沙盘PLC、机械臂播放屏等）：
    ///       * WithArmStart / CustomDelay：伴随机械臂启动/自定义延时并发发送
    ///       * AfterArmComplete：机械臂全部步骤完成并到位后再延时发送
    ///   - 占位符渲染：从 ArmSteps[0] 取参数值替换联动指令中的 {Name}
    ///   - 机械臂开机预热检测与警告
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

            var arm = _arms.GetById(action.ArmId);
            if (arm != null && arm.Config.IsWarmingUp)
            {
                _log.Warn($"[{arm.Name}] 警告：机械臂尚处于开机预热中（剩余 {arm.Config.WarmUpRemainingSeconds} 秒），动作可能无法正常响应！");
            }

            // 整合当前所有联动指令（兼容老 VideoCommand）
            var allLinks = new List<DeviceLinkCommand>(action.LinkedCommands);
            if (action.VideoCommand != null && allLinks.All(l => l.Name != action.VideoCommand.Name))
            {
                allLinks.Insert(0, new DeviceLinkCommand
                {
                    Name = action.VideoCommand.Name,
                    DeviceCategory = "播放端",
                    Transport = action.VideoCommand.Transport,
                    TargetIp = action.VideoCommand.TargetIp,
                    TargetPort = action.VideoCommand.TargetPort,
                    DataFormat = action.VideoCommand.DataFormat,
                    Payload = action.VideoCommand.Payload,
                    Timing = LinkTriggerTiming.WithArmStart,
                    DelayMs = action.VideoCommand.DelayBeforeMs,
                    DelayAfterMs = action.VideoCommand.DelayAfterMs,
                    CloseAfterSend = action.VideoCommand.CloseAfterSend,
                    TcpConnectTimeoutMs = action.VideoCommand.TcpConnectTimeoutMs
                });
            }

            var startTasks = new List<Task>();
            var cancelLinksCts = CancellationTokenSource.CreateLinkedTokenSource(ct);

            // 1) 启动"伴随机械臂开始 / 自定义延时"的外设联动任务
            var withStartLinks = allLinks.Where(l => l.Timing == LinkTriggerTiming.WithArmStart || l.Timing == LinkTriggerTiming.CustomDelay).ToList();
            foreach (var link in withStartLinks)
            {
                startTasks.Add(Task.Run(() => ExecuteDeviceLinkAsync(link, action.ArmSteps, cancelLinksCts.Token), cancelLinksCts.Token));
            }

            // 2) 串行执行机械臂步骤序列
            bool armSuccess = true;
            bool abortRequested = false;

            for (int i = 0; i < action.ArmSteps.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var step = action.ArmSteps[i];
                var stepOk = await ExecuteArmStepAsync(arm, action.Name, i + 1, step, ct).ConfigureAwait(false);
                if (!stepOk)
                {
                    armSuccess = false;
                    switch (step.OnStepFailed)
                    {
                        case StepFailPolicy.Abort:
                            _log.Warn($"动作 [{action.Name}]：第 {i + 1} 步失败且策略=Abort，中止动作");
                            abortRequested = true;
                            cancelLinksCts.Cancel();
                            break;
                        case StepFailPolicy.SkipVideo:
                            _log.Warn($"动作 [{action.Name}]：第 {i + 1} 步失败且策略=SkipVideo，放弃后续联动");
                            cancelLinksCts.Cancel();
                            break;
                        case StepFailPolicy.Continue:
                        default:
                            break;
                    }
                    if (abortRequested) break;
                }
            }

            if (abortRequested)
            {
                _log.Info($"═══ 动作 [{action.Name}] 执行结束（因步骤失败已中止） ═══");
                return;
            }

            // 3) 机械臂步骤完成/到位延时等待
            if (armSuccess && action.ArmMoveDurationMs > 0)
            {
                _log.Info($"[{arm?.Name ?? "机械臂"}] 机械臂移动中，等待到位延时 {action.ArmMoveDurationMs}ms...");
                try
                {
                    await Task.Delay(action.ArmMoveDurationMs, ct).ConfigureAwait(false);
                    _log.Success($"[{arm?.Name ?? "机械臂"}] 机械臂已运动到位！");
                }
                catch (OperationCanceledException) { return; }
            }

            // 4) 触发"机械臂动作完成后"的外设联动任务（如：沙盘PLC灯光亮起、条屏画面切换）
            if (armSuccess && !cancelLinksCts.IsCancellationRequested)
            {
                var afterCompleteLinks = allLinks.Where(l => l.Timing == LinkTriggerTiming.AfterArmComplete).ToList();
                var afterTasks = new List<Task>();
                foreach (var link in afterCompleteLinks)
                {
                    afterTasks.Add(Task.Run(() => ExecuteDeviceLinkAsync(link, action.ArmSteps, cancelLinksCts.Token), cancelLinksCts.Token));
                }

                if (afterTasks.Count > 0)
                {
                    try { await Task.WhenAll(afterTasks).ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { _log.Warn($"[到位后外设联动] 执行异常：{ex.Message}"); }
                }
            }

            // 5) 等待伴随启动任务结束
            if (startTasks.Count > 0)
            {
                try { await Task.WhenAll(startTasks).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { _log.Warn($"[外设联动] 执行异常：{ex.Message}"); }
            }

            _log.Success($"═══ 动作 [{action.Name}] 全部执行完毕 ═══");
        }

        // ─────────────── 单步机械臂执行 ───────────────

        private async Task<bool> ExecuteArmStepAsync(ArmConnection? arm, string actionName, int stepIndex, ArmCommandStep step, CancellationToken ct)
        {
            if (arm == null)
            {
                _log.Error($"动作 [{actionName}]：找不到机械臂连接");
                return false;
            }
            if (step == null || string.IsNullOrEmpty(step.TemplateId))
            {
                _log.Warn($"动作 [{actionName}]：第 {stepIndex} 步未选择指令模板，跳过");
                return false;
            }

            // 前置延时
            if (step.DelayBeforeMs > 0)
            {
                _log.Info($"[{arm.Name}] 第 {stepIndex} 步：等待 {step.DelayBeforeMs}ms 后发送...");
                try { await Task.Delay(step.DelayBeforeMs, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { return false; }
            }

            // 模板渲染
            RenderedCommand? rendered;
            try
            {
                rendered = ResolveAndRender(arm, step);
            }
            catch (Exception ex)
            {
                _log.Error($"[{arm.Name}] 第 {stepIndex} 步渲染失败：{ex.Message}");
                return false;
            }

            if (rendered == null || string.IsNullOrWhiteSpace(rendered.RenderedPayload))
            {
                _log.Warn($"[{arm.Name}] 第 {stepIndex} 步渲染后为空，跳过");
                return false;
            }

            _log.Info($"[{arm.Name}] 第 {stepIndex} 步 → {rendered.ProtocolKind} | {rendered.RenderedPayload}");

            byte[] payload;
            try
            {
                var encoder = ProtocolEncoderFactory.Create(rendered.ProtocolKind);
                payload = encoder.Encode(rendered.RenderedPayload);
            }
            catch (Exception ex)
            {
                _log.Error($"[{arm.Name}] 第 {stepIndex} 步编码失败：{ex.Message}");
                return false;
            }

            var (ok, _) = await arm.SendAndWaitAsync(payload, rendered.WaitReplyMs, rendered.ExpectReplyPattern, ct).ConfigureAwait(false);
            if (!ok)
            {
                _log.Warn($"[{arm.Name}] 第 {stepIndex} 步未收到匹配回复");
            }
            else if (rendered.FollowUp != null && rendered.FollowUp.DelayMs >= 0)
            {
                if (rendered.FollowUp.DelayMs > 0)
                {
                    _log.Info($"[{arm.Name}] 第 {stepIndex} 步：等待 {rendered.FollowUp.DelayMs}ms 发送后续/恢复指令...");
                    try { await Task.Delay(rendered.FollowUp.DelayMs, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) { return ok; }
                }

                try
                {
                    var fuEncoder = ProtocolEncoderFactory.Create(rendered.FollowUp.ProtocolKind);
                    var fuBytes = fuEncoder.Encode(rendered.FollowUp.RenderedPayload);
                    _log.Info($"[{arm.Name}] 第 {stepIndex} 步后续 → {rendered.FollowUp.ProtocolKind} | {rendered.FollowUp.RenderedPayload}");
                    await arm.SendAndWaitAsync(fuBytes, 1000, null, ct).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _log.Warn($"[{arm.Name}] 第 {stepIndex} 步后续指令发送异常：{ex.Message}");
                }
            }
            return ok;
        }

        private RenderedCommand? ResolveAndRender(ArmConnection arm, ArmCommandStep step)
        {
            var lib = _libraryAccessor?.Invoke();
            if (lib == null) throw new InvalidOperationException("机械臂库未加载，无法解析模板");
            var brand = FindBrandForArm(lib, arm);
            if (brand == null) throw new InvalidOperationException($"机械臂 [{arm.Name}] 未关联品牌");
            var tpl = brand.Commands.FirstOrDefault(c => c.Id == step.TemplateId);
            if (tpl == null) throw new InvalidOperationException($"品牌 [{brand.Name}] 中找不到模板 ID={step.TemplateId}");

            EnsureParameterValues(step, tpl);

            var (main, errs) = TemplateRenderer.Render(tpl.PayloadTemplate, tpl.Parameters, step.ParameterValues);
            foreach (var e in errs) _log.Warn($"[{arm.Name}] 模板渲染：{e}");

            int waitMs = step.WaitReplyMs ?? tpl.WaitReplyMs;
            string expect = step.ExpectReplyPattern ?? tpl.ExpectReplyPattern;

            RenderedFollowUp? followUp = null;
            if (tpl.FollowUpStopMs >= 0)
            {
                string stopPayload;
                if (!string.IsNullOrEmpty(tpl.FollowUpPayloadTemplate))
                {
                    var (sp, e2) = TemplateRenderer.Render(tpl.FollowUpPayloadTemplate, tpl.Parameters, step.ParameterValues);
                    stopPayload = sp;
                    foreach (var e in e2) _log.Warn($"[{arm.Name}] 后续模板渲染：{e}");
                }
                else
                {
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
                WaitReplyMs = waitMs,
                ExpectReplyPattern = expect,
                FollowUp = followUp
            };
        }

        private static void EnsureParameterValues(ArmCommandStep step, ArmCommandTemplate tpl)
        {
            if (tpl.Parameters == null) return;
            var existing = new HashSet<string>(
                step.ParameterValues.Select(p => p.Name),
                StringComparer.OrdinalIgnoreCase);

            foreach (var p in tpl.Parameters)
            {
                if (!existing.Contains(p.Name))
                {
                    step.ParameterValues.Add(new ParameterValue { Name = p.Name, Value = p.DefaultValue });
                }
            }
        }

        private static ArmBrand? FindBrandForArm(ArmLibrary? lib, ArmConnection arm)
        {
            if (lib == null) return null;
            var armCfg = arm.Config;
            if (armCfg == null || string.IsNullOrEmpty(armCfg.BrandId)) return null;
            return lib.Brands.FirstOrDefault(b => b.Id == armCfg.BrandId);
        }

        // ─────────────── 外设联动执行 ───────────────

        private async Task ExecuteDeviceLinkAsync(DeviceLinkCommand link, IList<ArmCommandStep> armSteps, CancellationToken ct)
        {
            try
            {
                if (link.DelayMs > 0)
                {
                    _log.Info($"[联动:{link.DeviceCategory}] {link.Name}：等待 {link.DelayMs}ms 后发送...");
                    await Task.Delay(link.DelayMs, ct).ConfigureAwait(false);
                }

                // 占位符替换
                var renderedPayload = RenderLinkPayload(link.Payload, armSteps);
                var copy = new DeviceLinkCommand
                {
                    Name = link.Name,
                    DeviceCategory = link.DeviceCategory,
                    Transport = link.Transport,
                    TargetIp = link.TargetIp,
                    TargetPort = link.TargetPort,
                    DataFormat = link.DataFormat,
                    Payload = renderedPayload,
                    DelayMs = 0,
                    DelayAfterMs = link.DelayAfterMs,
                    CloseAfterSend = link.CloseAfterSend,
                    TcpConnectTimeoutMs = link.TcpConnectTimeoutMs,
                };

                var ok = await _dispatcher.SendAsync(copy, ct).ConfigureAwait(false);
                if (ok && copy.DelayAfterMs > 0)
                {
                    await Task.Delay(copy.DelayAfterMs, ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _log.Error($"[联动:{link.DeviceCategory}] {link.Name} 异常：{ex.Message}");
            }
        }

        private static readonly Regex PlaceholderRegex =
            new(@"\{(?<name>[A-Za-z_][A-Za-z0-9_]*)(?::(?<fmt>[^}]+))?\}", RegexOptions.Compiled);

        private string RenderLinkPayload(string payload, IList<ArmCommandStep> armSteps)
        {
            if (string.IsNullOrEmpty(payload) || armSteps.Count == 0) return payload;
            var firstStep = armSteps[0];
            if (firstStep.ParameterValues == null || firstStep.ParameterValues.Count == 0) return payload;

            var valueMap = firstStep.ParameterValues
                .Where(p => !string.IsNullOrEmpty(p.Name))
                .ToDictionary(p => p.Name, p => p.Value ?? string.Empty, StringComparer.OrdinalIgnoreCase);

            return PlaceholderRegex.Replace(payload, m =>
            {
                var name = m.Groups["name"].Value;
                return valueMap.TryGetValue(name, out var v) ? v : string.Empty;
            });
        }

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
