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
    /// 动作执行器（v1.2）：
    ///   1) 视频联动指令（如有）以 Task 并行启动（与 ArmSteps[0] 并行）
    ///   2) 按序串行执行 ArmSteps：每步走模板渲染 + 协议编码 + SendAndWait
    ///   3) 等待视频联动 Task 结束
    /// 视频联动 Payload 支持 {Name} 占位符，从 ArmSteps[0] 取同名参数值替换。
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

            // 1) 视频联动并行启动（仅当 arm 已连接 + VideoCommand 有意义时）
            Task? videoTask = null;
            if (action.VideoCommand != null && arm != null)
            {
                videoTask = Task.Run(() => ExecuteVideoAsync(action.VideoCommand, action.ArmSteps, ct), ct);
            }
            else if (action.VideoCommand != null)
            {
                _log.Warn($"动作 [{action.Name}]：机械臂未连接，跳过视频联动");
            }

            // 2) 串行执行 ArmSteps
            bool videoAborted = false;
            for (int i = 0; i < action.ArmSteps.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var step = action.ArmSteps[i];
                var stepOk = await ExecuteArmStepAsync(arm, action.Name, i + 1, step, ct).ConfigureAwait(false);
                if (!stepOk)
                {
                    switch (step.OnStepFailed)
                    {
                        case StepFailPolicy.Abort:
                            _log.Warn($"动作 [{action.Name}]：第 {i + 1} 步失败且策略=Abort，中止整动作");
                            if (videoTask != null && !videoTask.IsCompleted) videoAborted = true;
                            _log.Info($"═══ 动作 [{action.Name}] 执行结束（中止） ═══");
                            return;
                        case StepFailPolicy.SkipVideo:
                            _log.Warn($"动作 [{action.Name}]：第 {i + 1} 步失败且策略=SkipVideo，跳过视频联动");
                            videoAborted = true;
                            break;
                        case StepFailPolicy.Continue:
                        default:
                            // 仅 log，继续
                            break;
                    }
                }
            }

            // 3) 等待视频联动结束
            if (videoTask != null)
            {
                if (videoAborted)
                {
                    try { videoTask.Wait(TimeSpan.FromSeconds(2)); } catch { /* swallow */ }
                }
                else
                {
                    try { await videoTask.ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { _log.Warn($"[视频联动] 异常：{ex.Message}"); }
                }
            }

            _log.Success($"═══ 动作 [{action.Name}] 执行结束 ═══");
        }

        // ─────────────── 单步执行 ───────────────

        private async Task<bool> ExecuteArmStepAsync(ArmConnection? arm, string actionName, int stepIndex, ArmCommandStep step, CancellationToken ct)
        {
            if (arm == null)
            {
                _log.Error($"动作 [{actionName}]：找不到机械臂");
                return false;
            }
            if (step == null || string.IsNullOrEmpty(step.TemplateId))
            {
                _log.Warn($"动作 [{actionName}]：第 {stepIndex} 步未选模板，跳过");
                return false;
            }

            // 前置延时
            if (step.DelayBeforeMs > 0)
            {
                _log.Info($"[{arm.Name}] 第 {stepIndex} 步：等待 {step.DelayBeforeMs}ms 后发送...");
                try { await Task.Delay(step.DelayBeforeMs, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { return false; }
            }

            // 渲染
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

            // 自动补齐缺失的 ParameterValue（用模板默认值）
            EnsureParameterValues(step, tpl);

            var (main, errs) = TemplateRenderer.Render(tpl.PayloadTemplate, tpl.Parameters, step.ParameterValues);
            foreach (var e in errs) _log.Warn($"[{arm.Name}] 模板渲染：{e}");

            // 覆盖模板默认（若 step 显式设置）
            int waitMs = step.WaitReplyMs ?? tpl.WaitReplyMs;
            string expect = step.ExpectReplyPattern ?? tpl.ExpectReplyPattern;

            // 处理模板内置 FollowUp（保留兼容：UI 不再使用，但老库可能有）
            RenderedFollowUp? followUp = null;
            if (tpl.FollowUpStopMs > 0)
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
                _log.Warn($"[{arm.Name}] 模板 [{tpl.Name}] 使用了已弃用的 FollowUpStopMs；建议在 ActionsView 用多步替换（play-video + 3s 后 stop-video）");
            }

            return new RenderedCommand
            {
                ProtocolKind = tpl.Protocol,
                RenderedPayload = main,
                WaitReplyMs = waitMs,
                ExpectReplyPattern = expect,
                FollowUp = followUp,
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

        // ─────────────── 视频联动 ───────────────

        private async Task ExecuteVideoAsync(VideoPlayerCommand video, IList<ArmCommandStep> armSteps, CancellationToken ct)
        {
            try
            {
                if (video.DelayBeforeMs > 0)
                {
                    _log.Info($"[视频联动] 等待 {video.DelayBeforeMs}ms 后发送...");
                    await Task.Delay(video.DelayBeforeMs, ct).ConfigureAwait(false);
                }

                // 渲染占位符：从 ArmSteps[0] 取参数
                var renderedPayload = RenderVideoPayload(video.Payload, armSteps);
                var copy = new VideoPlayerCommand
                {
                    Name = video.Name,
                    Transport = video.Transport,
                    TargetIp = video.TargetIp,
                    TargetPort = video.TargetPort,
                    DataFormat = video.DataFormat,
                    Payload = renderedPayload,
                    DelayBeforeMs = 0, // 已执行过
                    DelayAfterMs = video.DelayAfterMs,
                    CloseAfterSend = video.CloseAfterSend,
                    TcpConnectTimeoutMs = video.TcpConnectTimeoutMs,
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
                _log.Error($"[视频联动] 异常：{ex.Message}");
            }
        }

        private static readonly Regex VideoPlaceholderRegex =
            new(@"\{(?<name>[A-Za-z_][A-Za-z0-9_]*)(?::(?<fmt>[^}]+))?\}", RegexOptions.Compiled);

        private string RenderVideoPayload(string payload, IList<ArmCommandStep> armSteps)
        {
            if (string.IsNullOrEmpty(payload) || armSteps.Count == 0) return payload;
            var firstStep = armSteps[0];
            if (firstStep.ParameterValues == null || firstStep.ParameterValues.Count == 0) return payload;

            var valueMap = firstStep.ParameterValues
                .Where(p => !string.IsNullOrEmpty(p.Name))
                .ToDictionary(p => p.Name, p => p.Value ?? string.Empty, StringComparer.OrdinalIgnoreCase);

            return VideoPlaceholderRegex.Replace(payload, m =>
            {
                var name = m.Groups["name"].Value;
                return valueMap.TryGetValue(name, out var v) ? v : string.Empty;
            });
        }

        // ─────────────── 内部类型 ───────────────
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
