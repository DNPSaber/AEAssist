using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestAfatherFirst;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70419 for duty 'quest_afather_first' (Territory 0).
/// </summary>
public sealed class QuestAfatherFirstEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_afather_first";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestAfatherFirstEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 49f), 14.55f, 19.5f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/MSQ/AFatherFirst.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 49f), 14.55f, 19.5f, 0f));
        b.Oid(0x4176u, 10, isBoss: true);
        b.SimpleAoe(39135u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38819u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36407u, HazardShape.Cone, 30f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36417u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36413u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36414u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TowerComponent(this, 36420u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TowerComponent(this, 38817u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002331u, dropActionId: 0u));
    }
}
