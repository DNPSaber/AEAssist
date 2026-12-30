using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A8nbrutejustice;

/// <summary>
/// Encounter script for Alexander - The Burden of the Son (A8N, Territory 523 / CFC 139).
/// Unified EcsEncounterModule because Onslaughter, Brawler, Swindler, and helper re-engage
/// concurrently during Brute Justice P3. Verified against FFLogs v2 Zone 9 enc 25 (diff 100)
/// and CN Lumina geometry. Strictly isolated from A8S (Savage) and TEA (Ultimate).
/// </summary>
public sealed class A8nbrutejusticeEncounterScript : EcsEncounterModule
{
    public const string Key = "a8nbrutejustice";
    public const uint MapTerritoryId = 523u;

    // Verified playable square inside planmap.lgb LVD_maprange_01 Box (0,0) hw=25, hl=25
    // and enclosing all 35,466 FFLogs coordinate samples X=[-23.51, 23.27], Z=[-23.51, 23.48].
    public static readonly Vector2 ArenaCenterXZ = Vector2.Zero;
    public const float ArenaHalfExtent = 23.5f;

    // Verified A8N NPC DataIds (FFLogs Zone 9 enc 25)
    public const uint OidOnslaughter = 0x15D4u;    // 5588
    public const uint OidBlaster = 0x15D8u;        // 5592
    public const uint OidBlasterMirage = 0x15D9u;  // 5593
    public const uint OidVortexer = 0x15DAu;       // 5594
    public const uint OidSwindler = 0x15DBu;       // 5595
    public const uint OidBrawler = 0x15DCu;        // 5596
    public const uint OidBruteJustice = 0x15DDu;   // 5597
    public const uint OidSteamMine = 0x15DEu;      // 5598
    public const uint OidHelper = 0x15DFu;         // 5599

    // Verified A8N Voidzone EObj DataIds
    public const uint OidIcePuddle = 2004365u;
    public const uint OidEarthPuddle = 2004364u;

    // Verified A8N ActionIds (FFLogs Zone 9 enc 25 + Lumina)
    public const uint AidDiscoid = 5679u;          // 0x162F 3.0s CT=1 ER=0
    public const uint AidPrep = 5682u;             // 0x1632 3.0s CT=1 ER=0
    public const uint AidProxShell = 5686u;        // 0x1636 3.0s CT=5 ER=80 Omen=27
    public const uint AidAttachment = 5692u;       // 0x163C instant CT=1 ER=0
    public const uint AidMissileLaunch = 5712u;    // 0x1650 instant CT=1 ER=0
    public const uint AidMissileSalvo = 5736u;     // 0x1668 instant CT=1 ER=0
    public const uint AidGunshot = 5934u;          // 0x172E auto-attack
    public const uint AidSteamMissile = 5935u;     // 0x172F instant Circle ER=3 target
    public const uint AidPerpetualRay = 5936u;     // 0x1730 4.0s TankBuster
    public const uint AidSeedOfTheSky = 5937u;     // 0x1731 3.0s Circle ER=5 Omen=1
    public const uint AidMegaBeamOnslaughter = 5938u; // 0x1732 4.0s Rect ER=70 XA=6 Omen=0
    public const uint AidMegatonShock = 5942u;     // 0x1736 instant raid pulse
    public const uint AidBruteForceBlaster = 5944u; // 0x1738 instant tank hit
    public const uint AidMindBlast = 5945u;        // 0x1739 instant raid pulse
    public const uint AidMagickedMarkBrawler = 5947u; // 0x173B instant tank hit
    public const uint AidSingleBuster = 5948u;     // 0x173C instant Rect ER=70 XA=8
    public const uint AidDoubleBuster = 5949u;     // 0x173D instant Rect ER=70 XA=16
    public const uint AidMagickedMarkSwindler = 5951u; // 0x173F instant tank hit
    public const uint AidHeightArithmetic = 5952u; // 0x1740 5.0s raid check (HM 37)
    public const uint AidHeightError = 5953u;      // 0x1741 instant penalty
    public const uint AidBruteForceVortexer = 5956u; // 0x1744 instant tank hit
    public const uint AidEarthMissile = 5957u;     // 0x1745 3.0s Circle ER=5 Omen=1
    public const uint AidIceMissile = 5958u;       // 0x1746 instant Circle ER=6 (HM 67 resolve)
    public const uint AidSuperCyclone = 5959u;     // 0x1747 3.0s radial knockback (Vortexer)
    public const uint AidMirageSystem = 5960u;     // 0x1748 instant Circle ER=5 (HM 8 resolve)
    public const uint AidSuperCharge = 5961u;      // 0x1749 5.0s Rect ER=70 XA=5 Omen=0
    public const uint AidDropMines = 5962u;        // 0x174A 3.0s Circle ER=5 Omen=1
    public const uint AidMineExplosion = 5963u;    // 0x174B instant mine burst
    public const uint AidFlarethrower = 5965u;     // 0x174D instant Cone ER=31 Omen=0
    public const uint AidDoubleRocketPunch = 5966u; // 0x174E 4.0s shared TB ER=3
    public const uint AidMegaBeamJustice = 5967u;  // 0x174F 4.0s Rect ER=70 XA=6 Omen=0
    public const uint AidSuperJump = 5968u;        // 0x1750 4.0s Circle ER=10 target
    public const uint AidApocalypticRayCast = 5969u; // 0x1751 3.0s cast shell
    public const uint AidApocalypticRayHit = 5970u; // 0x1752 5x Cone ER=25 pulses
    public const uint AidSmallMissile = 5971u;     // 0x1753 instant raid pulse
    public const uint AidBigMissileCast = 5972u;   // 0x1754 3.0s Circle ER=6 Omen=1
    public const uint AidBigMissileStack = 5973u;  // 0x1755 instant stack (HM 62 resolve)
    public const uint AidJKick = 5974u;            // 0x1756 instant raidwide
    public const uint AidJusticeCombine = 5976u;   // 0x1758 instant transition raidwide

