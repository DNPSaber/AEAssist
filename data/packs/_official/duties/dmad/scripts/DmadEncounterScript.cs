using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Dmad;

/// <summary>
/// Dancing Mad (Ultimate) (DMU/DMAD) P1-P5 self-contained encounter script.
/// Covers Kefka, Graven Image statues, Forsaken, Warring Triad, Grand Cross,
/// God Kefka, Celestriad towers, Stray Apocalypse exaflares, and P5 Forsaken.
/// Territory 1363, ContentFinderCondition 1094.
/// </summary>
public sealed class DmadEncounterScript : EcsEncounterModule
{
    public const string Key = "dmad";
    public const uint MapTerritoryId = 1363u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 20f;
    private const float DegToRad = MathF.PI / 180f;

    // -------------------------------------------------------------------------
    // Object IDs (verified against BMR DMUEnums.cs)
    // -------------------------------------------------------------------------
    public const uint OidKefka = 0x4C30u;
    public const uint OidGravenImage = 0x4C31u;
    public const uint OidStatueWaveCannon = 0x1EBFBBu;
    public const uint OidGravitasPuddles = 0x1EC022u;
    public const uint OidYellowOrb = 0x1EBFBDu;
    public const uint OidPurpleOrb = 0x1EBFBCu;
    public const uint OidTeleTrouncingArrow = 0x1EC023u;
    public const uint OidStatuePurpleEye = 0x1EBFBEu;
    public const uint OidStatueYellowEye = 0x1EBFBFu;

    public const uint OidBossP2 = 0x4C32u;
    public const uint OidP2KefkaHelpers = 0x4C39u;
    public const uint OidYellowTriangle = 0x1EBFB2u;
    public const uint OidYellowTriangle1 = 0x1EBFB3u;

    public const uint OidChaos = 0x4C34u;
    public const uint OidExdeath = 0x4C35u;
    public const uint OidKefkaP3 = 0x4BFBu;
    public const uint OidWindP3 = 0x1EC03Cu;
    public const uint OidWaterP3 = 0x1EC03Bu;
    public const uint OidFireP3 = 0x1EC03Au;
    public const uint OidBlackHole = 0x4C38u;

    public const uint OidKefkaP4 = 0x482Bu;
    public const uint OidNeoExdeath = 0x4C36u;
    public const uint OidChaosP4 = 0x4C33u;

    public const uint OidKefkaP5 = 0x4C37u;
    public const uint OidIceTower = 0x1EC03Fu;
    public const uint OidThunderTower = 0x1EC040u;
    public const uint OidFireTower = 0x1EC03Eu;

    // -------------------------------------------------------------------------
    // Phase 1 Action IDs
    // -------------------------------------------------------------------------
    public const uint AidRevoltingRuinIIIFirstHit = 50179u;
    public const uint AidRevoltingRuinIIISecondHit = 50401u;
    public const uint AidGravenImage = 48370u;
    public const uint AidPulseWave = 47785u;
    public const uint AidBlizzardIIIBlowout = 47774u;
    public const uint AidBlizzardIIIBlowout1 = 47768u;
    public const uint AidBlizzardIIIBlowout2 = 47771u;
    public const uint AidFlagrantFireIIIStack = 47779u;
    public const uint AidFlagrantFireIIISpread = 47778u;
    public const uint AidWaveCannon = 47784u;
    public const uint AidTowerExplosion = 47786u;
    public const uint AidDoubleTroubleTrap = 47782u;
    public const uint AidDoubleTroubleTrapStack = 47783u;
    public const uint AidThrummingThunderIII = 47775u;
    public const uint AidThrummingThunderIII2 = 47776u;
    public const uint AidThrummingThunderIII1 = 47777u;
    public const uint AidP1LightOfJudgment = 50722u;
    public const uint AidHyperdrive = 49739u;
    public const uint AidGravitas = 47788u;
    public const uint AidVitrophyre = 47792u;
    public const uint AidGravitationalWave = 47793u;
    public const uint AidIntemperateWill = 47794u;
    public const uint AidTeleTrouncing = 47801u;
    public const uint AidTeleTrouncing1 = 47802u;
    public const uint AidIdyllicWill = 47798u;
    public const uint AidAveMaria = 47795u;
    public const uint AidIndolentWill = 47796u;
    public const uint AidP1LightOfJudgmentEnrage = 47803u;

    // -------------------------------------------------------------------------
    // Phase 2 Action IDs
    // -------------------------------------------------------------------------
    public const uint AidUltimateEmbrace = 49740u;
    public const uint AidForsaken = 47804u;
    public const uint AidThePathOfLight = 47806u;
    public const uint AidSpellwave = 47810u;
    public const uint AidFuturesEndCast = 47826u;
    public const uint AidPastsEndCast = 47827u;
    public const uint AidFuturesEndSpread = 47830u;
    public const uint AidPastsEndSpread = 47831u;
    public const uint AidFuturesEndSpread1 = 47832u;
    public const uint AidPastsEndSpread1 = 47833u;
    public const uint AidAllThingsEnding = 47837u;
    public const uint AidAllThingsEnding1 = 47836u;
    public const uint AidLightOfJudgmentP2 = 47805u;
    public const uint AidTrine = 47839u;
    public const uint AidWingsOfDestructionLeft = 47821u;
    public const uint AidWingsOfDestructionRight = 47822u;
    public const uint AidWingsOfDestructionTB = 50311u;
    public const uint AidWingsOfDestructionTB1 = 47823u;

    // -------------------------------------------------------------------------
    // Phase 3 Action IDs
    // -------------------------------------------------------------------------
    public const uint AidAeroIIIAssault = 50167u;
    public const uint AidTheDecisiveBattle = 49890u;
    public const uint AidTheDecisiveBattle1 = 49891u;
    public const uint AidBowelsOfAgony = 47858u;
    public const uint AidTsunami = 47861u;
    public const uint AidStraySpray = 47862u;
    public const uint AidStrayFlames = 47859u;
    public const uint AidInferno = 47860u;
    public const uint AidLongitudinalImplosion = 47869u;
    public const uint AidLatitudinalImplosion = 47870u;
    public const uint AidShockwave = 47871u;
    public const uint AidThunderIII = 47890u;
    public const uint AidThunderIIITBCast = 47881u;
    public const uint AidThunderIIITB = 47884u;
    public const uint AidUltimaBlaster = 47843u;
    public const uint AidUltimaBlasterBait = 47844u;
    public const uint AidUmbraSmash = 47872u;
    public const uint AidVacuumWave = 47891u;
    public const uint AidCyclone = 47864u;
    public const uint AidSlapHappyRightHand = 47846u;
    public const uint AidSlapHappyLeftHand = 47847u;
    public const uint AidSlapHappyBigAOE = 47848u;
    public const uint AidSlapHappySmallAOE = 47849u;
    public const uint AidSlapHappyShockingImpactStack = 47850u;
    public const uint AidSlapHappyShockwaveRole = 47851u;
    public const uint AidDamningEdict = 47873u;
    public const uint AidWhiteHole = 48486u;
    public const uint AidLookUponMeAndDespairAOE = 47854u;
    public const uint AidEarthquakeRaidwide = 50545u;
    public const uint AidBlackHole = 47867u;
    public const uint AidNothingness = 47868u;
    public const uint AidBlizzardIIICast = 47887u;
    public const uint AidBlizzardIIIBaitCast = 47885u;
    public const uint AidBlizzardIIIRaidwide = 47889u;
    public const uint AidKnockDownCast = 47874u;
    public const uint AidKnockDown = 47875u;
    public const uint AidBigBangCast = 47877u;
    public const uint AidBigBang = 47878u;
    public const uint AidStompAMoleCast = 47855u;
    public const uint AidStompAMoleTower = 47856u;
    public const uint AidMeteorEnrage = 50718u;
    public const uint AidBowelsOfAgonyEnrage = 50719u;

    // -------------------------------------------------------------------------
    // Phase 4 Action IDs
    // -------------------------------------------------------------------------
    public const uint AidGrandCross = 47892u;
    public const uint AidP4Tsunami = 47905u;
    public const uint AidP4Tsunami1 = 47903u;
    public const uint AidP4Inferno = 47904u;
    public const uint AidP4Inferno1 = 47902u;
    public const uint AidEdgeOfDeath = 50070u;
    public const uint AidFloodOfNaught = 50066u;
    public const uint AidFloodOfNaught2 = 50067u;
    public const uint AidFloodOfNaught1 = 50081u;
    public const uint AidFloodOfNaught3 = 50082u;
    public const uint AidWhiteAntilight = 50068u;
    public const uint AidBlackAntilight = 50069u;
    public const uint AidForkedLightningReal = 47896u;
    public const uint AidForkedLightningFake = 47897u;
    public const uint AidCompressedWaterReal = 47898u;
    public const uint AidCompressedWaterFake = 47899u;
    public const uint AidCursedShriekReal = 47894u;
    public const uint AidCursedShriekFake = 47895u;
    public const uint AidUltimaUpsurge = 49738u;
    public const uint AidStrayFlamesP4Puddle = 47906u;
    public const uint AidStrayFlamesP4Donut = 47907u;
    public const uint AidStraySprayP4Donut = 47908u;
    public const uint AidStraySprayP4Puddle = 47909u;

    // -------------------------------------------------------------------------
    // Phase 5 Action IDs
    // -------------------------------------------------------------------------
    public const uint AidUltimaRepeaterCast = 47936u;
    public const uint AidUltimaRepeaterRaidwide = 47937u;
    public const uint AidFellForces = 50771u;
    public const uint AidFellForces1 = 50772u;
    public const uint AidFellForces2 = 50773u;
    public const uint AidChaoticFlood = 49471u;
    public const uint AidChaoticFloodStack = 47951u;
    public const uint AidChaoticFloodAOEDisplay = 49539u;
    public const uint AidChaoticFloodAOE = 49769u;
    public const uint AidMaddeningOrchestra = 47952u;
    public const uint AidFlare = 47954u;
    public const uint AidChaoticFlareTB = 47955u;
    public const uint AidHoly = 47956u;
    public const uint AidFlareDiffusion = 47957u;
    public const uint AidChaoticHoly = 47958u;
    public const uint AidCelestriad = 47938u;
    public const uint AidCatastrophicChoiceQuake = 49742u;
    public const uint AidCatastrophicChoiceTornado = 49743u;
    public const uint AidQuake = 47946u;
    public const uint AidTornado = 47947u;
    public const uint AidStrayApocalypseCast = 47931u;
    public const uint AidStrayApocalypseExaFlareCast = 47932u;
    public const uint AidStrayApocalypseExaFlare = 47933u;
    public const uint AidStrayEntropyCast = 47934u;
    public const uint AidStrayEntropySpread = 47935u;
    public const uint AidForsakenCast = 47925u;
    public const uint AidForsakenGround = 47927u;
    public const uint AidForsakenAOEBait = 47928u;
    public const uint AidForsakenBonds = 47929u;
    public const uint AidForsakenNull = 47930u;

    // -------------------------------------------------------------------------
    // Status IDs
    // -------------------------------------------------------------------------
    public const uint SidMagicVulnerabilityUp = 2941u;
    public const uint SidDoubleTroubleTrap = 5078u;
    public const uint SidTelePortentUp = 4876u;
    public const uint SidTelePortentDown = 4877u;
    public const uint SidTelePortentRight = 4878u;
    public const uint SidTelePortentLeft = 4879u;
    public const uint SidTelePortentUp2 = 5079u;
    public const uint SidTelePortentDown2 = 5080u;
    public const uint SidTelePortentRight2 = 5081u;
    public const uint SidTelePortentLeft2 = 5082u;
    public const uint SidConfused = 1283u;
    public const uint SidSleep = 4894u;

    public const uint SidEpicHero = 4192u;
    public const uint SidEpicVillain = 4193u;
    public const uint SidFatedHero = 4194u;
    public const uint SidFatedVillain = 4195u;
    public const uint SidEntropy = 1600u;
    public const uint SidDynamicFluid = 1601u;
    public const uint SidHeadwind = 1602u;
    public const uint SidTailwind = 1603u;
    public const uint SidAccretion = 1604u;
    public const uint SidKefkaMax = 2536u;
    public const uint SidFirstInLine = 3004u;
    public const uint SidSecondInLine = 3005u;
    public const uint SidThirdInLine = 3006u;

    public const uint SidTellingTruthBuff = 2056u;
    public const uint SidAllaganField = 454u;
    public const uint SidBeyondDeath = 1382u;
    public const uint SidBeyondDeath1 = 5464u;
    public const uint SidWhiteWound = 4887u;
    public const uint SidWhiteWound1 = 5541u;
    public const uint SidBlackWound = 4888u;
    public const uint SidBlackWound1 = 5542u;
    public const uint SidCursedShriek = 5543u;
    public const uint SidForkedLightning = 5544u;
    public const uint SidCompressedWater = 5545u;
    public const uint SidAccelerationBomb = 5546u;
    public const uint SidEntropyP4 = 5547u;
    public const uint SidDynamicFluidP4 = 5548u;

    public const uint SidFireResistanceDownII = 2902u;
    public const uint SidIceResistanceDownII = 2903u;
    public const uint SidLightningResistanceDownII = 2998u;
    public const uint SidSurpriseFlare = 5350u;
    public const uint SidSurpriseHoly = 5351u;

    // -------------------------------------------------------------------------
    // Headmarker Icon IDs
    // -------------------------------------------------------------------------
    public const uint IconTankBuster = 218u;
    public const uint IconP1Spread = 127u;
    public const uint IconP1Stack = 128u;
    public const uint IconFireRingQuestionMark = 673u;
    public const uint IconFireRingBlueOrb = 674u;
    public const uint IconSharedTankBuster = 259u;
    public const uint IconTowerStack = 715u;
    public const uint IconTowerSpread = 716u;
    public const uint IconTowerCone = 717u;
    public const uint IconOrbNumber1 = 336u;
    public const uint IconOrbNumber2 = 337u;
    public const uint IconOrbNumber3 = 338u;
    public const uint IconOrbNumber4 = 339u;
    public const uint IconOrbNumber5 = 437u;
    public const uint IconOrbNumber6 = 438u;
    public const uint IconOrbNumber7 = 439u;
    public const uint IconOrbNumber8 = 440u;
    public const uint IconStackShare = 161u;

    // -------------------------------------------------------------------------
    // Tether & Animation IDs
    // -------------------------------------------------------------------------
    public const uint TetherGravenImage = 45u;
    public const uint TetherBlackHole = 84u;

    public const uint AnimPulseOrbStart = 0x00400080u;
    public const uint AnimPuddleSoakReady = 0x00100020u;
    public const uint AnimPuddleExplosion = 0x00040008u;
    public const uint AnimEyeStart = 0x00400080u;
    public const uint AnimTriangleExplosion = 0x00040008u;
    public const uint AnimTowerGlow = 0x00100020u;
    public const uint AnimTowerExplosion = 0x00010040u;

