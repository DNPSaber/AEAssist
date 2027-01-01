using System.Numerics;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using NativeGameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using NativeTreasure = FFXIVClientStructs.FFXIV.Client.Game.Object.Treasure;

namespace AEAssist4.Framework.MemApi;

/// <summary>脱战安全枚举周边非战斗交互体并执行合法游戏交互的 MemApi 适配器。</summary>
[Service(typeof(IMemApiWorldInteraction))]
internal sealed unsafe class MemApiWorldInteraction(
    IObjectTable objectTable,
    ICondition condition) : IMemApiWorldInteraction
{
    private const ulong InvalidEntityId = 0xE000_0000;

    public int CopyInteractables(Span<WorldInteractableSnapshot> destination, float maxDistanceYalms = 60f) =>
        CopyInteractablesCore(destination, maxDistanceYalms, includeBattleNpcs: false);

    public int CopyInteractables(Span<WorldInteractableSnapshot> destination, bool includeBattleNpcs) =>
        CopyInteractablesCore(destination, maxDistanceYalms: 60f, includeBattleNpcs);

    public bool TryFindNearestInteractable(
        uint dataId,
        Vector3 nearPosition,
        float maxMatchRadius,
        bool includeBattleNpcs,
        out WorldInteractableSnapshot snapshot)
    {
        snapshot = default;
        if (dataId == 0
            || !float.IsFinite(maxMatchRadius)
            || maxMatchRadius < 0f
            || condition[ConditionFlag.BetweenAreas]
            || condition[ConditionFlag.BetweenAreas51])
        {
            return false;
        }

        var maxDistSq = maxMatchRadius * maxMatchRadius;
        var bestDistSq = float.PositiveInfinity;
        IGameObject? bestObj = null;
        var bestKind = WorldInteractableKind.Unknown;

        foreach (var obj in objectTable)
        {
            if (obj is null || obj.BaseId != dataId)
                continue;

            var kind = MapObjectKind(obj.ObjectKind, includeBattleNpcs);
            if (kind == WorldInteractableKind.Unknown)
                continue;

            var distSq = Vector3.DistanceSquared(nearPosition, obj.Position);
            if (distSq > maxDistSq || distSq >= bestDistSq)
                continue;

            if (!IsTargetableAndVisible(obj))
                continue;

            bestDistSq = distSq;
            bestObj = obj;
            bestKind = kind;
        }

        if (bestObj is null)
            return false;

        snapshot = BuildSnapshot(bestObj, bestKind);
        return true;
    }

    private int CopyInteractablesCore(
        Span<WorldInteractableSnapshot> destination,
        float maxDistanceYalms,
        bool includeBattleNpcs)
    {
        if (destination.IsEmpty || condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51])
            return 0;

        var player = objectTable.LocalPlayer;
        if (player is null)
            return 0;

        var playerPos = player.Position;
        var maxDistSq = float.IsFinite(maxDistanceYalms) && maxDistanceYalms > 0f
            ? maxDistanceYalms * maxDistanceYalms
            : float.PositiveInfinity;

        // 零堆分配距离优先截断：先按距离筛选 top-N 原生对象引用，最终入选后再调用 BuildSnapshot 读取名称字符串，避免被挤掉的实体浪费分配。
        var capacity = destination.Length;
        Span<float> distSqBuf = capacity <= 256 ? stackalloc float[capacity] : new float[capacity];
        var chosenObjects = capacity <= 256
            ? System.Buffers.ArrayPool<IGameObject?>.Shared.Rent(capacity)
            : new IGameObject?[capacity];
        var chosenKinds = capacity <= 256 ? stackalloc WorldInteractableKind[capacity] : new WorldInteractableKind[capacity];
        var written = 0;
        var worstIdx = 0;
        var worstDistSq = -1f;

        try
        {
            foreach (var obj in objectTable)
            {
                if (obj is null)
                    continue;

                var kind = MapObjectKind(obj.ObjectKind, includeBattleNpcs);
                if (kind == WorldInteractableKind.Unknown)
                    continue;

                if (kind == WorldInteractableKind.BattleNpc && !IsTargetableAndVisible(obj))
                    continue;

                var distSq = Vector3.DistanceSquared(playerPos, obj.Position);
                if (distSq > maxDistSq)
                    continue;

                if (written < capacity)
                {
                    chosenObjects[written] = obj;
                    chosenKinds[written] = kind;
                    distSqBuf[written] = distSq;
                    if (distSq > worstDistSq)
                    {
                        worstDistSq = distSq;
                        worstIdx = written;
                    }
                    written++;
                }
                else if (distSq < worstDistSq)
                {
                    chosenObjects[worstIdx] = obj;
                    chosenKinds[worstIdx] = kind;
                    distSqBuf[worstIdx] = distSq;
                    worstDistSq = distSqBuf[0];
                    worstIdx = 0;
                    for (var i = 1; i < capacity; i++)
                    {
                        if (distSqBuf[i] > worstDistSq)
                        {
                            worstDistSq = distSqBuf[i];
                            worstIdx = i;
                        }
                    }
                }
            }

            for (var i = 0; i < written; i++)
                destination[i] = BuildSnapshot(chosenObjects[i]!, chosenKinds[i]);

            return written;
        }
        finally
        {
            if (capacity <= 256)
                System.Buffers.ArrayPool<IGameObject?>.Shared.Return(chosenObjects, clearArray: true);
        }
    }

    public bool TryGetInteractable(ulong entityId, out WorldInteractableSnapshot interactable)
    {
        if (FindObject(entityId) is { } obj)
        {
            var kind = MapObjectKind(obj.ObjectKind, includeBattleNpcs: true);
            if (kind != WorldInteractableKind.Unknown)
            {
                interactable = BuildSnapshot(obj, kind);
                return true;
            }
        }

        interactable = default;
        return false;
    }

    public bool TryInteract(ulong entityId, bool checkLineOfSight = true)
    {
        if (condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51])
            return false;

        var obj = FindObject(entityId);
        if (obj is null || obj.Address == 0
            || MapObjectKind(obj.ObjectKind, includeBattleNpcs: true) == WorldInteractableKind.Unknown
            || !IsTargetableAndVisible(obj))
            return false;

        try
        {
            if (TargetSystem.StaticAddressPointers.pInstance == null
                || TargetSystem.MemberFunctionPointers.InteractWithObject == null)
            {
                return false;
            }

            var targetSystem = TargetSystem.Instance();
            if (targetSystem == null)
                return false;

            targetSystem->InteractWithObject((NativeGameObject*)obj.Address, checkLineOfSight);
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    private static WorldInteractableKind MapObjectKind(ObjectKind kind, bool includeBattleNpcs) => kind switch
    {
        ObjectKind.Treasure => WorldInteractableKind.Treasure,
        ObjectKind.EventObj => WorldInteractableKind.EventObject,
        ObjectKind.EventNpc => WorldInteractableKind.EventNpc,
        ObjectKind.Aetheryte => WorldInteractableKind.Aetheryte,
        ObjectKind.AreaObject => WorldInteractableKind.AreaExit,
        ObjectKind.BattleNpc when includeBattleNpcs => WorldInteractableKind.BattleNpc,
        _ => WorldInteractableKind.Unknown
    };

    private static bool IsTargetableAndVisible(IGameObject obj)
    {
        if (obj.Address != 0)
        {
            var native = (NativeGameObject*)obj.Address;
            var baseInteractable = native->GetIsTargetable() && native->RenderFlags == 0;
            if (!baseInteractable)
                return false;

            if (obj.ObjectKind == ObjectKind.Treasure)
            {
                var treasure = (NativeTreasure*)obj.Address;
                return IsTreasureInteractable(baseInteractable, treasure->State, treasure->Flags);
            }

            return true;
        }

        return obj.IsTargetable;
    }

    // 宝箱开启中、已开启或淡出阶段仍可能保持可选中与可见，需结合原生 Treasure 状态与标志判定。
    internal static bool IsTreasureInteractable(
        bool baseInteractable,
        NativeTreasure.TreasureState state,
        NativeTreasure.TreasureFlags flags) =>
        baseInteractable
        && state == NativeTreasure.TreasureState.Unopened
        && (flags & (NativeTreasure.TreasureFlags.Opened | NativeTreasure.TreasureFlags.FadedOut)) == 0;

    private IGameObject? FindObject(ulong objectId)
    {
        if (objectId is 0 or InvalidEntityId)
            return null;

        // 优先使用 64 位 GameObjectId 寻址，修复宝箱/机关门/捷径等非网络对象（EntityId == 0xE0000000）撞 ID 失效问题。
        if (objectTable.SearchById(objectId) is { } obj)
            return obj;

        return objectId <= uint.MaxValue ? objectTable.SearchByEntityId((uint)objectId) : null;
    }

    private static WorldInteractableSnapshot BuildSnapshot(IGameObject obj, WorldInteractableKind kind)
    {
        uint eventId = 0;
        var isTargetable = obj.IsTargetable;
        var isInteractable = isTargetable;

        if (obj.Address != 0)
        {
            var native = (NativeGameObject*)obj.Address;
            eventId = native->EventId.Id;
            isTargetable = native->GetIsTargetable();
            isInteractable = isTargetable && native->RenderFlags == 0;
            if (isInteractable && kind == WorldInteractableKind.Treasure)
            {
                var treasure = (NativeTreasure*)obj.Address;
                isInteractable = IsTreasureInteractable(isInteractable, treasure->State, treasure->Flags);
            }
        }

        var stableObjectId = obj.GameObjectId is not (0 or InvalidEntityId)
            ? obj.GameObjectId
            : (obj.EntityId != InvalidEntityId ? obj.EntityId : 0UL);

        return new WorldInteractableSnapshot(
            EntityId: stableObjectId,
            DataId: obj.BaseId,
            Kind: kind,
            PositionYalms: obj.Position,
            HitboxRadiusYalms: obj.HitboxRadius,
            IsTargetable: isTargetable,
            IsInteractable: isInteractable,
            Name: obj.Name.TextValue ?? string.Empty,
            EventId: eventId);
    }
}
