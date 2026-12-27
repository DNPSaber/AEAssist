using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestIseultalon;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68695 for duty 'quest_iseultalon' (Territory 0).
/// </summary>
public sealed class QuestIseultalonEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_iseultalon";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestIseultalonEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-289f, -30f), 25f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/Quest/FF15Collab/Iseultalon.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-289f, -30f), 25f));
        b.Oid(0x252Cu, 10, isBoss: true);
        b.SimpleAoe(14607u, HazardShape.Cone, 12f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14603u, HazardShape.Rect, 40f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14605u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 14606u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new TowerComponent(this, 14981u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
    }
}
