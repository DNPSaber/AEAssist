using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex5rubicante;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 924 for duty 'ex5rubicante' (Territory 1096).
/// Backfilled with full Ex5Rubicante mechanics (OrdealOfPurgation, RadialFlagration, Flamerake,
/// Welts, SweepingImmolation, ScaldingFleet, Dualfire, FlamespireClaw, Flamesent adds).
/// </summary>
public sealed class Ex5rubicanteEncounterScript : EcsEncounterModule
{
    public const string Key = "ex5rubicante";
    public const uint MapTerritoryId = 1096u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex5rubicanteEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Extreme/Ex5Rubicante/Ex5Rubicante.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3D8Cu, 10, isBoss: true);

        // Existing verified SimpleAOEs and hints
        b.SimpleAoe(31996u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31995u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31997u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32013u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32037u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32036u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32039u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32032u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32033u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 32009u, statusId: 0u, severity: 3, hintCode: "raidwide");

        // Ordeal of Purgation (31983 tri 60y 60-deg cone -> 0.524 rad, 31984 sq 20x80 -> halfWidth 40)
        b.Action(33001u, 100); // OrdealOfPurgation visual
        b.SimpleAoe(31983u, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(31984u, HazardShape.Rect, 20f, 40f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // Blazing Rapture phase transition raidwide
        b.CombatHint(CombatHintKind.Raidwide, actionId: 32007u, statusId: 0u, severity: 4, hintCode: "blazing_rapture");

        // Flamerake (32025/32027 cross 20x6, 32028/32029/32030/32031 rect 8x20)
        b.SimpleAoe(32025u, HazardShape.Cross, 20f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32027u, HazardShape.Cross, 20f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32028u, HazardShape.Rect, 8f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32029u, HazardShape.Rect, 8f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32030u, HazardShape.Rect, 8f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(32031u, HazardShape.Rect, 8f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Scalding Fleet first bait rects (40x6 -> halfWidth 3)
        b.SimpleAoe(32038u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // FlamespireClaw limit cut headmarkers (icons 79..86)
        b.Icon(79u, 110);
        b.Icon(86u, 111);

        // Pattern & Welts statuses
        b.Status(2056u, 120); // Pattern
        b.Status(3483u, 121); // BloomingWelt (flare)
        b.Status(3484u, 122); // FuriousWelt (stack)
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Existing verified components
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 32045u, 4f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 32004u, 4f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 32003u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 32002u, 5f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 0u, dropActionId: 31993u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3D91u, 0x3D92u, 0x3D93u, 0x3D94u], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.262f, actionId: 32011u, iconId: 0u, tetherId: 192u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 32010u, iconId: 0u, tetherId: 84u, isTankBuster: true));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 32016u, 5f));

        // Radial Flagration protean (21y 30-deg cone -> halfAngle 0.262)
        ActivatePersistentComponent(new Protean(this, 31999u, 21f, 0.262f));

        // Sweeping Immolation spread (32034, 5y) and stack (32035, 6y)
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 32034u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 32035u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));

        // Welts: FuriousWelt (32021, 6y stack) and StingingWelt (32022, 6y spread)
        ActivatePersistentComponent(new StackWithCastComponent(this, 32021u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 32022u, 6f));

        // Dualfire tankbuster cones (icon 230 -> 32047, 60y 120-deg -> halfAngle 1.047)
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 1.047f, actionId: 32047u, iconId: 230u, tetherId: 0u, isTankBuster: true));

        // FlamespireClaw tether & cone bait (tether 89 -> 32371, 20y 90-deg -> halfAngle 0.785)
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 20f, 0.785f, actionId: 32371u, iconId: 0u, tetherId: 89u, isTankBuster: false));
    }
}
