using System.Numerics;

namespace AEAssist4.Framework.MemApi;

/// <summary>世界中可枚举的非战斗交互体类别。</summary>
public enum WorldInteractableKind : byte
{
    /// <summary>其他未知交互体。</summary>
    Unknown = 0,
    /// <summary>宝箱（ObjectKind.Treasure）。</summary>
    Treasure = 1,
    /// <summary>场景事件物体/机关/传送点/出口（ObjectKind.EventObj）。</summary>
    EventObject = 2,
    /// <summary>事件 NPC（ObjectKind.EventNpc）。</summary>
    EventNpc = 3,
    /// <summary>以太之光（ObjectKind.Aetheryte）。</summary>
    Aetheryte = 4,
    /// <summary>区域切换点/出口（ObjectKind.Area）。</summary>
    AreaExit = 5
}

/// <summary>周边非战斗交互体只读快照。</summary>
public readonly record struct WorldInteractableSnapshot(
    ulong EntityId,
    uint DataId,
    WorldInteractableKind Kind,
    Vector3 PositionYalms,
    float HitboxRadiusYalms,
    bool IsTargetable,
    bool IsInteractable,
    string Name,
    uint EventId = 0);

/// <summary>脱战安全枚举周边非战斗交互体与执行合法交互的 MemApi 接口。</summary>
public interface IMemApiWorldInteraction
{
    /// <summary>将当前可见的非战斗交互体（宝箱/机关/出口/事件 NPC）写入目标缓冲区，返回实际写入数量。</summary>
    int CopyInteractables(Span<WorldInteractableSnapshot> destination, float maxDistanceYalms = 60f);

    /// <summary>按实体 ID 查询单个交互体快照；不存在或非交互体时返回 false。</summary>
    bool TryGetInteractable(ulong entityId, out WorldInteractableSnapshot interactable);

    /// <summary>对指定实体 ID 发起一次合法游戏交互；实体无效或不可交互时返回 false。</summary>
    bool TryInteract(ulong entityId, bool checkLineOfSight = true);
}
