using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestYxtlilton;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68806 for duty 'quest_yxtlilton' (Territory 0).
/// </summary>
public sealed class QuestYxtliltonEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_yxtlilton";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestYxtliltonEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-120f, -770f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Role/TheLostAndTheFound/Yxtlilton.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-120f, -770f), 20f));
        b.Oid(0x29B0u, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 17010u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 17014u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
