using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntBoneCrawler;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_bone_crawler' (Territory 0).
/// </summary>
public sealed class HuntBoneCrawlerEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_bone_crawler";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntBoneCrawlerEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Hunt/RankS/BoneCrawler.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x1AB5u, 10, isBoss: true);
        b.SimpleAoe(7918u, HazardShape.Cone, 18.2f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7919u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7922u, HazardShape.Rect, 20f, 6f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(7921u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(7920u, HazardShape.Cone, 11.2f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7924u, HazardShape.Cone, 14.2f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 7919u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
