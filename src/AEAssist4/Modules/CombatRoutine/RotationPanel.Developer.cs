using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.CombatRoutine;

// RotationPanel 的开发者调试面分段：展示 ACR 加载清单、热重载控制、运行期状态与详细诊断树。
internal sealed partial class RotationPanel
{
    private CombatLogToolsLauncher? _logToolsLauncher;
    private Action? _drawDevPackCombatLogsButton;
    private string? _combatLogActionStatus;
    // ════════════════════════════════════════════════════════════
    //  开发者面：调试与诊断
    // ════════════════════════════════════════════════════════════

    /// <summary>绘制开发者面：实时诊断卡片、ACR 信息、重载、运行状态、详细诊断面板。</summary>
    public void DrawDeveloper(CombatRoutineSnapshot combatSnapshot)
    {
        var snapshot = _rotationManager.Snapshot;

        DrawWhyNotCastingCard(combatSnapshot, snapshot);
        UiLayout.Spacer();

        // ── ACR 信息与重载 ──
        var reloadRequested = false;
        if (SettingSearch.Seeking && SettingSearch.IsTarget("combat.reload_acr"))
            ImGui.SetNextItemOpen(true);
        UiLayout.TreeNode(App.Loc("combat.dev_acr_info"), () => // ACR 信息
        {
            UiText.Label(App.Loc("combat.acr_root", snapshot.AcrRootDirectory)); // ACR 目录：{0}
            if (!string.IsNullOrWhiteSpace(snapshot.BundledAcrRootDirectory))
                UiText.Disabled(App.Loc("combat.acr_bundled_root", snapshot.BundledAcrRootDirectory)); // 内置 ACR 目录：{0}
            UiText.Label(App.Loc("combat.acr_loaded", snapshot.LoadedFolderCount, snapshot.LoadedRotationCount)); // 已加载文件夹：{0}，入口：{1}
            UiText.Label(App.Loc("combat.current_rotation", snapshot.CurrentRotation?.DisplayName ?? App.Loc("combat.none"))); // 当前 ACR：{0}
            if (snapshot.CurrentRotation != null)
            {
                var current = snapshot.CurrentRotation;
                UiText.Label(App.Loc("combat.current_rotation_detail", current.FolderName, current.Kind, current.MinLevel, current.MaxLevel)); // 当前 ACR 详情
            }

            if (snapshot.LoadedRotations.Count > 0)
            {
                UiLayout.Spacer();
                UiText.Label(App.Loc("combat.acr_entries")); // 已加载 ACR：
                foreach (var rotation in snapshot.LoadedRotations)
                {
                    var sourceTag = rotation.IsBundled
                        ? App.Loc("combat.acr_source_bundled")  // 内置
                        : App.Loc("combat.acr_source_external"); // 外部
                    UiText.Bullet($"[{sourceTag}] {rotation.FolderName}: {rotation.DisplayName} [{rotation.Kind}] Lv.{rotation.MinLevel}-{rotation.MaxLevel}");
                }
            }

            var records = snapshot.Records;
            var failedCount = 0;
            for (var i = 0; i < records.Count; i++)
            {
                if (records[i].State == RotationLoadState.Failed)
                    failedCount++;
            }
            if (failedCount > 0)
            {
                UiLayout.Spacer();
                UiText.Label(App.Loc("combat.dev_acr_failed", failedCount)); // 加载失败的 ACR（{0}）：
                for (var i = 0; i < records.Count; i++)
                {
                    var record = records[i];
                    if (record.State == RotationLoadState.Failed)
                        UiText.Bullet($"{record.FolderName} [{record.Reason}]: {record.Message}");
                }
            }

            UiLayout.Spacer();

            // 重载按钮
            if (ScaledButton.Draw(App.Loc("combat.reload_all_acr"))) // 重载全部 ACR
            {
                _rotationManager.ReloadAll();
                reloadRequested = true;
            }

            UiLayout.SameLine(() =>
            {
                if (ScaledButton.Draw(App.Loc("combat.reload_acr"))) // 重载指定 ACR
                {
                    _rotationManager.Reload(_reloadFolderName);
                    reloadRequested = true;
                }
                SettingSearch.MarkLastItem("combat.reload_acr");
            });

            UiLayout.SameLine(DrawReloadFolderInput);
        });
        if (reloadRequested)
            return;

        // ── 运行状态 ──
        UiLayout.TreeNode(App.Loc("combat.dev_runtime_state"), () => // 运行状态
        {
            UiText.Label(App.Loc("combat.state", $"epoch {combatSnapshot.Epoch}")); // 状态：{0}
            UiText.Label(App.Loc("combat.runtime_flags", combatSnapshot.IsEnabled, combatSnapshot.IsPaused, combatSnapshot.IsStopped)); // 运行标记
            UiText.Label(App.Loc("combat.plan_state", combatSnapshot.PlanState)); // 当前计划：{0}
            var attempts = combatSnapshot.Attempts;
            UiText.Label(App.Loc("combat.current_action", attempts.Count == 0 ? 0u : attempts[^1].ActualId)); // 当前动作：{0}
            UiText.Label(App.Loc("combat.current_action_detail", combatSnapshot.Window.CanSubmitGcd, combatSnapshot.Window.CanSubmitOgcd)); // 当前动作详情
            UiText.Label(App.Loc("combat.queue_counts", attempts.Count, combatSnapshot.Window.RemainingWeaveCapacity, combatSnapshot.Window.SubmittedReservations)); // 队列计数

            UiLayout.Spacer();
            if (ScaledButton.Draw(App.Loc("combat.enqueue_sprint"))) // 测试插入冲刺
                _combatRoutine.RequestSprint();
        });

        // ── 诊断面板 ──
        DrawDiagnostics(snapshot.CurrentRotation?.Ui, combatSnapshot);
    }

