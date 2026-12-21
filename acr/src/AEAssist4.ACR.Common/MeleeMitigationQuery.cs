using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>近战六职业共用的团队牵制、个人减伤与职能命令零堆分配查询原语。</summary>
public static class MeleeMitigationQuery
{
    /// <summary>减伤效果生效判定余量（毫秒）：命中前剩余时间不高于此值时不再补交减伤。</summary>
    public const long MitigationApplicationMs = 650;

    /// <summary>
    /// 尝试为团队伤害选择牵制（严格先于个人减伤/护盾判定，绝不受个人护盾或残影阻断）：
    /// 校验命中时间窗、施法者尚未被牵制覆盖、准入、可达性、技能就绪与原生目标兼容性。
    /// </summary>
    public static bool TrySelectFeint(
        ICombatFrame frame,
        in MitigationRequest request,
        in ActionCatalogEntry feint,
        float feintRange,
        uint feintStatusId,
        out MitigationAction action) =>
        TargetedMitigationHelper.TrySelectHostileDebuff(
            frame, in request, in feint, feintRange, feintStatusId, MitigationApplicationMs, out action);

    /// <summary>执行自身目标的减伤、增益或防击退职能命令（冷却与资源就绪即返回执行意图）。</summary>
    public static NamedCommandResult TryExecuteSelfDefense(ICombatFrame frame, in ActionCatalogEntry action) =>
        TargetedMitigationHelper.TryExecuteSelfOgcd(frame, in action);

    /// <summary>执行对当前合法可攻击目标施放牵制的职能命令。</summary>
    public static NamedCommandResult TryExecuteFeintCommand(
        ICombatFrame frame,
        in ActionCatalogEntry feint,
        float range) =>
        TargetedMitigationHelper.TryExecuteHostileCommand(frame, in feint, range);

    /// <summary>执行真北职能命令；若自身已有激活中的真北状态则拒绝重复施放。</summary>
    public static NamedCommandResult TryExecuteTrueNorth(
        ICombatFrame frame,
        in ActionCatalogEntry trueNorth,
        uint trueNorthStatusId)
    {
        if (trueNorthStatusId != 0
            && StatusQuery.HasActiveStatus(frame, frame.Player.ObjectId, trueNorthStatusId))
        {
            return NamedCommandResult.Rejected;
        }

        return TryExecuteSelfDefense(frame, in trueNorth);
    }
}
