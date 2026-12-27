using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestFurcas;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70209 for duty 'quest_furcas' (Territory 0).
/// </summary>
public sealed class QuestFurcasEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_furcas";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestFurcasEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(97.85f, 286f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/MSQ/AnUnforeseenBargain/P1Furcas.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(97.85f, 286f), 19.5f));
        b.Oid(0x3D71u, 10, isBoss: true);
        b.SimpleAoe(33031u, HazardShape.Cone, 28f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33008u, HazardShape.Rect, 80.6f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31800u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33007u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31796u, HazardShape.Rect, 51.08f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33027u, HazardShape.Cone, 9.7f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 31798u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 31801u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 31802u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TowerComponent(this, 33004u, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
    }
}
