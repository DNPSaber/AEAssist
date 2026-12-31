using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Tea;

/// <summary>
/// The Epic of Alexander (Ultimate) (TEA) P1-P4 self-contained encounter script.
/// Preserves TeaLimitCutComponent and TeaFateCalibrationComponent while completing
/// full-phase mechanics from BMR with zero hot-path allocations.
/// </summary>
public sealed class TeaEncounterScript : EcsEncounterModule
{
    public const string Key = "tea";
    public const uint MapTerritoryId = 887u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 20f;
    private const float DegToRad = MathF.PI / 180f;

    // -------------------------------------------------------------------------
    // Object IDs (BMR TEAEnums.cs + legacy clone OID)
    // -------------------------------------------------------------------------
    public const uint OidBossP1 = 0x2C47u;
    public const uint OidLiquidHand = 0x2C48u;
    public const uint OidLiquidRage = 0x2C49u;
    public const uint OidJagdDoll = 0x2C4Au;
    public const uint OidEmbolus = 0x2C4Bu;
    public const uint OidBruteJustice = 0x2C4Cu;
    public const uint OidSteamChakram = 0x2C4Du;
    public const uint OidCruiseChaser = 0x2C4Eu;
    public const uint OidPlasmaShield = 0x2C4Fu;
    public const uint OidGelidGaol = 0x2C81u;
    public const uint OidPlasmasphere = 0x2C50u;
    public const uint OidTrueHeart = 0x2C52u;
    public const uint OidAlexanderPrime = 0x2C53u;
    public const uint OidJudgmentCrystal = 0x2C54u;
    public const uint OidPerfectAlexander = 0x2C55u;
    public const uint OidFateProjection = 0x2C56u;
    public const uint OidLegacyFateClone = 0x2C58u;
    public const uint OidWormhole1 = 0x1EA1DFu;

    // -------------------------------------------------------------------------
    // Legacy preserved constants
    // -------------------------------------------------------------------------
    public const uint AidLimitCut = 18499u;
    public const uint AidWormhole = 18548u;
    public const uint IconLimitCutBase = 0x4Fu; // Icons 1..8 map to 0x4F..0x56

    // -------------------------------------------------------------------------
    // P1 Living Liquid Action IDs
    // -------------------------------------------------------------------------
    public const uint AidExhaust = 18462u;
    public const uint AidProteanWaveLiquidVisBoss = 18466u;
    public const uint AidProteanWaveLiquidInvisBoss = 18467u;
    public const uint AidProteanWaveLiquidVisHelper = 18468u;
    public const uint AidProteanWaveLiquidInvisHelper = 18469u;
    public const uint AidCascade = 18470u;
    public const uint AidDrainageP1 = 18471u;
    public const uint AidHandOfPrayer = 18475u;
    public const uint AidHandOfParting = 18476u;
    public const uint AidHandOfPain = 18477u;
    public const uint AidFluidSwing = 18864u;
    public const uint AidSluice = 18865u;
    public const uint AidSplash = 18866u;
    public const uint AidProteanWaveTornadoVis = 18869u;
    public const uint AidProteanWaveTornadoInvis = 18870u;
    public const uint AidFluidStrike = 18871u;

    // -------------------------------------------------------------------------
    // P2 Intermission & BJ+CC Action IDs
    // -------------------------------------------------------------------------
    public const uint AidOpticalSight = 18479u;
    public const uint AidHawkBlasterIntermission = 18480u;
    public const uint AidHawkBlasterP2 = 18481u;
    public const uint AidPropellerWind = 18482u;
    public const uint AidAlphaSwordP2 = 18484u;
    public const uint AidPhoton = 18486u;
    public const uint AidPhotonAoe = 18487u;
    public const uint AidGavel = 18492u;
    public const uint AidJudgmentNisi = 18494u;
    public const uint AidLinkUp = 18495u;
    public const uint AidCrashingWave = 18496u;
    public const uint AidCrashingThunder = 18497u;
    public const uint AidFlarethrowerP2 = 18501u;
    public const uint AidFlarethrowerP2Aoe = 18502u;
    public const uint AidDoubleRocketPunch = 18503u;
    public const uint AidSuperJump = 18505u;
    public const uint AidSuperJumpAoe = 18506u;
    public const uint AidApocalypticRay = 18507u;
    public const uint AidApocalypticRayAoe = 18508u;
    public const uint AidMissileCommand = 18509u;
    public const uint AidEarthMissileBaited = 18510u;
    public const uint AidEarthMissileIce = 18511u;
    public const uint AidEnumeration = 18512u;
    public const uint AidHiddenMinefield = 18513u;
    public const uint AidHiddenMine = 18514u;
    public const uint AidHiddenMineShrapnel = 18515u;
    public const uint AidJKick = 18516u;
    public const uint AidEyeOfTheChakram = 18517u;
    public const uint AidWhirlwind = 18882u;
    public const uint AidSpinCrusher = 19058u;
    public const uint AidSuperBlasstyChargeP2 = 19279u;

    // -------------------------------------------------------------------------
    // P3 Alexander Prime Action IDs
    // -------------------------------------------------------------------------
    public const uint AidSacramentWormhole = 18519u;
    public const uint AidTemporalStasis = 18522u;
    public const uint AidJudgmentCrystal = 18523u;
    public const uint AidJudgmentCrystalAoe = 18524u;
    public const uint AidInception = 18526u;
    public const uint AidSacramentInception = 18527u;
    public const uint AidRepentance3 = 18535u;
    public const uint AidRepentance2 = 18536u;
    public const uint AidRepentance1 = 18537u;
    public const uint AidAlphaSwordP3 = 18539u;
    public const uint AidFlarethrowerP3 = 18540u;
    public const uint AidWormholeFormation = 18542u;
    public const uint AidInceptionFormation = 18543u;
    public const uint AidAetheroplasm = 18546u;
    public const uint AidDivineJudgmentRaidwide = 18554u;
    public const uint AidSuperBlasstyChargeP3 = 18883u;
    public const uint AidIncineratingHeat = 19025u;
    public const uint AidChasteningHeat = 19072u;
    public const uint AidDivineSpear = 19074u;
    public const uint AidTetrashatter = 19080u;

    // -------------------------------------------------------------------------
    // P4 Perfect Alexander Action IDs
    // -------------------------------------------------------------------------
    public const uint AidFateCalibrationAlpha = 18556u;
    public const uint AidFinalWord = 18557u;
    public const uint AidOrdainedMotion = 18558u;
    public const uint AidOrdainedStillness = 18559u;
    public const uint AidOrdainedMotionFail = 18560u;
    public const uint AidOrdainedStillnessFail = 18561u;
    public const uint AidFateCalibrationBetaJJump = 18565u;
    public const uint AidFateCalibrationBetaRadiantSacrament = 18566u;
    public const uint AidFateCalibrationAlphaResolveSacrament = 18569u;
    public const uint AidOpticalSightSpread = 18570u;
    public const uint AidOpticalSightStack = 18571u;
    public const uint AidIndividualReprobation = 18572u;
    public const uint AidCollectiveReprobation = 18573u;
    public const uint AidAlmightyJudgment = 18574u;
    public const uint AidAlmightyJudgmentVisual = 18575u;
    public const uint AidAlmightyJudgmentAoe = 18576u;
    public const uint AidOrdainedPunishment = 18577u;
    public const uint AidOrdainedCapitalPunishment = 18578u;
    public const uint AidOrdainedCapitalPunishmentAoe = 18579u;
    public const uint AidIrresistibleGrace = 18580u;
    public const uint AidTemporalInterference = 18582u;
    public const uint AidTemporalPrison = 18583u;
    public const uint AidFateCalibrationAlphaOrdainedMotion2 = 18585u;
    public const uint AidFateCalibrationBetaJump = 18589u;
    public const uint AidFateCalibrationBetaDonut = 18590u;
    public const uint AidFateCalibrationAlphaSacrament = 18591u;
    public const uint AidFateCalibrationBetaKillBeaconSpread = 18594u;
    public const uint AidFateCalibrationBetaKillBeaconStack = 18595u;
    public const uint AidFateCalibrationAlphaDefamation = 18596u;
    public const uint AidFateCalibrationAlphaAggravatedAssault = 18597u;
    public const uint AidFateCalibrationAlphaSharedSentence = 18598u;
    public const uint AidFateCalibrationAlphaResolveOrdainedMotion = 18859u;
    public const uint AidFateCalibrationAlphaResolveOrdainedStillness = 18860u;
    public const uint AidOrdainedMotionSuccess = 19039u;
    public const uint AidOrdainedStillnessSuccess = 19040u;
    public const uint AidFateCalibrationAlphaOrdainedMotion1 = 19213u;
    public const uint AidFateCalibrationAlphaOrdainedStillness1 = 19214u;
    public const uint AidFateCalibrationBeta = 19220u;

    // -------------------------------------------------------------------------
    // Status, Tether & Icon IDs
    // -------------------------------------------------------------------------
    public const uint SidPhysicalVulnerabilityUp = 695u;
    public const uint SidThrottle = 700u;
    public const uint SidInvincibility = 775u;
    public const uint SidTemporalDisplacement = 1119u;
    public const uint SidAggravatedAssault = 1121u;
    public const uint SidSharedSentence = 1122u;
    public const uint SidHouseArrest = 1123u;
    public const uint SidRestrainingOrder = 1124u;
    public const uint SidFinalDecreeNisiGamma = 2137u;
    public const uint SidFinalDecreeNisiDelta = 2138u;
    public const uint SidFinalJudgmentNisiGamma = 2139u;
    public const uint SidFinalJudgmentNisiDelta = 2140u;
    public const uint SidCompressedWater = 2142u;
    public const uint SidCompressedLightning = 2143u;
    public const uint SidEnigmaCodexHeart = 2147u;
    public const uint SidFinalWordContactProhibition = 2152u;
    public const uint SidFinalWordContactRegulation = 2153u;
    public const uint SidFinalWordEscapeProhibition = 2154u;
    public const uint SidFinalWordEscapeDetection = 2155u;
    public const uint SidFateCalibrationBeta = 2195u;
    public const uint SidFinalDecreeNisiAlpha = 2222u;
    public const uint SidFinalDecreeNisiBeta = 2223u;
    public const uint SidFinalJudgmentNisiAlpha = 2224u;
    public const uint SidFinalJudgmentNisiBeta = 2225u;
    public const uint SidContactProhibitionOrdained = 3055u;
    public const uint SidContactRegulationOrdained = 3056u;
    public const uint SidEscapeProhibitionOrdained = 3057u;
    public const uint SidEscapeDetectionOrdained = 3058u;

    public const uint TetherDrainage = 3u;
    public const uint TetherPlasmasphere = 12u;
    public const uint TetherHouseArrest = 28u;
    public const uint TetherRestrainingOrder = 29u;
    public const uint TetherFateProjection = 98u;

