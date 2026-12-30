using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E04titan;

/// <summary>
/// Verified encounter script for Eden's Gate: Sepulture Normal ('e04titan', T852 / CFC 689).
/// Built from local Lumina geometry, planmap.lgb, and 3 independent FFLogs v2 normal kill logs (diff=100).
/// Strictly isolated from E4S savage-only IDs (16645-16700, 16702-16704, 16706-16707, 16821, 17383-17386).
/// </summary>
public sealed class E04titanEncounterScript : EcsEncounterModule
{
    public const string Key = "e04titan";
    public const uint MapTerritoryId = 852u;

    // Verified E4N OIDs (3/3 FFLogs pulls: CtphdzxQ6Dr2cATW#37, jzfKLVF1J6HvwaDk#4, MWYz46xVvXdf7KNa#1).
    public const uint OidBoss = 0x298Cu;           // 10636 Titan
    public const uint OidBombBoulder = 0x298Du;    // 10637 Bomb Boulder
    public const uint OidMassiveBoulder = 0x298Eu; // 10638 Massive Boulder (LoS blocker for Seismic Wave)

    // Verified E4N AoE actions with exact Lumina durations (fixing prior 4.0s default truncation/inflation).
    public const uint AidWeightOfTheLand = 16619u;   // 3.0s, Rect 10x10 (hw=5), Omen 249
    public const uint AidBombExplosion = 16621u;     // 6.0s, Circle 10, Omen 0
    public const uint AidEvilEarth = 16623u;         // 5.0s, Rect 10x10 (hw=5), Omen 245
    public const uint AidAftershockFast = 16624u;    // 3.0s, Rect 10x10 (hw=5), Omen 31
    public const uint AidCrumblingDown = 16626u;     // 5.0s, Circle 20 (proximity Omen 27)
    public const uint AidSeismicWave = 16627u;       // 4.0s, LoS behind Massive Boulder (ER=100, Omen 0)
    public const uint AidMegaBombExplosion = 16629u; // 6.0s, Circle 22, Omen 0
    public const uint AidGeocrush = 16630u;          // 4.0s, radial knockback 20y (Omen 203)
    public const uint AidVoiceOfTheLand = 16631u;    // 4.0s, raidwide (ER=100)
    public const uint AidStonecrusher = 16633u;      // 5.0s, tankbuster Circle 5y (Omen 0)
    public const uint AidMegalithLandslideA = 16635u; // 3.0s, Rect 42x22 (hw=11), Omen 0
    public const uint AidMegalithLandslideB = 16636u; // 3.0s, Rect 42x22 (hw=11), Omen 0
    public const uint AidLandslideCross = 16638u;    // 5.0s, Cross 32x20 (hw=10), Omen 188
    public const uint AidLeftwardLandslide = 16639u; // 3.0s, Rect 21x77 (hw=38.5), Omen 249
    public const uint AidRightwardLandslide = 16640u; // 3.0s, Rect 21x77 (hw=38.5), Omen 249
    public const uint AidFaultZoneCharge = 16642u;   // 3.0s, charge Rect 20x10 (hw=5), Omen 0
    public const uint AidFaultZoneWide = 16643u;     // 3.0s, paired wide helper (42x52, owned non-blocking)
    public const uint AidMagnitude5 = 16644u;        // 6.0s, Donut 40/5, Omen 211
    public const uint AidAftershockSlow = 16820u;    // 5.0s, Rect 10x10 (hw=5), Omen 249
    public const uint AidEarthenFury = 17382u;       // 7.5s, raidwide (ER=100)