    private void DrawDiagnostics(IRotationUiSession? ui, CombatRoutineSnapshot snapshot)
    {
        var expanded = _configuration.CombatRoutine.AuthoringDiagnosticsExpanded;
        ConfigCheckbox.Draw(App.Loc("combat.authoring_diagnostics_enabled"), expanded, value => // 显示开发诊断
        {
            expanded = value;
            _configuration.CombatRoutine.AuthoringDiagnosticsExpanded = value;
            SaveConfiguration();
        });
        SettingSearch.MarkLastItem("combat.authoring_diagnostics_enabled");

        UiLayout.SameLine();
        ConfigCheckbox.Draw(App.Loc("combat.verbose_log"), _configuration.CombatRoutine.VerboseLog, value => // 详细日志（含 Debug 级）
        {
            _configuration.CombatRoutine.VerboseLog = value;
            SaveConfiguration();
            if (value)
                CoreLogger.SetMinimumLevel(LogLevel.Debug);
            else
                CoreLogger.ResetMinimumLevel();
            CoreLogger.Info($"ACR verbose log: {(value ? "on" : "off")}");
        });
        SettingSearch.MarkLastItem("combat.verbose_log");

        DrawCombatLogToolsRow();

        if (!expanded)
            return;

        // TreeNode 标题必须是固定字符串：ImGui 按标题文本做 ID，标题里塞动态数据会让折叠状态每帧丢失。

        // ── 身份 ──
        if (ui is not null)
        {
            UiLayout.TreeNode(App.Loc("combat.diag_identity_section"), () => // 身份
            {
                UiText.Label(App.Loc("combat.diag_identity_rotation", ui.Owner.Rotation)); // 循环：{0}
                UiText.Label(App.Loc("combat.diag_identity_session", ui.SessionKey)); // 会话：{0}
                UiText.Label(App.Loc("combat.diag_identity_pub_rev", ui.Snapshot.Controls.PublicationVersion)); // 发布版本：{0}
            });
        }

        // ── 帧发布 ──
        var publish = snapshot.PublishDiagnostics;
        UiLayout.TreeNode(App.Loc("combat.diag_frames_section"), () => // 帧发布
        {
            UiText.Label(App.Loc("combat.diag_frames_published", publish.PublishedFrames)); // 已发布：{0}
            UiText.Label(App.Loc("combat.diag_frames_skipped", publish.SkippedFrames)); // 已跳过：{0}
            if (publish.SkippedFrames > 0)
            {
                using (UiLayout.Indent())
                {
                    UiText.Label(App.Loc("combat.diag_frames_no_player", publish.SkippedNoPlayer)); // 无本地玩家：{0}
                    UiText.Label(App.Loc("combat.diag_frames_source_fault", publish.SkippedSourceFault)); // 数据源异常：{0}
                    UiText.Label(App.Loc("combat.diag_frames_capacity_overflow", publish.SkippedCapacityOverflow)); // 容量溢出：{0}
                    UiText.Label(App.Loc("combat.diag_frames_sampler_fault", publish.SkippedActionSamplerFault)); // 动作采样异常：{0}
                    UiText.Label(App.Loc("combat.diag_frames_generation_skew", publish.SkippedGenerationSkew)); // 代次偏移：{0}
                }
            }

            // 量谱那两路**不是跳帧**（帧照发），所以画在跳过计数外面：丢分区是"这一帧量谱缺失"，
            // 离谱读数是"这个值越界了但照原样带出去了"。
            UiText.Label(App.Loc("combat.diag_frames_gauge_dropped", publish.DroppedInvalidGauge, publish.GaugeDrop)); // 量谱丢弃：{0}（{1}）
            UiText.Label(App.Loc("combat.diag_frames_gauge_anomalies", publish.GaugeAnomalies, publish.GaugeAnomaly, publish.GaugeAnomalyValue)); // 量谱异常：{0}（{1}={2}）
        });

        // ── 执行窗口 ──
        var window = snapshot.Window;
        UiLayout.TreeNode(App.Loc("combat.diag_window_section"), () => // 执行窗口
        {
            UiText.Label(App.Loc("combat.diag_window_gates", window.CanSubmitGcd, window.CanSubmitOgcd, window.ClosedForCycle)); // GCD/oGCD/关闸
            UiText.Label(App.Loc("combat.diag_window_weaves", window.ConfirmedWeaveCount, window.SubmittedWeaveReservations, window.AllowedWeaves, window.RemainingWeaveCapacity)); // 插槽计数
            UiText.Label(App.Loc("combat.diag_window_timing", window.GcdCycle, window.GcdRemainingMs, window.GcdDurationMs, window.AnimationLockRemainingMs)); // 周期/剩余/总长/动画锁
            UiText.Label(App.Loc("combat.diag_window_second_half", window.SecondHalfOpen)); // 后半窗开放
        });

        // ── 计划 ──
        UiLayout.TreeNode(App.Loc("combat.diag_plan_section"), () => // 计划
        {
            if (snapshot.Plan is { } plan)
            {
                UiText.Label(App.Loc("combat.diag_plan_key_state", plan.PlanKey, plan.State)); // 标识与状态
                UiText.Label(App.Loc("combat.diag_plan_step", plan.StepKey, plan.StepIndex, plan.RetryCount)); // 步骤与重试
                UiText.Label(App.Loc("combat.diag_plan_abort_cancel", plan.AbortReason, plan.CancellationReason)); // 中止与取消

                if (plan.History.Count > 0)
                {
                    UiLayout.Spacer();
                    UiText.Label(App.Loc("combat.diag_plan_history", plan.History.Count)); // 计划迁移（共 {0} 条）
                    foreach (var transition in plan.History)
                        UiText.Bullet(App.Loc("combat.diag_plan_transition_entry", transition.Sequence, transition.OccurredAtMs, transition.Kind, transition.StepKey, transition.RetryCount, transition.AbortReason, transition.CancellationReason)); // 计划迁移明细
                }
            }
            else
            {
                UiText.Label(App.Loc("combat.diag_plan_none", snapshot.PlanState)); // 状态：{0}（当前无激活计划）
            }
        });

        // ── 执行历史 ──
        UiLayout.TreeNode(App.Loc("combat.diag_attempts_section"), () => // 执行历史
        {
            UiText.Label(App.Loc("combat.diag_count", snapshot.Attempts.Count)); // 数量：{0}
            foreach (var attempt in snapshot.Attempts)
                UiText.Bullet(App.Loc("combat.diag_attempt_entry", attempt.Id.Epoch, attempt.Id.Sequence, attempt.ActionKey.Value, attempt.ActualId, attempt.State, attempt.GcdCycle, attempt.Source)); // 尝试记录明细
        });

        // ── 调度诊断 ──
        UiLayout.TreeNode(App.Loc("combat.diag_scheduler_section"), () => // 调度诊断
        {
            UiText.Label(App.Loc("combat.diag_count", snapshot.Diagnostics.Count)); // 数量：{0}
            foreach (var entry in snapshot.Diagnostics)
                UiText.Bullet(entry);
        });

        // ── 时间轴 ──
        var timelineStatus = _combatRoutine.TimelineStatus;
        var lang = CurrentUiLanguage;
        UiLayout.TreeNode(App.Loc("combat.diag_timeline_section"), () => // 时间轴
        {
            var activeLabel = timelineStatus.GetDisplayName(lang) ?? timelineStatus.ActiveName ?? App.Loc("combat.none");
            var outcomeLabel = TimelineUiLocalizer.LocalizeLoadOutcome(timelineStatus.LoadOutcome, App.Loc);
            var phaseLabel = timelineStatus.GetCurrentPhaseDisplayName(lang) ?? "-";
            var scriptLabel = TimelineUiLocalizer.LocalizeScriptState(timelineStatus.ScriptState, App.Loc);
            UiText.Label(App.Loc("combat.diag_timeline_active", activeLabel)); // 当前时间轴：{0}
            UiText.Label(App.Loc("combat.diag_timeline_file", timelineStatus.ActiveFilePath ?? "-")); // 文件路径：{0}
            UiText.Label(App.Loc("combat.diag_timeline_outcome", outcomeLabel)); // 加载结果：{0}
            if (!string.IsNullOrWhiteSpace(timelineStatus.LastDiagnostic))
            {
                var localizedDiag = TimelineUiLocalizer.LocalizeTimelineDiagnostic(timelineStatus.LastDiagnostic, App.Loc);
                UiText.Label(App.Loc("combat.diag_timeline_diagnostic", localizedDiag)); // 诊断信息：{0}
            }
            UiText.Label(App.Loc("combat.diag_timeline_phase", phaseLabel, timelineStatus.PhaseElapsedMs)); // 当前阶段：{0}（{1}ms）
            UiText.Label(App.Loc("combat.diag_timeline_script", scriptLabel)); // 脚本状态：{0}
            if (!string.IsNullOrWhiteSpace(timelineStatus.ScriptTripReason))
                UiText.Label(App.Loc("combat.diag_timeline_trip_reason", timelineStatus.ScriptTripReason)); // 熔断原因：{0}
            UiText.Label(App.Loc("combat.diag_timeline_recap_events", timelineStatus.RecapEventCount)); // 复盘事件：{0}
        });
    }

