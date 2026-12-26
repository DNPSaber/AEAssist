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

    internal static int FindPlatformIndex(Vector2 pos)
    {
        for (var i = 0; i < 5; i++)
        {
            if (Vector2.DistanceSquared(pos, PlatformCenters[i]) <= P2IslandRadius * P2IslandRadius)
                return i;
        }
        return -1;
    }

    internal static bool IsInP2(in EncounterWorldView world)
    {
        if (world.Arena.HalfWidthOrRadius > 15f)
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
            if (!_inP2 && cast.ActionId is AidHerosBlow1 or AidHerosBlow2 or AidFangedMaw or AidFangedPerimeter
                or AidGleamingBarrage or AidChampionsCircuitCW or AidChampionsCircuitCCW
                or AidQuakeIII or AidUltraviolentRay or 42081u)
            {
                ActivateP2Fallback();
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_inP2 && IsInP2(in world))
                ActivateP2Fallback();
        }

        private void ActivateP2Fallback()
        {
            _inP2 = true;
            _platformMask = 0x1Fu;
            _teleporterMask = 0x3FFu;
            if (Module is M8sEncounterScript p2Script)
            {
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
                    if (_platformMask == 0x1Fu)
                    {
                        _inP2 = true;
                        if (Module is M8sEncounterScript p2Script)
                        {
                            var p2Bounds = ArenaBoundsSpec.Circle(ArenaCenterXZ, P2OuterRadius);
                            p2Script.SetArenaModifierSynced(ModIdP2Outer, ModPrioP2Outer, ArenaModifierOp.ReplaceOuter, in p2Bounds);
                        }
                    }
                }
                else if (state == 0x00080004u)
                {
                    _platformMask &= ~(1u << i);
                    if (_platformMask == 0u)
                    {
                        _inP2 = false;
                        if (Module is M8sEncounterScript clearP2Script)
                            clearP2Script.ClearArenaModifierSynced(ModIdP2Outer);
                    }
                }
                return;
            }

            if (idx >= 0x02 && idx <= 0x0B)
            {
                var t = idx - 0x02;
                if (state == 0x00020001u || state == 0x00200010u)
                    _teleporterMask |= 1u << t;
                else if (state == 0x00080004u)
                    _teleporterMask &= ~(1u << t);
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
                for (var pair = 0; pair < 5; pair++)
                {
                    var a = pair * 2;
                    var b = a + 1;
                    if ((_teleporterMask & (1u << a)) != 0u && (_teleporterMask & (1u << b)) != 0u)
                    {
                        var fromIsland = (byte)(FindPlatformIndex(TeleporterPositions[a]) is var fi && fi >= 0 ? fi : HazardStateCondition.AnyIsland);
                        var toIsland = (byte)(FindPlatformIndex(TeleporterPositions[b]) is var ti && ti >= 0 ? ti : HazardStateCondition.AnyIsland);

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

                if (world.PlayerSlot >= 0 && _immobileSuitMask.Has(world.PlayerSlot))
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
                if (world.NowSec > _gdEndSec + 0.5f)
                {
                    _greatDivideActive = false;
                }
                else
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
                        sink.SubmitHazard(HazardSpec.Rect(_gdOrigin, _gdFacing, 60f, 3f, _gdStartSec, _gdEndSec, certainty: HazardCertainty.AllyOwnedDynamic, id: AidGreatDivide, targetPartyMask: nonTanks, actionId: AidGreatDivide));
                    }
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        TargetEntityId = _gdTargetId,
                        ActionOrStatusId = AidGreatDivide,
                        TriggerAtSec = _gdEndSec,
                        Severity = 4,
                        HintCode = "great_divide_tb",
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }

            if (_moon1Active)
            {
                if (world.NowSec <= _moon1EndSec + 0.5f)
                    sink.SubmitHazard(HazardSpec.Circle(_moon1Pos, 8f, world.NowSec, _moon1EndSec, id: AidMooncleaver1, actionId: AidMooncleaver1));
                else
                    _moon1Active = false;
            }

            if (_moon2Active)
            {
                if (world.NowSec <= _moon2EndSec + 0.5f)
                    sink.SubmitHazard(HazardSpec.Circle(_moon2Pos, 8f, world.NowSec, _moon2EndSec, id: AidMooncleaver2, actionId: AidMooncleaver2));
                else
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

            switch (cast.ActionId)
            {
                case AidStonefangCircle:
                    AddAoe(HazardSpec.Circle(origin, 9f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId));
                    _isStoneBait = true;
                    _baitEndSec = end + 0.1f;
                    break;
                case AidWindfangDonut:
                    AddAoe(HazardSpec.Donut(origin, 8f, 20f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId));
                    _isWindBait = true;
                    _baitEndSec = end + 0.1f;
                    break;
                case AidStonefangCross1:
                case AidStonefangCross2:
                case AidWindfangCross1:
                case AidWindfangCross2:
                    AddAoe(HazardSpec.Cross(origin, cast.RotationRad, 15f, 3f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId));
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
                var stackSlots = default(SlotCandidateBuffer8);
                var stackCount = 0;
                GoalHintSpec singleStackGoal = default;
                for (var i = 0; i < party.Length; i++)
                {
                    var p = party[i];
                    if (!p.IsAlive)
                        continue;
                    var isSupport = p.Role == JobRole.Tank || p.Role == JobRole.Healer;
                    if (_isWindBait && !isSupport)
                        continue;
                    var d = p.PosXZ - origin;
                    if (d.LengthSquared() < 0.01f)
                        continue;
                    var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                    if (_isStoneBait)
                    {
                        sink.SubmitHazard(HazardSpec.Cone(
                            origin,
                            MechanicsMath.FacingFromDirection(d),
                            40f,
                            15f * DegToRad,
                            world.NowSec,
                            _baitEndSec,
                            HazardCertainty.DeterministicStatic,
                            p.EntityId,
                            AidStonefangBait,
                            targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidStonefangBait));
                    }
                    else
                    {
                        singleStackGoal = new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = p.PosXZ,
                            RadiusYalms = 4.5f,
                            TargetEntityId = p.EntityId,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 1.5f,
                            StartSec = world.NowSec,
                            EndSec = _baitEndSec
                        };
                        if (stackCount < 8)
                        {
                            stackSlots[stackCount] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)stackCount,
                                AnchorXZ = p.PosXZ,
                                CoreRadiusYalms = 4.5f,
                                AllowedPositions = PartyPositionMask.All,
                                IsVitalSlot = false
                            };
                            stackCount++;
                        }
                    }
                }
                if (stackCount == 1)
                    sink.SubmitGoal(in singleStackGoal);
                else if (stackCount >= 2)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidStonefangBait,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)stackCount,
                        Slots = stackSlots,
                        ResolveAtSec = _baitEndSec,
                        AllowedPartyMask = PartyBitMask.All8
                    });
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

            switch (cast.ActionId)
            {
                case AidWolvesReignCircle1:
                case AidWolvesReignCircle2:
                case AidWolvesReignCircle3:
                    if (_circleCount < _circles.Length)
                        _circles[_circleCount++] = HazardSpec.Circle(origin, 6f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    break;
                case AidEminentReign:
                case AidRevolutionaryReign:
                    if (_circleCount < _circles.Length)
                        _circles[_circleCount++] = HazardSpec.Circle(origin, 6f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    _rect = HazardSpec.Rect(
                        caster.PosXZ - 4f * MechanicsMath.DirectionFromFacing(cast.RotationRad),
                        cast.RotationRad,
                        28f,
                        5f,
                        nowSec,
                        end + 2.4f,
                        certainty: HazardCertainty.DeterministicStatic,
                        ownerEntityId: caster.EntityId,
                        id: AidWolvesReignRect1, actionId: AidWolvesReignRect1);
                    _hasRect = true;
                    break;
                case AidWolvesReignRect1:
                case AidWolvesReignRect2:
                    _rect = HazardSpec.Rect(origin, cast.RotationRad, 28f, 5f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    _hasRect = true;
                    break;
                case AidWolvesReignTeleport1:
                    _teleOrigin = origin;
                    _teleEndSec = end + 3.6f;
                    _teleIsCone = true;
                    _teleOriginNeedsBossSync = !cast.HasLocation;
                    _teleStartBossPos = caster.PosXZ;
                    _teleAoe = HazardSpec.Cone(origin, MechanicsMath.FacingFromDirection(ArenaCenterXZ - origin), 40f, 60f * DegToRad, nowSec, _teleEndSec, HazardCertainty.DeterministicStatic, id: AidWolvesReignCone, actionId: AidWolvesReignCone);
                    _hasTeleAoe = true;
                    break;
                case AidWolvesReignTeleport2:
                    _teleOrigin = origin;
                    _teleEndSec = end + 3.6f;
                    _teleIsCone = false;
                    _teleOriginNeedsBossSync = !cast.HasLocation;
                    _teleStartBossPos = caster.PosXZ;
                    _teleAoe = HazardSpec.Circle(origin, 14f, nowSec, _teleEndSec, HazardCertainty.DeterministicStatic, id: AidWolvesReignCircleBig, actionId: AidWolvesReignCircleBig);
                    _hasTeleAoe = true;
                    break;
                case AidWolvesReignCone:
                    _teleOrigin = origin;
                    _teleOriginNeedsBossSync = false;
                    _teleAoe = HazardSpec.Cone(origin, cast.RotationRad, 40f, 60f * DegToRad, nowSec, end, id: cast.ActionId, actionId: cast.ActionId);
                    _hasTeleAoe = true;
                    _teleEndSec = end;
                    break;
                case AidWolvesReignCircleBig:
                    _teleOrigin = origin;
                    _teleOriginNeedsBossSync = false;
                    _teleAoe = HazardSpec.Circle(origin, 14f, nowSec, end, id: cast.ActionId, actionId: cast.ActionId);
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
            if (_hasTeleAoe && _teleOriginNeedsBossSync && world.HasPrimaryBoss)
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

                sink.SubmitHazard(in _teleAoe);
                var party = world.Party;
                for (var i = 0; i < party.Length; i++)
                {
                    var p = party[i];
                    if (!p.IsAlive || p.Role != JobRole.Tank)
                        continue;
                    var d = p.PosXZ - _teleOrigin;
                    if (d.LengthSquared() < 0.01f)
                        continue;
                    var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                    sink.SubmitHazard(HazardSpec.Cone(
                        _teleOrigin,
                        MechanicsMath.FacingFromDirection(d),
                        40f,
                        30f * DegToRad,
                        world.NowSec,
                        _teleEndSec,
                        HazardCertainty.DeterministicStatic,
                        p.EntityId,
                        AidReignsEnd,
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

                var slots = default(SlotCandidateBuffer8);
                var slotCount = 0;
                GoalHintSpec singleGoal = default;
                for (var i = 0; i < party.Length; i++)
                {
                    var p = party[i];
                    if (!p.IsAlive || p.Role != JobRole.Healer)
                        continue;
                    singleGoal = new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = p.PosXZ,
                        RadiusYalms = 4.5f,
                        TargetEntityId = p.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 1.5f,
                        StartSec = world.NowSec,
                        EndSec = _teleEndSec
                    };
                    if (slotCount < 8)
                    {
                        slots[slotCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)slotCount,
                            AnchorXZ = p.PosXZ,
                            CoreRadiusYalms = 4.5f,
                            AllowedPositions = PartyPositionMask.All,
                            IsVitalSlot = false
                        };
                        slotCount++;
                    }
                }
                if (slotCount == 1)
                {
                    sink.SubmitGoal(in singleGoal);
                }
                else if (slotCount >= 2)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidReignsEnd,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)slotCount,
                        Slots = slots,
                        ResolveAtSec = _teleEndSec,
                        AllowedPartyMask = PartyBitMask.All8
                    });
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
                        _breaths[_breathCount++] = HazardSpec.Rect(origin, cast.RotationRad, 40f, 4f, nowSec, end, ownerEntityId: caster.EntityId, id: AidBreathOfDecay, actionId: AidBreathOfDecay);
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
                    _towerCount = 0;
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var tid = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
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
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (source.DataId != OidWolfOfWind1)
                return;
            if (tether.TetherId != TetherWindsOfDecayBad && tether.TetherId != TetherWindsOfDecayGood)
                return;

            if (_tetherCount < _tetherSources.Length)
            {
                _tetherSources[_tetherCount] = source.EntityId;
                _tetherTargets[_tetherCount] = tether.TargetEntityId;
                _tetherCount++;
                _tetherEndSec = nowSec + 7.1f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGust)
                _gustCount = 0;
            else if (cast.ActionId == AidWindsOfDecay)
            {
                _tetherCount = 0;
                _tetheredMask = PartyBitMask.Empty;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_tremorsActive && world.TryFindActor(_tremorsTargetId, out var tt))
                _tremorsPos = tt.PosXZ;

            if (_tetherCount > 0)
            {
                var mask = PartyBitMask.Empty;
                for (var i = 0; i < _tetherCount; i++)
                {
                    if (world.TryFindPartySlot(_tetherTargets[i], out var s))
                        mask = mask.With(s);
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

            if (_gustCount > 0)
            {
                if (world.NowSec > _gustEndSec + 0.5f)
                {
                    _gustCount = 0;
                }
                else
                {
                    for (var i = 0; i < _gustCount; i++)
                    {
                        if (world.TryFindActor(_gustTargets[i], out var t))
                        {
                            var slot = t.PartySlot >= 0 ? t.PartySlot : -1;
                            sink.SubmitHazard(HazardSpec.Circle(t.PosXZ, 5f, world.NowSec, _gustEndSec, HazardCertainty.AllyOwnedDynamic, t.EntityId, AidGust, targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidGust));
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
                    var slots = default(SlotCandidateBuffer8);
                    for (var i = 0; i < _towerCount; i++)
                    {
                        slots[i] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)i,
                            AnchorXZ = _towers[i],
                            CoreRadiusYalms = 2f,
                            ForbiddenPartyMask = _tetheredMask,
                            IsVitalSlot = true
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
                        AllowedPartyMask = PartyBitMask.All8 & ~_tetheredMask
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
                    for (var i = 0; i < _tetherCount; i++)
                    {
                        if (!world.TryFindActor(_tetherSources[i], out var src) || !world.TryFindActor(_tetherTargets[i], out var tgt))
                            continue;
                        if (tgt.EntityId == world.Player.EntityId)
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
                                Weight = 2f
                            });
                        }
                        var d = tgt.PosXZ - src.PosXZ;
                        if (d.LengthSquared() > 0.01f)
                        {
                            var slot = tgt.PartySlot >= 0 ? tgt.PartySlot : -1;
                            sink.SubmitHazard(HazardSpec.Cone(src.PosXZ, MechanicsMath.FacingFromDirection(d), 40f, 15f * DegToRad, world.NowSec, _tetherEndSec, HazardCertainty.DeterministicStatic, tgt.EntityId, AidWindsOfDecay, targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidWindsOfDecay));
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
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = _tremorsPos,
                        RadiusYalms = 5.5f,
                        TargetEntityId = _tremorsTargetId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 2.5f,
                        StartSec = world.NowSec,
                        EndSec = _tremorsEndSec
                    });
                }
            }
        }
    }

    private sealed class TerrestrialTitansComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly HazardSpec[] _circles = new HazardSpec[4];
        private int _circleCount;
        private readonly HazardSpec[] _towers = new HazardSpec[4];
        private int _towerCount;
        private readonly HazardSpec[] _crosses = new HazardSpec[4];
        private int _crossCount;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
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
            if (timelineId == 0x11D1 && actor.DataId == OidGleamingFang1 && _crossCount < _crosses.Length)
                _crosses[_crossCount++] = HazardSpec.Cross(actor.PosXZ, actor.FacingRad, 21f, 3.5f, nowSec, nowSec + 6f, HazardCertainty.DeterministicStatic, actor.EntityId, AidFangedCrossing, actionId: AidFangedCrossing);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;

            switch (cast.ActionId)
            {
                case AidTerrestrialTitans:
                    if (_circleCount < _circles.Length)
                        _circles[_circleCount++] = HazardSpec.Circle(origin, 5f, nowSec, end, ownerEntityId: caster.EntityId, id: AidTerrestrialTitans, actionId: AidTerrestrialTitans);
                    if (_towerCount + 2 <= _towers.Length)
                    {
                        _towers[_towerCount++] = HazardSpec.Rect(origin, cast.RotationRad, 30f, 5f, end, end + 14.7f, certainty: HazardCertainty.DeterministicStatic, id: AidTowerfall, actionId: AidTowerfall);
                        _towers[_towerCount++] = HazardSpec.Rect(origin, cast.RotationRad + MathF.PI, 30f, 5f, end, end + 14.7f, certainty: HazardCertainty.DeterministicStatic, id: AidTowerfall, actionId: AidTowerfall);
                    }
                    break;
                case AidTowerfall:
                    if (_towerCount == 4 && _towers[0].Certainty == HazardCertainty.DeterministicStatic)
                        _towerCount = 0;
                    if (_towerCount < _towers.Length)
                        _towers[_towerCount++] = HazardSpec.Rect(origin, cast.RotationRad, 30f, 5f, nowSec, end, ownerEntityId: caster.EntityId, id: AidTowerfall, actionId: AidTowerfall);
                    break;
                case AidFangedCrossing:
                    _crossCount = 0;
                    if (_crossCount < _crosses.Length)
                        _crosses[_crossCount++] = HazardSpec.Cross(origin, cast.RotationRad, 21f, 3.5f, nowSec, end, ownerEntityId: caster.EntityId, id: AidFangedCrossing, actionId: AidFangedCrossing);
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTerrestrialTitans)
                _circleCount = 0;
            else if (cast.ActionId == AidTowerfall)
                _towerCount = 0;
            else if (cast.ActionId == AidFangedCrossing)
                _crossCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            EmitArray(world, sink, _circles, ref _circleCount);
            EmitArray(world, sink, _towers, ref _towerCount);
            EmitArray(world, sink, _crosses, ref _crossCount);
        }

        private static void EmitArray(in EncounterWorldView world, IMechanicSink sink, HazardSpec[] arr, ref int count)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (world.NowSec > arr[i].EndSec + 0.5f)
                {
                    arr[i] = arr[--count];
                    continue;
                }
                if (arr[i].Certainty == HazardCertainty.DeterministicStatic && arr[i].StartSec > world.NowSec + 1f)
                    sink.SubmitFutureHazard(in arr[i]);
                else
                    sink.SubmitHazard(in arr[i]);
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
        private bool _stalkingActive;
        private ulong _stalkingTargetId;
        private Vector2 _stalkingSourcePos;
        private Vector2 _stalkingTargetPos;
        private float _stalkingEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _windpack = PartyBitMask.Empty;
            _stonepack = PartyBitMask.Empty;
            _vuln = PartyBitMask.Empty;
            Array.Clear(_endExpireSec, 0, 8);
            Array.Clear(_endIsWind, 0, 8);
            _stalkingActive = false;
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
            if (tether.TetherId == TetherWindtether && source.PartySlot >= 0)
                _windpack = _windpack.With(source.PartySlot);
            else if (tether.TetherId == TetherStonetether && source.PartySlot >= 0)
                _stonepack = _stonepack.With(source.PartySlot);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconStalkingStoneWind || (_windpack.IsEmpty && _stonepack.IsEmpty))
                return;

            _stalkingActive = true;
            _stalkingTargetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _stalkingTargetPos = actor.PosXZ;
            _stalkingEndSec = nowSec + 5.2f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidStalkingWind || cast.ActionId == AidStalkingStone || cast.ActionId == AidAlphaWind || cast.ActionId == AidAlphaStone)
                _stalkingActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_stonepack.IsEmpty && world.PlayerSlot >= 0)
            {
                var selfWind = _windpack.Has(world.PlayerSlot);
                var selfStone = _stonepack.Has(world.PlayerSlot);
                if (selfWind || selfStone)
                {
                    var wantedOid = selfWind ? OidWolfOfStone2 : OidWolfOfWind2;
                    var forbidOid = selfWind ? OidWolfOfWind2 : OidWolfOfStone2;
                    var actors = world.Actors;
                    for (var i = 0; i < actors.Length; i++)
                    {
                        var a = actors[i];
                        if (a.DataId == wantedOid && a.IsAlive)
                            sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = a.EntityId, DataId = a.DataId, Kind = PriorityTargetKind.FocusAdd, Priority = 100, ReasonCode = "pack_target" });
                        else if (a.DataId == forbidOid && a.IsAlive)
                            sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = a.EntityId, DataId = a.DataId, Kind = PriorityTargetKind.Forbidden, Priority = 100, ReasonCode = "pack_forbidden" });
                    }
                }
            }

            if (world.PlayerSlot >= 0 && world.PlayerSlot < 8)
            {
                var exp = _endExpireSec[world.PlayerSlot];
                if (exp > world.NowSec && exp - world.NowSec < 9f && !_vuln.Has(world.PlayerSlot))
                {
                    var orbOid = _endIsWind[world.PlayerSlot] ? OidFontOfWindAether : OidFontOfEarthAether;
                    var actors = world.Actors;
                    for (var i = 0; i < actors.Length; i++)
                    {
                        if (actors[i].DataId == orbOid)
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = actors[i].PosXZ,
                                RadiusYalms = 1.5f,
                                TargetEntityId = actors[i].EntityId,
                                TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                                Weight = 3f,
                                StartSec = world.NowSec,
                                EndSec = exp
                            });
                            break;
                        }
                    }
                }
            }

            if (_stalkingActive)
            {
                if (world.NowSec > _stalkingEndSec + 0.5f)
                {
                    _stalkingActive = false;
                }
                else if (world.TryFindActor(_stalkingTargetId, out var t))
                {
                    _stalkingTargetPos = t.PosXZ;
                    var useEarth = t.PartySlot >= 0 && _windpack.Has(t.PartySlot);
                    var wolfOid = useEarth ? OidWolfOfStone2 : OidWolfOfWind2;
                    var actors = world.Actors;
                    for (var i = 0; i < actors.Length; i++)
                    {
                        if (actors[i].DataId == wolfOid)
                        {
                            _stalkingSourcePos = actors[i].PosXZ;
                            break;
                        }
                    }
                    var d = _stalkingTargetPos - _stalkingSourcePos;
                    if (d.LengthSquared() > 0.01f)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(_stalkingSourcePos, MechanicsMath.FacingFromDirection(d), 40f, 3f, world.NowSec, _stalkingEndSec, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: t.EntityId, id: useEarth ? AidStalkingStone : AidStalkingWind, actionId: useEarth ? AidStalkingStone : AidStalkingWind));
                    }

                    var party = world.Party;
                    for (var i = 0; i < party.Length; i++)
                    {
                        var p = party[i];
                        if (!p.IsAlive || p.Role != JobRole.Tank)
                            continue;
                        var pEarth = p.PartySlot >= 0 && _windpack.Has(p.PartySlot);
                        var tWolfOid = pEarth ? OidWolfOfStone2 : OidWolfOfWind2;
                        Vector2 wPos = _stalkingSourcePos;
                        for (var j = 0; j < actors.Length; j++)
                        {
                            if (actors[j].DataId == tWolfOid)
                            {
                                wPos = actors[j].PosXZ;
                                break;
                            }
                        }
                        var td = p.PosXZ - wPos;
                        if (td.LengthSquared() > 0.01f)
                        {
                            var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                            sink.SubmitHazard(HazardSpec.Cone(wPos, MechanicsMath.FacingFromDirection(td), 40f, 45f * DegToRad, world.NowSec, _stalkingEndSec, HazardCertainty.DeterministicStatic, p.EntityId, pEarth ? AidAlphaStone : AidAlphaWind, targetPartyMask: PartyBitMask.All8.Without(slot), actionId: pEarth ? AidAlphaStone : AidAlphaWind));
                        }
                    }
                }
            }
        }
    }

    private sealed class TerrestrialRageAndMoonbeamsComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly ulong[] _spreads = new ulong[4];
        private int _spreadCount;
        private bool _stackActive;
        private ulong _stackTargetId;
        private float _ssEndSec;

        private readonly HazardSpec[] _lines = new HazardSpec[12];
        private int _lineCount;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _spreadCount = 0;
            _stackActive = false;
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
                AddLine(HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 40f, 3f, nowSec, nowSec + 6f, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidFangedCharge, actionId: AidFangedCharge));
                AddLine(HazardSpec.Rect(actor.PosXZ, actor.FacingRad + MathF.PI, 40f, 3f, nowSec, nowSec + 6f, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidFangedCharge, actionId: AidFangedCharge));
            }
            else if (timelineId == 0x11D1 && actor.DataId == OidHowlingBladeShadow)
            {
                AddLine(HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 40f, 4f, nowSec, nowSec + 3.1f, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidShadowchase, actionId: AidShadowchase));
            }
            else if (timelineId == 0x11D2 && actor.DataId == OidWolfOfWind4)
            {
                AddLine(HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 40f, 4f, nowSec, nowSec + 5.6f, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidRoaringWind, actionId: AidRoaringWind));
            }
            else if (timelineId == 0x11D2 && actor.DataId == OidWolfOfStone3)
            {
                AddLine(HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 40f, 3f, nowSec, nowSec + 5.6f, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidWealOfStone1, actionId: AidWealOfStone1));
            }
        }

        public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
        {
            if (actor.DataId != OidMoonlitShadow || (newState != 6 && newState != 7))
                return;
            var sign = newState == 7 ? 1f : -1f;
            var offset = sign * 10f * MechanicsMath.DirectionFromFacing(actor.FacingRad + MathF.PI * 0.5f);
            AddLine(HazardSpec.Rect(actor.PosXZ + offset, actor.FacingRad, 40f, 10f, nowSec, nowSec + 11.1f, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: actor.EntityId, id: AidMoonbeamsBite1, actionId: AidMoonbeamsBite1));
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var tid = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (iconId == IconSuspendedStone)
            {
                if (_spreadCount < _spreads.Length)
                    _spreads[_spreadCount++] = tid;
                _ssEndSec = nowSec + 5.1f;
            }
            else if (iconId == IconHeavensearth && Module.CurrentBounds.HalfWidthOrRadius <= 15f)
            {
                _stackActive = true;
                _stackTargetId = tid;
                _ssEndSec = nowSec + 5.1f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            switch (cast.ActionId)
            {
                case AidFangedCharge:
                    ReplaceLine(caster.EntityId, AidFangedCharge, HazardSpec.Rect(origin, cast.RotationRad, 40f, 3f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId));
                    break;
                case AidShadowchase:
                    ReplaceLine(caster.EntityId, AidShadowchase, HazardSpec.Rect(origin, cast.RotationRad, 40f, 4f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId));
                    break;
                case AidRoaringWind:
                    ReplaceLine(caster.EntityId, AidRoaringWind, HazardSpec.Rect(origin, cast.RotationRad, 40f, 4f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId));
                    break;
                case AidWealOfStone1:
                case AidWealOfStone2:
                    ReplaceLine(caster.EntityId, AidWealOfStone1, HazardSpec.Rect(origin, cast.RotationRad, 40f, 3f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId));
                    break;
                case AidMoonbeamsBite1:
                case AidMoonbeamsBite2:
                {
                    var sign = cast.ActionId == AidMoonbeamsBite2 ? 1f : -1f;
                    var offset = sign * 10f * MechanicsMath.DirectionFromFacing(cast.RotationRad + MathF.PI * 0.5f);
                    ReplaceLine(caster.EntityId, AidMoonbeamsBite1, HazardSpec.Rect(origin + offset, cast.RotationRad, 40f, 10f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId));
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
                        if (_lines[i].OwnerEntityId == caster.EntityId)
                            _lines[i] = _lines[--_lineCount];
                    }
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSuspendedStone)
                _spreadCount = 0;
            else if (cast.ActionId == AidHeavensearth)
                _stackActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = _lineCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].EndSec + 0.5f)
                {
                    _lines[i] = _lines[--_lineCount];
                    continue;
                }
                sink.SubmitHazard(in _lines[i]);
            }

            if ((_spreadCount > 0 || _stackActive) && world.NowSec > _ssEndSec + 0.5f)
            {
                _spreadCount = 0;
                _stackActive = false;
                return;
            }

            for (var i = 0; i < _spreadCount; i++)
            {
                if (world.TryFindActor(_spreads[i], out var s))
                {
                    var slot = s.PartySlot >= 0 ? s.PartySlot : -1;
                    sink.SubmitHazard(HazardSpec.Circle(s.PosXZ, 6f, world.NowSec, _ssEndSec, HazardCertainty.AllyOwnedDynamic, s.EntityId, AidSuspendedStone, targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidSuspendedStone));
                }
            }

            if (_stackActive && world.TryFindActor(_stackTargetId, out var st))
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = st.PosXZ,
                    RadiusYalms = 5.5f,
                    TargetEntityId = st.EntityId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 2.5f,
                    StartSec = world.NowSec,
                    EndSec = _ssEndSec
                });
            }
        }

        private void AddLine(in HazardSpec spec)
        {
            if (_lineCount < _lines.Length)
                _lines[_lineCount++] = spec;
        }

        private void ReplaceLine(ulong ownerId, uint matchId, in HazardSpec spec)
        {
            for (var i = _lineCount - 1; i >= 0; i--)
            {
                if (_lines[i].OwnerEntityId == ownerId || (_lines[i].Id == matchId && _lines[i].Certainty == HazardCertainty.DeterministicStatic))
                {
                    _lines[i] = spec;
                    return;
                }
            }
            AddLine(in spec);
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
        private ulong _geoTankId;
        private ulong _aeroHealerId;
        private float _purgeEndSec;
        private PartyBitMask _boundMask;
        private bool _harvestActive;
        private HazardSpec _harvestHazard;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _quakeCount = 0;
            _uvCount = 0;
            _beamCount = 0;
            _twinbiteActive = false;
            _heroBlowCount = 0;
            _purgeActive = false;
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
            var tid = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (iconId == IconHeavensearth && Module.CurrentBounds.HalfWidthOrRadius > 15f)
            {
                if (_quakeCount < _quakeTargets.Length)
                    _quakeTargets[_quakeCount++] = tid;
                _quakeEndSec = nowSec + 5.1f;
            }
            else if (iconId == IconUltraviolentRay)
            {
                if (_uvCount < _uvTargets.Length)
                    _uvTargets[_uvCount++] = tid;
                _uvEndSec = nowSec + 6.1f;
            }
            else if (iconId == IconStalkingStoneWind && Module.CurrentBounds.HalfWidthOrRadius > 15f)
            {
                if (actor.Role == JobRole.Tank)
                {
                    _geoTankId = tid;
                    _purgeActive = true;
                    _purgeEndSec = nowSec + 10.3f;
                }
                else if (actor.Role == JobRole.Healer)
                {
                    _aeroHealerId = tid;
                    _purgeActive = true;
                    _purgeEndSec = nowSec + 10.3f;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;

            switch (cast.ActionId)
            {
                case AidGleamingBeam:
                case AidGleamingBarrage:
                    if (_beamCount < _beams.Length)
                        _beams[_beamCount++] = HazardSpec.Rect(origin, cast.RotationRad, 31f, 4f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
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
                        _heroBlow[_heroBlowCount++] = HazardSpec.Cone(origin, cast.RotationRad + offset, 40f, 90f * DegToRad, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    }
                    break;
                case AidFangedMaw:
                    if (_heroBlowCount < _heroBlow.Length)
                        _heroBlow[_heroBlowCount++] = HazardSpec.Circle(origin, 22f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    break;
                case AidFangedPerimeter:
                    if (_heroBlowCount < _heroBlow.Length)
                        _heroBlow[_heroBlowCount++] = HazardSpec.Donut(origin, 15f, 30f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    break;
                case AidHuntersHarvest:
                    _harvestHazard = HazardSpec.Cone(origin, cast.RotationRad, 40f, 105f * DegToRad, nowSec, end, ownerEntityId: caster.EntityId, id: AidHuntersHarvest, actionId: AidHuntersHarvest);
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
                    _quakeCount = 0;
                    break;
                case AidUltraviolentRay:
                    _uvCount = 0;
                    break;
                case AidTwinbite:
                    _twinbiteActive = false;
                    break;
                case AidAerotemporalBlast:
                case AidGeotemporalBlast:
                    _purgeActive = false;
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_quakeCount > 0)
            {
                if (world.NowSec > _quakeEndSec + 0.5f)
                    _quakeCount = 0;
                else
                {
                    var slots = default(SlotCandidateBuffer8);
                    var slotCount = 0;
                    GoalHintSpec singleGoal = default;
                    for (var i = 0; i < _quakeCount; i++)
                    {
                        if (world.TryFindActor(_quakeTargets[i], out var qt))
                        {
                            var idx = FindPlatformIndex(qt.PosXZ);
                            var center = idx >= 0 ? PlatformCenters[idx] : qt.PosXZ;
                            singleGoal = new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = center,
                                RadiusYalms = 7.5f,
                                TargetEntityId = qt.EntityId,
                                TargetPartyMask = PartyBitMask.All8 & ~_boundMask,
                                Weight = 2.5f,
                                StartSec = world.NowSec,
                                EndSec = _quakeEndSec
                            };
                            if (slotCount < 8)
                            {
                                slots[slotCount] = new SlotCandidateSpec
                                {
                                    SlotIndex = (byte)slotCount,
                                    AnchorXZ = center,
                                    CoreRadiusYalms = 7.5f,
                                    AllowedPositions = PartyPositionMask.All,
                                    ForbiddenPartyMask = _boundMask,
                                    IsVitalSlot = true
                                };
                                slotCount++;
                            }
                        }
                    }
                    if (slotCount == 1)
                    {
                        sink.SubmitGoal(in singleGoal);
                    }
                    else if (slotCount >= 2)
                    {
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = 43880u,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)slotCount,
                            Slots = slots,
                            ResolveAtSec = _quakeEndSec,
                            AllowedPartyMask = PartyBitMask.All8 & ~_boundMask
                        });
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
                    for (var i = 0; i < _uvCount; i++)
                    {
                        if (!world.TryFindActor(_uvTargets[i], out var ut))
                            continue;
                        var idx = FindPlatformIndex(ut.PosXZ);
                        if (idx < 0)
                            continue;
                        var slot = ut.PartySlot >= 0 ? ut.PartySlot : -1;
                        sink.SubmitHazard(HazardSpec.Rect(
                            ArenaCenterXZ,
                            PlatformAnglesRad[idx],
                            40f,
                            8.5f,
                            world.NowSec,
                            _uvEndSec,
                            certainty: HazardCertainty.DeterministicStatic,
                            ownerEntityId: ut.EntityId,
                            id: AidUltraviolentRay,
                            targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidUltraviolentRay));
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
                }
                else
                {
                    var party = world.Party;
                    for (var i = 0; i < party.Length; i++)
                    {
                        var p = party[i];
                        if (!p.IsAlive || p.Role != JobRole.Tank)
                            continue;
                        var idx = FindPlatformIndex(p.PosXZ);
                        var center = idx >= 0 ? PlatformCenters[idx] : p.PosXZ;
                        var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                        sink.SubmitHazard(HazardSpec.Circle(center, 8f, world.NowSec, _twinbiteEndSec, HazardCertainty.DeterministicStatic, p.EntityId, AidTwinbite, targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidTwinbite));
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
                }
                else
                {
                    if (world.TryFindActor(_geoTankId, out var gt))
                    {
                        var slot = gt.PartySlot >= 0 ? gt.PartySlot : -1;
                        sink.SubmitHazard(HazardSpec.Circle(gt.PosXZ, 16f, world.NowSec, _purgeEndSec, HazardCertainty.DeterministicStatic, gt.EntityId, AidGeotemporalBlast, targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidGeotemporalBlast));
                        sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.TankBuster, TargetEntityId = gt.EntityId, ActionOrStatusId = AidGeotemporalBlast, TriggerAtSec = _purgeEndSec, Severity = 4, HintCode = "geotemporal_tb" });
                    }
                    if (world.TryFindActor(_aeroHealerId, out var ah))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = ah.PosXZ,
                            RadiusYalms = 5.5f,
                            TargetEntityId = ah.EntityId,
                            TargetPartyMask = PartyBitMask.All8 & ~_boundMask,
                            Weight = 2.5f,
                            StartSec = world.NowSec,
                            EndSec = _purgeEndSec
                        });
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
        private PartyBitMask _vulnMask;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _voidzoneCount = 0;
            _tetherActive = false;
            _tetherTargetId = 0UL;
            _activationSec = 0f;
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
            if (state == 0x004 && _voidzoneCount > 0)
            {
                for (var i = 0; i < _voidzoneCount - 1; i++)
                    _voidzones[i] = _voidzones[i + 1];
                _voidzoneCount--;
            }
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
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 0.1f;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherTwofoldTempest)
            {
                _tetherActive = true;
                _tetherTargetId = tether.TargetEntityId;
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
                _tetherActive = false;
            else if (cast.ActionId == AidTwofoldTempestRect)
                _activationSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _voidzoneCount; i++)
                sink.SubmitHazard(HazardSpec.Circle(_voidzones[i], 9f, world.NowSec, world.NowSec + 60f, id: OidWindVoidzone, actionId: AidTwofoldTempestCircle));

            if (_tetherActive && world.TryFindActor(_tetherTargetId, out var tt))
            {
                var slot = tt.PartySlot >= 0 ? tt.PartySlot : -1;
                sink.SubmitHazard(HazardSpec.Circle(tt.PosXZ, 6f, world.NowSec, _activationSec, HazardCertainty.AllyOwnedDynamic, tt.EntityId, AidTwofoldTempestCircle, targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidTwofoldTempestCircle));
            }

            if (_activationSec > world.NowSec && _activationSec <= world.NowSec + 10f)
            {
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
                if (bestIdx >= 0 && !_vulnMask.IsEmpty)
                {
                    sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ, PlatformAnglesRad[bestIdx], 40f, 8f, world.NowSec, _activationSec, certainty: HazardCertainty.DeterministicStatic, id: AidTwofoldTempestRect, targetPartyMask: _vulnMask, actionId: AidTwofoldTempestRect));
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
                        StartSec = nowSec,
                        EndSec = end
                    };
                }
                return;
            }

            HazardSpec spec;
            switch (cast.ActionId)
            {
                case AidChampionsCircuitRectFirst:
                    spec = HazardSpec.Rect(origin, cast.RotationRad, 30f, 6f, nowSec, end, id: cast.ActionId, actionId: cast.ActionId);
                    break;
                case AidChampionsCircuitDonutFirst:
                    spec = HazardSpec.Donut(origin, 4f, 13f, nowSec, end, id: cast.ActionId, actionId: cast.ActionId);
                    break;
                case AidChampionsCircuitConeFirst:
                    spec = HazardSpec.Cone(origin, cast.RotationRad, 22f, 30f * DegToRad, nowSec, end, id: cast.ActionId, actionId: cast.ActionId);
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
                        StartSec = nowSec,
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

            for (var i = 0; i < _count; i++)
            {
                var a = _aoes[i];
                if (a.Shape == HazardShape.Donut)
                {
                    var d = a.OriginXZ - ArenaCenterXZ;
                    var rotated = new Vector2(d.X * cos - d.Y * sin, d.X * sin + d.Y * cos) + ArenaCenterXZ;
                    _aoes[i] = a with { OriginXZ = rotated, StartSec = nowSec, EndSec = end };
                }
                else
                {
                    _aoes[i] = a with { FacingRad = a.FacingRad + incr, StartSec = nowSec, EndSec = end };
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
                        var rotated = new Vector2(d.X * cos - d.Y * sin, d.X * sin + d.Y * cos) + ArenaCenterXZ;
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

        private readonly ulong[] _partners = new ulong[8];
        private readonly bool[] _partnerClose = new bool[8];

        private bool _h8Active;
        private Vector2 _h8Pos;
        private float _h8EndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _p2TowerCount = 0;
            _lastTowerCount = 0;
            Array.Clear(_partners, 0, 8);
            Array.Clear(_partnerClose, 0, 8);
            _h8Active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidProwlingGaleP2);
            sink.RegisterOwnedActionId(AidProwlingGaleLast1);
            sink.RegisterOwnedActionId(AidProwlingGaleLast2);
            sink.RegisterOwnedActionId(AidProwlingGaleLast3);
            sink.RegisterOwnedActionId(AidHowlingEightFirst1);
            sink.RegisterOwnedActionId(AidHowlingEightFirst8);
            sink.RegisterOwnedActionId(AidHowlingEightRest1);
            sink.RegisterOwnedActionId(AidHowlingEightRest8);
            sink.RegisterOwnedTetherId(TetherGreenChains);
            sink.RegisterOwnedTetherId(TetherBlueChains);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherGreenChains && tether.TetherId != TetherBlueChains)
                return;

            var isClose = tether.TetherId == TetherGreenChains;
            if (source.PartySlot >= 0 && source.PartySlot < 8)
            {
                _partners[source.PartySlot] = tether.TargetEntityId;
                _partnerClose[source.PartySlot] = isClose;
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherGreenChains && tether.TetherId != TetherBlueChains)
                return;

            if (source.PartySlot >= 0 && source.PartySlot < 8)
                _partners[source.PartySlot] = 0UL;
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
                case AidHowlingEightFirst1:
                case AidHowlingEightRest1:
                    _h8Active = true;
                    _h8Pos = origin;
                    _h8EndSec = end + 6f;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidProwlingGaleP2:
                    _p2TowerCount = 0;
                    break;
                case AidProwlingGaleLast1:
                case AidProwlingGaleLast2:
                case AidProwlingGaleLast3:
                    _lastTowerCount = 0;
                    break;
                case AidHowlingEightFirst8:
                case AidHowlingEightRest8:
                    _h8Active = false;
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (world.PlayerSlot >= 0 && world.PlayerSlot < 8)
            {
                var partnerId = _partners[world.PlayerSlot];
                if (partnerId != 0UL && world.TryFindActor(partnerId, out var partner))
                {
                    var isClose = _partnerClose[world.PlayerSlot];
                    sink.SubmitCoupledBand(new CoupledBandSpec
                    {
                        RuleId = isClose ? TetherGreenChains : TetherBlueChains,
                        Kind = CoupledBandKind.PairDistanceBand,
                        PartnerEntityId = partnerId,
                        AnchorXZ = partner.PosXZ,
                        MinDistanceYalms = isClose ? 0f : 25f,
                        MaxDistanceYalms = isClose ? 10f : 0f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 10f,
                        Weight = 2.5f
                    });
                }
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
                        slots[i] = new SlotCandidateSpec { SlotIndex = (byte)i, AnchorXZ = _p2Towers[i], CoreRadiusYalms = 2f, IsVitalSlot = true };
                    }
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidProwlingGaleP2,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.RoleBalancedPairStack,
                        SlotCount = (byte)_p2TowerCount,
                        Slots = slots,
                        ResolveAtSec = _p2TowerEndSec,
                        AllowedPartyMask = PartyBitMask.All8
                    });
                }
            }

            if (_lastTowerCount > 0)
            {
                if (world.NowSec > _lastTowerEndSec + 0.5f)
                    _lastTowerCount = 0;
                else
                {
                    var slots = default(SlotCandidateBuffer8);
                    for (var i = 0; i < _lastTowerCount; i++)
                    {
                        var forbidden = PartyBitMask.Empty;
                        var pos = _lastTowers[i];
                        var soakers = _lastSoakers[i];
                        var party = world.Party;
                        for (var j = 0; j < party.Length; j++)
                        {
                            var p = party[j];
                            var slot = p.PartySlot >= 0 ? p.PartySlot : j;
                            if (slot < 0 || slot >= 8)
                                continue;
                            var partnerId = _partners[slot];
                            if (partnerId == 0UL || !world.TryFindActor(partnerId, out var partner))
                                continue;
                            var isClose = _partnerClose[slot];
                            var isTank = p.Role == JobRole.Tank;
                            var isHealer = p.Role == JobRole.Healer;
                            var partnerTank = partner.Role == JobRole.Tank;
                            var partnerHealer = partner.Role == JobRole.Healer;
                            var allowed = soakers switch
                            {
                                2 => (isTank || partnerTank) && isClose,
                                3 => isHealer || (partnerHealer && isClose),
                                1 => pos.X > 100f
                                    ? partnerTank && !isClose
                                    : (pos.Y < 100f ? partnerHealer && !isClose : isTank && !isClose),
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
                            IsVitalSlot = true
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
                if (world.NowSec > _h8EndSec + 1f)
                {
                    _h8Active = false;
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = _h8Pos,
                        RadiusYalms = 7.5f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 3f,
                        StartSec = world.NowSec,
                        EndSec = _h8EndSec,
                        IsMandatory = true
                    });
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Raidwide,
                        ActionOrStatusId = AidHowlingEightFirst1,
                        TriggerAtSec = _h8EndSec,
                        Severity = 4,
                        HintCode = "howling_eight",
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }
        }
    }
}
