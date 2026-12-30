using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A31deathgazehollow;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 220 for duty 'a31deathgazehollow' (Territory 627).
/// </summary>
public sealed class A31deathgazehollowEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a31deathgazehollow";
    public const uint MapTerritoryId = 627u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A31deathgazehollowEncounterScript()
    {
        RegisterBoss(new A31DeathgazeHollowModule(), [0x190Fu]);
        RegisterBoss(new A32FerdiadHollowModule(), [0x1928u]);
        RegisterBoss(new A33ProtoUltimaModule(), [0x1967u]);
        RegisterBoss(new A34ScathachModule(), [0x194Fu]);
        RegisterBoss(new A35DiabolosModule(), [0x1907u]);
        RegisterBoss(new A36DiabolosHollowModule(), [0x1908u]);
    }

    private sealed class A31DeathgazeHollowModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A31DeathgazeHollowModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(300f, 410f), 30f, 15f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Alliance/A31DeathgazeHollow/A31DeathgazeHollow.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(300f, 410f), 30f, 15f, 0f));
            b.Oid(0x190Fu, 10, isBoss: true);
            b.SimpleAoe(7307u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7306u, HazardShape.Cone, 60f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7309u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7312u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6844u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7315u, HazardShape.Rect, 31.5f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7318u, HazardShape.Cone, 50f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7301u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7300u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1910u], priority: 10));
            ActivatePersistentComponent(new KnockbackComponent(this, 7310u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new VoidAeroIVComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 6418u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 70u, 5f, durationSec: 5.9f, clearActionId: 7308u));
        }

        private sealed class VoidAeroIVComponent : EncounterComponent
        {
            private const uint AidVoidAeroIV = 7311u;
            private readonly ulong[] _crystalIds = new ulong[8];
            private int _crystalCount;
            private bool _active;
            private Vector2 _originXZ;
            private float _dirRad;
            private float _startSec;
            private float _endSec;

            public VoidAeroIVComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _crystalCount = 0;
                _active = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVoidAeroIV);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId is < 0x1EA233u or > 0x1EA238u)
                    return;
                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00040008u)
                {
                    for (var i = 0; i < _crystalCount; i++)
                    {
                        if (_crystalIds[i] == actor.EntityId)
                            return;
                    }
                    if (_crystalCount < _crystalIds.Length)
                        _crystalIds[_crystalCount++] = actor.EntityId;
                }
                else if (state == 0x00010002u)
                {
                    for (var i = 0; i < _crystalCount; i++)
                    {
                        if (_crystalIds[i] == actor.EntityId)
                        {
                            _crystalIds[i] = _crystalIds[--_crystalCount];
                            return;
                        }
                    }
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidVoidAeroIV)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _dirRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVoidAeroIV)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var fwd = MechanicsMath.DirectionFromFacing(_dirRad);
                var side = new Vector2(-fwd.Y, fwd.X) * 2f;
                var buf = default(SafeWallSegmentBuffer8);
                byte count = 0;
                for (var i = 0; i < _crystalCount && count < 8; i++)
                {
                    if (world.TryFindActor(_crystalIds[i], out var crystal) && !crystal.IsDead)
                        buf[count++] = new SafeWallSegment(crystal.PosXZ - side, crystal.PosXZ + side);
                }
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DirectionRad = _dirRad,
                    DistanceYalms = 37f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8,
                    StopAtWall = false,
                    SafeWalls = buf,
                    SafeWallCount = count
                });
            }
        }
    }

    private sealed class A32FerdiadHollowModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A32FerdiadHollowModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-350f, 225f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Alliance/A32FerdiadHollow/A32FerdiadHollow.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-350f, 225f), 30f));
            b.Oid(0x1928u, 10, isBoss: true);
            b.SimpleAoe(7344u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7343u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(7328u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(7327u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(7331u, HazardShape.Cone, 31.4f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7745u, HazardShape.Cone, 13.4f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7339u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7335u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 7320u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7332u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x192Du], priority: 10));
            ActivatePersistentComponent(new Gaze(this, 7779u, invertLookAt: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 6478u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 23u, 5f, durationSec: 5.3f, clearActionId: 7340u));
            ActivatePersistentComponent(new StackWithCastComponent(this, 7341u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class A33ProtoUltimaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A33ProtoUltimaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-350f, -50f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Alliance/A33ProtoUltima/A33ProtoUltima.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-350f, -50f), 30f));
            b.Oid(0x1967u, 10, isBoss: true);
            b.SimpleAoe(7589u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7582u, HazardShape.Donut, 15.6f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7583u, HazardShape.Cone, 20.6f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7594u, HazardShape.Cone, 18f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(4556u, HazardShape.Cone, 11f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7588u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7595u, HazardShape.Rect, 65.5f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(4557u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7762u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7581u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x196Bu, 0x1969u, 0x1968u], priority: 10));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 7596u, 8f, durationSec: 5.6f));
            ActivatePersistentComponent(new KnockbackComponent(this, 7587u, 40f, isRadial: true, ignoreImmunity: false, isDrawIn: true, stopAtWall: true));
        }
    }

    private sealed class A34ScathachModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A34ScathachModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -50f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Alliance/A34Scathach/A34Scathach.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -50f), 30f));
            b.Oid(0x194Fu, 10, isBoss: true);
            b.SimpleAoe(7631u, HazardShape.Rect, 5.25f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7377u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.StayMoveStatus(1147u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(7637u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7636u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7459u, HazardShape.Rect, 45f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3343u, HazardShape.Circle, 10.44f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3344u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7471u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7472u, HazardShape.Rect, 35.5f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7378u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7476u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7474u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1952u, 0x1950u, 0x1953u, 0x1954u, 0x1955u], priority: 10));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 7475u, 6f, durationSec: 5.1f));
        }
    }

    private sealed class A35DiabolosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A35DiabolosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-350f, -445f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Alliance/A35Diabolos/A35Diabolos.cs (LVD_maprange_02 hw=30.4, hl=30.4)
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-350f, -445f), 30f));
            b.Oid(0x1907u, 10, isBoss: true);
            b.SimpleAoe(7180u, HazardShape.Cone, 10.5f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(7186u, HazardShape.Donut, 19.5f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7185u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7184u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x190Au, 0x190Cu], priority: 10));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 7187u, 10f, durationSec: 5.3f));
            ActivatePersistentComponent(new Gaze(this, 7182u, invertLookAt: false));
        }
    }

    private sealed class A36DiabolosHollowModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A36DiabolosHollowModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-350f, -445f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Alliance/A36DiabolosHollow/A36DiabolosHollow.cs (LVD_maprange_02 hw=30.4, hl=30.4)
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-350f, -445f), 30f));
            b.Oid(0x1908u, 10, isBoss: true);
            b.SimpleAoe(7201u, HazardShape.Donut, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(7194u, HazardShape.Rect, 43f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7199u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7203u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 7202u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 7193u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x190Au, 0x190Bu, 0x190Eu], priority: 10));
            ActivatePersistentComponent(new StackWithIconComponent(this, 93u, 7208u, 6f, durationSec: 5.1f));
            ActivatePersistentComponent(new StackWithIconComponent(this, 91u, 7197u, 8f, durationSec: 6.1f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.262f, actionId: 7210u, iconId: 40u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new Gaze(this, 7200u, invertLookAt: false));
        }
    }
}
