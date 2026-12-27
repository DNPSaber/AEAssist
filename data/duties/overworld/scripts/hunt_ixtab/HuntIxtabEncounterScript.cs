using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntIxtab;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_ixtab' (Territory 0).
/// </summary>
public sealed class HuntIxtabEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_ixtab";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntIxtabEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankS/Ixtab.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2838u, 10, isBoss: true);
        b.SimpleAoe(17846u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17845u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 17847u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 18077u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 17849u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 18072u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 38.24f, 1.047f, actionId: 17847u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 17844u, 10f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 17848u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }
}
