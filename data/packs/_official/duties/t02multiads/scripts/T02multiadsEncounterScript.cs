using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T02multiads;

/// <summary>
/// Generated from BossModReborn CFC 94 for duty 't02multiads' (Territory 242),
/// with custom BossMod mechanics implemented using zero-allocation EncounterComponent subclasses.
/// </summary>
public sealed class T02multiadsEncounterScript : MultiBossEncounterScript
{
    public const string Key = "t02multiads";
    public const uint MapTerritoryId = 242u;

    private const uint CleaveAdsActionId = 1412u;
    private const uint CleaveNodeActionId = 1415u;
    private const float AdsHitboxRadius = 2.3f;
    private const float NodeHitboxRadius = 1.15f;
    private const float CleaveHalfAngleRad = MathF.PI / 3f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T02multiadsEncounterScript()
    {
        RegisterBoss(new T02ADSModule(), [0x7D9u]);
        RegisterBoss(new T02QuarantineNodeModule(), [0x7DAu, 0x7D9u]);
        RegisterBoss(new T02AttackNodeModule(), [0x7DBu, 0x7D9u]);
        RegisterBoss(new T02SanitaryNodeModule(), [0x7DCu, 0x7D9u]);
        RegisterBoss(new T02MonitoringNodeModule(), [0x7DDu, 0x7D9u]);
        RegisterBoss(new T02DefenseNodeModule(), [0x7DEu, 0x7D9u]);
        RegisterBoss(new T02DisposalNodeModule(), [0x7DFu, 0x7D9u]);
    }

