using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D12matoyasRelict;

/// <summary>
/// Generated from BossModReborn CFC 746 for duty 'd12matoyas_relict' (Territory 933).
/// </summary>
public sealed class D12matoyasRelictEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d12matoyas_relict";
    public const uint MapTerritoryId = 933u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D12matoyasRelictEncounterScript()
    {
        RegisterBoss(new D121MudmanModule(), [0x300Cu]);
        RegisterBoss(new D122NixieModule(), [0x307Fu]);
        RegisterBoss(new D123MotherPorxieModule(), [0x300Bu]);
    }

    private sealed class D121MudmanModule : EncounterModule
    {
        public D121MudmanModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-180f, -140f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D12MatoyasRelict/D121Mudman.cs
            ActivatePersistentComponent(new RockyRollComponent(this));
            ActivatePersistentComponent(new BrittleBrecciaComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21633u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2011461u, dropActionId: 0u));
            ActivatePersistentComponent(new StackWithCastComponent(this, 21652u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 21650u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 21631u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class BrittleBrecciaComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const float HalfAngle = 135f * (MathF.PI / 180f);
            private int _step = -1;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _nextEndSec;

            public override void Reset() => _step = -1;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(21646u);
                sink.RegisterOwnedActionId(21647u);
                sink.RegisterOwnedActionId(21648u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 21646u)
                    return;
                _step = 0;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _nextEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.3f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var order = cast.ActionId switch { 21646u => 0, 21647u => 1, 21648u => 2, _ => -1 };
                if (order < 0 || _step != order)
                    return;
                _step++;
                if (_step > 2)
                    _step = -1;
                else
                    _nextEndSec = nowSec + 1.5f;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_step < 0)
                    return;
                var (inner, outer) = _step switch
                {
                    0 => (0f, 6.5f),
                    1 => (6.5f, 12.5f),
                    _ => (12.5f, 18.5f)
                };
                var start = MathF.Max(world.NowSec, _nextEndSec - 0.35f);
                var spec = inner <= 0.05f
                    ? HazardSpec.Cone(_originXZ, _facingRad, outer, HalfAngle, start, _nextEndSec, id: 21646u, actionId: 21646u)
                    : new HazardSpec
                    {
                        Id = 21646u + (uint)_step,
                        ActionId = 21646u + (uint)_step,
                        Shape = HazardShape.DonutSector,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = _originXZ,
                        FacingRad = _facingRad,
                        Param1 = outer,
                        Param2 = inner,
                        Param3 = HalfAngle,
                        StartSec = start,
                        EndSec = _nextEndSec,
                        DangerWeight = 2f,
                        TargetPartyMask = PartyBitMask.All8
                    };
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class RockyRollComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct MudBait
            {
                public ulong SourceId;
                public ulong TargetId;
                public float HalfWidth;
                public float EndSec;
            }

            private static readonly Vector2[] Holes =
            [
                new(-202.627f, -162.627f), new(-157.373f, -162.627f),
                new(-202.627f, -117.373f), new(-157.373f, -117.373f),
            ];

            private readonly bool[] _holeActive = new bool[4];
            private readonly MudBait[] _baits = new MudBait[4];
            private int _baitCount;

            public override void Reset()
            {
                Array.Clear(_holeActive, 0, _holeActive.Length);
                _baitCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(7u);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                var idx = mapEffect.Index switch { 0x0A => 0, 0x0B => 1, 0x0C => 2, 0x0D => 3, _ => -1 };
                if (idx < 0)
                    return;
                if (mapEffect.State == 0x00020001u)
                    _holeActive[idx] = true;
                else if (mapEffect.State == 0x00080004u)
                    _holeActive[idx] = false;
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == 7u && _baitCount < _baits.Length)
                    _baits[_baitCount++] = new MudBait { SourceId = source.EntityId, TargetId = tether.TargetEntityId, HalfWidth = 2f, EndSec = nowSec + 8.2f };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != 7u)
                    return;
                for (var i = _baitCount - 1; i >= 0; i--)
                {
                    if (_baits[i].SourceId == source.EntityId)
                    {
                        var rem = _baitCount - i - 1;
                        if (rem > 0) Array.Copy(_baits, i + 1, _baits, i, rem);
                        _baitCount--;
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _baitCount - 1; i >= 0; i--)
                {
                    var hasActor = world.TryFindActor(_baits[i].SourceId, out var src);
                    if (world.NowSec > _baits[i].EndSec + 1f || (hasActor && src.IsDead))
                    {
                        var rem = _baitCount - i - 1;
                        if (rem > 0) Array.Copy(_baits, i + 1, _baits, i, rem);
                        _baitCount--;
                        continue;
                    }
                    if (!hasActor)
                        continue;
                    if (src.HitboxRadius > 3f && _baits[i].HalfWidth < 4f)
                    {
                        _baits[i].HalfWidth = 4f;
                        _baits[i].EndSec = world.NowSec + 9.7f;
                    }
                    else if (src.HitboxRadius > 2f && _baits[i].HalfWidth < 3f)
                    {
                        _baits[i].HalfWidth = 3f;
                        _baits[i].EndSec = world.NowSec + 9.7f;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _baitCount; i++)
                {
                    ref readonly var b = ref _baits[i];
                    if (!world.TryFindActor(b.SourceId, out var src) || !world.TryFindActor(b.TargetId, out var tgt))
                        continue;

                    if (b.TargetId == selfId)
                    {
                        var bestDistSq = float.MaxValue;
                        Vector2 bestHole = default;
                        var foundHole = false;
                        for (var h = 0; h < Holes.Length; h++)
                        {
                            if (!_holeActive[h])
                                continue;
                            var dSq = Vector2.DistanceSquared(src.PosXZ, Holes[h]);
                            if (dSq < bestDistSq)
                            {
                                bestDistSq = dSq;
                                bestHole = Holes[h];
                                foundHole = true;
                            }
                        }
                        if (foundHole)
                        {
                            var dir = Vector2.Normalize(bestHole - src.PosXZ);
                            var standPos = src.PosXZ + (dir * MathF.Min(12f, Vector2.Distance(src.PosXZ, bestHole) * 0.5f));
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = standPos,
                                RadiusYalms = 2f,
                                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                                Weight = 5f,
                                StartSec = world.NowSec,
                                EndSec = b.EndSec,
                                IsMandatory = true
                            });
                        }
                    }
                    else
                    {
                        var delta = tgt.PosXZ - src.PosXZ;
                        var facing = delta.LengthSquared() > 1e-4f ? MathF.Atan2(delta.X, delta.Y) : src.FacingRad;
                        var spec = HazardSpec.Rect(src.PosXZ, facing, 60f, b.HalfWidth, MathF.Max(world.NowSec, b.EndSec - 0.35f), b.EndSec, certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: b.TargetId, id: 21636u + (uint)i, actionId: 21636u);
                        sink.SubmitHazard(in spec);
                    }
                }
            }
        }
    }

    private sealed class D122NixieModule : EncounterModule
    {
        private static readonly Vector2 BottomCenter = new(0f, -150f);
        private static readonly Vector2 TopPlatformCenter = new(0f, -175f);

        public D122NixieModule()
            : base(ArenaBoundsSpec.Rect(BottomCenter, 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D12MatoyasRelict/D122Nixie.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3080u], priority: 10, reasonCode: "focus_unfinished_nixie"));
            ActivatePersistentComponent(new GeysersCloudPlatformComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 80f, 1.5f, actionId: 22928u, iconId: 230u, tetherId: 8u, isTankBuster: true, defaultDurationSec: 5.4f));
            ActivatePersistentComponent(new GurgleComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 22931u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5f));
        }

        private sealed class GurgleComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct LineAoe
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly LineAoe[] _aoes = new LineAoe[8];
            private int _count;

            public override void Reset() => _count = 0;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(22930u);

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State == 0x00020001u && mapEffect.Index is > 0x12 and < 0x1B && _count < _aoes.Length)
                {
                    var posX = mapEffect.Index < 0x17 ? -20f : 20f;
                    var posZ = posX < 0f ? -165f + ((mapEffect.Index - 0x13) * 10f) : -165f + ((mapEffect.Index - 0x17) * 10f);
                    var rot = posX < 0f ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                    _aoes[_count++] = new LineAoe { OriginXZ = new Vector2(posX, posZ), FacingRad = rot, EndSec = mapEffect.ObservedAtSec + 9f };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 22930u)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 60f, 5f, MathF.Max(world.NowSec, a.EndSec - 0.35f), a.EndSec, id: 22930u + (uint)i, actionId: 22930u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class GeysersCloudPlatformComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct GeyserEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly GeyserEntry[] _geysers = new GeyserEntry[8];
            private int _count;
            private bool _cloudActive;

            public override void Reset()
            {
                _count = 0;
                _cloudActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(22926u);

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x12)
                    return;
                if (mapEffect.State == 0x00020001u)
                {
                    _cloudActive = true;
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    _cloudActive = false;
                    Module.ClearArenaModifier(10);
                }
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == 0x1EB0C7u && _count < _geysers.Length)
                    _geysers[_count++] = new GeyserEntry { EntityId = actor.EntityId, OriginXZ = actor.PosXZ, EndSec = nowSec + 3.9f };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 22926u)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_geysers[i].OriginXZ, caster.PosXZ) <= 1f)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0) Array.Copy(_geysers, i + 1, _geysers, i, rem);
                        _count--;
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var safeIdx = -1;
                if (_cloudActive)
                {
                    var minDistSq = float.MaxValue;
                    for (var i = 0; i < _count; i++)
                    {
                        var dSq = Vector2.DistanceSquared(_geysers[i].OriginXZ, TopPlatformCenter);
                        if (dSq < minDistSq)
                        {
                            minDistSq = dSq;
                            safeIdx = i;
                        }
                    }
                }

                if (_cloudActive)
                {
                    sink.SubmitPlatformIsland(new PlatformIslandSpec
                    {
                        IslandId = 0,
                        Bounds = ArenaBoundsSpec.Rect(BottomCenter, 19.5f, 19.5f),
                        ElevationY = 150f,
                        IsWalkableNow = true
                    });
                    sink.SubmitPlatformIsland(new PlatformIslandSpec
                    {
                        IslandId = 1,
                        Bounds = ArenaBoundsSpec.Rect(TopPlatformCenter, 9.5f, 5.5f),
                        ElevationY = 160f,
                        IsWalkableNow = true
                    });
                }

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var g = ref _geysers[i];
                    if (i == safeIdx)
                    {
                        sink.SubmitAffordance(new AffordanceSpec
                        {
                            Id = 22926u + (uint)i,
                            TriggerKind = AffordanceTriggerKind.WalkInZone,
                            LaunchMode = AffordanceLaunchMode.FixedLanding,
                            FromIslandId = 0,
                            ToIslandId = 1,
                            TriggerXZ = g.OriginXZ,
                            TriggerRadiusYalms = 6f,
                            LandingXZ = TopPlatformCenter,
                            StartY = 150f,
                            HasStartY = true,
                            EndY = 160f,
                            HasEndY = true
                        });
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = g.OriginXZ,
                            RadiusYalms = 5.5f,
                            TargetEntityId = g.EntityId,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 6f,
                            StartSec = world.NowSec,
                            EndSec = MathF.Max(world.NowSec + 0.5f, g.EndSec),
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var spec = HazardSpec.Circle(g.OriginXZ, 6f, MathF.Max(world.NowSec, g.EndSec - 0.35f), g.EndSec, id: 22926u + (uint)i, actionId: 22926u);
                        sink.SubmitHazard(in spec);
                    }
                }
            }
        }
    }

    private sealed class D123MotherPorxieModule : EncounterModule
    {
        public D123MotherPorxieModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D12MatoyasRelict/D123MotherPorxie.cs
            var kb1 = new HuffAndPuff1Component(this);
            var kb2 = new HuffAndPuff2Component(this);
            ActivatePersistentComponent(kb1);
            ActivatePersistentComponent(kb2);
            ActivatePersistentComponent(new BarbequeComponent(this));
            ActivatePersistentComponent(new MediumRearNeerDoneWellComponent(this, kb1, kb2));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 22822u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 22807u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 22808u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 22806u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 169u, 5f, durationSec: 6.7f, clearActionId: 22819u));
            ActivatePersistentComponent(new DelayedCastHintComponent(this, 22801u, 22802u, 0.9f, CombatHintKind.TankBuster, 4, "tankbuster", headmarkerId: 198u));
            ActivatePersistentComponent(new DelayedCastHintComponent(this, 22803u, 22804u, 0.8f, CombatHintKind.Raidwide, 3, "raidwide"));
        }

        /// <summary>Matches BMR RaidwideCastDelay / SingleTargetCastDelay by holding hint until the delayed hit EventCast.</summary>
        private sealed class DelayedCastHintComponent(
            EncounterModule module,
            uint visualActionId,
            uint resolveActionId,
            float delaySec,
            CombatHintKind kind,
            byte severity,
            string hintCode,
            uint headmarkerId = 0u) : EncounterComponent(module)
        {
            private bool _active;
            private ulong _sourceId;
            private ulong _targetId;
            private float _triggerAtSec;

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(visualActionId);
                sink.RegisterOwnedActionId(resolveActionId);
                if (headmarkerId != 0u)
                    sink.RegisterOwnedHeadmarkerId(headmarkerId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != visualActionId)
                    return;
                _active = true;
                _sourceId = caster.EntityId;
                _targetId = cast.TargetEntityId;
                _triggerAtSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + delaySec;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == resolveActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _triggerAtSec + 1.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = kind,
                    SourceEntityId = _sourceId,
                    TargetEntityId = _targetId,
                    ActionOrStatusId = resolveActionId,
                    TriggerAtSec = _triggerAtSec,
                    Severity = severity,
                    HintCode = hintCode
                });
            }
        }

        private sealed class HuffAndPuff1Component(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;

            public bool IsActive => _active;
            public override void Reset() => _active = false;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(22809u);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 22809u)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 22809u)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DirectionRad = _facingRad,
                    DistanceYalms = 15f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _originXZ,
                    RadiusYalms = 4.5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }

        private sealed class HuffAndPuff2Component(EncounterModule module) : EncounterComponent(module)
        {
            private bool _cached;
            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _distance;
            private float _endSec;

            public bool IsActive => _active;

            public override void Reset()
            {
                _cached = false;
                _active = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(22810u);
                sink.RegisterOwnedActionId(22811u);
                sink.RegisterOwnedActionId(22812u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 22810u)
                {
                    _cached = true;
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _facingRad = cast.RotationRad;
                    _distance = 15f;
                }
                else if (_cached && cast.ActionId == 20045u)
                {
                    _active = true;
                    _distance = 50f;
                    _endSec = nowSec + 5.4f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_cached && cast.ActionId == 20020u)
                {
                    _active = true;
                    _distance = 15f;
                    _endSec = nowSec + 10.9f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 22811u or 22812u)
                {
                    _active = false;
                    _cached = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DirectionRad = _facingRad,
                    DistanceYalms = _distance,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsRadial = false,
                    ImmuneCanNegate = false,
                    TargetPartyMask = PartyBitMask.All8
                });
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _originXZ,
                    RadiusYalms = 4.5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }

        private sealed class MediumRearNeerDoneWellComponent(EncounterModule module, HuffAndPuff1Component kb1, HuffAndPuff2Component kb2) : EncounterComponent(module)
        {
            private readonly SimpleAoeComponent _a1 = new(module, 22814u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10.5f);
            private readonly SimpleAoeComponent _a2 = new(module, 22815u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 16f);
            private readonly SimpleAoeComponent _a3 = new(module, 20045u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f);

            public override void Reset() { _a1.Reset(); _a2.Reset(); _a3.Reset(); }
            public override void RegisterOwnedIds(IMechanicSink sink) { _a1.RegisterOwnedIds(sink); _a2.RegisterOwnedIds(sink); _a3.RegisterOwnedIds(sink); }
            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) { _a1.OnCastStarted(in caster, in cast, nowSec); _a2.OnCastStarted(in caster, in cast, nowSec); _a3.OnCastStarted(in caster, in cast, nowSec); }
            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) { _a1.OnCastFinished(in caster, in cast, nowSec); _a2.OnCastFinished(in caster, in cast, nowSec); _a3.OnCastFinished(in caster, in cast, nowSec); }
            public override void Update(in EncounterWorldView world) { _a1.Update(in world); _a2.Update(in world); _a3.Update(in world); }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!kb1.IsActive && !kb2.IsActive)
                {
                    _a1.Emit(in world, sink);
                    _a2.Emit(in world, sink);
                    _a3.Emit(in world, sink);
                }
            }
        }

        private sealed class BarbequeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private bool _imminent;

            public override void Reset()
            {
                _active = false;
                _imminent = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(22821u);

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x10 && mapEffect.State == 0x00020001u)
                    _active = true;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 23331u)
                    _imminent = true;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 22807u)
                    _imminent = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 22821u)
                {
                    _active = false;
                    _imminent = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var westHazard = HazardSpec.Rect(new Vector2(-19.5f, 0f), MathF.PI * 0.5f, 10f, 20f, world.NowSec, world.NowSec + 1.5f, id: 22821u, dangerWeight: 3f, actionId: 22821u);
                sink.SubmitHazard(in westHazard);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = new Vector2(_imminent ? 18.5f : MathF.Max(world.Player.PosXZ.X + 0.5f, 10f), 0f),
                    RadiusYalms = 3f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 1.5f,
                    IsMandatory = true
                });
            }
        }
    }
}
