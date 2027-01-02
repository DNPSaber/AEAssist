using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.ExMh;

/// <summary>
/// Hand-authored encounter script for Ex6GuardianArkveld (duty 'ex_mh', Territory 1306, CFC 1044).
/// Ported from BossModReborn Dawntrail/Extreme/Ex6GuardianArkveld.
/// </summary>
public sealed class ExMhEncounterScript : EcsEncounterModule
{
    public const string Key = "ex_mh";
    public const uint MapTerritoryId = 1306u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 20.030838f;

    internal const uint OidBoss = 0x48E5u;
    internal const uint OidCrackedCrystal1 = 0x48E7u;
    internal const uint OidCrackedCrystal2 = 0x48E6u;

    internal const uint AidRoar1 = 43950u;
    internal const uint AidRoar2 = 45202u;
    internal const uint AidRoar3 = 43951u;

    internal const uint AidChainbladeBlowFirst1 = 43889u;
    internal const uint AidChainbladeBlowFirst2 = 43890u;
    internal const uint AidChainbladeBlowFirst3 = 45077u;
    internal const uint AidChainbladeBlowFirst4 = 45078u;
    internal const uint AidChainbladeBlowFirst5 = 45086u;
    internal const uint AidChainbladeBlowFirst6 = 45087u;
    internal const uint AidChainbladeBlowFirst7 = 45083u;
    internal const uint AidChainbladeBlowFirst8 = 45084u;
    internal const uint AidChainbladeBlowRest1 = 45079u;
    internal const uint AidChainbladeBlowRest2 = 45080u;
    internal const uint AidChainbladeBlowRest3 = 43895u;
    internal const uint AidChainbladeBlowRest4 = 43896u;
    internal const uint AidChainbladeBlowRest5 = 45091u;
    internal const uint AidChainbladeBlowRest6 = 45092u;
    internal const uint AidChainbladeBlowRest7 = 45094u;
    internal const uint AidChainbladeBlowRest8 = 45095u;

    internal const uint AidWyvernsRadianceCleaveFirstL1 = 43891u;
    internal const uint AidWyvernsRadianceCleaveFirstR2 = 45088u;
    internal const uint AidWyvernsRadianceCleaveFirstR1 = 43892u;
    internal const uint AidWyvernsRadianceCleaveFirstL2 = 45085u;
    internal const uint AidWyvernsRadianceCleaveSecondR1 = 43898u;
    internal const uint AidWyvernsRadianceCleaveSecondL2 = 45093u;
    internal const uint AidWyvernsRadianceCleaveSecondL1 = 43897u;
    internal const uint AidWyvernsRadianceCleaveSecondR2 = 45096u;

    internal const uint AidGuardianSiegeflight1 = 43900u;
    internal const uint AidGuardianSiegeflight2 = 45099u;
    internal const uint AidGuardianSiegeflightFollowup1 = 45111u;
    internal const uint AidGuardianSiegeflightFollowup2 = 45125u;
    internal const uint AidGuardianResonanceRect1 = 43901u;
    internal const uint AidGuardianResonanceRect2 = 45100u;
    internal const uint AidWyvernsSiegeflight1 = 43903u;
    internal const uint AidWyvernsSiegeflight2 = 45101u;
    internal const uint AidWyvernsRadianceSides1 = 43905u;
    internal const uint AidWyvernsRadianceSides2 = 43904u;
    internal const uint AidWyvernsRadianceSides3 = 45102u;
    internal const uint AidWyvernsRadianceSides4 = 45103u;

    internal const uint AidWyvernsRadianceRect1 = 43944u;
    internal const uint AidWyvernsRadianceRect2 = 43945u;
    internal const uint AidWyvernsRadianceRect3 = 43946u;

    internal const uint AidWhiteFlash = 43906u;
    internal const uint AidDragonspark = 43907u;
    internal const uint AidWildEnergy = 43932u;

    internal const uint AidWyvernsRadianceExaflareFirst = 43940u;
    internal const uint AidWyvernsRadianceExaflareRest = 43941u;
    internal const uint AidWyvernsRadianceCircle = 43942u;

    internal const uint AidWyvernsRadianceChargeTelegraph = 43908u;
    internal const uint AidWyvernsRadianceConcentricTelegraph = 45110u;
    internal const uint AidRushFirst = 43909u;
    internal const uint AidRushRest = 43910u;
    internal const uint AidWyvernsRadianceConcentric1 = 43911u;
    internal const uint AidWyvernsRadianceConcentric2 = 43912u;
    internal const uint AidWyvernsRadianceConcentric3 = 43913u;
    internal const uint AidWyvernsRadianceConcentric4 = 43914u;

    internal const uint AidWyvernsOuroblade1 = 43916u;
    internal const uint AidWyvernsOuroblade2 = 43918u;
    internal const uint AidWyvernsOuroblade3 = 45107u;
    internal const uint AidWyvernsOuroblade4 = 45108u;

    internal const uint AidSteeltailThrustShell = 43949u;
    internal const uint AidSteeltailThrust1 = 44805u;
    internal const uint AidSteeltailThrust2 = 45109u;

    internal const uint AidChainbladeChargeVisual = 43947u;
    internal const uint AidChainbladeCharge = 44812u;
    internal const uint AidWyvernsRadianceChainbladeCharge = 43933u;

    internal const uint AidAethericResonance = 43919u;
    internal const uint AidGuardianResonanceAoe = 43923u;
    internal const uint AidGuardianResonanceTower1 = 43921u;
    internal const uint AidGuardianResonanceTower2 = 43920u;
    internal const uint AidGreaterResonance = 43922u;

    internal const uint AidWyvernsVengeanceFirst1 = 43926u;
    internal const uint AidWyvernsVengeanceFirst2 = 43952u;
    internal const uint AidWyvernsVengeanceRest1 = 43927u;
    internal const uint AidWyvernsVengeanceRest2 = 43953u;

    internal const uint AidWyvernsRadianceCrackedCrystalBigVisual = 43925u;
    internal const uint AidWyvernsRadianceCrackedCrystalSmallVisual = 43924u;
    internal const uint AidWyvernsRadianceCrackedCrystalBig = 44810u;
    internal const uint AidWyvernsRadianceCrackedCrystalSmall = 44809u;

    internal const uint AidForgedFuryVisual = 43934u;
    internal const uint AidForgedFury1 = 43935u;
    internal const uint AidForgedFury2 = 44792u;
    internal const uint AidForgedFury3 = 44793u;

    internal const uint AidClamorousChaseVisual1 = 43958u;
    internal const uint AidClamorousChaseVisual2 = 43955u;
    internal const uint AidClamorousChaseJump1 = 43959u;
    internal const uint AidClamorousChaseJump2 = 43956u;
    internal const uint AidClamorousChaseCleave1 = 43960u;
    internal const uint AidClamorousChaseCleave2 = 43957u;

    internal const uint AidWyvernsWealVisual1 = 43936u;
    internal const uint AidWyvernsWealFirst = 43937u;
    internal const uint AidWyvernsWealRepeat = 43938u;

    internal const uint AidForgedFuryEnrageVisual = 43954u;
    internal const uint AidForgedFuryEnrage = 44878u;

    internal const uint IconChainbladeCharge = 100u;
    internal const uint IconWildEnergy = 101u;
    internal const uint Icon1 = 404u;
    internal const uint Icon8 = 411u;
    internal const uint IconWyvernsWeal = 470u;

    internal const uint TetherClamorousChase1 = 1u;
    internal const uint TetherClamorousChase57 = 57u;

    internal const float DegToRad = MathF.PI / 180f;
    internal const float RadToDeg = 180f / MathF.PI;

