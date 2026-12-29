using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07zurvan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 223 for duty 't07zurvan' (Territory 637).
/// </summary>
public sealed class T07zurvanEncounterScript : EcsEncounterModule
{
    public const string Key = "t07zurvan";
    public const uint MapTerritoryId = 637u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07zurvanEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Trial/T07Zurvan/T07Zurvan.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x1996u, 10, isBoss: true);
        b.SimpleAoe(7741u, HazardShape.Rect, 55.3f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7732u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7725u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7723u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7714u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(7715u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(7711u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 7735u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 7731u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2007718u, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2007717u, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2007716u, dropActionId: 0u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 44u, 12f, durationSec: 5.1f, clearActionId: 7716u));
        ActivatePersistentComponent(new CleaveComponent(this, 7737u, HazardShape.Circle, 5f, 0f, activeOnlyDuringCast: false, enemyOids: [0x1997u], originAtTarget: true));
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 7717u, 7f, durationSec: 5.2f));
        ActivatePersistentComponent(new CleaveComponent(this, 7738u, HazardShape.Cone, 35.3f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x1997u], originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 7744u, HazardShape.Cone, 37.4f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
