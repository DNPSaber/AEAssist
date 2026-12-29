using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06rathalos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 474 for duty 't06rathalos' (Territory 761).
/// </summary>
public sealed class T06rathalosEncounterScript : EcsEncounterModule
{
    public const string Key = "t06rathalos";
    public const uint MapTerritoryId = 761u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T06rathalosEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Trial/T06Rathalos/T06Rathalos.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
        b.Oid(0x2129u, 10, isBoss: true);
        b.SimpleAoe(10363u, HazardShape.Circle, 3.7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10367u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(10365u, HazardShape.Cone, 31f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10364u, HazardShape.Rect, 4.92f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x212Cu, 0x212Du, 0x212Bu, 0x212Eu, 0x212Au], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2005287u, dropActionId: 11450u));
        ActivatePersistentComponent(new StackWithCastComponent(this, 10358u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new CleaveComponent(this, 10366u, HazardShape.Cone, 13f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x212Au], originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 10350u, 5f));
    }
}
