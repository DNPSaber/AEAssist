using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestDreamsOfAnewDayP2;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70359 for duty 'quest_dreams_of_anew_day_p2' (Territory 0).
/// </summary>
public sealed class QuestDreamsOfAnewDayP2EncounterScript : EcsEncounterModule
{
    public const string Key = "quest_dreams_of_anew_day_p2";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestDreamsOfAnewDayP2EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-757f, -719f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/Role/DreamsOfANewDay.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-757f, -719f), 19.5f));
        b.Oid(0x44A1u, 10, isBoss: true);
        b.SimpleAoe(39035u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39044u, HazardShape.Cone, 20f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 39045u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 39032u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39047u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.InterceptTether,
            actionId: 39052u, tanksOnlyIntercept: false, durationSec: 8f)
        { ProtectedTargetDataId = 0x447Du });
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 39042u, 5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 39040u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 10));
        ActivatePersistentComponent(new TowerComponent(this, 39037u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new StackWithCastComponent(this, 39041u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
