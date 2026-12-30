using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D04ktisisHyperboreia;

/// <summary>
/// Generated from BossModReborn CFC 787 for duty 'd04ktisis_hyperboreia' (Territory 974).
/// </summary>
public sealed class D04ktisisHyperboreiaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d04ktisis_hyperboreia";
    public const uint MapTerritoryId = 974u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D04ktisisHyperboreiaEncounterScript()
    {
        RegisterBoss(new D043HermesModule(), [0x348Au]);
        RegisterBoss(new D041LyssaModule(), [0x3323u]);
        RegisterBoss(new D042LadonLordModule(), [0x3425u]);
    }

    private sealed class D043HermesModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(0f, -50f);
        private static readonly ArenaBoundsSpec StartingBounds = ArenaBoundsSpec.Circle(ArenaCenter, 21.5f);
        private static readonly ArenaBoundsSpec ShiftedBounds = ArenaBoundsSpec.Circle(ArenaCenter, 20f);

        public D043HermesModule()
            : base(StartingBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D04KtisisHyperboreia/D043Hermes.cs
            // Explicit CN Lumina durations and origins (ta=false & r=0 -> SourceActor; ta=true or r=100 -> CastLocation).
            var cosmicKiss = new SimpleAoeComponent(this, 25891u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5.0f);
            ActivatePersistentComponent(new TrismegistosArenaChangeComponent(this, ArenaCenter, ShiftedBounds));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25906u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 25905u, iconId: 218u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.1f));
            ActivatePersistentComponent(new TrueAeroFirstComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 27837u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10.0f));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 27836u, 50f, [0x348Cu], mode: LineOfSightMode.Rect, safeInsideHitbox: false, blockersImpassable: true, excludeAnimState2: 1));
            ActivatePersistentComponent(new TrueAeroIvMeteorGoalComponent(this, cosmicKiss));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25889u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25898u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 25897u, 6f, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25901u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(cosmicKiss);
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25886u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 25907u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }

        private sealed class TrismegistosArenaChangeComponent(EncounterModule module, Vector2 center, ArenaBoundsSpec shiftedBounds) : EncounterComponent(module)
        {
            private bool _donutActive;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _donutActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25886u && Module.CurrentBounds.HalfWidthOrRadius > 20f)
                {
                    _donutActive = true;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.5f;
                    _startSec = MathF.Max(nowSec, _endSec - 1.5f);
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x08 && mapEffect.State == 0x00020001u)
                {
                    _donutActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, shiftedBounds);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_donutActive && world.NowSec <= _endSec + 0.1f)
                {
                    var spec = HazardSpec.Donut(center, 20f, 22f, _startSec, _endSec, id: 25886u, dangerWeight: 3f, actionId: 25886u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class TrueAeroFirstComponent(EncounterModule module) : EncounterComponent(module)
        {
            private ulong _targetEntityId;
            private float _startSec;
            private float _endSec;
            private bool _active;

            public override void Reset()
            {
                _active = false;
                _targetEntityId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(25887u);
                sink.RegisterOwnedActionId(25900u);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25887u && cast.TargetEntityId != 0UL)
                {
                    _active = true;
                    _targetEntityId = cast.TargetEntityId;
                    _startSec = nowSec;
                    _endSec = nowSec + 5.7f;
                }
                else if (cast.ActionId == 25900u)
                {
                    _active = false;
                    _targetEntityId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.2f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || !world.HasPrimaryBoss || !world.TryFindActor(_targetEntityId, out var target))
                    return;

                var origin = world.PrimaryBoss.PosXZ;
                var delta = target.PosXZ - origin;
                var facing = delta.LengthSquared() > 1e-4f ? MathF.Atan2(delta.X, delta.Y) : world.PrimaryBoss.FacingRad;
                var selfOwned = _targetEntityId == world.Player.EntityId;
                var spec = HazardSpec.Rect(
                    origin,
                    facing,
                    40f,
                    3f,
                    _startSec,
                    _endSec,
                    certainty: selfOwned ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: _targetEntityId,
                    id: 25900u,
                    dangerWeight: 2f, actionId: 25900u);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class TrueAeroIvMeteorGoalComponent(EncounterModule module, SimpleAoeComponent cosmicKiss) : EncounterComponent(module)
        {
            private const uint MeteorDataId = 0x348Cu;

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (cosmicKiss.ActiveCount > 0)
                    return;

                var brokenCount = 0;
                var foundSurviving = false;
                Vector2 survivingPos = default;
                ulong survivingId = 0UL;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != MeteorDataId)
                        continue;

                    if (a.AnimState2 == 1)
                    {
                        brokenCount++;
                    }
                    else
                    {
                        foundSurviving = true;
                        survivingPos = a.PosXZ;
                        survivingId = a.EntityId;
                    }
                }

                if (brokenCount == 3 && foundSurviving)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = survivingPos,
                        RadiusYalms = 5f,
                        TargetEntityId = survivingId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1.0f,
                        IsMandatory = false
                    });
                }
            }
        }
    }

    private sealed class D041LyssaModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(-144f, 49f),
            19.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(-144f, 28.852f), 20f, 1.25f),
                ArenaCutout.Rect(new Vector2(-144f, 69.197f), 20f, 1.25f),
            ]);

        public D041LyssaModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D04KtisisHyperboreia/D041Lyssa.cs
            ActivatePersistentComponent(new HeavySmashComponent(this));
            ActivatePersistentComponent(new PunishingSliceComponent(this));
            ActivatePersistentComponent(new PillarPierceAoeComponent(this));
            // 25179 (Ice Pillar): Lumina cast=3.0s, ct=2, er=4, ta=false, r=0 -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25179u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25181u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25182u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class PillarPierceAoeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxCastSlots = 16;
            private struct Entry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[MaxCastSlots];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(25375u);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25375u && _count < MaxCastSlots)
                {
                    _entries[_count++] = new Entry
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                    };
                }
                else if (cast.ActionId == 25180u)
                {
                    var syncEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                    for (var i = 0; i < _count; i++)
                        _entries[i].EndSec = syncEnd;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 25375u)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].CasterId == caster.EntityId)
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
                    if (world.NowSec > _entries[i].EndSec + 0.25f)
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
                    var start = MathF.Max(world.NowSec, e.EndSec - 0.35f);
                    var spec = HazardSpec.Rect(e.OriginXZ, e.FacingRad, 40f, 2f, start, e.EndSec, ownerEntityId: e.CasterId, id: 25375u, actionId: 25375u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class PunishingSliceComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;
            private int _numCasts;

            public override void Reset()
            {
                _active = false;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(25177u);

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                var found = true;
                Vector2 pos = default;
                float deg = 0f;
                switch (mapEffect.Index, mapEffect.State)
                {
                    case (0x00, 0x00200010u): pos = new(-154.825f, 42.75f); deg = 60f; break;
                    case (0x00, 0x01000080u): pos = new(-154.825f, 55.25f); deg = 119.997f; break;
                    case (0x00, 0x00020001u): pos = new(-144f, 36.5f); deg = -0.003f; break;
                    case (0x01, 0x00200010u): pos = new(-144f, 61.5f); deg = -180f; break;
                    case (0x01, 0x01000080u): pos = new(-133.175f, 55.25f); deg = -120.003f; break;
                    case (0x01, 0x00020001u): pos = new(-133.175f, 42.75f); deg = -60.005f; break;
                    default: found = false; break;
                }

                if (found)
                {
                    _active = true;
                    _originXZ = pos;
                    _facingRad = deg * (MathF.PI / 180f);
                    _endSec = mapEffect.ObservedAtSec + (_numCasts == 0 ? 13f : 16f);
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25177u)
                {
                    _numCasts++;
                    _active = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var start = MathF.Max(world.NowSec, _endSec - 0.35f);
                var spec = HazardSpec.Rect(_originXZ, _facingRad, 50f, 25f, start, _endSec, id: 25177u, dangerWeight: 3f, actionId: 25177u);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class HeavySmashComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly StackWithCastComponent _inner = new(module, 25180u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f);
            private static readonly Vector2 BuddySafeCenter = new(-139f, 47f);
            private bool _active;
            private float _endSec;

            public override void Reset()
            {
                _inner.Reset();
                _active = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                _inner.OnCastStarted(in caster, in cast, nowSec);
                if (cast.ActionId == 25180u)
                {
                    _active = true;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                _inner.OnCastFinished(in caster, in cast, nowSec);
                if (cast.ActionId == 25180u)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                _inner.Update(in world);
                if (_active && world.NowSec > _endSec + 0.2f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                for (var i = 0; i < world.Party.Length; i++)
                {
                    if (world.Party[i].IsNpcBuddy && world.Party[i].IsAlive)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = BuddySafeCenter,
                            RadiusYalms = 5f,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 4f,
                            StartSec = world.NowSec,
                            EndSec = _endSec,
                            IsMandatory = true
                        });
                        return;
                    }
                }

                _inner.Emit(in world, sink);
            }
        }
    }

    private sealed class D042LadonLordModule : EncounterModule
    {
        public D042LadonLordModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 48f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D04KtisisHyperboreia/D042LadonLord.cs
            ActivatePersistentComponent(new PyricBreathComponent(this));
            // 25742 (Pyric Blast stack): Lumina cast=4.0s; 25745 (Pyric Sphere cross): cast=10.0s, ta=false, r=0 -> SourceActor.
            ActivatePersistentComponent(new StackWithCastComponent(this, 25742u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25745u, HazardShape.Cross, 50f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25741u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25743u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class PyricBreathComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SidMiddleHead = 2812u;
            private const uint SidLeftHead = 2813u;
            private const uint SidRightHead = 2814u;
            private const float ConeAngle = 120f * (MathF.PI / 180f);
            private const float HalfAngle = 60f * (MathF.PI / 180f);

            private struct BreathAoe
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public uint ActionId;
            }

            private readonly uint[] _buffs = new uint[4];
            private int _buffCount;
            private readonly BreathAoe[] _aoes = new BreathAoe[4];
            private int _aoeCount;

            public override void Reset()
            {
                _buffCount = 0;
                _aoeCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(25734u);
                sink.RegisterOwnedActionId(25735u);
                sink.RegisterOwnedActionId(25736u);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId is SidMiddleHead or SidLeftHead or SidRightHead && _buffCount < _buffs.Length)
                    _buffs[_buffCount++] = status.StatusId;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (25734u or 25735u or 25736u))
                    return;

                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
                if (_aoeCount < _aoes.Length)
                    _aoes[_aoeCount++] = new BreathAoe { OriginXZ = origin, FacingRad = cast.RotationRad, EndSec = end, ActionId = cast.ActionId };

                if (_buffCount >= 2 && _aoeCount < _aoes.Length)
                {
                    var b0 = _buffs[0];
                    var offset = _buffs[1] switch
                    {
                        SidRightHead => b0 == SidMiddleHead ? -ConeAngle : -2f * ConeAngle,
                        SidLeftHead => b0 == SidMiddleHead ? ConeAngle : 2f * ConeAngle,
                        SidMiddleHead => b0 == SidLeftHead ? -ConeAngle : ConeAngle,
                        _ => 0f
                    };
                    _aoes[_aoeCount++] = new BreathAoe
                    {
                        OriginXZ = origin,
                        FacingRad = MechanicsMath.NormalizeSignedAngle(cast.RotationRad + offset),
                        EndSec = end + 2.1f,
                        ActionId = cast.ActionId
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (25734u or 25735u or 25736u))
                    return;
                if (_aoeCount > 0)
                {
                    Array.Copy(_aoes, 1, _aoes, 0, --_aoeCount);
                    _aoes[_aoeCount] = default;
                }
                if (_buffCount > 0)
                {
                    Array.Copy(_buffs, 1, _buffs, 0, --_buffCount);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 25737u or 25738u or 25739u)
                {
                    _aoeCount = 0;
                    _buffCount = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var start = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    var weight = i == 0 && _aoeCount > 1 ? 3f : 1.5f;
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, 40f, HalfAngle, start, a.EndSec, id: 25734u + (uint)i, dangerWeight: weight, actionId: a.ActionId);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }
}
