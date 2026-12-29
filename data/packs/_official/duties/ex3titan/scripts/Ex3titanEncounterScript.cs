using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex3titan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 64 for duty 'ex3titan' (Territory 296).
/// </summary>
public sealed class Ex3titanEncounterScript : EcsEncounterModule
{
    public const string Key = "ex3titan";
    public const uint MapTerritoryId = 296u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex3titanEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 25f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Extreme/Ex3Titan/Ex3Titan.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 25f));
        b.Oid(0xF8u, 10, isBoss: true);
        b.SimpleAoe(1470u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2002831u, dropActionId: 0u));
        ActivatePersistentComponent(new CleaveComponent(this, 1464u, HazardShape.Cone, 21.25f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 1463u, HazardShape.Cone, 11.25f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
