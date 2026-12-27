using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestHeroesAndPretenders;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70383 for duty 'quest_heroes_and_pretenders' (Territory 0).
/// </summary>
public sealed class QuestHeroesAndPretendersEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_heroes_and_pretenders";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestHeroesAndPretendersEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(676f, 41f), 14.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/Role/HeroesAndPretenders.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(676f, 41f), 14.5f));
        b.Oid(0x428Au, 10, isBoss: true);
        b.SimpleAoe(37458u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37466u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 37459u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 37463u, 8f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 37464u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
