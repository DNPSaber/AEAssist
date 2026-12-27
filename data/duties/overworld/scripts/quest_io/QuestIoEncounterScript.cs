using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestIo;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 67966 for duty 'quest_io' (Territory 0).
/// </summary>
public sealed class QuestIoEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_io";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestIoEncounterScript()
        : base(ArenaBoundsSpec.ConvexPolygon([new Vector2(101.93f, -666.63f), new Vector2(94.49f, -639.63f), new Vector2(50.64f, -652.38f), new Vector2(57.58f, -679.32f)]))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/Monk/ThePowerToProtect.cs
        b.BaseArena(ArenaBoundsSpec.ConvexPolygon([new Vector2(101.93f, -666.63f), new Vector2(94.49f, -639.63f), new Vector2(50.64f, -652.38f), new Vector2(57.58f, -679.32f)]));
        b.Oid(0x1BCBu, 10, isBoss: true);
        b.StayMoveStatus(1269u, StatusFactPolarity.Pyretic);
        b.SimpleAoe(8348u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1135u, HazardShape.Rect, 30.5f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(720u, HazardShape.Cone, 6.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1003u, HazardShape.Circle, 5.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2008262u, dropActionId: 2175u));
    }
}
