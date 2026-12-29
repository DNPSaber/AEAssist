using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestRanaaMihgo;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68786 for duty 'quest_ranaa_mihgo' (Territory 0).
/// </summary>
public sealed class QuestRanaaMihgoEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ranaa_mihgo";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestRanaaMihgoEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Job/Dancer/GambolingForGil.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x29D2u, 10, isBoss: true);
        b.SimpleAoe(15646u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17214u, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17204u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17197u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 2f, actionId: 17289u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 10709u, dropActionId: 0u));
        ActivatePersistentComponent(new Gaze(this, 17198u, invertLookAt: false));
    }
}
