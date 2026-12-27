using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Pilgrimstraverse1285;

/// <summary>
/// Generated from BossModReborn CFC 1036 for duty 'pilgrimstraverse_1285' (Territory 1285).
/// </summary>
public sealed class Pilgrimstraverse1285EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "pilgrimstraverse_1285";
    public const uint MapTerritoryId = 1285u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Pilgrimstraverse1285EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -300f), 19.5f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/DeepDungeon/PilgrimsTraverse/DD50Ogbunabali.cs
        ActivatePersistentComponent(new WindraiserArenaComponent(this));
        ActivatePersistentComponent(new QuicksandComponent(this));
        ActivatePersistentComponent(new PitAmbushComponent(this));
        ActivatePersistentComponent(new BitingWindKnockbackComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43532u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class WindraiserArenaComponent : EncounterComponent
    {
        private const uint AidWindraiser = 43537u;
        private static readonly Vector2 ArenaCenter = new(-300f, -300f);

        private bool _donutActive;
        private float _startSec;
        private float _endSec;

        public WindraiserArenaComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _donutActive = false;
            Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenter, 19.5f));
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWindraiser);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x01)
                return;

            switch (mapEffect.State)
            {
                case 0x00100004u:
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenter, 15f));
                    _donutActive = false;
                    break;
                case 0x00020001u:
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.CustomDiff(ArenaCenter, 15f, 0f, ArenaCenter, 3f));
                    _donutActive = false;
                    break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidWindraiser)
                return;

            _donutActive = true;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 0.8f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_donutActive && world.NowSec > _endSec + 1f)
                _donutActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_donutActive)
                return;

            sink.SubmitHazard(HazardSpec.Donut(ArenaCenter, 15f, 20f, _startSec, _endSec, id: AidWindraiser, actionId: AidWindraiser, dangerWeight: 2.5f));
        }
    }

    private sealed class QuicksandComponent : EncounterComponent
    {
        private const uint AidLiquefaction = 43531u;
        private const uint AidBitingWind = 43538u;
        private const uint SidBreakerOfWind = 4625u;
        private const uint SidSixFulmsUnder = 567u;

        private static readonly Vector2[] Centers =
        [
            new(-288.0f, -300.9f),
            new(-293.0f, -292.9f),
            new(-302.7f, -290.0f),
            new(-308.0f, -298.9f),
            new(-308.7f, -307.7f),
            new(-300.1f, -304.8f),
            new(-293.9f, -309.5f),
        ];

        private static readonly float[] Radii = [2.4f, 2.4f, 2.2f, 2.3f, 2.2f, 2.1f, 2.4f];

        private bool _active;
        private bool _kbImminent;
        private float _kbStartSafeSec;
        private float _kbEndSec;
        private float _sixFulmsExpireSec;
        private ulong _trackedPlayerId;

        public QuicksandComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _kbImminent = false;
            _sixFulmsExpireSec = 0f;
            _trackedPlayerId = 0UL;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidSixFulmsUnder)
                return;

            _trackedPlayerId = actor.EntityId;
            _sixFulmsExpireSec = nowSec + MathF.Max(0f, status.RemainingSec - 1f);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidSixFulmsUnder && actor.EntityId == _trackedPlayerId)
                _sixFulmsExpireSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidLiquefaction)
            {
                _active = true;
            }
            else if (cast.ActionId == AidBitingWind)
            {
                _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
                _kbStartSafeSec = _kbEndSec - 2f;
                _kbImminent = true;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBitingWind)
                _kbImminent = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_kbImminent && world.NowSec > _kbEndSec + 0.5f)
                _kbImminent = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var playerId = world.Player.EntityId;
            var sinkExpiringSoon = playerId == _trackedPlayerId
                && _sixFulmsExpireSec > 0f
                && world.NowSec >= _sixFulmsExpireSec
                && world.HasStatus(playerId, SidSixFulmsUnder);
            var playerHasBuff = world.HasStatus(playerId, SidBreakerOfWind);
            if (_kbImminent && !playerHasBuff && !sinkExpiringSoon && world.NowSec >= _kbStartSafeSec)
            {
                // Guide player into the nearest quicksand patch to anchor against BitingWind knockback.
                var bestIdx = 0;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < Centers.Length; i++)
                {
                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, Centers[i]);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = Centers[bestIdx],
                    RadiusYalms = Radii[bestIdx] * 0.8f,
                    Weight = 9f,
                    StartSec = world.NowSec,
                    EndSec = _kbEndSec,
                    DeadbandYalms = 0.5f,
                    IsMandatory = true
                });
                return;
            }

            for (var i = 0; i < Centers.Length; i++)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    Centers[i], Radii[i], world.NowSec, world.NowSec + 1.5f,
                    id: AidLiquefaction ^ (uint)(i + 1), dangerWeight: 1.5f, actionId: AidLiquefaction));
            }
        }
    }

    private sealed class BitingWindKnockbackComponent : EncounterComponent
    {
        private const uint AidBitingWind = 43538u;
        private const uint SidBreakerOfWind = 4625u;
        private const float KnockbackDistance = 20f;

        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public BitingWindKnockbackComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBitingWind);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBitingWind)
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBitingWind)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.1f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || world.HasStatus(world.Player.EntityId, SidBreakerOfWind))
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
        }
    }

    private sealed class PitAmbushComponent : EncounterComponent
    {
        private const uint AidFirst = 43534u;
        private const uint AidMid = 43535u;
        private const uint AidLast = 43536u;
        private const uint IconPitAmbush = 640u;
        private const float Radius = 5f;
        private const float IntervalSec = 2.1f;
        private const int TotalHits = 4;

        private bool _active;
        private ulong _targetId;
        private Vector2 _lastPosXZ;
        private float _nextHitSec;
        private int _hitsRemaining;

        public PitAmbushComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _hitsRemaining = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFirst);
            sink.RegisterOwnedActionId(AidMid);
            sink.RegisterOwnedActionId(AidLast);
            sink.RegisterOwnedHeadmarkerId(IconPitAmbush);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconPitAmbush || targetEntityId == 0UL)
                return;

            _active = true;
            _targetId = targetEntityId;
            _lastPosXZ = actor.PosXZ;
            _nextHitSec = nowSec + IntervalSec;
            _hitsRemaining = TotalHits;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active || cast.ActionId is not (AidFirst or AidMid or AidLast))
                return;

            _lastPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _hitsRemaining--;
            if (_hitsRemaining <= 0)
            {
                _active = false;
                _targetId = 0UL;
            }
            else
            {
                _nextHitSec = nowSec + IntervalSec;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;

            if (world.NowSec > _nextHitSec + (IntervalSec * 2f))
            {
                _active = false;
                _targetId = 0UL;
                return;
            }

            if (_targetId != 0UL && world.TryFindActor(_targetId, out var target) && !target.IsDead)
                _lastPosXZ = target.PosXZ;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var pitActionId = _hitsRemaining >= TotalHits ? AidFirst : (_hitsRemaining == 1 ? AidLast : AidMid);
            sink.SubmitHazard(HazardSpec.Circle(
                _lastPosXZ, Radius, world.NowSec, _nextHitSec,
                HazardCertainty.AllyOwnedDynamic, _targetId, AidFirst, dangerWeight: 2f, isTrailingWave: true, actionId: pitActionId));
        }
    }
}
