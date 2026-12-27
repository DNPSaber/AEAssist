using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestImmaculateWarrior;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68814 for duty 'quest_immaculate_warrior' (Territory 0).
/// </summary>
public sealed class QuestImmaculateWarriorEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_immaculate_warrior";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestImmaculateWarriorEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-247f, 688.5f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Role/CourageBornOfFear.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-247f, 688.5f), 19.5f));
        b.Oid(0x29E1u, 10, isBoss: true);
        b.SimpleAoe(17211u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17082u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17095u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17230u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17335u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17207u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17088u, HazardShape.Cone, 8.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 17189u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 17323u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 17087u, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 0u, dropActionId: 17188u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 0u, iconId: 23u, tetherId: 0u, isTankBuster: false));
    }
}
