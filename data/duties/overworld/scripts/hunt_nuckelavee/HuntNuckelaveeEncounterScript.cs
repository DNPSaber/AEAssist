using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntNuckelavee;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_nuckelavee' (Territory 0).
/// </summary>
public sealed class HuntNuckelaveeEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_nuckelavee";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntNuckelaveeEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/Nuckelavee.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x288Fu, 10, isBoss: true);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 16964u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 16965u, 5f));
    }
}
