using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04barbariccia;

/// <summary>
/// Encounter script for Storm's Crown Normal (t04barbariccia, CFC 870, Territory 1071).
/// Adds missing Tornado Chain donut (30159, inner 11y from Omen 403) and raidwide hints (30142/30166),
/// fixes defaultDurationSec on Savage Barbery / Hair Raid / Impact / Hair Spray spread (8.0s vs 5.0s),
/// keeps exact donut inner radii (30138: 6y, 29831: 9y, 30159: 11y) and knockbacks (30169/29805).
/// Clean standard-Omen AoEs (29803, 30149, 30152, 30153, 30158, 30160, 30162, 30163, 30167, 30176)
/// remain with AutoHazardSensor.
/// </summary>
public sealed class T04barbaricciaEncounterScript : EcsEncounterModule
{
    public const string Key = "t04barbariccia";
    public const uint MapTerritoryId = 1071u;

    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadius = 20f;

    internal const uint OidBoss = 0x39D1u; // Barbariccia (Normal)

    // Verified from Lumina CN (29647, 29805, 29831, 30134-30172) + existing CFC 870, excluding ex4barbariccia IDs.
    internal const uint AidBoldBoulderTb = 29647u;
    internal const uint AidUpwardKb = 29805u;
    internal const uint AidDeadlyTwistSector = 29831u; // DonutSector 11/9 (Omen 426 m0793_don_o0v)
    internal const uint AidVoidAeroIV = 30134u;
    internal const uint AidVoidAeroIIISharedTb = 30135u;
    internal const uint AidSavageBarberyDonut = 30138u; // Donut 20/6 (Omen 354 er_sicle_2006_n1)
    internal const uint AidSavageBarberyCircleA = 30139u;
    internal const uint AidCatabasis = 30140u;
    internal const uint AidMaelstrom = 30142u;
    internal const uint AidSavageBarberyLine = 30144u;
    internal const uint AidSavageBarberyCircleB = 30145u;
    internal const uint AidHairRaidCone = 30147u;
    internal const uint AidDeadlyTwistCharge = 30155u;
    internal const uint AidTornadoChainDonut = 30159u; // Donut 20/11 (Omen 403 gl_sircle_2011v)
    internal const uint AidBrittleBoulder = 30166u;
    internal const uint AidImpactCircle = 30168u;
    internal const uint AidImpactKb = 30169u;
    internal const uint AidHairSpraySpread = 30171u;
    internal const uint AidHairFlayStack = 30172u;

    private const float HalfPi = MathF.PI * 0.5f;
    private const float SixtyDegRad = MathF.PI / 3f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T04barbaricciaEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadius))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadius));
        b.Oid(OidBoss, 10, isBoss: true);

        // No-Omen raidwides.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVoidAeroIV, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCatabasis, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMaelstrom, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBrittleBoulder, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Clean standard-Omen AoEs (29803, 30149, 30152, 30153, 30158, 30160, 30162, 30163, 30167, 30176)
        // are intentionally left outside the three ownership buckets for AutoHazardSensor.

        // Explicit SimpleAoeComponent instances fix defaultDurationSec (b.SimpleAoe defaults to 4.0s)
        // and provide exact donut inner radii where Lumina XAxisModifier=0 would trigger a 5y fallback.
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidSavageBarberyDonut, HazardShape.Donut, 20f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidSavageBarberyCircleA, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10.1f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidSavageBarberyLine, HazardShape.Rect, 40f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidSavageBarberyCircleB, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10.1f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidHairRaidCone, HazardShape.Cone, 40f, SixtyDegRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidDeadlyTwistCharge, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidDeadlyTwistSector, HazardShape.DonutSector, 11f, 9f, HalfPi, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidTornadoChainDonut, HazardShape.Donut, 20f, 11f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidImpactCircle, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.2f));

        ActivatePersistentComponent(new KnockbackComponent(this, AidImpactKb, 6f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, AidUpwardKb, 7f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: AidBoldBoulderTb, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidHairFlayStack, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidHairSpraySpread, 4f, defaultDurationSec: 8.0f));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: AidVoidAeroIIISharedTb, iconId: 0u, defaultDurationSec: 5.0f));
    }
}
