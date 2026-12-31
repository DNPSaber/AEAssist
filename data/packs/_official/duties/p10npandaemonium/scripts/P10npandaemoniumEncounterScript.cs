using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P10npandaemonium;

/// <summary>
/// Hand-verified encounter script for Anabaseios: The Tenth Circle Normal ('p10npandaemonium', T1149 / CFC 938).
/// Replaces Unbounded() with Lumina + FFLogs-verified 3-platform/2-bridge geometry,
/// adds missing Silkspit spread (Icon 462 / 33370), owns web/pillar tethers (57 / 226),
/// fixes Touchdown duration (4s -> 11s), Soul Grasp shared tankbuster duration (5s -> 10.6s),
/// Harrowing Hell raidwide hint (33386), and leaves Omen-backed cones/circles/lines to AutoHazardSensor
/// (which also fixes Dividing Wings 33393 maxCasts: 6 dropping half of the 12 concurrent cones).
/// </summary>
public sealed class P10npandaemoniumEncounterScript : EcsEncounterModule
{
    public const string Key = "p10npandaemonium";
    public const uint MapTerritoryId = 1149u;

    // Verified P10N primary actor OID (FFLogs 8HBt2gqrGfzFwnJM#14 & CYdKcrbjN4W13Jfv#1; zero P10S OIDs).
    public const uint OidBoss = 0x3F19u; // 16153 Pandaemonium

    // Verified P10N action IDs (from both FFLogs v2 normal kill logs + Lumina).
    public const uint AidSilkspitShell = 33369u;
    public const uint AidSilkspitAoe = 33370u;          // Instant 7y spread resolved +10.1s after HM 462
    public const uint AidPandaemoniacPillars = 33373u;
    public const uint AidCrumbleVisual = 33374u;
    public const uint AidCrumbleTower = 33375u;         // 2y tower (Omen 487, exempted by AutoHazardSensor)
    public const uint AidImprisonmentVisual = 33377u;
    public const uint AidCannonVisual = 33379u;
    public const uint AidCannonDonut = 33380u;          // Donut outer=7y, inner=3y (XA=0)
    public const uint AidPandaemoniacRayShell1 = 33381u;
    public const uint AidPandaemoniacRayShell2 = 33383u;
    public const uint AidTouchdownShell = 33384u;
    public const uint AidTouchdownAoe = 33385u;         // 20y lethal circle on central platform (11s cast)
    public const uint AidHarrowingHellCast = 33386u;    // 8-hit raidwide ramp + knockback start (5s cast)
    public const uint AidHarrowingHellHit1 = 33387u;
    public const uint AidHarrowingHellHit2 = 33388u;
    public const uint AidHarrowingHellHit3 = 33389u;
    public const uint AidHarrowingHellHit4 = 33390u;
    public const uint AidHarrowingHellHit5 = 34485u;
    public const uint AidHarrowingHellHit6 = 34486u;
    public const uint AidHarrowingHellHit7 = 34487u;
    public const uint AidHarrowingHellHit8 = 34488u;
    public const uint AidHarrowingHellKb = 33391u;      // 25y non-radial knockback ignoring immunity
    public const uint AidDividingWingsShell = 33392u;
    public const uint AidWickedStepShell = 33394u;
    public const uint AidMeltdownShell = 33398u;        // Line stack shell (5.5s)
    public const uint AidMeltdownHelper = 34722u;       // Invisible helper cue (+6.1s to 33399)
    public const uint AidMeltdownLineStack = 33399u;    // 50x3y line stack resolve
    public const uint AidSoulGraspShell = 33400u;       // 4-hit shared tankbuster shell (5s)
    public const uint AidSoulGraspHit = 33401u;         // 4y shared tankbuster (4 hits ~90.0-94.7s after 84.2s)
    public const uint AidUltima = 33403u;               // Raidwide (5s, ER=50)
    public const uint AidEntanglingWebShell = 34593u;

    // Verified P10N headmarker IDs (from both FFLogs v2 normal kill logs).
    public const uint IconSilkspit = 462u;              // 0x01CE (3-4 players -> 33370 at +10.1s)
    public const uint IconSoulGraspTb = 467u;           // 0x01D3 (shared tankbuster -> 33401)

    // Verified P10N tether IDs (from both FFLogs v2 normal kill logs).
    public const uint TetherSilkspitWeb = 57u;          // 0x0039 Player->Player web tether
    public const uint TetherPillarWeb = 226u;           // 0x00E2 NPC->NPC web tether

