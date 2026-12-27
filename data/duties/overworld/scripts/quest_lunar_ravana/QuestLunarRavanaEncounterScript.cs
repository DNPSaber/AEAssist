using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestLunarRavana;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69602 for duty 'quest_lunar_ravana' (Territory 0).
/// </summary>
public sealed class QuestLunarRavanaEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_lunar_ravana";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestLunarRavanaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-144f, 83f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/DeathUntoDawn/P3LunarRavana.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-144f, 83f), 20f));
        b.Oid(0x3201u, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 24046u, HazardShape.Cross, 80f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new DirectionalParryComponent(this, 680u));
    }
}
