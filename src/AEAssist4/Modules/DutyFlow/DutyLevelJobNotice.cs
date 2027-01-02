using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Localization;

namespace AEAssist4.DutyFlow;

/// <summary>队列预检与换职失败使用同一份职业、装备和处理方式提示。</summary>
internal static class DutyLevelJobNotice
{

    internal static string Format(byte jobId, DutyLevelJobIssue issue, bool skip,
        IReadOnlyList<uint> items, Func<uint, string?> itemName)
    {
        if (issue == DutyLevelJobIssue.None) return string.Empty;
        var reason = issue switch
        {
            DutyLevelJobIssue.Locked => App.Loc("dutyflow.jobs.locked"), // 职业未解锁
            DutyLevelJobIssue.NoGearset => App.Loc("dutyflow.jobs.no_gearset"), // 未保存套装
            DutyLevelJobIssue.MissingMainHand => App.Loc("dutyflow.jobs.no_weapon"), // 套装缺少主手武器
            DutyLevelJobIssue.MissingGear => App.Loc("dutyflow.jobs.missing_gear"), // 套装缺少装备
            DutyLevelJobIssue.Rejected => App.Loc("dutyflow.jobs.rejected"), // 游戏拒绝换装
            _ => App.Loc("dutyflow.jobs.unavailable") // 暂时无法读取套装
        };
        if (items.Count > 0)
            reason += $" ({string.Join(", ", items.Select(id => itemName(id) ?? $"#{id}"))})";
        var name = JobLocalization.GetDisplayName((JobId)jobId);
        return skip
            ? App.Loc("dutyflow.jobs.skip_hint", name, reason) // {0} · {1} · 跳过该职业
            : App.Loc("dutyflow.jobs.stop_hint", name, reason); // {0} · {1} · 停止队列
    }
}
