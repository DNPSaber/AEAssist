using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntTarchia;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_tarchia' (Territory 0).
/// </summary>
public sealed class HuntTarchiaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_tarchia";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntTarchiaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankS/Tarchia.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2873u, 10, isBoss: true);
        b.SimpleAoe(18030u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18023u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18027u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18026u, HazardShape.Cone, 17f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18028u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 18031u, statusId: 0u, severity: 3, hintCode: "raidwide");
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
