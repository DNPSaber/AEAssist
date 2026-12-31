using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement;

public sealed partial class CriticalengagementEncounterScript
{
    private sealed class OpenWorldTowersComponent : EncounterComponent
    {
        private const int MaxTowers = 16;

        private struct OpenTower
        {
            public ulong EntityId;
            public Vector2 PosXZ;
            public float ResolveAtSec;
        }

        private readonly uint _visualDataId;
        private readonly uint _resolveActionId1;
        private readonly uint _resolveActionId2;
        private readonly float _radiusYalms;
        private readonly float _delaySec;
        private readonly OpenTower[] _towers = new OpenTower[MaxTowers];
        private int _count;

        public OpenWorldTowersComponent(
            EncounterModule module,
            uint visualDataId,
            uint resolveActionId1,
            uint resolveActionId2,
            float radiusYalms,
            float delaySec)
            : base(module)
        {
            _visualDataId = visualDataId;
            _resolveActionId1 = resolveActionId1;
            _resolveActionId2 = resolveActionId2;
            _radiusYalms = radiusYalms;
            _delaySec = delaySec;
        }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            if (_resolveActionId1 != 0u)
                sink.RegisterOwnedActionId(_resolveActionId1);
            if (_resolveActionId2 != 0u)
                sink.RegisterOwnedActionId(_resolveActionId2);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != _visualDataId || _count >= MaxTowers)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_towers[i].EntityId == actor.EntityId)
                    return;
            }
            _towers[_count++] = new OpenTower
            {
                EntityId = actor.EntityId,
                PosXZ = actor.PosXZ,
                ResolveAtSec = nowSec + _delaySec
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _resolveActionId1 && cast.ActionId != _resolveActionId2)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_towers[i].PosXZ, pos) <= 1f)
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
                if (world.NowSec > _towers[i].ResolveAtSec + 1.0f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var nowSec = world.NowSec;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var t = ref _towers[i];
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = _resolveActionId1 ^ unchecked((uint)t.EntityId) ^ (uint)i,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = t.PosXZ,
                    RadiusYalms = _radiusYalms,
                    Label = "TOWER",
                    ExpiresAtSec = t.ResolveAtSec
                });
            }

            if (_count == 1)
            {
                ref readonly var t = ref _towers[0];
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = t.PosXZ,
                    RadiusYalms = _radiusYalms,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = nowSec,
                    EndSec = t.ResolveAtSec,
                    IsMandatory = true
                });
                return;
            }

            var slots = default(SlotCandidateBuffer8);
            Span<bool> picked = stackalloc bool[MaxTowers];
            byte slotCount = 0;
            var earliestSec = float.MaxValue;
            var playerPos = world.Player.PosXZ;

            while (slotCount < 8 && slotCount < _count)
            {
                var bestIdx = -1;
                var bestScore = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    if (picked[i])
                        continue;
                    var dt = MathF.Max(0f, _towers[i].ResolveAtSec - nowSec);
                    var distSq = Vector2.DistanceSquared(playerPos, _towers[i].PosXZ);
                    var score = (dt * 100f) + distSq;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0)
                    break;
                picked[bestIdx] = true;
                ref readonly var chosen = ref _towers[bestIdx];
                if (chosen.ResolveAtSec < earliestSec)
                    earliestSec = chosen.ResolveAtSec;
                slots[slotCount] = new SlotCandidateSpec
                {
                    SlotIndex = slotCount,
                    AnchorXZ = chosen.PosXZ,
                    CoreRadiusYalms = _radiusYalms,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true
                };
                slotCount++;
            }

            if (slotCount == 0)
                return;

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = _resolveActionId1,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = slotCount,
                Slots = slots,
                ResolveAtSec = earliestSec,
                AllowedPartyMask = PartyBitMask.All8
            });
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_towers, index + 1, _towers, index, remaining);
            _towers[--_count] = default;
        }
    }

    private sealed class DAL1GauntletModule : EncounterModule
    {
        private const uint OidBlackburn = 0x32BFu;
        private const uint OidTerminusEst = 0x32C1u;
        private const uint OidAugur1 = 0x32C8u;
        private const uint OidTowerVisual1 = 0x1EB213u;
        private const uint OidTamedCrow = 0x32CAu;
        private const uint OidTamedAlkonost = 0x32CBu;
        private const uint OidVorticalOrb = 0x32CCu;

        private static readonly Vector2 ArenaCenter = new(222f, -689f);

        private int _phase;
        private bool _seenBlackburn;
        private bool _seenAugur;
        private bool _seenAlkonost;
        private bool _seenCrow;

        private ArenaChangeComponent? _arenaChange;
        private BallisticImpactComponent? _ballistic;
        private TerminusEstComponent? _terminusEst;
        private TerminusEstUnseenComponent? _terminusEstUnseen;
        private CeruleumExplosionComponent? _ceruleum;
        private OpenWorldTowersComponent? _pyroclysm;
        private TurbineComponent? _turbine;
        private StormcallComponent? _stormcall;
        private NorthSouthwindComponent? _northSouthwind;
        private PainStormFrigidPulsePainfulGustComponent? _painStorm;

        public DAL1GauntletModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 29.5f, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            _phase = 0;
            _seenBlackburn = false;
            _seenAugur = false;
            _seenAlkonost = false;
            _seenCrow = false;
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/TheDalriada/DAL1Gauntlet/DAL1Gauntlet.cs
            _arenaChange = ActivatePersistentComponent(new ArenaChangeComponent(this));
            _ballistic = ActivatePersistentComponent(new BallisticImpactComponent(this));
            _terminusEst = ActivatePersistentComponent(new TerminusEstComponent(this));
            _terminusEstUnseen = ActivatePersistentComponent(new TerminusEstUnseenComponent(this, _terminusEst));
            _ceruleum = ActivatePersistentComponent(new CeruleumExplosionComponent(this));
            _pyroclysm = ActivatePersistentComponent(new OpenWorldTowersComponent(
                this, OidTowerVisual1, resolveActionId1: 24349u, resolveActionId2: 24348u, radiusYalms: 4f, delaySec: 9.0f));
            _turbine = ActivatePersistentComponent(new TurbineComponent(this));
            _stormcall = ActivatePersistentComponent(new StormcallComponent(this));
            _northSouthwind = ActivatePersistentComponent(new NorthSouthwindComponent(this));
            _painStorm = ActivatePersistentComponent(new PainStormFrigidPulsePainfulGustComponent(this));

            ActivatePersistentComponent(new SimpleAoeComponent(this, 24337u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24345u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 24343u, 8f, isDonutStack: true, donutInnerRadiusYalms: 4f, suppressHeadmarkerId: 288u, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24357u, HazardShape.Rect, 40f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24352u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24361u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        public override void Update(in EncounterWorldView world)
        {
            var blackburnAlive = false;
            var augurAlive = false;
            var augurTargetable = false;
            var alkonostAlive = false;
            var alkonostTargetable = false;
            var crowAlive = false;

            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var a = ref actors[i];
                switch (a.DataId)
                {
                    case OidBlackburn:
                        _seenBlackburn = true;
                        if (a.IsAlive)
                            blackburnAlive = true;
                        break;
                    case OidAugur1:
                        _seenAugur = true;
                        if (a.IsAlive)
                            augurAlive = true;
                        if (a.IsTargetable && a.IsAlive)
                            augurTargetable = true;
                        break;
                    case OidTamedAlkonost:
                        _seenAlkonost = true;
                        if (a.IsAlive)
                            alkonostAlive = true;
                        if (a.IsTargetable && a.IsAlive)
                            alkonostTargetable = true;
                        break;
                    case OidTamedCrow:
                        _seenCrow = true;
                        if (a.IsAlive)
                            crowAlive = true;
                        break;
                }
            }

            if (world.HasPrimaryBoss)
            {
                switch (world.PrimaryBoss.DataId)
                {
                    case OidBlackburn:
                        _seenBlackburn = true;
                        if (world.PrimaryBoss.IsAlive)
                            blackburnAlive = true;
                        break;
                    case OidAugur1:
                        _seenAugur = true;
                        if (world.PrimaryBoss.IsAlive)
                            augurAlive = true;
                        if (world.PrimaryBoss.IsTargetable && world.PrimaryBoss.IsAlive)
                            augurTargetable = true;
                        break;
                    case OidTamedAlkonost:
                        _seenAlkonost = true;
                        if (world.PrimaryBoss.IsAlive)
                            alkonostAlive = true;
                        if (world.PrimaryBoss.IsTargetable && world.PrimaryBoss.IsAlive)
                            alkonostTargetable = true;
                        break;
                    case OidTamedCrow:
                        _seenCrow = true;
                        if (world.PrimaryBoss.IsAlive)
                            crowAlive = true;
                        break;
                }
            }

            if (_phase == 0 && ((_seenBlackburn && !blackburnAlive) || augurTargetable))
            {
                _phase = 1;
                _arenaChange?.Reset();
                _ballistic?.Reset();
                _terminusEst?.Reset();
                _terminusEstUnseen?.Reset();
                _ceruleum?.Reset();
            }
            if (_phase == 1 && ((_seenAugur && !augurAlive) || alkonostTargetable || crowAlive))
            {
                _phase = 2;
                _pyroclysm?.Reset();
                _turbine?.Reset();
            }

            base.Update(in world);
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            if (_phase < 2 || (!_seenAlkonost && !_seenCrow))
                return false;

            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var a = ref actors[i];
                if ((a.DataId == OidTamedAlkonost || a.DataId == OidTamedCrow) && a.IsAlive)
                    return false;
            }
            if (world.HasPrimaryBoss && (world.PrimaryBoss.DataId == OidTamedAlkonost || world.PrimaryBoss.DataId == OidTamedCrow) && world.PrimaryBoss.IsAlive)
                return false;
            return true;
        }

        private sealed class ArenaChangeComponent : EncounterComponent
        {
            private const uint AidSuppressiveMagitekRays = 24339u;
            private bool _active;
            private float _startSec;
            private float _endSec;

            public ArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSuppressiveMagitekRays || Module.CurrentBounds.HalfWidthOrRadius <= 23.01f)
                    return;
                _active = true;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.6f) + 1.5f;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x31 && mapEffect.State == 0x00020001u)
                {
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(ArenaCenter, 23f, 23f));
                    _active = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                // Cover the border between the 29.5f outer square and 23f inner square with 4 exact strips.
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(ArenaCenter.X, ArenaCenter.Y - 26.25f), 0f, 3.25f, 29.5f, _startSec, _endSec, backLengthYalms: 3.25f, id: AidSuppressiveMagitekRays, actionId: AidSuppressiveMagitekRays));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(ArenaCenter.X, ArenaCenter.Y + 26.25f), 0f, 3.25f, 29.5f, _startSec, _endSec, backLengthYalms: 3.25f, id: AidSuppressiveMagitekRays + 1u, actionId: AidSuppressiveMagitekRays));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(ArenaCenter.X - 26.25f, ArenaCenter.Y), 0f, 23f, 3.25f, _startSec, _endSec, backLengthYalms: 23f, id: AidSuppressiveMagitekRays + 2u, actionId: AidSuppressiveMagitekRays));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(ArenaCenter.X + 26.25f, ArenaCenter.Y), 0f, 23f, 3.25f, _startSec, _endSec, backLengthYalms: 23f, id: AidSuppressiveMagitekRays + 3u, actionId: AidSuppressiveMagitekRays));
            }
        }

        private sealed class CeruleumExplosionComponent : EncounterComponent
        {
            private const uint AidCeruleumExplosion = 24326u;
            private bool _active;
            private ulong _casterId;
            private uint _casterDataId;
            private float _endSec;

            public CeruleumExplosionComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
                _casterDataId = 0u;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCeruleumExplosion)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _casterDataId = caster.DataId;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCeruleumExplosion && caster.EntityId == _casterId)
                    _active = false;
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (_active && actor.EntityId == _casterId)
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
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    SourceEntityId = _casterId,
                    ActionOrStatusId = AidCeruleumExplosion,
                    TriggerAtSec = _endSec,
                    Severity = 5,
                    HintCode = "ceruleum_explosion_enrage"
                });
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = _casterId,
                    DataId = _casterDataId,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = 100,
                    ReasonCode = "ceruleum_explosion_enrage"
                });
            }
        }

        private sealed class BallisticImpactComponent : EncounterComponent
        {
            private const uint AidBallisticImpact = 24334u;
            private const uint IconBallisticImpact = 261u;
            private const int MaxEntries = 8;

            private struct ImpactEntry
            {
                public Vector2 PosXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly ImpactEntry[] _entries = new ImpactEntry[MaxEntries];
            private int _count;

            public BallisticImpactComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBallisticImpact);
                sink.RegisterOwnedHeadmarkerId(IconBallisticImpact);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconBallisticImpact || _count >= MaxEntries)
                    return;
                _entries[_count++] = new ImpactEntry
                {
                    PosXZ = actor.PosXZ,
                    StartSec = nowSec,
                    EndSec = nowSec + 12f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId == AidBallisticImpact)
                    RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 1.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 2 ? 2 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var e = ref _entries[i];
                    sink.SubmitHazard(HazardSpec.Rect(e.PosXZ, 0f, 12f, 12f, e.StartSec, e.EndSec, backLengthYalms: 12f, id: AidBallisticImpact + (uint)i, actionId: AidBallisticImpact));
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

        private sealed class TerminusEstComponent : EncounterComponent
        {
            private const uint AidTerminusEst = 24327u;
            public const int MaxCasters = 16;

            public struct CasterEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
                public bool IsLeastCommon;
            }

            public readonly CasterEntry[] Casters = new CasterEntry[MaxCasters];
            public int CasterCount;
            public float CommonAngleRad;
            public bool HasAngleSplit;

            public TerminusEstComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(Casters, 0, CasterCount);
                CasterCount = 0;
                CommonAngleRad = 0f;
                HasAngleSplit = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTerminusEst);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidTerminusEst || CasterCount >= MaxCasters)
                    return;
                Casters[CasterCount++] = new CasterEntry
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    StartSec = nowSec,
                    EndSec = nowSec + 10f
                };

                if (CasterCount == 10)
                {
                    var angleA = Casters[0].FacingRad;
                    var angleB = 0f;
                    var countA = 1;
                    var countB = 0;
                    for (var i = 1; i < CasterCount; i++)
                    {
                        var ang = Casters[i].FacingRad;
                        if (MathF.Abs(MechanicsMath.AngleDelta(angleA, ang)) < 0.05f)
                        {
                            countA++;
                        }
                        else if (countB == 0)
                        {
                            angleB = ang;
                            countB = 1;
                        }
                        else if (MathF.Abs(MechanicsMath.AngleDelta(angleB, ang)) < 0.05f)
                        {
                            countB++;
                        }
                    }

                    CommonAngleRad = countA > countB ? angleA : angleB;
                    var leastCommon = countA > countB ? angleB : angleA;
                    HasAngleSplit = countB > 0;
                    var act = nowSec + 10f;
                    for (var i = 0; i < CasterCount; i++)
                    {
                        Casters[i].EndSec = act;
                        Casters[i].IsLeastCommon = HasAngleSplit && MathF.Abs(MechanicsMath.AngleDelta(Casters[i].FacingRad, leastCommon)) < 0.05f;
                    }
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTerminusEst)
                    return;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                for (var i = 0; i < CasterCount; i++)
                {
                    if (Casters[i].EntityId == caster.EntityId)
                    {
                        Casters[i].PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        Casters[i].FacingRad = cast.RotationRad;
                        Casters[i].StartSec = nowSec;
                        Casters[i].EndSec = endSec;
                        return;
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTerminusEst)
                    return;
                for (var i = CasterCount - 1; i >= 0; i--)
                {
                    if (Casters[i].EntityId == caster.EntityId)
                    {
                        var remaining = CasterCount - i - 1;
                        if (remaining > 0)
                            Array.Copy(Casters, i + 1, Casters, i, remaining);
                        Casters[--CasterCount] = default;
                    }
                }
                if (CasterCount == 0)
                    HasAngleSplit = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = CasterCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > Casters[i].EndSec + 1.0f)
                    {
                        var remaining = CasterCount - i - 1;
                        if (remaining > 0)
                            Array.Copy(Casters, i + 1, Casters, i, remaining);
                        Casters[--CasterCount] = default;
                    }
                }
                if (CasterCount == 0)
                    HasAngleSplit = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!HasAngleSplit)
                    return;
                for (var i = 0; i < CasterCount; i++)
                {
                    ref readonly var c = ref Casters[i];
                    if (!c.IsLeastCommon)
                        continue;
                    sink.SubmitHazard(HazardSpec.Rect(c.PosXZ, c.FacingRad, 50f, 4f, c.StartSec, c.EndSec, ownerEntityId: c.EntityId, id: AidTerminusEst + (uint)i, actionId: AidTerminusEst));
                }
            }
        }

        private sealed class TerminusEstUnseenComponent : EncounterComponent
        {
            private const uint SidRightUnseen = 1707u;
            private const uint SidLeftUnseen = 1708u;
            private const uint SidBackUnseen = 1709u;
            private const float WeakpointHalfAngleRad = 48f * (MathF.PI / 180f);

            private readonly TerminusEstComponent _terminusEst;
            private uint _activeStatusId;
            private float _activateSec;
            private float _expireSec;

            public TerminusEstUnseenComponent(EncounterModule module, TerminusEstComponent terminusEst)
                : base(module)
            {
                _terminusEst = terminusEst;
            }

            public override void Reset()
            {
                _activeStatusId = 0u;
                _activateSec = 0f;
                _expireSec = 0f;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsLocalPlayer)
                    return;
                if (status.StatusId is SidRightUnseen or SidLeftUnseen or SidBackUnseen)
                {
                    _activeStatusId = status.StatusId;
                    _activateSec = nowSec;
                    var rem = status.RemainingSec > 0.2f ? status.RemainingSec : 6.5f;
                    _expireSec = nowSec + rem;
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && status.StatusId == _activeStatusId)
                    _activeStatusId = 0u;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_activeStatusId != 0u && world.NowSec > _expireSec + 0.2f)
                    _activeStatusId = 0u;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_activeStatusId == 0u || !_terminusEst.HasAngleSplit)
                    return;

                // Unseen weakpoint side relative to player facing:
                // Back = facing + PI (must not face PI away from ray source)
                // Left = facing + PI/2 (must not face -PI/2 from ray source)
                // Right = facing - PI/2 (must not face +PI/2 from ray source)
                var weakpointOffsetFromToCaster = _activeStatusId switch
                {
                    SidBackUnseen => MathF.PI,
                    SidLeftUnseen => -MathF.PI * 0.5f,
                    SidRightUnseen => MathF.PI * 0.5f,
                    _ => 0f
                };

                var playerPos = world.Player.PosXZ;
                var emitted = false;
                for (var i = 0; i < _terminusEst.CasterCount; i++)
                {
                    ref readonly var c = ref _terminusEst.Casters[i];
                    if (c.IsLeastCommon)
                        continue;
                    var dir = MechanicsMath.DirectionFromFacing(c.FacingRad);
                    if (!IsInRect(playerPos, c.PosXZ, dir, 50f, 0f, 5f))
                        continue;

                    var deltaToCaster = c.PosXZ - playerPos;
                    var toCasterAngle = deltaToCaster.LengthSquared() > 0.25f
                        ? MechanicsMath.FacingFromDirection(deltaToCaster)
                        : MechanicsMath.NormalizeSignedAngle(c.FacingRad + MathF.PI);
                    var forbiddenFacing = MechanicsMath.NormalizeSignedAngle(toCasterAngle + weakpointOffsetFromToCaster);
                    var endSec = c.EndSec > _activateSec ? c.EndSec : _expireSec;
                    sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                    {
                        CenterAngleRad = forbiddenFacing,
                        HalfAngleRad = WeakpointHalfAngleRad,
                        ActivateAtSec = _activateSec,
                        ExpireAtSec = endSec
                    });
                    emitted = true;
                }

                // Fallback before standing inside a common-angle line: orient against the common ray origin direction.
                if (!emitted)
                {
                    var toCasterAngle = MechanicsMath.NormalizeSignedAngle(_terminusEst.CommonAngleRad + MathF.PI);
                    var forbiddenFacing = MechanicsMath.NormalizeSignedAngle(toCasterAngle + weakpointOffsetFromToCaster);
                    sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                    {
                        CenterAngleRad = forbiddenFacing,
                        HalfAngleRad = WeakpointHalfAngleRad,
                        ActivateAtSec = _activateSec,
                        ExpireAtSec = _expireSec
                    });
                }
            }
        }

        private sealed class TurbineComponent : EncounterComponent
        {
            private const uint AidTurbine = 24341u;
            private bool _active;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public TurbineComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTurbine);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTurbine || _active)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTurbine)
                    _active = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTurbine)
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
                    DistanceYalms = 15f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private sealed class StormcallComponent : EncounterComponent
        {
            private const uint AidStormcall = 24359u;
            private const uint TetherStormcall = 4u;
            private const int MaxEntries = 4;

            private struct StormEntry
            {
                public ulong ActorId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly StormEntry[] _entries = new StormEntry[MaxEntries];
            private int _count;

            public StormcallComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidStormcall);
                sink.RegisterOwnedTetherId(TetherStormcall);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherStormcall || _count >= MaxEntries)
                    return;
                var delay = source.DataId == OidVorticalOrb ? 20.9f : 13.7f;
                var origin = source.PosXZ + (48f * MechanicsMath.DirectionFromFacing(source.FacingRad));
                _entries[_count++] = new StormEntry
                {
                    ActorId = source.EntityId,
                    OriginXZ = origin,
                    StartSec = nowSec,
                    EndSec = nowSec + delay
                };
                SortByEndSec();
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidStormcall)
                    return;
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ActorId == caster.EntityId)
                    {
                        _entries[i].OriginXZ = origin;
                        _entries[i].EndSec = endSec;
                        SortByEndSec();
                        return;
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId == AidStormcall)
                    RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 1.0f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                ref readonly var first = ref _entries[0];
                // Keep hazard emitted so solver validates knockback landing positions against Stormcall.
                sink.SubmitHazard(HazardSpec.Circle(first.OriginXZ, 35f, world.NowSec, first.EndSec, ownerEntityId: first.ActorId, id: AidStormcall, actionId: AidStormcall));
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

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class NorthSouthwindComponent : EncounterComponent
        {
            private const uint AidWindVisual = 24355u;
            private const uint AidNorthWind = 24814u;
            private const uint AidSouthWind = 24815u;

            private bool _active;
            private Vector2 _originXZ;
            private float _directionRad;
            private float _startSec;
            private float _endSec;

            public NorthSouthwindComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWindVisual);
                sink.RegisterOwnedActionId(AidNorthWind);
                sink.RegisterOwnedActionId(AidSouthWind);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWindVisual)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _directionRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f) + 0.1f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidNorthWind or AidSouthWind)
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
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DirectionRad = _directionRad,
                    DistanceYalms = 40f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private sealed class PainStormFrigidPulsePainfulGustComponent : EncounterComponent
        {
            private const uint AidFrigidPulse = 24362u;
            private const uint AidPainStorm = 24363u;
            private const uint AidPainfulGust = 24364u;
            private const uint AidFrigidPulseShadow = 24365u;
            private const uint AidPainStormShadow = 24366u;
            private const uint AidPainfulGustShadow = 24367u;
            private const float PainStormHalfAngleRad = 65f * (MathF.PI / 180f);
            private const int MaxEntries = 8;

            private struct AoeEntry
            {
                public ulong ActorId;
                public uint ActionId;
                public HazardShape Shape;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly AoeEntry[] _entries = new AoeEntry[MaxEntries];
            private int _count;

            public PainStormFrigidPulsePainfulGustComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFrigidPulse);
                sink.RegisterOwnedActionId(AidPainStorm);
                sink.RegisterOwnedActionId(AidPainfulGust);
                sink.RegisterOwnedActionId(AidFrigidPulseShadow);
                sink.RegisterOwnedActionId(AidPainStormShadow);
                sink.RegisterOwnedActionId(AidPainfulGustShadow);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                HazardShape shape;
                switch (cast.ActionId)
                {
                    case AidFrigidPulse:
                    case AidFrigidPulseShadow:
                        shape = HazardShape.Donut;
                        break;
                    case AidPainStorm:
                    case AidPainStormShadow:
                        shape = HazardShape.Cone;
                        break;
                    case AidPainfulGust:
                    case AidPainfulGustShadow:
                        shape = HazardShape.Circle;
                        break;
                    default:
                        return;
                }

                if (_count >= MaxEntries)
                    return;
                _entries[_count++] = new AoeEntry
                {
                    ActorId = caster.EntityId,
                    ActionId = cast.ActionId,
                    Shape = shape,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].ActorId == caster.EntityId)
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
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var spec = e.Shape switch
                    {
                        HazardShape.Donut => HazardSpec.Donut(e.OriginXZ, 8f, 25f, world.NowSec, e.EndSec, ownerEntityId: e.ActorId, id: e.ActionId, actionId: e.ActionId),
                        HazardShape.Cone => HazardSpec.Cone(e.OriginXZ, e.FacingRad, 35f, PainStormHalfAngleRad, world.NowSec, e.EndSec, ownerEntityId: e.ActorId, id: e.ActionId, actionId: e.ActionId),
                        _ => HazardSpec.Circle(e.OriginXZ, 20f, world.NowSec, e.EndSec, ownerEntityId: e.ActorId, id: e.ActionId, actionId: e.ActionId)
                    };
                    sink.SubmitHazard(in spec);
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
    }

    private sealed class DAL1SartauvoirModule : EncounterModule
    {
        private const uint OidTowerVisual1 = 0x1EB214u;

        public DAL1SartauvoirModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(631f, 157f), 19f, 19f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/TheDalriada/DAL1Sartauvoir/DAL1Sartauvoir.cs
            ActivatePersistentComponent(new OpenWorldTowersComponent(
                this, OidTowerVisual1, resolveActionId1: 24184u, resolveActionId2: 24183u, radiusYalms: 4f, delaySec: 8.7f));
            ActivatePersistentComponent(new TimeEruptionComponent(this));
            ActivatePersistentComponent(new StackWithCastComponent(this, 24206u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 24207u, 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24204u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24203u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24202u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24201u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24179u, HazardShape.Rect, 55f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24187u, HazardShape.Cross, 40f, 9f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24181u, HazardShape.Rect, 44f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24200u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 24208u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24189u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class TimeEruptionComponent : EncounterComponent
        {
            private const uint AidReverseTimeEruption1 = 24176u;
            private const uint AidReverseTimeEruption2 = 24177u;
            private const uint AidTimeEruption1 = 24174u;
            private const uint AidTimeEruption2 = 24175u;
            private const int MaxEntries = 8;

            private struct TileEntry
            {
                public ulong ActorId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly TileEntry[] _entries = new TileEntry[MaxEntries];
            private int _count;

            public TimeEruptionComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTimeEruption1);
                sink.RegisterOwnedActionId(AidTimeEruption2);
                sink.RegisterOwnedActionId(AidReverseTimeEruption1);
                sink.RegisterOwnedActionId(AidReverseTimeEruption2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidTimeEruption1 or AidTimeEruption2 or AidReverseTimeEruption1 or AidReverseTimeEruption2))
                    return;
                if (_count >= MaxEntries)
                    return;
                _entries[_count++] = new TileEntry
                {
                    ActorId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                };
                SortByEndSec();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidTimeEruption1 or AidTimeEruption2 or AidReverseTimeEruption1 or AidReverseTimeEruption2))
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].ActorId == caster.EntityId)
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
                // Mirror BMR SimpleAOEGroups(maxDangerColor: 2, maxCasts: 4).
                var max = _count > 4 ? 4 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var weight = i < 2 ? 2f : 0.5f;
                    sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, 20f, 10f, e.StartSec, e.EndSec, ownerEntityId: e.ActorId, id: e.ActionId + (uint)i, dangerWeight: weight, actionId: e.ActionId));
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

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }
    }

    private sealed class DAL2CuchulainnModule : EncounterModule
    {
        private static readonly Vector2[] NecromassVoidzonePositions =
        [
            new(637.27f, -174.667f),
            new(662.71f, -174.667f),
            new(662.71f, -200.133f),
            new(637.27f, -200.133f),
        ];

        private static ArenaBoundsSpec BuildArena()
        {
            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[2];
            cutouts[0] = ArenaCutout.Rect(new Vector2(650f, -162f), 20f, 1.25f);
            cutouts[1] = ArenaCutout.Rect(new Vector2(650f, -213f), 20f, 1.25f);
            return ArenaBoundsSpec.CustomMultiDiff(new Vector2(650f, -187.4f), 25.199f, 0f, cutouts);
        }

        public DAL2CuchulainnModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/TheDalriada/DAL2Cuchulainn/DAL2Cuchulainn.cs
            ActivatePersistentComponent(new FleshNecromassComponent(this));
            ActivatePersistentComponent(new FleshNecromassJumpsComponent(this));
            ActivatePersistentComponent(new BurgeoningDreadComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23687u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new AmbientPulsationComponent(this));
            // TemporaryMisdirection statuses (1422/2936/3694/3909) applied by GhastlyAura1 (24909u).
            ActivatePersistentComponent(new MisdirectionComponent(this, 1422u));
            ActivatePersistentComponent(new MisdirectionComponent(this, 2936u));
            ActivatePersistentComponent(new MisdirectionComponent(this, 3694u));
            ActivatePersistentComponent(new MisdirectionComponent(this, 3909u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 50f, 0.262f, actionId: 23692u, iconId: 40u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23691u, HazardShape.Cone, 50f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23695u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23696u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23688u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23689u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24909u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24910u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 23698u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class AmbientPulsationComponent : EncounterComponent
        {
            private const uint AidAmbientPulsation = 23694u;
            private const int MaxEntries = 12;

            private struct PulseEntry
            {
                public ulong ActorId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly PulseEntry[] _entries = new PulseEntry[MaxEntries];
            private int _count;

            public AmbientPulsationComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAmbientPulsation);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidAmbientPulsation || _count >= MaxEntries)
                    return;
                _entries[_count++] = new PulseEntry
                {
                    ActorId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f
                };
                SortByEndSec();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidAmbientPulsation)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].ActorId == caster.EntityId)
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
                // Mirror BMR maxCasts=6, MaxDangerColor=3.
                var max = _count > 6 ? 6 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var weight = i < 3 ? 2f : 0.7f;
                    sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, 12f, e.StartSec, e.EndSec, ownerEntityId: e.ActorId, id: AidAmbientPulsation + (uint)i, dangerWeight: weight, actionId: AidAmbientPulsation));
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

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class BurgeoningDreadComponent : EncounterComponent
        {
            private const uint SidForwardMarch = 2161u;
            private const uint SidAboutFace = 2162u;
            private const uint SidLeftFace = 2163u;
            private const uint SidRightFace = 2164u;
            private const float MarchDurationSec = 3f;
            private const float MarchDistanceYalms = 18f; // 3s * 6y/s

            private bool _active;
            private uint _activeStatusId;
            private float _dirOffsetRad;
            private float _startSec;
            private float _endSec;

            public BurgeoningDreadComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _activeStatusId = 0u;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsLocalPlayer)
                    return;
                float offset;
                switch (status.StatusId)
                {
                    case SidForwardMarch:
                        offset = 0f;
                        break;
                    case SidAboutFace:
                        offset = MathF.PI;
                        break;
                    case SidLeftFace:
                        offset = MathF.PI * 0.5f;
                        break;
                    case SidRightFace:
                        offset = -MathF.PI * 0.5f;
                        break;
                    default:
                        return;
                }

                _active = true;
                _activeStatusId = status.StatusId;
                _dirOffsetRad = offset;
                _startSec = nowSec;
                var rem = status.RemainingSec > 0.2f ? status.RemainingSec : MarchDurationSec;
                _endSec = nowSec + rem;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && _active && status.StatusId == _activeStatusId)
                {
                    _active = false;
                    _activeStatusId = 0u;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.2f)
                {
                    _active = false;
                    _activeStatusId = 0u;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var playerPos = world.Player.PosXZ;
                var optimalFacing = ForcedMarch.SolveOptimalFacingRad(in world, _dirOffsetRad, MarchDistanceYalms);
                var travelDirRad = MechanicsMath.NormalizeSignedAngle(optimalFacing + _dirOffsetRad);

                // Forbid any player facing that marches into one of the four FleshNecromass voidzones.
                for (var i = 0; i < NecromassVoidzonePositions.Length; i++)
                {
                    var d = NecromassVoidzonePositions[i] - playerPos;
                    var dist = d.Length();
                    if (dist <= 6f || dist >= 25f)
                        continue;
                    var travelAngle = MechanicsMath.FacingFromDirection(d);
                    var forbiddenFacing = MechanicsMath.NormalizeSignedAngle(travelAngle - _dirOffsetRad);
                    var halfAngle = MathF.Asin(Math.Clamp(6f / dist, 0f, 1f));
                    sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                    {
                        CenterAngleRad = forbiddenFacing,
                        HalfAngleRad = halfAngle,
                        ActivateAtSec = _startSec,
                        ExpireAtSec = _endSec
                    });
                }

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.ForcedMarch,
                    OriginXZ = playerPos,
                    DirectionRad = travelDirRad,
                    DistanceYalms = MarchDistanceYalms,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }
        }

        private sealed class FleshNecromassComponent : EncounterComponent
        {
            private const uint AidPutrifiedSoul1 = 23695u;
            private const uint AidFleshyNecromassVisual = 23682u;
            private const uint AidFleshyNecromassJump1 = 23683u;
            private const uint AidFleshyNecromassJump2 = 24953u;
            private const uint SidGelatinous = 2543u;
            private const float VoidzoneRadius = 5.676f;

            private bool _voidzoneActive;
            private bool _needPudding;
            private bool _isGelatinous;
            private float _puddingActSec;
            private int _numJumps;

            public FleshNecromassComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _voidzoneActive = false;
                _needPudding = false;
                _isGelatinous = false;
                _puddingActSec = 0f;
                _numJumps = 0;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && status.StatusId == SidGelatinous)
                    _isGelatinous = true;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && status.StatusId == SidGelatinous)
                    _isGelatinous = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_voidzoneActive && cast.ActionId == AidPutrifiedSoul1)
                {
                    _voidzoneActive = true;
                }
                else if (cast.ActionId == AidFleshyNecromassVisual)
                {
                    _needPudding = true;
                    _numJumps = 0;
                    _puddingActSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_needPudding && cast.ActionId is AidFleshyNecromassJump1 or AidFleshyNecromassJump2)
                {
                    if (++_numJumps >= 5)
                    {
                        _numJumps = 0;
                        _needPudding = false;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_voidzoneActive)
                    return;

                if (_needPudding && !_isGelatinous)
                {
                    var playerPos = world.Player.PosXZ;
                    var bestIdx = 0;
                    var bestDistSq = float.MaxValue;
                    for (var i = 0; i < NecromassVoidzonePositions.Length; i++)
                    {
                        var pos = NecromassVoidzonePositions[i];
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = 23682u + (uint)i,
                            Kind = RadarMarkerKind.CircleRing,
                            PosXZ = pos,
                            RadiusYalms = VoidzoneRadius,
                            Label = "PUDDING",
                            ExpiresAtSec = _puddingActSec
                        });
                        var dSq = Vector2.DistanceSquared(playerPos, pos);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIdx = i;
                        }
                    }

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = NecromassVoidzonePositions[bestIdx],
                        RadiusYalms = VoidzoneRadius - 0.5f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 8f,
                        StartSec = world.NowSec,
                        EndSec = _puddingActSec > world.NowSec ? _puddingActSec : world.NowSec + 4f,
                        IsMandatory = true
                    });
                    return;
                }

                for (var i = 0; i < NecromassVoidzonePositions.Length; i++)
                {
                    sink.SubmitHazard(HazardSpec.Circle(NecromassVoidzonePositions[i], VoidzoneRadius, world.NowSec, world.NowSec + 10f, id: AidPutrifiedSoul1 + (uint)i, actionId: AidPutrifiedSoul1));
                }
            }
        }

        private sealed class FleshNecromassJumpsComponent : EncounterComponent
        {
            private const uint AidJump1 = 23683u;
            private const uint AidJump2 = 24953u;
            private const uint AidHit1 = 23684u;

            private bool _active;
            private Vector2 _posXZ;
            private float _startSec;
            private float _endSec;

            public FleshNecromassJumpsComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHit1);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidJump1 or AidJump2)
                {
                    _active = true;
                    _posXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _startSec = nowSec;
                    _endSec = nowSec + 1.0f;
                }
                else if (cast.ActionId == AidHit1)
                {
                    _active = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitHazard(HazardSpec.Circle(_posXZ, 12f, _startSec, _endSec, id: AidHit1, actionId: AidHit1));
            }
        }
    }

    private sealed class DAL04thLegionColossusRubricatusModule : EncounterModule
    {
        public DAL04thLegionColossusRubricatusModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(650f, -546.1f), 18.81f, 18.51f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/TheDalriada/DAL04thLegionColossusRubricatus.cs
            ActivatePersistentComponent(new MagitekSlashComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24224u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class MagitekSlashComponent : EncounterComponent
        {
            private const uint AidCwFirst = 24225u;
            private const uint AidCcwFirst = 24226u;
            private const uint AidStep = 24227u;
            private const float ConeRange = 20f;
            private const float ConeHalfAngleRad = 30f * (MathF.PI / 180f);
            private const float StepAngleRad = 60f * (MathF.PI / 180f);
            private const float IntervalSec = 1.6f;

            private bool _active;
            private Vector2 _originXZ;
            private float _currentFacingRad;
            private float _incrementRad;
            private float _nextActivationSec;
            private int _remaining;

            public MagitekSlashComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _remaining = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCwFirst);
                sink.RegisterOwnedActionId(AidCcwFirst);
                sink.RegisterOwnedActionId(AidStep);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                float inc;
                if (cast.ActionId == AidCwFirst)
                    inc = -StepAngleRad;
                else if (cast.ActionId == AidCcwFirst)
                    inc = StepAngleRad;
                else
                    return;

                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _currentFacingRad = cast.RotationRad;
                _incrementRad = inc;
                _nextActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _remaining = 6;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active)
                    return;
                if (cast.ActionId is AidCwFirst or AidCcwFirst or AidStep)
                {
                    _remaining--;
                    if (_remaining <= 0)
                    {
                        _active = false;
                    }
                    else
                    {
                        _currentFacingRad = MechanicsMath.NormalizeSignedAngle(_currentFacingRad + _incrementRad);
                        _nextActivationSec = nowSec + IntervalSec;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _nextActivationSec + (IntervalSec * 2f))
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var angVel = _incrementRad / IntervalSec;
                sink.SubmitHazard(HazardSpec.Cone(
                    _originXZ,
                    _currentFacingRad,
                    ConeRange,
                    ConeHalfAngleRad,
                    world.NowSec,
                    _nextActivationSec,
                    id: AidStep, actionId: AidStep,
                    isRotating: true,
                    angularVelocityRadPerSec: angVel,
                    motionRefSec: world.NowSec));

                // Mirror BMR AddAIHints: stay close to the origin (within 5y).
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _originXZ,
                    RadiusYalms = 5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 3f,
                    StartSec = world.NowSec,
                    EndSec = _nextActivationSec,
                    IsMandatory = false
                });
            }
        }
    }

    private sealed class DAL3SaunionDawonModule : EncounterModule
    {
        private const uint OidSaunion = 0x31DDu;
        private const uint OidDawon = 0x31DEu;
        private const uint OidVermilionFlame = 0x31E0u;
        private const uint OidVerdantPlume = 0x31E1u;
        private const uint OidSpiralPattern1 = 0x1EB216u;
        private const uint OidSpiralPattern2 = 0x1EB217u;
        private const uint OidFrigidPulseJump = 0x1EB1E7u;
        private const uint OidFireBrandJump = 0x1EB1E8u;

        private static readonly Vector2 ArenaCenter = new(650f, -659f);

        private int _phase;
        private bool _seenSaunion;
        private bool _seenDawon;
        private bool _dawonAlive;
        private ulong _saunionEntityId;
        private ulong _dawonEntityId;
        private Vector2 _dawonPosXZ;
        private ulong _dawonTargetId;
        private Vector2 _saunionPosXZ;
        private ulong _saunionTargetId;

        private VerdantPlumeVermilionFlameComponent? _plumes;
        private ObeyComponent? _obey;
        private SpiralScourgeComponent? _spiral;
        private OneMindComponent? _oneMind;

        public DAL3SaunionDawonModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 26.5f, 26.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            _phase = 0;
            _seenSaunion = false;
            _seenDawon = false;
            _dawonAlive = false;
            _saunionEntityId = 0UL;
            _dawonEntityId = 0UL;
            _dawonTargetId = 0UL;
            _saunionTargetId = 0UL;
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/TheDalriada/DAL3SaunionDawon/DAL3SaunionDawon.cs
            ActivatePersistentComponent(new MobileHaloCrossrayComponent(this));
            _plumes = ActivatePersistentComponent(new VerdantPlumeVermilionFlameComponent(this));
            _obey = ActivatePersistentComponent(new ObeyComponent(this));
            _spiral = ActivatePersistentComponent(new SpiralScourgeComponent(this));
            _oneMind = ActivatePersistentComponent(new OneMindComponent(this));

            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 24005u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new KnockbackComponent(this, 24006u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24004u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 24003u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23991u, HazardShape.Cross, 60f, 8.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23989u, HazardShape.Donut, 60f, 9f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 24002u, 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24018u, HazardShape.Cone, 50f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24016u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24701u, HazardShape.Donut, 60f, 12f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24013u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 24020u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        public override void Update(in EncounterWorldView world)
        {
            var saunionAlive = false;
            var dawonAlive = false;
            var dawonTargetable = false;

            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var a = ref actors[i];
                if (a.DataId == OidSaunion)
                {
                    _seenSaunion = true;
                    _saunionEntityId = a.EntityId;
                    _saunionPosXZ = a.PosXZ;
                    _saunionTargetId = a.TargetId;
                    if (a.IsAlive)
                        saunionAlive = true;
                }
                else if (a.DataId == OidDawon)
                {
                    _seenDawon = true;
                    _dawonEntityId = a.EntityId;
                    _dawonPosXZ = a.PosXZ;
                    _dawonTargetId = a.TargetId;
                    if (a.IsAlive)
                        dawonAlive = true;
                    if (a.IsAlive && a.IsTargetable)
                        dawonTargetable = true;
                }
            }

            if (world.HasPrimaryBoss)
            {
                if (world.PrimaryBoss.DataId == OidSaunion)
                {
                    _seenSaunion = true;
                    _saunionEntityId = world.PrimaryBoss.EntityId;
                    _saunionPosXZ = world.PrimaryBoss.PosXZ;
                    _saunionTargetId = world.PrimaryBoss.TargetId;
                    if (world.PrimaryBoss.IsAlive)
                        saunionAlive = true;
                }
                else if (world.PrimaryBoss.DataId == OidDawon)
                {
                    _seenDawon = true;
                    _dawonEntityId = world.PrimaryBoss.EntityId;
                    _dawonPosXZ = world.PrimaryBoss.PosXZ;
                    _dawonTargetId = world.PrimaryBoss.TargetId;
                    if (world.PrimaryBoss.IsAlive)
                        dawonAlive = true;
                    if (world.PrimaryBoss.IsAlive && world.PrimaryBoss.IsTargetable)
                        dawonTargetable = true;
                }
            }

            _dawonAlive = dawonAlive;
            if (_phase == 0 && ((_seenSaunion && !saunionAlive) || dawonTargetable))
                _phase = 1;

            if (_phase == 1 && !dawonAlive && _seenDawon)
            {
                _obey?.ClearOnDawonDead();
                _plumes?.ClearIfExpired(world.NowSec);
            }

            base.Update(in world);
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            if (_phase < 1 || (!_seenSaunion && !_seenDawon))
                return false;

            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var a = ref actors[i];
                if ((a.DataId == OidSaunion || a.DataId == OidDawon) && a.IsAlive)
                    return false;
            }
            if (world.HasPrimaryBoss && (world.PrimaryBoss.DataId == OidSaunion || world.PrimaryBoss.DataId == OidDawon) && world.PrimaryBoss.IsAlive)
                return false;
            return true;
        }

        private sealed class MobileHaloCrossrayComponent : EncounterComponent
        {
            private const uint AidMobileHalo = 23990u;
            private const uint AidMobileCrossray = 23992u;
            private const uint AidMobileHaloVisual1 = 23993u;
            private const uint AidMobileHaloVisual2 = 23994u;
            private const uint AidMobileHaloVisual3 = 23995u;
            private const uint AidMobileHaloVisual4 = 23996u;
            private const uint AidMobileCrossrayVisual1 = 23997u;
            private const uint AidMobileCrossrayVisual2 = 23998u;
            private const uint AidMobileCrossrayVisual3 = 23999u;
            private const uint AidMobileCrossrayVisual4 = 24000u;

            private bool _active;
            private bool _isCross;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public MobileHaloCrossrayComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMobileHalo);
                sink.RegisterOwnedActionId(AidMobileCrossray);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                bool isCross;
                Vector2 offset;
                switch (cast.ActionId)
                {
                    case AidMobileHaloVisual1: isCross = false; offset = new Vector2(0f, 18f); break;
                    case AidMobileHaloVisual2: isCross = false; offset = new Vector2(-18f, 0f); break;
                    case AidMobileHaloVisual3: isCross = false; offset = new Vector2(18f, 0f); break;
                    case AidMobileHaloVisual4: isCross = false; offset = new Vector2(0f, -18f); break;
                    case AidMobileCrossrayVisual1: isCross = true; offset = new Vector2(0f, 18f); break;
                    case AidMobileCrossrayVisual2: isCross = true; offset = new Vector2(-18f, 0f); break;
                    case AidMobileCrossrayVisual3: isCross = true; offset = new Vector2(18f, 0f); break;
                    case AidMobileCrossrayVisual4: isCross = true; offset = new Vector2(0f, -18f); break;
                    default: return;
                }

                _active = true;
                _isCross = isCross;
                _originXZ = ArenaCenter + offset;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 2.1f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidMobileCrossray or AidMobileHalo)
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
                var spec = _isCross
                    ? HazardSpec.Cross(_originXZ, 0f, 60f, 8.5f, _startSec, _endSec, id: AidMobileCrossray, actionId: AidMobileCrossray)
                    : HazardSpec.Donut(_originXZ, 9f, 60f, _startSec, _endSec, id: AidMobileHalo, actionId: AidMobileHalo);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class ObeyComponent : EncounterComponent
        {
            private const uint AidFrigidPulseJump = 24011u;
            private const uint AidFireBrand = 24012u;
            private const int MaxEntries = 8;

            private struct JumpEntry
            {
                public bool IsCross;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly DAL3SaunionDawonModule _owner;
            private readonly JumpEntry[] _entries = new JumpEntry[MaxEntries];
            private int _count;

            public ObeyComponent(DAL3SaunionDawonModule owner) : base(owner)
            {
                _owner = owner;
            }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public void ClearOnDawonDead()
            {
                if (_count != 0)
                    Reset();
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFrigidPulseJump);
                sink.RegisterOwnedActionId(AidFireBrand);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId is not (OidFireBrandJump or OidFrigidPulseJump))
                    return;
                var state = ((uint)param1 << 16) | param2;
                if (state is not (0x00010002u or 0x00100020u or 0x00400080u))
                    return;
                if (_owner._seenDawon && !_owner._dawonAlive)
                    return;
                if (_count >= MaxEntries)
                    return;

                var isCross = actor.DataId == OidFireBrandJump;
                var pos = actor.PosXZ;
                var rot = 0f;
                if (isCross)
                {
                    var prevPos = _count == 0 ? _owner._dawonPosXZ : _entries[_count - 1].OriginXZ;
                    rot = MechanicsMath.FacingBetween(prevPos, pos);
                }

                var endSec = _count == 0 ? nowSec + 16.2f : _entries[0].EndSec + (6.4f * _count);
                _entries[_count++] = new JumpEntry
                {
                    IsCross = isCross,
                    OriginXZ = pos,
                    FacingRad = rot,
                    StartSec = nowSec,
                    EndSec = endSec
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is AidFireBrand or AidFrigidPulseJump)
                    RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count != 0 && _owner._seenDawon && !_owner._dawonAlive)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                ref readonly var e = ref _entries[0];
                var spec = e.IsCross
                    ? HazardSpec.Cross(e.OriginXZ, e.FacingRad, 50f, 7f, e.StartSec, e.EndSec, id: AidFireBrand, actionId: AidFireBrand)
                    : HazardSpec.Donut(e.OriginXZ, 12f, 60f, e.StartSec, e.EndSec, id: AidFrigidPulseJump, actionId: AidFrigidPulseJump);
                sink.SubmitHazard(in spec);
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class OneMindComponent : EncounterComponent
        {
            private const uint SidOneMind = 2553u;
            private readonly DAL3SaunionDawonModule _owner;
            private bool _active;

            public OneMindComponent(DAL3SaunionDawonModule owner) : base(owner)
            {
                _owner = owner;
            }

            public override void Reset() => _active = false;

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidOneMind)
                    _active = true;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidOneMind)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_owner._dawonAlive)
                    return;
                var oneMindActive = _active
                    || (_owner._saunionEntityId != 0UL && world.HasStatus(_owner._saunionEntityId, SidOneMind))
                    || (_owner._dawonEntityId != 0UL && world.HasStatus(_owner._dawonEntityId, SidOneMind));
                if (!oneMindActive)
                    return;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankSwap,
                    ActionOrStatusId = SidOneMind,
                    TriggerAtSec = world.NowSec,
                    Severity = 4,
                    HintCode = "one_mind_separate_bosses"
                });

                var playerId = world.Player.EntityId;
                var isPrimaryTarget = playerId != 0UL && playerId == _owner._saunionTargetId;
                var isDawonTarget = playerId != 0UL && playerId == _owner._dawonTargetId;
                if (isPrimaryTarget ^ isDawonTarget)
                {
                    var otherPos = isPrimaryTarget ? _owner._dawonPosXZ : _owner._saunionPosXZ;
                    var dist = Vector2.Distance(otherPos, world.Player.PosXZ);
                    sink.SubmitHazard(HazardSpec.Circle(otherPos, MathF.Min(dist + 2f, 45f), world.NowSec, world.NowSec + 5f, id: SidOneMind));
                }
            }
        }

        private sealed class VerdantPlumeVermilionFlameComponent : EncounterComponent
        {
            private const uint AidRawHeat = 24014u;
            private const uint AidExplosion = 24015u;
            private const int MaxEntries = 32;

            private struct PlumeEntry
            {
                public bool IsDonut;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly PlumeEntry[] _entries = new PlumeEntry[MaxEntries];
            private int _count;

            public VerdantPlumeVermilionFlameComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public void ClearIfExpired(float nowSec)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (nowSec > _entries[i].EndSec + 1.5f)
                        RemoveAt(i);
                }
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRawHeat);
                sink.RegisterOwnedActionId(AidExplosion);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                bool isDonut;
                if (actor.DataId == OidVerdantPlume)
                    isDonut = true;
                else if (actor.DataId == OidVermilionFlame)
                    isDonut = false;
                else
                    return;

                if (_count >= MaxEntries)
                    return;
                _entries[_count++] = new PlumeEntry
                {
                    IsDonut = isDonut,
                    OriginXZ = actor.PosXZ,
                    StartSec = nowSec,
                    EndSec = nowSec + 14.4f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidRawHeat or AidExplosion)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                ClearIfExpired(world.NowSec);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var spec = e.IsDonut
                        ? HazardSpec.Donut(e.OriginXZ, 3f, 12f, e.StartSec, e.EndSec, id: AidExplosion + (uint)i, actionId: AidExplosion)
                        : HazardSpec.Circle(e.OriginXZ, 10f, e.StartSec, e.EndSec, id: AidRawHeat + (uint)i, actionId: AidRawHeat);
                    sink.SubmitHazard(in spec);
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

        private sealed class SpiralScourgeComponent : EncounterComponent
        {
            private const uint AidSpiralScourgeVisual1 = 23986u;
            private const uint AidSpiralScourge = 23987u;
            private const float SpiralRadius = 14f;

            private static readonly Vector2[][] Patterns =
            [
                [
                    new(629.4802f, -679.0112f), new(629.4802f, -674.21985f), new(629.51086f, -669.0013f), new(629.51086f, -663.84375f),
                    new(629.51086f, -658.6251f), new(629.51086f, -653.7423f), new(629.5719f, -648.8899f), new(629.5719f, -644.40375f),
                    new(630.7926f, -640.9552f), new(633.9054f, -638.1781f), new(638.6052f, -637.20154f), new(642.2368f, -637.3236f),
                    new(646.72314f, -638.819f), new(649.34766f, -642.08435f), new(649.9275f, -646.23486f), new(650.04944f, -650.8736f),
                    new(650.04944f, -655.69543f), new(649.9884f, -660.48676f), new(649.9275f, -665.7053f), new(649.9579f, -670.5272f),
                    new(650.4158f, -675.13544f), new(652.6741f, -678.645f), new(656.672f, -680.4761f), new(661.21924f, -680.6592f),
                    new(665.64417f, -679.92676f), new(669.0012f, -676.9971f), new(670.40515f, -672.9381f), new(670.5271f, -668.1468f),
                    new(670.5271f, -663.29443f), new(670.4966f, -658.50305f), new(670.46606f, -653.49817f), new(670.46606f, -648.6763f),
                    new(670.46606f, -643.4882f), new(670.43555f, -639.27673f)
                ],
                [
                    new(676.478f, -659.5102f), new(676.3865f, -655.4818f), new(675.59314f, -650.81256f), new(673.76196f, -646.4485f),
                    new(671.0764f, -642.51166f), new(668.02466f, -638.97156f), new(664.05725f, -636.1029f), new(659.38806f, -633.78345f),
                    new(655.1155f, -632.6848f), new(651.1787f, -632.5017f), new(646.5095f, -632.74585f), new(641.71814f, -633.6309f),
                    new(637.6897f, -635.43146f), new(633.8445f, -638.3612f), new(630.6095f, -642.4506f), new(628.47327f, -646.38745f),
                    new(626.6726f, -651.2703f), new(626.00134f, -655.72595f), new(626.55054f, -660.39526f), new(628.62585f, -664.6677f),
                    new(631.18933f, -669.21497f), new(634.7295f, -672.11414f), new(638.7273f, -674.46405f), new(643.3356f, -675.8069f),
                    new(648.0963f, -675.65424f), new(652.6741f, -674.31146f), new(656.672f, -671.0155f), new(658.7776f, -666.83453f),
                    new(660.0288f, -662.501f), new(659.05225f, -658.19794f), new(656.09216f, -654.68835f), new(651.97217f, -653.04034f),
                    new(648.3711f, -654.9935f), new(649.71387f, -658.6557f)
                ],
                [
                    new(672.4802f, -679.3469f), new(667.81104f, -679.4385f), new(663.1417f, -679.4995f), new(658.5945f, -679.4995f),
                    new(653.3761f, -679.4995f), new(648.5846f, -679.4995f), new(644.00696f, -679.53f), new(639.2156f, -679.56055f),
                    new(634.3937f, -679.19434f), new(630.7926f, -677.2412f), new(628.7479f, -673.8842f), new(628.29016f, -669.0624f),
                    new(628.77844f, -664.54565f), new(630.9453f, -660.88354f), new(634.66846f, -659.1135f), new(639.88696f, -658.9609f),
                    new(644.8004f, -659.0219f), new(649.6223f, -659.0524f), new(654.38306f, -659.0524f), new(659.20496f, -659.0219f),
                    new(663.87415f, -658.99146f), new(667.99414f, -657.7706f), new(670.985f, -654.4442f), new(671.7173f, -649.6834f),
                    new(671.62573f, -645.9907f), new(669.7031f, -641.6876f), new(666.07153f, -639.0326f), new(662.4398f, -638.5443f),
                    new(658.1062f, -638.5748f), new(653.1929f, -638.5748f), new(648.3711f, -638.5443f), new(643.15247f, -638.5443f),
                    new(637.93384f, -638.5443f), new(632.71533f, -638.5138f), new(627.4967f, -638.5138f)
                ],
                [
                    new(650.4768f, -685.5116f), new(654.90186f, -685.05383f), new(659.57117f, -683.98566f), new(663.87415f, -682.1241f),
                    new(667.7195f, -679.22485f), new(670.95435f, -675.74585f), new(673.4568f, -671.99207f), new(675.44055f, -667.6585f),
                    new(676.3865f, -662.9282f), new(676.4171f, -659.5407f), new(676.2949f, -654.65784f), new(675.13525f, -649.95807f),
                    new(672.999f, -645.9297f), new(670.0083f, -642.1759f), new(665.94934f, -638.88f), new(661.76843f, -637.171f),
                    new(657.46545f, -635.46204f), new(652.7351f, -635.1568f), new(648.0963f, -635.82825f), new(643.3661f, -638.08655f),
                    new(639.4292f, -640.65f), new(636.0112f, -644.5258f), new(634.4243f, -649.0425f), new(633.08154f, -653.5287f),
                    new(633.7223f, -658.2894f), new(635.49243f, -662.65356f), new(638.7273f, -665.919f), new(643.45764f, -668.11633f),
                    new(647.4861f, -669.0624f), new(651.75854f, -667.5975f), new(654.9629f, -664.1489f), new(655.8784f, -660.21216f),
                    new(653.6201f, -657.0687f)
                ],
                [
                    new(650.4768f, -632.5017f), new(646.05164f, -632.6543f), new(641.41296f, -633.6004f), new(637.0488f, -635.523f),
                    new(633.14246f, -638.11707f), new(629.84656f, -641.38245f), new(626.94727f, -644.98364f), new(624.7501f, -649.6223f),
                    new(623.682f, -653.8644f), new(623.4989f, -657.80115f), new(623.5293f, -662.501f), new(624.6279f, -667.23126f),
                    new(626.6422f, -671.29016f), new(629.29736f, -675.0439f), new(632.89844f, -678.18726f), new(636.9878f, -680.4761f),
                    new(641.90125f, -682.1851f), new(646.72314f, -682.9786f), new(651.3618f, -682.4598f), new(655.6039f, -680.354f),
                    new(660.151f, -677.7295f), new(663.20276f, -673.9757f), new(665.46106f, -669.88635f), new(666.926f, -665.30865f),
                    new(666.6207f, -660.51733f), new(665.095f, -656.0006f), new(661.95154f, -652.7352f), new(657.3739f, -650.2022f),
                    new(653.4674f, -648.9815f), new(648.8594f, -650.23267f), new(645.5939f, -653.254f), new(644.0985f, -657.0077f),
                    new(645.6549f, -660.7615f), new(649.4696f, -659.205f)
                ],
                [
                    new(627.4967f, -638.5138f), new(632.2881f, -638.5138f), new(637.4761f, -638.5443f), new(642.6642f, -638.5443f),
                    new(647.8522f, -638.5443f), new(652.7656f, -638.5443f), new(657.2212f, -638.60535f), new(661.7075f, -638.5443f),
                    new(665.21704f, -638.6969f), new(669.03174f, -640.9552f), new(671.2595f, -644.8616f), new(671.7478f, -648.9509f),
                    new(671.229f, -653.2235f), new(668.72656f, -657.2213f), new(664.6067f, -658.89984f), new(660.334f, -659.0219f),
                    new(655.6039f, -659.08295f), new(650.8125f, -659.0524f), new(645.9906f, -659.0219f), new(640.8026f, -658.9609f),
                    new(635.9807f, -659.3271f), new(631.55554f, -660.54785f), new(628.931f, -663.4165f), new(628.3512f, -668.11633f),
                    new(628.5648f, -672.63293f), new(629.96875f, -676.44775f), new(633.50867f, -678.88916f), new(637.96436f, -679.4995f),
                    new(642.81665f, -679.4995f), new(647.60803f, -679.4995f), new(652.82666f, -679.469f), new(657.4043f, -679.4995f),
                    new(662.6229f, -679.4995f), new(666.926f, -679.53f)
                ],
                [
                    new(670.4966f, -638.0255f), new(670.4966f, -642.42004f), new(670.4966f, -646.57056f), new(670.5271f, -651.7586f),
                    new(670.4966f, -656.27527f), new(670.46606f, -661.4939f), new(670.43555f, -666.07153f), new(670.43555f, -670.89343f),
                    new(669.94727f, -675.2575f), new(667.50586f, -678.7976f), new(663.2943f, -680.354f), new(658.442f, -680.62866f),
                    new(654.4136f, -679.8657f), new(651.2396f, -676.7224f), new(649.9884f, -672.81604f), new(649.9275f, -667.5975f),
                    new(649.9579f, -662.9282f), new(650.01904f, -658.1064f), new(650.04944f, -652.9183f), new(649.9275f, -648.12695f),
                    new(649.83594f, -643.4577f), new(648.27954f, -640.0397f), new(645.01404f, -637.72034f), new(641.07715f, -637.23206f),
                    new(636.9573f, -637.3236f), new(632.59326f, -639.0631f), new(630.0907f, -642.3591f), new(629.4802f, -645.9907f),
                    new(629.4802f, -650.8736f), new(629.51086f, -655.72595f), new(629.51086f, -660.9446f), new(629.51086f, -666.1021f),
                    new(629.51086f, -671.3207f), new(629.4802f, -676.5088f)
                ],
                [
                    new(623.4989f, -657.5265f), new(623.62085f, -661.95166f), new(624.29236f, -666.6209f), new(626.00134f, -670.95447f),
                    new(628.4121f, -674.95233f), new(631.6776f, -678.4314f), new(635.645f, -681.84937f), new(639.9481f, -683.8941f),
                    new(644.0679f, -685.23694f), new(647.97437f, -685.45056f), new(652.6741f, -685.359f), new(657.4348f, -684.56555f),
                    new(661.95154f, -682.6734f), new(665.6748f, -679.71313f), new(669.06226f, -676.3257f), new(671.5648f, -672.14465f),
                    new(673.02966f, -667.1092f), new(673.88416f, -662.47046f), new(673.33484f, -657.8317f), new(671.5342f, -653.4066f),
                    new(668.94006f, -648.85944f), new(665.5221f, -645.9602f), new(661.5853f, -643.6713f), new(656.58044f, -642.2064f),
                    new(652.2468f, -642.3591f), new(647.60803f, -643.61035f), new(643.5187f, -646.8452f), new(641.1687f, -650.7515f),
                    new(640.0397f, -654.53577f), new(640.89404f, -659.205f), new(643.5492f, -663.1113f), new(647.7606f, -664.8204f),
                    new(651.5449f, -663.35547f), new(650.75134f, -659.3271f)
                ]
            ];

            private int _patternIdx = -1;
            private int _numCasts;
            private float _baseActSec;

            public SpiralScourgeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _patternIdx = -1;
                _numCasts = 0;
                _baseActSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSpiralScourge);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSpiralScourgeVisual1)
                    return;
                var startPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _numCasts = 0;
                for (var i = 0; i < Patterns.Length; i++)
                {
                    if (Vector2.DistanceSquared(Patterns[i][0], startPos) <= 1f)
                    {
                        _patternIdx = i;
                        _baseActSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 0.8f;
                        return;
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_patternIdx >= 0 && cast.ActionId == AidSpiralScourge)
                    _numCasts++;
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId is OidSpiralPattern1 or OidSpiralPattern2)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_patternIdx < 0)
                    return;
                var pattern = Patterns[_patternIdx];
                if (_numCasts >= pattern.Length)
                {
                    Reset();
                    return;
                }

                var endIdx = _numCasts + 6;
                if (endIdx > pattern.Length)
                    endIdx = pattern.Length;
                for (var j = _numCasts; j < endIdx; j++)
                {
                    var act = _baseActSec + (0.6f * j);
                    var weight = j == _numCasts ? 2f : 1f;
                    sink.SubmitHazard(HazardSpec.Circle(pattern[j], SpiralRadius, world.NowSec, act, id: AidSpiralScourge + (uint)j, dangerWeight: weight, actionId: AidSpiralScourge));
                }
            }
        }
    }

    private sealed class DAL4DiabloArmamentModule : EncounterModule
    {
        private const uint OidAether = 0x31B5u;
        private const uint OidDiabolicGate1 = 0x1EB1D8u;
        private const uint OidDiabolicGate2 = 0x1EB1D7u;
        private const uint OidDiabolicGate3 = 0x1EB1D6u;
        private const uint OidDiabolicGate4 = 0x1EB1D9u;

        private static readonly Vector2 ArenaCenter = new(-720f, -760f);

        public DAL4DiabloArmamentModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/TheDalriada/DAL4DiabloArmament/DAL4DiabloArmament.cs
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(new RuinousPseudoomenComponent(this));
            ActivatePersistentComponent(new AccelerationBombComponent(this));
            ActivatePersistentComponent(new AetheroplasmComponent(this));
            ActivatePersistentComponent(new ExaflareComponent(this, firstActionId: 23744u, restActionId: 23745u, radiusYalms: 10f, stepDistanceYalms: 10f, intervalSec: 1.1f, totalExplosions: 5));
            ActivatePersistentComponent(new ExplosionWaveComponent(this));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 23742u, lengthYalms: 70f, halfWidthYalms: 4f, durationSec: 6f, castActionId: 23741u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 70f, 4f, actionId: 23749u, iconId: 230u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 70f, 2f, actionId: 23740u, iconId: 23u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23728u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23715u, HazardShape.Donut, 70f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23737u, HazardShape.Cone, 70f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23738u, HazardShape.Cone, 70f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23739u, HazardShape.Cone, 70f, 0.175f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23730u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23746u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 23747u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23726u, HazardShape.Rect, 100f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23732u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23751u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25028u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23736u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ArenaChangeComponent : EncounterComponent
        {
            private const uint AidDiabolicGateVisual = 23711u;
            private bool _active;
            private float _startSec;
            private float _endSec;

            public ArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidDiabolicGateVisual)
                    return;
                _active = true;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 9.2f;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x33)
                    return;
                if (mapEffect.State == 0x00020001u)
                {
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenter, 17f));
                    _active = false;
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenter, 29.5f));
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitHazard(HazardSpec.Donut(ArenaCenter, 17f, 30f, _startSec, _endSec, id: AidDiabolicGateVisual, actionId: AidDiabolicGateVisual));
            }
        }

        private sealed class AccelerationBombComponent : EncounterComponent
        {
            private const uint SidAccelerationBomb = 2657u;
            private const float PreLockLeadSec = 2.5f;

            private bool _active;
            private float _expireSec;

            public AccelerationBombComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _expireSec = 0f;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsLocalPlayer || status.StatusId != SidAccelerationBomb)
                    return;
                _active = true;
                _expireSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && status.StatusId == SidAccelerationBomb)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _expireSec + 0.1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var startSec = _expireSec - PreLockLeadSec;
                if (world.NowSec < startSec)
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Acceleration,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = startSec,
                    EndSec = _expireSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }
        }

        private sealed class AetheroplasmComponent : EncounterComponent
        {
            private const uint AidAetheroplasm = 23733u;
            private const uint AidFusionBurst = 23734u;
            private const int MaxOrbs = 16;

            private struct OrbEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float FacingRad;
            }

            private readonly OrbEntry[] _orbs = new OrbEntry[MaxOrbs];
            private int _count;

            public AetheroplasmComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_orbs, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAetheroplasm);
                sink.RegisterOwnedActionId(AidFusionBurst);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidAether || _count >= MaxOrbs)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_orbs[i].EntityId == actor.EntityId)
                        return;
                }
                _orbs[_count++] = new OrbEntry
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad
                };
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidAether)
                    return;
                RemoveById(actor.EntityId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidAetheroplasm or AidFusionBurst)
                    RemoveById(caster.EntityId);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count == 0)
                    return;
                var actors = world.Actors;
                for (var i = 0; i < _count; i++)
                {
                    var id = _orbs[i].EntityId;
                    for (var j = 0; j < actors.Length; j++)
                    {
                        if (actors[j].EntityId == id)
                        {
                            _orbs[i].PosXZ = actors[j].PosXZ;
                            _orbs[i].FacingRad = actors[j].FacingRad;
                            break;
                        }
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var playerPos = world.Player.PosXZ;
                var bestIdx = 0;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var o = ref _orbs[i];
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = AidAetheroplasm ^ unchecked((uint)o.EntityId),
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = o.PosXZ,
                        RadiusYalms = 1.5f,
                        Label = "ORB"
                    });
                    var dSq = Vector2.DistanceSquared(playerPos, o.PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                ref readonly var target = ref _orbs[bestIdx];
                var soakPos = target.PosXZ + (0.5f * MechanicsMath.DirectionFromFacing(target.FacingRad));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = soakPos,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 5f,
                    IsMandatory = true
                });
                sink.SubmitSprintWindow(new SprintWindowSpec
                {
                    WindowId = AidAetheroplasm,
                    Priority = SprintPriority.ContingencySafety,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 4f,
                    MinDistanceYalms = MathF.Sqrt(bestDistSq),
                    ReasonCode = "aetheroplasm_soak"
                });
            }

            private void RemoveById(ulong entityId)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_orbs[i].EntityId == entityId)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_orbs, i + 1, _orbs, i, remaining);
                        _orbs[--_count] = default;
                        return;
                    }
                }
            }
        }

        private sealed class ExplosionWaveComponent : EncounterComponent
        {
            private const int MaxEntries = 18;

            private struct RectEntry
            {
                public ulong ActorId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly RectEntry[] _entries = new RectEntry[MaxEntries];
            private int _count;

            public ExplosionWaveComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(23718u);
                sink.RegisterOwnedActionId(23719u);
                sink.RegisterOwnedActionId(24721u);
                sink.RegisterOwnedActionId(23720u);
                sink.RegisterOwnedActionId(23721u);
                sink.RegisterOwnedActionId(24722u);
                sink.RegisterOwnedActionId(23722u);
                sink.RegisterOwnedActionId(23723u);
                sink.RegisterOwnedActionId(24723u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!IsExplosionAction(cast.ActionId) || _count >= MaxEntries)
                    return;
                _entries[_count++] = new RectEntry
                {
                    ActorId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f
                };
                SortByEndSec();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!IsExplosionAction(cast.ActionId))
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].ActorId == caster.EntityId)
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
                var deadline = _entries[0].EndSec + 1.0f;
                var rot0 = _entries[0].FacingRad;
                var limit = 0;
                while (limit < _count)
                {
                    ref readonly var e = ref _entries[limit];
                    if (e.EndSec >= deadline && MathF.Abs(MechanicsMath.AngleDelta(e.FacingRad, rot0)) < 0.05f)
                        break;
                    limit++;
                }

                for (var i = 0; i < limit; i++)
                {
                    ref readonly var e = ref _entries[i];
                    sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, 60f, 11f, e.StartSec, e.EndSec, ownerEntityId: e.ActorId, id: e.ActionId + (uint)i, actionId: e.ActionId));
                }
            }

            private static bool IsExplosionAction(uint actionId) =>
                actionId is 23718u or 23719u or 24721u or 23720u or 23721u or 24722u or 23722u or 23723u or 24723u;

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

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class RuinousPseudoomenComponent : EncounterComponent
        {
            private const uint AidVisual1 = 23712u;
            private const uint AidHit1 = 24995u;
            private const uint AidHit2 = 24908u;
            private const uint AidHit3 = 24911u;
            private const int MaxGates = 16;
            private const int MaxAoes = 6;

            private struct GateEntry
            {
                public ulong EntityId;
                public uint DataId;
                public Vector2 PosXZ;
                public float FacingRad;
            }

            private struct RayAoe
            {
                public Vector2 PosXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly GateEntry[] _gates = new GateEntry[MaxGates];
            private int _gateCount;
            private readonly RayAoe[] _aoes = new RayAoe[MaxAoes];
            private int _aoeCount;

            private bool _pendingResolve;
            private Vector2 _pendingPosXZ;
            private float _pendingRotRad;
            private float _pendingActSec;

            public RuinousPseudoomenComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_gates, 0, _gateCount);
                _gateCount = 0;
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
                _pendingResolve = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual1);
                sink.RegisterOwnedActionId(AidHit1);
                sink.RegisterOwnedActionId(AidHit2);
                sink.RegisterOwnedActionId(AidHit3);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (!IsDiabolicGate(actor.DataId) || _gateCount >= MaxGates)
                    return;
                for (var i = 0; i < _gateCount; i++)
                {
                    if (_gates[i].EntityId == actor.EntityId)
                        return;
                }
                _gates[_gateCount++] = new GateEntry
                {
                    EntityId = actor.EntityId,
                    DataId = actor.DataId,
                    PosXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad
                };
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (!IsDiabolicGate(actor.DataId))
                    return;
                for (var i = _gateCount - 1; i >= 0; i--)
                {
                    if (_gates[i].EntityId == actor.EntityId)
                    {
                        var remaining = _gateCount - i - 1;
                        if (remaining > 0)
                            Array.Copy(_gates, i + 1, _gates, i, remaining);
                        _gates[--_gateCount] = default;
                        return;
                    }
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVisual1)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var rot = cast.RotationRad;
                    var act = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 15f) + 1.5f;
                    AddAoe(pos, rot, act);
                    if (_gateCount >= 8)
                    {
                        if (!ResolveChain(pos, rot, act))
                        {
                            _pendingResolve = true;
                            _pendingPosXZ = pos;
                            _pendingRotRad = rot;
                            _pendingActSec = act;
                        }
                    }
                    else
                    {
                        _pendingResolve = true;
                        _pendingPosXZ = pos;
                        _pendingRotRad = rot;
                        _pendingActSec = act;
                    }
                }
                else if (cast.ActionId == AidHit3)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.5f;
                    AddAoe(pos, cast.RotationRad, act);
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_aoeCount != 0 && cast.ActionId is AidHit1 or AidHit2 or AidHit3)
                    RemoveAoeAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingResolve)
                {
                    RefreshGatesFromWorld(in world);
                    if (_gateCount >= 8 && ResolveChain(_pendingPosXZ, _pendingRotRad, _pendingActSec))
                    {
                        _pendingResolve = false;
                    }
                    else if (world.NowSec > _pendingActSec - 5f)
                    {
                        if (_gateCount >= 2)
                            ResolveChain(_pendingPosXZ, _pendingRotRad, _pendingActSec);
                        _pendingResolve = false;
                    }
                }

                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 1.0f)
                        RemoveAoeAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_aoeCount == 0)
                    return;
                var max = _aoeCount > 2 ? 2 : _aoeCount;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    if (_aoeCount > 1 && aoe.EndSec - 5f > world.NowSec)
                        continue;
                    var weight = i == 0 ? 2f : 1f;
                    sink.SubmitHazard(HazardSpec.Rect(aoe.PosXZ, aoe.FacingRad, 100f, 12f, world.NowSec, aoe.EndSec, id: AidHit1 + (uint)i, dangerWeight: weight, actionId: AidHit1));
                }
            }

            private void RefreshGatesFromWorld(in EncounterWorldView world)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (!IsDiabolicGate(a.DataId) || _gateCount >= MaxGates)
                        continue;
                    var exists = false;
                    for (var j = 0; j < _gateCount; j++)
                    {
                        if (_gates[j].EntityId == a.EntityId)
                        {
                            _gates[j].PosXZ = a.PosXZ;
                            _gates[j].FacingRad = a.FacingRad;
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                    {
                        _gates[_gateCount++] = new GateEntry
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            PosXZ = a.PosXZ,
                            FacingRad = a.FacingRad
                        };
                    }
                }
            }

            private bool ResolveChain(Vector2 pos1, float rot1, float act1)
            {
                var excludedIdx = -1;
                for (var i = 0; i < _gateCount; i++)
                {
                    if (MathF.Abs(MechanicsMath.AngleDelta(rot1, _gates[i].FacingRad)) < 0.05f)
                    {
                        excludedIdx = i;
                        break;
                    }
                }

                var dir1 = MechanicsMath.DirectionFromFacing(rot1);
                for (var i = 0; i < _gateCount; i++)
                {
                    if (i == excludedIdx)
                        continue;
                    ref readonly var g1 = ref _gates[i];
                    if (!IsInRect(g1.PosXZ, pos1, dir1, 100f, 0f, 3f))
                        continue;

                    var g2Idx = FindPairedGate(g1.DataId, g1.EntityId);
                    if (g2Idx < 0)
                        return false;
                    ref readonly var g2 = ref _gates[g2Idx];
                    var act2 = act1 + 4.0f;

                    var dir2 = MechanicsMath.DirectionFromFacing(g2.FacingRad);
                    for (var j = 0; j < _gateCount; j++)
                    {
                        if (j == excludedIdx)
                            continue;
                        ref readonly var g3 = ref _gates[j];
                        if (g3.DataId == g1.DataId || !IsInRect(g3.PosXZ, g2.PosXZ, dir2, 100f, 0f, 3f))
                            continue;
                        var g4Idx = FindPairedGate(g3.DataId, g3.EntityId);
                        if (g4Idx >= 0)
                        {
                            ref readonly var g4 = ref _gates[g4Idx];
                            AddAoe(g2.PosXZ, g2.FacingRad, act2);
                            AddAoe(g4.PosXZ, g4.FacingRad, act2 + 4.1f);
                            return true;
                        }
                        return false;
                    }
                    return false;
                }
                return false;
            }

            private int FindPairedGate(uint dataId, ulong excludeEntityId)
            {
                for (var i = 0; i < _gateCount; i++)
                {
                    if (_gates[i].DataId == dataId && _gates[i].EntityId != excludeEntityId)
                        return i;
                }
                return -1;
            }

            private void AddAoe(Vector2 posXZ, float facingRad, float endSec)
            {
                if (_aoeCount >= MaxAoes)
                    return;
                _aoes[_aoeCount++] = new RayAoe
                {
                    PosXZ = posXZ,
                    FacingRad = facingRad,
                    EndSec = endSec
                };
            }

            private void RemoveAoeAt(int index)
            {
                var remaining = _aoeCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_aoes, index + 1, _aoes, index, remaining);
                _aoes[--_aoeCount] = default;
            }

            private static bool IsDiabolicGate(uint dataId) =>
                dataId is OidDiabolicGate1 or OidDiabolicGate2 or OidDiabolicGate3 or OidDiabolicGate4;
        }
    }

    private static bool IsInRect(Vector2 pointXZ, Vector2 originXZ, Vector2 dirXZ, float length, float backLength, float halfWidth)
    {
        var rel = pointXZ - originXZ;
        var fwd = Vector2.Dot(rel, dirXZ);
        if (fwd < -backLength || fwd > length)
            return false;
        var side = MathF.Abs((rel.X * -dirXZ.Y) + (rel.Y * dirXZ.X));
        return side <= halfWidth;
    }
}
