using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 视线遮挡（LoS）掩体 AoE 组件（零堆分配）：支持径向与矩形阴影、动态存活遮挡体 DataId 列表、
/// 可选 AnimState1/AnimState2/EventState 排除过滤与 MapEffect 门控。
/// </summary>
public sealed class LineOfSightAoeComponent : EncounterComponent
{
    private readonly uint[] _blockerDataIds;
    private readonly LineOfSightSegmentBlocker[] _segmentBlockers;
    private readonly byte? _excludeAnimState1;
    private readonly byte? _excludeAnimState2;
    private readonly byte? _excludeEventState;
    private readonly byte? _gateMapEffectIndex;
    private readonly uint? _gateMapEffectState;
    private readonly float _defaultDurationSec;
    private readonly float _halfWidthYalms;
    private readonly float _dangerWeight;
    private readonly bool _safeInsideHitbox;
    private readonly bool _blockersImpassable;
    private readonly LineOfSightMode _mode;

    private bool _active;
    private bool _mapEffectGateOpen;
    private ulong _casterId;
    private Vector2 _originXZ;
    private float _facingRad;
    private float _startSec;
    private float _endSec;

    /// <summary>构造视线遮挡 AoE 组件。</summary>
    public LineOfSightAoeComponent(
        EncounterModule module,
        uint actionId,
        float maxRangeYalms,
        uint[] blockerDataIds,
        LineOfSightMode mode = LineOfSightMode.Radial,
        float halfWidthYalms = 0f,
        bool safeInsideHitbox = false,
        bool blockersImpassable = true,
        byte? excludeAnimState1 = null,
        byte? excludeAnimState2 = null,
        byte? excludeEventState = null,
        byte? gateMapEffectIndex = null,
        uint? gateMapEffectState = null,
        float defaultDurationSec = 7f,
        float dangerWeight = 6f,
        LineOfSightSegmentBlocker[]? segmentBlockers = null)
        : base(module)
    {
        ActionId = actionId;
        MaxRangeYalms = MathF.Max(1f, maxRangeYalms);
        _blockerDataIds = blockerDataIds ?? [];
        _segmentBlockers = segmentBlockers ?? [];
        _mode = mode;
        _halfWidthYalms = halfWidthYalms;
        _safeInsideHitbox = safeInsideHitbox;
        _blockersImpassable = blockersImpassable;
        _excludeAnimState1 = excludeAnimState1;
        _excludeAnimState2 = excludeAnimState2;
        _excludeEventState = excludeEventState;
        _gateMapEffectIndex = gateMapEffectIndex;
        _gateMapEffectState = gateMapEffectState;
        _defaultDurationSec = MathF.Max(0.5f, defaultDurationSec);
        _dangerWeight = dangerWeight > 0f ? dangerWeight : 6f;
        _mapEffectGateOpen = !gateMapEffectIndex.HasValue;
    }

    /// <summary>触发动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>最大射程（雅尔姆）。</summary>
    public float MaxRangeYalms { get; }
    /// <summary>当前是否处于激活读条期。</summary>
    public bool IsCastActive => _active;

    /// <inheritdoc />
    public override void Reset()
    {
        _active = false;
        _casterId = 0UL;
        _mapEffectGateOpen = !_gateMapEffectIndex.HasValue;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void OnMapEffect(in MapEffectEvent mapEffect)
    {
        if (_gateMapEffectIndex is { } idx && mapEffect.Index == idx)
            _mapEffectGateOpen = !_gateMapEffectState.HasValue || mapEffect.State == _gateMapEffectState.Value;
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;

        _active = true;
        _casterId = caster.EntityId;
        _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        _facingRad = cast.RotationRad;
        _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + _defaultDurationSec;
        _startSec = MathF.Max(nowSec, _endSec - 0.35f);
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId)
            _active = false;
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId)
            _active = false;
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec)
    {
        if (_active && _casterId == actor.EntityId)
            _active = false;
    }

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        if (_active && _casterId == actor.EntityId)
            _active = false;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_active && world.NowSec > _endSec + 0.15f)
            _active = false;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active)
            return;

        var blockers = default(LineOfSightBlockerBuffer16);
        byte blockerCount = 0;
        var segBlockers = default(LineOfSightSegmentBlockerBuffer8);
        byte segBlockerCount = 0;

        if (_mapEffectGateOpen)
        {
            for (var i = 0; i < world.Actors.Length && blockerCount < LineOfSightShelterSpec.MaxBlockers; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (!ObstacleProtectionHelper.MatchesProtectedActor(
                    in actor, _blockerDataIds, _excludeAnimState1, _excludeAnimState2, _excludeEventState))
                {
                    continue;
                }

                blockers[blockerCount++] = new LineOfSightBlocker(actor.PosXZ, actor.HitboxRadius > 0.1f ? actor.HitboxRadius : 1.0f);
            }

            var segLimit = Math.Min(_segmentBlockers.Length, LineOfSightShelterSpec.MaxSegmentBlockers);
            for (var i = 0; i < segLimit; i++)
                segBlockers[segBlockerCount++] = _segmentBlockers[i];
        }

        var spec = new LineOfSightShelterSpec
        {
            Id = ActionId,
            Mode = _mode,
            OriginXZ = _originXZ,
            MaxRangeYalms = MaxRangeYalms,
            FacingRad = _facingRad,
            HalfWidthYalms = _halfWidthYalms,
            StartSec = _startSec,
            EndSec = _endSec,
            SafeInsideHitbox = _safeInsideHitbox,
            BlockersImpassable = _blockersImpassable,
            DangerWeight = _dangerWeight,
            OwnerEntityId = _casterId,
            TargetPartyMask = PartyBitMask.All8,
            Blockers = blockers,
            BlockerCount = blockerCount,
            SegmentBlockers = segBlockers,
            SegmentBlockerCount = segBlockerCount
        };
        sink.SubmitLineOfSightShelter(in spec);
    }
}
