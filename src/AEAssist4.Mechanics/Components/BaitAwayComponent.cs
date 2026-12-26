using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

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
    /// <summary>头标只标明引导目标时，用这个 DataId 查找施法者。</summary>
    public uint IconSourceDataId { get; init; }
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
        if (IconId == 0u || iconId != IconId || targetEntityId == 0UL)
            return;

        // Headmarker 事件的 ActorObjectId 常是被点名队员而非 Boss，绝不把被点名队员记为施法者。
        var sourceId = IconSourceDataId != 0u || actor.EntityId == targetEntityId || IsPartyLikeActor(in actor)
            ? 0UL
            : actor.EntityId;
        AddBait(sourceId, targetEntityId, nowSec, nowSec + DefaultDurationSec);
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId)
            return;

        // 结算事件可能指向被波及的队员，按施法者清除引导。
        for (var i = _count - 1; i >= 0; i--)
        {
            var sourceId = _baits[i].SourceId;
            var matches = IconSourceDataId != 0u
                ? (sourceId == 0UL ? caster.DataId == IconSourceDataId : sourceId == caster.EntityId)
                : (sourceId == 0UL || sourceId == caster.EntityId);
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
            AddBait(tether.TargetEntityId, source.EntityId, nowSec, nowSec + DefaultDurationSec);
        else
            AddBait(source.EntityId, tether.TargetEntityId, nowSec, nowSec + DefaultDurationSec);
    }

    /// <inheritdoc />
    public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (TetherId == 0u || (tether.TetherId != 0u && tether.TetherId != TetherId))
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_baits[i].SourceId == source.EntityId || _baits[i].TargetId == source.EntityId)
                RemoveAt(i);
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
            else if (world.HasPrimaryBoss && world.PrimaryBoss.IsAlive && world.PrimaryBoss.EntityId != bait.TargetId)
            {
                bait.SourceId = world.PrimaryBoss.EntityId;
            }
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
            else
            {
                EncounterActor src = default;
                var hasSrc = false;
                if (b.SourceId != 0UL
                    && b.SourceId != b.TargetId
                    && world.TryFindActor(b.SourceId, out var foundSrc)
                    && (IconSourceDataId == 0u || (!foundSrc.IsDead && foundSrc.DataId == IconSourceDataId)))
                {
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

                var facing = MechanicsMath.FacingBetween(src.PosXZ, target.PosXZ);
                var spec = Shape == HazardShape.Rect
                    ? HazardSpec.Rect(src.PosXZ, facing, Param1, Param2, startSec, b.EndSec, certainty: certainty, ownerEntityId: b.TargetId, id: id, actionId: ActionId)
                    : HazardSpec.Cone(src.PosXZ, facing, Param1, Param2, startSec, b.EndSec, certainty: certainty, ownerEntityId: b.TargetId, id: id, actionId: ActionId);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private static bool IsPartyLikeActor(in EncounterActor actor) =>
        actor.PartySlot >= 0
        || actor.IsPlayer
        || actor.IsNpcBuddy
        || actor.Category == CombatEntityCategory.PartyMember;

    private void AddBait(ulong sourceId, ulong targetId, float startSec, float endSec)
    {
        if (targetId == 0UL)
            return;

        // 同目标去重，避免 Icon + Cast 双触发产生两条重叠引导。
        for (var i = 0; i < _count; i++)
        {
            if (_baits[i].TargetId != targetId)
                continue;

            if (sourceId != 0UL)
                _baits[i].SourceId = sourceId;
            if (endSec > _baits[i].EndSec)
                _baits[i].EndSec = endSec;
            return;
        }

        if (_count >= MaxBaits)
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
