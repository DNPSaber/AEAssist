using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D04malikahsWell;

/// <summary>
/// Generated from BossModReborn CFC 656 for duty 'd04malikahs_well' (Territory 836).
/// </summary>
public sealed class D04malikahsWellEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d04malikahs_well";
    public const uint MapTerritoryId = 836u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D04malikahsWellEncounterScript()
    {
        RegisterBoss(new D043StorgeModule(), [0x267Bu]);
        RegisterBoss(new D042AmphibiousTalosModule(), [0x267Au]);
        RegisterBoss(new D041GreaterArmadilloModule(), [0x2679u]);
    }

    private sealed class D043StorgeModule : EncounterModule
    {
        public D043StorgeModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(196f, -95f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D04MalikahsWell/D043Storge.cs
            ActivatePersistentComponent(new HereticsForkBreakingWheelStreakComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15605u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15602u, HazardShape.Cross, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15607u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15601u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class HereticsForkBreakingWheelStreakComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct QueuedAoe
            {
                public bool IsDonut;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly QueuedAoe[] _queue = new QueuedAoe[8];
            private int _count;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(15609u);
                sink.RegisterOwnedActionId(15886u);
                sink.RegisterOwnedActionId(15610u);
                sink.RegisterOwnedActionId(15887u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var isDonut = cast.ActionId is 15610u or 15887u;
                var isCross = cast.ActionId is 15609u or 15886u;
                if ((!isDonut && !isCross) || _count >= _queue.Length)
                    return;

                var entry = new QueuedAoe
                {
                    IsDonut = isDonut,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f
                };

                var idx = _count++;
                while (idx > 0 && _queue[idx - 1].EndSec > entry.EndSec)
                {
                    _queue[idx] = _queue[idx - 1];
                    idx--;
                }
                _queue[idx] = entry;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId is 15609u or 15886u or 15610u or 15887u)
                    Array.Copy(_queue, 1, _queue, 0, --_count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                ref readonly var q = ref _queue[0];
                var start = MathF.Max(world.NowSec, q.EndSec - 0.35f);
                var spec = q.IsDonut
                    ? HazardSpec.Donut(q.OriginXZ, 5f, 60f, start, q.EndSec, id: 15610u, actionId: 15610u)
                    : HazardSpec.Cross(q.OriginXZ, q.FacingRad, 60f, 5f, start, q.EndSec, id: 15609u, actionId: 15609u);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class D042AmphibiousTalosModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(208f, 275f),
            19.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(208f, 255.45f), 20f, 1f),
                ArenaCutout.Rect(new Vector2(208.089f, 294.664f), 20f, 1.25f, -1.92f * (MathF.PI / 180f)),
            ]);

        public D042AmphibiousTalosModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D04MalikahsWell/D042AmphibiousTalos.cs
            ActivatePersistentComponent(new SwiftSpillRotationComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15597u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2009801u, dropActionId: 0u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15598u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new KnockbackComponent(this, 15596u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15596u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 15595u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class SwiftSpillRotationComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const float StepAngle = MathF.PI / 3f;
            private bool _active;
            private Vector2 _originXZ;
            private float _rotation;
            private float _increment;
            private float _activationSec;
            private bool _hasRotation;
            private bool _hasIncrement;
            private int _remaining;

            public override void Reset()
            {
                _active = false;
                _hasRotation = false;
                _hasIncrement = false;
                _remaining = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(156u);
                sink.RegisterOwnedHeadmarkerId(157u);
                sink.RegisterOwnedActionId(15599u);
                sink.RegisterOwnedActionId(15600u);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == 156u)
                {
                    _increment = -StepAngle;
                    _hasIncrement = true;
                    TryInit(actor.PosXZ);
                }
                else if (iconId == 157u)
                {
                    _increment = StepAngle;
                    _hasIncrement = true;
                    TryInit(actor.PosXZ);
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 15599u)
                {
                    _rotation = cast.RotationRad;
                    _activationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
                    _hasRotation = true;
                    TryInit(caster.PosXZ);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || cast.ActionId is not (15599u or 15600u))
                    return;
                _remaining--;
                if (_remaining <= 0)
                    _active = false;
                else
                {
                    _rotation = MechanicsMath.NormalizeSignedAngle(_rotation + _increment);
                    _activationSec = nowSec + 1.1f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var angVel = _increment / 1.1f;
                var spec = HazardSpec.Cone(_originXZ, _rotation, 50f, MathF.PI / 6f, world.NowSec, _activationSec, id: 15599u, actionId: 15599u, isRotating: true, angularVelocityRadPerSec: angVel, motionRefSec: world.NowSec);
                sink.SubmitHazard(in spec);
            }

            private void TryInit(Vector2 pos)
            {
                if (_hasRotation && _hasIncrement)
                {
                    _originXZ = pos;
                    _active = true;
                    _remaining = 6;
                    _hasRotation = false;
                    _hasIncrement = false;
                }
            }
        }
    }

    private sealed class D041GreaterArmadilloModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(278f, 204f),
            19.5f,
            0f,
            [ArenaCutout.Rect(new Vector2(278f, 223.594f), 20f, 1f)]);

        public D041GreaterArmadilloModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D04MalikahsWell/D041GreaterArmadillo.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2683u], priority: 10, reasonCode: "focus_pack_armadillo"));
            ActivatePersistentComponent(new RightRoundComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15929u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 15590u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15593u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15594u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 16776u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 15589u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class RightRoundComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private bool _hadLocation;
            private Vector2 _startXZ;
            private Vector2 _endXZ;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _hadLocation = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(15591u);
                sink.RegisterOwnedActionId(15592u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 15591u)
                    return;
                _hadLocation = cast.HasLocation;
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var delta = caster.PosXZ - loc;
                var len = MathF.Min(10f, delta.Length());
                var dir = delta.LengthSquared() > 1e-4f ? Vector2.Normalize(delta) : MechanicsMath.DirectionFromFacing(cast.RotationRad + MathF.PI);
                _startXZ = loc;
                _endXZ = loc + (dir * len);
                // 15592 resolves ~1.20s after 15591 begincast end (~0.90s after EventCast).
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.2f) + 1.25f;
                _active = true;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 15591u || !_active)
                    return;
                _endSec = MathF.Max(_endSec, nowSec + 1.25f);
                if (!_hadLocation && cast.HasLocation)
                {
                    var loc = cast.LocationXZ;
                    var delta = caster.PosXZ - loc;
                    var len = MathF.Min(10f, delta.Length());
                    var dir = delta.LengthSquared() > 1e-4f ? Vector2.Normalize(delta) : MechanicsMath.DirectionFromFacing(cast.RotationRad + MathF.PI);
                    _startXZ = loc;
                    _endXZ = loc + (dir * len);
                    _hadLocation = true;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 15591u && _active)
                    _endSec = MathF.Max(_endSec, nowSec + 0.95f);
                else if (cast.ActionId == 15592u)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (endSec <= world.NowSec || !_active)
                    return;
                // Wait until 15594 Falling Rocks clear (~1.1s before 15592) so exit paths are not crowded out.
                var spec = new HazardSpec
                {
                    Id = 15592u,
                    ActionId = 15592u,
                    Shape = HazardShape.Capsule,
                    Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = _startXZ,
                    SecondaryXZ = _endXZ,
                    Param1 = 9f,
                    StartSec = MathF.Max(world.NowSec, endSec - 1.1f),
                    EndSec = endSec,
                    DangerWeight = 2f,
                    TargetPartyMask = PartyBitMask.All8
                };
                sink.SubmitHazard(in spec);
            }
        }
    }
}
