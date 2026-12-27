using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntYilan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_yilan' (Territory 0).
/// </summary>
public sealed class HuntYilanEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_yilan";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntYilanEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/Yilan.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35BFu, 10, isBoss: true);
        b.SimpleAoe(27234u, HazardShape.Cone, 10f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27233u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 27232u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ForcedMarchComponent(this, 1958u, backwardStatusId: 1959u, leftStatusId: 1960u, rightStatusId: 1961u, marchDistanceYalms: 12f));
    }
}