    // Multi-platform arena verified by Lumina planmap.lgb (LVD_zone_01), floor mesh n5ra_a1_flo01.mdl,
    // and both FFLogs v2 kill logs (MAIN x=[87.78..111.99] z=[85.65..114.43], WEST x=[71.64..], EAST x=122.79).
    public static readonly ArenaBoundsSpec MainIsland = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 13f, 15f);
    public static readonly ArenaBoundsSpec WestIsland = ArenaBoundsSpec.Rect(new Vector2(75f, 85f), 4f, 15f);
    public static readonly ArenaBoundsSpec EastIsland = ArenaBoundsSpec.Rect(new Vector2(125f, 85f), 4f, 15f);

    private static readonly Vector2[] MainPoly = MakeRect(new Vector2(100f, 100f), 13f, 15f);
    private static readonly Vector2[] WestPoly = MakeRect(new Vector2(75f, 85f), 4f, 15f);
    private static readonly Vector2[] EastPoly = MakeRect(new Vector2(125f, 85f), 4f, 15f);
    private static readonly Vector2[] LeftBridgePoly = MakeRect(new Vector2(83f, 92.5f), 4f, 1.75f);
    private static readonly Vector2[] RightBridgePoly = MakeRect(new Vector2(117f, 92.5f), 4f, 1.75f);

    public static readonly ArenaBoundsSpec DefaultArena =
        ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([MainPoly, WestPoly, EastPoly]));
    public static readonly ArenaBoundsSpec ArenaWithLeftBridge =
        ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([MainPoly, WestPoly, EastPoly, LeftBridgePoly]));
    public static readonly ArenaBoundsSpec ArenaWithRightBridge =
        ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([MainPoly, WestPoly, EastPoly, RightBridgePoly]));
    public static readonly ArenaBoundsSpec MultiPlatformArena =
        ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([MainPoly, WestPoly, EastPoly, LeftBridgePoly, RightBridgePoly]));

    private const ushort ModIdBridges = 10;
    private const short ModPrioBridges = 20;

    private static Vector2[] MakeRect(Vector2 center, float halfW, float halfL) =>
    [
        new Vector2(center.X - halfW, center.Y - halfL),
        new Vector2(center.X + halfW, center.Y - halfL),
        new Vector2(center.X + halfW, center.Y + halfL),
        new Vector2(center.X - halfW, center.Y + halfL)
    ];

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P10npandaemoniumEncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Omen-backed casts (33371, 33372, 33378, 33382, 33393, 33395, 33396) are intentionally left
        // to AutoHazardSensor (fixing Dividing Wings 33393 maxCasts: 6 truncation on 12 concurrent cones).
        b.BaseArena(DefaultArena);
        b.Oid(OidBoss, 10, isBoss: true);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMeltdownShell, statusId: 0u, severity: 2, hintCode: "meltdown");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHarrowingHellCast, statusId: 0u, severity: 4, hintCode: "harrowing_hell");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidSoulGraspShell, statusId: 0u, severity: 4, hintCode: "soul_grasp");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUltima, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new PlatformBridgeComponent(this));
        ActivatePersistentComponent(new WebAndTetherOwnershipComponent(this));

        // Touchdown: 20y lethal circle covering main platform (11s cast; exact duration overrides 4s default).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidTouchdownAoe, HazardShape.Circle, 20f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 11.0f));

        // Cannon donut: outer 7y, inner 3y (XA=0 in Lumina).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidCannonDonut, HazardShape.Donut, 7f, 3f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));

        // Silkspit: HM 462 -> instant 7y spread (33370) at +10.1s.
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconSilkspit, 7f, durationSec: 10.1f, clearActionId: AidSilkspitAoe));

        // Soul Grasp: 4-hit shared tankbuster (HM 467 -> 33401 hits ~5.8-10.5s after marker).
        ActivatePersistentComponent(new SharedTankbusterComponent(
            this, 4f, actionId: AidSoulGraspHit, iconId: IconSoulGraspTb, defaultDurationSec: 10.6f));

        // Pandaemoniac Meltdown: 50x3y line stack (~6.1s from helper 34722).
        ActivatePersistentComponent(new LineStackComponent(
            this, 0u, AidMeltdownLineStack, lengthYalms: 50f, halfWidthYalms: 3f,
            durationSec: 6.2f, castActionId: AidMeltdownHelper));

        // Harrowing Hell knockback: 25y non-radial ignoring immunity.
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidHarrowingHellKb, 25f, isRadial: false, ignoreImmunity: true, isDrawIn: false));

        // Crumble towers (Omen 487 is exempted by AutoHazardSensor).
        ActivatePersistentComponent(new TowerComponent(
            this, AidCrumbleTower, defaultRadiusYalms: 2f, defaultMinSoakers: 1, defaultMaxSoakers: 2));
    }

    internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
    {
        SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
        TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
        MechWorld.FlushDestroyQueue();
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    internal void ClearArenaModifierSynced(ushort modifierId)
    {
        ClearArenaModifier(modifierId);
        var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
        if (idx >= 0)
        {
            MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
            MechWorld.FlushDestroyQueue();
        }
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    /// <summary>
    /// Publishes the 3 verified islands, dynamically toggles left/right bridges via Lumina-verified
    /// MapEffect indices 0x02 (Right Bridge) and 0x03 (Left Bridge) with states 0x00020001/0x00080004,
    /// and tracks the Parted Plumes center voidzone on MapEffect index 0x04.
    /// </summary>
    private sealed class PlatformBridgeComponent : EncounterComponent
    {
        private bool _lBridgeActive;
        private bool _rBridgeActive;
        private bool _centerVoidzoneActive;

        public PlatformBridgeComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _lBridgeActive = false;
            _rBridgeActive = false;
            _centerVoidzoneActive = false;
            if (Module is P10npandaemoniumEncounterScript ecs)
                ecs.ClearArenaModifierSynced(ModIdBridges);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State is not (0x00020001u or 0x00080004u))
                return;

            if (mapEffect.Index == 0x04)
            {
                _centerVoidzoneActive = mapEffect.State == 0x00020001u;
                return;
            }

            if (mapEffect.Index == 0x02)
                _rBridgeActive = mapEffect.State == 0x00020001u;
            else if (mapEffect.Index == 0x03)
                _lBridgeActive = mapEffect.State == 0x00020001u;
            else
                return;

            if (Module is not P10npandaemoniumEncounterScript ecs)
                return;

            var bounds = (_lBridgeActive, _rBridgeActive) switch
            {
                (true, true) => MultiPlatformArena,
                (true, false) => ArenaWithLeftBridge,
                (false, true) => ArenaWithRightBridge,
                _ => DefaultArena
            };
            ecs.SetArenaModifierSynced(ModIdBridges, ModPrioBridges, ArenaModifierOp.ReplaceOuter, in bounds);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var elevY = world.Player.PositionYalms.Y;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = MainIsland, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = WestIsland, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 2, Bounds = EastIsland, ElevationY = elevY, IsWalkableNow = true });

            if (_lBridgeActive)
            {
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 1001u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 0,
                    ToIslandId = 1,
                    TriggerXZ = new Vector2(87f, 92.5f),
                    TriggerRadiusYalms = 2f,
                    LandingXZ = new Vector2(78f, 92.5f)
                });
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 1002u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 1,
                    ToIslandId = 0,
                    TriggerXZ = new Vector2(79f, 92.5f),
                    TriggerRadiusYalms = 2f,
                    LandingXZ = new Vector2(88f, 92.5f)
                });
            }

            if (_rBridgeActive)
            {
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 1003u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 0,
                    ToIslandId = 2,
                    TriggerXZ = new Vector2(113f, 92.5f),
                    TriggerRadiusYalms = 2f,
                    LandingXZ = new Vector2(122f, 92.5f)
                });
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 1004u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 2,
                    ToIslandId = 0,
                    TriggerXZ = new Vector2(121f, 92.5f),
                    TriggerRadiusYalms = 2f,
                    LandingXZ = new Vector2(112f, 92.5f)
                });
            }

            if (_centerVoidzoneActive)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    originXZ: new Vector2(100f, 100f),
                    radiusYalms: 8f,
                    startSec: world.NowSec,
                    endSec: world.NowSec + 10f,
                    id: 0x04020001u,
                    dangerWeight: 5f,
                    actionId: 0u));
            }
        }
    }

    /// <summary>
    /// Owns verified P10N tethers (57 player web, 226 NPC pillar web) to prevent AutoHazardSensor
    /// from emitting spurious 2y capsule walls, and owns non-hazard cast shells and Harrowing Hell hits.
    /// </summary>
    private sealed class WebAndTetherOwnershipComponent : EncounterComponent
    {
        public WebAndTetherOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherSilkspitWeb);
            sink.RegisterOwnedTetherId(TetherPillarWeb);

            sink.RegisterOwnedActionId(AidSilkspitShell);
            sink.RegisterOwnedActionId(AidPandaemoniacPillars);
            sink.RegisterOwnedActionId(AidCrumbleVisual);
            sink.RegisterOwnedActionId(AidImprisonmentVisual);
            sink.RegisterOwnedActionId(AidCannonVisual);
            sink.RegisterOwnedActionId(AidPandaemoniacRayShell1);
            sink.RegisterOwnedActionId(AidPandaemoniacRayShell2);
            sink.RegisterOwnedActionId(AidTouchdownShell);
            sink.RegisterOwnedActionId(AidHarrowingHellHit1);
            sink.RegisterOwnedActionId(AidHarrowingHellHit2);
            sink.RegisterOwnedActionId(AidHarrowingHellHit3);
            sink.RegisterOwnedActionId(AidHarrowingHellHit4);
            sink.RegisterOwnedActionId(AidHarrowingHellHit5);
            sink.RegisterOwnedActionId(AidHarrowingHellHit6);
            sink.RegisterOwnedActionId(AidHarrowingHellHit7);
            sink.RegisterOwnedActionId(AidHarrowingHellHit8);
            sink.RegisterOwnedActionId(AidDividingWingsShell);
            sink.RegisterOwnedActionId(AidWickedStepShell);
            sink.RegisterOwnedActionId(AidEntanglingWebShell);
        }
    }
}
