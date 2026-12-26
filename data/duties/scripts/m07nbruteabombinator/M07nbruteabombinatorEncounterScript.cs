using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M07nbruteabombinator;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1023 for duty 'm07nbruteabombinator' (Territory 1260).
/// </summary>
public sealed class M07nbruteabombinatorEncounterScript : EcsEncounterModule
{
    public const string Key = "m07nbruteabombinator";
    public const uint MapTerritoryId = 1260u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M07nbruteabombinatorEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M07NBruteAbombinator/M07NBruteAbombinator.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x4781u, 10, isBoss: true);
        b.Oid(0x4782u, 11);
        // Stoneringer weapon-stance telegraphs predicting BrutishSwing circle (12) / donut (9-60)
        b.Action(42266u, 100, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor);
        b.Action(42267u, 101, HazardShape.Donut, 60f, 9f, 0f, AoeOriginSource.SourceActor);
        b.SimpleAoe(42309u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42322u, HazardShape.Rect, 70f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42324u, HazardShape.Rect, 70f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43339u, HazardShape.Rect, 65f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42286u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43275u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43276u, HazardShape.Cross, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42280u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42279u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42283u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42282u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42303u, HazardShape.DonutSector, 88f, 22f, 1.571f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42319u, HazardShape.DonutSector, 88f, 22f, 1.571f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42293u, HazardShape.Cone, 25f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42317u, HazardShape.Cone, 25f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42271u, HazardShape.Donut, 60f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(42270u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 43275u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 43276u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42312u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42264u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42307u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42287u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new LineOfSightAoeComponent(this, 42285u, 60f, [0x4782u], mode: LineOfSightMode.Radial));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 24f, 0f, actionId: 43154u, iconId: 327u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithIconComponent(this, 161u, 42278u, 6f, durationSec: 5.2f));
        ActivatePersistentComponent(new TowerComponent(this, 42328u, defaultRadiusYalms: 8f, defaultMinSoakers: 8, defaultMaxSoakers: 8));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 42311u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 42287u, 58f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 42272u, iconId: 600u, defaultDurationSec: 5.9f));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 42273u, iconId: 0u, defaultDurationSec: 5.9f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4782u], priority: 1));
    }
}
