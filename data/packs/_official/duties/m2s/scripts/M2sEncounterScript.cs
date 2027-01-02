using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M2s;

/// <summary>
/// AAC Light-heavyweight M2 (Savage) - Honey B. Lovely (M2S).
/// Territory 1228, CFC 988. Complete zero-alloc mechanics translated from BossModReborn.
/// </summary>
public sealed class M2sEncounterScript : EcsEncounterModule
{
    public const string Key = "m2s";
    public const uint MapTerritoryId = 1228u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 20f;
    private const float DegToRad = MathF.PI / 180f;

    // Object IDs (BMR M02SHoneyBLovelyEnums.cs)
    public const uint OidBoss = 0x422Du;
    public const uint OidGroupbee = 0x422Eu;
    public const uint OidSweetheart = 0x422Fu;
    public const uint OidPoisonCloud = 0x4231u;
    public const uint OidPoisonStingVoidzone = 0x1EBAA1u;

    // Action IDs (BMR M02SHoneyBLovelyEnums.cs)
    public const uint AidCallMeHoney = 37251u;
    public const uint AidStingingSlashAoe = 37277u;
    public const uint AidKillerStingAoe = 37278u;

    public const uint AidSplashOfVenom = 37252u;
    public const uint AidSplashOfVenomAoe = 37257u;
    public const uint AidDropOfVenom = 37253u;
    public const uint AidDropOfVenomAoe = 37258u;
    public const uint AidHoneyBeeline = 37254u;
    public const uint AidHoneyBeelineAoe = 39625u;
    public const uint AidTemptingTwist = 37255u;
    public const uint AidTemptingTwistAoe = 39626u;
    public const uint AidPoisonCloudSplinter = 37256u;

    public const uint AidHoneyBLiveBeat1 = 39972u;
    public const uint AidHoneyBLiveBeat1Aoe = 39551u;
    public const uint AidCenterstageCombo = 37292u;
    public const uint AidOuterstageCombo = 37293u;
    public const uint AidLacerationOut = 37297u;
    public const uint AidLacerationCross = 37298u;
    public const uint AidLacerationCone = 37299u;
    public const uint AidLacerationIn = 37300u;
    public const uint AidSweetheartTouch = 37285u;
    public const uint AidLoveMeTender = 37279u;
    public const uint AidFracture = 37283u;
    public const uint AidFractureBigBurst = 37284u;
    public const uint AidLoveseekerAoe = 39806u;
    public const uint AidHeartsick = 37280u;
    public const uint AidHoneyBFinale = 37263u;

    public const uint AidBlindingLoveBaitAoe = 39629u;
    public const uint AidBlindingLoveCharge1 = 37264u;
    public const uint AidBlindingLoveCharge1Aoe = 39627u;
    public const uint AidBlindingLoveCharge2 = 37265u;
    public const uint AidBlindingLoveCharge2Aoe = 39628u;
    public const uint AidPoisonStingAoe = 37267u;
    public const uint AidBeeStingAoe = 37289u;

    public const uint AidHoneyBLiveBeat2 = 39973u;
    public const uint AidHoneyBLiveBeat2Aoe = 39975u;
    public const uint AidSpreadLove = 39688u;
    public const uint AidSpreadLoveAoe = 39694u;
    public const uint AidDropOfLove = 39689u;
    public const uint AidDropOfLoveAoe = 39695u;
    public const uint AidHeartStruck = 37287u;
    public const uint AidHeartsore = 37281u;
    public const uint AidHoneyBeelineBeat = 39692u;
    public const uint AidHoneyBeelineBeatAoe = 39696u;
    public const uint AidTemptingTwistBeat = 39693u;
    public const uint AidTemptingTwistBeatAoe = 39697u;
    public const uint AidSweetheartSplinter = 39691u;

    public const uint AidHoneyBLiveBeat3 = 39974u;
    public const uint AidHoneyBLiveBeat3Aoe = 39976u;
    public const uint AidHoneyBLiveBeat3BigBurst = 37302u;

    public const uint AidRottenHeart = 37290u;
    public const uint AidRottenHeartAoe = 37330u;
    public const uint AidRottenHeartBigBurst = 37291u;
    public const uint AidSheerHeartAttack = 37303u;
    public const uint AidSheerHeartAttackEnrage = 37304u;

    // Status IDs (BMR M02SHoneyBLovelyEnums.cs)
    public const uint SidHearts0 = 3922u;
    public const uint SidHearts1 = 3923u;
    public const uint SidHearts2 = 3924u;
    public const uint SidHearts3 = 3925u;
    public const uint SidHearts4 = 3926u;
    public const uint SidPoisonNPop = 3934u;
    public const uint SidBeelovedVenomA = 3932u;
    public const uint SidBeelovedVenomB = 3933u;

    // Headmarker / Icon IDs
    public const uint IconStingingSlash = 471u;
    public const uint IconKillerSting = 259u;
    public const uint IconHeartsick = 517u;
    public const uint IconHeartsore = 515u;
    public const uint IconPoisonSting = 234u;
    public const uint IconBeeSting = 161u;

