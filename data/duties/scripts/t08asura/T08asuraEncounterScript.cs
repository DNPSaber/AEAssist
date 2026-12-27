using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T08asura;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 944 for duty 't08asura' (Territory 1136).
/// </summary>
public sealed class T08asuraEncounterScript : EcsEncounterModule
{
    public const string Key = "t08asura";
    public const uint MapTerritoryId = 1136u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T08asuraEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Trial/T08Asura/T08Asura.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x409Bu, 10, isBoss: true);
        b.SimpleAoe(35993u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35974u, HazardShape.Rect, 100f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35973u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35972u, HazardShape.Donut, 96f, 48f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35971u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35970u, HazardShape.Circle, 60f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35969u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35999u, HazardShape.Donut, 20f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35998u, HazardShape.Donut, 17f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35997u, HazardShape.Donut, 14f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35996u, HazardShape.Donut, 11f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35995u, HazardShape.Donut, 8f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35994u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36001u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35990u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 36003u, 5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 36020u, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6, riskyWithSecondsLeft: 12f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 36021u, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6, riskyWithSecondsLeft: 12f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 36000u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }
}
