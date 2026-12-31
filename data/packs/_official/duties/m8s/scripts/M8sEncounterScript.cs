using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M8s;

/// <summary>
/// Full zero-alloc encounter script for M8S Howling Blade (CFC 1026, Territory 1263).
/// </summary>
public sealed class M8sEncounterScript : EcsEncounterModule
{
    public const string Key = "m8s";
    public const uint MapTerritoryId = 1263u;

    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float P1ArenaRadius = 12f;
    public const float P2IslandRadius = 8f;
    public const float P2OuterRadius = 25.5f;
    public const float P2ElevationY = -150f;

    internal const ushort ModIdCenterHole = 10;
    internal const short ModPrioCenterHole = 20;
    internal const ushort ModIdPillarCutouts = 20;
    internal const short ModPrioPillarCutouts = 30;
    internal const ushort ModIdP2Outer = 30;
    internal const short ModPrioP2Outer = 40;

    internal const float DegToRad = MathF.PI / 180f;

    internal static readonly Vector2[] PillarCenters =
    [
        new(107f, 100f),
        new(93f, 100f),
        new(100f, 93f),
        new(100f, 107f)
    ];

    internal static readonly Vector2[] PlatformCenters =
    [
        new(100f, 117.5f),
        new(83.357f, 105.408f),
        new(89.714f, 85.842f),
        new(110.286f, 85.842f),
        new(116.643f, 105.408f)
    ];

    internal static readonly float[] PlatformAnglesRad =
    [
        0f,
        -72f * DegToRad,
        -144f * DegToRad,
        -216f * DegToRad,
        -288f * DegToRad
    ];

    internal static readonly Vector2[] TeleporterPositions = BuildTeleporterPositions();

    private static Vector2[] BuildTeleporterPositions()
    {
        var arr = new Vector2[10];
        var index = 0;
        for (var i = 0; i < 5; i++)
        {
            var zero = i == 0;
            var angleDeg = -72f * i;
            var a1 = (zero ? -120f : 120f + angleDeg) * DegToRad;
            var a2 = (zero ? 120f : -120f + angleDeg) * DegToRad;
            arr[index++] = PlatformCenters[i] + 6f * MechanicsMath.DirectionFromFacing(a1);
            arr[zero ? 9 : index++] = PlatformCenters[i] + 6f * MechanicsMath.DirectionFromFacing(a2);
        }
        return arr;
    }

    internal bool IsInP2Phase { get; set; }
    internal uint ActivePlatformMask { get; set; }

    internal bool IsPlatformWalkable(int idx) =>
        (uint)idx < 5u && (!IsInP2Phase || (ActivePlatformMask & (1u << idx)) != 0u);

    internal int FindNextWalkablePlatform(int fromIdx, bool preferClockwise)
    {
        var start = (uint)fromIdx < 5u ? fromIdx : 0;
        var step = preferClockwise ? 1 : 4;
        for (var k = 1; k <= 4; k++)
        {
            var candidate = (start + k * step) % 5;
            if (IsPlatformWalkable(candidate))
                return candidate;
        }
        return start;
    }

    internal static int FindPlatformIndex(Vector2 pos)
    {
        for (var i = 0; i < 5; i++)
        {
            if (Vector2.DistanceSquared(pos, PlatformCenters[i]) <= P2IslandRadius * P2IslandRadius)
                return i;
        }
        return -1;
    }

    internal bool IsInP2(in EncounterWorldView world)
    {
        if (IsInP2Phase || world.Arena.HalfWidthOrRadius > 15f)
            return true;
        var actors = world.Actors;
        for (var i = 0; i < actors.Length; i++)
        {
            if (actors[i].DataId == OidBossP2 && (actors[i].IsTargetable || actors[i].IsCasting))
                return true;
        }
        return false;
    }

    internal const uint OidBoss = 0x4727u;
    internal const uint OidBossP2 = 0x472Eu;
    internal const uint OidGleamingFang1 = 0x472Du;
    internal const uint OidGleamingFang2 = 0x472Cu;
    internal const uint OidGleamingFangP21 = 0x472Fu;
    internal const uint OidMoonlitShadow = 0x4729u;
    internal const uint OidHowlingBladeShadow = 0x4728u;
    internal const uint OidFontOfWindAether = 0x4755u;
    internal const uint OidFontOfEarthAether = 0x4756u;
    internal const uint OidWolfOfWind1 = 0x472Au;
    internal const uint OidWolfOfWind2 = 0x472Bu;
    internal const uint OidWolfOfWind4 = 0x485Fu;
    internal const uint OidWolfOfStone2 = 0x4731u;
    internal const uint OidWolfOfStone3 = 0x484Bu;
    internal const uint OidWindVoidzone = 0x1EBD8Fu;

    internal const uint AidExtraplanarPursuit = 42831u;
    internal const uint AidStonefangCircle = 41904u;
    internal const uint AidStonefangCross1 = 41890u;
    internal const uint AidStonefangCross2 = 41889u;
    internal const uint AidStonefangBait = 41905u;
    internal const uint AidWindfangDonut = 41887u;
    internal const uint AidWindfangCross1 = 41885u;
    internal const uint AidWindfangCross2 = 41886u;
    internal const uint AidWindfangBait = 41888u;
    internal const uint AidWolvesReignTeleport1 = 41880u;
    internal const uint AidWolvesReignTeleport2 = 42927u;
    internal const uint AidWolvesReignCircle1 = 43308u;
    internal const uint AidWolvesReignCircle2 = 43309u;
    internal const uint AidWolvesReignCircle3 = 43310u;
    internal const uint AidWolvesReignCircleBig = 42930u;
    internal const uint AidEminentReign = 43312u;
    internal const uint AidRevolutionaryReign = 43313u;
    internal const uint AidWolvesReignRect1 = 43369u;
    internal const uint AidWolvesReignRect2 = 43370u;
    internal const uint AidWolvesReignCone = 42929u;
    internal const uint AidReignsEnd = 41883u;
    internal const uint AidSovereignScar = 41884u;
    internal const uint AidMillennialDecay = 41906u;
    internal const uint AidAeroIII = 41912u;
    internal const uint AidBreathOfDecay = 41908u;
    internal const uint AidGust = 41907u;
    internal const uint AidProwlingGale = 41910u;
    internal const uint AidWindsOfDecay = 41909u;
    internal const uint AidTrackingTremors = 41915u;
    internal const uint AidGreatDivide = 41944u;
    internal const uint AidTerrestrialTitans = 41925u;
    internal const uint AidTowerfall = 41926u;
    internal const uint AidTitanicPursuit = 42833u;
    internal const uint AidFangedCrossing = 41943u;
    internal const uint AidHowlingHavoc = 41949u;
    internal const uint AidStalkingWind = 41935u;
    internal const uint AidStalkingStone = 41956u;
    internal const uint AidAlphaWind = 41933u;
    internal const uint AidAlphaStone = 41954u;
    internal const uint AidRavenousSaber1 = 42825u;
    internal const uint AidRavenousSaber2 = 42826u;
    internal const uint AidRavenousSaber3 = 42827u;
    internal const uint AidRavenousSaber4 = 43518u;
    internal const uint AidRavenousSaber5 = 41931u;
    internal const uint AidFangedCharge = 41942u;
    internal const uint AidSuspendedStone = 41919u;
    internal const uint AidHeavensearth = 41920u;
    internal const uint AidShadowchase = 41917u;
    internal const uint AidRoaringWind = 42890u;
    internal const uint AidWealOfStone1 = 42894u;
    internal const uint AidWealOfStone2 = 42898u;
    internal const uint AidMoonbeamsBite1 = 41922u;
    internal const uint AidMoonbeamsBite2 = 41923u;
    internal const uint AidForlornStoneVisual1 = 41939u;
    internal const uint AidForlornWindVisual1 = 41936u;
    internal const uint AidExtraplanarFeast = 41969u;
    internal const uint AidPhaseChangePull = 43053u;

    internal const uint AidQuakeIII = 42075u;
    internal const uint AidUltraviolentRay = 42077u;
    internal const uint AidGleamingBeam = 42078u;
    internal const uint AidTwinbiteVisual = 42189u;
    internal const uint AidTwinbite = 42190u;
    internal const uint AidHerosBlow1 = 42082u;
    internal const uint AidHerosBlowVisual = 42081u;
    internal const uint AidHerosBlow2 = 42080u;
    internal const uint AidFangedMaw = 42083u;
    internal const uint AidFangedPerimeter = 42084u;
    internal const uint AidMooncleaver1 = 42086u;
    internal const uint AidMooncleaver2 = 42829u;
    internal const uint AidHuntersHarvest = 42093u;
    internal const uint AidAerotemporalBlast = 42088u;
    internal const uint AidGeotemporalBlast = 42089u;
    internal const uint AidProwlingGaleP2 = 42095u;
    internal const uint AidTwofoldTempestVisual1 = 42097u;
    internal const uint AidTwofoldTempestRect = 42099u;
    internal const uint AidTwofoldTempestCircle = 42098u;
    internal const uint AidGleamingBarrage = 42102u;
    internal const uint AidChampionsCircuitCW = 42103u;
    internal const uint AidChampionsCircuitCCW = 42104u;
    internal const uint AidChampionsCircuitRectFirst = 42105u;
    internal const uint AidChampionsCircuitDonutFirst = 42106u;
    internal const uint AidChampionsCircuitDonutSectorFirst2 = 42107u;
    internal const uint AidChampionsCircuitConeFirst = 42108u;
    internal const uint AidChampionsCircuitDonutSectorFirst1 = 42109u;
    internal const uint AidChampionsCircuitRectRest = 42110u;
    internal const uint AidChampionsCircuitDonutRest = 42111u;
    internal const uint AidChampionsCircuitDonutSectorRest2 = 42112u;
    internal const uint AidChampionsCircuitConeRest = 42113u;
    internal const uint AidChampionsCircuitDonutSectorRest1 = 42114u;
    internal const uint AidProwlingGaleLast1 = 42118u;
    internal const uint AidProwlingGaleLast2 = 42119u;
    internal const uint AidProwlingGaleLast3 = 42120u;
    internal const uint AidHowlingEightFirst1 = 43523u;
    internal const uint AidHowlingEightFirst8 = 43530u;
    internal const uint AidHowlingEightRest1 = 42133u;
    internal const uint AidHowlingEightRest8 = 42140u;
    internal const uint AidStarcleaverVisual = 42141u;
    internal const uint AidStarcleaver = 42142u;

    internal const uint SidWindpack = 4389u;
    internal const uint SidStonepack = 4390u;
    internal const uint SidEarthborneEnd = 4391u;
    internal const uint SidWindborneEnd = 4392u;
    internal const uint SidImmobileSuit = 2578u;
    internal const uint SidBind = 2518u;
    internal const uint SidMagicVulnerabilityUp = 2941u;

    internal const uint IconGust = 376u;
    internal const uint IconTrackingTremors = 316u;
    internal const uint IconStalkingStoneWind = 23u;
    internal const uint IconSuspendedStone = 139u;
    internal const uint IconHeavensearth = 93u;
    internal const uint IconUltraviolentRay = 14u;

