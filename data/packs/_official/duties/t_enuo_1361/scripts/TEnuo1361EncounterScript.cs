using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TEnuo1361;

/// <summary>
/// Encounter script for Normal Trial 'The Unmaking' (duty 't_enuo_1361', Territory 1361, CFC 1115).
/// Built from live combat log 20261226_121108_T1361_BLM_0001.jsonl and BMR T08Enuo:
/// covers Naught Hunts chasers (48474/49940, Wave-2 immediate continuation, Tether 405 radar-only),
/// Deep Freeze proximity flares (49965/49966 + Icon 327), Void Expansion (49929-49934 + Tether 391/392),
/// Chaos Torrent wave-gated cones (49950-49953), Void Vortex DonutSector arcs centered on arena (49942-49949),
/// Meltdown (49962-49964 + Icon 558), Dark Holy stack (49967-49968 + Icon 161),
/// Dimension Zero line stack (49969-49970 + Icon 719), and Add Phase MapEffect-gated Rect(80,80) arena.
/// </summary>
public sealed class TEnuo1361EncounterScript : EcsEncounterModule
{
    public const string Key = "t_enuo_1361";
    public const uint MapTerritoryId = 1361u;

    private const ushort TagAddPhaseStart = 10;
    private const ushort TagAddPhaseEnd = 11;
    private const ushort ModIdAddPhaseArena = 10;
    private const short ModPrioAddPhaseArena = 10;
    private const byte MapEffectAddPhaseIndex = 0;
    private const uint MapEffectAddPhaseEnter = 0x00020001u;
    private const uint MapEffectAddPhaseExit = 0x00080004u;

    public const uint OidEnuo = 19897u;
    public const uint OidVoidVortex = 19899u;
    public const uint OidGiantShadow = 19900u;
    public const uint OidShadow = 19901u;
    public const uint OidBeacon = 19902u;
    public const uint OidChaser = 20148u;

