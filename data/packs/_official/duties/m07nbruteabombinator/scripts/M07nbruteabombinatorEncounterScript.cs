using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M07nbruteabombinator;

/// <summary>
/// Encounter script for AAC Cruiserweight M3 Normal (m07nbruteabombinator, CFC 1023, Territory 1260).
/// Covers P1-to-P2 bridge transition on Neo Bombarian Special, Brutal Smash shared tankbuster,
/// wall-jump visual tether suppression, Electrogenetic Force headmarker alignment, Pulp Smash stack,
/// Abominable Blink bait, Slaminator tower, Quarry Swamp LoS, Explosion 3-bomb tracking,
/// Lashing Lariat wide rect, Glower Power rect, Brutish Swing donut/cone/sector kit, and interrupts.
/// </summary>
public sealed class M07nbruteabombinatorEncounterScript : EcsEncounterModule
{
    public const string Key = "m07nbruteabombinator";
    public const uint MapTerritoryId = 1260u;

    public static readonly Vector2 P1CenterXZ = new(100f, 100f);
    public static readonly Vector2 P2CenterXZ = new(100f, 5f);
    public static readonly Vector2 P3CenterXZ = new(100f, 5f);
    public const float P1HalfExtent = 20f;
    public const float P2HalfWidth = 12.5f;
    public const float P2HalfLength = 25f;
    public const float P3HalfExtent = 20f;
    public const float P3ElevationY = -200f;

    internal const ushort ModIdP2Arena = 10;
    internal const short ModPrioP2Arena = 20;
    internal const ushort ModIdNeoCutouts = 20;
    internal const short ModPrioNeoCutouts = 30;

    internal const uint OidBoss = 0x4781u; // 18305 Brute Abombinator (Normal)
    internal const uint OidBloomingAbomination = 0x4782u; // 18306 Blooming Abomination (Normal)

    // Verified from FFLogs ZKBjX28HTnQJbwhz#13 + a:8Dg1FkT3PGda4bNr#1 + Lumina CN.
    internal const uint AidBrutalImpact = 42264u;
    internal const uint AidBrutalImpactHit = 42265u;
    internal const uint AidBrutishSwingDonut = 42271u;
    internal const uint AidBrutalSmash1 = 42272u;
    internal const uint AidBrutalSmash2 = 42273u;
    internal const uint AidPulpSmash = 42278u;
    internal const uint AidQuarrySwamp = 42285u;
    internal const uint AidExplosion = 42286u;
    internal const uint AidNeoBombarianSpecial = 42287u;
    internal const uint AidGrapplingVine = 42288u;
    internal const uint AidBrutishSwingNorthCone = 42293u;
    internal const uint AidBrutishSwingNorthDonutSector = 42295u;
    internal const uint AidBrutishSwingWallConeLong = 42302u;
    internal const uint AidBrutishSwingWallDonutSectorLong = 42303u;
    internal const uint AidRevengeOfTheVines = 42307u;
    internal const uint AidRevengeOfTheVinesHit = 42552u;
    internal const uint AidElectrogeneticForce = 42311u;
    internal const uint AidPowerslam = 42312u;
    internal const uint AidBrutishSwingWallConeShort = 42317u;
    internal const uint AidBrutishSwingWallDonutSectorShort = 42319u;
    internal const uint AidLashingLariat1 = 42322u;
    internal const uint AidLashingLariat2 = 42324u;
    internal const uint AidSlaminator = 42328u;
    internal const uint AidAbominableBlink = 43154u;
    internal const uint AidWindingWildwinds = 43275u;
    internal const uint AidCrossingCrosswinds = 43276u;
    internal const uint AidGlowerPower = 43339u;

    internal const uint IconElectrogeneticForce = 108u; // 0x006C spread on 42311
    internal const uint IconPulpSmash = 161u;           // 0x00A1 party stack on 42278
    internal const uint IconAbominableBlink = 327u;     // 0x0147 tank bait flare on 43154
    internal const uint IconBrutalSmash = 600u;         // 0x0258 shared TB on 42272/42273

    internal const uint TetherWallJumpA = 326u; // 0x0146 NPC->Boss visual wall-jump tether
    internal const uint TetherWallJumpB = 339u; // 0x0153 NPC->Boss visual wall-jump tether

    private const float HalfPi = MathF.PI * 0.5f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;
    protected override bool AutoResetArenaBoundsOutOfCombat => false;

