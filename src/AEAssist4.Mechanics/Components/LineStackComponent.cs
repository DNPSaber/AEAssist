using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 直线分摊（LineStack）组件（零堆分配）：
/// 由头顶标点或咏唱触发；当本地玩家为被点名者且配置了受保护障碍物时，
/// 在每个存活障碍物后方发射锥形排斥阴影防止直线激光击毁岩石（如 D121 <c>RayOfLightning</c>）。
/// </summary>
public sealed class LineStackComponent : EncounterComponent
{
    private const float SnapshotWindowSec = 0.35f;

    private bool _active;
    private ulong _sourceId;
    private ulong _targetId;
    private float _startSec;
    private float _endSec;
    private readonly uint[] _protectObstacleDataIds;
    private readonly uint[] _skipCoveredByActionIds;
    private readonly float _skipCoveringRadiusYalms;
    private int _castsRemaining;

    /// <summary>构造直线分摊组件。</summary>
    public LineStackComponent(
        EncounterModule module,
        uint iconId,
        uint resolveActionId,
        float lengthYalms = 50f,
        float halfWidthYalms = 2.5f,
        float durationSec = 6.2f,
        uint[]? protectObstacleDataIds = null,
        uint[]? skipCoveredByActionIds = null,
        float skipCoveringRadiusYalms = 5f,
        uint castActionId = 0u,
        int maxCasts = 1,
        int minStackSize = 0,
        bool markerIsFinalTarget = true)
        : base(module)
    {
        IconId = iconId;
        ResolveActionId = resolveActionId;
        CastActionId = castActionId;
        LengthYalms = MathF.Max(5f, lengthYalms);
        HalfWidthYalms = MathF.Max(0.5f, halfWidthYalms);
        DurationSec = MathF.Max(0.5f, durationSec);
        _protectObstacleDataIds = protectObstacleDataIds ?? [];
        _skipCoveredByActionIds = skipCoveredByActionIds ?? [];
        _skipCoveringRadiusYalms = skipCoveringRadiusYalms;
        MaxCasts = Math.Max(1, maxCasts);
        MinStackSize = Math.Max(0, minStackSize);
        MarkerIsFinalTarget = markerIsFinalTarget;
    }

    /// <summary>头顶标点 ID。</summary>
    public uint IconId { get; }
    /// <summary>结算动作 ID。</summary>
    public uint ResolveActionId { get; }
    /// <summary>可选咏唱触发动作 ID。</summary>
    public uint CastActionId { get; }
    /// <summary>直线长度。</summary>
    public float LengthYalms { get; }
    /// <summary>直线半宽。</summary>
    public float HalfWidthYalms { get; }
    /// <summary>持续秒数。</summary>
    public float DurationSec { get; }
    /// <summary>最大连续结算次数。</summary>
    public int MaxCasts { get; }
    /// <summary>最小分摊人数。</summary>
    public int MinStackSize { get; }
    /// <summary>头顶标点目标是否为最终目标（false 时表示头标在施法起点或需按施法方向修正）。</summary>
    public bool MarkerIsFinalTarget { get; }
    /// <summary>剩余结算次数。</summary>
    public int CastsRemaining => _castsRemaining;
    /// <summary>当前是否活跃。</summary>
    public bool IsStackActive => _active;

    /// <inheritdoc />
    public override void Reset()
    {
        _active = false;
        _sourceId = 0UL;
        _targetId = 0UL;
        _castsRemaining = 0;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (IconId != 0u)
            sink.RegisterOwnedHeadmarkerId(IconId);
        if (ResolveActionId != 0u)
            sink.RegisterOwnedActionId(ResolveActionId);
        if (CastActionId != 0u)
            sink.RegisterOwnedActionId(CastActionId);
    }

