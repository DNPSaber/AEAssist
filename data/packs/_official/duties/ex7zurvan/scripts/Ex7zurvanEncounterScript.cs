using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex7zurvan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 224 for duty 'ex7zurvan' (Territory 638).
/// </summary>
public sealed class Ex7zurvanEncounterScript : EcsEncounterModule
{
    public const string Key = "ex7zurvan";
    public const uint MapTerritoryId = 638u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex7zurvanEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Extreme/Ex7Zurvan/Ex7Zurvan.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x1930u, 10, isBoss: true);
        b.SimpleAoe(7247u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7257u, HazardShape.Cone, 55.27f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7259u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7258u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7268u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7261u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 7743u, HazardShape.Cone, 37.44f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 7280u, HazardShape.Cone, 37.44f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2007717u, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2007718u, dropActionId: 0u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1933u], priority: 10));
        ActivatePersistentComponent(new Gaze(this, 7734u, invertLookAt: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1936u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1935u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1934u], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2007716u, dropActionId: 0u));
        var wc_7282 = new WildChargeComponent(this, 7282u, 5f, lengthYalms: 50f, iconId: 0u);
        wc_7282.SetPlayerRole(0, WildChargePlayerRole.Target);
        wc_7282.SetPlayerRole(1, WildChargePlayerRole.Share);
        ActivatePersistentComponent(wc_7282);
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 55.27f, 5f, actionId: 7283u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new CleaveComponent(this, 7279u, HazardShape.Circle, 5f, 0f, activeOnlyDuringCast: false, enemyOids: [0x1931u], originAtTarget: true));
    }
}
