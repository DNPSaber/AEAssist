using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestEndwalker;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70000 for duty 'quest_endwalker' (Territory 0).
/// </summary>
public sealed class QuestEndwalkerEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_endwalker";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestEndwalkerEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/MSQ/Endwalker/Endwalker.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f));
        b.Oid(0x3364u, 10, isBoss: true);
        b.SimpleAoe(26966u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26933u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26963u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26931u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26962u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26919u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26957u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26952u, HazardShape.Donut, 30f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26948u, HazardShape.Rect, 20f, 1f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26938u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26923u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26921u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 26940u, 25f, isRadial: false, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new Gaze(this, 26968u, invertLookAt: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26964u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26929u, HazardShape.Cone, 50f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2004237u, dropActionId: 0u, inverted: true));
        ActivatePersistentComponent(new KnockbackComponent(this, 26918u, 25f, isRadial: false, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26956u, HazardShape.Cone, 50f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
    }
}
