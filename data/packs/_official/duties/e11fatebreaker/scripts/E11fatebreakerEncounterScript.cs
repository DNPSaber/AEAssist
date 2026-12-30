using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E11fatebreaker;

/// <summary>
/// Verified ECS encounter script for Eden's Promise: Anamorphosis Normal ('e11fatebreaker', T944 / CFC 751).
/// Built from offline Lumina geometry, planmap.lgb, and 3 independent FFLogs v2 normal kill logs (diff=100).
/// Strictly isolated from E11S savage-only IDs (22098+) and unused JP entries (22080-22082, 22087-22090).
/// </summary>
public sealed class E11fatebreakerEncounterScript : EcsEncounterModule
{
    public const string Key = "e11fatebreaker";
    public const uint MapTerritoryId = 944u;

    // Verified E11N actors (3/3 FFLogs normal kills).
    public const uint OidBoss = 0x3070u;           // 12400 Fatebreaker (Normal)
    public const uint OidImage = 0x3071u;          // 12401 Fatebreaker's image (Shifting Sky / Blasting Zone)
    public const uint OidDemiGukumatz = 0x3073u;   // 12403 Demi-Gukumatz
    public const uint OidHaloOfFlame = 0x3074u;    // 12404 halo of flame
    public const uint OidHaloOfLevin = 0x3075u;    // 12405 halo of levin
    public const uint OidFogImage = 0x3076u;       // 12406 Fatebreaker's image (Prismatic Deception 14s cast)

    // Verified E11N hazardous and hint actions.
    public const uint AidBurntStrikeFire = 22060u;       // 8.0s, Rect 80x5 (Omen 2)
    public const uint AidBlastburn = 22061u;             // 10.0s, Fire split L/R knockback (Omen 0, ~10y)
    public const uint AidBurntStrikeLightning = 22062u;  // 8.0s, Rect 80x5 (Omen 2)
    public const uint AidBurnout = 22063u;               // 9.7s, Lightning expansion Rect 80x10 (Omen 2)
    public const uint AidBurntStrikeHoly = 22064u;       // 8.0s, Rect 80x5 (Omen 2)
    public const uint AidShineBlade = 22065u;            // 3.0s, Circle 6y (Omen 1)
    public const uint AidSinFlame = 22067u;              // 0s resolve, ER=6y stack paired with HM 100 / TH 5
    public const uint AidSinsight = 22071u;              // 0s resolve, ER=6y spread paired with HM 101 / TH 2
    public const uint AidBrightfireSmall = 22075u;       // 8.0s, Circle 5y (Omen 1)
    public const uint AidBrightfireLarge = 22076u;       // 8.0s, Circle 10y (Omen 1)
    public const uint AidPrismaticDeception = 22077u;    // 6.0s mitigation hint (manual ownership required)
    public const uint AidBurntStrikeFireClone = 22083u;  // 8.0s, clone Rect 80x5 (Omen 2)
    public const uint AidBlastburnClone = 22084u;        // 10.0s, clone Fire split L/R knockback (Omen 0, ~10y)
    public const uint AidBurntStrikeLevinClone = 22085u; // 8.0s, clone Rect 80x5 (Omen 2)
    public const uint AidBurnoutClone = 22086u;          // 9.7s, clone Lightning expansion Rect 80x10 (Omen 2)
    public const uint AidSerpentKnockback = 22091u;      // 4.0s, Demi-Gukumatz radial knockback (Omen 203, 15y conservative)
    public const uint AidResoundingCrack = 22093u;       // 5.0s, Cone 40y 270 deg (Omen 15)
    public const uint AidPowderMark = 22094u;            // 5.0s, Tankbuster applying status 2451 (13s -> HM 138 -> 22095)
    public const uint AidBurnMark = 22095u;              // 0s resolve, ER=10y tankbuster blast ~5.08s after HM 138
    public const uint AidBurnishedGlory = 22096u;        // 5.0s, Raidwide (ER=40y)

    // Verified E11N headmarkers (3/3 FFLogs normal kills).
    public const uint IconSinFlameStack = 100u; // 0x0064 -> 22067 (8.22-8.24s lead)
    public const uint IconSinsightSpread = 101u; // 0x0065 -> 22071 (8.09-8.15s lead)
    public const uint IconBurnMark = 138u;       // 0x008A -> 22095 (5.06-5.10s lead, ER=10y)

