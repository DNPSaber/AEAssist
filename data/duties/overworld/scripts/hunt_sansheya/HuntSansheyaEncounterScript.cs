using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntSansheya;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_sansheya' (Territory 0).
/// </summary>
public sealed class HuntSansheyaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_sansheya";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntSansheyaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankS/Sansheya.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x43DDu, 10, isBoss: true);
        b.StayMoveStatus(4140u, StatusFactPolarity.Pyretic);
        b.SimpleAoe(39283u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39284u, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39288u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39295u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 39296u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 3f, actionId: 39285u, iconId: 0u, tetherId: 0u, isTankBuster: false));
    }
}