    private static void DrawWhyNotCastingCard(CombatRoutineSnapshot combat, RotationManagerSnapshot rotations)
    {
        new Card
        {
            Id = "combat-dev-why-not-casting",
            Label = App.Loc("combat.why_not_casting_title"), // 为什么没有释放技能？
            ContentsAction = () =>
            {
                if (combat.IsStopped || !combat.IsEnabled)
                    UiBanner.Warning(App.Loc("combat.why_stopped")); // 战斗调度已停止或未启用
                else if (combat.IsPaused)
                    UiBanner.Warning(App.Loc("combat.why_paused")); // 战斗调度已暂停
                else if (combat.NoCastingStatusId is { } statusId && statusId != 0)
                    UiBanner.Warning(App.Loc("combat.why_no_casting_status", statusId)); // 检测到停手状态
                else if (rotations.CurrentRotation is null)
                    UiBanner.Warning(App.Loc("combat.why_no_rotation")); // 未选择 ACR
                else
                    StatusBadge.Success(App.Loc("combat.why_running_ok")); // 调度器运行中

                var w = combat.Window;
                var gcdText = w.CanSubmitGcd ? App.Loc("combat.why_ready") : App.Loc("combat.why_blocked"); // 可提交 / 不可用
                var ogcdText = w.CanSubmitOgcd ? App.Loc("combat.why_ready") : App.Loc("combat.why_blocked"); // 可提交 / 不可用
                MetricGrid.MetricRow(
                    App.Loc("combat.why_window_label"), // 执行窗口：
                    App.Loc("combat.why_window_value", gcdText, ogcdText, w.ClosedForCycle, w.AnimationLockRemainingMs, w.RemainingWeaveCapacity, w.AllowedWeaves)); // 窗口汇总

                var ts = combat.TargetSelection;
                MetricGrid.MetricRow(
                    App.Loc("combat.why_target_label"), // 选敌准入：
                    App.Loc("combat.why_target_value", ts.Rejected, ts.RejectedDead, ts.RejectedNotTargetable, ts.RejectedBlocked, ts.RejectedNotCurrentTarget, ts.RejectedNotHostile, ts.RejectedNotListed, ts.RejectedMissing, ts.EnemyListUnavailableFrames)); // 选敌计数汇总

                var verdicts = combat.Verdicts;
                if (!verdicts.DiagnosticsEnabled)
                {
                    UiText.Disabled(App.Loc("combat.why_verdicts_disabled")); // 调度裁决诊断未开启
                    return;
                }

                UiText.Label(App.Loc("combat.why_verdicts_counts", verdicts.SubmitOkCount, verdicts.SubmitFailureCount, verdicts.PlanAbortCount)); // 提交/被拒/中止计数
                if (verdicts.LastFault is { } fault)
                    UiBanner.Error(App.Loc("combat.why_last_fault", fault.Kind, fault.Detail, fault.ExceptionType)); // 边界异常
                if (verdicts.LastSubmitFailure is { } fail)
                    UiText.Bullet(App.Loc("combat.why_last_submit_fail", fail.Code, fail.ActionKey, fail.Lane, fail.CanSubmitGcd, fail.CanSubmitOgcd, fail.Source)); // 最近提交被拒
                if (verdicts.LastCastBlock is { } castBlock)
                    UiText.Bullet(App.Loc("combat.why_last_cast_block", castBlock.ActionKey.Value, castBlock.CastTimeMs, castBlock.Movement)); // 最近读条暂缓
                if (verdicts.LastPlanWindowBlock is { } planWin)
                    UiText.Bullet(App.Loc("combat.why_last_plan_window", planWin.PlanKey, planWin.StepKey, planWin.ActionKey)); // 计划窗口受阻
                if (verdicts.LastPlanWait is { } planWait)
                    UiText.Bullet(App.Loc("combat.why_last_plan_wait", planWait.PlanKey, planWait.StepKey)); // 计划等待中
                if (verdicts.LastNoDecision is { } noDec)
                    UiText.Bullet(App.Loc("combat.why_last_no_decision", noDec.ForMs, noDec.Stopped, noDec.RulesDecided, noDec.RulesEvaluated)); // 无决策输出
                if (verdicts.LastRequestRejected is { } reqRej)
                    UiText.Bullet(App.Loc("combat.why_last_req_rejected", reqRej.SourceKey, reqRej.ActionKey, reqRej.Outcome, reqRej.Reason)); // 请求被拒
                if (verdicts.LastSubmitOk is { } ok)
                    UiText.Bullet(App.Loc("combat.why_last_submit_ok", ok.ActionKey, ok.ActualId, ok.Lane, ok.Source)); // 最近成功提交
            },
        }.Draw();
    }

