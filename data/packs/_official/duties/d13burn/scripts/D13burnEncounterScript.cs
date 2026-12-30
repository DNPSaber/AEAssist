using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D13burn;

/// <summary>
/// Encounter script for The Burn (CFC 585, Territory 1173).
/// Matched against BossModReborn Stormblood/Dungeon/D13Burn/*.cs.
/// </summary>
public sealed class D13burnEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d13burn";
    public const uint MapTerritoryId = 1173u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D13burnEncounterScript()
    {
        RegisterBoss(new D131HedetetModule(), [0x2419u]);
        RegisterBoss(new D132DefectiveDroneModule(), [0x23AAu]);
        RegisterBoss(new D133MistDragonModule(), [0x2431u]);
    }

    private sealed class D131HedetetModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(174f, 178f);
        private static readonly uint[] DimCrystalDataIds = [0x241Au];

        private static ArenaBoundsSpec BuildArena() =>
            ArenaBoundsSpec.CustomMultiDiff(
                ArenaCenter,
                19.5f,
                0f,
                [
                    ArenaCutout.Rect(new Vector2(174f, 197.6f), 20f, 1f),
                    ArenaCutout.Rect(new Vector2(174f, 158.3f), 20f, 1f),
                ]);

        public D131HedetetModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D13Burn/D131Hedetet.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 12690u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 12696u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 12695u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 12689u, 40f, DimCrystalDataIds, mode: LineOfSightMode.Radial, defaultDurationSec: 5f));
            // Shardstrike spread protects DimCrystal obstacles (radius 5.0 + hitbox 1.6 = 6.6y).
            ActivatePersistentComponent(new SpreadFromIconComponent(
                this,
                iconId: 96u,
                radiusYalms: 5f,
                durationSec: 5.8f,
                clearActionId: 12697u,
                protectObstacleDataIds: DimCrystalDataIds));
            ActivatePersistentComponent(new HailfireComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 12691u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Hailfire (12692): target hides behind an intact DimCrystal; party dodges the line beam.</summary>
        private sealed class HailfireComponent : EncounterComponent
        {
            private const uint AidHailfire = 12692u;
            private const float Range = 44.2f;
            private const float HalfWidth = 2f;

            private bool _active;
            private ulong _casterId;
            private ulong _targetId;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public HailfireComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidHailfire);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidHailfire)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                _originXZ = caster.PosXZ;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                _startSec = MathF.Max(nowSec, _endSec - 0.5f);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHailfire)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL)
                    return;

                var bossPos = _originXZ;
                if (world.TryFindActor(_casterId, out var boss))
                    bossPos = boss.PosXZ;
                else if (world.HasPrimaryBoss)
                    bossPos = world.PrimaryBoss.PosXZ;

                if (_targetId == world.Player.EntityId)
                {
                    var blockers = default(LineOfSightBlockerBuffer16);
                    byte count = 0;
                    for (var i = 0; i < world.Actors.Length && count < LineOfSightShelterSpec.MaxBlockers; i++)
                    {
                        ref readonly var actor = ref world.Actors[i];
                        if (actor.DataId != DimCrystalDataIds[0] || actor.IsDead)
                            continue;
                        blockers[count++] = new LineOfSightBlocker(actor.PosXZ, actor.HitboxRadius > 0.1f ? actor.HitboxRadius : 1.6f);
                    }
                    if (count == 0)
                        return;

                    var shelter = new LineOfSightShelterSpec
                    {
                        Id = AidHailfire,
                        Mode = LineOfSightMode.Radial,
                        OriginXZ = bossPos,
                        MaxRangeYalms = Range,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        SafeInsideHitbox = false,
                        BlockersImpassable = true,
                        DangerWeight = 6f,
                        OwnerEntityId = _casterId,
                        TargetPartyMask = PartyBitMask.All8,
                        Blockers = blockers,
                        BlockerCount = count
                    };
                    sink.SubmitLineOfSightShelter(in shelter);
                    return;
                }

                if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;
                var dir = target.PosXZ - bossPos;
                if (dir.LengthSquared() <= 0.01f)
                    return;
                var facing = MechanicsMath.FacingFromDirection(dir);
                var rect = HazardSpec.Rect(bossPos, facing, Range, HalfWidth, _startSec, _endSec, id: AidHailfire, actionId: AidHailfire, dangerWeight: 2f);
                sink.SubmitHazard(in rect);
            }
        }
    }

    private sealed class D132DefectiveDroneModule : EncounterModule
    {
        public D132DefectiveDroneModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -70f), 10f, 9.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D13Burn/D132DefectiveDrone.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x23ADu], priority: 10));
            ActivatePersistentComponent(new ThrottleComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 2.5f, entityDataId: 2009583u, dropActionId: 0u, despawnEventState: 7));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11640u, HazardShape.Rect, 33f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 11636u, iconId: 2u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 11634u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 11635u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Throttle (13526 -> 11637/11638): captures active mining drone lines and the boss lane.</summary>
        private sealed class ThrottleComponent : EncounterComponent
        {
            private const uint AidThrottleVisual1 = 13526u;
            private const uint AidThrottle = 11638u;
            private const uint AidFullThrottle = 11637u;
            private const uint MiningDroneDataId = 0x23ABu;
            private const int MaxLines = 12;

            private struct LineEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float HalfWidth;
            }

            private readonly LineEntry[] _lines = new LineEntry[MaxLines];
            private int _lineCount;
            private bool _pendingScan;
            private float _startSec;
            private float _endSec;

            public ThrottleComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _lineCount = 0;
                _pendingScan = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidThrottleVisual1);
                sink.RegisterOwnedActionId(AidThrottle);
                sink.RegisterOwnedActionId(AidFullThrottle);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidThrottleVisual1)
                {
                    _pendingScan = true;
                    _lineCount = 0;
                    _startSec = nowSec;
                    _endSec = nowSec + 8.2f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFullThrottle)
                {
                    _lineCount = 0;
                    _pendingScan = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingScan)
                {
                    _pendingScan = false;
                    _lineCount = 0;
                    for (var i = 0; i < world.Actors.Length && _lineCount < MaxLines - 1; i++)
                    {
                        ref readonly var actor = ref world.Actors[i];
                        if (actor.DataId != MiningDroneDataId || actor.AnimState1 == 1)
                            continue;
                        _lines[_lineCount++] = new LineEntry
                        {
                            OriginXZ = actor.PosXZ,
                            FacingRad = actor.FacingRad,
                            HalfWidth = 1.5f
                        };
                    }
                    var offset = (_lineCount > 0 && _lines[0].OriginXZ.X < 0f) ? -1f : 1f;
                    var bossFacing = MechanicsMath.FacingFromDirection(new Vector2(-offset, 0f));
                    _lines[_lineCount++] = new LineEntry
                    {
                        OriginXZ = new Vector2(offset * 18f, -71.5f),
                        FacingRad = bossFacing,
                        HalfWidth = 2.5f
                    };
                }

                if (_lineCount > 0 && world.NowSec > _endSec + 1.0f)
                    _lineCount = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _lineCount; i++)
                {
                    ref readonly var l = ref _lines[i];
                    var spec = HazardSpec.Rect(l.OriginXZ, l.FacingRad, 50f, l.HalfWidth, _startSec, _endSec, id: AidThrottle ^ (uint)i, actionId: AidThrottle);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D133MistDragonModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-300f, -400f);

        public D133MistDragonModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D13Burn/D133MistDragon.cs
            // Mist (0x2433) > DraconicRegard (0x2432) > Boss.
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2433u], priority: 20));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2432u], priority: 10));
            ActivatePersistentComponent(new FogPlumeCrossComponent(this));
            ActivatePersistentComponent(new ColdFogComponent(this));
            ActivatePersistentComponent(new CauterizeComponent(this));
            ActivatePersistentComponent(new InstantBaitAwayComponent(this, iconId: 26u, clearActionId: 12620u, isRect: false, param1: 21f, param2: 60f * (MathF.PI / 180f), durationSec: 4.1f));
            ActivatePersistentComponent(new InstantBaitAwayComponent(this, iconId: 14u, clearActionId: 12621u, isRect: true, param1: 40f, param2: 3f, durationSec: 6.1f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2000659u, dropActionId: 0u, despawnEventState: 7));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 12618u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 12613u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 12619u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>FogPlumeCross (12614): two delayed crosses (cardinal and intercardinal) at each FogPlumeCircle location.</summary>
        private sealed class FogPlumeCrossComponent : EncounterComponent
        {
            private const uint AidFogPlumeCircle = 12613u;
            private const uint AidFogPlumeCross = 12614u;
            private const int MaxCrosses = 16;

            private struct CrossEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly CrossEntry[] _crosses = new CrossEntry[MaxCrosses];
            private int _count;

            public FogPlumeCrossComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidFogPlumeCross);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFogPlumeCircle)
                    return;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 3.6f;
                if (_count + 2 <= MaxCrosses)
                {
                    _crosses[_count++] = new CrossEntry { OriginXZ = pos, FacingRad = MathF.PI * 0.5f, EndSec = endSec };
                    _crosses[_count++] = new CrossEntry { OriginXZ = pos, FacingRad = MathF.PI * 0.25f, EndSec = endSec };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFogPlumeCross)
                    _count = 0;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count > 0 && world.NowSec > _crosses[0].EndSec + 1.0f)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _crosses[i];
                    var spec = HazardSpec.Cross(c.OriginXZ, c.FacingRad, 40f, 2.5f, MathF.Max(world.NowSec, c.EndSec - 0.8f), c.EndSec, id: AidFogPlumeCross ^ (uint)i, actionId: AidFogPlumeCross);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        /// <summary>ColdFog (12609/12610): growing center circle whose radius tracks AreaOfInfluenceUp (618).</summary>
        private sealed class ColdFogComponent : EncounterComponent
        {
            private const uint AidColdFogVisual = 12609u;
            private const uint AidColdFog = 12610u;
            private const uint SidAreaOfInfluenceUp = 618u;
            private const uint DraconicRegardDataId = 0x2432u;

            private bool _active;
            private bool _reset;
            private float _radius = 4f;
            private float _endSec;

            public ColdFogComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _reset = false;
                _radius = 4f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidColdFogVisual);
                sink.RegisterOwnedActionId(AidColdFog);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidColdFogVisual)
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 24f;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidAreaOfInfluenceUp)
                {
                    _active = true;
                    _radius = 4f + status.ExtraParam;
                    if (_endSec <= nowSec)
                        _endSec = nowSec + 24f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidColdFog)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active || _reset)
                    return;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId == DraconicRegardDataId && !actor.IsDead)
                        return;
                }
                _endSec = world.NowSec + 5.6f;
                _reset = true;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var spec = HazardSpec.Circle(ArenaCenter, _radius, world.NowSec, _endSec, id: AidColdFog, actionId: AidColdFog);
                sink.SubmitHazard(in spec);
            }
        }

        /// <summary>Cauterize (12617): wide dive lane spawned when Helper2 (0x2434) is created.</summary>
        private sealed class CauterizeComponent : EncounterComponent
        {
            private const uint Helper2DataId = 0x2434u;
            private const uint AidCauterize = 12617u;

            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _startSec;
            private float _endSec;

            public CauterizeComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidCauterize);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == Helper2DataId)
                {
                    _active = true;
                    _originXZ = actor.PosXZ;
                    _facingRad = actor.FacingRad;
                    _startSec = nowSec;
                    _endSec = nowSec + 7.3f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCauterize)
                    _active = false;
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
                var spec = HazardSpec.Rect(_originXZ, _facingRad, 40f, 8f, _startSec, _endSec, id: AidCauterize, actionId: AidCauterize, dangerWeight: 2f);
                sink.SubmitHazard(in spec);
            }
        }

        /// <summary>Icon-triggered instant bait-away (clears on OnEventCast for FrostBreath/ChillingAspiration).</summary>
        private sealed class InstantBaitAwayComponent : EncounterComponent
        {
            private readonly uint _iconId;
            private readonly uint _clearActionId;
            private readonly bool _isRect;
            private readonly float _param1;
            private readonly float _param2;
            private readonly float _durationSec;

            private bool _active;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public InstantBaitAwayComponent(
                EncounterModule module,
                uint iconId,
                uint clearActionId,
                bool isRect,
                float param1,
                float param2,
                float durationSec) : base(module)
            {
                _iconId = iconId;
                _clearActionId = clearActionId;
                _isRect = isRect;
                _param1 = param1;
                _param2 = param2;
                _durationSec = durationSec;
            }

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(_iconId);
                sink.RegisterOwnedActionId(_clearActionId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != _iconId || targetEntityId == 0UL)
                    return;
                _active = true;
                _targetId = targetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + _durationSec;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == _clearActionId)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == world.Player.EntityId || !world.HasPrimaryBoss)
                    return;
                if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;

                var bossPos = world.PrimaryBoss.PosXZ;
                var delta = target.PosXZ - bossPos;
                if (delta.LengthSquared() <= 0.01f)
                    return;
                var facing = MechanicsMath.FacingFromDirection(delta);
                var spec = _isRect
                    ? HazardSpec.Rect(bossPos, facing, _param1, _param2, _startSec, _endSec, id: _clearActionId, dangerWeight: 2f, actionId: _clearActionId)
                    : HazardSpec.Cone(bossPos, facing, _param1, _param2, _startSec, _endSec, id: _clearActionId, dangerWeight: 2f, actionId: _clearActionId);
                sink.SubmitHazard(in spec);
            }
        }
    }
}
