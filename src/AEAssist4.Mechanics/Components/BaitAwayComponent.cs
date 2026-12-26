namespace AEAssist4.Mechanics;

/// <summary>引导远离（BaitAway）组件（零堆分配）：支持 Cast/Icon/Tether 触发、可选死刑提示与障碍物保护。</summary>
public sealed class BaitAwayComponent : EncounterComponent
{
    /// <summary>最大并发引导目标数。</summary>
    public const int MaxBaits = 8;

    private const float SnapshotWindowSec = 0.35f;

    private struct BaitEntry
    {
        public ulong SourceId;
        public ulong TargetId;
        public float StartSec;
        public float EndSec;
    }

    private readonly BaitEntry[] _baits = new BaitEntry[MaxBaits];
    private int _count;
    private readonly uint[] _protectObstacleDataIds;
    private readonly uint[] _skipCoveredByActionIds;
    private readonly float _skipCoveringRadiusYalms;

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
        float defaultDurationSec = 5f)
        : base(module)
    {
        Shape = shape;
        Param1 = MathF.Max(0.5f, param1);
        Param2 = MathF.Max(0f, param2);
        ActionId = actionId;
        IconId = iconId;
        TetherId = tetherId;
        IsTankBuster = isTankBuster;
        _protectObstacleDataIds = protectObstacleDataIds ?? [];
        _skipCoveredByActionIds = skipCoveredByActionIds ?? [];
        _skipCoveringRadiusYalms = skipCoveringRadiusYalms;
        DefaultDurationSec = MathF.Max(0.5f, defaultDurationSec);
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
    /// <summary>触发连线 ID。</summary>
    public uint TetherId { get; }
    /// <summary>是否为死刑引导。</summary>
    public bool IsTankBuster { get; }
    /// <summary>默认持续秒数。</summary>
    public float DefaultDurationSec { get; }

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
        if (TetherId != 0u)
            sink.RegisterOwnedTetherId(TetherId);
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId)
            return;
        var tgt = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        AddBait(caster.EntityId, tgt, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec);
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
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (IconId != 0u && iconId == IconId)
            AddBait(actor.EntityId, targetEntityId, nowSec, nowSec + DefaultDurationSec);
    }

    /// <inheritdoc />
    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (TetherId != 0u && tether.TetherId == TetherId)
            AddBait(source.EntityId, tether.TargetEntityId, nowSec, nowSec + DefaultDurationSec);
    }

    /// <inheritdoc />
    public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (TetherId == 0u || (tether.TetherId != 0u && tether.TetherId != TetherId))
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_baits[i].SourceId == source.EntityId)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _baits[i].EndSec + 0.15f)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var selfId = world.Player.EntityId;
        for (var i = 0; i < _count; i++)
        {
            ref readonly var b = ref _baits[i];
            if (IsTankBuster)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = b.SourceId,
                    TargetEntityId = b.TargetId,
                    ActionOrStatusId = ActionId != 0u ? ActionId : IconId,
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
                        startSec, b.EndSec, (ActionId != 0u ? ActionId : IconId) ^ 0x54000000u,
                        _skipCoveredByActionIds, _skipCoveringRadiusYalms);
                }
                continue;
            }

            if (!world.TryFindActor(b.TargetId, out var target) || target.IsDead)
                continue;

            var id = (ActionId != 0u ? ActionId : IconId) ^ unchecked((uint)b.TargetId);
            // 局部圆形死刑引导由非坦克成员主动提前远离；定向扇形/直线死刑引导在坦克跑位拉向期间会大幅扫场，保持 AllyOwnedDynamic 交由 SRD 评估。
            var certainty = IsTankBuster && Shape == HazardShape.Circle
                ? HazardCertainty.DeterministicStatic
                : HazardCertainty.AllyOwnedDynamic;
            if (Shape == HazardShape.Circle)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ, Param1, startSec, b.EndSec,
                    certainty, b.TargetId, id, dangerWeight: 2f, actionId: ActionId));
            }
            else if (world.TryFindActor(b.SourceId, out var src))
            {
                var facing = MechanicsMath.FacingBetween(src.PosXZ, target.PosXZ);
                var spec = Shape == HazardShape.Rect
                    ? HazardSpec.Rect(src.PosXZ, facing, Param1, Param2, startSec, b.EndSec, certainty: certainty, ownerEntityId: b.TargetId, id: id, actionId: ActionId)
                    : HazardSpec.Cone(src.PosXZ, facing, Param1, Param2, startSec, b.EndSec, certainty: certainty, ownerEntityId: b.TargetId, id: id, actionId: ActionId);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private void AddBait(ulong sourceId, ulong targetId, float startSec, float endSec)
    {
        if (targetId == 0UL || _count >= MaxBaits)
            return;
        _baits[_count++] = new BaitEntry { SourceId = sourceId, TargetId = targetId, StartSec = startSec, EndSec = endSec };
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_baits, index + 1, _baits, index, remaining);
        _baits[--_count] = default;
    }
}
