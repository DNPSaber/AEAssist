using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntArchAethereater;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 3 for duty 'hunt_arch_aethereater' (Territory 0).
/// </summary>
public sealed class HuntArchAethereaterEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_arch_aethereater";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntArchAethereaterEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankS/ArchAethereater.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x4544u, 10, isBoss: true);
        b.SimpleAoe(39829u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39837u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39838u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39830u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39516u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.StayMoveStatus(4142u, StatusFactPolarity.Freezing);
        b.StayMoveStatus(4141u, StatusFactPolarity.Pyretic);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39840u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39512u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39511u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39839u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 39515u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
