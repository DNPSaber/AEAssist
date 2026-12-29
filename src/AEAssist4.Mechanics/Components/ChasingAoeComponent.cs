using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>追踪连爆点名圈（ChasingAoeComponent）组件（零堆分配，向 <c>SubmitFutureHazard</c> 发射后续 1~2 次预测落点/余波时间窗）。</summary>
public sealed class ChasingAoeComponent : EncounterComponent
{
    /// <summary>最大并发追踪目标数。</summary>
    public const int MaxChasers = 8;

    /// <summary>最大并发序列数（与 <see cref="MaxChasers"/> 对齐）。</summary>
    public const int MaxSequences = MaxChasers;

    private const int MaxFutureSteps = 2;
    private const float PreSnapshotSec = 0.35f;
    private const float MaxTrackedSpeedYalmsPerSec = 8.0f;
    private const float MinTrackedSpeedSq = 0.25f;
    private const float MaxLeadSec = 2.5f;
    private const float FastChaserSpeedThresholdYps = 3.5f;
    private const float PerimeterKiteArcStepRad = 0.45f;

    private struct Chaser
    {
        public ulong SourceId;
        public ulong TargetId;
        public Vector2 ChaserPosXZ;
        public Vector2 TargetPosXZ;
        public Vector2 VelocityXZ;
        public float NextHitSec;
        public int HitsRemaining;
        public bool HasChaserPos;
        public bool HasTargetPos;
    }

    private readonly Chaser[] _chasers = new Chaser[MaxChasers];
    private int _count;

    /// <summary>构造追踪连爆组件。</summary>
    public ChasingAoeComponent(
        EncounterModule module,
        uint firstActionId,
        uint repeatActionId,
        float radiusYalms,
        float intervalSec = 1.2f,
        int numHits = 4,
        uint iconId = 0u,
        uint tetherId = 0u,
        float initialDelaySec = 0f,
        float moveDistanceYalms = 0f,
        HazardShape shape = HazardShape.Circle,
        float param2 = 0f)
        : base(module)
    {
        FirstActionId = firstActionId;
        RepeatActionId = repeatActionId;
        IconId = iconId;
        TetherId = tetherId;
        RadiusYalms = MathF.Max(0.5f, radiusYalms);
        Param2 = MathF.Max(0f, param2);
        Shape = shape;
        MoveDistanceYalms = MathF.Max(0f, moveDistanceYalms);
        IntervalSec = MathF.Max(0.2f, intervalSec);
        InitialDelaySec = initialDelaySec > 0f ? initialDelaySec : 0f;
        NumHits = Math.Clamp(numHits, 1, 16);
    }

