using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestTheFeatOfBrotherhood;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70444 for duty 'quest_the_feat_of_brotherhood' (Territory 0).
/// </summary>
public sealed class QuestTheFeatOfBrotherhoodEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_the_feat_of_brotherhood";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestTheFeatOfBrotherhoodEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(353.5f, 596.4f), 19.75f, 19.75f, -1.353f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/MSQ/TheFeatOfBrotherhood.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(353.5f, 596.4f), 19.75f, 19.75f, -1.353f));
        b.Oid(0x4206u, 10, isBoss: true);
        b.SimpleAoe(37203u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37201u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39298u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37188u, HazardShape.Cone, 30f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37195u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37192u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39305u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 37195u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 37205u, 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 39299u, HazardShape.Rect, 46f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
    }
}
