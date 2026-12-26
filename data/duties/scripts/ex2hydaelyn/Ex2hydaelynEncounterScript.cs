using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex2hydaelyn;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 791 for duty 'ex2hydaelyn' (Territory 996).
/// Backfilled with Crystallize, WeaponChange AOEs, Echoes, ParhelicCircle, Parhelion, Spectrum,
/// InfralateralArc, PureCrystal, and Exodus.
/// </summary>
public sealed class Ex2hydaelynEncounterScript : EcsEncounterModule
{
    public const string Key = "ex2hydaelyn";
    public const uint MapTerritoryId = 996u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex2hydaelynEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Extreme/Ex2Hydaelyn/Ex2Hydaelyn.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x34EDu, 10, isBoss: true);

        // Existing verified SimpleAOEs
        b.SimpleAoe(26256u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28436u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27794u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28434u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Weapon change AOEs (Chakram 5-40 donut, Staff 10 circle, Sword 40x10 cross)
        b.SimpleAoe(26004u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(26008u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(28338u, HazardShape.Cross, 40f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // Crystallize pattern tells
        b.Action(26010u, 100); // CrystallizeSwordStaffWater
        b.Action(26011u, 101); // CrystallizeStaffEarth
        b.Action(26012u, 102); // CrystallizeStaffIce
        b.Action(26013u, 103); // CrystallizeChakramIce
        b.Action(26014u, 104); // CrystallizeChakramEarth
        b.Action(28373u, 105); // CrystallizeChakramWater
        b.Action(26046u, 106); // IncreaseConviction

        // InfralateralArc role cone (40y 90-deg -> halfAngle 0.785)
        b.SimpleAoe(26026u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // ParhelicCircle (6y circle) & Parhelion / Subparhelion beams (45x6 -> halfWidth 3)
        b.SimpleAoe(26031u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(26034u, HazardShape.Rect, 45f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(26035u, HazardShape.Rect, 45f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // Intermission raidwides
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26045u, statusId: 0u, severity: 4, hintCode: "pure_crystal");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26155u, statusId: 0u, severity: 4, hintCode: "exodus");

        // Crystallize element & weapon stance statuses
        b.Status(2056u, 110); // CrystallizeElement
        b.Status(2273u, 111); // HydaelynsWeapon
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Existing verified components
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 4f, actionId: 26048u, iconId: 0u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.785f, actionId: 26047u, iconId: 0u, tetherId: 0u, isTankBuster: false));

        // Crystalline stacks/spreads (Water 6y healer stack, Earth 6y party stack, Ice 5y spread)
        ActivatePersistentComponent(new StackWithCastComponent(this, 26018u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 26019u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26020u, 5f));

        // Spectrum (5y spread) & Echoes (6y stack, icon 305)
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26041u, 5f));
        ActivatePersistentComponent(new StackWithIconComponent(this, 305u, 26042u, 6f, durationSec: 5.1f));
    }
}
