using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 咏唱点名分散（SpreadFromCast）组件（零堆分配）：
/// 自动注册接管的 ActionId 与可选 SuppressHeadmarkerId，支持障碍物保护禁区与移动队友速度前瞻
/// （自动跳过已被活跃地面 AoE 覆盖的障碍物）。
/// </summary>
public sealed class SpreadFromCastComponent : EncounterComponent
{
    /// <summary>最大并发分散点名数量（支持 24 人大型团队任务全员同时点名）。</summary>
    public const int MaxSpreads = 24;

    /// <summary>FFXIV 玩家默认碰撞体半径补偿（CastType=2 目标中心圆按双方中心距 &lt;= effectRange + 0.5y 判定）。</summary>
    public const float PlayerHitboxClearanceYalms = 0.5f;

    private const float SnapshotWindowSec = 0.35f;
    private const float EnterLeadSpeedYalmsPerSec = 0.90f;
    private const float ExitLeadSpeedYalmsPerSec = 0.45f;
    private const float MaxLeadHorizonSec = 0.55f;
    private const float MaxLeadDistanceYalms = 3.0f;
    private const float MaxSpeedClampYalmsPerSec = 10.0f;
    private const float VelocitySmoothingTimeConstSec = 0.12f;

    private struct SpreadEntry
    {
        public ulong CasterId;
        public ulong TargetId;
        public float StartSec;
        public float EndSec;
        public float AnchorEndSec;
        public bool HasLastPos;
        public bool UsingLeadCapsule;
        public Vector2 LastPosXZ;
        public float LastSampleSec;
        public Vector2 VelocityXZ;
    }