    public ExMhEncounterScript()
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
        b.Oid(OidBoss, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRoar1, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRoar2, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRoar3, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAethericResonance, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidForgedFuryVisual, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidForgedFury1, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidForgedFury2, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidForgedFury3, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidForgedFuryEnrageVisual, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidForgedFuryEnrage, severity: 5, hintCode: "enrage");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ChainbladeBlowAndCleaveComponent(this));
        ActivatePersistentComponent(new GuardianWyvernsSiegeflightComponent(this));
        ActivatePersistentComponent(new WyvernsRadianceExaflare1Component(this));
        ActivatePersistentComponent(new WyvernsRadianceExaflare2Component(this));
        ActivatePersistentComponent(new WyvernsRadianceRushComponent(this));
        ActivatePersistentComponent(new WyvernsRadianceConcentricRingsComponent(this));
        ActivatePersistentComponent(new GuardianResonanceTowersComponent(this));
        ActivatePersistentComponent(new WyvernsVengeanceAndCrystalsComponent(this));
        ActivatePersistentComponent(new ClamorousChaseComponent(this));
        ActivatePersistentComponent(new WyvernsWealComponent(this));
        ActivatePersistentComponent(new OurobladeAndSteeltailComponent(this));
        ActivatePersistentComponent(new ArkveldUnifiedStackComponent(this));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidWildEnergy, 6f, suppressHeadmarkerId: IconWildEnergy));
    }

    internal static Vector2 OrthoL(Vector2 v) => new(v.Y, -v.X);
    internal static Vector2 OrthoR(Vector2 v) => new(-v.Y, v.X);

    /// <summary>
    /// Unified stack handler for WhiteFlash (43906), Dragonspark (43907), and ChainbladeCharge (44812)
    /// which all share Headmarker 100. Gates HM 100 icon tracking on ChainbladeChargeVisual (43947)
    /// so dual 4-4 healer stacks never collide with the 8-man icon stack, and switches between Game8 N/S
    /// and standard LightParty grouping via ActiveStrategy ("stacks.grouping").
    /// </summary>
    private sealed class ArkveldUnifiedStackComponent : EncounterComponent
    {
        private const int MaxStacks = 4;
        private const float StackRadiusYalms = 6f;
        private const float ChainbladeChargeDurationSec = 8.4f;
        private const float ChainbladeChargeArmWindowSec = 12f;

        private const PartyPositionMask NorthGroupMask =
            PartyPositionMask.MT | PartyPositionMask.H1 | PartyPositionMask.D1 | PartyPositionMask.D2;
        private const PartyPositionMask SouthGroupMask =
            PartyPositionMask.ST | PartyPositionMask.H2 | PartyPositionMask.D3 | PartyPositionMask.D4;

        private struct StackEntry
        {
            public ulong CasterId;
            public ulong TargetId;
            public uint ActionId;
            public float StartSec;
            public float EndSec;
            public bool FromIcon;
        }

        private readonly StackEntry[] _stacks = new StackEntry[MaxStacks];
        private int _count;
        private bool _chainbladeChargeArmed;
        private float _chainbladeChargeArmExpireSec;

        public ArkveldUnifiedStackComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_stacks, 0, _count);
            _count = 0;
            _chainbladeChargeArmed = false;
            _chainbladeChargeArmExpireSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconChainbladeCharge);
            sink.RegisterOwnedActionId(AidWhiteFlash);
            sink.RegisterOwnedActionId(AidDragonspark);
            sink.RegisterOwnedActionId(AidChainbladeChargeVisual);
            sink.RegisterOwnedActionId(AidChainbladeCharge);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidChainbladeChargeVisual)
            {
                _chainbladeChargeArmed = true;
                _chainbladeChargeArmExpireSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + ChainbladeChargeArmWindowSec;
                return;
            }

            if (cast.ActionId is not (AidWhiteFlash or AidDragonspark or AidChainbladeCharge))
                return;

            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            if (targetId == 0UL)
                return;
            var defaultDur = cast.ActionId == AidChainbladeCharge ? ChainbladeChargeDurationSec : 5f;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + defaultDur;

            if (cast.ActionId is AidWhiteFlash or AidDragonspark)
            {
                _chainbladeChargeArmed = false;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_stacks[i].FromIcon)
                        RemoveAt(i);
                }
            }

            UpsertStack(caster.EntityId, targetId, cast.ActionId, nowSec, endSec, fromIcon: false);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconChainbladeCharge)
                return;

            if (!_chainbladeChargeArmed || nowSec > _chainbladeChargeArmExpireSec)
                return;

            for (var i = 0; i < _count; i++)
            {
                if (_stacks[i].ActionId is AidWhiteFlash or AidDragonspark)
                    return;
            }

            var recipientId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (recipientId == 0UL)
                return;

            UpsertStack(0UL, recipientId, AidChainbladeCharge, nowSec, nowSec + ChainbladeChargeDurationSec, fromIcon: true);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidChainbladeChargeVisual)
            {
                _chainbladeChargeArmed = false;
                return;
            }

            if (cast.ActionId is not (AidWhiteFlash or AidDragonspark or AidChainbladeCharge))
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_stacks[i].ActionId == cast.ActionId && _stacks[i].CasterId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            ClearResolved(caster.EntityId, cast.ActionId, cast.TargetEntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            ClearResolved(caster.EntityId, cast.ActionId, cast.TargetEntityId);
        }

        private void ClearResolved(ulong casterId, uint actionId, ulong targetEntityId)
        {
            if (actionId == AidChainbladeCharge)
                _chainbladeChargeArmed = false;

            if (_count == 0 || actionId is not (AidWhiteFlash or AidDragonspark or AidChainbladeCharge))
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_stacks[i].ActionId != actionId)
                    continue;
                var matchCaster = _stacks[i].CasterId != 0UL && _stacks[i].CasterId == casterId;
                var matchTarget = targetEntityId != 0UL && _stacks[i].TargetId == targetEntityId;
                if (!matchCaster && !matchTarget && _count > 1)
                    continue;
                RemoveAt(i);
                return;
            }

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_stacks[i].ActionId == actionId)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_chainbladeChargeArmed && world.NowSec > _chainbladeChargeArmExpireSec)
                _chainbladeChargeArmed = false;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _stacks[i].EndSec + 1.0f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            Span<ulong> carrierIds = stackalloc ulong[MaxStacks];
            Span<uint> carrierActions = stackalloc uint[MaxStacks];
            Span<Vector2> carrierPos = stackalloc Vector2[MaxStacks];
            Span<PartyPosition> carrierPartyPos = stackalloc PartyPosition[MaxStacks];
            Span<int> carrierSlots = stackalloc int[MaxStacks];
            Span<float> carrierStart = stackalloc float[MaxStacks];
            Span<float> carrierEnd = stackalloc float[MaxStacks];
            var validCount = 0;
            var selfCarrierIdx = -1;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _stacks[i];
                if (s.TargetId == 0UL)
                    continue;
                Vector2 pos;
                PartyPosition pPos;
                if (s.TargetId == selfId)
                {
                    if (world.Player.IsDead)
                        continue;
                    pos = world.Player.PosXZ;
                    pPos = world.Player.PartyPosition;
                    selfCarrierIdx = validCount;
                }
                else if (world.TryFindActor(s.TargetId, out var target) && !target.IsDead)
                {
                    pos = target.PosXZ;
                    pPos = target.PartyPosition;
                }
                else
                {
                    continue;
                }

                carrierIds[validCount] = s.TargetId;
                carrierActions[validCount] = s.ActionId;
                carrierPos[validCount] = pos;
                carrierPartyPos[validCount] = pPos;
                carrierSlots[validCount] = world.TryFindPartySlot(s.TargetId, out var cSlot) ? cSlot : -1;
                carrierStart[validCount] = s.StartSec;
                carrierEnd[validCount] = s.EndSec;
                validCount++;
            }

            if (validCount == 0)
                return;

            var primaryActionId = carrierActions[0];

            if (selfCarrierIdx >= 0)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.PersonalDamage,
                    TargetEntityId = selfId,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = carrierActions[selfCarrierIdx],
                    TriggerAtSec = MathF.Max(world.NowSec, carrierEnd[selfCarrierIdx]),
                    Severity = 3,
                    HintCode = "stack_soak"
                });
                for (var c = 0; c < validCount; c++)
                {
                    if (c == selfCarrierIdx)
                        continue;
                    var hazStart = MathF.Max(world.NowSec, carrierEnd[c] - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        carrierPos[c], StackRadiusYalms, hazStart, carrierEnd[c],
                        HazardCertainty.DeterministicStatic, carrierIds[c], carrierActions[c] ^ (uint)(c + 1),
                        dangerWeight: 2.5f, actionId: carrierActions[c]));
                }
                return;
            }

            if (validCount == 1)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = carrierPos[0],
                    RadiusYalms = MathF.Max(1f, StackRadiusYalms * 0.8f),
                    TargetEntityId = carrierIds[0],
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = carrierStart[0],
                    EndSec = carrierEnd[0],
                    IsMandatory = true
                });
                return;
            }

            var groupingOpt = Module.ActiveStrategy.GetOption("stacks.grouping", "std_lp");
            var preferGame8Ns = string.Equals(groupingOpt, "game8_ns", StringComparison.OrdinalIgnoreCase);

            var useNorthSouth = false;
            var g0Mask = PartyPositionMask.All;
            var g1Mask = PartyPositionMask.All;
            if (preferGame8Ns && validCount == 2)
            {
                var p0 = ResolveNorthSouthMask(carrierPartyPos[0]);
                var p1 = ResolveNorthSouthMask(carrierPartyPos[1]);
                if (p0 != PartyPositionMask.None && p1 != PartyPositionMask.None && p0 != p1)
                {
                    useNorthSouth = true;
                    g0Mask = p0;
                    g1Mask = p1;
                }
            }

            var slots = default(SlotCandidateBuffer8);
            var slotAllowed = PartyBitMask.All8;
            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                ? world.Player.PartyPosition.ToMask()
                : PartyPositionMask.None;
            var myCarrierIdx = -1;
            var hasGrouping = false;
            var earliestEnd = float.PositiveInfinity;

            for (var c = 0; c < validCount; c++)
            {
                if (carrierEnd[c] < earliestEnd)
                    earliestEnd = carrierEnd[c];
                if ((uint)carrierSlots[c] < 8u && carrierSlots[c] != selfSlot)
                    slotAllowed = slotAllowed.Without(carrierSlots[c]);

                PartyPositionMask groupMask;
                bool resolved;
                if (useNorthSouth)
                {
                    groupMask = c == 0 ? g0Mask : g1Mask;
                    resolved = true;
                }
                else
                {
                    resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                        PartyGroupingMode.LightParty, carrierPartyPos[..validCount], c, out groupMask);
                }

                if (resolved)
                {
                    hasGrouping = true;
                    if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                        myCarrierIdx = c;
                }

                slots[c] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)c,
                    AnchorXZ = carrierPos[c],
                    CoreRadiusYalms = MathF.Max(1f, StackRadiusYalms * 0.8f),
                    AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                    IsVitalSlot = true,
                    MinSoakers = 3,
                    MaxSoakers = 3
                };
            }

            if (myCarrierIdx < 0)
                myCarrierIdx = ResolveFallbackCarrierIdx(carrierPartyPos[..validCount], carrierPos[..validCount], world.Player.PartyPosition, world.Player.PosXZ);

            if (myCarrierIdx >= 0)
            {
                for (var c = 0; c < validCount; c++)
                {
                    if (c == myCarrierIdx)
                        continue;
                    if (!hasGrouping && (uint)selfSlot < 8u)
                        slots[c] = slots[c] with { ForbiddenPartyMask = slots[c].ForbiddenPartyMask.With(selfSlot) };
                    var hazStart = MathF.Max(world.NowSec, carrierEnd[c] - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        carrierPos[c], StackRadiusYalms, hazStart, carrierEnd[c],
                        HazardCertainty.DeterministicStatic, carrierIds[c], carrierActions[c] ^ (uint)(c + 1),
                        dangerWeight: 2.5f, actionId: carrierActions[c]));
                }
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = primaryActionId,
                StageIndex = 0,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = (byte)validCount,
                Slots = slots,
                ResolveAtSec = earliestEnd,
                AllowedPartyMask = slotAllowed
            });
        }

        private void UpsertStack(ulong casterId, ulong targetId, uint actionId, float startSec, float endSec, bool fromIcon)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_stacks[i].TargetId == targetId && (_stacks[i].ActionId == actionId || _stacks[i].FromIcon))
                {
                    _stacks[i].CasterId = casterId != 0UL ? casterId : _stacks[i].CasterId;
                    _stacks[i].TargetId = targetId;
                    _stacks[i].ActionId = actionId;
                    _stacks[i].StartSec = startSec;
                    _stacks[i].EndSec = endSec;
                    _stacks[i].FromIcon = fromIcon;
                    return;
                }
            }
            if (_count < MaxStacks)
            {
                _stacks[_count++] = new StackEntry
                {
                    CasterId = casterId,
                    TargetId = targetId,
                    ActionId = actionId,
                    StartSec = startSec,
                    EndSec = endSec,
                    FromIcon = fromIcon
                };
            }
        }

        private static int ResolveFallbackCarrierIdx(
            ReadOnlySpan<PartyPosition> carrierPartyPos,
            ReadOnlySpan<Vector2> carrierPos,
            PartyPosition selfPos,
            Vector2 selfPosXZ)
        {
            var count = carrierPartyPos.Length;
            if (count <= 0)
                return -1;
            var selfBit = selfPos != PartyPosition.None ? selfPos.ToMask() : PartyPositionMask.None;
            if (selfBit != PartyPositionMask.None)
            {
                for (var i = 0; i < count; i++)
                {
                    if (PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.RoleSplit, carrierPartyPos, i, out var roleMask)
                        && (roleMask & selfBit) != PartyPositionMask.None)
                        return i;
                }
                for (var i = 0; i < count; i++)
                {
                    if (PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.PartnerPairs, carrierPartyPos, i, out var pairMask)
                        && (pairMask & selfBit) != PartyPositionMask.None)
                        return i;
                }
            }

            var bestIdx = 0;
            var bestDistSq = float.PositiveInfinity;
            for (var i = 0; i < count; i++)
            {
                var dSq = Vector2.DistanceSquared(selfPosXZ, carrierPos[i]);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private static PartyPositionMask ResolveNorthSouthMask(PartyPosition pos)
        {
            if (pos == PartyPosition.None)
                return PartyPositionMask.None;
            var bit = pos.ToMask();
            if ((NorthGroupMask & bit) != PartyPositionMask.None)
                return NorthGroupMask;
            if ((SouthGroupMask & bit) != PartyPositionMask.None)
                return SouthGroupMask;
            return PartyPositionMask.None;
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0) Array.Copy(_stacks, index + 1, _stacks, index, rem);
            _stacks[--_count] = default;
        }
    }

    /// <summary>
    /// Tracks all 4 concentric rings (43911..43914) independently per (casterId, actionId, center)
    /// across up to 3 concurrent Rush centers, staging imminent vs future hazards without stalling
    /// when distinct helper actors cast Rings 2-4.
    /// </summary>
    private sealed class WyvernsRadianceConcentricRingsComponent : EncounterComponent
    {
        private const int MaxRings = 16;

        private struct RingEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 CenterXZ;
            public float InnerRadius;
            public float OuterRadius;
            public float EndSec;
        }

        private readonly RingEntry[] _rings = new RingEntry[MaxRings];
        private int _ringCount;

        public WyvernsRadianceConcentricRingsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_rings, 0, _ringCount);
            _ringCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWyvernsRadianceConcentric1);
            sink.RegisterOwnedActionId(AidWyvernsRadianceConcentric2);
            sink.RegisterOwnedActionId(AidWyvernsRadianceConcentric3);
            sink.RegisterOwnedActionId(AidWyvernsRadianceConcentric4);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!TryGetRingRadii(cast.ActionId, out var inner, out var outer, out var defaultDur))
                return;

            var center = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec
                ? MathF.Max(cast.EndSec, nowSec + defaultDur - 0.15f)
                : nowSec + defaultDur;
            UpsertRing(caster.EntityId, cast.ActionId, center, inner, outer, endSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidWyvernsRadianceConcentric1 or AidWyvernsRadianceConcentric2
                or AidWyvernsRadianceConcentric3 or AidWyvernsRadianceConcentric4)
            {
                var center = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                RemoveRing(caster.EntityId, cast.ActionId, center);
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidWyvernsRadianceConcentric1 or AidWyvernsRadianceConcentric2
                or AidWyvernsRadianceConcentric3 or AidWyvernsRadianceConcentric4)
            {
                var center = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                RemoveRing(caster.EntityId, cast.ActionId, center);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _ringCount - 1; i >= 0; i--)
            {
                if (now > _rings[i].EndSec + 1.5f)
                    RemoveRingAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_ringCount == 0)
                return;

            var now = world.NowSec;
            var earliestRingEnd = MathF.Max(_rings[0].EndSec, now + 0.25f);
            for (var i = 0; i < _ringCount; i++)
            {
                ref readonly var r = ref _rings[i];
                var endSec = MathF.Max(r.EndSec, now + 0.25f);
                var startSec = MathF.Max(now, endSec - 0.45f);
                var id = r.ActionId ^ unchecked((uint)r.CasterId * 2654435761u) ^ (uint)(i + 1);
                var isImminent = (endSec <= earliestRingEnd + 0.65f) || (endSec <= now + 2.5f);

                var spec = r.InnerRadius > 0.1f
                    ? HazardSpec.Donut(r.CenterXZ, r.InnerRadius, r.OuterRadius, startSec, endSec, id: id, dangerWeight: 3.5f, actionId: r.ActionId)
                    : HazardSpec.Circle(r.CenterXZ, r.OuterRadius, startSec, endSec, id: id, dangerWeight: 3.5f, actionId: r.ActionId);

                if (isImminent)
                    sink.SubmitHazard(in spec);
                else if (endSec <= earliestRingEnd + 4.5f)
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private static bool TryGetRingRadii(uint actionId, out float inner, out float outer, out float defaultDur)
        {
            switch (actionId)
            {
                case AidWyvernsRadianceConcentric1:
                    inner = 0f; outer = 8f; defaultDur = 7.5f; return true;
                case AidWyvernsRadianceConcentric2:
                    inner = 8f; outer = 14f; defaultDur = 9.5f; return true;
                case AidWyvernsRadianceConcentric3:
                    inner = 14f; outer = 20f; defaultDur = 11.5f; return true;
                case AidWyvernsRadianceConcentric4:
                    inner = 20f; outer = 26f; defaultDur = 13.5f; return true;
                default:
                    inner = 0f; outer = 0f; defaultDur = 0f; return false;
            }
        }

        private void UpsertRing(ulong casterId, uint actionId, Vector2 center, float inner, float outer, float endSec)
        {
            for (var i = 0; i < _ringCount; i++)
            {
                if (_rings[i].ActionId != actionId)
                    continue;
                if ((casterId != 0UL && _rings[i].CasterId == casterId)
                    || (casterId == 0UL && Vector2.DistanceSquared(_rings[i].CenterXZ, center) <= 2.25f))
                {
                    _rings[i].CenterXZ = center;
                    _rings[i].EndSec = endSec;
                    SortRings();
                    return;
                }
            }
            if (_ringCount >= MaxRings)
                return;
            _rings[_ringCount++] = new RingEntry
            {
                CasterId = casterId,
                ActionId = actionId,
                CenterXZ = center,
                InnerRadius = inner,
                OuterRadius = outer,
                EndSec = endSec
            };
            SortRings();
        }

        private void SortRings()
        {
            for (var i = 1; i < _ringCount; i++)
            {
                var key = _rings[i];
                var j = i - 1;
                while (j >= 0 && _rings[j].EndSec > key.EndSec)
                {
                    _rings[j + 1] = _rings[j];
                    j--;
                }
                _rings[j + 1] = key;
            }
        }

        private void RemoveRing(ulong casterId, uint actionId, Vector2 centerXZ)
        {
            for (var i = _ringCount - 1; i >= 0; i--)
            {
                if (_rings[i].ActionId != actionId)
                    continue;
                if (casterId != 0UL && _rings[i].CasterId == casterId)
                {
                    RemoveRingAt(i);
                    return;
                }
            }
            for (var i = _ringCount - 1; i >= 0; i--)
            {
                if (_rings[i].ActionId == actionId && Vector2.DistanceSquared(_rings[i].CenterXZ, centerXZ) <= 2.25f)
                {
                    RemoveRingAt(i);
                    return;
                }
            }
        }

        private void RemoveRingAt(int index)
        {
            var rem = _ringCount - index - 1;
            if (rem > 0) Array.Copy(_rings, index + 1, _rings, index, rem);
            _rings[--_ringCount] = default;
        }
    }

    /// <summary>
    /// Tracks all 16 ChainbladeBlow rects (40x2) and the 2-step WyvernsRadianceCleave rects (80x14).
    /// </summary>
    private sealed class ChainbladeBlowAndCleaveComponent : EncounterComponent
    {
        private const int MaxBlows = 16;

        private struct RectEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly RectEntry[] _blows = new RectEntry[MaxBlows];
        private int _blowCount;

        private readonly RectEntry[] _cleaves = new RectEntry[2];
        private int _cleaveCount;

        public ChainbladeBlowAndCleaveComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_blows, 0, _blowCount);
            _blowCount = 0;
            Array.Clear(_cleaves, 0, _cleaveCount);
            _cleaveCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChainbladeBlowFirst1);
            sink.RegisterOwnedActionId(AidChainbladeBlowFirst2);
            sink.RegisterOwnedActionId(AidChainbladeBlowFirst3);
            sink.RegisterOwnedActionId(AidChainbladeBlowFirst4);
            sink.RegisterOwnedActionId(AidChainbladeBlowFirst5);
            sink.RegisterOwnedActionId(AidChainbladeBlowFirst6);
            sink.RegisterOwnedActionId(AidChainbladeBlowFirst7);
            sink.RegisterOwnedActionId(AidChainbladeBlowFirst8);
            sink.RegisterOwnedActionId(AidChainbladeBlowRest1);
            sink.RegisterOwnedActionId(AidChainbladeBlowRest2);
            sink.RegisterOwnedActionId(AidChainbladeBlowRest3);
            sink.RegisterOwnedActionId(AidChainbladeBlowRest4);
            sink.RegisterOwnedActionId(AidChainbladeBlowRest5);
            sink.RegisterOwnedActionId(AidChainbladeBlowRest6);
            sink.RegisterOwnedActionId(AidChainbladeBlowRest7);
            sink.RegisterOwnedActionId(AidChainbladeBlowRest8);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCleaveFirstL1);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCleaveFirstR2);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCleaveFirstR1);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCleaveFirstL2);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCleaveSecondR1);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCleaveSecondL2);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCleaveSecondL1);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCleaveSecondR2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (IsChainbladeBlow(id))
            {
                if (_blowCount < MaxBlows)
                {
                    _blows[_blowCount++] = new RectEntry
                    {
                        CasterId = caster.EntityId,
                        ActionId = id,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                    };
                }
                return;
            }

            if (id is AidWyvernsRadianceCleaveFirstR1 or AidWyvernsRadianceCleaveFirstR2
                or AidWyvernsRadianceCleaveFirstL1 or AidWyvernsRadianceCleaveFirstL2)
            {
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var rot = cast.RotationRad;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f;
                var dir = 30f * MechanicsMath.DirectionFromFacing(rot);
                var isRight = id is AidWyvernsRadianceCleaveFirstR1 or AidWyvernsRadianceCleaveFirstR2;
                var offset = isRight ? OrthoL(dir) : OrthoR(dir);

                _cleaveCount = 0;
                _cleaves[_cleaveCount++] = new RectEntry
                {
                    CasterId = caster.EntityId,
                    ActionId = id,
                    OriginXZ = loc,
                    FacingRad = rot,
                    EndSec = endSec
                };
                _cleaves[_cleaveCount++] = new RectEntry
                {
                    CasterId = 0UL,
                    ActionId = id,
                    OriginXZ = loc + offset,
                    FacingRad = rot,
                    EndSec = endSec + 4.1f
                };
            }
            else if (id is AidWyvernsRadianceCleaveSecondR1 or AidWyvernsRadianceCleaveSecondR2
                or AidWyvernsRadianceCleaveSecondL1 or AidWyvernsRadianceCleaveSecondL2)
            {
                if (_cleaveCount > 0)
                {
                    _cleaves[0].OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _cleaves[0].FacingRad = cast.RotationRad;
                    _cleaves[0].CasterId = caster.EntityId;
                    _cleaves[0].ActionId = id;
                    _cleaves[0].EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.2f;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (IsChainbladeBlow(id))
            {
                for (var i = _blowCount - 1; i >= 0; i--)
                {
                    if (_blows[i].CasterId == caster.EntityId && _blows[i].ActionId == id)
                    {
                        var rem = _blowCount - i - 1;
                        if (rem > 0) Array.Copy(_blows, i + 1, _blows, i, rem);
                        _blows[--_blowCount] = default;
                    }
                }
                return;
            }

            if (id is AidWyvernsRadianceCleaveFirstR1 or AidWyvernsRadianceCleaveFirstR2
                or AidWyvernsRadianceCleaveFirstL1 or AidWyvernsRadianceCleaveFirstL2
                or AidWyvernsRadianceCleaveSecondR1 or AidWyvernsRadianceCleaveSecondR2
                or AidWyvernsRadianceCleaveSecondL1 or AidWyvernsRadianceCleaveSecondL2)
            {
                if (_cleaveCount > 0)
                {
                    var prevCount = _cleaveCount;
                    var rem = _cleaveCount - 1;
                    if (rem > 0) Array.Copy(_cleaves, 1, _cleaves, 0, rem);
                    _cleaves[--_cleaveCount] = default;

                    if (prevCount == 2 && _cleaveCount == 1)
                    {
                        var dir = 16f * MechanicsMath.DirectionFromFacing(cast.RotationRad);
                        var isRight = id is AidWyvernsRadianceCleaveFirstR1 or AidWyvernsRadianceCleaveFirstR2;
                        var offset = isRight ? OrthoR(dir) : OrthoL(dir);
                        _cleaves[0].OriginXZ += offset;
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _blowCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _blows[i].EndSec + 0.5f)
                {
                    var rem = _blowCount - i - 1;
                    if (rem > 0) Array.Copy(_blows, i + 1, _blows, i, rem);
                    _blows[--_blowCount] = default;
                }
            }
            for (var i = _cleaveCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _cleaves[i].EndSec + 0.5f)
                {
                    var rem = _cleaveCount - i - 1;
                    if (rem > 0) Array.Copy(_cleaves, i + 1, _cleaves, i, rem);
                    _cleaves[--_cleaveCount] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _blowCount; i++)
            {
                ref readonly var b = ref _blows[i];
                var startSec = MathF.Max(world.NowSec, b.EndSec - 1.25f);
                sink.SubmitHazard(HazardSpec.Rect(
                    b.OriginXZ, b.FacingRad, 40f, 2f, startSec, b.EndSec, id: b.ActionId ^ (uint)(i + 1), actionId: b.ActionId));
            }
            for (var i = 0; i < _cleaveCount; i++)
            {
                ref readonly var c = ref _cleaves[i];
                var startSec = MathF.Max(world.NowSec, c.EndSec - 1.4f);
                var spec = HazardSpec.Rect(
                    c.OriginXZ, c.FacingRad, 80f, 14f, startSec, c.EndSec, id: c.ActionId ^ (uint)(i + 100), dangerWeight: 3f, actionId: c.ActionId);
                if (i == 0)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private static bool IsChainbladeBlow(uint id) =>
            id is AidChainbladeBlowFirst1 or AidChainbladeBlowFirst2 or AidChainbladeBlowFirst3 or AidChainbladeBlowFirst4
            or AidChainbladeBlowFirst5 or AidChainbladeBlowFirst6 or AidChainbladeBlowFirst7 or AidChainbladeBlowFirst8
            or AidChainbladeBlowRest1 or AidChainbladeBlowRest2 or AidChainbladeBlowRest3 or AidChainbladeBlowRest4
            or AidChainbladeBlowRest5 or AidChainbladeBlowRest6 or AidChainbladeBlowRest7 or AidChainbladeBlowRest8;
    }

    /// <summary>
    /// Tracks GuardianSiegeflight, WyvernsSiegeflight, GuardianResonanceRect, and WyvernsRadianceSides rects.
    /// </summary>
    private sealed class GuardianWyvernsSiegeflightComponent : EncounterComponent
    {
        private const int MaxEntries = 6;

        private struct Entry
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public Vector2 AppliedOffset;
            public float FacingRad;
            public float HalfWidth;
            public float EndSec;
            public bool HasOffset;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public GuardianWyvernsSiegeflightComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGuardianSiegeflight1);
            sink.RegisterOwnedActionId(AidGuardianSiegeflight2);
            sink.RegisterOwnedActionId(AidGuardianSiegeflightFollowup1);
            sink.RegisterOwnedActionId(AidGuardianSiegeflightFollowup2);
            sink.RegisterOwnedActionId(AidGuardianResonanceRect1);
            sink.RegisterOwnedActionId(AidGuardianResonanceRect2);
            sink.RegisterOwnedActionId(AidWyvernsSiegeflight1);
            sink.RegisterOwnedActionId(AidWyvernsSiegeflight2);
            sink.RegisterOwnedActionId(AidWyvernsRadianceSides1);
            sink.RegisterOwnedActionId(AidWyvernsRadianceSides2);
            sink.RegisterOwnedActionId(AidWyvernsRadianceSides3);
            sink.RegisterOwnedActionId(AidWyvernsRadianceSides4);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var rot = cast.RotationRad;
            var defaultDur = id is AidGuardianSiegeflightFollowup1 or AidGuardianSiegeflightFollowup2 ? 6.9f : 6f;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + defaultDur;

            switch (id)
            {
                case AidGuardianSiegeflight1:
                case AidGuardianSiegeflight2:
                case AidGuardianSiegeflightFollowup1:
                case AidGuardianSiegeflightFollowup2:
                case AidWyvernsSiegeflight1:
                case AidWyvernsSiegeflight2:
                    AddEntry(caster.EntityId, id, loc, rot, 4f, endSec, Vector2.Zero, false);
                    break;
                case AidGuardianResonanceRect1:
                case AidGuardianResonanceRect2:
                    AddEntry(caster.EntityId, id, loc, rot, 8f, endSec, Vector2.Zero, false);
                    break;
                case AidWyvernsRadianceSides1:
                case AidWyvernsRadianceSides2:
                case AidWyvernsRadianceSides3:
                case AidWyvernsRadianceSides4:
                    var dir = -4f * MechanicsMath.DirectionFromFacing(rot);
                    var offset = id is AidWyvernsRadianceSides1 or AidWyvernsRadianceSides4 ? OrthoL(dir) : OrthoR(dir);
                    AddEntry(caster.EntityId, id, loc + offset, rot, 9f, endSec, offset, true);
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is not (AidGuardianSiegeflight1 or AidGuardianSiegeflight2
                or AidGuardianSiegeflightFollowup1 or AidGuardianSiegeflightFollowup2
                or AidWyvernsSiegeflight1 or AidWyvernsSiegeflight2
                or AidGuardianResonanceRect1 or AidGuardianResonanceRect2
                or AidWyvernsRadianceSides1 or AidWyvernsRadianceSides2 or AidWyvernsRadianceSides3 or AidWyvernsRadianceSides4))
                return;

            if (_count > 0)
            {
                var prevCount = _count;
                var removeIdx = -1;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ActionId == id && (caster.EntityId == 0UL || _entries[i].CasterId == caster.EntityId))
                    {
                        removeIdx = i;
                        break;
                    }
                }
                if (removeIdx < 0)
                    removeIdx = 0;
                var rem = _count - removeIdx - 1;
                if (rem > 0) Array.Copy(_entries, removeIdx + 1, _entries, removeIdx, rem);
                _entries[--_count] = default;

                if (prevCount == 3)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_entries[i].HasOffset)
                        {
                            _entries[i].OriginXZ -= _entries[i].AppliedOffset;
                            _entries[i].AppliedOffset = Vector2.Zero;
                            _entries[i].HasOffset = false;
                        }
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                {
                    var rem = _count - i - 1;
                    if (rem > 0) Array.Copy(_entries, i + 1, _entries, i, rem);
                    _entries[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var startSec = MathF.Max(world.NowSec, e.EndSec - 0.5f);
                var spec = HazardSpec.Rect(
                    e.OriginXZ, e.FacingRad, 40f, e.HalfWidth, startSec, e.EndSec,
                    id: e.ActionId ^ (uint)(i + 1), dangerWeight: 3f, actionId: e.ActionId);
                if (i == 0 || e.EndSec <= _entries[0].EndSec + 0.25f)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private void AddEntry(ulong casterId, uint id, Vector2 origin, float facing, float halfWidth, float endSec, Vector2 offset, bool hasOffset)
        {
            if (_count >= MaxEntries)
                return;
            _entries[_count++] = new Entry
            {
                CasterId = casterId,
                ActionId = id,
                OriginXZ = origin,
                AppliedOffset = offset,
                FacingRad = facing,
                HalfWidth = halfWidth,
                EndSec = endSec,
                HasOffset = hasOffset
            };
            for (var i = 1; i < _count; i++)
            {
                var key = _entries[i];
                var j = i - 1;
                while (j >= 0 && _entries[j].EndSec > key.EndSec)
                {
                    _entries[j + 1] = _entries[j];
                    j--;
                }
                _entries[j + 1] = key;
            }
        }
    }

    /// <summary>
    /// Tracks WyvernsRadianceExaflare1 moving rect lines (43940 / 43941, 8x20 half-width, 5 steps, 2.6s interval).
    /// </summary>
    private sealed class WyvernsRadianceExaflare1Component : EncounterComponent
    {
        private const int MaxLines = 8;

        private struct ExaLine
        {
            public uint Id;
            public Vector2 NextPosXZ;
            public Vector2 AdvanceDirXZ;
            public float FacingRad;
            public float NextHitSec;
            public int Remaining;
        }

        private readonly ExaLine[] _lines = new ExaLine[MaxLines];
        private int _count;
        private uint _seq = 1u;

        public WyvernsRadianceExaflare1Component(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _count);
            _count = 0;
            _seq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWyvernsRadianceExaflareFirst);
            sink.RegisterOwnedActionId(AidWyvernsRadianceExaflareRest);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidWyvernsRadianceExaflareFirst || _count >= MaxLines)
                return;
            var roundedDeg = MathF.Round(caster.FacingRad * RadToDeg);
            var advanceDir = MechanicsMath.DirectionFromFacing(roundedDeg * DegToRad);
            _lines[_count++] = new ExaLine
            {
                Id = AidWyvernsRadianceExaflareFirst ^ (_seq++ * 2654435761u),
                NextPosXZ = caster.PosXZ,
                AdvanceDirXZ = advanceDir,
                FacingRad = cast.RotationRad,
                NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f,
                Remaining = 5
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidWyvernsRadianceExaflareFirst or AidWyvernsRadianceExaflareRest))
                return;
            var pos = caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) <= 1.5f)
                {
                    _lines[i].Remaining--;
                    if (_lines[i].Remaining <= 0)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0) Array.Copy(_lines, i + 1, _lines, i, rem);
                        _lines[--_count] = default;
                    }
                    else
                    {
                        _lines[i].NextPosXZ = pos + (_lines[i].AdvanceDirXZ * 8f);
                        _lines[i].NextHitSec = nowSec + 2.6f;
                    }
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].NextHitSec + 5.2f)
                {
                    var rem = _count - i - 1;
                    if (rem > 0) Array.Copy(_lines, i + 1, _lines, i, rem);
                    _lines[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lines[i];
                var startSec = MathF.Max(world.NowSec, l.NextHitSec - 0.5f);
                sink.SubmitHazard(HazardSpec.Rect(
                    l.NextPosXZ, l.FacingRad, 8f, 20f, startSec, l.NextHitSec, id: l.Id, actionId: AidWyvernsRadianceExaflareFirst) with { IsTrailingWave = true });
                var steps = Math.Min(2, l.Remaining - 1);
                for (var s = 1; s <= steps; s++)
                {
                    var hitAt = l.NextHitSec + (s * 2.6f);
                    sink.SubmitFutureHazard(HazardSpec.Rect(
                        l.NextPosXZ + (l.AdvanceDirXZ * (8f * s)), l.FacingRad, 8f, 20f,
                        MathF.Max(world.NowSec, hitAt - 0.5f), hitAt, id: unchecked(l.Id + (uint)s), actionId: AidWyvernsRadianceExaflareRest));
                }
            }
        }
    }

    /// <summary>
    /// Tracks WyvernsRadianceExaflare2 deterministic 58-rect sweep (43944 / 43945 / 43946).
    /// Zero hot-path allocation using static readonly pattern tables.
    /// </summary>
    private sealed class WyvernsRadianceExaflare2Component : EncounterComponent
    {
        private readonly struct Step
        {
            public readonly Vector2 PosXZ;
            public readonly float FacingRad;
            public Step(float x, float z, float rad)
            {
                PosXZ = new Vector2(x, z);
                FacingRad = rad;
            }
        }

        private const float A45 = 44.998f * DegToRad;
        private const float Am45 = -45.003f * DegToRad;
        private const float Am180 = -179.984f * DegToRad;
        private const float Am90 = -89.982f * DegToRad;

        private static readonly float[] StepDelays =
        [
            0f, 0f,
            2.6f, 2.6f, 2.6f, 2.6f,
            5.2f, 5.2f, 5.2f, 5.2f,
            7.8f, 7.8f, 7.8f, 7.8f,
            10.4f, 10.4f, 10.4f, 10.4f,
            13f, 13f, 13f, 13f,
            15.1f, 15.1f, 15.1f, 15.1f,
            17.7f, 17.7f, 17.7f, 17.7f,
            20.3f, 20.3f, 20.3f, 20.3f,
            22.9f, 22.9f, 22.9f, 22.9f,
            25.5f, 25.5f, 25.5f, 25.5f,
            28.1f, 28.1f, 28.1f, 28.1f,
            30.7f, 30.7f, 30.7f, 30.7f,
            33.3f, 33.3f, 33.3f, 33.3f,
            35.9f, 35.9f, 35.9f, 35.9f
        ];

        private static readonly Step[] PatternIntercardinal =
        [
            new(85.832f, 85.832f, A45),
            new(114.122f, 85.832f, Am45),

            new(109.88f, 81.59f, Am45),
            new(90.074f, 81.59f, A45),
            new(81.590f, 90.074f, A45),
            new(118.364f, 90.074f, Am45),
            new(121.202f, 92.912f, Am45),
            new(107.042f, 78.782f, Am45),
            new(78.782f, 92.912f, A45),
            new(92.912f, 78.782f, A45),
            new(95.75f, 75.944f, A45),
            new(124.041f, 95.750f, Am45),
            new(104.234f, 75.944f, Am45),
            new(75.944f, 95.75f, A45),
            new(126.848f, 98.558f, Am45),
            new(101.396f, 73.106f, Am45),
            new(98.558f, 73.106f, A45),
            new(73.106f, 98.558f, A45),

            new(126.848f, 98.558f, Am45),
            new(101.396f, 73.106f, Am45),
            new(98.558f, 73.106f, A45),
            new(73.106f, 98.558f, A45),

            new(104.234f, 75.944f, Am45),
            new(124.041f, 95.75f, Am45),
            new(95.75f, 75.944f, A45),
            new(75.944f, 95.75f, A45),
            new(78.782f, 92.912f, A45),
            new(107.042f, 78.782f, Am45),
            new(121.202f, 92.912f, Am45),
            new(92.912f, 78.782f, A45),
            new(109.88f, 81.59f, Am45),
            new(81.59f, 90.074f, A45),
            new(118.364f, 90.074f, Am45),
            new(90.074f, 81.590f, A45),
            new(112.718f, 84.428f, Am45),
            new(115.526f, 87.266f, Am45),
            new(87.266f, 84.428f, A45),
            new(84.428f, 87.266f, A45),
            new(84.428f, 87.266f, A45),
            new(115.526f, 87.266f, Am45),
            new(112.718f, 84.428f, Am45),
            new(87.266f, 84.428f, A45),
            new(109.88f, 81.59f, Am45),
            new(118.364f, 90.074f, Am45),
            new(90.074f, 81.59f, A45),
            new(81.59f, 90.074f, A45),
            new(121.202f, 92.912f, Am45),
            new(78.782f, 92.912f, A45),
            new(107.042f, 78.782f, Am45),
            new(92.912f, 78.782f, A45),
            new(104.234f, 75.944f, Am45),
            new(124.041f, 95.750f, Am45),
            new(95.750f, 75.944f, A45),
            new(75.944f, 95.750f, A45),
            new(73.106f, 98.558f, A45),
            new(126.848f, 98.558f, Am45),
            new(101.396f, 73.106f, Am45),
            new(98.558f, 73.106f, A45)
        ];

        private static readonly Step[] PatternCardinal =
        [
            new(99.992f, 119.982f, Am180),
            new(119.982f, 99.992f, Am90),

            new(106.004f, 119.982f, Am180),
            new(93.980f, 119.982f, Am180),
            new(119.982f, 105.974f, Am90),
            new(119.982f, 93.98f, Am90),
            new(89.982f, 119.982f, Am180),
            new(110.002f, 119.982f, Am180),
            new(119.982f, 109.972f, Am90),
            new(119.982f, 89.982f, Am90),
            new(85.985f, 119.982f, Am180),
            new(119.982f, 85.985f, Am90),
            new(114f, 119.982f, Am180),
            new(119.982f, 113.97f, Am90),
            new(119.982f, 81.987f, Am90),
            new(81.987f, 119.982f, Am180),
            new(117.998f, 119.982f, Am180),
            new(119.982f, 117.968f, Am90),

            new(81.987f, 119.982f, Am180),
            new(117.998f, 119.982f, Am180),
            new(119.982f, 117.968f, Am90),
            new(119.982f, 81.987f, Am90),

            new(85.985f, 119.982f, Am180),
            new(114f, 119.982f, Am180),
            new(119.982f, 85.985f, Am90),
            new(119.982f, 113.970f, Am90),
            new(110.002f, 119.982f, Am180),
            new(119.982f, 89.982f, Am90),
            new(89.982f, 119.982f, Am180),
            new(119.982f, 109.972f, Am90),
            new(106.004f, 119.982f, Am180),
            new(119.982f, 105.974f, Am90),
            new(93.98f, 119.982f, Am180),
            new(119.982f, 93.980f, Am90),
            new(102.007f, 119.982f, Am180),
            new(97.978f, 119.982f, Am180),
            new(119.982f, 97.978f, Am90),
            new(119.982f, 101.976f, Am90),
            new(119.982f, 101.976f, Am90),
            new(102.007f, 119.982f, Am180),
            new(97.978f, 119.982f, Am180),
            new(119.982f, 97.978f, Am90),
            new(93.980f, 119.982f, Am180),
            new(119.982f, 93.980f, Am90),
            new(106.004f, 119.982f, Am180),
            new(119.982f, 105.974f, Am90),
            new(89.982f, 119.982f, Am180),
            new(119.982f, 109.972f, Am90),
            new(119.982f, 89.982f, Am90),
            new(110.002f, 119.982f, Am180),
            new(85.985f, 119.982f, Am180),
            new(114f, 119.982f, Am180),
            new(119.982f, 113.97f, Am90),
            new(119.982f, 85.985f, Am90),
            new(81.987f, 119.982f, Am180),
            new(119.982f, 117.968f, Am90),
            new(117.998f, 119.982f, Am180),
            new(119.982f, 81.987f, Am90)
        ];

        private Step[]? _pattern;
        private float _baseEndSec;
        private int _numCasts;

        public WyvernsRadianceExaflare2Component(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _pattern = null;
            _baseEndSec = 0f;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWyvernsRadianceRect1);
            sink.RegisterOwnedActionId(AidWyvernsRadianceRect2);
            sink.RegisterOwnedActionId(AidWyvernsRadianceRect3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidWyvernsRadianceRect1 || _pattern != null)
                return;
            var deg = cast.RotationRad * RadToDeg;
            if (deg >= 42f && deg <= 47f)
            {
                _pattern = PatternIntercardinal;
                _baseEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f;
                _numCasts = 0;
            }
            else if (deg >= -92f && deg <= -87f)
            {
                _pattern = PatternCardinal;
                _baseEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f;
                _numCasts = 0;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_pattern == null)
                return;
            if (cast.ActionId is AidWyvernsRadianceRect1 or AidWyvernsRadianceRect2 or AidWyvernsRadianceRect3)
            {
                AdvanceToTime(nowSec + 0.05f);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_pattern == null)
                return;
            if (cast.ActionId == AidWyvernsRadianceRect1 && _numCasts < 2)
            {
                _baseEndSec = nowSec;
                _numCasts = 2;
            }
            else if (cast.ActionId == AidWyvernsRadianceRect2)
            {
                // Resync base timeline to wave cast without double-advancing on duplicate packets or missing begincasts.
                var expectedIdx = _numCasts;
                if (expectedIdx < _pattern.Length)
                {
                    var expectedHit = _baseEndSec + StepDelays[expectedIdx];
                    if (MathF.Abs(nowSec - expectedHit) < 0.6f)
                        _baseEndSec += (nowSec - expectedHit) * 0.5f;
                }
                AdvanceToTime(nowSec + 0.05f);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pattern == null)
                return;
            AdvanceToTime(world.NowSec);
            if (_pattern != null && world.NowSec > _baseEndSec + 40f)
                _pattern = null;
        }

        private void AdvanceToTime(float nowSec)
        {
            var pat = _pattern;
            if (pat == null)
                return;
            while (_numCasts < pat.Length && nowSec > _baseEndSec + StepDelays[_numCasts] + 0.12f)
                _numCasts++;
            if (_numCasts >= pat.Length)
                _pattern = null;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var pat = _pattern;
            if (pat == null || _numCasts >= pat.Length)
                return;

            var maxWindow = _numCasts == 0 ? 6 : 8;
            var count = Math.Min(maxWindow, pat.Length - _numCasts);
            var endIdx = _numCasts + count;
            var firstTime = _baseEndSec + StepDelays[_numCasts];

            for (var i = _numCasts; i < endIdx; i++)
            {
                var hitAt = _baseEndSec + StepDelays[i];
                var halfW = i < 2 ? 4f : 2f;
                var isCurrentWave = hitAt <= firstTime + 0.15f;
                var startSec = MathF.Max(world.NowSec, hitAt - (isCurrentWave ? 1.8f : 0.6f));
                var spec = HazardSpec.Rect(
                    pat[i].PosXZ, pat[i].FacingRad, 40f, halfW, startSec, hitAt,
                    id: AidWyvernsRadianceRect2 ^ (uint)(i + 1), dangerWeight: isCurrentWave ? 3.5f : 2f, actionId: AidWyvernsRadianceRect2);

                if (isCurrentWave)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }
    }

    /// <summary>
    /// Tracks WyvernsRadianceRush charge telegraph rects (43908 / 43909 / 43910).
    /// </summary>
    private sealed class WyvernsRadianceRushComponent : EncounterComponent
    {
        private const int MaxCharges = 6;

        private struct ChargeEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float EndSec;
        }

        private readonly ChargeEntry[] _charges = new ChargeEntry[MaxCharges];
        private int _count;
        private int _numCharges;

        public WyvernsRadianceRushComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_charges, 0, _count);
            _count = 0;
            _numCharges = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWyvernsRadianceChargeTelegraph);
            sink.RegisterOwnedActionId(AidRushFirst);
            sink.RegisterOwnedActionId(AidRushRest);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidWyvernsRadianceChargeTelegraph || _count >= MaxCharges)
                return;
            var target = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var delta = target - caster.PosXZ;
            var len = delta.Length();
            if (len < 0.5f)
                return;
            var facing = MechanicsMath.FacingFromDirection(delta);
            var first = _numCharges == 0;
            var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f) + (first ? 6f : 2.6f);
            _charges[_count++] = new ChargeEntry
            {
                OriginXZ = caster.PosXZ,
                FacingRad = facing,
                Length = len,
                EndSec = endSec
            };
            _numCharges++;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidRushFirst or AidRushRest)
            {
                if (_count > 0)
                {
                    var rem = _count - 1;
                    if (rem > 0) Array.Copy(_charges, 1, _charges, 0, rem);
                    _charges[--_count] = default;
                    if (_count == 0)
                        _numCharges = 0;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _charges[i].EndSec + 1.5f)
                {
                    var rem = _count - i - 1;
                    if (rem > 0) Array.Copy(_charges, i + 1, _charges, i, rem);
                    _charges[--_count] = default;
                }
            }
            if (_count == 0)
                _numCharges = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _charges[i];
                var startSec = MathF.Max(world.NowSec, c.EndSec - 0.5f);
                var spec = HazardSpec.Rect(
                    c.OriginXZ, c.FacingRad, c.Length, 6f, startSec, c.EndSec,
                    id: AidRushFirst ^ (uint)(i + 1), dangerWeight: 3f, actionId: i == 0 ? AidRushFirst : AidRushRest);
                if (i == 0)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }
    }

    /// <summary>
    /// Tracks GuardianResonanceTowers (43921 tank tower r=4, 43920 party tower r=2, 43922 fail)
    /// and GuardianResonanceAOE (43923 yellow baited puddles, r=6, 3 waves).
    /// Blocks soaking from tower spawn until all 3 yellow puddle waves lock, emits all active
    /// 43923 puddles, and keeps non-overlapping bait clearances around towers during baiting.
    /// </summary>
    private sealed class GuardianResonanceTowersComponent : EncounterComponent
    {
        private const int MaxTowers = 8;
        private const int MaxPuddles = 24;
        private const float PuddleRadiusYalms = 6f;
        private const float PuddleDurationSec = 2.7f;
        private const float FirstBaitLeadSec = 3.0f;
        private const float NextBaitCadenceSec = 2.5f;
        private const float WaveMergeGapSec = 1.2f;
        private const float Wave3SettleGraceSec = 0.12f;
        private const float BaitFallbackRemainingSec = 2.3f;
        private const float TankTowerBlockRadiusYalms = 5.0f;
        private const float PartyTowerBlockRadiusYalms = 4.5f;

        private struct TowerEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 PosXZ;
            public float Radius;
            public float EndSec;
            public bool IsTankTower;
        }

        private struct PuddleEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float EndSec;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
        private int _count;
        private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
        private int _puddleCount;
        private float _phaseStartSec;
        private int _puddleWaveCount;
        private float _lastWaveStartSec = float.NegativeInfinity;
        private int _currentWaveCastCount;
        private bool _aoesEnded;

        public GuardianResonanceTowersComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            _count = 0;
            Array.Clear(_puddles, 0, _puddleCount);
            _puddleCount = 0;
            ResetBaitPhaseState();
        }

        private void ResetBaitPhaseState()
        {
            _phaseStartSec = 0f;
            _puddleWaveCount = 0;
            _lastWaveStartSec = float.NegativeInfinity;
            _currentWaveCastCount = 0;
            _aoesEnded = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGuardianResonanceTower1);
            sink.RegisterOwnedActionId(AidGuardianResonanceTower2);
            sink.RegisterOwnedActionId(AidGreaterResonance);
            sink.RegisterOwnedActionId(AidGuardianResonanceAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidGuardianResonanceTower1 or AidGuardianResonanceTower2)
            {
                if (_count == 0)
                {
                    ResetBaitPhaseState();
                    _phaseStartSec = nowSec;
                }

                var entry = new TowerEntry
                {
                    CasterId = caster.EntityId,
                    ActionId = id,
                    PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Radius = id == AidGuardianResonanceTower1 ? 4f : 2f,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10.7f,
                    IsTankTower = id == AidGuardianResonanceTower1
                };
                UpsertTower(in entry);
            }
            else if (id == AidGuardianResonanceAoe)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + PuddleDurationSec;
                UpsertPuddle(caster.EntityId, pos, endSec);

                if (_puddleWaveCount == 0 || (nowSec - _lastWaveStartSec) > WaveMergeGapSec)
                {
                    _puddleWaveCount++;
                    _lastWaveStartSec = nowSec;
                    _currentWaveCastCount = 1;
                }
                else
                {
                    _currentWaveCastCount++;
                }

                if (!_aoesEnded && _count > 0 && _puddleWaveCount >= 3 && _currentWaveCastCount >= 8)
                {
                    _aoesEnded = true;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidGuardianResonanceTower1 or AidGuardianResonanceTower2)
                RemoveTowerByCaster(caster.EntityId);
            else if (id == AidGuardianResonanceAoe)
                RemovePuddleByCaster(caster.EntityId);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidGuardianResonanceTower1 or AidGuardianResonanceTower2)
                RemoveTowerByCaster(caster.EntityId);
            else if (id == AidGuardianResonanceAoe)
                RemovePuddleByCaster(caster.EntityId);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidGuardianResonanceTower1 or AidGuardianResonanceTower2)
                RemoveTowerByCaster(caster.EntityId);
            else if (id == AidGuardianResonanceAoe)
                RemovePuddleByCaster(caster.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (now > _towers[i].EndSec + 1.2f)
                    RemoveTowerAt(i);
            }
            for (var i = _puddleCount - 1; i >= 0; i--)
            {
                if (now > _puddles[i].EndSec + 1.0f)
                    RemovePuddleAt(i);
            }
            if (_count == 0)
            {
                ResetBaitPhaseState();
            }
            else if (!_aoesEnded && HasBaitPhaseCompleted(now, GetEarliestTowerEndSec(now)))
            {
                _aoesEnded = true;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            for (var i = 0; i < _puddleCount; i++)
            {
                ref readonly var p = ref _puddles[i];
                var endSec = MathF.Max(p.EndSec, now + 0.25f);
                var startSec = MathF.Max(now, endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    p.PosXZ, PuddleRadiusYalms, startSec, endSec,
                    id: AidGuardianResonanceAoe ^ unchecked((uint)p.CasterId * 2654435761u) ^ (uint)(i + 1),
                    dangerWeight: 4.5f, actionId: AidGuardianResonanceAoe));
            }

            if (_count == 0)
                return;

            var tankMask = PartyBitMask.Empty;
            for (var i = 0; i < world.Party.Length; i++)
            {
                var slot = world.Party[i].PartySlot >= 0 ? world.Party[i].PartySlot : i;
                if ((uint)slot < 8u && world.Party[i].Role == JobRole.Tank)
                    tankMask = tankMask.With(slot);
            }
            var nonTankMask = PartyBitMask.All8 & ~tankMask;
            var earliestRaw = GetEarliestTowerEndSec(now);
            var blockAll = !HasBaitPhaseCompleted(now, earliestRaw);
            var nextBaitSec = _puddleWaveCount == 0
                ? _phaseStartSec + FirstBaitLeadSec
                : _lastWaveStartSec + NextBaitCadenceSec;
            var selfSlot = world.PlayerSlot;

            var slots = default(SlotCandidateBuffer8);
            byte slotCount = 0;
            var earliest = float.MaxValue;
            const PartyPositionMask TanksMask = PartyPositionMask.MT | PartyPositionMask.ST;
            const PartyPositionMask NonTanksMask =
                PartyPositionMask.H1 | PartyPositionMask.H2 |
                PartyPositionMask.D1 | PartyPositionMask.D2 |
                PartyPositionMask.D3 | PartyPositionMask.D4;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var t = ref _towers[i];
                var endSec = MathF.Max(t.EndSec, now + 0.25f);
                if (endSec < earliest)
                    earliest = endSec;

                var forbidden = blockAll
                    ? PartyBitMask.All8
                    : (t.IsTankTower ? nonTankMask : tankMask);

                var selfForbidden = selfSlot >= 0 && forbidden.Has(selfSlot);
                if (selfForbidden)
                {
                    var hazRadius = blockAll
                        ? (t.IsTankTower ? TankTowerBlockRadiusYalms : PartyTowerBlockRadiusYalms)
                        : t.Radius;
                    var hazStart = blockAll
                        ? MathF.Min(endSec, MathF.Max(now + 0.15f, nextBaitSec - 0.35f))
                        : MathF.Max(now, endSec - 0.35f);
                    var hazActionId = blockAll ? AidGuardianResonanceAoe : t.ActionId;
                    sink.SubmitHazard(HazardSpec.Circle(
                        t.PosXZ, hazRadius, hazStart, endSec,
                        id: t.ActionId ^ (uint)(i + 1), dangerWeight: 4f, actionId: hazActionId));
                }

                if (slotCount < 8)
                {
                    var prefPos = PartyPosition.None;
                    if (t.IsTankTower)
                    {
                        var tankSplit = Module.ActiveStrategy.GetOption("towers.tank_split", "nw_se");
                        var isMtTower = string.Equals(tankSplit, "west_east", StringComparison.OrdinalIgnoreCase)
                            ? (t.PosXZ.X <= ArenaCenterXZ.X)
                            : ((t.PosXZ.X - ArenaCenterXZ.X) + (t.PosXZ.Y - ArenaCenterXZ.Y) <= 0f);
                        prefPos = isMtTower ? PartyPosition.MT : PartyPosition.ST;
                    }
                    slots[slotCount] = new SlotCandidateSpec
                    {
                        SlotIndex = slotCount,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = t.Radius,
                        PreferredPosition = prefPos,
                        AllowedPositions = t.IsTankTower ? TanksMask : NonTanksMask,
                        ForbiddenPartyMask = forbidden,
                        IsVitalSlot = true
                    };
                    slotCount++;
                }
            }

            if (slotCount > 0 && !blockAll)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidGuardianResonanceTower1,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = slotCount,
                    Slots = slots,
                    ResolveAtSec = earliest,
                    AllowedPartyMask = PartyBitMask.All8,
                    IsSingleSoakerTowerSet = true
                });
            }
        }

        private bool HasBaitPhaseCompleted(float nowSec, float earliestTowerEndSec) =>
            _aoesEnded
            || (_puddleWaveCount >= 3
                && (_currentWaveCastCount >= 8 || (nowSec - _lastWaveStartSec) >= Wave3SettleGraceSec))
            || (earliestTowerEndSec - nowSec) <= BaitFallbackRemainingSec;

        private float GetEarliestTowerEndSec(float fallbackNowSec)
        {
            var earliest = float.MaxValue;
            for (var i = 0; i < _count; i++)
            {
                if (_towers[i].EndSec < earliest)
                    earliest = _towers[i].EndSec;
            }
            return earliest < float.MaxValue ? earliest : fallbackNowSec;
        }

        private void UpsertTower(in TowerEntry entry)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_towers[i].CasterId == entry.CasterId && entry.CasterId != 0UL)
                {
                    _towers[i] = entry;
                    return;
                }
            }
            if (_count < MaxTowers)
                _towers[_count++] = entry;
        }

        private void UpsertPuddle(ulong casterId, Vector2 posXZ, float endSec)
        {
            if (casterId != 0UL)
            {
                for (var i = 0; i < _puddleCount; i++)
                {
                    if (_puddles[i].CasterId == casterId)
                    {
                        _puddles[i] = new PuddleEntry { CasterId = casterId, PosXZ = posXZ, EndSec = endSec };
                        return;
                    }
                }
            }
            if (_puddleCount < MaxPuddles)
            {
                _puddles[_puddleCount++] = new PuddleEntry
                {
                    CasterId = casterId,
                    PosXZ = posXZ,
                    EndSec = endSec
                };
            }
        }

        private void RemoveTowerByCaster(ulong casterId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_towers[i].CasterId == casterId)
                    RemoveTowerAt(i);
            }
            if (_count == 0)
                ResetBaitPhaseState();
        }

        private void RemovePuddleByCaster(ulong casterId)
        {
            for (var i = _puddleCount - 1; i >= 0; i--)
            {
                if (_puddles[i].CasterId == casterId)
                    RemovePuddleAt(i);
            }
        }

        private void RemoveTowerAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0) Array.Copy(_towers, index + 1, _towers, index, rem);
            _towers[--_count] = default;
        }

        private void RemovePuddleAt(int index)
        {
            var rem = _puddleCount - index - 1;
            if (rem > 0) Array.Copy(_puddles, index + 1, _puddles, index, rem);
            _puddles[--_puddleCount] = default;
        }
    }

    /// <summary>
    /// Tracks WyvernsVengeance exaflare circles (43926 / 43927 / 43952 / 43953)
    /// and WyvernsRadianceCrackedCrystal explosions (44809 / 44810 / 43924 / 43925).
    /// </summary>
    private sealed class WyvernsVengeanceAndCrystalsComponent : EncounterComponent
    {
        private const int MaxLines = 16;
        private const int MaxCrystals = 16;
        private const int MaxDetonatedIds = 32;
        private const float WealLockDelaySec = 10.1f;
        private const float WealSweepTailSec = 6.5f;
        private const float WealVisualCastFallbackSec = 8.0f;
        private const float WealFirstCastFallbackSec = 2.0f;
        private const float VengeanceCastFallbackSec = 5.0f;
        private const float VengeanceWave1WarnLeadSec = 1.1f;
        private const float VengeanceWave1EndTailSec = 2.8f;
        private const float VengeanceWave2WarnLeadSec = 2.2f;
        private const float VengeanceWave2EndTailSec = 2.7f;

        private struct ExaLine
        {
            public uint Id;
            public Vector2 NextPosXZ;
            public Vector2 DirXZ;
            public float NextHitSec;
            public int Remaining;
        }

        private struct CrystalAoe
        {
            public ulong EntityId;
            public uint HazardId;
            public Vector2 PosXZ;
            public float Radius;
            public float WarnStartSec;
            public float EndSec;
            public uint ActionId;
            public bool FromCast;
        }

        private readonly ExaLine[] _lines = new ExaLine[MaxLines];
        private int _lineCount;
        private uint _seq = 1u;

        private readonly CrystalAoe[] _crystals = new CrystalAoe[MaxCrystals];
        private int _crystalCount;
        private uint _crystalSeq = 1u;
        private readonly ulong[] _detonatedCrystalIds = new ulong[MaxDetonatedIds];
        private int _detonatedCrystalCount;
        private int _detonatedCrystalWriteIdx;
        private bool _crystalsAdded;
        private bool _pendingCrystalScan;
        private float _pendingCrystalStartSec;
        private float _pendingCrystalEndSec;

        public WyvernsVengeanceAndCrystalsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _lineCount);
            _lineCount = 0;
            _seq = 1u;
            Array.Clear(_crystals, 0, _crystalCount);
            _crystalCount = 0;
            _crystalSeq = 1u;
            Array.Clear(_detonatedCrystalIds, 0, _detonatedCrystalCount);
            _detonatedCrystalCount = 0;
            _detonatedCrystalWriteIdx = 0;
            _crystalsAdded = false;
            _pendingCrystalScan = false;
            _pendingCrystalStartSec = 0f;
            _pendingCrystalEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWyvernsVengeanceFirst1);
            sink.RegisterOwnedActionId(AidWyvernsVengeanceFirst2);
            sink.RegisterOwnedActionId(AidWyvernsVengeanceRest1);
            sink.RegisterOwnedActionId(AidWyvernsVengeanceRest2);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCrackedCrystalBigVisual);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCrackedCrystalSmallVisual);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCrackedCrystalBig);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCrackedCrystalSmall);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidWyvernsVengeanceFirst1 or AidWyvernsVengeanceFirst2)
            {
                if (_lineCount < MaxLines)
                {
                    var roundedDeg = MathF.Round(cast.RotationRad * RadToDeg);
                    _lines[_lineCount++] = new ExaLine
                    {
                        Id = id ^ (_seq++ * 2654435761u),
                        NextPosXZ = caster.PosXZ,
                        DirXZ = MechanicsMath.DirectionFromFacing(roundedDeg * DegToRad),
                        NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (id == AidWyvernsVengeanceFirst1 ? 5f : 8f),
                        Remaining = id == AidWyvernsVengeanceFirst1 ? 3 : 6
                    };
                }
                if (!_crystalsAdded)
                {
                    var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + VengeanceCastFallbackSec;
                    _pendingCrystalScan = true;
                    _pendingCrystalStartSec = castEnd + (id == AidWyvernsVengeanceFirst1 ? VengeanceWave1WarnLeadSec : VengeanceWave2WarnLeadSec);
                    _pendingCrystalEndSec = castEnd + (id == AidWyvernsVengeanceFirst1 ? VengeanceWave1EndTailSec : VengeanceWave2EndTailSec);
                }
            }
            else if (id == AidWyvernsWealVisual1)
            {
                var visualEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + WealVisualCastFallbackSec;
                ScheduleOrExtendWealCrystals(visualEnd + WealFirstCastFallbackSec, visualEnd + WealFirstCastFallbackSec + WealSweepTailSec);
            }
            else if (id == AidWyvernsWealFirst)
            {
                var firstEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + WealFirstCastFallbackSec;
                var wealHitStart = firstEnd + 0.05f;
                var wealEnd = wealHitStart + WealSweepTailSec;
                ScheduleOrExtendWealCrystals(wealHitStart, wealEnd);
            }
            else if (id is AidWyvernsRadianceCrackedCrystalBigVisual or AidWyvernsRadianceCrackedCrystalSmallVisual)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _crystalCount; i++)
                {
                    if (_crystals[i].EntityId == 0UL && Vector2.DistanceSquared(_crystals[i].PosXZ, pos) <= 2.25f)
                    {
                        _crystals[i].EntityId = caster.EntityId;
                        return;
                    }
                }
            }
            else if (id is AidWyvernsRadianceCrackedCrystalBig or AidWyvernsRadianceCrackedCrystalSmall)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var radius = id == AidWyvernsRadianceCrackedCrystalBig ? 12f : 6f;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 0.97f;
                for (var i = 0; i < _crystalCount; i++)
                {
                    if (Vector2.DistanceSquared(_crystals[i].PosXZ, pos) <= 2.25f)
                    {
                        _crystals[i].PosXZ = pos;
                        _crystals[i].Radius = radius;
                        _crystals[i].ActionId = id;
                        _crystals[i].EndSec = endSec;
                        _crystals[i].WarnStartSec = MathF.Max(nowSec, endSec - 0.5f);
                        _crystals[i].FromCast = true;
                        return;
                    }
                }
                if (_crystalCount < MaxCrystals)
                {
                    _crystals[_crystalCount++] = new CrystalAoe
                    {
                        EntityId = 0UL,
                        HazardId = id ^ (_crystalSeq++ * 2654435761u),
                        PosXZ = pos,
                        Radius = radius,
                        WarnStartSec = MathF.Max(nowSec, endSec - 0.5f),
                        EndSec = endSec,
                        ActionId = id,
                        FromCast = true
                    };
                }
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconWyvernsWeal && !_crystalsAdded)
            {
                // Keep pre-scanned crystals alive until the rotating sweep finishes (not merely until 43937 starts at +8.1s).
                var wealHitStart = nowSec + WealLockDelaySec;
                var wealEnd = wealHitStart + WealSweepTailSec;
                ScheduleOrExtendWealCrystals(wealHitStart, wealEnd);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidWyvernsRadianceCrackedCrystalBig or AidWyvernsRadianceCrackedCrystalSmall)
            {
                RemoveCrystalAtPosition(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, recordDetonated: true);
                return;
            }

            if (id is not (AidWyvernsVengeanceFirst1 or AidWyvernsVengeanceFirst2 or AidWyvernsVengeanceRest1 or AidWyvernsVengeanceRest2))
                return;

            var isFirst = id is AidWyvernsVengeanceFirst1 or AidWyvernsVengeanceFirst2;
            var loc = isFirst ? caster.PosXZ : (cast.HasLocation ? cast.LocationXZ : caster.PosXZ);

            for (var i = 0; i < _lineCount; i++)
            {
                if (Vector2.DistanceSquared(_lines[i].NextPosXZ, loc) <= 1.5f)
                {
                    _lines[i].Remaining--;
                    if (_lines[i].Remaining <= 0)
                    {
                        var rem = _lineCount - i - 1;
                        if (rem > 0) Array.Copy(_lines, i + 1, _lines, i, rem);
                        _lines[--_lineCount] = default;
                    }
                    else
                    {
                        _lines[i].NextPosXZ = loc + (_lines[i].DirXZ * 8f);
                        _lines[i].NextHitSec = nowSec + 1.1f;
                    }
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidWyvernsRadianceCrackedCrystalBig or AidWyvernsRadianceCrackedCrystalSmall)
                RemoveCrystalAtPosition(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, recordDetonated: true);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pendingCrystalScan && !_crystalsAdded)
            {
                _pendingCrystalScan = false;
                for (var i = 0; i < world.Actors.Length && _crystalCount < MaxCrystals; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.IsDead || IsDetonatedCrystal(a.EntityId))
                        continue;
                    if (a.DataId != OidCrackedCrystal1 && a.DataId != OidCrackedCrystal2)
                        continue;
                    if (HasCrystalNear(a.PosXZ))
                        continue;

                    var isBig = a.DataId == OidCrackedCrystal1;
                    var actionId = isBig ? AidWyvernsRadianceCrackedCrystalBig : AidWyvernsRadianceCrackedCrystalSmall;
                    _crystals[_crystalCount++] = new CrystalAoe
                    {
                        EntityId = a.EntityId,
                        HazardId = actionId ^ (_crystalSeq++ * 2654435761u),
                        PosXZ = a.PosXZ,
                        Radius = isBig ? 12f : 6f,
                        WarnStartSec = _pendingCrystalStartSec,
                        EndSec = _pendingCrystalEndSec,
                        ActionId = actionId,
                        FromCast = false
                    };
                }
                if (_crystalCount > 0)
                    _crystalsAdded = true;
            }

            for (var i = _lineCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].NextHitSec + 2.5f)
                {
                    var rem = _lineCount - i - 1;
                    if (rem > 0) Array.Copy(_lines, i + 1, _lines, i, rem);
                    _lines[--_lineCount] = default;
                }
            }
            for (var i = _crystalCount - 1; i >= 0; i--)
            {
                var grace = _crystals[i].FromCast ? 0.5f : 0.1f;
                if (world.NowSec > _crystals[i].EndSec + grace)
                {
                    if (_crystals[i].FromCast)
                        RecordDetonatedCrystal(_crystals[i].EntityId);
                    RemoveCrystalAt(i);
                }
            }
            if (_crystalCount == 0)
                _crystalsAdded = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _lineCount; i++)
            {
                ref readonly var l = ref _lines[i];
                sink.SubmitTrailingWave(new TrailingWaveSpec
                {
                    WaveId = l.Id,
                    OriginXZ = l.NextPosXZ,
                    DirectionXZ = l.DirXZ,
                    RadiusYalms = 6f,
                    StepDistanceYalms = 8f,
                    IntervalSec = 1.1f,
                    FirstHitAtSec = l.NextHitSec,
                    RemainingSteps = l.Remaining
                });
                var steps = Math.Min(2, l.Remaining - 1);
                for (var s = 1; s <= steps; s++)
                {
                    var hitAt = l.NextHitSec + (s * 1.1f);
                    sink.SubmitFutureHazard(HazardSpec.Circle(
                        l.NextPosXZ + (l.DirXZ * (8f * s)), 6f,
                        MathF.Max(world.NowSec, hitAt - 0.5f), hitAt,
                        id: unchecked(l.Id + (uint)s), isTrailingWave: true, actionId: AidWyvernsVengeanceRest1));
                }
            }

            for (var i = 0; i < _crystalCount; i++)
            {
                ref readonly var c = ref _crystals[i];
                if (c.EndSec <= world.NowSec)
                    continue;
                var startSec = c.FromCast
                    ? MathF.Max(world.NowSec, c.EndSec - 0.5f)
                    : MathF.Max(world.NowSec, c.WarnStartSec);
                sink.SubmitHazard(HazardSpec.Circle(
                    c.PosXZ, c.Radius, startSec, c.EndSec, id: c.HazardId, dangerWeight: 2.5f, actionId: c.ActionId));
            }
        }

        private void ScheduleOrExtendWealCrystals(float warnStartSec, float endSec)
        {
            if (!_crystalsAdded)
            {
                _pendingCrystalScan = true;
                _pendingCrystalStartSec = warnStartSec;
                _pendingCrystalEndSec = endSec;
                return;
            }

            for (var i = 0; i < _crystalCount; i++)
            {
                if (_crystals[i].FromCast)
                    continue;
                if (warnStartSec < _crystals[i].WarnStartSec || _crystals[i].EndSec < warnStartSec)
                    _crystals[i].WarnStartSec = warnStartSec;
                if (endSec > _crystals[i].EndSec)
                    _crystals[i].EndSec = endSec;
            }
        }

        private bool HasCrystalNear(Vector2 posXZ)
        {
            for (var i = 0; i < _crystalCount; i++)
            {
                if (Vector2.DistanceSquared(_crystals[i].PosXZ, posXZ) <= 2.25f)
                    return true;
            }
            return false;
        }

        private bool IsDetonatedCrystal(ulong entityId)
        {
            if (entityId == 0UL)
                return false;
            for (var i = 0; i < _detonatedCrystalCount; i++)
            {
                if (_detonatedCrystalIds[i] == entityId)
                    return true;
            }
            return false;
        }

        private void RecordDetonatedCrystal(ulong entityId)
        {
            if (entityId == 0UL || IsDetonatedCrystal(entityId))
                return;
            _detonatedCrystalIds[_detonatedCrystalWriteIdx] = entityId;
            _detonatedCrystalWriteIdx = (_detonatedCrystalWriteIdx + 1) % MaxDetonatedIds;
            if (_detonatedCrystalCount < MaxDetonatedIds)
                _detonatedCrystalCount++;
        }

        private void RemoveCrystalAtPosition(Vector2 posXZ, bool recordDetonated)
        {
            for (var i = _crystalCount - 1; i >= 0; i--)
            {
                if (Vector2.DistanceSquared(_crystals[i].PosXZ, posXZ) <= 2.25f)
                {
                    if (recordDetonated)
                        RecordDetonatedCrystal(_crystals[i].EntityId);
                    RemoveCrystalAt(i);
                    break;
                }
            }
            if (_crystalCount == 0)
                _crystalsAdded = false;
        }

        private void RemoveCrystalAt(int index)
        {
            var rem = _crystalCount - index - 1;
            if (rem > 0) Array.Copy(_crystals, index + 1, _crystals, index, rem);
            _crystals[--_crystalCount] = default;
        }
    }

    /// <summary>
    /// Tracks ClamorousChase limit cut icons (404..411), jump baits (43956 / 43959),
    /// and 180-degree cleave cones (43957 / 43960).
    /// </summary>
    private sealed class ClamorousChaseComponent : EncounterComponent
    {
        private readonly ulong[] _orderEntityIds = new ulong[8];
        private bool _active;
        private bool _isCcw;
        private int _numCasts;

        private bool _cleaveActive;
        private bool _cleaveOriginLocked;
        private ulong _cleaveAnchorEntityId;
        private Vector2 _cleaveOrigin;
        private float _cleaveFacing;
        private float _cleaveEndSec;

        public ClamorousChaseComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_orderEntityIds, 0, _orderEntityIds.Length);
            _active = false;
            _isCcw = false;
            _numCasts = 0;
            _cleaveActive = false;
            _cleaveOriginLocked = false;
            _cleaveAnchorEntityId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var icon = Icon1; icon <= Icon8; icon++)
                sink.RegisterOwnedHeadmarkerId(icon);
            sink.RegisterOwnedTetherId(TetherClamorousChase1);
            sink.RegisterOwnedTetherId(TetherClamorousChase57);
            sink.RegisterOwnedActionId(AidClamorousChaseVisual1);
            sink.RegisterOwnedActionId(AidClamorousChaseVisual2);
            sink.RegisterOwnedActionId(AidClamorousChaseJump1);
            sink.RegisterOwnedActionId(AidClamorousChaseJump2);
            sink.RegisterOwnedActionId(AidClamorousChaseCleave1);
            sink.RegisterOwnedActionId(AidClamorousChaseCleave2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidClamorousChaseVisual1:
                    _isCcw = true;
                    _active = true;
                    _numCasts = 0;
                    break;
                case AidClamorousChaseVisual2:
                    _isCcw = false;
                    _active = true;
                    _numCasts = 0;
                    break;
                case AidClamorousChaseCleave1:
                case AidClamorousChaseCleave2:
                    _cleaveActive = true;
                    _cleaveOriginLocked = true;
                    _cleaveAnchorEntityId = 0UL;
                    _cleaveOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _cleaveFacing = cast.RotationRad;
                    _cleaveEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidClamorousChaseCleave1 or AidClamorousChaseCleave2)
            {
                _cleaveActive = false;
                _cleaveOriginLocked = false;
                _cleaveAnchorEntityId = 0UL;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is < Icon1 or > Icon8)
                return;
            var recipientId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (recipientId == 0UL)
                return;
            var orderIndex = iconId - Icon1;
            if (orderIndex < (uint)_orderEntityIds.Length)
                _orderEntityIds[orderIndex] = recipientId;
        }

        private uint FindOrder(ulong entityId)
        {
            if (entityId == 0UL)
                return 0u;
            for (var i = 0; i < _orderEntityIds.Length; i++)
            {
                if (_orderEntityIds[i] == entityId)
                    return (uint)(i + 1);
            }
            return 0u;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidClamorousChaseJump1 or AidClamorousChaseJump2)
            {
                _numCasts++;
                if (_numCasts >= 8)
                    _active = false;

                var offsetRad = cast.ActionId == AidClamorousChaseJump1 ? (-90f * DegToRad) : (90f * DegToRad);
                var jumpedTargetId = (_numCasts >= 1 && _numCasts <= _orderEntityIds.Length && _orderEntityIds[_numCasts - 1] != 0UL)
                    ? _orderEntityIds[_numCasts - 1]
                    : cast.TargetEntityId;

                _cleaveActive = true;
                _cleaveOriginLocked = false;
                _cleaveAnchorEntityId = jumpedTargetId;
                _cleaveOrigin = GetCircleSpot((uint)Math.Clamp(_numCasts, 1, 8), _numCasts - 1, _isCcw, GetDiamondRadius());
                _cleaveFacing = cast.RotationRad + offsetRad;
                _cleaveEndSec = nowSec + 2f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_cleaveActive && world.NowSec > _cleaveEndSec + 0.5f)
            {
                _cleaveActive = false;
                _cleaveOriginLocked = false;
                _cleaveAnchorEntityId = 0UL;
                return;
            }

            CaptureLandingOrigin(in world);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            CaptureLandingOrigin(in world);

            if (_cleaveActive)
            {
                var startSec = MathF.Max(world.NowSec, _cleaveEndSec - 0.5f);
                sink.SubmitHazard(HazardSpec.Cone(
                    _cleaveOrigin, _cleaveFacing, 60f, 90f * DegToRad, startSec, _cleaveEndSec,
                    id: AidClamorousChaseCleave1, dangerWeight: 4f, actionId: AidClamorousChaseCleave1));
            }

            if (!_active)
                return;

            var diamondRadius = GetDiamondRadius();
            var selfSlot = world.PlayerSlot;
            var selfId = world.Player.EntityId;
            if ((uint)selfSlot < 8u && selfId != 0UL)
            {
                var myOrder = FindOrder(selfId);
                if (myOrder > 0)
                {
                    var spot = GetCircleSpot(myOrder, _numCasts, _isCcw, diamondRadius);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = spot,
                        RadiusYalms = 2f,
                        TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 3f,
                        IsMandatory = true
                    });
                }
            }

            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var p = ref world.Party[i];
                if (p.EntityId == selfId || (selfSlot >= 0 && p.PartySlot == selfSlot) || p.IsDead)
                    continue;
                var o = FindOrder(p.EntityId);
                if (o == 0 || o <= (uint)_numCasts || o > (uint)(_numCasts + 4))
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    p.PosXZ, 6f, world.NowSec, world.NowSec + 3f,
                    HazardCertainty.AllyOwnedDynamic, p.EntityId, AidClamorousChaseJump1 ^ (uint)i, dangerWeight: 2f, actionId: AidClamorousChaseJump1));
            }
        }

        private void CaptureLandingOrigin(in EncounterWorldView world)
        {
            if (!_cleaveActive || _cleaveOriginLocked || _cleaveAnchorEntityId == 0UL)
                return;

            if (_cleaveAnchorEntityId == world.Player.EntityId)
            {
                _cleaveOrigin = world.Player.PosXZ;
                _cleaveAnchorEntityId = 0UL;
            }
            else if (world.TryFindActor(_cleaveAnchorEntityId, out var jumpedPlayer))
            {
                _cleaveOrigin = jumpedPlayer.PosXZ;
                _cleaveAnchorEntityId = 0UL;
            }
        }

        private float GetDiamondRadius()
        {
            var pattern = Module.ActiveStrategy.GetOption("limit_cut.pattern", "diamond_cw");
            return string.Equals(pattern, "diamond_game8", StringComparison.OrdinalIgnoreCase) ? 18.0f : 17.5f;
        }

        private static Vector2 GetCircleSpot(uint order, int numCasts, bool isCcw, float radius)
        {
            if (order <= (uint)(numCasts + 4) && order > (uint)numCasts)
            {
                if (isCcw)
                {
                    return order switch
                    {
                        1 or 5 => new Vector2(ArenaCenterXZ.X - radius, ArenaCenterXZ.Y),
                        2 or 6 => new Vector2(ArenaCenterXZ.X, ArenaCenterXZ.Y + radius),
                        3 or 7 => new Vector2(ArenaCenterXZ.X + radius, ArenaCenterXZ.Y),
                        _ => new Vector2(ArenaCenterXZ.X, ArenaCenterXZ.Y - radius)
                    };
                }
                return order switch
                {
                    1 or 5 => new Vector2(ArenaCenterXZ.X + radius, ArenaCenterXZ.Y),
                    2 or 6 => new Vector2(ArenaCenterXZ.X, ArenaCenterXZ.Y + radius),
                    3 or 7 => new Vector2(ArenaCenterXZ.X - radius, ArenaCenterXZ.Y),
                    _ => new Vector2(ArenaCenterXZ.X, ArenaCenterXZ.Y - radius)
                };
            }
            return ArenaCenterXZ;
        }
    }

    /// <summary>
    /// Tracks WyvernsWeal icon laser bait (Icon 470, owned by marked ally until 43937 resolves at +10.1s)
    /// and rotating 60x3 laser sweep (43937 initial cast + 8x 43938 pulses at ~0.715s / ~0.203 rad step).
    /// </summary>
    private sealed class WyvernsWealComponent : EncounterComponent
    {
        private const float BeamLengthYalms = 60f;
        private const float BeamHalfWidthYalms = 3.2f;
        private const float BaitHitLeadSec = 10.1f;
        private const float BaitClearWindowSec = 3.5f;
        private const float InitialCastDurationSec = 1.97f;
        private const float RepeatCastDurationSec = 0.47f;
        private const float FirstRepeatHitDelaySec = 0.98f;
        private const float RepeatIntervalSec = 0.715f;
        private const float RepeatStepRad = 0.203f;
        private const float SnapshotLeadSec = 0.50f;
        private const int TotalRepeatTicks = 8;
        private const int ActiveLookaheadTicks = 3;

        private bool _baitActive;
        private ulong _baitTargetId;
        private float _baitHitSec;

        private bool _sweepActive;
        private bool _sweeping;
        private bool _observedRepeatDirection;
        private bool _currentTickInFlight;
        private int _sweepDir;
        private Vector2 _originXZ;
        private float _initialFacingRad;
        private float _currentFacingRad;
        private float _initialEndSec;
        private float _nextHitSec;
        private int _remainingTicks;

        public WyvernsWealComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _baitActive = false;
            _baitTargetId = 0UL;
            _baitHitSec = 0f;
            ResetSweep();
        }

        private void ResetSweep()
        {
            _sweepActive = false;
            _sweeping = false;
            _observedRepeatDirection = false;
            _currentTickInFlight = false;
            _sweepDir = 0;
            _originXZ = Vector2.Zero;
            _initialFacingRad = 0f;
            _currentFacingRad = 0f;
            _initialEndSec = 0f;
            _nextHitSec = 0f;
            _remainingTicks = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconWyvernsWeal);
            sink.RegisterOwnedActionId(AidWyvernsWealVisual1);
            sink.RegisterOwnedActionId(AidWyvernsWealFirst);
            sink.RegisterOwnedActionId(AidWyvernsWealRepeat);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconWyvernsWeal)
            {
                _baitActive = true;
                _baitTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                _baitHitSec = nowSec + BaitHitLeadSec;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWyvernsWealFirst)
            {
                if (_baitActive && nowSec >= _baitHitSec - BaitClearWindowSec)
                    _baitActive = false;

                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _initialFacingRad = cast.RotationRad;
                _currentFacingRad = cast.RotationRad;
                _initialEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + InitialCastDurationSec;
                _remainingTicks = TotalRepeatTicks;
                _sweepActive = true;
                _sweeping = false;
                _observedRepeatDirection = false;
                _currentTickInFlight = false;

                var toCenter = MechanicsMath.FacingBetween(_originXZ, ArenaCenterXZ);
                var diff = MechanicsMath.NormalizeSignedAngle(toCenter - _initialFacingRad);
                _sweepDir = diff >= 0f ? 1 : -1;
            }
            else if (cast.ActionId == AidWyvernsWealRepeat)
            {
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var rot = cast.RotationRad;
                if (!_sweepActive)
                {
                    _sweepActive = true;
                    _originXZ = loc;
                    _initialFacingRad = rot;
                    _remainingTicks = TotalRepeatTicks;
                    var toCenter = MechanicsMath.FacingBetween(_originXZ, ArenaCenterXZ);
                    var diff = MechanicsMath.NormalizeSignedAngle(toCenter - rot);
                    _sweepDir = diff >= 0f ? 1 : -1;
                    _observedRepeatDirection = false;
                }
                else
                {
                    _originXZ = loc;
                    if (!_observedRepeatDirection)
                    {
                        var delta = MechanicsMath.NormalizeSignedAngle(rot - _initialFacingRad);
                        if (MathF.Abs(delta) > 0.02f)
                        {
                            _sweepDir = delta < 0f ? -1 : 1;
                            _observedRepeatDirection = true;
                        }
                    }
                }

                _sweeping = true;
                _currentFacingRad = rot;
                _nextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + RepeatCastDurationSec;
                _currentTickInFlight = true;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWyvernsWealFirst)
            {
                BeginSweepAfterInitial(nowSec);
                return;
            }
            if (cast.ActionId == AidWyvernsWealRepeat)
                AdvanceRepeatTick(nowSec);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWyvernsWealFirst)
            {
                BeginSweepAfterInitial(nowSec);
                return;
            }
            if (cast.ActionId == AidWyvernsWealRepeat)
                AdvanceRepeatTick(nowSec);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_baitActive && world.NowSec > _baitHitSec + 0.5f)
                _baitActive = false;

            if (!_sweepActive)
                return;

            if (!_sweeping && world.NowSec > _initialEndSec + 1.5f)
                BeginSweepAfterInitial(_initialEndSec);
            else if (_sweeping && world.NowSec > _nextHitSec + 2.0f)
                ResetSweep();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_baitActive && world.HasPrimaryBoss && _baitTargetId != 0UL && _baitTargetId != world.Player.EntityId && _baitHitSec > now)
            {
                if (world.TryFindActor(_baitTargetId, out var target) && !target.IsDead)
                {
                    var facing = MechanicsMath.FacingBetween(world.PrimaryBoss.PosXZ, target.PosXZ);
                    var baitStart = MathF.Max(now, _baitHitSec - SnapshotLeadSec);
                    sink.SubmitHazard(HazardSpec.Rect(
                        world.PrimaryBoss.PosXZ, facing, BeamLengthYalms, BeamHalfWidthYalms, baitStart, _baitHitSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: _baitTargetId,
                        id: AidWyvernsWealFirst ^ 0x8000u, dangerWeight: 2.5f, actionId: AidWyvernsWealFirst));
                }
            }

            if (!_sweepActive)
                return;

            var dir = _sweepDir != 0 ? _sweepDir : -1;
            if (!_sweeping)
            {
                var initEnd = MathF.Max(_initialEndSec, now + 0.25f);
                var initStart = MathF.Max(now, initEnd - SnapshotLeadSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    _originXZ, _initialFacingRad, BeamLengthYalms, BeamHalfWidthYalms,
                    initStart, initEnd, id: AidWyvernsWealFirst, dangerWeight: 4.5f, actionId: AidWyvernsWealFirst));

                var lookCount = Math.Min(TotalRepeatTicks, _remainingTicks);
                for (var k = 0; k < lookCount; k++)
                {
                    var tickHit = initEnd + FirstRepeatHitDelaySec + (k * RepeatIntervalSec);
                    var tickFacing = MechanicsMath.NormalizeSignedAngle(_initialFacingRad + ((k + 1) * RepeatStepRad * dir));
                    var tickStart = MathF.Max(now, tickHit - SnapshotLeadSec);
                    var spec = HazardSpec.Rect(
                        _originXZ, tickFacing, BeamLengthYalms, BeamHalfWidthYalms,
                        tickStart, tickHit, id: AidWyvernsWealRepeat ^ (uint)(k + 1),
                        dangerWeight: 4.5f, actionId: AidWyvernsWealRepeat) with
                    {
                        IsTrailingWave = true
                    };
                    if (k < ActiveLookaheadTicks)
                        sink.SubmitHazard(in spec);
                    else
                        sink.SubmitFutureHazard(in spec);
                }
                return;
            }

            var baseHit = MathF.Max(_nextHitSec, now + 0.25f);
            var totalEmit = Math.Min(TotalRepeatTicks, _remainingTicks);
            for (var k = 0; k < totalEmit; k++)
            {
                var tickHit = baseHit + (k * RepeatIntervalSec);
                var tickFacing = MechanicsMath.NormalizeSignedAngle(_currentFacingRad + (k * RepeatStepRad * dir));
                var tickStart = MathF.Max(now, tickHit - SnapshotLeadSec);
                var spec = HazardSpec.Rect(
                    _originXZ, tickFacing, BeamLengthYalms, BeamHalfWidthYalms,
                    tickStart, tickHit, id: AidWyvernsWealRepeat ^ (uint)(k + 1),
                    dangerWeight: 4.5f, actionId: AidWyvernsWealRepeat) with
                {
                    IsTrailingWave = true
                };
                if (k < ActiveLookaheadTicks)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private void BeginSweepAfterInitial(float nowSec)
        {
            if (!_sweepActive || _sweeping)
                return;

            var dir = _sweepDir != 0 ? _sweepDir : -1;
            _sweeping = true;
            _currentTickInFlight = false;
            _nextHitSec = nowSec + FirstRepeatHitDelaySec;
            _currentFacingRad = MechanicsMath.NormalizeSignedAngle(_initialFacingRad + (RepeatStepRad * dir));
        }

        private void AdvanceRepeatTick(float nowSec)
        {
            if (!_sweepActive || !_currentTickInFlight)
                return;

            _currentTickInFlight = false;
            if (_remainingTicks > 0)
                _remainingTicks--;

            if (_remainingTicks <= 0)
            {
                ResetSweep();
                return;
            }

            var dir = _sweepDir != 0 ? _sweepDir : -1;
            _currentFacingRad = MechanicsMath.NormalizeSignedAngle(_currentFacingRad + (RepeatStepRad * dir));
            _nextHitSec = nowSec + RepeatIntervalSec;
        }
    }

    /// <summary>
    /// Tracks WyvernsOuroblade (180-deg cones), SteeltailThrust (60x3 rects),
    /// WyvernsRadianceCircle (r=6), WyvernsRadianceChainbladeCharge (r=12), and ConcentricTelegraph (r=8).
    /// </summary>
    private sealed class OurobladeAndSteeltailComponent : EncounterComponent
    {
        private const int MaxActive = 16;

        private struct Entry
        {
            public ulong CasterId;
            public uint ActionId;
            public HazardShape Shape;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Param1;
            public float Param2;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxActive];
        private int _count;

        public OurobladeAndSteeltailComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWyvernsOuroblade1);
            sink.RegisterOwnedActionId(AidWyvernsOuroblade2);
            sink.RegisterOwnedActionId(AidWyvernsOuroblade3);
            sink.RegisterOwnedActionId(AidWyvernsOuroblade4);
            sink.RegisterOwnedActionId(AidSteeltailThrustShell);
            sink.RegisterOwnedActionId(AidSteeltailThrust1);
            sink.RegisterOwnedActionId(AidSteeltailThrust2);
            sink.RegisterOwnedActionId(AidWyvernsRadianceCircle);
            sink.RegisterOwnedActionId(AidWyvernsRadianceChainbladeCharge);
            sink.RegisterOwnedActionId(AidWyvernsRadianceConcentricTelegraph);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count >= MaxActive)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;

            switch (cast.ActionId)
            {
                case AidWyvernsOuroblade1:
                case AidWyvernsOuroblade2:
                case AidWyvernsOuroblade3:
                case AidWyvernsOuroblade4:
                    _entries[_count++] = new Entry
                    {
                        CasterId = caster.EntityId,
                        ActionId = cast.ActionId,
                        Shape = HazardShape.Cone,
                        OriginXZ = pos,
                        FacingRad = cast.RotationRad,
                        Param1 = 40f,
                        Param2 = 90f * DegToRad,
                        EndSec = endSec
                    };
                    break;
                case AidSteeltailThrust1:
                case AidSteeltailThrust2:
                    _entries[_count++] = new Entry
                    {
                        CasterId = caster.EntityId,
                        ActionId = cast.ActionId,
                        Shape = HazardShape.Rect,
                        OriginXZ = pos,
                        FacingRad = cast.RotationRad,
                        Param1 = 60f,
                        Param2 = 3f,
                        EndSec = endSec
                    };
                    break;
                case AidWyvernsRadianceCircle:
                    _entries[_count++] = new Entry
                    {
                        CasterId = caster.EntityId,
                        ActionId = cast.ActionId,
                        Shape = HazardShape.Circle,
                        OriginXZ = pos,
                        Param1 = 6f,
                        EndSec = endSec
                    };
                    break;
                case AidWyvernsRadianceChainbladeCharge:
                    _entries[_count++] = new Entry
                    {
                        CasterId = caster.EntityId,
                        ActionId = cast.ActionId,
                        Shape = HazardShape.Circle,
                        OriginXZ = pos,
                        Param1 = 12f,
                        EndSec = endSec
                    };
                    break;
                case AidWyvernsRadianceConcentricTelegraph:
                    _entries[_count++] = new Entry
                    {
                        CasterId = caster.EntityId,
                        ActionId = cast.ActionId,
                        Shape = HazardShape.Circle,
                        OriginXZ = pos,
                        Param1 = 8f,
                        EndSec = endSec
                    };
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                {
                    var rem = _count - i - 1;
                    if (rem > 0) Array.Copy(_entries, i + 1, _entries, i, rem);
                    _entries[--_count] = default;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                {
                    var rem = _count - i - 1;
                    if (rem > 0) Array.Copy(_entries, i + 1, _entries, i, rem);
                    _entries[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var startSec = MathF.Max(world.NowSec, e.EndSec - 0.5f);
                var id = e.ActionId ^ (uint)(i + 1);
                var spec = e.Shape switch
                {
                    HazardShape.Cone => HazardSpec.Cone(e.OriginXZ, e.FacingRad, e.Param1, e.Param2, startSec, e.EndSec, id: id, actionId: e.ActionId),
                    HazardShape.Rect => HazardSpec.Rect(e.OriginXZ, e.FacingRad, e.Param1, e.Param2, startSec, e.EndSec, id: id, actionId: e.ActionId),
                    _ => HazardSpec.Circle(e.OriginXZ, e.Param1, startSec, e.EndSec, id: id, actionId: e.ActionId)
                };
                sink.SubmitHazard(in spec);
            }
        }
    }
}
