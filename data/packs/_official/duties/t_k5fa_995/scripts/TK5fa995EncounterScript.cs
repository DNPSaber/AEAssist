using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TK5fa995;

/// <summary>
/// Generated from BossModReborn CFC 790 for duty 't_k5fa_995' (Territory 995).
/// </summary>
public sealed class TK5fa995EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t_k5fa_995";
    public const uint MapTerritoryId = 995u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public TK5fa995EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Endwalker/Trial/T02Hydaelyn/T02Hydaelyn.cs
        ActivatePersistentComponent(new ExodusComponent(this));
        ActivatePersistentComponent(new WeaponTrackerComponent(this));
        ActivatePersistentComponent(new LightwaveComponent(this));
        ActivatePersistentComponent(new EchoesComponent(this));
        ActivatePersistentComponent(new ParhelicCircleComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26060u, HazardShape.Rect, 45f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.785f, actionId: 26069u, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 27738u, 5f, suppressHeadmarkerId: 96u, defaultDurationSec: 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 27737u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 161u, defaultDurationSec: 5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26063u, HazardShape.Rect, 45f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26062u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 5.2f));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 4f, actionId: 26070u, iconId: 259u, defaultDurationSec: 5f));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 26069u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 26060u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 26064u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 26072u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 26071u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }

    private sealed class ExodusComponent(EncounterModule module) : EncounterComponent(module)
    {
        private int _crystalsDestroyed;
        private float _activationSec;

        public override void Reset()
        {
            _crystalsDestroyed = 0;
            _activationSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(26066u);

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == 0x34ECu && ++_crystalsDestroyed == 6)
                _activationSec = nowSec + 7.2f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 26066u)
                _activationSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_activationSec > 0f && world.NowSec <= _activationSec + 0.5f)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = 26066u,
                    TriggerAtSec = _activationSec,
                    Severity = 4,
                    HintCode = "exodus_raidwide"
                });
            }
        }
    }

    private sealed class WeaponTrackerComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint OidHydaelyn = 0x34EAu;
        private const uint SidWeaponSwitch = 2273u;
        private const uint SidMantleSword = 2876u;
        private const uint SidMantleMage = 2877u;
        private const uint SidMantleDancer = 2878u;

        private enum ShapeKind : byte { None, Circle, Donut, Cross }
        private ShapeKind _shape;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _endSec;
        private float _timeoutSec;

        public override void Reset()
        {
            _shape = ShapeKind.None;
            _timeoutSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(26255u);
            sink.RegisterOwnedActionId(26055u);
            sink.RegisterOwnedActionId(26056u);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidWeaponSwitch)
            {
                if (actor.DataId != 0u && actor.DataId != OidHydaelyn)
                    return;
                if (status.ExtraParam == 0x1B4)
                    _shape = ShapeKind.Circle;
                else if (status.ExtraParam == 0x1B5)
                    _shape = ShapeKind.Donut;
                else
                    return;

                _originXZ = Module.CurrentBounds.CenterXZ;
                _facingRad = 0f;
                _endSec = nowSec + 6.0f;
                _timeoutSec = _endSec + 2.5f;
                return;
            }

            // Explicit stance buffs (2876/2877/2878) fire strictly on Hydaelyn (0x34EA) ~2.4s after 2273;
            // guard by OidHydaelyn so Echoes (0x34EB) applying 2876 on pull never false-trigger Cross.
            if (actor.DataId != OidHydaelyn)
                return;

            if (status.StatusId == SidMantleSword)
            {
                _shape = ShapeKind.Cross;
                _originXZ = actor.PosXZ;
                _facingRad = actor.FacingRad;
                _endSec = nowSec + 5.0f;
                _timeoutSec = _endSec + 2.5f;
            }
            else if (status.StatusId == SidMantleMage)
            {
                _shape = ShapeKind.Circle;
                _originXZ = Module.CurrentBounds.CenterXZ;
                _facingRad = 0f;
                _endSec = nowSec + 4.2f;
                _timeoutSec = _endSec + 2.5f;
            }
            else if (status.StatusId == SidMantleDancer)
            {
                _shape = ShapeKind.Donut;
                _originXZ = Module.CurrentBounds.CenterXZ;
                _facingRad = 0f;
                _endSec = nowSec + 4.2f;
                _timeoutSec = _endSec + 2.5f;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidWeaponSwitch)
                return;
            if (actor.DataId != 0u && actor.DataId != OidHydaelyn)
                return;
            _shape = ShapeKind.Cross;
            _originXZ = actor.PosXZ;
            _facingRad = actor.FacingRad;
            _endSec = nowSec + 6.9f;
            _timeoutSec = _endSec + 2.5f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (26255u or 26055u or 26056u))
                return;
            _shape = cast.ActionId switch
            {
                26055u => ShapeKind.Circle,
                26056u => ShapeKind.Donut,
                _ => ShapeKind.Cross
            };
            _originXZ = cast.HasLocation ? cast.LocationXZ : (cast.ActionId == 26255u ? caster.PosXZ : Module.CurrentBounds.CenterXZ);
            _facingRad = cast.ActionId == 26255u ? cast.RotationRad : 0f;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 0.5f;
            _timeoutSec = _endSec + 2.5f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 26255u or 26055u or 26056u)
                _shape = ShapeKind.None;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_shape != ShapeKind.None && world.NowSec > _timeoutSec)
                _shape = ShapeKind.None;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_shape == ShapeKind.None)
                return;
            var endSec = MathF.Max(_endSec, world.NowSec + 0.25f);
            var start = MathF.Max(world.NowSec, endSec - 0.35f);
            var spec = _shape switch
            {
                ShapeKind.Circle => HazardSpec.Circle(_originXZ, 10f, start, endSec, id: 26055u, actionId: 26055u),
                ShapeKind.Donut => HazardSpec.Donut(_originXZ, 5f, 40f, start, endSec, id: 26056u, actionId: 26056u),
                _ => HazardSpec.Cross(_originXZ, _facingRad, 40f, 5f, start, endSec, id: 26255u, actionId: 26255u)
            };
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class LightwaveComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float WaveSpeedYalmsPerSec = 3.08f;
        private const float ActiveIdleTimeoutSec = 1.5f;

        private struct WaveEntry
        {
            public ulong EntityId;
            public float LastCastSec;
            public uint HazardId;
        }

        private readonly WaveEntry[] _waves = new WaveEntry[8];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_waves, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(26058u);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 26058u || caster.EntityId == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_waves[i].EntityId == caster.EntityId)
                {
                    _waves[i].LastCastSec = nowSec;
                    return;
                }
            }
            if (_count < _waves.Length)
            {
                var hazardId = 0x26058000u ^ unchecked((uint)caster.EntityId) ^ unchecked((uint)(caster.EntityId >> 32));
                if (hazardId == 0u)
                    hazardId = 0x26058001u;
                _waves[_count++] = new WaveEntry
                {
                    EntityId = caster.EntityId,
                    LastCastSec = nowSec,
                    HazardId = hazardId
                };
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_waves[i].EntityId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec - _waves[i].LastCastSec > ActiveIdleTimeoutSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var center = Module.CurrentBounds.CenterXZ;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var entry = ref _waves[i];
                if (!world.TryFindActor(entry.EntityId, out var w) || w.IsDead)
                    continue;

                var dir = MechanicsMath.DirectionFromFacing(w.FacingRad);
                var progressAlong = Vector2.Dot(w.PosXZ - center, dir);
                if (progressAlong > 32.5f)
                    continue;

                var movingSpec = HazardSpec.Rect(
                    w.PosXZ, w.FacingRad, 16f, 8f, world.NowSec, world.NowSec + 1.1f,
                    backLengthYalms: 12f, ownerEntityId: w.EntityId, id: entry.HazardId, actionId: 26058u) with
                {
                    IsMovingOrRotating = true,
                    MotionRefSec = world.NowSec,
                    LinearVelocity = dir * WaveSpeedYalmsPerSec
                };
                sink.SubmitHazard(in movingSpec);

                if (progressAlong <= 15f)
                {
                    var laneOrigin = w.PosXZ + (dir * 16f);
                    var futureSpec = HazardSpec.Rect(
                        laneOrigin, w.FacingRad, 28f, 8f, world.NowSec + 0.5f, world.NowSec + 6.5f,
                        backLengthYalms: 0f, ownerEntityId: w.EntityId, id: entry.HazardId ^ 0x10000000u, actionId: 26058u);
                    sink.SubmitFutureHazard(in futureSpec);
                }
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_waves, index + 1, _waves, index, rem);
            _waves[--_count] = default;
        }
    }

    private sealed class EchoesComponent(EncounterModule module) : EncounterComponent(module)
    {
        private ulong _targetId;
        private int _numCasts;
        private float _endSec;

        public override void Reset()
        {
            _targetId = 0UL;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(305u);
            sink.RegisterOwnedActionId(26065u);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != 305u)
                return;
            _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _numCasts = 0;
            _endSec = nowSec + 5f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 26065u && _targetId != 0UL)
            {
                if (++_numCasts >= 5)
                {
                    _targetId = 0UL;
                    _numCasts = 0;
                }
                else
                {
                    _endSec = nowSec + 1.1f;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_targetId != 0UL && world.NowSec > _endSec + 3.0f)
            {
                _targetId = 0UL;
                _numCasts = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_targetId == 0UL)
                return;

            var isSelfTarget = _targetId == world.Player.EntityId;
            EncounterActor target = default;
            if (isSelfTarget)
            {
                if (world.Player.IsDead)
                    return;
            }
            else if (!world.TryFindActor(_targetId, out target) || target.IsDead)
            {
                return;
            }

            var triggerAtSec = MathF.Max(world.NowSec + 0.1f, _endSec);
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.PersonalDamage,
                TargetEntityId = _targetId,
                TargetPartyMask = PartyBitMask.All8,
                ActionOrStatusId = 26065u,
                TriggerAtSec = triggerAtSec,
                Severity = 4,
                HintCode = "echoes_stack"
            });

            if (isSelfTarget)
            {
                if (StackGatherHelper.TryResolveSelfGatherTarget(
                        in world,
                        6f,
                        default,
                        default,
                        out var gatherCenter,
                        out var gatherRadius))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = gatherCenter,
                        RadiusYalms = gatherRadius,
                        TargetEntityId = 0UL,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = MathF.Max(world.NowSec + 0.5f, _endSec),
                        IsMandatory = true
                    });
                }
                return;
            }

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = target.PosXZ,
                RadiusYalms = 5.5f,
                TargetEntityId = target.EntityId,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 5f,
                StartSec = world.NowSec,
                EndSec = MathF.Max(world.NowSec + 0.5f, _endSec),
                IsMandatory = true
            });
        }
    }

    private sealed class ParhelicCircleComponent(EncounterModule module) : EncounterComponent(module)
    {
        private readonly Vector2[] _centers = new Vector2[16];
        private int _count;
        private float _endSec;

        public override void Reset() => _count = 0;
        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(26061u);

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId is not (0x1EB24Cu or 0x1EB24Du))
                return;

            var c = Module.CurrentBounds.CenterXZ;
            var dir = MechanicsMath.DirectionFromFacing(actor.FacingRad);
            _endSec = nowSec + 7.6f;

            if (actor.DataId == 0x1EB24Cu)
            {
                if (_count < _centers.Length)
                    _centers[_count++] = c;
                var start = dir * 17f;
                for (var i = 1; i < 7 && _count < _centers.Length; i++)
                {
                    var rad = i * (MathF.PI / 3f);
                    var s = MathF.Sin(rad);
                    var co = MathF.Cos(rad);
                    _centers[_count++] = c + new Vector2((start.X * co) - (start.Y * s), (start.X * s) + (start.Y * co));
                }
            }
            else
            {
                var start = dir * 8f;
                for (var i = 1; i < 4 && _count < _centers.Length; i++)
                {
                    var rad = (-60f + (i * 120f)) * (MathF.PI / 180f);
                    var s = MathF.Sin(rad);
                    var co = MathF.Cos(rad);
                    _centers[_count++] = c + new Vector2((start.X * co) - (start.Y * s), (start.X * s) + (start.Y * co));
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 26061u)
                _count = 0;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_count > 0 && world.NowSec > _endSec + 2.0f)
                _count = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var endSec = MathF.Max(_endSec, world.NowSec + 0.25f);
            var start = MathF.Max(world.NowSec, endSec - 0.35f);
            for (var i = 0; i < _count; i++)
            {
                var spec = HazardSpec.Circle(_centers[i], 6f, start, endSec, id: 0x26061000u + (uint)i, actionId: 26061u);
                sink.SubmitHazard(in spec);
            }
        }
    }
}
