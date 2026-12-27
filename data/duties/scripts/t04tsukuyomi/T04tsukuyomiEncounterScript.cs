using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04tsukuyomi;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 537 for duty 't04tsukuyomi' (Territory 778).
/// </summary>
public sealed class T04tsukuyomiEncounterScript : EcsEncounterModule
{
    public const string Key = "t04tsukuyomi";
    public const uint MapTerritoryId = 778u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T04tsukuyomiEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Trial/T04Tsukuyomi/T04Tsukuyomi.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x2210u, 10, isBoss: true);
        b.SimpleAoe(11258u, HazardShape.Cone, 70f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11257u, HazardShape.Cone, 70f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11379u, HazardShape.Donut, 16f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11437u, HazardShape.Cone, 39f, 0.654f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11436u, HazardShape.Cone, 39f, 0.654f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11239u, HazardShape.Cone, 70f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 11243u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 11897u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 11256u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 11440u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 11246u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 11234u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2244u, 0x2245u, 0x224Bu, 0x224Au, 0x2246u, 0x2247u], priority: 10));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 11238u, lengthYalms: 70f, halfWidthYalms: 4f, durationSec: 5f, castActionId: 11441u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2242u], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 15f, 0.654f, actionId: 11955u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 15f, 0.654f, actionId: 11235u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11245u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 7));
    }
}
