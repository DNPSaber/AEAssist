using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D06deadEnds;

/// <summary>
/// Generated from BossModReborn CFC 792 for duty 'd06dead_ends' (Territory 973).
/// </summary>
public sealed class D06deadEndsEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d06dead_ends";
    public const uint MapTerritoryId = 973u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D06deadEndsEncounterScript()
    {
        RegisterBoss(new D061CausticGrebuloffModule(), [0x34C4u]);
        RegisterBoss(new D062PeacekeeperModule(), [0x34C6u]);
        RegisterBoss(new D063RalaModule(), [0x34C7u]);
    }

    private sealed class D061CausticGrebuloffModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(266.5f, -178f);

        public D061CausticGrebuloffModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D06DeadEnds/D061CausticGrebuloff.cs
            var mist = new NecroticFluidMistComponent(this);
            var wave = new WaveOfNauseaComponent(this, mist);
            mist.BindWave(wave);
            ActivatePersistentComponent(new CertainSolitudeComponent(this));
            ActivatePersistentComponent(mist);
            ActivatePersistentComponent(wave);
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25918u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 25922u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 62u, defaultDurationSec: 5.2f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 25924u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5.2f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25916u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25920u, HeadmarkerId = 218u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 2965u, Severity = 4, HintCode = "cleanse" },
            ]));
        }

        private sealed class CertainSolitudeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SidCraven = 2966u;
            private ulong _anchorId;
            private float _endSec;

            public override void Reset() => _anchorId = 0UL;

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidCraven && _anchorId == 0UL)
                {
                    _anchorId = actor.EntityId;
                    _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_anchorId == 0UL)
                    return;

                var anyHas = false;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    if (world.Party[i].IsAlive && world.HasStatus(world.Party[i].EntityId, SidCraven))
                    {
                        anyHas = true;
                        break;
                    }
                }
                if (!anyHas)
                {
                    _anchorId = 0UL;
                    return;
                }

                if (world.TryFindActor(_anchorId, out var anchor))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = anchor.PosXZ,
                        RadiusYalms = 1.5f,
                        TargetEntityId = anchor.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = MathF.Max(world.NowSec + 0.5f, _endSec),
                        IsMandatory = true
                    });
                }
            }
        }

        private sealed class NecroticFluidMistComponent(EncounterModule module) : EncounterComponent(module)
        {
            public enum WindPattern : byte { None, Southward, Northward }
            private struct ExaLine
            {
                public uint WaveId;
                public Vector2 NextPosXZ;
                public Vector2 DirectionXZ;
                public float NextHitSec;
                public int ExplosionsLeft;
            }

            private readonly ExaLine[] _lines = new ExaLine[16];
            private int _count;
            private uint _seq = 1u;
            private WaveOfNauseaComponent? _wave;

            public WindPattern CurrentWind { get; private set; }
            public int LineCount => _count;
            public void BindWave(WaveOfNauseaComponent wave) => _wave = wave;

            public override void Reset()
            {
                _count = 0;
                _seq = 1u;
                CurrentWind = WindPattern.None;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(25919u);
                sink.RegisterOwnedActionId(28348u);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x2B)
                    return;
                if (mapEffect.State == 0x00020080u)
                    CurrentWind = WindPattern.Southward;
                else if (mapEffect.State == 0x00200040u)
                    CurrentWind = WindPattern.Northward;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 25919u || CurrentWind == WindPattern.None || _count >= _lines.Length)
                    return;

                var pos = caster.PosXZ;
                var num = CurrentWind == WindPattern.Southward
                    ? GetSouthExplosions(pos, Module.CurrentBounds.CenterXZ)
                    : GetNorthExplosions(pos, Module.CurrentBounds.CenterXZ);
                var dir = CurrentWind == WindPattern.Southward ? new Vector2(0f, 1f) : new Vector2(0f, -1f);
                _lines[_count++] = new ExaLine
                {
                    WaveId = 25919u ^ (_seq++ * 2654435761u),
                    NextPosXZ = pos,
                    DirectionXZ = dir,
                    NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f,
                    ExplosionsLeft = num
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (25919u or 28348u))
                    return;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) > 1f)
                        continue;
                    _lines[i].ExplosionsLeft--;
                    if (_lines[i].ExplosionsLeft <= 0)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0) Array.Copy(_lines, i + 1, _lines, i, rem);
                        _count--;
                    }
                    else
                    {
                        _lines[i].NextPosXZ += _lines[i].DirectionXZ * 6f;
                        _lines[i].NextHitSec = nowSec + 2f;
                    }
                    if (_count == 0)
                        CurrentWind = WindPattern.None;
                    return;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_wave is { IsActive: true })
                    return;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var l = ref _lines[i];
                    sink.SubmitTrailingWave(new TrailingWaveSpec
                    {
                        WaveId = l.WaveId,
                        OriginXZ = l.NextPosXZ,
                        DirectionXZ = l.DirectionXZ,
                        RadiusYalms = 6f,
                        StepDistanceYalms = 6f,
                        IntervalSec = 2f,
                        FirstHitAtSec = l.NextHitSec,
                        RemainingSteps = Math.Min(l.ExplosionsLeft, 5)
                    });
                }
            }

            private static int GetSouthExplosions(Vector2 pos, Vector2 center) => pos.Y switch
            {
                -184.5f => 3,
                -187.5f => 4,
                -191.4f => 5,
                -194.5f => 6,
                -196.9f => 7,
                _ => pos.Y > -178f ? 1 : (Vector2.DistanceSquared(pos, center) > 100f && MathF.Abs(pos.Y + 178f) < 0.5f) ? 3 : 4
            };

            private static int GetNorthExplosions(Vector2 pos, Vector2 center) => pos.Y switch
            {
                -171.5f => 3,
                -168.5f => 4,
                -164.6f => 5,
                -161.5f => 6,
                -159.1f => 7,
                _ => pos.Y < -178f ? 1 : (Vector2.DistanceSquared(pos, center) > 100f && MathF.Abs(pos.Y + 178f) < 0.5f) ? 3 : 4
            };
        }

        private sealed class WaveOfNauseaComponent(EncounterModule module, NecroticFluidMistComponent mist) : EncounterComponent(module)
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _endSec;

            public bool IsActive => _active;

            public override void Reset() => _active = false;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(28347u);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 28347u)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 28347u)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var start = MathF.Max(world.NowSec, _endSec - 0.35f);
                var donut = HazardSpec.Donut(_originXZ, 6f, 40f, start, _endSec, id: 28347u, dangerWeight: 3f, actionId: 28347u);
                sink.SubmitHazard(in donut);

                if (mist.CurrentWind == NecroticFluidMistComponent.WindPattern.Southward)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _originXZ + new Vector2(0f, -3.5f),
                        RadiusYalms = 2f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
                else if (mist.CurrentWind == NecroticFluidMistComponent.WindPattern.Northward)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _originXZ + new Vector2(0f, 3.5f),
                        RadiusYalms = 2f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }
        }
    }

    private sealed class D062PeacekeeperModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-105f, -210f);
        private static readonly ArenaBoundsSpec StartingBounds = ArenaBoundsSpec.CustomMultiDiff(
            ArenaCenter,
            19.4f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(-105f, -229f), 20f, 0.78f),
                ArenaCutout.Rect(new Vector2(-105f, -190f), 20f, 1.1f),
            ]);
        private static readonly ArenaBoundsSpec SmallerBounds = ArenaBoundsSpec.Circle(ArenaCenter, 16f);

        public D062PeacekeeperModule()
            : base(StartingBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D06DeadEnds/D062Peacekeeper.cs
            ActivatePersistentComponent(new DecimationArenaChangeComponent(this));
            ActivatePersistentComponent(new EclipsingExhaustKnockbackComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 46f, 5f, actionId: 25935u, iconId: 230u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28352u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25934u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25927u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 25928u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 28359u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 2012663u, dropActionId: 28360u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25931u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25936u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class DecimationArenaChangeComponent(EncounterModule module) : EncounterComponent(module)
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
                if (mapEffect.Index == 0x17 && mapEffect.State == 0x00020001u)
                {
                    _donutActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, SmallerBounds);
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25936u && Module.CurrentBounds.HalfWidthOrRadius > 16f)
                {
                    _donutActive = true;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.4f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (_donutActive && endSec > world.NowSec)
                {
                    var spec = HazardSpec.Donut(ArenaCenter, 16f, 20f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: 25936u, dangerWeight: 3f, actionId: 25936u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class EclipsingExhaustKnockbackComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly KnockbackComponent _inner = new(module, 25931u, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: false);
            private readonly Vector2[] _peacefireOrigins = new Vector2[8];
            private int _peacefireCount;
            private bool _kbActive;
            private float _kbEndSec;

            public override void Reset()
            {
                _inner.Reset();
                _peacefireCount = 0;
                _kbActive = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                _inner.OnCastStarted(in caster, in cast, nowSec);
                if (cast.ActionId == 25931u)
                {
                    _kbActive = true;
                    _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                }
                else if (cast.ActionId == 25934u && _peacefireCount < _peacefireOrigins.Length)
                {
                    _peacefireOrigins[_peacefireCount++] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                _inner.OnCastFinished(in caster, in cast, nowSec);
                if (cast.ActionId == 25931u)
                    _kbActive = false;
                else if (cast.ActionId == 25934u && _peacefireCount > 0)
                    _peacefireCount = 0;
            }

            public override void Update(in EncounterWorldView world) => _inner.Update(in world);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                _inner.Emit(in world, sink);
                if (!_kbActive)
                    return;

                const float halfAngle = 36f * (MathF.PI / 180f);
                var start = MathF.Max(world.NowSec, _kbEndSec - 0.35f);
                for (var i = 0; i < _peacefireCount; i++)
                {
                    var d = _peacefireOrigins[i] - ArenaCenter;
                    if (d.LengthSquared() < 1e-4f)
                        continue;
                    var facing = MathF.Atan2(d.X, d.Y);
                    var cone = HazardSpec.Cone(ArenaCenter, facing, 16f, halfAngle, start, _kbEndSec, id: 25931u + 1u + (uint)i, actionId: 25931u);
                    sink.SubmitHazard(in cone);
                }
            }
        }
    }

    private sealed class D063RalaModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(-380f, -135f),
            19.4f,
            0f,
            [ArenaCutout.Rect(new Vector2(-380f, -114.25f), 20f, 2f)]);

        public D063RalaModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D06DeadEnds/D063Rala.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25943u, HazardShape.Cone, 45f, MathF.PI * 0.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25944u, HazardShape.Cone, 45f, MathF.PI * 0.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 25946u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 62u, defaultDurationSec: 5.4f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 25948u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5.4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25940u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25951u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25939u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.HealCheck, ActionId = 0u, StatusId = 1769u, Severity = 5, HintCode = "doom_heal_full" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25950u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25949u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }
}
