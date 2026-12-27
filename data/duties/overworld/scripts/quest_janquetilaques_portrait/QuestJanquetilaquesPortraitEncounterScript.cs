using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestJanquetilaquesPortrait;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70395 for duty 'quest_janquetilaques_portrait' (Territory 0).
/// </summary>
public sealed class QuestJanquetilaquesPortraitEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_janquetilaques_portrait";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestJanquetilaquesPortraitEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, -340f), 24.5f, 24.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/Job/Pictomancer/SomewhereOnlySheKnows/JanquetilaquesPortrait.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -340f), 24.5f, 24.5f));
        b.Oid(0x4298u, 10, isBoss: true);
        b.SimpleAoe(37535u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37538u, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37540u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37539u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Gaze(this, 37537u, invertLookAt: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 37529u, HazardShape.Cone, 50f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 9));
    }
}
