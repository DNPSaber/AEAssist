using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon603;

/// <summary>
/// Generated from BossModReborn CFC 214 for duty 'deepdungeon_603' (Territory 603).
/// </summary>
public sealed class Deepdungeon603EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_603";
    public const uint MapTerritoryId = 603u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(-300f, -300f),
        24.256f,
        0f,
        [ArenaCutout.Rect(new Vector2(-300f, -325.134f), 20f, 1.55f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon603EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD160Todesritter.cs
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 3f, actionId: 7156u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7090u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 2000270u, dropActionId: 7155u, dropDurationSec: 3.0f, despawnEventState: 7));
        ActivatePersistentComponent(new CleaveComponent(this, 7179u, HazardShape.Cone, 11.92f, 0.7853982f, activeOnlyDuringCast: false));
        ActivatePersistentComponent(new ValfodrKbComponent(this));
    }

    private sealed class ValfodrKbComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint ValfodrActionId = 7156u;
        private const uint InfatuationActionId = 7090u;
        private const uint VoidzoneDataId = 2000270u;
        private const byte VoidzoneDespawnState = 7;

        private bool _active;
        private ulong _casterId;
        private ulong _targetId;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public override void Reset()
        {
            _active = false;
            _casterId = 0UL;
            _targetId = 0UL;
            _originXZ = Vector2.Zero;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(ValfodrActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != ValfodrActionId)
                return;
            _active = true;
            _casterId = caster.EntityId;
            _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            _originXZ = caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == ValfodrActionId)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;
            if (world.NowSec > _endSec + 0.15f)
            {
                _active = false;
                return;
            }
            if (_casterId != 0UL && world.TryFindActor(_casterId, out var caster))
                _originXZ = caster.PosXZ;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId != world.Player.EntityId)
                return;

            var targetMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _originXZ,
                DistanceYalms = 25f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = targetMask
            });

            var bossPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _originXZ;
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId == VoidzoneDataId && actor.EventState != VoidzoneDespawnState)
                {
                    EmitShadowCone(sink, bossPos, actor.PosXZ, 9f, targetMask, 7156100u ^ unchecked((uint)i));
                }
                else if (actor.IsCasting && actor.CastActionId == InfatuationActionId && !actor.IsDead)
                {
                    EmitShadowCone(sink, bossPos, actor.PosXZ, 7f, targetMask, 7156200u ^ unchecked((uint)i));
                }
            }
        }

        private void EmitShadowCone(IMechanicSink sink, Vector2 bossPos, Vector2 hazardPos, float hazardRadius, PartyBitMask targetMask, uint id)
        {
            var dist = Vector2.Distance(bossPos, hazardPos);
            if (dist <= hazardRadius + 0.01f)
                return;
            var facing = MechanicsMath.FacingBetween(bossPos, hazardPos);
            var halfAngle = MathF.Asin(Math.Clamp(hazardRadius / dist, 0f, 1f));
            sink.SubmitHazard(HazardSpec.Cone(
                bossPos, facing, 100f, halfAngle, _startSec, _endSec,
                certainty: HazardCertainty.DeterministicStatic, id: id, dangerWeight: 1.5f, targetPartyMask: targetMask, actionId: ValfodrActionId));
        }
    }
}
