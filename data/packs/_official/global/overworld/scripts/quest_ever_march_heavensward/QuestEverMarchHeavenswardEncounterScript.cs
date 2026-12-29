using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestEverMarchHeavensward;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69667 for duty 'quest_ever_march_heavensward' (Territory 0).
/// </summary>
public sealed class QuestEverMarchHeavenswardEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ever_march_heavensward";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestEverMarchHeavenswardEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 4f), 19.5f, 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/MSQ/EverMarchHeavensward.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 4f), 19.5f, 19.5f));
        b.Oid(0x35CAu, 10, isBoss: true);
        b.SimpleAoe(26905u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26896u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26892u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26908u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TowerComponent(this, 26900u, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x341Fu], priority: 10));
        ActivatePersistentComponent(new StackWithCastComponent(this, 26903u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26898u, 6f));
    }
}