    internal const ushort ModIdArenaReset = 10;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DmadEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));

        b.Oid(OidKefka, 1, isBoss: true);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidP1LightOfJudgment, severity: 3, hintCode: "dmad_light_of_judgment");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLightOfJudgmentP2, severity: 3, hintCode: "dmad_light_of_judgment");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidP1LightOfJudgmentEnrage, severity: 5, hintCode: "dmad_p1_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidForsaken, severity: 4, hintCode: "dmad_p2_forsaken");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBowelsOfAgony, severity: 3, hintCode: "dmad_bowels_of_agony");
        b.CombatHint(CombatHintKind.HealCheck, actionId: AidWhiteHole, severity: 5, hintCode: "dmad_white_hole_fullhp");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidWhiteHole, severity: 4, hintCode: "dmad_white_hole");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEarthquakeRaidwide, severity: 3, hintCode: "dmad_earthquake");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGrandCross, severity: 4, hintCode: "dmad_grand_cross");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidP4Tsunami, severity: 3, hintCode: "dmad_p4_tsunami");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidP4Inferno, severity: 3, hintCode: "dmad_p4_inferno");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUltimaUpsurge, severity: 4, hintCode: "dmad_ultima_upsurge");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUltimaRepeaterCast, severity: 4, hintCode: "dmad_ultima_repeater");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidForsakenCast, severity: 4, hintCode: "dmad_p5_forsaken");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidForsakenNull, severity: 5, hintCode: "dmad_p5_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMeteorEnrage, severity: 5, hintCode: "dmad_p3_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBowelsOfAgonyEnrage, severity: 5, hintCode: "dmad_p3_enrage");

        b.Transformer(new DmadArenaRuleTransformer());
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

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new DmadArenaAndHintsComponent(this));
        ActivatePersistentComponent(new DmadP1TankBustersComponent(this));
        ActivatePersistentComponent(new DmadP1GravenImageComponent(this));
        ActivatePersistentComponent(new DmadP1DoubleTroubleComponent(this));
        ActivatePersistentComponent(new DmadP1GravitasComponent(this));
        ActivatePersistentComponent(new DmadP1TeleTrouncingComponent(this));
        ActivatePersistentComponent(new DmadP2ForsakenComponent(this));
        ActivatePersistentComponent(new DmadP2WingsAndTrineComponent(this));
        ActivatePersistentComponent(new DmadP3ArenaAndBattleComponent(this));
        ActivatePersistentComponent(new DmadP3CrystalsAndImplosionComponent(this));
        ActivatePersistentComponent(new DmadP3UltimaBlasterAndWindComponent(this));
        ActivatePersistentComponent(new DmadP3HandsAndBlackHoleComponent(this));
        ActivatePersistentComponent(new DmadP3BlizzardKnockDownMoleComponent(this));
        ActivatePersistentComponent(new DmadP4GrandCrossAndTsunamiComponent(this));
        ActivatePersistentComponent(new DmadP4GazeAndElementsComponent(this));
        ActivatePersistentComponent(new DmadP5Component(this));
    }

    private static bool IsSupport(JobRole role) => role is JobRole.Tank or JobRole.Healer;
    private static bool IsDps(JobRole role) => role is JobRole.MeleeDps or JobRole.RangedDps or JobRole.MagicDps;
    private static bool IsMeleeOrTank(JobRole role) => role is JobRole.Tank or JobRole.MeleeDps;

    private static Vector2 ClampToArena(Vector2 pos, float margin = 1.5f)
    {
        var maxR = ArenaRadiusYalms - margin;
        var off = pos - ArenaCenterXZ;
        var lenSq = off.LengthSquared();
        if (lenSq <= maxR * maxR || lenSq < 1e-6f)
            return pos;
        return ArenaCenterXZ + off * (maxR / MathF.Sqrt(lenSq));
    }

    private static Vector2 RotateVec(Vector2 v, float angleRad)
    {
        var (s, c) = MathF.SinCos(angleRad);
        return new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c);
    }

    private static Vector2 OrthoL(Vector2 v) => new(v.Y, -v.X);
    private static Vector2 OrthoR(Vector2 v) => new(-v.Y, v.X);

    private static bool PointInRect(Vector2 p, Vector2 origin, float facingRad, float forwardLen, float backLen, float halfWidth)
    {
        var fwd = MechanicsMath.DirectionFromFacing(facingRad);
        var right = OrthoR(fwd);
        var d = p - origin;
        var along = Vector2.Dot(d, fwd);
        var side = Vector2.Dot(d, right);
        return along >= -backLen && along <= forwardLen && MathF.Abs(side) <= halfWidth;
    }

    private static bool PointInCone(Vector2 p, Vector2 origin, float facingRad, float radius, float halfAngleRad)
    {
        var d = p - origin;
        var distSq = d.LengthSquared();
        if (distSq > radius * radius || distSq < 1e-6f)
            return false;
        var ang = MechanicsMath.FacingFromDirection(d);
        return MathF.Abs(MechanicsMath.AngleDelta(facingRad, ang)) <= halfAngleRad;
    }

    private static float ClockwiseAngleFromNorth(Vector2 pos)
    {
        var rel = pos - ArenaCenterXZ;
        var a = MathF.Atan2(rel.X, -rel.Y);
        return a < 0f ? a + MechanicsMath.TwoPi : a;
    }

    // =========================================================================
    // 1. Dynamic Arena Bounds, Raidwides, Tankbusters, Heal Checks & Enrages
    // =========================================================================
    private sealed class DmadArenaAndHintsComponent : EncounterComponent
    {
        private struct HintEntry
        {
            public CombatHintKind Kind;
            public ulong SourceId;
            public ulong TargetId;
            public uint ActionId;
            public float TriggerAtSec;
            public byte Severity;
            public string Code;
        }

        private readonly HintEntry[] _hints = new HintEntry[16];
        private int _hintCount;
        private bool _p3Enrage;
        private float _p3EnrageEndSec;
        private uint _p3EnrageActionId;
        private ulong _p3EnrageSourceId;

        public DmadArenaAndHintsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_hints, 0, _hintCount);
            _hintCount = 0;
            _p3Enrage = false;
            _p3EnrageEndSec = 0f;
            _p3EnrageActionId = 0u;
            _p3EnrageSourceId = 0UL;
            ((DmadEncounterScript)Module).ClearArenaModifierSynced(ModIdArenaReset);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            // Keep canonical 20y circle bounds synced across DMU arena resets/transitions.
            if (mapEffect.State == 0x00080004u)
                ((DmadEncounterScript)Module).ClearArenaModifierSynced(ModIdArenaReset);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidForsaken:
                case AidBowelsOfAgony:
                case AidGrandCross:
                case AidForsakenCast:
                    ((DmadEncounterScript)Module).ClearArenaModifierSynced(ModIdArenaReset);
                    break;
                case AidMeteorEnrage:
                case AidBowelsOfAgonyEnrage:
                    _p3Enrage = true;
                    _p3EnrageSourceId = caster.EntityId;
                    _p3EnrageActionId = cast.ActionId;
                    _p3EnrageEndSec = endSec;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidMeteorEnrage or AidBowelsOfAgonyEnrage)
                _p3Enrage = false;
            for (var i = _hintCount - 1; i >= 0; i--)
            {
                if (_hints[i].SourceId == caster.EntityId && _hints[i].ActionId == cast.ActionId)
                    RemoveHint(i);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidUltimaRepeaterRaidwide)
                AddHint(CombatHintKind.Raidwide, caster.EntityId, 0UL, cast.ActionId, nowSec + 0.5f, 3, "dmad_ultima_repeater_hit");
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _hintCount - 1; i >= 0; i--)
            {
                if (now > _hints[i].TriggerAtSec + 0.5f)
                    RemoveHint(i);
            }
            if (_p3Enrage && now > _p3EnrageEndSec + 0.5f)
                _p3Enrage = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _hintCount; i++)
            {
                ref readonly var h = ref _hints[i];
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = h.Kind,
                    SourceEntityId = h.SourceId,
                    TargetEntityId = h.TargetId,
                    ActionOrStatusId = h.ActionId,
                    TriggerAtSec = h.TriggerAtSec,
                    Severity = h.Severity,
                    HintCode = h.Code,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            if (_p3Enrage)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    SourceEntityId = _p3EnrageSourceId,
                    ActionOrStatusId = _p3EnrageActionId,
                    TriggerAtSec = _p3EnrageEndSec,
                    Severity = 5,
                    HintCode = "dmad_p3_enrage_active",
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private void AddHint(CombatHintKind kind, ulong sourceId, ulong targetId, uint actionId, float triggerAt, byte severity, string code)
        {
            for (var i = 0; i < _hintCount; i++)
            {
                if (_hints[i].ActionId == actionId && _hints[i].SourceId == sourceId)
                {
                    _hints[i].TriggerAtSec = triggerAt;
                    return;
                }
            }
            if (_hintCount >= _hints.Length)
                return;
            _hints[_hintCount++] = new HintEntry
            {
                Kind = kind,
                SourceId = sourceId,
                TargetId = targetId,
                ActionId = actionId,
                TriggerAtSec = triggerAt,
                Severity = severity,
                Code = code
            };
        }

        private void RemoveHint(int idx)
        {
            _hintCount--;
            _hints[idx] = _hints[_hintCount];
            _hints[_hintCount] = default;
        }
    }

    // =========================================================================
    // 2. P1 Tankbusters (Revolting Ruin III x2 + Hyperdrive x3)
    // =========================================================================
    private sealed class DmadP1TankBustersComponent : EncounterComponent
    {
        private bool _ruin1Active;
        private bool _ruin2Pending;
        private bool _ruin2Active;
        private ulong _ruinSourceId;
        private ulong _ruin1TargetId;
        private float _ruinStartSec;
        private float _ruin1EndSec;
        private float _ruin2EndSec;

        private bool _hyperdriveActive;
        private float _hyperdriveStartSec;
        private float _hyperdriveEndSec;
        private int _hyperdriveCasts;

        public DmadP1TankBustersComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _ruin1Active = false;
            _ruin2Pending = false;
            _ruin2Active = false;
            _ruinSourceId = 0UL;
            _ruin1TargetId = 0UL;
            _ruinStartSec = 0f;
            _ruin1EndSec = 0f;
            _ruin2EndSec = 0f;
            _hyperdriveActive = false;
            _hyperdriveStartSec = 0f;
            _hyperdriveEndSec = 0f;
            _hyperdriveCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRevoltingRuinIIIFirstHit);
            sink.RegisterOwnedActionId(AidRevoltingRuinIIISecondHit);
            sink.RegisterOwnedActionId(AidHyperdrive);
            sink.RegisterOwnedHeadmarkerId(IconTankBuster);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconTankBuster && targetEntityId != 0UL)
            {
                _ruin1TargetId = targetEntityId;
                if (!_ruin1Active)
                {
                    _ruin1Active = true;
                    _ruinStartSec = nowSec;
                    _ruin1EndSec = nowSec + 5.0f;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRevoltingRuinIIIFirstHit)
            {
                _ruin1Active = true;
                _ruin2Pending = true;
                _ruin2Active = false;
                _ruinSourceId = caster.EntityId;
                if (cast.TargetEntityId != 0UL)
                    _ruin1TargetId = cast.TargetEntityId;
                _ruinStartSec = nowSec;
                _ruin1EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
                _ruin2EndSec = _ruin1EndSec + 3.2f;
            }
            else if (cast.ActionId == AidP1LightOfJudgment)
            {
                _hyperdriveActive = true;
                _hyperdriveCasts = 0;
                _hyperdriveStartSec = nowSec;
                _hyperdriveEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f) + 3.1f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRevoltingRuinIIIFirstHit)
            {
                _ruin1Active = false;
                if (_ruin2Pending)
                {
                    _ruin2Pending = false;
                    _ruin2Active = true;
                    _ruinStartSec = nowSec;
                    _ruin2EndSec = nowSec + 3.2f;
                }
            }
            else if (cast.ActionId == AidRevoltingRuinIIISecondHit)
            {
                _ruin2Active = false;
                _ruin2Pending = false;
            }
            else if (cast.ActionId == AidHyperdrive)
            {
                _hyperdriveCasts++;
                if (_hyperdriveCasts >= 3)
                    _hyperdriveActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_ruin1Active && now > _ruin1EndSec + 0.8f)
                _ruin1Active = false;
            if (_ruin2Active && now > _ruin2EndSec + 0.8f)
                _ruin2Active = false;
            if (_hyperdriveActive && now > _hyperdriveEndSec + 5.0f)
                _hyperdriveActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var boss = world.HasPrimaryBoss ? world.PrimaryBoss : default;
            if (_ruinSourceId != 0UL && world.TryFindActor(_ruinSourceId, out var src))
                boss = src;

            if ((_ruin1Active || _ruin2Active) && boss.IsValid)
            {
                var targetId = 0UL;
                var endSec = _ruin1Active ? _ruin1EndSec : _ruin2EndSec;
                if (_ruin1Active)
                {
                    targetId = _ruin1TargetId != 0UL ? _ruin1TargetId : boss.TargetId;
                }
                else
                {
                    // Pick the other alive tank for the second Revolting Ruin III hit.
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        var m = world.Party[i];
                        if (!m.IsDead && m.Role == JobRole.Tank && m.EntityId != _ruin1TargetId)
                        {
                            targetId = m.EntityId;
                            break;
                        }
                    }
                    if (targetId == 0UL)
                        targetId = boss.TargetId;
                }

                if (targetId != 0UL && world.TryFindActor(targetId, out var tgt))
                {
                    var facing = MechanicsMath.FacingBetween(boss.PosXZ, tgt.PosXZ);
                    var isSelfBait = targetId == world.Player.EntityId;
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        SourceEntityId = boss.EntityId,
                        TargetEntityId = targetId,
                        ActionOrStatusId = _ruin1Active ? AidRevoltingRuinIIIFirstHit : AidRevoltingRuinIIISecondHit,
                        TriggerAtSec = endSec,
                        Severity = 5,
                        HintCode = _ruin1Active ? "dmad_revolting_ruin_1" : "dmad_revolting_ruin_2",
                        TargetPartyMask = PartyBitMask.All8
                    });
                    if (!isSelfBait)
                    {
                        sink.SubmitHazard(HazardSpec.Cone(
                            boss.PosXZ, facing, 100f, 60f * DegToRad, _ruinStartSec, endSec,
                            HazardCertainty.AllyOwnedDynamic, targetId,
                            _ruin1Active ? AidRevoltingRuinIIIFirstHit : AidRevoltingRuinIIISecondHit,
                            dangerWeight: 4f,
                            actionId: _ruin1Active ? AidRevoltingRuinIIIFirstHit : AidRevoltingRuinIIISecondHit));
                    }
                    else
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = boss.PosXZ + new Vector2(0f, -(boss.HitboxRadius + 2f)),
                            RadiusYalms = 2f,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 3f,
                            StartSec = _ruinStartSec,
                            EndSec = endSec,
                            IsMandatory = false
                        });
                    }
                }
            }

            if (_hyperdriveActive && boss.IsValid && boss.TargetId != 0UL && world.TryFindActor(boss.TargetId, out var hdTgt))
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = boss.EntityId,
                    TargetEntityId = hdTgt.EntityId,
                    ActionOrStatusId = AidHyperdrive,
                    TriggerAtSec = _hyperdriveEndSec,
                    Severity = 5,
                    HintCode = "dmad_hyperdrive_tb",
                    TargetPartyMask = PartyBitMask.All8
                });
                if (hdTgt.EntityId != world.Player.EntityId)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        hdTgt.PosXZ, 5f, _hyperdriveStartSec, _hyperdriveEndSec,
                        HazardCertainty.AllyOwnedDynamic, hdTgt.EntityId, AidHyperdrive, dangerWeight: 4f, actionId: AidHyperdrive));
                }
            }
        }
    }

    // =========================================================================
    // 3. P1 Graven Image 1/3, Pulse Wave, Flagrant Fire, Wave Cannon & Gaze
    // =========================================================================
    private sealed class DmadP1GravenImageComponent : EncounterComponent
    {
        private struct CastAoe
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 Origin;
            public float Facing;
            public float StartSec;
            public float EndSec;
            public bool IsRect;
        }

        private readonly CastAoe[] _aoes = new CastAoe[16];
        private int _aoeCount;

        // Pulse Wave (Tether 45)
        private bool _pulseActive;
        private Vector2 _pulseOrigin;
        private float _pulseStartSec;
        private float _pulseEndSec;
        private readonly ulong[] _pulseSources = new ulong[8];
        private readonly ulong[] _pulseTargets = new ulong[8];
        private int _pulseTargetCount;
        private int _pulseCasts;

        // Flagrant Fire (Icon 127/128 + 673/674)
        private byte _fireKind; // 0 none, 1 spread, 2 stack
        private byte _fireTruth; // 0 unknown, 1 yes, 2 no
        private float _fireStartSec;
        private float _fireEndSec;
        private bool _fireActive;

        // Wave Cannon towers (47786)
        private readonly Vector2[] _towers = new Vector2[4];
        private float _towerEndSec;
        private int _towerCount;
        private readonly float[] _magicVulnUntil = new float[8];

        // Wave Cannon line baits
        private bool _wcActive;
        private Vector2 _wcOrigin;
        private float _wcStartSec;
        private float _wcEndSec;

        // P1 Gaze (Purple/Yellow eye)
        private bool _eyeActive;
        private bool _eyeInverted;
        private Vector2 _eyePos;
        private float _eyeEndSec;

        public DmadP1GravenImageComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _aoeCount);
            _aoeCount = 0;
            _pulseActive = false;
            Array.Clear(_pulseSources, 0, _pulseSources.Length);
            Array.Clear(_pulseTargets, 0, _pulseTargets.Length);
            _pulseTargetCount = 0;
            _pulseCasts = 0;
            _fireKind = 0;
            _fireTruth = 0;
            _fireActive = false;
            _towerCount = 0;
            Array.Clear(_magicVulnUntil, 0, _magicVulnUntil.Length);
            _wcActive = false;
            _eyeActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBlizzardIIIBlowout);
            sink.RegisterOwnedActionId(AidBlizzardIIIBlowout1);
            sink.RegisterOwnedActionId(AidBlizzardIIIBlowout2);
            sink.RegisterOwnedActionId(AidThrummingThunderIII);
            sink.RegisterOwnedActionId(AidThrummingThunderIII2);
            sink.RegisterOwnedActionId(AidThrummingThunderIII1);
            sink.RegisterOwnedActionId(AidFlagrantFireIIISpread);
            sink.RegisterOwnedActionId(AidFlagrantFireIIIStack);
            sink.RegisterOwnedActionId(AidPulseWave);
            sink.RegisterOwnedActionId(AidWaveCannon);
            sink.RegisterOwnedActionId(AidTowerExplosion);
            sink.RegisterOwnedActionId(AidAveMaria);
            sink.RegisterOwnedActionId(AidIndolentWill);
            sink.RegisterOwnedHeadmarkerId(IconP1Spread);
            sink.RegisterOwnedHeadmarkerId(IconP1Stack);
            sink.RegisterOwnedHeadmarkerId(IconFireRingQuestionMark);
            sink.RegisterOwnedHeadmarkerId(IconFireRingBlueOrb);
            sink.RegisterOwnedTetherId(TetherGravenImage);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidMagicVulnerabilityUp && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _magicVulnUntil[actor.PartySlot] = nowSec + MathF.Max(0.5f, status.RemainingSec);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidStatueWaveCannon)
            {
                _wcActive = true;
                _wcOrigin = actor.PosXZ;
                _wcStartSec = nowSec;
                _wcEndSec = nowSec + 4.2f;
            }
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            var state = ((uint)param1 << 16) | param2;
            if (state == AnimEyeStart && (actor.DataId == OidStatuePurpleEye || actor.DataId == OidStatueYellowEye))
            {
                _eyeActive = true;
                _eyeInverted = actor.DataId == OidStatueYellowEye;
                _eyePos = actor.PosXZ;
                _eyeEndSec = nowSec + 9.9f;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherGravenImage)
                return;
            // Filter out Gravitas & TeleTrouncing tether statues far from arena center.
            if (Vector2.DistanceSquared(source.PosXZ, new Vector2(102.5f, 22.5f)) <= 25f ||
                Vector2.DistanceSquared(source.PosXZ, new Vector2(126.0f, 41.5f)) <= 25f ||
                Vector2.DistanceSquared(source.PosXZ, new Vector2(107.0f, 43.0f)) <= 25f ||
                Vector2.DistanceSquared(source.PosXZ, new Vector2(95.0f, 25.0f)) <= 25f)
                return;

            _pulseActive = true;
            _pulseOrigin = source.PosXZ;
            _pulseStartSec = nowSec;
            _pulseEndSec = nowSec + 5.1f;
            if (tether.TargetEntityId != 0UL)
            {
                var found = false;
                for (var i = 0; i < _pulseTargetCount; i++)
                {
                    if (_pulseTargets[i] == tether.TargetEntityId)
                    {
                        _pulseSources[i] = source.EntityId;
                        found = true;
                        break;
                    }
                }
                if (!found && _pulseTargetCount < _pulseTargets.Length)
                {
                    _pulseSources[_pulseTargetCount] = source.EntityId;
                    _pulseTargets[_pulseTargetCount] = tether.TargetEntityId;
                    _pulseTargetCount++;
                }
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherGravenImage)
                return;
            var matched = false;
            for (var i = _pulseTargetCount - 1; i >= 0; i--)
            {
                var matchTarget = tether.TargetEntityId != 0UL && _pulseTargets[i] == tether.TargetEntityId;
                var matchSource = _pulseSources[i] == source.EntityId
                    && (tether.TargetEntityId == 0UL || _pulseTargets[i] == tether.TargetEntityId);
                var matchReverse = _pulseTargets[i] == source.EntityId;
                if (matchTarget || matchSource || matchReverse)
                {
                    _pulseTargetCount--;
                    _pulseSources[i] = _pulseSources[_pulseTargetCount];
                    _pulseTargets[i] = _pulseTargets[_pulseTargetCount];
                    _pulseSources[_pulseTargetCount] = 0UL;
                    _pulseTargets[_pulseTargetCount] = 0UL;
                    matched = true;
                }
            }
            if (!matched && tether.TetherId == 0u)
                return;
            _pulseCasts++;
            if (_pulseCasts >= 4)
            {
                _pulseActive = false;
                _pulseTargetCount = 0;
                _pulseCasts = 0;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            switch (iconId)
            {
                case IconP1Spread:
                    _fireKind = 1;
                    _fireStartSec = nowSec;
                    _fireEndSec = nowSec + 5.8f;
                    ResolveFire();
                    break;
                case IconP1Stack:
                    _fireKind = 2;
                    _fireStartSec = nowSec;
                    _fireEndSec = nowSec + 5.8f;
                    ResolveFire();
                    break;
                case IconFireRingBlueOrb:
                    _fireTruth = 1;
                    ResolveFire();
                    break;
                case IconFireRingQuestionMark:
                    _fireTruth = 2;
                    ResolveFire();
                    break;
            }
        }

        private void ResolveFire()
        {
            if (_fireKind == 0 || _fireTruth == 0)
                return;
            // Truth preserves the icon; question mark flips spread <-> stack.
            if (_fireTruth == 2)
                _fireKind = _fireKind == 1 ? (byte)2 : (byte)1;
            _fireActive = true;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            if (cast.ActionId is AidBlizzardIIIBlowout or AidBlizzardIIIBlowout1 or AidBlizzardIIIBlowout2)
            {
                AddAoe(caster.EntityId, cast.ActionId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, nowSec, endSec, false);
            }
            else if (cast.ActionId is AidThrummingThunderIII or AidThrummingThunderIII2 or AidThrummingThunderIII1)
            {
                AddAoe(caster.EntityId, cast.ActionId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, nowSec, endSec, true);
            }
            else if (cast.ActionId == AidTowerExplosion && _towerCount < 4)
            {
                _towers[_towerCount++] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _towerEndSec = endSec;
                // Deterministic X-order sort (4 elements).
                for (var i = 1; i < _towerCount; i++)
                {
                    var key = _towers[i];
                    var j = i - 1;
                    while (j >= 0 && _towers[j].X > key.X)
                    {
                        _towers[j + 1] = _towers[j];
                        j--;
                    }
                    _towers[j + 1] = key;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTowerExplosion)
            {
                _towerCount = 0;
            }
            else if (cast.ActionId is AidBlizzardIIIBlowout or AidBlizzardIIIBlowout1 or AidBlizzardIIIBlowout2
                or AidThrummingThunderIII or AidThrummingThunderIII2 or AidThrummingThunderIII1)
            {
                var castPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (_aoes[i].ActionId == cast.ActionId && (_aoes[i].CasterId == caster.EntityId || Vector2.DistanceSquared(_aoes[i].Origin, castPos) <= 2.25f))
                    {
                        _aoeCount--;
                        _aoes[i] = _aoes[_aoeCount];
                        _aoes[_aoeCount] = default;
                        break;
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidFlagrantFireIIISpread:
                case AidFlagrantFireIIIStack:
                    _fireActive = false;
                    _fireKind = 0;
                    _fireTruth = 0;
                    break;
                case AidBlizzardIIIBlowout:
                case AidBlizzardIIIBlowout1:
                case AidBlizzardIIIBlowout2:
                case AidThrummingThunderIII:
                case AidThrummingThunderIII2:
                case AidThrummingThunderIII1:
                    var castPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = _aoeCount - 1; i >= 0; i--)
                    {
                        if (_aoes[i].ActionId == cast.ActionId && Vector2.DistanceSquared(_aoes[i].Origin, castPos) <= 2.25f)
                        {
                            _aoeCount--;
                            _aoes[i] = _aoes[_aoeCount];
                            _aoes[_aoeCount] = default;
                            break;
                        }
                    }
                    break;
                case AidWaveCannon:
                    _wcActive = false;
                    break;
                case AidAveMaria:
                case AidIndolentWill:
                    _eyeActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _aoeCount - 1; i >= 0; i--)
            {
                if (now > _aoes[i].EndSec + 0.25f)
                {
                    _aoeCount--;
                    _aoes[i] = _aoes[_aoeCount];
                    _aoes[_aoeCount] = default;
                }
            }
            if (_pulseActive && now > _pulseEndSec + 0.5f)
                _pulseActive = false;
            if (_fireActive && now > _fireEndSec + 0.5f)
                _fireActive = false;
            if (_wcActive && now > _wcEndSec + 0.5f)
                _wcActive = false;
            if (_eyeActive && now > _eyeEndSec + 0.5f)
                _eyeActive = false;
            if (_towerCount > 0 && now > _towerEndSec + 0.5f)
                _towerCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var a = ref _aoes[i];
                var id = a.ActionId * 16u + (uint)i;
                if (a.IsRect)
                {
                    sink.SubmitHazard(HazardSpec.Rect(a.Origin, a.Facing, 40f, 5f, a.StartSec, a.EndSec, backLengthYalms: 40f, id: id, dangerWeight: 2.5f, actionId: a.ActionId));
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Cone(a.Origin, a.Facing, 40f, 45f * DegToRad, a.StartSec, a.EndSec, id: id, dangerWeight: 2.5f, actionId: a.ActionId));
                }
            }

            if (_pulseActive && _pulseTargetCount > 0)
            {
                var pulseMask = PartyBitMask.Empty;
                for (var i = 0; i < _pulseTargetCount; i++)
                {
                    if (world.TryFindPartySlot(_pulseTargets[i], out var slot))
                        pulseMask = pulseMask.With(slot);
                }
                if (!pulseMask.IsEmpty)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = _pulseOrigin,
                        DistanceYalms = 13f,
                        IsRadial = true,
                        ImmuneCanNegate = false,
                        StartSec = _pulseStartSec,
                        EndSec = _pulseEndSec,
                        TargetPartyMask = pulseMask
                    });
                }
            }

            if (_fireActive)
            {
                var radius = _fireKind == 1 ? 5f : 6f;
                var aid = _fireKind == 1 ? AidFlagrantFireIIISpread : AidFlagrantFireIIIStack;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (m.IsDead || m.EntityId == world.Player.EntityId)
                        continue;
                    if (_fireKind == 1)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ, radius, _fireStartSec, _fireEndSec,
                            HazardCertainty.AllyOwnedDynamic, m.EntityId, aid, dangerWeight: 2f, actionId: aid));
                    }
                    else if (IsSupport(m.Role) == IsSupport(world.Player.Role))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = m.PosXZ,
                            RadiusYalms = 4.5f,
                            TargetEntityId = m.EntityId,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 3f,
                            StartSec = _fireStartSec,
                            EndSec = _fireEndSec,
                            IsMandatory = true
                        });
                        break;
                    }
                }
            }

            if (_wcActive)
            {
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (m.IsDead || m.EntityId == world.Player.EntityId)
                        continue;
                    var facing = MechanicsMath.FacingBetween(_wcOrigin, m.PosXZ);
                    sink.SubmitHazard(HazardSpec.Rect(
                        _wcOrigin, facing, 100f, 3f, _wcStartSec, _wcEndSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: m.EntityId, id: AidWaveCannon ^ unchecked((uint)(i + 1)), dangerWeight: 2.5f, actionId: AidWaveCannon));
                }
            }

            if (_towerCount > 0)
            {
                var forbidden = PartyBitMask.Empty;
                for (var s = 0; s < 8; s++)
                {
                    if (_magicVulnUntil[s] > _towerEndSec)
                        forbidden = forbidden.With(s);
                }
                var slots = default(SlotCandidateBuffer8);
                for (var i = 0; i < _towerCount; i++)
                {
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _towers[i],
                        CoreRadiusYalms = 4f,
                        ForbiddenPartyMask = forbidden,
                        IsVitalSlot = true
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidTowerExplosion,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)_towerCount,
                    Slots = slots,
                    ResolveAtSec = _towerEndSec,
                    AllowedPartyMask = ~forbidden & PartyBitMask.All8
                });
            }

            if (_eyeActive)
            {
                var toEye = MechanicsMath.FacingBetween(world.Player.PosXZ, _eyePos);
                sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                {
                    CenterAngleRad = _eyeInverted ? MechanicsMath.NormalizeSignedAngle(toEye + MathF.PI) : toEye,
                    HalfAngleRad = _eyeInverted ? 135f * DegToRad : 45f * DegToRad,
                    ActivateAtSec = _eyeEndSec - 1.5f,
                    ExpireAtSec = _eyeEndSec
                });
            }
        }

        private void AddAoe(ulong casterId, uint aid, Vector2 origin, float facing, float start, float end, bool isRect)
        {
            if (_aoeCount >= _aoes.Length)
                return;
            _aoes[_aoeCount++] = new CastAoe
            {
                CasterId = casterId,
                ActionId = aid,
                Origin = origin,
                Facing = facing,
                StartSec = start,
                EndSec = end,
                IsRect = isRect
            };
        }
    }

    // =========================================================================
    // 4. P1 Double Trouble Trap (Role Stacks + 14y Radial KB + Post-Hit Stay)
    // =========================================================================
    private sealed class DmadP1DoubleTroubleComponent : EncounterComponent
    {
        private readonly ulong[] _stackTargets = new ulong[4];
        private readonly float[] _stackEndSec = new float[4];
        private int _stackCount;
        private bool _holdActive;
        private float _holdEndSec;
        private readonly ulong[] _holdTargets = new ulong[4];
        private int _holdTargetCount;

        public DmadP1DoubleTroubleComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_stackTargets, 0, _stackTargets.Length);
            Array.Clear(_stackEndSec, 0, _stackEndSec.Length);
            _stackCount = 0;
            _holdActive = false;
            _holdEndSec = 0f;
            Array.Clear(_holdTargets, 0, _holdTargets.Length);
            _holdTargetCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDoubleTroubleTrap);
            sink.RegisterOwnedActionId(AidDoubleTroubleTrapStack);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidDoubleTroubleTrap)
                return;
            for (var i = 0; i < _stackCount; i++)
            {
                if (_stackTargets[i] == actor.EntityId)
                {
                    _stackEndSec[i] = nowSec + MathF.Max(0.5f, status.RemainingSec);
                    return;
                }
            }
            if (_stackCount < _stackTargets.Length)
            {
                _stackTargets[_stackCount] = actor.EntityId;
                _stackEndSec[_stackCount] = nowSec + MathF.Max(0.5f, status.RemainingSec);
                _stackCount++;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidDoubleTroubleTrap)
                return;
            for (var i = _stackCount - 1; i >= 0; i--)
            {
                if (_stackTargets[i] == actor.EntityId)
                {
                    _stackCount--;
                    _stackTargets[i] = _stackTargets[_stackCount];
                    _stackEndSec[i] = _stackEndSec[_stackCount];
                    _stackTargets[_stackCount] = 0UL;
                    _stackEndSec[_stackCount] = 0f;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDoubleTroubleTrapStack)
            {
                _holdActive = true;
                _holdEndSec = nowSec + 1.0f;
                if (cast.TargetEntityId != 0UL && _holdTargetCount < _holdTargets.Length)
                    _holdTargets[_holdTargetCount++] = cast.TargetEntityId;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _stackCount - 1; i >= 0; i--)
            {
                if (now > _stackEndSec[i] + 0.5f)
                {
                    _stackCount--;
                    _stackTargets[i] = _stackTargets[_stackCount];
                    _stackEndSec[i] = _stackEndSec[_stackCount];
                }
            }
            if (_holdActive && now > _holdEndSec)
            {
                _holdActive = false;
                _holdTargetCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var playerIsSupport = IsSupport(world.Player.Role);
            var targetMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            var stackSlots = default(SlotCandidateBuffer8);
            var stackCount = 0;
            GoalHintSpec singleStackGoal = default;
            for (var i = 0; i < _stackCount; i++)
            {
                var tid = _stackTargets[i];
                if (!world.TryFindActor(tid, out var target) || target.IsDead)
                    continue;

                var sameGroup = IsSupport(target.Role) == playerIsSupport;
                if (sameGroup && tid != world.Player.EntityId)
                {
                    singleStackGoal = new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = target.PosXZ,
                        RadiusYalms = 5.0f,
                        TargetEntityId = tid,
                        TargetPartyMask = targetMask,
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = _stackEndSec[i],
                        IsMandatory = true
                    };
                    if (stackCount < 8)
                    {
                        stackSlots[stackCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)stackCount,
                            AnchorXZ = target.PosXZ,
                            CoreRadiusYalms = 5.0f,
                            AllowedPositions = PartyPositionMask.All,
                            IsVitalSlot = true
                        };
                        stackCount++;
                    }
                }

                if (Vector2.DistanceSquared(world.Player.PosXZ, target.PosXZ) <= 36f)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = target.PosXZ,
                        DistanceYalms = 14f,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        StartSec = world.NowSec,
                        EndSec = _stackEndSec[i],
                        TargetPartyMask = targetMask
                    });
                }
            }
            if (stackCount == 1)
                sink.SubmitGoal(in singleStackGoal);
            else if (stackCount >= 2)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = 0xD1402u,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)stackCount,
                    Slots = stackSlots,
                    ResolveAtSec = singleStackGoal.EndSec,
                    AllowedPartyMask = targetMask
                });
            }

            if (_holdActive && _holdTargetCount > 0)
            {
                var holdMask = PartyBitMask.Empty;
                for (var i = 0; i < _holdTargetCount; i++)
                {
                    if (world.TryFindPartySlot(_holdTargets[i], out var slot))
                        holdMask = holdMask.With(slot);
                }
                if (!holdMask.IsEmpty)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Acceleration,
                        OriginXZ = world.Player.PosXZ,
                        StartSec = world.NowSec,
                        EndSec = _holdEndSec,
                        TargetPartyMask = holdMask
                    });
                }
            }
        }
    }

    // =========================================================================
    // 5. P1 Gravitas, Vitrophyre, Invertible Puddles & Gravitational Wave
    // =========================================================================
    private sealed class DmadP1GravitasComponent : EncounterComponent
    {
        private static readonly Vector2 StackSourceXZ = new(102.5f, 22.5f);
        private static readonly Vector2 SpreadSourceXZ = new(126.0f, 41.5f);

        private struct PuddleEntry
        {
            public ulong EntityId;
            public Vector2 PosXZ;
        }

        private struct WaveEntry
        {
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly PuddleEntry[] _puddles = new PuddleEntry[12];
        private int _puddleCount;
        private bool _puddlesInverted;
        private float _invertAtSec;
        private PartyBitMask _dtPlayers;

        private readonly ulong[] _stacks = new ulong[4];
        private int _stackCount;
        private float _stackEndSec;
        private readonly ulong[] _spreads = new ulong[8];
        private int _spreadCount;
        private float _spreadEndSec;
        private bool _showSpreads;

        private readonly WaveEntry[] _waves = new WaveEntry[4];
        private int _waveCount;

        public DmadP1GravitasComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_puddles, 0, _puddleCount);
            _puddleCount = 0;
            _puddlesInverted = false;
            _invertAtSec = 0f;
            _dtPlayers = PartyBitMask.Empty;
            _stackCount = 0;
            _spreadCount = 0;
            _showSpreads = false;
            _waveCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGravitas);
            sink.RegisterOwnedActionId(AidVitrophyre);
            sink.RegisterOwnedActionId(AidGravitationalWave);
            sink.RegisterOwnedActionId(AidIntemperateWill);
            sink.RegisterOwnedTetherId(TetherGravenImage);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDoubleTroubleTrap && _dtPlayers.Count < 2)
            {
                if (actor.PartySlot >= 0)
                    _dtPlayers = _dtPlayers.With(actor.PartySlot);
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidGravitasPuddles && _puddleCount < _puddles.Length)
            {
                _puddles[_puddleCount++] = new PuddleEntry { EntityId = actor.EntityId, PosXZ = actor.PosXZ };
            }
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            var state = ((uint)param1 << 16) | param2;
            if (actor.DataId == OidGravitasPuddles)
            {
                if (state == AnimPuddleSoakReady)
                {
                    _puddlesInverted = true;
                    _invertAtSec = nowSec + 5.0f;
                }
                else if (state == AnimPuddleExplosion)
                {
                    for (var i = _puddleCount - 1; i >= 0; i--)
                    {
                        if (_puddles[i].EntityId == actor.EntityId)
                        {
                            _puddleCount--;
                            _puddles[i] = _puddles[_puddleCount];
                            _puddles[_puddleCount] = default;
                        }
                    }
                    if (_puddleCount == 0)
                        _puddlesInverted = false;
                }
            }
            else if (state == AnimPulseOrbStart && (actor.DataId == OidYellowOrb || actor.DataId == OidPurpleOrb))
            {
                if (_waveCount < _waves.Length)
                {
                    // Yellow orb -> left half-arena (+90 deg); purple orb -> right half-arena (-90 deg).
                    _waves[_waveCount++] = new WaveEntry
                    {
                        FacingRad = actor.DataId == OidYellowOrb ? MathF.PI * 0.5f : -MathF.PI * 0.5f,
                        StartSec = nowSec,
                        EndSec = nowSec + 6.0f
                    };
                }
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherGravenImage)
                return;
            if (Vector2.DistanceSquared(source.PosXZ, StackSourceXZ) <= 25f)
            {
                if (_stackCount < _stacks.Length)
                {
                    _stacks[_stackCount++] = tether.TargetEntityId;
                    _stackEndSec = nowSec + 6.5f;
                }
            }
            else if (Vector2.DistanceSquared(source.PosXZ, SpreadSourceXZ) <= 25f)
            {
                if (_spreadCount < _spreads.Length)
                {
                    _spreads[_spreadCount++] = tether.TargetEntityId;
                    _spreadEndSec = nowSec + 10.6f;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGravitas)
            {
                for (var i = _stackCount - 1; i >= 0; i--)
                {
                    if (_stacks[i] == cast.TargetEntityId)
                    {
                        _stackCount--;
                        _stacks[i] = _stacks[_stackCount];
                    }
                }
                if (_stackCount == 0 && _spreadCount > 0)
                    _showSpreads = true;
            }
            else if (cast.ActionId == AidVitrophyre)
            {
                for (var i = _spreadCount - 1; i >= 0; i--)
                {
                    if (_spreads[i] == cast.TargetEntityId)
                    {
                        _spreadCount--;
                        _spreads[i] = _spreads[_spreadCount];
                    }
                }
                if (_spreadCount == 0)
                    _showSpreads = false;
            }
            else if (cast.ActionId is AidGravitationalWave or AidIntemperateWill)
            {
                if (_waveCount > 0)
                {
                    for (var i = 1; i < _waveCount; i++)
                        _waves[i - 1] = _waves[i];
                    _waveCount--;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_stackCount > 0 && now > _stackEndSec + 1.5f)
            {
                _stackCount = 0;
                if (_spreadCount > 0)
                    _showSpreads = true;
            }
            if (_showSpreads && now > _spreadEndSec + 1.5f)
            {
                _spreadCount = 0;
                _showSpreads = false;
            }
            for (var i = _waveCount - 1; i >= 0; i--)
            {
                if (now > _waves[i].EndSec + 1.0f)
                {
                    _waveCount--;
                    _waves[i] = _waves[_waveCount];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            var soakMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            var soakSlots = default(SlotCandidateBuffer8);
            var soakCount = 0;
            GoalHintSpec singleSoakGoal = default;
            for (var i = 0; i < _puddleCount; i++)
            {
                ref readonly var p = ref _puddles[i];
                if (!_puddlesInverted)
                {
                    sink.SubmitHazard(HazardSpec.Circle(p.PosXZ, 5f, now, now + 5f, id: OidGravitasPuddles ^ unchecked((uint)(i + 1)), dangerWeight: 2.5f, actionId: AidGravitas));
                }
                else
                {
                    var isNorth = p.PosXZ.Y < ArenaCenterXZ.Y;
                    var hasDt = world.PlayerSlot >= 0 && _dtPlayers.Has(world.PlayerSlot);
                    var soakNorth = IsSupport(world.Player.Role) ? hasDt : !hasDt;
                    if (isNorth == soakNorth)
                    {
                        singleSoakGoal = new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = p.PosXZ,
                            RadiusYalms = 5f,
                            TargetPartyMask = soakMask,
                            Weight = 5f,
                            StartSec = now,
                            EndSec = _invertAtSec,
                            IsMandatory = true
                        };
                        if (soakCount < 8)
                        {
                            soakSlots[soakCount] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)soakCount,
                                AnchorXZ = p.PosXZ,
                                CoreRadiusYalms = 5f,
                                AllowedPositions = PartyPositionMask.All,
                                IsVitalSlot = true
                            };
                            soakCount++;
                        }
                    }
                }
            }
            if (soakCount == 1)
                sink.SubmitGoal(in singleSoakGoal);
            else if (soakCount >= 2)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidGravitas,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)soakCount,
                    Slots = soakSlots,
                    ResolveAtSec = _invertAtSec,
                    AllowedPartyMask = soakMask
                });
            }

            for (var i = 0; i < _waveCount; i++)
            {
                ref readonly var w = ref _waves[i];
                sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ, w.FacingRad, 40f, 20f, w.StartSec, w.EndSec, id: AidGravitationalWave ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: AidGravitationalWave));
            }

            var stackSlots = default(SlotCandidateBuffer8);
            var stackCount = 0;
            GoalHintSpec singleStackGoal = default;
            for (var i = 0; i < _stackCount; i++)
            {
                if (world.TryFindActor(_stacks[i], out var target) && !target.IsDead)
                {
                    singleStackGoal = new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = target.PosXZ,
                        RadiusYalms = 4.5f,
                        TargetEntityId = target.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 3.5f,
                        StartSec = now,
                        EndSec = _stackEndSec,
                        IsMandatory = true
                    };
                    if (stackCount < 8)
                    {
                        stackSlots[stackCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)stackCount,
                            AnchorXZ = target.PosXZ,
                            CoreRadiusYalms = 4.5f,
                            AllowedPositions = PartyPositionMask.All,
                            IsVitalSlot = true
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
                    RuleId = AidGravitationalWave,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)stackCount,
                    Slots = stackSlots,
                    ResolveAtSec = _stackEndSec,
                    AllowedPartyMask = PartyBitMask.All8
                });
            }

            if (_showSpreads)
            {
                for (var i = 0; i < _spreadCount; i++)
                {
                    var sid = _spreads[i];
                    if (sid == world.Player.EntityId || !world.TryFindActor(sid, out var sp) || sp.IsDead)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(sp.PosXZ, 5f, now, _spreadEndSec, HazardCertainty.AllyOwnedDynamic, sid, AidVitrophyre, dangerWeight: 2.5f, actionId: AidVitrophyre));
                }
            }
        }
    }

    // =========================================================================
    // 6. P1 TeleTrouncing (Arrows + Sleep/Confused Tethers)
    // =========================================================================
    private sealed class DmadP1TeleTrouncingComponent : EncounterComponent
    {
        private struct ArrowEntity
        {
            public ulong EntityId;
            public Vector2 PosXZ;
        }

        private readonly ArrowEntity[] _arrows = new ArrowEntity[16];
        private int _arrowCount;
        // 0=none, 1=up, 2=down, 3=left, 4=right
        private readonly byte[] _arrow1Dir = new byte[8];
        private readonly byte[] _arrow2Dir = new byte[8];
        private readonly float[] _arrow1End = new float[8];
        private readonly float[] _arrow2End = new float[8];

        private bool _tetherActive;
        private bool _supportHasSleep;
        private readonly ulong[] _spreads = new ulong[4];
        private int _spreadCount;
        private float _spreadEndSec;
        private PartyBitMask _debuffPlayers;

        public DmadP1TeleTrouncingComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _arrowCount = 0;
            Array.Clear(_arrow1Dir, 0, 8);
            Array.Clear(_arrow2Dir, 0, 8);
            Array.Clear(_arrow1End, 0, 8);
            Array.Clear(_arrow2End, 0, 8);
            _tetherActive = false;
            _supportHasSleep = false;
            _spreadCount = 0;
            _spreadEndSec = 0f;
            _debuffPlayers = PartyBitMask.Empty;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTeleTrouncing);
            sink.RegisterOwnedActionId(AidTeleTrouncing1);
            sink.RegisterOwnedActionId(AidIdyllicWill);
            sink.RegisterOwnedTetherId(TetherGravenImage);
        }

        private static byte DecodeDir(uint sid) => sid switch
        {
            SidTelePortentUp or SidTelePortentUp2 => 1,
            SidTelePortentDown or SidTelePortentDown2 => 2,
            SidTelePortentLeft or SidTelePortentLeft2 => 3,
            SidTelePortentRight or SidTelePortentRight2 => 4,
            _ => 0
        };

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidTeleTrouncingArrow && _arrowCount < _arrows.Length)
                _arrows[_arrowCount++] = new ArrowEntity { EntityId = actor.EntityId, PosXZ = actor.PosXZ };
        }

        public override void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec)
        {
            if (actor.DataId == OidTeleTrouncingArrow && newState == 7)
            {
                for (var i = _arrowCount - 1; i >= 0; i--)
                {
                    if (_arrows[i].EntityId == actor.EntityId)
                    {
                        _arrowCount--;
                        _arrows[i] = _arrows[_arrowCount];
                        _arrows[_arrowCount] = default;
                    }
                }
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var dir = DecodeDir(status.StatusId);
            if (dir != 0 && actor.PartySlot >= 0 && actor.PartySlot < 8)
            {
                var slot = actor.PartySlot;
                if (status.RemainingSec > 8f)
                {
                    _arrow2Dir[slot] = dir;
                    _arrow2End[slot] = nowSec + status.RemainingSec;
                }
                else
                {
                    _arrow1Dir[slot] = dir;
                    _arrow1End[slot] = nowSec + status.RemainingSec;
                }
                return;
            }

            if ((status.StatusId == SidSleep || status.StatusId == SidConfused) && actor.PartySlot >= 0)
                _debuffPlayers = _debuffPlayers.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var dir = DecodeDir(status.StatusId);
            if (dir != 0 && actor.PartySlot >= 0 && actor.PartySlot < 8)
            {
                var slot = actor.PartySlot;
                if (_arrow1Dir[slot] != 0)
                {
                    _arrow1Dir[slot] = _arrow2Dir[slot];
                    _arrow1End[slot] = _arrow2End[slot];
                    _arrow2Dir[slot] = 0;
                    _arrow2End[slot] = 0f;
                }
                return;
            }

            if ((status.StatusId == SidSleep || status.StatusId == SidConfused) && actor.PartySlot >= 0)
                _debuffPlayers = _debuffPlayers.Without(actor.PartySlot);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherGravenImage)
                return;
            if (Vector2.DistanceSquared(source.PosXZ, new Vector2(107f, 43f)) <= 25f)
            {
                _tetherActive = true;
                if (tether.TargetEntityId != 0UL && _spreadCount < _spreads.Length)
                {
                    var exists = false;
                    for (var i = 0; i < _spreadCount; i++)
                    {
                        if (_spreads[i] == tether.TargetEntityId)
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                    {
                        _spreads[_spreadCount++] = tether.TargetEntityId;
                        _spreadEndSec = nowSec + 5.7f;
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidIdyllicWill)
            {
                for (var i = _spreadCount - 1; i >= 0; i--)
                {
                    if (_spreads[i] == cast.TargetEntityId)
                    {
                        _spreadCount--;
                        _spreads[i] = _spreads[_spreadCount];
                    }
                }
                if (_spreadCount == 0)
                    _tetherActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_tetherActive && _spreadCount > 0 && world.TryFindActor(_spreads[0], out var sp))
                _supportHasSleep = IsSupport(sp.Role);
            if (_tetherActive && world.NowSec > _spreadEndSec + 1.5f)
            {
                _tetherActive = false;
                _spreadCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _arrowCount; i++)
                sink.SubmitHazard(HazardSpec.Circle(_arrows[i].PosXZ, 2f, now, now + 4f, id: HazardSpec.InstanceId(AidTeleTrouncing1, _arrows[i].EntityId), dangerWeight: 2.5f, actionId: AidTeleTrouncing1));

            if (world.PlayerSlot >= 0 && world.PlayerSlot < 8 && _arrow1Dir[world.PlayerSlot] != 0)
            {
                var d = _arrow1Dir[world.PlayerSlot];
                var spot = d switch
                {
                    1 => new Vector2(88f, 100f),
                    2 => new Vector2(112f, 100f),
                    3 => new Vector2(100f, 112f),
                    _ => new Vector2(100f, 88f)
                };
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = spot,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                    Weight = 3f,
                    StartSec = now,
                    EndSec = _arrow1End[world.PlayerSlot],
                    IsMandatory = false
                });
            }

            if (_tetherActive)
            {
                for (var i = 0; i < _spreadCount; i++)
                {
                    var sid = _spreads[i];
                    if (sid == world.Player.EntityId || !world.TryFindActor(sid, out var actor) || actor.IsDead)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(actor.PosXZ, 5f, now, _spreadEndSec, HazardCertainty.AllyOwnedDynamic, sid, AidIdyllicWill, dangerWeight: 2.5f, actionId: AidIdyllicWill));
                }

                if (world.PlayerSlot >= 0 && !_debuffPlayers.Has(world.PlayerSlot))
                {
                    var angle = (world.PlayerSlot & 3) * (MathF.PI * 0.5f);
                    var r = (IsSupport(world.Player.Role) == _supportHasSleep) ? 8f : 16f;
                    var dir = new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = ArenaCenterXZ + dir * r,
                        RadiusYalms = 1.5f,
                        TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                        Weight = 2.5f,
                        StartSec = now,
                        EndSec = _spreadEndSec,
                        IsMandatory = false
                    });
                }
            }
        }
    }

    // =========================================================================
    // 7. P2 Forsaken (Path of Light Towers, Shapes, Baits & All Things Ending)
    // =========================================================================
    private sealed class DmadP2ForsakenComponent : EncounterComponent
    {
        private struct TowerEntry
        {
            public Vector2 PosXZ;
            public float EndSec;
        }

        private struct ConeCast
        {
            public Vector2 Origin;
            public float Facing;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[4];
        private int _towerCount;
        private int _currentSet = 1;
        private int _pathCasts;

        // 0=none, 1=spread, 2=cone, 3=stack
        private readonly byte[] _shapes = new byte[8];
        private readonly ulong[] _shapeEntityIds = new ulong[8];
        private readonly byte[] _shapeKinds = new byte[8];
        private int _shapeCount;
        private readonly ulong[] _clones = new ulong[4];
        private int _cloneCount;
        private byte _endingBait; // 0=none, 1=far (FuturesEnd), 2=close (PastsEnd)
        private bool _endingLocked = true;
        private float _endingEndSec;
        private readonly ConeCast[] _cones = new ConeCast[8];
        private int _coneCount;

        public DmadP2ForsakenComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _towerCount = 0;
            _currentSet = 1;
            _pathCasts = 0;
            Array.Clear(_shapes, 0, 8);
            _shapeCount = 0;
            _cloneCount = 0;
            _endingBait = 0;
            _endingLocked = true;
            _endingEndSec = 0f;
            _coneCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidThePathOfLight);
            sink.RegisterOwnedActionId(AidSpellwave);
            sink.RegisterOwnedActionId(AidFuturesEndCast);
            sink.RegisterOwnedActionId(AidPastsEndCast);
            sink.RegisterOwnedActionId(AidFuturesEndSpread);
            sink.RegisterOwnedActionId(AidPastsEndSpread);
            sink.RegisterOwnedActionId(AidFuturesEndSpread1);
            sink.RegisterOwnedActionId(AidPastsEndSpread1);
            sink.RegisterOwnedActionId(AidAllThingsEnding);
            sink.RegisterOwnedActionId(AidAllThingsEnding1);
            sink.RegisterOwnedHeadmarkerId(IconTowerStack);
            sink.RegisterOwnedHeadmarkerId(IconTowerSpread);
            sink.RegisterOwnedHeadmarkerId(IconTowerCone);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index >= 1 && mapEffect.Index <= 8 && mapEffect.State == 0x00020001u && _towerCount < _towers.Length)
            {
                var angleRad = (180f - (mapEffect.Index - 1) * 45f) * DegToRad;
                var dir = MechanicsMath.DirectionFromFacing(angleRad);
                _towers[_towerCount++] = new TowerEntry
                {
                    PosXZ = ArenaCenterXZ + dir * 8f,
                    EndSec = mapEffect.ObservedAtSec + 10f
                };
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            byte shape = iconId switch
            {
                IconTowerSpread => 1,
                IconTowerCone => 2,
                IconTowerStack => 3,
                _ => 0
            };
            if (shape == 0)
                return;
            var resolvedId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (resolvedId != 0UL)
            {
                var found = false;
                for (var i = 0; i < _shapeCount; i++)
                {
                    if (_shapeEntityIds[i] == resolvedId)
                    {
                        _shapeKinds[i] = shape;
                        found = true;
                        break;
                    }
                }
                if (!found && _shapeCount < _shapeEntityIds.Length)
                {
                    _shapeEntityIds[_shapeCount] = resolvedId;
                    _shapeKinds[_shapeCount] = shape;
                    _shapeCount++;
                }
            }
            if (resolvedId == actor.EntityId && (uint)actor.PartySlot < 8u)
                _shapes[actor.PartySlot] = shape;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidFuturesEndCast:
                    _endingBait = 1;
                    _endingLocked = false;
                    _cloneCount = 0;
                    _endingEndSec = endSec + 2.5f;
                    break;
                case AidPastsEndCast:
                    _endingBait = 2;
                    _endingLocked = false;
                    _cloneCount = 0;
                    _endingEndSec = endSec + 2.5f;
                    break;
                case AidAllThingsEnding:
                case AidAllThingsEnding1:
                    _endingLocked = true;
                    if (_coneCount < _cones.Length)
                    {
                        _cones[_coneCount++] = new ConeCast
                        {
                            Origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            Facing = cast.RotationRad,
                            StartSec = nowSec,
                            EndSec = endSec,
                            ActionId = cast.ActionId
                        };
                    }
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidThePathOfLight:
                    for (var i = _towerCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_towers[i].PosXZ, caster.PosXZ) <= 2.25f)
                        {
                            _towerCount--;
                            _towers[i] = _towers[_towerCount];
                            break;
                        }
                    }
                    _pathCasts++;
                    if (_pathCasts >= 2)
                    {
                        _pathCasts = 0;
                        _currentSet++;
                    }
                    break;
                case AidFuturesEndSpread:
                case AidPastsEndSpread:
                case AidFuturesEndSpread1:
                case AidPastsEndSpread1:
                    if (_cloneCount < _clones.Length)
                        _clones[_cloneCount++] = caster.EntityId;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _coneCount - 1; i >= 0; i--)
            {
                if (now > _cones[i].EndSec + 0.3f)
                {
                    _coneCount--;
                    _cones[i] = _cones[_coneCount];
                }
            }
            if (!_endingLocked && now > _endingEndSec + 3.0f)
            {
                _endingLocked = true;
                _cloneCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_towerCount > 0)
            {
                var slots = default(SlotCandidateBuffer8);
                for (var i = 0; i < _towerCount; i++)
                {
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _towers[i].PosXZ,
                        CoreRadiusYalms = 4f,
                        IsVitalSlot = true
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidThePathOfLight,
                    StageIndex = (byte)Math.Clamp(_currentSet - 1, 0, 7),
                    Mode = SlotAssignmentMode.RoleBalancedPairStack,
                    SlotCount = (byte)_towerCount,
                    Slots = slots,
                    ResolveAtSec = _towers[0].EndSec,
                    AllowedPartyMask = PartyBitMask.All8
                });

                // Resolve pending icon targets to party slots before reading _shapes.
                for (var i = 0; i < _shapeCount; i++)
                {
                    if (world.TryFindPartySlot(_shapeEntityIds[i], out var slot) && (uint)slot < 8u)
                        _shapes[slot] = _shapeKinds[i];
                }

                // Emit active shape baits inside towers (cone/spread/stack).
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (m.IsDead || m.PartySlot < 0 || m.PartySlot >= 8)
                        continue;
                    var inTower = false;
                    for (var t = 0; t < _towerCount; t++)
                    {
                        if (Vector2.DistanceSquared(m.PosXZ, _towers[t].PosXZ) <= 16f)
                        {
                            inTower = true;
                            break;
                        }
                    }
                    if (!inTower)
                        continue;
                    var sh = _shapes[m.PartySlot];
                    if (sh == 1 && m.EntityId != world.Player.EntityId)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, 5f, now, _towers[0].EndSec, HazardCertainty.AllyOwnedDynamic, m.EntityId, AidThePathOfLight, dangerWeight: 2f, actionId: AidThePathOfLight));
                    }
                    else if (sh == 2)
                    {
                        // Cone bait toward closest other player.
                        var bestD = float.MaxValue;
                        var bestPos = ArenaCenterXZ;
                        for (var j = 0; j < world.Party.Length; j++)
                        {
                            var o = world.Party[j];
                            if (o.IsDead || o.EntityId == m.EntityId)
                                continue;
                            var d = Vector2.DistanceSquared(m.PosXZ, o.PosXZ);
                            if (d < bestD)
                            {
                                bestD = d;
                                bestPos = o.PosXZ;
                            }
                        }
                        var f = MechanicsMath.FacingBetween(m.PosXZ, bestPos);
                        sink.SubmitHazard(HazardSpec.Cone(m.PosXZ, f, 40f, 45f * DegToRad, now, _towers[0].EndSec, HazardCertainty.AllyOwnedDynamic, m.EntityId, AidSpellwave, dangerWeight: 2f, actionId: AidSpellwave));
                    }
                }
            }

            if (!_endingLocked && _endingBait != 0)
            {
                for (var c = 0; c < _cloneCount; c++)
                {
                    if (!world.TryFindActor(_clones[c], out var cl))
                        continue;
                    var bestD = float.MaxValue;
                    EncounterActor baiter = default;
                    for (var j = 0; j < world.Party.Length; j++)
                    {
                        var p = world.Party[j];
                        if (p.IsDead)
                            continue;
                        var d = Vector2.DistanceSquared(cl.PosXZ, p.PosXZ);
                        if (d < bestD)
                        {
                            bestD = d;
                            baiter = p;
                        }
                    }
                    if (!baiter.IsValid)
                        continue;
                    var f = MechanicsMath.FacingBetween(cl.PosXZ, baiter.PosXZ);
                    if (_endingBait == 2)
                        f = MechanicsMath.NormalizeSignedAngle(f + MathF.PI);
                    sink.SubmitHazard(HazardSpec.Cone(cl.PosXZ, f, 25f, 90f * DegToRad, now, _endingEndSec, HazardCertainty.AllyOwnedDynamic, baiter.EntityId, AidAllThingsEnding, dangerWeight: 2f, actionId: AidAllThingsEnding));
                }
            }

            for (var i = 0; i < _coneCount; i++)
            {
                ref readonly var c = ref _cones[i];
                sink.SubmitHazard(HazardSpec.Cone(c.Origin, c.Facing, 100f, 90f * DegToRad, c.StartSec, c.EndSec, id: c.ActionId, dangerWeight: 3f, actionId: c.ActionId));
            }
        }
    }

    // =========================================================================
    // 8. P2 Wings of Destruction, Ultimate Embrace & Trine
    // =========================================================================
    private sealed class DmadP2WingsAndTrineComponent : EncounterComponent
    {
        private struct RectAoe
        {
            public uint ActionId;
            public Vector2 Origin;
            public float Facing;
            public float StartSec;
            public float EndSec;
        }

        private readonly RectAoe[] _wings = new RectAoe[4];
        private int _wingCount;
        private bool _wingsTbActive;
        private ulong _wingsTbCasterId;
        private float _wingsTbStartSec;
        private float _wingsTbEndSec;

        private bool _embraceActive;
        private ulong _embraceTargetId;
        private float _embraceEndSec;

        private readonly Vector2[] _trineCenters = new Vector2[36];
        private int _trineCount;
        private int _trineCasts;
        private float _trineStartSec;

        public DmadP2WingsAndTrineComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _wingCount = 0;
            _wingsTbActive = false;
            _embraceActive = false;
            _trineCount = 0;
            _trineCasts = 0;
            _trineStartSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWingsOfDestructionLeft);
            sink.RegisterOwnedActionId(AidWingsOfDestructionRight);
            sink.RegisterOwnedActionId(AidWingsOfDestructionTB);
            sink.RegisterOwnedActionId(AidWingsOfDestructionTB1);
            sink.RegisterOwnedActionId(AidUltimateEmbrace);
            sink.RegisterOwnedActionId(AidTrine);
            sink.RegisterOwnedHeadmarkerId(IconSharedTankBuster);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidYellowTriangle && actor.DataId != OidYellowTriangle1)
                return;
            if (_trineCount + 3 > _trineCenters.Length)
                return;
            const float radius = 5.77350269f;
            const float halfRadius = radius * 0.5f;
            var dir = actor.DataId == OidYellowTriangle ? 1f : -1f;
            var pos = actor.PosXZ;
            if (_trineCount == 0)
                _trineStartSec = nowSec;
            _trineCenters[_trineCount++] = pos + new Vector2(dir * radius, 0f);
            _trineCenters[_trineCount++] = pos + new Vector2(dir * -halfRadius, 5f);
            _trineCenters[_trineCount++] = pos + new Vector2(dir * -halfRadius, -5f);
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            var state = ((uint)param1 << 16) | param2;
            if ((actor.DataId == OidYellowTriangle || actor.DataId == OidYellowTriangle1) && state == AnimTriangleExplosion)
            {
                if (_trineCount >= 3)
                {
                    for (var i = 3; i < _trineCount; i++)
                        _trineCenters[i - 3] = _trineCenters[i];
                    _trineCount -= 3;
                }
                _trineCasts += 3;
                if (_trineCount == 0)
                    _trineCasts = 0;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconSharedTankBuster && targetEntityId != 0UL)
            {
                _embraceActive = true;
                _embraceTargetId = targetEntityId;
                _embraceEndSec = nowSec + 5.0f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            if (cast.ActionId is AidWingsOfDestructionLeft or AidWingsOfDestructionRight)
            {
                if (_wingCount < _wings.Length)
                {
                    _wings[_wingCount++] = new RectAoe
                    {
                        ActionId = cast.ActionId,
                        Origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        Facing = cast.RotationRad,
                        StartSec = nowSec,
                        EndSec = endSec
                    };
                }
            }
            else if (cast.ActionId == AidWingsOfDestructionTB)
            {
                _wingsTbActive = true;
                _wingsTbCasterId = caster.EntityId;
                _wingsTbStartSec = nowSec;
                _wingsTbEndSec = endSec + 0.5f;
            }
            else if (cast.ActionId == AidUltimateEmbrace)
            {
                _embraceActive = true;
                _embraceTargetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.TargetId;
                _embraceEndSec = endSec;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidUltimateEmbrace)
                _embraceActive = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWingsOfDestructionTB1)
                _wingsTbActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _wingCount - 1; i >= 0; i--)
            {
                if (now > _wings[i].EndSec + 0.3f)
                {
                    _wingCount--;
                    _wings[i] = _wings[_wingCount];
                }
            }
            if (_wingsTbActive && now > _wingsTbEndSec + 1.0f)
                _wingsTbActive = false;
            if (_embraceActive && now > _embraceEndSec + 0.5f)
                _embraceActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _wingCount; i++)
            {
                ref readonly var w = ref _wings[i];
                sink.SubmitHazard(HazardSpec.Rect(w.Origin, w.Facing, 80f, 20f, w.StartSec, w.EndSec, id: w.ActionId * 16u + (uint)i, dangerWeight: 3f, actionId: w.ActionId));
            }

            if (_wingsTbActive && world.TryFindActor(_wingsTbCasterId, out var boss))
            {
                EncounterActor closest = default;
                EncounterActor farthest = default;
                var minD = float.MaxValue;
                var maxD = -1f;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var p = world.Party[i];
                    if (p.IsDead)
                        continue;
                    var d = Vector2.DistanceSquared(p.PosXZ, boss.PosXZ);
                    if (d < minD)
                    {
                        minD = d;
                        closest = p;
                    }
                    if (d >= maxD)
                    {
                        maxD = d;
                        farthest = p;
                    }
                }
                if (closest.IsValid && closest.EntityId != world.Player.EntityId)
                    sink.SubmitHazard(HazardSpec.Circle(closest.PosXZ, 7f, _wingsTbStartSec, _wingsTbEndSec, HazardCertainty.AllyOwnedDynamic, closest.EntityId, AidWingsOfDestructionTB1, dangerWeight: 4f, actionId: AidWingsOfDestructionTB1));
                if (farthest.IsValid && farthest.EntityId != closest.EntityId && farthest.EntityId != world.Player.EntityId)
                    sink.SubmitHazard(HazardSpec.Circle(farthest.PosXZ, 7f, _wingsTbStartSec, _wingsTbEndSec, HazardCertainty.AllyOwnedDynamic, farthest.EntityId, AidWingsOfDestructionTB1, dangerWeight: 4f, actionId: AidWingsOfDestructionTB1));
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = boss.EntityId,
                    ActionOrStatusId = AidWingsOfDestructionTB,
                    TriggerAtSec = _wingsTbEndSec,
                    Severity = 5,
                    HintCode = "dmad_wings_tb_near_far",
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_embraceActive && world.TryFindActor(_embraceTargetId, out var tgt) && !tgt.IsDead)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    TargetEntityId = tgt.EntityId,
                    ActionOrStatusId = AidUltimateEmbrace,
                    TriggerAtSec = _embraceEndSec,
                    Severity = 5,
                    HintCode = "dmad_ultimate_embrace_shared",
                    TargetPartyMask = PartyBitMask.All8
                });
                if (world.Player.Role != JobRole.Tank)
                {
                    sink.SubmitHazard(HazardSpec.Circle(tgt.PosXZ, 5f, now, _embraceEndSec, HazardCertainty.AllyOwnedDynamic, tgt.EntityId, AidUltimateEmbrace, dangerWeight: 4f, actionId: AidUltimateEmbrace));
                }
                else if (tgt.EntityId != world.Player.EntityId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = tgt.PosXZ,
                        RadiusYalms = 3.5f,
                        TargetEntityId = tgt.EntityId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = now,
                        EndSec = _embraceEndSec,
                        IsMandatory = true
                    });
                }
            }

            if (_trineCount > 0)
            {
                var currentWave = _trineCasts < 9 ? 9 : _trineCasts < 12 ? 3 : 9;
                var nextWave = _trineCasts < 9 ? 3 : _trineCasts < 12 ? 9 : 0;
                var currCount = Math.Min(currentWave, _trineCount);
                var endNow = MathF.Max(now + 2.5f, _trineStartSec + 4f);
                for (var i = 0; i < currCount; i++)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_trineCenters[i], 6f, now, endNow, id: AidTrine ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: AidTrine));
                }
                var futureEnd = Math.Min(currCount + nextWave, _trineCount);
                for (var i = currCount; i < futureEnd; i++)
                {
                    sink.SubmitFutureHazard(HazardSpec.Circle(_trineCenters[i], 6f, endNow, endNow + 2.5f, id: AidTrine ^ unchecked((uint)(i + 1)), dangerWeight: 2f, actionId: AidTrine));
                }
            }
        }
    }

    // =========================================================================
    // 9. P3 Aero III KB, Decisive Battle, Firewall, KefkaMax, Thunder III, Edict
    // =========================================================================
    private sealed class DmadP3ArenaAndBattleComponent : EncounterComponent
    {
        private bool _aeroKbActive;
        private Vector2 _aeroOrigin;
        private float _aeroStartSec;
        private float _aeroEndSec;

        private ulong _chaosBossId;
        private ulong _exdeathBossId;
        private float _decisiveEndSec;

        // P3 Firewall (EpicHero=4192 vs FatedVillain=4195, FatedHero=4194 vs EpicVillain=4193)
        private readonly byte[] _heroSide = new byte[8]; // 0 none, 1 epic, 2 fated
        private ulong _epicVillainId;
        private ulong _fatedVillainId;
        private ulong _kefkaMaxId;

        private bool _thunderActive;
        private Vector2 _thunderOrigin;
        private float _thunderStartSec;
        private float _thunderEndSec;

        private bool _thunderTbActive;
        private ulong _thunderTbCasterId;
        private float _thunderTbStartSec;
        private float _thunderTbEndSec;
        private int _thunderTbCasts;

        private bool _edictActive;
        private Vector2 _edictOrigin;
        private float _edictFacing;
        private float _edictStartSec;
        private float _edictEndSec;

        private bool _despairActive;
        private Vector2 _despairOrigin;
        private float _despairFacing;
        private float _despairStartSec;
        private float _despairEndSec;

        public DmadP3ArenaAndBattleComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _aeroKbActive = false;
            _chaosBossId = 0UL;
            _exdeathBossId = 0UL;
            Array.Clear(_heroSide, 0, 8);
            _epicVillainId = 0UL;
            _fatedVillainId = 0UL;
            _kefkaMaxId = 0UL;
            _thunderActive = false;
            _thunderTbActive = false;
            _thunderTbCasts = 0;
            _edictActive = false;
            _despairActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAeroIIIAssault);
            sink.RegisterOwnedActionId(AidTheDecisiveBattle);
            sink.RegisterOwnedActionId(AidTheDecisiveBattle1);
            sink.RegisterOwnedActionId(AidThunderIII);
            sink.RegisterOwnedActionId(AidThunderIIITBCast);
            sink.RegisterOwnedActionId(AidThunderIIITB);
            sink.RegisterOwnedActionId(AidDamningEdict);
            sink.RegisterOwnedActionId(AidLookUponMeAndDespairAOE);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            switch (status.StatusId)
            {
                case SidEpicHero:
                    if (actor.PartySlot >= 0 && actor.PartySlot < 8)
                        _heroSide[actor.PartySlot] = 1;
                    break;
                case SidFatedHero:
                    if (actor.PartySlot >= 0 && actor.PartySlot < 8)
                        _heroSide[actor.PartySlot] = 2;
                    break;
                case SidEpicVillain:
                    _epicVillainId = actor.EntityId;
                    break;
                case SidFatedVillain:
                    _fatedVillainId = actor.EntityId;
                    break;
                case SidKefkaMax:
                    _kefkaMaxId = actor.EntityId;
                    break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            switch (status.StatusId)
            {
                case SidEpicHero:
                case SidFatedHero:
                    if (actor.PartySlot >= 0 && actor.PartySlot < 8)
                        _heroSide[actor.PartySlot] = 0;
                    break;
                case SidEpicVillain:
                    if (_epicVillainId == actor.EntityId)
                        _epicVillainId = 0UL;
                    break;
                case SidFatedVillain:
                    if (_fatedVillainId == actor.EntityId)
                        _fatedVillainId = 0UL;
                    break;
                case SidKefkaMax:
                    if (_kefkaMaxId == actor.EntityId)
                        _kefkaMaxId = 0UL;
                    break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidAeroIIIAssault:
                    _aeroKbActive = true;
                    _aeroOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _aeroStartSec = nowSec;
                    _aeroEndSec = endSec;
                    break;
                case AidTheDecisiveBattle:
                    _chaosBossId = caster.EntityId;
                    _decisiveEndSec = endSec;
                    break;
                case AidTheDecisiveBattle1:
                    _exdeathBossId = caster.EntityId;
                    _decisiveEndSec = endSec;
                    break;
                case AidThunderIII:
                    _thunderActive = true;
                    _thunderOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _thunderStartSec = nowSec;
                    _thunderEndSec = endSec;
                    break;
                case AidThunderIIITBCast:
                    _thunderTbActive = true;
                    _thunderTbCasterId = caster.EntityId;
                    _thunderTbStartSec = nowSec;
                    _thunderTbEndSec = endSec;
                    _thunderTbCasts = 0;
                    break;
                case AidDamningEdict:
                    _edictActive = true;
                    _edictOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _edictFacing = cast.RotationRad;
                    _edictStartSec = nowSec;
                    _edictEndSec = endSec;
                    break;
                case AidLookUponMeAndDespairAOE:
                    _despairActive = true;
                    _despairOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _despairFacing = cast.RotationRad;
                    _despairStartSec = nowSec;
                    _despairEndSec = endSec;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidAeroIIIAssault:
                    _aeroKbActive = false;
                    break;
                case AidTheDecisiveBattle:
                case AidTheDecisiveBattle1:
                    _chaosBossId = 0UL;
                    _exdeathBossId = 0UL;
                    break;
                case AidThunderIII:
                    _thunderActive = false;
                    break;
                case AidDamningEdict:
                    _edictActive = false;
                    break;
                case AidLookUponMeAndDespairAOE:
                    _despairActive = false;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidThunderIIITB)
            {
                _thunderTbCasts++;
                if (_thunderTbCasts >= 2)
                    _thunderTbActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_aeroKbActive && now > _aeroEndSec + 0.5f)
                _aeroKbActive = false;
            if (_thunderActive && now > _thunderEndSec + 0.5f)
                _thunderActive = false;
            if (_thunderTbActive && now > _thunderTbEndSec + 3.0f)
                _thunderTbActive = false;
            if (_edictActive && now > _edictEndSec + 0.5f)
                _edictActive = false;
            if (_despairActive && now > _despairEndSec + 0.5f)
                _despairActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_aeroKbActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _aeroOrigin,
                    DistanceYalms = 15f,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    StartSec = _aeroStartSec,
                    EndSec = _aeroEndSec,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_chaosBossId != 0UL && _exdeathBossId != 0UL &&
                world.TryFindActor(_chaosBossId, out var chaos) && world.TryFindActor(_exdeathBossId, out var exdeath))
            {
                var targetChaos = world.Player.PartyPosition is PartyPosition.MT or PartyPosition.H1 or PartyPosition.D1 or PartyPosition.D2;
                var anchor = targetChaos ? chaos.PosXZ : exdeath.PosXZ;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = anchor,
                    RadiusYalms = 2f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 3f,
                    StartSec = world.NowSec,
                    EndSec = _decisiveEndSec,
                    IsMandatory = false
                });
            }

            // P3 Firewall: mark opposing boss forbidden for each player.
            if (world.PlayerSlot >= 0 && world.PlayerSlot < 8)
            {
                var side = _heroSide[world.PlayerSlot];
                var forbiddenId = side == 1 ? _fatedVillainId : side == 2 ? _epicVillainId : 0UL;
                if (forbiddenId != 0UL)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = forbiddenId,
                        DataId = side == 1 ? OidExdeath : OidChaos,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = 100,
                        ReasonCode = "dmad_p3_firewall_invincible"
                    });
                }
            }

            if (_kefkaMaxId != 0UL && world.TryFindActor(_kefkaMaxId, out var kefkaMax))
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = SidKefkaMax,
                    Kind = RadarMarkerKind.Landmark,
                    PosXZ = kefkaMax.PosXZ - MechanicsMath.DirectionFromFacing(kefkaMax.FacingRad) * 20f,
                    RadiusYalms = 2.5f,
                    Label = "KEFKA_MAX",
                    ExpiresAtSec = world.NowSec + 1f
                });
            }

            if (_thunderActive)
                sink.SubmitHazard(HazardSpec.Circle(_thunderOrigin, 15f, _thunderStartSec, _thunderEndSec, id: AidThunderIII, dangerWeight: 3f, actionId: AidThunderIII));

            if (_thunderTbActive && world.TryFindActor(_thunderTbCasterId, out var ex))
            {
                var bestD = float.MaxValue;
                EncounterActor closest = default;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var p = world.Party[i];
                    if (p.IsDead)
                        continue;
                    var d = Vector2.DistanceSquared(p.PosXZ, ex.PosXZ);
                    if (d < bestD)
                    {
                        bestD = d;
                        closest = p;
                    }
                }
                if (closest.IsValid)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        SourceEntityId = ex.EntityId,
                        TargetEntityId = closest.EntityId,
                        ActionOrStatusId = AidThunderIIITB,
                        TriggerAtSec = _thunderTbEndSec,
                        Severity = 5,
                        HintCode = "dmad_thunder_iii_tb",
                        TargetPartyMask = PartyBitMask.All8
                    });
                    if (closest.EntityId != world.Player.EntityId)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(closest.PosXZ, 5f, _thunderTbStartSec, _thunderTbEndSec, HazardCertainty.AllyOwnedDynamic, closest.EntityId, AidThunderIIITB, dangerWeight: 4f, actionId: AidThunderIIITB));
                    }
                }
            }

            if (_edictActive)
                sink.SubmitHazard(HazardSpec.Rect(_edictOrigin, _edictFacing, 60f, 40f, _edictStartSec, _edictEndSec, id: AidDamningEdict, dangerWeight: 3f, actionId: AidDamningEdict));
            if (_despairActive)
                sink.SubmitHazard(HazardSpec.Rect(_despairOrigin, _despairFacing, 100f, 8f, _despairStartSec, _despairEndSec, id: AidLookUponMeAndDespairAOE, dangerWeight: 3f, actionId: AidLookUponMeAndDespairAOE));
        }
    }

    // =========================================================================
    // 10. P3 Crystals (Water/Fire/Wind), Umbra Smash & Longitudinal/Latitudinal
    // =========================================================================
    private sealed class DmadP3CrystalsAndImplosionComponent : EncounterComponent
    {
        private struct ConeStep
        {
            public Vector2 Origin;
            public float Facing;
            public float StartSec;
            public float EndSec;
        }

        private readonly ConeStep[] _implosions = new ConeStep[8];
        private int _implosionCount;

        private ulong _fireCrystalId;
        private ulong _waterCrystalId;
        private ulong _windCrystalId;
        private Vector2 _firePos;
        private Vector2 _waterPos;
        private Vector2 _windPos;
        private int _crystalCount;
        private byte _nextElement; // 0 none, 1 water, 2 fire, 3 wind
        private float _entropyEnd;
        private float _fluidEnd;
        private PartyBitMask _entropyMask;
        private PartyBitMask _fluidMask;

        private bool _umbraStarted;
        private float _umbraEndSec;

        public DmadP3CrystalsAndImplosionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _implosionCount = 0;
            _fireCrystalId = 0UL;
            _waterCrystalId = 0UL;
            _windCrystalId = 0UL;
            _crystalCount = 0;
            _nextElement = 0;
            _entropyEnd = 0f;
            _fluidEnd = 0f;
            _entropyMask = PartyBitMask.Empty;
            _fluidMask = PartyBitMask.Empty;
            _umbraStarted = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLongitudinalImplosion);
            sink.RegisterOwnedActionId(AidLatitudinalImplosion);
            sink.RegisterOwnedActionId(AidShockwave);
            sink.RegisterOwnedActionId(AidTsunami);
            sink.RegisterOwnedActionId(AidStraySpray);
            sink.RegisterOwnedActionId(AidInferno);
            sink.RegisterOwnedActionId(AidStrayFlames);
            sink.RegisterOwnedActionId(AidUmbraSmash);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidFireP3)
            {
                _fireCrystalId = actor.EntityId;
                _firePos = actor.PosXZ;
                _crystalCount++;
            }
            else if (actor.DataId == OidWaterP3)
            {
                _waterCrystalId = actor.EntityId;
                _waterPos = actor.PosXZ;
                _crystalCount++;
            }
            else if (actor.DataId == OidWindP3)
            {
                _windCrystalId = actor.EntityId;
                _windPos = actor.PosXZ;
                _crystalCount++;
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidFireP3)
            {
                _fireCrystalId = 0UL;
                _crystalCount = Math.Max(0, _crystalCount - 1);
                _nextElement = _crystalCount == 1 ? (byte)3 : (byte)1;
            }
            else if (actor.DataId == OidWaterP3)
            {
                _waterCrystalId = 0UL;
                _crystalCount = Math.Max(0, _crystalCount - 1);
                _nextElement = _crystalCount == 1 ? (byte)3 : (byte)2;
            }
            else if (actor.DataId == OidWindP3)
            {
                _windCrystalId = 0UL;
                _crystalCount = Math.Max(0, _crystalCount - 1);
                _nextElement = 0;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0)
                return;
            if (status.StatusId == SidDynamicFluid)
            {
                _fluidMask = _fluidMask.With(actor.PartySlot);
                _fluidEnd = nowSec + MathF.Max(0.5f, status.RemainingSec);
                if (_nextElement == 0 && (_entropyEnd == 0f || _fluidEnd < _entropyEnd))
                    _nextElement = 1;
            }
            else if (status.StatusId == SidEntropy)
            {
                _entropyMask = _entropyMask.With(actor.PartySlot);
                _entropyEnd = nowSec + MathF.Max(0.5f, status.RemainingSec);
                if (_nextElement == 0 && (_fluidEnd == 0f || _entropyEnd < _fluidEnd))
                    _nextElement = 2;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0)
                return;
            if (status.StatusId == SidDynamicFluid)
                _fluidMask = _fluidMask.Without(actor.PartySlot);
            else if (status.StatusId == SidEntropy)
                _entropyMask = _entropyMask.Without(actor.PartySlot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.8f;
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            if (cast.ActionId == AidLongitudinalImplosion && _implosionCount + 4 <= _implosions.Length)
            {
                _implosions[_implosionCount++] = new ConeStep { Origin = origin, Facing = cast.RotationRad, StartSec = nowSec, EndSec = endSec };
                _implosions[_implosionCount++] = new ConeStep { Origin = origin, Facing = cast.RotationRad + MathF.PI, StartSec = nowSec, EndSec = endSec };
                _implosions[_implosionCount++] = new ConeStep { Origin = origin, Facing = cast.RotationRad + MathF.PI * 0.5f, StartSec = endSec, EndSec = endSec + 2.5f };
                _implosions[_implosionCount++] = new ConeStep { Origin = origin, Facing = cast.RotationRad - MathF.PI * 0.5f, StartSec = endSec, EndSec = endSec + 2.5f };
            }
            else if (cast.ActionId == AidLatitudinalImplosion && _implosionCount + 4 <= _implosions.Length)
            {
                _implosions[_implosionCount++] = new ConeStep { Origin = origin, Facing = cast.RotationRad + MathF.PI * 0.5f, StartSec = nowSec, EndSec = endSec };
                _implosions[_implosionCount++] = new ConeStep { Origin = origin, Facing = cast.RotationRad - MathF.PI * 0.5f, StartSec = nowSec, EndSec = endSec };
                _implosions[_implosionCount++] = new ConeStep { Origin = origin, Facing = cast.RotationRad, StartSec = endSec, EndSec = endSec + 2.5f };
                _implosions[_implosionCount++] = new ConeStep { Origin = origin, Facing = cast.RotationRad + MathF.PI, StartSec = endSec, EndSec = endSec + 2.5f };
            }
            else if (cast.ActionId == AidUmbraSmash)
            {
                _umbraStarted = true;
                _umbraEndSec = endSec;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidShockwave && _implosionCount > 0)
            {
                for (var i = 1; i < _implosionCount; i++)
                    _implosions[i - 1] = _implosions[i];
                _implosionCount--;
            }
            else if (cast.ActionId == AidUmbraSmash)
            {
                _umbraStarted = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _implosionCount - 1; i >= 0; i--)
            {
                if (now > _implosions[i].EndSec + 0.5f)
                {
                    _implosionCount--;
                    _implosions[i] = _implosions[_implosionCount];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            var currentCount = Math.Min(2, _implosionCount);
            for (var i = 0; i < currentCount; i++)
            {
                ref readonly var c = ref _implosions[i];
                sink.SubmitHazard(HazardSpec.Cone(c.Origin, c.Facing, 40f, 45f * DegToRad, c.StartSec, c.EndSec, id: AidShockwave ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: AidShockwave));
            }
            for (var i = currentCount; i < Math.Min(4, _implosionCount); i++)
            {
                ref readonly var c = ref _implosions[i];
                sink.SubmitFutureHazard(HazardSpec.Cone(c.Origin, c.Facing, 40f, 45f * DegToRad, c.StartSec, c.EndSec, id: AidShockwave ^ unchecked((uint)(i + 1)), dangerWeight: 2f, actionId: AidShockwave));
            }

            if (_nextElement == 1 && _waterCrystalId != 0UL)
            {
                EmitCrystalElement(world, sink, _waterPos, _fluidMask, _fluidEnd, isWater: true);
            }
            else if (_nextElement == 2 && _fireCrystalId != 0UL)
            {
                EmitCrystalElement(world, sink, _firePos, _entropyMask, _entropyEnd, isWater: false);
            }
            else if (_nextElement == 3 && !_umbraStarted && _windCrystalId != 0UL)
            {
                var dir = MechanicsMath.NormalizeOrDefault(_windPos - ArenaCenterXZ, new Vector2(0f, -1f));
                var baitSpot = ClampToArena(ArenaCenterXZ - dir * 19f, 1.0f);
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = AidUmbraSmash,
                    Kind = RadarMarkerKind.Waypoint,
                    PosXZ = baitSpot,
                    RadiusYalms = 1.5f,
                    Label = "UMBRA_BAIT",
                    ExpiresAtSec = now + 2f
                });
            }
        }

        private static void EmitCrystalElement(in EncounterWorldView world, IMechanicSink sink, Vector2 crystalPos, PartyBitMask debuffMask, float endSec, bool isWater)
        {
            var now = world.NowSec;
            var hitEnd = endSec > now ? endSec : now + 4f;
            for (var i = 0; i < world.Party.Length; i++)
            {
                var p = world.Party[i];
                if (p.IsDead || p.EntityId == world.Player.EntityId || p.PartySlot < 0)
                    continue;
                if (debuffMask.Has(p.PartySlot))
                {
                    if (isWater)
                        sink.SubmitHazard(HazardSpec.Donut(p.PosXZ, 4f, 10f, now, hitEnd, HazardCertainty.AllyOwnedDynamic, p.EntityId, AidStraySpray ^ unchecked((uint)(i + 1)), dangerWeight: 2.5f, actionId: AidStraySpray));
                    else
                        sink.SubmitHazard(HazardSpec.Circle(p.PosXZ, 5f, now, hitEnd, HazardCertainty.AllyOwnedDynamic, p.EntityId, AidStrayFlames ^ unchecked((uint)(i + 1)), dangerWeight: 2.5f, actionId: AidStrayFlames));
                }
            }

            // Proximity bait marker on crystal itself.
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = isWater ? OidWaterP3 : OidFireP3,
                Kind = RadarMarkerKind.CircleRing,
                PosXZ = crystalPos,
                RadiusYalms = 1.5f,
                Label = isWater ? "WATER_CRYSTAL" : "FIRE_CRYSTAL",
                ExpiresAtSec = now + 1f
            });
        }
    }

    // =========================================================================
    // 11. P3 Ultima Blaster Limit Cut + Vacuum Wave (Headwind/Tailwind) + Cyclone
    // =========================================================================
    private sealed class DmadP3UltimaBlasterAndWindComponent : EncounterComponent
    {
        private Vector2 _startPos;
        private bool _hasStart;
        private float _stepAngleRad;
        private readonly int[] _orbNumbers = new int[8];
        private readonly float[] _orbEndSec = new float[8];
        private readonly ulong[] _orbEntityIds = new ulong[8];
        private readonly float[] _orbEndSecByNum = new float[8];
        private bool _lcActive;
        private int _lcCasts;

        private readonly byte[] _windDir = new byte[8]; // 0 none, 1 headwind, 2 tailwind
        private bool _vacuumActive;
        private Vector2 _vacuumOrigin;
        private float _vacuumStartSec;
        private float _vacuumEndSec;

        public DmadP3UltimaBlasterAndWindComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _hasStart = false;
            _stepAngleRad = 0f;
            for (var i = 0; i < 8; i++)
            {
                _orbNumbers[i] = -1;
                _orbEndSec[i] = 0f;
                _orbEntityIds[i] = 0UL;
                _orbEndSecByNum[i] = 0f;
                _windDir[i] = 0;
            }
            _lcActive = false;
            _lcCasts = 0;
            _vacuumActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidUltimaBlaster);
            sink.RegisterOwnedActionId(AidUltimaBlasterBait);
            sink.RegisterOwnedActionId(AidVacuumWave);
            sink.RegisterOwnedActionId(AidCyclone);
            sink.RegisterOwnedHeadmarkerId(IconOrbNumber1);
            sink.RegisterOwnedHeadmarkerId(IconOrbNumber2);
            sink.RegisterOwnedHeadmarkerId(IconOrbNumber3);
            sink.RegisterOwnedHeadmarkerId(IconOrbNumber4);
            sink.RegisterOwnedHeadmarkerId(IconOrbNumber5);
            sink.RegisterOwnedHeadmarkerId(IconOrbNumber6);
            sink.RegisterOwnedHeadmarkerId(IconOrbNumber7);
            sink.RegisterOwnedHeadmarkerId(IconOrbNumber8);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var num = iconId switch
            {
                IconOrbNumber1 => 0,
                IconOrbNumber2 => 1,
                IconOrbNumber3 => 2,
                IconOrbNumber4 => 3,
                IconOrbNumber5 => 4,
                IconOrbNumber6 => 5,
                IconOrbNumber7 => 6,
                IconOrbNumber8 => 7,
                _ => -1
            };
            if (num >= 0)
            {
                var endSec = nowSec + 12.1f + 0.2f * num;
                var resolvedId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                if (resolvedId != 0UL)
                {
                    _orbEntityIds[num] = resolvedId;
                    _orbEndSecByNum[num] = endSec;
                    _lcActive = true;
                }
                if (resolvedId == actor.EntityId && (uint)actor.PartySlot < 8u)
                {
                    _orbNumbers[actor.PartySlot] = num;
                    _orbEndSec[actor.PartySlot] = endSec;
                    _lcActive = true;
                }
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            if (status.StatusId == SidHeadwind)
                _windDir[actor.PartySlot] = 1;
            else if (status.StatusId == SidTailwind)
                _windDir[actor.PartySlot] = 2;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            if (status.StatusId is SidHeadwind or SidTailwind)
                _windDir[actor.PartySlot] = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidVacuumWave)
            {
                _vacuumActive = true;
                _vacuumOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _vacuumStartSec = nowSec;
                _vacuumEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidUltimaBlaster)
            {
                if (!_hasStart)
                {
                    _hasStart = true;
                    _startPos = caster.PosXZ;
                }
                else if (_stepAngleRad == 0f)
                {
                    var d1 = _startPos - ArenaCenterXZ;
                    var d2 = caster.PosXZ - ArenaCenterXZ;
                    _stepAngleRad = Vector2.Dot(OrthoL(d1), d2) > 0f ? -45f * DegToRad : 45f * DegToRad;
                }
            }
            else if (cast.ActionId == AidUltimaBlasterBait)
            {
                _lcCasts++;
                if (_lcCasts >= 8)
                {
                    _lcActive = false;
                    _lcCasts = 0;
                }
            }
            else if (cast.ActionId == AidVacuumWave)
            {
                _vacuumActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_vacuumActive && world.NowSec > _vacuumEndSec + 0.5f)
                _vacuumActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_lcActive && _hasStart && _stepAngleRad != 0f)
            {
                for (var num = 0; num < 8; num++)
                {
                    var eid = _orbEntityIds[num];
                    if (eid != 0UL && world.TryFindPartySlot(eid, out var slot) && (uint)slot < 8u)
                    {
                        _orbNumbers[slot] = num;
                        _orbEndSec[slot] = _orbEndSecByNum[num];
                    }
                }
                var rel = _startPos - ArenaCenterXZ;
                for (var s = 0; s < 8; s++)
                {
                    var num = _orbNumbers[s];
                    if (num < _lcCasts || num < 0)
                        continue;
                    if (!world.TryGetPartyMember(s, out var m) || m.IsDead)
                        continue;
                    var srcPos = ArenaCenterXZ + RotateVec(rel, _stepAngleRad * num);
                    if (s == world.PlayerSlot)
                    {
                        var dir = MechanicsMath.NormalizeOrDefault(ArenaCenterXZ - srcPos, new Vector2(0f, -1f));
                        var safeSpot = ArenaCenterXZ + RotateVec(dir, _stepAngleRad * 0.5f) * 19f;
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = safeSpot,
                            RadiusYalms = 1.25f,
                            TargetPartyMask = PartyBitMask.FromSlot(s),
                            Weight = 4f,
                            StartSec = now,
                            EndSec = _orbEndSec[s],
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var f = MechanicsMath.FacingBetween(srcPos, m.PosXZ);
                        sink.SubmitHazard(HazardSpec.Rect(srcPos, f, 100f, 3f, now, _orbEndSec[s], certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: m.EntityId, id: HazardSpec.InstanceId(AidUltimaBlasterBait, m.EntityId), dangerWeight: 2.5f, actionId: AidUltimaBlasterBait));
                    }
                }
            }

            if (_vacuumActive)
            {
                var dist = 20f;
                if (world.PlayerSlot >= 0 && world.PlayerSlot < 8 && _windDir[world.PlayerSlot] != 0)
                {
                    var w = _windDir[world.PlayerSlot];
                    var toSrc = MechanicsMath.NormalizeOrDefault(_vacuumOrigin - world.Player.PosXZ, new Vector2(0f, -1f));
                    var safeDir = w == 1 ? -toSrc : toSrc;
                    var rel = Vector2.Dot(safeDir, MechanicsMath.DirectionFromFacing(world.Player.FacingRad));
                    dist = rel > 0.7071f ? 10f : rel < -0.7071f ? 40f : 20f;

                    var unsafeFacing = MechanicsMath.FacingFromDirection(-safeDir);
                    sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                    {
                        CenterAngleRad = unsafeFacing,
                        HalfAngleRad = 135f * DegToRad,
                        ActivateAtSec = _vacuumEndSec - 1.5f,
                        ExpireAtSec = _vacuumEndSec
                    });
                }

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _vacuumOrigin,
                    DistanceYalms = dist,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    StartSec = _vacuumStartSec,
                    EndSec = _vacuumEndSec,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            // Cyclone stack on players holding Headwind/Tailwind.
            for (var s = 0; s < 8; s++)
            {
                if (_windDir[s] != 0 && world.TryGetPartyMember(s, out var m) && !m.IsDead && m.EntityId != world.Player.EntityId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = m.PosXZ,
                        RadiusYalms = 5.0f,
                        TargetEntityId = m.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 2.0f,
                        StartSec = now,
                        EndSec = now + 4f,
                        IsMandatory = false
                    });
                    break;
                }
            }
        }
    }

    // =========================================================================
    // 12. P3 Slap Happy + Black Hole Voidzones & Nothingness Tethers
    // =========================================================================
    private sealed class DmadP3HandsAndBlackHoleComponent : EncounterComponent
    {
        private struct HandAoe
        {
            public Vector2 Center;
            public float Radius;
            public float StartSec;
            public float EndSec;
        }

        private struct BlackHoleTetherEntry
        {
            public ulong BlackHoleId;
            public Vector2 Origin;
            public ulong TargetId;
            public float ExpireAtSec;
        }

        private readonly HandAoe[] _hands = new HandAoe[8];
        private int _handCount;
        private bool _slapBaitActive;
        private bool _slapRoleStack;
        private float _slapEndSec;

        private readonly Vector2[] _bhVoidzones = new Vector2[12];
        private readonly ulong[] _bhIds = new ulong[12];
        private int _bhCount;
        private readonly BlackHoleTetherEntry[] _tethers = new BlackHoleTetherEntry[8];
        private int _tetherCount;
        private readonly byte[] _lineOrder = new byte[8];
        private readonly bool[] _accretion = new bool[8];

        public DmadP3HandsAndBlackHoleComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _handCount = 0;
            _slapBaitActive = false;
            _slapRoleStack = false;
            _bhCount = 0;
            _tetherCount = 0;
            Array.Clear(_lineOrder, 0, 8);
            Array.Clear(_accretion, 0, 8);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSlapHappyRightHand);
            sink.RegisterOwnedActionId(AidSlapHappyLeftHand);
            sink.RegisterOwnedActionId(AidSlapHappyBigAOE);
            sink.RegisterOwnedActionId(AidSlapHappySmallAOE);
            sink.RegisterOwnedActionId(AidSlapHappyShockingImpactStack);
            sink.RegisterOwnedActionId(AidSlapHappyShockwaveRole);
            sink.RegisterOwnedActionId(AidBlackHole);
            sink.RegisterOwnedActionId(AidNothingness);
            sink.RegisterOwnedTetherId(TetherBlackHole);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidBlackHole &&
                !actor.IsDead &&
                (actor.RenderFlags & 0x800u) == 0u &&
                (actor.PosXZ - ArenaCenterXZ).LengthSquared() <= 900f &&
                _bhCount < _bhVoidzones.Length)
            {
                _bhIds[_bhCount] = actor.EntityId;
                _bhVoidzones[_bhCount] = actor.PosXZ;
                _bhCount++;
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidBlackHole)
            {
                for (var i = _bhCount - 1; i >= 0; i--)
                {
                    if (_bhIds[i] == actor.EntityId)
                    {
                        _bhCount--;
                        _bhIds[i] = _bhIds[_bhCount];
                        _bhVoidzones[i] = _bhVoidzones[_bhCount];
                    }
                }
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            switch (status.StatusId)
            {
                case SidFirstInLine: _lineOrder[actor.PartySlot] = 1; break;
                case SidSecondInLine: _lineOrder[actor.PartySlot] = 2; break;
                case SidThirdInLine: _lineOrder[actor.PartySlot] = 3; break;
                case SidAccretion: _accretion[actor.PartySlot] = true; break;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherBlackHole)
                return;
            for (var i = 0; i < _tetherCount; i++)
            {
                if (_tethers[i].BlackHoleId == source.EntityId)
                {
                    _tethers[i].TargetId = tether.TargetEntityId;
                    _tethers[i].Origin = source.PosXZ;
                    _tethers[i].ExpireAtSec = 0f;
                    return;
                }
            }
            if (_tetherCount < _tethers.Length)
            {
                _tethers[_tetherCount++] = new BlackHoleTetherEntry
                {
                    BlackHoleId = source.EntityId,
                    Origin = source.PosXZ,
                    TargetId = tether.TargetEntityId,
                    ExpireAtSec = 0f
                };
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherBlackHole)
                return;
            for (var i = _tetherCount - 1; i >= 0; i--)
            {
                if (_tethers[i].BlackHoleId == source.EntityId && _tethers[i].ExpireAtSec <= 0f)
                    _tethers[i].ExpireAtSec = nowSec + 0.5f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            if ((cast.ActionId == AidSlapHappyRightHand || cast.ActionId == AidSlapHappyLeftHand) && _handCount + 4 <= _hands.Length)
            {
                var fwd = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                var side = cast.ActionId == AidSlapHappyRightHand ? OrthoR(fwd) * 10f : OrthoL(fwd) * 10f;
                var p1 = OrthoR(side);
                var p2 = OrthoL(side);
                _hands[_handCount++] = new HandAoe { Center = ArenaCenterXZ + side + p1, Radius = 13f, StartSec = nowSec, EndSec = endSec };
                _hands[_handCount++] = new HandAoe { Center = ArenaCenterXZ + side, Radius = 13f, StartSec = nowSec, EndSec = endSec };
                _hands[_handCount++] = new HandAoe { Center = ArenaCenterXZ + side + p2, Radius = 13f, StartSec = nowSec, EndSec = endSec };
                _hands[_handCount++] = new HandAoe { Center = ArenaCenterXZ, Radius = 6f, StartSec = nowSec, EndSec = endSec + 1.5f };
                _slapBaitActive = true;
                _slapRoleStack = cast.ActionId == AidSlapHappyLeftHand;
                _slapEndSec = endSec;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidSlapHappyBigAOE or AidSlapHappySmallAOE)
            {
                if (_handCount > 0)
                {
                    for (var i = 1; i < _handCount; i++)
                        _hands[i - 1] = _hands[i];
                    _handCount--;
                }
            }
            else if (cast.ActionId is AidSlapHappyShockingImpactStack or AidSlapHappyShockwaveRole)
            {
                _slapBaitActive = false;
            }
            else if (cast.ActionId == AidNothingness)
            {
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (_tethers[i].BlackHoleId == caster.EntityId
                        || (cast.TargetEntityId != 0UL && _tethers[i].TargetId == cast.TargetEntityId))
                    {
                        _tetherCount--;
                        _tethers[i] = _tethers[_tetherCount];
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _tetherCount - 1; i >= 0; i--)
            {
                if (_tethers[i].ExpireAtSec > 0f && now > _tethers[i].ExpireAtSec)
                {
                    _tetherCount--;
                    _tethers[i] = _tethers[_tetherCount];
                }
            }
            for (var i = _handCount - 1; i >= 0; i--)
            {
                if (now > _hands[i].EndSec + 0.5f)
                {
                    _handCount--;
                    _hands[i] = _hands[_handCount];
                }
            }
            if (_slapBaitActive && now > _slapEndSec + 0.5f)
                _slapBaitActive = false;
            for (var i = _bhCount - 1; i >= 0; i--)
            {
                if (world.TryFindActor(_bhIds[i], out var bh) &&
                    !bh.IsDead &&
                    (bh.RenderFlags & 0x800u) == 0u &&
                    (bh.PosXZ - ArenaCenterXZ).LengthSquared() <= 900f)
                {
                    _bhVoidzones[i] = bh.PosXZ;
                }
                else
                {
                    _bhCount--;
                    _bhIds[i] = _bhIds[_bhCount];
                    _bhVoidzones[i] = _bhVoidzones[_bhCount];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _handCount; i++)
            {
                ref readonly var h = ref _hands[i];
                sink.SubmitHazard(HazardSpec.Circle(h.Center, h.Radius, h.StartSec, h.EndSec, id: AidSlapHappyBigAOE ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: AidSlapHappyBigAOE));
            }
            if (_slapBaitActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = _slapRoleStack ? AidSlapHappyShockwaveRole : AidSlapHappyShockingImpactStack,
                    TriggerAtSec = _slapEndSec,
                    Severity = 3,
                    HintCode = _slapRoleStack ? "dmad_slap_role_stacks" : "dmad_slap_party_stack",
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            for (var i = 0; i < _bhCount; i++)
            {
                if (world.TryFindActor(_bhIds[i], out var bh) &&
                    !bh.IsDead &&
                    (bh.RenderFlags & 0x800u) == 0u &&
                    (bh.PosXZ - ArenaCenterXZ).LengthSquared() <= 900f)
                {
                    sink.SubmitHazard(HazardSpec.Circle(bh.PosXZ, 2f, now, now + 4f, id: OidBlackHole ^ unchecked((uint)bh.EntityId), dangerWeight: 3f, actionId: AidBlackHole));
                }
            }

            for (var i = 0; i < _tetherCount; i++)
            {
                ref readonly var t = ref _tethers[i];
                if (!world.TryFindActor(t.TargetId, out var tgt) || tgt.IsDead)
                    continue;
                if (t.TargetId != world.Player.EntityId)
                {
                    var f = MechanicsMath.FacingBetween(t.Origin, tgt.PosXZ);
                    var endSec = t.ExpireAtSec > 0f ? MathF.Max(now + 0.05f, t.ExpireAtSec) : now + 3f;
                    sink.SubmitHazard(HazardSpec.Rect(t.Origin, f, 125f, 3f, now, endSec, certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: t.TargetId, id: AidNothingness ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: AidNothingness));
                }
            }
        }
    }

    // =========================================================================
    // 13. P3 Blizzard III Baits/Move, KnockDown, BigBang & Stomp-a-Mole Towers
    // =========================================================================
    private sealed class DmadP3BlizzardKnockDownMoleComponent : EncounterComponent
    {
        private struct PuddleCast
        {
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly PuddleCast[] _blizzards = new PuddleCast[16];
        private int _blizzardCount;
        private bool _moveActive;
        private float _moveStartSec;
        private float _moveEndSec;

        private bool _kdActive;
        private ulong _kdTargetId;
        private JobRole _kdRole;
        private float _kdEndSec;
        private readonly Vector2[] _bigBangLocs = new Vector2[4];
        private int _bigBangCount;
        private bool _bigBangActive;
        private float _bigBangStartSec;
        private float _bigBangEndSec;

        private readonly Vector2[] _moleTowers = new Vector2[4];
        private readonly PartyBitMask[] _moleForbidden = new PartyBitMask[4];
        private int _moleCount;
        private int _moleCasts;
        private float _moleEndSec;

        public DmadP3BlizzardKnockDownMoleComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _blizzardCount = 0;
            _moveActive = false;
            _kdActive = false;
            _kdTargetId = 0UL;
            _kdRole = JobRole.None;
            _bigBangCount = 0;
            _bigBangActive = false;
            _moleCount = 0;
            _moleCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBlizzardIIICast);
            sink.RegisterOwnedActionId(AidBlizzardIIIBaitCast);
            sink.RegisterOwnedActionId(AidBlizzardIIIRaidwide);
            sink.RegisterOwnedActionId(AidKnockDownCast);
            sink.RegisterOwnedActionId(AidKnockDown);
            sink.RegisterOwnedActionId(AidBigBangCast);
            sink.RegisterOwnedActionId(AidBigBang);
            sink.RegisterOwnedActionId(AidStompAMoleCast);
            sink.RegisterOwnedActionId(AidStompAMoleTower);
            sink.RegisterOwnedHeadmarkerId(IconStackShare);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconStackShare && targetEntityId != 0UL)
            {
                _kdActive = true;
                _kdTargetId = targetEntityId;
                _kdEndSec = nowSec + 5.1f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            switch (cast.ActionId)
            {
                case AidBlizzardIIIBaitCast:
                    if (_blizzardCount < _blizzards.Length)
                    {
                        _blizzards[_blizzardCount++] = new PuddleCast
                        {
                            PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            StartSec = nowSec,
                            EndSec = endSec
                        };
                    }
                    break;
                case AidBlizzardIIIRaidwide:
                    _moveActive = true;
                    _moveStartSec = nowSec;
                    _moveEndSec = endSec;
                    break;
                case AidBigBangCast:
                    _bigBangActive = true;
                    _bigBangStartSec = nowSec;
                    _bigBangEndSec = endSec;
                    break;
                case AidStompAMoleCast:
                    var fwd = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                    var left = OrthoL(fwd) * 10f;
                    var right = OrthoR(fwd) * 10f;
                    _moleTowers[0] = caster.PosXZ + left;
                    _moleTowers[1] = caster.PosXZ + right;
                    _moleTowers[2] = caster.PosXZ + left;
                    _moleTowers[3] = caster.PosXZ + right;
                    _moleCount = 4;
                    _moleCasts = 0;
                    _moleEndSec = endSec + 1.5f;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlizzardIIIRaidwide)
                _moveActive = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidKnockDown:
                    _kdActive = false;
                    if (_bigBangCount < _bigBangLocs.Length)
                        _bigBangLocs[_bigBangCount++] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    break;
                case AidBigBang:
                    if (_bigBangCount > 0)
                    {
                        for (var i = 1; i < _bigBangCount; i++)
                            _bigBangLocs[i - 1] = _bigBangLocs[i];
                        _bigBangCount--;
                    }
                    if (_bigBangCount == 0)
                        _bigBangActive = false;
                    break;
                case AidStompAMoleTower:
                    _moleCasts++;
                    if (_moleCasts >= 4)
                    {
                        _moleCount = 0;
                        _moleCasts = 0;
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _blizzardCount - 1; i >= 0; i--)
            {
                if (now > _blizzards[i].EndSec + 0.3f)
                {
                    _blizzardCount--;
                    _blizzards[i] = _blizzards[_blizzardCount];
                }
            }
            if (_moveActive && now > _moveEndSec + 0.5f)
                _moveActive = false;
            if (_kdActive && _kdTargetId != 0UL && world.TryFindActor(_kdTargetId, out var kdActor))
                _kdRole = kdActor.Role;
            if (_kdActive && now > _kdEndSec + 1.0f)
                _kdActive = false;
            if (_bigBangActive && now > _bigBangEndSec + 1.5f)
            {
                _bigBangActive = false;
                _bigBangCount = 0;
            }
            if (_moleCount > 0)
            {
                var stackWasSupport = IsSupport(_kdRole);
                var wave0Forbidden = PartyBitMask.Empty;
                var wave1Forbidden = PartyBitMask.Empty;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var p = world.Party[i];
                    if (p.PartySlot < 0)
                        continue;
                    var isSup = IsSupport(p.Role);
                    if (isSup == stackWasSupport)
                        wave0Forbidden = wave0Forbidden.With(p.PartySlot);
                    else
                        wave1Forbidden = wave1Forbidden.With(p.PartySlot);
                }
                _moleForbidden[0] = wave0Forbidden;
                _moleForbidden[1] = wave0Forbidden;
                _moleForbidden[2] = wave1Forbidden;
                _moleForbidden[3] = wave1Forbidden;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _blizzardCount; i++)
            {
                ref readonly var b = ref _blizzards[i];
                sink.SubmitHazard(HazardSpec.Circle(b.PosXZ, 6f, b.StartSec, b.EndSec, id: AidBlizzardIIIBaitCast ^ unchecked((uint)(i + 1)), dangerWeight: 2.5f, actionId: AidBlizzardIIIBaitCast));
            }

            if (_moveActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Freezing,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = _moveStartSec,
                    EndSec = _moveEndSec,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_kdActive && world.TryFindActor(_kdTargetId, out var tgt) && !tgt.IsDead)
            {
                if (IsSupport(tgt.Role) == IsSupport(world.Player.Role) && tgt.EntityId != world.Player.EntityId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = tgt.PosXZ,
                        RadiusYalms = 5.0f,
                        TargetEntityId = tgt.EntityId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 4f,
                        StartSec = now,
                        EndSec = _kdEndSec,
                        IsMandatory = true
                    });
                }
            }

            if (_bigBangActive)
            {
                for (var i = 0; i < _bigBangCount; i++)
                    sink.SubmitHazard(HazardSpec.Circle(_bigBangLocs[i], 6f, _bigBangStartSec, _bigBangEndSec, id: AidBigBang ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: AidBigBang));
            }

            if (_moleCount > 0)
            {
                var startIdx = _moleCasts < 2 ? 0 : 2;
                var slots = default(SlotCandidateBuffer8);
                for (var i = 0; i < 2; i++)
                {
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _moleTowers[startIdx + i],
                        CoreRadiusYalms = 5f,
                        ForbiddenPartyMask = _moleForbidden[startIdx + i],
                        IsVitalSlot = true
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidStompAMoleTower,
                    StageIndex = (byte)(_moleCasts < 2 ? 0 : 1),
                    Mode = SlotAssignmentMode.RoleBalancedPairStack,
                    SlotCount = 2,
                    Slots = slots,
                    ResolveAtSec = _moleEndSec,
                    AllowedPartyMask = ~_moleForbidden[startIdx] & PartyBitMask.All8
                });
            }
        }
    }

    // =========================================================================
    // 14. P4 Grand Cross, AntiLight, Forked/Water, Acceleration Bomb (SID 5546)
    // =========================================================================
    private sealed class DmadP4GrandCrossAndTsunamiComponent : EncounterComponent
    {
        private bool _gcTruthKnown;
        private bool _gcTruth;
        private bool _tiTruthKnown;
        private bool _tiTruth;
        private bool _edgeActive;
        private Vector2 _edgeOrigin;
        private float _edgeFacing;
        private float _edgeStartSec;
        private float _edgeEndSec;

        private bool _whiteActive;
        private Vector2 _whiteOrigin;
        private float _whiteFacing;
        private float _whiteEndSec;
        private bool _blackActive;
        private Vector2 _blackOrigin;
        private float _blackFacing;
        private float _blackEndSec;
        private uint _floodAid;

        // Per-slot Grand Cross debuff tracking
        private readonly bool[] _beyondDeath = new bool[8];
        private readonly bool[] _allaganField = new bool[8];
        private readonly bool[] _whiteWound = new bool[8];
        private readonly bool[] _blackWound = new bool[8];
        private readonly float[] _forkedEnd = new float[8];
        private readonly float[] _waterEnd = new float[8];
        private readonly float[] _accelEnd = new float[8];
        private readonly bool[] _accelTruth = new bool[8];
        private readonly bool[] _gcDebuffTruth = new bool[8];
        private readonly float[] _entropyP4End = new float[8];
        private readonly float[] _fluidP4End = new float[8];
        private readonly bool[] _tiDebuffTruth = new bool[8];

        public DmadP4GrandCrossAndTsunamiComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _gcTruthKnown = false;
            _tiTruthKnown = false;
            _edgeActive = false;
            _whiteActive = false;
            _blackActive = false;
            _floodAid = 0u;
            Array.Clear(_beyondDeath, 0, 8);
            Array.Clear(_allaganField, 0, 8);
            Array.Clear(_whiteWound, 0, 8);
            Array.Clear(_blackWound, 0, 8);
            Array.Clear(_forkedEnd, 0, 8);
            Array.Clear(_waterEnd, 0, 8);
            Array.Clear(_accelEnd, 0, 8);
            Array.Clear(_accelTruth, 0, 8);
            Array.Clear(_gcDebuffTruth, 0, 8);
            Array.Clear(_entropyP4End, 0, 8);
            Array.Clear(_fluidP4End, 0, 8);
            Array.Clear(_tiDebuffTruth, 0, 8);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidEdgeOfDeath);
            sink.RegisterOwnedActionId(AidFloodOfNaught);
            sink.RegisterOwnedActionId(AidFloodOfNaught1);
            sink.RegisterOwnedActionId(AidFloodOfNaught2);
            sink.RegisterOwnedActionId(AidFloodOfNaught3);
            sink.RegisterOwnedActionId(AidWhiteAntilight);
            sink.RegisterOwnedActionId(AidBlackAntilight);
            sink.RegisterOwnedActionId(AidForkedLightningReal);
            sink.RegisterOwnedActionId(AidForkedLightningFake);
            sink.RegisterOwnedActionId(AidCompressedWaterReal);
            sink.RegisterOwnedActionId(AidCompressedWaterFake);
            sink.RegisterOwnedActionId(AidP4Tsunami1);
            sink.RegisterOwnedActionId(AidP4Inferno1);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidTellingTruthBuff)
            {
                if (status.ExtraParam is 0x461 or 0x462)
                {
                    _gcTruthKnown = true;
                    _gcTruth = status.ExtraParam == 0x462;
                }
                else if (status.ExtraParam is 0x45F or 0x460)
                {
                    _tiTruthKnown = true;
                    _tiTruth = status.ExtraParam == 0x460;
                }
                return;
            }

            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            var s = actor.PartySlot;
            var end = nowSec + MathF.Max(0.5f, status.RemainingSec);
            switch (status.StatusId)
            {
                case SidBeyondDeath:
                case SidBeyondDeath1:
                    _beyondDeath[s] = true;
                    break;
                case SidAllaganField:
                    _allaganField[s] = true;
                    break;
                case SidWhiteWound:
                case SidWhiteWound1:
                    _whiteWound[s] = true;
                    break;
                case SidBlackWound:
                case SidBlackWound1:
                    _blackWound[s] = true;
                    break;
                case SidForkedLightning:
                    _forkedEnd[s] = end;
                    _gcDebuffTruth[s] = !_gcTruthKnown || _gcTruth;
                    break;
                case SidCompressedWater:
                    _waterEnd[s] = end;
                    _gcDebuffTruth[s] = !_gcTruthKnown || _gcTruth;
                    break;
                case SidAccelerationBomb:
                    _accelEnd[s] = end;
                    _accelTruth[s] = !_gcTruthKnown || _gcTruth;
                    break;
                case SidEntropyP4:
                    _entropyP4End[s] = end;
                    _tiDebuffTruth[s] = !_tiTruthKnown || _tiTruth;
                    break;
                case SidDynamicFluidP4:
                    _fluidP4End[s] = end;
                    _tiDebuffTruth[s] = !_tiTruthKnown || _tiTruth;
                    break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            var s = actor.PartySlot;
            switch (status.StatusId)
            {
                case SidBeyondDeath:
                case SidBeyondDeath1:
                    _beyondDeath[s] = false;
                    break;
                case SidAllaganField:
                    _allaganField[s] = false;
                    break;
                case SidWhiteWound:
                case SidWhiteWound1:
                    _whiteWound[s] = false;
                    break;
                case SidBlackWound:
                case SidBlackWound1:
                    _blackWound[s] = false;
                    break;
                case SidForkedLightning:
                    _forkedEnd[s] = 0f;
                    break;
                case SidCompressedWater:
                    _waterEnd[s] = 0f;
                    break;
                case SidAccelerationBomb:
                    _accelEnd[s] = 0f;
                    break;
                case SidEntropyP4:
                    _entropyP4End[s] = 0f;
                    break;
                case SidDynamicFluidP4:
                    _fluidP4End[s] = 0f;
                    break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f;
            switch (cast.ActionId)
            {
                case AidEdgeOfDeath:
                    _edgeActive = true;
                    _edgeOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _edgeFacing = cast.RotationRad;
                    _edgeStartSec = nowSec;
                    _edgeEndSec = endSec;
                    break;
                case AidFloodOfNaught:
                case AidFloodOfNaught1:
                case AidFloodOfNaught2:
                case AidFloodOfNaught3:
                    _floodAid = cast.ActionId;
                    break;
                case AidWhiteAntilight:
                    _whiteActive = true;
                    _whiteOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _whiteFacing = cast.RotationRad;
                    _whiteEndSec = endSec;
                    break;
                case AidBlackAntilight:
                    _blackActive = true;
                    _blackOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _blackFacing = cast.RotationRad;
                    _blackEndSec = endSec;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidEdgeOfDeath)
                _edgeActive = false;
            else if (cast.ActionId == AidWhiteAntilight)
                _whiteActive = false;
            else if (cast.ActionId == AidBlackAntilight)
                _blackActive = false;
            else if (cast.ActionId == AidGrandCross)
                _gcTruthKnown = false;
            else if (cast.ActionId is AidP4Tsunami or AidP4Inferno)
                _tiTruthKnown = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_edgeActive && now > _edgeEndSec + 0.5f)
                _edgeActive = false;
            if (_whiteActive && now > _whiteEndSec + 0.5f)
                _whiteActive = false;
            if (_blackActive && now > _blackEndSec + 0.5f)
                _blackActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_edgeActive)
                sink.SubmitHazard(HazardSpec.Rect(_edgeOrigin, _edgeFacing, 47f, 1f, _edgeStartSec, _edgeEndSec, id: AidEdgeOfDeath, dangerWeight: 3f, actionId: AidEdgeOfDeath));

            // Antilight safe vs forbidden side based on player wounds, Beyond Death / Allagan Field, and truth/lie.
            if (_whiteActive && _blackActive && _gcTruthKnown && world.PlayerSlot >= 0 && world.PlayerSlot < 8)
            {
                var s = world.PlayerSlot;
                if (_beyondDeath[s] || _allaganField[s])
                {
                    var swap = _floodAid is AidFloodOfNaught or AidFloodOfNaught2;
                    var wOrig = swap ? _blackOrigin : _whiteOrigin;
                    var wFace = swap ? _blackFacing : _whiteFacing;
                    var bOrig = swap ? _whiteOrigin : _blackOrigin;
                    var bFace = swap ? _whiteFacing : _blackFacing;
                    var reqWhite = _beyondDeath[s] ? _blackWound[s] : !_blackWound[s];
                    if (!_gcTruth)
                        reqWhite = !reqWhite;
                    sink.SubmitHazard(HazardSpec.Rect(
                        reqWhite ? bOrig : wOrig,
                        reqWhite ? bFace : wFace,
                        47f, 10.5f, now, MathF.Max(_whiteEndSec, _blackEndSec),
                        id: reqWhite ? AidBlackAntilight : AidWhiteAntilight, dangerWeight: 3.5f,
                        actionId: reqWhite ? AidBlackAntilight : AidWhiteAntilight));
                }
            }

            // Acceleration Bomb (SID 5546): truth => stay still (Acceleration), lie => keep moving (Freezing).
            if (world.PlayerSlot >= 0 && world.PlayerSlot < 8 && _accelEnd[world.PlayerSlot] > now && (_accelEnd[world.PlayerSlot] - now) <= 7f)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = _accelTruth[world.PlayerSlot] ? KinematicsKind.Acceleration : KinematicsKind.Freezing,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = now,
                    EndSec = _accelEnd[world.PlayerSlot],
                    TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot)
                });
            }

            // Forked Lightning & Compressed Water (truth/lie flips stack vs spread).
            var stackSlots = default(SlotCandidateBuffer8);
            var stackCount = 0;
            GoalHintSpec singleStackGoal = default;
            for (var s = 0; s < 8; s++)
            {
                if (!world.TryGetPartyMember(s, out var m) || m.IsDead)
                    continue;
                if (_forkedEnd[s] > now && (_forkedEnd[s] - now) <= 7f)
                {
                    var isSpread = _gcDebuffTruth[s];
                    if (isSpread && s != world.PlayerSlot)
                        sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, 8f, now, _forkedEnd[s], HazardCertainty.AllyOwnedDynamic, m.EntityId, AidForkedLightningReal ^ unchecked((uint)(s + 1)), dangerWeight: 2.5f, actionId: AidForkedLightningReal));
                    else if (!isSpread)
                    {
                        singleStackGoal = new GoalHintSpec { Kind = GoalHintKind.StackOnAlly, TargetXZ = m.PosXZ, RadiusYalms = 6f, TargetEntityId = m.EntityId, TargetPartyMask = PartyBitMask.All8, Weight = 2.5f, StartSec = now, EndSec = _forkedEnd[s], IsMandatory = false };
                        if (stackCount < 8)
                        {
                            stackSlots[stackCount++] = new SlotCandidateSpec { SlotIndex = (byte)stackCount, AnchorXZ = m.PosXZ, CoreRadiusYalms = 6f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = false };
                        }
                    }
                }
                if (_waterEnd[s] > now && (_waterEnd[s] - now) <= 7f)
                {
                    var isStack = _gcDebuffTruth[s];
                    if (!isStack && s != world.PlayerSlot)
                        sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, 8f, now, _waterEnd[s], HazardCertainty.AllyOwnedDynamic, m.EntityId, AidCompressedWaterFake ^ unchecked((uint)(s + 1)), dangerWeight: 2.5f, actionId: AidCompressedWaterFake));
                    else if (isStack)
                    {
                        singleStackGoal = new GoalHintSpec { Kind = GoalHintKind.StackOnAlly, TargetXZ = m.PosXZ, RadiusYalms = 6f, TargetEntityId = m.EntityId, TargetPartyMask = PartyBitMask.All8, Weight = 2.5f, StartSec = now, EndSec = _waterEnd[s], IsMandatory = false };
                        if (stackCount < 8)
                        {
                            stackSlots[stackCount++] = new SlotCandidateSpec { SlotIndex = (byte)stackCount, AnchorXZ = m.PosXZ, CoreRadiusYalms = 6f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = false };
                        }
                    }
                }
                if (_entropyP4End[s] > now && (_entropyP4End[s] - now) <= 7f && s != world.PlayerSlot)
                {
                    var isDonut = !_tiDebuffTruth[s];
                    if (isDonut)
                        sink.SubmitHazard(HazardSpec.Donut(m.PosXZ, 4f, 10f, now, _entropyP4End[s], HazardCertainty.AllyOwnedDynamic, m.EntityId, AidP4Inferno1 ^ unchecked((uint)(s + 1)), dangerWeight: 2.5f, actionId: AidP4Inferno1));
                    else
                        sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, 5f, now, _entropyP4End[s], HazardCertainty.AllyOwnedDynamic, m.EntityId, AidP4Inferno1 ^ unchecked((uint)(s + 1)), dangerWeight: 2.5f, actionId: AidP4Inferno1));
                }
                if (_fluidP4End[s] > now && (_fluidP4End[s] - now) <= 7f && s != world.PlayerSlot)
                {
                    var isDonut = _tiDebuffTruth[s];
                    if (isDonut)
                        sink.SubmitHazard(HazardSpec.Donut(m.PosXZ, 4f, 10f, now, _fluidP4End[s], HazardCertainty.AllyOwnedDynamic, m.EntityId, AidP4Tsunami1 ^ unchecked((uint)(s + 1)), dangerWeight: 2.5f, actionId: AidP4Tsunami1));
                    else
                        sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, 5f, now, _fluidP4End[s], HazardCertainty.AllyOwnedDynamic, m.EntityId, AidP4Tsunami1 ^ unchecked((uint)(s + 1)), dangerWeight: 2.5f, actionId: AidP4Tsunami1));
                }
            }
            if (stackCount == 1)
                sink.SubmitGoal(in singleStackGoal);
            else if (stackCount >= 2)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidCompressedWaterFake,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)stackCount,
                    Slots = stackSlots,
                    ResolveAtSec = singleStackGoal.EndSec,
                    AllowedPartyMask = PartyBitMask.All8
                });
            }
        }
    }

    // =========================================================================
    // 15. P4 Cursed Shriek Gaze + Stray Flames/Spray Puddles & Donuts
    // =========================================================================
    private sealed class DmadP4GazeAndElementsComponent : EncounterComponent
    {
        private struct ElementAoe
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
            public bool IsDonut;
        }

        private readonly ElementAoe[] _aoes = new ElementAoe[16];
        private int _aoeCount;

        private readonly float[] _shriekEnd = new float[8];
        private readonly bool[] _shriekInverted = new bool[8];
        private bool _gcTruthKnown;
        private bool _gcTruth;

        public DmadP4GazeAndElementsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _aoeCount = 0;
            Array.Clear(_shriekEnd, 0, 8);
            Array.Clear(_shriekInverted, 0, 8);
            _gcTruthKnown = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCursedShriekReal);
            sink.RegisterOwnedActionId(AidCursedShriekFake);
            sink.RegisterOwnedActionId(AidStrayFlamesP4Puddle);
            sink.RegisterOwnedActionId(AidStrayFlamesP4Donut);
            sink.RegisterOwnedActionId(AidStraySprayP4Puddle);
            sink.RegisterOwnedActionId(AidStraySprayP4Donut);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidTellingTruthBuff && (status.ExtraParam is 0x461 or 0x462))
            {
                _gcTruthKnown = true;
                _gcTruth = status.ExtraParam == 0x462;
            }
            else if (status.StatusId == SidCursedShriek && actor.PartySlot >= 0 && actor.PartySlot < 8)
            {
                _shriekEnd[actor.PartySlot] = nowSec + MathF.Max(0.5f, status.RemainingSec);
                _shriekInverted[actor.PartySlot] = _gcTruthKnown && !_gcTruth;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidCursedShriek && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _shriekEnd[actor.PartySlot] = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidStrayFlamesP4Puddle:
                case AidStraySprayP4Puddle:
                    AddAoe(caster.EntityId, cast.ActionId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, nowSec, endSec, false);
                    break;
                case AidStrayFlamesP4Donut:
                case AidStraySprayP4Donut:
                    AddAoe(caster.EntityId, cast.ActionId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, nowSec, endSec, true);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidStrayFlamesP4Puddle:
                case AidStrayFlamesP4Donut:
                case AidStraySprayP4Puddle:
                case AidStraySprayP4Donut:
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = _aoeCount - 1; i >= 0; i--)
                    {
                        if (_aoes[i].ActionId == cast.ActionId && (_aoes[i].CasterId == caster.EntityId || Vector2.DistanceSquared(_aoes[i].PosXZ, pos) <= 2.25f))
                        {
                            _aoeCount--;
                            _aoes[i] = _aoes[_aoeCount];
                            break;
                        }
                    }
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGrandCross)
            {
                _gcTruthKnown = false;
                return;
            }
            if (cast.ActionId is AidStrayFlamesP4Puddle or AidStrayFlamesP4Donut or AidStraySprayP4Puddle or AidStraySprayP4Donut)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (_aoes[i].ActionId == cast.ActionId && (_aoes[i].CasterId == caster.EntityId || Vector2.DistanceSquared(_aoes[i].PosXZ, pos) <= 2.25f))
                    {
                        _aoeCount--;
                        _aoes[i] = _aoes[_aoeCount];
                        break;
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _aoeCount - 1; i >= 0; i--)
            {
                if (now > _aoes[i].EndSec + 0.3f)
                {
                    _aoeCount--;
                    _aoes[i] = _aoes[_aoeCount];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var a = ref _aoes[i];
                var id = a.ActionId * 16u + (uint)i;
                if (a.IsDonut)
                    sink.SubmitHazard(HazardSpec.Donut(a.PosXZ, 6f, 40f, a.StartSec, a.EndSec, id: id, dangerWeight: 2.5f, actionId: a.ActionId));
                else
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 6f, a.StartSec, a.EndSec, id: id, dangerWeight: 2.5f, actionId: a.ActionId));
            }

            for (var s = 0; s < 8; s++)
            {
                if (s == world.PlayerSlot || _shriekEnd[s] <= now || (_shriekEnd[s] - now) > 8f)
                    continue;
                if (!world.TryGetPartyMember(s, out var m) || m.IsDead)
                    continue;
                var toEye = MechanicsMath.FacingBetween(world.Player.PosXZ, m.PosXZ);
                var inv = _shriekInverted[s];
                sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                {
                    CenterAngleRad = inv ? MechanicsMath.NormalizeSignedAngle(toEye + MathF.PI) : toEye,
                    HalfAngleRad = inv ? 135f * DegToRad : 45f * DegToRad,
                    ActivateAtSec = _shriekEnd[s] - 1.5f,
                    ExpireAtSec = _shriekEnd[s]
                });
            }
        }

        private void AddAoe(ulong casterId, uint aid, Vector2 pos, float start, float end, bool isDonut)
        {
            if (_aoeCount >= _aoes.Length)
                return;
            _aoes[_aoeCount++] = new ElementAoe { CasterId = casterId, ActionId = aid, PosXZ = pos, StartSec = start, EndSec = end, IsDonut = isDonut };
        }
    }

    // =========================================================================
    // 16. P5 God Kefka (Fell Forces, Chaotic Flood, Maddening, Celestriad,
    //     Catastrophic Choice, Stray Apocalypse Exaflare, Entropy, Forsaken)
    // =========================================================================
    private sealed class DmadP5Component : EncounterComponent
    {
        private struct RectAoe
        {
            public uint Seq;
            public Vector2 Origin;
            public float Facing;
            public float StartSec;
            public float EndSec;
            public bool Displayed;
        }

        private struct ExaLine
        {
            public uint WaveId;
            public Vector2 NextPos;
            public Vector2 Dir;
            public float NextHitSec;
            public int Left;
        }

        private struct GroundCircle
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
        }

        private struct TowerEntry
        {
            public ulong EntityId;
            public Vector2 PosXZ;
            public byte Element; // 1=ice, 2=fire, 3=thunder
            public bool Active;
            public float EndSec;
        }

        private readonly RectAoe[] _floods = new RectAoe[12];
        private int _floodCount;
        private uint _floodSeq = 1u;
        private bool _floodStackActive;
        private ulong _floodStackTarget;
        private float _floodStackEnd;
        private int _floodStackCasts;

        private bool _maddeningActive;
        private int _maddeningCasts;
        private bool _flareTbActive;
        private float _flareTbEnd;
        private PartyBitMask _surpriseFlareMask;
        private PartyBitMask _surpriseHolyMask;
        private float _surpriseFlareEnd;
        private float _surpriseHolyEnd;

        private readonly TowerEntry[] _celestriad = new TowerEntry[9];
        private int _celestriadCount;
        private readonly byte[] _celestriadOrder = new byte[3];
        private readonly byte[] _celestriadDebuff = new byte[8]; // 0 none, 1 ice, 2 fire, 3 thunder, 4 no-elem
        private int _celestriadCasts;

        private bool _choiceActive;
        private bool _choiceIsQuake;
        private Vector2 _choiceOrigin;
        private float _choiceStartSec;
        private float _choiceEndSec;

        private readonly ExaLine[] _exas = new ExaLine[12];
        private int _exaCount;
        private uint _exaSeq = 1u;

        private bool _entropyActive;
        private float _entropyStartSec;
        private float _entropyEndSec;

        private readonly GroundCircle[] _forsakenCircles = new GroundCircle[16];
        private int _forsakenCount;
        private bool _forsakenStackActive;
        private ulong _forsakenStackTarget;
        private float _forsakenStackEnd;

        private bool _fellForcesActive;
        private int _fellForcesCasts;

        public DmadP5Component(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _floodCount = 0;
            _floodStackActive = false;
            _floodStackCasts = 0;
            _maddeningActive = false;
            _maddeningCasts = 0;
            _flareTbActive = false;
            _surpriseFlareMask = PartyBitMask.Empty;
            _surpriseHolyMask = PartyBitMask.Empty;
            _surpriseFlareEnd = 0f;
            _surpriseHolyEnd = 0f;
            _celestriadCount = 0;
            Array.Clear(_celestriadOrder, 0, 3);
            Array.Clear(_celestriadDebuff, 0, 8);
            _celestriadCasts = 0;
            _choiceActive = false;
            _exaCount = 0;
            _exaSeq = 1u;
            _entropyActive = false;
            _forsakenCount = 0;
            _forsakenStackActive = false;
            _fellForcesActive = false;
            _fellForcesCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFellForces);
            sink.RegisterOwnedActionId(AidFellForces1);
            sink.RegisterOwnedActionId(AidFellForces2);
            sink.RegisterOwnedActionId(AidChaoticFlood);
            sink.RegisterOwnedActionId(AidChaoticFloodStack);
            sink.RegisterOwnedActionId(AidChaoticFloodAOEDisplay);
            sink.RegisterOwnedActionId(AidChaoticFloodAOE);
            sink.RegisterOwnedActionId(AidMaddeningOrchestra);
            sink.RegisterOwnedActionId(AidHoly);
            sink.RegisterOwnedActionId(AidFlare);
            sink.RegisterOwnedActionId(AidChaoticFlareTB);
            sink.RegisterOwnedActionId(AidFlareDiffusion);
            sink.RegisterOwnedActionId(AidChaoticHoly);
            sink.RegisterOwnedActionId(AidCelestriad);
            sink.RegisterOwnedActionId(AidCatastrophicChoiceQuake);
            sink.RegisterOwnedActionId(AidCatastrophicChoiceTornado);
            sink.RegisterOwnedActionId(AidQuake);
            sink.RegisterOwnedActionId(AidTornado);
            sink.RegisterOwnedActionId(AidStrayApocalypseCast);
            sink.RegisterOwnedActionId(AidStrayApocalypseExaFlareCast);
            sink.RegisterOwnedActionId(AidStrayApocalypseExaFlare);
            sink.RegisterOwnedActionId(AidStrayEntropyCast);
            sink.RegisterOwnedActionId(AidStrayEntropySpread);
            sink.RegisterOwnedActionId(AidForsakenGround);
            sink.RegisterOwnedActionId(AidForsakenAOEBait);
            sink.RegisterOwnedActionId(AidForsakenBonds);
            sink.RegisterOwnedHeadmarkerId(IconStackShare);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            byte elem = actor.DataId switch
            {
                OidIceTower => 1,
                OidFireTower => 2,
                OidThunderTower => 3,
                _ => 0
            };
            if (elem == 0 || _celestriadCount >= _celestriad.Length)
                return;
            _celestriad[_celestriadCount++] = new TowerEntry { EntityId = actor.EntityId, PosXZ = actor.PosXZ, Element = elem };
            if (_celestriadCount == 9)
            {
                // Sort by angle from North descending (matching BMR Celestriad ordering).
                for (var i = 1; i < 9; i++)
                {
                    var key = _celestriad[i];
                    var ka = ClockwiseAngleFromNorth(key.PosXZ);
                    var j = i - 1;
                    while (j >= 0 && ClockwiseAngleFromNorth(_celestriad[j].PosXZ) > ka)
                    {
                        _celestriad[j + 1] = _celestriad[j];
                        j--;
                    }
                    _celestriad[j + 1] = key;
                }
                _celestriadOrder[0] = _celestriad[0].Element;
                _celestriadOrder[1] = _celestriad[3].Element;
                _celestriadOrder[2] = _celestriad[6].Element;
            }
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            if (actor.DataId is not (OidIceTower or OidFireTower or OidThunderTower))
                return;
            var state = ((uint)param1 << 16) | param2;
            for (var i = 0; i < _celestriadCount; i++)
            {
                if (_celestriad[i].EntityId != actor.EntityId)
                    continue;
                if (state == AnimTowerGlow)
                {
                    _celestriad[i].Active = true;
                    _celestriad[i].EndSec = nowSec + 7.5f;
                }
                else if (state == AnimTowerExplosion)
                {
                    _celestriad[i].Active = false;
                    _celestriadCasts++;
                }
                break;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            var s = actor.PartySlot;
            switch (status.StatusId)
            {
                case SidIceResistanceDownII:
                    if (_celestriadDebuff[s] == 0) _celestriadDebuff[s] = 1;
                    break;
                case SidFireResistanceDownII:
                    if (_celestriadDebuff[s] == 0) _celestriadDebuff[s] = 2;
                    break;
                case SidLightningResistanceDownII:
                    if (_celestriadDebuff[s] == 0) _celestriadDebuff[s] = 3;
                    break;
                case SidSurpriseFlare:
                    _surpriseFlareMask = _surpriseFlareMask.With(s);
                    _surpriseFlareEnd = nowSec + MathF.Max(0.5f, status.RemainingSec);
                    break;
                case SidSurpriseHoly:
                    _surpriseHolyMask = _surpriseHolyMask.With(s);
                    _surpriseHolyEnd = nowSec + MathF.Max(0.5f, status.RemainingSec);
                    break;
            }

            var assigned = 0;
            for (var i = 0; i < 8; i++)
            {
                if (_celestriadDebuff[i] is 1 or 2 or 3)
                    assigned++;
            }
            if (assigned == 6)
            {
                for (var i = 0; i < 8; i++)
                {
                    if (_celestriadDebuff[i] == 0)
                        _celestriadDebuff[i] = 4;
                }
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconStackShare && targetEntityId != 0UL)
            {
                _forsakenStackActive = true;
                _forsakenStackTarget = targetEntityId;
                _forsakenStackEnd = nowSec + 5.1f;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State == 0x00080004u)
                _forsakenCount = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            switch (cast.ActionId)
            {
                case AidChaoticFlood:
                    _floodStackActive = true;
                    _floodStackTarget = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.TargetId;
                    _floodStackEnd = endSec + 1.2f;
                    _floodStackCasts = 0;
                    break;
                case AidChaoticFloodAOEDisplay:
                    AddOrUpdateFlood(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, nowSec, endSec + 4.8f);
                    break;
                case AidMaddeningOrchestra:
                    _maddeningActive = true;
                    _maddeningCasts = 0;
                    break;
                case AidCatastrophicChoiceQuake:
                case AidCatastrophicChoiceTornado:
                    _choiceActive = true;
                    _choiceIsQuake = cast.ActionId == AidCatastrophicChoiceQuake;
                    _choiceOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _choiceStartSec = nowSec;
                    _choiceEndSec = endSec + 0.9f;
                    break;
                case AidStrayApocalypseExaFlareCast:
                    if (_exaCount < _exas.Length)
                    {
                        _exas[_exaCount++] = new ExaLine
                        {
                            WaveId = AidStrayApocalypseExaFlareCast ^ (_exaSeq++ * 2654435761u),
                            NextPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            Dir = MechanicsMath.DirectionFromFacing(cast.RotationRad),
                            NextHitSec = endSec,
                            Left = 7
                        };
                    }
                    break;
                case AidStrayEntropyCast:
                    _entropyActive = true;
                    _entropyStartSec = nowSec;
                    _entropyEndSec = endSec;
                    break;
                case AidForsakenGround:
                case AidForsakenAOEBait:
                    if (_forsakenCount < _forsakenCircles.Length)
                    {
                        _forsakenCircles[_forsakenCount++] = new GroundCircle
                        {
                            CasterId = caster.EntityId,
                            PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            StartSec = nowSec,
                            EndSec = endSec,
                            ActionId = cast.ActionId
                        };
                    }
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidForsakenGround or AidForsakenAOEBait)
            {
                var fgPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _forsakenCount - 1; i >= 0; i--)
                {
                    if (_forsakenCircles[i].ActionId == cast.ActionId && (_forsakenCircles[i].CasterId == caster.EntityId || Vector2.DistanceSquared(_forsakenCircles[i].PosXZ, fgPos) <= 2.25f))
                    {
                        _forsakenCount--;
                        _forsakenCircles[i] = _forsakenCircles[_forsakenCount];
                        break;
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidFellForces:
                case AidFellForces1:
                case AidFellForces2:
                    _fellForcesActive = true;
                    _fellForcesCasts++;
                    if (_fellForcesCasts >= 9)
                    {
                        _fellForcesActive = false;
                        _fellForcesCasts = 0;
                    }
                    break;
                case AidChaoticFloodStack:
                    _floodStackCasts++;
                    if (_floodStackCasts >= 4)
                        _floodStackActive = false;
                    break;
                case AidChaoticFloodAOEDisplay:
                    AddOrUpdateFlood(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, nowSec, nowSec + 4.8f);
                    break;
                case AidChaoticFloodAOE:
                    var floodPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var removeIdx = -1;
                    var bestDist = 4.0f;
                    for (var i = 0; i < _floodCount; i++)
                    {
                        var dSq = Vector2.DistanceSquared(_floods[i].Origin, floodPos);
                        if (dSq <= bestDist)
                        {
                            bestDist = dSq;
                            removeIdx = i;
                        }
                    }
                    if (removeIdx < 0 && _floodCount > 0)
                    {
                        removeIdx = 0;
                        for (var i = 1; i < _floodCount; i++)
                        {
                            if (_floods[i].EndSec < _floods[removeIdx].EndSec)
                                removeIdx = i;
                        }
                    }
                    if (removeIdx >= 0)
                    {
                        for (var i = removeIdx + 1; i < _floodCount; i++)
                            _floods[i - 1] = _floods[i];
                        _floodCount--;
                    }
                    break;
                case AidHoly:
                case AidFlare:
                    _maddeningCasts++;
                    if (_maddeningCasts >= 5)
                        _flareTbActive = true;
                    _flareTbEnd = nowSec + 4.5f;
                    break;
                case AidChaoticFlareTB:
                    _flareTbActive = false;
                    break;
                case AidFlareDiffusion:
                case AidChaoticHoly:
                    _surpriseFlareMask = PartyBitMask.Empty;
                    _surpriseHolyMask = PartyBitMask.Empty;
                    _surpriseFlareEnd = 0f;
                    _surpriseHolyEnd = 0f;
                    break;
                case AidQuake:
                case AidTornado:
                    _choiceActive = false;
                    break;
                case AidStrayApocalypseExaFlareCast:
                case AidStrayApocalypseExaFlare:
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = _exaCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_exas[i].NextPos, pos) <= 2.25f)
                        {
                            _exas[i].Left--;
                            if (_exas[i].Left <= 0)
                            {
                                _exaCount--;
                                _exas[i] = _exas[_exaCount];
                            }
                            else
                            {
                                _exas[i].NextPos += _exas[i].Dir * 7.071f;
                                _exas[i].NextHitSec = nowSec + 0.5f;
                            }
                            break;
                        }
                    }
                    break;
                case AidStrayEntropySpread:
                    _entropyActive = false;
                    break;
                case AidForsakenGround:
                case AidForsakenAOEBait:
                    var fgPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = _forsakenCount - 1; i >= 0; i--)
                    {
                        if (_forsakenCircles[i].ActionId == cast.ActionId && (_forsakenCircles[i].CasterId == caster.EntityId || Vector2.DistanceSquared(_forsakenCircles[i].PosXZ, fgPos) <= 2.25f))
                        {
                            _forsakenCount--;
                            _forsakenCircles[i] = _forsakenCircles[_forsakenCount];
                            break;
                        }
                    }
                    break;
                case AidForsakenBonds:
                    _forsakenStackActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _exaCount - 1; i >= 0; i--)
            {
                if (now > _exas[i].NextHitSec + 2.0f)
                {
                    _exaCount--;
                    _exas[i] = _exas[_exaCount];
                }
            }
            if (_entropyActive && now > _entropyEndSec + 1.0f)
                _entropyActive = false;
            if (_choiceActive && now > _choiceEndSec + 1.0f)
                _choiceActive = false;
            if (_forsakenStackActive && now > _forsakenStackEnd + 1.0f)
                _forsakenStackActive = false;
            if (_floodStackActive && now > _floodStackEnd + 8.0f)
                _floodStackActive = false;
            if (_maddeningActive && _maddeningCasts >= 8)
                _maddeningActive = false;
            for (var i = _forsakenCount - 1; i >= 0; i--)
            {
                if (now > _forsakenCircles[i].EndSec + 0.5f)
                {
                    _forsakenCount--;
                    _forsakenCircles[i] = _forsakenCircles[_forsakenCount];
                }
            }
            var floodWrite = 0;
            for (var i = 0; i < _floodCount; i++)
            {
                if (now <= _floods[i].EndSec + 0.5f)
                    _floods[floodWrite++] = _floods[i];
            }
            _floodCount = floodWrite;
            if (!_surpriseFlareMask.IsEmpty && now > _surpriseFlareEnd + 0.5f)
            {
                _surpriseFlareMask = PartyBitMask.Empty;
                _surpriseFlareEnd = 0f;
            }
            if (!_surpriseHolyMask.IsEmpty && now > _surpriseHolyEnd + 0.5f)
            {
                _surpriseHolyMask = PartyBitMask.Empty;
                _surpriseHolyEnd = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            // Fell Forces role stacks
            if (_fellForcesActive)
            {
                var roleSpot = world.Player.Role switch
                {
                    JobRole.Tank => new Vector2(100f, 92f),
                    JobRole.Healer => new Vector2(95f, 106f),
                    _ => new Vector2(105.5f, 106f)
                };
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = roleSpot,
                    RadiusYalms = 2.0f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 3f,
                    StartSec = now,
                    EndSec = now + 2f,
                    IsMandatory = false
                });
            }

            // Chaotic Flood rects (emit up to 4 active rects with unique IDs).
            for (var i = 0; i < _floodCount; i++)
            {
                ref readonly var fl = ref _floods[i];
                var id = AidChaoticFloodAOE * 16u + (fl.Seq & 15u);
                var h = HazardSpec.Rect(fl.Origin, fl.Facing, 20f, 5f, fl.StartSec, fl.EndSec, backLengthYalms: 20f, id: id, dangerWeight: 3.0f, actionId: AidChaoticFloodAOE);
                if (i < 4)
                    sink.SubmitHazard(in h);
                else if (i < 6)
                    sink.SubmitFutureHazard(in h);
            }
            if (_floodStackActive && world.TryFindActor(_floodStackTarget, out var fTgt) && !fTgt.IsDead && fTgt.EntityId != world.Player.EntityId)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = fTgt.PosXZ,
                    RadiusYalms = 5.0f,
                    TargetEntityId = fTgt.EntityId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 3.5f,
                    StartSec = now,
                    EndSec = _floodStackEnd,
                    IsMandatory = true
                });
            }

            // Maddening Orchestra + Surprise Flare/Holy
            if (_flareTbActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidChaoticFlareTB,
                    TriggerAtSec = _flareTbEnd,
                    Severity = 5,
                    HintCode = "dmad_chaotic_flare_tb",
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            for (var s = 0; s < 8; s++)
            {
                if (s == world.PlayerSlot || !world.TryGetPartyMember(s, out var m) || m.IsDead)
                    continue;
                if (_surpriseFlareMask.Has(s))
                    sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, 25f, now, _surpriseFlareEnd, HazardCertainty.AllyOwnedDynamic, m.EntityId, AidFlareDiffusion, dangerWeight: 3f, actionId: AidFlareDiffusion));
                else if (_surpriseHolyMask.Has(s))
                    sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, 6f, now, _surpriseHolyEnd, HazardCertainty.AllyOwnedDynamic, m.EntityId, AidChaoticHoly, dangerWeight: 3f, actionId: AidChaoticHoly));
            }

            // Celestriad 3-element towers
            if (_celestriadOrder[0] != 0)
            {
                var set = _celestriadCasts / 4;
                var slots = default(SlotCandidateBuffer8);
                var count = 0;
                var endSec = now + 7.5f;
                for (var i = 0; i < _celestriadCount && count < 8; i++)
                {
                    if (!_celestriad[i].Active)
                        continue;
                    var elem = _celestriad[i].Element;
                    endSec = _celestriad[i].EndSec;
                    var forbidden = PartyBitMask.Empty;
                    for (var s = 0; s < 8; s++)
                    {
                        var d = _celestriadDebuff[s];
                        if (d is 1 or 2 or 3)
                        {
                            var orderIdx = d == _celestriadOrder[0] ? 0 : d == _celestriadOrder[1] ? 1 : 2;
                            var targetElem = _celestriadOrder[(orderIdx + set + 1) % 3];
                            if (targetElem != elem)
                                forbidden = forbidden.With(s);
                        }
                    }
                    slots[count++] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)(count - 1),
                        AnchorXZ = _celestriad[i].PosXZ,
                        CoreRadiusYalms = 3f,
                        ForbiddenPartyMask = forbidden,
                        IsVitalSlot = true
                    };
                }
                if (count > 0)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidCelestriad,
                        StageIndex = (byte)Math.Clamp(set, 0, 7),
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)count,
                        Slots = slots,
                        ResolveAtSec = endSec,
                        AllowedPartyMask = PartyBitMask.All8
                    });
                }
            }

            // Catastrophic Choice (Quake circle vs Tornado donut)
            if (_choiceActive)
            {
                if (_choiceIsQuake)
                    sink.SubmitHazard(HazardSpec.Circle(_choiceOrigin, 10f, _choiceStartSec, _choiceEndSec, id: AidQuake, dangerWeight: 3f, actionId: AidQuake));
                else
                    sink.SubmitHazard(HazardSpec.Donut(_choiceOrigin, 10f, 40f, _choiceStartSec, _choiceEndSec, id: AidTornado, dangerWeight: 3f, actionId: AidTornado));
            }

            // Stray Apocalypse Exaflare (current + 2 future steps)
            for (var i = 0; i < _exaCount; i++)
            {
                ref readonly var l = ref _exas[i];
                if (l.Left <= 0)
                    continue;
                sink.SubmitTrailingWave(new TrailingWaveSpec
                {
                    WaveId = l.WaveId,
                    OriginXZ = l.NextPos,
                    DirectionXZ = l.Dir,
                    RadiusYalms = 6f,
                    StepDistanceYalms = 7.071f,
                    IntervalSec = 0.5f,
                    FirstHitAtSec = l.NextHitSec,
                    RemainingSteps = l.Left
                });
                sink.SubmitHazard(HazardSpec.Circle(l.NextPos, 6f, l.NextHitSec - 0.35f, l.NextHitSec + 0.15f, id: l.WaveId, dangerWeight: 3f, isTrailingWave: true, actionId: AidStrayApocalypseExaFlare));
                var steps = Math.Min(2, l.Left - 1);
                for (var s = 1; s <= steps; s++)
                {
                    var fp = l.NextPos + l.Dir * (7.071f * s);
                    var ft = l.NextHitSec + 0.5f * s;
                    sink.SubmitFutureHazard(HazardSpec.Circle(fp, 6f, ft - 0.35f, ft + 0.15f, id: l.WaveId + (uint)s, dangerWeight: 2.5f, isTrailingWave: true, actionId: AidStrayApocalypseExaFlare));
                }
            }

            // Stray Entropy party spreads
            if (_entropyActive)
            {
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var p = world.Party[i];
                    if (p.IsDead || p.EntityId == world.Player.EntityId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(p.PosXZ, 5f, _entropyStartSec, _entropyEndSec, HazardCertainty.AllyOwnedDynamic, p.EntityId, AidStrayEntropySpread, dangerWeight: 2.5f, actionId: AidStrayEntropySpread));
                }
            }

            // P5 Forsaken circles & stack
            for (var i = 0; i < _forsakenCount; i++)
            {
                ref readonly var c = ref _forsakenCircles[i];
                sink.SubmitHazard(HazardSpec.Circle(c.PosXZ, 8f, c.StartSec, c.EndSec, id: c.ActionId * 16u + (uint)i, dangerWeight: 5.0f, actionId: c.ActionId));
            }
            if (_forsakenStackActive && world.TryFindActor(_forsakenStackTarget, out var fStack) && !fStack.IsDead && fStack.EntityId != world.Player.EntityId)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = fStack.PosXZ,
                    RadiusYalms = 3.0f,
                    TargetEntityId = fStack.EntityId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 2.5f,
                    StartSec = now,
                    EndSec = _forsakenStackEnd,
                    IsMandatory = false
                });
            }
        }

        private void AddOrUpdateFlood(Vector2 origin, float facing, float startSec, float endSec)
        {
            for (var i = 0; i < _floodCount; i++)
            {
                if (Vector2.DistanceSquared(_floods[i].Origin, origin) <= 1.0f
                    && MathF.Abs(MechanicsMath.NormalizeSignedAngle(_floods[i].Facing - facing)) <= 0.1f)
                {
                    _floods[i].Origin = origin;
                    _floods[i].Facing = facing;
                    if (endSec > _floods[i].EndSec)
                        _floods[i].EndSec = endSec;
                    return;
                }
            }
            if (_floodCount < _floods.Length)
            {
                _floods[_floodCount++] = new RectAoe
                {
                    Seq = _floodSeq++,
                    Origin = origin,
                    Facing = facing,
                    StartSec = startSec,
                    EndSec = endSec,
                    Displayed = true
                };
            }
        }
    }
}

/// <summary>Stateless ECS rule transformer enforcing DMAD arena reset invariants.</summary>
public sealed class DmadArenaRuleTransformer : IDutyRuleTransformer
{
    public void Transform(ReadOnlySpan<MechEvent> events, MechWorld world, DutyEcsBlueprint blueprint)
    {
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind == MechEventKind.MapEffect && ev.AuxParam == 0x00080004u)
            {
                var idx = world.ArenaModifiers.FindByModifierId(DmadEncounterScript.ModIdArenaReset);
                if (idx >= 0)
                    world.MarkDestroyBySlot(world.ArenaModifiers.DenseToSlot[idx]);
            }
        }
    }
}
