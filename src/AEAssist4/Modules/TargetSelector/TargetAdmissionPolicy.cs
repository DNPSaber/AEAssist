using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.TargetSelector;

/// <summary>候选目标通过硬目标准入的原因分类。</summary>
internal enum TargetAdmissionReason : byte
{
    /// <summary>未通过准入。</summary>
    None = 0,
    /// <summary>位于当前仇恨列表。</summary>
    EnemyList,
    /// <summary>由副本机制规则显式标记为可选机制目标。</summary>
    MechanicRule,
    /// <summary>未入表但客户端判定可攻击的战斗 NPC。</summary>
    UnlistedAttackableNpc,
    /// <summary>固定副本内正在与小队成员交战的未入表敌对目标。</summary>
    PartyEngaged,
    /// <summary>固定副本内正在与友方战斗 NPC 交战的未入表敌对目标。</summary>
    FriendlyNpcEngaged,
    /// <summary>讨伐或团本首领战场地内未入表的敌对增援。</summary>
    BossArenaUnlistedAdd,
    /// <summary>野外挖宝事件敌人。</summary>
    TreasureHunt,
    /// <summary>野外未入表但允许直选的特殊目标。</summary>
    FieldUnlisted,
    /// <summary>无可用仇恨列表且非固定副本冲突约束下的普通进战目标。</summary>
    UnlistedAllowed
}

/// <summary>选敌硬目标准入策略：将仇恨表、增援、友方 NPC 与野外规则收口为显式原因枚举。</summary>
internal static class TargetAdmissionPolicy
{
    /// <summary>评估指定候选实体允许进入硬目标排序的原因；返回 <see cref="TargetAdmissionReason.None"/> 表示拒绝。</summary>
    public static TargetAdmissionReason EvaluateHardTargetAdmission(
        in CombatFrame frame,
        in EntitySnapshot entity,
        SmartTargetScene scene,
        bool canSelect,
        bool onEnemyList,
        bool restrictToList,
        bool inCombat,
        bool ordinaryField,
        bool fieldTreasureHuntArea,
        bool treasureEnemy,
        bool mechanicTarget,
        bool unlistedAttackableNpc,
        bool partyCombatTarget,
        bool friendlyNpcCombatTarget,
        bool bossArenaUnlistedTarget)
    {
        if (!canSelect)
            return TargetAdmissionReason.None;

        if (ordinaryField)
        {
            if (onEnemyList)
                return TargetAdmissionReason.EnemyList;

            return SmartTargetContext.CanSelectUnlistedFieldTarget(frame, entity)
                ? TargetAdmissionReason.FieldUnlisted
                : TargetAdmissionReason.None;
        }

        if (treasureEnemy)
            return TargetAdmissionReason.TreasureHunt;

        if (mechanicTarget)
            return TargetAdmissionReason.MechanicRule;

        if (unlistedAttackableNpc)
            return TargetAdmissionReason.UnlistedAttackableNpc;

        if (partyCombatTarget)
            return TargetAdmissionReason.PartyEngaged;

        if (friendlyNpcCombatTarget)
            return TargetAdmissionReason.FriendlyNpcEngaged;

        if (bossArenaUnlistedTarget)
            return TargetAdmissionReason.BossArenaUnlistedAdd;

        if (scene == SmartTargetScene.Fixed)
        {
            if (fieldTreasureHuntArea || restrictToList)
                return onEnemyList ? TargetAdmissionReason.EnemyList : TargetAdmissionReason.None;

            return inCombat && entity.InCombat != true
                ? TargetAdmissionReason.None
                : TargetAdmissionReason.UnlistedAllowed;
        }

        return onEnemyList ? TargetAdmissionReason.EnemyList : TargetAdmissionReason.UnlistedAllowed;
    }

    /// <summary>判定已通过规则筛查的实体是否可作为 AoE 中心候选。</summary>
    public static bool CanBeAoeCandidate(
        SmartTargetScene scene,
        ulong entityId,
        ulong currentTargetId,
        bool hostile,
        bool enemyListAvailable,
        bool onEnemyList,
        bool unlistedAttackableNpc)
    {
        if (unlistedAttackableNpc && entityId != currentTargetId)
            return false;

        if (scene != SmartTargetScene.DeepDungeon)
            return true;

        return entityId == currentTargetId || (hostile && (!enemyListAvailable || onEnemyList));
    }
}
