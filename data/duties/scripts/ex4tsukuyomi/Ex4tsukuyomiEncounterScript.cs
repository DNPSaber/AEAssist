using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex4tsukuyomi;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 538 for duty 'ex4tsukuyomi' (Territory 779).
/// </summary>
public sealed class Ex4tsukuyomiEncounterScript : EcsEncounterModule
{
    public const string Key = "ex4tsukuyomi";
    public const uint MapTerritoryId = 779u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex4tsukuyomiEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Extreme/Ex4Tsukuyomi/Ex4Tsukuyomi.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x2211u, 10, isBoss: true);
        b.SimpleAoe(11227u, HazardShape.Cone, 43.25f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11226u, HazardShape.Cone, 43.25f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11217u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11220u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11222u, HazardShape.Donut, 15f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 11196u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 11197u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 11472u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 11214u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 11224u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 11439u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 11207u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 11194u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11206u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x223Du, 0x223Eu, 0x223Fu, 0x2240u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2237u, 0x2238u, 0x2239u, 0x223Au], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 18.25f, 0.524f, actionId: 11195u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 18.25f, 0.524f, actionId: 11954u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }
}
