using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T14chimera;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 74 for duty 't14chimera' (Territory 368).
/// </summary>
public sealed class T14chimeraEncounterScript : EcsEncounterModule
{
    public const string Key = "t14chimera";
    public const uint MapTerritoryId = 368u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T14chimeraEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(535.5f, -744.3f), 24f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T14Chimera/T14Chimera.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(535.5f, -744.3f), 24f));
        b.Oid(0x6A3u, 10, isBoss: true);
        b.SimpleAoe(1106u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1339u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1338u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1105u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1104u, HazardShape.Circle, 9.7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1282u, HazardShape.Cone, 9.7f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1102u, HazardShape.Cone, 9.7f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1103u, HazardShape.Cone, 9.7f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 1285u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 1342u, HazardShape.Cone, 9.7f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
