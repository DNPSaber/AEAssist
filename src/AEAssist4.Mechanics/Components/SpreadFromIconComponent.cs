using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>头顶标点分散（SpreadFromIcon）组件（零堆分配，支持障碍物保护禁区与移动队友速度前瞻）。</summary>
public sealed class SpreadFromIconComponent : EncounterComponent
{
    /// <summary>最大并发分散人数（支持 24 人大型团队任务全员同时点名）。</summary>
    public const int MaxSpreads = 24;

    private const float SnapshotWindowSec = 0.35f;
    private const float EnterLeadSpeedYalmsPerSec = 0.90f;
    private const float ExitLeadSpeedYalmsPerSec = 0.45f;
    private const float MaxLeadHorizonSec = 0.55f;
    private const float MaxLeadDistanceYalms = 3.0f;
    private const float MaxSpeedClampYalmsPerSec = 10.0f;
    private const float VelocitySmoothingTimeConstSec = 0.12f;

    private struct IconSpread
    {
        public ulong TargetId;
        public float StartSec;
        public float EndSec;
        public bool HasLastPos;
        public bool UsingLeadCapsule;
        public Vector2 LastPosXZ;
        public float LastSampleSec;
        public Vector2 VelocityXZ;
    }

    private readonly IconSpread[] _spreads = new IconSpread[MaxSpreads];
    private int _count;
    private readonly uint[] _protectObstacleDataIds;
    private readonly uint[] _skipCoveredByActionIds;
    private readonly float _skipCoveringRadiusYalms;

    /// <summary>构造头顶标点分散组件。</summary>
    public SpreadFromIconComponent(
        EncounterModule module,
        uint iconId,
        float radiusYalms,
        float durationSec = 5f,
        uint clearActionId = 0u,
        uint[]? protectObstacleDataIds = null,
        uint[]? skipCoveredByActionIds = null,
        float skipCoveringRadiusYalms = 5f)
        : base(module)
    {
        IconId = iconId;
        RadiusYalms = MathF.Max(0.5f, radiusYalms);
        DurationSec = MathF.Max(0.5f, durationSec);
        ClearActionId = clearActionId;
        _protectObstacleDataIds = protectObstacleDataIds ?? [];
        _skipCoveredByActionIds = skipCoveredByActionIds ?? [];
        _skipCoveringRadiusYalms = skipCoveringRadiusYalms;
    }

