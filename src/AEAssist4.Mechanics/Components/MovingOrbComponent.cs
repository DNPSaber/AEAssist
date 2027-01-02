using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 通用移动球体/追踪弹危险组件（零堆分配）：
/// 追踪指定 DataId 实体生命周期与线速度外推，支持前瞻扫掠胶囊、自动生命周期裁剪与 <see cref="RegisterOwnedIds"/> 自动注册。
/// </summary>
public sealed class MovingOrbComponent : EncounterComponent
{
    /// <summary>默认最大并发活跃球体数量。</summary>
    public const int MaxOrbs = 32;

    private const float MaxPlausibleOrbSpeedYalmsPerSec = 40f;
    private const float MinVelocityDtSec = 0.005f;
    private const float MaxVelocityDtSec = 1.0f;

    private struct OrbEntry
    {
        public ulong EntityId;
        public uint DataId;
        public Vector2 PositionXZ;
        public Vector2 VelocityXZ;
        public float SpawnSec;
        public float LastSampledSec;
        public float EndSec;
        public bool HasMovedSample;
        public uint StableId;
    }

    private readonly uint[] _orbDataIds;
    private readonly OrbEntry[] _orbs = new OrbEntry[MaxOrbs];
    private int _orbCount;
    private uint _hazardIdSeq;

    /// <summary>构造移动球体危险组件。</summary>
    public MovingOrbComponent(
        EncounterModule module,
        uint[] orbDataIds,
        float radiusYalms,
        uint actionId = 0u,
        float maxLifetimeSec = 10f,
        float speedHintYalmsPerSec = 0f,
        float sweepHorizonSec = 0f,
        float dangerWeight = 1.5f,
        uint hazardIdBase = 0x4F52_0000u,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        bool blocksKnockbackTransit = false)
        : base(module)
    {
        _orbDataIds = orbDataIds ?? [];
        RadiusYalms = MathF.Max(0.25f, radiusYalms);
        ActionId = actionId;
        MaxLifetimeSec = MathF.Max(0.5f, maxLifetimeSec);
        SpeedHintYalmsPerSec = MathF.Max(0f, speedHintYalmsPerSec);
        SweepHorizonSec = MathF.Max(0f, sweepHorizonSec);
        DangerWeight = dangerWeight;
        HazardIdBase = hazardIdBase;
        Certainty = certainty;
        BlocksKnockbackTransit = blocksKnockbackTransit;
    }

    /// <summary>球体判定半径（yalms）。</summary>
    public float RadiusYalms { get; }

    /// <summary>关联技能 ActionId（非 0 时自动向宿主注册归属）。</summary>
    public uint ActionId { get; }

    /// <summary>单个球体最大存活时间（秒）。</summary>
    public float MaxLifetimeSec { get; }

    /// <summary>球体初始线速度提示（yalms/s，未观测到位移样本前沿实体朝向外推）。</summary>
    public float SpeedHintYalmsPerSec { get; }

    /// <summary>可选前瞻扫掠时间窗（秒，&gt; 0 时同步发射运动轨迹胶囊危险）。</summary>
    public float SweepHorizonSec { get; }

    /// <summary>危险权重。</summary>
    public float DangerWeight { get; }

    /// <summary>发射危险原语的稳定 ID 基址。</summary>
    public uint HazardIdBase { get; }

    /// <summary>危险归属确定性层级。</summary>
    public HazardCertainty Certainty { get; }

    /// <summary>是否阻断击退/吸引滑行路径穿越。</summary>
    public bool BlocksKnockbackTransit { get; }

    /// <summary>当前活跃球体数量。</summary>
    public int ActiveOrbCount => _orbCount;