    public const uint IconOpticalSightStack = 62u;
    public const uint IconEnumeration = 65u;
    public const uint IconEarthMissileIce = 67u;
    public const uint IconCompressedWater = 68u;
    public const uint IconCompressedLightning = 69u;
    public const uint IconOpticalSightSpread = 139u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public TeaEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));

        b.Oid(OidBossP1, 1, isBoss: true);
        b.Oid(OidBruteJustice, 2, isBoss: true);
        b.Oid(OidCruiseChaser, 3, isBoss: true);
        b.Oid(OidAlexanderPrime, 4, isBoss: true);
        b.Oid(OidPerfectAlexander, 5, isBoss: true);

        b.Action(AidCascade, 10);
        b.Action(AidJKick, 11);
        b.Action(AidLimitCut, 12);
        b.Action(AidTemporalStasis, 13);
        b.Action(AidInceptionFormation, 14);
        b.Action(AidWormholeFormation, 15);
        b.Action(AidDivineJudgmentRaidwide, 16);
        b.Action(AidFinalWord, 17);
        b.Action(AidFateCalibrationAlpha, 18);
        b.Action(AidFateCalibrationBeta, 19);
        b.Action(AidTemporalPrison, 20);

        b.Icon(IconLimitCutBase, 30);
        b.Icon(IconEnumeration, 31);
        b.Icon(IconCompressedWater, 32);
        b.Icon(IconCompressedLightning, 33);

        b.Transformer(new TeaArenaRuleTransformer());
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TeaLimitCutComponent(this));
        ActivatePersistentComponent(new TeaP1LivingLiquidComponent(this));
        ActivatePersistentComponent(new TeaP2BjCcComponent(this));
        ActivatePersistentComponent(new TeaP2NisiComponent(this));
        ActivatePersistentComponent(new TeaP3TemporalStasisComponent(this));
        ActivatePersistentComponent(new TeaP3InceptionComponent(this));
        ActivatePersistentComponent(new TeaP3WormholeComponent(this));
        ActivatePersistentComponent(new TeaP4FinalWordComponent(this));
        ActivatePersistentComponent(new TeaFateCalibrationComponent(this));
    }

    // =========================================================================
    // 1. Limit Cut (preserved IconLimitCutBase = 0x4F + Alpha/Blassty/Chakram)
    // =========================================================================
    private sealed class TeaLimitCutComponent : EncounterComponent
    {
        private struct ActiveRect
        {
            public bool Active;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float HalfWidth;
            public float EndSec;
            public uint ActionId;
        }

        private readonly byte[] _orderBySlot = new byte[8];
        private readonly ulong[] _pendingOrderIds = new ulong[8];
        private readonly byte[] _pendingOrders = new byte[8];
        private int _pendingOrderCount;
        private readonly ActiveRect[] _chakrams = new ActiveRect[4];
        private float _endSec;
        private int _hitsDone;
        private bool _wormholeMode;
        private float _wormholeUntilSec;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TeaLimitCutComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_orderBySlot, 0, _orderBySlot.Length);
            _pendingOrderCount = 0;
            Array.Clear(_chakrams, 0, _chakrams.Length);
            _endSec = 0f;
            _hitsDone = 0;
            _wormholeMode = false;
            _wormholeUntilSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAlphaSwordP2);
            sink.RegisterOwnedActionId(AidSuperBlasstyChargeP2);
            sink.RegisterOwnedActionId(AidSuperBlasstyChargeP3);
            sink.RegisterOwnedActionId(AidEyeOfTheChakram);
            for (uint i = 0; i < 8u; i++)
                sink.RegisterOwnedHeadmarkerId(IconLimitCutBase + i);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is < IconLimitCutBase or > (IconLimitCutBase + 7u))
                return;

            var order = (byte)(iconId - IconLimitCutBase + 1u);
            if (_endSec <= nowSec)
                _hitsDone = 0;
            _endSec = nowSec + 24f;
            if (nowSec <= _wormholeUntilSec)
                _wormholeMode = true;
            if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
            {
                for (var i = 0; i < _pendingOrderCount; i++)
                {
                    if (_pendingOrderIds[i] == targetEntityId)
                    {
                        _pendingOrders[i] = order;
                        return;
                    }
                }
                if (_pendingOrderCount < _pendingOrderIds.Length)
                {
                    _pendingOrderIds[_pendingOrderCount] = targetEntityId;
                    _pendingOrders[_pendingOrderCount] = order;
                    _pendingOrderCount++;
                }
                return;
            }

            var slot = actor.PartySlot >= 0 ? actor.PartySlot : -1;
            if ((uint)slot < 8u)
            {
                _orderBySlot[slot] = order;
                RunState.SetInt64(SlotKey(slot), order);
            }
        }

        private void FlushPendingOrders(in EncounterWorldView world)
        {
            for (var i = _pendingOrderCount - 1; i >= 0; i--)
            {
                if (world.TryFindPartySlot(_pendingOrderIds[i], out var slot) && (uint)slot < 8u)
                {
                    var order = _pendingOrders[i];
                    _orderBySlot[slot] = order;
                    RunState.SetInt64(SlotKey(slot), order);
                    _pendingOrderCount--;
                    _pendingOrderIds[i] = _pendingOrderIds[_pendingOrderCount];
                    _pendingOrders[i] = _pendingOrders[_pendingOrderCount];
                }
            }
        }

        private static string SlotKey(int slot) => slot switch
        {
            0 => "tea_lc_slot_0",
            1 => "tea_lc_slot_1",
            2 => "tea_lc_slot_2",
            3 => "tea_lc_slot_3",
            4 => "tea_lc_slot_4",
            5 => "tea_lc_slot_5",
            6 => "tea_lc_slot_6",
            _ => "tea_lc_slot_7"
        };

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWormholeFormation)
            {
                _wormholeMode = true;
                _wormholeUntilSec = nowSec + 35f;
                _hitsDone = 0;
            }
            else if (cast.ActionId == AidIncineratingHeat)
            {
                _wormholeMode = false;
                _endSec = 0f;
            }
            else if (cast.ActionId == AidEyeOfTheChakram)
            {
                for (var i = 0; i < _chakrams.Length; i++)
                {
                    if (!_chakrams[i].Active)
                    {
                        _chakrams[i] = new ActiveRect
                        {
                            Active = true,
                            OriginXZ = caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            Length = 73f,
                            HalfWidth = 3f,
                            EndSec = nowSec + (cast.DurationSec > 0f ? cast.DurationSec : 6f),
                            ActionId = AidEyeOfTheChakram
                        };
                        break;
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidAlphaSwordP2 or AidAlphaSwordP3 or AidSuperBlasstyChargeP2 or AidSuperBlasstyChargeP3)
            {
                _hitsDone++;
                if (_hitsDone >= 8)
                {
                    _endSec = 0f;
                    _wormholeMode = false;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = 0; i < _chakrams.Length; i++)
                if (_chakrams[i].Active && now > _chakrams[i].EndSec) _chakrams[i].Active = false;
            if (_endSec > 0f && now > _endSec)
            {
                _endSec = 0f;
                _wormholeMode = false;
                _hitsDone = 0;
            }
            if (_pendingOrderCount > 0)
                FlushPendingOrders(in world);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_pendingOrderCount > 0)
                FlushPendingOrders(in world);

            for (var i = 0; i < _chakrams.Length; i++)
            {
                if (_chakrams[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Rect(_chakrams[i].OriginXZ, _chakrams[i].FacingRad,
                        _chakrams[i].Length, _chakrams[i].HalfWidth, now, _chakrams[i].EndSec,
                        id: AidEyeOfTheChakram + (uint)i, dangerWeight: 8f, actionId: AidEyeOfTheChakram));
                }
            }

            if (_endSec <= now)
                return;

            var selfSlot = world.PlayerSlot;
            var selfOrder = (uint)selfSlot < 8u ? _orderBySlot[selfSlot] : (byte)0;
            if (selfOrder == 0)
                return;

            var activePair = Math.Clamp(_hitsDone >> 1, 0, 3);
            var activeOddOrder = (byte)((activePair * 2) + 1);
            var activeEvenOrder = (byte)((activePair * 2) + 2);

            // Emit dynamic hazards around active odd cleave & even dash targets for non-active teammates.
            for (var s = 0; s < 8; s++)
            {
                if (_orderBySlot[s] != activeOddOrder && _orderBySlot[s] != activeEvenOrder)
                    continue;
                if (!world.TryGetPartyMember(s, out var target) || !target.IsAlive || target.EntityId == world.Player.EntityId)
                    continue;
                var outFacing = MechanicsMath.FacingBetween(ArenaCenterXZ, target.PosXZ);
                if (_orderBySlot[s] == activeOddOrder)
                {
                    sink.SubmitHazard(HazardSpec.Cone(target.PosXZ, outFacing, 16f, 45f * DegToRad,
                        now, MathF.Min(_endSec, now + 3.0f), HazardCertainty.AllyOwnedDynamic, target.EntityId,
                        AidAlphaSwordP2 + (uint)activePair, dangerWeight: 6f, actionId: AidAlphaSwordP2));
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, 6f,
                        now, MathF.Min(_endSec, now + 3.0f), HazardCertainty.AllyOwnedDynamic, target.EntityId,
                        AidSuperBlasstyChargeP2 + (uint)activePair, dangerWeight: 6f, actionId: AidSuperBlasstyChargeP2));
                }
            }

            var isOdd = (selfOrder & 1) == 1;
            var pairIdx = (selfOrder - 1) >> 1; // 0..3
            var isMyTurn = pairIdx == activePair;
            var strategy = Module.ActiveStrategy;

            if (_wormholeMode)
            {
                // P3 Wormhole dynamic stages: split odd vs even sides, step outer on own wave; yield when soaking Repentance.
                var whPrio = strategy.GetOption("p3.wormhole_priority", "cn_wild");
                var oddWest = !string.Equals(whPrio, "jp_game8", StringComparison.OrdinalIgnoreCase);
                var sideAng = (isOdd == oddWest) ? (-MathF.PI * 0.5f) : (MathF.PI * 0.5f);
                var radius = isMyTurn ? 17.5f : 11.5f;
                var spreadOff = isMyTurn ? (isOdd ? -0.25f : 0.25f) : ((pairIdx - 1.5f) * 0.18f);
                var whSpot = ArenaCenterXZ + (MechanicsMath.DirectionFromFacing(sideAng + spreadOff) * radius);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = whSpot,
                    RadiusYalms = 2.0f,
                    TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                    Weight = isMyTurn ? 6.5f : 3.0f,
                    StartSec = now,
                    EndSec = MathF.Min(_endSec, now + 3.5f),
                    IsMandatory = isMyTurn
                });
                return;
            }

            // P1.5 Limit Cut (1256 default): 1/2/5/6 vs 3/4/7/8 on opposite sides orthogonal to Chakram axis.
            var lcRule = strategy.GetOption("p2.limit_cut", "1256");
            var is1256 = !string.Equals(lcRule, "jp_clock", StringComparison.OrdinalIgnoreCase);
            var safeBaseAng = 0f;
            for (var i = 0; i < _chakrams.Length; i++)
            {
                if (_chakrams[i].Active)
                {
                    safeBaseAng = MechanicsMath.NormalizeSignedAngle(_chakrams[i].FacingRad + (MathF.PI * 0.5f));
                    break;
                }
            }

            var isGroupA = is1256 ? (selfOrder is 1 or 2 or 5 or 6) : (selfOrder <= 4);
            var groupAng = isGroupA ? safeBaseAng : MechanicsMath.NormalizeSignedAngle(safeBaseAng + MathF.PI);
            var cwSign = strategy.PreferClockwise ? 1f : -1f;
            var targetRadius = isMyTurn ? 17.5f : 11.0f;
            var angleOffset = isMyTurn
                ? (isOdd ? (0.32f * cwSign) : (-0.32f * cwSign))
                : ((isOdd ? 0.12f : -0.12f) * cwSign);
            var spot = ArenaCenterXZ + (MechanicsMath.DirectionFromFacing(groupAng + angleOffset) * targetRadius);

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = spot,
                RadiusYalms = 1.8f,
                TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                Weight = isMyTurn ? 7.5f : 4.0f,
                StartSec = now,
                EndSec = MathF.Min(_endSec, now + 3.5f),
                IsMandatory = isMyTurn
            });
        }
    }

    // =========================================================================
    // 2. P1 Living Liquid
    // =========================================================================
    private sealed class TeaP1LivingLiquidComponent : EncounterComponent
    {
        private struct ActiveCone
        {
            public bool Active;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Range;
            public float HalfAngle;
            public float EndSec;
            public uint ActionId;
        }

        private struct ActiveCircle
        {
            public bool Active;
            public Vector2 PosXZ;
            public float Radius;
            public float EndSec;
            public uint ActionId;
        }

        private readonly ActiveCone[] _cones = new ActiveCone[12];
        private readonly ActiveCircle[] _circles = new ActiveCircle[8];
        private bool _cascadeActive;
        private float _cascadeEndSec;
        private bool _handPainActive;
        private float _handPainEndSec;
        private bool _handPairActive;
        private float _handPairEndSec;
        private bool _splashActive;
        private float _splashEndSec;
        private bool _drainageActive;
        private ulong _drainageTargetId;
        private float _drainageEndSec;
        private PartyBitMask _throttleMask;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TeaP1LivingLiquidComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_cones, 0, _cones.Length);
            Array.Clear(_circles, 0, _circles.Length);
            _cascadeActive = false;
            _handPainActive = false;
            _handPairActive = false;
            _splashActive = false;
            _drainageActive = false;
            _throttleMask = PartyBitMask.Empty;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFluidSwing);
            sink.RegisterOwnedActionId(AidFluidStrike);
            sink.RegisterOwnedActionId(AidCascade);
            sink.RegisterOwnedActionId(AidHandOfPrayer);
            sink.RegisterOwnedActionId(AidHandOfParting);
            sink.RegisterOwnedActionId(AidHandOfPain);
            sink.RegisterOwnedActionId(AidProteanWaveLiquidVisBoss);
            sink.RegisterOwnedActionId(AidProteanWaveLiquidInvisBoss);
            sink.RegisterOwnedActionId(AidProteanWaveLiquidVisHelper);
            sink.RegisterOwnedActionId(AidProteanWaveLiquidInvisHelper);
            sink.RegisterOwnedActionId(AidProteanWaveTornadoVis);
            sink.RegisterOwnedActionId(AidProteanWaveTornadoInvis);
            sink.RegisterOwnedActionId(AidSluice);
            sink.RegisterOwnedActionId(AidSplash);
            sink.RegisterOwnedActionId(AidDrainageP1);
            sink.RegisterOwnedActionId(AidExhaust);
            sink.RegisterOwnedTetherId(TetherDrainage);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidThrottle && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _throttleMask = _throttleMask.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidThrottle && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _throttleMask = _throttleMask.Without(actor.PartySlot);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherDrainage)
            {
                _drainageActive = true;
                _drainageTargetId = tether.TargetEntityId;
                _drainageEndSec = nowSec + 5.0f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 3f;
            switch (cast.ActionId)
            {
                case AidCascade:
                    _cascadeActive = true;
                    _cascadeEndSec = nowSec + dur;
                    break;
                case AidHandOfPain:
                    _handPainActive = true;
                    _handPainEndSec = nowSec + dur;
                    break;
                case AidProteanWaveLiquidVisBoss:
                case AidProteanWaveLiquidVisHelper:
                case AidProteanWaveTornadoVis:
                    AddCone(caster.PosXZ, cast.RotationRad, 40f, 15f * DegToRad, nowSec + dur, cast.ActionId);
                    break;
                case AidSluice:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 5f, nowSec + dur, AidSluice);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidFluidSwing:
                    AddCone(caster.PosXZ, cast.RotationRad, 11.5f, 45f * DegToRad, nowSec + 1.2f, AidFluidSwing);
                    break;
                case AidFluidStrike:
                    AddCone(caster.PosXZ, cast.RotationRad, 11.6f, 45f * DegToRad, nowSec + 1.2f, AidFluidStrike);
                    break;
                case AidProteanWaveLiquidInvisBoss:
                case AidProteanWaveLiquidInvisHelper:
                case AidProteanWaveTornadoInvis:
                    AddCone(caster.PosXZ, cast.RotationRad, 40f, 15f * DegToRad, nowSec + 1.0f, cast.ActionId);
                    break;
                case AidHandOfPrayer:
                case AidHandOfParting:
                    _handPairActive = true;
                    _handPairEndSec = nowSec + 2.0f;
                    break;
                case AidSplash:
                    _splashActive = true;
                    _splashEndSec = nowSec + 2.0f;
                    break;
                case AidDrainageP1:
                    _drainageActive = false;
                    break;
                case AidExhaust:
                    AddCircle(caster.PosXZ, 8.8f, nowSec + 1.2f, AidExhaust);
                    break;
            }
        }

        private void AddCone(Vector2 origin, float facing, float range, float halfAngle, float endSec, uint aid)
        {
            for (var i = 0; i < _cones.Length; i++)
            {
                if (!_cones[i].Active)
                {
                    _cones[i] = new ActiveCone { Active = true, OriginXZ = origin, FacingRad = facing, Range = range, HalfAngle = halfAngle, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        private void AddCircle(Vector2 pos, float r, float endSec, uint aid)
        {
            for (var i = 0; i < _circles.Length; i++)
            {
                if (!_circles[i].Active)
                {
                    _circles[i] = new ActiveCircle { Active = true, PosXZ = pos, Radius = r, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = 0; i < _cones.Length; i++)
                if (_cones[i].Active && now > _cones[i].EndSec) _cones[i].Active = false;
            for (var i = 0; i < _circles.Length; i++)
                if (_circles[i].Active && now > _circles[i].EndSec) _circles[i].Active = false;
            if (_cascadeActive && now > _cascadeEndSec) _cascadeActive = false;
            if (_handPainActive && now > _handPainEndSec) _handPainActive = false;
            if (_handPairActive && now > _handPairEndSec) _handPairActive = false;
            if (_splashActive && now > _splashEndSec) _splashActive = false;
            if (_drainageActive && now > _drainageEndSec) _drainageActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _cones.Length; i++)
            {
                if (_cones[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Cone(_cones[i].OriginXZ, _cones[i].FacingRad,
                        _cones[i].Range, _cones[i].HalfAngle, now, _cones[i].EndSec,
                        id: _cones[i].ActionId + (uint)i, dangerWeight: 6f, actionId: _cones[i].ActionId));
                }
            }
            for (var i = 0; i < _circles.Length; i++)
            {
                if (_circles[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_circles[i].PosXZ, _circles[i].Radius,
                        now, _circles[i].EndSec, id: _circles[i].ActionId + (uint)i, dangerWeight: 6f, actionId: _circles[i].ActionId));
                }
            }
            if (_cascadeActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidCascade,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _cascadeEndSec,
                    Severity = 4,
                    HintCode = "tea_cascade"
                });
            }
            if (_handPainActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidHandOfPain,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _handPainEndSec,
                    Severity = 4,
                    HintCode = "tea_hand_of_pain"
                });
            }
            if (_handPairActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidHandOfPrayer,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _handPairEndSec,
                    Severity = 3,
                    HintCode = "tea_hand_prayer_parting"
                });
            }
            if (_splashActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidSplash,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _splashEndSec,
                    Severity = 4,
                    HintCode = "tea_splash"
                });
            }
            if (_drainageActive && world.TryFindActor(_drainageTargetId, out var dt))
            {
                sink.SubmitHazard(HazardSpec.Circle(dt.PosXZ, 6f, now, _drainageEndSec,
                    certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: dt.EntityId,
                    id: AidDrainageP1, dangerWeight: 5f, actionId: AidDrainageP1));
            }
            if (_throttleMask.Bits != 0UL)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Cleanse,
                    ActionOrStatusId = SidThrottle,
                    TargetPartyMask = _throttleMask,
                    TriggerAtSec = now + 2.0f,
                    Severity = 4,
                    HintCode = "tea_throttle"
                });
            }

            // Jagd Dolls below 25% HP must not be killed early (feed to boss)
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidJagdDoll && a.MaxHp > 0 && ((float)a.CurrentHp / a.MaxHp) < 0.25f)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = 0,
                        ReasonCode = "tea_jagd_doll_low_hp"
                    });
                }
            }
        }
    }

    // =========================================================================
    // 3. P2 Intermission & BJ+CC (PropellerWind LoS, Photon, Missiles, SuperJump, Flarethrower)
    // =========================================================================
    private sealed class TeaP2BjCcComponent : EncounterComponent
    {
        private struct ActiveCircle
        {
            public bool Active;
            public Vector2 PosXZ;
            public float Radius;
            public float EndSec;
            public uint ActionId;
        }

        private readonly ActiveCircle[] _circles = new ActiveCircle[12];
        private bool _jKickActive;
        private float _jKickEndSec;
        private bool _whirlwindActive;
        private float _whirlwindEndSec;
        private bool _photonActive;
        private float _photonEndSec;
        private bool _spinCrusherActive;
        private Vector2 _spinCrusherOriginXZ;
        private float _spinCrusherFacingRad;
        private float _spinCrusherEndSec;
        private bool _flareActive;
        private Vector2 _flareOriginXZ;
        private float _flareFacingRad;
        private float _flareEndSec;
        private bool _propellerActive;
        private Vector2 _propellerOriginXZ;
        private float _propellerEndSec;
        private bool _hasIceBlockFallback;
        private Vector2 _iceBlockFallbackXZ;
        private bool _rocketPunchActive;
        private float _rocketPunchEndSec;
        private bool _superJumpActive;
        private float _superJumpEndSec;
        private bool _apocRayActive;
        private Vector2 _apocRayOriginXZ;
        private float _apocRayFacingRad;
        private float _apocRayEndSec;
        private readonly ulong[] _enumTargetIds = new ulong[2];
        private int _enumTargetCount;
        private float _enumEndSec;
        private ulong _iceTargetId;
        private float _iceIconEndSec;
        private float _mineShrapnelEndSec;
        private bool _opticalSightActive;
        private float _opticalSightEndSec;
        private bool _missileCmdActive;
        private float _missileCmdEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TeaP2BjCcComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_circles, 0, _circles.Length);
            _jKickActive = false;
            _whirlwindActive = false;
            _photonActive = false;
            _spinCrusherActive = false;
            _flareActive = false;
            _propellerActive = false;
            _hasIceBlockFallback = false;
            _rocketPunchActive = false;
            _superJumpActive = false;
            _apocRayActive = false;
            _enumTargetCount = 0;
            _enumEndSec = 0f;
            _iceTargetId = 0UL;
            _iceIconEndSec = 0f;
            _mineShrapnelEndSec = 0f;
            _opticalSightActive = false;
            _missileCmdActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHawkBlasterIntermission);
            sink.RegisterOwnedActionId(AidHawkBlasterP2);
            sink.RegisterOwnedActionId(AidJKick);
            sink.RegisterOwnedActionId(AidWhirlwind);
            sink.RegisterOwnedActionId(AidOpticalSight);
            sink.RegisterOwnedActionId(AidPhoton);
            sink.RegisterOwnedActionId(AidPhotonAoe);
            sink.RegisterOwnedActionId(AidSpinCrusher);
            sink.RegisterOwnedActionId(AidMissileCommand);
            sink.RegisterOwnedActionId(AidEarthMissileBaited);
            sink.RegisterOwnedActionId(AidEarthMissileIce);
            sink.RegisterOwnedActionId(AidEnumeration);
            sink.RegisterOwnedActionId(AidHiddenMinefield);
            sink.RegisterOwnedActionId(AidHiddenMine);
            sink.RegisterOwnedActionId(AidHiddenMineShrapnel);
            sink.RegisterOwnedActionId(AidFlarethrowerP2);
            sink.RegisterOwnedActionId(AidFlarethrowerP2Aoe);
            sink.RegisterOwnedActionId(AidPropellerWind);
            sink.RegisterOwnedActionId(AidDoubleRocketPunch);
            sink.RegisterOwnedActionId(AidSuperJump);
            sink.RegisterOwnedActionId(AidSuperJumpAoe);
            sink.RegisterOwnedActionId(AidApocalypticRay);
            sink.RegisterOwnedActionId(AidApocalypticRayAoe);
            sink.RegisterOwnedHeadmarkerId(IconEnumeration);
            sink.RegisterOwnedHeadmarkerId(IconEarthMissileIce);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 3f;
            switch (cast.ActionId)
            {
                case AidHawkBlasterP2:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 10f, nowSec + dur, AidHawkBlasterP2);
                    break;
                case AidWhirlwind:
                    _whirlwindActive = true;
                    _whirlwindEndSec = nowSec + dur;
                    break;
                case AidOpticalSight:
                    _opticalSightActive = true;
                    _opticalSightEndSec = nowSec + dur;
                    break;
                case AidPhoton:
                    _photonActive = true;
                    _photonEndSec = nowSec + dur;
                    break;
                case AidSpinCrusher:
                    _spinCrusherActive = true;
                    _spinCrusherOriginXZ = caster.PosXZ;
                    _spinCrusherFacingRad = cast.RotationRad;
                    _spinCrusherEndSec = nowSec + dur;
                    break;
                case AidMissileCommand:
                    _missileCmdActive = true;
                    _missileCmdEndSec = nowSec + dur;
                    break;
                case AidEarthMissileBaited:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 5f, nowSec + dur, AidEarthMissileBaited);
                    break;
                case AidHiddenMinefield:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 5f, nowSec + dur, AidHiddenMinefield);
                    break;
                case AidFlarethrowerP2:
                    _flareActive = true;
                    _flareOriginXZ = caster.PosXZ;
                    _flareFacingRad = cast.RotationRad;
                    _flareEndSec = nowSec + dur;
                    break;
                case AidPropellerWind:
                    _propellerActive = true;
                    _propellerOriginXZ = caster.PosXZ;
                    _propellerEndSec = nowSec + dur;
                    break;
                case AidDoubleRocketPunch:
                    _rocketPunchActive = true;
                    _rocketPunchEndSec = nowSec + dur;
                    break;
                case AidSuperJump:
                    _superJumpActive = true;
                    _superJumpEndSec = nowSec + dur;
                    break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidCompressedWater
                && !_hasIceBlockFallback
                && Vector2.DistanceSquared(actor.PosXZ, ArenaCenterXZ) <= 400f)
            {
                _hasIceBlockFallback = true;
                _iceBlockFallbackXZ = actor.PosXZ;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolvedTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (iconId == IconEnumeration)
            {
                if (resolvedTargetId != 0UL && _enumTargetCount < _enumTargetIds.Length)
                {
                    var exists = false;
                    for (var i = 0; i < _enumTargetCount; i++)
                        if (_enumTargetIds[i] == resolvedTargetId) exists = true;
                    if (!exists) _enumTargetIds[_enumTargetCount++] = resolvedTargetId;
                }
                _enumEndSec = nowSec + 5.0f;
            }
            else if (iconId == IconEarthMissileIce)
            {
                _iceTargetId = resolvedTargetId;
                _iceIconEndSec = nowSec + 5.0f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidHawkBlasterIntermission:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 10f, nowSec + 1.2f, AidHawkBlasterIntermission);
                    break;
                case AidJKick:
                    _jKickActive = true;
                    _jKickEndSec = nowSec + 2.0f;
                    break;
                case AidPhotonAoe:
                    _photonActive = false;
                    break;
                case AidFlarethrowerP2Aoe:
                    _flareActive = false;
                    break;
                case AidPropellerWind:
                    _propellerActive = false;
                    break;
                case AidCrashingWave:
                    if (!_hasIceBlockFallback)
                    {
                        var wavePos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        if (Vector2.DistanceSquared(wavePos, ArenaCenterXZ) <= 400f)
                        {
                            _hasIceBlockFallback = true;
                            _iceBlockFallbackXZ = wavePos;
                        }
                    }
                    break;
                case AidEarthMissileIce:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 6f, nowSec + 1.2f, AidEarthMissileIce);
                    _iceTargetId = 0UL;
                    break;
                case AidEnumeration:
                    _enumTargetCount = 0;
                    _enumEndSec = 0f;
                    break;
                case AidHiddenMine:
                    AddCircle(caster.PosXZ, 8f, nowSec + 1.2f, AidHiddenMine);
                    break;
                case AidHiddenMineShrapnel:
                    _mineShrapnelEndSec = nowSec + 1.5f;
                    break;
                case AidSuperJumpAoe:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 10f, nowSec + 1.5f, AidSuperJumpAoe);
                    _superJumpActive = false;
                    break;
                case AidApocalypticRay:
                case AidApocalypticRayAoe:
                    _apocRayActive = true;
                    _apocRayOriginXZ = caster.PosXZ;
                    _apocRayFacingRad = cast.RotationRad;
                    _apocRayEndSec = nowSec + 1.2f;
                    break;
            }
        }

        private void AddCircle(Vector2 pos, float r, float endSec, uint aid)
        {
            for (var i = 0; i < _circles.Length; i++)
            {
                if (!_circles[i].Active)
                {
                    _circles[i] = new ActiveCircle { Active = true, PosXZ = pos, Radius = r, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = 0; i < _circles.Length; i++)
                if (_circles[i].Active && now > _circles[i].EndSec) _circles[i].Active = false;
            if (_jKickActive && now > _jKickEndSec) _jKickActive = false;
            if (_whirlwindActive && now > _whirlwindEndSec) _whirlwindActive = false;
            if (_photonActive && now > _photonEndSec) _photonActive = false;
            if (_spinCrusherActive && now > _spinCrusherEndSec) _spinCrusherActive = false;
            if (_flareActive && now > _flareEndSec) _flareActive = false;
            if (_propellerActive && now > _propellerEndSec) _propellerActive = false;
            if (_rocketPunchActive && now > _rocketPunchEndSec) _rocketPunchActive = false;
            if (_superJumpActive && now > _superJumpEndSec) _superJumpActive = false;
            if (_apocRayActive && now > _apocRayEndSec) _apocRayActive = false;
            if (_opticalSightActive && now > _opticalSightEndSec) _opticalSightActive = false;
            if (_missileCmdActive && now > _missileCmdEndSec) _missileCmdActive = false;
            if (_enumTargetCount > 0 && now > _enumEndSec) _enumTargetCount = 0;
            if (_iceTargetId != 0UL && now > _iceIconEndSec) _iceTargetId = 0UL;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _circles.Length; i++)
            {
                if (_circles[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_circles[i].PosXZ, _circles[i].Radius,
                        now, _circles[i].EndSec, id: _circles[i].ActionId + (uint)i, dangerWeight: 6f, actionId: _circles[i].ActionId));
                }
            }
            if (_spinCrusherActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_spinCrusherOriginXZ, _spinCrusherFacingRad, 10f, 45f * DegToRad,
                    now, _spinCrusherEndSec, id: AidSpinCrusher, dangerWeight: 6f, actionId: AidSpinCrusher));
            }
            if (_flareActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_flareOriginXZ, _flareFacingRad, 100f, 45f * DegToRad,
                    now, _flareEndSec, id: AidFlarethrowerP2Aoe, dangerWeight: 7f, actionId: AidFlarethrowerP2Aoe));
            }
            if (_apocRayActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_apocRayOriginXZ, _apocRayFacingRad, 30.4f, 45f * DegToRad,
                    now, _apocRayEndSec, id: AidApocalypticRayAoe, dangerWeight: 7f, actionId: AidApocalypticRayAoe));
            }
            if (_propellerActive)
            {
                var blockers = default(LineOfSightBlockerBuffer16);
                byte blockerCount = 0;
                for (var i = 0; i < world.Actors.Length && blockerCount < LineOfSightShelterSpec.MaxBlockers; i++)
                {
                    if (world.Actors[i].DataId == OidGelidGaol)
                    {
                        blockers[blockerCount++] = new LineOfSightBlocker(world.Actors[i].PosXZ, 2.88f);
                    }
                }
                if (blockerCount == 0 && _hasIceBlockFallback)
                {
                    blockers[blockerCount++] = new LineOfSightBlocker(_iceBlockFallbackXZ, 2.88f);
                }
                var propellerEnd = MathF.Max(now + 0.1f, _propellerEndSec);
                sink.SubmitLineOfSightShelter(new LineOfSightShelterSpec
                {
                    Id = AidPropellerWind,
                    Mode = LineOfSightMode.Radial,
                    OriginXZ = _propellerOriginXZ,
                    MaxRangeYalms = 50f,
                    StartSec = MathF.Max(now, propellerEnd - 4.5f),
                    EndSec = propellerEnd,
                    SafeInsideHitbox = false,
                    BlockersImpassable = true,
                    DangerWeight = 8f,
                    TargetPartyMask = PartyBitMask.All8,
                    Blockers = blockers,
                    BlockerCount = blockerCount
                });
            }
            if (_jKickActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidJKick,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _jKickEndSec,
                    Severity = 4,
                    HintCode = "tea_j_kick"
                });
            }
            if (_whirlwindActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidWhirlwind,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _whirlwindEndSec,
                    Severity = 4,
                    HintCode = "tea_whirlwind"
                });
            }
            if (_photonActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.HealCheck,
                    ActionOrStatusId = AidPhotonAoe,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _photonEndSec,
                    Severity = 5,
                    HintCode = "tea_photon"
                });
            }
            if (_rocketPunchActive)
            {
                // Double Rocket Punch: 2-tank shared tankbuster (non-tanks stay out of 4y tank radius).
                var tankMask = PartyBitMask.Empty;
                var otherTankId = 0UL;
                var otherTankPos = Vector2.Zero;
                for (var s = 0; s < 8; s++)
                {
                    if (!world.TryGetPartyMember(s, out var pm) || !pm.IsAlive || pm.Role != JobRole.Tank)
                        continue;
                    tankMask = tankMask.With(s);
                    if (pm.EntityId != world.Player.EntityId)
                    {
                        otherTankId = pm.EntityId;
                        otherTankPos = pm.PosXZ;
                    }
                }
                if (world.Player.Role == JobRole.Tank && otherTankId != 0UL)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = otherTankPos,
                        RadiusYalms = 3.0f,
                        TargetEntityId = otherTankId,
                        TargetPartyMask = tankMask,
                        Weight = 5.0f,
                        StartSec = now,
                        EndSec = _rocketPunchEndSec,
                        IsMandatory = true
                    });
                }
                else if (world.Player.Role != JobRole.Tank && otherTankId != 0UL)
                {
                    for (var s = 0; s < 8; s++)
                    {
                        if (!tankMask.Has(s) || !world.TryGetPartyMember(s, out var t))
                            continue;
                        sink.SubmitHazard(HazardSpec.Circle(t.PosXZ, 4.5f, now, _rocketPunchEndSec, HazardCertainty.AllyOwnedDynamic, t.EntityId, AidDoubleRocketPunch + (uint)s, dangerWeight: 5f, actionId: AidDoubleRocketPunch));
                    }
                }

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidDoubleRocketPunch,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _rocketPunchEndSec,
                    Severity = 4,
                    HintCode = "tea_double_rocket_punch"
                });
            }
            if (_superJumpActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidSuperJump,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _superJumpEndSec,
                    Severity = 4,
                    HintCode = "tea_super_jump"
                });
            }
            var enumEndSec = _enumEndSec;
            if (enumEndSec > now)
            {
                // P2 Enumeration: 2 x 3-man stacks (2 additional soakers per marked carrier, MinSoakers=2, MaxSoakers=2).
                Span<ulong> carrierIds = stackalloc ulong[2];
                Span<Vector2> carrierPos = stackalloc Vector2[2];
                Span<PartyPosition> carrierPartyPos = stackalloc PartyPosition[2];
                var carrierCount = 0;
                var selfCarrierIdx = -1;
                var carrierMask = PartyBitMask.Empty;
                for (var i = 0; i < _enumTargetCount && carrierCount < 2; i++)
                {
                    if (!world.TryFindActor(_enumTargetIds[i], out var c) || !c.IsAlive)
                        continue;
                    if (c.EntityId == world.Player.EntityId)
                        selfCarrierIdx = carrierCount;
                    carrierIds[carrierCount] = c.EntityId;
                    carrierPos[carrierCount] = c.PosXZ;
                    carrierPartyPos[carrierCount] = c.PartyPosition;
                    if (world.TryFindPartySlot(c.EntityId, out var cs) && (uint)cs < 8u)
                        carrierMask = carrierMask.With(cs);
                    carrierCount++;
                }

                if (carrierCount > 0)
                {
                    var nonCarrierMask = PartyBitMask.All8 & ~carrierMask;
                    if (selfCarrierIdx >= 0)
                    {
                        Span<Vector2> otherCenters = stackalloc Vector2[1];
                        var otherCount = 0;
                        for (var v = 0; v < carrierCount; v++)
                        {
                            if (v == selfCarrierIdx)
                                continue;
                            otherCenters[otherCount++] = carrierPos[v];
                            sink.SubmitHazard(HazardSpec.Circle(carrierPos[v], 5.5f, MathF.Max(now, enumEndSec - 0.35f), enumEndSec, HazardCertainty.DeterministicStatic, carrierIds[v], AidEnumeration + (uint)v, dangerWeight: 6f, actionId: AidEnumeration));
                        }
                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 5f, carrierMask, carrierIds[..carrierCount],
                                out var gatherCenter, out var gatherRadius,
                                avoidOtherStackCenters: otherCenters[..otherCount]))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = carrierMask,
                                Weight = 5.5f,
                                StartSec = now,
                                EndSec = enumEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                    else
                    {
                        var enumSlots = default(SlotCandidateBuffer8);
                        var selfPosBit = world.Player.PartyPosition != PartyPosition.None ? world.Player.PartyPosition.ToMask() : PartyPositionMask.None;
                        var myCarrierIdx = -1;
                        var hasGrouping = false;
                        for (var v = 0; v < carrierCount; v++)
                        {
                            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.Auto, carrierPartyPos[..carrierCount], v, out var gm);
                            if (resolved)
                            {
                                hasGrouping = true;
                                if (selfPosBit != PartyPositionMask.None && (gm & selfPosBit) != PartyPositionMask.None)
                                    myCarrierIdx = v;
                            }
                            enumSlots[v] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)v,
                                AnchorXZ = carrierPos[v],
                                CoreRadiusYalms = 3.5f,
                                AllowedPositions = resolved ? gm : PartyPositionMask.All,
                                ForbiddenPartyMask = carrierMask,
                                IsVitalSlot = true,
                                MinSoakers = 2,
                                MaxSoakers = 2
                            };
                        }
                        if (hasGrouping && myCarrierIdx >= 0)
                        {
                            for (var v = 0; v < carrierCount; v++)
                            {
                                if (v == myCarrierIdx)
                                    continue;
                                sink.SubmitHazard(HazardSpec.Circle(carrierPos[v], 5.5f, MathF.Max(now, enumEndSec - 0.35f), enumEndSec, HazardCertainty.DeterministicStatic, carrierIds[v], AidEnumeration + (uint)v, dangerWeight: 6f, actionId: AidEnumeration));
                            }
                        }
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidEnumeration,
                            StageIndex = 1,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)carrierCount,
                            Slots = enumSlots,
                            ResolveAtSec = enumEndSec,
                            AllowedPartyMask = nonCarrierMask
                        });
                    }
                }

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = _enumTargetCount > 0 ? _enumTargetIds[0] : 0UL,
                    ActionOrStatusId = AidEnumeration,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = enumEndSec,
                    Severity = 4,
                    HintCode = "tea_enumeration"
                });
            }
            if (_iceIconEndSec > now)
            {
                if (_iceTargetId != 0UL && _iceTargetId != world.Player.EntityId && world.TryFindActor(_iceTargetId, out var iceTgt))
                    sink.SubmitHazard(HazardSpec.Circle(iceTgt.PosXZ, 6f, now, _iceIconEndSec, HazardCertainty.AllyOwnedDynamic, iceTgt.EntityId, AidEarthMissileIce, dangerWeight: 5f, actionId: AidEarthMissileIce));
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = _iceTargetId,
                    ActionOrStatusId = AidEarthMissileIce,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _iceIconEndSec,
                    Severity = 4,
                    HintCode = "tea_earth_missile_ice"
                });
            }
            if (_mineShrapnelEndSec > now)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidHiddenMineShrapnel,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _mineShrapnelEndSec,
                    Severity = 5,
                    HintCode = "tea_hidden_mine_fail"
                });
            }
            if (_opticalSightActive || _missileCmdActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = _missileCmdActive ? AidMissileCommand : AidOpticalSight,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _missileCmdActive ? _missileCmdEndSec : _opticalSightEndSec,
                    Severity = 3,
                    HintCode = "tea_p2_mechanic"
                });
            }
        }
    }

    // =========================================================================
    // 4. P2 Nisi & Compressed Water/Lightning
    // =========================================================================
    private sealed class TeaP2NisiComponent : EncounterComponent
    {
        private PartyBitMask _waterMask;
        private PartyBitMask _lightningMask;
        private PartyBitMask _nisiMask;
        private PartyBitMask _judgmentMask;
        private readonly byte[] _nisiColor = new byte[8]; // 1=Alpha, 2=Beta, 3=Gamma, 4=Delta
        private readonly byte[] _judgmentColor = new byte[8];
        private PartyBitMask _invulnMask;
        private PartyBitMask _physVulnMask;
        private float _waterEndSec;
        private float _lightningEndSec;
        private float _linkUpEndSec;
        private float _crashingEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TeaP2NisiComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _waterMask = PartyBitMask.Empty;
            _lightningMask = PartyBitMask.Empty;
            _nisiMask = PartyBitMask.Empty;
            _judgmentMask = PartyBitMask.Empty;
            Array.Clear(_nisiColor, 0, _nisiColor.Length);
            Array.Clear(_judgmentColor, 0, _judgmentColor.Length);
            _invulnMask = PartyBitMask.Empty;
            _physVulnMask = PartyBitMask.Empty;
            _waterEndSec = 0f;
            _lightningEndSec = 0f;
            _linkUpEndSec = 0f;
            _crashingEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidJudgmentNisi);
            sink.RegisterOwnedActionId(AidLinkUp);
            sink.RegisterOwnedActionId(AidCrashingWave);
            sink.RegisterOwnedActionId(AidCrashingThunder);
            sink.RegisterOwnedActionId(AidGavel);
            sink.RegisterOwnedHeadmarkerId(IconCompressedWater);
            sink.RegisterOwnedHeadmarkerId(IconCompressedLightning);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidInvincibility)
            {
                if (actor.PartySlot >= 0 && actor.PartySlot < 8)
                    _invulnMask = _invulnMask.With(actor.PartySlot);
                return;
            }
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            var slot = actor.PartySlot;
            switch (status.StatusId)
            {
                case SidCompressedWater:
                    _waterMask = _waterMask.With(slot);
                    _waterEndSec = nowSec + MathF.Max(1.0f, status.RemainingSec);
                    break;
                case SidCompressedLightning:
                    _lightningMask = _lightningMask.With(slot);
                    _lightningEndSec = nowSec + MathF.Max(1.0f, status.RemainingSec);
                    break;
                case SidFinalDecreeNisiAlpha: _nisiMask = _nisiMask.With(slot); _nisiColor[slot] = 1; break;
                case SidFinalDecreeNisiBeta: _nisiMask = _nisiMask.With(slot); _nisiColor[slot] = 2; break;
                case SidFinalDecreeNisiGamma: _nisiMask = _nisiMask.With(slot); _nisiColor[slot] = 3; break;
                case SidFinalDecreeNisiDelta: _nisiMask = _nisiMask.With(slot); _nisiColor[slot] = 4; break;
                case SidFinalJudgmentNisiAlpha: _judgmentMask = _judgmentMask.With(slot); _judgmentColor[slot] = 1; break;
                case SidFinalJudgmentNisiBeta: _judgmentMask = _judgmentMask.With(slot); _judgmentColor[slot] = 2; break;
                case SidFinalJudgmentNisiGamma: _judgmentMask = _judgmentMask.With(slot); _judgmentColor[slot] = 3; break;
                case SidFinalJudgmentNisiDelta: _judgmentMask = _judgmentMask.With(slot); _judgmentColor[slot] = 4; break;
                case SidPhysicalVulnerabilityUp:
                    _physVulnMask = _physVulnMask.With(slot);
                    break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            var slot = actor.PartySlot;
            switch (status.StatusId)
            {
                case SidCompressedWater: _waterMask = _waterMask.Without(slot); break;
                case SidCompressedLightning: _lightningMask = _lightningMask.Without(slot); break;
                case SidFinalDecreeNisiAlpha:
                case SidFinalDecreeNisiBeta:
                case SidFinalDecreeNisiGamma:
                case SidFinalDecreeNisiDelta:
                    _nisiMask = _nisiMask.Without(slot);
                    _nisiColor[slot] = 0;
                    break;
                case SidInvincibility: _invulnMask = _invulnMask.Without(slot); break;
                case SidPhysicalVulnerabilityUp: _physVulnMask = _physVulnMask.Without(slot); break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidLinkUp)
                _linkUpEndSec = nowSec + (cast.DurationSec > 0f ? cast.DurationSec : 3f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidCrashingWave or AidCrashingThunder)
                _crashingEndSec = nowSec + 1.5f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            var selfSlot = world.PlayerSlot;

            // Compressed Water (3-5 man stack) & Compressed Lightning (2-man stack) during final 6s resolve window.
            var waterResolving = _waterMask.Bits != 0UL && _waterEndSec > now && (_waterEndSec - now) <= 6.5f;
            var lightResolving = _lightningMask.Bits != 0UL && _lightningEndSec > now && (_lightningEndSec - now) <= 6.5f;
            if (waterResolving || lightResolving)
            {
                var waterCarrierId = 0UL;
                var waterPos = Vector2.Zero;
                var lightCarrierId = 0UL;
                var lightPos = Vector2.Zero;
                for (var s = 0; s < 8; s++)
                {
                    if (waterResolving && waterCarrierId == 0UL && _waterMask.Has(s) && world.TryGetPartyMember(s, out var wm) && wm.IsAlive)
                    {
                        waterCarrierId = wm.EntityId;
                        waterPos = wm.PosXZ;
                    }
                    if (lightResolving && lightCarrierId == 0UL && _lightningMask.Has(s) && world.TryGetPartyMember(s, out var lm) && lm.IsAlive)
                    {
                        lightCarrierId = lm.EntityId;
                        lightPos = lm.PosXZ;
                    }
                }

                var selfIsWater = (uint)selfSlot < 8u && _waterMask.Has(selfSlot);
                var selfIsLight = (uint)selfSlot < 8u && _lightningMask.Has(selfSlot);

                if (selfIsWater && lightCarrierId != 0UL)
                    sink.SubmitHazard(HazardSpec.Circle(lightPos, 5.5f, now, _lightningEndSec, HazardCertainty.AllyOwnedDynamic, lightCarrierId, AidCrashingThunder, dangerWeight: 6f, actionId: AidCrashingThunder));
                if (selfIsLight && waterCarrierId != 0UL)
                    sink.SubmitHazard(HazardSpec.Circle(waterPos, 6.0f, now, _waterEndSec, HazardCertainty.AllyOwnedDynamic, waterCarrierId, AidCrashingWave, dangerWeight: 6f, actionId: AidCrashingWave));

                if (!selfIsWater && !selfIsLight && (waterCarrierId != 0UL || lightCarrierId != 0UL))
                {
                    var stackSlots = default(SlotCandidateBuffer8);
                    byte slotCount = 0;
                    if (lightCarrierId != 0UL)
                    {
                        stackSlots[slotCount++] = new SlotCandidateSpec
                        {
                            SlotIndex = 0,
                            AnchorXZ = lightPos,
                            CoreRadiusYalms = 3.5f,
                            AllowedPositions = PartyPositionMask.All,
                            ForbiddenPartyMask = _waterMask | _lightningMask | _physVulnMask,
                            IsVitalSlot = true,
                            MinSoakers = 1,
                            MaxSoakers = 1
                        };
                    }
                    if (waterCarrierId != 0UL)
                    {
                        stackSlots[slotCount++] = new SlotCandidateSpec
                        {
                            SlotIndex = slotCount == 1 ? (byte)0 : (byte)1,
                            AnchorXZ = waterPos,
                            CoreRadiusYalms = 4.0f,
                            AllowedPositions = PartyPositionMask.All,
                            ForbiddenPartyMask = _waterMask | _lightningMask,
                            IsVitalSlot = true,
                            MinSoakers = 2,
                            MaxSoakers = 5
                        };
                    }
                    if (slotCount > 0)
                    {
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidCrashingWave,
                            StageIndex = 2,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = slotCount,
                            Slots = stackSlots,
                            ResolveAtSec = waterResolving ? _waterEndSec : _lightningEndSec,
                            AllowedPartyMask = PartyBitMask.All8 & ~_waterMask & ~_lightningMask
                        });
                    }
                }
            }

            if (_waterMask.Bits != 0UL)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidCrashingWave,
                    TargetPartyMask = _waterMask,
                    TriggerAtSec = _waterEndSec > now ? _waterEndSec : now + 2.0f,
                    Severity = 4,
                    HintCode = "tea_compressed_water"
                });
            }
            if (_lightningMask.Bits != 0UL)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidCrashingThunder,
                    TargetPartyMask = _lightningMask,
                    TriggerAtSec = _lightningEndSec > now ? _lightningEndSec : now + 2.0f,
                    Severity = 4,
                    HintCode = "tea_compressed_lightning"
                });
            }

            // Nisi color-collision avoidance & Final Judgment Gavel color matching.
            if (_nisiMask.Bits != 0UL && (uint)selfSlot < 8u)
            {
                var myColor = _nisiColor[selfSlot];
                var wantedColor = _judgmentColor[selfSlot];
                var bestMatchId = 0UL;
                var bestMatchPos = Vector2.Zero;
                var bestMatchDistSq = float.MaxValue;
                for (var s = 0; s < 8; s++)
                {
                    if (s == selfSlot || _nisiColor[s] == 0 || !world.TryGetPartyMember(s, out var pm) || !pm.IsAlive)
                        continue;
                    if (myColor != 0 && _nisiColor[s] != myColor)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 2.2f, now, now + 1.5f, HazardCertainty.AllyOwnedDynamic, pm.EntityId, SidFinalDecreeNisiAlpha + (uint)s, dangerWeight: 5f, actionId: AidJudgmentNisi));
                    }
                    else if (myColor == 0 && wantedColor != 0 && _nisiColor[s] == wantedColor)
                    {
                        var dSq = Vector2.DistanceSquared(world.Player.PosXZ, pm.PosXZ);
                        if (dSq < bestMatchDistSq)
                        {
                            bestMatchDistSq = dSq;
                            bestMatchId = pm.EntityId;
                            bestMatchPos = pm.PosXZ;
                        }
                    }
                }
                if (bestMatchId != 0UL)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = bestMatchPos,
                        RadiusYalms = 2.0f,
                        TargetEntityId = bestMatchId,
                        TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                        Weight = 3.0f,
                        StartSec = now,
                        EndSec = now + 2.5f,
                        IsMandatory = false
                    });
                }
            }

            if (_nisiMask.Bits != 0UL && _judgmentMask.Bits != 0UL)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = SidFinalJudgmentNisiAlpha,
                    TargetPartyMask = _nisiMask,
                    TriggerAtSec = now + 3.0f,
                    Severity = 4,
                    HintCode = "tea_nisi_pass"
                });
            }
            if (_linkUpEndSec > now || _crashingEndSec > now)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidLinkUp,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _linkUpEndSec > now ? _linkUpEndSec : _crashingEndSec,
                    Severity = 3,
                    HintCode = "tea_p2_link_up"
                });
            }
        }
    }

    // =========================================================================
    // 5. P3 Temporal Stasis (HouseArrest, RestrainingOrder, AggravatedAssault, SharedSentence)
    // =========================================================================
    private sealed class TeaP3TemporalStasisComponent : EncounterComponent
    {
        private PartyBitMask _aggravatedMask;
        private PartyBitMask _sharedMask;
        private PartyBitMask _closeMask;
        private PartyBitMask _farMask;
        private float _stasisDebuffEndSec;
        private bool _frozen;
        private ulong _closePartnerA;
        private ulong _closePartnerB;
        private ulong _farPartnerA;
        private ulong _farPartnerB;
        private bool _chasteningActive;
        private float _chasteningEndSec;
        private bool _divineSpearActive;
        private Vector2 _divineSpearOriginXZ;
        private float _divineSpearFacingRad;
        private float _divineSpearEndSec;
        private bool _alphaP3Active;
        private Vector2 _alphaP3OriginXZ;
        private float _alphaP3FacingRad;
        private float _alphaP3EndSec;
        private bool _flareP3Active;
        private Vector2 _flareP3OriginXZ;
        private float _flareP3FacingRad;
        private float _flareP3EndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TeaP3TemporalStasisComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _aggravatedMask = PartyBitMask.Empty;
            _sharedMask = PartyBitMask.Empty;
            _closeMask = PartyBitMask.Empty;
            _farMask = PartyBitMask.Empty;
            _stasisDebuffEndSec = 0f;
            _frozen = false;
            _closePartnerA = 0UL;
            _closePartnerB = 0UL;
            _farPartnerA = 0UL;
            _farPartnerB = 0UL;
            _chasteningActive = false;
            _divineSpearActive = false;
            _alphaP3Active = false;
            _flareP3Active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTemporalStasis);
            sink.RegisterOwnedActionId(AidAlphaSwordP3);
            sink.RegisterOwnedActionId(AidFlarethrowerP3);
            sink.RegisterOwnedActionId(AidChasteningHeat);
            sink.RegisterOwnedActionId(AidDivineSpear);
            sink.RegisterOwnedTetherId(TetherHouseArrest);
            sink.RegisterOwnedTetherId(TetherRestrainingOrder);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            var slot = actor.PartySlot;
            switch (status.StatusId)
            {
                case SidTemporalDisplacement: _frozen = true; break;
                case SidAggravatedAssault:
                    _aggravatedMask = _aggravatedMask.With(slot);
                    _stasisDebuffEndSec = nowSec + MathF.Max(2.0f, status.RemainingSec);
                    break;
                case SidSharedSentence:
                    _sharedMask = _sharedMask.With(slot);
                    _stasisDebuffEndSec = nowSec + MathF.Max(2.0f, status.RemainingSec);
                    break;
                case SidHouseArrest: _closeMask = _closeMask.With(slot); break;
                case SidRestrainingOrder: _farMask = _farMask.With(slot); break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            var slot = actor.PartySlot;
            switch (status.StatusId)
            {
                case SidTemporalDisplacement: _frozen = false; break;
                case SidAggravatedAssault: _aggravatedMask = _aggravatedMask.Without(slot); break;
                case SidSharedSentence: _sharedMask = _sharedMask.Without(slot); break;
                case SidHouseArrest: _closeMask = _closeMask.Without(slot); _closePartnerA = 0UL; _closePartnerB = 0UL; break;
                case SidRestrainingOrder: _farMask = _farMask.Without(slot); _farPartnerA = 0UL; _farPartnerB = 0UL; break;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherHouseArrest)
            {
                _closePartnerA = source.EntityId;
                _closePartnerB = tether.TargetEntityId;
            }
            else if (tether.TetherId == TetherRestrainingOrder)
            {
                _farPartnerA = source.EntityId;
                _farPartnerB = tether.TargetEntityId;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidChasteningHeat)
            {
                _chasteningActive = true;
                _chasteningEndSec = nowSec + (cast.DurationSec > 0f ? cast.DurationSec : 5f);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidChasteningHeat:
                    _chasteningActive = false;
                    break;
                case AidDivineSpear:
                    _divineSpearActive = true;
                    _divineSpearOriginXZ = caster.PosXZ;
                    _divineSpearFacingRad = cast.RotationRad;
                    _divineSpearEndSec = nowSec + 1.2f;
                    break;
                case AidAlphaSwordP3:
                    _alphaP3Active = true;
                    _alphaP3OriginXZ = caster.PosXZ;
                    _alphaP3FacingRad = cast.RotationRad;
                    _alphaP3EndSec = nowSec + 1.2f;
                    break;
                case AidFlarethrowerP3:
                    _flareP3Active = true;
                    _flareP3OriginXZ = caster.PosXZ;
                    _flareP3FacingRad = cast.RotationRad;
                    _flareP3EndSec = nowSec + 1.2f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_chasteningActive && now > _chasteningEndSec) _chasteningActive = false;
            if (_divineSpearActive && now > _divineSpearEndSec) _divineSpearActive = false;
            if (_alphaP3Active && now > _alphaP3EndSec) _alphaP3Active = false;
            if (_flareP3Active && now > _flareP3EndSec) _flareP3Active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            var selfId = world.Player.EntityId;

            if (_closePartnerA != 0UL && _closePartnerB != 0UL && (selfId == _closePartnerA || selfId == _closePartnerB))
            {
                var partnerId = selfId == _closePartnerA ? _closePartnerB : _closePartnerA;
                if (world.TryFindActor(partnerId, out var partner))
                {
                    sink.SubmitCoupledBand(new CoupledBandSpec
                    {
                        RuleId = SidHouseArrest,
                        Kind = CoupledBandKind.PairDistanceBand,
                        PartnerEntityId = partnerId,
                        AnchorXZ = partner.PosXZ,
                        MinDistanceYalms = 0f,
                        MaxDistanceYalms = 5.0f,
                        StartSec = now,
                        EndSec = now + 2.0f,
                        Weight = 9.0f
                    });
                }
            }

            if (_farPartnerA != 0UL && _farPartnerB != 0UL && (selfId == _farPartnerA || selfId == _farPartnerB))
            {
                var partnerId = selfId == _farPartnerA ? _farPartnerB : _farPartnerA;
                if (world.TryFindActor(partnerId, out var partner))
                {
                    sink.SubmitCoupledBand(new CoupledBandSpec
                    {
                        RuleId = SidRestrainingOrder,
                        Kind = CoupledBandKind.PairDistanceBand,
                        PartnerEntityId = partnerId,
                        AnchorXZ = partner.PosXZ,
                        MinDistanceYalms = 30.0f,
                        MaxDistanceYalms = 50.0f,
                        StartSec = now,
                        EndSec = now + 2.0f,
                        Weight = 9.0f
                    });
                }
            }

            if (_chasteningActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankSwap,
                    ActionOrStatusId = AidChasteningHeat,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _chasteningEndSec,
                    Severity = 5,
                    HintCode = "tea_chastening_heat"
                });
            }
            if (_divineSpearActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_divineSpearOriginXZ, _divineSpearFacingRad, 24.2f, 45f * DegToRad,
                    now, _divineSpearEndSec, id: AidDivineSpear, dangerWeight: 6f, actionId: AidDivineSpear));
            }
            if (_alphaP3Active)
            {
                sink.SubmitHazard(HazardSpec.Cone(_alphaP3OriginXZ, _alphaP3FacingRad, 30f, 45f * DegToRad,
                    now, _alphaP3EndSec, id: AidAlphaSwordP3, dangerWeight: 7f, actionId: AidAlphaSwordP3));
            }
            if (_flareP3Active)
            {
                sink.SubmitHazard(HazardSpec.Cone(_flareP3OriginXZ, _flareP3FacingRad, 100f, 45f * DegToRad,
                    now, _flareP3EndSec, id: AidFlarethrowerP3, dangerWeight: 7f, actionId: AidFlarethrowerP3));
            }
            if (_aggravatedMask.Bits != 0UL || _sharedMask.Bits != 0UL)
            {
                var resolveAt = _stasisDebuffEndSec > now ? _stasisDebuffEndSec : now + 3.0f;
                var selfSlot = world.PlayerSlot;
                var selfIsAgg = (uint)selfSlot < 8u && _aggravatedMask.Has(selfSlot);
                var selfIsShared = (uint)selfSlot < 8u && _sharedMask.Has(selfSlot);
                var selfIsFar = (uint)selfSlot < 8u && _farMask.Has(selfSlot);

                // Aggravated Assault: spread 8y away from all non-self Aggravated targets.
                for (var s = 0; s < 8; s++)
                {
                    if (!_aggravatedMask.Has(s) || !world.TryGetPartyMember(s, out var am) || !am.IsAlive || am.EntityId == selfId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(am.PosXZ, 8f, now, resolveAt, HazardCertainty.AllyOwnedDynamic, am.EntityId, SidAggravatedAssault + (uint)s, dangerWeight: 6f, actionId: AidTemporalStasis));
                }

                // Shared Sentence: non-Aggravated / non-Far players stack on the Shared Sentence carrier.
                for (var s = 0; s < 8; s++)
                {
                    if (!_sharedMask.Has(s) || !world.TryGetPartyMember(s, out var sm) || !sm.IsAlive)
                        continue;
                    if (selfIsAgg)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(sm.PosXZ, 5f, now, resolveAt, HazardCertainty.AllyOwnedDynamic, sm.EntityId, SidSharedSentence, dangerWeight: 6f, targetPartyMask: _aggravatedMask, actionId: AidTemporalStasis));
                    }
                    else if (selfIsShared)
                    {
                        Span<ulong> excluded = stackalloc ulong[1];
                        excluded[0] = sm.EntityId;
                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 5f, _aggravatedMask | _farMask, excluded, out var gatherCenter, out var gatherRadius))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = _sharedMask,
                                Weight = 4.5f,
                                StartSec = now,
                                EndSec = resolveAt,
                                IsMandatory = true
                            });
                        }
                    }
                    else if (!selfIsFar)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = sm.PosXZ,
                            RadiusYalms = 3.5f,
                            TargetEntityId = sm.EntityId,
                            TargetPartyMask = PartyBitMask.All8 & ~_aggravatedMask & ~_farMask,
                            Weight = 4.5f,
                            StartSec = now,
                            EndSec = resolveAt,
                            IsMandatory = true
                        });
                    }
                    break;
                }
            }

            if (_frozen || _aggravatedMask.Bits != 0UL || _sharedMask.Bits != 0UL)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = SidTemporalDisplacement,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = now + 2.0f,
                    Severity = 4,
                    HintCode = "tea_temporal_stasis"
                });
            }
        }
    }

    // =========================================================================
    // 6. P3 Inception Formation
    // =========================================================================
    private sealed class TeaP3InceptionComponent : EncounterComponent
    {
        private bool _inceptionCrossActive;
        private Vector2 _inceptionOriginXZ;
        private float _inceptionFacingRad;
        private float _inceptionEndSec;
        private bool _crystalActive;
        private Vector2 _crystalPosXZ;
        private float _crystalEndSec;
        private bool _tetraActive;
        private float _tetraEndSec;
        private bool _orbActive;
        private Vector2 _orbPosXZ;
        private float _orbEndSec;
        private bool _enigmaHeartActive;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TeaP3InceptionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _inceptionCrossActive = false;
            _crystalActive = false;
            _tetraActive = false;
            _orbActive = false;
            _enigmaHeartActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidInceptionFormation);
            sink.RegisterOwnedActionId(AidInception);
            sink.RegisterOwnedActionId(AidSacramentInception);
            sink.RegisterOwnedActionId(AidJudgmentCrystal);
            sink.RegisterOwnedActionId(AidJudgmentCrystalAoe);
            sink.RegisterOwnedActionId(AidAetheroplasm);
            sink.RegisterOwnedActionId(AidTetrashatter);
            sink.RegisterOwnedTetherId(TetherPlasmasphere);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidEnigmaCodexHeart)
                _enigmaHeartActive = true;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherPlasmasphere)
            {
                _orbActive = true;
                _orbPosXZ = source.PosXZ;
                _orbEndSec = nowSec + 5.0f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidInception)
            {
                _inceptionCrossActive = true;
                _inceptionOriginXZ = caster.PosXZ;
                _inceptionFacingRad = cast.RotationRad;
                _inceptionEndSec = nowSec + (cast.DurationSec > 0f ? cast.DurationSec : 5f);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidSacramentInception:
                    _inceptionCrossActive = true;
                    _inceptionOriginXZ = caster.PosXZ;
                    _inceptionFacingRad = cast.RotationRad;
                    _inceptionEndSec = nowSec + 1.2f;
                    break;
                case AidJudgmentCrystalAoe:
                    _crystalActive = true;
                    _crystalPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _crystalEndSec = nowSec + 1.5f;
                    break;
                case AidAetheroplasm:
                    _orbActive = true;
                    _orbPosXZ = caster.PosXZ;
                    _orbEndSec = nowSec + 1.5f;
                    break;
                case AidTetrashatter:
                    _tetraActive = true;
                    _tetraEndSec = nowSec + 1.5f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_inceptionCrossActive && now > _inceptionEndSec) _inceptionCrossActive = false;
            if (_crystalActive && now > _crystalEndSec) _crystalActive = false;
            if (_tetraActive && now > _tetraEndSec) _tetraActive = false;
            if (_orbActive && now > _orbEndSec) _orbActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_inceptionCrossActive)
            {
                sink.SubmitHazard(HazardSpec.Cross(_inceptionOriginXZ, _inceptionFacingRad, 100f, 8f,
                    now, _inceptionEndSec, id: AidSacramentInception, dangerWeight: 8f, actionId: AidSacramentInception));
            }
            if (_crystalActive)
            {
                sink.SubmitHazard(HazardSpec.Circle(_crystalPosXZ, 5f, now, _crystalEndSec,
                    id: AidJudgmentCrystalAoe, dangerWeight: 6f, actionId: AidJudgmentCrystalAoe));
            }
            if (_orbActive)
            {
                sink.SubmitHazard(HazardSpec.Circle(_orbPosXZ, 6f, now, _orbEndSec,
                    id: AidAetheroplasm, dangerWeight: 6f, actionId: AidAetheroplasm));
            }
            if (_tetraActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidTetrashatter,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _tetraEndSec,
                    Severity = 3,
                    HintCode = "tea_tetrashatter"
                });
            }
            if (_enigmaHeartActive)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x887300u,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = ArenaCenterXZ,
                    RadiusYalms = 1.5f,
                    Label = "HEART",
                    ExpiresAtSec = now + 1.0f
                });
            }
        }
    }

    // =========================================================================
    // 7. P3 Wormhole Formation & P4 Transition
    // =========================================================================
    private sealed class TeaP3WormholeComponent : EncounterComponent
    {
        private bool _sacramentActive;
        private Vector2 _sacramentOriginXZ;
        private float _sacramentFacingRad;
        private float _sacramentEndSec;
        private int _repentanceSoaks;
        private float _sprintEndSec;
        private bool _incineratingActive;
        private float _incineratingEndSec;
        private bool _divineJudgmentActive;
        private float _divineJudgmentEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TeaP3WormholeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _sacramentActive = false;
            _repentanceSoaks = 0;
            _sprintEndSec = 0f;
            _incineratingActive = false;
            _divineJudgmentActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWormholeFormation);
            sink.RegisterOwnedActionId(AidSacramentWormhole);
            sink.RegisterOwnedActionId(AidRepentance1);
            sink.RegisterOwnedActionId(AidRepentance2);
            sink.RegisterOwnedActionId(AidRepentance3);
            sink.RegisterOwnedActionId(AidIncineratingHeat);
            sink.RegisterOwnedActionId(AidDivineJudgmentRaidwide);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 5f;
            switch (cast.ActionId)
            {
                case AidWormholeFormation:
                    _sprintEndSec = nowSec + 18f;
                    _repentanceSoaks = 0;
                    break;
                case AidSacramentWormhole:
                    _sacramentActive = true;
                    _sacramentOriginXZ = caster.PosXZ;
                    _sacramentFacingRad = cast.RotationRad;
                    _sacramentEndSec = nowSec + dur;
                    break;
                case AidIncineratingHeat:
                    _incineratingActive = true;
                    _incineratingEndSec = nowSec + dur;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidRepentance1: _repentanceSoaks = 1; break;
                case AidRepentance2: _repentanceSoaks = 2; break;
                case AidRepentance3: _repentanceSoaks = 3; break;
                case AidIncineratingHeat: _incineratingActive = false; break;
                case AidDivineJudgmentRaidwide:
                    _divineJudgmentActive = true;
                    _divineJudgmentEndSec = nowSec + 3.0f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_sacramentActive && now > _sacramentEndSec) _sacramentActive = false;
            if (_incineratingActive && now > _incineratingEndSec) _incineratingActive = false;
            if (_divineJudgmentActive && now > _divineJudgmentEndSec) _divineJudgmentActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_sprintEndSec > now)
            {
                sink.SubmitSprintWindow(new SprintWindowSpec
                {
                    WindowId = AidWormholeFormation,
                    Priority = SprintPriority.MandatoryHard,
                    StartSec = now,
                    EndSec = _sprintEndSec,
                    MinDistanceYalms = 20f,
                    ReasonCode = "tea_wormhole_sprint"
                });
            }
            if (_sacramentActive)
            {
                sink.SubmitHazard(HazardSpec.Cross(_sacramentOriginXZ, _sacramentFacingRad, 100f, 8f,
                    now, _sacramentEndSec, id: AidSacramentWormhole, dangerWeight: 8f, actionId: AidSacramentWormhole));
            }
            if (_repentanceSoaks < 3)
            {
                var r = _repentanceSoaks == 0 ? 8f : _repentanceSoaks == 1 ? 6f : 3f;
                Span<Vector2> puddles = stackalloc Vector2[2];
                var puddleCount = 0;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId == OidWormhole1)
                    {
                        if (puddleCount < 2)
                            puddles[puddleCount++] = world.Actors[i].PosXZ;
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = 0x887350u + (uint)(i & 0xF),
                            Kind = RadarMarkerKind.CircleRing,
                            PosXZ = world.Actors[i].PosXZ,
                            RadiusYalms = r,
                            Label = "SOAK",
                            ExpiresAtSec = now + 1.0f
                        });
                    }
                }

                if (puddleCount > 0)
                {
                    // Repentance soak order: wave 0 -> 5 & 6, wave 1 -> 7 & 8, wave 2 -> 1 & 2.
                    var oddOrder = _repentanceSoaks == 0 ? 5L : (_repentanceSoaks == 1 ? 7L : 1L);
                    var evenOrder = oddOrder + 1L;
                    var whPrio = Module.ActiveStrategy.GetOption("p3.wormhole_priority", "cn_wild");
                    var oddWest = !string.Equals(whPrio, "jp_game8", StringComparison.OrdinalIgnoreCase);

                    if (puddleCount == 2 && (oddWest ? puddles[1].X < puddles[0].X : puddles[1].X > puddles[0].X))
                        (puddles[0], puddles[1]) = (puddles[1], puddles[0]);

                    var soakerMask = PartyBitMask.Empty;
                    var oddPref = PartyPosition.None;
                    var evenPref = PartyPosition.None;
                    for (var s = 0; s < 8; s++)
                    {
                        var key = s switch
                        {
                            0 => "tea_lc_slot_0",
                            1 => "tea_lc_slot_1",
                            2 => "tea_lc_slot_2",
                            3 => "tea_lc_slot_3",
                            4 => "tea_lc_slot_4",
                            5 => "tea_lc_slot_5",
                            6 => "tea_lc_slot_6",
                            _ => "tea_lc_slot_7"
                        };
                        var ord = RunState.GetInt64(key);
                        if (ord == oddOrder || ord == evenOrder)
                        {
                            soakerMask = soakerMask.With(s);
                            if (world.TryGetPartyMember(s, out var pm))
                            {
                                if (ord == oddOrder) oddPref = pm.PartyPosition;
                                else evenPref = pm.PartyPosition;
                            }
                        }
                    }

                    var selfSlot = world.PlayerSlot;
                    var selfIsSoaker = soakerMask.Bits == 0UL || ((uint)selfSlot < 8u && soakerMask.Has(selfSlot));
                    if (!selfIsSoaker)
                    {
                        for (var p = 0; p < puddleCount; p++)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(puddles[p], r, now, now + 2.5f,
                                id: AidRepentance1 + (uint)(_repentanceSoaks * 4 + p), dangerWeight: 6f, actionId: AidRepentance1 + (uint)_repentanceSoaks));
                        }
                    }
                    else
                    {
                        var soakSlots = default(SlotCandidateBuffer8);
                        for (var p = 0; p < puddleCount; p++)
                        {
                            soakSlots[p] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)p,
                                AnchorXZ = puddles[p],
                                CoreRadiusYalms = MathF.Min(r, 4.5f),
                                PreferredPosition = p == 0 ? oddPref : evenPref,
                                AllowedPositions = PartyPositionMask.All,
                                ForbiddenPartyMask = soakerMask.Bits != 0UL ? (PartyBitMask.All8 & ~soakerMask) : PartyBitMask.Empty,
                                IsVitalSlot = true,
                                MinSoakers = 1,
                                MaxSoakers = 1
                            };
                        }
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidRepentance1 + (uint)_repentanceSoaks,
                            StageIndex = (byte)(3 + _repentanceSoaks),
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)puddleCount,
                            Slots = soakSlots,
                            ResolveAtSec = now + 3.0f,
                            AllowedPartyMask = soakerMask.Bits != 0UL ? soakerMask : PartyBitMask.All8
                        });
                    }
                }
            }
            if (_incineratingActive)
            {
                Span<ulong> excluded = stackalloc ulong[1];
                excluded[0] = world.Player.EntityId;
                if (StackGatherHelper.TryResolveSelfGatherTarget(
                        in world, 6f, PartyBitMask.Empty, excluded, out var gatherCenter, out var gatherRadius))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = gatherCenter,
                        RadiusYalms = gatherRadius,
                        TargetEntityId = 0UL,
                        IsPartyStack = true,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5.5f,
                        StartSec = now,
                        EndSec = _incineratingEndSec,
                        IsMandatory = true
                    });
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidIncineratingHeat,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _incineratingEndSec,
                    Severity = 4,
                    HintCode = "tea_incinerating_heat"
                });
            }
            if (_divineJudgmentActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidDivineJudgmentRaidwide,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _divineJudgmentEndSec,
                    Severity = 5,
                    HintCode = "tea_divine_judgment_lb3"
                });
            }
        }
    }

    // =========================================================================
    // 8. P4 Final Word, Ordained Motion/Stillness, Optical Sight, Tankbusters
    // =========================================================================
    private sealed class TeaP4FinalWordComponent : EncounterComponent
    {
        private bool _stayActive;
        private bool _moveActive;
        private float _stayMoveEndSec;
        private bool _spreadActive;
        private readonly ulong[] _spreadTargetIds = new ulong[8];
        private int _spreadTargetCount;
        private bool _stackActive;
        private readonly ulong[] _stackTargetIds = new ulong[2];
        private int _stackTargetCount;
        private float _optEndSec;
        private bool _punishActive;
        private float _punishEndSec;
        private bool _capPunishActive;
        private float _capPunishEndSec;
        private bool _graceActive;
        private float _graceEndSec;
        private PartyBitMask _fwMask;
        private PartyBitMask _fwLightBeaconMask;
        private PartyBitMask _fwLightTetherMask;
        private PartyBitMask _fwDarkBeaconMask;
        private PartyBitMask _fwDarkTetherMask;
        private PartyBitMask _ordainedMask;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TeaP4FinalWordComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _stayActive = false;
            _moveActive = false;
            _spreadActive = false;
            _spreadTargetCount = 0;
            _stackActive = false;
            _stackTargetCount = 0;
            _punishActive = false;
            _capPunishActive = false;
            _graceActive = false;
            _fwMask = PartyBitMask.Empty;
            _fwLightBeaconMask = PartyBitMask.Empty;
            _fwLightTetherMask = PartyBitMask.Empty;
            _fwDarkBeaconMask = PartyBitMask.Empty;
            _fwDarkTetherMask = PartyBitMask.Empty;
            _ordainedMask = PartyBitMask.Empty;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFinalWord);
            sink.RegisterOwnedActionId(AidOrdainedMotion);
            sink.RegisterOwnedActionId(AidOrdainedMotionSuccess);
            sink.RegisterOwnedActionId(AidOrdainedMotionFail);
            sink.RegisterOwnedActionId(AidOrdainedStillness);
            sink.RegisterOwnedActionId(AidOrdainedStillnessSuccess);
            sink.RegisterOwnedActionId(AidOrdainedStillnessFail);
            sink.RegisterOwnedActionId(AidOpticalSightSpread);
            sink.RegisterOwnedActionId(AidOpticalSightStack);
            sink.RegisterOwnedActionId(AidIndividualReprobation);
            sink.RegisterOwnedActionId(AidCollectiveReprobation);
            sink.RegisterOwnedActionId(AidOrdainedPunishment);
            sink.RegisterOwnedActionId(AidOrdainedCapitalPunishment);
            sink.RegisterOwnedActionId(AidOrdainedCapitalPunishmentAoe);
            sink.RegisterOwnedActionId(AidIrresistibleGrace);
            sink.RegisterOwnedHeadmarkerId(IconOpticalSightSpread);
            sink.RegisterOwnedHeadmarkerId(IconOpticalSightStack);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            var slot = actor.PartySlot;
            switch (status.StatusId)
            {
                case SidFinalWordContactProhibition:
                    _fwMask = _fwMask.With(slot);
                    _fwLightTetherMask = _fwLightTetherMask.With(slot);
                    break;
                case SidFinalWordContactRegulation:
                    _fwMask = _fwMask.With(slot);
                    _fwLightBeaconMask = _fwLightBeaconMask.With(slot);
                    break;
                case SidFinalWordEscapeProhibition:
                    _fwMask = _fwMask.With(slot);
                    _fwDarkTetherMask = _fwDarkTetherMask.With(slot);
                    break;
                case SidFinalWordEscapeDetection:
                    _fwMask = _fwMask.With(slot);
                    _fwDarkBeaconMask = _fwDarkBeaconMask.With(slot);
                    break;
                case SidContactProhibitionOrdained:
                case SidContactRegulationOrdained:
                case SidEscapeProhibitionOrdained:
                case SidEscapeDetectionOrdained:
                    _fwMask = _fwMask.Without(slot);
                    _ordainedMask = _ordainedMask.With(slot);
                    break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 4f;
            switch (cast.ActionId)
            {
                case AidOrdainedMotion:
                    _moveActive = true;
                    _stayActive = false;
                    _stayMoveEndSec = nowSec + dur;
                    break;
                case AidOrdainedStillness:
                    _stayActive = true;
                    _moveActive = false;
                    _stayMoveEndSec = nowSec + dur;
                    break;
                case AidOpticalSightSpread:
                    _spreadActive = true;
                    _optEndSec = nowSec + dur;
                    break;
                case AidOpticalSightStack:
                    _stackActive = true;
                    _optEndSec = nowSec + dur;
                    break;
                case AidOrdainedPunishment:
                    _punishActive = true;
                    _punishEndSec = nowSec + dur;
                    break;
                case AidOrdainedCapitalPunishment:
                    _capPunishActive = true;
                    _capPunishEndSec = nowSec + dur;
                    break;
                case AidIrresistibleGrace:
                    _graceActive = true;
                    _graceEndSec = nowSec + dur;
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolvedTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (iconId == IconOpticalSightSpread)
            {
                _spreadActive = true;
                _optEndSec = nowSec + 5f;
                if (resolvedTargetId != 0UL && _spreadTargetCount < _spreadTargetIds.Length)
                {
                    var exists = false;
                    for (var i = 0; i < _spreadTargetCount; i++)
                        if (_spreadTargetIds[i] == resolvedTargetId) exists = true;
                    if (!exists) _spreadTargetIds[_spreadTargetCount++] = resolvedTargetId;
                }
            }
            else if (iconId == IconOpticalSightStack)
            {
                _stackActive = true;
                _optEndSec = nowSec + 5f;
                if (resolvedTargetId != 0UL && _stackTargetCount < _stackTargetIds.Length)
                {
                    var exists = false;
                    for (var i = 0; i < _stackTargetCount; i++)
                        if (_stackTargetIds[i] == resolvedTargetId) exists = true;
                    if (!exists) _stackTargetIds[_stackTargetCount++] = resolvedTargetId;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidOrdainedMotionSuccess:
                case AidOrdainedMotionFail:
                    _moveActive = false;
                    break;
                case AidOrdainedStillnessSuccess:
                case AidOrdainedStillnessFail:
                    _stayActive = false;
                    break;
                case AidIndividualReprobation:
                    _spreadActive = false;
                    _spreadTargetCount = 0;
                    break;
                case AidCollectiveReprobation:
                    _stackActive = false;
                    _stackTargetCount = 0;
                    break;
                case AidOrdainedPunishment:
                    _punishActive = false;
                    break;
                case AidOrdainedCapitalPunishmentAoe:
                    _capPunishEndSec = nowSec + 1.0f;
                    break;
                case AidIrresistibleGrace:
                    _graceActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if ((_stayActive || _moveActive) && now > _stayMoveEndSec)
            {
                _stayActive = false;
                _moveActive = false;
            }
            if ((_spreadActive || _stackActive) && now > _optEndSec)
            {
                _spreadActive = false;
                _spreadTargetCount = 0;
                _stackActive = false;
                _stackTargetCount = 0;
            }
            if (_punishActive && now > _punishEndSec) _punishActive = false;
            if (_capPunishActive && now > _capPunishEndSec + 1.5f) _capPunishActive = false;
            if (_graceActive && now > _graceEndSec) _graceActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_stayActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Pyretic,
                    StartSec = now,
                    EndSec = _stayMoveEndSec,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            else if (_moveActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Freezing,
                    StartSec = now,
                    EndSec = _stayMoveEndSec,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            var optEndSec = _optEndSec;
            if (_spreadActive && optEndSec > now)
            {
                for (var s = 0; s < 8; s++)
                {
                    if (!world.TryGetPartyMember(s, out var pm) || !pm.IsAlive || pm.EntityId == world.Player.EntityId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 6f, now, optEndSec, HazardCertainty.AllyOwnedDynamic, pm.EntityId, AidIndividualReprobation + (uint)s, dangerWeight: 6f, actionId: AidIndividualReprobation));
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = _spreadTargetCount > 0 ? _spreadTargetIds[0] : 0UL,
                    ActionOrStatusId = AidIndividualReprobation,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = optEndSec,
                    Severity = 4,
                    HintCode = "tea_optical_sight_spread"
                });
            }
            if (_stackActive && optEndSec > now)
            {
                Span<ulong> carrierIds = stackalloc ulong[2];
                Span<Vector2> carrierPos = stackalloc Vector2[2];
                Span<PartyPosition> carrierPartyPos = stackalloc PartyPosition[2];
                var carrierCount = 0;
                var selfCarrierIdx = -1;
                var carrierMask = PartyBitMask.Empty;
                for (var i = 0; i < _stackTargetCount && carrierCount < 2; i++)
                {
                    if (!world.TryFindActor(_stackTargetIds[i], out var c) || !c.IsAlive)
                        continue;
                    if (c.EntityId == world.Player.EntityId)
                        selfCarrierIdx = carrierCount;
                    carrierIds[carrierCount] = c.EntityId;
                    carrierPos[carrierCount] = c.PosXZ;
                    carrierPartyPos[carrierCount] = c.PartyPosition;
                    if (world.TryFindPartySlot(c.EntityId, out var cs) && (uint)cs < 8u)
                        carrierMask = carrierMask.With(cs);
                    carrierCount++;
                }

                if (carrierCount > 0)
                {
                    var nonCarrierMask = PartyBitMask.All8 & ~carrierMask;
                    if (selfCarrierIdx >= 0)
                    {
                        Span<Vector2> otherCenters = stackalloc Vector2[1];
                        var otherCount = 0;
                        for (var v = 0; v < carrierCount; v++)
                        {
                            if (v == selfCarrierIdx)
                                continue;
                            otherCenters[otherCount++] = carrierPos[v];
                            sink.SubmitHazard(HazardSpec.Circle(carrierPos[v], 6f, MathF.Max(now, optEndSec - 0.35f), optEndSec, HazardCertainty.DeterministicStatic, carrierIds[v], AidCollectiveReprobation + (uint)v, dangerWeight: 6f, actionId: AidCollectiveReprobation));
                        }
                        var selfGroup = PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.Auto, carrierPartyPos[..carrierCount], selfCarrierIdx, out var sg) ? sg : PartyPositionMask.All;
                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 6f, carrierMask, carrierIds[..carrierCount],
                                out var gatherCenter, out var gatherRadius,
                                avoidOtherStackCenters: otherCenters[..otherCount],
                                allowedPositions: selfGroup))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = PartyBitMask.All8,
                                Weight = 5.0f,
                                StartSec = now,
                                EndSec = optEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                    else
                    {
                        var optSlots = default(SlotCandidateBuffer8);
                        var selfPosBit = world.Player.PartyPosition != PartyPosition.None ? world.Player.PartyPosition.ToMask() : PartyPositionMask.None;
                        var myCarrierIdx = -1;
                        var hasGrouping = false;
                        for (var v = 0; v < carrierCount; v++)
                        {
                            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.Auto, carrierPartyPos[..carrierCount], v, out var gm);
                            if (resolved)
                            {
                                hasGrouping = true;
                                if (selfPosBit != PartyPositionMask.None && (gm & selfPosBit) != PartyPositionMask.None)
                                    myCarrierIdx = v;
                            }
                            optSlots[v] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)v,
                                AnchorXZ = carrierPos[v],
                                CoreRadiusYalms = 3.5f,
                                AllowedPositions = resolved ? gm : PartyPositionMask.All,
                                ForbiddenPartyMask = carrierMask,
                                IsVitalSlot = true,
                                MinSoakers = 3,
                                MaxSoakers = 3
                            };
                        }
                        if (hasGrouping && myCarrierIdx >= 0)
                        {
                            for (var v = 0; v < carrierCount; v++)
                            {
                                if (v == myCarrierIdx)
                                    continue;
                                sink.SubmitHazard(HazardSpec.Circle(carrierPos[v], 6f, MathF.Max(now, optEndSec - 0.35f), optEndSec, HazardCertainty.DeterministicStatic, carrierIds[v], AidCollectiveReprobation + (uint)v, dangerWeight: 6f, actionId: AidCollectiveReprobation));
                            }
                        }
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidCollectiveReprobation,
                            StageIndex = 1,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)carrierCount,
                            Slots = optSlots,
                            ResolveAtSec = optEndSec,
                            AllowedPartyMask = nonCarrierMask
                        });
                    }
                }
                else
                {
                    var myLpMask = PartyGroupHelper.ResolveLightPartyMask(world.Player.PartyPosition);
                    Span<ulong> excluded = stackalloc ulong[1];
                    excluded[0] = world.Player.EntityId;
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 6f, PartyBitMask.Empty, excluded,
                            out var gatherCenter, out var gatherRadius,
                            allowedPositions: myLpMask != PartyPositionMask.None ? myLpMask : PartyPositionMask.All))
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
                            EndSec = optEndSec,
                            IsMandatory = true
                        });
                    }
                }

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = _stackTargetCount > 0 ? _stackTargetIds[0] : 0UL,
                    ActionOrStatusId = AidCollectiveReprobation,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = optEndSec,
                    Severity = 4,
                    HintCode = "tea_optical_sight_stack"
                });
            }
            if (_punishActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidOrdainedPunishment,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _punishEndSec,
                    Severity = 5,
                    HintCode = "tea_ordained_punishment"
                });
            }
            if (_capPunishActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidOrdainedCapitalPunishmentAoe,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _capPunishEndSec,
                    Severity = 5,
                    HintCode = "tea_ordained_capital_punishment"
                });
            }
            if (_graceActive)
            {
                Span<ulong> excluded = stackalloc ulong[1];
                excluded[0] = world.Player.EntityId;
                if (StackGatherHelper.TryResolveSelfGatherTarget(
                        in world, 6f, PartyBitMask.Empty, excluded, out var graceCenter, out var graceRadius))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = graceCenter,
                        RadiusYalms = graceRadius,
                        TargetEntityId = 0UL,
                        IsPartyStack = true,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5.0f,
                        StartSec = now,
                        EndSec = _graceEndSec,
                        IsMandatory = true
                    });
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidIrresistibleGrace,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _graceEndSec,
                    Severity = 4,
                    HintCode = "tea_irresistible_grace"
                });
            }
            if (_fwMask.Bits != 0UL || _ordainedMask.Bits != 0UL)
            {
                var selfSlot = world.PlayerSlot;
                if ((uint)selfSlot < 8u && _fwLightTetherMask.Has(selfSlot))
                {
                    for (var s = 0; s < 8; s++)
                    {
                        if (_fwLightBeaconMask.Has(s) && world.TryGetPartyMember(s, out var lb) && lb.IsAlive)
                        {
                            sink.SubmitCoupledBand(new CoupledBandSpec
                            {
                                RuleId = SidFinalWordContactProhibition,
                                Kind = CoupledBandKind.PairDistanceBand,
                                PartnerEntityId = lb.EntityId,
                                AnchorXZ = lb.PosXZ,
                                MinDistanceYalms = 0f,
                                MaxDistanceYalms = 5.0f,
                                StartSec = now,
                                EndSec = now + 2.5f,
                                Weight = 6.0f
                            });
                            break;
                        }
                    }
                }
                else if ((uint)selfSlot < 8u && _fwDarkTetherMask.Has(selfSlot))
                {
                    for (var s = 0; s < 8; s++)
                    {
                        if (_fwDarkBeaconMask.Has(s) && world.TryGetPartyMember(s, out var db) && db.IsAlive)
                        {
                            sink.SubmitCoupledBand(new CoupledBandSpec
                            {
                                RuleId = SidFinalWordEscapeProhibition,
                                Kind = CoupledBandKind.PairDistanceBand,
                                PartnerEntityId = db.EntityId,
                                AnchorXZ = db.PosXZ,
                                MinDistanceYalms = 25.0f,
                                MaxDistanceYalms = 50.0f,
                                StartSec = now,
                                EndSec = now + 2.5f,
                                Weight = 6.0f
                            });
                            break;
                        }
                    }
                }

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = SidFinalWordContactProhibition,
                    TargetPartyMask = _fwMask.Bits != 0UL ? _fwMask : _ordainedMask,
                    TriggerAtSec = now + 2.0f,
                    Severity = 4,
                    HintCode = "tea_final_word"
                });
            }
        }
    }

    // =========================================================================
    // 9. P4 Fate Calibration Alpha/Beta + Almighty Judgment + Enrage (preserved contract)
    // =========================================================================
    private sealed class TeaFateCalibrationComponent : EncounterComponent
    {
        private struct ActiveCircle
        {
            public bool Active;
            public Vector2 PosXZ;
            public float Radius;
            public float EndSec;
            public uint ActionId;
        }

        private readonly ActiveCircle[] _almighty = new ActiveCircle[24];
        private readonly ulong[] _cloneBySlot = new ulong[8];
        private int _alphaFirst; // 1=move, 2=stay
        private int _alphaSecond;
        private int _alphaStep;
        private float _alphaEndSec;
        private bool _sacramentActive;
        private Vector2 _sacramentOriginXZ;
        private float _sacramentFacingRad;
        private float _sacramentEndSec;
        private bool _donutActive;
        private Vector2 _donutOriginXZ;
        private float _donutEndSec;
        private PartyBitMask _betaMask;
        private float _enrageEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TeaFateCalibrationComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_almighty, 0, _almighty.Length);
            Array.Clear(_cloneBySlot, 0, _cloneBySlot.Length);
            _alphaFirst = 0;
            _alphaSecond = 0;
            _alphaStep = 0;
            _alphaEndSec = 0f;
            _sacramentActive = false;
            _donutActive = false;
            _betaMask = PartyBitMask.Empty;
            _enrageEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFateCalibrationAlpha);
            sink.RegisterOwnedActionId(AidFateCalibrationAlphaOrdainedMotion1);
            sink.RegisterOwnedActionId(AidFateCalibrationAlphaOrdainedStillness1);
            sink.RegisterOwnedActionId(AidFateCalibrationAlphaOrdainedMotion2);
            sink.RegisterOwnedActionId(AidFateCalibrationAlphaDefamation);
            sink.RegisterOwnedActionId(AidFateCalibrationAlphaAggravatedAssault);
            sink.RegisterOwnedActionId(AidFateCalibrationAlphaSharedSentence);
            sink.RegisterOwnedActionId(AidFateCalibrationAlphaSacrament);
            sink.RegisterOwnedActionId(AidFateCalibrationAlphaResolveOrdainedMotion);
            sink.RegisterOwnedActionId(AidFateCalibrationAlphaResolveOrdainedStillness);
            sink.RegisterOwnedActionId(AidFateCalibrationAlphaResolveSacrament);
            sink.RegisterOwnedActionId(AidFateCalibrationBeta);
            sink.RegisterOwnedActionId(AidFateCalibrationBetaJump);
            sink.RegisterOwnedActionId(AidFateCalibrationBetaJJump);
            sink.RegisterOwnedActionId(AidFateCalibrationBetaDonut);
            sink.RegisterOwnedActionId(AidFateCalibrationBetaRadiantSacrament);
            sink.RegisterOwnedActionId(AidFateCalibrationBetaKillBeaconSpread);
            sink.RegisterOwnedActionId(AidFateCalibrationBetaKillBeaconStack);
            sink.RegisterOwnedActionId(AidAlmightyJudgment);
            sink.RegisterOwnedActionId(AidAlmightyJudgmentVisual);
            sink.RegisterOwnedActionId(AidAlmightyJudgmentAoe);
            sink.RegisterOwnedActionId(AidTemporalInterference);
            sink.RegisterOwnedActionId(AidTemporalPrison);
            sink.RegisterOwnedTetherId(TetherFateProjection);
        }

        private static string CloneKey(int slot) => slot switch
        {
            0 => "tea_clone_slot_0",
            1 => "tea_clone_slot_1",
            2 => "tea_clone_slot_2",
            3 => "tea_clone_slot_3",
            4 => "tea_clone_slot_4",
            5 => "tea_clone_slot_5",
            6 => "tea_clone_slot_6",
            _ => "tea_clone_slot_7"
        };

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            if (!actor.IsPlayer && actor.DataId is OidLegacyFateClone or OidFateProjection)
            {
                _cloneBySlot[actor.PartySlot] = actor.EntityId;
                RunState.SetEntityId(CloneKey(actor.PartySlot), actor.EntityId);
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherFateProjection && source.PartySlot >= 0 && source.PartySlot < 8)
            {
                _cloneBySlot[source.PartySlot] = tether.TargetEntityId;
                RunState.SetEntityId(CloneKey(source.PartySlot), tether.TargetEntityId);
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidFateCalibrationBeta && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _betaMask = _betaMask.With(actor.PartySlot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidAlmightyJudgmentVisual:
                    for (var i = 0; i < _almighty.Length; i++)
                    {
                        if (!_almighty[i].Active)
                        {
                            _almighty[i] = new ActiveCircle
                            {
                                Active = true,
                                PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                                Radius = 6f,
                                EndSec = nowSec + 8f,
                                ActionId = AidAlmightyJudgmentAoe
                            };
                            break;
                        }
                    }
                    break;
                case AidTemporalPrison:
                    _enrageEndSec = nowSec + (cast.DurationSec > 0f ? cast.DurationSec : 42f);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidFateCalibrationAlphaOrdainedMotion1:
                    _alphaFirst = 1;
                    break;
                case AidFateCalibrationAlphaOrdainedStillness1:
                    _alphaFirst = 2;
                    break;
                case AidFateCalibrationAlphaOrdainedMotion2:
                    _alphaSecond = 1;
                    break;
                case AidFateCalibrationAlphaSacrament:
                    if (_alphaSecond == 0) _alphaSecond = 2;
                    break;
                case AidFateCalibrationAlphaResolveOrdainedMotion:
                case AidFateCalibrationAlphaResolveOrdainedStillness:
                    _alphaStep++;
                    _alphaEndSec = nowSec + 4.1f;
                    break;
                case AidFateCalibrationAlphaResolveSacrament:
                    _sacramentActive = true;
                    _sacramentOriginXZ = caster.PosXZ;
                    _sacramentFacingRad = cast.RotationRad;
                    _sacramentEndSec = nowSec + 1.5f;
                    break;
                case AidFateCalibrationBetaJJump:
                    AddAlmighty(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 10f, nowSec + 1.5f, AidFateCalibrationBetaJJump);
                    break;
                case AidFateCalibrationBetaRadiantSacrament:
                    _donutActive = true;
                    _donutOriginXZ = caster.PosXZ;
                    _donutEndSec = nowSec + 1.5f;
                    break;
                case AidAlmightyJudgmentAoe:
                    for (var i = 0; i < _almighty.Length; i++)
                    {
                        if (_almighty[i].Active && Vector2.DistanceSquared(_almighty[i].PosXZ, caster.PosXZ) < 4f)
                        {
                            _almighty[i].Active = false;
                            break;
                        }
                    }
                    break;
                case AidFateCalibrationAlphaDefamation:
                case AidFateCalibrationAlphaAggravatedAssault:
                case AidFateCalibrationAlphaSharedSentence:
                case AidFateCalibrationBetaJump:
                case AidFateCalibrationBetaDonut:
                case AidFateCalibrationBetaKillBeaconSpread:
                case AidFateCalibrationBetaKillBeaconStack:
                    _alphaEndSec = MathF.Max(_alphaEndSec, nowSec + 2.0f);
                    break;
            }
        }

        private void AddAlmighty(Vector2 pos, float r, float endSec, uint aid)
        {
            for (var i = 0; i < _almighty.Length; i++)
            {
                if (!_almighty[i].Active)
                {
                    _almighty[i] = new ActiveCircle { Active = true, PosXZ = pos, Radius = r, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = 0; i < _almighty.Length; i++)
                if (_almighty[i].Active && now > _almighty[i].EndSec) _almighty[i].Active = false;
            if (_sacramentActive && now > _sacramentEndSec) _sacramentActive = false;
            if (_donutActive && now > _donutEndSec) _donutActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            var selfSlot = world.PlayerSlot;
            if ((uint)selfSlot < 8u)
            {
                var cloneId = _cloneBySlot[selfSlot];
                if (cloneId == 0UL)
                    cloneId = RunState.GetEntityId(CloneKey(selfSlot));
                if (cloneId != 0UL && world.TryFindActor(cloneId, out var clone))
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x887400u + (uint)selfSlot,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = world.Player.PosXZ,
                        SecondaryXZ = clone.PosXZ,
                        Label = "FATE-CLONE",
                        ExpiresAtSec = now + 1.0f
                    });
                }
            }

            for (var i = 0; i < _almighty.Length; i++)
            {
                if (_almighty[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_almighty[i].PosXZ, _almighty[i].Radius,
                        now, _almighty[i].EndSec, id: _almighty[i].ActionId + (uint)i, dangerWeight: 8f, actionId: _almighty[i].ActionId));
                }
            }
            if (_sacramentActive)
            {
                sink.SubmitHazard(HazardSpec.Cross(_sacramentOriginXZ, _sacramentFacingRad, 100f, 8f,
                    now, _sacramentEndSec, id: AidFateCalibrationAlphaResolveSacrament, dangerWeight: 8f, actionId: AidFateCalibrationAlphaResolveSacrament));
            }
            if (_donutActive)
            {
                sink.SubmitHazard(HazardSpec.Donut(_donutOriginXZ, 8f, 60f,
                    now, _donutEndSec, id: AidFateCalibrationBetaRadiantSacrament, dangerWeight: 8f, actionId: AidFateCalibrationBetaRadiantSacrament));
            }

            if (_alphaStep < 2 && _alphaEndSec > now)
            {
                var req = _alphaStep == 0 ? _alphaFirst : _alphaSecond;
                if (req == 1)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Freezing,
                        StartSec = now,
                        EndSec = _alphaEndSec,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
                else if (req == 2)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Pyretic,
                        StartSec = now,
                        EndSec = _alphaEndSec,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }

            if (_betaMask.Bits != 0UL)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = SidFateCalibrationBeta,
                    TargetPartyMask = _betaMask,
                    TriggerAtSec = now + 2.0f,
                    Severity = 4,
                    HintCode = "tea_fate_calibration_beta"
                });
            }

            if (_enrageEndSec > now)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidTemporalPrison,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _enrageEndSec,
                    Severity = 5,
                    HintCode = "tea_temporal_prison_enrage"
                });
            }
        }
    }
}

/// <summary>Stateless ECS rule transformer enforcing TEA arena boundary invariants.</summary>
public sealed class TeaArenaRuleTransformer : IDutyRuleTransformer
{
    public void Transform(ReadOnlySpan<MechEvent> events, MechWorld world, DutyEcsBlueprint blueprint)
    {
        if (blueprint.BaseArena.Shape == ArenaShape.Unbounded)
            return;

        if (world.EffectiveArenaBounds.Shape == ArenaShape.Unbounded)
            ArenaCompositionSystem.Run(world, blueprint);
    }
}
