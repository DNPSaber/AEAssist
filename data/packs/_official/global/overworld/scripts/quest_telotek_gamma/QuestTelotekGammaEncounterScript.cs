using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestTelotekGamma;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69602 for duty 'quest_telotek_gamma' (Territory 0).
/// </summary>
public sealed class QuestTelotekGammaEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_telotek_gamma";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestTelotekGammaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, -180f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/DeathUntoDawn/P1TelotekGamma.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -180f), 20f));
        b.Oid(0x3376u, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 24843u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 24845u, 6f));
    }
}