    /// <summary>显式登记或更新一颗移动球体（供脚本或无头测试直接驱动）。</summary>
    public void UpsertOrb(ulong entityId, uint dataId, Vector2 positionXZ, Vector2 velocityXZ, float nowSec, float? lifetimeSec = null)
    {
        if (!float.IsFinite(positionXZ.X) || !float.IsFinite(positionXZ.Y))
            return;

        var endSec = nowSec + MathF.Max(0.1f, lifetimeSec ?? MaxLifetimeSec);
        var clampedVel = ClampVelocity(velocityXZ);
        for (var i = 0; i < _orbCount; i++)
        {
            if (_orbs[i].EntityId == entityId && entityId != 0UL)
            {
                _orbs[i].PositionXZ = positionXZ;
                _orbs[i].VelocityXZ = clampedVel;
                _orbs[i].LastSampledSec = nowSec;
                _orbs[i].EndSec = MathF.Max(_orbs[i].EndSec, endSec);
                _orbs[i].HasMovedSample = true;
                return;
            }
        }

        if (_orbCount >= MaxOrbs)
            return;

        _orbs[_orbCount++] = new OrbEntry
        {
            EntityId = entityId,
            DataId = dataId,
            PositionXZ = positionXZ,
            VelocityXZ = clampedVel,
            SpawnSec = nowSec,
            LastSampledSec = nowSec,
            EndSec = endSec,
            HasMovedSample = clampedVel.LengthSquared() > 1e-6f,
            StableId = HazardIdBase ^ unchecked((uint)(entityId != 0UL ? (entityId & 0xFFFFu) : ++_hazardIdSeq))
        };
    }

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_orbs, 0, _orbCount);
        _orbCount = 0;
        _hazardIdSeq = 0u;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void OnActorCreated(in EncounterActor actor, float nowSec)
    {
        if (!MatchesDataId(actor.DataId) || actor.IsDead)
            return;

        var initialVel = SpeedHintYalmsPerSec > 0f && float.IsFinite(actor.FacingRad)
            ? MechanicsMath.DirectionFromFacing(actor.FacingRad) * SpeedHintYalmsPerSec
            : Vector2.Zero;
        UpsertOrb(actor.EntityId, actor.DataId, actor.PosXZ, initialVel, nowSec);
    }

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) =>
        RemoveByEntityId(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) =>
        RemoveByEntityId(actor.EntityId);

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        var nowSec = world.NowSec;
        for (var i = _orbCount - 1; i >= 0; i--)
        {
            ref var orb = ref _orbs[i];
            if (nowSec >= orb.EndSec)
            {
                RemoveAt(i);
                continue;
            }

            if (orb.EntityId == 0UL || !world.TryFindActor(orb.EntityId, out var actor))
                continue;

            if (actor.IsDead)
            {
                RemoveAt(i);
                continue;
            }

            var dt = nowSec - orb.LastSampledSec;
            if (dt is >= MinVelocityDtSec and <= MaxVelocityDtSec)
            {
                var delta = actor.PosXZ - orb.PositionXZ;
                if (delta.LengthSquared() > 1e-6f)
                {
                    var measured = ClampVelocity(delta / dt);
                    orb.VelocityXZ = orb.HasMovedSample
                        ? Vector2.Lerp(orb.VelocityXZ, measured, 0.5f)
                        : measured;
                    orb.HasMovedSample = true;
                }
                orb.PositionXZ = actor.PosXZ;
                orb.LastSampledSec = nowSec;
            }
            else if (dt > MaxVelocityDtSec)
            {
                orb.PositionXZ = actor.PosXZ;
                orb.LastSampledSec = nowSec;
            }
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var nowSec = world.NowSec;
        for (var i = 0; i < _orbCount; i++)
        {
            ref readonly var orb = ref _orbs[i];
            if (nowSec >= orb.EndSec)
                continue;

            var dt = MathF.Max(0f, nowSec - orb.LastSampledSec);
            var posNow = orb.PositionXZ + (orb.VelocityXZ * dt);
            var isMoving = orb.VelocityXZ.LengthSquared() > 1e-6f;
            var id = orb.StableId;

            var circle = HazardSpec.Circle(
                posNow,
                RadiusYalms,
                nowSec,
                orb.EndSec,
                Certainty,
                orb.EntityId,
                id,
                DangerWeight,
                actionId: ActionId) with
            {
                IsMovingOrRotating = isMoving,
                LinearVelocity = orb.VelocityXZ,
                MotionRefSec = nowSec,
                BlocksKnockbackTransit = BlocksKnockbackTransit
            };
            sink.SubmitHazard(in circle);

            if (SweepHorizonSec > 0f && isMoving)
            {
                var endDt = MathF.Min(SweepHorizonSec, orb.EndSec - nowSec);
                if (endDt > 0.05f)
                {
                    var sweepEnd = posNow + (orb.VelocityXZ * endDt);
                    var capsule = new HazardSpec
                    {
                        Id = id ^ 0x8000_0000u,
                        ActionId = ActionId,
                        Shape = HazardShape.Capsule,
                        Certainty = Certainty,
                        OriginXZ = posNow,
                        SecondaryXZ = sweepEnd,
                        Param1 = RadiusYalms,
                        OwnerEntityId = orb.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = nowSec,
                        EndSec = nowSec + endDt,
                        DangerWeight = DangerWeight,
                        BlocksKnockbackTransit = BlocksKnockbackTransit
                    };
                    sink.SubmitHazard(in capsule);
                }
            }
        }
    }

    private bool MatchesDataId(uint dataId)
    {
        for (var i = 0; i < _orbDataIds.Length; i++)
        {
            if (_orbDataIds[i] == dataId)
                return true;
        }
        return false;
    }

    private static Vector2 ClampVelocity(Vector2 velocity)
    {
        if (!float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y))
            return Vector2.Zero;
        var speedSq = velocity.LengthSquared();
        var maxSq = MaxPlausibleOrbSpeedYalmsPerSec * MaxPlausibleOrbSpeedYalmsPerSec;
        return speedSq > maxSq
            ? velocity * (MaxPlausibleOrbSpeedYalmsPerSec / MathF.Sqrt(speedSq))
            : velocity;
    }

    private void RemoveByEntityId(ulong entityId)
    {
        for (var i = _orbCount - 1; i >= 0; i--)
        {
            if (_orbs[i].EntityId == entityId)
                RemoveAt(i);
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _orbCount - index - 1;
        if (remaining > 0)
            Array.Copy(_orbs, index + 1, _orbs, index, remaining);
        _orbs[--_orbCount] = default;
    }
}
