using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestWorthyOfHisBack;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69968 for duty 'quest_worthy_of_his_back' (Territory 0).
/// </summary>
public sealed class QuestWorthyOfHisBackEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_worthy_of_his_back";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestWorthyOfHisBackEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-630f, 72f), 24.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/MSQ/WorthyOfHisBack.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-630f, 72f), 24.5f));
        b.Oid(0x342Cu, 10, isBoss: true);
        b.SimpleAoe(28392u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28116u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(25616u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(25602u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28466u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28376u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(25595u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 25619u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 25615u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 25597u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x342Fu, 0x3864u], priority: 10));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 25621u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 7));
        ActivatePersistentComponent(new KnockbackComponent(this, 25619u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new ChasingAoeComponent(this, 25617u, 25618u, 5f, intervalSec: 2.1f, numHits: 5, iconId: 197u, tetherId: 0u, initialDelaySec: 0f, moveDistanceYalms: 5f, shape: HazardShape.Circle, param2: 0f));
    }
}
