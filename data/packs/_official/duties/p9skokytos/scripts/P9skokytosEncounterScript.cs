using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P9skokytos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 937 for duty 'p9skokytos' (Territory 1148).
/// </summary>
public sealed class P9skokytosEncounterScript : EcsEncounterModule
{
    public const string Key = "p9skokytos";
    public const uint MapTerritoryId = 1148u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P9skokytosEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P9SKokytos/P9SKokytos.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3ED7u, 10, isBoss: true);
        b.SimpleAoe(33118u, HazardShape.Rect, 4f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33119u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33121u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34709u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34710u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33139u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33140u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Raidwides and visual cues
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33101u, severity: 4, hintCode: "gluttonys_augur");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33051u, severity: 4, hintCode: "soul_surge");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33159u, severity: 4, hintCode: "beastly_fury");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33160u, severity: 5, hintCode: "ecliptic_meteor");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33154u, severity: 5, hintCode: "shock_tower_fail");
        // Dualspell / Two Minds cues and Blizzard donuts (14-40 out, 8-40 in)
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33108u, severity: 2, hintCode: "dualspell_ice_fire");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33109u, severity: 2, hintCode: "dualspell_ice_lightning");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33058u, severity: 2, hintCode: "dualspell_visual_fire");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33059u, severity: 2, hintCode: "dualspell_visual_ice");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33116u, severity: 2, hintCode: "dualspell_visual_lightning");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33156u, severity: 2, hintCode: "two_minds_ice_fire");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33157u, severity: 2, hintCode: "two_minds_ice_lightning");
        b.SimpleAoe(33111u, HazardShape.Donut, 40f, 14f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3f);
        b.SimpleAoe(33113u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3f);
        // Front/Rear Combination cues and Roundhouse/Swinging Kick AoEs
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33127u, severity: 2, hintCode: "front_combo_out");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33128u, severity: 2, hintCode: "front_combo_in");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33129u, severity: 2, hintCode: "rear_combo_out");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33130u, severity: 2, hintCode: "rear_combo_in");
        b.SimpleAoe(33336u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 0.7f);
        b.SimpleAoe(33337u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 0.7f);
        b.SimpleAoe(33314u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 0.7f);
        b.SimpleAoe(33315u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 0.7f);
        // Archaic Demolish and Chimeric Succession / Firestrikes cues
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33133u, severity: 3, hintCode: "archaic_demolish");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34702u, severity: 2, hintCode: "front_firestrikes");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34703u, severity: 2, hintCode: "rear_firestrikes");
        // Levinstrike Summoning explosions and defamations (Icemeld range 20)
        b.SimpleAoe(33151u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 2f);
        b.SimpleAoe(33155u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
        b.SimpleAoe(33168u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
        b.SimpleAoe(33169u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
        b.SimpleAoe(33170u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
        // Thunderbolt proteans (range 40 45-deg cone -> halfAngle 0.393 rad)
        b.SimpleAoe(33146u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 2f);
        // Levinstrike limit cut icons (1-8) and Ecliptic Meteor comet marker
        b.Icon(79u, 1079, 6f, 10f);
        b.Icon(80u, 1080, 6f, 10f);
        b.Icon(81u, 1081, 6f, 10f);
        b.Icon(82u, 1082, 6f, 10f);
        b.Icon(83u, 1083, 6f, 10f);
        b.Icon(84u, 1084, 6f, 10f);
        b.Icon(85u, 1085, 6f, 10f);
        b.Icon(86u, 1086, 6f, 10f);
        b.Icon(435u, 1435, 10f, 7f);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2013313u, dropActionId: 33137u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3EDAu], priority: 10));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 468u, 6f, durationSec: 5f, clearActionId: 33106u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 330u, 20f, durationSec: 6f, clearActionId: 33152u));
        ActivatePersistentComponent(new ArchaicRockbreakerShockwaveComponent(this));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33122u, 6f, minSize: 2, maxSize: 2, groupingMode: PartyGroupingMode.PartnerPairs));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33134u, 6f, minSize: 4, maxSize: 4, groupingMode: PartyGroupingMode.LightParty));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33144u, 6f, minSize: 2, maxSize: 2, groupingMode: PartyGroupingMode.PartnerPairs));
        ActivatePersistentComponent(new StackWithCastComponent(this, 34707u, 6f, minSize: 2, maxSize: 4, groupingMode: PartyGroupingMode.Auto));
        ActivatePersistentComponent(new StackWithCastComponent(this, 34708u, 6f, minSize: 2, maxSize: 4, groupingMode: PartyGroupingMode.Auto));
        ActivatePersistentComponent(new LevinstrikeLimitCutComponent(this));
    }

    private sealed class LevinstrikeLimitCutComponent : EncounterComponent
    {
        private const uint IconLimitCutBase = 79u;
        private const uint IconDefamation = 330u;
        private const uint AidTower = 33153u;
        private const uint AidDefamationResolve = 33152u;
        private const uint AidJumpResolve = 33151u;

        private readonly ulong[] _lcTargetIds = new ulong[8];
        private readonly byte[] _lcOrderBySlot = new byte[8];
        private PartyBitMask _defamMask;
        private readonly ulong[] _defamIds = new ulong[4];
        private readonly float[] _defamEnds = new float[4];
        private int _defamCount;
        private float _lcEndSec;
        private readonly Vector2[] _towerPos = new Vector2[4];
        private readonly float[] _towerEnd = new float[4];
        private int _towerCount;

        public LevinstrikeLimitCutComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lcTargetIds, 0, 8);
            Array.Clear(_lcOrderBySlot, 0, 8);
            _defamMask = PartyBitMask.Empty;
            Array.Clear(_defamIds, 0, _defamIds.Length);
            Array.Clear(_defamEnds, 0, _defamEnds.Length);
            _defamCount = 0;
            _lcEndSec = 0f;
            _towerCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTower);
            sink.RegisterOwnedActionId(AidDefamationResolve);
            sink.RegisterOwnedActionId(AidJumpResolve);
            sink.RegisterOwnedHeadmarkerId(IconDefamation);
            for (uint i = 0; i < 8u; i++)
                sink.RegisterOwnedHeadmarkerId(IconLimitCutBase + i);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolved = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (resolved == 0UL)
                return;
            if (iconId is >= IconLimitCutBase and <= (IconLimitCutBase + 7u))
            {
                _lcTargetIds[iconId - IconLimitCutBase] = resolved;
                _lcEndSec = nowSec + 28f;
            }
            else if (iconId == IconDefamation)
            {
                var endSec = nowSec + 15f;
                for (var i = 0; i < _defamCount; i++)
                {
                    if (_defamIds[i] == resolved)
                    {
                        _defamEnds[i] = endSec;
                        return;
                    }
                }
                if (_defamCount < _defamIds.Length)
                {
                    _defamIds[_defamCount] = resolved;
                    _defamEnds[_defamCount] = endSec;
                    _defamCount++;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTower && _towerCount < _towerPos.Length)
            {
                _towerPos[_towerCount] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _towerEnd[_towerCount] = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
                _towerCount++;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTower)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _towerCount - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_towerPos[i], pos) < 4f)
                    {
                        _towerCount--;
                        _towerPos[i] = _towerPos[_towerCount];
                        _towerEnd[i] = _towerEnd[_towerCount];
                        break;
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDefamationResolve)
            {
                var hitId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.EntityId;
                var removed = false;
                if (hitId != 0UL)
                {
                    for (var i = _defamCount - 1; i >= 0; i--)
                    {
                        if (_defamIds[i] == hitId)
                        {
                            _defamCount--;
                            _defamIds[i] = _defamIds[_defamCount];
                            _defamEnds[i] = _defamEnds[_defamCount];
                            removed = true;
                            break;
                        }
                    }
                }
                if (!removed && _defamCount > 0)
                {
                    // Remove earliest-expiring defamation if server did not supply TargetEntityId.
                    var oldest = 0;
                    for (var i = 1; i < _defamCount; i++)
                    {
                        if (_defamEnds[i] < _defamEnds[oldest])
                            oldest = i;
                    }
                    _defamCount--;
                    _defamIds[oldest] = _defamIds[_defamCount];
                    _defamEnds[oldest] = _defamEnds[_defamCount];
                }
            }
            else if (cast.ActionId == AidJumpResolve && _lcEndSec > nowSec)
            {
                _lcEndSec = MathF.Max(_lcEndSec, nowSec + 8f);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_lcEndSec > 0f && now > _lcEndSec)
            {
                Array.Clear(_lcTargetIds, 0, 8);
                Array.Clear(_lcOrderBySlot, 0, 8);
                _lcEndSec = 0f;
            }
            _defamMask = PartyBitMask.Empty;
            for (var i = _defamCount - 1; i >= 0; i--)
            {
                if (now > _defamEnds[i])
                {
                    _defamCount--;
                    _defamIds[i] = _defamIds[_defamCount];
                    _defamEnds[i] = _defamEnds[_defamCount];
                    continue;
                }
                if (world.TryFindPartySlot(_defamIds[i], out var s) && (uint)s < 8u)
                    _defamMask = _defamMask.With(s);
            }
            for (var i = 0; i < 8; i++)
            {
                if (_lcTargetIds[i] != 0UL && world.TryFindPartySlot(_lcTargetIds[i], out var s) && (uint)s < 8u)
                    _lcOrderBySlot[s] = (byte)(i + 1);
            }
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (now > _towerEnd[i] + 0.3f)
                {
                    _towerCount--;
                    _towerPos[i] = _towerPos[_towerCount];
                    _towerEnd[i] = _towerEnd[_towerCount];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_towerCount > 0)
            {
                // Exclude defamation holders and Limit Cut odd-numbered fire-orb jumpers from soaking Shock towers.
                var forbidden = _defamMask;
                for (var s = 0; s < 8; s++)
                {
                    if (_lcOrderBySlot[s] is 1 or 3 or 5 or 7)
                        forbidden = forbidden.With(s);
                }
                var allowed = PartyBitMask.All8 & ~forbidden;
                if (allowed.Bits == 0UL)
                    allowed = PartyBitMask.All8;

                var slots = default(SlotCandidateBuffer8);
                var count = (byte)Math.Min(_towerCount, 4);
                var earliestEnd = _towerEnd[0];
                for (var i = 0; i < count; i++)
                {
                    if (_towerEnd[i] < earliestEnd) earliestEnd = _towerEnd[i];
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _towerPos[i],
                        CoreRadiusYalms = 3.0f,
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = forbidden,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidTower,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = count,
                    Slots = slots,
                    ResolveAtSec = earliestEnd,
                    AllowedPartyMask = allowed,
                    IsSingleSoakerTowerSet = true
                });
            }
        }
    }

    private sealed class ArchaicRockbreakerShockwaveComponent : EncounterComponent
    {
        private const uint AidShockwave = 33120u;
        private static readonly Vector2 ArenaCenter = new(100f, 100f);
        private static readonly SafeWallSegment[] WallsCard =
        [
            new SafeWallSegment(new Vector2(93f, 117.5f), new Vector2(108f, 117.5f)),
            new SafeWallSegment(new Vector2(82.5f, 93f), new Vector2(82.5f, 108f)),
            new SafeWallSegment(new Vector2(117.5f, 93f), new Vector2(117.5f, 108f)),
            new SafeWallSegment(new Vector2(93f, 82.5f), new Vector2(108f, 82.5f))
        ];
        private static readonly SafeWallSegment[] WallsIntercard = BuildRotatedWalls();

        private bool? _cardinal;
        private bool _active;
        private float _startSec;
        private float _endSec;

        public ArchaicRockbreakerShockwaveComponent(EncounterModule module) : base(module) { }

        private static SafeWallSegment[] BuildRotatedWalls()
        {
            var (sin, cos) = MathF.SinCos(45f * (MathF.PI / 180f));
            var walls = new SafeWallSegment[4];
            for (var i = 0; i < 4; i++)
                walls[i] = new SafeWallSegment(Rotate(WallsCard[i].A, sin, cos), Rotate(WallsCard[i].B, sin, cos));
            return walls;
        }

        private static Vector2 Rotate(Vector2 p, float sin, float cos)
        {
            var d = p - ArenaCenter;
            return new Vector2(ArenaCenter.X + (d.X * cos) + (d.Y * sin), ArenaCenter.Y - (d.X * sin) + (d.Y * cos));
        }

        public override void Reset()
        {
            _cardinal = null;
            _active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShockwave);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State == 0x00020001u)
            {
                if (mapEffect.Index == 2) _cardinal = true;
                else if (mapEffect.Index == 3) _cardinal = false;
            }
            else if (mapEffect.State == 0x00080004u && mapEffect.Index is 2 or 3)
            {
                _cardinal = null;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidShockwave)
                return;
            _active = true;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidShockwave)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var buf = default(SafeWallSegmentBuffer8);
            byte count = 0;
            if (_cardinal.HasValue)
            {
                var src = _cardinal.Value ? WallsCard : WallsIntercard;
                for (var i = 0; i < 4; i++)
                    buf[i] = src[i];
                count = 4;
            }

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = ArenaCenter,
                DistanceYalms = 21f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = false,
                TargetPartyMask = PartyBitMask.All8,
                SafeWalls = buf,
                SafeWallCount = count
            });
        }
    }
}
