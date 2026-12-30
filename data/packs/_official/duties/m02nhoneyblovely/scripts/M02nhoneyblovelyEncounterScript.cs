using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M02nhoneyblovely;

/// <summary>
/// Hand-verified encounter script for AAC Light-heavyweight M2 Normal ('m02nhoneyblovely', T1227 / CFC 987).
/// Built from Lumina geometry and two FFLogs v2 normal kill logs (diff=100: NJpX4RKPxLc7ZFfW#3, hyPzcdbvKr46GBmR#2).
/// Leaves Omen-backed casts to AutoHazardSensor and owns only blind spots, exact donut inner radii,
/// headmarker suppressions, towers, tankbuster cones, raidwide hints, and moving Sweetheart orb hazards.
/// </summary>
public sealed class M02nhoneyblovelyEncounterScript : EcsEncounterModule
{
    public const string Key = "m02nhoneyblovely";
    public const uint MapTerritoryId = 1227u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 20f;

    // Verified M2N object IDs (from FFLogs NJpX4RKPxLc7ZFfW#3 & hyPzcdbvKr46GBmR#2; zero savage IDs).
    public const uint OidBoss = 0x422Au;            // 16938 Honey B. Lovely
    public const uint OidGroupbee = 0x422Bu;        // 16939 Groupbee (Alarm Pheromones adds)
    public const uint OidSweetheart = 0x422Cu;      // 16940 Sweetheart (moving heart orbs)
    public const uint OidPoisonCloud = 0x4230u;     // 16944 Poison Cloud (casts Omen circle 37230)

    // Verified M2N action IDs owned by this script.
    public const uint AidCallMeHoney = 37220u;          // Raidwide (5s cast, CT=2, ER=60)
    public const uint AidSweetheartGustShell = 37223u;  // Tankbuster cone cast shell (4s cast, CT=1)
    public const uint AidSweetheartGustAoe = 37224u;    // Tankbuster cone resolve (0s, CT=13, ER=40, no Omen)
    public const uint AidSplashOfVenomAoe = 37231u;     // 8-player spread (7s cast, CT=2, ER=6, no Omen)
    public const uint AidDropOfVenomAoe = 37232u;       // Party stack (7s cast, CT=2, ER=6, no Omen)
    public const uint AidHoneyBLiveCast = 37234u;       // Intermission/beat cast shell (2s, CT=1)
    public const uint AidHoneyBLiveResolve = 39550u;    // Intermission/beat raidwide hit (0s, CT=2, ER=60)
    public const uint AidFractureTower = 37240u;        // Single-soak tower (8s cast, CT=2, ER=4, no Omen; penalty=37241)
    public const uint AidHeartsoreAoe = 37242u;         // 8-player spread (7s cast, CT=2, ER=6, no Omen)
    public const uint AidHoneyBFinale = 37243u;         // Raidwide (5s cast, CT=2, ER=60)
    public const uint AidSweetheartTouch = 37244u;      // Moving Sweetheart contact hit (0s, CT=1, ER=0, no Omen)
    public const uint AidTemptingTwistAoe1 = 39738u;    // Donut outer=30y, inner=7y (CT=10, XA=0 -> AutoSensor would guess 5y)
    public const uint AidTemptingTwistAoe2 = 39740u;    // Donut outer=30y, inner=7y (venom variant, CT=10, XA=0)
    public const uint AidHeartsickAoe = 39821u;         // 2-player concurrent party stacks (7s cast, CT=2, ER=6, no Omen)

    // Verified M2N headmarker IDs (from both FFLogs v2 normal kill logs).
    public const uint IconSweetheartGustTb = 230u;      // 0x00E6 (2 tanks -> 37224, +5.0s)
    public const uint IconDropOfVenom = 317u;           // 0x013D (1 player -> 37232, +7.0s)
    public const uint IconSplashOfVenom = 375u;         // 0x0177 (8 players -> 37231, +7.0s)
    public const uint IconHeartsore = 515u;             // 0x0203 (8 players -> 37242, +7.0s)
    public const uint IconHeartsick = 517u;             // 0x0205 (2 players -> 39821, +7.0s)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M02nhoneyblovelyEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));
        b.Oid(OidBoss, 10, isBoss: true);

