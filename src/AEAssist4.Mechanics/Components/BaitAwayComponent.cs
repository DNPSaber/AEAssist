using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>引导远离（BaitAway）组件（零堆分配）：支持 Cast/Icon/Tether 触发、可选死刑提示与障碍物保护。</summary>
public sealed class BaitAwayComponent : EncounterComponent
{
    /// <summary>最大并发引导目标数。</summary>
    public const int MaxBaits = 8;

    private const float SnapshotWindowSec = 0.35f;
    private const float SimultaneousCastClearWindowSec = 0.6f;

    [Flags]
    private enum BaitTriggerKind : byte
    {
        None = 0,
        Cast = 1,
        Icon = 2,
        Tether = 4
    }

    private struct BaitEntry
    {
        public ulong SourceId;
        public ulong TargetId;
        public float StartSec;
        public float EndSec;
        public BaitTriggerKind TriggerMask;
        public bool IsUntethered;
    }

    private readonly BaitEntry[] _baits = new BaitEntry[MaxBaits];
    private int _count;
    private readonly uint[] _protectObstacleDataIds;
    private readonly uint[] _skipCoveredByActionIds;
    private readonly float _skipCoveringRadiusYalms;
    private readonly uint[] _iconIds;
    private readonly bool _centerAtTarget;
    private readonly PartyBitMask _forbiddenPlayers;
    private readonly Vector2 _offset;
    private readonly float? _customRotationRad;
    private readonly int _maxCasts;
    private readonly bool _expandBaitCone;

    /// <summary>构造引导远离组件。</summary>
    public BaitAwayComponent(
        EncounterModule module,
        HazardShape shape,
        float param1,
        float param2 = 0f,
        uint actionId = 0u,
        uint iconId = 0u,
        uint tetherId = 0u,
        bool isTankBuster = false,
        uint[]? protectObstacleDataIds = null,
        uint[]? skipCoveredByActionIds = null,
        float skipCoveringRadiusYalms = 5f,
        float defaultDurationSec = 5f,
        bool centerAtTarget = false,
        PartyBitMask forbiddenPlayers = default,
        Vector2 offset = default,
        float? customRotationRad = null,
        int maxCasts = MaxBaits,
        uint[]? iconIds = null,
        bool expandBaitCone = false,
        float untetherGraceSec = 0f)
        : base(module)
    {
        Shape = shape;
        Param1 = MathF.Max(0.5f, param1);
        Param2 = MathF.Max(0f, param2);
        ActionId = actionId;
        IconId = iconId;
        _iconIds = iconIds ?? [];
        TetherId = tetherId;
        IsTankBuster = isTankBuster;
        _protectObstacleDataIds = protectObstacleDataIds ?? [];
        _skipCoveredByActionIds = skipCoveredByActionIds ?? [];
        _skipCoveringRadiusYalms = skipCoveringRadiusYalms;
        DefaultDurationSec = MathF.Max(0.5f, defaultDurationSec);
        UntetherGraceSec = MathF.Max(0f, untetherGraceSec);
        _centerAtTarget = centerAtTarget;
        _forbiddenPlayers = forbiddenPlayers;
        _offset = offset;
        _customRotationRad = customRotationRad;
        _maxCasts = Math.Clamp(maxCasts, 1, MaxBaits);
        _expandBaitCone = expandBaitCone;
    }