    // Tether IDs
    public const uint TetherRottenHeart = 224u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M2sEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));

        b.SimpleAoe(AidLoveseekerAoe, HazardShape.Circle, 10f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidHeartStruck, HazardShape.Circle, 6f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCallMeHoney, severity: 3, hintCode: "call_me_honey");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHoneyBFinale, severity: 3, hintCode: "honey_b_finale");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSheerHeartAttack, severity: 5, hintCode: "sheer_heart_attack_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSheerHeartAttackEnrage, severity: 5, hintCode: "sheer_heart_attack_enrage_hit");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        var hearts = new M2sHoneyBLiveHeartsComponent(this);
        var fractureAndBurst = new M2sFractureAndBigBurstComponent(this, hearts);

        ActivatePersistentComponent(hearts);
        ActivatePersistentComponent(new M2sTwistBeelineSplinterComponent(this));
        ActivatePersistentComponent(new M2sDropSplashOfVenomComponent(this));
        ActivatePersistentComponent(new M2sStageComboComponent(this));
        ActivatePersistentComponent(fractureAndBurst);
        ActivatePersistentComponent(new M2sHeartsickComponent(this, hearts));
        ActivatePersistentComponent(new M2sBlindingLoveComponent(this));
        ActivatePersistentComponent(new M2sRottenHeartComponent(this));

        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: AidKillerStingAoe, iconId: IconKillerSting));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 50f, 45f * DegToRad, actionId: AidStingingSlashAoe, iconId: IconStingingSlash, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconHeartsore, 6f, durationSec: 7.1f, clearActionId: AidHeartsore));
        ActivatePersistentComponent(new M2sPoisonStingVoidzoneComponent(this));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconBeeSting, AidBeeStingAoe, 6f, durationSec: 5.5f, minSize: 4, maxSize: 4, groupingMode: PartyGroupingMode.RoleSplit));
    }

    internal static bool IsSupport(JobRole role) => role is JobRole.Tank or JobRole.Healer;

    /// <summary>
    /// Tracks Tempting Twist (donut), Honey Beeline (line), and PoisonCloud/Sweetheart Splinter (circle).
    /// </summary>
    private sealed class M2sTwistBeelineSplinterComponent : EncounterComponent
    {
        private struct ActiveShape
        {
            public bool Active;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private readonly ActiveShape[] _shapes = new ActiveShape[24];
        private int _count;

        public M2sTwistBeelineSplinterComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            Array.Clear(_shapes);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTemptingTwist);
            sink.RegisterOwnedActionId(AidTemptingTwistAoe);
            sink.RegisterOwnedActionId(AidTemptingTwistBeat);
            sink.RegisterOwnedActionId(AidTemptingTwistBeatAoe);
            sink.RegisterOwnedActionId(AidHoneyBeeline);
            sink.RegisterOwnedActionId(AidHoneyBeelineAoe);
            sink.RegisterOwnedActionId(AidHoneyBeelineBeat);
            sink.RegisterOwnedActionId(AidHoneyBeelineBeatAoe);
            sink.RegisterOwnedActionId(AidPoisonCloudSplinter);
            sink.RegisterOwnedActionId(AidSweetheartSplinter);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidTemptingTwistAoe:
                case AidTemptingTwistBeatAoe:
                case AidHoneyBeelineAoe:
                case AidHoneyBeelineBeatAoe:
                case AidPoisonCloudSplinter:
                case AidSweetheartSplinter:
                    if (_count < _shapes.Length)
                    {
                        _shapes[_count++] = new ActiveShape
                        {
                            Active = true,
                            ActionId = cast.ActionId,
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            StartSec = nowSec,
                            EndSec = cast.EndSec
                        };
                    }
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_shapes[i].ActionId == cast.ActionId && Vector2.DistanceSquared(_shapes[i].OriginXZ, cast.HasLocation ? cast.LocationXZ : caster.PosXZ) < 1f)
                {
                    _shapes[i] = _shapes[--_count];
                    _shapes[_count] = default;
                    break;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                var s = _shapes[i];
                if (s.EndSec + 0.3f < world.NowSec)
                {
                    _shapes[i] = _shapes[--_count];
                    _shapes[_count] = default;
                    continue;
                }

                switch (s.ActionId)
                {
                    case AidTemptingTwistAoe:
                    case AidTemptingTwistBeatAoe:
                        sink.SubmitHazard(HazardSpec.Donut(
                            s.OriginXZ, 7f, 30f, s.StartSec, s.EndSec,
                            HazardCertainty.DeterministicStatic, 0UL, s.ActionId, dangerWeight: 1f, actionId: s.ActionId));
                        break;
                    case AidHoneyBeelineAoe:
                    case AidHoneyBeelineBeatAoe:
                        sink.SubmitHazard(HazardSpec.Rect(
                            s.OriginXZ, s.FacingRad, 60f, 7f, s.StartSec, s.EndSec,
                            backLengthYalms: 0f, HazardCertainty.DeterministicStatic, 0UL, s.ActionId, dangerWeight: 1f, actionId: s.ActionId));
                        break;
                    case AidPoisonCloudSplinter:
                    case AidSweetheartSplinter:
                        sink.SubmitHazard(HazardSpec.Circle(
                            s.OriginXZ, 8f, s.StartSec, s.EndSec,
                            HazardCertainty.DeterministicStatic, 0UL, s.ActionId, dangerWeight: 1f, actionId: s.ActionId));
                        break;
                }
            }
        }
    }

    /// <summary>
    /// Tracks Splash/SpreadLove (8x 6y spread) and DropOfVenom/DropOfLove (4x 6y pair stacks) after Twist/Beeline.
    /// </summary>
    private sealed class M2sDropSplashOfVenomComponent : EncounterComponent
    {
        private enum PendingMechanic : byte
        {
            None = 0,
            Pairs = 1,
            Spread = 2
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private PendingMechanic _next;
        private bool _active;
        private float _activationSec;
        private int _hitsInWave;
        private float _firstHitSec;

        public M2sDropSplashOfVenomComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _next = PendingMechanic.None;
            _active = false;
            _activationSec = 0f;
            _hitsInWave = 0;
            _firstHitSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSplashOfVenom);
            sink.RegisterOwnedActionId(AidSplashOfVenomAoe);
            sink.RegisterOwnedActionId(AidDropOfVenom);
            sink.RegisterOwnedActionId(AidDropOfVenomAoe);
            sink.RegisterOwnedActionId(AidSpreadLove);
            sink.RegisterOwnedActionId(AidSpreadLoveAoe);
            sink.RegisterOwnedActionId(AidDropOfLove);
            sink.RegisterOwnedActionId(AidDropOfLoveAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidSplashOfVenom:
                case AidSpreadLove:
                    _next = PendingMechanic.Spread;
                    break;
                case AidDropOfVenom:
                case AidDropOfLove:
                    _next = PendingMechanic.Pairs;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidTemptingTwistAoe:
                case AidHoneyBeelineAoe:
                case AidTemptingTwistBeatAoe:
                case AidHoneyBeelineBeatAoe:
                    if (_next != PendingMechanic.None)
                    {
                        _active = true;
                        _activationSec = nowSec + 4.5f;
                        _hitsInWave = 0;
                        _firstHitSec = 0f;
                    }
                    break;
                case AidSplashOfVenomAoe:
                case AidDropOfVenomAoe:
                case AidSpreadLoveAoe:
                case AidDropOfLoveAoe:
                    if (!_active)
                        break;
                    if (_hitsInWave == 0)
                        _firstHitSec = nowSec;
                    _hitsInWave++;
                    var expectedHits = _next == PendingMechanic.Spread ? 8 : 4;
                    if (_hitsInWave >= expectedHits)
                    {
                        _active = false;
                        _next = PendingMechanic.None;
                        _activationSec = 0f;
                        _hitsInWave = 0;
                        _firstHitSec = 0f;
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && _hitsInWave > 0 && world.NowSec > _firstHitSec + 0.5f)
            {
                _active = false;
                _next = PendingMechanic.None;
                _activationSec = 0f;
                _hitsInWave = 0;
                _firstHitSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _activationSec <= world.NowSec)
                return;

            var party = world.Party;
            var hazStart = MathF.Max(world.NowSec, _activationSec - 0.35f);
            if (_next == PendingMechanic.Spread)
            {
                for (var i = 0; i < party.Length; i++)
                {
                    var p = party[i];
                    if (p.IsDead || p.EntityId == world.Player.EntityId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        p.PosXZ, 6f, hazStart, _activationSec,
                        HazardCertainty.AllyOwnedDynamic, p.EntityId, AidSplashOfVenomAoe ^ unchecked((uint)p.EntityId), dangerWeight: 0.9f, actionId: AidSplashOfVenomAoe));
                }
            }
            else if (_next == PendingMechanic.Pairs)
            {
                Span<int> anchorIdx = stackalloc int[4];
                Span<PartyPosition> anchorPositions = stackalloc PartyPosition[4];
                var anchorCount = 0;
                var selfAnchorIdx = -1;
                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;

                for (var i = 0; i < party.Length && anchorCount < 4; i++)
                {
                    ref readonly var p = ref party[i];
                    if (p.IsDead || !IsSupport(p.Role))
                        continue;
                    if (p.EntityId == selfId)
                        selfAnchorIdx = anchorCount;
                    anchorIdx[anchorCount] = i;
                    anchorPositions[anchorCount] = p.PartyPosition;
                    anchorCount++;
                }

                if (anchorCount == 0)
                    return;

                if (selfAnchorIdx >= 0)
                {
                    for (var k = 0; k < anchorCount; k++)
                    {
                        if (k == selfAnchorIdx)
                            continue;
                        ref readonly var other = ref party[anchorIdx[k]];
                        sink.SubmitHazard(HazardSpec.Circle(
                            other.PosXZ, 6f, hazStart, _activationSec,
                            HazardCertainty.AllyOwnedDynamic, other.EntityId, AidDropOfVenomAoe ^ unchecked((uint)other.EntityId), dangerWeight: 2f, actionId: AidDropOfVenomAoe));
                    }
                    return;
                }

                var slots = default(SlotCandidateBuffer8);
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

                    slots[k] = new SlotCandidateSpec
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
                        sink.SubmitHazard(HazardSpec.Circle(
                            other.PosXZ, 6f, hazStart, _activationSec,
                            HazardCertainty.AllyOwnedDynamic, other.EntityId, AidDropOfVenomAoe ^ unchecked((uint)other.EntityId), dangerWeight: 2f, actionId: AidDropOfVenomAoe));
                    }
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidDropOfVenomAoe,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.RoleBalancedPairStack,
                    SlotCount = (byte)anchorCount,
                    Slots = slots,
                    ResolveAtSec = _activationSec,
                    AllowedPartyMask = slotAllowed
                });
            }
        }
    }

    /// <summary>
    /// Tracks Centerstage and Outerstage Combo (out/in + 4 cones -> cross -> in/out + 4 cones).
    /// </summary>
    private sealed class M2sStageComboComponent : EncounterComponent
    {
        private enum StageShape : byte
        {
            Circle = 0,
            Donut = 1,
            Cross = 2,
            Cone = 3
        }

        private struct ComboEntry
        {
            public StageShape Shape;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
        }

        private static readonly float[] Cardinals = [0f, MathF.PI * 0.5f, MathF.PI, -MathF.PI * 0.5f];
        private static readonly float[] Intercardinals = [45f * DegToRad, 135f * DegToRad, -135f * DegToRad, -45f * DegToRad];

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private readonly ComboEntry[] _entries = new ComboEntry[16];
        private int _count;

        public M2sStageComboComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            Array.Clear(_entries);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCenterstageCombo);
            sink.RegisterOwnedActionId(AidOuterstageCombo);
            sink.RegisterOwnedActionId(AidLacerationOut);
            sink.RegisterOwnedActionId(AidLacerationCross);
            sink.RegisterOwnedActionId(AidLacerationCone);
            sink.RegisterOwnedActionId(AidLacerationIn);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidCenterstageCombo or AidOuterstageCombo))
                return;

            _count = 0;
            var isCenter = cast.ActionId == AidCenterstageCombo;
            var firstShape = isCenter ? StageShape.Donut : StageShape.Circle;
            var firstAid = isCenter ? AidLacerationIn : AidLacerationOut;
            var lastShape = isCenter ? StageShape.Circle : StageShape.Donut;
            var lastAid = isCenter ? AidLacerationOut : AidLacerationIn;
            var baseRot = isCenter ? 0f : 45f * DegToRad;

            var firstAt = cast.EndSec + 1.5f;
            var midAt = cast.EndSec + 4.5f;
            var lastAt = cast.EndSec + 7.8f;

            Push(firstShape, MathF.PI, nowSec, firstAt, firstAid);
            for (var i = 0; i < 4; i++)
                Push(StageShape.Cone, baseRot + Cardinals[i], nowSec, firstAt, AidLacerationCone);

            Push(StageShape.Cross, MathF.PI, firstAt, midAt, AidLacerationCross);

            Push(lastShape, MathF.PI, midAt, lastAt, lastAid);
            for (var i = 0; i < 4; i++)
                Push(StageShape.Cone, baseRot + Intercardinals[i], midAt, lastAt, AidLacerationCone);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            StageShape? matchShape = cast.ActionId switch
            {
                AidLacerationOut => StageShape.Circle,
                AidLacerationCross => StageShape.Cross,
                AidLacerationCone => StageShape.Cone,
                AidLacerationIn => StageShape.Donut,
                _ => null
            };
            if (!matchShape.HasValue || _count == 0)
                return;

            var firstAt = _entries[0].EndSec;
            var matchedIdx = -1;
            var fallbackConeIdx = -1;
            for (var i = 0; i < _count; i++)
            {
                var e = _entries[i];
                if (e.Shape != matchShape.Value)
                    continue;
                var dt = MathF.Abs(e.EndSec - firstAt);
                if (dt < 0.25f && (e.Shape != StageShape.Cone || AngleClose(e.FacingRad, caster.FacingRad)))
                {
                    matchedIdx = i;
                    break;
                }
                if (e.Shape == StageShape.Cone && fallbackConeIdx < 0 && dt < 0.35f)
                    fallbackConeIdx = i;
            }
            var popIdx = matchedIdx >= 0 ? matchedIdx : fallbackConeIdx;
            if (popIdx >= 0)
            {
                for (var j = popIdx + 1; j < _count; j++)
                    _entries[j - 1] = _entries[j];
                _entries[--_count] = default;
            }

            // Resync subsequent combo waves to observed EventCast timing so delayed Cross/Wave 3 never release early.
            if (matchShape.Value is StageShape.Circle or StageShape.Donut)
            {
                var hasCrossQueued = false;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].Shape == StageShape.Cross)
                    {
                        hasCrossQueued = true;
                        break;
                    }
                }
                if (hasCrossQueued)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_entries[i].Shape == StageShape.Cross)
                        {
                            _entries[i].StartSec = MathF.Min(_entries[i].StartSec, nowSec);
                            _entries[i].EndSec = MathF.Max(_entries[i].EndSec, nowSec + 3.05f);
                        }
                        else if (_entries[i].EndSec > nowSec + 4.0f)
                        {
                            _entries[i].EndSec = MathF.Max(_entries[i].EndSec, nowSec + 6.30f);
                        }
                    }
                }
            }
            else if (matchShape.Value == StageShape.Cross)
            {
                for (var i = 0; i < _count; i++)
                {
                    _entries[i].StartSec = MathF.Min(_entries[i].StartSec, nowSec);
                    _entries[i].EndSec = MathF.Max(_entries[i].EndSec, nowSec + 3.30f);
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var write = 0;
            for (var i = 0; i < _count; i++)
            {
                if (world.NowSec <= _entries[i].EndSec + 0.5f)
                    _entries[write++] = _entries[i];
            }
            for (var i = write; i < _count; i++)
                _entries[i] = default;
            _count = write;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var firstEnd = _entries[0].EndSec;
            for (var i = 0; i < _count; i++)
            {
                var e = _entries[i];
                var isCurrent = e.EndSec < firstEnd + 1f;
                var weight = isCurrent ? 3f : 1.5f;
                var spec = e.Shape switch
                {
                    StageShape.Circle => HazardSpec.Circle(
                        ArenaCenterXZ, 7f, e.StartSec, e.EndSec,
                        HazardCertainty.DeterministicStatic, 0UL, e.ActionId, weight, actionId: e.ActionId),
                    StageShape.Donut => HazardSpec.Donut(
                        ArenaCenterXZ, 7f, 30f, e.StartSec, e.EndSec,
                        HazardCertainty.DeterministicStatic, 0UL, e.ActionId, weight, actionId: e.ActionId),
                    StageShape.Cross => HazardSpec.Cross(
                        ArenaCenterXZ, e.FacingRad, 30f, 7f, e.StartSec, e.EndSec,
                        HazardCertainty.DeterministicStatic, 0UL, e.ActionId, weight, actionId: e.ActionId),
                    _ => HazardSpec.Cone(
                        ArenaCenterXZ, e.FacingRad, 30f, 22.5f * DegToRad, e.StartSec, e.EndSec,
                        HazardCertainty.DeterministicStatic, 0UL, e.ActionId, weight, actionId: e.ActionId)
                };
                if (isCurrent)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private void Push(StageShape shape, float facingRad, float startSec, float endSec, uint aid)
        {
            if (_count >= _entries.Length)
                return;
            _entries[_count++] = new ComboEntry
            {
                Shape = shape,
                FacingRad = facingRad,
                StartSec = startSec,
                EndSec = endSec,
                ActionId = aid
            };
        }

        private static bool AngleClose(float a, float b)
        {
            var diff = MathF.Abs(a - b) % (MathF.PI * 2f);
            if (diff > MathF.PI)
                diff = MathF.PI * 2f - diff;
            return diff < 0.15f;
        }
    }

    /// <summary>
    /// Tracks Honey B. Live heart stacks (0-4), current Beat number, and moving Sweetheart entities.
    /// </summary>
    private sealed class M2sHoneyBLiveHeartsComponent : EncounterComponent
    {
        private struct SweetheartTrack
        {
            public ulong EntityId;
            public Vector2 LastPosXZ;
            public Vector2 VelocityXZ;
            public float LastSeenSec;
        }

        private const int MaxTrackedHearts = 32;
        private const float VelocityLeadSec = 0.85f;
        private const float FallbackSweetheartSpeed = 3.5f;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public readonly int[] Hearts = new int[8];
        public int CurrentBeat;
        private float _beatStartSec;
        private readonly SweetheartTrack[] _tracks = new SweetheartTrack[MaxTrackedHearts];
        private int _trackCount;
        private readonly ulong[] _consumedIds = new ulong[MaxTrackedHearts];
        private int _consumedCount;

        public M2sHoneyBLiveHeartsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(Hearts);
            CurrentBeat = 0;
            _beatStartSec = 0f;
            _trackCount = 0;
            Array.Clear(_tracks);
            ClearConsumed();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHoneyBLiveBeat1);
            sink.RegisterOwnedActionId(AidHoneyBLiveBeat1Aoe);
            sink.RegisterOwnedActionId(AidHoneyBLiveBeat2);
            sink.RegisterOwnedActionId(AidHoneyBLiveBeat2Aoe);
            sink.RegisterOwnedActionId(AidHoneyBLiveBeat3);
            sink.RegisterOwnedActionId(AidHoneyBLiveBeat3Aoe);
            sink.RegisterOwnedActionId(AidSweetheartTouch);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidHoneyBLiveBeat1:
                    CurrentBeat = 1;
                    _beatStartSec = nowSec;
                    ClearConsumed();
                    break;
                case AidHoneyBLiveBeat2:
                    CurrentBeat = 2;
                    _beatStartSec = nowSec;
                    ClearConsumed();
                    break;
                case AidHoneyBLiveBeat3:
                    CurrentBeat = 3;
                    _beatStartSec = nowSec;
                    ClearConsumed();
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHoneyBFinale)
            {
                CurrentBeat = 0;
                _beatStartSec = 0f;
                ClearConsumed();
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHoneyBFinale)
            {
                CurrentBeat = 0;
                _beatStartSec = 0f;
                ClearConsumed();
            }
            else if (cast.ActionId == AidSweetheartTouch && caster.EntityId != 0UL)
            {
                MarkConsumed(caster.EntityId);
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var hearts = NumHearts(status.StatusId);
            if (hearts >= 0 && (uint)actor.PartySlot < 8u)
                Hearts[actor.PartySlot] = hearts;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var hearts = NumHearts(status.StatusId);
            if (hearts >= 0 && (uint)actor.PartySlot < 8u && Hearts[actor.PartySlot] == hearts)
                Hearts[actor.PartySlot] = 0;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (CurrentBeat > 0 && _beatStartSec > 0f && world.NowSec > _beatStartSec + 125f)
            {
                CurrentBeat = 0;
                _beatStartSec = 0f;
            }
            for (var i = 0; i < world.Party.Length; i++)
            {
                var p = world.Party[i];
                var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                if ((uint)slot >= 8u)
                    continue;
                if (world.HasStatus(p.EntityId, SidHearts4)) Hearts[slot] = 4;
                else if (world.HasStatus(p.EntityId, SidHearts3)) Hearts[slot] = 3;
                else if (world.HasStatus(p.EntityId, SidHearts2)) Hearts[slot] = 2;
                else if (world.HasStatus(p.EntityId, SidHearts1)) Hearts[slot] = 1;
                else if (world.HasStatus(p.EntityId, SidHearts0)) Hearts[slot] = 0;
            }

            // Track Sweetheart velocity across frames for forward-led dodge capsules.
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var a = ref actors[i];
                if (a.DataId != OidSweetheart || a.IsDead || IsConsumed(a.EntityId))
                    continue;
                var idx = -1;
                for (var t = 0; t < _trackCount; t++)
                {
                    if (_tracks[t].EntityId == a.EntityId)
                    {
                        idx = t;
                        break;
                    }
                }
                if (idx >= 0)
                {
                    var dt = world.NowSec - _tracks[idx].LastSeenSec;
                    if (dt > 0.01f && dt < 2.0f)
                    {
                        var vel = (a.PosXZ - _tracks[idx].LastPosXZ) / dt;
                        var spdSq = vel.LengthSquared();
                        if (spdSq > 0.04f && spdSq <= 400f)
                            _tracks[idx].VelocityXZ = vel;
                    }
                    _tracks[idx].LastPosXZ = a.PosXZ;
                    _tracks[idx].LastSeenSec = world.NowSec;
                }
                else if (_trackCount < MaxTrackedHearts)
                {
                    var dir = new Vector2(MathF.Sin(a.FacingRad), MathF.Cos(a.FacingRad));
                    _tracks[_trackCount++] = new SweetheartTrack
                    {
                        EntityId = a.EntityId,
                        LastPosXZ = a.PosXZ,
                        VelocityXZ = dir * FallbackSweetheartSpeed,
                        LastSeenSec = world.NowSec
                    };
                }
            }

            var write = 0;
            for (var t = 0; t < _trackCount; t++)
            {
                if (world.NowSec - _tracks[t].LastSeenSec <= 2.0f)
                    _tracks[write++] = _tracks[t];
            }
            for (var t = write; t < _trackCount; t++)
                _tracks[t] = default;
            _trackCount = write;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (CurrentBeat == 0)
                return;

            var maxDistSq = (ArenaRadiusYalms + 2f) * (ArenaRadiusYalms + 2f);
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                var a = actors[i];
                if (a.DataId != OidSweetheart || a.IsDead || IsConsumed(a.EntityId) || Vector2.DistanceSquared(a.PosXZ, ArenaCenterXZ) > maxDistSq)
                    continue;

                var vel = new Vector2(MathF.Sin(a.FacingRad), MathF.Cos(a.FacingRad)) * FallbackSweetheartSpeed;
                for (var t = 0; t < _trackCount; t++)
                {
                    if (_tracks[t].EntityId == a.EntityId && _tracks[t].VelocityXZ.LengthSquared() > 0.04f)
                    {
                        vel = _tracks[t].VelocityXZ;
                        break;
                    }
                }

                var speed = Math.Clamp(vel.Length(), 0.5f, 15f);
                var leadDist = speed * VelocityLeadSec;
                var leadFacing = MathF.Atan2(vel.X, vel.Y);
                sink.SubmitHazard(HazardSpec.Rect(
                    a.PosXZ,
                    leadFacing,
                    lengthYalms: leadDist + 1.5f,
                    halfWidthYalms: 1.6f,
                    startSec: world.NowSec,
                    endSec: world.NowSec + 1f,
                    backLengthYalms: 1.5f,
                    certainty: HazardCertainty.DeterministicStatic,
                    ownerEntityId: a.EntityId,
                    id: AidSweetheartTouch ^ unchecked((uint)a.EntityId),
                    dangerWeight: 0.85f, actionId: AidSweetheartTouch));
            }
        }

        private bool IsConsumed(ulong entityId)
        {
            if (entityId == 0UL)
                return false;
            for (var i = 0; i < _consumedCount; i++)
            {
                if (_consumedIds[i] == entityId)
                    return true;
            }
            return false;
        }

        private void MarkConsumed(ulong entityId)
        {
            if (IsConsumed(entityId) || _consumedCount >= _consumedIds.Length)
                return;
            _consumedIds[_consumedCount++] = entityId;
        }

        private void ClearConsumed()
        {
            Array.Clear(_consumedIds, 0, _consumedCount);
            _consumedCount = 0;
        }

        private static int NumHearts(uint sid) => sid switch
        {
            SidHearts0 => 0,
            SidHearts1 => 1,
            SidHearts2 => 2,
            SidHearts3 => 3,
            SidHearts4 => 4,
            _ => -1
        };
    }

    /// <summary>
    /// Tracks Love Me Tender / Fracture towers (Beats 1-3) and Poison N' Pop BigBurst defamations (Beat 3).
    /// </summary>
    private sealed class M2sFractureAndBigBurstComponent : EncounterComponent
    {
        private struct TowerEntry
        {
            public Vector2 CenterXZ;
            public float StartSec;
            public float EndSec;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private readonly M2sHoneyBLiveHeartsComponent _hearts;
        private readonly TowerEntry[] _towers = new TowerEntry[8];
        private int _towerCount;
        private readonly ulong[] _spreadIconEntityIds = new ulong[8];
        private int _spreadIconCount;
        private readonly int[] _burstOrder = new int[8];
        private readonly ulong[] _burstEntityIds = new ulong[8];
        private readonly float[] _burstExpirySec = new float[2];
        private int _burstWave;
        private int _burstHitsInWave;
        private float _burstFirstHitSec;
        private bool _burstActive;

        public M2sFractureAndBigBurstComponent(EncounterModule module, M2sHoneyBLiveHeartsComponent hearts) : base(module)
        {
            _hearts = hearts;
        }

        public override void Reset()
        {
            _towerCount = 0;
            _spreadIconCount = 0;
            _burstWave = 0;
            _burstHitsInWave = 0;
            _burstFirstHitSec = 0f;
            _burstActive = false;
            Array.Clear(_towers);
            Array.Clear(_spreadIconEntityIds);
            Array.Clear(_burstOrder);
            Array.Clear(_burstEntityIds);
            Array.Clear(_burstExpirySec);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconHeartsore);
            sink.RegisterOwnedActionId(AidLoveMeTender);
            sink.RegisterOwnedActionId(AidFracture);
            sink.RegisterOwnedActionId(AidFractureBigBurst);
            sink.RegisterOwnedActionId(AidHoneyBLiveBeat3BigBurst);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconHeartsore)
                return;
            var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (tid == 0UL)
                return;
            for (var i = 0; i < _spreadIconCount; i++)
            {
                if (_spreadIconEntityIds[i] == tid)
                    return;
            }
            if (_spreadIconCount < _spreadIconEntityIds.Length)
                _spreadIconEntityIds[_spreadIconCount++] = tid;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidPoisonNPop)
                return;
            var order = status.RemainingSec > 30f ? 2 : 1;
            _burstExpirySec[order - 1] = nowSec + status.RemainingSec;
            var slot = actor.PartySlot;
            if ((uint)slot < 8u)
            {
                _burstOrder[slot] = order;
                _burstEntityIds[slot] = actor.EntityId;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFracture)
                return;
            if (_towerCount < _towers.Length)
            {
                _towers[_towerCount++] = new TowerEntry
                {
                    CenterXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec
                };
            }
            if (_hearts.CurrentBeat == 3 && !_burstActive)
                _burstActive = true;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFracture)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _towerCount - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_towers[i].CenterXZ, pos) < 1f)
                    {
                        _towers[i] = _towers[--_towerCount];
                        _towers[_towerCount] = default;
                        break;
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHoneyBLiveBeat3BigBurst)
            {
                if (_burstHitsInWave == 0)
                    _burstFirstHitSec = nowSec;
                _burstHitsInWave++;
                var targetOrder = _burstWave == 0 ? 1 : 2;
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = 0; i < 8; i++)
                    {
                        if (_burstEntityIds[i] == cast.TargetEntityId && _burstOrder[i] == targetOrder)
                        {
                            _burstOrder[i] = 0;
                            break;
                        }
                    }
                }

                var remainingInWave = 0;
                for (var i = 0; i < 8; i++)
                {
                    if (_burstOrder[i] == targetOrder)
                        remainingInWave++;
                }

                if (_burstHitsInWave >= 4 || remainingInWave == 0)
                    AdvanceBurstWave();
            }
            else if (cast.ActionId == AidHoneyBFinale)
            {
                _spreadIconCount = 0;
                Array.Clear(_spreadIconEntityIds);
                _burstWave = 0;
                _burstHitsInWave = 0;
                _burstFirstHitSec = 0f;
                _burstActive = false;
                Array.Clear(_burstOrder);
                Array.Clear(_burstEntityIds);
            }
        }

        private void AdvanceBurstWave()
        {
            _burstWave++;
            _burstHitsInWave = 0;
            _burstFirstHitSec = 0f;
            _burstActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_burstHitsInWave > 0 && world.NowSec > _burstFirstHitSec + 0.6f)
                AdvanceBurstWave();

            if (_burstActive)
            {
                var targetOrder = _burstWave == 0 ? 1 : 2;
                var exp = _burstExpirySec[targetOrder - 1];
                if (exp > 0f && world.NowSec > exp + 2.0f)
                    AdvanceBurstWave();
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_burstActive)
            {
                var targetOrder = _burstWave == 0 ? 1 : 2;
                var endSec = _burstExpirySec[targetOrder - 1] > world.NowSec ? _burstExpirySec[targetOrder - 1] : world.NowSec + 6f;
                var hazStart = MathF.Max(world.NowSec, endSec - 0.35f);
                var selfSlot = world.PlayerSlot;
                var isSelfCarrier = (uint)selfSlot < 8u && _burstOrder[selfSlot] == targetOrder;

                for (var i = 0; i < world.Party.Length; i++)
                {
                    var p = world.Party[i];
                    var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                    if ((uint)slot >= 8u || p.IsDead || p.EntityId == world.Player.EntityId)
                        continue;

                    if (_burstOrder[slot] == targetOrder)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            p.PosXZ, 14f, hazStart, endSec,
                            HazardCertainty.AllyOwnedDynamic, p.EntityId, AidHoneyBLiveBeat3BigBurst ^ unchecked((uint)p.EntityId),
                            dangerWeight: 1f, actionId: AidHoneyBLiveBeat3BigBurst));
                    }
                    else if (isSelfCarrier)
                    {
                        // Active Beat 3 defamation carrier must also keep 14y clearance from all 4 tower soakers.
                        sink.SubmitHazard(HazardSpec.Circle(
                            p.PosXZ, 14f, hazStart, endSec,
                            HazardCertainty.AllyOwnedDynamic, p.EntityId, AidHoneyBLiveBeat3BigBurst ^ unchecked((uint)p.EntityId) ^ 0x54570000u,
                            dangerWeight: 1.5f, actionId: AidHoneyBLiveBeat3BigBurst));
                    }
                }

                if (isSelfCarrier)
                {
                    var anchorSpot = ResolveBeat3OuterWallSpot(world.Player.PartyPosition);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = anchorSpot,
                        RadiusYalms = 2.0f,
                        TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                        Weight = 4.0f,
                        StartSec = world.NowSec,
                        EndSec = endSec,
                        IsMandatory = true
                    });
                }
            }

            if (_towerCount == 0)
                return;

            var forbidden = BuildForbiddenMask(world);
            var slots = default(SlotCandidateBuffer8);
            var n = Math.Min(_towerCount, 8);
            for (var i = 0; i < n; i++)
            {
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = _towers[i].CenterXZ,
                    CoreRadiusYalms = 4f,
                    AllowedPositions = PartyPositionMask.All,
                    ForbiddenPartyMask = forbidden,
                    IsVitalSlot = true,
                    MinSoakers = 1,
                    MaxSoakers = 1
                };
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidFracture,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = (byte)n,
                Slots = slots,
                ResolveAtSec = _towers[0].EndSec,
                AllowedPartyMask = ~forbidden & PartyBitMask.All8,
                IsSingleSoakerTowerSet = true
            });
        }

        private Vector2 ResolveBeat3OuterWallSpot(PartyPosition pos)
        {
            var spotOpt = Module.ActiveStrategy.GetOption("beat3.defamation_spots", "cardinal");
            var useIntercardinal = string.Equals(spotOpt, "intercardinal", StringComparison.OrdinalIgnoreCase);
            var baseAngle = pos switch
            {
                PartyPosition.MT or PartyPosition.D1 => 0f,
                PartyPosition.H2 or PartyPosition.D4 => MathF.PI * 0.5f,
                PartyPosition.ST or PartyPosition.D2 => MathF.PI,
                PartyPosition.H1 or PartyPosition.D3 => -MathF.PI * 0.5f,
                _ => 0f
            };
            if (useIntercardinal)
                baseAngle += 45f * DegToRad;

            var spot = ArenaCenterXZ + new Vector2(MathF.Sin(baseAngle), -MathF.Cos(baseAngle)) * 18.5f;
            if (_towerCount > 0 && IsNearAnyTower(spot, 13.5f))
            {
                var shiftedAngle = baseAngle + 45f * DegToRad;
                var altSpot = ArenaCenterXZ + new Vector2(MathF.Sin(shiftedAngle), -MathF.Cos(shiftedAngle)) * 18.5f;
                if (!IsNearAnyTower(altSpot, 13.5f))
                    return altSpot;
            }
            return spot;
        }

        private bool IsNearAnyTower(Vector2 pos, float minClearance)
        {
            var minSq = minClearance * minClearance;
            for (var i = 0; i < _towerCount; i++)
            {
                if (Vector2.DistanceSquared(pos, _towers[i].CenterXZ) < minSq)
                    return true;
            }
            return false;
        }

        private PartyBitMask BuildForbiddenMask(in EncounterWorldView world)
        {
            ulong bits = 0UL;
            var beat = _hearts.CurrentBeat;
            if (beat == 1)
            {
                var towerOpt = Module.ActiveStrategy.GetOption("beat1.towers", "zero_heart_priority");
                var prioritizeZero = !string.Equals(towerOpt, "any_under_3", StringComparison.OrdinalIgnoreCase);
                var zeroCount = 0;
                var lowCount = 0;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var p = world.Party[i];
                    var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                    if ((uint)slot >= 8u || p.IsDead)
                        continue;
                    if (_hearts.Hearts[slot] == 0)
                        zeroCount++;
                    if (_hearts.Hearts[slot] <= 1)
                        lowCount++;
                }

                var maxAllowedHearts = 2;
                if (prioritizeZero)
                {
                    if (zeroCount >= _towerCount)
                        maxAllowedHearts = 0;
                    else if (lowCount >= _towerCount)
                        maxAllowedHearts = 1;
                }

                for (var i = 0; i < 8; i++)
                {
                    if (_hearts.Hearts[i] > maxAllowedHearts)
                        bits |= 1UL << i;
                }
            }
            else if (beat == 2)
            {
                for (var s = 0; s < _spreadIconCount; s++)
                {
                    if (world.TryFindPartySlot(_spreadIconEntityIds[s], out var iconSlot) && (uint)iconSlot < 8u)
                        bits |= 1UL << iconSlot;
                }
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var p = world.Party[i];
                    var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                    if ((uint)slot >= 8u)
                        continue;
                    if (_hearts.Hearts[slot] == 0 || _hearts.Hearts[slot] > 1)
                        bits |= 1UL << slot;
                }
            }
            else if (beat == 3)
            {
                var order = _burstWave == 0 ? 1 : 2;
                for (var i = 0; i < 8; i++)
                {
                    if (_burstOrder[i] == order)
                        bits |= 1UL << i;
                }
            }
            return new PartyBitMask(bits);
        }
    }

    /// <summary>
    /// Tracks Heartsick icon stacks (Beat 1: 4-man avoiding 3 hearts; Beat 2: 2-man same-role avoiding >0 hearts).
    /// </summary>
    private sealed class M2sHeartsickComponent : EncounterComponent
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private readonly M2sHoneyBLiveHeartsComponent _hearts;
        private readonly ulong[] _targets = new ulong[4];
        private int _count;
        private float _endSec;

        public M2sHeartsickComponent(EncounterModule module, M2sHoneyBLiveHeartsComponent hearts) : base(module)
        {
            _hearts = hearts;
        }

        public override void Reset()
        {
            _count = 0;
            _endSec = 0f;
            Array.Clear(_targets);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconHeartsick);
            sink.RegisterOwnedActionId(AidHeartsick);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconHeartsick)
                return;
            var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (tid == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_targets[i] == tid)
                {
                    _endSec = nowSec + 7f;
                    return;
                }
            }
            if (_count < _targets.Length)
                _targets[_count++] = tid;
            _endSec = nowSec + 7f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHeartsick)
            {
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_targets[i] == cast.TargetEntityId)
                        {
                            _targets[i] = _targets[--_count];
                            _targets[_count] = 0UL;
                            break;
                        }
                    }
                    if (_count == 0)
                        _endSec = 0f;
                }
                else
                {
                    _count = 0;
                    _endSec = 0f;
                    Array.Clear(_targets);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || _endSec <= world.NowSec)
                return;

            var byRole = _hearts.CurrentBeat >= 2;
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);

            Span<ulong> validIds = stackalloc ulong[4];
            Span<Vector2> validPos = stackalloc Vector2[4];
            Span<PartyPosition> carrierPositions = stackalloc PartyPosition[4];
            Span<PartyBitMask> targetForbidden = stackalloc PartyBitMask[4];
            var validCount = 0;
            var selfCarrierIdx = -1;

            for (var i = 0; i < _count && validCount < 4; i++)
            {
                if (!world.TryFindActor(_targets[i], out var target) || target.IsDead)
                    continue;

                var forbidden = PartyBitMask.Empty;
                var targetIsSupport = IsSupport(target.Role);
                for (var s = 0; s < world.Party.Length; s++)
                {
                    var p = world.Party[s];
                    var slot = p.PartySlot >= 0 ? p.PartySlot : s;
                    if ((uint)slot >= 8u)
                        continue;
                    var forbid = byRole
                        ? (_hearts.Hearts[slot] > 0 || IsSupport(p.Role) != targetIsSupport)
                        : (_hearts.Hearts[slot] == 3);
                    if (forbid)
                        forbidden = forbidden.With(slot);
                }

                if (target.EntityId == selfId)
                    selfCarrierIdx = validCount;
                validIds[validCount] = target.EntityId;
                validPos[validCount] = target.PosXZ;
                carrierPositions[validCount] = target.PartyPosition;
                targetForbidden[validCount] = forbidden;
                validCount++;
            }

            if (validCount == 0)
                return;

            if (selfCarrierIdx >= 0)
            {
                for (var v = 0; v < validCount; v++)
                {
                    if (v == selfCarrierIdx)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        validPos[v], 6f, hazStart, _endSec,
                        HazardCertainty.DeterministicStatic, validIds[v], AidHeartsick ^ unchecked((uint)validIds[v]),
                        dangerWeight: 2.5f, actionId: AidHeartsick));
                }

                // Self-carrier must also avoid splashing forbidden allies (3-heart in Beat 1; >0-heart or opposite role in Beat 2).
                var selfForbiddenAllies = targetForbidden[selfCarrierIdx];
                for (var s = 0; s < world.Party.Length; s++)
                {
                    ref readonly var p = ref world.Party[s];
                    if (p.IsDead || p.EntityId == selfId)
                        continue;
                    var slot = p.PartySlot >= 0 ? p.PartySlot : s;
                    if ((uint)slot < 8u && selfForbiddenAllies.Has(slot))
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            p.PosXZ, 6f, hazStart, _endSec,
                            HazardCertainty.AllyOwnedDynamic, p.EntityId, AidHeartsick ^ unchecked((uint)p.EntityId) ^ 0x48530000u,
                            dangerWeight: 2.0f, actionId: AidHeartsick));
                    }
                }
                return;
            }

            Span<int> eligibleIdx = stackalloc int[4];
            var eligibleCount = 0;
            for (var v = 0; v < validCount; v++)
            {
                var selfForbid = (uint)selfSlot < 8u && targetForbidden[v].Has(selfSlot);
                if (selfForbid)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        validPos[v], 6f, hazStart, _endSec,
                        HazardCertainty.DeterministicStatic, validIds[v], AidHeartsick ^ unchecked((uint)validIds[v]),
                        dangerWeight: 2.5f, actionId: AidHeartsick));
                }
                else
                {
                    eligibleIdx[eligibleCount++] = v;
                }
            }

            if (eligibleCount == 0)
                return;

            if (eligibleCount == 1)
            {
                var v = eligibleIdx[0];
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = validPos[v],
                    RadiusYalms = 4.5f,
                    TargetEntityId = validIds[v],
                    TargetPartyMask = (~targetForbidden[v]) & PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
                return;
            }

            var slots = default(SlotCandidateBuffer8);
            var slotAllowed = PartyBitMask.Empty;
            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                ? world.Player.PartyPosition.ToMask()
                : PartyPositionMask.None;
            var myCarrierV = -1;
            var hasGrouping = false;
            var groupMode = byRole ? PartyGroupingMode.RoleSplit : PartyGroupingMode.Auto;

            for (var e = 0; e < eligibleCount; e++)
            {
                var v = eligibleIdx[e];
                slotAllowed |= (~targetForbidden[v]) & PartyBitMask.All8;
                var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                    groupMode, carrierPositions[..validCount], v, out var groupMask);
                if (resolved)
                {
                    hasGrouping = true;
                    if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                        myCarrierV = v;
                }

                slots[e] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)e,
                    AnchorXZ = validPos[v],
                    CoreRadiusYalms = 4.5f,
                    AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                    ForbiddenPartyMask = targetForbidden[v],
                    IsVitalSlot = true,
                    MinSoakers = (byte)(byRole ? 1 : 2),
                    MaxSoakers = (byte)(byRole ? 2 : 3)
                };
            }

            for (var v = 0; v < validCount; v++)
            {
                if (world.TryFindPartySlot(validIds[v], out var cSlot) && (uint)cSlot < 8u && cSlot != selfSlot)
                    slotAllowed = slotAllowed.Without(cSlot);
            }

            if (hasGrouping && myCarrierV >= 0)
            {
                for (var e = 0; e < eligibleCount; e++)
                {
                    var v = eligibleIdx[e];
                    if (v == myCarrierV)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        validPos[v], 6f, hazStart, _endSec,
                        HazardCertainty.DeterministicStatic, validIds[v], AidHeartsick ^ unchecked((uint)validIds[v]),
                        dangerWeight: 2.5f, actionId: AidHeartsick));
                }
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidHeartsick,
                StageIndex = 0,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = (byte)eligibleCount,
                Slots = slots,
                ResolveAtSec = _endSec,
                AllowedPartyMask = slotAllowed
            });
        }
    }

    /// <summary>
    /// Tracks Alarm Pheromones Blinding Love charges (45x5 rect), bait lines (50x4 rect), and live OidGroupbee pre-cast predictions.
    /// </summary>
    private sealed class M2sBlindingLoveComponent : EncounterComponent
    {
        private struct LineEntry
        {
            public ulong SourceEntityId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float HalfWidth;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private readonly LineEntry[] _lines = new LineEntry[24];
        private int _count;

        public M2sBlindingLoveComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            Array.Clear(_lines);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBlindingLoveBaitAoe);
            sink.RegisterOwnedActionId(AidBlindingLoveCharge1);
            sink.RegisterOwnedActionId(AidBlindingLoveCharge1Aoe);
            sink.RegisterOwnedActionId(AidBlindingLoveCharge2);
            sink.RegisterOwnedActionId(AidBlindingLoveCharge2Aoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidBlindingLoveBaitAoe:
                    Upsert(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 50f, 4f, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.0f, cast.ActionId);
                    break;
                case AidBlindingLoveCharge1:
                case AidBlindingLoveCharge2:
                {
                    var origin = caster.PosXZ;
                    var facing = cast.RotationRad;
                    var len = 45f;
                    if (cast.HasLocation && Vector2.DistanceSquared(origin, cast.LocationXZ) > 1f)
                    {
                        facing = MechanicsMath.FacingBetween(origin, cast.LocationXZ);
                        len = MathF.Max(45f, Vector2.Distance(origin, cast.LocationXZ));
                    }
                    Upsert(caster.EntityId, origin, facing, len, 5f, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.3f, cast.ActionId);
                    break;
                }
                case AidBlindingLoveCharge1Aoe:
                case AidBlindingLoveCharge2Aoe:
                    Upsert(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 45f, 5f, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.0f, cast.ActionId);
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidBlindingLoveBaitAoe or AidBlindingLoveCharge1 or AidBlindingLoveCharge2 or AidBlindingLoveCharge1Aoe or AidBlindingLoveCharge2Aoe))
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = _count - 1; i >= 0; i--)
            {
                var sameSrc = caster.EntityId != 0UL && _lines[i].SourceEntityId == caster.EntityId;
                if (_lines[i].ActionId == cast.ActionId && (sameSrc || Vector2.DistanceSquared(_lines[i].OriginXZ, pos) < 4f))
                {
                    _lines[i] = _lines[--_count];
                    _lines[_count] = default;
                    break;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                var l = _lines[i];
                if (l.EndSec + 0.3f < world.NowSec)
                {
                    _lines[i] = _lines[--_count];
                    _lines[_count] = default;
                    continue;
                }
                var startSec = MathF.Max(world.NowSec, l.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(
                    l.OriginXZ, l.FacingRad, l.Length, l.HalfWidth, startSec, l.EndSec,
                    backLengthYalms: 0f, HazardCertainty.DeterministicStatic, l.SourceEntityId,
                    l.ActionId ^ unchecked((uint)(i + 1)), dangerWeight: 1f, actionId: l.ActionId));
            }

            // Track live Alarm Pheromones OidGroupbee actors for pre-cast line prediction and Mario Kart edge baiting.
            var liveGroupBees = 0;
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var a = ref actors[i];
                if (a.DataId != OidGroupbee || a.IsDead)
                    continue;
                liveGroupBees++;

                var alreadyTracked = false;
                for (var l = 0; l < _count; l++)
                {
                    if (_lines[l].SourceEntityId == a.EntityId)
                    {
                        alreadyTracked = true;
                        break;
                    }
                }
                if (!alreadyTracked)
                {
                    var aimFacing = a.FacingRad;
                    if (a.TargetId != 0UL && world.TryFindActor(a.TargetId, out var aimTarget) && Vector2.DistanceSquared(a.PosXZ, aimTarget.PosXZ) > 1f)
                        aimFacing = MechanicsMath.FacingBetween(a.PosXZ, aimTarget.PosXZ);

                    sink.SubmitFutureHazard(HazardSpec.Rect(
                        a.PosXZ,
                        aimFacing,
                        lengthYalms: 45f,
                        halfWidthYalms: 5f,
                        startSec: world.NowSec + 1.5f,
                        endSec: world.NowSec + 5.5f,
                        backLengthYalms: 0f,
                        certainty: HazardCertainty.DeterministicStatic,
                        ownerEntityId: a.EntityId,
                        id: AidBlindingLoveCharge1 ^ unchecked((uint)a.EntityId),
                        dangerWeight: 0.65f, actionId: AidBlindingLoveCharge1));
                }
            }

            if (liveGroupBees > 0)
            {
                var baitOpt = Module.ActiveStrategy.GetOption("alarm_pheromones.bait", "mario_kart_cw");
                if (!string.Equals(baitOpt, "uptime_center", StringComparison.OrdinalIgnoreCase))
                {
                    var ccw = string.Equals(baitOpt, "mario_kart_ccw", StringComparison.OrdinalIgnoreCase);
                    var rel = world.Player.PosXZ - ArenaCenterXZ;
                    var curAngle = rel.LengthSquared() > 0.25f ? MathF.Atan2(rel.X, -rel.Y) : 0f;
                    var stepAngle = curAngle + (ccw ? -25f * DegToRad : 25f * DegToRad);
                    var perimeterSpot = ArenaCenterXZ + new Vector2(MathF.Sin(stepAngle), -MathF.Cos(stepAngle)) * 16.5f;
                    var selfMask = (uint)world.PlayerSlot < 8u ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = perimeterSpot,
                        RadiusYalms = 2.5f,
                        TargetPartyMask = selfMask,
                        Weight = 1.6f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 2.0f,
                        IsMandatory = false
                    });
                }
            }
        }

        private void Upsert(ulong sourceId, Vector2 origin, float facingRad, float length, float halfWidth, float startSec, float endSec, uint aid)
        {
            if (sourceId != 0UL)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_lines[i].SourceEntityId == sourceId && _lines[i].ActionId == aid)
                    {
                        _lines[i].OriginXZ = origin;
                        _lines[i].FacingRad = facingRad;
                        _lines[i].Length = length;
                        _lines[i].HalfWidth = halfWidth;
                        _lines[i].StartSec = startSec;
                        _lines[i].EndSec = endSec;
                        return;
                    }
                }
            }
            if (_count >= _lines.Length)
                return;
            _lines[_count++] = new LineEntry
            {
                SourceEntityId = sourceId,
                OriginXZ = origin,
                FacingRad = facingRad,
                Length = length,
                HalfWidth = halfWidth,
                StartSec = startSec,
                EndSec = endSec,
                ActionId = aid
            };
        }
    }

    /// <summary>
    /// Tracks Poison Sting marked players (with edge-drop goal) and EventObj voidzones with phase clear and TTL safeguards.
    /// </summary>
    private sealed class M2sPoisonStingVoidzoneComponent : EncounterComponent
    {
        private const int MaxZones = 24;
        private const int MaxBaits = 8;
        private const float VoidzoneTtlSec = 60f;
        private const float PoisonStingDurationSec = 6.0f;

        private struct ZoneEntry
        {
            public ulong EntityId;
            public Vector2 PosXZ;
            public float FirstSeenSec;
            public bool Active;
            public bool Expired;
        }

        private struct BaitEntry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly ZoneEntry[] _zones = new ZoneEntry[MaxZones];
        private int _count;
        private readonly BaitEntry[] _baits = new BaitEntry[MaxBaits];
        private int _baitCount;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public M2sPoisonStingVoidzoneComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _baitCount = 0;
            Array.Clear(_zones);
            Array.Clear(_baits);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconPoisonSting);
            sink.RegisterOwnedActionId(AidPoisonStingAoe);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconPoisonSting)
                return;
            var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (tid == 0UL)
                return;
            for (var i = 0; i < _baitCount; i++)
            {
                if (_baits[i].TargetId == tid)
                {
                    _baits[i].StartSec = nowSec;
                    _baits[i].EndSec = nowSec + PoisonStingDurationSec;
                    return;
                }
            }
            if (_baitCount < MaxBaits)
            {
                _baits[_baitCount++] = new BaitEntry
                {
                    TargetId = tid,
                    StartSec = nowSec,
                    EndSec = nowSec + PoisonStingDurationSec
                };
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHoneyBLiveBeat3)
            {
                for (var i = 0; i < _count; i++)
                    _zones[i].Expired = true;
            }
            else if (cast.ActionId == AidPoisonStingAoe && cast.TargetEntityId != 0UL)
            {
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + PoisonStingDurationSec;
                for (var i = 0; i < _baitCount; i++)
                {
                    if (_baits[i].TargetId == cast.TargetEntityId)
                    {
                        _baits[i].EndSec = endSec;
                        return;
                    }
                }
                if (_baitCount < MaxBaits)
                {
                    _baits[_baitCount++] = new BaitEntry
                    {
                        TargetId = cast.TargetEntityId,
                        StartSec = nowSec,
                        EndSec = endSec
                    };
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidPoisonStingAoe)
                return;
            for (var i = _baitCount - 1; i >= 0; i--)
            {
                if (cast.TargetEntityId == 0UL || _baits[i].TargetId == cast.TargetEntityId)
                {
                    _baits[i] = _baits[--_baitCount];
                    _baits[_baitCount] = default;
                }
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidPoisonStingVoidzone)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_zones[i].EntityId == actor.EntityId)
                    return;
            }
            if (_count < MaxZones)
            {
                _zones[_count++] = new ZoneEntry
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    FirstSeenSec = nowSec,
                    Active = true,
                    Expired = false
                };
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _baitCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _baits[i].EndSec + 0.5f)
                {
                    _baits[i] = _baits[--_baitCount];
                    _baits[_baitCount] = default;
                }
            }

            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var a = ref actors[i];
                if (a.DataId != OidPoisonStingVoidzone || a.IsDead)
                    continue;
                var found = false;
                for (var j = 0; j < _count; j++)
                {
                    if (_zones[j].EntityId == a.EntityId)
                    {
                        _zones[j].PosXZ = a.PosXZ;
                        found = true;
                        break;
                    }
                }
                if (!found && _count < MaxZones)
                {
                    _zones[_count++] = new ZoneEntry
                    {
                        EntityId = a.EntityId,
                        PosXZ = a.PosXZ,
                        FirstSeenSec = world.NowSec,
                        Active = true,
                        Expired = false
                    };
                }
            }

            for (var i = 0; i < _count; i++)
            {
                if (_zones[i].Active && !_zones[i].Expired && world.NowSec > _zones[i].FirstSeenSec + VoidzoneTtlSec)
                    _zones[i].Expired = true;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var z = ref _zones[i];
                if (!z.Active || z.Expired)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    z.PosXZ, 6f, world.NowSec, world.NowSec + 1f,
                    HazardCertainty.DeterministicStatic, z.EntityId, AidPoisonStingAoe ^ unchecked((uint)z.EntityId),
                    dangerWeight: 1f, actionId: AidPoisonStingAoe));
            }

            var selfId = world.Player.EntityId;
            var selfMarked = false;
            var selfEndSec = 0f;
            for (var i = 0; i < _baitCount; i++)
            {
                ref readonly var b = ref _baits[i];
                var startSec = MathF.Max(world.NowSec, b.EndSec - 0.35f);
                if (b.TargetId == selfId)
                {
                    selfMarked = true;
                    selfEndSec = b.EndSec;
                    continue;
                }

                if (!world.TryFindActor(b.TargetId, out var target) || target.IsDead)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ, 6f, startSec, b.EndSec,
                    HazardCertainty.AllyOwnedDynamic, b.TargetId, AidPoisonStingAoe ^ unchecked((uint)b.TargetId) ^ 0x50530000u,
                    dangerWeight: 2.0f, actionId: AidPoisonStingAoe));
            }

            if (selfMarked)
            {
                var edgeSpot = ChooseOuterEdgeDropSpot(in world);
                var selfMask = (uint)world.PlayerSlot < 8u ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = edgeSpot,
                    RadiusYalms = 2.0f,
                    TargetPartyMask = selfMask,
                    Weight = 4.0f,
                    StartSec = world.NowSec,
                    EndSec = selfEndSec,
                    IsMandatory = true
                });
            }
        }

        private Vector2 ChooseOuterEdgeDropSpot(in EncounterWorldView world)
        {
            var dropOpt = Module.ActiveStrategy.GetOption("poison_sting.drop", "edge_cw");
            var preferCcw = string.Equals(dropOpt, "edge_ccw", StringComparison.OrdinalIgnoreCase);
            var playerPos = world.Player.PosXZ;
            var rel = playerPos - ArenaCenterXZ;
            var baseAngle = rel.LengthSquared() > 0.25f ? MathF.Atan2(rel.X, -rel.Y) : 0f;

            var bestSpot = ArenaCenterXZ + new Vector2(MathF.Sin(baseAngle), -MathF.Cos(baseAngle)) * 17.5f;
            var bestScore = float.NegativeInfinity;
            const int Samples = 16;
            for (var s = 0; s < Samples; s++)
            {
                var step = s * (MechanicsMath.TwoPi / Samples);
                var ang = preferCcw ? baseAngle - step : baseAngle + step;
                var cand = ArenaCenterXZ + new Vector2(MathF.Sin(ang), -MathF.Cos(ang)) * 17.5f;

                var minObstacleDist = 20f;
                for (var z = 0; z < _count; z++)
                {
                    if (!_zones[z].Active || _zones[z].Expired)
                        continue;
                    var d = Vector2.Distance(cand, _zones[z].PosXZ);
                    if (d < minObstacleDist)
                        minObstacleDist = d;
                }
                for (var b = 0; b < _baitCount; b++)
                {
                    if (_baits[b].TargetId == world.Player.EntityId)
                        continue;
                    if (world.TryFindActor(_baits[b].TargetId, out var other) && !other.IsDead)
                    {
                        var d = Vector2.Distance(cand, other.PosXZ);
                        if (d < minObstacleDist)
                            minObstacleDist = d;
                    }
                }

                var moveDist = Vector2.Distance(playerPos, cand);
                var score = MathF.Min(minObstacleDist, 12f) * 2.5f - moveDist * 0.45f;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestSpot = cand;
                }
            }
            return bestSpot;
        }
    }

    /// <summary>
    /// Tracks Rotten Heart paired venom debuffs (orders 1-4) and partner tethers.
    /// </summary>
    private sealed class M2sRottenHeartComponent : EncounterComponent
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private readonly int[] _order = new int[8];
        private readonly sbyte[] _polarity = new sbyte[8]; // +1 = Alpha, -1 = Beta
        private readonly float[] _expireSec = new float[8];
        private int _numBursts;
        private float _lastBurstSec;
        private int _numRaidwides;
        private bool _active;

        public M2sRottenHeartComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_order);
            Array.Clear(_polarity);
            Array.Clear(_expireSec);
            _numBursts = 0;
            _lastBurstSec = -100f;
            _numRaidwides = 0;
            _active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRottenHeart);
            sink.RegisterOwnedActionId(AidRottenHeartAoe);
            sink.RegisterOwnedActionId(AidRottenHeartBigBurst);
            sink.RegisterOwnedTetherId(TetherRottenHeart);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId is not (SidBeelovedVenomA or SidBeelovedVenomB))
                return;
            if ((uint)actor.PartySlot >= 8u)
                return;
            _active = true;
            _polarity[actor.PartySlot] = status.StatusId == SidBeelovedVenomA ? (sbyte)1 : (sbyte)-1;
            _expireSec[actor.PartySlot] = nowSec + status.RemainingSec;
            _order[actor.PartySlot] = status.RemainingSec switch
            {
                < 20f => 1,
                < 35f => 2,
                < 50f => 3,
                _ => 4
            };
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId is not (SidBeelovedVenomA or SidBeelovedVenomB))
                return;
            if ((uint)actor.PartySlot >= 8u)
                return;
            _order[actor.PartySlot] = 0;
            _polarity[actor.PartySlot] = 0;
            _expireSec[actor.PartySlot] = 0f;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherRottenHeart)
                _active = true;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidRottenHeartBigBurst:
                    // Both partners may emit a cast event on the same detonation; debounce within 1.5s.
                    if (nowSec > _lastBurstSec + 1.5f)
                    {
                        _numBursts++;
                        _lastBurstSec = nowSec;
                        if (_numBursts >= 4)
                        {
                            _active = false;
                            _numBursts = 0;
                            _numRaidwides = 0;
                            Array.Clear(_order);
                            Array.Clear(_polarity);
                            Array.Clear(_expireSec);
                        }
                    }
                    break;
                case AidCallMeHoney:
                    if (_active)
                        _numRaidwides++;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;
            var anyPending = false;
            for (var i = 0; i < 8; i++)
            {
                if (_order[i] > _numBursts && world.NowSec <= _expireSec[i] + 2.0f)
                {
                    anyPending = true;
                    break;
                }
            }
            if (!anyPending && _numBursts > 0)
            {
                _active = false;
                _numBursts = 0;
                _numRaidwides = 0;
                Array.Clear(_order);
                Array.Clear(_polarity);
                Array.Clear(_expireSec);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var playerSlot = world.PlayerSlot;
            if ((uint)playerSlot >= 8u)
                return;
            var myOrder = _order[playerSlot];
            var myColor = _polarity[playerSlot];
            if (myOrder <= 0 || myColor == 0 || myOrder <= _numBursts)
                return;

            var partnerSlot = -1;
            for (var i = 0; i < 8; i++)
            {
                if (i == playerSlot || _order[i] <= 0)
                    continue;
                if (_polarity[i] == -myColor)
                {
                    if (_order[i] == myOrder && partnerSlot < 0)
                    {
                        partnerSlot = i;
                    }
                    else if (world.TryGetPartyMember(i, out var wrongOpposite) && !wrongOpposite.IsDead)
                    {
                        // Avoid touching any different-order opposite-polarity ally (early detonation wipes).
                        sink.SubmitHazard(HazardSpec.Circle(
                            wrongOpposite.PosXZ,
                            3.0f,
                            world.NowSec,
                            world.NowSec + 1.5f,
                            HazardCertainty.AllyOwnedDynamic,
                            wrongOpposite.EntityId,
                            AidRottenHeartAoe ^ unchecked((uint)wrongOpposite.EntityId),
                            dangerWeight: 2.5f,
                            actionId: AidRottenHeartAoe));
                    }
                }
            }

            if (partnerSlot >= 0 && world.TryGetPartyMember(partnerSlot, out var partner) && !partner.IsDead)
            {
                var myRem = _expireSec[playerSlot] - world.NowSec;
                var vulnCleared = world.NowSec >= _lastBurstSec + 6.5f;
                var imminent = (myRem > 0f && myRem <= 5.5f)
                    || (vulnCleared && ((myRem > 0f && myRem <= 8.0f) || myOrder == _numRaidwides + 1));
                sink.SubmitCoupledBand(new CoupledBandSpec
                {
                    RuleId = AidRottenHeartBigBurst,
                    Kind = CoupledBandKind.PairDistanceBand,
                    PartnerEntityId = partner.EntityId,
                    AnchorXZ = partner.PosXZ,
                    MinDistanceYalms = imminent ? 0f : 5.5f,
                    MaxDistanceYalms = imminent ? 2.5f : 30f,
                    ExclusionRadiusYalms = imminent ? 0f : 3.5f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 5f,
                    Weight = imminent ? 1.5f : 0.8f,
                    ActionId = AidRottenHeartBigBurst,
                    IsContinuous = true
                });
            }
        }
    }
}
