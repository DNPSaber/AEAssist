using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D09alzadaalsLegacy;

/// <summary>
/// Hand-verified encounter script from BossModReborn CFC 844 for duty 'd09alzadaals_legacy' (Territory 1050).
/// </summary>
public sealed class D09alzadaalsLegacyEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d09alzadaals_legacy";
    public const uint MapTerritoryId = 1050u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D09alzadaalsLegacyEncounterScript()
    {
        RegisterBoss(new D093KapikuluModule(), [0x36C1u]);
        RegisterBoss(new D092ArmoredChariotModule(), [0x386Cu]);
        RegisterBoss(new D091AmbujamModule(), [0x3879u]);
    }

    private sealed class D093KapikuluModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(110f, -68f);
        private static readonly ArenaBoundsSpec StartingArena = ArenaBoundsSpec.Rect(ArenaCenterXZ, 19.5f, 24.5f, 0f);
        private static readonly ArenaBoundsSpec ShrunkArena = ArenaBoundsSpec.Rect(ArenaCenterXZ, 15f, 20f, 0f);

        public D093KapikuluModule()
            : base(StartingArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D09AlzadaalsLegacy/D093Kapikulu.cs
            ActivatePersistentComponent(new BillowingBoltsArenaChangeComponent(this));
            ActivatePersistentComponent(new ManaExplosionComponent(this));
            ActivatePersistentComponent(new SpikeTrapsComponent(this));
            ActivatePersistentComponent(new SpinningHintsComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 28525u, 5f, suppressHeadmarkerId: 96u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 28527u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 161u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28529u, HazardShape.Rect, 5f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28520u, HazardShape.Rect, 60f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 28528u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 28530u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class BillowingBoltsArenaChangeComponent : EncounterComponent
        {
            private const uint AidBillowingBolts = 28528u;

            public BillowingBoltsArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset() => Module.ClearArenaModifier(10);

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBillowingBolts && Module.CurrentBounds.HalfLength > 24f)
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ShrunkArena);
            }

            public override void Update(in EncounterWorldView world)
            {
                if ((!world.Player.InCombat || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead)) && Module.CurrentBounds.HalfLength <= 24f)
                    Reset();
            }
        }

        private sealed class ManaExplosionComponent : EncounterComponent
        {
            private enum Pattern : byte { None, Pattern1, Pattern2 }

            private const uint TetherManaExplosion = 188u;
            private const uint AidManaExplosion = 28523u;
            private const float CircleRadius = 15f;

            private static readonly Vector2[] Set1 = [new(119f, -68f), new(101f, -86f), new(101f, -50f)];
            private static readonly Vector2[] Set2 = [new(119f, -50f), new(101f, -68f), new(119f, -86f)];

            private Pattern _pattern;
            private ulong _targetId;
            private float _activationSec;
            private float _startSec;
            private int _activeCount;
            private Vector2[]? _activeSet;

            public ManaExplosionComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _pattern = Pattern.None;
                _targetId = 0UL;
                _activeCount = 0;
                _activeSet = null;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidManaExplosion);
                sink.RegisterOwnedTetherId(TetherManaExplosion);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == TetherManaExplosion)
                {
                    _targetId = tether.TargetEntityId;
                    _startSec = nowSec;
                    _activationSec = nowSec + 11.5f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State == 0x00020001u)
                {
                    if (mapEffect.Index == 0x0D)
                        _pattern = Pattern.Pattern1;
                    else if (mapEffect.Index == 0x09)
                        _pattern = Pattern.Pattern2;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidManaExplosion)
                {
                    _pattern = Pattern.None;
                    _activeCount = 0;
                    _activeSet = null;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_activeCount > 0 && world.NowSec > _activationSec + 1.5f)
                {
                    _activeCount = 0;
                    _activeSet = null;
                    _pattern = Pattern.None;
                }

                if (_targetId == 0UL || _pattern == Pattern.None)
                    return;

                if (!world.TryFindActor(_targetId, out var target))
                    return;

                var z = target.PosXZ.Y;
                if (MathF.Abs(z - (-45.5f)) <= 0.5f)
                {
                    _activeSet = _pattern == Pattern.Pattern1 ? Set1 : Set2;
                    _activeCount = 3;
                    _targetId = 0UL;
                }
                else if (MathF.Abs(z - (-90.5f)) <= 0.5f)
                {
                    _activeSet = _pattern == Pattern.Pattern1 ? Set2 : Set1;
                    _activeCount = 3;
                    _targetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_activeCount == 0 || _activeSet is null)
                    return;

                for (var i = 0; i < _activeCount; i++)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        _activeSet[i], CircleRadius, _startSec, _activationSec,
                        HazardCertainty.DeterministicStatic, 0UL, 0x093E0000u + (uint)i, dangerWeight: 2f, actionId: AidManaExplosion));
                }
            }
        }

        private sealed class SpikeTrapsComponent : EncounterComponent
        {
            private const uint AidTraps = 28519u;
            private const int MaxTraps = 12;

            private struct TrapEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public uint HazardId;
                public float StartSec;
                public float EndSec;
            }

            private readonly TrapEntry[] _traps = new TrapEntry[MaxTraps];
            private int _count;
            private uint _seq = 1u;

            public SpikeTrapsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_traps, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTraps);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTraps || _count >= MaxTraps)
                    return;

                _traps[_count++] = new TrapEntry
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    HazardId = 0x093F0000u + _seq++,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f
                };
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x01 && mapEffect.State is 0x00400004u or 0x00800004u or 0x00080004u)
                {
                    Array.Clear(_traps, 0, _count);
                    _count = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _traps[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        t.OriginXZ, t.FacingRad, 6f, 3f, t.StartSec, MathF.Max(t.EndSec, world.NowSec + 0.5f),
                        id: t.HazardId, dangerWeight: 2f, actionId: AidTraps));
                }
            }
        }

        private sealed class SpinningHintsComponent : EncounterComponent
        {
            private const uint AidSpinOut = 28515u;
            private const uint AidSpinPull = 28516u;
            private const uint AidBastingBlade = 28520u;
            private const uint SidSpinning = 2973u;

            private bool _spinning;
            private int _numBlades;
            private float _startSec;
            private float _endSec;

            public SpinningHintsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _spinning = false;
                _numBlades = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSpinOut);
                sink.RegisterOwnedActionId(AidSpinPull);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidSpinning)
                {
                    _numBlades = 0;
                    if (actor.IsLocalPlayer)
                    {
                        _spinning = true;
                        _startSec = nowSec;
                        _endSec = nowSec + MathF.Max(1f, status.RemainingSec);
                    }
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && status.StatusId == SidSpinning)
                    _spinning = false;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBastingBlade)
                    _numBlades++;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_spinning && !world.HasStatus(world.Player.EntityId, SidSpinning))
                    return;

                Vector2 targetXZ;
                if (_numBlades == 0)
                {
                    // Pick nearest of the 4 BMR safe launch spots
                    var d0 = ArenaCenterXZ + new Vector2(0f, -5f);
                    var d1 = ArenaCenterXZ + new Vector2(0f, 14f);
                    var dir = new Vector2(14f, 0f);
                    ReadOnlySpan<Vector2> candidates = [d0 + dir, d0 - dir, d1 + dir, d1 - dir];

                    var playerPos = world.Player.PosXZ;
                    targetXZ = candidates[0];
                    var bestDistSq = Vector2.DistanceSquared(playerPos, candidates[0]);
                    for (var i = 1; i < candidates.Length; i++)
                    {
                        var dSq = Vector2.DistanceSquared(playerPos, candidates[i]);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            targetXZ = candidates[i];
                        }
                    }
                }
                else
                {
                    targetXZ = ArenaCenterXZ + new Vector2(0f, -10f);
                }

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = targetXZ,
                    RadiusYalms = 1.0f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 8f,
                    StartSec = _startSec,
                    EndSec = MathF.Max(_endSec, world.NowSec + 1f),
                    DeadbandYalms = 0.75f,
                    IsMandatory = true
                });
            }
        }
    }

    private sealed class D092ArmoredChariotModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(0f, -182f);

        public D092ArmoredChariotModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D09AlzadaalsLegacy/D092ArmoredChariot.cs
            ActivatePersistentComponent(new VoidzoneCenterComponent(this));
            ActivatePersistentComponent(new AssaultCannonComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 29555u, 6f, suppressHeadmarkerId: 329u, defaultDurationSec: 8.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 28446u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 28447u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class VoidzoneCenterComponent : EncounterComponent
        {
            private const uint OidVoidzone = 0x1EB69Cu;
            private const uint AidArticulatedBits = 28441u;

            private bool _active;
            private float _startSec;
            private float _endSec;

            public VoidzoneCenterComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidArticulatedBits);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidArticulatedBits)
                {
                    _active = true;
                    _startSec = nowSec;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 0.8f;
                }
            }

            public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
            {
                if (state == 0x0004 && actor.DataId == OidVoidzone)
                    _active = false;
            }

            public override void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec)
            {
                if (newState == 0x0004 && actor.DataId == OidVoidzone)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                sink.SubmitHazard(HazardSpec.Circle(
                    ArenaCenterXZ, 6f, _startSec, MathF.Max(_endSec, world.NowSec + 1.0f),
                    HazardCertainty.DeterministicStatic, 0UL, 0x092B0001u, dangerWeight: 2f, actionId: AidArticulatedBits));
            }
        }

        private sealed class AssaultCannonComponent : EncounterComponent
        {
            private enum WaveType : byte { None, OneWave, TwoWaves }

            private const uint OidBoss = 0x386Cu;
            private const uint AidAssaultCannonVisual1 = 28442u;
            private const uint AidAssaultCannonVisual2 = 28443u;
            private const uint AidAssaultCannonLong = 28444u;
            private const uint AidAssaultCannonShort = 28445u;
            private const uint AidCannonReflectionVisual = 28454u;
            private const uint AidCannonReflection = 28455u;
            private const uint AidAssail1Wave = 28456u;
            private const uint AidAssail2Waves = 28457u;
            private const uint SidCannonOrder = 2552u;

            // BMR intercardinal angles: [0]=-45(SW), [1]=+45(SE), [2]=+135(NE), [3]=-135(NW)
            private const float AngleSW = -45.003f * (MathF.PI / 180f);
            private const float AngleSE = 44.998f * (MathF.PI / 180f);
            private const float AngleNE = 134.999f * (MathF.PI / 180f);
            private const float AngleNW = -135.005f * (MathF.PI / 180f);
            private const float ConeHalfAngle = 45f * (MathF.PI / 180f);

            private static readonly Vector2[] CornerPositions =
            [
                new(-20.5f, -202.5f),
                new(20.5f, -161.5f),
                new(-20.5f, -161.5f),
                new(20.5f, -202.5f)
            ];

            private struct ConeEntry
            {
                public float FacingRad;
                public uint HazardId;
                public float StartSec;
                public float EndSec;
            }

            private struct RectEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public uint HazardId;
                public float StartSec;
                public float EndSec;
            }

            private readonly ConeEntry[] _cones = new ConeEntry[8];
            private int _coneCount;
            private readonly RectEntry[] _rects = new RectEntry[8];
            private int _rectCount;
            private readonly ulong[] _activeDrudges = new ulong[16];
            private int _drudgeCount;

            private WaveType _waveType;
            private int _numCastsReflections;
            private int _numCastsCannons;
            private bool _pendingOneWaveRects;
            private float _pendingOneWaveStartSec;
            private float _pendingOneWaveEndSec;
            private uint _seq = 1u;

            public AssaultCannonComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_cones, 0, _coneCount);
                Array.Clear(_rects, 0, _rectCount);
                Array.Clear(_activeDrudges, 0, _drudgeCount);
                _coneCount = 0;
                _rectCount = 0;
                _drudgeCount = 0;
                _waveType = WaveType.None;
                _numCastsReflections = 0;
                _numCastsCannons = 0;
                _pendingOneWaveRects = false;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAssaultCannonVisual1);
                sink.RegisterOwnedActionId(AidAssaultCannonVisual2);
                sink.RegisterOwnedActionId(AidAssaultCannonLong);
                sink.RegisterOwnedActionId(AidAssaultCannonShort);
                sink.RegisterOwnedActionId(AidCannonReflectionVisual);
                sink.RegisterOwnedActionId(AidCannonReflection);
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (timelineId == 0x1E43)
                {
                    AddDrudge(actor.EntityId);
                }
                else if (timelineId == 0x1E39)
                {
                    RemoveDrudge(actor.EntityId);
                }
            }

            public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
            {
                if (actor.DataId != OidBoss || _coneCount != 0 || newState is not (4 or 5))
                    return;

                if (_waveType == WaveType.TwoWaves)
                {
                    var endFirst = nowSec + 7.1f;
                    var endSecond = nowSec + 15.0f;
                    if (newState == 4)
                    {
                        AddCone(AngleNE, nowSec, endFirst);
                        AddCone(AngleSW, nowSec, endFirst);
                        AddCone(AngleNW, nowSec, endSecond);
                        AddCone(AngleSE, nowSec, endSecond);
                    }
                    else
                    {
                        AddCone(AngleNW, nowSec, endFirst);
                        AddCone(AngleSE, nowSec, endFirst);
                        AddCone(AngleNE, nowSec, endSecond);
                        AddCone(AngleSW, nowSec, endSecond);
                    }
                }
                else if (_waveType == WaveType.OneWave)
                {
                    var end = nowSec + 6.9f;
                    if (newState == 4)
                    {
                        AddCone(AngleNE, nowSec, end);
                        AddCone(AngleSW, nowSec, end);
                    }
                    else
                    {
                        AddCone(AngleNW, nowSec, end);
                        AddCone(AngleSE, nowSec, end);
                    }
                    _pendingOneWaveRects = true;
                    _pendingOneWaveStartSec = nowSec;
                    _pendingOneWaveEndSec = end;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidCannonOrder)
                {
                    var delay = status.ExtraParam == 0x180 ? 6.9f : 15.0f;
                    InsertRectSorted(actor.PosXZ, actor.FacingRad, 28f, nowSec, nowSec + delay);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidAssail1Wave)
                {
                    _waveType = WaveType.OneWave;
                }
                else if (cast.ActionId == AidAssail2Waves)
                {
                    _waveType = WaveType.TwoWaves;
                }
                else if (_waveType == WaveType.TwoWaves)
                {
                    if (cast.ActionId == AidCannonReflection && _coneCount > 0)
                    {
                        if (++_numCastsReflections == 14)
                        {
                            RemoveFrontCones(2);
                            _numCastsReflections = 0;
                            if (_coneCount == 0)
                                _waveType = WaveType.None;
                        }
                    }
                    else if (cast.ActionId == AidAssaultCannonShort && _rectCount > 0)
                    {
                        if (++_numCastsCannons == 14)
                        {
                            RemoveFrontRects(2);
                            _numCastsCannons = 0;
                        }
                    }
                }
                else if (_waveType == WaveType.OneWave)
                {
                    if (cast.ActionId == AidCannonReflection && ++_numCastsReflections == 14)
                    {
                        Array.Clear(_cones, 0, _coneCount);
                        Array.Clear(_rects, 0, _rectCount);
                        _coneCount = 0;
                        _rectCount = 0;
                        _numCastsReflections = 0;
                        _waveType = WaveType.None;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingOneWaveRects)
                {
                    _pendingOneWaveRects = false;
                    for (var i = 0; i < _drudgeCount; i++)
                    {
                        if (world.TryFindActor(_activeDrudges[i], out var drudge))
                        {
                            var length = IsCornerPosition(drudge.PosXZ) ? 28f : 40f;
                            InsertRectSorted(drudge.PosXZ, drudge.FacingRad, length, _pendingOneWaveStartSec, _pendingOneWaveEndSec);
                        }
                    }
                }

                // Fallback expiry in case hit events are missed
                while (_coneCount > 0 && world.NowSec > _cones[0].EndSec + 2.5f)
                    RemoveFrontCones(1);
                while (_rectCount > 0 && world.NowSec > _rects[0].EndSec + 2.5f)
                    RemoveFrontRects(1);
                if (_coneCount == 0 && _rectCount == 0 && _waveType != WaveType.None && _numCastsReflections == 0 && _numCastsCannons == 0)
                    _waveType = WaveType.None;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_coneCount == 0 && _rectCount == 0)
                    return;

                var isTwoWaves = _waveType == WaveType.TwoWaves;
                var maxCones = isTwoWaves && _coneCount > 2 ? 2 : _coneCount;
                var maxRects = isTwoWaves && _rectCount > 2 ? 2 : _rectCount;

                for (var i = 0; i < maxCones; i++)
                {
                    ref readonly var c = ref _cones[i];
                    sink.SubmitHazard(HazardSpec.Cone(
                        ArenaCenterXZ, c.FacingRad, 30f, ConeHalfAngle, c.StartSec, c.EndSec,
                        id: c.HazardId, dangerWeight: 2f, actionId: AidCannonReflection));
                }

                for (var i = 0; i < maxRects; i++)
                {
                    ref readonly var r = ref _rects[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        r.OriginXZ, r.FacingRad, r.Length, 4f, r.StartSec, r.EndSec,
                        id: r.HazardId, dangerWeight: 2f, actionId: AidAssaultCannonShort));
                }
            }

            private static bool IsCornerPosition(Vector2 pos)
            {
                for (var i = 0; i < CornerPositions.Length; i++)
                {
                    if (Vector2.DistanceSquared(pos, CornerPositions[i]) <= 1.0f)
                        return true;
                }
                return false;
            }

            private void AddDrudge(ulong id)
            {
                for (var i = 0; i < _drudgeCount; i++)
                {
                    if (_activeDrudges[i] == id)
                        return;
                }
                if (_drudgeCount < _activeDrudges.Length)
                    _activeDrudges[_drudgeCount++] = id;
            }

            private void RemoveDrudge(ulong id)
            {
                for (var i = _drudgeCount - 1; i >= 0; i--)
                {
                    if (_activeDrudges[i] == id)
                    {
                        var rem = _drudgeCount - i - 1;
                        if (rem > 0)
                            Array.Copy(_activeDrudges, i + 1, _activeDrudges, i, rem);
                        _activeDrudges[--_drudgeCount] = 0UL;
                    }
                }
            }

            private void AddCone(float facingRad, float startSec, float endSec)
            {
                if (_coneCount >= _cones.Length)
                    return;
                _cones[_coneCount++] = new ConeEntry
                {
                    FacingRad = facingRad,
                    HazardId = 0x092C0000u + _seq++,
                    StartSec = startSec,
                    EndSec = endSec
                };
            }

            private void InsertRectSorted(Vector2 origin, float facingRad, float length, float startSec, float endSec)
            {
                if (_rectCount >= _rects.Length)
                    return;
                var entry = new RectEntry
                {
                    OriginXZ = origin,
                    FacingRad = facingRad,
                    Length = length,
                    HazardId = 0x092D0000u + _seq++,
                    StartSec = startSec,
                    EndSec = endSec
                };

                var insertAt = _rectCount;
                while (insertAt > 0 && _rects[insertAt - 1].EndSec > endSec)
                {
                    _rects[insertAt] = _rects[insertAt - 1];
                    insertAt--;
                }
                _rects[insertAt] = entry;
                _rectCount++;
            }

            private void RemoveFrontCones(int count)
            {
                var n = Math.Min(count, _coneCount);
                var rem = _coneCount - n;
                if (rem > 0)
                    Array.Copy(_cones, n, _cones, 0, rem);
                Array.Clear(_cones, rem, n);
                _coneCount = rem;
            }

            private void RemoveFrontRects(int count)
            {
                var n = Math.Min(count, _rectCount);
                var rem = _rectCount - n;
                if (rem > 0)
                    Array.Copy(_rects, n, _rects, 0, rem);
                Array.Clear(_rects, rem, n);
                _rectCount = rem;
            }
        }
    }

    private sealed class D091AmbujamModule : EncounterModule
    {
        // BMR arena is a static 23-vertex slightly oval polygon centered at (124.05, -89.88)
        private static readonly Vector2 ArenaCenterXZ = new(124.05f, -89.88f);

        public D091AmbujamModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 19.0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D09AlzadaalsLegacy/D091Ambujam.cs
            ActivatePersistentComponent(new ToxinShowerCorrosiveVenomComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29467u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29556u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 28512u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ToxinShowerCorrosiveVenomComponent : EncounterComponent
        {
            private const uint AidCorrosiveVenom = 29158u;
            private const uint AidToxinShower = 28508u;
            private const float CircleRadius = 21f;
            private const int MaxEntries = 8;

            private struct CircleEntry
            {
                public Vector2 OriginXZ;
                public uint HazardId;
                public float StartSec;
                public float EndSec;
            }

            private readonly CircleEntry[] _queue = new CircleEntry[MaxEntries];
            private int _count;
            private uint _seq = 1u;

            public ToxinShowerCorrosiveVenomComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_queue, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCorrosiveVenom);
                sink.RegisterOwnedActionId(AidToxinShower);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                Vector2 pos;
                if (mapEffect.Index == 0x11)
                {
                    pos = mapEffect.State switch
                    {
                        0x00080004u => new Vector2(117f, -97f),
                        0x00800004u => new Vector2(131f, -83f),
                        0x00200004u => new Vector2(131f, -97f),
                        0x02000004u => new Vector2(117f, -83f),
                        _ => default
                    };
                }
                else if (mapEffect.Index == 0x10)
                {
                    pos = mapEffect.State switch
                    {
                        0x00200004u => new Vector2(109f, -90f),
                        0x02000004u => new Vector2(139f, -90f),
                        0x00080004u => new Vector2(124f, -75f),
                        0x00800004u => new Vector2(124f, -105f),
                        _ => default
                    };
                }
                else
                {
                    return;
                }

                if (pos == default || _count >= MaxEntries)
                    return;

                var nowSec = mapEffect.ObservedAtSec;
                _queue[_count++] = new CircleEntry
                {
                    OriginXZ = pos,
                    HazardId = 0x091A0000u + _seq++,
                    StartSec = nowSec,
                    EndSec = nowSec + 10.5f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is AidCorrosiveVenom or AidToxinShower)
                    Dequeue();
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _queue[0].EndSec + 1.5f)
                    Dequeue();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _queue[i];
                    sink.SubmitHazard(HazardSpec.Circle(
                        e.OriginXZ, CircleRadius, e.StartSec, e.EndSec,
                        HazardCertainty.DeterministicStatic, 0UL, e.HazardId, dangerWeight: 2f));
                }
            }

            private void Dequeue()
            {
                var rem = _count - 1;
                if (rem > 0)
                    Array.Copy(_queue, 1, _queue, 0, rem);
                _queue[--_count] = default;
            }
        }
    }
}
