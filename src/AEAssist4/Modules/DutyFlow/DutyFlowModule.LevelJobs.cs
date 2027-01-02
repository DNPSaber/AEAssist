using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.Jobs;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.DutyFlow;

internal sealed partial class DutyFlowModule
{
    private Action _drawLevelJobOptions = null!;
    private readonly string[] _levelJobIssueTabs = new string[2];

    private static string LevelJobName(DutyLevelJob job) => JobLocalization.GetDisplayName((JobId)job.JobId);
    private void DrawLevelJobProgress(DutyRunPlan plan)
    {
        var i = _service.LevelJobIndex;
        if ((uint)i >= (uint)plan.LevelJobs.Count) return;
        var name = LevelJobName(plan.LevelJobs[i]);
        MetricGrid.MetricRow(App.Loc("dutyflow.jobs.progress"), $"{i + 1}/{plan.LevelJobs.Count}  {name}"); // 职业队列
        DrawLevelJobIssues();
    }

    private void DrawLevelJobIssues()
    {
        var issues = _service.LevelJobIssues;
        if (issues.Count == 0) return;
        foreach (var (jobId, issue) in issues)
            UiBanner.Warning(DutyLevelJobNotice.Format(jobId, issue, _service.SkipUnavailableLevelJobs,
                _service.MissingLevelGear(jobId), TurnInItemName));
    }

    private void DrawLevelJobQueue(DutyRunPlan plan, Vector4 accent)
    {
        UiLayout.Spacer();
        using var locked = UiLayout.Disabled(_configuration.DutyFlow.Enabled);
        plan.LevelJobQueueEnabled = LoopFlag("dutyflow.jobs.enabled", plan.LevelJobQueueEnabled); // 多职业练级队列
        if (!plan.LevelJobQueueEnabled) return;

        UiText.Wrapped(App.Loc("dutyflow.jobs.queue_hint")); // 启动时检查套装，换职优先使用装等最高的可用套装。
        var policy = plan.SkipUnavailableLevelJobs ? 0 : 1;
        if (SegmentedTabs.Draw("##df-job-issue-policy", _levelJobIssueTabs, ref policy))
        {
            plan.SkipUnavailableLevelJobs = policy == 0;
            _changed = true;
        }
        SettingSearch.MarkLastItem("dutyflow.jobs.skip"); // 跳过异常职业
        SettingSearch.MarkLastItem("dutyflow.jobs.stop"); // 停止整个队列
        var add = SettingSearch.Label("dutyflow.jobs.add"); // 添加职业
        using (UiLayout.WithLabeledItemWidth(180f, add))
            UiSelect.Combo(add, App.Loc("dutyflow.jobs.pick"), _drawLevelJobOptions); // 选择职业

        var jobs = plan.LevelJobs;
        if (jobs.Count == 0)
            UiText.Disabled(App.Loc("dutyflow.jobs.empty_hint")); // 请先添加要练级的职业。
        for (var i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            using var id = ImRaii.PushId((int)job.JobId);
            var up = IslandButton.Draw("##df-job-up", _cachedAutoLevelUpLabel, IslandButtonKind.Ghost,
                accent, enabled: i > 0);
            UiLayout.SameLine();
            var down = IslandButton.Draw("##df-job-down", _cachedAutoLevelDownLabel, IslandButtonKind.Ghost,
                accent, enabled: i + 1 < jobs.Count);
            UiLayout.SameLine();
            var remove = IslandButton.Icon("##df-job-remove", IslandGlyph.Close, filled: false,
                _cachedAutoLevelRemoveLabel, sideLogical: 22f, hoverColor: UiColors.Error);
            if (up || down || remove)
            {
                if (remove) jobs.RemoveAt(i);
                else
                {
                    var to = up ? i - 1 : i + 1;
                    (jobs[i], jobs[to]) = (jobs[to], jobs[i]);
                }
                _changed = true;
                break;
            }

            UiLayout.SameLine();
            UiText.Label(LevelJobName(job));
            InlineLoopControl(App.Loc("dutyflow.jobs.override")); // 单独设置
            var custom = LoopFlag("dutyflow.jobs.override", job.TargetLevel > 0);
            var target = 0;
            if (custom)
            {
                UiLayout.SameLine();
                target = LoopNumber("dutyflow.jobs.target", job.ResolveTarget(plan.AutoLevelTargetLevel),
                    1, DutyRunPlan.DefaultMaxLevel); // 职业目标
            }
            else
            {
                UiLayout.SameLine();
                UiText.Disabled($"Lv.{plan.AutoLevelTargetLevel}");
            }
            if (target != job.TargetLevel)
            {
                jobs[i] = job with { TargetLevel = target };
                _changed = true;
            }
            if (i == _service.LevelJobIndex)
            {
                InlineLoopControl(App.Loc("dutyflow.jobs.active")); // 当前职业
                StatusBadge.Info(App.Loc("dutyflow.jobs.active"));
            }
        }
    }

    private void DrawLevelJobOptions()
    {
        var jobs = _configuration.DutyFlow.GetActiveRunPlan().LevelJobs;
        foreach (var definition in JobCatalog.All)
        {
            var id = (byte)definition.Job;
            if (!DutyRunPlan.CanLevelJob(id) || jobs.Exists(job => job.JobId == id)) continue;
            if (!UiSelect.Selectable(JobLocalization.GetDisplayName(definition.Job), false)) continue;
            jobs.Add(new DutyLevelJob(id));
            _changed = true;
            break;
        }
    }
}
