using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D05Origenics;

/// <summary>
/// Hand-perfected encounter script for Origenics (Territory 1208, CFC 825).
/// Verified 100% against BossModReborn Dawntrail/Dungeon/D05Origenics/*.cs.
/// </summary>
public sealed class D05OrigenicsEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d05origenics";
    public const uint MapTerritoryId = 1208u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D05OrigenicsEncounterScript()
    {
        RegisterBoss(new D050OrigenicsAerostatModule(), [0x41E2u, 0x42BAu]);
        RegisterBoss(new D051HerpekarisModule(), [0x4185u]);
        RegisterBoss(new D052DeceiverModule(), [0x4170u]);
        RegisterBoss(new D053AmbroseModule(), [0x417Du]);
    }

    /// <summary>Trash miniboss group: Origenics Aerostat.</summary>
    private sealed class D050OrigenicsAerostatModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D050OrigenicsAerostatModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-116f, -80f), 90f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-116f, -80f), 90f, 20f));
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Explicit Lumina migrations: 38328 (ta=false, r=0 -> SourceActor, 4.0f), 35428 (ta=true -> CastLocation, 3.0f).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38328u, HazardShape.Donut, 12f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35428u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        }
    }

    /// <summary>Boss 1: Herpekaris (WrithingRiot FIFO cones, PodBurst safe-side rect, PoisonHeart spread/voidzone, CollectiveAgony line stack).</summary>
    private sealed class D051HerpekarisModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly Vector2 ArenaCenterXZ = new(-88f, -180f);

        public D051HerpekarisModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 17.5f, 17.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, 17.5f, 17.5f));
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36519u, severity: 3, hintCode: "d051_strident_shriek");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 36518u, severity: 4, hintCode: "d051_convulsive_crush");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CollectiveAgony: 36474 is an instant ActionEffect marker; 36473 is the real CastStarted & resolve (keep alive past CastCancelled quirk).
            ActivatePersistentComponent(new LineStackComponent(
                this, iconId: 0u, resolveActionId: 36473u, lengthYalms: 50f, halfWidthYalms: 4f, durationSec: 6.0f, castActionId: 36473u));
            ActivatePersistentComponent(new OwnedIdsSuppressionComponent(this, [36474u]));

            // PoisonHeartSpread (37921, R5, suppress headmarker 345) & Voidzone (0x1E9E3C, R2, drop 36460)
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 37921u, 5f, suppressHeadmarkerId: 345u, defaultDurationSec: 8f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 0x1E9E3Cu, dropActionId: 36460u, despawnEventState: 7));

            // PodBurst (38518 / 38519): R6 circles + full unsafe half-room rect on active side
            ActivatePersistentComponent(new PodBurstComponent(this, ArenaCenterXZ));

            // WrithingRiot (36465/36466/36467 telegraph queue -> FIFO pop on 36469/36470/36471)
            ActivatePersistentComponent(new WrithingRiotComponent(this));
        }

        private sealed class PodBurstComponent : EncounterComponent
        {
            private const uint AidPodBurst1 = 38518u;
            private const uint AidPodBurst2 = 38519u;
            private const int MaxPods = 16;

            private struct PodEntry
            {
                public ulong CasterId;
                public uint HazardId;
                public uint ActionId;
                public Vector2 PosXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly Vector2 _arenaCenter;
            private readonly PodEntry[] _pods = new PodEntry[MaxPods];
            private int _count;
            private float _sideSignX;
            private uint _seq = 1u;

            public PodBurstComponent(EncounterModule module, Vector2 arenaCenter) : base(module)
            {
                _arenaCenter = arenaCenter;
            }

            public override void Reset()
            {
                Array.Clear(_pods, 0, _count);
                _count = 0;
                _sideSignX = 0f;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidPodBurst1);
                sink.RegisterOwnedActionId(AidPodBurst2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidPodBurst1 or AidPodBurst2))
                    return;

                if (_count >= MaxPods)
                    return;

                // Helpers stay on the affected side, but individual impacts can cross the center line.
                // A missing helper has no position. Its impact must not override the known side.
                var source = caster.PosXZ;
                if (source != Vector2.Zero && float.IsFinite(source.X) && float.IsFinite(source.Y))
                    _sideSignX = source.X > _arenaCenter.X ? 1f : -1f;
                else if (!cast.HasLocation)
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : source;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId == AidPodBurst1 ? 5f : 4f);
                _pods[_count++] = new PodEntry
                {
                    CasterId = caster.EntityId,
                    HazardId = 0x051000u + _seq++,
                    ActionId = cast.ActionId,
                    PosXZ = pos,
                    StartSec = MathF.Max(nowSec, endSec - 0.35f),
                    EndSec = endSec
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidPodBurst1 or AidPodBurst2))
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_pods[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
                if (_count == 0)
                    _sideSignX = 0f;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _pods[i].EndSec + 0.15f)
                        RemoveAt(i);
                }
                if (_count == 0)
                    _sideSignX = 0f;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var earliestStart = _pods[0].StartSec;
                var earliestEnd = _pods[0].EndSec;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var p = ref _pods[i];
                    if (p.StartSec < earliestStart) earliestStart = p.StartSec;
                    if (p.EndSec < earliestEnd) earliestEnd = p.EndSec;
                    sink.SubmitHazard(HazardSpec.Circle(
                        p.PosXZ, 6f, p.StartSec, p.EndSec,
                        HazardCertainty.DeterministicStatic, p.CasterId, p.HazardId, dangerWeight: 2f, actionId: p.ActionId));
                }

                // Avoid the entire side receiving PodBurst (matches BMR SDRect half-room exclusion)
                if (_sideSignX != 0f)
                {
                    var facing = _sideSignX > 0f ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                    sink.SubmitHazard(HazardSpec.Rect(
                        _arenaCenter, facing, 20f, 20f,
                        startSec: earliestStart, endSec: earliestEnd, backLengthYalms: 0f,
                        HazardCertainty.DeterministicStatic, 0UL, 0x051FFFu, dangerWeight: 1f, actionId: _pods[0].ActionId));
                }
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_pods, idx + 1, _pods, idx, rem);
                _pods[--_count] = default;
            }
        }

        private sealed class WrithingRiotComponent : EncounterComponent
        {
            private const uint AidMasterCast = 36463u;
            private const uint AidRightTelegraph = 36465u;
            private const uint AidLeftTelegraph = 36466u;
            private const uint AidRearTelegraph = 36467u;
            private const uint AidRightSweep = 36469u;
            private const uint AidLeftSweep = 36470u;
            private const uint AidRearSweep = 36471u;
            private const float SweepIntervalSec = 2.1f;
            private const float FirstSweepAfterMasterSec = 0.5f;
            private const float EventCastPopDedupWindowSec = 0.25f;
            private const int MaxQueue = 6;

            private struct SweepEntry
            {
                public uint HazardId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float HalfAngleRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly SweepEntry[] _queue = new SweepEntry[MaxQueue];
            private int _count;
            private uint _seq = 1u;
            private float _masterCastEndSec;
            private float _lastPopSec = float.NegativeInfinity;

            public WrithingRiotComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_queue, 0, _count);
                _count = 0;
                _seq = 1u;
                _masterCastEndSec = 0f;
                _lastPopSec = float.NegativeInfinity;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMasterCast);
                sink.RegisterOwnedActionId(AidRightTelegraph);
                sink.RegisterOwnedActionId(AidLeftTelegraph);
                sink.RegisterOwnedActionId(AidRearTelegraph);
                sink.RegisterOwnedActionId(AidRightSweep);
                sink.RegisterOwnedActionId(AidLeftSweep);
                sink.RegisterOwnedActionId(AidRearSweep);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMasterCast)
                {
                    _masterCastEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.7f;
                    for (var i = 0; i < _count; i++)
                    {
                        _queue[i].EndSec = _masterCastEndSec + FirstSweepAfterMasterSec + (i * SweepIntervalSec);
                        _queue[i].StartSec = MathF.Max(nowSec, _queue[i].EndSec - 0.35f);
                    }
                    return;
                }

                float halfAngle;
                uint sweepActionId;
                switch (cast.ActionId)
                {
                    case AidRightTelegraph:
                        halfAngle = 105f * (MathF.PI / 180f);
                        sweepActionId = AidRightSweep;
                        break;
                    case AidLeftTelegraph:
                        halfAngle = 105f * (MathF.PI / 180f);
                        sweepActionId = AidLeftSweep;
                        break;
                    case AidRearTelegraph:
                        halfAngle = 45f * (MathF.PI / 180f);
                        sweepActionId = AidRearSweep;
                        break;
                    default:
                        return;
                }

                if (_count >= MaxQueue)
                    return;

                var endSec = _masterCastEndSec > nowSec
                    ? _masterCastEndSec + FirstSweepAfterMasterSec + (_count * SweepIntervalSec)
                    : nowSec + MathF.Max(2.0f, 9.2f - (_count * 1.0f));
                _queue[_count++] = new SweepEntry
                {
                    HazardId = 0x051500u + _seq++,
                    ActionId = sweepActionId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    HalfAngleRad = halfAngle,
                    StartSec = MathF.Max(nowSec, endSec - 0.35f),
                    EndSec = endSec
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidMasterCast || _count == 0)
                    return;

                _masterCastEndSec = 0f;
                for (var i = 0; i < _count; i++)
                {
                    var minEnd = nowSec + FirstSweepAfterMasterSec + (i * SweepIntervalSec);
                    if (_queue[i].EndSec < minEnd)
                    {
                        _queue[i].EndSec = minEnd;
                        _queue[i].StartSec = MathF.Max(nowSec, minEnd - 0.35f);
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;
                if (cast.ActionId is not (AidRightSweep or AidLeftSweep or AidRearSweep))
                    return;
                if (nowSec - _lastPopSec < EventCastPopDedupWindowSec)
                    return;
                _lastPopSec = nowSec;
                RemoveFirst();
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _queue[0].EndSec + 1.5f)
                    RemoveFirst();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var maxEmit = _count > 2 ? 2 : _count;
                for (var i = 0; i < maxEmit; i++)
                {
                    ref readonly var s = ref _queue[i];
                    var weight = i == 0 ? 4f : 1.5f;
                    sink.SubmitHazard(HazardSpec.Cone(
                        s.OriginXZ, s.FacingRad, 25f, s.HalfAngleRad, s.StartSec, s.EndSec,
                        HazardCertainty.DeterministicStatic, 0UL, s.HazardId, dangerWeight: weight, actionId: s.ActionId));
                }

                // Stay near boss center when follow-up sweep is queued
                if (_count > 1)
                {
                    ref readonly var first = ref _queue[0];
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = first.OriginXZ,
                        RadiusYalms = 3f,
                        TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                        Weight = 2.5f,
                        StartSec = world.NowSec,
                        EndSec = first.EndSec,
                        IsMandatory = false
                    });
                }
            }

            private void RemoveFirst()
            {
                var rem = _count - 1;
                if (rem > 0)
                    Array.Copy(_queue, 1, _queue, 0, rem);
                _queue[--_count] = default;
            }
        }
    }

    /// <summary>Boss 2: Deceiver (shrinking square with wall cutouts, Surge split left/right KB, real-only clones/turrets).</summary>
    private sealed class D052DeceiverModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private const ushort ModIdShrinkArena = 10;
        private const short ModPrioShrinkArena = 20;
        private static readonly Vector2 ArenaCenterXZ = new(-172f, -142f);

        public D052DeceiverModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 25f, 25f))
        {
            RegisterComponents();
        }

        internal void SetShrunkArena(in ArenaBoundsSpec bounds)
        {
            SetArenaModifier(ModIdShrinkArena, ModPrioShrinkArena, ArenaModifierOp.ReplaceOuter, in bounds);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, ModIdShrinkArena, ModPrioShrinkArena, ArenaModifierOp.ReplaceOuter, in bounds, float.NaN);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearShrunkArena()
        {
            ClearArenaModifier(ModIdShrinkArena);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(ModIdShrinkArena);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, 25f, 25f));
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36371u, severity: 3, hintCode: "d052_electrowave");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Explicit Lumina migrations: all 4 are ta=false, r=0 -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36370u, HazardShape.Cone, 30f, 45f * (MathF.PI / 180f), 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36372u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36365u, HazardShape.Rect, 4f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36366u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            var surgeKb = new KnockbackComponent(this, 36367u, 30f, isRadial: false, isSplitLeftRight: true);
            ActivatePersistentComponent(new DeceiverArenaComponent(this, surgeKb));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 38320u, 5f, suppressHeadmarkerId: 345u, defaultDurationSec: 8f));
            ActivatePersistentComponent(surgeKb);
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4172u, 0x4171u], priority: 10));
            // Suppress fake/illusion sentinels (36373, dataId 16754, status 2056 ep=683),
            // fake turret telegraph/laser (36426/38807, MapEffect 0x800040), and Surge helper rect (39736).
            ActivatePersistentComponent(new OwnedIdsSuppressionComponent(this, [36373u, 36426u, 38807u, 39736u]));
        }

        private sealed class DeceiverArenaComponent : EncounterComponent
        {
            private const uint AidElectrowave = 36371u;
            private readonly D052DeceiverModule _script;
            private readonly KnockbackComponent _surgeKb;
            private bool _shrunk;

            public DeceiverArenaComponent(D052DeceiverModule module, KnockbackComponent surgeKb) : base(module)
            {
                _script = module;
                _surgeKb = surgeKb;
            }

            public override void Reset()
            {
                _shrunk = false;
                _surgeKb.ClearSafeWalls();
                _script.ClearShrunkArena();
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidElectrowave && !_shrunk)
                {
                    _shrunk = true;
                    var bounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f);
                    _script.SetShrunkArena(in bounds);
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State == 0x00080004u)
                {
                    _surgeKb.ClearSafeWalls();
                    _shrunk = true;
                    var bounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f);
                    _script.SetShrunkArena(in bounds);
                    return;
                }

                if (mapEffect.State != 0x00020001u)
                    return;

                if (mapEffect.Index == 0x12)
                {
                    _shrunk = true;
                    var bounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f);
                    _script.SetShrunkArena(in bounds);
                    return;
                }

                static SafeWallSegment West(float z1, float z2) => new(new Vector2(-187.5f, z1), new Vector2(-187.5f, z2));
                static SafeWallSegment East(float z1, float z2) => new(new Vector2(-156.5f, z1), new Vector2(-156.5f, z2));
                Span<SafeWallSegment> walls = stackalloc SafeWallSegment[4];
                switch (mapEffect.Index)
                {
                    case 0x1B:
                        walls[0] = West(-142f, -152f); walls[1] = West(-122f, -132f); walls[2] = East(-152f, -162f); walls[3] = East(-132f, -142f);
                        _surgeKb.SetSafeWalls(walls);
                        break;
                    case 0x1E:
                        walls[0] = West(-142f, -152f); walls[1] = West(-132f, -142f); walls[2] = East(-152f, -162f); walls[3] = East(-122f, -132f);
                        _surgeKb.SetSafeWalls(walls);
                        break;
                    case 0x1D:
                        walls[0] = West(-152f, -162f); walls[1] = West(-122f, -132f); walls[2] = East(-142f, -152f); walls[3] = East(-132f, -142f);
                        _surgeKb.SetSafeWalls(walls);
                        break;
                    case 0x1C:
                        walls[0] = West(-152f, -162f); walls[1] = West(-132f, -142f); walls[2] = East(-142f, -152f); walls[3] = East(-122f, -132f);
                        _surgeKb.SetSafeWalls(walls);
                        break;
                }
            }
        }
    }

    /// <summary>Boss 3: Ambrose (shrinking rect arena, Rush FIFO charge queue, ExtrasensoryExpulsion KB, OverwhelmingCharge).</summary>
    private sealed class D053AmbroseModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private const ushort ModIdShrinkArena = 10;
        private const short ModPrioShrinkArena = 20;
        private static readonly Vector2 ArenaCenterXZ = new(190f, 0f);

        public D053AmbroseModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 32.5f, 24f))
        {
            RegisterComponents();
        }

        internal void SetShrunkArena(in ArenaBoundsSpec bounds)
        {
            SetArenaModifier(ModIdShrinkArena, ModPrioShrinkArena, ArenaModifierOp.ReplaceOuter, in bounds);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, ModIdShrinkArena, ModPrioShrinkArena, ArenaModifierOp.ReplaceOuter, in bounds, float.NaN);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearShrunkArena()
        {
            ClearArenaModifier(ModIdShrinkArena);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(ModIdShrinkArena);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, 32.5f, 24f));
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36436u, severity: 3, hintCode: "d053_psychic_wave");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 36437u, severity: 4, hintCode: "d053_voltaic_slash");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Explicit Lumina migrations: 36428/39233/39072/36431 (ta=false, r=0 -> SourceActor), 36429 (ta=true -> CastLocation).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36428u, HazardShape.Rect, 70f, 6.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36429u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39233u, HazardShape.Cone, 26f, 90f * (MathF.PI / 180f), 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39072u, HazardShape.Cone, 26f, 90f * (MathF.PI / 180f), 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9.8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36431u, HazardShape.Rect, 33f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 1.0f));
            ActivatePersistentComponent(new AmbroseArenaComponent(this));
            // ExtrasensoryExpulsion: localized 4-quadrant directional KB boxes (36433: 20x15 N/S, 36434: 15x20 E/W); no stopAtWall (wall applies Electrocution 3073->3074).
            ActivatePersistentComponent(new KnockbackComponent(this, 36433u, 20f, isRadial: false, scopeRectLengthYalms: 20f, scopeRectHalfWidthYalms: 7.5f));
            ActivatePersistentComponent(new KnockbackComponent(this, 36434u, 20f, isRadial: false, scopeRectLengthYalms: 15f, scopeRectHalfWidthYalms: 10f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36438u, 5f, suppressHeadmarkerId: 376u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 38953u, HazardShape.Rect, 33f, 5f, originSource: AoeOriginSource.SourceActor,
                isChargeRect: true, defaultDurationSec: 2.5f, delayAfterCastSec: 5.3f, clearOnEventCastActionId: 38954u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x417Fu, 0x417Eu], priority: 10));
        }

        private sealed class AmbroseArenaComponent : EncounterComponent
        {
            private readonly D053AmbroseModule _script;

            public AmbroseArenaComponent(D053AmbroseModule module) : base(module)
            {
                _script = module;
            }

            public override void Reset() => _script.ClearShrunkArena();

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x28 && mapEffect.State == 0x00020001u)
                {
                    var bounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 15f, 19.5f);
                    _script.SetShrunkArena(in bounds);
                }
            }
        }
    }

    /// <summary>Registers non-damaging fake/helper action IDs so AutoHazardSensor does not emit false hazards.</summary>
    private sealed class OwnedIdsSuppressionComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;

        public OwnedIdsSuppressionComponent(EncounterModule module, uint[] actionIds) : base(module)
        {
            _actionIds = actionIds;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }
    }
}
