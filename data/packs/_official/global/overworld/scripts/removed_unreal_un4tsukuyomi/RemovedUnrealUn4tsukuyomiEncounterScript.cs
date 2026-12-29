using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.RemovedUnrealUn4tsukuyomi;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1067 for duty 'removed_unreal_un4tsukuyomi' (Territory 0).
/// </summary>
public sealed class RemovedUnrealUn4tsukuyomiEncounterScript : EcsEncounterModule
{
    public const string Key = "removed_unreal_un4tsukuyomi";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public RemovedUnrealUn4tsukuyomiEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Unreal/Un4Tsukuyomi/Un4Tsukuyomi.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x4A79u, 10, isBoss: true);
        b.SimpleAoe(45391u, HazardShape.Cone, 43.25f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45390u, HazardShape.Cone, 43.25f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45381u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45384u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45408u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45386u, HazardShape.Donut, 15f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 45360u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 45361u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45406u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 45378u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45388u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45404u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45371u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45358u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45370u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4A84u, 0x4A85u, 0x4A86u, 0x4A87u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4A7Eu, 0x4A7Fu, 0x4A80u, 0x4A81u], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 18.25f, 0.524f, actionId: 45418u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 18.25f, 0.524f, actionId: 45359u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }
}
