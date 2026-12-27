using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntOkina;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_okina' (Territory 0).
/// </summary>
public sealed class HuntOkinaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_okina";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntOkinaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Hunt/RankS/Okina.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x1AB1u, 10, isBoss: true);
        b.SimpleAoe(7993u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7995u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7996u, HazardShape.Donut, 60f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7991u, HazardShape.Cone, 25f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 7992u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 7994u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 7993u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 7995u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
