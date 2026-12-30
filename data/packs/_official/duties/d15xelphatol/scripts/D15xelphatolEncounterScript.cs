using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D15xelphatol;

/// <summary>
/// Generated from BossModReborn CFC 182 for duty 'd15xelphatol' (Territory 1113), with custom-logic parity.
/// </summary>
public sealed class D15xelphatolEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d15xelphatol";
    public const uint MapTerritoryId = 1113u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D15xelphatolEncounterScript()
    {
        RegisterBoss(new D150ChasmHarpeiaModule(), [0x17AFu]);
        RegisterBoss(new D151NuzalHuelocModule(), [0x179Bu]);
        RegisterBoss(new D150SiegeGobbueModule(), [0x17B5u]);
        RegisterBoss(new D150XelphatolSwiftbeakModule(), [0x17BAu]);
        RegisterBoss(new D150XelphatolSkycallerModule(), [0x17B8u]);
        RegisterBoss(new D152DotoliCilocModule(), [0x179Fu]);
        RegisterBoss(new D153TozolHuatotlModule(), [0x17A2u]);
    }

    private sealed class D150ChasmHarpeiaModule : EncounterModule
    {
        // Source: data/duties/flows/1113.flow.json (boss_2_d150chasmharpeia, DataId 6063)
        public D150ChasmHarpeiaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D15Xelphatol/D150ChasmHarpeia.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1006u, HazardShape.Circle, 10.32f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2478u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6852u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1656u, HazardShape.Cone, 8.16f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        }
    }

    private sealed class D151NuzalHuelocModule : EncounterModule
    {
        private const uint OidFloatingTurret = 0x179Eu;
        private const uint OidAirstone = 0x179Du;
        private const uint AidHotBlast = 6604u;
        private const uint SidInvincibility = 775u;

        public D151NuzalHuelocModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-74.53f, -70.13f), 21.4f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D15Xelphatol/D151NuzalHueloc.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6599u, HazardShape.Rect, 61.5f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new HotBlastComponent(this));
            ActivatePersistentComponent(new NuzalPriorityComponent(this));
        }

        private sealed class HotBlastComponent : EncounterComponent
        {
            private bool _active;
            private Vector2 _bossPosXZ;
            private float _startSec;
            private float _endSec;

            public HotBlastComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _bossPosXZ = Vector2.Zero;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHotBlast);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidHotBlast)
                    return;

                _active = true;
                _startSec = nowSec;
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                _endSec = castEnd + 1f;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;

                if (world.NowSec >= _endSec)
                {
                    _active = false;
                    return;
                }

                if (world.HasPrimaryBoss)
                    _bossPosXZ = world.PrimaryBoss.PosXZ;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var center = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _bossPosXZ;
                sink.SubmitHazard(HazardSpec.Donut(center, innerRadiusYalms: 4f, outerRadiusYalms: 50f, _startSec, _endSec, id: AidHotBlast, actionId: AidHotBlast, dangerWeight: 2f));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = center,
                    RadiusYalms = 3.5f,
                    DeadbandYalms = 1.5f,
                    Weight = 8f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }

        private sealed class NuzalPriorityComponent : EncounterComponent
        {
            public NuzalPriorityComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var airstoneAlive = false;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile || actor.DataId == 0u)
                        continue;

                    if (actor.DataId == OidAirstone)
                    {
                        airstoneAlive = true;
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 20,
                            ReasonCode = "destroy_airstone"
                        });
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = 0x179D0000u ^ unchecked((uint)actor.EntityId),
                            Kind = RadarMarkerKind.CircleRing,
                            PosXZ = actor.PosXZ,
                            RadiusYalms = MathF.Max(1.5f, actor.HitboxRadius),
                            Label = "STONE"
                        });
                    }
                    else if (actor.DataId == OidFloatingTurret && !world.HasStatus(actor.EntityId, SidInvincibility))
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "focus_turret"
                        });
                    }
                }

                if (airstoneAlive && world.HasPrimaryBoss && world.HasStatus(world.PrimaryBoss.EntityId, SidInvincibility))
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x179B0001u,
                        Kind = RadarMarkerKind.TextHint,
                        PosXZ = world.PrimaryBoss.PosXZ,
                        RadiusYalms = 2f,
                        Label = "INVULN"
                    });
                }
            }
        }
    }

    private sealed class D150SiegeGobbueModule : EncounterModule
    {
        private const ushort ModIdArena2 = 0x17B5;
        private const short ModPrioArena2 = 10;
        private static readonly ArenaBoundsSpec CorridorArena1 = ArenaBoundsSpec.Rect(new Vector2(70.5f, -56f), 45f, 38f);
        private static readonly ArenaBoundsSpec CorridorArena2 = ArenaBoundsSpec.Rect(new Vector2(178.083f, -4.225f), 28f, 36f);

        public D150SiegeGobbueModule()
            : base(CorridorArena1)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D15Xelphatol/D150SiegeGobbue.cs
            ActivatePersistentComponent(new SiegeGobbueCorridorSelectorComponent(this, ModIdArena2, ModPrioArena2));
            ActivatePersistentComponent(new SiegeGobbueArenaChangeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 720u, HazardShape.Cone, 7.08f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6625u, HazardShape.Cone, 20.85f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 6625u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }

        /// <summary>Switches between the two non-overlapping Siege Gobbue corridor arenas (Z &lt; -10 vs Z &gt;= -10).</summary>
        private sealed class SiegeGobbueCorridorSelectorComponent(EncounterModule module, ushort modId, short prio) : EncounterComponent(module)
        {
            private bool _usingArena2;

            public override void Reset()
            {
                _usingArena2 = false;
                Module.ClearArenaModifier(modId);
            }

            public override void Update(in EncounterWorldView world)
            {
                var pos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : world.Player.PosXZ;
                if (!float.IsFinite(pos.X) || !float.IsFinite(pos.Y))
                    return;

                var wantArena2 = pos.Y > -10f && pos.X > 130f;
                if (wantArena2 && !_usingArena2)
                {
                    var bounds = CorridorArena2;
                    Module.SetArenaModifier(modId, prio, ArenaModifierOp.ReplaceOuter, in bounds);
                    _usingArena2 = true;
                }
                else if (!wantArena2 && _usingArena2)
                {
                    Module.ClearArenaModifier(modId);
                    _usingArena2 = false;
                }
            }
        }

        private sealed class SiegeGobbueArenaChangeComponent : EncounterComponent
        {
            private static readonly Vector2 Arena1Center = new(70.5f, -56f);
            private static readonly Vector2 Arena2Center = new(178.083f, -4.225f);
            private const float OctagonInradius = 10.16f;
            private const float OuterDangerRadius = 25f;

            private bool _triggered;
            private Vector2 _centerXZ;
            private float _startSec;
            private float _endSec;

            public SiegeGobbueArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _triggered = false;
                _centerXZ = Vector2.Zero;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void OnActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec)
            {
                if (_triggered || actor.PosXZ.Y >= -10f)
                    return;

                Trigger(Arena1Center, nowSec);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_triggered && world.HasPrimaryBoss && world.PrimaryBoss.PosXZ.Y > -10f)
                    Trigger(Arena2Center, world.NowSec);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_triggered || world.NowSec >= _endSec)
                    return;

                sink.SubmitHazard(HazardSpec.Donut(_centerXZ, OctagonInradius, OuterDangerRadius, _startSec, _endSec, id: 0x17B50001u));
            }

            private void Trigger(Vector2 centerXZ, float nowSec)
            {
                _triggered = true;
                _centerXZ = centerXZ;
                _startSec = nowSec;
                _endSec = nowSec + 4f;
            }
        }
    }

    private sealed class D150XelphatolSwiftbeakModule : EncounterModule
    {
        private const ushort ModIdHighRidge = 0x17BA;
        private const short ModPrioHighRidge = 10;
        private static readonly ArenaBoundsSpec BoneKeyCorridor = ArenaBoundsSpec.Rect(new Vector2(150f, -45f), 55f, 45f);
        private static readonly ArenaBoundsSpec AirstoneRidge = ArenaBoundsSpec.Rect(new Vector2(365f, -195f), 90f, 110f);

        public D150XelphatolSwiftbeakModule()
            : base(BoneKeyCorridor)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D15Xelphatol/D150XelphatolSwiftbeak.cs
            // Note: BMR state machine is TrivialPhase with Overpower/Gust plus trash/key completion check.
            ActivatePersistentComponent(new SwiftbeakCorridorSelectorComponent(this, ModIdHighRidge, ModPrioHighRidge));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6627u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 720u, HazardShape.Cone, 7.08f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
        }

        /// <summary>Switches between Bone Key corridor and Airstone ridge (non-overlapping with all boss arenas).</summary>
        private sealed class SwiftbeakCorridorSelectorComponent(EncounterModule module, ushort modId, short prio) : EncounterComponent(module)
        {
            private bool _usingHighRidge;

            public override void Reset()
            {
                _usingHighRidge = false;
                Module.ClearArenaModifier(modId);
            }

            public override void Update(in EncounterWorldView world)
            {
                var pos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : world.Player.PosXZ;
                if (!float.IsFinite(pos.X) || !float.IsFinite(pos.Y))
                    return;

                var wantRidge = pos.X > 260f && pos.Y < -80f;
                if (wantRidge && !_usingHighRidge)
                {
                    var bounds = AirstoneRidge;
                    Module.SetArenaModifier(modId, prio, ArenaModifierOp.ReplaceOuter, in bounds);
                    _usingHighRidge = true;
                }
                else if (!wantRidge && _usingHighRidge)
                {
                    Module.ClearArenaModifier(modId);
                    _usingHighRidge = false;
                }
            }
        }
    }

    private sealed class D150XelphatolSkycallerModule : EncounterModule
    {
        public D150XelphatolSkycallerModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(362.75f, -400.82f), 14f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D15Xelphatol/D150XelphatolSkycaller.cs
            // Note: BMR CalculateModuleAIHints sets all target priorities to 0 (default).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6627u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6628u, HazardShape.Rect, 41.8f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 6413u, 6f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 6629u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6629u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 6413u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class D152DotoliCilocModule : EncounterModule
    {
        private static readonly Vector2 TrueArenaCenter = new(245.28799f, 13.62114f);
        private const uint OidArenaVoidzone = 0x1EA187u;
        private const uint OidWhirlwind = 0x17A0u;
        private const uint AidOnLow = 6606u;
        private const uint AidOnHigh = 6607u;
        private const uint AidSwiftfeather = 6609u;
        private const float StartingArenaRadius = 28.5f;
        private const float ActiveArenaRadius = 19.6f;

        public D152DotoliCilocModule()
            : base(ArenaBoundsSpec.Circle(TrueArenaCenter, StartingArenaRadius))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D15Xelphatol/D152DotoliCiloc.cs
            ActivatePersistentComponent(new DotoliArenaChangeComponent(this));
            ActivatePersistentComponent(new OnLowHasteComponent(this));
            ActivatePersistentComponent(new OnHighSafeWallComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidOnLow, HazardShape.Cone, 10.98f, 1.0471976f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32557u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: OidWhirlwind, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.1f, clearActionId: 32556u));
        }

        private sealed class DotoliArenaChangeComponent : EncounterComponent
        {
            private bool _shrunk;

            public DotoliArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _shrunk = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (!_shrunk && actor.DataId == OidArenaVoidzone && param1 == 0x0001u && param2 == 0x0002u)
                {
                    _shrunk = true;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(TrueArenaCenter, ActiveArenaRadius));
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_shrunk)
                    return;

                sink.SubmitHazard(HazardSpec.Donut(TrueArenaCenter, ActiveArenaRadius, 31f, world.NowSec, world.NowSec + 4f, id: 0x179F0001u));
            }
        }

        private sealed class OnLowHasteComponent : EncounterComponent
        {
            private bool _active;
            private ulong _casterId;

            public OnLowHasteComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSwiftfeather);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSwiftfeather)
                {
                    _active = true;
                    _casterId = caster.EntityId;
                }
                else if (cast.ActionId == AidOnLow)
                {
                    _active = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                EncounterActor boss;
                if (_casterId != 0UL && world.TryFindActor(_casterId, out var found) && !found.IsDead)
                    boss = found;
                else if (world.HasPrimaryBoss && !world.PrimaryBoss.IsDead)
                    boss = world.PrimaryBoss;
                else
                    return;

                var facing = boss.FacingRad;
                if (boss.TargetId != 0UL && world.TryFindActor(boss.TargetId, out var tgt))
                    facing = MechanicsMath.FacingBetween(boss.PosXZ, tgt.PosXZ);

                sink.SubmitHazard(HazardSpec.Cone(boss.PosXZ, facing, 10.98f, 1.0471976f, world.NowSec, world.NowSec + 1f, ownerEntityId: boss.EntityId, id: AidSwiftfeather, actionId: AidSwiftfeather));
            }
        }

        private sealed class OnHighSafeWallComponent : EncounterComponent
        {
            private const float SafeConeHalfAngle = 0.19634955f; // 11.25 deg
            private const float BlockedGapHalfAngle = 0.5890486f; // 33.75 deg
            private const float AlcoveAnchorDist = 13f;

            private static SafeWallSegmentBuffer8 BuildRotatedSafeWalls()
            {
                var buf = default(SafeWallSegmentBuffer8);
                var w0a = new Vector2(227.487f, 16.825f);
                var w0b = new Vector2(226.567f, 13.39f);
                var w1b = new Vector2(227.392f, 10.301f);
                for (var i = 0; i < 4; i++)
                {
                    var (sin, cos) = MathF.SinCos((i * 90f) * (MathF.PI / 180f));
                    buf[i * 2] = new SafeWallSegment(RotateAroundArena(w0a, sin, cos), RotateAroundArena(w0b, sin, cos));
                    buf[(i * 2) + 1] = new SafeWallSegment(RotateAroundArena(w0b, sin, cos), RotateAroundArena(w1b, sin, cos));
                }
                return buf;
            }

            private static Vector2 RotateAroundArena(Vector2 p, float sin, float cos)
            {
                var d = p - TrueArenaCenter;
                return new Vector2(TrueArenaCenter.X + (d.X * cos) + (d.Y * sin), TrueArenaCenter.Y - (d.X * sin) + (d.Y * cos));
            }

            private bool _active;
            private float _startSec;
            private float _endSec;

            public OnHighSafeWallComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidOnHigh);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidOnHigh)
                    return;

                _active = true;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidOnHigh)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.15f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var safeWalls = BuildRotatedSafeWalls();
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = TrueArenaCenter,
                    DistanceYalms = 30f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8,
                    SafeWalls = safeWalls,
                    SafeWallCount = 8
                });

                var bestDistSq = float.PositiveInfinity;
                var hasOpenAlcove = false;
                var bestAnchor = TrueArenaCenter;
                var cosHalf = MathF.Cos(SafeConeHalfAngle);

                // Intercardinal cones block the regions between the four cardinal safe-wall alcoves.
                for (var i = 0; i < 4; i++)
                {
                    var interAngle = ((i * 90f) + 45f) * (MathF.PI / 180f);
                    sink.SubmitHazard(HazardSpec.Cone(TrueArenaCenter, interAngle, 20.5f, BlockedGapHalfAngle, _startSec, _endSec, id: AidOnHigh ^ (uint)(10 + i), actionId: AidOnHigh));

                    var cardAngle = (i * 90f) * (MathF.PI / 180f);
                    var cardDir = MechanicsMath.DirectionFromFacing(cardAngle);
                    var blockedByWhirlwind = false;
                    for (var j = 0; j < world.Actors.Length; j++)
                    {
                        ref readonly var actor = ref world.Actors[j];
                        if (actor.DataId != OidWhirlwind || actor.IsDead)
                            continue;

                        var rel = actor.PosXZ - TrueArenaCenter;
                        var lenSq = rel.LengthSquared();
                        if (lenSq < 0.01f)
                            continue;
                        var dot = Vector2.Dot(rel / MathF.Sqrt(lenSq), cardDir);
                        if (dot >= cosHalf)
                        {
                            blockedByWhirlwind = true;
                            break;
                        }
                    }

                    if (blockedByWhirlwind)
                    {
                        sink.SubmitHazard(HazardSpec.Cone(TrueArenaCenter, cardAngle, 20.5f, SafeConeHalfAngle, _startSec, _endSec, id: AidOnHigh ^ (uint)(20 + i), actionId: AidOnHigh));
                        continue;
                    }

                    var anchor = TrueArenaCenter + (cardDir * AlcoveAnchorDist);
                    var distSq = Vector2.DistanceSquared(world.Player.PosXZ, anchor);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestAnchor = anchor;
                        hasOpenAlcove = true;
                    }
                }

                if (hasOpenAlcove)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = bestAnchor,
                        RadiusYalms = 2.5f,
                        DeadbandYalms = 1f,
                        Weight = 10f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }
        }
    }

    private sealed class D153TozolHuatotlModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;

        public D153TozolHuatotlModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(317.8f, -416.19f),
                19.46f,
                0f,
                [ArenaCutout.Rect(new Vector2(336.69f, -409.415f), 20f, 1f, 70f * DegToRad)]))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D15Xelphatol/D153TozolHuatotl.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6620u, HazardShape.Cone, 32.89f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6621u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6619u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 6617u, 5f, durationSec: 5.5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 6618u, 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6612u, HazardShape.Rect, 43f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6613u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6622u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }
}
