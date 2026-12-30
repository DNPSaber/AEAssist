using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>状态到期凝视（StatusGazeComponent）来源解析模式。</summary>
public enum StatusGazeSourceMode : byte
{
    /// <summary>状态施加在敌对/Boss 实体上，到期时全员背对（或直视）该实体。</summary>
    HostileActor = 0,
    /// <summary>状态施加在小队队友/玩家身上，到期时非携带者背对（或直视）携带者。</summary>
    PartyCarrier = 1,
    /// <summary>状态施加在本地玩家自身，到期时本地玩家背对（或直视）状态来源实体（缺失时回退主 Boss）。</summary>
    LocalPlayerDebuff = 2,
    /// <summary>任意实体持有该状态时成为凝视源（默认跳过本地玩家自身）。</summary>
    AnyActor = 3
}

/// <summary>
/// 状态到期凝视（StatusGazeComponent）组件（零堆分配，最多 8 条并发状态）：
/// 实时同步 <see cref="EncounterWorldView.Statuses"/> 剩余时间与来源实体最新坐标，
/// 仅在状态到期窗口发射 <see cref="KinematicsKind.Gaze"/>（<c>ActivateAtSec = expirySec</c>、<c>ExpireAtSec = expirySec + 0.25f</c>），
/// 避免在完整 Debuff 持续期间提前锁死面向攻击。
/// </summary>
public sealed class StatusGazeComponent : EncounterComponent
{
    /// <summary>最大并发状态凝视条目数。</summary>
    public const int MaxEntries = 8;

    private struct StatusGazeEntry
    {
        public ulong CarrierEntityId;
        public ulong SourceEntityId;
        public Vector2 OriginXZ;
        public float StartSec;
        public float EndSec;
    }

    private readonly StatusGazeEntry[] _entries = new StatusGazeEntry[MaxEntries];
    private int _count;

    /// <summary>构造状态到期凝视组件。</summary>
    public StatusGazeComponent(
        EncounterModule module,
        uint statusId,
        StatusGazeSourceMode sourceMode = StatusGazeSourceMode.AnyActor,
        bool invertLookAt = false,
        float rangeYalms = 0f,
        float forwardOffsetRad = 0f,
        bool affectsCarrier = false)
        : base(module)
    {
        StatusId = statusId;
        SourceMode = sourceMode;
        InvertLookAt = invertLookAt;
        RangeYalms = MathF.Max(0f, rangeYalms);
        ForwardOffsetRad = forwardOffsetRad;
        AffectsCarrier = affectsCarrier;
    }

    /// <summary>触发凝视的状态 ID。</summary>
    public uint StatusId { get; }
    /// <summary>状态来源解析模式。</summary>
    public StatusGazeSourceMode SourceMode { get; }
    /// <summary>是否反向直视。</summary>
    public bool InvertLookAt { get; }
    /// <summary>凝视最大作用距离（yalms，0 表示无限制）。</summary>
    public float RangeYalms { get; }
    /// <summary>参考朝向偏移弧度（用于开放弱点/定向背对等机制）。</summary>
    public float ForwardOffsetRad { get; }
    /// <summary>携带者自身是否也受自身凝视影响（仅非 <see cref="StatusGazeSourceMode.LocalPlayerDebuff"/> 生效）。</summary>
    public bool AffectsCarrier { get; }
    /// <summary>当前活跃状态凝视数量。</summary>
    public int ActiveCount => _count;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_entries, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (StatusId == 0u || status.StatusId != StatusId || actor.EntityId == 0UL)
            return;
        if (!MatchesSourceMode(in actor))
            return;

