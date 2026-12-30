using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement1252;

public sealed partial class Criticalengagement1252EncounterScript
{
    // -------------------------------------------------------------------------
    // FTB0: SanguineRecluse (0x482E)
    // -------------------------------------------------------------------------
    private sealed class FTB0SanguineRecluseModule : EncounterModule
    {
        public FTB0SanguineRecluseModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerBlood/FTB0SanguineRecluse.cs
            ActivatePersistentComponent(new Ftb0CryptcallComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43264u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43263u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 3364u, Severity = 4, HintCode = "cleanse" },
            ]));
        }
    }

    private sealed class Ftb0CryptcallComponent : EncounterComponent
    {
        private bool _active;
        private Vector2 _origin;
        private float _rot;
        private float _startSec;
        private float _endSec;

        public Ftb0CryptcallComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(43265u);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 43264u)
                return;
            _active = true;
            _origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _rot = cast.RotationRad;
            _startSec = nowSec;
            var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            _endSec = baseEnd + 3f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 43265u)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitHazard(HazardSpec.Cone(_origin, _rot, 35f, MathF.PI / 3f, _startSec, _endSec, id: 432650u, actionId: 43265u));
        }
    }

    // -------------------------------------------------------------------------
    // FTB1: DemonTablet (0x470A)
    // -------------------------------------------------------------------------
    private static readonly Vector2 Ftb1ArenaCenter = new(700f, 379f);
    private static readonly ArenaBoundsSpec Ftb1DefaultArena = ArenaBoundsSpec.CustomDiff(Ftb1ArenaCenter, 15f, 33f, Ftb1ArenaCenter, 15f, 3.5f);
    private static readonly ArenaBoundsSpec Ftb1RotationArena = ArenaBoundsSpec.CustomDiff(Ftb1ArenaCenter, 15.5f, 33.5f, Ftb1ArenaCenter, 3f, 15f);
    private static readonly ArenaBoundsSpec Ftb1CompleteArena = ArenaBoundsSpec.Rect(Ftb1ArenaCenter, 15f, 33f);

    private sealed class FTB1DemonTabletModule : EncounterModule
    {
        public FTB1DemonTabletModule()
            : base(Ftb1DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerBlood/FTB1DemonTablet/
            ActivatePersistentComponent(new Ftb1ArenaChangesComponent(this));
            var landingKb = ActivatePersistentComponent(new Ftb1LandingKnockbackComponent(this));
            ActivatePersistentComponent(new Ftb1LacunateStreamComponent(this));
            ActivatePersistentComponent(new Ftb1PortentousCometeorBaitComponent(this));
            ActivatePersistentComponent(new Ftb1PortentousCometComponent(this, landingKb));
            var gravTowers = ActivatePersistentComponent(new Ftb1GravityTowersComponent(this));
            ActivatePersistentComponent(new Ftb1EraseGravityComponent(this, gravTowers));

            ActivatePersistentComponent(new SimpleAoeComponent(this, 41812u, HazardShape.Rect, 6f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43293u, HazardShape.Rect, 15f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41717u, HazardShape.Rect, 30f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 41736u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new TowerComponent(this, 41720u, defaultRadiusYalms: 4f, defaultMinSoakers: 4, defaultMaxSoakers: 8));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41732u, HazardShape.Rect, 33f, 1.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41733u, HazardShape.Rect, 33f, 1.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41731u, HazardShape.Cone, 37f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41702u, HazardShape.Circle, 43f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41741u, HazardShape.Rect, 36f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x470Cu, 0x470Bu], priority: 10));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41709u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41734u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41903u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Dispel, ActionId = 0u, StatusId = 4355u, Severity = 3, HintCode = "dispel" },
            ]));
        }
    }

    private sealed class Ftb1ArenaChangesComponent : EncounterComponent
    {
        public Ftb1ArenaChangesComponent(EncounterModule module) : base(module) { }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x00)
            {
                if (mapEffect.State == 0x00020001u)
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, Ftb1DefaultArena);
                else if (mapEffect.State == 0x00080004u)
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, Ftb1CompleteArena);
            }
            else if (mapEffect.Index == 0x01 && mapEffect.State == 0x00020001u)
            {
                Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, Ftb1RotationArena);
            }
        }
    }

    private sealed class Ftb1LandingKnockbackComponent : EncounterComponent
    {
        private struct KbEntry
        {
            public ulong CasterId;
            public Vector2 Origin;
            public float DirRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly KbEntry[] _kbs = new KbEntry[4];
        private int _count;
        private bool _rayActive;
        private Vector2 _rayOrigin;
        private float _rayDirRad;

        public bool IsActive => _count > 0;

        public Ftb1LandingKnockbackComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _rayActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(43794u);
            sink.RegisterOwnedActionId(43294u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 41717u)
            {
                _rayActive = true;
                _rayOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _rayDirRad = cast.RotationRad;
            }
            else if (cast.ActionId == 43794u && _count < _kbs.Length)
            {
                _kbs[_count++] = new KbEntry
                {
                    CasterId = caster.EntityId,
                    Origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    DirRad = cast.RotationRad,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10.5f
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 41717u)
            {
                _rayActive = false;
            }
            else if (cast.ActionId == 43794u)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_kbs[i].CasterId == caster.EntityId)
                    {
                        _count--;
                        _kbs[i] = _kbs[_count];
                        return;
                    }
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var playerPos = world.Player.PosXZ;
            if (_rayActive && OcPointInRect(playerPos, _rayOrigin, OcDir(_rayDirRad), 30f, 0f, 15f))
                return; // Player is on dangerous Ray of Ignorance side; let hazard avoidance move them off first

            for (var i = 0; i < _count; i++)
            {
                var kb = _kbs[i];
                var dir = OcDir(kb.DirRad);
                if (!OcPointInRect(playerPos, kb.Origin, dir, 30f, 0f, 15f))
                    continue;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = kb.Origin,
                    DirectionRad = kb.DirRad,
                    DistanceYalms = 25f,
                    StartSec = kb.StartSec,
                    EndSec = kb.EndSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = Ftb1ArenaCenter + 5.5f * dir,
                    RadiusYalms = 2.5f,
                    Weight = 12f,
                    StartSec = kb.StartSec,
                    EndSec = kb.EndSec,
                    IsMandatory = true,
                    KnockbackDependent = true,
                    TargetPartyMask = PartyBitMask.All8
                });
                return;
            }
        }
    }

    private sealed class Ftb1LacunateStreamComponent : EncounterComponent
    {
        private int _rotateCounter;
        private bool _active;
        private Vector2 _origin;
        private float _rot;
        private float _startSec;
        private float _endSec;

        public Ftb1LacunateStreamComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _rotateCounter = 0;
            _active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(41725u);
            sink.RegisterOwnedActionId(41726u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 41729u && cast.ActionId != 41730u)
                return;

            if (++_rotateCounter == 2)
            {
                _active = true;
                _origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _rot = cast.RotationRad + (cast.ActionId == 41729u ? 1f : -1f) * (MathF.PI * 0.5f);
                _startSec = nowSec;
                var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
                _endSec = baseEnd + 4.2f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 41726u && nowSec > _endSec + 2f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            if (world.NowSec > _endSec + 1.5f)
            {
                _active = false;
                return;
            }
            sink.SubmitHazard(HazardSpec.Rect(_origin, _rot, 34f, 15f, _startSec, _endSec, backLengthYalms: 3f, id: 417260u, actionId: 41726u));
        }
    }

    private sealed class Ftb1PortentousCometeorBaitComponent : EncounterComponent
    {
        private bool _hasMeteor;
        private Vector2 _meteorPos;
        private bool _baitActive;
        private readonly ulong[] _baitTargetIds = new ulong[8];
        private int _baitCount;
        private float _startSec;
        private float _endSec;

        public Ftb1PortentousCometeorBaitComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _hasMeteor = false;
            _baitActive = false;
            _baitCount = 0;
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == 0x1EBD76u)
            {
                _hasMeteor = true;
                _meteorPos = actor.PosXZ;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != 4354u || _baitCount >= _baitTargetIds.Length)
                return;
            for (var i = 0; i < _baitCount; i++)
            {
                if (_baitTargetIds[i] == actor.EntityId)
                    return;
            }
            _baitTargetIds[_baitCount++] = actor.EntityId;
            _baitActive = true;
            _startSec = nowSec;
            _endSec = nowSec + 12f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 41702u)
            {
                _baitActive = false;
                _baitCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_baitActive || !_hasMeteor)
                return;

            var playerIsBait = false;
            for (var i = 0; i < _baitCount; i++)
            {
                if (_baitTargetIds[i] == world.Player.EntityId)
                {
                    playerIsBait = true;
                    break;
                }
            }

            if (playerIsBait)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _meteorPos,
                    RadiusYalms = 1.5f,
                    Weight = 15f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true,
                    TargetPartyMask = PartyBitMask.All8
                });
                return;
            }

            for (var i = 0; i < _baitCount; i++)
            {
                if (world.TryFindActor(_baitTargetIds[i], out var target))
                {
                    sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, 10f, _startSec, _endSec,
                        HazardCertainty.AllyOwnedDynamic, ownerEntityId: target.EntityId, id: 435400u + (uint)i, dangerWeight: 0.6f));
                }
            }
        }
    }

    private sealed class Ftb1PortentousCometComponent : EncounterComponent
    {
        private struct CometEntry
        {
            public ulong TargetId;
            public float DirRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly Ftb1LandingKnockbackComponent _landingKb;
        private readonly CometEntry[] _comets = new CometEntry[4];
        private int _count;

        public Ftb1PortentousCometComponent(EncounterModule module, Ftb1LandingKnockbackComponent landingKb)
            : base(module)
        {
            _landingKb = landingKb;
        }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(41703u);
            sink.RegisterOwnedActionId(41704u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if ((id != 41703u && id != 41704u) || _count >= _comets.Length)
                return;

            _comets[_count++] = new CometEntry
            {
                TargetId = cast.TargetEntityId,
                DirRad = id == 41703u ? MathF.PI : 0f,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 17f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 41703u && cast.ActionId != 41704u)
                return;

            for (var i = 0; i < _count; i++)
            {
                if (_comets[i].TargetId == cast.TargetEntityId)
                {
                    _count--;
                    _comets[i] = _comets[_count];
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var playerPos = world.Player.PosXZ;
            var isPlayerTarget = false;
            var playerCometIdx = -1;
            for (var i = 0; i < _count; i++)
            {
                var c = _comets[i];
                if (world.TryFindActor(c.TargetId, out var target))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = target.PosXZ,
                        TargetEntityId = target.EntityId,
                        RadiusYalms = 4f,
                        Weight = 6f,
                        StartSec = c.StartSec,
                        EndSec = c.EndSec,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
                if (c.TargetId == world.Player.EntityId)
                {
                    isPlayerTarget = true;
                    playerCometIdx = i;
                }
            }

            if (_landingKb.IsActive)
                return;

            for (var i = 0; i < _count; i++)
            {
                var c = _comets[i];
                if (isPlayerTarget && i != playerCometIdx)
                    continue;
                if (!world.TryFindActor(c.TargetId, out var target))
                    continue;
                if (!isPlayerTarget && Vector2.DistanceSquared(playerPos, target.PosXZ) > 16f)
                    continue;

                var dir = OcDir(c.DirRad);
                var dist = 13f;
                if (OcPointInRect(playerPos + 13f * dir, Ftb1ArenaCenter, new Vector2(0f, 1f), 3f, 3f, 15f))
                    dist = (Ftb1ArenaCenter + 6f * dir - playerPos).Length();

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = target.PosXZ,
                    DirectionRad = c.DirRad,
                    DistanceYalms = dist,
                    StartSec = c.StartSec,
                    EndSec = c.EndSec,
                    IsRadial = false,
                    ImmuneCanNegate = false,
                    TargetPartyMask = PartyBitMask.All8
                });
                return;
            }
        }
    }

    private sealed class Ftb1GravityTowersComponent : EncounterComponent
    {
        private struct TowerEntry
        {
            public Vector2 Pos;
            public float StartSec;
            public float EndSec;
            public bool Flying;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[8];
        private int _towerCount;
        private readonly ulong[] _levitating = new ulong[32];
        private int _levCount;

        public Ftb1GravityTowersComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _towerCount = 0;
            _levCount = 0;
        }

        public bool IsLevitating(ulong entityId)
        {
            for (var i = 0; i < _levCount; i++)
            {
                if (_levitating[i] == entityId)
                    return true;
            }
            return false;
        }

        public bool HasUnfilledGroundTower(in EncounterWorldView world)
        {
            for (var i = 0; i < _towerCount; i++)
            {
                if (_towers[i].Flying)
                    continue;
                var inside = 0;
                for (var j = 0; j < world.Actors.Length; j++)
                {
                    ref readonly var a = ref world.Actors[j];
                    if (a.IsPlayer && a.IsAlive && !IsLevitating(a.EntityId) && Vector2.DistanceSquared(a.PosXZ, _towers[i].Pos) <= 16f)
                        inside++;
                }
                if (inside < 8)
                    return true;
            }
            return false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(41711u);
            sink.RegisterOwnedActionId(41713u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if ((id != 41711u && id != 41713u) || _towerCount >= _towers.Length)
                return;

            _towers[_towerCount++] = new TowerEntry
            {
                Pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 21f,
                Flying = id == 41713u
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 41711u || cast.ActionId == 41713u)
                _towerCount = 0;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 41707u || cast.TargetEntityId == 0UL || IsLevitating(cast.TargetEntityId) || _levCount >= _levitating.Length)
                return;
            _levitating[_levCount++] = cast.TargetEntityId;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_towerCount == 0)
                return;

            var playerFlying = IsLevitating(world.Player.EntityId);
            for (var i = 0; i < _towerCount; i++)
            {
                var t = _towers[i];
                if (t.Flying != playerFlying)
                    continue;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = t.Pos,
                    RadiusYalms = 4f,
                    Weight = 8f,
                    StartSec = t.StartSec,
                    EndSec = t.EndSec,
                    IsMandatory = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }
    }

    private sealed class Ftb1EraseGravityComponent : EncounterComponent
    {
        private readonly Ftb1GravityTowersComponent _towers;
        private readonly Vector2[] _statues = new Vector2[4];
        private int _count;
        private float _startSec;
        private float _endSec;

        public Ftb1EraseGravityComponent(EncounterModule module, Ftb1GravityTowersComponent towers)
            : base(module)
        {
            _towers = towers;
        }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(41707u);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 41707u || _count >= _statues.Length)
                return;
            _statues[_count++] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 14f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 41707u)
                _count = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || _towers.HasUnfilledGroundTower(in world))
                return;

            var playerPos = world.Player.PosXZ;
            var bestIdx = 0;
            var bestDist = float.MaxValue;
            for (var i = 0; i < _count; i++)
            {
                var d = Vector2.DistanceSquared(playerPos, _statues[i]);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = _statues[bestIdx],
                RadiusYalms = 4f,
                Weight = 10f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = true,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    // -------------------------------------------------------------------------
    // FTB2: DeadStars (Triton 0x4786, Nereid 0x4787, Phobos 0x4788, forms + DeadStars 0x478D)
    // -------------------------------------------------------------------------
    private static readonly Vector2 Ftb2ArenaCenter = new(-800f, 360f);
    private static readonly ArenaBoundsSpec Ftb2StartingArena = ArenaBoundsSpec.Circle(Ftb2ArenaCenter, 39.5f);
    private static readonly ArenaBoundsSpec Ftb2DefaultArena = ArenaBoundsSpec.Circle(Ftb2ArenaCenter, 30f);
    private static readonly ArenaBoundsSpec Ftb2FistFightArena = ArenaBoundsSpec.CustomDiff(Ftb2ArenaCenter, 30f, 0f, Ftb2ArenaCenter, 12f, 0f);

    private sealed class FTB2DeadStarsModule : EncounterModule
    {
        private bool _sawDeadStars;
        private bool _deadStarsDefeated;

        public FTB2DeadStarsModule()
            : base(Ftb2StartingArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            _sawDeadStars = false;
            _deadStarsDefeated = false;
            RegisterComponents();
        }

        public override void Update(in EncounterWorldView world)
        {
            base.Update(in world);
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != 0x478Du)
                    continue;
                if (a.IsAlive && a.CurrentHp > 1u)
                    _sawDeadStars = true;
                else if (_sawDeadStars && (a.IsDead || a.CurrentHp <= 1u))
                    _deadStarsDefeated = true;
                return;
            }
        }

        public override bool IsEncounterComplete(in EncounterWorldView world) => _deadStarsDefeated;

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerBlood/FTB2DeadStars/
            ActivatePersistentComponent(new Ftb2ArenaChangeComponent(this));
            var decisiveStatus = ActivatePersistentComponent(new Ftb2DecisiveBattleStatusComponent(this));
            ActivatePersistentComponent(new Ftb2DecisiveBattleAoesComponent(this, decisiveStatus));
            ActivatePersistentComponent(new Ftb2PrimordialChaosComponent(this));
            var snowboulder = ActivatePersistentComponent(new Ftb2SnowboulderComponent(this));
            ActivatePersistentComponent(new Ftb2SnowboulderKnockbackComponent(this, snowboulder));
            ActivatePersistentComponent(new Ftb2ChillingCollisionComponent(this));
            ActivatePersistentComponent(new Ftb2IceboundBuffooneryComponent(this));
            ActivatePersistentComponent(new Ftb2ElementalImpactComponent(this));
            ActivatePersistentComponent(new Ftb2FireSpreadComponent(this));
            ActivatePersistentComponent(new Ftb2PhaseChangeComponent(this));
            ActivatePersistentComponent(new Ftb2SixHandedFistfightArenaComponent(this));
            ActivatePersistentComponent(new Ftb2CollateralDamageComponent(this));

            ActivatePersistentComponent(new LineStackComponent(this, 0u, 42502u, lengthYalms: 70f, halfWidthYalms: 5f, durationSec: 5.1f, castActionId: 42500u));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 42502u, lengthYalms: 70f, halfWidthYalms: 5f, durationSec: 6.2f, castActionId: 42503u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 70f, 0.785f, actionId: 42498u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42551u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42550u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42549u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42431u, HazardShape.Cone, 60f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42430u, HazardShape.Cone, 60f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42429u, HazardShape.Cone, 60f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new TetherComponent(this, 246u, TetherMechanicKind.StretchTether, distanceYalms: 8f));
            ActivatePersistentComponent(new StackWithIconComponent(this, 100u, 42450u, 8f, durationSec: 7.8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42442u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 42445u, lengthYalms: 40f, halfWidthYalms: 4f, durationSec: 5f, castActionId: 42444u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42472u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42479u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42478u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42480u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42457u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42460u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42469u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42470u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42473u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42493u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42558u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42559u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42454u, StatusId = 0u, Severity = 5, HintCode = "enrage" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42438u, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }
    }

    private sealed class Ftb2ArenaChangeComponent : EncounterComponent
    {
        private bool _active;
        private float _startSec;
        private float _endSec;

        public Ftb2ArenaChangeComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 42490u)
                return;
            _active = true;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 1.1f;
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == 0x1EBDACu)
            {
                Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, Ftb2DefaultArena);
                _active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitHazard(HazardSpec.Donut(Ftb2ArenaCenter, 30f, 40f, _startSec, _endSec, id: 424900u, actionId: 42490u));
        }
    }

    private sealed class Ftb2DecisiveBattleStatusComponent : EncounterComponent
    {
        private struct TetherPair
        {
            public ulong PlayerId;
            public ulong BossId;
        }

        private readonly TetherPair[] _pairs = new TetherPair[48];
        private int _pairCount;
        private bool _active;

        public ulong GetAssignedBossId(ulong playerId)
        {
            if (!_active || playerId == 0UL)
                return 0UL;
            for (var i = 0; i < _pairCount; i++)
            {
                if (_pairs[i].PlayerId == playerId)
                    return _pairs[i].BossId;
            }
            return 0UL;
        }

        public Ftb2DecisiveBattleStatusComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _pairCount = 0;
            _active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(249u);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 249u || !source.IsPlayer)
                return;
            _active = true;
            for (var i = 0; i < _pairCount; i++)
            {
                if (_pairs[i].PlayerId == source.EntityId)
                {
                    _pairs[i].BossId = tether.TargetEntityId;
                    return;
                }
            }
            if (_pairCount < _pairs.Length)
                _pairs[_pairCount++] = new TetherPair { PlayerId = source.EntityId, BossId = tether.TargetEntityId };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id == 42551u || id == 42550u || id == 42549u)
            {
                _active = false;
                _pairCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var assignedBossId = GetAssignedBossId(world.Player.EntityId);
            if (assignedBossId == 0UL)
                return;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (!a.IsAlive || (a.DataId != 0x4786u && a.DataId != 0x4787u && a.DataId != 0x4788u))
                    continue;
                if (a.EntityId != assignedBossId)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = 100,
                        ReasonCode = "decisive_battle_wrong_boss"
                    });
                }
            }
        }
    }

    private sealed class Ftb2DecisiveBattleAoesComponent : EncounterComponent
    {
        private readonly Ftb2DecisiveBattleStatusComponent _status;
        private readonly Vector2[] _origins = new Vector2[3];
        private readonly ulong[] _bossIds = new ulong[3];
        private int _count;
        private float _startSec;
        private float _endSec;

        public Ftb2DecisiveBattleAoesComponent(EncounterModule module, Ftb2DecisiveBattleStatusComponent status)
            : base(module)
        {
            _status = status;
        }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(42490u);
            sink.RegisterOwnedActionId(42491u);
            sink.RegisterOwnedActionId(42492u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if ((id != 42490u && id != 42491u && id != 42492u) || _count >= 3)
                return;

            _origins[_count] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _bossIds[_count] = caster.EntityId;
            _count++;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 42490u)
                _count = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count < 3)
                return;

            // Sample exclusive ring points (inside exactly 1 boss 35y circle, outside other 2)
            var assigned = _status.GetAssignedBossId(world.Player.EntityId);
            var bestScore = -1f;
            var bestPos = Ftb2ArenaCenter;
            for (var s = 0; s < 36; s++)
            {
                var ang = s * (MathF.PI * 2f / 36f);
                var p = Ftb2ArenaCenter + 26f * OcDir(ang);
                var insideCount = 0;
                var insideAssigned = false;
                var minMargin = float.MaxValue;
                for (var b = 0; b < 3; b++)
                {
                    var d = Vector2.Distance(p, _origins[b]);
                    if (d <= 35f)
                    {
                        insideCount++;
                        if (assigned == 0UL || _bossIds[b] == assigned)
                            insideAssigned = true;
                        var m = 35f - d;
                        if (m < minMargin)
                            minMargin = m;
                    }
                    else
                    {
                        var m = d - 35f;
                        if (m < minMargin)
                            minMargin = m;
                    }
                }
                if (insideCount == 1 && insideAssigned && minMargin > bestScore)
                {
                    bestScore = minMargin;
                    bestPos = p;
                }
            }

            if (bestScore >= 0f)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = bestPos,
                    RadiusYalms = 4f,
                    Weight = 14f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }
    }

    private sealed class Ftb2PrimordialChaosComponent : EncounterComponent
    {
        private readonly Vector2[] _blue = new Vector2[4];
        private readonly Vector2[] _red = new Vector2[4];
        private int _blueCount;
        private int _redCount;
        private int _numTelegraphCasts;
        private int _numCasts;
        private bool _active;
        private Vector2 _activeBlue;
        private Vector2 _activeRed;
        private float _startSec;
        private float _endSec;
        private int _playerTemp;
        private ulong _localPlayerId;

        public Ftb2PrimordialChaosComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _blueCount = 0;
            _redCount = 0;
            _numTelegraphCasts = 0;
            _numCasts = 0;
            _active = false;
            _playerTemp = 0;
            _localPlayerId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(42463u);
            sink.RegisterOwnedActionId(42464u);
            sink.RegisterOwnedActionId(42467u);
            sink.RegisterOwnedActionId(42468u);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (_numTelegraphCasts == 0 && actor.IsLocalPlayer && (status.StatusId == 4441u || status.StatusId == 4442u))
                _playerTemp = (status.StatusId == 4441u ? 1 : -1) * status.ExtraParam;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && actor.IsDead && (status.StatusId == 4441u || status.StatusId == 4442u))
                _playerTemp = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            if (cast.ActionId == 42464u && _blueCount < _blue.Length)
            {
                _numTelegraphCasts++;
                _blue[_blueCount++] = loc;
                TryInit(nowSec);
            }
            else if (cast.ActionId == 42463u && _redCount < _red.Length)
            {
                _red[_redCount++] = loc;
                TryInit(nowSec);
            }
        }

        private void TryInit(float nowSec)
        {
            if (_active || _blueCount == 0 || _redCount == 0)
                return;

            _activeBlue = _blue[0];
            _activeRed = _red[0];
            _blueCount--;
            for (var i = 0; i < _blueCount; i++)
                _blue[i] = _blue[i + 1];
            _redCount--;
            for (var i = 0; i < _redCount; i++)
                _red[i] = _red[i + 1];

            _startSec = nowSec;
            _endSec = nowSec + (_numCasts == 0 ? 9f : 5.6f);
            _active = true;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 42467u && cast.ActionId != 42468u)
                return;

            if (_localPlayerId != 0UL && cast.TargetEntityId == _localPlayerId)
                _playerTemp += cast.ActionId == 42468u ? -1 : 1;

            if ((++_numCasts & 3) == 0)
            {
                _active = false;
                TryInit(nowSec);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            _localPlayerId = world.Player.EntityId;
            // Sync authoritative player temperature if status present
            if (world.TryGetStatus(world.Player.EntityId, 4441u, out var hot))
                _playerTemp = hot.ExtraParam;
            else if (world.TryGetStatus(world.Player.EntityId, 4442u, out var cold))
                _playerTemp = -cold.ExtraParam;

            if (_playerTemp > 0)
            {
                // Hot: stand inside blue (cold), outside red (hot)
                sink.SubmitHazard(HazardSpec.Circle(_activeRed, 22f, _startSec, _endSec, id: 424630u, actionId: 42463u));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _activeBlue,
                    RadiusYalms = 20f,
                    Weight = 12f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            else if (_playerTemp < 0)
            {
                // Cold: stand inside red (hot), outside blue (cold)
                sink.SubmitHazard(HazardSpec.Circle(_activeBlue, 22f, _startSec, _endSec, id: 424640u, actionId: 42464u));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _activeRed,
                    RadiusYalms = 20f,
                    Weight = 12f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            else
            {
                sink.SubmitHazard(HazardSpec.Circle(_activeBlue, 22f, _startSec, _endSec, id: 424640u, actionId: 42464u));
                sink.SubmitHazard(HazardSpec.Circle(_activeRed, 22f, _startSec, _endSec, id: 424630u, actionId: 42463u));
            }
        }
    }

    private sealed class Ftb2SnowboulderComponent : EncounterComponent
    {
        private struct ChargeEntry
        {
            public Vector2 Start;
            public Vector2 End;
            public float StartSec;
            public float EndSec;
        }

        private readonly ChargeEntry[] _charges = new ChargeEntry[6];
        private int _count;
        private bool _playerVulnerable;
        private ulong _localPlayerId;
        private int _numCasts;

        public bool PlayerVulnerable => _playerVulnerable;

        public Ftb2SnowboulderComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _playerVulnerable = false;
            _localPlayerId = 0UL;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(42447u);
            sink.RegisterOwnedActionId(42448u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 42447u || _count >= _charges.Length)
                return;
            _charges[_count++] = new ChargeEntry
            {
                Start = caster.PosXZ,
                End = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                StartSec = nowSec,
                EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 0.1f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 42448u)
                return;
            if (_localPlayerId != 0UL && cast.TargetEntityId == _localPlayerId)
                _playerVulnerable = true;
            if (_count > 0)
            {
                _count--;
                for (var i = 0; i < _count; i++)
                    _charges[i] = _charges[i + 1];
            }
            _numCasts++;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            _localPlayerId = world.Player.EntityId;
            if (_count == 0)
                return;

            var max = _count > 2 ? 2 : _count;
            for (var i = 0; i < max; i++)
            {
                var c = _charges[i];
                var delta = c.End - c.Start;
                var len = delta.Length();
                if (len < 0.1f)
                    continue;
                var rot = OcAngleFromDir(delta);
                if (_playerVulnerable)
                {
                    sink.SubmitHazard(HazardSpec.Rect(c.Start, rot, len, 5f, c.StartSec, c.EndSec, id: 424470u + (uint)i, actionId: 42447u));
                }
                else
                {
                    var mid = (c.Start + c.End) * 0.5f;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = mid,
                        RadiusYalms = 4f,
                        Weight = i == 0 ? 10f : 6f,
                        StartSec = c.StartSec,
                        EndSec = c.EndSec,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }
        }
    }

    private sealed class Ftb2SnowboulderKnockbackComponent : EncounterComponent
    {
        private struct KbEntry
        {
            public Vector2 Origin;
            public Vector2 End;
            public float StartSec;
            public float EndSec;
        }

        private readonly Ftb2SnowboulderComponent _charge;
        private readonly KbEntry[] _kbs = new KbEntry[6];
        private int _count;

        public Ftb2SnowboulderKnockbackComponent(EncounterModule module, Ftb2SnowboulderComponent charge)
            : base(module)
        {
            _charge = charge;
        }

        public override void Reset() => _count = 0;

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 42447u || _count >= _kbs.Length)
                return;
            _kbs[_count++] = new KbEntry
            {
                Origin = caster.PosXZ,
                End = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                StartSec = nowSec,
                EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 0.1f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 42448u && _count > 0)
            {
                _count--;
                for (var i = 0; i < _count; i++)
                    _kbs[i] = _kbs[i + 1];
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || _charge.PlayerVulnerable)
                return;

            var kb = _kbs[0];
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = kb.Origin,
                DirectionRad = OcAngleFromDir(kb.End - kb.Origin),
                DistanceYalms = 10f,
                StartSec = kb.StartSec,
                EndSec = kb.EndSec,
                IsRadial = false,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = Ftb2ArenaCenter,
                RadiusYalms = 20f,
                Weight = 8f,
                StartSec = kb.StartSec,
                EndSec = kb.EndSec,
                KnockbackDependent = true,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private sealed class Ftb2ChillingCollisionComponent : EncounterComponent
    {
        private bool _active;
        private Vector2 _origin;
        private float _startSec;
        private float _endSec;

        public Ftb2ChillingCollisionComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(42422u);
            sink.RegisterOwnedActionId(42452u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 42422u)
                return;
            _active = true;
            _origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1.2f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 42452u)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _origin,
                DistanceYalms = 21f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = _origin,
                RadiusYalms = 9f,
                Weight = 14f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = true,
                KnockbackDependent = true,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private sealed class Ftb2IceboundBuffooneryComponent : EncounterComponent
    {
        public Ftb2IceboundBuffooneryComponent(EncounterModule module) : base(module) { }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var frozenActive = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.IsAlive && (a.DataId == 0x4816u || a.DataId == 0x4817u))
                {
                    frozenActive = true;
                    break;
                }
            }
            if (!frozenActive)
                return;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.IsAlive && a.IsHostile && a.DataId != 0x4787u)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = 100,
                        ReasonCode = "icebound_buffoonery"
                    });
                }
            }
        }
    }

    private sealed class Ftb2ElementalImpactComponent : EncounterComponent
    {
        private readonly Vector2[] _towers = new Vector2[4];
        private int _count;
        private float _startSec;
        private float _endSec;

        public Ftb2ElementalImpactComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(42432u);
            sink.RegisterOwnedActionId(42433u);
            sink.RegisterOwnedActionId(42434u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if ((id != 42432u && id != 42433u && id != 42434u) || _count >= _towers.Length)
                return;
            _towers[_count++] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id == 42432u || id == 42433u || id == 42434u)
                _count = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || world.Player.Role != JobRole.Tank)
                return;

            var allowed = PartyBitMask.Empty;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var p = ref world.Party[i];
                if (p.Role == JobRole.Tank)
                {
                    var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                    if ((uint)slot < 8u)
                        allowed = allowed.With(slot);
                }
            }
            if (world.PlayerSlot >= 0)
                allowed = allowed.With(world.PlayerSlot);
            if (allowed.IsEmpty)
                allowed = PartyBitMask.All8;

            if (_count == 1)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _towers[0],
                    RadiusYalms = 5f,
                    Weight = 12f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true,
                    TargetPartyMask = allowed
                });
                return;
            }

            var slotCount = Math.Min(_count, 8);
            var slots = default(SlotCandidateBuffer8);
            for (var i = 0; i < slotCount; i++)
            {
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = _towers[i],
                    CoreRadiusYalms = 5f,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true,
                    MinSoakers = 1,
                    MaxSoakers = 1
                };
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = 42432u,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = (byte)slotCount,
                Slots = slots,
                ResolveAtSec = _endSec,
                AllowedPartyMask = allowed,
                IsSingleSoakerTowerSet = true
            });
        }
    }

    private sealed class Ftb2FireSpreadComponent : EncounterComponent
    {
        private readonly Vector2[] _towers = new Vector2[4];
        private int _count;
        private float _startSec;
        private float _endSec;

        public Ftb2FireSpreadComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(43272u);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if ((id != 42432u && id != 42433u && id != 42434u) || _count >= _towers.Length)
                return;
            _towers[_count++] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.5f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 43272u)
                _count = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || world.Player.Role != JobRole.Tank)
                return;

            uint idx = 0u;
            for (var t = 0; t < _count; t++)
            {
                var tp = _towers[t];
                var minHealer = float.MaxValue;
                var minDd = float.MaxValue;
                var healerPos = Vector2.Zero;
                var ddPos = Vector2.Zero;
                var hasHealer = false;
                var hasDd = false;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (!a.IsPlayer || !a.IsAlive || a.Role == JobRole.Tank)
                        continue;
                    var dSq = Vector2.DistanceSquared(a.PosXZ, tp);
                    if (a.Role == JobRole.Healer && dSq < minHealer)
                    {
                        minHealer = dSq;
                        healerPos = a.PosXZ;
                        hasHealer = true;
                    }
                    else if (a.Role != JobRole.Healer && a.Role != JobRole.None && dSq < minDd)
                    {
                        minDd = dSq;
                        ddPos = a.PosXZ;
                        hasDd = true;
                    }
                }

                if (hasHealer)
                    sink.SubmitHazard(HazardSpec.Cone(tp, OcAngleFromDir(healerPos - tp), 60f, MathF.PI / 3f, _startSec, _endSec, id: 432720u + idx++, actionId: 43272u));
                if (hasDd)
                    sink.SubmitHazard(HazardSpec.Cone(tp, OcAngleFromDir(ddPos - tp), 60f, MathF.PI / 3f, _startSec, _endSec, id: 432720u + idx++, actionId: 43272u));
            }
        }
    }

    private sealed class Ftb2PhaseChangeComponent : EncounterComponent
    {
        public bool PhaseChanged { get; private set; }

        public Ftb2PhaseChangeComponent(EncounterModule module) : base(module) { }

        public override void Reset() => PhaseChanged = false;

        public override void OnActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec)
        {
            if (yellId == 18519)
                PhaseChanged = true;
        }
    }

    private sealed class Ftb2SixHandedFistfightArenaComponent : EncounterComponent
    {
        public Ftb2SixHandedFistfightArenaComponent(EncounterModule module) : base(module) { }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 42472u)
                Module.SetArenaModifier(12, 22, ArenaModifierOp.ReplaceOuter, Ftb2FistFightArena);
        }
    }

    private sealed class Ftb2CollateralDamageComponent : EncounterComponent
    {
        private readonly ulong[] _targets = new ulong[48];
        private int _count;
        private float _startSec;
        private float _endSec;

        public Ftb2CollateralDamageComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(42481u);
            sink.RegisterOwnedActionId(42482u);
            sink.RegisterOwnedActionId(42483u);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 42477u || _count > 0)
                return;

            // Populate from RunState/Emit snapshot next frame; mark armed via negative sentinel
            _count = -1;
            _startSec = nowSec;
            _endSec = nowSec + 7.2f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id != 42481u && id != 42482u && id != 42483u)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_targets[i] == cast.TargetEntityId)
                {
                    _count--;
                    _targets[i] = _targets[_count];
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == -1)
            {
                _count = 0;
                for (var i = 0; i < world.Actors.Length && _count < _targets.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.IsPlayer && a.IsAlive)
                        _targets[_count++] = a.EntityId;
                }
            }

            if (_count <= 0)
                return;

            uint idx = 0u;
            for (var i = 0; i < _count; i++)
            {
                var id = _targets[i];
                if (id == world.Player.EntityId)
                    continue;
                if (world.TryFindActor(id, out var target) && target.IsAlive)
                {
                    sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, 4f, _startSec, _endSec,
                        HazardCertainty.AllyOwnedDynamic, ownerEntityId: target.EntityId, id: 424810u + idx++, actionId: 42481u));
                }
            }
        }
    }
}