    private sealed class T02ADSModule : EncounterModule
    {
        public T02ADSModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 77f), 18f, 13f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Raid/T02MultiADS/T02MultiADS.cs
            ActivatePersistentComponent(new T02AiComponent(this));
            ActivatePersistentComponent(new AllaganRotComponent(this));
            ActivatePersistentComponent(new CleaveComponent(this, CleaveAdsActionId, HazardShape.Cone, 6f + AdsHitboxRadius, CleaveHalfAngleRad, activeOnlyDuringCast: false, enemyOids: [0x7D9u]));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2000680u, dropActionId: 1220u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1223u, HazardShape.DonutSector, 15.5f, 10.5f, 2.356f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1222u, HazardShape.DonutSector, 10.5f, 5.5f, 2.356f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1343u, HazardShape.Cone, 5.5f, 2.356f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 675u, HazardShape.Rect, 35.5f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1227u, HazardShape.Rect, 32.3f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1217u, HazardShape.Circle, 8.3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 1216u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class T02QuarantineNodeModule : EncounterModule
    {
        public T02QuarantineNodeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 112f), 14f, 13f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Raid/T02MultiADS/T02MultiADS.cs
            ActivatePersistentComponent(new T02AiComponent(this));
            ActivatePersistentComponent(new AllaganRotComponent(this));
            ActivatePersistentComponent(new CleaveComponent(this, CleaveNodeActionId, HazardShape.Cone, 6f + NodeHitboxRadius, CleaveHalfAngleRad, activeOnlyDuringCast: false, enemyOids: [0x7DAu]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1217u, HazardShape.Circle, 8.3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 1216u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class T02AttackNodeModule : EncounterModule
    {
        public T02AttackNodeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-44f, 94f), 17f, 17f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Raid/T02MultiADS/T02MultiADS.cs
            ActivatePersistentComponent(new T02AiComponent(this));
            ActivatePersistentComponent(new CleaveComponent(this, CleaveNodeActionId, HazardShape.Cone, 6f + NodeHitboxRadius, CleaveHalfAngleRad, activeOnlyDuringCast: false, enemyOids: [0x7DBu]));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2000680u, dropActionId: 1220u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1217u, HazardShape.Circle, 8.3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 1216u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class T02SanitaryNodeModule : EncounterModule
    {
        public T02SanitaryNodeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-43f, 52f), 18f, 15f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Raid/T02MultiADS/T02MultiADS.cs
            ActivatePersistentComponent(new T02AiComponent(this));
            ActivatePersistentComponent(new CleaveComponent(this, CleaveNodeActionId, HazardShape.Cone, 6f + NodeHitboxRadius, CleaveHalfAngleRad, activeOnlyDuringCast: false, enemyOids: [0x7DCu]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1223u, HazardShape.DonutSector, 15.5f, 10.5f, 2.356f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1222u, HazardShape.DonutSector, 10.5f, 5.5f, 2.356f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1343u, HazardShape.Cone, 5.5f, 2.356f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1217u, HazardShape.Circle, 8.3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 1216u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class T02MonitoringNodeModule : EncounterModule
    {
        public T02MonitoringNodeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 39f), 17f, 15f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Raid/T02MultiADS/T02MultiADS.cs
            ActivatePersistentComponent(new T02AiComponent(this));
            ActivatePersistentComponent(new CleaveComponent(this, CleaveNodeActionId, HazardShape.Cone, 6f + NodeHitboxRadius, CleaveHalfAngleRad, activeOnlyDuringCast: false, enemyOids: [0x7DDu]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1217u, HazardShape.Circle, 8.3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 1216u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class T02DefenseNodeModule : EncounterModule
    {
        public T02DefenseNodeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(46f, 52f), 17f, 14f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Raid/T02MultiADS/T02MultiADS.cs
            ActivatePersistentComponent(new T02AiComponent(this));
            ActivatePersistentComponent(new CleaveComponent(this, CleaveNodeActionId, HazardShape.Cone, 6f + NodeHitboxRadius, CleaveHalfAngleRad, activeOnlyDuringCast: false, enemyOids: [0x7DEu]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1217u, HazardShape.Circle, 8.3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 1216u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class T02DisposalNodeModule : EncounterModule
    {
        public T02DisposalNodeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(41f, 94f), 14f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Raid/T02MultiADS/T02MultiADS.cs
            ActivatePersistentComponent(new T02AiComponent(this));
            ActivatePersistentComponent(new CleaveComponent(this, CleaveNodeActionId, HazardShape.Cone, 6f + NodeHitboxRadius, CleaveHalfAngleRad, activeOnlyDuringCast: false, enemyOids: [0x7DFu]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 675u, HazardShape.Rect, 35.5f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1217u, HazardShape.Circle, 8.3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 1216u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class T02AiComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint HighVoltageActionId = 1216u;
        private const uint VulnerabilityUpStatusId = 202u;
        private const int TankSwapStacks = 4;

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!world.HasPrimaryBoss)
                return;

            var boss = world.PrimaryBoss;
            if (boss.IsDead || !boss.IsTargetable)
                return;

            sink.SubmitPriorityTarget(new PriorityTargetSpec
            {
                EntityId = boss.EntityId,
                DataId = boss.DataId,
                Kind = boss.IsCasting && boss.CastActionId == HighVoltageActionId
                    ? PriorityTargetKind.Interrupt
                    : PriorityTargetKind.FocusAdd,
                Priority = boss.IsCasting && boss.CastActionId == HighVoltageActionId ? 50 : 10,
                ReasonCode = boss.IsCasting && boss.CastActionId == HighVoltageActionId ? "interrupt_high_voltage" : "primary_node"
            });

            if (world.Player.Role != JobRole.Tank)
                return;

            var tankId = boss.TargetId;
            if (tankId == 0UL || tankId == world.Player.EntityId)
                return;

            if (!world.TryGetStatus(tankId, VulnerabilityUpStatusId, out var targetVuln))
                return;

            var stacks = targetVuln.Stacks > 0 ? targetVuln.Stacks : targetVuln.ExtraParam;
            if (stacks < TankSwapStacks)
                return;

            if (world.HasStatus(world.Player.EntityId, VulnerabilityUpStatusId))
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankSwap,
                SourceEntityId = boss.EntityId,
                TargetEntityId = tankId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                ActionOrStatusId = VulnerabilityUpStatusId,
                TriggerAtSec = world.NowSec,
                Severity = 4,
                HintCode = "tank_swap_vuln4"
            });
        }
    }

    private sealed class AllaganRotComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint AllaganRotActionId = 1218u;
        private const uint AllaganRotStatusId = 333u;
        private const uint AllaganImmunityStatusId = 334u;
        private const float PassRadius = 3f;
        private const float PickUpLeadSec = 7f;
        private const float AvoidRadius = PassRadius + 4f;
        private const float PickUpGoalRadius = PassRadius - 1f;
        private const int MaxParty = 8;

        // Maps BMR rotation order (R1 -> M1 -> M2 -> H1 -> H2 -> R2) to standard PartyPosition values.
        private static readonly PartyPosition[] RotPriority =
        [
            PartyPosition.D3,
            PartyPosition.D1,
            PartyPosition.D2,
            PartyPosition.H1,
            PartyPosition.H2,
            PartyPosition.D4
        ];

        private readonly float[] _rotExpirySec = new float[MaxParty];
        private readonly float[] _immunityExpirySec = new float[MaxParty];
        private ulong _rotHolderEntityId;
        private int _rotHolderSlot = -1;
        private float _rotHolderExpirySec;

        public override void Reset()
        {
            Array.Clear(_rotExpirySec, 0, _rotExpirySec.Length);
            Array.Clear(_immunityExpirySec, 0, _immunityExpirySec.Length);
            _rotHolderEntityId = 0UL;
            _rotHolderSlot = -1;
            _rotHolderExpirySec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AllaganRotActionId);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AllaganRotActionId || cast.TargetEntityId == 0UL)
                return;

            _rotHolderEntityId = cast.TargetEntityId;
            _rotHolderExpirySec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 15f;
            _rotHolderSlot = -1;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var expireAt = nowSec + MathF.Max(0.5f, status.RemainingSec);
            if (status.StatusId == AllaganRotStatusId)
            {
                _rotHolderEntityId = actor.EntityId;
                _rotHolderExpirySec = expireAt;
                if ((uint)actor.PartySlot < MaxParty)
                {
                    _rotHolderSlot = actor.PartySlot;
                    _rotExpirySec[actor.PartySlot] = expireAt;
                }
            }
            else if (status.StatusId == AllaganImmunityStatusId)
            {
                if ((uint)actor.PartySlot < MaxParty)
                    _immunityExpirySec[actor.PartySlot] = expireAt;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == AllaganRotStatusId && actor.EntityId == _rotHolderEntityId)
            {
                _rotHolderEntityId = 0UL;
                _rotHolderSlot = -1;
                _rotHolderExpirySec = 0f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < world.Statuses.Length; i++)
            {
                ref readonly var s = ref world.Statuses[i];
                if (s.StatusId == AllaganRotStatusId)
                {
                    _rotHolderEntityId = s.TargetEntityId;
                    _rotHolderExpirySec = world.NowSec + MathF.Max(0.5f, s.RemainingSec);
                    if (world.TryFindPartySlot(s.TargetEntityId, out var rotSlot) && (uint)rotSlot < MaxParty)
                    {
                        _rotHolderSlot = rotSlot;
                        _rotExpirySec[rotSlot] = _rotHolderExpirySec;
                    }
                }
                else if (s.StatusId == AllaganImmunityStatusId &&
                         world.TryFindPartySlot(s.TargetEntityId, out var immSlot) &&
                         (uint)immSlot < MaxParty)
                {
                    _immunityExpirySec[immSlot] = world.NowSec + MathF.Max(0.5f, s.RemainingSec);
                }
            }

            if (_rotHolderEntityId != 0UL && _rotHolderExpirySec > 0f && world.NowSec > _rotHolderExpirySec + 0.5f)
            {
                _rotHolderEntityId = 0UL;
                _rotHolderSlot = -1;
                _rotHolderExpirySec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_rotHolderEntityId == 0UL)
                return;
            if (!world.TryFindActor(_rotHolderEntityId, out var holder) || holder.IsDead)
                return;

            var deadline = MathF.Max(_rotHolderExpirySec, world.NowSec + 0.5f);
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = AllaganRotStatusId,
                Kind = RadarMarkerKind.CircleRing,
                PosXZ = holder.PosXZ,
                RadiusYalms = PassRadius,
                Label = "ROT"
            });

            if (world.Player.EntityId == _rotHolderEntityId)
                return;

            var playerMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            if (ShouldPickUpRot(in world, deadline))
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = holder.PosXZ,
                    RadiusYalms = PickUpGoalRadius,
                    TargetEntityId = holder.EntityId,
                    TargetPartyMask = playerMask,
                    Weight = 10f,
                    StartSec = world.NowSec,
                    EndSec = deadline,
                    DeadbandYalms = 1f,
                    IsMandatory = true
                });
                return;
            }

            var selfImmunityEnd = (uint)world.PlayerSlot < MaxParty ? _immunityExpirySec[world.PlayerSlot] : 0f;
            sink.SubmitHazard(HazardSpec.Circle(
                holder.PosXZ,
                AvoidRadius,
                world.NowSec,
                selfImmunityEnd > world.NowSec ? selfImmunityEnd : deadline,
                HazardCertainty.AllyOwnedDynamic,
                holder.EntityId,
                AllaganRotActionId,
                dangerWeight: 5f,
                actionId: AllaganRotActionId));
        }

