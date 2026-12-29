using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestRanjit2;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69155 for duty 'quest_ranjit_2' (Territory 0).
/// </summary>
public sealed class QuestRanjit2EncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ranjit_2";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestRanjit2EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-203f, 395f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/ComingClean.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-203f, 395f), 19.5f));
        b.Oid(0x295Cu, 10, isBoss: true);
        b.SimpleAoe(16412u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33202u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16431u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16419u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16413u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16428u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16427u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16430u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004613u, dropActionId: 0u));
    }
}
