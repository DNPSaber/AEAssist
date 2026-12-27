using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestGrynewaht;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 67894 for duty 'quest_grynewaht' (Territory 0).
/// </summary>
public sealed class QuestGrynewahtEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_grynewaht";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestGrynewahtEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 10.675f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Quest/MSQ/FlyFreeMyPretty.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 10.675f));
        b.Oid(0x195Eu, 10, isBoss: true);
        b.SimpleAoe(7612u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7614u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7616u, HazardShape.Rect, 48f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7617u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7615u, HazardShape.Cone, 21f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(866u, HazardShape.Rect, 3.5f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(720u, HazardShape.Cone, 6f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7607u, HazardShape.Circle, 6.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7608u, HazardShape.Cone, 8.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2000607u, dropActionId: 0u));
    }
}