    /// <inheritdoc />
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (IconId == 0u || iconId != IconId || targetEntityId == 0UL)
            return;
        // 同一目标已由咏唱绑定的施法者保持不变；新头标事件清除残留旧 _sourceId 且绝不把被点名队员记为施法者。
        var preserveSource = _active && _sourceId != 0UL && _targetId == targetEntityId;
        _active = true;
        if (!preserveSource)
            _sourceId = actor.EntityId == targetEntityId || IsPartyLikeActor(in actor) ? 0UL : actor.EntityId;
        _targetId = targetEntityId;
        _startSec = nowSec;
        _endSec = nowSec + DurationSec;
        _castsRemaining = MaxCasts;
    }

    private static bool IsPartyLikeActor(in EncounterActor actor) =>
        !actor.IsHostile
        && (actor.PartySlot >= 0
            || actor.IsPlayer
            || actor.IsNpcBuddy
            || actor.Category == CombatEntityCategory.PartyMember);

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (CastActionId == 0u || cast.ActionId != CastActionId)
            return;
        _active = true;
        _sourceId = caster.EntityId;
        _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        _startSec = nowSec;
        _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DurationSec;
        _castsRemaining = MaxCasts;
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (!_active || ResolveActionId == 0u || cast.ActionId != ResolveActionId)
            return;
        _castsRemaining--;
        if (_castsRemaining <= 0)
            _active = false;
        else
            _endSec = nowSec + DurationSec;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_active && world.NowSec > _endSec + 0.25f)
            _active = false;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active || _targetId == 0UL)
            return;

        Vector2 sourcePos;
        if (_sourceId != 0UL && world.TryFindActor(_sourceId, out var src))
            sourcePos = src.PosXZ;
        else if (world.HasPrimaryBoss)
            sourcePos = world.PrimaryBoss.PosXZ;
        else
            return;

        var isSelfTarget = _targetId == world.Player.EntityId;
        EncounterActor target = default;
        if (isSelfTarget)
        {
            if (world.Player.IsDead)
                return;
        }
        else if (!world.TryFindActor(_targetId, out target) || target.IsDead)
        {
            return;
        }

        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.PersonalDamage,
            TargetEntityId = _targetId,
            TargetPartyMask = PartyBitMask.All8,
            ActionOrStatusId = ResolveActionId != 0u ? ResolveActionId : (CastActionId != 0u ? CastActionId : IconId),
            TriggerAtSec = MathF.Max(world.NowSec, _endSec),
            Severity = 3,
            HintCode = "line_stack_soak"
        });

        if (isSelfTarget)
        {
            if (_protectObstacleDataIds.Length > 0)
            {
                var protectStart = MathF.Max(world.NowSec, _endSec - SnapshotWindowSec);
                ObstacleProtectionHelper.EmitLineStackProtectionCones(
                    in world, sink, sourcePos, _protectObstacleDataIds, HalfWidthYalms, LengthYalms * 2f,
                    protectStart, _endSec, (ResolveActionId != 0u ? ResolveActionId : IconId) ^ 0x53000000u,
                    _skipCoveredByActionIds, _skipCoveringRadiusYalms,
                    actionId: 0u);
            }

            Span<ulong> selfExcluded = [world.Player.EntityId];
            if (StackGatherHelper.TryResolveSelfLineStackTarget(
                    in world,
                    sourcePos,
                    HalfWidthYalms,
                    LengthYalms,
                    out var gatherCenter,
                    out var minAlong,
                    excludedEntityIds: selfExcluded))
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.LineStack,
                    OriginXZ = sourcePos,
                    TargetXZ = gatherCenter,
                    RadiusYalms = MathF.Max(1f, HalfWidthYalms),
                    LengthYalms = LengthYalms,
                    MinAlongYalms = minAlong,
                    TargetEntityId = 0UL,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
            return;
        }

        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.LineStack,
            OriginXZ = sourcePos,
            TargetXZ = target.PosXZ,
            RadiusYalms = MathF.Max(1f, HalfWidthYalms),
            LengthYalms = LengthYalms,
            MinAlongYalms = 1.5f,
            TargetEntityId = _targetId,
            TargetPartyMask = PartyBitMask.All8,
            Weight = 5f,
            StartSec = _startSec,
            EndSec = _endSec,
            IsMandatory = true
        });
    }
}