        UpsertEntry(actor.EntityId, status.SourceEntityId, actor.PosXZ, nowSec, nowSec + MathF.Max(0.1f, status.RemainingSec));
    }

    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (StatusId == 0u || status.StatusId != StatusId || actor.EntityId == 0UL)
            return;

        for (var i = _count - 1; i >= 0; i--)
        {
            if (_entries[i].CarrierEntityId != actor.EntityId)
                continue;
            // 若距原到期时刻超过 0.5s 即消失（驱散/取消），立即清除；否则锚定到期时刻并保留 PostCastGraceSec 宽限期保护服务端快照。
            if (_entries[i].EndSec - nowSec > 0.5f)
                RemoveAt(i);
            else
                _entries[i].EndSec = nowSec;
            return;
        }
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByCarrier(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByCarrier(actor.EntityId);

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (StatusId != 0u)
        {
            // 从当帧全量状态列表同步剩余时间并补录未收到 OnStatusGain 事件的在场状态。
            for (var s = 0; s < world.Statuses.Length; s++)
            {
                ref readonly var st = ref world.Statuses[s];
                if (st.StatusId != StatusId || st.TargetEntityId == 0UL || st.RemainingSec <= 0f)
                    continue;

                var idx = FindCarrierIndex(st.TargetEntityId);
                if (idx >= 0)
                {
                    _entries[idx].EndSec = world.NowSec + st.RemainingSec;
                    if (st.SourceEntityId != 0UL)
                        _entries[idx].SourceEntityId = st.SourceEntityId;
                }
                else if (world.TryFindActor(st.TargetEntityId, out var carrier) && MatchesSourceMode(in carrier))
                {
                    UpsertEntry(carrier.EntityId, st.SourceEntityId, carrier.PosXZ, world.NowSec, world.NowSec + st.RemainingSec);
                }
            }
        }

        for (var i = _count - 1; i >= 0; i--)
        {
            ref var entry = ref _entries[i];
            if (SourceMode == StatusGazeSourceMode.LocalPlayerDebuff)
            {
                if (entry.SourceEntityId != 0UL && world.TryFindActor(entry.SourceEntityId, out var srcActor))
                    entry.OriginXZ = srcActor.PosXZ;
                else if (world.HasPrimaryBoss)
                    entry.OriginXZ = world.PrimaryBoss.PosXZ;
            }
            else if (world.TryFindActor(entry.CarrierEntityId, out var carrierActor))
            {
                entry.OriginXZ = carrierActor.PosXZ;
            }

            if (world.NowSec > entry.EndSec + Gaze.PostCastGraceSec)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var entry = ref _entries[i];
            ulong gazeSourceId;
            Vector2 originXZ;
            PartyBitMask targetMask;

            if (SourceMode == StatusGazeSourceMode.LocalPlayerDebuff)
            {
                if (entry.CarrierEntityId != world.Player.EntityId)
                    continue;
                if (entry.SourceEntityId != 0UL && world.TryFindActor(entry.SourceEntityId, out var src))
                {
                    gazeSourceId = src.EntityId;
                    originXZ = src.PosXZ;
                }
                else if (world.HasPrimaryBoss)
                {
                    gazeSourceId = world.PrimaryBoss.EntityId;
                    originXZ = world.PrimaryBoss.PosXZ;
                }
                else
                {
                    continue;
                }
                targetMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            }
            else
            {
                if (entry.CarrierEntityId == world.Player.EntityId && !AffectsCarrier)
                    continue;
                gazeSourceId = entry.CarrierEntityId;
                originXZ = world.TryFindActor(entry.CarrierEntityId, out var carrier) ? carrier.PosXZ : entry.OriginXZ;
                targetMask = PartyBitMask.All8;
            }

            if (RangeYalms > 0f && Vector2.DistanceSquared(world.Player.PosXZ, originXZ) > RangeYalms * RangeYalms)
                continue;

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Gaze,
                OriginXZ = originXZ,
                DirectionRad = ForwardOffsetRad,
                DistanceYalms = RangeYalms,
                StartSec = entry.StartSec,
                EndSec = entry.EndSec,
                ActionId = StatusId,
                SourceEntityId = gazeSourceId,
                ExtraParam = InvertLookAt ? 1 : 0,
                TargetPartyMask = targetMask
            });
        }
    }

    private bool MatchesSourceMode(in EncounterActor actor) => SourceMode switch
    {
        StatusGazeSourceMode.HostileActor => actor.IsHostile || (!actor.IsPlayer && !actor.IsNpcBuddy && actor.PartySlot < 0),
        StatusGazeSourceMode.PartyCarrier => actor.IsPlayer || actor.IsNpcBuddy || actor.PartySlot >= 0,
        StatusGazeSourceMode.LocalPlayerDebuff => actor.IsLocalPlayer,
        _ => true
    };

    private int FindCarrierIndex(ulong carrierEntityId)
    {
        for (var i = 0; i < _count; i++)
        {
            if (_entries[i].CarrierEntityId == carrierEntityId)
                return i;
        }
        return -1;
    }

    private void UpsertEntry(ulong carrierEntityId, ulong sourceEntityId, Vector2 originXZ, float startSec, float endSec)
    {
        var idx = FindCarrierIndex(carrierEntityId);
        if (idx >= 0)
        {
            if (sourceEntityId != 0UL)
                _entries[idx].SourceEntityId = sourceEntityId;
            _entries[idx].OriginXZ = originXZ;
            _entries[idx].StartSec = startSec;
            _entries[idx].EndSec = endSec;
            return;
        }
        if (_count >= MaxEntries)
            return;
        _entries[_count++] = new StatusGazeEntry
        {
            CarrierEntityId = carrierEntityId,
            SourceEntityId = sourceEntityId,
            OriginXZ = originXZ,
            StartSec = startSec,
            EndSec = endSec
        };
    }

    private void RemoveByCarrier(ulong carrierEntityId)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_entries[i].CarrierEntityId == carrierEntityId || carrierEntityId == 0UL)
                RemoveAt(i);
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_entries, index + 1, _entries, index, remaining);
        _entries[--_count] = default;
    }
}
