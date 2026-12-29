using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntKirlirgerTheAbhorrent;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_kirlirger_the_abhorrent' (Territory 0).
/// </summary>
public sealed class HuntKirlirgerTheAbhorrentEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_kirlirger_the_abhorrent";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntKirlirgerTheAbhorrentEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankS/KirlirgerTheAbhorrent.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x452Au, 10, isBoss: true);
        b.SimpleAoe(39524u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39463u, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39465u, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39875u, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39464u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39459u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39484u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39466u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39477u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39473u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39467u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39538u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39877u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39481u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 39480u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
