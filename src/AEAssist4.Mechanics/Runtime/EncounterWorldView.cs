using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>单个场地实时标点快照（A..D, 1..4，零堆分配）。</summary>
public readonly struct LiveWaymarkEntry
{
    /// <summary>标点世界坐标（Y 为高度，X/Z 为平面）。</summary>
    public Vector3 PositionYalms { get; init; }
    /// <summary>标点当前是否处于激活显示状态。</summary>
    public bool IsActive { get; init; }
    /// <summary>平面 XZ 坐标快捷属性。</summary>
    public Vector2 PosXZ => new(PositionYalms.X, PositionYalms.Z);
}

/// <summary>定长 8 槽场地实时标点内联缓冲（A=0..D=3, 1=4..4=7，零堆分配）。</summary>
[InlineArray(8)]
public struct LiveWaymarkBuffer8
{
    private LiveWaymarkEntry _element0;
}

/// <summary>定长 17 槽目标头顶标记（Attack1..Stop2）对象 ID 内联缓冲（零堆分配）。</summary>
[InlineArray(17)]
public struct TargetSignBuffer17
{
    private ulong _element0;
}

/// <summary>单帧只读战斗世界视图（零堆分配 ref struct）。</summary>
public readonly ref struct EncounterWorldView
{
    /// <summary>场地实时标点最大槽位数（A..D, 1..4）。</summary>
    public const int WaymarkSlotCount = 8;
    /// <summary>目标头顶标记最大槽位数。</summary>
    public const int TargetSignSlotCount = 17;

    /// <summary>相对于会话首帧基准的战斗时间（秒，避免长会话 float 精度衰减）。</summary>
    public float NowSec { get; init; }
    /// <summary>距上一帧的增量秒数。</summary>
    public float DeltaSec { get; init; }
    /// <summary>当前副本区域 TerritoryId。</summary>
    public uint TerritoryId { get; init; }
    /// <summary>当前阶段 ID。</summary>
    public string PhaseId { get; init; }
    /// <summary>当前阶段已持续秒数。</summary>
    public float PhaseElapsedSec { get; init; }
    /// <summary>本地玩家快照。</summary>
    public EncounterActor Player { get; init; }
    /// <summary>本地玩家 0-based 槽位（未知 -1）。</summary>
    public int PlayerSlot { get; init; }
    /// <summary>主 Boss 快照。</summary>
    public EncounterActor PrimaryBoss { get; init; }
    /// <summary>是否存在有效主 Boss。</summary>
    public bool HasPrimaryBoss { get; init; }
    /// <summary>小队成员切片。</summary>
    public ReadOnlySpan<EncounterActor> Party { get; init; }
    /// <summary>场内实体切片。</summary>
    public ReadOnlySpan<EncounterActor> Actors { get; init; }
    /// <summary>当前帧状态效果切片。</summary>
    public ReadOnlySpan<EncounterStatus> Statuses { get; init; }
    /// <summary>当前活跃场地边界。</summary>
    public ArenaBoundsSpec Arena { get; init; }
    /// <summary>单场战斗私有跨阶段运行态记忆。</summary>
    public EncounterRunState RunState { get; init; }
    /// <summary>实时场地标点 8 槽快照（A=0..D=3, 1=4..4=7）。</summary>
    public LiveWaymarkBuffer8 FieldWaymarks { get; init; }
    /// <summary>实时目标头顶标记 17 槽对象 ID 快照。</summary>
    public TargetSignBuffer17 TargetSigns { get; init; }
    /// <summary>宿主防击退仲裁器是否已为本地玩家规划 Plan A 防击退（且高于 1.2s 安全确认回退窗）。</summary>
    public bool IsAntiKnockbackPlanned { get; init; }

    /// <summary>查询指定槽位（0..7）的实时场地标点。</summary>
    public bool TryGetWaymark(int slot, out Vector3 positionYalms)
    {
        if ((uint)slot < WaymarkSlotCount)
        {
            var entry = FieldWaymarks[slot];
            if (entry.IsActive)
            {
                positionYalms = entry.PositionYalms;
                return true;
            }
        }
        positionYalms = default;
        return false;
    }

    /// <summary>查询指定目标头顶标记槽位（0..16）当前绑定的对象 ID（无标记返回 0）。</summary>
    public ulong GetTargetSignObjectId(int signIndex) =>
        (uint)signIndex < TargetSignSlotCount ? TargetSigns[signIndex] : 0UL;

    /// <summary>按 ObjectId 在小队与场内实体中查找实体（零堆分配）。</summary>
    public bool TryFindActor(ulong entityId, out EncounterActor actor)
    {
        if (entityId == 0UL)
        {
            actor = default;
            return false;
        }
        if (Player.EntityId == entityId)
        {
            actor = Player;
            return true;
        }
        if (HasPrimaryBoss && PrimaryBoss.EntityId == entityId)
        {
            actor = PrimaryBoss;
            return true;
        }
        for (var i = 0; i < Party.Length; i++)
        {
            if (Party[i].EntityId == entityId)
            {
                actor = Party[i];
                return true;
            }
        }
        for (var i = 0; i < Actors.Length; i++)
        {
            if (Actors[i].EntityId == entityId)
            {
                actor = Actors[i];
                return true;
            }
        }
        actor = default;
        return false;
    }

    /// <summary>按 ObjectId 在小队与场内实体中查找世界 XZ 坐标（零堆分配）。</summary>
    public bool TryFindActorPosition(ulong entityId, out Vector2 posXZ)
    {
        if (TryFindActor(entityId, out var actor))
        {
            posXZ = actor.PosXZ;
            return true;
        }
        posXZ = default;
        return false;
    }

    /// <summary>解析头顶标点（Cat 34）的权威目标实体 ID（优先 targetEntityId，缺失时回退 actor.EntityId）。</summary>
    public static ulong ResolveIconTargetEntityId(in EncounterActor actor, ulong targetEntityId) =>
        targetEntityId != 0UL ? targetEntityId : actor.EntityId;

    /// <summary>解析头顶标点（Cat 34）的权威目标小队槽位（避免 Boss 作为 actor 时误读 PartySlot == -1）。</summary>
    public bool TryResolveIconTargetSlot(in EncounterActor actor, ulong targetEntityId, out int slot, out ulong resolvedEntityId)
    {
        resolvedEntityId = ResolveIconTargetEntityId(in actor, targetEntityId);
        if (TryFindPartySlot(resolvedEntityId, out slot))
            return true;
        if (resolvedEntityId == actor.EntityId && actor.PartySlot >= 0)
        {
            slot = actor.PartySlot;
            return true;
        }
        slot = -1;
        return false;
    }

    /// <summary>按 ObjectId 查找 0-based 小队槽位。</summary>
    public bool TryFindPartySlot(ulong entityId, out int slot)
    {
        if (entityId != 0UL)
        {
            for (var i = 0; i < Party.Length; i++)
            {
                if (Party[i].EntityId == entityId)
                {
                    slot = Party[i].PartySlot >= 0 ? Party[i].PartySlot : i;
                    return true;
                }
            }
        }
        slot = -1;
        return false;
    }

    /// <summary>按 0-based 槽位获取小队成员。</summary>
    public bool TryGetPartyMember(int slot, out EncounterActor member)
    {
        if ((uint)slot < (uint)Party.Length)
        {
            var c = Party[slot];
            if (c.PartySlot < 0 || c.PartySlot == slot)
            {
                member = c;
                return true;
            }
        }
        for (var i = 0; i < Party.Length; i++)
        {
            if (Party[i].PartySlot == slot)
            {
                member = Party[i];
                return true;
            }
        }
        member = default;
        return false;
    }

    /// <summary>判断实体是否持有指定状态。</summary>
    public bool HasStatus(ulong entityId, uint statusId) => TryGetStatus(entityId, statusId, out _);

    /// <summary>尝试查询实体上的状态快照。</summary>
    public bool TryGetStatus(ulong entityId, uint statusId, out EncounterStatus status)
    {
        if (entityId != 0UL && statusId != 0u)
        {
            for (var i = 0; i < Statuses.Length; i++)
            {
                var s = Statuses[i];
                if (s.TargetEntityId == entityId && s.StatusId == statusId)
                {
                    status = s;
                    return true;
                }
            }
        }
        status = default;
        return false;
    }

    /// <summary>按 DataId 批量查找场内实体写入调用方缓冲。</summary>
    public int FindActorsByDataId(uint dataId, Span<EncounterActor> buffer)
    {
        var count = 0;
        for (var i = 0; i < Actors.Length && count < buffer.Length; i++)
        {
            if (Actors[i].DataId == dataId)
                buffer[count++] = Actors[i];
        }
        return count;
    }

    /// <summary>判断实体是否持有任一标准防击退免疫状态（1209/160/409/2663/1722/2345）。</summary>
    public bool HasKnockbackImmunity(ulong entityId, float minRemainingSec = 0f)
    {
        if (entityId == 0UL)
            return false;
        for (var i = 0; i < Statuses.Length; i++)
        {
            var s = Statuses[i];
            if (s.TargetEntityId == entityId && s.RemainingSec >= minRemainingSec &&
                KnockbackPreImage.IsAntiKnockbackImmunityStatus(s.StatusId))
                return true;
        }
        return false;
    }

    /// <summary>判断实体是否已持有防击退免疫状态，或本地玩家已由宿主规划 Plan A 防击退（且高于确认回退窗）。</summary>
    public bool HasKnockbackImmunityOrPlanned(ulong entityId, float minRemainingSec = 0f) =>
        HasKnockbackImmunity(entityId, minRemainingSec)
        || (entityId != 0UL && entityId == Player.EntityId && IsAntiKnockbackPlanned);
}
