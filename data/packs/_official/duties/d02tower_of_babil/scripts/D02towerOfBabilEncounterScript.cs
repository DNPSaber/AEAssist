using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D02towerOfBabil;

/// <summary>
/// Generated from BossModReborn CFC 785 for duty 'd02tower_of_babil' (Territory 969).
/// </summary>
public sealed class D02towerOfBabilEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d02tower_of_babil";
    public const uint MapTerritoryId = 969u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D02towerOfBabilEncounterScript()
    {
        RegisterBoss(new D021BarnabasModule(), [0x33F7u]);
        RegisterBoss(new D022LugaeModule(), [0x33FAu]);
        RegisterBoss(new D023AnimaModule(), [0x33FDu]);
    }

    private sealed class D021BarnabasModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-300f, 71f);
        private static readonly ArenaBoundsSpec StartingBounds = ArenaBoundsSpec.CustomMultiDiff(
            ArenaCenter,
            19.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(-300f, 91f), 20f, 1.25f),
                ArenaCutout.Rect(new Vector2(-300f, 51f), 20f, 1.25f),
            ]);
        private static readonly ArenaBoundsSpec SmallerBounds = ArenaBoundsSpec.Circle(ArenaCenter, 15f);

        public D021BarnabasModule()
            : base(StartingBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D02TowerOfBabil/D021Barnabas.cs
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(new MagnetismComponent(this));
            ActivatePersistentComponent(new StackWithCastComponent(this, 25324u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25329u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 9.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25158u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25328u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25323u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25330u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25327u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 9.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25159u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25322u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25157u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25326u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
        }

        private sealed class ArenaChangeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _donutActive;
            private float _endSec;

            public override void Reset()
            {
                _donutActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x00 && mapEffect.State == 0x00020001u)
                {
                    _donutActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, SmallerBounds);
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 25159u or 25322u && Module.CurrentBounds.HalfWidthOrRadius > 15f)
                {
                    _donutActive = true;
                    _endSec = nowSec + 6.1f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_donutActive && world.NowSec <= _endSec + 0.1f)
                {
                    var spec = HazardSpec.Donut(ArenaCenter, 15f, 19.5f, MathF.Max(world.NowSec, _endSec - 0.35f), _endSec, id: 25159u, dangerWeight: 3f, actionId: 25159u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class MagnetismComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly ulong[] _positiveIds = new ulong[8];
            private int _positiveCount;
            private readonly ulong[] _negativeIds = new ulong[8];
            private int _negativeCount;
            private PartyBitMask _positive;
            private PartyBitMask _negative;
            private bool _bossPositive;
            private bool _isRectSplit;
            private float _activationSec;

            public override void Reset()
            {
                ClearState();
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(162u);
                sink.RegisterOwnedHeadmarkerId(163u);
                sink.RegisterOwnedActionId(24693u);
                sink.RegisterOwnedActionId(24694u);
                sink.RegisterOwnedActionId(25053u);
                sink.RegisterOwnedActionId(25054u);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != 162u && iconId != 163u)
                    return;
                var resolvedId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                if (iconId == 162u)
                {
                    if (resolvedId != 0UL)
                        AddUnique(_positiveIds, ref _positiveCount, resolvedId);
                    if (resolvedId == actor.EntityId && actor.PartySlot >= 0)
                        _positive = _positive.With(actor.PartySlot);
                    _activationSec = nowSec + 8.1f;
                }
                else
                {
                    if (resolvedId != 0UL)
                        AddUnique(_negativeIds, ref _negativeCount, resolvedId);
                    if (resolvedId == actor.EntityId && actor.PartySlot >= 0)
                        _negative = _negative.With(actor.PartySlot);
                    _activationSec = nowSec + 8.1f;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case 25326u:
                    case 25328u:
                        _bossPositive = true;
                        break;
                    case 25157u:
                    case 25158u:
                        _bossPositive = false;
                        break;
                    case 25327u:
                        _isRectSplit = true;
                        break;
                    case 25329u:
                        _isRectSplit = false;
                        break;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 24693u or 24694u or 25053u or 25054u)
                    ClearState();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_activationSec <= 0f || world.NowSec > _activationSec + 0.5f)
                    return;

                for (var i = 0; i < _positiveCount; i++)
                {
                    if (world.TryFindPartySlot(_positiveIds[i], out var s) && (uint)s < 8u)
                        _positive = _positive.With(s);
                }
                for (var i = 0; i < _negativeCount; i++)
                {
                    if (world.TryFindPartySlot(_negativeIds[i], out var s) && (uint)s < 8u)
                        _negative = _negative.With(s);
                }

                var slot = world.PlayerSlot;
                if (slot < 0)
                    return;
                var isPos = _positive.Has(slot) || ContainsId(_positiveIds, _positiveCount, world.Player.EntityId);
                var isNeg = _negative.Has(slot) || ContainsId(_negativeIds, _negativeCount, world.Player.EntityId);
                if (!isPos && !isNeg)
                    return;

                var isPull = (!_bossPositive && isPos) || (_bossPositive && isNeg);
                var mask = PartyBitMask.FromSlot(slot);

                if (_isRectSplit)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = ArenaCenter,
                        DirectionRad = 0f,
                        DistanceYalms = isPull ? -9f : 9f,
                        StartSec = world.NowSec,
                        EndSec = _activationSec,
                        IsRadial = false,
                        IsSplitLeftRight = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = mask
                    });
                }
                else
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = ArenaCenter,
                        DistanceYalms = isPull ? -5f : 5f,
                        StartSec = world.NowSec,
                        EndSec = _activationSec,
                        IsRadial = true,
                        ImmuneCanNegate = false,
                        TargetPartyMask = mask
                    });
                }
            }

            private void ClearState()
            {
                Array.Clear(_positiveIds, 0, _positiveCount);
                Array.Clear(_negativeIds, 0, _negativeCount);
                _positiveCount = 0;
                _negativeCount = 0;
                _positive = default;
                _negative = default;
                _activationSec = 0f;
            }

            private static void AddUnique(ulong[] ids, ref int count, ulong entityId)
            {
                for (var i = 0; i < count; i++)
                {
                    if (ids[i] == entityId)
                        return;
                }
                if (count < ids.Length)
                    ids[count++] = entityId;
            }

            private static bool ContainsId(ulong[] ids, int count, ulong entityId)
            {
                if (entityId == 0UL)
                    return false;
                for (var i = 0; i < count; i++)
                {
                    if (ids[i] == entityId)
                        return true;
                }
                return false;
            }
        }
    }

    private sealed class D022LugaeModule : EncounterModule
    {
        public D022LugaeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(221f, 306f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D02TowerOfBabil/D022Lugae.cs
            ActivatePersistentComponent(new DownpourMagitekChakramComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25335u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25337u, HazardShape.Cross, 40f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25340u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25338u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class DownpourMagitekChakramComponent(EncounterModule module) : EncounterComponent(module)
        {
            private enum Mechanic : byte { None, Downpour, Chakram }
            private static readonly Vector2 ToadSquare = new(213f, 306f);
            private static readonly Vector2 MiniSquare = new(229f, 306f);
            private const uint AidChakram = 25331u;
            private const uint AidDownpour = 25333u;
            private const uint SidMinimum = 2504u;
            private const uint SidBreathless = 2672u;
            private const float FallbackTimeoutSec = 12f;

            private Mechanic _mech;
            private bool _avoidSquares;
            private float _expireSec;

            public override void Reset()
            {
                _mech = Mechanic.None;
                _avoidSquares = false;
                _expireSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidChakram);
                sink.RegisterOwnedActionId(AidDownpour);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index is 0x01 or 0x02 && mapEffect.State == 0x00080004u)
                {
                    _mech = Mechanic.None;
                    _avoidSquares = false;
                    _expireSec = 0f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidDownpour)
                {
                    _mech = Mechanic.Downpour;
                    _expireSec = nowSec + FallbackTimeoutSec;
                }
                else if (cast.ActionId == AidChakram)
                {
                    _mech = Mechanic.Chakram;
                    _expireSec = nowSec + FallbackTimeoutSec;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25338u && _mech != Mechanic.None)
                    _avoidSquares = true;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_mech != Mechanic.None && world.NowSec > _expireSec)
                {
                    _mech = Mechanic.None;
                    _avoidSquares = false;
                    _expireSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_mech == Mechanic.None)
                    return;

                var hasStatus = world.HasStatus(world.Player.EntityId, SidBreathless) || world.HasStatus(world.Player.EntityId, SidMinimum);
                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

                if (_mech == Mechanic.Downpour)
                {
                    if (hasStatus)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = ToadSquare,
                            RadiusYalms = 3.5f,
                            TargetPartyMask = mask,
                            Weight = 6f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 2f,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var h = HazardSpec.Rect(ToadSquare, 0f, 4f, 4f, world.NowSec, world.NowSec + 1.5f, backLengthYalms: 4f, id: AidDownpour, actionId: AidDownpour);
                        sink.SubmitHazard(in h);
                    }
                    var miniH = HazardSpec.Rect(MiniSquare, 0f, 4f, 4f, world.NowSec, world.NowSec + 1.5f, backLengthYalms: 4f, id: AidChakram, actionId: AidChakram);
                    sink.SubmitHazard(in miniH);
                }
                else
                {
                    if (!_avoidSquares && !hasStatus)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = MiniSquare,
                            RadiusYalms = 3.5f,
                            TargetPartyMask = mask,
                            Weight = 6f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 2f,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var h = HazardSpec.Rect(MiniSquare, 0f, 4f, 4f, world.NowSec, world.NowSec + 1.5f, backLengthYalms: 4f, id: AidChakram, actionId: AidChakram);
                        sink.SubmitHazard(in h);
                    }
                    var toadH = HazardSpec.Rect(ToadSquare, 0f, 4f, 4f, world.NowSec, world.NowSec + 1.5f, backLengthYalms: 4f, id: AidDownpour, actionId: AidDownpour);
                    sink.SubmitHazard(in toadH);
                }
            }
        }
    }

    private sealed class D023AnimaModule : EncounterModule
    {
        private static readonly Vector2 UpperArenaCenter = new(0f, -180f);
        private static readonly Vector2 LowerArenaCenter = new(0f, -400f);

        public D023AnimaModule()
            : base(ArenaBoundsSpec.Rect(UpperArenaCenter, 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D02TowerOfBabil/D023Anima.cs
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(new BoundlessPainComponent(this));
            ActivatePersistentComponent(new CoffinScratchComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25356u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 25352u, 6f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25357u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24168u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new TetherComponent(this, 17u, TetherMechanicKind.StretchTether, distanceYalms: 33f, durationSec: 7.9f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25343u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new UpperArenaVoidzoneComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25344u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25359u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ArenaChangeComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void Reset() => Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(UpperArenaCenter, 19.5f, 19.5f));

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x03)
                    return;
                if (mapEffect.State == 0x00020001u)
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(LowerArenaCenter, 19.5f, 19.5f));
                else if (mapEffect.State == 0x00080004u)
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(UpperArenaCenter, 19.5f, 19.5f));
            }
        }

        private sealed class UpperArenaVoidzoneComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const float LowerArenaZThreshold = -300f;
            private readonly VoidzoneComponent _inner = new(module, 1f, entityDataId: 13311u, dropActionId: 0u);
            private bool _inLowerArena;

            public override void Reset()
            {
                _inLowerArena = false;
                _inner.Reset();
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x03)
                    return;
                if (mapEffect.State == 0x00020001u)
                {
                    _inLowerArena = true;
                    _inner.Reset();
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    _inLowerArena = false;
                }
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (!_inLowerArena && actor.PosXZ.Y >= LowerArenaZThreshold)
                    _inner.OnActorCreated(in actor, nowSec);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => _inner.OnActorDestroyed(in actor, nowSec);
            public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec) => _inner.OnActorEState(in actor, state, nowSec);
            public override void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec) => _inner.OnActorEventStateChanged(in actor, oldState, newState, nowSec);
            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnEventCast(in caster, in cast, nowSec);

            public override void Update(in EncounterWorldView world)
            {
                var nowInLower = world.Arena.CenterXZ.Y < LowerArenaZThreshold
                    || world.Player.PosXZ.Y < LowerArenaZThreshold
                    || (world.HasPrimaryBoss && world.PrimaryBoss.PosXZ.Y < LowerArenaZThreshold);
                if (nowInLower)
                {
                    if (!_inLowerArena)
                    {
                        _inLowerArena = true;
                        _inner.Reset();
                    }
                    return;
                }
                if (_inLowerArena)
                    _inLowerArena = false;
                _inner.Update(in world);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_inLowerArena)
                    return;
                _inner.Emit(in world, sink);
            }
        }

        private sealed class BoundlessPainComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const float FallbackTimeoutSec = 18f;
            private bool _active;
            private int _numCasts;
            private float _expireSec;

            public override void Reset()
            {
                _active = false;
                _numCasts = 0;
                _expireSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(26229u);
                sink.RegisterOwnedActionId(25348u);
                sink.RegisterOwnedActionId(25349u);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 26229u)
                {
                    _active = true;
                    _numCasts = 0;
                    _expireSec = nowSec + FallbackTimeoutSec;
                }
                else if (cast.ActionId is 25348u or 25349u && _active)
                {
                    if (++_numCasts >= 20)
                    {
                        _active = false;
                        _numCasts = 0;
                        _expireSec = 0f;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _expireSec)
                {
                    _active = false;
                    _numCasts = 0;
                    _expireSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var center = world.Arena.CenterXZ;
                var c = HazardSpec.Circle(center, 18f, world.NowSec, world.NowSec + 1.5f, id: 25348u, dangerWeight: 2.5f, actionId: 25348u);
                var r = HazardSpec.Rect(center, 0f, 20f, 20f, world.NowSec, world.NowSec + 1.5f, id: 25349u, dangerWeight: 1.5f, actionId: 25349u);
                sink.SubmitHazard(in c);
                sink.SubmitHazard(in r);
            }
        }

        private sealed class CoffinScratchComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly ChasingAoeComponent _inner = new(module, 25358u, 21239u, 3f, 1.0f, 5, iconId: 197u);

            public override void Reset() => _inner.Reset();
            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec) => _inner.OnEventIcon(in actor, iconId, targetEntityId, nowSec);
            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnEventCast(in caster, in cast, nowSec);
            public override void Update(in EncounterWorldView world) => _inner.Update(in world);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25359u)
                    _inner.Reset();
                else
                    _inner.OnCastStarted(in caster, in cast, nowSec);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
        }
    }
}
