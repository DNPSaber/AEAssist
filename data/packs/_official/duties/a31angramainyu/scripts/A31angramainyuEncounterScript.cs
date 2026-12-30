using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A31angramainyu;

/// <summary>
/// Generated from BossModReborn CFC 111 for duty 'a31angramainyu' (Territory 151),
/// with custom BossMod mechanics implemented using zero-allocation EncounterComponent subclasses.
/// </summary>
public sealed class A31angramainyuEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a31angramainyu";
    public const uint MapTerritoryId = 151u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A31angramainyuEncounterScript()
    {
        RegisterBoss(new A32FiveheadedDragonModule(), [0xDFCu]);
        RegisterBoss(new A31AngraMainyuModule(), [0xE00u]);
        RegisterBoss(new A33CerberusModule(), [0xDF6u]);
        RegisterBoss(new A34CloudofDarknessModule(), [0xCFAu]);
        RegisterBoss(new A31GarmModule(), [0xD9Cu]);
        RegisterBoss(new A33QueenScyllaModule(), [0xDA0u, 0xDA1u, 0xDA2u, 0xDA3u, 0xE73u, 0xE74u]);
        RegisterBoss(new A35AtomosModule(), [0xDA4u]);
    }

    private sealed class A32FiveheadedDragonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A32FiveheadedDragonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(200f, 180f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A32FiveheadedDragon/A32FiveheadedDragon.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(200f, 180f), 30f));
            b.StayMoveStatus(639u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(3286u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3288u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3284u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3285u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3295u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3282u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3294u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3289u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 12f, entityDataId: 2004779u, dropActionId: 3286u, despawnEventState: 7));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xDFFu, 0xE17u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xDFDu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xE16u, 0xE13u, 0xE15u, 0xE14u], priority: 10));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 20f, 0f, actionId: 3283u, iconId: 46u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new CleaveComponent(this, 3355u, HazardShape.Cone, 14f, 1.047f, activeOnlyDuringCast: false));
            ActivatePersistentComponent(new StackWithIconComponent(this, 318u, 3287u, 6f, durationSec: 6f));
        }
    }

    private sealed class A31AngraMainyuModule : EncounterModule
    {
        public A31AngraMainyuModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-147f, 297f), 30f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Alliance/A31AngraMainyu/A31AngraMainyu.cs
            ActivatePersistentComponent(new DoomPadsComponent(this));
            ActivatePersistentComponent(new RouletteComponent(this));
            ActivatePersistentComponent(new PlayerCountCircleComponent(this, iconId: 44u, resolveActionId: 3276u, requireMultipleOf: 2));
            ActivatePersistentComponent(new PlayerCountCircleComponent(this, iconId: 45u, resolveActionId: 3278u, requireMultipleOf: 3));
            ActivatePersistentComponent(new BrandsComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xE02u, 0xE01u, 0xE4Eu], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 3280u, HazardShape.Rect, 63.2f, 4f, activeOnlyDuringCast: false));
            ActivatePersistentComponent(new Gaze(this, 3499u, invertLookAt: false));
            ActivatePersistentComponent(new Gaze(this, 3281u, invertLookAt: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 1118u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3358u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3272u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class BrandsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint DoubleVisionActionId = 3272u;
            private const uint SullenGazeActionId = 3273u;
            private const uint IrefulGazeActionId = 3274u;
            private const uint BrandOfTheSullenStatusId = 636u;
            private const uint BrandOfTheIrefulStatusId = 637u;
            private const float ConeRadius = 40f;
            private const float ConeHalfAngleRad = MathF.PI * 0.5f;

            private bool _active;
            private Vector2 _originXZ;
            private float _rotationRad;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _originXZ = Vector2.Zero;
                _rotationRad = 0f;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(SullenGazeActionId);
                sink.RegisterOwnedActionId(IrefulGazeActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != DoubleVisionActionId)
                    return;

                _active = true;
                _originXZ = caster.PosXZ;
                _rotationRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is SullenGazeActionId or IrefulGazeActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var endSec = MathF.Max(_endSec, world.NowSec + 0.25f);
                if (world.HasStatus(world.Player.EntityId, BrandOfTheSullenStatusId))
                {
                    sink.SubmitHazard(HazardSpec.Cone(
                        _originXZ,
                        _rotationRad,
                        ConeRadius,
                        ConeHalfAngleRad,
                        _startSec,
                        endSec,
                        id: SullenGazeActionId,
                        dangerWeight: 4f, actionId: SullenGazeActionId));
                }

                if (world.HasStatus(world.Player.EntityId, BrandOfTheIrefulStatusId))
                {
                    sink.SubmitHazard(HazardSpec.Cone(
                        _originXZ,
                        MechanicsMath.NormalizeSignedAngle(_rotationRad + MathF.PI),
                        ConeRadius,
                        ConeHalfAngleRad,
                        _startSec,
                        endSec,
                        id: IrefulGazeActionId,
                        dangerWeight: 4f, actionId: IrefulGazeActionId));
                }
            }
        }

        private sealed class PlayerCountCircleComponent(
            EncounterModule module,
            uint iconId,
            uint resolveActionId,
            int requireMultipleOf) : EncounterComponent(module)
        {
            private const float Radius = 12f;

            private bool _active;
            private ulong _targetEntityId;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _targetEntityId = 0UL;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(iconId);
                sink.RegisterOwnedActionId(resolveActionId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint incomingIconId, ulong targetEntityId, float nowSec)
            {
                if (incomingIconId != iconId)
                    return;

                _active = true;
                _targetEntityId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _startSec = nowSec;
                _endSec = nowSec + 4.5f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != resolveActionId)
                    return;

                _active = false;
                _targetEntityId = 0UL;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1f)
                {
                    _active = false;
                    _targetEntityId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetEntityId == 0UL)
                    return;
                if (!world.TryFindActor(_targetEntityId, out var target))
                    return;

                var label = requireMultipleOf == 2 ? "FLARE_ODD" : "DEATH_NON3";
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = resolveActionId,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = target.PosXZ,
                    RadiusYalms = Radius,
                    Label = label
                });

                if (world.Player.EntityId == _targetEntityId)
                    return;

                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ,
                    Radius,
                    _startSec,
                    MathF.Max(_endSec, world.NowSec + 0.2f),
                    HazardCertainty.AllyOwnedDynamic,
                    _targetEntityId,
                    resolveActionId,
                    dangerWeight: 3f, actionId: resolveActionId));
            }
        }

        private sealed class RouletteComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint FinalHourglassOid = 0xE02u;
            private const uint GrimReaperOid = 0xE01u;
            private const uint PointerNeOid = 0x1E9727u;
            private const uint PointerSeOid = 0x1E9726u;
            private const uint PointerSwOid = 0x1E970Cu;
            private const uint PointerNwOid = 0x1E9728u;
            private const uint DeathActionId = 3279u;
            private const float ConeRadius = 40f;
            private const float ConeHalfAngleRad = MathF.PI * 0.25f;

            private bool _active;
            private bool _hasLit;
            private float _litDirRad;
            private float _litAtSec;
            private bool _hasDir;
            private float _dirRad;
            private float _untilSec;

            public override void Reset() => Resolve();

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(DeathActionId);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == GrimReaperOid && _active)
                {
                    Resolve();
                    return;
                }

                if (actor.DataId != FinalHourglassOid || _active)
                    return;

                _active = true;
                _hasLit = false;
                _hasDir = false;
                _litAtSec = 0f;
                _untilSec = 0f;
            }

            public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
            {
                if (state != 0x8 || !TryGetPointerDir(actor.DataId, out var dir))
                    return;

                _hasLit = true;
                _litDirRad = dir;
                _litAtSec = nowSec;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00010010u && _active && _hasDir && TryGetPointerDir(actor.DataId, out _))
                    Resolve();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != DeathActionId)
                    return;

                _hasDir = true;
                _dirRad = cast.RotationRad;
                _untilSec = nowSec + 3f;
                _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_hasDir && _untilSec > 0f && world.NowSec >= _untilSec)
                {
                    Resolve();
                    return;
                }

                if (!_active || !_hasLit || _hasDir)
                    return;

                var glassesAlive = 0;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId == FinalHourglassOid && !actor.IsDead)
                        glassesAlive++;
                }

                if (glassesAlive == 0 || world.NowSec >= _litAtSec + 1.3f)
                {
                    _hasDir = true;
                    _dirRad = _litDirRad;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_hasDir)
                    return;
                if (_untilSec > 0f && world.NowSec >= _untilSec)
                    return;

                sink.SubmitHazard(HazardSpec.Cone(
                    world.Arena.CenterXZ,
                    _dirRad,
                    ConeRadius,
                    ConeHalfAngleRad,
                    world.NowSec,
                    _untilSec > 0f ? _untilSec : world.NowSec + 5f,
                    id: DeathActionId,
                    dangerWeight: 8f, actionId: DeathActionId));
            }

            private void Resolve()
            {
                _active = false;
                _hasLit = false;
                _litDirRad = 0f;
                _litAtSec = 0f;
                _hasDir = false;
                _dirRad = 0f;
                _untilSec = 0f;
            }

            private static bool TryGetPointerDir(uint dataId, out float dirRad)
            {
                switch (dataId)
                {
                    case PointerNeOid:
                        dirRad = MathF.PI * 0.25f;
                        return true;
                    case PointerSeOid:
                        dirRad = MathF.PI * 0.75f;
                        return true;
                    case PointerSwOid:
                        dirRad = -MathF.PI * 0.75f;
                        return true;
                    case PointerNwOid:
                        dirRad = -MathF.PI * 0.25f;
                        return true;
                    default:
                        dirRad = 0f;
                        return false;
                }
            }
        }

        private sealed class DoomPadsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const float PlatformRadius = 2f;
            private const uint DoomStatusId = 210u;
            private static readonly uint[] Cycle = [0x1E9711u, 0x1E9712u, 0x1E9713u, 0x1E9714u];

            private int _lastFaded = -1;
            private uint _activePlatformDataId;
            private bool _playerHasDoom;
            private float _doomEndSec;

            public override void Reset()
            {
                _lastFaded = -1;
                _activePlatformDataId = 0u;
                _playerHasDoom = false;
                _doomEndSec = 0f;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state != 0x00010010u)
                    return;

                var index = -1;
                for (var i = 0; i < Cycle.Length; i++)
                {
                    if (Cycle[i] == actor.DataId)
                    {
                        index = i;
                        break;
                    }
                }
                if (index < 0)
                    return;

                var step = _lastFaded >= 0 && (index - _lastFaded + 4) % 4 == 3 ? 3 : 1;
                _lastFaded = index;
                _activePlatformDataId = Cycle[(index + step) % 4];
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsLocalPlayer || status.StatusId != DoomStatusId)
                    return;

                _playerHasDoom = true;
                _doomEndSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && status.StatusId == DoomStatusId)
                    _playerHasDoom = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var hasDoom = world.TryGetStatus(world.Player.EntityId, DoomStatusId, out var doomStatus);
                if (!hasDoom && !_playerHasDoom)
                    return;
                if (_activePlatformDataId == 0u)
                    return;

                var endSec = hasDoom ? world.NowSec + MathF.Max(0.5f, doomStatus.RemainingSec) : MathF.Max(_doomEndSec, world.NowSec + 0.5f);
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var pad = ref world.Actors[i];
                    if (pad.DataId != _activePlatformDataId)
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = _activePlatformDataId,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = pad.PosXZ,
                        RadiusYalms = PlatformRadius,
                        Label = "DOOM_PAD"
                    });

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = pad.PosXZ,
                        RadiusYalms = PlatformRadius,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 12f,
                        StartSec = world.NowSec,
                        EndSec = endSec,
                        DeadbandYalms = 1f,
                        IsMandatory = true
                    });
                    return;
                }
            }
        }
    }

    private sealed class A33CerberusModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec OutsideBounds = ArenaBoundsSpec.Rect(new Vector2(0f, -198f), 20f, 40f);
        private static readonly ArenaBoundsSpec BellyBounds = ArenaBoundsSpec.Circle(new Vector2(1f, -200f), 13f);
        private const uint MinimumStatusId = 438u;
        private const float BellyYThreshold = -100f;

        public A33CerberusModule()
            : base(OutsideBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private static bool InBelly(EncounterActor actor) => actor.PositionYalms.Y < BellyYThreshold;
        private static bool IsMini(in EncounterWorldView world) => world.HasStatus(world.Player.EntityId, MinimumStatusId);
        private static bool WantsBelly(EncounterActor actor) =>
            actor.Role is JobRole.MeleeDps or JobRole.RangedDps or JobRole.MagicDps;

        private void RegisterComponents()
        {
            // Source: RealmReborn/Alliance/A33Cerberus/A33Cerberus.cs
            ActivatePersistentComponent(new BellyArenaComponent(this));
            ActivatePersistentComponent(new SlabberVoidzoneComponent(this));
            ActivatePersistentComponent(new BellyGatedCleaveComponent(this, 3245u, HazardShape.Cone, 19.8f, 0.785f));
            ActivatePersistentComponent(new BellyGatedRaidwideComponent(this, 3254u, severity: 3));
            ActivatePersistentComponent(new MiniComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1914u, HazardShape.Circle, 4.8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BellyGatedSimpleAoeComponent(this, 3247u, HazardShape.Rect, 20f, 7f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new BellyGatedSimpleAoeComponent(this, 3253u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new BellyGatedSimpleAoeComponent(this, 3251u, HazardShape.Rect, 40.5f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false));
            ActivatePersistentComponent(new BellyGatedSimpleAoeComponent(this, 3250u, HazardShape.Rect, 35.8f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false));
            ActivatePersistentComponent(new BellyGatedSimpleAoeComponent(this, 3241u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, suppressWhenMini: true));
            ActivatePersistentComponent(new BellyGatedSimpleAoeComponent(this, 3246u, HazardShape.Cone, 19.8f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false));
        }

        private sealed class BellyArenaComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint GastricJuiceOid = 0xDF9u;
            private const uint StomachWallOid = 0xDFAu;
            private const uint WolfsbaneOid = 0xDF8u;
            private const uint UnknownOid = 0xDF7u;

            private bool _lastInBelly;
            private bool _initialized;

            public override void Reset()
            {
                _lastInBelly = false;
                _initialized = false;
                Module.ClearArenaModifier(10);
            }

            public override void Update(in EncounterWorldView world)
            {
                var inBelly = InBelly(world.Player);
                if (!_initialized || inBelly != _lastInBelly)
                {
                    _initialized = true;
                    _lastInBelly = inBelly;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, inBelly ? BellyBounds : OutsideBounds);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var inBelly = InBelly(world.Player);
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                        continue;

                    if (inBelly)
                    {
                        var isBellyTarget = actor.DataId is StomachWallOid or UnknownOid;
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = isBellyTarget ? 20 : -10,
                            ReasonCode = isBellyTarget ? "belly_wall" : "belly_ignore"
                        });
                    }
                    else if (actor.DataId is StomachWallOid or UnknownOid or GastricJuiceOid)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = -10,
                            ReasonCode = "outside_ignore"
                        });
                    }
                    else if (actor.DataId == WolfsbaneOid)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "focus_wolfsbane"
                        });
                    }
                }
            }
        }

        private sealed class SlabberVoidzoneComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SlabberVoidzoneOid = 0x1E968Cu;
            private const float Radius = 8f;

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (InBelly(world.Player))
                    return;

                var mini = IsMini(in world);
                var bestDistSq = float.MaxValue;
                var bestPos = Vector2.Zero;
                var foundAny = false;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var vz = ref world.Actors[i];
                    if (vz.DataId != SlabberVoidzoneOid || vz.EventState == 7)
                        continue;

                    if (mini)
                    {
                        var distSq = Vector2.DistanceSquared(world.Player.PosXZ, vz.PosXZ);
                        if (distSq < bestDistSq)
                        {
                            bestDistSq = distSq;
                            bestPos = vz.PosXZ;
                            foundAny = true;
                        }
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            vz.PosXZ,
                            Radius,
                            world.NowSec,
                            world.NowSec + 1.5f,
                            ownerEntityId: vz.EntityId,
                            id: SlabberVoidzoneOid ^ unchecked((uint)vz.EntityId),
                            dangerWeight: 2f));
                    }
                }

                if (mini && foundAny)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = bestPos,
                        RadiusYalms = Radius,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 10f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1.5f,
                        DeadbandYalms = 3f,
                        IsMandatory = true
                    });
                }
            }
        }

        private sealed class BellyGatedCleaveComponent(
            EncounterModule module,
            uint actionId,
            HazardShape shape,
            float param1,
            float param2) : EncounterComponent(module)
        {
            private readonly Cleave _inner = new(module, actionId, shape, param1, param2, activeOnlyDuringCast: false);

            public override void Reset() => _inner.Reset();
            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!InBelly(world.Player))
                    _inner.Emit(in world, sink);
            }
        }

        private sealed class BellyGatedRaidwideComponent(
            EncounterModule module,
            uint actionId,
            byte severity) : EncounterComponent(module)
        {
            private bool _active;
            private ulong _sourceEntityId;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _sourceEntityId = 0UL;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(actionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != actionId)
                    return;

                _active = true;
                _sourceEntityId = caster.EntityId;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.2f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == actionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || InBelly(world.Player))
                    return;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    SourceEntityId = _sourceEntityId,
                    ActionOrStatusId = actionId,
                    TriggerAtSec = _endSec,
                    Severity = severity,
                    HintCode = "raidwide"
                });
            }
        }

        private sealed class BellyGatedSimpleAoeComponent(
            EncounterModule module,
            uint actionId,
            HazardShape shape,
            float param1,
            float param2,
            float param3,
            AoeOriginSource originSource,
            bool isChargeRect,
            bool suppressWhenMini = false) : EncounterComponent(module)
        {
            private readonly SimpleAoeComponent _inner = new(module, actionId, shape, param1, param2, param3, originSource, isChargeRect);

            public override void Reset() => _inner.Reset();
            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnEventCast(in caster, in cast, nowSec);
            public override void Update(in EncounterWorldView world) => _inner.Update(in world);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (InBelly(world.Player))
                    return;
                if (suppressWhenMini && IsMini(in world))
                    return;
                _inner.Emit(in world, sink);
            }
        }

        private sealed class MiniComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint MiniActionId = 3249u;
            private const float Radius = 9f;
            private const int MaxCasts = 8;

            private struct MiniCast
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly MiniCast[] _casts = new MiniCast[MaxCasts];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(MiniActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != MiniActionId || _count >= MaxCasts)
                    return;

                _casts[_count++] = new MiniCast
                {
                    CasterId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != MiniActionId)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.25f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || InBelly(world.Player))
                    return;

                var wantsHit = WantsBelly(world.Player) && !IsMini(in world);
                if (wantsHit)
                {
                    var bestIdx = 0;
                    var bestDistSq = float.MaxValue;
                    for (var i = 0; i < _count; i++)
                    {
                        var distSq = Vector2.DistanceSquared(world.Player.PosXZ, _casts[i].OriginXZ);
                        if (distSq < bestDistSq)
                        {
                            bestDistSq = distSq;
                            bestIdx = i;
                        }
                    }

                    ref readonly var chosen = ref _casts[bestIdx];
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = chosen.OriginXZ,
                        RadiusYalms = Radius,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 10f,
                        StartSec = chosen.StartSec,
                        EndSec = chosen.EndSec,
                        DeadbandYalms = 3f,
                        IsMandatory = true
                    });
                    return;
                }

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.OriginXZ,
                        Radius,
                        c.StartSec,
                        c.EndSec,
                        ownerEntityId: c.CasterId,
                        id: MiniActionId ^ unchecked((uint)c.CasterId),
                        dangerWeight: 2f, actionId: MiniActionId));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casts, index + 1, _casts, index, remaining);
                _casts[--_count] = default;
            }
        }
    }

    private sealed class A34CloudofDarknessModule : EncounterModule
    {
        public A34CloudofDarknessModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -400f), 30f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Alliance/A34CloudofDarkness/A34CloudofDarkness.cs
            ActivatePersistentComponent(new HyperchargedCloudsComponent(this));
            ActivatePersistentComponent(new ParticleBeamTowersComponent(this));
            ActivatePersistentComponent(new FeintParticleBeamComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xE1Cu, 0xE1Du], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xCFBu], priority: 10));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3298u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3297u, HazardShape.Rect, 74f, 12f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3302u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class HyperchargedCloudsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint HexOidA = 0x1E9750u;
            private const uint HexOidB = 0x1E9751u;
            private const uint HexOidC = 0x1E9752u;
            private const uint HyperchargedCloudOid = 0xE03u;
            private const float HexRadius = 8.5f;
            private const int MaxHexes = 16;

            private readonly ulong[] _activeHexIds = new ulong[MaxHexes];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_activeHexIds, 0, _count);
                _count = 0;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId is not (HexOidA or HexOidB or HexOidC))
                    return;

                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00040008u)
                {
                    if (!Contains(actor.EntityId) && _count < MaxHexes)
                        _activeHexIds[_count++] = actor.EntityId;
                }
                else if (state == 0x00010040u)
                {
                    RemoveById(actor.EntityId);
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveById(actor.EntityId);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var bestDistSq = float.MaxValue;
                var bestPos = Vector2.Zero;
                var hasClosest = false;

                for (var i = 0; i < _count; i++)
                {
                    if (!world.TryFindActor(_activeHexIds[i], out var hex))
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = unchecked((uint)_activeHexIds[i]),
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = hex.PosXZ,
                        RadiusYalms = HexRadius,
                        Label = "CLOUD_PAD"
                    });

                    var distSq = Vector2.DistanceSquared(world.Player.PosXZ, hex.PosXZ);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestPos = hex.PosXZ;
                        hasClosest = true;
                    }
                }

                if (hasClosest)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = bestPos,
                        RadiusYalms = HexRadius,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1f,
                        DeadbandYalms = 3f,
                        IsMandatory = false,
                        RequiresExactOccupancy = false
                    });
                }

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != HyperchargedCloudOid || actor.IsDead || !actor.IsTargetable)
                        continue;

                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 30,
                        ReasonCode = "hypercharged_cloud"
                    });
                }
            }

            private bool Contains(ulong entityId)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_activeHexIds[i] == entityId)
                        return true;
                }
                return false;
            }

            private void RemoveById(ulong entityId)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_activeHexIds[i] != entityId)
                        continue;
                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_activeHexIds, i + 1, _activeHexIds, i, remaining);
                    _activeHexIds[--_count] = 0UL;
                }
            }
        }

        private sealed class ParticleBeamTowersComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint TowerOid = 0x1E974Eu;
            private const uint ParticleBeam1ActionId = 3301u;
            private const uint ParticleBeam3ActionId = 3300u;
            private const float TowerRadius = 5f;
            private const int MaxTowers = 16;

            private struct TowerEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float ResolveAtSec;
            }

            private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_towers, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(ParticleBeam1ActionId);
                sink.RegisterOwnedActionId(ParticleBeam3ActionId);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != TowerOid || _count >= MaxTowers)
                    return;

                _towers[_count++] = new TowerEntry
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    ResolveAtSec = nowSec + 10f
                };
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != TowerOid)
                    return;

                RemoveNear(actor.EntityId, actor.PosXZ);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (ParticleBeam1ActionId or ParticleBeam3ActionId))
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                RemoveNear(0UL, pos);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _towers[i].ResolveAtSec + 1f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _towers[i];
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = ParticleBeam1ActionId ^ (uint)i,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = t.PosXZ,
                        RadiusYalms = TowerRadius,
                        Label = "TOWER"
                    });
                }

                if (_count == 1)
                {
                    ref readonly var t = ref _towers[0];
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = t.PosXZ,
                        RadiusYalms = TowerRadius,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 7f,
                        StartSec = world.NowSec,
                        EndSec = MathF.Max(t.ResolveAtSec, world.NowSec + 0.5f),
                        DeadbandYalms = 2f,
                        IsMandatory = true
                    });
                    return;
                }

                var slots = default(SlotCandidateBuffer8);
                var slotCount = Math.Min(_count, 8);
                var earliestSec = float.MaxValue;
                for (var i = 0; i < slotCount; i++)
                {
                    ref readonly var t = ref _towers[i];
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = TowerRadius,
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true
                    };
                    if (t.ResolveAtSec < earliestSec)
                        earliestSec = t.ResolveAtSec;
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = ParticleBeam1ActionId,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)slotCount,
                    Slots = slots,
                    ResolveAtSec = MathF.Max(earliestSec, world.NowSec + 0.5f),
                    AllowedPartyMask = PartyBitMask.All8
                });
            }

            private void RemoveNear(ulong entityId, Vector2 posXZ)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    var matchEntity = entityId != 0UL && _towers[i].EntityId == entityId;
                    var matchPos = Vector2.DistanceSquared(_towers[i].PosXZ, posXZ) <= 1f;
                    if (matchEntity || matchPos)
                        RemoveAt(i);
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_towers, index + 1, _towers, index, remaining);
                _towers[--_count] = default;
            }
        }

        private sealed class FeintParticleBeamComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint FirstActionId = 3298u;
            private const uint RepeatActionId = 3299u;
            private const uint IconId = 197u;
            private const float ChaserRadius = 3f;
            private const float SpreadFromAlliesRadius = 4f;
            private const float IntervalSec = 0.5f;
            private const int TotalHits = 17;
            private const int MaxChasers = 8;

            private struct Chaser
            {
                public ulong TargetId;
                public Vector2 LastPosXZ;
                public float NextHitSec;
                public int HitsRemaining;
            }

            private readonly Chaser[] _chasers = new Chaser[MaxChasers];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_chasers, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(FirstActionId);
                sink.RegisterOwnedActionId(RepeatActionId);
                sink.RegisterOwnedHeadmarkerId(IconId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconId || _count >= MaxChasers)
                    return;

                var targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _chasers[_count++] = new Chaser
                {
                    TargetId = targetId,
                    LastPosXZ = actor.PosXZ,
                    NextHitSec = nowSec + 3.5f,
                    HitsRemaining = TotalHits
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (FirstActionId or RepeatActionId))
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_chasers[i].TargetId != cast.TargetEntityId && Vector2.DistanceSquared(_chasers[i].LastPosXZ, pos) > 9f)
                        continue;

                    _chasers[i].LastPosXZ = pos;
                    _chasers[i].HitsRemaining--;
                    if (_chasers[i].HitsRemaining <= 0)
                        RemoveAt(i);
                    else
                        _chasers[i].NextHitSec = nowSec + IntervalSec;
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _chasers[i].NextHitSec + (IntervalSec * 4f))
                    {
                        RemoveAt(i);
                        continue;
                    }

                    if (world.TryFindActor(_chasers[i].TargetId, out var target) && !target.IsDead)
                        _chasers[i].LastPosXZ = target.PosXZ;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfChased = false;
                var selfEndSec = world.NowSec + 0.5f;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _chasers[i];
                    var endSec = MathF.Max(c.NextHitSec, world.NowSec + 0.25f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.LastPosXZ,
                        ChaserRadius,
                        world.NowSec,
                        endSec,
                        HazardCertainty.AllyOwnedDynamic,
                        c.TargetId,
                        RepeatActionId ^ unchecked((uint)c.TargetId),
                        dangerWeight: 2f,
                        isTrailingWave: true, actionId: RepeatActionId));

                    if (c.TargetId == world.Player.EntityId)
                    {
                        selfChased = true;
                        selfEndSec = MathF.Max(selfEndSec, endSec);
                    }
                }

                if (!selfChased)
                    return;

                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var ally = ref world.Party[i];
                    if (ally.IsDead || ally.EntityId == world.Player.EntityId)
                        continue;

                    sink.SubmitHazard(HazardSpec.Circle(
                        ally.PosXZ,
                        SpreadFromAlliesRadius,
                        world.NowSec,
                        selfEndSec,
                        HazardCertainty.DeterministicStatic,
                        ally.EntityId,
                        FirstActionId ^ unchecked((uint)ally.EntityId),
                        dangerWeight: 2f, actionId: FirstActionId));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_chasers, index + 1, _chasers, index, remaining);
                _chasers[--_count] = default;
            }
        }
    }

    private sealed class A31GarmModule : EncounterModule
    {
        public A31GarmModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-77f, 383f), 30f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Alliance/A31Garm/A31Garm.cs
            // Note: BMR A31GarmStates Raw.Update only checks encounter completion (all 3 Garms and adds dead).
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD9Du, 0xD9Fu, 0xD9Eu], priority: 10));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3348u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3347u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3346u, HazardShape.Cone, 13f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3345u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 14f, entityDataId: 2004737u, dropActionId: 3410u, despawnEventState: 7));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3343u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3344u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3340u, HazardShape.Cone, 9.7f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3341u, HazardShape.Cone, 9.7f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3342u, HazardShape.Cone, 9.7f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 3343u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 3344u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class A33QueenScyllaModule : EncounterModule
    {
        public A33QueenScyllaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(130f, 265f), 30f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Alliance/A33QueenScylla/A33QueenScylla.cs
            // Note: BMR A33QueenScyllaStates Raw.Update only checks encounter completion (bosses, gates, and adds dead).
            ActivatePersistentComponent(new FalseChestComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xDA0u, 0xDA3u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xDA1u, 0xDA2u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xE73u, 0xE74u], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 2329u, HazardShape.Cone, 8.25f, 0.785f, activeOnlyDuringCast: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2358u, HazardShape.Rect, 63f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2381u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2368u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 3412u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3412u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 2347u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 2347u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class FalseChestComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint FakeChestOid = 0x1E9709u;

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var chest = ref world.Actors[i];
                    if (chest.DataId != FakeChestOid || !chest.IsTargetable)
                        continue;

                    sink.SubmitAffordance(new AffordanceSpec
                    {
                        Id = FakeChestOid,
                        TriggerKind = AffordanceTriggerKind.InteractActor,
                        StateOp = AffordanceStateOp.None,
                        LaunchMode = AffordanceLaunchMode.None,
                        FromIslandId = HazardStateCondition.AnyIsland,
                        ToIslandId = HazardStateCondition.AnyIsland,
                        TriggerXZ = chest.PosXZ,
                        TriggerRadiusYalms = 3f,
                        TargetEntityId = chest.EntityId,
                        TargetDataId = FakeChestOid,
                        ValidFromSec = world.NowSec
                    });

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = chest.PosXZ,
                        RadiusYalms = 3f,
                        DeadbandYalms = 1.5f,
                        TargetEntityId = chest.EntityId,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1f,
                        IsMandatory = false,
                        RequiresExactOccupancy = false
                    });

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = FakeChestOid,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = chest.PosXZ,
                        RadiusYalms = 1.5f,
                        Label = "CHEST"
                    });
                    return;
                }
            }
        }
    }

    private sealed class A35AtomosModule : EncounterModule
    {
        private const uint BossOid = 0xDA4u;
        private const uint SacrificedSoldierOid = 0xDA5u;
        private const float PlatformRadius = 18f;
        private const float RingOuterRadius = 26f;
        private const float JumpPadGoalRadius = 2.6f;
        private const float HeightThreshold = 93f;

        public A35AtomosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 31f), RingOuterRadius))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private static bool OnRing(EncounterActor actor) => actor.PositionYalms.Y < HeightThreshold;

        private static bool TryFindOurAtomos(in EncounterWorldView world, out EncounterActor best)
        {
            best = default;
            var bestDistSq = float.MaxValue;
            var found = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != BossOid || actor.IsDead)
                    continue;

                var distSq = Vector2.DistanceSquared(actor.PosXZ, world.Player.PosXZ);
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = actor;
                    found = true;
                }
            }
            return found;
        }

        private static bool IsOnPlatform(in EncounterActor atomos, Vector2 posXZ)
        {
            var r = PlatformRadius + 2f;
            return Vector2.DistanceSquared(atomos.PosXZ, posXZ) <= r * r;
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Alliance/A35Atomos/A35Atomos.cs
            // Note: BMR A35AtomosStates Raw.Update only checks encounter completion (all 3 Atomos dead).
            ActivatePersistentComponent(new JumpPadsComponent(this));
            ActivatePersistentComponent(new SacrificedSoldierComponent(this));
            ActivatePersistentComponent(new BlackHoleComponent(this));
            ActivatePersistentComponent(new ShockwaveComponent(this));
            ActivatePersistentComponent(new WhiteHoleComponent(this));
            ActivatePersistentComponent(new CleaveComponent(this, 2346u, HazardShape.Cone, 11f, 0.785f));
        }

        private sealed class WhiteHoleComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint WhiteHoleActionId = 3415u;
            private const float ConeRadius = 19f;
            private const float ConeHalfAngleRad = 1.047f;
            private const int MaxCasts = 6;

            private struct CastEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(WhiteHoleActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != WhiteHoleActionId || _count >= MaxCasts)
                    return;

                _casts[_count++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != WhiteHoleActionId)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.25f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || OnRing(world.Player))
                    return;
                if (!TryFindOurAtomos(in world, out var mine))
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    if (!IsOnPlatform(in mine, c.OriginXZ))
                        continue;

                    sink.SubmitHazard(HazardSpec.Cone(
                        c.OriginXZ,
                        c.FacingRad,
                        ConeRadius,
                        ConeHalfAngleRad,
                        c.StartSec,
                        c.EndSec,
                        ownerEntityId: c.CasterId,
                        id: WhiteHoleActionId ^ unchecked((uint)c.CasterId), actionId: WhiteHoleActionId));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casts, index + 1, _casts, index, remaining);
                _casts[--_count] = default;
            }
        }

        private sealed class ShockwaveComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint ShockwaveActionId = 3416u;
            private const float KnockbackDistance = 19f;
            private const int MaxCasts = 4;

            private struct CastEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(ShockwaveActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ShockwaveActionId || _count >= MaxCasts)
                    return;

                _casts[_count++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ShockwaveActionId)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.25f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || OnRing(world.Player))
                    return;
                if (!TryFindOurAtomos(in world, out var mine))
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    if (!IsOnPlatform(in mine, c.OriginXZ))
                        continue;

                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Mitigation,
                        SourceEntityId = c.CasterId,
                        ActionOrStatusId = ShockwaveActionId,
                        TriggerAtSec = c.EndSec,
                        Severity = 3,
                        HintCode = "knockback_stay_under"
                    });

                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = c.OriginXZ,
                        DistanceYalms = KnockbackDistance,
                        StartSec = c.StartSec,
                        EndSec = c.EndSec,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casts, index + 1, _casts, index, remaining);
                _casts[--_count] = default;
            }
        }

        private sealed class BlackHoleComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint BlackHoleActionId = 3414u;
            private const float ConeRadius = 19f;
            private const float ConeHalfAngleRad = 1.047f;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(BlackHoleActionId);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (OnRing(world.Player))
                    return;
                if (!TryFindOurAtomos(in world, out var mine))
                    return;

                var targetId = mine.TargetId;
                var facing = targetId != 0UL && world.TryFindActor(targetId, out var target)
                    ? MechanicsMath.FacingBetween(mine.PosXZ, target.PosXZ)
                    : mine.FacingRad;

                if (targetId != world.Player.EntityId)
                {
                    sink.SubmitHazard(HazardSpec.Cone(
                        mine.PosXZ,
                        facing,
                        ConeRadius,
                        ConeHalfAngleRad,
                        world.NowSec,
                        world.NowSec + 1.5f,
                        ownerEntityId: mine.EntityId,
                        id: BlackHoleActionId, actionId: BlackHoleActionId));
                }
                else
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        SourceEntityId = mine.EntityId,
                        TargetEntityId = targetId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                        ActionOrStatusId = BlackHoleActionId,
                        TriggerAtSec = world.NowSec + 1.5f,
                        Severity = 4,
                        HintCode = "cleave_tankbuster"
                    });
                }
            }
        }

        private sealed class SacrificedSoldierComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!TryFindOurAtomos(in world, out var mine))
                    return;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != SacrificedSoldierOid || actor.IsDead || !actor.IsTargetable)
                        continue;
                    if (!IsOnPlatform(in mine, actor.PosXZ))
                        continue;

                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "focus_add"
                    });
                }
            }
        }

        private sealed class JumpPadsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint UpperPadMinOid = 0x1E9738u;
            private const uint UpperPadMaxOid = 0x1E9743u;
            private const float UpperPadSearchRadiusSq = 16f * 16f;
            private const float Cos45 = 0.70710678f;
            private const float Sin45 = 0.70710678f;
            private const int MaxGlowingPads = 16;

            private readonly ulong[] _glowingUpperIds = new ulong[MaxGlowingPads];
            private int _glowingCount;

            public override void Reset()
            {
                Array.Clear(_glowingUpperIds, 0, _glowingCount);
                _glowingCount = 0;
                Module.ClearArenaModifier(11);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId is < UpperPadMinOid or > UpperPadMaxOid)
                    return;

                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00800100u)
                {
                    if (!Contains(actor.EntityId) && _glowingCount < MaxGlowingPads)
                        _glowingUpperIds[_glowingCount++] = actor.EntityId;
                }
                else if (state == 0x00040008u)
                {
                    RemoveById(actor.EntityId);
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveById(actor.EntityId);

            public override void Update(in EncounterWorldView world)
            {
                if (!TryFindOurAtomos(in world, out var mine))
                    return;

                var player = world.Player;
                var onRing = OnRing(player);
                Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(mine.PosXZ, onRing ? RingOuterRadius : PlatformRadius));
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!TryFindOurAtomos(in world, out var mine))
                    return;

                var player = world.Player;
                var onRing = OnRing(player);
                var playerMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

                if (onRing)
                {
                    uint padIdx = 0u;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var pad = ref world.Actors[i];
                        if (pad.DataId is < UpperPadMinOid or > UpperPadMaxOid)
                            continue;
                        if (Vector2.DistanceSquared(pad.PosXZ, mine.PosXZ) > UpperPadSearchRadiusSq)
                            continue;

                        var rel = pad.PosXZ - mine.PosXZ;
                        var len = rel.Length();
                        if (len < 0.1f)
                            continue;
                        var unit = rel / len;
                        var rotated = new Vector2((unit.X * Cos45) + (unit.Y * Sin45), (-unit.X * Sin45) + (unit.Y * Cos45));
                        var lowerPos = mine.PosXZ + (rotated * RingOuterRadius);

                        sink.SubmitAffordance(new AffordanceSpec
                        {
                            Id = UpperPadMinOid ^ padIdx,
                            TriggerKind = AffordanceTriggerKind.WalkInZone,
                            StateOp = AffordanceStateOp.None,
                            LaunchMode = AffordanceLaunchMode.FixedLanding,
                            FromIslandId = HazardStateCondition.AnyIsland,
                            ToIslandId = HazardStateCondition.AnyIsland,
                            TriggerXZ = lowerPos,
                            TriggerRadiusYalms = JumpPadGoalRadius,
                            LandingXZ = mine.PosXZ,
                            ValidFromSec = world.NowSec
                        });

                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = lowerPos,
                            RadiusYalms = JumpPadGoalRadius,
                            TargetPartyMask = playerMask,
                            Weight = 10f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 1f,
                            DeadbandYalms = 1.5f,
                            IsMandatory = true
                        });

                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = UpperPadMinOid ^ padIdx,
                            Kind = RadarMarkerKind.CircleRing,
                            PosXZ = lowerPos,
                            RadiusYalms = JumpPadGoalRadius,
                            Label = "JUMP_UP"
                        });
                        padIdx++;
                    }
                    return;
                }

                for (var i = 0; i < _glowingCount; i++)
                {
                    if (!world.TryFindActor(_glowingUpperIds[i], out var pad))
                        continue;
                    if (Vector2.DistanceSquared(pad.PosXZ, mine.PosXZ) > UpperPadSearchRadiusSq)
                        continue;

                    sink.SubmitAffordance(new AffordanceSpec
                    {
                        Id = pad.DataId,
                        TriggerKind = AffordanceTriggerKind.WalkInZone,
                        StateOp = AffordanceStateOp.None,
                        LaunchMode = AffordanceLaunchMode.None,
                        FromIslandId = HazardStateCondition.AnyIsland,
                        ToIslandId = HazardStateCondition.AnyIsland,
                        TriggerXZ = pad.PosXZ,
                        TriggerRadiusYalms = JumpPadGoalRadius,
                        TargetEntityId = pad.EntityId,
                        TargetDataId = pad.DataId,
                        ValidFromSec = world.NowSec
                    });

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = pad.PosXZ,
                        RadiusYalms = JumpPadGoalRadius,
                        TargetPartyMask = playerMask,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1f,
                        DeadbandYalms = 1.5f,
                        IsMandatory = false
                    });

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = pad.DataId,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = pad.PosXZ,
                        RadiusYalms = JumpPadGoalRadius,
                        Label = "PAD"
                    });
                }
            }

            private bool Contains(ulong entityId)
            {
                for (var i = 0; i < _glowingCount; i++)
                {
                    if (_glowingUpperIds[i] == entityId)
                        return true;
                }
                return false;
            }

            private void RemoveById(ulong entityId)
            {
                for (var i = _glowingCount - 1; i >= 0; i--)
                {
                    if (_glowingUpperIds[i] != entityId)
                        continue;
                    var remaining = _glowingCount - i - 1;
                    if (remaining > 0)
                        Array.Copy(_glowingUpperIds, i + 1, _glowingUpperIds, i, remaining);
                    _glowingUpperIds[--_glowingCount] = 0UL;
                }
            }
        }
    }
}
