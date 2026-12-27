using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntAglaope;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_aglaope' (Territory 0).
/// </summary>
public sealed class HuntAglaopeEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_aglaope";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntAglaopeEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankS/Aglaope.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x281Eu, 10, isBoss: true);
        b.SimpleAoe(16823u, HazardShape.Rect, 42.4f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16819u, HazardShape.Donut, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18040u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17074u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 18056u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 16825u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 18056u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
