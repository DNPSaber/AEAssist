using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>同心扩散/收缩环（ConcentricAoeComponent）组件（零堆分配，支持圆→月环1→月环2…序列并向 <c>SubmitFutureHazard</c> 发射后续 1~2 环）。</summary>
public sealed class ConcentricAoeComponent : EncounterComponent
{
    private const int MaxFutureSteps = 2;
    private const float PreSnapshotSec = 0.35f;

    private readonly uint[] _actionIds;
    private readonly float[] _innerRadii;
    private readonly float[] _outerRadii;
    private readonly float _intervalSec;
    private readonly bool _reverseOrder;
    private int _currentIndex = -1;
    private ulong _casterId;
    private bool _hasAdvanced;
    private Vector2 _centerXZ;
    private float _nextHitSec;

    /// <summary>构造同心扩散/收缩环组件。</summary>
    public ConcentricAoeComponent(
        EncounterModule module,
        uint[] actionIds,
        float[] innerRadii,
        float[] outerRadii,
        float intervalSec = 2f,
        bool reverseOrder = false)
        : base(module)
    {
        _actionIds = actionIds ?? [];
        _innerRadii = innerRadii ?? [];
        _outerRadii = outerRadii ?? [];
        _intervalSec = MathF.Max(0.2f, intervalSec);
        _reverseOrder = reverseOrder;
    }

    /// <summary>当前激活环序号（-1 表示未激活）。</summary>
    public int CurrentStepIndex => _currentIndex;

    /// <inheritdoc />
    public override void Reset()
    {
        _currentIndex = -1;
        _casterId = 0UL;
        _hasAdvanced = false;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        for (var i = 0; i < _actionIds.Length; i++)
        {
            if (_actionIds[i] != 0u)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_actionIds.Length == 0 || cast.ActionId != _actionIds[0])
            return;
        _casterId = caster.EntityId;
        _hasAdvanced = false;
        _centerXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        _currentIndex = _reverseOrder ? _actionIds.Length - 1 : 0;
        _nextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_currentIndex >= 0
            && !_hasAdvanced
            && _actionIds.Length > 0
            && cast.ActionId == _actionIds[0]
            && (_casterId == 0UL || caster.EntityId == _casterId))
        {
            _currentIndex = -1;
            _casterId = 0UL;
        }
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_currentIndex < 0 || _currentIndex >= _actionIds.Length)
            return;
        if (cast.ActionId != _actionIds[_currentIndex])
            return;

        _hasAdvanced = true;
        _currentIndex += _reverseOrder ? -1 : 1;
        if (_currentIndex < 0 || _currentIndex >= _actionIds.Length)
        {
            _currentIndex = -1;
            _casterId = 0UL;
            _hasAdvanced = false;
        }
        else
            _nextHitSec = nowSec + _intervalSec;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_currentIndex >= 0 && world.NowSec > _nextHitSec + (_intervalSec * 2f))
        {
            _currentIndex = -1;
            _casterId = 0UL;
            _hasAdvanced = false;
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_currentIndex < 0 || _currentIndex >= _outerRadii.Length)
            return;

        var preSnapshot = MathF.Min(PreSnapshotSec, _intervalSec * 0.5f);
        if (_nextHitSec > world.NowSec)
        {
            var inner = _currentIndex < _innerRadii.Length ? _innerRadii[_currentIndex] : 0f;
            var outer = _outerRadii[_currentIndex];
            var actionId = _currentIndex < _actionIds.Length ? _actionIds[_currentIndex] : 0u;
            var id = actionId != 0u ? actionId : 8400u;
            var startSec = MathF.Max(world.NowSec, _nextHitSec - preSnapshot);
            var spec = inner > 0.05f
                ? HazardSpec.Donut(_centerXZ, inner, outer, startSec, _nextHitSec, id: id, actionId: actionId)
                : HazardSpec.Circle(_centerXZ, outer, startSec, _nextHitSec, id: id, actionId: actionId);
            sink.SubmitHazard(in spec);
        }

        var stepDir = _reverseOrder ? -1 : 1;
        for (var step = 1; step <= MaxFutureSteps; step++)
        {
            var nextIdx = _currentIndex + (stepDir * step);
            if (nextIdx < 0 || nextIdx >= _outerRadii.Length || (_actionIds.Length > 0 && nextIdx >= _actionIds.Length))
                break;

            var hitSec = _nextHitSec + (_intervalSec * step);
            if (hitSec <= world.NowSec)
                continue;

            var nextInner = nextIdx < _innerRadii.Length ? _innerRadii[nextIdx] : 0f;
            var nextOuter = _outerRadii[nextIdx];
            if (nextOuter <= 0.05f || nextOuter <= nextInner + 0.05f)
                continue;

            var startSec = MathF.Max(world.NowSec, hitSec - preSnapshot);
            var nextActionId = nextIdx < _actionIds.Length ? _actionIds[nextIdx] : 0u;
            var nextId = nextActionId != 0u
                ? nextActionId
                : unchecked(8400u + (uint)nextIdx);
            var futureSpec = nextInner > 0.05f
                ? HazardSpec.Donut(_centerXZ, nextInner, nextOuter, startSec, hitSec, id: nextId, actionId: nextActionId)
                : HazardSpec.Circle(_centerXZ, nextOuter, startSec, hitSec, id: nextId, actionId: nextActionId);
            sink.SubmitFutureHazard(in futureSpec);
        }
    }
}
