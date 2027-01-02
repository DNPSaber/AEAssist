using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 纯 C# ECS 副本脚本基类：通过声明式 <see cref="DutyEcsBuilder"/> 蓝图驱动内置 <see cref="MechWorld"/>，
/// 支持直接事件派发即时折叠 <see cref="EncounterModule.CurrentBounds"/> 与按帧推进 S1–S8 管线。
/// </summary>
public abstract class EcsEncounterModule : EncounterModule, IEcsEncounterScript
{
    private const int MaxPendingEvents = 512;

    private readonly DutyEcsBlueprint _blueprint;
    private readonly MechWorld _mechWorld = new();
    private readonly MechPipeline _ecsPipeline;
    private readonly MechEvent[] _pendingEvents = new MechEvent[MaxPendingEvents];
    private readonly ActorSeed[] _actorScratch = new ActorSeed[MechWorld.MaxActors];
    private int _pendingEventCount;
    private float _lastPlayerY;

    /// <summary>构造纯 C# ECS 副本模块。</summary>
    protected EcsEncounterModule(ArenaBoundsSpec defaultBounds)
        : base(defaultBounds)
    {
        var builder = DutyEcsBuilder.Create(GetType().Name, 0u).BaseArena(defaultBounds);
        BuildBlueprint(builder);
        _blueprint = builder.Build();
        _ecsPipeline = new MechPipeline(_blueprint);
        if (_blueprint.CombatHints.Count > 0)
            ActivatePersistentComponent(new CombatHintsComponent(this, [.. _blueprint.CombatHints]));
    }

    /// <inheritdoc />
    protected override void OnInitializeComponents()
    {
        if (_blueprint.CombatHints.Count > 0)
            ActivatePersistentComponent(new CombatHintsComponent(this, [.. _blueprint.CombatHints]));
    }

    /// <summary>子类覆写以声明副本蓝图（事实表、触发规则、地砖、选敌规则与可选逃生舱转换器）。</summary>
    protected abstract void BuildBlueprint(DutyEcsBuilder builder);

    /// <inheritdoc />
    public abstract string DutyKey { get; }

    /// <inheritdoc />
    public abstract uint TerritoryId { get; }

    /// <inheritdoc />
    public DutyEcsBlueprint Blueprint => _blueprint;

    /// <inheritdoc />
    public MechWorld MechWorld => _mechWorld;

    /// <inheritdoc />
    public virtual void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    /// <inheritdoc />
    public virtual void AttachStrategyCatalog(DutyStrategyCatalog? catalog, DutyWaymarksDocument? waymarks = null) =>
        AttachExternalStrategyCatalog(catalog, waymarks);

    /// <inheritdoc />
    public override void ResetRun()
    {
        _mechWorld.ResetRun();
        _pendingEventCount = 0;
        _lastPlayerY = 0f;
        base.ResetRun();
        _mechWorld.EffectiveArenaBounds = DefaultBounds;
        ArenaCompositionSystem.Run(_mechWorld, _blueprint);
        CurrentBounds = _mechWorld.EffectiveArenaBounds;
    }

    /// <inheritdoc />
    public override void ResetTransientCombatState()
    {
        _mechWorld.ResetRun();
        _pendingEventCount = 0;
        base.ResetTransientCombatState();
        _mechWorld.EffectiveArenaBounds = DefaultBounds;
        ArenaCompositionSystem.Run(_mechWorld, _blueprint);
        CurrentBounds = _mechWorld.EffectiveArenaBounds;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        _mechWorld.NowSec = world.NowSec;
        _mechWorld.PlayerEntityId = world.Player.EntityId;
        _mechWorld.PlayerSlot = world.PlayerSlot >= 0 ? (byte)world.PlayerSlot : (byte)255;
        _mechWorld.PlayerPos = world.Player.PositionYalms;
        _lastPlayerY = world.Player.PositionYalms.Y;

        var actorCount = 0;
        var actors = world.Actors;
        for (var i = 0; i < actors.Length && actorCount < _actorScratch.Length; i++)
        {
            ref readonly var a = ref actors[i];
            if (a.EntityId == 0UL)
                continue;
            _actorScratch[actorCount++] = new ActorSeed
            {
                EntityId = a.EntityId,
                DataId = a.DataId,
                PosXZ = a.PosXZ,
                PosY = a.PositionYalms.Y,
                FacingRad = a.FacingRad,
                CurrentHp = a.CurrentHp,
                MaxHp = a.MaxHp,
                PartySlot = a.PartySlot >= 0 ? (byte)a.PartySlot : (byte)255,
                IsDead = a.IsDead,
                IsHostile = a.IsHostile,
                IsTargetable = a.IsTargetable,
                IsCasting = a.IsCasting,
                CastActionId = a.CastActionId,
                CastRemainingSec = a.ResolveRemainingSecOrCast
            };
        }

        _ecsPipeline.Step(_mechWorld, _actorScratch.AsSpan(0, actorCount), _pendingEvents.AsSpan(0, _pendingEventCount));
        _pendingEventCount = 0;
        CurrentBounds = _mechWorld.EffectiveArenaBounds;

        base.Update(in world);
    }

