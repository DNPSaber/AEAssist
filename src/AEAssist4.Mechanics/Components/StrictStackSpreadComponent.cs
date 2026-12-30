using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 严格固定站位分散/分摊（StrictStackSpreadComponent）组件（零堆分配）：
/// 按确定性小队槽位（0..7）直接分配专属安全目的地坐标，避免求解器随意漂移造成连坐。
/// </summary>
public sealed class StrictStackSpreadComponent : EncounterComponent
{
    /// <summary>最大槽位数量。</summary>
    public const int MaxSlots = 8;

    private readonly Vector2[] _slotTargets = new Vector2[MaxSlots];
    private readonly bool[] _slotActive = new bool[MaxSlots];
    private readonly Vector2[] _positionTargets = new Vector2[9];
    private readonly bool[] _positionActive = new bool[9];
    private bool _active;
    private float _startSec;
    private float _endSec;

    /// <summary>构造严格固定站位组件。</summary>
    public StrictStackSpreadComponent(
        EncounterModule module,
        uint triggerActionId = 0u,
        float goalRadiusYalms = 1.5f,
        float defaultDurationSec = 6f,
        float weight = 7f)
        : base(module)
    {
        TriggerActionId = triggerActionId;
        GoalRadiusYalms = MathF.Max(0.5f, goalRadiusYalms);
        DefaultDurationSec = MathF.Max(0.5f, defaultDurationSec);
        Weight = MathF.Max(1f, weight);
    }

    /// <summary>触发动作 ID（0 表示由脚本手动启停）。</summary>
    public uint TriggerActionId { get; }
    /// <summary>站位判定半径。</summary>
    public float GoalRadiusYalms { get; }
    /// <summary>默认持续秒数。</summary>
    public float DefaultDurationSec { get; }
    /// <summary>目标权重。</summary>
    public float Weight { get; }
    /// <summary>当前是否处于激活状态。</summary>
    public bool IsPatternActive => _active;

    /// <summary>指定某个小队槽位（0..7）的确定性安全目标坐标。</summary>
    public void SetSlotDestination(int partySlot, Vector2 destinationXZ)
    {
        if ((uint)partySlot >= MaxSlots)
            return;
        _slotTargets[partySlot] = destinationXZ;
        _slotActive[partySlot] = true;
    }

    /// <summary>按确定性职能站位（MT..D4）指定专属安全目标坐标（优于易受进本顺序影响的 partySlot）。</summary>
    public void SetPositionDestination(PartyPosition position, Vector2 destinationXZ)
    {
        var idx = (int)position;
        if (position is < PartyPosition.MT or > PartyPosition.D4 || (uint)idx >= (uint)_positionTargets.Length)
            return;
        _positionTargets[idx] = destinationXZ;
        _positionActive[idx] = true;
    }

    /// <summary>手动激活当前站位模式。</summary>
    public void Activate(float nowSec, float durationSec = 0f)
    {
        _active = true;
        _startSec = nowSec;
        _endSec = nowSec + (durationSec > 0f ? durationSec : DefaultDurationSec);
    }

    /// <summary>手动停用当前站位模式。</summary>
    public void Deactivate() => _active = false;

    /// <summary>清空全部槽位目的地并停用。</summary>
    public override void Reset()
    {
        _active = false;
        _startSec = 0f;
        _endSec = 0f;
        Array.Clear(_slotActive, 0, _slotActive.Length);
        Array.Clear(_slotTargets, 0, _slotTargets.Length);
        Array.Clear(_positionActive, 0, _positionActive.Length);
        Array.Clear(_positionTargets, 0, _positionTargets.Length);
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (TriggerActionId != 0u)
            sink.RegisterOwnedActionId(TriggerActionId);
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (TriggerActionId == 0u || cast.ActionId != TriggerActionId)
            return;
        _active = true;
        _startSec = nowSec;
        _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (TriggerActionId != 0u && cast.ActionId == TriggerActionId)
            _active = false;
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (TriggerActionId != 0u && cast.ActionId == TriggerActionId)
            _active = false;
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
        if (!_active)
            return;
        var posIdx = (int)world.Player.PartyPosition;
        var slot = world.PlayerSlot;
        Vector2 targetXZ;
        if (world.Player.PartyPosition is >= PartyPosition.MT and <= PartyPosition.D4 && _positionActive[posIdx])
        {
            targetXZ = _positionTargets[posIdx];
        }
        else if ((uint)slot < MaxSlots && _slotActive[slot])
        {
            targetXZ = _slotTargets[slot];
        }
        else
        {
            return;
        }

        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.PointAnchor,
            TargetXZ = targetXZ,
            RadiusYalms = GoalRadiusYalms,
            TargetPartyMask = (uint)slot < MaxSlots ? PartyBitMask.FromSlot(slot) : PartyBitMask.All8,
            Weight = Weight,
            StartSec = _startSec,
            EndSec = _endSec,
            DeadbandYalms = MathF.Min(0.5f, GoalRadiusYalms * 0.5f),
            IsMandatory = true
        });
    }
}
