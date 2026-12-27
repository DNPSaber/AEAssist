using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.RemovedUnrealUn4zurvan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 951 for duty 'removed_unreal_un4zurvan' (Territory 0).
/// </summary>
public sealed class RemovedUnrealUn4zurvanEncounterScript : EcsEncounterModule
{
    public const string Key = "removed_unreal_un4zurvan";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public RemovedUnrealUn4zurvanEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Unreal/Un4Zurvan/Un4Zurvan.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x3F66u, 10, isBoss: true);
        b.SimpleAoe(34136u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34146u, HazardShape.Cone, 55.27f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34148u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34147u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34157u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34150u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 34175u, HazardShape.Cone, 37.44f, 0.785f, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 34169u, HazardShape.Cone, 37.44f, 0.785f, originAtTarget: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2007717u, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2007718u, dropActionId: 0u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3F69u], priority: 10));
        ActivatePersistentComponent(new Gaze(this, 34159u, invertLookAt: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3F6Cu], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3F6Bu], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3F6Au], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2007716u, dropActionId: 0u));
        var wc_34171 = new WildChargeComponent(this, 34171u, 5f, lengthYalms: 50f, iconId: 0u);
        wc_34171.SetPlayerRole(0, WildChargePlayerRole.Target);
        wc_34171.SetPlayerRole(1, WildChargePlayerRole.Share);
        ActivatePersistentComponent(wc_34171);
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 55.27f, 5f, actionId: 34172u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new CleaveComponent(this, 34168u, HazardShape.Circle, 5f, 0f, enemyOids: [0x3F67u], originAtTarget: true));
    }
}
