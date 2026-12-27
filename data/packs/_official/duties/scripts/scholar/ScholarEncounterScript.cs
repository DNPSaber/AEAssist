using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Scholar;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 265 for duty 'scholar' (Territory 722).
/// </summary>
public sealed class ScholarEncounterScript : EcsEncounterModule
{
    public const string Key = "scholar";
    public const uint MapTerritoryId = 722u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public ScholarEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(232.3f, 407.7f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/Scholar/OurUnsungHeroes.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(232.3f, 407.7f), 20f));
        b.Oid(0x1CAFu, 10, isBoss: true);
        b.SimpleAoe(8635u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4366u, HazardShape.Cone, 50.8f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5604u, HazardShape.Cone, 42.7f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 8637u, 6f, durationSec: 5.15f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 71u, 10f, durationSec: 5.15f, clearActionId: 8636u));
    }
}
