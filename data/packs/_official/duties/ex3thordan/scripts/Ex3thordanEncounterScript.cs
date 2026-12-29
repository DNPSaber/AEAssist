using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex3thordan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 91 for duty 'ex3thordan' (Territory 448).
/// </summary>
public sealed class Ex3thordanEncounterScript : EcsEncounterModule
{
    public const string Key = "ex3thordan";
    public const uint MapTerritoryId = 448u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex3thordanEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 23.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Extreme/Ex3Thordan/Ex3Thordan.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 23.5f));
        b.Oid(0x1453u, 10, isBoss: true);
        b.SimpleAoe(5252u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5248u, HazardShape.Cone, 34.5f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5247u, HazardShape.Cone, 34.8f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5292u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5274u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 5269u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 5246u, HazardShape.Cone, 11.8f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 5250u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 5259u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new TowerComponent(this, 5277u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1454u], priority: 10));
        ActivatePersistentComponent(new CleaveComponent(this, 5268u, HazardShape.Cone, 10.2f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 5268u, HazardShape.Cone, 10.2f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 50f, 6f, actionId: 5287u, iconId: 0u, tetherId: 5u, isTankBuster: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004777u, dropActionId: 0u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1461u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1462u], priority: 10));
        var wc_5271 = new WildChargeComponent(this, 5271u, 3f, lengthYalms: 50f, iconId: 0u);
        wc_5271.SetPlayerRole(0, WildChargePlayerRole.Target);
        wc_5271.SetPlayerRole(1, WildChargePlayerRole.Target);
        wc_5271.SetPlayerRole(2, WildChargePlayerRole.ShareNotFirst);
        wc_5271.SetPlayerRole(3, WildChargePlayerRole.Share);
        wc_5271.SetPlayerRole(4, WildChargePlayerRole.Avoid);
        ActivatePersistentComponent(wc_5271);
    }
}