    /// <summary>引导形状。</summary>
    public HazardShape Shape { get; }
    /// <summary>主尺寸（半径/长度）。</summary>
    public float Param1 { get; }
    /// <summary>次尺寸（半角弧度/半宽）。</summary>
    public float Param2 { get; }
    /// <summary>触发动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>触发头顶标点 ID。</summary>
    public uint IconId { get; }
    /// <summary>头标只标明引导目标时，用这个 DataId 查找施法者。</summary>
    public uint IconSourceDataId { get; init; }
    /// <summary>触发连线 ID。</summary>
    public uint TetherId { get; }
    /// <summary>是否为死刑引导。</summary>
    public bool IsTankBuster { get; }
    /// <summary>默认持续秒数。</summary>
    public float DefaultDurationSec { get; }
    /// <summary>断线后宽限保留秒数（0 表示立即清除，&gt;0 用于防断线包早于 ActionEffect 结算）。</summary>
    public float UntetherGraceSec { get; }

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_baits, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
        if (IconId != 0u)
            sink.RegisterOwnedHeadmarkerId(IconId);
        for (var i = 0; i < _iconIds.Length; i++)
        {
            if (_iconIds[i] != 0u)
                sink.RegisterOwnedHeadmarkerId(_iconIds[i]);
        }
        if (TetherId != 0u)
            sink.RegisterOwnedTetherId(TetherId);
    }

    private bool MatchesIcon(uint iconId)
    {
        if (iconId == 0u)
            return false;
        if (IconId != 0u && IconId == iconId)
            return true;
        for (var i = 0; i < _iconIds.Length; i++)
        {
            if (_iconIds[i] == iconId)
                return true;
        }
        return false;
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId)
            return;
        var tgt = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        AddBait(caster.EntityId, tgt, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec, BaitTriggerKind.Cast);
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId)
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_baits[i].SourceId == caster.EntityId)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId)
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if ((_baits[i].TriggerMask & BaitTriggerKind.Cast) != 0 && _baits[i].SourceId == caster.EntityId)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByActor(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByActor(actor.EntityId);

    private void RemoveByActor(ulong actorId)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_baits[i].SourceId == actorId || _baits[i].TargetId == actorId)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (!MatchesIcon(iconId) || targetEntityId == 0UL)
            return;

        // Headmarker 事件的 ActorObjectId 常是被点名队员而非 Boss，绝不把被点名队员记为施法者。
        var sourceId = IconSourceDataId != 0u || actor.EntityId == targetEntityId || IsPartyLikeActor(in actor)
            ? 0UL
            : actor.EntityId;
        AddBait(sourceId, targetEntityId, nowSec, nowSec + DefaultDurationSec, BaitTriggerKind.Icon);
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId)
            return;

        // 结算事件可能指向被波及的队员：即使 60Hz Update 已提前绑定 SourceId，也仅清除精确目标与近同步（<=0.6s）条目，保留错峰后续目标。
        for (var i = _count - 1; i >= 0; i--)
        {
            var sourceId = _baits[i].SourceId;
            var nearSimultaneous = _baits[i].EndSec <= nowSec + SimultaneousCastClearWindowSec;
            var targetMatches = cast.TargetEntityId == 0UL
                ? nearSimultaneous
                : (_baits[i].TargetId == cast.TargetEntityId || nearSimultaneous);

            bool matches;
            if (sourceId != 0UL)
            {
                matches = sourceId == caster.EntityId && targetMatches;
            }
            else if (IconSourceDataId != 0u)
            {
                matches = caster.DataId == IconSourceDataId && targetMatches;
            }
            else
            {
                matches = targetMatches;
            }
            if (matches)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (TetherId == 0u || tether.TetherId != TetherId)
            return;

        // 处理「队员 → Boss」反向连线，保证引导原点在敌方、目标在队员。
        if (IsPartyLikeActor(in source) && tether.TargetEntityId != 0UL)
            AddBait(tether.TargetEntityId, source.EntityId, nowSec, nowSec + DefaultDurationSec, BaitTriggerKind.Tether);
        else
            AddBait(source.EntityId, tether.TargetEntityId, nowSec, nowSec + DefaultDurationSec, BaitTriggerKind.Tether);
    }

    /// <inheritdoc />
    public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (TetherId == 0u || (tether.TetherId != 0u && tether.TetherId != TetherId))
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            // 仅清除连线触发的引导，防止 TetherBroken(TetherId=0) 跨源误清头标/咏唱引导。
            if ((_baits[i].TriggerMask & BaitTriggerKind.Tether) == 0)
                continue;

            var directMatch = _baits[i].SourceId == source.EntityId
                && (tether.TargetEntityId == 0UL || _baits[i].TargetId == tether.TargetEntityId);
            var reverseMatch = _baits[i].TargetId == source.EntityId
                && (tether.TargetEntityId == 0UL || _baits[i].SourceId == tether.TargetEntityId);
            if (directMatch || reverseMatch)
            {
                if (UntetherGraceSec > 0f)
                {
                    var lingerEnd = nowSec + UntetherGraceSec;
                    if (!_baits[i].IsUntethered || lingerEnd < _baits[i].EndSec)
                        _baits[i].EndSec = MathF.Min(_baits[i].StartSec + DefaultDurationSec, lingerEnd);
                    _baits[i].IsUntethered = true;
                    continue;
                }
                RemoveAt(i);
            }
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            ref var bait = ref _baits[i];
            if (world.NowSec > bait.EndSec + 0.15f)
            {
                RemoveAt(i);
                continue;
            }

            // 防止连线触发时 source 为 stub 未识别出小队身份，补做一次反向交换。
            if (bait.SourceId != 0UL
                && bait.SourceId != bait.TargetId
                && world.TryFindPartySlot(bait.SourceId, out _)
                && !world.TryFindPartySlot(bait.TargetId, out _))
            {
                (bait.SourceId, bait.TargetId) = (bait.TargetId, bait.SourceId);
            }

            if (bait.SourceId != 0UL)
                continue;

            if (IconSourceDataId != 0u)
            {
                // 只绑定一次，小怪阶段无法选中的首领也能施法。
                foreach (ref readonly var actor in world.Actors)
                {
                    if (actor.DataId != IconSourceDataId || !actor.IsAlive)
                        continue;
                    bait.SourceId = actor.EntityId;
                    break;
                }
            }
            // IconSourceDataId == 0 时保持 SourceId 为 0UL，避免把头标引导预绑死到 PrimaryBoss.EntityId
            // 导致匿名 Helper 施放结算 ActionEffect 时 OnEventCast 因 sourceId != caster.EntityId 漏清；
            // Emit 与 TryResolveDirectionalSource 会在渲染和定向引导时动态回退到 PrimaryBoss。
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var selfId = world.Player.EntityId;
        var primaryTriggerId = ActionId != 0u ? ActionId : (IconId != 0u ? IconId : (_iconIds.Length > 0 ? _iconIds[0] : TetherId));
        var limit = Math.Min(_count, _maxCasts);
        for (var i = 0; i < limit; i++)
        {
            ref readonly var b = ref _baits[i];
            if (world.TryFindPartySlot(b.TargetId, out var tgtSlot) && _forbiddenPlayers.Has(tgtSlot))
                continue;
            if (b.SourceId != 0UL
                && b.SourceId != b.TargetId
                && world.TryFindActor(b.SourceId, out var boundSrc)
                && boundSrc.IsDead)
            {
                continue;
            }

            if (IsTankBuster)
            {
                var tbMask = world.TryFindPartySlot(b.TargetId, out var tbSlot) ? PartyBitMask.FromSlot(tbSlot) : PartyBitMask.Empty;
                var hintSourceId = b.SourceId != 0UL
                    ? b.SourceId
                    : (IconSourceDataId == 0u && world.HasPrimaryBoss && world.PrimaryBoss.IsAlive && world.PrimaryBoss.EntityId != b.TargetId
                        ? world.PrimaryBoss.EntityId
                        : 0UL);
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = hintSourceId,
                    TargetEntityId = b.TargetId,
                    TargetPartyMask = tbMask,
                    ActionOrStatusId = primaryTriggerId,
                    TriggerAtSec = b.EndSec,
                    Severity = 4,
                    HintCode = "bait_tankbuster"
                });
            }

            var startSec = MathF.Max(world.NowSec, b.EndSec - SnapshotWindowSec);
            if (b.TargetId == selfId)
            {
                if (_protectObstacleDataIds.Length > 0)
                {
                    ObstacleProtectionHelper.EmitCircleProtectionZones(
                        in world, sink, _protectObstacleDataIds, Param1,
                        startSec, b.EndSec, primaryTriggerId ^ 0x54000000u,
                        _skipCoveredByActionIds, _skipCoveringRadiusYalms,
                        actionId: ActionId);
                }
                else if (!_centerAtTarget && Shape is HazardShape.Rect or HazardShape.Cone)
                {
                    TryEmitSelfDirectionalPullAwayGoal(in world, sink, in b, selfId);
                }
                continue;
            }

            if (!world.TryFindActor(b.TargetId, out var target) || target.IsDead)
                continue;

            var id = primaryTriggerId ^ unchecked((uint)b.TargetId);
            // 局部圆形死刑引导由非坦克成员主动提前远离；定向扇形/直线死刑引导在坦克跑位拉向期间会大幅扫场，保持 AllyOwnedDynamic 交由 SRD 评估。
            var certainty = IsTankBuster && Shape == HazardShape.Circle
                ? HazardCertainty.DeterministicStatic
                : HazardCertainty.AllyOwnedDynamic;
            if (Shape == HazardShape.Circle)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ + _offset, Param1, startSec, b.EndSec,
                    certainty, b.TargetId, id, dangerWeight: 2f, actionId: ActionId));
            }
            else if (_centerAtTarget)
            {
                var facing = _customRotationRad ?? target.FacingRad;
                var halfAngle = _expandBaitCone && Shape == HazardShape.Cone ? MathF.Min(MathF.PI, Param2 + 0.08f) : Param2;
                var origin = target.PosXZ + _offset;
                var spec = Shape == HazardShape.Rect
                    ? HazardSpec.Rect(origin, facing, Param1, Param2, startSec, b.EndSec, certainty: certainty, ownerEntityId: b.TargetId, id: id, actionId: ActionId)
                    : HazardSpec.Cone(origin, facing, Param1, halfAngle, startSec, b.EndSec, certainty: certainty, ownerEntityId: b.TargetId, id: id, actionId: ActionId);
                sink.SubmitHazard(in spec);
            }
            else
            {
                EncounterActor src = default;
                var hasSrc = false;
                if (b.SourceId != 0UL && b.SourceId != b.TargetId)
                {
                    if (!world.TryFindActor(b.SourceId, out var foundSrc) || foundSrc.IsDead)
                        continue;
                    if (IconSourceDataId != 0u && foundSrc.DataId != IconSourceDataId)
                        continue;
                    src = foundSrc;
                    hasSrc = true;
                }
                else if (IconSourceDataId == 0u
                    && world.HasPrimaryBoss
                    && world.PrimaryBoss.IsAlive
                    && world.PrimaryBoss.EntityId != b.TargetId)
                {
                    src = world.PrimaryBoss;
                    hasSrc = true;
                }

                // 缺失合法敌方施法者或起终点重合时跳过，避免从被点名队员脚下发射退化扇形/直线。
                if (!hasSrc
                    || src.EntityId == target.EntityId
                    || Vector2.DistanceSquared(src.PosXZ, target.PosXZ) <= 1e-6f)
                {
                    continue;
                }

                var facing = _customRotationRad ?? MechanicsMath.FacingBetween(src.PosXZ, target.PosXZ);
                var halfAngle = _expandBaitCone && Shape == HazardShape.Cone ? MathF.Min(MathF.PI, Param2 + 0.08f) : Param2;
                var origin = src.PosXZ + _offset;
                var directionalId = id ^ unchecked((uint)src.EntityId);
                var spec = Shape == HazardShape.Rect
                    ? HazardSpec.Rect(origin, facing, Param1, Param2, startSec, b.EndSec, certainty: certainty, ownerEntityId: b.TargetId, id: directionalId, actionId: ActionId)
                    : HazardSpec.Cone(origin, facing, Param1, halfAngle, startSec, b.EndSec, certainty: certainty, ownerEntityId: b.TargetId, id: directionalId, actionId: ActionId);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private void TryEmitSelfDirectionalPullAwayGoal(
        in EncounterWorldView world,
        IMechanicSink sink,
        in BaitEntry bait,
        ulong selfId)
    {
        if (!TryResolveDirectionalSource(in world, in bait, selfId, out var src))
            return;

        var selfPos = world.Player.PosXZ;
        var origin = src.PosXZ + _offset;
        var distToSrc = Vector2.Distance(origin, selfPos);
        if (distToSrc <= 1e-3f)
            return;

        var currentHits = CountAlliesHitByDirectionalBeam(in world, origin, selfPos, selfId);
        if (currentHits == 0)
            return;

        // 仅当当前定向直线/扇形引导正劈向队友时，给出非强制（SoftDrift）偏转锚点将激光拉离人群，
        // 保持 IsMandatory = false，绝不与生存避险危险区或硬约束产生冲突。
        var arena = world.Arena.ToArenaBounds();
        var minOrbit = MathF.Max(2.5f, src.HitboxRadius + 1.5f);
        var orbitRadius = Math.Clamp(distToSrc, minOrbit, MathF.Max(minOrbit, MathF.Min(distToSrc + 1.5f, 12f)));
        var baseFacing = MechanicsMath.FacingBetween(origin, selfPos);

        const int SampleCount = 12;
        var bestHits = currentHits;
        var bestMoveDist = float.PositiveInfinity;
        var bestPoint = selfPos;
        var foundBetter = false;

        for (var k = 1; k < SampleCount; k++)
        {
            var angle = baseFacing + (k * (MechanicsMath.TwoPi / SampleCount));
            var dir = MechanicsMath.DirectionFromFacing(angle);
            var rawCand = origin + (dir * orbitRadius);
            var cand = arena.IsUnbounded ? rawCand : arena.ClampInside(rawCand, applyPlayerInset: true, extraMargin: 0.5f);
            if (Vector2.DistanceSquared(origin, cand) <= 0.25f)
                continue;

            var hits = CountAlliesHitByDirectionalBeam(in world, origin, cand, selfId);
            if (hits >= bestHits && (hits > bestHits || !foundBetter))
                continue;

            var moveDist = Vector2.Distance(selfPos, cand);
            if (hits < bestHits || moveDist < bestMoveDist - 0.1f)
            {
                bestHits = hits;
                bestMoveDist = moveDist;
                bestPoint = cand;
                foundBetter = true;
            }
        }

        if (!foundBetter || bestHits >= currentHits)
            return;

        var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.PointAnchor,
            TargetXZ = bestPoint,
            RadiusYalms = 1.5f,
            DeadbandYalms = 1.5f,
            TargetPartyMask = selfMask,
            Weight = 1.5f,
            StartSec = world.NowSec,
            EndSec = bait.EndSec,
            IsMandatory = false
        });
    }

    private bool TryResolveDirectionalSource(
        in EncounterWorldView world,
        in BaitEntry bait,
        ulong targetId,
        out EncounterActor src)
    {
        src = default;
        if (bait.SourceId != 0UL && bait.SourceId != targetId)
        {
            if (!world.TryFindActor(bait.SourceId, out var foundSrc) || foundSrc.IsDead)
                return false;
            if (IconSourceDataId != 0u && foundSrc.DataId != IconSourceDataId)
                return false;
            src = foundSrc;
            return true;
        }

        if (IconSourceDataId == 0u
            && world.HasPrimaryBoss
            && world.PrimaryBoss.IsAlive
            && world.PrimaryBoss.EntityId != targetId)
        {
            src = world.PrimaryBoss;
            return true;
        }

        return false;
    }

    private int CountAlliesHitByDirectionalBeam(
        in EncounterWorldView world,
        Vector2 origin,
        Vector2 aimTarget,
        ulong selfId)
    {
        var facing = _customRotationRad ?? MechanicsMath.FacingBetween(origin, aimTarget);
        var forward = MechanicsMath.DirectionFromFacing(facing);
        var halfAngle = _expandBaitCone && Shape == HazardShape.Cone ? MathF.Min(MathF.PI, Param2 + 0.08f) : Param2;
        var rectHalfWidthPad = Param2 + 1.0f;
        var coneHalfAnglePad = MathF.Min(MathF.PI, halfAngle + 0.12f);

        var hits = 0;
        var party = world.Party;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var ally = ref party[i];
            if (ally.EntityId == 0UL || ally.EntityId == selfId || ally.IsDead)
                continue;

            var delta = ally.PosXZ - origin;
            var distSq = delta.LengthSquared();
            if (distSq <= 1e-6f)
                continue;

            if (Shape == HazardShape.Rect)
            {
                var along = Vector2.Dot(delta, forward);
                if (along < 0f || along > Param1)
                    continue;
                var perp = MathF.Abs((delta.X * forward.Y) - (delta.Y * forward.X));
                if (perp <= rectHalfWidthPad)
                    hits++;
            }
            else
            {
                if (distSq > Param1 * Param1)
                    continue;
                var allyFacing = MechanicsMath.FacingBetween(origin, ally.PosXZ);
                var angDiff = MathF.Abs(MechanicsMath.WrapAngleRad(allyFacing - facing));
                if (angDiff <= coneHalfAnglePad)
                    hits++;
            }
        }

        return hits;
    }

    private static bool IsPartyLikeActor(in EncounterActor actor) =>
        !actor.IsHostile
        && (actor.PartySlot >= 0
            || actor.IsPlayer
            || actor.IsNpcBuddy
            || actor.Category == CombatEntityCategory.PartyMember);

    private void AddBait(ulong sourceId, ulong targetId, float startSec, float endSec, BaitTriggerKind triggerKind)
    {
        if (targetId == 0UL)
            return;

        // 按 (SourceId, TargetId) 去重，保留不同敌方实体同时点名同一队员的多条引导；
        // 兼容未绑定 sourceId==0 与 Icon/Cast 合并，以及连线 stub 反向纠偏。
        for (var i = 0; i < _count; i++)
        {
            var existingSource = _baits[i].SourceId;
            var existingTarget = _baits[i].TargetId;

            if (existingTarget == targetId
                && (existingSource == sourceId
                    || (sourceId != 0UL && existingSource == 0UL)
                    || (sourceId == 0UL && existingSource != 0UL)))
            {
                if (sourceId != 0UL)
                    _baits[i].SourceId = sourceId;
                var mergingCastOntoIconOnly = triggerKind == BaitTriggerKind.Cast
                    && _baits[i].TriggerMask == BaitTriggerKind.Icon;
                if (mergingCastOntoIconOnly || endSec > _baits[i].EndSec)
                    _baits[i].EndSec = endSec;
                _baits[i].TriggerMask |= triggerKind;
                if (triggerKind == BaitTriggerKind.Tether)
                    _baits[i].IsUntethered = false;
                return;
            }

            if (triggerKind == BaitTriggerKind.Tether
                && sourceId != 0UL
                && existingSource == targetId
                && existingTarget == sourceId)
            {
                _baits[i].SourceId = sourceId;
                _baits[i].TargetId = targetId;
                if (endSec > _baits[i].EndSec)
                    _baits[i].EndSec = endSec;
                _baits[i].TriggerMask |= triggerKind;
                _baits[i].IsUntethered = false;
                return;
            }
        }

        if (_count >= MaxBaits)
            return;
        _baits[_count++] = new BaitEntry
        {
            SourceId = sourceId,
            TargetId = targetId,
            StartSec = startSec,
            EndSec = endSec,
            TriggerMask = triggerKind
        };
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_baits, index + 1, _baits, index, remaining);
        _baits[--_count] = default;
    }
}
