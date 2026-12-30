using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T09seiryu;

/// <summary>
/// Encounter script for The Wreath of Snakes Normal ('t09seiryu', T824 / CFC 637).
/// Verified against offline Lumina action geometry, planmap.lgb (Cylinder r=20), and existing BMR baseline.
/// No independent FFLogs normal zone exists; runtime-only signals (exact add OIDs, 14343 cone angle,
/// 15389/15392 tether timing, MapEffect) are intentionally unfabricated pending combat-log-v1.
/// Strictly isolated from EX8 Seiryu (T825 / CFC 638: OID 0x25EC, actions 14275/14281/14291/14301-14328/15393, tether 57).
/// </summary>
public sealed class T09seiryuEncounterScript : EcsEncounterModule
{
    public const string Key = "t09seiryu";
    public const uint MapTerritoryId = 824u;

    // Verified T09 Seiryu normal boss OID.
    public const uint OidBoss = 0x25F4u;

    // Verified T09 AoE ActionIds (Lumina geometries & cast durations).
    public const uint AidYangBladeSeal = 14342u;       // 6.5s, CT=4, rect 50.5x2, Omen=179
    public const uint AidHandprintCone = 14344u;       // 4.5s, CT=13, cone 40/1.571, Omen=0
    public const uint AidGreatHandprint = 14345u;      // 5.0s, CT=2, circle 5, Omen=178
    public const uint AidMountainKagura = 14355u;      // 5.0s, CT=4, rect 62.7x3, Omen=138
    public const uint AidHundredTonzeSwing = 15390u;   // 4.0s, CT=2, circle 16, Omen=1
    public const uint AidStrengthOfSpirit = 15391u;    // 3.0s, CT=3, cone 44/0.524, Omen=3

    // Verified T09 Knockback / Spread / TankBuster / Tether / LineStack ActionIds.
    public const uint AidInfirmSoul = 14333u;          // 5.0s, CT=2, circle 4 tankbuster
    public const uint AidSerpentDescending = 14340u;   // 6.0s, CT=2, circle 5 spread (HM 169)
    public const uint AidGreatHandprintKb = 14346u;    // 5.0s, CT=2, ER=21, radial KB 10y, Omen=203
    public const uint AidSerpentsEdgeKb = 14349u;      // 7.5s, CT=2, ER=21, directional KB 25y
    public const uint AidBlueChargeStack = 15388u;     // 0.0s, CT=4, line stack 83x2.5 (helper 14319)
    public const uint AidRedChargeBait = 15389u;       // 0.0s, CT=4, rect 82.6x2.5 bait (TH 17)
    public const uint AidStrengthSpiritBait = 15392u;  // 6.0s, CT=1, cone 44/0.524 bait (TH 17)
    public const uint AidForbiddenArtsStack = 15474u;  // 0.0s, CT=4, line stack 84.4x4 (helper 14277)

    // SE shared line-stack helpers verified via Lumina (CT=1, R=100, cat=4).
    public const uint AidForbiddenArtsHelper = 14277u;
    public const uint AidBlueChargeHelper = 14319u;

    // Verified T09 Raidwide ActionIds.
    public const uint AidFifthElement = 14334u;        // 4.0s, CT=2, ER=100 (also triggers Phase 2 outer water)
    public const uint AidDragonsWake = 14336u;         // 24.0s, CT=2, ER=80

    // Verified T09 non-hazard shells / transition events (strictly within T09 block).
    public const uint AidSerpentsEdgeShell = 14332u;   // 20.0s, CT=2, ER=50 transition check
    public const uint AidForbiddenArtsTwin = 14335u;   // 0.0s, CT=4 resolve twin of 15474
    public const uint AidSummonShiki = 14337u;         // 3.0s, CT=1 add summon shell
    public const uint AidYinYangSigil = 14338u;        // 0.0s, CT=1 sigil telegraph
    public const uint AidSerpentEyeSigil = 14339u;     // 0.0s, CT=1 sigil telegraph
    public const uint AidExplosionA = 14347u;          // 0.0s, CT=2, ER=80 instant resolve
    public const uint AidExplosionB = 14348u;          // 0.0s, CT=2, ER=80 instant resolve
    public const uint AidStrengthSpiritShell = 14356u; // 6.0s, CT=1 warning shell for 15391/15392

