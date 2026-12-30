using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T01ravana;

/// <summary>
/// Encounter script for Thok ast Thok (Hard) / t01ravana (Territory 432 / CFC 86).
/// Verified against CN Lumina Action/Status tables, planmap.lgb (LVD_gimmick_01/02 r=19.2),
/// and preserved BMR CFC 86 semantics (no independent FFLogs Zone exists for Hard trial).
/// Strictly isolated from ex2ravana (Territory 446 / CFC 87).
/// </summary>
public sealed class T01ravanaEncounterScript : EcsEncounterModule
{
    public const string Key = "t01ravana";
    public const uint MapTerritoryId = 432u;

    // Verified circular arena from planmap.lgb LVD_gimmick_01/02 cylinder (0.01, -0.08) r=19.2
    // inside LVD_Maprange_01 cylinder (-0.12, 0.05) r=20.4.
    public static readonly Vector2 ArenaCenterXZ = Vector2.Zero;
    public const float ArenaRadiusYalms = 19.2f;

    // Primary boss & adds OIDs (BMR CFC 86; strictly excludes ex2ravana 0xEB5u)
    public const uint OidRavana = 0xEB4u; // 3764

    // Lumina-verified t01ravana ActionIds (range 3712..3742 + 4770 + shared m0244 5052/5059/5066)
    public const uint AidBlindingBlade = 3715u;          // 0xE83 instant Cone ER=7 Omen=0
    public const uint AidPreludeCircle = 3719u;          // 0xE87 15.0s Circle ER=15 Omen=0
    public const uint AidPreludeDonut = 3722u;           // 0xE8A 3.0s Donut ER=20 Omen=0
    public const uint AidSlaughterCone = 3723u;          // 0xE8B 16.0s Cone ER=40 Omen=0
    public const uint AidSlaughterSpread = 3726u;        // 0xE8E instant Circle ER=12 (HM 57 resolve)
    public const uint AidMoonCalling = 3730u;            // 0xE92 10.0s Interrupt
    public const uint AidChandrahas = 3731u;             // 0xE93 5.0s Raidwide
    public const uint AidWarlordShellBurst = 3737u;      // 0xE99 instant Circle ER=6 (Tether 17 bait)
    public const uint AidPillarsOfHeaven = 3738u;        // 0xE9A 3.0s Raidwide + radial knockback
    public const uint AidRoseOfHate = 3740u;             // 0xE9C 3.0s Rect ER=40 XA=8 Omen=2
    public const uint AidFinalLiberationShell = 3741u;   // 0xE9D 17.0s CT=1 ER=0 (Mitigation hint)
    public const uint AidFinalLiberationCircle = 4770u;  // 0x12A2 4.0s Circle ER=15 Omen=94
    public const uint AidSharedLaser = 5052u;            // 0x13BC 4.0s Rect ER=40 XA=8 Omen=88 (m0244laser_o0t)
    public const uint AidSharedDonutA = 5059u;           // 0x13C3 3.0s Donut ER=20 Omen=89 (m0244donut_o0t)
    public const uint AidSharedDonutB = 5066u;           // 0x13CA 3.0s Donut ER=20 Omen=89 (m0244donut_o0t)

    // Verified non-hazard / stance / shell ActionIds (Lumina CT=1/ER=0 or instant pulses)
    public const uint AidStanceWar = 3712u;
    public const uint AidStanceLiberation = 3713u;
    public const uint AidStanceBeetle = 3714u;
    public const uint AidParryFrontBack = 3716u;
    public const uint AidParrySides = 3717u;
    public const uint AidCounter = 3718u;
    public const uint AidPreludeCast = 3720u;
    public const uint AidSlaughterCast = 3724u;
    public const uint AidTapasyaFirst = 3727u;
    public const uint AidTapasyaSecond = 3728u;
    public const uint AidAtmaLinga = 3729u;
    public const uint AidLaughingMoon = 3735u;
    public const uint AidWarlordOrb = 3736u;

