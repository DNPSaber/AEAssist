using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
// 逐类型别名，避免把 MemApi 的 ActionKind 引进来源自 Contracts 的同名枚举歧义。
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine;

// 把未解析的 ActionTarget 解析为具体目标（ObjectId 或地面坐标），返回稳定错误码的结果。
// 已发布的帧保证采样连贯，因此不存在"分区不可用"分支：目标缺失/不可用用 TargetMissing/TargetUnavailable 表达。
public static class ActionTargetResolver
{
    /// <summary>
    /// 这一发实际该锁给谁：**catalog 里声明的目标形态优先于作者写在意图里的目标**。
    /// 声明为 <see cref="ActionTargetCompatibility.Self"/> 的动作一律锁给自己——射程 0 的自身技
    /// 拿别人做射程/视线判定会得到"超出技能距离"（游戏回 566）。作者漏写一次不该等于静默失效。
    /// 其余兼容性（敌对/友好）不动作者的意图——那几种目标是作者的合法自由。
    /// 条目缺失或这一帧没采到兼容性时照抄意图："读不到"不构成改目标的理由。
    /// </summary>
    public static ActionTarget DeclaredTarget(ActionStateSnapshot? state, ActionTarget declared)
        => ApplyTargetCompatibility(state?.TargetCompatibility, declared);

    internal static ActionTarget ApplyTargetCompatibility(ActionTargetCompatibility? compatibility, ActionTarget declared)
        => compatibility == ActionTargetCompatibility.Self ? ActionTarget.Self : declared;

    public static TargetResolution Resolve(in CombatFrame frame, ActionTarget target) =>
        Resolve(frame, target, deadPartyMember: false);

    internal static TargetResolution Resolve(in CombatFrame frame, ActionTarget target, bool deadPartyMember)
    {
        if (target.Kind == ActionTargetKind.Location)
            return !deadPartyMember && Geometry.IsFinite(target.Location)
                ? TargetResolution.Success(ResolvedActionTarget.ForLocation(target.Location))
                : TargetResolution.Error(ErrorCode.InvalidTarget);

        ulong objectId;
        uint expectedDataId = 0;
        var requireHostile = false;
        var requirePartyMember = false;
        var requireFriendlyOrParty = false;
        switch (target.Kind)
        {
            case ActionTargetKind.Self:
                objectId = frame.Player.ObjectId;
                break;
            case ActionTargetKind.CurrentTarget:
                objectId = frame.CurrentTarget.ObjectId ?? 0;
                if (objectId == 0) return TargetResolution.Error(ErrorCode.TargetMissing);
                break;
            case ActionTargetKind.ObjectId:
                objectId = target.Value;
                break;
            case ActionTargetKind.PartySlot:
                objectId = 0;
                foreach (ref readonly var member in frame.Party.Span)
                    if (member.Slot == target.Value) { objectId = member.ObjectId; break; }
                if (objectId == 0) return TargetResolution.Error(ErrorCode.TargetMissing);
                requirePartyMember = true;
                break;
            case ActionTargetKind.LastSelectedHostile:
            case ActionTargetKind.LastSelectedPartyMember:
            case ActionTargetKind.LastSelectedFriendly:
                var entry = target.Kind switch
                {
                    ActionTargetKind.LastSelectedHostile => frame.TargetMemory.Hostile,
                    ActionTargetKind.LastSelectedPartyMember => frame.TargetMemory.PartyMember,
                    _ => frame.TargetMemory.Friendly
                };
                if (entry is not { } memory
                    || memory.TerritoryId != frame.Header.TerritoryId
                    || memory.RuntimeSessionId != frame.Header.RuntimeSessionId)
                    return TargetResolution.Error(ErrorCode.TargetMissing);
                objectId = memory.ObjectId;
                expectedDataId = memory.DataId;
                requireHostile = target.Kind == ActionTargetKind.LastSelectedHostile;
                requirePartyMember = target.Kind == ActionTargetKind.LastSelectedPartyMember;
                requireFriendlyOrParty = target.Kind == ActionTargetKind.LastSelectedFriendly;
                break;
            default:
                return TargetResolution.Error(ErrorCode.InvalidTarget);
        }

        if (objectId == 0)
            return TargetResolution.Error(ErrorCode.InvalidTarget);

        var entities = frame.Entities.Span;
        var slot = FrameQuery.FindEntitySlot(entities, frame.EntityIndex, objectId);
        if (slot >= 0)
        {
            ref readonly var entity = ref entities[slot];
            if (expectedDataId != 0 && entity.DataId != expectedDataId)
                return TargetResolution.Error(ErrorCode.TargetMissing);
            return (entity.IsTargetable != true || entity.IsDead != deadPartyMember ||
                    (deadPartyMember && !IsDeadPartyMember(frame, entity)) ||
                    (requireHostile && entity.Category != CombatEntityCategory.Hostile) ||
                    (requirePartyMember && (entity.Category != CombatEntityCategory.PartyMember || !IsPartyMember(frame, objectId))) ||
                    (requireFriendlyOrParty && entity.Category is not (CombatEntityCategory.Friendly or CombatEntityCategory.PartyMember)))
                ? TargetResolution.Error(ErrorCode.TargetUnavailable)
                // DataId 一起锁进来：ObjectId 会被回收，提交前的 live 校验靠它确认"还是那个单位"。
                // 地面坐标形态没有这个可比项，那边的 FrozenDataId 留 null（见 MemApiInterface/ActionTarget.cs）。
                : TargetResolution.Success(FreezeEntity(entity));
        }
        return TargetResolution.Error(ErrorCode.TargetMissing);
    }

    internal static ResolvedActionTarget FreezeEntity(in EntitySnapshot entity) =>
        ResolvedActionTarget.ForObjectId(entity.ObjectId) with { FrozenDataId = entity.DataId };

    internal static bool IsDeadPartyMember(in CombatFrame frame, in EntitySnapshot entity) =>
        entity.ObjectId != frame.Player.ObjectId && entity.Category == CombatEntityCategory.PartyMember
        && entity.IsTargetable == true && entity.IsDead == true && IsPartyMember(frame, entity.ObjectId);

    internal static bool IsDeadPartyPlayer(in CombatFrame frame, in EntitySnapshot entity) =>
        entity.IsPlayerCharacter != false && IsDeadPartyMember(frame, entity);

    internal static bool IsDeadFriendlyPlayer(in CombatFrame frame, in EntitySnapshot entity) =>
        entity.ObjectId != 0 && entity.ObjectId != frame.Player.ObjectId
        && entity is { Category: CombatEntityCategory.Friendly, IsPlayerCharacter: true, IsTargetable: true, IsDead: true, IsHostile: false };

    internal static bool AllowsRaiseTarget(in CombatFrame frame, in EntitySnapshot entity, RaiseTargetScope scope) =>
        IsDeadPartyPlayer(frame, entity)
        || (scope != RaiseTargetScope.PartyOnly && IsDeadFriendlyPlayer(frame, entity)
            && (entity.IsAllianceMember || scope == RaiseTargetScope.AllPlayers));

    // 治疗、坦克、其他职能的顺序保持一致；同职能优先小队，再团队，最后其他玩家。
    internal static int RaiseTargetPriority(JobRole? role, RaiseTargetScope group) =>
        3 * (role switch { JobRole.Healer => 0, JobRole.Tank => 1, _ => 2 }) + (int)group;

    private static bool IsPartyMember(in CombatFrame frame, ulong objectId)
    {
        foreach (ref readonly var member in frame.Party.Span)
            if (member.ObjectId == objectId)
                return true;

        return false;
    }
}