    /// <inheritdoc />
    protected override void RestoreDefaultArenaBounds()
    {
        for (var i = _mechWorld.ArenaModifiers.Count - 1; i >= 0; i--)
            _mechWorld.MarkDestroyBySlot(_mechWorld.ArenaModifiers.DenseToSlot[i]);
        _mechWorld.FlushDestroyQueue();
        for (var g = 0; g < _mechWorld.TileGridCount; g++)
        {
            _mechWorld.TileGrids[g].WarnMask = 0u;
            _mechWorld.TileGrids[g].BrokenMask = 0u;
        }
        _mechWorld.DegradedVoidzoneMask = 0u;
        _mechWorld.EffectiveArenaBounds = DefaultBounds;
        ArenaCompositionSystem.Run(_mechWorld, _blueprint);
        base.RestoreDefaultArenaBounds();
        CurrentBounds = _mechWorld.EffectiveArenaBounds;
    }

    /// <inheritdoc />
    internal override bool HasSiblingCastHandlerForAction(uint actionId, EncounterComponent exclude)
    {
        if (base.HasSiblingCastHandlerForAction(actionId, exclude))
            return true;
        if (actionId == 0u || !_blueprint.TryFindAction(actionId, out var fact))
            return false;
        var rules = _blueprint.TriggerRules;
        for (var i = 0; i < rules.Count; i++)
        {
            var r = rules[i];
            if (r.OnEvent == MechEventKind.CastStarted
                && r.MatchTag == fact.SemanticTag
                && r.Action is TriggerActionKind.SpawnHazard or TriggerActionKind.SpawnDelayedWave)
            {
                return true;
            }
        }
        return false;
    }

