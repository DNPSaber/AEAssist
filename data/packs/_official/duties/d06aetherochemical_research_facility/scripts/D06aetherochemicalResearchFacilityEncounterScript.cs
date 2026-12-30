using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D06aetherochemicalResearchFacility;

/// <summary>
/// Generated from BossModReborn CFC 38 for duty 'd06aetherochemical_research_facility' (Territory 1110).
/// Custom BMR mechanics implemented with zero-allocation components.
/// </summary>
public sealed class D06aetherochemicalResearchFacilityEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d06aetherochemical_research_facility";
    public const uint MapTerritoryId = 1110u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    // Bounded trash corridors derived from planmap.lgb LVD_maprange_01 and read-only flow.json.
    // Section 1: X=[-410.4,-133.0], Z=[-391.0,-252.0] (west of Boss 1 minX=-132.2).
    private static readonly ArenaBoundsSpec Section1Bounds = ArenaBoundsSpec.Rect(new Vector2(-271.7f, -321.5f), 138.7f, 69.5f);
    // Section 2: X=[-115.0,228.0], Z=[-20.0,322.0] (west of Boss 2 minX=228.75).
    private static readonly ArenaBoundsSpec Section2Bounds = ArenaBoundsSpec.Rect(new Vector2(56.5f, 151f), 171.5f, 171f);
    // Section 3: X=[162.0,327.0], Z=[42.0,294.0] (upper level pull_after_platform..trans_24).
    private static readonly ArenaBoundsSpec Section3Bounds = ArenaBoundsSpec.Rect(new Vector2(244.5f, 168f), 82.5f, 126f);

    public D06aetherochemicalResearchFacilityEncounterScript()
    {
        RegisterBoss(new D060EnforcementDroid210Module(), [0xFA5u]);
        RegisterBoss(new D060ScrambledIronGiantModule(), [0xFA3u]);
        RegisterBoss(new D060SixthLegionMagitekVanguardH1Module(), [0x1350u]);
        RegisterBoss(new D061RegulaModule(), [0xE97u]);
        RegisterBoss(new D060BiocultureNodeModule(), [0xF4Du]);
        RegisterBoss(new D062HarmachisModule(), [0xE9Au]);
        RegisterBoss(new D060FacilityDreadnaughtModule(), [0xF54u]);
        RegisterBoss(new D060ClonedConjurerModule(), [0xF56u]);
        RegisterBoss(new D060CulturedShabtiModule(), [0xF58u]);
        RegisterBoss(new D063LahabreaIgeyorhmModule(), [0x3DA4u]);
        RegisterBoss(new D064AscianPrimeModule(), [0x3DA7u]);
    }

    private sealed class D060EnforcementDroid210Module : EncounterModule
    {
        public D060EnforcementDroid210Module()
            : base(Section1Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D06AetherochemicalResearchFacility/D060Trash1.cs
            // PassiveInfraredGuidanceSystem (4549) is a no-cast range 6 circle cleave centered on target.
            ActivatePersistentComponent(new CleaveComponent(this, 4549u, HazardShape.Circle, 6f, 0f, activeOnlyDuringCast: false, originAtTarget: true));
        }
    }

    private sealed class D060ScrambledIronGiantModule : EncounterModule
    {
        public D060ScrambledIronGiantModule()
            : base(Section1Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D06AetherochemicalResearchFacility/D060Trash1.cs
            ActivatePersistentComponent(new HeadSpinCleaveComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 609u, HazardShape.Cone, 7.5f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33030u, HazardShape.Cone, 16f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        }

        /// <summary>Headspin1 (4665, ScrambledPaladin 0xF5A) and Headspin2 (4664, ScrambledEngineer 0xF59) R5.225 cleaves hidden from Tank/Melee.</summary>
        private sealed class HeadSpinCleaveComponent : EncounterComponent
        {
            private const uint AidHeadspin1 = 4665u;
            private const uint AidHeadspin2 = 4664u;
            private const uint OidScrambledPaladin = 0xF5Au;
            private const uint OidScrambledEngineer = 0xF59u;
            private const float RadiusYalms = 5.225f;

            public HeadSpinCleaveComponent(EncounterModule module) : base(module) { }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHeadspin1);
                sink.RegisterOwnedActionId(AidHeadspin2);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (world.Player.Role is JobRole.Tank or JobRole.MeleeDps)
                    return;

                var startSec = world.NowSec;
                var endSec = startSec + 1.5f;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.IsDead || !actor.IsHostile || !actor.InCombat)
                        continue;

                    uint aid;
                    if (actor.DataId == OidScrambledPaladin)
                        aid = AidHeadspin1;
                    else if (actor.DataId == OidScrambledEngineer)
                        aid = AidHeadspin2;
                    else
                        continue;

                    var id = aid ^ unchecked((uint)actor.EntityId);
                    sink.SubmitHazard(HazardSpec.Circle(actor.PosXZ, RadiusYalms, startSec, endSec, ownerEntityId: actor.EntityId, id: id));
                }
            }
        }
    }

    private sealed class D060SixthLegionMagitekVanguardH1Module : EncounterModule
    {
        public D060SixthLegionMagitekVanguardH1Module()
            : base(Section1Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D06AetherochemicalResearchFacility/D060SixthLegionMagitekVanguardH1.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 866u, HazardShape.Rect, 3.5f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 526u, HazardShape.Rect, 8.8f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 316u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class D061RegulaModule : EncounterModule
    {
        public D061RegulaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-110.7f, -295.5f), 21.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D06AetherochemicalResearchFacility/D061Regula.cs
            // Prioritize MagitekTurretI (0xE98) matching CalculateModuleAIHints.
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xE98u], priority: 1, PriorityTargetKind.FocusAdd, "d061_magitek_turret"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4316u, HazardShape.Cone, 31.65f, 2.094f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4315u, HazardShape.Rect, 61.65f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4318u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4321u, HazardShape.Rect, 50f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 50f, 2f, actionId: 4321u, iconId: 0u, tetherId: 17u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4322u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 4323u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D060BiocultureNodeModule : EncounterModule
    {
        public D060BiocultureNodeModule()
            : base(Section2Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D06AetherochemicalResearchFacility/D060BiocultureNode.cs
            ActivatePersistentComponent(new BiocultureHoleComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 917u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4519u, HazardShape.Cone, 9f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3343u, HazardShape.Circle, 9.7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3342u, HazardShape.Cone, 9.7f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3341u, HazardShape.Cone, 9.7f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3340u, HazardShape.Cone, 9.7f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4464u, HazardShape.Circle, 7.5f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4666u, HazardShape.Cone, 6.9f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4703u, HazardShape.Cone, 7f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4465u, HazardShape.Rect, 5.5f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        }

        /// <summary>Tracks Arena 1/2 central R2.5 holes (0x1E9934 / 0x1E9935) and removes them on EAnim 0x00040008.</summary>
        private sealed class BiocultureHoleComponent : EncounterComponent
        {
            private const uint OidBoss = 0xF4Du;
            private const uint OidBoss1Hole = 0x1E9934u;
            private const uint OidBoss2Hole = 0x1E9935u;
            private const uint EAnimCloseHole = 0x00040008u;

            private static readonly Vector2 Arena1OuterCenter = new(27.71f, 214.44f);
            private static readonly Vector2 Arena1HoleCenter = new(28.122f, 220.05f);
            private static readonly Vector2 Arena2OuterCenter = new(141.30f, 271.97f);
            private static readonly Vector2 Arena2HoleCenter = new(111.925f, 271.931f);

            private static readonly ArenaBoundsSpec Arena1WithHole = ArenaBoundsSpec.CustomDiff(
                Arena1OuterCenter, 33.1f, 50.54f, Arena1HoleCenter, 2.5f);
            private static readonly ArenaBoundsSpec Arena1Open = ArenaBoundsSpec.Rect(
                Arena1OuterCenter, 33.1f, 50.54f);

            private static readonly ArenaBoundsSpec Arena2WithHole = ArenaBoundsSpec.CustomDiff(
                Arena2OuterCenter, 67.79f, 43.52f, Arena2HoleCenter, 2.5f);
            private static readonly ArenaBoundsSpec Arena2Open = ArenaBoundsSpec.Rect(
                Arena2OuterCenter, 67.79f, 43.52f);

            private int _arenaIndex;
            private bool _holeClosed;
            private ulong _hole1EntityId;
            private ulong _hole2EntityId;
            private bool _boundsDirty;

            public BiocultureHoleComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _arenaIndex = 0;
                _holeClosed = false;
                _hole1EntityId = 0UL;
                _hole2EntityId = 0UL;
                _boundsDirty = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidBoss1Hole)
                {
                    _hole1EntityId = actor.EntityId;
                    if (_arenaIndex == 0)
                    {
                        _arenaIndex = 1;
                        _boundsDirty = true;
                    }
                }
                else if (actor.DataId == OidBoss2Hole)
                {
                    _hole2EntityId = actor.EntityId;
                    if (_arenaIndex == 0)
                    {
                        _arenaIndex = 2;
                        _boundsDirty = true;
                    }
                }
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state != EAnimCloseHole)
                    return;

                if (actor.DataId == OidBoss1Hole || (_hole1EntityId != 0UL && actor.EntityId == _hole1EntityId))
                {
                    _arenaIndex = 1;
                    _holeClosed = true;
                    _boundsDirty = true;
                }
                else if (actor.DataId == OidBoss2Hole || (_hole2EntityId != 0UL && actor.EntityId == _hole2EntityId))
                {
                    _arenaIndex = 2;
                    _holeClosed = true;
                    _boundsDirty = true;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_arenaIndex == 0 && world.HasPrimaryBoss && world.PrimaryBoss.DataId == OidBoss)
                {
                    _arenaIndex = world.PrimaryBoss.PosXZ.Y < 250f ? 1 : 2;
                    _boundsDirty = true;
                }

                if (_boundsDirty && _arenaIndex != 0)
                {
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, GetActiveBounds());
                    _boundsDirty = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_arenaIndex != 0)
                    sink.SetArenaBounds(GetActiveBounds());
            }

            private ArenaBoundsSpec GetActiveBounds() => _arenaIndex == 1
                ? (_holeClosed ? Arena1Open : Arena1WithHole)
                : (_holeClosed ? Arena2Open : Arena2WithHole);
        }
    }

    private sealed class D062HarmachisModule : EncounterModule
    {
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(228f, 272f), 1.8f, 20f),
            ArenaCutout.Rect(new Vector2(268.25f, 272f), 2f, 20f),
        ];

        private static ArenaBoundsSpec BuildBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(new Vector2(248f, 272f), 19.25f, 0f, DoorwayCutouts);

        public D062HarmachisModule()
            : base(BuildBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D06AetherochemicalResearchFacility/D062Harmachis.cs
            var gaseousBomb = ActivatePersistentComponent(new GaseousBombComponent(this));
            var ballisticMissile = ActivatePersistentComponent(new BallisticMissileComponent(this));
            ActivatePersistentComponent(new ChthonicHushComponent(this, gaseousBomb, ballisticMissile));
            ActivatePersistentComponent(new CircleOfFlamesComponent(this));
            ActivatePersistentComponent(new FormHintsComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4326u, HazardShape.Cone, 45f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new Gaze(this, 4331u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4325u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        }

        /// <summary>GaseousBomb (Icon 93 -> AID 4336) party stack exposing active state for ChthonicHush gating.</summary>
        private sealed class GaseousBombComponent : EncounterComponent
        {
            private const uint IconStack = 93u;
            private const uint AidResolve = 4336u;
            private const float RadiusYalms = 5f;
            private const float DurationSec = 4.1f;

            private bool _active;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public bool IsStackActive => _active;

            public GaseousBombComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconStack);
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconStack || targetEntityId == 0UL)
                    return;
                _active = true;
                _targetId = targetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + DurationSec;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_active && cast.ActionId == AidResolve)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL || _targetId == world.Player.EntityId)
                    return;
                if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = RadiusYalms * 0.8f,
                    TargetEntityId = _targetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }

        /// <summary>BallisticMissile (SID Bind 2518 -> AID 4335) R4 pair stacks exposing active state for ChthonicHush gating.</summary>
        private sealed class BallisticMissileComponent : EncounterComponent
        {
            private const uint SidBind = 2518u;
            private const uint AidResolve = 4335u;
            private const float RadiusYalms = 4f;
            private const float DurationSec = 6.2f;
            private const int MaxStacks = 4;

            private struct StackEntry
            {
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private readonly StackEntry[] _stacks = new StackEntry[MaxStacks];
            private int _count;

            public bool HasActiveStacks => _count > 0;

            public BallisticMissileComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_stacks, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidResolve);

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidBind || actor.EntityId == 0UL)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_stacks[i].TargetId == actor.EntityId)
                    {
                        _stacks[i].StartSec = nowSec;
                        _stacks[i].EndSec = nowSec + DurationSec;
                        return;
                    }
                }

                if (_count < MaxStacks)
                {
                    _stacks[_count++] = new StackEntry
                    {
                        TargetId = actor.EntityId,
                        StartSec = nowSec,
                        EndSec = nowSec + DurationSec
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidResolve && _count > 0)
                {
                    Array.Clear(_stacks, 0, _count);
                    _count = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _stacks[i].EndSec + 1.0f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                var stackSlots = default(SlotCandidateBuffer8);
                var stackCount = 0;
                GoalHintSpec singleGoal = default;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var s = ref _stacks[i];
                    if (s.TargetId == selfId)
                        continue;
                    if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                        continue;

                    singleGoal = new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = target.PosXZ,
                        RadiusYalms = RadiusYalms * 0.8f,
                        TargetEntityId = s.TargetId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = s.StartSec,
                        EndSec = s.EndSec,
                        IsMandatory = true
                    };
                    if (stackCount < 8)
                    {
                        stackSlots[stackCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)stackCount,
                            AnchorXZ = target.PosXZ,
                            CoreRadiusYalms = RadiusYalms * 0.8f,
                            AllowedPositions = PartyPositionMask.All,
                            IsVitalSlot = true
                        };
                        stackCount++;
                    }
                }
                if (stackCount == 1)
                    sink.SubmitGoal(in singleGoal);
                else if (stackCount >= 2)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = 0xD0601u,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)stackCount,
                        Slots = stackSlots,
                        ResolveAtSec = singleGoal.EndSec,
                        AllowedPartyMask = PartyBitMask.All8
                    });
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_stacks, index + 1, _stacks, index, rem);
                _stacks[--_count] = default;
            }
        }

        /// <summary>ChthonicHush (4327) no-cast R13.3 120-deg cone cleave suppressed while GaseousBomb or BallisticMissile stacks are active.</summary>
        private sealed class ChthonicHushComponent : EncounterComponent
        {
            private const uint AidChthonicHush = 4327u;
            private const float RangeYalms = 13.3f;
            private const float HalfAngleRad = 60f * (MathF.PI / 180f);

            private readonly GaseousBombComponent _gaseousBomb;
            private readonly BallisticMissileComponent _ballisticMissile;

            public ChthonicHushComponent(
                EncounterModule module,
                GaseousBombComponent gaseousBomb,
                BallisticMissileComponent ballisticMissile) : base(module)
            {
                _gaseousBomb = gaseousBomb;
                _ballisticMissile = ballisticMissile;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidChthonicHush);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_gaseousBomb.IsStackActive || _ballisticMissile.HasActiveStacks || !world.HasPrimaryBoss)
                    return;

                var boss = world.PrimaryBoss;
                if (boss.IsDead)
                    return;

                var targetId = boss.TargetId;
                var facing = targetId != 0UL && world.TryFindActor(targetId, out var target)
                    ? MechanicsMath.FacingBetween(boss.PosXZ, target.PosXZ)
                    : boss.FacingRad;
                var endSec = world.NowSec + 1.5f;

                if (targetId != world.Player.EntityId)
                {
                    sink.SubmitHazard(HazardSpec.Cone(
                        boss.PosXZ, facing, RangeYalms, HalfAngleRad,
                        world.NowSec, endSec, ownerEntityId: boss.EntityId, id: AidChthonicHush, actionId: AidChthonicHush));
                }
                else
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        SourceEntityId = boss.EntityId,
                        TargetEntityId = targetId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                        ActionOrStatusId = AidChthonicHush,
                        TriggerAtSec = endSec,
                        Severity = 4,
                        HintCode = "cleave_tankbuster"
                    });
                }
            }
        }

        /// <summary>CircleOfFlames (4332) party R5 spreads triggered when Petrifaction (4331) finishes, cleared after 2 casts.</summary>
        private sealed class CircleOfFlamesComponent : EncounterComponent
        {
            private const uint AidPetrifaction = 4331u;
            private const uint AidCircleOfFlames = 4332u;
            private const float SpreadRadiusYalms = 5f;
            private const float SafetyTimeoutSec = 10f;

            private bool _active;
            private int _numCasts;
            private float _startSec;
            private float _endSec;

            public CircleOfFlamesComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidCircleOfFlames);

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPetrifaction)
                    return;
                _active = true;
                _numCasts = 0;
                _startSec = nowSec;
                _endSec = nowSec + SafetyTimeoutSec;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || cast.ActionId != AidCircleOfFlames)
                    return;
                if (++_numCasts >= 2)
                {
                    _active = false;
                    _numCasts = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec)
                {
                    _active = false;
                    _numCasts = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var selfId = world.Player.EntityId;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var member = ref world.Party[i];
                    if (member.IsDead || member.EntityId == selfId)
                        continue;

                    var id = AidCircleOfFlames ^ unchecked((uint)member.EntityId);
                    sink.SubmitHazard(HazardSpec.Circle(
                        member.PosXZ, SpreadRadiusYalms, _startSec, _endSec,
                        HazardCertainty.AllyOwnedDynamic, member.EntityId, id, dangerWeight: 2f));
                }
            }
        }

        /// <summary>Form transition cast hints for WeighingOfTheHeart1/2/3 (3790 Naga, 3792 Machina, 4328 Cobra).</summary>
        private sealed class FormHintsComponent : EncounterComponent
        {
            private const uint AidFormNaga = 3790u;
            private const uint AidFormMachina = 3792u;
            private const uint AidFormCobra = 4328u;

            private uint _activeActionId;
            private ulong _casterId;
            private float _endSec;

            public FormHintsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _activeActionId = 0u;
                _casterId = 0UL;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidFormNaga or AidFormMachina or AidFormCobra)
                {
                    _activeActionId = cast.ActionId;
                    _casterId = caster.EntityId;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == _activeActionId)
                    _activeActionId = 0u;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_activeActionId != 0u && world.NowSec > _endSec + 0.5f)
                    _activeActionId = 0u;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_activeActionId == 0u)
                    return;

                var pos = _casterId != 0UL && world.TryFindActor(_casterId, out var caster)
                    ? caster.PosXZ
                    : (world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : world.Player.PosXZ);

                var label = _activeActionId switch
                {
                    AidFormNaga => "NAGA: GAZE + 2 SPREADS",
                    AidFormMachina => "MACHINA: PAIR + PARTY STACK",
                    _ => "COBRA: DMG UP + CLEAVE"
                };

                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = _activeActionId,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = pos,
                    Label = label,
                    ExpiresAtSec = _endSec
                });

                if (_activeActionId == AidFormCobra)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Mitigation,
                        SourceEntityId = _casterId,
                        ActionOrStatusId = AidFormCobra,
                        TriggerAtSec = _endSec,
                        Severity = 2,
                        HintCode = "d062_cobra_form"
                    });
                }
            }
        }
    }

    private sealed class D060FacilityDreadnaughtModule : EncounterModule
    {
        // Inscribed circle inside BMR's static hexagon Polygon((-360, -250), 9f, 6).
        private static readonly float InscribedRadius = 9f * MathF.Cos(MathF.PI / 6f);

        public D060FacilityDreadnaughtModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-360f, -250f), InscribedRadius))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D06AetherochemicalResearchFacility/D060FacilityDreadnaught.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4557u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4825u, HazardShape.Rect, 42.4f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4556u, HazardShape.Cone, 11f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        }
    }

    private sealed class D060ClonedConjurerModule : EncounterModule
    {
        public D060ClonedConjurerModule()
            : base(Section3Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D06AetherochemicalResearchFacility/D060ClonedConjurer.cs
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 900u, 6f));
        }
    }

    private sealed class D060CulturedShabtiModule : EncounterModule
    {
        public D060CulturedShabtiModule()
            : base(Section3Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D06AetherochemicalResearchFacility/D060CulturedShabti.cs
            // Raw.Update completion check (all 0xF58 dead) is handled by MultiBossEncounterScript.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1260u, HazardShape.Rect, 22.2f, 1f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1259u, HazardShape.Cone, 8.2f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        }
    }

    private sealed class D063LahabreaIgeyorhmModule : EncounterModule
    {
        private static ArenaBoundsSpec BuildBounds() =>
            ArenaBoundsSpec.CustomDiff(
                new Vector2(230f, -181f), 20.26f, 0f,
                new Vector2(230f, -160f), 20f, 1.94f);

        public D063LahabreaIgeyorhmModule()
            : base(BuildBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D06AetherochemicalResearchFacility/D063LahabreaIgeyorhm.cs
            ActivatePersistentComponent(new LahabreaStarsComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 32688u, 6f));
            ActivatePersistentComponent(new EventCastLineStackComponent(this, markerActionId: 31892u, resolveActionId: 33029u, lengthYalms: 50f, halfWidthYalms: 4f, durationSec: 6.2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32790u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 31885u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>FrozenStar (0x3DA5) / BurningStar (0x3DA6) tutorial waves and tethered midpoint expansions (Tether 110).</summary>
        private sealed class LahabreaStarsComponent : EncounterComponent
        {
            private const uint OidFrozenStar = 0x3DA5u;
            private const uint OidBurningStar = 0x3DA6u;
            private const uint TetherStar = 110u;

            private const uint AidCircleOfIceAoe = 31879u;
            private const uint AidCircleOfIcePrimeAoe = 33019u;
            private const uint AidFireSphereAoe = 31887u;
            private const uint AidFireSpherePrime1 = 31889u;
            private const uint AidFireSpherePrimeAoe = 33020u;

            private const float DonutInner = 5f;
            private const float DonutSmallOuter = 15f;
            private const float DonutBigOuter = 40f;
            private const float CircleSmallRadius = 8f;
            private const float CircleBigRadius = 16f;
            private const int MaxStars = 16;
            private const int MaxAoes = 16;
            private const int MaxPendingTethers = 8;

            private struct StarEntry
            {
                public ulong EntityId;
                public uint DataId;
                public Vector2 PosXZ;
            }

            private struct StarAoe
            {
                public uint HazardId;
                public bool IsDonut;
                public float InnerRadius;
                public float OuterRadius;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private struct PendingTether
            {
                public ulong SourceId;
                public uint SourceDataId;
                public Vector2 SourcePosXZ;
                public ulong TargetId;
                public float ObservedAtSec;
            }

            private readonly StarEntry[] _stars = new StarEntry[MaxStars];
            private int _starCount;
            private readonly StarAoe[] _aoes = new StarAoe[MaxAoes];
            private int _aoeCount;
            private readonly PendingTether[] _pending = new PendingTether[MaxPendingTethers];
            private int _pendingCount;
            private bool _tutorialIce;
            private bool _tutorialFire;
            private uint _seq = 1u;

            public LahabreaStarsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_stars, 0, _starCount);
                _starCount = 0;
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
                Array.Clear(_pending, 0, _pendingCount);
                _pendingCount = 0;
                _tutorialIce = false;
                _tutorialFire = false;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCircleOfIceAoe);
                sink.RegisterOwnedActionId(AidCircleOfIcePrimeAoe);
                sink.RegisterOwnedActionId(AidFireSphereAoe);
                sink.RegisterOwnedActionId(AidFireSpherePrime1);
                sink.RegisterOwnedActionId(AidFireSpherePrimeAoe);
                sink.RegisterOwnedTetherId(TetherStar);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId is not (OidFrozenStar or OidBurningStar))
                    return;

                var existing = FindStarIndex(actor.EntityId);
                if (existing >= 0)
                {
                    _stars[existing].PosXZ = actor.PosXZ;
                    return;
                }

                if (_starCount < MaxStars)
                {
                    _stars[_starCount++] = new StarEntry
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        PosXZ = actor.PosXZ
                    };
                }

                if (_tutorialIce && _tutorialFire)
                    return;

                var frozenCount = 0;
                var burningCount = 0;
                for (var i = 0; i < _starCount; i++)
                {
                    if (_stars[i].DataId == OidFrozenStar)
                        frozenCount++;
                    else if (_stars[i].DataId == OidBurningStar)
                        burningCount++;
                }

                if (!_tutorialIce && frozenCount == 4)
                {
                    _tutorialIce = true;
                    EmitTutorial(isDonut: true, DonutSmallOuter, nowSec + 7.8f);
                }
                else if (!_tutorialFire && burningCount == 5)
                {
                    _tutorialFire = true;
                    EmitTutorial(isDonut: false, CircleSmallRadius, nowSec + 7.8f);
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherStar)
                    return;
                if (source.DataId is not (OidFrozenStar or OidBurningStar))
                    return;

                var targetIdx = FindStarIndex(tether.TargetEntityId);
                if (targetIdx >= 0)
                {
                    var midpoint = (source.PosXZ + _stars[targetIdx].PosXZ) * 0.5f;
                    ActivatePair(source.DataId == OidFrozenStar, midpoint, source.EntityId, tether.TargetEntityId, nowSec);
                    return;
                }

                if (_pendingCount < MaxPendingTethers)
                {
                    _pending[_pendingCount++] = new PendingTether
                    {
                        SourceId = source.EntityId,
                        SourceDataId = source.DataId,
                        SourcePosXZ = source.PosXZ,
                        TargetId = tether.TargetEntityId,
                        ObservedAtSec = nowSec
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidCircleOfIceAoe or AidCircleOfIcePrimeAoe or AidFireSphereAoe or AidFireSpherePrime1)
                {
                    Array.Clear(_aoes, 0, _aoeCount);
                    _aoeCount = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < _starCount; i++)
                {
                    if (world.TryFindActor(_stars[i].EntityId, out var star))
                        _stars[i].PosXZ = star.PosXZ;
                }

                for (var i = _pendingCount - 1; i >= 0; i--)
                {
                    ref readonly var p = ref _pending[i];
                    if (world.TryFindActor(p.TargetId, out var target))
                    {
                        var srcPos = world.TryFindActor(p.SourceId, out var src) ? src.PosXZ : p.SourcePosXZ;
                        var midpoint = (srcPos + target.PosXZ) * 0.5f;
                        ActivatePair(p.SourceDataId == OidFrozenStar, midpoint, p.SourceId, p.TargetId, p.ObservedAtSec);
                        RemovePendingAt(i);
                    }
                    else if (world.NowSec > p.ObservedAtSec + 10f)
                    {
                        RemovePendingAt(i);
                    }
                }

                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 5f)
                        RemoveAoeAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    if (a.IsDonut)
                        sink.SubmitHazard(HazardSpec.Donut(a.OriginXZ, a.InnerRadius, a.OuterRadius, a.StartSec, a.EndSec, id: a.HazardId));
                    else
                        sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, a.OuterRadius, a.StartSec, a.EndSec, id: a.HazardId));
                }
            }

            private void EmitTutorial(bool isDonut, float outerRadius, float endSec)
            {
                var startSec = MathF.Max(0f, endSec - 0.35f);
                for (var i = 0; i < _starCount; i++)
                    AddAoe(isDonut, isDonut ? DonutInner : 0f, outerRadius, _stars[i].PosXZ, startSec, endSec);
                Array.Clear(_stars, 0, _starCount);
                _starCount = 0;
            }

            private void ActivatePair(bool isFrozen, Vector2 midpoint, ulong sourceId, ulong targetId, float nowSec)
            {
                RemoveStarById(sourceId);
                RemoveStarById(targetId);

                var endSec = nowSec + 10.6f;
                var startSec = MathF.Max(nowSec, endSec - 0.35f);
                if (isFrozen)
                    AddAoe(true, DonutInner, DonutBigOuter, midpoint, startSec, endSec);
                else
                    AddAoe(false, 0f, CircleBigRadius, midpoint, startSec, endSec);

                var hasDonutBig = false;
                var circleBigCount = 0;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].IsDonut && _aoes[i].OuterRadius >= DonutBigOuter - 1f)
                    {
                        hasDonutBig = true;
                        break;
                    }
                    circleBigCount++;
                }

                if (hasDonutBig || circleBigCount == 2)
                {
                    var smallOuter = isFrozen ? DonutSmallOuter : CircleSmallRadius;
                    var smallInner = isFrozen ? DonutInner : 0f;
                    for (var i = 0; i < _starCount; i++)
                        AddAoe(isFrozen, smallInner, smallOuter, _stars[i].PosXZ, startSec, endSec);
                    Array.Clear(_stars, 0, _starCount);
                    _starCount = 0;
                }
            }

            private void AddAoe(bool isDonut, float innerRadius, float outerRadius, Vector2 originXZ, float startSec, float endSec)
            {
                if (_aoeCount >= MaxAoes)
                    return;
                _aoes[_aoeCount++] = new StarAoe
                {
                    HazardId = 0x063000u + _seq++,
                    IsDonut = isDonut,
                    InnerRadius = innerRadius,
                    OuterRadius = outerRadius,
                    OriginXZ = originXZ,
                    StartSec = startSec,
                    EndSec = endSec
                };
            }

            private int FindStarIndex(ulong entityId)
            {
                for (var i = 0; i < _starCount; i++)
                {
                    if (_stars[i].EntityId == entityId)
                        return i;
                }
                return -1;
            }

            private void RemoveStarById(ulong entityId)
            {
                var idx = FindStarIndex(entityId);
                if (idx < 0)
                    return;
                var rem = _starCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_stars, idx + 1, _stars, idx, rem);
                _stars[--_starCount] = default;
            }

            private void RemoveAoeAt(int index)
            {
                var rem = _aoeCount - index - 1;
                if (rem > 0)
                    Array.Copy(_aoes, index + 1, _aoes, index, rem);
                _aoes[--_aoeCount] = default;
            }

            private void RemovePendingAt(int index)
            {
                var rem = _pendingCount - index - 1;
                if (rem > 0)
                    Array.Copy(_pending, index + 1, _pending, index, rem);
                _pending[--_pendingCount] = default;
            }
        }
    }

    private sealed class D064AscianPrimeModule : EncounterModule
    {
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(230f, 98f), 5f, 1.5f),
            ArenaCutout.Rect(new Vector2(228.95f, 97f), 6.55f, 1.7f),
        ];

        private static ArenaBoundsSpec BuildBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(new Vector2(230f, 79f), 20.26f, 0f, DoorwayCutouts);

        public D064AscianPrimeModule()
            : base(BuildBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D06AetherochemicalResearchFacility/D064AscianPrime.cs
            ActivatePersistentComponent(new AscianPrimeStarsComponent(this));
            // DarkWhispers: self-targeted icon 139, R6 spread, cleared on AncientDarkness (31903).
            ActivatePersistentComponent(new SpreadFromIconComponent(this, iconId: 139u, radiusYalms: 6f, durationSec: 5f, clearActionId: 31903u));
            // Prioritize ArcaneSphere (0x3DAC) to prevent AnnihilationEnrage.
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3DACu], priority: 1, PriorityTargetKind.FocusAdd, "d064_arcane_sphere"));
            ActivatePersistentComponent(new BurningChainsComponent(this));
            ActivatePersistentComponent(new EventCastLineStackComponent(this, markerActionId: 31907u, resolveActionId: 32555u, lengthYalms: 50f, halfWidthYalms: 4f, durationSec: 5.2f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 31921u, 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31923u, HazardShape.Cross, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31924u, HazardShape.Cross, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31909u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31915u, HazardShape.Cone, 41f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31916u, HazardShape.Cone, 41f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31917u, HazardShape.Cone, 41f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31918u, HazardShape.Cone, 41f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31919u, HazardShape.Cone, 41f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 31911u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new StackWithIconComponent(this, 161u, 31904u, 6f, durationSec: 5f));
            // AncientCircle: icon 384 -> no-cast 31901, range 10-20 donut stack.
            ActivatePersistentComponent(new StackWithIconComponent(this, 384u, 31901u, 20f, durationSec: 8f, isDonutStack: true, donutInnerRadiusYalms: 10f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 31900u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33024u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 31925u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 31910u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>BurningChains (tether 9) with immediate clear on resolve EventCast (31905).</summary>
        private sealed class BurningChainsComponent : EncounterComponent
        {
            private const uint TetherBurningChains = 9u;
            private const uint AidBurningChains = 31905u;
            private const float BreakDistanceYalms = 20f;
            private const float DurationSec = 8f;
            private const int MaxChains = 8;

            private struct ChainEntry
            {
                public ulong SourceId;
                public ulong TargetId;
                public float StartSec;
            }

            private readonly ChainEntry[] _chains = new ChainEntry[MaxChains];
            private int _count;

            public BurningChainsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_chains, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBurningChains);
                sink.RegisterOwnedTetherId(TetherBurningChains);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherBurningChains)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_chains[i].SourceId == source.EntityId && _chains[i].TargetId == tether.TargetEntityId)
                    {
                        _chains[i].StartSec = nowSec;
                        return;
                    }
                }

                if (_count < MaxChains)
                    _chains[_count++] = new ChainEntry { SourceId = source.EntityId, TargetId = tether.TargetEntityId, StartSec = nowSec };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != TetherBurningChains)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_chains[i].SourceId != source.EntityId)
                        continue;
                    if (tether.TargetEntityId != 0UL && _chains[i].TargetId != tether.TargetEntityId)
                        continue;
                    RemoveAt(i);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidBurningChains)
                    return;

                if (cast.TargetEntityId == 0UL)
                {
                    Reset();
                    return;
                }

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_chains[i].SourceId == cast.TargetEntityId || _chains[i].TargetId == cast.TargetEntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _chains[i].StartSec + DurationSec)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _chains[i];
                    if (!world.TryFindActor(c.SourceId, out var src) || !world.TryFindActor(c.TargetId, out var dst))
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec { Id = (uint)(7200 + i), Kind = RadarMarkerKind.LineLink, PosXZ = src.PosXZ, SecondaryXZ = dst.PosXZ, Label = "CHAIN" });
                    if (selfId != c.SourceId && selfId != c.TargetId)
                        continue;

                    var partner = selfId == c.SourceId ? dst : src;
                    sink.SubmitCoupledBand(new CoupledBandSpec
                    {
                        RuleId = 7200u ^ TetherBurningChains,
                        Kind = CoupledBandKind.PairDistanceBand,
                        PartnerEntityId = partner.EntityId,
                        AnchorXZ = partner.PosXZ,
                        MinDistanceYalms = BreakDistanceYalms,
                        StartSec = c.StartSec,
                        EndSec = c.StartSec + DurationSec,
                        Weight = 8f
                    });
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StayOutside,
                        TargetXZ = partner.PosXZ,
                        RadiusYalms = BreakDistanceYalms,
                        TargetEntityId = partner.EntityId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 8f,
                        StartSec = c.StartSec,
                        EndSec = c.StartSec + DurationSec,
                        IsMandatory = true
                    });
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_chains, index + 1, _chains, index, rem);
                _chains[--_count] = default;
            }
        }

        /// <summary>Ordered Dualstar sequence determined by FrozenStar (0x3DA8) spawn position.</summary>
        private sealed class AscianPrimeStarsComponent : EncounterComponent
        {
            private const uint OidFrozenStar = 0x3DA8u;
            private const uint AidCircleOfIcePrime = 33021u;
            private const uint AidFireSpherePrime = 33022u;
            private const float MatchDistSq = 2.25f;
            private const int MaxAoes = 6;

            private static readonly Vector2 FrozenStarShortTether = new(230f, 86f);
            private static readonly Vector2 FrozenStarLongTether = new(230f, 92f);
            private static readonly Vector2 DonutPos = new(230f, 79f);
            private static readonly Vector2 CirclePos1 = new(241f, 79f);
            private static readonly Vector2 CirclePos2 = new(219f, 79f);

            private struct StarAoe
            {
                public uint HazardId;
                public bool IsDonut;
                public Vector2 PosXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly StarAoe[] _aoes = new StarAoe[MaxAoes];
            private int _count;
            private uint _seq = 1u;

            public AscianPrimeStarsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCircleOfIcePrime);
                sink.RegisterOwnedActionId(AidFireSpherePrime);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidFrozenStar)
                    return;

                if (Vector2.DistanceSquared(actor.PosXZ, FrozenStarLongTether) <= MatchDistSq)
                    EnqueueSequence(donutFirst: false, nowSec);
                else if (Vector2.DistanceSquared(actor.PosXZ, FrozenStarShortTether) <= MatchDistSq)
                    EnqueueSequence(donutFirst: true, nowSec);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId is AidCircleOfIcePrime or AidFireSpherePrime)
                    RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var minEndSec = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    if (_aoes[i].EndSec >= world.NowSec - 0.1f && _aoes[i].EndSec < minEndSec)
                        minEndSec = _aoes[i].EndSec;
                }
                if (minEndSec == float.MaxValue)
                    return;
                var deadline = minEndSec + 1.0f;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    if (a.EndSec < world.NowSec - 0.1f || a.EndSec >= deadline)
                        continue;

                    if (a.IsDonut)
                        sink.SubmitHazard(HazardSpec.Donut(a.PosXZ, 5f, 40f, a.StartSec, a.EndSec, id: a.HazardId));
                    else
                        sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 16f, a.StartSec, a.EndSec, id: a.HazardId));
                }
            }

            private void EnqueueSequence(bool donutFirst, float nowSec)
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;

                var firstEnd = nowSec + 11.8f;
                var secondEnd = nowSec + 14.8f;
                if (donutFirst)
                {
                    AddAoe(true, DonutPos, nowSec, firstEnd);
                    AddAoe(false, CirclePos1, nowSec, secondEnd);
                    AddAoe(false, CirclePos2, nowSec, secondEnd);
                }
                else
                {
                    AddAoe(false, CirclePos1, nowSec, firstEnd);
                    AddAoe(false, CirclePos2, nowSec, firstEnd);
                    AddAoe(true, DonutPos, nowSec, secondEnd);
                }
            }

            private void AddAoe(bool isDonut, Vector2 posXZ, float nowSec, float endSec)
            {
                if (_count >= MaxAoes)
                    return;
                _aoes[_count++] = new StarAoe
                {
                    HazardId = 0x064000u + _seq++,
                    IsDonut = isDonut,
                    PosXZ = posXZ,
                    StartSec = MathF.Max(nowSec, endSec - 0.35f),
                    EndSec = endSec
                };
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_aoes, index + 1, _aoes, index, rem);
                _aoes[--_count] = default;
            }
        }
    }

    /// <summary>Zero-allocation line stack triggered by a no-cast marker ActionId (OnEventCast) or cast start.</summary>
    private sealed class EventCastLineStackComponent : EncounterComponent
    {
        private readonly uint _markerActionId;
        private readonly uint _resolveActionId;
        private readonly float _lengthYalms;
        private readonly float _halfWidthYalms;
        private readonly float _durationSec;

        private bool _active;
        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public EventCastLineStackComponent(
            EncounterModule module,
            uint markerActionId,
            uint resolveActionId,
            float lengthYalms,
            float halfWidthYalms,
            float durationSec) : base(module)
        {
            _markerActionId = markerActionId;
            _resolveActionId = resolveActionId;
            _lengthYalms = lengthYalms;
            _halfWidthYalms = halfWidthYalms;
            _durationSec = durationSec;
        }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(_markerActionId);
            sink.RegisterOwnedActionId(_resolveActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == _markerActionId && cast.TargetEntityId != 0UL)
            {
                _active = true;
                _targetId = cast.TargetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + _durationSec;
            }
            else if (_active && cast.ActionId == _resolveActionId)
            {
                _active = false;
                _targetId = 0UL;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == _markerActionId && cast.TargetEntityId != 0UL)
            {
                _active = true;
                _targetId = cast.TargetEntityId;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + _durationSec;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
            {
                _active = false;
                _targetId = 0UL;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL || _targetId == world.Player.EntityId || !world.HasPrimaryBoss)
                return;
            if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            var sourcePos = world.PrimaryBoss.PosXZ;
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.LineStack,
                OriginXZ = sourcePos,
                TargetXZ = target.PosXZ,
                RadiusYalms = MathF.Max(1f, _halfWidthYalms),
                LengthYalms = _lengthYalms,
                MinAlongYalms = 1.5f,
                TargetEntityId = _targetId,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 5f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = true
            });
        }
    }
}