    // "重载指定 ACR"那一行末尾的目录输入框：宽度 180 逻辑像素，改完立刻记住（下次启动还是这个目录）。
    private void DrawReloadFolderInput()
    {
        UiLayout.Width(180f, () =>
        {
            if (UiInput.Text("##CombatRoutineReloadAcrFolder", ref _reloadFolderName, 128))
                SaveLastReloadFolder();
        });
    }

    private void SaveLastReloadFolder()
    {
        if (string.Equals(_configuration.CombatRoutine.LastReloadFolder, _reloadFolderName, StringComparison.Ordinal))
            return;

        _configuration.CombatRoutine.LastReloadFolder = _reloadFolderName;
        SaveConfiguration();
    }

    private void DrawCombatLogToolsRow()
    {
        if (ScaledButton.Draw(App.Loc("config.combat_log_open_dir"))) // 打开日志目录
        {
            var result = ResolveLogTools().OpenLogDirectory(ResolveLogDirectory());
            _combatLogActionStatus = result.Ok
                ? null
                : App.Loc("config.combat_log_action_failed", result.Error ?? string.Empty); // 日志操作失败：{0}
        }

        UiLayout.SameLine(_drawDevPackCombatLogsButton ??= DrawDevPackCombatLogsButton);

        if (!string.IsNullOrWhiteSpace(_combatLogActionStatus))
            UiBanner.Error(_combatLogActionStatus);
    }

