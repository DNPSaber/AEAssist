using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M12s;

/// <summary>
/// Full encounter script for M12S Lindwurm (P1 + P2), CFC 1075, Territory 1327.
/// Pure zero-alloc hot paths, ASCII-only, TrustPolicy compliant.
/// </summary>
public sealed class M12sEncounterScript : MultiBossEncounterScript
{
    public const string Key = "m12s";
    public const uint MapTerritoryId = 1327u;

    public const uint OidLindwurmP1 = 0x4AFBu;
    public const uint OidLindwurmP2 = 0x4B02u;

    internal const uint AidP1GrandEntrance1 = 46241u;
    internal const uint AidP1GrandEntrance2 = 46242u;
    internal const uint AidP1Constrictor3 = 46274u;
    internal const uint SidP2HotBlooded = 4768u;

    internal const ushort TokenTagP1Pattern = 100;

    internal const ushort ModIdP1SplitP1Pattern1 = 10;
    internal const short ModPrioP1SplitP1Pattern1 = 20;
    internal const ushort ModIdP1SplitP1Pattern2 = 20;
    internal const short ModPrioP1SplitP1Pattern2 = 30;
    internal const ushort ModIdP1SplitP2Pattern1 = 30;
    internal const short ModPrioP1SplitP2Pattern1 = 40;
    internal const ushort ModIdP1SplitP2Pattern2 = 40;
    internal const short ModPrioP1SplitP2Pattern2 = 50;

    internal const ushort ModIdP2TwinIslands = 10;
    internal const short ModPrioP2TwinIslands = 20;

    internal static readonly Vector2 P2WestIslandCenterXZ = new(86f, 100f);
    internal static readonly Vector2 P2EastIslandCenterXZ = new(114f, 100f);
    internal const float P2IslandRadiusYalms = 10f;
    internal static readonly ArenaBoundsSpec P2TwinIslandsBounds = CreateP2TwinIslandsBounds();

    private static ArenaBoundsSpec CreateP2TwinIslandsBounds()
    {
        const int Sides = 16;
        var west = new Vector2[Sides];
        var east = new Vector2[Sides];
        for (var i = 0; i < Sides; i++)
        {
            var angle = (MathF.Tau * i) / Sides;
            var offset = new Vector2(MathF.Cos(angle) * P2IslandRadiusYalms, MathF.Sin(angle) * P2IslandRadiusYalms);
            west[i] = P2WestIslandCenterXZ + offset;
            east[i] = P2EastIslandCenterXZ + offset;
        }
        return ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([west, east]));
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M12sEncounterScript()
    {
        RegisterBoss(new M12SLindwurmModule(), [OidLindwurmP1], ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 15f, 0f));
        RegisterBoss(new M12S2TheLindwurmModule(), [OidLindwurmP2], ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
    }

    private static bool TryFindClosestPartyMember(
        in EncounterWorldView world,
        Vector2 origin,
        ulong excludeEntityId,
        bool farthest,
        out EncounterActor best)
    {
        best = default;
        var found = false;
        var bestDistSq = farthest ? float.MinValue : float.MaxValue;
        for (var i = 0; i < world.Party.Length; i++)
        {
            ref readonly var member = ref world.Party[i];
            if (member.EntityId == 0UL || member.IsDead || member.EntityId == excludeEntityId)
                continue;
            var d = member.PosXZ - origin;
            var distSq = d.LengthSquared();
            if (farthest ? distSq > bestDistSq : distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = member;
                found = true;
            }
        }
        return found;
    }

    private static int FindSlot(in EncounterWorldView world, ulong entityId) =>
        world.TryFindPartySlot(entityId, out var slot) ? slot : -1;

    private static float WrapAngle(float rad)
    {
        while (rad > MathF.PI) rad -= MathF.Tau;
        while (rad < -MathF.PI) rad += MathF.Tau;
        return rad;
    }

    private static bool IsSupportRole(JobRole role) => role is JobRole.Tank or JobRole.Healer;

    private static void RegisterArrayActionIds(IMechanicSink sink, ReadOnlySpan<uint> ids)
    {
        for (var i = 0; i < ids.Length; i++)
            sink.RegisterOwnedActionId(ids[i]);
    }

