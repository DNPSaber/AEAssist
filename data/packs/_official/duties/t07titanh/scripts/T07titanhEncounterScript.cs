using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07titanh;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 60 for duty 't07titanh' (Territory 293).
/// </summary>
public sealed class T07titanhEncounterScript : EcsEncounterModule
{
    public const string Key = "t07titanh";
    public const uint MapTerritoryId = 293u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07titanhEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 25f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T07TitanH/T07TitanH.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 25f));
        b.Oid(0xF7u, 10, isBoss: true);
        b.SimpleAoe(1364u, HazardShape.Rect, 40.25f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1363u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 1052u, HazardShape.Circle, 6.3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new CleaveComponent(this, 643u, HazardShape.Cone, 21.25f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