    private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxSpreads];
    private int _count;
    private readonly uint[] _protectObstacleDataIds;
    private readonly uint[] _skipCoveredByActionIds;
    private readonly float _skipCoveringRadiusYalms;

    /// <summary>构造咏唱点名分散组件。</summary>
    public SpreadFromCastComponent(
        EncounterModule module,
        uint actionId,
        float radiusYalms,
        uint suppressHeadmarkerId = 0u,
        uint[]? protectObstacleDataIds = null,
        uint[]? skipCoveredByActionIds = null,
        float skipCoveringRadiusYalms = 5f,
        float defaultDurationSec = 5f,
        bool includePlayerHitbox = true)
        : base(module)
    {
        ActionId = actionId;
        RadiusYalms = MathF.Max(0.5f, radiusYalms);
        SuppressHeadmarkerId = suppressHeadmarkerId;
        _protectObstacleDataIds = protectObstacleDataIds ?? [];
        _skipCoveredByActionIds = skipCoveredByActionIds ?? [];
        _skipCoveringRadiusYalms = skipCoveringRadiusYalms;
        DefaultDurationSec = MathF.Max(0.5f, defaultDurationSec);
        IncludePlayerHitbox = includePlayerHitbox;
    }

    /// <summary>分散技能 ActionId。</summary>
    public uint ActionId { get; }
    /// <summary>分散半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>是否为队友分散圈计入玩家 0.5y 碰撞体半径补偿。</summary>
    public bool IncludePlayerHitbox { get; }
    /// <summary>须抑制的关联头顶标点 ID。</summary>
    public uint SuppressHeadmarkerId { get; }
    /// <summary>默认持续秒数。</summary>
    public float DefaultDurationSec { get; }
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
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
        if (SuppressHeadmarkerId != 0u)
            sink.RegisterOwnedHeadmarkerId(SuppressHeadmarkerId);
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId || _count >= MaxSpreads)
            return;
        var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        if (targetId == 0UL)
            return;

        var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
        _spreads[_count++] = new SpreadEntry
        {
            CasterId = caster.EntityId,
            TargetId = targetId,
            StartSec = nowSec,
            EndSec = endSec,
            AnchorEndSec = endSec
        };
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;
        RemoveByCaster(caster.EntityId);
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;
        RemoveByCaster(caster.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByActor(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByActor(actor.EntityId);

    private void RemoveByCaster(ulong casterId)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_spreads[i].CasterId == casterId)
                RemoveAt(i);
        }
    }

    private void RemoveByActor(ulong actorId)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_spreads[i].CasterId == actorId || _spreads[i].TargetId == actorId)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        var selfId = world.Player.EntityId;
        for (var i = _count - 1; i >= 0; i--)
        {
            ref var s = ref _spreads[i];
            EncounterActor caster = default;
            var hasLiveCaster = s.CasterId != 0UL && world.TryFindActor(s.CasterId, out caster);
            var stillCastingSame = hasLiveCaster && caster.IsCasting && caster.CastActionId == ActionId;

            if (stillCastingSame)
            {
                var resolveRemainingSec = caster.ResolveRemainingSecOrCast;
                if (resolveRemainingSec > 0.05f)
                {
                    var liveEnd = world.NowSec + resolveRemainingSec;
                    if (liveEnd > s.EndSec)
                    {
                        s.EndSec = liveEnd;
                        s.AnchorEndSec = liveEnd;
                    }
                }
                else if (world.NowSec >= s.EndSec && world.NowSec <= s.AnchorEndSec + 1.50f)
                {
                    s.EndSec = world.NowSec + 0.25f;
                }
            }

            if (hasLiveCaster && caster.IsDead)
            {
                RemoveAt(i);
                continue;
            }

            if (world.NowSec > s.EndSec + 0.15f && (!stillCastingSame || world.NowSec > s.AnchorEndSec + 1.50f))
            {
                RemoveAt(i);
                continue;
            }

            if (s.TargetId != selfId
                && world.TryFindActor(s.TargetId, out var target)
                && !target.IsDead)
            {
                SampleAllyVelocity(ref s, target.PosXZ, world.NowSec);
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
        var effectiveAllyRadius = IncludePlayerHitbox ? RadiusYalms + PlayerHitboxClearanceYalms : RadiusYalms;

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
            var id = ActionId ^ unchecked((uint)s.TargetId) ^ unchecked((uint)(s.TargetId >> 32));
            var speedSq = s.VelocityXZ.LengthSquared();
            var leadThreshold = s.UsingLeadCapsule ? ExitLeadSpeedYalmsPerSec : EnterLeadSpeedYalmsPerSec;
            s.UsingLeadCapsule = speedSq >= leadThreshold * leadThreshold;
            if (s.UsingLeadCapsule)
            {
                var remainingSec = MathF.Max(0f, s.EndSec - world.NowSec);
                var leadSec = Math.Clamp(remainingSec, 0.15f, MaxLeadHorizonSec);
                var rawLead = s.VelocityXZ * leadSec;
                var maxLead = MathF.Min(effectiveAllyRadius * 0.50f, MaxLeadDistanceYalms);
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
                        ActionId = ActionId,
                        Shape = HazardShape.Capsule,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = target.PosXZ,
                        SecondaryXZ = predictedPos,
                        Param1 = effectiveAllyRadius,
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
                target.PosXZ, effectiveAllyRadius, startSec, s.EndSec,
                HazardCertainty.DeterministicStatic, s.TargetId, id, dangerWeight: 2f, actionId: ActionId) with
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
                ActionOrStatusId = ActionId,
                TriggerAtSec = MathF.Max(world.NowSec, selfEnd),
                Severity = 3,
                HintCode = "spread_self"
            });

            if (_protectObstacleDataIds.Length > 0)
            {
                var protectStart = MathF.Max(world.NowSec, selfEnd - SnapshotWindowSec);
                ObstacleProtectionHelper.EmitCircleProtectionZones(
                    in world, sink, _protectObstacleDataIds, RadiusYalms,
                    protectStart, selfEnd, ActionId ^ 0x51000000u,
                    _skipCoveredByActionIds, _skipCoveringRadiusYalms,
                    actionId: ActionId);
            }
        }
    }

    private static void SampleAllyVelocity(ref SpreadEntry s, Vector2 curPos, float nowSec)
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
