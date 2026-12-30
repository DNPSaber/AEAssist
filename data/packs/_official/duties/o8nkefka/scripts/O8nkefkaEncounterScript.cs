using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O8nkefka;

/// <summary>
/// Verified encounter script for Sigmascape V4.0 Normal ('o8nkefka', T751 / CFC 289).
/// Built from local Lumina geometry, bg.lgb/planmap.lgb, and 3 independent FFLogs v2 normal kill logs (diff=100).
/// Explicitly owns Kefka's fake '???' telegraphs (10515u/10517u/10523u) so AutoHazardSensor does not dodge
/// into the real inverted AoEs (10516u/10518u/10524u), binds HM 23/62 to 10527u/10528u, sets explicit Lumina
/// durations on all SimpleAoe/Stack/Spread rules, and owns verified CT=1 boss shells.
/// Strictly isolated from O8S savage-only IDs (10505-10514, 10543+).
/// </summary>
public sealed class O8nkefkaEncounterScript : EcsEncounterModule
{
    public const string Key = "o8nkefka";
    public const uint MapTerritoryId = 751u;

    // Verified O8N Boss OID (3/3 FFLogs pulls: dGnatNY7qCHJgwZA#2, TPjG6fQ1cLXg8Cnb#1/#2).
    public const uint OidBoss = 0x2153u; // 8531 Kefka

    // Verified O8N core AoE actions with exact Lumina durations and geometry.
    public const uint AidBlizzardFakeCircleOmen = 10515u;  // 5.0s, FAKE circle omen (Omen 172) -> real hit is 10516u donut
    public const uint AidBlizzardDonutInverted = 10516u;   // 5.0s, Donut 40/10, Omen 0
    public const uint AidBlizzardFakeDonutOmen = 10517u;   // 5.0s, FAKE donut omen (Omen 173) -> real hit is 10518u circle
    public const uint AidBlizzardCircleInverted = 10518u;  // 5.0s, Circle 10, Omen 0
    public const uint AidBlizzardCircleReal = 10520u;      // 5.0s, Circle 10, Omen 169
    public const uint AidBlizzardDonutReal = 10521u;       // 5.0s, Donut 40/10, Omen 170
    public const uint AidThunderFakeLineOmen = 10523u;     // 5.0s, FAKE line omen (Omen 174) -> real hit is 10524u rect
    public const uint AidThunderLineInverted = 10524u;     // 5.0s, Rect 40x5, Omen 0
    public const uint AidThunderLineReal = 10525u;         // 5.0s, Rect 40x5, Omen 171
    public const uint AidFlagrantFireSpread = 10527u;      // 5.2s, Spread 5y, HM 23
    public const uint AidFlagrantFireStack = 10528u;       // 5.2s, Stack 6y, HM 62
    public const uint AidGravenGaleKb = 10532u;            // 3.0s, radial knockback 10y
    public const uint AidShockwaveKb = 10535u;             // 13.0s, directional knockback 15y
    public const uint AidWaveCannon = 10536u;              // 3.0s, Rect 70x3, Omen 2
    public const uint AidGravitationalWave = 10537u;       // 6.0s, Cone 100x1.571, Omen 0
    public const uint AidIntemperanceCone = 10538u;        // 6.0s, Cone 100x1.571, Omen 0
    public const uint AidAveMariaLookAt = 10539u;          // 6.0s, Gaze (invertLookAt: true)
    public const uint AidIndolentWillLookAway = 10540u;    // 6.0s, Gaze (invertLookAt: false)
    public const uint AidUltimaUpsurge = 10541u;           // 4.0s, Raidwide (ER=100)
    public const uint AidHyperDrive = 10542u;              // 4.0s, TankBuster (CT=1)

    // Verified Headmarkers (3/3 FFLogs pulls).
    public const uint IconFlagrantFireSpread = 23u;        // 0x0017 -> 10527u (10/10 across 3 pulls)
    public const uint IconFlagrantFireStack = 62u;         // 0x003E -> 10528u (3/3 across 3 pulls)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O8nkefkaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Verified circular arena centered at (0,0), r=20 from bg.lgb z3oa_a1_flo01.mdl (hw=20, hl=20).
        // Note: FFLogs envelope extends toward Z=-42/-75 due to offscreen Graven Image statue casts (0x18D6).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(OidBoss, 10, isBoss: true);

        // Explicit Lumina durations on all SimpleAoe rules (fixes prior 4.0s default truncation/inflation).
        // Clean Omen=175 teleport circle 10530u is intentionally left unowned for AutoHazardSensor.
        b.SimpleAoe(AidGravitationalWave, HazardShape.Cone, 100f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidIntemperanceCone, HazardShape.Cone, 100f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidWaveCannon, HazardShape.Rect, 70f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidThunderLineInverted, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidThunderLineReal, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBlizzardCircleInverted, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBlizzardCircleReal, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBlizzardDonutInverted, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBlizzardDonutReal, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUltimaUpsurge, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidHyperDrive, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Gaze(this, AidIndolentWillLookAway, invertLookAt: false));
        ActivatePersistentComponent(new Gaze(this, AidAveMariaLookAt, invertLookAt: true));
        ActivatePersistentComponent(new KnockbackComponent(this, AidShockwaveKb, 15f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, AidGravenGaleKb, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidFlagrantFireStack, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconFlagrantFireStack, defaultDurationSec: 5.2f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidFlagrantFireSpread, 5f,
            suppressHeadmarkerId: IconFlagrantFireSpread, defaultDurationSec: 5.2f));
        ActivatePersistentComponent(new KefkaOwnershipComponent(this));
    }

    /// <summary>
    /// Owns Kefka's inverted fake '???' telegraphs (10515u/10517u/10523u) so AutoHazardSensor never dodges
    /// players into the real AoEs (10516u/10518u/10524u), plus verified CT=1 boss shells and 10531u resolve.
    /// </summary>
    private sealed class KefkaOwnershipComponent : EncounterComponent
    {
        public KefkaOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // CRITICAL: Fake '???' telegraphs that visually show the inverted wrong shape.
            sink.RegisterOwnedActionId(AidBlizzardFakeCircleOmen); // 10515u fake circle (real=10516u donut)
            sink.RegisterOwnedActionId(AidBlizzardFakeDonutOmen);  // 10517u fake donut (real=10518u circle)
            sink.RegisterOwnedActionId(AidThunderFakeLineOmen);    // 10523u fake lines (real=10524u rect)

            // Verified CT=1 boss cast shells and instant resolve across 3/3 O8N pulls.
            sink.RegisterOwnedActionId(10519u); // Blizzard Blitz shell (5.0s)
            sink.RegisterOwnedActionId(10522u); // Thrumming Thunder shell (5.0s)
            sink.RegisterOwnedActionId(10526u); // Flagrant Fire shell (4.2s)
            sink.RegisterOwnedActionId(10529u); // Timely Teleport shell (4.0s)
            sink.RegisterOwnedActionId(10531u); // Instant cone resolve after teleport
            sink.RegisterOwnedActionId(10533u); // Graven Image summon shell (5.0s)
        }
    }
}
