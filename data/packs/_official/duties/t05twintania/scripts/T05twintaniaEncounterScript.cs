using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T05twintania;

/// <summary>
/// Generated from BossModReborn CFC 97 for duty 't05twintania' (Territory 245).
/// </summary>
public sealed class T05twintaniaEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t05twintania";
    public const uint MapTerritoryId = 245u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public T05twintaniaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-3f, -6.5f), 31f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: RealmReborn/Raid/T05Twintania/T05Twintania.cs
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2001150u, dropActionId: 1243u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2001150u, dropActionId: 670u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x7E7u], priority: 20, reasonCode: "focus_scourge"));
        ActivatePersistentComponent(new PlummetCleaveComponent(this));
        ActivatePersistentComponent(new DeathSentenceComponent(this));
        ActivatePersistentComponent(new TwintaniaPhaseControllerComponent(this));
        ActivatePersistentComponent(new P2FireballComponent(this));
        ActivatePersistentComponent(new P2ConflagrateComponent(this));
        ActivatePersistentComponent(new P3DivebombComponent(this));
        ActivatePersistentComponent(new P3AddsAndProfusionComponent(this));
        ActivatePersistentComponent(new P4TwistersComponent(this));
        ActivatePersistentComponent(new P4DreadknightsComponent(this));
        ActivatePersistentComponent(new P5HatchAndLiquidHellComponent(this));
    }

    // Tracks T05Twintania P1-P5 transitions using neurolink count and boss targetability.
    private sealed class TwintaniaPhaseControllerComponent : EncounterComponent
    {
        private const uint NeurolinkDataId = 0x7E6u;
        private int _phase = 1;

        public TwintaniaPhaseControllerComponent(EncounterModule module) : base(module) { }

        public int Phase => _phase;

        public override void Reset() => _phase = 1;

        public override void Update(in EncounterWorldView world)
        {
            var neurolinks = 0;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == NeurolinkDataId)
                    neurolinks++;
            }

            if (neurolinks >= 3)
                _phase = 5;
            else if (neurolinks == 2 && _phase < 3)
                _phase = 3;
            else if (neurolinks == 2 && world.HasPrimaryBoss && world.PrimaryBoss.IsTargetable && _phase == 3)
                _phase = 4;
            else if (neurolinks == 1 && _phase < 2)
                _phase = 2;
        }
    }

    // Plummet cleave with 12.5s cooldown forecast (BMR Plummet).
    private sealed class PlummetCleaveComponent : EncounterComponent
    {
        private const uint PlummetActionId = 1240u;
        private const float InitialDelaySec = 6.5f;
        private const float IntervalSec = 12.5f;

        private readonly Cleave _cleave;
        private float _nextExpectedSec;
        private bool _initialized;

        public PlummetCleaveComponent(EncounterModule module) : base(module)
        {
            _cleave = new Cleave(module, PlummetActionId, HazardShape.Rect, 20f, 6f, enemyOids: [0x7E5u]);
        }

        public override void Reset()
        {
            _cleave.Reset();
            _nextExpectedSec = 0f;
            _initialized = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => _cleave.RegisterOwnedIds(sink);
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _cleave.OnCastStarted(in caster, in cast, nowSec);
        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _cleave.OnCastFinished(in caster, in cast, nowSec);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == PlummetActionId)
            {
                _initialized = true;
                _nextExpectedSec = nowSec + IntervalSec;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_initialized && world.HasPrimaryBoss && world.PrimaryBoss.InCombat)
            {
                _initialized = true;
                _nextExpectedSec = world.NowSec + InitialDelaySec;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            _cleave.Emit(in world, sink);
            if (!_initialized || !world.HasPrimaryBoss || world.PrimaryBoss.IsDead || !world.PrimaryBoss.IsTargetable)
                return;

            var remaining = _nextExpectedSec - world.NowSec;
            if (remaining is >= -0.5f and <= 3f)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = world.PrimaryBoss.EntityId,
                    TargetEntityId = world.PrimaryBoss.TargetId,
                    ActionOrStatusId = PlummetActionId,
                    TriggerAtSec = MathF.Max(world.NowSec, _nextExpectedSec),
                    Severity = 3,
                    HintCode = "plummet_soon"
                });
            }
        }
    }

    // Death Sentence tankbuster and alternating tank swap hint (BMR DeathSentence).
    private sealed class DeathSentenceComponent : EncounterComponent
    {
        private const uint DeathSentenceActionId = 1458u;
        private float _nextCastSec;
        private bool _initialized;
        private bool _casting;
        private float _castEndSec;
        private ulong _casterId;

        public DeathSentenceComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _nextCastSec = 0f;
            _initialized = false;
            _casting = false;
            _casterId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(DeathSentenceActionId);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != DeathSentenceActionId)
                return;
            _initialized = true;
            _casting = true;
            _casterId = caster.EntityId;
            _castEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.0f;
            _nextCastSec = nowSec + 36f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == DeathSentenceActionId)
                _casting = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_initialized && world.HasPrimaryBoss && world.PrimaryBoss.InCombat)
            {
                _initialized = true;
                _nextCastSec = world.NowSec + 18f;
            }
            if (_casting && world.NowSec > _castEndSec + 0.5f)
                _casting = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_initialized)
                return;
            if (_casting)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = _casterId,
                    ActionOrStatusId = DeathSentenceActionId,
                    TriggerAtSec = _castEndSec,
                    Severity = 5,
                    HintCode = "death_sentence_mitigate"
                });
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankSwap,
                    SourceEntityId = _casterId,
                    ActionOrStatusId = DeathSentenceActionId,
                    TriggerAtSec = _castEndSec,
                    Severity = 5,
                    HintCode = "death_sentence_swap"
                });
            }
            else if (_nextCastSec - world.NowSec <= 2f && _nextCastSec >= world.NowSec - 0.5f && world.HasPrimaryBoss && world.PrimaryBoss.IsTargetable)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = world.PrimaryBoss.EntityId,
                    ActionOrStatusId = DeathSentenceActionId,
                    TriggerAtSec = MathF.Max(world.NowSec, _nextCastSec),
                    Severity = 4,
                    HintCode = "death_sentence_soon"
                });
            }
        }
    }

    // P2 Fireball shared circle soak (BMR P2Fireball).
    private sealed class P2FireballComponent : EncounterComponent
    {
        private const uint MarkerActionId = 1452u;
        private const uint ResolveActionId = 1246u;

        private bool _active;
        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public P2FireballComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(MarkerActionId);
            sink.RegisterOwnedActionId(ResolveActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == MarkerActionId)
            {
                _active = true;
                _targetId = cast.TargetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + 4.5f;
            }
            else if (cast.ActionId == ResolveActionId)
            {
                _active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL || _targetId == world.Player.EntityId)
                return;
            if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;
            // Tanks should not join the fireball stack to avoid cleaving the raid.
            if (world.Player.Role == JobRole.Tank)
                return;
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = target.PosXZ,
                RadiusYalms = 3.2f,
                TargetEntityId = _targetId,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 4.5f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = false
            });
        }
    }

    // P2 Conflagrate target runs under boss; others kill Conflagration and avoid its 6y circle (BMR P2Conflagrate).
    private sealed class P2ConflagrateComponent : EncounterComponent
    {
        private const uint ConflagDataId = 0x7F2u;
        private const uint MarkerActionId = 1451u;
        private const uint FettersStatusId = 292u;

        private bool _active;
        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public P2ConflagrateComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(MarkerActionId);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == MarkerActionId)
            {
                _active = true;
                _targetId = cast.TargetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + 2.5f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (_active && actor.EntityId == _targetId && status.StatusId == FettersStatusId)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 2f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var isTarget = _active && _targetId == world.Player.EntityId;
            if (isTarget && world.HasPrimaryBoss)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = world.PrimaryBoss.PosXZ,
                    RadiusYalms = 1.0f,
                    Weight = 10f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != ConflagDataId || a.IsDead || !a.IsTargetable)
                    continue;
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = a.EntityId,
                    DataId = ConflagDataId,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = 25,
                    ReasonCode = "kill_conflagration"
                });
                if (!isTarget)
                {
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 6f, world.NowSec, world.NowSec + 1.5f, ownerEntityId: a.EntityId, id: HazardSpec.InstanceId(ConflagDataId, a.EntityId), dangerWeight: 3f));
                }
            }
        }
    }

    // P3 Divebomb 35x12 rect dodge (BMR P3Divebomb).
    private sealed class P3DivebombComponent : EncounterComponent
    {
        private const uint MarkerActionId = 1456u;
        private const uint DivebombActionId = 1247u;

        private bool _active;
        private Vector2 _targetPosXZ;
        private float _startSec;
        private float _endSec;

        public P3DivebombComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(MarkerActionId);
            sink.RegisterOwnedActionId(DivebombActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == MarkerActionId)
            {
                _active = true;
                _startSec = nowSec;
                _endSec = nowSec + 1.7f;
                _targetPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                if (cast.TargetEntityId != 0UL)
                    _lastTargetEntityId = cast.TargetEntityId;
            }
            else if (cast.ActionId == DivebombActionId)
            {
                _active = false;
                _lastTargetEntityId = 0UL;
            }
        }

        private ulong _lastTargetEntityId;

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;
            if (world.NowSec > _endSec + 1.5f)
            {
                _active = false;
                _lastTargetEntityId = 0UL;
                return;
            }
            if (_lastTargetEntityId != 0UL && world.TryFindActor(_lastTargetEntityId, out var target))
            {
                _targetPosXZ = target.PosXZ;
                _lastTargetEntityId = 0UL;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || !world.HasPrimaryBoss)
                return;

            var boss = world.PrimaryBoss;
            float facing;
            var endSec = _endSec;
            if (boss.IsCasting && boss.CastActionId == DivebombActionId)
            {
                facing = boss.CastRotationRad;
                endSec = world.NowSec + MathF.Max(0.1f, boss.CastRemainingSec);
            }
            else
            {
                var delta = _targetPosXZ - boss.PosXZ;
                facing = delta.LengthSquared() > 0.01f ? MathF.Atan2(delta.X, delta.Y) : boss.FacingRad;
            }

            sink.SubmitHazard(HazardSpec.Rect(boss.PosXZ, facing, 35f, 6f, _startSec, endSec, id: DivebombActionId, dangerWeight: 5f, actionId: DivebombActionId));
        }
    }

    // P3 Hygieia/Asclepius priority, Disseminate explosion avoidance, and post-add gathering (BMR P3Adds & P3AethericProfusion).
    private sealed class P3AddsAndProfusionComponent : EncounterComponent
    {
        private const uint HygieiaDataId = 0x7E8u;
        private const uint AsclepiusDataId = 0x7E9u;
        private const uint NeurolinkDataId = 0x7E6u;
        private const uint DisseminateStatusId = 348u;
        private const uint AethericProfusionActionId = 1248u;
        private static readonly Vector2 BossReturnPos = new(-6.67f, 5f);

        private bool _hadP3Adds;
        private bool _profusionResolved;
        private float _profusionDeadlineSec;

        public P3AddsAndProfusionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _hadP3Adds = false;
            _profusionResolved = false;
            _profusionDeadlineSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AethericProfusionActionId);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AethericProfusionActionId)
                _profusionResolved = true;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var asclepiusAlive = false;
            var hygieiaAlive = false;
            ulong asclepiusId = 0UL;
            ulong lowestHygieiaId = 0UL;
            var killHygieia = true;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.IsDead)
                    continue;
                if (a.DataId == AsclepiusDataId)
                {
                    _hadP3Adds = true;
                    asclepiusAlive = true;
                    asclepiusId = a.EntityId;
                    if (world.TryGetStatus(a.EntityId, DisseminateStatusId, out var st) && st.RemainingSec >= 10f)
                        killHygieia = false;
                }
                else if (a.DataId == HygieiaDataId)
                {
                    _hadP3Adds = true;
                    hygieiaAlive = true;
                    if (lowestHygieiaId == 0UL || a.EntityId < lowestHygieiaId)
                        lowestHygieiaId = a.EntityId;
                }
            }

            if (asclepiusAlive)
            {
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = asclepiusId,
                    DataId = AsclepiusDataId,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = 15,
                    ReasonCode = "focus_asclepius"
                });
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != HygieiaDataId || a.IsDead)
                    continue;
                var lowHp = a.MaxHp > 0u && a.CurrentHp <= a.MaxHp / 10u;
                var isNext = a.EntityId == lowestHygieiaId;
                if (killHygieia && isNext && a.CurrentHp > 1u)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = HygieiaDataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 25,
                        ReasonCode = "focus_hygieia"
                    });
                }
                if (lowHp && world.Player.Role != JobRole.Tank)
                {
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 9f, world.NowSec, world.NowSec + 1.5f, ownerEntityId: a.EntityId, id: HygieiaDataId ^ (uint)(a.EntityId & 0xFFFFu), dangerWeight: 3.5f));
                }
            }

            if (!_hadP3Adds || asclepiusAlive || hygieiaAlive || _profusionResolved)
                return;

            if (world.HasPrimaryBoss && !world.PrimaryBoss.IsTargetable)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = BossReturnPos,
                    RadiusYalms = 5f,
                    Weight = 3f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 5f,
                    IsMandatory = false
                });
            }
            else if (world.HasPrimaryBoss && world.PrimaryBoss.IsTargetable)
            {
                if (_profusionDeadlineSec <= 0f)
                    _profusionDeadlineSec = world.NowSec + 6.7f;

                // Stand in a neurolink to survive Aetheric Profusion (MT uses farthest, others use closest).
                var hasClosest = false;
                var hasFarthest = false;
                var closestPos = Vector2.Zero;
                var farthestPos = Vector2.Zero;
                var bestClose = float.PositiveInfinity;
                var bestFar = -1f;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var n = ref world.Actors[i];
                    if (n.DataId != NeurolinkDataId)
                        continue;
                    var dSq = Vector2.DistanceSquared(n.PosXZ, world.PrimaryBoss.PosXZ);
                    if (dSq < bestClose)
                    {
                        bestClose = dSq;
                        closestPos = n.PosXZ;
                        hasClosest = true;
                    }
                    if (dSq > bestFar)
                    {
                        bestFar = dSq;
                        farthestPos = n.PosXZ;
                        hasFarthest = true;
                    }
                }

                var isTank = world.Player.Role == JobRole.Tank;
                if ((isTank && hasFarthest) || (!isTank && hasClosest))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = isTank ? farthestPos : closestPos,
                        RadiusYalms = 2f,
                        Weight = 7f,
                        StartSec = world.NowSec,
                        EndSec = MathF.Max(world.NowSec + 1f, _profusionDeadlineSec),
                        IsMandatory = true
                    });
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Raidwide,
                        SourceEntityId = world.PrimaryBoss.EntityId,
                        ActionOrStatusId = AethericProfusionActionId,
                        TriggerAtSec = MathF.Max(world.NowSec, _profusionDeadlineSec),
                        Severity = 5,
                        HintCode = "aetheric_profusion"
                    });
                }
            }
        }
    }

    // P4 Twister snapshot prediction and active twister hazards (BMR P4Twisters).
    private sealed class P4TwistersComponent : EncounterComponent
    {
        private const uint TwisterCastActionId = 1249u;
        private const uint TwisterActorDataId = 0x1E8910u;

        private readonly Vector2[] _predicted = new Vector2[8];
        private int _predictedCount;
        private float _predictedEndSec;
        private bool _snapshotted;

        public P4TwistersComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _predictedCount = 0;
            _predictedEndSec = 0f;
            _snapshotted = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(TwisterCastActionId);

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == TwisterCastActionId)
                _snapshotted = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            var hasActiveTwisterActor = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == TwisterActorDataId)
                {
                    hasActiveTwisterActor = true;
                    break;
                }
            }
            if (hasActiveTwisterActor)
            {
                _predictedCount = 0;
                return;
            }

            if (!_snapshotted && world.HasPrimaryBoss && world.PrimaryBoss.IsCasting &&
                world.PrimaryBoss.CastActionId == TwisterCastActionId && world.PrimaryBoss.CastRemainingSec <= 0.2f)
            {
                _snapshotted = true;
                _predictedCount = 0;
                _predictedEndSec = world.NowSec + 4f;
                for (var i = 0; i < world.Party.Length && _predictedCount < _predicted.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (!m.IsDead)
                        _predicted[_predictedCount++] = m.PosXZ;
                }
            }

            if (_predictedCount > 0 && world.NowSec > _predictedEndSec)
                _predictedCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _predictedCount; i++)
            {
                sink.SubmitHazard(HazardSpec.Circle(_predicted[i], 2f, world.NowSec, _predictedEndSec, id: TwisterCastActionId ^ ((uint)i + 1u), dangerWeight: 6f, actionId: TwisterCastActionId));
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != TwisterActorDataId || a.EventState == 7)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, a.HitboxRadius + 1f, world.NowSec, world.NowSec + 1.5f, ownerEntityId: a.EntityId, id: TwisterActorDataId ^ (uint)(a.EntityId & 0xFFFFu), dangerWeight: 6f));
            }
        }
    }

    // P4 Dreadknight keep-away before fixate, priority target + tether line after UnwovenWill (BMR P4Dreadknights).
    private sealed class P4DreadknightsComponent : EncounterComponent
    {
        private const uint DreadknightDataId = 0x7EAu;
        private const uint UnwovenWillActionId = 1251u;

        private ulong _targetId;

        public P4DreadknightsComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _targetId = 0UL;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(UnwovenWillActionId);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == UnwovenWillActionId)
                _targetId = cast.TargetEntityId;
        }

        public override void Update(in EncounterWorldView world)
        {
            var anyAlive = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == DreadknightDataId && !a.IsDead)
                {
                    anyAlive = true;
                    break;
                }
            }
            if (!anyAlive)
                _targetId = 0UL;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            EncounterActor fixateTarget = default;
            var hasTarget = _targetId != 0UL && world.TryFindActor(_targetId, out fixateTarget);
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var dk = ref world.Actors[i];
                if (dk.DataId != DreadknightDataId || dk.IsDead)
                    continue;

                if (!hasTarget)
                {
                    sink.SubmitHazard(HazardSpec.Circle(dk.PosXZ, 15f, world.NowSec, world.NowSec + 1.5f, ownerEntityId: dk.EntityId, id: DreadknightDataId ^ (uint)(dk.EntityId & 0xFFFFu), dangerWeight: 3f));
                }
                else
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = dk.EntityId,
                        DataId = DreadknightDataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 30,
                        ReasonCode = "kill_dreadknight"
                    });
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = DreadknightDataId ^ (uint)(dk.EntityId & 0xFFFFu),
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = dk.PosXZ,
                        SecondaryXZ = fixateTarget.PosXZ,
                        Label = "dreadknight_fixate"
                    });
                }
            }
        }
    }

    // P5 Hatch orb pathing to neurolink and LiquidHell target raid avoidance (BMR P5Hatch, P5LiquidHell, P5AI).
    private sealed class P5HatchAndLiquidHellComponent : EncounterComponent
    {
        private const uint OviformDataId = 0x7F3u;
        private const uint NeurolinkDataId = 0x7E6u;
        private const uint HatchMarkerActionId = 1453u;
        private const uint HatchActionId = 1256u;
        private const uint LiquidHellMarkerActionId = 1457u;
        private const uint LiquidHellBossActionId = 670u;

        private ulong _hatchTargetId;
        private ulong _liquidHellTargetId;
        private int _liquidHellCasts;

        public P5HatchAndLiquidHellComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _hatchTargetId = 0UL;
            _liquidHellTargetId = 0UL;
            _liquidHellCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(HatchMarkerActionId);
            sink.RegisterOwnedActionId(HatchActionId);
            sink.RegisterOwnedActionId(LiquidHellMarkerActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case HatchMarkerActionId:
                    _hatchTargetId = cast.TargetEntityId;
                    break;
                case HatchActionId:
                    _hatchTargetId = 0UL;
                    break;
                case LiquidHellMarkerActionId:
                    _liquidHellTargetId = cast.TargetEntityId;
                    _liquidHellCasts = 0;
                    break;
                case LiquidHellBossActionId:
                    _liquidHellCasts++;
                    if (_liquidHellCasts >= 5)
                    {
                        _liquidHellTargetId = 0UL;
                        _liquidHellCasts = 0;
                    }
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var forbidNeurolinks = true;

            if (_hatchTargetId != 0UL && world.TryFindActor(_hatchTargetId, out var hatchTarget) && !hatchTarget.IsDead)
            {
                var hasUnderBoss = false;
                var underBossPos = Vector2.Zero;
                var hasSafeLink = false;
                var safeLinkPos = Vector2.Zero;
                var bestSafeDistSq = float.PositiveInfinity;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var n = ref world.Actors[i];
                    if (n.DataId != NeurolinkDataId)
                        continue;
                    if (world.HasPrimaryBoss && Vector2.DistanceSquared(n.PosXZ, world.PrimaryBoss.PosXZ) <= 1f)
                    {
                        hasUnderBoss = true;
                        underBossPos = n.PosXZ;
                        continue;
                    }
                    var dSq = Vector2.DistanceSquared(n.PosXZ, hatchTarget.PosXZ);
                    if (dSq < bestSafeDistSq)
                    {
                        bestSafeDistSq = dSq;
                        safeLinkPos = n.PosXZ;
                        hasSafeLink = true;
                    }
                }

                if (_hatchTargetId == selfId && hasSafeLink)
                {
                    forbidNeurolinks = false;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = safeLinkPos,
                        RadiusYalms = 2f,
                        Weight = 7f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 4f,
                        IsMandatory = true,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                    });
                }
                else
                {
                    if (hasUnderBoss && world.Player.Role == JobRole.Tank && _liquidHellTargetId != selfId)
                    {
                        forbidNeurolinks = false;
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = underBossPos,
                            RadiusYalms = 2f,
                            Weight = 4f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 3f,
                            IsMandatory = false
                        });
                    }

                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var orb = ref world.Actors[i];
                        if (orb.DataId != OviformDataId || orb.IsDead)
                            continue;
                        var delta = hatchTarget.PosXZ - orb.PosXZ;
                        var len = delta.Length();
                        if (len > 0.1f)
                        {
                            sink.SubmitHazard(HazardSpec.Rect(
                                orb.PosXZ, MathF.Atan2(delta.X, delta.Y), len, 2f,
                                world.NowSec, world.NowSec + 2f,
                                ownerEntityId: orb.EntityId,
                                id: OviformDataId ^ (uint)(orb.EntityId & 0xFFFFu),
                                dangerWeight: 4f));
                        }
                    }
                }
            }

            if (forbidNeurolinks)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var n = ref world.Actors[i];
                    if (n.DataId != NeurolinkDataId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(n.PosXZ, 5f, world.NowSec, world.NowSec + 1.5f, ownerEntityId: n.EntityId, id: NeurolinkDataId ^ (uint)(n.EntityId & 0xFFFFu), dangerWeight: 1.5f));
                }
            }

            if (_liquidHellTargetId == selfId)
            {
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var ally = ref world.Party[i];
                    if (ally.IsDead || ally.EntityId == selfId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        ally.PosXZ, 6f, world.NowSec, world.NowSec + 2f,
                        certainty: HazardCertainty.DeterministicStatic,
                        ownerEntityId: ally.EntityId,
                        id: LiquidHellBossActionId ^ ((uint)i + 1u),
                        dangerWeight: 2.5f,
                        targetPartyMask: world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8, actionId: LiquidHellBossActionId));
                }
            }
        }
    }
}