    public const uint AidAlmagest = 49928u;
    public const uint AidVoidActivity = 49929u;
    public const uint AidVoidActivityHit = 49930u;
    public const uint AidVoidExpansion1 = 49931u;
    public const uint AidVoidExpansion2 = 49932u;
    public const uint AidVoidExpansionBig = 49933u;
    public const uint AidVoidExpansionSmall = 49934u;
    public const uint AidNaughtHuntsVisual = 49939u;
    public const uint AidChaseInstant = 49940u;
    public const uint AidNaughtHuntsAgainVisual = 49941u;
    public const uint AidVoidVortexVisual = 49942u;
    public const uint AidTorrentLand1 = 49943u;
    public const uint AidTorrentLand2 = 49944u;
    public const uint AidTorrentLand3 = 49945u;
    public const uint AidTorrentArc1 = 49946u;
    public const uint AidTorrentArc2 = 49947u;
    public const uint AidTorrentArc3 = 49948u;
    public const uint AidVoidVortexHit = 49949u;
    public const uint AidChaosTorrentVisual1 = 49950u;
    public const uint AidChaosTorrentVisual2 = 49951u;
    public const uint AidChaosTorrentVisual3 = 49952u;
    public const uint AidChaosTorrentCone = 49953u;
    public const uint AidVoidDomain = 49954u;
    public const uint AidVoidBigImpactVisual = 49955u;
    public const uint AidVoidImpactVisual = 49956u;
    public const uint AidVoidBigImpactPulse = 49957u;
    public const uint AidVoidWaveLine = 49958u;
    public const uint AidLightlessWorld = 49959u;
    public const uint AidLightlessWorldHit1 = 49960u;
    public const uint AidLightlessWorldHit2 = 49961u;
    public const uint AidMeltdownVisual = 49962u;
    public const uint AidMeltdownStatic = 49963u;
    public const uint AidMeltdownSpread = 49964u;
    public const uint AidDeepFreezeVisual = 49965u;
    public const uint AidDeepFreezeHit = 49966u;
    public const uint AidDarkHolyVisual = 49967u;
    public const uint AidDarkHolyStack = 49968u;
    public const uint AidDimensionZeroVisual = 49969u;
    public const uint AidDimensionZeroHits = 49970u;
    public const uint AidMeteorain = 49971u;
    public const uint AidVoidBigImpact = 49981u;
    public const uint AidChaseCast = 48474u;
    public const uint AidVoidImpactCircle = 50667u;

    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public static readonly ArenaBoundsSpec AddPhaseArena = ArenaBoundsSpec.Rect(ArenaCenterXZ, 80f, 80f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public TEnuo1361EncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f));

        b.MapEffect(MapEffectAddPhaseIndex, MapEffectAddPhaseEnter, TagAddPhaseStart);
        b.MapEffect(MapEffectAddPhaseIndex, MapEffectAddPhaseExit, TagAddPhaseEnd);
        b.Action(AidVoidBigImpactVisual, TagAddPhaseStart);
        b.Action(AidVoidBigImpact, TagAddPhaseStart);
        b.Action(AidLightlessWorld, TagAddPhaseEnd);
        b.Action(AidVoidExpansion2, TagAddPhaseEnd);
        b.Action(AidAlmagest, TagAddPhaseEnd);

        b.On(MechEventKind.MapEffect, TagAddPhaseStart)
            .SetArenaModifier(ModIdAddPhaseArena, ModPrioAddPhaseArena, ArenaModifierOp.ReplaceOuter, AddPhaseArena);
        b.On(MechEventKind.CastStarted, TagAddPhaseStart)
            .SetArenaModifier(ModIdAddPhaseArena, ModPrioAddPhaseArena, ArenaModifierOp.ReplaceOuter, AddPhaseArena);
        b.On(MechEventKind.MapEffect, TagAddPhaseEnd)
            .ClearArenaModifier(ModIdAddPhaseArena);
        b.On(MechEventKind.CastStarted, TagAddPhaseEnd)
            .ClearArenaModifier(ModIdAddPhaseArena);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMeteorain, severity: 3, hintCode: "meteorain");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAlmagest, severity: 4, hintCode: "almagest");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMeltdownVisual, severity: 3, hintCode: "meltdown");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDeepFreezeHit, severity: 3, hintCode: "deep_freeze");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLightlessWorld, severity: 4, hintCode: "lightless_world");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVoidBigImpact, severity: 3, hintCode: "void_big_impact");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TEnuo1361NaughtHuntsComponent(this));
        ActivatePersistentComponent(new TEnuo1361DeepFreezeComponent(this));
        ActivatePersistentComponent(new TEnuo1361VoidExpansionComponent(this));
        ActivatePersistentComponent(new TEnuo1361ChaosTorrentComponent(this));
        ActivatePersistentComponent(new TEnuo1361VoidVortexComponent(this));
        ActivatePersistentComponent(new TEnuo1361DimensionZeroComponent(this));
        ActivatePersistentComponent(new TEnuo1361AddsComponent(this));
        ActivatePersistentComponent(new TEnuo1361VisualIdsComponent(this));

        ActivatePersistentComponent(new SimpleAoeComponent(this, AidMeltdownStatic, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4.7f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidMeltdownSpread, 5f, suppressHeadmarkerId: 558u, defaultDurationSec: 4.7f));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidDarkHolyStack, 6f, suppressHeadmarkerId: 161u, defaultDurationSec: 4.7f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidVoidImpactCircle, HazardShape.Circle, 10f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 7.7f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidVoidWaveLine, HazardShape.Rect, 100f, 2f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.7f));

        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidBeacon], priority: 25, reasonCode: "focus_beacon"));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidShadow], priority: 20, reasonCode: "focus_shadow"));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidGiantShadow], priority: 10, reasonCode: "focus_giant_shadow"));
    }

    private sealed class TEnuo1361VisualIdsComponent : EncounterComponent
    {
        public TEnuo1361VisualIdsComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMeltdownVisual);
            sink.RegisterOwnedActionId(AidDarkHolyVisual);
            sink.RegisterOwnedActionId(AidMeteorain);
            sink.RegisterOwnedActionId(AidAlmagest);
        }
    }

    private sealed class TEnuo1361NaughtHuntsComponent : EncounterComponent
    {
        private const uint IconNaughtHuntTarget = 172u;
        private const uint TetherNaughtHuntFirst = 404u;
        private const uint TetherNaughtHuntJump = 405u;

        private const float ChaseRadius = 6f;
        private const float MoveDistance = 2.95f;
        private const float StepSec = 0.68f;
        private const float InitialCastDelaySec = 6.0f;
        private const int MaxChasers = 4;
        private const int MaxJumps = 4;

        private struct ChaserEntry
        {
            public bool Active;
            public ulong SourceId;
            public ulong TargetId;
            public Vector2 PosXZ;
            public bool IsInitialCast;
            public int CastsDone;
            public float NextAtSec;
        }

        private struct JumpEntry
        {
            public bool Active;
            public ulong SourceId;
            public ulong TargetId;
        }

        private readonly ChaserEntry[] _chasers = new ChaserEntry[MaxChasers];
        private readonly JumpEntry[] _jumps = new JumpEntry[MaxJumps];

        public TEnuo1361NaughtHuntsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_chasers, 0, _chasers.Length);
            Array.Clear(_jumps, 0, _jumps.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidNaughtHuntsVisual);
            sink.RegisterOwnedActionId(AidNaughtHuntsAgainVisual);
            sink.RegisterOwnedActionId(AidChaseCast);
            sink.RegisterOwnedActionId(AidChaseInstant);
            sink.RegisterOwnedHeadmarkerId(IconNaughtHuntTarget);
            sink.RegisterOwnedTetherId(TetherNaughtHuntFirst);
            sink.RegisterOwnedTetherId(TetherNaughtHuntJump);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherNaughtHuntFirst)
            {
                for (var i = 0; i < MaxChasers; i++)
                {
                    if (_chasers[i].Active && _chasers[i].SourceId == source.EntityId)
                    {
                        // Wave-2 retarget continues pulsing immediately without a 6s initial cast delay.
                        _chasers[i].TargetId = tether.TargetEntityId;
                        _chasers[i].PosXZ = source.PosXZ;
                        _chasers[i].IsInitialCast = false;
                        _chasers[i].CastsDone = 0;
                        _chasers[i].NextAtSec = nowSec + StepSec;
                        return;
                    }
                }

                for (var i = 0; i < MaxChasers; i++)
                {
                    if (!_chasers[i].Active)
                    {
                        _chasers[i] = new ChaserEntry
                        {
                            Active = true,
                            SourceId = source.EntityId,
                            TargetId = tether.TargetEntityId,
                            PosXZ = source.PosXZ,
                            IsInitialCast = true,
                            CastsDone = 0,
                            NextAtSec = nowSec + InitialCastDelaySec
                        };
                        return;
                    }
                }
            }
            else if (tether.TetherId == TetherNaughtHuntJump)
            {
                // Preview transfer tether is radar-only and must never emit a hazard capsule.
                for (var i = 0; i < MaxJumps; i++)
                {
                    if (!_jumps[i].Active)
                    {
                        _jumps[i] = new JumpEntry { Active = true, SourceId = source.EntityId, TargetId = tether.TargetEntityId };
                        return;
                    }
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChaseCast)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.7f;
            for (var i = 0; i < MaxChasers; i++)
            {
                if (_chasers[i].Active && _chasers[i].SourceId == caster.EntityId)
                {
                    _chasers[i].PosXZ = pos;
                    _chasers[i].IsInitialCast = true;
                    _chasers[i].NextAtSec = endSec;
                    return;
                }
            }

            for (var i = 0; i < MaxChasers; i++)
            {
                if (!_chasers[i].Active)
                {
                    _chasers[i] = new ChaserEntry
                    {
                        Active = true,
                        SourceId = caster.EntityId,
                        TargetId = 0UL,
                        PosXZ = pos,
                        IsInitialCast = true,
                        CastsDone = 0,
                        NextAtSec = endSec
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChaseCast)
                return;

            for (var i = 0; i < MaxChasers; i++)
            {
                if (_chasers[i].Active && _chasers[i].SourceId == caster.EntityId)
                {
                    _chasers[i].IsInitialCast = false;
                    _chasers[i].NextAtSec = nowSec + StepSec;
                    return;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChaseInstant)
                return;

            var hitPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var bestIdx = -1;
            if (caster.EntityId != 0UL)
            {
                for (var i = 0; i < MaxChasers; i++)
                {
                    if (_chasers[i].Active && _chasers[i].SourceId == caster.EntityId)
                    {
                        bestIdx = i;
                        break;
                    }
                }
            }
            if (bestIdx < 0)
            {
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < MaxChasers; i++)
                {
                    if (!_chasers[i].Active)
                        continue;
                    var dSq = Vector2.DistanceSquared(_chasers[i].PosXZ, hitPos);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }
            }

            if (bestIdx >= 0)
            {
                _chasers[bestIdx].PosXZ = hitPos;
                _chasers[bestIdx].IsInitialCast = false;
                _chasers[bestIdx].CastsDone++;
                _chasers[bestIdx].NextAtSec = nowSec + StepSec;
            }
            else if (caster.EntityId != 0UL)
            {
                for (var i = 0; i < MaxChasers; i++)
                {
                    if (!_chasers[i].Active)
                    {
                        _chasers[i] = new ChaserEntry
                        {
                            Active = true,
                            SourceId = caster.EntityId,
                            TargetId = 0UL,
                            PosXZ = hitPos,
                            IsInitialCast = false,
                            CastsDone = 1,
                            NextAtSec = nowSec + StepSec
                        };
                        return;
                    }
                }
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            // TetherBroken can arrive with TetherId == 0u; clear preview jumps only and keep chasers alive
            // so a Wave-2 Tether immediately reuses the slot instead of regressing to the 6s initial delay.
            if (tether.TetherId == 0u || tether.TetherId == TetherNaughtHuntJump)
            {
                for (var i = 0; i < MaxJumps; i++)
                {
                    if (_jumps[i].Active && _jumps[i].SourceId == source.EntityId &&
                        (tether.TargetEntityId == 0UL || _jumps[i].TargetId == tether.TargetEntityId))
                        _jumps[i].Active = false;
                }
            }
            if (tether.TetherId == 0u || tether.TetherId == TetherNaughtHuntFirst)
            {
                for (var i = 0; i < MaxChasers; i++)
                {
                    if (_chasers[i].Active && _chasers[i].SourceId == source.EntityId &&
                        (tether.TargetEntityId == 0UL || _chasers[i].TargetId == tether.TargetEntityId))
                        _chasers[i].TargetId = 0UL;
                }
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            for (var i = 0; i < MaxChasers; i++)
            {
                if (_chasers[i].Active && _chasers[i].SourceId == actor.EntityId)
                    _chasers[i].Active = false;
            }
            for (var i = 0; i < MaxJumps; i++)
            {
                if (_jumps[i].Active && (_jumps[i].SourceId == actor.EntityId || _jumps[i].TargetId == actor.EntityId))
                    _jumps[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxChasers; i++)
            {
                if (_chasers[i].Active && world.NowSec > _chasers[i].NextAtSec + 2.0f)
                    _chasers[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxChasers; i++)
            {
                if (!_chasers[i].Active)
                    continue;
                ref readonly var c = ref _chasers[i];
                if (c.IsInitialCast)
                {
                    var endSec = MathF.Max(world.NowSec + 0.2f, c.NextAtSec);
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.PosXZ,
                        ChaseRadius,
                        MathF.Max(world.NowSec, endSec - 0.35f),
                        endSec,
                        id: AidChaseCast + (uint)i,
                        dangerWeight: 2.5f,
                        actionId: AidChaseCast));
                    continue;
                }

                var idBase = AidChaseInstant + (uint)(i * 10);
                sink.SubmitHazard(HazardSpec.Circle(
                    c.PosXZ,
                    ChaseRadius,
                    world.NowSec,
                    MathF.Max(world.NowSec + 0.35f, c.NextAtSec),
                    id: idBase,
                    dangerWeight: 3.0f,
                    isTrailingWave: true,
                    actionId: AidChaseInstant));

                if (world.TryFindActor(c.TargetId, out var tgt) && !tgt.IsDead)
                {
                    var toTgt = tgt.PosXZ - c.PosXZ;
                    var dist = toTgt.Length();
                    if (dist > 0.1f)
                    {
                        var dir = toTgt / dist;
                        var step1Pos = c.PosXZ + (dir * MathF.Min(MoveDistance, dist));
                        sink.SubmitHazard(HazardSpec.Circle(
                            step1Pos,
                            ChaseRadius,
                            MathF.Max(world.NowSec, c.NextAtSec - 0.35f),
                            MathF.Max(world.NowSec + 0.5f, c.NextAtSec + StepSec),
                            id: idBase + 1u,
                            dangerWeight: 3.0f,
                            isTrailingWave: true,
                            actionId: AidChaseInstant));

                        if (dist > MoveDistance)
                        {
                            var step2Pos = c.PosXZ + (dir * MathF.Min(MoveDistance * 2f, dist));
                            sink.SubmitFutureHazard(HazardSpec.Circle(
                                step2Pos,
                                ChaseRadius,
                                c.NextAtSec,
                                c.NextAtSec + (StepSec * 2f),
                                id: idBase + 2u,
                                dangerWeight: 2.0f,
                                isTrailingWave: true,
                                actionId: AidChaseInstant));
                        }
                    }
                }
            }

            for (var i = 0; i < MaxJumps; i++)
            {
                if (!_jumps[i].Active)
                    continue;
                if (world.TryFindActor(_jumps[i].SourceId, out var src) &&
                    world.TryFindActor(_jumps[i].TargetId, out var dst))
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = TetherNaughtHuntJump + (uint)i,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = src.PosXZ,
                        SecondaryXZ = dst.PosXZ,
                        Label = "hunt_jump"
                    });
                }
            }
        }
    }

    private sealed class TEnuo1361DeepFreezeComponent : EncounterComponent
    {
        private const uint IconDeepFreezeFlare = 327u;
        private const float FlareRadius = 15f;
        private const int MaxFlares = 4;

        private struct FlareEntry
        {
            public bool Active;
            public ulong CasterId;
            public ulong TargetId;
            public Vector2 FallbackPosXZ;
            public float EndSec;
        }

        private readonly FlareEntry[] _flares = new FlareEntry[MaxFlares];

        public TEnuo1361DeepFreezeComponent(EncounterModule module) : base(module) { }

        public override void Reset() => Array.Clear(_flares, 0, _flares.Length);

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDeepFreezeVisual);
            sink.RegisterOwnedActionId(AidDeepFreezeHit);
            sink.RegisterOwnedHeadmarkerId(IconDeepFreezeFlare);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDeepFreezeHit)
                return;

            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.7f;
            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.EntityId;
            var fallback = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;

            for (var i = 0; i < MaxFlares; i++)
            {
                if (_flares[i].Active && _flares[i].CasterId == caster.EntityId)
                {
                    _flares[i].TargetId = targetId;
                    _flares[i].FallbackPosXZ = fallback;
                    _flares[i].EndSec = endSec;
                    return;
                }
            }

            for (var i = 0; i < MaxFlares; i++)
            {
                if (!_flares[i].Active)
                {
                    _flares[i] = new FlareEntry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        TargetId = targetId,
                        FallbackPosXZ = fallback,
                        EndSec = endSec
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDeepFreezeHit)
                return;
            ClearByCaster(caster.EntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDeepFreezeHit)
                return;
            ClearByCaster(caster.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxFlares; i++)
            {
                if (_flares[i].Active && world.NowSec > _flares[i].EndSec + 0.5f)
                    _flares[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxFlares; i++)
            {
                if (!_flares[i].Active)
                    continue;
                ref readonly var f = ref _flares[i];
                var pos = world.TryFindActor(f.TargetId, out var tgt) ? tgt.PosXZ : f.FallbackPosXZ;
                var isSelf = f.TargetId == world.Player.EntityId;
                var endSec = MathF.Max(world.NowSec + 0.1f, f.EndSec);
                sink.SubmitHazard(HazardSpec.Circle(
                    pos,
                    FlareRadius,
                    MathF.Max(world.NowSec, endSec - 0.35f),
                    endSec,
                    certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: f.TargetId,
                    id: AidDeepFreezeHit + (uint)i,
                    dangerWeight: 2.5f,
                    actionId: AidDeepFreezeHit));
            }
        }

        private void ClearByCaster(ulong casterId)
        {
            for (var i = 0; i < MaxFlares; i++)
            {
                if (_flares[i].Active && _flares[i].CasterId == casterId)
                    _flares[i].Active = false;
            }
        }
    }

    private sealed class TEnuo1361VoidExpansionComponent : EncounterComponent
    {
        private const uint TetherExpansion1 = 391u;
        private const uint TetherExpansion2 = 392u;
        private const int MaxEntries = 8;

        private struct Entry
        {
            public bool Active;
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float Radius;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];

        public TEnuo1361VoidExpansionComponent(EncounterModule module) : base(module) { }

        public override void Reset() => Array.Clear(_entries, 0, _entries.Length);

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidVoidActivity);
            sink.RegisterOwnedActionId(AidVoidActivityHit);
            sink.RegisterOwnedActionId(AidVoidExpansion1);
            sink.RegisterOwnedActionId(AidVoidExpansion2);
            sink.RegisterOwnedActionId(AidVoidExpansionBig);
            sink.RegisterOwnedActionId(AidVoidExpansionSmall);
            sink.RegisterOwnedTetherId(TetherExpansion1);
            sink.RegisterOwnedTetherId(TetherExpansion2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var radius = cast.ActionId switch
            {
                AidVoidExpansionBig => 40f,
                AidVoidExpansionSmall => 12f,
                _ => 0f
            };
            if (radius <= 0f)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.7f;
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                {
                    _entries[i].OriginXZ = origin;
                    _entries[i].EndSec = endSec;
                    return;
                }
            }

            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                {
                    _entries[i] = new Entry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        ActionId = cast.ActionId,
                        OriginXZ = origin,
                        Radius = radius,
                        EndSec = endSec
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidVoidExpansionBig && cast.ActionId != AidVoidExpansionSmall)
                return;
            ClearByCasterAndAction(caster.EntityId, cast.ActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidVoidExpansionBig && cast.ActionId != AidVoidExpansionSmall)
                return;
            ClearByCasterAndAction(caster.EntityId, cast.ActionId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && world.NowSec > _entries[i].EndSec + 0.5f)
                    _entries[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    continue;
                ref readonly var e = ref _entries[i];
                var endSec = MathF.Max(world.NowSec + 0.1f, e.EndSec);
                sink.SubmitHazard(HazardSpec.Circle(
                    e.OriginXZ,
                    e.Radius,
                    MathF.Max(world.NowSec, endSec - 0.35f),
                    endSec,
                    id: e.ActionId + (uint)i,
                    dangerWeight: 2.5f,
                    actionId: e.ActionId));
            }
        }

        private void ClearByCasterAndAction(ulong casterId, uint actionId)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == casterId && _entries[i].ActionId == actionId)
                    _entries[i].Active = false;
            }
        }
    }

    private sealed class TEnuo1361ChaosTorrentComponent : EncounterComponent
    {
        private const float ConeRange = 40f;
        private const float ConeHalfAngleRad = 22.5f * (MathF.PI / 180f);
        private const int MaxCones = 16;

        private struct ConeEntry
        {
            public bool Active;
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly ConeEntry[] _cones = new ConeEntry[MaxCones];

        public TEnuo1361ChaosTorrentComponent(EncounterModule module) : base(module) { }

        public override void Reset() => Array.Clear(_cones, 0, _cones.Length);

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChaosTorrentVisual1);
            sink.RegisterOwnedActionId(AidChaosTorrentVisual2);
            sink.RegisterOwnedActionId(AidChaosTorrentVisual3);
            sink.RegisterOwnedActionId(AidChaosTorrentCone);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChaosTorrentCone)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.7f;
            for (var i = 0; i < MaxCones; i++)
            {
                if (_cones[i].Active && _cones[i].CasterId == caster.EntityId)
                {
                    _cones[i].OriginXZ = origin;
                    _cones[i].FacingRad = cast.RotationRad;
                    _cones[i].EndSec = endSec;
                    return;
                }
            }

            for (var i = 0; i < MaxCones; i++)
            {
                if (!_cones[i].Active)
                {
                    _cones[i] = new ConeEntry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        EndSec = endSec
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChaosTorrentCone)
                return;
            ClearByCaster(caster.EntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChaosTorrentCone)
                return;
            ClearByCaster(caster.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxCones; i++)
            {
                if (_cones[i].Active && world.NowSec > _cones[i].EndSec + 0.5f)
                    _cones[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            // Wave-gate staggered 45-degree rotating cones so all 10 never lock out 360 degrees at once.
            var earliestEnd = float.MaxValue;
            for (var i = 0; i < MaxCones; i++)
            {
                if (_cones[i].Active && _cones[i].EndSec < earliestEnd)
                    earliestEnd = _cones[i].EndSec;
            }
            if (earliestEnd >= float.MaxValue)
                return;

            for (var i = 0; i < MaxCones; i++)
            {
                if (!_cones[i].Active)
                    continue;
                ref readonly var c = ref _cones[i];
                if (c.EndSec > earliestEnd + 2.2f)
                    continue;
                var isCurrent = c.EndSec <= earliestEnd + 1.0f;
                var spec = HazardSpec.Cone(
                    c.OriginXZ,
                    c.FacingRad,
                    ConeRange,
                    ConeHalfAngleRad,
                    MathF.Max(world.NowSec, c.EndSec - (isCurrent ? 1.2f : 1.0f)),
                    MathF.Max(world.NowSec + 0.1f, c.EndSec),
                    id: AidChaosTorrentCone + (uint)i,
                    dangerWeight: isCurrent ? 4.0f : 2.5f,
                    actionId: AidChaosTorrentCone);
                if (isCurrent)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private void ClearByCaster(ulong casterId)
        {
            for (var i = 0; i < MaxCones; i++)
            {
                if (_cones[i].Active && _cones[i].CasterId == casterId)
                    _cones[i].Active = false;
            }
        }
    }

    private sealed class TEnuo1361VoidVortexComponent : EncounterComponent
    {
        private const int MaxArcs = 12;
        private const int MaxLandings = 12;

        private struct ArcEntry
        {
            public bool Active;
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float HalfAngleRad;
            public float EndSec;
        }

        private struct LandingEntry
        {
            public bool Active;
            public ulong CasterId;
            public Vector2 PosXZ;
            public float EndSec;
            public bool IsLiveCast;
        }

        private readonly ArcEntry[] _arcs = new ArcEntry[MaxArcs];
        private readonly LandingEntry[] _landings = new LandingEntry[MaxLandings];

        public TEnuo1361VoidVortexComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_arcs, 0, _arcs.Length);
            Array.Clear(_landings, 0, _landings.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidVoidVortexVisual);
            sink.RegisterOwnedActionId(AidTorrentLand1);
            sink.RegisterOwnedActionId(AidTorrentLand2);
            sink.RegisterOwnedActionId(AidTorrentLand3);
            sink.RegisterOwnedActionId(AidTorrentArc1);
            sink.RegisterOwnedActionId(AidTorrentArc2);
            sink.RegisterOwnedActionId(AidTorrentArc3);
            sink.RegisterOwnedActionId(AidVoidVortexHit);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var halfAngle = cast.ActionId switch
            {
                AidTorrentArc1 => 10f * (MathF.PI / 180f),
                AidTorrentArc2 => 20f * (MathF.PI / 180f),
                AidTorrentArc3 => 30f * (MathF.PI / 180f),
                _ => 0f
            };
            if (halfAngle > 0f)
            {
                // DonutSector arcs (49946-49948) center on cast.LocationXZ (rim curvature origin 18y from arena center)
                // so the r=17..19 arc sweeps across the arena interior through (100,100) along cast.RotationRad.
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.7f;
                for (var i = 0; i < MaxArcs; i++)
                {
                    if (!_arcs[i].Active)
                    {
                        _arcs[i] = new ArcEntry
                        {
                            Active = true,
                            CasterId = caster.EntityId,
                            ActionId = cast.ActionId,
                            OriginXZ = origin,
                            FacingRad = cast.RotationRad,
                            HalfAngleRad = halfAngle,
                            EndSec = endSec
                        };
                        return;
                    }
                }
                return;
            }

            if (cast.ActionId == AidTorrentLand1 || cast.ActionId == AidTorrentLand2 || cast.ActionId == AidTorrentLand3)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.2f;
                var predictedEnd = castEnd + 2.6f;
                for (var i = 0; i < MaxLandings; i++)
                {
                    if (!_landings[i].Active)
                    {
                        _landings[i] = new LandingEntry
                        {
                            Active = true,
                            CasterId = caster.EntityId,
                            PosXZ = pos,
                            EndSec = predictedEnd,
                            IsLiveCast = false
                        };
                        return;
                    }
                }
                return;
            }

            if (cast.ActionId == AidVoidVortexHit)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.2f;
                var matched = -1;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < MaxLandings; i++)
                {
                    if (!_landings[i].Active)
                        continue;
                    if (_landings[i].CasterId == caster.EntityId)
                    {
                        matched = i;
                        break;
                    }
                    var dSq = Vector2.DistanceSquared(_landings[i].PosXZ, pos);
                    if (dSq < bestDistSq && dSq <= 4f)
                    {
                        bestDistSq = dSq;
                        matched = i;
                    }
                }
                if (matched >= 0)
                {
                    _landings[matched].CasterId = caster.EntityId;
                    _landings[matched].PosXZ = pos;
                    _landings[matched].EndSec = endSec;
                    _landings[matched].IsLiveCast = true;
                    return;
                }
                for (var i = 0; i < MaxLandings; i++)
                {
                    if (!_landings[i].Active)
                    {
                        _landings[i] = new LandingEntry
                        {
                            Active = true,
                            CasterId = caster.EntityId,
                            PosXZ = pos,
                            EndSec = endSec,
                            IsLiveCast = true
                        };
                        return;
                    }
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTorrentArc1 || cast.ActionId == AidTorrentArc2 || cast.ActionId == AidTorrentArc3)
            {
                for (var i = 0; i < MaxArcs; i++)
                {
                    if (_arcs[i].Active && _arcs[i].CasterId == caster.EntityId && _arcs[i].ActionId == cast.ActionId)
                        _arcs[i].Active = false;
                }
                return;
            }
            if (cast.ActionId == AidVoidVortexHit)
            {
                for (var i = 0; i < MaxLandings; i++)
                {
                    if (_landings[i].Active && _landings[i].CasterId == caster.EntityId)
                        _landings[i].Active = false;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidVoidVortexHit)
                return;
            for (var i = 0; i < MaxLandings; i++)
            {
                if (_landings[i].Active && _landings[i].CasterId == caster.EntityId)
                    _landings[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxArcs; i++)
            {
                if (_arcs[i].Active && world.NowSec > _arcs[i].EndSec + 0.5f)
                    _arcs[i].Active = false;
            }
            for (var i = 0; i < MaxLandings; i++)
            {
                if (_landings[i].Active && world.NowSec > _landings[i].EndSec + 0.5f)
                    _landings[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxArcs; i++)
            {
                if (!_arcs[i].Active)
                    continue;
                ref readonly var a = ref _arcs[i];
                var endSec = MathF.Max(world.NowSec + 0.1f, a.EndSec);
                sink.SubmitHazard(new HazardSpec
                {
                    Id = a.ActionId + (uint)i,
                    ActionId = a.ActionId,
                    Shape = HazardShape.DonutSector,
                    Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = a.OriginXZ,
                    FacingRad = a.FacingRad,
                    Param1 = 19f,
                    Param2 = 17f,
                    Param3 = a.HalfAngleRad,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = MathF.Max(world.NowSec, endSec - 0.35f),
                    EndSec = endSec,
                    DangerWeight = 2.0f
                });
            }

            for (var i = 0; i < MaxLandings; i++)
            {
                if (!_landings[i].Active)
                    continue;
                ref readonly var l = ref _landings[i];
                var endSec = MathF.Max(world.NowSec + 0.1f, l.EndSec);
                var promoteNow = l.IsLiveCast || world.NowSec >= l.EndSec - 1.6f;
                var spec = HazardSpec.Circle(
                    l.PosXZ,
                    7f,
                    MathF.Max(world.NowSec, endSec - 0.35f),
                    endSec,
                    id: AidVoidVortexHit + (uint)i,
                    dangerWeight: promoteNow ? 2.5f : 1.5f,
                    actionId: AidVoidVortexHit);
                if (promoteNow)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }
    }

    private sealed class TEnuo1361DimensionZeroComponent : EncounterComponent
    {
        private const uint IconDimensionZeroTarget = 719u;

        private bool _active;
        private ulong _targetId;
        private int _hits;
        private float _startSec;
        private float _endSec;

        public TEnuo1361DimensionZeroComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _hits = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDimensionZeroVisual);
            sink.RegisterOwnedActionId(AidDimensionZeroHits);
            sink.RegisterOwnedHeadmarkerId(IconDimensionZeroTarget);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconDimensionZeroTarget)
                return;
            _active = true;
            _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _hits = 0;
            _startSec = nowSec;
            _endSec = nowSec + 10.0f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDimensionZeroHits || !_active)
                return;
            _hits++;
            if (_hits >= 3)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || !world.TryFindActor(_targetId, out var tgt))
                return;

            var bossPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenterXZ;
            var dir = MechanicsMath.NormalizeOrDefault(tgt.PosXZ - bossPos, new Vector2(0f, 1f));
            if (_targetId != world.Player.EntityId && !tgt.IsDead)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.LineStack,
                    OriginXZ = bossPos,
                    TargetXZ = tgt.PosXZ,
                    TargetEntityId = _targetId,
                    RadiusYalms = 4f,
                    LengthYalms = 60f,
                    MinAlongYalms = 1.5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _endSec
                });
            }
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = IconDimensionZeroTarget,
                Kind = RadarMarkerKind.LineLink,
                PosXZ = bossPos,
                SecondaryXZ = bossPos + (dir * 60f),
                Label = "dimension_zero",
                ExpiresAtSec = _endSec
            });
        }
    }

    private sealed class TEnuo1361AddsComponent : EncounterComponent
    {
        private const uint TetherAdd1 = 284u;
        private const uint TetherAdd2 = 425u;
        private const float BigImpactRadius = 42f;

        private bool _bigImpactActive;
        private ulong _bigImpactCasterId;
        private Vector2 _bigImpactOriginXZ;
        private float _bigImpactEndSec;

        public TEnuo1361AddsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _bigImpactActive = false;
            _bigImpactCasterId = 0UL;
            Module.ClearArenaModifier(ModIdAddPhaseArena);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidVoidDomain);
            sink.RegisterOwnedActionId(AidVoidBigImpactVisual);
            sink.RegisterOwnedActionId(AidVoidBigImpact);
            sink.RegisterOwnedActionId(AidVoidImpactVisual);
            sink.RegisterOwnedActionId(AidVoidBigImpactPulse);
            sink.RegisterOwnedActionId(AidLightlessWorld);
            sink.RegisterOwnedActionId(AidLightlessWorldHit1);
            sink.RegisterOwnedActionId(AidLightlessWorldHit2);
            sink.RegisterOwnedTetherId(TetherAdd1);
            sink.RegisterOwnedTetherId(TetherAdd2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidVoidBigImpactVisual || cast.ActionId == AidVoidBigImpact)
            {
                Module.SetArenaModifier(ModIdAddPhaseArena, ModPrioAddPhaseArena, ArenaModifierOp.ReplaceOuter, AddPhaseArena);
                if (cast.ActionId == AidVoidBigImpact)
                {
                    _bigImpactActive = true;
                    _bigImpactCasterId = caster.EntityId;
                    _bigImpactOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _bigImpactEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.7f;
                }
                return;
            }

            if (cast.ActionId == AidLightlessWorld || cast.ActionId == AidVoidExpansion2 || cast.ActionId == AidAlmagest)
            {
                _bigImpactActive = false;
                Module.ClearArenaModifier(ModIdAddPhaseArena);
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidVoidBigImpact && caster.EntityId == _bigImpactCasterId)
                _bigImpactActive = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidVoidBigImpact && caster.EntityId == _bigImpactCasterId)
                _bigImpactActive = false;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != MapEffectAddPhaseIndex)
                return;

            if (mapEffect.State == MapEffectAddPhaseEnter)
                Module.SetArenaModifier(ModIdAddPhaseArena, ModPrioAddPhaseArena, ArenaModifierOp.ReplaceOuter, AddPhaseArena);
            else if (mapEffect.State == MapEffectAddPhaseExit)
                Module.ClearArenaModifier(ModIdAddPhaseArena);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_bigImpactActive && world.NowSec > _bigImpactEndSec + 0.5f)
                _bigImpactActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_bigImpactActive)
                return;
            var endSec = MathF.Max(world.NowSec + 0.1f, _bigImpactEndSec);
            sink.SubmitHazard(HazardSpec.Circle(
                _bigImpactOriginXZ,
                BigImpactRadius,
                MathF.Max(world.NowSec, endSec - 0.35f),
                endSec,
                id: AidVoidBigImpact,
                dangerWeight: 2.5f,
                actionId: AidVoidBigImpact));
        }
    }
}
