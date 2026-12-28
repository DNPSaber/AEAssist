using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Pilgrimstraverse1290;

/// <summary>
/// Generated from BossModReborn CFC 1041 for duty 'pilgrimstraverse_1290' (Territory 1290).
/// </summary>
public sealed class Pilgrimstraverse1290EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "pilgrimstraverse_1290";
    public const uint MapTerritoryId = 1290u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Rect(new Vector2(-600f, -300f), 20f, 15f, 0f);

    public Pilgrimstraverse1290EncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/DeepDungeon/PilgrimsTraverse/DD99EminentGrief.cs
        ActivatePersistentComponent(new AbyssalBlazeComponent(this));
        ActivatePersistentComponent(new BoundsOfSinEndComponent(this));
        ActivatePersistentComponent(new ChainsOfCondemnationComponent(this));
        ActivatePersistentComponent(new SpinelashBaitComponent(this));
        ActivatePersistentComponent(new BallOfFireBaitComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45115u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44062u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45118u, HazardShape.Rect, 60f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44083u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44073u, HazardShape.Rect, 30f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44067u, HazardShape.Rect, 30f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class ChainsOfCondemnationComponent : EncounterComponent
    {
        private const uint AidChains1 = 44064u;
        private const uint AidChains2 = 44070u;
        private const uint SidChains = 4562u;

        private bool _castActive;
        private float _castStartSec;
        private float _castEndSec;
        private bool _statusActive;
        private float _statusStartSec;
        private float _statusEndSec;

        public ChainsOfCondemnationComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _castActive = false;
            _statusActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChains1);
            sink.RegisterOwnedActionId(AidChains2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidChains1 or AidChains2)
            {
                _castActive = true;
                _castStartSec = nowSec;
                _castEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 0.1f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && status.StatusId == SidChains)
            {
                _statusActive = true;
                _statusStartSec = nowSec;
                _statusEndSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && status.StatusId == SidChains)
            {
                _statusActive = false;
                _castActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_castActive && world.NowSec > _castEndSec + 0.5f)
                _castActive = false;
            if (_statusActive && world.NowSec > _statusEndSec + 0.2f)
                _statusActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_castActive && !_statusActive)
                return;

            var startSec = _statusActive ? _statusStartSec : _castStartSec;
            var endSec = _statusActive ? _statusEndSec : _castEndSec;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Pyretic,
                OriginXZ = world.Player.PosXZ,
                StartSec = startSec,
                EndSec = endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }
    }

    private sealed class BoundsOfSinEndComponent : EncounterComponent
    {
        private const uint AidBoundsOfSinPull = 44082u;
        private const uint AidBoundsOfSinEnd = 44084u;
        private const float PillarRadius = 2.57745f;
        private static readonly Vector2 ArenaCenter = new(-600f, -300f);

        private static readonly Vector2[] PillarCenters =
        [
            new(-600f, -306.99991f),
            new(-596.50012f, -306.06201f),
            new(-593.93793f, -303.49991f),
            new(-592.99988f, -299.99991f),
            new(-593.93781f, -296.49991f),
            new(-596.50012f, -293.93771f),
            new(-600f, -293f),
            new(-603.5f, -293.93781f),
            new(-606.06219f, -296.5f),
            new(-607.00012f, -300f),
            new(-606.06219f, -303.5f),
            new(-603.5f, -306.06219f),
        ];

        private readonly ArenaCutout[] _cutouts = new ArenaCutout[12];
        private uint _activePillarMask;
        private bool _circleActive;
        private float _startSec;
        private float _endSec;

        public BoundsOfSinEndComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _activePillarMask = 0u;
            _circleActive = false;
            Module.ClearArenaModifier(10);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBoundsOfSinEnd);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBoundsOfSinPull)
            {
                _circleActive = true;
                _startSec = nowSec;
                _endSec = nowSec + 6f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBoundsOfSinEnd)
                _circleActive = false;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index > 0x0B)
                return;

            if (mapEffect.State == 0x00020001u)
            {
                _activePillarMask |= 1u << mapEffect.Index;
                ApplyPillarBounds();
            }
            else if (mapEffect.Index == 0x00 && mapEffect.State == 0x00080004u)
            {
                _activePillarMask = 0u;
                Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, BaseBounds);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_circleActive && world.NowSec > _endSec + 1f)
                _circleActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_circleActive)
                return;

            sink.SubmitHazard(HazardSpec.Circle(ArenaCenter, 8f, _startSec, _endSec, id: AidBoundsOfSinEnd, actionId: AidBoundsOfSinEnd, dangerWeight: 2.5f));
        }

        private void ApplyPillarBounds()
        {
            var count = 0;
            for (var i = 0; i < 12; i++)
            {
                if ((_activePillarMask & (1u << i)) != 0u)
                    _cutouts[count++] = ArenaCutout.Circle(PillarCenters[i], PillarRadius);
            }
            Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, BaseBounds.WithCutouts(_cutouts.AsSpan(0, count)));
        }
    }

    private sealed class SpinelashBaitComponent : EncounterComponent
    {
        private const uint IconSpinelash = 234u;
        private const uint AidSpinelash = 45118u;

        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public SpinelashBaitComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _targetId = 0UL;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconSpinelash);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconSpinelash && targetEntityId != 0UL)
            {
                _targetId = targetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + 6.3f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSpinelash)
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
                // Avoid breaking arena windows by steering bait along the east/west side strips.
                var clampedZ = Math.Clamp(world.Player.PosXZ.Y, -314f, -286f);
                var safeX = world.Player.PosXZ.X >= -600f ? -593f : -607f;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = new Vector2(safeX, clampedZ),
                    RadiusYalms = 1f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    DeadbandYalms = 0.5f,
                    IsMandatory = true
                });
                return;
            }

            if (!world.HasPrimaryBoss || !world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            var facing = MechanicsMath.FacingBetween(world.PrimaryBoss.PosXZ, target.PosXZ);
            sink.SubmitHazard(HazardSpec.Rect(
                world.PrimaryBoss.PosXZ, facing, 60f, 2f, _startSec, _endSec,
                certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: _targetId, id: IconSpinelash, actionId: AidSpinelash));
        }
    }

    private sealed class BallOfFireBaitComponent : EncounterComponent
    {
        private const uint AidVisual1 = 44068u;
        private const uint AidVisual2 = 44061u;
        private const uint AidBallOfFire = 44062u;

        private bool _active;
        private float _startSec;
        private float _endSec;

        public BallOfFireBaitComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidVisual1 or AidVisual2)
            {
                _active = true;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 0.1f;
            }
            else if (cast.ActionId == AidBallOfFire)
            {
                _active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var selfId = world.Player.EntityId;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var member = ref world.Party[i];
                if (member.IsDead || member.EntityId == selfId)
                    continue;

                sink.SubmitHazard(HazardSpec.Circle(
                    member.PosXZ, 6f, _startSec, _endSec,
                    HazardCertainty.AllyOwnedDynamic, member.EntityId,
                    AidBallOfFire ^ unchecked((uint)member.EntityId), dangerWeight: 1.5f, actionId: AidBallOfFire));
            }
        }
    }

    private sealed class AbyssalBlazeComponent : EncounterComponent
    {
        private const uint OidCrystal = 0x1EBE70u;
        private const uint AidVisualWE1 = 44074u;
        private const uint AidVisualWE2 = 44076u;
        private const uint AidVisualNS1 = 44075u;
        private const uint AidVisualNS2 = 44077u;
        private const uint AidFirst = 44079u;
        private const uint AidRest = 44080u;
        private const float Radius = 5f;
        private const float StepDistance = 4f;
        private const float IntervalSec = 1f;
        private const int MaxCrystals = 8;
        private const int MaxLines = 16;
        private static readonly Vector2 ArenaCenter = new(-600f, -300f);

        private struct Crystal
        {
            public Vector2 DirXZ;
            public Vector2 PosXZ;
        }

        private struct Line
        {
            public uint WaveId;
            public Vector2 NextPosXZ;
            public Vector2 DirXZ;
            public float FacingRad;
            public float NextHitSec;
            public int Remaining;
        }

        private readonly Crystal[] _crystals = new Crystal[MaxCrystals];
        private readonly Line[] _lines = new Line[MaxLines];
        private int _crystalCount;
        private int _lineCount;
        private Vector2 _nextDir = new(1f, 0f);
        private uint _nextSeq = 1u;

        public AbyssalBlazeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_crystals, 0, _crystalCount);
            Array.Clear(_lines, 0, _lineCount);
            _crystalCount = 0;
            _lineCount = 0;
            _nextDir = new Vector2(1f, 0f);
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFirst);
            sink.RegisterOwnedActionId(AidRest);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidCrystal || _crystalCount >= MaxCrystals)
                return;

            _crystals[_crystalCount++] = new Crystal { DirXZ = _nextDir, PosXZ = actor.PosXZ };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFirst)
                return;

            var pos = caster.PosXZ;
            var hitAt = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
            for (var i = 0; i < _crystalCount; i++)
            {
                ref readonly var c = ref _crystals[i];
                if (Vector2.DistanceSquared(c.PosXZ, pos) > 1f)
                    continue;

                var offset = c.PosXZ - ArenaCenter;
                AddLine(c.PosXZ, c.DirXZ, offset, hitAt);
                AddLine(c.PosXZ, -c.DirXZ, offset, hitAt);
                if (_lineCount >= MaxLines)
                    _crystalCount = 0;
                return;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidVisualWE1:
                case AidVisualWE2:
                    _nextDir = new Vector2(1f, 0f);
                    break;
                case AidVisualNS1:
                case AidVisualNS2:
                    _nextDir = new Vector2(0f, 1f);
                    break;
                case AidFirst:
                {
                    var pos = caster.PosXZ;
                    for (var i = _lineCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) <= 0.04f && (nowSec - _lines[i].NextHitSec) < 0.5f)
                            AdvanceOrRemove(i, pos, nowSec);
                    }
                    break;
                }
                case AidRest:
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = 0; i < _lineCount; i++)
                    {
                        if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) <= 0.04f &&
                            MathF.Abs(MechanicsMath.AngleDelta(caster.FacingRad, _lines[i].FacingRad)) <= 0.05f)
                        {
                            AdvanceOrRemove(i, pos, nowSec);
                            return;
                        }
                    }
                    break;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _lineCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].NextHitSec + (IntervalSec * 2f))
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _lineCount; i++)
            {
                ref readonly var l = ref _lines[i];
                sink.SubmitTrailingWave(new TrailingWaveSpec
                {
                    WaveId = l.WaveId,
                    OriginXZ = l.NextPosXZ,
                    DirectionXZ = l.DirXZ,
                    RadiusYalms = Radius,
                    StepDistanceYalms = StepDistance,
                    IntervalSec = IntervalSec,
                    FirstHitAtSec = l.NextHitSec,
                    RemainingSteps = l.Remaining
                });
            }
        }

        private void AddLine(Vector2 origin, Vector2 dir, Vector2 offset, float hitAt)
        {
            if (_lineCount >= MaxLines)
                return;

            var t = RayAabbDistance(offset, dir, 18.1f, 14.1f);
            var explosions = Math.Clamp(((int)t / 4) + 1, 1, 12);
            _lines[_lineCount++] = new Line
            {
                WaveId = AidFirst ^ (_nextSeq++ * 2654435761u),
                NextPosXZ = origin,
                DirXZ = dir,
                FacingRad = MechanicsMath.FacingFromDirection(dir),
                NextHitSec = hitAt,
                Remaining = explosions
            };
        }

        private void AdvanceOrRemove(int index, Vector2 pos, float nowSec)
        {
            _lines[index].Remaining--;
            if (_lines[index].Remaining <= 0)
            {
                RemoveAt(index);
            }
            else
            {
                _lines[index].NextPosXZ = pos + (_lines[index].DirXZ * StepDistance);
                _lines[index].NextHitSec = nowSec + IntervalSec;
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _lineCount - index - 1;
            if (remaining > 0)
                Array.Copy(_lines, index + 1, _lines, index, remaining);
            _lines[--_lineCount] = default;
        }

        private static float RayAabbDistance(Vector2 origin, Vector2 dir, float halfW, float halfH)
        {
            var tx = MathF.Abs(dir.X) > 1e-5f ? ((dir.X > 0f ? halfW : -halfW) - origin.X) / dir.X : float.PositiveInfinity;
            var ty = MathF.Abs(dir.Y) > 1e-5f ? ((dir.Y > 0f ? halfH : -halfH) - origin.Y) / dir.Y : float.PositiveInfinity;
            var t = MathF.Min(tx, ty);
            return t > 0f && float.IsFinite(t) ? t : 0f;
        }
    }
}
