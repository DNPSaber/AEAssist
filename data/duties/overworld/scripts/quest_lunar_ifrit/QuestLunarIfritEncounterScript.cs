using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestLunarIfrit;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69602 for duty 'quest_lunar_ifrit' (Territory 0).
/// </summary>
public sealed class QuestLunarIfritEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_lunar_ifrit";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestLunarIfritEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/DeathUntoDawn/P4LunarIfrit.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x3202u, 10, isBoss: true);
        b.SimpleAoe(24057u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 24062u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 24059u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 24058u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 24046u, HazardShape.Cross, 80f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3205u], priority: 10));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 24054u, HazardShape.Rect, 49f, 9f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 3));
    }
}
