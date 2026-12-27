using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestLahabrea;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70058 for duty 'quest_lahabrea' (Territory 0).
/// </summary>
public sealed class QuestLahabreaEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_lahabrea";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestLahabreaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-704f, 480f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Quest/MSQ/TheUltimateWeapon.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-704f, 480f), 20f));
        b.Oid(0x3933u, 10, isBoss: true);
        b.SimpleAoe(29762u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29337u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29760u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29335u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29331u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29329u, HazardShape.Circle, 1f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 29340u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 29327u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 29758u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 29756u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2012984u, dropActionId: 0u));
    }
}
