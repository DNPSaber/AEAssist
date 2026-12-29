using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntLilMurderer;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_lil_murderer' (Territory 0).
/// </summary>
public sealed class HuntLilMurdererEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_lil_murderer";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntLilMurdererEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/LilMurderer.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x28B4u, 10, isBoss: true);
        b.SimpleAoe(17492u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 17491u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 17493u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 17488u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 17493u, 20f));
    }
}
