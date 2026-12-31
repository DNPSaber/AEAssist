using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ch01;

/// <summary>
/// The Cloud of Darkness (Chaotic) (Ch01) self-contained encounter script.
/// Ported from BossModReborn Dawntrail/Chaotic/Ch01CloudOfDarkness (CFC 1010, Territory 1241).
/// Uses EcsEncounterModule lifecycle and DutyEcsBuilder blueprint so persistent components
/// and RegisterOwnedIds(IMechanicSink) execute on every reset and frame.
/// </summary>
public sealed class Ch01EncounterScript : EcsEncounterModule
{
    public const string Key = "ch01";
    public const uint MapTerritoryId = 1241u;
    public const float ArenaRadiusYalms = 40f;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public static readonly Vector2 P1VortexOriginXZ = new(100f, 76.28427f);
    private const float DegToRad = MathF.PI / 180f;

    // -------------------------------------------------------------------------
    // Object IDs (BMR Ch01CloudOfDarknessEnums.cs)
    // -------------------------------------------------------------------------
    public const uint OidBoss = 0x461Eu;
    public const uint OidStygianShadow = 0x461Fu;
    public const uint OidAtomos = 0x4620u;
    public const uint OidDeathsHand = 0x4621u;
    public const uint OidStygianTendrils = 0x4622u;
    public const uint OidCloudletOfDarkness = 0x4623u;
    public const uint OidBallOfNaught = 0x4624u;
    public const uint OidSinisterEye = 0x4626u;
    public const uint OidEvilSeed = 0x1E9B3Bu;

    // -------------------------------------------------------------------------
    // Action IDs (BMR Ch01CloudOfDarknessEnums.cs)
    // -------------------------------------------------------------------------
    public const uint AidBladeOfDarknessL = 40443u;
    public const uint AidBladeOfDarknessLAoe = 40444u;
    public const uint AidBladeOfDarknessR = 40445u;
    public const uint AidBladeOfDarknessRAoe = 40446u;
    public const uint AidBladeOfDarknessC = 40447u;
    public const uint AidBladeOfDarknessCAoe = 40448u;

    public const uint AidDelugeOfDarkness2 = 40449u;
    public const uint AidFloodOfDarkness2 = 40455u;
    public const uint AidDarkDominion = 40456u;

    public const uint AidGhastlyGloomCross = 40457u;
    public const uint AidGhastlyGloomCrossAoe = 40458u;
    public const uint AidGhastlyGloomDonut = 40459u;
    public const uint AidGhastlyGloomDonutAoe = 40460u;

    public const uint AidChaosCondensedParticleBeam = 40461u;
    public const uint AidChaosCondensedParticleBeamAoe1 = 40462u;
    public const uint AidChaosCondensedParticleBeamAoe2 = 40463u;
    public const uint AidDiffusiveForceParticleBeam = 40464u;
    public const uint AidDiffusiveForceParticleBeamAoe1 = 40465u;
    public const uint AidDiffusiveForceParticleBeamAoe2 = 40466u;

    public const uint AidActivePivotParticleBeamCw = 40467u;
    public const uint AidActivePivotParticleBeamCcw = 40469u;
    public const uint AidActivePivotParticleBeamAoe = 40471u;

    public const uint AidParticleConcentration = 40472u;
    public const uint AidParticleBeam1Fail = 40473u;
    public const uint AidParticleBeam1 = 40474u;
    public const uint AidParticleBeam2 = 40475u;
    public const uint AidParticleBeam3 = 40476u;
    public const uint AidParticleBeam2Fail = 41346u;
    public const uint AidParticleBeam3Fail = 41347u;

    public const uint AidFeintParticleBeam = 40477u;
    public const uint AidFeintParticleBeamAoeFirst = 40478u;
    public const uint AidFeintParticleBeamAoeRest = 40479u;

    public const uint AidThirdArtOfDarknessR = 40480u;
    public const uint AidArtOfDarknessAoeR = 40482u;
    public const uint AidThirdArtOfDarknessL = 40483u;
    public const uint AidArtOfDarknessAoeL = 40485u;
    public const uint AidHyperFocusedParticleBeamAoe = 40487u;
    public const uint AidMultiProngedParticleBeamAoe = 40489u;

    public const uint AidEvilSeed = 40490u;
    public const uint AidEvilSeedAoe = 40491u;
    public const uint AidThornyVine = 40492u;
    public const uint AidThornyVineAoe = 40493u;

    public const uint AidCoreLateralPhaser = 40495u;
    public const uint AidLateralCorePhaser = 40496u;
    public const uint AidPhaser = 40497u;

    public const uint AidCurseOfDarkness = 40498u;
    public const uint AidCurseOfDarknessAoe = 40499u;
    public const uint AidDarkEnergyParticleBeam = 40500u;

    public const uint AidExcruciate = 40502u;
    public const uint AidFloodOfDarknessAdd = 40503u;

    public const uint AidGrimEmbraceForward = 40505u;
    public const uint AidGrimEmbraceBackward = 40506u;
    public const uint AidGrimEmbraceAoe = 40508u;

    public const uint AidDelugeOfDarkness1 = 40509u;
    public const uint AidFloodOfDarkness1 = 40510u;
    public const uint AidRazingVolleyParticleBeam = 40511u;

    public const uint AidRapidSequenceParticleBeam = 40512u;
    public const uint AidRapidSequenceParticleBeamRepeat = 40513u;
    public const uint AidRapidSequenceParticleBeamAoe = 40514u;

    public const uint AidDeath = 40515u;
    public const uint AidDeathVortex = 40516u;
    public const uint AidDeathAoe1 = 40517u;
    public const uint AidDeathAoe2 = 40518u;
    public const uint AidEndeathVortex = 40519u;
    public const uint AidEndeathAoe1 = 40520u;
    public const uint AidEndeathAoe2 = 40521u;
    public const uint AidAeroKnockback = 40522u;
    public const uint AidAeroAoe = 40523u;
    public const uint AidAero = 40524u;
    public const uint AidEnaeroKnockback = 40525u;
    public const uint AidEnaeroAoe = 40526u;

    public const uint AidBreakBoss = 40527u;
    public const uint AidBreakBossAoe = 40528u;
    public const uint AidBreakEye = 40529u;
    public const uint AidBreakEyeAoe = 40530u;

    public const uint AidEndeath = 40531u;
    public const uint AidEnaero = 40532u;
    public const uint AidEnrage = 40533u;

    public const uint AidFlare = 40536u;
    public const uint AidFlareAoe = 40537u;
    public const uint AidUnholyDarkness = 41261u;
    public const uint AidUnholyDarknessAoe = 41262u;

    public const uint AidLoomingChaosAdd = 41673u;
    public const uint AidLoomingChaosBoss = 41674u;
    public const uint AidLoomingChaosAoe = 41675u;

    // -------------------------------------------------------------------------
    // Status IDs (BMR Ch01CloudOfDarknessEnums.cs)
    // -------------------------------------------------------------------------
    public const uint SidCurseOfDarkness = 2387u;
    public const uint SidInnerDarkness = 4177u;
    public const uint SidOuterDarkness = 4178u;
    public const uint SidDeadlyEmbrace = 4181u;

    // -------------------------------------------------------------------------
    // Icon IDs (BMR Ch01CloudOfDarknessEnums.cs)
    // -------------------------------------------------------------------------
    public const uint IconThornyVineBait = 12u;
    public const uint IconUnholyDarkness = 100u;
    public const uint IconFeintParticleBeam = 197u;
    public const uint IconThirdArtLeft = 239u;
    public const uint IconThirdArtRight = 240u;
    public const uint IconThirdArtStack = 241u;
    public const uint IconThirdArtSpread = 242u;
    public const uint IconExcruciate = 342u;
    public const uint IconFlare = 346u;
    public const uint IconEvilSeed = 551u;
    public const uint IconGrimEmbraceCountdown = 552u;
    public const uint IconRotateCw = 564u;
    public const uint IconRotateCcw = 565u;
    public const uint IconThornyVineHatch = 569u;

    // -------------------------------------------------------------------------
    // Tether IDs (BMR Ch01CloudOfDarknessEnums.cs)
    // -------------------------------------------------------------------------
    public const uint TetherThornyVine = 18u;
    public const uint TetherLoomingChaos = 38u;
    public const uint TetherGrimEmbraceForward = 300u;
    public const uint TetherGrimEmbraceBackward = 301u;

    // -------------------------------------------------------------------------
    // Director Update & MapEffect constants
    // -------------------------------------------------------------------------
    private const uint DirectorUpdateArenaChange = 0x8000000Du;
    private const uint ArenaStateDefault = 0x10000000u;
    private const uint ArenaStatePhase2 = 0x20000000u;
    private const uint ArenaStatePhase1Diamond = 0x40000000u;

    private const uint MapStateAppear = 0x00020001u;
    private const uint MapStateDisappear = 0x00080004u;
    private const uint MapStateOccupied = 0x00200010u;
    private const uint MapStateWarn = 0x00800040u;
    private const uint MapStateClear = 0x00040004u;

    internal const ushort ModIdP1Diamond = 10;
    internal const short ModPrioP1Diamond = 10;
    internal const ushort ModIdP2OuterOn = 20;
    internal const short ModPrioP2OuterOn = 20;
    internal const ushort ModIdP2OuterOff = 30;
    internal const short ModPrioP2OuterOff = 30;