    // Verified E11N Bound of Faith tethers (NPC 12400 -> Player, 3/3 FFLogs normal kills).
    public const uint TetherBoundHoly = 2u;       // 0x0002 -> 19227 / HM 101 / 22071
    public const uint TetherBoundFire = 5u;       // 0x0005 -> 19224 / HM 100 / 22067
    public const uint TetherBoundLightning = 6u;  // 0x0006 -> 19225 / 22069 DoT

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E11fatebreakerEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Circular arena r=20 verified by planmap.lgb LVD_maprange_01 (Cylinder r=21)
        // and 3/3 FFLogs player envelopes (X=[82.09..118.32], Z=[81.79..118.39]).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidImage, 7, isBoss: false);
        b.Oid(OidDemiGukumatz, 7, isBoss: false);
        b.Oid(OidHaloOfFlame, 5, isBoss: false);
        b.Oid(OidHaloOfLevin, 5, isBoss: false);
        b.Oid(OidFogImage, 6, isBoss: false);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default truncation/bloat).
        b.SimpleAoe(AidResoundingCrack, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBrightfireSmall, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidBrightfireLarge, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidShineBlade, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidBurnout, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 9.7f);
        b.SimpleAoe(AidBurnoutClone, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 9.7f);
        b.SimpleAoe(AidBurntStrikeFire, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidBurntStrikeLightning, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidBurntStrikeHoly, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidBurntStrikeFireClone, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidBurntStrikeLevinClone, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);

        // Hints (Mitigation 22077 is also manually owned in FatebreakerOwnershipComponent).
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidPrismaticDeception, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidPowderMark, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBurnishedGlory, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Demi-Gukumatz radial knockback (22091, Omen 203). Keeps conservative 15y distance.
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidSerpentKnockback, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));

        // Fire Burnt Strike follow-up Blastburn (22061 / 22084): verified split left/right knockback (~10y).
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidBlastburn, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false, isSplitLeftRight: true));
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidBlastburnClone, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false, isSplitLeftRight: true));

        // Headmarker spreads and stack with exact FFLogs lead times (+buffer).
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconSinsightSpread, 6f, durationSec: 8.5f, clearActionId: AidSinsight));
        ActivatePersistentComponent(new StackWithIconComponent(
            this, IconSinFlameStack, AidSinFlame, 6f, durationSec: 8.5f));
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconBurnMark, 10f, durationSec: 5.5f, clearActionId: AidBurnMark));

        // Explicit ownership for Mitigation hint (22077), Bound of Faith tethers (2/5/6), and non-hazard shells.
        ActivatePersistentComponent(new FatebreakerOwnershipComponent(this));
    }

    /// <summary>
    /// Explicitly registers Mitigation visual ID (22077), Bound of Faith tethers (2/5/6),
    /// CombatHint IDs, and verified non-hazard E11N cast shells/instant resolves (3/3 FFLogs kills).
    /// </summary>
    private sealed class FatebreakerOwnershipComponent : EncounterComponent
    {
        public FatebreakerOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // CombatHintsComponent does not auto-register Mitigation visual IDs.
            sink.RegisterOwnedActionId(AidPrismaticDeception);
            sink.RegisterOwnedActionId(AidPowderMark);
            sink.RegisterOwnedActionId(AidBurnishedGlory);

            // Verified E11N non-hazard cast shells and instant resolve helpers (3/3 FFLogs kills).
            sink.RegisterOwnedActionId(19224u); // Bound of Faith Fire boss cast shell (8s)
            sink.RegisterOwnedActionId(19225u); // Bound of Faith Lightning boss cast shell (8s)
            sink.RegisterOwnedActionId(19227u); // Bound of Faith Holy boss cast shell (8s)
            sink.RegisterOwnedActionId(22066u); // Solemn Charge dash shell (0s)
            sink.RegisterOwnedActionId(22068u); // Solemn Charge dash shell (0s)
            sink.RegisterOwnedActionId(22069u); // Sinsmite lightning tether DoT resolve (0s, status 2086)
            sink.RegisterOwnedActionId(22070u); // Solemn Charge dash shell (0s)
            sink.RegisterOwnedActionId(22072u); // Mortal Burn Mark instant raidwide after 22071 (0s, ER=40)
            sink.RegisterOwnedActionId(22073u); // Turn of the Heavens boss cast shell (8s)
            sink.RegisterOwnedActionId(22074u); // Turn of the Heavens boss cast shell (8s)
            sink.RegisterOwnedActionId(22078u); // Blasting Zone instant clone line (0s, CT=12, ER=50, XA=16, Omen=0)
            sink.RegisterOwnedActionId(22079u); // Shifting Sky boss cast shell (8s)
            sink.RegisterOwnedActionId(22092u); // Ageless Serpent instant hit after 22091 (0s, ER=30)
            sink.RegisterOwnedActionId(22097u); // Blasting Zone fog clone cast shell (14s)
            sink.RegisterOwnedActionId(22772u); // Floating Fetters instant lift (0s)
            sink.RegisterOwnedActionId(22790u); // Helper instant shell (0s)
            sink.RegisterOwnedActionId(22792u); // Helper instant shell (0s)

            // Bound of Faith Boss -> Player tethers (prevents generic 2y capsule wall noise).
            sink.RegisterOwnedTetherId(TetherBoundHoly);
            sink.RegisterOwnedTetherId(TetherBoundFire);
            sink.RegisterOwnedTetherId(TetherBoundLightning);
        }
    }
}
