using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.FateChi;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1855 for duty 'fate_chi' (Territory 0).
/// </summary>
public sealed class FateChiEncounterScript : EcsEncounterModule
{
    public const string Key = "fate_chi";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public FateChiEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(650f, 0f), 29.5f, 29.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/FATE/Chi.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(650f, 0f), 29.5f, 29.5f));
        b.Oid(0x34CBu, 10, isBoss: true);
        b.SimpleAoe(25966u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(25968u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(25959u, HazardShape.Cone, 45f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26523u, HazardShape.Cone, 45f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(25962u, HazardShape.Cone, 45f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26524u, HazardShape.Cone, 45f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(25953u, HazardShape.Donut, 60f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(25954u, HazardShape.Rect, 120f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(25173u, HazardShape.Rect, 120f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 25969u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 25972u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }
}
