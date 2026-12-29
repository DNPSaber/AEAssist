using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex4barbariccia;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 871 for duty 'ex4barbariccia' (Territory 1072).
/// </summary>
public sealed class Ex4barbaricciaEncounterScript : EcsEncounterModule
{
    public const string Key = "ex4barbariccia";
    public const uint MapTerritoryId = 1072u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex4barbaricciaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Extreme/Ex4Barbariccia/Ex4Barbariccia.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x39CEu, 10, isBoss: true);
        b.SimpleAoe(30085u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30087u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30089u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(30109u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30092u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30093u, HazardShape.Donut, 20f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30102u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30112u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30123u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29717u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30096u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30100u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 1f, entityDataId: 14800u, dropActionId: 0u));
        ActivatePersistentComponent(new CleaveComponent(this, 30065u, HazardShape.Circle, 5f, 0f, activeOnlyDuringCast: false, originAtTarget: true));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30119u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30118u, 5f));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 29571u, iconId: 0u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30110u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30120u, 3f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 29715u, 10f));
        ActivatePersistentComponent(new KnockbackComponent(this, 30113u, 6f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.393f, actionId: 30081u, iconId: 0u, tetherId: 0u, isTankBuster: false));
    }
}
