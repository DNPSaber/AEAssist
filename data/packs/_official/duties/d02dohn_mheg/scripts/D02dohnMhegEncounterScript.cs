using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D02dohnMheg;

/// <summary>
/// Generated from BossModReborn CFC 649 for duty 'd02dohn_mheg' (Territory 821).
/// </summary>
public sealed class D02dohnMhegEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d02dohn_mheg";
    public const uint MapTerritoryId = 821u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D02dohnMhegEncounterScript()
    {
        RegisterBoss(new D021AencThonModule(), [0x3F2u]);
        RegisterBoss(new D022GriauleModule(), [0x98Eu]);
        RegisterBoss(new D033AencThonModule(), [0xF14u]);
    }

    private sealed class D021AencThonModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(0f, 30f),
            19.4f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(0f, 50f), 20f, 1f),
                ArenaCutout.Rect(new Vector2(0f, 10f), 20f, 1.4f),
            ]);

        public D021AencThonModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D02DohnMheg/D021AencThon.cs
            ActivatePersistentComponent(new GeyserComponent(this));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 8840u, 4f, durationSec: 5.1f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8852u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8893u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7822u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 8857u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class GeyserComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxGeysers = 24;
            private static readonly Vector2[] Offsets1 = [new(-9f, 15f), new(0f, -16f)];
            private static readonly Vector2[] Offsets2 = [new(-9f, -15f), new(0f, 5f), new(7f, -7f)];

            private struct GeyserAoe
            {
                public Vector2 PosXZ;
                public float EndSec;
            }

            private readonly GeyserAoe[] _aoes = new GeyserAoe[MaxGeysers];
            private int _count;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(8800u);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state != 0x00100020u)
                    return;

                var offsets = actor.DataId switch
                {
                    0x1EAAA1u => Offsets1,
                    0x1EAAA2u => Offsets2,
                    _ => []
                };

                var sin = MathF.Sin(actor.FacingRad);
                var cos = MathF.Cos(actor.FacingRad);
                var end = nowSec + 5.1f;

                for (var i = 0; i < offsets.Length && _count < MaxGeysers; i++)
                {
                    var d = offsets[i];
                    var rotated = new Vector2((d.X * cos) + (d.Y * sin), (-d.X * sin) + (d.Y * cos));
                    _aoes[_count++] = new GeyserAoe { PosXZ = actor.PosXZ + rotated, EndSec = end };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId == 8800u)
                {
                    Array.Copy(_aoes, 1, _aoes, 0, --_count);
                    _aoes[_count] = default;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _aoes[0].EndSec + 1.0f)
                {
                    Array.Copy(_aoes, 1, _aoes, 0, --_count);
                    _aoes[_count] = default;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var deadline = _aoes[0].EndSec + 1.0f;
                for (var i = 0; i < _count; i++)
                {
                    if (_aoes[i].EndSec >= deadline)
                        continue;
                    var start = MathF.Max(world.NowSec, _aoes[i].EndSec - 0.35f);
                    var spec = HazardSpec.Circle(_aoes[i].PosXZ, 6f, start, _aoes[i].EndSec, id: 8800u + (uint)i, actionId: 8800u);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D022GriauleModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(7.156f, -339.132f),
            24.4f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(7f, -363.5f), 20f, 1.1f),
                ArenaCutout.Rect(new Vector2(7f, -315f), 20f, 0.75f),
            ]);

        public D022GriauleModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D02DohnMheg/D022Griaule.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xF08u], priority: 10, reasonCode: "focus_painted_root"));
            ActivatePersistentComponent(new FeedingTimeComponent(this));
            ActivatePersistentComponent(new SwingeComponent(this));
            ActivatePersistentComponent(new TetherComponent(this, 8899u, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8915u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class SwingeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _radius;
            private float _endSec;

            public override void Reset() => _active = false;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(8906u);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 8906u)
                    return;
                _active = true;
                _originXZ = caster.PosXZ;
                _facingRad = cast.RotationRad;
                _radius = 50f + (caster.HitboxRadius > 0.1f ? caster.HitboxRadius : 3.18f);
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 8906u)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var spec = HazardSpec.Cone(_originXZ, _facingRad, _radius, MathF.PI / 6f, MathF.Max(world.NowSec, _endSec - 0.35f), _endSec, id: 8906u, actionId: 8906u);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class FeedingTimeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SaplingDataId = 0xEFBu;
            private float _activationSec;

            public override void Reset() => _activationSec = 0f;

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == SaplingDataId)
                    _activationSec = nowSec + 10.9f;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!world.HasPrimaryBoss || world.PlayerSlot < 0)
                    return;

                var saplingIndex = 0;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != SaplingDataId || a.IsDead)
                        continue;

                    if (saplingIndex == world.PlayerSlot)
                    {
                        var boss = world.PrimaryBoss;
                        var delta = a.PosXZ - boss.PosXZ;
                        var len = delta.Length();
                        if (len > 0.1f)
                        {
                            var dir = delta / len;
                            var bossR = boss.HitboxRadius > 0.1f ? boss.HitboxRadius : 3.2f;
                            var mid = Vector2.Lerp(boss.PosXZ + (dir * (bossR + 0.5f)), a.PosXZ, 0.5f);
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = mid,
                                RadiusYalms = 1.0f,
                                TargetEntityId = a.EntityId,
                                TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                                Weight = 5f,
                                StartSec = world.NowSec,
                                EndSec = MathF.Max(world.NowSec + 0.5f, _activationSec),
                                IsMandatory = true
                            });
                        }
                        return;
                    }
                    saplingIndex++;
                }
            }
        }
    }

    private sealed class D033AencThonModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-128.5f, -244f);
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            ArenaCenter,
            19.7f,
            0f,
            [ArenaCutout.Rect(new Vector2(-128.5f, -224f), 20f, 1.5f)]);

        public D033AencThonModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D02DohnMheg/D023AencThon.cs
            ActivatePersistentComponent(new FunambulistsFantasiaComponent(this));
            ActivatePersistentComponent(new FlailingTentaclesComponent(this));
            ActivatePersistentComponent(new CorrosiveBileComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 13550u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 13551u, HazardShape.Cone, 19.5f, 1.309f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new Gaze(this, 13552u, invertLookAt: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 13732u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 13708u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.HealCheck, ActionId = 15723u, StatusId = 0u, Severity = 5, HintCode = "destroy_liars_lyre" },
            ]));
        }

        private sealed class FunambulistsFantasiaComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint LiarsLyreDataId = 0xF63u;
            private bool _chasmActive;

            public override void Reset()
            {
                _chasmActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 13498u)
                {
                    _chasmActive = true;
                }
                else if (cast.ActionId == 15723u)
                {
                    _chasmActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, DefaultArena);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_chasmActive)
                    return;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != LiarsLyreDataId || a.IsDead)
                        continue;

                    sink.SubmitSprintWindow(new SprintWindowSpec
                    {
                        WindowId = 13498u,
                        Priority = SprintPriority.MandatoryHard,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 5f,
                        MinDistanceYalms = Vector2.Distance(world.Player.PosXZ, a.PosXZ),
                        ReasonCode = "tightrope_sprint"
                    });
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = a.PosXZ,
                        RadiusYalms = 1.5f,
                        TargetEntityId = a.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 8f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 2.0f,
                        IsMandatory = true
                    });
                    if (Vector2.DistanceSquared(world.Player.PosXZ, a.PosXZ) <= 15f)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 20,
                            ReasonCode = "focus_liars_lyre"
                        });
                    }
                    return;
                }
            }
        }

        private sealed class CorrosiveBileComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;
            private int _numCasts;

            public override void Reset()
            {
                _active = false;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(13547u);
                sink.RegisterOwnedActionId(13548u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 13547u)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                _numCasts = 0;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 13547u or 13548u)
                {
                    if (++_numCasts >= 6)
                    {
                        _active = false;
                        _numCasts = 0;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var spec = HazardSpec.Cone(_originXZ, _facingRad, 24.875f, MathF.PI * 0.25f, MathF.Max(world.NowSec, _endSec - 0.35f), _endSec, id: 13547u, actionId: 13547u);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class FlailingTentaclesComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;
            private int _numCasts;

            public override void Reset()
            {
                _active = false;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(13952u);
                sink.RegisterOwnedActionId(13953u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 13952u)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = MechanicsMath.NormalizeSignedAngle(caster.FacingRad + (MathF.PI * 0.25f));
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1f;
                _numCasts = 0;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 13952u or 13953u)
                {
                    if (++_numCasts >= 5)
                    {
                        _active = false;
                        _numCasts = 0;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var spec = HazardSpec.Cross(_originXZ, _facingRad, 38.875f, 3.5f, MathF.Max(world.NowSec, _endSec - 0.35f), _endSec, id: 13953u, actionId: 13953u);
                sink.SubmitHazard(in spec);
            }
        }
    }
}
