using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T05nidhogg;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 169 for duty 't05nidhogg' (Territory 559).
/// </summary>
public sealed class T05nidhoggEncounterScript : EcsEncounterModule
{
    public const string Key = "t05nidhogg";
    public const uint MapTerritoryId = 559u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T05nidhoggEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 21f, 21f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Trial/T05Nidhogg/T05Nidhogg.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 21f, 21f));
        b.Oid(0x16DFu, 10, isBoss: true);
        b.SimpleAoe(6318u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6317u, HazardShape.Rect, 50.5f, 8.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6312u, HazardShape.Rect, 64.7f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6307u, HazardShape.Cone, 8.4f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6304u, HazardShape.Rect, 62.5f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6303u, HazardShape.Rect, 28.5f, 31f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6302u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6300u, HazardShape.Rect, 92f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 6313u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2007132u, dropActionId: 0u));
        ActivatePersistentComponent(new StackWithCastComponent(this, 6315u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 76u, 8f, durationSec: 5.1f, clearActionId: 6311u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x16E6u, 0x16E5u, 0x16E4u], priority: 10));
        ActivatePersistentComponent(new CleaveComponent(this, 6314u, HazardShape.Cone, 12.7f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 6306u, HazardShape.Cone, 12f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x16E4u], originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 6305u, HazardShape.Cone, 12.9f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x16E5u], originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 6298u, HazardShape.Cone, 22f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
