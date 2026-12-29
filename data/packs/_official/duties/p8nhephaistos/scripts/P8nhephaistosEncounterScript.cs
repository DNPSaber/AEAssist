using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P8nhephaistos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 883 for duty 'p8nhephaistos' (Territory 1087).
/// </summary>
public sealed class P8nhephaistosEncounterScript : EcsEncounterModule
{
    public const string Key = "p8nhephaistos";
    public const uint MapTerritoryId = 1087u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P8nhephaistosEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P8NHephaistos/P8NHephaistos.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x3AC5u, 10, isBoss: true);
        b.SimpleAoe(28631u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30975u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30968u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30961u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30959u, HazardShape.Rect, 14f, 21f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30958u, HazardShape.Rect, 42f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 31147u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30987u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30981u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30974u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 30973u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 2.5f, actionId: 30984u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30983u, 6f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3AC8u], priority: 10));
    }
}
