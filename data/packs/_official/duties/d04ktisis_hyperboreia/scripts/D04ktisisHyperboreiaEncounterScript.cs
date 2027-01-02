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
            ActivatePersistentComponent(new HermeticaMeteorShelterComponent(this, cosmicKiss));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25889u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25898u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 25897u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5.0f));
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
            private const int MaxSlots = 4;
            private const float DurationSec = 6.0f;
            private const float SnapshotWindowSec = 0.35f;
            private const float ExpireGraceSec = 0.3f;

            private struct AeroSlot
            {
                public bool Active;
                public ulong CasterId;
                public ulong TargetEntityId;
                public float StartSec;
                public float EndSec;
            }

            private readonly AeroSlot[] _slots = new AeroSlot[MaxSlots];

            public override void Reset()
            {
                Array.Clear(_slots);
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
                    var slotIdx = -1;
                    for (var i = 0; i < MaxSlots; i++)
                    {
                        if (_slots[i].Active
                            && ((caster.EntityId != 0UL && _slots[i].CasterId == caster.EntityId)
                                || (caster.EntityId == 0UL && _slots[i].TargetEntityId == cast.TargetEntityId)))
                        {
                            slotIdx = i;
                            break;
                        }
                        if (slotIdx < 0 && !_slots[i].Active)
                            slotIdx = i;
                    }

                    if (slotIdx < 0)
                    {
                        slotIdx = 0;
                        for (var i = 1; i < MaxSlots; i++)
                        {
                            if (_slots[i].StartSec < _slots[slotIdx].StartSec)
                                slotIdx = i;
                        }
                    }

                    _slots[slotIdx] = new AeroSlot
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        TargetEntityId = cast.TargetEntityId,
                        StartSec = nowSec,
                        EndSec = nowSec + DurationSec
                    };
                }
                else if (cast.ActionId == 25900u)
                {
                    for (var i = 0; i < MaxSlots; i++)
                    {
                        if (!_slots[i].Active)
                            continue;
                        if (caster.EntityId != 0UL && _slots[i].CasterId == caster.EntityId)
                        {
                            _slots[i] = default;
                            break;
                        }
                        if (caster.EntityId == 0UL && cast.TargetEntityId != 0UL && _slots[i].TargetEntityId == cast.TargetEntityId)
                        {
                            _slots[i] = default;
                            break;
                        }
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < MaxSlots; i++)
                {
                    if (_slots[i].Active && world.NowSec > _slots[i].EndSec + ExpireGraceSec)
                        _slots[i] = default;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!world.HasPrimaryBoss)
                    return;

                var origin = world.PrimaryBoss.PosXZ;
                for (var i = 0; i < MaxSlots; i++)
                {
                    if (!_slots[i].Active)
                        continue;

                    if (!world.TryFindActor(_slots[i].TargetEntityId, out var target))
                        continue;

                    var delta = target.PosXZ - origin;
                    var facing = delta.LengthSquared() > 1e-4f ? MathF.Atan2(delta.X, delta.Y) : world.PrimaryBoss.FacingRad;
                    var selfOwned = _slots[i].TargetEntityId == world.Player.EntityId;
                    var startSec = MathF.Max(world.NowSec, _slots[i].EndSec - SnapshotWindowSec);
                    var spec = HazardSpec.Rect(
                        origin,
                        facing,
                        40f,
                        3f,
                        startSec,
                        _slots[i].EndSec,
                        certainty: selfOwned ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: _slots[i].TargetEntityId,
                        id: 25900u + (uint)i,
                        dangerWeight: 2f,
                        actionId: 25900u);
                    sink.SubmitHazard(in spec);

                    if (selfOwned)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.PersonalDamage,
                            TargetEntityId = world.Player.EntityId,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                            ActionOrStatusId = 25900u,
                            TriggerAtSec = MathF.Max(world.NowSec, _slots[i].EndSec),
                            Severity = 3,
                            HintCode = "true_aero_self"
                        });
                    }
                }
            }
        }

        /// <summary>
        /// Tracks the single intact meteor (0x348C) across both Hermetica (27836u) waves.
        /// The intact meteor transitions AnimState2 from 0 to 1 after surviving wave 1, so it must stay
        /// locked by EntityId until it despawns/dies rather than being filtered out by excludeAnimState2=1.
        /// </summary>
        private sealed class HermeticaMeteorShelterComponent(EncounterModule module, SimpleAoeComponent cosmicKiss) : EncounterComponent(module)
        {
            private const uint AidHermetica = 27836u;
            private const uint AidCosmicKiss = 25891u;
            private const uint MeteorDataId = 0x348Cu;
            private const int MaxActiveCasts = 16;
            private const float MaxRangeYalms = 50f;
            private const float DefaultDurationSec = 7f;
            private const float DefaultMeteorRadius = 2.5f;
            private const float DangerWeight = 6f;

            private struct ActiveCast
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly ActiveCast[] _casts = new ActiveCast[MaxActiveCasts];
            private int _count;
            private ulong _survivingMeteorId;
            private Vector2 _survivingMeteorPos;
            private float _survivingMeteorRadius = DefaultMeteorRadius;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
                _survivingMeteorId = 0UL;
                _survivingMeteorPos = default;
                _survivingMeteorRadius = DefaultMeteorRadius;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHermetica);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCosmicKiss)
                {
                    _survivingMeteorId = 0UL;
                    _survivingMeteorPos = default;
                    _survivingMeteorRadius = DefaultMeteorRadius;
                    return;
                }

                if (cast.ActionId != AidHermetica)
                    return;

                var originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var facingRad = cast.RotationRad;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
                var startSec = MathF.Max(nowSec, endSec - 0.35f);

                if (caster.EntityId != 0UL)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_casts[i].CasterId == caster.EntityId)
                        {
                            _casts[i] = new ActiveCast
                            {
                                CasterId = caster.EntityId,
                                OriginXZ = originXZ,
                                FacingRad = facingRad,
                                StartSec = startSec,
                                EndSec = endSec
                            };
                            return;
                        }
                    }
                }

                var entry = new ActiveCast
                {
                    CasterId = caster.EntityId,
                    OriginXZ = originXZ,
                    FacingRad = facingRad,
                    StartSec = startSec,
                    EndSec = endSec
                };

                if (_count < MaxActiveCasts)
                {
                    _casts[_count++] = entry;
                    return;
                }

                _casts[FindEarliestEndIndex()] = entry;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHermetica)
                    RemoveCastsByCaster(caster.EntityId);
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHermetica)
                    RemoveCastsByCaster(caster.EntityId);
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.EntityId != 0UL)
                {
                    RemoveCastsByCaster(actor.EntityId);
                    if (actor.EntityId == _survivingMeteorId)
                        _survivingMeteorId = 0UL;
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.EntityId != 0UL)
                {
                    RemoveCastsByCaster(actor.EntityId);
                    if (actor.EntityId == _survivingMeteorId)
                        _survivingMeteorId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    ref var c = ref _casts[i];
                    EncounterActor actor = default;
                    var hasLiveCaster = c.CasterId != 0UL && world.TryFindActor(c.CasterId, out actor);
                    var stillCastingSame = hasLiveCaster && actor.IsCasting && actor.CastActionId == AidHermetica;

                    if (stillCastingSame)
                    {
                        if (actor.CastRemainingSec > 0.05f)
                        {
                            var liveEnd = world.NowSec + actor.CastRemainingSec;
                            if (liveEnd > c.EndSec)
                            {
                                c.EndSec = liveEnd;
                                c.StartSec = MathF.Max(world.NowSec, liveEnd - 0.35f);
                            }
                        }
                        else if (world.NowSec >= c.EndSec)
                        {
                            c.EndSec = world.NowSec + 0.25f;
                        }
                    }

                    if (hasLiveCaster && actor.IsDead)
                    {
                        RemoveAt(i);
                        continue;
                    }

                    if (world.NowSec > c.EndSec + 0.15f && !stillCastingSame)
                        RemoveAt(i);
                }

                // Keep tracking the locked surviving meteor even after wave 1 cracks it (AnimState2 -> 1).
                var actors = world.Actors;
                if (_survivingMeteorId != 0UL)
                {
                    var foundLocked = false;
                    for (var i = 0; i < actors.Length; i++)
                    {
                        ref readonly var a = ref actors[i];
                        if (a.EntityId != _survivingMeteorId || a.DataId != MeteorDataId || a.IsDead)
                            continue;
                        _survivingMeteorPos = a.PosXZ;
                        _survivingMeteorRadius = a.HitboxRadius > 0.1f ? a.HitboxRadius : DefaultMeteorRadius;
                        foundLocked = true;
                        break;
                    }

                    if (!foundLocked)
                        _survivingMeteorId = 0UL;
                }

                if (_survivingMeteorId == 0UL)
                {
                    var intactCount = 0;
                    var crackedCount = 0;
                    ulong intactId = 0UL;
                    Vector2 intactPos = default;
                    var intactRadius = DefaultMeteorRadius;

                    for (var i = 0; i < actors.Length; i++)
                    {
                        ref readonly var a = ref actors[i];
                        if (a.DataId != MeteorDataId || a.IsDead)
                            continue;

                        if (a.AnimState2 == 1)
                        {
                            crackedCount++;
                        }
                        else
                        {
                            intactCount++;
                            intactId = a.EntityId;
                            intactPos = a.PosXZ;
                            intactRadius = a.HitboxRadius > 0.1f ? a.HitboxRadius : DefaultMeteorRadius;
                        }
                    }

                    if (intactCount == 1 && (crackedCount >= 1 || _count > 0))
                    {
                        _survivingMeteorId = intactId;
                        _survivingMeteorPos = intactPos;
                        _survivingMeteorRadius = intactRadius;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_survivingMeteorId != 0UL && cosmicKiss.ActiveCount == 0)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _survivingMeteorPos,
                        RadiusYalms = 5f,
                        TargetEntityId = _survivingMeteorId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1.0f,
                        IsMandatory = false
                    });
                }

                if (_count == 0)
                    return;

                var blockers = default(LineOfSightBlockerBuffer16);
                byte blockerCount = 0;

                if (_survivingMeteorId != 0UL)
                {
                    blockers[blockerCount++] = new LineOfSightBlocker(_survivingMeteorPos, _survivingMeteorRadius);
                }
                else
                {
                    var actors = world.Actors;
                    for (var i = 0; i < actors.Length && blockerCount < LineOfSightShelterSpec.MaxBlockers; i++)
                    {
                        ref readonly var a = ref actors[i];
                        if (a.DataId != MeteorDataId || a.IsDead || a.AnimState2 == 1)
                            continue;
                        blockers[blockerCount++] = new LineOfSightBlocker(a.PosXZ, a.HitboxRadius > 0.1f ? a.HitboxRadius : DefaultMeteorRadius);
                    }

                    if (blockerCount == 0)
                    {
                        for (var i = 0; i < actors.Length && blockerCount < LineOfSightShelterSpec.MaxBlockers; i++)
                        {
                            ref readonly var a = ref actors[i];
                            if (a.DataId != MeteorDataId || a.IsDead)
                                continue;
                            blockers[blockerCount++] = new LineOfSightBlocker(a.PosXZ, a.HitboxRadius > 0.1f ? a.HitboxRadius : DefaultMeteorRadius);
                        }
                    }
                }

                Span<int> order = stackalloc int[MaxActiveCasts];
                for (var i = 0; i < _count; i++)
                    order[i] = i;
                for (var i = 1; i < _count; i++)
                {
                    var key = order[i];
                    var keyEnd = _casts[key].EndSec;
                    var j = i - 1;
                    while (j >= 0 && _casts[order[j]].EndSec > keyEnd)
                    {
                        order[j + 1] = order[j];
                        j--;
                    }
                    order[j + 1] = key;
                }

                Span<bool> consumed = stackalloc bool[MaxActiveCasts];
                var waveIndex = 0u;
                for (var o = 0; o < _count; o++)
                {
                    if (consumed[o])
                        continue;

                    consumed[o] = true;
                    ref readonly var rep = ref _casts[order[o]];
                    var originXZ = rep.OriginXZ;
                    var facingRad = rep.FacingRad;
                    var startSec = rep.StartSec;
                    var endSec = rep.EndSec;
                    var ownerId = rep.CasterId;
                    var rectDir = HazardPrimitive.DirectionFromFacing(facingRad);

                    for (var j = o + 1; j < _count; j++)
                    {
                        if (consumed[j])
                            continue;

                        ref readonly var other = ref _casts[order[j]];
                        if (!CanMergeWave(originXZ, facingRad, endSec, rectDir, in other))
                            continue;

                        consumed[j] = true;
                        if (Vector2.Dot(other.OriginXZ - originXZ, rectDir) < 0f)
                            originXZ = other.OriginXZ;
                        if (other.StartSec < startSec)
                            startSec = other.StartSec;
                        if (other.EndSec > endSec)
                            endSec = other.EndSec;
                    }

                    var specId = waveIndex == 0u ? AidHermetica : AidHermetica ^ unchecked(waveIndex * 2654435761u);
                    var spec = new LineOfSightShelterSpec
                    {
                        Id = specId,
                        ActionId = AidHermetica,
                        Mode = LineOfSightMode.Rect,
                        OriginXZ = originXZ,
                        MaxRangeYalms = MaxRangeYalms,
                        FacingRad = facingRad,
                        HalfWidthYalms = 0f,
                        StartSec = startSec,
                        EndSec = endSec,
                        SafeInsideHitbox = false,
                        BlockersImpassable = true,
                        DangerWeight = DangerWeight,
                        OwnerEntityId = ownerId,
                        TargetPartyMask = PartyBitMask.All8,
                        Blockers = blockers,
                        BlockerCount = blockerCount
                    };
                    sink.SubmitLineOfSightShelter(in spec);
                    waveIndex++;
                }
            }

            private static bool CanMergeWave(Vector2 repOrigin, float repFacing, float repEndSec, Vector2 rectDir, in ActiveCast other)
            {
                if (MathF.Abs(other.EndSec - repEndSec) > 0.35f)
                    return false;
                if (MathF.Abs(MechanicsMath.AngleDelta(repFacing, other.FacingRad)) > 0.05f)
                    return false;

                return MathF.Abs(Vector2.Dot(other.OriginXZ - repOrigin, rectDir)) <= 2.0f;
            }

            private void RemoveCastsByCaster(ulong casterId)
            {
                if (_count == 0)
                    return;

                if (casterId != 0UL)
                {
                    for (var i = _count - 1; i >= 0; i--)
                    {
                        if (_casts[i].CasterId == casterId)
                            RemoveAt(i);
                    }
                    return;
                }

                var removedZero = false;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == 0UL)
                    {
                        RemoveAt(i);
                        removedZero = true;
                    }
                }
                if (!removedZero && _count > 0)
                    RemoveAt(FindEarliestEndIndex());
            }

            private int FindEarliestEndIndex()
            {
                var earliestIdx = 0;
                var earliestEnd = _casts[0].EndSec;
                for (var i = 1; i < _count; i++)
                {
                    if (_casts[i].EndSec < earliestEnd)
                    {
                        earliestEnd = _casts[i].EndSec;
                        earliestIdx = i;
                    }
                }
                return earliestIdx;
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casts, index + 1, _casts, index, remaining);
                _casts[--_count] = default;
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
                public uint Sequence;
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[MaxCastSlots];
            private int _count;
            private uint _nextSeq = 1u;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(25375u);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25375u && _count < MaxCastSlots)
                {
                    _entries[_count++] = new Entry
                    {
                        Sequence = _nextSeq++,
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
                    var endSec = e.EndSec;
                    if (endSec <= world.NowSec)
                        continue;
                    var start = MathF.Max(world.NowSec, endSec - 0.35f);
                    var spec = HazardSpec.Rect(e.OriginXZ, e.FacingRad, 40f, 2f, start, endSec, ownerEntityId: e.CasterId, id: HazardSpec.InstanceId(25375u, e.Sequence), actionId: 25375u);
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
