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
        : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-15f, 19.1f), new Vector2(-11.7f, 18.5f), new Vector2(-9.9f, 13.9f), new Vector2(-5.7f, 16.2f), new Vector2(-3.1f, 14.2f), new Vector2(-1.7f, 11.2f), new Vector2(-1f, 8.1f), new Vector2(-0.7f, 5.2f), new Vector2(-3f, 2.1f), new Vector2(-2.6f, 0f), new Vector2(-0.5f, -2.6f), new Vector2(-1.5f, -4.9f), new Vector2(-1.1f, -8f), new Vector2(-2.1f, -10.8f), new Vector2(-3.9f, -13.3f), new Vector2(-6.4f, -14.8f), new Vector2(-9.1f, -16.3f), new Vector2(-12f, -17.1f), new Vector2(-15f, -17.9f), new Vector2(-18f, -17f), new Vector2(-21.3f, -17.3f), new Vector2(-24.2f, -16f), new Vector2(-26.7f, -14f), new Vector2(-27.7f, -10.6f), new Vector2(-28.3f, -7.7f), new Vector2(-29.3f, -5.2f), new Vector2(-29.7f, -2.6f), new Vector2(-30.1f, 0f), new Vector2(-30.7f, 2.8f), new Vector2(-30f, 5.4f), new Vector2(-28.5f, 7.8f), new Vector2(-26.7f, 9.8f), new Vector2(-25.2f, 12.2f), new Vector2(-23.3f, 14.3f), new Vector2(-21f, 16.5f), new Vector2(-18.3f, 18.5f) }])))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Extreme/Ex2Bismarck/Ex2Bismarck.cs
        b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-15f, 19.1f), new Vector2(-11.7f, 18.5f), new Vector2(-9.9f, 13.9f), new Vector2(-5.7f, 16.2f), new Vector2(-3.1f, 14.2f), new Vector2(-1.7f, 11.2f), new Vector2(-1f, 8.1f), new Vector2(-0.7f, 5.2f), new Vector2(-3f, 2.1f), new Vector2(-2.6f, 0f), new Vector2(-0.5f, -2.6f), new Vector2(-1.5f, -4.9f), new Vector2(-1.1f, -8f), new Vector2(-2.1f, -10.8f), new Vector2(-3.9f, -13.3f), new Vector2(-6.4f, -14.8f), new Vector2(-9.1f, -16.3f), new Vector2(-12f, -17.1f), new Vector2(-15f, -17.9f), new Vector2(-18f, -17f), new Vector2(-21.3f, -17.3f), new Vector2(-24.2f, -16f), new Vector2(-26.7f, -14f), new Vector2(-27.7f, -10.6f), new Vector2(-28.3f, -7.7f), new Vector2(-29.3f, -5.2f), new Vector2(-29.7f, -2.6f), new Vector2(-30.1f, 0f), new Vector2(-30.7f, 2.8f), new Vector2(-30f, 5.4f), new Vector2(-28.5f, 7.8f), new Vector2(-26.7f, 9.8f), new Vector2(-25.2f, 12.2f), new Vector2(-23.3f, 14.3f), new Vector2(-21f, 16.5f), new Vector2(-18.3f, 18.5f) }])));
        b.Oid(0xEECu, 10, isBoss: true);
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
        ActivatePersistentComponent(new CleaveComponent(this, 4033u, HazardShape.Cone, 12.5f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0xEF5u], originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 4031u, HazardShape.Cone, 12.5f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0xEF4u], originAtTarget: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 4705u, 12f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
    }
}
