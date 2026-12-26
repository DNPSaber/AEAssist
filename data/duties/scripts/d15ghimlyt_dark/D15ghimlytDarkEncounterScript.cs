using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D15ghimlytDark;

/// <summary>
/// Generated from BossModReborn CFC 611 for duty 'd15ghimlyt_dark' (Territory 1174).
/// </summary>
public sealed class D15ghimlytDarkEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d15ghimlyt_dark";
    public const uint MapTerritoryId = 1174u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D15ghimlytDarkEncounterScript()
    {
        RegisterBoss(new D151MarkIIIBMagitekColossusModule(), [0x25DAu]);
        RegisterBoss(new D152PrometheusModule(), [0x2515u]);
        RegisterBoss(new D0150ScholaColossusModule(), [0x2526u]);
        RegisterBoss(new D0150ScholaMarkIIColossusModule(), [0x2528u, 0x2527u]);
        RegisterBoss(new D153SoranusDuoModule(), [0x25B0u, 0x25AFu]);
    }

    private sealed class D151MarkIIIBMagitekColossusModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-180.569f, 68.523f);

        private static ArenaBoundsSpec CreateArenaBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(
                ArenaCenter,
                19.55f,
                0f,
                [
                    ArenaCutout.Rect(new Vector2(-180f, 88.3f), 20f, 1f),
                    ArenaCutout.Rect(new Vector2(-160f, 68f), 20f, 1f, 102.5f * (MathF.PI / 180f)),
                ]);

        public D151MarkIIIBMagitekColossusModule()
            : base(CreateArenaBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D15GhimlytDark/D151MarkIIIBMagitekColossus.cs
            ActivatePersistentComponent(new MagitektSlashRotationComponent(this));
            ActivatePersistentComponent(new MagitektSlashVoidzoneComponent(this));
            ActivatePersistentComponent(new StackWithCastComponent(this, 14191u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 14194u, 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 14192u, HazardShape.Rect, 43.5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 14195u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 14190u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Tracks the 6-step rotating Magitek Slash 60-degree cone sequence driven by RotateCW/CCW icons.</summary>
        private sealed class MagitektSlashRotationComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint MagitekSlashFirstId = 14196u;
            private const uint MagitekSlashRestId = 14671u;
            private const uint RotateCwIconId = 167u;
            private const uint RotateCcwIconId = 168u;
            private const float ConeRadius = 23.5f;
            private const float ConeHalfAngleRad = MathF.PI / 6f;
            private const float StepIntervalSec = 1.1f;

            private bool _hasIncrement;
            private float _incrementRad;
            private bool _hasRotation;
            private float _rotationRad;
            private float _activationSec;
            private bool _active;
            private int _remaining;

            public override void Reset()
            {
                _hasIncrement = false;
                _incrementRad = 0f;
                _hasRotation = false;
                _rotationRad = 0f;
                _activationSec = 0f;
                _active = false;
                _remaining = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(MagitekSlashFirstId);
                sink.RegisterOwnedActionId(MagitekSlashRestId);
                sink.RegisterOwnedHeadmarkerId(RotateCwIconId);
                sink.RegisterOwnedHeadmarkerId(RotateCcwIconId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == RotateCwIconId)
                {
                    _incrementRad = -MathF.PI / 3f;
                    _hasIncrement = true;
                    InitIfReady();
                }
                else if (iconId == RotateCcwIconId)
                {
                    _incrementRad = MathF.PI / 3f;
                    _hasIncrement = true;
                    InitIfReady();
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != MagitekSlashFirstId)
                    return;
                _rotationRad = cast.RotationRad;
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f) + 2.2f;
                _hasRotation = true;
                InitIfReady();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active)
                    return;
                if (cast.ActionId is MagitekSlashFirstId or MagitekSlashRestId)
                {
                    _remaining--;
                    if (_remaining <= 0)
                    {
                        _active = false;
                    }
                    else
                    {
                        _rotationRad = MechanicsMath.NormalizeSignedAngle(_rotationRad + _incrementRad);
                        _activationSec = nowSec + StepIntervalSec;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _activationSec + 6.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var angVel = _incrementRad / StepIntervalSec;
                var current = HazardSpec.Cone(
                    ArenaCenter, _rotationRad, ConeRadius, ConeHalfAngleRad,
                    MathF.Max(world.NowSec, _activationSec - 0.5f), _activationSec,
                    id: MagitekSlashFirstId, dangerWeight: 3f,
                    isRotating: true, angularVelocityRadPerSec: angVel, motionRefSec: world.NowSec, actionId: MagitekSlashFirstId);
                sink.SubmitHazard(in current);

                if (_remaining > 1)
                {
                    var nextRot = MechanicsMath.NormalizeSignedAngle(_rotationRad + _incrementRad);
                    var next = HazardSpec.Cone(
                        ArenaCenter, nextRot, ConeRadius, ConeHalfAngleRad,
                        _activationSec, _activationSec + StepIntervalSec,
                        id: MagitekSlashRestId, dangerWeight: 1.5f, actionId: MagitekSlashRestId);
                    sink.SubmitHazard(in next);
                }
            }

            private void InitIfReady()
            {
                if (!_hasRotation || !_hasIncrement)
                    return;
                _active = true;
                _remaining = 6;
                _hasRotation = false;
                _hasIncrement = false;
            }
        }

        /// <summary>Tracks lingering fire cone voidzones toggled by FireVoidzone (0x1EA1A1) EState 0x001/0x004.</summary>
        private sealed class MagitektSlashVoidzoneComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint FireVoidzoneDataId = 0x1EA1A1u;
            private const float ConeRadius = 23.5f;
            private const float ConeHalfAngleRad = MathF.PI / 6f;
            private const int MaxCones = 8;

            private readonly float[] _rotations = new float[MaxCones];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_rotations, 0, _count);
                _count = 0;
            }

            public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
            {
                if (actor.DataId != FireVoidzoneDataId)
                    return;

                var rot = actor.FacingRad;
                if (state == 0x001)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (MathF.Abs(MechanicsMath.AngleDelta(_rotations[i], rot)) < 0.01f)
                            return;
                    }
                    if (_count < MaxCones)
                        _rotations[_count++] = rot;
                }
                else if (state == 0x004)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (MathF.Abs(MechanicsMath.AngleDelta(_rotations[i], rot)) < 0.01f)
                        {
                            var remaining = _count - i - 1;
                            if (remaining > 0)
                                Array.Copy(_rotations, i + 1, _rotations, i, remaining);
                            _count--;
                            return;
                        }
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    var spec = HazardSpec.Cone(
                        ArenaCenter, _rotations[i], ConeRadius, ConeHalfAngleRad,
                        world.NowSec, world.NowSec + 10f,
                        id: FireVoidzoneDataId ^ (uint)(i + 1), dangerWeight: 2.5f);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D152PrometheusModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(134f, -35f);

        public D152PrometheusModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 37f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D15GhimlytDark/D152Prometheus.cs
            ActivatePersistentComponent(new NitrospinArenaChangeComponent(this));
            ActivatePersistentComponent(new HeatComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 13404u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 13402u, HazardShape.Cone, 47.8f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 13398u, HazardShape.Cone, 47.8f, 2.356f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 13401u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 13397u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Warns players inside the outer ring during Nitrospin and shrinks the arena bounds on EState 0x001.</summary>
        private sealed class NitrospinArenaChangeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint NitrospinActionId = 13397u;
            private bool _sawNitrospin;
            private bool _active;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _sawNitrospin = false;
                _active = false;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != NitrospinActionId || Module.CurrentBounds.HalfWidthOrRadius <= 21f)
                    return;
                _sawNitrospin = true;
                _active = true;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.5f) + 0.8f;
            }

            public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
            {
                if (state == 0x001 && _sawNitrospin)
                {
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenter, 20f));
                    _active = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var spec = HazardSpec.Donut(
                    ArenaCenter, 20f, 55f, _startSec, _endSec,
                    id: NitrospinActionId ^ 0x10000u, dangerWeight: 3f, actionId: NitrospinActionId);
                sink.SubmitHazard(in spec);
            }
        }

        /// <summary>Detects TunnelHelper (0x1EA1A1) EAnim 0x00040008 and emits the 107.8x16 Heat tunnel line.</summary>
        private sealed class HeatComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint TunnelHelperDataId = 0x1EA1A1u;
            private const uint HeatActionId = 13400u;
            private const uint TunnelEAnimState = 0x00040008u;
            private const float DegToRad = MathF.PI / 180f;

            private bool _active;
            private Vector2 _originXZ;
            private float _rotationRad;
            private float _startSec;
            private float _endSec;
            private int _numCasts;

            public override void Reset()
            {
                _active = false;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) =>
                sink.RegisterOwnedActionId(HeatActionId);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != TunnelHelperDataId)
                    return;
                var state = ((uint)param1 << 16) | param2;
                if (state != TunnelEAnimState)
                    return;

                var deg = (int)(actor.FacingRad * (180f / MathF.PI));
                Vector2 pos;
                float rotDeg;
                switch (deg)
                {
                    case -67: pos = new Vector2(188.498f, -57.598f); rotDeg = -67.482f; break;
                    case 67: pos = new Vector2(79.481f, -57.598f); rotDeg = 67.482f; break;
                    case -112: pos = new Vector2(188.498f, -12.441f); rotDeg = -112.488f; break;
                    case 112: pos = new Vector2(79.481f, -12.441f); rotDeg = 112.477f; break;
                    case -22: pos = new Vector2(156.568f, -89.528f); rotDeg = -22.487f; break;
                    case 22: pos = new Vector2(111.411f, -89.528f); rotDeg = 22.498f; break;
                    case -157: pos = new Vector2(156.568f, 19.489f); rotDeg = -157.505f; break;
                    case 157: pos = new Vector2(111.411f, 19.489f); rotDeg = 157.483f; break;
                    default: return;
                }

                _originXZ = pos;
                _rotationRad = rotDeg * DegToRad;
                _startSec = nowSec;
                _endSec = nowSec + 6.7f;
                _numCasts = 0;
                _active = true;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_active && cast.ActionId == HeatActionId && ++_numCasts >= 5)
                {
                    _active = false;
                    _numCasts = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 10.0f)
                {
                    _active = false;
                    _numCasts = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var spec = HazardSpec.Rect(
                    _originXZ, _rotationRad, 107.8f, 8f, _startSec, _endSec,
                    id: HeatActionId, dangerWeight: 3f, actionId: HeatActionId);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class D0150ScholaColossusModule : EncounterModule
    {
        public D0150ScholaColossusModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(296f, -110f), 22f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D15GhimlytDark/D150ScholaColossus.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 14965u, HazardShape.Rect, 48.2f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 14468u, 6f));
        }
    }

    private sealed class D0150ScholaMarkIIColossusModule : EncounterModule
    {
        private const uint BossDataId = 0x2528u;
        private const uint RubricatusDataId = 0x2527u;

        private bool _sawPrimary;
        private bool _sawRubricatus;

        public D0150ScholaMarkIIColossusModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(375.4f, -142.8f), 22f))
        {
            RegisterComponents();
        }

        protected override EncounterStateMachine BuildStateMachine() =>
            new EncounterStateMachineBuilder()
                .Phase("P1", p => p
                    .Timeout(1u, 0f, "Active")
                    .OnEnter(ResetSeenFlags)
                    .TransitionWhen(CheckFightComplete, 2u))
                .Phase("Done", p => p
                    .Timeout(2u, 0f, "Done")
                    .Terminal())
                .Build();

        private static void ResetSeenFlags(EncounterModule module)
        {
            var self = (D0150ScholaMarkIIColossusModule)module;
            self._sawPrimary = false;
            self._sawRubricatus = false;
        }

        private static bool CheckFightComplete(EncounterModule module, in EncounterWorldView world)
        {
            var self = (D0150ScholaMarkIIColossusModule)module;
            var primaryAlive = false;
            var rubricatusAlive = false;
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId == BossDataId)
                {
                    self._sawPrimary = true;
                    if (!actor.IsDead)
                        primaryAlive = true;
                }
                else if (actor.DataId == RubricatusDataId)
                {
                    self._sawRubricatus = true;
                    if (!actor.IsDead)
                        rubricatusAlive = true;
                }
            }

            return (self._sawPrimary || self._sawRubricatus) && !primaryAlive && !rubricatusAlive;
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D15GhimlytDark/D150ScholaMarkIIColossus.cs
            ActivatePersistentComponent(new UnbreakableCermetBladeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 14967u, HazardShape.Cone, 18.4f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 14966u, HazardShape.Rect, 43.2f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15042u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 14574u, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }

        /// <summary>Guides players inside Kan-E-Senna's Elemental Blessing shield (4.5y) until Unbreakable Cermet Blade resolves.</summary>
        private sealed class UnbreakableCermetBladeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint ElementalBlessingActionId = 14472u;
            private const uint UnbreakableCermetBladeActionId = 14470u;
            private bool _active;
            private Vector2 _shieldCenterXZ;
            private float _startSec;
            private float _endSec;

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(ElementalBlessingActionId);
                sink.RegisterOwnedActionId(UnbreakableCermetBladeActionId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ElementalBlessingActionId)
                {
                    _active = true;
                    _shieldCenterXZ = caster.PosXZ;
                    _startSec = nowSec;
                    _endSec = nowSec + 10.0f;
                }
                else if (cast.ActionId == UnbreakableCermetBladeActionId)
                {
                    _active = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _startSec + 15.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var forbid = HazardSpec.Donut(
                    _shieldCenterXZ, 4.5f, 45f, _startSec, _endSec,
                    id: UnbreakableCermetBladeActionId, dangerWeight: 5f, actionId: UnbreakableCermetBladeActionId);
                sink.SubmitHazard(in forbid);

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _shieldCenterXZ,
                    RadiusYalms = 4.0f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 10f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }
    }

    private sealed class D153SoranusDuoModule : EncounterModule
    {
        private const uint AnniaDataId = 0x25B0u;
        private const uint JuliaDataId = 0x25AFu;

        private bool _sawAnnia;
        private bool _sawJulia;

        public D153SoranusDuoModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(371f, -265f), 19.5f))
        {
            RegisterComponents();
        }

        protected override EncounterStateMachine BuildStateMachine() =>
            new EncounterStateMachineBuilder()
                .Phase("P1", p => p
                    .Timeout(1u, 0f, "Active")
                    .OnEnter(ResetSeenFlags)
                    .TransitionWhen(CheckFightComplete, 2u))
                .Phase("Done", p => p
                    .Timeout(2u, 0f, "Done")
                    .Terminal())
                .Build();

        private static void ResetSeenFlags(EncounterModule module)
        {
            var self = (D153SoranusDuoModule)module;
            self._sawAnnia = false;
            self._sawJulia = false;
        }

        private static bool CheckFightComplete(EncounterModule module, in EncounterWorldView world)
        {
            var self = (D153SoranusDuoModule)module;
            var anniaAlive = false;
            var juliaAlive = false;
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId == AnniaDataId)
                {
                    self._sawAnnia = true;
                    if (!actor.IsDead)
                        anniaAlive = true;
                }
                else if (actor.DataId == JuliaDataId)
                {
                    self._sawJulia = true;
                    if (!actor.IsDead)
                        juliaAlive = true;
                }
            }

            return (self._sawAnnia || self._sawJulia) && !anniaAlive && !juliaAlive;
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D15GhimlytDark/D153SoranusDuo.cs
            // CrossbonesKB (15488): KnockbackComponent feeds the radial 15y KnockbackPreImage into the solver,
            // which automatically evaluates landing safety against Bombardment (14097) and arena bounds.
            ActivatePersistentComponent(new CrossbonesKBComponent(this));
            ActivatePersistentComponent(new CeruleumTanksComponent(this));
            ActivatePersistentComponent(new CrosshatchComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 14108u, 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 14126u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 14098u, HazardShape.Circle, 6.6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 14729u, HazardShape.Rect, 26f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 14131u, HazardShape.Rect, 41f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 14124u, HazardShape.Rect, 45.6f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 2f, actionId: 15488u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 14097u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 14120u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 14119u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 14123u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 14122u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 14121u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 14129u, StatusId = 0u, Severity = 5, HintCode = "enrage" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 14130u, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }

        /// <summary>Submits the radial 15y knockback from Crossbones (15488) while BaitAwayComponent handles the charge line.</summary>
        private sealed class CrossbonesKBComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly KnockbackComponent _inner = new(module, 15488u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false);

            public override void Reset() => _inner.Reset();
            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
            public override void Update(in EncounterWorldView world) => _inner.Update(in world);
            public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
        }

        /// <summary>Queues Roundhouse and the 8 ordered Ceruleum Tank explosions starting when the first tank spawns.</summary>
        private sealed class CeruleumTanksComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint CeruleumTankDataId = 0x25B2u;
            private const uint RoundhouseActionId = 14104u;
            private const uint BurstActionId = 14106u;
            private const int MaxEntries = 9;

            private static readonly Vector2 RoundhouseOrigin = new(370.992f, -265.034f);
            private static readonly Vector2[] TankOrigins =
            [
                new(370.992f, -277.028f),
                new(362.514f, -273.49f),
                new(379.485f, -273.49f),
                new(358.999f, -265.034f),
                new(382.986f, -265.034f),
                new(379.485f, -256.52f),
                new(362.514f, -256.52f),
                new(370.992f, -253.01f),
            ];
            private static readonly float[] TankDelaysSec = [5.8f, 8.3f, 8.3f, 10.7f, 10.7f, 13.2f, 13.2f, 15.7f];

            private struct TankEntry
            {
                public Vector2 OriginXZ;
                public float RadiusYalms;
                public float StartSec;
                public float EndSec;
                public uint HazardId;
            }

            private readonly TankEntry[] _entries = new TankEntry[MaxEntries];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(RoundhouseActionId);
                sink.RegisterOwnedActionId(BurstActionId);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (_count != 0 || actor.DataId != CeruleumTankDataId)
                    return;

                _entries[_count++] = new TankEntry
                {
                    OriginXZ = RoundhouseOrigin,
                    RadiusYalms = 6.6f,
                    StartSec = nowSec,
                    EndSec = nowSec + 3.1f,
                    HazardId = RoundhouseActionId
                };

                for (var i = 0; i < TankOrigins.Length; i++)
                {
                    _entries[_count++] = new TankEntry
                    {
                        OriginXZ = TankOrigins[i],
                        RadiusYalms = 11f,
                        StartSec = nowSec,
                        EndSec = nowSec + TankDelaysSec[i],
                        HazardId = BurstActionId ^ (uint)(i + 1)
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is RoundhouseActionId or BurstActionId)
                {
                    var remaining = _count - 1;
                    if (remaining > 0)
                        Array.Copy(_entries, 1, _entries, 0, remaining);
                    _entries[--_count] = default;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count > 0 && world.NowSec > _entries[_count - 1].EndSec + 5.0f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                // Hide the last tank while Roundhouse is still queued, matching BMR ActiveAOEs.
                var max = _count == 9 ? 8 : _count;
                var maxDanger = _count > 2 ? (_count == 9 ? 4 : _count == 8 ? 3 : 2) : 0;

                for (var i = 0; i < max; i++)
                {
                    ref readonly var entry = ref _entries[i];
                    var weight = i < maxDanger ? 3f : 1.5f;
                    var spec = HazardSpec.Circle(
                        entry.OriginXZ, entry.RadiusYalms, entry.StartSec, entry.EndSec,
                        id: entry.HazardId, dangerWeight: weight);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        /// <summary>Queues Crosshatch line telegraphs and pops them FIFO as Crosshatch (14114) resolves.</summary>
        private sealed class CrosshatchComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint CrosshatchActionId = 14114u;
            private const int MaxEntries = 8;

            private struct HatchEntry
            {
                public Vector2 OriginXZ;
                public float RotationRad;
                public float StartSec;
                public float EndSec;
                public uint HazardId;
            }

            private readonly HatchEntry[] _entries = new HatchEntry[MaxEntries];
            private int _count;
            private uint _seq = 1u;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(14411u);
                sink.RegisterOwnedActionId(14412u);
                sink.RegisterOwnedActionId(14413u);
                sink.RegisterOwnedActionId(14115u);
                sink.RegisterOwnedActionId(14116u);
                sink.RegisterOwnedActionId(14697u);
                sink.RegisterOwnedActionId(14698u);
                sink.RegisterOwnedActionId(14699u);
                sink.RegisterOwnedActionId(CrosshatchActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count >= MaxEntries)
                    return;

                switch (cast.ActionId)
                {
                    case 14411u:
                    case 14412u:
                    case 14413u:
                    case 14115u:
                    case 14116u:
                    case 14697u:
                    case 14698u:
                    case 14699u:
                        var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f;
                        var activation = _count == 0 ? baseEnd + 2.1f : _entries[0].EndSec + (_count * 0.5f);
                        _entries[_count++] = new HatchEntry
                        {
                            OriginXZ = origin,
                            RotationRad = cast.RotationRad,
                            StartSec = MathF.Max(nowSec, activation - 0.5f),
                            EndSec = activation,
                            HazardId = CrosshatchActionId ^ (_seq++ * 2654435761u)
                        };
                        break;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId == CrosshatchActionId)
                    PopFirst();
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _entries[0].EndSec + 5.0f)
                    PopFirst();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var entry = ref _entries[i];
                    var weight = (_count > 1 && i == 0) ? 3f : 1.5f;
                    var spec = HazardSpec.Rect(
                        entry.OriginXZ, entry.RotationRad, 40.5f, 2f, entry.StartSec, entry.EndSec,
                        id: entry.HazardId, dangerWeight: weight, actionId: CrosshatchActionId);
                    sink.SubmitHazard(in spec);
                }
            }

            private void PopFirst()
            {
                var remaining = _count - 1;
                if (remaining > 0)
                    Array.Copy(_entries, 1, _entries, 0, remaining);
                _entries[--_count] = default;
            }
        }
    }
}
