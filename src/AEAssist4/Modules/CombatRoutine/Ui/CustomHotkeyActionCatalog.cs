using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine.Ui;

/// <summary>按当前 ACR 所属职业收集可选技能并解析显示名称（真机走游戏数据表，离线回退职业目录与 ACR 目录）。</summary>
internal static class CustomHotkeyActionCatalog
{
    /// <summary>为指定 ACR 的支持职业合并去重后的可用技能列表。</summary>
    internal static IReadOnlyList<JobActionInfo> GetActionsForRotation(
        IReadOnlyList<JobId> supportedJobs,
        ActionCatalog rotationCatalog,
        IMemApiData? data)
    {
        var result = new List<JobActionInfo>();
        var seen = new HashSet<uint>();

        if (data is not null && supportedJobs.Count > 0)
        {
            for (var i = 0; i < supportedJobs.Count; i++)
            {
                var jobActions = data.GetJobActions(supportedJobs[i]);
                for (var j = 0; j < jobActions.Count; j++)
                {
                    var action = jobActions[j];
                    if (action.ActionId != 0 && seen.Add(action.ActionId))
                        result.Add(action);
                }
            }
        }

        // 模拟器或无 Lumina 表的测试环境：回退合并内置职业目录与当前 ACR 目录中的技能。
        if (result.Count == 0)
        {
            for (var i = 0; i < supportedJobs.Count; i++)
            {
                if (JobCatalog.For(supportedJobs[i]) is not { } def)
                    continue;

                var actions = def.World.Actions;
                for (var j = 0; j < actions.Count; j++)
                {
                    var spec = actions[j];
                    if (spec.Kind is not (SimulatedActionKind.Gcd or SimulatedActionKind.Ogcd))
                        continue;

                    var id = spec.CanonicalId != 0 ? spec.CanonicalId : spec.ActionId;
                    if (id == 0 || !seen.Add(id))
                        continue;

                    var name = data?.GetActionName(id);
                    if (string.IsNullOrWhiteSpace(name))
                        name = $"#{id}";

                    result.Add(new JobActionInfo(
                        id,
                        name,
                        IconId: 0,
                        spec.Level,
                        IsRoleAction: false,
                        IsGcd: spec.Kind == SimulatedActionKind.Gcd,
                        TargetArea: false,
                        CanTargetSelf: spec.RangeYalms == 0,
                        CanTargetHostile: spec.RangeYalms > 0 && !spec.RequiresDeadPartyMember,
                        CanTargetParty: spec.RequiresDeadPartyMember,
                        CanTargetAlly: spec.RequiresDeadPartyMember || spec.RequiresDeadPlayer,
                        CanTargetDead: spec.RequiresDeadPartyMember || spec.RequiresDeadPlayer));
                }
            }

            var catalogEntries = rotationCatalog.Entries;
            for (var i = 0; i < catalogEntries.Count; i++)
            {
                var entry = catalogEntries[i];
                if (entry.Kind is not (ActionKind.Gcd or ActionKind.Ogcd) || entry.CanonicalId == 0 || !seen.Add(entry.CanonicalId))
                    continue;

                var name = data?.GetActionName(entry.CanonicalId);
                if (string.IsNullOrWhiteSpace(name))
                    name = entry.Key.Value;

                result.Add(new JobActionInfo(
                    entry.CanonicalId,
                    name,
                    IconId: 0,
                    ClassJobLevel: 1,
                    IsRoleAction: false,
                    IsGcd: entry.Kind == ActionKind.Gcd,
                    TargetArea: false,
                    CanTargetSelf: true,
                    CanTargetHostile: true,
                    CanTargetParty: true,
                    CanTargetAlly: true,
                    CanTargetDead: false));
            }

            result.Sort(static (left, right) =>
            {
                var levelOrder = left.ClassJobLevel.CompareTo(right.ClassJobLevel);
                return levelOrder != 0 ? levelOrder : left.ActionId.CompareTo(right.ActionId);
            });
        }

        return result;
    }

    /// <summary>解析自定义热键的当前显示名称（优先读当前客户端语言技能名，回退保存的标签与技能 ID）。</summary>
    internal static string ResolveDisplayName(CustomHotkeyDefinition custom, IMemApiData? data)
    {
        var name = data?.GetActionName(custom.ActionId);
        if (!string.IsNullOrWhiteSpace(name))
            return name;
        if (!string.IsNullOrWhiteSpace(custom.Label))
            return custom.Label;
        return $"#{custom.ActionId}";
    }
}
