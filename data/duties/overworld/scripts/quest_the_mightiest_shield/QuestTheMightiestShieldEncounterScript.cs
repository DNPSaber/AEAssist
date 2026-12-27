using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestTheMightiestShield;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70377 for duty 'quest_the_mightiest_shield' (Territory 0).
/// </summary>
public sealed class QuestTheMightiestShieldEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_the_mightiest_shield";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestTheMightiestShieldEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-191f, 72f), 14.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/Role/TheMightiestShield.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-191f, 72f), 14.5f));
        b.Oid(0x43C7u, 10, isBoss: true);
        b.SimpleAoe(38625u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38612u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38600u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38613u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 38742u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 17352u, dropActionId: 0u, moveHintLength: 5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 38607u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2, riskyWithSecondsLeft: 8f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 38608u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2, riskyWithSecondsLeft: 8f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 38609u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2, riskyWithSecondsLeft: 8f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 38610u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2, riskyWithSecondsLeft: 8f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 39006u, 6f));
        ActivatePersistentComponent(new DirectionalParryComponent(this, 4036u));
    }
}
