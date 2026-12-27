using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestWarriorOfDarkness;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 67885 for duty 'quest_warrior_of_darkness' (Territory 0).
/// </summary>
public sealed class QuestWarriorOfDarknessEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_warrior_of_darkness";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestWarriorOfDarknessEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Quest/MSQ/OneLifeOneWorld.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f));
        b.Oid(0x17CDu, 10, isBoss: true);
        b.SimpleAoe(6690u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6692u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6691u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6685u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6684u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6683u, HazardShape.Cone, 7f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 0u, dropActionId: 0u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 6686u, iconId: 23u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x17CEu, 0x17CFu, 0x17D0u, 0x17D1u], priority: 10));
    }
}
