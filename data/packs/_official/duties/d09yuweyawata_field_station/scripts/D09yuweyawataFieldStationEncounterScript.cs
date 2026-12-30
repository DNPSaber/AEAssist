using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D09yuweyawataFieldStation;

/// <summary>
/// Encounter script for Yuweyawata Field Station (Territory 1242, CFC 1008).
/// Verified against BossModReborn Dawntrail/Dungeon/D09YuweyawataFieldStation/*.cs.
/// </summary>
public sealed class D09yuweyawataFieldStationEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d09yuweyawata_field_station";
    public const uint MapTerritoryId = 1242u;

    // Trash corridor bounds derived from planmap.lgb LVD_maprange_01/02 and flow.json pull nodes.
    private static readonly ArenaBoundsSpec Section1Bounds = ArenaBoundsSpec.Rect(new Vector2(20f, 460f), 70f, 165f);
    private static readonly ArenaBoundsSpec Section2Bounds = ArenaBoundsSpec.Rect(new Vector2(90f, 105f), 62f, 155f);
    private static readonly ArenaBoundsSpec Section3Bounds = ArenaBoundsSpec.Rect(new Vector2(106f, -286f), 46f, 200f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D09yuweyawataFieldStationEncounterScript()
    {
        RegisterBoss(new D90ForestBatModule(), [0x4612u]);
        RegisterBoss(new D90ForestWoolbackModule(), [0x46A4u]);
        RegisterBoss(new D091LindblumZaghnalModule(), [0x4641u]);
        RegisterBoss(new D90RottenResearcherModule(), [0x4652u]);
        RegisterBoss(new D90StationSpecterModule(), [0x4616u]);
        RegisterBoss(new D092OverseerKanilokkaModule(), [0x464Au]);
        RegisterBoss(new D90SprightlyPhoebadModule(), [0x4619u]);
        RegisterBoss(new D90SprightlyClayGolemModule(), [0x461Bu]);
        RegisterBoss(new D093LunipyatiModule(), [0x464Cu]);
    }

    private sealed class D90ForestBatModule : EncounterModule
    {
        public D90ForestBatModule()
            : base(Section1Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D09YuweyawataFieldStation/D90ForestBat.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40665u, HazardShape.Rect, 14f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40668u, HazardShape.Cone, 9f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        }
    }

    private sealed class D90ForestWoolbackModule : EncounterModule
    {
        public D90ForestWoolbackModule()
            : base(Section1Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D09YuweyawataFieldStation/D90ForestWoolback.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40668u, HazardShape.Cone, 9f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40666u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        }
    }

    private sealed class D091LindblumZaghnalModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(73f, 277f);

        public D091LindblumZaghnalModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        private static ArenaBoundsSpec BuildArena()
        {
            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[2];
            cutouts[0] = ArenaCutout.Rect(new Vector2(72f, 297f), 20f, 1.1f);
            cutouts[1] = ArenaCutout.Rect(new Vector2(72f, 257f), 20f, 1.05f);
            return ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f, 0f, cutouts);
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D09YuweyawataFieldStation/D091LindblumZaghnal.cs
            var lineVoltage = ActivatePersistentComponent(new LineVoltageComponent(this));
            ActivatePersistentComponent(new CellShockComponent(this, lineVoltage));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4642u], priority: 1, kind: PriorityTargetKind.FocusAdd, reasonCode: "raw_electrope"));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 40637u, 5f, suppressHeadmarkerId: 315u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40638u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 40635u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 40631u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41267u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41258u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class LineVoltageComponent : EncounterComponent
        {
            private const uint AidWide1 = 41121u;
            private const uint AidWide2 = 40627u;
            private const uint AidNarrow1 = 41122u;
            private const uint AidNarrow2 = 40625u;

            private struct Entry
            {
                public ulong CasterId;
                public uint ActionId;
                public uint HazardId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float HalfWidth;
                public float StartSec;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[24];
            private int _count;
            private uint _seq = 1u;

            public int ActiveCount => _count;

            public LineVoltageComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWide1);
                sink.RegisterOwnedActionId(AidWide2);
                sink.RegisterOwnedActionId(AidNarrow1);
                sink.RegisterOwnedActionId(AidNarrow2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                float halfWidth;
                if (cast.ActionId == AidNarrow1 || cast.ActionId == AidNarrow2)
                    halfWidth = 2.5f;
                else if (cast.ActionId == AidWide1 || cast.ActionId == AidWide2)
                    halfWidth = 5f;
                else
                    return;

                if (_count >= _entries.Length)
                    return;

                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f;
                _entries[_count++] = new Entry
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    HazardId = cast.ActionId ^ (_seq++ * 2654435761u),
                    OriginXZ = origin,
                    FacingRad = cast.RotationRad,
                    HalfWidth = halfWidth,
                    StartSec = nowSec,
                    EndSec = endSec
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidNarrow1 && cast.ActionId != AidNarrow2 && cast.ActionId != AidWide1 && cast.ActionId != AidWide2)
                    return;

                var id = caster.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].CasterId == id && _entries[i].ActionId == cast.ActionId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ActionId == cast.ActionId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var earliest = _entries[0].EndSec;
                var latest = earliest;
                for (var i = 1; i < _count; i++)
                {
                    var end = _entries[i].EndSec;
                    if (end < earliest) earliest = end;
                    if (end > latest) latest = end;
                }

                var deadline = earliest + 1.5f;
                var isNotLastSet = latest > deadline;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec < deadline)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            e.OriginXZ, e.FacingRad, 50f, e.HalfWidth, e.StartSec, e.EndSec,
                            id: e.HazardId, dangerWeight: isNotLastSet ? 2.5f : 1f, actionId: e.ActionId));
                    }
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class CellShockComponent : EncounterComponent
        {
            private const uint AidCellShock = 40626u;
            private readonly LineVoltageComponent _lineVoltage;
            private bool _active;
            private Vector2 _posXZ;
            private float _startSec;
            private float _endSec;

            public CellShockComponent(EncounterModule module, LineVoltageComponent lineVoltage) : base(module)
            {
                _lineVoltage = lineVoltage;
            }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCellShock);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                var index = mapEffect.Index;
                var state = mapEffect.State;
                if (index < 0x0D || index > 0x10)
                    return;
                if (state != 0x00020001u && state != 0x00200010u)
                    return;

                if (state == 0x00200010u)
                {
                    index = index switch
                    {
                        0x0D => (byte)0x10,
                        0x0E => (byte)0x0F,
                        0x0F => (byte)0x0E,
                        0x10 => (byte)0x0D,
                        _ => index
                    };
                }

                _posXZ = index switch
                {
                    0x0D => new Vector2(81.132f, 268.868f),
                    0x0E => new Vector2(81.132f, 285.132f),
                    0x0F => new Vector2(64.868f, 268.868f),
                    _ => new Vector2(64.868f, 285.132f)
                };
                _active = true;
                _startSec = mapEffect.ObservedAtSec;
                _endSec = mapEffect.ObservedAtSec + 8f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCellShock)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _lineVoltage.ActiveCount > 0)
                    return;
                sink.SubmitHazard(HazardSpec.Circle(_posXZ, 26f, _startSec, _endSec, id: 0xD0910100u, actionId: AidCellShock));
            }
        }
    }

    private sealed class D90RottenResearcherModule : EncounterModule
    {
        public D90RottenResearcherModule()
            : base(Section2Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D09YuweyawataFieldStation/D90RottenHound.cs
        }
    }

    private sealed class D90StationSpecterModule : EncounterModule
    {
        public D90StationSpecterModule()
            : base(Section2Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D09YuweyawataFieldStation/D90StationSpecter.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40672u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40671u, HazardShape.Cone, 7f, MathF.PI / 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        }
    }

    private sealed class D092OverseerKanilokkaModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(116f, -66f);

        public D092OverseerKanilokkaModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        private static ArenaBoundsSpec BuildArena()
        {
            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[2];
            cutouts[0] = ArenaCutout.Rect(new Vector2(116f, -46f), 20f, 1.25f);
            cutouts[1] = ArenaCutout.Rect(new Vector2(116f, -86f), 20f, 1.25f);
            return ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f, 0f, cutouts);
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D09YuweyawataFieldStation/D092OverseerKanilokka.cs
            ActivatePersistentComponent(new KanilokkaArenaChangesComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new SoulweaveComponent(this));
            ActivatePersistentComponent(new LostHopeComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40646u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 15f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 40651u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 40649u, 5f, suppressHeadmarkerId: 558u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40656u, HazardShape.Cone, 35f, MathF.PI / 12f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40657u, HazardShape.Cone, 35f, MathF.PI / 12f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 40647u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 40658u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 40640u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class KanilokkaArenaChangesComponent : EncounterComponent
        {
            private const uint AidFreeSpirits = 40640u;
            private const uint AidPhantomFlood = 40644u;

            // Bridge-gap pit polygons approximating the open voids between BMR's custom multi-polygon bridge arms
            // (ArenaBoundsSpec models a single outer hull + cutouts rather than disjoint concave polygon unions).
            private static readonly Vector2[] GapNE = [new(119f, -69f), new(133f, -80f), new(121f, -85f), new(119f, -72f)];
            private static readonly Vector2[] GapSE = [new(119f, -63f), new(133f, -52f), new(121f, -47f), new(118f, -61f)];
            private static readonly Vector2[] GapSW = [new(112f, -63f), new(99f, -52f), new(109f, -47f), new(112f, -60f)];
            private static readonly Vector2[] GapNW = [new(112f, -69f), new(99f, -80f), new(110f, -85f), new(113f, -71f)];
            private static readonly Vector2[] GapSouthOpen = [new(104f, -56f), new(128f, -56f), new(128f, -45f), new(104f, -45f)];

            private readonly Vector2 _center;
            private readonly ArenaBoundsSpec _defaultBounds;
            private bool _warningActive;
            private uint _warningActionId;
            private float _warningInner;
            private float _warningOuter;
            private float _warningStartSec;
            private float _warningEndSec;
            private byte _bridgeMode; // 0 = normal, 1 = 0x00800040 (4 bridges), 2 = 0x02000100 (3 bridges, south open)

            public KanilokkaArenaChangesComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
                _defaultBounds = BuildArena();
            }

            public override void Reset()
            {
                _warningActive = false;
                _warningActionId = 0u;
                _bridgeMode = 0;
                Module.ClearArenaModifier(10);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFreeSpirits);
                sink.RegisterOwnedActionId(AidPhantomFlood);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFreeSpirits)
                {
                    _warningActive = true;
                    _warningActionId = AidFreeSpirits;
                    _warningInner = 15f;
                    _warningOuter = 20f;
                    _warningStartSec = nowSec;
                    _warningEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                }
                else if (cast.ActionId == AidPhantomFlood)
                {
                    _warningActive = true;
                    _warningActionId = AidPhantomFlood;
                    _warningInner = 5f;
                    // PhantomFlood shrinks the arena to 5y (MapEffect 0x07/0x00200010); outer 15..20y is not safe.
                    _warningOuter = 20f;
                    _warningStartSec = nowSec;
                    _warningEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warningEndSec + 0.5f)
                    _warningActive = false;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x07)
                    return;

                switch (mapEffect.State)
                {
                    case 0x00020001u:
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(_center, 15f));
                        _warningActive = false;
                        _bridgeMode = 0;
                        break;
                    case 0x00200010u:
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(_center, 5f));
                        _warningActive = false;
                        _bridgeMode = 0;
                        break;
                    case 0x00800040u:
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(_center, 19.5f));
                        _warningActive = false;
                        _bridgeMode = 1;
                        break;
                    case 0x02000100u:
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(_center, 19.5f));
                        _warningActive = false;
                        _bridgeMode = 2;
                        break;
                    case 0x00080004u:
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, _defaultBounds);
                        _warningActive = false;
                        _bridgeMode = 0;
                        break;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_warningActive)
                {
                    sink.SubmitHazard(HazardSpec.Donut(_center, _warningInner, _warningOuter, _warningStartSec, _warningEndSec, id: 0xD0920100u, dangerWeight: 3f, actionId: _warningActionId));
                }

                if (_bridgeMode == 1)
                {
                    var start = world.NowSec;
                    var end = start + 10f;
                    sink.SubmitHazard(HazardSpec.Polygon(GapNE, start, end, id: 0xD0920201u, dangerWeight: 5f, actionId: 0u));
                    sink.SubmitHazard(HazardSpec.Polygon(GapSE, start, end, id: 0xD0920202u, dangerWeight: 5f, actionId: 0u));
                    sink.SubmitHazard(HazardSpec.Polygon(GapSW, start, end, id: 0xD0920203u, dangerWeight: 5f, actionId: 0u));
                    sink.SubmitHazard(HazardSpec.Polygon(GapNW, start, end, id: 0xD0920204u, dangerWeight: 5f, actionId: 0u));
                }
                else if (_bridgeMode == 2)
                {
                    var start = world.NowSec;
                    var end = start + 10f;
                    sink.SubmitHazard(HazardSpec.Polygon(GapNE, start, end, id: 0xD0920211u, dangerWeight: 5f, actionId: 0u));
                    sink.SubmitHazard(HazardSpec.Polygon(GapNW, start, end, id: 0xD0920212u, dangerWeight: 5f, actionId: 0u));
                    sink.SubmitHazard(HazardSpec.Polygon(GapSouthOpen, start, end, id: 0xD0920213u, dangerWeight: 5f, actionId: 0u));
                }
            }
        }

        private sealed class SoulweaveComponent : EncounterComponent
        {
            private const uint AidSoulweave1 = 40642u;
            private const uint AidSoulweave2 = 40641u;

            private struct Entry
            {
                public ulong CasterId;
                public uint ActionId;
                public uint HazardId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[16];
            private int _count;
            private uint _seq = 1u;

            public SoulweaveComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSoulweave1);
                sink.RegisterOwnedActionId(AidSoulweave2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidSoulweave1 && cast.ActionId != AidSoulweave2) || _count >= _entries.Length)
                    return;
                var entry = new Entry
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    HazardId = cast.ActionId ^ (_seq++ * 2654435761u),
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f
                };
                // Keep entries ordered by EndSec so interleaved 40641/40642 bursts compute accurate deadlines.
                var insertAt = _count;
                while (insertAt > 0 && _entries[insertAt - 1].EndSec > entry.EndSec)
                {
                    _entries[insertAt] = _entries[insertAt - 1];
                    insertAt--;
                }
                _entries[insertAt] = entry;
                _count++;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0 || (cast.ActionId != AidSoulweave1 && cast.ActionId != AidSoulweave2))
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ActionId == cast.ActionId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var deadline = _entries[0].EndSec + 1.3f;
                var isNotLastSet = _entries[_count - 1].EndSec > deadline;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec < deadline)
                    {
                        sink.SubmitHazard(HazardSpec.Donut(
                            e.OriginXZ, 28f, 32f, e.StartSec, e.EndSec,
                            id: e.HazardId, dangerWeight: isNotLastSet ? 2.5f : 1f, actionId: e.ActionId));
                    }
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class LostHopeComponent : EncounterComponent
        {
            private const uint AidLostHope = 40645u;
            private readonly MisdirectionComponent _misdir1;
            private readonly MisdirectionComponent _misdir2;
            private readonly MisdirectionComponent _misdir3;
            private readonly MisdirectionComponent _misdir4;
            private readonly Vector2 _center;
            private bool _prepare;

            public LostHopeComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _misdir1 = new MisdirectionComponent(module, 1422u);
                _misdir2 = new MisdirectionComponent(module, 2936u);
                _misdir3 = new MisdirectionComponent(module, 3694u);
                _misdir4 = new MisdirectionComponent(module, 3909u);
                _center = center;
            }

            public override void Reset()
            {
                _misdir1.Reset();
                _misdir2.Reset();
                _misdir3.Reset();
                _misdir4.Reset();
                _prepare = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidLostHope);
                _misdir1.RegisterOwnedIds(sink);
                _misdir2.RegisterOwnedIds(sink);
                _misdir3.RegisterOwnedIds(sink);
                _misdir4.RegisterOwnedIds(sink);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidLostHope)
                    _prepare = true;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                _misdir1.OnStatusGain(in actor, in status, nowSec);
                _misdir2.OnStatusGain(in actor, in status, nowSec);
                _misdir3.OnStatusGain(in actor, in status, nowSec);
                _misdir4.OnStatusGain(in actor, in status, nowSec);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                _misdir1.OnStatusLose(in actor, in status, nowSec);
                _misdir2.OnStatusLose(in actor, in status, nowSec);
                _misdir3.OnStatusLose(in actor, in status, nowSec);
                _misdir4.OnStatusLose(in actor, in status, nowSec);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x07)
                    _prepare = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                _misdir1.Emit(in world, sink);
                _misdir2.Emit(in world, sink);
                _misdir3.Emit(in world, sink);
                _misdir4.Emit(in world, sink);
                if (_prepare)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _center,
                        RadiusYalms = 1f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 9f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1f,
                        IsMandatory = true
                    });
                }
            }
        }
    }

    private sealed class D90SprightlyPhoebadModule : EncounterModule
    {
        public D90SprightlyPhoebadModule()
            : base(Section3Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D09YuweyawataFieldStation/D90SprightlyPhoebad.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40676u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41118u, HazardShape.Cone, 12f, MathF.PI / 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        }
    }

    private sealed class D90SprightlyClayGolemModule : EncounterModule
    {
        public D90SprightlyClayGolemModule()
            : base(Section3Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D09YuweyawataFieldStation/D90SprightlyClayGolem.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40676u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40675u, HazardShape.Cone, 15f, MathF.PI / 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        }
    }

    private sealed class D093LunipyatiModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(34f, -710f);

        public D093LunipyatiModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D09YuweyawataFieldStation/D093Lunipyati.cs
            ActivatePersistentComponent(new LunipyatiArenaChangesComponent(this, ArenaCenterXZ));
            var ragingClaw = ActivatePersistentComponent(new RagingClawComponent(this));
            ActivatePersistentComponent(new JaggedEdgeComponent(this, ragingClaw));
            ActivatePersistentComponent(new BoulderDanceComponent(this));
            ActivatePersistentComponent(new LeapingEarthComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new RockBlastComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40610u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 40616u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 40605u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9.2f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 40619u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 40603u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 40610u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 40618u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private static Vector2 RotateAroundOrigin(float rotateByDeg, Vector2 origin, Vector2 point)
        {
            var (sin, cos) = MathF.SinCos(rotateByDeg * (MathF.PI / 180f));
            var dx = point.X - origin.X;
            var dz = point.Y - origin.Y;
            return new Vector2(origin.X + (cos * dx) - (sin * dz), origin.Y + (sin * dx) + (cos * dz));
        }

        private sealed class LunipyatiArenaChangesComponent : EncounterComponent
        {
            private const uint AidLeporineLoaf = 40603u;
            private readonly Vector2 _center;
            private bool _warningActive;
            private float _warningStartSec;
            private float _warningEndSec;

            public LunipyatiArenaChangesComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
            }

            public override void Reset()
            {
                _warningActive = false;
                Module.ClearArenaModifier(11);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidLeporineLoaf);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidLeporineLoaf)
                {
                    _warningActive = true;
                    _warningStartSec = nowSec;
                    _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.9f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x19 && mapEffect.State == 0x00020001u)
                {
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(_center, 15f));
                    _warningActive = false;
                }
                else if (mapEffect.Index == 0x11 && mapEffect.State == 0x00800040u)
                {
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.CustomDiff(_center, 15f, 0f, _center, 11f, 0f));
                    _warningActive = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warningEndSec + 0.5f)
                    _warningActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_warningActive)
                    return;
                sink.SubmitHazard(HazardSpec.Donut(_center, 15f, 35f, _warningStartSec, _warningEndSec, id: 0xD0930100u, actionId: AidLeporineLoaf));
            }
        }

        private sealed class RagingClawComponent : EncounterComponent
        {
            private const uint AidFirst = 40613u;
            private const uint AidRepeat = 40614u;
            private const float RepeatTimeoutSec = 3.5f;
            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _startSec;
            private float _endSec;
            private float _expireSec;
            private float _lastCastSec;
            private int _numCasts;

            public bool IsActive => _active;

            public RagingClawComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _numCasts = 0;
                _expireSec = 0f;
                _lastCastSec = -10f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidRepeat);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFirst)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.4f;
                _expireSec = _endSec + RepeatTimeoutSec;
                _lastCastSec = -10f;
                _numCasts = 0;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || (cast.ActionId != AidFirst && cast.ActionId != AidRepeat))
                    return;
                if (nowSec - _lastCastSec < 0.1f)
                    return;
                _lastCastSec = nowSec;
                if (++_numCasts >= 6)
                {
                    _active = false;
                    _numCasts = 0;
                    _expireSec = 0f;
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
                var endSec = MathF.Max(_endSec, world.NowSec + 0.45f);
                var actionId = _numCasts == 0 ? AidFirst : AidRepeat;
                sink.SubmitHazard(HazardSpec.Cone(_originXZ, _facingRad, 45f, MathF.PI * 0.5f, _startSec, endSec, id: AidFirst, dangerWeight: 2f, actionId: actionId));
            }
        }

        private sealed class JaggedEdgeComponent : EncounterComponent
        {
            private const uint AidJaggedEdge = 40615u;
            private const uint IconJaggedEdge = 139u;
            private const float SpreadRadius = 6f;

            private struct SpreadEntry
            {
                public ulong CasterId;
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private readonly RagingClawComponent _ragingClaw;
            private readonly SpreadEntry[] _spreads = new SpreadEntry[8];
            private int _count;

            public JaggedEdgeComponent(EncounterModule module, RagingClawComponent ragingClaw) : base(module)
            {
                _ragingClaw = ragingClaw;
            }

            public override void Reset()
            {
                Array.Clear(_spreads, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidJaggedEdge);
                sink.RegisterOwnedHeadmarkerId(IconJaggedEdge);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidJaggedEdge || _count >= _spreads.Length)
                    return;
                var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                if (targetId == 0UL)
                    return;
                _spreads[_count++] = new SpreadEntry
                {
                    CasterId = caster.EntityId,
                    TargetId = targetId,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidJaggedEdge)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_spreads[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _spreads[i].EndSec + 0.15f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfId = world.Player.EntityId;
                var isSpreadTarget = false;
                for (var i = 0; i < _count; i++)
                {
                    if (_spreads[i].TargetId == selfId)
                    {
                        isSpreadTarget = true;
                        break;
                    }
                }

                // Equivalent to BMR SDInvertedRect(boss.Pos, boss.Rot, 0f, 1f, 50f): keep non-spreaders in the 1y strip behind boss.
                if (_ragingClaw.IsActive && !isSpreadTarget && world.HasPrimaryBoss)
                {
                    var bossPos = world.PrimaryBoss.PosXZ;
                    var bossRot = world.PrimaryBoss.FacingRad;
                    var backDir = -MechanicsMath.DirectionFromFacing(bossRot);
                    sink.SubmitHazard(HazardSpec.Rect(
                        bossPos, bossRot, 50f, 50f, _spreads[0].StartSec, _spreads[0].EndSec,
                        id: 0xD0930201u, dangerWeight: 1.5f, actionId: AidJaggedEdge));
                    sink.SubmitHazard(HazardSpec.Rect(
                        bossPos + backDir, bossRot + MathF.PI, 50f, 50f, _spreads[0].StartSec, _spreads[0].EndSec,
                        id: 0xD0930202u, dangerWeight: 1.5f, actionId: AidJaggedEdge));
                    return;
                }

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var s = ref _spreads[i];
                    if (s.TargetId == selfId)
                        continue;
                    if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        target.PosXZ, SpreadRadius, s.StartSec, s.EndSec,
                        HazardCertainty.AllyOwnedDynamic, s.TargetId, AidJaggedEdge ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: AidJaggedEdge));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_spreads, index + 1, _spreads, index, remaining);
                _spreads[--_count] = default;
            }
        }

        private sealed class BoulderDanceComponent : EncounterComponent
        {
            private const uint AidFirst1 = 40607u;
            private const uint AidFirst2 = 40608u;
            private const uint AidRest = 40609u;
            private const float IdleTimeoutSec = 6f;
            private const float MaxEntryAgeSec = 22f;

            private struct Entry
            {
                public uint ActionId;
                public uint HazardId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[12];
            private int _count;
            private int _numCasts;
            private float _lastEventSec;
            private uint _seq = 1u;

            public BoulderDanceComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _numCasts = 0;
                _lastEventSec = 0f;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFirst1);
                sink.RegisterOwnedActionId(AidFirst2);
                sink.RegisterOwnedActionId(AidRest);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidFirst1 && cast.ActionId != AidFirst2) || _count >= _entries.Length)
                    return;
                _lastEventSec = nowSec;
                _entries[_count++] = new Entry
                {
                    ActionId = cast.ActionId,
                    HazardId = cast.ActionId ^ (_seq++ * 2654435761u),
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFirst1 || cast.ActionId == AidFirst2 || cast.ActionId == AidRest)
                {
                    _lastEventSec = nowSec;
                    if (++_numCasts >= 30)
                    {
                        Array.Clear(_entries, 0, _count);
                        _count = 0;
                        _numCasts = 0;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count == 0)
                    return;
                if (world.NowSec > _lastEventSec + IdleTimeoutSec)
                {
                    var pastAllInitialCasts = true;
                    for (var i = 0; i < _count; i++)
                    {
                        if (world.NowSec <= _entries[i].EndSec + 2f)
                        {
                            pastAllInitialCasts = false;
                            break;
                        }
                    }
                    if (pastAllInitialCasts)
                    {
                        Array.Clear(_entries, 0, _count);
                        _count = 0;
                        _numCasts = 0;
                        return;
                    }
                }
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + MaxEntryAgeSec)
                        RemoveAt(i);
                }
                if (_count == 0)
                    _numCasts = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var endSec = MathF.Max(e.EndSec, world.NowSec + 0.5f);
                    sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, 7f, e.StartSec, endSec, id: e.HazardId, actionId: e.ActionId));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class LeapingEarthComponent : EncounterComponent
        {
            private const uint AidVisual1 = 40662u;
            private const uint AidVisual2 = 40661u;
            private const uint AidResolve = 40606u;
            private const float RadToDeg = 180f / MathF.PI;
            private const float DegToRad = MathF.PI / 180f;

            // Verified from BMR BossMod/Util/Angle.cs
            private static readonly float[] IntercardinalRads =
            [
                -45.003f * DegToRad, 44.998f * DegToRad, 134.999f * DegToRad, -135.005f * DegToRad
            ];

            private static readonly Vector2[] SpiralSmallPoints =
            [
                new(34f, -710f), new(31.8f, -715.5f), new(35f, -721.7f), new(41f, -722.5f)
            ];

            private static readonly Vector2[] SpiralBigPoints =
            [
                new(34f, -710f), new(28.7f, -708.2f), new(29.4f, -714f), new(35.4f, -715.8f),
                new(40f, -711f), new(38.7f, -705f), new(34f, -701.5f), new(28f, -701.4f),
                new(24f, -704.399f), new(22f, -709.7f), new(23.1f, -715.099f), new(26.5f, -719.499f),
                new(32f, -721.699f), new(38f, -721.5f), new(43f, -717.999f), new(45.7f, -712.699f),
                new(45.9f, -706.699f), new(42.9f, -701.2f), new(38.5f, -697f), new(32.5f, -695.199f)
            ];

            private struct Entry
            {
                public uint HazardId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly Vector2 _center;
            private readonly Entry[] _entries = new Entry[24];
            private int _count;
            private readonly float[] _angles = new float[4];
            private int _angleCount;
            private int _maxCasts;
            private uint _seq = 1u;

            public LeapingEarthComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
            }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _angleCount = 0;
                _maxCasts = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual1);
                sink.RegisterOwnedActionId(AidVisual2);
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVisual1)
                {
                    if (_angleCount < 4)
                        _angles[_angleCount++] = cast.RotationRad;
                    if (_angleCount < 4)
                        return;

                    var total = _angles[0] + _angles[1] + _angles[2] + _angles[3];
                    // Four cardinal/intercardinal radians sum to +3*pi/2 (4.712), -pi/2 (-1.571), or +pi/2 (1.571).
                    // Use tolerance checks instead of fragile (int) truncation.
                    if (MathF.Abs(total - (1.5f * MathF.PI)) < 0.35f || MathF.Abs(total + (0.5f * MathF.PI)) < 0.35f)
                    {
                        for (var i = 0; i < 4; i++)
                            AddSmallSpiral(_angles[i] * RadToDeg, nowSec);
                    }
                    else if (MathF.Abs(total - (0.5f * MathF.PI)) < 0.35f)
                    {
                        AddMixedPattern(-45f, -135f, nowSec);
                    }
                    else
                    {
                        AddMixedPattern(45f, -45f, nowSec);
                    }

                    SortEntries();
                    _angleCount = 0;
                    _maxCasts = 16;
                }
                else if (cast.ActionId == AidVisual2)
                {
                    var deg = cast.RotationRad * RadToDeg;
                    for (var i = 0; i < 20 && _count < _entries.Length; i++)
                    {
                        var pt = RotateAroundOrigin(deg, _center, SpiralBigPoints[i]);
                        _entries[_count++] = new Entry
                        {
                            HazardId = AidResolve ^ (_seq++ * 2654435761u),
                            OriginXZ = pt,
                            StartSec = nowSec,
                            // Actual FFLogs resolve spacing after 40661 begincast is +4.52s + 0.30s * i (not 4.5 + 0.25 * i).
                            EndSec = nowSec + 4.55f + (0.30f * i)
                        };
                    }
                    SortEntries();
                    _maxCasts = 10;
                }
                else if (cast.ActionId == AidResolve && _count != 0 && cast.HasLocation)
                {
                    // Resync predicted EndSec from real OnCastStarted(40606) by matching closest origin.
                    var bestIdx = -1;
                    var bestDistSq = 2.25f;
                    var castPos = cast.LocationXZ;
                    for (var i = 0; i < _count; i++)
                    {
                        var dSq = Vector2.DistanceSquared(_entries[i].OriginXZ, castPos);
                        if (dSq <= bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIdx = i;
                        }
                    }
                    if (bestIdx >= 0 && cast.EndSec > nowSec)
                    {
                        _entries[bestIdx].EndSec = cast.EndSec;
                        SortEntries();
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0 || cast.ActionId != AidResolve)
                    return;
                if (cast.HasLocation)
                {
                    var bestIdx = -1;
                    var bestDistSq = 2.25f;
                    var castPos = cast.LocationXZ;
                    for (var i = 0; i < _count; i++)
                    {
                        var dSq = Vector2.DistanceSquared(_entries[i].OriginXZ, castPos);
                        if (dSq <= bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIdx = i;
                        }
                    }
                    if (bestIdx >= 0)
                    {
                        RemoveAt(bestIdx);
                        return;
                    }
                }
                RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
                if (_count == 0)
                    _maxCasts = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var limit = _maxCasts > 0 && _count > _maxCasts ? _maxCasts : _count;
                var earliestEnd = _entries[0].EndSec;
                for (var i = 0; i < limit; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var delta = e.EndSec - earliestEnd;
                    if (delta <= 1.0f)
                    {
                        var startSec = MathF.Max(e.StartSec, e.EndSec - 3.5f);
                        sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, 5f, startSec, e.EndSec, id: e.HazardId, dangerWeight: 3f, actionId: AidResolve));
                    }
                    else if (delta <= 2.4f)
                    {
                        var startSec = MathF.Max(e.StartSec, e.EndSec - 1.8f);
                        sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, 5f, startSec, e.EndSec, id: e.HazardId, dangerWeight: 1.5f, actionId: AidResolve));
                    }
                }
            }

            private void AddMixedPattern(float intercardinalOffset, float cardinalOffset, float nowSec)
            {
                for (var i = 0; i < 4; i++)
                {
                    var angle = _angles[i];
                    var deg = angle * RadToDeg;
                    var isIntercardinal = false;
                    for (var j = 0; j < 4; j++)
                    {
                        if (MathF.Abs(MechanicsMath.NormalizeSignedAngle(IntercardinalRads[j] - angle)) <= DegToRad)
                        {
                            isIntercardinal = true;
                            break;
                        }
                    }
                    AddSmallSpiral(isIntercardinal ? deg + intercardinalOffset : deg + cardinalOffset, nowSec);
                }
            }

            private void AddSmallSpiral(float deg, float nowSec)
            {
                for (var i = 0; i < 4 && _count < _entries.Length; i++)
                {
                    var pt = RotateAroundOrigin(deg, _center, SpiralSmallPoints[i]);
                    _entries[_count++] = new Entry
                    {
                        HazardId = AidResolve ^ (_seq++ * 2654435761u),
                        OriginXZ = pt,
                        StartSec = nowSec,
                        EndSec = nowSec + 6.5f + (0.2f * i)
                    };
                }
            }

            private void SortEntries()
            {
                for (var i = 1; i < _count; i++)
                {
                    var key = _entries[i];
                    var j = i - 1;
                    while (j >= 0 && _entries[j].EndSec > key.EndSec)
                    {
                        _entries[j + 1] = _entries[j];
                        j--;
                    }
                    _entries[j + 1] = key;
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class RockBlastComponent : EncounterComponent
        {
            private const uint AidRockBlast = 40611u;
            private const float DegToRad = MathF.PI / 180f;

            // Verified from BMR BossMod/Util/Angle.cs
            private static readonly float[] CardinalRads =
            [
                -90.004f * DegToRad, -0.003f * DegToRad, 180f * DegToRad, 89.999f * DegToRad
            ];

            private static readonly Vector2[] ClockPositions =
            [
                new(34f, -697f), new(48f, -710f), new(21f, -710f), new(34f, -724f)
            ];

            private struct Entry
            {
                public uint HazardId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly Vector2 _center;
            private readonly Entry[] _entries = new Entry[16];
            private int _count;
            private uint _seq = 1u;

            public RockBlastComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
            }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRockBlast);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 || cast.ActionId != AidRockBlast)
                    return;

                var isClockwise = DetermineClockwise(caster.PosXZ, cast.RotationRad);
                var stepDeg = (isClockwise ? 1f : -1f) * 22.5f;
                var startPos = caster.PosXZ;
                var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f;
                for (var i = 0; i < 15 && _count < _entries.Length; i++)
                {
                    _entries[_count++] = new Entry
                    {
                        HazardId = AidRockBlast ^ (_seq++ * 2654435761u),
                        OriginXZ = RotateAroundOrigin(stepDeg * i, _center, startPos),
                        StartSec = nowSec,
                        EndSec = baseEnd + (0.6f * i)
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId == AidRockBlast)
                    RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var limit = _count > 8 ? 8 : _count;
                for (var i = 0; i < limit; i++)
                {
                    ref readonly var e = ref _entries[i];
                    sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, 5f, e.StartSec, e.EndSec, id: e.HazardId, actionId: AidRockBlast));
                }
            }

            private static bool DetermineClockwise(Vector2 pos, float rotationRad)
            {
                for (var i = 0; i < 4; i++)
                {
                    if (Vector2.DistanceSquared(pos, ClockPositions[i]) <= 1f)
                    {
                        return MathF.Abs(MechanicsMath.NormalizeSignedAngle(CardinalRads[i] - rotationRad)) <= DegToRad;
                    }
                }
                return false;
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }
    }
}
