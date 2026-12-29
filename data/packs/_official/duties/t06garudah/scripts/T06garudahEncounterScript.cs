using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06garudah;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 61 for duty 't06garudah' (Territory 294).
/// </summary>
public sealed class T06garudahEncounterScript : EcsEncounterModule
{
    public const string Key = "t06garudah";
    public const uint MapTerritoryId = 294u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T06garudahEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T06GarudaH/T06GarudaH.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22f));
        b.Oid(0xF2u, 10, isBoss: true);
        b.SimpleAoe(1387u, HazardShape.Donut, 25f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1386u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1382u, HazardShape.Cone, 11.7f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 1385u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new LineOfSightAoeComponent(this, 1390u, 31.7f, [], mode: LineOfSightMode.Radial));
        ActivatePersistentComponent(new LineOfSightAoeComponent(this, 1384u, 24.7f, [], mode: LineOfSightMode.Radial));
        ActivatePersistentComponent(new CleaveComponent(this, 1380u, HazardShape.Cone, 11.7f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
