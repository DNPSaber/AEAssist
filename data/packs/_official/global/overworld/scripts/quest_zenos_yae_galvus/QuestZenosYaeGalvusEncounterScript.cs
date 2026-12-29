using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestZenosYaeGalvus;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68034 for duty 'quest_zenos_yae_galvus' (Territory 0).
/// </summary>
public sealed class QuestZenosYaeGalvusEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_zenos_yae_galvus";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestZenosYaeGalvusEncounterScript()
        : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-226.91f, 523.65f), new Vector2(-254.46f, 524.46f), new Vector2(-254.66f, 541.06f), new Vector2(-269.99f, 544.12f), new Vector2(-269.58f, 565.97f), new Vector2(-254.58f, 565.89f), new Vector2(-249.05f, 554.06f), new Vector2(-229.18f, 562.35f) }])))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/TheTimeBetweenTheSeconds.cs
        b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-226.91f, 523.65f), new Vector2(-254.46f, 524.46f), new Vector2(-254.66f, 541.06f), new Vector2(-269.99f, 544.12f), new Vector2(-269.58f, 565.97f), new Vector2(-254.58f, 565.89f), new Vector2(-249.05f, 554.06f), new Vector2(-229.18f, 562.35f) }])));
        b.Oid(0x1A36u, 10, isBoss: true);
        b.SimpleAoe(8993u, HazardShape.Rect, 41f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8985u, HazardShape.Cone, 40.92f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8987u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8986u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
