using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex75;

/// <summary>
/// Hand-authored encounter script from BossModReborn CFC 1116 for duty 'ex75' (Territory 1362).
/// Models Ex8Enuo including dynamic arena expansion for add phase, StayMove status polarity fix
/// (FreezingUp 3523 = Freezing, ChainsOfCondemnation 4562 = NoMovement), DeepFreeze spreads,
/// Vacuum voidzones/dashes/arcs, GazeOfTheVoid cone and clockwise-paired orb soaks,
/// Dense/Airy Emptiness role-baited cones, NaughtGrows wild charges and boss/arena AoEs,
/// Meltdown, PassageOfNaught, DimensionZero line stack, NaughtHunts chasing AoEs and jump tethers,
/// EmptyShadow towers with cone exclusion, Gauntlet forbidden-add targeting, and add phase mechanics.
/// </summary>
public sealed class Ex75EncounterScript : EcsEncounterModule
{
    public const string Key = "ex75";
    public const uint MapTerritoryId = 1362u;

    private const ushort TagLoomingEmptiness = 10;
    private const ushort TagPhase3ArenaReset = 11;
    private const ushort TagBeaconInTheDark = 12;
    private const ushort ModIdAddPhaseArena = 10;
    private const short ModPrioAddPhaseArena = 20;

    public const uint OidEnuo = 0x4DC1u;
    public const uint OidVoidSoakSmall = 0x4DC5u;
    public const uint OidVoidSoakLarge = 0x4DC6u;
    public const uint OidVoidVacuum = 0x4DC4u;
    public const uint OidLoomingShadow = 0x4DC7u;
    public const uint OidProtectiveShadow = 0x4DC8u;
    public const uint OidAggressiveShadow = 0x4DC9u;
    public const uint OidSoothingShadow = 0x4DCAu;
    public const uint OidBeaconInTheDark = 0x4DCBu;
    public const uint OidNaughtHuntChaser = 0x4EB5u;

    public const uint SidFreezingUp = 3523u;
    public const uint SidChainsOfCondemnation = 4562u;
    public const uint SidDisease = 3943u;

