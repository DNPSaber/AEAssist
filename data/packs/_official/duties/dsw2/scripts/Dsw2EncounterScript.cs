using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Dsw2;

/// <summary>
/// Dragonsong's Reprise (Ultimate) dynamic cross-phase encounter script (Terr 968, CFC 788).
/// Covers BMR DSW1 (P1 Vault Knights + Intermission) and DSW2 (P2 Thordan - P7 Dragon-King Thordan).
/// Zero hot-path heap allocations, 100% ASCII-only, TrustPolicy compliant.
/// </summary>
public sealed class Dsw2EncounterScript : EcsEncounterModule
{
    public const string Key = "dsw2";
    public const uint MapTerritoryId = 968u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float P1SquareHalfExtent = 22f;
    public const float DefaultCircleRadius = 21f;

    // Preserved legacy/contract constants.
    public const uint AidSanctityOfTheWard = 25569u;
    public const uint IconPrey = 0x004Au;
    public const uint SidPrey = 0x0B7Eu;
    public const uint SidMortalVow = 0xB50u;
    public const uint SidMortalAtonement = 0xB51u;

    // BMR DSW1/DSW2 Entity OIDs.
    private const uint OidBossP2 = 0x313Cu;
    private const uint OidSerAdelphel = 0x3139u;
    private const uint OidSerGrinnaux = 0x313Au;
    private const uint OidSerCharibert = 0x313Bu;
    private const uint OidSerJanlenoux = 0x3158u;
    private const uint OidSerVellguine = 0x3159u;
    private const uint OidSerPaulecrain = 0x315Au;
    private const uint OidSerIgnasse = 0x315Bu;
    private const uint OidSerGuerrique = 0x315Du;
    private const uint OidBrightsphere = 0x330Eu;
    private const uint OidAetherialTear = 0x330Fu;
    private const uint OidVoidzoneFire = 0x1EB686u;
    private const uint OidVoidzoneIce = 0x1EB682u;
    private const uint OidHolyComet = 0x312Fu;
    private const uint OidAzurePrice = 0x313Fu;
    private const uint OidGildedPrice = 0x3140u;
    private const uint OidBossP5 = 0x3143u;
    private const uint OidVoidzoneTwister = 0x1E8910u;
    private const uint OidVoidzoneLiquidHeaven = 0x1EB684u;
    private const uint OidVoidzoneCleanse = 0x1EB685u;
    private const uint OidMeteorCircle = 0x3660u;
    private const uint OidNidhoggP6 = 0x3144u;
    private const uint OidHraesvelgrP6 = 0x3145u;
    private const uint OidScarletPrice = 0x33B6u;
    private const uint OidVoidzoneAkhMorn = 0x1EB683u;
    private const uint OidDragonKingThordan = 0x3148u;

    // P1 Vault Knights (DSW1) Action IDs.
    private const uint AidHoliestOfHoly = 25300u;
    private const uint AidEmptyDimension = 25306u;
    private const uint AidFullDimension = 25307u;
    private const uint AidHolyShieldBash = 25297u;
    private const uint AidHolyBladedanceAoe = 25299u;
    private const uint AidHeavensblaze = 25309u;
    private const uint AidHyperdimensionalSlash = 25302u;
    private const uint AidHyperdimensionalSlashAoeIcon = 25303u;
    private const uint AidHyperdimensionalSlashAoeRest = 25582u;
    private const uint AidFaithUnmoving = 25308u;
    private const uint AidShiningBladeP1 = 25294u;
    private const uint AidBrightFlare = 25295u;
    private const uint AidExecution = 25301u;
    private const uint AidHoliestHallowing = 25296u;
    private const uint AidHeavensflame = 25310u;
    private const uint AidHeavensflameAoe = 25311u;
    private const uint AidBrightbladesSteel = 25292u;
    private const uint AidTheBullsSteel = 25293u;

    // Intermission (Pure of Heart) Action IDs.
    private const uint AidPlanarPrison = 25313u;
    private const uint AidPlanarPrisonVisualPulse = 25580u;
    private const uint AidSpearOfTheFuryIntermission = 25314u;
    private const uint AidShockwave = 25315u;
    private const uint AidPureOfHeart = 25316u;
    private const uint AidShockwaveMitigated = 25368u;
    private const uint AidBrightwing = 25369u;
    private const uint AidSkyblind = 25370u;
    private const uint AidPierce = 26971u;

    // P2 King Thordan Action IDs.
    private const uint AidReappear = 25532u;
    private const uint AidAscalonsMercyConcealedAoe = 25545u;
    private const uint AidAscalonsMight = 25541u;
    private const uint AidStrengthOfTheWard = 25555u;
    private const uint AidLightningStorm = 25548u;
    private const uint AidLightningStormAoe = 25549u;
    private const uint AidSpiralThrust = 25556u;
    private const uint AidHeavyImpactHit1 = 25558u;
    private const uint AidHeavyImpactHit2 = 25559u;
    private const uint AidHeavyImpactHit3 = 25560u;
    private const uint AidHeavyImpactHit4 = 25561u;
    private const uint AidHeavyImpactHit5 = 25562u;
    private const uint AidDragonsRage = 25550u;
    private const uint AidDragonsRageAoe = 25551u;
    private const uint AidDimensionalCollapseAoe = 25564u;
    private const uint AidSkywardLeapP2 = 25565u;
    private const uint AidConviction1Aoe = 25567u;
    private const uint AidAncientQuaga = 25542u;
    private const uint AidHeavenlyHeel = 25543u;
    private const uint AidDragonsGaze = 25552u;
    private const uint AidDragonsGazeAoe = 25553u;
    private const uint AidDragonsGlory = 25554u;
    private const uint AidShiningBladeP2 = 25570u;
    private const uint AidSacredSever = 25571u;
    private const uint AidHiemalStormAoe = 25575u;
    private const uint AidHeavensStakeAoe = 28591u;
    private const uint AidHeavensStakeDonut = 28592u;
    private const uint AidConviction2Aoe = 29564u;
    private const uint AidHolyComet = 25576u;
    private const uint AidHolyCometAoe = 25577u;
    private const uint AidConviction3Aoe = 28651u;
    private const uint AidUltimateEnd = 25533u;
    private const uint AidUltimateEndAoe = 25534u;
    private const uint AidBroadSwingRl = 25536u;
    private const uint AidBroadSwingLr = 25537u;
    private const uint AidBroadSwingAoe = 25538u;
    private const uint AidAethericBurstP2 = 25539u;

    // P3 Nidhogg Action IDs.
    private const uint AidFinalChorus = 26376u;
    private const uint AidFinalChorusAoe = 26377u;
    private const uint AidDiveFromGrace = 26381u;
    private const uint AidDarkHighJump = 26382u;
    private const uint AidDarkSpineshatterDive = 26383u;
    private const uint AidDarkElusiveJump = 26384u;
    private const uint AidDarkdragonDive = 26385u;
    private const uint AidGnashAndLash = 26386u;
    private const uint AidLashAndGnash = 26387u;
    private const uint AidEyeOfTheTyrant = 26388u;
    private const uint AidGnashingWheel = 26389u;
    private const uint AidLashingWheel = 26390u;
    private const uint AidGeirskogul = 26378u;
    private const uint AidDrachenlanceAoe = 26380u;
    private const uint AidDarkdragonDive1 = 26391u;
    private const uint AidDarkdragonDive2 = 26392u;
    private const uint AidDarkdragonDive3 = 26393u;
    private const uint AidDarkdragonDive4 = 26394u;
    private const uint AidSoulTether = 26396u;
    private const uint AidRevengeOfTheHordeP3 = 29750u;

    // P4 The Eyes Action IDs.
    private const uint AidResentment = 26810u;
    private const uint AidHatebound = 26814u;
    private const uint AidFlareStar = 26815u;
    private const uint AidFlareNova = 26817u;
    private const uint AidFlareNovaFail = 26818u;
    private const uint AidMirageDive = 26819u;
    private const uint AidMirageDiveAoe = 26820u;
    private const uint AidSteepInRage = 26813u;
    private const uint AidRevengeOfTheHordeP4 = 26402u;

    // P5 Thordan II Action IDs.
    private const uint AidIncarnation = 27526u;
    private const uint AidWrathOfTheHeavens = 27529u;
    private const uint AidSkywardLeapP5 = 29346u;
    private const uint AidSpiralPierce = 27530u;
    private const uint AidTwistingDive = 27531u;
    private const uint AidCauterize1 = 27533u;
    private const uint AidCauterize2 = 27534u;
    private const uint AidChainLightning = 27535u;
    private const uint AidChainLightningAoe = 27536u;
    private const uint AidAscalonsMercyRevealedAoe = 25547u;
    private const uint AidLiquidHeaven = 27537u;
    private const uint AidAltarFlareAoe = 25573u;
    private const uint AidDeathOfTheHeavens = 27538u;
    private const uint AidSpearOfTheFuryP5 = 27539u;
    private const uint AidDeathstorm = 27540u;
    private const uint AidWingsOfSalvationAoe = 27542u;
    private const uint AidSurrender = 26215u;
    private const uint AidAethericBurstP5 = 27528u;

    // P6 Double Dragons Action IDs.
    private const uint AidDreadWyrmsbreathNormal = 27954u;
    private const uint AidDreadWyrmsbreathGlow = 27955u;
    private const uint AidGreatWyrmsbreathNormal = 27956u;
    private const uint AidGreatWyrmsbreathGlow = 27957u;
    private const uint AidFlameBreath = 27958u;
    private const uint AidIceBreath = 27959u;
    private const uint AidSwirlingBlizzard = 27960u;
    private const uint AidDarkOrb = 27961u;
    private const uint AidHolyOrb = 27962u;
    private const uint AidStaggeringBreath = 27965u;
    private const uint AidMortalVowApply = 27952u;
    private const uint AidMortalVowPass = 27953u;
    private const uint AidAkhAfahN = 27971u;
    private const uint AidAkhAfahH = 27969u;
    private const uint AidAkhAfahNAoe = 27972u;
    private const uint AidAkhAfahHAoe = 27970u;
    private const uint AidHallowedWingsLn = 27939u;
    private const uint AidHallowedWingsLf = 27940u;
    private const uint AidHallowedWingsRn = 27942u;
    private const uint AidHallowedWingsRf = 27943u;
    private const uint AidHallowedWingsAoeLeft = 27941u;
    private const uint AidHallowedWingsAoeRight = 27944u;
    private const uint AidHallowedPlume = 27945u;
    private const uint AidCauterizeN = 27966u;
    private const uint AidWrothFlames = 27973u;
    private const uint AidCauterizeH = 27967u;
    private const uint AidAkhMornFirst = 27974u;
    private const uint AidAkhMornRest = 27975u;
    private const uint AidFlameBlast = 26409u;
    private const uint AidHotWing = 27947u;
    private const uint AidHotWingAoe = 27948u;
    private const uint AidHotTail = 27949u;
    private const uint AidHotTailAoe = 27950u;
    private const uint AidSpreadingFlames = 29739u;
    private const uint AidEntangledFlames = 29740u;
    private const uint AidTouchdown = 27968u;
    private const uint AidTouchdownAoe = 28903u;
    private const uint AidRevengeOfTheHordeP6 = 27937u;

    // P7 Dragon-King Thordan Action IDs.
    private const uint AidShockwaveP7 = 29156u;
    private const uint AidAlternativeEnd = 29752u;
    private const uint AidFlamesOfAscalon = 28049u;
    private const uint AidIceOfAscalon = 28050u;
    private const uint AidExaflaresEdge = 28059u;
    private const uint AidExaflaresEdgeFirst = 28060u;
    private const uint AidExaflaresEdgeRest = 28061u;
    private const uint AidTrinity = 28062u;
    private const uint AidTrinityAoe1 = 28063u;
    private const uint AidTrinityAoe2 = 28064u;
    private const uint AidTrinityAoe3 = 28065u;
    private const uint AidAkhMornsEdge = 28051u;
    private const uint AidAkhMornsEdgeAoeFirstNormal1 = 29452u;
    private const uint AidAkhMornsEdgeAoeFirstNormal2 = 29453u;
    private const uint AidAkhMornsEdgeAoeFirstTanks = 29454u;
    private const uint AidAkhMornsEdgeAoeRestTanks = 28055u;
    private const uint AidGigaflaresEdge = 28057u;
    private const uint AidGigaflaresEdgeAoe1 = 28058u;
    private const uint AidGigaflaresEdgeAoe2 = 28114u;
    private const uint AidGigaflaresEdgeAoe3 = 28115u;
    private const uint AidMornAfahsEdge = 28206u;
    private const uint AidMornAfahsEdgeFirst1 = 29455u;
    private const uint AidMornAfahsEdgeFirst2 = 29456u;
    private const uint AidMornAfahsEdgeFirst3 = 29457u;
    private const uint AidMornAfahsEdgeRest = 28208u;

    // Status IDs.
    private const uint SidPreyBmr = 562u;
    private const uint SidDiscomposed = 2733u;
    private const uint SidJump1 = 3004u;
    private const uint SidJump2 = 3005u;
    private const uint SidJump3 = 3006u;
    private const uint SidJumpCenter = 2755u;
    private const uint SidJumpForward = 2756u;
    private const uint SidJumpBackward = 2757u;
    private const uint SidClawbound = 2775u;
    private const uint SidFangbound = 2776u;
    private const uint SidSkyblind = 2661u;
    private const uint SidDoom = 2976u;
    private const uint SidSpreadingFlames = 2758u;
    private const uint SidEntangledFlames = 2759u;
    private const uint SidBoiling = 2898u;
    private const uint SidFreezing = 2899u;
    private const uint SidIceResistanceDown = 3480u;
    private const uint SidPyretic = 960u;
    private const uint SidGenericMechanic = 2056u;

    // Tether IDs.
    private const uint TetherHolyShieldBash = 84u;
    private const uint TetherHeavensflame = 9u;
    private const uint TetherSpiralPierce = 5u;
    private const uint TetherFlameBreath = 194u;
    private const uint TetherIceBreath = 195u;
    private const uint TetherFlameIceBreathNear = 196u;

    // Headmarker Icon IDs.
    private const uint IconHyperdimensionalSlash = 234u;
    private const uint IconHeavensflameCircle = 281u;
    private const uint IconHeavensflameTriangle = 282u;
    private const uint IconHeavensflameSquare = 283u;
    private const uint IconHeavensflameCross = 284u;
    private const uint IconSacredSever1 = 50u;
    private const uint IconSacredSever2 = 51u;
    private const uint IconSkywardLeapP2 = 330u;
    private const uint IconPreyBmr = 285u;
    private const uint IconSkywardLeapP5 = 14u;
    private const uint IconCauterize = 20u;

