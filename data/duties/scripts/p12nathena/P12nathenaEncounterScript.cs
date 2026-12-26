using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P12nathena;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 942 for duty 'p12nathena' (Territory 1153).
/// </summary>
public sealed class P12nathenaEncounterScript : EcsEncounterModule
{
    public const string Key = "p12nathena";
    public const uint MapTerritoryId = 1153u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P12nathenaEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P12NAthena/P12NAthena.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x3F23u, 10, isBoss: true);
        b.SimpleAoe(33496u, HazardShape.Rect, 120f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33489u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33491u, HazardShape.Cone, 4f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33492u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33480u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33497u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33490u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33495u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33494u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 2.5f, actionId: 33493u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 100f, 2f, actionId: 33482u, iconId: 0u, tetherId: 17u, isTankBuster: false));
    }
}
