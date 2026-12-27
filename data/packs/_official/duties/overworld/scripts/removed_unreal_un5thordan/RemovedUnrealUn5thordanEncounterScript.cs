using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.RemovedUnrealUn5thordan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 963 for duty 'removed_unreal_un5thordan' (Territory 0).
/// </summary>
public sealed class RemovedUnrealUn5thordanEncounterScript : EcsEncounterModule
{
    public const string Key = "removed_unreal_un5thordan";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public RemovedUnrealUn5thordanEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Unreal/Un5Thordan/Un5Thordan.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21f));
        b.Oid(0x4071u, 10, isBoss: true);
        b.SimpleAoe(35267u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35263u, HazardShape.Cone, 34.5f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35262u, HazardShape.Cone, 34.8f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35307u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35289u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35284u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 35261u, HazardShape.Cone, 11.8f, 0.785f, originAtTarget: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 35274u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new TowerComponent(this, 35292u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4072u], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 50f, 6f, actionId: 35302u, iconId: 0u, tetherId: 5u, isTankBuster: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004777u, dropActionId: 0u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x407Fu], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4080u], priority: 10));
        var wc_35286 = new WildChargeComponent(this, 35286u, 3f, lengthYalms: 50f, iconId: 0u);
        wc_35286.SetPlayerRole(0, WildChargePlayerRole.Target);
        wc_35286.SetPlayerRole(1, WildChargePlayerRole.Target);
        wc_35286.SetPlayerRole(2, WildChargePlayerRole.ShareNotFirst);
        wc_35286.SetPlayerRole(3, WildChargePlayerRole.Share);
        wc_35286.SetPlayerRole(4, WildChargePlayerRole.Avoid);
        ActivatePersistentComponent(wc_35286);
    }
}
