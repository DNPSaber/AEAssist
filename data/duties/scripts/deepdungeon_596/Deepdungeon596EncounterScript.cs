using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon596;

/// <summary>
/// Generated from BossModReborn CFC 207 for duty 'deepdungeon_596' (Territory 596).
/// </summary>
public sealed class Deepdungeon596EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_596";
    public const uint MapTerritoryId = 596u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(-300f, -236f),
        24.5f,
        0f,
        [ArenaCutout.Rect(new Vector2(-298.763f, -261.119f), 20f, 1.55f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon596EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD90TheGodmother.cs
        ActivatePersistentComponent(new HypothermalCombustionForbiddenComponent(this));
        ActivatePersistentComponent(new ScaldingScoldingComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7101u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7104u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x18E8u], priority: 5));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7102u, StatusId = 0u, Severity = 5, HintCode = "massive_burst" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7105u, StatusId = 0u, Severity = 4, HintCode = "grey_bomb_burst" },
        ]));
        ActivatePersistentComponent(new SelfDestructComponent(this));
        ActivatePersistentComponent(new GiddyBombComponent(this));
    }

    /// <summary>Forbids attacking GiddyBomb (0x18EA) while boss (0x1817) is within 7.2y.</summary>
    private sealed class HypothermalCombustionForbiddenComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint BossDataId = 0x1817u;
        private const uint GiddyBombDataId = 0x18EAu;
        private const float RadiusSq = 7.2f * 7.2f;

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var bossFound = false;
            var bossPos = Vector2.Zero;
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId == BossDataId && !actor.IsDead)
                {
                    bossPos = actor.PosXZ;
                    bossFound = true;
                    break;
                }
            }

            if (!bossFound)
                return;

            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId != GiddyBombDataId || actor.IsDead)
                    continue;

                if (Vector2.DistanceSquared(bossPos, actor.PosXZ) <= RadiusSq)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = GiddyBombDataId,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = 100,
                        ReasonCode = "giddy_bomb_near_boss"
                    });
                }
            }
        }
    }

    private sealed class ScaldingScoldingComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint ScaldingActionId = 7100u;
        private const uint MassiveBurstActionId = 7102u;
        private const uint SapActionId = 7101u;
        private const float Range = 11.75f;
        private const float HalfAngleRad = 1.0471976f;

        private bool _massiveBurstActive;
        private int _sapCastCount;

        public override void Reset()
        {
            _massiveBurstActive = false;
            _sapCastCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(ScaldingActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == MassiveBurstActionId)
                _massiveBurstActive = true;
            else if (cast.ActionId == SapActionId)
                _sapCastCount++;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == MassiveBurstActionId)
                _massiveBurstActive = false;
            else if (cast.ActionId == SapActionId && _sapCastCount > 0)
                _sapCastCount--;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_massiveBurstActive || _sapCastCount > 0 || !world.HasPrimaryBoss)
                return;

            var boss = world.PrimaryBoss;
            var targetId = boss.TargetId;
            var facing = targetId != 0UL && world.TryFindActor(targetId, out var target)
                ? MechanicsMath.FacingBetween(boss.PosXZ, target.PosXZ)
                : boss.FacingRad;

            if (targetId != world.Player.EntityId)
            {
                sink.SubmitHazard(HazardSpec.Cone(
                    boss.PosXZ, facing, Range, HalfAngleRad,
                    world.NowSec, world.NowSec + 1.5f,
                    ownerEntityId: boss.EntityId, id: ScaldingActionId, actionId: ScaldingActionId));
            }
            else
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = boss.EntityId,
                    TargetEntityId = targetId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                    ActionOrStatusId = ScaldingActionId,
                    TriggerAtSec = world.NowSec + 1.5f,
                    Severity = 3,
                    HintCode = "cleave_tankbuster"
                });
            }
        }
    }

    private sealed class SelfDestructComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint LavaBombDataId = 0x18E9u;
        private const uint SelfDestructActionId = 7106u;
        private const int MaxBombs = 16;
        private const float RadiusYalms = 6.6f;

        private struct BombAoe
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly BombAoe[] _aoes = new BombAoe[MaxBombs];
        private int _count;
        private uint _nextSeq = 1u;

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(SelfDestructActionId);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != LavaBombDataId || _count >= MaxBombs)
                return;
            _aoes[_count++] = new BombAoe
            {
                HazardId = SelfDestructActionId ^ (_nextSeq++ * 2654435761u),
                OriginXZ = actor.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + 10f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == SelfDestructActionId)
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, RadiusYalms, a.StartSec, a.EndSec, id: a.HazardId, dangerWeight: 1.5f, actionId: SelfDestructActionId));
            }
        }
    }

    private sealed class GiddyBombComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint GiddyBombDataId = 0x18EAu;
        private const uint HypothermalActionId = 7104u;
        private static readonly Vector2[] BombSpawns =
        [
            new(-305f, -240f),
            new(-295f, -240f),
            new(-295f, -240f),
            new(-300f, -235f)
        ];

        private int _index;

        public override void Reset() => _index = 0;

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == HypothermalActionId)
                _index++;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!world.HasPrimaryBoss || world.PrimaryBoss.TargetId != world.Player.EntityId)
                return;

            var foundBomb = false;
            var firstDead = false;
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                if (actors[i].DataId != GiddyBombDataId)
                    continue;
                foundBomb = true;
                firstDead = actors[i].IsDead;
                break;
            }

            if (!foundBomb || !firstDead)
                return;

            var nextSpot = BombSpawns[_index & 3];
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = nextSpot,
                RadiusYalms = 2f,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 0.5f,
                StartSec = world.NowSec,
                EndSec = world.NowSec + 1f
            });
        }
    }
}
