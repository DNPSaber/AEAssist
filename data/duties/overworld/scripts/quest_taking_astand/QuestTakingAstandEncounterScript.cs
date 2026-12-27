using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestTakingAstand;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70438 for duty 'quest_taking_astand' (Territory 0).
/// </summary>
public sealed class QuestTakingAstandEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_taking_astand";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestTakingAstandEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(500f, -175f), 24.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/MSQ/TakingAStand.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(500f, -175f), 24.5f));
        b.Oid(0x4211u, 10, isBoss: true);
        b.SimpleAoe(37111u, HazardShape.Rect, 45f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37110u, HazardShape.Rect, 45f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37113u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37115u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37802u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37092u, HazardShape.Cone, 45f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37090u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37091u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 37117u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 5));
        ActivatePersistentComponent(new TowerComponent(this, 36416u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
    }
}
