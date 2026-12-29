using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestZenosP2;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68721 for duty 'quest_zenos_p2' (Territory 0).
/// </summary>
public sealed class QuestZenosP2EncounterScript : EcsEncounterModule
{
    public const string Key = "quest_zenos_p2";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestZenosP2EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(233f, -93.25f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/ARequiemForHeroes/P2.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(233f, -93.25f), 20f));
        b.Oid(0x268Cu, 10, isBoss: true);
        b.SimpleAoe(14833u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14814u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14820u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14818u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14819u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14813u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14824u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14838u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14839u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14808u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2760u, 0x275Fu, 0x2692u], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 1.5f, entityDataId: 9876u, dropActionId: 0u, moveHintLength: 3f));
        ActivatePersistentComponent(new KnockbackComponent(this, 14812u, 8f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
