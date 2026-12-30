using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D08stigma;

/// <summary>
/// Encounter script for duty 'd08stigma' (The Stigma Dreamscape, Territory 986, CFC 784).
/// Verified against CN Lumina (T986), planmap.lgb LVD_maprange_02, and 3 live FFLogs v2
/// difficulty=10 clears (kTwrDbMd7AYfcC8R#51, h24z7W3Q1RA86kHg#51, A4Xk76PdYyn3NjQZ#51).
/// </summary>
public sealed class D08stigmaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d08stigma";
    public const uint MapTerritoryId = 986u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D08stigmaEncounterScript()
    {
        RegisterBoss(new D081ProtoOmegaModule(), [0x3417u]);
        RegisterBoss(new D082ArchLambdaModule(), [0x3416u]);
        RegisterBoss(new D083Stigma4Module(), [0x3428u]);
    }

    private sealed class D081ProtoOmegaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D081ProtoOmegaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-144f, -136f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_02 8946542 (-144,-136) hw=25 hl=25 and FFLogs envelopes.
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-144f, -136f), 20f, 20f));
            b.Oid(0x3417u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified durations and SourceActor origins (all CT=13 ER=60 Omen=107, ta=false).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25376u, HazardShape.Cone, 60f, 1.571f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25377u, HazardShape.Cone, 60f, 1.571f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25379u, HazardShape.Cone, 60f, 1.571f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.5f));

            // FFLogs verified: icon 218u fires at 0.0s delta with 25387u (5.0s tankbuster).
            ActivatePersistentComponent(new BaitAwayComponent(
                this, HazardShape.Circle, 5f, 0f,
                actionId: 25387u, iconId: 218u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.1f, clearActionId: 25385u));
            // Live log verified (T986): Burn (25385u, HM 139u) spawns persistent 6y flame EventObj 2002331u (Burns 2194u).
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002331u, dropActionId: 0u));
            // FFLogs verified: icon 663u fires at 0.0s delta with 25386u (5.0s stack + knockback).
            ActivatePersistentComponent(new KnockbackComponent(this, 25386u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new StackWithCastComponent(
                this, 25386u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f,
                suppressHeadmarkerId: 663u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new GuidedMissileComponent(this));
        }
    }

    /// <summary>
    /// Tracks Mark II Guided Missiles (13336u, tether 17u, detonation 25383u):
    /// emits forward-projected chase capsules for all active missiles, drives continuous StayOutside kiting
    /// for the tethered local player, and clears immediately on TetherBroken (including TetherId=0) or 25383u.
    /// </summary>
    private sealed class GuidedMissileComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint OidMissile = 13336u;
        private const uint TetherMissile = 17u;
        private const uint AidDetonate = 25383u;
        private const float CoreHazardRadiusYalms = 4.5f;
        private const float OtherLeadRadiusYalms = 4.2f;
        private const float OtherLeadLengthYalms = 3.5f;
        private const float SelfKiteDistanceYalms = 10.5f;
        private const float MissileLifetimeSec = 20.0f;
        private const int MaxMissiles = 8;

        private struct MissileEntry
        {
            public ulong MissileId;
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
            public bool Detonated;
        }

        private readonly MissileEntry[] _missiles = new MissileEntry[MaxMissiles];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_missiles, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherMissile);
            sink.RegisterOwnedActionId(AidDetonate);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidMissile)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_missiles[i].MissileId == actor.EntityId)
                    return;
            }
            if (_count < MaxMissiles)
            {
                _missiles[_count++] = new MissileEntry
                {
                    MissileId = actor.EntityId,
                    TargetId = 0UL,
                    StartSec = nowSec,
                    EndSec = nowSec + MissileLifetimeSec,
                    Detonated = false
                };
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherMissile)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_missiles[i].MissileId == source.EntityId)
                {
                    _missiles[i].TargetId = tether.TargetEntityId;
                    _missiles[i].StartSec = nowSec;
                    _missiles[i].EndSec = nowSec + MissileLifetimeSec;
                    _missiles[i].Detonated = false;
                    return;
                }
            }
            if (_count < MaxMissiles)
            {
                _missiles[_count++] = new MissileEntry
                {
                    MissileId = source.EntityId,
                    TargetId = tether.TargetEntityId,
                    StartSec = nowSec,
                    EndSec = nowSec + MissileLifetimeSec,
                    Detonated = false
                };
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherMissile)
                return;
            MarkDetonated(source.EntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDetonate)
                return;
            MarkDetonated(caster.EntityId);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByMissileId(actor.EntityId);

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByMissileId(actor.EntityId);

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                ref readonly var m = ref _missiles[i];
                if (world.NowSec > m.EndSec || !world.TryFindActor(m.MissileId, out var actor) || actor.IsDead)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var m = ref _missiles[i];
                if (m.Detonated || !world.TryFindActor(m.MissileId, out var missile) || missile.IsDead)
                    continue;

                var dir = MechanicsMath.DirectionFromFacing(missile.FacingRad);
                if (m.TargetId != 0UL && world.TryFindActor(m.TargetId, out var tgt) && !tgt.IsDead)
                {
                    var delta = tgt.PosXZ - missile.PosXZ;
                    if (delta.LengthSquared() > 0.01f)
                        dir = Vector2.Normalize(delta);

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = (uint)(8700 + i),
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = missile.PosXZ,
                        SecondaryXZ = tgt.PosXZ,
                        Label = "MISSILE"
                    });
                }

                var isSelf = m.TargetId == selfId;
                var endSec = MathF.Max(world.NowSec + 0.25f, m.EndSec);
                var coreSpec = HazardSpec.Circle(
                    missile.PosXZ,
                    CoreHazardRadiusYalms,
                    world.NowSec,
                    endSec,
                    ownerEntityId: m.MissileId,
                    id: AidDetonate ^ unchecked((uint)m.MissileId),
                    dangerWeight: 5.0f,
                    actionId: AidDetonate);
                sink.SubmitHazard(in coreSpec);

                if (!isSelf)
                {
                    var leadSpec = new HazardSpec
                    {
                        Id = (AidDetonate ^ unchecked((uint)m.MissileId)) ^ 0x55A5u,
                        ActionId = AidDetonate,
                        Shape = HazardShape.Capsule,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = missile.PosXZ,
                        SecondaryXZ = missile.PosXZ + (dir * OtherLeadLengthYalms),
                        Param1 = OtherLeadRadiusYalms,
                        OwnerEntityId = m.MissileId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = world.NowSec + 0.45f,
                        EndSec = endSec,
                        DangerWeight = 4.0f
                    };
                    sink.SubmitHazard(in leadSpec);
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StayOutside,
                        TargetXZ = missile.PosXZ,
                        RadiusYalms = SelfKiteDistanceYalms,
                        TargetEntityId = m.MissileId,
                        TargetPartyMask = selfMask,
                        Weight = 8.0f,
                        StartSec = world.NowSec,
                        EndSec = MathF.Min(endSec, world.NowSec + 1.5f),
                        IsMandatory = true
                    });
                }
            }
        }

        private void MarkDetonated(ulong missileId)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_missiles[i].MissileId == missileId)
                {
                    _missiles[i].Detonated = true;
                    return;
                }
            }
        }

        private void RemoveByMissileId(ulong missileId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_missiles[i].MissileId == missileId)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_missiles, index + 1, _missiles, index, remaining);
            _missiles[--_count] = default;
        }
    }

    private sealed class D082ArchLambdaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D082ArchLambdaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_02 8946543 (0,0) hw=20 hl=20 and FFLogs (0,-19.5)..(12.7,18).
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
            b.Oid(0x3416u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified durations and SourceActor origins.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25521u, HazardShape.Rect, 41f, 4f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.5f));
            ActivatePersistentComponent(new AssaultCannonRushComponent(this));
            // FFLogs verified: icon 218u fires at 0.0s delta with 25525u tankbuster.
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25525u, HeadmarkerId = 218u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25524u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
            ActivatePersistentComponent(new SniperWaveComponent(this));
        }
    }

    /// <summary>
    /// Tracks Arch-Lambda's Auto-mobile Assault Cannon (25515u): queues the 4 charge telegraphs (25518u)
    /// until their delayed instant dashes resolve (3x 25516u + 1x 25517u), predicts the follow-up 180-deg
    /// Wave Cannon (25519u) from the 4th dash endpoint facing arena center, and resyncs on real 25519u cast.
    /// </summary>
    private sealed class AssaultCannonRushComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint AidAssaultCast = 25515u;
        private const uint AidRushTelegraph = 25518u;
        private const uint AidRushStep = 25516u;
        private const uint AidRushFinal = 25517u;
        private const uint AidWaveCannon = 25519u;
        private const float ChargeHalfWidthYalms = 4.0f;
        private const float ConeRadiusYalms = 40.0f;
        private const float ConeHalfAngleRad = 1.571f;
        private const float ConeDefaultDurationSec = 2.5f;
        private const float FirstDashDelayFromTelegraphSec = 4.05f;
        private const float DashStepIntervalSec = 1.10f;
        private const float ConeResolveAfterFinalDashSec = 4.15f;
        private const float EventCastDedupWindowSec = 0.25f;
        private const int MaxDashes = 8;

        private struct DashEntry
        {
            public Vector2 OriginXZ;
            public Vector2 EndXZ;
            public float FacingRad;
            public float LengthYalms;
            public float HitSec;
            public uint ActionId;
            public uint HazardId;
        }

        private readonly DashEntry[] _dashes = new DashEntry[MaxDashes];
        private int _dashCount;
        private uint _nextSeq = 1u;
        private float _lastStepClearSec = float.NegativeInfinity;

        private bool _hasPredictedCone;
        private Vector2 _predictedConeOrigin;
        private float _predictedConeFacing;
        private float _predictedConeEndSec;

        private bool _hasRealCone;
        private ulong _realConeCasterId;
        private Vector2 _realConeOrigin;
        private float _realConeFacing;
        private float _realConeEndSec;

        public override void Reset()
        {
            Array.Clear(_dashes, 0, _dashCount);
            _dashCount = 0;
            _nextSeq = 1u;
            _lastStepClearSec = float.NegativeInfinity;
            _hasPredictedCone = false;
            _hasRealCone = false;
            _realConeCasterId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAssaultCast);
            sink.RegisterOwnedActionId(AidRushTelegraph);
            sink.RegisterOwnedActionId(AidRushStep);
            sink.RegisterOwnedActionId(AidRushFinal);
            sink.RegisterOwnedActionId(AidWaveCannon);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAssaultCast)
            {
                Array.Clear(_dashes, 0, _dashCount);
                _dashCount = 0;
                _hasPredictedCone = false;
                return;
            }

            if (cast.ActionId == AidRushTelegraph)
            {
                if (_dashCount >= MaxDashes)
                    return;

                var startPos = caster.PosXZ;
                var endPos = cast.HasLocation ? cast.LocationXZ : startPos;
                var delta = endPos - startPos;
                var dist = delta.Length();
                var facing = dist > 0.1f ? MechanicsMath.FacingFromDirection(delta) : cast.RotationRad;
                var length = dist > 0.1f ? dist : 20f;

                var hitSec = _dashCount == 0
                    ? nowSec + FirstDashDelayFromTelegraphSec
                    : MathF.Max(nowSec + FirstDashDelayFromTelegraphSec, _dashes[_dashCount - 1].HitSec + DashStepIntervalSec);

                var actionId = _dashCount >= 3 ? AidRushFinal : AidRushStep;
                var hazardId = actionId ^ (_nextSeq++ * 2654435761u);
                _dashes[_dashCount++] = new DashEntry
                {
                    OriginXZ = startPos,
                    EndXZ = endPos,
                    FacingRad = facing,
                    LengthYalms = length,
                    HitSec = hitSec,
                    ActionId = actionId,
                    HazardId = hazardId
                };

                if (_dashCount >= 4 && !_hasRealCone)
                {
                    _hasPredictedCone = true;
                    _predictedConeOrigin = endPos;
                    _predictedConeFacing = MechanicsMath.FacingBetween(endPos, Vector2.Zero);
                    _predictedConeEndSec = hitSec + ConeResolveAfterFinalDashSec;
                }
                return;
            }

            if (cast.ActionId == AidWaveCannon)
            {
                _hasRealCone = true;
                _hasPredictedCone = false;
                _realConeCasterId = caster.EntityId;
                _realConeOrigin = caster.PosXZ;
                _realConeFacing = cast.RotationRad;
                _realConeEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + ConeDefaultDurationSec;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWaveCannon)
            {
                _hasRealCone = false;
                _hasPredictedCone = false;
                _realConeCasterId = 0UL;
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWaveCannon)
            {
                _hasRealCone = false;
                _hasPredictedCone = false;
                _realConeCasterId = 0UL;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRushStep && _dashCount > 0)
            {
                if (nowSec - _lastStepClearSec < EventCastDedupWindowSec)
                    return;
                _lastStepClearSec = nowSec;
                RemoveDashAt(0);
                for (var i = 0; i < _dashCount; i++)
                    _dashes[i].HitSec = nowSec + ((i + 1) * DashStepIntervalSec);
                if (_hasPredictedCone && !_hasRealCone && _dashCount > 0)
                    _predictedConeEndSec = _dashes[_dashCount - 1].HitSec + ConeResolveAfterFinalDashSec;
                return;
            }

            if (cast.ActionId == AidRushFinal)
            {
                Array.Clear(_dashes, 0, _dashCount);
                _dashCount = 0;
                if (!_hasRealCone && (_hasPredictedCone || cast.HasLocation))
                {
                    if (cast.HasLocation)
                        _predictedConeOrigin = cast.LocationXZ;
                    _predictedConeFacing = MechanicsMath.FacingBetween(_predictedConeOrigin, Vector2.Zero);
                    _predictedConeEndSec = nowSec + ConeResolveAfterFinalDashSec;
                    _hasPredictedCone = true;
                }
                return;
            }

            if (cast.ActionId == AidWaveCannon)
            {
                _hasRealCone = false;
                _hasPredictedCone = false;
                _realConeCasterId = 0UL;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _dashCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _dashes[i].HitSec + 4.0f)
                    RemoveDashAt(i);
            }

            if (_hasPredictedCone && world.NowSec > _predictedConeEndSec + 2.0f)
                _hasPredictedCone = false;

            if (_hasRealCone)
            {
                EncounterActor caster = default;
                var hasCaster = _realConeCasterId != 0UL && world.TryFindActor(_realConeCasterId, out caster);
                var stillCasting = hasCaster && caster.IsCasting && caster.CastActionId == AidWaveCannon;
                if (stillCasting)
                {
                    if (caster.CastRemainingSec > 0.05f)
                    {
                        var liveEnd = world.NowSec + caster.CastRemainingSec;
                        if (liveEnd > _realConeEndSec)
                            _realConeEndSec = liveEnd;
                    }
                    else if (world.NowSec >= _realConeEndSec)
                    {
                        _realConeEndSec = world.NowSec + 0.25f;
                    }
                }
                else if ((hasCaster && caster.IsDead) || world.NowSec > _realConeEndSec + 0.15f)
                {
                    _hasRealCone = false;
                    _realConeCasterId = 0UL;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _dashCount; i++)
            {
                ref readonly var d = ref _dashes[i];
                var endSec = MathF.Max(world.NowSec + 0.1f, d.HitSec);
                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                var spec = HazardSpec.Rect(
                    d.OriginXZ,
                    d.FacingRad,
                    d.LengthYalms,
                    ChargeHalfWidthYalms,
                    startSec,
                    endSec,
                    id: d.HazardId,
                    dangerWeight: 2.0f,
                    actionId: d.ActionId);
                sink.SubmitHazard(in spec);
                if (i is > 0 and <= 2)
                    sink.SubmitFutureHazard(in spec);
            }

            if (_hasRealCone || _hasPredictedCone)
            {
                var origin = _hasRealCone ? _realConeOrigin : _predictedConeOrigin;
                var facing = _hasRealCone ? _realConeFacing : _predictedConeFacing;
                var endSec = MathF.Max(world.NowSec + 0.1f, _hasRealCone ? _realConeEndSec : _predictedConeEndSec);
                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                var coneSpec = HazardSpec.Cone(
                    origin,
                    facing,
                    ConeRadiusYalms,
                    ConeHalfAngleRad,
                    startSec,
                    endSec,
                    ownerEntityId: _hasRealCone ? _realConeCasterId : 0UL,
                    id: AidWaveCannon,
                    dangerWeight: 2.0f,
                    actionId: AidWaveCannon);
                sink.SubmitHazard(in coneSpec);
                if (!_hasRealCone && _dashCount > 0)
                    sink.SubmitFutureHazard(in coneSpec);

                // Guide player early into the safe crescent behind the 4th dash endpoint before the 2.2s 180-deg cone starts.
                if (_hasPredictedCone && !_hasRealCone && origin.LengthSquared() > 36f)
                {
                    var outDir = Vector2.Normalize(origin);
                    var safeCrescentSpot = origin + (outDir * 2.8f);
                    var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = safeCrescentSpot,
                        RadiusYalms = 2.5f,
                        DeadbandYalms = 2.5f,
                        TargetPartyMask = selfMask,
                        Weight = 6.0f,
                        StartSec = world.NowSec,
                        EndSec = endSec,
                        IsMandatory = true
                    });
                }
            }
        }

        private void RemoveDashAt(int index)
        {
            var remaining = _dashCount - index - 1;
            if (remaining > 0)
                Array.Copy(_dashes, index + 1, _dashes, index, remaining);
            _dashes[--_dashCount] = default;
        }
    }

    /// <summary>
    /// Handles Arch-Lambda's Auto-mobile Sniper Cannon (headmarkers 79..82u on 4 helpers + 4 players,
    /// cast 25520u, center line 25521u, and instant 40x6y sniper beams 25522u):
    /// emits AllyOwnedDynamic beam hazards for teammates' sniper lanes and guides the local player to
    /// stand perpendicular to their matching numbered helper outside the 4y-half-width 25521u center line.
    /// </summary>
    private sealed class SniperWaveComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint IconFirst = 79u;
        private const uint IconLast = 82u;
        private const uint AidSniperCast = 25520u;
        private const uint AidAssaultLine = 25521u;
        private const uint AidSniperShot = 25522u;
        private const float LaserLengthYalms = 40.0f;
        private const float LaserHalfWidthYalms = 3.0f;
        private const float LaserCheckHalfWidthYalms = 3.5f;
        private const float BaitPerpOffsetYalms = 6.5f;
        private const float DefaultResolveDelaySec = 7.45f;
        private const float PostCastResolveOffsetSec = 0.55f;

        private readonly ulong[] _helperIds = new ulong[4];
        private readonly Vector2[] _helperPos = new Vector2[4];
        private readonly bool[] _hasHelper = new bool[4];
        private readonly ulong[] _playerIds = new ulong[4];
        private int _firedMask;
        private float _resolveSec;
        private bool _active;
        private bool _hasLineDir;
        private Vector2 _lineDir;
        private int _lastChosenSide;

        public override void Reset()
        {
            Array.Clear(_helperIds, 0, 4);
            Array.Clear(_helperPos, 0, 4);
            Array.Clear(_hasHelper, 0, 4);
            Array.Clear(_playerIds, 0, 4);
            _firedMask = 0;
            _resolveSec = 0f;
            _active = false;
            _hasLineDir = false;
            _lineDir = Vector2.Zero;
            _lastChosenSide = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(79u);
            sink.RegisterOwnedHeadmarkerId(80u);
            sink.RegisterOwnedHeadmarkerId(81u);
            sink.RegisterOwnedHeadmarkerId(82u);
            sink.RegisterOwnedActionId(AidSniperCast);
            sink.RegisterOwnedActionId(AidSniperShot);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is < IconFirst or > IconLast)
                return;

            if (!_active || nowSec > _resolveSec + 0.5f)
            {
                Reset();
                _active = true;
                _resolveSec = nowSec + DefaultResolveDelaySec;
            }

            var order = (int)(iconId - IconFirst);
            var tid = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            var isParty = (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                || actor.IsPlayer
                || actor.IsLocalPlayer
                || actor.IsNpcBuddy
                || actor.PartySlot >= 0;

            if (isParty)
            {
                _playerIds[order] = tid;
            }
            else
            {
                _helperIds[order] = tid;
                _helperPos[order] = actor.PosXZ;
                _hasHelper[order] = true;
            }
            _firedMask &= ~(1 << order);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSniperCast)
            {
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.7f;
                _resolveSec = castEnd + PostCastResolveOffsetSec;
                _active = true;
            }
            else if (cast.ActionId == AidAssaultLine)
            {
                _lineDir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                _hasLineDir = true;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSniperShot || !_active)
                return;

            var matched = -1;
            for (var i = 0; i < 4; i++)
            {
                if (_helperIds[i] == caster.EntityId)
                {
                    matched = i;
                    break;
                }
            }
            if (matched < 0)
            {
                var bestDistSq = 2.25f;
                for (var i = 0; i < 4; i++)
                {
                    if (!_hasHelper[i] || (_firedMask & (1 << i)) != 0)
                        continue;
                    var dSq = Vector2.DistanceSquared(_helperPos[i], caster.PosXZ);
                    if (dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        matched = i;
                    }
                }
            }

            if (matched >= 0)
                _firedMask |= 1 << matched;

            var anyRemaining = false;
            for (var i = 0; i < 4; i++)
            {
                if ((_hasHelper[i] || _playerIds[i] != 0UL) && (_firedMask & (1 << i)) == 0)
                {
                    anyRemaining = true;
                    break;
                }
            }
            if (!anyRemaining)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;
            if (world.NowSec > _resolveSec + 1.5f)
            {
                Reset();
                return;
            }
            for (var i = 0; i < 4; i++)
            {
                if (_helperIds[i] != 0UL && world.TryFindActor(_helperIds[i], out var helper))
                {
                    _helperPos[i] = helper.PosXZ;
                    _hasHelper[i] = true;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var lineDir = ResolveLineDirection();
            var perp = new Vector2(lineDir.Y, -lineDir.X);
            var selfId = world.Player.EntityId;
            var selfOrder = -1;

            for (var i = 0; i < 4; i++)
            {
                if ((_firedMask & (1 << i)) != 0 || !_hasHelper[i] || _playerIds[i] == 0UL)
                    continue;
                if (_playerIds[i] == selfId)
                {
                    selfOrder = i;
                    continue;
                }
                if (!world.TryFindActor(_playerIds[i], out var ally) || ally.IsDead)
                    continue;

                var delta = ally.PosXZ - _helperPos[i];
                var facing = delta.LengthSquared() > 1e-4f
                    ? MechanicsMath.FacingFromDirection(delta)
                    : MechanicsMath.FacingFromDirection(perp);
                var endSec = MathF.Max(world.NowSec + 0.1f, _resolveSec + (i * 0.08f));
                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                var spec = HazardSpec.Rect(
                    _helperPos[i],
                    facing,
                    LaserLengthYalms,
                    LaserHalfWidthYalms,
                    startSec,
                    endSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: ally.EntityId,
                    id: AidSniperShot ^ (uint)(i + 1),
                    dangerWeight: 3.0f,
                    actionId: AidSniperShot);
                sink.SubmitHazard(in spec);
            }

            if (selfOrder < 0 || !_hasHelper[selfOrder] || (_firedMask & (1 << selfOrder)) != 0)
                return;

            var helperPos = _helperPos[selfOrder];
            var candPos = helperPos + (perp * BaitPerpOffsetYalms);
            var candNeg = helperPos - (perp * BaitPerpOffsetYalms);
            var scorePos = ScoreBaitCandidate(in world, selfOrder, helperPos, candPos, side: +1);
            var scoreNeg = ScoreBaitCandidate(in world, selfOrder, helperPos, candNeg, side: -1);

            var chosenSide = scorePos <= scoreNeg ? +1 : -1;
            var chosenSpot = chosenSide > 0 ? candPos : candNeg;
            var chosenScore = chosenSide > 0 ? scorePos : scoreNeg;
            _lastChosenSide = chosenSide;

            // Only submit mandatory bait anchor if at least one perpendicular side is free of ally lasers.
            if (chosenScore < 1000f)
            {
                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = chosenSpot,
                    RadiusYalms = 1.8f,
                    DeadbandYalms = 1.5f,
                    TargetPartyMask = selfMask,
                    Weight = 8.0f,
                    StartSec = world.NowSec,
                    EndSec = MathF.Max(world.NowSec + 0.2f, _resolveSec + (selfOrder * 0.08f)),
                    IsMandatory = true
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 8750u,
                    Kind = RadarMarkerKind.Waypoint,
                    PosXZ = chosenSpot,
                    RadiusYalms = 1.5f,
                    Label = "BAIT"
                });
            }
        }

        private Vector2 ResolveLineDirection()
        {
            if (_hasLineDir && _lineDir.LengthSquared() > 0.01f)
                return Vector2.Normalize(_lineDir);

            var first = -1;
            var last = -1;
            for (var i = 0; i < 4; i++)
            {
                if (_hasHelper[i])
                {
                    if (first < 0) first = i;
                    last = i;
                }
            }
            if (first >= 0 && last > first)
            {
                var delta = _helperPos[last] - _helperPos[first];
                if (delta.LengthSquared() > 0.25f)
                    return Vector2.Normalize(delta);
            }
            return new Vector2(0f, 1f);
        }

        private float ScoreBaitCandidate(in EncounterWorldView world, int selfOrder, Vector2 selfHelperPos, Vector2 cand, int side)
        {
            var score = Vector2.Distance(world.Player.PosXZ, cand);
            if (_lastChosenSide == side)
                score -= 1.5f;

            var selfDir = cand - selfHelperPos;
            var hasSelfDir = selfDir.LengthSquared() > 1e-4f;
            if (hasSelfDir)
                selfDir = Vector2.Normalize(selfDir);

            for (var j = 0; j < 4; j++)
            {
                if (j == selfOrder || (_firedMask & (1 << j)) != 0 || !_hasHelper[j] || _playerIds[j] == 0UL)
                    continue;
                if (!world.TryFindActor(_playerIds[j], out var ally) || ally.IsDead)
                    continue;

                // Penalty if candidate falls inside ally j's sniper beam.
                var allyDelta = ally.PosXZ - _helperPos[j];
                if (allyDelta.LengthSquared() > 1e-4f)
                {
                    var allyDir = Vector2.Normalize(allyDelta);
                    if (IsInsideRayRect(cand, _helperPos[j], allyDir, LaserLengthYalms, LaserCheckHalfWidthYalms))
                        score += 1000f;
                }

                // Penalty if self's baited beam from selfHelperPos through cand would clip ally j.
                if (hasSelfDir && IsInsideRayRect(ally.PosXZ, selfHelperPos, selfDir, LaserLengthYalms, LaserCheckHalfWidthYalms))
                    score += 200f;
            }
            return score;
        }

        private static bool IsInsideRayRect(Vector2 point, Vector2 origin, Vector2 unitDir, float lengthYalms, float halfWidthYalms)
        {
            var rel = point - origin;
            var along = Vector2.Dot(rel, unitDir);
            if (along < -0.5f || along > lengthYalms)
                return false;
            var lateral = MathF.Abs((rel.X * unitDir.Y) - (rel.Y * unitDir.X));
            return lateral <= halfWidthYalms;
        }
    }

    private sealed class D083Stigma4Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D083Stigma4Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 2.5f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_02 8946546 (0,0) hw=25 hl=25, door (0,20.95), FFLogs boss (0,-13).
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 2.5f), 20f, 20f));
            b.Oid(0x3428u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25654u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25647u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25644u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25648u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified durations and SourceActor origins (fixing 2.0s-6.0s default 4.0s truncations).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25645u, HazardShape.Rect, 20f, 2.5f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25642u, HazardShape.Cone, 60f, 1.571f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25643u, HazardShape.Cone, 60f, 1.571f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 26873u, HazardShape.Circle, 7f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25646u, HazardShape.Cone, 40f, 1.047f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25652u, HazardShape.Circle, 16f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 10.0f));
            // Keep conservative inner radius 7f pending live hit confirmation (Omen 302 gl_sircle_6010ax).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25650u, HazardShape.Donut, 60f, 7f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10.0f));

            ActivatePersistentComponent(new ForcedMarchComponent(
                this, 1958u, backwardStatusId: 1959u, leftStatusId: 1960u, rightStatusId: 1961u, marchDistanceYalms: 12f));
        }
    }
}
