using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestAnAntidoteForAnarchy;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70365 for duty 'quest_an_antidote_for_anarchy' (Territory 0).
/// </summary>
public sealed class QuestAnAntidoteForAnarchyEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_an_antidote_for_anarchy";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestAnAntidoteForAnarchyEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-5.65f, -84.73f), 14.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/Role/AnAntidoteForAnarchy.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-5.65f, -84.73f), 14.5f));
        b.Oid(0x4257u, 10, isBoss: true);
        b.SimpleAoe(37619u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37612u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37625u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37617u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37624u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37604u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37600u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37611u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37629u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 37609u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 2013885u, dropActionId: 0u));
        ActivatePersistentComponent(new StackWithCastComponent(this, 37630u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 37627u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
        ActivatePersistentComponent(new MisdirectionComponent(this, 1422u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 37614u, 6f));
    }
}
