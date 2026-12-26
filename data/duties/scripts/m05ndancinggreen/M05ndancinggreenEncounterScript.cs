using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M05ndancinggreen;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1019 for duty 'm05ndancinggreen' (Territory 1256).
/// </summary>
public sealed class M05ndancinggreenEncounterScript : EcsEncounterModule
{
    public const string Key = "m05ndancinggreen";
    public const uint MapTerritoryId = 1256u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M05ndancinggreenEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M05NDancingGreen/M05NDancingGreen.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x47B6u, 10, isBoss: true);
        b.Oid(0x47B7u, 11);
        b.Icon(601u, 300, radiusYalms: 2.5f, durationSec: 8f);
        b.Status(4460u, 200);
        b.SimpleAoe(42784u, HazardShape.Rect, 40f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42783u, HazardShape.Rect, 40f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42697u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42698u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // TwoSnapTwist first (range 20, width 40) and follow-ups (range 25, width 50)
        b.SimpleAoe(42699u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42700u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42701u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42702u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42703u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42704u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42197u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42198u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42705u, HazardShape.Rect, 25f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42706u, HazardShape.Rect, 25f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // FourSnapTwist first (range 20, width 40) and follow-ups (range 25, width 50)
        b.SimpleAoe(42716u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42717u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42718u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42719u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42720u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42721u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42201u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42202u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42724u, HazardShape.Rect, 25f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42725u, HazardShape.Rect, 25f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // FunkyFloor checkerboard (5x5), RideTheWaves exaflare rect (15x5), LetsDance (25x90)
        b.SimpleAoe(42742u, HazardShape.Rect, 2.5f, 2.5f, 2.5f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42744u, HazardShape.Rect, 15f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39900u, HazardShape.Rect, 25f, 45f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42696u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42745u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42777u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42778u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 42755u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 42751u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.393f, actionId: 42695u, iconId: 471u, tetherId: 0u, isTankBuster: true) { IconSourceDataId = 0x47B6u });
    }
}
