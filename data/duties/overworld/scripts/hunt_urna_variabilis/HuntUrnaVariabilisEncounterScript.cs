using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntUrnaVariabilis;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_urna_variabilis' (Territory 0).
/// </summary>
public sealed class HuntUrnaVariabilisEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_urna_variabilis";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntUrnaVariabilisEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankA/UrnaVariabilis.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x416Fu, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39116u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39108u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 39115u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