    internal const ushort ModIdCircleArena = 10;
    internal const short ModPrioCircleArena = 20;
    internal static readonly ArenaBoundsSpec CircleArenaBounds = ArenaBoundsSpec.Circle(ArenaCenterXZ, DefaultCircleRadius);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Dsw2EncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, P1SquareHalfExtent, P1SquareHalfExtent))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, P1SquareHalfExtent, P1SquareHalfExtent));

        b.Oid(OidBossP2, 1, isBoss: true);
        b.Oid(OidBossP5, 2, isBoss: true);
        b.Oid(OidNidhoggP6, 3, isBoss: true);
        b.Oid(OidHraesvelgrP6, 4, isBoss: true);
        b.Oid(OidDragonKingThordan, 5, isBoss: true);

        b.StayMoveStatus(SidPyretic, StatusFactPolarity.Pyretic);
        b.StayMoveStatus(SidFreezing, StatusFactPolarity.Freezing);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHoliestOfHoly, severity: 3, hintCode: "dsw2_p1_holiest");
        b.CombatHint(CombatHintKind.Interrupt, actionId: AidHoliestHallowing, severity: 4, hintCode: "dsw2_p1_interrupt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBrightbladesSteel, severity: 5, hintCode: "dsw2_p1_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTheBullsSteel, severity: 5, hintCode: "dsw2_p1_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPureOfHeart, severity: 4, hintCode: "dsw2_pure_of_heart");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPierce, severity: 5, hintCode: "dsw2_inter_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAncientQuaga, severity: 4, hintCode: "dsw2_p2_quaga");
        b.CombatHint(CombatHintKind.TankSwap, actionId: AidHeavenlyHeel, severity: 4, hintCode: "dsw2_p2_heel_swap");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAethericBurstP2, severity: 5, hintCode: "dsw2_p2_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRevengeOfTheHordeP3, severity: 5, hintCode: "dsw2_p3_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSteepInRage, severity: 4, hintCode: "dsw2_p4_steep");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRevengeOfTheHordeP4, severity: 5, hintCode: "dsw2_p4_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAethericBurstP5, severity: 5, hintCode: "dsw2_p5_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRevengeOfTheHordeP6, severity: 5, hintCode: "dsw2_p6_enrage");

        b.Transformer(new Dsw2ArenaRuleTransformer());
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
        // 15 ModulePersistent components (<= DefaultInitialPoolCapacity 32).
        ActivatePersistentComponent(new Dsw2ArenaAndHintsComponent(this));
        ActivatePersistentComponent(new Dsw2P1VaultKnightsComponent(this));
        ActivatePersistentComponent(new Dsw2IntermissionComponent(this));
        ActivatePersistentComponent(new Dsw2P2AscalonAndBroadSwingComponent(this));
        ActivatePersistentComponent(new Dsw2P2StrengthOfTheWardComponent(this));
        ActivatePersistentComponent(new Dsw2P2SanctityGazeAndChargesComponent(this));
        ActivatePersistentComponent(new Dsw2P2SanctityMeteorComponent(this));
        ActivatePersistentComponent(new Dsw2P2DiscomposedComponent(this));
        ActivatePersistentComponent(new Dsw2P3NidhoggComponent(this));
        ActivatePersistentComponent(new Dsw2P4EyesComponent(this));
        ActivatePersistentComponent(new Dsw2P5WrathAndDeathComponent(this));
        ActivatePersistentComponent(new Dsw2P6WyrmsAndWingsComponent(this));
        ActivatePersistentComponent(new Dsw2P6WrothAndTouchdownComponent(this));
        ActivatePersistentComponent(new Dsw2P6MortalVowTracker(this));
        ActivatePersistentComponent(new Dsw2P7DragonKingComponent(this));
    }

    private static int ResolveSlot(in EncounterActor actor)
    {
        if (actor.PartySlot >= 0 && actor.PartySlot < 8)
            return actor.PartySlot;
        return actor.IsPlayer ? 0 : -1;
    }

    private static void AddPendingIconTarget(ulong[] pendingIds, ref int pendingCount, ulong targetId)
    {
        if (targetId == 0UL)
            return;
        for (var i = 0; i < pendingCount; i++)
        {
            if (pendingIds[i] == targetId)
                return;
        }
        if (pendingCount < pendingIds.Length)
            pendingIds[pendingCount++] = targetId;
    }

    private static void AddPendingIconValue(ulong[] pendingIds, int[] pendingVals, ref int pendingCount, ulong targetId, int value)
    {
        if (targetId == 0UL)
            return;
        for (var i = 0; i < pendingCount; i++)
        {
            if (pendingIds[i] == targetId)
            {
                pendingVals[i] = value;
                return;
            }
        }
        if (pendingCount < pendingIds.Length)
        {
            pendingIds[pendingCount] = targetId;
            pendingVals[pendingCount] = value;
            pendingCount++;
        }
    }

    private static void FlushPendingIconMask(in EncounterWorldView world, ulong[] pendingIds, ref int pendingCount, ref PartyBitMask mask)
    {
        for (var i = pendingCount - 1; i >= 0; i--)
        {
            if (world.TryFindPartySlot(pendingIds[i], out var slot) && (uint)slot < 8u)
            {
                mask = mask.With(slot);
                pendingIds[i] = pendingIds[--pendingCount];
            }
        }
    }

    private static void FlushPendingIconValues(in EncounterWorldView world, ulong[] pendingIds, int[] pendingVals, ref int pendingCount, int[] targetValues)
    {
        for (var i = pendingCount - 1; i >= 0; i--)
        {
            if (world.TryFindPartySlot(pendingIds[i], out var slot) && (uint)slot < 8u)
            {
                targetValues[slot] = pendingVals[i];
                pendingCount--;
                pendingIds[i] = pendingIds[pendingCount];
                pendingVals[i] = pendingVals[pendingCount];
            }
        }
    }

    private static float ResolveEndSec(in ActorCastInfo cast, float nowSec, float fallbackSec)
    {
        return cast.EndSec > nowSec + 0.05f ? cast.EndSec : nowSec + fallbackSec;
    }

    private static float FacingTo(Vector2 from, Vector2 to)
    {
        var d = to - from;
        return d.LengthSquared() > 1e-6f ? MechanicsMath.FacingFromDirection(d) : 0f;
    }

    private sealed class EventObjTtlTracker
    {
        private readonly ulong[] _ids = new ulong[32];
        private readonly float[] _firstSeen = new float[32];
        private int _count;

        public void Clear() => _count = 0;

        public bool IsActive(ulong entityId, float nowSec, float ttlSec)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_ids[i] == entityId)
                    return nowSec - _firstSeen[i] <= ttlSec;
            }
            if (_count < _ids.Length)
            {
                _ids[_count] = entityId;
                _firstSeen[_count] = nowSec;
                _count++;
            }
            return true;
        }
    }

    /// <summary>Dynamic square/circle arena switching and cross-phase raidwide/TB/interrupt/enrage hints.</summary>
    private sealed class Dsw2ArenaAndHintsComponent : EncounterComponent
    {
        private bool _hintActive;
        private CombatHintKind _hintKind;
        private uint _hintActionId;
        private byte _hintSeverity;
        private float _hintExpireSec;
        private ulong _hintSourceId;
        private ulong _hintTargetId;
        private string _hintCode = "dsw2_raidwide";
        private bool _isSquareArena = true;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2ArenaAndHintsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _hintActive = false;
            _hintExpireSec = 0f;
            _hintActionId = 0u;
            _hintSourceId = 0UL;
            _hintTargetId = 0UL;
            _isSquareArena = true;
            ((Dsw2EncounterScript)Module).ClearArenaModifierSynced(ModIdCircleArena);
        }

        private void EnsureSquareArena()
        {
            if (!_isSquareArena)
            {
                _isSquareArena = true;
                ((Dsw2EncounterScript)Module).ClearArenaModifierSynced(ModIdCircleArena);
            }
        }

        private void EnsureCircleArena()
        {
            if (_isSquareArena)
            {
                _isSquareArena = false;
                ((Dsw2EncounterScript)Module).SetArenaModifierSynced(ModIdCircleArena, ModPrioCircleArena, ArenaModifierOp.ReplaceOuter, in CircleArenaBounds);
            }
        }

        private void TriggerHint(CombatHintKind kind, uint aid, byte severity, string code, ulong srcId, ulong dstId, float expireSec)
        {
            _hintActive = true;
            _hintKind = kind;
            _hintActionId = aid;
            _hintSeverity = severity;
            _hintCode = code;
            _hintSourceId = srcId;
            _hintTargetId = dstId;
            _hintExpireSec = expireSec;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var aid = cast.ActionId;
            switch (aid)
            {
                case AidHoliestOfHoly:
                case AidHoliestHallowing:
                case AidFullDimension:
                case AidHyperdimensionalSlash:
                    EnsureSquareArena();
                    break;
                case AidPureOfHeart:
                case AidStrengthOfTheWard:
                case AidSanctityOfTheWard:
                case AidUltimateEnd:
                case AidFinalChorus:
                case AidHatebound:
                case AidIncarnation:
                case AidDreadWyrmsbreathNormal:
                case AidDreadWyrmsbreathGlow:
                case AidAncientQuaga:
                case AidHeavenlyHeel:
                    EnsureCircleArena();
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var aid = cast.ActionId;
            switch (aid)
            {
                case AidReappear:
                case AidUltimateEndAoe:
                    EnsureCircleArena();
                    if (aid == AidUltimateEndAoe)
                        TriggerHint(CombatHintKind.Raidwide, aid, 4, "dsw2_p2_ultimate_end", caster.EntityId, 0UL, nowSec + 2.5f);
                    break;
                case AidShockwave:
                case AidShockwaveMitigated:
                    TriggerHint(CombatHintKind.Raidwide, aid, 3, "dsw2_inter_shockwave", caster.EntityId, 0UL, nowSec + 1.5f);
                    break;
                case AidFinalChorusAoe:
                    EnsureCircleArena();
                    TriggerHint(CombatHintKind.Raidwide, aid, 4, "dsw2_p3_final_chorus", caster.EntityId, 0UL, nowSec + 2.5f);
                    break;
                case AidResentment:
                    EnsureCircleArena();
                    TriggerHint(CombatHintKind.Raidwide, aid, 4, "dsw2_p4_resentment", caster.EntityId, 0UL, nowSec + 2.5f);
                    break;
                case AidSurrender:
                    EnsureCircleArena();
                    TriggerHint(CombatHintKind.Mitigation, aid, 3, "dsw2_p5_surrender", caster.EntityId, 0UL, nowSec + 3.0f);
                    break;
                case AidShockwaveP7:
                    EnsureCircleArena();
                    TriggerHint(CombatHintKind.Raidwide, aid, 4, "dsw2_p7_shockwave", caster.EntityId, 0UL, nowSec + 2.5f);
                    break;
                case AidAlternativeEnd:
                    EnsureCircleArena();
                    TriggerHint(CombatHintKind.Raidwide, aid, 4, "dsw2_p7_alt_end", caster.EntityId, 0UL, nowSec + 3.0f);
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_hintActive && world.NowSec > _hintExpireSec)
                _hintActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_hintActive)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = _hintKind,
                SourceEntityId = _hintSourceId,
                TargetEntityId = _hintTargetId,
                TargetPartyMask = PartyBitMask.All8,
                ActionOrStatusId = _hintActionId,
                TriggerAtSec = _hintExpireSec,
                Severity = _hintSeverity,
                HintCode = _hintCode
            });
        }
    }

    /// <summary>P1 Vault Knights (DSW1): Dimension, ShieldBash/Bladedance, Heavensblaze, HyperdimensionalSlash, FaithUnmoving, ShiningBlade, Heavensflame.</summary>
    private sealed class Dsw2P1VaultKnightsComponent : EncounterComponent
    {
        private struct ActiveShape
        {
            public bool Active;
            public uint Id;
            public HazardShape Shape;
            public Vector2 Origin;
            public float Facing;
            public float P1;
            public float P2;
            public float StartSec;
            public float EndSec;
            public ulong OwnerId;
        }

        private readonly ActiveShape[] _shapes = new ActiveShape[16];
        private readonly ulong[] _laserTargetIds = new ulong[4];
        private int _laserCount;
        private float _laserEndSec;
        private readonly int[] _playStationIcons = new int[8];
        private readonly ulong[] _psPendingIds = new ulong[8];
        private readonly int[] _psPendingCodes = new int[8];
        private int _psPendingCount;
        private float _heavensflameEndSec;
        private bool _faithActive;
        private Vector2 _faithOrigin;
        private float _faithStartSec;
        private float _faithEndSec;
        private ulong _bladedanceTankId;
        private Vector2 _bladedanceOrigin;
        private float _bladedanceEndSec;
        private ulong _executionTankId;
        private float _executionEndSec;
        private ulong _heavensblazeTargetId;
        private float _heavensblazeEndSec;
        private ulong _tetherTankTargetId;
        private ulong _tetherSourceId;
        private float _tetherEndSec;
        private bool _tetherUntethered;
        private readonly ulong[] _chainSrcIds = new ulong[4];
        private readonly ulong[] _chainDstIds = new ulong[4];
        private int _chainCount;
        private float _chainEndSec;
        private readonly EventObjTtlTracker _tearTtl = new();

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P1VaultKnightsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_shapes, 0, _shapes.Length);
            Array.Clear(_laserTargetIds, 0, _laserTargetIds.Length);
            _tearTtl.Clear();
            _laserCount = 0;
            _laserEndSec = 0f;
            Array.Clear(_playStationIcons, 0, _playStationIcons.Length);
            _psPendingCount = 0;
            _heavensflameEndSec = 0f;
            _faithActive = false;
            _bladedanceTankId = 0UL;
            _bladedanceEndSec = 0f;
            _executionTankId = 0UL;
            _executionEndSec = 0f;
            _heavensblazeTargetId = 0UL;
            _heavensblazeEndSec = 0f;
            _tetherTankTargetId = 0UL;
            _tetherSourceId = 0UL;
            _tetherEndSec = 0f;
            _tetherUntethered = false;
            Array.Clear(_chainSrcIds, 0, _chainSrcIds.Length);
            Array.Clear(_chainDstIds, 0, _chainDstIds.Length);
            _chainCount = 0;
            _chainEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidEmptyDimension);
            sink.RegisterOwnedActionId(AidFullDimension);
            sink.RegisterOwnedActionId(AidHolyShieldBash);
            sink.RegisterOwnedActionId(AidHolyBladedanceAoe);
            sink.RegisterOwnedActionId(AidHeavensblaze);
            sink.RegisterOwnedActionId(AidHyperdimensionalSlashAoeIcon);
            sink.RegisterOwnedActionId(AidHyperdimensionalSlashAoeRest);
            sink.RegisterOwnedActionId(AidFaithUnmoving);
            sink.RegisterOwnedActionId(AidShiningBladeP1);
            sink.RegisterOwnedActionId(AidBrightFlare);
            sink.RegisterOwnedActionId(AidExecution);
            sink.RegisterOwnedActionId(AidHeavensflameAoe);
            sink.RegisterOwnedHeadmarkerId(IconHyperdimensionalSlash);
            sink.RegisterOwnedHeadmarkerId(IconHeavensflameCircle);
            sink.RegisterOwnedHeadmarkerId(IconHeavensflameTriangle);
            sink.RegisterOwnedHeadmarkerId(IconHeavensflameSquare);
            sink.RegisterOwnedHeadmarkerId(IconHeavensflameCross);
            sink.RegisterOwnedTetherId(TetherHolyShieldBash);
            sink.RegisterOwnedTetherId(TetherHeavensflame);
        }

        private void AddShape(uint id, HazardShape shape, Vector2 origin, float facing, float p1, float p2, float startSec, float endSec, ulong ownerId)
        {
            var freeIdx = -1;
            for (var i = 0; i < _shapes.Length; i++)
            {
                if (_shapes[i].Active && _shapes[i].OwnerId == ownerId && _shapes[i].Id == id)
                {
                    _shapes[i] = new ActiveShape { Active = true, Id = id, Shape = shape, Origin = origin, Facing = facing, P1 = p1, P2 = p2, StartSec = startSec, EndSec = endSec, OwnerId = ownerId };
                    return;
                }
                if (!_shapes[i].Active && freeIdx < 0)
                    freeIdx = i;
            }
            if (freeIdx >= 0)
                _shapes[freeIdx] = new ActiveShape { Active = true, Id = id, Shape = shape, Origin = origin, Facing = facing, P1 = p1, P2 = p2, StartSec = startSec, EndSec = endSec, OwnerId = ownerId };
        }

        private void ClearShapeByOwner(ulong ownerId, uint id)
        {
            for (var i = 0; i < _shapes.Length; i++)
            {
                if (_shapes[i].Active && _shapes[i].Id == id && (ownerId == 0UL || _shapes[i].OwnerId == ownerId))
                    _shapes[i].Active = false;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidBrightsphere)
                AddShape(AidBrightFlare, HazardShape.Circle, actor.PosXZ, 0f, 9f, 0f, nowSec, nowSec + 6.0f, actor.EntityId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = ResolveEndSec(in cast, nowSec, 5.0f);
            switch (cast.ActionId)
            {
                case AidEmptyDimension:
                    AddShape(AidEmptyDimension, HazardShape.Donut, origin, 0f, 70f, 6f, nowSec, end, caster.EntityId);
                    break;
                case AidFullDimension:
                    AddShape(AidFullDimension, HazardShape.Circle, origin, 0f, 6f, 0f, nowSec, end, caster.EntityId);
                    break;
                case AidHeavensblaze:
                    _heavensblazeTargetId = cast.TargetEntityId;
                    _heavensblazeEndSec = end;
                    break;
                case AidFaithUnmoving:
                    _faithActive = true;
                    _faithOrigin = origin;
                    _faithStartSec = nowSec;
                    _faithEndSec = ResolveEndSec(in cast, nowSec, 4.0f);
                    break;
                case AidBrightFlare:
                    var bfStart = nowSec;
                    for (var i = 0; i < _shapes.Length; i++)
                    {
                        if (_shapes[i].Active && _shapes[i].Id == AidBrightFlare && _shapes[i].OwnerId == caster.EntityId)
                        {
                            bfStart = _shapes[i].StartSec;
                            break;
                        }
                    }
                    AddShape(AidBrightFlare, HazardShape.Circle, origin, 0f, 9f, 0f, bfStart, ResolveEndSec(in cast, nowSec, 1.0f), caster.EntityId);
                    break;
                case AidHeavensflame:
                    _heavensflameEndSec = ResolveEndSec(in cast, nowSec, 7.0f);
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidEmptyDimension:
                case AidFullDimension:
                case AidBrightFlare:
                    ClearShapeByOwner(caster.EntityId, cast.ActionId);
                    break;
                case AidHeavensblaze:
                    _heavensblazeTargetId = 0UL;
                    break;
                case AidFaithUnmoving:
                    _faithActive = false;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidBrightFlare:
                    ClearShapeByOwner(caster.EntityId, AidBrightFlare);
                    break;
                case AidHolyShieldBash:
                    _tetherSourceId = 0UL;
                    _tetherTankTargetId = 0UL;
                    _tetherUntethered = false;
                    _bladedanceTankId = cast.TargetEntityId;
                    _bladedanceOrigin = caster.PosXZ;
                    _bladedanceEndSec = nowSec + 5.0f;
                    break;
                case AidHolyBladedanceAoe:
                    _bladedanceOrigin = caster.PosXZ;
                    break;
                case AidHyperdimensionalSlashAoeRest:
                    _laserCount = 0;
                    _laserEndSec = 0f;
                    break;
                case AidShiningBladeP1:
                    var dst = cast.HasLocation ? cast.LocationXZ : caster.PosXZ + MechanicsMath.DirectionFromFacing(cast.RotationRad) * 20f;
                    var len = (dst - caster.PosXZ).Length();
                    if (len > 1f)
                        AddShape(AidShiningBladeP1, HazardShape.Rect, caster.PosXZ, FacingTo(caster.PosXZ, dst), len, 3f, nowSec, nowSec + 1.8f, caster.EntityId);
                    _executionTankId = caster.TargetId;
                    _executionEndSec = nowSec + 5.0f;
                    break;
                case AidExecution:
                    _executionTankId = 0UL;
                    break;
                case AidHeavensflameAoe:
                    _heavensflameEndSec = 0f;
                    Array.Clear(_playStationIcons, 0, _playStationIcons.Length);
                    break;
                case AidReappear:
                case AidUltimateEndAoe:
                    _tearTtl.Clear();
                    break;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherHolyShieldBash && (source.DataId == OidSerAdelphel || source.DataId == OidSerJanlenoux))
            {
                _tetherSourceId = source.EntityId;
                _tetherTankTargetId = tether.TargetEntityId;
                _tetherEndSec = nowSec + 8.0f;
                _tetherUntethered = false;
            }
            else if (tether.TetherId == TetherHeavensflame)
            {
                _chainEndSec = nowSec + 9.0f;
                if (source.EntityId != 0UL && tether.TargetEntityId != 0UL)
                {
                    for (var i = 0; i < _chainCount; i++)
                    {
                        if ((_chainSrcIds[i] == source.EntityId && _chainDstIds[i] == tether.TargetEntityId)
                            || (_chainSrcIds[i] == tether.TargetEntityId && _chainDstIds[i] == source.EntityId))
                            return;
                    }
                    if (_chainCount < _chainSrcIds.Length)
                    {
                        _chainSrcIds[_chainCount] = source.EntityId;
                        _chainDstIds[_chainCount] = tether.TargetEntityId;
                        _chainCount++;
                    }
                }
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if ((tether.TetherId == 0u || tether.TetherId == TetherHolyShieldBash) && _tetherSourceId != 0UL && source.EntityId == _tetherSourceId)
            {
                if (!_tetherUntethered)
                {
                    _tetherUntethered = true;
                    _tetherEndSec = MathF.Min(_tetherEndSec, nowSec + 0.5f);
                }
            }
            else if (tether.TetherId == 0u || tether.TetherId == TetherHeavensflame)
            {
                for (var i = _chainCount - 1; i >= 0; i--)
                {
                    var matchSource = _chainSrcIds[i] == source.EntityId || _chainDstIds[i] == source.EntityId;
                    var matchTarget = tether.TargetEntityId != 0UL
                        && (_chainSrcIds[i] == tether.TargetEntityId || _chainDstIds[i] == tether.TargetEntityId);
                    if (matchSource || matchTarget)
                    {
                        _chainCount--;
                        _chainSrcIds[i] = _chainSrcIds[_chainCount];
                        _chainDstIds[i] = _chainDstIds[_chainCount];
                        _chainSrcIds[_chainCount] = 0UL;
                        _chainDstIds[_chainCount] = 0UL;
                    }
                }
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolvedTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            switch (iconId)
            {
                case IconHyperdimensionalSlash:
                    _laserEndSec = nowSec + 6.0f;
                    if (resolvedTargetId != 0UL && _laserCount < _laserTargetIds.Length)
                    {
                        var exists = false;
                        for (var i = 0; i < _laserCount; i++)
                            if (_laserTargetIds[i] == resolvedTargetId) exists = true;
                        if (!exists) _laserTargetIds[_laserCount++] = resolvedTargetId;
                    }
                    break;
                case IconHeavensflameCircle:
                case IconHeavensflameTriangle:
                case IconHeavensflameSquare:
                case IconHeavensflameCross:
                    var code = (int)(iconId - IconHeavensflameCircle + 1u);
                    if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                    {
                        AddPendingIconValue(_psPendingIds, _psPendingCodes, ref _psPendingCount, targetEntityId, code);
                    }
                    else
                    {
                        var slot = ResolveSlot(in actor);
                        if ((uint)slot < 8u)
                            _playStationIcons[slot] = code;
                    }
                    _heavensflameEndSec = nowSec + 10.0f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = 0; i < _shapes.Length; i++)
            {
                if (!_shapes[i].Active)
                    continue;
                if (now > _shapes[i].EndSec + 0.15f)
                {
                    _shapes[i].Active = false;
                }
                else if (_shapes[i].Id == AidBrightFlare && _shapes[i].OwnerId != 0UL && world.TryFindActor(_shapes[i].OwnerId, out var sphere))
                {
                    _shapes[i].Origin = sphere.PosXZ;
                }
            }
            if (_faithActive && now > _faithEndSec + 0.2f)
                _faithActive = false;
            if (_laserCount > 0 && now > _laserEndSec + 0.5f)
                _laserCount = 0;
            if (_bladedanceTankId != 0UL && now > _bladedanceEndSec)
                _bladedanceTankId = 0UL;
            if (_executionTankId != 0UL && now > _executionEndSec)
                _executionTankId = 0UL;
            if (_heavensblazeTargetId != 0UL && now > _heavensblazeEndSec + 0.3f)
                _heavensblazeTargetId = 0UL;
            if (_tetherSourceId != 0UL && now > _tetherEndSec)
            {
                _tetherSourceId = 0UL;
                _tetherTankTargetId = 0UL;
                _tetherUntethered = false;
            }
            if (_heavensflameEndSec > 0f && now > _heavensflameEndSec + 0.5f)
            {
                _heavensflameEndSec = 0f;
                _psPendingCount = 0;
                Array.Clear(_playStationIcons, 0, _playStationIcons.Length);
            }
            if (_psPendingCount > 0)
                FlushPendingIconValues(in world, _psPendingIds, _psPendingCodes, ref _psPendingCount, _playStationIcons);
            if (_chainEndSec > 0f && now > _chainEndSec)
            {
                _chainEndSec = 0f;
                _chainCount = 0;
                Array.Clear(_chainSrcIds, 0, _chainSrcIds.Length);
                Array.Clear(_chainDstIds, 0, _chainDstIds.Length);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            var earliestBrightFlareEnd = float.MaxValue;
            for (var i = 0; i < _shapes.Length; i++)
            {
                if (_shapes[i].Active && _shapes[i].Id == AidBrightFlare && _shapes[i].EndSec < earliestBrightFlareEnd)
                    earliestBrightFlareEnd = _shapes[i].EndSec;
            }

            for (var i = 0; i < _shapes.Length; i++)
            {
                ref readonly var s = ref _shapes[i];
                if (!s.Active)
                    continue;
                if (s.Id == AidBrightFlare)
                {
                    var isCurrent = s.EndSec <= earliestBrightFlareEnd + 0.8f;
                    var bfStart = isCurrent
                        ? MathF.Max(now, s.EndSec - 2.6f)
                        : MathF.Max(now, earliestBrightFlareEnd);
                    var bf = HazardSpec.Circle(s.Origin, s.P1, bfStart, s.EndSec, ownerEntityId: s.OwnerId, id: AidBrightFlare ^ ((uint)i << 20), dangerWeight: 3.5f, actionId: AidBrightFlare);
                    if (isCurrent)
                        sink.SubmitHazard(in bf);
                    else
                        sink.SubmitFutureHazard(in bf);
                    continue;
                }
                var h = s.Shape switch
                {
                    HazardShape.Donut => HazardSpec.Donut(s.Origin, s.P2, s.P1, s.StartSec, s.EndSec, ownerEntityId: s.OwnerId, id: s.Id, actionId: s.Id),
                    HazardShape.Rect => HazardSpec.Rect(s.Origin, s.Facing, s.P1, s.P2, s.StartSec, s.EndSec, ownerEntityId: s.OwnerId, id: s.Id, actionId: s.Id),
                    _ => HazardSpec.Circle(s.Origin, s.P1, s.StartSec, s.EndSec, ownerEntityId: s.OwnerId, id: s.Id, actionId: s.Id)
                };
                sink.SubmitHazard(in h);
            }

            // Aetherial Tears proximity danger (r = 9).
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidAetherialTear && !a.IsDead && _tearTtl.IsActive(a.EntityId, now, 45.0f))
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 9f, now, now + 0.5f, ownerEntityId: a.EntityId, id: OidAetherialTear ^ unchecked((uint)a.EntityId), actionId: AidHyperdimensionalSlash));
            }

            if (_tetherSourceId != 0UL && world.TryFindActor(_tetherSourceId, out var src) && world.TryFindActor(_tetherTankTargetId, out var dst))
            {
                sink.SubmitHazard(HazardSpec.Rect(src.PosXZ, FacingTo(src.PosXZ, dst.PosXZ), 80f, 4f, now, _tetherEndSec, ownerEntityId: _tetherSourceId, id: AidHolyShieldBash, actionId: AidHolyShieldBash));
            }

            if (_bladedanceTankId != 0UL && world.TryFindActor(_bladedanceTankId, out var bdTank))
            {
                sink.SubmitHazard(HazardSpec.Cone(_bladedanceOrigin, FacingTo(_bladedanceOrigin, bdTank.PosXZ), 16f, MathF.PI * 0.25f, now, _bladedanceEndSec, id: AidHolyBladedanceAoe, actionId: AidHolyBladedanceAoe));
            }

            if (_psPendingCount > 0)
                FlushPendingIconValues(in world, _psPendingIds, _psPendingCodes, ref _psPendingCount, _playStationIcons);

            if (_heavensblazeTargetId != 0UL && world.TryFindActor(_heavensblazeTargetId, out var hbTarget))
            {
                var forbiddenMask = PartyBitMask.Empty;
                if (_bladedanceTankId != 0UL && world.TryFindPartySlot(_bladedanceTankId, out var bdSlot) && (uint)bdSlot < 8u)
                    forbiddenMask = forbiddenMask.With(bdSlot);
                var stackMask = PartyBitMask.All8 & ~forbiddenMask;
                var selfSlot = world.PlayerSlot;
                var selfForbidden = (_bladedanceTankId != 0UL && _bladedanceTankId == world.Player.EntityId)
                    || ((uint)selfSlot < 8u && forbiddenMask.Has(selfSlot));

                if (selfForbidden)
                {
                    var hazStart = MathF.Max(now, _heavensblazeEndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        hbTarget.PosXZ, 4f, hazStart, _heavensblazeEndSec,
                        HazardCertainty.DeterministicStatic, _heavensblazeTargetId, AidHeavensblaze,
                        dangerWeight: 3f, targetPartyMask: forbiddenMask, actionId: AidHeavensblaze));
                }
                else if (_heavensblazeTargetId == world.Player.EntityId)
                {
                    Span<ulong> excluded = stackalloc ulong[1];
                    excluded[0] = _heavensblazeTargetId;
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 4f, forbiddenMask, excluded, out var gatherCenter, out var gatherRadius))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            RadiusYalms = gatherRadius,
                            TargetEntityId = 0UL,
                            TargetPartyMask = stackMask,
                            Weight = 5.5f,
                            StartSec = now,
                            EndSec = _heavensblazeEndSec,
                            IsMandatory = true
                        });
                    }
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = hbTarget.PosXZ,
                        RadiusYalms = 3.2f,
                        TargetEntityId = _heavensblazeTargetId,
                        IsPartyStack = true,
                        TargetPartyMask = stackMask,
                        Weight = 5.5f,
                        StartSec = now,
                        EndSec = _heavensblazeEndSec,
                        IsMandatory = true
                    });
                }
            }

            if (_laserCount > 0)
            {
                var selfLaser = false;
                for (var i = 0; i < _laserCount; i++)
                {
                    if (_laserTargetIds[i] == world.Player.EntityId) selfLaser = true;
                    if (!world.TryFindActor(_laserTargetIds[i], out var lTarget))
                        continue;
                    var dir = FacingTo(ArenaCenterXZ, lTarget.PosXZ);
                    var cert = lTarget.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic;
                    if (!selfLaser || lTarget.EntityId != world.Player.EntityId)
                        sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ, dir, 70f, 4f, now, _laserEndSec, certainty: cert, ownerEntityId: lTarget.EntityId, id: AidHyperdimensionalSlashAoeIcon ^ unchecked((uint)(i + 1)), actionId: AidHyperdimensionalSlashAoeIcon));
                }
                if (selfLaser)
                {
                    sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.Mitigation, ActionOrStatusId = AidHyperdimensionalSlashAoeIcon, TriggerAtSec = _laserEndSec, Severity = 3, HintCode = "dsw2_p1_laser_out" });
                }
            }

            if (_executionTankId != 0UL && world.TryFindActor(_executionTankId, out var exTank))
            {
                sink.SubmitHazard(HazardSpec.Circle(exTank.PosXZ, 5f, now, _executionEndSec, exTank.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic, _executionTankId, AidExecution, actionId: AidExecution));
            }

            if (_faithActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _faithOrigin,
                    DistanceYalms = 16f,
                    StartSec = _faithStartSec,
                    EndSec = _faithEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            var emittedChainBand = false;
            if (_heavensflameEndSec > 0f)
            {
                var selfSlot = world.PlayerSlot >= 0 ? world.PlayerSlot : 0;
                var selfIcon = (uint)selfSlot < 8u ? _playStationIcons[selfSlot] : 0;
                for (var s = 0; s < 8; s++)
                {
                    if (!world.TryGetPartyMember(s, out var member))
                        continue;
                    if (member.EntityId != world.Player.EntityId)
                        sink.SubmitHazard(HazardSpec.Circle(member.PosXZ, 10f, now, _heavensflameEndSec, HazardCertainty.AllyOwnedDynamic, member.EntityId, AidHeavensflameAoe ^ unchecked((uint)(s + 1)), actionId: AidHeavensflameAoe));
                    if (selfIcon != 0 && s != selfSlot && _playStationIcons[s] == selfIcon)
                    {
                        emittedChainBand = true;
                        sink.SubmitCoupledBand(new CoupledBandSpec
                        {
                            RuleId = AidHeavensflameAoe,
                            Kind = CoupledBandKind.PairDistanceBand,
                            PartnerEntityId = member.EntityId,
                            AnchorXZ = member.PosXZ,
                            MinDistanceYalms = 32f,
                            StartSec = now,
                            EndSec = _heavensflameEndSec,
                            Weight = 3.0f
                        });
                    }
                }
            }

            if (!emittedChainBand && _chainEndSec > now && _chainCount > 0)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _chainCount; i++)
                {
                    var partnerId = _chainSrcIds[i] == selfId ? _chainDstIds[i]
                        : _chainDstIds[i] == selfId ? _chainSrcIds[i]
                        : 0UL;
                    if (partnerId != 0UL && world.TryFindActor(partnerId, out var partner) && !partner.IsDead)
                    {
                        sink.SubmitCoupledBand(new CoupledBandSpec
                        {
                            RuleId = AidHeavensflame,
                            Kind = CoupledBandKind.PairDistanceBand,
                            PartnerEntityId = partnerId,
                            AnchorXZ = partner.PosXZ,
                            MinDistanceYalms = 32f,
                            StartSec = now,
                            EndSec = _chainEndSec,
                            Weight = 3.0f
                        });
                        break;
                    }
                }
            }
        }
    }

    // Keep the identity with the area when an earlier cast expires.
    private struct TimedArea
    {
        public uint Id;
        public ulong CasterId;
        public Vector2 PosXZ;
        public float EndSec;
    }

    /// <summary>Intermission (Pure of Heart): Brightwing closest-2 cone baits + Skyblind debuff &amp; puddles.</summary>
    private sealed class Dsw2IntermissionComponent : EncounterComponent
    {
        private bool _active;
        private float _activeUntilSec;
        private int _brightwingCasts;
        private readonly ulong[] _baitedIds = new ulong[8];
        private int _baitedCount;
        private PartyBitMask _skyblindMask;
        private readonly float[] _skyblindUntil = new float[8];
        private readonly TimedArea[] _puddles = new TimedArea[8];
        private uint _puddleSequence;
        private int _puddleCount;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2IntermissionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _activeUntilSec = 0f;
            _brightwingCasts = 0;
            _baitedCount = 0;
            _skyblindMask = PartyBitMask.Empty;
            Array.Clear(_skyblindUntil);
            _puddleCount = 0;
            _puddleSequence = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPlanarPrisonVisualPulse);
            sink.RegisterOwnedActionId(AidBrightwing);
            sink.RegisterOwnedActionId(AidSkyblind);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidPureOfHeart || cast.ActionId == AidSpearOfTheFuryIntermission)
            {
                _active = true;
                _activeUntilSec = nowSec + 40f;
                _brightwingCasts = 0;
                _baitedCount = 0;
            }
            else if (cast.ActionId == AidSkyblind)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var end = ResolveEndSec(in cast, nowSec, 2.5f);
                if (_puddleCount < _puddles.Length)
                {
                    _puddles[_puddleCount++] = new TimedArea
                    {
                        Id = HazardSpec.InstanceId(AidSkyblind, ++_puddleSequence),
                        CasterId = caster.EntityId,
                        PosXZ = pos,
                        EndSec = end
                    };
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidPlanarPrison)
            {
                _active = true;
                _activeUntilSec = nowSec + 40f;
                _brightwingCasts = 0;
                _baitedCount = 0;
            }
            else if (cast.ActionId == AidBrightwing)
            {
                _brightwingCasts++;
                if (cast.TargetEntityId != 0UL && !IsBaited(cast.TargetEntityId) && _baitedCount < _baitedIds.Length)
                    _baitedIds[_baitedCount++] = cast.TargetEntityId;
                if (_brightwingCasts >= 8)
                {
                    _active = false;
                    _activeUntilSec = 0f;
                }
                else
                {
                    _activeUntilSec = MathF.Max(_activeUntilSec, nowSec + 10f);
                }
            }
            else if (cast.ActionId == AidPureOfHeart)
            {
                _active = false;
                _activeUntilSec = 0f;
            }
        }

        private bool IsBaited(ulong id)
        {
            for (var i = 0; i < _baitedCount; i++)
                if (_baitedIds[i] == id) return true;
            return false;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidSkyblind)
            {
                var slot = ResolveSlot(in actor);
                if ((uint)slot < 8u)
                {
                    _skyblindMask = _skyblindMask.With(slot);
                    _skyblindUntil[slot] = nowSec + 12f;
                }
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidSkyblind)
            {
                var slot = ResolveSlot(in actor);
                if ((uint)slot < 8u)
                {
                    _skyblindMask = _skyblindMask.Without(slot);
                    _skyblindUntil[slot] = 0f;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && (_brightwingCasts >= 8 || world.NowSec > _activeUntilSec))
            {
                _active = false;
                _activeUntilSec = 0f;
            }
            for (var s = 0; s < 8; s++)
            {
                if (((_skyblindMask.Bits >> s) & 1UL) != 0UL && world.NowSec > _skyblindUntil[s])
                {
                    _skyblindMask = _skyblindMask.Without(s);
                    _skyblindUntil[s] = 0f;
                }
            }
            for (var i = _puddleCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _puddles[i].EndSec + 0.1f)
                    _puddles[i] = _puddles[--_puddleCount];
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _puddleCount; i++)
            {
                if (_puddles[i].EndSec > now)
                    sink.SubmitHazard(HazardSpec.Circle(_puddles[i].PosXZ, 3f, now, _puddles[i].EndSec, id: _puddles[i].Id, actionId: AidSkyblind));
            }

            for (var s = 0; s < 8; s++)
            {
                if (((_skyblindMask.Bits >> s) & 1UL) == 0UL || !world.TryGetPartyMember(s, out var member))
                    continue;
                if (member.EntityId != world.Player.EntityId)
                    sink.SubmitHazard(HazardSpec.Circle(member.PosXZ, 3f, now, now + 2.0f, HazardCertainty.AllyOwnedDynamic, member.EntityId, HazardSpec.InstanceId(AidSkyblind + 1u, member.EntityId), actionId: AidSkyblind));
            }

            if (_active && _brightwingCasts < 8)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidSerCharibert || a.IsDead)
                        continue;
                    var best1 = -1;
                    var best2 = -1;
                    var d1 = float.MaxValue;
                    var d2 = float.MaxValue;
                    for (var s = 0; s < 8; s++)
                    {
                        if (!world.TryGetPartyMember(s, out var pm) || pm.IsDead || IsBaited(pm.EntityId))
                            continue;
                        var ds = (pm.PosXZ - a.PosXZ).LengthSquared();
                        if (ds < d1) { d2 = d1; best2 = best1; d1 = ds; best1 = s; }
                        else if (ds < d2) { d2 = ds; best2 = s; }
                    }
                    if (best1 >= 0 && world.TryGetPartyMember(best1, out var t1))
                        sink.SubmitHazard(HazardSpec.Cone(a.PosXZ, FacingTo(a.PosXZ, t1.PosXZ), 18f, MathF.PI / 12f, now, now + 1.5f, HazardCertainty.AllyOwnedDynamic, t1.EntityId, HazardSpec.InstanceId(AidBrightwing, t1.EntityId), actionId: AidBrightwing));
                    if (best2 >= 0 && world.TryGetPartyMember(best2, out var t2))
                        sink.SubmitHazard(HazardSpec.Cone(a.PosXZ, FacingTo(a.PosXZ, t2.PosXZ), 18f, MathF.PI / 12f, now, now + 1.5f, HazardCertainty.AllyOwnedDynamic, t2.EntityId, HazardSpec.InstanceId(AidBrightwing, t2.EntityId), actionId: AidBrightwing));
                    break;
                }
            }
        }
    }

    /// <summary>P2 Thordan: Ascalon's Mercy Concealed, Ascalon's Might cleave, Broad Swing 3-step rotating cones.</summary>
    private sealed class Dsw2P2AscalonAndBroadSwingComponent : EncounterComponent
    {
        private struct SwingStep
        {
            public bool Active;
            public Vector2 Origin;
            public float Facing;
            public float StartSec;
            public float EndSec;
        }

        private readonly SwingStep[] _swings = new SwingStep[3];
        private int _swingCount;
        private bool _mercyActive;
        private Vector2 _mercyOrigin;
        private float _mercyFacing;
        private float _mercyEndSec;
        private float _mightWarnEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P2AscalonAndBroadSwingComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_swings, 0, _swings.Length);
            _swingCount = 0;
            _mercyActive = false;
            _mightWarnEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAscalonsMercyConcealedAoe);
            sink.RegisterOwnedActionId(AidAscalonsMight);
            sink.RegisterOwnedActionId(AidBroadSwingRl);
            sink.RegisterOwnedActionId(AidBroadSwingLr);
            sink.RegisterOwnedActionId(AidBroadSwingAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            if (cast.ActionId == AidAscalonsMercyConcealedAoe)
            {
                _mercyActive = true;
                _mercyOrigin = origin;
                _mercyFacing = cast.RotationRad;
                _mercyEndSec = ResolveEndSec(in cast, nowSec, 1.5f);
            }
            else if (cast.ActionId == AidAscalonsMight)
            {
                _mightWarnEndSec = ResolveEndSec(in cast, nowSec, 0.8f);
            }
            else if (cast.ActionId == AidBroadSwingRl || cast.ActionId == AidBroadSwingLr)
            {
                var rot = cast.ActionId == AidBroadSwingRl ? -MathF.PI / 3f : MathF.PI / 3f;
                var finish = ResolveEndSec(in cast, nowSec, 3.0f);
                _swings[0] = new SwingStep { Active = true, Origin = origin, Facing = cast.RotationRad + rot, StartSec = nowSec, EndSec = finish + 0.8f };
                _swings[1] = new SwingStep { Active = true, Origin = origin, Facing = cast.RotationRad - rot, StartSec = finish + 0.8f, EndSec = finish + 1.8f };
                _swings[2] = new SwingStep { Active = true, Origin = origin, Facing = cast.RotationRad + MathF.PI, StartSec = finish + 1.8f, EndSec = finish + 2.8f };
                _swingCount = 3;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAscalonsMercyConcealedAoe)
                _mercyActive = false;
            else if (cast.ActionId == AidAscalonsMight)
                _mightWarnEndSec = nowSec + 0.6f;
            else if (cast.ActionId == AidBroadSwingAoe && _swingCount > 0)
            {
                for (var i = 0; i < _swingCount - 1; i++)
                    _swings[i] = _swings[i + 1];
                _swingCount--;
                _swings[_swingCount].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_mercyActive && world.NowSec > _mercyEndSec + 0.2f)
                _mercyActive = false;
            if (_swingCount > 0 && world.NowSec > _swings[_swingCount - 1].EndSec + 0.5f)
            {
                Array.Clear(_swings, 0, _swings.Length);
                _swingCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_mercyActive)
                sink.SubmitHazard(HazardSpec.Cone(_mercyOrigin, _mercyFacing, 50f, MathF.PI / 12f, now, _mercyEndSec, id: AidAscalonsMercyConcealedAoe, actionId: AidAscalonsMercyConcealedAoe));

            for (var i = 0; i < _swingCount; i++)
            {
                if (!_swings[i].Active) continue;
                var h = HazardSpec.Cone(_swings[i].Origin, _swings[i].Facing, 40f, MathF.PI / 3f, _swings[i].StartSec, _swings[i].EndSec, id: AidBroadSwingAoe + (uint)i, actionId: AidBroadSwingAoe);
                if (i == 0) sink.SubmitHazard(in h);
                else sink.SubmitFutureHazard(in h);
            }

            // Ascalon's Might tank cleave cone warning for non-tanks (gated on active cast/cleave window).
            if (world.Player.Role != JobRole.Tank && now <= _mightWarnEndSec)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if ((a.DataId == OidBossP2 || a.DataId == OidBossP5) && a.IsTargetable && !a.IsDead && a.TargetId != 0UL)
                    {
                        if (world.TryFindActor(a.TargetId, out var mt))
                            sink.SubmitHazard(HazardSpec.Cone(a.PosXZ, FacingTo(a.PosXZ, mt.PosXZ), 50f, MathF.PI / 6f, now, _mightWarnEndSec, ownerEntityId: a.EntityId, id: HazardSpec.InstanceId(AidAscalonsMight, a.EntityId), actionId: AidAscalonsMight));
                    }
                }
            }
        }
    }

    /// <summary>P2 Strength of the Ward (Trio 1) + shared Heavy Impact (P2 &amp; P5).</summary>
    private sealed class Dsw2P2StrengthOfTheWardComponent : EncounterComponent
    {
        private bool _lightningActive;
        private float _lightningEndSec;
        private bool _heavyActive;
        private Vector2 _heavyOrigin;
        private int _heavyStep;
        private float _heavyEndSec;
        private readonly ulong[] _spiralKnights = new ulong[4];
        private int _spiralCount;
        private float _spiralEndSec;
        private readonly ulong[] _leapTargets = new ulong[4];
        private int _leapCount;
        private float _leapEndSec;
        private bool _rageActive;
        private float _rageEndSec;
        private readonly Vector2[] _voidzones = new Vector2[16];
        private readonly float[] _voidzoneEnd = new float[16];
        private int _voidzoneCount;
        private readonly Vector2[] _towers = new Vector2[4];
        private readonly float[] _towerEnd = new float[4];
        private int _towerCount;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P2StrengthOfTheWardComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _lightningActive = false;
            _heavyActive = false;
            _heavyStep = 0;
            _spiralCount = 0;
            _leapCount = 0;
            _rageActive = false;
            _voidzoneCount = 0;
            _towerCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLightningStormAoe);
            sink.RegisterOwnedActionId(AidSpiralThrust);
            sink.RegisterOwnedActionId(AidHeavyImpactHit1);
            sink.RegisterOwnedActionId(AidHeavyImpactHit2);
            sink.RegisterOwnedActionId(AidHeavyImpactHit3);
            sink.RegisterOwnedActionId(AidHeavyImpactHit4);
            sink.RegisterOwnedActionId(AidHeavyImpactHit5);
            sink.RegisterOwnedActionId(AidSkywardLeapP2);
            sink.RegisterOwnedActionId(AidDragonsRageAoe);
            sink.RegisterOwnedActionId(AidDimensionalCollapseAoe);
            sink.RegisterOwnedActionId(AidConviction1Aoe);
            sink.RegisterOwnedHeadmarkerId(IconSkywardLeapP2);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId != 0x1E43)
                return;
            if (actor.DataId == OidSerGuerrique)
            {
                _heavyActive = true;
                _heavyOrigin = actor.PosXZ;
                _heavyStep = 0;
                _heavyEndSec = nowSec + 8.5f;
            }
            else if (actor.DataId == OidSerVellguine || actor.DataId == OidSerPaulecrain || actor.DataId == OidSerIgnasse)
            {
                if (_spiralCount < _spiralKnights.Length)
                {
                    _spiralKnights[_spiralCount++] = actor.EntityId;
                    _spiralEndSec = nowSec + 7.5f;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            switch (cast.ActionId)
            {
                case AidLightningStorm:
                    _lightningActive = true;
                    _lightningEndSec = ResolveEndSec(in cast, nowSec, 5.7f);
                    break;
                case AidHeavyImpactHit1:
                    _heavyActive = true;
                    _heavyOrigin = pos;
                    _heavyStep = 0;
                    _heavyEndSec = ResolveEndSec(in cast, nowSec, 6.0f);
                    break;
                case AidDragonsRage:
                    _rageActive = true;
                    _rageEndSec = ResolveEndSec(in cast, nowSec, 4.7f);
                    break;
                case AidDimensionalCollapseAoe:
                    if (_voidzoneCount < _voidzones.Length)
                    {
                        _voidzones[_voidzoneCount] = pos;
                        _voidzoneEnd[_voidzoneCount] = ResolveEndSec(in cast, nowSec, 9.0f);
                        _voidzoneCount++;
                    }
                    break;
                case AidConviction1Aoe:
                    if (_towerCount < _towers.Length)
                    {
                        _towers[_towerCount] = pos;
                        _towerEnd[_towerCount] = ResolveEndSec(in cast, nowSec, 11.0f);
                        _towerCount++;
                    }
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconSkywardLeapP2)
            {
                var resolvedTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                if (resolvedTargetId != 0UL && _leapCount < _leapTargets.Length)
                {
                    var exists = false;
                    for (var i = 0; i < _leapCount; i++)
                        if (_leapTargets[i] == resolvedTargetId) exists = true;
                    if (!exists) _leapTargets[_leapCount++] = resolvedTargetId;
                    _leapEndSec = nowSec + 6.5f;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidLightningStormAoe:
                    _lightningActive = false;
                    break;
                case AidSpiralThrust:
                    for (var i = _spiralCount - 1; i >= 0; i--)
                    {
                        if (_spiralKnights[i] == caster.EntityId)
                        {
                            _spiralCount--;
                            _spiralKnights[i] = _spiralKnights[_spiralCount];
                        }
                    }
                    break;
                case AidHeavyImpactHit1:
                case AidHeavyImpactHit2:
                case AidHeavyImpactHit3:
                case AidHeavyImpactHit4:
                case AidHeavyImpactHit5:
                    _heavyOrigin = caster.PosXZ;
                    _heavyStep++;
                    if (_heavyStep >= 5) _heavyActive = false;
                    else _heavyEndSec = nowSec + 1.9f;
                    break;
                case AidSkywardLeapP2:
                    _leapCount = 0;
                    break;
                case AidDragonsRageAoe:
                    _rageActive = false;
                    break;
                case AidConviction1Aoe:
                    _towerCount = 0;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_lightningActive && now > _lightningEndSec + 0.5f) _lightningActive = false;
            if (_heavyActive && now > _heavyEndSec + 1.5f) _heavyActive = false;
            if (_spiralCount > 0 && now > _spiralEndSec + 1.0f) _spiralCount = 0;
            if (_leapCount > 0 && now > _leapEndSec + 1.0f) _leapCount = 0;
            if (_rageActive && now > _rageEndSec + 1.0f) _rageActive = false;
            for (var i = _voidzoneCount - 1; i >= 0; i--)
            {
                if (now > _voidzoneEnd[i] + 0.2f)
                {
                    _voidzoneCount--;
                    _voidzones[i] = _voidzones[_voidzoneCount];
                    _voidzoneEnd[i] = _voidzoneEnd[_voidzoneCount];
                }
            }
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (now > _towerEnd[i] + 0.3f)
                {
                    _towerCount--;
                    _towers[i] = _towers[_towerCount];
                    _towerEnd[i] = _towerEnd[_towerCount];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_lightningActive)
            {
                for (var s = 0; s < 8; s++)
                {
                    if (world.TryGetPartyMember(s, out var pm) && pm.EntityId != world.Player.EntityId)
                        sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 5f, now, _lightningEndSec, HazardCertainty.AllyOwnedDynamic, pm.EntityId, AidLightningStormAoe ^ unchecked((uint)(s + 1)), actionId: AidLightningStormAoe));
                }
            }

            for (var i = 0; i < _spiralCount; i++)
            {
                if (world.TryFindActor(_spiralKnights[i], out var k))
                    sink.SubmitHazard(HazardSpec.Rect(k.PosXZ, k.FacingRad, 52f, 8f, now, _spiralEndSec, ownerEntityId: k.EntityId, id: AidSpiralThrust ^ unchecked((uint)(i + 1)), actionId: AidSpiralThrust));
            }

            if (_heavyActive)
            {
                if (_heavyStep == 0)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_heavyOrigin, 6f, now, _heavyEndSec, id: AidHeavyImpactHit1, actionId: AidHeavyImpactHit1));
                    sink.SubmitFutureHazard(HazardSpec.Donut(_heavyOrigin, 6f, 12f, _heavyEndSec, _heavyEndSec + 1.9f, id: AidHeavyImpactHit2, actionId: AidHeavyImpactHit2));
                }
                else
                {
                    var inner = _heavyStep * 6f;
                    sink.SubmitHazard(HazardSpec.Donut(_heavyOrigin, inner, inner + 6f, now, _heavyEndSec, id: AidHeavyImpactHit1 + (uint)_heavyStep, actionId: AidHeavyImpactHit1));
                    if (_heavyStep + 1 < 5)
                        sink.SubmitFutureHazard(HazardSpec.Donut(_heavyOrigin, inner + 6f, inner + 12f, _heavyEndSec, _heavyEndSec + 1.9f, id: AidHeavyImpactHit1 + (uint)(_heavyStep + 1), actionId: AidHeavyImpactHit1));
                }
            }

            for (var i = 0; i < _leapCount; i++)
            {
                if (world.TryFindActor(_leapTargets[i], out var lt) && lt.EntityId != world.Player.EntityId)
                    sink.SubmitHazard(HazardSpec.Circle(lt.PosXZ, 24f, now, _leapEndSec, HazardCertainty.AllyOwnedDynamic, lt.EntityId, AidSkywardLeapP2, actionId: AidSkywardLeapP2));
            }

            if (_rageActive)
            {
                var excludedMask = PartyBitMask.Empty;
                for (var s = 0; s < 8; s++)
                {
                    if (world.TryGetPartyMember(s, out var pm) && pm.IsAlive && pm.Role == JobRole.Tank)
                        excludedMask = excludedMask.With(s);
                }
                for (var i = 0; i < _leapCount; i++)
                {
                    if (world.TryFindPartySlot(_leapTargets[i], out var ls) && (uint)ls < 8u)
                        excludedMask = excludedMask.With(ls);
                }
                var stackMask = PartyBitMask.All8 & ~excludedMask;
                var selfSlot = world.PlayerSlot;
                if ((uint)selfSlot < 8u && !excludedMask.Has(selfSlot))
                {
                    Span<ulong> excludedIds = stackalloc ulong[1];
                    excludedIds[0] = world.Player.EntityId;
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 6f, excludedMask, excludedIds, out var gatherCenter, out var gatherRadius))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            RadiusYalms = gatherRadius,
                            TargetEntityId = 0UL,
                            IsPartyStack = true,
                            TargetPartyMask = stackMask,
                            Weight = 4.5f,
                            StartSec = now,
                            EndSec = _rageEndSec,
                            IsMandatory = true
                        });
                    }
                }
                sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.Mitigation, ActionOrStatusId = AidDragonsRageAoe, TriggerAtSec = _rageEndSec, Severity = 3, HintCode = "dsw2_p2_dragons_rage" });
            }

            for (var i = 0; i < _voidzoneCount; i++)
                sink.SubmitHazard(HazardSpec.Circle(_voidzones[i], 9f, now, _voidzoneEnd[i], id: AidDimensionalCollapseAoe ^ (uint)i, actionId: AidDimensionalCollapseAoe));

            if (_towerCount > 0)
            {
                var tankMask = PartyBitMask.Empty;
                for (var s = 0; s < 8; s++)
                {
                    if (world.TryGetPartyMember(s, out var pm) && pm.IsAlive && pm.Role == JobRole.Tank)
                        tankMask = tankMask.With(s);
                }
                var nonTankMask = PartyBitMask.All8 & ~tankMask;
                var slots = default(SlotCandidateBuffer8);
                var count = (byte)Math.Min(_towerCount, 8);
                for (var i = 0; i < count; i++)
                {
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _towers[i],
                        CoreRadiusYalms = 3f,
                        AllowedPositions = PartyPositionMask.All & ~(PartyPositionMask.MT | PartyPositionMask.ST),
                        ForbiddenPartyMask = tankMask,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidConviction1Aoe,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = count,
                    Slots = slots,
                    ResolveAtSec = _towerEnd[0],
                    AllowedPartyMask = nonTankMask.Bits != 0UL ? nonTankMask : PartyBitMask.All8,
                    IsSingleSoakerTowerSet = true
                });
            }
        }
    }

    /// <summary>P2 Sanctity of the Ward: Dragon's Gaze (P2 &amp; P5), Sacred Sever, Shining Blade charges, Heaven's Stake, Hiemal Storm, Fire/Ice voidzones, Conviction 2/3 towers, Holy Comet.</summary>
    private sealed class Dsw2P2SanctityGazeAndChargesComponent : EncounterComponent
    {
        private bool _gazeActive;
        private Vector2 _gazeEyePos;
        private Vector2 _gazeBossPos;
        private float _gazeEndSec;
        private readonly ulong[] _severTargets = new ulong[2];
        private int _severCasts;
        private float _severEndSec;
        private readonly Vector2[] _stakeCircles = new Vector2[4];
        private readonly float[] _stakeCircleEnd = new float[4];
        private int _stakeCircleCount;
        private bool _stakeDonutActive;
        private Vector2 _stakeDonutOrigin;
        private float _stakeDonutEnd;
        private readonly Vector2[] _chargeFrom = new Vector2[2];
        private readonly Vector2[] _chargeTo = new Vector2[2];
        private readonly float[] _chargeEnd = new float[2];
        private int _chargeCount;
        private bool _hiemalActive;
        private float _hiemalEndSec;
        private readonly Vector2[] _towers = new Vector2[8];
        private float _towersEndSec;
        private int _towerCount;
        private uint _towerActionId;
        private readonly EventObjTtlTracker _voidzoneTtl = new();

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P2SanctityGazeAndChargesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _gazeActive = false;
            _severTargets[0] = 0UL;
            _severTargets[1] = 0UL;
            _severCasts = 0;
            _severEndSec = 0f;
            _stakeCircleCount = 0;
            _stakeDonutActive = false;
            _chargeCount = 0;
            _hiemalActive = false;
            _towerCount = 0;
            _towerActionId = 0u;
            _voidzoneTtl.Clear();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDragonsGaze);
            sink.RegisterOwnedActionId(AidDragonsGazeAoe);
            sink.RegisterOwnedActionId(AidDragonsGlory);
            sink.RegisterOwnedActionId(AidSacredSever);
            sink.RegisterOwnedActionId(AidShiningBladeP2);
            sink.RegisterOwnedActionId(AidHeavensStakeAoe);
            sink.RegisterOwnedActionId(AidHeavensStakeDonut);
            sink.RegisterOwnedActionId(AidHiemalStormAoe);
            sink.RegisterOwnedActionId(AidConviction2Aoe);
            sink.RegisterOwnedActionId(AidConviction3Aoe);
            sink.RegisterOwnedActionId(AidHolyComet);
            sink.RegisterOwnedActionId(AidHolyCometAoe);
            sink.RegisterOwnedHeadmarkerId(IconSacredSever1);
            sink.RegisterOwnedHeadmarkerId(IconSacredSever2);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index <= 0x07 && mapEffect.State == 0x00020001u)
            {
                var ang = MathF.PI - mapEffect.Index * (MathF.PI * 0.25f);
                _gazeEyePos = ArenaCenterXZ + MechanicsMath.DirectionFromFacing(ang) * 40f;
                _gazeBossPos = ArenaCenterXZ;
                _gazeActive = true;
                _gazeEndSec = mapEffect.ObservedAtSec + 9.5f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            switch (cast.ActionId)
            {
                case AidDragonsGaze:
                    _gazeActive = true;
                    _gazeBossPos = caster.PosXZ;
                    _gazeEndSec = ResolveEndSec(in cast, nowSec, 4.0f);
                    break;
                case AidHeavensStakeAoe:
                    if (_stakeCircleCount < _stakeCircles.Length)
                    {
                        _stakeCircles[_stakeCircleCount] = pos;
                        _stakeCircleEnd[_stakeCircleCount] = ResolveEndSec(in cast, nowSec, 7.5f);
                        _stakeCircleCount++;
                    }
                    break;
                case AidHeavensStakeDonut:
                    _stakeDonutActive = true;
                    _stakeDonutOrigin = pos;
                    _stakeDonutEnd = ResolveEndSec(in cast, nowSec, 7.5f);
                    break;
                case AidConviction2Aoe:
                case AidConviction3Aoe:
                    if (_towerActionId != cast.ActionId)
                    {
                        _towerActionId = cast.ActionId;
                        _towerCount = 0;
                    }
                    if (_towerCount < _towers.Length)
                    {
                        _towers[_towerCount++] = pos;
                        _towersEndSec = ResolveEndSec(in cast, nowSec, 11.0f);
                    }
                    break;
                case AidHolyComet:
                    _hiemalActive = true;
                    _hiemalEndSec = ResolveEndSec(in cast, nowSec, 7.0f);
                    break;
                case AidUltimateEnd:
                case AidFinalChorus:
                case AidResentment:
                case AidSurrender:
                    _voidzoneTtl.Clear();
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolvedTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (iconId == IconSacredSever1)
            {
                _severTargets[0] = resolvedTargetId;
                _severCasts = 0;
                _severEndSec = nowSec + 8.0f;
            }
            else if (iconId == IconSacredSever2)
            {
                _severTargets[1] = resolvedTargetId;
                _severCasts = 0;
                _severEndSec = nowSec + 8.0f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidDragonsGazeAoe:
                case AidDragonsGlory:
                    _gazeActive = false;
                    break;
                case AidSacredSever:
                    _severCasts++;
                    if (_severCasts >= 4)
                    {
                        _severTargets[0] = 0UL;
                        _severTargets[1] = 0UL;
                    }
                    break;
                case AidShiningBladeP2:
                    var dst = cast.HasLocation ? cast.LocationXZ : caster.PosXZ + MechanicsMath.DirectionFromFacing(cast.RotationRad) * 20f;
                    var idx = _chargeCount < 2 ? _chargeCount++ : 0;
                    _chargeFrom[idx] = caster.PosXZ;
                    _chargeTo[idx] = dst;
                    _chargeEnd[idx] = nowSec + 1.5f;
                    break;
                case AidHiemalStormAoe:
                    _hiemalActive = false;
                    break;
                case AidHeavensStakeDonut:
                    _stakeDonutActive = false;
                    break;
                case AidConviction2Aoe:
                case AidConviction3Aoe:
                    if (_towerActionId == cast.ActionId)
                        _towerCount = 0;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_gazeActive && now > _gazeEndSec + 0.5f) _gazeActive = false;
            if ((_severTargets[0] != 0UL || _severTargets[1] != 0UL) && now > _severEndSec + 1.0f)
            {
                _severTargets[0] = 0UL;
                _severTargets[1] = 0UL;
            }
            for (var i = _stakeCircleCount - 1; i >= 0; i--)
            {
                if (now > _stakeCircleEnd[i] + 0.2f)
                {
                    _stakeCircleCount--;
                    _stakeCircles[i] = _stakeCircles[_stakeCircleCount];
                    _stakeCircleEnd[i] = _stakeCircleEnd[_stakeCircleCount];
                }
            }
            if (_stakeDonutActive && now > _stakeDonutEnd + 0.2f) _stakeDonutActive = false;
            for (var i = _chargeCount - 1; i >= 0; i--)
            {
                if (now > _chargeEnd[i] + 0.2f)
                {
                    _chargeCount--;
                    _chargeFrom[i] = _chargeFrom[_chargeCount];
                    _chargeTo[i] = _chargeTo[_chargeCount];
                    _chargeEnd[i] = _chargeEnd[_chargeCount];
                }
            }
            if (_hiemalActive && now > _hiemalEndSec + 1.0f) _hiemalActive = false;
            if (_towerCount > 0 && now > _towersEndSec + 0.5f) _towerCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_gazeActive)
            {
                var bossAng = FacingTo(world.Player.PosXZ, _gazeBossPos);
                var eyeAng = FacingTo(world.Player.PosXZ, _gazeEyePos);
                sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc { CenterAngleRad = bossAng, HalfAngleRad = MathF.PI * 0.25f, ActivateAtSec = now, ExpireAtSec = _gazeEndSec });
                sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc { CenterAngleRad = eyeAng, HalfAngleRad = MathF.PI * 0.25f, ActivateAtSec = now, ExpireAtSec = _gazeEndSec });
            }

            Span<ulong> severIds = stackalloc ulong[2];
            Span<Vector2> severPos = stackalloc Vector2[2];
            Span<PartyPosition> severPartyPos = stackalloc PartyPosition[2];
            var severCount = 0;
            var selfSeverIdx = -1;
            for (var i = 0; i < 2; i++)
            {
                if (_severTargets[i] != 0UL && world.TryFindActor(_severTargets[i], out var st) && st.IsAlive)
                {
                    if (st.EntityId == world.Player.EntityId)
                        selfSeverIdx = severCount;
                    severIds[severCount] = st.EntityId;
                    severPos[severCount] = st.PosXZ;
                    severPartyPos[severCount] = st.PartyPosition;
                    severCount++;
                }
            }

            if (severCount == 1)
            {
                if (selfSeverIdx == 0)
                {
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 6f, PartyBitMask.Empty, severIds[..1], out var gatherCenter, out var gatherRadius))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            RadiusYalms = gatherRadius,
                            TargetEntityId = 0UL,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 5.5f,
                            StartSec = now,
                            EndSec = _severEndSec,
                            IsMandatory = true
                        });
                    }
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = severPos[0],
                        RadiusYalms = 4.8f,
                        TargetEntityId = severIds[0],
                        IsPartyStack = true,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5.5f,
                        StartSec = now,
                        EndSec = _severEndSec,
                        IsMandatory = true
                    });
                }
            }
            else if (severCount == 2)
            {
                if (selfSeverIdx >= 0)
                {
                    var otherIdx = 1 - selfSeverIdx;
                    var hazStart = MathF.Max(now, _severEndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        severPos[otherIdx], 6f, hazStart, _severEndSec,
                        HazardCertainty.DeterministicStatic, severIds[otherIdx],
                        AidSacredSever ^ unchecked((uint)severIds[otherIdx]),
                        dangerWeight: 3f, actionId: AidSacredSever));

                    var selfAllowedGroup = PartyGroupHelper.TryResolveCarrierGroupMask(
                        PartyGroupingMode.Auto, severPartyPos[..2], selfSeverIdx, out var selfGm)
                        ? selfGm
                        : PartyPositionMask.All;
                    Span<Vector2> otherCenters = stackalloc Vector2[1];
                    otherCenters[0] = severPos[otherIdx];
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 6f, PartyBitMask.Empty, severIds[..2],
                            out var gatherCenter, out var gatherRadius,
                            avoidOtherStackCenters: otherCenters,
                            allowedPositions: selfAllowedGroup))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            RadiusYalms = gatherRadius,
                            TargetEntityId = 0UL,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 5.5f,
                            StartSec = now,
                            EndSec = _severEndSec,
                            IsMandatory = true
                        });
                    }
                }
                else
                {
                    var severSlots = default(SlotCandidateBuffer8);
                    var slotAllowed = PartyBitMask.All8;
                    var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                        ? world.Player.PartyPosition.ToMask()
                        : PartyPositionMask.None;
                    var myCarrierIdx = -1;
                    var hasGrouping = false;
                    for (var v = 0; v < 2; v++)
                    {
                        if (world.TryFindPartySlot(severIds[v], out var cSlot) && (uint)cSlot < 8u && cSlot != world.PlayerSlot)
                            slotAllowed = slotAllowed.Without(cSlot);
                        var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                            PartyGroupingMode.Auto, severPartyPos[..2], v, out var groupMask);
                        if (resolved)
                        {
                            hasGrouping = true;
                            if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                                myCarrierIdx = v;
                        }
                        severSlots[v] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)v,
                            AnchorXZ = severPos[v],
                            CoreRadiusYalms = 4.8f,
                            AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                            IsVitalSlot = true,
                            MinSoakers = 3,
                            MaxSoakers = 3
                        };
                    }

                    if (hasGrouping && myCarrierIdx >= 0)
                    {
                        var oppIdx = 1 - myCarrierIdx;
                        var oppStart = MathF.Max(now, _severEndSec - 0.35f);
                        sink.SubmitHazard(HazardSpec.Circle(
                            severPos[oppIdx], 6f, oppStart, _severEndSec,
                            HazardCertainty.DeterministicStatic, severIds[oppIdx],
                            AidSacredSever ^ unchecked((uint)severIds[oppIdx]),
                            dangerWeight: 3f, actionId: AidSacredSever));
                    }

                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidSacredSever,
                        StageIndex = 1,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = 2,
                        Slots = severSlots,
                        ResolveAtSec = _severEndSec,
                        AllowedPartyMask = slotAllowed
                    });
                }
            }

            for (var i = 0; i < _chargeCount; i++)
            {
                var len = (_chargeTo[i] - _chargeFrom[i]).Length();
                if (len > 0.5f)
                    sink.SubmitHazard(HazardSpec.Rect(_chargeFrom[i], FacingTo(_chargeFrom[i], _chargeTo[i]), len, 3f, now, _chargeEnd[i], id: AidShiningBladeP2 ^ unchecked((uint)(i + 1)), actionId: AidShiningBladeP2));
            }

            for (var i = 0; i < _stakeCircleCount; i++)
                sink.SubmitHazard(HazardSpec.Circle(_stakeCircles[i], 7f, now, _stakeCircleEnd[i], id: AidHeavensStakeAoe ^ unchecked((uint)(i + 1)), actionId: AidHeavensStakeAoe));

            if (_stakeDonutActive)
                sink.SubmitHazard(HazardSpec.Donut(_stakeDonutOrigin, 15f, 30f, now, _stakeDonutEnd, id: AidHeavensStakeDonut, actionId: AidHeavensStakeDonut));

            if (_hiemalActive)
            {
                for (var s = 0; s < 8; s++)
                {
                    if (world.TryGetPartyMember(s, out var pm) && pm.EntityId != world.Player.EntityId)
                        sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 7f, now, _hiemalEndSec, HazardCertainty.AllyOwnedDynamic, pm.EntityId, AidHiemalStormAoe ^ unchecked((uint)(s + 1)), actionId: AidHiemalStormAoe));
                }
            }

            // Fire/Ice voidzones & Holy Comet link radius.
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if ((a.DataId == OidVoidzoneFire || a.DataId == OidVoidzoneIce) && a.EventState != 7 && _voidzoneTtl.IsActive(a.EntityId, now, 35.0f))
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 7f, now, now + 1.0f, ownerEntityId: a.EntityId, id: a.DataId ^ unchecked((uint)a.EntityId), actionId: AidHiemalStormAoe));
                else if (a.DataId == OidHolyComet && !a.IsDead)
                    sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 0x968250u, Kind = RadarMarkerKind.CircleRing, PosXZ = a.PosXZ, RadiusYalms = 5f, Label = "COMET", ExpiresAtSec = now + 1.0f });
            }

            if (_towerCount > 0)
            {
                var slots = default(SlotCandidateBuffer8);
                var count = (byte)Math.Min(_towerCount, 8);
                for (var i = 0; i < count; i++)
                {
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _towers[i],
                        CoreRadiusYalms = 3f,
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = _towerActionId,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = count,
                    Slots = slots,
                    ResolveAtSec = _towersEndSec,
                    AllowedPartyMask = PartyBitMask.All8,
                    IsSingleSoakerTowerSet = true
                });
            }
        }
    }

    /// <summary>Preserved P2 Sanctity Meteor prey tracker (supports legacy 0x004A/0x0B7E and BMR 285/562).</summary>
    private sealed class Dsw2P2SanctityMeteorComponent : EncounterComponent
    {
        private bool _active;
        private float _endSec;
        private PartyBitMask _preyMask;
        private readonly ulong[] _preyPendingIds = new ulong[8];
        private int _preyPendingCount;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P2SanctityMeteorComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _endSec = 0f;
            _preyMask = PartyBitMask.Empty;
            _preyPendingCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconPrey);
            sink.RegisterOwnedHeadmarkerId(IconPreyBmr);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSanctityOfTheWard)
            {
                _active = true;
                _endSec = nowSec + 18.0f;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconPrey && iconId != IconPreyBmr)
                return;

            _active = true;
            _endSec = nowSec + 12.0f;
            if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
            {
                AddPendingIconTarget(_preyPendingIds, ref _preyPendingCount, targetEntityId);
            }
            else
            {
                var slot = ResolveSlot(in actor);
                if ((uint)slot < 8u)
                    _preyMask = _preyMask.With(slot);
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidPrey && status.StatusId != SidPreyBmr)
                return;

            _active = true;
            _endSec = nowSec + MathF.Max(8.0f, status.RemainingSec);
            var slot = ResolveSlot(in actor);
            if ((uint)slot < 8u)
                _preyMask = _preyMask.With(slot);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.2f)
                Reset();
            else if (_preyPendingCount > 0)
                FlushPendingIconMask(in world, _preyPendingIds, ref _preyPendingCount, ref _preyMask);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            if (_preyPendingCount > 0)
                FlushPendingIconMask(in world, _preyPendingIds, ref _preyPendingCount, ref _preyMask);

            var strategy = Module.ActiveStrategy;
            var rule = strategy.GetOption("p2.sanctity_meteor", "CnWild_Clockwise");
            var isGame8 = string.Equals(rule, "Game8_FixedRole", StringComparison.OrdinalIgnoreCase);
            var isCcw = string.Equals(rule, "NaPf_CounterClockwise", StringComparison.OrdinalIgnoreCase);
            var roleOrder = strategy.RolePriorityOrder;
            var cwSign = isCcw ? -1f : 1f;
            var basePhaseOffset = isGame8 ? 0f : (MathF.PI * 0.25f * cwSign);
            var hasPrey = _preyMask.Bits != 0UL;

            if (hasPrey)
            {
                var preySlots = default(SlotCandidateBuffer8);
                byte preyCount = 0;
                for (var i = 0; i < 4; i++)
                {
                    var ang = basePhaseOffset + (i * MathF.PI * 0.5f * cwSign);
                    preySlots[preyCount++] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = ArenaCenterXZ + (MechanicsMath.DirectionFromFacing(ang) * 18.0f),
                        CoreRadiusYalms = 2.0f,
                        PairGroupId = (byte)i,
                        PreferredPosition = roleOrder[Math.Min(i, roleOrder.Length - 1)],
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true,
                        UptimeAffinity = SlotUptimeAffinity.OuterBait
                    };
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidSanctityOfTheWard + 1u,
                    StageIndex = 2,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = preyCount,
                    Slots = preySlots,
                    ResolveAtSec = _endSec,
                    AllowedPartyMask = _preyMask
                });

                for (var s = 0; s < 8; s++)
                {
                    if (((_preyMask.Bits >> s) & 1UL) == 0UL || !world.TryGetPartyMember(s, out var member))
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x968200u + (uint)s,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = member.PosXZ,
                        RadiusYalms = 5.0f,
                        Label = "METEOR-PREY",
                        ExpiresAtSec = _endSec
                    });
                }
            }

            var safeSlots = default(SlotCandidateBuffer8);
            for (var i = 0; i < 8; i++)
            {
                var pref = roleOrder[Math.Min(i, roleOrder.Length - 1)];
                var isMeleeOrTank = pref is PartyPosition.MT or PartyPosition.ST or PartyPosition.D1 or PartyPosition.D2;
                var angle = basePhaseOffset + (i * (MathF.PI * 0.25f) * cwSign);
                var radius = isMeleeOrTank ? 11.5f : (pref == PartyPosition.D3 ? 17.0f : 14.5f);
                var affinity = isMeleeOrTank
                    ? SlotUptimeAffinity.MeleeMaxUptime
                    : (pref == PartyPosition.D3 ? SlotUptimeAffinity.OuterBait : SlotUptimeAffinity.CasterLowMove);

                safeSlots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = ArenaCenterXZ + (MechanicsMath.DirectionFromFacing(angle) * radius),
                    CoreRadiusYalms = 2.0f,
                    PairGroupId = (byte)(i & 3),
                    PreferredPosition = pref,
                    AllowedPositions = PartyPositionMask.All,
                    ForbiddenPartyMask = hasPrey ? _preyMask : PartyBitMask.Empty,
                    IsVitalSlot = true,
                    UptimeAffinity = affinity,
                    MinSoakers = 1,
                    MaxSoakers = 1
                };
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidSanctityOfTheWard,
                StageIndex = 3,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = 8,
                Slots = safeSlots,
                ResolveAtSec = _endSec,
                AllowedPartyMask = hasPrey ? (PartyBitMask.All8 & ~_preyMask) : PartyBitMask.All8
            });
        }
    }

    /// <summary>P2 Discomposed status tracker (Thordan vulnerability).</summary>
    private sealed class Dsw2P2DiscomposedComponent : EncounterComponent
    {
        private bool _applied;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P2DiscomposedComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _applied = false;

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDiscomposed)
                _applied = true;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_applied)
            {
                sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.Mitigation, ActionOrStatusId = SidDiscomposed, TriggerAtSec = world.NowSec + 1.0f, Severity = 1, HintCode = "dsw2_p2_discomposed" });
            }
        }
    }

    /// <summary>P3 Nidhogg: Dive From Grace (jumps + towers + Geirskogul), Gnash/Lash, Drachenlance, 4-tower counter, Soul Tether.</summary>
    private sealed class Dsw2P3NidhoggComponent : EncounterComponent
    {
        private readonly int[] _jumpOrder = new int[8];
        private readonly int[] _jumpDir = new int[8];
        private PartyBitMask _jumpVulnMask;
        private int _jumpWave;
        private bool _eyeStackActive;
        private ulong _eyeStackTargetId;
        private float _eyeStackEndSec;
        private bool _gnashActive;
        private bool _gnashFirst;
        private Vector2 _gnashOrigin;
        private float _gnashEnd1;
        private float _gnashEnd2;
        private bool _drachenActive;
        private Vector2 _drachenOrigin;
        private float _drachenFacing;
        private float _drachenEndSec;
        private readonly Vector2[] _geirOrigin = new Vector2[4];
        private readonly float[] _geirFacing = new float[4];
        private readonly float[] _geirEnd = new float[4];
        private int _geirCount;
        private readonly Vector2[] _towerPos = new Vector2[4];
        private readonly float[] _towerEnd = new float[4];
        private readonly byte[] _towerSoakers = new byte[4];
        private int _towerCount;
        private readonly ulong[] _predictedGeirDrakes = new ulong[4];
        private int _predictedGeirCount;
        private float _predictedGeirEnd;
        private bool _soulTetherActive;
        private ulong _soulTetherSourceId;
        private ulong _soulTetherTargetId;
        private float _soulTetherEnd;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P3NidhoggComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_jumpOrder, 0, 8);
            Array.Clear(_jumpDir, 0, 8);
            _jumpVulnMask = PartyBitMask.Empty;
            _jumpWave = 0;
            _eyeStackActive = false;
            _eyeStackTargetId = 0UL;
            _eyeStackEndSec = 0f;
            _gnashActive = false;
            _drachenActive = false;
            _geirCount = 0;
            _towerCount = 0;
            _predictedGeirCount = 0;
            _soulTetherActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDiveFromGrace);
            sink.RegisterOwnedActionId(AidDarkHighJump);
            sink.RegisterOwnedActionId(AidDarkSpineshatterDive);
            sink.RegisterOwnedActionId(AidDarkElusiveJump);
            sink.RegisterOwnedActionId(AidDarkdragonDive);
            sink.RegisterOwnedActionId(AidEyeOfTheTyrant);
            sink.RegisterOwnedActionId(AidGnashAndLash);
            sink.RegisterOwnedActionId(AidLashAndGnash);
            sink.RegisterOwnedActionId(AidGnashingWheel);
            sink.RegisterOwnedActionId(AidLashingWheel);
            sink.RegisterOwnedActionId(AidGeirskogul);
            sink.RegisterOwnedActionId(AidDrachenlanceAoe);
            sink.RegisterOwnedActionId(AidDarkdragonDive1);
            sink.RegisterOwnedActionId(AidDarkdragonDive2);
            sink.RegisterOwnedActionId(AidDarkdragonDive3);
            sink.RegisterOwnedActionId(AidDarkdragonDive4);
            sink.RegisterOwnedActionId(AidSoulTether);
            sink.RegisterOwnedTetherId(TetherHolyShieldBash);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = ResolveSlot(in actor);
            if ((uint)slot >= 8u) return;
            switch (status.StatusId)
            {
                case SidJump1: _jumpOrder[slot] = 1; _jumpWave = Math.Max(_jumpWave, 1); break;
                case SidJump2: _jumpOrder[slot] = 2; break;
                case SidJump3: _jumpOrder[slot] = 3; break;
                case SidJumpBackward: _jumpDir[slot] = -1; break;
                case SidJumpCenter: _jumpDir[slot] = 0; break;
                case SidJumpForward: _jumpDir[slot] = 1; break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            switch (cast.ActionId)
            {
                case AidDiveFromGrace:
                    _jumpVulnMask = PartyBitMask.Empty;
                    _jumpWave = 1;
                    break;
                case AidEyeOfTheTyrant:
                    _eyeStackActive = true;
                    _eyeStackTargetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                    _eyeStackEndSec = ResolveEndSec(in cast, nowSec, 5.0f);
                    break;
                case AidGnashAndLash:
                case AidLashAndGnash:
                    _gnashActive = true;
                    _gnashFirst = cast.ActionId == AidGnashAndLash;
                    _gnashOrigin = pos;
                    _gnashEnd1 = nowSec + 3.7f;
                    _gnashEnd2 = nowSec + 6.8f;
                    break;
                case AidDrachenlanceAoe:
                    _drachenActive = true;
                    _drachenOrigin = pos;
                    _drachenFacing = cast.RotationRad;
                    _drachenEndSec = ResolveEndSec(in cast, nowSec, 3.5f);
                    break;
                case AidGeirskogul:
                    _predictedGeirCount = 0;
                    if (_geirCount < _geirOrigin.Length)
                    {
                        _geirOrigin[_geirCount] = pos;
                        _geirFacing[_geirCount] = cast.RotationRad;
                        _geirEnd[_geirCount] = ResolveEndSec(in cast, nowSec, 4.5f);
                        _geirCount++;
                    }
                    break;
                case AidDarkdragonDive:
                case AidDarkdragonDive1:
                case AidDarkdragonDive2:
                case AidDarkdragonDive3:
                case AidDarkdragonDive4:
                    if (_towerCount < _towerPos.Length)
                    {
                        var reqSoakers = cast.ActionId switch
                        {
                            AidDarkdragonDive2 => (byte)2,
                            AidDarkdragonDive3 => (byte)3,
                            AidDarkdragonDive4 => (byte)4,
                            _ => (byte)1
                        };
                        _towerPos[_towerCount] = pos;
                        _towerEnd[_towerCount] = ResolveEndSec(in cast, nowSec, 2.5f);
                        _towerSoakers[_towerCount] = reqSoakers;
                        _towerCount++;
                    }
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDarkdragonDive && _predictedGeirCount < _predictedGeirDrakes.Length)
            {
                _predictedGeirDrakes[_predictedGeirCount++] = caster.EntityId;
                _predictedGeirEnd = nowSec + 3.5f;
            }
            else if (cast.ActionId == AidEyeOfTheTyrant)
            {
                _eyeStackActive = false;
            }
            else if (cast.ActionId == AidDrachenlanceAoe)
            {
                _drachenActive = false;
            }
            else if (cast.ActionId is AidDarkdragonDive1 or AidDarkdragonDive2 or AidDarkdragonDive3 or AidDarkdragonDive4)
            {
                _towerCount = 0;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidEyeOfTheTyrant:
                    _eyeStackActive = false;
                    break;
                case AidGnashingWheel:
                case AidLashingWheel:
                    if (_gnashActive)
                    {
                        if (_gnashEnd1 > 0f && nowSec < _gnashEnd2 - 0.5f)
                        {
                            _gnashFirst = !_gnashFirst;
                            _gnashEnd1 = _gnashEnd2;
                            _gnashEnd2 = 0f;
                        }
                        else
                        {
                            _gnashActive = false;
                        }
                    }
                    break;
                case AidDarkHighJump:
                case AidDarkSpineshatterDive:
                case AidDarkElusiveJump:
                    var jSlot = ResolveSlot(in caster);
                    if ((uint)jSlot < 8u)
                    {
                        _jumpVulnMask = _jumpVulnMask.With(jSlot);
                        if (_jumpOrder[jSlot] >= _jumpWave)
                            _jumpWave = _jumpOrder[jSlot] + 1;
                    }
                    if (_towerCount < _towerPos.Length)
                    {
                        var offset = cast.ActionId == AidDarkHighJump ? Vector2.Zero : MechanicsMath.DirectionFromFacing(cast.RotationRad) * 14f;
                        _towerPos[_towerCount] = caster.PosXZ + offset;
                        _towerEnd[_towerCount] = nowSec + 5.0f;
                        _towerSoakers[_towerCount] = 1;
                        _towerCount++;
                    }
                    break;
                case AidSoulTether:
                    _soulTetherActive = false;
                    break;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherHolyShieldBash && source.DataId != OidSerAdelphel && source.DataId != OidSerJanlenoux)
            {
                _soulTetherActive = true;
                _soulTetherSourceId = source.EntityId;
                _soulTetherTargetId = tether.TargetEntityId;
                _soulTetherEnd = nowSec + 6.0f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_eyeStackActive && now > _eyeStackEndSec + 0.5f) _eyeStackActive = false;
            if (_gnashActive && now > MathF.Max(_gnashEnd1, _gnashEnd2) + 0.5f) _gnashActive = false;
            if (_drachenActive && now > _drachenEndSec + 0.2f) _drachenActive = false;
            for (var i = _geirCount - 1; i >= 0; i--)
            {
                if (now > _geirEnd[i] + 0.2f)
                {
                    _geirCount--;
                    _geirOrigin[i] = _geirOrigin[_geirCount];
                    _geirFacing[i] = _geirFacing[_geirCount];
                    _geirEnd[i] = _geirEnd[_geirCount];
                }
            }
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (now > _towerEnd[i] + 0.3f)
                {
                    _towerCount--;
                    _towerPos[i] = _towerPos[_towerCount];
                    _towerEnd[i] = _towerEnd[_towerCount];
                    _towerSoakers[i] = _towerSoakers[_towerCount];
                }
            }
            if (_towerCount == 0 && _jumpWave > 3)
            {
                Array.Clear(_jumpOrder, 0, 8);
                Array.Clear(_jumpDir, 0, 8);
                _jumpVulnMask = PartyBitMask.Empty;
                _jumpWave = 0;
            }
            if (_predictedGeirCount > 0 && now > _predictedGeirEnd) _predictedGeirCount = 0;
            if (_soulTetherActive && now > _soulTetherEnd) _soulTetherActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_gnashActive)
            {
                var h1 = _gnashFirst
                    ? HazardSpec.Circle(_gnashOrigin, 8f, now, _gnashEnd1, id: AidGnashingWheel, actionId: AidGnashingWheel)
                    : HazardSpec.Donut(_gnashOrigin, 8f, 40f, now, _gnashEnd1, id: AidLashingWheel, actionId: AidLashingWheel);
                sink.SubmitHazard(in h1);
                if (_gnashEnd2 > 0f)
                {
                    var h2 = _gnashFirst
                        ? HazardSpec.Donut(_gnashOrigin, 8f, 40f, _gnashEnd1, _gnashEnd2, id: AidLashingWheel, actionId: AidLashingWheel)
                        : HazardSpec.Circle(_gnashOrigin, 8f, _gnashEnd1, _gnashEnd2, id: AidGnashingWheel, actionId: AidGnashingWheel);
                    sink.SubmitFutureHazard(in h2);
                }
            }

            if (_drachenActive)
                sink.SubmitHazard(HazardSpec.Cone(_drachenOrigin, _drachenFacing, 13f, MathF.PI * 0.25f, now, _drachenEndSec, id: AidDrachenlanceAoe, actionId: AidDrachenlanceAoe));

            for (var i = 0; i < _geirCount; i++)
                sink.SubmitHazard(HazardSpec.Rect(_geirOrigin[i], _geirFacing[i], 62f, 4f, now, _geirEnd[i], id: AidGeirskogul ^ unchecked((uint)(i + 1)), actionId: AidGeirskogul));

            for (var i = 0; i < _predictedGeirCount; i++)
            {
                if (!world.TryFindActor(_predictedGeirDrakes[i], out var drake))
                    continue;
                var bestDist = float.MaxValue;
                var bestPos = ArenaCenterXZ;
                for (var s = 0; s < 8; s++)
                {
                    if (!world.TryGetPartyMember(s, out var pm) || pm.IsDead) continue;
                    var ds = (pm.PosXZ - drake.PosXZ).LengthSquared();
                    if (ds < bestDist) { bestDist = ds; bestPos = pm.PosXZ; }
                }
                sink.SubmitFutureHazard(HazardSpec.Rect(drake.PosXZ, FacingTo(drake.PosXZ, bestPos), 62f, 4f, now, _predictedGeirEnd, ownerEntityId: drake.EntityId, id: AidGeirskogul ^ unchecked((uint)(i + 17)), actionId: AidGeirskogul));
            }

            if (_eyeStackActive && now <= _eyeStackEndSec)
            {
                var forbiddenStack = PartyBitMask.Empty;
                for (var s = 0; s < 8; s++)
                {
                    if (_jumpWave > 0 && _jumpOrder[s] == _jumpWave)
                        forbiddenStack = forbiddenStack.With(s);
                }
                var selfSlot = world.PlayerSlot;
                if ((uint)selfSlot < 8u && !forbiddenStack.Has(selfSlot))
                {
                    if (_eyeStackTargetId != 0UL && _eyeStackTargetId != world.Player.EntityId && world.TryFindActor(_eyeStackTargetId, out var eyeTgt))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = eyeTgt.PosXZ,
                            RadiusYalms = 3.5f,
                            TargetEntityId = eyeTgt.EntityId,
                            IsPartyStack = true,
                            TargetPartyMask = PartyBitMask.All8 & ~forbiddenStack,
                            Weight = 5.0f,
                            StartSec = now,
                            EndSec = _eyeStackEndSec,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        Span<ulong> excluded = stackalloc ulong[1];
                        excluded[0] = world.Player.EntityId;
                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 6f, forbiddenStack, excluded, out var gatherCenter, out var gatherRadius))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                IsPartyStack = true,
                                TargetPartyMask = PartyBitMask.All8 & ~forbiddenStack,
                                Weight = 5.0f,
                                StartSec = now,
                                EndSec = _eyeStackEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                }
            }

            if (_towerCount > 0)
            {
                var strategy = Module.ActiveStrategy;
                var towerPrio = strategy.GetOption("p3.nidhogg_tower_priority", "standard_roles");
                var isGame8 = string.Equals(towerPrio, "game8", StringComparison.OrdinalIgnoreCase);
                var roleOrder = strategy.RolePriorityOrder;

                var count = (byte)Math.Min(_towerCount, 4);
                var isMultiSoaker = false;
                for (var i = 0; i < count; i++)
                {
                    if (_towerSoakers[i] > 1)
                        isMultiSoaker = true;
                }

                // Sort towers CW from North (standard_roles) or CCW (game8) for stable priority assignment.
                Span<int> idxOrder = stackalloc int[4];
                Span<float> sortKey = stackalloc float[4];
                for (var i = 0; i < count; i++)
                {
                    idxOrder[i] = i;
                    var off = _towerPos[i] - ArenaCenterXZ;
                    var cw = MathF.Atan2(off.X, -off.Y);
                    if (cw < 0f) cw += MathF.PI * 2f;
                    sortKey[i] = isGame8 ? ((MathF.PI * 2f) - cw) : cw;
                }
                for (var i = 0; i < count - 1; i++)
                {
                    for (var j = i + 1; j < count; j++)
                    {
                        if (sortKey[j] < sortKey[i])
                        {
                            (sortKey[i], sortKey[j]) = (sortKey[j], sortKey[i]);
                            (idxOrder[i], idxOrder[j]) = (idxOrder[j], idxOrder[i]);
                        }
                    }
                }

                var allowedMask = PartyBitMask.All8;
                if (!isMultiSoaker && _jumpVulnMask.Bits != 0UL)
                {
                    var candidate = PartyBitMask.All8 & ~_jumpVulnMask;
                    if (candidate.Bits != 0UL)
                        allowedMask = candidate;
                }

                var slots = default(SlotCandidateBuffer8);
                var soakerCursor = 0;
                var earliestEnd = _towerEnd[idxOrder[0]];
                for (var i = 0; i < count; i++)
                {
                    var ti = idxOrder[i];
                    if (_towerEnd[ti] < earliestEnd)
                        earliestEnd = _towerEnd[ti];
                    var req = (byte)Math.Clamp((int)_towerSoakers[ti], 1, 8);
                    var pref = roleOrder[Math.Min(soakerCursor, roleOrder.Length - 1)];
                    soakerCursor += req;
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _towerPos[ti],
                        CoreRadiusYalms = 4.5f,
                        PreferredPosition = pref,
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = (!isMultiSoaker && _jumpVulnMask.Bits != 0UL) ? _jumpVulnMask : PartyBitMask.Empty,
                        IsVitalSlot = true,
                        MinSoakers = req,
                        MaxSoakers = req
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidDarkdragonDive,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = count,
                    Slots = slots,
                    ResolveAtSec = earliestEnd,
                    AllowedPartyMask = allowedMask,
                    IsSingleSoakerTowerSet = !isMultiSoaker
                });
            }

            if (_soulTetherActive && world.TryFindActor(_soulTetherTargetId, out var stTarget))
            {
                sink.SubmitHazard(HazardSpec.Circle(stTarget.PosXZ, 5f, now, _soulTetherEnd, stTarget.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic, _soulTetherSourceId, AidSoulTether, actionId: AidSoulTether));
            }
        }
    }

    /// <summary>P4 The Eyes: Hatebound (Clawbound/Fangbound orbs) and Mirage Dive baits.</summary>
    private sealed class Dsw2P4EyesComponent : EncounterComponent
    {
        private PartyBitMask _clawMask;
        private PartyBitMask _fangMask;
        private readonly ulong[] _mirageRecent = new ulong[8];
        private int _mirageCount;
        private bool _mirageActive;
        private float _mirageEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P4EyesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _clawMask = PartyBitMask.Empty;
            _fangMask = PartyBitMask.Empty;
            _mirageCount = 0;
            _mirageActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFlareStar);
            sink.RegisterOwnedActionId(AidFlareNova);
            sink.RegisterOwnedActionId(AidFlareNovaFail);
            sink.RegisterOwnedActionId(AidMirageDiveAoe);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = ResolveSlot(in actor);
            if ((uint)slot >= 8u) return;
            if (status.StatusId == SidClawbound) _clawMask = _clawMask.With(slot);
            else if (status.StatusId == SidFangbound) _fangMask = _fangMask.With(slot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = ResolveSlot(in actor);
            if ((uint)slot >= 8u) return;
            if (status.StatusId == SidClawbound) _clawMask = _clawMask.Without(slot);
            else if (status.StatusId == SidFangbound) _fangMask = _fangMask.Without(slot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMirageDive)
            {
                _mirageActive = true;
                _mirageEndSec = nowSec + 5.0f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMirageDiveAoe)
            {
                if (_mirageCount < _mirageRecent.Length)
                    _mirageRecent[_mirageCount++] = cast.TargetEntityId;
            }
            else if (cast.ActionId is AidFlareStar or AidFlareNova or AidFlareNovaFail)
            {
                // Handled dynamically via orb actor scan.
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_mirageActive && world.NowSec > _mirageEndSec + 1.5f)
            {
                _mirageActive = false;
                _mirageCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if ((a.DataId == OidAzurePrice || a.DataId == OidGildedPrice) && !a.IsDead && a.HitboxRadius > 1.5f)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 0x968400u + (uint)i, Kind = RadarMarkerKind.CircleRing, PosXZ = a.PosXZ, RadiusYalms = 6f, Label = a.DataId == OidAzurePrice ? "BLUE-ORB" : "GOLD-ORB", ExpiresAtSec = now + 0.5f });
                }
            }

            if (_mirageActive)
            {
                // Mirage Dive baits the 2 farthest alive players not yet hit in this sequence.
                var origin = world.PrimaryBoss.PosXZ.LengthSquared() > 1f ? world.PrimaryBoss.PosXZ : ArenaCenterXZ;
                Span<int> farSlots = stackalloc int[2];
                Span<float> farDistSq = stackalloc float[2];
                farSlots[0] = farSlots[1] = -1;
                farDistSq[0] = farDistSq[1] = -1f;
                for (var s = 0; s < 8; s++)
                {
                    if (!world.TryGetPartyMember(s, out var pm) || !pm.IsAlive)
                        continue;
                    var alreadyHit = false;
                    for (var r = 0; r < _mirageCount; r++)
                    {
                        if (_mirageRecent[r] == pm.EntityId) { alreadyHit = true; break; }
                    }
                    if (alreadyHit)
                        continue;
                    var dSq = Vector2.DistanceSquared(origin, pm.PosXZ);
                    if (dSq > farDistSq[0])
                    {
                        farDistSq[1] = farDistSq[0];
                        farSlots[1] = farSlots[0];
                        farDistSq[0] = dSq;
                        farSlots[0] = s;
                    }
                    else if (dSq > farDistSq[1])
                    {
                        farDistSq[1] = dSq;
                        farSlots[1] = s;
                    }
                }

                for (var k = 0; k < 2; k++)
                {
                    if (farSlots[k] >= 0 && world.TryGetPartyMember(farSlots[k], out var baiter) && baiter.EntityId != world.Player.EntityId)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            baiter.PosXZ, 4f, now, _mirageEndSec,
                            HazardCertainty.AllyOwnedDynamic, baiter.EntityId,
                            AidMirageDiveAoe + (uint)k, actionId: AidMirageDiveAoe));
                    }
                }
            }
            else if (_clawMask.Bits != 0UL || _fangMask.Bits != 0UL)
            {
                // Keep same-color Hatebound players separated (Claw=Red, Fang=Blue) while enabling opposite-color swap.
                var selfSlot = world.PlayerSlot;
                var sameMask = (uint)selfSlot < 8u && _clawMask.Has(selfSlot)
                    ? _clawMask
                    : ((uint)selfSlot < 8u && _fangMask.Has(selfSlot) ? _fangMask : PartyBitMask.Empty);
                if (sameMask.Bits != 0UL)
                {
                    for (var s = 0; s < 8; s++)
                    {
                        if (!sameMask.Has(s) || !world.TryGetPartyMember(s, out var pm) || pm.EntityId == world.Player.EntityId)
                            continue;
                        sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 3.5f, now, now + 1.5f, HazardCertainty.AllyOwnedDynamic, pm.EntityId, AidFlareStar + (uint)s, dangerWeight: 1.5f, actionId: AidFlareStar));
                    }
                }
            }
        }
    }

    /// <summary>P5 Thordan II: Wrath of the Heavens &amp; Death of the Heavens.</summary>
    private sealed class Dsw2P5WrathAndDeathComponent : EncounterComponent
    {
        private readonly ulong[] _spiralTargets = new ulong[2];
        private readonly ulong[] _spiralSources = new ulong[2];
        private int _spiralCount;
        private float _spiralEndSec;
        private ulong _leapTargetId;
        private float _leapEndSec;
        private bool _twistingActive;
        private Vector2 _twistingOrigin;
        private float _twistingFacing;
        private float _twistingEnd;
        private readonly Vector2[] _cauterizeOrigin = new Vector2[2];
        private readonly float[] _cauterizeFacing = new float[2];
        private readonly float[] _cauterizeEnd = new float[2];
        private int _cauterizeCount;
        private PartyBitMask _chainMask;
        private float _chainEndSec;
        private bool _mercyActive;
        private Vector2 _mercyOrigin;
        private float _mercyEnd;
        private readonly Vector2[] _liquidPos = new Vector2[5];
        private readonly float[] _liquidEnd = new float[5];
        private int _liquidCount;
        private readonly Vector2[] _altarPos = new Vector2[4];
        private readonly float[] _altarEnd = new float[4];
        private int _altarCount;
        private bool _spearActive;
        private Vector2 _spearOrigin;
        private float _spearFacing;
        private float _spearEnd;
        private PartyBitMask _doomMask;
        private readonly Vector2[] _cleansePos = new Vector2[4];
        private readonly float[] _cleanseEnd = new float[4];
        private int _cleanseCount;
        private ulong _cauterizeBaitId;
        private readonly EventObjTtlTracker _voidzoneTtl = new();

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P5WrathAndDeathComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _spiralCount = 0;
            _leapTargetId = 0UL;
            _twistingActive = false;
            _cauterizeCount = 0;
            _chainMask = PartyBitMask.Empty;
            _mercyActive = false;
            _liquidCount = 0;
            _altarCount = 0;
            _spearActive = false;
            _doomMask = PartyBitMask.Empty;
            _cleanseCount = 0;
            _cauterizeBaitId = 0UL;
            _voidzoneTtl.Clear();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSkywardLeapP5);
            sink.RegisterOwnedActionId(AidSpiralPierce);
            sink.RegisterOwnedActionId(AidTwistingDive);
            sink.RegisterOwnedActionId(AidCauterize1);
            sink.RegisterOwnedActionId(AidCauterize2);
            sink.RegisterOwnedActionId(AidChainLightning);
            sink.RegisterOwnedActionId(AidChainLightningAoe);
            sink.RegisterOwnedActionId(AidAscalonsMercyRevealedAoe);
            sink.RegisterOwnedActionId(AidLiquidHeaven);
            sink.RegisterOwnedActionId(AidAltarFlareAoe);
            sink.RegisterOwnedActionId(AidSpearOfTheFuryP5);
            sink.RegisterOwnedActionId(AidDeathstorm);
            sink.RegisterOwnedActionId(AidWingsOfSalvationAoe);
            sink.RegisterOwnedHeadmarkerId(IconSkywardLeapP5);
            sink.RegisterOwnedHeadmarkerId(IconCauterize);
            sink.RegisterOwnedTetherId(TetherSpiralPierce);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            switch (cast.ActionId)
            {
                case AidTwistingDive:
                    _twistingActive = true;
                    _twistingOrigin = pos;
                    _twistingFacing = cast.RotationRad;
                    _twistingEnd = ResolveEndSec(in cast, nowSec, 6.0f);
                    break;
                case AidCauterize1:
                case AidCauterize2:
                    if (_cauterizeCount < 2)
                    {
                        _cauterizeOrigin[_cauterizeCount] = pos;
                        _cauterizeFacing[_cauterizeCount] = cast.RotationRad;
                        _cauterizeEnd[_cauterizeCount] = ResolveEndSec(in cast, nowSec, 6.0f);
                        _cauterizeCount++;
                    }
                    break;
                case AidAscalonsMercyRevealedAoe:
                    _mercyActive = true;
                    _mercyOrigin = pos;
                    _mercyEnd = ResolveEndSec(in cast, nowSec, 1.5f);
                    break;
                case AidDreadWyrmsbreathNormal:
                case AidDreadWyrmsbreathGlow:
                    _voidzoneTtl.Clear();
                    break;
                case AidAltarFlareAoe:
                    if (_altarCount < 4)
                    {
                        _altarPos[_altarCount] = pos;
                        _altarEnd[_altarCount] = ResolveEndSec(in cast, nowSec, 4.0f);
                        _altarCount++;
                    }
                    break;
                case AidSpearOfTheFuryP5:
                    _spearActive = true;
                    _spearOrigin = pos;
                    _spearFacing = cast.RotationRad;
                    _spearEnd = ResolveEndSec(in cast, nowSec, 6.0f);
                    break;
                case AidWingsOfSalvationAoe:
                    if (_cleanseCount < 4)
                    {
                        _cleansePos[_cleanseCount] = pos;
                        _cleanseEnd[_cleanseCount] = ResolveEndSec(in cast, nowSec, 10.0f);
                        _cleanseCount++;
                    }
                    break;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherSpiralPierce && _spiralCount < 2)
            {
                _spiralSources[_spiralCount] = source.EntityId;
                _spiralTargets[_spiralCount] = tether.TargetEntityId;
                _spiralCount++;
                _spiralEndSec = nowSec + 6.5f;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolvedTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (iconId == IconSkywardLeapP5)
            {
                _leapTargetId = resolvedTargetId;
                _leapEndSec = nowSec + 6.4f;
            }
            else if (iconId == IconCauterize)
            {
                _cauterizeBaitId = resolvedTargetId;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDoom)
            {
                var slot = ResolveSlot(in actor);
                if ((uint)slot < 8u) _doomMask = _doomMask.With(slot);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDoom)
            {
                var slot = ResolveSlot(in actor);
                if ((uint)slot < 8u) _doomMask = _doomMask.Without(slot);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidSkywardLeapP5: _leapTargetId = 0UL; break;
                case AidSpiralPierce: _spiralCount = 0; break;
                case AidTwistingDive: _twistingActive = false; break;
                case AidCauterize1:
                case AidCauterize2:
                    if (_cauterizeCount > 0) _cauterizeCount--;
                    _cauterizeBaitId = 0UL;
                    break;
                case AidChainLightning:
                    _chainEndSec = nowSec + 5.0f;
                    var clSlot = ResolveSlot(in caster);
                    if ((uint)clSlot < 8u)
                        _chainMask = _chainMask.With(clSlot);
                    break;
                case AidChainLightningAoe:
                    _chainMask = PartyBitMask.Empty;
                    _chainEndSec = 0f;
                    break;
                case AidLiquidHeaven:
                    if (_liquidCount < 5)
                    {
                        _liquidPos[_liquidCount] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        _liquidEnd[_liquidCount] = nowSec + 1.1f;
                        _liquidCount++;
                    }
                    break;
                case AidDeathstorm:
                    break;
                case AidSpearOfTheFuryP5: _spearActive = false; break;
                case AidAscalonsMercyRevealedAoe: _mercyActive = false; break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_spiralCount > 0 && now > _spiralEndSec + 0.5f) _spiralCount = 0;
            if (_leapTargetId != 0UL && now > _leapEndSec + 0.5f) _leapTargetId = 0UL;
            if (_twistingActive && now > _twistingEnd + 0.3f) _twistingActive = false;
            if (_cauterizeCount > 0 && now > _cauterizeEnd[0] + 0.5f) _cauterizeCount = 0;
            if (_mercyActive && now > _mercyEnd + 0.3f) _mercyActive = false;
            if (_spearActive && now > _spearEnd + 0.3f) _spearActive = false;
            for (var i = _liquidCount - 1; i >= 0; i--)
            {
                if (now > _liquidEnd[i] + 0.5f)
                {
                    _liquidCount--;
                    _liquidPos[i] = _liquidPos[_liquidCount];
                    _liquidEnd[i] = _liquidEnd[_liquidCount];
                }
            }
            for (var i = _altarCount - 1; i >= 0; i--)
            {
                if (now > _altarEnd[i] + 0.3f)
                {
                    _altarCount--;
                    _altarPos[i] = _altarPos[_altarCount];
                    _altarEnd[i] = _altarEnd[_altarCount];
                }
            }
            for (var i = _cleanseCount - 1; i >= 0; i--)
            {
                if (now > _cleanseEnd[i] + 0.5f)
                {
                    _cleanseCount--;
                    _cleansePos[i] = _cleansePos[_cleanseCount];
                    _cleanseEnd[i] = _cleanseEnd[_cleanseCount];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_leapTargetId != 0UL && _leapTargetId != world.Player.EntityId && world.TryFindActor(_leapTargetId, out var lt))
                sink.SubmitHazard(HazardSpec.Circle(lt.PosXZ, 24f, now, _leapEndSec, HazardCertainty.AllyOwnedDynamic, lt.EntityId, AidSkywardLeapP5, actionId: AidSkywardLeapP5));

            for (var i = 0; i < _spiralCount; i++)
            {
                if (world.TryFindActor(_spiralSources[i], out var spSrc) && world.TryFindActor(_spiralTargets[i], out var spDst))
                    sink.SubmitHazard(HazardSpec.Rect(spSrc.PosXZ, FacingTo(spSrc.PosXZ, spDst.PosXZ), 50f, 8f, now, _spiralEndSec, ownerEntityId: spSrc.EntityId, id: AidSpiralPierce ^ unchecked((uint)(i + 1)), actionId: AidSpiralPierce));
            }

            if (_twistingActive)
                sink.SubmitHazard(HazardSpec.Rect(_twistingOrigin, _twistingFacing, 60f, 5f, now, _twistingEnd, id: AidTwistingDive, actionId: AidTwistingDive));

            for (var i = 0; i < _cauterizeCount; i++)
                sink.SubmitHazard(HazardSpec.Rect(_cauterizeOrigin[i], _cauterizeFacing[i], 48f, 10f, now, _cauterizeEnd[i], id: AidCauterize1 + (uint)i, actionId: AidCauterize1));

            if (_cauterizeBaitId == world.Player.EntityId)
                sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.Mitigation, ActionOrStatusId = IconCauterize, TriggerAtSec = now + 4.0f, Severity = 3, HintCode = "dsw2_p5_cauterize_bait" });

            if (_mercyActive)
            {
                for (var s = 0; s < 8; s++)
                {
                    if (world.TryGetPartyMember(s, out var pm) && pm.EntityId != world.Player.EntityId)
                        sink.SubmitHazard(HazardSpec.Cone(_mercyOrigin, FacingTo(_mercyOrigin, pm.PosXZ), 50f, MathF.PI / 12f, now, _mercyEnd, HazardCertainty.AllyOwnedDynamic, pm.EntityId, AidAscalonsMercyRevealedAoe ^ unchecked((uint)(s + 1)), actionId: AidAscalonsMercyRevealedAoe));
                }
            }

            for (var i = 0; i < _liquidCount; i++)
                sink.SubmitHazard(HazardSpec.Circle(_liquidPos[i], 6f, now, _liquidEnd[i], id: AidLiquidHeaven ^ unchecked((uint)(i + 1)), actionId: AidLiquidHeaven));

            for (var i = 0; i < _altarCount; i++)
                sink.SubmitHazard(HazardSpec.Circle(_altarPos[i], 8f, now, _altarEnd[i], id: AidAltarFlareAoe ^ unchecked((uint)(i + 1)), actionId: AidAltarFlareAoe));

            if (_spearActive)
                sink.SubmitHazard(HazardSpec.Rect(_spearOrigin, _spearFacing, 50f, 5f, now, _spearEnd, id: AidSpearOfTheFuryP5, actionId: AidSpearOfTheFuryP5));

            if (_chainEndSec > now)
            {
                var useMask = _chainMask.Bits != 0UL;
                for (var s = 0; s < 8; s++)
                {
                    if (useMask && !_chainMask.Has(s))
                        continue;
                    if (!world.TryGetPartyMember(s, out var pm) || !pm.IsAlive || pm.EntityId == world.Player.EntityId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 5f, now, _chainEndSec, HazardCertainty.AllyOwnedDynamic, pm.EntityId, AidChainLightningAoe + (uint)s, dangerWeight: 2.2f, actionId: AidChainLightningAoe));
                }
            }

            for (var i = 0; i < _cleanseCount; i++)
                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 0x968500u + (uint)i, Kind = RadarMarkerKind.CircleRing, PosXZ = _cleansePos[i], RadiusYalms = 4f, Label = "CLEANSE", ExpiresAtSec = _cleanseEnd[i] });

            if (_cleanseCount > 0 && _doomMask.Bits != 0UL)
            {
                var cSlots = default(SlotCandidateBuffer8);
                var cCount = (byte)Math.Min(_cleanseCount, 4);
                var nonDoomMask = PartyBitMask.All8 & ~_doomMask;
                for (var i = 0; i < cCount; i++)
                {
                    cSlots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _cleansePos[i],
                        CoreRadiusYalms = 3.5f,
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = nonDoomMask,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidWingsOfSalvationAoe,
                    StageIndex = 2,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = cCount,
                    Slots = cSlots,
                    ResolveAtSec = _cleanseEnd[0],
                    AllowedPartyMask = _doomMask,
                    IsSingleSoakerTowerSet = true
                });
            }

            if (_doomMask.Bits != 0UL)
                sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.Cleanse, ActionOrStatusId = SidDoom, TargetPartyMask = _doomMask, TriggerAtSec = now + 4.0f, Severity = 4, HintCode = "dsw2_p5_doom" });

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidVoidzoneTwister && a.EventState != 7 && _voidzoneTtl.IsActive(a.EntityId, now, 12.0f))
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 2f, now, now + 1.0f, ownerEntityId: a.EntityId, id: OidVoidzoneTwister ^ unchecked((uint)a.EntityId), actionId: AidTwistingDive));
                else if (a.DataId == OidVoidzoneLiquidHeaven && a.EventState != 7 && _voidzoneTtl.IsActive(a.EntityId, now, 25.0f))
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 6f, now, now + 1.0f, ownerEntityId: a.EntityId, id: OidVoidzoneLiquidHeaven ^ unchecked((uint)a.EntityId), actionId: AidLiquidHeaven));
                else if (a.DataId == OidMeteorCircle && !a.IsDead)
                    sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = a.EntityId, DataId = a.DataId, Kind = PriorityTargetKind.FocusAdd, Priority = 90, ReasonCode = "dsw2_p5_meteor" });
            }
        }
    }

    /// <summary>P6 Double Dragons (part 1): Wyrmsbreath, Swirling Blizzard, Akh Afah, Hallowed Wings, Cauterize.</summary>
    private sealed class Dsw2P6WyrmsAndWingsComponent : EncounterComponent
    {
        private bool _swirlingActive;
        private Vector2 _swirlingOrigin;
        private float _swirlingEnd;
        private bool _wingsActive;
        private Vector2 _wingsOrigin;
        private float _wingsFacing;
        private float _wingsEnd;
        private bool _cauterizeNActive;
        private ulong _cauterizeNCasterId;
        private Vector2 _cauterizeNOrigin;
        private float _cauterizeNFacing;
        private float _cauterizeNEnd;
        private bool _cauterizeHActive;
        private ulong _cauterizeHCasterId;
        private Vector2 _cauterizeHOrigin;
        private float _cauterizeHFacing;
        private float _cauterizeHEnd;
        private bool _akhAfahActive;
        private float _akhAfahEnd;
        private readonly ulong[] _breathSrc = new ulong[4];
        private readonly ulong[] _breathDst = new ulong[4];
        private readonly bool[] _breathNear = new bool[4];
        private int _breathCount;
        private float _breathEnd;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P6WyrmsAndWingsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _swirlingActive = false;
            _wingsActive = false;
            _cauterizeNActive = false;
            _cauterizeHActive = false;
            _akhAfahActive = false;
            _breathCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSwirlingBlizzard);
            sink.RegisterOwnedActionId(AidDarkOrb);
            sink.RegisterOwnedActionId(AidHolyOrb);
            sink.RegisterOwnedActionId(AidStaggeringBreath);
            sink.RegisterOwnedActionId(AidAkhAfahN);
            sink.RegisterOwnedActionId(AidAkhAfahNAoe);
            sink.RegisterOwnedActionId(AidAkhAfahH);
            sink.RegisterOwnedActionId(AidAkhAfahHAoe);
            sink.RegisterOwnedActionId(AidHallowedWingsLn);
            sink.RegisterOwnedActionId(AidHallowedWingsLf);
            sink.RegisterOwnedActionId(AidHallowedWingsRn);
            sink.RegisterOwnedActionId(AidHallowedWingsRf);
            sink.RegisterOwnedActionId(AidHallowedWingsAoeLeft);
            sink.RegisterOwnedActionId(AidHallowedWingsAoeRight);
            sink.RegisterOwnedActionId(AidCauterizeN);
            sink.RegisterOwnedActionId(AidCauterizeH);
            sink.RegisterOwnedTetherId(TetherFlameIceBreathNear);
            sink.RegisterOwnedTetherId(TetherFlameBreath);
            sink.RegisterOwnedTetherId(TetherIceBreath);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            switch (cast.ActionId)
            {
                case AidSwirlingBlizzard:
                    _swirlingActive = true;
                    _swirlingOrigin = pos;
                    _swirlingEnd = ResolveEndSec(in cast, nowSec, 7.0f);
                    break;
                case AidAkhAfahN:
                case AidAkhAfahH:
                    _akhAfahActive = true;
                    _akhAfahEnd = ResolveEndSec(in cast, nowSec, 8.0f);
                    break;
                case AidHallowedWingsLn:
                case AidHallowedWingsLf:
                case AidHallowedWingsRn:
                case AidHallowedWingsRf:
                    var isLeft = cast.ActionId is AidHallowedWingsLn or AidHallowedWingsLf;
                    var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                    var orthoLeft = new Vector2(dir.Y, -dir.X);
                    _wingsActive = true;
                    _wingsOrigin = caster.PosXZ + orthoLeft * (isLeft ? 11f : -11f);
                    _wingsFacing = cast.RotationRad;
                    _wingsEnd = ResolveEndSec(in cast, nowSec, 7.5f) + 0.8f;
                    break;
                case AidCauterizeN:
                    _cauterizeNActive = true;
                    _cauterizeNCasterId = caster.EntityId;
                    _cauterizeNOrigin = pos;
                    _cauterizeNFacing = cast.RotationRad;
                    _cauterizeNEnd = ResolveEndSec(in cast, nowSec, 5.0f);
                    break;
                case AidCauterizeH:
                    _cauterizeHActive = true;
                    _cauterizeHCasterId = caster.EntityId;
                    _cauterizeHOrigin = pos;
                    _cauterizeHFacing = cast.RotationRad;
                    _cauterizeHEnd = ResolveEndSec(in cast, nowSec, 5.0f);
                    break;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId is TetherFlameBreath or TetherIceBreath or TetherFlameIceBreathNear)
            {
                if (_breathCount < 4)
                {
                    _breathSrc[_breathCount] = tether.TargetEntityId;
                    _breathDst[_breathCount] = source.EntityId;
                    _breathNear[_breathCount] = tether.TetherId == TetherFlameIceBreathNear;
                    _breathCount++;
                    _breathEnd = nowSec + 6.5f;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidSwirlingBlizzard: _swirlingActive = false; break;
                case AidAkhAfahNAoe:
                case AidAkhAfahHAoe:
                    _akhAfahActive = false;
                    break;
                case AidHallowedWingsAoeLeft:
                case AidHallowedWingsAoeRight:
                    _wingsActive = false;
                    break;
                case AidCauterizeN: _cauterizeNActive = false; break;
                case AidCauterizeH: _cauterizeHActive = false; break;
                case AidFlameBreath:
                case AidIceBreath:
                    _breathCount = 0;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_swirlingActive && now > _swirlingEnd + 0.5f) _swirlingActive = false;
            if (_wingsActive && now > _wingsEnd + 0.5f) _wingsActive = false;
            if (_cauterizeNActive && now > _cauterizeNEnd + 0.5f) _cauterizeNActive = false;
            else if (_cauterizeNActive && _cauterizeNCasterId != 0UL && world.TryFindActor(_cauterizeNCasterId, out var cn) && cn.PosXZ.LengthSquared() > 1f)
                _cauterizeNOrigin = cn.PosXZ;
            if (_cauterizeHActive && now > _cauterizeHEnd + 0.5f) _cauterizeHActive = false;
            else if (_cauterizeHActive && _cauterizeHCasterId != 0UL && world.TryFindActor(_cauterizeHCasterId, out var ch) && ch.PosXZ.LengthSquared() > 1f)
                _cauterizeHOrigin = ch.PosXZ;
            if (_akhAfahActive && now > _akhAfahEnd + 0.5f) _akhAfahActive = false;
            if (_breathCount > 0 && now > _breathEnd + 0.5f) _breathCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_swirlingActive && _swirlingEnd > now)
                sink.SubmitHazard(HazardSpec.Donut(_swirlingOrigin, 20f, 35f, now, _swirlingEnd, id: AidSwirlingBlizzard, actionId: AidSwirlingBlizzard));
            if (_wingsActive && _wingsEnd > now)
                sink.SubmitHazard(HazardSpec.Rect(_wingsOrigin, _wingsFacing, 50f, 11f, now, _wingsEnd, id: AidHallowedWingsAoeLeft, actionId: AidHallowedWingsAoeLeft));
            var avoidFire = world.HasStatus(world.Player.EntityId, SidBoiling) || world.HasStatus(world.Player.EntityId, SidPyretic);
            var avoidIce = world.HasStatus(world.Player.EntityId, SidFreezing) || world.HasStatus(world.Player.EntityId, SidIceResistanceDown);
            if (_cauterizeNActive && !avoidIce && _cauterizeNEnd > now)
                sink.SubmitHazard(HazardSpec.Rect(_cauterizeNOrigin, _cauterizeNFacing, 80f, 11f, now, _cauterizeNEnd, id: AidCauterizeN, actionId: AidCauterizeN));
            if (_cauterizeHActive && !avoidFire && _cauterizeHEnd > now)
                sink.SubmitHazard(HazardSpec.Rect(_cauterizeHOrigin, _cauterizeHFacing, 80f, 11f, now, _cauterizeHEnd, id: AidCauterizeH, actionId: AidCauterizeH));

            if (_akhAfahActive && _akhAfahEnd > now)
            {
                // 2 x 4-man Light Party stacks (G1 vs G2); avoid opposite Light Party cluster.
                var myLpMask = PartyGroupHelper.ResolveLightPartyMask(world.Player.PartyPosition);
                if (myLpMask != PartyPositionMask.None)
                {
                    var oppCenter = Vector2.Zero;
                    var oppCount = 0;
                    for (var s = 0; s < 8; s++)
                    {
                        if (!world.TryGetPartyMember(s, out var pm) || !pm.IsAlive)
                            continue;
                        if (PartyGroupHelper.AreOppositeLightParties(world.Player.PartyPosition, pm.PartyPosition))
                        {
                            oppCenter += pm.PosXZ;
                            oppCount++;
                        }
                    }

                    Span<Vector2> avoidCenters = stackalloc Vector2[1];
                    var avoidCount = 0;
                    if (oppCount > 0)
                    {
                        var oppPos = oppCenter / oppCount;
                        avoidCenters[avoidCount++] = oppPos;
                        sink.SubmitHazard(HazardSpec.Circle(oppPos, 5.5f, MathF.Max(now, _akhAfahEnd - 0.35f), MathF.Max(now, _akhAfahEnd), HazardCertainty.DeterministicStatic, 0UL, AidAkhAfahHAoe, dangerWeight: 2.5f, actionId: AidAkhAfahHAoe));
                    }

                    Span<ulong> excluded = stackalloc ulong[1];
                    excluded[0] = world.Player.EntityId;
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 6f, PartyBitMask.Empty, excluded,
                            out var gatherCenter, out var gatherRadius,
                            avoidOtherStackCenters: avoidCenters[..avoidCount],
                            allowedPositions: myLpMask))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            RadiusYalms = gatherRadius,
                            TargetEntityId = 0UL,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 4.5f,
                            StartSec = now,
                            EndSec = _akhAfahEnd,
                            IsMandatory = true
                        });
                    }
                }
                sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.HealCheck, ActionOrStatusId = AidAkhAfahNAoe, TriggerAtSec = _akhAfahEnd, Severity = 4, HintCode = "dsw2_p6_akh_afah_hp" });
            }

            for (var i = 0; i < _breathCount; i++)
            {
                if (world.TryFindActor(_breathSrc[i], out var bSrc) && world.TryFindActor(_breathDst[i], out var bDst))
                {
                    if (bDst.EntityId != world.Player.EntityId)
                        sink.SubmitHazard(HazardSpec.Cone(bSrc.PosXZ, FacingTo(bSrc.PosXZ, bDst.PosXZ), 100f, MathF.PI / 18f, now, _breathEnd, HazardCertainty.AllyOwnedDynamic, bDst.EntityId, AidFlameBreath, actionId: AidFlameBreath));
                    else if (_breathNear[i])
                        sink.SubmitCoupledBand(new CoupledBandSpec { RuleId = TetherFlameIceBreathNear, Kind = CoupledBandKind.PairDistanceBand, PartnerEntityId = bSrc.EntityId, AnchorXZ = bSrc.PosXZ, MinDistanceYalms = 25f, StartSec = now, EndSec = _breathEnd, Weight = 2.5f });
                }
            }
        }
    }

    /// <summary>P6 Double Dragons (part 2): Wroth Flames, Akh Morn, Hot Wing/Tail, Spreading/Entangled Flames, Touchdown, Boiling Pyretic.</summary>
    private sealed class Dsw2P6WrothAndTouchdownComponent : EncounterComponent
    {
        private readonly TimedArea[] _blasts = new TimedArea[10];
        private uint _blastSequence;
        private int _blastCount;
        private bool _akhMornActive;
        private int _akhMornHits;
        private float _akhMornEnd;
        private bool _hotWingActive;
        private readonly Vector2[] _hotWingOrigin = new Vector2[2];
        private readonly float[] _hotWingFacing = new float[2];
        private readonly uint[] _hotWingIds = new uint[2];
        private uint _hotWingSequence;
        private float _hotWingEnd;
        private int _hotWingCount;
        private bool _hotTailActive;
        private Vector2 _hotTailOrigin;
        private float _hotTailFacing;
        private float _hotTailEnd;
        private PartyBitMask _spreadMask;
        private PartyBitMask _entangledMask;
        private float _flamesEndSec;
        private bool _touchdownActive;
        private float _touchdownEndSec;
        private PartyBitMask _boilingMask;
        private PartyBitMask _freezingMask;
        private float _pyreticEndSec;
        private readonly EventObjTtlTracker _voidzoneTtl = new();

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P6WrothAndTouchdownComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _blastCount = 0;
            _blastSequence = 0;
            _hotWingSequence = 0;
            _akhMornActive = false;
            _akhMornHits = 0;
            _hotWingActive = false;
            _hotWingCount = 0;
            _hotTailActive = false;
            _spreadMask = PartyBitMask.Empty;
            _entangledMask = PartyBitMask.Empty;
            _flamesEndSec = 0f;
            _touchdownActive = false;
            _boilingMask = PartyBitMask.Empty;
            _freezingMask = PartyBitMask.Empty;
            _pyreticEndSec = 0f;
            _voidzoneTtl.Clear();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFlameBlast);
            sink.RegisterOwnedActionId(AidAkhMornFirst);
            sink.RegisterOwnedActionId(AidAkhMornRest);
            sink.RegisterOwnedActionId(AidHotWingAoe);
            sink.RegisterOwnedActionId(AidHotTailAoe);
            sink.RegisterOwnedActionId(AidSpreadingFlames);
            sink.RegisterOwnedActionId(AidEntangledFlames);
            sink.RegisterOwnedActionId(AidTouchdownAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            switch (cast.ActionId)
            {
                case AidFlameBlast:
                    if (_blastCount < _blasts.Length)
                    {
                        _blasts[_blastCount++] = new TimedArea
                        {
                            Id = HazardSpec.InstanceId(AidFlameBlast, ++_blastSequence),
                            CasterId = caster.EntityId,
                            PosXZ = pos,
                            EndSec = ResolveEndSec(in cast, nowSec, 5.0f)
                        };
                    }
                    break;
                case AidAkhMornFirst:
                    _akhMornActive = true;
                    _akhMornHits = 0;
                    _akhMornEnd = ResolveEndSec(in cast, nowSec, 8.0f);
                    break;
                case AidHotWingAoe:
                    _hotWingActive = true;
                    if (_hotWingCount < 2)
                    {
                        _hotWingIds[_hotWingCount] = HazardSpec.InstanceId(AidHotWingAoe, ++_hotWingSequence);
                        _hotWingOrigin[_hotWingCount] = pos;
                        _hotWingFacing[_hotWingCount] = cast.RotationRad;
                        _hotWingCount++;
                    }
                    _hotWingEnd = ResolveEndSec(in cast, nowSec, 6.5f);
                    break;
                case AidHotTailAoe:
                    _hotTailActive = true;
                    _hotTailOrigin = pos;
                    _hotTailFacing = cast.RotationRad;
                    _hotTailEnd = ResolveEndSec(in cast, nowSec, 6.5f);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidFlameBlast:
                    if (_blastCount > 0)
                    {
                        var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        var match = _blastCount - 1;
                        for (var i = 0; i < _blastCount; i++)
                        {
                            var sameCaster = _blasts[i].CasterId == caster.EntityId;
                            var bestSameCaster = _blasts[match].CasterId == caster.EntityId;
                            if (sameCaster != bestSameCaster ? sameCaster
                                : Vector2.DistanceSquared(_blasts[i].PosXZ, pos) < Vector2.DistanceSquared(_blasts[match].PosXZ, pos))
                                match = i;
                        }
                        _blasts[match] = _blasts[--_blastCount];
                    }
                    break;
                case AidAkhMornFirst:
                case AidAkhMornRest:
                    if (++_akhMornHits >= 4) _akhMornActive = false;
                    break;
                case AidHotWingAoe:
                    _hotWingActive = false;
                    _hotWingCount = 0;
                    break;
                case AidHotTailAoe:
                    _hotTailActive = false;
                    break;
                case AidSpreadingFlames:
                    _spreadMask = PartyBitMask.Empty;
                    break;
                case AidEntangledFlames:
                    _entangledMask = PartyBitMask.Empty;
                    break;
                case AidTouchdown:
                    _touchdownActive = true;
                    _touchdownEndSec = nowSec + 7.0f;
                    break;
                case AidTouchdownAoe:
                    _touchdownActive = false;
                    break;
                case AidShockwaveP7:
                case AidAlternativeEnd:
                    _voidzoneTtl.Clear();
                    break;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = ResolveSlot(in actor);
            if ((uint)slot >= 8u) return;
            switch (status.StatusId)
            {
                case SidSpreadingFlames:
                    _spreadMask = _spreadMask.With(slot);
                    _flamesEndSec = nowSec + MathF.Max(4.0f, status.RemainingSec);
                    break;
                case SidEntangledFlames:
                    _entangledMask = _entangledMask.With(slot);
                    _flamesEndSec = nowSec + MathF.Max(4.0f, status.RemainingSec);
                    break;
                case SidBoiling:
                    _boilingMask = _boilingMask.With(slot);
                    _pyreticEndSec = nowSec + MathF.Max(3.0f, status.RemainingSec);
                    break;
                case SidFreezing:
                    _freezingMask = _freezingMask.With(slot);
                    break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = ResolveSlot(in actor);
            if ((uint)slot >= 8u) return;
            if (status.StatusId == SidPyretic)
                _boilingMask = _boilingMask.Without(slot);
            else if (status.StatusId == SidBoiling)
                _boilingMask = _boilingMask.Without(slot);
            else if (status.StatusId == SidFreezing)
                _freezingMask = _freezingMask.Without(slot);
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _blastCount - 1; i >= 0; i--)
            {
                if (now > _blasts[i].EndSec + 0.3f)
                    _blasts[i] = _blasts[--_blastCount];
            }
            if (_akhMornActive && now > _akhMornEnd + 5.0f) _akhMornActive = false;
            if (_hotWingActive && now > _hotWingEnd + 0.4f) { _hotWingActive = false; _hotWingCount = 0; }
            if (_hotTailActive && now > _hotTailEnd + 0.4f) _hotTailActive = false;
            if (_touchdownActive && now > _touchdownEndSec + 0.5f) _touchdownActive = false;
            if ((_spreadMask.Bits != 0UL || _entangledMask.Bits != 0UL) && now > _flamesEndSec + 1.0f)
            {
                _spreadMask = PartyBitMask.Empty;
                _entangledMask = PartyBitMask.Empty;
            }
            if (_boilingMask.Bits != 0UL && now > _pyreticEndSec + 0.5f)
                _boilingMask = PartyBitMask.Empty;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _blastCount; i++)
            {
                if (_blasts[i].EndSec > now)
                    sink.SubmitHazard(HazardSpec.Cross(_blasts[i].PosXZ, 0f, 44f, 3f, now, _blasts[i].EndSec, id: _blasts[i].Id, actionId: AidFlameBlast));
            }

            if (_hotWingActive && _hotWingEnd > now)
            {
                for (var i = 0; i < _hotWingCount; i++)
                    sink.SubmitHazard(HazardSpec.Rect(_hotWingOrigin[i], _hotWingFacing[i], 50f, 10.5f, now, _hotWingEnd, id: _hotWingIds[i], actionId: AidHotWingAoe));
            }
            if (_hotTailActive && _hotTailEnd > now)
                sink.SubmitHazard(HazardSpec.Rect(_hotTailOrigin, _hotTailFacing, 50f, 8f, now, _hotTailEnd, id: AidHotTailAoe, actionId: AidHotTailAoe));

            if (_akhMornActive)
            {
                Span<ulong> excluded = stackalloc ulong[1];
                excluded[0] = world.Player.EntityId;
                if (StackGatherHelper.TryResolveSelfGatherTarget(
                        in world, 6f, PartyBitMask.Empty, excluded, out var amCenter, out var amRadius))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = amCenter,
                        RadiusYalms = amRadius,
                        TargetEntityId = 0UL,
                        IsPartyStack = true,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4.5f,
                        StartSec = now,
                        EndSec = _akhMornEnd,
                        IsMandatory = true
                    });
                }
                sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.Mitigation, ActionOrStatusId = AidAkhMornFirst, TriggerAtSec = _akhMornEnd, Severity = 4, HintCode = "dsw2_p6_akh_morn" });
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidVoidzoneAkhMorn && a.EventState != 7 && _voidzoneTtl.IsActive(a.EntityId, now, 30.0f))
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 6f, now, now + 1.0f, ownerEntityId: a.EntityId, id: OidVoidzoneAkhMorn ^ unchecked((uint)a.EntityId), actionId: AidAkhMornFirst));
            }

            // Wroth Flames: 4 SpreadingFlames (spread), 2 EntangledFlames (2x2-man stacks), 2 blank (pair 1-to-1 with Entangled).
            if ((_spreadMask.Bits != 0UL || _entangledMask.Bits != 0UL) && _flamesEndSec > now)
            {
                var flamesEnd = _flamesEndSec;
                var flamesStart = MathF.Max(now, flamesEnd - 0.35f);
                var selfSlot = world.PlayerSlot;
                var selfIsSpread = (uint)selfSlot < 8u && _spreadMask.Has(selfSlot);

                for (var s = 0; s < 8; s++)
                {
                    if (!_spreadMask.Has(s) || !world.TryGetPartyMember(s, out var pm) || !pm.IsAlive)
                        continue;
                    if (pm.EntityId != world.Player.EntityId)
                        sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 5f, now, flamesEnd, HazardCertainty.AllyOwnedDynamic, pm.EntityId, HazardSpec.InstanceId(AidSpreadingFlames, pm.EntityId), dangerWeight: 2.2f, actionId: AidSpreadingFlames));
                }

                Span<ulong> entIds = stackalloc ulong[4];
                Span<Vector2> entPos = stackalloc Vector2[4];
                var entCount = 0;
                var selfEntIdx = -1;
                var activeEntMask = PartyBitMask.Empty;
                for (var s = 0; s < 8 && entCount < 4; s++)
                {
                    if (!_entangledMask.Has(s) || !world.TryGetPartyMember(s, out var pm) || !pm.IsAlive)
                        continue;
                    if (pm.EntityId == world.Player.EntityId)
                        selfEntIdx = entCount;
                    entIds[entCount] = pm.EntityId;
                    entPos[entCount] = pm.PosXZ;
                    activeEntMask = activeEntMask.With(s);
                    entCount++;
                }

                if (entCount > 0)
                {
                    var blankMask = PartyBitMask.All8 & ~_spreadMask & ~activeEntMask;
                    if (selfIsSpread)
                    {
                        for (var v = 0; v < entCount; v++)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(
                                entPos[v], 5f, flamesStart, flamesEnd,
                                HazardCertainty.DeterministicStatic, entIds[v],
                                HazardSpec.InstanceId(AidEntangledFlames, entIds[v]), dangerWeight: 2.6f, targetPartyMask: _spreadMask, actionId: AidEntangledFlames));
                        }
                    }
                    else if (selfEntIdx >= 0)
                    {
                        Span<Vector2> otherStacks = stackalloc Vector2[3];
                        var otherCount = 0;
                        for (var v = 0; v < entCount; v++)
                        {
                            if (v == selfEntIdx)
                                continue;
                            otherStacks[otherCount++] = entPos[v];
                            sink.SubmitHazard(HazardSpec.Circle(
                                entPos[v], 5f, flamesStart, flamesEnd,
                                HazardCertainty.DeterministicStatic, entIds[v],
                                HazardSpec.InstanceId(AidEntangledFlames, entIds[v]), dangerWeight: 2.8f, actionId: AidEntangledFlames));
                        }

                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 5f, _spreadMask | activeEntMask, entIds[..entCount],
                                out var gatherCenter, out var gatherRadius,
                                avoidOtherStackCenters: otherStacks[..otherCount]))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = activeEntMask,
                                Weight = 4.5f,
                                StartSec = now,
                                EndSec = flamesEnd,
                                IsMandatory = true
                            });
                        }
                    }
                    else if (entCount == 1)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = entPos[0],
                            RadiusYalms = 3.0f,
                            TargetEntityId = entIds[0],
                            TargetPartyMask = blankMask,
                            Weight = 5.0f,
                            StartSec = now,
                            EndSec = flamesEnd,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        // Blank players pair 1-to-1 with the 2 EntangledFlames carriers and avoid the opposite stack.
                        var nearestIdx = 0;
                        var bestDistSq = Vector2.DistanceSquared(world.Player.PosXZ, entPos[0]);
                        for (var v = 1; v < entCount; v++)
                        {
                            var dSq = Vector2.DistanceSquared(world.Player.PosXZ, entPos[v]);
                            if (dSq < bestDistSq)
                            {
                                bestDistSq = dSq;
                                nearestIdx = v;
                            }
                        }

                        var eSlots = default(SlotCandidateBuffer8);
                        for (var v = 0; v < entCount; v++)
                        {
                            eSlots[v] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)v,
                                AnchorXZ = entPos[v],
                                CoreRadiusYalms = 3.0f,
                                AllowedPositions = PartyPositionMask.All,
                                ForbiddenPartyMask = _spreadMask | activeEntMask,
                                IsVitalSlot = true,
                                MinSoakers = 1,
                                MaxSoakers = 1
                            };
                            if (v != nearestIdx)
                            {
                                sink.SubmitHazard(HazardSpec.Circle(
                                    entPos[v], 4.5f, flamesStart, flamesEnd,
                                    HazardCertainty.DeterministicStatic, entIds[v],
                                    HazardSpec.InstanceId(AidEntangledFlames + 8u, entIds[v]), dangerWeight: 2.2f, actionId: AidEntangledFlames));
                            }
                        }
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidEntangledFlames,
                            StageIndex = 1,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)entCount,
                            Slots = eSlots,
                            ResolveAtSec = _flamesEndSec,
                            AllowedPartyMask = blankMask
                        });
                    }
                    sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.Mitigation, ActionOrStatusId = AidEntangledFlames, TargetPartyMask = activeEntMask, TriggerAtSec = _flamesEndSec, Severity = 3, HintCode = "dsw2_p6_entangled" });
                }
            }

            if (_touchdownActive && _touchdownEndSec > now)
            {
                sink.SubmitHazard(HazardSpec.Circle(ArenaCenterXZ, 20f, now, _touchdownEndSec, id: AidTouchdownAoe, actionId: AidTouchdownAoe));
                sink.SubmitHazard(HazardSpec.Circle(ArenaCenterXZ + new Vector2(0f, 25f), 20f, now, _touchdownEndSec, id: AidTouchdownAoe + 1u, actionId: AidTouchdownAoe));
            }

            if (_boilingMask.Bits != 0UL && _pyreticEndSec > now)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Pyretic,
                    StartSec = now,
                    EndSec = _pyreticEndSec,
                    TargetPartyMask = _boilingMask
                });
            }
        }
    }

    /// <summary>Preserved P6 Mortal Vow tracker using module-private RunState.</summary>
    private sealed class Dsw2P6MortalVowTracker : EncounterComponent
    {
        private float _vowEndSec;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P6MortalVowTracker(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _vowEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMortalVowApply);
            sink.RegisterOwnedActionId(AidMortalVowPass);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidMortalVow)
            {
                RunState.SetEntityId("dsw2_mortal_vow_holder", actor.EntityId);
                RunState.SetInt64("dsw2_mortal_vow_progress", RunState.GetInt64("dsw2_mortal_vow_progress") + 1L);
                _vowEndSec = nowSec + MathF.Max(1.0f, status.RemainingSec);
            }
            else if (status.StatusId == SidMortalAtonement && (uint)actor.PartySlot < 8u)
            {
                var mask = RunState.GetBitMask("dsw2_mortal_atonement_mask");
                RunState.SetBitMask("dsw2_mortal_atonement_mask", mask.With(actor.PartySlot));
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidMortalVowApply or AidMortalVowPass)
                RunState.SetInt64("dsw2_mortal_vow_progress", RunState.GetInt64("dsw2_mortal_vow_progress") + 1L);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var holderId = RunState.GetEntityId("dsw2_mortal_vow_holder");
            if (holderId == 0UL || !world.TryFindActor(holderId, out var holder) || !holder.IsAlive)
                return;

            var now = world.NowSec;
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = 0x968600u,
                Kind = RadarMarkerKind.CircleRing,
                PosXZ = holder.PosXZ,
                RadiusYalms = 3.5f,
                Label = "VOW",
                ExpiresAtSec = now + 1.0f
            });

            if (_vowEndSec <= now || _vowEndSec - now > 6.5f)
                return;

            var atonementMask = RunState.GetBitMask("dsw2_mortal_atonement_mask");
            var selfSlot = world.PlayerSlot;
            var selfHasAtonement = (uint)selfSlot < 8u && atonementMask.Has(selfSlot);

            if (holderId == world.Player.EntityId)
            {
                for (var s = 0; s < 8; s++)
                {
                    if (!atonementMask.Has(s) || !world.TryGetPartyMember(s, out var pm) || !pm.IsAlive || pm.EntityId == holderId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 4.5f, now, _vowEndSec, HazardCertainty.AllyOwnedDynamic, pm.EntityId, AidMortalVowPass + (uint)s, dangerWeight: 2.2f, actionId: AidMortalVowPass));
                }
            }
            else if (selfHasAtonement)
            {
                sink.SubmitHazard(HazardSpec.Circle(holder.PosXZ, 4.5f, now, _vowEndSec, HazardCertainty.AllyOwnedDynamic, holderId, AidMortalVowPass, dangerWeight: 2.8f, targetPartyMask: atonementMask, actionId: AidMortalVowPass));
            }
        }
    }

    /// <summary>P7 Dragon-King Thordan: Flames/Ice of Ascalon, Exaflare's Edge, Trinity, Akh Morn's Edge, Gigaflare's Edge, Morn Afah's Edge.</summary>
    private sealed class Dsw2P7DragonKingComponent : EncounterComponent
    {
        private struct ExaLine
        {
            public bool Active;
            public Vector2 NextPos;
            public Vector2 Advance;
            public float NextSec;
            public int Remaining;
        }

        private bool _ascalonActive;
        private bool _ascalonIce;
        private Vector2 _ascalonOrigin;
        private float _ascalonEnd;
        private readonly ExaLine[] _exaLines = new ExaLine[12];
        private int _exaCount;
        private bool _trinityActive;
        private float _trinityEnd;
        private readonly Vector2[] _akhTowers = new Vector2[4];
        private readonly bool[] _akhTowerIsTank = new bool[4];
        private int _akhTowerCount;
        private float _akhTowerEnd;
        private readonly Vector2[] _gigaPos = new Vector2[3];
        private readonly float[] _gigaEnd = new float[3];
        private readonly uint[] _gigaAid = new uint[3];
        private int _gigaCount;
        private readonly Vector2[] _mornTowers = new Vector2[4];
        private int _mornTowerCount;
        private float _mornTowerEnd;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public Dsw2P7DragonKingComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _ascalonActive = false;
            _exaCount = 0;
            _trinityActive = false;
            _akhTowerCount = 0;
            _gigaCount = 0;
            _mornTowerCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFlamesOfAscalon);
            sink.RegisterOwnedActionId(AidIceOfAscalon);
            sink.RegisterOwnedActionId(AidExaflaresEdgeFirst);
            sink.RegisterOwnedActionId(AidExaflaresEdgeRest);
            sink.RegisterOwnedActionId(AidTrinityAoe1);
            sink.RegisterOwnedActionId(AidTrinityAoe2);
            sink.RegisterOwnedActionId(AidTrinityAoe3);
            sink.RegisterOwnedActionId(AidAkhMornsEdgeAoeFirstNormal1);
            sink.RegisterOwnedActionId(AidAkhMornsEdgeAoeFirstNormal2);
            sink.RegisterOwnedActionId(AidAkhMornsEdgeAoeFirstTanks);
            sink.RegisterOwnedActionId(AidAkhMornsEdgeAoeRestTanks);
            sink.RegisterOwnedActionId(AidGigaflaresEdgeAoe1);
            sink.RegisterOwnedActionId(AidGigaflaresEdgeAoe2);
            sink.RegisterOwnedActionId(AidGigaflaresEdgeAoe3);
            sink.RegisterOwnedActionId(AidMornAfahsEdgeFirst1);
            sink.RegisterOwnedActionId(AidMornAfahsEdgeFirst2);
            sink.RegisterOwnedActionId(AidMornAfahsEdgeFirst3);
            sink.RegisterOwnedActionId(AidMornAfahsEdgeRest);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidGenericMechanic && actor.DataId == OidDragonKingThordan && (status.ExtraParam == 0x12Au || status.ExtraParam == 0x12Bu))
            {
                _ascalonActive = true;
                _ascalonIce = status.ExtraParam == 0x12Bu;
                _ascalonOrigin = actor.PosXZ;
                _ascalonEnd = nowSec + 6.2f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            switch (cast.ActionId)
            {
                case AidExaflaresEdgeFirst:
                    var fwd = MechanicsMath.DirectionFromFacing(cast.RotationRad) * 7f;
                    var left = new Vector2(fwd.Y, -fwd.X);
                    var right = new Vector2(-fwd.Y, fwd.X);
                    var firstEnd = ResolveEndSec(in cast, nowSec, 6.9f);
                    AddExaLine(pos, fwd, firstEnd);
                    AddExaLine(pos, left, firstEnd);
                    AddExaLine(pos, right, firstEnd);
                    break;
                case AidAkhMornsEdgeAoeFirstNormal1:
                case AidAkhMornsEdgeAoeFirstNormal2:
                case AidAkhMornsEdgeAoeFirstTanks:
                    if (_akhTowerCount < _akhTowers.Length)
                    {
                        _akhTowers[_akhTowerCount] = pos;
                        _akhTowerIsTank[_akhTowerCount] = cast.ActionId == AidAkhMornsEdgeAoeFirstTanks;
                        _akhTowerCount++;
                        _akhTowerEnd = ResolveEndSec(in cast, nowSec, 6.7f);
                    }
                    break;
                case AidGigaflaresEdgeAoe1:
                case AidGigaflaresEdgeAoe2:
                case AidGigaflaresEdgeAoe3:
                    if (_gigaCount < 3)
                    {
                        var gEnd = ResolveEndSec(in cast, nowSec, 9.0f);
                        var ins = _gigaCount;
                        while (ins > 0 && _gigaEnd[ins - 1] > gEnd)
                        {
                            _gigaPos[ins] = _gigaPos[ins - 1];
                            _gigaEnd[ins] = _gigaEnd[ins - 1];
                            _gigaAid[ins] = _gigaAid[ins - 1];
                            ins--;
                        }
                        _gigaPos[ins] = pos;
                        _gigaEnd[ins] = gEnd;
                        _gigaAid[ins] = cast.ActionId;
                        _gigaCount++;
                    }
                    break;
                case AidMornAfahsEdgeFirst1:
                case AidMornAfahsEdgeFirst2:
                case AidMornAfahsEdgeFirst3:
                    if (_mornTowerCount < _mornTowers.Length)
                    {
                        _mornTowers[_mornTowerCount++] = pos;
                        _mornTowerEnd = ResolveEndSec(in cast, nowSec, 10.7f);
                    }
                    break;
                case AidTrinity:
                    _trinityActive = true;
                    _trinityEnd = nowSec + 4.0f;
                    break;
            }
        }

        private void AddExaLine(Vector2 pos, Vector2 adv, float firstSec)
        {
            if (_exaCount < _exaLines.Length)
            {
                _exaLines[_exaCount++] = new ExaLine { Active = true, NextPos = pos, Advance = adv, NextSec = firstSec, Remaining = 6 };
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidFlamesOfAscalon:
                case AidIceOfAscalon:
                    _ascalonActive = false;
                    break;
                case AidExaflaresEdgeFirst:
                case AidExaflaresEdgeRest:
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = 0; i < _exaCount; i++)
                    {
                        if (_exaLines[i].Active && (_exaLines[i].NextPos - pos).LengthSquared() <= 2.5f)
                        {
                            _exaLines[i].NextPos += _exaLines[i].Advance;
                            _exaLines[i].NextSec = nowSec + 1.9f;
                            if (--_exaLines[i].Remaining <= 0)
                                _exaLines[i].Active = false;
                        }
                    }
                    break;
                case AidTrinityAoe1:
                case AidTrinityAoe2:
                case AidTrinityAoe3:
                    _trinityActive = false;
                    break;
                case AidAkhMornsEdgeAoeRestTanks:
                    _akhTowerCount = 0;
                    break;
                case AidMornAfahsEdgeRest:
                    _mornTowerCount = 0;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidGigaflaresEdgeAoe1 or AidGigaflaresEdgeAoe2 or AidGigaflaresEdgeAoe3 && _gigaCount > 0)
            {
                for (var i = 0; i < _gigaCount; i++)
                {
                    if (_gigaAid[i] != cast.ActionId)
                        continue;
                    for (var j = i; j < _gigaCount - 1; j++)
                    {
                        _gigaPos[j] = _gigaPos[j + 1];
                        _gigaEnd[j] = _gigaEnd[j + 1];
                        _gigaAid[j] = _gigaAid[j + 1];
                    }
                    _gigaCount--;
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_ascalonActive && now > _ascalonEnd + 0.5f) _ascalonActive = false;
            var anyExa = false;
            for (var i = 0; i < _exaCount; i++)
            {
                if (_exaLines[i].Active && now > _exaLines[i].NextSec + 2.5f)
                    _exaLines[i].Active = false;
                if (_exaLines[i].Active) anyExa = true;
            }
            if (!anyExa) _exaCount = 0;
            if (_trinityActive && now > _trinityEnd + 0.5f) _trinityActive = false;
            if (_gigaCount > 0)
            {
                var write = 0;
                for (var i = 0; i < _gigaCount; i++)
                {
                    if (now <= _gigaEnd[i] + 0.5f)
                    {
                        _gigaPos[write] = _gigaPos[i];
                        _gigaEnd[write] = _gigaEnd[i];
                        _gigaAid[write] = _gigaAid[i];
                        write++;
                    }
                }
                _gigaCount = write;
            }
            if (_akhTowerCount > 0 && now > _akhTowerEnd + 8.0f) _akhTowerCount = 0;
            if (_mornTowerCount > 0 && now > _mornTowerEnd + 10.0f) _mornTowerCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_ascalonActive)
            {
                var h = _ascalonIce
                    ? HazardSpec.Donut(_ascalonOrigin, 8f, 50f, now, _ascalonEnd, id: AidIceOfAscalon, actionId: AidIceOfAscalon)
                    : HazardSpec.Circle(_ascalonOrigin, 8f, now, _ascalonEnd, id: AidFlamesOfAscalon, actionId: AidFlamesOfAscalon);
                sink.SubmitHazard(in h);
            }

            for (var i = 0; i < _exaCount; i++)
            {
                ref readonly var l = ref _exaLines[i];
                if (!l.Active) continue;
                sink.SubmitHazard(HazardSpec.Circle(l.NextPos, 6f, now, l.NextSec, id: AidExaflaresEdgeFirst + (uint)i, actionId: AidExaflaresEdgeFirst));
                if (l.Remaining > 1)
                    sink.SubmitFutureHazard(HazardSpec.Circle(l.NextPos + l.Advance, 6f, l.NextSec, l.NextSec + 1.9f, id: AidExaflaresEdgeRest + (uint)i, actionId: AidExaflaresEdgeRest));
                if (l.Remaining > 2)
                    sink.SubmitFutureHazard(HazardSpec.Circle(l.NextPos + l.Advance * 2f, 6f, l.NextSec + 1.9f, l.NextSec + 3.8f, id: AidExaflaresEdgeRest + 16u + (uint)i, actionId: AidExaflaresEdgeRest));
            }

            if (_gigaCount > 0)
            {
                sink.SubmitHazard(HazardSpec.Circle(_gigaPos[0], 20f, now, _gigaEnd[0], id: _gigaAid[0], actionId: _gigaAid[0]));
                if (_gigaCount > 1)
                    sink.SubmitFutureHazard(HazardSpec.Circle(_gigaPos[1], 20f, _gigaEnd[0], _gigaEnd[1], id: _gigaAid[1], actionId: _gigaAid[1]));
            }

            if (_akhTowerCount > 0)
            {
                var tankMask = PartyBitMask.Empty;
                for (var s = 0; s < 8; s++)
                {
                    if (world.TryGetPartyMember(s, out var pm) && pm.IsAlive && pm.Role == JobRole.Tank)
                        tankMask = tankMask.With(s);
                }
                var nonTankMask = PartyBitMask.All8 & ~tankMask;
                var slots = default(SlotCandidateBuffer8);
                var count = (byte)Math.Min(_akhTowerCount, 4);
                for (var i = 0; i < count; i++)
                {
                    var isTankTower = _akhTowerIsTank[i];
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _akhTowers[i],
                        CoreRadiusYalms = 4f,
                        AllowedPositions = isTankTower
                            ? (PartyPositionMask.MT | PartyPositionMask.ST)
                            : (PartyPositionMask.All & ~(PartyPositionMask.MT | PartyPositionMask.ST)),
                        ForbiddenPartyMask = isTankTower ? nonTankMask : tankMask,
                        IsVitalSlot = true,
                        MinSoakers = (byte)(isTankTower ? 2 : 3),
                        MaxSoakers = (byte)(isTankTower ? 2 : 3)
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidAkhMornsEdge,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = count,
                    Slots = slots,
                    ResolveAtSec = _akhTowerEnd,
                    AllowedPartyMask = PartyBitMask.All8
                });
            }

            if (_mornTowerCount > 0)
            {
                var slots = default(SlotCandidateBuffer8);
                var count = (byte)Math.Min(_mornTowerCount, 4);
                for (var i = 0; i < count; i++)
                {
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _mornTowers[i],
                        CoreRadiusYalms = 4f,
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true,
                        MinSoakers = 2,
                        MaxSoakers = 3
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidMornAfahsEdge,
                    StageIndex = 1,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = count,
                    Slots = slots,
                    ResolveAtSec = _mornTowerEnd,
                    AllowedPartyMask = PartyBitMask.All8
                });
            }

            if (_trinityActive)
            {
                for (var s = 0; s < 8; s++)
                {
                    if (!world.TryGetPartyMember(s, out var pm) || pm.EntityId == world.Player.EntityId) continue;
                    if (pm.Role == JobRole.Tank)
                        sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 3f, now, _trinityEnd, HazardCertainty.AllyOwnedDynamic, pm.EntityId, AidTrinityAoe1, actionId: AidTrinityAoe1));
                }
            }
        }
    }
}

/// <summary>Stateless ECS rule transformer enforcing DSW2 square/circle arena invariants.</summary>
public sealed class Dsw2ArenaRuleTransformer : IDutyRuleTransformer
{
    public void Transform(ReadOnlySpan<MechEvent> events, MechWorld world, DutyEcsBlueprint blueprint)
    {
        if (blueprint.BaseArena.Shape == ArenaShape.Unbounded)
            return;

        if (world.EffectiveArenaBounds.Shape == ArenaShape.Unbounded)
            ArenaCompositionSystem.Run(world, blueprint);
    }
}
