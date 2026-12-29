using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P3nphoinix;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 806 for duty 'p3nphoinix' (Territory 1006).
/// </summary>
public sealed class P3nphoinixEncounterScript : EcsEncounterModule
{
    public const string Key = "p3nphoinix";
    public const uint MapTerritoryId = 1006u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P3nphoinixEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P3NPhoinix/P3NPhoinix.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x353Bu, 10, isBoss: true);
        b.SimpleAoe(26295u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26293u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26292u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26287u, HazardShape.Rect, 40f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26280u, HazardShape.Cone, 15f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26279u, HazardShape.Cone, 15f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26271u, HazardShape.Rect, 2f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26263u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 28379u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26296u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 28382u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26281u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 26291u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26288u, 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26283u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26269u, 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26265u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
    }
}
