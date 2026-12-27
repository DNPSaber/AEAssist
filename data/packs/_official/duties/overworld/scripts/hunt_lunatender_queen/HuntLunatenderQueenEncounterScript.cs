using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntLunatenderQueen;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_lunatender_queen' (Territory 0).
/// </summary>
public sealed class HuntLunatenderQueenEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_lunatender_queen";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntLunatenderQueenEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/LunatenderQueen.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35DFu, 10, isBoss: true);
        b.SimpleAoe(27371u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27370u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27366u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27365u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27364u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 27367u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Gaze(this, 27369u, invertLookAt: true));
        ActivatePersistentComponent(new Gaze(this, 27363u, invertLookAt: false));
    }
}