    internal const uint TetherWindsOfDecayBad = 57u;
    internal const uint TetherWindsOfDecayGood = 1u;
    internal const uint TetherStonetether = 335u;
    internal const uint TetherWindtether = 336u;
    internal const uint TetherTwofoldTempest = 84u;
    internal const uint TetherGreenChains = 317u;
    internal const uint TetherBlueChains = 318u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M8sEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, P1ArenaRadius))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, P1ArenaRadius));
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
        ActivatePersistentComponent(new ArenaAndTeleportersComponent(this));
        ActivatePersistentComponent(new RaidwidesAndTbsComponent(this));
        ActivatePersistentComponent(new WindfangStonefangComponent(this));
        ActivatePersistentComponent(new WolvesReignComponent(this));
        ActivatePersistentComponent(new MillennialDecayComponent(this));
        ActivatePersistentComponent(new TerrestrialTitansComponent(this));
        ActivatePersistentComponent(new TacticalPackComponent(this));
        ActivatePersistentComponent(new TerrestrialRageAndMoonbeamsComponent(this));
        ActivatePersistentComponent(new P2CoreMechanicsComponent(this));
        ActivatePersistentComponent(new TwofoldTempestComponent(this));
        ActivatePersistentComponent(new ChampionsCircuitComponent(this));
        ActivatePersistentComponent(new TowersAndLamentComponent(this));
    }

    private sealed class ArenaAndTeleportersComponent(EncounterModule module) : EncounterComponent(module)
    {
        private uint _pillarMask;
        private uint _platformMask;
        private bool _inP2;
        private bool _centerWarning;
        private float _centerWarningEndSec;
        private uint _teleporterMask;
        private PartyBitMask _immobileSuitMask;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _pillarMask = 0u;
            _platformMask = 0u;
            _inP2 = false;
            _centerWarning = false;
            _centerWarningEndSec = 0f;
            _teleporterMask = 0u;
            _immobileSuitMask = PartyBitMask.Empty;
            if (Module is M8sEncounterScript script)
            {
                script.IsInP2Phase = false;
                script.ActivePlatformMask = 0u;
                script.ClearArenaModifierSynced(ModIdCenterHole);
                script.ClearArenaModifierSynced(ModIdPillarCutouts);
                script.ClearArenaModifierSynced(ModIdP2Outer);
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidImmobileSuit && actor.PartySlot >= 0)
                _immobileSuitMask = _immobileSuitMask.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidImmobileSuit && actor.PartySlot >= 0)
                _immobileSuitMask = _immobileSuitMask.Without(actor.PartySlot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_inP2 && cast.ActionId is AidHerosBlow1 or AidHerosBlow2 or AidHerosBlowVisual
                or AidFangedMaw or AidFangedPerimeter
                or AidGleamingBarrage or AidChampionsCircuitCW or AidChampionsCircuitCCW
                or AidQuakeIII or AidUltraviolentRay)
            {
                ActivateP2Fallback();
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_inP2 && Module is M8sEncounterScript script && script.IsInP2(in world))
                ActivateP2Fallback();
        }

        private void ActivateP2Fallback()
        {
            _inP2 = true;
            _platformMask = 0x1Fu;
            _teleporterMask = 0x3FFu;
            if (Module is M8sEncounterScript p2Script)
            {
                p2Script.IsInP2Phase = true;
                p2Script.ActivePlatformMask = _platformMask;
                var p2Bounds = ArenaBoundsSpec.Circle(ArenaCenterXZ, P2OuterRadius);
                p2Script.SetArenaModifierSynced(ModIdP2Outer, ModPrioP2Outer, ArenaModifierOp.ReplaceOuter, in p2Bounds);
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            var idx = mapEffect.Index;
            var state = mapEffect.State;

            if (idx == 0x01)
            {
                if (state == 0x00200010u)
                {
                    _centerWarning = true;
                    _centerWarningEndSec = mapEffect.ObservedAtSec + 5.6f;
                }
                else if (state == 0x00020001u)
                {
                    _centerWarning = false;
                    if (Module is M8sEncounterScript holeScript)
                    {
                        var holeBounds = ArenaBoundsSpec.CustomDiff(ArenaCenterXZ, P1ArenaRadius, 0f, ArenaCenterXZ, 8f);
                        holeScript.SetArenaModifierSynced(ModIdCenterHole, ModPrioCenterHole, ArenaModifierOp.ReplaceOuter, in holeBounds);
                    }
                }
                else if (state == 0x00080004u)
                {
                    if (Module is M8sEncounterScript clearHoleScript)
                        clearHoleScript.ClearArenaModifierSynced(ModIdCenterHole);
                }
                return;
            }

            if (idx >= 0x10 && idx <= 0x13)
            {
                var p = idx - 0x10;
                if (state == 0x00020001u || state == 0x00800040u)
                {
                    _pillarMask |= 1u << p;
                    RebuildPillarBounds();
                }
                else if (state == 0x04000004u || state == 0x00200004u)
                {
                    _pillarMask = 0u;
                    if (Module is M8sEncounterScript clearPillarScript)
                        clearPillarScript.ClearArenaModifierSynced(ModIdPillarCutouts);
                }
                return;
            }

            if (idx >= 0x16 && idx <= 0x1A)
            {
                var i = idx - 0x16;
                if (state == 0x00010001u || state == 0x00020001u)
                {
                    _platformMask |= 1u << i;
                    if (Module is M8sEncounterScript syncScript)
                        syncScript.ActivePlatformMask = _platformMask;
                    if (_platformMask == 0x1Fu)
                    {
                        _inP2 = true;
                        if (Module is M8sEncounterScript p2Script)
                        {
                            p2Script.IsInP2Phase = true;
                            var p2Bounds = ArenaBoundsSpec.Circle(ArenaCenterXZ, P2OuterRadius);
                            p2Script.SetArenaModifierSynced(ModIdP2Outer, ModPrioP2Outer, ArenaModifierOp.ReplaceOuter, in p2Bounds);
                        }
                    }
                }
                else if (state == 0x00080004u)
                {
                    _platformMask &= ~(1u << i);
                    // Suppress teleporters whose endpoint lies on the destroyed platform.
                    for (var t = 0; t < 10; t++)
                    {
                        if (FindPlatformIndex(TeleporterPositions[t]) == i)
                            _teleporterMask &= ~(1u << t);
                    }
                    if (Module is M8sEncounterScript syncScript)
                        syncScript.ActivePlatformMask = _platformMask;
                    if (_platformMask == 0u)
                    {
                        _inP2 = false;
                        if (Module is M8sEncounterScript clearP2Script)
                        {
                            clearP2Script.IsInP2Phase = false;
                            clearP2Script.ClearArenaModifierSynced(ModIdP2Outer);
                        }
                    }
                }
                return;
            }

            if (idx >= 0x02 && idx <= 0x0B)
            {
                var t = idx - 0x02;
                if (state == 0x00020001u || state == 0x00200010u)
                {
                    var platIdx = FindPlatformIndex(TeleporterPositions[t]);
                    if (!_inP2 || platIdx < 0 || (_platformMask & (1u << platIdx)) != 0u)
                        _teleporterMask |= 1u << t;
                }
                else if (state == 0x00080004u)
                {
                    _teleporterMask &= ~(1u << t);
                }
            }
        }

        private void RebuildPillarBounds()
        {
            if (Module is not M8sEncounterScript script)
                return;

            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[4];
            var count = 0;
            for (var i = 0; i < 4; i++)
            {
                if ((_pillarMask & (1u << i)) != 0u)
                    cutouts[count++] = ArenaCutout.Circle(PillarCenters[i], 5.5f);
            }
            if (count > 0)
            {
                var pillarBounds = ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, P1ArenaRadius, 0f, cutouts[..count]);
                script.SetArenaModifierSynced(ModIdPillarCutouts, ModPrioPillarCutouts, ArenaModifierOp.ReplaceOuter, in pillarBounds);
            }
            else
            {
                script.ClearArenaModifierSynced(ModIdPillarCutouts);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_centerWarning)
            {
                if (world.NowSec <= _centerWarningEndSec + 0.5f)
                    sink.SubmitHazard(HazardSpec.Circle(ArenaCenterXZ, 8f, world.NowSec, _centerWarningEndSec, HazardCertainty.DeterministicStatic, id: 1u, actionId: 0u));
                else
                    _centerWarning = false;
            }

            if (_inP2)
            {
                for (var i = 0; i < 5; i++)
                {
                    sink.SubmitPlatformIsland(new PlatformIslandSpec
                    {
                        IslandId = (byte)i,
                        Bounds = ArenaBoundsSpec.Circle(PlatformCenters[i], P2IslandRadius),
                        ElevationY = P2ElevationY,
                        IsWalkableNow = (_platformMask & (1u << i)) != 0u
                    });
                }
            }

            if (_teleporterMask != 0u)
            {
                var selfImmobile = world.PlayerSlot >= 0 && _immobileSuitMask.Has(world.PlayerSlot);
                if (!selfImmobile)
                {
                    for (var pair = 0; pair < 5; pair++)
                    {
                        var a = pair * 2;
                        var b = a + 1;
                        if ((_teleporterMask & (1u << a)) == 0u || (_teleporterMask & (1u << b)) == 0u)
                            continue;

                        var fi = FindPlatformIndex(TeleporterPositions[a]);
                        var ti = FindPlatformIndex(TeleporterPositions[b]);
                        if (_inP2 && (fi < 0 || ti < 0 || (_platformMask & (1u << fi)) == 0u || (_platformMask & (1u << ti)) == 0u))
                            continue;

                        var fromIsland = (byte)(fi >= 0 ? fi : HazardStateCondition.AnyIsland);
                        var toIsland = (byte)(ti >= 0 ? ti : HazardStateCondition.AnyIsland);

                        sink.SubmitAffordance(new AffordanceSpec
                        {
                            Id = (uint)(0x100 + a),
                            TriggerKind = AffordanceTriggerKind.WalkInZone,
                            LaunchMode = AffordanceLaunchMode.FixedLanding,
                            FromIslandId = fromIsland,
                            ToIslandId = toIsland,
                            TriggerXZ = TeleporterPositions[a],
                            TriggerRadiusYalms = 1f,
                            LandingXZ = TeleporterPositions[b],
                            StartY = P2ElevationY,
                            HasStartY = true,
                            EndY = P2ElevationY,
                            HasEndY = true,
                            IsPortal = true
                        });
                        sink.SubmitAffordance(new AffordanceSpec
                        {
                            Id = (uint)(0x100 + b),
                            TriggerKind = AffordanceTriggerKind.WalkInZone,
                            LaunchMode = AffordanceLaunchMode.FixedLanding,
                            FromIslandId = toIsland,
                            ToIslandId = fromIsland,
                            TriggerXZ = TeleporterPositions[b],
                            TriggerRadiusYalms = 1f,
                            LandingXZ = TeleporterPositions[a],
                            StartY = P2ElevationY,
                            HasStartY = true,
                            EndY = P2ElevationY,
                            HasEndY = true,
                            IsPortal = true
                        });
                    }
                }

                if (selfImmobile)
                {
                    var selfMask = PartyBitMask.FromSlot(world.PlayerSlot);
                    var pos = world.Player.PosXZ;
                    for (var i = 0; i < 10; i++)
                    {
                        if ((_teleporterMask & (1u << i)) != 0u && Vector2.DistanceSquared(pos, TeleporterPositions[i]) <= 2.25f)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(TeleporterPositions[i], 1.5f, world.NowSec, world.NowSec + 1f, targetPartyMask: selfMask, actionId: 0u));
                            break;
                        }
                    }
                }
            }
        }
    }

    private sealed class RaidwidesAndTbsComponent(EncounterModule module) : EncounterComponent(module)
    {
        private bool _greatDivideActive;
        private Vector2 _gdOrigin;
        private float _gdFacing;
        private ulong _gdTargetId;
        private float _gdStartSec;
        private float _gdEndSec;

        private bool _moon1Active;
        private Vector2 _moon1Pos;
        private float _moon1EndSec;

        private bool _moon2Active;
        private Vector2 _moon2Pos;
        private float _moon2EndSec;

        private uint _hintAction;
        private byte _hintSeverity;
        private float _hintEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _greatDivideActive = false;
            _gdOrigin = ArenaCenterXZ;
            _gdFacing = 0f;
            _gdTargetId = 0UL;
            _gdStartSec = 0f;
            _gdEndSec = 0f;
            _moon1Active = false;
            _moon2Active = false;
            _hintAction = 0u;
            _hintSeverity = 0;
            _hintEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidExtraplanarPursuit);
            sink.RegisterOwnedActionId(AidTitanicPursuit);
            sink.RegisterOwnedActionId(AidHowlingHavoc);
            sink.RegisterOwnedActionId(AidMillennialDecay);
            sink.RegisterOwnedActionId(AidGreatDivide);
            sink.RegisterOwnedActionId(AidRavenousSaber1);
            sink.RegisterOwnedActionId(AidRavenousSaber2);
            sink.RegisterOwnedActionId(AidRavenousSaber3);
            sink.RegisterOwnedActionId(AidRavenousSaber4);
            sink.RegisterOwnedActionId(AidRavenousSaber5);
            sink.RegisterOwnedActionId(AidMooncleaver1);
            sink.RegisterOwnedActionId(AidMooncleaver2);
            sink.RegisterOwnedActionId(AidForlornWindVisual1);
            sink.RegisterOwnedActionId(AidForlornStoneVisual1);
            sink.RegisterOwnedActionId(AidExtraplanarFeast);
            sink.RegisterOwnedActionId(AidPhaseChangePull);
            sink.RegisterOwnedActionId(AidStarcleaverVisual);
            sink.RegisterOwnedActionId(AidStarcleaver);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;

            switch (cast.ActionId)
            {
                case AidExtraplanarPursuit:
                case AidTitanicPursuit:
                case AidHowlingHavoc:
                case AidMillennialDecay:
                case AidRavenousSaber1:
                case AidRavenousSaber2:
                case AidRavenousSaber3:
                case AidRavenousSaber4:
                case AidRavenousSaber5:
                    SetHint(cast.ActionId, 3, end);
                    break;
                case AidPhaseChangePull:
                    SetHint(cast.ActionId, 4, end);
                    break;
                case AidForlornWindVisual1:
                case AidForlornStoneVisual1:
                case AidExtraplanarFeast:
                case AidStarcleaverVisual:
                case AidStarcleaver:
                    SetHint(cast.ActionId, 5, end);
                    break;
                case AidGreatDivide:
                    _greatDivideActive = true;
                    _gdOrigin = caster.PosXZ;
                    _gdFacing = cast.RotationRad;
                    _gdTargetId = cast.TargetEntityId;
                    _gdStartSec = nowSec;
                    _gdEndSec = end;
                    break;
                case AidMooncleaver1:
                    _moon1Active = true;
                    _moon1Pos = origin;
                    _moon1EndSec = end;
                    break;
                case AidMooncleaver2:
                    _moon2Active = true;
                    _moon2Pos = origin;
                    _moon2EndSec = end;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidGreatDivide:
                    _greatDivideActive = false;
                    break;
                case AidMooncleaver1:
                    _moon1Active = false;
                    break;
                case AidMooncleaver2:
                    _moon2Active = false;
                    break;
                case AidExtraplanarPursuit:
                case AidTitanicPursuit:
                case AidHowlingHavoc:
                case AidMillennialDecay:
                case AidRavenousSaber5:
                    _hintAction = 0u;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_greatDivideActive)
            {
                if (world.HasPrimaryBoss)
                    _gdOrigin = world.PrimaryBoss.PosXZ;
                if (world.TryFindActor(_gdTargetId, out var t))
                {
                    var d = t.PosXZ - _gdOrigin;
                    if (d.LengthSquared() > 0.01f)
                        _gdFacing = MechanicsMath.FacingFromDirection(d);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_hintAction != 0u)
            {
                if (world.NowSec <= _hintEndSec + 0.5f)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Raidwide,
                        ActionOrStatusId = _hintAction,
                        TriggerAtSec = _hintEndSec,
                        Severity = _hintSeverity,
                        HintCode = _hintSeverity >= 5 ? "enrage" : "raidwide",
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
                else
                {
                    _hintAction = 0u;
                }
            }

            if (_greatDivideActive)
            {
                var gdEndSec = _gdEndSec;
                if (world.NowSec > gdEndSec + 0.5f)
                {
                    _greatDivideActive = false;
                }
                else if (gdEndSec > world.NowSec)
                {
                    var selfIsTank = world.Player.Role == JobRole.Tank;
                    if (!selfIsTank)
                    {
                        var nonTanks = PartyBitMask.Empty;
                        var party = world.Party;
                        for (var i = 0; i < party.Length; i++)
                        {
                            if (party[i].IsAlive && party[i].Role != JobRole.Tank)
                                nonTanks = nonTanks.With(party[i].PartySlot >= 0 ? party[i].PartySlot : i);
                        }
                        if (!nonTanks.IsEmpty)
                        {
                            sink.SubmitHazard(HazardSpec.Rect(
                                _gdOrigin, _gdFacing, 60f, 3f,
                                MathF.Max(world.NowSec, gdEndSec - 0.35f), gdEndSec,
                                certainty: HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: _gdTargetId,
                                id: AidGreatDivide,
                                targetPartyMask: nonTanks, actionId: AidGreatDivide));
                        }
                    }
                    else if (_gdTargetId != 0UL && world.Player.EntityId != _gdTargetId && world.TryFindActor(_gdTargetId, out var gdTarget) && gdTarget.IsAlive)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gdTarget.PosXZ,
                            RadiusYalms = 2.5f,
                            TargetEntityId = _gdTargetId,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = world.NowSec,
                            EndSec = gdEndSec,
                            IsMandatory = true
                        });
                    }
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        TargetEntityId = _gdTargetId,
                        ActionOrStatusId = AidGreatDivide,
                        TriggerAtSec = gdEndSec,
                        Severity = 4,
                        HintCode = "great_divide_tb",
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }

            if (_moon1Active)
            {
                var endSec = _moon1EndSec;
                if (endSec > world.NowSec)
                    sink.SubmitHazard(HazardSpec.Circle(_moon1Pos, 8f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: AidMooncleaver1, actionId: AidMooncleaver1));
                else if (world.NowSec > endSec + 0.5f)
                    _moon1Active = false;
            }

            if (_moon2Active)
            {
                var endSec = _moon2EndSec;
                if (endSec > world.NowSec)
                    sink.SubmitHazard(HazardSpec.Circle(_moon2Pos, 8f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: AidMooncleaver2, actionId: AidMooncleaver2));
                else if (world.NowSec > endSec + 0.5f)
                    _moon2Active = false;
            }
        }

        private void SetHint(uint actionId, byte severity, float endSec)
        {
            _hintAction = actionId;
            _hintSeverity = severity;
            _hintEndSec = endSec;
        }
    }

    private sealed class WindfangStonefangComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly HazardSpec[] _aoes = new HazardSpec[4];
        private int _count;
        private bool _isStoneBait;
        private bool _isWindBait;
        private float _baitEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
            _isStoneBait = false;
            _isWindBait = false;
            _baitEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidStonefangCircle);
            sink.RegisterOwnedActionId(AidStonefangCross1);
            sink.RegisterOwnedActionId(AidStonefangCross2);
            sink.RegisterOwnedActionId(AidStonefangBait);
            sink.RegisterOwnedActionId(AidWindfangDonut);
            sink.RegisterOwnedActionId(AidWindfangCross1);
            sink.RegisterOwnedActionId(AidWindfangCross2);
            sink.RegisterOwnedActionId(AidWindfangBait);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            var hazStart = MathF.Max(nowSec, end - 0.35f);

            switch (cast.ActionId)
            {
                case AidStonefangCircle:
                    AddAoe(HazardSpec.Circle(origin, 9f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId));
                    _isStoneBait = true;
                    _baitEndSec = end + 0.1f;
                    break;
                case AidWindfangDonut:
                    AddAoe(HazardSpec.Donut(origin, 8f, 20f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId));
                    _isWindBait = true;
                    _baitEndSec = end + 0.1f;
                    break;
                case AidStonefangCross1:
                case AidStonefangCross2:
                case AidWindfangCross1:
                case AidWindfangCross2:
                    AddAoe(HazardSpec.Cross(origin, cast.RotationRad, 15f, 3f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId));
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidStonefangCircle:
                    _count = 0;
                    _isStoneBait = false;
                    break;
                case AidWindfangDonut:
                    _count = 0;
                    _isWindBait = false;
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 0.5f)
                {
                    _aoes[i] = _aoes[--_count];
                    continue;
                }
                sink.SubmitHazard(in _aoes[i]);
            }

            if ((_isStoneBait || _isWindBait) && world.NowSec <= _baitEndSec + 0.5f)
            {
                var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenterXZ;
                var party = world.Party;
                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;
                var hazStart = MathF.Max(world.NowSec, _baitEndSec - 0.35f);

                if (_isStoneBait)
                {
                    for (var i = 0; i < party.Length; i++)
                    {
                        var p = party[i];
                        if (!p.IsAlive || p.EntityId == selfId)
                            continue;
                        var d = p.PosXZ - origin;
                        if (d.LengthSquared() < 0.01f)
                            continue;
                        var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                        sink.SubmitHazard(HazardSpec.Cone(
                            origin,
                            MechanicsMath.FacingFromDirection(d),
                            40f,
                            15f * DegToRad,
                            hazStart,
                            _baitEndSec,
                            HazardCertainty.AllyOwnedDynamic,
                            p.EntityId,
                            AidStonefangBait ^ unchecked((uint)p.EntityId),
                            targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidStonefangBait));
                    }
                }
                else
                {
                    // Windfang: 4x 2-man Support+DPS partner stacks.
                    Span<int> anchorIdx = stackalloc int[4];
                    Span<PartyPosition> anchorPositions = stackalloc PartyPosition[4];
                    var anchorCount = 0;
                    var selfAnchorIdx = -1;

                    for (var i = 0; i < party.Length && anchorCount < 4; i++)
                    {
                        ref readonly var p = ref party[i];
                        if (!p.IsAlive || p.Role is not (JobRole.Tank or JobRole.Healer))
                            continue;
                        if (p.EntityId == selfId)
                            selfAnchorIdx = anchorCount;
                        anchorIdx[anchorCount] = i;
                        anchorPositions[anchorCount] = p.PartyPosition;
                        anchorCount++;
                    }

                    if (anchorCount > 0)
                    {
                        if (selfAnchorIdx >= 0)
                        {
                            for (var k = 0; k < anchorCount; k++)
                            {
                                if (k == selfAnchorIdx)
                                    continue;
                                ref readonly var other = ref party[anchorIdx[k]];
                                var d = other.PosXZ - origin;
                                if (d.LengthSquared() < 0.01f)
                                    continue;
                                sink.SubmitHazard(HazardSpec.Cone(
                                    origin, MechanicsMath.FacingFromDirection(d), 40f, 15f * DegToRad,
                                    hazStart, _baitEndSec, HazardCertainty.AllyOwnedDynamic, other.EntityId,
                                    AidWindfangBait ^ unchecked((uint)other.EntityId), dangerWeight: 2.5f, actionId: AidWindfangBait));
                            }
                        }
                        else
                        {
                            var stackSlots = default(SlotCandidateBuffer8);
                            var slotAllowed = PartyBitMask.All8;
                            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                                ? world.Player.PartyPosition.ToMask()
                                : PartyPositionMask.None;
                            var myPartnerIdx = -1;
                            var hasGrouping = false;

                            for (var k = 0; k < anchorCount; k++)
                            {
                                ref readonly var anchor = ref party[anchorIdx[k]];
                                var anchorSlot = anchor.PartySlot >= 0 ? anchor.PartySlot : anchorIdx[k];
                                if ((uint)anchorSlot < 8u && anchorSlot != selfSlot)
                                    slotAllowed = slotAllowed.Without(anchorSlot);

                                var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                                    PartyGroupingMode.PartnerPairs, anchorPositions[..anchorCount], k, out var pairMask);
                                if (resolved)
                                {
                                    hasGrouping = true;
                                    if (selfPosBit != PartyPositionMask.None && (pairMask & selfPosBit) != PartyPositionMask.None)
                                        myPartnerIdx = k;
                                }

                                stackSlots[k] = new SlotCandidateSpec
                                {
                                    SlotIndex = (byte)k,
                                    AnchorXZ = anchor.PosXZ,
                                    CoreRadiusYalms = 4.0f,
                                    AllowedPositions = resolved ? pairMask : PartyPositionMask.All,
                                    IsVitalSlot = true,
                                    MinSoakers = 1,
                                    MaxSoakers = 1
                                };
                            }

                            if (hasGrouping && myPartnerIdx >= 0)
                            {
                                for (var k = 0; k < anchorCount; k++)
                                {
                                    if (k == myPartnerIdx)
                                        continue;
                                    ref readonly var other = ref party[anchorIdx[k]];
                                    var d = other.PosXZ - origin;
                                    if (d.LengthSquared() < 0.01f)
                                        continue;
                                    sink.SubmitHazard(HazardSpec.Cone(
                                        origin, MechanicsMath.FacingFromDirection(d), 40f, 15f * DegToRad,
                                        hazStart, _baitEndSec, HazardCertainty.AllyOwnedDynamic, other.EntityId,
                                        AidWindfangBait ^ unchecked((uint)other.EntityId), dangerWeight: 2.5f, actionId: AidWindfangBait));
                                }
                            }

                            sink.SubmitSlotAssignment(new SlotAssignmentSpec
                            {
                                RuleId = AidWindfangBait,
                                StageIndex = 0,
                                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                                SlotCount = (byte)anchorCount,
                                Slots = stackSlots,
                                ResolveAtSec = _baitEndSec,
                                AllowedPartyMask = slotAllowed
                            });
                        }
                    }
                }
            }
        }

        private void AddAoe(in HazardSpec spec)
        {
            if (_count < _aoes.Length)
                _aoes[_count++] = spec;
        }
    }

    private sealed class WolvesReignComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly HazardSpec[] _circles = new HazardSpec[8];
        private int _circleCount;
        private bool _hasRect;
        private HazardSpec _rect;
        private bool _hasTeleAoe;
        private HazardSpec _teleAoe;
        private Vector2 _teleOrigin;
        private float _teleEndSec;
        private bool _teleIsCone;
        private bool _teleOriginNeedsBossSync;
        private Vector2 _teleStartBossPos;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_circles, 0, _circleCount);
            _circleCount = 0;
            _hasRect = false;
            _hasTeleAoe = false;
            _teleOrigin = ArenaCenterXZ;
            _teleEndSec = 0f;
            _teleIsCone = false;
            _teleOriginNeedsBossSync = false;
            _teleStartBossPos = ArenaCenterXZ;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWolvesReignCircle1);
            sink.RegisterOwnedActionId(AidWolvesReignCircle2);
            sink.RegisterOwnedActionId(AidWolvesReignCircle3);
            sink.RegisterOwnedActionId(AidEminentReign);
            sink.RegisterOwnedActionId(AidRevolutionaryReign);
            sink.RegisterOwnedActionId(AidWolvesReignRect1);
            sink.RegisterOwnedActionId(AidWolvesReignRect2);
            sink.RegisterOwnedActionId(AidWolvesReignTeleport1);
            sink.RegisterOwnedActionId(AidWolvesReignTeleport2);
            sink.RegisterOwnedActionId(AidWolvesReignCone);
            sink.RegisterOwnedActionId(AidWolvesReignCircleBig);
            sink.RegisterOwnedActionId(AidReignsEnd);
            sink.RegisterOwnedActionId(AidSovereignScar);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.7f;
            var hazStart = MathF.Max(nowSec, end - 0.35f);

            switch (cast.ActionId)
            {
                case AidWolvesReignCircle1:
                case AidWolvesReignCircle2:
                case AidWolvesReignCircle3:
                    if (_circleCount < _circles.Length)
                        _circles[_circleCount++] = HazardSpec.Circle(origin, 6f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    break;
                case AidEminentReign:
                case AidRevolutionaryReign:
                    if (_circleCount < _circles.Length)
                        _circles[_circleCount++] = HazardSpec.Circle(origin, 6f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    _rect = HazardSpec.Rect(
                        caster.PosXZ - 4f * MechanicsMath.DirectionFromFacing(cast.RotationRad),
                        cast.RotationRad,
                        28f,
                        5f,
                        MathF.Max(nowSec, end + 2.4f - 0.35f),
                        end + 2.4f,
                        certainty: HazardCertainty.DeterministicStatic,
                        ownerEntityId: caster.EntityId,
                        id: AidWolvesReignRect1, actionId: AidWolvesReignRect1);
                    _hasRect = true;
                    break;
                case AidWolvesReignRect1:
                case AidWolvesReignRect2:
                    _rect = HazardSpec.Rect(origin, cast.RotationRad, 28f, 5f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    _hasRect = true;
                    break;
                case AidWolvesReignTeleport1:
                case AidWolvesReignTeleport2:
                    var teleEndSec = end + 3.6f;
                    var teleStartSec = MathF.Max(nowSec, teleEndSec - 0.35f);
                    _teleOrigin = origin;
                    _teleEndSec = teleEndSec;
                    _teleIsCone = cast.ActionId == AidWolvesReignTeleport1;
                    _teleOriginNeedsBossSync = !cast.HasLocation;
                    _teleStartBossPos = caster.PosXZ;
                    _teleAoe = _teleIsCone
                        ? HazardSpec.Cone(origin, MechanicsMath.FacingFromDirection(ArenaCenterXZ - origin), 40f, 60f * DegToRad, teleStartSec, teleEndSec, HazardCertainty.DeterministicStatic, id: AidWolvesReignCone, actionId: AidWolvesReignCone)
                        : HazardSpec.Circle(origin, 14f, teleStartSec, teleEndSec, HazardCertainty.DeterministicStatic, id: AidWolvesReignCircleBig, actionId: AidWolvesReignCircleBig);
                    _hasTeleAoe = true;
                    break;
                case AidWolvesReignCone:
                    _teleOrigin = origin;
                    _teleOriginNeedsBossSync = false;
                    _teleAoe = HazardSpec.Cone(origin, cast.RotationRad, 40f, 60f * DegToRad, hazStart, end, id: cast.ActionId, actionId: cast.ActionId);
                    _hasTeleAoe = true;
                    _teleEndSec = end;
                    break;
                case AidWolvesReignCircleBig:
                    _teleOrigin = origin;
                    _teleOriginNeedsBossSync = false;
                    _teleAoe = HazardSpec.Circle(origin, 14f, hazStart, end, id: cast.ActionId, actionId: cast.ActionId);
                    _hasTeleAoe = true;
                    _teleEndSec = end;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidEminentReign or AidRevolutionaryReign && !_hasRect)
            {
                var rectAid = cast.ActionId == AidEminentReign ? AidWolvesReignRect1 : AidWolvesReignRect2;
                _rect = HazardSpec.Rect(
                    caster.PosXZ - 4f * MechanicsMath.DirectionFromFacing(cast.RotationRad),
                    cast.RotationRad,
                    28f,
                    5f,
                    nowSec,
                    nowSec + 2.2f,
                    certainty: HazardCertainty.DeterministicStatic,
                    ownerEntityId: caster.EntityId,
                    id: rectAid,
                    actionId: rectAid);
                _hasRect = true;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_hasTeleAoe && _teleEndSec > world.NowSec && _teleOriginNeedsBossSync && world.HasPrimaryBoss)
            {
                var bossPos = world.PrimaryBoss.PosXZ;
                if (Vector2.DistanceSquared(bossPos, _teleStartBossPos) > 4f)
                {
                    _teleOrigin = bossPos;
                    _teleOriginNeedsBossSync = false;
                    _teleAoe = _teleIsCone
                        ? HazardSpec.Cone(bossPos, MechanicsMath.FacingFromDirection(ArenaCenterXZ - bossPos), 40f, 60f * DegToRad, world.NowSec, _teleEndSec, HazardCertainty.DeterministicStatic, id: AidWolvesReignCone, actionId: AidWolvesReignCone)
                        : HazardSpec.Circle(bossPos, 14f, world.NowSec, _teleEndSec, HazardCertainty.DeterministicStatic, id: AidWolvesReignCircleBig, actionId: AidWolvesReignCircleBig);
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidWolvesReignCircle1:
                case AidWolvesReignCircle2:
                case AidWolvesReignCircle3:
                case AidEminentReign:
                case AidRevolutionaryReign:
                    for (var i = _circleCount - 1; i >= 0; i--)
                    {
                        if (_circles[i].OwnerEntityId == caster.EntityId && _circles[i].Id == cast.ActionId)
                            _circles[i] = _circles[--_circleCount];
                    }
                    break;
                case AidWolvesReignRect1:
                case AidWolvesReignRect2:
                    _hasRect = false;
                    break;
                case AidWolvesReignCone:
                case AidWolvesReignCircleBig:
                    _hasTeleAoe = false;
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = _circleCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _circles[i].EndSec + 0.5f)
                {
                    _circles[i] = _circles[--_circleCount];
                    continue;
                }
                sink.SubmitHazard(in _circles[i]);
            }

            if (_hasRect)
            {
                if (world.NowSec <= _rect.EndSec + 0.5f)
                    sink.SubmitHazard(in _rect);
                else
                    _hasRect = false;
            }

            if (_hasTeleAoe)
            {
                if (world.NowSec > _teleEndSec + 0.5f)
                {
                    _hasTeleAoe = false;
                    return;
                }

                if (_teleEndSec <= world.NowSec)
                    return;

                sink.SubmitHazard(in _teleAoe);
                var party = world.Party;
                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;
                var hazStart = MathF.Max(world.NowSec, _teleEndSec - 0.35f);
                var tankMask = PartyBitMask.Empty;

                for (var i = 0; i < party.Length; i++)
                {
                    var p = party[i];
                    if (!p.IsAlive || p.Role != JobRole.Tank)
                        continue;
                    var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                    if ((uint)slot < 8u)
                        tankMask = tankMask.With(slot);
                    if (p.EntityId == selfId)
                        continue;
                    var d = p.PosXZ - _teleOrigin;
                    if (d.LengthSquared() < 0.01f)
                        continue;
                    sink.SubmitHazard(HazardSpec.Cone(
                        _teleOrigin,
                        MechanicsMath.FacingFromDirection(d),
                        40f,
                        30f * DegToRad,
                        hazStart,
                        _teleEndSec,
                        HazardCertainty.AllyOwnedDynamic,
                        p.EntityId,
                        AidReignsEnd ^ unchecked((uint)p.EntityId),
                        targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidReignsEnd));
                }

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidReignsEnd,
                    TriggerAtSec = _teleEndSec,
                    Severity = 3,
                    HintCode = "reigns_end_tb"
                });

                // 2x 3-man LP stacks on Healers (Tanks bait cones separately and never join Healer stacks).
                Span<int> healerIdx = stackalloc int[2];
                Span<PartyPosition> healerPositions = stackalloc PartyPosition[2];
                var healerCount = 0;
                var selfHealerIdx = -1;
                for (var i = 0; i < party.Length && healerCount < 2; i++)
                {
                    ref readonly var p = ref party[i];
                    if (!p.IsAlive || p.Role != JobRole.Healer)
                        continue;
                    if (p.EntityId == selfId)
                        selfHealerIdx = healerCount;
                    healerIdx[healerCount] = i;
                    healerPositions[healerCount] = p.PartyPosition;
                    healerCount++;
                }

                if (healerCount > 0)
                {
                    if (world.Player.Role == JobRole.Tank)
                    {
                        for (var k = 0; k < healerCount; k++)
                        {
                            ref readonly var h = ref party[healerIdx[k]];
                            sink.SubmitHazard(HazardSpec.Circle(
                                h.PosXZ, 5f, hazStart, _teleEndSec,
                                HazardCertainty.AllyOwnedDynamic, h.EntityId, AidSovereignScar ^ unchecked((uint)h.EntityId),
                                dangerWeight: 2.5f, actionId: AidSovereignScar));
                        }
                    }
                    else if (selfHealerIdx >= 0)
                    {
                        if (healerCount == 2)
                        {
                            ref readonly var other = ref party[healerIdx[1 - selfHealerIdx]];
                            sink.SubmitHazard(HazardSpec.Circle(
                                other.PosXZ, 5f, hazStart, _teleEndSec,
                                HazardCertainty.AllyOwnedDynamic, other.EntityId, AidSovereignScar ^ unchecked((uint)other.EntityId),
                                dangerWeight: 2.5f, actionId: AidSovereignScar));
                        }
                    }
                    else if (healerCount == 1)
                    {
                        ref readonly var sole = ref party[healerIdx[0]];
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = sole.PosXZ,
                            RadiusYalms = 4.5f,
                            TargetEntityId = sole.EntityId,
                            TargetPartyMask = PartyBitMask.All8 & ~tankMask,
                            Weight = 4.5f,
                            StartSec = world.NowSec,
                            EndSec = _teleEndSec,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var slots = default(SlotCandidateBuffer8);
                        var slotAllowed = PartyBitMask.All8 & ~tankMask;
                        var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                            ? world.Player.PartyPosition.ToMask()
                            : PartyPositionMask.None;
                        var myGroupIdx = -1;
                        var hasGrouping = false;

                        for (var k = 0; k < healerCount; k++)
                        {
                            ref readonly var anchor = ref party[healerIdx[k]];
                            var anchorSlot = anchor.PartySlot >= 0 ? anchor.PartySlot : healerIdx[k];
                            if ((uint)anchorSlot < 8u && anchorSlot != selfSlot)
                                slotAllowed = slotAllowed.Without(anchorSlot);

                            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                                PartyGroupingMode.LightParty, healerPositions[..healerCount], k, out var lpMask);
                            if (resolved)
                            {
                                hasGrouping = true;
                                if (selfPosBit != PartyPositionMask.None && (lpMask & selfPosBit) != PartyPositionMask.None)
                                    myGroupIdx = k;
                            }

                            slots[k] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)k,
                                AnchorXZ = anchor.PosXZ,
                                CoreRadiusYalms = 4.5f,
                                AllowedPositions = resolved ? lpMask : PartyPositionMask.All,
                                ForbiddenPartyMask = tankMask,
                                IsVitalSlot = true,
                                MinSoakers = 2,
                                MaxSoakers = 2
                            };
                        }

                        if (hasGrouping && myGroupIdx >= 0)
                        {
                            ref readonly var other = ref party[healerIdx[1 - myGroupIdx]];
                            sink.SubmitHazard(HazardSpec.Circle(
                                other.PosXZ, 5f, hazStart, _teleEndSec,
                                HazardCertainty.AllyOwnedDynamic, other.EntityId, AidSovereignScar ^ unchecked((uint)other.EntityId),
                                dangerWeight: 2.5f, actionId: AidSovereignScar));
                        }

                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidSovereignScar,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.RoleBalancedPairStack,
                            SlotCount = (byte)healerCount,
                            Slots = slots,
                            ResolveAtSec = _teleEndSec,
                            AllowedPartyMask = slotAllowed
                        });
                    }
                }
            }
        }
    }

    private sealed class MillennialDecayComponent(EncounterModule module) : EncounterComponent(module)
    {
        private bool _aeroActive;
        private Vector2 _aeroOrigin;
        private float _aeroEndSec;

        private readonly HazardSpec[] _breaths = new HazardSpec[4];
        private int _breathCount;

        private readonly ulong[] _gustTargets = new ulong[4];
        private int _gustCount;
        private float _gustEndSec;

        private readonly Vector2[] _towers = new Vector2[4];
        private int _towerCount;
        private float _towerEndSec;
        private PartyBitMask _tetheredMask;

        private readonly ulong[] _tetherSources = new ulong[4];
        private readonly ulong[] _tetherTargets = new ulong[4];
        private int _tetherCount;
        private float _tetherEndSec;

        private bool _tremorsActive;
        private ulong _tremorsTargetId;
        private Vector2 _tremorsPos;
        private float _tremorsEndSec;
        private int _tremorsHits;
        private float _tremorsLastHitSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _aeroActive = false;
            _breathCount = 0;
            _gustCount = 0;
            _towerCount = 0;
            _tetherCount = 0;
            _tetheredMask = PartyBitMask.Empty;
            _tremorsActive = false;
            _tremorsHits = 0;
            _tremorsLastHitSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAeroIII);
            sink.RegisterOwnedActionId(AidBreathOfDecay);
            sink.RegisterOwnedHeadmarkerId(IconGust);
            sink.RegisterOwnedActionId(AidGust);
            sink.RegisterOwnedActionId(AidProwlingGale);
            sink.RegisterOwnedActionId(AidWindsOfDecay);
            sink.RegisterOwnedHeadmarkerId(IconTrackingTremors);
            sink.RegisterOwnedActionId(AidTrackingTremors);
            sink.RegisterOwnedTetherId(TetherWindsOfDecayBad);
            sink.RegisterOwnedTetherId(TetherWindsOfDecayGood);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;

            switch (cast.ActionId)
            {
                case AidAeroIII:
                    _aeroActive = true;
                    _aeroOrigin = origin;
                    _aeroEndSec = end;
                    break;
                case AidBreathOfDecay:
                    if (_breathCount < _breaths.Length)
                        _breaths[_breathCount++] = HazardSpec.Rect(origin, cast.RotationRad, 40f, 4f, MathF.Max(nowSec, end - 0.35f), end, ownerEntityId: caster.EntityId, id: AidBreathOfDecay, actionId: AidBreathOfDecay);
                    break;
                case AidProwlingGale:
                    if (_towerCount < _towers.Length)
                    {
                        _towers[_towerCount++] = origin;
                        _towerEndSec = end;
                    }
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidAeroIII:
                    _aeroActive = false;
                    break;
                case AidBreathOfDecay:
                    for (var i = _breathCount - 1; i >= 0; i--)
                    {
                        if (_breaths[i].OwnerEntityId == caster.EntityId)
                            _breaths[i] = _breaths[--_breathCount];
                    }
                    break;
                case AidProwlingGale:
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = _towerCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_towers[i], pos) < 4f)
                        {
                            _towers[i] = _towers[--_towerCount];
                            break;
                        }
                    }
                    break;
                }
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (tid == 0UL)
                return;
            if (iconId == IconGust)
            {
                if (_gustCount < _gustTargets.Length)
                {
                    _gustTargets[_gustCount++] = tid;
                    _gustEndSec = nowSec + 5.1f;
                }
            }
            else if (iconId == IconTrackingTremors)
            {
                _tremorsActive = true;
                _tremorsTargetId = tid;
                _tremorsPos = actor.PosXZ;
                _tremorsEndSec = nowSec + 8.5f;
                _tremorsHits = 0;
                _tremorsLastHitSec = 0f;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherWindsOfDecayBad && tether.TetherId != TetherWindsOfDecayGood)
                return;
            if (source.DataId != OidWolfOfWind1 && source.PartySlot < 0)
                return;
            if (source.EntityId == 0UL || tether.TargetEntityId == 0UL)
                return;

            for (var i = 0; i < _tetherCount; i++)
            {
                if ((_tetherSources[i] == source.EntityId && _tetherTargets[i] == tether.TargetEntityId)
                    || (_tetherSources[i] == tether.TargetEntityId && _tetherTargets[i] == source.EntityId))
                {
                    _tetherEndSec = nowSec + 7.1f;
                    return;
                }
            }

            if (_tetherCount < _tetherSources.Length)
            {
                _tetherSources[_tetherCount] = source.EntityId;
                _tetherTargets[_tetherCount] = tether.TargetEntityId;
                _tetherCount++;
                _tetherEndSec = nowSec + 7.1f;
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherWindsOfDecayBad && tether.TetherId != TetherWindsOfDecayGood)
                return;

            for (var i = _tetherCount - 1; i >= 0; i--)
            {
                var match = _tetherSources[i] == source.EntityId
                    && (tether.TargetEntityId == 0UL || _tetherTargets[i] == tether.TargetEntityId);
                var reverseMatch = tether.TargetEntityId != 0UL
                    && _tetherSources[i] == tether.TargetEntityId
                    && _tetherTargets[i] == source.EntityId;
                if (match || reverseMatch)
                {
                    var last = --_tetherCount;
                    _tetherSources[i] = _tetherSources[last];
                    _tetherTargets[i] = _tetherTargets[last];
                }
            }
            if (_tetherCount == 0)
                _tetheredMask = PartyBitMask.Empty;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGust && _gustCount > 0)
            {
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = _gustCount - 1; i >= 0; i--)
                    {
                        if (_gustTargets[i] == cast.TargetEntityId)
                        {
                            _gustTargets[i] = _gustTargets[--_gustCount];
                            return;
                        }
                    }
                }
                _gustCount = 0;
            }
            else if (cast.ActionId == AidWindsOfDecay && _tetherCount > 0)
            {
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    var matchCaster = _tetherSources[i] == caster.EntityId || _tetherTargets[i] == caster.EntityId;
                    var matchTarget = cast.TargetEntityId != 0UL
                        && (_tetherSources[i] == cast.TargetEntityId || _tetherTargets[i] == cast.TargetEntityId);
                    if (matchCaster || matchTarget)
                    {
                        var last = --_tetherCount;
                        _tetherSources[i] = _tetherSources[last];
                        _tetherTargets[i] = _tetherTargets[last];
                        if (_tetherCount == 0)
                            _tetheredMask = PartyBitMask.Empty;
                        return;
                    }
                }
                _tetherCount = 0;
                _tetheredMask = PartyBitMask.Empty;
            }
            else if (cast.ActionId == AidTrackingTremors && _tremorsActive)
            {
                _tremorsHits++;
                _tremorsLastHitSec = nowSec;
                _tremorsEndSec = nowSec + 1.2f;
                if (_tremorsHits >= 8)
                {
                    _tremorsActive = false;
                    _tremorsHits = 0;
                    _tremorsLastHitSec = 0f;
                }
            }
        }

        private static bool TryResolveDecayTetherEndpoints(
            in EncounterWorldView world,
            ulong epA,
            ulong epB,
            out EncounterActor wolf,
            out EncounterActor player)
        {
            if (!world.TryFindActor(epA, out var a) || !world.TryFindActor(epB, out var b))
            {
                wolf = default;
                player = default;
                return false;
            }
            if (a.DataId == OidWolfOfWind1 || (a.PartySlot < 0 && b.PartySlot >= 0))
            {
                wolf = a;
                player = b;
                return true;
            }
            if (b.DataId == OidWolfOfWind1 || (b.PartySlot < 0 && a.PartySlot >= 0))
            {
                wolf = b;
                player = a;
                return true;
            }
            wolf = a;
            player = b;
            return true;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_tremorsActive)
            {
                if (world.TryFindActor(_tremorsTargetId, out var tt))
                    _tremorsPos = tt.PosXZ;
                if (_tremorsHits > 0 && world.NowSec > _tremorsLastHitSec + 1.4f)
                {
                    _tremorsActive = false;
                    _tremorsHits = 0;
                    _tremorsLastHitSec = 0f;
                }
            }

            if (_tetherCount > 0)
            {
                var mask = PartyBitMask.Empty;
                for (var i = 0; i < _tetherCount; i++)
                {
                    if (TryResolveDecayTetherEndpoints(in world, _tetherSources[i], _tetherTargets[i], out _, out var player))
                    {
                        var slot = player.PartySlot;
                        if (slot >= 0 && slot < 8)
                            mask = mask.With(slot);
                    }
                    else if (world.TryFindPartySlot(_tetherTargets[i], out var s))
                    {
                        mask = mask.With(s);
                    }
                    else if (world.TryFindPartySlot(_tetherSources[i], out var s2))
                    {
                        mask = mask.With(s2);
                    }
                }
                _tetheredMask = mask;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_aeroActive)
            {
                if (world.NowSec <= _aeroEndSec + 0.5f)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = _aeroOrigin,
                        DistanceYalms = 8f,
                        StartSec = world.NowSec,
                        EndSec = _aeroEndSec,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
                else
                {
                    _aeroActive = false;
                }
            }

            for (var i = _breathCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _breaths[i].EndSec + 0.5f)
                {
                    _breaths[i] = _breaths[--_breathCount];
                    continue;
                }
                sink.SubmitHazard(in _breaths[i]);
            }

            var selfId = world.Player.EntityId;
            if (_gustCount > 0)
            {
                if (world.NowSec > _gustEndSec + 0.5f)
                {
                    _gustCount = 0;
                }
                else
                {
                    var gustStart = MathF.Max(world.NowSec, _gustEndSec - 0.35f);
                    for (var i = 0; i < _gustCount; i++)
                    {
                        if (world.TryFindActor(_gustTargets[i], out var t) && t.EntityId != selfId)
                        {
                            var slot = t.PartySlot >= 0 ? t.PartySlot : -1;
                            sink.SubmitHazard(HazardSpec.Circle(t.PosXZ, 5f, gustStart, _gustEndSec, HazardCertainty.AllyOwnedDynamic, t.EntityId, AidGust ^ unchecked((uint)t.EntityId), targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidGust));
                        }
                    }
                }
            }

            if (_towerCount > 0)
            {
                if (world.NowSec > _towerEndSec + 0.5f)
                {
                    _towerCount = 0;
                }
                else
                {
                    var decayMode = Module.ActiveStrategy.GetOption("decay.towers", "cw_priority");
                    var preferCw = !string.Equals(decayMode, "ccw_priority", StringComparison.OrdinalIgnoreCase)
                        && Module.ActiveStrategy.PreferClockwise;
                    Span<int> order = stackalloc int[_towerCount];
                    Span<float> keys = stackalloc float[_towerCount];
                    for (var i = 0; i < _towerCount; i++)
                    {
                        order[i] = i;
                        var d = _towers[i] - ArenaCenterXZ;
                        var cwAngle = MathF.Atan2(d.X, -d.Y);
                        if (cwAngle < 0f)
                            cwAngle += MathF.PI * 2f;
                        keys[i] = preferCw ? cwAngle : (MathF.PI * 2f - cwAngle);
                    }
                    for (var i = 1; i < _towerCount; i++)
                    {
                        var ord = order[i];
                        var key = keys[i];
                        var j = i - 1;
                        while (j >= 0 && keys[j] > key)
                        {
                            order[j + 1] = order[j];
                            keys[j + 1] = keys[j];
                            j--;
                        }
                        order[j + 1] = ord;
                        keys[j + 1] = key;
                    }
                    var slots = default(SlotCandidateBuffer8);
                    for (var i = 0; i < _towerCount; i++)
                    {
                        slots[i] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)i,
                            AnchorXZ = _towers[order[i]],
                            CoreRadiusYalms = 2f,
                            AllowedPositions = PartyPositionMask.All,
                            ForbiddenPartyMask = _tetheredMask,
                            IsVitalSlot = true,
                            MinSoakers = 1,
                            MaxSoakers = 1
                        };
                    }
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidProwlingGale,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)_towerCount,
                        Slots = slots,
                        ResolveAtSec = _towerEndSec,
                        AllowedPartyMask = PartyBitMask.All8 & ~_tetheredMask,
                        IsSingleSoakerTowerSet = true
                    });
                }
            }

            if (_tetherCount > 0)
            {
                if (world.NowSec > _tetherEndSec + 0.5f)
                {
                    _tetherCount = 0;
                    _tetheredMask = PartyBitMask.Empty;
                }
                else
                {
                    var tetherHazStart = MathF.Max(world.NowSec, _tetherEndSec - 0.35f);
                    for (var i = 0; i < _tetherCount; i++)
                    {
                        if (!TryResolveDecayTetherEndpoints(in world, _tetherSources[i], _tetherTargets[i], out var src, out var tgt))
                            continue;
                        if (tgt.EntityId == selfId)
                        {
                            sink.SubmitCoupledBand(new CoupledBandSpec
                            {
                                RuleId = AidWindsOfDecay,
                                Kind = CoupledBandKind.PairDistanceBand,
                                PartnerEntityId = src.EntityId,
                                AnchorXZ = src.PosXZ,
                                MinDistanceYalms = 16f,
                                StartSec = world.NowSec,
                                EndSec = _tetherEndSec,
                                Weight = 2.5f,
                                ActionId = AidWindsOfDecay,
                                IsContinuous = true
                            });
                            continue;
                        }
                        var d = tgt.PosXZ - src.PosXZ;
                        if (d.LengthSquared() > 0.01f)
                        {
                            var slot = tgt.PartySlot >= 0 ? tgt.PartySlot : -1;
                            sink.SubmitHazard(HazardSpec.Cone(src.PosXZ, MechanicsMath.FacingFromDirection(d), 40f, 15f * DegToRad, tetherHazStart, _tetherEndSec, HazardCertainty.AllyOwnedDynamic, tgt.EntityId, AidWindsOfDecay ^ unchecked((uint)tgt.EntityId), targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidWindsOfDecay));
                        }
                    }
                }
            }

            if (_tremorsActive)
            {
                if (world.NowSec > _tremorsEndSec + 0.5f)
                {
                    _tremorsActive = false;
                }
                else if (selfId != _tremorsTargetId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = _tremorsPos,
                        RadiusYalms = 5.5f,
                        TargetEntityId = _tremorsTargetId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4.5f,
                        StartSec = world.NowSec,
                        EndSec = _tremorsEndSec,
                        IsMandatory = true
                    });
                }
            }
        }
    }

    private sealed class TerrestrialTitansComponent(EncounterModule module) : EncounterComponent(module)
    {
        private struct TitanEntry
        {
            public HazardSpec Spec;
            public bool IsPrediction;
        }

        private readonly TitanEntry[] _circles = new TitanEntry[4];
        private int _circleCount;
        private readonly TitanEntry[] _towers = new TitanEntry[4];
        private int _towerCount;
        private readonly TitanEntry[] _crosses = new TitanEntry[4];
        private int _crossCount;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_circles, 0, _circleCount);
            Array.Clear(_towers, 0, _towerCount);
            Array.Clear(_crosses, 0, _crossCount);
            _circleCount = 0;
            _towerCount = 0;
            _crossCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTerrestrialTitans);
            sink.RegisterOwnedActionId(AidTowerfall);
            sink.RegisterOwnedActionId(AidFangedCrossing);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId != 0x11D1 || actor.DataId != OidGleamingFang1)
                return;

            var predEnd = nowSec + 6f;
            var spec = HazardSpec.Cross(
                actor.PosXZ, actor.FacingRad, 21f, 3.5f,
                MathF.Max(nowSec, predEnd - 0.35f), predEnd,
                HazardCertainty.DeterministicStatic, actor.EntityId,
                AidFangedCrossing ^ unchecked((uint)actor.EntityId), actionId: AidFangedCrossing);
            UpsertByOwner(_crosses, ref _crossCount, actor.EntityId, in spec, isPrediction: true);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            var hazStart = MathF.Max(nowSec, end - 0.35f);

            switch (cast.ActionId)
            {
                case AidTerrestrialTitans:
                {
                    var circleSpec = HazardSpec.Circle(origin, 5f, hazStart, end, ownerEntityId: caster.EntityId, id: AidTerrestrialTitans ^ unchecked((uint)caster.EntityId), actionId: AidTerrestrialTitans);
                    UpsertByOwner(_circles, ref _circleCount, caster.EntityId, in circleSpec, isPrediction: false);
                    if (_towerCount + 2 <= _towers.Length)
                    {
                        _towers[_towerCount++] = new TitanEntry
                        {
                            Spec = HazardSpec.Rect(origin, cast.RotationRad, 30f, 5f, end, end + 14.7f, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: caster.EntityId, id: AidTowerfall ^ unchecked((uint)caster.EntityId), actionId: AidTowerfall),
                            IsPrediction = true
                        };
                        _towers[_towerCount++] = new TitanEntry
                        {
                            Spec = HazardSpec.Rect(origin, cast.RotationRad + MathF.PI, 30f, 5f, end, end + 14.7f, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: caster.EntityId, id: AidTowerfall ^ unchecked((uint)caster.EntityId) ^ 0x80000000u, actionId: AidTowerfall),
                            IsPrediction = true
                        };
                    }
                    break;
                }
                case AidTowerfall:
                {
                    // Clear only prediction entries regardless of count; preserve all real AidTowerfall casts.
                    for (var i = _towerCount - 1; i >= 0; i--)
                    {
                        if (_towers[i].IsPrediction)
                            _towers[i] = _towers[--_towerCount];
                    }
                    var towerSpec = HazardSpec.Rect(origin, cast.RotationRad, 30f, 5f, hazStart, end, ownerEntityId: caster.EntityId, id: AidTowerfall ^ unchecked((uint)caster.EntityId), actionId: AidTowerfall);
                    UpsertByOwner(_towers, ref _towerCount, caster.EntityId, in towerSpec, isPrediction: false);
                    break;
                }
                case AidFangedCrossing:
                {
                    var crossSpec = HazardSpec.Cross(origin, cast.RotationRad, 21f, 3.5f, hazStart, end, ownerEntityId: caster.EntityId, id: AidFangedCrossing ^ unchecked((uint)caster.EntityId), actionId: AidFangedCrossing);
                    UpsertByOwner(_crosses, ref _crossCount, caster.EntityId, in crossSpec, isPrediction: false);
                    break;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTerrestrialTitans)
                RemoveByOwner(_circles, ref _circleCount, caster.EntityId);
            else if (cast.ActionId == AidTowerfall)
                RemoveByOwner(_towers, ref _towerCount, caster.EntityId);
            else if (cast.ActionId == AidFangedCrossing)
                RemoveByOwner(_crosses, ref _crossCount, caster.EntityId);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            EmitArray(world, sink, _circles, ref _circleCount);
            EmitArray(world, sink, _towers, ref _towerCount);
            EmitArray(world, sink, _crosses, ref _crossCount);
        }

        private static void UpsertByOwner(TitanEntry[] arr, ref int count, ulong ownerId, in HazardSpec spec, bool isPrediction)
        {
            if (ownerId != 0UL)
            {
                for (var i = 0; i < count; i++)
                {
                    if (arr[i].Spec.OwnerEntityId == ownerId)
                    {
                        arr[i] = new TitanEntry { Spec = spec, IsPrediction = isPrediction };
                        return;
                    }
                }
            }

            if (!isPrediction && count >= arr.Length)
            {
                for (var i = 0; i < count; i++)
                {
                    if (arr[i].IsPrediction)
                    {
                        arr[i] = new TitanEntry { Spec = spec, IsPrediction = false };
                        return;
                    }
                }
            }

            if (count < arr.Length)
                arr[count++] = new TitanEntry { Spec = spec, IsPrediction = isPrediction };
        }

        private static void RemoveByOwner(TitanEntry[] arr, ref int count, ulong ownerId)
        {
            if (ownerId == 0UL)
            {
                count = 0;
                return;
            }
            for (var i = count - 1; i >= 0; i--)
            {
                if (arr[i].Spec.OwnerEntityId == ownerId)
                    arr[i] = arr[--count];
            }
        }

        private static void EmitArray(in EncounterWorldView world, IMechanicSink sink, TitanEntry[] arr, ref int count)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (world.NowSec > arr[i].Spec.EndSec + 0.5f)
                {
                    arr[i] = arr[--count];
                    continue;
                }
                if (arr[i].IsPrediction && arr[i].Spec.StartSec > world.NowSec + 1f)
                    sink.SubmitFutureHazard(in arr[i].Spec);
                else
                    sink.SubmitHazard(in arr[i].Spec);
            }
        }
    }

    private sealed class TacticalPackComponent(EncounterModule module) : EncounterComponent(module)
    {
        private PartyBitMask _windpack;
        private PartyBitMask _stonepack;
        private PartyBitMask _vuln;
        private readonly float[] _endExpireSec = new float[8];
        private readonly bool[] _endIsWind = new bool[8];
        private readonly ulong[] _pendingTetherIds = new ulong[8];
        private readonly bool[] _pendingTetherIsWind = new bool[8];
        private int _pendingTetherCount;
        private readonly ulong[] _stalkingTargetIds = new ulong[2];
        private int _stalkingCount;
        private float _stalkingEndSec;
        private bool _alphaActive;
        private float _alphaEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _windpack = PartyBitMask.Empty;
            _stonepack = PartyBitMask.Empty;
            _vuln = PartyBitMask.Empty;
            Array.Clear(_endExpireSec, 0, 8);
            Array.Clear(_endIsWind, 0, 8);
            Array.Clear(_pendingTetherIds, 0, _pendingTetherIds.Length);
            Array.Clear(_pendingTetherIsWind, 0, _pendingTetherIsWind.Length);
            _pendingTetherCount = 0;
            Array.Clear(_stalkingTargetIds, 0, _stalkingTargetIds.Length);
            _stalkingCount = 0;
            _stalkingEndSec = 0f;
            _alphaActive = false;
            _alphaEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidStalkingWind);
            sink.RegisterOwnedActionId(AidStalkingStone);
            sink.RegisterOwnedActionId(AidAlphaWind);
            sink.RegisterOwnedActionId(AidAlphaStone);
            sink.RegisterOwnedTetherId(TetherWindtether);
            sink.RegisterOwnedTetherId(TetherStonetether);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if (slot < 0 || slot >= 8)
                return;

            switch (status.StatusId)
            {
                case SidWindpack:
                    _windpack = _windpack.With(slot);
                    break;
                case SidStonepack:
                    _stonepack = _stonepack.With(slot);
                    break;
                case SidWindborneEnd:
                    _endExpireSec[slot] = nowSec + status.RemainingSec;
                    _endIsWind[slot] = true;
                    break;
                case SidEarthborneEnd:
                    _endExpireSec[slot] = nowSec + status.RemainingSec;
                    _endIsWind[slot] = false;
                    break;
                case SidMagicVulnerabilityUp:
                    _vuln = _vuln.With(slot);
                    break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if (slot < 0 || slot >= 8)
                return;

            switch (status.StatusId)
            {
                case SidWindpack:
                    _windpack = _windpack.Without(slot);
                    break;
                case SidStonepack:
                    _stonepack = _stonepack.Without(slot);
                    break;
                case SidWindborneEnd:
                case SidEarthborneEnd:
                    _endExpireSec[slot] = 0f;
                    break;
                case SidMagicVulnerabilityUp:
                    _vuln = _vuln.Without(slot);
                    break;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherWindtether && tether.TetherId != TetherStonetether)
                return;
            var isWind = tether.TetherId == TetherWindtether;
            if (source.PartySlot >= 0)
            {
                if (isWind)
                    _windpack = _windpack.With(source.PartySlot);
                else
                    _stonepack = _stonepack.With(source.PartySlot);
            }
            else if (tether.TargetEntityId != 0UL)
            {
                // Bidirectional support: Wolf -> Player direction resolves target PartySlot in Update/Emit.
                for (var i = 0; i < _pendingTetherCount; i++)
                {
                    if (_pendingTetherIds[i] == tether.TargetEntityId)
                    {
                        _pendingTetherIsWind[i] = isWind;
                        return;
                    }
                }
                if (_pendingTetherCount < _pendingTetherIds.Length)
                {
                    _pendingTetherIds[_pendingTetherCount] = tether.TargetEntityId;
                    _pendingTetherIsWind[_pendingTetherCount] = isWind;
                    _pendingTetherCount++;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidAlphaWind or AidAlphaStone)
            {
                _alphaActive = true;
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.2f;
                if (end > _alphaEndSec)
                    _alphaEndSec = end;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidAlphaWind or AidAlphaStone)
            {
                if (nowSec >= _alphaEndSec - 0.5f)
                    _alphaActive = false;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconStalkingStoneWind)
                return;
            if (Module is M8sEncounterScript script && script.IsInP2Phase)
                return;
            if (_windpack.IsEmpty && _stonepack.IsEmpty && _pendingTetherCount == 0)
                return;

            var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (tid == 0UL)
                return;
            for (var i = 0; i < _stalkingCount; i++)
            {
                if (_stalkingTargetIds[i] == tid)
                {
                    _stalkingEndSec = nowSec + 5.2f;
                    _alphaActive = true;
                    _alphaEndSec = nowSec + 6.5f;
                    return;
                }
            }
            if (_stalkingCount < _stalkingTargetIds.Length)
                _stalkingTargetIds[_stalkingCount++] = tid;
            _stalkingEndSec = nowSec + 5.2f;
            _alphaActive = true;
            _alphaEndSec = nowSec + 6.5f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidStalkingWind or AidStalkingStone)
            {
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = _stalkingCount - 1; i >= 0; i--)
                    {
                        if (_stalkingTargetIds[i] == cast.TargetEntityId)
                        {
                            _stalkingTargetIds[i] = _stalkingTargetIds[--_stalkingCount];
                            _stalkingTargetIds[_stalkingCount] = 0UL;
                            return;
                        }
                    }
                }
                _stalkingCount = 0;
            }
            else if (cast.ActionId is AidAlphaWind or AidAlphaStone)
            {
                if (nowSec >= _alphaEndSec - 1.5f)
                    _alphaActive = false;
            }
        }

        private void ResolvePendingTethers(in EncounterWorldView world)
        {
            for (var i = _pendingTetherCount - 1; i >= 0; i--)
            {
                if (world.TryFindPartySlot(_pendingTetherIds[i], out var slot) && (uint)slot < 8u)
                {
                    if (_pendingTetherIsWind[i])
                        _windpack = _windpack.With(slot);
                    else
                        _stonepack = _stonepack.With(slot);
                    var last = --_pendingTetherCount;
                    _pendingTetherIds[i] = _pendingTetherIds[last];
                    _pendingTetherIsWind[i] = _pendingTetherIsWind[last];
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pendingTetherCount > 0)
                ResolvePendingTethers(in world);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_pendingTetherCount > 0)
                ResolvePendingTethers(in world);

            var actors = world.Actors;
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            var selfWind = selfSlot >= 0 && _windpack.Has(selfSlot);
            var selfStone = selfSlot >= 0 && _stonepack.Has(selfSlot);

            if (selfWind || selfStone)
            {
                var wantedOid = selfWind ? OidWolfOfStone2 : OidWolfOfWind2;
                var forbidOid = selfWind ? OidWolfOfWind2 : OidWolfOfStone2;
                var forbidWolfFound = false;
                var forbidWolfPos = Vector2.Zero;
                var forbidWolfId = 0UL;
                var wantedWolfFound = false;

                for (var i = 0; i < actors.Length; i++)
                {
                    var a = actors[i];
                    if (a.DataId == wantedOid && a.IsAlive)
                    {
                        wantedWolfFound = true;
                        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = a.EntityId, DataId = a.DataId, Kind = PriorityTargetKind.FocusAdd, Priority = 100, ReasonCode = "pack_target" });
                    }
                    else if (a.DataId == forbidOid && a.IsAlive)
                    {
                        forbidWolfFound = true;
                        forbidWolfPos = a.PosXZ;
                        forbidWolfId = a.EntityId;
                        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = a.EntityId, DataId = a.DataId, Kind = PriorityTargetKind.Forbidden, Priority = 100, ReasonCode = "pack_forbidden" });
                    }
                }

                // Tank Wind/Stone wolf separation hazard when both wolves are alive.
                if (world.Player.Role == JobRole.Tank && wantedWolfFound && forbidWolfFound)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        forbidWolfPos,
                        10f,
                        world.NowSec,
                        world.NowSec + 1.5f,
                        HazardCertainty.AllyOwnedDynamic,
                        forbidWolfId,
                        forbidOid,
                        dangerWeight: 2.0f,
                        targetPartyMask: PartyBitMask.FromSlot(selfSlot),
                        actionId: selfWind ? AidAlphaStone : AidAlphaWind));
                }
            }

            // Orb popping guidance + orb-pop AoE avoidance for non-popping / wrong-element orbs.
            var wantPopOrbOid = 0u;
            var popExp = 0f;
            if (selfSlot >= 0 && selfSlot < 8)
            {
                var exp = _endExpireSec[selfSlot];
                if (exp > world.NowSec && exp - world.NowSec < 9f && !_vuln.Has(selfSlot))
                {
                    wantPopOrbOid = _endIsWind[selfSlot] ? OidFontOfWindAether : OidFontOfEarthAether;
                    popExp = exp;
                }
            }

            var bestOrbIdx = -1;
            var bestOrbDistSq = float.MaxValue;
            for (var i = 0; i < actors.Length; i++)
            {
                var oid = actors[i].DataId;
                if (oid != OidFontOfWindAether && oid != OidFontOfEarthAether)
                    continue;

                if (wantPopOrbOid != 0u && oid == wantPopOrbOid)
                {
                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, actors[i].PosXZ);
                    if (dSq < bestOrbDistSq)
                    {
                        bestOrbDistSq = dSq;
                        bestOrbIdx = i;
                    }
                }
                else
                {
                    // Avoid triggering wrong-element orbs or any orb while Magic Vulnerability Up / outside pop window.
                    sink.SubmitHazard(HazardSpec.Circle(
                        actors[i].PosXZ,
                        3.5f,
                        world.NowSec,
                        world.NowSec + 1.5f,
                        HazardCertainty.DeterministicStatic,
                        actors[i].EntityId,
                        oid ^ unchecked((uint)actors[i].EntityId),
                        dangerWeight: 2.0f,
                        targetPartyMask: selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                        actionId: 0u));
                }
            }

            if (bestOrbIdx >= 0)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = actors[bestOrbIdx].PosXZ,
                    RadiusYalms = 1.5f,
                    TargetEntityId = actors[bestOrbIdx].EntityId,
                    TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                    Weight = 3f,
                    StartSec = world.NowSec,
                    EndSec = popExp
                });
            }

            if (_stalkingCount > 0)
            {
                if (world.NowSec > _stalkingEndSec + 0.5f)
                {
                    _stalkingCount = 0;
                    Array.Clear(_stalkingTargetIds, 0, _stalkingTargetIds.Length);
                }
                else
                {
                    var hazStart = MathF.Max(world.NowSec, _stalkingEndSec - 0.35f);
                    for (var s = 0; s < _stalkingCount; s++)
                    {
                        if (!world.TryFindActor(_stalkingTargetIds[s], out var t) || !t.IsAlive || t.EntityId == selfId)
                            continue;
                        var useEarth = t.PartySlot >= 0 && _windpack.Has(t.PartySlot);
                        var wolfOid = useEarth ? OidWolfOfStone2 : OidWolfOfWind2;
                        var foundWolf = false;
                        var srcPos = Vector2.Zero;
                        for (var i = 0; i < actors.Length; i++)
                        {
                            if (actors[i].DataId == wolfOid)
                            {
                                srcPos = actors[i].PosXZ;
                                foundWolf = true;
                                break;
                            }
                        }
                        if (!foundWolf)
                            continue;
                        var d = t.PosXZ - srcPos;
                        if (d.LengthSquared() > 0.01f)
                        {
                            var aid = useEarth ? AidStalkingStone : AidStalkingWind;
                            var slot = t.PartySlot >= 0 ? t.PartySlot : -1;
                            sink.SubmitHazard(HazardSpec.Rect(
                                srcPos, MechanicsMath.FacingFromDirection(d), 40f, 3f, hazStart, _stalkingEndSec,
                                certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: t.EntityId,
                                id: aid ^ unchecked((uint)t.EntityId), targetPartyMask: PartyBitMask.All8.Without(slot), actionId: aid));
                        }
                    }
                }
            }

            // Tank AlphaWind / AlphaStone cones emitted independently of DPS Stalking casts.
            if (_alphaActive)
            {
                if (world.NowSec > _alphaEndSec + 0.5f)
                {
                    _alphaActive = false;
                }
                else
                {
                    var alphaStart = MathF.Max(world.NowSec, _alphaEndSec - 0.35f);
                    var party = world.Party;
                    for (var i = 0; i < party.Length; i++)
                    {
                        var p = party[i];
                        if (!p.IsAlive || p.Role != JobRole.Tank || p.EntityId == selfId)
                            continue;
                        var pEarth = p.PartySlot >= 0 && _windpack.Has(p.PartySlot);
                        var tWolfOid = pEarth ? OidWolfOfStone2 : OidWolfOfWind2;
                        var foundWolf = false;
                        var wPos = Vector2.Zero;
                        for (var j = 0; j < actors.Length; j++)
                        {
                            if (actors[j].DataId == tWolfOid)
                            {
                                wPos = actors[j].PosXZ;
                                foundWolf = true;
                                break;
                            }
                        }
                        if (!foundWolf)
                            continue;
                        var td = p.PosXZ - wPos;
                        if (td.LengthSquared() > 0.01f)
                        {
                            var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                            var aid = pEarth ? AidAlphaStone : AidAlphaWind;
                            sink.SubmitHazard(HazardSpec.Cone(
                                wPos, MechanicsMath.FacingFromDirection(td), 40f, 45f * DegToRad, alphaStart, _alphaEndSec,
                                HazardCertainty.AllyOwnedDynamic, p.EntityId, aid ^ unchecked((uint)p.EntityId),
                                targetPartyMask: PartyBitMask.All8.Without(slot), actionId: aid));
                        }
                    }
                }
            }
        }
    }

    private sealed class TerrestrialRageAndMoonbeamsComponent(EncounterModule module) : EncounterComponent(module)
    {
        private struct LineEntry
        {
            public HazardSpec Spec;
            public uint GroupId;
            public bool IsPrediction;
        }

        private readonly ulong[] _spreads = new ulong[4];
        private int _spreadCount;
        private bool _stackActive;
        private ulong _stackTargetId;
        private float _ssEndSec;

        private readonly LineEntry[] _lines = new LineEntry[12];
        private int _lineCount;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _spreadCount = 0;
            _stackActive = false;
            Array.Clear(_lines, 0, _lineCount);
            _lineCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconSuspendedStone);
            sink.RegisterOwnedActionId(AidSuspendedStone);
            sink.RegisterOwnedActionId(AidHeavensearth);
            sink.RegisterOwnedActionId(AidFangedCharge);
            sink.RegisterOwnedActionId(AidShadowchase);
            sink.RegisterOwnedActionId(AidRoaringWind);
            sink.RegisterOwnedActionId(AidWealOfStone1);
            sink.RegisterOwnedActionId(AidWealOfStone2);
            sink.RegisterOwnedActionId(AidMoonbeamsBite1);
            sink.RegisterOwnedActionId(AidMoonbeamsBite2);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId == 0x11D2 && actor.DataId == OidGleamingFang2)
            {
                var end = nowSec + 6f;
                var start = MathF.Max(nowSec, end - 0.35f);
                AddLine(AidFangedCharge, true, HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 40f, 3f, start, end, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidFangedCharge ^ unchecked((uint)actor.EntityId), actionId: AidFangedCharge));
                AddLine(AidFangedCharge, true, HazardSpec.Rect(actor.PosXZ, actor.FacingRad + MathF.PI, 40f, 3f, start, end, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidFangedCharge ^ unchecked((uint)actor.EntityId) ^ 0x80000000u, actionId: AidFangedCharge));
            }
            else if (timelineId == 0x11D1 && actor.DataId == OidHowlingBladeShadow)
            {
                var end = nowSec + 3.1f;
                AddLine(AidShadowchase, true, HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 40f, 4f, MathF.Max(nowSec, end - 0.35f), end, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidShadowchase ^ unchecked((uint)actor.EntityId), actionId: AidShadowchase));
            }
            else if (timelineId == 0x11D2 && actor.DataId == OidWolfOfWind4)
            {
                var end = nowSec + 5.6f;
                AddLine(AidRoaringWind, true, HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 40f, 4f, MathF.Max(nowSec, end - 0.35f), end, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidRoaringWind ^ unchecked((uint)actor.EntityId), actionId: AidRoaringWind));
            }
            else if (timelineId == 0x11D2 && actor.DataId == OidWolfOfStone3)
            {
                var end = nowSec + 5.6f;
                AddLine(AidWealOfStone1, true, HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 40f, 3f, MathF.Max(nowSec, end - 0.35f), end, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidWealOfStone1 ^ unchecked((uint)actor.EntityId), actionId: AidWealOfStone1));
            }
        }

        public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
        {
            if (actor.DataId != OidMoonlitShadow || (newState != 6 && newState != 7))
                return;
            var sign = newState == 7 ? 1f : -1f;
            var offset = sign * 10f * MechanicsMath.DirectionFromFacing(actor.FacingRad + MathF.PI * 0.5f);
            var end = nowSec + 11.1f;
            AddLine(AidMoonbeamsBite1, true, HazardSpec.Rect(actor.PosXZ + offset, actor.FacingRad, 40f, 10f, MathF.Max(nowSec, end - 0.35f), end, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidMoonbeamsBite1 ^ unchecked((uint)actor.EntityId), actionId: AidMoonbeamsBite1));
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (tid == 0UL)
                return;
            if (iconId == IconSuspendedStone)
            {
                if (_spreadCount < _spreads.Length)
                    _spreads[_spreadCount++] = tid;
                _ssEndSec = nowSec + 5.1f;
            }
            else if (iconId == IconHeavensearth)
            {
                var isP2 = (Module is M8sEncounterScript script && script.IsInP2Phase)
                    || Module.CurrentBounds.HalfWidthOrRadius > 15f;
                if (!isP2)
                {
                    _stackActive = true;
                    _stackTargetId = tid;
                    _ssEndSec = nowSec + 5.1f;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            var hazStart = MathF.Max(nowSec, end - 0.35f);
            switch (cast.ActionId)
            {
                case AidFangedCharge:
                    ReplaceLine(caster.EntityId, AidFangedCharge, HazardSpec.Rect(origin, cast.RotationRad, 40f, 3f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId ^ unchecked((uint)caster.EntityId), actionId: cast.ActionId));
                    break;
                case AidShadowchase:
                    ReplaceLine(caster.EntityId, AidShadowchase, HazardSpec.Rect(origin, cast.RotationRad, 40f, 4f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId ^ unchecked((uint)caster.EntityId), actionId: cast.ActionId));
                    break;
                case AidRoaringWind:
                    ReplaceLine(caster.EntityId, AidRoaringWind, HazardSpec.Rect(origin, cast.RotationRad, 40f, 4f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId ^ unchecked((uint)caster.EntityId), actionId: cast.ActionId));
                    break;
                case AidWealOfStone1:
                case AidWealOfStone2:
                    ReplaceLine(caster.EntityId, AidWealOfStone1, HazardSpec.Rect(origin, cast.RotationRad, 40f, 3f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId ^ unchecked((uint)caster.EntityId), actionId: cast.ActionId));
                    break;
                case AidMoonbeamsBite1:
                case AidMoonbeamsBite2:
                {
                    var sign = cast.ActionId == AidMoonbeamsBite2 ? 1f : -1f;
                    var offset = sign * 10f * MechanicsMath.DirectionFromFacing(cast.RotationRad + MathF.PI * 0.5f);
                    ReplaceLine(caster.EntityId, AidMoonbeamsBite1, HazardSpec.Rect(origin + offset, cast.RotationRad, 40f, 10f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId ^ unchecked((uint)caster.EntityId), actionId: cast.ActionId));
                    break;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidFangedCharge:
                case AidShadowchase:
                case AidRoaringWind:
                case AidWealOfStone1:
                case AidWealOfStone2:
                case AidMoonbeamsBite1:
                case AidMoonbeamsBite2:
                    for (var i = _lineCount - 1; i >= 0; i--)
                    {
                        if (_lines[i].Spec.OwnerEntityId == caster.EntityId)
                            _lines[i] = _lines[--_lineCount];
                    }
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSuspendedStone && _spreadCount > 0)
            {
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = _spreadCount - 1; i >= 0; i--)
                    {
                        if (_spreads[i] == cast.TargetEntityId)
                        {
                            _spreads[i] = _spreads[--_spreadCount];
                            return;
                        }
                    }
                }
                _spreadCount = 0;
            }
            else if (cast.ActionId == AidHeavensearth)
                _stackActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = _lineCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].Spec.EndSec + 0.5f)
                {
                    _lines[i] = _lines[--_lineCount];
                    continue;
                }
                sink.SubmitHazard(in _lines[i].Spec);
            }

            if ((_spreadCount > 0 || _stackActive) && world.NowSec > _ssEndSec + 0.5f)
            {
                _spreadCount = 0;
                _stackActive = false;
                return;
            }

            var selfId = world.Player.EntityId;
            var hazStart = MathF.Max(world.NowSec, _ssEndSec - 0.35f);
            var spreadMask = PartyBitMask.Empty;
            var selfIsSpread = false;

            for (var i = 0; i < _spreadCount; i++)
            {
                if (_spreads[i] == selfId)
                    selfIsSpread = true;
                if (world.TryFindPartySlot(_spreads[i], out var spSlot) && (uint)spSlot < 8u)
                    spreadMask = spreadMask.With(spSlot);
                if (world.TryFindActor(_spreads[i], out var s) && s.EntityId != selfId)
                {
                    var slot = s.PartySlot >= 0 ? s.PartySlot : -1;
                    sink.SubmitHazard(HazardSpec.Circle(
                        s.PosXZ, 6f, hazStart, _ssEndSec,
                        HazardCertainty.AllyOwnedDynamic, s.EntityId, AidSuspendedStone ^ unchecked((uint)s.EntityId),
                        targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidSuspendedStone));
                }
            }

            if (_stackActive && world.TryFindActor(_stackTargetId, out var st) && st.IsAlive)
            {
                if (selfIsSpread)
                {
                    // Suspended Stone spread holders must stay away from the Heavensearth stack.
                    sink.SubmitHazard(HazardSpec.Circle(
                        st.PosXZ, 6f, hazStart, _ssEndSec,
                        HazardCertainty.DeterministicStatic, st.EntityId, AidHeavensearth,
                        dangerWeight: 2.5f, actionId: AidHeavensearth));
                }
                else if (st.EntityId != selfId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = st.PosXZ,
                        RadiusYalms = 5.5f,
                        TargetEntityId = st.EntityId,
                        TargetPartyMask = PartyBitMask.All8 & ~spreadMask,
                        Weight = 4.5f,
                        StartSec = world.NowSec,
                        EndSec = _ssEndSec,
                        IsMandatory = true
                    });
                }
            }
        }

        private void AddLine(uint groupId, bool isPrediction, in HazardSpec spec)
        {
            if (_lineCount < _lines.Length)
            {
                _lines[_lineCount++] = new LineEntry
                {
                    Spec = spec,
                    GroupId = groupId,
                    IsPrediction = isPrediction
                };
            }
        }

        private void ReplaceLine(ulong ownerId, uint groupId, in HazardSpec spec)
        {
            // 1. Match own prediction first (with closest facing for dual-line FangedCharge).
            var bestOwnPred = -1;
            var bestAngleDiff = float.MaxValue;
            for (var i = 0; i < _lineCount; i++)
            {
                if (_lines[i].Spec.OwnerEntityId == ownerId && _lines[i].GroupId == groupId && _lines[i].IsPrediction)
                {
                    var diff = MathF.Abs(MechanicsMath.NormalizeSignedAngle(_lines[i].Spec.FacingRad - spec.FacingRad));
                    if (diff < bestAngleDiff)
                    {
                        bestAngleDiff = diff;
                        bestOwnPred = i;
                    }
                }
            }
            if (bestOwnPred >= 0)
            {
                _lines[bestOwnPred] = new LineEntry { Spec = spec, GroupId = groupId, IsPrediction = false };
                return;
            }

            // 2. Match same-owner real entry for single-line casts (update in place).
            if (groupId != AidFangedCharge && ownerId != 0UL)
            {
                for (var i = 0; i < _lineCount; i++)
                {
                    if (_lines[i].Spec.OwnerEntityId == ownerId && _lines[i].GroupId == groupId)
                    {
                        _lines[i] = new LineEntry { Spec = spec, GroupId = groupId, IsPrediction = false };
                        return;
                    }
                }
            }

            // 3. Fallback: replace ONLY an unmatched prediction of the same group (NEVER overwrite another clone's real cast).
            for (var i = 0; i < _lineCount; i++)
            {
                if (_lines[i].IsPrediction && _lines[i].GroupId == groupId)
                {
                    _lines[i] = new LineEntry { Spec = spec, GroupId = groupId, IsPrediction = false };
                    return;
                }
            }

            AddLine(groupId, false, in spec);
        }
    }

    private sealed class P2CoreMechanicsComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly ulong[] _quakeTargets = new ulong[2];
        private int _quakeCount;
        private float _quakeEndSec;

        private readonly ulong[] _uvTargets = new ulong[5];
        private int _uvCount;
        private float _uvEndSec;

        private readonly HazardSpec[] _beams = new HazardSpec[6];
        private int _beamCount;

        private bool _twinbiteActive;
        private float _twinbiteEndSec;

        private readonly HazardSpec[] _heroBlow = new HazardSpec[2];
        private int _heroBlowCount;

        private bool _purgeActive;
        private readonly ulong[] _purgePendingIds = new ulong[2];
        private int _purgePendingCount;
        private ulong _geoTankId;
        private ulong _aeroHealerId;
        private float _purgeEndSec;
        private PartyBitMask _boundMask;
        private bool _harvestActive;
        private HazardSpec _harvestHazard;
        private int _twinbiteHits;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _quakeCount = 0;
            _uvCount = 0;
            _beamCount = 0;
            _twinbiteActive = false;
            _twinbiteHits = 0;
            _heroBlowCount = 0;
            _purgeActive = false;
            _purgePendingCount = 0;
            Array.Clear(_purgePendingIds, 0, _purgePendingIds.Length);
            _geoTankId = 0UL;
            _aeroHealerId = 0UL;
            _boundMask = PartyBitMask.Empty;
            _harvestActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidQuakeIII);
            sink.RegisterOwnedHeadmarkerId(IconHeavensearth);
            sink.RegisterOwnedHeadmarkerId(IconUltraviolentRay);
            sink.RegisterOwnedActionId(AidUltraviolentRay);
            sink.RegisterOwnedActionId(AidGleamingBeam);
            sink.RegisterOwnedActionId(AidGleamingBarrage);
            sink.RegisterOwnedActionId(AidTwinbiteVisual);
            sink.RegisterOwnedActionId(AidTwinbite);
            sink.RegisterOwnedActionId(AidHerosBlow1);
            sink.RegisterOwnedActionId(AidHerosBlowVisual);
            sink.RegisterOwnedActionId(AidHerosBlow2);
            sink.RegisterOwnedActionId(AidFangedMaw);
            sink.RegisterOwnedActionId(AidFangedPerimeter);
            sink.RegisterOwnedActionId(AidHuntersHarvest);
            sink.RegisterOwnedActionId(AidAerotemporalBlast);
            sink.RegisterOwnedActionId(AidGeotemporalBlast);
            sink.RegisterOwnedHeadmarkerId(IconStalkingStoneWind);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidBind && actor.PartySlot >= 0)
                _boundMask = _boundMask.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidBind && actor.PartySlot >= 0)
                _boundMask = _boundMask.Without(actor.PartySlot);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId == 0x11D3 && actor.DataId == OidGleamingFangP21 && _beamCount < _beams.Length)
                _beams[_beamCount++] = HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 31f, 4f, nowSec, nowSec + 6.1f, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidGleamingBeam, actionId: AidGleamingBeam);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (tid == 0UL)
                return;
            var isP2 = (Module is M8sEncounterScript script && script.IsInP2Phase)
                || Module.CurrentBounds.HalfWidthOrRadius > 15f;
            if (iconId == IconHeavensearth && isP2)
            {
                for (var i = 0; i < _quakeCount; i++)
                    if (_quakeTargets[i] == tid) { _quakeEndSec = nowSec + 5.1f; return; }
                if (_quakeCount < _quakeTargets.Length)
                    _quakeTargets[_quakeCount++] = tid;
                _quakeEndSec = nowSec + 5.1f;
            }
            else if (iconId == IconUltraviolentRay)
            {
                for (var i = 0; i < _uvCount; i++)
                    if (_uvTargets[i] == tid) { _uvEndSec = nowSec + 6.1f; return; }
                if (_uvCount < _uvTargets.Length)
                    _uvTargets[_uvCount++] = tid;
                _uvEndSec = nowSec + 6.1f;
            }
            else if (iconId == IconStalkingStoneWind && isP2)
            {
                // Resolve Tank vs Healer role in Update/Emit via world.TryFindActor (actor in OnEventIcon may be Boss).
                _purgeActive = true;
                _purgeEndSec = nowSec + 10.3f;
                for (var i = 0; i < _purgePendingCount; i++)
                    if (_purgePendingIds[i] == tid) return;
                if (_purgePendingCount < _purgePendingIds.Length)
                    _purgePendingIds[_purgePendingCount++] = tid;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            var hazStart = MathF.Max(nowSec, end - 0.35f);

            switch (cast.ActionId)
            {
                case AidGleamingBeam:
                case AidGleamingBarrage:
                    if (_beamCount < _beams.Length)
                        _beams[_beamCount++] = HazardSpec.Rect(origin, cast.RotationRad, 31f, 4f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId ^ unchecked((uint)caster.EntityId), actionId: cast.ActionId);
                    break;
                case AidTwinbiteVisual:
                    _twinbiteActive = true;
                    _twinbiteEndSec = end + 0.1f;
                    break;
                case AidHerosBlow1:
                case AidHerosBlow2:
                    if (_heroBlowCount < _heroBlow.Length)
                    {
                        var offset = cast.ActionId == AidHerosBlow1 ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                        _heroBlow[_heroBlowCount++] = HazardSpec.Cone(origin, cast.RotationRad + offset, 40f, 90f * DegToRad, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    }
                    break;
                case AidFangedMaw:
                    if (_heroBlowCount < _heroBlow.Length)
                        _heroBlow[_heroBlowCount++] = HazardSpec.Circle(origin, 22f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    break;
                case AidFangedPerimeter:
                    if (_heroBlowCount < _heroBlow.Length)
                        _heroBlow[_heroBlowCount++] = HazardSpec.Donut(origin, 15f, 30f, hazStart, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    break;
                case AidHuntersHarvest:
                    _harvestHazard = HazardSpec.Cone(origin, cast.RotationRad, 40f, 105f * DegToRad, hazStart, end, ownerEntityId: caster.EntityId, id: AidHuntersHarvest, actionId: AidHuntersHarvest);
                    _harvestActive = true;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidGleamingBeam:
                case AidGleamingBarrage:
                    for (var i = _beamCount - 1; i >= 0; i--)
                    {
                        if (_beams[i].OwnerEntityId == caster.EntityId)
                            _beams[i] = _beams[--_beamCount];
                    }
                    break;
                case AidHerosBlow1:
                case AidHerosBlow2:
                    _heroBlowCount = 0;
                    break;
                case AidHuntersHarvest:
                    _harvestActive = false;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidQuakeIII:
                    if (cast.TargetEntityId != 0UL && _quakeCount > 1)
                    {
                        for (var i = _quakeCount - 1; i >= 0; i--)
                        {
                            if (_quakeTargets[i] == cast.TargetEntityId)
                            {
                                _quakeTargets[i] = _quakeTargets[--_quakeCount];
                                return;
                            }
                        }
                    }
                    _quakeCount = 0;
                    break;
                case AidUltraviolentRay:
                    if (cast.TargetEntityId != 0UL && _uvCount > 1)
                    {
                        for (var i = _uvCount - 1; i >= 0; i--)
                        {
                            if (_uvTargets[i] == cast.TargetEntityId)
                            {
                                _uvTargets[i] = _uvTargets[--_uvCount];
                                return;
                            }
                        }
                    }
                    _uvCount = 0;
                    break;
                case AidTwinbite:
                    if (++_twinbiteHits >= 2)
                    {
                        _twinbiteActive = false;
                        _twinbiteHits = 0;
                    }
                    break;
                case AidAerotemporalBlast:
                    _aeroHealerId = 0UL;
                    if (_geoTankId == 0UL)
                    {
                        _purgeActive = false;
                        _purgePendingCount = 0;
                    }
                    break;
                case AidGeotemporalBlast:
                    _geoTankId = 0UL;
                    if (_aeroHealerId == 0UL)
                    {
                        _purgeActive = false;
                        _purgePendingCount = 0;
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_purgeActive && _purgePendingCount > 0)
            {
                for (var i = 0; i < _purgePendingCount; i++)
                {
                    if (!world.TryFindActor(_purgePendingIds[i], out var target))
                        continue;
                    if (target.Role == JobRole.Tank)
                        _geoTankId = target.EntityId;
                    else if (target.Role == JobRole.Healer)
                        _aeroHealerId = target.EntityId;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;

            if (_quakeCount > 0)
            {
                if (world.NowSec > _quakeEndSec + 0.5f)
                {
                    _quakeCount = 0;
                }
                else
                {
                    Span<ulong> validIds = stackalloc ulong[2];
                    Span<Vector2> validCenters = stackalloc Vector2[2];
                    Span<PartyPosition> carrierPositions = stackalloc PartyPosition[2];
                    var validCount = 0;
                    var selfCarrierIdx = -1;

                    for (var i = 0; i < _quakeCount && validCount < 2; i++)
                    {
                        if (!world.TryFindActor(_quakeTargets[i], out var qt) || !qt.IsAlive)
                            continue;
                        var idx = FindPlatformIndex(qt.PosXZ);
                        var center = idx >= 0 ? PlatformCenters[idx] : qt.PosXZ;
                        if (qt.EntityId == selfId)
                            selfCarrierIdx = validCount;
                        validIds[validCount] = qt.EntityId;
                        validCenters[validCount] = center;
                        carrierPositions[validCount] = qt.PartyPosition;
                        validCount++;
                    }

                    if (validCount > 0)
                    {
                        var qHazStart = MathF.Max(world.NowSec, _quakeEndSec - 0.35f);
                        if (selfCarrierIdx >= 0)
                        {
                            if (validCount == 2)
                            {
                                var otherIdx = 1 - selfCarrierIdx;
                                sink.SubmitHazard(HazardSpec.Circle(
                                    validCenters[otherIdx], 8f, qHazStart, _quakeEndSec,
                                    HazardCertainty.DeterministicStatic, validIds[otherIdx], AidQuakeIII ^ unchecked((uint)validIds[otherIdx]),
                                    dangerWeight: 2.5f, actionId: AidQuakeIII));
                            }
                        }
                        else if (validCount == 1)
                        {
                            if ((uint)selfSlot >= 8u || !_boundMask.Has(selfSlot))
                            {
                                sink.SubmitGoal(new GoalHintSpec
                                {
                                    Kind = GoalHintKind.StackOnAlly,
                                    TargetXZ = validCenters[0],
                                    RadiusYalms = 7.0f,
                                    TargetEntityId = validIds[0],
                                    TargetPartyMask = PartyBitMask.All8 & ~_boundMask,
                                    Weight = 4.5f,
                                    StartSec = world.NowSec,
                                    EndSec = _quakeEndSec,
                                    IsMandatory = true
                                });
                            }
                        }
                        else
                        {
                            var slots = default(SlotCandidateBuffer8);
                            var slotAllowed = PartyBitMask.All8 & ~_boundMask;
                            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                                ? world.Player.PartyPosition.ToMask()
                                : PartyPositionMask.None;
                            var myGroupIdx = -1;
                            var hasGrouping = false;

                            for (var k = 0; k < validCount; k++)
                            {
                                if (world.TryFindPartySlot(validIds[k], out var cSlot) && (uint)cSlot < 8u && cSlot != selfSlot)
                                    slotAllowed = slotAllowed.Without(cSlot);

                                var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                                    PartyGroupingMode.LightParty, carrierPositions[..validCount], k, out var lpMask);
                                if (resolved)
                                {
                                    hasGrouping = true;
                                    if (selfPosBit != PartyPositionMask.None && (lpMask & selfPosBit) != PartyPositionMask.None)
                                        myGroupIdx = k;
                                }

                                slots[k] = new SlotCandidateSpec
                                {
                                    SlotIndex = (byte)k,
                                    AnchorXZ = validCenters[k],
                                    CoreRadiusYalms = 7.0f,
                                    AllowedPositions = resolved ? lpMask : PartyPositionMask.All,
                                    ForbiddenPartyMask = _boundMask,
                                    IsVitalSlot = true,
                                    MinSoakers = 3,
                                    MaxSoakers = 3
                                };
                            }

                            if (hasGrouping && myGroupIdx >= 0)
                            {
                                var otherIdx = 1 - myGroupIdx;
                                sink.SubmitHazard(HazardSpec.Circle(
                                    validCenters[otherIdx], 8f, qHazStart, _quakeEndSec,
                                    HazardCertainty.DeterministicStatic, validIds[otherIdx], AidQuakeIII ^ unchecked((uint)validIds[otherIdx]),
                                    dangerWeight: 2.5f, actionId: AidQuakeIII));
                            }

                            sink.SubmitSlotAssignment(new SlotAssignmentSpec
                            {
                                RuleId = AidQuakeIII,
                                StageIndex = 0,
                                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                                SlotCount = (byte)validCount,
                                Slots = slots,
                                ResolveAtSec = _quakeEndSec,
                                AllowedPartyMask = slotAllowed
                            });
                        }
                    }
                }
            }

            if (_uvCount > 0)
            {
                if (world.NowSec > _uvEndSec + 0.5f)
                {
                    _uvCount = 0;
                }
                else
                {
                    var uvStart = MathF.Max(world.NowSec, _uvEndSec - 0.35f);
                    var selfIsUv = false;
                    var selfRank = Module.ActiveStrategy.GetRoleRank(world.Player.PartyPosition);
                    var selfOrderIndex = 0;

                    for (var i = 0; i < _uvCount; i++)
                    {
                        if (_uvTargets[i] == selfId)
                        {
                            selfIsUv = true;
                            continue;
                        }
                        if (!world.TryFindActor(_uvTargets[i], out var ut))
                            continue;

                        var otherRank = Module.ActiveStrategy.GetRoleRank(ut.PartyPosition);
                        if (otherRank < selfRank || (otherRank == selfRank && ut.EntityId < selfId))
                            selfOrderIndex++;

                        var idx = FindPlatformIndex(ut.PosXZ);
                        if (idx < 0)
                            continue;
                        var slot = ut.PartySlot >= 0 ? ut.PartySlot : -1;
                        sink.SubmitHazard(HazardSpec.Rect(
                            ArenaCenterXZ,
                            PlatformAnglesRad[idx],
                            40f,
                            8.5f,
                            uvStart,
                            _uvEndSec,
                            certainty: HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: ut.EntityId,
                            id: AidUltraviolentRay ^ unchecked((uint)ut.EntityId),
                            targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidUltraviolentRay));
                    }

                    // 1-per-platform spread assignment for marked Ultraviolent Ray targets.
                    if (selfIsUv)
                    {
                        Span<int> walkable = stackalloc int[5];
                        var walkableCount = 0;
                        var preferCw = Module.ActiveStrategy.PreferClockwise;
                        var script = Module as M8sEncounterScript;
                        for (var k = 0; k < 5; k++)
                        {
                            var pIdx = preferCw ? k : (5 - k) % 5;
                            if (script is null || script.IsPlatformWalkable(pIdx))
                                walkable[walkableCount++] = pIdx;
                        }
                        if (walkableCount > 0)
                        {
                            var assignedPlat = walkable[selfOrderIndex % walkableCount];
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = PlatformCenters[assignedPlat],
                                RadiusYalms = 5.5f,
                                TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                                Weight = 4.0f,
                                StartSec = world.NowSec,
                                EndSec = _uvEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                }
            }

            for (var i = _beamCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _beams[i].EndSec + 0.5f)
                {
                    _beams[i] = _beams[--_beamCount];
                    continue;
                }
                sink.SubmitHazard(in _beams[i]);
            }

            if (_twinbiteActive)
            {
                if (world.NowSec > _twinbiteEndSec + 0.5f)
                {
                    _twinbiteActive = false;
                    _twinbiteHits = 0;
                }
                else
                {
                    var tbStart = MathF.Max(world.NowSec, _twinbiteEndSec - 0.35f);
                    var party = world.Party;
                    for (var i = 0; i < party.Length; i++)
                    {
                        var p = party[i];
                        if (!p.IsAlive || p.Role != JobRole.Tank || p.EntityId == selfId)
                            continue;
                        var idx = FindPlatformIndex(p.PosXZ);
                        var center = idx >= 0 ? PlatformCenters[idx] : p.PosXZ;
                        var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                        sink.SubmitHazard(HazardSpec.Circle(center, 8f, tbStart, _twinbiteEndSec, HazardCertainty.AllyOwnedDynamic, p.EntityId, AidTwinbite ^ unchecked((uint)p.EntityId), targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidTwinbite));
                    }
                    sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.TankBuster, ActionOrStatusId = AidTwinbite, TriggerAtSec = _twinbiteEndSec, Severity = 4, HintCode = "twinbite_tb" });
                }
            }

            for (var i = _heroBlowCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _heroBlow[i].EndSec + 0.5f)
                {
                    _heroBlow[i] = _heroBlow[--_heroBlowCount];
                    continue;
                }
                sink.SubmitHazard(in _heroBlow[i]);
            }

            if (_harvestActive)
            {
                if (world.NowSec <= _harvestHazard.EndSec + 0.5f)
                    sink.SubmitHazard(in _harvestHazard);
                else
                    _harvestActive = false;
            }

            if (_purgeActive)
            {
                if (world.NowSec > _purgeEndSec + 0.5f)
                {
                    _purgeActive = false;
                    _purgePendingCount = 0;
                    _geoTankId = 0UL;
                    _aeroHealerId = 0UL;
                }
                else
                {
                    var purgeStart = MathF.Max(world.NowSec, _purgeEndSec - 0.35f);
                    var geoTankMask = PartyBitMask.Empty;
                    if (_geoTankId != 0UL && world.TryFindPartySlot(_geoTankId, out var gtSlot) && (uint)gtSlot < 8u)
                        geoTankMask = PartyBitMask.FromSlot(gtSlot);

                    if (_geoTankId != 0UL && world.TryFindActor(_geoTankId, out var gt))
                    {
                        if (gt.EntityId != selfId)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(gt.PosXZ, 16f, purgeStart, _purgeEndSec, HazardCertainty.AllyOwnedDynamic, gt.EntityId, AidGeotemporalBlast, targetPartyMask: PartyBitMask.All8 & ~geoTankMask, actionId: AidGeotemporalBlast));
                        }
                        sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.TankBuster, TargetEntityId = gt.EntityId, ActionOrStatusId = AidGeotemporalBlast, TriggerAtSec = _purgeEndSec, Severity = 4, HintCode = "geotemporal_tb" });
                    }

                    if (_aeroHealerId != 0UL && world.TryFindActor(_aeroHealerId, out var ah))
                    {
                        if (selfId == _geoTankId)
                        {
                            // Tank carrying 16y Geotemporal Blast avoids Healer stack and _boundMask players, anchoring on farthest safe platform.
                            sink.SubmitHazard(HazardSpec.Circle(ah.PosXZ, 16f, purgeStart, _purgeEndSec, HazardCertainty.DeterministicStatic, ah.EntityId, AidAerotemporalBlast, dangerWeight: 3f, actionId: AidAerotemporalBlast));
                            var party = world.Party;
                            for (var i = 0; i < party.Length; i++)
                            {
                                var bp = party[i];
                                var bSlot = bp.PartySlot >= 0 ? bp.PartySlot : i;
                                if (!bp.IsAlive || bp.EntityId == selfId || (uint)bSlot >= 8u || !_boundMask.Has(bSlot))
                                    continue;
                                sink.SubmitHazard(HazardSpec.Circle(
                                    bp.PosXZ, 16f, purgeStart, _purgeEndSec,
                                    HazardCertainty.AllyOwnedDynamic, bp.EntityId, AidGeotemporalBlast ^ unchecked((uint)bp.EntityId),
                                    dangerWeight: 3f, targetPartyMask: selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                                    actionId: AidGeotemporalBlast));
                            }

                            var script = Module as M8sEncounterScript;
                            var bestPlat = -1;
                            var bestMinDistSq = -1f;
                            for (var pIdx = 0; pIdx < 5; pIdx++)
                            {
                                if (script is not null && !script.IsPlatformWalkable(pIdx))
                                    continue;
                                var platPos = PlatformCenters[pIdx];
                                var minDistSq = Vector2.DistanceSquared(platPos, ah.PosXZ);
                                for (var i = 0; i < party.Length; i++)
                                {
                                    var bp = party[i];
                                    var bSlot = bp.PartySlot >= 0 ? bp.PartySlot : i;
                                    if (!bp.IsAlive || bp.EntityId == selfId || (uint)bSlot >= 8u || !_boundMask.Has(bSlot))
                                        continue;
                                    var dSq = Vector2.DistanceSquared(platPos, bp.PosXZ);
                                    if (dSq < minDistSq)
                                        minDistSq = dSq;
                                }
                                if (minDistSq > bestMinDistSq)
                                {
                                    bestMinDistSq = minDistSq;
                                    bestPlat = pIdx;
                                }
                            }
                            if (bestPlat >= 0)
                            {
                                sink.SubmitGoal(new GoalHintSpec
                                {
                                    Kind = GoalHintKind.PointAnchor,
                                    TargetXZ = PlatformCenters[bestPlat],
                                    RadiusYalms = 5.0f,
                                    TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                                    Weight = 4.5f,
                                    StartSec = world.NowSec,
                                    EndSec = _purgeEndSec,
                                    IsMandatory = true
                                });
                            }
                        }
                        else if (ah.EntityId != selfId && ((uint)selfSlot >= 8u || !_boundMask.Has(selfSlot)))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = ah.PosXZ,
                                RadiusYalms = 5.5f,
                                TargetEntityId = ah.EntityId,
                                TargetPartyMask = PartyBitMask.All8 & ~_boundMask & ~geoTankMask,
                                Weight = 4.5f,
                                StartSec = world.NowSec,
                                EndSec = _purgeEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                }
            }
        }
    }

    private sealed class TwofoldTempestComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly Vector2[] _voidzones = new Vector2[3];
        private int _voidzoneCount;
        private bool _tetherActive;
        private ulong _tetherTargetId;
        private float _activationSec;
        private int _waveCount;
        private PartyBitMask _vulnMask;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _voidzoneCount = 0;
            _tetherActive = false;
            _tetherTargetId = 0UL;
            _activationSec = 0f;
            _waveCount = 0;
            _vulnMask = PartyBitMask.Empty;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTwofoldTempestVisual1);
            sink.RegisterOwnedActionId(AidTwofoldTempestRect);
            sink.RegisterOwnedActionId(AidTwofoldTempestCircle);
            sink.RegisterOwnedTetherId(TetherTwofoldTempest);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidWindVoidzone && _voidzoneCount < _voidzones.Length)
                _voidzones[_voidzoneCount++] = actor.PosXZ;
        }

        public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
        {
            if (actor.DataId != OidWindVoidzone || state != 0x004 || _voidzoneCount == 0)
                return;

            var bestIdx = -1;
            var bestDistSq = 16f;
            for (var i = 0; i < _voidzoneCount; i++)
            {
                var dSq = Vector2.DistanceSquared(_voidzones[i], actor.PosXZ);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0)
                bestIdx = 0;
            for (var i = bestIdx; i < _voidzoneCount - 1; i++)
                _voidzones[i] = _voidzones[i + 1];
            _voidzoneCount--;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidMagicVulnerabilityUp && actor.PartySlot >= 0)
                _vulnMask = _vulnMask.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidMagicVulnerabilityUp && actor.PartySlot >= 0)
                _vulnMask = _vulnMask.Without(actor.PartySlot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTwofoldTempestVisual1)
            {
                _waveCount = 0;
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 0.1f;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherTwofoldTempest)
            {
                _tetherActive = true;
                _tetherTargetId = source.PartySlot >= 0 ? source.EntityId : tether.TargetEntityId;
                if (_activationSec <= nowSec)
                    _activationSec = nowSec + 7f;
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == 0u || tether.TetherId == TetherTwofoldTempest)
                _tetherActive = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTwofoldTempestCircle)
            {
                _tetherActive = false;
            }
            else if (cast.ActionId == AidTwofoldTempestRect)
            {
                _waveCount++;
                if (_waveCount >= 4)
                {
                    _activationSec = 0f;
                    _waveCount = 0;
                }
                else
                {
                    _activationSec = nowSec + 5.2f;
                }
            }
        }

        private bool PlatformHasVoidzone(int platIdx)
        {
            var center = PlatformCenters[platIdx];
            for (var i = 0; i < _voidzoneCount; i++)
            {
                if (Vector2.DistanceSquared(_voidzones[i], center) <= P2IslandRadius * P2IslandRadius)
                    return true;
            }
            return false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            var script = Module as M8sEncounterScript;

            for (var i = 0; i < _voidzoneCount; i++)
                sink.SubmitHazard(HazardSpec.Circle(_voidzones[i], 9f, world.NowSec, world.NowSec + 60f, id: OidWindVoidzone ^ unchecked((uint)(i + 1)), actionId: AidTwofoldTempestCircle));

            var activationSec = _activationSec;
            if (_tetherActive && activationSec > 0f && world.NowSec > activationSec + 3f)
                _tetherActive = false;

            if (activationSec <= world.NowSec)
                return;

            EncounterActor tt = default;
            var hasTetherActor = _tetherActive && world.TryFindActor(_tetherTargetId, out tt);
            if (hasTetherActor)
            {
                if (tt.EntityId == selfId)
                {
                    // Courier guidance: kite tether and drop Wind Voidzone on an empty walkable platform.
                    var rotOpt = Module.ActiveStrategy.GetOption("twofold.rotation", "cw");
                    var preferCw = !string.Equals(rotOpt, "ccw", StringComparison.OrdinalIgnoreCase) && Module.ActiveStrategy.PreferClockwise;
                    var curPlat = FindPlatformIndex(world.Player.PosXZ);
                    var startPlat = curPlat >= 0 ? curPlat : 0;
                    var step = preferCw ? 1 : 4;
                    var dropPlat = -1;
                    for (var k = 0; k < 5; k++)
                    {
                        var candidate = (startPlat + k * step) % 5;
                        if ((script is null || script.IsPlatformWalkable(candidate)) && !PlatformHasVoidzone(candidate))
                        {
                            dropPlat = candidate;
                            break;
                        }
                    }
                    if (dropPlat >= 0)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = PlatformCenters[dropPlat],
                            RadiusYalms = 3.5f,
                            TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                            Weight = 4.5f,
                            StartSec = world.NowSec,
                            EndSec = activationSec,
                            IsMandatory = true
                        });
                    }
                }
                else
                {
                    var slot = tt.PartySlot >= 0 ? tt.PartySlot : -1;
                    sink.SubmitHazard(HazardSpec.Circle(
                        tt.PosXZ, 6f, MathF.Max(world.NowSec, activationSec - 0.35f), activationSec,
                        HazardCertainty.AllyOwnedDynamic, tt.EntityId, AidTwofoldTempestCircle,
                        targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidTwofoldTempestCircle));
                }
            }

            if (activationSec <= world.NowSec + 10f)
            {
                var selfHasVuln = (uint)selfSlot < 8u && _vulnMask.Has(selfSlot);
                if (selfHasVuln)
                {
                    // Magic-Vuln players must avoid the platform beam.
                    var party = world.Party;
                    var bestDist = float.MaxValue;
                    var bestPos = Vector2.Zero;
                    var foundClosest = false;
                    for (var i = 0; i < party.Length; i++)
                    {
                        var p = party[i];
                        if (!p.IsAlive)
                            continue;
                        var d = Vector2.DistanceSquared(p.PosXZ, ArenaCenterXZ);
                        if (d < bestDist)
                        {
                            bestDist = d;
                            bestPos = p.PosXZ;
                            foundClosest = true;
                        }
                    }
                    var bestIdx = foundClosest ? FindPlatformIndex(bestPos) : -1;
                    if (bestIdx >= 0)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            ArenaCenterXZ, PlatformAnglesRad[bestIdx], 40f, 8f,
                            MathF.Max(world.NowSec, activationSec - 0.35f), activationSec,
                            certainty: HazardCertainty.DeterministicStatic, id: AidTwofoldTempestRect,
                            targetPartyMask: _vulnMask, actionId: AidTwofoldTempestRect));
                    }
                }
                else if (!hasTetherActor || tt.EntityId != selfId)
                {
                    // Non-vuln players: pass/intercept tether if current holder has vuln, else bait beam on inner edge.
                    var holderHasVuln = hasTetherActor && (uint)tt.PartySlot < 8u && _vulnMask.Has(tt.PartySlot);
                    var myRank = Module.ActiveStrategy.GetRoleRank(world.Player.PartyPosition);
                    var higherNonVulnCount = 0;
                    var party = world.Party;
                    for (var i = 0; i < party.Length; i++)
                    {
                        var p = party[i];
                        var pSlot = p.PartySlot >= 0 ? p.PartySlot : i;
                        if (!p.IsAlive || p.EntityId == selfId || (hasTetherActor && p.EntityId == tt.EntityId))
                            continue;
                        if ((uint)pSlot < 8u && _vulnMask.Has(pSlot))
                            continue;
                        var r = Module.ActiveStrategy.GetRoleRank(p.PartyPosition);
                        if (r < myRank || (r == myRank && p.EntityId < selfId))
                            higherNonVulnCount++;
                    }

                    if (holderHasVuln && higherNonVulnCount == 0)
                    {
                        var interceptPos = Vector2.Lerp(ArenaCenterXZ, tt.PosXZ, 0.5f);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = interceptPos,
                            RadiusYalms = 2.0f,
                            TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                            Weight = 4.5f,
                            StartSec = world.NowSec,
                            EndSec = activationSec,
                            IsMandatory = true
                        });
                    }
                    else if (higherNonVulnCount == (holderHasVuln ? 1 : 0))
                    {
                        var myPlat = FindPlatformIndex(world.Player.PosXZ);
                        if (myPlat < 0 || PlatformHasVoidzone(myPlat) || (script is not null && !script.IsPlatformWalkable(myPlat)))
                        {
                            for (var pIdx = 0; pIdx < 5; pIdx++)
                            {
                                if ((script is null || script.IsPlatformWalkable(pIdx)) && !PlatformHasVoidzone(pIdx))
                                {
                                    myPlat = pIdx;
                                    break;
                                }
                            }
                        }
                        if (myPlat >= 0)
                        {
                            var toCenter = ArenaCenterXZ - PlatformCenters[myPlat];
                            var innerEdge = toCenter.LengthSquared() > 0.01f
                                ? PlatformCenters[myPlat] + Vector2.Normalize(toCenter) * 5.5f
                                : PlatformCenters[myPlat];
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = innerEdge,
                                RadiusYalms = 2.0f,
                                TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                                Weight = 4.0f,
                                StartSec = world.NowSec,
                                EndSec = activationSec,
                                IsMandatory = false
                            });
                        }
                    }
                }
            }
        }
    }

    private sealed class ChampionsCircuitComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly HazardSpec[] _aoes = new HazardSpec[5];
        private int _count;
        private bool _clockwise;
        private int _numCasts;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _count = 0;
            _clockwise = false;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChampionsCircuitCW);
            sink.RegisterOwnedActionId(AidChampionsCircuitCCW);
            sink.RegisterOwnedActionId(AidChampionsCircuitRectFirst);
            sink.RegisterOwnedActionId(AidChampionsCircuitDonutFirst);
            sink.RegisterOwnedActionId(AidChampionsCircuitDonutSectorFirst1);
            sink.RegisterOwnedActionId(AidChampionsCircuitDonutSectorFirst2);
            sink.RegisterOwnedActionId(AidChampionsCircuitConeFirst);
            sink.RegisterOwnedActionId(AidChampionsCircuitRectRest);
            sink.RegisterOwnedActionId(AidChampionsCircuitDonutRest);
            sink.RegisterOwnedActionId(AidChampionsCircuitDonutSectorRest1);
            sink.RegisterOwnedActionId(AidChampionsCircuitDonutSectorRest2);
            sink.RegisterOwnedActionId(AidChampionsCircuitConeRest);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidChampionsCircuitCW)
            {
                _clockwise = true;
                return;
            }
            if (cast.ActionId == AidChampionsCircuitCCW)
            {
                _clockwise = false;
                return;
            }

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            var hazStart = MathF.Max(nowSec, end - 0.35f);

            if (cast.ActionId is AidChampionsCircuitRectRest or AidChampionsCircuitDonutRest
                or AidChampionsCircuitDonutSectorRest1 or AidChampionsCircuitDonutSectorRest2 or AidChampionsCircuitConeRest)
            {
                var targetShape = cast.ActionId switch
                {
                    AidChampionsCircuitRectRest => HazardShape.Rect,
                    AidChampionsCircuitDonutRest => HazardShape.Donut,
                    AidChampionsCircuitConeRest => HazardShape.Cone,
                    _ => HazardShape.DonutSector
                };
                var bestIdx = -1;
                var bestAngleDiff = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    if (_aoes[i].Shape != targetShape)
                        continue;
                    if (targetShape != HazardShape.DonutSector)
                    {
                        bestIdx = i;
                        break;
                    }
                    var diff = MathF.Abs(MechanicsMath.NormalizeSignedAngle(_aoes[i].FacingRad - cast.RotationRad));
                    if (diff < bestAngleDiff)
                    {
                        bestAngleDiff = diff;
                        bestIdx = i;
                    }
                }
                if (bestIdx >= 0)
                {
                    _aoes[bestIdx] = _aoes[bestIdx] with
                    {
                        Id = cast.ActionId,
                        ActionId = cast.ActionId,
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        StartSec = hazStart,
                        EndSec = end
                    };
                }
                return;
            }

            HazardSpec spec;
            switch (cast.ActionId)
            {
                case AidChampionsCircuitRectFirst:
                    spec = HazardSpec.Rect(origin, cast.RotationRad, 30f, 6f, hazStart, end, id: cast.ActionId, actionId: cast.ActionId);
                    break;
                case AidChampionsCircuitDonutFirst:
                    spec = HazardSpec.Donut(origin, 4f, 13f, hazStart, end, id: cast.ActionId, actionId: cast.ActionId);
                    break;
                case AidChampionsCircuitConeFirst:
                    spec = HazardSpec.Cone(origin, cast.RotationRad, 22f, 30f * DegToRad, hazStart, end, id: cast.ActionId, actionId: cast.ActionId);
                    break;
                case AidChampionsCircuitDonutSectorFirst1:
                case AidChampionsCircuitDonutSectorFirst2:
                    spec = new HazardSpec
                    {
                        Id = cast.ActionId,
                        ActionId = cast.ActionId,
                        Shape = HazardShape.DonutSector,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        Param1 = 28f,
                        Param2 = 16f,
                        Param3 = 30f * DegToRad,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = hazStart,
                        EndSec = end,
                        DangerWeight = 1f
                    };
                    break;
                default:
                    return;
            }

            if (_count < _aoes.Length)
                _aoes[_count++] = spec;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChampionsCircuitDonutFirst && cast.ActionId != AidChampionsCircuitDonutRest)
                return;

            _numCasts++;
            if (_numCasts >= 5)
            {
                _count = 0;
                _numCasts = 0;
                return;
            }

            var incr = (_clockwise ? -72f : 72f) * DegToRad;
            var (sin, cos) = MathF.SinCos(incr);
            var end = nowSec + 4.4f;
            var hazStart = MathF.Max(nowSec, end - 0.35f);

            for (var i = 0; i < _count; i++)
            {
                var a = _aoes[i];
                if (a.Shape == HazardShape.Donut)
                {
                    var d = a.OriginXZ - ArenaCenterXZ;
                    // FFXIV XZ uses (sin f, cos f), so adding +incr rotates via (d.X*cos + d.Y*sin, -d.X*sin + d.Y*cos).
                    var rotated = new Vector2(d.X * cos + d.Y * sin, -d.X * sin + d.Y * cos) + ArenaCenterXZ;
                    _aoes[i] = a with { OriginXZ = rotated, StartSec = hazStart, EndSec = end };
                }
                else
                {
                    _aoes[i] = a with { FacingRad = a.FacingRad + incr, StartSec = hazStart, EndSec = end };
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var incr = (_clockwise ? -72f : 72f) * DegToRad;
            var (sin, cos) = MathF.SinCos(incr);

            for (var i = 0; i < _count; i++)
            {
                var a = _aoes[i];
                if (world.NowSec > a.EndSec + 1f)
                {
                    _count = 0;
                    _numCasts = 0;
                    return;
                }
                sink.SubmitHazard(in a);

                if (_numCasts < 4)
                {
                    HazardSpec next;
                    if (a.Shape == HazardShape.Donut)
                    {
                        var d = a.OriginXZ - ArenaCenterXZ;
                        var rotated = new Vector2(d.X * cos + d.Y * sin, -d.X * sin + d.Y * cos) + ArenaCenterXZ;
                        next = a with { OriginXZ = rotated, StartSec = a.EndSec, EndSec = a.EndSec + 4.4f, Certainty = HazardCertainty.DeterministicStatic };
                    }
                    else
                    {
                        next = a with { FacingRad = a.FacingRad + incr, StartSec = a.EndSec, EndSec = a.EndSec + 4.4f, Certainty = HazardCertainty.DeterministicStatic };
                    }
                    sink.SubmitFutureHazard(in next);
                }
            }
        }
    }

    private sealed class TowersAndLamentComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly Vector2[] _p2Towers = new Vector2[4];
        private int _p2TowerCount;
        private float _p2TowerEndSec;

        private readonly Vector2[] _lastTowers = new Vector2[4];
        private readonly byte[] _lastSoakers = new byte[4];
        private int _lastTowerCount;
        private float _lastTowerEndSec;

        private struct LamentTether
        {
            public ulong SourceId;
            public ulong TargetId;
            public bool IsClose;
        }

        private readonly LamentTether[] _tethers = new LamentTether[8];
        private int _tetherCount;

        private bool _h8Active;
        private Vector2 _h8Pos;
        private Vector2 _h8LastOriginXZ;
        private float _h8EndSec;
        private int _h8Wave; // 1..5 following 8-1-1-2-8 (All8 -> MT -> ST -> MT+ST -> All8)

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _p2TowerCount = 0;
            _lastTowerCount = 0;
            _tetherCount = 0;
            Array.Clear(_tethers, 0, _tethers.Length);
            _h8Active = false;
            _h8Pos = default;
            _h8LastOriginXZ = default;
            _h8Wave = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidProwlingGaleP2);
            sink.RegisterOwnedActionId(AidProwlingGaleLast1);
            sink.RegisterOwnedActionId(AidProwlingGaleLast2);
            sink.RegisterOwnedActionId(AidProwlingGaleLast3);
            for (var aid = AidHowlingEightFirst1; aid <= AidHowlingEightFirst8; aid++)
                sink.RegisterOwnedActionId(aid);
            for (var aid = AidHowlingEightRest1; aid <= AidHowlingEightRest8; aid++)
                sink.RegisterOwnedActionId(aid);
            sink.RegisterOwnedTetherId(TetherGreenChains);
            sink.RegisterOwnedTetherId(TetherBlueChains);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherGreenChains && tether.TetherId != TetherBlueChains)
                return;
            if (source.EntityId == 0UL || tether.TargetEntityId == 0UL)
                return;

            var isClose = tether.TetherId == TetherGreenChains;
            for (var i = 0; i < _tetherCount; i++)
            {
                if ((_tethers[i].SourceId == source.EntityId && _tethers[i].TargetId == tether.TargetEntityId)
                    || (_tethers[i].SourceId == tether.TargetEntityId && _tethers[i].TargetId == source.EntityId))
                {
                    _tethers[i].IsClose = isClose;
                    return;
                }
            }

            if (_tetherCount < _tethers.Length)
            {
                _tethers[_tetherCount++] = new LamentTether
                {
                    SourceId = source.EntityId,
                    TargetId = tether.TargetEntityId,
                    IsClose = isClose
                };
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherGreenChains && tether.TetherId != TetherBlueChains)
                return;

            for (var i = _tetherCount - 1; i >= 0; i--)
            {
                var match = _tethers[i].SourceId == source.EntityId
                    && (tether.TargetEntityId == 0UL || _tethers[i].TargetId == tether.TargetEntityId);
                var reverseMatch = tether.TargetEntityId != 0UL
                    && _tethers[i].SourceId == tether.TargetEntityId
                    && _tethers[i].TargetId == source.EntityId;
                if (match || reverseMatch)
                {
                    _tethers[i] = _tethers[--_tetherCount];
                    _tethers[_tetherCount] = default;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;

            switch (cast.ActionId)
            {
                case AidProwlingGaleP2:
                    if (_p2TowerCount < _p2Towers.Length)
                    {
                        _p2Towers[_p2TowerCount++] = origin;
                        _p2TowerEndSec = end;
                    }
                    break;
                case AidProwlingGaleLast1:
                case AidProwlingGaleLast2:
                case AidProwlingGaleLast3:
                    if (_lastTowerCount < _lastTowers.Length)
                    {
                        _lastTowers[_lastTowerCount] = origin;
                        _lastSoakers[_lastTowerCount] = cast.ActionId switch
                        {
                            AidProwlingGaleLast1 => 1,
                            AidProwlingGaleLast2 => 2,
                            _ => 3
                        };
                        _lastTowerCount++;
                        _lastTowerEndSec = end;
                    }
                    break;
                case >= AidHowlingEightFirst1 and <= AidHowlingEightFirst8:
                case >= AidHowlingEightRest1 and <= AidHowlingEightRest8:
                {
                    var isWaveStartAction = cast.ActionId is AidHowlingEightFirst1 or AidHowlingEightRest1;
                    var isNewPlatform = _h8Wave == 0 || Vector2.DistanceSquared(origin, _h8LastOriginXZ) > 16f;
                    if (isWaveStartAction || isNewPlatform)
                        _h8Wave++;
                    _h8Active = true;
                    _h8Pos = origin;
                    _h8LastOriginXZ = origin;
                    _h8EndSec = end;
                    break;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            switch (cast.ActionId)
            {
                case AidProwlingGaleP2:
                    RemoveTowerByPosition(_p2Towers, ref _p2TowerCount, origin);
                    break;
                case AidProwlingGaleLast1:
                case AidProwlingGaleLast2:
                case AidProwlingGaleLast3:
                    RemoveLastTowerByPosition(origin);
                    break;
                case AidHowlingEightFirst8:
                case AidHowlingEightRest8:
                    _h8Active = false;
                    break;
            }
        }

        private bool TryGetPartner(ulong entityId, out ulong partnerId, out bool isClose)
        {
            if (entityId != 0UL)
            {
                for (var i = 0; i < _tetherCount; i++)
                {
                    ref readonly var t = ref _tethers[i];
                    if (t.SourceId == entityId)
                    {
                        partnerId = t.TargetId;
                        isClose = t.IsClose;
                        return true;
                    }
                    if (t.TargetId == entityId)
                    {
                        partnerId = t.SourceId;
                        isClose = t.IsClose;
                        return true;
                    }
                }
            }
            partnerId = 0UL;
            isClose = false;
            return false;
        }

        private static void RemoveTowerByPosition(Vector2[] towers, ref int count, Vector2 origin)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (Vector2.DistanceSquared(towers[i], origin) < 1f)
                {
                    towers[i] = towers[--count];
                    towers[count] = default;
                    return;
                }
            }
            count = 0;
        }

        private void RemoveLastTowerByPosition(Vector2 origin)
        {
            for (var i = _lastTowerCount - 1; i >= 0; i--)
            {
                if (Vector2.DistanceSquared(_lastTowers[i], origin) < 1f)
                {
                    var last = --_lastTowerCount;
                    _lastTowers[i] = _lastTowers[last];
                    _lastSoakers[i] = _lastSoakers[last];
                    _lastTowers[last] = default;
                    _lastSoakers[last] = 0;
                    return;
                }
            }
            _lastTowerCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (TryGetPartner(world.Player.EntityId, out var selfPartnerId, out var selfIsClose)
                && world.TryFindActor(selfPartnerId, out var selfPartner))
            {
                sink.SubmitCoupledBand(new CoupledBandSpec
                {
                    RuleId = selfIsClose ? TetherGreenChains : TetherBlueChains,
                    Kind = CoupledBandKind.PairDistanceBand,
                    PartnerEntityId = selfPartnerId,
                    AnchorXZ = selfPartner.PosXZ,
                    MinDistanceYalms = selfIsClose ? 0f : 25f,
                    MaxDistanceYalms = selfIsClose ? 10f : 0f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 10f,
                    Weight = 2.5f,
                    IsContinuous = true
                });
            }

            if (_p2TowerCount > 0)
            {
                if (world.NowSec > _p2TowerEndSec + 0.5f)
                    _p2TowerCount = 0;
                else
                {
                    var slots = default(SlotCandidateBuffer8);
                    for (var i = 0; i < _p2TowerCount; i++)
                    {
                        slots[i] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)i,
                            AnchorXZ = _p2Towers[i],
                            CoreRadiusYalms = 2f,
                            AllowedPositions = PartyPositionMask.All,
                            IsVitalSlot = true,
                            MinSoakers = 1,
                            MaxSoakers = 1
                        };
                    }
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidProwlingGaleP2,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)_p2TowerCount,
                        Slots = slots,
                        ResolveAtSec = _p2TowerEndSec,
                        AllowedPartyMask = PartyBitMask.All8,
                        IsSingleSoakerTowerSet = true
                    });
                }
            }

            if (_lastTowerCount > 0)
            {
                if (world.NowSec > _lastTowerEndSec + 0.5f)
                    _lastTowerCount = 0;
                else
                {
                    // Classify 1-man towers by CW angular offset from the 2-man tower (or North), supporting rotation/mirroring.
                    var refAngle = 0f;
                    for (var i = 0; i < _lastTowerCount; i++)
                    {
                        if (_lastSoakers[i] == 2)
                        {
                            var rd = _lastTowers[i] - ArenaCenterXZ;
                            refAngle = MathF.Atan2(rd.X, -rd.Y);
                            if (refAngle < 0f)
                                refAngle += MathF.PI * 2f;
                            break;
                        }
                    }

                    Span<int> singleIndices = stackalloc int[4];
                    Span<float> singleAngles = stackalloc float[4];
                    var singleCount = 0;
                    for (var i = 0; i < _lastTowerCount; i++)
                    {
                        if (_lastSoakers[i] != 1)
                            continue;
                        var td = _lastTowers[i] - ArenaCenterXZ;
                        var ang = MathF.Atan2(td.X, -td.Y);
                        if (ang < 0f)
                            ang += MathF.PI * 2f;
                        var rel = ang - refAngle;
                        if (rel < 0f)
                            rel += MathF.PI * 2f;
                        singleIndices[singleCount] = i;
                        singleAngles[singleCount] = rel;
                        singleCount++;
                    }
                    for (var i = 1; i < singleCount; i++)
                    {
                        var idxVal = singleIndices[i];
                        var angVal = singleAngles[i];
                        var j = i - 1;
                        while (j >= 0 && singleAngles[j] > angVal)
                        {
                            singleIndices[j + 1] = singleIndices[j];
                            singleAngles[j + 1] = singleAngles[j];
                            j--;
                        }
                        singleIndices[j + 1] = idxVal;
                        singleAngles[j + 1] = angVal;
                    }

                    Span<int> singleRankByTower = stackalloc int[4];
                    for (var i = 0; i < 4; i++)
                        singleRankByTower[i] = -1;
                    for (var r = 0; r < singleCount; r++)
                        singleRankByTower[singleIndices[r]] = r;

                    var lamentStrat = Module.ActiveStrategy.GetOption("lament.strat", "alice");
                    var cnRelative = string.Equals(lamentStrat, "cn_relative", StringComparison.OrdinalIgnoreCase);

                    var slots = default(SlotCandidateBuffer8);
                    for (var i = 0; i < _lastTowerCount; i++)
                    {
                        var forbidden = PartyBitMask.Empty;
                        var pos = _lastTowers[i];
                        var soakers = _lastSoakers[i];
                        var rank = singleRankByTower[i];
                        var party = world.Party;
                        for (var j = 0; j < party.Length; j++)
                        {
                            var p = party[j];
                            var slot = p.PartySlot >= 0 ? p.PartySlot : j;
                            if (slot < 0 || slot >= 8)
                                continue;
                            if (!TryGetPartner(p.EntityId, out var partnerId, out var isClose)
                                || !world.TryFindActor(partnerId, out var partner))
                            {
                                // When tethers are active, players without a resolved tether are forbidden from restricted towers.
                                if (_tetherCount > 0)
                                    forbidden = forbidden.With(slot);
                                continue;
                            }
                            var isTank = p.Role == JobRole.Tank;
                            var isHealer = p.Role == JobRole.Healer;
                            var partnerTank = partner.Role == JobRole.Tank;
                            var partnerHealer = partner.Role == JobRole.Healer;
                            var allowed = soakers switch
                            {
                                2 => (isTank || partnerTank) && isClose,
                                3 => isHealer || (partnerHealer && isClose),
                                1 => cnRelative
                                    ? (rank switch
                                    {
                                        0 => isTank && !isClose,
                                        1 => partnerTank && !isClose,
                                        _ => partnerHealer && !isClose
                                    })
                                    : (rank switch
                                    {
                                        0 => partnerTank && !isClose,
                                        1 => isTank && !isClose,
                                        _ => partnerHealer && !isClose
                                    }),
                                _ => true
                            };
                            if (!allowed)
                                forbidden = forbidden.With(slot);
                        }
                        slots[i] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)i,
                            AnchorXZ = pos,
                            CoreRadiusYalms = 2f,
                            ForbiddenPartyMask = forbidden,
                            IsVitalSlot = true,
                            MinSoakers = soakers,
                            MaxSoakers = soakers
                        };
                    }
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidProwlingGaleLast1,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)_lastTowerCount,
                        Slots = slots,
                        ResolveAtSec = _lastTowerEndSec,
                        AllowedPartyMask = PartyBitMask.All8
                    });
                }
            }

            if (_h8Active)
            {
                var h8EndSec = _h8EndSec;
                if (world.NowSec > h8EndSec + 1.5f)
                {
                    _h8Active = false;
                }
                else if (h8EndSec > world.NowSec)
                {
                    // Mainstream 8-1-1-2-8 rotation: Wave 1 = All8, Wave 2 = MT (or ST), Wave 3 = ST (or MT), Wave 4 = MT+ST, Wave 5 = All8.
                    var h8Order = Module.ActiveStrategy.GetOption("howling_eight.order", "81128");
                    var stFirst = string.Equals(h8Order, "81128_st_first", StringComparison.OrdinalIgnoreCase);
                    var allEight = string.Equals(h8Order, "all8", StringComparison.OrdinalIgnoreCase);

                    var shouldSoak = true;
                    if (!allEight)
                    {
                        if (_h8Wave == 2)
                            shouldSoak = IsAssignedTank(in world, wantMt: !stFirst);
                        else if (_h8Wave == 3)
                            shouldSoak = IsAssignedTank(in world, wantMt: stFirst);
                        else if (_h8Wave == 4)
                            shouldSoak = world.Player.Role == JobRole.Tank;
                    }

                    if (shouldSoak)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = _h8Pos,
                            RadiusYalms = 7.5f,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = world.NowSec,
                            EndSec = h8EndSec,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            _h8Pos, 8f, MathF.Max(world.NowSec, h8EndSec - 0.35f), h8EndSec,
                            HazardCertainty.DeterministicStatic, 0UL, AidHowlingEightFirst1,
                            dangerWeight: 3f, actionId: AidHowlingEightFirst1));

                        // Proactive platform-rotation guidance for non-soakers before Mooncleaver destroys the platform.
                        var h8Plat = FindPlatformIndex(_h8Pos);
                        if (h8Plat >= 0 && Module is M8sEncounterScript script)
                        {
                            var nextPlat = script.FindNextWalkablePlatform(h8Plat, Module.ActiveStrategy.PreferClockwise);
                            if (nextPlat != h8Plat)
                            {
                                sink.SubmitGoal(new GoalHintSpec
                                {
                                    Kind = GoalHintKind.PointAnchor,
                                    TargetXZ = PlatformCenters[nextPlat],
                                    RadiusYalms = 5.5f,
                                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                                    Weight = 3.5f,
                                    StartSec = world.NowSec,
                                    EndSec = h8EndSec,
                                    IsMandatory = false
                                });
                            }
                        }
                    }

                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Raidwide,
                        ActionOrStatusId = AidHowlingEightFirst1,
                        TriggerAtSec = h8EndSec,
                        Severity = 4,
                        HintCode = "howling_eight",
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }
        }

        private static bool IsAssignedTank(in EncounterWorldView world, bool wantMt)
        {
            if (world.Player.Role != JobRole.Tank)
                return false;
            if (world.Player.PartyPosition == PartyPosition.MT)
                return wantMt;
            if (world.Player.PartyPosition == PartyPosition.ST)
                return !wantMt;

            // Fallback by party order when PartyPosition is unassigned.
            var tankOrdinal = 0;
            var party = world.Party;
            for (var i = 0; i < party.Length; i++)
            {
                if (!party[i].IsAlive || party[i].Role != JobRole.Tank)
                    continue;
                if (party[i].EntityId == world.Player.EntityId)
                    return wantMt ? tankOrdinal == 0 : tankOrdinal == 1;
                tankOrdinal++;
            }
            return wantMt;
        }
    }
}