    /// <summary>首跳动作 ID。</summary>
    public uint FirstActionId { get; }
    /// <summary>后续追踪动作 ID。</summary>
    public uint RepeatActionId { get; }
    /// <summary>可选头顶标点 ID。</summary>
    public uint IconId { get; }
    /// <summary>可选连线触发 ID。</summary>
    public uint TetherId { get; }
    /// <summary>连线首次激活延迟（秒，0 表示复用 <see cref="IntervalSec"/>）。</summary>
    public float InitialDelaySec { get; }
    /// <summary>单跳半径或主尺寸。</summary>
    public float RadiusYalms { get; }
    /// <summary>次尺寸（月环内径/半宽/半角）。</summary>
    public float Param2 { get; }
    /// <summary>追踪 AoE 形状（默认圆形）。</summary>
    public HazardShape Shape { get; }
    /// <summary>单步最大移动距离钳制（0 表示不钳制）。</summary>
    public float MoveDistanceYalms { get; }
    /// <summary>追踪间隔秒数。</summary>
    public float IntervalSec { get; }
    /// <summary>总追踪次数。</summary>
    public int NumHits { get; }

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_chasers, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (FirstActionId != 0u)
            sink.RegisterOwnedActionId(FirstActionId);
        if (RepeatActionId != 0u)
            sink.RegisterOwnedActionId(RepeatActionId);
        if (IconId != 0u)
            sink.RegisterOwnedHeadmarkerId(IconId);
        if (TetherId != 0u)
            sink.RegisterOwnedTetherId(TetherId);
    }

    /// <inheritdoc />
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (IconId == 0u || iconId != IconId || targetEntityId == 0UL || _count >= MaxChasers)
            return;
        _chasers[_count++] = new Chaser { TargetId = targetEntityId, NextHitSec = nowSec + IntervalSec, HitsRemaining = NumHits };
    }

    /// <inheritdoc />
    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (TetherId == 0u || tether.TetherId != TetherId || source.EntityId == 0UL)
            return;

        // 复用同源活跃槽位（含波次间被 OnUntethered 清空 TargetId 的槽位），避免二段连线回退至 InitialDelaySec。
        for (var i = 0; i < _count; i++)
        {
            if (_chasers[i].SourceId != source.EntityId)
                continue;
            _chasers[i].TargetId = tether.TargetEntityId;
            _chasers[i].HitsRemaining = NumHits;
            _chasers[i].NextHitSec = nowSec + IntervalSec;
            if (!_chasers[i].HasChaserPos)
            {
                _chasers[i].ChaserPosXZ = source.PosXZ;
                _chasers[i].HasChaserPos = true;
            }
            return;
        }

        if (_count >= MaxChasers)
            return;

        var firstDelay = InitialDelaySec > 0f ? InitialDelaySec : IntervalSec;
        _chasers[_count++] = new Chaser
        {
            SourceId = source.EntityId,
            TargetId = tether.TargetEntityId,
            ChaserPosXZ = source.PosXZ,
            HasChaserPos = true,
            NextHitSec = nowSec + firstDelay,
            HitsRemaining = NumHits
        };
    }

    /// <inheritdoc />
    public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (TetherId == 0u || (tether.TetherId != 0u && tether.TetherId != TetherId))
            return;

        // 仅在显式匹配 TetherId 时解除目标绑定并保留活跃追踪槽位，防止波次间断线或 TetherBroken(0) 误清进度。
        if (tether.TetherId != TetherId)
            return;

        for (var i = 0; i < _count; i++)
        {
            if (_chasers[i].SourceId != source.EntityId)
                continue;
            if (tether.TargetEntityId != 0UL && _chasers[i].TargetId != tether.TargetEntityId)
                continue;
            _chasers[i].TargetId = 0UL;
            _chasers[i].VelocityXZ = Vector2.Zero;
        }
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != FirstActionId && (RepeatActionId == 0u || cast.ActionId != RepeatActionId))
            return;

        var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        for (var i = _count - 1; i >= 0; i--)
        {
            var matchBySource = _chasers[i].SourceId != 0UL && _chasers[i].SourceId == caster.EntityId;
            var nearChaser = _chasers[i].HasChaserPos && Vector2.DistanceSquared(_chasers[i].ChaserPosXZ, pos) <= 9f;
            var nearTarget = _chasers[i].HasTargetPos && Vector2.DistanceSquared(_chasers[i].TargetPosXZ, pos) <= 9f;
            if (!matchBySource && _chasers[i].TargetId != cast.TargetEntityId && !nearChaser && !nearTarget)
                continue;
            _chasers[i].ChaserPosXZ = pos;
            _chasers[i].HasChaserPos = true;
            _chasers[i].HitsRemaining--;
            if (_chasers[i].HitsRemaining <= 0)
                RemoveAt(i);
            else
                _chasers[i].NextHitSec = nowSec + IntervalSec;
            return;
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _chasers[i].NextHitSec + (IntervalSec * 2f))
            {
                RemoveAt(i);
                continue;
            }
            if (world.TryFindActor(_chasers[i].TargetId, out var target) && !target.IsDead)
            {
                if (_chasers[i].HasTargetPos && world.DeltaSec > 1e-4f)
                {
                    var rawVel = (target.PosXZ - _chasers[i].TargetPosXZ) / world.DeltaSec;
                    var speedSq = rawVel.LengthSquared();
                    if (speedSq < MinTrackedSpeedSq)
                        _chasers[i].VelocityXZ = Vector2.Zero;
                    else if (speedSq > MaxTrackedSpeedYalmsPerSec * MaxTrackedSpeedYalmsPerSec)
                        _chasers[i].VelocityXZ = rawVel * (MaxTrackedSpeedYalmsPerSec / MathF.Sqrt(speedSq));
                    else
                        _chasers[i].VelocityXZ = rawVel;
                }
                else if (!_chasers[i].HasTargetPos)
                {
                    _chasers[i].VelocityXZ = Vector2.Zero;
                }

                _chasers[i].TargetPosXZ = target.PosXZ;
                _chasers[i].HasTargetPos = true;

                // 仅在纯随人落圈（无步进距离且无独立实体源）或尚未记录追踪源起点时同步 ChaserPosXZ；
                // 步进追踪球严格分离 ChaserPosXZ 与 TargetPosXZ，避免每帧把危险圆心覆盖到玩家脚下。
                var isSteppingChaser = MoveDistanceYalms > 0f || _chasers[i].SourceId != 0UL;
                if (!isSteppingChaser || !_chasers[i].HasChaserPos)
                {
                    _chasers[i].ChaserPosXZ = target.PosXZ;
                    _chasers[i].HasChaserPos = true;
                }
            }
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var preSnapshot = MathF.Min(PreSnapshotSec, IntervalSec * 0.5f);
        var selfId = world.Player.EntityId;
        for (var i = 0; i < _count; i++)
        {
            ref readonly var c = ref _chasers[i];
            if (c.HitsRemaining <= 0)
                continue;

            var ownerKey = c.SourceId != 0UL ? c.SourceId : c.TargetId;
            var id = FirstActionId ^ unchecked((uint)ownerKey);
            var certainty = c.TargetId == selfId || c.TargetId == 0UL ? HazardCertainty.DeterministicStatic : HazardCertainty.AllyOwnedDynamic;
            var isSteppingChaser = MoveDistanceYalms > 0f || c.SourceId != 0UL;
            var chaserOrigin = c.HasChaserPos ? c.ChaserPosXZ : c.TargetPosXZ;
            var futureActionId = RepeatActionId != 0u ? RepeatActionId : FirstActionId;

            if (isSteppingChaser && MoveDistanceYalms > 0f)
            {
                // 步进追踪波：沿 ChaserPosXZ -> TargetPosXZ 按 MoveDistanceYalms 递推；
                // 首个已结算脉冲之后，当前即将命中的脉冲为 +1 步，后续脉冲依次再前推。
                var alreadyExplodedFirst = c.HitsRemaining < NumHits;
                var immediateStepCount = alreadyExplodedFirst ? 1 : 0;
                var immediatePos = StepTowardTarget(chaserOrigin, c.TargetPosXZ, c.HasTargetPos, MoveDistanceYalms * immediateStepCount);
                var currentActionId = alreadyExplodedFirst ? futureActionId : FirstActionId;

                if (c.NextHitSec > world.NowSec)
                {
                    var currentStartSec = MathF.Max(world.NowSec, c.NextHitSec - preSnapshot);
                    var currentSpec = BuildChaserSpec(immediatePos, currentStartSec, c.NextHitSec, certainty, c.TargetId, id, currentActionId);
                    sink.SubmitHazard(in currentSpec);
                }

                var futureSteps = Math.Min(MaxFutureSteps, c.HitsRemaining - 1);
                for (var step = 1; step <= futureSteps; step++)
                {
                    var hitSec = c.NextHitSec + (IntervalSec * step);
                    if (hitSec <= world.NowSec)
                        continue;

                    var startSec = MathF.Max(world.NowSec, hitSec - preSnapshot);
                    var predictedPos = StepTowardTarget(immediatePos, c.TargetPosXZ, c.HasTargetPos, MoveDistanceYalms * step);
                    var futureId = unchecked(id ^ ((uint)step * 2654435761u));
                    var futureSpec = BuildChaserSpec(predictedPos, startSec, hitSec, certainty, c.TargetId, futureId, futureActionId);

                    // +1 步同步提交为主危险与未来前瞻，驱使求解器主动拉距风筝而非停在当前圆边半步外。
                    if (step == 1)
                        sink.SubmitHazard(in futureSpec);
                    sink.SubmitFutureHazard(in futureSpec);
                }

                // 高速自身追踪波（速度 >= 3.5 y/s）：发射必交疾跑窗口与顺/逆时针贴边切向风筝引导。
                if (c.TargetId == selfId && (MoveDistanceYalms / IntervalSec) >= FastChaserSpeedThresholdYps)
                {
                    EmitFastSelfChaserKiteHints(in world, sink, id, immediatePos, c.NextHitSec, c.HitsRemaining);
                }
                continue;
            }

            if (c.NextHitSec > world.NowSec)
            {
                var currentStartSec = MathF.Max(world.NowSec, c.NextHitSec - preSnapshot);
                var currentSpec = BuildChaserSpec(chaserOrigin, currentStartSec, c.NextHitSec, certainty, c.TargetId, id, FirstActionId);
                sink.SubmitHazard(in currentSpec);
            }

            var nonStepFuture = Math.Min(MaxFutureSteps, c.HitsRemaining - 1);
            if (nonStepFuture <= 0)
                continue;

            var useVelocityLead = c.TargetId != selfId && c.VelocityXZ.LengthSquared() > 1e-4f;
            for (var step = 1; step <= nonStepFuture; step++)
            {
                var hitSec = c.NextHitSec + (IntervalSec * step);
                if (hitSec <= world.NowSec)
                    continue;

                var startSec = MathF.Max(world.NowSec, hitSec - preSnapshot);
                var deltaMove = useVelocityLead
                    ? c.VelocityXZ * MathF.Min(IntervalSec * step, MaxLeadSec)
                    : Vector2.Zero;
                var predictedPos = chaserOrigin + deltaMove;
                var futureId = unchecked(id ^ ((uint)step * 2654435761u));
                var futureSpec = BuildChaserSpec(predictedPos, startSec, hitSec, certainty, c.TargetId, futureId, futureActionId);
                sink.SubmitFutureHazard(in futureSpec);
            }
        }
    }

    private static Vector2 StepTowardTarget(Vector2 origin, Vector2 target, bool hasTarget, float maxStepDist)
    {
        if (!hasTarget || maxStepDist <= 1e-4f)
            return origin;
        var toTarget = target - origin;
        var distSq = toTarget.LengthSquared();
        if (distSq <= 1e-6f)
            return origin;
        var dist = MathF.Sqrt(distSq);
        if (dist <= maxStepDist)
            return target;
        return origin + (toTarget * (maxStepDist / dist));
    }

    private void EmitFastSelfChaserKiteHints(
        in EncounterWorldView world,
        IMechanicSink sink,
        uint id,
        Vector2 chaserPos,
        float nextHitSec,
        int hitsRemaining)
    {
        var windowEnd = MathF.Max(world.NowSec + 1.0f, nextHitSec + IntervalSec);
        sink.SubmitSprintWindow(new SprintWindowSpec
        {
            WindowId = id,
            Priority = SprintPriority.MandatoryHard,
            StartSec = world.NowSec,
            EndSec = windowEnd,
            MinDistanceYalms = MoveDistanceYalms * Math.Min(hitsRemaining, 4),
            ReasonCode = "chasing_aoe_kite"
        });

        var playerPos = world.Player.PosXZ;
        var arena = world.Arena.ToArenaBounds();
        var preferCw = Module.ActiveStrategy.PreferClockwise;
        Vector2 kiteTarget;
        if (!arena.IsUnbounded)
        {
            var arenaRadius = arena.Param1 > 1.0f ? arena.Param1 : 15f;
            var rimRadius = MathF.Max(2.0f, arenaRadius - 2.0f);
            var fromCenter = playerPos - arena.Center;
            var distFromCenter = fromCenter.Length();
            Vector2 awayFromChaser = playerPos - chaserPos;
            if (awayFromChaser.LengthSquared() <= 1e-4f)
                awayFromChaser = distFromCenter > 1e-4f ? fromCenter : new Vector2(1f, 0f);
            awayFromChaser = Vector2.Normalize(awayFromChaser);

            if (distFromCenter < rimRadius * 0.65f)
            {
                // 尚在场中时先沿远离追踪球的方向切入外圈风筝环。
                var radialAngle = MathF.Atan2(awayFromChaser.X, awayFromChaser.Y);
                var cwSign = preferCw ? 1f : -1f;
                var targetAngle = radialAngle + (cwSign * 0.25f);
                kiteTarget = arena.Center + (MechanicsMath.DirectionFromFacing(targetAngle) * rimRadius);
            }
            else
            {
                // 已在外圈时沿攻略顺/逆时针切向继续贴边绕圈；若该切向迎头撞向追踪球则反向。
                var curAngle = MathF.Atan2(fromCenter.X, fromCenter.Y);
                var cwSign = preferCw ? 1f : -1f;
                var preferredPt = arena.Center + (MechanicsMath.DirectionFromFacing(curAngle + (cwSign * PerimeterKiteArcStepRad)) * rimRadius);
                var altPt = arena.Center + (MechanicsMath.DirectionFromFacing(curAngle - (cwSign * PerimeterKiteArcStepRad)) * rimRadius);
                var prefStep = preferredPt - playerPos;
                var prefDot = prefStep.LengthSquared() > 1e-4f ? Vector2.Dot(Vector2.Normalize(prefStep), awayFromChaser) : 0f;
                kiteTarget = prefDot < -0.35f ? altPt : preferredPt;
            }

            kiteTarget = arena.ClampInside(kiteTarget, applyPlayerInset: true, extraMargin: 1.0f);
        }
        else
        {
            var away = playerPos - chaserPos;
            var awayUnit = away.LengthSquared() > 1e-4f ? Vector2.Normalize(away) : new Vector2(1f, 0f);
            kiteTarget = playerPos + (awayUnit * MathF.Max(RadiusYalms + 3.0f, MoveDistanceYalms * 2.5f));
        }

        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.PointAnchor,
            TargetXZ = kiteTarget,
            RadiusYalms = 2.0f,
            DeadbandYalms = 2.0f,
            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
            Weight = 4.0f,
            StartSec = world.NowSec,
            EndSec = windowEnd,
            IsMandatory = false
        });
    }

    private HazardSpec BuildChaserSpec(Vector2 center, float startSec, float endSec, HazardCertainty certainty, ulong ownerId, uint id, uint actionId) =>
        Shape switch
        {
            HazardShape.Donut => HazardSpec.Donut(center, Param2, RadiusYalms, startSec, endSec, certainty, ownerId, id, dangerWeight: 2f, actionId: actionId),
            HazardShape.Rect => HazardSpec.Rect(center, 0f, RadiusYalms, Param2, startSec, endSec, certainty: certainty, ownerEntityId: ownerId, id: id, dangerWeight: 2f, actionId: actionId),
            HazardShape.Cross => HazardSpec.Cross(center, 0f, RadiusYalms, Param2, startSec, endSec, certainty, ownerId, id, dangerWeight: 2f, actionId: actionId),
            _ => HazardSpec.Circle(center, RadiusYalms, startSec, endSec, certainty, ownerId, id, dangerWeight: 2f, isTrailingWave: true, actionId: actionId)
        };

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_chasers, index + 1, _chasers, index, remaining);
        _chasers[--_count] = default;
    }
}
