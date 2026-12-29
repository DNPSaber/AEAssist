using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A12nalexanderprime;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 189 for duty 'a12nalexanderprime' (Territory 583).
/// </summary>
public sealed class A12nalexanderprimeEncounterScript : EcsEncounterModule
{
    public const string Key = "a12nalexanderprime";
    public const uint MapTerritoryId = 583u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A12nalexanderprimeEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 26f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Raid/A12NAlexanderPrime/A12NAlexanderPrime.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 26f));
        b.Oid(0x180Eu, 10, isBoss: true);
        b.SimpleAoe(6891u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6893u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6887u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2007499u, dropActionId: 0u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 0u, iconId: 0u, tetherId: 54u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 6898u, 4f, durationSec: 9.1f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 30u, 4f, durationSec: 5.1f, clearActionId: 6889u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 6884u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new CleaveComponent(this, 6883u, HazardShape.Cone, 25f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
