using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex5rathalos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 475 for duty 'ex5rathalos' (Territory 762).
/// </summary>
public sealed class Ex5rathalosEncounterScript : EcsEncounterModule
{
    public const string Key = "ex5rathalos";
    public const uint MapTerritoryId = 762u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex5rathalosEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Extreme/Ex5Rathalos/Ex5Rathalos.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
        b.Oid(0x212Fu, 10, isBoss: true);
        b.SimpleAoe(10342u, HazardShape.Cone, 31f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10341u, HazardShape.Rect, 4.92f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10340u, HazardShape.Circle, 3.7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10344u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(10323u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2132u, 0x2133u, 0x2131u, 0x2134u, 0x2130u], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2005287u, dropActionId: 10336u, dropActionIds: [0x2860u, 0x2D0Bu]));
        ActivatePersistentComponent(new StackWithCastComponent(this, 11530u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 10335u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 10327u, 5f));
        ActivatePersistentComponent(new CleaveComponent(this, 10343u, HazardShape.Cone, 13f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2130u], originAtTarget: false));
    }
}
