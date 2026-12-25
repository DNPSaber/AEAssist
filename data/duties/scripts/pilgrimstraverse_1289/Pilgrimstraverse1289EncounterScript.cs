using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Pilgrimstraverse1289;

/// <summary>
/// Generated from BossModReborn CFC 1040 for duty 'pilgrimstraverse_1289' (Territory 1289).
/// </summary>
public sealed class Pilgrimstraverse1289EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "pilgrimstraverse_1289";
    public const uint MapTerritoryId = 1289u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Pilgrimstraverse1289EncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(-300f, -300f), 20f, 20f, MathF.PI * 0.25f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/DeepDungeon/PilgrimsTraverse/DD90Malacoda.cs
        ActivatePersistentComponent(new SkinflayerKnockbackComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44257u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43796u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44262u, HazardShape.Cone, 35f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44250u, HazardShape.Cone, 30f, 2.3561945f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44251u, HazardShape.Cone, 30f, 2.3561945f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44268u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class SkinflayerKnockbackComponent : EncounterComponent
    {
        private const uint AidSkinflayer = 44266u;
        private const float KnockbackDistance = 30f;
        private static readonly Vector2 ArenaCenter = new(-300f, -300f);

        private bool _active;
        private Vector2 _originXZ;
        private float _directionRad;
        private float _startSec;
        private float _endSec;

        public SkinflayerKnockbackComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSkinflayer);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSkinflayer)
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _directionRad = cast.RotationRad;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSkinflayer)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.1f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _originXZ,
                DirectionRad = _directionRad,
                DistanceYalms = KnockbackDistance,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = false,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            if (!world.HasKnockbackImmunity(world.Player.EntityId))
            {
                // Keep player positioned near the upwind corner of the 19y rotated square.
                var kbDir = MechanicsMath.DirectionFromFacing(_directionRad);
                var safeTarget = ArenaCenter - (kbDir * 16f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = safeTarget,
                    RadiusYalms = 3f,
                    Weight = 7f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    DeadbandYalms = 1f,
                    IsMandatory = true
                });
            }
        }
    }
}
