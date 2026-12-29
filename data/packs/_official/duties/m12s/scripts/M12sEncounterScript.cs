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
            ActivatePersistentComponent(new P1SimpleAoesAndIconsComponent(this));
            ActivatePersistentComponent(new P1BurstComponent(this));
            ActivatePersistentComponent(new P1MortalSlayerComponent(this));
            ActivatePersistentComponent(new P1GrotesquerieAct1Component(this));
            ActivatePersistentComponent(new P1CruelCoilAndConstrictorComponent(this));
            ActivatePersistentComponent(new P1GrotesquerieAct2TowersComponent(this));
            ActivatePersistentComponent(new P1GrotesquerieAct3Component(this));
            ActivatePersistentComponent(new P1SplitAndVenomousScourgeComponent(this));
            ActivatePersistentComponent(new P1CurtainCallAndSlaughtershedComponent(this));
        }

        private sealed class P1SimpleAoesAndIconsComponent(EncounterModule module) : EncounterComponent(module)
        {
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
            private const uint AidDramaticLysis4 = 46292u;
            private const uint AidFourthWallFusion1 = 46293u;
            private const uint AidVisceralBurst = 46294u;
            private const uint AidDonut46395 = 46395u;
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
                AidPhagocyteSpotlight1, AidDramaticLysis4, AidFourthWallFusion1, AidVisceralBurst,
                AidDonut46395,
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
                    case AidDramaticLysis1: shape = HazardShape.Circle; p1 = 9f; break;
                    case AidDramaticLysis2: shape = HazardShape.Circle; p1 = 4f; break;
                    case AidDonut46395: shape = HazardShape.Donut; p1 = 30f; p2 = 20f; break;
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
                    RemoveIconsById(IconFourthWallFusion1);
                else if (aid == AidFourthWallFusion2)
                    RemoveIconsById(IconFourthWallFusion2);
                else if (aid == AidVisceralBurst)
                    RemoveIconsById(IconVisceralBurst);
                else if (aid == AidDramaticLysis4)
                    RemoveIconsById(IconDramaticLysis);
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

            private void RemoveIconsById(uint iconId)
            {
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

                    HazardSpec h = c.Shape switch
                    {
                        HazardShape.Donut => HazardSpec.Donut(c.Origin, c.Param2, c.Param1, c.StartSec, c.EndSec, id: c.ActionId, actionId: c.ActionId),
                        HazardShape.Cone => HazardSpec.Cone(c.Origin, c.Facing, c.Param1, c.Param2, c.StartSec, c.EndSec, id: c.ActionId, actionId: c.ActionId),
                        HazardShape.Rect => HazardSpec.Rect(c.Origin, c.Facing, c.Param1, c.Param2, c.StartSec, c.EndSec, id: c.ActionId, actionId: c.ActionId),
                        _ => HazardSpec.Circle(c.Origin, c.Param1, c.StartSec, c.EndSec, id: c.ActionId, actionId: c.ActionId)
                    };
                    sink.SubmitHazard(in h);
                }

                var stackSlots = default(SlotCandidateBuffer8);
                var stackCount = 0;
                GoalHintSpec singleStackGoal = default;
                for (var i = 0; i < _iconCount; i++)
                {
                    ref readonly var ic = ref _icons[i];
                    if (!world.TryFindActor(ic.TargetId, out var target))
                        continue;
                    if (ic.IsStack)
                    {
                        if (ic.TargetId != world.Player.EntityId)
                        {
                            singleStackGoal = new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = target.PosXZ,
                                TargetEntityId = ic.TargetId,
                                RadiusYalms = ic.Radius,
                                StartSec = ic.StartSec,
                                EndSec = ic.EndSec,
                                Weight = 1.5f,
                                TargetPartyMask = PartyBitMask.All8
                            };
                            if (stackCount < 8)
                            {
                                stackSlots[stackCount] = new SlotCandidateSpec
                                {
                                    SlotIndex = (byte)stackCount,
                                    AnchorXZ = target.PosXZ,
                                    CoreRadiusYalms = ic.Radius,
                                    AllowedPositions = PartyPositionMask.All,
                                    IsVitalSlot = false
                                };
                                stackCount++;
                            }
                        }
                    }
                    else
                    {
                        var isSelf = ic.TargetId == world.Player.EntityId;
                        sink.SubmitHazard(HazardSpec.Circle(
                            target.PosXZ, ic.Radius, ic.StartSec, ic.EndSec,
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
                if (stackCount == 1)
                    sink.SubmitGoal(in singleStackGoal);
                else if (stackCount >= 2)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidDramaticLysis4,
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
                    sink.SubmitHazard(HazardSpec.Circle(_origins[i], 12f, world.NowSec, _endSec[i], id: AidBurst, actionId: AidBurst));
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
                for (var i = 0; i < _orbCount; i++)
                {
                    ref readonly var orb = ref _orbs[i];
                    if (orb.Baited)
                        continue;
                    if (!TryFindClosestPartyMember(in world, orb.PosXZ, 0UL, farthest: false, out var closest))
                        continue;
                    var isSelf = closest.EntityId == world.Player.EntityId;
                    sink.SubmitHazard(HazardSpec.Circle(
                        closest.PosXZ, 6f, world.NowSec, endSec,
                        isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: closest.EntityId,
                        id: (orb.IsPurple ? AidMortalSlayer2 : AidMortalSlayer1) ^ ((uint)i << 20),
                        dangerWeight: 3.5f,
                        actionId: orb.IsPurple ? AidMortalSlayer2 : AidMortalSlayer1));
                }

                if (_purpleLeft >= 0 && world.HasStatus(world.Player.EntityId, SidPoisonVuln))
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Mitigation,
                        TargetEntityId = world.Player.EntityId,
                        ActionOrStatusId = SidPoisonVuln,
                        TriggerAtSec = endSec,
                        Severity = 3,
                        HintCode = "m12s_p1_mortal_slayer_vuln"
                    });
                }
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
            private ulong _sharedTargetId;
            private float _sharedExpiry;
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
                _sharedTargetId = 0UL;
                _sharedExpiry = 0f;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot < 8u)
                    _slotEntity[slot] = actor.EntityId;

                if (status.StatusId == SidBurstingGrotesquerie && (uint)slot < 8u)
                    _burstExpiry[slot] = nowSec + MathF.Max(0.5f, status.RemainingSec);
                else if (status.StatusId == SidSharedGrotesquerie)
                {
                    _sharedTargetId = actor.EntityId;
                    _sharedExpiry = nowSec + MathF.Max(0.5f, status.RemainingSec);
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
                else if (status.StatusId == SidSharedGrotesquerie && _sharedTargetId == actor.EntityId)
                {
                    _sharedTargetId = 0UL;
                    _sharedExpiry = 0f;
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
                    _sharedTargetId = 0UL;
                    _sharedExpiry = 0f;
                }
                else if (cast.ActionId == AidHemorrhagicProjection0 || cast.ActionId == AidHemorrhagicProjection1 || cast.ActionId == AidHemorrhagicProjection2)
                {
                    for (var i = 0; i < 8; i++)
                    {
                        _dirExtra[i] = 0;
                        _directedExpiry[i] = 0f;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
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
                    var isSelf = m.EntityId == world.Player.EntityId;
                    sink.SubmitHazard(HazardSpec.Circle(
                        m.PosXZ, 6f, world.NowSec, exp,
                        isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: m.EntityId, id: AidDramaticLysis0, actionId: AidDramaticLysis0));
                }

                if (_sharedTargetId != 0UL)
                {
                    var rem = _sharedExpiry - world.NowSec;
                    if (rem > 0f && rem <= ShowThresholdSec && world.TryFindActor(_sharedTargetId, out var st) && !st.IsDead)
                    {
                        if (_sharedTargetId != world.Player.EntityId)
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = st.PosXZ,
                                TargetEntityId = _sharedTargetId,
                                RadiusYalms = 6f,
                                StartSec = world.NowSec,
                                EndSec = _sharedExpiry,
                                Weight = 1.5f,
                                TargetPartyMask = PartyBitMask.All8
                            });
                        }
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
                    sink.SubmitHazard(HazardSpec.Cone(
                        m.PosXZ, facing, 60f, 15f * MathF.PI / 180f, world.NowSec, exp,
                        isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: m.EntityId, id: AidHemorrhagicProjection0, actionId: AidHemorrhagicProjection0));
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
                    sink.SubmitHazard(HazardSpec.Circle(ArenaCenterXZ, 13f, world.NowSec, MathF.Max(_constrictorEndSec, world.NowSec + 0.3f), id: AidConstrictor3, actionId: AidConstrictor3));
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
                        sink.SubmitHazard(HazardSpec.Circle(
                            _vesselPos[i], 3f, world.NowSec, world.NowSec + 5f,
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
                    if (_pattern == 1)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 95f), 0f, 10f, 10f, world.NowSec, _aoeEndSec, id: AidFeralFission, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(85f, 85f), 0f, 10f, 10f, world.NowSec, _aoeEndSec, id: AidFeralFission, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(115f, 85f), 0f, 10f, 10f, world.NowSec, _aoeEndSec, id: AidFeralFission, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(85f, 105f), 0f, 10f, 10f, world.NowSec, _aoeEndSec, id: AidFeralFission, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(115f, 105f), 0f, 10f, 10f, world.NowSec, _aoeEndSec, id: AidFeralFission, actionId: AidFeralFission));
                    }
                    else if (_pattern == 2)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 85f), 0f, 10f, 10f, world.NowSec, _aoeEndSec, id: AidFeralFission, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 95f), 0f, 10f, 10f, world.NowSec, _aoeEndSec, id: AidFeralFission, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 105f), 0f, 10f, 10f, world.NowSec, _aoeEndSec, id: AidFeralFission, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(85f, 95f), 0f, 10f, 5f, world.NowSec, _aoeEndSec, id: AidFeralFission, actionId: AidFeralFission));
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(115f, 95f), 0f, 10f, 5f, world.NowSec, _aoeEndSec, id: AidFeralFission, actionId: AidFeralFission));
                    }
                }

                for (var i = 0; i < 8; i++)
                {
                    var rem = _mitoticExpiry[i] - world.NowSec;
                    if (_mitoticExpiry[i] > 0f && rem > 0f && rem < 3f && world.TryGetPartyMember(i, out var m) && !m.IsDead)
                    {
                        var isSelf = m.EntityId == world.Player.EntityId;
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ, 9f, world.NowSec, _mitoticExpiry[i],
                            isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: m.EntityId, id: AidDramaticLysis1, actionId: AidDramaticLysis1));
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
                    sink.SubmitHazard(HazardSpec.Rect(_dragonPos[i], facing, 60f, 5f, world.NowSec, MathF.Max(_dragonEnd[i], world.NowSec + 0.5f), id: AidSplitScourge1, actionId: AidSplitScourge1));
                }

                if (_venomousEndSec > world.NowSec)
                {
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
                            sink.SubmitHazard(HazardSpec.Circle(w.PosXZ, 5f, world.NowSec, _venomousEndSec,
                                w.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: w.EntityId, id: AidVenomousScourge, actionId: AidVenomousScourge));
                    }
                    for (var i = count - 1; i >= 0 && i >= count - 3; i--)
                    {
                        if (xs[i] > ArenaCenterXZ.X && world.TryGetPartyMember(slots[i], out var e))
                            sink.SubmitHazard(HazardSpec.Circle(e.PosXZ, 5f, world.NowSec, _venomousEndSec,
                                e.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: e.EntityId, id: AidVenomousScourge, actionId: AidVenomousScourge));
                    }
                }
            }
        }

        private sealed class P1CurtainCallAndSlaughtershedComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SidBurstingGrotesquerie = 4761u;
            private const uint SidRottingFlesh = 4763u;
            private const uint SidBondsOfFleshAlpha = 4752u;
            private const uint SidUnbreakableFleshAlpha = 4753u;

            private const uint AidSerpWE = 46283u;
            private const uint AidSerpEW = 46285u;
            private const uint AidSerp2 = 47548u;
            private const uint AidRaptorWE = 46284u;
            private const uint AidRaptorEW = 46286u;
            private const uint AidRaptor2 = 47559u;

            private const float FirstDelaySec = 15f;
            private const float SecondDelaySec = 17f;
            private const float PreviewSec = 8f;

            private static readonly Vector2 SerpWest = new(90f, 85f);
            private static readonly Vector2 SerpEast = new(110f, 85f);
            private static readonly Vector2 KbWest = new(82f, 89f);
            private static readonly Vector2 KbEast = new(118f, 89f);

            private readonly float[] _burstExpiry = new float[8];
            private readonly float[] _rottingExpiry = new float[8];
            private readonly bool[] _bondsAlpha = new bool[8];
            private readonly bool[] _unbreakableAlpha = new bool[8];
            private float _chainActivationSec;

            private readonly Vector2[] _serpPos = new Vector2[4];
            private readonly float[] _serpEnd = new float[4];
            private int _serpCount;

            private readonly Vector2[] _kbPos = new Vector2[4];
            private readonly float[] _kbEnd = new float[4];
            private int _kbCount;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSerpWE);
                sink.RegisterOwnedActionId(AidSerpEW);
                sink.RegisterOwnedActionId(AidRaptorWE);
                sink.RegisterOwnedActionId(AidRaptorEW);
            }

            public override void Reset()
            {
                for (var i = 0; i < 8; i++)
                {
                    _burstExpiry[i] = 0f;
                    _rottingExpiry[i] = 0f;
                    _bondsAlpha[i] = false;
                    _unbreakableAlpha[i] = false;
                }
                _chainActivationSec = 0f;
                _serpCount = 0;
                _kbCount = 0;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                switch (status.StatusId)
                {
                    case SidBurstingGrotesquerie: _burstExpiry[slot] = nowSec + MathF.Max(0.5f, status.RemainingSec); break;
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
                    case SidBurstingGrotesquerie: _burstExpiry[slot] = 0f; break;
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

                for (var i = 0; i < 8; i++)
                {
                    if (_rottingExpiry[i] > world.NowSec && world.TryGetPartyMember(i, out var m) && !m.IsDead)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ, 6f, world.NowSec, _rottingExpiry[i],
                            m.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: m.EntityId, id: SidRottingFlesh, actionId: SidRottingFlesh));
                    }
                }

                if (_serpCount > 0)
                {
                    var dt = _serpEnd[0] - world.NowSec;
                    if (dt <= PreviewSec && dt > -0.5f)
                        sink.SubmitHazard(HazardSpec.Rect(_serpPos[0], 0f, 30f, 10f, world.NowSec, MathF.Max(_serpEnd[0], world.NowSec + 0.3f), id: AidSerp2, actionId: AidSerp2));
                    if (_serpCount > 1 && _serpEnd[1] - world.NowSec <= PreviewSec)
                        sink.SubmitFutureHazard(HazardSpec.Rect(_serpPos[1], 0f, 30f, 10f, MathF.Max(_serpEnd[0], world.NowSec), _serpEnd[1], id: AidSerp2, actionId: AidSerp2));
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
            ActivatePersistentComponent(new P2IdyllicDreamArenaAndStoredAoesComponent(this));
            ActivatePersistentComponent(new P2IdyllicDreamMechanicsComponent(this));
        }

        private sealed class P2SimpleAoesAndTankbustersComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidSnakingKick = 46375u;
            private const uint AidWingedScourge = 46300u;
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
                sink.RegisterOwnedActionId(AidWingedScourge);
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
                    case AidWingedScourge:
                        shape = HazardShape.Cone; p1 = 50f; p2 = 15f * MathF.PI / 180f; break;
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
                    var h = c.Shape == HazardShape.Cone
                        ? HazardSpec.Cone(c.Origin, c.Facing, c.Param1, c.Param2, c.StartSec, c.EndSec, id: c.ActionId, actionId: c.ActionId)
                        : HazardSpec.Circle(c.Origin, c.Param1, c.StartSec, c.EndSec, id: c.ActionId, actionId: c.ActionId);
                    sink.SubmitHazard(in h);
                }

                if (_sobatTargetId != 0UL && world.HasPrimaryBoss && world.TryFindActor(_sobatTargetId, out var bt))
                {
                    var d = bt.PosXZ - world.PrimaryBoss.PosXZ;
                    var facing = MathF.Atan2(d.X, d.Y);
                    sink.SubmitHazard(HazardSpec.Cone(
                        world.PrimaryBoss.PosXZ, facing, 40f, MathF.PI * 0.5f,
                        world.NowSec, MathF.Max(_sobatEndSec, world.NowSec + 0.3f),
                        HazardCertainty.AllyOwnedDynamic, ownerEntityId: _sobatTargetId, id: AidDoubleSobatBuster1, actionId: AidDoubleSobatBuster1));
                }

                if (_esotericPending || _esotericFutureEndSec > world.NowSec)
                {
                    var isFuture = !_esotericPending;
                    var start = isFuture ? _esotericFutureStartSec : world.NowSec;
                    var end = isFuture ? _esotericFutureEndSec : MathF.Max(_esotericEndSec, world.NowSec + 0.3f);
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

            private struct BaitCaster
            {
                public ulong EntityId;
                public Vector2 Origin;
                public bool IsStack;
                public float EndSec;
            }

            private readonly BaitCaster[] _firstBaits = new BaitCaster[4];
            private int _firstCount;
            private readonly BaitCaster[] _secondBaits = new BaitCaster[4];
            private int _secondCount;

            private readonly ulong[] _coneCloneIds = new ulong[4];
            private int _coneCloneCount;
            private readonly Vector2[] _coneOrigins = new Vector2[4];
            private readonly float[] _coneEndSec = new float[4];
            private int _coneOriginCount;
            private float _coneOrientationRad;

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

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidTopTierSlamCast:
                    case AidMightyMagicCast:
                        var isStack = cast.ActionId == AidTopTierSlamCast;
                        if (_firstCount < _firstBaits.Length)
                        {
                            _firstBaits[_firstCount++] = new BaitCaster
                            {
                                EntityId = caster.EntityId,
                                Origin = caster.PosXZ,
                                IsStack = isStack,
                                EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 1f
                            };
                        }
                        if (_numFireFirst < 1 || _numDarkFirst < 2)
                        {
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
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidTopTierSlamStack:
                        RemoveByStackFlag(_firstBaits, ref _firstCount, true);
                        RemoveByStackFlag(_secondBaits, ref _secondCount, true);
                        _numFireFirst++;
                        break;

                    case AidMightyMagicSpread:
                        RemoveByStackFlag(_firstBaits, ref _firstCount, false);
                        RemoveByStackFlag(_secondBaits, ref _secondCount, false);
                        _numDarkFirst++;
                        break;

                    case AidWingedScourge:
                        _coneOriginCount = 0;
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

            private static void RemoveByStackFlag(BaitCaster[] arr, ref int count, bool isStack)
            {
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
                for (var i = 0; i < _coneOriginCount; i++)
                {
                    var end = MathF.Max(_coneEndSec[i], world.NowSec + 0.3f);
                    sink.SubmitHazard(HazardSpec.Cone(_coneOrigins[i], _coneOrientationRad, 50f, halfAngle, world.NowSec, end, id: AidWingedScourge, actionId: AidWingedScourge));
                    sink.SubmitHazard(HazardSpec.Cone(_coneOrigins[i], _coneOrientationRad + MathF.PI, 50f, halfAngle, world.NowSec, end, id: AidWingedScourge, actionId: AidWingedScourge));
                }
            }

            private void EmitBaitList(in EncounterWorldView world, IMechanicSink sink, BaitCaster[] baits, int count, bool checkVuln)
            {
                var stackSlots = default(SlotCandidateBuffer8);
                var stackCount = 0;
                GoalHintSpec singleStackGoal = default;
                for (var i = 0; i < count; i++)
                {
                    ref readonly var b = ref baits[i];
                    if (world.NowSec > b.EndSec + 0.5f)
                        continue;
                    var origin = world.TryFindActor(b.EntityId, out var c) ? c.PosXZ : b.Origin;
                    var end = MathF.Max(b.EndSec, world.NowSec + 0.3f);
                    if (!TryFindClosestPartyMember(in world, origin, 0UL, farthest: false, out var first))
                        continue;

                    if (b.IsStack)
                    {
                        var forbidden = checkVuln ? _fireVulnMask : PartyBitMask.Empty;
                        var allowed = PartyBitMask.All8 & ~forbidden;
                        if (first.EntityId != world.Player.EntityId)
                        {
                            singleStackGoal = new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = first.PosXZ,
                                TargetEntityId = first.EntityId,
                                RadiusYalms = 5f,
                                StartSec = world.NowSec,
                                EndSec = end,
                                Weight = 1.5f,
                                TargetPartyMask = allowed
                            };
                            if (stackCount < 8)
                            {
                                stackSlots[stackCount] = new SlotCandidateSpec
                                {
                                    SlotIndex = (byte)stackCount,
                                    AnchorXZ = first.PosXZ,
                                    CoreRadiusYalms = 5f,
                                    AllowedPositions = PartyPositionMask.All,
                                    ForbiddenPartyMask = forbidden,
                                    IsVitalSlot = false
                                };
                                stackCount++;
                            }
                        }
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            first.PosXZ, 5f, world.NowSec, end,
                            first.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: first.EntityId, id: AidMightyMagicSpread, actionId: AidMightyMagicSpread));
                        if (TryFindClosestPartyMember(in world, origin, first.EntityId, farthest: false, out var second))
                        {
                            sink.SubmitHazard(HazardSpec.Circle(
                                second.PosXZ, 5f, world.NowSec, end,
                                second.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: second.EntityId, id: AidMightyMagicSpread, actionId: AidMightyMagicSpread));
                        }
                    }
                }
                if (stackCount == 1)
                    sink.SubmitGoal(in singleStackGoal);
                else if (stackCount >= 2)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidMightyMagicSpread,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)stackCount,
                        Slots = stackSlots,
                        ResolveAtSec = singleStackGoal.EndSec,
                        AllowedPartyMask = singleStackGoal.TargetPartyMask
                    });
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
            private bool _heavySlamActive;
            private float _heavySlamEndSec;
            private bool _coneActive;
            private float _coneEndSec;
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
                _heavySlamActive = false;
                _coneActive = false;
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
                        _manaBurstActive = false;
                        _heavySlamActive = true;
                        _heavySlamEndSec = nowSec + 5.5f;
                        _coneActive = true;
                        _coneEndSec = nowSec + 7.3f;
                        break;
                    case AidHeavySlam:
                        _heavySlamActive = false;
                        break;
                    case AidHemorrhagicProjection:
                        _coneActive = false;
                        break;
                    case AidFirefallSplashReplay:
                    case AidManaBurstReplay:
                    case AidHeavySlamReplay:
                    case AidHemorrhagicProjectionReplay:
                        if (!_idyllicStarted)
                        {
                            for (var i = 0; i < _replayCount; i++)
                            {
                                if (!_replays[i].Resolved)
                                {
                                    _replays[i].Resolved = true;
                                    break;
                                }
                            }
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
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_firefallActive)
                {
                    var end = MathF.Max(_firefallEndSec, world.NowSec + 0.3f);
                    for (var i = 0; i < 8; i++)
                    {
                        if (_shapeBySlot[i] == 1 && world.TryGetPartyMember(i, out var m) && !m.IsDead)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(
                                m.PosXZ, 5f, world.NowSec, end,
                                m.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: m.EntityId, id: AidFirefallSplash, actionId: AidFirefallSplash));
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
                        var end = MathF.Max(_scaldingEndSec, world.NowSec + 0.3f);
                        var emitted = 0;
                        for (var i = 0; i < world.Party.Length && emitted < 4; i++)
                        {
                            ref readonly var m = ref world.Party[i];
                            if (m.EntityId == 0UL || m.IsDead)
                                continue;
                            var d = m.PosXZ - origin;
                            if (d.LengthSquared() < 0.25f)
                                continue;
                            sink.SubmitHazard(HazardSpec.Cone(
                                origin, MathF.Atan2(d.X, d.Y), 50f, 5f * MathF.PI / 180f,
                                world.NowSec, end, id: AidScaldingWaves, actionId: AidScaldingWaves));
                            emitted++;
                        }
                    }
                }

                if (_manaBurstActive)
                {
                    var end = MathF.Max(_manaBurstEndSec, world.NowSec + 0.3f);
                    for (var i = 0; i < 8; i++)
                    {
                        if (_shapeBySlot[i] == 3 && world.TryGetPartyMember(i, out var m) && !m.IsDead)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(
                                m.PosXZ, 20f, world.NowSec, end,
                                m.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: m.EntityId, id: AidManaBurstAOE, actionId: AidManaBurstAOE));
                        }
                    }
                }

                if (_heavySlamActive)
                {
                    var end = MathF.Max(_heavySlamEndSec, world.NowSec + 0.3f);
                    var slots = default(SlotCandidateBuffer8);
                    var slotCount = 0;
                    GoalHintSpec singleGoal = default;
                    for (var i = 0; i < 8; i++)
                    {
                        if (_shapeBySlot[i] == 4 && world.TryGetPartyMember(i, out var m) && !m.IsDead && m.EntityId != world.Player.EntityId)
                        {
                            singleGoal = new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = m.PosXZ,
                                TargetEntityId = m.EntityId,
                                RadiusYalms = 5f,
                                StartSec = world.NowSec,
                                EndSec = end,
                                Weight = 1.2f,
                                TargetPartyMask = PartyBitMask.All8
                            };
                            if (slotCount < 8)
                            {
                                slots[slotCount] = new SlotCandidateSpec
                                {
                                    SlotIndex = (byte)slotCount,
                                    AnchorXZ = m.PosXZ,
                                    CoreRadiusYalms = 5f,
                                    AllowedPositions = PartyPositionMask.All,
                                    IsVitalSlot = false
                                };
                                slotCount++;
                            }
                        }
                    }
                    if (slotCount == 1)
                        sink.SubmitGoal(in singleGoal);
                    else if (slotCount >= 2)
                    {
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = 0x12504u,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)slotCount,
                            Slots = slots,
                            ResolveAtSec = end,
                            AllowedPartyMask = PartyBitMask.All8
                        });
                    }
                }

                if (_coneActive)
                {
                    var end = MathF.Max(_coneEndSec, world.NowSec + 0.3f);
                    for (var i = 0; i < 8; i++)
                    {
                        if (_shapeBySlot[i] == 2 && world.TryGetPartyMember(i, out var m) && !m.IsDead)
                        {
                            sink.SubmitHazard(HazardSpec.Cone(
                                m.PosXZ, m.FacingRad, 50f, 22.5f * MathF.PI / 180f,
                                world.NowSec, end,
                                m.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                                ownerEntityId: m.EntityId, id: AidHemorrhagicProjection, actionId: AidHemorrhagicProjection));
                        }
                    }
                }

                var shown = 0;
                for (var i = 0; i < _replayCount && shown < 4; i++)
                {
                    ref readonly var r = ref _replays[i];
                    if (r.Resolved)
                        continue;
                    var end = MathF.Max(r.EndSec, world.NowSec + 0.3f);
                    switch (r.Shape)
                    {
                        case 1:
                            sink.SubmitHazard(HazardSpec.Circle(r.PosXZ, 5f, world.NowSec, end, id: AidFirefallSplashReplay, actionId: AidFirefallSplashReplay));
                            break;
                        case 2:
                            sink.SubmitHazard(HazardSpec.Cone(r.PosXZ, r.FacingRad, 50f, 22.5f * MathF.PI / 180f, world.NowSec, end, id: AidHemorrhagicProjectionReplay, actionId: AidHemorrhagicProjectionReplay));
                            break;
                        case 3:
                            sink.SubmitHazard(HazardSpec.Circle(r.PosXZ, 20f, world.NowSec, end, id: AidManaBurstReplay, actionId: AidManaBurstReplay));
                            break;
                        case 4:
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.SoakDisk,
                                TargetXZ = r.PosXZ,
                                RadiusYalms = 5f,
                                StartSec = world.NowSec,
                                EndSec = end,
                                IsMandatory = true,
                                Weight = 1.5f,
                                TargetPartyMask = PartyBitMask.All8
                            });
                            break;
                    }
                    shown++;
                }

                if (_netherwrathActive && world.HasPrimaryBoss)
                {
                    var bossPos = world.PrimaryBoss.PosXZ;
                    var end = MathF.Max(_netherwrathEndSec, world.NowSec + 0.3f);
                    if (TryFindClosestPartyMember(in world, bossPos, 0UL, _netherwrathFar, out var first))
                    {
                        if (first.EntityId != world.Player.EntityId)
                            sink.SubmitGoal(new GoalHintSpec { Kind = GoalHintKind.StackOnAlly, TargetXZ = first.PosXZ, TargetEntityId = first.EntityId, RadiusYalms = 6f, StartSec = world.NowSec, EndSec = end, Weight = 1.5f, TargetPartyMask = PartyBitMask.All8 });
                        if (TryFindClosestPartyMember(in world, bossPos, first.EntityId, _netherwrathFar, out var second) && second.EntityId != world.Player.EntityId)
                            sink.SubmitGoal(new GoalHintSpec { Kind = GoalHintKind.StackOnAlly, TargetXZ = second.PosXZ, TargetEntityId = second.EntityId, RadiusYalms = 6f, StartSec = world.NowSec, EndSec = end, Weight = 1.5f, TargetPartyMask = PartyBitMask.All8 });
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
            private bool _swapped;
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
                _swapped = false;
                _netherworldActive = false;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var slot = actor.PartySlot;
                if ((uint)slot >= 8u)
                    return;
                if (status.StatusId == SidMutationA)
                    _mutationAMask = _mutationAMask.With(slot);
                else if (status.StatusId == SidMutationB)
                    _mutationBMask = _mutationBMask.With(slot);
                else if (status.StatusId == SidMutatingCells)
                    _swapped = true;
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
                _ = _swapped;
                _ = _mutationBMask;
                if (_activeWave == 0)
                    EmitWave(in world, sink, _holeWave0, _holeWave0Side, _holeWave0Count, _wave1EndSec);
                else if (_activeWave == 1)
                    EmitWave(in world, sink, _holeWave1, _holeWave1Side, _holeWave1Count, _wave2EndSec);

                if (_netherworldActive && world.HasPrimaryBoss)
                {
                    if (TryFindClosestPartyMember(in world, world.PrimaryBoss.PosXZ, 0UL, _netherworldFar, out var target) &&
                        target.EntityId != world.Player.EntityId)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = target.PosXZ,
                            TargetEntityId = target.EntityId,
                            RadiusYalms = 6f,
                            StartSec = world.NowSec,
                            EndSec = MathF.Max(_netherworldEndSec, world.NowSec + 0.3f),
                            Weight = 1.5f,
                            TargetPartyMask = PartyBitMask.All8 & ~_mutationAMask
                        });
                    }
                }
            }

            private static void EmitWave(in EncounterWorldView world, IMechanicSink sink, byte[] shapes, byte[] sides, int count, float endSec)
            {
                var end = MathF.Max(endSec, world.NowSec + 0.3f);
                var halfCone = MathF.PI / 3f;
                for (var i = 0; i < count; i++)
                {
                    var origin = new Vector2(sides[i] == 0 ? 90f : 110f, 100f);
                    switch (shapes[i])
                    {
                        case 1:
                            sink.SubmitHazard(HazardSpec.Circle(origin, 8f, world.NowSec, end, id: AidWaterIII, actionId: AidWaterIII));
                            break;
                        case 2:
                            sink.SubmitHazard(HazardSpec.Donut(origin, 5f, 60f, world.NowSec, end, id: AidAeroIII, actionId: AidAeroIII));
                            break;
                        case 3:
                            sink.SubmitHazard(HazardSpec.Cone(origin, 0f, 40f, halfCone, world.NowSec, end, id: AidThunderII, actionId: AidThunderII));
                            sink.SubmitHazard(HazardSpec.Cone(origin, MathF.PI, 40f, halfCone, world.NowSec, end, id: AidThunderII, actionId: AidThunderII));
                            break;
                        case 4:
                            sink.SubmitHazard(HazardSpec.Cone(origin, MathF.PI * 0.5f, 40f, halfCone, world.NowSec, end, id: AidFireII, actionId: AidFireII));
                            sink.SubmitHazard(HazardSpec.Cone(origin, -MathF.PI * 0.5f, 40f, halfCone, world.NowSec, end, id: AidFireII, actionId: AidFireII));
                            break;
                    }
                }
            }
        }

        private sealed class P2IdyllicDreamArenaAndStoredAoesComponent : EncounterComponent
        {
            private readonly M12S2TheLindwurmModule _script;

            public P2IdyllicDreamArenaAndStoredAoesComponent(M12S2TheLindwurmModule module) : base(module)
            {
                _script = module;
            }
            private const uint AidPowerGusherVisual = 46354u;
            private const uint AidSnakingKickCastFirst = 46353u;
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

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidPowerGusherVisual);
                sink.RegisterOwnedActionId(AidSnakingKickCastFirst);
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
                else if (cast.ActionId == AidTwistedVision && _storedCount > 0)
                {
                    _visible = true;
                }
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
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                _ = _splitArena;
                if (!_visible)
                    return;
                for (var i = 0; i < _storedCount; i++)
                {
                    ref readonly var s = ref _stored[i];
                    if (s.Portaled)
                        continue;
                    var end = MathF.Max(s.EndSec, world.NowSec + 0.5f);
                    if (s.IsCone)
                        sink.SubmitHazard(HazardSpec.Cone(s.Origin, s.FacingRad, 60f, MathF.PI * 0.25f, world.NowSec, end, id: AidPowerGusher, actionId: AidPowerGusher));
                    else
                        sink.SubmitHazard(HazardSpec.Circle(s.Origin, 10f, world.NowSec, end, id: AidIdyllicSnakingKick, actionId: AidIdyllicSnakingKick));
                }
            }
        }

        private sealed class P2IdyllicDreamMechanicsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidMeteorDark = 0x1EBF26u;
            private const uint OidMeteorWind = 0x1EBF25u;
            private const uint OidMeteorFire = 0x1EBF28u;
            private const uint OidMeteorEarth = 0x1EBF27u;

            private const uint AidArcadianArcanumCast = 46377u;
            private const uint AidArcadianArcanum = 47577u;
            private const uint AidIdyllicManaBurstVisual = 46359u;
            private const uint AidIdyllicManaBurst = 46360u;
            private const uint AidIdyllicHeavySlam = 46361u;
            private const uint AidCosmicKiss = 46324u;
            private const uint AidLindwurmsDarkII = 46326u;
            private const uint AidLindwurmsThunderII = 46330u;
            private const uint AidManaBurstReplay = 48099u;
            private const uint AidHeavySlamReplay = 48733u;

            private const uint SidLightVuln = 4164u;
            private const uint SidDoom = 3364u;
            private const uint SidFarawayPortent = 4766u;
            private const uint SidNearbyPortent = 4767u;

            private struct MeteorEntry
            {
                public Vector2 PosXZ;
                public byte Element; // 1=Wind, 2=Dark, 3=Earth, 4=Fire
            }

            private readonly MeteorEntry[] _meteors = new MeteorEntry[8];
            private int _meteorCount;
            private float _meteorEndSec;
            private PartyBitMask _lightVulnMask;
            private PartyBitMask _doomMask;

            private bool _arcanumActive;
            private float _arcanumEndSec;
            private bool _wurmSpreadActive;
            private float _wurmSpreadEndSec;

            private readonly ulong[] _portentSources = new ulong[8];
            private readonly bool[] _portentFar = new bool[8];
            private readonly float[] _portentExpiry = new float[8];
            private int _portentCount;

            private bool _windKbActive;
            private bool _darkBaitActive;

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
                _arcanumActive = false;
                _wurmSpreadActive = false;
                _portentCount = 0;
                _windKbActive = false;
                _darkBaitActive = false;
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
                if (status.StatusId == SidDoom && (uint)slot < 8u)
                    _doomMask = _doomMask.Without(slot);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidArcadianArcanumCast)
                {
                    _arcanumActive = true;
                    _arcanumEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 1.4f;
                }
                else if (cast.ActionId == AidIdyllicManaBurstVisual)
                {
                    _wurmSpreadActive = true;
                    _wurmSpreadEndSec = nowSec + 5f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidArcadianArcanum:
                        _arcanumActive = false;
                        break;
                    case AidIdyllicManaBurst:
                        _wurmSpreadActive = false;
                        break;
                    case AidIdyllicHeavySlam:
                        break;
                    case AidCosmicKiss:
                        _meteorCount = 0;
                        _lightVulnMask = PartyBitMask.Empty;
                        _darkBaitActive = false;
                        break;
                    case AidLindwurmsDarkII:
                        _windKbActive = false;
                        _darkBaitActive = false;
                        break;
                    case AidLindwurmsThunderII:
                        _portentCount = 0;
                        break;
                    case AidIdyllicManaBurstVisual:
                        _wurmSpreadActive = true;
                        _wurmSpreadEndSec = nowSec + 4f;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var now = world.NowSec;
                if (_arcanumActive && now > _arcanumEndSec + 0.5f)
                    _arcanumActive = false;
                if (_wurmSpreadActive && now > _wurmSpreadEndSec + 0.5f)
                    _wurmSpreadActive = false;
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
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_arcanumActive)
                {
                    var end = MathF.Max(_arcanumEndSec, world.NowSec + 0.3f);
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        ref readonly var m = ref world.Party[i];
                        if (m.EntityId == 0UL || m.IsDead)
                            continue;
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ, 6f, world.NowSec, end,
                            m.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: m.EntityId, id: AidArcadianArcanum, actionId: AidArcadianArcanum));
                    }
                }

                if (_wurmSpreadActive && world.HasPrimaryBoss)
                {
                    sink.SubmitHazard(HazardSpec.Circle(world.Player.PosXZ, 20f, world.NowSec, MathF.Max(_wurmSpreadEndSec, world.NowSec + 0.3f),
                        HazardCertainty.SelfOwnedDynamic, ownerEntityId: world.Player.EntityId, id: AidIdyllicManaBurst, actionId: AidIdyllicManaBurst));
                }

                if (_meteorCount > 0)
                {
                    var end = MathF.Max(_meteorEndSec, world.NowSec + 0.3f);
                    var slots = default(SlotCandidateBuffer8);
                    var slotCount = 0;
                    GoalHintSpec singleGoal = default;
                    for (var i = 0; i < _meteorCount; i++)
                    {
                        ref readonly var m = ref _meteors[i];
                        var forbidden = (m.Element == 1 || m.Element == 2) ? _lightVulnMask : (PartyBitMask.All8 & ~_lightVulnMask);
                        var allowed = PartyBitMask.All8 & ~forbidden;
                        singleGoal = new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = m.PosXZ,
                            RadiusYalms = 3f,
                            StartSec = world.NowSec,
                            EndSec = end,
                            IsMandatory = true,
                            Weight = 1.5f,
                            TargetPartyMask = allowed
                        };
                        if (slotCount < 8)
                        {
                            slots[slotCount] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)slotCount,
                                AnchorXZ = m.PosXZ,
                                CoreRadiusYalms = 3f,
                                AllowedPositions = PartyPositionMask.All,
                                ForbiddenPartyMask = forbidden,
                                IsVitalSlot = true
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
                            sink.SubmitHazard(HazardSpec.Rect(m.PosXZ, MathF.Atan2(d.X, d.Y), 50f, 5f, world.NowSec, end, id: AidLindwurmsDarkII, actionId: AidLindwurmsDarkII));
                        }
                    }
                    if (slotCount == 1)
                        sink.SubmitGoal(in singleGoal);
                    else if (slotCount >= 2)
                    {
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidLindwurmsDarkII,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)slotCount,
                            Slots = slots,
                            ResolveAtSec = end,
                            AllowedPartyMask = PartyBitMask.All8
                        });
                    }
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
                    var d = tgt.PosXZ - src.PosXZ;
                    sink.SubmitHazard(HazardSpec.Cone(
                        src.PosXZ, MathF.Atan2(d.X, d.Y), 60f, 15f * MathF.PI / 180f,
                        world.NowSec, MathF.Max(_portentExpiry[i], world.NowSec + 0.3f),
                        HazardCertainty.AllyOwnedDynamic, ownerEntityId: tgt.EntityId,
                        id: AidLindwurmsThunderII ^ ((uint)i << 20), actionId: AidLindwurmsThunderII));
                }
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

    internal static ArenaBoundsSpec BuildP2TwinIslandsBounds()
    {
        var center = new Vector2(100f, 100f);
        // Twin circular islands at (86, 100) and (114, 100), R=10 -> central gap rect cutout.
        Span<ArenaCutout> holes = stackalloc ArenaCutout[1];
        holes[0] = ArenaCutout.Rect(center, 4f, 20f);
        return ArenaBoundsSpec.CustomMultiDiff(center, 24f, 12f, holes);
    }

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
