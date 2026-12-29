using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntAtticusThePrimogenitor;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_atticus_the_primogenitor' (Territory 0).
/// </summary>
public sealed class HuntAtticusThePrimogenitorEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_atticus_the_primogenitor";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntAtticusThePrimogenitorEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankS/AtticusThePrimogenitor.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x416Du, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39014u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 39012u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 39013u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
