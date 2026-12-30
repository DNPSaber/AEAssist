using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M08nhowlingblade;

/// <summary>
/// Verified encounter script for AAC Cruiserweight M4 Normal ('m08nhowlingblade', T1262 / CFC 1025).
/// Built from local Lumina geometry, FFLogs v2 normal kill logs (diff=100), and community cross-checks.
/// Strictly isolated from m8s savage IDs.
/// </summary>
public sealed class M08nhowlingbladeEncounterScript : EcsEncounterModule
{
    public const string Key = "m08nhowlingblade";
    public const uint MapTerritoryId = 1262u;

    // Verified M8N Boss & Add OIDs (never m8s 0x4727/0x472E/0x4728/0x4729/etc.).
    public const uint OidBoss = 0x4722u;                   // 18210 Howling Blade (Normal)
    public const uint OidMoonlitShadow = 0x4724u;          // 18212 Shadow clone
    public const uint OidWindWolfHead = 0x4725u;           // 18213 Wind Wolf Head
    public const uint OidGleamingFang = 0x4726u;           // 18214 Gleaming Fang
    public const uint OidEarthWolfHead = 0x4732u;          // 18226 Earth Wolf Head

    // Verified M8N core actions.
    public const uint AidExtraplanarPursuit = 42830u;      // Raidwide (4s, shell 41870)
    public const uint AidSpatialSlash = 42832u;            // Raidwide (2.4s, follow-up 41851)
    public const uint AidRavenousSaberMain = 41855u;       // Raidwide (7.3s)
    public const uint AidRavenousSaberHitA = 42819u;       // Multi-hit raidwide (3.4s)
    public const uint AidRavenousSaberHitB = 42820u;       // Multi-hit raidwide (3.6s)
    public const uint AidRavenousSaberHitC = 42821u;       // Multi-hit raidwide (3.9s)
    public const uint AidRavenousSaberEnd = 43516u;        // Raidwide finisher (6s)
    public const uint AidGreatDivide = 41869u;             // Shared linear tankbuster (60x6y, HM 598)
    public const uint AidAeroSpread = 41858u;              // 8-player spread (5y, HM 376)
    public const uint AidHeavensearthA = 41859u;           // Party stack (6y, HM 93)
    public const uint AidHeavensearthB = 41866u;           // Party stack (6y, HM 62, shell 41865)
    public const uint AidTrackingTremorsShell = 42210u;    // 5-hit party stack cast shell (5s, HM 316)
    public const uint AidTrackingTremorsHit = 42211u;      // 5-hit party stack resolve (6y)
    public const uint AidTowerfall = 43315u;               // P0 missing no-Omen Rect (4.4s, 30x6y)

    // Verified headmarker IDs (from FFLogs CfcjQzZ16ADK8pvk#1 & 8vnywD1Bm3kRQVCA#1).
    public const uint IconHeavensearthB = 62u;             // 0x003E -> 41866
    public const uint IconHeavensearthA = 93u;             // 0x005D -> 41859
    public const uint IconTrackingTremors = 316u;          // 0x013C -> 42210/42211 (5-hit)
    public const uint IconAeroSpread = 376u;               // 0x0178 -> 41858 (8-player spread)
    public const uint IconGreatDivideTb = 598u;            // 0x0256 -> 41869 (shared linear TB)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M08nhowlingbladeEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 17f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena radius 17y verified by both FFLogs live coordinate envelopes (center 99.99,99.99, hw=17, hl=17).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 17f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidMoonlitShadow, 8, isBoss: false);
        b.Oid(OidWindWolfHead, 6, isBoss: false);
        b.Oid(OidEarthWolfHead, 6, isBoss: false);
        b.Oid(OidGleamingFang, 6, isBoss: false);

