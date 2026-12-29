using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex1ultima;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68 for duty 'ex1ultima' (Territory 348).
/// </summary>
public sealed class Ex1ultimaEncounterScript : EcsEncounterModule
{
    public const string Key = "ex1ultima";
    public const uint MapTerritoryId = 348u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex1ultimaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Extreme/Ex1Ultima/Ex1Ultima.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x90Fu, 10, isBoss: true);
        b.SimpleAoe(1526u, HazardShape.Rect, 45f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1508u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1509u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1507u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1524u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1522u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1521u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 1511u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 1514u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 1503u, HazardShape.Circle, 2f, 0f, activeOnlyDuringCast: false, originAtTarget: true));
    }
}
