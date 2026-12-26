using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Pilgrimstraverse1282;

/// <summary>
/// Generated from BossModReborn CFC 1033 for duty 'pilgrimstraverse_1282' (Territory 1282).
/// </summary>
public sealed class Pilgrimstraverse1282EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "pilgrimstraverse_1282";
    public const uint MapTerritoryId = 1282u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Pilgrimstraverse1282EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -300f), 14.709f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/DeepDungeon/PilgrimsTraverse/DD20ForgivenEmulation.cs
        // Arena is a 72-gon circle approximation of radius 14.709 centered at (-300, -300).
        ActivatePersistentComponent(new BareRootPlantingBaitComponent(this));
        ActivatePersistentComponent(new BurstComponent(this));
        ActivatePersistentComponent(new WoodsEmbraceComponent(this));
        ActivatePersistentComponent(new TouchdownKnockbackComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43464u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43461u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class TouchdownKnockbackComponent : EncounterComponent
    {
        private const uint AidTouchdown = 43455u;
        private const float KnockbackDistance = 10f;

        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public TouchdownKnockbackComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTouchdown);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidTouchdown)
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 14f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTouchdown)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.1f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _originXZ,
                DistanceYalms = KnockbackDistance,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = _originXZ,
                RadiusYalms = 4f,
                Weight = 6f,
                StartSec = _startSec,
                EndSec = _endSec,
                DeadbandYalms = 0.8f,
                IsMandatory = false
            });
        }
    }

    private sealed class BurstComponent : EncounterComponent
    {
        private const uint SidTouchdown = 2056u;
        private const uint AidBurst1 = 43456u;
        private const uint AidBurst2 = 43457u;
        private const uint AidBurst3 = 43458u;
        private const uint AidBurst4 = 43459u;
        private const float Radius = 11f;
        private const int MaxEntries = 8;

        private struct Entry
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public BurstComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBurst1);
            sink.RegisterOwnedActionId(AidBurst2);
            sink.RegisterOwnedActionId(AidBurst3);
            sink.RegisterOwnedActionId(AidBurst4);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidTouchdown || _count >= MaxEntries)
                return;

            var pos = status.ExtraParam switch
            {
                0x395 => new Vector2(-293.65f, -306.365f),
                0x396 => new Vector2(-306.365f, -306.365f),
                0x397 => new Vector2(-293.365f, -293.365f),
                0x398 => new Vector2(-306.365f, -293.365f),
                _ => Vector2.Zero
            };
            if (pos == Vector2.Zero)
                return;

            var endSec = _count == 0 ? nowSec + 14.7f : _entries[_count - 1].EndSec + 1.3f;
            _entries[_count++] = new Entry
            {
                HazardId = AidBurst1 ^ (_nextSeq++ * 2654435761u),
                OriginXZ = pos,
                StartSec = nowSec,
                EndSec = endSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count > 0 && cast.ActionId is AidBurst1 or AidBurst2 or AidBurst3 or AidBurst4)
            {
                var remaining = _count - 1;
                if (remaining > 0)
                    Array.Copy(_entries, 1, _entries, 0, remaining);
                _entries[--_count] = default;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 1f)
                {
                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_entries, i + 1, _entries, i, remaining);
                    _entries[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var max = _count > 3 ? 3 : _count;
            for (var i = 0; i < max; i++)
            {
                ref readonly var e = ref _entries[i];
                var weight = i == 0 && _count > 1 ? 2.5f : 1f;
                sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, Radius, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: AidBurst1));
            }
        }
    }

    private sealed class BareRootPlantingBaitComponent : EncounterComponent
    {
        private const uint IconBait = 23u;
        private const uint AidBareRootPlanting = 43461u;
        private static readonly Vector2 ArenaCenter = new(-300f, -300f);

        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public BareRootPlantingBaitComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _targetId = 0UL;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconBait);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconBait && targetEntityId != 0UL)
            {
                _targetId = targetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + 5.2f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBareRootPlanting)
                _targetId = 0UL;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_targetId != 0UL && world.NowSec > _endSec + 1f)
                _targetId = 0UL;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_targetId == 0UL)
                return;

            if (_targetId == world.Player.EntityId)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StayOutside,
                    TargetXZ = ArenaCenter,
                    RadiusYalms = 13.5f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
                return;
            }

            if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            var id = IconBait ^ unchecked((uint)_targetId);
            sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, 6f, _startSec, _endSec, HazardCertainty.AllyOwnedDynamic, _targetId, id, dangerWeight: 2f, actionId: AidBareRootPlanting));
            sink.SubmitHazard(HazardSpec.Cross(target.PosXZ, 0f, 30f, 3f, _startSec, _endSec, HazardCertainty.AllyOwnedDynamic, _targetId, id ^ 1u, dangerWeight: 1.5f, actionId: AidBareRootPlanting));
            sink.SubmitHazard(HazardSpec.Cross(target.PosXZ, MathF.PI * 0.25f, 30f, 3f, _startSec, _endSec, HazardCertainty.AllyOwnedDynamic, _targetId, id ^ 2u, dangerWeight: 1.5f, actionId: AidBareRootPlanting));
        }
    }

    private sealed class WoodsEmbraceComponent : EncounterComponent
    {
        private const uint AidBareRootPlanting = 43461u;
        private const uint AidWoodsEmbrace = 43462u;
        private const uint SidAreaOfInfluenceUp = 1909u;
        private const float HalfWidth = 3f;

        private bool _active;
        private Vector2 _originXZ;
        private float _length;
        private float _startSec;
        private float _endSec;
        private int _numCasts;

        public WoodsEmbraceComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _length = 30f;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWoodsEmbrace);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBareRootPlanting)
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _length = 30f;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 4.4f;
            _numCasts = 0;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidAreaOfInfluenceUp)
                return;

            _active = true;
            _length = 3f + (3f * status.ExtraParam);
            if (_originXZ == Vector2.Zero)
                _originXZ = actor.PosXZ;
            _endSec = MathF.Max(_endSec, nowSec + 1.5f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidWoodsEmbrace)
                return;

            _numCasts++;
            if (_numCasts >= 30)
            {
                _active = false;
                _numCasts = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 10f)
            {
                _active = false;
                _numCasts = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var endSec = MathF.Max(_endSec, world.NowSec + 0.5f);
            sink.SubmitHazard(HazardSpec.Cross(_originXZ, 0f, _length, HalfWidth, _startSec, endSec, id: AidWoodsEmbrace, actionId: AidWoodsEmbrace, dangerWeight: 2f));
            sink.SubmitHazard(HazardSpec.Cross(_originXZ, MathF.PI * 0.25f, _length, HalfWidth, _startSec, endSec, id: AidWoodsEmbrace ^ 1u, dangerWeight: 2f, actionId: AidWoodsEmbrace));
        }
    }
}