    // Preserved BMR CFC 86 Headmarker, Tether & Status IDs (Status 680 verified in Lumina)
    public const uint IconSlaughterSpread = 57u;
    public const uint TetherOrb = 17u;
    public const uint StatusDirectionalParry = 680u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T01ravanaEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));
        b.Oid(OidRavana, 10, isBoss: true);

        // Combat hints (Mitigation 3741u is manually registered in RavanaOwnershipComponent)
        b.CombatHint(CombatHintKind.Interrupt, actionId: AidMoonCalling, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidFinalLiberationShell, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPillarsOfHeaven, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidChandrahas, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent durations aligned to CN Lumina cast100ms
        // (fixes default 4.0s blueprint bug on 3719: 15s, 3723: 16s, 3722/3740/5059/5066: 3s)
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidFinalLiberationCircle, HazardShape.Circle, 15f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSlaughterCone, HazardShape.Cone, 40f, 2.356f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 16.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidRoseOfHate, HazardShape.Rect, 40f, 4f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSharedLaser, HazardShape.Rect, 40f, 4f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidPreludeDonut, HazardShape.Donut, 20f, 6f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSharedDonutA, HazardShape.Donut, 20f, 6f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSharedDonutB, HazardShape.Donut, 20f, 6f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidPreludeCircle, HazardShape.Circle, 15f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 15.0f));

        // Ganas & swords add priority
        ActivatePersistentComponent(new AddsPriorityComponent(
            this, [0xEB6u, 0xEB8u, 0xEBCu, 0x10A1u, 0xEBAu], priority: 10));

        // Untelegraphed frontal cleave scoped strictly to t01ravana boss OID
        ActivatePersistentComponent(new CleaveComponent(
            this, AidBlindingBlade, HazardShape.Cone, 10.5f, 0.785f,
            activeOnlyDuringCast: false, enemyOids: [OidRavana], originAtTarget: false));

        // Tethered orb bait (T17 -> 3737), directional parry (Status 680), Slaughter spread (HM 57 -> 3726)
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 6f, 0f, actionId: AidWarlordShellBurst,
            iconId: 0u, tetherId: TetherOrb, isTankBuster: false));
        ActivatePersistentComponent(new DirectionalParryComponent(this, StatusDirectionalParry));
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconSlaughterSpread, 12f, durationSec: 7.3f, clearActionId: AidSlaughterSpread));

        // Pillars of Heaven radial knockback (outer walls break, so stopAtWall: false)
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidPillarsOfHeaven, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: false));

        // Manual ownership for Mitigation hint 3741u and Lumina-verified non-hazard shells
        ActivatePersistentComponent(new RavanaOwnershipComponent(this));
    }

    /// <summary>
    /// Manually registers Mitigation visual ID (3741u, skipped by CombatHintsComponent)
    /// and Lumina-verified t01ravana stance/shell/unavoidable pulse IDs.
    /// </summary>
    private sealed class RavanaOwnershipComponent : EncounterComponent
    {
        public RavanaOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFinalLiberationShell);
            sink.RegisterOwnedActionId(AidStanceWar);
            sink.RegisterOwnedActionId(AidStanceLiberation);
            sink.RegisterOwnedActionId(AidStanceBeetle);
            sink.RegisterOwnedActionId(AidParryFrontBack);
            sink.RegisterOwnedActionId(AidParrySides);
            sink.RegisterOwnedActionId(AidCounter);
            sink.RegisterOwnedActionId(AidPreludeCast);
            sink.RegisterOwnedActionId(AidSlaughterCast);
            sink.RegisterOwnedActionId(AidTapasyaFirst);
            sink.RegisterOwnedActionId(AidTapasyaSecond);
            sink.RegisterOwnedActionId(AidAtmaLinga);
            sink.RegisterOwnedActionId(AidLaughingMoon);
            sink.RegisterOwnedActionId(AidWarlordOrb);
        }
    }
}
