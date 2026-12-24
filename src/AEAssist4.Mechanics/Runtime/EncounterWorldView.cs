using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>单帧只读战斗世界视图（零堆分配 ref struct）。</summary>
public readonly ref struct EncounterWorldView
{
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
}
