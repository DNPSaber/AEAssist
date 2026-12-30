using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement;

public sealed partial class CriticalengagementEncounterScript
{
    private sealed class Duel4DabogModule : EncounterModule
    {
        public Duel4DabogModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(250f, 710f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Duel/Duel4Dabog/Duel4Dabog.cs
            // All mechanics are cast/icon/event driven and run without the BMR state machine.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24267u, HazardShape.Cone, 10f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // LeftArmSlash
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24269u, HazardShape.Circle, 24f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // LeftArmWaveAOE (ground-targeted)
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24271u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // RightArmRayNormalAOE
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24265u, HazardShape.Rect, 100f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // RightArmBlasterFragment
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24266u, HazardShape.Rect, 100f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // RightArmBlasterBoss
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 0x1EB1A4u, dropActionId: 24275u, dropDurationSec: 30f, dangerWeight: 1.5f, despawnEventState: 7)); // AtomicSphereVoidzone
            ActivatePersistentComponent(new Duel4RightArmCometComponent(this));
            ActivatePersistentComponent(new Duel4LeftArmMetalCutterAoeComponent(this));
            ActivatePersistentComponent(new Duel4LeftArmMetalCutterKbComponent(this));
            ActivatePersistentComponent(new Duel4RightArmRayBuffedComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24247u, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }
    }

    private sealed class Duel4RightArmCometComponent : EncounterComponent
    {
        private const uint AidCometShort = 24258u;
        private const uint AidCometLong = 24259u;
        private const float TowerRadius = 5f;
        private const float ShortKbDistance = 12f;
        private const float LongKbDistance = 25f;
        private const int MaxTowers = 4;

        private struct CometTower
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float KbDistance;
            public float StartSec;
            public float EndSec;
        }

        private readonly CometTower[] _towers = new CometTower[MaxTowers];
        private int _count;

        public Duel4RightArmCometComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCometShort);
            sink.RegisterOwnedActionId(AidCometLong);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidCometShort && cast.ActionId != AidCometLong)
                return;
            if (_count >= MaxTowers)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.5f;
            _towers[_count++] = new CometTower
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                OriginXZ = origin,
                KbDistance = cast.ActionId == AidCometLong ? LongKbDistance : ShortKbDistance,
                StartSec = nowSec,
                EndSec = endSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            RemoveMatch(caster.EntityId, cast.ActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            RemoveMatch(caster.EntityId, cast.ActionId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _towers[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var bestIdx = 0;
            var bestEndSec = _towers[0].EndSec;
            var bestDistSq = Vector2.DistanceSquared(world.Player.PosXZ, _towers[0].OriginXZ);

            for (var i = 0; i < _count; i++)
            {
                ref readonly var t = ref _towers[i];
                if (i > 0)
                {
                    var distSq = Vector2.DistanceSquared(world.Player.PosXZ, t.OriginXZ);
                    if (t.EndSec < bestEndSec - 0.1f || (MathF.Abs(t.EndSec - bestEndSec) <= 0.1f && distSq < bestDistSq))
                    {
                        bestIdx = i;
                        bestEndSec = t.EndSec;
                        bestDistSq = distSq;
                    }
                }
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = t.OriginXZ,
                    DistanceYalms = t.KbDistance,
                    StartSec = t.StartSec,
                    EndSec = t.EndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    SourceEntityId = t.CasterId,
                    ActionOrStatusId = t.ActionId,
                    TriggerAtSec = t.EndSec,
                    Severity = 3,
                    HintCode = "soak_tower",
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            ref readonly var chosen = ref _towers[bestIdx];
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = chosen.OriginXZ,
                RadiusYalms = TowerRadius,
                Weight = 4f,
                StartSec = chosen.StartSec,
                EndSec = chosen.EndSec,
                DeadbandYalms = 1f,
                IsMandatory = true,
                TargetPartyMask = PartyBitMask.All8
            });
        }

        private void RemoveMatch(ulong casterId, uint actionId)
        {
            if (actionId != AidCometShort && actionId != AidCometLong)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_towers[i].ActionId == actionId && (_towers[i].CasterId == casterId || casterId == 0UL))
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_towers, index + 1, _towers, index, remaining);
            _towers[--_count] = default;
        }
    }

    private sealed class Duel4LeftArmMetalCutterAoeComponent : EncounterComponent
    {
        private const uint AidCutterAoe1 = 24253u;
        private const uint AidCutterAoe2 = 24254u;
        private const float ConeRange = 40f;
        private const float ConeHalfAngleRad = MathF.PI * 0.25f;
        private const float SecondSetDelaySec = 5.1f;
        private const int MaxCones = 8;

        private struct CutterCone
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
            public bool IsSecond;
        }

        private readonly CutterCone[] _cones = new CutterCone[MaxCones];
        private int _count;
        private bool _inSecondPhase;
        private bool _replacedByExactSecond;

        public Duel4LeftArmMetalCutterAoeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_cones, 0, _count);
            _count = 0;
            _inSecondPhase = false;
            _replacedByExactSecond = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCutterAoe1);
            sink.RegisterOwnedActionId(AidCutterAoe2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCutterAoe1)
            {
                if (_inSecondPhase)
                {
                    Array.Clear(_cones, 0, _count);
                    _count = 0;
                    _inSecondPhase = false;
                    _replacedByExactSecond = false;
                }
                if (_count >= MaxCones)
                    return;
                _cones[_count++] = new CutterCone
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f,
                    IsSecond = false
                };
            }
            else if (cast.ActionId == AidCutterAoe2)
            {
                if (!_replacedByExactSecond)
                {
                    Array.Clear(_cones, 0, _count);
                    _count = 0;
                    _inSecondPhase = true;
                    _replacedByExactSecond = true;
                }
                if (_count >= MaxCones)
                    return;
                _cones[_count++] = new CutterCone
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f,
                    IsSecond = true
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCutterAoe1 && !_inSecondPhase && _count > 0)
            {
                for (var i = 0; i < _count; i++)
                {
                    _cones[i].FacingRad = MechanicsMath.NormalizeSignedAngle(_cones[i].FacingRad + MathF.PI);
                    _cones[i].EndSec = nowSec + SecondSetDelaySec;
                    _cones[i].IsSecond = true;
                }
                _inSecondPhase = true;
                _replacedByExactSecond = false;
            }
            else if (cast.ActionId == AidCutterAoe2)
            {
                Reset();
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_count == 0)
                return;
            var maxEnd = 0f;
            for (var i = 0; i < _count; i++)
            {
                if (_cones[i].EndSec > maxEnd)
                    maxEnd = _cones[i].EndSec;
            }
            if (world.NowSec > maxEnd + 1.5f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _cones[i];
                var id = (c.IsSecond ? AidCutterAoe2 : AidCutterAoe1) + (uint)i;
                var spec = HazardSpec.Cone(c.OriginXZ, c.FacingRad, ConeRange, ConeHalfAngleRad, world.NowSec, c.EndSec, id: id, actionId: c.IsSecond ? AidCutterAoe2 : AidCutterAoe1);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class Duel4LeftArmMetalCutterKbComponent : EncounterComponent
    {
        private const uint AidLeftArmLimitCut = 24249u;
        private const uint AidRightArmLimitCut = 24250u;
        private const uint AidLeftArmMetalCutter = 24251u;
        private const uint AidArmUnit = 24261u;
        private const uint AidCutterKbShort = 24255u;
        private const uint AidCutterKbLong = 24256u;
        private const float ShortKbDistance = 5f;
        private const float LongKbDistance = 15f;

        private bool _leftArmBuffed;
        private bool _active;
        private Vector2 _originXZ;
        private float _distance;
        private float _startSec;
        private float _endSec;

        public Duel4LeftArmMetalCutterKbComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _leftArmBuffed = false;
            _active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLeftArmLimitCut);
            sink.RegisterOwnedActionId(AidRightArmLimitCut);
            sink.RegisterOwnedActionId(AidLeftArmMetalCutter);
            sink.RegisterOwnedActionId(AidArmUnit);
            sink.RegisterOwnedActionId(AidCutterKbShort);
            sink.RegisterOwnedActionId(AidCutterKbLong);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidLeftArmLimitCut:
                    _leftArmBuffed = true;
                    break;
                case AidRightArmLimitCut:
                    _leftArmBuffed = false;
                    break;
                case AidLeftArmMetalCutter:
                case AidArmUnit:
                    _active = true;
                    _originXZ = caster.PosXZ;
                    _distance = _leftArmBuffed ? LongKbDistance : ShortKbDistance;
                    _startSec = nowSec;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.6f;
                    _leftArmBuffed = false;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCutterKbShort || cast.ActionId == AidCutterKbLong)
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
                DistanceYalms = _distance,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private sealed class Duel4RightArmRayBuffedComponent : EncounterComponent
    {
        private const uint AidRayBuffed = 24272u;
        private const uint AidRayFirst = 24273u;
        private const uint AidRayRest = 24274u;
        private const uint IconSphereCw = 156u;
        private const uint IconSphereCcw = 157u;
        private const float CrossLength = 16f;
        private const float CrossHalfWidth = 3f;
        private const float StepIntervalSec = 1.6f;
        private const float StepAngleRad = 15f * (MathF.PI / 180f);
        private const int TotalCasts = 11;
        private const int MaxSpheres = 4;

        private struct SphereState
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float IncrementRad;
            public float NextHitSec;
            public int CastsLeft;
        }

        private readonly SphereState[] _spheres = new SphereState[MaxSpheres];
        private int _count;
        private float _activationSec;

        public Duel4RightArmRayBuffedComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_spheres, 0, _count);
            _count = 0;
            _activationSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRayBuffed);
            sink.RegisterOwnedActionId(AidRayFirst);
            sink.RegisterOwnedActionId(AidRayRest);
            sink.RegisterOwnedHeadmarkerId(IconSphereCw);
            sink.RegisterOwnedHeadmarkerId(IconSphereCcw);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidRayFirst)
                return;
            var hitAt = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
            _activationSec = hitAt;
            for (var i = 0; i < _count; i++)
            {
                if (_spheres[i].CastsLeft == TotalCasts)
                    _spheres[i].NextHitSec = hitAt;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            float increment;
            if (iconId == IconSphereCw)
                increment = -StepAngleRad;
            else if (iconId == IconSphereCcw)
                increment = StepAngleRad;
            else
                return;

            if (_count >= MaxSpheres)
                return;

            var hitAt = _activationSec > nowSec ? _activationSec : nowSec + 10f;
            _spheres[_count++] = new SphereState
            {
                OriginXZ = actor.PosXZ,
                FacingRad = actor.FacingRad,
                IncrementRad = increment,
                NextHitSec = hitAt,
                CastsLeft = TotalCasts
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidRayFirst && cast.ActionId != AidRayRest)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_spheres[i].OriginXZ, pos) > 1f)
                    continue;
                _spheres[i].CastsLeft--;
                if (_spheres[i].CastsLeft <= 0)
                {
                    RemoveAt(i);
                }
                else
                {
                    _spheres[i].FacingRad = MechanicsMath.NormalizeSignedAngle(_spheres[i].FacingRad + _spheres[i].IncrementRad);
                    _spheres[i].NextHitSec = nowSec + StepIntervalSec;
                }
                return;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _spheres[i].NextHitSec + (StepIntervalSec * 3f))
                    RemoveAt(i);
            }
            if (_count == 0)
                _activationSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _spheres[i];
                var spec = HazardSpec.Cross(s.OriginXZ, s.FacingRad, CrossLength, CrossHalfWidth, world.NowSec, s.NextHitSec, id: AidRayFirst + (uint)i, actionId: AidRayFirst);
                sink.SubmitHazard(in spec);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_spheres, index + 1, _spheres, index, remaining);
            _spheres[--_count] = default;
        }
    }

    private sealed class Duel5MeneniusModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Duel5MeneniusModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-810f, 520f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Foray/Duel/Duel5Menenius/Duel5Menenius.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-810f, 520f), 20f, 20f));
            b.StayMoveStatus(1072u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(23880u, HazardShape.Cross, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 23901u, severity: 4, hintCode: "callous_crossfire_reflect");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 23900u, severity: 5, hintCode: "spiral_scourge_invuln");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23875u, severity: 3, hintCode: "giga_tempest");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23904u, severity: 5, hintCode: "enrage");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // All mechanics are cast/status/event driven and stay active for the whole duel.
            // SIDs verified against Duel5MeneniusEnums: Forward=1293, AboutFace=1294, LeftFace=1295, RightFace=1296.
            ActivatePersistentComponent(new ForcedMarchComponent(this, forwardStatusId: 1293u, backwardStatusId: 1294u, leftStatusId: 1295u, rightStatusId: 1296u, marchDistanceYalms: 18f));
            ActivatePersistentComponent(new ExaflareComponent(this, 23881u, 23882u, radiusYalms: 4f, stepDistanceYalms: 4f, intervalSec: 1.1f, totalExplosions: 6)); // RuinationExaflare
            ActivatePersistentComponent(new Duel5RedHiddenMinesComponent(this));
            ActivatePersistentComponent(new Duel5BlueHiddenMinesComponent(this));
            ActivatePersistentComponent(new Duel5ProactiveMunitionComponent(this));
            ActivatePersistentComponent(new Duel5GigaTempestComponent(this, 23877u, 23879u, lengthYalms: 10f, halfWidthYalms: 6.5f)); // SmallGigaTempest
            ActivatePersistentComponent(new Duel5GigaTempestComponent(this, 23876u, 23878u, lengthYalms: 35f, halfWidthYalms: 6.5f)); // LargeGigaTempest
            ActivatePersistentComponent(new Duel5GunberdShotComponent(this));
            ActivatePersistentComponent(new Duel5SenseWeaknessComponent(this));
        }
    }

    private sealed class Duel5RedHiddenMinesComponent : EncounterComponent
    {
        private const uint AidActivateRedMine = 23889u;
        private const uint AidDetonateRedMine = 23873u;
        private const uint AidIndiscriminateDetonation = 23892u;
        private const float TriggerRadius = 3.6f;
        private const float ExplosionRadius = 8f;
        private const int MaxMines = 16;

        private struct MineState
        {
            public Vector2 OriginXZ;
            public bool Detonating;
            public float DetonateEndSec;
        }

        private readonly MineState[] _mines = new MineState[MaxMines];
        private int _count;

        public Duel5RedHiddenMinesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_mines, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidActivateRedMine);
            sink.RegisterOwnedActionId(AidDetonateRedMine);
            sink.RegisterOwnedActionId(AidIndiscriminateDetonation);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidIndiscriminateDetonation)
                return;
            var endSec = MathF.Max(cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f, nowSec + 4f) + 1f;
            for (var i = 0; i < _count; i++)
            {
                _mines[i].Detonating = true;
                _mines[i].DetonateEndSec = endSec;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidActivateRedMine)
            {
                if (_count >= MaxMines)
                    return;
                _mines[_count++] = new MineState
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Detonating = false,
                    DetonateEndSec = 0f
                };
            }
            else if (cast.ActionId == AidDetonateRedMine)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_mines[i].OriginXZ, pos) <= 1f)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_mines[i].Detonating && world.NowSec > _mines[i].DetonateEndSec + 1f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var m = ref _mines[i];
                var radius = m.Detonating ? ExplosionRadius : TriggerRadius;
                var endSec = m.Detonating ? m.DetonateEndSec : world.NowSec + 10f;
                var weight = m.Detonating ? 2f : 1.5f;
                var spec = HazardSpec.Circle(m.OriginXZ, radius, world.NowSec, endSec, id: AidActivateRedMine + (uint)i, dangerWeight: weight, actionId: m.Detonating ? AidDetonateRedMine : AidActivateRedMine);
                sink.SubmitHazard(in spec);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_mines, index + 1, _mines, index, remaining);
            _mines[--_count] = default;
        }
    }

    private sealed class Duel5BlueHiddenMinesComponent : EncounterComponent
    {
        private const uint AidActivateBlueMine = 23888u;
        private const uint AidDetonateBlueMine = 23890u;
        private const float TowerRadius = 3.6f;
        private const int MaxMines = 8;

        private readonly Vector2[] _mines = new Vector2[MaxMines];
        private int _count;

        public Duel5BlueHiddenMinesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_mines, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidActivateBlueMine);
            sink.RegisterOwnedActionId(AidDetonateBlueMine);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidActivateBlueMine)
            {
                if (_count >= MaxMines)
                    return;
                _mines[_count++] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            }
            else if (cast.ActionId == AidDetonateBlueMine)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_mines[i], pos) <= 1f)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var bestIdx = 0;
            var bestDistSq = Vector2.DistanceSquared(world.Player.PosXZ, _mines[0]);
            for (var i = 1; i < _count; i++)
            {
                var distSq = Vector2.DistanceSquared(world.Player.PosXZ, _mines[i]);
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestIdx = i;
                }
            }

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = _mines[bestIdx],
                RadiusYalms = TowerRadius,
                Weight = 3f,
                StartSec = world.NowSec,
                EndSec = world.NowSec + 10f,
                DeadbandYalms = 0.8f,
                IsMandatory = true,
                TargetPartyMask = PartyBitMask.All8
            });
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                ActionOrStatusId = AidActivateBlueMine,
                TriggerAtSec = world.NowSec + 5f,
                Severity = 2,
                HintCode = "soak_blue_mine",
                TargetPartyMask = PartyBitMask.All8
            });
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_mines, index + 1, _mines, index, remaining);
            _mines[--_count] = default;
        }
    }

    private sealed class Duel5ProactiveMunitionComponent : EncounterComponent
    {
        private const uint AidVisual = 23896u;
        private const uint AidStart = 23897u;
        private const uint AidMove = 23898u;
        private const uint IconProactiveMunition = 197u; // A12FafnirEnums.IconID.ProactiveMunition
        private const float Radius = 6f;
        private const float MoveDistance = 6f;
        private const float IntervalSec = 1f;
        private const int MaxHits = 5;

        private bool _active;
        private ulong _targetId;
        private Vector2 _prevPosXZ;
        private Vector2 _targetPosXZ;
        private float _nextHitSec;
        private int _hitsRemaining;

        public Duel5ProactiveMunitionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _hitsRemaining = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidVisual);
            sink.RegisterOwnedActionId(AidStart);
            sink.RegisterOwnedActionId(AidMove);
            sink.RegisterOwnedHeadmarkerId(IconProactiveMunition);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconProactiveMunition)
                return;
            _active = true;
            _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _prevPosXZ = actor.PosXZ;
            _targetPosXZ = actor.PosXZ;
            _nextHitSec = nowSec + 5.1f;
            _hitsRemaining = MaxHits;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidStart)
                return;
            var hitAt = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            if (!_active)
            {
                _active = true;
                _targetId = cast.TargetEntityId;
                _prevPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _targetPosXZ = _prevPosXZ;
                _hitsRemaining = MaxHits;
            }
            _nextHitSec = hitAt;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active || (cast.ActionId != AidStart && cast.ActionId != AidMove))
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _prevPosXZ = pos;
            _hitsRemaining--;
            if (_hitsRemaining <= 0)
                _active = false;
            else
                _nextHitSec = nowSec + IntervalSec;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;
            if (world.NowSec > _nextHitSec + (IntervalSec * 3f))
            {
                _active = false;
                return;
            }
            if (_targetId != 0UL && world.TryFindActor(_targetId, out var target) && !target.IsDead)
                _targetPosXZ = target.PosXZ;
            else
                _targetPosXZ = world.Player.PosXZ;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            var offset = _targetPosXZ - _prevPosXZ;
            var distSq = offset.LengthSquared();
            var predicted = distSq > MoveDistance * MoveDistance
                ? _prevPosXZ + (offset * (MoveDistance / MathF.Sqrt(distSq)))
                : _targetPosXZ;
            var certainty = _targetId == 0UL || _targetId == world.Player.EntityId
                ? HazardCertainty.DeterministicStatic
                : HazardCertainty.AllyOwnedDynamic;
            sink.SubmitHazard(HazardSpec.Circle(
                predicted, Radius, world.NowSec, _nextHitSec,
                certainty, _targetId != 0UL ? _targetId : world.Player.EntityId,
                AidStart, dangerWeight: 2f, isTrailingWave: true, actionId: AidStart));
        }
    }

    private sealed class Duel5GigaTempestComponent : EncounterComponent
    {
        private const float StepDistance = 8f;
        private const float IntervalSec = 0.9f;
        private const int TotalExplosions = 5;
        private const int MaxLines = 8;

        private struct GigaLine
        {
            public Vector2 NextOriginXZ;
            public Vector2 AdvanceXZ;
            public float ShapeFacingRad;
            public float NextHitSec;
            public int ExplosionsLeft;
        }

        private readonly uint _firstActionId;
        private readonly uint _restActionId;
        private readonly float _lengthYalms;
        private readonly float _halfWidthYalms;
        private readonly GigaLine[] _lines = new GigaLine[MaxLines];
        private int _count;

        public Duel5GigaTempestComponent(EncounterModule module, uint firstActionId, uint restActionId, float lengthYalms, float halfWidthYalms)
            : base(module)
        {
            _firstActionId = firstActionId;
            _restActionId = restActionId;
            _lengthYalms = lengthYalms;
            _halfWidthYalms = halfWidthYalms;
        }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(_firstActionId);
            sink.RegisterOwnedActionId(_restActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _firstActionId || _count >= MaxLines)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            if (!TryGetExaDirection(pos, out var advance))
                return;
            _lines[_count++] = new GigaLine
            {
                NextOriginXZ = pos,
                AdvanceXZ = advance,
                ShapeFacingRad = cast.RotationRad,
                NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f,
                ExplosionsLeft = TotalExplosions
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _firstActionId && cast.ActionId != _restActionId)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_lines[i].NextOriginXZ, pos) > 1f)
                    continue;
                _lines[i].ExplosionsLeft--;
                if (_lines[i].ExplosionsLeft <= 0)
                {
                    RemoveAt(i);
                }
                else
                {
                    _lines[i].NextOriginXZ = pos + _lines[i].AdvanceXZ;
                    _lines[i].NextHitSec = nowSec + IntervalSec;
                }
                return;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].NextHitSec + (IntervalSec * 2.5f))
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lines[i];
                var lookahead = l.ExplosionsLeft < 2 ? l.ExplosionsLeft : 2;
                for (var step = 0; step < lookahead; step++)
                {
                    var origin = l.NextOriginXZ + (l.AdvanceXZ * step);
                    var hitAt = l.NextHitSec + (IntervalSec * step);
                    var id = _firstActionId + (uint)(i * 8 + step);
                    var spec = HazardSpec.Rect(origin, l.ShapeFacingRad, _lengthYalms, _halfWidthYalms, world.NowSec, hitAt, id: id, actionId: _firstActionId);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        // Derive exaflare travel direction from arena edge (-810, 520) +/- 16.
        // Fixes BMR typo where west edge X=-826 was written as -82f.
        private static bool TryGetExaDirection(Vector2 pos, out Vector2 advanceXZ)
        {
            if (MathF.Abs(pos.Y - 536f) < 2f)
            {
                advanceXZ = new Vector2(0f, -StepDistance);
                return true;
            }
            if (MathF.Abs(pos.Y - 504f) < 2f)
            {
                advanceXZ = new Vector2(0f, StepDistance);
                return true;
            }
            if (MathF.Abs(pos.X - (-826f)) < 2f)
            {
                advanceXZ = new Vector2(StepDistance, 0f);
                return true;
            }
            if (MathF.Abs(pos.X - (-794f)) < 2f)
            {
                advanceXZ = new Vector2(-StepDistance, 0f);
                return true;
            }
            advanceXZ = default;
            return false;
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_lines, index + 1, _lines, index, remaining);
            _lines[--_count] = default;
        }
    }

    private sealed class Duel5GunberdShotComponent : EncounterComponent
    {
        private const uint AidWindslicerLoad = 23883u;
        private const uint AidDarkLoad = 23884u;
        private const uint AidGunberdWindslicer = 23885u;
        private const uint AidGunberdDark = 23886u;
        private const float WindslicerKbDistance = 10f;

        private bool _darkLoaded;
        private bool _windslicerLoaded;
        private bool _gunberding;
        private ulong _casterId;
        private Vector2 _casterPosXZ;
        private float _startSec;
        private float _endSec;

        public Duel5GunberdShotComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _darkLoaded = false;
            _windslicerLoaded = false;
            _gunberding = false;
            _casterId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWindslicerLoad);
            sink.RegisterOwnedActionId(AidDarkLoad);
            sink.RegisterOwnedActionId(AidGunberdWindslicer);
            sink.RegisterOwnedActionId(AidGunberdDark);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidDarkLoad:
                    _darkLoaded = true;
                    break;
                case AidWindslicerLoad:
                    _windslicerLoaded = true;
                    break;
                case AidGunberdDark:
                case AidGunberdWindslicer:
                    _gunberding = true;
                    _casterId = caster.EntityId;
                    _casterPosXZ = caster.PosXZ;
                    _startSec = nowSec;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGunberdDark)
            {
                _darkLoaded = false;
                _gunberding = false;
            }
            else if (cast.ActionId == AidGunberdWindslicer)
            {
                _windslicerLoaded = false;
                _gunberding = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_gunberding && world.NowSec > _endSec + 0.5f)
                _gunberding = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_gunberding && _windslicerLoaded)
            {
                var origin = _casterPosXZ;
                if (_casterId != 0UL && world.TryFindActor(_casterId, out var caster))
                    origin = caster.PosXZ;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = origin,
                    DistanceYalms = WindslicerKbDistance,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    SourceEntityId = _casterId,
                    ActionOrStatusId = AidGunberdWindslicer,
                    TriggerAtSec = _endSec,
                    Severity = 3,
                    HintCode = "gunberd_windslicer_kb",
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            else if (_gunberding && _darkLoaded)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    SourceEntityId = _casterId,
                    ActionOrStatusId = AidGunberdDark,
                    TriggerAtSec = _endSec,
                    Severity = 3,
                    HintCode = "gunberd_dark_distance",
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            else if (_darkLoaded)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidDarkLoad,
                    TriggerAtSec = world.NowSec + 5f,
                    Severity = 2,
                    HintCode = "dark_shot_loaded",
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            else if (_windslicerLoaded)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidWindslicerLoad,
                    TriggerAtSec = world.NowSec + 5f,
                    Severity = 2,
                    HintCode = "windslicer_loaded",
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }
    }

    private sealed class Duel5SenseWeaknessComponent : EncounterComponent
    {
        private const uint AidSenseWeakness = 23893u;

        private bool _active;
        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public Duel5SenseWeaknessComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSenseWeakness);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSenseWeakness)
                return;
            _active = true;
            _targetId = cast.TargetEntityId;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.5f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSenseWeakness)
                _active = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSenseWeakness)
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
            if (_targetId != 0UL && _targetId != world.Player.EntityId)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Freezing,
                OriginXZ = world.Player.PosXZ,
                StartSec = _startSec,
                EndSec = _endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }
    }

    private sealed class Duel6LyonModule : EncounterModule
    {
        public Duel6LyonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(50f, -410f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/Duel/Duel6Lyon/Duel6Lyon.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23861u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // MoveMountains3
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23850u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // WindsPeak1
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23854u, HazardShape.Cross, 40f, 7f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // FlamesMeet
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23837u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // CagedHeartOfNature (BMR active radius 6f)
            // TemporaryMisdirection statuses (1422/2936/3694/3909) applied by SplittingRage (23863u).
            ActivatePersistentComponent(new MisdirectionComponent(this, 1422u));
            ActivatePersistentComponent(new MisdirectionComponent(this, 2936u));
            ActivatePersistentComponent(new MisdirectionComponent(this, 3694u));
            ActivatePersistentComponent(new MisdirectionComponent(this, 3909u));
            ActivatePersistentComponent(new ExaflareComponent(this, 23848u, 23849u, radiusYalms: 4f, stepDistanceYalms: 6f, intervalSec: 1.1f, totalExplosions: 7)); // NaturesBlood
            ActivatePersistentComponent(new Duel6WindsPeakKbComponent(this));
            ActivatePersistentComponent(new Duel6TasteOfBloodComponent(this));
            ActivatePersistentComponent(new Duel6HeartOfNatureComponent(this));
            ActivatePersistentComponent(new Duel6HeavenAndEarthComponent(this));
            ActivatePersistentComponent(new Duel6OnFireComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23865u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23844u, StatusId = 0u, Severity = 3, HintCode = "heart_of_nature" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23863u, StatusId = 0u, Severity = 3, HintCode = "splitting_rage_misdirection" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23867u, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }
    }

    private sealed class Duel6WindsPeakKbComponent : EncounterComponent
    {
        private const uint AidWindsPeak1 = 23850u;
        private const uint AidWindsPeak2 = 23851u;
        private const float KbDistance = 15f;
        private const float ActiveWindowSec = 4.4f;

        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _kbEndSec;

        public Duel6WindsPeakKbComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWindsPeak2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidWindsPeak1)
                return;
            _active = true;
            _originXZ = caster.PosXZ;
            _startSec = nowSec;
            _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWindsPeak2)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _startSec + ActiveWindowSec)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _originXZ;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = origin,
                DistanceYalms = KbDistance,
                StartSec = _startSec,
                EndSec = _kbEndSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private sealed class Duel6TasteOfBloodComponent : EncounterComponent
    {
        private const uint AidTasteOfBlood = 23843u;
        private const uint AidDuelOrDie = 23836u;
        private const float ConeRange = 40f;
        private const float ConeHalfAngleRad = MathF.PI * 0.5f;
        private const int MaxEntries = 4;

        private struct TasteCast
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly TasteCast[] _casts = new TasteCast[MaxEntries];
        private int _castCount;
        private readonly ulong[] _duelers = new ulong[MaxEntries];
        private int _duelerCount;

        public Duel6TasteOfBloodComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _castCount);
            _castCount = 0;
            Array.Clear(_duelers, 0, _duelerCount);
            _duelerCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTasteOfBlood);
            sink.RegisterOwnedActionId(AidDuelOrDie);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDuelOrDie)
            {
                if (!ContainsDueler(caster.EntityId) && _duelerCount < MaxEntries)
                    _duelers[_duelerCount++] = caster.EntityId;
            }
            else if (cast.ActionId == AidTasteOfBlood)
            {
                if (_castCount >= MaxEntries)
                    return;
                _casts[_castCount++] = new TasteCast
                {
                    CasterId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    FacingRad = caster.FacingRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidTasteOfBlood)
                return;
            for (var i = _castCount - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId)
                    RemoveCastAt(i);
            }
            RemoveDueler(caster.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _castCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.5f)
                {
                    var id = _casts[i].CasterId;
                    RemoveCastAt(i);
                    RemoveDueler(id);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _castCount; i++)
            {
                ref readonly var c = ref _casts[i];
                var origin = c.OriginXZ;
                var facing = c.FacingRad;
                if (c.CasterId != 0UL && world.TryFindActor(c.CasterId, out var caster))
                {
                    origin = caster.PosXZ;
                    facing = caster.FacingRad;
                }
                var isDueler = ContainsDueler(c.CasterId);
                // If caster did Duel Or Die, flip cone 180 deg so player is pushed into the front hit.
                if (isDueler)
                {
                    facing = MechanicsMath.NormalizeSignedAngle(facing + MathF.PI);
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Mitigation,
                        SourceEntityId = c.CasterId,
                        ActionOrStatusId = AidDuelOrDie,
                        TriggerAtSec = c.EndSec,
                        Severity = 3,
                        HintCode = "duel_or_die_get_hit",
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
                var spec = HazardSpec.Cone(origin, facing, ConeRange, ConeHalfAngleRad, world.NowSec, c.EndSec, id: AidTasteOfBlood + (uint)i, actionId: AidTasteOfBlood);
                sink.SubmitHazard(in spec);
            }
        }

        private bool ContainsDueler(ulong entityId)
        {
            for (var i = 0; i < _duelerCount; i++)
            {
                if (_duelers[i] == entityId)
                    return true;
            }
            return false;
        }

        private void RemoveDueler(ulong entityId)
        {
            for (var i = _duelerCount - 1; i >= 0; i--)
            {
                if (_duelers[i] != entityId)
                    continue;
                var remaining = _duelerCount - i - 1;
                if (remaining > 0)
                    Array.Copy(_duelers, i + 1, _duelers, i, remaining);
                _duelers[--_duelerCount] = 0UL;
            }
        }

        private void RemoveCastAt(int index)
        {
            var remaining = _castCount - index - 1;
            if (remaining > 0)
                Array.Copy(_casts, index + 1, _casts, index, remaining);
            _casts[--_castCount] = default;
        }
    }

    private sealed class Duel6HeartOfNatureComponent : EncounterComponent
    {
        private const uint AidPulse1 = 23845u;
        private const uint AidPulse2 = 23846u;
        private const uint AidPulse3 = 23847u;
        private const float StepDelaySec = 2f;
        private const int MaxSequences = 2;

        private struct PulseSequence
        {
            public Vector2 CenterXZ;
            public int Step; // 0: circle 10, 1: donut 10-20, 2: donut 20-30
            public float NextHitSec;
        }

        private readonly PulseSequence[] _seqs = new PulseSequence[MaxSequences];
        private int _count;

        public Duel6HeartOfNatureComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_seqs, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPulse1);
            sink.RegisterOwnedActionId(AidPulse2);
            sink.RegisterOwnedActionId(AidPulse3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidPulse1 || _count >= MaxSequences)
                return;
            _seqs[_count++] = new PulseSequence
            {
                CenterXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                Step = 0,
                NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            TryAdvance(caster, cast, nowSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            TryAdvance(caster, cast, nowSec);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _seqs[i].NextHitSec + StepDelaySec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _seqs[i];
                HazardSpec spec = s.Step switch
                {
                    0 => HazardSpec.Circle(s.CenterXZ, 10f, world.NowSec, s.NextHitSec, id: AidPulse1 + (uint)i, actionId: AidPulse1),
                    1 => HazardSpec.Donut(s.CenterXZ, 10f, 20f, world.NowSec, s.NextHitSec, id: AidPulse2 + (uint)i, actionId: AidPulse2),
                    _ => HazardSpec.Donut(s.CenterXZ, 20f, 30f, world.NowSec, s.NextHitSec, id: AidPulse3 + (uint)i, actionId: AidPulse3)
                };
                sink.SubmitHazard(in spec);
            }
        }

        private void TryAdvance(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var order = cast.ActionId switch
            {
                AidPulse1 => 0,
                AidPulse2 => 1,
                AidPulse3 => 2,
                _ => -1
            };
            if (order < 0 || _count == 0)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (_seqs[i].Step != order || Vector2.DistanceSquared(_seqs[i].CenterXZ, pos) > 4f)
                    continue;
                if (order >= 2)
                {
                    RemoveAt(i);
                }
                else
                {
                    _seqs[i].Step = order + 1;
                    _seqs[i].NextHitSec = nowSec + StepDelaySec;
                }
                return;
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_seqs, index + 1, _seqs, index, remaining);
            _seqs[--_count] = default;
        }
    }

    private sealed class Duel6HeavenAndEarthComponent : EncounterComponent
    {
        private const uint AidCw = 23855u;
        private const uint AidCcw = 24554u;
        private const uint AidStart = 23857u;
        private const uint AidMove = 23858u;
        private const float ConeRange = 20f;
        private const float ConeHalfAngleRad = 15f * (MathF.PI / 180f);
        private const float StepAngleRad = 30f * (MathF.PI / 180f);
        private const float StepIntervalSec = 1.2f;
        private const int TotalCasts = 4;
        private const int MaxSequences = 8;

        private struct RotatingCone
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float IncrementRad;
            public float NextHitSec;
            public int CastsLeft;
        }

        private readonly RotatingCone[] _seqs = new RotatingCone[MaxSequences];
        private int _count;
        private float _incrementRad;

        public Duel6HeavenAndEarthComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_seqs, 0, _count);
            _count = 0;
            _incrementRad = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCw);
            sink.RegisterOwnedActionId(AidCcw);
            sink.RegisterOwnedActionId(AidStart);
            sink.RegisterOwnedActionId(AidMove);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCw)
            {
                UpdateIncrement(-StepAngleRad);
            }
            else if (cast.ActionId == AidCcw)
            {
                UpdateIncrement(StepAngleRad);
            }
            else if (cast.ActionId == AidStart && _count < MaxSequences)
            {
                _seqs[_count++] = new RotatingCone
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    IncrementRad = _incrementRad,
                    NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f,
                    CastsLeft = TotalCasts
                };
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidMove || _count == 0)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var bestIdx = -1;
            var bestTime = float.MaxValue;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_seqs[i].OriginXZ, pos) <= 1f && _seqs[i].NextHitSec < bestTime)
                {
                    bestTime = _seqs[i].NextHitSec;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0)
                return;
            _seqs[bestIdx].CastsLeft--;
            if (_seqs[bestIdx].CastsLeft <= 0)
            {
                RemoveAt(bestIdx);
            }
            else
            {
                _seqs[bestIdx].FacingRad = MechanicsMath.NormalizeSignedAngle(_seqs[bestIdx].FacingRad + _seqs[bestIdx].IncrementRad);
                _seqs[bestIdx].NextHitSec = nowSec + StepIntervalSec;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _seqs[i].NextHitSec + (StepIntervalSec * 2f))
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _seqs[i];
                var angVel = s.IncrementRad / StepIntervalSec;
                var spec = HazardSpec.Cone(s.OriginXZ, s.FacingRad, ConeRange, ConeHalfAngleRad, world.NowSec, s.NextHitSec,
                    id: AidStart + (uint)i, isRotating: true, angularVelocityRadPerSec: angVel, motionRefSec: world.NowSec, actionId: AidStart);
                sink.SubmitHazard(in spec);
            }
        }

        private void UpdateIncrement(float incrementRad)
        {
            _incrementRad = incrementRad;
            for (var i = 0; i < _count; i++)
                _seqs[i].IncrementRad = incrementRad;
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_seqs, index + 1, _seqs, index, remaining);
            _seqs[--_count] = default;
        }
    }

    private sealed class Duel6OnFireComponent : EncounterComponent
    {
        private const uint AidHarnessFire = 23864u;
        private const uint SidOnFire = 2547u;
        private const uint BossDataId = 0x31C1u;

        private bool _isCasting;
        private bool _hasBuff;
        private float _castEndSec;

        public Duel6OnFireComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _isCasting = false;
            _hasBuff = false;
            _castEndSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidHarnessFire)
                return;
            _isCasting = true;
            _castEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHarnessFire)
                _isCasting = false;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidOnFire && actor.DataId == BossDataId)
                _hasBuff = true;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidOnFire && actor.DataId == BossDataId)
                _hasBuff = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_isCasting && world.NowSec > _castEndSec + 0.5f)
                _isCasting = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_isCasting && !_hasBuff)
                return;
            var targetId = world.HasPrimaryBoss ? world.PrimaryBoss.EntityId : 0UL;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Dispel,
                SourceEntityId = targetId,
                TargetEntityId = targetId,
                ActionOrStatusId = _hasBuff ? SidOnFire : AidHarnessFire,
                TriggerAtSec = _isCasting ? _castEndSec : world.NowSec + 1f,
                Severity = 4,
                HintCode = "dispel_on_fire",
                TargetPartyMask = PartyBitMask.All8
            });
            if (_hasBuff && targetId != 0UL)
            {
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = targetId,
                    DataId = BossDataId,
                    Kind = PriorityTargetKind.Dispel,
                    Priority = 80,
                    ReasonCode = "dispel_on_fire"
                });
            }
        }
    }
}