        private bool ShouldPickUpRot(in EncounterWorldView world, float deadline)
        {
            if (deadline - world.NowSec > PickUpLeadSec)
                return false;

            // Prefer explicit PartyPosition ordering (D3 -> D1 -> D2 -> H1 -> H2 -> D4).
            for (var p = 0; p < RotPriority.Length; p++)
            {
                var pos = RotPriority[p];
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var member = ref world.Party[i];
                    if (member.PartyPosition != pos)
                        continue;
                    if (!IsEligibleReceiver(in member, deadline))
                        break;
                    return member.EntityId == world.Player.EntityId;
                }
            }

            // Fallback when PartyPosition assignments are unset: rank by role then EntityId.
            var bestReceiverId = 0UL;
            var bestRank = int.MaxValue;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var member = ref world.Party[i];
                if (!IsEligibleReceiver(in member, deadline))
                    continue;

                var roleRank = member.Role switch
                {
                    JobRole.RangedDps => 0,
                    JobRole.MeleeDps => 1,
                    JobRole.Healer => 2,
                    JobRole.MagicDps => 3,
                    _ => 4
                };
                if (roleRank < bestRank || (roleRank == bestRank && (bestReceiverId == 0UL || member.EntityId < bestReceiverId)))
                {
                    bestRank = roleRank;
                    bestReceiverId = member.EntityId;
                }
            }

            return bestReceiverId != 0UL && bestReceiverId == world.Player.EntityId;
        }

        private bool IsEligibleReceiver(in EncounterActor member, float deadline)
        {
            if (member.IsDead || member.EntityId == _rotHolderEntityId)
                return false;

            var slot = member.PartySlot;
            if ((uint)slot < MaxParty && _immunityExpirySec[slot] >= deadline)
                return false;

            return true;
        }
    }
}
