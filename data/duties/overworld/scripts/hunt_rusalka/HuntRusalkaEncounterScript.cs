using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntRusalka;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_rusalka' (Territory 0).
/// </summary>
public sealed class HuntRusalkaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_rusalka";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntRusalkaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/Rusalka.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2853u, 10, isBoss: true);
        b.SimpleAoe(17368u, HazardShape.Rect, 12f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17363u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 17366u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
    }
}
