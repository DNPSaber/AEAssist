using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Thehiddencanalsofuznair;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 276 for duty 'thehiddencanalsofuznair' (Territory 725).
/// </summary>
public sealed class ThehiddencanalsofuznairEncounterScript : EcsEncounterModule
{
    public const string Key = "thehiddencanalsofuznair";
    public const uint MapTerritoryId = 725u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public ThehiddencanalsofuznairEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/TreasureHunt/TheHiddenCanalsOfUznair/Airavata.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x1FCCu, 10, isBoss: true);
        b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9894u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9892u, HazardShape.Cone, 20f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9891u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 9893u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2064u], originAtTarget: false));
    }
}
