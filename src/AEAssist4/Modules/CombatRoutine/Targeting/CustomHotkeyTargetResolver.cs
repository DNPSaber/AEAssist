using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.MemApi;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine;

/// <summary>自定义热键目标解析器：按用户配置的释放目标种类从帧与实时接口解析具体实体或地面坐标。</summary>
internal static class CustomHotkeyTargetResolver
{
    internal static TargetResolution Resolve(
        in CombatFrame frame,
        CustomHotkeyDefinition hotkey,
        ActionTargetInfo? actionInfo,
        ulong? focusTargetId,
        ulong? mouseOverTargetId)
    {
        var targetsDead = actionInfo?.CanTargetDead == true;
        var areaTargeted = actionInfo?.TargetArea == true;

        switch (hotkey.TargetKind)
        {
            case CustomHotkeyTargetKind.LastSelectedHostile:
                return ResolveFromActionTarget(in frame, ActionTarget.LastSelectedHostile, targetsDead, areaTargeted);
            case CustomHotkeyTargetKind.LastSelectedPartyMember:
                return ResolveFromActionTarget(in frame, ActionTarget.LastSelectedPartyMember, targetsDead, areaTargeted);
            case CustomHotkeyTargetKind.Default:
                return ResolveDefault(in frame, actionInfo, targetsDead, areaTargeted);
        }

        ulong? targetId = hotkey.TargetKind switch
        {
            CustomHotkeyTargetKind.Self => frame.Player.ObjectId,
            CustomHotkeyTargetKind.CurrentTarget => frame.CurrentTarget.ObjectId,
            CustomHotkeyTargetKind.TargetOfTarget => ResolveTargetOfTargetId(in frame),
            CustomHotkeyTargetKind.FocusTarget => focusTargetId,
            CustomHotkeyTargetKind.MouseOver => mouseOverTargetId,
            CustomHotkeyTargetKind.LowestHpPartyMember => ResolveLowestHpPartyMemberId(in frame, targetsDead),
            CustomHotkeyTargetKind.PartySlot => ResolvePartySlotId(in frame, CustomHotkeyDefinition.ClampPartySlot(hotkey.PartySlot)),
            _ => null,
        };

        if (targetId is not > 0)
            return TargetResolution.Error(ErrorCode.TargetMissing);

        return ResolveObjectId(in frame, targetId.Value, targetsDead, areaTargeted);
    }

    private static TargetResolution ResolveFromActionTarget(in CombatFrame frame, ActionTarget actionTarget, bool targetsDead, bool areaTargeted)
    {
        var resolution = ActionTargetResolver.Resolve(frame, actionTarget, targetsDead);
        if (!areaTargeted || !resolution.Succeeded || resolution.Target is not { } resolved)
            return resolution;

        return ResolveAreaForObjectId(in frame, resolved.ObjectId);
    }

    private static TargetResolution ResolveDefault(in CombatFrame frame, ActionTargetInfo? actionInfo, bool targetsDead, bool areaTargeted)
    {
        if (actionInfo is not { } info)
        {
            var fallbackId = frame.CurrentTarget.ObjectId is > 0 and var currentId
                ? currentId
                : frame.Player.ObjectId;
            return fallbackId != 0
                ? ResolveObjectId(in frame, fallbackId, targetsDead: false, areaTargeted)
                : TargetResolution.Error(ErrorCode.TargetMissing);
        }

        if (info.CanTargetDead)
        {
            if (frame.CurrentTarget.ObjectId is > 0 and var currentId
                && FrameQuery.TryFindEntity(frame, currentId, out var currentEntity)
                && currentEntity.IsTargetable == true && currentEntity.IsDead == true
                && currentEntity.Category is CombatEntityCategory.PartyMember or CombatEntityCategory.Friendly)
            {
                return ResolveObjectId(in frame, currentId, targetsDead: true, areaTargeted);
            }

            if (ResolveLowestHpPartyMemberId(in frame, targetsDead: true) is > 0 and var deadAllyId)
                return ResolveObjectId(in frame, deadAllyId, targetsDead: true, areaTargeted);

            return TargetResolution.Error(ErrorCode.TargetMissing);
        }

        // 仅可对自己释放的技能直接锁给自己，避免射程为 0 时对敌对目标报 OutOfRange。
        if (info.CanTargetSelf && !info.CanTargetHostile && !info.CanTargetParty && !info.CanTargetAlly)
            return ResolveObjectId(in frame, frame.Player.ObjectId, targetsDead: false, areaTargeted);

        if (info.CanTargetHostile && !info.CanTargetParty && !info.CanTargetAlly && !info.CanTargetSelf)
        {
            return frame.CurrentTarget.ObjectId is > 0 and var hostileId
                ? ResolveObjectId(in frame, hostileId, targetsDead: false, areaTargeted)
                : TargetResolution.Error(ErrorCode.TargetMissing);
        }

        if (info.CanTargetParty || info.CanTargetAlly)
        {
            if (frame.CurrentTarget.ObjectId is > 0 and var currentId
                && FrameQuery.TryFindEntity(frame, currentId, out var currentEntity)
                && currentEntity.IsTargetable == true && currentEntity.IsDead != true)
            {
                if (currentEntity.Category is CombatEntityCategory.PartyMember or CombatEntityCategory.Friendly
                    || (info.CanTargetHostile && currentEntity.Category == CombatEntityCategory.Hostile))
                {
                    return ResolveObjectId(in frame, currentId, targetsDead: false, areaTargeted);
                }
            }

            if (info.CanTargetSelf && frame.Player.ObjectId != 0)
                return ResolveObjectId(in frame, frame.Player.ObjectId, targetsDead: false, areaTargeted);

            return TargetResolution.Error(ErrorCode.TargetMissing);
        }

        var selectedId = frame.CurrentTarget.ObjectId is > 0 and var tid
            ? tid
            : (info.CanTargetSelf ? frame.Player.ObjectId : 0UL);
        return selectedId != 0
            ? ResolveObjectId(in frame, selectedId, targetsDead: false, areaTargeted)
            : TargetResolution.Error(ErrorCode.TargetMissing);
    }

