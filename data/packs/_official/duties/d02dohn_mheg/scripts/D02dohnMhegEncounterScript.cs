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

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 8906u)
                    Reset();
            }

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
                var endSec = _endSec;
                if (endSec <= world.NowSec)
                {
                    Reset();
                    return;
                }
                var spec = HazardSpec.Cone(_originXZ, _facingRad, _radius, MathF.PI / 6f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: 8906u, actionId: 8906u);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class FeedingTimeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SaplingDataId = 0xEFBu;
            private const uint FeedingTime = 8899u;
            private const uint FeedingTether = 84u;
            private readonly (ulong Source, ulong Target)[] _links = new (ulong, ulong)[8];
            private int _count;
            private float _activationSec;

            public override void Reset()
            {
                _count = 0;
                _activationSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(FeedingTime);
                sink.RegisterOwnedTetherId(FeedingTether);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != SaplingDataId)
                    return;
                if (nowSec > _activationSec)
                    _count = 0;
                _activationSec = nowSec + 10.9f;
            }

            private void SetTarget(ulong source, ulong target)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_links[i].Source != source)
                        continue;
                    _links[i].Target = target;
                    return;
                }
                if (_count < _links.Length)
                    _links[_count++] = (source, target);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == FeedingTether && source.DataId == SaplingDataId)
                    SetTarget(source.EntityId, tether.TargetEntityId);
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != FeedingTether)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    var link = _links[i];
                    if ((link.Source == source.EntityId && (tether.TargetEntityId == 0UL || link.Target == tether.TargetEntityId))
                        || (link.Target == source.EntityId && (tether.TargetEntityId == 0UL || link.Source == tether.TargetEntityId)))
                        _links[i].Target = 0UL;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == FeedingTime && caster.DataId == SaplingDataId)
                    SetTarget(caster.EntityId, 0UL);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!world.HasPrimaryBoss || world.PlayerSlot < 0 || (_activationSec <= 0f && _count == 0)
                    || (_activationSec > 0f && world.NowSec > _activationSec + 1.5f))
                    return;

                // Keep an intercepted sapling instead of chasing a second assignment.
                var held = 0UL;
                for (var i = 0; i < _count; i++)
                {
                    if (_links[i].Target == world.Player.EntityId)
                        held = _links[i].Source;
                }

                var saplingIndex = 0;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != SaplingDataId || a.IsDead)
                        continue;

                    if (held != 0UL ? held == a.EntityId : saplingIndex == world.PlayerSlot)
                    {
                        var boss = world.PrimaryBoss;
                        for (var j = 0; j < _count; j++)
                        {
                            if (_links[j].Source == a.EntityId && _links[j].Target != boss.EntityId
                                && _links[j].Target != world.Player.EntityId)
                                return;
                        }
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

        private static readonly Vector2[] TightropePolygon =
        [
            new(-141.178f, -246.795f),
            new(-140.488f, -246.548f),
            new(-129.954f, -242.795f),
            new(-115.560f, -244.512f),
            new(-126.421f, -249.072f),
            new(-126.205f, -249.744f),
            new(-124.660f, -253.992f),
            new(-145.998f, -253.992f),
            new(-144.839f, -255.871f),
            new(-142.781f, -258.281f),
            new(-140.371f, -260.339f),
            new(-137.669f, -261.995f),
            new(-134.741f, -263.208f),
            new(-131.659f, -263.947f),
            new(-128.500f, -264.196f),
            new(-125.341f, -263.947f),
            new(-122.259f, -263.208f),
            new(-119.331f, -261.995f),
            new(-116.629f, -260.339f),
            new(-114.219f, -258.281f),
            new(-112.161f, -255.871f),
            new(-111.002f, -253.992f),
            new(-123.830f, -253.992f),
            new(-125.280f, -249.556f),
            new(-113.870f, -244.775f),
            new(-113.760f, -243.889f),
            new(-129.976f, -241.934f),
            new(-140.533f, -245.712f),
            new(-142.320f, -234.008f),
            new(-111.002f, -234.010f),
            new(-112.161f, -232.129f),
            new(-114.219f, -229.719f),
            new(-116.629f, -227.661f),
            new(-119.331f, -226.005f),
            new(-122.259f, -224.792f),
            new(-125.341f, -224.053f),
            new(-128.500f, -223.804f),
            new(-131.659f, -224.053f),
            new(-134.741f, -224.792f),
            new(-137.669f, -226.005f),
            new(-140.371f, -227.661f),
            new(-142.781f, -229.719f),
            new(-144.839f, -232.129f),
            new(-145.998f, -234.010f),
            new(-143.120f, -234.009f),
        ];

        private static readonly ArenaBoundsSpec TightropeArena =
            ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([TightropePolygon]), edgeInsetYalms: 0.05f);

        private sealed class FunambulistsFantasiaComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint LiarsLyreDataId = 0xF63u;
            private const uint ActionFunambulistsFantasia = 13498u;
            private const uint ActionFinale = 15723u;
            private const uint StatusIllusionBroken = 386u;
            private const uint StatusFoolsTumble = 387u;
            private const float SouthPlatformZThreshold = -233.90f;
            private const float NorthPlatformZThreshold = -254.05f;
            private const float CornerAdvanceRadiusSq = 0.22f * 0.22f;
            private const float ExitAdvanceRadiusSq = 0.40f * 0.40f;
            private const float SouthResetDistSq = 0.60f * 0.60f;
            private const float OffSegmentResnapDistSq = 1.5f * 1.5f;

            private static readonly Vector2[] TightropeWaypoints =
            [
                new(-142.84f, -233.22f), // South approach aligned with segment 1
                new(-140.86f, -246.25f), // Turn 1
                new(-129.96f, -242.36f), // Turn 2
                new(-114.28f, -244.36f), // Turn 3
                new(-125.78f, -249.36f), // Turn 4
                new(-123.99f, -254.75f), // North platform exit
            ];

            private bool _chasmActive;
            private bool _lyreSeen;
            private int _bridgeStage;

            public override void Reset() => DeactivateChasm();

            private void ActivateChasm()
            {
                _chasmActive = true;
                _lyreSeen = false;
                _bridgeStage = 0;
                Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, TightropeArena);
            }

            private void DeactivateChasm()
            {
                _chasmActive = false;
                _lyreSeen = false;
                _bridgeStage = 0;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ActionFunambulistsFantasia)
                {
                    ActivateChasm();
                }
                else if (cast.ActionId == ActionFinale)
                {
                    DeactivateChasm();
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var lyreAlive = false;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == LiarsLyreDataId && !a.IsDead)
                    {
                        lyreAlive = true;
                        break;
                    }
                }

                if (lyreAlive)
                {
                    if (!_chasmActive)
                        ActivateChasm();
                    _lyreSeen = true;
                }
                else if (_chasmActive && _lyreSeen)
                {
                    DeactivateChasm();
                    return;
                }

                if (_chasmActive && world.HasPrimaryBoss && world.HasStatus(world.PrimaryBoss.EntityId, StatusIllusionBroken))
                {
                    DeactivateChasm();
                    return;
                }

                if (!_chasmActive)
                    return;

                var p = world.Player.PosXZ;
                if (world.HasStatus(world.Player.EntityId, StatusFoolsTumble))
                {
                    _bridgeStage = 0;
                    return;
                }

                if (p.Y <= NorthPlatformZThreshold)
                {
                    _bridgeStage = TightropeWaypoints.Length;
                    return;
                }

                if (p.Y >= SouthPlatformZThreshold)
                {
                    if (_bridgeStage > 0 && Vector2.DistanceSquared(p, TightropeWaypoints[0]) > SouthResetDistSq)
                        _bridgeStage = 0;
                    if (_bridgeStage == 0 && Vector2.DistanceSquared(p, TightropeWaypoints[0]) <= CornerAdvanceRadiusSq)
                        _bridgeStage = 1;
                    return;
                }

                if (_bridgeStage <= 0
                    || _bridgeStage >= TightropeWaypoints.Length
                    || DistanceToSegmentSquared(p, TightropeWaypoints[_bridgeStage - 1], TightropeWaypoints[_bridgeStage]) > OffSegmentResnapDistSq)
                {
                    _bridgeStage = FindBestBridgeStage(p);
                }

                while (_bridgeStage < TightropeWaypoints.Length)
                {
                    var radiusSq = _bridgeStage == TightropeWaypoints.Length - 1 ? ExitAdvanceRadiusSq : CornerAdvanceRadiusSq;
                    if (Vector2.DistanceSquared(p, TightropeWaypoints[_bridgeStage]) <= radiusSq)
                        _bridgeStage++;
                    else
                        break;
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

                    if (_bridgeStage < TightropeWaypoints.Length)
                    {
                        var targetWp = TightropeWaypoints[_bridgeStage];
                        var remainingDist = Vector2.Distance(world.Player.PosXZ, targetWp);
                        for (var w = _bridgeStage; w < TightropeWaypoints.Length - 1; w++)
                            remainingDist += Vector2.Distance(TightropeWaypoints[w], TightropeWaypoints[w + 1]);
                        remainingDist += Vector2.Distance(TightropeWaypoints[^1], a.PosXZ);

                        sink.SubmitSprintWindow(new SprintWindowSpec
                        {
                            WindowId = ActionFunambulistsFantasia,
                            Priority = SprintPriority.MandatoryHard,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 5f,
                            MinDistanceYalms = remainingDist,
                            ReasonCode = "tightrope_sprint"
                        });
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = targetWp,
                            RadiusYalms = 0.10f,
                            DeadbandYalms = 0.10f,
                            RequiresExactOccupancy = true,
                            TargetEntityId = 0UL,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 12f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 0.25f,
                            IsMandatory = true
                        });
                        return;
                    }

                    sink.SubmitSprintWindow(new SprintWindowSpec
                    {
                        WindowId = ActionFunambulistsFantasia,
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
                        DeadbandYalms = 1.5f,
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

            private static int FindBestBridgeStage(Vector2 p)
            {
                var bestStage = 1;
                var bestDistSq = float.PositiveInfinity;
                for (var s = 1; s < TightropeWaypoints.Length; s++)
                {
                    var dSq = DistanceToSegmentSquared(p, TightropeWaypoints[s - 1], TightropeWaypoints[s]);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestStage = s;
                    }
                }
                return bestStage;
            }

            private static float DistanceToSegmentSquared(Vector2 p, Vector2 a, Vector2 b)
            {
                var ab = b - a;
                var lenSq = ab.LengthSquared();
                if (lenSq <= 1e-6f)
                    return Vector2.DistanceSquared(p, a);
                var t = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
                return Vector2.DistanceSquared(p, a + (ab * t));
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

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 13547u)
                    Reset();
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
                if (!_active || nowSec > _endSec + 1.5f)
                    return;
                // The first follow-up takes about 1.65 s. Later pulses are about 1.07 s apart.
                if (cast.ActionId == 13547u && _numCasts == 0)
                {
                    _numCasts = 1;
                    _endSec = nowSec + 1.7f;
                }
                else if (cast.ActionId == 13548u)
                {
                    if (++_numCasts >= 6)
                        Reset();
                    else
                        _endSec = nowSec + 1.1f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var endSec = _endSec;
                if (endSec <= world.NowSec)
                {
                    if (world.NowSec > endSec + 1.5f)
                        Reset();
                    return;
                }
                var spec = HazardSpec.Cone(_originXZ, _facingRad, 24.875f, MathF.PI * 0.25f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: 13547u, actionId: 13547u);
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

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 13952u)
                    Reset();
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
                if (!_active || nowSec > _endSec + 1.5f)
                    return;
                // The four helpers resolve the same cross in one wave.
                if (cast.ActionId == 13952u)
                    _endSec = nowSec + 1f;
                else if (cast.ActionId == 13953u && ++_numCasts >= 4)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var endSec = _endSec;
                if (endSec <= world.NowSec)
                {
                    if (world.NowSec > endSec + 1.5f)
                        Reset();
                    return;
                }
                var spec = HazardSpec.Cross(_originXZ, _facingRad, 38.875f, 3.5f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: 13953u, actionId: 13953u);
                sink.SubmitHazard(in spec);
            }
        }
    }
}
