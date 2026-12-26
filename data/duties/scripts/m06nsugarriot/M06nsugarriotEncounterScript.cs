using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M06nsugarriot;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1021 for duty 'm06nsugarriot' (Territory 1258).
/// </summary>
public sealed class M06nsugarriotEncounterScript : EcsEncounterModule
{
    public const string Key = "m06nsugarriot";
    public const uint MapTerritoryId = 1258u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M06nsugarriotEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M06NSugarRiot/M06NSugarRiot.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x4799u, 10, isBoss: true);
        b.Oid(0x479Au, 11);
        b.Oid(0x479Bu, 12);
        b.Oid(0x479Du, 13);
        b.Oid(0x479Eu, 14);
        b.SimpleAoe(42597u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42603u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // SingleStyle / DoubleStyle Burst (radius 15), Rush (width 7 charge), Highlightning (radius 21)
        b.SimpleAoe(42581u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42583u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42585u, HazardShape.Rect, 60f, 3.5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(42599u, HazardShape.Circle, 21f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42607u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 42590u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 42588u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 42613u, 6f));
        ActivatePersistentComponent(new StackWithIconComponent(this, 305u, 42606u, 6f, durationSec: 5.1f, repeatCount: 5));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 42609u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 42610u, iconId: 0u, tetherId: 0u, isTankBuster: false));
    }
}
