using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T16gilgamesh;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 76 for duty 't16gilgamesh' (Territory 366).
/// </summary>
public sealed class T16gilgameshEncounterScript : EcsEncounterModule
{
    public const string Key = "t16gilgamesh";
    public const uint MapTerritoryId = 366u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T16gilgameshEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T16Gilgamesh/T16Gilgamesh.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0xB07u, 10, isBoss: true);
        b.SimpleAoe(2119u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(2117u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(2159u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(2111u, HazardShape.Cone, 10f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(2109u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2930u, dropActionId: 0u));
        ActivatePersistentComponent(new CleaveComponent(this, 2110u, HazardShape.Cone, 10f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
