using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07doomtrain;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1076 for duty 't07doomtrain' (Territory 1307).
/// </summary>
public sealed class T07doomtrainEncounterScript : EcsEncounterModule
{
    public const string Key = "t07doomtrain";
    public const uint MapTerritoryId = 1307u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07doomtrainEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 10f, 15f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Trial/T07Doomtrain/T07Doomtrain.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 10f, 15f, 0f));
        b.Oid(0x4A30u, 10, isBoss: true);
        b.SimpleAoe(45629u, HazardShape.Rect, 25f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45632u, HazardShape.Rect, 15f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45633u, HazardShape.Rect, 10f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45643u, HazardShape.Cone, 15f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45631u, HazardShape.Rect, 20f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45627u, HazardShape.Rect, 10f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45624u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new WindpipeDrawInComponent(this));
        ActivatePersistentComponent(new KnockbackComponent(this, 45618u, 30f, isRadial: false, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 45661u, iconId: 343u, tetherId: 0u, isTankBuster: false));
    }

    private sealed class WindpipeDrawInComponent : EncounterComponent
    {
        private const uint AidUnlimitedExpress = 45624u;
        private const uint AidWindpipeDrawIn = 45667u;
        private static readonly SafeWallSegment[] Car2Walls =
        [
            new SafeWallSegment(new Vector2(100.1f, 150.1f), new Vector2(104.9f, 150.1f)),
            new SafeWallSegment(new Vector2(95.1f, 160.1f), new Vector2(99.9f, 160.1f))
        ];
        private static readonly SafeWallSegment[] Car5Walls =
        [
            new SafeWallSegment(new Vector2(105.1f, 305.1f), new Vector2(109.9f, 305.1f))
        ];

        private int _car = 1;
        private bool _active;
        private Vector2 _originXZ;
        private float _dirRad;
        private float _startSec;
        private float _endSec;

        public WindpipeDrawInComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _car = 1;
            _active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWindpipeDrawIn);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidWindpipeDrawIn)
                return;
            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _dirRad = cast.RotationRad;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWindpipeDrawIn)
                _active = false;
            else if (cast.ActionId == AidUnlimitedExpress && _car < 5)
                _car++;
        }

        public override void Update(in EncounterWorldView world)
        {
            var py = world.Player.PosXZ.Y;
            if (py > 125f && py < 175f) _car = 2;
            else if (py > 175f && py < 225f) _car = 3;
            else if (py > 225f && py < 275f) _car = 4;
            else if (py > 275f) _car = 5;

            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var buf = default(SafeWallSegmentBuffer8);
            byte count = 0;
            if (_car == 2)
            {
                buf[0] = Car2Walls[0];
                buf[1] = Car2Walls[1];
                count = 2;
            }
            else if (_car == 5)
            {
                buf[0] = Car5Walls[0];
                count = 1;
            }

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _originXZ,
                DirectionRad = _dirRad,
                DistanceYalms = -20f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = false,
                ImmuneCanNegate = false,
                TargetPartyMask = PartyBitMask.All8,
                StopAtWall = count == 0,
                SafeWalls = buf,
                SafeWallCount = count
            });
        }
    }
}
