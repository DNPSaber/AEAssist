using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestGiantColibri;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70288 for duty 'quest_giant_colibri' (Territory 0).
/// </summary>
public sealed class QuestGiantColibriEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_giant_colibri";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestGiantColibriEncounterScript()
        : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(439.5f, -440f), new Vector2(438.396f, -434.451f), new Vector2(435.253f, -429.747f), new Vector2(430.549f, -426.604f), new Vector2(425f, -425.5f), new Vector2(419.451f, -426.604f), new Vector2(414.747f, -429.747f), new Vector2(411.604f, -434.451f), new Vector2(410.5f, -440f), new Vector2(411.604f, -445.549f), new Vector2(414.747f, -450.253f), new Vector2(419.451f, -453.396f), new Vector2(425f, -454.5f), new Vector2(430.549f, -453.396f), new Vector2(435.253f, -450.253f), new Vector2(438.396f, -445.549f) }, new Vector2[] { new Vector2(421.47f, -427.5f), new Vector2(421.47f, -425.5f), new Vector2(429.07f, -425.5f), new Vector2(429.07f, -427.5f) }, new Vector2[] { new Vector2(420.8f, -454.5f), new Vector2(420.8f, -452.5f), new Vector2(429.1f, -452.5f), new Vector2(429.1f, -454.5f) }])))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/MSQ/TheGameIsAfoot.cs
        b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(439.5f, -440f), new Vector2(438.396f, -434.451f), new Vector2(435.253f, -429.747f), new Vector2(430.549f, -426.604f), new Vector2(425f, -425.5f), new Vector2(419.451f, -426.604f), new Vector2(414.747f, -429.747f), new Vector2(411.604f, -434.451f), new Vector2(410.5f, -440f), new Vector2(411.604f, -445.549f), new Vector2(414.747f, -450.253f), new Vector2(419.451f, -453.396f), new Vector2(425f, -454.5f), new Vector2(430.549f, -453.396f), new Vector2(435.253f, -450.253f), new Vector2(438.396f, -445.549f) }, new Vector2[] { new Vector2(421.47f, -427.5f), new Vector2(421.47f, -425.5f), new Vector2(429.07f, -425.5f), new Vector2(429.07f, -427.5f) }, new Vector2[] { new Vector2(420.8f, -454.5f), new Vector2(420.8f, -452.5f), new Vector2(429.1f, -452.5f), new Vector2(429.1f, -454.5f) }])));
        b.Oid(0x4037u, 10, isBoss: true);
        b.SimpleAoe(35888u, HazardShape.Rect, 20f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(35717u, HazardShape.Rect, 20f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 34884u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34883u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34886u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 34893u, 8f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 34890u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 34888u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
    }
}
