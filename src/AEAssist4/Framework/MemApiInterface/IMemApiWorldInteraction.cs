using System.Buffers;
using System.Numerics;

namespace AEAssist4.Framework.MemApi;

/// <summary>世界中可枚举的交互体类别（含可选的战斗内可交互 BattleNpc）。</summary>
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
    AreaExit = 5,
    /// <summary>战斗 NPC（ObjectKind.BattleNpc，含副本中可交互的开关、气泡、坐骑等）。</summary>
    BattleNpc = 6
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

    /// <summary>将当前可见的交互体写入目标缓冲区，按需包含可选中且可见的战斗 NPC；默认实现回落到非战斗交互体枚举。</summary>
    int CopyInteractables(Span<WorldInteractableSnapshot> destination, bool includeBattleNpcs) =>
        CopyInteractables(destination);

    /// <summary>在指定位置与半径内查找最近且可交互（可选中且可见）的匹配 <paramref name="dataId"/> 交互体；未找到时返回 false。</summary>
    bool TryFindNearestInteractable(
        uint dataId,
        Vector3 nearPosition,
        float maxMatchRadius,
        bool includeBattleNpcs,
        out WorldInteractableSnapshot snapshot)
    {
        snapshot = default;
        if (dataId == 0 || !float.IsFinite(maxMatchRadius) || maxMatchRadius < 0f)
            return false;

        const int maxBufferSize = 512;
        var bufferSize = 64;
        while (true)
        {
            var buffer = ArrayPool<WorldInteractableSnapshot>.Shared.Rent(bufferSize);
            try
            {
                var count = CopyInteractables(buffer, includeBattleNpcs);
                if (count >= buffer.Length && bufferSize < maxBufferSize)
                {
                    bufferSize *= 2;
                    continue;
                }

                var maxDistSq = maxMatchRadius * maxMatchRadius;
                var bestDistSq = float.PositiveInfinity;
                var found = false;

                for (var index = 0; index < count; index++)
                {
                    var item = buffer[index];
                    if (item.DataId != dataId || !item.IsTargetable || !item.IsInteractable)
                        continue;

                    var distSq = Vector3.DistanceSquared(nearPosition, item.PositionYalms);
                    if (distSq > maxDistSq || distSq >= bestDistSq)
                        continue;

                    bestDistSq = distSq;
                    snapshot = item;
                    found = true;
                }

                return found;
            }
            finally
            {
                ArrayPool<WorldInteractableSnapshot>.Shared.Return(buffer, clearArray: true);
            }
        }
    }

    /// <summary>按实体 ID 查询单个交互体快照；不存在或非交互体时返回 false。</summary>
    bool TryGetInteractable(ulong entityId, out WorldInteractableSnapshot interactable);

    /// <summary>对指定实体 ID 发起一次合法游戏交互；实体无效或不可交互时返回 false。</summary>
    bool TryInteract(ulong entityId, bool checkLineOfSight = true);
}
