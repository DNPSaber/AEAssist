using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D13lunarSubterrane;

/// <summary>
/// Generated from BossModReborn CFC 823 for duty 'd13lunar_subterrane' (Territory 1164).
/// </summary>
public sealed class D13lunarSubterraneEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d13lunar_subterrane";
    public const uint MapTerritoryId = 1164u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D13lunarSubterraneEncounterScript()
    {
        RegisterBoss(new D132DamcyanAntlionModule(), [0x4022u]);
        RegisterBoss(new D131DarkElfModule(), [0x3FE2u]);
        RegisterBoss(new D133DuranteModule(), [0x4042u]);
    }

    private sealed class D132DamcyanAntlionModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(0f, 60f);
        private static readonly ArenaBoundsSpec StartingBounds = ArenaBoundsSpec.Rect(ArenaCenter, 19.5f, 25f, 0f);
        private static readonly ArenaBoundsSpec ShiftedBounds = ArenaBoundsSpec.Rect(ArenaCenter, 19.5f, 20f, 0f);

        public D132DamcyanAntlionModule()
            : base(StartingBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D13LunarSubterrane/D132DamcyanAntlion.cs
            var landslip = new LandslipComponent(this);
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(landslip);
            ActivatePersistentComponent(new TowerfallComponent(this, landslip));
            ActivatePersistentComponent(new AntlionMarchComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34443u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2013454u, dropActionId: 0u));
            ActivatePersistentComponent(new StackWithCastComponent(this, 34822u, 10f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 93u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 34813u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ArenaChangeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _warningActive;
            private float _endSec;

            public override void Reset()
            {
                _warningActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 34813u && Module.CurrentBounds.HalfLength > 21f)
                {
                    _warningActive = true;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x00 && mapEffect.State == 0x00020001u)
                {
                    _warningActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ShiftedBounds);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_warningActive || world.NowSec > _endSec + 0.1f)
                    return;
                var start = MathF.Max(world.NowSec, _endSec - 0.35f);
                var north = HazardSpec.Rect(new Vector2(0f, 37.5f), 0f, 2.5f, 19.5f, start, _endSec, backLengthYalms: 2.5f, id: 34813u, actionId: 34813u);
                var south = HazardSpec.Rect(new Vector2(0f, 82.5f), 0f, 2.5f, 19.5f, start, _endSec, backLengthYalms: 2.5f, id: 34814u, actionId: 34814u);
                sink.SubmitHazard(in north);
                sink.SubmitHazard(in south);
            }
        }

        private sealed class LandslipComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct KbEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly KbEntry[] _kbs = new KbEntry[8];
            private int _count;
            private int _numCasts;

            public bool TowerDanger { get; set; }
            public int ActiveCount => _count;
            public float FirstEndSec => _count > 0 ? _kbs[0].EndSec : 0f;

            public override void Reset()
            {
                _count = 0;
                _numCasts = 0;
                TowerDanger = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(34819u);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 34819u || _count >= _kbs.Length)
                    return;
                _kbs[_count++] = new KbEntry
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.7f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 34819u)
                    return;
                _count = 0;
                if (++_numCasts > 4)
                    TowerDanger = true;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var length = MathF.Max(world.Arena.HalfWidthOrRadius, world.Arena.HalfLength) * 2f;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var kb = ref _kbs[i];
                    var start = MathF.Max(world.NowSec, kb.EndSec - 0.35f);
                    var back = MathF.Max(0f, 20f - length);
                    var h = HazardSpec.Rect(kb.OriginXZ, kb.FacingRad, length, 5f, start, kb.EndSec, backLengthYalms: back, id: 34819u + (uint)i, actionId: 34819u);
                    sink.SubmitHazard(in h);
                }

                ref readonly var first = ref _kbs[0];
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = first.OriginXZ,
                    DirectionRad = first.FacingRad,
                    DistanceYalms = 20f,
                    StartSec = world.NowSec,
                    EndSec = first.EndSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private sealed class TowerfallComponent(EncounterModule module, LandslipComponent landslip) : EncounterComponent(module)
        {
            private struct PillarAoe
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly PillarAoe[] _aoes = new PillarAoe[4];
            private int _count;

            public override void Reset() => _count = 0;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(34820u);

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index > 0x00 && mapEffect.State == 0x00020001u && _count < _aoes.Length)
                {
                    var posX = mapEffect.Index < 0x05 ? -20f : 20f;
                    var posZ = posX < 0f ? 35f + (mapEffect.Index * 10f) : -5f + (mapEffect.Index * 10f);
                    var rot = posX < 0f ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                    _aoes[_count++] = new PillarAoe
                    {
                        OriginXZ = new Vector2(posX, posZ),
                        FacingRad = rot,
                        EndSec = mapEffect.ObservedAtSec + (13f - _count)
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 34820u)
                {
                    _count = 0;
                    landslip.TowerDanger = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                if (landslip.ActiveCount > 0 && _count == 2)
                {
                    var dist = MathF.Round(MathF.Abs(_aoes[0].OriginXZ.Y - _aoes[1].OriginXZ.Y));
                    var kbEnd = landslip.FirstEndSec;
                    if (dist is 10f or 30f)
                    {
                        var midZ = (_aoes[0].OriginXZ.Y + _aoes[1].OriginXZ.Y) * 0.5f;
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = new Vector2(0f, midZ),
                            RadiusYalms = 4.5f,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = world.NowSec,
                            EndSec = kbEnd,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        for (var i = 0; i < 2; i++)
                        {
                            var spec = HazardSpec.Rect(_aoes[i].OriginXZ, _aoes[i].FacingRad, 40f, 5f, MathF.Max(world.NowSec, kbEnd - 0.35f), kbEnd, id: 34820u + (uint)i, actionId: 34820u);
                            sink.SubmitHazard(in spec);
                        }
                    }
                    return;
                }

                if (!landslip.TowerDanger)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var start = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 40f, 5f, start, a.EndSec, id: 34820u + (uint)i, dangerWeight: 3f, actionId: 34820u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class AntlionMarchComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct ChargeEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public float EndSec;
            }

            private readonly ChargeEntry[] _entries = new ChargeEntry[8];
            private int _count;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(35871u);
                sink.RegisterOwnedActionId(34817u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 35871u || _count >= _entries.Length)
                    return;
                var origin = caster.PosXZ;
                var target = cast.HasLocation ? cast.LocationXZ : origin;
                var delta = target - origin;
                var len = delta.Length();
                var facing = len > 1e-3f ? MathF.Atan2(delta.X, delta.Y) : cast.RotationRad;
                _entries[_count++] = new ChargeEntry
                {
                    OriginXZ = origin,
                    FacingRad = facing,
                    Length = MathF.Max(1f, len),
                    EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.5f) + 4.2f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId == 34817u)
                    Array.Copy(_entries, 1, _entries, 0, --_count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var start = MathF.Max(world.NowSec, e.EndSec - 0.35f);
                    var spec = HazardSpec.Rect(e.OriginXZ, e.FacingRad, e.Length, 4.5f, start, e.EndSec, id: 34817u + (uint)i, dangerWeight: i == 0 ? 3f : 1.5f, actionId: 34817u);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D131DarkElfModule : EncounterModule
    {
        public D131DarkElfModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-401f, -231f), 15.5f, 15.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D13LunarSubterrane/D131DarkElf.cs
            var explosion = new SimpleAoeComponent(this, 34787u, HazardShape.Rect, 8f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.5f);
            ActivatePersistentComponent(new HexingStavesComponent(this, explosion));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 34788u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5f));
            ActivatePersistentComponent(explosion);
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 3364u, Severity = 4, HintCode = "cleanse" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 34782u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 35204u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class HexingStavesComponent(EncounterModule module, SimpleAoeComponent explosion) : EncounterComponent(module)
        {
            private struct StaffCross
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly StaffCross[] _aoes = new StaffCross[8];
            private int _count;
            private int _numCasts;

            public override void Reset()
            {
                _count = 0;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(35254u);
                sink.RegisterOwnedActionId(34789u);
            }

            public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
            {
                if (actor.DataId == 0x3FE3u && actor.AnimState2 == 1 && _count < _aoes.Length)
                {
                    var delay = _numCasts switch { 0 => 8.1f, 1 => 25.9f, _ => 32f };
                    _aoes[_count++] = new StaffCross { OriginXZ = actor.PosXZ, FacingRad = actor.FacingRad, EndSec = nowSec + delay };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 35205u)
                    _numCasts++;
                else if (cast.ActionId is 35254u or 34789u)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || explosion.ActiveCount > 0)
                    return;
                if (_aoes[0].EndSec - 5f >= world.NowSec)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var start = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    var spec = HazardSpec.Cross(a.OriginXZ, a.FacingRad, 40f, 4f, start, a.EndSec, id: 34789u + (uint)i, actionId: 34789u);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D133DuranteModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(0f, -422f);
        private static readonly ArenaBoundsSpec StartingBounds = ArenaBoundsSpec.Circle(ArenaCenter, 22.5f);
        private static readonly ArenaBoundsSpec DefaultBounds = ArenaBoundsSpec.Circle(ArenaCenter, 20f);

        public D133DuranteModule()
            : base(StartingBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D13LunarSubterrane/D133Durante.cs
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(new DuplicitousBatteryComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34996u, HazardShape.Cone, 30f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34995u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35002u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36056u, HazardShape.Rect, 60f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35009u, HazardShape.Cone, 50f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 35008u, lengthYalms: 50f, halfWidthYalms: 2.5f, durationSec: 5.4f, castActionId: 14588u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 35882u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35005u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 12f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35006u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 35011u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 35010u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 35905u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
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

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 35011u && Module.CurrentBounds.HalfWidthOrRadius > 20f)
                {
                    _donutActive = true;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x0A && mapEffect.State == 0x00020001u)
                {
                    _donutActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, DefaultBounds);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (_donutActive && endSec > world.NowSec)
                {
                    var spec = HazardSpec.Donut(ArenaCenter, 20f, 23f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: 35011u, dangerWeight: 3f, actionId: 35011u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class DuplicitousBatteryComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct BatteryAoe
            {
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly BatteryAoe[] _aoes = new BatteryAoe[32];
            private int _count;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(36058u);
                sink.RegisterOwnedActionId(34994u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 36058u && _count < _aoes.Length)
                {
                    _aoes[_count++] = new BatteryAoe
                    {
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        EndSec = nowSec + 6.5f
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId == 34994u)
                    Array.Copy(_aoes, 1, _aoes, 0, --_count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var limit = Math.Min(_count, 16);
                for (var i = 0; i < limit; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var start = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    var weight = _count > 16 ? 2.5f : 1.5f;
                    var spec = HazardSpec.Circle(a.OriginXZ, 5f, start, a.EndSec, id: 34994u + (uint)i, dangerWeight: weight, actionId: 34994u);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }
}