    private static void EmitStackTargets(
        in EncounterWorldView world,
        IMechanicSink sink,
        ReadOnlySpan<ulong> carrierIds,
        ReadOnlySpan<Vector2> carrierPos,
        ReadOnlySpan<PartyPosition> carrierPositions,
        ReadOnlySpan<float> startSecs,
        ReadOnlySpan<float> endSecs,
        int count,
        float radius,
        uint ruleId,
        uint actionId,
        PartyBitMask forbiddenMask,
        bool isMandatory,
        float weight)
    {
        if (count <= 0)
            return;

        var selfId = world.Player.EntityId;
        var selfSlot = world.PlayerSlot;
        var selfForbidden = selfSlot >= 0 && forbiddenMask.Has(selfSlot);
        var allowedMask = PartyBitMask.All8 & ~forbiddenMask;

        var selfCarrierIdx = -1;
        for (var i = 0; i < count; i++)
        {
            if (carrierIds[i] == selfId)
            {
                selfCarrierIdx = i;
                break;
            }
        }

        if (selfCarrierIdx >= 0)
        {
            Span<Vector2> otherCenters = stackalloc Vector2[8];
            var otherCount = 0;
            for (var i = 0; i < count; i++)
            {
                if (i == selfCarrierIdx)
                    continue;
                otherCenters[otherCount++] = carrierPos[i];
                var hazStart = MathF.Max(world.NowSec, endSecs[i] - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    carrierPos[i],
                    radius,
                    hazStart,
                    endSecs[i],
                    HazardCertainty.DeterministicStatic,
                    carrierIds[i],
                    actionId ^ unchecked((uint)carrierIds[i]),
                    dangerWeight: 2.5f,
                    actionId: actionId));
            }

            if (!selfForbidden)
            {
                var selfAllowedGroup = PartyGroupHelper.TryResolveCarrierGroupMask(
                    PartyGroupingMode.Auto, carrierPositions[..count], selfCarrierIdx, out var selfGm)
                    ? selfGm
                    : PartyPositionMask.All;
                if (StackGatherHelper.TryResolveSelfGatherTarget(
                        in world,
                        radius,
                        forbiddenMask,
                        carrierIds[..count],
                        out var gatherCenter,
                        out var gatherRadius,
                        avoidOtherStackCenters: otherCenters[..otherCount],
                        allowedPositions: selfAllowedGroup))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = gatherCenter,
                        RadiusYalms = gatherRadius,
                        TargetEntityId = 0UL,
                        TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : allowedMask,
                        Weight = weight,
                        StartSec = startSecs[selfCarrierIdx],
                        EndSec = endSecs[selfCarrierIdx],
                        IsMandatory = isMandatory
                    });
                }
            }
            return;
        }

        if (selfForbidden)
        {
            for (var i = 0; i < count; i++)
            {
                var hazStart = MathF.Max(world.NowSec, endSecs[i] - 1.5f);
                sink.SubmitHazard(HazardSpec.Circle(
                    carrierPos[i],
                    radius,
                    hazStart,
                    endSecs[i],
                    HazardCertainty.DeterministicStatic,
                    carrierIds[i],
                    actionId ^ unchecked((uint)carrierIds[i]),
                    dangerWeight: 2.5f,
                    targetPartyMask: forbiddenMask,
                    actionId: actionId));
            }
            return;
        }

        var goalRadius = MathF.Max(1f, radius * 0.8f);
        if (count == 1)
        {
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = carrierPos[0],
                TargetEntityId = carrierIds[0],
                RadiusYalms = goalRadius,
                StartSec = startSecs[0],
                EndSec = endSecs[0],
                Weight = weight,
                TargetPartyMask = allowedMask,
                IsMandatory = isMandatory
            });
            return;
        }

        var slots = default(SlotCandidateBuffer8);
        var slotAllowed = allowedMask;
        var earliestEndSec = float.PositiveInfinity;
        var selfPosBit = world.Player.PartyPosition != PartyPosition.None
            ? world.Player.PartyPosition.ToMask()
            : PartyPositionMask.None;
        var myCarrierIdx = -1;
        var hasGrouping = false;

        for (var i = 0; i < count; i++)
        {
            if (endSecs[i] < earliestEndSec)
                earliestEndSec = endSecs[i];
            if (world.TryFindPartySlot(carrierIds[i], out var cSlot) && cSlot != selfSlot)
                slotAllowed = slotAllowed.Without(cSlot);

            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                PartyGroupingMode.Auto, carrierPositions[..count], i, out var groupMask);
            if (resolved)
            {
                hasGrouping = true;
                if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                    myCarrierIdx = i;
            }

            var perSlot = (byte)Math.Clamp((8 - count) / Math.Max(1, count), 1, 7);
            slots[i] = new SlotCandidateSpec
            {
                SlotIndex = (byte)i,
                AnchorXZ = carrierPos[i],
                CoreRadiusYalms = goalRadius,
                AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                ForbiddenPartyMask = forbiddenMask,
                IsVitalSlot = isMandatory,
                MinSoakers = perSlot,
                MaxSoakers = perSlot
            };
        }

        if (hasGrouping && myCarrierIdx >= 0)
        {
            for (var i = 0; i < count; i++)
            {
                if (i == myCarrierIdx)
                    continue;
                var oppStart = MathF.Max(world.NowSec, endSecs[i] - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    carrierPos[i],
                    radius,
                    oppStart,
                    endSecs[i],
                    HazardCertainty.DeterministicStatic,
                    carrierIds[i],
                    actionId ^ unchecked((uint)carrierIds[i]),
                    dangerWeight: 2.5f,
                    actionId: actionId));
            }
        }

        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = ruleId,
            StageIndex = 0,
            Mode = SlotAssignmentMode.RoleBalancedPairStack,
            SlotCount = (byte)count,
            Slots = slots,
            ResolveAtSec = earliestEndSec,
            AllowedPartyMask = slotAllowed
        });
    }

    // =========================================================================
    // PHASE 1: M12SLindwurm (Boss 0x4AFB)
    // =========================================================================
    private sealed class M12SLindwurmModule : EcsEncounterModule
    {
        private const ushort TagP1GrandEntrance1 = 10;
        private const ushort TagP1GrandEntrance2 = 11;
        private const ushort TagP1ArenaResetA = 12;
        private const ushort TagP1ArenaResetB = 13;

        public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
        public static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 15f, 0f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public M12SLindwurmModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(DefaultArena);

            b.Action(AidP1GrandEntrance1, TagP1GrandEntrance1);
            b.Action(AidP1GrandEntrance2, TagP1GrandEntrance2);
            b.MapEffect(0, 0x00080004u, TagP1ArenaResetA);
            b.MapEffect(0, 0x10000004u, TagP1ArenaResetB);

            b.On(MechEventKind.CastStarted, TagP1GrandEntrance1)
                .SetTellToken(TokenTagP1Pattern, 1);
            b.On(MechEventKind.CastStarted, TagP1GrandEntrance2)
                .SetTellToken(TokenTagP1Pattern, 2);

            b.On(MechEventKind.MapEffect, TagP1ArenaResetA)
                .ClearArenaModifier(ModIdP1SplitP1Pattern1);
            b.On(MechEventKind.MapEffect, TagP1ArenaResetA)
                .ClearArenaModifier(ModIdP1SplitP1Pattern2);
            b.On(MechEventKind.MapEffect, TagP1ArenaResetA)
                .ClearArenaModifier(ModIdP1SplitP2Pattern1);
            b.On(MechEventKind.MapEffect, TagP1ArenaResetA)
                .ClearArenaModifier(ModIdP1SplitP2Pattern2);

            b.On(MechEventKind.MapEffect, TagP1ArenaResetB)
                .ClearArenaModifier(ModIdP1SplitP1Pattern1);
            b.On(MechEventKind.MapEffect, TagP1ArenaResetB)
                .ClearArenaModifier(ModIdP1SplitP1Pattern2);
            b.On(MechEventKind.MapEffect, TagP1ArenaResetB)
                .ClearArenaModifier(ModIdP1SplitP2Pattern1);
            b.On(MechEventKind.MapEffect, TagP1ArenaResetB)
                .ClearArenaModifier(ModIdP1SplitP2Pattern2);

            b.CombatHint(CombatHintKind.Raidwide, actionId: 44489u, severity: 3, hintCode: "m12s_p1_slaughtershed_0");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46275u, severity: 3, hintCode: "m12s_p1_slaughtershed_1");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46278u, severity: 3, hintCode: "m12s_p1_slaughtershed_2");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 47555u, severity: 3, hintCode: "m12s_p1_splattershed_0");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 47556u, severity: 3, hintCode: "m12s_p1_splattershed_1");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 47558u, severity: 3, hintCode: "m12s_p1_splattershed_2");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46295u, severity: 3, hintCode: "m12s_p1_the_fixer");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46258u, severity: 4, hintCode: "m12s_p1_unmitigated_explosion");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46194u, severity: 3, hintCode: "m12s_p1_raidwide_46194");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46320u, severity: 4, hintCode: "m12s_p1_unmitigated_impact");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46376u, severity: 3, hintCode: "m12s_p1_arcadia_aflame");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48028u, severity: 3, hintCode: "m12s_p1_raidwide_48028");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46393u, severity: 3, hintCode: "m12s_p1_refreshing_overkill_1");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46394u, severity: 3, hintCode: "m12s_p1_refreshing_overkill_2");

            b.Transformer(new M12sArenaRuleTransformer());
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

        internal void ClearAllArenaModifiersSynced(ushort keepModifierId = 0)
        {
            if (keepModifierId != ModIdP1SplitP1Pattern1) ClearArenaModifierSynced(ModIdP1SplitP1Pattern1);
            if (keepModifierId != ModIdP1SplitP1Pattern2) ClearArenaModifierSynced(ModIdP1SplitP1Pattern2);
            if (keepModifierId != ModIdP1SplitP2Pattern1) ClearArenaModifierSynced(ModIdP1SplitP2Pattern1);
            if (keepModifierId != ModIdP1SplitP2Pattern2) ClearArenaModifierSynced(ModIdP1SplitP2Pattern2);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            var curtainCall = ActivatePersistentComponent(new P1CurtainCallAndSlaughtershedComponent(this));
            ActivatePersistentComponent(new P1SimpleAoesAndIconsComponent(this, curtainCall));
            ActivatePersistentComponent(new P1BurstComponent(this));
            ActivatePersistentComponent(new P1MortalSlayerComponent(this));
            ActivatePersistentComponent(new P1GrotesquerieAct1Component(this));
            ActivatePersistentComponent(new P1CruelCoilAndConstrictorComponent(this));
            ActivatePersistentComponent(new P1GrotesquerieAct2TowersComponent(this));
            ActivatePersistentComponent(new P1GrotesquerieAct3Component(this));
            ActivatePersistentComponent(new P1SplitAndVenomousScourgeComponent(this));
        }

        private sealed class P1SimpleAoesAndIconsComponent(EncounterModule module, P1CurtainCallAndSlaughtershedComponent curtainCall) : EncounterComponent(module)
        {
            private readonly P1CurtainCallAndSlaughtershedComponent _curtainCall = curtainCall;
            private const int MaxCasts = 24;
            private const int MaxIcons = 8;

            private const uint AidRavenousReach1 = 46237u;
            private const uint AidPhagocyteSpotlight0 = 46238u;
            private const uint AidGrandEntrance0 = 46240u;
            private const uint AidGrandEntrance1 = 46241u;
            private const uint AidGrandEntrance2 = 46242u;
            private const uint AidGrandEntrance3 = 46243u;
            private const uint AidBringDownTheHouse0 = 46244u;
            private const uint AidBringDownTheHouse1 = 46245u;
            private const uint AidBringDownTheHouse2 = 46246u;
            private const uint AidDramaticLysis0 = 46250u;
            private const uint AidFourthWallFusion0 = 46254u;
            private const uint AidDramaticLysis1 = 46256u;
            private const uint AidDramaticLysis2 = 46260u;
            private const uint AidPhagocyteSpotlight1 = 46262u;
            private const uint AidAct2InnerCircle = 46273u;
            private const uint AidDramaticLysis4 = 46292u;
            private const uint AidFourthWallFusion1 = 46293u;
            private const uint AidVisceralBurst = 46294u;
            private const uint AidDonut46395 = 46395u;
            private const uint AidSkinsplitterDonut = 46398u;
            private const uint AidSerpentineScourge2 = 47548u;
            private const uint AidFourthWallFusion2 = 47545u;
            private const uint AidRaptorKnuckles2 = 47559u;
            private const uint AidHeavySlam2 = 48733u;

            private const uint IconFourthWallFusion2 = 161u;
            private const uint IconFourthWallFusion1 = 317u;
            private const uint IconVisceralBurst = 344u;
            private const uint IconDramaticLysis = 375u;

            private struct CastEntry
            {
                public ulong CasterId;
                public uint ActionId;
                public HazardShape Shape;
                public Vector2 Origin;
                public float Facing;
                public float Param1;
                public float Param2;
                public float StartSec;
                public float EndSec;
            }

            private struct IconEntry
            {
                public ulong TargetId;
                public uint IconId;
                public float Radius;
                public bool IsStack;
                public float StartSec;
                public float EndSec;
            }

            private static readonly uint[] OwnedActions =
            [
                AidRavenousReach1, AidPhagocyteSpotlight0,
                AidGrandEntrance0, AidGrandEntrance1, AidGrandEntrance2, AidGrandEntrance3,
                AidBringDownTheHouse0, AidBringDownTheHouse1, AidBringDownTheHouse2,
                AidDramaticLysis0, AidFourthWallFusion0, AidDramaticLysis1, AidDramaticLysis2,
                AidPhagocyteSpotlight1, AidAct2InnerCircle, AidDramaticLysis4, AidFourthWallFusion1, AidVisceralBurst,
                AidDonut46395, AidSkinsplitterDonut,
                AidSerpentineScourge2, AidFourthWallFusion2, AidRaptorKnuckles2, AidHeavySlam2,
            ];

            private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
            private int _castCount;
            private readonly IconEntry[] _icons = new IconEntry[MaxIcons];
            private int _iconCount;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                RegisterArrayActionIds(sink, OwnedActions);
                sink.RegisterOwnedHeadmarkerId(IconFourthWallFusion2);
                sink.RegisterOwnedHeadmarkerId(IconFourthWallFusion1);
                sink.RegisterOwnedHeadmarkerId(IconVisceralBurst);
                sink.RegisterOwnedHeadmarkerId(IconDramaticLysis);
            }

            public override void Reset()
            {
                _castCount = 0;
                _iconCount = 0;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var aid = cast.ActionId;
                HazardShape shape;
                float p1;
                float p2 = 0f;
                switch (aid)
                {
                    case AidRavenousReach1: shape = HazardShape.Cone; p1 = 35f; p2 = MathF.PI / 3f; break;
                    case AidPhagocyteSpotlight0:
                    case AidPhagocyteSpotlight1:
                    case AidHeavySlam2: shape = HazardShape.Circle; p1 = 5f; break;
                    case AidGrandEntrance0:
                    case AidGrandEntrance1:
                    case AidGrandEntrance2:
                    case AidGrandEntrance3: shape = HazardShape.Circle; p1 = 2f; break;
                    case AidBringDownTheHouse0: shape = HazardShape.Rect; p1 = 10f; p2 = 10f; break;
                    case AidBringDownTheHouse1: shape = HazardShape.Rect; p1 = 10f; p2 = 7.5f; break;
                    case AidBringDownTheHouse2: shape = HazardShape.Rect; p1 = 10f; p2 = 5f; break;
                    case AidDramaticLysis0:
                    case AidFourthWallFusion0:
                    case AidDramaticLysis4: shape = HazardShape.Circle; p1 = 6f; break;
                    case AidDramaticLysis1:
                    case AidAct2InnerCircle: shape = HazardShape.Circle; p1 = 9f; break;
                    case AidDramaticLysis2: shape = HazardShape.Circle; p1 = 4f; break;
                    case AidDonut46395: shape = HazardShape.Donut; p1 = 30f; p2 = 20f; break;
                    case AidSkinsplitterDonut: shape = HazardShape.Donut; p1 = 13f; p2 = 8.75f; break;
                    case AidSerpentineScourge2: shape = HazardShape.Rect; p1 = 30f; p2 = 10f; break;
                    case AidRaptorKnuckles2: shape = HazardShape.Circle; p1 = 0f; break;
                    default: return;
                }

                if (_castCount >= MaxCasts)
                    return;
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _casts[_castCount++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    ActionId = aid,
                    Shape = shape,
                    Origin = origin,
                    Facing = cast.RotationRad,
                    Param1 = p1,
                    Param2 = p2,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                for (var i = _castCount - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                        _casts[i] = _casts[--_castCount];
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var aid = cast.ActionId;
                if (aid == AidFourthWallFusion1)
                    RemoveIconByTargetOrId(IconFourthWallFusion1, cast.TargetEntityId, nowSec);
                else if (aid == AidFourthWallFusion2)
                    RemoveIconByTargetOrId(IconFourthWallFusion2, cast.TargetEntityId, nowSec);
                else if (aid == AidVisceralBurst)
                    RemoveIconByTargetOrId(IconVisceralBurst, cast.TargetEntityId, nowSec);
                else if (aid == AidDramaticLysis4)
                    RemoveIconByTargetOrId(IconDramaticLysis, cast.TargetEntityId, nowSec);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                var tid = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                bool isStack;
                switch (iconId)
                {
                    case IconFourthWallFusion1:
                    case IconFourthWallFusion2:
                        isStack = true;
                        break;
                    case IconVisceralBurst:
                    case IconDramaticLysis:
                        isStack = false;
                        break;
                    default:
                        return;
                }
                if (_iconCount >= MaxIcons)
                    return;
                _icons[_iconCount++] = new IconEntry
                {
                    TargetId = tid,
                    IconId = iconId,
                    Radius = 6f,
                    IsStack = isStack,
                    StartSec = nowSec,
                    EndSec = nowSec + 5f
                };
            }

            private void RemoveIconByTargetOrId(uint iconId, ulong targetEntityId, float nowSec)
            {
                if (targetEntityId != 0UL)
                {
                    var removed = false;
                    for (var i = _iconCount - 1; i >= 0; i--)
                    {
                        if (_icons[i].IconId == iconId && _icons[i].TargetId == targetEntityId)
                        {
                            _icons[i] = _icons[--_iconCount];
                            removed = true;
                        }
                    }
                    if (removed)
                    {
                        for (var i = 0; i < _iconCount; i++)
                        {
                            if (_icons[i].IconId == iconId && _icons[i].EndSec > nowSec + 0.4f)
                                _icons[i].EndSec = nowSec + 0.4f;
                        }
                        return;
                    }
                }
                for (var i = _iconCount - 1; i >= 0; i--)
                {
                    if (_icons[i].IconId == iconId)
                        _icons[i] = _icons[--_iconCount];
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _castCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.5f)
                        _casts[i] = _casts[--_castCount];
                }
                for (var i = _iconCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _icons[i].EndSec + 0.5f)
                        _icons[i] = _icons[--_iconCount];
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var rottingMask = _curtainCall.GetActiveRottingMask(in world);
                var selfSlot = world.PlayerSlot;
                var arenaBounds = world.Arena.ToArenaBounds();

                for (var i = 0; i < _castCount; i++)
                {
                    ref readonly var c = ref _casts[i];
                    if (c.ActionId == AidRaptorKnuckles2)
                    {
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Knockback,
                            OriginXZ = c.Origin,
                            DistanceYalms = 30f,
                            IsRadial = true,
                            ImmuneCanNegate = true,
                            StartSec = c.StartSec,
                            EndSec = c.EndSec,
                            TargetPartyMask = PartyBitMask.All8
                        });
                        continue;
                    }

                    var snapStart = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                    if (c.ActionId == AidRavenousReach1 && !rottingMask.IsEmpty)
                    {
                        // During Curtain Call, Rotting Flesh (4763) players MUST soak Ravenous Reach (46237) to cleanse into Cell Shedding (46252).
                        var avoidMask = PartyBitMask.All8 & ~rottingMask;
                        sink.SubmitHazard(HazardSpec.Cone(
                            c.Origin, c.Facing, c.Param1, c.Param2, snapStart, c.EndSec,
                            id: c.ActionId, targetPartyMask: avoidMask, actionId: c.ActionId));

                        if (selfSlot >= 0 && rottingMask.Has(selfSlot))
                        {
                            var myIdx = 0;
                            for (var s = 0; s < selfSlot; s++)
                            {
                                if (rottingMask.Has(s))
                                    myIdx++;
                            }
                            var (angDeg, dist) = (myIdx & 3) switch
                            {
                                0 => (-45f, 12f),
                                1 => (-15f, 13.5f),
                                2 => (15f, 13.5f),
                                _ => (45f, 12f)
                            };
                            var dir = MechanicsMath.DirectionFromFacing(c.Facing + (angDeg * MathF.PI / 180f));
                            var rawSpot = c.Origin + (dir * dist);
                            var soakSpot = arenaBounds.IsUnbounded
                                ? rawSpot
                                : arenaBounds.ClampInside(rawSpot, applyPlayerInset: true, extraMargin: 0.5f);
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.SoakDisk,
                                TargetXZ = soakSpot,
                                RadiusYalms = 1.5f,
                                TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                                Weight = 5.5f,
                                StartSec = world.NowSec,
                                EndSec = c.EndSec,
                                IsMandatory = true
                            });
                        }
                        continue;
                    }

                    HazardSpec h = c.Shape switch
                    {
                        HazardShape.Donut => HazardSpec.Donut(c.Origin, c.Param2, c.Param1, snapStart, c.EndSec, id: c.ActionId, actionId: c.ActionId),
                        HazardShape.Cone => HazardSpec.Cone(c.Origin, c.Facing, c.Param1, c.Param2, snapStart, c.EndSec, id: c.ActionId, actionId: c.ActionId),
                        HazardShape.Rect => HazardSpec.Rect(c.Origin, c.Facing, c.Param1, c.Param2, snapStart, c.EndSec, id: c.ActionId, actionId: c.ActionId),
                        _ => HazardSpec.Circle(c.Origin, c.Param1, snapStart, c.EndSec, id: c.ActionId, actionId: c.ActionId)
                    };
                    sink.SubmitHazard(in h);
                }

                Span<ulong> stackIds = stackalloc ulong[8];
                Span<Vector2> stackPos = stackalloc Vector2[8];
                Span<PartyPosition> stackRoles = stackalloc PartyPosition[8];
                Span<float> stackStarts = stackalloc float[8];
                Span<float> stackEnds = stackalloc float[8];
                var stackCount = 0;
                var stackRadius = 6f;
                var stackActionId = AidFourthWallFusion1;
                for (var i = 0; i < _iconCount; i++)
                {
                    ref readonly var ic = ref _icons[i];
                    if (!world.TryFindActor(ic.TargetId, out var target) || target.IsDead)
                        continue;
                    if (ic.IsStack)
                    {
                        if (stackCount < 8)
                        {
                            stackIds[stackCount] = ic.TargetId;
                            stackPos[stackCount] = target.PosXZ;
                            stackRoles[stackCount] = target.PartyPosition;
                            stackStarts[stackCount] = ic.StartSec;
                            stackEnds[stackCount] = ic.EndSec;
                            stackRadius = ic.Radius;
                            stackActionId = ic.IconId == IconFourthWallFusion2 ? AidFourthWallFusion2 : AidFourthWallFusion1;
                            stackCount++;
                        }
                    }
                    else
                    {
                        var isSelf = ic.TargetId == world.Player.EntityId;
                        var iconSnapStart = MathF.Max(world.NowSec, ic.EndSec - 0.35f);
                        sink.SubmitHazard(HazardSpec.Circle(
                            target.PosXZ, ic.Radius, iconSnapStart, ic.EndSec,
                            isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: ic.TargetId, id: ic.IconId,
                            actionId: ic.IconId == IconVisceralBurst ? AidVisceralBurst : AidDramaticLysis4));
                        if (ic.IconId == IconVisceralBurst && isSelf)
                        {
                            sink.SubmitCombatHint(new CombatHintSpec
                            {
                                Kind = CombatHintKind.TankBuster,
                                TargetEntityId = ic.TargetId,
                                ActionOrStatusId = AidVisceralBurst,
                                TriggerAtSec = ic.EndSec,
                                Severity = 4,
                                HintCode = "m12s_p1_visceral_burst"
                            });
                        }
                    }
                }
                if (stackCount > 0)
                {
                    EmitStackTargets(
                        in world,
                        sink,
                        stackIds,
                        stackPos,
                        stackRoles,
                        stackStarts,
                        stackEnds,
                        stackCount,
                        stackRadius,
                        stackActionId,
                        stackActionId,
                        PartyBitMask.Empty,
                        isMandatory: true,
                        weight: 4f);
                }
            }
        }

        private sealed class P1BurstComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidBurstPortal = 0x1EBF29u;
            private const uint AidBurst = 46239u;
            private const int MaxBursts = 16;

            private readonly Vector2[] _origins = new Vector2[MaxBursts];
            private readonly float[] _endSec = new float[MaxBursts];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidBurst);

            public override void Reset() => _count = 0;

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidBurstPortal)
                    return;
                var state = ((uint)param1 << 16) | param2;
                if (state != 0x00100020u && state != 0x00010002u)
                    return;
                if (_count >= MaxBursts)
                    return;
                _origins[_count] = actor.PosXZ;
                _endSec[_count] = nowSec + 2.2f;
                _count++;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBurst)
                    _count = 0;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _endSec[i] + 0.3f)
                    {
                        _count--;
                        _origins[i] = _origins[_count];
                        _endSec[i] = _endSec[_count];
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    var snapStart = MathF.Max(world.NowSec, _endSec[i] - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(_origins[i], 12f, snapStart, _endSec[i], id: AidBurst ^ unchecked((uint)(i + 1)), actionId: AidBurst));
                }
            }
        }

        private sealed class P1MortalSlayerComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidPurpleOrb = 0x4B00u;
            private const uint OidGreenOrb = 0x4B01u;
            private const uint AidMortalSlayer0 = 46229u;
            private const uint AidMortalSlayer1 = 46230u;
            private const uint AidMortalSlayer2 = 46232u;
            private const uint SidPoisonVuln = 3935u;
            private const int MaxOrbs = 16;

            private struct OrbEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public bool IsPurple;
                public bool IsLeft;
                public bool Baited;
            }

            private readonly OrbEntry[] _orbs = new OrbEntry[MaxOrbs];
            private int _orbCount;
            private float _activationSec;
            private bool _active;
            private sbyte _purpleLeft = -1;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMortalSlayer0);
                sink.RegisterOwnedActionId(AidMortalSlayer1);
                sink.RegisterOwnedActionId(AidMortalSlayer2);
            }

            public override void Reset()
            {
                _orbCount = 0;
                _active = false;
                _activationSec = 0f;
                _purpleLeft = -1;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidMortalSlayer0)
                    return;
                _orbCount = 0;
                _active = true;
                _purpleLeft = -1;
                _activationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 11.7f;
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidPurpleOrb && actor.DataId != OidGreenOrb)
                    return;
                if (_orbCount >= MaxOrbs)
                    return;
                var isPurple = actor.DataId == OidPurpleOrb;
                var isLeft = actor.PosXZ.X < ArenaCenterXZ.X;
                if (isPurple && _purpleLeft < 0)
                    _purpleLeft = isLeft ? (sbyte)1 : (sbyte)0;
                _orbs[_orbCount++] = new OrbEntry
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    IsPurple = isPurple,
                    IsLeft = isLeft,
                    Baited = false
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidMortalSlayer1 && cast.ActionId != AidMortalSlayer2)
                    return;
                if (nowSec >= _activationSec - 0.5f)
                    _activationSec = nowSec + 3.0f;
                var isPurple = cast.ActionId == AidMortalSlayer2;
                for (var i = 0; i < _orbCount; i++)
                {
                    if (_orbs[i].EntityId == caster.EntityId && !_orbs[i].Baited)
                    {
                        _orbs[i].Baited = true;
                        return;
                    }
                }
                var castPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var bestIdx = -1;
                var bestDistSq = 16f;
                for (var i = 0; i < _orbCount; i++)
                {
                    if (_orbs[i].Baited || _orbs[i].IsPurple != isPurple)
                        continue;
                    var d = Vector2.DistanceSquared(_orbs[i].PosXZ, castPos);
                    if (d < bestDistSq)
                    {
                        bestDistSq = d;
                        bestIdx = i;
                    }
                }
                if (bestIdx >= 0)
                    _orbs[bestIdx].Baited = true;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;
                var anyUnbaited = false;
                for (var i = 0; i < _orbCount; i++)
                {
                    if (_orbs[i].Baited)
                        continue;
                    if (world.TryFindActor(_orbs[i].EntityId, out var orbActor))
                        _orbs[i].PosXZ = orbActor.PosXZ;
                    anyUnbaited = true;
                }
                if (_orbCount > 0 && !anyUnbaited)
                    _active = false;
                if (world.NowSec > _activationSec + 15f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var endSec = MathF.Max(_activationSec, world.NowSec + 0.5f);
                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;
                var selfHasVuln = world.HasStatus(selfId, SidPoisonVuln);

                // Find next unbaited left and right orbs (wave-front conga line).
                var leftOrbIdx = -1;
                var rightOrbIdx = -1;
                for (var i = 0; i < _orbCount; i++)
                {
                    ref readonly var orb = ref _orbs[i];
                    if (orb.Baited)
                        continue;
                    if (orb.IsLeft && leftOrbIdx < 0)
                        leftOrbIdx = i;
                    else if (!orb.IsLeft && rightOrbIdx < 0)
                        rightOrbIdx = i;

                    if (!TryFindClosestPartyMember(in world, orb.PosXZ, 0UL, farthest: false, out var closest))
                        continue;
                    var isSelf = closest.EntityId == selfId;
                    var orbSnapStart = MathF.Max(world.NowSec, endSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        closest.PosXZ, 6f, orbSnapStart, endSec,
                        isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: closest.EntityId,
                        id: (orb.IsPurple ? AidMortalSlayer2 : AidMortalSlayer1) ^ ((uint)i << 20),
                        dangerWeight: 3.5f,
                        actionId: orb.IsPurple ? AidMortalSlayer2 : AidMortalSlayer1));
                }

                if (selfHasVuln)
                {
                    if (_purpleLeft >= 0)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.Mitigation,
                            TargetEntityId = selfId,
                            ActionOrStatusId = SidPoisonVuln,
                            TriggerAtSec = endSec,
                            Severity = 3,
                            HintCode = "m12s_p1_mortal_slayer_vuln"
                        });
                    }

                    // Players with PoisonVuln must step back toward center and never re-bait an orb.
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = ArenaCenterXZ,
                        RadiusYalms = 3.5f,
                        TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                        Weight = 2.5f,
                        StartSec = world.NowSec,
                        EndSec = endSec,
                        IsMandatory = false
                    });
                    return;
                }

                // Assign conga-line baiters: Tanks -> Purple orbs; non-tanks without PoisonVuln -> Green orbs (LP1 West / LP2 East).
                var msOpt = Module.ActiveStrategy.GetOption("p1.mortal_slayer", "std_line");
                var selfPos = world.Player.PartyPosition;
                var selfIsLp1 = selfPos == PartyPosition.None
                    ? world.Player.PosXZ.X < ArenaCenterXZ.X
                    : (ChoreographyParsing.Group1Mask & selfPos.ToMask()) != PartyPositionMask.None;
                var targetOrbIdx = -1;

                if (world.Player.Role == JobRole.Tank)
                {
                    if (leftOrbIdx >= 0 && _orbs[leftOrbIdx].IsPurple && (selfPos == PartyPosition.MT || rightOrbIdx < 0 || !_orbs[rightOrbIdx].IsPurple))
                        targetOrbIdx = leftOrbIdx;
                    else if (rightOrbIdx >= 0 && _orbs[rightOrbIdx].IsPurple)
                        targetOrbIdx = rightOrbIdx;
                }
                else
                {
                    var sideIdx = selfIsLp1 ? leftOrbIdx : rightOrbIdx;
                    if (sideIdx >= 0 && !_orbs[sideIdx].IsPurple)
                    {
                        var bestRank = int.MaxValue;
                        ulong bestBaiterId = 0UL;
                        for (var p = 0; p < world.Party.Length; p++)
                        {
                            ref readonly var m = ref world.Party[p];
                            if (m.EntityId == 0UL || m.IsDead || m.Role == JobRole.Tank || world.HasStatus(m.EntityId, SidPoisonVuln))
                                continue;
                            var mLp1 = m.PartyPosition == PartyPosition.None
                                ? m.PosXZ.X < ArenaCenterXZ.X
                                : (ChoreographyParsing.Group1Mask & m.PartyPosition.ToMask()) != PartyPositionMask.None;
                            if (mLp1 != selfIsLp1)
                                continue;
                            var rank = GetMortalSlayerBaitRank(m.PartyPosition, msOpt);
                            if (rank < bestRank)
                            {
                                bestRank = rank;
                                bestBaiterId = m.EntityId;
                            }
                        }
                        if (bestBaiterId == selfId)
                            targetOrbIdx = sideIdx;
                    }
                }

                if (targetOrbIdx >= 0)
                {
                    var orbPos = _orbs[targetOrbIdx].PosXZ;
                    var toCenter = ArenaCenterXZ - orbPos;
                    var len = toCenter.Length();
                    var baitAnchor = len > 0.5f ? orbPos + ((toCenter / len) * 2.5f) : orbPos;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = baitAnchor,
                        RadiusYalms = 2f,
                        TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                        Weight = 3.5f,
                        StartSec = world.NowSec,
                        EndSec = endSec,
                        IsMandatory = false
                    });
                }
            }

            private static int GetMortalSlayerBaitRank(PartyPosition pos, string option)
            {
                if (string.Equals(option, "jp_role_line", StringComparison.OrdinalIgnoreCase))
                {
                    return pos switch
                    {
                        PartyPosition.H1 or PartyPosition.H2 => 0,
                        PartyPosition.D1 or PartyPosition.D2 => 1,
                        PartyPosition.D3 or PartyPosition.D4 => 2,
                        _ => 3
                    };
                }
                if (string.Equals(option, "cn_moogle_line", StringComparison.OrdinalIgnoreCase))
                {
                    return pos switch
                    {
                        PartyPosition.H1 or PartyPosition.H2 => 0,
                        PartyPosition.D3 or PartyPosition.D4 => 1,
                        PartyPosition.D1 or PartyPosition.D2 => 2,
                        _ => 3
                    };
                }
                return pos switch
                {
                    PartyPosition.D1 or PartyPosition.D2 => 0,
                    PartyPosition.D3 or PartyPosition.D4 => 1,
                    PartyPosition.H1 or PartyPosition.H2 => 2,
                    _ => 3
                };
            }
        }

        private sealed class P1GrotesquerieAct1Component(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SidBurstingGrotesquerie = 4761u;
            private const uint SidSharedGrotesquerie = 4762u;
            private const uint SidDirectedGrotesquerie = 4976u;
            private const uint SidGenDirection = 3558u;

            private const uint AidDramaticLysis0 = 46250u;
            private const uint AidFourthWallFusion0 = 46254u;
            private const uint AidHemorrhagicProjection0 = 46255u;
            private const uint AidHemorrhagicProjection1 = 46315u;
            private const uint AidHemorrhagicProjection2 = 47394u;

            private const ushort ForwardDir = 0x40C;
            private const ushort LeftDir = 0x40F;
            private const float ShowThresholdSec = 6f;

            private readonly float[] _burstExpiry = new float[8];
            private readonly ulong[] _sharedTargetIds = new ulong[2];
            private readonly float[] _sharedExpiries = new float[2];
            private int _sharedCount;
            private readonly ushort[] _dirExtra = new ushort[8];
            private readonly float[] _directedExpiry = new float[8];
            private readonly ulong[] _slotEntity = new ulong[8];

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHemorrhagicProjection0);
                sink.RegisterOwnedActionId(AidHemorrhagicProjection1);
                sink.RegisterOwnedActionId(AidHemorrhagicProjection2);
            }

            public override void Reset()
            {
                for (var i = 0; i < 8; i++)
                {
                    _burstExpiry[i] = 0f;
                    _dirExtra[i] = 0;
                    _directedExpiry[i] = 0f;
                    _slotEntity[i] = 0UL;
                }
                _sharedTargetIds[0] = 0UL;
                _sharedTargetIds[1] = 0UL;
                _sharedExpiries[0] = 0f;
                _sharedExpiries[1] = 0f;
                _sharedCount = 0;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot < 8u)
                    _slotEntity[slot] = actor.EntityId;

                if (status.StatusId == SidBurstingGrotesquerie && (uint)slot < 8u)
                    _burstExpiry[slot] = nowSec + MathF.Max(0.5f, status.RemainingSec);
                else if (status.StatusId == SidSharedGrotesquerie && actor.EntityId != 0UL)
                {
                    var exp = nowSec + MathF.Max(0.5f, status.RemainingSec);
                    for (var i = 0; i < _sharedCount; i++)
                    {
                        if (_sharedTargetIds[i] == actor.EntityId)
                        {
                            _sharedExpiries[i] = exp;
                            return;
                        }
                    }
                    if (_sharedCount < _sharedTargetIds.Length)
                    {
                        _sharedTargetIds[_sharedCount] = actor.EntityId;
                        _sharedExpiries[_sharedCount] = exp;
                        _sharedCount++;
                    }
                }
                else if (status.StatusId == SidGenDirection && status.ExtraParam >= ForwardDir && status.ExtraParam <= LeftDir && (uint)slot < 8u)
                    _dirExtra[slot] = status.ExtraParam;
                else if (status.StatusId == SidDirectedGrotesquerie && (uint)slot < 8u)
                    _directedExpiry[slot] = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if (status.StatusId == SidBurstingGrotesquerie && (uint)slot < 8u)
                    _burstExpiry[slot] = 0f;
                else if (status.StatusId == SidSharedGrotesquerie)
                {
                    for (var i = _sharedCount - 1; i >= 0; i--)
                    {
                        if (_sharedTargetIds[i] == actor.EntityId)
                        {
                            _sharedCount--;
                            _sharedTargetIds[i] = _sharedTargetIds[_sharedCount];
                            _sharedExpiries[i] = _sharedExpiries[_sharedCount];
                        }
                    }
                }
                else if (status.StatusId == SidGenDirection && (uint)slot < 8u)
                    _dirExtra[slot] = 0;
                else if (status.StatusId == SidDirectedGrotesquerie && (uint)slot < 8u)
                    _directedExpiry[slot] = 0f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidDramaticLysis0)
                {
                    for (var i = 0; i < 8; i++)
                    {
                        if (_slotEntity[i] == cast.TargetEntityId)
                            _burstExpiry[i] = 0f;
                    }
                }
                else if (cast.ActionId == AidFourthWallFusion0)
                {
                    if (cast.TargetEntityId != 0UL)
                    {
                        for (var i = _sharedCount - 1; i >= 0; i--)
                        {
                            if (_sharedTargetIds[i] == cast.TargetEntityId)
                            {
                                _sharedCount--;
                                _sharedTargetIds[i] = _sharedTargetIds[_sharedCount];
                                _sharedExpiries[i] = _sharedExpiries[_sharedCount];
                            }
                        }
                    }
                    else
                    {
                        _sharedCount = 0;
                    }
                }
                else if (cast.ActionId == AidHemorrhagicProjection0 || cast.ActionId == AidHemorrhagicProjection1 || cast.ActionId == AidHemorrhagicProjection2)
                {
                    var matched = false;
                    var tid = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.EntityId;
                    if (tid != 0UL)
                    {
                        for (var i = 0; i < 8; i++)
                        {
                            if (_slotEntity[i] == tid)
                            {
                                _dirExtra[i] = 0;
                                _directedExpiry[i] = 0f;
                                matched = true;
                            }
                        }
                    }
                    if (!matched)
                    {
                        for (var i = 0; i < 8; i++)
                        {
                            if (_directedExpiry[i] > nowSec + 0.35f)
                                _directedExpiry[i] = nowSec + 0.35f;
                        }
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var activeBurstMask = PartyBitMask.Empty;
                for (var i = 0; i < 8; i++)
                {
                    var exp = _burstExpiry[i];
                    if (exp <= 0f)
                        continue;
                    var rem = exp - world.NowSec;
                    if (rem <= 0f || rem > ShowThresholdSec)
                        continue;
                    if (!world.TryGetPartyMember(i, out var m) || m.IsDead)
                        continue;
                    activeBurstMask = activeBurstMask.With(i);
                    var isSelf = m.EntityId == world.Player.EntityId;
                    var burstSnapStart = MathF.Max(world.NowSec, exp - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        m.PosXZ, 6f, burstSnapStart, exp,
                        isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: m.EntityId, id: AidDramaticLysis0 ^ (uint)i, actionId: AidDramaticLysis0));
                }

                if (_sharedCount > 0)
                {
                    Span<ulong> sIds = stackalloc ulong[2];
                    Span<Vector2> sPos = stackalloc Vector2[2];
                    Span<PartyPosition> sRoles = stackalloc PartyPosition[2];
                    Span<float> sStarts = stackalloc float[2];
                    Span<float> sEnds = stackalloc float[2];
                    var validCount = 0;
                    for (var i = 0; i < _sharedCount; i++)
                    {
                        var rem = _sharedExpiries[i] - world.NowSec;
                        if (rem <= 0f || rem > ShowThresholdSec)
                            continue;
                        if (!world.TryFindActor(_sharedTargetIds[i], out var st) || st.IsDead)
                            continue;
                        sIds[validCount] = st.EntityId;
                        sPos[validCount] = st.PosXZ;
                        sRoles[validCount] = st.PartyPosition;
                        sStarts[validCount] = world.NowSec;
                        sEnds[validCount] = _sharedExpiries[i];
                        validCount++;
                    }
                    if (validCount > 0)
                    {
                        EmitStackTargets(
                            in world,
                            sink,
                            sIds,
                            sPos,
                            sRoles,
                            sStarts,
                            sEnds,
                            validCount,
                            6f,
                            AidFourthWallFusion0,
                            AidFourthWallFusion0,
                            activeBurstMask,
                            isMandatory: true,
                            weight: 4.5f);
                    }
                }

                for (var i = 0; i < 8; i++)
                {
                    var exp = _directedExpiry[i];
                    var extra = _dirExtra[i];
                    if (exp <= 0f || extra < ForwardDir || extra > LeftDir)
                        continue;
                    var rem = exp - world.NowSec;
                    if (rem <= 0f || rem > ShowThresholdSec)
                        continue;
                    if (!world.TryGetPartyMember(i, out var m) || m.IsDead)
                        continue;
                    var offsetRad = (extra - ForwardDir) * (-MathF.PI * 0.5f);
                    var facing = WrapAngle(m.FacingRad + offsetRad);
                    var isSelf = m.EntityId == world.Player.EntityId;
                    var coneSnapStart = MathF.Max(world.NowSec, exp - 0.35f);
                    sink.SubmitHazard(HazardSpec.Cone(
                        m.PosXZ, facing, 60f, 15f * MathF.PI / 180f, coneSnapStart, exp,
                        isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: m.EntityId, id: AidHemorrhagicProjection0 ^ (uint)i, actionId: AidHemorrhagicProjection0));

                    if (isSelf)
                    {
                        var toOut = m.PosXZ - ArenaCenterXZ;
                        var outwardRad = toOut.LengthSquared() > 0.25f
                            ? MathF.Atan2(toOut.X, toOut.Y)
                            : (world.HasPrimaryBoss ? MechanicsMath.FacingBetween(world.PrimaryBoss.PosXZ, m.PosXZ) : 0f);
                        var desiredPlayerFacing = WrapAngle(outwardRad - offsetRad);
                        sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                        {
                            CenterAngleRad = WrapAngle(desiredPlayerFacing + MathF.PI),
                            HalfAngleRad = MathF.PI - (30f * MathF.PI / 180f),
                            ActivateAtSec = exp,
                            ExpireAtSec = MathF.Max(exp + 0.25f, world.NowSec + 0.25f),
                            IsReturnStun = false
                        });
                    }
                }
            }
        }

        private sealed class P1CruelCoilAndConstrictorComponent : EncounterComponent
        {
            private readonly M12SLindwurmModule _script;

            public P1CruelCoilAndConstrictorComponent(M12SLindwurmModule module) : base(module)
            {
                _script = module;
            }
            private const uint OidBloodVessel = 0x4AFFu;
            private const uint AidSkinsplitter0 = 46268u;
            private const uint AidSkinsplitterEnd = 46269u;
            private const uint AidConstrictor3 = 46274u;
            private const uint SidBondsOfFleshBeta = 4754u;
            private const uint SidUnbreakableFleshBeta = 4755u;

            private bool _coilActive;
            private float _openingDirRad;
            private int _rotationCount;
            private bool _act2Active;
            private float _constrictorEndSec;
            private bool _constrictorActive;
            private readonly float[] _betaExpiry = new float[8];
            private readonly bool[] _unbreakableBeta = new bool[8];

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSkinsplitter0);
                sink.RegisterOwnedActionId(AidSkinsplitterEnd);
                sink.RegisterOwnedActionId(AidConstrictor3);
            }

            public override void Reset()
            {
                _coilActive = false;
                _openingDirRad = 0f;
                _rotationCount = 0;
                _act2Active = false;
                _constrictorActive = false;
                _constrictorEndSec = 0f;
                for (var i = 0; i < 8; i++)
                {
                    _betaExpiry[i] = 0f;
                    _unbreakableBeta[i] = false;
                }
                _script.ClearAllArenaModifiersSynced();
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                if (status.StatusId == SidBondsOfFleshBeta)
                    _betaExpiry[slot] = nowSec + MathF.Max(0.5f, status.RemainingSec);
                else if (status.StatusId == SidUnbreakableFleshBeta)
                    _unbreakableBeta[slot] = true;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                if (status.StatusId == SidBondsOfFleshBeta)
                    _betaExpiry[slot] = 0f;
                else if (status.StatusId == SidUnbreakableFleshBeta)
                    _unbreakableBeta[slot] = false;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x0A)
                {
                    if (mapEffect.State == 0x00010001u)
                        _coilActive = false;
                    else if (mapEffect.State == 0x00040004u)
                        _coilActive = true;
                }
                if (mapEffect.Index >= 0x02 && mapEffect.Index <= 0x09 && mapEffect.State == 0x00010001u)
                {
                    _coilActive = true;
                    _openingDirRad = (mapEffect.Index - 0x02) * (-MathF.PI * 0.25f);
                    if (_act2Active)
                    {
                        _rotationCount++;
                        if (_rotationCount >= 6 && !_constrictorActive)
                        {
                            _coilActive = false;
                            _constrictorActive = true;
                            _constrictorEndSec = mapEffect.ObservedAtSec + 3f;
                        }
                    }
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidConstrictor3)
                {
                    _coilActive = false;
                    _constrictorActive = true;
                    _constrictorEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.0f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSkinsplitter0)
                {
                    _coilActive = false;
                }
                else if (cast.ActionId == AidSkinsplitterEnd)
                {
                    _coilActive = false;
                    if (_act2Active && !_constrictorActive)
                    {
                        _constrictorActive = true;
                        _constrictorEndSec = nowSec + 1.1f;
                    }
                }
                else if (cast.ActionId == AidConstrictor3)
                {
                    _coilActive = false;
                    _constrictorActive = false;
                    _script.ClearAllArenaModifiersSynced();
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var hasVessels = false;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == OidBloodVessel &&
                        !a.IsDead &&
                        (a.RenderFlags & 0x800u) == 0u &&
                        (a.RenderFlags & 0x4000u) == 0u &&
                        (a.PosXZ - ArenaCenterXZ).LengthSquared() <= 900f)
                    {
                        hasVessels = true;
                        break;
                    }
                }
                if (hasVessels && !_act2Active)
                    _rotationCount = 0;
                _act2Active = hasVessels;
                if (_constrictorActive && world.NowSec > _constrictorEndSec + 0.5f)
                    _constrictorActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_coilActive && !_constrictorActive)
                {
                    sink.SubmitHazard(HazardSpec.Donut(ArenaCenterXZ, 8.75f, 14.25f, world.NowSec, world.NowSec + 1.5f, id: AidSkinsplitter0, actionId: AidSkinsplitter0));
                }
                if (_constrictorActive)
                {
                    var constrictorEnd = MathF.Max(_constrictorEndSec, world.NowSec + 0.3f);
                    var constrictorStart = MathF.Max(world.NowSec, constrictorEnd - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(ArenaCenterXZ, 13f, constrictorStart, constrictorEnd, id: AidConstrictor3, actionId: AidConstrictor3));
                }

                var pSlot = world.PlayerSlot;
                if ((uint)pSlot < 8u)
                {
                    var rem = _betaExpiry[pSlot] - world.NowSec;
                    if (_betaExpiry[pSlot] > 0f && rem > 0f && rem < 2.5f)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = ArenaCenterXZ,
                            RadiusYalms = 1.5f,
                            StartSec = world.NowSec,
                            EndSec = _betaExpiry[pSlot],
                            IsMandatory = true,
                            Weight = 2f,
                            TargetPartyMask = PartyBitMask.FromSlot(pSlot)
                        });
                    }
                    else if (_unbreakableBeta[pSlot] && _coilActive)
                    {
                        var dir = MechanicsMath.DirectionFromFacing(_openingDirRad);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = ArenaCenterXZ + dir * 7.25f,
                            RadiusYalms = 1.75f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 2f,
                            IsMandatory = true,
                            Weight = 2f,
                            TargetPartyMask = PartyBitMask.FromSlot(pSlot)
                        });
                    }
                }
            }
        }

        private sealed class P1GrotesquerieAct2TowersComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidBloodVessel = 0x4AFFu;
            private const uint AidRoilingMass0 = 46259u;
            private const uint AidRoilingMass1 = 46263u;
            private const uint SidBondsOfFleshAlpha = 4752u;
            private const uint SidBondsOfFleshBeta = 4754u;
            private const uint SidFirstInLine = 3004u;
            private const uint SidSecondInLine = 3005u;
            private const uint SidThirdInLine = 3006u;
            private const uint SidFourthInLine = 3451u;
            private const uint SidPoisonVuln = 3935u;

            private readonly ulong[] _vesselIds = new ulong[8];
            private readonly Vector2[] _vesselPos = new Vector2[8];
            private readonly bool[] _soaked = new bool[8];
            private int _nextSpawn;

            private readonly sbyte[] _alphaBeta = new sbyte[8];
            private readonly byte[] _linePos = new byte[8];
            private readonly sbyte[] _assignedTower = new sbyte[8];

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRoilingMass0);
                sink.RegisterOwnedActionId(AidRoilingMass1);
            }

            public override void Reset()
            {
                _nextSpawn = 0;
                for (var i = 0; i < 8; i++)
                {
                    _vesselIds[i] = 0UL;
                    _vesselPos[i] = Vector2.Zero;
                    _soaked[i] = false;
                    _alphaBeta[i] = -1;
                    _linePos[i] = 0;
                    _assignedTower[i] = -1;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                switch (status.StatusId)
                {
                    case SidBondsOfFleshAlpha: _alphaBeta[slot] = 1; break;
                    case SidBondsOfFleshBeta: _alphaBeta[slot] = 0; break;
                    case SidFirstInLine: _linePos[slot] = 1; break;
                    case SidSecondInLine: _linePos[slot] = 2; break;
                    case SidThirdInLine: _linePos[slot] = 3; break;
                    case SidFourthInLine: _linePos[slot] = 4; break;
                    case SidPoisonVuln: _assignedTower[slot] = -1; return;
                    default: return;
                }
                if (_alphaBeta[slot] >= 0 && _linePos[slot] > 0)
                {
                    var baseIdx = _alphaBeta[slot] == 1 ? 0 : 4;
                    _assignedTower[slot] = _linePos[slot] switch
                    {
                        1 => (sbyte)(baseIdx + 2),
                        2 => (sbyte)(baseIdx + 3),
                        3 => (sbyte)(baseIdx + 0),
                        4 => (sbyte)(baseIdx + 1),
                        _ => (sbyte)-1
                    };
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                if (status.StatusId == SidBondsOfFleshAlpha || status.StatusId == SidBondsOfFleshBeta)
                    _alphaBeta[slot] = -1;
                else if (status.StatusId == SidFirstInLine || status.StatusId == SidSecondInLine ||
                         status.StatusId == SidThirdInLine || status.StatusId == SidFourthInLine)
                    _linePos[slot] = 0;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidRoilingMass0 && cast.ActionId != AidRoilingMass1)
                    return;
                var pos = caster.PosXZ;
                for (var i = 0; i < _nextSpawn; i++)
                {
                    if ((_vesselPos[i] - pos).LengthSquared() <= 1f)
                    {
                        _soaked[i] = true;
                        break;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var prevSpawn = _nextSpawn;
                var anyVessel = false;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidBloodVessel)
                        continue;
                    if (a.IsDead || (a.RenderFlags & 0x800u) != 0u || (a.RenderFlags & 0x4000u) != 0u || (a.PosXZ - ArenaCenterXZ).LengthSquared() > 900f)
                        continue;
                    anyVessel = true;
                    var tracked = false;
                    for (var j = 0; j < _nextSpawn; j++)
                    {
                        if (_vesselIds[j] == a.EntityId)
                        {
                            _vesselPos[j] = a.PosXZ;
                            tracked = true;
                            break;
                        }
                    }
                    if (!tracked && _nextSpawn < 8)
                    {
                        _vesselIds[_nextSpawn] = a.EntityId;
                        _vesselPos[_nextSpawn] = a.PosXZ;
                        _soaked[_nextSpawn] = false;
                        _nextSpawn++;
                    }
                }
                // Deterministically sort same-tick vessel batch according to strategy (std_lp / jp_pair_swap / cn_lp_side).
                if (_nextSpawn - prevSpawn > 1)
                {
                    var rmOpt = Module.ActiveStrategy.GetOption("p2.roiling_mass", "std_lp");
                    var isCnLpSide = string.Equals(rmOpt, "cn_lp_side", StringComparison.OrdinalIgnoreCase);
                    var preferCw = Module.ActiveStrategy.PreferClockwise && !string.Equals(rmOpt, "jp_pair_swap", StringComparison.OrdinalIgnoreCase);
                    for (var i = prevSpawn + 1; i < _nextSpawn; i++)
                    {
                        var kId = _vesselIds[i];
                        var kPos = _vesselPos[i];
                        var kSoak = _soaked[i];
                        var kKey = isCnLpSide
                            ? ((kPos.X < ArenaCenterXZ.X ? 0f : 1000f) + kPos.Y)
                            : MechanicsMath.ClockwiseAngleAround(ArenaCenterXZ, MechanicsMath.TrueNorthXZ, kPos);
                        var j = i - 1;
                        while (j >= prevSpawn)
                        {
                            var jKey = isCnLpSide
                                ? ((_vesselPos[j].X < ArenaCenterXZ.X ? 0f : 1000f) + _vesselPos[j].Y)
                                : MechanicsMath.ClockwiseAngleAround(ArenaCenterXZ, MechanicsMath.TrueNorthXZ, _vesselPos[j]);
                            var move = (isCnLpSide || preferCw) ? jKey > kKey : jKey < kKey;
                            if (!move)
                                break;
                            _vesselIds[j + 1] = _vesselIds[j];
                            _vesselPos[j + 1] = _vesselPos[j];
                            _soaked[j + 1] = _soaked[j];
                            j--;
                        }
                        _vesselIds[j + 1] = kId;
                        _vesselPos[j + 1] = kPos;
                        _soaked[j + 1] = kSoak;
                    }
                }
                if (!anyVessel && _nextSpawn > 0)
                {
                    _nextSpawn = 0;
                    for (var i = 0; i < 8; i++)
                    {
                        _vesselIds[i] = 0UL;
                        _soaked[i] = false;
                        _assignedTower[i] = -1;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var pSlot = world.PlayerSlot;
                if ((uint)pSlot >= 8u || _nextSpawn == 0)
                    return;

                var myTower = _assignedTower[pSlot];
                for (var i = 0; i < _nextSpawn; i++)
                {
                    if (_soaked[i])
                        continue;
                    if (i == myTower)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = _vesselPos[i],
                            RadiusYalms = 3f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 5f,
                            IsMandatory = true,
                            Weight = 2f,
                            TargetPartyMask = PartyBitMask.FromSlot(pSlot)
                        });
                    }
                    else
                    {
                        var towerEnd = world.NowSec + 5f;
                        var towerSnapStart = MathF.Max(world.NowSec, towerEnd - 0.35f);
                        sink.SubmitHazard(HazardSpec.Circle(
                            _vesselPos[i], 3f, towerSnapStart, towerEnd,
                            id: i < 4 ? AidRoilingMass0 : AidRoilingMass1,
                            targetPartyMask: PartyBitMask.FromSlot(pSlot),
                            actionId: i < 4 ? AidRoilingMass0 : AidRoilingMass1));
                    }
                }
            }
        }

        private sealed class P1GrotesquerieAct3Component : EncounterComponent
        {
            private readonly M12SLindwurmModule _script;

            public P1GrotesquerieAct3Component(M12SLindwurmModule module) : base(module)
            {
                _script = module;
            }
            private const uint AidGrandEntrance1 = 46241u;
            private const uint AidGrandEntrance2 = 46242u;
            private const uint AidBringDownTheHouse0 = 46244u;
            private const uint AidBringDownTheHouse1 = 46245u;
            private const uint AidBringDownTheHouse2 = 46246u;
            private const uint AidFeralFission = 48649u;
            private const uint AidDramaticLysis1 = 46256u;
            private const uint SidGenDirection = 3558u;
            private const uint SidMitoticPhase = 4764u;

            private const ushort DirNorth = 1078;
            private const ushort DirEast = 1079;
            private const ushort DirSouth = 1080;
            private const ushort DirWest = 1081;

            private byte _pattern; // 0=unknown, 1=cardinal safe, 2=intercardinal safe
            private byte _phase;   // 0=normal, 1=disconnected, 2=partially connected
            private bool _showAoes;
            private float _aoeEndSec;
            private readonly ushort[] _dir = new ushort[8];
            private readonly float[] _mitoticExpiry = new float[8];

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFeralFission);
            }

            public override void Reset()
            {
                _pattern = 0;
                _phase = 0;
                _showAoes = false;
                _aoeEndSec = 0f;
                for (var i = 0; i < 8; i++)
                {
                    _dir[i] = 0;
                    _mitoticExpiry[i] = 0f;
                }
                _script.ClearAllArenaModifiersSynced();
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                if (status.StatusId == SidGenDirection && status.ExtraParam >= DirNorth && status.ExtraParam <= DirWest)
                    _dir[slot] = status.ExtraParam;
                else if (status.StatusId == SidMitoticPhase)
                    _mitoticExpiry[slot] = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                if (status.StatusId == SidGenDirection)
                    _dir[slot] = 0;
                else if (status.StatusId == SidMitoticPhase)
                    _mitoticExpiry[slot] = 0f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_pattern == 0)
                {
                    if (cast.ActionId == AidGrandEntrance1)
                    {
                        _pattern = 1;
                        QueueAoes(nowSec);
                    }
                    else if (cast.ActionId == AidGrandEntrance2)
                    {
                        _pattern = 2;
                        QueueAoes(nowSec);
                    }
                }
                if (cast.ActionId == AidFeralFission && _pattern != 0)
                    QueueAoes(nowSec);
                if (cast.ActionId == AidBringDownTheHouse0 || cast.ActionId == AidBringDownTheHouse1 || cast.ActionId == AidBringDownTheHouse2)
                    _showAoes = false;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0)
                    return;
                switch (mapEffect.State)
                {
                    case 0x02000100u:
                    case 0x00020001u:
                        if (_pattern != 0)
                        {
                            _phase = 1;
                            UpdateBounds();
                        }
                        break;
                    case 0x08000400u:
                    case 0x00200010u:
                        if (_pattern != 0)
                        {
                            _phase = 2;
                            UpdateBounds();
                        }
                        break;
                    case 0x00080004u:
                    case 0x10000004u:
                        _pattern = 0;
                        _phase = 0;
                        _showAoes = false;
                        _script.ClearAllArenaModifiersSynced();
                        break;
                }
            }

            private void QueueAoes(float nowSec)
            {
                if (_phase != 0)
                    return;
                _showAoes = true;
                _aoeEndSec = nowSec + 10f;
            }

            private void UpdateBounds()
            {
                if (_phase == 1)
                {
                    if (_pattern == 1)
                    {
                        var bounds = M12sArenaRuleTransformer.BuildP1ArenaBounds(phase: 1, pattern: 1);
                        _script.ClearAllArenaModifiersSynced(ModIdP1SplitP1Pattern1);
                        _script.SetArenaModifierSynced(ModIdP1SplitP1Pattern1, ModPrioP1SplitP1Pattern1, ArenaModifierOp.ReplaceOuter, in bounds);
                    }
                    else if (_pattern == 2)
                    {
                        var bounds = M12sArenaRuleTransformer.BuildP1ArenaBounds(phase: 1, pattern: 2);
                        _script.ClearAllArenaModifiersSynced(ModIdP1SplitP1Pattern2);
                        _script.SetArenaModifierSynced(ModIdP1SplitP1Pattern2, ModPrioP1SplitP1Pattern2, ArenaModifierOp.ReplaceOuter, in bounds);
                    }
                }
                else if (_phase == 2)
                {
                    if (_pattern == 1)
                    {
                        var bounds = M12sArenaRuleTransformer.BuildP1ArenaBounds(phase: 2, pattern: 1);
                        _script.ClearAllArenaModifiersSynced(ModIdP1SplitP2Pattern1);
                        _script.SetArenaModifierSynced(ModIdP1SplitP2Pattern1, ModPrioP1SplitP2Pattern1, ArenaModifierOp.ReplaceOuter, in bounds);
                    }
                    else if (_pattern == 2)
                    {
                        var bounds = M12sArenaRuleTransformer.BuildP1ArenaBounds(phase: 2, pattern: 2);
                        _script.ClearAllArenaModifiersSynced(ModIdP1SplitP2Pattern2);
                        _script.SetArenaModifierSynced(ModIdP1SplitP2Pattern2, ModPrioP1SplitP2Pattern2, ArenaModifierOp.ReplaceOuter, in bounds);
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_showAoes && world.NowSec < _aoeEndSec)
                {
                    var fissureSnapStart = MathF.Max(world.NowSec, _aoeEndSec - 0.35f);
                    if (_pattern == 1)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 95f), 0f, 10f, 10f, fissureSnapStart, _aoeEndSec, id: AidFeralFission ^ 1u, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(85f, 85f), 0f, 10f, 10f, fissureSnapStart, _aoeEndSec, id: AidFeralFission ^ 2u, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(115f, 85f), 0f, 10f, 10f, fissureSnapStart, _aoeEndSec, id: AidFeralFission ^ 3u, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(85f, 105f), 0f, 10f, 10f, fissureSnapStart, _aoeEndSec, id: AidFeralFission ^ 4u, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(115f, 105f), 0f, 10f, 10f, fissureSnapStart, _aoeEndSec, id: AidFeralFission ^ 5u, actionId: AidFeralFission));
                    }
                    else if (_pattern == 2)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 85f), 0f, 10f, 10f, fissureSnapStart, _aoeEndSec, id: AidFeralFission ^ 1u, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 95f), 0f, 10f, 10f, fissureSnapStart, _aoeEndSec, id: AidFeralFission ^ 2u, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 105f), 0f, 10f, 10f, fissureSnapStart, _aoeEndSec, id: AidFeralFission ^ 3u, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(85f, 95f), 0f, 10f, 5f, fissureSnapStart, _aoeEndSec, id: AidFeralFission ^ 4u, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(115f, 95f), 0f, 10f, 5f, fissureSnapStart, _aoeEndSec, id: AidFeralFission ^ 5u, actionId: AidFeralFission));
                    }
                }

                for (var i = 0; i < 8; i++)
                {
                    var rem = _mitoticExpiry[i] - world.NowSec;
                    if (_mitoticExpiry[i] > 0f && rem > 0f && rem < 3f && world.TryGetPartyMember(i, out var m) && !m.IsDead)
                    {
                        var isSelf = m.EntityId == world.Player.EntityId;
                        var mitoticSnapStart = MathF.Max(world.NowSec, _mitoticExpiry[i] - 0.35f);
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ, 9f, mitoticSnapStart, _mitoticExpiry[i],
                            isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: m.EntityId, id: AidDramaticLysis1 ^ unchecked((uint)(i + 1)), actionId: AidDramaticLysis1));
                    }
                }

                var pSlot = world.PlayerSlot;
                if (_pattern != 0 && (uint)pSlot < 8u && _dir[pSlot] != 0)
                {
                    var isSupport = IsSupportRole(world.Player.Role);
                    var safe = GetSafeSpot(_pattern, _dir[pSlot], isSupport);
                    if (safe != Vector2.Zero)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = safe,
                            RadiusYalms = 1.5f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 4f,
                            Weight = 1.5f,
                            TargetPartyMask = PartyBitMask.FromSlot(pSlot)
                        });
                    }
                }
            }

            private static Vector2 GetSafeSpot(byte pattern, ushort dir, bool isSupport)
            {
                // Exact opposite corners of each 10x10 safe tile (>= 1y inside tile edges, 11.31y diagonal > 9y MitoticPhase).
                if (pattern == 1)
                {
                    return dir switch
                    {
                        DirSouth => isSupport ? new Vector2(96f, 86f) : new Vector2(104f, 94f),
                        DirNorth => isSupport ? new Vector2(96f, 106f) : new Vector2(104f, 114f),
                        DirWest => isSupport ? new Vector2(111f, 104f) : new Vector2(119f, 96f),
                        DirEast => isSupport ? new Vector2(81f, 104f) : new Vector2(89f, 96f),
                        _ => Vector2.Zero
                    };
                }
                return dir switch
                {
                    DirSouth => isSupport ? new Vector2(111f, 94f) : new Vector2(119f, 86f),
                    DirNorth => isSupport ? new Vector2(81f, 114f) : new Vector2(89f, 106f),
                    DirWest => isSupport ? new Vector2(111f, 114f) : new Vector2(119f, 106f),
                    DirEast => isSupport ? new Vector2(81f, 94f) : new Vector2(89f, 86f),
                    _ => Vector2.Zero
                };
            }
        }

        private sealed class P1SplitAndVenomousScourgeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidDragon = 0x4AFCu;
            private const uint AidMetamitosis1 = 47395u;
            private const uint AidSplitScourge1 = 46251u;
            private const uint AidVenomousScourge = 46248u;
            private const int MaxDragons = 4;

            private readonly ulong[] _dragonIds = new ulong[MaxDragons];
            private readonly Vector2[] _dragonPos = new Vector2[MaxDragons];
            private readonly float[] _dragonEnd = new float[MaxDragons];
            private int _dragonCount;
            private bool _armed;
            private float _venomousEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMetamitosis1);
                sink.RegisterOwnedActionId(AidSplitScourge1);
                sink.RegisterOwnedActionId(AidVenomousScourge);
            }

            public override void Reset()
            {
                _dragonCount = 0;
                _armed = false;
                _venomousEndSec = 0f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMetamitosis1)
                {
                    _armed = true;
                }
                else if (cast.ActionId == AidSplitScourge1)
                {
                    _dragonCount = 0;
                    _armed = false;
                    if (_venomousEndSec <= 0f)
                        _venomousEndSec = nowSec + 2.4f;
                }
                else if (cast.ActionId == AidVenomousScourge)
                {
                    _venomousEndSec = 0f;
                }
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (!_armed || actor.DataId != OidDragon || timelineId != 0x11D3u)
                    return;
                if (_dragonCount >= MaxDragons)
                    return;
                _dragonIds[_dragonCount] = actor.EntityId;
                _dragonPos[_dragonCount] = actor.PosXZ;
                _dragonEnd[_dragonCount] = nowSec + 7.4f;
                _dragonCount++;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < _dragonCount; i++)
                {
                    if (world.TryFindActor(_dragonIds[i], out var d))
                        _dragonPos[i] = d.PosXZ;
                }
                if (_venomousEndSec > 0f && world.NowSec > _venomousEndSec + 1f)
                    _venomousEndSec = 0f;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _dragonCount; i++)
                {
                    if (!TryFindClosestPartyMember(in world, _dragonPos[i], 0UL, farthest: false, out var closest))
                        continue;
                    var dir = closest.PosXZ - _dragonPos[i];
                    var facing = MathF.Atan2(dir.X, dir.Y);
                    var dragonEnd = MathF.Max(_dragonEnd[i], world.NowSec + 0.5f);
                    var dragonSnapStart = MathF.Max(world.NowSec, dragonEnd - 0.35f);
                    sink.SubmitHazard(HazardSpec.Rect(_dragonPos[i], facing, 60f, 5f, dragonSnapStart, dragonEnd, id: AidSplitScourge1 ^ unchecked((uint)(i + 1)), actionId: AidSplitScourge1));
                }

                if (_venomousEndSec > world.NowSec)
                {
                    var venSnapStart = MathF.Max(world.NowSec, _venomousEndSec - 0.35f);
                    Span<int> slots = stackalloc int[8];
                    Span<float> xs = stackalloc float[8];
                    var count = 0;
                    for (var i = 0; i < world.Party.Length && count < 8; i++)
                    {
                        ref readonly var m = ref world.Party[i];
                        if (m.EntityId == 0UL || m.IsDead)
                            continue;
                        var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                        slots[count] = slot;
                        xs[count] = m.PosXZ.X;
                        count++;
                    }
                    // Insertion sort by X ascending (zero alloc)
                    for (var i = 1; i < count; i++)
                    {
                        var ks = slots[i];
                        var kx = xs[i];
                        var j = i - 1;
                        while (j >= 0 && xs[j] > kx)
                        {
                            slots[j + 1] = slots[j];
                            xs[j + 1] = xs[j];
                            j--;
                        }
                        slots[j + 1] = ks;
                        xs[j + 1] = kx;
                    }
                    for (var i = 0; i < count && i < 3; i++)
                    {
                        if (xs[i] < ArenaCenterXZ.X && world.TryGetPartyMember(slots[i], out var w))
                            sink.SubmitHazard(HazardSpec.Circle(w.PosXZ, 5f, venSnapStart, _venomousEndSec,
                                w.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: w.EntityId, id: AidVenomousScourge ^ unchecked((uint)(slots[i] + 1)), actionId: AidVenomousScourge));
                    }
                    for (var i = count - 1; i >= 0 && i >= count - 3; i--)
                    {
                        if (xs[i] > ArenaCenterXZ.X && world.TryGetPartyMember(slots[i], out var e))
                            sink.SubmitHazard(HazardSpec.Circle(e.PosXZ, 5f, venSnapStart, _venomousEndSec,
                                e.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: e.EntityId, id: AidVenomousScourge ^ unchecked((uint)(slots[i] + 9)), actionId: AidVenomousScourge));
                    }
                }
            }
        }

        private sealed class P1CurtainCallAndSlaughtershedComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SidRottingFlesh = 4763u;
            private const uint SidBondsOfFleshAlpha = 4752u;
            private const uint SidUnbreakableFleshAlpha = 4753u;

            private const uint AidCellShedding = 46252u;
            private const uint AidSerpWE = 46283u;
            private const uint AidSerpEW = 46285u;
            private const uint AidSerp2 = 47548u;
            private const uint AidRaptorWE = 46284u;
            private const uint AidRaptorEW = 46286u;
            private const uint AidRaptor2 = 47559u;

            private const uint IconChains = 657u;
            private const uint TetherChains = 366u;

            private const float FirstDelaySec = 15f;
            private const float SecondDelaySec = 17f;
            private const float PreviewSec = 8f;

            private static readonly Vector2 SerpWest = new(90f, 85f);
            private static readonly Vector2 SerpEast = new(110f, 85f);
            private static readonly Vector2 KbWest = new(82f, 89f);
            private static readonly Vector2 KbEast = new(118f, 89f);

            private struct TetherPair
            {
                public ulong SourceId;
                public ulong TargetId;
            }

            private readonly float[] _rottingExpiry = new float[8];
            private readonly bool[] _bondsAlpha = new bool[8];
            private readonly bool[] _unbreakableAlpha = new bool[8];
            private readonly TetherPair[] _tethers = new TetherPair[8];
            private int _tetherCount;
            private float _chainActivationSec;

            private readonly Vector2[] _serpPos = new Vector2[4];
            private readonly float[] _serpEnd = new float[4];
            private int _serpCount;

            private readonly Vector2[] _kbPos = new Vector2[4];
            private readonly float[] _kbEnd = new float[4];
            private int _kbCount;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public PartyBitMask GetActiveRottingMask(in EncounterWorldView world)
            {
                var mask = PartyBitMask.Empty;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if ((uint)slot >= 8u || m.EntityId == 0UL || m.IsDead)
                        continue;
                    if (_rottingExpiry[slot] > world.NowSec || world.HasStatus(m.EntityId, SidRottingFlesh))
                        mask = mask.With(slot);
                }
                return mask;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCellShedding);
                sink.RegisterOwnedActionId(AidSerpWE);
                sink.RegisterOwnedActionId(AidSerpEW);
                sink.RegisterOwnedActionId(AidRaptorWE);
                sink.RegisterOwnedActionId(AidRaptorEW);
                sink.RegisterOwnedHeadmarkerId(IconChains);
                sink.RegisterOwnedTetherId(TetherChains);
            }

            public override void Reset()
            {
                for (var i = 0; i < 8; i++)
                {
                    _rottingExpiry[i] = 0f;
                    _bondsAlpha[i] = false;
                    _unbreakableAlpha[i] = false;
                }
                _chainActivationSec = 0f;
                _tetherCount = 0;
                _serpCount = 0;
                _kbCount = 0;
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherChains || source.EntityId == 0UL || tether.TargetEntityId == 0UL)
                    return;
                for (var i = 0; i < _tetherCount; i++)
                {
                    if (_tethers[i].SourceId == source.EntityId)
                    {
                        _tethers[i].TargetId = tether.TargetEntityId;
                        return;
                    }
                }
                if (_tetherCount < _tethers.Length)
                    _tethers[_tetherCount++] = new TetherPair { SourceId = source.EntityId, TargetId = tether.TargetEntityId };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != TetherChains)
                    return;
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId == source.EntityId || _tethers[i].TargetId == source.EntityId)
                        _tethers[i] = _tethers[--_tetherCount];
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                switch (status.StatusId)
                {
                    case SidRottingFlesh: _rottingExpiry[slot] = nowSec + MathF.Max(0.5f, status.RemainingSec); break;
                    case SidBondsOfFleshAlpha:
                        _bondsAlpha[slot] = true;
                        if (_chainActivationSec <= 0f)
                            _chainActivationSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
                        break;
                    case SidUnbreakableFleshAlpha: _unbreakableAlpha[slot] = true; break;
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                switch (status.StatusId)
                {
                    case SidRottingFlesh: _rottingExpiry[slot] = 0f; break;
                    case SidBondsOfFleshAlpha:
                        _bondsAlpha[slot] = false;
                        var any = false;
                        for (var i = 0; i < 8; i++)
                        {
                            if (_bondsAlpha[i])
                            {
                                any = true;
                                break;
                            }
                        }
                        if (!any)
                            _chainActivationSec = 0f;
                        break;
                    case SidUnbreakableFleshAlpha: _unbreakableAlpha[slot] = false; break;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidSerpWE: QueueTwo(ref _serpCount, _serpPos, _serpEnd, SerpWest, SerpEast, nowSec); break;
                    case AidSerpEW: QueueTwo(ref _serpCount, _serpPos, _serpEnd, SerpEast, SerpWest, nowSec); break;
                    case AidSerp2: RemoveFirst(ref _serpCount, _serpPos, _serpEnd); break;
                    case AidRaptorWE: QueueTwo(ref _kbCount, _kbPos, _kbEnd, KbWest, KbEast, nowSec); break;
                    case AidRaptorEW: QueueTwo(ref _kbCount, _kbPos, _kbEnd, KbEast, KbWest, nowSec); break;
                    case AidRaptor2: RemoveFirst(ref _kbCount, _kbPos, _kbEnd); break;
                }
            }

            private static void QueueTwo(ref int count, Vector2[] pos, float[] end, Vector2 first, Vector2 second, float nowSec)
            {
                if (count + 2 > pos.Length)
                    count = 0;
                pos[count] = first;
                end[count] = nowSec + FirstDelaySec;
                count++;
                pos[count] = second;
                end[count] = nowSec + SecondDelaySec;
                count++;
            }

            private static void RemoveFirst(ref int count, Vector2[] pos, float[] end)
            {
                if (count <= 0)
                    return;
                for (var i = 1; i < count; i++)
                {
                    pos[i - 1] = pos[i];
                    end[i - 1] = end[i];
                }
                count--;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var pSlot = world.PlayerSlot;
                if ((uint)pSlot < 8u && _chainActivationSec > 0f && !_unbreakableAlpha[pSlot])
                {
                    var rem = _chainActivationSec - world.NowSec;
                    if (rem > 0f && rem <= 4f)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = ArenaCenterXZ,
                            RadiusYalms = 2f,
                            StartSec = world.NowSec,
                            EndSec = _chainActivationSec,
                            Weight = 1.5f,
                            TargetPartyMask = PartyBitMask.FromSlot(pSlot)
                        });
                    }
                }

                if ((uint)pSlot < 8u && _unbreakableAlpha[pSlot])
                {
                    // Prefer the actual tethered partner from OnTethered; fall back to opposite-role only if unobserved.
                    var selfId = world.Player.EntityId;
                    ulong realPartnerId = 0UL;
                    for (var t = 0; t < _tetherCount; t++)
                    {
                        if (_tethers[t].SourceId == selfId)
                        {
                            realPartnerId = _tethers[t].TargetId;
                            break;
                        }
                        if (_tethers[t].TargetId == selfId)
                        {
                            realPartnerId = _tethers[t].SourceId;
                            break;
                        }
                    }

                    if (realPartnerId != 0UL && world.TryFindActor(realPartnerId, out var realPartner) && !realPartner.IsDead)
                    {
                        sink.SubmitCoupledBand(new CoupledBandSpec
                        {
                            RuleId = SidUnbreakableFleshAlpha,
                            Kind = CoupledBandKind.PairDistanceBand,
                            PartnerEntityId = realPartner.EntityId,
                            AnchorXZ = realPartner.PosXZ,
                            MinDistanceYalms = 20f,
                            MaxDistanceYalms = 0f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 4f,
                            Weight = 2.5f
                        });
                    }
                    else
                    {
                        var mySupport = IsSupportRole(world.Player.Role);
                        for (var i = 0; i < 8; i++)
                        {
                            if (i == pSlot || !_unbreakableAlpha[i] || !world.TryGetPartyMember(i, out var partner) || partner.IsDead)
                                continue;
                            if (IsSupportRole(partner.Role) == mySupport)
                                continue;
                            sink.SubmitCoupledBand(new CoupledBandSpec
                            {
                                RuleId = SidUnbreakableFleshAlpha,
                                Kind = CoupledBandKind.PairDistanceBand,
                                PartnerEntityId = partner.EntityId,
                                AnchorXZ = partner.PosXZ,
                                MinDistanceYalms = 20f,
                                MaxDistanceYalms = 0f,
                                StartSec = world.NowSec,
                                EndSec = world.NowSec + 4f,
                                Weight = 2f
                            });
                            break;
                        }
                    }
                }

                for (var i = 0; i < 8; i++)
                {
                    if (_rottingExpiry[i] > world.NowSec && world.TryGetPartyMember(i, out var m) && !m.IsDead)
                    {
                        var rotSnapStart = MathF.Max(world.NowSec, _rottingExpiry[i] - 0.35f);
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ, 6f, rotSnapStart, _rottingExpiry[i],
                            m.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: m.EntityId, id: AidCellShedding ^ (uint)i, actionId: AidCellShedding));
                    }
                }

                if (_serpCount > 0)
                {
                    var serpEnd = _serpEnd[0];
                    if (serpEnd > world.NowSec && serpEnd - world.NowSec <= PreviewSec)
                    {
                        var serpSnapStart = MathF.Max(world.NowSec, serpEnd - 0.35f);
                        sink.SubmitHazard(HazardSpec.Rect(_serpPos[0], 0f, 30f, 10f, serpSnapStart, serpEnd, id: AidSerp2 ^ 1u, actionId: AidSerp2));
                    }
                    if (_serpCount > 1)
                    {
                        var nextStart = MathF.Max(serpEnd, world.NowSec);
                        var nextEnd = _serpEnd[1];
                        if (nextEnd > nextStart && nextEnd - world.NowSec <= PreviewSec)
                            sink.SubmitFutureHazard(HazardSpec.Rect(_serpPos[1], 0f, 30f, 10f, nextStart, nextEnd, id: AidSerp2 ^ 2u, actionId: AidSerp2));
                    }
                }

                if (_kbCount > 0)
                {
                    var dt = _kbEnd[0] - world.NowSec;
                    if (dt <= PreviewSec && dt > -0.5f)
                    {
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Knockback,
                            OriginXZ = _kbPos[0],
                            DistanceYalms = 30f,
                            IsRadial = true,
                            ImmuneCanNegate = true,
                            StartSec = world.NowSec,
                            EndSec = MathF.Max(_kbEnd[0], world.NowSec + 0.3f),
                            TargetPartyMask = PartyBitMask.All8
                        });
                    }
                }
            }
        }
    }

    // =========================================================================
    // PHASE 2: M12S2TheLindwurm (Boss 0x4B02)
    // =========================================================================
    private sealed class M12S2TheLindwurmModule : EcsEncounterModule
    {
        private const ushort TagP2SplitA = 10;
        private const ushort TagP2SplitB = 11;
        private const ushort TagP2Restore = 12;

        public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
        public static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public M12S2TheLindwurmModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(DefaultArena);

            // P0 fix: BMR SID 4768 (HotBlooded) is NoMovement, not Pyretic.
            b.StayMoveStatus(SidP2HotBlooded, StatusFactPolarity.NoMovement);

            b.MapEffect(0x21, 0x00800040u, TagP2SplitA);
            b.MapEffect(0x21, 0x02000040u, TagP2SplitB);
            b.MapEffect(0x21, 0x01000001u, TagP2Restore);

            var twinIslandsBounds = M12sArenaRuleTransformer.BuildP2TwinIslandsBounds();
            b.On(MechEventKind.MapEffect, TagP2SplitA)
                .SetArenaModifier(ModIdP2TwinIslands, ModPrioP2TwinIslands, ArenaModifierOp.ReplaceOuter, twinIslandsBounds);
            b.On(MechEventKind.MapEffect, TagP2SplitB)
                .SetArenaModifier(ModIdP2TwinIslands, ModPrioP2TwinIslands, ArenaModifierOp.ReplaceOuter, twinIslandsBounds);
            b.On(MechEventKind.MapEffect, TagP2Restore)
                .ClearArenaModifier(ModIdP2TwinIslands);

            b.CombatHint(CombatHintKind.Raidwide, actionId: 46376u, severity: 3, hintCode: "m12s_p2_arcadia_aflame");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46345u, severity: 3, hintCode: "m12s_p2_idyllic_dream");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46322u, severity: 3, hintCode: "m12s_p2_lindwurms_meteor");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46387u, severity: 3, hintCode: "m12s_p2_arcadian_hell_rw");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46388u, severity: 4, hintCode: "m12s_p2_arcadian_hell_4x");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46389u, severity: 4, hintCode: "m12s_p2_arcadian_hell_8x");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48833u, severity: 4, hintCode: "m12s_p2_arcadian_hell_16x");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46391u, severity: 5, hintCode: "m12s_p2_arcadian_hell_enrage");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 46368u, severity: 4, hintCode: "m12s_p2_double_sobat");

            b.Transformer(new M12sArenaRuleTransformer());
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
            ActivatePersistentComponent(new P2SimpleAoesAndTankbustersComponent(this));
            ActivatePersistentComponent(new P2Replication1Component(this));
            ActivatePersistentComponent(new P2Replication2Component(this));
            ActivatePersistentComponent(new P2BloodManaComponent(this));
            var idyllicArena = ActivatePersistentComponent(new P2IdyllicDreamArenaAndStoredAoesComponent(this));
            ActivatePersistentComponent(new P2IdyllicDreamMechanicsComponent(this, idyllicArena));
        }

        private sealed class P2SimpleAoesAndTankbustersComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidSnakingKick = 46375u;
            private const uint AidDoubleSobatBuster1 = 46369u;
            private const uint AidDoubleSobatBuster2 = 46370u;
            private const uint AidDoubleSobatBuster3 = 46371u;
            private const uint AidDoubleSobatBuster4 = 46372u;
            private const uint AidDoubleSobatRepeat = 46373u;
            private const uint AidEsotericFinisher = 46374u;
            private const uint AidLindwurmsStoneIII = 46327u;
            private const uint IconDoubleSobat = 598u;
            private const int MaxCasts = 16;

            private struct CastEntry
            {
                public ulong CasterId;
                public uint ActionId;
                public HazardShape Shape;
                public Vector2 Origin;
                public float Facing;
                public float Param1;
                public float Param2;
                public float StartSec;
                public float EndSec;
            }

            private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
            private int _castCount;
            private ulong _sobatTargetId;
            private float _sobatEndSec;
            private bool _esotericPending;
            private float _esotericEndSec;
            private float _esotericFutureStartSec;
            private float _esotericFutureEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSnakingKick);
                sink.RegisterOwnedActionId(AidDoubleSobatBuster1);
                sink.RegisterOwnedActionId(AidDoubleSobatBuster2);
                sink.RegisterOwnedActionId(AidDoubleSobatBuster3);
                sink.RegisterOwnedActionId(AidDoubleSobatBuster4);
                sink.RegisterOwnedActionId(AidDoubleSobatRepeat);
                sink.RegisterOwnedActionId(AidEsotericFinisher);
                sink.RegisterOwnedActionId(AidLindwurmsStoneIII);
                sink.RegisterOwnedHeadmarkerId(IconDoubleSobat);
            }

            public override void Reset()
            {
                _castCount = 0;
                _sobatTargetId = 0UL;
                _sobatEndSec = 0f;
                _esotericPending = false;
                _esotericEndSec = 0f;
                _esotericFutureStartSec = 0f;
                _esotericFutureEndSec = 0f;
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconDoubleSobat)
                {
                    _sobatTargetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                    _sobatEndSec = nowSec + 5.6f;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                HazardShape shape;
                float p1;
                float p2 = 0f;
                switch (cast.ActionId)
                {
                    case AidSnakingKick:
                    case AidDoubleSobatRepeat:
                        shape = HazardShape.Cone; p1 = 40f; p2 = MathF.PI * 0.5f; break;
                    case AidLindwurmsStoneIII:
                        shape = HazardShape.Circle; p1 = 4f; break;
                    default:
                        return;
                }
                if (_castCount >= MaxCasts)
                    return;
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.5f;
                _casts[_castCount++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    Shape = shape,
                    Origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Facing = cast.RotationRad,
                    Param1 = p1,
                    Param2 = p2,
                    StartSec = nowSec,
                    EndSec = castEnd
                };
                if (cast.ActionId == AidDoubleSobatRepeat)
                {
                    _esotericFutureStartSec = castEnd;
                    _esotericFutureEndSec = castEnd + 2.8f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                for (var i = _castCount - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                        _casts[i] = _casts[--_castCount];
                }
                if (cast.ActionId == AidDoubleSobatRepeat)
                {
                    _esotericPending = true;
                    _esotericEndSec = nowSec + 3.2f;
                    _esotericFutureStartSec = 0f;
                    _esotericFutureEndSec = 0f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidDoubleSobatBuster1:
                    case AidDoubleSobatBuster2:
                    case AidDoubleSobatBuster3:
                    case AidDoubleSobatBuster4:
                        _sobatTargetId = 0UL;
                        _sobatEndSec = 0f;
                        break;
                    case AidEsotericFinisher:
                        _esotericPending = false;
                        _esotericEndSec = 0f;
                        _esotericFutureStartSec = 0f;
                        _esotericFutureEndSec = 0f;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _castCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.5f)
                        _casts[i] = _casts[--_castCount];
                }
                if (_sobatTargetId != 0UL && world.NowSec > _sobatEndSec + 0.5f)
                    _sobatTargetId = 0UL;
                if (_esotericPending && world.NowSec > _esotericEndSec + 1f)
                    _esotericPending = false;
                if (_esotericFutureEndSec > 0f && world.NowSec > _esotericFutureEndSec + 1f)
                {
                    _esotericFutureStartSec = 0f;
                    _esotericFutureEndSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _castCount; i++)
                {
                    ref readonly var c = ref _casts[i];
                    var snapStart = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                    var castId = c.ActionId ^ ((uint)(i + 1) << 20);
                    var h = c.Shape == HazardShape.Cone
                        ? HazardSpec.Cone(c.Origin, c.Facing, c.Param1, c.Param2, snapStart, c.EndSec, id: castId, actionId: c.ActionId)
                        : HazardSpec.Circle(c.Origin, c.Param1, snapStart, c.EndSec, id: castId, actionId: c.ActionId);
                    sink.SubmitHazard(in h);
                }

                if (_sobatTargetId != 0UL && world.HasPrimaryBoss && world.TryFindActor(_sobatTargetId, out var bt))
                {
                    var d = bt.PosXZ - world.PrimaryBoss.PosXZ;
                    var facing = MathF.Atan2(d.X, d.Y);
                    var sobatEnd = MathF.Max(_sobatEndSec, world.NowSec + 0.3f);
                    var sobatSnapStart = MathF.Max(world.NowSec, sobatEnd - 0.35f);
                    sink.SubmitHazard(HazardSpec.Cone(
                        world.PrimaryBoss.PosXZ, facing, 40f, MathF.PI * 0.5f,
                        sobatSnapStart, sobatEnd,
                        HazardCertainty.AllyOwnedDynamic, ownerEntityId: _sobatTargetId, id: AidDoubleSobatBuster1, actionId: AidDoubleSobatBuster1));
                }

                if (_esotericPending || _esotericFutureEndSec > world.NowSec)
                {
                    var isFuture = !_esotericPending;
                    var end = isFuture ? _esotericFutureEndSec : MathF.Max(_esotericEndSec, world.NowSec + 0.3f);
                    var start = isFuture ? _esotericFutureStartSec : MathF.Max(world.NowSec, end - 0.35f);
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        ref readonly var m = ref world.Party[i];
                        if (m.EntityId == 0UL || m.IsDead || m.Role != JobRole.Tank)
                            continue;
                        var isSelf = m.EntityId == world.Player.EntityId;
                        var spec = HazardSpec.Circle(
                            m.PosXZ, 10f, start, end,
                            isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: m.EntityId, id: AidEsotericFinisher ^ ((uint)i << 20), dangerWeight: 4.0f, actionId: AidEsotericFinisher);
                        if (isFuture)
                            sink.SubmitFutureHazard(in spec);
                        else
                            sink.SubmitHazard(in spec);
                        if (isSelf && !isFuture)
                        {
                            sink.SubmitCombatHint(new CombatHintSpec
                            {
                                Kind = CombatHintKind.TankBuster,
                                TargetEntityId = m.EntityId,
                                ActionOrStatusId = AidEsotericFinisher,
                                TriggerAtSec = end,
                                Severity = 4,
                                HintCode = "m12s_p2_esoteric_finisher"
                            });
                        }
                    }
                }
            }
        }

        private sealed class P2Replication1Component(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidDash = 46297u;
            private const uint AidWingedScourgeV = 46298u;
            private const uint AidWingedScourgeH = 46299u;
            private const uint AidTopTierSlamCast = 46301u;
            private const uint AidTopTierSlamStack = 46302u;
            private const uint AidMightyMagicCast = 46303u;
            private const uint AidMightyMagicSpread = 46304u;
            private const uint AidWingedScourge = 46300u;
            private const uint SidFireVuln = 2937u;
            private const uint SidDarkVuln = 3323u;

            private const float BaitSwitchHysteresisYalms = 2.0f;
            private const float BaitLockBeforeResolveSec = 1.6f;

            private struct BaitCaster
            {
                public ulong EntityId;
                public Vector2 Origin;
                public bool IsStack;
                public float EndSec;
                public ulong LockedTarget1;
                public ulong LockedTarget2;
            }

            private readonly BaitCaster[] _firstBaits = new BaitCaster[4];
            private int _firstCount;
            private readonly BaitCaster[] _secondBaits = new BaitCaster[8];
            private int _secondCount;

            private struct WingCastEntry
            {
                public ulong CasterId;
                public Vector2 Origin;
                public float FacingRad;
                public float EndSec;
            }

            private readonly ulong[] _coneCloneIds = new ulong[4];
            private int _coneCloneCount;
            private readonly Vector2[] _coneOrigins = new Vector2[4];
            private readonly float[] _coneEndSec = new float[4];
            private int _coneOriginCount;
            private float _coneOrientationRad;
            private readonly WingCastEntry[] _wingCasts = new WingCastEntry[8];
            private int _wingCastCount;

            private readonly ulong[] _elemCloneIds = new ulong[4];
            private readonly bool[] _elemCloneIsStack = new bool[4];
            private int _elemCloneCount;

            private PartyBitMask _fireVulnMask;
            private PartyBitMask _darkVulnMask;
            private int _numFireFirst;
            private int _numDarkFirst;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidDash);
                sink.RegisterOwnedActionId(AidWingedScourgeV);
                sink.RegisterOwnedActionId(AidWingedScourgeH);
                sink.RegisterOwnedActionId(AidWingedScourge);
                sink.RegisterOwnedActionId(AidTopTierSlamCast);
                sink.RegisterOwnedActionId(AidTopTierSlamStack);
                sink.RegisterOwnedActionId(AidMightyMagicCast);
                sink.RegisterOwnedActionId(AidMightyMagicSpread);
            }

            public override void Reset()
            {
                _firstCount = 0;
                _secondCount = 0;
                _coneCloneCount = 0;
                _coneOriginCount = 0;
                _wingCastCount = 0;
                _elemCloneCount = 0;
                _coneOrientationRad = 0f;
                _fireVulnMask = PartyBitMask.Empty;
                _darkVulnMask = PartyBitMask.Empty;
                _numFireFirst = 0;
                _numDarkFirst = 0;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                if (status.StatusId == SidFireVuln)
                    _fireVulnMask = _fireVulnMask.With(slot);
                else if (status.StatusId == SidDarkVuln)
                    _darkVulnMask = _darkVulnMask.With(slot);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                if (status.StatusId == SidFireVuln)
                    _fireVulnMask = _fireVulnMask.Without(slot);
                else if (status.StatusId == SidDarkVuln)
                    _darkVulnMask = _darkVulnMask.Without(slot);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidTopTierSlamCast:
                    case AidMightyMagicCast:
                        var isStack = cast.ActionId == AidTopTierSlamCast;
                        var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.7f) + (isStack ? 0.5f : 1.5f);
                        var isWave2 = _secondCount > 0 || _numFireFirst > 0 || _numDarkFirst > 0;
                        if (isWave2)
                        {
                            UpsertBait(_secondBaits, ref _secondCount, caster.EntityId, caster.PosXZ, isStack, endSec);
                        }
                        else
                        {
                            UpsertBait(_firstBaits, ref _firstCount, caster.EntityId, caster.PosXZ, isStack, endSec);
                            if (_elemCloneCount < _elemCloneIds.Length)
                            {
                                _elemCloneIds[_elemCloneCount] = caster.EntityId;
                                _elemCloneIsStack[_elemCloneCount] = isStack;
                                _elemCloneCount++;
                            }
                        }
                        break;

                    case AidWingedScourgeV:
                    case AidWingedScourgeH:
                        _coneOrientationRad = cast.ActionId == AidWingedScourgeV ? 0f : MathF.PI * 0.5f;
                        if (_coneCloneCount < _coneCloneIds.Length)
                            _coneCloneIds[_coneCloneCount++] = caster.EntityId;
                        break;

                    case AidWingedScourge:
                        // Real 46300 casts supersede predicted dash cones to prevent duplicate hazards.
                        _coneOriginCount = 0;
                        if (_wingCastCount < _wingCasts.Length)
                        {
                            _wingCasts[_wingCastCount++] = new WingCastEntry
                            {
                                CasterId = caster.EntityId,
                                Origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                                FacingRad = cast.RotationRad,
                                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.0f
                            };
                        }
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWingedScourge)
                    return;
                for (var i = _wingCastCount - 1; i >= 0; i--)
                {
                    if (_wingCasts[i].CasterId == caster.EntityId)
                        _wingCasts[i] = _wingCasts[--_wingCastCount];
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidTopTierSlamStack:
                        RemoveByCasterOrStackFlag(_firstBaits, ref _firstCount, caster.EntityId, isStack: true, nowSec);
                        RemoveByCasterOrStackFlag(_secondBaits, ref _secondCount, caster.EntityId, isStack: true, nowSec);
                        _numFireFirst++;
                        break;

                    case AidMightyMagicSpread:
                        RemoveByCasterOrStackFlag(_firstBaits, ref _firstCount, caster.EntityId, isStack: false, nowSec);
                        RemoveByCasterOrStackFlag(_secondBaits, ref _secondCount, caster.EntityId, isStack: false, nowSec);
                        _numDarkFirst++;
                        break;

                    case AidWingedScourge:
                        _coneOriginCount = 0;
                        for (var i = _wingCastCount - 1; i >= 0; i--)
                        {
                            if (_wingCasts[i].CasterId == caster.EntityId)
                                _wingCasts[i] = _wingCasts[--_wingCastCount];
                        }
                        break;

                    case AidDash:
                        var dest = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        for (var i = 0; i < _coneCloneCount; i++)
                        {
                            if (_coneCloneIds[i] == caster.EntityId && _coneOriginCount < _coneOrigins.Length)
                            {
                                _coneOrigins[_coneOriginCount] = dest;
                                _coneEndSec[_coneOriginCount] = nowSec + 7.2f;
                                _coneOriginCount++;
                                break;
                            }
                        }
                        for (var i = 0; i < _elemCloneCount; i++)
                        {
                            if (_elemCloneIds[i] == caster.EntityId && _secondCount < _secondBaits.Length)
                            {
                                _secondBaits[_secondCount++] = new BaitCaster
                                {
                                    EntityId = caster.EntityId,
                                    Origin = dest,
                                    IsStack = _elemCloneIsStack[i],
                                    EndSec = nowSec + 10f
                                };
                                break;
                            }
                        }
                        break;
                }
            }

            private static void RemoveByCasterOrStackFlag(BaitCaster[] arr, ref int count, ulong casterId, bool isStack, float nowSec)
            {
                if (casterId != 0UL)
                {
                    var removed = false;
                    for (var i = count - 1; i >= 0; i--)
                    {
                        if (arr[i].IsStack == isStack && arr[i].EntityId == casterId)
                        {
                            arr[i] = arr[--count];
                            removed = true;
                        }
                    }
                    if (removed)
                    {
                        for (var i = 0; i < count; i++)
                        {
                            if (arr[i].IsStack == isStack && arr[i].EndSec > nowSec + 0.4f)
                                arr[i].EndSec = nowSec + 0.4f;
                        }
                        return;
                    }
                }
                for (var i = count - 1; i >= 0; i--)
                {
                    if (arr[i].IsStack == isStack)
                        arr[i] = arr[--count];
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _coneOriginCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _coneEndSec[i] + 0.5f)
                    {
                        _coneOriginCount--;
                        _coneOrigins[i] = _coneOrigins[_coneOriginCount];
                        _coneEndSec[i] = _coneEndSec[_coneOriginCount];
                    }
                }
                for (var i = _wingCastCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _wingCasts[i].EndSec + 0.5f)
                        _wingCasts[i] = _wingCasts[--_wingCastCount];
                }
                for (var i = _firstCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _firstBaits[i].EndSec + 1f)
                        _firstBaits[i] = _firstBaits[--_firstCount];
                }
                for (var i = _secondCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _secondBaits[i].EndSec + 1f)
                        _secondBaits[i] = _secondBaits[--_secondCount];
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                EmitBaitList(in world, sink, _firstBaits, _firstCount, checkVuln: false);
                EmitBaitList(in world, sink, _secondBaits, _secondCount, checkVuln: true);

                var halfAngle = 15f * MathF.PI / 180f;
                if (_wingCastCount > 0)
                {
                    for (var i = 0; i < _wingCastCount; i++)
                    {
                        ref readonly var wc = ref _wingCasts[i];
                        var end = MathF.Max(wc.EndSec, world.NowSec + 0.3f);
                        var snapStart = MathF.Max(world.NowSec, end - 0.35f);
                        sink.SubmitHazard(HazardSpec.Cone(wc.Origin, wc.FacingRad, 50f, halfAngle, snapStart, end, ownerEntityId: wc.CasterId, id: AidWingedScourge ^ (uint)i, actionId: AidWingedScourge));
                    }
                }
                else
                {
                    for (var i = 0; i < _coneOriginCount; i++)
                    {
                        var end = MathF.Max(_coneEndSec[i], world.NowSec + 0.3f);
                        var snapStart = MathF.Max(world.NowSec, end - 0.35f);
                        sink.SubmitHazard(HazardSpec.Cone(_coneOrigins[i], _coneOrientationRad, 50f, halfAngle, snapStart, end, id: AidWingedScourge ^ (uint)(i * 2), actionId: AidWingedScourge));
                        sink.SubmitHazard(HazardSpec.Cone(_coneOrigins[i], _coneOrientationRad + MathF.PI, 50f, halfAngle, snapStart, end, id: AidWingedScourge ^ (uint)((i * 2) + 1), actionId: AidWingedScourge));
                    }
                }
            }

            private static void UpsertBait(BaitCaster[] arr, ref int count, ulong entityId, Vector2 origin, bool isStack, float endSec)
            {
                for (var i = 0; i < count; i++)
                {
                    if (arr[i].EntityId == entityId)
                    {
                        arr[i].Origin = origin;
                        arr[i].IsStack = isStack;
                        arr[i].EndSec = endSec;
                        return;
                    }
                }
                if (count < arr.Length)
                {
                    arr[count++] = new BaitCaster
                    {
                        EntityId = entityId,
                        Origin = origin,
                        IsStack = isStack,
                        EndSec = endSec
                    };
                }
            }

            private static bool ResolveBaitTarget(
                in EncounterWorldView world,
                Vector2 origin,
                ulong excludeId,
                ref ulong lockedId,
                float remainingSec,
                out EncounterActor target)
            {
                if (!TryFindClosestPartyMember(in world, origin, excludeId, farthest: false, out var closest))
                {
                    target = default;
                    return false;
                }

                if (lockedId != 0UL && lockedId != excludeId && world.TryFindActor(lockedId, out var prev) && !prev.IsDead)
                {
                    if (remainingSec <= BaitLockBeforeResolveSec)
                    {
                        target = prev;
                        return true;
                    }
                    var prevDist = Vector2.Distance(prev.PosXZ, origin);
                    var closestDist = Vector2.Distance(closest.PosXZ, origin);
                    if (closest.EntityId == lockedId || closestDist + BaitSwitchHysteresisYalms >= prevDist)
                    {
                        target = prev;
                        return true;
                    }
                }

                lockedId = closest.EntityId;
                target = closest;
                return true;
            }

            private void EmitBaitList(in EncounterWorldView world, IMechanicSink sink, BaitCaster[] baits, int count, bool checkVuln)
            {
                Span<ulong> stackIds = stackalloc ulong[8];
                Span<Vector2> stackPos = stackalloc Vector2[8];
                Span<PartyPosition> stackRoles = stackalloc PartyPosition[8];
                Span<float> stackStarts = stackalloc float[8];
                Span<float> stackEnds = stackalloc float[8];
                var stackCount = 0;
                var forbidden = checkVuln ? _fireVulnMask : PartyBitMask.Empty;
                var spreadBaitersMask = PartyBitMask.Empty;

                for (var i = 0; i < count; i++)
                {
                    ref var b = ref baits[i];
                    if (world.NowSec > b.EndSec + 0.5f)
                        continue;
                    var origin = world.TryFindActor(b.EntityId, out var c) ? c.PosXZ : b.Origin;
                    var end = MathF.Max(b.EndSec, world.NowSec + 0.3f);
                    var remainingSec = b.EndSec - world.NowSec;
                    if (!ResolveBaitTarget(in world, origin, 0UL, ref b.LockedTarget1, remainingSec, out var first))
                        continue;

                    if (b.IsStack)
                    {
                        if (stackCount < 8)
                        {
                            stackIds[stackCount] = first.EntityId;
                            stackPos[stackCount] = first.PosXZ;
                            stackRoles[stackCount] = first.PartyPosition;
                            stackStarts[stackCount] = world.NowSec;
                            stackEnds[stackCount] = end;
                            stackCount++;
                        }
                    }
                    else
                    {
                        var spreadSnapStart = MathF.Max(world.NowSec, end - 0.35f);
                        if (world.TryFindPartySlot(first.EntityId, out var fs))
                            spreadBaitersMask = spreadBaitersMask.With(fs);
                        sink.SubmitHazard(HazardSpec.Circle(
                            first.PosXZ, 5f, spreadSnapStart, end,
                            first.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: first.EntityId, id: AidMightyMagicSpread ^ unchecked((uint)first.EntityId), actionId: AidMightyMagicSpread));
                        if (ResolveBaitTarget(in world, origin, first.EntityId, ref b.LockedTarget2, remainingSec, out var second))
                        {
                            if (world.TryFindPartySlot(second.EntityId, out var ss))
                                spreadBaitersMask = spreadBaitersMask.With(ss);
                            sink.SubmitHazard(HazardSpec.Circle(
                                second.PosXZ, 5f, spreadSnapStart, end,
                                second.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: second.EntityId, id: AidMightyMagicSpread ^ unchecked((uint)second.EntityId), actionId: AidMightyMagicSpread));
                        }
                        // Dark-vuln players in Wave 2 must stay clear of Dark spread clones so non-vuln players bait them.
                        if (checkVuln && world.PlayerSlot >= 0 && _darkVulnMask.Has(world.PlayerSlot))
                        {
                            sink.SubmitHazard(HazardSpec.Circle(
                                origin, 8f, spreadSnapStart, end,
                                HazardCertainty.DeterministicStatic, b.EntityId,
                                AidMightyMagicSpread ^ 0xD000u ^ unchecked((uint)b.EntityId),
                                dangerWeight: 2.2f, targetPartyMask: _darkVulnMask, actionId: AidMightyMagicSpread));
                        }
                    }
                }
                if (stackCount > 0)
                {
                    EmitStackTargets(
                        in world,
                        sink,
                        stackIds,
                        stackPos,
                        stackRoles,
                        stackStarts,
                        stackEnds,
                        stackCount,
                        5f,
                        AidTopTierSlamStack,
                        AidTopTierSlamStack,
                        forbidden | spreadBaitersMask,
                        isMandatory: true,
                        weight: 4f);
                }
            }
        }

        private sealed class P2Replication2Component(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidUnderstudy = 0x4B0Au;
            private const uint OidLindschrat = 0x4B04u;
            private const uint TetherRepCone = 367u;
            private const uint TetherRepSpread = 368u;
            private const uint TetherRepStack = 369u;
            private const uint TetherFixed = 373u;
            private const uint TetherRepBoss = 374u;

            private const uint AidStaging = 46305u;
            private const uint AidFirefallSplashCast = 46307u;
            private const uint AidFirefallSplash = 46308u;
            private const uint AidScaldingWaves = 46309u;
            private const uint AidManaBurstAOE = 46311u;
            private const uint AidHeavySlam = 46312u;
            private const uint AidHemorrhagicProjection = 46315u;
            private const uint AidReenactment = 46316u;
            private const uint AidFirefallSplashReplay = 46317u;
            private const uint AidManaBurstReplay = 48099u;
            private const uint AidHeavySlamReplay = 48733u;
            private const uint AidScaldingWavesReplay = 47329u;
            private const uint AidHemorrhagicProjectionReplay = 47394u;
            private const uint AidNetherwrathNear = 46382u;
            private const uint AidNetherwrathFar = 46383u;
            private const uint AidTimelessSpite = 46384u;
            private const uint AidBloodMana = 46331u;
            private const uint AidIdyllicDream = 46345u;

            private struct CloneEntry
            {
                public ulong ActorId;
                public Vector2 PosXZ;
                public float FacingRad;
                public byte Shape; // 0=none, 1=boss, 2=cone, 3=spread, 4=stack
                public byte Order;
                public ulong TargetId;
            }

            private readonly CloneEntry[] _players = new CloneEntry[8];
            private int _playerCount;
            private readonly CloneEntry[] _wurms = new CloneEntry[8];
            private int _wurmCount;
            private readonly byte[] _shapeBySlot = new byte[8];
            private readonly ulong[] _understudyBySlot = new ulong[8];

            private bool _firefallActive;
            private float _firefallEndSec;
            private Vector2 _scaldingOrigin;
            private float _scaldingEndSec;
            private bool _scaldingActive;
            private bool _manaBurstActive;
            private float _manaBurstEndSec;
            private int _manaBurstHits;
            private readonly ulong[] _manaBurstResolvedIds = new ulong[4];
            private bool _heavySlamTriggered;
            private bool _heavySlamActive;
            private float _heavySlamEndSec;
            private int _heavySlamHits;
            private readonly ulong[] _heavySlamResolvedIds = new ulong[4];
            private bool _coneActive;
            private float _coneEndSec;
            private int _coneHits;
            private readonly ulong[] _coneResolvedIds = new ulong[4];
            private bool _idyllicStarted;

            private struct ReplayEntry
            {
                public Vector2 PosXZ;
                public float FacingRad;
                public byte Shape;
                public float EndSec;
                public bool Resolved;
            }

            private readonly ReplayEntry[] _replays = new ReplayEntry[8];
            private int _replayCount;

            private bool _netherwrathActive;
            private bool _netherwrathFar;
            private float _netherwrathEndSec;
            private int _timelessCasts;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFirefallSplash);
                sink.RegisterOwnedActionId(AidScaldingWaves);
                sink.RegisterOwnedActionId(AidManaBurstAOE);
                sink.RegisterOwnedActionId(AidHeavySlam);
                sink.RegisterOwnedActionId(AidHemorrhagicProjection);
                sink.RegisterOwnedActionId(AidReenactment);
                sink.RegisterOwnedActionId(AidFirefallSplashReplay);
                sink.RegisterOwnedActionId(AidScaldingWavesReplay);
                sink.RegisterOwnedActionId(AidHemorrhagicProjectionReplay);
                sink.RegisterOwnedActionId(AidNetherwrathNear);
                sink.RegisterOwnedActionId(AidNetherwrathFar);
                sink.RegisterOwnedActionId(AidTimelessSpite);
                sink.RegisterOwnedTetherId(TetherFixed);
                sink.RegisterOwnedTetherId(TetherRepBoss);
                sink.RegisterOwnedTetherId(TetherRepCone);
                sink.RegisterOwnedTetherId(TetherRepSpread);
                sink.RegisterOwnedTetherId(TetherRepStack);
            }

            public override void Reset()
            {
                _playerCount = 0;
                _wurmCount = 0;
                for (var i = 0; i < 8; i++)
                {
                    _shapeBySlot[i] = 0;
                    _understudyBySlot[i] = 0UL;
                }
                _firefallActive = false;
                _scaldingActive = false;
                _manaBurstActive = false;
                _manaBurstHits = 0;
                Array.Clear(_manaBurstResolvedIds, 0, _manaBurstResolvedIds.Length);
                _heavySlamTriggered = false;
                _heavySlamActive = false;
                _heavySlamHits = 0;
                Array.Clear(_heavySlamResolvedIds, 0, _heavySlamResolvedIds.Length);
                _coneActive = false;
                _coneHits = 0;
                Array.Clear(_coneResolvedIds, 0, _coneResolvedIds.Length);
                _idyllicStarted = false;
                _replayCount = 0;
                _netherwrathActive = false;
                _timelessCasts = 0;
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (_idyllicStarted)
                    return;
                if (actor.DataId == OidUnderstudy && timelineId == 0x11D2u && _playerCount < 8)
                {
                    _players[_playerCount] = new CloneEntry
                    {
                        ActorId = actor.EntityId,
                        PosXZ = actor.PosXZ,
                        FacingRad = actor.FacingRad,
                        Order = (byte)(_playerCount / 2)
                    };
                    _playerCount++;
                }
                else if (actor.DataId == OidLindschrat && timelineId == 0x1E46u && _wurmCount < 8)
                {
                    _wurms[_wurmCount] = new CloneEntry
                    {
                        ActorId = actor.EntityId,
                        PosXZ = actor.PosXZ,
                        FacingRad = actor.FacingRad,
                        Order = (byte)(_wurmCount / 6)
                    };
                    _wurmCount++;
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (_idyllicStarted)
                    return;
                if (tether.TetherId == TetherFixed)
                {
                    if (source.DataId == OidUnderstudy)
                    {
                        for (var i = 0; i < _playerCount; i++)
                        {
                            if (_players[i].ActorId == source.EntityId)
                            {
                                _players[i].TargetId = tether.TargetEntityId;
                                break;
                            }
                        }
                    }
                    else if (source.DataId == OidLindschrat || source.DataId == OidLindwurmP2)
                    {
                        for (var i = 0; i < _wurmCount; i++)
                        {
                            if (_wurms[i].ActorId == source.EntityId)
                            {
                                _wurms[i].TargetId = tether.TargetEntityId;
                                break;
                            }
                        }
                    }
                    return;
                }

                byte shape = tether.TetherId switch
                {
                    TetherRepBoss => 1,
                    TetherRepCone => 2,
                    TetherRepSpread => 3,
                    TetherRepStack => 4,
                    _ => 0
                };
                if (shape == 0)
                    return;
                var found = false;
                for (var i = 0; i < _wurmCount; i++)
                {
                    if (_wurms[i].ActorId == source.EntityId)
                    {
                        _wurms[i].Shape = shape;
                        _wurms[i].TargetId = tether.TargetEntityId;
                        found = true;
                        break;
                    }
                }
                if (!found && shape == 1 && source.DataId == OidLindwurmP2 && _wurmCount < 8)
                {
                    _wurms[_wurmCount++] = new CloneEntry
                    {
                        ActorId = source.EntityId,
                        PosXZ = source.PosXZ,
                        Shape = 1,
                        TargetId = tether.TargetEntityId
                    };
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidIdyllicDream:
                    case AidBloodMana:
                        _idyllicStarted = true;
                        _replayCount = 0;
                        _scaldingActive = false;
                        break;
                    case AidStaging:
                        if (!_idyllicStarted)
                        {
                            _playerCount = 0;
                            _wurmCount = 0;
                        }
                        break;
                    case AidFirefallSplashCast:
                        _firefallActive = true;
                        _firefallEndSec = nowSec + 5.9f;
                        _scaldingActive = true;
                        _scaldingEndSec = nowSec + 6.2f;
                        _manaBurstActive = true;
                        _manaBurstEndSec = nowSec + 8f;
                        _manaBurstHits = 0;
                        Array.Clear(_manaBurstResolvedIds, 0, _manaBurstResolvedIds.Length);
                        _heavySlamTriggered = false;
                        _heavySlamHits = 0;
                        Array.Clear(_heavySlamResolvedIds, 0, _heavySlamResolvedIds.Length);
                        _coneHits = 0;
                        Array.Clear(_coneResolvedIds, 0, _coneResolvedIds.Length);
                        break;
                    case AidReenactment:
                        if (!_idyllicStarted)
                            BuildReplays((cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 8.2f);
                        break;
                    case AidNetherwrathNear:
                        _netherwrathActive = true;
                        _netherwrathFar = false;
                        _timelessCasts = 0;
                        _netherwrathEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1.2f;
                        break;
                    case AidNetherwrathFar:
                        _netherwrathActive = true;
                        _netherwrathFar = true;
                        _timelessCasts = 0;
                        _netherwrathEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1.2f;
                        break;
                }
            }

            private void BuildReplays(float mechStartSec)
            {
                _replayCount = 0;
                for (var i = 0; i < _playerCount && _replayCount < 8; i++)
                {
                    ref readonly var p = ref _players[i];
                    var shape = p.Shape;
                    if (shape == 0 && p.TargetId != 0UL)
                    {
                        for (var w = 0; w < _wurmCount; w++)
                        {
                            if (_wurms[w].TargetId == p.TargetId && _wurms[w].Shape != 0)
                            {
                                shape = _wurms[w].Shape;
                                break;
                            }
                        }
                    }
                    if (shape == 0)
                        shape = 3;
                    var extraDelay = shape switch { 3 => 1.2f, 2 => 1.9f, 4 => 1.6f, _ => 0f };
                    _replays[_replayCount++] = new ReplayEntry
                    {
                        PosXZ = p.PosXZ,
                        FacingRad = p.FacingRad,
                        Shape = shape,
                        EndSec = mechStartSec + 4f * p.Order + extraDelay,
                        Resolved = false
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidFirefallSplash:
                        _firefallActive = false;
                        _scaldingOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        break;
                    case AidScaldingWaves:
                        _scaldingActive = false;
                        break;
                    case AidManaBurstAOE:
                        if (!_heavySlamTriggered)
                        {
                            _heavySlamTriggered = true;
                            _heavySlamActive = true;
                            _heavySlamEndSec = nowSec + 5.5f;
                            _heavySlamHits = 0;
                            Array.Clear(_heavySlamResolvedIds, 0, _heavySlamResolvedIds.Length);
                            _coneActive = true;
                            _coneEndSec = nowSec + 7.3f;
                            _coneHits = 0;
                            Array.Clear(_coneResolvedIds, 0, _coneResolvedIds.Length);
                        }
                        if (_manaBurstHits < _manaBurstResolvedIds.Length && cast.TargetEntityId != 0UL)
                            _manaBurstResolvedIds[_manaBurstHits] = cast.TargetEntityId;
                        _manaBurstHits++;
                        if (_manaBurstHits >= CountShapeSlots(3, fallback: 3))
                            _manaBurstActive = false;
                        else
                            _manaBurstEndSec = MathF.Min(_manaBurstEndSec, nowSec + 0.35f);
                        break;
                    case AidHeavySlam:
                        if (_heavySlamHits < _heavySlamResolvedIds.Length && cast.TargetEntityId != 0UL)
                            _heavySlamResolvedIds[_heavySlamHits] = cast.TargetEntityId;
                        _heavySlamHits++;
                        if (_heavySlamHits >= CountShapeSlots(4, fallback: 2))
                            _heavySlamActive = false;
                        else
                            _heavySlamEndSec = MathF.Min(_heavySlamEndSec, nowSec + 0.35f);
                        break;
                    case AidHemorrhagicProjection:
                    {
                        var tid = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.EntityId;
                        if (_coneHits < _coneResolvedIds.Length && tid != 0UL)
                            _coneResolvedIds[_coneHits] = tid;
                        _coneHits++;
                        if (_coneHits >= CountShapeSlots(2, fallback: 2))
                            _coneActive = false;
                        else
                            _coneEndSec = MathF.Min(_coneEndSec, nowSec + 0.35f);
                        break;
                    }
                    case AidFirefallSplashReplay:
                    case AidManaBurstReplay:
                    case AidHeavySlamReplay:
                    case AidHemorrhagicProjectionReplay:
                        if (!_idyllicStarted)
                        {
                            byte expectedShape = cast.ActionId switch
                            {
                                AidFirefallSplashReplay => 1,
                                AidHemorrhagicProjectionReplay => 2,
                                AidManaBurstReplay => 3,
                                AidHeavySlamReplay => 4,
                                _ => 0
                            };
                            var castPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                            var bestIdx = -1;
                            var bestDistSq = float.MaxValue;
                            for (var i = 0; i < _replayCount; i++)
                            {
                                if (_replays[i].Resolved || (expectedShape != 0 && _replays[i].Shape != expectedShape))
                                    continue;
                                var dSq = Vector2.DistanceSquared(_replays[i].PosXZ, castPos);
                                if (dSq < bestDistSq)
                                {
                                    bestDistSq = dSq;
                                    bestIdx = i;
                                }
                            }
                            if (bestIdx >= 0)
                                _replays[bestIdx].Resolved = true;
                        }
                        break;
                    case AidScaldingWavesReplay:
                        if (!_idyllicStarted)
                            _replayCount = 0;
                        break;
                    case AidTimelessSpite:
                        _timelessCasts++;
                        if (_timelessCasts >= 2)
                            _netherwrathActive = false;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < _wurmCount; i++)
                {
                    var slot = FindSlot(in world, _wurms[i].TargetId);
                    if ((uint)slot < 8u && _wurms[i].Shape != 0)
                        _shapeBySlot[slot] = _wurms[i].Shape;
                }
                for (var i = 0; i < _playerCount; i++)
                {
                    var slot = FindSlot(in world, _players[i].TargetId);
                    if ((uint)slot < 8u)
                    {
                        _understudyBySlot[slot] = _players[i].ActorId;
                        _players[i].Shape = _shapeBySlot[slot];
                    }
                    if (world.TryFindActor(_players[i].ActorId, out var a))
                    {
                        _players[i].PosXZ = a.PosXZ;
                        _players[i].FacingRad = a.FacingRad;
                    }
                }
                if (_netherwrathActive && world.NowSec > _netherwrathEndSec + 1.5f)
                    _netherwrathActive = false;
                if (_manaBurstActive && world.NowSec > _manaBurstEndSec + 1.0f)
                    _manaBurstActive = false;
                if (_heavySlamActive && world.NowSec > _heavySlamEndSec + 1.0f)
                    _heavySlamActive = false;
                if (_coneActive && world.NowSec > _coneEndSec + 1.0f)
                    _coneActive = false;
            }

            private int CountShapeSlots(byte shape, int fallback)
            {
                var c = 0;
                for (var i = 0; i < 8; i++)
                {
                    if (_shapeBySlot[i] == shape)
                        c++;
                }
                return c > 0 ? c : fallback;
            }

            private static bool ContainsId(ulong[] ids, int count, ulong id)
            {
                if (id == 0UL)
                    return false;
                var n = count < ids.Length ? count : ids.Length;
                for (var i = 0; i < n; i++)
                {
                    if (ids[i] == id)
                        return true;
                }
                return false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_firefallActive)
                {
                    var end = MathF.Max(_firefallEndSec, world.NowSec + 0.3f);
                    var snapStart = MathF.Max(world.NowSec, end - 0.35f);
                    for (var i = 0; i < 8; i++)
                    {
                        if (_shapeBySlot[i] == 1 && world.TryGetPartyMember(i, out var m) && !m.IsDead)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(
                                m.PosXZ, 5f, snapStart, end,
                                m.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: m.EntityId, id: AidFirefallSplash ^ unchecked((uint)(i + 1)), actionId: AidFirefallSplash));
                        }
                    }
                }

                if (_scaldingActive)
                {
                    var origin = _scaldingOrigin;
                    if (origin == Vector2.Zero)
                    {
                        for (var i = 0; i < 8; i++)
                        {
                            if (_shapeBySlot[i] == 1 && world.TryGetPartyMember(i, out var m))
                            {
                                origin = m.PosXZ;
                                break;
                            }
                        }
                    }
                    if (origin != Vector2.Zero)
                    {
                        // Pick the 4 closest alive party members to origin (not arbitrary party-array order).
                        var end = MathF.Max(_scaldingEndSec, world.NowSec + 0.3f);
                        var snapStart = MathF.Max(world.NowSec, end - 0.35f);
                        Span<int> cIdx = stackalloc int[8];
                        Span<float> cDistSq = stackalloc float[8];
                        var cCount = 0;
                        for (var i = 0; i < world.Party.Length && cCount < 8; i++)
                        {
                            ref readonly var m = ref world.Party[i];
                            if (m.EntityId == 0UL || m.IsDead)
                                continue;
                            var dSq = (m.PosXZ - origin).LengthSquared();
                            if (dSq < 0.25f)
                                continue;
                            cIdx[cCount] = i;
                            cDistSq[cCount] = dSq;
                            cCount++;
                        }
                        var take = cCount < 4 ? cCount : 4;
                        for (var k = 0; k < take; k++)
                        {
                            var best = k;
                            for (var j = k + 1; j < cCount; j++)
                            {
                                if (cDistSq[j] < cDistSq[best])
                                    best = j;
                            }
                            if (best != k)
                            {
                                (cIdx[k], cIdx[best]) = (cIdx[best], cIdx[k]);
                                (cDistSq[k], cDistSq[best]) = (cDistSq[best], cDistSq[k]);
                            }
                            ref readonly var m = ref world.Party[cIdx[k]];
                            var d = m.PosXZ - origin;
                            var slot = m.PartySlot >= 0 ? m.PartySlot : cIdx[k];
                            var mask = (uint)slot < 8u ? (PartyBitMask.All8 & ~PartyBitMask.FromSlot(slot)) : PartyBitMask.All8;
                            sink.SubmitHazard(HazardSpec.Cone(
                                origin, MathF.Atan2(d.X, d.Y), 50f, 5f * MathF.PI / 180f,
                                snapStart, end,
                                m.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: m.EntityId,
                                id: AidScaldingWaves ^ unchecked((uint)m.EntityId),
                                targetPartyMask: mask,
                                actionId: AidScaldingWaves));
                        }
                    }
                }

                if (_manaBurstActive)
                {
                    var end = MathF.Max(_manaBurstEndSec, world.NowSec + 0.3f);
                    var snapStart = MathF.Max(world.NowSec, end - 0.35f);
                    for (var i = 0; i < 8; i++)
                    {
                        if (_shapeBySlot[i] == 3 && world.TryGetPartyMember(i, out var m) && !m.IsDead
                            && !ContainsId(_manaBurstResolvedIds, _manaBurstHits, m.EntityId))
                        {
                            sink.SubmitHazard(HazardSpec.Circle(
                                m.PosXZ, 20f, snapStart, end,
                                m.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: m.EntityId, id: AidManaBurstAOE ^ (uint)i, actionId: AidManaBurstAOE));
                        }
                    }
                }

                if (_heavySlamActive)
                {
                    var end = MathF.Max(_heavySlamEndSec, world.NowSec + 0.3f);
                    Span<ulong> hsIds = stackalloc ulong[8];
                    Span<Vector2> hsPos = stackalloc Vector2[8];
                    Span<PartyPosition> hsRoles = stackalloc PartyPosition[8];
                    Span<float> hsStarts = stackalloc float[8];
                    Span<float> hsEnds = stackalloc float[8];
                    var hsCount = 0;
                    for (var i = 0; i < 8; i++)
                    {
                        if (_shapeBySlot[i] == 4 && world.TryGetPartyMember(i, out var m) && !m.IsDead
                            && !ContainsId(_heavySlamResolvedIds, _heavySlamHits, m.EntityId) && hsCount < 8)
                        {
                            hsIds[hsCount] = m.EntityId;
                            hsPos[hsCount] = m.PosXZ;
                            hsRoles[hsCount] = m.PartyPosition;
                            hsStarts[hsCount] = world.NowSec;
                            hsEnds[hsCount] = end;
                            hsCount++;
                        }
                    }
                    if (hsCount > 0)
                    {
                        EmitStackTargets(
                            in world,
                            sink,
                            hsIds,
                            hsPos,
                            hsRoles,
                            hsStarts,
                            hsEnds,
                            hsCount,
                            5f,
                            AidHeavySlam,
                            AidHeavySlam,
                            PartyBitMask.Empty,
                            isMandatory: true,
                            weight: 4f);
                    }
                }

                if (_coneActive)
                {
                    var end = MathF.Max(_coneEndSec, world.NowSec + 0.3f);
                    var snapStart = MathF.Max(world.NowSec, end - 0.35f);
                    for (var i = 0; i < 8; i++)
                    {
                        if (_shapeBySlot[i] == 2 && world.TryGetPartyMember(i, out var m) && !m.IsDead
                            && !ContainsId(_coneResolvedIds, _coneHits, m.EntityId))
                        {
                            var isSelf = m.EntityId == world.Player.EntityId;
                            sink.SubmitHazard(HazardSpec.Cone(
                                m.PosXZ, m.FacingRad, 50f, 22.5f * MathF.PI / 180f,
                                snapStart, end,
                                isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: m.EntityId, id: AidHemorrhagicProjection ^ (uint)i, actionId: AidHemorrhagicProjection));

                            if (isSelf)
                            {
                                var toOut = m.PosXZ - ArenaCenterXZ;
                                var outwardRad = toOut.LengthSquared() > 0.25f
                                    ? MathF.Atan2(toOut.X, toOut.Y)
                                    : (world.HasPrimaryBoss ? MechanicsMath.FacingBetween(world.PrimaryBoss.PosXZ, m.PosXZ) : 0f);
                                sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                                {
                                    CenterAngleRad = WrapAngle(outwardRad + MathF.PI),
                                    HalfAngleRad = MathF.PI - (25f * MathF.PI / 180f),
                                    ActivateAtSec = _coneEndSec,
                                    ExpireAtSec = MathF.Max(_coneEndSec + 0.25f, world.NowSec + 0.25f),
                                    IsReturnStun = false
                                });
                            }
                        }
                    }
                }

                var shown = 0;
                var replayStackSlots = default(SlotCandidateBuffer8);
                var replayStackCount = 0;
                var replayStackEnd = float.PositiveInfinity;
                Vector2 singleReplayPos = default;
                for (var i = 0; i < _replayCount && shown < 4; i++)
                {
                    ref readonly var r = ref _replays[i];
                    if (r.Resolved)
                        continue;
                    var end = MathF.Max(r.EndSec, world.NowSec + 0.3f);
                    var rSnapStart = MathF.Max(world.NowSec, end - 0.35f);
                    switch (r.Shape)
                    {
                        case 1:
                            sink.SubmitHazard(HazardSpec.Circle(r.PosXZ, 5f, rSnapStart, end, id: AidFirefallSplashReplay ^ (uint)i, actionId: AidFirefallSplashReplay));
                            break;
                        case 2:
                            sink.SubmitHazard(HazardSpec.Cone(r.PosXZ, r.FacingRad, 50f, 22.5f * MathF.PI / 180f, rSnapStart, end, id: AidHemorrhagicProjectionReplay ^ (uint)i, actionId: AidHemorrhagicProjectionReplay));
                            break;
                        case 3:
                            sink.SubmitHazard(HazardSpec.Circle(r.PosXZ, 20f, rSnapStart, end, id: AidManaBurstReplay ^ (uint)i, actionId: AidManaBurstReplay));
                            break;
                        case 4:
                            if (replayStackCount < 8)
                            {
                                singleReplayPos = r.PosXZ;
                                if (end < replayStackEnd)
                                    replayStackEnd = end;
                                replayStackSlots[replayStackCount] = new SlotCandidateSpec
                                {
                                    SlotIndex = (byte)replayStackCount,
                                    AnchorXZ = r.PosXZ,
                                    CoreRadiusYalms = 5f,
                                    AllowedPositions = PartyPositionMask.All,
                                    IsVitalSlot = true,
                                    MinSoakers = 4,
                                    MaxSoakers = 4
                                };
                                replayStackCount++;
                            }
                            break;
                    }
                    shown++;
                }
                if (replayStackCount == 1)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = singleReplayPos,
                        RadiusYalms = 5f,
                        StartSec = world.NowSec,
                        EndSec = replayStackEnd,
                        IsMandatory = true,
                        Weight = 4f,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
                else if (replayStackCount >= 2)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidHeavySlamReplay,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.RoleBalancedPairStack,
                        SlotCount = (byte)replayStackCount,
                        Slots = replayStackSlots,
                        ResolveAtSec = replayStackEnd,
                        AllowedPartyMask = PartyBitMask.All8
                    });
                }

                if (_netherwrathActive && world.HasPrimaryBoss)
                {
                    var bossPos = world.PrimaryBoss.PosXZ;
                    var end = MathF.Max(_netherwrathEndSec, world.NowSec + 0.3f);
                    var nwActionId = _netherwrathFar ? AidNetherwrathFar : AidNetherwrathNear;
                    Span<ulong> nwIds = stackalloc ulong[2];
                    Span<Vector2> nwPos = stackalloc Vector2[2];
                    Span<PartyPosition> nwRoles = stackalloc PartyPosition[2];
                    Span<float> nwStarts = stackalloc float[2];
                    Span<float> nwEnds = stackalloc float[2];
                    var nwCount = 0;

                    if (TryFindClosestPartyMember(in world, bossPos, 0UL, _netherwrathFar, out var first))
                    {
                        nwIds[nwCount] = first.EntityId;
                        nwPos[nwCount] = first.PosXZ;
                        nwRoles[nwCount] = first.PartyPosition;
                        nwStarts[nwCount] = world.NowSec;
                        nwEnds[nwCount] = end;
                        nwCount++;

                        if (TryFindClosestPartyMember(in world, bossPos, first.EntityId, _netherwrathFar, out var second))
                        {
                            nwIds[nwCount] = second.EntityId;
                            nwPos[nwCount] = second.PosXZ;
                            nwRoles[nwCount] = second.PartyPosition;
                            nwStarts[nwCount] = world.NowSec;
                            nwEnds[nwCount] = end;
                            nwCount++;
                        }
                    }

                    if (nwCount > 0)
                    {
                        EmitStackTargets(
                            in world,
                            sink,
                            nwIds,
                            nwPos,
                            nwRoles,
                            nwStarts,
                            nwEnds,
                            nwCount,
                            6f,
                            nwActionId,
                            nwActionId,
                            PartyBitMask.Empty,
                            isMandatory: true,
                            weight: 4f);
                    }
                }
            }
        }

        private sealed class P2BloodManaComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidBlueSphere = 0x4B06u;
            private const uint OidGreenDonut = 0x4B07u;
            private const uint OidPurpleBowtie = 0x4B08u;
            private const uint OidOrangeBowtie = 0x4B09u;

            private const uint AidManaSphereSpawn = 46333u;
            private const uint AidBloodyBurst = 46334u;
            private const uint AidBlackHoleAbsorb = 46335u;
            private const uint AidBloodWakening = 46336u;
            private const uint AidWaterIII = 46337u;
            private const uint AidAeroIII = 46338u;
            private const uint AidThunderII = 46339u;
            private const uint AidFireII = 46340u;
            private const uint AidNetherworldNear = 46379u;
            private const uint AidNetherworldFar = 46380u;
            private const uint AidWailingWave = 46381u;

            private const uint SidMutationA = 4769u;
            private const uint SidMutatingCells = 4770u;
            private const uint SidMutationB = 4771u;

            private struct SphereEntry
            {
                public ulong EntityId;
                public byte Shape; // 1=blue, 2=green, 3=purple, 4=orange
                public Vector2 Origin;
                public byte Side; // 0=west(90,100), 1=east(110,100)
                public byte Order;
            }

            private readonly SphereEntry[] _spheres = new SphereEntry[12];
            private int _sphereCount;
            private readonly byte[] _holeWave0 = new byte[8];
            private int _holeWave0Count;
            private readonly byte[] _holeWave0Side = new byte[8];
            private readonly byte[] _holeWave1 = new byte[8];
            private int _holeWave1Count;
            private readonly byte[] _holeWave1Side = new byte[8];

            private int _activeWave = -1;
            private float _wave1EndSec;
            private float _wave2EndSec;
            private int _wave1Resolved;
            private int _wave2Resolved;
            private int _wave1Expected;
            private int _wave2Expected;

            private PartyBitMask _mutationAMask;
            private PartyBitMask _mutationBMask;
            private bool _netherworldActive;
            private bool _netherworldFar;
            private float _netherworldEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidManaSphereSpawn);
                sink.RegisterOwnedActionId(AidBloodyBurst);
                sink.RegisterOwnedActionId(AidBlackHoleAbsorb);
                sink.RegisterOwnedActionId(AidBloodWakening);
                sink.RegisterOwnedActionId(AidWaterIII);
                sink.RegisterOwnedActionId(AidAeroIII);
                sink.RegisterOwnedActionId(AidThunderII);
                sink.RegisterOwnedActionId(AidFireII);
                sink.RegisterOwnedActionId(AidNetherworldNear);
                sink.RegisterOwnedActionId(AidNetherworldFar);
                sink.RegisterOwnedActionId(AidWailingWave);
            }

            public override void Reset()
            {
                _sphereCount = 0;
                _holeWave0Count = 0;
                _holeWave1Count = 0;
                _activeWave = -1;
                _wave1Resolved = 0;
                _wave2Resolved = 0;
                _wave1Expected = 0;
                _wave2Expected = 0;
                _mutationAMask = PartyBitMask.Empty;
                _mutationBMask = PartyBitMask.Empty;
                _netherworldActive = false;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                // Game already swaps SID 4769 (alpha) <-> SID 4771 (beta) after SID 4770 (Mutating Cells); never double-invert!
                if (status.StatusId == SidMutationA)
                {
                    _mutationAMask = _mutationAMask.With(slot);
                    _mutationBMask = _mutationBMask.Without(slot);
                }
                else if (status.StatusId == SidMutationB)
                {
                    _mutationBMask = _mutationBMask.With(slot);
                    _mutationAMask = _mutationAMask.Without(slot);
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                if (status.StatusId == SidMutationA)
                    _mutationAMask = _mutationAMask.Without(slot);
                else if (status.StatusId == SidMutationB)
                    _mutationBMask = _mutationBMask.Without(slot);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBloodWakening)
                {
                    _wave1EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 1.7f;
                    _wave2EndSec = _wave1EndSec + 5.1f;
                    _wave1Resolved = 0;
                    _wave2Resolved = 0;
                    _wave1Expected = CountExpectedActions(_holeWave0, _holeWave0Count);
                    _wave2Expected = CountExpectedActions(_holeWave1, _holeWave1Count);
                    _activeWave = _wave1Expected > 0 ? 0 : (_wave2Expected > 0 ? 1 : -1);
                }
                else if (cast.ActionId == AidNetherworldNear)
                {
                    _netherworldActive = true;
                    _netherworldFar = false;
                    _netherworldEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.3f) + 1.3f;
                }
                else if (cast.ActionId == AidNetherworldFar)
                {
                    _netherworldActive = true;
                    _netherworldFar = true;
                    _netherworldEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.3f) + 1.3f;
                }
            }

            private static int CountExpectedActions(byte[] shapes, int count)
            {
                var sum = 0;
                for (var i = 0; i < count; i++)
                    sum += shapes[i] >= 3 ? 2 : 1;
                return sum;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidManaSphereSpawn:
                        byte shape = caster.DataId switch
                        {
                            OidBlueSphere => 1,
                            OidGreenDonut => 2,
                            OidPurpleBowtie => 3,
                            OidOrangeBowtie => 4,
                            _ => 0
                        };
                        if (shape != 0 && _sphereCount < _spheres.Length)
                        {
                            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                            _spheres[_sphereCount++] = new SphereEntry
                            {
                                EntityId = caster.EntityId,
                                Shape = shape,
                                Origin = origin,
                                Side = origin.X < ArenaCenterXZ.X ? (byte)0 : (byte)1,
                                Order = 0
                            };
                            if (_sphereCount == 8)
                                SortSpheres();
                        }
                        break;

                    case AidBloodyBurst:
                        var targetPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        for (var i = 0; i < _sphereCount; i++)
                        {
                            if (_spheres[i].Order == 0 && (_spheres[i].Origin - targetPos).LengthSquared() <= 25f)
                                _spheres[i].Order = 1;
                        }
                        break;

                    case AidBlackHoleAbsorb:
                        for (var i = 0; i < _sphereCount; i++)
                        {
                            if (_spheres[i].EntityId == caster.EntityId)
                            {
                                var s = _spheres[i];
                                if (s.Order == 0 && _holeWave0Count < _holeWave0.Length)
                                {
                                    _holeWave0[_holeWave0Count] = s.Shape;
                                    _holeWave0Side[_holeWave0Count] = s.Side;
                                    _holeWave0Count++;
                                }
                                else if (s.Order == 1 && _holeWave1Count < _holeWave1.Length)
                                {
                                    _holeWave1[_holeWave1Count] = s.Shape;
                                    _holeWave1Side[_holeWave1Count] = s.Side;
                                    _holeWave1Count++;
                                }
                                _spheres[i] = _spheres[--_sphereCount];
                                break;
                            }
                        }
                        break;

                    case AidWaterIII:
                    case AidAeroIII:
                    case AidThunderII:
                    case AidFireII:
                        if (_activeWave == 0)
                        {
                            _wave1Resolved++;
                            if (_wave1Resolved >= _wave1Expected)
                                _activeWave = _wave2Expected > 0 ? 1 : -1;
                        }
                        else if (_activeWave == 1)
                        {
                            _wave2Resolved++;
                            if (_wave2Resolved >= _wave2Expected)
                                _activeWave = -1;
                        }
                        break;

                    case AidWailingWave:
                        _netherworldActive = false;
                        break;
                }
            }

            private void SortSpheres()
            {
                for (var side = 0; side < 2; side++)
                {
                    var hole = new Vector2(side == 0 ? 90f : 110f, 100f);
                    var hasClose = false;
                    for (var i = 0; i < _sphereCount; i++)
                    {
                        if (_spheres[i].Side == side && (_spheres[i].Origin - hole).LengthSquared() <= 64f)
                        {
                            hasClose = true;
                            break;
                        }
                    }
                    if (!hasClose)
                        continue;
                    for (var i = 0; i < _sphereCount; i++)
                    {
                        if (_spheres[i].Side != side)
                            continue;
                        _spheres[i].Order = (_spheres[i].Origin - hole).LengthSquared() <= 64f ? (byte)0 : (byte)1;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_activeWave == 0)
                    EmitWave(in world, sink, _holeWave0, _holeWave0Side, _holeWave0Count, _wave1EndSec);
                else if (_activeWave == 1)
                    EmitWave(in world, sink, _holeWave1, _holeWave1Side, _holeWave1Count, _wave2EndSec);

                if (_netherworldActive && world.HasPrimaryBoss)
                {
                    if (TryFindClosestPartyMember(in world, world.PrimaryBoss.PosXZ, 0UL, _netherworldFar, out var target))
                    {
                        var end = MathF.Max(_netherworldEndSec, world.NowSec + 0.3f);
                        var liveA = PartyBitMask.Empty;
                        var liveB = PartyBitMask.Empty;
                        for (var p = 0; p < world.Party.Length; p++)
                        {
                            ref readonly var pm = ref world.Party[p];
                            var pSlot = pm.PartySlot >= 0 ? pm.PartySlot : p;
                            if ((uint)pSlot >= 8u || pm.EntityId == 0UL || pm.IsDead)
                                continue;
                            if (world.HasStatus(pm.EntityId, SidMutationA))
                                liveA = liveA.With(pSlot);
                            if (world.HasStatus(pm.EntityId, SidMutationB))
                                liveB = liveB.With(pSlot);
                        }
                        var maskA = (!liveA.IsEmpty || !liveB.IsEmpty) ? liveA : _mutationAMask;
                        var maskB = (!liveA.IsEmpty || !liveB.IsEmpty) ? liveB : _mutationBMask;

                        // SID 4769 (alpha) MUST avoid Wailing Wave; SID 4771 (beta) MUST soak Wailing Wave.
                        var forbiddenMask = !maskA.IsEmpty
                            ? maskA
                            : (!maskB.IsEmpty ? (PartyBitMask.All8 & ~maskB) : PartyBitMask.Empty);
                        var allowedMask = !maskB.IsEmpty
                            ? maskB
                            : (PartyBitMask.All8 & ~forbiddenMask);

                        var selfSlot = world.PlayerSlot;
                        var selfForbidden = selfSlot >= 0 && forbiddenMask.Has(selfSlot);
                        if (selfForbidden)
                        {
                            var hazStart = MathF.Max(world.NowSec, end - 0.35f);
                            sink.SubmitHazard(HazardSpec.Circle(
                                target.PosXZ,
                                6f,
                                hazStart,
                                end,
                                HazardCertainty.AllyOwnedDynamic,
                                target.EntityId,
                                AidWailingWave ^ unchecked((uint)target.EntityId),
                                dangerWeight: 2.5f,
                                targetPartyMask: forbiddenMask,
                                actionId: AidWailingWave));
                        }
                        else if (target.EntityId != world.Player.EntityId)
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = target.PosXZ,
                                TargetEntityId = target.EntityId,
                                RadiusYalms = 5f,
                                StartSec = world.NowSec,
                                EndSec = end,
                                Weight = 4f,
                                TargetPartyMask = allowedMask,
                                IsMandatory = true
                            });
                        }
                        else if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world,
                            6f,
                            forbiddenMask,
                            default,
                            out var gatherCenter,
                            out var gatherRadius))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                TargetEntityId = 0UL,
                                RadiusYalms = gatherRadius,
                                StartSec = world.NowSec,
                                EndSec = end,
                                Weight = 4f,
                                TargetPartyMask = allowedMask,
                                IsMandatory = true
                            });
                        }
                    }
                }
            }

            private static void EmitWave(in EncounterWorldView world, IMechanicSink sink, byte[] shapes, byte[] sides, int count, float endSec)
            {
                var end = MathF.Max(endSec, world.NowSec + 0.3f);
                var snapStart = MathF.Max(world.NowSec, end - 0.35f);
                var halfCone = MathF.PI / 3f;
                for (var i = 0; i < count; i++)
                {
                    var origin = new Vector2(sides[i] == 0 ? 90f : 110f, 100f);
                    switch (shapes[i])
                    {
                        case 1:
                            sink.SubmitHazard(HazardSpec.Circle(origin, 8f, snapStart, end, id: AidWaterIII ^ (uint)i, actionId: AidWaterIII));
                            break;
                        case 2:
                            sink.SubmitHazard(HazardSpec.Donut(origin, 5f, 60f, snapStart, end, id: AidAeroIII ^ (uint)i, actionId: AidAeroIII));
                            break;
                        case 3:
                            sink.SubmitHazard(HazardSpec.Cone(origin, 0f, 40f, halfCone, snapStart, end, id: AidThunderII ^ (uint)(i * 2), actionId: AidThunderII));
                            sink.SubmitHazard(HazardSpec.Cone(origin, MathF.PI, 40f, halfCone, snapStart, end, id: AidThunderII ^ (uint)((i * 2) + 1), actionId: AidThunderII));
                            break;
                        case 4:
                            sink.SubmitHazard(HazardSpec.Cone(origin, MathF.PI * 0.5f, 40f, halfCone, snapStart, end, id: AidFireII ^ (uint)(i * 2), actionId: AidFireII));
                            sink.SubmitHazard(HazardSpec.Cone(origin, -MathF.PI * 0.5f, 40f, halfCone, snapStart, end, id: AidFireII ^ (uint)((i * 2) + 1), actionId: AidFireII));
                            break;
                    }
                }
            }
        }

        private sealed class P2IdyllicDreamArenaAndStoredAoesComponent : EncounterComponent
        {
            private readonly M12S2TheLindwurmModule _script;
            public bool IsSplitArena => _splitArena;

            public P2IdyllicDreamArenaAndStoredAoesComponent(M12S2TheLindwurmModule module) : base(module)
            {
                _script = module;
            }
            private const uint AidPowerGusherVisual = 46354u;
            private const uint AidSnakingKickCastFirst = 46353u;
            private const uint AidSnakingKickDirect = 48303u;
            private const uint AidPowerGusher = 46358u;
            private const uint AidIdyllicSnakingKick = 48789u;
            private const uint AidTemporalTearEnter = 46365u;
            private const uint AidTemporalTearExit = 46366u;
            private const uint AidDash = 46297u;
            private const uint AidTwistedVision = 48098u;
            private const int MaxStored = 8;

            private struct StoredAoe
            {
                public bool IsCone;
                public Vector2 Origin;
                public float FacingRad;
                public float EndSec;
                public bool Portaled;
            }

            private readonly StoredAoe[] _stored = new StoredAoe[MaxStored];
            private int _storedCount;
            private bool _visible;
            private bool _watchTeleport;
            private bool _splitArena;

            private bool _directKickActive;
            private ulong _directKickCasterId;
            private Vector2 _directKickOrigin;
            private float _directKickEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidPowerGusherVisual);
                sink.RegisterOwnedActionId(AidSnakingKickCastFirst);
                sink.RegisterOwnedActionId(AidSnakingKickDirect);
                sink.RegisterOwnedActionId(AidPowerGusher);
                sink.RegisterOwnedActionId(AidIdyllicSnakingKick);
                sink.RegisterOwnedActionId(AidTemporalTearEnter);
                sink.RegisterOwnedActionId(AidTemporalTearExit);
            }

            public override void Reset()
            {
                _storedCount = 0;
                _visible = false;
                _watchTeleport = false;
                _splitArena = false;
                _directKickActive = false;
                _directKickCasterId = 0UL;
                _directKickEndSec = 0f;
                _script.ClearArenaModifierSynced(ModIdP2TwinIslands);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x21)
                    return;
                if (mapEffect.State == 0x00800040u || mapEffect.State == 0x02000040u)
                {
                    _splitArena = true;
                    var bounds = M12sArenaRuleTransformer.BuildP2TwinIslandsBounds();
                    _script.SetArenaModifierSynced(ModIdP2TwinIslands, ModPrioP2TwinIslands, ArenaModifierOp.ReplaceOuter, in bounds);
                }
                else if (mapEffect.State == 0x01000001u)
                {
                    _splitArena = false;
                    _script.ClearArenaModifierSynced(ModIdP2TwinIslands);
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidPowerGusherVisual && _storedCount < MaxStored)
                {
                    _stored[_storedCount++] = new StoredAoe
                    {
                        IsCone = true,
                        Origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = nowSec + 29.3f,
                        Portaled = false
                    };
                }
                else if (cast.ActionId == AidSnakingKickCastFirst && _storedCount < MaxStored)
                {
                    _stored[_storedCount++] = new StoredAoe
                    {
                        IsCone = false,
                        Origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        EndSec = nowSec + 29.3f,
                        Portaled = false
                    };
                }
                else if (cast.ActionId == AidSnakingKickDirect)
                {
                    var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _directKickActive = true;
                    _directKickCasterId = caster.EntityId;
                    _directKickOrigin = origin;
                    _directKickEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
                    if (!_visible && _storedCount < MaxStored)
                    {
                        _stored[_storedCount++] = new StoredAoe
                        {
                            IsCone = false,
                            Origin = origin,
                            EndSec = nowSec + 29.3f,
                            Portaled = false
                        };
                    }
                }
                else if (cast.ActionId == AidTwistedVision && _storedCount > 0)
                {
                    _visible = true;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSnakingKickDirect && caster.EntityId == _directKickCasterId)
                    _directKickActive = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var aid = cast.ActionId;
                if (aid == AidPowerGusher || aid == AidIdyllicSnakingKick)
                {
                    _visible = false;
                    if (_watchTeleport)
                        _storedCount = 0;
                    return;
                }
                if (aid == AidTemporalTearEnter)
                {
                    _watchTeleport = true;
                    var pos = caster.PosXZ;
                    for (var i = 0; i < _storedCount; i++)
                    {
                        if ((_stored[i].Origin - pos).LengthSquared() <= 1f)
                            _stored[i].Portaled = true;
                    }
                }
                else if (aid == AidTemporalTearExit)
                {
                    var dest = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = 0; i < _storedCount; i++)
                    {
                        if (_stored[i].Portaled)
                        {
                            _stored[i].Origin = dest;
                            _stored[i].Portaled = false;
                        }
                    }
                }
                else if (aid == AidDash && _watchTeleport)
                {
                    var oldPos = caster.PosXZ;
                    var newPos = cast.HasLocation ? cast.LocationXZ : oldPos;
                    for (var i = 0; i < _storedCount; i++)
                    {
                        if ((_stored[i].Origin - oldPos).LengthSquared() <= 1f)
                            _stored[i].Origin = newPos;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _storedCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _stored[i].EndSec + 0.5f)
                        _stored[i] = _stored[--_storedCount];
                }
                if (_storedCount == 0)
                    _visible = false;
                if (_directKickActive)
                {
                    if (_directKickCasterId != 0UL && world.TryFindActor(_directKickCasterId, out var c))
                        _directKickOrigin = c.PosXZ;
                    if (world.NowSec > _directKickEndSec + 0.5f)
                        _directKickActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_splitArena)
                {
                    sink.SubmitPlatformIsland(new PlatformIslandSpec
                    {
                        IslandId = 1,
                        Bounds = ArenaBoundsSpec.Circle(P2WestIslandCenterXZ, P2IslandRadiusYalms),
                        ElevationY = world.Player.PositionYalms.Y,
                        IsWalkableNow = true
                    });
                    sink.SubmitPlatformIsland(new PlatformIslandSpec
                    {
                        IslandId = 2,
                        Bounds = ArenaBoundsSpec.Circle(P2EastIslandCenterXZ, P2IslandRadiusYalms),
                        ElevationY = world.Player.PositionYalms.Y,
                        IsWalkableNow = true
                    });
                }

                if (_directKickActive)
                {
                    var kickEnd = MathF.Max(_directKickEndSec, world.NowSec + 0.3f);
                    var kickSnapStart = MathF.Max(world.NowSec, kickEnd - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        _directKickOrigin, 10f, kickSnapStart, kickEnd,
                        ownerEntityId: _directKickCasterId, id: AidSnakingKickDirect, dangerWeight: 4f, actionId: AidSnakingKickDirect));
                }

                if (!_visible)
                    return;
                for (var i = 0; i < _storedCount; i++)
                {
                    ref readonly var s = ref _stored[i];
                    if (s.Portaled)
                        continue;
                    var end = MathF.Max(s.EndSec, world.NowSec + 0.5f);
                    var snapStart = MathF.Max(world.NowSec, end - 0.35f);
                    if (s.IsCone)
                        sink.SubmitHazard(HazardSpec.Cone(s.Origin, s.FacingRad, 60f, MathF.PI * 0.25f, snapStart, end, id: AidPowerGusher ^ (uint)i, actionId: AidPowerGusher));
                    else
                        sink.SubmitHazard(HazardSpec.Circle(s.Origin, 10f, snapStart, end, id: AidIdyllicSnakingKick ^ (uint)i, actionId: AidIdyllicSnakingKick));
                }
            }
        }

        private sealed class P2IdyllicDreamMechanicsComponent : EncounterComponent
        {
            private const uint OidMeteorDark = 0x1EBF26u;
            private const uint OidMeteorWind = 0x1EBF25u;
            private const uint OidMeteorFire = 0x1EBF28u;
            private const uint OidMeteorEarth = 0x1EBF27u;

            private const uint AidIdyllicDream = 46345u;
            private const uint AidTwistedVision = 48098u;
            private const uint AidArcadianArcanumCast = 46377u;
            private const uint AidArcadianArcanum = 47577u;
            private const uint AidIdyllicManaBurstVisual = 46359u;
            private const uint AidIdyllicManaBurst = 46360u;
            private const uint AidIdyllicHeavySlam = 46361u;
            private const uint AidCosmicKiss = 46324u;
            private const uint AidLindwurmsDarkII = 46326u;
            private const uint AidLindwurmsGlare = 46328u;
            private const uint AidLindwurmsThunderII = 46330u;
            private const uint AidManaBurstReplay = 48099u;
            private const uint AidHeavySlamReplay = 48733u;

            private const uint TetherRepSpread = 368u;
            private const uint TetherRepStack = 369u;

            private const uint SidLightVuln = 4164u;
            private const uint SidDoom = 3364u;
            private const uint SidLindwurmsPortent = 4765u;
            private const uint SidFarawayPortent = 4766u;
            private const uint SidNearbyPortent = 4767u;

            private struct MeteorEntry
            {
                public Vector2 PosXZ;
                public byte Element; // 1=Wind, 2=Dark, 3=Earth, 4=Fire
            }

            private readonly P2IdyllicDreamArenaAndStoredAoesComponent _idyllicArena;
            private readonly MeteorEntry[] _meteors = new MeteorEntry[8];
            private int _meteorCount;
            private float _meteorEndSec;
            private PartyBitMask _lightVulnMask;
            private PartyBitMask _doomMask;

            private bool _idyllicActive;
            private bool _arcanumActive;
            private float _arcanumEndSec;
            private int _arcanumHits;
            private bool _wurmSpreadActive;
            private float _wurmSpreadEndSec;
            private readonly ulong[] _manaBurstHolders = new ulong[4];
            private readonly float[] _manaBurstEnds = new float[4];
            private int _manaBurstCount;

            private readonly ulong[] _idyllicSlamIds = new ulong[4];
            private readonly float[] _idyllicSlamEnds = new float[4];
            private int _idyllicSlamCount;

            private readonly float[] _glareExpiry = new float[8];
            private readonly ulong[] _portentSources = new ulong[8];
            private readonly bool[] _portentFar = new bool[8];
            private readonly float[] _portentExpiry = new float[8];
            private int _portentCount;

            private bool _windKbActive;
            private bool _darkBaitActive;

            public P2IdyllicDreamMechanicsComponent(
                EncounterModule module,
                P2IdyllicDreamArenaAndStoredAoesComponent idyllicArena) : base(module)
            {
                _idyllicArena = idyllicArena;
            }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidArcadianArcanumCast);
                sink.RegisterOwnedActionId(AidArcadianArcanum);
                sink.RegisterOwnedActionId(AidIdyllicManaBurstVisual);
                sink.RegisterOwnedActionId(AidIdyllicManaBurst);
                sink.RegisterOwnedActionId(AidIdyllicHeavySlam);
                sink.RegisterOwnedActionId(AidCosmicKiss);
                sink.RegisterOwnedActionId(AidLindwurmsDarkII);
                sink.RegisterOwnedActionId(AidLindwurmsGlare);
                sink.RegisterOwnedActionId(AidLindwurmsThunderII);
                sink.RegisterOwnedActionId(AidManaBurstReplay);
                sink.RegisterOwnedActionId(AidHeavySlamReplay);
            }

            public override void Reset()
            {
                _meteorCount = 0;
                _meteorEndSec = 0f;
                _lightVulnMask = PartyBitMask.Empty;
                _doomMask = PartyBitMask.Empty;
                _idyllicActive = false;
                _arcanumActive = false;
                _arcanumHits = 0;
                _wurmSpreadActive = false;
                _manaBurstCount = 0;
                _idyllicSlamCount = 0;
                Array.Clear(_glareExpiry, 0, _glareExpiry.Length);
                _portentCount = 0;
                _windKbActive = false;
                _darkBaitActive = false;
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (!_idyllicActive || tether.TargetEntityId == 0UL)
                    return;
                if (tether.TetherId == TetherRepSpread)
                {
                    UpsertTracked(_manaBurstHolders, _manaBurstEnds, ref _manaBurstCount, tether.TargetEntityId, nowSec + 48f);
                }
                else if (tether.TetherId == TetherRepStack)
                {
                    UpsertTracked(_idyllicSlamIds, _idyllicSlamEnds, ref _idyllicSlamCount, tether.TargetEntityId, nowSec + 52f);
                }
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state != 0x00010002u)
                    return;
                byte el = actor.DataId switch
                {
                    OidMeteorWind => 1,
                    OidMeteorDark => 2,
                    OidMeteorEarth => 3,
                    OidMeteorFire => 4,
                    _ => 0
                };
                if (el == 0 || _meteorCount >= _meteors.Length)
                    return;
                _meteors[_meteorCount++] = new MeteorEntry { PosXZ = actor.PosXZ, Element = el };
                _meteorEndSec = nowSec + 8.4f;
                if (el == 1) _windKbActive = true;
                if (el == 2) _darkBaitActive = true;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if (status.StatusId == SidLightVuln && (uint)slot < 8u)
                    _lightVulnMask = _lightVulnMask.With(slot);
                else if (status.StatusId == SidDoom && (uint)slot < 8u)
                    _doomMask = _doomMask.With(slot);
                else if (status.StatusId == SidLindwurmsPortent && (uint)slot < 8u)
                    _glareExpiry[slot] = nowSec + MathF.Max(0.5f, status.RemainingSec);
                else if (status.StatusId == SidFarawayPortent || status.StatusId == SidNearbyPortent)
                {
                    var isFar = status.StatusId == SidFarawayPortent;
                    var exp = nowSec + MathF.Max(0.5f, status.RemainingSec);
                    var found = false;
                    for (var i = 0; i < _portentCount; i++)
                    {
                        if (_portentSources[i] == actor.EntityId)
                        {
                            _portentFar[i] = isFar;
                            _portentExpiry[i] = exp;
                            found = true;
                            break;
                        }
                    }
                    if (!found && _portentCount < 8)
                    {
                        _portentSources[_portentCount] = actor.EntityId;
                        _portentFar[_portentCount] = isFar;
                        _portentExpiry[_portentCount] = exp;
                        _portentCount++;
                    }
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if (status.StatusId == SidLightVuln && (uint)slot < 8u)
                    _lightVulnMask = _lightVulnMask.Without(slot);
                else if (status.StatusId == SidDoom && (uint)slot < 8u)
                    _doomMask = _doomMask.Without(slot);
                else if (status.StatusId == SidLindwurmsPortent && (uint)slot < 8u)
                    _glareExpiry[slot] = 0f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidIdyllicDream)
                {
                    _idyllicActive = true;
                }
                else if (cast.ActionId == AidTwistedVision)
                {
                    for (var i = 0; i < _manaBurstCount; i++)
                        _manaBurstEnds[i] = MathF.Min(_manaBurstEnds[i], nowSec + 8.0f);
                    for (var i = 0; i < _idyllicSlamCount; i++)
                        _idyllicSlamEnds[i] = MathF.Min(_idyllicSlamEnds[i], nowSec + 11.5f);
                }
                else if (cast.ActionId == AidArcadianArcanumCast)
                {
                    _arcanumActive = true;
                    _arcanumHits = 0;
                    _arcanumEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 1.4f;
                }
                else if (cast.ActionId == AidIdyllicManaBurstVisual || cast.ActionId == AidIdyllicManaBurst)
                {
                    _wurmSpreadActive = true;
                    var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                    _wurmSpreadEndSec = MathF.Max(_wurmSpreadEndSec, end);
                    var tid = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                    if (tid != 0UL)
                        UpsertTracked(_manaBurstHolders, _manaBurstEnds, ref _manaBurstCount, tid, end);
                }
                else if (cast.ActionId == AidIdyllicHeavySlam || cast.ActionId == AidHeavySlamReplay)
                {
                    var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                    var tid = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                    if (tid != 0UL)
                        UpsertTracked(_idyllicSlamIds, _idyllicSlamEnds, ref _idyllicSlamCount, tid, end);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidArcadianArcanum:
                        _arcanumHits++;
                        if (_arcanumHits >= 8)
                        {
                            _arcanumActive = false;
                            _arcanumHits = 0;
                            for (var i = 0; i < _manaBurstCount; i++)
                                _manaBurstEnds[i] = MathF.Min(_manaBurstEnds[i], nowSec + 14.5f);
                            for (var i = 0; i < _idyllicSlamCount; i++)
                                _idyllicSlamEnds[i] = MathF.Min(_idyllicSlamEnds[i], nowSec + 17.8f);
                        }
                        else
                        {
                            _arcanumEndSec = MathF.Min(_arcanumEndSec, nowSec + 0.35f);
                        }
                        break;
                    case AidIdyllicManaBurst:
                        RemoveTracked(_manaBurstHolders, _manaBurstEnds, ref _manaBurstCount, cast.TargetEntityId, nowSec);
                        for (var i = 0; i < _idyllicSlamCount; i++)
                            _idyllicSlamEnds[i] = MathF.Min(_idyllicSlamEnds[i], nowSec + 3.5f);
                        if (_manaBurstCount == 0)
                            _wurmSpreadActive = false;
                        break;
                    case AidIdyllicHeavySlam:
                    case AidHeavySlamReplay:
                        RemoveTracked(_idyllicSlamIds, _idyllicSlamEnds, ref _idyllicSlamCount, cast.TargetEntityId, nowSec);
                        break;
                    case AidLindwurmsGlare:
                        if (cast.TargetEntityId != 0UL)
                        {
                            var slot = caster.PartySlot;
                            if ((uint)slot < 8u && caster.EntityId == cast.TargetEntityId)
                                _glareExpiry[slot] = 0f;
                        }
                        for (var i = 0; i < 8; i++)
                        {
                            if (_glareExpiry[i] > nowSec + 0.35f)
                                _glareExpiry[i] = nowSec + 0.35f;
                        }
                        break;
                    case AidCosmicKiss:
                    {
                        var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        var removed = false;
                        for (var i = _meteorCount - 1; i >= 0; i--)
                        {
                            if ((_meteors[i].PosXZ - pos).LengthSquared() <= 9f)
                            {
                                _meteors[i] = _meteors[--_meteorCount];
                                removed = true;
                            }
                        }
                        if (!removed || _meteorCount == 0)
                        {
                            _meteorCount = 0;
                            _darkBaitActive = false;
                        }
                        break;
                    }
                    case AidLindwurmsDarkII:
                        _windKbActive = false;
                        _darkBaitActive = false;
                        break;
                    case AidLindwurmsThunderII:
                        for (var i = _portentCount - 1; i >= 0; i--)
                        {
                            if (_portentSources[i] == caster.EntityId)
                            {
                                _portentCount--;
                                _portentSources[i] = _portentSources[_portentCount];
                                _portentFar[i] = _portentFar[_portentCount];
                                _portentExpiry[i] = _portentExpiry[_portentCount];
                            }
                        }
                        break;
                    case AidIdyllicManaBurstVisual:
                        _wurmSpreadActive = true;
                        _wurmSpreadEndSec = MathF.Max(_wurmSpreadEndSec, nowSec + 4f);
                        if (cast.TargetEntityId != 0UL)
                            UpsertTracked(_manaBurstHolders, _manaBurstEnds, ref _manaBurstCount, cast.TargetEntityId, nowSec + 4f);
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var now = world.NowSec;
                if (_arcanumActive && now > _arcanumEndSec + 0.5f)
                {
                    _arcanumActive = false;
                    _arcanumHits = 0;
                }
                if (_wurmSpreadActive && now > _wurmSpreadEndSec + 0.5f)
                {
                    _wurmSpreadActive = false;
                    _manaBurstCount = 0;
                }
                for (var i = _manaBurstCount - 1; i >= 0; i--)
                {
                    if (now > _manaBurstEnds[i] + 0.5f)
                    {
                        _manaBurstCount--;
                        _manaBurstHolders[i] = _manaBurstHolders[_manaBurstCount];
                        _manaBurstEnds[i] = _manaBurstEnds[_manaBurstCount];
                    }
                }
                for (var i = _idyllicSlamCount - 1; i >= 0; i--)
                {
                    if (now > _idyllicSlamEnds[i] + 0.5f)
                    {
                        _idyllicSlamCount--;
                        _idyllicSlamIds[i] = _idyllicSlamIds[_idyllicSlamCount];
                        _idyllicSlamEnds[i] = _idyllicSlamEnds[_idyllicSlamCount];
                    }
                }
                if (_meteorCount > 0 && now > _meteorEndSec + 0.5f)
                {
                    _meteorCount = 0;
                    _windKbActive = false;
                    _darkBaitActive = false;
                }
                for (var i = _portentCount - 1; i >= 0; i--)
                {
                    if (now > _portentExpiry[i] + 0.5f)
                    {
                        _portentCount--;
                        _portentSources[i] = _portentSources[_portentCount];
                        _portentFar[i] = _portentFar[_portentCount];
                        _portentExpiry[i] = _portentExpiry[_portentCount];
                    }
                }
                for (var i = 0; i < 8; i++)
                {
                    if (_glareExpiry[i] > 0f && now > _glareExpiry[i] + 0.5f)
                        _glareExpiry[i] = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;
                var dreamOpt = Module.ActiveStrategy.GetOption("p3.idyllic_dream", "std_cw");

                if (_arcanumActive)
                {
                    var end = MathF.Max(_arcanumEndSec, world.NowSec + 0.3f);
                    var arcSnapStart = MathF.Max(world.NowSec, end - 0.35f);
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        ref readonly var m = ref world.Party[i];
                        if (m.EntityId == 0UL || m.IsDead)
                            continue;
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ, 6f, arcSnapStart, end,
                            m.EntityId == selfId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: m.EntityId, id: AidArcadianArcanum ^ unchecked((uint)m.EntityId), actionId: AidArcadianArcanum));
                    }

                    if (world.Player.PartyPosition != PartyPosition.None)
                    {
                        var dir = ResolveDreamClockDir(world.Player.PartyPosition, dreamOpt);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = ArenaCenterXZ + (dir * 13f),
                            RadiusYalms = 2f,
                            TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                            Weight = 2.5f,
                            StartSec = world.NowSec,
                            EndSec = end,
                            IsMandatory = false
                        });
                    }
                }

                // Tracked 20y Idyllic Mana Burst defamations (including Tether 368 advance tracking) -- suppress during Arcanum spreads.
                var manaBurstMask = PartyBitMask.Empty;
                if (!_arcanumActive && _manaBurstCount > 0)
                {
                    for (var i = 0; i < _manaBurstCount; i++)
                    {
                        var hid = _manaBurstHolders[i];
                        if (!world.TryFindActor(hid, out var holder) || holder.IsDead)
                            continue;
                        if (world.TryFindPartySlot(hid, out var hs))
                            manaBurstMask = manaBurstMask.With(hs);
                        var end = MathF.Max(_manaBurstEnds[i], world.NowSec + 0.3f);
                        var burstSnapStart = MathF.Max(world.NowSec, end - 0.35f);
                        var isSelf = hid == selfId;
                        sink.SubmitHazard(HazardSpec.Circle(
                            holder.PosXZ, 20f, burstSnapStart, end,
                            isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: hid, id: AidIdyllicManaBurst ^ unchecked((uint)hid),
                            dangerWeight: 3.5f, actionId: AidIdyllicManaBurst));

                        if (isSelf)
                        {
                            var isWest = world.Player.PartyPosition != PartyPosition.None
                                ? (ChoreographyParsing.Group1Mask & world.Player.PartyPosition.ToMask()) != PartyPositionMask.None
                                : world.Player.PosXZ.X < ArenaCenterXZ.X;
                            var corner = isWest ? new Vector2(84f, 84f) : new Vector2(116f, 84f);
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = corner,
                                RadiusYalms = 2.5f,
                                TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                                Weight = 4f,
                                StartSec = world.NowSec,
                                EndSec = end,
                                IsMandatory = false
                            });
                        }
                    }
                }
                else if (!_arcanumActive && _wurmSpreadActive && world.HasPrimaryBoss)
                {
                    var end = MathF.Max(_wurmSpreadEndSec, world.NowSec + 0.3f);
                    var burstSnapStart = MathF.Max(world.NowSec, end - 0.35f);
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        ref readonly var m = ref world.Party[i];
                        if (m.EntityId == 0UL || m.IsDead)
                            continue;
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ, 20f, burstSnapStart, end,
                            m.EntityId == selfId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: m.EntityId, id: AidIdyllicManaBurst ^ unchecked((uint)m.EntityId),
                            dangerWeight: 3f, actionId: AidIdyllicManaBurst));
                    }
                }

                // Idyllic Heavy Slam stacks (including Tether 369 advance tracking; exclude active Mana Burst defamation holders).
                if (!_arcanumActive && _idyllicSlamCount > 0)
                {
                    Span<ulong> slamIds = stackalloc ulong[4];
                    Span<Vector2> slamPos = stackalloc Vector2[4];
                    Span<PartyPosition> slamRoles = stackalloc PartyPosition[4];
                    Span<float> slamStarts = stackalloc float[4];
                    Span<float> slamEnds = stackalloc float[4];
                    var validCount = 0;
                    for (var i = 0; i < _idyllicSlamCount; i++)
                    {
                        if (!world.TryFindActor(_idyllicSlamIds[i], out var carrier) || carrier.IsDead)
                            continue;
                        slamIds[validCount] = carrier.EntityId;
                        slamPos[validCount] = carrier.PosXZ;
                        slamRoles[validCount] = carrier.PartyPosition;
                        slamStarts[validCount] = world.NowSec;
                        slamEnds[validCount] = MathF.Max(_idyllicSlamEnds[i], world.NowSec + 0.3f);
                        validCount++;
                    }
                    if (validCount > 0)
                    {
                        EmitStackTargets(
                            in world,
                            sink,
                            slamIds,
                            slamPos,
                            slamRoles,
                            slamStarts,
                            slamEnds,
                            validCount,
                            5f,
                            AidIdyllicHeavySlam,
                            AidIdyllicHeavySlam,
                            manaBurstMask,
                            isMandatory: true,
                            weight: 4.5f);
                    }
                }

                if (_meteorCount > 0)
                {
                    var end = MathF.Max(_meteorEndSec, world.NowSec + 0.3f);
                    var isSplit = _idyllicArena.IsSplitArena;
                    var selfWest = world.Player.PosXZ.X < ArenaCenterXZ.X;
                    var islandMask = PartyBitMask.All8;
                    if (isSplit)
                    {
                        islandMask = PartyBitMask.Empty;
                        for (var p = 0; p < world.Party.Length; p++)
                        {
                            ref readonly var pm = ref world.Party[p];
                            var pSlot = pm.PartySlot >= 0 ? pm.PartySlot : p;
                            if ((uint)pSlot >= 8u || pm.IsDead)
                                continue;
                            if ((pm.PosXZ.X < ArenaCenterXZ.X) == selfWest)
                                islandMask = islandMask.With(pSlot);
                        }
                        if (islandMask.IsEmpty && selfSlot >= 0)
                            islandMask = PartyBitMask.FromSlot(selfSlot);
                    }

                    var slots = default(SlotCandidateBuffer8);
                    var slotCount = 0;
                    GoalHintSpec singleGoal = default;
                    var eligibleTowerCount = 0;

                    for (var i = 0; i < _meteorCount; i++)
                    {
                        ref readonly var m = ref _meteors[i];
                        if (isSplit && (m.PosXZ.X < ArenaCenterXZ.X) != selfWest)
                            continue;

                        var forbidden = (m.Element == 1 || m.Element == 2)
                            ? _lightVulnMask
                            : (!_lightVulnMask.IsEmpty ? (PartyBitMask.All8 & ~_lightVulnMask) : PartyBitMask.Empty);
                        var allowed = islandMask & ~forbidden;
                        var selfForbiddenTower = selfSlot >= 0 && forbidden.Has(selfSlot);

                        if (selfForbiddenTower)
                        {
                            // Repel mismatched LightVuln players from forbidden elemental towers.
                            var towerSnapStart = MathF.Max(world.NowSec, end - 0.35f);
                            sink.SubmitHazard(HazardSpec.Circle(
                                m.PosXZ, 3.5f, towerSnapStart, end,
                                HazardCertainty.DeterministicStatic, 0UL,
                                AidCosmicKiss ^ ((uint)i << 8) ^ m.Element,
                                dangerWeight: 3.5f,
                                targetPartyMask: PartyBitMask.FromSlot(selfSlot),
                                actionId: AidCosmicKiss));
                        }
                        else if (slotCount < 8)
                        {
                            eligibleTowerCount++;
                            singleGoal = new GoalHintSpec
                            {
                                Kind = GoalHintKind.SoakDisk,
                                TargetXZ = m.PosXZ,
                                RadiusYalms = 3f,
                                StartSec = world.NowSec,
                                EndSec = end,
                                IsMandatory = true,
                                Weight = 4.5f,
                                TargetPartyMask = allowed
                            };
                            slots[slotCount] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)slotCount,
                                AnchorXZ = m.PosXZ,
                                CoreRadiusYalms = 3f,
                                AllowedPositions = PartyPositionMask.All,
                                ForbiddenPartyMask = forbidden | (PartyBitMask.All8 & ~islandMask),
                                IsVitalSlot = true,
                                MinSoakers = 1,
                                MaxSoakers = 1
                            };
                            slotCount++;
                        }

                        if (_windKbActive && m.Element == 1)
                        {
                            sink.SubmitKinematicsOverride(new KinematicsSpec
                            {
                                Kind = KinematicsKind.Knockback,
                                OriginXZ = m.PosXZ,
                                DistanceYalms = 23.5f,
                                IsRadial = true,
                                ImmuneCanNegate = false,
                                StartSec = world.NowSec,
                                EndSec = end,
                                TargetPartyMask = allowed
                            });
                        }
                        if (_darkBaitActive && m.Element == 2 &&
                            TryFindClosestPartyMember(in world, m.PosXZ, 0UL, farthest: false, out var bait) &&
                            (bait.PosXZ - m.PosXZ).LengthSquared() <= 9f)
                        {
                            var d = bait.PosXZ - m.PosXZ;
                            var darkSnapStart = MathF.Max(world.NowSec, end - 0.35f);
                            sink.SubmitHazard(HazardSpec.Rect(m.PosXZ, MathF.Atan2(d.X, d.Y), 50f, 5f, darkSnapStart, end, id: AidLindwurmsDarkII ^ (uint)i, actionId: AidLindwurmsDarkII));
                        }
                    }

                    if (slotCount == 1 && eligibleTowerCount == 1)
                    {
                        sink.SubmitGoal(in singleGoal);
                    }
                    else if (slotCount >= 2)
                    {
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidCosmicKiss ^ (isSplit && !selfWest ? 0x10u : 0u),
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)slotCount,
                            Slots = slots,
                            ResolveAtSec = end,
                            AllowedPartyMask = islandMask,
                            IsSingleSoakerTowerSet = true
                        });
                    }
                }

                // Lindwurm's Portent (SID 4765 -> 46328 Lindwurm's Glare) 6y player spreads.
                for (var i = 0; i < 8; i++)
                {
                    if (!world.TryGetPartyMember(i, out var gm) || gm.IsDead)
                        continue;
                    var exp = _glareExpiry[i];
                    if (exp <= world.NowSec && world.HasStatus(gm.EntityId, SidLindwurmsPortent))
                        exp = world.NowSec + 5.0f;
                    if (exp <= world.NowSec)
                        continue;
                    var glareSnapStart = MathF.Max(world.NowSec, exp - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        gm.PosXZ, 6f, glareSnapStart, exp,
                        gm.EntityId == selfId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: gm.EntityId,
                        id: AidLindwurmsGlare ^ (uint)i,
                        dangerWeight: 3f,
                        actionId: AidLindwurmsGlare));
                }

                for (var i = 0; i < 8; i++)
                {
                    if ((_doomMask.Bits & (1u << i)) != 0u && world.TryGetPartyMember(i, out var dm) && !dm.IsDead)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.Cleanse,
                            TargetEntityId = dm.EntityId,
                            ActionOrStatusId = SidDoom,
                            TriggerAtSec = world.NowSec + 5f,
                            Severity = 5,
                            HintCode = "m12s_p2_idyllic_doom"
                        });
                    }
                }

                for (var i = 0; i < _portentCount; i++)
                {
                    if (!world.TryFindActor(_portentSources[i], out var src) || src.IsDead)
                        continue;
                    if (!TryFindClosestPartyMember(in world, src.PosXZ, _portentFar[i] ? 0UL : src.EntityId, _portentFar[i], out var tgt))
                        continue;
                    var portentEnd = MathF.Max(_portentExpiry[i], world.NowSec + 0.3f);
                    var portentSnapStart = MathF.Max(world.NowSec, portentEnd - 0.35f);
                    var excludeMask = PartyBitMask.Empty;
                    if (world.TryFindPartySlot(src.EntityId, out var srcSlot) && (uint)srcSlot < 8u)
                        excludeMask = excludeMask.With(srcSlot);
                    if (world.TryFindPartySlot(tgt.EntityId, out var tgtSlot) && (uint)tgtSlot < 8u)
                        excludeMask = excludeMask.With(tgtSlot);
                    var d = tgt.PosXZ - src.PosXZ;
                    sink.SubmitHazard(HazardSpec.Cone(
                        src.PosXZ, MathF.Atan2(d.X, d.Y), 60f, 15f * MathF.PI / 180f,
                        portentSnapStart, portentEnd,
                        HazardCertainty.AllyOwnedDynamic, ownerEntityId: tgt.EntityId,
                        id: AidLindwurmsThunderII ^ ((uint)i << 20),
                        targetPartyMask: PartyBitMask.All8 & ~excludeMask,
                        actionId: AidLindwurmsThunderII));

                    if (src.EntityId == selfId && world.Player.PartyPosition != PartyPosition.None)
                    {
                        var dir = ResolveDreamClockDir(world.Player.PartyPosition, dreamOpt);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = ArenaCenterXZ + (dir * 12f),
                            RadiusYalms = 2f,
                            TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                            Weight = 2f,
                            StartSec = world.NowSec,
                            EndSec = portentEnd,
                            IsMandatory = false
                        });
                    }
                }
            }

            private static void UpsertTracked(ulong[] ids, float[] ends, ref int count, ulong id, float endSec)
            {
                for (var i = 0; i < count; i++)
                {
                    if (ids[i] == id)
                    {
                        ends[i] = endSec;
                        return;
                    }
                }
                if (count < ids.Length)
                {
                    ids[count] = id;
                    ends[count] = endSec;
                    count++;
                }
            }

            private static void RemoveTracked(ulong[] ids, float[] ends, ref int count, ulong targetId, float nowSec)
            {
                if (targetId != 0UL)
                {
                    for (var i = count - 1; i >= 0; i--)
                    {
                        if (ids[i] == targetId)
                        {
                            count--;
                            ids[i] = ids[count];
                            ends[i] = ends[count];
                            return;
                        }
                    }
                }
                for (var i = 0; i < count; i++)
                {
                    if (ends[i] > nowSec + 0.35f)
                        ends[i] = nowSec + 0.35f;
                }
            }

            private static Vector2 ResolveDreamClockDir(PartyPosition pos, string option)
            {
                const float InvSqrt2 = 0.70710678f;
                if (string.Equals(option, "jp_clock", StringComparison.OrdinalIgnoreCase))
                {
                    return pos switch
                    {
                        PartyPosition.MT => new Vector2(0f, -1f),
                        PartyPosition.D4 => new Vector2(InvSqrt2, -InvSqrt2),
                        PartyPosition.D2 => new Vector2(1f, 0f),
                        PartyPosition.H2 => new Vector2(InvSqrt2, InvSqrt2),
                        PartyPosition.ST => new Vector2(0f, 1f),
                        PartyPosition.H1 => new Vector2(-InvSqrt2, InvSqrt2),
                        PartyPosition.D1 => new Vector2(-1f, 0f),
                        PartyPosition.D3 => new Vector2(-InvSqrt2, -InvSqrt2),
                        _ => PartyGroupHelper.GetStandardClockDirectionXZ(pos)
                    };
                }
                if (string.Equals(option, "cn_moogle_dream", StringComparison.OrdinalIgnoreCase))
                {
                    return pos switch
                    {
                        PartyPosition.MT => new Vector2(0f, -1f),
                        PartyPosition.D4 => new Vector2(InvSqrt2, -InvSqrt2),
                        PartyPosition.H2 => new Vector2(1f, 0f),
                        PartyPosition.D2 => new Vector2(InvSqrt2, InvSqrt2),
                        PartyPosition.ST => new Vector2(0f, 1f),
                        PartyPosition.D1 => new Vector2(-InvSqrt2, InvSqrt2),
                        PartyPosition.H1 => new Vector2(-1f, 0f),
                        PartyPosition.D3 => new Vector2(-InvSqrt2, -InvSqrt2),
                        _ => PartyGroupHelper.GetStandardClockDirectionXZ(pos)
                    };
                }
                return PartyGroupHelper.GetStandardClockDirectionXZ(pos);
            }
        }
    }
}

