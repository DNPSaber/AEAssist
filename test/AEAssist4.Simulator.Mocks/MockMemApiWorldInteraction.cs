using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;

namespace AEAssist4.Simulator.Mocks;

/// <summary>
/// IMemApiWorldInteraction 的离线模拟实现：从 <see cref="SimulatedCombatWorld"/> 枚举宝箱/机关/出口/事件 NPC，
/// 并支持距离校验、交互历史记录与宝箱开启后自动置不可交互。
/// </summary>
public sealed class MockMemApiWorldInteraction(SimulatedCombatWorld world) : IMemApiWorldInteraction
{
    private readonly List<ulong> _interactedEntityIds = [];

    /// <summary>最大合法交互距离（雅尔姆），默认 5.0f。</summary>
    public float MaxInteractDistanceYalms { get; set; } = 5.0f;

    /// <summary>对宝箱执行交互后是否自动将其标为不可选中/不可交互（模拟已开启）。</summary>
    public bool AutoConsumeTreasure { get; set; } = true;

    /// <summary>交互成功后的结果，供测试模拟弹出确认框或打开机关。</summary>
    public Action<ulong>? OnInteracted { get; set; }

    /// <summary>累计成功交互的实体 ID 历史记录。</summary>
    public IReadOnlyList<ulong> InteractedEntityIds => _interactedEntityIds;

    public int CopyInteractables(Span<WorldInteractableSnapshot> destination, float maxDistanceYalms = 60f)
    {
        if (destination.IsEmpty || world.IsSourceLost || world.IsBetweenAreas)
            return 0;

        var playerPos = world.Player.PositionYalms;
        var maxDistSq = float.IsFinite(maxDistanceYalms) && maxDistanceYalms > 0f
            ? maxDistanceYalms * maxDistanceYalms
            : float.PositiveInfinity;

        var written = 0;
        foreach (var entity in world.Entities)
        {
            if (written >= destination.Length)
                break;

            var kind = MapKind(entity.ObjectKind);
            if (kind == WorldInteractableKind.Unknown)
                continue;

            var pos = entity.Snapshot.PositionYalms ?? Vector3.Zero;
            if (Vector3.DistanceSquared(playerPos, pos) > maxDistSq)
                continue;

            destination[written++] = ToSnapshot(in entity, kind);
        }

        return written;
    }

    public bool TryGetInteractable(ulong entityId, out WorldInteractableSnapshot interactable)
    {
        if (!world.IsSourceLost && entityId != 0 && world.TryGetEntity(entityId, out var entity))
        {
            var kind = MapKind(entity.ObjectKind);
            if (kind != WorldInteractableKind.Unknown)
            {
                interactable = ToSnapshot(in entity, kind);
                return true;
            }
        }

        interactable = default;
        return false;
    }

    public bool TryInteract(ulong entityId, bool checkLineOfSight = true)
    {
        if (world.IsSourceLost || world.IsBetweenAreas || entityId == 0)
            return false;

        if (!world.TryGetEntity(entityId, out var entity))
            return false;

        var kind = MapKind(entity.ObjectKind);
        if (kind == WorldInteractableKind.Unknown)
            return false;

        var interactable = entity.IsInteractable ?? (entity.Snapshot.IsTargetable == true);
        if (!interactable)
            return false;

        var pos = entity.Snapshot.PositionYalms ?? Vector3.Zero;
        var maxDist = MaxInteractDistanceYalms + (entity.Snapshot.HitboxRadiusYalms ?? 0f);
        if (Vector3.Distance(world.Player.PositionYalms, pos) > maxDist)
            return false;

        _interactedEntityIds.Add(entityId);
        if (AutoConsumeTreasure && kind == WorldInteractableKind.Treasure)
        {
            world.TryUpdateEntity(entityId, static e => e with
            {
                IsInteractable = false,
                Snapshot = e.Snapshot with { IsTargetable = false }
            });
        }

        OnInteracted?.Invoke(entityId);
        return true;
    }

    private static WorldInteractableKind MapKind(SimObjectKind? kind) => kind switch
    {
        SimObjectKind.Treasure => WorldInteractableKind.Treasure,
        SimObjectKind.EventObj => WorldInteractableKind.EventObject,
        SimObjectKind.EventNpc => WorldInteractableKind.EventNpc,
        SimObjectKind.Aetheryte => WorldInteractableKind.Aetheryte,
        SimObjectKind.Area => WorldInteractableKind.AreaExit,
        _ => WorldInteractableKind.Unknown
    };

    private static WorldInteractableSnapshot ToSnapshot(in SimEntity entity, WorldInteractableKind kind)
    {
        var isTargetable = entity.Snapshot.IsTargetable == true;
        var isInteractable = entity.IsInteractable ?? isTargetable;
        return new WorldInteractableSnapshot(
            EntityId: entity.Snapshot.ObjectId,
            DataId: entity.Snapshot.DataId,
            Kind: kind,
            PositionYalms: entity.Snapshot.PositionYalms ?? Vector3.Zero,
            HitboxRadiusYalms: entity.Snapshot.HitboxRadiusYalms ?? 0.5f,
            IsTargetable: isTargetable,
            IsInteractable: isInteractable,
            Name: entity.Name,
            EventId: entity.EventId);
    }
}
