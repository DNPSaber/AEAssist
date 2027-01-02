using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D02worqorZormor;

/// <summary>
/// Encounter script for Worqor Zormor (Territory 1193, CFC 824).
/// Verified against BossModReborn Dawntrail/Dungeon/D02WorqorZormor/*.cs.
/// </summary>
public sealed class D02worqorZormorEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d02worqor_zormor";
    public const uint MapTerritoryId = 1193u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D02worqorZormorEncounterScript()
    {
        RegisterBoss(new D021RyoqorTertehModule(), [0x4159u]);
        RegisterBoss(new D022KahderyorModule(), [0x415Du]);
        RegisterBoss(new D023GurfurlurModule(), [0x415Fu]);
    }

    private sealed class D021RyoqorTertehModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-108f, 119f);
        private static readonly ArenaCutout[] InitialCutouts =
        [
            ArenaCutout.Rect(new Vector2(-108f, 141.95f), 20f, 1.25f),
            ArenaCutout.Rect(new Vector2(-108f, 96.25f), 20f, 1.25f),
        ];

        private static ArenaBoundsSpec BuildInitialBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 22.5f, 0f, InitialCutouts);

        public D021RyoqorTertehModule()
            : base(BuildInitialBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D02WorqorZormor/D021RyoqorTerteh.cs
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(new IceScreamFrozenSwirlComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36281u, 5f, defaultDurationSec: 5.0f));
            // 36278 (Snowball): Lumina cast=4.0s, ct=12, er=50, xa=6, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36278u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36280u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ArenaChangeComponent : EncounterComponent
        {
            private const uint AidFrostingFracas = 36280u;
            private bool _shrunk;
            private bool _warningActive;
            private float _warnStartSec;
            private float _warnEndSec;

            public ArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _shrunk = false;
                _warningActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFrostingFracas || _shrunk)
                    return;
                _warningActive = true;
                _warnEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.6f;
                _warnStartSec = MathF.Max(nowSec, _warnEndSec - 0.35f);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x17 && mapEffect.State == 0x00020001u)
                {
                    _shrunk = true;
                    _warningActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f));
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warnEndSec + 0.5f)
                    _warningActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_shrunk)
                    sink.SetArenaBounds(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f));
                if (_warningActive)
                {
                    sink.SubmitHazard(HazardSpec.Donut(
                        ArenaCenterXZ, 20f, 23f, _warnStartSec, _warnEndSec,
                        HazardCertainty.DeterministicStatic, 0UL, 0x021001u, dangerWeight: 2f, actionId: AidFrostingFracas));
                }
            }
        }

        private sealed class IceScreamFrozenSwirlComponent : EncounterComponent
        {
            private const uint AidIceScream = 36270u;
            private const uint AidFrozenSwirlVisual = 36271u;
            private const uint AidFrozenSwirl = 36272u;
            private const uint TetherFreeze = 272u;
            private const int MaxEntries = 8;

            private struct AoeEntry
            {
                public ulong ActorId;
                public uint HazardId;
                public bool IsRect;
                public Vector2 PosXZ;
                public float RotRad;
                public float EndSec;
            }

            private readonly AoeEntry[] _entries = new AoeEntry[MaxEntries];
            private int _count;
            private int _tetherCount;
            private byte _tutorial;
            private uint _seq = 1u;

            public IceScreamFrozenSwirlComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _tetherCount = 0;
                _tutorial = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidIceScream);
                sink.RegisterOwnedActionId(AidFrozenSwirlVisual);
                sink.RegisterOwnedActionId(AidFrozenSwirl);
                sink.RegisterOwnedTetherId(TetherFreeze);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                bool isRect;
                if (cast.ActionId == AidIceScream)
                    isRect = true;
                else if (cast.ActionId == AidFrozenSwirlVisual)
                    isRect = false;
                else
                    return;

                if (_count >= MaxEntries)
                    return;

                // 36270/36272 resolve ~3.3s after their 11.7s cast bar completes (updated precisely on tether 272 when available).
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 11.7f;
                _entries[_count++] = new AoeEntry
                {
                    ActorId = caster.EntityId,
                    HazardId = 0x021100u + _seq++,
                    IsRect = isRect,
                    PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    RotRad = cast.RotationRad,
                    EndSec = castEnd + 3.3f
                };
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherFreeze)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ActorId != source.EntityId)
                        continue;

                    _entries[i].EndSec = nowSec + 14.9f;
                    _tetherCount++;
                    var isTutorial = _tutorial < 2;
                    if ((isTutorial && _tetherCount == 2) || (!isTutorial && _tetherCount == 4))
                        SortByEndSec();
                    return;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidIceScream && cast.ActionId != AidFrozenSwirlVisual)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ActorId != caster.EntityId)
                        continue;

                    RemoveAt(i);
                    if (_count == 0)
                    {
                        _tutorial++;
                        _tetherCount = 0;
                    }
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
                if (_count == 0 && _tetherCount > 0)
                    _tetherCount = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var isTutorial = _tutorial < 2;
                var max = _count > 1 && isTutorial ? 2 : _count > 3 && !isTutorial ? 4 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var startSec = MathF.Max(world.NowSec, e.EndSec - 0.35f);
                    var actionId = e.IsRect ? AidIceScream : AidFrozenSwirl;
                    var spec = e.IsRect
                        ? HazardSpec.Rect(e.PosXZ, e.RotRad, 20f, 10f, startSec, e.EndSec, ownerEntityId: e.ActorId, id: e.HazardId, dangerWeight: 2f, actionId: actionId)
                        : HazardSpec.Circle(e.PosXZ, 15f, startSec, e.EndSec, ownerEntityId: e.ActorId, id: e.HazardId, dangerWeight: 2f, actionId: actionId);
                    sink.SubmitHazard(in spec);
                }
            }

            private void SortByEndSec()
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

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_entries, idx + 1, _entries, idx, rem);
                _entries[--_count] = default;
            }
        }
    }

    private sealed class D022KahderyorModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;
        private static readonly Vector2 ArenaCenterXZ = new(-53f, -57f);
        private static readonly ArenaCutout[] ArenaCutouts =
        [
            ArenaCutout.Rect(new Vector2(-72.5f, -57f), 0.75f, 20f),
            ArenaCutout.Rect(new Vector2(-53f, -37f), 20f, 1.5f),
        ];

        private static ArenaBoundsSpec BuildArenaBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f, 0f, ArenaCutouts);

        public D022KahderyorModule()
            : base(BuildArenaBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D02WorqorZormor/D022Kahderyor.cs
            var windEarth = ActivatePersistentComponent(new WindEarthShotComponent(this));
            ActivatePersistentComponent(new WindShotStackComponent(this, windEarth));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x415Eu], priority: 1, reasonCode: "d022_debris"));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36298u, 6f, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new Gaze(this, 36297u, invertLookAt: false));
            // 36294/36293 (cast=5.0s) & 36290 (cast=4.0s): all ta=false, r=0 -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36294u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36293u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36295u, 6f, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new TowerComponent(this, 36153u, defaultRadiusYalms: 6f, defaultMinSoakers: 4, defaultMaxSoakers: 4));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36290u, HazardShape.Rect, 50f, 1f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36282u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class WindEarthShotComponent : EncounterComponent
        {
            private const uint AidWindShot = 36296u;
            private const uint AidEarthShotLine = 36299u;
            private const uint StateWind = 0x00800040u;
            private const uint StateEarth = 0x00200010u;
            private const float DefaultEffectDelaySec = 6.0f;
            private const float SnapshotWindowSec = 0.35f;
            private const float PostMapEffectGraceSec = 0.25f;

            private static readonly float[] AnglesRad =
            [
                119.997f * DegToRad,
                29.996f * DegToRad,
                -80.001f * DegToRad,
                99.996f * DegToRad,
            ];

            private static readonly Vector2[] Positions =
            [
                new(-43f, -57f),
                new(-63f, -57f),
                new(-53f, -47f),
                new(-53f, -67f),
            ];

            private enum PatternKind : byte
            {
                None = 0,
                DonutAtPos = 1,
                CircleAtPos = 2,
                WindLinesSafe = 3,
                EarthLinesHazard = 4,
            }

            private PatternKind _pattern;
            private byte _index;
            private Vector2 _pos;
            private Vector2 _linePos0;
            private Vector2 _linePos1;
            private Vector2 _linePos2;
            private float _lineRot0;
            private float _lineRot1;
            private float _lineRot2;
            private float _startSec;
            private float _endSec;
            private float _clearAtSec;

            public WindEarthShotComponent(EncounterModule module) : base(module) { }

            public bool IsActive => _pattern != PatternKind.None;

            public override void Reset()
            {
                _pattern = PatternKind.None;
                _index = 0;
                _clearAtSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidEarthShotLine);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                var state = mapEffect.State;
                if (state == StateWind || state == StateEarth)
                {
                    var isWind = state == StateWind;
                    _index = mapEffect.Index;
                    _startSec = mapEffect.ObservedAtSec;
                    _endSec = mapEffect.ObservedAtSec + DefaultEffectDelaySec;
                    _clearAtSec = 0f;
                    switch (mapEffect.Index)
                    {
                        case 0x1E:
                            _pattern = isWind ? PatternKind.DonutAtPos : PatternKind.CircleAtPos;
                            _pos = Positions[0];
                            break;
                        case 0x1F:
                            _pattern = isWind ? PatternKind.DonutAtPos : PatternKind.CircleAtPos;
                            _pos = Positions[1];
                            break;
                        case 0x20:
                            _pattern = isWind ? PatternKind.WindLinesSafe : PatternKind.EarthLinesHazard;
                            _linePos0 = Positions[0];
                            _linePos1 = Positions[2];
                            _linePos2 = Positions[3];
                            _lineRot0 = AnglesRad[1];
                            _lineRot1 = AnglesRad[3];
                            _lineRot2 = AnglesRad[0];
                            break;
                        case 0x21:
                            _pattern = isWind ? PatternKind.WindLinesSafe : PatternKind.EarthLinesHazard;
                            _linePos0 = Positions[1];
                            _linePos1 = Positions[2];
                            _linePos2 = Positions[3];
                            _lineRot0 = AnglesRad[1];
                            _lineRot1 = AnglesRad[0];
                            _lineRot2 = AnglesRad[2];
                            break;
                    }
                }
                else if (state is 0x02000001u or 0x04000004u or 0x08000004u or 0x01000001u)
                {
                    if (_pattern != PatternKind.None)
                    {
                        var graceEnd = mapEffect.ObservedAtSec + PostMapEffectGraceSec;
                        if (graceEnd > _endSec)
                            _endSec = graceEnd;
                        _clearAtSec = graceEnd;
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidEarthShotLine
                    && _pattern is PatternKind.CircleAtPos or PatternKind.EarthLinesHazard)
                {
                    _pattern = PatternKind.None;
                    _clearAtSec = 0f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pattern != PatternKind.None
                    && ((_clearAtSec > 0f && world.NowSec > _clearAtSec) || world.NowSec > _endSec + 0.5f))
                {
                    _pattern = PatternKind.None;
                    _clearAtSec = 0f;
                }
            }

            public bool IsPositionSafeForWindStack(Vector2 pos)
            {
                return _pattern switch
                {
                    PatternKind.DonutAtPos => Vector2.DistanceSquared(pos, _pos) <= 64f,
                    PatternKind.WindLinesSafe => IsInsideLine(pos, _linePos0, _lineRot0, 1f)
                        || IsInsideLine(pos, _linePos1, _lineRot1, 1f)
                        || IsInsideLine(pos, _linePos2, _lineRot2, 1f),
                    PatternKind.CircleAtPos => Vector2.DistanceSquared(pos, _pos) > 225f,
                    PatternKind.EarthLinesHazard => !IsInsideLine(pos, _linePos0, _lineRot0, 7f)
                        && !IsInsideLine(pos, _linePos1, _lineRot1, 7f)
                        && !IsInsideLine(pos, _linePos2, _lineRot2, 7f),
                    _ => true
                };
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var hazardStartSec = MathF.Max(world.NowSec, _endSec - SnapshotWindowSec);
                switch (_pattern)
                {
                    case PatternKind.DonutAtPos:
                        sink.SubmitHazard(HazardSpec.Donut(_pos, 8f, 50f, hazardStartSec, _endSec, id: 0x022001u, dangerWeight: 2f, actionId: AidWindShot));
                        break;
                    case PatternKind.CircleAtPos:
                        sink.SubmitHazard(HazardSpec.Circle(_pos, 15f, hazardStartSec, _endSec, id: 0x022002u, dangerWeight: 2f, actionId: AidEarthShotLine));
                        break;
                    case PatternKind.WindLinesSafe:
                    {
                        var safePt = FindClosestPointOnLines(world.Player.PosXZ);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = safePt,
                            RadiusYalms = 1.5f,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 6f,
                            StartSec = _startSec,
                            EndSec = _endSec,
                            IsMandatory = true
                        });
                        EmitLineMarker(sink, 0x022010u, _linePos0, _lineRot0);
                        EmitLineMarker(sink, 0x022011u, _linePos1, _lineRot1);
                        EmitLineMarker(sink, 0x022012u, _linePos2, _lineRot2);
                        break;
                    }
                    case PatternKind.EarthLinesHazard:
                    {
                        sink.SubmitHazard(HazardSpec.Rect(_linePos0, _lineRot0, 50f, 7f, hazardStartSec, _endSec, backLengthYalms: 50f, id: 0x022020u, dangerWeight: 2f, actionId: AidEarthShotLine));
                        sink.SubmitHazard(HazardSpec.Rect(_linePos1, _lineRot1, 50f, 7f, hazardStartSec, _endSec, backLengthYalms: 50f, id: 0x022021u, dangerWeight: 2f, actionId: AidEarthShotLine));
                        sink.SubmitHazard(HazardSpec.Rect(_linePos2, _lineRot2, 50f, 7f, hazardStartSec, _endSec, backLengthYalms: 50f, id: 0x022022u, dangerWeight: 2f, actionId: AidEarthShotLine));
                        if (world.Player.Role != JobRole.Tank)
                        {
                            var is20 = _index == 0x20;
                            var dirRad = is20 ? -40f * DegToRad : 0f;
                            var halfW = is20 ? 1f : 10f;
                            sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ, dirRad, 20f, halfW, hazardStartSec, _endSec, backLengthYalms: 20f, id: 0x022023u, dangerWeight: 1.5f, actionId: AidEarthShotLine));
                        }
                        else
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = ArenaCenterXZ,
                                RadiusYalms = 12f,
                                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                                Weight = 4f,
                                StartSec = _startSec,
                                EndSec = _endSec,
                                IsMandatory = true
                            });
                        }
                        break;
                    }
                }
            }

            private static bool IsInsideLine(Vector2 pt, Vector2 lineOrigin, float rotRad, float halfWidth)
            {
                var fwd = MechanicsMath.DirectionFromFacing(rotRad);
                var right = new Vector2(-fwd.Y, fwd.X);
                var d = pt - lineOrigin;
                var along = MathF.Abs(Vector2.Dot(d, fwd));
                var perp = MathF.Abs(Vector2.Dot(d, right));
                return along <= 50f && perp <= halfWidth;
            }

            private Vector2 FindClosestPointOnLines(Vector2 playerPos)
            {
                var best = ProjectOntoLine(playerPos, _linePos0, _lineRot0);
                var bestDist = Vector2.DistanceSquared(playerPos, best);
                var p1 = ProjectOntoLine(playerPos, _linePos1, _lineRot1);
                var d1 = Vector2.DistanceSquared(playerPos, p1);
                if (d1 < bestDist) { best = p1; bestDist = d1; }
                var p2 = ProjectOntoLine(playerPos, _linePos2, _lineRot2);
                if (Vector2.DistanceSquared(playerPos, p2) < bestDist) best = p2;
                return best;
            }

            private static Vector2 ProjectOntoLine(Vector2 playerPos, Vector2 lineOrigin, float rotRad)
            {
                var fwd = MechanicsMath.DirectionFromFacing(rotRad);
                var t = Vector2.Dot(playerPos - lineOrigin, fwd);
                var proj = lineOrigin + fwd * t;
                var fromCenter = proj - ArenaCenterXZ;
                var len = fromCenter.Length();
                if (len > 17.5f)
                    proj = ArenaCenterXZ + fromCenter * (17.5f / len);
                return proj;
            }

            private void EmitLineMarker(IMechanicSink sink, uint id, Vector2 origin, float rotRad)
            {
                var fwd = MechanicsMath.DirectionFromFacing(rotRad);
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = id,
                    Kind = RadarMarkerKind.LineLink,
                    PosXZ = origin - fwd * 18f,
                    SecondaryXZ = origin + fwd * 18f,
                    ExpiresAtSec = _endSec,
                    Label = "SAFE"
                });
            }
        }

        private sealed class WindShotStackComponent : EncounterComponent
        {
            private const uint AidWindShot = 36296u;
            private const uint IconWindShot = 511u;
            private readonly WindEarthShotComponent _windEarth;
            private bool _active;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public WindShotStackComponent(EncounterModule module, WindEarthShotComponent windEarth) : base(module)
            {
                _windEarth = windEarth;
            }

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWindShot);
                sink.RegisterOwnedHeadmarkerId(IconWindShot);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWindShot)
                    return;
                _active = true;
                _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWindShot)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.25f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                if (!_windEarth.IsActive)
                {
                    if (_targetId == 0UL || _targetId == world.Player.EntityId)
                        return;
                    if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                        return;
                    sink.SubmitHazard(HazardSpec.Donut(
                        target.PosXZ, 5f, 10f, _startSec, _endSec,
                        HazardCertainty.AllyOwnedDynamic, _targetId, AidWindShot, dangerWeight: 2f, actionId: AidWindShot));
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = target.PosXZ,
                        RadiusYalms = 4.8f,
                        TargetEntityId = _targetId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                    return;
                }

                // Prefer stacking on the closest safe ally while crystal lines/donuts are active.
                var selfId = world.Player.EntityId;
                var selfPos = world.Player.PosXZ;
                var hasSafeAlly = false;
                var bestDistSq = float.MaxValue;
                var bestAllyId = 0UL;
                var bestAllyPos = Vector2.Zero;

                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var p = ref world.Party[i];
                    if (p.EntityId == selfId || p.IsDead)
                        continue;
                    if (!_windEarth.IsPositionSafeForWindStack(p.PosXZ))
                        continue;

                    var dSq = Vector2.DistanceSquared(selfPos, p.PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestAllyId = p.EntityId;
                        bestAllyPos = p.PosXZ;
                        hasSafeAlly = true;
                    }
                }

                if (hasSafeAlly)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = bestAllyPos,
                        RadiusYalms = 1.66f,
                        TargetEntityId = bestAllyId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 7f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }
        }
    }

    private sealed class D023GurfurlurModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;
        private static readonly Vector2 ArenaCenterXZ = new(-54f, -195f);

        public D023GurfurlurModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D02WorqorZormor/D023Gurfurlur.cs
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(new AuraSphereComponent(this));
            var allfire = ActivatePersistentComponent(new AllfireComponent(this));
            ActivatePersistentComponent(new GreatFloodComponent(this, allfire));
            ActivatePersistentComponent(new SledgeHammerLineStackComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36306u, 6f, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 36310u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            var whirlwinds = ActivatePersistentComponent(new BitingWindComponent(this));
            ActivatePersistentComponent(new Windswrath2Component(this, whirlwinds));
            // 36302 (Bombardment): Lumina cast=6.8s, ct=12, er=4, xa=4, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36302u, HazardShape.Rect, 4f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.8f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36320u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36307u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36310u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36314u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 39074u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36375u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ArenaChangeComponent : EncounterComponent
        {
            private const uint AidHeavingHaymaker = 36375u;
            private bool _shrunk;
            private bool _warningActive;
            private float _warnStartSec;
            private float _warnEndSec;

            public ArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _shrunk = false;
                _warningActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidHeavingHaymaker || _shrunk)
                    return;
                _warningActive = true;
                _warnEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.3f) + 0.6f;
                _warnStartSec = MathF.Max(nowSec, _warnEndSec - 0.35f);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x18 && mapEffect.State == 0x00020001u)
                {
                    _shrunk = true;
                    _warningActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f));
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warnEndSec + 0.5f)
                    _warningActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_shrunk)
                    sink.SetArenaBounds(ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f));
                if (_warningActive)
                {
                    // Outer ring between 20 and 24.5 square.
                    sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ + new Vector2(0f, -22.25f), 0f, 2.25f, 24.5f, _warnStartSec, _warnEndSec, backLengthYalms: 2.25f, id: 0x023001u, dangerWeight: 2f, actionId: AidHeavingHaymaker));
                    sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ + new Vector2(0f, 22.25f), 0f, 2.25f, 24.5f, _warnStartSec, _warnEndSec, backLengthYalms: 2.25f, id: 0x023002u, dangerWeight: 2f, actionId: AidHeavingHaymaker));
                    sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ + new Vector2(-22.25f, 0f), 0f, 20f, 2.25f, _warnStartSec, _warnEndSec, backLengthYalms: 20f, id: 0x023003u, dangerWeight: 2f, actionId: AidHeavingHaymaker));
                    sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ + new Vector2(22.25f, 0f), 0f, 20f, 2.25f, _warnStartSec, _warnEndSec, backLengthYalms: 20f, id: 0x023004u, dangerWeight: 2f, actionId: AidHeavingHaymaker));
                }
            }
        }

        private sealed class AuraSphereComponent : EncounterComponent
        {
            private const uint OidAuraSphere = 0x4162u;
            private const uint AidAuraSpherePlayer = 36321u;
            private const uint AidAuraSphereBoss = 36322u;
            private const int MaxTrackedOrbs = 16;
            private const float MovingSpeedThresholdYps = 0.5f;
            private const float MaxTrackedSpeedYps = 6.0f;
            private const float DefaultPlayerSpeedYps = 6.0f;
            private const float BossCollisionRadiusYalms = 3.8f;
            private const float LeadThroughSec = 0.35f;
            private const float GoalAimRadiusYalms = 0.25f;
            private const float AllyClaimRadiusSq = 6.25f;

            private struct OrbTrack
            {
                public ulong EntityId;
                public Vector2 LastPosXZ;
                public Vector2 VelXZ;
                public float LastSampleSec;
                public bool SeenThisFrame;
            }

            private readonly OrbTrack[] _tracks = new OrbTrack[MaxTrackedOrbs];
            private int _trackCount;

            public AuraSphereComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_tracks, 0, _trackCount);
                _trackCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAuraSpherePlayer);
                sink.RegisterOwnedActionId(AidAuraSphereBoss);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < _trackCount; i++)
                    _tracks[i].SeenThisFrame = false;

                var nowSec = world.NowSec;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidAuraSphere || a.IsDead)
                        continue;

                    var found = -1;
                    for (var j = 0; j < _trackCount; j++)
                    {
                        if (_tracks[j].EntityId == a.EntityId)
                        {
                            found = j;
                            break;
                        }
                    }

                    if (found >= 0)
                    {
                        ref var t = ref _tracks[found];
                        t.SeenThisFrame = true;
                        var dt = nowSec - t.LastSampleSec;
                        if (dt >= 0.04f && dt <= 1.0f)
                        {
                            var rawVel = (a.PosXZ - t.LastPosXZ) / dt;
                            var rawSpeed = rawVel.Length();
                            if (rawSpeed > MaxTrackedSpeedYps)
                                rawVel *= MaxTrackedSpeedYps / rawSpeed;
                            t.VelXZ = t.VelXZ.LengthSquared() > 1e-4f
                                ? Vector2.Lerp(t.VelXZ, rawVel, 0.5f)
                                : rawVel;
                            t.LastPosXZ = a.PosXZ;
                            t.LastSampleSec = nowSec;
                        }
                        else if (dt > 1.0f)
                        {
                            t.LastPosXZ = a.PosXZ;
                            t.LastSampleSec = nowSec;
                            t.VelXZ = Vector2.Zero;
                        }
                    }
                    else if (_trackCount < MaxTrackedOrbs)
                    {
                        _tracks[_trackCount++] = new OrbTrack
                        {
                            EntityId = a.EntityId,
                            LastPosXZ = a.PosXZ,
                            VelXZ = Vector2.Zero,
                            LastSampleSec = nowSec,
                            SeenThisFrame = true
                        };
                    }
                }

                for (var i = _trackCount - 1; i >= 0; i--)
                {
                    if (!_tracks[i].SeenThisFrame)
                    {
                        var last = _trackCount - 1;
                        if (i < last)
                            _tracks[i] = _tracks[last];
                        _tracks[last] = default;
                        _trackCount = last;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                var selfPos = world.Player.PosXZ;
                var playerSpeed = DefaultPlayerSpeedYps;

                var hasReachable = false;
                var bestReachableCost = float.MaxValue;
                var bestReachableAim = Vector2.Zero;
                var hasFallback = false;
                var bestFallbackCost = float.MaxValue;
                var bestFallbackAim = Vector2.Zero;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidAuraSphere || a.IsDead)
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x023200u ^ unchecked((uint)a.EntityId),
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = a.PosXZ,
                        RadiusYalms = 1f,
                        Label = "ORB"
                    });

                    var vel = Vector2.Zero;
                    for (var j = 0; j < _trackCount; j++)
                    {
                        if (_tracks[j].EntityId == a.EntityId)
                        {
                            vel = _tracks[j].VelXZ;
                            break;
                        }
                    }

                    var speed = vel.Length();
                    var isMoving = speed >= MovingSpeedThresholdYps;
                    var r = a.PosXZ - selfPos;
                    var dSelfSq = r.LengthSquared();
                    var dSelf = MathF.Sqrt(dSelfSq);

                    float tToBoss;
                    float tIntercept;
                    Vector2 aimPos;
                    if (isMoving)
                    {
                        var distToCenter = Vector2.Distance(a.PosXZ, ArenaCenterXZ);
                        var remToBoss = MathF.Max(0f, distToCenter - BossCollisionRadiusYalms);
                        tToBoss = remToBoss / speed;

                        var vp2 = playerSpeed * playerSpeed;
                        var vo2 = speed * speed;
                        if (playerSpeed > speed + 0.1f)
                        {
                            var diff = vp2 - vo2;
                            var dotRV = Vector2.Dot(r, vel);
                            var disc = dotRV * dotRV + diff * dSelfSq;
                            tIntercept = disc >= 0f
                                ? MathF.Max(0f, (dotRV + MathF.Sqrt(disc)) / diff)
                                : dSelf / playerSpeed;
                        }
                        else
                        {
                            tIntercept = dSelf / playerSpeed;
                        }

                        var tAim = MathF.Min(tIntercept + LeadThroughSec, MathF.Max(0f, tToBoss - 0.10f));
                        aimPos = a.PosXZ + vel * tAim;
                    }
                    else
                    {
                        tToBoss = 10f;
                        tIntercept = dSelf / playerSpeed;
                        aimPos = a.PosXZ;
                    }

                    var allyPenalty = 0f;
                    for (var p = 0; p < world.Party.Length; p++)
                    {
                        ref readonly var ally = ref world.Party[p];
                        if (ally.EntityId == selfId || ally.IsDead)
                            continue;
                        var dAllySq = Vector2.DistanceSquared(ally.PosXZ, a.PosXZ);
                        if (dAllySq < AllyClaimRadiusSq && dAllySq < dSelfSq * 0.64f)
                        {
                            allyPenalty = 3.0f;
                            break;
                        }
                    }

                    var cost = tIntercept + allyPenalty;
                    var reachable = !isMoving || tIntercept <= tToBoss - 0.15f;
                    if (reachable)
                    {
                        if (!hasReachable || cost < bestReachableCost)
                        {
                            hasReachable = true;
                            bestReachableCost = cost;
                            bestReachableAim = aimPos;
                        }
                    }

                    if (!hasFallback || cost < bestFallbackCost)
                    {
                        hasFallback = true;
                        bestFallbackCost = cost;
                        bestFallbackAim = aimPos;
                    }
                }

                if (hasReachable || hasFallback)
                {
                    var chosenAim = hasReachable ? bestReachableAim : bestFallbackAim;
                    sink.SubmitSprintWindow(new SprintWindowSpec
                    {
                        WindowId = 0x023201u,
                        Priority = SprintPriority.ContingencySafety,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 4f,
                        MinDistanceYalms = 8f,
                        ReasonCode = "d023_orbs"
                    });
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = chosenAim,
                        RadiusYalms = GoalAimRadiusYalms,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 8f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 5f,
                        IsMandatory = true
                    });
                }
            }
        }

        private sealed class AllfireComponent : EncounterComponent
        {
            private const uint AidAllfire1 = 36303u;
            private const uint AidAllfire2 = 36304u;
            private const uint AidAllfire3 = 36305u;
            private const uint AidGreatFlood = 36307u;
            private const int MaxEntries = 32;

            private struct AoeEntry
            {
                public uint HazardId;
                public uint ActionId;
                public Vector2 PosXZ;
                public float RotRad;
                public float EndSec;
            }

            private readonly AoeEntry[] _entries = new AoeEntry[MaxEntries];
            private int _count;
            private bool _first = true;
            private uint _seq = 1u;

            public AllfireComponent(EncounterModule module) : base(module) { }

            public int ActiveCount => _count;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _first = true;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAllfire1);
                sink.RegisterOwnedActionId(AidAllfire2);
                sink.RegisterOwnedActionId(AidAllfire3);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_first && (cast.ActionId == AidAllfire1 || cast.ActionId == AidAllfire2 || cast.ActionId == AidAllfire3))
                {
                    if (_count >= MaxEntries)
                        return;
                    _entries[_count++] = new AoeEntry
                    {
                        HazardId = 0x023300u + _seq++,
                        ActionId = cast.ActionId,
                        PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        RotRad = cast.RotationRad,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f
                    };
                    SortByEndSec();
                }
                else if (!_first && cast.ActionId == AidGreatFlood)
                {
                    if (_count >= MaxEntries)
                        return;
                    _entries[_count++] = new AoeEntry
                    {
                        HazardId = 0x023350u + _seq++,
                        ActionId = cast.ActionId,
                        PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        RotRad = cast.RotationRad,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;
                if (cast.ActionId is AidAllfire1 or AidAllfire2 or AidAllfire3 or AidGreatFlood)
                {
                    RemoveAt(0);
                    if (_count == 0)
                        _first = false;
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

                if (!_first)
                {
                    ref readonly var safe = ref _entries[0];
                    var fwd = MechanicsMath.DirectionFromFacing(safe.RotRad);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = safe.PosXZ + fwd * 2.5f,
                        RadiusYalms = 8f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = safe.EndSec,
                        IsMandatory = true
                    });
                    return;
                }

                var max = _count >= 12 ? 12 : _count >= 8 ? 8 : _count >= 4 ? 4 : _count;
                var deadline = _entries[0].EndSec + 1f;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var isImminent = e.EndSec < deadline;
                    var startSec = MathF.Max(world.NowSec, e.EndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.PosXZ, e.RotRad, 10f, 5f, startSec, e.EndSec,
                        id: e.HazardId, dangerWeight: isImminent ? 3f : 0.7f, actionId: e.ActionId));
                }
            }

            private void SortByEndSec()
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

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_entries, idx + 1, _entries, idx, rem);
                _entries[--_count] = default;
            }
        }

        private sealed class GreatFloodComponent : EncounterComponent
        {
            private const uint AidGreatFlood = 36307u;
            private readonly AllfireComponent _allfire;
            private bool _active;
            private Vector2 _originXZ;
            private float _dirRad;
            private float _startSec;
            private float _endSec;

            public GreatFloodComponent(EncounterModule module, AllfireComponent allfire) : base(module)
            {
                _allfire = allfire;
            }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidGreatFlood);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidGreatFlood)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _dirRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidGreatFlood)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.2f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DirectionRad = _dirRad,
                    DistanceYalms = 25f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });

                if (_allfire.ActiveCount == 0)
                {
                    var fwd = MechanicsMath.DirectionFromFacing(_dirRad);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _originXZ + fwd * 7.5f,
                        RadiusYalms = 7.5f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }
        }

        private sealed class SledgeHammerLineStackComponent : EncounterComponent
        {
            private const uint AidMarker = 36315u;
            private const uint AidResolve = 39260u;
            private bool _active;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public SledgeHammerLineStackComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMarker);
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMarker && cast.TargetEntityId != 0UL)
                {
                    _active = true;
                    _targetId = cast.TargetEntityId;
                    _startSec = nowSec;
                    _endSec = nowSec + 4.9f;
                }
                else if (cast.ActionId == AidResolve)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL || _targetId == world.Player.EntityId || !world.HasPrimaryBoss)
                    return;
                if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;

                var srcPos = world.PrimaryBoss.PosXZ;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.LineStack,
                    OriginXZ = srcPos,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = 2.5f,
                    LengthYalms = 50f,
                    MinAlongYalms = 1.5f,
                    TargetEntityId = _targetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }

        private sealed class BitingWindComponent : EncounterComponent
        {
            private const uint AidBitingWind = 36311u;
            private const uint OidBitingWind = 0x4160u;
            private const int MaxWinds = 8;
            private const float WindRadiusYalms = 5.2f;
            private const float LookaheadLengthYalms = 2.5f;
            private const float MinMoveSpeed = 0.5f;
            private const float MaxValidSpeed = 12f;
            private const float ArenaMinX = -74f;
            private const float ArenaMaxX = -34f;

            private struct WindSlot
            {
                public bool Active;
                public ulong EntityId;
                public Vector2 PosXZ;
                public Vector2 VelXZ;
                public float LastSeenSec;
            }

            private readonly WindSlot[] _slots = new WindSlot[MaxWinds];

            public BitingWindComponent(EncounterModule module) : base(module) { }

            public int ZoneCount
            {
                get
                {
                    var count = 0;
                    for (var i = 0; i < MaxWinds; i++)
                    {
                        if (_slots[i].Active)
                            count++;
                    }
                    return count;
                }
            }

            public override void Reset() => Array.Clear(_slots);

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBitingWind);
            }

            public override void Update(in EncounterWorldView world)
            {
                var nowSec = world.NowSec;
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId != OidBitingWind)
                        continue;

                    var existingIdx = FindSlot(a.EntityId);
                    if (a.IsDead || a.EventState == 7)
                    {
                        if (existingIdx >= 0)
                            _slots[existingIdx] = default;
                        continue;
                    }

                    if (existingIdx >= 0)
                    {
                        ref var slot = ref _slots[existingIdx];
                        var dt = nowSec - slot.LastSeenSec;
                        if (dt > 0.02f)
                        {
                            var instVel = (a.PosXZ - slot.PosXZ) / dt;
                            var speed = instVel.Length();
                            if (speed <= MaxValidSpeed)
                                slot.VelXZ = slot.VelXZ.LengthSquared() > 0.01f ? Vector2.Lerp(slot.VelXZ, instVel, 0.5f) : instVel;
                            slot.PosXZ = a.PosXZ;
                            slot.LastSeenSec = nowSec;
                        }
                    }
                    else
                    {
                        var freeIdx = FindFreeSlot();
                        if (freeIdx >= 0)
                        {
                            _slots[freeIdx] = new WindSlot
                            {
                                Active = true,
                                EntityId = a.EntityId,
                                PosXZ = a.PosXZ,
                                VelXZ = Vector2.Zero,
                                LastSeenSec = nowSec
                            };
                        }
                    }
                }

                for (var i = 0; i < MaxWinds; i++)
                {
                    if (_slots[i].Active && (nowSec - _slots[i].LastSeenSec) > 0.5f)
                        _slots[i] = default;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var nowSec = world.NowSec;
                var endSec = nowSec + 1.5f;
                for (var i = 0; i < MaxWinds; i++)
                {
                    ref readonly var s = ref _slots[i];
                    if (!s.Active)
                        continue;

                    var speed = s.VelXZ.Length();
                    var hid = 0x023600u ^ unchecked((uint)s.EntityId);
                    if (speed > MinMoveSpeed)
                    {
                        var dir = s.VelXZ / speed;
                        var spec = new HazardSpec
                        {
                            Id = hid,
                            ActionId = AidBitingWind,
                            Shape = HazardShape.Capsule,
                            Certainty = HazardCertainty.DeterministicStatic,
                            OriginXZ = s.PosXZ,
                            SecondaryXZ = s.PosXZ + dir * LookaheadLengthYalms,
                            Param1 = WindRadiusYalms,
                            OwnerEntityId = s.EntityId,
                            TargetPartyMask = PartyBitMask.All8,
                            StartSec = nowSec,
                            EndSec = endSec,
                            DangerWeight = 3f,
                            BlocksKnockbackTransit = true
                        };
                        sink.SubmitHazard(in spec);
                    }
                    else
                    {
                        var spec = HazardSpec.Circle(
                            s.PosXZ,
                            WindRadiusYalms,
                            nowSec,
                            endSec,
                            HazardCertainty.DeterministicStatic,
                            s.EntityId,
                            hid,
                            dangerWeight: 3f,
                            actionId: AidBitingWind) with
                        {
                            BlocksKnockbackTransit = true
                        };
                        sink.SubmitHazard(in spec);
                    }
                }
            }

            public float PredictMinSdfAt(Vector2 point, float dtSec)
            {
                var minSdf = float.PositiveInfinity;
                var dt = MathF.Max(0f, dtSec);
                for (var i = 0; i < MaxWinds; i++)
                {
                    ref readonly var s = ref _slots[i];
                    if (!s.Active)
                        continue;

                    var predX = ReflectIntoArena(s.PosXZ.X + s.VelXZ.X * dt, ArenaMinX, ArenaMaxX);
                    var predPos = new Vector2(predX, s.PosXZ.Y + s.VelXZ.Y * dt);
                    var sdf = Vector2.Distance(point, predPos) - WindRadiusYalms;
                    if (sdf < minSdf)
                        minSdf = sdf;
                }
                return minSdf;
            }

            private static float ReflectIntoArena(float x, float minX, float maxX)
            {
                var width = maxX - minX;
                if (width <= 1e-3f)
                    return x;
                var offset = x - minX;
                var period = width * 2f;
                offset %= period;
                if (offset < 0f)
                    offset += period;
                return offset <= width ? minX + offset : maxX - (offset - width);
            }

            private int FindSlot(ulong entityId)
            {
                for (var i = 0; i < MaxWinds; i++)
                {
                    if (_slots[i].Active && _slots[i].EntityId == entityId)
                        return i;
                }
                return -1;
            }

            private int FindFreeSlot()
            {
                for (var i = 0; i < MaxWinds; i++)
                {
                    if (!_slots[i].Active)
                        return i;
                }
                return -1;
            }
        }

        private sealed class Windswrath2Component : EncounterComponent
        {
            private const uint AidWindswrath2 = 39074u;
            private const uint OidBitingWind = 0x4160u;
            private const float KnockbackDistanceYalms = 15f;
            private const float KnockbackPostCastGraceSec = 1.0f;
            private const float StandRadiusYalms = 3.5f;
            private const float ArenaInnerHalfExtent = 19.5f;
            private readonly BitingWindComponent _whirlwinds;

            private enum WindPattern : byte { None = 0, EWEW = 1, WEWE = 2 }
            private WindPattern _pattern;
            private bool _active;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;
            private int _lockedAngleIdx = -1;
            private float _lockedAngleRad;
            private bool _hasLockedAngle;

            private static readonly float[] AnglesWeWe =
            [
                15f * DegToRad,
                -165f * DegToRad,
                105f * DegToRad,
                -75f * DegToRad,
            ];

            private static readonly float[] AnglesEwEw =
            [
                -15f * DegToRad,
                165f * DegToRad,
                -105f * DegToRad,
                75f * DegToRad,
            ];

            private static readonly float[] FallbackAngles8 =
            [
                0f,
                45f * DegToRad,
                90f * DegToRad,
                135f * DegToRad,
                180f * DegToRad,
                -135f * DegToRad,
                -90f * DegToRad,
                -45f * DegToRad,
            ];

            public Windswrath2Component(EncounterModule module, BitingWindComponent whirlwinds) : base(module)
            {
                _whirlwinds = whirlwinds;
            }

            public override void Reset()
            {
                _active = false;
                _pattern = WindPattern.None;
                _lockedAngleIdx = -1;
                _hasLockedAngle = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidWindswrath2);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidBitingWind && MathF.Abs(actor.PosXZ.Y + 180f) < 1.5f)
                    _pattern = actor.PosXZ.X < ArenaCenterXZ.X ? WindPattern.EWEW : WindPattern.WEWE;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWindswrath2)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 15f;
                _lockedAngleIdx = -1;
                _hasLockedAngle = false;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                // Keep knockback anchor alive until server displacement executes (~0.7s after CastFinished).
                if (cast.ActionId == AidWindswrath2 && _active)
                    _endSec = MathF.Max(_endSec, nowSec + KnockbackPostCastGraceSec);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pattern == WindPattern.None)
                {
                    var actors = world.Actors;
                    for (var i = 0; i < actors.Length; i++)
                    {
                        ref readonly var a = ref actors[i];
                        if (a.DataId == OidBitingWind && !a.IsDead && MathF.Abs(a.PosXZ.Y + 180f) < 1.5f)
                        {
                            _pattern = a.PosXZ.X < ArenaCenterXZ.X ? WindPattern.EWEW : WindPattern.WEWE;
                            break;
                        }
                    }
                }

                if (_active && world.NowSec > _endSec + 0.1f)
                {
                    _active = false;
                    _lockedAngleIdx = -1;
                    _hasLockedAngle = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = KnockbackDistanceYalms,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });

                if (_whirlwinds.ZoneCount == 0)
                    return;

                var remainingSec = MathF.Max(0f, _endSec - world.NowSec);
                if (remainingSec <= 4.0f)
                {
                    var predDtSec = remainingSec + 0.5f;
                    var needReselect = !_hasLockedAngle;
                    if (_hasLockedAngle)
                    {
                        var lockedDir = MechanicsMath.DirectionFromFacing(_lockedAngleRad);
                        var lockedLanding = _originXZ + lockedDir * (StandRadiusYalms + KnockbackDistanceYalms);
                        var lockedInArena = MathF.Abs(lockedLanding.X - ArenaCenterXZ.X) <= ArenaInnerHalfExtent
                            && MathF.Abs(lockedLanding.Y - ArenaCenterXZ.Y) <= ArenaInnerHalfExtent;
                        if (!lockedInArena || _whirlwinds.PredictMinSdfAt(lockedLanding, predDtSec) < 0.5f)
                            needReselect = true;
                    }

                    if (needReselect)
                    {
                        var angles = _pattern switch
                        {
                            WindPattern.WEWE => AnglesWeWe,
                            WindPattern.EWEW => AnglesEwEw,
                            _ => FallbackAngles8
                        };
                        SelectSafeAngle(world.Player.PosXZ, angles, predDtSec);
                    }

                    if (_hasLockedAngle)
                    {
                        var bestPos = _originXZ + MechanicsMath.DirectionFromFacing(_lockedAngleRad) * StandRadiusYalms;
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = bestPos,
                            RadiusYalms = 1.2f,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 8f,
                            StartSec = world.NowSec,
                            EndSec = _endSec,
                            IsMandatory = true
                        });
                    }
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _originXZ,
                        RadiusYalms = 8f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = _endSec,
                        IsMandatory = false
                    });
                }
            }

            private void SelectSafeAngle(Vector2 selfPos, float[] angles, float predDtSec)
            {
                var foundSafe = false;
                var bestSafeIdx = 0;
                var bestSafeDistSq = float.MaxValue;
                var bestFallbackIdx = 0;
                var bestFallbackSdf = float.NegativeInfinity;

                for (var i = 0; i < angles.Length; i++)
                {
                    var dir = MechanicsMath.DirectionFromFacing(angles[i]);
                    var cand = _originXZ + dir * StandRadiusYalms;
                    var landing = _originXZ + dir * (StandRadiusYalms + KnockbackDistanceYalms);
                    var inArena = MathF.Abs(landing.X - ArenaCenterXZ.X) <= ArenaInnerHalfExtent
                        && MathF.Abs(landing.Y - ArenaCenterXZ.Y) <= ArenaInnerHalfExtent;
                    var landingSdf = _whirlwinds.PredictMinSdfAt(landing, predDtSec);
                    var candSdf = _whirlwinds.PredictMinSdfAt(cand, 0f);
                    var scoreSdf = inArena ? landingSdf : landingSdf - 10f;

                    if (scoreSdf > bestFallbackSdf)
                    {
                        bestFallbackSdf = scoreSdf;
                        bestFallbackIdx = i;
                    }

                    if (inArena && landingSdf >= 1.5f && candSdf >= 0.5f)
                    {
                        var dSq = Vector2.DistanceSquared(selfPos, cand);
                        if (!foundSafe || dSq < bestSafeDistSq)
                        {
                            foundSafe = true;
                            bestSafeDistSq = dSq;
                            bestSafeIdx = i;
                        }
                    }
                }

                _lockedAngleIdx = foundSafe ? bestSafeIdx : bestFallbackIdx;
                _lockedAngleRad = angles[_lockedAngleIdx];
                _hasLockedAngle = true;
            }
        }
    }
}
