using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestGreaterBehemoth;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70969 for duty 'quest_greater_behemoth' (Territory 0).
/// </summary>
public sealed class QuestGreaterBehemothEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_greater_behemoth";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestGreaterBehemothEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(121f, -428f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/MSQ/WhereWeCallHome.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(121f, -428f), 20f));
        b.Oid(0x4B4Du, 10, isBoss: true);
        b.SimpleAoe(46829u, HazardShape.Cone, 40f, 1.178f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46818u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 46834u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4B4Eu], priority: 10));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 46832u, 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 46830u, HazardShape.Cone, 20f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 46831u, HazardShape.Cone, 20f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
        ActivatePersistentComponent(new StackWithCastComponent(this, 46833u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 46827u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 18));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 46828u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 11));
    }
}
