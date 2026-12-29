using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A7nquickthinx;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 138 for duty 'a7nquickthinx' (Territory 522).
/// </summary>
public sealed class A7nquickthinxEncounterScript : EcsEncounterModule
{
    public const string Key = "a7nquickthinx";
    public const uint MapTerritoryId = 522u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A7nquickthinxEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 29.5f, 29.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Raid/A7NQuickthinx/A7NQuickthinx.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 29.5f, 29.5f));
        b.Oid(0x1505u, 10, isBoss: true);
        b.SimpleAoe(5613u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5566u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 5815u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 5615u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 3821u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 5812u, HazardShape.Rect, 8.1f, 2.5f, activeOnlyDuringCast: false, enemyOids: [0x1506u], originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 41u, 6f, durationSec: 9.3f, clearActionId: 5567u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 64f, 3f, actionId: 5614u, iconId: 24u, tetherId: 0u, isTankBuster: false));
    }
}
