using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P10spandaemonium;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 939 for duty 'p10spandaemonium' (Territory 1150).
/// </summary>
public sealed class P10spandaemoniumEncounterScript : EcsEncounterModule
{
    public const string Key = "p10spandaemonium";
    public const uint MapTerritoryId = 1150u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P10spandaemoniumEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P10SPandaemonium/P10SPandaemonium.cs
        // Unbounded reason: Disconnected 3-platform arena: main (100,100) 13x15, W (75,85) 4x15, E (125,85) 4x15 with dynamic bridges; single static ArenaBoundsSpec cannot exclude void gaps
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x3F1Du, 10, isBoss: true);
        b.SimpleAoe(33447u, HazardShape.Donut, 40f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33446u, HazardShape.Circle, 36f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34736u, HazardShape.Rect, 50f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33415u, HazardShape.Donut, 8f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33413u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33406u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33422u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33418u, HazardShape.Rect, 30f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33430u, HazardShape.Cone, 50f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Pandaemoniac Turrets / Jade Passage beams
        b.SimpleAoe(33420u, HazardShape.Rect, 80f, 1f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1f);
        // Harrowing Hell multi-hit wild charge hits (range 60 width 60 -> halfWidth 30)
        b.SimpleAoe(33424u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1f);
        b.SimpleAoe(33425u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1f);
        b.SimpleAoe(33426u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1f);
        b.SimpleAoe(33427u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1f);
        b.SimpleAoe(34489u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1f);
        b.SimpleAoe(34490u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1f);
        b.SimpleAoe(34491u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1f);
        b.SimpleAoe(34492u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1f);
        b.SimpleAoe(33428u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3.9f);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33428u, severity: 4, hintCode: "harrowing_hell_knockback");
        // Meltdown target selection cue
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26708u, severity: 3, hintCode: "meltdown_target_select");
        // Status debuffs: DaemoniacBonds, DuodaemoniacBonds, TetradaemoniacBonds, DarkResistanceDown
        b.Status(3323u, 1323); // DarkResistanceDown
        b.Status(3550u, 1550); // DaemoniacBonds (spread 6y)
        b.Status(3551u, 1551); // DuodaemoniacBonds (pair stack 4y)
        b.Status(3696u, 1696); // TetradaemoniacBonds (party stack 4y)
        // Turret order icons (1-4) and web/meltdown icons
        b.Icon(336u, 1336, 50f, 10f);
        b.Icon(337u, 1337, 50f, 10f);
        b.Icon(338u, 1338, 50f, 10f);
        b.Icon(339u, 1339, 50f, 10f);
        b.Icon(428u, 1428, 6f, 6f, isStack: true);
        b.Icon(430u, 1430, 5f, 6f);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TowerComponent(this, 33410u, defaultRadiusYalms: 2f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TowerComponent(this, 33434u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TowerComponent(this, 33435u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 1.047f, actionId: 33432u, iconId: 0u, tetherId: 242u, isTankBuster: false));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 4f, actionId: 33440u, iconId: 467u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 427u, 7f, durationSec: 5f, clearActionId: 33405u));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33407u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 33416u, 17f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new LineStackComponent(this, 23u, 33438u, lengthYalms: 50f, halfWidthYalms: 3f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33442u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33443u, 4f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 34734u, 4f));
        ActivatePersistentComponent(new TetherComponent(this, 226u, TetherMechanicKind.StretchTether, distanceYalms: 15f));
        ActivatePersistentComponent(new TetherComponent(this, 227u, TetherMechanicKind.StretchTether, distanceYalms: 15f));
    }
}
