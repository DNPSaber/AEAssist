using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex2garuda;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 65 for duty 'ex2garuda' (Territory 297).
/// </summary>
public sealed class Ex2garudaEncounterScript : EcsEncounterModule
{
    public const string Key = "ex2garuda";
    public const uint MapTerritoryId = 297u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex2garudaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Extreme/Ex2Garuda/Ex2Garuda.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22f));
        b.Oid(0xF5u, 10, isBoss: true);
        b.SimpleAoe(1550u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1555u, HazardShape.Circle, 6.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1382u, HazardShape.Cone, 11.7f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1549u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1777u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 1384u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 1554u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 1380u, HazardShape.Cone, 11.7f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 1553u, HazardShape.Cone, 11.36f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 1380u, HazardShape.Cone, 11.36f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
