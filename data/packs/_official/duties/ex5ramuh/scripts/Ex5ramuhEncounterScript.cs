using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex5ramuh;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 78 for duty 'ex5ramuh' (Territory 375).
/// </summary>
public sealed class Ex5ramuhEncounterScript : EcsEncounterModule
{
    public const string Key = "ex5ramuh";
    public const uint MapTerritoryId = 375u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex5ramuhEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Extreme/Ex5Ramuh/Ex5Ramuh.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.5f));
        b.Oid(0xBAEu, 10, isBoss: true);
        b.SimpleAoe(2292u, HazardShape.Rect, 27f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(2370u, HazardShape.Rect, 50f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(2287u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(2285u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 2289u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 21u, 5f, durationSec: 4f, clearActionId: 2288u));
        ActivatePersistentComponent(new CleaveComponent(this, 2284u, HazardShape.Circle, 5f, 0f, activeOnlyDuringCast: false, originAtTarget: true));
    }
}
