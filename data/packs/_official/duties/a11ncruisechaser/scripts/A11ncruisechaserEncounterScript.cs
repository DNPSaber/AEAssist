using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A11ncruisechaser;

/// <summary>
/// Encounter script for Alexander - The Heart of the Creator (Normal), duty 'a11ncruisechaser' (Territory 582, CFC 188).
/// Verified against FFLogs Zone 12 enc 32 (diff=100), Lumina Excel, and T582 planmap.lgb.
/// Strictly excludes A11S Zone 13 IDs (6753-6789 except shared 6784) and TEA Ultimate IDs (18462-19279).
/// </summary>
public sealed class A11ncruisechaserEncounterScript : EcsEncounterModule
{
    public const string Key = "a11ncruisechaser";
    public const uint MapTerritoryId = 582u;

    private const uint OidCruiseChaser = 0x17A5u;
    private const uint OidEdd = 0x17A7u;
    private const uint OidCoil = 0x17AAu;
    private const uint OidLapis = 0x17D5u;

    private const uint AidEternalDarkness = 6681u;
    private const uint AidPlummet = 6727u;
    private const uint AidPerfectLanding = 6735u;
    private const uint AidHawkBlasterSmall = 6739u;
    private const uint AidSuperHawkBlaster = 6740u;
    private const uint AidHawkBlasterBig = 6741u;
    private const uint AidPropellerWind = 6744u;
    private const uint AidGa100 = 6745u;
    private const uint AidAssaultCannon = 6748u;
    private const uint AidRightLaserSword = 6749u;
    private const uint AidLeftLaserSword = 6750u;
    private const uint AidBlasstyCharge = 6751u;
    private const uint AidSpinCrusher = 6752u;
    private const uint AidSelfDetonate = 6829u;

    private const uint IconSuperHawkPrey = 30u;
    private const uint IconBlasstyCharge = 41u;
    private const uint IconGa100 = 87u;
    private const uint IconOpticalSightSpread = 90u;

    // Matches planmap.lgb EventRange 6528100/6584470 (c=(0,52), r=20-21.4) and FFLogs envelope X[-20,17.41], Z[31.43,71.98].
    private static readonly ArenaBoundsSpec CruiseChaserArena =
        ArenaBoundsSpec.Circle(new Vector2(0f, 52f), 20.5f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A11ncruisechaserEncounterScript()
        : base(CruiseChaserArena)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(CruiseChaserArena);
        b.Oid(OidCruiseChaser, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Spin Crusher: ct=3, ER=5 (+hitbox = 10f), halfAngle=1.047 (120 deg), castSec=2.5 (dur=2200ms).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidSpinCrusher,
            HazardShape.Cone,
            10f,
            1.047f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 2.5f));

        // Right / Left Laser Sword: ct=3, ER=5 (+hitbox = 10f), halfAngle=1.833 (210 deg), castSec=2.5 (dur=2200ms).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidRightLaserSword,
            HazardShape.Cone,
            10f,
            1.833f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidLeftLaserSword,
            HazardShape.Cone,
            10f,
            1.833f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 2.5f));

        // Assault Cannon (Claster 0x17A8): ct=4, ER=45 (+0.6f = 45.6f), halfWidth=1f, castSec=2.5 (dur=2200ms).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidAssaultCannon,
            HazardShape.Rect,
            45.6f,
            1f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 2.5f));

        // Hawk Blaster (big): ct=2, ER=18, targetArea=true, castSec=4.0 (dur=3700ms).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidHawkBlasterBig,
            HazardShape.Circle,
            18f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 4.0f));

        // Hawk Blaster (small): ct=2, ER=10, targetArea=true, castSec=3.0.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidHawkBlasterSmall,
            HazardShape.Circle,
            10f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));

        // Perfect Landing (helper 0x19A): ct=2, ER=15, targetArea=false, castSec=9.0 (dur=8700ms).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidPerfectLanding,
            HazardShape.Circle,
            15f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 9.0f));

        // Plummet (Coil 0x17AA): ct=2, ER=5, targetArea=false, castSec=3.0 (dur=2700ms).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidPlummet,
            HazardShape.Circle,
            5f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 3.0f));

        // Propeller Wind (6744): ct=2, ER=50, castSec=7.0 (dur=6700ms); hide behind Electromagnetic Coil (0x17AA).
        ActivatePersistentComponent(new LineOfSightAoeComponent(
            this,
            AidPropellerWind,
            50f,
            [OidCoil],
            mode: LineOfSightMode.Radial,
            defaultDurationSec: 7.0f));

        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidEdd, OidLapis], priority: 10));

        // Blassty Charge (6751): HM 41 -> +1.07s begincast (dur=2700ms) -> +4.72s resolve.
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Rect,
            55f,
            5f,
            actionId: AidBlasstyCharge,
            iconId: IconBlasstyCharge,
            tetherId: 0u,
            isTankBuster: false,
            defaultDurationSec: 5.0f));

        // GA-100 (6745): begincast (dur=7700ms) -> +2.8s HM 87 -> +8.0s resolve; own HM 87 to avoid duplicate 5y circle.
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Circle,
            15f,
            0f,
            actionId: AidGa100,
            iconId: IconGa100,
            tetherId: 0u,
            isTankBuster: true,
            defaultDurationSec: 8.0f));

        // Optical Sight spread: HM 90 (5 players) -> +5.12s single 6740 hit.
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this,
            IconOpticalSightSpread,
            10f,
            durationSec: 5.2f,
            clearActionId: AidSuperHawkBlaster));

        // Super Hawk Blaster Prey: HM 30 (1 player) -> 3x rapid 6740 hits at +5.10s, +6.12s, +7.14s.
        // Keep clearActionId=0 so the first of 3 hits does not drop the spread early.
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this,
            IconSuperHawkPrey,
            10f,
            durationSec: 7.5f));

        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionId = AidEternalDarkness,
                    Severity = 3,
                    HintCode = "eternal_darkness"
                },
                new CombatHintRule
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionId = AidSelfDetonate,
                    Severity = 3,
                    HintCode = "self_detonate"
                }
            ]));
    }
}