/// <summary>
/// Stateless ECS rule transformer for M12S P1 multi-cutout Grotesquerie Act 3 arenas
/// and P2 twin-island Idyllic Dream split arena (SSEC006 compliant: zero fields).
/// </summary>
public sealed class M12sArenaRuleTransformer : IDutyRuleTransformer
{
    public void Transform(ReadOnlySpan<MechEvent> events, MechWorld world, DutyEcsBlueprint blueprint)
    {
        if (events.IsEmpty)
            return;

        var isPhase2 = blueprint.BaseArena.Shape == ArenaShape.Circle;
        var dirty = false;

        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (isPhase2)
            {
                if (ev.Kind != MechEventKind.MapEffect || ev.Id != 0x21u)
                    continue;
                if (ev.AuxParam == 0x00800040u || ev.AuxParam == 0x02000040u)
                {
                    var bounds = BuildP2TwinIslandsBounds();
                    TriggerRuleSystem.UpsertArenaModifier(
                        world,
                        M12sEncounterScript.ModIdP2TwinIslands,
                        M12sEncounterScript.ModPrioP2TwinIslands,
                        ArenaModifierOp.ReplaceOuter,
                        in bounds,
                        float.NaN);
                }
                else if (ev.AuxParam == 0x01000001u)
                {
                    dirty |= DestroyModifierIfPresent(world, M12sEncounterScript.ModIdP2TwinIslands);
                }
                continue;
            }

            if (ev.Kind == MechEventKind.EventCast && ev.Id == M12sEncounterScript.AidP1Constrictor3)
            {
                dirty |= ClearP1Modifiers(world, keepModifierId: 0);
                continue;
            }

            if (ev.Kind != MechEventKind.MapEffect || ev.Id != 0u)
                continue;

            switch (ev.AuxParam)
            {
                case 0x02000100u:
                case 0x00020001u:
                    dirty |= ApplyP1SplitPhase(world, phase: 1);
                    break;
                case 0x08000400u:
                case 0x00200010u:
                    dirty |= ApplyP1SplitPhase(world, phase: 2);
                    break;
                case 0x00080004u:
                case 0x10000004u:
                    dirty |= ClearP1Modifiers(world, keepModifierId: 0);
                    dirty |= ClearP1PatternToken(world);
                    break;
            }
        }

