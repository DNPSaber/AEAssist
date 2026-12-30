using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T02bismarck;

/// <summary>
/// Generated from BossModReborn CFC 88 for duty 't02bismarck' (Territory 436),
/// with custom BossMod mechanics implemented using zero-allocation EncounterComponent subclasses.
/// </summary>
public sealed class T02bismarckEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t02bismarck";
    public const uint MapTerritoryId = 436u;

    private const uint SoSanuwaOid = 0xEFEu;
    private const uint UlSanuwaOid = 0xF00u;
    private const uint ChitinCarapaceOid = 0x1147u;
    private const uint CoronaOid = 0x1148u;
    private const uint DragonkillerOid = 0x12EBu;
    private const uint FieldGeneratorSwitchOid = 0x1E9A25u;
    private const uint DragonkillerNorthOid = 0x1E9A28u;
    private const uint DragonkillerSouthOid = 0x1E9A29u;
    private const uint WhalebackStatusId = 719u;
    private const uint SanuwaLinkTetherId = 35u;

    private static readonly ArenaBoundsSpec DeckBounds = ArenaBoundsSpec.Rect(new Vector2(-14f, 0.75f), 14f, 18.75f);
    private static readonly ArenaBoundsSpec ShellBounds = ArenaBoundsSpec.Rect(new Vector2(-9.25f, 0.75f), 18.75f, 18.75f);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public T02bismarckEncounterScript()
        : base(DeckBounds)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/Trial/T02Bismarck/T02Bismarck.cs
        ActivatePersistentComponent(new DeckArenaComponent(this));
        ActivatePersistentComponent(new WhalebackComponent(this));
        ActivatePersistentComponent(new InteractablesComponent(this));
        ActivatePersistentComponent(new SanuwaSeparationComponent(this));
        ActivatePersistentComponent(new SanuwaCleaveComponent(this, UlSanuwaOid, 4033u));
        ActivatePersistentComponent(new SanuwaCleaveComponent(this, SoSanuwaOid, 4031u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0xEFCu, 0xEFDu, SoSanuwaOid, UlSanuwaOid, 0xEFAu, ChitinCarapaceOid, CoronaOid], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4.5f, entityDataId: 3839u, dropActionId: 0u));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4929u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4928u, HazardShape.Rect, 30f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4924u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4935u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4936u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 4932u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 4029u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 4918u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }

    private static bool AnyTargetable(in EncounterWorldView world, uint dataId)
    {
        for (var i = 0; i < world.Actors.Length; i++)
        {
            ref readonly var actor = ref world.Actors[i];
            if (actor.DataId == dataId && actor.IsTargetable)
                return true;
        }
        return false;
    }

    private static bool TryFindFirstAlive(in EncounterWorldView world, uint dataId, out EncounterActor found)
    {
        for (var i = 0; i < world.Actors.Length; i++)
        {
            ref readonly var actor = ref world.Actors[i];
            if (actor.DataId == dataId && !actor.IsDead)
            {
                found = actor;
                return true;
            }
        }
        found = default;
        return false;
    }

    private sealed class DeckArenaComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxChains = 8;

        private readonly ulong[] _tetheredChains = new ulong[MaxChains];
        private int _chainCount;
        private bool _initialized;
        private bool _lastShellUp;

        public override void Reset()
        {
            Array.Clear(_tetheredChains, 0, _chainCount);
            _chainCount = 0;
            _initialized = false;
            _lastShellUp = false;
            Module.ClearArenaModifier(10);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (source.DataId != DragonkillerOid || tether.TetherId == 0u)
                return;

            for (var i = 0; i < _chainCount; i++)
            {
                if (_tetheredChains[i] == source.EntityId)
                    return;
            }

            if (_chainCount < MaxChains)
                _tetheredChains[_chainCount++] = source.EntityId;
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (source.DataId == DragonkillerOid)
                RemoveChain(source.EntityId);
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == DragonkillerOid)
                RemoveChain(actor.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            var shellUp = _chainCount > 0 || AnyTargetable(in world, ChitinCarapaceOid) || AnyTargetable(in world, CoronaOid);
            if (!_initialized || shellUp != _lastShellUp)
            {
                _initialized = true;
                _lastShellUp = shellUp;
                if (shellUp)
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ShellBounds);
                else
                    Module.ClearArenaModifier(10);
            }
        }

        private void RemoveChain(ulong entityId)
        {
            for (var i = _chainCount - 1; i >= 0; i--)
            {
                if (_tetheredChains[i] != entityId)
                    continue;
                var remaining = _chainCount - i - 1;
                if (remaining > 0)
                    Array.Copy(_tetheredChains, i + 1, _tetheredChains, i, remaining);
                _tetheredChains[--_chainCount] = 0UL;
            }
        }
    }

    private sealed class WhalebackComponent(EncounterModule module) : EncounterComponent(module)
    {
        private static readonly Vector2 ShellAnchorXZ = new(5f, -4.5f);
        private const float ShellRadius = 2.5f;

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var shellUp = AnyTargetable(in world, ChitinCarapaceOid) || AnyTargetable(in world, CoronaOid);
            if (!shellUp || world.HasStatus(world.Player.EntityId, WhalebackStatusId))
                return;

            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = WhalebackStatusId,
                Kind = RadarMarkerKind.CircleRing,
                PosXZ = ShellAnchorXZ,
                RadiusYalms = ShellRadius,
                Label = "SHELL"
            });

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = ShellAnchorXZ,
                RadiusYalms = ShellRadius,
                DeadbandYalms = 2f,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 12f,
                StartSec = world.NowSec,
                EndSec = world.NowSec + 1f,
                IsMandatory = true,
                RequiresExactOccupancy = true
            });
        }
    }

    private sealed class InteractablesComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxCannons = 4;
        private const int MaxParty = 8;

        private readonly ulong[] _cannonIds = new ulong[MaxCannons];
        private readonly ulong[] _gunnerIds = new ulong[MaxCannons];
        private int _assignmentCount;

        public override void Reset()
        {
            Array.Clear(_cannonIds, 0, _assignmentCount);
            Array.Clear(_gunnerIds, 0, _assignmentCount);
            _assignmentCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            Span<int> cannonIndices = stackalloc int[MaxCannons];
            var cannonCount = 0;
            for (var i = 0; i < world.Actors.Length && cannonCount < MaxCannons; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId is DragonkillerNorthOid or DragonkillerSouthOid && actor.IsTargetable)
                    cannonIndices[cannonCount++] = i;
            }

            // Sort cannons deterministically by EntityId (insertion sort, zero alloc).
            for (var i = 1; i < cannonCount; i++)
            {
                var key = cannonIndices[i];
                var keyId = world.Actors[key].EntityId;
                var j = i - 1;
                while (j >= 0 && world.Actors[cannonIndices[j]].EntityId > keyId)
                {
                    cannonIndices[j + 1] = cannonIndices[j];
                    j--;
                }
                cannonIndices[j + 1] = key;
            }

            for (var i = 0; i < cannonCount; i++)
            {
                ref readonly var cannon = ref world.Actors[cannonIndices[i]];
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = cannon.DataId,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = cannon.PosXZ,
                    RadiusYalms = 2f,
                    Label = "CANNON"
                });
            }

            Span<int> partyIndices = stackalloc int[MaxParty];
            var partyCount = 0;
            for (var i = 0; i < world.Party.Length && partyCount < MaxParty; i++)
            {
                if (!world.Party[i].IsDead)
                    partyIndices[partyCount++] = i;
            }

            // Drop assignments for cannons no longer targetable.
            for (var i = _assignmentCount - 1; i >= 0; i--)
            {
                var found = false;
                for (var c = 0; c < cannonCount; c++)
                {
                    if (world.Actors[cannonIndices[c]].EntityId == _cannonIds[i])
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                    RemoveAssignmentAt(i);
            }

            if (cannonCount > 0)
            {
                if (partyCount <= 1)
                {
                    var bestIdx = 0;
                    var bestDistSq = float.MaxValue;
                    for (var c = 0; c < cannonCount; c++)
                    {
                        var distSq = Vector2.DistanceSquared(world.Player.PosXZ, world.Actors[cannonIndices[c]].PosXZ);
                        if (distSq < bestDistSq)
                        {
                            bestDistSq = distSq;
                            bestIdx = c;
                        }
                    }

                    EmitInteract(in world, sink, in world.Actors[cannonIndices[bestIdx]], requestSprint: cannonCount == 1);
                    return;
                }

                for (var c = 0; c < cannonCount; c++)
                {
                    ref readonly var cannon = ref world.Actors[cannonIndices[c]];
                    var assignIdx = FindAssignment(cannon.EntityId);
                    if (assignIdx >= 0 && PartyContains(world.Party, partyIndices, partyCount, _gunnerIds[assignIdx]))
                        continue;

                    var bestGunnerId = 0UL;
                    var bestDistSq = float.MaxValue;
                    for (var p = 0; p < partyCount; p++)
                    {
                        ref readonly var member = ref world.Party[partyIndices[p]];
                        var candidateId = member.EntityId;
                        if (IsAssignedAsGunner(candidateId))
                            continue;

                        var distSq = Vector2.DistanceSquared(cannon.PosXZ, member.PosXZ);
                        if (distSq < bestDistSq)
                        {
                            bestDistSq = distSq;
                            bestGunnerId = candidateId;
                        }
                    }

                    if (bestGunnerId == 0UL)
                        continue;

                    if (assignIdx >= 0)
                    {
                        _gunnerIds[assignIdx] = bestGunnerId;
                    }
                    else if (_assignmentCount < MaxCannons)
                    {
                        _cannonIds[_assignmentCount] = cannon.EntityId;
                        _gunnerIds[_assignmentCount] = bestGunnerId;
                        _assignmentCount++;
                    }
                }

                for (var c = 0; c < cannonCount; c++)
                {
                    ref readonly var cannon = ref world.Actors[cannonIndices[c]];
                    var assignIdx = FindAssignment(cannon.EntityId);
                    if (assignIdx >= 0 && _gunnerIds[assignIdx] == world.Player.EntityId)
                    {
                        EmitInteract(in world, sink, in cannon, requestSprint: true);
                        break;
                    }
                }
                return;
            }

            if (partyCount <= 1)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId == FieldGeneratorSwitchOid && actor.IsTargetable)
                    {
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = FieldGeneratorSwitchOid,
                            Kind = RadarMarkerKind.CircleRing,
                            PosXZ = actor.PosXZ,
                            RadiusYalms = 2f,
                            Label = "GENERATOR"
                        });
                        EmitInteract(in world, sink, in actor, requestSprint: false);
                        return;
                    }
                }
            }
        }

        private static void EmitInteract(in EncounterWorldView world, IMechanicSink sink, in EncounterActor target, bool requestSprint)
        {
            sink.SubmitAffordance(new AffordanceSpec
            {
                Id = target.DataId,
                TriggerKind = AffordanceTriggerKind.InteractActor,
                StateOp = AffordanceStateOp.None,
                LaunchMode = AffordanceLaunchMode.None,
                FromIslandId = HazardStateCondition.AnyIsland,
                ToIslandId = HazardStateCondition.AnyIsland,
                TriggerXZ = target.PosXZ,
                TriggerRadiusYalms = 3f,
                TargetEntityId = target.EntityId,
                TargetDataId = target.DataId,
                ValidFromSec = world.NowSec
            });

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = target.PosXZ,
                RadiusYalms = 3f,
                DeadbandYalms = 1.5f,
                TargetEntityId = target.EntityId,
                Weight = 10f,
                StartSec = world.NowSec,
                EndSec = world.NowSec + 1f,
                IsMandatory = true,
                RequiresExactOccupancy = false
            });

            if (requestSprint)
            {
                sink.SubmitSprintWindow(new SprintWindowSpec
                {
                    WindowId = target.DataId,
                    Priority = SprintPriority.ContingencySafety,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 1.5f,
                    MinDistanceYalms = Vector2.Distance(world.Player.PosXZ, target.PosXZ),
                    ReasonCode = "dragonkiller_cannon"
                });
            }
        }

        private int FindAssignment(ulong cannonId)
        {
            for (var i = 0; i < _assignmentCount; i++)
            {
                if (_cannonIds[i] == cannonId)
                    return i;
            }
            return -1;
        }

        private bool IsAssignedAsGunner(ulong entityId)
        {
            for (var i = 0; i < _assignmentCount; i++)
            {
                if (_gunnerIds[i] == entityId)
                    return true;
            }
            return false;
        }

        private static bool PartyContains(ReadOnlySpan<EncounterActor> party, ReadOnlySpan<int> indices, int count, ulong entityId)
        {
            for (var i = 0; i < count; i++)
            {
                if (party[indices[i]].EntityId == entityId)
                    return true;
            }
            return false;
        }

        private void RemoveAssignmentAt(int index)
        {
            var remaining = _assignmentCount - index - 1;
            if (remaining > 0)
            {
                Array.Copy(_cannonIds, index + 1, _cannonIds, index, remaining);
                Array.Copy(_gunnerIds, index + 1, _gunnerIds, index, remaining);
            }
            _assignmentCount--;
            _cannonIds[_assignmentCount] = 0UL;
            _gunnerIds[_assignmentCount] = 0UL;
        }
    }

    private sealed class SanuwaSeparationComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float MinDistance = 15f;
        private bool _tethered;

        public override void Reset() => _tethered = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(SanuwaLinkTetherId);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == SanuwaLinkTetherId)
                _tethered = true;
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == 0u || tether.TetherId == SanuwaLinkTetherId)
                _tethered = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!TryFindFirstAlive(in world, SoSanuwaOid, out var dry) ||
                !TryFindFirstAlive(in world, UlSanuwaOid, out var wet))
                return;

            if (_tethered)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = SanuwaLinkTetherId,
                    Kind = RadarMarkerKind.LineLink,
                    PosXZ = dry.PosXZ,
                    SecondaryXZ = wet.PosXZ,
                    Label = "SANUWA_LINK"
                });
            }

            EncounterActor other;
            if (dry.TargetId == world.Player.EntityId)
                other = wet;
            else if (wet.TargetId == world.Player.EntityId)
                other = dry;
            else
                return;

            sink.SubmitHazard(HazardSpec.Circle(
                other.PosXZ,
                MinDistance,
                world.NowSec,
                world.NowSec + 1f,
                ownerEntityId: other.EntityId,
                id: 0xEFE00F00u,
                dangerWeight: 5f));

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StayOutside,
                TargetXZ = other.PosXZ,
                RadiusYalms = MinDistance,
                TargetEntityId = other.EntityId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 8f,
                StartSec = world.NowSec,
                EndSec = world.NowSec + 1f,
                IsMandatory = true
            });

            sink.SubmitPriorityTarget(new PriorityTargetSpec
            {
                EntityId = other.EntityId,
                DataId = other.DataId,
                Kind = PriorityTargetKind.Forbidden,
                Priority = 100,
                ReasonCode = "sanuwa_other"
            });
        }
    }

    private sealed class SanuwaCleaveComponent(EncounterModule module, uint sourceDataId, uint actionId) : EncounterComponent(module)
    {
        private const float ConeRadius = 12.5f;
        private const float ConeHalfAngleRad = 0.785f;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(actionId);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!TryFindFirstAlive(in world, sourceDataId, out var sanuwa))
                return;

            var targetId = sanuwa.TargetId;
            var facing = targetId != 0UL && world.TryFindActor(targetId, out var target)
                ? MechanicsMath.FacingBetween(sanuwa.PosXZ, target.PosXZ)
                : sanuwa.FacingRad;

            if (targetId != world.Player.EntityId)
            {
                sink.SubmitHazard(HazardSpec.Cone(
                    sanuwa.PosXZ,
                    facing,
                    ConeRadius,
                    ConeHalfAngleRad,
                    world.NowSec,
                    world.NowSec + 1.5f,
                    ownerEntityId: sanuwa.EntityId,
                    id: actionId, actionId: actionId));
            }
            else
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = sanuwa.EntityId,
                    TargetEntityId = targetId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                    ActionOrStatusId = actionId,
                    TriggerAtSec = world.NowSec + 1.5f,
                    Severity = 4,
                    HintCode = "cleave_tankbuster"
                });
            }
        }
    }
}
