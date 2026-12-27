using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.FateDarkscale3;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 870 for duty 'fate_darkscale3' (Territory 0).
/// </summary>
public sealed class FateDarkscale3EncounterScript : EcsEncounterModule
{
    public const string Key = "fate_darkscale3";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public FateDarkscale3EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-218.016f, -684.318f), 40f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/FATE/Darkscale3.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-218.016f, -684.318f), 40f));
        b.Oid(0x12BBu, 10, isBoss: true);
        b.SimpleAoe(5045u, HazardShape.Circle, 22.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5042u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 0u, statusId: 350u, severity: 2, hintCode: "invincible");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 5044u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1351u], priority: 10));
    }
}