    public const uint AidLoomingEmptinessKillzone = 49369u;
    public const uint AidMeteorain = 50049u;
    public const uint AidMeltdown = 50040u;
    public const uint AidDeepFreezeCastBar = 50043u;
    public const uint AidLightlessWorldCastbar = 50029u;
    public const uint AidAlmagest = 49972u;
    public const uint AidDrainTouch = 50018u;
    public const uint AidSelfDestruct = 50799u;
    public const uint AidShroudedHolyTargets = 50046u;

    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex75EncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f));
        b.StayMoveStatus(SidFreezingUp, StatusFactPolarity.Freezing);
        b.StayMoveStatus(SidChainsOfCondemnation, StatusFactPolarity.NoMovement);
        b.StatusPairTargetRule(new StatusPairTargetRule
        {
            PlayerStatusStart = 5357u,
            EnemyStatusStart = 5365u,
            RangeLen = 8u,
            MatchedDirective = TargetDirectiveKind.Exclusive,
            UnmatchedWhenActive = TargetDirectiveKind.Forbidden,
            ExcludeWhenInactive = true,
            BypassStatusDamageGate = true,
            ExcludeAtOneHp = true,
            Priority = 50
        });

        b.Action(AidLoomingEmptinessKillzone, TagLoomingEmptiness);
        b.Action(AidLightlessWorldCastbar, TagPhase3ArenaReset);
        b.Action(AidAlmagest, TagPhase3ArenaReset);
        b.MapEffect(0, 0x00080004u, TagPhase3ArenaReset);
        b.Oid(OidBeaconInTheDark, TagBeaconInTheDark, priorityHint: 25);

        b.On(MechEventKind.CastStarted, TagLoomingEmptiness)
            .SetArenaModifier(ModIdAddPhaseArena, ModPrioAddPhaseArena, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenterXZ, 40f));
        b.On(MechEventKind.CastStarted, TagPhase3ArenaReset)
            .ClearArenaModifier(ModIdAddPhaseArena);
        b.On(MechEventKind.MapEffect, TagPhase3ArenaReset)
            .ClearArenaModifier(ModIdAddPhaseArena);
        b.On(MechEventKind.ActorDeath, TagBeaconInTheDark)
            .ClearArenaModifier(ModIdAddPhaseArena);
        b.On(MechEventKind.ActorDestroyed, TagBeaconInTheDark)
            .ClearArenaModifier(ModIdAddPhaseArena);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMeteorain, severity: 3, hintCode: "meteorain");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMeltdown, severity: 3, hintCode: "meltdown");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDeepFreezeCastBar, severity: 3, hintCode: "deep_freeze");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSelfDestruct, severity: 4, hintCode: "self_destruct");
        b.CombatHint(CombatHintKind.Cleanse, statusId: SidDisease, severity: 4, hintCode: "cleanse_disease");
        b.CombatHint(CombatHintKind.Interrupt, actionId: AidDrainTouch, severity: 4, hintCode: "interrupt_drain_touch");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAlmagest, severity: 4, hintCode: "almagest");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLightlessWorldCastbar, severity: 4, hintCode: "lightless_world");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Ex75DeepFreezeComponent(this));
        ActivatePersistentComponent(new Ex75VacuumComponent(this));
        ActivatePersistentComponent(new Ex75GazeOfTheVoidSoaksComponent(this));
        ActivatePersistentComponent(new Ex75DenseAiryEmptinessComponent(this));
        ActivatePersistentComponent(new Ex75NaughtGrowsComponent(this));
        ActivatePersistentComponent(new Ex75MeltdownComponent(this));
        ActivatePersistentComponent(new Ex75PassageOfNaughtComponent(this));
        ActivatePersistentComponent(new Ex75DimensionZeroComponent(this));
        ActivatePersistentComponent(new Ex75NaughtHuntsComponent(this));
        ActivatePersistentComponent(new Ex75EmptyShadowTowerComponent(this));
        ActivatePersistentComponent(new Ex75GauntletComponent(this));
        ActivatePersistentComponent(new Ex75AddsMechanicsComponent(this));
        ActivatePersistentComponent(new AddsPriorityComponent(
            this,
            [OidBeaconInTheDark],
            priority: 25,
            reasonCode: "focus_beacon"));
        ActivatePersistentComponent(new AddsPriorityComponent(
            this,
            [OidProtectiveShadow, OidSoothingShadow, OidAggressiveShadow],
            priority: 20,
            reasonCode: "focus_small_add"));
        ActivatePersistentComponent(new AddsPriorityComponent(
            this,
            [OidLoomingShadow],
            priority: 10,
            reasonCode: "focus_looming_shadow"));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidShroudedHolyTargets, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }

    private sealed class Ex75DeepFreezeComponent : EncounterComponent
    {
        private const uint AidDeepFreeze = 50044u;
        private const int MaxSpreads = 8;

        private struct SpreadEntry
        {
            public bool Active;
            public ulong TargetId;
            public Vector2 FallbackPosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxSpreads];
        private bool _moveActive;
        private float _moveStartSec;
        private float _moveEndSec;

        public Ex75DeepFreezeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_spreads, 0, _spreads.Length);
            _moveActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDeepFreeze);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDeepFreeze)
                return;

            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.0f;
            _moveActive = true;
            _moveStartSec = nowSec;
            _moveEndSec = endSec;

            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.EntityId;
            for (var i = 0; i < MaxSpreads; i++)
            {
                if (!_spreads[i].Active)
                {
                    _spreads[i] = new SpreadEntry
                    {
                        Active = true,
                        TargetId = targetId,
                        FallbackPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        StartSec = nowSec,
                        EndSec = endSec
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDeepFreeze)
                return;
            Array.Clear(_spreads, 0, _spreads.Length);
            _moveActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_moveActive && world.NowSec > _moveEndSec + 0.5f)
                _moveActive = false;
            for (var i = 0; i < MaxSpreads; i++)
            {
                if (_spreads[i].Active && world.NowSec > _spreads[i].EndSec + 0.5f)
                    _spreads[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_moveActive && world.NowSec < _moveEndSec - 1.0f)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Freezing,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = _moveStartSec,
                    EndSec = _moveEndSec - 1.0f,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            for (var i = 0; i < MaxSpreads; i++)
            {
                if (!_spreads[i].Active)
                    continue;
                ref readonly var s = ref _spreads[i];
                var pos = world.TryFindActor(s.TargetId, out var tgt) ? tgt.PosXZ : s.FallbackPosXZ;
                var isSelf = s.TargetId == world.Player.EntityId;
                sink.SubmitHazard(HazardSpec.Circle(
                    pos,
                    10f,
                    s.StartSec,
                    s.EndSec,
                    certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: s.TargetId,
                    id: AidDeepFreeze + (uint)i,
                    dangerWeight: 3.0f,
                    actionId: AidDeepFreeze));
            }
        }
    }

    private sealed class Ex75VacuumComponent : EncounterComponent
    {
        private const uint AidSilentTorrentDash3 = 49995u;
        private const uint AidSilentTorrentDash = 49996u;
        private const uint AidSilentTorrentDash2 = 49997u;
        private const uint AidSilentTorrentArc3 = 49998u;
        private const uint AidSilentTorrentArc1 = 49999u;
        private const uint AidSilentTorrentArc2 = 50000u;

        private const int MaxCasts = 16;
        private const int MaxVacuums = 16;

        private struct CastEntry
        {
            public bool Active;
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float HalfAngleRad;
            public bool IsArc;
            public float StartSec;
            public float EndSec;
        }

        private struct VacuumTrack
        {
            public bool Active;
            public ulong EntityId;
            public Vector2 LastPosXZ;
            public bool MovedThisFrame;
        }

        private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
        private readonly VacuumTrack[] _vacuums = new VacuumTrack[MaxVacuums];

        public Ex75VacuumComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _casts.Length);
            Array.Clear(_vacuums, 0, _vacuums.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSilentTorrentDash3);
            sink.RegisterOwnedActionId(AidSilentTorrentDash);
            sink.RegisterOwnedActionId(AidSilentTorrentDash2);
            sink.RegisterOwnedActionId(AidSilentTorrentArc3);
            sink.RegisterOwnedActionId(AidSilentTorrentArc1);
            sink.RegisterOwnedActionId(AidSilentTorrentArc2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var isDash = cast.ActionId == AidSilentTorrentDash || cast.ActionId == AidSilentTorrentDash2 || cast.ActionId == AidSilentTorrentDash3;
            var halfAngle = cast.ActionId switch
            {
                AidSilentTorrentArc1 => 20f * (MathF.PI / 180f),
                AidSilentTorrentArc2 => 30f * (MathF.PI / 180f),
                AidSilentTorrentArc3 => 10f * (MathF.PI / 180f),
                _ => 0f
            };
            if (!isDash && halfAngle <= 0f)
                return;

            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            for (var i = 0; i < MaxCasts; i++)
            {
                if (!_casts[i].Active)
                {
                    _casts[i] = new CastEntry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        ActionId = cast.ActionId,
                        // Self-cast DonutSector arcs center on caster.PosXZ (100,100); dash telegraphs use cast.LocationXZ.
                        OriginXZ = isDash && cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        HalfAngleRad = halfAngle,
                        IsArc = !isDash,
                        StartSec = MathF.Max(nowSec, endSec - 0.35f),
                        EndSec = endSec
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_casts[i].Active && _casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    _casts[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_casts[i].Active && world.NowSec > _casts[i].EndSec + 0.5f)
                    _casts[i].Active = false;
            }

            // Track stationary VoidVacuum actors (DataId 0x4DC4, RenderFlags == 0, >2y from center).
            for (var i = 0; i < MaxVacuums; i++)
                _vacuums[i].Active = false;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != OidVoidVacuum || a.IsDead || a.RenderFlags != 0u || a.EventState == 7)
                    continue;

                var pos = a.PosXZ;
                if (Vector2.DistanceSquared(pos, world.Arena.CenterXZ) <= 4f)
                    continue;
                if (pos.LengthSquared() <= 4f && world.Arena.CenterXZ.LengthSquared() > 25f)
                    continue;
                var maxExtent = MathF.Max(world.Arena.HalfWidthOrRadius, world.Arena.HalfLength) + 5f;
                if (world.Arena.Shape != ArenaShape.Unbounded && maxExtent > 5f &&
                    (MathF.Abs(pos.X - world.Arena.CenterXZ.X) > maxExtent || MathF.Abs(pos.Y - world.Arena.CenterXZ.Y) > maxExtent))
                    continue;

                var idx = -1;
                var prevPos = pos;
                var hadPrev = false;
                for (var j = 0; j < MaxVacuums; j++)
                {
                    if (_vacuums[j].EntityId == a.EntityId)
                    {
                        idx = j;
                        prevPos = _vacuums[j].LastPosXZ;
                        hadPrev = true;
                        break;
                    }
                    if (!_vacuums[j].Active && idx < 0)
                        idx = j;
                }
                if (idx >= 0)
                {
                    _vacuums[idx] = new VacuumTrack
                    {
                        Active = true,
                        EntityId = a.EntityId,
                        LastPosXZ = pos,
                        MovedThisFrame = hadPrev && Vector2.DistanceSquared(pos, prevPos) > 1e-4f
                    };
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxVacuums; i++)
            {
                if (!_vacuums[i].Active || _vacuums[i].MovedThisFrame)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    _vacuums[i].LastPosXZ,
                    7f,
                    world.NowSec,
                    world.NowSec + 1.0f,
                    id: OidVoidVacuum + (uint)i,
                    dangerWeight: 2.0f,
                    actionId: AidSilentTorrentDash));
            }

            for (var i = 0; i < MaxCasts; i++)
            {
                if (!_casts[i].Active)
                    continue;
                ref readonly var c = ref _casts[i];
                if (!c.IsArc)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.OriginXZ,
                        7f,
                        c.StartSec,
                        c.EndSec,
                        id: c.ActionId + (uint)i,
                        dangerWeight: 2.0f,
                        actionId: c.ActionId));
                }
                else
                {
                    sink.SubmitHazard(new HazardSpec
                    {
                        Id = c.ActionId + (uint)i,
                        ActionId = c.ActionId,
                        Shape = HazardShape.DonutSector,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = c.OriginXZ,
                        FacingRad = c.FacingRad,
                        Param1 = 19f,
                        Param2 = 17f,
                        Param3 = c.HalfAngleRad,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = c.StartSec,
                        EndSec = c.EndSec,
                        DangerWeight = 2.0f
                    });
                }
            }
        }
    }

    private sealed class Ex75GazeOfTheVoidSoaksComponent : EncounterComponent
    {
        private const uint AidGazeOfTheVoid2 = 50005u;
        private const uint AidBurst = 50006u;
        private const uint AidViolentBurst = 50007u;
        private const uint TetherClockSlow = 406u;
        private const uint TetherClockFast = 407u;
        private const uint SidMagicVulnerabilityUp = 2941u;
        private const float ConeHalfAngleRad = 22.5f * (MathF.PI / 180f);

        private const int MaxOrbs = 8;
        private const int MaxCones = 24;

        private struct OrbEntry
        {
            public bool Active;
            public ulong EntityId;
            public bool Imminent;
            public bool Big;
            public int ClockOrder;
            public Vector2 LastPosXZ;
        }

        private struct ConeEntry
        {
            public bool Active;
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly OrbEntry[] _orbs = new OrbEntry[MaxOrbs];
        private readonly ConeEntry[] _cones = new ConeEntry[MaxCones];
        private readonly float[] _vulnExpireSec = new float[8];
        private bool _ordered;

        public Ex75GazeOfTheVoidSoaksComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_orbs, 0, _orbs.Length);
            Array.Clear(_cones, 0, _cones.Length);
            Array.Clear(_vulnExpireSec, 0, _vulnExpireSec.Length);
            _ordered = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGazeOfTheVoid2);
            sink.RegisterOwnedActionId(AidBurst);
            sink.RegisterOwnedActionId(AidViolentBurst);
            sink.RegisterOwnedTetherId(TetherClockSlow);
            sink.RegisterOwnedTetherId(TetherClockFast);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherClockSlow && tether.TetherId != TetherClockFast)
                return;

            for (var i = 0; i < MaxOrbs; i++)
            {
                if (_orbs[i].Active && _orbs[i].EntityId == source.EntityId)
                    return;
            }
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (!_orbs[i].Active)
                {
                    _orbs[i] = new OrbEntry
                    {
                        Active = true,
                        EntityId = source.EntityId,
                        Imminent = tether.TetherId == TetherClockFast,
                        Big = source.DataId == OidVoidSoakLarge,
                        ClockOrder = -1,
                        LastPosXZ = source.PosXZ
                    };
                    OrganizeOrbs();
                    return;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidGazeOfTheVoid2)
                return;
            for (var i = 0; i < MaxCones; i++)
            {
                if (!_cones[i].Active)
                {
                    _cones[i] = new ConeEntry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidGazeOfTheVoid2)
                return;
            for (var i = 0; i < MaxCones; i++)
            {
                if (_cones[i].Active && _cones[i].CasterId == caster.EntityId)
                    _cones[i].Active = false;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGazeOfTheVoid2)
            {
                for (var i = 0; i < MaxCones; i++)
                {
                    if (_cones[i].Active &&
                        (_cones[i].CasterId == caster.EntityId ||
                         (MathF.Abs(MechanicsMath.WrapAngleRad(_cones[i].FacingRad - cast.RotationRad)) < 0.05f &&
                          MathF.Abs(_cones[i].EndSec - nowSec) < 1.0f)))
                        _cones[i].Active = false;
                }
                return;
            }
            if (cast.ActionId != AidBurst && cast.ActionId != AidViolentBurst)
                return;

            var matchedOrder = -1;
            var remaining = 0;
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (!_orbs[i].Active)
                    continue;
                if (_orbs[i].EntityId == caster.EntityId)
                {
                    matchedOrder = _orbs[i].ClockOrder;
                    _orbs[i].Active = false;
                }
                else
                {
                    remaining++;
                }
            }

            if (matchedOrder >= 0)
            {
                for (var i = 0; i < MaxOrbs; i++)
                {
                    if (_orbs[i].Active && _orbs[i].ClockOrder == matchedOrder)
                        _orbs[i].Imminent = true;
                }
            }

            if (remaining == 0)
                _ordered = false;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidMagicVulnerabilityUp && (uint)actor.PartySlot < 8u)
                _vulnExpireSec[actor.PartySlot] = nowSec + MathF.Max(0.5f, status.RemainingSec);
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            var remaining = 0;
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (!_orbs[i].Active)
                    continue;
                if (_orbs[i].EntityId == actor.EntityId)
                    _orbs[i].Active = false;
                else
                    remaining++;
            }
            if (remaining == 0)
                _ordered = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxCones; i++)
            {
                if (_cones[i].Active && world.NowSec > _cones[i].EndSec + 0.5f)
                    _cones[i].Active = false;
            }
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (_orbs[i].Active && world.TryFindActor(_orbs[i].EntityId, out var a))
                    _orbs[i].LastPosXZ = a.PosXZ;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            // Wave-gate staggered 50005 cones so overlapping 45-degree wedges never lock out 360 degrees at once.
            var earliestConeEnd = float.MaxValue;
            for (var i = 0; i < MaxCones; i++)
            {
                if (_cones[i].Active && _cones[i].EndSec < earliestConeEnd)
                    earliestConeEnd = _cones[i].EndSec;
            }
            if (earliestConeEnd < float.MaxValue)
            {
                for (var i = 0; i < MaxCones; i++)
                {
                    if (!_cones[i].Active)
                        continue;
                    ref readonly var c = ref _cones[i];
                    if (c.EndSec > earliestConeEnd + 2.2f)
                        continue;
                    var isCurrent = c.EndSec <= earliestConeEnd + 1.0f;
                    var startSec = MathF.Max(world.NowSec, c.EndSec - (isCurrent ? 1.8f : 1.0f));
                    var spec = HazardSpec.Cone(
                        c.OriginXZ,
                        c.FacingRad,
                        40f,
                        ConeHalfAngleRad,
                        startSec,
                        c.EndSec,
                        id: AidGazeOfTheVoid2 + (uint)i,
                        dangerWeight: isCurrent ? 4.5f : 2.5f,
                        actionId: AidGazeOfTheVoid2);
                    if (isCurrent)
                        sink.SubmitHazard(in spec);
                    else
                        sink.SubmitFutureHazard(in spec);
                }
            }

            var playerIsTank = world.Player.Role == JobRole.Tank;
            var playerSlot = world.PlayerSlot;
            var playerVuln = (uint)playerSlot < 8u && _vulnExpireSec[playerSlot] > world.NowSec;

            var slotCount = 0;
            var slots = default(SlotCandidateBuffer8);
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (!_orbs[i].Active)
                    continue;
                ref readonly var o = ref _orbs[i];
                var radius = o.Big ? 6f : 5f;
                var canSoak = o.Imminent && (o.Big == playerIsTank) && !playerVuln;
                if (canSoak)
                {
                    slots[slotCount++] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)(slotCount),
                        AnchorXZ = o.LastPosXZ,
                        CoreRadiusYalms = radius - 0.5f,
                        IsVitalSlot = true,
                        AllowedPositions = o.Big ? PartyPositionMask.Tanks : PartyPositionMask.All
                    };
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = o.LastPosXZ,
                        RadiusYalms = radius - 0.5f,
                        TargetPartyMask = playerSlot >= 0 ? PartyBitMask.FromSlot(playerSlot) : PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 2.0f,
                        IsMandatory = true
                    });
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        o.LastPosXZ,
                        radius,
                        world.NowSec,
                        world.NowSec + 1.5f,
                        id: AidBurst + (uint)i,
                        dangerWeight: 2.0f,
                        actionId: o.Big ? AidViolentBurst : AidBurst));
                }
            }

            if (slotCount > 0)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidBurst,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)slotCount,
                    Slots = slots,
                    ResolveAtSec = world.NowSec + 2.0f,
                    AllowedPartyMask = playerSlot >= 0 ? PartyBitMask.FromSlot(playerSlot) : PartyBitMask.All8
                });
            }
        }

        private void OrganizeOrbs()
        {
            if (_ordered)
                return;
            var activeCount = 0;
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (_orbs[i].Active)
                    activeCount++;
            }
            if (activeCount != MaxOrbs)
                return;

            Span<float> keys = stackalloc float[MaxOrbs];
            for (var g = 0; g < 2; g++)
            {
                var imminent = g == 1;
                var start = -1;
                for (var i = 0; i < MaxOrbs; i++)
                {
                    if (_orbs[i].Imminent == imminent && _orbs[i].Big)
                    {
                        start = i;
                        break;
                    }
                }
                if (start < 0)
                    return;

                var startAngle = MechanicsMath.FacingFromDirection(_orbs[start].LastPosXZ - ArenaCenterXZ);
                for (var i = 0; i < MaxOrbs; i++)
                {
                    var d = startAngle - MechanicsMath.FacingFromDirection(_orbs[i].LastPosXZ - ArenaCenterXZ);
                    if (d < 0f)
                        d += MechanicsMath.TwoPi;
                    keys[i] = i == start ? 0f : d;
                }
                for (var i = 0; i < MaxOrbs; i++)
                {
                    if (_orbs[i].Imminent != imminent)
                        continue;
                    var order = 0;
                    for (var j = 0; j < MaxOrbs; j++)
                    {
                        if (j != i && _orbs[j].Imminent == imminent && keys[j] < keys[i])
                            order++;
                    }
                    _orbs[i].ClockOrder = order;
                }
            }
            _ordered = true;
        }
    }

    private sealed class Ex75DenseAiryEmptinessComponent : EncounterComponent
    {
        private const uint AidAiryEmptiness = 50032u;
        private const uint AidDenseEmptiness = 50033u;
        private const uint AidAiryEmptiness1 = 50034u;
        private const uint AidDenseEmptiness1 = 50035u;
        private const float DenseHalfAngleRad = 50f * (MathF.PI / 180f);
        private const float AiryHalfAngleRad = 30f * (MathF.PI / 180f);

        private bool _active;
        private bool _isDense;
        private float _startSec;
        private float _endSec;

        public Ex75DenseAiryEmptinessComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAiryEmptiness);
            sink.RegisterOwnedActionId(AidDenseEmptiness);
            sink.RegisterOwnedActionId(AidAiryEmptiness1);
            sink.RegisterOwnedActionId(AidDenseEmptiness1);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDenseEmptiness)
            {
                _active = true;
                _isDense = true;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }
            else if (cast.ActionId == AidAiryEmptiness)
            {
                _active = true;
                _isDense = false;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAiryEmptiness1 || cast.ActionId == AidDenseEmptiness1)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || !world.HasPrimaryBoss)
                return;

            var origin = world.PrimaryBoss.PosXZ;
            var halfAngle = _isDense ? DenseHalfAngleRad : AiryHalfAngleRad;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                if (!m.IsAlive)
                    continue;
                var match = _isDense ? m.Role == JobRole.Healer : (m.Role == JobRole.Healer || m.Role == JobRole.Tank);
                if (!match)
                    continue;

                var facing = MechanicsMath.FacingBetween(origin, m.PosXZ);
                var isSelf = m.EntityId == world.Player.EntityId;
                sink.SubmitHazard(HazardSpec.Cone(
                    origin,
                    facing,
                    60f,
                    halfAngle,
                    _startSec,
                    _endSec,
                    certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: m.EntityId,
                    id: (_isDense ? AidDenseEmptiness : AidAiryEmptiness) + (uint)i,
                    dangerWeight: 2.0f,
                    actionId: _isDense ? AidDenseEmptiness : AidAiryEmptiness));
            }
        }
    }

    private sealed class Ex75NaughtGrowsComponent : EncounterComponent
    {
        private const uint AidNaughtGrowsCircle = 49977u;
        private const uint AidNaughtGrowsDonut = 49978u;
        private const uint AidNaughtGrowsBossCircle = 49979u;
        private const uint AidNaughtGrowsBossDonut = 49980u;
        private const uint AidReturnToNothing = 49983u;
        private const uint AidGreatReturnToNothing = 49984u;
        private const uint IconWildChargeDouble = 701u;
        private const uint IconWildChargeSingle = 702u;
        private const uint TetherWildCharge = 430u;

        private const int MaxAoes = 8;

        private struct AoeEntry
        {
            public bool Active;
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly AoeEntry[] _aoes = new AoeEntry[MaxAoes];

        private bool _wcActive;
        private bool _wcSingle;
        private ulong _wcSourceId;
        private ulong _wcTargetId;
        private float _wcStartSec;
        private float _wcEndSec;

        public Ex75NaughtGrowsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _aoes.Length);
            _wcActive = false;
            _wcSourceId = 0UL;
            _wcTargetId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidNaughtGrowsCircle);
            sink.RegisterOwnedActionId(AidNaughtGrowsDonut);
            sink.RegisterOwnedActionId(AidNaughtGrowsBossCircle);
            sink.RegisterOwnedActionId(AidNaughtGrowsBossDonut);
            sink.RegisterOwnedActionId(AidReturnToNothing);
            sink.RegisterOwnedActionId(AidGreatReturnToNothing);
            sink.RegisterOwnedHeadmarkerId(IconWildChargeDouble);
            sink.RegisterOwnedHeadmarkerId(IconWildChargeSingle);
            sink.RegisterOwnedTetherId(TetherWildCharge);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconWildChargeSingle && iconId != IconWildChargeDouble)
                return;

            _wcActive = true;
            _wcSingle = iconId == IconWildChargeSingle;
            _wcSourceId = actor.EntityId;
            _wcTargetId = targetEntityId;
            _wcStartSec = nowSec;
            _wcEndSec = nowSec + 6.0f;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherWildCharge && !_wcActive)
            {
                _wcActive = true;
                _wcSingle = true;
                _wcTargetId = source.EntityId;
                _wcSourceId = tether.TargetEntityId;
                _wcStartSec = nowSec;
                _wcEndSec = nowSec + 6.0f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidNaughtGrowsCircle && cast.ActionId != AidNaughtGrowsDonut &&
                cast.ActionId != AidNaughtGrowsBossCircle && cast.ActionId != AidNaughtGrowsBossDonut)
                return;

            for (var i = 0; i < MaxAoes; i++)
            {
                if (!_aoes[i].Active)
                {
                    _aoes[i] = new AoeEntry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        ActionId = cast.ActionId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = 0; i < MaxAoes; i++)
            {
                if (_aoes[i].Active && _aoes[i].CasterId == caster.EntityId && _aoes[i].ActionId == cast.ActionId)
                    _aoes[i].Active = false;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGreatReturnToNothing || cast.ActionId == AidReturnToNothing)
                _wcActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_wcActive && world.NowSec > _wcEndSec + 1.0f)
                _wcActive = false;
            for (var i = 0; i < MaxAoes; i++)
            {
                if (_aoes[i].Active && world.NowSec > _aoes[i].EndSec + 0.5f)
                    _aoes[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxAoes; i++)
            {
                if (!_aoes[i].Active)
                    continue;
                ref readonly var a = ref _aoes[i];
                switch (a.ActionId)
                {
                    case AidNaughtGrowsCircle:
                        sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, 40f, a.StartSec, a.EndSec, id: a.ActionId + (uint)i, dangerWeight: 2.0f, actionId: a.ActionId));
                        break;
                    case AidNaughtGrowsDonut:
                        sink.SubmitHazard(HazardSpec.Donut(a.OriginXZ, 40f, 80f, a.StartSec, a.EndSec, id: a.ActionId + (uint)i, dangerWeight: 2.0f, actionId: a.ActionId));
                        break;
                    case AidNaughtGrowsBossCircle:
                        sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, 12f, a.StartSec, a.EndSec, id: a.ActionId + (uint)i, dangerWeight: 2.0f, actionId: a.ActionId));
                        break;
                    case AidNaughtGrowsBossDonut:
                        sink.SubmitHazard(HazardSpec.Donut(a.OriginXZ, 6f, 20f, a.StartSec, a.EndSec, id: a.ActionId + (uint)i, dangerWeight: 2.0f, actionId: a.ActionId));
                        break;
                }
            }

            if (_wcActive && world.TryFindActor(_wcSourceId, out var src))
            {
                var wcSlots = default(SlotCandidateBuffer8);
                var wcCount = 0;
                GoalHintSpec singleWcGoal = default;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (!m.IsAlive)
                        continue;
                    var isTarget = _wcSingle ? m.EntityId == _wcTargetId : m.Role == JobRole.Healer;
                    if (!isTarget)
                        continue;

                    var dir = MechanicsMath.NormalizeOrDefault(m.PosXZ - src.PosXZ, new Vector2(0f, 1f));
                    var stackPos = world.Player.Role == JobRole.Tank
                        ? m.PosXZ - (dir * 3.0f)
                        : m.PosXZ + (dir * 3.0f);
                    singleWcGoal = new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = stackPos,
                        TargetEntityId = m.EntityId,
                        RadiusYalms = 3f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4.5f,
                        StartSec = _wcStartSec,
                        EndSec = _wcEndSec
                    };
                    if (wcCount < 8)
                    {
                        wcSlots[wcCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)wcCount,
                            AnchorXZ = stackPos,
                            CoreRadiusYalms = 3f,
                            AllowedPositions = PartyPositionMask.All,
                            IsVitalSlot = true
                        };
                        wcCount++;
                    }
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = IconWildChargeSingle + (uint)i,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = src.PosXZ,
                        SecondaryXZ = m.PosXZ + (dir * 20f),
                        Label = "wild_charge",
                        ExpiresAtSec = _wcEndSec
                    });
                }
                if (wcCount == 1)
                    sink.SubmitGoal(in singleWcGoal);
                else if (wcCount >= 2)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = IconWildChargeSingle,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)wcCount,
                        Slots = wcSlots,
                        ResolveAtSec = _wcEndSec,
                        AllowedPartyMask = PartyBitMask.All8
                    });
                }
            }
        }
    }

    private sealed class Ex75MeltdownComponent : EncounterComponent
    {
        private const uint AidMeltdown1 = 50041u;
        private const uint AidMeltdown2 = 50042u;
        private const int MaxEntries = 16;

        private struct Entry
        {
            public bool Active;
            public ulong CasterId;
            public ulong TargetId;
            public bool IsSpread;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];

        public Ex75MeltdownComponent(EncounterModule module) : base(module) { }

        public override void Reset() => Array.Clear(_entries, 0, _entries.Length);

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMeltdown1);
            sink.RegisterOwnedActionId(AidMeltdown2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidMeltdown1 && cast.ActionId != AidMeltdown2)
                return;

            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                {
                    _entries[i] = new Entry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        TargetId = cast.TargetEntityId,
                        IsSpread = cast.ActionId == AidMeltdown2,
                        PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId)
                    _entries[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && world.NowSec > _entries[i].EndSec + 0.5f)
                    _entries[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    continue;
                ref readonly var e = ref _entries[i];
                var pos = e.IsSpread && world.TryFindActor(e.TargetId, out var tgt) ? tgt.PosXZ : e.PosXZ;
                var certainty = e.IsSpread
                    ? (e.TargetId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic)
                    : HazardCertainty.DeterministicStatic;
                sink.SubmitHazard(HazardSpec.Circle(
                    pos,
                    5f,
                    e.StartSec,
                    e.EndSec,
                    certainty: certainty,
                    ownerEntityId: e.IsSpread ? e.TargetId : e.CasterId,
                    id: (e.IsSpread ? AidMeltdown2 : AidMeltdown1) + (uint)i,
                    actionId: e.IsSpread ? AidMeltdown2 : AidMeltdown1));
            }
        }
    }

    private sealed class Ex75PassageOfNaughtComponent : EncounterComponent
    {
        private const uint AidPassage2 = 49985u;
        private const uint AidPassage1 = 49986u;
        private const uint AidPassage = 49987u;
        private const int MaxCasts = 8;

        private struct Entry
        {
            public bool Active;
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxCasts];

        public Ex75PassageOfNaughtComponent(EncounterModule module) : base(module) { }

        public override void Reset() => Array.Clear(_entries, 0, _entries.Length);

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPassage);
            sink.RegisterOwnedActionId(AidPassage1);
            sink.RegisterOwnedActionId(AidPassage2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidPassage && cast.ActionId != AidPassage1 && cast.ActionId != AidPassage2)
                return;

            for (var i = 0; i < MaxCasts; i++)
            {
                if (!_entries[i].Active)
                {
                    _entries[i] = new Entry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        ActionId = cast.ActionId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId)
                    _entries[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_entries[i].Active && world.NowSec > _entries[i].EndSec + 0.5f)
                    _entries[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxCasts; i++)
            {
                if (!_entries[i].Active)
                    continue;
                ref readonly var e = ref _entries[i];
                sink.SubmitHazard(HazardSpec.Rect(
                    e.OriginXZ,
                    e.FacingRad,
                    80f,
                    8f,
                    e.StartSec,
                    e.EndSec,
                    id: e.ActionId + (uint)i,
                    dangerWeight: 2.0f,
                    actionId: e.ActionId));
            }
        }
    }

    private sealed class Ex75DimensionZeroComponent : EncounterComponent
    {
        private const uint AidDimensionZeroHits = 50048u;
        private const uint IconDimensionZeroTarget = 719u;

        private bool _active;
        private ulong _targetId;
        private int _hits;
        private float _startSec;
        private float _endSec;

        public Ex75DimensionZeroComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _hits = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDimensionZeroHits);
            sink.RegisterOwnedHeadmarkerId(IconDimensionZeroTarget);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconDimensionZeroTarget)
                return;
            _active = true;
            _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _hits = 0;
            _startSec = nowSec;
            _endSec = nowSec + 10.0f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDimensionZeroHits || !_active)
                return;
            _hits++;
            if (_hits >= 3)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || !world.TryFindActor(_targetId, out var tgt))
                return;

            var bossPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenterXZ;
            var dir = MechanicsMath.NormalizeOrDefault(tgt.PosXZ - bossPos, new Vector2(0f, 1f));
            if (_targetId != world.Player.EntityId && !tgt.IsDead)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.LineStack,
                    OriginXZ = bossPos,
                    TargetXZ = tgt.PosXZ,
                    TargetEntityId = _targetId,
                    RadiusYalms = 4f,
                    LengthYalms = 60f,
                    MinAlongYalms = 1.5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _endSec
                });
            }
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = IconDimensionZeroTarget,
                Kind = RadarMarkerKind.LineLink,
                PosXZ = bossPos,
                SecondaryXZ = bossPos + (dir * 60f),
                Label = "dimension_zero",
                ExpiresAtSec = _endSec
            });
        }
    }

    private sealed class Ex75NaughtHuntsComponent : EncounterComponent
    {
        private const uint AidEndlessChaseCast = 48475u;
        private const uint AidEndlessChaseInstant = 49993u;
        private const uint IconNaughtHuntTarget = 172u;
        private const uint TetherNaughtHuntFirst = 404u;
        private const uint TetherNaughtHuntJump = 405u;

        private const float ChaseRadius = 6f;
        private const float MoveDistance = 2.9f;
        private const float StepSec = 0.7f;
        private const int MaxSteps = 13;
        private const float ActivationDelay = 6.0f;

        private const int MaxChasers = 4;
        private const int MaxJumps = 4;

        private struct ChaserEntry
        {
            public bool Active;
            public ulong SourceId;
            public ulong TargetId;
            public Vector2 PosXZ;
            public bool IsInitialCast;
            public int CastsDone;
            public float NextAtSec;
        }

        private struct JumpEntry
        {
            public bool Active;
            public ulong SourceId;
            public ulong TargetId;
        }

        private readonly ChaserEntry[] _chasers = new ChaserEntry[MaxChasers];
        private readonly JumpEntry[] _jumps = new JumpEntry[MaxJumps];
        private PartyBitMask _markedTargets;

        public Ex75NaughtHuntsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_chasers, 0, _chasers.Length);
            Array.Clear(_jumps, 0, _jumps.Length);
            _markedTargets = PartyBitMask.Empty;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidEndlessChaseCast);
            sink.RegisterOwnedActionId(AidEndlessChaseInstant);
            sink.RegisterOwnedHeadmarkerId(IconNaughtHuntTarget);
            sink.RegisterOwnedTetherId(TetherNaughtHuntFirst);
            sink.RegisterOwnedTetherId(TetherNaughtHuntJump);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconNaughtHuntTarget)
                return;
            if (actor.PartySlot >= 0)
                _markedTargets = _markedTargets.With(actor.PartySlot);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherNaughtHuntFirst)
            {
                for (var i = 0; i < MaxChasers; i++)
                {
                    if (_chasers[i].Active && _chasers[i].SourceId == source.EntityId)
                    {
                        _chasers[i].TargetId = tether.TargetEntityId;
                        _chasers[i].PosXZ = source.PosXZ;
                        _chasers[i].IsInitialCast = false;
                        _chasers[i].CastsDone = 0;
                        _chasers[i].NextAtSec = nowSec + StepSec;
                        return;
                    }
                }

                for (var i = 0; i < MaxChasers; i++)
                {
                    if (!_chasers[i].Active)
                    {
                        _chasers[i] = new ChaserEntry
                        {
                            Active = true,
                            SourceId = source.EntityId,
                            TargetId = tether.TargetEntityId,
                            PosXZ = source.PosXZ,
                            IsInitialCast = true,
                            CastsDone = 0,
                            NextAtSec = nowSec + ActivationDelay
                        };
                        return;
                    }
                }
            }
            else if (tether.TetherId == TetherNaughtHuntJump)
            {
                for (var i = 0; i < MaxJumps; i++)
                {
                    if (!_jumps[i].Active)
                    {
                        _jumps[i] = new JumpEntry { Active = true, SourceId = source.EntityId, TargetId = tether.TargetEntityId };
                        return;
                    }
                }
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            // TetherBroken can arrive with TetherId == 0u; clear preview jumps only and keep chasers alive
            // so a Wave-2 Tether immediately reuses the slot instead of regressing to the 6s initial delay.
            if (tether.TetherId == 0u || tether.TetherId == TetherNaughtHuntJump)
            {
                for (var i = 0; i < MaxJumps; i++)
                {
                    if (_jumps[i].Active && _jumps[i].SourceId == source.EntityId &&
                        (tether.TargetEntityId == 0UL || _jumps[i].TargetId == tether.TargetEntityId))
                        _jumps[i].Active = false;
                }
            }
            if (tether.TetherId == 0u || tether.TetherId == TetherNaughtHuntFirst)
            {
                for (var i = 0; i < MaxChasers; i++)
                {
                    if (_chasers[i].Active && _chasers[i].SourceId == source.EntityId &&
                        (tether.TargetEntityId == 0UL || _chasers[i].TargetId == tether.TargetEntityId))
                        _chasers[i].TargetId = 0UL;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEndlessChaseCast)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + ActivationDelay;
            for (var i = 0; i < MaxChasers; i++)
            {
                if (_chasers[i].Active && _chasers[i].SourceId == caster.EntityId)
                {
                    _chasers[i].PosXZ = pos;
                    _chasers[i].IsInitialCast = true;
                    _chasers[i].NextAtSec = endSec;
                    return;
                }
            }
            for (var i = 0; i < MaxChasers; i++)
            {
                if (!_chasers[i].Active)
                {
                    _chasers[i] = new ChaserEntry
                    {
                        Active = true,
                        SourceId = caster.EntityId,
                        TargetId = 0UL,
                        PosXZ = pos,
                        IsInitialCast = true,
                        CastsDone = 0,
                        NextAtSec = endSec
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEndlessChaseCast)
                return;
            for (var i = 0; i < MaxChasers; i++)
            {
                if (_chasers[i].Active && _chasers[i].SourceId == caster.EntityId)
                {
                    _chasers[i].IsInitialCast = false;
                    _chasers[i].NextAtSec = nowSec + StepSec;
                    return;
                }
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            var remaining = 0;
            for (var i = 0; i < MaxChasers; i++)
            {
                if (!_chasers[i].Active)
                    continue;
                if (_chasers[i].SourceId == actor.EntityId)
                    _chasers[i].Active = false;
                else
                    remaining++;
            }
            if (remaining == 0 && actor.DataId == OidNaughtHuntChaser)
                _markedTargets = PartyBitMask.Empty;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEndlessChaseInstant)
                return;

            var hitPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var bestIdx = -1;
            if (caster.EntityId != 0UL)
            {
                for (var i = 0; i < MaxChasers; i++)
                {
                    if (_chasers[i].Active && _chasers[i].SourceId == caster.EntityId)
                    {
                        bestIdx = i;
                        break;
                    }
                }
            }
            if (bestIdx < 0)
            {
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < MaxChasers; i++)
                {
                    if (!_chasers[i].Active)
                        continue;
                    var dSq = Vector2.DistanceSquared(_chasers[i].PosXZ, hitPos);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }
            }
            if (bestIdx >= 0)
            {
                _chasers[bestIdx].PosXZ = hitPos;
                _chasers[bestIdx].IsInitialCast = false;
                _chasers[bestIdx].CastsDone++;
                _chasers[bestIdx].NextAtSec = nowSec + StepSec;
                if (_chasers[bestIdx].CastsDone >= MaxSteps)
                    _chasers[bestIdx].Active = false;
            }
            else if (caster.EntityId != 0UL)
            {
                for (var i = 0; i < MaxChasers; i++)
                {
                    if (!_chasers[i].Active)
                    {
                        _chasers[i] = new ChaserEntry
                        {
                            Active = true,
                            SourceId = caster.EntityId,
                            TargetId = 0UL,
                            PosXZ = hitPos,
                            IsInitialCast = false,
                            CastsDone = 1,
                            NextAtSec = nowSec + StepSec
                        };
                        return;
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxChasers; i++)
            {
                if (_chasers[i].Active && world.NowSec > _chasers[i].NextAtSec + 2.0f)
                    _chasers[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxChasers; i++)
            {
                if (!_chasers[i].Active)
                    continue;
                ref readonly var c = ref _chasers[i];
                if (c.IsInitialCast)
                {
                    var endSec = MathF.Max(world.NowSec + 0.2f, c.NextAtSec);
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.PosXZ,
                        ChaseRadius,
                        MathF.Max(world.NowSec, endSec - 0.35f),
                        endSec,
                        id: AidEndlessChaseCast + (uint)i,
                        dangerWeight: 2.5f,
                        actionId: AidEndlessChaseCast));
                    continue;
                }

                var idBase = AidEndlessChaseInstant + (uint)(i * 10);
                sink.SubmitHazard(HazardSpec.Circle(
                    c.PosXZ,
                    ChaseRadius,
                    world.NowSec,
                    MathF.Max(world.NowSec + 0.35f, c.NextAtSec),
                    id: idBase,
                    dangerWeight: 3.0f,
                    isTrailingWave: true,
                    actionId: AidEndlessChaseInstant));

                if (world.TryFindActor(c.TargetId, out var tgt) && !tgt.IsDead)
                {
                    var toTgt = tgt.PosXZ - c.PosXZ;
                    var dist = toTgt.Length();
                    if (dist > 0.1f)
                    {
                        var dir = toTgt / dist;
                        var remaining = MaxSteps - c.CastsDone;
                        if (remaining >= 2)
                        {
                            var step1Pos = c.PosXZ + (dir * MathF.Min(MoveDistance, dist));
                            sink.SubmitHazard(HazardSpec.Circle(
                                step1Pos,
                                ChaseRadius,
                                MathF.Max(world.NowSec, c.NextAtSec - 0.35f),
                                MathF.Max(world.NowSec + 0.5f, c.NextAtSec + StepSec),
                                id: idBase + 1u,
                                dangerWeight: 3.0f,
                                isTrailingWave: true,
                                actionId: AidEndlessChaseInstant));
                        }
                        if (remaining >= 3 && dist > MoveDistance)
                        {
                            var step2Pos = c.PosXZ + (dir * MathF.Min(MoveDistance * 2f, dist));
                            sink.SubmitFutureHazard(HazardSpec.Circle(
                                step2Pos,
                                ChaseRadius,
                                c.NextAtSec,
                                c.NextAtSec + (StepSec * 2f),
                                id: idBase + 2u,
                                dangerWeight: 2.0f,
                                isTrailingWave: true,
                                actionId: AidEndlessChaseInstant));
                        }
                    }
                }
            }

            for (var i = 0; i < MaxJumps; i++)
            {
                if (!_jumps[i].Active)
                    continue;
                if (world.TryFindActor(_jumps[i].SourceId, out var src) &&
                    world.TryFindActor(_jumps[i].TargetId, out var dst))
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = TetherNaughtHuntJump + (uint)i,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = src.PosXZ,
                        SecondaryXZ = dst.PosXZ,
                        Label = "hunt_jump"
                    });
                }
            }
        }
    }

    private sealed class Ex75EmptyShadowTowerComponent : EncounterComponent
    {
        private const uint AidEmptyShadow = 50013u;
        private const uint AidVoidalTurbulenceCone = 50038u;
        private const uint IconVoidTurbulanceCone = 721u;
        private const float ConeHalfAngleRad = 30f * (MathF.PI / 180f);
        private const int MaxTowers = 8;

        private struct TowerEntry
        {
            public bool Active;
            public ulong CasterId;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
        private readonly ulong[] _badSoakerIds = new ulong[8];
        private int _badSoakerCount;
        private float _coneStartSec;
        private float _coneEndSec;

        public Ex75EmptyShadowTowerComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _towers.Length);
            Array.Clear(_badSoakerIds, 0, _badSoakerIds.Length);
            _badSoakerCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidEmptyShadow);
            sink.RegisterOwnedActionId(AidVoidalTurbulenceCone);
            sink.RegisterOwnedHeadmarkerId(IconVoidTurbulanceCone);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconVoidTurbulanceCone)
                return;
            var id = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (id != 0UL)
            {
                var exists = false;
                for (var i = 0; i < _badSoakerCount; i++)
                {
                    if (_badSoakerIds[i] == id)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists && _badSoakerCount < _badSoakerIds.Length)
                    _badSoakerIds[_badSoakerCount++] = id;
            }
            _coneStartSec = nowSec;
            _coneEndSec = nowSec + 7.0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEmptyShadow)
                return;
            for (var i = 0; i < MaxTowers; i++)
            {
                if (!_towers[i].Active)
                {
                    _towers[i] = new TowerEntry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEmptyShadow)
                return;
            for (var i = 0; i < MaxTowers; i++)
            {
                if (_towers[i].Active && _towers[i].CasterId == caster.EntityId)
                    _towers[i].Active = false;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidVoidalTurbulenceCone)
            {
                Array.Clear(_badSoakerIds, 0, _badSoakerCount);
                _badSoakerCount = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxTowers; i++)
            {
                if (_towers[i].Active && world.NowSec > _towers[i].EndSec + 0.5f)
                    _towers[i].Active = false;
            }
            if (_badSoakerCount > 0 && world.NowSec > _coneEndSec + 1.0f)
            {
                Array.Clear(_badSoakerIds, 0, _badSoakerCount);
                _badSoakerCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var badSoakers = PartyBitMask.Empty;
            for (var i = 0; i < _badSoakerCount; i++)
            {
                if (world.TryFindPartySlot(_badSoakerIds[i], out var s))
                    badSoakers = badSoakers.With(s);
            }

            if (_badSoakerCount > 0)
            {
                var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenterXZ;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId == OidLoomingShadow)
                    {
                        origin = world.Actors[i].PosXZ;
                        break;
                    }
                }
                for (var i = 0; i < _badSoakerCount; i++)
                {
                    var targetId = _badSoakerIds[i];
                    if (!world.TryFindActor(targetId, out var m) || !m.IsAlive)
                        continue;
                    var facing = MechanicsMath.FacingBetween(origin, m.PosXZ);
                    var isSelf = m.EntityId == world.Player.EntityId;
                    sink.SubmitHazard(HazardSpec.Cone(
                        origin,
                        facing,
                        60f,
                        ConeHalfAngleRad,
                        _coneStartSec,
                        _coneEndSec,
                        certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: m.EntityId,
                        id: AidVoidalTurbulenceCone + (uint)i,
                        dangerWeight: 2.0f,
                        actionId: AidVoidalTurbulenceCone));
                }
            }

            var slotCount = 0;
            var slots = default(SlotCandidateBuffer8);
            var resolveSec = 0f;
            for (var i = 0; i < MaxTowers && slotCount < 8; i++)
            {
                if (!_towers[i].Active)
                    continue;
                ref readonly var t = ref _towers[i];
                slots[slotCount] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)slotCount,
                    AnchorXZ = t.PosXZ,
                    CoreRadiusYalms = 7f,
                    IsVitalSlot = true,
                    ForbiddenPartyMask = badSoakers,
                    AllowedPositions = PartyPositionMask.All
                };
                if (resolveSec == 0f || t.EndSec < resolveSec)
                    resolveSec = t.EndSec;
                slotCount++;
            }

            if (slotCount > 0)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidEmptyShadow,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)slotCount,
                    Slots = slots,
                    ResolveAtSec = resolveSec,
                    AllowedPartyMask = PartyBitMask.All8 & ~badSoakers
                });
            }
        }
    }

    private sealed class Ex75GauntletComponent : EncounterComponent
    {
        private const uint TakenFirst = 5357u;
        private const uint TakenLast = 5364u;
        private const uint ThrownFirst = 5365u;
        private const uint ThrownLast = 5372u;

        private readonly int[] _playerOrder = [-1, -1, -1, -1, -1, -1, -1, -1];
        private readonly ulong[] _addEntityIds = new ulong[8];

        public Ex75GauntletComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            for (var i = 0; i < 8; i++)
            {
                _playerOrder[i] = -1;
                _addEntityIds[i] = 0UL;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var id = status.StatusId;
            if (id >= TakenFirst && id <= TakenLast && (uint)actor.PartySlot < 8u)
                _playerOrder[actor.PartySlot] = (int)(id - TakenFirst);
            else if (id >= ThrownFirst && id <= ThrownLast)
                _addEntityIds[id - ThrownFirst] = actor.EntityId;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var id = status.StatusId;
            if (id >= TakenFirst && id <= TakenLast && (uint)actor.PartySlot < 8u)
                _playerOrder[actor.PartySlot] = -1;
            else if (id >= ThrownFirst && id <= ThrownLast && _addEntityIds[id - ThrownFirst] == actor.EntityId)
                _addEntityIds[id - ThrownFirst] = 0UL;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var slot = world.PlayerSlot;
            if ((uint)slot >= 8u)
                return;
            var order = _playerOrder[slot];
            if (order < 0)
                return;

            var pairedAddId = _addEntityIds[order];
            var hasAlivePaired = pairedAddId != 0UL
                && (!world.TryFindActor(pairedAddId, out var pairedActor)
                    || (!pairedActor.IsDead && pairedActor.CurrentHp > 1u));

            for (var i = 0; i < 8; i++)
            {
                var addId = _addEntityIds[i];
                if (addId == 0UL)
                    continue;
                if (i == order)
                {
                    if (!hasAlivePaired)
                        continue;
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = addId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 50,
                        ReasonCode = "gauntlet_target"
                    });
                }
                else
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = addId,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = 100,
                        ReasonCode = "gauntlet_forbidden"
                    });
                }
            }
        }
    }

    private sealed class Ex75AddsMechanicsComponent : EncounterComponent
    {
        private const uint AidLoomingEmptinessKillzone = 49369u;
        private const uint AidLoomingEmptinessKnockback = 49982u;
        private const uint AidNothingness = 50017u;
        private const uint AidWeightOfNothing = 50021u;
        private const uint AidDemonEyeCastbar = 50022u;
        private const int MaxEntries = 16;

        private struct Entry
        {
            public bool Active;
            public ulong CasterId;
            public ulong TargetId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];

        public Ex75AddsMechanicsComponent(EncounterModule module) : base(module) { }

        public override void Reset() => Array.Clear(_entries, 0, _entries.Length);

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLoomingEmptinessKillzone);
            sink.RegisterOwnedActionId(AidLoomingEmptinessKnockback);
            sink.RegisterOwnedActionId(AidNothingness);
            sink.RegisterOwnedActionId(AidWeightOfNothing);
            sink.RegisterOwnedActionId(AidDemonEyeCastbar);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidLoomingEmptinessKillzone &&
                cast.ActionId != AidLoomingEmptinessKnockback &&
                cast.ActionId != AidNothingness &&
                cast.ActionId != AidWeightOfNothing &&
                cast.ActionId != AidDemonEyeCastbar)
                return;

            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                {
                    _entries[i] = new Entry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        TargetId = cast.TargetEntityId,
                        ActionId = cast.ActionId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                    _entries[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && world.NowSec > _entries[i].EndSec + 0.5f)
                    _entries[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    continue;
                ref readonly var e = ref _entries[i];
                switch (e.ActionId)
                {
                    case AidLoomingEmptinessKillzone:
                        sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, 8f, e.StartSec, e.EndSec, id: e.ActionId + (uint)i, dangerWeight: 3f, actionId: e.ActionId));
                        break;
                    case AidLoomingEmptinessKnockback:
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Knockback,
                            OriginXZ = e.OriginXZ,
                            DistanceYalms = 20f,
                            StartSec = e.StartSec,
                            EndSec = e.EndSec,
                            IsRadial = true,
                            ImmuneCanNegate = true,
                            TargetPartyMask = PartyBitMask.All8
                        });
                        break;
                    case AidNothingness:
                        sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, 100f, 2f, e.StartSec, e.EndSec, id: e.ActionId + (uint)i, dangerWeight: 2f, actionId: e.ActionId));
                        break;
                    case AidWeightOfNothing:
                    {
                        var facing = world.TryFindActor(e.TargetId, out var tgt)
                            ? MechanicsMath.FacingBetween(e.OriginXZ, tgt.PosXZ)
                            : e.FacingRad;
                        var certainty = e.TargetId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic;
                        sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, facing, 100f, 4f, e.StartSec, e.EndSec, certainty: certainty, ownerEntityId: e.TargetId, id: e.ActionId + (uint)i, dangerWeight: 2f, actionId: e.ActionId));
                        break;
                    }
                    case AidDemonEyeCastbar:
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Gaze,
                            OriginXZ = e.OriginXZ,
                            StartSec = e.StartSec,
                            EndSec = e.EndSec,
                            TargetPartyMask = PartyBitMask.All8
                        });
                        break;
                }
            }
        }
    }
}