        b.SimpleAoe(41893u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);
        b.SimpleAoe(41895u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);
        b.SimpleAoe(43401u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f);
        b.SimpleAoe(43405u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f);
        b.SimpleAoe(43317u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(41861u, HazardShape.Rect, 46f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4f);
        b.SimpleAoe(41864u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4f);
        b.SimpleAoe(43397u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f);
        b.SimpleAoe(43393u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4f);
        b.SimpleAoe(41844u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(43380u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.7f);
        b.SimpleAoe(43381u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.8f);
        b.SimpleAoe(43382u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.9f);
        b.SimpleAoe(43379u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7f);
        b.SimpleAoe(43302u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.2f);
        b.SimpleAoe(43303u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.3f);
        b.SimpleAoe(43304u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.4f);
        b.SimpleAoe(43311u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.5f);
        b.SimpleAoe(43368u, HazardShape.Rect, 28f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 1.5f);
        b.SimpleAoe(43384u, HazardShape.Rect, 36f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRavenousSaberMain, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRavenousSaberHitA, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRavenousSaberHitB, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRavenousSaberHitC, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRavenousSaberEnd, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidExtraplanarPursuit, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSpatialSlash, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidGreatDivide, statusId: 0u, severity: 4, hintCode: "shared_tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Aero spread (41858) with Headmarker 376 (0x0178).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidAeroSpread, 5f, suppressHeadmarkerId: IconAeroSpread, defaultDurationSec: 5.0f));
        // Moonlit Shadow half-room cleaves (no-Omen 40x20y).
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43388u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f, maxCasts: 2, riskyWithSecondsLeft: 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43389u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f, maxCasts: 4, riskyWithSecondsLeft: 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 41847u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f, maxCasts: 2, riskyWithSecondsLeft: 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 41846u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f, maxCasts: 2, riskyWithSecondsLeft: 6f));
        // Towerfall (43315): P0 missing no-Omen 30x6y rect (3 simultaneous casts, avg 87.5k damage).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidTowerfall, HazardShape.Rect, 30f, 3f, 0f, AoeOriginSource.CastLocation,
            isChargeRect: false, defaultDurationSec: 4.4f, maxCasts: 6));
        // Heavensearth stacks with verified Headmarkers 93 (41859) and 62 (41866).
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidHeavensearthA, 6f, suppressHeadmarkerId: IconHeavensearthA,
            isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidHeavensearthB, 6f, suppressHeadmarkerId: IconHeavensearthB,
            isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.3f));
        // Tracking Tremors (42210 shell -> 42211 5-hit party stack) with Headmarker 316.
        ActivatePersistentComponent(new StackWithIconComponent(
            this, IconTrackingTremors, AidTrackingTremorsHit, 6f, repeatCount: 5, durationSec: 10.5f));
        // Great Divide (41869): shared linear tankbuster (60x6y -> length 60, halfWidth 3) from boss toward tank.
        ActivatePersistentComponent(new SharedTankbusterComponent(
            this, 60f, actionId: AidGreatDivide, iconId: IconGreatDivideTb,
            defaultDurationSec: 5.0f, shape: HazardShape.Rect, param2: 3f, originAtTarget: false));
        // Explicit ownership of non-hazard cast shells (leaves Omen 5 cones 42928/43386 on AutoHazardSensor).
        ActivatePersistentComponent(new HowlingBladeShellOwnershipComponent(this));
    }

    /// <summary>
    /// Registers verified non-hazard cast shells in M8N so AutoHazardSensor does not emit spurious signals.
    /// Intentionally excludes Omen 5 120-degree cones (42928, 43386) so AutoHazardSensor handles them.
    /// </summary>
    private sealed class HowlingBladeShellOwnershipComponent : EncounterComponent
    {
        public HowlingBladeShellOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTrackingTremorsShell);
            sink.RegisterOwnedActionId(41841u);
            sink.RegisterOwnedActionId(41842u);
            sink.RegisterOwnedActionId(41843u);
            sink.RegisterOwnedActionId(41845u);
            sink.RegisterOwnedActionId(41851u);
            sink.RegisterOwnedActionId(41852u);
            sink.RegisterOwnedActionId(41860u);
            sink.RegisterOwnedActionId(41862u);
            sink.RegisterOwnedActionId(41865u);
            sink.RegisterOwnedActionId(41870u);
            sink.RegisterOwnedActionId(41892u);
            sink.RegisterOwnedActionId(41894u);
            sink.RegisterOwnedActionId(43279u);
            sink.RegisterOwnedActionId(43280u);
            sink.RegisterOwnedActionId(43299u);
            sink.RegisterOwnedActionId(43300u);
            sink.RegisterOwnedActionId(43301u);
            sink.RegisterOwnedActionId(43316u);
            sink.RegisterOwnedActionId(43373u);
            sink.RegisterOwnedActionId(43374u);
            sink.RegisterOwnedActionId(43376u);
            sink.RegisterOwnedActionId(43377u);
            sink.RegisterOwnedActionId(43378u);
            sink.RegisterOwnedActionId(43383u);
            sink.RegisterOwnedActionId(43385u);
            sink.RegisterOwnedActionId(43387u);
            sink.RegisterOwnedActionId(43392u);
            sink.RegisterOwnedActionId(43396u);
            sink.RegisterOwnedActionId(43400u);
            sink.RegisterOwnedActionId(43404u);
        }
    }
}