    private void DrawDevPackCombatLogsButton()
    {
        if (ScaledButton.Draw(App.Loc("config.combat_log_pack_recent"))) // 打包最近 10 场战斗日志
        {
            var result = ResolveLogTools().LaunchPackRecentLogs(
                ResolveLogDirectory(),
                ResolveRuntimeRoot(),
                ResolveCoreDirectory());
            _combatLogActionStatus = result.Ok
                ? null
                : App.Loc("config.combat_log_action_failed", result.Error ?? string.Empty); // 日志操作失败：{0}
        }
    }

    private CombatLogToolsLauncher ResolveLogTools()
        => _logToolsLauncher ??= App.GetService<CombatLogToolsLauncher>() ?? new CombatLogToolsLauncher();

    private string ResolveLogDirectory()
        => !string.IsNullOrWhiteSpace(App.LogDirectory)
            ? App.LogDirectory
            : _pathLayout?.LogDirectory ?? string.Empty;

    private string? ResolveRuntimeRoot()
        => !string.IsNullOrWhiteSpace(App.BaseDirectory)
            ? App.BaseDirectory
            : _pathLayout?.RuntimeRoot;

    private string? ResolveCoreDirectory()
        => !string.IsNullOrWhiteSpace(App.CoreDirectory)
            ? App.CoreDirectory
            : _pathLayout?.CoreDirectory;
}
