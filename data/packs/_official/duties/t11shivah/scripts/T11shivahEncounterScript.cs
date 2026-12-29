using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T11shivah;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 79 for duty 't11shivah' (Territory 377).
/// </summary>
public sealed class T11shivahEncounterScript : EcsEncounterModule
{
    public const string Key = "t11shivah";
    public const uint MapTerritoryId = 377u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T11shivahEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T11ShivaH/T11ShivaH.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0xC1Cu, 10, isBoss: true);
        b.StayMoveStatus(604u, StatusFactPolarity.NoMovement);
        b.StayMoveStatus(905u, StatusFactPolarity.NoMovement);
        b.SimpleAoe(2465u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 2466u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 2454u, HazardShape.Cone, 14f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 29u, 6f, durationSec: 3.1f, clearActionId: 2456u));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 2462u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 5));
    }
}
