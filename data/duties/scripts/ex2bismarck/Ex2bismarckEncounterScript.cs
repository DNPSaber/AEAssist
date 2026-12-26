using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex2bismarck;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 89 for duty 'ex2bismarck' (Territory 447).
/// </summary>
public sealed class Ex2bismarckEncounterScript : EcsEncounterModule
{
    public const string Key = "ex2bismarck";
    public const uint MapTerritoryId = 447u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex2bismarckEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-15.6f, 0.6f), 15.1f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Extreme/Ex2Bismarck/Ex2Bismarck.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-15.6f, 0.6f), 15.1f));
        b.Oid(0xEECu, 10, isBoss: true);
        b.SimpleAoe(4033u, HazardShape.Cone, 12.5f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(4031u, HazardShape.Cone, 12.5f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(4069u, HazardShape.Donut, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4025u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4027u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4030u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4028u, HazardShape.Rect, 30f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4070u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4071u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4035u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 4029u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 4010u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 4918u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0xEF2u, 0xEF3u, 0xEF4u, 0xEF5u, 0x1145u, 0x1146u], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4.5f, entityDataId: 3830u, dropActionId: 0u));
        ActivatePersistentComponent(new KnockbackComponent(this, 4705u, 12f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
    }
}
