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
    public const uint AidLightlessWorldHit1 = 50030u;
    public const uint AidLightlessWorldHit2 = 50031u;
    public const uint AidAlmagest = 49972u;
    public const uint AidAlmagestEnrage = 50050u;
    public const uint AidDrainTouch = 50018u;
    public const uint AidPlagueCurse = 50025u;
    public const uint AidSelfDestruct = 50799u;
    public const uint AidShroudedHolyVisual = 50045u;
    public const uint AidShroudedHolyTargets = 50046u;
    public const uint IconShroudedHoly = 318u;

    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);

    private const PartyPositionMask Group1Mask = ChoreographyParsing.Group1Mask;
    private const PartyPositionMask Group2Mask = ChoreographyParsing.Group2Mask;
    private const PartyPositionMask NonTankPositionsMask = PartyPositionMask.Healers | PartyPositionMask.Dps;

    private static readonly PartyPosition[] Clockwise8Positions =
    [
        PartyPosition.MT, // N
        PartyPosition.D4, // NE
        PartyPosition.H2, // E
        PartyPosition.D2, // SE
        PartyPosition.ST, // S
        PartyPosition.D1, // SW
        PartyPosition.H1, // W
        PartyPosition.D3  // NW
    ];

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex75EncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    private static PartyPositionMask GetLightPartyMaskForCarrier(in EncounterActor carrier, int fallbackIndex)
    {
        if (carrier.PartyPosition != PartyPosition.None)
        {
            var m = carrier.PartyPosition.ToMask();
            if ((m & Group1Mask) != PartyPositionMask.None)
                return Group1Mask;
            if ((m & Group2Mask) != PartyPositionMask.None)
                return Group2Mask;
        }
        return (fallbackIndex & 1) == 0 ? Group1Mask : Group2Mask;
    }

    private static PartyBitMask BuildOppositePartyBitMask(in EncounterWorldView world, PartyPositionMask allowedMask)
    {
        var forbidden = PartyBitMask.Empty;
        for (var i = 0; i < world.Party.Length; i++)
        {
            ref readonly var m = ref world.Party[i];
            if (m.PartyPosition == PartyPosition.None)
                continue;
            var slot = m.PartySlot >= 0 ? m.PartySlot : i;
            if ((uint)slot >= 8u)
                continue;
            if ((allowedMask & m.PartyPosition.ToMask()) == PartyPositionMask.None)
                forbidden = forbidden.With(slot);
        }
        return forbidden;
    }

    private static Vector2 GetStandardClockDirection(PartyPosition pos) => pos switch
    {
        PartyPosition.MT => new Vector2(0f, -1f),
        PartyPosition.D4 => new Vector2(0.70710678f, -0.70710678f),
        PartyPosition.H2 => new Vector2(1f, 0f),
        PartyPosition.D2 => new Vector2(0.70710678f, 0.70710678f),
        PartyPosition.ST => new Vector2(0f, 1f),
        PartyPosition.D1 => new Vector2(-0.70710678f, 0.70710678f),
        PartyPosition.H1 => new Vector2(-1f, 0f),
        PartyPosition.D3 => new Vector2(-0.70710678f, -0.70710678f),
        _ => new Vector2(0f, -1f)
    };

    private static float ClockwiseAngleFromNorth(Vector2 posXZ, Vector2 centerXZ)
    {
        var facing = MechanicsMath.FacingFromDirection(posXZ - centerXZ);
        var cw = MathF.PI - facing;
        cw %= MechanicsMath.TwoPi;
        if (cw < 0f)
            cw += MechanicsMath.TwoPi;
        return cw;
    }

    private static Vector2 RotateDirectionXZ(Vector2 dir, float angleRad, bool clockwise)
    {
        var signed = clockwise ? angleRad : -angleRad;
        var (s, c) = MathF.SinCos(signed);
        return new Vector2((dir.X * c) - (dir.Y * s), (dir.X * s) + (dir.Y * c));
    }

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
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAlmagestEnrage, severity: 4, hintCode: "almagest_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLightlessWorldCastbar, severity: 4, hintCode: "lightless_world");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLightlessWorldHit1, severity: 4, hintCode: "lightless_world");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLightlessWorldHit2, severity: 4, hintCode: "lightless_world");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        var vacuum = new Ex75VacuumComponent(this);
        ActivatePersistentComponent(new Ex75DeepFreezeComponent(this));
        ActivatePersistentComponent(vacuum);
        ActivatePersistentComponent(new Ex75GazeOfTheVoidSoaksComponent(this));
        ActivatePersistentComponent(new Ex75DenseAiryEmptinessComponent(this));
        ActivatePersistentComponent(new Ex75NaughtGrowsComponent(this));
        ActivatePersistentComponent(new Ex75MeltdownComponent(this, vacuum));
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
        ActivatePersistentComponent(new StackWithCastComponent(
            this,
            AidShroudedHolyTargets,
            6f,
            isDonutStack: false,
            donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconShroudedHoly));
    }

    private sealed class Ex75DeepFreezeComponent : EncounterComponent
    {
        private const uint AidDeepFreeze = 50044u;
        private const uint IconDeepFreeze = 327u;
        private const uint SidDeepFreeze = 4150u;
        private const float FlareRadiusYalms = 15f;
        private const float FreezingPreArmLeadSec = 1.0f;
        private const float FreezingBridgePostCastSec = 1.2f;
        private const float FreezingDurationFallbackSec = 2.0f;
        private const int MaxSpreads = 8;

        private struct SpreadEntry
        {
            public bool Active;
            public ulong CasterId;
            public ulong TargetId;
            public Vector2 FallbackPosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxSpreads];
        private ulong _playerId;
        private bool _coldSeen;
        private bool _moveActive;
        private float _movePreArmSec;
        private float _moveEndSec;

        public Ex75DeepFreezeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_spreads, 0, _spreads.Length);
            _playerId = 0UL;
            _coldSeen = false;
            _moveActive = false;
            _movePreArmSec = 0f;
            _moveEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDeepFreezeCastBar);
            sink.RegisterOwnedActionId(AidDeepFreeze);
            sink.RegisterOwnedHeadmarkerId(IconDeepFreeze);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDeepFreeze)
                return;

            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.0f;
            var preArmSec = MathF.Max(nowSec, castEnd - FreezingPreArmLeadSec);
            var bridgeEndSec = castEnd + FreezingBridgePostCastSec;
            if (!_moveActive || _coldSeen)
            {
                _coldSeen = false;
                _moveActive = true;
                _movePreArmSec = preArmSec;
                _moveEndSec = bridgeEndSec;
            }
            else
            {
                if (preArmSec < _movePreArmSec)
                    _movePreArmSec = preArmSec;
                if (bridgeEndSec > _moveEndSec)
                    _moveEndSec = bridgeEndSec;
            }

            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.EntityId;
            // ActionEffect lands ~0.24s after cast.EndSec; extend endSec and lead hazard by 1.50s (keeps StartSec > now+4s on 5.2s cast).
            var endSec = castEnd + 0.35f;
            var startSec = MathF.Max(nowSec, endSec - 1.50f);
            for (var i = 0; i < MaxSpreads; i++)
            {
                if (_spreads[i].Active && _spreads[i].CasterId == caster.EntityId)
                {
                    _spreads[i].TargetId = targetId;
                    _spreads[i].FallbackPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _spreads[i].StartSec = startSec;
                    _spreads[i].EndSec = endSec;
                    return;
                }
            }
            for (var i = 0; i < MaxSpreads; i++)
            {
                if (!_spreads[i].Active)
                {
                    _spreads[i] = new SpreadEntry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        TargetId = targetId,
                        FallbackPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        StartSec = startSec,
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
            // Clear only the finishing caster; keep Freezing bridge active so SID 3523 (~100ms post-cast) takes over seamlessly.
            for (var i = 0; i < MaxSpreads; i++)
            {
                if (_spreads[i].Active && _spreads[i].CasterId == caster.EntityId)
                    _spreads[i].Active = false;
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDeepFreeze)
                return;
            var anyActive = false;
            for (var i = 0; i < MaxSpreads; i++)
            {
                if (!_spreads[i].Active)
                    continue;
                if (_spreads[i].CasterId == caster.EntityId)
                    _spreads[i].Active = false;
                else
                    anyActive = true;
            }
            if (!anyActive && !_coldSeen)
                _moveActive = false;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var isLocal = actor.IsLocalPlayer || (_playerId != 0UL && actor.EntityId == _playerId);
            if (!isLocal)
                return;
            if (status.StatusId == SidFreezingUp)
                BeginCold(nowSec, status.RemainingSec);
            else if (status.StatusId == SidDeepFreeze)
                StopMoving();
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var isLocal = actor.IsLocalPlayer || (_playerId != 0UL && actor.EntityId == _playerId);
            if (isLocal && status.StatusId == SidFreezingUp)
                StopMoving();
        }

        private void BeginCold(float nowSec, float remainingSec)
        {
            _coldSeen = true;
            _moveActive = true;
            _movePreArmSec = nowSec;
            _moveEndSec = nowSec + (remainingSec > 0f && float.IsFinite(remainingSec) ? remainingSec : FreezingDurationFallbackSec);
        }

        private void StopMoving()
        {
            _coldSeen = true;
            _moveActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_playerId != world.Player.EntityId)
            {
                if (_playerId != 0UL)
                {
                    _coldSeen = false;
                    _moveActive = false;
                }
                _playerId = world.Player.EntityId;
            }

            if (world.Player.IsDead || world.HasStatus(_playerId, SidDeepFreeze))
                StopMoving();
            else if (!_coldSeen && world.TryGetStatus(_playerId, SidFreezingUp, out var cold))
                BeginCold(world.NowSec, cold.RemainingSec);
            else if (_coldSeen && _moveActive && !world.HasStatus(_playerId, SidFreezingUp))
                _moveActive = false;

            if (_moveActive && world.NowSec > _moveEndSec + 0.1f)
                _moveActive = false;
            for (var i = 0; i < MaxSpreads; i++)
            {
                if (_spreads[i].Active && world.NowSec > _spreads[i].EndSec + 0.5f)
                    _spreads[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_moveActive && world.NowSec >= _movePreArmSec && world.NowSec <= _moveEndSec)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Freezing,
                    ActionId = AidDeepFreeze,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = _movePreArmSec,
                    EndSec = _moveEndSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }

            var activeCount = 0;
            var selfHasFlare = false;
            var flareSumOffset = Vector2.Zero;
            var otherFlarePos = Vector2.Zero;
            var hasOtherFlare = false;
            var earliestEndSec = float.MaxValue;

            for (var i = 0; i < MaxSpreads; i++)
            {
                if (!_spreads[i].Active)
                    continue;
                ref readonly var s = ref _spreads[i];
                var pos = world.TryFindActor(s.TargetId, out var tgt) ? tgt.PosXZ : s.FallbackPosXZ;
                var isSelf = s.TargetId == world.Player.EntityId;
                var endSec = MathF.Max(world.NowSec + 0.15f, s.EndSec);
                if (endSec < earliestEndSec)
                    earliestEndSec = endSec;
                activeCount++;
                if (isSelf)
                {
                    selfHasFlare = true;
                }
                else
                {
                    otherFlarePos = pos;
                    hasOtherFlare = true;
                }
                flareSumOffset += pos - ArenaCenterXZ;
                sink.SubmitHazard(HazardSpec.Circle(
                    pos,
                    FlareRadiusYalms,
                    MathF.Min(s.StartSec, endSec - 0.1f),
                    endSec,
                    certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: s.TargetId,
                    id: AidDeepFreeze + (uint)i,
                    dangerWeight: 3.0f,
                    actionId: AidDeepFreeze));
            }

            // Guide player away from 15y Deep Freeze flares ~2.6s ahead so Freezing movement runs toward the safe side.
            if (activeCount > 0 && !world.Player.IsDead && earliestEndSec < float.MaxValue)
            {
                var safeDir = Vector2.Zero;
                if (!selfHasFlare)
                {
                    if (flareSumOffset.LengthSquared() > 1.0f)
                        safeDir = -Vector2.Normalize(flareSumOffset);
                }
                else if (hasOtherFlare)
                {
                    var away = world.Player.PosXZ - otherFlarePos;
                    if (away.LengthSquared() > 1.0f)
                        safeDir = Vector2.Normalize(away);
                }
                if (safeDir.LengthSquared() > 0.5f)
                {
                    var safeAnchor = ArenaCenterXZ + (safeDir * 16.5f);
                    var goalStart = MathF.Max(world.NowSec, earliestEndSec - 2.95f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = safeAnchor,
                        RadiusYalms = 3.0f,
                        DeadbandYalms = 3.0f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 4.0f,
                        StartSec = goalStart,
                        EndSec = earliestEndSec,
                        IsMandatory = true
                    });
                }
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
        private const uint AidVoidVacuumDetonate = 50001u;

        private const float VacuumHazardRadiusYalms = 7.0f;
        private const float DashToDetonateBridgeSec = 2.85f;
        private const float VacuumCenterClearanceYalms = 7.8f;

        private const int MaxCasts = 24;
        private const int MaxVacuums = 16;
        private const int MaxDetonatedVacuums = 16;
        private const float DetonatedVacuumSuppressSec = 5.0f;

        private struct CastEntry
        {
            public bool Active;
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float HalfAngleRad;
            public bool IsArc;
            public bool IsDetonationCast;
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

        private struct DetonatedVacuumEntry
        {
            public bool Active;
            public ulong EntityId;
            public Vector2 PosXZ;
            public float ExpireSec;
        }

        private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
        private readonly VacuumTrack[] _vacuums = new VacuumTrack[MaxVacuums];
        private readonly DetonatedVacuumEntry[] _detonated = new DetonatedVacuumEntry[MaxDetonatedVacuums];

        public Ex75VacuumComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _casts.Length);
            Array.Clear(_vacuums, 0, _vacuums.Length);
            Array.Clear(_detonated, 0, _detonated.Length);
        }

        private void RecordDetonatedVacuum(ulong entityId, Vector2 posXZ, float nowSec)
        {
            var expireSec = nowSec + DetonatedVacuumSuppressSec;
            var freeIdx = -1;
            var oldestIdx = 0;
            var oldestExpire = float.MaxValue;
            for (var i = 0; i < MaxDetonatedVacuums; i++)
            {
                if (_detonated[i].Active &&
                    ((entityId != 0UL && _detonated[i].EntityId == entityId) ||
                     Vector2.DistanceSquared(_detonated[i].PosXZ, posXZ) <= 2.25f))
                {
                    _detonated[i].EntityId = entityId != 0UL ? entityId : _detonated[i].EntityId;
                    _detonated[i].PosXZ = posXZ;
                    _detonated[i].ExpireSec = expireSec;
                    return;
                }
                if (!_detonated[i].Active && freeIdx < 0)
                    freeIdx = i;
                if (_detonated[i].Active && _detonated[i].ExpireSec < oldestExpire)
                {
                    oldestExpire = _detonated[i].ExpireSec;
                    oldestIdx = i;
                }
            }
            var idx = freeIdx >= 0 ? freeIdx : oldestIdx;
            _detonated[idx] = new DetonatedVacuumEntry
            {
                Active = true,
                EntityId = entityId,
                PosXZ = posXZ,
                ExpireSec = expireSec
            };
        }

        private bool IsRecentlyDetonatedVacuum(ulong entityId, Vector2 posXZ, float nowSec)
        {
            for (var i = 0; i < MaxDetonatedVacuums; i++)
            {
                if (!_detonated[i].Active)
                    continue;
                if (nowSec > _detonated[i].ExpireSec)
                {
                    _detonated[i].Active = false;
                    continue;
                }
                if ((entityId != 0UL && _detonated[i].EntityId == entityId) ||
                    Vector2.DistanceSquared(_detonated[i].PosXZ, posXZ) <= 2.25f)
                    return true;
            }
            return false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSilentTorrentDash3);
            sink.RegisterOwnedActionId(AidSilentTorrentDash);
            sink.RegisterOwnedActionId(AidSilentTorrentDash2);
            sink.RegisterOwnedActionId(AidSilentTorrentArc3);
            sink.RegisterOwnedActionId(AidSilentTorrentArc1);
            sink.RegisterOwnedActionId(AidSilentTorrentArc2);
            sink.RegisterOwnedActionId(AidVoidVacuumDetonate);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var isDash = cast.ActionId == AidSilentTorrentDash
                || cast.ActionId == AidSilentTorrentDash2
                || cast.ActionId == AidSilentTorrentDash3;
            var isDetonate = cast.ActionId == AidVoidVacuumDetonate;
            var halfAngle = cast.ActionId switch
            {
                AidSilentTorrentArc1 => 20f * (MathF.PI / 180f),
                AidSilentTorrentArc2 => 30f * (MathF.PI / 180f),
                AidSilentTorrentArc3 => 10f * (MathF.PI / 180f),
                _ => 0f
            };
            if (!isDash && !isDetonate && halfAngle <= 0f)
                return;

            // Both dashes/detonations and DonutSector arcs center on cast.LocationXZ (for arcs, cast.LocationXZ is the
            // rim curvature origin 18y from center so the r=17..19 arc sweeps across the arena interior through (100,100)).
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var rawEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (isDetonate ? 1.2f : 4f);
            // Each SilentTorrentDash (49995..49997) lands a VoidVacuum at origin that detonates 50001 ~2.5s later
            // (during P3 Meltdown's SID 4562 freeze). Keep the 7y circle continuously active through detonation so
            // there is no blind gap between dash completion and 50001 CastStarted.
            var endSec = isDash
                ? rawEndSec + DashToDetonateBridgeSec
                : (isDetonate ? rawEndSec + 0.35f : rawEndSec);
            var startSec = isDash
                ? MathF.Max(nowSec, rawEndSec - 0.35f)
                : MathF.Max(nowSec, endSec - 0.35f);
            var trackedActionId = (isDash || isDetonate) ? AidVoidVacuumDetonate : cast.ActionId;

            for (var i = 0; i < MaxCasts; i++)
            {
                if (!_casts[i].Active)
                    continue;
                var sameNonArc = !(_casts[i].IsArc) && (isDash || isDetonate)
                    && (_casts[i].CasterId == caster.EntityId || Vector2.DistanceSquared(_casts[i].OriginXZ, origin) <= 2.25f);
                var sameArc = _casts[i].IsArc && halfAngle > 0f
                    && _casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId;
                if (sameNonArc || sameArc)
                {
                    _casts[i].CasterId = caster.EntityId;
                    _casts[i].ActionId = trackedActionId;
                    _casts[i].OriginXZ = origin;
                    _casts[i].FacingRad = cast.RotationRad;
                    _casts[i].HalfAngleRad = halfAngle;
                    _casts[i].IsArc = halfAngle > 0f;
                    _casts[i].IsDetonationCast = isDetonate;
                    _casts[i].StartSec = isDetonate ? MathF.Min(_casts[i].StartSec, startSec) : startSec;
                    _casts[i].EndSec = endSec;
                    return;
                }
            }
            for (var i = 0; i < MaxCasts; i++)
            {
                if (!_casts[i].Active)
                {
                    _casts[i] = new CastEntry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        ActionId = trackedActionId,
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        HalfAngleRad = halfAngle,
                        IsArc = halfAngle > 0f,
                        IsDetonationCast = isDetonate,
                        StartSec = startSec,
                        EndSec = endSec
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            // Never clear pending 50001 detonation entries when the preceding 49995..49997 dash finishes.
            if (cast.ActionId == AidSilentTorrentDash || cast.ActionId == AidSilentTorrentDash2 || cast.ActionId == AidSilentTorrentDash3)
                return;
            if (cast.ActionId == AidVoidVacuumDetonate)
            {
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                RecordDetonatedVacuum(caster.EntityId, origin, nowSec);
            }
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_casts[i].Active && _casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    _casts[i].Active = false;
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSilentTorrentDash || cast.ActionId == AidSilentTorrentDash2 || cast.ActionId == AidSilentTorrentDash3)
            {
                for (var i = 0; i < MaxCasts; i++)
                {
                    if (_casts[i].Active && !_casts[i].IsArc && !_casts[i].IsDetonationCast && _casts[i].CasterId == caster.EntityId)
                        _casts[i].Active = false;
                }
                return;
            }
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_casts[i].Active && _casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    _casts[i].Active = false;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidVoidVacuumDetonate)
                return;
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            RecordDetonatedVacuum(caster.EntityId, origin, nowSec);
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_casts[i].Active && !_casts[i].IsArc &&
                    (_casts[i].CasterId == caster.EntityId || Vector2.DistanceSquared(_casts[i].OriginXZ, origin) <= 2.25f))
                    _casts[i].Active = false;
            }
        }

        public Vector2 ResolveSafeMeltdownBaitAnchor(Vector2 centerXZ, out bool shiftedByVacuum)
        {
            Span<Vector2> activeVacuums = stackalloc Vector2[MaxCasts + MaxVacuums];
            var count = 0;
            for (var i = 0; i < MaxCasts && count < activeVacuums.Length; i++)
            {
                if (_casts[i].Active && !_casts[i].IsArc)
                    activeVacuums[count++] = _casts[i].OriginXZ;
            }
            for (var i = 0; i < MaxVacuums && count < activeVacuums.Length; i++)
            {
                if (_vacuums[i].Active && !_vacuums[i].MovedThisFrame)
                    activeVacuums[count++] = _vacuums[i].LastPosXZ;
            }

            if (count == 0)
            {
                shiftedByVacuum = false;
                return centerXZ;
            }

            var centerMinDist = ComputeMinDistance(centerXZ, activeVacuums[..count]);
            if (centerMinDist >= VacuumCenterClearanceYalms)
            {
                shiftedByVacuum = false;
                return centerXZ;
            }

            shiftedByVacuum = true;
            var bestFallback = centerXZ;
            var bestFallbackClearance = centerMinDist;
            ReadOnlySpan<float> radii = [2.5f, 3.5f, 4.5f, 5.5f, 6.5f];
            const int DirCount = 24;
            for (var rIdx = 0; rIdx < radii.Length; rIdx++)
            {
                var r = radii[rIdx];
                var foundSafeOnRing = false;
                var bestSafePoint = centerXZ;
                var bestSafeClearance = float.NegativeInfinity;
                for (var d = 0; d < DirCount; d++)
                {
                    var angle = d * (MechanicsMath.TwoPi / DirCount);
                    var (s, c) = MathF.SinCos(angle);
                    var cand = centerXZ + new Vector2(s * r, -c * r);
                    var minDist = ComputeMinDistance(cand, activeVacuums[..count]);
                    if (minDist > bestFallbackClearance)
                    {
                        bestFallbackClearance = minDist;
                        bestFallback = cand;
                    }
                    if (minDist >= VacuumCenterClearanceYalms && minDist > bestSafeClearance)
                    {
                        foundSafeOnRing = true;
                        bestSafeClearance = minDist;
                        bestSafePoint = cand;
                    }
                }
                if (foundSafeOnRing)
                    return bestSafePoint;
            }
            return bestFallback;
        }

        private static float ComputeMinDistance(Vector2 p, ReadOnlySpan<Vector2> centers)
        {
            var minDistSq = float.MaxValue;
            for (var i = 0; i < centers.Length; i++)
            {
                var dSq = Vector2.DistanceSquared(p, centers[i]);
                if (dSq < minDistSq)
                    minDistSq = dSq;
            }
            return minDistSq < float.MaxValue ? MathF.Sqrt(minDistSq) : float.MaxValue;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_casts[i].Active && world.NowSec > _casts[i].EndSec + 1.5f)
                    _casts[i].Active = false;
            }

            for (var i = 0; i < MaxDetonatedVacuums; i++)
            {
                if (_detonated[i].Active && world.NowSec > _detonated[i].ExpireSec)
                    _detonated[i].Active = false;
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
                if (IsRecentlyDetonatedVacuum(a.EntityId, pos, world.NowSec))
                    continue;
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
                var coveredByCast = false;
                for (var c = 0; c < MaxCasts; c++)
                {
                    if (_casts[c].Active && !_casts[c].IsArc && Vector2.DistanceSquared(_casts[c].OriginXZ, _vacuums[i].LastPosXZ) <= 2.25f)
                    {
                        coveredByCast = true;
                        break;
                    }
                }
                if (coveredByCast)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    _vacuums[i].LastPosXZ,
                    VacuumHazardRadiusYalms,
                    world.NowSec + 0.5f,
                    world.NowSec + 1.5f,
                    id: OidVoidVacuum + (uint)i,
                    dangerWeight: 2.0f,
                    actionId: AidVoidVacuumDetonate));
            }

            for (var i = 0; i < MaxCasts; i++)
            {
                if (!_casts[i].Active)
                    continue;
                ref readonly var c = ref _casts[i];
                var endSec = MathF.Max(world.NowSec + 0.15f, c.EndSec);
                var startSec = MathF.Min(c.StartSec, endSec - 0.10f);
                if (!c.IsArc)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.OriginXZ,
                        VacuumHazardRadiusYalms,
                        startSec,
                        endSec,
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
                        StartSec = startSec,
                        EndSec = endSec,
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
        private const uint AidBigBang = 50008u;
        private const uint TetherClockSlow = 406u;
        private const uint TetherClockFast = 407u;
        private const uint SidMagicVulnerabilityUp = 2941u;
        private const float ConeHalfAngleRad = 22.5f * (MathF.PI / 180f);
        private const float OrbHitboxSafetyPadYalms = 1.0f;
        private const float FastOrbInitialPauseSec = 2.3f;
        private const float FastOrbFallbackSpeedYps = 2.2f;
        private const float SlowOrbFallbackSpeedYps = 1.2f;
        private const float SmallOrbWaitOffsetYalms = 4.0f;
        private const float BigOrbWaitOffsetYalms = 5.0f;
        private const float SmallOrbContactAvoidYalms = 2.2f;
        private const float BigOrbContactAvoidYalms = 3.2f;
        private const float EmergencySoakOrbRadiusYalms = 11.5f;
        private const float WaitSlotCoreRadiusYalms = 1.0f;
        private const float PartnerStagingMeetDistYalms = 4.0f;
        private const float MinStageRadiusFromCenterYalms = 5.5f;
        private const float MaxStageRadiusFromCenterYalms = 16.5f;
        private const float TorrentAnchorRadiusYalms = 4.2f;
        private const float TorrentAnchorToleranceYalms = 1.0f;
        private const float OrbHelperSearchDistYalms = 10.0f;
        private const float VulnPreStageClearanceYalms = 1.2f;

        private const int MaxOrbs = 8;
        private const int MaxCones = 24;

        private struct OrbEntry
        {
            public bool Active;
            public ulong EntityId;
            public bool Imminent;
            public bool Big;
            public int ClockOrder;
            public float SpawnSec;
            public Vector2 LastPosXZ;
            public Vector2 VelocityXZ;
            public float LastUpdateSec;
        }

        private struct ConeEntry
        {
            public bool Active;
            public ulong CasterId;
            public int OrderIndex;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly OrbEntry[] _orbs = new OrbEntry[MaxOrbs];
        private readonly ConeEntry[] _cones = new ConeEntry[MaxCones];
        private readonly float[] _vulnExpireSec = new float[8];
        private readonly float[] _vulnPreArmExpireSec = new float[8];
        private bool _selfVulnSeenInWorld;
        private int _playerSlot = -1;
        private Vector2 _playerPosXZ;
        private bool _fastOrdered;
        private bool _slowOrdered;
        private int _torrentNextOrder;
        private bool _torrentHasDirection;
        private float _torrentFirstFacingRad;
        private float _torrentStepRad;
        private int _torrentMaxResolvedOrder = -1;

        public Ex75GazeOfTheVoidSoaksComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_orbs, 0, _orbs.Length);
            Array.Clear(_cones, 0, _cones.Length);
            Array.Clear(_vulnExpireSec, 0, _vulnExpireSec.Length);
            Array.Clear(_vulnPreArmExpireSec, 0, _vulnPreArmExpireSec.Length);
            _selfVulnSeenInWorld = false;
            _playerSlot = -1;
            _playerPosXZ = Vector2.Zero;
            _fastOrdered = false;
            _slowOrdered = false;
            _torrentNextOrder = 0;
            _torrentHasDirection = false;
            _torrentFirstFacingRad = 0f;
            _torrentStepRad = 0f;
            _torrentMaxResolvedOrder = -1;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGazeOfTheVoid2);
            sink.RegisterOwnedActionId(AidBurst);
            sink.RegisterOwnedActionId(AidViolentBurst);
            sink.RegisterOwnedActionId(AidBigBang);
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
                        SpawnSec = nowSec,
                        LastPosXZ = source.PosXZ,
                        VelocityXZ = Vector2.Zero,
                        LastUpdateSec = nowSec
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

            var anyActiveCone = false;
            for (var i = 0; i < MaxCones; i++)
            {
                if (_cones[i].Active)
                {
                    anyActiveCone = true;
                    break;
                }
            }
            if (!anyActiveCone)
            {
                _torrentNextOrder = 0;
                _torrentHasDirection = false;
                _torrentMaxResolvedOrder = -1;
            }

            // ActionEffect lands ~0.24-0.32s after cast.EndSec; keep cone active until OnCastFinished/OnEventCast clears it.
            var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 0.35f;
            var startSec = MathF.Max(nowSec, endSec - 0.35f);
            for (var i = 0; i < MaxCones; i++)
            {
                if (!_cones[i].Active)
                {
                    var orderIndex = _torrentNextOrder++;
                    if (orderIndex == 0)
                    {
                        _torrentFirstFacingRad = cast.RotationRad;
                    }
                    else if (orderIndex >= 1 && !_torrentHasDirection)
                    {
                        var delta = MechanicsMath.WrapAngleRad(cast.RotationRad - _torrentFirstFacingRad);
                        if (MathF.Abs(delta) > 0.25f && MathF.Abs(delta) < 2.2f)
                        {
                            _torrentStepRad = delta > 0f ? (MathF.PI * 0.25f) : -(MathF.PI * 0.25f);
                            _torrentHasDirection = true;
                        }
                    }

                    _cones[i] = new ConeEntry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        OrderIndex = orderIndex,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        StartSec = startSec,
                        EndSec = endSec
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
                    ClearConeAt(i);
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidGazeOfTheVoid2)
                return;
            for (var i = 0; i < MaxCones; i++)
            {
                if (_cones[i].Active && _cones[i].CasterId == caster.EntityId)
                    ClearConeAt(i);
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
                        ClearConeAt(i);
                }
                return;
            }
            if (cast.ActionId != AidBurst && cast.ActionId != AidViolentBurst)
                return;

            var matchedOrder = -1;
            var poppedPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var remaining = 0;
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (!_orbs[i].Active)
                    continue;
                if (_orbs[i].EntityId == caster.EntityId)
                {
                    matchedOrder = _orbs[i].ClockOrder;
                    poppedPosXZ = _orbs[i].LastPosXZ;
                    _orbs[i].Active = false;
                }
                else
                {
                    remaining++;
                }
            }

            // ActionEffect arrives ~17-20ms before StatusApplied 2941; pre-arm local vuln briefly when popping an orb nearby
            // so activating the paired slow orb never causes a 1-frame jump toward the slow orb while vulned.
            if ((uint)_playerSlot < 8u && Vector2.DistanceSquared(_playerPosXZ, poppedPosXZ) <= 49f)
            {
                var preArmUntil = nowSec + 0.6f;
                _vulnPreArmExpireSec[_playerSlot] = MathF.Max(_vulnPreArmExpireSec[_playerSlot], preArmUntil);
                _vulnExpireSec[_playerSlot] = MathF.Max(_vulnExpireSec[_playerSlot], preArmUntil);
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
            {
                _fastOrdered = false;
                _slowOrdered = false;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidMagicVulnerabilityUp && (uint)actor.PartySlot < 8u)
            {
                var dur = status.RemainingSec > 0f && float.IsFinite(status.RemainingSec) ? status.RemainingSec : 5.0f;
                _vulnExpireSec[actor.PartySlot] = nowSec + dur;
                _vulnPreArmExpireSec[actor.PartySlot] = 0f;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidMagicVulnerabilityUp && (uint)actor.PartySlot < 8u)
            {
                _vulnExpireSec[actor.PartySlot] = 0f;
                _vulnPreArmExpireSec[actor.PartySlot] = 0f;
                if (actor.PartySlot == _playerSlot)
                    _selfVulnSeenInWorld = false;
            }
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
            {
                _fastOrdered = false;
                _slowOrdered = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            _playerSlot = world.PlayerSlot;
            _playerPosXZ = world.Player.PosXZ;
            if ((uint)world.PlayerSlot < 8u)
            {
                if (world.TryGetStatus(world.Player.EntityId, SidMagicVulnerabilityUp, out var selfVuln))
                {
                    _selfVulnSeenInWorld = true;
                    var rem = selfVuln.RemainingSec > 0f && float.IsFinite(selfVuln.RemainingSec) ? selfVuln.RemainingSec : 0.02f;
                    _vulnExpireSec[world.PlayerSlot] = world.NowSec + rem;
                    _vulnPreArmExpireSec[world.PlayerSlot] = 0f;
                }
                else if (_selfVulnSeenInWorld && world.NowSec > _vulnPreArmExpireSec[world.PlayerSlot])
                {
                    _selfVulnSeenInWorld = false;
                    _vulnExpireSec[world.PlayerSlot] = 0f;
                }
            }

            var anyActiveCone = false;
            for (var i = 0; i < MaxCones; i++)
            {
                if (!_cones[i].Active)
                    continue;
                if (world.NowSec > _cones[i].EndSec + 0.5f)
                    ClearConeAt(i);
                else
                    anyActiveCone = true;
            }
            if (!anyActiveCone)
            {
                _torrentNextOrder = 0;
                _torrentHasDirection = false;
                _torrentMaxResolvedOrder = -1;
            }
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (_orbs[i].Active && world.TryFindActor(_orbs[i].EntityId, out var a))
                {
                    var dt = world.NowSec - _orbs[i].LastUpdateSec;
                    if (dt > 0.02f && dt < 1.0f)
                        _orbs[i].VelocityXZ = (a.PosXZ - _orbs[i].LastPosXZ) / dt;
                    else if (dt >= 1.0f)
                        _orbs[i].VelocityXZ = Vector2.Zero;
                    _orbs[i].LastPosXZ = a.PosXZ;
                    _orbs[i].LastUpdateSec = world.NowSec;
                }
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
            var selfMask = (uint)world.PlayerSlot < 8u ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            if (earliestConeEnd < float.MaxValue)
            {
                for (var i = 0; i < MaxCones; i++)
                {
                    if (!_cones[i].Active)
                        continue;
                    ref readonly var c = ref _cones[i];
                    if (c.EndSec > earliestConeEnd + 2.2f)
                        continue;
                    var coneEnd = MathF.Max(world.NowSec + 0.15f, c.EndSec);
                    var isCurrent = c.EndSec <= earliestConeEnd + 1.0f;
                    var startSec = MathF.Max(world.NowSec, coneEnd - (isCurrent ? 2.0f : 1.0f));
                    var spec = HazardSpec.Cone(
                        c.OriginXZ,
                        c.FacingRad,
                        40f,
                        ConeHalfAngleRad,
                        startSec,
                        coneEnd,
                        id: AidGazeOfTheVoid2 + (uint)i,
                        dangerWeight: isCurrent ? 4.5f : 2.5f,
                        actionId: AidGazeOfTheVoid2);
                    if (isCurrent)
                        sink.SubmitHazard(in spec);
                    else
                        sink.SubmitFutureHazard(in spec);
                }

                // Guide the player through the standard 3-stage inner circle dodge (#7 start -> #0 -> #2).
                if (_torrentHasDirection)
                {
                    var targetAngle = _torrentMaxResolvedOrder < 0
                        ? (_torrentFirstFacingRad - _torrentStepRad)
                        : (_torrentMaxResolvedOrder <= 1
                            ? _torrentFirstFacingRad
                            : (_torrentFirstFacingRad + (2f * _torrentStepRad)));
                    var anchorXZ = ArenaCenterXZ + (MechanicsMath.DirectionFromFacing(targetAngle) * TorrentAnchorRadiusYalms);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = anchorXZ,
                        RadiusYalms = TorrentAnchorToleranceYalms,
                        TargetPartyMask = selfMask,
                        Weight = 5.0f,
                        StartSec = world.NowSec,
                        EndSec = MathF.Max(world.NowSec + 0.2f, earliestConeEnd),
                        IsMandatory = true
                    });
                }
            }

            var playerIsTank = world.Player.Role == JobRole.Tank;
            var playerSlot = world.PlayerSlot;
            var playerVuln = (uint)playerSlot < 8u && _vulnExpireSec[playerSlot] > world.NowSec;

            var vulnMask = PartyBitMask.Empty;
            for (var s = 0; s < 8; s++)
            {
                if (_vulnExpireSec[s] > world.NowSec)
                    vulnMask = vulnMask.With(s);
            }
            var tankMask = PartyBitMask.Empty;
            var nonTankMask = PartyBitMask.Empty;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                if (!m.IsAlive || (uint)m.PartySlot >= 8u)
                    continue;
                if (m.Role == JobRole.Tank)
                    tankMask = tankMask.With(m.PartySlot);
                else
                    nonTankMask = nonTankMask.With(m.PartySlot);
            }
            if ((uint)playerSlot < 8u && !world.Player.IsDead)
            {
                if (playerIsTank)
                    tankMask = tankMask.With(playerSlot);
                else
                    nonTankMask = nonTankMask.With(playerSlot);
            }
            var eligibleSoakerMask = (playerIsTank ? tankMask : nonTankMask) & ~vulnMask;
            if (eligibleSoakerMask.IsEmpty && !playerVuln)
                eligibleSoakerMask = PartyBitMask.All8 & ~vulnMask;

            var meteorainOpt = Module.ActiveStrategy.GetOption("p1.meteorain", "std_cw");
            var jpClockMode = string.Equals(meteorainOpt, "jp_clock", StringComparison.OrdinalIgnoreCase);

            var vulnedPositions = PartyPositionMask.None;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                if ((uint)m.PartySlot < 8u && _vulnExpireSec[m.PartySlot] > world.NowSec && m.PartyPosition != PartyPosition.None)
                    vulnedPositions |= m.PartyPosition.ToMask();
            }

            // Ex75 orb soaks are 2-person role pairs ordered clockwise from each wave's Big (Tank) orb:
            // ClockOrder 0 (Big) = MT+ST, ClockOrder 1 = H1+H2, ClockOrder 2 = D1+D2, ClockOrder 3 = D3+D4.
            var myClockOrder = GetOrbClockOrderForPosition(world.Player.PartyPosition);
            var hasOrderedMyOrb = false;
            if (myClockOrder >= 0)
            {
                for (var i = 0; i < MaxOrbs; i++)
                {
                    if (_orbs[i].Active && _orbs[i].Imminent && _orbs[i].ClockOrder == myClockOrder)
                    {
                        hasOrderedMyOrb = true;
                        break;
                    }
                }
            }

            var partnerPos = GetOrbPartnerPosition(world.Player.PartyPosition);
            var partnerExists = false;
            var partnerAlive = false;
            var partnerVuln = false;
            var hasLivePartner = false;
            var partnerPosXZ = Vector2.Zero;
            if (partnerPos != PartyPosition.None)
            {
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (m.PartyPosition != partnerPos)
                        continue;
                    partnerExists = true;
                    partnerAlive = m.IsAlive;
                    if (m.IsAlive)
                    {
                        partnerVuln = (uint)m.PartySlot < 8u && _vulnExpireSec[m.PartySlot] > world.NowSec;
                        if (!partnerVuln)
                        {
                            hasLivePartner = true;
                            partnerPosXZ = m.PosXZ;
                        }
                    }
                    break;
                }
            }

            Span<int> soakOrbIndices = stackalloc int[MaxOrbs];
            var soakOrbCount = 0;
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (!_orbs[i].Active)
                    continue;
                ref readonly var o = ref _orbs[i];
                var radius = o.Big ? 6f : 5f;
                var isMyOrb = hasOrderedMyOrb
                    ? (o.Imminent && o.ClockOrder == myClockOrder)
                    : (o.Imminent && (o.Big == playerIsTank));
                var canSoak = isMyOrb && !playerVuln;
                if (canSoak && partnerExists && !partnerAlive && !playerIsTank)
                {
                    var waitOffset = o.Big ? BigOrbWaitOffsetYalms : SmallOrbWaitOffsetYalms;
                    var contactTouchDist = o.Big ? 3.5f : 2.8f;
                    CheckBackupSoakerForOrb(in world, o.LastPosXZ, world.Player.PosXZ, contactTouchDist, waitOffset, out _, out var helperApproaching);
                    if (!helperApproaching)
                        canSoak = false;
                }
                if (canSoak && soakOrbCount < MaxOrbs)
                {
                    soakOrbIndices[soakOrbCount++] = i;
                }
                else if (!canSoak)
                {
                    var isMoving = o.VelocityXZ.LengthSquared() > 0.01f;
                    var hazStart = world.NowSec + (o.Imminent ? 0.25f : 0.50f);
                    var hazEnd = world.NowSec + (o.Imminent ? 1.50f : 1.80f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        o.LastPosXZ,
                        radius + OrbHitboxSafetyPadYalms,
                        hazStart,
                        hazEnd,
                        id: AidBurst + (uint)i,
                        dangerWeight: o.Imminent ? 3.5f : 2.0f,
                        actionId: o.Big ? AidViolentBurst : AidBurst) with
                    {
                        IsMovingOrRotating = isMoving,
                        MotionRefSec = world.NowSec,
                        LinearVelocity = isMoving ? o.VelocityXZ : Vector2.Zero
                    });
                }
            }

            for (var i = 1; i < soakOrbCount; i++)
            {
                var keyIdx = soakOrbIndices[i];
                var keyOrder = _orbs[keyIdx].ClockOrder >= 0 ? _orbs[keyIdx].ClockOrder : int.MaxValue;
                var keyAng = ClockwiseAngleFromNorth(_orbs[keyIdx].LastPosXZ, ArenaCenterXZ);
                var j = i - 1;
                while (j >= 0)
                {
                    var prevIdx = soakOrbIndices[j];
                    var prevOrder = _orbs[prevIdx].ClockOrder >= 0 ? _orbs[prevIdx].ClockOrder : int.MaxValue;
                    var prevAng = ClockwiseAngleFromNorth(_orbs[prevIdx].LastPosXZ, ArenaCenterXZ);
                    var swap = prevOrder != keyOrder ? prevOrder > keyOrder : prevAng > keyAng;
                    if (!swap)
                        break;
                    soakOrbIndices[j + 1] = prevIdx;
                    j--;
                }
                soakOrbIndices[j + 1] = keyIdx;
            }

            var slotCount = 0;
            var slots = default(SlotCandidateBuffer8);
            var earliestResolveAtSec = float.PositiveInfinity;
            for (var k = 0; k < soakOrbCount && slotCount < 8; k++)
            {
                var orbIdx = soakOrbIndices[k];
                ref readonly var o = ref _orbs[orbIdx];
                var allowedPos = o.ClockOrder >= 0
                    ? GetOrbPairMaskForClockOrder(o.ClockOrder)
                    : (o.Big ? PartyPositionMask.Tanks : NonTankPositionsMask);
                var preferred = (hasOrderedMyOrb && o.ClockOrder == myClockOrder)
                    ? world.Player.PartyPosition
                    : GetDefaultPreferredPositionForClockOrder(o.ClockOrder, o.Big, vulnedPositions, jpClockMode);
                var forbidden = vulnMask | BuildOppositePartyBitMask(in world, allowedPos);

                var toOrb = o.LastPosXZ - ArenaCenterXZ;
                var orbDistFromCenter = toOrb.Length();
                var orbDir = orbDistFromCenter > 0.05f ? toOrb / orbDistFromCenter : new Vector2(0f, -1f);

                // Estimate real orb-to-boss arrival ETA instead of a rolling 2.0s fake deadline so walking orbs never trigger panic Sprint/Repelling Shot.
                var fallbackSpeed = o.Imminent ? FastOrbFallbackSpeedYps : SlowOrbFallbackSpeedYps;
                var inwardSpeed = Vector2.Dot(o.VelocityXZ, -orbDir);
                var effSpeed = inwardSpeed >= 0.6f ? MathF.Min(inwardSpeed, 3.0f) : fallbackSpeed;
                var pauseRem = o.Imminent && orbDistFromCenter > 18.0f
                    ? MathF.Max(0f, FastOrbInitialPauseSec - MathF.Max(0f, world.NowSec - o.SpawnSec))
                    : 0f;
                var etaSec = Math.Clamp(pauseRem + (MathF.Max(0f, orbDistFromCenter - 2.5f) / effSpeed), 2.5f, 15.0f);
                var resolveAtSec = world.NowSec + etaSec;
                if (resolveAtSec < earliestResolveAtSec)
                    earliestResolveAtSec = resolveAtSec;

                var anchorXZ = o.LastPosXZ;
                var coreRadius = o.Big ? 4.5f : 3.5f;
                var isAssignedToMe = !hasOrderedMyOrb || o.ClockOrder == myClockOrder;
                var waitOffset = o.Big ? BigOrbWaitOffsetYalms : SmallOrbWaitOffsetYalms;
                var contactTouchDist = o.Big ? 3.5f : 2.8f;
                if (isAssignedToMe && hasLivePartner && orbDistFromCenter > EmergencySoakOrbRadiusYalms)
                {
                    var partnerDistToOrb = Vector2.Distance(partnerPosXZ, o.LastPosXZ);
                    var partnerDistToSelf = Vector2.Distance(partnerPosXZ, world.Player.PosXZ);
                    var partnerReady = partnerDistToOrb <= contactTouchDist
                        || (partnerDistToOrb <= waitOffset + 0.5f && partnerDistToSelf <= PartnerStagingMeetDistYalms);
                    if (!partnerReady)
                    {
                        // Wait outside solo-trigger contact distance yet still inside the 5y/6y share blast radius.
                        var stageDist = Math.Clamp(orbDistFromCenter - waitOffset, MinStageRadiusFromCenterYalms, MaxStageRadiusFromCenterYalms);
                        anchorXZ = ArenaCenterXZ + (orbDir * stageDist);
                        coreRadius = WaitSlotCoreRadiusYalms;
                        sink.SubmitHazard(HazardSpec.Circle(
                            o.LastPosXZ,
                            o.Big ? BigOrbContactAvoidYalms : SmallOrbContactAvoidYalms,
                            world.NowSec,
                            world.NowSec + 0.8f,
                            id: AidBurst + 100u + (uint)orbIdx,
                            dangerWeight: 3.5f,
                            actionId: o.Big ? AidViolentBurst : AidBurst));
                    }
                }
                else if (isAssignedToMe && partnerExists && !playerIsTank && (!partnerAlive || partnerVuln) && orbDistFromCenter > EmergencySoakOrbRadiusYalms)
                {
                    CheckBackupSoakerForOrb(in world, o.LastPosXZ, world.Player.PosXZ, contactTouchDist, waitOffset, out var helperReady, out _);
                    if (!helperReady)
                    {
                        var stageDist = Math.Clamp(orbDistFromCenter - waitOffset, MinStageRadiusFromCenterYalms, MaxStageRadiusFromCenterYalms);
                        anchorXZ = ArenaCenterXZ + (orbDir * stageDist);
                        coreRadius = WaitSlotCoreRadiusYalms;
                        sink.SubmitHazard(HazardSpec.Circle(
                            o.LastPosXZ,
                            o.Big ? BigOrbContactAvoidYalms : SmallOrbContactAvoidYalms,
                            world.NowSec,
                            world.NowSec + 0.8f,
                            id: AidBurst + 100u + (uint)orbIdx,
                            dangerWeight: 3.5f,
                            actionId: o.Big ? AidViolentBurst : AidBurst));
                    }
                }

                slots[slotCount] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)slotCount,
                    AnchorXZ = anchorXZ,
                    CoreRadiusYalms = coreRadius,
                    MinSoakers = 1,
                    MaxSoakers = 2,
                    IsVitalSlot = true,
                    ForbiddenPartyMask = forbidden,
                    PreferredPosition = preferred,
                    AllowedPositions = allowedPos
                };
                slotCount++;
            }

            if (slotCount > 0)
            {
                var slotAllowedMask = hasOrderedMyOrb && myClockOrder >= 0
                    ? (eligibleSoakerMask & ~BuildOppositePartyBitMask(in world, GetOrbPairMaskForClockOrder(myClockOrder)))
                    : eligibleSoakerMask;
                if (slotAllowedMask.IsEmpty && !playerVuln && (uint)playerSlot < 8u)
                    slotAllowedMask = PartyBitMask.FromSlot(playerSlot);

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidBurst,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)slotCount,
                    Slots = slots,
                    ResolveAtSec = float.IsFinite(earliestResolveAtSec) ? earliestResolveAtSec : world.NowSec + 6.0f,
                    AllowedPartyMask = slotAllowedMask
                });
            }
            else if (earliestConeEnd == float.MaxValue && playerVuln && myClockOrder >= 0)
            {
                // Pre-stage safely outside the next assigned orb while Magic Vulnerability Up (2941) is still ticking.
                var nextOrbIdx = -1;
                for (var i = 0; i < MaxOrbs; i++)
                {
                    if (_orbs[i].Active && _orbs[i].Imminent && _orbs[i].ClockOrder == myClockOrder)
                    {
                        nextOrbIdx = i;
                        break;
                    }
                }
                if (nextOrbIdx < 0)
                {
                    for (var i = 0; i < MaxOrbs; i++)
                    {
                        if (_orbs[i].Active && _orbs[i].ClockOrder == myClockOrder)
                        {
                            nextOrbIdx = i;
                            break;
                        }
                    }
                }
                if (nextOrbIdx >= 0)
                {
                    ref readonly var no = ref _orbs[nextOrbIdx];
                    var canPreStage = !partnerExists || partnerAlive;
                    if (!canPreStage)
                    {
                        var waitOff = no.Big ? BigOrbWaitOffsetYalms : SmallOrbWaitOffsetYalms;
                        var touchDist = no.Big ? 3.5f : 2.8f;
                        CheckBackupSoakerForOrb(in world, no.LastPosXZ, world.Player.PosXZ, touchDist, waitOff, out _, out var helperApproaching);
                        canPreStage = helperApproaching;
                    }
                    if (canPreStage)
                    {
                        var orbRadius = no.Big ? 6f : 5f;
                        var preStageOffset = orbRadius + OrbHitboxSafetyPadYalms + VulnPreStageClearanceYalms;
                        var toOrb = no.LastPosXZ - ArenaCenterXZ;
                        var orbDist = toOrb.Length();
                        var orbDir = orbDist > 0.05f ? toOrb / orbDist : new Vector2(0f, -1f);
                        var preAnchor = no.LastPosXZ - (orbDir * preStageOffset);
                        var fromCenter = preAnchor - ArenaCenterXZ;
                        var fromCenterDist = fromCenter.Length();
                        if (fromCenterDist > 17.5f)
                            preAnchor = ArenaCenterXZ + ((fromCenter / fromCenterDist) * 17.5f);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = preAnchor,
                            RadiusYalms = 1.5f,
                            TargetPartyMask = selfMask,
                            Weight = 3.5f,
                            StartSec = world.NowSec,
                            EndSec = MathF.Max(world.NowSec + 0.15f, _vulnExpireSec[playerSlot]),
                            IsMandatory = true
                        });
                    }
                }
            }
        }

        private void ClearConeAt(int index)
        {
            _cones[index].Active = false;
            if (_cones[index].OrderIndex > _torrentMaxResolvedOrder)
                _torrentMaxResolvedOrder = _cones[index].OrderIndex;
        }

        private void CheckBackupSoakerForOrb(
            in EncounterWorldView world,
            Vector2 orbPosXZ,
            Vector2 selfPosXZ,
            float contactTouchDist,
            float waitOffset,
            out bool helperReady,
            out bool helperApproaching)
        {
            helperReady = false;
            helperApproaching = false;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                if (m.EntityId == world.Player.EntityId || !m.IsAlive)
                    continue;
                if ((uint)m.PartySlot < 8u && _vulnExpireSec[m.PartySlot] > world.NowSec)
                    continue;

                var distToOrb = Vector2.Distance(m.PosXZ, orbPosXZ);
                var distToSelf = Vector2.Distance(m.PosXZ, selfPosXZ);
                if (distToOrb <= contactTouchDist + 0.8f
                    || (distToOrb <= waitOffset + 1.0f && distToSelf <= PartnerStagingMeetDistYalms))
                {
                    helperReady = true;
                    helperApproaching = true;
                    return;
                }
                if (distToOrb <= OrbHelperSearchDistYalms)
                    helperApproaching = true;
            }
        }

        private static PartyPosition GetOrbPartnerPosition(PartyPosition pos) => pos switch
        {
            PartyPosition.MT => PartyPosition.ST,
            PartyPosition.ST => PartyPosition.MT,
            PartyPosition.H1 => PartyPosition.H2,
            PartyPosition.H2 => PartyPosition.H1,
            PartyPosition.D1 => PartyPosition.D2,
            PartyPosition.D2 => PartyPosition.D1,
            PartyPosition.D3 => PartyPosition.D4,
            PartyPosition.D4 => PartyPosition.D3,
            _ => PartyPosition.None
        };

        private static int GetOrbClockOrderForPosition(PartyPosition pos) => pos switch
        {
            PartyPosition.MT or PartyPosition.ST => 0,
            PartyPosition.H1 or PartyPosition.H2 => 1,
            PartyPosition.D1 or PartyPosition.D2 => 2,
            PartyPosition.D3 or PartyPosition.D4 => 3,
            _ => -1
        };

        private static PartyPositionMask GetOrbPairMaskForClockOrder(int clockOrder) => clockOrder switch
        {
            0 => PartyPositionMask.Tanks,
            1 => PartyPositionMask.Healers,
            2 => PartyPositionMask.D1 | PartyPositionMask.D2,
            3 => PartyPositionMask.D3 | PartyPositionMask.D4,
            _ => NonTankPositionsMask
        };

        private static PartyPosition GetDefaultPreferredPositionForClockOrder(int clockOrder, bool isBig, PartyPositionMask vulnedPositions, bool jpClockMode) => clockOrder switch
        {
            0 => (vulnedPositions & PartyPositionMask.MT) == PartyPositionMask.None ? PartyPosition.MT : PartyPosition.ST,
            1 => (vulnedPositions & PartyPositionMask.H1) == PartyPositionMask.None ? PartyPosition.H1 : PartyPosition.H2,
            2 => (vulnedPositions & PartyPositionMask.D1) == PartyPositionMask.None ? PartyPosition.D1 : PartyPosition.D2,
            3 => (vulnedPositions & PartyPositionMask.D3) == PartyPositionMask.None ? PartyPosition.D3 : PartyPosition.D4,
            _ => isBig ? PartyPosition.MT : (jpClockMode ? PartyPosition.D2 : PartyPosition.D1)
        };

        private void OrganizeOrbs()
        {
            OrganizeOrbGroup(imminent: true, ref _fastOrdered);
            OrganizeOrbGroup(imminent: false, ref _slowOrdered);
        }

        private void OrganizeOrbGroup(bool imminent, ref bool groupOrdered)
        {
            if (groupOrdered)
                return;

            var groupCount = 0;
            var start = -1;
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (!_orbs[i].Active || _orbs[i].Imminent != imminent)
                    continue;
                groupCount++;
                if (_orbs[i].Big)
                    start = i;
            }
            if (groupCount != 4 || start < 0)
                return;

            Span<float> keys = stackalloc float[MaxOrbs];
            var startAngle = MechanicsMath.FacingFromDirection(_orbs[start].LastPosXZ - ArenaCenterXZ);
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (!_orbs[i].Active || _orbs[i].Imminent != imminent)
                    continue;
                // All standard EX75 strategies (Default / Game8 / CN Moogle) assign orb pairs clockwise from the Big Tank orb:
                // 0=MT+ST (Big), 1=H1+H2, 2=D1+D2, 3=D3+D4.
                var a = MechanicsMath.FacingFromDirection(_orbs[i].LastPosXZ - ArenaCenterXZ);
                var d = startAngle - a;
                if (d < 0f)
                    d += MechanicsMath.TwoPi;
                keys[i] = i == start ? 0f : d;
            }
            for (var i = 0; i < MaxOrbs; i++)
            {
                if (!_orbs[i].Active || _orbs[i].Imminent != imminent)
                    continue;
                var order = 0;
                for (var j = 0; j < MaxOrbs; j++)
                {
                    if (j != i && _orbs[j].Active && _orbs[j].Imminent == imminent && keys[j] < keys[i])
                        order++;
                }
                _orbs[i].ClockOrder = order;
            }
            groupOrdered = true;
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
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _startSec = MathF.Max(nowSec, _endSec - 0.35f);
            }
            else if (cast.ActionId == AidAiryEmptiness)
            {
                _active = true;
                _isDense = false;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _startSec = MathF.Max(nowSec, _endSec - 0.35f);
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDenseEmptiness || cast.ActionId == AidAiryEmptiness)
                _active = false;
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
            var castActionId = _isDense ? AidDenseEmptiness : AidAiryEmptiness;
            var resolveActionId = _isDense ? AidDenseEmptiness1 : AidAiryEmptiness1;

            // Dense Emptiness (50033/50035) is a 4+4 proximity-baited cone stack (Group 1 West, Group 2 East);
            // Airy Emptiness (50032/50034) is a 2+2+2+2 partner cone stack at fixed intercardinals:
            //   NW = MT+D3, NE = H2+D4, SE = ST+D2, SW = H1+D1.
            // Use fixed role-based anchors around the boss rather than chasing live healer positions so wandering
            // or dead healers never pull players across the arena or into the wrong cone.
            const float StackRadiusFromBoss = 6.0f;
            const float Diag = 0.70710678f;

            Span<Vector2> groupDirs = stackalloc Vector2[4];
            Span<PartyPositionMask> groupMasks = stackalloc PartyPositionMask[4];
            int groupCount;
            if (_isDense)
            {
                groupCount = 2;
                groupDirs[0] = new Vector2(-1f, 0f); // West = Group 1 (MT/H1/D1/D3)
                groupMasks[0] = Group1Mask;
                groupDirs[1] = new Vector2(1f, 0f);  // East = Group 2 (ST/H2/D2/D4)
                groupMasks[1] = Group2Mask;
            }
            else
            {
                groupCount = 4;
                groupDirs[0] = new Vector2(-Diag, -Diag); // NW = MT+D3
                groupMasks[0] = PartyPositionMask.MT | PartyPositionMask.D3;
                groupDirs[1] = new Vector2(Diag, -Diag);  // NE = H2+D4
                groupMasks[1] = PartyPositionMask.H2 | PartyPositionMask.D4;
                groupDirs[2] = new Vector2(Diag, Diag);   // SE = ST+D2
                groupMasks[2] = PartyPositionMask.ST | PartyPositionMask.D2;
                groupDirs[3] = new Vector2(-Diag, Diag);  // SW = H1+D1
                groupMasks[3] = PartyPositionMask.H1 | PartyPositionMask.D1;
            }

            var selfPos = world.Player.PartyPosition;
            var selfMask = selfPos.ToMask();
            var myGroupIdx = -1;
            if (selfMask != PartyPositionMask.None)
            {
                for (var g = 0; g < groupCount; g++)
                {
                    if ((groupMasks[g] & selfMask) != PartyPositionMask.None)
                    {
                        myGroupIdx = g;
                        break;
                    }
                }
            }
            if (myGroupIdx < 0)
            {
                var bestDistSq = float.MaxValue;
                for (var g = 0; g < groupCount; g++)
                {
                    var anchor = origin + (groupDirs[g] * StackRadiusFromBoss);
                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, anchor);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        myGroupIdx = g;
                    }
                }
            }

            for (var g = 0; g < groupCount; g++)
            {
                if (g == myGroupIdx)
                    continue;
                var facing = MechanicsMath.FacingFromDirection(groupDirs[g]);
                sink.SubmitHazard(HazardSpec.Cone(
                    origin,
                    facing,
                    60f,
                    halfAngle,
                    _startSec,
                    _endSec,
                    certainty: HazardCertainty.DeterministicStatic,
                    id: castActionId + (uint)g,
                    dangerWeight: 2.5f,
                    actionId: castActionId));
            }

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.PersonalDamage,
                TargetEntityId = world.Player.EntityId,
                TargetPartyMask = PartyBitMask.All8,
                ActionOrStatusId = resolveActionId,
                TriggerAtSec = MathF.Max(world.NowSec, _endSec),
                Severity = 3,
                HintCode = "stack_soak"
            });

            if (world.Player.IsDead)
                return;

            var myAnchorXZ = origin + (groupDirs[myGroupIdx] * StackRadiusFromBoss);
            if (selfMask != PartyPositionMask.None)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = myAnchorXZ,
                    RadiusYalms = _isDense ? 3.0f : 2.2f,
                    DeadbandYalms = _isDense ? 2.5f : 1.8f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5.0f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
            else
            {
                var slots = default(SlotCandidateBuffer8);
                for (var g = 0; g < groupCount; g++)
                {
                    slots[g] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)g,
                        AnchorXZ = origin + (groupDirs[g] * StackRadiusFromBoss),
                        CoreRadiusYalms = _isDense ? 3.0f : 2.2f,
                        AllowedPositions = groupMasks[g],
                        ForbiddenPartyMask = BuildOppositePartyBitMask(in world, groupMasks[g]),
                        IsVitalSlot = true
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = castActionId,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.RoleBalancedPairStack,
                    SlotCount = (byte)groupCount,
                    Slots = slots,
                    ResolveAtSec = _endSec,
                    AllowedPartyMask = PartyBitMask.All8
                });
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
        private const float WildChargeDurationSec = 9.5f;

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
        private readonly ulong[] _wcTetherTargets = new ulong[2];
        private int _wcTetherCount;

        private bool _wcActive;
        private bool _wcSingle;
        private ulong _wcSourceId;
        private ulong _wcIconTargetId;
        private float _wcStartSec;
        private float _wcEndSec;

        public Ex75NaughtGrowsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _aoes.Length);
            Array.Clear(_wcTetherTargets, 0, _wcTetherTargets.Length);
            _wcTetherCount = 0;
            _wcActive = false;
            _wcSourceId = 0UL;
            _wcIconTargetId = 0UL;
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

            // Reset stale tether cache only when starting a new wave; keep same-wave Tether 430 targets if they arrived just before the icon.
            if (!_wcActive || (nowSec - _wcStartSec) > 2.0f)
            {
                Array.Clear(_wcTetherTargets, 0, _wcTetherTargets.Length);
                _wcTetherCount = 0;
            }

            var resolvedTarget = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            var isPartyLike = !actor.IsHostile && (actor.PartySlot >= 0 || actor.IsPlayer || actor.IsNpcBuddy || actor.Category == CombatEntityCategory.PartyMember);
            _wcActive = true;
            _wcSingle = iconId == IconWildChargeSingle && _wcTetherCount < 2;
            if (actor.IsHostile)
                _wcSourceId = actor.EntityId;
            else if (actor.EntityId != resolvedTarget && !isPartyLike)
                _wcSourceId = actor.EntityId;
            _wcIconTargetId = (actor.IsHostile && resolvedTarget == actor.EntityId) ? 0UL : resolvedTarget;
            _wcStartSec = nowSec;
            _wcEndSec = nowSec + WildChargeDurationSec;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherWildCharge)
                return;

            // FFLogs confirms HM 701/702 fire on Enuo while Tether 430 (Player -> Enuo) carries the actual player target(s).
            if (!_wcActive || (nowSec - _wcStartSec) > 2.0f)
            {
                Array.Clear(_wcTetherTargets, 0, _wcTetherTargets.Length);
                _wcTetherCount = 0;
                _wcIconTargetId = 0UL;
                _wcActive = true;
                _wcSingle = true;
                _wcStartSec = nowSec;
                _wcEndSec = nowSec + WildChargeDurationSec;
            }
            else
            {
                _wcEndSec = MathF.Max(_wcEndSec, nowSec + WildChargeDurationSec);
            }

            if (tether.TargetEntityId != 0UL)
                _wcSourceId = tether.TargetEntityId;

            if (source.EntityId != 0UL && !source.IsHostile)
            {
                var exists = false;
                for (var i = 0; i < _wcTetherCount; i++)
                {
                    if (_wcTetherTargets[i] == source.EntityId)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists && _wcTetherCount < _wcTetherTargets.Length)
                    _wcTetherTargets[_wcTetherCount++] = source.EntityId;
                if (_wcTetherCount >= 2)
                    _wcSingle = false;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidNaughtGrowsCircle && cast.ActionId != AidNaughtGrowsDonut &&
                cast.ActionId != AidNaughtGrowsBossCircle && cast.ActionId != AidNaughtGrowsBossDonut)
                return;

            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            var startSec = MathF.Max(nowSec, endSec - 0.35f);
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
                        StartSec = startSec,
                        EndSec = endSec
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

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = 0; i < MaxAoes; i++)
            {
                if (_aoes[i].Active && _aoes[i].CasterId == caster.EntityId && _aoes[i].ActionId == cast.ActionId)
                    _aoes[i].Active = false;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidGreatReturnToNothing && cast.ActionId != AidReturnToNothing)
                return;
            if (_wcTetherCount > 1 && cast.TargetEntityId != 0UL)
            {
                for (var i = 0; i < _wcTetherCount; i++)
                {
                    if (_wcTetherTargets[i] == cast.TargetEntityId)
                    {
                        for (var j = i + 1; j < _wcTetherCount; j++)
                            _wcTetherTargets[j - 1] = _wcTetherTargets[j];
                        _wcTetherTargets[_wcTetherCount - 1] = 0UL;
                        _wcTetherCount--;
                        break;
                    }
                }
                if (_wcTetherCount == 0)
                    _wcActive = false;
                return;
            }
            _wcActive = false;
            _wcTetherCount = 0;
            Array.Clear(_wcTetherTargets, 0, _wcTetherTargets.Length);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_wcActive && world.NowSec > _wcEndSec + 1.0f)
            {
                _wcActive = false;
                _wcTetherCount = 0;
                Array.Clear(_wcTetherTargets, 0, _wcTetherTargets.Length);
            }
            for (var i = 0; i < MaxAoes; i++)
            {
                if (!_aoes[i].Active)
                    continue;
                EncounterActor caster = default;
                var hasLiveCaster = _aoes[i].CasterId != 0UL && world.TryFindActor(_aoes[i].CasterId, out caster);
                var stillCastingSame = hasLiveCaster && caster.IsCasting && caster.CastActionId == _aoes[i].ActionId;
                if (stillCastingSame)
                {
                    if (caster.CastRemainingSec > 0.05f)
                    {
                        var liveEnd = world.NowSec + caster.CastRemainingSec;
                        if (liveEnd > _aoes[i].EndSec)
                            _aoes[i].EndSec = liveEnd;
                    }
                    else if (world.NowSec >= _aoes[i].EndSec)
                    {
                        _aoes[i].EndSec = world.NowSec + 0.25f;
                    }
                }
                if (world.NowSec > _aoes[i].EndSec + 0.5f && !stillCastingSame)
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
                        sink.SubmitHazard(HazardSpec.Donut(a.OriginXZ, 6f, 40f, a.StartSec, a.EndSec, id: a.ActionId + (uint)i, dangerWeight: 2.0f, actionId: a.ActionId));
                        break;
                }
            }

            EncounterActor src = default;
            var hasWcSrc = _wcSourceId != 0UL && world.TryFindActor(_wcSourceId, out src);
            if (!hasWcSrc && world.HasPrimaryBoss)
            {
                src = world.PrimaryBoss;
                hasWcSrc = true;
            }
            if (_wcActive && hasWcSrc)
            {
                var wcSlots = default(SlotCandidateBuffer8);
                var wcCount = 0;
                var slotAllowed = PartyBitMask.All8;
                var selfPosMask = world.Player.PartyPosition.ToMask();
                var selfIsCarrier = false;
                var hasTethers = _wcTetherCount > 0;
                var isSingleMode = hasTethers ? (_wcSingle && _wcTetherCount == 1) : _wcSingle;
                GoalHintSpec singleWcGoal = default;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (!m.IsAlive)
                        continue;
                    bool isTarget;
                    if (hasTethers)
                    {
                        isTarget = _wcTetherTargets[0] == m.EntityId || (_wcTetherCount >= 2 && _wcTetherTargets[1] == m.EntityId);
                    }
                    else if (isSingleMode)
                    {
                        isTarget = _wcIconTargetId != 0UL && _wcIconTargetId != src.EntityId && m.EntityId == _wcIconTargetId;
                    }
                    else
                    {
                        isTarget = m.Role == JobRole.Healer;
                    }
                    if (!isTarget)
                        continue;

                    if (m.EntityId == world.Player.EntityId)
                        selfIsCarrier = true;

                    var offsetVec = m.PosXZ - src.PosXZ;
                    var distToBoss = offsetVec.Length();
                    var dir = distToBoss > 0.05f ? offsetVec / distToBoss : new Vector2(0f, 1f);
                    // Return to Nothing (49983/49984) fires from outer rim inward toward the boss:
                    // tanks stand outside the tethered carrier to take the front hit; non-tanks stand inside closer to the boss.
                    var stackPos = world.Player.Role == JobRole.Tank
                        ? src.PosXZ + (dir * MathF.Min(distToBoss + 2.5f, 18.5f))
                        : src.PosXZ + (dir * MathF.Max(1.5f, distToBoss - 2.2f));
                    singleWcGoal = new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = stackPos,
                        TargetEntityId = m.EntityId,
                        RadiusYalms = 2.0f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4.5f,
                        StartSec = _wcStartSec,
                        EndSec = _wcEndSec,
                        IsMandatory = true
                    };
                    if (!isSingleMode && world.TryFindPartySlot(m.EntityId, out var carrierSlot))
                        slotAllowed = slotAllowed.Without(carrierSlot);

                    var carrierGroupMask = isSingleMode
                        ? PartyPositionMask.All
                        : GetLightPartyMaskForCarrier(in m, wcCount);
                    if (!isSingleMode && selfPosMask != PartyPositionMask.None && (carrierGroupMask & selfPosMask) == PartyPositionMask.None)
                    {
                        var otherFacing = MechanicsMath.FacingFromDirection(dir);
                        var hazStart = MathF.Max(world.NowSec, _wcEndSec - 0.35f);
                        sink.SubmitHazard(HazardSpec.Rect(
                            src.PosXZ,
                            otherFacing,
                            40f,
                            3f,
                            hazStart,
                            _wcEndSec,
                            certainty: HazardCertainty.DeterministicStatic,
                            ownerEntityId: m.EntityId,
                            id: AidGreatReturnToNothing + (uint)wcCount,
                            dangerWeight: 2.5f,
                            actionId: AidGreatReturnToNothing));
                    }

                    if (wcCount < 8)
                    {
                        wcSlots[wcCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)wcCount,
                            AnchorXZ = stackPos,
                            CoreRadiusYalms = 2.0f,
                            AllowedPositions = carrierGroupMask,
                            ForbiddenPartyMask = isSingleMode ? PartyBitMask.Empty : BuildOppositePartyBitMask(in world, carrierGroupMask),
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
                if (wcCount == 1 && !selfIsCarrier)
                    sink.SubmitGoal(in singleWcGoal);
                else if (wcCount >= 2 && !selfIsCarrier)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = IconWildChargeDouble,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.RoleBalancedPairStack,
                        SlotCount = (byte)wcCount,
                        Slots = wcSlots,
                        ResolveAtSec = _wcEndSec,
                        AllowedPartyMask = slotAllowed
                    });
                }
            }
        }
    }

    private sealed class Ex75MeltdownComponent : EncounterComponent
    {
        private const uint AidMeltdown1 = 50041u;
        private const uint AidMeltdown2 = 50042u;
        private const float CenterAnchorRadiusYalms = 2.0f;
        private const float CenterBaitPostCastBridgeSec = 1.5f;
        private const float NoMoveBridgeFallbackSec = 2.4f;
        private const float SpreadClockRadiusYalms = 11.5f;
        private const float SpreadSlotCoreRadiusYalms = 1.8f;
        private const int MaxEntries = 16;

        private struct Entry
        {
            public bool Active;
            public ulong CasterId;
            public ulong TargetId;
            public uint ActionId;
            public bool IsSpread;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private readonly Ex75VacuumComponent _vacuum;
        private ulong _playerId;
        private bool _baitCenterActive;
        private float _baitCenterStartSec;
        private float _baitCenterDeadlineSec;
        private float _baitCenterBridgeExpireSec;
        private bool _noMoveActive;
        private bool _noMoveSeen;
        private float _noMoveStartSec;
        private float _noMoveEndSec;

        public Ex75MeltdownComponent(EncounterModule module, Ex75VacuumComponent vacuum) : base(module)
        {
            _vacuum = vacuum;
        }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _entries.Length);
            _playerId = 0UL;
            _baitCenterActive = false;
            _baitCenterStartSec = 0f;
            _baitCenterDeadlineSec = 0f;
            _baitCenterBridgeExpireSec = 0f;
            _noMoveActive = false;
            _noMoveSeen = false;
            _noMoveStartSec = 0f;
            _noMoveEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMeltdown);
            sink.RegisterOwnedActionId(AidMeltdown1);
            sink.RegisterOwnedActionId(AidMeltdown2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMeltdown)
            {
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.0f;
                _baitCenterActive = true;
                _baitCenterStartSec = nowSec;
                // Keep Goal deadline strictly at castEnd so caster TurretHold arrives before 50041/50042 freeze;
                // preserve the short bridge only to hold center through the ~0.3s gap until 50041 CastStarted.
                _baitCenterDeadlineSec = castEnd;
                _baitCenterBridgeExpireSec = castEnd + CenterBaitPostCastBridgeSec;
                return;
            }

            if (cast.ActionId != AidMeltdown1 && cast.ActionId != AidMeltdown2)
                return;

            // Puddles (50041) and spreads (50042) start casting ~180-315ms before SID 4562 applies:
            // release the center-bait anchor and arm proactive NoMovement immediately so the player freezes in place.
            _baitCenterActive = false;
            if (!_noMoveActive && !_noMoveSeen)
            {
                _noMoveActive = true;
                _noMoveStartSec = nowSec;
                _noMoveEndSec = nowSec + NoMoveBridgeFallbackSec;
            }

            // ActionEffect lands ~0.21-0.28s after cast.EndSec; pad endSec by +0.30s and use standard 0.35s delayed-snapshot lead
            // (with solver SnapshotCushionSec ~0.35s, gives ~0.60-0.65s real pre-detonation clearance while preserving ~1.6s straight-line
            // exit across center puddles after SID 4562 ends so roles go directly to 8-way clock spots without detouring).
            var meltdownEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId == AidMeltdown1 ? 4.2f : 5.2f);
            var endSec = meltdownEnd + 0.30f;
            var startSec = MathF.Max(nowSec, endSec - 0.35f);
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                {
                    _entries[i].TargetId = cast.TargetEntityId;
                    _entries[i].PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _entries[i].StartSec = startSec;
                    _entries[i].EndSec = endSec;
                    return;
                }
            }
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
                        IsSpread = cast.ActionId == AidMeltdown2,
                        PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        StartSec = startSec,
                        EndSec = endSec
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidMeltdown1 && cast.ActionId != AidMeltdown2)
                return;
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                    _entries[i].Active = false;
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMeltdown)
            {
                _baitCenterActive = false;
                return;
            }
            if (cast.ActionId != AidMeltdown1 && cast.ActionId != AidMeltdown2)
                return;
            var anyActive = false;
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    continue;
                if (_entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                    _entries[i].Active = false;
                else
                    anyActive = true;
            }
            if (!anyActive && !_noMoveSeen)
                _noMoveActive = false;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var isLocal = actor.IsLocalPlayer || (_playerId != 0UL && actor.EntityId == _playerId);
            if (!isLocal || status.StatusId != SidChainsOfCondemnation)
                return;
            _baitCenterActive = false;
            _noMoveSeen = true;
            _noMoveActive = true;
            _noMoveStartSec = nowSec;
            _noMoveEndSec = nowSec + (status.RemainingSec > 0f && float.IsFinite(status.RemainingSec) ? status.RemainingSec : 2.0f);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var isLocal = actor.IsLocalPlayer || (_playerId != 0UL && actor.EntityId == _playerId);
            if (!isLocal || status.StatusId != SidChainsOfCondemnation)
                return;
            _noMoveSeen = true;
            _noMoveActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_playerId != world.Player.EntityId)
            {
                if (_playerId != 0UL)
                {
                    _noMoveActive = false;
                    _noMoveSeen = false;
                }
                _playerId = world.Player.EntityId;
            }

            if (_baitCenterActive && world.NowSec > _baitCenterBridgeExpireSec)
                _baitCenterActive = false;

            if (world.Player.IsDead)
            {
                _noMoveActive = false;
            }
            else if (!_noMoveSeen && world.TryGetStatus(_playerId, SidChainsOfCondemnation, out var status))
            {
                _baitCenterActive = false;
                _noMoveSeen = true;
                _noMoveActive = true;
                _noMoveStartSec = world.NowSec;
                _noMoveEndSec = world.NowSec + (status.RemainingSec > 0f && float.IsFinite(status.RemainingSec) ? status.RemainingSec : 2.0f);
            }
            else if (_noMoveSeen && _noMoveActive && !world.HasStatus(_playerId, SidChainsOfCondemnation))
            {
                _noMoveActive = false;
            }
            else if (_noMoveActive && world.NowSec > _noMoveEndSec + 0.1f)
            {
                _noMoveActive = false;
            }

            var anyEntries = false;
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    continue;
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                    _entries[i].Active = false;
                else
                    anyEntries = true;
            }

            if (!anyEntries && !_noMoveActive && !_baitCenterActive && _noMoveSeen && !world.HasStatus(_playerId, SidChainsOfCondemnation))
                _noMoveSeen = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_baitCenterActive && !_noMoveActive && !world.Player.IsDead)
            {
                var baitCenterXZ = _vacuum.ResolveSafeMeltdownBaitAnchor(ArenaCenterXZ, out var shiftedByVacuum);
                var radius = shiftedByVacuum ? 2.5f : CenterAnchorRadiusYalms;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = baitCenterXZ,
                    RadiusYalms = radius,
                    DeadbandYalms = radius,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5.0f,
                    StartSec = _baitCenterStartSec,
                    EndSec = MathF.Max(world.NowSec + 0.1f, _baitCenterDeadlineSec),
                    IsMandatory = true
                });
            }

            if (_noMoveActive && !world.Player.IsDead)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Acceleration,
                    ActionId = AidMeltdown1,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = _noMoveStartSec,
                    EndSec = _noMoveEndSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }

            var hasActiveSpread = false;
            var earliestSpreadEndSec = float.PositiveInfinity;
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    continue;
                ref readonly var e = ref _entries[i];
                var pos = e.IsSpread && world.TryFindActor(e.TargetId, out var tgt) ? tgt.PosXZ : e.PosXZ;
                var certainty = e.IsSpread
                    ? (e.TargetId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic)
                    : HazardCertainty.DeterministicStatic;
                var endSec = MathF.Max(world.NowSec + 0.1f, e.EndSec);
                if (e.IsSpread)
                {
                    hasActiveSpread = true;
                    if (endSec < earliestSpreadEndSec)
                        earliestSpreadEndSec = endSec;
                }
                sink.SubmitHazard(HazardSpec.Circle(
                    pos,
                    5f,
                    MathF.Min(e.StartSec, endSec - 0.1f),
                    endSec,
                    certainty: certainty,
                    ownerEntityId: e.IsSpread ? e.TargetId : e.CasterId,
                    id: (e.IsSpread ? AidMeltdown2 : AidMeltdown1) + (uint)i,
                    actionId: e.IsSpread ? AidMeltdown2 : AidMeltdown1));
            }

            // Once cease-fire (SID 4562) clears, assign 8-way clock-spot spread anchors so every role exits
            // cleanly to its own lane (MT=N, D4=NE, H2=E, D2=SE, ST=S, D1=SW, H1=W, D3=NW) instead of colliding.
            if (hasActiveSpread && !_noMoveActive && !world.Player.IsDead)
            {
                var spreadSlots = default(SlotCandidateBuffer8);
                for (var s = 0; s < Clockwise8Positions.Length; s++)
                {
                    var rolePos = Clockwise8Positions[s];
                    var anchor = ArenaCenterXZ + (GetStandardClockDirection(rolePos) * SpreadClockRadiusYalms);
                    spreadSlots[s] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)s,
                        AnchorXZ = anchor,
                        CoreRadiusYalms = SpreadSlotCoreRadiusYalms,
                        PreferredPosition = rolePos,
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidMeltdown2,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)Clockwise8Positions.Length,
                    Slots = spreadSlots,
                    ResolveAtSec = earliestSpreadEndSec,
                    AllowedPartyMask = PartyBitMask.All8
                });
            }
        }
    }

    private sealed class Ex75PassageOfNaughtComponent : EncounterComponent
    {
        private const uint AidPassage2 = 49985u;
        private const uint AidPassage1 = 49986u;
        private const uint AidPassage = 49987u;
        private const uint TetherPortal1 = 393u;
        private const uint TetherPortal2 = 395u;
        private const uint TetherPortal3 = 396u;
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
            sink.RegisterOwnedTetherId(TetherPortal1);
            sink.RegisterOwnedTetherId(TetherPortal2);
            sink.RegisterOwnedTetherId(TetherPortal3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidPassage && cast.ActionId != AidPassage1 && cast.ActionId != AidPassage2)
                return;

            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            var startSec = MathF.Max(nowSec, endSec - 0.35f);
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
                        StartSec = startSec,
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
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                    _entries[i].Active = false;
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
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
        private const uint AidDimensionZeroVisual = 50047u;
        private const uint AidDimensionZeroHits = 50048u;
        private const uint IconDimensionZeroTarget = 719u;

        private bool _active;
        private ulong _targetId;
        private bool _hasCastFacing;
        private float _castFacingRad;
        private int _hits;
        private float _startSec;
        private float _endSec;

        public Ex75DimensionZeroComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _hasCastFacing = false;
            _castFacingRad = 0f;
            _hits = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDimensionZeroVisual);
            sink.RegisterOwnedActionId(AidDimensionZeroHits);
            sink.RegisterOwnedHeadmarkerId(IconDimensionZeroTarget);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconDimensionZeroTarget)
                return;
            _active = true;
            _targetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            _hasCastFacing = false;
            _hits = 0;
            _startSec = nowSec;
            _endSec = nowSec + 10.0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDimensionZeroVisual)
                return;
            if (!_active)
            {
                _active = true;
                _hits = 0;
                _startSec = nowSec;
            }
            _hasCastFacing = true;
            _castFacingRad = cast.RotationRad;
            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
            _endSec = MathF.Max(_endSec, castEnd + 3.6f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDimensionZeroHits || !_active)
                return;
            _hits++;
            if (_hits >= 3)
            {
                _active = false;
                _hasCastFacing = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.0f)
            {
                _active = false;
                _hasCastFacing = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var hasBoss = world.HasPrimaryBoss;
            var bossPos = hasBoss ? world.PrimaryBoss.PosXZ : ArenaCenterXZ;
            var bossFacing = _hasCastFacing ? _castFacingRad : (hasBoss ? world.PrimaryBoss.FacingRad : 0f);
            var fallbackDir = MechanicsMath.DirectionFromFacing(bossFacing);

            // Guard against HM 719 landing on Enuo (hostile/boss): resolve stack corridor from boss facing with Tank-in-front offset.
            EncounterActor tgt = default;
            var hasPlayerTarget = _targetId != 0UL
                && (!hasBoss || _targetId != world.PrimaryBoss.EntityId)
                && world.TryFindActor(_targetId, out tgt)
                && !tgt.IsHostile;

            var isTank = world.Player.Role == JobRole.Tank;
            Vector2 dir;
            if (hasPlayerTarget)
            {
                dir = MechanicsMath.NormalizeOrDefault(tgt.PosXZ - bossPos, fallbackDir);
                if (_targetId == world.Player.EntityId && !world.Player.IsDead)
                {
                    // Hold steady as the line-stack carrier so party can line up and choreography yields.
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = world.Player.PosXZ,
                        RadiusYalms = 2.5f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 2.0f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = false
                    });
                }
                else if (!tgt.IsDead && !world.Player.IsDead)
                {
                    var dist = Vector2.Distance(bossPos, tgt.PosXZ);
                    var anchorXZ = isTank
                        ? bossPos + (dir * MathF.Max(3.0f, dist - 3.0f))
                        : tgt.PosXZ + (dir * 2.0f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.LineStack,
                        OriginXZ = bossPos,
                        TargetXZ = anchorXZ,
                        TargetEntityId = _targetId,
                        RadiusYalms = 4f,
                        LengthYalms = isTank ? MathF.Max(6.0f, dist - 1.0f) : 60f,
                        MinAlongYalms = isTank ? 1.5f : MathF.Max(4.5f, dist * 0.5f),
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }
            else
            {
                dir = fallbackDir;
                if (!world.Player.IsDead)
                {
                    var anchorXZ = bossPos + (dir * (isTank ? 4.5f : 10.0f));
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.LineStack,
                        OriginXZ = bossPos,
                        TargetXZ = anchorXZ,
                        TargetEntityId = 0UL,
                        RadiusYalms = 4f,
                        LengthYalms = isTank ? 7.5f : 60f,
                        MinAlongYalms = isTank ? 2.0f : 6.0f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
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
        private const float MoveDistance = 3.0f;
        private const float StepSec = 0.69f;
        private const int MaxSteps = 13;
        private const float ActivationDelay = 6.0f;
        private const float PerimeterKiteRadiusYalms = 18.4f;
        private const float PrePosLeadAngleRad = 65f * (MathF.PI / 180f);
        private const float JumpPrePosLeadAngleRad = 28f * (MathF.PI / 180f);
        private const float JumpPrePosExtraLeadAngleRad = 15f * (MathF.PI / 180f);
        private const float JumpHandoffLeadSec = 5.6f;
        private const float DesiredOrbClearanceYalms = 13.5f;
        private const float MinLeadAngleFromOrbRad = 42f * (MathF.PI / 180f);
        private const float MaxLeadAngleFromOrbRad = 64f * (MathF.PI / 180f);
        private const float LeadHoldToleranceRad = 2f * (MathF.PI / 180f);
        private const float LeadHoldMaxAheadRad = 120f * (MathF.PI / 180f);
        private const float MaxArcStepAngleRad = 22f * (MathF.PI / 180f);
        private const float ActiveChaseSprintCloseDistYalms = 11.5f;
        private const float ActiveChaseSprintCatchupOrbDistYalms = 14.0f;
        private const float ActiveChaseSprintCatchupTargetDistYalms = 10.0f;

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
            public float ObservedAtSec;
        }

        private readonly ChaserEntry[] _chasers = new ChaserEntry[MaxChasers];
        private readonly JumpEntry[] _jumps = new JumpEntry[MaxJumps];
        private readonly ulong[] _knownChaserIds = new ulong[MaxChasers * 2];
        private int _knownChaserCount;
        private PartyBitMask _markedTargets;
        private readonly ulong[] _markedTargetIds = new ulong[8];
        private int _markedTargetCount;

        public Ex75NaughtHuntsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_chasers, 0, _chasers.Length);
            Array.Clear(_jumps, 0, _jumps.Length);
            Array.Clear(_knownChaserIds, 0, _knownChaserIds.Length);
            _knownChaserCount = 0;
            _markedTargets = PartyBitMask.Empty;
            _markedTargetCount = 0;
        }

        private bool HasSeenChaser(ulong sourceId)
        {
            if (sourceId == 0UL)
                return false;
            for (var i = 0; i < _knownChaserCount; i++)
            {
                if (_knownChaserIds[i] == sourceId)
                    return true;
            }
            return false;
        }

        private void RecordKnownChaser(ulong sourceId)
        {
            if (sourceId == 0UL || HasSeenChaser(sourceId))
                return;
            if (_knownChaserCount < _knownChaserIds.Length)
                _knownChaserIds[_knownChaserCount++] = sourceId;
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
            var resolvedId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (resolvedId != 0UL)
            {
                var exists = false;
                for (var i = 0; i < _markedTargetCount; i++)
                {
                    if (_markedTargetIds[i] == resolvedId)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists && _markedTargetCount < _markedTargetIds.Length)
                    _markedTargetIds[_markedTargetCount++] = resolvedId;
            }
            if (resolvedId == actor.EntityId && (uint)actor.PartySlot < 8u)
                _markedTargets = _markedTargets.With(actor.PartySlot);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherNaughtHuntFirst)
            {
                var alreadyKnown = HasSeenChaser(source.EntityId);
                RecordKnownChaser(source.EntityId);
                for (var j = 0; j < MaxJumps; j++)
                {
                    if (_jumps[j].Active && _jumps[j].TargetId == tether.TargetEntityId)
                        _jumps[j].Active = false;
                }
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
                            IsInitialCast = !alreadyKnown,
                            CastsDone = 0,
                            NextAtSec = alreadyKnown ? (nowSec + StepSec) : (nowSec + ActivationDelay)
                        };
                        return;
                    }
                }
            }
            else if (tether.TetherId == TetherNaughtHuntJump)
            {
                for (var i = 0; i < MaxJumps; i++)
                {
                    if (_jumps[i].Active && _jumps[i].SourceId == source.EntityId && _jumps[i].TargetId == tether.TargetEntityId)
                    {
                        _jumps[i].ObservedAtSec = nowSec;
                        return;
                    }
                }
                for (var i = 0; i < MaxJumps; i++)
                {
                    if (!_jumps[i].Active)
                    {
                        _jumps[i] = new JumpEntry
                        {
                            Active = true,
                            SourceId = source.EntityId,
                            TargetId = tether.TargetEntityId,
                            ObservedAtSec = nowSec
                        };
                        return;
                    }
                }
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            // TetherBroken can arrive with TetherId == 0u; clear preview jumps only and never drop an active
            // chaser's TargetId on TetherId == 0u so step1/step2 predictions stay continuous mid-chase.
            if (tether.TetherId == 0u || tether.TetherId == TetherNaughtHuntJump)
            {
                for (var i = 0; i < MaxJumps; i++)
                {
                    if (_jumps[i].Active && _jumps[i].SourceId == source.EntityId &&
                        (tether.TargetEntityId == 0UL || _jumps[i].TargetId == tether.TargetEntityId))
                        _jumps[i].Active = false;
                }
            }
            if (tether.TetherId == TetherNaughtHuntFirst && tether.TargetEntityId != 0UL)
            {
                for (var i = 0; i < MaxChasers; i++)
                {
                    if (_chasers[i].Active && _chasers[i].SourceId == source.EntityId &&
                        _chasers[i].TargetId == tether.TargetEntityId)
                        _chasers[i].TargetId = 0UL;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEndlessChaseCast)
                return;

            RecordKnownChaser(caster.EntityId);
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
            {
                _markedTargets = PartyBitMask.Empty;
                _markedTargetCount = 0;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEndlessChaseInstant)
                return;

            RecordKnownChaser(caster.EntityId);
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
            for (var i = 0; i < _markedTargetCount; i++)
            {
                if (world.TryFindPartySlot(_markedTargetIds[i], out var slot) && (uint)slot < 8u)
                    _markedTargets = _markedTargets.With(slot);
            }
            for (var i = 0; i < MaxChasers; i++)
            {
                if (_chasers[i].Active && world.NowSec > _chasers[i].NextAtSec + 3.5f)
                    _chasers[i].Active = false;
            }
            for (var i = 0; i < MaxJumps; i++)
            {
                if (_jumps[i].Active && world.NowSec > _jumps[i].ObservedAtSec + 8.0f)
                    _jumps[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var strategy = Module.ActiveStrategy;
            var huntOpt = strategy.GetOption("p4.naught_hunts", strategy.PreferClockwise ? "std_cw" : "cn_moogle_ccw");
            var kiteClockwise = !huntOpt.Contains("ccw", StringComparison.OrdinalIgnoreCase);
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            var anyChasingSelf = false;

            for (var i = 0; i < MaxChasers; i++)
            {
                if (!_chasers[i].Active)
                    continue;
                ref readonly var c = ref _chasers[i];
                var chasingSelf = c.TargetId == world.Player.EntityId && !world.Player.IsDead;
                if (chasingSelf)
                    anyChasingSelf = true;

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

                    if (chasingSelf)
                    {
                        var orbDir = MechanicsMath.NormalizeOrDefault(c.PosXZ - ArenaCenterXZ, new Vector2(0f, -1f));
                        var prePosXZ = ArenaCenterXZ + (RotateDirectionXZ(orbDir, PrePosLeadAngleRad, kiteClockwise) * PerimeterKiteRadiusYalms);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = prePosXZ,
                            DeadbandYalms = 2.0f,
                            RadiusYalms = 2.0f,
                            TargetPartyMask = selfMask,
                            Weight = 5.0f,
                            StartSec = world.NowSec,
                            EndSec = endSec,
                            IsMandatory = true
                        });
                        if (endSec - world.NowSec <= 2.5f)
                        {
                            sink.SubmitSprintWindow(new SprintWindowSpec
                            {
                                WindowId = AidEndlessChaseCast,
                                Priority = SprintPriority.MandatoryHard,
                                StartSec = MathF.Max(world.NowSec, endSec - 2.0f),
                                EndSec = endSec + 0.5f,
                                MinDistanceYalms = 18f,
                                ReasonCode = "ex75_naught_hunts_chase"
                            });
                        }
                    }
                    continue;
                }

                var idBase = AidEndlessChaseInstant + (uint)(i * 10);
                var remaining = Math.Max(1, MaxSteps - c.CastsDone);
                var step1End = MathF.Max(world.NowSec + 0.25f, c.NextAtSec);

                if (world.TryFindActor(c.TargetId, out var tgt) && !tgt.IsDead)
                {
                    var toTgt = tgt.PosXZ - c.PosXZ;
                    var dist = toTgt.Length();
                    if (dist > 0.1f)
                    {
                        var dir = toTgt / dist;
                        // c.PosXZ is the puddle that JUST resolved; step1Pos is the ACTUAL incoming hit at NextAtSec.
                        var step1Pos = c.PosXZ + (dir * MathF.Min(MoveDistance, dist));
                        sink.SubmitHazard(HazardSpec.Circle(
                            step1Pos,
                            ChaseRadius,
                            world.NowSec,
                            step1End,
                            id: idBase,
                            dangerWeight: 3.5f,
                            isTrailingWave: true,
                            actionId: AidEndlessChaseInstant));

                        if (remaining >= 2)
                        {
                            var step2Pos = c.PosXZ + (dir * MathF.Min(MoveDistance * 2f, dist));
                            sink.SubmitHazard(HazardSpec.Circle(
                                step2Pos,
                                ChaseRadius,
                                world.NowSec,
                                MathF.Max(world.NowSec + 0.45f, step1End + StepSec),
                                id: idBase + 1u,
                                dangerWeight: 3.0f,
                                isTrailingWave: true,
                                actionId: AidEndlessChaseInstant));
                        }
                        if (remaining >= 3 && dist > MoveDistance)
                        {
                            var step3Pos = c.PosXZ + (dir * MathF.Min(MoveDistance * 3f, dist));
                            sink.SubmitFutureHazard(HazardSpec.Circle(
                                step3Pos,
                                ChaseRadius,
                                MathF.Max(world.NowSec, step1End),
                                step1End + (StepSec * 2f),
                                id: idBase + 2u,
                                dangerWeight: 2.0f,
                                isTrailingWave: true,
                                actionId: AidEndlessChaseInstant));
                        }
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            c.PosXZ,
                            ChaseRadius,
                            world.NowSec,
                            step1End,
                            id: idBase,
                            dangerWeight: 3.5f,
                            isTrailingWave: true,
                            actionId: AidEndlessChaseInstant));
                    }
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.PosXZ,
                        ChaseRadius,
                        world.NowSec,
                        step1End,
                        id: idBase,
                        dangerWeight: 3.5f,
                        isTrailingWave: true,
                        actionId: AidEndlessChaseInstant));
                }

                if (chasingSelf)
                {
                    var orbOffset = c.PosXZ - ArenaCenterXZ;
                    var orbRadius = orbOffset.Length();
                    var orbDir = orbRadius > 0.05f ? orbOffset / orbRadius : new Vector2(0f, -1f);
                    var playerDir = MechanicsMath.NormalizeOrDefault(world.Player.PosXZ - ArenaCenterXZ, orbDir);

                    // Compute desired lead angle ahead of the orb on the outer rim so step1/step2 hazards stay clear
                    // without dragging the orb inward across center chords or outrunning it across the arena.
                    var desiredLeadRad = MinLeadAngleFromOrbRad;
                    if (orbRadius > 0.5f)
                    {
                        var denom = 2f * orbRadius * PerimeterKiteRadiusYalms;
                        var cosAngle = ((orbRadius * orbRadius) + (PerimeterKiteRadiusYalms * PerimeterKiteRadiusYalms) - (DesiredOrbClearanceYalms * DesiredOrbClearanceYalms)) / denom;
                        desiredLeadRad = cosAngle <= -1f
                            ? MaxLeadAngleFromOrbRad
                            : (cosAngle >= 1f ? MinLeadAngleFromOrbRad : Math.Clamp(MathF.Acos(cosAngle), MinLeadAngleFromOrbRad, MaxLeadAngleFromOrbRad));
                    }

                    // Positive signedAhead means player is ahead of the orb in the chosen kite direction.
                    var rawDelta = MechanicsMath.AngleDelta(
                        MechanicsMath.FacingFromDirection(orbDir),
                        MechanicsMath.FacingFromDirection(playerDir));
                    var signedAhead = kiteClockwise ? -rawDelta : rawDelta;

                    Vector2 kiteTargetXZ;
                    if (signedAhead >= desiredLeadRad - LeadHoldToleranceRad && signedAhead <= LeadHoldMaxAheadRad)
                    {
                        // Already safely ahead: hold on the outer rim and let the orb pace steadily instead of pulling away.
                        kiteTargetXZ = ArenaCenterXZ + (playerDir * PerimeterKiteRadiusYalms);
                    }
                    else
                    {
                        var stepAngle = signedAhead >= 0f && signedAhead < desiredLeadRad
                            ? MathF.Min(desiredLeadRad - signedAhead, MaxArcStepAngleRad)
                            : MaxArcStepAngleRad;
                        kiteTargetXZ = ArenaCenterXZ + (RotateDirectionXZ(playerDir, stepAngle, kiteClockwise) * PerimeterKiteRadiusYalms);
                    }

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = kiteTargetXZ,
                        DeadbandYalms = 1.5f,
                        RadiusYalms = 1.5f,
                        TargetPartyMask = selfMask,
                        Weight = 5.5f,
                        StartSec = world.NowSec,
                        EndSec = step1End,
                        IsMandatory = true
                    });

                    var playerDistToOrb = Vector2.Distance(world.Player.PosXZ, c.PosXZ);
                    var playerDistToTarget = Vector2.Distance(world.Player.PosXZ, kiteTargetXZ);
                    if (playerDistToOrb < ActiveChaseSprintCloseDistYalms
                        || (playerDistToOrb < ActiveChaseSprintCatchupOrbDistYalms && playerDistToTarget > ActiveChaseSprintCatchupTargetDistYalms))
                    {
                        sink.SubmitSprintWindow(new SprintWindowSpec
                        {
                            WindowId = AidEndlessChaseInstant,
                            Priority = SprintPriority.MandatoryHard,
                            StartSec = world.NowSec,
                            EndSec = step1End + (StepSec * 2f),
                            MinDistanceYalms = 18f,
                            ReasonCode = "ex75_naught_hunts_chase"
                        });
                    }
                }
            }

            for (var i = 0; i < MaxJumps; i++)
            {
                if (!_jumps[i].Active)
                    continue;
                ref readonly var jmp = ref _jumps[i];
                var hasSrc = world.TryFindActor(jmp.SourceId, out var src);
                var hasDst = world.TryFindActor(jmp.TargetId, out var dst);
                if (hasSrc && hasDst)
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

                // Tether 405 previews the wave-2 chaser handoff ~5.6s before Tether 404 transfers.
                // Pre-position the receiving player ahead of the current kiter on the outer perimeter and pre-arm Sprint
                // so they are already in place when the chaser jumps instead of starting late from mid-arena.
                if (!anyChasingSelf && !world.Player.IsDead && jmp.TargetId == world.Player.EntityId && hasSrc)
                {
                    var hasLinkedChaser = false;
                    var linkedChaserPosXZ = Vector2.Zero;
                    for (var cIdx = 0; cIdx < MaxChasers; cIdx++)
                    {
                        if (_chasers[cIdx].Active && _chasers[cIdx].TargetId == jmp.SourceId)
                        {
                            hasLinkedChaser = true;
                            linkedChaserPosXZ = _chasers[cIdx].PosXZ;
                            break;
                        }
                    }

                    var srcDir = MechanicsMath.NormalizeOrDefault(
                        src.PosXZ - ArenaCenterXZ,
                        hasLinkedChaser
                            ? MechanicsMath.NormalizeOrDefault(linkedChaserPosXZ - ArenaCenterXZ, new Vector2(0f, -1f))
                            : new Vector2(0f, -1f));

                    // Follow the kiting teammate's actual direction around the arena when clearly established; fall back to strategy.
                    var effectiveCw = kiteClockwise;
                    if (hasLinkedChaser)
                    {
                        var orbDir = MechanicsMath.NormalizeOrDefault(linkedChaserPosXZ - ArenaCenterXZ, srcDir);
                        var delta = MechanicsMath.AngleDelta(
                            MechanicsMath.FacingFromDirection(orbDir),
                            MechanicsMath.FacingFromDirection(srcDir));
                        if (MathF.Abs(delta) > 8f * (MathF.PI / 180f))
                            effectiveCw = delta < 0f;
                    }

                    var prePosXZ = ArenaCenterXZ + (RotateDirectionXZ(srcDir, JumpPrePosLeadAngleRad, effectiveCw) * PerimeterKiteRadiusYalms);
                    if (hasLinkedChaser && Vector2.Distance(prePosXZ, linkedChaserPosXZ) < ChaseRadius + (MoveDistance * 2f))
                        prePosXZ = ArenaCenterXZ + (RotateDirectionXZ(srcDir, JumpPrePosLeadAngleRad + JumpPrePosExtraLeadAngleRad, effectiveCw) * PerimeterKiteRadiusYalms);

                    var handoffSec = MathF.Max(world.NowSec + 0.5f, jmp.ObservedAtSec + JumpHandoffLeadSec);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = prePosXZ,
                        DeadbandYalms = 2.0f,
                        RadiusYalms = 2.0f,
                        TargetPartyMask = selfMask,
                        Weight = 5.0f,
                        StartSec = world.NowSec,
                        EndSec = handoffSec,
                        IsMandatory = true
                    });
                    if (handoffSec - world.NowSec <= 2.5f)
                    {
                        sink.SubmitSprintWindow(new SprintWindowSpec
                        {
                            WindowId = TetherNaughtHuntJump,
                            Priority = SprintPriority.MandatoryHard,
                            StartSec = MathF.Max(world.NowSec, handoffSec - 2.0f),
                            EndSec = handoffSec + 0.5f,
                            MinDistanceYalms = 18f,
                            ReasonCode = "ex75_naught_hunts_handoff"
                        });
                    }
                }
            }
        }
    }

    private sealed class Ex75EmptyShadowTowerComponent : EncounterComponent
    {
        private const uint AidEmptyShadow = 50013u;
        private const uint AidEmptyShadowDetonate = 50014u;
        private const uint AidVoidalTurbulenceCone = 50038u;
        private const uint IconVoidTurbulanceCone = 721u;
        private const float ConeHalfAngleRad = 30f * (MathF.PI / 180f);
        private const float TowerSoakCoreRadiusYalms = 5.5f;
        private const float HeadmarkerArrivalGraceSec = 0.25f;
        private const int MaxTowers = 8;

        private struct TowerEntry
        {
            public bool Active;
            public ulong CasterId;
            public Vector2 PosXZ;
            public float ObservedAtSec;
            public float StartSec;
            public float EndSec;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
        private readonly ulong[] _badSoakerIds = new ulong[8];
        private int _badSoakerCount;
        private int _waveTowerOctantMask;
        private float _waveFirstObservedSec;
        private float _coneStartSec;
        private float _coneEndSec;

        public Ex75EmptyShadowTowerComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _towers.Length);
            Array.Clear(_badSoakerIds, 0, _badSoakerIds.Length);
            _badSoakerCount = 0;
            _waveTowerOctantMask = 0;
            _waveFirstObservedSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidEmptyShadow);
            sink.RegisterOwnedActionId(AidEmptyShadowDetonate);
            sink.RegisterOwnedActionId(AidVoidalTurbulenceCone);
            sink.RegisterOwnedHeadmarkerId(IconVoidTurbulanceCone);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconVoidTurbulanceCone)
                return;
            if (_badSoakerCount == 0 && _waveFirstObservedSec <= 0f)
                _waveFirstObservedSec = nowSec;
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
            var endSec = nowSec + 7.0f;
            _coneEndSec = endSec;
            _coneStartSec = MathF.Max(nowSec, endSec - 0.35f);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEmptyShadow)
                return;
            if (_waveFirstObservedSec <= 0f)
                _waveFirstObservedSec = nowSec;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
            var startSec = MathF.Max(nowSec, endSec - 0.35f);
            _waveTowerOctantMask |= 1 << GetOctantIndex(pos, ArenaCenterXZ);
            for (var i = 0; i < MaxTowers; i++)
            {
                if (!_towers[i].Active)
                {
                    _towers[i] = new TowerEntry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        PosXZ = pos,
                        ObservedAtSec = nowSec,
                        StartSec = startSec,
                        EndSec = endSec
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

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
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
                _waveTowerOctantMask = 0;
                _waveFirstObservedSec = 0f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var anyTower = false;
            for (var i = 0; i < MaxTowers; i++)
            {
                if (!_towers[i].Active)
                    continue;
                if (world.NowSec > _towers[i].EndSec + 0.5f)
                    _towers[i].Active = false;
                else
                    anyTower = true;
            }
            if (_badSoakerCount > 0 && world.NowSec > _coneEndSec + 1.0f)
            {
                Array.Clear(_badSoakerIds, 0, _badSoakerCount);
                _badSoakerCount = 0;
            }
            if (!anyTower && _badSoakerCount == 0)
            {
                _waveTowerOctantMask = 0;
                _waveFirstObservedSec = 0f;
            }
        }

        private static int GetOctantIndex(Vector2 posXZ, Vector2 originXZ)
        {
            var cw = ClockwiseAngleFromNorth(posXZ, originXZ);
            return ((int)MathF.Floor(cw / (MathF.PI * 0.25f))) & 7;
        }

        private static Vector2 GetOctantDirection(int octantIndex)
        {
            // Octant centers: 0=NNE(22.5), 1=ENE(67.5), 2=ESE(112.5), 3=SSE(157.5),
            // 4=SSW(202.5), 5=WSW(247.5), 6=WNW(292.5), 7=NNW(337.5).
            var angle = ((octantIndex & 7) + 0.5f) * (MathF.PI * 0.25f);
            return RotateDirectionXZ(new Vector2(0f, -1f), angle, clockwise: true);
        }

        private static int CountSetBits(int mask)
        {
            var c = 0;
            while (mask != 0)
            {
                mask &= mask - 1;
                c++;
            }
            return c;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var badSoakers = PartyBitMask.Empty;
            var selfHasCone = false;
            var badSoakerDpsCount = 0;
            var badSoakerSupportCount = 0;
            for (var i = 0; i < _badSoakerCount; i++)
            {
                var id = _badSoakerIds[i];
                if (id == world.Player.EntityId)
                    selfHasCone = true;
                if (world.TryFindPartySlot(id, out var s))
                    badSoakers = badSoakers.With(s);
                if (world.TryFindActor(id, out var badActor))
                {
                    if (badActor.Role is JobRole.Tank or JobRole.Healer)
                        badSoakerSupportCount++;
                    else if (badActor.Role != JobRole.None)
                        badSoakerDpsCount++;
                }
            }

            var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenterXZ;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == OidLoomingShadow)
                {
                    origin = world.Actors[i].PosXZ;
                    break;
                }
            }

            Span<int> activeTowers = stackalloc int[MaxTowers];
            var activeTowerCount = 0;
            var resolveSec = 0f;
            var earliestObservedSec = float.MaxValue;
            var liveOctantMask = 0;
            for (var i = 0; i < MaxTowers; i++)
            {
                if (!_towers[i].Active)
                    continue;
                ref readonly var t = ref _towers[i];
                if (t.ObservedAtSec < earliestObservedSec)
                    earliestObservedSec = t.ObservedAtSec;
                if (resolveSec == 0f || t.EndSec < resolveSec)
                    resolveSec = t.EndSec;
                liveOctantMask |= 1 << GetOctantIndex(t.PosXZ, origin);
                activeTowers[activeTowerCount++] = i;
            }
            if (liveOctantMask != 0)
                _waveTowerOctantMask |= liveOctantMask;

            var coneEndSec = resolveSec > 0f ? MathF.Max(_coneEndSec, resolveSec + 0.35f) : _coneEndSec;
            var coneStartSec = MathF.Max(world.NowSec, coneEndSec - 0.35f);

            if (_badSoakerCount > 0)
            {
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
                        coneStartSec,
                        coneEndSec,
                        certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: m.EntityId,
                        id: AidVoidalTurbulenceCone + (uint)i,
                        dangerWeight: 2.0f,
                        actionId: AidVoidalTurbulenceCone));
                }
            }

            // Defer until all expected HM721 icons arrive (4 in 8-player party, scaled down for small test parties)
            // or the arrival grace expires so partial batches never lock a wrong initial tower assignment.
            var expectedBadSoakers = Math.Clamp(world.Party.Length / 2, 1, 4);
            var waitingForBadSoakerIcons = _badSoakerCount < expectedBadSoakers
                && earliestObservedSec < float.MaxValue
                && world.NowSec < earliestObservedSec + HeadmarkerArrivalGraceSec;

            var emptyShadowOpt = Module.ActiveStrategy.GetOption("p2.empty_shadow", "std_spread");
            var jpKbSpread = string.Equals(emptyShadowOpt, "jp_kb_spread", StringComparison.OrdinalIgnoreCase);

            // Ex75 P2 splits the 8 octants into West (LP1) and East (LP2), ordered North -> South:
            //   DPS:     West [N, S] = D1, D3 | East [N, S] = D2, D4
            //   Support: West [N, S] = MT, H1 | East [N, S] = ST, H2
            if (activeTowerCount > 0 && !waitingForBadSoakerIcons && !selfHasCone)
            {
                Span<int> westTowers = stackalloc int[MaxTowers];
                Span<int> eastTowers = stackalloc int[MaxTowers];
                var westCount = 0;
                var eastCount = 0;
                for (var i = 0; i < activeTowerCount; i++)
                {
                    var idx = activeTowers[i];
                    if (_towers[idx].PosXZ.X < origin.X)
                        westTowers[westCount++] = idx;
                    else
                        eastTowers[eastCount++] = idx;
                }

                // Sort each half North -> South (ascending Z coordinate).
                for (var i = 1; i < westCount; i++)
                {
                    var keyIdx = westTowers[i];
                    var keyZ = _towers[keyIdx].PosXZ.Y;
                    var j = i - 1;
                    while (j >= 0 && _towers[westTowers[j]].PosXZ.Y > keyZ)
                    {
                        westTowers[j + 1] = westTowers[j];
                        j--;
                    }
                    westTowers[j + 1] = keyIdx;
                }
                for (var i = 1; i < eastCount; i++)
                {
                    var keyIdx = eastTowers[i];
                    var keyZ = _towers[keyIdx].PosXZ.Y;
                    var j = i - 1;
                    while (j >= 0 && _towers[eastTowers[j]].PosXZ.Y > keyZ)
                    {
                        eastTowers[j + 1] = eastTowers[j];
                        j--;
                    }
                    eastTowers[j + 1] = keyIdx;
                }

                var dpsSoakTowers = badSoakerSupportCount > badSoakerDpsCount
                    || (badSoakerSupportCount == badSoakerDpsCount && world.Player.Role is not (JobRole.Tank or JobRole.Healer));
                var westNorthRole = dpsSoakTowers ? PartyPosition.D1 : PartyPosition.MT;
                var westSouthRole = dpsSoakTowers ? PartyPosition.D3 : PartyPosition.H1;
                var eastNorthRole = dpsSoakTowers ? PartyPosition.D2 : PartyPosition.ST;
                var eastSouthRole = dpsSoakTowers ? PartyPosition.D4 : PartyPosition.H2;
                var splitTwoByTwo = westCount == 2 && eastCount == 2;

                var slotCount = 0;
                var slots = default(SlotCandidateBuffer8);
                for (var i = 0; i < westCount && slotCount < 8; i++)
                {
                    ref readonly var t = ref _towers[westTowers[i]];
                    var pref = i == 0 ? westNorthRole : (i == 1 ? westSouthRole : PartyPosition.None);
                    slots[slotCount] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)slotCount,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = TowerSoakCoreRadiusYalms,
                        MinSoakers = 1,
                        MaxSoakers = 1,
                        IsVitalSlot = true,
                        ForbiddenPartyMask = badSoakers,
                        PreferredPosition = pref,
                        AllowedPositions = splitTwoByTwo ? Group1Mask : PartyPositionMask.All
                    };
                    slotCount++;
                }
                for (var i = 0; i < eastCount && slotCount < 8; i++)
                {
                    ref readonly var t = ref _towers[eastTowers[i]];
                    var pref = i == 0 ? eastNorthRole : (i == 1 ? eastSouthRole : PartyPosition.None);
                    slots[slotCount] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)slotCount,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = TowerSoakCoreRadiusYalms,
                        MinSoakers = 1,
                        MaxSoakers = 1,
                        IsVitalSlot = true,
                        ForbiddenPartyMask = badSoakers,
                        PreferredPosition = pref,
                        AllowedPositions = splitTwoByTwo ? Group2Mask : PartyPositionMask.All
                    };
                    slotCount++;
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidEmptyShadow,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)slotCount,
                    Slots = slots,
                    ResolveAtSec = resolveSec,
                    AllowedPartyMask = PartyBitMask.All8 & ~badSoakers,
                    IsSingleSoakerTowerSet = !splitTwoByTwo
                });
            }

            // Emit 4 empty-octant cone-bait slots for HM721 (50038) carriers, split West/East North -> South
            // so cones aim cleanly between towers and stay locked even after 50013 finishes ~450ms earlier.
            var towerOctantCount = CountSetBits(_waveTowerOctantMask);
            var waitingForTowersBeforeCone = selfHasCone
                && towerOctantCount < 4
                && _waveFirstObservedSec > 0f
                && world.NowSec < _waveFirstObservedSec + HeadmarkerArrivalGraceSec;

            if (selfHasCone && !waitingForBadSoakerIcons && !waitingForTowersBeforeCone && !world.Player.IsDead)
            {
                var dpsBaitCones = badSoakerDpsCount >= badSoakerSupportCount;
                var westNorthRole = dpsBaitCones ? PartyPosition.D1 : PartyPosition.MT;
                var westSouthRole = dpsBaitCones ? PartyPosition.D3 : PartyPosition.H1;
                var eastNorthRole = dpsBaitCones ? PartyPosition.D2 : PartyPosition.ST;
                var eastSouthRole = dpsBaitCones ? PartyPosition.D4 : PartyPosition.H2;
                var coneBaitRadiusYalms = jpKbSpread ? 12.5f : 14.0f;

                var coneSlots = default(SlotCandidateBuffer8);
                var coneSlotCount = 0;

                if (towerOctantCount == 4)
                {
                    // West octants ordered North -> South: 7=NNW, 6=WNW, 5=WSW, 4=SSW.
                    ReadOnlySpan<int> westOctantsNS = [7, 6, 5, 4];
                    var wPlaced = 0;
                    for (var i = 0; i < westOctantsNS.Length && wPlaced < 2; i++)
                    {
                        var oct = westOctantsNS[i];
                        if ((_waveTowerOctantMask & (1 << oct)) != 0)
                            continue;
                        var dir = GetOctantDirection(oct);
                        coneSlots[coneSlotCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)coneSlotCount,
                            AnchorXZ = origin + (dir * coneBaitRadiusYalms),
                            CoreRadiusYalms = 2.0f,
                            IsVitalSlot = true,
                            PreferredPosition = wPlaced == 0 ? westNorthRole : westSouthRole,
                            AllowedPositions = Group1Mask
                        };
                        coneSlotCount++;
                        wPlaced++;
                    }

                    // East octants ordered North -> South: 0=NNE, 1=ENE, 2=ESE, 3=SSE.
                    ReadOnlySpan<int> eastOctantsNS = [0, 1, 2, 3];
                    var ePlaced = 0;
                    for (var i = 0; i < eastOctantsNS.Length && ePlaced < 2; i++)
                    {
                        var oct = eastOctantsNS[i];
                        if ((_waveTowerOctantMask & (1 << oct)) != 0)
                            continue;
                        var dir = GetOctantDirection(oct);
                        coneSlots[coneSlotCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)coneSlotCount,
                            AnchorXZ = origin + (dir * coneBaitRadiusYalms),
                            CoreRadiusYalms = 2.0f,
                            IsVitalSlot = true,
                            PreferredPosition = ePlaced == 0 ? eastNorthRole : eastSouthRole,
                            AllowedPositions = Group2Mask
                        };
                        coneSlotCount++;
                        ePlaced++;
                    }
                }

                if (coneSlotCount < 4)
                {
                    coneSlotCount = 4;
                    const float Diag = 0.70710678f;
                    coneSlots[0] = new SlotCandidateSpec
                    {
                        SlotIndex = 0,
                        AnchorXZ = origin + (new Vector2(-Diag, -Diag) * coneBaitRadiusYalms),
                        CoreRadiusYalms = 2.0f,
                        IsVitalSlot = true,
                        PreferredPosition = westNorthRole,
                        AllowedPositions = Group1Mask
                    };
                    coneSlots[1] = new SlotCandidateSpec
                    {
                        SlotIndex = 1,
                        AnchorXZ = origin + (new Vector2(-Diag, Diag) * coneBaitRadiusYalms),
                        CoreRadiusYalms = 2.0f,
                        IsVitalSlot = true,
                        PreferredPosition = westSouthRole,
                        AllowedPositions = Group1Mask
                    };
                    coneSlots[2] = new SlotCandidateSpec
                    {
                        SlotIndex = 2,
                        AnchorXZ = origin + (new Vector2(Diag, -Diag) * coneBaitRadiusYalms),
                        CoreRadiusYalms = 2.0f,
                        IsVitalSlot = true,
                        PreferredPosition = eastNorthRole,
                        AllowedPositions = Group2Mask
                    };
                    coneSlots[3] = new SlotCandidateSpec
                    {
                        SlotIndex = 3,
                        AnchorXZ = origin + (new Vector2(Diag, Diag) * coneBaitRadiusYalms),
                        CoreRadiusYalms = 2.0f,
                        IsVitalSlot = true,
                        PreferredPosition = eastSouthRole,
                        AllowedPositions = Group2Mask
                    };
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidVoidalTurbulenceCone,
                    StageIndex = 1,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)coneSlotCount,
                    Slots = coneSlots,
                    ResolveAtSec = coneEndSec,
                    AllowedPartyMask = badSoakers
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
            var order = (uint)slot < 8u ? _playerOrder[slot] : -1;
            var pairedAddId = order >= 0 ? _addEntityIds[order] : 0UL;
            var hasAlivePaired = pairedAddId != 0UL
                && (!world.TryFindActor(pairedAddId, out var pairedActor)
                    || (!pairedActor.IsDead && pairedActor.CurrentHp > 1u));

            for (var i = 0; i < 8; i++)
            {
                var addId = _addEntityIds[i];
                if (addId == 0UL)
                    continue;
                if (order >= 0 && i == order)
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
        private const uint AidWeightOfNothingVisual = 50020u;
        private const uint AidWeightOfNothing = 50021u;
        private const uint IconWeightOfNothing = 471u;
        private const uint AidDemonEyeCastbar = 50022u;
        private const uint AidDemonEye = 50023u;
        private const uint TetherAdd1 = 284u;
        private const uint TetherAdd2 = 425u;
        private const float DemonEyeRangeYalms = 20f;
        private const float DemonEyePostCastGraceSec = 0.25f;
        private const int MaxEntries = 24;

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
            sink.RegisterOwnedActionId(AidWeightOfNothingVisual);
            sink.RegisterOwnedActionId(AidWeightOfNothing);
            sink.RegisterOwnedHeadmarkerId(IconWeightOfNothing);
            sink.RegisterOwnedActionId(AidDemonEyeCastbar);
            sink.RegisterOwnedActionId(AidDemonEye);
            sink.RegisterOwnedActionId(AidPlagueCurse);
            sink.RegisterOwnedActionId(AidShroudedHolyVisual);
            sink.RegisterOwnedActionId(AidLightlessWorldHit1);
            sink.RegisterOwnedActionId(AidLightlessWorldHit2);
            sink.RegisterOwnedActionId(AidAlmagestEnrage);
            sink.RegisterOwnedTetherId(TetherAdd1);
            sink.RegisterOwnedTetherId(TetherAdd2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            // Track real gaze AidDemonEye (50023) rather than AidDemonEyeCastbar (50022) which cancels ~1s early.
            if (cast.ActionId != AidLoomingEmptinessKillzone &&
                cast.ActionId != AidLoomingEmptinessKnockback &&
                cast.ActionId != AidNothingness &&
                cast.ActionId != AidWeightOfNothing &&
                cast.ActionId != AidDemonEye)
                return;

            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            var startSec = cast.ActionId == AidDemonEye || cast.ActionId == AidLoomingEmptinessKnockback
                ? nowSec
                : MathF.Max(nowSec, endSec - 0.35f);
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;

            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                {
                    _entries[i].TargetId = cast.TargetEntityId;
                    _entries[i].OriginXZ = origin;
                    _entries[i].FacingRad = cast.RotationRad;
                    _entries[i].StartSec = startSec;
                    _entries[i].EndSec = endSec;
                    return;
                }
            }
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
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        StartSec = startSec,
                        EndSec = endSec
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active || _entries[i].CasterId != caster.EntityId || _entries[i].ActionId != cast.ActionId)
                    continue;
                if (cast.ActionId == AidDemonEye)
                    _entries[i].EndSec = MathF.Min(_entries[i].EndSec, nowSec);
                else
                    _entries[i].Active = false;
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                    _entries[i].Active = false;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDemonEye)
                return;
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId && _entries[i].ActionId == AidDemonEye)
                    _entries[i].Active = false;
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == actor.EntityId)
                    _entries[i].Active = false;
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == actor.EntityId)
                    _entries[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    continue;
                if (_entries[i].ActionId == AidDemonEye && world.TryFindActor(_entries[i].CasterId, out var liveCaster))
                    _entries[i].OriginXZ = liveCaster.PosXZ;
                var grace = _entries[i].ActionId == AidDemonEye ? DemonEyePostCastGraceSec : 0.5f;
                if (world.NowSec > _entries[i].EndSec + grace)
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
                    {
                        var endSec = MathF.Max(world.NowSec + 0.1f, e.EndSec);
                        sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, 8f, MathF.Min(e.StartSec, endSec - 0.1f), endSec, id: e.ActionId + (uint)i, dangerWeight: 3f, actionId: e.ActionId));
                        break;
                    }
                    case AidLoomingEmptinessKnockback:
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Knockback,
                            ActionId = AidLoomingEmptinessKnockback,
                            SourceEntityId = e.CasterId,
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
                    {
                        var endSec = MathF.Max(world.NowSec + 0.1f, e.EndSec);
                        sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, 100f, 2f, MathF.Min(e.StartSec, endSec - 0.1f), endSec, id: e.ActionId + (uint)i, dangerWeight: 2f, actionId: e.ActionId));
                        break;
                    }
                    case AidWeightOfNothing:
                    {
                        var facing = world.TryFindActor(e.TargetId, out var tgt)
                            ? MechanicsMath.FacingBetween(e.OriginXZ, tgt.PosXZ)
                            : e.FacingRad;
                        var certainty = e.TargetId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic;
                        var endSec = MathF.Max(world.NowSec + 0.1f, e.EndSec);
                        sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, facing, 100f, 4f, MathF.Min(e.StartSec, endSec - 0.1f), endSec, certainty: certainty, ownerEntityId: e.TargetId, id: e.ActionId + (uint)i, dangerWeight: 2f, actionId: e.ActionId));
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.TankBuster,
                            TargetEntityId = e.TargetId,
                            ActionOrStatusId = AidWeightOfNothing,
                            TriggerAtSec = endSec,
                            Severity = 4,
                            HintCode = "weight_of_nothing",
                            TargetPartyMask = PartyBitMask.All8
                        });
                        break;
                    }
                    case AidDemonEye:
                        if (Vector2.DistanceSquared(world.Player.PosXZ, e.OriginXZ) <= DemonEyeRangeYalms * DemonEyeRangeYalms)
                        {
                            sink.SubmitKinematicsOverride(new KinematicsSpec
                            {
                                Kind = KinematicsKind.Gaze,
                                ActionId = AidDemonEye,
                                SourceEntityId = e.CasterId,
                                OriginXZ = e.OriginXZ,
                                DistanceYalms = DemonEyeRangeYalms,
                                StartSec = e.StartSec,
                                EndSec = e.EndSec,
                                TargetPartyMask = PartyBitMask.All8
                            });
                        }
                        break;
                }
            }
        }
    }
}
