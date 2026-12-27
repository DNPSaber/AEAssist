using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T05rubicante;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 886 for duty 't05rubicante' (Territory 1095).
/// </summary>
public sealed class T05rubicanteEncounterScript : EcsEncounterModule
{
    public const string Key = "t05rubicante";
    public const uint MapTerritoryId = 1095u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T05rubicanteEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Trial/T05Rubicante/T05Rubicante.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3AEEu, 10, isBoss: true);
        b.SimpleAoe(31970u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31971u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31977u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31968u, HazardShape.Rect, 8f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31969u, HazardShape.Rect, 8f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31967u, HazardShape.Rect, 40f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31958u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31960u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31949u, HazardShape.Cone, 21f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31947u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31951u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31945u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31946u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31942u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 31978u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 31956u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 31954u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 31973u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 31972u, 5f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 1.047f, actionId: 32150u, iconId: 230u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 31962u, 5f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 31957u, 3f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3D88u, 0x3D89u, 0x3D8Au, 0x3D8Bu], priority: 10));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 31979u, 4f));
    }
}