        if (dirty)
            world.FlushDestroyQueue();
    }

    internal static ArenaBoundsSpec BuildP1ArenaBounds(int phase, int pattern)
    {
        var center = new Vector2(100f, 100f);
        if (phase == 1 && pattern == 1)
        {
            Span<ArenaCutout> holes = stackalloc ArenaCutout[5];
            holes[0] = ArenaCutout.Rect(new Vector2(100f, 100f), 10f, 5f);
            holes[1] = ArenaCutout.Rect(new Vector2(87.5f, 90f), 7.5f, 5f);
            holes[2] = ArenaCutout.Rect(new Vector2(112.5f, 90f), 7.5f, 5f);
            holes[3] = ArenaCutout.Rect(new Vector2(87.5f, 110f), 7.5f, 5f);
            holes[4] = ArenaCutout.Rect(new Vector2(112.5f, 110f), 7.5f, 5f);
            return ArenaBoundsSpec.CustomMultiDiff(center, 20f, 15f, holes);
        }
        if (phase == 1 && pattern == 2)
        {
            Span<ArenaCutout> holes = stackalloc ArenaCutout[5];
            holes[0] = ArenaCutout.Rect(new Vector2(100f, 90f), 10f, 5f);
            holes[1] = ArenaCutout.Rect(new Vector2(100f, 100f), 10f, 5f);
            holes[2] = ArenaCutout.Rect(new Vector2(100f, 110f), 10f, 5f);
            holes[3] = ArenaCutout.Rect(new Vector2(85f, 100f), 5f, 5f);
            holes[4] = ArenaCutout.Rect(new Vector2(115f, 100f), 5f, 5f);
            return ArenaBoundsSpec.CustomMultiDiff(center, 20f, 15f, holes);
        }
        if (phase == 2 && pattern == 1)
        {
            Span<ArenaCutout> holes = stackalloc ArenaCutout[4];
            holes[0] = ArenaCutout.Rect(new Vector2(85f, 90f), 5f, 5f);
            holes[1] = ArenaCutout.Rect(new Vector2(115f, 90f), 5f, 5f);
            holes[2] = ArenaCutout.Rect(new Vector2(85f, 110f), 5f, 5f);
            holes[3] = ArenaCutout.Rect(new Vector2(115f, 110f), 5f, 5f);
            return ArenaBoundsSpec.CustomMultiDiff(center, 20f, 15f, holes);
        }
        if (phase == 2 && pattern == 2)
        {
            Span<ArenaCutout> holes = stackalloc ArenaCutout[4];
            holes[0] = ArenaCutout.Rect(new Vector2(100f, 90f), 5f, 5f);
            holes[1] = ArenaCutout.Rect(new Vector2(100f, 110f), 5f, 5f);
            holes[2] = ArenaCutout.Rect(new Vector2(85f, 100f), 5f, 5f);
            holes[3] = ArenaCutout.Rect(new Vector2(115f, 100f), 5f, 5f);
            return ArenaBoundsSpec.CustomMultiDiff(center, 20f, 15f, holes);
        }
        return ArenaBoundsSpec.Rect(center, 20f, 15f, 0f);
    }

    internal static ArenaBoundsSpec BuildP2TwinIslandsBounds() => M12sEncounterScript.P2TwinIslandsBounds;

    private static bool ApplyP1SplitPhase(MechWorld world, int phase)
    {
        var tokenIdx = world.TellTokens.Find(M12sEncounterScript.TokenTagP1Pattern);
        if (tokenIdx < 0)
            return false;
        var pattern = world.TellTokens.ValueByte[tokenIdx];
        if (pattern is not (1 or 2))
            return false;

        var (modId, prio) = (phase, pattern) switch
        {
            (1, 1) => (M12sEncounterScript.ModIdP1SplitP1Pattern1, M12sEncounterScript.ModPrioP1SplitP1Pattern1),
            (1, 2) => (M12sEncounterScript.ModIdP1SplitP1Pattern2, M12sEncounterScript.ModPrioP1SplitP1Pattern2),
            (2, 1) => (M12sEncounterScript.ModIdP1SplitP2Pattern1, M12sEncounterScript.ModPrioP1SplitP2Pattern1),
            _ => (M12sEncounterScript.ModIdP1SplitP2Pattern2, M12sEncounterScript.ModPrioP1SplitP2Pattern2)
        };

        var dirty = ClearP1Modifiers(world, keepModifierId: modId);
        var bounds = BuildP1ArenaBounds(phase, pattern);
        TriggerRuleSystem.UpsertArenaModifier(world, modId, prio, ArenaModifierOp.ReplaceOuter, in bounds, float.NaN);
        return dirty;
    }

    private static bool ClearP1Modifiers(MechWorld world, ushort keepModifierId)
    {
        var dirty = false;
        if (keepModifierId != M12sEncounterScript.ModIdP1SplitP1Pattern1)
            dirty |= DestroyModifierIfPresent(world, M12sEncounterScript.ModIdP1SplitP1Pattern1);
        if (keepModifierId != M12sEncounterScript.ModIdP1SplitP1Pattern2)
            dirty |= DestroyModifierIfPresent(world, M12sEncounterScript.ModIdP1SplitP1Pattern2);
        if (keepModifierId != M12sEncounterScript.ModIdP1SplitP2Pattern1)
            dirty |= DestroyModifierIfPresent(world, M12sEncounterScript.ModIdP1SplitP2Pattern1);
        if (keepModifierId != M12sEncounterScript.ModIdP1SplitP2Pattern2)
            dirty |= DestroyModifierIfPresent(world, M12sEncounterScript.ModIdP1SplitP2Pattern2);
        return dirty;
    }

    private static bool ClearP1PatternToken(MechWorld world)
    {
        var tokenIdx = world.TellTokens.Find(M12sEncounterScript.TokenTagP1Pattern);
        if (tokenIdx < 0)
            return false;
        world.MarkDestroyBySlot(world.TellTokens.DenseToSlot[tokenIdx]);
        return true;
    }

    private static bool DestroyModifierIfPresent(MechWorld world, ushort modifierId)
    {
        var idx = world.ArenaModifiers.FindByModifierId(modifierId);
        if (idx < 0)
            return false;
        world.MarkDestroyBySlot(world.ArenaModifiers.DenseToSlot[idx]);
        return true;
    }
}
