using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex5rubicante;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 924 for duty 'ex5rubicante' (Territory 1096).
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
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 32045u, 4f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 32004u, 4f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 32003u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 32002u, 5f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 0u, dropActionId: 31993u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 21f, 0.262f, actionId: 31999u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3D91u, 0x3D92u, 0x3D93u, 0x3D94u], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.262f, actionId: 32011u, iconId: 0u, tetherId: 192u, isTankBuster: false));
        ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.TankbusterTether,
            actionId: 32010u, aoeShape: HazardShape.Circle, aoeParam1: 3f, untetherGraceSec: 0.35f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 32016u, 5f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 3f, actionId: 32038u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 32035u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 32034u, 5f));
    }
}
