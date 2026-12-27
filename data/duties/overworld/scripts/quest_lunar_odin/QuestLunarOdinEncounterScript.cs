using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestLunarOdin;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69602 for duty 'quest_lunar_odin' (Territory 0).
/// </summary>
public sealed class QuestLunarOdinEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_lunar_odin";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestLunarOdinEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(146.5f, 84.5f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/DeathUntoDawn/P2LunarOdin.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(146.5f, 84.5f), 20f));
        b.Oid(0x3200u, 10, isBoss: true);
        b.SimpleAoe(24032u, HazardShape.Rect, 70f, 19.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24034u, HazardShape.Rect, 70f, 19.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24030u, HazardShape.Rect, 50f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24698u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 24026u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 24025u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 10f, 0f, actionId: 24029u, iconId: 189u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3218u], priority: 10));
    }
}