    /// <summary>头顶标点 ID。</summary>
    public uint IconId { get; }
    /// <summary>分散半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>标点持续秒数。</summary>
    public float DurationSec { get; }
    /// <summary>结算清除动作 ID（可选）。</summary>
    public uint ClearActionId { get; }
    /// <summary>当前活跃分散数。</summary>
    public int SpreadCount => _count;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_spreads, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (IconId != 0u)
            sink.RegisterOwnedHeadmarkerId(IconId);
        if (ClearActionId != 0u)
            sink.RegisterOwnedActionId(ClearActionId);
    }

    /// <inheritdoc />
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (iconId != IconId || targetEntityId == 0UL)
            return;
        for (var i = 0; i < _count; i++)
        {
            if (_spreads[i].TargetId == targetEntityId)
            {
                _spreads[i].StartSec = nowSec;
                _spreads[i].EndSec = nowSec + DurationSec;
                return;
            }
        }
        if (_count < MaxSpreads)
            _spreads[_count++] = new IconSpread { TargetId = targetEntityId, StartSec = nowSec, EndSec = nowSec + DurationSec };
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ClearActionId != 0u && cast.ActionId == ClearActionId)
            Reset();
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        var selfId = world.Player.EntityId;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _spreads[i].EndSec + 0.1f)
            {
                RemoveAt(i);
                continue;
            }

            if (_spreads[i].TargetId != selfId
                && world.TryFindActor(_spreads[i].TargetId, out var target)
                && !target.IsDead)
            {
                SampleAllyVelocity(ref _spreads[i], target.PosXZ, world.NowSec);
            }
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_count == 0)
            return;

        var selfId = world.Player.EntityId;
        var selfTargeted = false;
        var selfEnd = 0f;
        var arenaBounds = world.Arena.ToArenaBounds();

        for (var i = 0; i < _count; i++)
        {
            ref var s = ref _spreads[i];
            if (s.TargetId == selfId)
            {
                selfTargeted = true;
                selfEnd = s.EndSec;
                continue;
            }

            if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                continue;

            SampleAllyVelocity(ref s, target.PosXZ, world.NowSec);

            var startSec = MathF.Max(world.NowSec, s.EndSec - SnapshotWindowSec);
            var id = IconId ^ unchecked((uint)s.TargetId) ^ unchecked((uint)(s.TargetId >> 32));
            var speedSq = s.VelocityXZ.LengthSquared();
            var leadThreshold = s.UsingLeadCapsule ? ExitLeadSpeedYalmsPerSec : EnterLeadSpeedYalmsPerSec;
            s.UsingLeadCapsule = speedSq >= leadThreshold * leadThreshold;
            if (s.UsingLeadCapsule)
            {
                // 队友高速跑动时发射有界前瞻胶囊（同时覆盖当前位置与短时前瞻落点），引导玩家侧向让位而非被直推撞死。
                var remainingSec = MathF.Max(0f, s.EndSec - world.NowSec);
                var leadSec = Math.Clamp(remainingSec, 0.15f, MaxLeadHorizonSec);
                var rawLead = s.VelocityXZ * leadSec;
                var maxLead = MathF.Min(RadiusYalms * 0.50f, MaxLeadDistanceYalms);
                var rawLeadLen = rawLead.Length();
                var clampedLead = rawLeadLen > maxLead && rawLeadLen > 1e-4f
                    ? (rawLead / rawLeadLen) * maxLead
                    : rawLead;
                var predictedPos = target.PosXZ + clampedLead;
                if (!arenaBounds.IsUnbounded)
                    predictedPos = arenaBounds.ClampInside(predictedPos, applyPlayerInset: true);

                if (Vector2.DistanceSquared(target.PosXZ, predictedPos) >= 0.04f)
                {
                    sink.SubmitHazard(new HazardSpec
                    {
                        Id = id,
                        ActionId = ClearActionId,
                        Shape = HazardShape.Capsule,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = target.PosXZ,
                        SecondaryXZ = predictedPos,
                        Param1 = RadiusYalms,
                        OwnerEntityId = s.TargetId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = startSec,
                        EndSec = s.EndSec,
                        DangerWeight = 2f,
                        SuppressSpatialPreemptionJitter = true
                    });
                    continue;
                }
            }

            // 静止队友分散圈作为确定性圆形排除区立即送入求解器，避免 SRD TrustOwner 延后与遮蔽其他队友圈。
            sink.SubmitHazard(HazardSpec.Circle(
                target.PosXZ, RadiusYalms, startSec, s.EndSec,
                HazardCertainty.DeterministicStatic, s.TargetId, id, dangerWeight: 2f, actionId: ClearActionId) with
            {
                SuppressSpatialPreemptionJitter = true
            });
        }

        if (selfTargeted)
        {
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.PersonalDamage,
                TargetEntityId = selfId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                ActionOrStatusId = ClearActionId != 0u ? ClearActionId : IconId,
                TriggerAtSec = MathF.Max(world.NowSec, selfEnd),
                Severity = 3,
                HintCode = "spread_self"
            });

            if (_protectObstacleDataIds.Length > 0)
            {
                var protectStart = MathF.Max(world.NowSec, selfEnd - SnapshotWindowSec);
                ObstacleProtectionHelper.EmitCircleProtectionZones(
                    in world, sink, _protectObstacleDataIds, RadiusYalms,
                    protectStart, selfEnd, IconId ^ 0x52000000u,
                    _skipCoveredByActionIds, _skipCoveringRadiusYalms,
                    actionId: ClearActionId);
            }
        }
    }

    private static void SampleAllyVelocity(ref IconSpread s, Vector2 curPos, float nowSec)
    {
        if (s.HasLastPos)
        {
            var dt = nowSec - s.LastSampleSec;
            if (dt <= 1e-4f)
                return;
            if (dt <= 0.5f)
            {
                var delta = curPos - s.LastPosXZ;
                var distSq = delta.LengthSquared();
                if (distSq >= 25f)
                {
                    s.VelocityXZ = Vector2.Zero;
                }
                else if (distSq <= 1e-6f)
                {
                    s.VelocityXZ *= 0.5f;
                    if (s.VelocityXZ.LengthSquared() < 0.04f)
                        s.VelocityXZ = Vector2.Zero;
                }
                else
                {
                    var rawVel = delta / dt;
                    var speedSq = rawVel.LengthSquared();
                    if (speedSq > MaxSpeedClampYalmsPerSec * MaxSpeedClampYalmsPerSec)
                        rawVel *= MaxSpeedClampYalmsPerSec / MathF.Sqrt(speedSq);
                    var alpha = Math.Clamp(dt / VelocitySmoothingTimeConstSec, 0.25f, 0.70f);
                    s.VelocityXZ = Vector2.Lerp(s.VelocityXZ, rawVel, alpha);
                }
            }
            else
            {
                s.VelocityXZ = Vector2.Zero;
            }
        }

        s.HasLastPos = true;
        s.LastPosXZ = curPos;
        s.LastSampleSec = nowSec;
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_spreads, index + 1, _spreads, index, remaining);
        _spreads[--_count] = default;
    }
}
