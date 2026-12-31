using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Top;

/// <summary>
/// TOP (The Omega Protocol Ultimate) self-contained P1-P6 encounter script.
/// Covers P1 Program Loop/Pantokrator/Wave Cannons, P2 Solar Ray/Party Synergy/Limitless Synergy,
/// P3 Intermission/Hello World/Oversampled Wave Cannon, P4 Wave Cannon/Blue Screen,
/// P5 Solar Ray/Delta/Sigma/Omega/Near-Distant World/Blind Faith, and
/// P6 Cosmo Memory/Flash Gale/Cosmo Arrow/Cosmo Dive/Unlimited Wave Cannon/Cosmo Meteor/Magic Number.
/// </summary>
public sealed class TopEncounterScript : EcsEncounterModule
{
    public const string Key = "top";
    public const uint MapTerritoryId = 1122u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadius = 20f;
    public const ushort PateShow = 0x1E43;
    public const ushort PateShowAlt = 0x1E44;

    // Preserved public constants for existing callers/tests.
    public const uint OidTower2 = 0x1EB83Du;
    public const uint AidProgramLoop = 0x7B03u;
    public const uint AidStorageViolation1 = 0x7B04u;
    public const uint AidStorageViolationObliteration = 0x7B06u;
    public const uint AidBlaster = 0x7B07u;
    public const uint AidBlasterAoe = 0x7B0Au;
    public const uint SidInLine1 = 0xBBCu;
    public const uint SidInLine2 = 0xBBDu;
    public const uint SidInLine3 = 0xBBEu;
    public const uint SidInLine4 = 0xBBFu;
    public const uint TetherBlaster = 0x59u;

    // Object IDs (OID).
    private const uint OidOpticalUnit = 0x3D64u;
    private const uint OidTower3 = 0x1EB83Eu;
    private const uint OidOmegaM = 0x3D60u;
    private const uint OidOmegaF = 0x3D61u;
    private const uint OidOmegaMHelper = 0x3D62u;
    private const uint OidOmegaFHelper = 0x3D63u;
    private const uint OidBossP3 = 0x3D65u;
    private const uint OidLeftArmUnit = 0x3D66u;
    private const uint OidRightArmUnit = 0x3D67u;
    private const uint OidP3IntermissionVoidzone = 0x1EB821u;
    private const uint OidBossP5 = 0x3D68u;
    private const uint OidOmegaMP5 = 0x3D69u;
    private const uint OidOmegaFP5 = 0x3D6Au;
    private const uint OidRearPowerUnit = 0x3D6Bu;
    private const uint OidBeetleHelper = 0x3D6Cu;
    private const uint OidFinalHelper = 0x394Du;
    private const uint OidRocketPunch1 = 0x3D5Du;
    private const uint OidRocketPunch2 = 0x3D5Eu;
    private const uint OidBossP6 = 0x3D6Du;
    private const uint OidCosmoMeteor = 0x3D6Eu;
    private const uint OidCosmoComet = 0x3D6Fu;

    // P1 Action IDs.
    private const uint AidBlasterRepeat = 31496u;
    private const uint AidBlasterLast = 31497u;
    private const uint AidPantokrator = 31499u;
    private const uint AidBallisticImpact = 31500u;
    private const uint AidFlameThrowerFirst = 31501u;
    private const uint AidFlameThrowerRest = 32368u;
    private const uint AidGuidedMissileKyrios = 31502u;
    private const uint AidCondensedWaveCannonKyrios = 31503u;
    private const uint AidDiffuseWaveCannonKyrios = 31504u;
    private const uint AidWaveCannonKyrios = 31505u;
    private const uint AidAtomicRay = 31480u;

    // P2 Action IDs.
    private const uint AidFirewallM = 31552u;
    private const uint AidFirewallF = 31553u;
    private const uint AidSolarRayM = 32362u;
    private const uint AidSolarRayF = 32363u;
    private const uint AidPartySynergyM = 31550u;
    private const uint AidPartySynergyF = 31551u;
    private const uint AidBeyondStrength = 31525u;
    private const uint AidEfficientBladework = 31526u;
    private const uint AidSuperliminalSteel = 31530u;
    private const uint AidSuperliminalSteelL = 31531u;
    private const uint AidSuperliminalSteelR = 31532u;
    private const uint AidOptimizedBlizzard = 31533u;
    private const uint AidOptimizedFire = 31535u;
    private const uint AidOpticalLaser = 31521u;
    private const uint AidDischarger = 31534u;
    private const uint AidSpotlight = 31536u;
    private const uint AidSyntheticShield = 32369u;
    private const uint AidLimitlessSynergyM = 31544u;
    private const uint AidLimitlessSynergyF = 31545u;
    private const uint AidOptimizedSagittariusArrow = 31539u;
    private const uint AidOptimizedBladedanceM = 31540u;
    private const uint AidOptimizedBladedanceF = 31541u;
    private const uint AidOptimizedBladedanceAOE = 32629u;
    private const uint AidBeyondDefense = 31527u;
    private const uint AidBeyondDefenseAOE = 31528u;
    private const uint AidPilePitch = 31529u;
    private const uint AidOptimizedMeteor = 31537u;
    private const uint AidOptimizedMeteorAOE = 31538u;
    private const uint AidCosmoMemoryM = 31522u;
    private const uint AidCosmoMemoryF = 31523u;
    private const uint AidCosmoMemoryAOE = 31524u;
    private const uint AidLaserShower = 31557u;

    // P3 Action IDs.
    private const uint AidWaveRepeater1 = 31567u;
    private const uint AidWaveRepeater2 = 31568u;
    private const uint AidWaveRepeater3 = 31569u;
    private const uint AidWaveRepeater4 = 31570u;
    private const uint AidSniperCannon = 31571u;
    private const uint AidHighPoweredSniperCannon = 31572u;
    private const uint AidColossalBlow = 31566u;
    private const uint AidHelloWorld = 31573u;
    private const uint AidLatentDefect = 31599u;
    private const uint AidHWRedTower = 31583u;
    private const uint AidHWBlueTower = 31584u;
    private const uint AidHWStack = 31574u;
    private const uint AidHWDefamation = 31575u;
    private const uint AidHWRedRot = 31578u;
    private const uint AidHWBlueRot = 31579u;
    private const uint AidHWTetherBreak = 31587u;
    private const uint AidHWTetherFail = 32505u;
    private const uint AidCriticalError = 31588u;
    private const uint AidOversampledWaveCannonR = 31595u;
    private const uint AidOversampledWaveCannonL = 31596u;
    private const uint AidOversampledWaveCannonAOE = 31597u;
    private const uint AidIonEfflux = 31560u;

    // P4 Action IDs.
    private const uint AidP4WaveCannonStackTarget = 22393u;
    private const uint AidP4WaveCannonProtean = 31614u;
    private const uint AidP4WaveCannonStack = 31615u;
    private const uint AidP4WaveCannonProteanAOE = 31616u;
    private const uint AidP4WaveCannonVisualStart = 31617u;
    private const uint AidBlueScreen = 31611u;
    private const uint AidBlueScreenAOE = 31612u;
    private const uint AidBlueScreenFail = 31613u;

    // P5 Action IDs.
    private const uint AidP5SolarRayM = 33196u;
    private const uint AidP5SolarRayF = 33197u;
    private const uint AidP5SolarRayMSecond = 31489u;
    private const uint AidP5SolarRayFSecond = 31490u;
    private const uint AidRunMiDeltaVersion = 31624u;
    private const uint AidDeltaExplosion = 31482u;
    private const uint AidDeltaHyperPulseFirst = 31600u;
    private const uint AidDeltaHyperPulseRest = 31601u;
    private const uint AidDeltaOversampledWaveCannonR = 31638u;
    private const uint AidDeltaOversampledWaveCannonL = 31639u;
    private const uint AidSwivelCannonR = 31636u;
    private const uint AidSwivelCannonL = 31637u;
    private const uint AidHelloNearWorld = 31625u;
    private const uint AidHelloNearWorldJump = 31626u;
    private const uint AidHelloDistantWorld = 33040u;
    private const uint AidHelloDistantWorldJump = 33041u;
    private const uint AidRunMiSigmaVersion = 32788u;
    private const uint AidSigmaHyperPulse = 31602u;
    private const uint AidSigmaWaveCannon = 31603u;
    private const uint AidSigmaWaveCannonAOE = 31604u;
    private const uint AidStorageViolation2 = 31493u;
    private const uint AidRearLasersFirst = 31631u;
    private const uint AidRearLasersRest = 31632u;
    private const uint AidRunMiOmegaVersion = 32789u;
    private const uint AidOmegaDiffuseWaveCannonFront = 31643u;
    private const uint AidOmegaDiffuseWaveCannonSides = 31644u;
    private const uint AidOmegaDiffuseWaveCannonRepeatFront = 31607u;
    private const uint AidOmegaDiffuseWaveCannonRepeatSides = 31608u;
    private const uint AidOmegaDiffuseWaveCannonAOE = 31609u;
    private const uint AidOmegaBlaster = 32374u;
    private const uint AidOmegaBlasterAOE = 32373u;
    private const uint AidBlindFaith = 31623u;
    private const uint AidBlindFaithSuccess = 32626u;
    private const uint AidBlindFaithFail = 32627u;

    // P6 Action IDs.
    private const uint AidP6CosmoMemory = 31649u;
    private const uint AidFlashGale = 32223u;
    private const uint AidCosmoArrow = 31650u;
    private const uint AidCosmoArrowFirst = 31651u;
    private const uint AidCosmoArrowRest = 31652u;
    private const uint AidCosmoDive = 31654u;
    private const uint AidCosmoDiveTankbuster = 31655u;
    private const uint AidCosmoDiveStack = 31656u;
    private const uint AidUnlimitedWaveCannon = 31660u;
    private const uint AidP6WaveCannonExaflareFirst = 31661u;
    private const uint AidP6WaveCannonExaflareRest = 31662u;
    private const uint AidP6WaveCannonPuddle = 31663u;
    private const uint AidP6WaveCannonProtean = 31657u;
    private const uint AidP6WaveCannonWildCharge = 31658u;
    private const uint AidP6WaveCannonProteanAOE = 31659u;
    private const uint AidCosmoMeteor = 31664u;
    private const uint AidCosmoMeteorAOE = 31666u;
    private const uint AidCosmoMeteorSpread = 32699u;
    private const uint AidCosmoMeteorCometEnrage = 31669u;
    private const uint AidCosmoMeteorStack = 31667u;
    private const uint AidCosmoMeteorFlare = 31668u;
    private const uint AidMagicNumber = 31670u;
    private const uint AidRunMi = 31648u;

    // Status IDs (SID).
    private const uint SidMidGlitch = 3427u;
    private const uint SidRemoteGlitch = 3428u;
    private const uint SidSniperCannonFodder = 3425u;
    private const uint SidHighPoweredSniperCannonFodder = 3426u;
    private const uint SidInvincibility = 671u;
    private const uint SidOmegaF = 1675u;
    private const uint SidOmegaM = 3454u;
    private const uint SidPacketFilterM = 3499u;
    private const uint SidPacketFilterF = 3500u;
    private const uint SidHWPrepStack = 3436u;
    private const uint SidHWPrepDefamation = 3437u;
    private const uint SidHWPrepRedRot = 3438u;
    private const uint SidHWPrepBlueRot = 3439u;
    private const uint SidHWPrepLocalTether = 3503u;
    private const uint SidHWPrepRemoteTether = 3441u;
    private const uint SidHWRedRot = 3526u;
    private const uint SidHWBlueRot = 3429u;
    private const uint SidOversampledWaveCannonLoadingR = 3452u;
    private const uint SidOversampledWaveCannonLoadingL = 3453u;
    private const uint SidHelloNearWorld = 3442u;
    private const uint SidHelloDistantWorld = 3443u;
    private const uint SidQuickeningDynamis = 3444u;

    // Headmarker Icon IDs.
    private const uint IconWaveCannonKyrios = 23u;
    private const uint IconPartySynergyCircle = 416u;
    private const uint IconPartySynergyTriangle = 417u;
    private const uint IconPartySynergySquare = 418u;
    private const uint IconPartySynergyCross = 419u;
    private const uint IconSpotlight = 100u;
    private const uint IconOptimizedMeteor = 346u;
    private const uint IconRotateCW = 156u;
    private const uint IconRotateCCW = 157u;
    private const uint IconSigmaWaveCannon = 244u;

    // Tether IDs.
    private const uint TetherPartySynergy = 222u;
    private const uint TetherOptimizedBladedance = 84u;
    private const uint TetherHWPrepLocal = 200u;
    private const uint TetherHWPrepRemote = 201u;
    private const uint TetherHWLocal = 224u;
    private const uint TetherHWRemote = 225u;
    private const uint TetherSigmaHyperPulse = 17u;

    private static readonly string[] InlineSlotKeys =
    [
        "top_p1_inline_slot_0",
        "top_p1_inline_slot_1",
        "top_p1_inline_slot_2",
        "top_p1_inline_slot_3",
        "top_p1_inline_slot_4",
        "top_p1_inline_slot_5",
        "top_p1_inline_slot_6",
        "top_p1_inline_slot_7"
    ];

