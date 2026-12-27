using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestSophrosyne2;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68808 for duty 'quest_sophrosyne_2' (Territory 0).
/// </summary>
public sealed class QuestSophrosyne2EncounterScript : EcsEncounterModule
{
    public const string Key = "quest_sophrosyne_2";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestSophrosyne2EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-651.8f, -127.25f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Role/TheSoulOfTemperance.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-651.8f, -127.25f), 20f));
        b.Oid(0x29CEu, 10, isBoss: true);
        b.SimpleAoe(17604u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16909u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15603u, HazardShape.Rect, 60f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15604u, HazardShape.Donut, 12f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15928u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16911u, HazardShape.Rect, 40.5f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 17547u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 2f, actionId: 17548u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 17322u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