    public Ch01EncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;
    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));
        b.SimpleAoe(AidPhaser, HazardShape.Cone, 23f, 30f * DegToRad, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);

        b.CombatHint(CombatHintKind.Interrupt, actionId: AidFloodOfDarknessAdd, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDelugeOfDarkness1, severity: 4, hintCode: "deluge_1");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFloodOfDarkness1, severity: 4, hintCode: "flood_1");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDelugeOfDarkness2, severity: 4, hintCode: "deluge_2");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFloodOfDarkness2, severity: 4, hintCode: "flood_2");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDarkDominion, severity: 3, hintCode: "dark_dominion");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCurseOfDarknessAoe, severity: 3, hintCode: "curse_of_darkness");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLoomingChaosAoe, severity: 4, hintCode: "looming_chaos");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidExcruciate, severity: 4, hintCode: "excruciate");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEnrage, severity: 5, hintCode: "enrage");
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

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Keep <= EncounterModule.DefaultInitialPoolCapacity (32) persistent components.
        // 18 custom/helper components total; SimpleAoe and CombatHints are declared in BuildBlueprint.
        ActivatePersistentComponent(new ArenaAndPhaseComponent(this));
        ActivatePersistentComponent(new BladeOfDarknessComponent(this));
        ActivatePersistentComponent(new GrimEmbraceComponent(this));
        ActivatePersistentComponent(new RazingVolleyComponent(this));
        ActivatePersistentComponent(new EnaeroEndeathComponent(this));
        ActivatePersistentComponent(new BreakGazeComponent(this));
        ActivatePersistentComponent(new RapidSequenceComponent(this));
        var flareAndUnholy = ActivatePersistentComponent(new FlareAndUnholyComponent(this));
        ActivatePersistentComponent(new Phase2CellsAndTargetsComponent(this));
        ActivatePersistentComponent(new DarkEnergyComponent(this));
        ActivatePersistentComponent(new ThirdArtOfDarknessComponent(this));
        ActivatePersistentComponent(new ParticleConcentrationComponent(this, flareAndUnholy));
        ActivatePersistentComponent(new GhastlyGloomComponent(this));
        ActivatePersistentComponent(new EvilSeedAndThornyVineComponent(this));
        ActivatePersistentComponent(new ChaosAndDiffusiveComponent(this));
        ActivatePersistentComponent(new ActivePivotComponent(this));
        ActivatePersistentComponent(new ChasingAoeComponent(this, AidFeintParticleBeamAoeFirst, AidFeintParticleBeamAoeRest, 3f, intervalSec: 0.4f, numHits: 18, iconId: IconFeintParticleBeam));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: AidExcruciate, iconId: IconExcruciate, tetherId: 0u, isTankBuster: true));
    }

    // -------------------------------------------------------------------------
    // Shared helpers (zero-alloc)
    // -------------------------------------------------------------------------
    private static float DistanceSq(Vector2 a, Vector2 b) => Vector2.DistanceSquared(a, b);

    // =========================================================================
    // 1. Dynamic Arena Bounds, Transitions & Dark Dominion Ring Telegraph
    // =========================================================================
    private sealed class ArenaAndPhaseComponent : EncounterComponent
    {
        private static readonly Vector2[] DiamondVerts =
        [
            new(115f, 63f),
            new(128.28427f, 76.28427f),
            new(100f, 104.56854f),
            new(71.71573f, 76.28427f),
            new(85f, 63f),
        ];

        private static readonly ArenaBoundsSpec DefaultBoundsSpec = ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms);
        private static readonly ArenaBoundsSpec DiamondBoundsSpec = ArenaBoundsSpec.ConvexPolygon(DiamondVerts);
        private static readonly ArenaBoundsSpec P2OuterRingOffBounds = BuildP2BoundsOuterOff();
        private static readonly ArenaBoundsSpec P2OuterRingOnBounds = BuildP2BoundsOuterOn();

        private readonly Ch01EncounterScript _script;
        private bool _inP2;
        private bool _outerRingDangerous;
        private float _telegraphEndSec;
        private byte _telegraphMode; // 0=none, 1=diamond, 2=p2, 3=donut

        public ArenaAndPhaseComponent(Ch01EncounterScript module) : base(module)
        {
            _script = module;
        }

        private static ArenaBoundsSpec BuildP2BoundsOuterOff()
        {
            // When outer ring (r=34..40) is cut off, clamp outer circle to r=34 and cut out voids.
            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[15];
            var idx = 0;
            // Center hole
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(100f, 100f), 12f, 12f);
            // North / South center gaps
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(100f, 70f), 12f, 12f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(100f, 130f), 12f, 12f);
            // Outer corners beyond cross arms (z < 82 or z > 118)
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(71f, 70f), 11f, 12f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(129f, 70f), 11f, 12f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(71f, 130f), 11f, 12f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(129f, 130f), 11f, 12f);
            // Gaps between horizontal bars and side platforms
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(71f, 90.25f), 11f, 2.25f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(71f, 109.75f), 11f, 2.25f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(129f, 90.25f), 11f, 2.25f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(129f, 109.75f), 11f, 2.25f);
            // Gaps beside horizontal bars outside x=76 / x=124
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(68f, 85f), 8f, 3f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(68f, 115f), 8f, 3f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(132f, 85f), 8f, 3f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(132f, 115f), 8f, 3f);
            return ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 34f, 0f, cutouts[..idx]);
        }

        private static ArenaBoundsSpec BuildP2BoundsOuterOn()
        {
            // Keep outer ring r=34..40 intact while carving the center hole and inner voids inside r<34.
            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[7];
            var idx = 0;
            // Center hole (max corner distance ~17y)
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(100f, 100f), 12f, 12f);
            // Inner north / south voids clipped inside r<=33.5
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(100f, 75.5f), 12f, 6.5f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(100f, 124.5f), 12f, 6.5f);
            // Inner side-platform / bar gaps clipped inside r<=33.5
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(75.5f, 90.25f), 6.5f, 2.25f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(75.5f, 109.75f), 6.5f, 2.25f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(124.5f, 90.25f), 6.5f, 2.25f);
            cutouts[idx++] = ArenaCutout.Rect(new Vector2(124.5f, 109.75f), 6.5f, 2.25f);
            return ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, ArenaRadiusYalms, 0f, cutouts[..idx]);
        }

        public override void Reset()
        {
            _inP2 = false;
            _outerRingDangerous = false;
            _telegraphEndSec = 0f;
            _telegraphMode = 0;
            _script.ClearArenaModifierSynced(ModIdP2OuterOff);
            _script.ClearArenaModifierSynced(ModIdP2OuterOn);
            _script.ClearArenaModifierSynced(ModIdP1Diamond);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // DarkDominion spatial donut telegraph is handled here; raidwide hint is declared in BuildBlueprint.
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x00)
            {
                if (mapEffect.State == MapStateOccupied)
                {
                    _telegraphMode = 1;
                    _telegraphEndSec = mapEffect.ObservedAtSec + 9f;
                }
                else if (mapEffect.State == MapStateAppear)
                {
                    _telegraphMode = 2;
                    _telegraphEndSec = mapEffect.ObservedAtSec + 9f;
                }
                else if (mapEffect.State == MapStateClear)
                {
                    _telegraphMode = 0;
                    _telegraphEndSec = 0f;
                }
            }
            else if (mapEffect.Index == 0x02)
            {
                if (mapEffect.State == MapStateAppear)
                {
                    _inP2 = true;
                    _outerRingDangerous = true;
                    _telegraphMode = 0;
                    _telegraphEndSec = 0f;
                    _script.ClearArenaModifierSynced(ModIdP1Diamond);
                    _script.SetArenaModifierSynced(ModIdP2OuterOff, ModPrioP2OuterOff, ArenaModifierOp.ReplaceOuter, in P2OuterRingOffBounds);
                }
                else if (mapEffect.State == MapStateDisappear)
                {
                    _inP2 = true;
                    _outerRingDangerous = false;
                    _telegraphMode = 0;
                    _telegraphEndSec = 0f;
                    _script.ClearArenaModifierSynced(ModIdP2OuterOff);
                    _script.ClearArenaModifierSynced(ModIdP1Diamond);
                    _script.SetArenaModifierSynced(ModIdP2OuterOn, ModPrioP2OuterOn, ArenaModifierOp.ReplaceOuter, in P2OuterRingOnBounds);
                }
            }
        }

        public override void OnDirectorUpdate(in DirectorUpdateEvent directorUpdate)
        {
            if (directorUpdate.UpdateId != DirectorUpdateArenaChange)
                return;

            switch (directorUpdate.Param1)
            {
                case ArenaStateDefault:
                    _inP2 = false;
                    _outerRingDangerous = false;
                    _telegraphMode = 0;
                    _telegraphEndSec = 0f;
                    _script.ClearArenaModifierSynced(ModIdP2OuterOff);
                    _script.ClearArenaModifierSynced(ModIdP2OuterOn);
                    _script.ClearArenaModifierSynced(ModIdP1Diamond);
                    break;
                case ArenaStatePhase2:
                    _inP2 = true;
                    _outerRingDangerous = false;
                    _telegraphMode = 0;
                    _telegraphEndSec = 0f;
                    _script.ClearArenaModifierSynced(ModIdP2OuterOff);
                    _script.ClearArenaModifierSynced(ModIdP1Diamond);
                    _script.SetArenaModifierSynced(ModIdP2OuterOn, ModPrioP2OuterOn, ArenaModifierOp.ReplaceOuter, in P2OuterRingOnBounds);
                    break;
                case ArenaStatePhase1Diamond:
                    _inP2 = false;
                    _outerRingDangerous = false;
                    _telegraphMode = 0;
                    _telegraphEndSec = 0f;
                    _script.ClearArenaModifierSynced(ModIdP2OuterOff);
                    _script.ClearArenaModifierSynced(ModIdP2OuterOn);
                    _script.SetArenaModifierSynced(ModIdP1Diamond, ModPrioP1Diamond, ArenaModifierOp.ReplaceOuter, in DiamondBoundsSpec);
                    break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDarkDominion)
            {
                _telegraphMode = 3;
                _telegraphEndSec = cast.EndSec > nowSec ? cast.EndSec + 1.5f : nowSec + 9f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_telegraphMode != 0 && world.NowSec > _telegraphEndSec)
                _telegraphMode = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_inP2 && _outerRingDangerous)
            {
                sink.SubmitHazard(HazardSpec.Donut(ArenaCenterXZ, 34f, 40f, world.NowSec, world.NowSec + 1f, id: 0x010002u, dangerWeight: 5f, actionId: AidDarkDominion));
            }
            else if (_telegraphMode == 3 && world.NowSec < _telegraphEndSec)
            {
                sink.SubmitHazard(HazardSpec.Donut(ArenaCenterXZ, 34f, 40f, world.NowSec, _telegraphEndSec, id: AidDarkDominion, dangerWeight: 4f, actionId: AidDarkDominion));
            }
            else if (_telegraphMode == 1 && world.NowSec < _telegraphEndSec)
            {
                // Transition telegraph: keep players inside the upcoming P1 diamond south edge.
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 125f), 0f, 20f, 40f, world.NowSec, _telegraphEndSec, id: 0x010001u, dangerWeight: 3f, actionId: AidDarkDominion));
                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 0x010001u, Kind = RadarMarkerKind.Landmark, PosXZ = new Vector2(100f, 80f), RadiusYalms = 2f, Label = "P1_ARENA", ExpiresAtSec = _telegraphEndSec });
            }
            else if (_telegraphMode == 2 && world.NowSec < _telegraphEndSec)
            {
                // P2 arena transition telegraph: center hole and outer ring will become unsafe.
                sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ, 0f, 12f, 12f, world.NowSec, _telegraphEndSec, backLengthYalms: 12f, id: 0x010003u, dangerWeight: 3f, actionId: AidDarkDominion));
                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 0x010003u, Kind = RadarMarkerKind.Landmark, PosXZ = new Vector2(100f, 85f), RadiusYalms = 2f, Label = "P2_ARENA", ExpiresAtSec = _telegraphEndSec });
            }
        }
    }

    // =========================================================================
    // 2. Blade of Darkness (DonutSector L/R 12..60 150deg, Cone C 30 180deg)
    // =========================================================================
    private sealed class BladeOfDarknessComponent : EncounterComponent
    {
        private bool _active;
        private bool _isCenter;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _startSec;
        private float _endSec;

        public BladeOfDarknessComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBladeOfDarknessL);
            sink.RegisterOwnedActionId(AidBladeOfDarknessLAoe);
            sink.RegisterOwnedActionId(AidBladeOfDarknessR);
            sink.RegisterOwnedActionId(AidBladeOfDarknessRAoe);
            sink.RegisterOwnedActionId(AidBladeOfDarknessC);
            sink.RegisterOwnedActionId(AidBladeOfDarknessCAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidBladeOfDarknessLAoe or AidBladeOfDarknessRAoe)
            {
                _active = true;
                _isCenter = false;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.7f;
            }
            else if (cast.ActionId == AidBladeOfDarknessCAoe)
            {
                _active = true;
                _isCenter = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.7f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidBladeOfDarknessLAoe or AidBladeOfDarknessRAoe or AidBladeOfDarknessCAoe)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || world.NowSec > _endSec + 0.25f)
                return;

            if (_isCenter)
            {
                sink.SubmitHazard(HazardSpec.Cone(_originXZ, _facingRad, 30f, 90f * DegToRad, _startSec, _endSec, id: AidBladeOfDarknessCAoe, dangerWeight: 4f, actionId: AidBladeOfDarknessCAoe));
            }
            else
            {
                sink.SubmitHazard(new HazardSpec
                {
                    Id = AidBladeOfDarknessLAoe,
                    ActionId = AidBladeOfDarknessLAoe,
                    Shape = HazardShape.DonutSector,
                    Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = _originXZ,
                    FacingRad = _facingRad,
                    Param1 = 60f,
                    Param2 = 12f,
                    Param3 = 75f * DegToRad,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    DangerWeight = 4f
                });
            }
        }
    }

    // =========================================================================
    // 3. Grim Embrace (Tether 300/301, DeadlyEmbrace 4181, AOE 40508)
    // =========================================================================
    private sealed class GrimEmbraceComponent : EncounterComponent
    {
        private const int MaxPlayers = 24;
        private const int MaxCasts = 24;

        private struct BaitState
        {
            public ulong EntityId;
            public sbyte Direction; // +1 forward (300), -1 backward (301)
            public float ExpireSec;
        }

        private struct AoeCast
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly BaitState[] _baits = new BaitState[MaxPlayers];
        private int _baitCount;
        private readonly AoeCast[] _casts = new AoeCast[MaxCasts];
        private int _castCount;
        private uint _castSequence;

        public GrimEmbraceComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_baits, 0, _baitCount);
            _baitCount = 0;
            Array.Clear(_casts, 0, _castCount);
            _castCount = 0;
            _castSequence = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGrimEmbraceForward);
            sink.RegisterOwnedActionId(AidGrimEmbraceBackward);
            sink.RegisterOwnedActionId(AidGrimEmbraceAoe);
            sink.RegisterOwnedHeadmarkerId(IconGrimEmbraceCountdown);
            sink.RegisterOwnedTetherId(TetherGrimEmbraceForward);
            sink.RegisterOwnedTetherId(TetherGrimEmbraceBackward);
        }

        private int FindOrAddBait(ulong entityId)
        {
            for (var i = 0; i < _baitCount; i++)
            {
                if (_baits[i].EntityId == entityId)
                    return i;
            }
            if (_baitCount >= MaxPlayers)
                return -1;
            var idx = _baitCount++;
            _baits[idx] = new BaitState { EntityId = entityId };
            return idx;
        }

        private void RemoveBaitAt(int index)
        {
            var last = --_baitCount;
            if (index < last)
                _baits[index] = _baits[last];
            _baits[last] = default;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            sbyte dir = tether.TetherId switch
            {
                TetherGrimEmbraceForward => 1,
                TetherGrimEmbraceBackward => -1,
                _ => 0
            };
            if (dir == 0 || source.EntityId == 0UL)
                return;
            var idx = FindOrAddBait(source.EntityId);
            if (idx >= 0)
                _baits[idx].Direction = dir;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidDeadlyEmbrace || actor.EntityId == 0UL)
                return;
            var idx = FindOrAddBait(actor.EntityId);
            if (idx >= 0)
                _baits[idx].ExpireSec = nowSec + (status.RemainingSec > 0f ? status.RemainingSec : 12f);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidDeadlyEmbrace || actor.EntityId == 0UL)
                return;
            for (var i = _baitCount - 1; i >= 0; i--)
            {
                if (_baits[i].EntityId == actor.EntityId)
                    RemoveBaitAt(i);
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidGrimEmbraceAoe || _castCount >= MaxCasts)
                return;
            _casts[_castCount++] = new AoeCast
            {
                HazardId = HazardSpec.InstanceId(AidGrimEmbraceAoe, ++_castSequence),
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidGrimEmbraceAoe)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = _castCount - 1; i >= 0; i--)
            {
                if (DistanceSq(_casts[i].OriginXZ, pos) < 0.25f)
                {
                    var last = --_castCount;
                    if (i < last)
                        _casts[i] = _casts[last];
                    _casts[last] = default;
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _baitCount - 1; i >= 0; i--)
            {
                if (_baits[i].ExpireSec > 0f && world.NowSec > _baits[i].ExpireSec + 0.5f)
                    RemoveBaitAt(i);
            }
            for (var i = _castCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.25f)
                {
                    var last = --_castCount;
                    if (i < last)
                        _casts[i] = _casts[last];
                    _casts[last] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var deadline = world.NowSec + 7f;
            for (var i = 0; i < _baitCount; i++)
            {
                ref readonly var b = ref _baits[i];
                if (b.Direction == 0 || b.ExpireSec <= world.NowSec || b.ExpireSec >= deadline)
                    continue;
                if (!world.TryFindActor(b.EntityId, out var actor) || actor.IsDead)
                    continue;

                var isSelf = actor.EntityId == world.Player.EntityId;
                var certainty = isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic;
                var fwdLen = b.Direction > 0 ? 8f : 0f;
                var backLen = b.Direction < 0 ? 8f : 0f;
                sink.SubmitHazard(HazardSpec.Rect(
                    actor.PosXZ,
                    actor.FacingRad,
                    fwdLen,
                    4f,
                    MathF.Max(world.NowSec, b.ExpireSec - 2f),
                    b.ExpireSec,
                    backLengthYalms: backLen,
                    certainty: certainty,
                    ownerEntityId: b.EntityId,
                    id: AidGrimEmbraceAoe + (uint)i,
                    dangerWeight: isSelf ? 2f : 3f,
                    actionId: AidGrimEmbraceAoe));
            }

            for (var i = 0; i < _castCount; i++)
            {
                ref readonly var c = ref _casts[i];
                sink.SubmitHazard(HazardSpec.Rect(c.OriginXZ, c.FacingRad, 8f, 4f, c.StartSec, c.EndSec, id: c.HazardId, dangerWeight: 4f, actionId: AidGrimEmbraceAoe));
            }
        }
    }

    // =========================================================================
    // 4. Razing Volley Particle Beam (40511, batched wave + future wave)
    // =========================================================================
    private sealed class RazingVolleyComponent : EncounterComponent
    {
        private const int MaxLines = 32;

        private struct VolleyLine
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly VolleyLine[] _lines = new VolleyLine[MaxLines];
        private int _count;
        private bool _bladeDanger;

        public RazingVolleyComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _count);
            _count = 0;
            _bladeDanger = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRazingVolleyParticleBeam);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidBladeOfDarknessL or AidBladeOfDarknessR)
            {
                _bladeDanger = true;
                return;
            }
            if (cast.ActionId != AidRazingVolleyParticleBeam || _count >= MaxLines)
                return;

            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            var insertAt = _count;
            while (insertAt > 0 && _lines[insertAt - 1].EndSec > endSec)
            {
                _lines[insertAt] = _lines[insertAt - 1];
                insertAt--;
            }
            _lines[insertAt] = new VolleyLine
            {
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = endSec
            };
            _count++;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidBladeOfDarknessLAoe or AidBladeOfDarknessRAoe or AidBladeOfDarknessCAoe)
            {
                _bladeDanger = false;
                return;
            }
            if (cast.ActionId != AidRazingVolleyParticleBeam)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (DistanceSq(_lines[i].OriginXZ, pos) < 0.25f)
                {
                    for (var j = i; j < _count - 1; j++)
                        _lines[j] = _lines[j + 1];
                    _lines[--_count] = default;
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].EndSec + 0.25f)
                {
                    for (var j = i; j < _count - 1; j++)
                        _lines[j] = _lines[j + 1];
                    _lines[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var firstEnd = _lines[0].EndSec;
            var curDeadline = firstEnd + 3f;
            var weight = _bladeDanger ? 4.5f : 2.5f;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var line = ref _lines[i];
                var spec = HazardSpec.Rect(line.OriginXZ, line.FacingRad, 45f, 4f, line.StartSec, line.EndSec, id: AidRazingVolleyParticleBeam + (uint)i, dangerWeight: weight, actionId: AidRazingVolleyParticleBeam);
                if (line.EndSec < curDeadline)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }
    }

    // =========================================================================
    // 5. Enaero / Endeath / Aero / Death (radial KB/attract + follow-up AOEs)
    // =========================================================================
    private sealed class EnaeroEndeathComponent : EncounterComponent
    {
        private sbyte _delayedKind; // 0=none, +1=away (aero), -1=towards (death)
        private sbyte _activeKbKind;
        private float _kbEndSec;

        private bool _aeroAoeActive;
        private float _aeroAoeEndSec;

        private int _deathStage; // 0=none, 1=out(6f)+in(6..40f), 2=in(6..40f)
        private float _deathWave1EndSec;
        private float _deathWave2EndSec;

        public EnaeroEndeathComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _delayedKind = 0;
            _activeKbKind = 0;
            _kbEndSec = 0f;
            _aeroAoeActive = false;
            _aeroAoeEndSec = 0f;
            _deathStage = 0;
            _deathWave1EndSec = 0f;
            _deathWave2EndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAero);
            sink.RegisterOwnedActionId(AidAeroKnockback);
            sink.RegisterOwnedActionId(AidAeroAoe);
            sink.RegisterOwnedActionId(AidEnaero);
            sink.RegisterOwnedActionId(AidEnaeroKnockback);
            sink.RegisterOwnedActionId(AidEnaeroAoe);
            sink.RegisterOwnedActionId(AidDeath);
            sink.RegisterOwnedActionId(AidDeathVortex);
            sink.RegisterOwnedActionId(AidDeathAoe1);
            sink.RegisterOwnedActionId(AidDeathAoe2);
            sink.RegisterOwnedActionId(AidEndeath);
            sink.RegisterOwnedActionId(AidEndeathVortex);
            sink.RegisterOwnedActionId(AidEndeathAoe1);
            sink.RegisterOwnedActionId(AidEndeathAoe2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidAero:
                {
                    var act = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.6f) + 0.5f;
                    StartAero(act);
                    break;
                }
                case AidDeath:
                {
                    var act = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.6f) + 0.5f;
                    StartDeath(act);
                    break;
                }
                case AidEnaero:
                    _delayedKind = 1;
                    break;
                case AidEndeath:
                    _delayedKind = -1;
                    break;
                case AidBladeOfDarknessLAoe:
                case AidBladeOfDarknessRAoe:
                case AidBladeOfDarknessCAoe:
                    if (_delayedKind != 0)
                    {
                        var act = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.7f) + 2.2f;
                        _activeKbKind = _delayedKind;
                        _kbEndSec = act;
                    }
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidAeroKnockback:
                case AidEnaeroKnockback:
                case AidDeathVortex:
                case AidEndeathVortex:
                    _activeKbKind = 0;
                    break;
                case AidAeroAoe:
                case AidEnaeroAoe:
                    _aeroAoeActive = false;
                    break;
                case AidDeathAoe1:
                case AidEndeathAoe1:
                    if (_deathStage == 1)
                        _deathStage = 2;
                    break;
                case AidDeathAoe2:
                case AidEndeathAoe2:
                    _deathStage = 0;
                    break;
                case AidBladeOfDarknessLAoe:
                case AidBladeOfDarknessRAoe:
                case AidBladeOfDarknessCAoe:
                    if (_delayedKind > 0)
                        StartAero(nowSec + 2.2f);
                    else if (_delayedKind < 0)
                        StartDeath(nowSec + 2.2f);
                    _delayedKind = 0;
                    break;
            }
        }

        private void StartAero(float actSec)
        {
            _activeKbKind = 1;
            _kbEndSec = actSec;
            _aeroAoeActive = true;
            _aeroAoeEndSec = actSec;
            _deathStage = 0;
        }

        private void StartDeath(float actSec)
        {
            _activeKbKind = -1;
            _kbEndSec = actSec;
            _aeroAoeActive = false;
            _deathStage = 1;
            _deathWave1EndSec = actSec + 2f;
            _deathWave2EndSec = actSec + 4f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_activeKbKind != 0 && world.NowSec > _kbEndSec + 0.5f)
                _activeKbKind = 0;
            if (_aeroAoeActive && world.NowSec > _aeroAoeEndSec + 0.5f)
                _aeroAoeActive = false;
            if (_deathStage == 1 && world.NowSec > _deathWave1EndSec + 0.5f)
                _deathStage = 2;
            if (_deathStage == 2 && world.NowSec > _deathWave2EndSec + 0.5f)
                _deathStage = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_activeKbKind != 0 && world.NowSec < _kbEndSec)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = P1VortexOriginXZ,
                    DistanceYalms = _activeKbKind > 0 ? 15f : -15f,
                    StartSec = world.NowSec,
                    EndSec = _kbEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_aeroAoeActive && world.NowSec < _aeroAoeEndSec)
            {
                sink.SubmitHazard(HazardSpec.Circle(P1VortexOriginXZ, 8f, world.NowSec, _aeroAoeEndSec, id: AidAeroAoe, dangerWeight: 4f, actionId: AidAeroAoe));
            }

            if (_deathStage == 1)
            {
                sink.SubmitHazard(HazardSpec.Circle(P1VortexOriginXZ, 6f, world.NowSec, _deathWave1EndSec, id: AidDeathAoe1, dangerWeight: 4f, actionId: AidDeathAoe1));
                sink.SubmitFutureHazard(HazardSpec.Donut(P1VortexOriginXZ, 6f, 40f, _deathWave1EndSec, _deathWave2EndSec, id: AidDeathAoe2, dangerWeight: 4f, actionId: AidDeathAoe2));
            }
            else if (_deathStage == 2)
            {
                sink.SubmitHazard(HazardSpec.Donut(P1VortexOriginXZ, 6f, 40f, world.NowSec, _deathWave2EndSec, id: AidDeathAoe2, dangerWeight: 4f, actionId: AidDeathAoe2));
            }
        }
    }

    // =========================================================================
    // 6. Break Gaze (Boss 40527/40528 + SinisterEye 40529/40530)
    // =========================================================================
    private sealed class BreakGazeComponent : EncounterComponent
    {
        private const int MaxEyes = 4;

        private struct EyeState
        {
            public Vector2 OriginXZ;
            public float ExpireSec;
        }

        private readonly EyeState[] _eyes = new EyeState[MaxEyes];
        private int _count;

        public BreakGazeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_eyes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBreakBoss);
            sink.RegisterOwnedActionId(AidBreakBossAoe);
            sink.RegisterOwnedActionId(AidBreakEye);
            sink.RegisterOwnedActionId(AidBreakEyeAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidBreakBoss or AidBreakEye) || _count >= MaxEyes)
                return;
            _eyes[_count++] = new EyeState
            {
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                ExpireSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId == AidBreakBoss ? 5f : 3f)) + 0.9f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidBreakBossAoe or AidBreakEyeAoe))
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (DistanceSq(_eyes[i].OriginXZ, pos) < 1f)
                {
                    var last = --_count;
                    if (i < last)
                        _eyes[i] = _eyes[last];
                    _eyes[last] = default;
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _eyes[i].ExpireSec + 0.25f)
                {
                    var last = --_count;
                    if (i < last)
                        _eyes[i] = _eyes[last];
                    _eyes[last] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var eye = ref _eyes[i];
                var centerAngle = MechanicsMath.FacingBetween(world.Player.PosXZ, eye.OriginXZ);
                sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                {
                    CenterAngleRad = centerAngle,
                    HalfAngleRad = 45f * DegToRad,
                    ActivateAtSec = MathF.Max(world.NowSec, eye.ExpireSec - 1.5f),
                    ExpireAtSec = eye.ExpireSec,
                    IsReturnStun = false
                });
            }
        }
    }

    // =========================================================================
    // 7. Rapid Sequence Particle Beam (40512 / 40514 wild charge line stacks)
    // =========================================================================
    private sealed class RapidSequenceComponent : EncounterComponent
    {
        private bool _active;
        private ulong _sourceId;
        private Vector2 _sourcePosXZ;
        private float _activationSec;
        private int _numCasts;

        public RapidSequenceComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRapidSequenceParticleBeam);
            sink.RegisterOwnedActionId(AidRapidSequenceParticleBeamRepeat);
            sink.RegisterOwnedActionId(AidRapidSequenceParticleBeamAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidRapidSequenceParticleBeam)
                return;
            _active = true;
            _sourceId = caster.EntityId;
            _sourcePosXZ = caster.PosXZ;
            _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 0.8f;
            _numCasts = 0;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active || cast.ActionId != AidRapidSequenceParticleBeamAoe)
                return;
            _numCasts++;
            if (_numCasts >= 12)
                _active = false;
            else if (_numCasts % 3 == 0)
                _activationSec = nowSec + 2f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _activationSec + 6f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var srcPos = _sourceId != 0UL && world.TryFindActor(_sourceId, out var src)
                ? src.PosXZ
                : (world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _sourcePosXZ);

            // Pick a healer in the local party as the line target; tanks stand closest to boss.
            var selfId = world.Player.EntityId;
            var hasTarget = false;
            var targetId = 0UL;
            var targetPos = world.Player.PosXZ;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                if (!m.IsDead && m.Role == JobRole.Healer)
                {
                    targetId = m.EntityId;
                    targetPos = m.PosXZ;
                    hasTarget = true;
                    break;
                }
            }
            if (!hasTarget && world.Party.Length > 0)
            {
                targetId = world.Party[0].EntityId;
                targetPos = world.Party[0].PosXZ;
            }

            var myFacing = MechanicsMath.FacingBetween(srcPos, targetPos);
            // Emit avoidance rects for other alliance healer beams so local players never clip another alliance's wild charge.
            var otherBeamCount = 0;
            var beamHazStart = MathF.Max(world.NowSec, _activationSec - 1.5f);
            for (var i = 0; i < world.Actors.Length && otherBeamCount < 4; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (!a.IsPlayer || a.IsDead || a.Role != JobRole.Healer || a.EntityId == selfId)
                    continue;
                if (world.TryFindPartySlot(a.EntityId, out _))
                    continue;
                var otherFacing = MechanicsMath.FacingBetween(srcPos, a.PosXZ);
                if (MathF.Abs(MechanicsMath.WrapAngleRad(otherFacing - myFacing)) < 0.26f)
                    continue;
                sink.SubmitHazard(HazardSpec.Rect(
                    srcPos,
                    otherFacing,
                    50f,
                    2.5f,
                    beamHazStart,
                    MathF.Max(world.NowSec + 0.5f, _activationSec),
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: a.EntityId,
                    id: AidRapidSequenceParticleBeamAoe ^ (uint)(otherBeamCount + 1),
                    dangerWeight: 2.5f,
                    actionId: AidRapidSequenceParticleBeamAoe));
                otherBeamCount++;
            }

            if (targetId != selfId)
            {
                var dir = MechanicsMath.NormalizeOrDefault(targetPos - srcPos, new Vector2(0f, 1f));
                var dist = Vector2.Distance(srcPos, targetPos);
                var isTank = world.Player.Role == JobRole.Tank;
                var goalPos = isTank
                    ? srcPos + (dir * MathF.Max(2.5f, dist * 0.4f))
                    : srcPos + (dir * MathF.Max(4.5f, dist));

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = goalPos,
                    RadiusYalms = 2f,
                    DeadbandYalms = 1f,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = world.NowSec,
                    EndSec = MathF.Max(world.NowSec + 0.5f, _activationSec),
                    Weight = 4.5f,
                    IsMandatory = true
                });
            }
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                SourceEntityId = _sourceId,
                TargetPartyMask = PartyBitMask.All8,
                ActionOrStatusId = AidRapidSequenceParticleBeam,
                TriggerAtSec = _activationSec,
                Severity = 3,
                HintCode = "rapid_sequence_stack"
            });
        }
    }

    // =========================================================================
    // 8. Flare (Icon 346, r=25) & Unholy Darkness (Icon 100, r=6, clears on 1st hit)
    // =========================================================================
    private sealed class FlareAndUnholyComponent : EncounterComponent
    {
        private const int MaxIcons = 8;

        private struct IconEntry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly IconEntry[] _flares = new IconEntry[MaxIcons];
        private int _flareCount;
        private readonly IconEntry[] _stacks = new IconEntry[MaxIcons];
        private int _stackCount;

        public FlareAndUnholyComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_flares, 0, _flareCount);
            _flareCount = 0;
            Array.Clear(_stacks, 0, _stackCount);
            _stackCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconFlare);
            sink.RegisterOwnedActionId(AidFlare);
            sink.RegisterOwnedActionId(AidFlareAoe);
            sink.RegisterOwnedHeadmarkerId(IconUnholyDarkness);
            sink.RegisterOwnedActionId(AidUnholyDarkness);
            sink.RegisterOwnedActionId(AidUnholyDarknessAoe);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var id = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (id == 0UL)
                return;

            if (iconId == IconFlare && _flareCount < MaxIcons)
                _flares[_flareCount++] = new IconEntry { TargetId = id, StartSec = nowSec, EndSec = nowSec + 8.1f };
            else if (iconId == IconUnholyDarkness && _stackCount < MaxIcons)
                _stacks[_stackCount++] = new IconEntry { TargetId = id, StartSec = nowSec, EndSec = nowSec + 8.1f };
        }

        public bool HasActiveFlare(ulong entityId)
        {
            if (entityId == 0UL)
                return false;
            for (var i = 0; i < _flareCount; i++)
            {
                if (_flares[i].TargetId == entityId)
                    return true;
            }
            return false;
        }

        public PartyBitMask GetActiveFlareMask(in EncounterWorldView world)
        {
            var mask = PartyBitMask.Empty;
            for (var i = 0; i < _flareCount; i++)
            {
                if (world.TryFindPartySlot(_flares[i].TargetId, out var slot) && (uint)slot < 8u)
                    mask = mask.With(slot);
            }
            return mask;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFlareAoe)
            {
                for (var i = _flareCount - 1; i >= 0; i--)
                {
                    if (_flares[i].TargetId == cast.TargetEntityId)
                    {
                        var last = --_flareCount;
                        if (i < last)
                            _flares[i] = _flares[last];
                        _flares[last] = default;
                        return;
                    }
                }
            }
            else if (cast.ActionId == AidUnholyDarknessAoe)
            {
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = _stackCount - 1; i >= 0; i--)
                    {
                        if (_stacks[i].TargetId == cast.TargetEntityId)
                        {
                            var last = --_stackCount;
                            if (i < last)
                                _stacks[i] = _stacks[last];
                            _stacks[last] = default;
                            return;
                        }
                    }
                }
                else
                {
                    Array.Clear(_stacks, 0, _stackCount);
                    _stackCount = 0;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _flareCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _flares[i].EndSec + 0.5f)
                {
                    var last = --_flareCount;
                    if (i < last)
                        _flares[i] = _flares[last];
                    _flares[last] = default;
                }
            }
            for (var i = _stackCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _stacks[i].EndSec + 0.5f)
                {
                    var last = --_stackCount;
                    if (i < last)
                        _stacks[i] = _stacks[last];
                    _stacks[last] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var selfHasFlare = false;
            var flareMask = PartyBitMask.Empty;

            for (var i = 0; i < _flareCount; i++)
            {
                ref readonly var f = ref _flares[i];
                if (!world.TryFindActor(f.TargetId, out var target) || target.IsDead)
                    continue;
                var isSelf = target.EntityId == selfId;
                if (isSelf)
                    selfHasFlare = true;
                if (world.TryFindPartySlot(f.TargetId, out var fSlot) && (uint)fSlot < 8u)
                    flareMask = flareMask.With(fSlot);
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ,
                    25f,
                    f.StartSec,
                    f.EndSec,
                    isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: f.TargetId,
                    id: AidFlareAoe + (uint)i,
                    dangerWeight: isSelf ? 1f : 4f,
                    actionId: AidFlareAoe));
            }

            if (selfHasFlare)
            {
                // Never pull a 25y Flare carrier into Unholy Darkness stacks; emit all stacks as avoidance hazards.
                for (var i = 0; i < _stackCount; i++)
                {
                    ref readonly var s = ref _stacks[i];
                    if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                        continue;
                    var hazStart = MathF.Max(world.NowSec, s.EndSec - 1.5f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        target.PosXZ,
                        6f,
                        hazStart,
                        s.EndSec,
                        HazardCertainty.DeterministicStatic,
                        s.TargetId,
                        AidUnholyDarknessAoe ^ (uint)(i + 1),
                        dangerWeight: 3.5f,
                        actionId: AidUnholyDarknessAoe));
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.PersonalDamage,
                    TargetEntityId = selfId,
                    TargetPartyMask = flareMask.IsEmpty ? PartyBitMask.All8 : flareMask,
                    ActionOrStatusId = AidFlareAoe,
                    TriggerAtSec = _flareCount > 0 ? _flares[0].EndSec : world.NowSec + 5f,
                    Severity = 4,
                    HintCode = "flare_spread"
                });
                return;
            }

            if (_stackCount > 0)
            {
                var localInner = world.HasStatus(selfId, SidInnerDarkness);
                var localOuter = world.HasStatus(selfId, SidOuterDarkness);
                var hasSplit = localInner || localOuter;
                var localWest = world.Player.PosXZ.X < ArenaCenterXZ.X;

                var selfStackIdx = -1;
                var bestIdx = -1;
                var bestTier = int.MaxValue;
                var bestDistSq = float.PositiveInfinity;

                for (var i = 0; i < _stackCount; i++)
                {
                    ref readonly var s = ref _stacks[i];
                    if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                        continue;
                    if (s.TargetId == selfId)
                    {
                        selfStackIdx = i;
                        continue;
                    }

                    var inLocalParty = world.TryFindPartySlot(s.TargetId, out _);
                    var samePlatform = true;
                    if (hasSplit)
                    {
                        var tgtInner = world.HasStatus(s.TargetId, SidInnerDarkness);
                        var tgtOuter = world.HasStatus(s.TargetId, SidOuterDarkness);
                        if (localInner && tgtOuter)
                            samePlatform = false;
                        else if (localOuter && (tgtInner || ((target.PosXZ.X < ArenaCenterXZ.X) != localWest)))
                            samePlatform = false;
                    }

                    if (!samePlatform)
                        continue;

                    var tier = inLocalParty ? 0 : 1;
                    var dSq = DistanceSq(world.Player.PosXZ, target.PosXZ);
                    if (tier < bestTier || (tier == bestTier && dSq < bestDistSq))
                    {
                        bestTier = tier;
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                var myStackIdx = selfStackIdx >= 0 ? selfStackIdx : bestIdx;
                // Emit DeterministicStatic avoidance for all other alliance stacks so stacks never overlap.
                for (var i = 0; i < _stackCount; i++)
                {
                    if (i == myStackIdx)
                        continue;
                    ref readonly var other = ref _stacks[i];
                    if (!world.TryFindActor(other.TargetId, out var otherTarget) || otherTarget.IsDead)
                        continue;
                    var hazStart = MathF.Max(world.NowSec, other.EndSec - 0.5f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        otherTarget.PosXZ,
                        6f,
                        hazStart,
                        other.EndSec,
                        HazardCertainty.DeterministicStatic,
                        other.TargetId,
                        AidUnholyDarknessAoe ^ (uint)(i + 1),
                        dangerWeight: 2.5f,
                        actionId: AidUnholyDarknessAoe));
                }

                if (selfStackIdx >= 0)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.PersonalDamage,
                        TargetEntityId = selfId,
                        TargetPartyMask = PartyBitMask.All8 & ~flareMask,
                        ActionOrStatusId = AidUnholyDarknessAoe,
                        TriggerAtSec = _stacks[selfStackIdx].EndSec,
                        Severity = 3,
                        HintCode = "stack_soak"
                    });
                }
                else if (bestIdx >= 0 && world.TryFindActor(_stacks[bestIdx].TargetId, out var stackTarget))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetEntityId = stackTarget.EntityId,
                        TargetXZ = stackTarget.PosXZ,
                        RadiusYalms = 5.0f,
                        TargetPartyMask = PartyBitMask.All8 & ~flareMask,
                        StartSec = _stacks[bestIdx].StartSec,
                        EndSec = _stacks[bestIdx].EndSec,
                        Weight = 5.0f,
                        IsMandatory = true
                    });
                }
            }
        }
    }

    // =========================================================================
    // 9. Phase 2 Inner Cells (MapEffect 0x03..0x1E) & Target Priorities
    // =========================================================================
    private sealed class Phase2CellsAndTargetsComponent : EncounterComponent
    {
        private const int CellCount = 28;
        private const int MaxTrackedPlayers = 24;

        private static readonly sbyte[] CellCoordX =
        [
            -4, -3, -3, -2, -1, -3, -3,
             3,  2,  2,  1,  0,  2,  2,
            -4, -3, -3, -2, -1, -3, -3,
             3,  2,  2,  1,  0,  2,  2,
        ];

        private static readonly sbyte[] CellCoordY =
        [
            -3, -4, -3, -3, -3, -2, -1,
            -3, -4, -3, -3, -3, -2, -1,
             2,  3,  2,  2,  2,  1,  0,
             2,  3,  2,  2,  2,  1,  0,
        ];

        private readonly float[] _breakTime = new float[CellCount];
        private readonly bool[] _isBroken = new bool[CellCount];
        private readonly ulong[] _innerIds = new ulong[MaxTrackedPlayers];
        private int _innerCount;
        private bool _localInside;
        private bool _hasSideStatus;

        public Phase2CellsAndTargetsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_breakTime, 0, CellCount);
            Array.Clear(_isBroken, 0, CellCount);
            Array.Clear(_innerIds, 0, _innerCount);
            _innerCount = 0;
            _localInside = false;
            _hasSideStatus = false;
        }

        private static int CoordinateToCell(float c) => (int)MathF.Floor(c / 6f);

        private static int CellIndex(Vector2 offset)
        {
            var x = CoordinateToCell(offset.X);
            var y = CoordinateToCell(offset.Y);
            for (var i = 0; i < CellCount; i++)
            {
                if (CellCoordX[i] == x && CellCoordY[i] == y)
                    return i;
            }
            return -1;
        }

        private static Vector2 CellCenter(int i) =>
            new(ArenaCenterXZ.X + (CellCoordX[i] + 0.5f) * 6f, ArenaCenterXZ.Y + (CellCoordY[i] + 0.5f) * 6f);

        private void SetInner(ulong entityId, bool inside)
        {
            var found = -1;
            for (var i = 0; i < _innerCount; i++)
            {
                if (_innerIds[i] == entityId)
                {
                    found = i;
                    break;
                }
            }
            if (inside && found < 0 && _innerCount < MaxTrackedPlayers)
                _innerIds[_innerCount++] = entityId;
            else if (!inside && found >= 0)
            {
                var last = --_innerCount;
                if (found < last)
                    _innerIds[found] = _innerIds[last];
                _innerIds[last] = 0UL;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidInnerDarkness)
                SetInner(actor.EntityId, true);
            else if (status.StatusId == SidOuterDarkness)
                SetInner(actor.EntityId, false);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is < 0x03 or > 0x1E)
                return;
            var i = mapEffect.Index - 3;
            switch (mapEffect.State)
            {
                case MapStateOccupied:
                    _breakTime[i] = mapEffect.ObservedAtSec + 44f;
                    _isBroken[i] = false;
                    break;
                case MapStateWarn:
                    _breakTime[i] = mapEffect.ObservedAtSec + 6f;
                    _isBroken[i] = false;
                    break;
                case MapStateDisappear:
                    _breakTime[i] = mapEffect.ObservedAtSec;
                    _isBroken[i] = true;
                    break;
                default:
                    _breakTime[i] = 0f;
                    _isBroken[i] = false;
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            // Determine local player inside/outside status from live snapshot or cached status events.
            _hasSideStatus = false;
            _localInside = false;
            if (world.HasStatus(world.Player.EntityId, SidInnerDarkness))
            {
                _hasSideStatus = true;
                _localInside = true;
            }
            else if (world.HasStatus(world.Player.EntityId, SidOuterDarkness))
            {
                _hasSideStatus = true;
                _localInside = false;
            }
            else
            {
                for (var i = 0; i < _innerCount; i++)
                {
                    if (_innerIds[i] == world.Player.EntityId)
                    {
                        _hasSideStatus = true;
                        _localInside = true;
                        break;
                    }
                }
            }

            var playerCell = CellIndex(world.Player.PosXZ - ArenaCenterXZ);
            for (var i = 0; i < CellCount; i++)
            {
                var bt = _breakTime[i];
                if (bt <= 0f)
                    continue;
                var center = CellCenter(i);
                if (_isBroken[i])
                {
                    sink.SubmitHazard(HazardSpec.Rect(center, 0f, 3f, 3f, world.NowSec, world.NowSec + 1f, backLengthYalms: 3f, id: 0x020000u + (uint)i, dangerWeight: 5f, actionId: AidFloodOfDarkness2));
                }
                else
                {
                    var rem = bt - world.NowSec;
                    if (i == playerCell)
                    {
                        if (rem < 6f)
                            sink.SubmitHazard(HazardSpec.Rect(center, 0f, 3f, 3f, world.NowSec, MathF.Max(world.NowSec + 0.5f, bt), backLengthYalms: 3f, id: 0x020000u + (uint)i, dangerWeight: 4f, actionId: AidFloodOfDarkness2));
                    }
                    else if (rem < 6f)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(center, 0f, 3f, 3f, world.NowSec, MathF.Max(world.NowSec + 0.5f, bt), backLengthYalms: 3f, id: 0x020000u + (uint)i, dangerWeight: 2.5f, actionId: AidFloodOfDarkness2));
                    }
                    else
                    {
                        sink.SubmitFutureHazard(HazardSpec.Rect(center, 0f, 3f, 3f, world.NowSec, bt, backLengthYalms: 3f, id: 0x020000u + (uint)i, dangerWeight: 2f, actionId: AidFloodOfDarkness2));
                    }
                }
            }

            var isRanged = world.Player.Role is JobRole.RangedDps or JobRole.MagicDps or JobRole.Healer;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                    continue;

                if (actor.DataId == OidAtomos)
                {
                    if (_hasSideStatus && _localInside)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = actor.EntityId, DataId = actor.DataId, Kind = PriorityTargetKind.Forbidden, Priority = -1, ReasonCode = "inner_cannot_hit_atomos" });
                    }
                    else
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = actor.EntityId, DataId = actor.DataId, Kind = PriorityTargetKind.FocusAdd, Priority = isRanged ? 15 : 10, ReasonCode = "focus_atomos" });
                    }
                }
                else if (actor.DataId == OidStygianShadow)
                {
                    if (_hasSideStatus && _localInside)
                        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = actor.EntityId, DataId = actor.DataId, Kind = PriorityTargetKind.Forbidden, Priority = -1, ReasonCode = "inner_cannot_hit_shadow" });
                    else
                        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = actor.EntityId, DataId = actor.DataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "focus_shadow" });
                }
                else if (actor.DataId == OidBoss && _hasSideStatus && !_localInside)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = actor.EntityId, DataId = actor.DataId, Kind = PriorityTargetKind.Forbidden, Priority = -1, ReasonCode = "outer_cannot_hit_boss" });
                }
            }
        }
    }

    // =========================================================================
    // 10. Curse of Darkness (SID 2387) -> Dark Energy Particle Beam (40500 cone 25f +/-7.5deg)
    // =========================================================================
    private sealed class DarkEnergyComponent : EncounterComponent
    {
        private const int MaxPlayers = 24;
        private const float HalfAngleRad = 7.5f * DegToRad;

        private struct CurseEntry
        {
            public ulong EntityId;
            public float ExpireSec;
        }

        private readonly CurseEntry[] _entries = new CurseEntry[MaxPlayers];
        private int _count;

        public DarkEnergyComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCurseOfDarkness);
            sink.RegisterOwnedActionId(AidDarkEnergyParticleBeam);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidCurseOfDarkness || actor.EntityId == 0UL)
                return;
            var exp = nowSec + (status.RemainingSec > 0f ? status.RemainingSec : 12f);
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].EntityId == actor.EntityId)
                {
                    _entries[i].ExpireSec = exp;
                    return;
                }
            }
            if (_count < MaxPlayers)
                _entries[_count++] = new CurseEntry { EntityId = actor.EntityId, ExpireSec = exp };
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidCurseOfDarkness)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].EntityId == actor.EntityId)
                {
                    var last = --_count;
                    if (i < last)
                        _entries[i] = _entries[last];
                    _entries[last] = default;
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].ExpireSec + 0.5f)
                {
                    var last = --_count;
                    if (i < last)
                        _entries[i] = _entries[last];
                    _entries[last] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var deadline = world.NowSec + 7f;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (e.ExpireSec <= world.NowSec || e.ExpireSec >= deadline)
                    continue;
                if (!world.TryFindActor(e.EntityId, out var actor) || actor.IsDead)
                    continue;

                var isSelf = actor.EntityId == world.Player.EntityId;
                sink.SubmitHazard(HazardSpec.Cone(
                    actor.PosXZ,
                    actor.FacingRad,
                    25f,
                    HalfAngleRad,
                    MathF.Max(world.NowSec, e.ExpireSec - 2f),
                    e.ExpireSec,
                    isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: e.EntityId,
                    id: AidDarkEnergyParticleBeam + (uint)i,
                    dangerWeight: isSelf ? 1.5f : 3f,
                    actionId: AidDarkEnergyParticleBeam));
            }
        }
    }

    // =========================================================================
    // 11. Third Art of Darkness (Cleaves L/R 15f +/-90deg, Spread rect 22x5, Pair stack r=3)
    // =========================================================================
    private sealed class ThirdArtOfDarknessComponent : EncounterComponent
    {
        private const int MaxAdds = 4;
        private const int MaxQueue = 6;
        private const int MaxSort = 24;

        private struct AddQueue
        {
            public ulong EntityId;
            public Vector2 LastPosXZ;
            public float LastFacingRad;
            public byte Count;
            public byte Kind0, Kind1, Kind2, Kind3, Kind4, Kind5; // 1=L, 2=R, 3=Stack, 4=Spread
            public float Act0, Act1, Act2, Act3, Act4, Act5;

            public byte GetKind(int idx) => idx switch
            {
                0 => Kind0, 1 => Kind1, 2 => Kind2, 3 => Kind3, 4 => Kind4, 5 => Kind5, _ => 0
            };
            public float GetAct(int idx) => idx switch
            {
                0 => Act0, 1 => Act1, 2 => Act2, 3 => Act3, 4 => Act4, 5 => Act5, _ => 0f
            };
            public void Push(byte kind, float act)
            {
                if (Count >= MaxQueue) return;
                switch (Count)
                {
                    case 0: Kind0 = kind; Act0 = act; break;
                    case 1: Kind1 = kind; Act1 = act; break;
                    case 2: Kind2 = kind; Act2 = act; break;
                    case 3: Kind3 = kind; Act3 = act; break;
                    case 4: Kind4 = kind; Act4 = act; break;
                    case 5: Kind5 = kind; Act5 = act; break;
                }
                Count++;
            }
            public void PopFront()
            {
                if (Count == 0) return;
                Kind0 = Kind1; Act0 = Act1;
                Kind1 = Kind2; Act1 = Act2;
                Kind2 = Kind3; Act2 = Act3;
                Kind3 = Kind4; Act3 = Act4;
                Kind4 = Kind5; Act4 = Act5;
                Kind5 = 0; Act5 = 0f;
                Count--;
            }
        }

        private readonly AddQueue[] _adds = new AddQueue[MaxAdds];
        private int _addCount;
        private readonly ulong[] _outerIds = new ulong[MaxSort];
        private int _outerCount;
        private readonly int[] _sortOrder = new int[MaxSort];
        private readonly float[] _sortDistSq = new float[MaxSort];

        public ThirdArtOfDarknessComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_adds, 0, _addCount);
            _addCount = 0;
            Array.Clear(_outerIds, 0, _outerCount);
            _outerCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconThirdArtLeft);
            sink.RegisterOwnedHeadmarkerId(IconThirdArtRight);
            sink.RegisterOwnedHeadmarkerId(IconThirdArtStack);
            sink.RegisterOwnedHeadmarkerId(IconThirdArtSpread);
            sink.RegisterOwnedActionId(AidThirdArtOfDarknessR);
            sink.RegisterOwnedActionId(AidThirdArtOfDarknessL);
            sink.RegisterOwnedActionId(AidArtOfDarknessAoeR);
            sink.RegisterOwnedActionId(AidArtOfDarknessAoeL);
            sink.RegisterOwnedActionId(AidHyperFocusedParticleBeamAoe);
            sink.RegisterOwnedActionId(AidMultiProngedParticleBeamAoe);
        }

        private void SetOuter(ulong id, bool isOuter)
        {
            var found = -1;
            for (var i = 0; i < _outerCount; i++)
            {
                if (_outerIds[i] == id) { found = i; break; }
            }
            if (isOuter && found < 0 && _outerCount < MaxSort)
                _outerIds[_outerCount++] = id;
            else if (!isOuter && found >= 0)
            {
                var last = --_outerCount;
                if (found < last) _outerIds[found] = _outerIds[last];
                _outerIds[last] = 0UL;
            }
        }

        private bool IsOuter(ulong id)
        {
            for (var i = 0; i < _outerCount; i++)
            {
                if (_outerIds[i] == id) return true;
            }
            return false;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidOuterDarkness)
                SetOuter(actor.EntityId, true);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidOuterDarkness)
                SetOuter(actor.EntityId, false);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (actor.DataId != OidStygianShadow)
                return;
            byte kind = iconId switch
            {
                IconThirdArtLeft => 1,
                IconThirdArtRight => 2,
                IconThirdArtStack => 3,
                IconThirdArtSpread => 4,
                _ => 0
            };
            if (kind == 0)
                return;

            var idx = -1;
            for (var i = 0; i < _addCount; i++)
            {
                if (_adds[i].EntityId == actor.EntityId) { idx = i; break; }
            }
            if (idx < 0)
            {
                if (_addCount >= MaxAdds) return;
                idx = _addCount++;
                _adds[idx] = new AddQueue { EntityId = actor.EntityId, LastPosXZ = actor.PosXZ, LastFacingRad = actor.FacingRad };
            }
            _adds[idx].Push(kind, nowSec + 9.5f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            byte kind = cast.ActionId switch
            {
                AidArtOfDarknessAoeL => 1,
                AidArtOfDarknessAoeR => 2,
                AidMultiProngedParticleBeamAoe => 3,
                AidHyperFocusedParticleBeamAoe => 4,
                _ => 0
            };
            if (kind == 0)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = _addCount - 1; i >= 0; i--)
            {
                if (_adds[i].Count > 0 && _adds[i].GetKind(0) == kind && DistanceSq(_adds[i].LastPosXZ, pos) < 4f)
                {
                    _adds[i].PopFront();
                    if (_adds[i].Count == 0)
                    {
                        var last = --_addCount;
                        if (i < last) _adds[i] = _adds[last];
                        _adds[last] = default;
                    }
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var partyCount = Math.Min(world.Party.Length, MaxSort);
            for (var i = 0; i < _addCount; i++)
            {
                ref var q = ref _adds[i];
                if (q.Count == 0) continue;

                var addPos = q.LastPosXZ;
                var addFacing = q.LastFacingRad;
                if (world.TryFindActor(q.EntityId, out var add))
                {
                    addPos = add.PosXZ;
                    addFacing = add.FacingRad;
                    q.LastPosXZ = addPos;
                    q.LastFacingRad = addFacing;
                }

                var kind = q.GetKind(0);
                var act = q.GetAct(0);
                if (kind == 1 || kind == 2)
                {
                    var offset = kind == 1 ? 90f * DegToRad : -90f * DegToRad;
                    sink.SubmitHazard(HazardSpec.Cone(addPos, MechanicsMath.NormalizeSignedAngle(addFacing + offset), 15f, 90f * DegToRad, world.NowSec, act, id: AidArtOfDarknessAoeL + (uint)i, dangerWeight: 4f, actionId: AidArtOfDarknessAoeL));
                }
                else if (kind == 3 || kind == 4)
                {
                    // Sort party members by distance to this add (zero-alloc insertion sort).
                    var n = 0;
                    for (var p = 0; p < partyCount; p++)
                    {
                        if (world.Party[p].IsDead) continue;
                        var dSq = DistanceSq(world.Party[p].PosXZ, addPos);
                        var pos = n;
                        while (pos > 0 && _sortDistSq[pos - 1] > dSq)
                        {
                            _sortDistSq[pos] = _sortDistSq[pos - 1];
                            _sortOrder[pos] = _sortOrder[pos - 1];
                            pos--;
                        }
                        _sortDistSq[pos] = dSq;
                        _sortOrder[pos] = p;
                        n++;
                    }

                    if (kind == 4)
                    {
                        var limit = Math.Min(n, 6);
                        for (var k = 0; k < limit; k++)
                        {
                            ref readonly var target = ref world.Party[_sortOrder[k]];
                            var facing = MechanicsMath.FacingBetween(addPos, target.PosXZ);
                            var isSelf = target.EntityId == world.Player.EntityId;
                            sink.SubmitHazard(HazardSpec.Rect(addPos, facing, 22f, 2.5f, world.NowSec, act, certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic, ownerEntityId: target.EntityId, id: AidHyperFocusedParticleBeamAoe + (uint)(i * 8 + k), dangerWeight: isSelf ? 1.5f : 3.5f, actionId: AidHyperFocusedParticleBeamAoe));
                        }
                    }
                    else
                    {
                        var limit = Math.Min(n, 3);
                        for (var k = 0; k < limit; k++)
                        {
                            ref readonly var target = ref world.Party[_sortOrder[k]];
                            if (IsOuter(target.EntityId) || world.HasStatus(target.EntityId, SidOuterDarkness))
                                continue;
                            sink.SubmitRadarMarker(new RadarMarkerSpec { Id = AidMultiProngedParticleBeamAoe + (uint)(i * 4 + k), Kind = RadarMarkerKind.CircleRing, PosXZ = target.PosXZ, RadiusYalms = 3f, Label = "PAIR", ExpiresAtSec = act });
                        }
                    }
                }
            }
        }
    }

    // =========================================================================
    // 12. Particle Concentration Towers (MapEffect 0x1F..0x46, AID 40474..40476)
    // =========================================================================
    private sealed class ParticleConcentrationComponent : EncounterComponent
    {
        private const int MaxInnerTowers = 16;
        private const int MaxOuterTowers = 8;

        private struct TowerEntry
        {
            public byte MapIndex;
            public Vector2 PosXZ;
            public byte RequiredPlayers;
            public float ExpireSec;
        }

        private readonly FlareAndUnholyComponent _flareComponent;
        private readonly TowerEntry[] _inner = new TowerEntry[MaxInnerTowers];
        private int _innerCount;
        private readonly TowerEntry[] _outer = new TowerEntry[MaxOuterTowers];
        private int _outerCount;
        private float _outerRevealSec;

        public ParticleConcentrationComponent(EncounterModule module, FlareAndUnholyComponent flareComponent) : base(module)
        {
            _flareComponent = flareComponent;
        }

        public override void Reset()
        {
            Array.Clear(_inner, 0, _innerCount);
            _innerCount = 0;
            Array.Clear(_outer, 0, _outerCount);
            _outerCount = 0;
            _outerRevealSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidParticleConcentration);
            sink.RegisterOwnedActionId(AidParticleBeam1);
            sink.RegisterOwnedActionId(AidParticleBeam2);
            sink.RegisterOwnedActionId(AidParticleBeam3);
            sink.RegisterOwnedActionId(AidParticleBeam1Fail);
            sink.RegisterOwnedActionId(AidParticleBeam2Fail);
            sink.RegisterOwnedActionId(AidParticleBeam3Fail);
        }

        private static bool TryDecodeTower(byte index, out Vector2 offset, out byte required)
        {
            required = 0;
            offset = Vector2.Zero;
            switch (index)
            {
                case 0x1F: offset = new(-9f, -15f); required = 1; return true;
                case 0x20: offset = new(9f, -15f); required = 1; return true;
                case 0x21: offset = new(-21f, -15f); required = 1; return true;
                case 0x22: offset = new(21f, -15f); required = 1; return true;
                case 0x23: offset = new(-15f, -9f); required = 1; return true;
                case 0x24: offset = new(15f, -9f); required = 1; return true;
                case 0x25: offset = new(-15f, -21f); required = 1; return true;
                case 0x26: offset = new(15f, -21f); required = 1; return true;
                case 0x27: offset = new(-9f, 15f); required = 1; return true;
                case 0x28: offset = new(9f, 15f); required = 1; return true;
                case 0x29: offset = new(-21f, 15f); required = 1; return true;
                case 0x2A: offset = new(21f, 15f); required = 1; return true;
                case 0x2B: offset = new(-15f, 9f); required = 1; return true;
                case 0x2C: offset = new(15f, 9f); required = 1; return true;
                case 0x2D: offset = new(-15f, 21f); required = 1; return true;
                case 0x2E: offset = new(15f, 21f); required = 1; return true;
                case 0x2F: offset = new(-12f, -15f); required = 2; return true;
                case 0x30: offset = new(12f, -15f); required = 2; return true;
                case 0x31: offset = new(-18f, -15f); required = 2; return true;
                case 0x32: offset = new(18f, -15f); required = 2; return true;
                case 0x33: offset = new(-15f, -12f); required = 2; return true;
                case 0x34: offset = new(15f, -12f); required = 2; return true;
                case 0x35: offset = new(-15f, -18f); required = 2; return true;
                case 0x36: offset = new(15f, -18f); required = 2; return true;
                case 0x37: offset = new(-12f, 15f); required = 2; return true;
                case 0x38: offset = new(12f, 15f); required = 2; return true;
                case 0x39: offset = new(-18f, 15f); required = 2; return true;
                case 0x3A: offset = new(18f, 15f); required = 2; return true;
                case 0x3B: offset = new(-15f, 12f); required = 2; return true;
                case 0x3C: offset = new(15f, 12f); required = 2; return true;
                case 0x3D: offset = new(-15f, 18f); required = 2; return true;
                case 0x3E: offset = new(15f, 18f); required = 2; return true;
                case 0x3F: offset = new(-26.5f, -4.5f); required = 3; return true;
                case 0x40: offset = new(-22f, 0f); required = 3; return true;
                case 0x41: offset = new(-26.5f, 4.5f); required = 3; return true;
                case 0x42: offset = new(-31f, 0f); required = 3; return true;
                case 0x43: offset = new(26.5f, -4.5f); required = 3; return true;
                case 0x44: offset = new(22f, 0f); required = 3; return true;
                case 0x45: offset = new(26.5f, 4.5f); required = 3; return true;
                case 0x46: offset = new(31f, 0f); required = 3; return true;
                default: return false;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is < 0x1F or > 0x46)
                return;

            if (mapEffect.State == MapStateDisappear)
            {
                RemoveByIndex(_inner, ref _innerCount, mapEffect.Index);
                RemoveByIndex(_outer, ref _outerCount, mapEffect.Index);
                return;
            }
            if (mapEffect.State != MapStateAppear)
                return;
            if (!TryDecodeTower(mapEffect.Index, out var offset, out var required))
                return;

            var entry = new TowerEntry
            {
                MapIndex = mapEffect.Index,
                PosXZ = ArenaCenterXZ + offset,
                RequiredPlayers = required,
                ExpireSec = mapEffect.ObservedAtSec + 10.1f
            };
            if (required == 3)
            {
                if (_outerCount < MaxOuterTowers)
                    _outer[_outerCount++] = entry;
                if (_outerRevealSec <= 0f)
                    _outerRevealSec = mapEffect.ObservedAtSec + 6.5f;
            }
            else if (_innerCount < MaxInnerTowers)
            {
                _inner[_innerCount++] = entry;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidParticleBeam1 or AidParticleBeam2 or AidParticleBeam3))
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            RemoveByPos(_inner, ref _innerCount, pos);
            RemoveByPos(_outer, ref _outerCount, pos);
        }

        private static void RemoveByIndex(TowerEntry[] arr, ref int count, byte mapIndex)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (arr[i].MapIndex == mapIndex)
                {
                    var last = --count;
                    if (i < last) arr[i] = arr[last];
                    arr[last] = default;
                    return;
                }
            }
        }

        private static void RemoveByPos(TowerEntry[] arr, ref int count, Vector2 pos)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (DistanceSq(arr[i].PosXZ, pos) < 1f)
                {
                    var last = --count;
                    if (i < last) arr[i] = arr[last];
                    arr[last] = default;
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _innerCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _inner[i].ExpireSec + 1f)
                {
                    var last = --_innerCount;
                    if (i < last) _inner[i] = _inner[last];
                    _inner[last] = default;
                }
            }
            for (var i = _outerCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _outer[i].ExpireSec + 1f)
                {
                    var last = --_outerCount;
                    if (i < last) _outer[i] = _outer[last];
                    _outer[last] = default;
                }
            }
            if (_outerCount == 0)
                _outerRevealSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_innerCount == 0 && _outerCount == 0)
                return;

            var selfId = world.Player.EntityId;
            var selfPos = world.Player.PosXZ;
            var flareMask = _flareComponent.GetActiveFlareMask(in world);
            var selfHasFlare = _flareComponent.HasActiveFlare(selfId);

            var innerMask = PartyBitMask.Empty;
            var outerMask = PartyBitMask.Empty;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                if ((uint)slot >= 8u)
                    continue;
                if (world.HasStatus(m.EntityId, SidInnerDarkness))
                    innerMask = innerMask.With(slot);
                else if (world.HasStatus(m.EntityId, SidOuterDarkness))
                    outerMask = outerMask.With(slot);
            }

            // Always emit radar markers for all active towers.
            for (var i = 0; i < _innerCount; i++)
            {
                ref readonly var t = ref _inner[i];
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = AidParticleBeam1 + (uint)i,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = t.PosXZ,
                    RadiusYalms = 3f,
                    Label = t.RequiredPlayers == 2 ? "T2" : "T1",
                    ExpiresAtSec = t.ExpireSec
                });
            }
            for (var i = 0; i < _outerCount; i++)
            {
                ref readonly var t = ref _outer[i];
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = AidParticleBeam3 + (uint)i,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = t.PosXZ,
                    RadiusYalms = 3f,
                    Label = "T3",
                    ExpiresAtSec = t.ExpireSec
                });
            }

            if (selfHasFlare)
            {
                // Flare carriers must never be assigned to soak towers.
                return;
            }

            var isLocalOuter = world.HasStatus(selfId, SidOuterDarkness);
            var localWest = selfPos.X < ArenaCenterXZ.X;
            var localNorth = selfPos.Y < ArenaCenterXZ.Y;

            if (!isLocalOuter && _innerCount > 0)
            {
                // Partition the 16 inner tiles by quadrant (max 4 towers per quadrant) so players are never
                // sent across the central chasm or dropped by the 8-slot buffer limit.
                Span<int> selectedIdx = stackalloc int[8];
                var selectedCount = 0;
                var filterByQuadrant = false;
                var filterByHalfY = false;

                for (var i = 0; i < _innerCount && selectedCount < 8; i++)
                {
                    var tWest = _inner[i].PosXZ.X < ArenaCenterXZ.X;
                    var tNorth = _inner[i].PosXZ.Y < ArenaCenterXZ.Y;
                    if (tWest == localWest && tNorth == localNorth)
                        selectedIdx[selectedCount++] = i;
                }
                if (selectedCount > 0)
                {
                    filterByQuadrant = true;
                }
                else
                {
                    // Fallback: same North/South connected half (max 8 towers).
                    for (var i = 0; i < _innerCount && selectedCount < 8; i++)
                    {
                        var tNorth = _inner[i].PosXZ.Y < ArenaCenterXZ.Y;
                        if (tNorth == localNorth)
                            selectedIdx[selectedCount++] = i;
                    }
                    if (selectedCount > 0)
                        filterByHalfY = true;
                    else
                    {
                        // Final fallback: up to 8 closest inner towers.
                        Span<float> bestDist = stackalloc float[8];
                        for (var i = 0; i < _innerCount; i++)
                        {
                            var d = DistanceSq(selfPos, _inner[i].PosXZ);
                            var insertAt = selectedCount;
                            if (selectedCount < 8)
                                selectedCount++;
                            else if (d >= bestDist[7])
                                continue;
                            else
                                insertAt = 7;
                            while (insertAt > 0 && d < bestDist[insertAt - 1])
                            {
                                bestDist[insertAt] = bestDist[insertAt - 1];
                                selectedIdx[insertAt] = selectedIdx[insertAt - 1];
                                insertAt--;
                            }
                            bestDist[insertAt] = d;
                            selectedIdx[insertAt] = i;
                        }
                    }
                }

                var allowedMask = (PartyBitMask.All8 & ~outerMask) & ~flareMask;
                var regionMask = PartyBitMask.Empty;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if ((uint)slot >= 8u || m.IsDead || !allowedMask.Has(slot))
                        continue;
                    var mWest = m.PosXZ.X < ArenaCenterXZ.X;
                    var mNorth = m.PosXZ.Y < ArenaCenterXZ.Y;
                    if (filterByQuadrant && (mWest != localWest || mNorth != localNorth))
                        continue;
                    if (filterByHalfY && mNorth != localNorth)
                        continue;
                    regionMask = regionMask.With(slot);
                }
                if (!regionMask.IsEmpty)
                    allowedMask = regionMask;

                EmitFilteredTowerBatch(
                    sink, _inner, selectedIdx[..selectedCount], outerMask | flareMask, allowedMask,
                    AidParticleBeam1 ^ (uint)((localWest ? 1 : 0) | (localNorth ? 2 : 0)), world.NowSec);
            }

            if ((isLocalOuter || world.NowSec >= _outerRevealSec) && _outerCount > 0)
            {
                // Outer East (+22..+31) and West (-31..-22) platforms are completely disconnected across the chasm.
                Span<int> selectedIdx = stackalloc int[8];
                var selectedCount = 0;
                for (var i = 0; i < _outerCount && selectedCount < 8; i++)
                {
                    var tWest = _outer[i].PosXZ.X < ArenaCenterXZ.X;
                    if (tWest == localWest)
                        selectedIdx[selectedCount++] = i;
                }

                if (selectedCount > 0)
                {
                    var allowedMask = (PartyBitMask.All8 & ~innerMask) & ~flareMask;
                    var sideMask = PartyBitMask.Empty;
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        ref readonly var m = ref world.Party[i];
                        var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                        if ((uint)slot >= 8u || m.IsDead || !allowedMask.Has(slot))
                            continue;
                        if ((m.PosXZ.X < ArenaCenterXZ.X) == localWest)
                            sideMask = sideMask.With(slot);
                    }
                    if (!sideMask.IsEmpty)
                        allowedMask = sideMask;

                    EmitFilteredTowerBatch(
                        sink, _outer, selectedIdx[..selectedCount], innerMask | flareMask, allowedMask,
                        AidParticleBeam3 ^ (localWest ? 1u : 2u), world.NowSec);
                }
            }
        }

        private static void EmitFilteredTowerBatch(
            IMechanicSink sink,
            TowerEntry[] towers,
            ReadOnlySpan<int> indices,
            PartyBitMask forbiddenMask,
            PartyBitMask allowedMask,
            uint ruleId,
            float nowSec)
        {
            var slotCount = Math.Min(indices.Length, 8);
            if (slotCount == 0)
                return;

            var slots = default(SlotCandidateBuffer8);
            var resolveAt = float.PositiveInfinity;
            var allSingle = true;
            for (var i = 0; i < slotCount; i++)
            {
                ref readonly var t = ref towers[indices[i]];
                var req = (byte)Math.Clamp((int)t.RequiredPlayers, 1, 8);
                if (req > 1)
                    allSingle = false;
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = t.PosXZ,
                    CoreRadiusYalms = 3f,
                    AllowedPositions = PartyPositionMask.All,
                    ForbiddenPartyMask = forbiddenMask,
                    IsVitalSlot = true,
                    MinSoakers = req,
                    MaxSoakers = req
                };
                if (t.ExpireSec < resolveAt)
                    resolveAt = t.ExpireSec;
            }

            if (resolveAt > nowSec)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = ruleId,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)slotCount,
                    Slots = slots,
                    ResolveAtSec = resolveAt,
                    AllowedPartyMask = allowedMask.IsEmpty ? PartyBitMask.All8 : allowedMask,
                    IsSingleSoakerTowerSet = allSingle
                });
            }
        }
    }

    // =========================================================================
    // 13. Ghastly Gloom (Cross 40458 / Donut 40460)
    // =========================================================================
    private sealed class GhastlyGloomComponent : EncounterComponent
    {
        private bool _active;
        private bool _isCross;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _startSec;
        private float _endSec;

        public GhastlyGloomComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGhastlyGloomCross);
            sink.RegisterOwnedActionId(AidGhastlyGloomCrossAoe);
            sink.RegisterOwnedActionId(AidGhastlyGloomDonut);
            sink.RegisterOwnedActionId(AidGhastlyGloomDonutAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidGhastlyGloomCrossAoe or AidGhastlyGloomDonutAoe)
            {
                _active = true;
                _isCross = cast.ActionId == AidGhastlyGloomCrossAoe;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.5f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidGhastlyGloomCrossAoe or AidGhastlyGloomDonutAoe)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || world.NowSec > _endSec + 0.25f)
                return;

            if (_isCross)
                sink.SubmitHazard(HazardSpec.Cross(_originXZ, _facingRad, 40f, 15f, _startSec, _endSec, id: AidGhastlyGloomCrossAoe, dangerWeight: 4f, actionId: AidGhastlyGloomCrossAoe));
            else
                sink.SubmitHazard(HazardSpec.Donut(_originXZ, 21f, 40f, _startSec, _endSec, id: AidGhastlyGloomDonutAoe, dangerWeight: 4f, actionId: AidGhastlyGloomDonutAoe));
        }
    }

    // =========================================================================
    // 14. Evil Seed (Icon 551, AOE 40491, Voidzone 0x1E9B3B) & Thorny Vine (Icon 12, Tether 18)
    // =========================================================================
    private sealed class EvilSeedAndThornyVineComponent : EncounterComponent
    {
        private const int MaxEntries = 24;

        private struct SeedBait
        {
            public ulong TargetId;
            public float ExpireSec;
        }

        private struct SeedCast
        {
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private struct VineTether
        {
            public ulong SourceId;
            public ulong TargetId;
            public float StartSec;
        }

        private readonly SeedBait[] _baits = new SeedBait[MaxEntries];
        private int _baitCount;
        private readonly SeedCast[] _casts = new SeedCast[MaxEntries];
        private int _castCount;
        private readonly VineTether[] _tethers = new VineTether[MaxEntries];
        private int _tetherCount;
        private readonly ulong[] _vineBaiters = new ulong[MaxEntries];
        private int _vineBaiterCount;

        public EvilSeedAndThornyVineComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_baits, 0, _baitCount);
            _baitCount = 0;
            Array.Clear(_casts, 0, _castCount);
            _castCount = 0;
            Array.Clear(_tethers, 0, _tetherCount);
            _tetherCount = 0;
            Array.Clear(_vineBaiters, 0, _vineBaiterCount);
            _vineBaiterCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconEvilSeed);
            sink.RegisterOwnedHeadmarkerId(IconThornyVineBait);
            sink.RegisterOwnedHeadmarkerId(IconThornyVineHatch);
            sink.RegisterOwnedActionId(AidEvilSeed);
            sink.RegisterOwnedActionId(AidEvilSeedAoe);
            sink.RegisterOwnedActionId(AidThornyVine);
            sink.RegisterOwnedActionId(AidThornyVineAoe);
            sink.RegisterOwnedTetherId(TetherThornyVine);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var id = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (id == 0UL)
                return;

            if (iconId == IconEvilSeed && _baitCount < MaxEntries)
                _baits[_baitCount++] = new SeedBait { TargetId = id, ExpireSec = nowSec + 8.5f };
            else if (iconId == IconThornyVineBait && _vineBaiterCount < MaxEntries)
                _vineBaiters[_vineBaiterCount++] = id;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEvilSeedAoe || _castCount >= MaxEntries)
                return;
            _baitCount = 0;
            _casts[_castCount++] = new SeedCast
            {
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEvilSeedAoe)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = _castCount - 1; i >= 0; i--)
            {
                if (DistanceSq(_casts[i].OriginXZ, pos) < 0.25f)
                {
                    var last = --_castCount;
                    if (i < last) _casts[i] = _casts[last];
                    _casts[last] = default;
                    return;
                }
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherThornyVine || _tetherCount >= MaxEntries)
                return;
            for (var i = 0; i < _tetherCount; i++)
            {
                if (_tethers[i].SourceId == source.EntityId && _tethers[i].TargetId == tether.TargetEntityId)
                {
                    _tethers[i].StartSec = nowSec;
                    return;
                }
            }
            _tethers[_tetherCount++] = new VineTether { SourceId = source.EntityId, TargetId = tether.TargetEntityId, StartSec = nowSec };
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherThornyVine)
                return;
            for (var i = _tetherCount - 1; i >= 0; i--)
            {
                if (_tethers[i].SourceId == source.EntityId && (tether.TargetEntityId == 0UL || _tethers[i].TargetId == tether.TargetEntityId))
                {
                    var last = --_tetherCount;
                    if (i < last) _tethers[i] = _tethers[last];
                    _tethers[last] = default;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _baitCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _baits[i].ExpireSec)
                {
                    var last = --_baitCount;
                    if (i < last) _baits[i] = _baits[last];
                    _baits[last] = default;
                }
            }
            for (var i = _castCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.25f)
                {
                    var last = --_castCount;
                    if (i < last) _casts[i] = _casts[last];
                    _casts[last] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _baitCount; i++)
            {
                if (!world.TryFindActor(_baits[i].TargetId, out var target) || target.IsDead)
                    continue;
                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 0x030000u + (uint)i, Kind = RadarMarkerKind.CircleRing, PosXZ = target.PosXZ, RadiusYalms = 5f, Label = "SEED", ExpiresAtSec = _baits[i].ExpireSec });
            }

            for (var i = 0; i < _castCount; i++)
            {
                ref readonly var c = ref _casts[i];
                sink.SubmitHazard(HazardSpec.Circle(c.OriginXZ, 5f, c.StartSec, c.EndSec, id: AidEvilSeedAoe + (uint)i, dangerWeight: 3f, actionId: AidEvilSeedAoe));
            }

            // Live EvilSeed voidzones (EventState != 7).
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId == OidEvilSeed && actor.EventState != 7)
                    sink.SubmitHazard(HazardSpec.Circle(actor.PosXZ, 5f, world.NowSec, world.NowSec + 1f, id: OidEvilSeed + (uint)i, dangerWeight: 2.5f, actionId: AidEvilSeedAoe));
            }

            // Thorny Vine chains: stretch >= 25y away from partner.
            var playerId = world.Player.EntityId;
            for (var i = 0; i < _tetherCount; i++)
            {
                ref readonly var t = ref _tethers[i];
                ulong partnerId = 0UL;
                if (t.SourceId == playerId)
                    partnerId = t.TargetId;
                else if (t.TargetId == playerId)
                    partnerId = t.SourceId;
                if (partnerId == 0UL || !world.TryFindActor(partnerId, out var partner))
                    continue;

                sink.SubmitCoupledBand(new CoupledBandSpec
                {
                    RuleId = TetherThornyVine + (uint)i,
                    Kind = CoupledBandKind.PairDistanceBand,
                    PartnerEntityId = partnerId,
                    AnchorXZ = partner.PosXZ,
                    MinDistanceYalms = 25f,
                    MaxDistanceYalms = 0f,
                    StartSec = t.StartSec,
                    EndSec = t.StartSec + 10f,
                    Weight = 3f
                });
            }
        }
    }

    // =========================================================================
    // 15. Chaos Condensed (40461..40463 wild charge) & Diffusive Force (40464..40466 spread)
    // =========================================================================
    private sealed class ChaosAndDiffusiveComponent : EncounterComponent
    {
        private bool _chaosActive;
        private ulong _chaosSourceId;
        private float _chaosEndSec;

        private bool _diffusiveActive;
        private float _diffusiveStartSec;
        private float _diffusiveEndSec;
        private int _diffusiveCasts;

        public ChaosAndDiffusiveComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _chaosActive = false;
            _chaosSourceId = 0UL;
            _diffusiveActive = false;
            _diffusiveCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChaosCondensedParticleBeam);
            sink.RegisterOwnedActionId(AidChaosCondensedParticleBeamAoe1);
            sink.RegisterOwnedActionId(AidChaosCondensedParticleBeamAoe2);
            sink.RegisterOwnedActionId(AidDiffusiveForceParticleBeam);
            sink.RegisterOwnedActionId(AidDiffusiveForceParticleBeamAoe1);
            sink.RegisterOwnedActionId(AidDiffusiveForceParticleBeamAoe2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidChaosCondensedParticleBeam)
            {
                _chaosActive = true;
                _chaosSourceId = caster.EntityId;
                _chaosEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f) + 0.7f;
            }
            else if (cast.ActionId == AidDiffusiveForceParticleBeam)
            {
                _diffusiveActive = true;
                _diffusiveStartSec = nowSec;
                _diffusiveEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f) + 0.7f;
                _diffusiveCasts = 0;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidChaosCondensedParticleBeamAoe1 or AidChaosCondensedParticleBeamAoe2)
            {
                _chaosActive = false;
            }
            else if (cast.ActionId is AidDiffusiveForceParticleBeamAoe1 or AidDiffusiveForceParticleBeamAoe2)
            {
                _diffusiveCasts++;
                if (_diffusiveCasts >= 12)
                    _diffusiveActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_chaosActive && world.NowSec > _chaosEndSec + 1f)
                _chaosActive = false;
            if (_diffusiveActive && world.NowSec > _diffusiveEndSec + 2f)
                _diffusiveActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            if (_chaosActive)
            {
                var srcPos = _chaosSourceId != 0UL && world.TryFindActor(_chaosSourceId, out var src)
                    ? src.PosXZ
                    : (world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenterXZ);
                var isTank = world.Player.Role == JobRole.Tank;

                // Anchor line along local party's healer/tank axis; Tanks stand in front, non-Tanks stack behind.
                var anchorPos = world.Player.PosXZ;
                var hasTank = false;
                var tankPos = Vector2.Zero;
                var hasHealer = false;
                var healerPos = Vector2.Zero;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (m.IsDead)
                        continue;
                    if (!hasTank && m.Role == JobRole.Tank)
                    {
                        tankPos = m.PosXZ;
                        hasTank = true;
                    }
                    else if (!hasHealer && m.Role == JobRole.Healer)
                    {
                        healerPos = m.PosXZ;
                        hasHealer = true;
                    }
                }
                if (hasHealer)
                    anchorPos = healerPos;
                else if (hasTank)
                    anchorPos = tankPos;

                var dir = MechanicsMath.NormalizeOrDefault(anchorPos - srcPos, new Vector2(0f, 1f));
                var lineDist = MathF.Max(4f, Vector2.Distance(srcPos, anchorPos));
                var goalPos = isTank
                    ? srcPos + (dir * Math.Clamp(lineDist * 0.45f, 2.5f, 6.0f))
                    : srcPos + (dir * MathF.Max(6.0f, lineDist));

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = goalPos,
                    RadiusYalms = 2.0f,
                    DeadbandYalms = 1.0f,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = world.NowSec,
                    EndSec = MathF.Max(world.NowSec + 0.5f, _chaosEndSec),
                    Weight = 4.5f,
                    IsMandatory = true
                });
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    SourceEntityId = _chaosSourceId,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = AidChaosCondensedParticleBeam,
                    TriggerAtSec = _chaosEndSec,
                    Severity = isTank ? (byte)4 : (byte)3,
                    HintCode = isTank ? "chaos_wild_charge_tank" : "chaos_wild_charge_share"
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = AidChaosCondensedParticleBeam, Kind = RadarMarkerKind.LineLink, PosXZ = srcPos, SecondaryXZ = srcPos + dir * 50f, RadiusYalms = 3f, Label = "CHARGE", ExpiresAtSec = _chaosEndSec });
            }

            if (_diffusiveActive)
            {
                // Wave 1 (r=7f) hits inner/up to 12 alive players; Wave 2 (r=5f) hits remaining outer players.
                // Cover both the local 8-man party and all 16 other alliance players in world.Actors.
                var radius = _diffusiveCasts > 0 ? 5f : 7f;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (m.IsDead) continue;
                    var isSelf = m.EntityId == selfId;
                    sink.SubmitHazard(HazardSpec.Circle(
                        m.PosXZ,
                        radius,
                        _diffusiveStartSec,
                        _diffusiveEndSec,
                        isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: m.EntityId,
                        id: AidDiffusiveForceParticleBeam + (uint)i,
                        dangerWeight: isSelf ? 1f : 3.5f,
                        actionId: AidDiffusiveForceParticleBeam));
                }

                var allianceIdx = 0;
                for (var i = 0; i < world.Actors.Length && allianceIdx < 24; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (!a.IsPlayer || a.IsDead || a.EntityId == selfId)
                        continue;
                    if (world.TryFindPartySlot(a.EntityId, out _))
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        a.PosXZ,
                        radius,
                        _diffusiveStartSec,
                        _diffusiveEndSec,
                        HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: a.EntityId,
                        id: AidDiffusiveForceParticleBeam + 100u + (uint)allianceIdx,
                        dangerWeight: 3.5f,
                        actionId: AidDiffusiveForceParticleBeam));
                    allianceIdx++;
                }
            }
        }
    }

    // =========================================================================
    // 16. Active Pivot Particle Beam (40467 CW -22.5deg / 40469 CCW +22.5deg, 40471 step)
    // =========================================================================
    private sealed class ActivePivotComponent : EncounterComponent
    {
        private bool _active;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _stepRad;
        private float _nextActSec;
        private int _remaining;

        public ActivePivotComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _remaining = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidActivePivotParticleBeamCw);
            sink.RegisterOwnedActionId(AidActivePivotParticleBeamCcw);
            sink.RegisterOwnedActionId(AidActivePivotParticleBeamAoe);
            sink.RegisterOwnedHeadmarkerId(IconRotateCw);
            sink.RegisterOwnedHeadmarkerId(IconRotateCcw);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidActivePivotParticleBeamCw)
                _stepRad = -22.5f * DegToRad;
            else if (cast.ActionId == AidActivePivotParticleBeamCcw)
                _stepRad = 22.5f * DegToRad;
            else
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _facingRad = cast.RotationRad;
            // First center pivot 40471 fires ~2.55s after 40467/40469 begincast end (~2.25s after EventCast).
            _nextActSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 14f) + 2.55f;
            _remaining = 5;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active || (cast.ActionId != AidActivePivotParticleBeamCw && cast.ActionId != AidActivePivotParticleBeamCcw))
                return;

            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _facingRad = cast.RotationRad;
            // OnCastFinished can fire ~0.29s before EventCast in replays; keep 2.55s until EventCast resyncs to 2.30s.
            _nextActSec = nowSec + 2.55f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active)
                return;
            if (cast.ActionId == AidActivePivotParticleBeamCw || cast.ActionId == AidActivePivotParticleBeamCcw)
            {
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _nextActSec = MathF.Max(_nextActSec, nowSec + 2.30f);
                return;
            }
            if (cast.ActionId != AidActivePivotParticleBeamAoe)
                return;
            // Ignore outer-ring Stygian Shadow 40471 casts so they do not prematurely rotate the center pivot.
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            if (Vector2.DistanceSquared(pos, _originXZ) > 9f)
                return;
            _remaining--;
            if (_remaining <= 0)
            {
                _active = false;
                return;
            }
            _facingRad = MechanicsMath.NormalizeSignedAngle(_facingRad + _stepRad);
            _nextActSec = nowSec + 1.6f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _nextActSec + 2.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _remaining <= 0)
                return;

            var maxLookahead = Math.Min(_remaining, 3);
            for (var step = 0; step < maxLookahead; step++)
            {
                var facing = MechanicsMath.NormalizeSignedAngle(_facingRad + (_stepRad * step));
                var endSec = _nextActSec + (1.6f * step);
                // 9y half-width beam needs >1.7s to clear at 6y/s; give step 0 a 3.5s warning window.
                var leadSec = step == 0 ? 3.5f : 1.6f;
                var startSec = MathF.Max(world.NowSec, endSec - leadSec);
                var spec = HazardSpec.Rect(_originXZ, facing, 40f, 9f, startSec, endSec, backLengthYalms: 40f, id: AidActivePivotParticleBeamAoe + (uint)step, dangerWeight: step == 0 ? 4.5f : 2.5f, actionId: AidActivePivotParticleBeamAoe);
                if (step == 0)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }
    }
}
