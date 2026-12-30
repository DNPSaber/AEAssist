using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04warrioroflight;

/// <summary>
/// Encounter script for The Seat of Sacrifice (t04warrioroflight, Territory 922, CFC 738).
/// Multi-source verified via offline Lumina sqpack, planmap.lgb, BMR CFC 738, and Ex6warrioroflight blacklist.
/// </summary>
public sealed class T04warrioroflightEncounterScript : MultiBossEncounterScript
{
    public const string Key = "t04warrioroflight";
    public const uint MapTerritoryId = 922u;

    // Boss OIDs (BMR CFC 738; Ex6 0x2DCDu excluded).
    public const uint OidBossP1 = 0x2DDDu;
    public const uint OidBossP2 = 0x2DDEu;

    // Action IDs (strictly T04 Normal; Ex6 20202/20209/20210/20221-20223/20226/20230-20231/20233-20236/20284/20297-20298/20826 excluded).
    public const uint AidAbsoluteHolyResolve = 20237u;    // instant, CT=2, ER=6 (HM 161 stack)
    public const uint AidCoruscanceCircle = 20240u;       // 7.0s, CT=2, ER=10, Omen=1
    public const uint AidCoruscanceDonut = 20241u;        // 7.0s, CT=10, ER=60, Omen=247
    public const uint AidRadiantDesperadoA = 20248u;      // instant, CT=12, ER=60, XA=8 line stack
    public const uint AidRadiantMeteor = 20251u;          // 6.0s, CT=2, ER=20 spread
    public const uint AidSuitonSan = 20252u;              // 6.0s, CT=12, ER=60, XA=60, Omen=139 KB
    public const uint AidKatonSan = 20253u;               // 5.0s, CT=2, ER=6 stack
    public const uint AidBrimstoneEarth = 20254u;         // 8.0s, CT=2, ER=6, Omen=1, ta=true
    public const uint AidDelugeOfDeath = 20256u;          // 5.0s, CT=2, ER=100 (HM 87 bait)
    public const uint AidMeteorBurstTower = 20258u;       // instant, CT=2, ER=60 tower (BMR stub)
    public const uint AidPerfectDecimation = 20259u;      // 6.8s, CT=13, ER=60, Omen=206
    public const uint AidFlareBreath = 20260u;            // 4.0s, CT=13, ER=60, Omen=4 (TH 17 bait)
    public const uint AidCauterize = 20261u;              // 4.0s, CT=12, ER=40, XA=20, Omen=2
    public const uint AidTerrorUnleashed = 20263u;        // 3.0s, CT=2, ER=70 raidwide
    public const uint AidBitterEnd = 20264u;              // 5.0s, CT=1, tankbuster
    public const uint AidElddragonDive = 20265u;          // 5.0s, CT=2, ER=70 raidwide
    public const uint AidSolemnConfiteor = 20266u;        // 3.0s, CT=2, ER=6, Omen=1, ta=true
    public const uint AidLineStackHelper = 20294u;        // instant, CT=1 invisible helper
    public const uint AidKnockbackArrowHelper = 20296u;   // 6.0s, CT=12, ER=60, XA=40, Omen=229 (not raidwide)
    public const uint AidImbuedCircle = 20299u;           // 7.0s, CT=2, ER=10, Omen=1
    public const uint AidImbuedDonut = 20300u;            // 7.0s, CT=10, ER=60, Omen=247
    public const uint AidRadiantBraverShell = 21076u;     // 6.0s, CT=1, ER=0 (HM 234 cone bait shell)
    public const uint AidQuintessence = 21297u;           // 6.0s, CT=2, ER=60 raidwide
    public const uint AidUltimateCrossover = 21628u;      // 6.0s, CT=2, ER=60 raidwide

    // Verified Headmarker / Tether / Status IDs from BMR CFC 738 & Ex6 cross-check (no fabricated IDs).
    public const uint IconDelugeOfDeath = 87u;
    public const uint IconAbsoluteHoly = 161u;
    public const uint IconRadiantBraver = 234u;
    public const uint TetherFlareBreath = 17u;
    public const uint SidPyretic = 960u;

    // Conservative playable core (centered EventRange=20x20; LVD_maprange_01=25x25 flagged for live verification).
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T04warrioroflightEncounterScript()
    {
        RegisterBoss(new T04WarriorOfLightP1Module(), [OidBossP1]);
        RegisterBoss(new T04WarriorOfLightP2Module(), [OidBossP2]);
    }