    private static readonly uint[] P6AddDataIds = [OidCosmoComet, OidCosmoMeteor];

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public TopEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadius))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadius));

        b.Oid(OidTower2, 1, isBoss: false);
        b.Oid(OidCosmoComet, 2, isBoss: false);
        b.Oid(OidCosmoMeteor, 3, isBoss: false);

        b.Status(SidInLine1, 10);
        b.Status(SidInLine2, 11);
        b.Status(SidInLine3, 12);
        b.Status(SidInLine4, 13);

        b.Action(AidMagicNumber, 20);
        b.Action(AidRunMi, 21);

        b.Transformer(new TopArenaRuleTransformer());
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private TopP2PartySynergyComponent? _p2PartySynergy;
    private TopP5OmegaComponent? _p5Omega;
    internal bool HasActiveDoubleAoe => (_p2PartySynergy?.HasActiveDoubleAoe ?? false) || (_p5Omega?.HasActiveDoubleAoe ?? false);
    internal bool IsP5OmegaActive => _p5Omega?.IsActive ?? false;

    private void RegisterComponents()
    {
        // 15 persistent components (well under DefaultInitialPoolCapacity=32).
        ActivatePersistentComponent(new TopP1ProgramLoopComponent(this));
        ActivatePersistentComponent(new TopP1PantokratorComponent(this));
        ActivatePersistentComponent(new TopP2SolarRayInvincibilityComponent(this));
        _p2PartySynergy = new TopP2PartySynergyComponent(this);
        ActivatePersistentComponent(_p2PartySynergy);
        ActivatePersistentComponent(new TopP2LimitlessSynergyComponent(this));
        ActivatePersistentComponent(new TopP3IntermissionComponent(this));
        ActivatePersistentComponent(new TopP3HelloWorldComponent(this));
        ActivatePersistentComponent(new TopP3OversampledWaveCannonComponent(this));
        ActivatePersistentComponent(new TopP4WaveCannonComponent(this));
        ActivatePersistentComponent(new TopP5NearDistantWorldComponent(this));
        ActivatePersistentComponent(new TopP5DeltaComponent(this));
        ActivatePersistentComponent(new TopP5SigmaComponent(this));
        _p5Omega = new TopP5OmegaComponent(this);
        ActivatePersistentComponent(_p5Omega);
        ActivatePersistentComponent(new TopP6CosmoArrowDiveComponent(this));
        ActivatePersistentComponent(new TopP6WaveCannonMeteorComponent(this));
    }

    private static Vector2 GetArenaCenter(in EncounterWorldView world) =>
        world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;

    private static byte InLineOrderFromStatus(uint statusId) => statusId switch
    {
        SidInLine1 => 1,
        SidInLine2 => 2,
        SidInLine3 => 3,
        SidInLine4 => 4,
        _ => 0
    };

    private static byte PartySynergyOrderFromIcon(uint iconId) => iconId switch
    {
        IconPartySynergyCross => 1,
        IconPartySynergySquare => 2,
        IconPartySynergyCircle => 3,
        IconPartySynergyTriangle => 4,
        _ => 0
    };

    private static int FindSlot(in EncounterWorldView world, ulong entityId)
    {
        if (entityId == 0UL)
            return -1;
        return world.TryFindPartySlot(entityId, out var slot) && (uint)slot < 8u ? slot : -1;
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

    private static void AddPendingIconOrder(ulong[] pendingIds, byte[] pendingOrders, ref int pendingCount, ulong targetId, byte order)
    {
        if (targetId == 0UL || order == 0)
            return;
        for (var i = 0; i < pendingCount; i++)
        {
            if (pendingIds[i] == targetId)
            {
                pendingOrders[i] = order;
                return;
            }
        }
        if (pendingCount < pendingIds.Length)
        {
            pendingIds[pendingCount] = targetId;
            pendingOrders[pendingCount] = order;
            pendingCount++;
        }
    }

    private static void FlushPendingIconMask(in EncounterWorldView world, ulong[] pendingIds, ref int pendingCount, ref PartyBitMask mask)
    {
        for (var i = pendingCount - 1; i >= 0; i--)
        {
            var slot = FindSlot(in world, pendingIds[i]);
            if ((uint)slot < 8u)
            {
                mask = mask.With(slot);
                pendingIds[i] = pendingIds[--pendingCount];
            }
        }
    }

    private static void FlushPendingIconOrders(in EncounterWorldView world, ulong[] pendingIds, byte[] pendingOrders, ref int pendingCount, byte[] orders)
    {
        for (var i = pendingCount - 1; i >= 0; i--)
        {
            var slot = FindSlot(in world, pendingIds[i]);
            if ((uint)slot < 8u)
            {
                orders[slot] = pendingOrders[i];
                pendingCount--;
                pendingIds[i] = pendingIds[pendingCount];
                pendingOrders[i] = pendingOrders[pendingCount];
            }
        }
    }

    private static Vector2 OrthoL(Vector2 v) => new(-v.Y, v.X);
    private static Vector2 OrthoR(Vector2 v) => new(v.Y, -v.X);

    private static int FindClosestPartySlot(in EncounterWorldView world, Vector2 origin, ulong excludeId, ulong excludeId2 = 0UL)
    {
        var bestSlot = -1;
        var bestDistSq = float.MaxValue;
        for (var i = 0; i < world.Party.Length; i++)
        {
            var m = world.Party[i];
            if (!m.IsAlive || m.EntityId == excludeId || (excludeId2 != 0UL && m.EntityId == excludeId2))
                continue;
            var d = Vector2.DistanceSquared(m.PosXZ, origin);
            if (d < bestDistSq)
            {
                bestDistSq = d;
                bestSlot = m.PartySlot >= 0 ? m.PartySlot : i;
            }
        }
        return bestSlot;
    }

    private static int FindFarthestPartySlot(in EncounterWorldView world, Vector2 origin, ulong excludeId, ulong excludeId2 = 0UL)
    {
        var bestSlot = -1;
        var bestDistSq = -1f;
        for (var i = 0; i < world.Party.Length; i++)
        {
            var m = world.Party[i];
            if (!m.IsAlive || m.EntityId == excludeId || (excludeId2 != 0UL && m.EntityId == excludeId2))
                continue;
            var d = Vector2.DistanceSquared(m.PosXZ, origin);
            if (d > bestDistSq)
            {
                bestDistSq = d;
                bestSlot = m.PartySlot >= 0 ? m.PartySlot : i;
            }
        }
        return bestSlot;
    }

    private static void SubmitCircleSpreadHazard(IMechanicSink sink, in EncounterWorldView world, in EncounterActor target, float radius, float startSec, float endSec, uint id, float dangerWeight = 1.2f, uint actionId = 0u)
    {
        var isSelf = target.EntityId == world.Player.EntityId;
        sink.SubmitHazard(HazardSpec.Circle(
            target.PosXZ,
            radius,
            startSec,
            endSec,
            certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
            ownerEntityId: target.EntityId,
            id: id,
            dangerWeight: dangerWeight,
            actionId: actionId));
    }

    private static void SubmitSuperliminalSteelRects(IMechanicSink sink, Vector2 origin, float facingRad, float startSec, float endSec, uint idBase, float dangerWeight = 1.6f)
    {
        // Matches BMR AOEShapeRect(40, 40, -4) on left and right flanks.
        var leftRot = MechanicsMath.NormalizeSignedAngle(facingRad + (MathF.PI * 0.5f));
        var rightRot = MechanicsMath.NormalizeSignedAngle(facingRad - (MathF.PI * 0.5f));
        sink.SubmitHazard(HazardSpec.Rect(origin + (MechanicsMath.DirectionFromFacing(leftRot) * 4f), leftRot, 36f, 40f, startSec, endSec, id: idBase, dangerWeight: dangerWeight, actionId: AidSuperliminalSteelL));
        sink.SubmitHazard(HazardSpec.Rect(origin + (MechanicsMath.DirectionFromFacing(rightRot) * 4f), rightRot, 36f, 40f, startSec, endSec, id: idBase + 1u, dangerWeight: dangerWeight, actionId: AidSuperliminalSteelR));
    }

    private static void SubmitHint(IMechanicSink sink, CombatHintKind kind, ulong sourceId, ulong targetId, uint actionId, float triggerAtSec, byte severity, string hintCode)
    {
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = kind,
            SourceEntityId = sourceId,
            TargetEntityId = targetId,
            TargetPartyMask = PartyBitMask.All8,
            ActionOrStatusId = actionId,
            TriggerAtSec = triggerAtSec,
            Severity = severity,
            HintCode = hintCode
        });
    }

    private static int ResolveRoleRank(PartyPosition pos, ReadOnlySpan<PartyPosition> order)
    {
        for (var i = 0; i < order.Length; i++)
        {
            if (order[i] == pos)
                return i;
        }
        return order.Length;
    }

    private static float ClockAngleFromNorth(Vector2 offset)
    {
        var ang = MathF.Atan2(offset.X, -offset.Y);
        return ang < 0f ? ang + (MathF.PI * 2f) : ang;
    }

    private static void ResolvePairPriorityPositions(
        in EncounterWorldView world,
        PartyBitMask pairMask,
        ReadOnlySpan<PartyPosition> order,
        out PartyPosition firstPref,
        out PartyPosition secondPref)
    {
        firstPref = PartyPosition.None;
        secondPref = PartyPosition.None;
        var firstRank = int.MaxValue;
        var secondRank = int.MaxValue;
        for (var s = 0; s < 8; s++)
        {
            if (!pairMask.Has(s) || !world.TryGetPartyMember(s, out var m) || m.PartyPosition == PartyPosition.None)
                continue;
            var rank = ResolveRoleRank(m.PartyPosition, order);
            if (rank < firstRank)
            {
                secondRank = firstRank;
                secondPref = firstPref;
                firstRank = rank;
                firstPref = m.PartyPosition;
            }
            else if (rank < secondRank)
            {
                secondRank = rank;
                secondPref = m.PartyPosition;
            }
        }
    }

    private static void FillStandardRoleOrder(bool useStandardMtSt, Span<PartyPosition> dest)
    {
        if (useStandardMtSt)
        {
            dest[0] = PartyPosition.MT;
            dest[1] = PartyPosition.ST;
            dest[2] = PartyPosition.H1;
            dest[3] = PartyPosition.H2;
            dest[4] = PartyPosition.D1;
            dest[5] = PartyPosition.D2;
            dest[6] = PartyPosition.D3;
            dest[7] = PartyPosition.D4;
        }
        else
        {
            dest[0] = PartyPosition.H1;
            dest[1] = PartyPosition.MT;
            dest[2] = PartyPosition.ST;
            dest[3] = PartyPosition.D1;
            dest[4] = PartyPosition.D2;
            dest[5] = PartyPosition.D3;
            dest[6] = PartyPosition.D4;
            dest[7] = PartyPosition.H2;
        }
    }

    private static void EmitGlitchBand(in EncounterWorldView world, IMechanicSink sink, float nowSec, byte glitch, ulong partnerEntityId, uint ruleId)
    {
        if (glitch == 0 || partnerEntityId == 0UL || !world.TryFindActorPosition(partnerEntityId, out var partnerPosXZ))
            return;
        var minDist = glitch == 1 ? 20f : 34f;
        var maxDist = glitch == 1 ? 26f : 50f;
        sink.SubmitCoupledBand(new CoupledBandSpec
        {
            RuleId = ruleId,
            Kind = CoupledBandKind.PairDistanceBand,
            PartnerEntityId = partnerEntityId,
            AnchorXZ = partnerPosXZ,
            MinDistanceYalms = minDist,
            MaxDistanceYalms = maxDist,
            StartSec = nowSec,
            EndSec = nowSec + 2.5f,
            Weight = 2.0f
        });
    }

    // -------------------------------------------------------------------------
    // 1. P1: Program Loop (preserved contract + RegisterOwnedIds)
    // -------------------------------------------------------------------------
    private sealed class TopP1ProgramLoopComponent : EncounterComponent
    {
        private const float TowerRadius = 3f;
        private const float PantokratorReserveDelaySec = 63f;

        private readonly byte[] _playerOrder = new byte[8];
        private readonly Vector2[] _towers = new Vector2[8];
        private readonly ulong[] _tetherEntityIds = new ulong[8];
        private readonly float[] _tetherStartSec = new float[8];
        private int _towerCount;
        private int _tetherCount;
        private float _looperStartSec;
        private float _nextWaveResolveSec;
        private bool _hasStartSec;
        private int _numTowersDone;
        private int _numTethersDone;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP1ProgramLoopComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_playerOrder, 0, _playerOrder.Length);
            Array.Clear(_towers, 0, _towers.Length);
            Array.Clear(_tetherEntityIds, 0, _tetherEntityIds.Length);
            Array.Clear(_tetherStartSec, 0, _tetherStartSec.Length);
            _towerCount = 0;
            _tetherCount = 0;
            _looperStartSec = 0f;
            _nextWaveResolveSec = 0f;
            _hasStartSec = false;
            _numTowersDone = 0;
            _numTethersDone = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidProgramLoop);
            sink.RegisterOwnedActionId(AidStorageViolation1);
            sink.RegisterOwnedActionId(AidStorageViolationObliteration);
            sink.RegisterOwnedActionId(AidBlaster);
            sink.RegisterOwnedActionId(AidBlasterRepeat);
            sink.RegisterOwnedActionId(AidBlasterLast);
            sink.RegisterOwnedActionId(AidBlasterAoe);
            sink.RegisterOwnedTetherId(TetherBlaster);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidProgramLoop)
            {
                _looperStartSec = nowSec;
                _hasStartSec = true;
                _nextWaveResolveSec = nowSec + 18f;
                RunState.SetFloat("top_p1_looper_start_sec", nowSec);
            }
            else if (cast.ActionId == AidBlaster)
            {
                if (!_hasStartSec)
                {
                    _looperStartSec = nowSec;
                    _hasStartSec = true;
                    RunState.SetFloat("top_p1_looper_start_sec", nowSec);
                }
                _nextWaveResolveSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.9f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var order = InLineOrderFromStatus(status.StatusId);
            if (order == 0)
                return;

            var slot = actor.PartySlot >= 0 ? actor.PartySlot : (actor.IsPlayer ? 0 : -1);
            if ((uint)slot < 8u)
            {
                _playerOrder[slot] = order;
                RunState.SetInt64(InlineSlotKeys[slot], order);
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidTower2 && _towerCount < _towers.Length)
                _towers[_towerCount++] = actor.PosXZ;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherBlaster)
                return;
            AddTether(source.EntityId, nowSec);
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherBlaster)
                return;
            RemoveTether(source.EntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidStorageViolation1 or AidStorageViolationObliteration)
            {
                _numTowersDone++;
                if ((_numTowersDone & 1) == 0)
                    _nextWaveResolveSec = nowSec + 9f;
            }
            else if (cast.ActionId == AidBlasterAoe)
            {
                _numTethersDone++;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < world.Statuses.Length; i++)
            {
                var st = world.Statuses[i];
                var order = InLineOrderFromStatus(st.StatusId);
                if (order != 0 && world.TryFindPartySlot(st.TargetEntityId, out var slot) && (uint)slot < 8u)
                    _playerOrder[slot] = order;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_hasStartSec)
                return;

            var nowSec = world.NowSec;
            var baseStart = _looperStartSec;

            // Reserve Sprint across phase boundary for Pantokrator (+63s).
            var reserveStart = baseStart + PantokratorReserveDelaySec;
            if (nowSec <= baseStart + 75f && reserveStart > nowSec + 1f)
            {
                sink.SubmitSprintWindow(new SprintWindowSpec
                {
                    WindowId = AidPantokrator,
                    Priority = SprintPriority.MandatoryHard,
                    StartSec = reserveStart,
                    EndSec = reserveStart + 10f,
                    MinDistanceYalms = 24f,
                    ReasonCode = "top_p1_pantokrator_reserve_63s"
                });
            }

            if ((_numTowersDone >= 8 && _numTethersDone >= 8) || nowSec > baseStart + 55f)
                return;

            var center = GetArenaCenter(in world);
            var roundIdx = Math.Clamp(_numTowersDone >> 1, 0, 3);
            var nextTowerOrder = (byte)(roundIdx + 1);
            var nextTetherOrder = (byte)(((roundIdx + 2) & 3) + 1);
            var resolveSec = _nextWaveResolveSec > nowSec ? _nextWaveResolveSec : nowSec + 6f;

            var towerEligible = BuildOrderMask(nextTowerOrder);
            var tetherEligible = BuildOrderMask(nextTetherOrder);
            var strategy = Module.ActiveStrategy;
            var looperOpt = strategy.GetOption("p1.looper_priority", "H1MTSTD1D2D3D4H2");
            var useStandard = string.Equals(looperOpt, "MTSTH1H2D1D2D3D4", StringComparison.OrdinalIgnoreCase);
            Span<PartyPosition> looperOrder = stackalloc PartyPosition[8];
            FillStandardRoleOrder(useStandard, looperOrder);
            ResolvePairPriorityPositions(in world, towerEligible, looperOrder, out var towerPref0, out var towerPref1);
            ResolvePairPriorityPositions(in world, tetherEligible, looperOrder, out var tetherPref0, out var tetherPref1);

            var startTowerIdx = Math.Min(_numTowersDone, Math.Max(0, _towerCount - 2));
            var activeTowers = Math.Min(2, Math.Max(0, _towerCount - startTowerIdx));

            // 1. Tower slots restricted to players with matching InLine order, sorted CW from North.
            Span<Vector2> orderedTowers = stackalloc Vector2[2];
            for (var i = 0; i < activeTowers; i++)
                orderedTowers[i] = _towers[startTowerIdx + i];
            if (activeTowers == 2)
            {
                var ang0 = ClockAngleFromNorth(orderedTowers[0] - center);
                var ang1 = ClockAngleFromNorth(orderedTowers[1] - center);
                var swap = strategy.PreferClockwise ? ang1 < ang0 : ang1 > ang0;
                if (swap)
                    (orderedTowers[0], orderedTowers[1]) = (orderedTowers[1], orderedTowers[0]);
            }

            if (activeTowers > 0)
            {
                var towerSlots = default(SlotCandidateBuffer8);
                for (var i = 0; i < activeTowers; i++)
                {
                    var towerPos = orderedTowers[i];
                    var pref = i == 0
                        ? (towerPref0 != PartyPosition.None ? towerPref0 : looperOrder[0])
                        : (towerPref1 != PartyPosition.None ? towerPref1 : looperOrder[1]);
                    towerSlots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = towerPos,
                        CoreRadiusYalms = TowerRadius,
                        PairGroupId = nextTowerOrder,
                        PreferredPosition = pref,
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true,
                        UptimeAffinity = i == 0 ? SlotUptimeAffinity.MeleeMaxUptime : SlotUptimeAffinity.CasterLowMove,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x7B0400u + (uint)((roundIdx * 4) + i),
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = towerPos,
                        RadiusYalms = TowerRadius,
                        Label = i == 0 ? "TWR-1" : "TWR-2",
                        ExpiresAtSec = resolveSec + 0.5f
                    });

                    var selfSlot = world.PlayerSlot;
                    var selfOrder = (uint)selfSlot < 8u ? _playerOrder[selfSlot] : (byte)0;
                    if (selfOrder != 0 && selfOrder != nextTowerOrder)
                        sink.SubmitHazard(HazardSpec.Circle(towerPos, TowerRadius, nowSec, resolveSec, id: 0x7B0410u + (uint)i, dangerWeight: 2.5f, actionId: AidProgramLoop));
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidProgramLoop,
                    StageIndex = (byte)roundIdx,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)activeTowers,
                    Slots = towerSlots,
                    ResolveAtSec = resolveSec,
                    AllowedPartyMask = towerEligible.Bits != 0UL ? towerEligible : PartyBitMask.All8,
                    IsSingleSoakerTowerSet = true
                });
            }

            // 2. Outer tether bait spots positioned orthogonal to active tower axis (stageIdx + 4 avoids colliding with towers).
            var tetherAxisRad = MathF.PI * 0.5f;
            if (activeTowers > 0)
            {
                var t0 = orderedTowers[0] - center;
                var towerAngle = MathF.Atan2(t0.X, t0.Y);
                var candA = MechanicsMath.NormalizeSignedAngle(towerAngle + (MathF.PI * 0.5f));
                var candB = MechanicsMath.NormalizeSignedAngle(towerAngle - (MathF.PI * 0.5f));
                tetherAxisRad = candA;
                if (activeTowers == 2)
                {
                    var t1 = orderedTowers[1] - center;
                    var a1 = MathF.Atan2(t1.X, t1.Y);
                    var sepA = MathF.Min(MathF.Abs(MechanicsMath.AngleDelta(candA, towerAngle)), MathF.Abs(MechanicsMath.AngleDelta(candA, a1)));
                    var sepB = MathF.Min(MathF.Abs(MechanicsMath.AngleDelta(candB, towerAngle)), MathF.Abs(MechanicsMath.AngleDelta(candB, a1)));
                    if (sepB > sepA)
                        tetherAxisRad = candB;
                }
            }
            else if (!strategy.PreferClockwise)
            {
                tetherAxisRad = -MathF.PI * 0.5f;
            }

            Span<Vector2> tetherPos = stackalloc Vector2[2];
            tetherPos[0] = center + (MechanicsMath.DirectionFromFacing(tetherAxisRad) * 18f);
            tetherPos[1] = center + (MechanicsMath.DirectionFromFacing(tetherAxisRad + MathF.PI) * 18f);
            var tAng0 = ClockAngleFromNorth(tetherPos[0] - center);
            var tAng1 = ClockAngleFromNorth(tetherPos[1] - center);
            if (strategy.PreferClockwise ? tAng1 < tAng0 : tAng1 > tAng0)
                (tetherPos[0], tetherPos[1]) = (tetherPos[1], tetherPos[0]);

            var tetherSlots = default(SlotCandidateBuffer8);
            for (var k = 0; k < 2; k++)
            {
                var tPref = k == 0
                    ? (tetherPref0 != PartyPosition.None ? tetherPref0 : looperOrder[0])
                    : (tetherPref1 != PartyPosition.None ? tetherPref1 : looperOrder[1]);
                tetherSlots[k] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)k,
                    AnchorXZ = tetherPos[k],
                    CoreRadiusYalms = 1.5f,
                    PairGroupId = nextTetherOrder,
                    PreferredPosition = tPref,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true,
                    UptimeAffinity = k == 0 ? SlotUptimeAffinity.OuterBait : SlotUptimeAffinity.RangedFlex,
                    MinSoakers = 1,
                    MaxSoakers = 1
                };
            }

            if (tetherEligible.Bits != 0UL || activeTowers > 0)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidBlaster,
                    StageIndex = (byte)(roundIdx + 4),
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = 2,
                    Slots = tetherSlots,
                    ResolveAtSec = resolveSec,
                    AllowedPartyMask = tetherEligible.Bits != 0UL ? tetherEligible : PartyBitMask.All8
                });
            }

            // 3. Active blaster tether 15y danger circles around non-self holders.
            for (var i = 0; i < _tetherCount; i++)
            {
                if (!world.TryFindActor(_tetherEntityIds[i], out var holder) || !holder.IsAlive)
                    continue;
                if (holder.EntityId == world.Player.EntityId)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(holder.PosXZ, 15f, nowSec, resolveSec, HazardCertainty.AllyOwnedDynamic, holder.EntityId, 0x7B0A00u + (uint)i, 2.2f, actionId: AidBlasterRepeat));
            }
        }

        private void AddTether(ulong entityId, float nowSec)
        {
            if (entityId == 0UL)
                return;
            for (var i = 0; i < _tetherCount; i++)
            {
                if (_tetherEntityIds[i] == entityId)
                    return;
            }
            if (_tetherCount < _tetherEntityIds.Length)
            {
                _tetherEntityIds[_tetherCount] = entityId;
                _tetherStartSec[_tetherCount] = nowSec;
                _tetherCount++;
            }
        }

        private void RemoveTether(ulong entityId)
        {
            for (var i = _tetherCount - 1; i >= 0; i--)
            {
                if (_tetherEntityIds[i] == entityId)
                {
                    _tetherCount--;
                    _tetherEntityIds[i] = _tetherEntityIds[_tetherCount];
                    _tetherStartSec[i] = _tetherStartSec[_tetherCount];
                    return;
                }
            }
        }

        private PartyBitMask BuildOrderMask(byte order)
        {
            var mask = PartyBitMask.Empty;
            for (var s = 0; s < 8; s++)
            {
                if (_playerOrder[s] == order)
                    mask = mask.With(s);
            }
            return mask;
        }
    }

    // -------------------------------------------------------------------------
    // 2. P1: Pantokrator + Wave Cannon Kyrios + Atomic Ray
    // -------------------------------------------------------------------------
    private sealed class TopP1PantokratorComponent : EncounterComponent
    {
        private struct ActiveCast
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
        }

        private readonly ActiveCast[] _ballistics = new ActiveCast[16];
        private int _ballisticCount;
        private readonly ActiveCast[] _flames = new ActiveCast[12];
        private int _flameCount;
        private readonly byte[] _order = new byte[8];
        private bool _active;
        private float _startSec;
        private int _numSpreadsDone;
        private int _numStacksDone;
        private bool _waveCannonActive;
        private float _waveCannonEndSec;
        private PartyBitMask _kyriosIconMask;
        private readonly ulong[] _kyriosIconPendingIds = new ulong[8];
        private int _kyriosIconPendingCount;
        private float _kyriosIconEndSec;
        private float _atomicRayEndSec;
        private ulong _atomicRaySource;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP1PantokratorComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _ballisticCount = 0;
            _flameCount = 0;
            Array.Clear(_order, 0, _order.Length);
            _active = false;
            _startSec = 0f;
            _numSpreadsDone = 0;
            _numStacksDone = 0;
            _waveCannonActive = false;
            _waveCannonEndSec = 0f;
            _kyriosIconMask = PartyBitMask.Empty;
            _kyriosIconPendingCount = 0;
            _kyriosIconEndSec = 0f;
            _atomicRayEndSec = 0f;
            _atomicRaySource = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPantokrator);
            sink.RegisterOwnedActionId(AidBallisticImpact);
            sink.RegisterOwnedActionId(AidFlameThrowerFirst);
            sink.RegisterOwnedActionId(AidFlameThrowerRest);
            sink.RegisterOwnedActionId(AidGuidedMissileKyrios);
            sink.RegisterOwnedActionId(AidCondensedWaveCannonKyrios);
            sink.RegisterOwnedActionId(AidDiffuseWaveCannonKyrios);
            sink.RegisterOwnedActionId(AidWaveCannonKyrios);
            sink.RegisterOwnedActionId(AidAtomicRay);
            sink.RegisterOwnedHeadmarkerId(IconWaveCannonKyrios);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var o = InLineOrderFromStatus(status.StatusId);
            if (o != 0)
            {
                var slot = actor.PartySlot >= 0 ? actor.PartySlot : (actor.IsPlayer ? 0 : -1);
                if ((uint)slot < 8u)
                    _order[slot] = o;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            switch (cast.ActionId)
            {
                case AidPantokrator:
                    _active = true;
                    _startSec = nowSec;
                    _numSpreadsDone = 0;
                    _numStacksDone = 0;
                    break;
                case AidBallisticImpact:
                    if (_ballisticCount < _ballistics.Length)
                    {
                        _ballistics[_ballisticCount++] = new ActiveCast
                        {
                            CasterId = caster.EntityId,
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            StartSec = nowSec,
                            EndSec = end,
                            ActionId = cast.ActionId
                        };
                    }
                    break;
                case AidFlameThrowerFirst:
                case AidFlameThrowerRest:
                    if (_flameCount < _flames.Length)
                    {
                        _flames[_flameCount++] = new ActiveCast
                        {
                            CasterId = caster.EntityId,
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            StartSec = nowSec,
                            EndSec = end,
                            ActionId = cast.ActionId
                        };
                    }
                    break;
                case AidAtomicRay:
                    _atomicRaySource = caster.EntityId;
                    _atomicRayEndSec = end;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidBallisticImpact:
                    RemoveByCaster(_ballistics, ref _ballisticCount, caster.EntityId);
                    break;
                case AidFlameThrowerFirst:
                case AidFlameThrowerRest:
                    RemoveByCaster(_flames, ref _flameCount, caster.EntityId);
                    break;
                case AidAtomicRay:
                    _atomicRayEndSec = 0f;
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconWaveCannonKyrios)
                return;
            _waveCannonActive = true;
            _waveCannonEndSec = nowSec + 10f;
            _kyriosIconEndSec = nowSec + 5.5f;
            if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                AddPendingIconTarget(_kyriosIconPendingIds, ref _kyriosIconPendingCount, targetEntityId);
            else if ((uint)actor.PartySlot < 8u)
                _kyriosIconMask = _kyriosIconMask.With(actor.PartySlot);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidGuidedMissileKyrios:
                    _numSpreadsDone++;
                    break;
                case AidCondensedWaveCannonKyrios:
                    _numStacksDone++;
                    break;
                case AidDiffuseWaveCannonKyrios:
                    _waveCannonActive = true;
                    _waveCannonEndSec = nowSec + 4f;
                    break;
                case AidWaveCannonKyrios:
                    _kyriosIconMask = PartyBitMask.Empty;
                    _kyriosIconEndSec = 0f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            PruneExpired(_ballistics, ref _ballisticCount, world.NowSec);
            PruneExpired(_flames, ref _flameCount, world.NowSec);
            if (_active && ((_numSpreadsDone >= 8 && _numStacksDone >= 8) || world.NowSec > _startSec + 48f))
                _active = false;
            if (_waveCannonActive && world.NowSec > _waveCannonEndSec)
                _waveCannonActive = false;
            if ((_kyriosIconMask.Bits != 0UL || _kyriosIconPendingCount > 0) && world.NowSec > _kyriosIconEndSec)
            {
                _kyriosIconMask = PartyBitMask.Empty;
                _kyriosIconPendingCount = 0;
            }
            if (_kyriosIconPendingCount > 0)
                FlushPendingIconMask(in world, _kyriosIconPendingIds, ref _kyriosIconPendingCount, ref _kyriosIconMask);
            for (var i = 0; i < world.Statuses.Length; i++)
            {
                var st = world.Statuses[i];
                var o = InLineOrderFromStatus(st.StatusId);
                if (o != 0 && world.TryFindPartySlot(st.TargetEntityId, out var slot) && (uint)slot < 8u)
                    _order[slot] = o;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            for (var i = 0; i < _ballisticCount; i++)
            {
                var b = _ballistics[i];
                sink.SubmitHazard(HazardSpec.Circle(b.OriginXZ, 5f, b.StartSec, b.EndSec, id: AidBallisticImpact * 16u + (uint)i, dangerWeight: 1.8f, actionId: AidBallisticImpact));
            }
            for (var i = 0; i < _flameCount; i++)
            {
                var f = _flames[i];
                sink.SubmitHazard(HazardSpec.Cone(f.OriginXZ, f.FacingRad, 65f, MathF.PI / 6f, f.StartSec, f.EndSec, id: AidFlameThrowerFirst * 16u + (uint)i, dangerWeight: 2.0f, actionId: AidFlameThrowerFirst));
            }

            if (_active && world.HasPrimaryBoss)
            {
                var spreadOrder = _numSpreadsDone < 8 ? (byte)((_numSpreadsDone >> 1) + 1) : (byte)0;
                var stackOrder = _numStacksDone < 8 ? (byte)((_numStacksDone >> 1) + (_numStacksDone < 4 ? 3 : -1)) : (byte)0;
                var bossPos = world.PrimaryBoss.PosXZ;
                var resolve = nowSec + 3f;
                var spreadMask = PartyBitMask.Empty;
                Span<ulong> stackIds = stackalloc ulong[4];
                Span<Vector2> stackPos = stackalloc Vector2[4];
                Span<PartyPosition> stackPartyPos = stackalloc PartyPosition[4];
                Span<int> stackSlots = stackalloc int[4];
                var stackCount = 0;
                var selfStackIdx = -1;

                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    var s = m.PartySlot >= 0 ? m.PartySlot : i;
                    if ((uint)s >= 8u || !m.IsAlive)
                        continue;
                    var o = _order[s];
                    if (o == spreadOrder)
                    {
                        spreadMask = spreadMask.With(s);
                        if (m.EntityId != world.Player.EntityId)
                            SubmitCircleSpreadHazard(sink, in world, in m, 5f, nowSec, resolve, AidGuidedMissileKyrios * 16u + (uint)s, 1.6f, actionId: AidGuidedMissileKyrios);
                    }
                    else if (o == stackOrder && stackCount < 4)
                    {
                        if (m.EntityId == world.Player.EntityId)
                            selfStackIdx = stackCount;
                        stackIds[stackCount] = m.EntityId;
                        stackPos[stackCount] = m.PosXZ;
                        stackPartyPos[stackCount] = m.PartyPosition;
                        stackSlots[stackCount] = s;
                        stackCount++;
                    }
                }

                if (stackCount > 0)
                {
                    var selfSlot = world.PlayerSlot;
                    var selfIsSpread = (uint)selfSlot < 8u && spreadMask.Has(selfSlot);
                    var stackAllowedMask = PartyBitMask.All8 & ~spreadMask;

                    if (selfIsSpread)
                    {
                        for (var v = 0; v < stackCount; v++)
                        {
                            var dir = MechanicsMath.FacingBetween(bossPos, stackPos[v]);
                            sink.SubmitHazard(HazardSpec.Rect(
                                bossPos, dir, 50f, 3f, nowSec, resolve,
                                certainty: HazardCertainty.DeterministicStatic,
                                ownerEntityId: stackIds[v],
                                id: AidCondensedWaveCannonKyrios * 16u + (uint)stackSlots[v],
                                dangerWeight: 2.0f,
                                targetPartyMask: spreadMask,
                                actionId: AidCondensedWaveCannonKyrios));
                        }
                    }
                    else if (selfStackIdx >= 0)
                    {
                        for (var v = 0; v < stackCount; v++)
                        {
                            if (v == selfStackIdx)
                                continue;
                            var dir = MechanicsMath.FacingBetween(bossPos, stackPos[v]);
                            sink.SubmitHazard(HazardSpec.Rect(
                                bossPos, dir, 50f, 3f, nowSec, resolve,
                                certainty: HazardCertainty.DeterministicStatic,
                                ownerEntityId: stackIds[v],
                                id: AidCondensedWaveCannonKyrios * 16u + (uint)stackSlots[v],
                                dangerWeight: 2.0f,
                                actionId: AidCondensedWaveCannonKyrios));
                        }

                        var selfAllowedGroup = PartyGroupHelper.TryResolveCarrierGroupMask(
                            PartyGroupingMode.Auto, stackPartyPos[..stackCount], selfStackIdx, out var selfGm)
                            ? selfGm
                            : PartyPositionMask.All;
                        if (StackGatherHelper.TryResolveSelfLineStackTarget(
                                in world,
                                bossPos,
                                3f,
                                50f,
                                out var gatherCenter,
                                out var minAlong,
                                forbiddenPlayers: spreadMask,
                                excludedEntityIds: stackIds[..stackCount],
                                allowedPositions: selfAllowedGroup))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.LineStack,
                                OriginXZ = bossPos,
                                TargetXZ = gatherCenter,
                                RadiusYalms = 3f,
                                LengthYalms = 50f,
                                MinAlongYalms = minAlong,
                                TargetEntityId = 0UL,
                                TargetPartyMask = stackAllowedMask,
                                Weight = 5f,
                                StartSec = nowSec,
                                EndSec = resolve,
                                IsMandatory = true
                            });
                        }
                    }
                    else
                    {
                        var chosenIdx = 0;
                        if (stackCount >= 2)
                        {
                            chosenIdx = -1;
                            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                                ? world.Player.PartyPosition.ToMask()
                                : PartyPositionMask.None;
                            for (var v = 0; v < stackCount; v++)
                            {
                                if (PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.Auto, stackPartyPos[..stackCount], v, out var gm)
                                    && selfPosBit != PartyPositionMask.None
                                    && (gm & selfPosBit) != PartyPositionMask.None)
                                {
                                    chosenIdx = v;
                                    break;
                                }
                            }
                            if (chosenIdx < 0)
                            {
                                chosenIdx = 0;
                                var bestDistSq = Vector2.DistanceSquared(world.Player.PosXZ, stackPos[0]);
                                for (var v = 1; v < stackCount; v++)
                                {
                                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, stackPos[v]);
                                    if (dSq < bestDistSq)
                                    {
                                        bestDistSq = dSq;
                                        chosenIdx = v;
                                    }
                                }
                            }
                            for (var v = 0; v < stackCount; v++)
                            {
                                if (v == chosenIdx)
                                    continue;
                                var dir = MechanicsMath.FacingBetween(bossPos, stackPos[v]);
                                sink.SubmitHazard(HazardSpec.Rect(
                                    bossPos, dir, 50f, 3f, nowSec, resolve,
                                    certainty: HazardCertainty.DeterministicStatic,
                                    ownerEntityId: stackIds[v],
                                    id: AidCondensedWaveCannonKyrios * 16u + (uint)stackSlots[v],
                                    dangerWeight: 2.0f,
                                    actionId: AidCondensedWaveCannonKyrios));
                            }
                        }

                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.LineStack,
                            OriginXZ = bossPos,
                            TargetXZ = stackPos[chosenIdx],
                            RadiusYalms = 3f,
                            LengthYalms = 50f,
                            MinAlongYalms = 1.5f,
                            TargetEntityId = stackIds[chosenIdx],
                            TargetPartyMask = stackAllowedMask,
                            Weight = 5f,
                            StartSec = nowSec,
                            EndSec = resolve,
                            IsMandatory = true
                        });
                    }
                }
            }

            if (_waveCannonActive && world.HasPrimaryBoss)
            {
                var bossPos = world.PrimaryBoss.PosXZ;
                var center = GetArenaCenter(in world);
                var far1 = FindFarthestPartySlot(in world, center, 0UL);
                var far2 = far1 >= 0 && world.TryGetPartyMember(far1, out var f1m) ? FindFarthestPartySlot(in world, center, f1m.EntityId) : -1;
                if (far1 >= 0 && world.TryGetPartyMember(far1, out var t1))
                {
                    var ang1 = MechanicsMath.FacingBetween(bossPos, t1.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(bossPos, ang1, 60f, MathF.PI / 3f, nowSec, _waveCannonEndSec, HazardCertainty.AllyOwnedDynamic, t1.EntityId, AidDiffuseWaveCannonKyrios * 16u, 2.0f, actionId: AidDiffuseWaveCannonKyrios));
                }
                if (far2 >= 0 && world.TryGetPartyMember(far2, out var t2))
                {
                    var ang2 = MechanicsMath.FacingBetween(bossPos, t2.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(bossPos, ang2, 60f, MathF.PI / 3f, nowSec, _waveCannonEndSec, HazardCertainty.AllyOwnedDynamic, t2.EntityId, AidDiffuseWaveCannonKyrios * 16u + 1u, 2.0f, actionId: AidDiffuseWaveCannonKyrios));
                }
            }

            if (_kyriosIconMask.Bits != 0UL && world.HasPrimaryBoss)
            {
                var bossPos = world.PrimaryBoss.PosXZ;
                for (var s = 0; s < 8; s++)
                {
                    if (!_kyriosIconMask.Has(s) || !world.TryGetPartyMember(s, out var m) || !m.IsAlive || m.EntityId == world.Player.EntityId)
                        continue;
                    var ang = MechanicsMath.FacingBetween(bossPos, m.PosXZ);
                    sink.SubmitHazard(HazardSpec.Rect(bossPos, ang, 50f, 3f, nowSec, _kyriosIconEndSec, certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: m.EntityId, id: AidWaveCannonKyrios * 16u + (uint)s, dangerWeight: 1.5f, actionId: AidWaveCannonKyrios));
                }
            }

            if (_atomicRayEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _atomicRaySource, 0UL, AidAtomicRay, _atomicRayEndSec, 5, "top_p1_atomic_ray_enrage");
        }

        private static void RemoveByCaster(ActiveCast[] arr, ref int count, ulong casterId)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (arr[i].CasterId == casterId)
                    arr[i] = arr[--count];
            }
        }

        private static void PruneExpired(ActiveCast[] arr, ref int count, float nowSec)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (nowSec > arr[i].EndSec + 0.25f)
                    arr[i] = arr[--count];
            }
        }
    }

    // -------------------------------------------------------------------------
    // 3. P2/P5: Solar Ray Tankbusters + Omega-M Invincibility
    // -------------------------------------------------------------------------
    private sealed class TopP2SolarRayInvincibilityComponent : EncounterComponent
    {
        private struct TankBuster
        {
            public ulong SourceId;
            public ulong TargetId;
            public uint ActionId;
            public float StartSec;
            public float EndSec;
            public bool ExpectSecondHit;
        }

        private readonly TankBuster[] _busters = new TankBuster[4];
        private int _count;
        private readonly ulong[] _omegaFIds = new ulong[4];
        private int _omegaFCount;
        private readonly ulong[] _omegaMIds = new ulong[4];
        private int _omegaMCount;
        private readonly byte[] _packetFilter = new byte[8]; // 0=none, 1=PacketFilterM (forbid M), 2=PacketFilterF (forbid F)

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP2SolarRayInvincibilityComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _omegaFCount = 0;
            _omegaMCount = 0;
            Array.Clear(_packetFilter, 0, _packetFilter.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFirewallM);
            sink.RegisterOwnedActionId(AidFirewallF);
            sink.RegisterOwnedActionId(AidSolarRayM);
            sink.RegisterOwnedActionId(AidSolarRayF);
            sink.RegisterOwnedActionId(AidP5SolarRayM);
            sink.RegisterOwnedActionId(AidP5SolarRayF);
            sink.RegisterOwnedActionId(AidP5SolarRayMSecond);
            sink.RegisterOwnedActionId(AidP5SolarRayFSecond);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            switch (status.StatusId)
            {
                case SidOmegaF:
                    AddEntityId(_omegaFIds, ref _omegaFCount, actor.EntityId);
                    break;
                case SidOmegaM:
                    AddEntityId(_omegaMIds, ref _omegaMCount, actor.EntityId);
                    break;
                case SidPacketFilterM:
                    if ((uint)actor.PartySlot < 8u)
                        _packetFilter[actor.PartySlot] = 1;
                    break;
                case SidPacketFilterF:
                    if ((uint)actor.PartySlot < 8u)
                        _packetFilter[actor.PartySlot] = 2;
                    break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            switch (status.StatusId)
            {
                case SidOmegaF:
                    RemoveEntityId(_omegaFIds, ref _omegaFCount, actor.EntityId);
                    break;
                case SidOmegaM:
                    RemoveEntityId(_omegaMIds, ref _omegaMCount, actor.EntityId);
                    break;
                case SidPacketFilterM:
                case SidPacketFilterF:
                    if ((uint)actor.PartySlot < 8u)
                        _packetFilter[actor.PartySlot] = 0;
                    break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidSolarRayM or AidSolarRayF or AidP5SolarRayM or AidP5SolarRayF))
                return;
            var isP5 = cast.ActionId is AidP5SolarRayM or AidP5SolarRayF;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            for (var i = 0; i < _count; i++)
            {
                if (_busters[i].SourceId == caster.EntityId)
                {
                    _busters[i].TargetId = cast.TargetEntityId;
                    _busters[i].ActionId = cast.ActionId;
                    _busters[i].StartSec = nowSec;
                    _busters[i].EndSec = end;
                    _busters[i].ExpectSecondHit = isP5;
                    return;
                }
            }
            if (_count < _busters.Length)
            {
                _busters[_count++] = new TankBuster
                {
                    SourceId = caster.EntityId,
                    TargetId = cast.TargetEntityId,
                    ActionId = cast.ActionId,
                    StartSec = nowSec,
                    EndSec = end,
                    ExpectSecondHit = isP5
                };
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidP5SolarRayMSecond or AidP5SolarRayFSecond)
            {
                RemoveBySource(caster.EntityId);
                return;
            }
            if (cast.ActionId is not (AidSolarRayM or AidSolarRayF or AidP5SolarRayM or AidP5SolarRayF))
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_busters[i].SourceId != caster.EntityId)
                    continue;
                if (_busters[i].ExpectSecondHit)
                {
                    _busters[i].ExpectSecondHit = false;
                    _busters[i].TargetId = caster.TargetId != 0UL ? caster.TargetId : _busters[i].TargetId;
                    _busters[i].StartSec = nowSec;
                    _busters[i].EndSec = nowSec + 3.2f;
                }
                else
                {
                    _busters[i] = _busters[--_count];
                }
                return;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _busters[i].EndSec + 0.35f)
                    _busters[i] = _busters[--_count];
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                var b = _busters[i];
                SubmitHint(sink, CombatHintKind.TankBuster, b.SourceId, b.TargetId, b.ActionId, b.EndSec, 4, "top_solar_ray");
                if (b.ExpectSecondHit)
                    SubmitHint(sink, CombatHintKind.TankSwap, b.SourceId, b.TargetId, b.ActionId, b.EndSec, 4, "top_p5_solar_ray_swap");
                if (world.TryFindActor(b.TargetId, out var target) && target.IsAlive && target.EntityId != world.Player.EntityId)
                    SubmitCircleSpreadHazard(sink, in world, in target, 5f, b.StartSec, b.EndSec, b.ActionId * 8u + (uint)i, 2.0f, actionId: b.ActionId);
            }

            // Suppress Omega-M when holding Invincibility (SID 671) and track Firewall PacketFilterM/F.
            byte selfFilter = (uint)world.PlayerSlot < 8u ? _packetFilter[world.PlayerSlot] : (byte)0;
            for (var i = 0; i < world.Statuses.Length; i++)
            {
                var st = world.Statuses[i];
                if (st.TargetEntityId == 0UL)
                    continue;
                if (st.StatusId == SidInvincibility && world.TryFindActor(st.TargetEntityId, out var actor) && actor.DataId == OidOmegaM)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = OidOmegaM,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = 100,
                        ReasonCode = "top_p2_omegam_invincible"
                    });
                }
                else if (st.StatusId == SidOmegaF)
                {
                    AddEntityId(_omegaFIds, ref _omegaFCount, st.TargetEntityId);
                }
                else if (st.StatusId == SidOmegaM)
                {
                    AddEntityId(_omegaMIds, ref _omegaMCount, st.TargetEntityId);
                }
                else if (st.TargetEntityId == world.Player.EntityId)
                {
                    if (st.StatusId == SidPacketFilterM)
                        selfFilter = 1;
                    else if (st.StatusId == SidPacketFilterF)
                        selfFilter = 2;
                }
            }

            if (selfFilter == 1)
            {
                for (var i = 0; i < _omegaMCount; i++)
                {
                    if (world.TryFindActor(_omegaMIds[i], out var targetM) && targetM.IsAlive)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = targetM.EntityId,
                            DataId = targetM.DataId,
                            Kind = PriorityTargetKind.Forbidden,
                            Priority = 95,
                            ReasonCode = "top_p2_packet_filter_m"
                        });
                    }
                }
            }
            else if (selfFilter == 2)
            {
                for (var i = 0; i < _omegaFCount; i++)
                {
                    if (world.TryFindActor(_omegaFIds[i], out var targetF) && targetF.IsAlive)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = targetF.EntityId,
                            DataId = targetF.DataId,
                            Kind = PriorityTargetKind.Forbidden,
                            Priority = 95,
                            ReasonCode = "top_p2_packet_filter_f"
                        });
                    }
                }
            }
        }

        private static void AddEntityId(ulong[] ids, ref int count, ulong entityId)
        {
            if (entityId == 0UL)
                return;
            for (var i = 0; i < count; i++)
            {
                if (ids[i] == entityId)
                    return;
            }
            if (count < ids.Length)
                ids[count++] = entityId;
        }

        private static void RemoveEntityId(ulong[] ids, ref int count, ulong entityId)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (ids[i] == entityId)
                {
                    ids[i] = ids[--count];
                    return;
                }
            }
        }

        private void RemoveBySource(ulong sourceId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_busters[i].SourceId == sourceId)
                    _busters[i] = _busters[--_count];
            }
        }
    }

    // -------------------------------------------------------------------------
    // 4. P2: Party Synergy (Glitch + Double AOE + Optical Laser + Discharger + Spotlight)
    // -------------------------------------------------------------------------
    private sealed class TopP2PartySynergyComponent : EncounterComponent
    {
        private struct PendingAoe
        {
            public ulong CasterId;
            public byte Kind; // 1=Donut10-40, 2=Circle10, 3=LeftRight, 4=Cross
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly byte[] _order = new byte[8];
        private readonly int[] _partnerSlot = new int[8];
        private readonly ulong[] _tetherPartnerEntityId = new ulong[8];
        private readonly PendingAoe[] _doubleAoes = new PendingAoe[8];
        private int _doubleAoeCount;
        internal bool HasActiveDoubleAoe => _doubleAoeCount > 0;
        private readonly Vector2[] _ebSources = new Vector2[4];
        private int _ebSourceCount;
        private bool _active;
        private float _startSec;
        private byte _glitch; // 0=unknown, 1=mid(20-26), 2=remote(34-50)
        private float _laserStartSec;
        private float _laserEndSec;
        private Vector2 _laserOrigin;
        private float _laserFacing;
        private bool _laserActive;
        private bool _laserFired;
        private float _fireEndSec;
        private float _dischargerStartSec;
        private float _dischargerEndSec;
        private float _eb2StartSec;
        private float _eb2EndSec;
        private PartyBitMask _spotlightMask;
        private readonly ulong[] _orderPendingIds = new ulong[8];
        private readonly byte[] _orderPendingVals = new byte[8];
        private int _orderPendingCount;
        private readonly ulong[] _spotlightPendingIds = new ulong[4];
        private int _spotlightPendingCount;
        private float _spotlightEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP2PartySynergyComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_order, 0, _order.Length);
            for (var i = 0; i < 8; i++) _partnerSlot[i] = -1;
            Array.Clear(_tetherPartnerEntityId, 0, _tetherPartnerEntityId.Length);
            _doubleAoeCount = 0;
            _ebSourceCount = 0;
            _active = false;
            _startSec = 0f;
            _glitch = 0;
            _laserActive = false;
            _laserFired = false;
            _fireEndSec = 0f;
            _dischargerStartSec = 0f;
            _dischargerEndSec = 0f;
            _eb2StartSec = 0f;
            _eb2EndSec = 0f;
            _spotlightMask = PartyBitMask.Empty;
            _orderPendingCount = 0;
            _spotlightPendingCount = 0;
            _spotlightEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPartySynergyM);
            sink.RegisterOwnedActionId(AidPartySynergyF);
            sink.RegisterOwnedActionId(AidBeyondStrength);
            sink.RegisterOwnedActionId(AidEfficientBladework);
            sink.RegisterOwnedActionId(AidSuperliminalSteel);
            sink.RegisterOwnedActionId(AidSuperliminalSteelL);
            sink.RegisterOwnedActionId(AidSuperliminalSteelR);
            sink.RegisterOwnedActionId(AidOptimizedBlizzard);
            sink.RegisterOwnedActionId(AidOptimizedFire);
            sink.RegisterOwnedActionId(AidOpticalLaser);
            sink.RegisterOwnedActionId(AidDischarger);
            sink.RegisterOwnedActionId(AidSpotlight);
            sink.RegisterOwnedHeadmarkerId(IconPartySynergyCircle);
            sink.RegisterOwnedHeadmarkerId(IconPartySynergyTriangle);
            sink.RegisterOwnedHeadmarkerId(IconPartySynergySquare);
            sink.RegisterOwnedHeadmarkerId(IconPartySynergyCross);
            sink.RegisterOwnedHeadmarkerId(IconSpotlight);
            sink.RegisterOwnedTetherId(TetherPartySynergy);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidMidGlitch)
                _glitch = 1;
            else if (status.StatusId == SidRemoteGlitch)
                _glitch = 2;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherPartySynergy)
                return;
            var s1 = source.PartySlot;
            if ((uint)s1 < 8u)
                _tetherPartnerEntityId[s1] = tether.TargetEntityId;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var o = PartySynergyOrderFromIcon(iconId);
            if (o != 0)
            {
                if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                    AddPendingIconOrder(_orderPendingIds, _orderPendingVals, ref _orderPendingCount, targetEntityId, o);
                else if ((uint)actor.PartySlot < 8u)
                    _order[actor.PartySlot] = o;
            }
            else if (iconId == IconSpotlight)
            {
                if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                    AddPendingIconTarget(_spotlightPendingIds, ref _spotlightPendingCount, targetEntityId);
                else if ((uint)actor.PartySlot < 8u)
                    _spotlightMask = _spotlightMask.With(actor.PartySlot);
                _spotlightEndSec = nowSec + 11f;
            }
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId != PateShow)
                return;

            if (actor.DataId == OidOmegaMHelper && _doubleAoeCount < _doubleAoes.Length)
            {
                var kind = (byte)(actor.ModelState == 4 ? 1 : 2);
                _doubleAoes[_doubleAoeCount++] = new PendingAoe
                {
                    CasterId = actor.EntityId,
                    Kind = kind,
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    StartSec = nowSec,
                    EndSec = nowSec + 5.1f
                };
                if (_ebSourceCount < _ebSources.Length)
                    _ebSources[_ebSourceCount++] = actor.PosXZ;
            }
            else if (actor.DataId == OidOmegaFHelper && _doubleAoeCount < _doubleAoes.Length)
            {
                var kind = (byte)(actor.ModelState == 4 ? 3 : 4);
                _doubleAoes[_doubleAoeCount++] = new PendingAoe
                {
                    CasterId = actor.EntityId,
                    Kind = kind,
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    StartSec = nowSec,
                    EndSec = nowSec + 5.1f
                };
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (_active && !_laserFired && actor.DataId == OidOpticalUnit)
            {
                _laserActive = true;
                _laserOrigin = actor.PosXZ;
                _laserFacing = actor.FacingRad;
                _laserStartSec = nowSec;
                _laserEndSec = nowSec + 10.0f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.5f;
            switch (cast.ActionId)
            {
                case AidPartySynergyM:
                case AidPartySynergyF:
                    _active = true;
                    _startSec = nowSec;
                    _doubleAoeCount = 0;
                    _ebSourceCount = 0;
                    _laserActive = false;
                    _laserFired = false;
                    _fireEndSec = 0f;
                    _dischargerEndSec = 0f;
                    _eb2EndSec = 0f;
                    _spotlightMask = PartyBitMask.Empty;
                    break;
                case AidOpticalLaser:
                    _laserActive = true;
                    _laserOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _laserFacing = cast.RotationRad;
                    _laserStartSec = nowSec;
                    _laserEndSec = end;
                    break;
                case AidBeyondStrength:
                    if (Module is not TopEncounterScript tsBs || !tsBs.IsP5OmegaActive)
                        AddDoubleAoeFallback(caster.EntityId, 1, caster.PosXZ, cast.RotationRad, nowSec, end);
                    break;
                case AidEfficientBladework:
                    if (Module is not TopEncounterScript tsEb || !tsEb.IsP5OmegaActive)
                        AddDoubleAoeFallback(caster.EntityId, 2, caster.PosXZ, cast.RotationRad, nowSec, end);
                    break;
                case AidSuperliminalSteelL:
                case AidSuperliminalSteelR:
                    if (Module is not TopEncounterScript tsSs || !tsSs.IsP5OmegaActive)
                        AddDoubleAoeFallback(caster.EntityId, 5, caster.PosXZ, cast.RotationRad, nowSec, end);
                    break;
                case AidOptimizedBlizzard:
                    if (Module is not TopEncounterScript tsOb || !tsOb.IsP5OmegaActive)
                        AddDoubleAoeFallback(caster.EntityId, 4, caster.PosXZ, cast.RotationRad, nowSec, end);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidBeyondStrength:
                case AidEfficientBladework:
                case AidSuperliminalSteel:
                case AidOptimizedBlizzard:
                    if (_doubleAoeCount > 0 && nowSec > _startSec + 4f && nowSec < _startSec + 20f)
                    {
                        _doubleAoeCount = 0;
                        _fireEndSec = nowSec + 6.4f;
                    }
                    if (cast.ActionId == AidEfficientBladework && _eb2EndSec > 0f && nowSec >= _eb2StartSec - 1f)
                        _eb2EndSec = 0f;
                    break;
                case AidOptimizedFire:
                    _fireEndSec = 0f;
                    break;
                case AidOpticalLaser:
                    _laserActive = false;
                    _laserFired = true;
                    if (_active)
                    {
                        _dischargerStartSec = nowSec;
                        _dischargerEndSec = nowSec + 6.9f;
                        _eb2StartSec = nowSec + 2f;
                        _eb2EndSec = nowSec + 9.8f;
                    }
                    break;
                case AidDischarger:
                    _dischargerEndSec = 0f;
                    break;
                case AidSpotlight:
                    _spotlightMask = PartyBitMask.Empty;
                    _spotlightEndSec = 0f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            if (_active && nowSec > _startSec + 42f)
                _active = false;
            if (_eb2EndSec > 0f && nowSec > _eb2EndSec + 0.3f)
                _eb2EndSec = 0f;
            if (_dischargerEndSec > 0f && nowSec > _dischargerEndSec + 0.3f)
                _dischargerEndSec = 0f;
            if (_orderPendingCount > 0)
                FlushPendingIconOrders(in world, _orderPendingIds, _orderPendingVals, ref _orderPendingCount, _order);
            if ((_spotlightMask.Bits != 0UL || _spotlightPendingCount > 0) && nowSec > _spotlightEndSec)
            {
                _spotlightMask = PartyBitMask.Empty;
                _spotlightPendingCount = 0;
            }
            if (_spotlightPendingCount > 0)
                FlushPendingIconMask(in world, _spotlightPendingIds, ref _spotlightPendingCount, ref _spotlightMask);
            if (_fireEndSec > 0f && nowSec > _fireEndSec + 0.3f)
                _fireEndSec = 0f;

            for (var i = _doubleAoeCount - 1; i >= 0; i--)
            {
                if (nowSec > _doubleAoes[i].EndSec + 0.3f)
                    _doubleAoes[i] = _doubleAoes[--_doubleAoeCount];
                else if (_doubleAoes[i].CasterId != 0UL && world.TryFindActor(_doubleAoes[i].CasterId, out var aoeCaster))
                {
                    _doubleAoes[i].OriginXZ = aoeCaster.PosXZ;
                }
            }

            if (_active && !_laserActive && !_laserFired)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId == OidOpticalUnit)
                    {
                        _laserActive = true;
                        _laserOrigin = world.Actors[i].PosXZ;
                        _laserFacing = world.Actors[i].FacingRad;
                        _laserStartSec = nowSec;
                        _laserEndSec = nowSec + 10.0f;
                        break;
                    }
                }
            }

            // Capture OmegaF position for second Efficient Bladework.
            if (_active && _ebSourceCount == 0)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId == OidOmegaF && _ebSourceCount < _ebSources.Length)
                    {
                        _ebSources[_ebSourceCount++] = world.Actors[i].PosXZ;
                        break;
                    }
                }
            }

            // Resolve matching partner slots for Mid/Remote Glitch distance band.
            for (var s = 0; s < 8; s++) _partnerSlot[s] = -1;
            for (var s = 0; s < 8; s++)
            {
                var o = _order[s];
                if (o == 0) continue;
                for (var t = s + 1; t < 8; t++)
                {
                    if (_order[t] == o)
                    {
                        _partnerSlot[s] = t;
                        _partnerSlot[t] = s;
                        break;
                    }
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            for (var i = 0; i < _doubleAoeCount; i++)
            {
                var a = _doubleAoes[i];
                var idBase = 0x7B2500u + (uint)(i * 4);
                switch (a.Kind)
                {
                    case 1:
                        sink.SubmitHazard(HazardSpec.Donut(a.OriginXZ, 10f, 40f, a.StartSec, a.EndSec, id: idBase, dangerWeight: 2.0f, actionId: AidBeyondStrength));
                        break;
                    case 2:
                        sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, 10f, a.StartSec, a.EndSec, id: idBase, dangerWeight: 2.0f, actionId: AidEfficientBladework));
                        break;
                    case 3:
                        SubmitSuperliminalSteelRects(sink, a.OriginXZ, a.FacingRad, a.StartSec, a.EndSec, idBase, 2.0f);
                        break;
                    case 4:
                        sink.SubmitHazard(HazardSpec.Cross(a.OriginXZ, a.FacingRad, 100f, 5f, a.StartSec, a.EndSec, id: idBase, dangerWeight: 2.0f, actionId: AidOptimizedBlizzard));
                        break;
                    case 5:
                        sink.SubmitHazard(HazardSpec.Rect(a.OriginXZ, a.FacingRad, 80f, 18f, a.StartSec, a.EndSec, id: idBase, dangerWeight: 2.0f, actionId: AidSuperliminalSteel));
                        break;
                }
            }

            if (_laserActive)
                sink.SubmitHazard(HazardSpec.Rect(_laserOrigin, _laserFacing, 100f, 8f, _laserStartSec, _laserEndSec, id: AidOpticalLaser, dangerWeight: 3.5f, actionId: AidOpticalLaser));

            if (_fireEndSec > nowSec)
            {
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (m.IsAlive && m.EntityId != world.Player.EntityId)
                        SubmitCircleSpreadHazard(sink, in world, in m, 7f, nowSec, _fireEndSec, AidOptimizedFire * 8u + (uint)i, 1.5f, actionId: AidOptimizedFire);
                }
                if ((uint)world.PlayerSlot < 8u)
                {
                    var partnerId = _tetherPartnerEntityId[world.PlayerSlot];
                    if (partnerId == 0UL && _partnerSlot[world.PlayerSlot] >= 0 && world.TryGetPartyMember(_partnerSlot[world.PlayerSlot], out var partner))
                        partnerId = partner.EntityId;
                    EmitGlitchBand(in world, sink, nowSec, _glitch, partnerId, AidPartySynergyM);
                }
            }

            if (_dischargerEndSec > nowSec)
            {
                var center = GetArenaCenter(in world);
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = center,
                    DistanceYalms = 13f,
                    StartSec = _dischargerStartSec,
                    EndSec = _dischargerEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_eb2EndSec > nowSec)
            {
                for (var i = 0; i < _ebSourceCount; i++)
                    sink.SubmitHazard(HazardSpec.Circle(_ebSources[i], 10f, _eb2StartSec, _eb2EndSec, id: AidEfficientBladework * 16u + (uint)i, dangerWeight: 2.0f, actionId: AidEfficientBladework));
            }

            var spotlightEndSec = _spotlightEndSec;
            if (_spotlightMask.Bits != 0UL && spotlightEndSec > nowSec)
            {
                Span<ulong> carrierIds = stackalloc ulong[4];
                Span<Vector2> carrierPos = stackalloc Vector2[4];
                Span<PartyPosition> carrierPartyPos = stackalloc PartyPosition[4];
                var carrierCount = 0;
                var selfCarrierIdx = -1;
                var activeCarrierMask = PartyBitMask.Empty;
                for (var s = 0; s < 8 && carrierCount < 4; s++)
                {
                    if (!_spotlightMask.Has(s) || !world.TryGetPartyMember(s, out var m) || !m.IsAlive)
                        continue;
                    if (m.EntityId == world.Player.EntityId)
                        selfCarrierIdx = carrierCount;
                    carrierIds[carrierCount] = m.EntityId;
                    carrierPos[carrierCount] = m.PosXZ;
                    carrierPartyPos[carrierCount] = m.PartyPosition;
                    activeCarrierMask = activeCarrierMask.With(s);
                    carrierCount++;
                }

                if (carrierCount > 0)
                {
                    var psSwap = Module.ActiveStrategy.GetOption("p2.ps_glitch_swap", "cn_moogle");
                    var groupMode = string.Equals(psSwap, "jp_game8", StringComparison.OrdinalIgnoreCase)
                        ? PartyGroupingMode.RoleSplit
                        : PartyGroupingMode.LightParty;
                    var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                        ? world.Player.PartyPosition.ToMask()
                        : PartyPositionMask.None;

                    if (selfCarrierIdx >= 0)
                    {
                        Span<Vector2> otherCenters = stackalloc Vector2[3];
                        var otherCount = 0;
                        for (var v = 0; v < carrierCount; v++)
                        {
                            if (v == selfCarrierIdx)
                                continue;
                            otherCenters[otherCount++] = carrierPos[v];
                            sink.SubmitHazard(HazardSpec.Circle(
                                carrierPos[v], 6f, MathF.Max(nowSec, spotlightEndSec - 0.35f), spotlightEndSec,
                                HazardCertainty.DeterministicStatic, carrierIds[v],
                                AidSpotlight ^ unchecked((uint)carrierIds[v]),
                                dangerWeight: 3.0f, actionId: AidSpotlight));
                        }

                        var selfAllowedGroup = PartyGroupHelper.TryResolveCarrierGroupMask(groupMode, carrierPartyPos[..carrierCount], selfCarrierIdx, out var resolvedSelfGroup)
                            || PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.Auto, carrierPartyPos[..carrierCount], selfCarrierIdx, out resolvedSelfGroup)
                            ? resolvedSelfGroup
                            : PartyPositionMask.All;
                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 6f, activeCarrierMask, carrierIds[..carrierCount],
                                out var gatherCenter, out var gatherRadius,
                                avoidOtherStackCenters: otherCenters[..otherCount],
                                allowedPositions: selfAllowedGroup))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = PartyBitMask.All8,
                                Weight = 5.0f,
                                StartSec = nowSec,
                                EndSec = spotlightEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                    else
                    {
                        var slots = default(SlotCandidateBuffer8);
                        var myCarrierIdx = -1;
                        var hasGrouping = false;
                        for (var v = 0; v < carrierCount; v++)
                        {
                            var gm = PartyPositionMask.All;
                            var resolved = carrierCount > 1
                                && (PartyGroupHelper.TryResolveCarrierGroupMask(groupMode, carrierPartyPos[..carrierCount], v, out gm)
                                    || PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.Auto, carrierPartyPos[..carrierCount], v, out gm));
                            if (resolved)
                            {
                                hasGrouping = true;
                                if (selfPosBit != PartyPositionMask.None && (gm & selfPosBit) != PartyPositionMask.None)
                                    myCarrierIdx = v;
                            }
                            slots[v] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)v,
                                AnchorXZ = carrierPos[v],
                                CoreRadiusYalms = 3.5f,
                                AllowedPositions = resolved ? gm : PartyPositionMask.All,
                                IsVitalSlot = true,
                                MinSoakers = (byte)(carrierCount == 1 ? 1 : 3),
                                MaxSoakers = (byte)(carrierCount == 1 ? 7 : 3)
                            };
                        }

                        if (carrierCount > 1 && hasGrouping && myCarrierIdx >= 0)
                        {
                            for (var v = 0; v < carrierCount; v++)
                            {
                                if (v == myCarrierIdx)
                                    continue;
                                sink.SubmitHazard(HazardSpec.Circle(
                                    carrierPos[v], 6f, MathF.Max(nowSec, spotlightEndSec - 0.35f), spotlightEndSec,
                                    HazardCertainty.DeterministicStatic, carrierIds[v],
                                    AidSpotlight ^ unchecked((uint)carrierIds[v]),
                                    dangerWeight: 3.0f, actionId: AidSpotlight));
                            }
                        }

                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidSpotlight,
                            StageIndex = 1,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)carrierCount,
                            Slots = slots,
                            ResolveAtSec = spotlightEndSec,
                            AllowedPartyMask = PartyBitMask.All8 & ~activeCarrierMask
                        });
                    }
                }
            }
        }

        private void AddDoubleAoeFallback(ulong casterId, byte kind, Vector2 origin, float facing, float startSec, float endSec)
        {
            for (var i = 0; i < _doubleAoeCount; i++)
            {
                if (_doubleAoes[i].Kind == kind && Vector2.DistanceSquared(_doubleAoes[i].OriginXZ, origin) < 4f)
                    return;
            }
            if (_doubleAoeCount < _doubleAoes.Length)
            {
                _doubleAoes[_doubleAoeCount++] = new PendingAoe
                {
                    CasterId = casterId,
                    Kind = kind,
                    OriginXZ = origin,
                    FacingRad = facing,
                    StartSec = startSec,
                    EndSec = endSec
                };
            }
        }
    }

    // -------------------------------------------------------------------------
    // 5. P2: Limitless Synergy (Sagittarius Arrow + Bladedance + Beyond Defense + Pile Pitch + Cosmo Memory)
    // -------------------------------------------------------------------------
    private sealed class TopP2LimitlessSynergyComponent : EncounterComponent
    {
        private struct LineCast
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private struct TetherBait
        {
            public ulong SourceId;
            public ulong TargetId;
            public float EndSec;
        }

        private readonly LineCast[] _arrows = new LineCast[4];
        private int _arrowCount;
        private readonly TetherBait[] _bladedances = new TetherBait[4];
        private int _bladedanceCount;
        private ulong _beyondDefenseSource;
        private byte _beyondDefenseState; // 0=none, 1=spread, 2=stack
        private int _beyondDefenseWave;
        private float _beyondDefenseEndSec;
        private PartyBitMask _beyondDefenseHitMask;
        private readonly ulong[] _beyondDefenseHitIds = new ulong[4];
        private int _beyondDefenseHitCount;
        private PartyBitMask _meteorMask;
        private readonly ulong[] _meteorPendingIds = new ulong[4];
        private int _meteorPendingCount;
        private float _meteorEndSec;
        private float _cosmoMemoryEndSec;
        private ulong _cosmoMemorySource;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP2LimitlessSynergyComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _arrowCount = 0;
            _bladedanceCount = 0;
            _beyondDefenseSource = 0UL;
            _beyondDefenseState = 0;
            _beyondDefenseWave = 0;
            _beyondDefenseEndSec = 0f;
            _beyondDefenseHitMask = PartyBitMask.Empty;
            _beyondDefenseHitCount = 0;
            _meteorMask = PartyBitMask.Empty;
            _meteorPendingCount = 0;
            _meteorEndSec = 0f;
            _cosmoMemoryEndSec = 0f;
            _cosmoMemorySource = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSyntheticShield);
            sink.RegisterOwnedActionId(AidLimitlessSynergyM);
            sink.RegisterOwnedActionId(AidLimitlessSynergyF);
            sink.RegisterOwnedActionId(AidOptimizedSagittariusArrow);
            sink.RegisterOwnedActionId(AidOptimizedBladedanceM);
            sink.RegisterOwnedActionId(AidOptimizedBladedanceF);
            sink.RegisterOwnedActionId(AidOptimizedBladedanceAOE);
            sink.RegisterOwnedActionId(AidBeyondDefense);
            sink.RegisterOwnedActionId(AidBeyondDefenseAOE);
            sink.RegisterOwnedActionId(AidPilePitch);
            sink.RegisterOwnedActionId(AidOptimizedMeteor);
            sink.RegisterOwnedActionId(AidOptimizedMeteorAOE);
            sink.RegisterOwnedActionId(AidCosmoMemoryM);
            sink.RegisterOwnedActionId(AidCosmoMemoryF);
            sink.RegisterOwnedActionId(AidCosmoMemoryAOE);
            sink.RegisterOwnedActionId(AidLaserShower);
            sink.RegisterOwnedHeadmarkerId(IconOptimizedMeteor);
            sink.RegisterOwnedTetherId(TetherOptimizedBladedance);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidOptimizedSagittariusArrow:
                    if (_arrowCount < _arrows.Length)
                    {
                        _arrows[_arrowCount++] = new LineCast
                        {
                            CasterId = caster.EntityId,
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            StartSec = nowSec,
                            EndSec = end
                        };
                    }
                    break;
                case AidSyntheticShield:
                    _beyondDefenseSource = caster.EntityId;
                    break;
                case AidBeyondDefense:
                    _beyondDefenseSource = caster.EntityId;
                    _beyondDefenseState = 1;
                    _beyondDefenseWave++;
                    _beyondDefenseEndSec = end + 0.2f;
                    _beyondDefenseHitMask = PartyBitMask.Empty;
                    _beyondDefenseHitCount = 0;
                    break;
                case AidCosmoMemoryM:
                case AidCosmoMemoryF:
                case AidCosmoMemoryAOE:
                    _cosmoMemorySource = caster.EntityId;
                    _cosmoMemoryEndSec = end;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidOptimizedSagittariusArrow)
            {
                for (var i = _arrowCount - 1; i >= 0; i--)
                {
                    if (_arrows[i].CasterId == caster.EntityId)
                        _arrows[i] = _arrows[--_arrowCount];
                }
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherOptimizedBladedance)
                return;
            for (var i = 0; i < _bladedanceCount; i++)
            {
                if (_bladedances[i].SourceId == source.EntityId)
                {
                    _bladedances[i].TargetId = tether.TargetEntityId;
                    _bladedances[i].EndSec = nowSec + 8.4f;
                    return;
                }
            }
            if (_bladedanceCount < _bladedances.Length)
                _bladedances[_bladedanceCount++] = new TetherBait { SourceId = source.EntityId, TargetId = tether.TargetEntityId, EndSec = nowSec + 8.4f };
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconOptimizedMeteor)
                return;
            if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                AddPendingIconTarget(_meteorPendingIds, ref _meteorPendingCount, targetEntityId);
            else if ((uint)actor.PartySlot < 8u)
                _meteorMask = _meteorMask.With(actor.PartySlot);
            _meteorEndSec = nowSec + 8.5f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidOptimizedBladedanceAOE:
                    _bladedanceCount = 0;
                    break;
                case AidBeyondDefenseAOE:
                    _beyondDefenseState = 2;
                    _beyondDefenseEndSec = nowSec + (_beyondDefenseWave >= 2 ? 5.2f : 3.2f);
                    if (cast.TargetEntityId != 0UL && _beyondDefenseHitCount < _beyondDefenseHitIds.Length)
                        _beyondDefenseHitIds[_beyondDefenseHitCount++] = cast.TargetEntityId;
                    break;
                case AidPilePitch:
                    _beyondDefenseState = 0;
                    break;
                case AidOptimizedMeteorAOE:
                    _meteorMask = PartyBitMask.Empty;
                    _meteorEndSec = 0f;
                    break;
                case AidCosmoMemoryAOE:
                    _cosmoMemoryEndSec = 0f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _arrowCount - 1; i >= 0; i--)
            {
                if (nowSec > _arrows[i].EndSec + 0.3f)
                    _arrows[i] = _arrows[--_arrowCount];
            }
            for (var i = _bladedanceCount - 1; i >= 0; i--)
            {
                if (nowSec > _bladedances[i].EndSec + 0.3f)
                    _bladedances[i] = _bladedances[--_bladedanceCount];
            }
            if (_beyondDefenseState != 0 && nowSec > _beyondDefenseEndSec + 0.5f)
                _beyondDefenseState = 0;
            if ((_meteorMask.Bits != 0UL || _meteorPendingCount > 0) && nowSec > _meteorEndSec)
            {
                _meteorMask = PartyBitMask.Empty;
                _meteorPendingCount = 0;
            }
            if (_meteorPendingCount > 0)
                FlushPendingIconMask(in world, _meteorPendingIds, ref _meteorPendingCount, ref _meteorMask);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            for (var i = 0; i < _arrowCount; i++)
            {
                var a = _arrows[i];
                sink.SubmitHazard(HazardSpec.Rect(a.OriginXZ, a.FacingRad, 100f, 5f, a.StartSec, a.EndSec, id: AidOptimizedSagittariusArrow * 8u + (uint)i, dangerWeight: 2.2f, actionId: AidOptimizedSagittariusArrow));
            }

            for (var i = 0; i < _bladedanceCount; i++)
            {
                var b = _bladedances[i];
                if (!world.TryFindActor(b.SourceId, out var src) || !world.TryFindActor(b.TargetId, out var tgt))
                    continue;
                var ang = MechanicsMath.FacingBetween(src.PosXZ, tgt.PosXZ);
                sink.SubmitHazard(HazardSpec.Cone(src.PosXZ, ang, 100f, MathF.PI * 0.25f, nowSec, b.EndSec, HazardCertainty.AllyOwnedDynamic, tgt.EntityId, AidOptimizedBladedanceAOE * 8u + (uint)i, 2.2f, actionId: AidOptimizedBladedanceAOE));
                SubmitHint(sink, CombatHintKind.TankBuster, b.SourceId, b.TargetId, AidOptimizedBladedanceAOE, b.EndSec, 4, "top_p2_bladedance");
            }

            var beyondDefenseEndSec = _beyondDefenseEndSec;
            if (_beyondDefenseState != 0 && beyondDefenseEndSec > nowSec && world.TryFindActor(_beyondDefenseSource, out var bdSrc))
            {
                var c1 = FindClosestPartySlot(in world, bdSrc.PosXZ, 0UL);
                if (_beyondDefenseState == 1)
                {
                    var c2 = c1 >= 0 && world.TryGetPartyMember(c1, out var m1) ? FindClosestPartySlot(in world, bdSrc.PosXZ, m1.EntityId) : -1;
                    if (c1 >= 0 && world.TryGetPartyMember(c1, out var t1) && t1.EntityId != world.Player.EntityId)
                        SubmitCircleSpreadHazard(sink, in world, in t1, 5f, nowSec, beyondDefenseEndSec, AidBeyondDefenseAOE * 4u, 2.0f, actionId: AidBeyondDefenseAOE);
                    if (c2 >= 0 && world.TryGetPartyMember(c2, out var t2) && t2.EntityId != world.Player.EntityId)
                        SubmitCircleSpreadHazard(sink, in world, in t2, 5f, nowSec, beyondDefenseEndSec, AidBeyondDefenseAOE * 4u + 1u, 2.0f, actionId: AidBeyondDefenseAOE);
                }
                else if (c1 >= 0 && world.TryGetPartyMember(c1, out var st))
                {
                    var forbidden = PartyBitMask.Empty;
                    for (var s = 0; s < 8; s++)
                    {
                        if (_beyondDefenseHitMask.Has(s))
                            forbidden = forbidden.With(s);
                    }
                    for (var h = 0; h < _beyondDefenseHitCount; h++)
                    {
                        if (world.TryFindPartySlot(_beyondDefenseHitIds[h], out var hs) && (uint)hs < 8u)
                            forbidden = forbidden.With(hs);
                    }
                    var allowed = PartyBitMask.All8 & ~forbidden;
                    var selfSlot = world.PlayerSlot;
                    var selfForbidden = (uint)selfSlot < 8u && forbidden.Has(selfSlot);

                    if (selfForbidden)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            st.PosXZ, 6f, MathF.Max(nowSec, beyondDefenseEndSec - 0.35f), beyondDefenseEndSec,
                            HazardCertainty.AllyOwnedDynamic, st.EntityId, AidPilePitch,
                            dangerWeight: 3.0f, targetPartyMask: forbidden, actionId: AidPilePitch));
                    }
                    else if (st.EntityId == world.Player.EntityId)
                    {
                        Span<ulong> excluded = stackalloc ulong[1];
                        excluded[0] = st.EntityId;
                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 6f, forbidden, excluded, out var gatherCenter, out var gatherRadius))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = allowed,
                                Weight = 5.5f,
                                StartSec = nowSec,
                                EndSec = beyondDefenseEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                    else
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = st.PosXZ,
                            RadiusYalms = 3.5f,
                            TargetEntityId = st.EntityId,
                            IsPartyStack = true,
                            TargetPartyMask = allowed,
                            Weight = 5.5f,
                            StartSec = nowSec,
                            EndSec = beyondDefenseEndSec,
                            IsMandatory = true
                        });
                    }
                }
            }

            if (_meteorMask.Bits != 0UL)
            {
                for (var s = 0; s < 8; s++)
                {
                    if (!_meteorMask.Has(s) || !world.TryGetPartyMember(s, out var m) || !m.IsAlive || m.EntityId == world.Player.EntityId)
                        continue;
                    SubmitCircleSpreadHazard(sink, in world, in m, 14f, nowSec, _meteorEndSec, AidOptimizedMeteorAOE * 8u + (uint)s, 1.5f, actionId: AidOptimizedMeteorAOE);
                }
            }

            if (_cosmoMemoryEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _cosmoMemorySource, 0UL, AidCosmoMemoryAOE, _cosmoMemoryEndSec, 4, "top_p2_cosmo_memory");
        }
    }

    // -------------------------------------------------------------------------
    // 6. P3/P4: Intermission (Sniper Cannon + Wave Repeater + Voidzone + Colossal Blow)
    // -------------------------------------------------------------------------
    private sealed class TopP3IntermissionComponent : EncounterComponent
    {
        private struct RingSeq
        {
            public Vector2 CenterXZ;
            public int Step; // 0=circle 0-6, 1=donut 6-12, 2=donut 12-18, 3=donut 18-24
            public float NextHitSec;
        }

        private struct ArmBlow
        {
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly RingSeq[] _rings = new RingSeq[4];
        private int _ringCount;
        private readonly ArmBlow[] _blows = new ArmBlow[12];
        private int _blowCount;
        private PartyBitMask _spreadMask;
        private PartyBitMask _stackMask;
        private float _sniperEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP3IntermissionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _ringCount = 0;
            _blowCount = 0;
            _spreadMask = PartyBitMask.Empty;
            _stackMask = PartyBitMask.Empty;
            _sniperEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWaveRepeater1);
            sink.RegisterOwnedActionId(AidWaveRepeater2);
            sink.RegisterOwnedActionId(AidWaveRepeater3);
            sink.RegisterOwnedActionId(AidWaveRepeater4);
            sink.RegisterOwnedActionId(AidSniperCannon);
            sink.RegisterOwnedActionId(AidHighPoweredSniperCannon);
            sink.RegisterOwnedActionId(AidColossalBlow);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if ((uint)actor.PartySlot >= 8u)
                return;
            if (status.StatusId == SidSniperCannonFodder)
            {
                _spreadMask = _spreadMask.With(actor.PartySlot);
                _sniperEndSec = nowSec + MathF.Max(1f, status.RemainingSec);
            }
            else if (status.StatusId == SidHighPoweredSniperCannonFodder)
            {
                _stackMask = _stackMask.With(actor.PartySlot);
                _sniperEndSec = nowSec + MathF.Max(1f, status.RemainingSec);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if ((uint)actor.PartySlot >= 8u)
                return;
            if (status.StatusId == SidSniperCannonFodder)
                _spreadMask = _spreadMask.Without(actor.PartySlot);
            else if (status.StatusId == SidHighPoweredSniperCannonFodder)
                _stackMask = _stackMask.Without(actor.PartySlot);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId is OidLeftArmUnit or OidRightArmUnit && timelineId is PateShow or PateShowAlt)
            {
                if (_blowCount < _blows.Length)
                    _blows[_blowCount++] = new ArmBlow { PosXZ = actor.PosXZ, StartSec = nowSec, EndSec = nowSec + 13.5f };
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWaveRepeater1)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : ArenaCenterXZ;
                if (_ringCount < _rings.Length)
                    _rings[_ringCount++] = new RingSeq { CenterXZ = pos, Step = 0, NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f };
            }
            else if (cast.ActionId == AidColossalBlow)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f;
                for (var i = 0; i < _blowCount; i++)
                {
                    if (Vector2.DistanceSquared(_blows[i].PosXZ, pos) < 1f)
                    {
                        _blows[i].EndSec = end;
                        return;
                    }
                }
                if (_blowCount < _blows.Length)
                    _blows[_blowCount++] = new ArmBlow { PosXZ = pos, StartSec = nowSec, EndSec = end };
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var step = cast.ActionId switch
            {
                AidWaveRepeater1 => 0,
                AidWaveRepeater2 => 1,
                AidWaveRepeater3 => 2,
                AidWaveRepeater4 => 3,
                _ => -1
            };
            if (step >= 0)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _ringCount - 1; i >= 0; i--)
                {
                    if (_rings[i].Step == step && Vector2.DistanceSquared(_rings[i].CenterXZ, pos) < 4f)
                    {
                        if (step >= 3)
                            _rings[i] = _rings[--_ringCount];
                        else
                        {
                            _rings[i].Step = step + 1;
                            _rings[i].NextHitSec = nowSec + 2.1f;
                        }
                        return;
                    }
                }
            }
            else if (cast.ActionId == AidColossalBlow)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _blowCount - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_blows[i].PosXZ, pos) < 1f)
                    {
                        _blows[i] = _blows[--_blowCount];
                        return;
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _ringCount - 1; i >= 0; i--)
            {
                if (nowSec > _rings[i].NextHitSec + 1.5f)
                    _rings[i] = _rings[--_ringCount];
            }
            for (var i = _blowCount - 1; i >= 0; i--)
            {
                if (nowSec > _blows[i].EndSec + 0.3f)
                    _blows[i] = _blows[--_blowCount];
            }
            if ((_spreadMask.Bits != 0UL || _stackMask.Bits != 0UL) && nowSec > _sniperEndSec + 0.5f)
            {
                _spreadMask = PartyBitMask.Empty;
                _stackMask = PartyBitMask.Empty;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;

            // Wave Repeater concentric rings + up to 2 future steps.
            for (var i = 0; i < _ringCount; i++)
            {
                var r = _rings[i];
                var inner = r.Step * 6f;
                var outer = (r.Step + 1) * 6f;
                var start = MathF.Max(nowSec, r.NextHitSec - 0.5f);
                var activeActionId = AidWaveRepeater1 + (uint)r.Step;
                var hazard = r.Step == 0
                    ? HazardSpec.Circle(r.CenterXZ, outer, start, r.NextHitSec, id: AidWaveRepeater1 * 16u + (uint)i, dangerWeight: 2.0f, actionId: activeActionId)
                    : HazardSpec.Donut(r.CenterXZ, inner, outer, start, r.NextHitSec, id: activeActionId * 16u + (uint)i, dangerWeight: 2.0f, actionId: activeActionId);
                sink.SubmitHazard(hazard);

                for (var f = 1; f <= 2 && r.Step + f <= 3; f++)
                {
                    var ns = r.Step + f;
                    var fHit = r.NextHitSec + (f * 2.1f);
                    var fActionId = AidWaveRepeater1 + (uint)ns;
                    sink.SubmitFutureHazard(HazardSpec.Donut(r.CenterXZ, ns * 6f, (ns + 1) * 6f, fHit - 0.35f, fHit, id: fActionId * 16u + (uint)i, dangerWeight: 1.5f, actionId: fActionId));
                }
            }

            // P3 Intermission voidzones (EventState != 7).
            for (var i = 0; i < world.Actors.Length; i++)
            {
                var a = world.Actors[i];
                if (a.DataId == OidP3IntermissionVoidzone && a.EventState != 7)
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 6f, nowSec, nowSec + 1.0f, id: OidP3IntermissionVoidzone ^ (uint)a.EntityId, dangerWeight: 2.0f, actionId: OidP3IntermissionVoidzone));
            }

            // Colossal Blow arms (show up to 3 earliest-ending blows).
            var emitted = 0;
            var prevEnd = -1f;
            for (var pick = 0; pick < 3 && pick < _blowCount; pick++)
            {
                var bestIdx = -1;
                var bestEnd = float.MaxValue;
                for (var i = 0; i < _blowCount; i++)
                {
                    if (_blows[i].EndSec < bestEnd && (_blows[i].EndSec > prevEnd || (_blows[i].EndSec == prevEnd && i > pick)))
                    {
                        bestEnd = _blows[i].EndSec;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0)
                    break;
                prevEnd = bestEnd;
                var b = _blows[bestIdx];
                sink.SubmitHazard(HazardSpec.Circle(b.PosXZ, 11f, b.StartSec, b.EndSec, id: AidColossalBlow * 16u + (uint)emitted, dangerWeight: 3.5f, actionId: AidColossalBlow));
                emitted++;
            }

            // Sniper Cannon: 4 spreads, 2 x 2-man stacks, 2 unmarked pair with stacks.
            var sniperEndSec = _sniperEndSec;
            if ((_spreadMask.Bits != 0UL || _stackMask.Bits != 0UL) && sniperEndSec > nowSec)
            {
                Span<ulong> stackIds = stackalloc ulong[4];
                Span<Vector2> stackPos = stackalloc Vector2[4];
                var stackCount = 0;
                var selfStackIdx = -1;
                var activeStackMask = PartyBitMask.Empty;

                for (var s = 0; s < 8; s++)
                {
                    if (!world.TryGetPartyMember(s, out var m) || !m.IsAlive)
                        continue;
                    if (_spreadMask.Has(s) && m.EntityId != world.Player.EntityId)
                    {
                        SubmitCircleSpreadHazard(sink, in world, in m, 6f, nowSec, sniperEndSec, AidSniperCannon * 8u + (uint)s, 1.8f, actionId: AidSniperCannon);
                    }
                    else if (_stackMask.Has(s) && stackCount < 4)
                    {
                        if (m.EntityId == world.Player.EntityId)
                            selfStackIdx = stackCount;
                        stackIds[stackCount] = m.EntityId;
                        stackPos[stackCount] = m.PosXZ;
                        activeStackMask = activeStackMask.With(s);
                        stackCount++;
                    }
                }

                if (stackCount > 0)
                {
                    var selfSlot = world.PlayerSlot;
                    var selfIsSpread = (uint)selfSlot < 8u && _spreadMask.Has(selfSlot);
                    var unmarkedMask = PartyBitMask.All8 & ~_spreadMask & ~activeStackMask;

                    if (selfIsSpread)
                    {
                        for (var v = 0; v < stackCount; v++)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(
                                stackPos[v], 6f, MathF.Max(nowSec, sniperEndSec - 0.35f), sniperEndSec,
                                HazardCertainty.DeterministicStatic, stackIds[v],
                                AidHighPoweredSniperCannon * 8u + (uint)v,
                                dangerWeight: 2.5f, targetPartyMask: _spreadMask, actionId: AidHighPoweredSniperCannon));
                        }
                    }
                    else if (selfStackIdx >= 0)
                    {
                        Span<Vector2> otherStacks = stackalloc Vector2[3];
                        var otherCount = 0;
                        for (var v = 0; v < stackCount; v++)
                        {
                            if (v == selfStackIdx)
                                continue;
                            otherStacks[otherCount++] = stackPos[v];
                            sink.SubmitHazard(HazardSpec.Circle(
                                stackPos[v], 6f, MathF.Max(nowSec, sniperEndSec - 0.35f), sniperEndSec,
                                HazardCertainty.DeterministicStatic, stackIds[v],
                                AidHighPoweredSniperCannon * 8u + (uint)v,
                                dangerWeight: 2.8f, actionId: AidHighPoweredSniperCannon));
                        }

                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 6f, _spreadMask | activeStackMask, stackIds[..stackCount],
                                out var gatherCenter, out var gatherRadius,
                                avoidOtherStackCenters: otherStacks[..otherCount]))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = activeStackMask,
                                Weight = 4.5f,
                                StartSec = nowSec,
                                EndSec = sniperEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                    else if (stackCount == 1)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = stackPos[0],
                            RadiusYalms = 3.0f,
                            TargetEntityId = stackIds[0],
                            TargetPartyMask = unmarkedMask,
                            Weight = 5.0f,
                            StartSec = nowSec,
                            EndSec = sniperEndSec,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var slots = default(SlotCandidateBuffer8);
                        for (var v = 0; v < stackCount; v++)
                        {
                            slots[v] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)v,
                                AnchorXZ = stackPos[v],
                                CoreRadiusYalms = 3.0f,
                                AllowedPositions = PartyPositionMask.All,
                                ForbiddenPartyMask = _spreadMask | activeStackMask,
                                IsVitalSlot = true,
                                MinSoakers = 1,
                                MaxSoakers = 1
                            };
                        }

                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidHighPoweredSniperCannon,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)stackCount,
                            Slots = slots,
                            ResolveAtSec = sniperEndSec,
                            AllowedPartyMask = unmarkedMask
                        });
                    }
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // 7. P3: Hello World (towers + rot/defamation/stack roles + Critical Error)
    // -------------------------------------------------------------------------
    private sealed class TopP3HelloWorldComponent : EncounterComponent
    {
        private struct HwTower
        {
            public Vector2 PosXZ;
            public bool IsRed;
            public float EndSec;
        }

        private readonly byte[] _initRole = new byte[8]; // 0=none, 1=defam, 2=remoteTether, 3=stack, 4=localTether
        private readonly byte[] _rotColorBySlot = new byte[8]; // 0=none, 1=red, 2=blue
        private readonly HwTower[] _towers = new HwTower[8];
        private int _towerCount;
        private int _numTowersDone;
        private int _numRotDone;
        private byte _defamColor; // 0=none, 1=red, 2=blue
        private bool _active;
        private float _hwEndSec;
        private float _ceEndSec;
        private ulong _ceSource;
        private float _ionEndSec;
        private ulong _ionSource;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP3HelloWorldComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_initRole, 0, _initRole.Length);
            Array.Clear(_rotColorBySlot, 0, _rotColorBySlot.Length);
            _towerCount = 0;
            _numTowersDone = 0;
            _numRotDone = 0;
            _defamColor = 0;
            _active = false;
            _hwEndSec = 0f;
            _ceEndSec = 0f;
            _ceSource = 0UL;
            _ionEndSec = 0f;
            _ionSource = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHelloWorld);
            sink.RegisterOwnedActionId(AidLatentDefect);
            sink.RegisterOwnedActionId(AidHWRedTower);
            sink.RegisterOwnedActionId(AidHWBlueTower);
            sink.RegisterOwnedActionId(AidHWStack);
            sink.RegisterOwnedActionId(AidHWDefamation);
            sink.RegisterOwnedActionId(AidHWRedRot);
            sink.RegisterOwnedActionId(AidHWBlueRot);
            sink.RegisterOwnedActionId(AidHWTetherBreak);
            sink.RegisterOwnedActionId(AidHWTetherFail);
            sink.RegisterOwnedTetherId(TetherHWPrepLocal);
            sink.RegisterOwnedTetherId(TetherHWPrepRemote);
            sink.RegisterOwnedTetherId(TetherHWLocal);
            sink.RegisterOwnedTetherId(TetherHWRemote);
            sink.RegisterOwnedActionId(AidCriticalError);
            sink.RegisterOwnedActionId(AidIonEfflux);
        }

        private void RefreshDefamColor()
        {
            for (var s = 0; s < 8; s++)
            {
                if (_initRole[s] == 1 && _rotColorBySlot[s] != 0)
                {
                    _defamColor = _rotColorBySlot[s];
                    return;
                }
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            switch (status.StatusId)
            {
                case SidHWPrepDefamation:
                    _initRole[slot] = 1;
                    RefreshDefamColor();
                    break;
                case SidHWPrepRemoteTether:
                    if (status.RemainingSec < 30f) _initRole[slot] = 2;
                    break;
                case SidHWPrepStack:
                    _initRole[slot] = 3;
                    break;
                case SidHWPrepLocalTether:
                    if (status.RemainingSec < 30f) _initRole[slot] = 4;
                    break;
                case SidHWPrepRedRot:
                    _rotColorBySlot[slot] = 1;
                    RefreshDefamColor();
                    break;
                case SidHWPrepBlueRot:
                    _rotColorBySlot[slot] = 2;
                    RefreshDefamColor();
                    break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
            switch (cast.ActionId)
            {
                case AidHelloWorld:
                    _active = true;
                    _numTowersDone = 0;
                    _numRotDone = 0;
                    _towerCount = 0;
                    _hwEndSec = end;
                    break;
                case AidHWRedTower:
                case AidHWBlueTower:
                    if (_towerCount < _towers.Length)
                    {
                        _towers[_towerCount++] = new HwTower
                        {
                            PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            IsRed = cast.ActionId == AidHWRedTower,
                            EndSec = end
                        };
                    }
                    break;
                case AidCriticalError:
                    _ceSource = caster.EntityId;
                    _ceEndSec = end;
                    _active = false;
                    break;
                case AidIonEfflux:
                    _ionSource = caster.EntityId;
                    _ionEndSec = end;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidHWRedTower or AidHWBlueTower)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _towerCount - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_towers[i].PosXZ, pos) < 1f)
                    {
                        _towers[i] = _towers[--_towerCount];
                        _numTowersDone++;
                        break;
                    }
                }
            }
            else if (cast.ActionId == AidCriticalError)
                _ceEndSec = 0f;
            else if (cast.ActionId == AidIonEfflux)
                _ionEndSec = 0f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidHWRedRot or AidHWBlueRot)
                _numRotDone++;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            if (_hwEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, 0UL, 0UL, AidHelloWorld, _hwEndSec, 4, "top_p3_hello_world");
            if (_ceEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _ceSource, 0UL, AidCriticalError, _ceEndSec, 4, "top_p3_critical_error");
            if (_ionEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _ionSource, 0UL, AidIonEfflux, _ionEndSec, 5, "top_p3_ion_efflux_enrage");

            if (!_active && _towerCount == 0)
                return;

            if (_defamColor == 0)
                RefreshDefamColor();

            var round = Math.Clamp(_numTowersDone >> 2, 0, 3);
            var defamMask = PartyBitMask.Empty;
            var stackRoleMask = PartyBitMask.Empty;
            var remoteMask = PartyBitMask.Empty;
            for (var s = 0; s < 8; s++)
            {
                var r = RoleForRound(_initRole[s], round);
                if (r == 1) defamMask = defamMask.With(s);
                else if (r == 2) remoteMask = remoteMask.With(s);
                else if (r == 3) stackRoleMask = stackRoleMask.With(s);
            }

            if (_towerCount > 0)
            {
                var towerSlots = default(SlotCandidateBuffer8);
                var slotCount = Math.Min(_towerCount, 8);
                var towerResolve = _towers[0].EndSec;
                for (var i = 0; i < slotCount; i++)
                {
                    var t = _towers[i];
                    if (t.EndSec < towerResolve)
                        towerResolve = t.EndSec;
                    var isDefamTower = _defamColor != 0 && ((t.IsRed && _defamColor == 1) || (!t.IsRed && _defamColor == 2));
                    var soakerMask = isDefamTower ? defamMask : stackRoleMask;
                    var forbidden = soakerMask.Bits != 0UL ? (PartyBitMask.All8 & ~soakerMask) : PartyBitMask.Empty;
                    towerSlots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = 5.5f,
                        PairGroupId = (byte)(isDefamTower ? 1 : 3),
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = forbidden,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }

                var towerAllowed = (defamMask | stackRoleMask).Bits != 0UL ? (defamMask | stackRoleMask) : PartyBitMask.All8;
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidHelloWorld,
                    StageIndex = (byte)round,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)slotCount,
                    Slots = towerSlots,
                    ResolveAtSec = towerResolve,
                    AllowedPartyMask = towerAllowed,
                    IsSingleSoakerTowerSet = true
                });

                // Remote tether (role 2) pairs with Stack players (role 3) on disjoint stageIdx.
                var selfRole = (uint)world.PlayerSlot < 8u ? RoleForRound(_initRole[world.PlayerSlot], round) : 0;
                if (remoteMask.Bits != 0UL && stackRoleMask.Bits != 0UL)
                {
                    var stackSlots = default(SlotCandidateBuffer8);
                    var stackSlotCount = 0;
                    for (var s = 0; s < 8 && stackSlotCount < 4; s++)
                    {
                        if (!stackRoleMask.Has(s) || !world.TryGetPartyMember(s, out var sm) || !sm.IsAlive)
                            continue;
                        stackSlots[stackSlotCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)stackSlotCount,
                            AnchorXZ = sm.PosXZ,
                            CoreRadiusYalms = 3.5f,
                            AllowedPositions = PartyPositionMask.All,
                            ForbiddenPartyMask = PartyBitMask.All8 & ~remoteMask,
                            IsVitalSlot = true,
                            MinSoakers = 1,
                            MaxSoakers = 1
                        };
                        stackSlotCount++;
                    }
                    if (stackSlotCount > 0)
                    {
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidHWStack,
                            StageIndex = (byte)Math.Min(7, round + 4),
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)stackSlotCount,
                            Slots = stackSlots,
                            ResolveAtSec = towerResolve,
                            AllowedPartyMask = remoteMask
                        });
                    }
                }

                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    var s = m.PartySlot >= 0 ? m.PartySlot : i;
                    if ((uint)s >= 8u || !m.IsAlive || m.EntityId == world.Player.EntityId)
                        continue;
                    var role = RoleForRound(_initRole[s], round);
                    if (role == 1 && (selfRole != 4 || round >= 3))
                        SubmitCircleSpreadHazard(sink, in world, in m, 20f, nowSec, towerResolve, AidHWDefamation * 8u + (uint)s, 2.0f, actionId: AidHWDefamation);
                    else if (role == 3 && selfRole != 2)
                        SubmitCircleSpreadHazard(sink, in world, in m, 5f, nowSec, towerResolve, AidHWStack * 8u + (uint)s, 1.5f, actionId: AidHWStack);
                }
            }
            else if (_numRotDone < _numTowersDone)
            {
                byte selfRot = 0;
                for (var i = 0; i < world.Statuses.Length; i++)
                {
                    var st = world.Statuses[i];
                    if (st.TargetEntityId != world.Player.EntityId)
                        continue;
                    if (st.StatusId == SidHWRedRot) { selfRot = 1; break; }
                    if (st.StatusId == SidHWBlueRot) { selfRot = 2; break; }
                }

                var nextRound = Math.Min(3, round);
                var selfNextRole = (uint)world.PlayerSlot < 8u ? RoleForRound(_initRole[world.PlayerSlot], nextRound) : 0;
                byte neededRot = 0;
                if (selfRot == 0 && _defamColor != 0 && selfNextRole is 1 or 3)
                    neededRot = selfNextRole == 1 ? _defamColor : (byte)(_defamColor == 1 ? 2 : 1);

                for (var i = 0; i < world.Statuses.Length; i++)
                {
                    var st = world.Statuses[i];
                    if (st.StatusId is not (SidHWRedRot or SidHWBlueRot))
                        continue;
                    if (!world.TryFindActor(st.TargetEntityId, out var holder) || !holder.IsAlive || holder.EntityId == world.Player.EntityId)
                        continue;
                    var holderRot = (byte)(st.StatusId == SidHWRedRot ? 1 : 2);
                    if (neededRot != 0 && holderRot == neededRot)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = holder.PosXZ,
                            RadiusYalms = 2.5f,
                            TargetEntityId = holder.EntityId,
                            TargetPartyMask = (uint)world.PlayerSlot < 8u ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 3.5f,
                            StartSec = nowSec,
                            EndSec = nowSec + MathF.Max(0.5f, st.RemainingSec),
                            IsMandatory = false
                        });
                        continue;
                    }
                    SubmitCircleSpreadHazard(sink, in world, in holder, 5f, nowSec, nowSec + MathF.Max(0.5f, st.RemainingSec), AidHWRedRot * 8u + (uint)(holder.PartySlot >= 0 ? holder.PartySlot : 0), 1.8f, actionId: st.StatusId == SidHWRedRot ? AidHWRedRot : AidHWBlueRot);
                }
            }
        }

        private static int RoleForRound(byte initRole, int round) => initRole == 0 ? 0 : ((initRole - 1 + round) & 3) + 1;
    }

    // -------------------------------------------------------------------------
    // 8. P3: Oversampled Wave Cannon (boss + player monitor cleaves)
    // -------------------------------------------------------------------------
    private sealed class TopP3OversampledWaveCannonComponent : EncounterComponent
    {
        private readonly float[] _playerAngle = new float[8]; // +pi/2 = left, -pi/2 = right
        private ulong _bossId;
        private float _bossAngle;
        private float _startSec;
        private float _endSec;
        private bool _active;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP3OversampledWaveCannonComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_playerAngle, 0, _playerAngle.Length);
            _bossId = 0UL;
            _bossAngle = 0f;
            _startSec = 0f;
            _endSec = 0f;
            _active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidOversampledWaveCannonR);
            sink.RegisterOwnedActionId(AidOversampledWaveCannonL);
            sink.RegisterOwnedActionId(AidOversampledWaveCannonAOE);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if ((uint)actor.PartySlot >= 8u)
                return;
            if (status.StatusId == SidOversampledWaveCannonLoadingL)
                _playerAngle[actor.PartySlot] = MathF.PI * 0.5f;
            else if (status.StatusId == SidOversampledWaveCannonLoadingR)
                _playerAngle[actor.PartySlot] = -MathF.PI * 0.5f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidOversampledWaveCannonR or AidOversampledWaveCannonL))
                return;
            _bossId = caster.EntityId;
            _bossAngle = cast.ActionId == AidOversampledWaveCannonL ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
            _active = true;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidOversampledWaveCannonAOE)
            {
                _active = false;
                Array.Clear(_playerAngle, 0, _playerAngle.Length);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1f)
            {
                _active = false;
                Array.Clear(_playerAngle, 0, _playerAngle.Length);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            var nowSec = world.NowSec;
            if (world.TryFindActor(_bossId, out var boss))
            {
                var bossDir = MechanicsMath.NormalizeSignedAngle(boss.FacingRad + _bossAngle);
                sink.SubmitHazard(HazardSpec.Cone(boss.PosXZ, bossDir, 40f, MathF.PI * 0.5f, _startSec, _endSec, id: AidOversampledWaveCannonR, dangerWeight: 1.8f, actionId: AidOversampledWaveCannonR));
            }

            // Player monitor cleaves and spreads.
            for (var i = 0; i < world.Party.Length; i++)
            {
                var m = world.Party[i];
                var s = m.PartySlot >= 0 ? m.PartySlot : i;
                if ((uint)s >= 8u || !m.IsAlive)
                    continue;
                if (m.EntityId != world.Player.EntityId)
                    SubmitCircleSpreadHazard(sink, in world, in m, 7f, nowSec, _endSec, AidOversampledWaveCannonAOE * 8u + (uint)s, 1.4f, actionId: AidOversampledWaveCannonAOE);

                if (MathF.Abs(_playerAngle[s]) > 0.1f && m.EntityId == world.Player.EntityId)
                {
                    // Forbid facing that points our monitor cleave into the arena center (boss).
                    var dirToCenter = MechanicsMath.FacingBetween(m.PosXZ, GetArenaCenter(in world));
                    var unsafeFacing = MechanicsMath.NormalizeSignedAngle(dirToCenter - _playerAngle[s]);
                    sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                    {
                        CenterAngleRad = unsafeFacing,
                        HalfAngleRad = MathF.PI * 0.5f,
                        ActivateAtSec = nowSec,
                        ExpireAtSec = _endSec
                    });
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // 9. P4: Wave Cannon (proteans + stacks + Blue Screen)
    // -------------------------------------------------------------------------
    private sealed class TopP4WaveCannonComponent : EncounterComponent
    {
        private struct RectCast
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly RectCast[] _proteanAoes = new RectCast[12];
        private int _proteanAoeCount;
        private ulong _sourceId;
        private bool _proteanBaitsActive;
        private float _proteanBaitEndSec;
        private readonly ulong[] _pendingStackTargetIds = new ulong[4];
        private int _pendingStackTargetCount;
        private PartyBitMask _stackTargets;
        private float _stackEndSec;
        private float _blueScreenEndSec;
        private ulong _blueScreenSource;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP4WaveCannonComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _proteanAoeCount = 0;
            _sourceId = 0UL;
            _proteanBaitsActive = false;
            _proteanBaitEndSec = 0f;
            _pendingStackTargetCount = 0;
            _stackTargets = PartyBitMask.Empty;
            _stackEndSec = 0f;
            _blueScreenEndSec = 0f;
            _blueScreenSource = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidP4WaveCannonVisualStart);
            sink.RegisterOwnedActionId(AidP4WaveCannonProtean);
            sink.RegisterOwnedActionId(AidP4WaveCannonProteanAOE);
            sink.RegisterOwnedActionId(AidP4WaveCannonStackTarget);
            sink.RegisterOwnedActionId(AidP4WaveCannonStack);
            sink.RegisterOwnedActionId(AidBlueScreen);
            sink.RegisterOwnedActionId(AidBlueScreenAOE);
            sink.RegisterOwnedActionId(AidBlueScreenFail);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidP4WaveCannonVisualStart:
                    _sourceId = caster.EntityId;
                    _proteanBaitsActive = true;
                    _proteanBaitEndSec = end + 0.7f;
                    break;
                case AidP4WaveCannonProteanAOE:
                    if (_proteanAoeCount < _proteanAoes.Length)
                    {
                        _proteanAoes[_proteanAoeCount++] = new RectCast
                        {
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            StartSec = nowSec,
                            EndSec = end
                        };
                    }
                    break;
                case AidBlueScreen:
                    _blueScreenSource = caster.EntityId;
                    _blueScreenEndSec = end + 1f;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidP4WaveCannonProtean:
                    _proteanBaitsActive = false;
                    break;
                case AidP4WaveCannonProteanAOE:
                    if (_proteanAoeCount > 0)
                        _proteanAoes[0] = _proteanAoes[--_proteanAoeCount];
                    break;
                case AidP4WaveCannonStackTarget:
                    if (cast.TargetEntityId != 0UL && _pendingStackTargetCount < _pendingStackTargetIds.Length)
                        _pendingStackTargetIds[_pendingStackTargetCount++] = cast.TargetEntityId;
                    _stackEndSec = nowSec + 8.0f;
                    break;
                case AidP4WaveCannonStack:
                    _pendingStackTargetCount = 0;
                    _stackTargets = PartyBitMask.Empty;
                    _stackEndSec = 0f;
                    break;
                case AidBlueScreenAOE:
                case AidBlueScreenFail:
                    _blueScreenEndSec = 0f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            if (_proteanBaitsActive && nowSec > _proteanBaitEndSec + 0.3f)
                _proteanBaitsActive = false;
            if (_stackEndSec > 0f && nowSec > _stackEndSec + 0.3f)
            {
                _stackTargets = PartyBitMask.Empty;
                _stackEndSec = 0f;
            }
            for (var i = _proteanAoeCount - 1; i >= 0; i--)
            {
                if (nowSec > _proteanAoes[i].EndSec + 0.3f)
                    _proteanAoes[i] = _proteanAoes[--_proteanAoeCount];
            }
            if (_pendingStackTargetCount > 0 && _stackEndSec > nowSec)
            {
                for (var i = _pendingStackTargetCount - 1; i >= 0; i--)
                {
                    if (world.TryFindPartySlot(_pendingStackTargetIds[i], out var slot) && (uint)slot < 8u)
                    {
                        _stackTargets = _stackTargets.With(slot);
                        _pendingStackTargetIds[i] = _pendingStackTargetIds[--_pendingStackTargetCount];
                    }
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            for (var i = 0; i < _proteanAoeCount; i++)
            {
                var p = _proteanAoes[i];
                sink.SubmitHazard(HazardSpec.Rect(p.OriginXZ, p.FacingRad, 100f, 3f, p.StartSec, p.EndSec, id: AidP4WaveCannonProteanAOE * 16u + (uint)i, dangerWeight: 2.0f, actionId: AidP4WaveCannonProteanAOE));
            }

            if (_proteanBaitsActive && world.TryFindActor(_sourceId, out var src))
            {
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (!m.IsAlive || m.EntityId == world.Player.EntityId)
                        continue;
                    var ang = MechanicsMath.FacingBetween(src.PosXZ, m.PosXZ);
                    sink.SubmitHazard(HazardSpec.Rect(src.PosXZ, ang, 100f, 3f, nowSec, _proteanBaitEndSec, certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: m.EntityId, id: AidP4WaveCannonProtean * 8u + (uint)i, dangerWeight: 1.5f, actionId: AidP4WaveCannonProtean));
                }
            }

            var stackEndSec = _stackEndSec;
            if (_stackTargets.Bits != 0UL && stackEndSec > nowSec)
            {
                Span<ulong> carrierIds = stackalloc ulong[4];
                Span<Vector2> carrierPos = stackalloc Vector2[4];
                var carrierCount = 0;
                var selfCarrierIdx = -1;
                var activeCarrierMask = PartyBitMask.Empty;

                for (var s = 0; s < 8 && carrierCount < 4; s++)
                {
                    if (!_stackTargets.Has(s) || !world.TryGetPartyMember(s, out var m) || !m.IsAlive)
                        continue;
                    if (m.EntityId == world.Player.EntityId)
                        selfCarrierIdx = carrierCount;
                    carrierIds[carrierCount] = m.EntityId;
                    carrierPos[carrierCount] = m.PosXZ;
                    activeCarrierMask = activeCarrierMask.With(s);
                    carrierCount++;
                }

                if (carrierCount > 0)
                {
                    if (selfCarrierIdx >= 0)
                    {
                        Span<Vector2> otherCenters = stackalloc Vector2[3];
                        var otherCount = 0;
                        for (var v = 0; v < carrierCount; v++)
                        {
                            if (v == selfCarrierIdx)
                                continue;
                            otherCenters[otherCount++] = carrierPos[v];
                            sink.SubmitHazard(HazardSpec.Circle(
                                carrierPos[v], 6f, MathF.Max(nowSec, stackEndSec - 0.35f), stackEndSec,
                                HazardCertainty.DeterministicStatic, carrierIds[v],
                                AidP4WaveCannonStack * 8u + (uint)v,
                                dangerWeight: 2.8f, actionId: AidP4WaveCannonStack));
                        }

                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 6f, activeCarrierMask, carrierIds[..carrierCount],
                                out var gatherCenter, out var gatherRadius,
                                avoidOtherStackCenters: otherCenters[..otherCount],
                                allowedPositions: PartyPositionMask.All))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = PartyBitMask.All8,
                                Weight = 5.0f,
                                StartSec = nowSec,
                                EndSec = stackEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                    else if (carrierCount == 1)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = carrierPos[0],
                            RadiusYalms = 4.5f,
                            TargetEntityId = carrierIds[0],
                            IsPartyStack = true,
                            TargetPartyMask = PartyBitMask.All8 & ~activeCarrierMask,
                            Weight = 5.0f,
                            StartSec = nowSec,
                            EndSec = stackEndSec,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var slots = default(SlotCandidateBuffer8);
                        for (var v = 0; v < carrierCount; v++)
                        {
                            slots[v] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)v,
                                AnchorXZ = carrierPos[v],
                                CoreRadiusYalms = 4.5f,
                                AllowedPositions = PartyPositionMask.All,
                                IsVitalSlot = true,
                                MinSoakers = 3,
                                MaxSoakers = 3
                            };
                        }

                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidP4WaveCannonStack,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.RoleBalancedPairStack,
                            SlotCount = (byte)carrierCount,
                            Slots = slots,
                            ResolveAtSec = stackEndSec,
                            AllowedPartyMask = PartyBitMask.All8 & ~activeCarrierMask
                        });
                    }
                }
            }

            if (_blueScreenEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _blueScreenSource, 0UL, AidBlueScreen, _blueScreenEndSec, 5, "top_p4_blue_screen_enrage");
        }
    }

    // -------------------------------------------------------------------------
    // 10. P5: Shared Near / Distant World jump chain tracker (Delta, Sigma, Omega x2)
    // -------------------------------------------------------------------------
    private sealed class TopP5NearDistantWorldComponent : EncounterComponent
    {
        private ulong _nearTargetId;
        private ulong _distantTargetId;
        private ulong _nearWave2Id;
        private ulong _distantWave2Id;
        private int _nearJumpsDone;
        private int _distantJumpsDone;
        private float _activationSec;
        private float _wave2ActivationSec;
        private PartyBitMask _firstMask;
        private PartyBitMask _secondMask;
        private bool _omegaMode;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP5NearDistantWorldComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _nearTargetId = 0UL;
            _distantTargetId = 0UL;
            _nearWave2Id = 0UL;
            _distantWave2Id = 0UL;
            _nearJumpsDone = 0;
            _distantJumpsDone = 0;
            _activationSec = 0f;
            _wave2ActivationSec = 0f;
            _firstMask = PartyBitMask.Empty;
            _secondMask = PartyBitMask.Empty;
            _omegaMode = false;
            ResetOmegaPools();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHelloNearWorld);
            sink.RegisterOwnedActionId(AidHelloNearWorldJump);
            sink.RegisterOwnedActionId(AidHelloDistantWorld);
            sink.RegisterOwnedActionId(AidHelloDistantWorldJump);
        }

        private readonly ulong[] _omegaNearIds = new ulong[2];
        private readonly int[] _omegaNearSlots = new int[2];
        private int _omegaNearCount;
        private readonly ulong[] _omegaDistantIds = new ulong[2];
        private readonly int[] _omegaDistantSlots = new int[2];
        private int _omegaDistantCount;

        private void ResetOmegaPools()
        {
            _omegaNearCount = 0;
            _omegaDistantCount = 0;
            _omegaNearIds[0] = _omegaNearIds[1] = 0UL;
            _omegaDistantIds[0] = _omegaDistantIds[1] = 0UL;
            _omegaNearSlots[0] = _omegaNearSlots[1] = -1;
            _omegaDistantSlots[0] = _omegaDistantSlots[1] = -1;
        }

        private void RecordOmegaCandidate(ulong[] ids, int[] slots, ref int count, ulong entityId, int partySlot)
        {
            for (var i = 0; i < count; i++)
            {
                if (ids[i] == entityId)
                {
                    if ((uint)partySlot < 8u)
                        slots[i] = partySlot;
                    return;
                }
            }
            if (count < ids.Length)
            {
                ids[count] = entityId;
                slots[count] = partySlot;
                count++;
            }
        }

        private void ResolveOmegaWaves()
        {
            for (var i = 0; i < _omegaNearCount; i++)
            {
                var s = _omegaNearSlots[i];
                if ((uint)s < 8u && _secondMask.Has(s))
                    _nearWave2Id = _omegaNearIds[i];
                else if ((uint)s < 8u && _firstMask.Has(s))
                    _nearTargetId = _omegaNearIds[i];
                else if (_nearTargetId == 0UL)
                    _nearTargetId = _omegaNearIds[i];
                else if (_nearWave2Id == 0UL && _nearTargetId != _omegaNearIds[i])
                    _nearWave2Id = _omegaNearIds[i];
            }
            for (var i = 0; i < _omegaDistantCount; i++)
            {
                var s = _omegaDistantSlots[i];
                if ((uint)s < 8u && _secondMask.Has(s))
                    _distantWave2Id = _omegaDistantIds[i];
                else if ((uint)s < 8u && _firstMask.Has(s))
                    _distantTargetId = _omegaDistantIds[i];
                else if (_distantTargetId == 0UL)
                    _distantTargetId = _omegaDistantIds[i];
                else if (_distantWave2Id == 0UL && _distantTargetId != _omegaDistantIds[i])
                    _distantWave2Id = _omegaDistantIds[i];
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRunMiOmegaVersion)
            {
                _omegaMode = true;
                _firstMask = PartyBitMask.Empty;
                _secondMask = PartyBitMask.Empty;
                _nearTargetId = 0UL;
                _distantTargetId = 0UL;
                _nearWave2Id = 0UL;
                _distantWave2Id = 0UL;
                _nearJumpsDone = 0;
                _distantJumpsDone = 0;
                ResetOmegaPools();
            }
            else if (cast.ActionId is AidRunMiDeltaVersion or AidRunMiSigmaVersion)
            {
                _omegaMode = false;
                _nearTargetId = 0UL;
                _distantTargetId = 0UL;
                _nearJumpsDone = 0;
                _distantJumpsDone = 0;
                ResetOmegaPools();
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var expire = nowSec + MathF.Max(0.5f, status.RemainingSec);
            if (_omegaMode)
            {
                if (status.StatusId == SidInLine1 && (uint)actor.PartySlot < 8u)
                {
                    _firstMask = _firstMask.With(actor.PartySlot);
                    _activationSec = expire;
                    ResolveOmegaWaves();
                }
                else if (status.StatusId == SidInLine2 && (uint)actor.PartySlot < 8u)
                {
                    _secondMask = _secondMask.With(actor.PartySlot);
                    _wave2ActivationSec = expire;
                    ResolveOmegaWaves();
                }
                else if (status.StatusId == SidHelloNearWorld)
                {
                    RecordOmegaCandidate(_omegaNearIds, _omegaNearSlots, ref _omegaNearCount, actor.EntityId, actor.PartySlot);
                    ResolveOmegaWaves();
                }
                else if (status.StatusId == SidHelloDistantWorld)
                {
                    RecordOmegaCandidate(_omegaDistantIds, _omegaDistantSlots, ref _omegaDistantCount, actor.EntityId, actor.PartySlot);
                    ResolveOmegaWaves();
                }
                return;
            }

            if (status.StatusId == SidHelloNearWorld)
            {
                _nearTargetId = actor.EntityId;
                _nearJumpsDone = 0;
                _activationSec = expire;
            }
            else if (status.StatusId == SidHelloDistantWorld)
            {
                _distantTargetId = actor.EntityId;
                _distantJumpsDone = 0;
                _activationSec = expire;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidHelloNearWorld:
                case AidHelloNearWorldJump:
                    _nearJumpsDone++;
                    _nearTargetId = cast.TargetEntityId;
                    if (_nearJumpsDone >= 3)
                    {
                        if (_omegaMode && _nearWave2Id != 0UL)
                        {
                            _nearTargetId = _nearWave2Id;
                            _nearWave2Id = 0UL;
                            _nearJumpsDone = 0;
                            _activationSec = _wave2ActivationSec;
                        }
                        else
                        {
                            _nearTargetId = 0UL;
                        }
                    }
                    break;
                case AidHelloDistantWorld:
                case AidHelloDistantWorldJump:
                    _distantJumpsDone++;
                    _distantTargetId = cast.TargetEntityId;
                    if (_distantJumpsDone >= 3)
                    {
                        if (_omegaMode && _distantWave2Id != 0UL)
                        {
                            _distantTargetId = _distantWave2Id;
                            _distantWave2Id = 0UL;
                            _distantJumpsDone = 0;
                            _activationSec = _wave2ActivationSec;
                        }
                        else
                        {
                            _distantTargetId = 0UL;
                        }
                    }
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            if (_nearTargetId == 0UL && _distantTargetId == 0UL)
                return;
            if (_activationSec > 0f && nowSec > _activationSec + 4f)
            {
                _nearTargetId = 0UL;
                _distantTargetId = 0UL;
                return;
            }

            if (_nearTargetId != 0UL && _activationSec - nowSec < 12f)
                EmitChain(sink, in world, _nearTargetId, _nearJumpsDone, isNear: true, _activationSec, AidHelloNearWorld * 8u);
            if (_distantTargetId != 0UL && _activationSec - nowSec < 12f)
                EmitChain(sink, in world, _distantTargetId, _distantJumpsDone, isNear: false, _activationSec, AidHelloDistantWorld * 8u);
        }

        private static void EmitChain(IMechanicSink sink, in EncounterWorldView world, ulong startId, int done, bool isNear, float firstAct, uint idBase)
        {
            var curId = startId;
            if (!world.TryFindActor(curId, out var cur) || !cur.IsAlive)
                return;
            var nowSec = world.NowSec;
            if (done == 0 && cur.EntityId != world.Player.EntityId)
                SubmitCircleSpreadHazard(sink, in world, in cur, 8f, nowSec, MathF.Max(nowSec + 0.5f, firstAct), idBase, 2.5f, actionId: isNear ? AidHelloNearWorld : AidHelloDistantWorld);

            var prevId = curId;
            for (var step = 1; step <= 2; step++)
            {
                if (done > step)
                    continue;
                var nextSlot = isNear
                    ? FindClosestPartySlot(in world, cur.PosXZ, cur.EntityId, prevId)
                    : FindFarthestPartySlot(in world, cur.PosXZ, cur.EntityId, prevId);
                if (nextSlot < 0 || !world.TryGetPartyMember(nextSlot, out var next))
                    break;
                if (next.EntityId != world.Player.EntityId)
                    SubmitCircleSpreadHazard(sink, in world, in next, 4f, nowSec, MathF.Max(nowSec + 0.5f, firstAct + step), idBase + (uint)step, 2.8f, actionId: isNear ? AidHelloNearWorldJump : AidHelloDistantWorldJump);
                prevId = cur.EntityId;
                cur = next;
            }
        }
    }

    // -------------------------------------------------------------------------
    // 11. P5: Run Dynamis Delta
    // -------------------------------------------------------------------------
    private sealed class TopP5DeltaComponent : EncounterComponent
    {
        private struct HyperPulse
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StepRad;
            public float NextHitSec;
            public int Left;
        }

        private struct Puddle
        {
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly float[] _armRot = new float[6];
        private readonly HyperPulse[] _pulses = new HyperPulse[6];
        private int _pulseCount;
        private readonly Puddle[] _puddles = new Puddle[8];
        private int _puddleCount;
        private Vector2 _eyeDir;
        private bool _hasEyeDir;
        private float _deltaStartSec;
        private bool _active;
        private bool _laserActive;
        private Vector2 _laserOrigin;
        private float _laserFacing;
        private float _laserEndSec;
        private bool _swivelActive;
        private Vector2 _swivelOrigin;
        private float _swivelFacing;
        private float _swivelEndSec;
        private bool _monitorActive;
        private ulong _monitorBossId;
        private float _monitorBossAngle;
        private float _monitorEndSec;
        private float _raidwideEndSec;
        private ulong _raidwideSource;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP5DeltaComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_armRot, 0, _armRot.Length);
            _pulseCount = 0;
            _puddleCount = 0;
            _eyeDir = Vector2.Zero;
            _hasEyeDir = false;
            _active = false;
            _laserActive = false;
            _swivelActive = false;
            _monitorActive = false;
            _raidwideEndSec = 0f;
            _raidwideSource = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRunMiDeltaVersion);
            sink.RegisterOwnedActionId(AidDeltaExplosion);
            sink.RegisterOwnedActionId(AidDeltaHyperPulseFirst);
            sink.RegisterOwnedActionId(AidDeltaHyperPulseRest);
            sink.RegisterOwnedActionId(AidDeltaOversampledWaveCannonR);
            sink.RegisterOwnedActionId(AidDeltaOversampledWaveCannonL);
            sink.RegisterOwnedActionId(AidSwivelCannonR);
            sink.RegisterOwnedActionId(AidSwivelCannonL);
            sink.RegisterOwnedHeadmarkerId(IconRotateCW);
            sink.RegisterOwnedHeadmarkerId(IconRotateCCW);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId != PateShow || !_active)
                return;
            if (actor.DataId == OidBeetleHelper)
            {
                _eyeDir = OrthoR(MechanicsMath.NormalizeOrDefault(actor.PosXZ - ArenaCenterXZ, new Vector2(0f, -1f)));
                _hasEyeDir = true;
            }
            else if (actor.DataId == OidFinalHelper)
            {
                _eyeDir = OrthoL(MechanicsMath.NormalizeOrDefault(actor.PosXZ - ArenaCenterXZ, new Vector2(0f, -1f)));
                _hasEyeDir = true;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (!_hasEyeDir || actor.DataId is not (OidLeftArmUnit or OidRightArmUnit))
                return;
            var rot = iconId switch
            {
                IconRotateCW => -20f * (MathF.PI / 180f),
                IconRotateCCW => 20f * (MathF.PI / 180f),
                _ => 0f
            };
            if (rot != 0f)
                _armRot[ClassifyArm(actor.PosXZ - ArenaCenterXZ)] = rot;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidRunMiDeltaVersion:
                    _active = true;
                    _deltaStartSec = nowSec;
                    _raidwideSource = caster.EntityId;
                    _raidwideEndSec = end;
                    _pulseCount = 0;
                    _puddleCount = 0;
                    _hasEyeDir = false;
                    _laserActive = false;
                    _swivelActive = false;
                    _monitorActive = false;
                    Array.Clear(_armRot, 0, _armRot.Length);
                    break;
                case AidDeltaExplosion:
                    if (_puddleCount < _puddles.Length)
                        _puddles[_puddleCount++] = new Puddle { PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ, StartSec = nowSec, EndSec = end };
                    break;
                case AidDeltaHyperPulseFirst:
                    if (_pulseCount < _pulses.Length)
                    {
                        var idx = _hasEyeDir ? ClassifyArm(caster.PosXZ - ArenaCenterXZ) : 0;
                        _pulses[_pulseCount++] = new HyperPulse
                        {
                            CasterId = caster.EntityId,
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            StepRad = _armRot[idx],
                            NextHitSec = end,
                            Left = 6
                        };
                    }
                    break;
                case AidDeltaOversampledWaveCannonR:
                case AidDeltaOversampledWaveCannonL:
                    _monitorActive = true;
                    _monitorBossId = caster.EntityId;
                    _monitorBossAngle = cast.ActionId == AidDeltaOversampledWaveCannonL ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                    _monitorEndSec = end;
                    break;
                case AidSwivelCannonR:
                case AidSwivelCannonL:
                    _swivelActive = true;
                    _swivelOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _swivelFacing = cast.RotationRad;
                    _swivelEndSec = end;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidSwivelCannonR or AidSwivelCannonL)
                _swivelActive = false;
            else if (cast.ActionId == AidDeltaExplosion)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _puddleCount - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_puddles[i].PosXZ, pos) < 1f)
                    {
                        _puddles[i] = _puddles[--_puddleCount];
                        break;
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidDeltaHyperPulseFirst or AidDeltaHyperPulseRest)
            {
                for (var i = _pulseCount - 1; i >= 0; i--)
                {
                    if (_pulses[i].CasterId != caster.EntityId)
                        continue;
                    _pulses[i].Left--;
                    if (_pulses[i].Left <= 0)
                        _pulses[i] = _pulses[--_pulseCount];
                    else
                    {
                        _pulses[i].FacingRad = MechanicsMath.NormalizeSignedAngle(_pulses[i].FacingRad + _pulses[i].StepRad);
                        _pulses[i].NextHitSec = nowSec + 0.6f;
                    }
                    return;
                }
            }
            else if (cast.ActionId == AidOpticalLaser)
                _laserActive = false;
            else if (cast.ActionId == AidOversampledWaveCannonAOE)
                _monitorActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            if (_active && nowSec > _deltaStartSec + 65f)
                _active = false;
            if (_active && _hasEyeDir && !_laserActive && nowSec < _deltaStartSec + 25f)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId == OidOpticalUnit)
                    {
                        _laserActive = true;
                        _laserOrigin = world.Actors[i].PosXZ;
                        _laserFacing = world.Actors[i].FacingRad;
                        _laserEndSec = _deltaStartSec + 28f;
                        break;
                    }
                }
            }
            for (var i = _pulseCount - 1; i >= 0; i--)
            {
                if (nowSec > _pulses[i].NextHitSec + 1.5f)
                    _pulses[i] = _pulses[--_pulseCount];
            }
            if (_monitorActive && nowSec > _monitorEndSec + 0.5f)
                _monitorActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            if (_raidwideEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _raidwideSource, 0UL, AidRunMiDeltaVersion, _raidwideEndSec, 4, "top_p5_delta");
            if (_laserActive && _laserEndSec > nowSec)
                sink.SubmitHazard(HazardSpec.Rect(_laserOrigin, _laserFacing, 100f, 8f, nowSec, _laserEndSec, id: AidOpticalLaser + 1000u, dangerWeight: 2.2f, actionId: AidOpticalLaser));
            for (var i = 0; i < _puddleCount; i++)
                sink.SubmitHazard(HazardSpec.Circle(_puddles[i].PosXZ, 3f, _puddles[i].StartSec, _puddles[i].EndSec, id: AidDeltaExplosion * 16u + (uint)i, dangerWeight: 2.0f, actionId: AidDeltaExplosion));
            for (var i = 0; i < _pulseCount; i++)
            {
                var p = _pulses[i];
                var activeActionId = p.Left == 6 ? AidDeltaHyperPulseFirst : AidDeltaHyperPulseRest;
                sink.SubmitHazard(HazardSpec.Rect(p.OriginXZ, p.FacingRad, 100f, 4f, nowSec, p.NextHitSec, id: AidDeltaHyperPulseFirst * 16u + (uint)i, dangerWeight: 3.0f, actionId: activeActionId));
                for (var f = 1; f <= 3 && f < p.Left; f++)
                {
                    var fAng = MechanicsMath.NormalizeSignedAngle(p.FacingRad + (p.StepRad * f));
                    var fStart = p.NextHitSec + ((f - 1) * 0.6f);
                    var fHit = p.NextHitSec + (f * 0.6f);
                    sink.SubmitFutureHazard(HazardSpec.Rect(p.OriginXZ, fAng, 100f, 4f, fStart, fHit, id: AidDeltaHyperPulseRest * 16u + (uint)(i * 3 + f), dangerWeight: 2.2f, actionId: AidDeltaHyperPulseRest));
                }
            }
            if (_monitorActive && world.TryFindActor(_monitorBossId, out var boss))
            {
                var dir = MechanicsMath.NormalizeSignedAngle(boss.FacingRad + _monitorBossAngle);
                sink.SubmitHazard(HazardSpec.Rect(boss.PosXZ, dir, 50f, 50f, nowSec, _monitorEndSec, id: AidDeltaOversampledWaveCannonR, dangerWeight: 1.6f, actionId: AidDeltaOversampledWaveCannonR));
            }
            if (_swivelActive)
                sink.SubmitHazard(HazardSpec.Cone(_swivelOrigin, _swivelFacing, 60f, 105f * (MathF.PI / 180f), nowSec, _swivelEndSec, id: AidSwivelCannonR, dangerWeight: 2.5f, actionId: AidSwivelCannonR));
        }

        private int ClassifyArm(Vector2 offset)
        {
            var dot = Vector2.Dot(_eyeDir, offset);
            if (dot > 19f) return 0;
            if (dot < -19f) return 3;
            var leftDot = Vector2.Dot(OrthoL(_eyeDir), offset);
            return dot > 0f ? (leftDot > 0f ? 1 : 5) : (leftDot > 0f ? 2 : 4);
        }
    }

    // -------------------------------------------------------------------------
    // 12. P5: Run Dynamis Sigma (WaveCannon + HyperPulse + Towers + Discharger + Rear Lasers + Double AOE)
    // -------------------------------------------------------------------------
    private sealed class TopP5SigmaComponent : EncounterComponent
    {
        private struct TowerEntry
        {
            public Vector2 PosXZ;
            public int Soakers;
        }

        private struct LaserSeq
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StepRad;
            public float NextHitSec;
            public int Left;
        }

        private readonly byte[] _order = new byte[8];
        private readonly TowerEntry[] _towers = new TowerEntry[8];
        private int _towerCount;
        private int _soakerSum;
        private float _towerResolveSec;
        private PartyBitMask _waveCannonMask;
        private bool _waveCannonActive;
        private ulong _waveCannonSource;
        private readonly ulong[] _orderPendingIds = new ulong[8];
        private readonly byte[] _orderPendingVals = new byte[8];
        private int _orderPendingCount;
        private readonly ulong[] _waveCannonPendingIds = new ulong[8];
        private int _waveCannonPendingCount;
        private float _waveCannonEndSec;
        private ulong _hpSource;
        private ulong _hpTarget;
        private float _hpEndSec;
        private byte _glitch;
        private float _dischargerStartSec;
        private float _dischargerEndSec;
        private LaserSeq _lasers;
        private bool _lasersActive;
        private bool _lasersDirConfirmed;
        private float _lasersLastStepSec;
        private float _lasersLastCastFacing;
        private bool _doubleAoeActive;
        private byte _doubleAoeKind; // 3=LeftRight, 4=Cross
        private Vector2 _doubleAoeOrigin;
        private float _doubleAoeFacing;
        private float _doubleAoeEndSec;
        private float _raidwideEndSec;
        private ulong _raidwideSource;
        private bool _active;
        private float _sigmaStartSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP5SigmaComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_order, 0, _order.Length);
            _towerCount = 0;
            _soakerSum = 0;
            _towerResolveSec = 0f;
            _waveCannonMask = PartyBitMask.Empty;
            _orderPendingCount = 0;
            _waveCannonPendingCount = 0;
            _waveCannonActive = false;
            _hpSource = 0UL;
            _hpTarget = 0UL;
            _hpEndSec = 0f;
            _glitch = 0;
            _dischargerStartSec = 0f;
            _dischargerEndSec = 0f;
            _lasersActive = false;
            _lasersDirConfirmed = false;
            _lasersLastStepSec = 0f;
            _lasersLastCastFacing = 0f;
            _doubleAoeActive = false;
            _raidwideEndSec = 0f;
            _raidwideSource = 0UL;
            _active = false;
            _sigmaStartSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRunMiSigmaVersion);
            sink.RegisterOwnedActionId(AidSigmaWaveCannon);
            sink.RegisterOwnedActionId(AidSigmaWaveCannonAOE);
            sink.RegisterOwnedActionId(AidSigmaHyperPulse);
            sink.RegisterOwnedActionId(AidStorageViolation2);
            sink.RegisterOwnedActionId(AidRearLasersFirst);
            sink.RegisterOwnedActionId(AidRearLasersRest);
            sink.RegisterOwnedHeadmarkerId(IconSigmaWaveCannon);
            sink.RegisterOwnedTetherId(TetherSigmaHyperPulse);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidMidGlitch) _glitch = 1;
            else if (status.StatusId == SidRemoteGlitch) _glitch = 2;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var o = PartySynergyOrderFromIcon(iconId);
            if (o != 0)
            {
                if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                    AddPendingIconOrder(_orderPendingIds, _orderPendingVals, ref _orderPendingCount, targetEntityId, o);
                else if ((uint)actor.PartySlot < 8u)
                    _order[actor.PartySlot] = o;
                return;
            }
            if (iconId == IconSigmaWaveCannon)
            {
                if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                    AddPendingIconTarget(_waveCannonPendingIds, ref _waveCannonPendingCount, targetEntityId);
                else if ((uint)actor.PartySlot < 8u)
                    _waveCannonMask = _waveCannonMask.With(actor.PartySlot);
                return;
            }
            if (actor.DataId == OidRearPowerUnit)
            {
                var rot = iconId switch
                {
                    IconRotateCW => -9f * (MathF.PI / 180f),
                    IconRotateCCW => 9f * (MathF.PI / 180f),
                    _ => 0f
                };
                if (rot != 0f)
                {
                    _lasers = new LaserSeq
                    {
                        OriginXZ = actor.PosXZ,
                        FacingRad = actor.FacingRad,
                        StepRad = rot,
                        NextHitSec = nowSec + 10.1f,
                        Left = 14
                    };
                    _lasersActive = true;
                    _lasersDirConfirmed = true;
                    _lasersLastStepSec = 0f;
                    _lasersLastCastFacing = actor.FacingRad;
                }
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherSigmaHyperPulse)
            {
                _hpSource = source.EntityId;
                _hpTarget = tether.TargetEntityId;
                _hpEndSec = nowSec + 9f;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (!_active)
                return;
            var soakers = actor.DataId switch
            {
                OidTower2 => 1,
                OidTower3 => 2,
                _ => 0
            };
            if (soakers > 0 && _towerCount < _towers.Length)
            {
                _towers[_towerCount++] = new TowerEntry { PosXZ = actor.PosXZ, Soakers = soakers };
                _soakerSum += soakers;
                if (_towerResolveSec <= nowSec)
                    _towerResolveSec = nowSec + 8.5f;
                if (_soakerSum >= 8)
                {
                    _dischargerStartSec = nowSec;
                    _dischargerEndSec = nowSec + 5.9f;
                    _towerResolveSec = nowSec + 8.5f;
                }
            }
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (!_active || timelineId != PateShow || actor.DataId != OidBossP5)
                return;
            _doubleAoeActive = true;
            _doubleAoeKind = (byte)(actor.ModelState == 4 ? 3 : 4);
            _doubleAoeOrigin = actor.PosXZ;
            _doubleAoeFacing = actor.FacingRad;
            _doubleAoeEndSec = nowSec + 15.1f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidRunMiSigmaVersion:
                    Reset();
                    _active = true;
                    _sigmaStartSec = nowSec;
                    _raidwideSource = caster.EntityId;
                    _raidwideEndSec = end;
                    break;
                case AidSigmaWaveCannon:
                    _waveCannonActive = true;
                    _waveCannonSource = caster.EntityId;
                    _waveCannonEndSec = end;
                    break;
                case AidRearLasersFirst:
                    if (!_lasersActive)
                    {
                        _lasers = new LaserSeq
                        {
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            StepRad = 9f * (MathF.PI / 180f),
                            NextHitSec = end,
                            Left = 14
                        };
                        _lasersActive = true;
                        _lasersDirConfirmed = false;
                        _lasersLastStepSec = 0f;
                        _lasersLastCastFacing = cast.RotationRad;
                    }
                    else
                    {
                        _lasers.NextHitSec = end;
                    }
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidSigmaWaveCannonAOE:
                    _waveCannonActive = false;
                    _waveCannonMask = PartyBitMask.Empty;
                    _waveCannonPendingCount = 0;
                    break;
                case AidSigmaHyperPulse:
                    _hpEndSec = 0f;
                    break;
                case AidStorageViolation1:
                case AidStorageViolation2:
                case AidStorageViolationObliteration:
                    _towerCount = 0;
                    _soakerSum = 0;
                    break;
                case AidDischarger:
                    _dischargerEndSec = 0f;
                    break;
                case AidRearLasersFirst:
                case AidRearLasersRest:
                    if (_lasersActive)
                    {
                        if (_lasersLastStepSec > 0f && nowSec - _lasersLastStepSec < 0.25f)
                            break;
                        _lasersLastStepSec = nowSec;
                        var actualFacing = caster.FacingRad;
                        if (cast.ActionId == AidRearLasersFirst)
                        {
                            _lasersLastCastFacing = actualFacing;
                        }
                        else if (!_lasersDirConfirmed)
                        {
                            var delta = MechanicsMath.NormalizeSignedAngle(actualFacing - _lasersLastCastFacing);
                            if (MathF.Abs(delta) >= 4f * (MathF.PI / 180f))
                            {
                                _lasers.StepRad = delta < 0f ? -9f * (MathF.PI / 180f) : 9f * (MathF.PI / 180f);
                                _lasersDirConfirmed = true;
                                _lasers.FacingRad = actualFacing;
                            }
                        }
                        _lasers.Left--;
                        if (_lasers.Left <= 0)
                            _lasersActive = false;
                        else
                        {
                            _lasers.FacingRad = MechanicsMath.NormalizeSignedAngle(_lasers.FacingRad + _lasers.StepRad);
                            _lasers.NextHitSec = nowSec + 0.58f;
                        }
                    }
                    break;
                case AidSuperliminalSteel:
                case AidOptimizedBlizzard:
                    if (_active)
                        _doubleAoeActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            if (_orderPendingCount > 0)
                FlushPendingIconOrders(in world, _orderPendingIds, _orderPendingVals, ref _orderPendingCount, _order);
            if (_waveCannonPendingCount > 0)
                FlushPendingIconMask(in world, _waveCannonPendingIds, ref _waveCannonPendingCount, ref _waveCannonMask);
            if (_active && nowSec > _sigmaStartSec + 75f)
                _active = false;
            if (_dischargerEndSec > 0f && nowSec > _dischargerEndSec + 0.3f)
                _dischargerEndSec = 0f;
            if (_lasersActive && nowSec > _lasers.NextHitSec + 2f)
                _lasersActive = false;
            if (_doubleAoeActive && nowSec > _doubleAoeEndSec + 0.5f)
                _doubleAoeActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            if (_raidwideEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _raidwideSource, 0UL, AidRunMiSigmaVersion, _raidwideEndSec, 4, "top_p5_sigma");

            if (_waveCannonActive && world.TryFindActor(_waveCannonSource, out var wcSrc))
            {
                for (var s = 0; s < 8; s++)
                {
                    if (!_waveCannonMask.Has(s) || !world.TryGetPartyMember(s, out var m) || !m.IsAlive || m.EntityId == world.Player.EntityId)
                        continue;
                    var ang = MechanicsMath.FacingBetween(wcSrc.PosXZ, m.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(wcSrc.PosXZ, ang, 100f, 22.5f * (MathF.PI / 180f), nowSec, _waveCannonEndSec, HazardCertainty.AllyOwnedDynamic, m.EntityId, AidSigmaWaveCannonAOE * 8u + (uint)s, 1.8f, actionId: AidSigmaWaveCannonAOE));
                }
                if ((uint)world.PlayerSlot < 8u && _glitch != 0)
                {
                    var myOrder = _order[world.PlayerSlot];
                    for (var s = 0; s < 8 && myOrder != 0; s++)
                    {
                        if (s != world.PlayerSlot && _order[s] == myOrder && world.TryGetPartyMember(s, out var partner))
                        {
                            EmitGlitchBand(in world, sink, nowSec, _glitch, partner.EntityId, AidRunMiSigmaVersion);
                            break;
                        }
                    }
                }
            }

            if (_hpEndSec > nowSec && world.TryFindActor(_hpSource, out var hpSrc) && world.TryFindActor(_hpTarget, out var hpTgt) && hpTgt.EntityId != world.Player.EntityId)
            {
                var ang = MechanicsMath.FacingBetween(hpSrc.PosXZ, hpTgt.PosXZ);
                sink.SubmitHazard(HazardSpec.Rect(hpSrc.PosXZ, ang, 100f, 3f, nowSec, _hpEndSec, certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: hpTgt.EntityId, id: AidSigmaHyperPulse, dangerWeight: 1.8f, actionId: AidSigmaHyperPulse));
            }

            if (_towerCount > 0)
            {
                var center = GetArenaCenter(in world);
                var sigmaRule = Module.ActiveStrategy.GetOption("p5.sigma_towers", "standard");
                var useGame8 = string.Equals(sigmaRule, "game8", StringComparison.OrdinalIgnoreCase);
                Span<PartyPosition> roleOrder = stackalloc PartyPosition[8];
                FillStandardRoleOrder(useGame8, roleOrder);

                Span<int> sortedIdx = stackalloc int[8];
                Span<float> sortKey = stackalloc float[8];
                var count = Math.Min(_towerCount, 8);
                for (var i = 0; i < count; i++)
                {
                    sortedIdx[i] = i;
                    var ang = ClockAngleFromNorth(_towers[i].PosXZ - center);
                    sortKey[i] = useGame8 ? ((MathF.PI * 2f) - ang) : ang;
                }
                for (var i = 0; i < count - 1; i++)
                {
                    for (var j = i + 1; j < count; j++)
                    {
                        if (sortKey[j] < sortKey[i])
                        {
                            (sortKey[i], sortKey[j]) = (sortKey[j], sortKey[i]);
                            (sortedIdx[i], sortedIdx[j]) = (sortedIdx[j], sortedIdx[i]);
                        }
                    }
                }

                var towerSlots = default(SlotCandidateBuffer8);
                var soakerCursor = 0;
                for (var i = 0; i < count; i++)
                {
                    var t = _towers[sortedIdx[i]];
                    var req = (byte)Math.Clamp(t.Soakers, 1, 8);
                    var pref = roleOrder[Math.Min(soakerCursor, roleOrder.Length - 1)];
                    soakerCursor += req;
                    towerSlots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = 3.0f,
                        PreferredPosition = pref,
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true,
                        MinSoakers = req,
                        MaxSoakers = req
                    };
                }

                var resolveSec = _towerResolveSec > nowSec ? _towerResolveSec : nowSec + 8f;
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidRunMiSigmaVersion,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)count,
                    Slots = towerSlots,
                    ResolveAtSec = resolveSec,
                    AllowedPartyMask = PartyBitMask.All8
                });
            }

            if (_dischargerEndSec > nowSec)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = GetArenaCenter(in world),
                    DistanceYalms = 13f,
                    StartSec = _dischargerStartSec,
                    EndSec = _dischargerEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_lasersActive)
            {
                var nextHitSec = _lasers.NextHitSec;
                var laserActionId = _lasers.Left == 14 ? AidRearLasersFirst : AidRearLasersRest;
                if (nextHitSec > nowSec)
                    sink.SubmitHazard(HazardSpec.Rect(_lasers.OriginXZ, _lasers.FacingRad, 25f, 6f, MathF.Max(nowSec, nextHitSec - 1.15f), nextHitSec, backLengthYalms: 25f, id: AidRearLasersFirst, dangerWeight: 2.2f, actionId: laserActionId));
                for (var f = 1; f <= 2 && f < _lasers.Left; f++)
                {
                    var fAng = MechanicsMath.NormalizeSignedAngle(_lasers.FacingRad + (_lasers.StepRad * f));
                    var fHit = nextHitSec + (f * 0.58f);
                    if (fHit <= nowSec)
                        continue;
                    sink.SubmitFutureHazard(HazardSpec.Rect(_lasers.OriginXZ, fAng, 25f, 6f, fHit - 0.3f, fHit, backLengthYalms: 25f, id: AidRearLasersRest + (uint)f, dangerWeight: 1.5f, actionId: AidRearLasersRest));
                }
            }

            if (_doubleAoeActive)
            {
                if (_doubleAoeKind == 3)
                    SubmitSuperliminalSteelRects(sink, _doubleAoeOrigin, _doubleAoeFacing, nowSec, _doubleAoeEndSec, 0x7B5000u, 2.0f);
                else
                    sink.SubmitHazard(HazardSpec.Cross(_doubleAoeOrigin, _doubleAoeFacing, 100f, 5f, nowSec, _doubleAoeEndSec, id: 0x7B5002u, dangerWeight: 2.0f, actionId: AidOptimizedBlizzard));
            }
        }
    }

    // -------------------------------------------------------------------------
    // 13. P5: Run Dynamis Omega + Blind Faith
    // -------------------------------------------------------------------------
    private sealed class TopP5OmegaComponent : EncounterComponent
    {
        private struct DoubleAoe
        {
            public byte Kind;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private struct ConeWave
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly DoubleAoe[] _doubleAoes = new DoubleAoe[8];
        private int _doubleAoeCount;
        internal bool HasActiveDoubleAoe => _doubleAoeCount > 0;
        internal bool IsActive => _active;
        private readonly ConeWave[] _diffuse = new ConeWave[4];
        private int _diffuseCount;
        private bool _active;
        private float _startSec;
        private float _raidwideEndSec;
        private ulong _raidwideSource;
        private bool _monitorActive;
        private ulong _monitorBossId;
        private float _monitorBossAngle;
        private float _monitorEndSec;
        private ulong _blasterSource;
        private ulong _blasterT1;
        private ulong _blasterT2;
        private float _blasterEndSec;
        private float _blindFaithEndSec;
        private ulong _blindFaithSource;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP5OmegaComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _doubleAoeCount = 0;
            _diffuseCount = 0;
            _active = false;
            _startSec = 0f;
            _raidwideEndSec = 0f;
            _monitorActive = false;
            _blasterT1 = 0UL;
            _blasterT2 = 0UL;
            _blasterEndSec = 0f;
            _blindFaithEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRunMiOmegaVersion);
            sink.RegisterOwnedActionId(AidOmegaDiffuseWaveCannonFront);
            sink.RegisterOwnedActionId(AidOmegaDiffuseWaveCannonSides);
            sink.RegisterOwnedActionId(AidOmegaDiffuseWaveCannonRepeatFront);
            sink.RegisterOwnedActionId(AidOmegaDiffuseWaveCannonRepeatSides);
            sink.RegisterOwnedActionId(AidOmegaDiffuseWaveCannonAOE);
            sink.RegisterOwnedActionId(AidOmegaBlaster);
            sink.RegisterOwnedActionId(AidOmegaBlasterAOE);
            sink.RegisterOwnedActionId(AidBlindFaith);
            sink.RegisterOwnedActionId(AidBlindFaithSuccess);
            sink.RegisterOwnedActionId(AidBlindFaithFail);
            sink.RegisterOwnedActionId(AidBeyondStrength);
            sink.RegisterOwnedActionId(AidEfficientBladework);
            sink.RegisterOwnedActionId(AidSuperliminalSteel);
            sink.RegisterOwnedActionId(AidSuperliminalSteelL);
            sink.RegisterOwnedActionId(AidSuperliminalSteelR);
            sink.RegisterOwnedActionId(AidOptimizedBlizzard);
            sink.RegisterOwnedTetherId(TetherBlaster);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (!_active || timelineId != PateShow || _doubleAoeCount >= _doubleAoes.Length)
                return;
            byte kind = 0;
            if (actor.DataId == OidOmegaMP5)
                kind = (byte)(actor.ModelState == 4 ? 1 : 2);
            else if (actor.DataId == OidOmegaFP5)
                kind = (byte)(actor.ModelState == 4 ? 3 : 4);
            if (kind != 0)
            {
                _doubleAoes[_doubleAoeCount++] = new DoubleAoe
                {
                    Kind = kind,
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    StartSec = nowSec,
                    EndSec = nowSec + 13.2f
                };
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (!_active || tether.TetherId != TetherBlaster)
                return;
            _blasterSource = source.EntityId;
            if (_blasterT1 == 0UL || _blasterT1 == tether.TargetEntityId)
                _blasterT1 = tether.TargetEntityId;
            else
                _blasterT2 = tether.TargetEntityId;
            _blasterEndSec = nowSec + 12.2f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidRunMiOmegaVersion:
                    Reset();
                    _active = true;
                    _startSec = nowSec;
                    _raidwideSource = caster.EntityId;
                    _raidwideEndSec = end;
                    break;
                case AidOmegaDiffuseWaveCannonFront:
                case AidOmegaDiffuseWaveCannonSides:
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var first = cast.RotationRad + (cast.ActionId == AidOmegaDiffuseWaveCannonFront ? 0f : MathF.PI * 0.5f);
                    var act1 = end + 1.1f;
                    var act2 = end + 5.2f;
                    _diffuseCount = 0;
                    _diffuse[_diffuseCount++] = new ConeWave { OriginXZ = pos, FacingRad = first, EndSec = act1 };
                    _diffuse[_diffuseCount++] = new ConeWave { OriginXZ = pos, FacingRad = MechanicsMath.NormalizeSignedAngle(first + MathF.PI), EndSec = act1 };
                    _diffuse[_diffuseCount++] = new ConeWave { OriginXZ = pos, FacingRad = MechanicsMath.NormalizeSignedAngle(first + (MathF.PI * 0.5f)), EndSec = act2 };
                    _diffuse[_diffuseCount++] = new ConeWave { OriginXZ = pos, FacingRad = MechanicsMath.NormalizeSignedAngle(first - (MathF.PI * 0.5f)), EndSec = act2 };
                    break;
                }
                case AidDeltaOversampledWaveCannonR:
                case AidDeltaOversampledWaveCannonL:
                    if (_active)
                    {
                        _monitorActive = true;
                        _monitorBossId = caster.EntityId;
                        _monitorBossAngle = cast.ActionId == AidDeltaOversampledWaveCannonL ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                        _monitorEndSec = end;
                    }
                    break;
                case AidBlindFaith:
                    _blindFaithSource = caster.EntityId;
                    _blindFaithEndSec = end;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidOmegaDiffuseWaveCannonAOE:
                    for (var i = _diffuseCount - 1; i >= 0; i--)
                    {
                        if (MathF.Abs(MechanicsMath.AngleDelta(_diffuse[i].FacingRad, cast.RotationRad)) < 0.15f)
                        {
                            _diffuse[i] = _diffuse[--_diffuseCount];
                            return;
                        }
                    }
                    break;
                case AidOmegaBlasterAOE:
                    _blasterT1 = 0UL;
                    _blasterT2 = 0UL;
                    _blasterEndSec = 0f;
                    break;
                case AidOversampledWaveCannonAOE:
                    _monitorActive = false;
                    break;
                case AidBlindFaithSuccess:
                case AidBlindFaithFail:
                    _blindFaithEndSec = 0f;
                    break;
                case AidBeyondStrength:
                    RemoveEarliestDoubleAoe(1);
                    break;
                case AidEfficientBladework:
                    RemoveEarliestDoubleAoe(2);
                    break;
                case AidSuperliminalSteel:
                case AidSuperliminalSteelL:
                case AidSuperliminalSteelR:
                    RemoveEarliestDoubleAoe(3);
                    break;
                case AidOptimizedBlizzard:
                    RemoveEarliestDoubleAoe(4);
                    break;
            }
        }

        private void RemoveEarliestDoubleAoe(byte kind)
        {
            var bestIdx = -1;
            var bestEnd = float.MaxValue;
            for (var i = 0; i < _doubleAoeCount; i++)
            {
                if (_doubleAoes[i].Kind == kind && _doubleAoes[i].EndSec < bestEnd)
                {
                    bestEnd = _doubleAoes[i].EndSec;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
                _doubleAoes[bestIdx] = _doubleAoes[--_doubleAoeCount];
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            if (_active && nowSec > _startSec + 75f)
                _active = false;
            for (var i = _doubleAoeCount - 1; i >= 0; i--)
            {
                if (nowSec > _doubleAoes[i].EndSec + 0.3f)
                    _doubleAoes[i] = _doubleAoes[--_doubleAoeCount];
            }
            for (var i = _diffuseCount - 1; i >= 0; i--)
            {
                if (nowSec > _diffuse[i].EndSec + 0.3f)
                    _diffuse[i] = _diffuse[--_diffuseCount];
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            if (_raidwideEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _raidwideSource, 0UL, AidRunMiOmegaVersion, _raidwideEndSec, 4, "top_p5_omega");
            if (_blindFaithEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _blindFaithSource, 0UL, AidBlindFaith, _blindFaithEndSec, 5, "top_p5_blind_faith");

            if (_doubleAoeCount > 0)
            {
                var minDoubleEnd = _doubleAoes[0].EndSec;
                for (var i = 1; i < _doubleAoeCount; i++)
                {
                    if (_doubleAoes[i].EndSec < minDoubleEnd)
                        minDoubleEnd = _doubleAoes[i].EndSec;
                }
                for (var i = 0; i < _doubleAoeCount; i++)
                {
                    var a = _doubleAoes[i];
                    var idBase = 0x7B5A00u + (uint)(i * 4);
                    var isCurrentWave = a.EndSec <= minDoubleEnd + 1.0f;
                    if (a.Kind == 3)
                    {
                        if (isCurrentWave)
                        {
                            SubmitSuperliminalSteelRects(sink, a.OriginXZ, a.FacingRad, a.StartSec, a.EndSec, idBase, 2.0f);
                        }
                        else
                        {
                            var leftRot = MechanicsMath.NormalizeSignedAngle(a.FacingRad + (MathF.PI * 0.5f));
                            var rightRot = MechanicsMath.NormalizeSignedAngle(a.FacingRad - (MathF.PI * 0.5f));
                            sink.SubmitFutureHazard(HazardSpec.Rect(a.OriginXZ + (MechanicsMath.DirectionFromFacing(leftRot) * 4f), leftRot, 36f, 40f, a.StartSec, a.EndSec, id: idBase, dangerWeight: 2.0f, actionId: AidSuperliminalSteelL));
                            sink.SubmitFutureHazard(HazardSpec.Rect(a.OriginXZ + (MechanicsMath.DirectionFromFacing(rightRot) * 4f), rightRot, 36f, 40f, a.StartSec, a.EndSec, id: idBase + 1u, dangerWeight: 2.0f, actionId: AidSuperliminalSteelR));
                        }
                        continue;
                    }

                    var h = a.Kind switch
                    {
                        1 => HazardSpec.Donut(a.OriginXZ, 10f, 40f, a.StartSec, a.EndSec, id: idBase, dangerWeight: 2.0f, actionId: AidBeyondStrength),
                        2 => HazardSpec.Circle(a.OriginXZ, 10f, a.StartSec, a.EndSec, id: idBase, dangerWeight: 2.0f, actionId: AidEfficientBladework),
                        _ => HazardSpec.Cross(a.OriginXZ, a.FacingRad, 100f, 5f, a.StartSec, a.EndSec, id: idBase, dangerWeight: 2.0f, actionId: AidOptimizedBlizzard)
                    };
                    if (isCurrentWave)
                        sink.SubmitHazard(in h);
                    else
                        sink.SubmitFutureHazard(in h);
                }
            }

            if (_diffuseCount > 0)
            {
                var minEnd = _diffuse[0].EndSec;
                for (var i = 1; i < _diffuseCount; i++)
                {
                    if (_diffuse[i].EndSec < minEnd)
                        minEnd = _diffuse[i].EndSec;
                }
                for (var i = 0; i < _diffuseCount; i++)
                {
                    var d = _diffuse[i];
                    var h = HazardSpec.Cone(d.OriginXZ, d.FacingRad, 100f, MathF.PI / 3f, nowSec, d.EndSec, id: AidOmegaDiffuseWaveCannonAOE * 8u + (uint)i, dangerWeight: 2.0f, actionId: AidOmegaDiffuseWaveCannonAOE);
                    if (d.EndSec <= minEnd + 0.5f)
                        sink.SubmitHazard(h);
                    else
                        sink.SubmitFutureHazard(h);
                }
            }

            if (_monitorActive && world.TryFindActor(_monitorBossId, out var boss))
            {
                var dir = MechanicsMath.NormalizeSignedAngle(boss.FacingRad + _monitorBossAngle);
                sink.SubmitHazard(HazardSpec.Rect(boss.PosXZ, dir, 50f, 50f, nowSec, _monitorEndSec, id: 0x7B5B00u, dangerWeight: 1.8f, actionId: AidOversampledWaveCannonAOE));
            }

            if (_blasterEndSec > nowSec)
            {
                if (_blasterT1 != 0UL && world.TryFindActor(_blasterT1, out var b1) && b1.EntityId != world.Player.EntityId)
                    SubmitCircleSpreadHazard(sink, in world, in b1, 15f, nowSec, _blasterEndSec, AidOmegaBlasterAOE * 4u, 2.2f, actionId: AidOmegaBlasterAOE);
                if (_blasterT2 != 0UL && world.TryFindActor(_blasterT2, out var b2) && b2.EntityId != world.Player.EntityId)
                    SubmitCircleSpreadHazard(sink, in world, in b2, 15f, nowSec, _blasterEndSec, AidOmegaBlasterAOE * 4u + 1u, 2.2f, actionId: AidOmegaBlasterAOE);
            }
        }
    }

    // -------------------------------------------------------------------------
    // 14. P6: Cosmo Memory + Flash Gale + Cosmo Arrow + Cosmo Dive
    // -------------------------------------------------------------------------
    private sealed class TopP6CosmoArrowDiveComponent : EncounterComponent
    {
        private struct ArrowLine
        {
            public bool IsFirst;
            public Vector2 NextPosXZ;
            public float FacingRad;
            public Vector2 AdvanceDir;
            public float NextHitSec;
            public int Left;
        }

        private readonly ArrowLine[] _lines = new ArrowLine[16];
        private int _lineCount;
        private float _cosmoMemoryEndSec;
        private ulong _cosmoMemorySource;
        private float _cosmoDiveEndSec;
        private ulong _cosmoDiveSource;
        private float _flashGaleActiveUntil;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP6CosmoArrowDiveComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _lineCount = 0;
            _cosmoMemoryEndSec = 0f;
            _cosmoDiveEndSec = 0f;
            _flashGaleActiveUntil = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidP6CosmoMemory);
            sink.RegisterOwnedActionId(AidFlashGale);
            sink.RegisterOwnedActionId(AidCosmoArrow);
            sink.RegisterOwnedActionId(AidCosmoArrowFirst);
            sink.RegisterOwnedActionId(AidCosmoArrowRest);
            sink.RegisterOwnedActionId(AidCosmoDive);
            sink.RegisterOwnedActionId(AidCosmoDiveTankbuster);
            sink.RegisterOwnedActionId(AidCosmoDiveStack);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            switch (cast.ActionId)
            {
                case AidP6CosmoMemory:
                    _cosmoMemorySource = caster.EntityId;
                    _cosmoMemoryEndSec = end;
                    break;
                case AidCosmoArrowFirst:
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var off = pos - ArenaCenterXZ;
                    var ax = MathF.Abs(off.X);
                    var az = MathF.Abs(off.Y);
                    if (ax < 5f)
                    {
                        AddArrow(true, pos, cast.RotationRad, new Vector2(1f, 0f), end, 4);
                        AddArrow(true, pos, cast.RotationRad, new Vector2(-1f, 0f), end, 4);
                    }
                    else if (az < 5f)
                    {
                        AddArrow(true, pos, cast.RotationRad, new Vector2(0f, 1f), end, 4);
                        AddArrow(true, pos, cast.RotationRad, new Vector2(0f, -1f), end, 4);
                    }
                    else if (ax < 18f)
                        AddArrow(true, pos, cast.RotationRad, new Vector2(off.X < 0f ? 1f : -1f, 0f), end, 7);
                    else if (az < 18f)
                        AddArrow(true, pos, cast.RotationRad, new Vector2(0f, off.Y < 0f ? 1f : -1f), end, 7);
                    break;
                }
                case AidCosmoDive:
                    _cosmoDiveSource = caster.EntityId;
                    _cosmoDiveEndSec = end + 2.5f;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidP6CosmoMemory)
                _cosmoMemoryEndSec = 0f;
            else if (cast.ActionId is AidCosmoDiveTankbuster or AidCosmoDiveStack)
                _cosmoDiveEndSec = 0f;
            else if (cast.ActionId == AidFlashGale)
                _flashGaleActiveUntil = nowSec + 3.5f;
            else if (cast.ActionId is AidCosmoArrowFirst or AidCosmoArrowRest)
            {
                var dist = cast.ActionId == AidCosmoArrowFirst ? 7.5f : 5f;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _lineCount - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) > 2.25f)
                        continue;
                    if (MathF.Abs(MechanicsMath.AngleDelta(_lines[i].FacingRad, cast.RotationRad)) > 0.15f)
                        continue;
                    _lines[i].Left--;
                    if (_lines[i].Left <= 0)
                        _lines[i] = _lines[--_lineCount];
                    else
                    {
                        _lines[i].IsFirst = false;
                        _lines[i].NextPosXZ += _lines[i].AdvanceDir * dist;
                        _lines[i].NextHitSec = nowSec + 2f;
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _lineCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].NextHitSec + 2f)
                    _lines[i] = _lines[--_lineCount];
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            if (_cosmoMemoryEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _cosmoMemorySource, 0UL, AidP6CosmoMemory, _cosmoMemoryEndSec, 5, "top_p6_cosmo_memory_lb3");

            for (var i = 0; i < _lineCount; i++)
            {
                var l = _lines[i];
                var len = l.IsFirst ? 40f : 100f;
                var hw = l.IsFirst ? 5f : 2.5f;
                sink.SubmitHazard(HazardSpec.Rect(l.NextPosXZ, l.FacingRad, len, hw, MathF.Max(nowSec, l.NextHitSec - 0.5f), l.NextHitSec, id: AidCosmoArrowFirst * 16u + (uint)i, dangerWeight: 2.2f, actionId: AidCosmoArrowFirst));
                for (var f = 1; f <= 2 && f < l.Left; f++)
                {
                    var off = (l.IsFirst ? 7.5f + ((f - 1) * 5f) : f * 5f);
                    var fPos = l.NextPosXZ + (l.AdvanceDir * off);
                    var fHit = l.NextHitSec + (f * 2f);
                    sink.SubmitFutureHazard(HazardSpec.Rect(fPos, l.FacingRad, 100f, 2.5f, fHit - 0.35f, fHit, id: AidCosmoArrowRest * 16u + (uint)(i * 2 + f), dangerWeight: 1.5f, actionId: AidCosmoArrowRest));
                }
            }

            if (_cosmoDiveEndSec > nowSec && world.TryFindActor(_cosmoDiveSource, out var boss))
            {
                var tankMask = PartyBitMask.Empty;
                var tankCount = 0;
                for (var s = 0; s < 8; s++)
                {
                    if (world.TryGetPartyMember(s, out var pm) && pm.IsAlive && pm.Role == JobRole.Tank)
                    {
                        tankMask = tankMask.With(s);
                        tankCount++;
                    }
                }
                if (tankCount < 2)
                {
                    var c1 = FindClosestPartySlot(in world, boss.PosXZ, 0UL);
                    var c2 = c1 >= 0 && world.TryGetPartyMember(c1, out var m1) ? FindClosestPartySlot(in world, boss.PosXZ, m1.EntityId) : -1;
                    if (c1 >= 0) tankMask = tankMask.With(c1);
                    if (c2 >= 0) tankMask = tankMask.With(c2);
                }

                var nonTankMask = PartyBitMask.All8 & ~tankMask;
                var selfSlot = world.PlayerSlot;
                var selfIsTank = (uint)selfSlot < 8u && tankMask.Has(selfSlot);

                for (var s = 0; s < 8; s++)
                {
                    if (!tankMask.Has(s) || !world.TryGetPartyMember(s, out var tb) || !tb.IsAlive)
                        continue;
                    if (tb.EntityId != world.Player.EntityId)
                        SubmitCircleSpreadHazard(sink, in world, in tb, 8f, nowSec, _cosmoDiveEndSec, AidCosmoDiveTankbuster * 8u + (uint)s, 2.5f, actionId: AidCosmoDiveTankbuster);
                }

                if (selfIsTank)
                {
                    var offAng = world.Player.PartyPosition == PartyPosition.ST ? (MathF.PI * 0.25f) : -(MathF.PI * 0.25f);
                    var tankAnchor = boss.PosXZ + (MechanicsMath.DirectionFromFacing(boss.FacingRad + offAng) * 4.5f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = tankAnchor,
                        RadiusYalms = 2.0f,
                        TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                        Weight = 4.0f,
                        StartSec = nowSec,
                        EndSec = _cosmoDiveEndSec,
                        IsMandatory = false
                    });
                }
                else
                {
                    var far = FindFarthestPartySlot(in world, boss.PosXZ, 0UL);
                    if (far >= 0 && tankMask.Has(far))
                        far = -1;
                    if (far >= 0 && world.TryGetPartyMember(far, out var sf) && sf.EntityId != world.Player.EntityId)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = sf.PosXZ,
                            RadiusYalms = 3.5f,
                            TargetEntityId = sf.EntityId,
                            IsPartyStack = true,
                            TargetPartyMask = nonTankMask,
                            Weight = 5.5f,
                            StartSec = nowSec,
                            EndSec = _cosmoDiveEndSec,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        Span<ulong> excluded = stackalloc ulong[1];
                        excluded[0] = world.Player.EntityId;
                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 6f, tankMask, excluded, out var gatherCenter, out var gatherRadius))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = nonTankMask,
                                Weight = 5.5f,
                                StartSec = nowSec,
                                EndSec = _cosmoDiveEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                }
            }

            if (_flashGaleActiveUntil > nowSec)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId != OidBossP6)
                        continue;
                    var p6 = world.Actors[i];
                    var farSlot = FindFarthestPartySlot(in world, p6.PosXZ, 0UL);
                    if (farSlot >= 0 && world.TryGetPartyMember(farSlot, out var farM) && farM.EntityId != world.Player.EntityId)
                        SubmitCircleSpreadHazard(sink, in world, in farM, 5f, nowSec, _flashGaleActiveUntil, AidFlashGale * 4u, 1.2f, actionId: AidFlashGale);
                    break;
                }
            }
        }

        private void AddArrow(bool isFirst, Vector2 pos, float rot, Vector2 adv, float end, int left)
        {
            if (_lineCount < _lines.Length)
                _lines[_lineCount++] = new ArrowLine { IsFirst = isFirst, NextPosXZ = pos, FacingRad = rot, AdvanceDir = adv, NextHitSec = end, Left = left };
        }
    }

    // -------------------------------------------------------------------------
    // 15. P6: Unlimited Wave Cannon + Proteans/Wild Charge + Cosmo Meteor + Magic Number + RunMi
    // -------------------------------------------------------------------------
    private sealed class TopP6WaveCannonMeteorComponent : EncounterComponent
    {
        private struct ExaLine
        {
            public Vector2 NextPosXZ;
            public Vector2 DirXZ;
            public float NextHitSec;
            public int Left;
        }

        private struct CircleCast
        {
            public Vector2 PosXZ;
            public float Radius;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
        }

        private readonly ExaLine[] _exas = new ExaLine[16];
        private int _exaCount;
        private readonly CircleCast[] _puddles = new CircleCast[16];
        private int _puddleCount;
        private readonly AddsPriorityComponent _adds;
        private bool _proteanActive;
        private ulong _proteanSource;
        private float _proteanEndSec;
        private bool _wildChargeActive;
        private ulong _wildChargeSource;
        private float _wildChargeEndSec;
        private PartyBitMask _flareMask;
        private readonly ulong[] _flarePendingIds = new ulong[4];
        private int _flarePendingCount;
        private float _flareEndSec;
        private float _meteorSpreadUntil;
        private float _magicNumberEndSec;
        private ulong _magicNumberSource;
        private float _runMiEndSec;
        private ulong _runMiSource;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP6WaveCannonMeteorComponent(EncounterModule module) : base(module)
        {
            _adds = new AddsPriorityComponent(module, P6AddDataIds, priority: 20, reasonCode: "top_p6_comet_meteor");
        }

        public override void Reset()
        {
            _exaCount = 0;
            _puddleCount = 0;
            _proteanActive = false;
            _wildChargeActive = false;
            _wildChargeSource = 0UL;
            _wildChargeEndSec = 0f;
            _flareMask = PartyBitMask.Empty;
            _flarePendingCount = 0;
            _flareEndSec = 0f;
            _meteorSpreadUntil = 0f;
            _magicNumberEndSec = 0f;
            _runMiEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidUnlimitedWaveCannon);
            sink.RegisterOwnedActionId(AidP6WaveCannonExaflareFirst);
            sink.RegisterOwnedActionId(AidP6WaveCannonExaflareRest);
            sink.RegisterOwnedActionId(AidP6WaveCannonPuddle);
            sink.RegisterOwnedActionId(AidP6WaveCannonProtean);
            sink.RegisterOwnedActionId(AidP6WaveCannonWildCharge);
            sink.RegisterOwnedActionId(AidP6WaveCannonProteanAOE);
            sink.RegisterOwnedActionId(AidCosmoMeteor);
            sink.RegisterOwnedActionId(AidCosmoMeteorAOE);
            sink.RegisterOwnedActionId(AidCosmoMeteorSpread);
            sink.RegisterOwnedActionId(AidCosmoMeteorCometEnrage);
            sink.RegisterOwnedActionId(AidCosmoMeteorStack);
            sink.RegisterOwnedActionId(AidCosmoMeteorFlare);
            sink.RegisterOwnedActionId(AidMagicNumber);
            sink.RegisterOwnedActionId(AidRunMi);
            sink.RegisterOwnedHeadmarkerId(IconOptimizedMeteor);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidP6WaveCannonExaflareFirst:
                    if (_exaCount < _exas.Length)
                    {
                        _exas[_exaCount++] = new ExaLine
                        {
                            NextPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            DirXZ = MechanicsMath.DirectionFromFacing(cast.RotationRad),
                            NextHitSec = end,
                            Left = 7
                        };
                    }
                    break;
                case AidP6WaveCannonPuddle:
                    AddPuddle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 6f, nowSec, end, AidP6WaveCannonPuddle);
                    break;
                case AidP6WaveCannonProtean:
                    _proteanActive = true;
                    _proteanSource = caster.EntityId;
                    _proteanEndSec = end;
                    break;
                case AidCosmoMeteorAOE:
                    AddPuddle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 10f, nowSec, end, AidCosmoMeteorAOE);
                    _meteorSpreadUntil = end + 9f;
                    break;
                case AidMagicNumber:
                    _magicNumberSource = caster.EntityId;
                    _magicNumberEndSec = end;
                    break;
                case AidRunMi:
                    _runMiSource = caster.EntityId;
                    _runMiEndSec = end;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidP6WaveCannonPuddle or AidCosmoMeteorAOE)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _puddleCount - 1; i >= 0; i--)
                {
                    if (_puddles[i].ActionId == cast.ActionId && Vector2.DistanceSquared(_puddles[i].PosXZ, pos) < 1f)
                    {
                        _puddles[i] = _puddles[--_puddleCount];
                        break;
                    }
                }
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconOptimizedMeteor)
                return;
            if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                AddPendingIconTarget(_flarePendingIds, ref _flarePendingCount, targetEntityId);
            else if ((uint)actor.PartySlot < 8u)
                _flareMask = _flareMask.With(actor.PartySlot);
            _flareEndSec = nowSec + 8.1f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidP6WaveCannonExaflareFirst:
                case AidP6WaveCannonExaflareRest:
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var stepSec = cast.ActionId == AidP6WaveCannonExaflareFirst ? 1.1f : 1.0f;
                    for (var i = _exaCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_exas[i].NextPosXZ, pos) > 2.25f)
                            continue;
                        _exas[i].Left--;
                        if (_exas[i].Left <= 0)
                            _exas[i] = _exas[--_exaCount];
                        else
                        {
                            _exas[i].NextPosXZ += _exas[i].DirXZ * 8f;
                            _exas[i].NextHitSec = nowSec + stepSec;
                        }
                        return;
                    }
                    if (cast.ActionId == AidP6WaveCannonExaflareFirst && _exaCount < _exas.Length)
                    {
                        var dir = MechanicsMath.DirectionFromFacing(caster.FacingRad);
                        var nextPos = pos + (dir * 8f);
                        var nextHit = nowSec + 1.1f;
                        var duplicate = false;
                        for (var i = 0; i < _exaCount; i++)
                        {
                            if (Vector2.DistanceSquared(_exas[i].NextPosXZ, nextPos) <= 2.25f
                                && MathF.Abs(_exas[i].NextHitSec - nextHit) < 0.35f)
                            {
                                duplicate = true;
                                break;
                            }
                        }
                        if (!duplicate)
                        {
                            _exas[_exaCount++] = new ExaLine
                            {
                                NextPosXZ = nextPos,
                                DirXZ = dir,
                                NextHitSec = nextHit,
                                Left = 6
                            };
                        }
                    }
                    break;
                }
                case AidP6WaveCannonProteanAOE:
                    _proteanActive = false;
                    _wildChargeActive = true;
                    _wildChargeSource = caster.EntityId != 0UL ? caster.EntityId : _proteanSource;
                    _wildChargeEndSec = nowSec + 4.5f;
                    break;
                case AidP6WaveCannonWildCharge:
                    _proteanActive = false;
                    _wildChargeActive = false;
                    break;
                case AidCosmoMeteorStack:
                case AidCosmoMeteorFlare:
                    _flareMask = PartyBitMask.Empty;
                    _flarePendingCount = 0;
                    _flareEndSec = 0f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _exaCount - 1; i >= 0; i--)
            {
                if (nowSec > _exas[i].NextHitSec + 1.5f)
                    _exas[i] = _exas[--_exaCount];
            }
            for (var i = _puddleCount - 1; i >= 0; i--)
            {
                if (nowSec > _puddles[i].EndSec + 0.3f)
                    _puddles[i] = _puddles[--_puddleCount];
            }
            if (_proteanActive && nowSec > _proteanEndSec + 0.6f)
                _proteanActive = false;
            if (_wildChargeActive && nowSec > _wildChargeEndSec + 0.6f)
                _wildChargeActive = false;
            if ((_flareMask.Bits != 0UL || _flarePendingCount > 0) && nowSec > _flareEndSec + 0.3f)
            {
                _flareMask = PartyBitMask.Empty;
                _flarePendingCount = 0;
            }
            if (_flarePendingCount > 0)
                FlushPendingIconMask(in world, _flarePendingIds, ref _flarePendingCount, ref _flareMask);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            _adds.Emit(in world, sink);

            for (var i = 0; i < _exaCount; i++)
            {
                var e = _exas[i];
                var exaActionId = e.Left == 7 ? AidP6WaveCannonExaflareFirst : AidP6WaveCannonExaflareRest;
                sink.SubmitHazard(HazardSpec.Circle(e.NextPosXZ, 8f, MathF.Max(nowSec, e.NextHitSec - 0.5f), e.NextHitSec, id: AidP6WaveCannonExaflareFirst * 16u + (uint)i, dangerWeight: 2.2f, actionId: exaActionId));
                for (var f = 1; f <= 2 && f < e.Left; f++)
                {
                    var fPos = e.NextPosXZ + (e.DirXZ * (8f * f));
                    var fHit = e.NextHitSec + (f * 1.0f);
                    sink.SubmitFutureHazard(HazardSpec.Circle(fPos, 8f, fHit - 0.5f, fHit, id: AidP6WaveCannonExaflareRest * 16u + (uint)(i * 2 + f), dangerWeight: 1.5f, actionId: AidP6WaveCannonExaflareRest));
                }
            }

            for (var i = 0; i < _puddleCount; i++)
            {
                var p = _puddles[i];
                sink.SubmitHazard(HazardSpec.Circle(p.PosXZ, p.Radius, p.StartSec, p.EndSec, id: p.ActionId * 16u + (uint)i, dangerWeight: 2.0f, actionId: p.ActionId));
            }

            if (_proteanActive && world.TryFindActor(_proteanSource, out var pSrc))
            {
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (!m.IsAlive || m.EntityId == world.Player.EntityId)
                        continue;
                    var ang = MechanicsMath.FacingBetween(pSrc.PosXZ, m.PosXZ);
                    sink.SubmitHazard(HazardSpec.Rect(pSrc.PosXZ, ang, 100f, 4f, nowSec, _proteanEndSec, certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: m.EntityId, id: AidP6WaveCannonProteanAOE * 8u + (uint)i, dangerWeight: 1.5f, actionId: AidP6WaveCannonProteanAOE));
                }
            }

            if (_meteorSpreadUntil > nowSec && _flareMask.Bits == 0UL)
            {
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (m.IsAlive && m.EntityId != world.Player.EntityId)
                        SubmitCircleSpreadHazard(sink, in world, in m, 5f, nowSec, _meteorSpreadUntil, AidCosmoMeteorSpread * 8u + (uint)i, 1.4f, actionId: AidCosmoMeteorSpread);
                }
            }

            if (_wildChargeActive && _wildChargeEndSec > nowSec && world.TryFindActor(_wildChargeSource, out var wcSrc))
            {
                var nonTankCenter = Vector2.Zero;
                var nonTankCount = 0;
                for (var s = 0; s < 8; s++)
                {
                    if (world.TryGetPartyMember(s, out var m) && m.IsAlive && m.Role != JobRole.Tank)
                    {
                        nonTankCenter += m.PosXZ;
                        nonTankCount++;
                    }
                }
                var stackDir = nonTankCount > 0
                    ? MechanicsMath.FacingBetween(wcSrc.PosXZ, nonTankCenter / nonTankCount)
                    : wcSrc.FacingRad;
                var dirVec = MechanicsMath.DirectionFromFacing(stackDir);
                var selfIsTank = world.Player.Role == JobRole.Tank;
                if (selfIsTank)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = wcSrc.PosXZ + (dirVec * 4.5f),
                        RadiusYalms = 2.0f,
                        TargetPartyMask = (uint)world.PlayerSlot < 8u ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 5.5f,
                        StartSec = nowSec,
                        EndSec = _wildChargeEndSec,
                        IsMandatory = true
                    });
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.LineStack,
                        OriginXZ = wcSrc.PosXZ,
                        TargetXZ = wcSrc.PosXZ + (dirVec * 11.0f),
                        RadiusYalms = 3.5f,
                        LengthYalms = 40f,
                        MinAlongYalms = 7.5f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5.0f,
                        StartSec = nowSec,
                        EndSec = _wildChargeEndSec,
                        IsMandatory = true
                    });
                }
            }

            var flareEndSec = _flareEndSec;
            if (_flareMask.Bits != 0UL && flareEndSec > nowSec)
            {
                var center = GetArenaCenter(in world);
                var selfSlot = world.PlayerSlot;
                var selfIsFlare = (uint)selfSlot < 8u && _flareMask.Has(selfSlot);
                var nonFlareMask = PartyBitMask.All8 & ~_flareMask;

                var nonFlareCentroid = Vector2.Zero;
                var nonFlareCount = 0;
                for (var s = 0; s < 8; s++)
                {
                    if (!world.TryGetPartyMember(s, out var m) || !m.IsAlive)
                        continue;
                    if (_flareMask.Has(s))
                    {
                        if (m.EntityId != world.Player.EntityId)
                            SubmitCircleSpreadHazard(sink, in world, in m, 20f, nowSec, flareEndSec, AidCosmoMeteorFlare * 8u + (uint)s, 2.2f, actionId: AidCosmoMeteorFlare);
                    }
                    else
                    {
                        nonFlareCentroid += m.PosXZ;
                        nonFlareCount++;
                    }
                }

                if (selfIsFlare)
                {
                    // Avoid the 5-man stack cluster and spread 3 Flares to outer perimeter corners.
                    if (nonFlareCount > 0)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            nonFlareCentroid / nonFlareCount, 6.5f, MathF.Max(nowSec, flareEndSec - 0.35f), flareEndSec,
                            HazardCertainty.DeterministicStatic, 0UL, AidCosmoMeteorStack,
                            dangerWeight: 2.8f, targetPartyMask: _flareMask, actionId: AidCosmoMeteorStack));
                    }

                    var flareSlots = default(SlotCandidateBuffer8);
                    Span<float> cornerAngles = stackalloc float[3];
                    cornerAngles[0] = -MathF.PI * 0.75f; // NW
                    cornerAngles[1] = MathF.PI * 0.75f;  // NE
                    cornerAngles[2] = 0f;                // S
                    for (var k = 0; k < 3; k++)
                    {
                        flareSlots[k] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)k,
                            AnchorXZ = center + (MechanicsMath.DirectionFromFacing(cornerAngles[k]) * 17f),
                            CoreRadiusYalms = 2.5f,
                            AllowedPositions = PartyPositionMask.All,
                            ForbiddenPartyMask = nonFlareMask,
                            IsVitalSlot = true,
                            MinSoakers = 1,
                            MaxSoakers = 1
                        };
                    }
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidCosmoMeteorFlare,
                        StageIndex = 1,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = 3,
                        Slots = flareSlots,
                        ResolveAtSec = flareEndSec,
                        AllowedPartyMask = _flareMask
                    });
                }
                else
                {
                    // Non-flare 5-man stack: gather toward non-flare teammates (never anchor solely on self slot 0).
                    Span<ulong> excluded = stackalloc ulong[1];
                    excluded[0] = world.Player.EntityId;
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 6f, _flareMask, excluded, out var gatherCenter, out var gatherRadius))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            RadiusYalms = gatherRadius,
                            TargetEntityId = 0UL,
                            IsPartyStack = true,
                            TargetPartyMask = nonFlareMask,
                            Weight = 5.5f,
                            StartSec = nowSec,
                            EndSec = flareEndSec,
                            IsMandatory = true
                        });
                    }
                    else if (nonFlareCount > 0)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = nonFlareCentroid / nonFlareCount,
                            RadiusYalms = 3.2f,
                            TargetEntityId = 0UL,
                            IsPartyStack = true,
                            TargetPartyMask = nonFlareMask,
                            Weight = 5.0f,
                            StartSec = nowSec,
                            EndSec = flareEndSec,
                            IsMandatory = true
                        });
                    }
                }
            }

            if (_magicNumberEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _magicNumberSource, 0UL, AidMagicNumber, _magicNumberEndSec, 5, "top_p6_magic_number_lb");
            if (_runMiEndSec > nowSec)
                SubmitHint(sink, CombatHintKind.Raidwide, _runMiSource, 0UL, AidRunMi, _runMiEndSec, 5, "top_p6_run_mi_enrage");
        }

        private void AddPuddle(Vector2 pos, float radius, float startSec, float endSec, uint actionId)
        {
            if (_puddleCount < _puddles.Length)
                _puddles[_puddleCount++] = new CircleCast { PosXZ = pos, Radius = radius, StartSec = startSec, EndSec = endSec, ActionId = actionId };
        }
    }
}

/// <summary>Stateless ECS rule transformer enforcing TOP arena boundary invariants.</summary>
public sealed class TopArenaRuleTransformer : IDutyRuleTransformer
{
    public void Transform(ReadOnlySpan<MechEvent> events, MechWorld world, DutyEcsBlueprint blueprint)
    {
        if (blueprint.BaseArena.Shape == ArenaShape.Unbounded)
            return;

        if (world.EffectiveArenaBounds.Shape == ArenaShape.Unbounded)
            ArenaCompositionSystem.Run(world, blueprint);
    }
}
