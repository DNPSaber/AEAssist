using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex5nidhogg;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 170 for duty 'ex5nidhogg' (Territory 566).
/// </summary>
public sealed class Ex5nidhoggEncounterScript : EcsEncounterModule
{
    public const string Key = "ex5nidhogg";
    public const uint MapTerritoryId = 566u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex5nidhoggEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 21.5f, 21.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Extreme/Ex5Nidhogg/Ex5Nidhogg.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 21.5f, 21.5f));
        b.Oid(0x15F0u, 10, isBoss: true);
        b.SimpleAoe(6047u, HazardShape.Rect, 62.5f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6045u, HazardShape.Rect, 28.5f, 31f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6042u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6054u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6053u, HazardShape.Cone, 8.4f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6066u, HazardShape.Rect, 64.7f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 6077u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 6068u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 23u, 6f, durationSec: 5.9f, clearActionId: 6043u));
        ActivatePersistentComponent(new CleaveComponent(this, 6037u, HazardShape.Cone, 22f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 6048u, HazardShape.Cone, 12.9f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x15F8u], originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 6051u, HazardShape.Cone, 12f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x15F7u], originAtTarget: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2007360u, dropActionId: 0u));
        ActivatePersistentComponent(new StackWithCastComponent(this, 6061u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 5621u, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2007132u, dropActionId: 0u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 76u, 8f, durationSec: 5.1f, clearActionId: 6062u));
        ActivatePersistentComponent(new CleaveComponent(this, 6069u, HazardShape.Cone, 12.7f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new TowerComponent(this, 6064u, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new StackWithCastComponent(this, 6072u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
