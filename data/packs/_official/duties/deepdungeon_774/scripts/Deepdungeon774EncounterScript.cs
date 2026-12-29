using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon774;

/// <summary>
/// Generated from BossModReborn CFC 546 for duty 'deepdungeon_774' (Territory 774).
/// </summary>
public sealed class Deepdungeon774EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_774";
    public const uint MapTerritoryId = 774u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(-300f, -300f),
        24.5f,
        0f,
        [ArenaCutout.Rect(new Vector2(-299.839f, -325.43f), 20f, 1.25f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon774EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD70Kenko.cs
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 7f, actionId: 12206u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 12207u, 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 12203u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 12205u, HazardShape.Cone, 15f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 12208u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
        ActivatePersistentComponent(new DevourBaitComponent(this));
        ActivatePersistentComponent(new InnerspaceVoidzoneComponent(this));
    }

    private sealed class DevourBaitComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint HoundActionId = 12206u;
        private const uint DevourActionId = 12204u;
        private const float ConeRange = 10f;
        private const float ConeHalfAngleRad = 0.7853982f;

        private bool _active;
        private ulong _casterId;
        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public override void Reset()
        {
            _active = false;
            _casterId = 0UL;
            _targetId = 0UL;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(DevourActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != HoundActionId)
                return;
            _active = true;
            _casterId = caster.EntityId;
            _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 3.1f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == DevourActionId)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.2f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL || _targetId == world.Player.EntityId)
                return;

            if (!world.TryFindActor(_casterId, out var caster) || !world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            var facing = MechanicsMath.FacingBetween(caster.PosXZ, target.PosXZ);
            sink.SubmitHazard(HazardSpec.Cone(
                caster.PosXZ, facing, ConeRange, ConeHalfAngleRad,
                _startSec, _endSec,
                certainty: HazardCertainty.AllyOwnedDynamic,
                ownerEntityId: caster.EntityId,
                id: DevourActionId));
        }
    }

    private sealed class InnerspaceVoidzoneComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint InnerspaceActionId = 12207u;
        private const uint DevourActionId = 12204u;
        private const uint UlulationActionId = 12208u;
        private const uint HoundIconId = 1u;
        private const uint VoidzoneDataId = 0x1E9829u;
        private const byte DespawnState = 7;
        private const float RadiusYalms = 3f;

        private bool _hasZone;
        private ulong _pendingZoneTargetId;
        private Vector2 _zonePosXZ;
        private float _zoneStartSec;
        private float _zoneEndSec;
        private ulong _targetEntityId;
        private bool _ululation;

        public override void Reset()
        {
            _hasZone = false;
            _pendingZoneTargetId = 0UL;
            _zonePosXZ = Vector2.Zero;
            _zoneStartSec = 0f;
            _zoneEndSec = 0f;
            _targetEntityId = 0UL;
            _ululation = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(HoundIconId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == InnerspaceActionId)
            {
                if (cast.HasLocation)
                {
                    _hasZone = true;
                    _pendingZoneTargetId = 0UL;
                    _zonePosXZ = cast.LocationXZ;
                }
                else
                {
                    _pendingZoneTargetId = cast.TargetEntityId;
                    _hasZone = false;
                }
                _zoneStartSec = nowSec;
                _zoneEndSec = nowSec + 7.2f;
            }
            else if (cast.ActionId == DevourActionId)
            {
                _targetEntityId = 0UL;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != VoidzoneDataId)
                return;
            _hasZone = true;
            _pendingZoneTargetId = 0UL;
            _zonePosXZ = actor.PosXZ;
            _zoneStartSec = nowSec;
            _zoneEndSec = nowSec + 60f;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == HoundIconId)
                _targetEntityId = targetEntityId;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == UlulationActionId)
                _ululation = true;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == UlulationActionId)
                _ululation = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pendingZoneTargetId != 0UL)
            {
                if (world.TryFindActor(_pendingZoneTargetId, out var target))
                {
                    _hasZone = true;
                    _zonePosXZ = target.PosXZ;
                }
                _pendingZoneTargetId = 0UL;
            }

            if (!_hasZone)
                return;

            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                if (actors[i].DataId != VoidzoneDataId)
                    continue;
                if (actors[i].EventState == DespawnState)
                    _hasZone = false;
                else
                    _zonePosXZ = actors[i].PosXZ;
                return;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_hasZone)
                return;

            if (world.Player.EntityId == _targetEntityId && !_ululation)
            {
                sink.SubmitHazard(HazardSpec.Donut(
                    _zonePosXZ, RadiusYalms, 60f, _zoneStartSec, _zoneEndSec,
                    id: 12207002u, actionId: InnerspaceActionId, dangerWeight: 1.5f,
                    targetPartyMask: world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _zonePosXZ,
                    RadiusYalms = RadiusYalms,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 1.0f,
                    IsMandatory = true,
                    StartSec = world.NowSec,
                    EndSec = _zoneEndSec
                });
            }
            else
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    _zonePosXZ, RadiusYalms, _zoneStartSec, _zoneEndSec,
                    id: 12207001u, actionId: InnerspaceActionId, dangerWeight: 1.5f));
            }
        }
    }
}
