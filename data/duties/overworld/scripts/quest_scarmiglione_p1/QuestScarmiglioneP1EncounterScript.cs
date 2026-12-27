using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestScarmiglioneP1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70130 for duty 'quest_scarmiglione_p1' (Territory 0).
/// </summary>
public sealed class QuestScarmiglioneP1EncounterScript : EcsEncounterModule
{
    public const string Key = "quest_scarmiglione_p1";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestScarmiglioneP1EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, -148f), 19.426f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/MSQ/WhereEverythingBegins/P1.cs
        // BMR arena: 36-gon r=19.5*cos(pi/36) centered at (0,-148) plus two small door tabs at z=-129.2/-166.8.
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -148f), 19.426f));
        b.Oid(0x39B3u, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 30025u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30023u, 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 30021u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 5));
    }
}
