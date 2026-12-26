using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Thelostcanalsofuznair;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 268 for duty 'thelostcanalsofuznair' (Territory 712).
/// </summary>
public sealed class ThelostcanalsofuznairEncounterScript : EcsEncounterModule
{
    public const string Key = "thelostcanalsofuznair";
    public const uint MapTerritoryId = 712u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public ThelostcanalsofuznairEncounterScript()
        : base(ArenaBoundsSpec.CustomDiff(new Vector2(0f, -420f), 18.0249f, 0f, new Vector2(0f, -400f), 20f, 3.35f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/TreasureHunt/TheLostCanalsOfUznair/CanalIcebeast.cs
        b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(0f, -420f), 18.0249f, 0f, new Vector2(0f, -400f), 20f, 3.35f));
        b.Oid(0x1F15u, 10, isBoss: true);
        b.SimpleAoe(8599u, HazardShape.Cone, 9.42f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4487u, HazardShape.Circle, 4.56f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4486u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9558u, HazardShape.Cone, 45.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Gaze(this, 9557u, invertLookAt: false));
    }
}
