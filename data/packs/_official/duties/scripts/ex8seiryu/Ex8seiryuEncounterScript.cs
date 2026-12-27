using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex8seiryu;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 638 for duty 'ex8seiryu' (Territory 825).
/// </summary>
public sealed class Ex8seiryuEncounterScript : EcsEncounterModule
{
    public const string Key = "ex8seiryu";
    public const uint MapTerritoryId = 825u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex8seiryuEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Extreme/Ex8Seiryu/Ex8Seiryu.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x25ECu, 10, isBoss: true);
        b.SimpleAoe(14328u, HazardShape.DonutSector, 45f, 20f, 0.262f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14317u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15393u, HazardShape.Rect, 62.7f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14312u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14314u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14302u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14275u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14291u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 14324u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14281u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 169u, 5f, durationSec: 6.1f, clearActionId: 14301u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 82.6f, 2.5f, actionId: 14321u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        ActivatePersistentComponent(new TetherComponent(this, 57u, TetherMechanicKind.StretchTether, distanceYalms: 25f));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 14320u, lengthYalms: 83f, halfWidthYalms: 2.5f, durationSec: 5.9f, castActionId: 14319u));
        ActivatePersistentComponent(new TetherComponent(this, 14318u, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x25F1u, 0x25F2u], priority: 10));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 14306u, HazardShape.Rect, 50.5f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 9, riskyWithSecondsLeft: 18f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 14307u, HazardShape.Rect, 50.5f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 9, riskyWithSecondsLeft: 18f));
    }
}