        // Keep Tempting Twist donuts in script because Lumina XAxisModifier=0 would cause
        // AutoHazardSensor to fall back to innerRadius=5y instead of the true 7y inner safe ring.
        // Omen-backed casts (37230, 37235, 37237, 37238, 37239, 39525, 39526, 39617, 39737, 39739)
        // are intentionally left to AutoHazardSensor (which also avoids dropping the 9th concurrent 37239 cast).
        b.SimpleAoe(AidTemptingTwistAoe1, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidTemptingTwistAoe2, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        b.CombatHint(CombatHintKind.TankBuster, actionId: AidSweetheartGustShell, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCallMeHoney, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHoneyBLiveCast, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHoneyBLiveResolve, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHoneyBFinale, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Sweetheart Gust: dual tankbuster cones (HM 230 -> 37224 at +5.0s).
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Cone, 40f, 0.262f,
            actionId: AidSweetheartGustAoe, iconId: IconSweetheartGustTb, tetherId: 0u,
            isTankBuster: true, defaultDurationSec: 5.0f));

        // Splash of Venom: 8-player 6y spread (suppresses HM 375 so AutoHazardSensor emits no duplicate circles).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidSplashOfVenomAoe, 6f,
            suppressHeadmarkerId: IconSplashOfVenom, defaultDurationSec: 7.0f));

        // Drop of Venom: single 6y party stack (suppresses universal stack HM 317 to avoid duplicate goal).
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidDropOfVenomAoe, 6f,
            isDonutStack: false, donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconDropOfVenom, defaultDurationSec: 7.0f));

        // Heartsore: 8-player 6y spread (suppresses HM 515 so AutoHazardSensor emits no duplicate circles).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidHeartsoreAoe, 6f,
            suppressHeadmarkerId: IconHeartsore, defaultDurationSec: 7.0f));

        // Heartsick: 2 concurrent 6y party stacks (suppresses HM 517 so AutoHazardSensor does not draw avoid circles).
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidHeartsickAoe, 6f,
            isDonutStack: false, donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconHeartsick, defaultDurationSec: 7.0f));

        // Fracture: 4 simultaneous + 6 staggered 4y single-soak towers (no Omen; unsoaked penalty is 37241).
        ActivatePersistentComponent(new TowerComponent(
            this, AidFractureTower,
            defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));

        // Honey B. Live Sweetheart orbs: moving entities dealing instant 37244 contact hits (no cast/Omen).
        ActivatePersistentComponent(new SweetheartTouchComponent(this));
    }

    /// <summary>
    /// Tracks moving Sweetheart orbs (0x422C) inside the arena and emits continuous 1.5y circle hazards
    /// attributed to instant contact action 37244 (zero-alloc, clears automatically on death/despawn/reset).
    /// </summary>
    private sealed class SweetheartTouchComponent : EncounterComponent
    {
        private const float OrbRadiusYalms = 1.5f;
        private const float MaxArenaDistSq = (ArenaRadiusYalms + 2f) * (ArenaRadiusYalms + 2f);

        public SweetheartTouchComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSweetheartTouch);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId != OidSweetheart || actor.IsDead)
                    continue;
                if (Vector2.DistanceSquared(actor.PosXZ, ArenaCenterXZ) > MaxArenaDistSq)
                    continue;

                sink.SubmitHazard(HazardSpec.Circle(
                    actor.PosXZ,
                    OrbRadiusYalms,
                    world.NowSec,
                    world.NowSec + 1.0f,
                    HazardCertainty.DeterministicStatic,
                    actor.EntityId,
                    AidSweetheartTouch,
                    dangerWeight: 0.7f,
                    actionId: AidSweetheartTouch));
            }
        }
    }
}
