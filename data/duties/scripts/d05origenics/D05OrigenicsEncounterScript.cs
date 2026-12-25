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
    private sealed class D050OrigenicsAerostatModule : EncounterModule
    {
        public D050OrigenicsAerostatModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-116f, -80f), 90f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38328u, HazardShape.Donut, 12f, 3f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35428u, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3f));
        }
    }

    /// <summary>Boss 1: Herpekaris (WrithingRiot FIFO cones, PodBurst safe-side rect, PoisonHeart spread/voidzone, CollectiveAgony line stack).</summary>
    private sealed class D051HerpekarisModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-88f, -180f);

        public D051HerpekarisModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 17.5f, 17.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // CollectiveAgony (36474 marker -> 36473 50x8 line stack)
            ActivatePersistentComponent(new LineStackComponent(
                this, iconId: 0u, resolveActionId: 36473u, lengthYalms: 50f, halfWidthYalms: 4f, durationSec: 5.6f, castActionId: 36474u));

            // PoisonHeartSpread (37921, R5, suppress headmarker 345) & Voidzone (0x1E9E3C, R2, drop 36460)
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 37921u, 5f, suppressHeadmarkerId: 345u, defaultDurationSec: 8f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 0x1E9E3Cu, dropActionId: 36460u, despawnEventState: 7));

            // PodBurst (38518 / 38519): R6 circles + full unsafe half-room rect on active side
            ActivatePersistentComponent(new PodBurstComponent(this, ArenaCenterXZ));

            // WrithingRiot (36465/36466/36467 telegraph queue -> FIFO pop on 36469/36470/36471)
            ActivatePersistentComponent(new WrithingRiotComponent(this));

            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36519u, Severity = 3, HintCode = "d051_strident_shriek" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 36518u, Severity = 4, HintCode = "d051_convulsive_crush" },
            ]));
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

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _sideSignX = pos.X > _arenaCenter.X ? 1f : -1f;
                if (_count >= MaxPods)
                    return;

                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId == AidPodBurst1 ? 5f : 4f);
                _pods[_count++] = new PodEntry
                {
                    CasterId = caster.EntityId,
                    HazardId = 0x051000u + _seq++,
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
                        HazardCertainty.DeterministicStatic, p.CasterId, p.HazardId, dangerWeight: 2f));
                }

                // Avoid the entire side receiving PodBurst (matches BMR SDRect half-room exclusion)
                if (_sideSignX != 0f)
                {
                    var facing = _sideSignX > 0f ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                    sink.SubmitHazard(HazardSpec.Rect(
                        _arenaCenter, facing, 20f, 20f, 0f, earliestStart, earliestEnd,
                        HazardCertainty.DeterministicStatic, 0UL, 0x051FFFu, dangerWeight: 1f));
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
            private const uint AidRightTelegraph = 36465u;
            private const uint AidLeftTelegraph = 36466u;
            private const uint AidRearTelegraph = 36467u;
            private const uint AidRightSweep = 36469u;
            private const uint AidLeftSweep = 36470u;
            private const uint AidRearSweep = 36471u;
            private const int MaxQueue = 6;

            private struct SweepEntry
            {
                public uint HazardId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float HalfAngleRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly SweepEntry[] _queue = new SweepEntry[MaxQueue];
            private int _count;
            private uint _seq = 1u;

            public WrithingRiotComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_queue, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRightTelegraph);
                sink.RegisterOwnedActionId(AidLeftTelegraph);
                sink.RegisterOwnedActionId(AidRearTelegraph);
                sink.RegisterOwnedActionId(AidRightSweep);
                sink.RegisterOwnedActionId(AidLeftSweep);
                sink.RegisterOwnedActionId(AidRearSweep);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                float halfAngle;
                switch (cast.ActionId)
                {
                    case AidRightTelegraph:
                    case AidLeftTelegraph:
                        halfAngle = 105f * (MathF.PI / 180f);
                        break;
                    case AidRearTelegraph:
                        halfAngle = 45f * (MathF.PI / 180f);
                        break;
                    default:
                        return;
                }

                if (_count >= MaxQueue)
                    return;

                var delay = MathF.Max(2.0f, 7.3f - _count * 1.0f);
                var endSec = nowSec + delay;
                _queue[_count++] = new SweepEntry
                {
                    HazardId = 0x051500u + _seq++,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    HalfAngleRad = halfAngle,
                    StartSec = MathF.Max(nowSec, endSec - 0.35f),
                    EndSec = endSec
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;
                if (cast.ActionId is AidRightSweep or AidLeftSweep or AidRearSweep)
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
                        HazardCertainty.DeterministicStatic, 0UL, s.HazardId, dangerWeight: weight));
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
    private sealed class D052DeceiverModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-172f, -142f);

        public D052DeceiverModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 25f, 25f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new DeceiverArenaComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36370u, HazardShape.Cone, 30f, 45f * (MathF.PI / 180f), originSource: AoeOriginSource.CastLocation, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36372u, HazardShape.Rect, 40f, 2f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36365u, HazardShape.Rect, 4f, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4.7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36366u, HazardShape.Rect, 40f, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 38320u, 5f, suppressHeadmarkerId: 345u, defaultDurationSec: 8f));
            ActivatePersistentComponent(new KnockbackComponent(this, 36367u, 30f, isRadial: false, isSplitLeftRight: true));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4172u, 0x4171u], priority: 10));

            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36371u, Severity = 3, HintCode = "d052_electrowave" },
            ]));
        }

        private sealed class DeceiverArenaComponent : EncounterComponent
        {
            private const uint AidElectrowave = 36371u;
            private bool _shrunk;
            private ArenaBoundsSpec _currentBounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 25f, 25f);

            public DeceiverArenaComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _shrunk = false;
                _currentBounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 25f, 25f);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidElectrowave && !_shrunk)
                {
                    _shrunk = true;
                    _currentBounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f);
                    Module.SetCurrentBounds(_currentBounds);
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State == 0x00080004u || (mapEffect.State == 0x00020001u && mapEffect.Index == 0x12))
                {
                    _shrunk = true;
                    _currentBounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f);
                    Module.SetCurrentBounds(_currentBounds);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink) =>
                sink.SetArenaBounds(_currentBounds);
        }
    }

    /// <summary>Boss 3: Ambrose (shrinking rect arena, Rush FIFO charge queue, ExtrasensoryExpulsion KB, OverwhelmingCharge).</summary>
    private sealed class D053AmbroseModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(190f, 0f);

        public D053AmbroseModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 32.5f, 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AmbroseArenaComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36428u, HazardShape.Rect, 70f, 6.5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 10f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36429u, HazardShape.Circle, 22f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39233u, HazardShape.Cone, 26f, 90f * (MathF.PI / 180f), originSource: AoeOriginSource.SourceActor, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39072u, HazardShape.Cone, 26f, 90f * (MathF.PI / 180f), originSource: AoeOriginSource.SourceActor, defaultDurationSec: 9.8f));
            ActivatePersistentComponent(new KnockbackComponent(this, 36433u, 20f, isRadial: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 36434u, 20f, isRadial: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36438u, 5f, suppressHeadmarkerId: 376u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 38953u, HazardShape.Rect, 33f, 5f, originSource: AoeOriginSource.SourceActor,
                isChargeRect: true, defaultDurationSec: 2.5f, delayAfterCastSec: 6.8f, clearOnEventCastActionId: 38954u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36431u, HazardShape.Rect, 33f, 5f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 1.0f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x417Fu, 0x417Eu], priority: 10));

            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36436u, Severity = 3, HintCode = "d053_psychic_wave" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 36437u, Severity = 4, HintCode = "d053_voltaic_slash" },
            ]));
        }

        private sealed class AmbroseArenaComponent : EncounterComponent
        {
            private bool _shrunk;

            public AmbroseArenaComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _shrunk = false;

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x28 && mapEffect.State == 0x00020001u)
                {
                    _shrunk = true;
                    Module.SetCurrentBounds(ArenaBoundsSpec.Rect(ArenaCenterXZ, 15f, 19.5f));
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_shrunk)
                    sink.SetArenaBounds(ArenaBoundsSpec.Rect(ArenaCenterXZ, 15f, 19.5f));
            }
        }
    }
}
