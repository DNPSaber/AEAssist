using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntSugriva;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_sugriva' (Territory 0).
/// </summary>
public sealed class HuntSugrivaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_sugriva";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntSugrivaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/Sugriva.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35FCu, 10, isBoss: true);
        b.SimpleAoe(27225u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27226u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27224u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27222u, HazardShape.Circle, 17f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27221u, HazardShape.Donut, 30f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27227u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 8f, 1.047f, actionId: 27223u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new StackWithCastComponent(this, 27219u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
