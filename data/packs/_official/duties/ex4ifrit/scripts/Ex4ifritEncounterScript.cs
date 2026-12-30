using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex4ifrit;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 63 for duty 'ex4ifrit' (Territory 295).
/// </summary>
public sealed class Ex4ifritEncounterScript : EcsEncounterModule
{
    public const string Key = "ex4ifrit";
    public const uint MapTerritoryId = 295u;

    // Shared bgPath ffxiv/wil_w1/fld/w1fa/level/w1fa (Map 401) with t05ifrith (Circle(0, 0, 19.5)).
    private static readonly ArenaBoundsSpec IfritArena = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex4ifritEncounterScript()
        : base(IfritArena)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Extreme/Ex4Ifrit/Ex4Ifrit.cs
        b.BaseArena(IfritArena);
        b.Oid(0xD3u, 10, isBoss: true);
        b.SimpleAoe(1677u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1359u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1532u, HazardShape.Rect, 49f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 1528u, HazardShape.Circle, 5f, 0f, activeOnlyDuringCast: false, originAtTarget: false));
    }
}