    public M07nbruteabombinatorEncounterScript()
        : base(ArenaBoundsSpec.Rect(P1CenterXZ, P1HalfExtent, P1HalfExtent))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(P1CenterXZ, P1HalfExtent, P1HalfExtent));
        b.Oid(OidBoss, 10, isBoss: true);

        // Clean standard-Omen AoEs (42270, 42279, 42280, 42282, 42283, 42309) are intentionally
        // left outside the three ownership buckets for AutoHazardSensor (avoids maxCasts caps).

        // Lashing Lariat: CastType=12, ER=70, XA=32 (halfWidth=16 > 15y sensor drop threshold).
        b.SimpleAoe(AidLashingLariat1, HazardShape.Rect, 70f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidLashingLariat2, HazardShape.Rect, 70f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Glower Power: CastType=12, ER=65, XA=14 (halfWidth=7), paired with Electrogenetic Force spread.
        b.SimpleAoe(AidGlowerPower, HazardShape.Rect, 65f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Interruptible add casts with exact donut inner radius / cross geometry.
        b.SimpleAoe(AidWindingWildwinds, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidCrossingCrosswinds, HazardShape.Cross, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: AidWindingWildwinds, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Interrupt, actionId: AidCrossingCrosswinds, statusId: 0u, severity: 4, hintCode: "interrupt");

        // Brutish Swing exact inner radius for center donut (9y from omen gl_sircle_6009at).
        b.SimpleAoe(AidBrutishSwingDonut, HazardShape.Donut, 60f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Brutish Swing wall-jump kit (symmetric cone + donut-sector pairs, including 42295 and 42302 mirrors).
        b.SimpleAoe(AidBrutishSwingNorthCone, HazardShape.Cone, 25f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidBrutishSwingNorthDonutSector, HazardShape.DonutSector, 88f, 22f, HalfPi, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidBrutishSwingWallConeLong, HazardShape.Cone, 25f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidBrutishSwingWallDonutSectorLong, HazardShape.DonutSector, 88f, 22f, HalfPi, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidBrutishSwingWallConeShort, HazardShape.Cone, 25f, HalfPi, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidBrutishSwingWallDonutSectorShort, HazardShape.DonutSector, 88f, 22f, HalfPi, AoeOriginSource.CastLocation, isCharge: false);

        // No-Omen ER=60 raidwides (42287 Neo Bombarian Special is handled by ArenaAndKnockbackComponent).
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBrutalImpact, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBrutalImpactHit, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRevengeOfTheVines, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRevengeOfTheVinesHit, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPowerslam, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
    {
        SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
        TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
        MechWorld.FlushDestroyQueue();
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    internal void ClearArenaModifierSynced(ushort modifierId)
    {
        ClearArenaModifier(modifierId);
        var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
        if (idx >= 0)
        {
            MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
            MechWorld.FlushDestroyQueue();
        }
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ArenaAndKnockbackComponent(this));
        ActivatePersistentComponent(new BrutalSmashComponent(this));
        ActivatePersistentComponent(new WallTetherSuppressorComponent(this));
        ActivatePersistentComponent(new LineOfSightAoeComponent(
            this,
            AidQuarrySwamp,
            60f,
            [OidBloomingAbomination],
            mode: LineOfSightMode.Radial,
            blockersImpassable: false,
            blockerFilter: LineOfSightBlockerFilter.PreferDeadOrUntargetable));
        ActivatePersistentComponent(new AbominableBlinkComponent(this));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconPulpSmash, AidPulpSmash, 6f, durationSec: 5.5f));
        ActivatePersistentComponent(new TowerComponent(this, AidSlaminator, defaultRadiusYalms: 8f, defaultMinSoakers: 8, defaultMaxSoakers: 8));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidElectrogeneticForce, 6f, suppressHeadmarkerId: IconElectrogeneticForce));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidExplosion, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 3));
    }

    /// <summary>
    /// Tracks Neo Bombarian Special (42287) immunity-ignoring knockback and transitions ArenaBounds
    /// from P1 (100,100 20x20) through combined Neo cutouts (P1 U P2) to the P2 north bridge (100,5 12.5x25),
    /// and down to the P3 underground arena (100,5 20x20 at Y=-200) on Powerslam / MapEffect 0x01/0x04.
    /// </summary>
    private sealed class ArenaAndKnockbackComponent(EncounterModule module) : EncounterComponent(module)
    {
        private enum ArenaPhase : byte
        {
            P1 = 0,
            P2 = 1,
            P3 = 2
        }

        private bool _kbActive;
        private bool _pendingP2Transition;
        private bool _neoCutoutsActive;
        private ArenaPhase _phase;
        private Vector2 _kbOriginXZ;
        private float _kbStartSec;
        private float _kbEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _kbActive = false;
            _pendingP2Transition = false;
            _neoCutoutsActive = false;
            _phase = ArenaPhase.P1;
            _kbOriginXZ = P1CenterXZ;
            _kbStartSec = 0f;
            _kbEndSec = 0f;
            if (Module is M07nbruteabombinatorEncounterScript script)
            {
                script.ClearArenaModifierSynced(ModIdNeoCutouts);
                script.ClearArenaModifierSynced(ModIdP2Arena);
            }
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidNeoBombarianSpecial);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State != 0x00020001u)
                return;

            if (mapEffect.Index == 0x00 && _phase == ArenaPhase.P1)
            {
                _kbActive = false;
                if (!_pendingP2Transition)
                    EnterP2();
            }
            else if (mapEffect.Index is 0x01 or 0x04 && _phase == ArenaPhase.P2)
            {
                EnterP3();
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidNeoBombarianSpecial)
            {
                _kbActive = true;
                _pendingP2Transition = false;
                _kbOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _kbStartSec = nowSec;
                _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;

                // Outer rect covers X=[80,120], Z=[-20,120]: cut out P2 flanks and the Z=[30,80] chasm.
                Span<ArenaCutout> cutouts = stackalloc ArenaCutout[3];
                cutouts[0] = ArenaCutout.Rect(new Vector2(83.75f, 5f), 3.75f, 25f);
                cutouts[1] = ArenaCutout.Rect(new Vector2(116.25f, 5f), 3.75f, 25f);
                cutouts[2] = ArenaCutout.Rect(new Vector2(100f, 55f), 20f, 25f);
                if (Module is M07nbruteabombinatorEncounterScript neoScript)
                {
                    var neoBounds = ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 50f), 20f, 70f, cutouts);
                    neoScript.SetArenaModifierSynced(ModIdNeoCutouts, ModPrioNeoCutouts, ArenaModifierOp.ReplaceOuter, in neoBounds);
                    _neoCutoutsActive = true;
                }
                return;
            }

            if (_phase == ArenaPhase.P1 && IsP2OnlyAction(cast.ActionId))
                EnterP2();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidNeoBombarianSpecial)
            {
                _kbActive = false;
                _pendingP2Transition = true;
                return;
            }

            if (cast.ActionId == AidPowerslam && _phase == ArenaPhase.P2)
            {
                EnterP3();
                return;
            }

            if (_phase == ArenaPhase.P1 && IsP2OnlyAction(cast.ActionId))
                EnterP2();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidNeoBombarianSpecial)
            {
                _kbActive = false;
                _pendingP2Transition = true;
                return;
            }

            if (cast.ActionId == AidPowerslam && _phase == ArenaPhase.P2)
                EnterP3();
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidNeoBombarianSpecial)
            {
                _kbActive = false;
                _pendingP2Transition = false;
                _neoCutoutsActive = false;
                if (Module is M07nbruteabombinatorEncounterScript neoScript)
                    neoScript.ClearArenaModifierSynced(ModIdNeoCutouts);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!world.Player.InCombat || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead))
            {
                _kbActive = false;
                _pendingP2Transition = false;
                if (_neoCutoutsActive)
                {
                    _neoCutoutsActive = false;
                    if (Module is M07nbruteabombinatorEncounterScript script)
                        script.ClearArenaModifierSynced(ModIdNeoCutouts);
                }

                // Keep P3 bounds when standing on the underground P3 floor after clear to prevent P1/P3 flicker.
                if (world.Player.PositionYalms.Y < -50f)
                {
                    if (_phase != ArenaPhase.P3)
                        EnterP3();
                }
                else if (_phase != ArenaPhase.P1)
                {
                    Reset();
                }
                return;
            }

            if (_phase == ArenaPhase.P3 && world.Player.PositionYalms.Y > -50f && world.Player.PosXZ.Y > 60f)
            {
                Reset();
                return;
            }

            if (_phase != ArenaPhase.P3 && world.Player.PositionYalms.Y < -50f)
            {
                EnterP3();
                return;
            }

            if (_pendingP2Transition && _phase == ArenaPhase.P1
                && (world.Player.PosXZ.Y <= 35f || world.NowSec >= _kbEndSec + 4.5f))
            {
                EnterP2();
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_phase == ArenaPhase.P2)
            {
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 1,
                    Bounds = ArenaBoundsSpec.Rect(P2CenterXZ, P2HalfWidth, P2HalfLength),
                    ElevationY = 0f,
                    IsWalkableNow = true
                });
            }
            else if (_phase == ArenaPhase.P3)
            {
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 2,
                    Bounds = ArenaBoundsSpec.Rect(P3CenterXZ, P3HalfExtent, P3HalfExtent),
                    ElevationY = P3ElevationY,
                    IsWalkableNow = true
                });
            }

            if (!_kbActive)
                return;

            if (world.NowSec > _kbEndSec + 1.5f)
            {
                _kbActive = false;
                return;
            }

            sink.SubmitPlatformIsland(new PlatformIslandSpec
            {
                IslandId = 0,
                Bounds = ArenaBoundsSpec.Rect(P1CenterXZ, P1HalfExtent, P1HalfExtent),
                ElevationY = 0f,
                IsWalkableNow = true
            });
            sink.SubmitPlatformIsland(new PlatformIslandSpec
            {
                IslandId = 1,
                Bounds = ArenaBoundsSpec.Rect(P2CenterXZ, P2HalfWidth, P2HalfLength),
                ElevationY = 0f,
                IsWalkableNow = true
            });

            var origin = world.HasPrimaryBoss && world.PrimaryBoss.IsAlive ? world.PrimaryBoss.PosXZ : _kbOriginXZ;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = origin,
                DistanceYalms = 58f,
                StartSec = _kbStartSec,
                EndSec = _kbEndSec,
                IsRadial = true,
                ImmuneCanNegate = false,
                TargetPartyMask = PartyBitMask.All8
            });
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                ActionOrStatusId = AidNeoBombarianSpecial,
                TriggerAtSec = _kbEndSec,
                Severity = 4,
                HintCode = "neo_bombarian_kb",
                TargetPartyMask = PartyBitMask.All8
            });
        }

        private void EnterP2()
        {
            _phase = ArenaPhase.P2;
            _pendingP2Transition = false;
            _neoCutoutsActive = false;
            if (Module is M07nbruteabombinatorEncounterScript script)
            {
                script.ClearArenaModifierSynced(ModIdNeoCutouts);
                var p2Bounds = ArenaBoundsSpec.Rect(P2CenterXZ, P2HalfWidth, P2HalfLength);
                script.SetArenaModifierSynced(ModIdP2Arena, ModPrioP2Arena, ArenaModifierOp.ReplaceOuter, in p2Bounds);
            }
        }

        private void EnterP3()
        {
            _phase = ArenaPhase.P3;
            _kbActive = false;
            _pendingP2Transition = false;
            _neoCutoutsActive = false;
            if (Module is M07nbruteabombinatorEncounterScript script)
            {
                script.ClearArenaModifierSynced(ModIdNeoCutouts);
                var p3Bounds = ArenaBoundsSpec.Rect(P3CenterXZ, P3HalfExtent, P3HalfExtent);
                script.SetArenaModifierSynced(ModIdP2Arena, ModPrioP2Arena, ArenaModifierOp.ReplaceOuter, in p3Bounds);
            }
        }

        private static bool IsP2OnlyAction(uint actionId) => actionId is
            AidGrapplingVine
            or AidBrutishSwingNorthCone
            or AidBrutishSwingNorthDonutSector
            or AidBrutishSwingWallConeLong
            or AidBrutishSwingWallDonutSectorLong
            or AidBrutishSwingWallConeShort
            or AidBrutishSwingWallDonutSectorShort
            or AidLashingLariat1
            or AidLashingLariat2
            or AidSlaminator
            or AidAbominableBlink
            or AidGlowerPower;
    }

    /// <summary>
    /// Shared tankbuster for Brutal Smash (headmarker 600 resolving as 42272 or 42273, 6y radius, ~5.9s lead).
    /// Non-tanks avoid the delayed snapshot circle; off-tank stacks with the marked main tank.
    /// </summary>
    private sealed class BrutalSmashComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float RadiusYalms = 6f;
        private const float DefaultDurationSec = 6.2f;
        private const float SnapshotWindowSec = 0.35f;

        private bool _active;
        private ulong _sourceId;
        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _targetId = 0UL;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconBrutalSmash);
            sink.RegisterOwnedActionId(AidBrutalSmash1);
            sink.RegisterOwnedActionId(AidBrutalSmash2);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconBrutalSmash || targetEntityId == 0UL)
                return;

            _active = true;
            _sourceId = actor.EntityId == targetEntityId || !actor.IsHostile ? 0UL : actor.EntityId;
            _targetId = targetEntityId;
            _startSec = nowSec;
            _endSec = nowSec + DefaultDurationSec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_active && (cast.ActionId == AidBrutalSmash1 || cast.ActionId == AidBrutalSmash2))
                _active = false;
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (_active && actor.EntityId == _targetId)
                _active = false;
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (_active && actor.EntityId == _targetId)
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

            if (_sourceId == 0UL && world.HasPrimaryBoss && world.PrimaryBoss.IsAlive && world.PrimaryBoss.EntityId != _targetId)
                _sourceId = world.PrimaryBoss.EntityId;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL || !world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            var tbMask = world.TryFindPartySlot(_targetId, out var tbSlot) ? PartyBitMask.FromSlot(tbSlot) : PartyBitMask.Empty;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                SourceEntityId = _sourceId,
                TargetEntityId = _targetId,
                TargetPartyMask = tbMask,
                ActionOrStatusId = AidBrutalSmash2,
                TriggerAtSec = _endSec,
                Severity = 5,
                HintCode = "brutal_smash_shared_tb"
            });

            if (world.Player.Role == JobRole.Tank)
            {
                if (world.Player.EntityId != _targetId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = target.PosXZ,
                        RadiusYalms = MathF.Max(1f, RadiusYalms * 0.8f),
                        TargetEntityId = _targetId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }
            else
            {
                var startSec = MathF.Max(world.NowSec, _endSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ,
                    RadiusYalms,
                    startSec,
                    _endSec,
                    HazardCertainty.DeterministicStatic,
                    _targetId,
                    AidBrutalSmash2,
                    dangerWeight: 4f,
                    actionId: AidBrutalSmash2));
            }
        }
    }

    /// <summary>
    /// Tracks Abominable Blink flare bait (headmarker 327 resolving as 43154 from a helper actor,
    /// ~6.38s lead, 24y radius). Clears on EventCast(43154) regardless of whether the caster is the
    /// primary boss or an anonymous helper actor (avoids BaitAwayComponent source-id mismatch).
    /// </summary>
    private sealed class AbominableBlinkComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float RadiusYalms = 24f;
        private const float DefaultDurationSec = 6.5f;
        private const float SnapshotWindowSec = 0.35f;

        private bool _active;
        private ulong _targetId;
        private float _endSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconAbominableBlink);
            sink.RegisterOwnedActionId(AidAbominableBlink);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconAbominableBlink || targetEntityId == 0UL)
                return;

            _active = true;
            _targetId = targetEntityId;
            _endSec = nowSec + DefaultDurationSec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_active && cast.ActionId == AidAbominableBlink)
                _active = false;
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (_active && actor.EntityId == _targetId)
                _active = false;
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (_active && actor.EntityId == _targetId)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.15f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL || !world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            if (world.Player.EntityId == _targetId)
                return;

            var startSec = MathF.Max(world.NowSec, _endSec - SnapshotWindowSec);
            sink.SubmitHazard(HazardSpec.Circle(
                target.PosXZ,
                RadiusYalms,
                startSec,
                _endSec,
                HazardCertainty.AllyOwnedDynamic,
                _targetId,
                AidAbominableBlink,
                dangerWeight: 1f,
                actionId: AidAbominableBlink));
        }
    }

    /// <summary>
    /// Claims FFLogs-verified NPC-to-Boss visual wall-jump tethers (326, 339) so AutoHazardSensor
    /// does not materialize fake 2y capsule walls across the arena.
    /// </summary>
    private sealed class WallTetherSuppressorComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset() { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherWallJumpA);
            sink.RegisterOwnedTetherId(TetherWallJumpB);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink) { }
    }
}
