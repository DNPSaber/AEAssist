using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestBovian;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69162 for duty 'quest_bovian' (Territory 0).
/// </summary>
public sealed class QuestBovianEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_bovian";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestBovianEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-440f, -691f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Role/NyelbertsLament.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-440f, -691f), 20f));
        b.Oid(0x2977u, 10, isBoss: true);
        b.SimpleAoe(16595u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 16598u, lengthYalms: 42f, halfWidthYalms: 2.5f, durationSec: 5.1f, castActionId: 16599u));
    }
}