    // Verified E4N Tether (3/3 FFLogs pulls: Boss -> Bomb Boulder).
    public const uint TetherBombLink = 12u;          // 0x000C NPC(10636)->NPC(10637)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E04titanEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Rect 40x40 (hw=20, hl=20) verified by planmap.lgb LVD_maprange_01 + 4x 10x10 LVD_C_Gimmick quadrants
        // and FFLogs jzfKLVF1J6HvwaDk#4 player cast envelope (n=1861): X=[81.28,118.43], Z=[81.47,118.49].
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f, 0f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidBombBoulder, 4, isBoss: false);
        b.Oid(OidMassiveBoulder, 4, isBoss: false);

        // Explicit Lumina durations on all SimpleAoe rules (avoids 4.0s default truncation/inflation).
        b.SimpleAoe(AidWeightOfTheLand, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidBombExplosion, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidEvilEarth, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidAftershockFast, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidCrumblingDown, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidMegaBombExplosion, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidMegalithLandslideA, HazardShape.Rect, 42f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidMegalithLandslideB, HazardShape.Rect, 42f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidLandslideCross, HazardShape.Cross, 32f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidLeftwardLandslide, HazardShape.Rect, 21f, 38.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidRightwardLandslide, HazardShape.Rect, 21f, 38.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidFaultZoneCharge, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidMagnitude5, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidAftershockSlow, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);

        // Combat hints (Raidwide + TankBuster).
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEarthenFury, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVoiceOfTheLand, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidStonecrusher, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Geocrush radial knockback (4.0s, 20y).
        ActivatePersistentComponent(new KnockbackComponent(this, AidGeocrush, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));

        // Stonecrusher tankbuster (5.0s, Circle 5y; fixed isTankBuster: false -> true).
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 5f, 0f,
            actionId: AidStonecrusher, iconId: 0u, tetherId: 0u,
            isTankBuster: true, defaultDurationSec: 5.0f));

        // Seismic Wave LoS shelter behind surviving Massive Boulder (0x298E, 4.0s).
        // Exact shattered-boulder AnimState/EventState filter awaits live combat-log-v1 confirmation.
        ActivatePersistentComponent(new LineOfSightAoeComponent(
            this, AidSeismicWave, 100f, [OidMassiveBoulder],
            mode: LineOfSightMode.Radial, defaultDurationSec: 4.0f, dangerWeight: 6f));

        // Verified non-hazard cast shells, instant helper resolves, and Boss->Bomb tether (12u).
        ActivatePersistentComponent(new TitanOwnershipComponent(this));
    }

    /// <summary>
    /// Explicitly owns verified E4N non-hazard cast/form shells, instant helper resolves (incl. 16643u/16705u),
    /// and the NPC-to-NPC Bomb Boulder tether (12u) so AutoHazardSensor does not emit spurious walls or AoEs.
    /// </summary>
    private sealed class TitanOwnershipComponent : EncounterComponent
    {
        public TitanOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Verified CT=1 form/cast shells across 3/3 E4N FFLogs pulls.
            sink.RegisterOwnedActionId(16614u); // Earthen Gauntlets form shift
            sink.RegisterOwnedActionId(16615u); // Earthen Armor form shift
            sink.RegisterOwnedActionId(16616u); // Earthen Wheels form shift
            sink.RegisterOwnedActionId(16617u); // Earthen Armor form shift (alt)
            sink.RegisterOwnedActionId(16618u); // Weight of the Land boss shell (2.1s -> 16619u)
            sink.RegisterOwnedActionId(16620u); // Bomb Boulders boss shell (3.0s)
            sink.RegisterOwnedActionId(16622u); // Evil Earth boss shell (4.1s -> 16623u)
            sink.RegisterOwnedActionId(16625u); // Crumbling Down boss shell (3.0s -> 16626u)
            sink.RegisterOwnedActionId(16628u); // Cobalt Bomb boss shell (3.0s)
            sink.RegisterOwnedActionId(16632u); // Earthen Fury boss shell (6.0s -> 17382u)
            sink.RegisterOwnedActionId(16634u); // Megalith Landslide boss shell (3.0s -> 16635/16636u)

            // Instant/paired helpers verified in E4N logs.
            sink.RegisterOwnedActionId(16641u);           // Fault Line instant helper (0s)
            sink.RegisterOwnedActionId(AidFaultZoneWide); // 16643u paired wide helper (exact safe band pending combat-log-v1)
            sink.RegisterOwnedActionId(16705u);           // Bomb boulder landing impact (0s, ER=3)

            // Boss -> Bomb Boulder NPC link tether (prevents AutoHazardSensor from spawning spurious walls).
            sink.RegisterOwnedTetherId(TetherBombLink);
        }
    }
}