    // Verified A8N Headmarker IDs (FFLogs Zone 9 enc 25)
    public const uint IconMirage = 8u;             // 0x0008 -> 5960 at +5.1s
    public const uint IconHeight = 37u;            // 0x0025 -> Height check marker (suppress generic 5y spread)
    public const uint IconBigMissile = 62u;        // 0x003E -> 5973 at +5.1..5.6s
    public const uint IconEarthIce = 67u;          // 0x0043 -> 5958 at +5.1..5.2s

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A8nbrutejusticeEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent));
        b.Oid(OidOnslaughter, 10, isBoss: true);
        b.Oid(OidBlaster, 8, isBoss: true);
        b.Oid(OidBlasterMirage, 5, isBoss: false);
        b.Oid(OidVortexer, 8, isBoss: true);
        b.Oid(OidSwindler, 8, isBoss: true);
        b.Oid(OidBrawler, 8, isBoss: true);
        b.Oid(OidBruteJustice, 10, isBoss: true);
        b.Oid(OidHelper, 1, isBoss: false);

        // Cast-based combat hints (automatically owned by CombatHintsComponent)
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidPerpetualRay, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSuperCyclone, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHeightArithmetic, statusId: 0u, severity: 3, hintCode: "height_arithmetic");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent durations (fixes 4.0s blueprint defaults -> exact Lumina/FFLogs casts)
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSeedOfTheSky, HazardShape.Circle, 5f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidMegaBeamOnslaughter, HazardShape.Rect, 76.4f, 3f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidEarthMissile, HazardShape.Circle, 5f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSuperCharge, HazardShape.Rect, 72.3f, 2.5f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidDropMines, HazardShape.Circle, 5f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidMegaBeamJustice, HazardShape.Rect, 76.4f, 3f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidBigMissileCast, HazardShape.Circle, 6f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSuperJump, HazardShape.Circle, 10f,
            originSource: AoeOriginSource.TargetActor, defaultDurationSec: 4.0f, followSourceActor: true));

        // Voidzones & steam mines
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: OidIcePuddle, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: OidEarthPuddle, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: OidSteamMine, dropActionId: 0u));

        // Verified headmarker spreads & stack
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconMirage, 5f, durationSec: 5.1f, clearActionId: AidMirageSystem));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconEarthIce, 6f, durationSec: 5.2f, clearActionId: AidIceMissile));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconBigMissile, AidBigMissileStack, 6f, durationSec: 5.6f));

        // Vortexer radial knockback (correctly active across gauntlet & combined phases)
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidSuperCyclone, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));

        // Untelegraphed tank target circle / boss frontal cleave / shared tankbuster
        ActivatePersistentComponent(new CleaveComponent(
            this, AidSteamMissile, HazardShape.Circle, 3f, 0f,
            activeOnlyDuringCast: false, enemyOids: [OidOnslaughter], originAtTarget: true));
        ActivatePersistentComponent(new CleaveComponent(
            this, AidFlarethrower, HazardShape.Cone, 36.4f, 0.785f,
            activeOnlyDuringCast: false, enemyOids: [OidBruteJustice], originAtTarget: false));
        ActivatePersistentComponent(new SharedTankbusterComponent(
            this, 3f, actionId: AidDoubleRocketPunch, iconId: 0u, defaultDurationSec: 4.0f));

        // Brute Justice Apocalyptic Ray (5969 3.0s cast -> 5x 5970 cone pulses)
        ActivatePersistentComponent(new ApocalypticRayComponent(this));

        // Verified non-hazard shells, unavoidable pulses, and HM 37 suppression
        ActivatePersistentComponent(new A8nOwnershipComponent(this));
    }

    /// <summary>
    /// Tracks Brute Justice Apocalyptic Ray (5969 cast -> 5x 5970 25y+hitbox cone pulses).
    /// </summary>
    private sealed class ApocalypticRayComponent : EncounterComponent
    {
        private const float CastDurationSec = 3.0f;
        private const float PulseWindowSec = 5.5f;
        private const float ConeRangeYalms = 28.5f; // ER=25 + ~3.5 hitbox
        private const float ConeHalfAngleRad = 0.785f;
        private const int ExpectedPulses = 5;

        private bool _active;
        private ulong _bossId;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _startSec;
        private float _endSec;
        private int _pulsesSeen;

        public ApocalypticRayComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _bossId = 0UL;
            _originXZ = Vector2.Zero;
            _facingRad = 0f;
            _startSec = 0f;
            _endSec = 0f;
            _pulsesSeen = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidApocalypticRayCast);
            sink.RegisterOwnedActionId(AidApocalypticRayHit);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidApocalypticRayCast)
                return;

            _active = true;
            _bossId = caster.EntityId;
            _originXZ = caster.PosXZ;
            _facingRad = cast.RotationRad;
            _startSec = nowSec;
            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + CastDurationSec;
            _endSec = castEnd + PulseWindowSec;
            _pulsesSeen = 0;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active || cast.ActionId != AidApocalypticRayHit)
                return;

            _pulsesSeen++;
            if (_pulsesSeen >= ExpectedPulses)
                Reset();
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (_active && actor.EntityId == _bossId)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;

            if (world.NowSec > _endSec + 0.5f)
            {
                Reset();
                return;
            }

            if (_bossId != 0UL && world.TryFindActor(_bossId, out var boss) && !boss.IsDead)
            {
                _originXZ = boss.PosXZ;
                if (boss.IsCasting && boss.CastActionId == AidApocalypticRayCast)
                    _facingRad = boss.CastRotationRad;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var hz = HazardSpec.Cone(
                _originXZ, _facingRad, ConeRangeYalms, ConeHalfAngleRad,
                _startSec, _endSec,
                ownerEntityId: _bossId,
                id: AidApocalypticRayHit,
                dangerWeight: 2f,
                actionId: AidApocalypticRayHit);
            sink.SubmitHazard(in hz);
        }
    }

    /// <summary>
    /// Registers verified A8N non-hazard shells, unavoidable pulses, and HM 37 (Height check)
    /// to prevent generic AutoHazardSensor spam during Height arithmetic.
    /// </summary>
    private sealed class A8nOwnershipComponent : EncounterComponent
    {
        public A8nOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconHeight);

            sink.RegisterOwnedActionId(AidDiscoid);
            sink.RegisterOwnedActionId(AidPrep);
            sink.RegisterOwnedActionId(AidProxShell);
            sink.RegisterOwnedActionId(AidAttachment);
            sink.RegisterOwnedActionId(AidMissileLaunch);
            sink.RegisterOwnedActionId(AidMissileSalvo);
            sink.RegisterOwnedActionId(AidGunshot);
            sink.RegisterOwnedActionId(AidMegatonShock);
            sink.RegisterOwnedActionId(AidBruteForceBlaster);
            sink.RegisterOwnedActionId(AidMindBlast);
            sink.RegisterOwnedActionId(AidMagickedMarkBrawler);
            sink.RegisterOwnedActionId(AidSingleBuster);
            sink.RegisterOwnedActionId(AidDoubleBuster);
            sink.RegisterOwnedActionId(AidMagickedMarkSwindler);
            sink.RegisterOwnedActionId(AidHeightError);
            sink.RegisterOwnedActionId(AidBruteForceVortexer);
            sink.RegisterOwnedActionId(AidMineExplosion);
            sink.RegisterOwnedActionId(AidSmallMissile);
            sink.RegisterOwnedActionId(AidJKick);
            sink.RegisterOwnedActionId(AidJusticeCombine);
        }
    }
}
