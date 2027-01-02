using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D01holminster;

/// <summary>
/// Generated from BossModReborn CFC 676 for duty 'd01holminster' (Territory 837).
/// </summary>
public sealed class D01holminsterEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d01holminster";
    public const uint MapTerritoryId = 837u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D01holminsterEncounterScript()
    {
        RegisterBoss(new D011ForgivenDissonanceModule(), [0x278Au]);
        RegisterBoss(new D012TesleentheForgivenModule(), [0x278Bu]);
        RegisterBoss(new D013PhiliaModule(), [0x278Cu]);
    }

    private sealed class D011ForgivenDissonanceModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(-15f, 240f),
            19.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(-15f, 259.689f), 20f, 1.062f),
                ArenaCutout.Rect(new Vector2(-15f, 220.127f), 20f, 1.062f),
            ]);

        public D011ForgivenDissonanceModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D01Holminster/D011ForgivenDissonance.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15815u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15819u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15822u, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15816u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15814u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 4.8f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 15812u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15813u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D012TesleentheForgivenModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(78f, -82f),
            19.45f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(78f, -62.081f), 20f, 1.0562f),
                ArenaCutout.Rect(new Vector2(78f, -102.023f), 20f, 1.0562f),
            ]);

        public D012TesleentheForgivenModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D01Holminster/D012TesleentheForgiven.cs
            ActivatePersistentComponent(new FeveredFlagellationComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2010105u, dropActionId: 15828u));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 15827u, 6f, durationSec: 5.1f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15824u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 15823u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class FeveredFlagellationComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct BaitEntry
            {
                public ulong TargetId;
                public float EndSec;
            }

            private readonly BaitEntry[] _baits = new BaitEntry[4];
            private int _count;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(15830u);
                for (var id = 79u; id <= 82u; id++)
                    sink.RegisterOwnedHeadmarkerId(id);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId is >= 79u and <= 82u && _count < _baits.Length)
                {
                    var tid = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                    _baits[_count++] = new BaitEntry { TargetId = tid, EndSec = nowSec + 8.3f + (_count * 0.3f) };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId == 15830u)
                    Array.Copy(_baits, 1, _baits, 0, --_count);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (!world.TryFindActor(_baits[i].TargetId, out var t) || t.IsDead)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0) Array.Copy(_baits, i + 1, _baits, i, rem);
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || !world.HasPrimaryBoss)
                    return;
                var bossPos = world.PrimaryBoss.PosXZ;
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    var endSec = _baits[i].EndSec;
                    if (endSec <= world.NowSec || !world.TryFindActor(_baits[i].TargetId, out var t))
                        continue;
                    var delta = t.PosXZ - bossPos;
                    var len = delta.Length();
                    var facing = len > 1e-3f ? MathF.Atan2(delta.X, delta.Y) : world.PrimaryBoss.FacingRad;
                    var spec = HazardSpec.Rect(
                        bossPos,
                        facing,
                        MathF.Max(1f, len),
                        2f,
                        MathF.Max(world.NowSec, endSec - 0.35f),
                        endSec,
                        certainty: t.EntityId == selfId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: t.EntityId,
                        id: HazardSpec.InstanceId(15830u, t.EntityId),
                        actionId: 15830u);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D013PhiliaModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(134f, -465f);
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            ArenaCenter,
            19.45f,
            0f,
            [ArenaCutout.Rect(new Vector2(134f, -445.277f), 20f, 1.25f)]);

        public D013PhiliaModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D01Holminster/D013Philia.cs
            ActivatePersistentComponent(new FierceBeatingComponent(this));
            ActivatePersistentComponent(new CatONineTailsComponent(this));
            ActivatePersistentComponent(new FettersComponent(this));
            ActivatePersistentComponent(new AethersupComponent(this));
            ActivatePersistentComponent(new PendulumFlareComponent(this));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 15845u, lengthYalms: 50f, halfWidthYalms: 2.5f, durationSec: 5.3f, castActionId: 15844u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 16769u, 6f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15847u, HazardShape.Cone, 24f, 1.833f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15846u, HazardShape.Cone, 24f, 1.833f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 2010106u, dropActionId: 0u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 16778u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 15831u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15832u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15833u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 16778u, ResolveActionId = 15833u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class FettersComponent(EncounterModule module) : EncounterComponent(module)
        {
            private ulong _chainTargetId;
            private bool _casting;
            private bool _chained;

            public override void Reset()
            {
                _chainTargetId = 0UL;
                _casting = false;
                _chained = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(92u);
                sink.RegisterOwnedActionId(17052u);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == 92u)
                {
                    _chainTargetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                    _casting = true;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 17052u)
                    _casting = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                var hasFetters = _chainTargetId != 0UL && world.HasStatus(_chainTargetId, 1849u);
                if (hasFetters)
                    _chained = true;
                else if (!_casting)
                {
                    _chained = false;
                    _chainTargetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != 0x2895u || a.IsDead)
                        continue;

                    if (_chained && world.Player.EntityId != _chainTargetId)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 20,
                            ReasonCode = "destroy_iron_chain"
                        });
                    }
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = a.PosXZ,
                        RadiusYalms = 3.5f,
                        TargetEntityId = a.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1.0f,
                        IsMandatory = false
                    });
                    return;
                }
            }
        }

        private sealed class AethersupComponent(EncounterModule module) : EncounterComponent(module)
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

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(15848u);
                sink.RegisterOwnedActionId(15849u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 15848u)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 15f;
                _numCasts = 0;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 15848u or 15849u && ++_numCasts >= 4)
                {
                    _active = false;
                    _numCasts = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (endSec <= world.NowSec || !_active)
                    return;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId == 0x2895u && !world.Actors[i].IsDead)
                        return;
                }
                var spec = HazardSpec.Cone(_originXZ, _facingRad, 24f, MathF.PI / 3f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: 15848u, dangerWeight: 2.5f, actionId: 15848u);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class PendulumFlareComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly BaitAwayComponent _inner = new(module, HazardShape.Circle, 20f, 0f, actionId: 16790u, iconId: 87u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 5.1f);
            private ulong _targetId;
            private float _endSec;

            public override void Reset()
            {
                _inner.Reset();
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                _inner.OnEventIcon(in actor, iconId, targetEntityId, nowSec);
                if (iconId == 87u)
                {
                    _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                    _endSec = nowSec + 5.1f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                _inner.OnCastFinished(in caster, in cast, nowSec);
                if (cast.ActionId == 16790u)
                    _targetId = 0UL;
            }

            public override void Update(in EncounterWorldView world)
            {
                _inner.Update(in world);
                if (_targetId != 0UL && world.NowSec > _endSec + 0.2f)
                    _targetId = 0UL;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                _inner.Emit(in world, sink);
                if (_targetId == world.Player.EntityId)
                {
                    var spec = HazardSpec.Circle(ArenaCenter, 18.5f, world.NowSec, _endSec, id: 16790u, targetPartyMask: world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8, actionId: 16790u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class CatONineTailsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _nextEndSec;
            private int _remaining;

            public override void Reset()
            {
                _active = false;
                _remaining = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(15834u);
                sink.RegisterOwnedActionId(15841u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 15834u)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = MechanicsMath.NormalizeSignedAngle(cast.RotationRad + MathF.PI);
                _nextEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _remaining = 8;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || cast.ActionId != 15841u)
                    return;
                _remaining--;
                if (_remaining <= 0)
                    _active = false;
                else
                {
                    _facingRad = MechanicsMath.NormalizeSignedAngle(_facingRad - (MathF.PI * 0.25f));
                    _nextEndSec = nowSec + 2f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var angVel = -(MathF.PI * 0.25f) / 2f;
                var spec = HazardSpec.Cone(_originXZ, _facingRad, 25f, MathF.PI / 3f, world.NowSec, _nextEndSec, id: 15841u, isRotating: true, angularVelocityRadPerSec: angVel, motionRefSec: world.NowSec, actionId: 15841u);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class FierceBeatingComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const float ForwardOffsetYalms = 9.7f;
            private const float LateralOffsetYalms = 3.8f;
            private const float WaveIntervalSec = 3.83f;
            private const float FirstWaveIntervalSec = 3.70f;
            private const float SecondArmDelaySec = 0.64f;
            private const float RotationStepRad = -(MathF.PI * 0.25f);

            private struct LineEntry
            {
                public uint WaveId;
                public uint ActionId;
                public Vector2 NextPosXZ;
                public Vector2 DirXZ;
                public float NextHitSec;
                public int Left;
                public bool IsPredicted;
            }

            private readonly LineEntry[] _lines = new LineEntry[24];
            private int _count;
            private uint _seq = 1u;
            private Vector2 _bossOriginXZ;
            private float _nextWaveFacingRad;
            private float _nextWaveSec;
            private int _predictedWavesLeft;
            private bool _queuedWave1;

            public override void Reset()
            {
                Array.Clear(_lines, 0, _count);
                _count = 0;
                _seq = 1u;
                _bossOriginXZ = default;
                _nextWaveFacingRad = 0f;
                _nextWaveSec = 0f;
                _predictedWavesLeft = 0;
                _queuedWave1 = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(15834u);
                sink.RegisterOwnedActionId(15835u);
                sink.RegisterOwnedActionId(15836u);
                sink.RegisterOwnedActionId(15837u);
                sink.RegisterOwnedActionId(15838u);
                sink.RegisterOwnedActionId(15839u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 15834u)
                {
                    _bossOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var wave0End = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                    _nextWaveFacingRad = MechanicsMath.NormalizeSignedAngle(cast.RotationRad + RotationStepRad);
                    _nextWaveSec = wave0End + FirstWaveIntervalSec;
                    _predictedWavesLeft = 7;
                    _queuedWave1 = false;
                    return;
                }

                if (cast.ActionId == 15837u && _count < _lines.Length)
                    AddLine(caster.PosXZ, caster.FacingRad, cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f, actionId: 15837u, isPredicted: false);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 15834u && !_queuedWave1 && _predictedWavesLeft > 0)
                {
                    _queuedWave1 = true;
                    QueuePredictedWave(_nextWaveFacingRad, nowSec + FirstWaveIntervalSec);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 15834u && !_queuedWave1 && _predictedWavesLeft > 0)
                {
                    _queuedWave1 = true;
                    QueuePredictedWave(_nextWaveFacingRad, nowSec + FirstWaveIntervalSec);
                    return;
                }

                if (cast.ActionId == 15835u)
                {
                    _bossOriginXZ = caster.PosXZ;
                    // Ensure current wave's second arm is tracked even on mid-fight join, then predict next rotating wave (+3.83s).
                    EnsureArmPredicted(caster.FacingRad, +LateralOffsetYalms, nowSec + SecondArmDelaySec);
                    var nextFacing = MechanicsMath.NormalizeSignedAngle(caster.FacingRad + RotationStepRad);
                    if (_predictedWavesLeft > 0)
                        QueuePredictedWave(nextFacing, nowSec + WaveIntervalSec);
                    return;
                }

                if (cast.ActionId == 15838u)
                {
                    if (!TryAdvanceMatchingLine(caster.PosXZ, caster.FacingRad, nowSec, isInitialArmImpact: true))
                    {
                        // Mid-fight join fallback: arm just impacted, queue remaining 6 steps starting +2.5y forward.
                        if (_count < _lines.Length)
                        {
                            var dir = MechanicsMath.DirectionFromFacing(caster.FacingRad);
                            AddLine(caster.PosXZ + dir * 2.5f, caster.FacingRad, nowSec + 0.9f, actionId: 15839u, isPredicted: false, left: 6);
                        }
                    }
                    return;
                }

                if (cast.ActionId is 15837u or 15839u)
                {
                    var pos = cast.ActionId == 15839u && cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    TryAdvanceMatchingLine(pos, caster.FacingRad, nowSec, isInitialArmImpact: cast.ActionId == 15837u);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lines[i].NextHitSec + 2.5f)
                        RemoveAt(i);
                }

                if (_predictedWavesLeft > 0 && _nextWaveSec > 0f && world.NowSec > _nextWaveSec + 5.0f)
                    _predictedWavesLeft = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var l = ref _lines[i];
                    sink.SubmitTrailingWave(new TrailingWaveSpec
                    {
                        WaveId = l.WaveId,
                        ActionId = l.ActionId,
                        OriginXZ = l.NextPosXZ,
                        DirectionXZ = l.DirXZ,
                        RadiusYalms = 4f,
                        StepDistanceYalms = 2.5f,
                        IntervalSec = 1f,
                        FirstHitAtSec = l.NextHitSec,
                        RemainingSteps = Math.Min(l.Left, 3)
                    });
                }
            }

            private void QueuePredictedWave(float facingRad, float arm1HitSec)
            {
                EnsureArmPredicted(facingRad, -LateralOffsetYalms, arm1HitSec);
                EnsureArmPredicted(facingRad, +LateralOffsetYalms, arm1HitSec + SecondArmDelaySec);
                _predictedWavesLeft--;
                _nextWaveFacingRad = MechanicsMath.NormalizeSignedAngle(facingRad + RotationStepRad);
                _nextWaveSec = arm1HitSec + WaveIntervalSec;
            }

            private void EnsureArmPredicted(float facingRad, float lateralOffset, float hitSec)
            {
                if (_count >= _lines.Length)
                    return;

                var fwd = MechanicsMath.DirectionFromFacing(facingRad);
                var perp = new Vector2(fwd.Y, -fwd.X);
                var armPos = _bossOriginXZ + (fwd * ForwardOffsetYalms) + (perp * lateralOffset);

                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_lines[i].NextPosXZ, armPos) <= 4f
                        && MathF.Abs(_lines[i].NextHitSec - hitSec) <= 1.2f)
                    {
                        return;
                    }
                }

                AddLine(armPos, facingRad, hitSec, actionId: 15838u, isPredicted: true);
            }

            private bool TryAdvanceMatchingLine(Vector2 pos, float facingRad, float nowSec, bool isInitialArmImpact)
            {
                var maxDistSq = isInitialArmImpact ? 6.25f : 2.25f;
                var bestIdx = -1;
                var bestDistSq = maxDistSq;
                for (var i = 0; i < _count; i++)
                {
                    var dSq = Vector2.DistanceSquared(_lines[i].NextPosXZ, pos);
                    if (dSq > bestDistSq)
                        continue;
                    bestDistSq = dSq;
                    bestIdx = i;
                }

                if (bestIdx < 0)
                    return false;

                if (isInitialArmImpact)
                {
                    _lines[bestIdx].NextPosXZ = pos;
                    _lines[bestIdx].DirXZ = MechanicsMath.DirectionFromFacing(facingRad);
                    _lines[bestIdx].IsPredicted = false;
                }

                _lines[bestIdx].Left--;
                if (_lines[bestIdx].Left <= 0)
                {
                    RemoveAt(bestIdx);
                }
                else
                {
                    _lines[bestIdx].NextPosXZ += _lines[bestIdx].DirXZ * 2.5f;
                    _lines[bestIdx].NextHitSec = nowSec + (isInitialArmImpact ? 0.9f : 1f);
                    _lines[bestIdx].ActionId = 15839u;
                }
                return true;
            }

            private void AddLine(Vector2 pos, float facingRad, float hitSec, uint actionId, bool isPredicted, int left = 7)
            {
                _lines[_count++] = new LineEntry
                {
                    WaveId = 15837u ^ (_seq++ * 2654435761u),
                    ActionId = actionId,
                    NextPosXZ = pos,
                    DirXZ = MechanicsMath.DirectionFromFacing(facingRad),
                    NextHitSec = hitSec,
                    Left = left,
                    IsPredicted = isPredicted
                };
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_lines, index + 1, _lines, index, rem);
                _lines[--_count] = default;
            }
        }
    }
}