    /// <inheritdoc />
    public override void SetArenaModifier(
        ushort modifierId,
        short priority,
        ArenaModifierOp op,
        in ArenaBoundsSpec bounds,
        float requiredPlayerYBelow = float.NaN)
    {
        _mechWorld.PlayerPos = new Vector3(_mechWorld.PlayerPos.X, _lastPlayerY, _mechWorld.PlayerPos.Z);
        TriggerRuleSystem.UpsertArenaModifier(_mechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
        _mechWorld.FlushDestroyQueue();
        ArenaCompositionSystem.Run(_mechWorld, _blueprint);
        CurrentBounds = _mechWorld.EffectiveArenaBounds;
    }

    /// <inheritdoc />
    public override void ClearArenaModifier(ushort modifierId)
    {
        var existing = _mechWorld.ArenaModifiers.FindByModifierId(modifierId);
        if (existing < 0)
            return;
        _mechWorld.PlayerPos = new Vector3(_mechWorld.PlayerPos.X, _lastPlayerY, _mechWorld.PlayerPos.Z);
        _mechWorld.MarkDestroyBySlot(_mechWorld.ArenaModifiers.DenseToSlot[existing]);
        _mechWorld.FlushDestroyQueue();
        ArenaCompositionSystem.Run(_mechWorld, _blueprint);
        CurrentBounds = _mechWorld.EffectiveArenaBounds;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);

        var ownedActions = _mechWorld.OwnedActionIds;
        for (var i = 0; i < ownedActions.Length; i++)
            sink.RegisterOwnedActionId(ownedActions[i]);
        var ownedIcons = _mechWorld.OwnedIconIds;
        for (var i = 0; i < ownedIcons.Length; i++)
            sink.RegisterOwnedHeadmarkerId(ownedIcons[i]);
        var ownedTethers = _mechWorld.OwnedTetherIds;
        for (var i = 0; i < ownedTethers.Length; i++)
            sink.RegisterOwnedTetherId(ownedTethers[i]);

        base.Emit(in world, sink);

        var hz = _mechWorld.Hazards;
        for (var i = 0; i < hz.Count; i++)
        {
            if (hz.Source[i] == MechRuleSource.AutoSense)
                continue;
            sink.SubmitHazard(new HazardSpec
            {
                Id = hz.HazardId[i],
                ActionId = hz.ActionId[i],
                Shape = hz.Shape[i],
                Certainty = hz.Certainty[i],
                OriginXZ = hz.OriginXZ[i],
                SecondaryXZ = hz.SecondaryXZ[i],
                FacingRad = hz.FacingRad[i],
                Param1 = hz.Param1[i],
                Param2 = hz.Param2[i],
                Param3 = hz.Param3[i],
                OwnerEntityId = hz.OwnerEntityId[i],
                TargetPartyMask = PartyBitMask.All8,
                StartSec = hz.StartSec[i],
                EndSec = hz.EndSec[i],
                DangerWeight = hz.DangerWeight[i],
                BlocksKnockbackTransit = (hz.Flags[i] & 2) != 0
            });
        }

        if (_mechWorld.ActiveSpecialMode != WorldSpecialMode.None)
        {
            var kind = _mechWorld.ActiveSpecialMode switch
            {
                WorldSpecialMode.Pyretic => KinematicsKind.Pyretic,
                WorldSpecialMode.NoMovement => KinematicsKind.Acceleration,
                _ => KinematicsKind.Freezing
            };
            var startSec = _mechWorld.ActiveSpecialStartSec > 0f ? _mechWorld.ActiveSpecialStartSec : world.NowSec;
            var endSec = float.IsFinite(_mechWorld.ActiveSpecialEndSec) && _mechWorld.ActiveSpecialEndSec >= startSec
                ? _mechWorld.ActiveSpecialEndSec
                : world.NowSec + 1.0f;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = kind,
                OriginXZ = world.Player.PosXZ,
                StartSec = startSec,
                EndSec = endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }

        var targets = _mechWorld.EffectiveTargets;
        if (targets.ForbidAll)
        {
            sink.SubmitPriorityTarget(new PriorityTargetSpec { Kind = PriorityTargetKind.Forbidden, Priority = 1000 });
        }
        else
        {
            for (var i = 0; i < targets.Count; i++)
            {
                var entry = targets.Entries[i];
                var kind = entry.Kind == TargetDirectiveKind.Forbidden
                    ? PriorityTargetKind.Forbidden
                    : PriorityTargetKind.FocusAdd;
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = entry.EntityId,
                    DataId = entry.DataId,
                    Kind = kind,
                    Priority = entry.Priority
                });
            }
        }
    }

    /// <inheritdoc />
    protected override void OnEcsDispatch(in MechEvent ev)
    {
        if (_pendingEventCount < _pendingEvents.Length)
            _pendingEvents[_pendingEventCount++] = ev;

        // 场地修改器事件立即应用并折叠 CurrentBounds，保证直接 Dispatch* 后的单测断言立即可见。
        if (ev.Kind is MechEventKind.DirectorUpdate
            or MechEventKind.MapEffect
            or MechEventKind.CastStarted
            or MechEventKind.CastFinished
            or MechEventKind.ActorDeath
            or MechEventKind.ActorDestroyed)
        {
            _mechWorld.PlayerPos = new Vector3(_mechWorld.PlayerPos.X, _lastPlayerY, _mechWorld.PlayerPos.Z);
            if (TriggerRuleSystem.ApplySingleEvent(_mechWorld, _blueprint, in ev, arenaModifierOnly: true))
            {
                _mechWorld.FlushDestroyQueue();
                ArenaCompositionSystem.Run(_mechWorld, _blueprint);
                CurrentBounds = _mechWorld.EffectiveArenaBounds;
            }
        }
    }
}
