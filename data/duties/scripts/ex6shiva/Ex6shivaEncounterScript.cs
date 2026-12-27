using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex6shiva;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 80 for duty 'ex6shiva' (Territory 378).
/// </summary>
public sealed class Ex6shivaEncounterScript : EcsEncounterModule
{
    public const string Key = "ex6shiva";
    public const uint MapTerritoryId = 378u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex6shivaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Extreme/Ex6Shiva/Ex6Shiva.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0xD01u, 10, isBoss: true);
        b.StayMoveStatus(604u, StatusFactPolarity.NoMovement);
        b.SimpleAoe(3049u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 3043u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 2466u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD03u, 0xD02u], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 52f, 2f, actionId: 3040u, iconId: 26u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 3042u, 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 3051u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 5));
    }
}
