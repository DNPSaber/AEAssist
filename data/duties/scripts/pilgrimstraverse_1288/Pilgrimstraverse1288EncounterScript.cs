using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Pilgrimstraverse1288;

/// <summary>
/// Generated from BossModReborn CFC 1039 for duty 'pilgrimstraverse_1288' (Territory 1288).
/// </summary>
public sealed class Pilgrimstraverse1288EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "pilgrimstraverse_1288";
    public const uint MapTerritoryId = 1288u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Pilgrimstraverse1288EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-600f, -300f), 19.5f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/DeepDungeon/PilgrimsTraverse/DD80ForgivenProfanity.cs
        // Arena is a 40-gon circle approximation of radius 19.5 centered at (-600, -300).
        ActivatePersistentComponent(new NowhereToRunComponent(this));
        ActivatePersistentComponent(new StalkingStaticShockComponent(this));
        ActivatePersistentComponent(new ProfaneWaulShadowOfDeathComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43472u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43468u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class StalkingStaticShockComponent : EncounterComponent
    {
        private const uint OidBallOfLevin = 0x485Eu;
        private const uint TetherLightning = 21u;
        private const uint AidStalkingStatic = 43795u;
        private const uint AidStaticShock = 44060u;
        private const int MaxEdges = 12;
        private const int MaxAoes = 12;

        private struct Edge
        {
            public ulong SourceId;
            public ulong TargetId;
        }

        private struct AoeEntry
        {
            public uint HazardId;
            public bool IsCircle;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float StartSec;
            public float EndSec;
        }

        private readonly Edge[] _edges = new Edge[MaxEdges];
        private readonly AoeEntry[] _aoes = new AoeEntry[MaxAoes];
        private int _edgeCount;
        private int _aoeCount;
        private int _orbCount;
        private float _spawnTimeSec;
        private bool _hasSpawnTime;
        private bool _pendingBuild;
        private uint _nextSeq = 1u;

        public StalkingStaticShockComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_edges, 0, _edgeCount);
            Array.Clear(_aoes, 0, _aoeCount);
            _edgeCount = 0;
            _aoeCount = 0;
            _orbCount = 0;
            _spawnTimeSec = 0f;
            _hasSpawnTime = false;
            _pendingBuild = false;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidStalkingStatic);
            sink.RegisterOwnedActionId(AidStaticShock);
            sink.RegisterOwnedTetherId(TetherLightning);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidBallOfLevin)
                return;

            _orbCount++;
            if (_orbCount == 9)
            {
                _spawnTimeSec = nowSec;
                _hasSpawnTime = true;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherLightning || _edgeCount >= MaxEdges)
                return;

            for (var i = 0; i < _edgeCount; i++)
            {
                if (_edges[i].SourceId == source.EntityId)
                {
                    _edges[i].TargetId = tether.TargetEntityId;
                    return;
                }
            }

            _edges[_edgeCount++] = new Edge { SourceId = source.EntityId, TargetId = tether.TargetEntityId };
            if (_edgeCount >= 8)
                _pendingBuild = true;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_aoeCount > 0 && cast.ActionId is AidStalkingStatic or AidStaticShock)
            {
                var remaining = _aoeCount - 1;
                if (remaining > 0)
                    Array.Copy(_aoes, 1, _aoes, 0, remaining);
                _aoes[--_aoeCount] = default;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pendingBuild)
            {
                _pendingBuild = false;
                BuildChain(in world);
            }

            for (var i = _aoeCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1.5f)
                {
                    var remaining = _aoeCount - i - 1;
                    if (remaining > 0)
                        Array.Copy(_aoes, i + 1, _aoes, i, remaining);
                    _aoes[--_aoeCount] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var e = ref _aoes[i];
                var weight = i == 0 && _aoeCount > 1 ? 2.5f : 1.5f;
                var spec = e.IsCircle
                    ? HazardSpec.Circle(e.OriginXZ, 30f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: AidStaticShock)
                    : HazardSpec.Rect(e.OriginXZ, e.FacingRad, e.Length, 2f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: AidStalkingStatic);
                sink.SubmitHazard(in spec);
            }
        }

        private void BuildChain(in EncounterWorldView world)
        {
            var startId = 0UL;
            for (var i = 0; i < _edgeCount; i++)
            {
                var src = _edges[i].SourceId;
                var isTarget = false;
                for (var j = 0; j < _edgeCount; j++)
                {
                    if (_edges[j].TargetId == src)
                    {
                        isTarget = true;
                        break;
                    }
                }
                if (!isTarget)
                {
                    startId = src;
                    break;
                }
            }

            if (startId == 0UL || !world.TryFindActor(startId, out var curr))
                return;

            var baseTime = _hasSpawnTime ? _spawnTimeSec : world.NowSec;
            _aoeCount = 0;
            for (var step = 0; step < 8 && _aoeCount < MaxAoes; step++)
            {
                var nextId = 0UL;
                for (var i = 0; i < _edgeCount; i++)
                {
                    if (_edges[i].SourceId == curr.EntityId)
                    {
                        nextId = _edges[i].TargetId;
                        break;
                    }
                }
                if (nextId == 0UL || !world.TryFindActor(nextId, out var next))
                    break;

                var delta = next.PosXZ - curr.PosXZ;
                var len = delta.Length();
                var facing = MechanicsMath.FacingFromDirection(delta);
                _aoes[_aoeCount++] = new AoeEntry
                {
                    HazardId = AidStalkingStatic ^ (_nextSeq++ * 2654435761u),
                    IsCircle = false,
                    OriginXZ = curr.PosXZ,
                    FacingRad = facing,
                    Length = len,
                    StartSec = world.NowSec,
                    EndSec = baseTime + 7.5f + (0.4f * step)
                };
                curr = next;
            }

            if (_aoeCount > 0 && _aoeCount < MaxAoes)
            {
                _aoes[_aoeCount++] = new AoeEntry
                {
                    HazardId = AidStaticShock ^ (_nextSeq++ * 2654435761u),
                    IsCircle = true,
                    OriginXZ = curr.PosXZ,
                    StartSec = world.NowSec,
                    EndSec = baseTime + 11.7f
                };
            }

            _edgeCount = 0;
            _orbCount = 0;
            _hasSpawnTime = false;
        }
    }

    private sealed class ProfaneWaulShadowOfDeathComponent : EncounterComponent
    {
        private const uint AidProfaneWaul = 43473u;
        private const uint SidShadowOfDeath = 4518u;

        private bool _active;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _startSec;
        private float _endSec;

        public ProfaneWaulShadowOfDeathComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidProfaneWaul);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidProfaneWaul)
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _facingRad = cast.RotationRad;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidProfaneWaul)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var doomed = world.HasStatus(world.Player.EntityId, SidShadowOfDeath);
            if (!doomed)
            {
                sink.SubmitHazard(HazardSpec.Cone(_originXZ, _facingRad, 40f, MathF.PI * 0.5f, _startSec, _endSec, id: AidProfaneWaul, actionId: AidProfaneWaul, dangerWeight: 2.5f));
                return;
            }

            // Players afflicted with Shadow of Death must get hit by ProfaneWaul to cleanse it.
            var safeIntoCone = _originXZ + (MechanicsMath.DirectionFromFacing(_facingRad) * 8f);
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = safeIntoCone,
                RadiusYalms = 5f,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 9f,
                StartSec = _startSec,
                EndSec = _endSec,
                DeadbandYalms = 1f,
                IsMandatory = true
            });
        }
    }

    private sealed class NowhereToRunComponent : EncounterComponent
    {
        private const uint SidNowhereToRun = 4519u;

        public NowhereToRunComponent(EncounterModule module) : base(module) { }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!world.TryGetStatus(world.Player.EntityId, SidNowhereToRun, out var status))
                return;

            var stacks = status.ExtraParam > 0 ? status.ExtraParam : status.Stacks;
            if (stacks >= 6)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Acceleration,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + MathF.Max(0.5f, status.RemainingSec),
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    ExtraParam = stacks
                });
            }
            else if (stacks > 4)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = world.Player.EntityId,
                    ActionOrStatusId = SidNowhereToRun,
                    TriggerAtSec = world.NowSec + MathF.Max(0.5f, status.RemainingSec),
                    Severity = 4,
                    HintCode = "minimize_movement"
                });
            }
        }
    }
}
