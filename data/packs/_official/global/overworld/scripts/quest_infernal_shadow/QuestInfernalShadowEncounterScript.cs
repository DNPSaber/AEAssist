using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestInfernalShadow;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70334 for duty 'quest_infernal_shadow' (Territory 0).
/// </summary>
public sealed class QuestInfernalShadowEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_infernal_shadow";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestInfernalShadowEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/Quest/FF16Collab/InfernalShadow.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x3FE4u, 10, isBoss: true);
        b.SimpleAoe(36052u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35088u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36050u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35038u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(35048u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34792u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35054u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35090u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35080u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35044u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 36051u, 5f));
    }
}