    private static ulong? ResolveTargetOfTargetId(in CombatFrame frame)
    {
        if (frame.CurrentTarget.ObjectId is not > 0)
            return null;
        if (!FrameQuery.TryFindEntity(frame, frame.CurrentTarget.ObjectId.Value, out var currentEntity))
            return null;
        return currentEntity.CurrentTargetObjectId is > 0 and var totId ? totId : null;
    }

    private static ulong? ResolvePartySlotId(in CombatFrame frame, byte slot)
    {
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.Slot == slot && member.ObjectId != 0)
                return member.ObjectId;
        }

        return slot == 1 && frame.Player.ObjectId != 0 ? frame.Player.ObjectId : null;
    }

    private static ulong? ResolveLowestHpPartyMemberId(in CombatFrame frame, bool targetsDead)
    {
        ulong bestId = 0;
        var bestRatio = double.MaxValue;
        var bestHp = uint.MaxValue;
        var bestSlot = byte.MaxValue;

        if (targetsDead)
        {
            foreach (ref readonly var member in frame.Party.Span)
            {
                if (member.ObjectId == 0 || member.ObjectId == frame.Player.ObjectId || member.IsDead != true)
                    continue;
                if (!FrameQuery.TryFindEntity(frame, member.ObjectId, out var entity)
                    || entity.IsTargetable != true || entity.IsDead != true)
                    continue;

                if (bestId == 0 || member.Slot < bestSlot)
                {
                    bestId = member.ObjectId;
                    bestSlot = member.Slot;
                }
            }

            return bestId != 0 ? bestId : null;
        }

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == 0 || member.IsDead == true)
                continue;
            if (member.MaxHp is not > 0 || member.CurrentHp is not > 0)
                continue;
            var maxHp = member.MaxHp.Value;
            var currentHp = member.CurrentHp.Value;
            if (FrameQuery.TryFindEntity(frame, member.ObjectId, out var entity)
                && (entity.IsTargetable != true || entity.IsDead == true))
                continue;

            var ratio = (double)currentHp / maxHp;
            if (bestId == 0 || ratio < bestRatio || (ratio.Equals(bestRatio) && (currentHp < bestHp || (currentHp == bestHp && member.Slot < bestSlot))))
            {
                bestId = member.ObjectId;
                bestRatio = ratio;
                bestHp = currentHp;
                bestSlot = member.Slot;
            }
        }

        if (frame.Player.ObjectId != 0
            && frame.Player.IsDead != true
            && frame.Player.MaxHp is > 0 and var playerMaxHp
            && frame.Player.CurrentHp is > 0 and var playerHp)
        {
            var ratio = (double)playerHp / playerMaxHp;
            if (bestId == 0 || ratio < bestRatio || (ratio.Equals(bestRatio) && playerHp < bestHp))
                bestId = frame.Player.ObjectId;
        }

        return bestId != 0 ? bestId : null;
    }

    private static TargetResolution ResolveObjectId(in CombatFrame frame, ulong objectId, bool targetsDead, bool areaTargeted)
    {
        if (objectId == 0)
            return TargetResolution.Error(ErrorCode.InvalidTarget);

        if (areaTargeted)
            return ResolveAreaForObjectId(in frame, objectId);

        if (FrameQuery.TryFindEntity(frame, objectId, out var entity))
        {
            if (entity.IsTargetable != true || entity.IsDead != targetsDead)
                return TargetResolution.Error(ErrorCode.TargetUnavailable);

            return TargetResolution.Success(ActionTargetResolver.FreezeEntity(entity));
        }

        if (objectId == frame.Player.ObjectId)
        {
            if (frame.Player.IsDead == true != targetsDead)
                return TargetResolution.Error(ErrorCode.TargetUnavailable);
            return TargetResolution.Success(ResolvedActionTarget.ForObjectId(objectId));
        }

        return TargetResolution.Error(ErrorCode.TargetMissing);
    }

    private static TargetResolution ResolveAreaForObjectId(in CombatFrame frame, ulong objectId)
    {
        if (objectId == frame.Player.ObjectId && frame.Player.PositionYalms is { } playerPos && Geometry.IsFinite(playerPos))
            return TargetResolution.Success(ResolvedActionTarget.ForLocation(playerPos));

        if (!FrameQuery.TryFindEntity(frame, objectId, out var entity))
            return TargetResolution.Error(ErrorCode.TargetMissing);

        if (entity.IsTargetable != true || entity.PositionYalms is not { } pos || !Geometry.IsFinite(pos))
            return TargetResolution.Error(ErrorCode.TargetUnavailable);

        return TargetResolution.Success(ResolvedActionTarget.ForLocation(pos));
    }
}