    // Verified baseline headmarker and tether.
    public const uint IconSerpentDescending = 169u;    // 0x00A9 -> 14340 spread (6.0s)
    public const uint TetherBait = 17u;                // 0x0011 -> 15392 / 15389

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T09seiryuEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Phase 1 circle r=19.5 verified against planmap.lgb LVD_maprange_01/LVD_common_01 Cylinder r=20.
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19.5f));
        b.Oid(OidBoss, 10, isBoss: true);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default truncation/inflation).
        // Clean Omen actions 14330/14331/14351-14354 (Omen=221-224), 14341 (Omen=230), and 14350 (Omen=229)
        // are intentionally left out of ownership for AutoHazardSensor.
        b.SimpleAoe(AidGreatHandprint, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidMountainKagura, HazardShape.Rect, 62.7f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidStrengthOfSpirit, HazardShape.Cone, 44f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidYangBladeSeal, HazardShape.Rect, 50.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.5f);
        b.SimpleAoe(AidHandprintCone, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.5f);
        b.SimpleAoe(AidHundredTonzeSwing, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Phase2ArenaLayersComponent(this));
        ActivatePersistentComponent(new KnockbackComponent(this, AidGreatHandprintKb, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, AidForbiddenArtsStack, lengthYalms: 84.4f, halfWidthYalms: 4f, durationSec: 5.2f, castActionId: AidForbiddenArtsHelper));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconSerpentDescending, 5f, durationSec: 6.0f, clearActionId: AidSerpentDescending));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 44f, 0.524f, actionId: AidStrengthSpiritBait, iconId: 0u, tetherId: TetherBait, isTankBuster: false, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: AidInfirmSoul, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new KnockbackComponent(this, AidSerpentsEdgeKb, 25f, isRadial: false, ignoreImmunity: true, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 82.6f, 2.5f, actionId: AidRedChargeBait, iconId: 0u, tetherId: TetherBait, isTankBuster: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, AidBlueChargeStack, lengthYalms: 83f, halfWidthYalms: 2.5f, durationSec: 5.9f, castActionId: AidBlueChargeHelper));
        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidFifthElement, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidDragonsWake, Severity = 3, HintCode = "raidwide" }
            ]));
        ActivatePersistentComponent(new SeiryuOwnershipComponent(this));
    }

    /// <summary>
    /// Claims ownership of verified T09 Lumina CT=1 / transition shells without fabricating
    /// any unverified runtime headmarker, tether, add OID, or MapEffect IDs.
    /// </summary>
    private sealed class SeiryuOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedShellActions =
        [
            AidSerpentsEdgeShell,
            AidForbiddenArtsTwin,
            AidSummonShiki,
            AidYinYangSigil,
            AidSerpentEyeSigil,
            AidExplosionA,
            AidExplosionB,
            AidStrengthSpiritShell
        ];

        public SeiryuOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedShellActions.Length; i++)
                sink.RegisterOwnedActionId(OwnedShellActions[i]);
        }
    }

    private sealed class Phase2ArenaLayersComponent : EncounterComponent
    {
        private const ushort ModIdPhase2 = 10;
        private const short ModPrioPhase2 = 20;
        private static readonly Vector2 ArenaCenter = new(100f, 100f);
        private static readonly ArenaBoundsSpec OuterWaterBounds = ArenaBoundsSpec.Circle(ArenaCenter, 44.5f);
        private static readonly ArenaBoundsSpec InnerPlatformBounds = ArenaBoundsSpec.Circle(ArenaCenter, 20f);
        private bool _phase2;

        public Phase2ArenaLayersComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _phase2 = false;
            Module.ClearArenaModifier(ModIdPhase2);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFifthElement && !_phase2)
            {
                _phase2 = true;
                Module.SetArenaModifier(ModIdPhase2, ModPrioPhase2, ArenaModifierOp.ReplaceOuter, in OuterWaterBounds);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_phase2)
                return;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = OuterWaterBounds, ElevationY = -0.8f, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = InnerPlatformBounds, ElevationY = 0f, IsWalkableNow = true });
        }
    }
}
