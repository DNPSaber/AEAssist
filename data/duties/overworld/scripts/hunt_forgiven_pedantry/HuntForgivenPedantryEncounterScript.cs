using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntForgivenPedantry;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_forgiven_pedantry' (Territory 0).
/// </summary>
public sealed class HuntForgivenPedantryEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_forgiven_pedantry";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntForgivenPedantryEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankS/ForgivenPedantry.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x298Au, 10, isBoss: true);
        b.SimpleAoe(17441u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17443u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 17442u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 15f, 1.047f, actionId: 17440u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new Gaze(this, 17955u, invertLookAt: false));
    }
}
