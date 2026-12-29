using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntStarcrier;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_starcrier' (Territory 0).
/// </summary>
public sealed class HuntStarcrierEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_starcrier";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntStarcrierEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankA/Starcrier.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x41FCu, 10, isBoss: true);
        b.SimpleAoe(37305u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37039u, HazardShape.Donut, 25f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37038u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37163u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new MisdirectionComponent(this, 1422u));
    }
}