    private static void BuildSharedBlueprint(DutyEcsBuilder b, uint bossOid)
    {
        b.BaseArena(BaseBounds);
        b.Oid(bossOid, 10, isBoss: true);

        // Explicit Lumina cast durations (fixes previous default 4.0s truncation/inflation).
        // Removed phantom SimpleAoe on CT=1 shells 20290 (Sword of Light) and 21076 (Radiant Braver shell).
        // Clean Omen actions 20245 (Rending Earth) and 20272 (Frog Song) are left to AutoHazardSensor.
        b.SimpleAoe(AidFlareBreath, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidImbuedDonut, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidImbuedCircle, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidCauterize, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidCoruscanceCircle, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidCoruscanceDonut, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidSolemnConfiteor, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.StayMoveStatus(SidPyretic, StatusFactPolarity.Pyretic);

        // Removed mislabeled Raidwide hint on 20296 (Omen=229 knockback helper rect).
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidQuintessence, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUltimateCrossover, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidElddragonDive, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTerrorUnleashed, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidBitterEnd, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    private static void RegisterSharedComponents(EncounterModule module)
    {
        module.ActivatePersistentComponent(new BaitAwayComponent(module, HazardShape.Circle, 20f, 0f, actionId: AidDelugeOfDeath, iconId: IconDelugeOfDeath, tetherId: 0u, isTankBuster: false, defaultDurationSec: 5.0f));
        module.ActivatePersistentComponent(new BaitAwayComponent(module, HazardShape.Cone, 60f, 0.785f, actionId: AidFlareBreath, iconId: 0u, tetherId: TetherFlareBreath, isTankBuster: false, defaultDurationSec: 4.0f));
        module.ActivatePersistentComponent(new SimpleAoeComponent(module, AidPerfectDecimation, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.8f, maxCasts: 4));
        module.ActivatePersistentComponent(new StackWithCastComponent(module, AidKatonSan, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
        module.ActivatePersistentComponent(new SpreadFromCastComponent(module, AidRadiantMeteor, 20f, defaultDurationSec: 6.0f));
        module.ActivatePersistentComponent(new KnockbackComponent(module, AidSuitonSan, 30f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        module.ActivatePersistentComponent(new SimpleAoeComponent(module, AidBrimstoneEarth, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f, maxCasts: 4));
        // Lumina XA=8 -> half-width 4.0f, ER=60.
        module.ActivatePersistentComponent(new LineStackComponent(module, 0u, AidRadiantDesperadoA, lengthYalms: 60f, halfWidthYalms: 4.0f, durationSec: 6.0f, castActionId: AidLineStackHelper));
        // Duration raised from 5.0s to 6.5s to cover full 6.0s cast shell 21076.
        module.ActivatePersistentComponent(new BaitAwayComponent(module, HazardShape.Cone, 60f, 0.803f, actionId: AidRadiantBraverShell, iconId: IconRadiantBraver, tetherId: 0u, isTankBuster: false, defaultDurationSec: 6.5f));
        module.ActivatePersistentComponent(new BaitAwayComponent(module, HazardShape.Circle, 5f, 0f, actionId: AidBitterEnd, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.0f));
        // Duration raised from 2.0s to 5.1s (matches 20267 5.0s cast shell & Ex6 5.1s cross-check).
        module.ActivatePersistentComponent(new StackWithIconComponent(module, IconAbsoluteHoly, AidAbsoluteHolyResolve, 6f, durationSec: 5.1f));
        module.ActivatePersistentComponent(new TowerComponent(module, AidMeteorBurstTower, defaultRadiusYalms: 4f, defaultMinSoakers: 2, defaultMaxSoakers: 5));
        module.ActivatePersistentComponent(new WarriorOfLightOwnershipComponent(module));
    }

    private sealed class T04WarriorOfLightP1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T04WarriorOfLightP1Module()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b) => BuildSharedBlueprint(b, OidBossP1);

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents() => RegisterSharedComponents(this);
    }

    private sealed class T04WarriorOfLightP2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T04WarriorOfLightP2Module()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b) => BuildSharedBlueprint(b, OidBossP2);

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents() => RegisterSharedComponents(this);
    }

    /// <summary>
    /// Registers Lumina-verified T04 Normal cast shells, instant echoes, and the 20296 Omen=229 knockback arrow helper
    /// (excluding all Ex6 IDs including 20284u) so AutoHazardSensor does not emit spurious cones or full-arena walls.
    /// </summary>
    private sealed class WarriorOfLightOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedShellActions =
        [
            20238u, 20239u, 20242u, 20243u, 20246u, 20247u, 20249u, 20250u, 20255u, 20257u, 20262u,
            20267u, 20268u, 20269u, 20270u, 20271u, 20276u, 20277u, 20278u, 20279u, 20280u, 20281u,
            20282u, 20283u, 20285u, 20286u, 20287u, 20288u, 20289u, 20290u, 20291u, 20292u, AidKnockbackArrowHelper
        ];

        public WarriorOfLightOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedShellActions.Length; i++)
                sink.RegisterOwnedActionId(OwnedShellActions[i]);
        }
    }
}
