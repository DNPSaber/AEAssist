using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Cll1brionac4thlegionhelldiver;

public sealed partial class Cll1brionac4thlegionhelldiverEncounterScript
{
    // =========================================================================
    // Duel 1: Gabriel (Bozjan Southern Front, OID 0x2DB7)
    // Source: Shadowbringers/Foray/Duel/Duel1Gabriel/
    // =========================================================================

    private sealed class Duel1GabrielModule : EncounterModule
    {
        private const uint BossOid = 0x2DB7u;
        private static readonly Vector2 ArenaCenter = new(631f, 687f);
        private const float ArenaRadius = 15f;

        private bool _bossSeen;
        private bool _bossDead;

        public Duel1GabrielModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, ArenaRadius))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        public override void ResetRun()
        {
            _bossSeen = false;
            _bossDead = false;
            base.ResetRun();
        }

        public override void Update(in EncounterWorldView world)
        {
            DuelUpdateBossLifecycle(in world, BossOid, ref _bossSeen, ref _bossDead);
            base.Update(in world);
        }

        public override bool IsEncounterComplete(in EncounterWorldView world) => _bossSeen && _bossDead;

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Duel1GabrielPhaseTrackerComponent(this, ArenaCenter, ArenaRadius));
            ActivatePersistentComponent(new VoidzoneComponent(this, 1.3f, entityDataId: 11704u, dropActionId: 0u)); // MagitekMissile (0x2DB8)
            ActivatePersistentComponent(new Duel1MagitekCannonVoidzoneComponent(this));
            ActivatePersistentComponent(new Duel1MagitekCannonChaseComponent(this, ArenaCenter));
            ActivatePersistentComponent(new Duel1DynamicSensoryJammerComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20115u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // MissileLauncher
            ActivatePersistentComponent(new TowerComponent(this, 21480u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1)); // Burst
            ActivatePersistentComponent(new Duel1EnhancedMobilityComponent(this, ArenaCenter));
            ActivatePersistentComponent(new Duel1EnhancedMobilityWeakpointComponent(this));
            ActivatePersistentComponent(new Duel1InfraredHomingMissileBaitComponent(this, ArenaCenter));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21398u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // InfraredHomingMissile
        }
    }

    private sealed class Duel1GabrielPhaseTrackerComponent : EncounterComponent
    {
        private const uint AidIntegratedScanner = 20113u;
        private const uint AidAreaBombardment = 21482u;

        private readonly Vector2 _arenaCenter;
        private readonly float _arenaRadius;
        private bool _enrageActive;
        private float _enrageEndSec;
        private bool _scannerPending;
        private float _scannerEndSec;

        public Duel1GabrielPhaseTrackerComponent(EncounterModule module, Vector2 arenaCenter, float arenaRadius)
            : base(module)
        {
            _arenaCenter = arenaCenter;
            _arenaRadius = arenaRadius;
        }

        public override void OnActivated()
        {
            Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(_arenaCenter, _arenaRadius));
        }

        public override void Reset()
        {
            _enrageActive = false;
            _enrageEndSec = 0f;
            _scannerPending = false;
            _scannerEndSec = 0f;
            Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(_arenaCenter, _arenaRadius));
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidIntegratedScanner);
            sink.RegisterOwnedActionId(AidAreaBombardment);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidIntegratedScanner)
            {
                _scannerPending = true;
                _scannerEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            }
            else if (cast.ActionId == AidAreaBombardment)
            {
                _enrageActive = true;
                _enrageEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidIntegratedScanner)
                _scannerPending = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_scannerPending && world.NowSec > _scannerEndSec + 0.5f)
                _scannerPending = false;
            if (_enrageActive && world.NowSec > _enrageEndSec + 10f)
                _enrageActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_enrageActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidAreaBombardment,
                    TriggerAtSec = _enrageEndSec,
                    Severity = 5,
                    HintCode = "gabriel_area_bombardment_enrage"
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0xD10101u,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = _arenaCenter,
                    RadiusYalms = 1f,
                    Label = "ENRAGE_AREA_BOMBARDMENT",
                    ExpiresAtSec = _enrageEndSec + 2f
                });
            }
            else if (_scannerPending)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0xD10102u,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _arenaCenter,
                    RadiusYalms = 1f,
                    Label = "SCANNER_PREPARE_WEAKPOINT",
                    ExpiresAtSec = _scannerEndSec
                });
            }
        }
    }

    private sealed class Duel1MagitekCannonVoidzoneComponent : EncounterComponent
    {
        private const uint OidVoidzone = 0x1EB054u; // 2011220u
        private const byte DespawnEventState = 7;
        private const uint AidFirst = 20109u;
        private const uint AidRest = 20110u;
        private const float RadiusYalms = 3f;
        private const float CastHoldAfterSec = 0.9f;
        private const int MaxEntries = 32;

        private struct ZoneEntry
        {
            public ulong EntityId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public bool IsCastPreview;
        }

        private readonly ZoneEntry[] _zones = new ZoneEntry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public Duel1MagitekCannonVoidzoneComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_zones, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFirst);
            sink.RegisterOwnedActionId(AidRest);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidVoidzone)
                return;
            if (actor.EventState == DespawnEventState)
            {
                RemoveByEntity(actor.EntityId);
                return;
            }
            UpsertEntity(actor.EntityId, actor.PosXZ, nowSec);
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidVoidzone)
                RemoveByEntity(actor.EntityId);
        }

        public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
        {
            if (actor.DataId != OidVoidzone)
                return;
            if (state == DespawnEventState)
                RemoveByEntity(actor.EntityId);
            else
                UpsertEntity(actor.EntityId, actor.PosXZ, nowSec);
        }

        public override void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec)
        {
            if (actor.DataId != OidVoidzone)
                return;
            if (newState == DespawnEventState)
                RemoveByEntity(actor.EntityId);
            else
                UpsertEntity(actor.EntityId, actor.PosXZ, nowSec);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFirst && cast.ActionId != AidRest)
                return;
            if (_count >= MaxEntries)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endAt = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f) + CastHoldAfterSec;
            _zones[_count++] = new ZoneEntry
            {
                EntityId = 0UL,
                HazardId = cast.ActionId ^ (_nextSeq++ * 2654435761u),
                OriginXZ = pos,
                StartSec = nowSec,
                EndSec = endAt,
                IsCastPreview = true
            };
        }

        public override void Update(in EncounterWorldView world)
        {
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var a = ref actors[i];
                if (a.DataId != OidVoidzone || a.EntityId == 0UL)
                    continue;
                if (a.EventState == DespawnEventState)
                    RemoveByEntity(a.EntityId);
                else
                    UpsertEntity(a.EntityId, a.PosXZ, world.NowSec);
            }

            for (var i = _count - 1; i >= 0; i--)
            {
                ref var z = ref _zones[i];
                if (z.IsCastPreview && world.NowSec >= z.EndSec)
                {
                    RemoveAt(i);
                    continue;
                }
                if (!z.IsCastPreview && z.EntityId != 0UL)
                {
                    if (world.TryFindActor(z.EntityId, out var actor))
                    {
                        if (actor.EventState == DespawnEventState)
                            RemoveAt(i);
                        else
                            z.OriginXZ = actor.PosXZ;
                    }
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var z = ref _zones[i];
                sink.SubmitHazard(HazardSpec.Circle(
                    z.OriginXZ, RadiusYalms, z.StartSec, z.EndSec,
                    HazardCertainty.DeterministicStatic, z.EntityId, z.HazardId, dangerWeight: 2f, actionId: AidFirst));
            }
        }

        private void UpsertEntity(ulong entityId, Vector2 posXZ, float nowSec)
        {
            if (entityId == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (!_zones[i].IsCastPreview && _zones[i].EntityId == entityId)
                {
                    _zones[i].OriginXZ = posXZ;
                    return;
                }
            }
            if (_count >= MaxEntries)
                return;
            var id = OidVoidzone ^ unchecked((uint)entityId) ^ unchecked((uint)(entityId >> 32));
            _zones[_count++] = new ZoneEntry
            {
                EntityId = entityId,
                HazardId = id != 0u ? id : 1u,
                OriginXZ = posXZ,
                StartSec = nowSec,
                EndSec = nowSec + 3600f,
                IsCastPreview = false
            };
        }

        private void RemoveByEntity(ulong entityId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (!_zones[i].IsCastPreview && _zones[i].EntityId == entityId)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_zones, index + 1, _zones, index, remaining);
            _zones[--_count] = default;
        }
    }

    private sealed class Duel1MagitekCannonChaseComponent : EncounterComponent
    {
        private const uint IconMagitekCannon = 197u;
        private const uint AidFirst = 20109u;
        private const uint AidRest = 20110u;
        private const int TotalCasts = 5;
        private const float BaitAvoidCenterRadius = 13.5f;
        private const float MaxBaitWindowSec = 24f;

        private readonly Vector2 _arenaCenter;
        private bool _baitActive;
        private ulong _targetEntityId;
        private int _castsSeen;
        private float _startSec;
        private float _expireSec;

        public Duel1MagitekCannonChaseComponent(EncounterModule module, Vector2 arenaCenter)
            : base(module)
        {
            _arenaCenter = arenaCenter;
        }

        public override void Reset()
        {
            _baitActive = false;
            _targetEntityId = 0UL;
            _castsSeen = 0;
            _startSec = 0f;
            _expireSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconMagitekCannon);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconMagitekCannon)
                return;
            _baitActive = true;
            _targetEntityId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _castsSeen = 0;
            _startSec = nowSec;
            _expireSec = nowSec + MaxBaitWindowSec;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_baitActive)
                return;
            if (cast.ActionId != AidFirst && cast.ActionId != AidRest)
                return;
            _castsSeen++;
            if (_castsSeen >= TotalCasts)
            {
                _baitActive = false;
                _targetEntityId = 0UL;
                _castsSeen = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_baitActive && world.NowSec > _expireSec)
            {
                _baitActive = false;
                _targetEntityId = 0UL;
                _castsSeen = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_baitActive || world.Player.EntityId != _targetEntityId)
                return;
            sink.SubmitHazard(HazardSpec.Circle(
                _arenaCenter, BaitAvoidCenterRadius, _startSec, _expireSec,
                HazardCertainty.SelfOwnedDynamic, world.Player.EntityId, 0xD10201u, dangerWeight: 3f, actionId: AidFirst));
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = 0xD10202u,
                Kind = RadarMarkerKind.TextHint,
                PosXZ = _arenaCenter,
                RadiusYalms = 1f,
                Label = "BAIT_CANNON_EDGE",
                ExpiresAtSec = _expireSec
            });
        }
    }

    private sealed class Duel1DynamicSensoryJammerComponent : EncounterComponent
    {
        private const uint AidDynamicSensoryJammer = 21396u;
        private const uint SidExtremeCaution = 1269u;

        private bool _active;
        private float _startSec;
        private float _endSec;

        public Duel1DynamicSensoryJammerComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _active = false;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDynamicSensoryJammer);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer || status.StatusId != SidExtremeCaution)
                return;
            _active = true;
            _startSec = nowSec;
            _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsPlayer && status.StatusId == SidExtremeCaution)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (world.TryGetStatus(world.Player.EntityId, SidExtremeCaution, out var s))
            {
                if (!_active)
                    _startSec = world.NowSec;
                _active = true;
                _endSec = world.NowSec + MathF.Max(0.25f, s.RemainingSec);
            }
            else if (_active && world.NowSec > _endSec + 0.1f)
            {
                _active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Pyretic,
                OriginXZ = world.Player.PosXZ,
                StartSec = _startSec,
                EndSec = _endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }
    }

    private sealed class Duel1EnhancedMobilityComponent : EncounterComponent
    {
        private const uint AidEnhancedMobility = 20111u;
        private const uint AidBurst = 21480u;
        private const float KnockbackDistance = 12f;

        private readonly Vector2 _arenaCenter;
        private bool _kbActive;
        private Vector2 _kbOriginXZ;
        private float _kbStartSec;
        private float _kbEndSec;
        private bool _hasTower;
        private Vector2 _towerXZ;
        private float _towerEndSec;

        public Duel1EnhancedMobilityComponent(EncounterModule module, Vector2 arenaCenter)
            : base(module)
        {
            _arenaCenter = arenaCenter;
        }

        public override void Reset()
        {
            _kbActive = false;
            _hasTower = false;
            _kbOriginXZ = Vector2.Zero;
            _towerXZ = Vector2.Zero;
            _kbStartSec = 0f;
            _kbEndSec = 0f;
            _towerEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidEnhancedMobility);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidEnhancedMobility)
            {
                _kbActive = true;
                _kbOriginXZ = caster.PosXZ;
                _kbStartSec = nowSec;
                _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            }
            else if (cast.ActionId == AidBurst)
            {
                _hasTower = true;
                _towerXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _towerEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidEnhancedMobility)
                _kbActive = false;
            else if (cast.ActionId == AidBurst)
                _hasTower = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_kbActive && world.NowSec > _kbEndSec + 0.15f)
                _kbActive = false;
            if (_hasTower && world.NowSec > _towerEndSec + 0.15f)
                _hasTower = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_kbActive)
                return;

            var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _kbOriginXZ;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = origin,
                DistanceYalms = KnockbackDistance,
                StartSec = _kbStartSec,
                EndSec = _kbEndSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            if (!_hasTower)
                return;

            var rem = MathF.Max(0f, _kbEndSec - world.NowSec);
            if (world.HasKnockbackImmunity(world.Player.EntityId, rem))
                return;

            var dir = MechanicsMath.NormalizeOrDefault(
                origin - _arenaCenter,
                MechanicsMath.NormalizeOrDefault(origin - _towerXZ, new Vector2(0f, -1f)));
            var standXZ = _towerXZ + (dir * KnockbackDistance);

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = standXZ,
                RadiusYalms = 1.5f,
                Weight = 20f,
                StartSec = _kbStartSec,
                EndSec = _kbEndSec,
                IsMandatory = true,
                RequiresExactOccupancy = true,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = 0xD10301u,
                Kind = RadarMarkerKind.Waypoint,
                PosXZ = standXZ,
                RadiusYalms = 1.5f,
                Label = "KB_TO_TOWER",
                ExpiresAtSec = _kbEndSec
            });
        }
    }

    private sealed class Duel1EnhancedMobilityWeakpointComponent : EncounterComponent
    {
        private const uint AidEnhancedMobility = 20111u;
        private const uint SidRightUnseen = 1707u;
        private const uint SidLeftUnseen = 1708u;
        private const uint SidBackUnseen = 1709u;
        private const uint SidFullyAnalyzed = 2357u;
        private const float ForbiddenHalfAngleRad = 0.75f * MathF.PI; // Leaves exact 90-deg safe wedge.

        private bool _castActive;
        private Vector2 _sourceOriginXZ;
        private float _castStartSec;
        private float _castEndSec;
        private uint _unseenSid;
        private bool _fullyAnalyzed;

        public Duel1EnhancedMobilityWeakpointComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _castActive = false;
            _sourceOriginXZ = Vector2.Zero;
            _castStartSec = 0f;
            _castEndSec = 0f;
            _unseenSid = 0u;
            _fullyAnalyzed = false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEnhancedMobility)
                return;
            _castActive = true;
            _sourceOriginXZ = caster.PosXZ;
            _castStartSec = nowSec;
            _castEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidEnhancedMobility)
                _castActive = false;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer)
                return;
            if (status.StatusId is SidRightUnseen or SidLeftUnseen or SidBackUnseen)
                _unseenSid = status.StatusId;
            else if (status.StatusId == SidFullyAnalyzed)
                _fullyAnalyzed = true;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer)
                return;
            if (status.StatusId == _unseenSid)
                _unseenSid = 0u;
            else if (status.StatusId == SidFullyAnalyzed)
                _fullyAnalyzed = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_castActive && world.NowSec > _castEndSec + 0.15f)
                _castActive = false;

            var playerId = world.Player.EntityId;
            _fullyAnalyzed = world.HasStatus(playerId, SidFullyAnalyzed);
            if (world.HasStatus(playerId, SidBackUnseen))
                _unseenSid = SidBackUnseen;
            else if (world.HasStatus(playerId, SidLeftUnseen))
                _unseenSid = SidLeftUnseen;
            else if (world.HasStatus(playerId, SidRightUnseen))
                _unseenSid = SidRightUnseen;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_castActive)
                return;

            if (_fullyAnalyzed)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    SourceEntityId = world.HasPrimaryBoss ? world.PrimaryBoss.EntityId : 0UL,
                    TargetEntityId = world.Player.EntityId,
                    ActionOrStatusId = AidEnhancedMobility,
                    TriggerAtSec = _castEndSec,
                    Severity = 5,
                    HintCode = "enhanced_mobility_fully_analyzed_invuln"
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0xD10401u,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = world.Player.PosXZ,
                    RadiusYalms = 1f,
                    Label = "USE_INVULN_OR_MANAWALL",
                    ExpiresAtSec = _castEndSec
                });
                return;
            }

            if (_unseenSid == 0u)
                return;

            var sourceXZ = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _sourceOriginXZ;
            var dirToSource = MechanicsMath.FacingBetween(world.Player.PosXZ, sourceXZ);
            // FFXIV facing: forward=f, left=f+PI/2, right=f-PI/2, back=f+PI.
            // Forbidden arc center is opposite of the desired facing.
            float forbiddenCenter;
            string label;
            if (_unseenSid == SidBackUnseen)
            {
                forbiddenCenter = dirToSource;
                label = "WEAKPOINT_BACK";
            }
            else if (_unseenSid == SidLeftUnseen)
            {
                forbiddenCenter = MechanicsMath.NormalizeSignedAngle(dirToSource + (MathF.PI * 0.5f));
                label = "WEAKPOINT_LEFT";
            }
            else
            {
                forbiddenCenter = MechanicsMath.NormalizeSignedAngle(dirToSource - (MathF.PI * 0.5f));
                label = "WEAKPOINT_RIGHT";
            }

            sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
            {
                CenterAngleRad = forbiddenCenter,
                HalfAngleRad = ForbiddenHalfAngleRad,
                ActivateAtSec = _castStartSec,
                ExpireAtSec = _castEndSec,
                IsReturnStun = false
            });
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = 0xD10402u,
                Kind = RadarMarkerKind.TextHint,
                PosXZ = world.Player.PosXZ,
                RadiusYalms = 1f,
                Label = label,
                ExpiresAtSec = _castEndSec
            });
        }
    }

    private sealed class Duel1InfraredHomingMissileBaitComponent : EncounterComponent
    {
        private const uint SidPrey = 1253u;
        private const uint AidInfraredHomingMissile = 21398u;
        private const float BaitAvoidCenterRadius = 13.5f;

        private readonly Vector2 _arenaCenter;
        private bool _preyActive;
        private float _startSec;
        private float _endSec;

        public Duel1InfraredHomingMissileBaitComponent(EncounterModule module, Vector2 arenaCenter)
            : base(module)
        {
            _arenaCenter = arenaCenter;
        }

        public override void Reset()
        {
            _preyActive = false;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer || status.StatusId != SidPrey)
                return;
            _preyActive = true;
            _startSec = nowSec;
            _endSec = nowSec + MathF.Max(1f, status.RemainingSec);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsPlayer && status.StatusId == SidPrey)
                _preyActive = false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidInfraredHomingMissile)
                _preyActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_preyActive && world.NowSec > _endSec + 0.5f)
                _preyActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_preyActive)
                return;
            sink.SubmitHazard(HazardSpec.Circle(
                _arenaCenter, BaitAvoidCenterRadius, _startSec, _endSec,
                HazardCertainty.SelfOwnedDynamic, world.Player.EntityId, 0xD10501u, dangerWeight: 3f, actionId: AidInfraredHomingMissile));
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = 0xD10502u,
                Kind = RadarMarkerKind.TextHint,
                PosXZ = _arenaCenter,
                RadiusYalms = 1f,
                Label = "BAIT_MISSILE_OUTSIDE",
                ExpiresAtSec = _endSec
            });
        }
    }

    // =========================================================================
    // Duel 2: Lyon (Bozjan Southern Front, OID 0x2E8D)
    // Source: Shadowbringers/Foray/Duel/Duel2Lyon/
    // =========================================================================

    private sealed class Duel2LyonModule : EncounterModule
    {
        private const uint BossOid = 0x2E8Du;
        private static readonly Vector2 ArenaCenter = new(211f, 380f);
        private const float InitialArenaRadius = 24.5f;
        private const float ShrunkArenaRadius = 20f;

        private bool _bossSeen;
        private bool _bossDead;

        public Duel2LyonModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, InitialArenaRadius))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        public override void ResetRun()
        {
            _bossSeen = false;
            _bossDead = false;
            base.ResetRun();
        }

        public override void Update(in EncounterWorldView world)
        {
            DuelUpdateBossLifecycle(in world, BossOid, ref _bossSeen, ref _bossDead);
            base.Update(in world);
        }

        public override bool IsEncounterComplete(in EncounterWorldView world) => _bossSeen && _bossDead;

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Duel2ArenaChangeComponent(this, ArenaCenter, InitialArenaRadius, ShrunkArenaRadius));
            ActivatePersistentComponent(new Duel2HeartOfNatureComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20815u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // TasteOfBlood
            ActivatePersistentComponent(new Duel2CastHintComponent(this, ArenaCenter));
            ActivatePersistentComponent(new Duel2RavenousGaleComponent(this));
            ActivatePersistentComponent(new Duel2WindsPeakKbComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20811u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // WindsPeak1
            ActivatePersistentComponent(new Duel2SplittingRageComponent(this));
            ActivatePersistentComponent(new Gaze(this, 20810u, invertLookAt: false)); // TheKingsNotice
            ActivatePersistentComponent(new ExaflareComponent(this, 20795u, 20796u, 4f, 6f, 1.1f, totalExplosions: 7)); // NaturesBlood
            ActivatePersistentComponent(new Duel2SpitefulFlameCircleVoidzoneComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20809u, HazardShape.Rect, 80f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // SpitefulFlame2
            ActivatePersistentComponent(new Duel2DynasticFlameComponent(this, ArenaCenter));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20816u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Dispel, ActionId = 0u, StatusId = 206u, Severity = 3, HintCode = "dispel" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20804u, StatusId = 0u, Severity = 5, HintCode = "skyrending_strike_enrage" },
            ]));
        }
    }

    private sealed class Duel2ArenaChangeComponent : EncounterComponent
    {
        private const uint AidRagingWinds1 = 20800u;
        private const uint OidDeathwall = 0x1EB02Fu;
        private const float DonutInnerRadius = 20f;
        private const float DonutOuterRadius = 30f;

        private readonly Vector2 _arenaCenter;
        private readonly float _initialRadius;
        private readonly float _shrunkRadius;
        private bool _donutActive;
        private float _donutStartSec;
        private float _donutEndSec;
        private bool _shrunk;

        public Duel2ArenaChangeComponent(EncounterModule module, Vector2 arenaCenter, float initialRadius, float shrunkRadius)
            : base(module)
        {
            _arenaCenter = arenaCenter;
            _initialRadius = initialRadius;
            _shrunkRadius = shrunkRadius;
        }

        public override void Reset()
        {
            _donutActive = false;
            _donutStartSec = 0f;
            _donutEndSec = 0f;
            _shrunk = false;
            Module.ClearArenaModifier(11);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidRagingWinds1 || _shrunk)
                return;
            _donutActive = true;
            _donutStartSec = nowSec;
            _donutEndSec = nowSec + 1.2f;
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidDeathwall)
                ApplyShrink();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_shrunk)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    if (actors[i].DataId == OidDeathwall)
                    {
                        ApplyShrink();
                        break;
                    }
                }
            }

            if (_donutActive && world.NowSec > _donutEndSec + 0.5f)
                _donutActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_donutActive)
                return;
            sink.SubmitHazard(HazardSpec.Donut(
                _arenaCenter, DonutInnerRadius, DonutOuterRadius, _donutStartSec, _donutEndSec,
                HazardCertainty.DeterministicStatic, 0UL, 0xD20101u, dangerWeight: 4f, actionId: AidRagingWinds1));
        }

        private void ApplyShrink()
        {
            _shrunk = true;
            _donutActive = false;
            Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(_arenaCenter, _shrunkRadius));
        }
    }

    private sealed class Duel2CastHintComponent : EncounterComponent
    {
        private const uint AidTasteOfBlood = 20815u;
        private const uint AidSkyrendingStrike = 20804u;

        private readonly Vector2 _arenaCenter;
        private bool _tasteActive;
        private float _tasteEndSec;
        private bool _enrageActive;
        private float _enrageEndSec;

        public Duel2CastHintComponent(EncounterModule module, Vector2 arenaCenter)
            : base(module)
        {
            _arenaCenter = arenaCenter;
        }

        public override void Reset()
        {
            _tasteActive = false;
            _enrageActive = false;
            _tasteEndSec = 0f;
            _enrageEndSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTasteOfBlood)
            {
                _tasteActive = true;
                _tasteEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            }
            else if (cast.ActionId == AidSkyrendingStrike)
            {
                _enrageActive = true;
                _enrageEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 35f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTasteOfBlood)
                _tasteActive = false;
            else if (cast.ActionId == AidSkyrendingStrike)
                _enrageActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_tasteActive && world.NowSec > _tasteEndSec + 0.15f)
                _tasteActive = false;
            if (_enrageActive && world.NowSec > _enrageEndSec + 0.5f)
                _enrageActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_tasteActive)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0xD20201u,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _arenaCenter,
                    RadiusYalms = 1f,
                    Label = "GO_BEHIND_LYON",
                    ExpiresAtSec = _tasteEndSec
                });
            }
            if (_enrageActive)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0xD20202u,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = _arenaCenter,
                    RadiusYalms = 1f,
                    Label = "ENRAGE_SKYRENDING_STRIKE",
                    ExpiresAtSec = _enrageEndSec
                });
            }
        }
    }

    private sealed class Duel2HeartOfNatureComponent : EncounterComponent
    {
        private const uint AidPulse1 = 20797u;
        private const uint AidPulse2 = 20798u;
        private const uint AidPulse3 = 20799u;
        private const float StepIntervalSec = 2f;

        private int _step = -1;
        private Vector2 _centerXZ;
        private float _startSec;
        private float _nextHitSec;

        public Duel2HeartOfNatureComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _step = -1;
            _centerXZ = Vector2.Zero;
            _startSec = 0f;
            _nextHitSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPulse1);
            sink.RegisterOwnedActionId(AidPulse2);
            sink.RegisterOwnedActionId(AidPulse3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidPulse1)
                return;
            _step = 0;
            _centerXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _nextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            TryAdvance(cast.ActionId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, nowSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            TryAdvance(cast.ActionId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, nowSec);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_step >= 0 && world.NowSec > _nextHitSec + 5f)
                _step = -1;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_step < 0)
                return;

            var spec = _step switch
            {
                0 => HazardSpec.Circle(_centerXZ, 10f, _startSec, _nextHitSec, id: AidPulse1, actionId: AidPulse1),
                1 => HazardSpec.Donut(_centerXZ, 10f, 20f, _startSec, _nextHitSec, id: AidPulse2, actionId: AidPulse2),
                2 => HazardSpec.Donut(_centerXZ, 20f, 30f, _startSec, _nextHitSec, id: AidPulse3, actionId: AidPulse3),
                _ => default
            };
            if (_step <= 2)
                sink.SubmitHazard(in spec);
        }

        private void TryAdvance(uint actionId, Vector2 locXZ, float nowSec)
        {
            if (_step < 0)
                return;
            var expected = _step switch
            {
                0 => AidPulse1,
                1 => AidPulse2,
                2 => AidPulse3,
                _ => 0u
            };
            if (actionId != expected)
                return;

            _centerXZ = locXZ;
            _step++;
            if (_step > 2)
            {
                _step = -1;
            }
            else
            {
                _startSec = nowSec;
                _nextHitSec = nowSec + StepIntervalSec;
            }
        }
    }

    private sealed class Duel2RavenousGaleComponent : EncounterComponent
    {
        private const uint AidRavenousGale = 20802u;
        private const uint OidGaleVoidzone = 0x1E8910u;
        private const float RadiusYalms = 1.5f;
        private const float ZoneDurationSec = 4.6f;
        private const int MaxZones = 16;

        private struct GaleZone
        {
            public ulong EntityId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly GaleZone[] _zones = new GaleZone[MaxZones];
        private int _count;
        private uint _nextSeq = 1u;
        private bool _casting;
        private float _castEndSec;

        public Duel2RavenousGaleComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_zones, 0, _count);
            _count = 0;
            _nextSeq = 1u;
            _casting = false;
            _castEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRavenousGale);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidRavenousGale)
                return;
            _casting = true;
            _castEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRavenousGale)
                _casting = false;
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidGaleVoidzone || _count >= MaxZones)
                return;
            _zones[_count++] = new GaleZone
            {
                EntityId = actor.EntityId,
                HazardId = OidGaleVoidzone ^ (_nextSeq++ * 2654435761u),
                OriginXZ = actor.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + ZoneDurationSec
            };
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidGaleVoidzone || _count == 0)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (actor.EntityId != 0UL && _zones[i].EntityId == actor.EntityId)
                {
                    RemoveAt(i);
                    return;
                }
            }
            RemoveAt(0);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_casting && world.NowSec > _castEndSec + 0.5f)
                _casting = false;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _zones[i].EndSec + 2f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_casting)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    world.Player.PosXZ, RadiusYalms, world.NowSec, _castEndSec,
                    HazardCertainty.SelfOwnedDynamic, world.Player.EntityId, 0xD20301u, dangerWeight: 2f, actionId: AidRavenousGale));
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0xD20302u,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = world.Player.PosXZ,
                    RadiusYalms = 1f,
                    Label = "MOVE_AVOID_GALE_SPAWN",
                    ExpiresAtSec = _castEndSec
                });
            }

            for (var i = 0; i < _count; i++)
            {
                ref readonly var z = ref _zones[i];
                sink.SubmitHazard(HazardSpec.Circle(
                    z.OriginXZ, RadiusYalms, z.StartSec, z.EndSec,
                    HazardCertainty.DeterministicStatic, z.EntityId, z.HazardId, dangerWeight: 2f, actionId: AidRavenousGale));
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_zones, index + 1, _zones, index, remaining);
            _zones[--_count] = default;
        }
    }

    private sealed class Duel2WindsPeakKbComponent : EncounterComponent
    {
        private const uint AidWindsPeak1 = 20811u;
        private const uint AidWindsPeak2 = 20812u;
        private const float KnockbackDistance = 15f;
        private const float ActiveWindowSec = 4.4f;

        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _activationSec;
        private float _expireSec;

        public Duel2WindsPeakKbComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _active = false;
            _originXZ = Vector2.Zero;
            _startSec = 0f;
            _activationSec = 0f;
            _expireSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWindsPeak2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidWindsPeak1)
                return;
            _active = true;
            _originXZ = caster.PosXZ;
            _startSec = nowSec;
            _activationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
            _expireSec = nowSec + ActiveWindowSec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWindsPeak2)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec >= _expireSec)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _originXZ;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = origin,
                DistanceYalms = KnockbackDistance,
                StartSec = _startSec,
                EndSec = _activationSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private sealed class Duel2SplittingRageComponent : EncounterComponent
    {
        private const uint AidSplittingRage = 20814u;
        // Standard FFXIV Temporary Misdirection status IDs (generated stub passed ActionId 20814u by mistake).
        private const uint SidMisdirection1 = 1422u;
        private const uint SidMisdirection2 = 2936u;
        private const uint SidMisdirection3 = 3694u;
        private const uint SidMisdirection4 = 3909u;
        private const float AngularSpeedRadPerSec = 2.0f;

        private bool _active;
        private uint _activeSid;
        private float _startSec;
        private float _endSec;

        public Duel2SplittingRageComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _active = false;
            _activeSid = 0u;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSplittingRage);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer || !IsMisdirectionStatus(status.StatusId))
                return;
            _active = true;
            _activeSid = status.StatusId;
            _startSec = nowSec;
            _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsPlayer && _active && status.StatusId == _activeSid)
            {
                _active = false;
                _activeSid = 0u;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var pid = world.Player.EntityId;
            if (world.TryGetStatus(pid, SidMisdirection1, out var s)
                || world.TryGetStatus(pid, SidMisdirection2, out s)
                || world.TryGetStatus(pid, SidMisdirection3, out s)
                || world.TryGetStatus(pid, SidMisdirection4, out s))
            {
                if (!_active)
                    _startSec = world.NowSec;
                _active = true;
                _activeSid = s.StatusId;
                _endSec = world.NowSec + MathF.Max(0.25f, s.RemainingSec);
            }
            else if (_active && world.NowSec > _endSec + 0.1f)
            {
                _active = false;
                _activeSid = 0u;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Misdirection,
                OriginXZ = world.Player.PosXZ,
                DirectionRad = AngularSpeedRadPerSec,
                StartSec = _startSec,
                EndSec = _endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }

        private static bool IsMisdirectionStatus(uint sid) =>
            sid is SidMisdirection1 or SidMisdirection2 or SidMisdirection3 or SidMisdirection4;
    }

    private sealed class Duel2SpitefulFlameCircleVoidzoneComponent : EncounterComponent
    {
        private const uint OidVermillionFlame = 0x2E8Fu;
        private const uint AidSpitefulFlame1 = 20808u;
        private const float RadiusYalms = 10f;
        private const int ClearCastCount = 12;
        private const int MaxOrbs = 16;

        private struct OrbZone
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly OrbZone[] _orbs = new OrbZone[MaxOrbs];
        private int _count;
        private int _castCount;
        private uint _nextSeq = 1u;

        public Duel2SpitefulFlameCircleVoidzoneComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_orbs, 0, _count);
            _count = 0;
            _castCount = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSpitefulFlame1);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidVermillionFlame || _count >= MaxOrbs)
                return;
            _orbs[_count++] = new OrbZone
            {
                HazardId = OidVermillionFlame ^ (_nextSeq++ * 2654435761u),
                OriginXZ = actor.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + 30f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSpitefulFlame1)
                return;
            if (++_castCount >= ClearCastCount)
            {
                Array.Clear(_orbs, 0, _count);
                _count = 0;
                _castCount = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_count > 0 && world.NowSec > _orbs[_count - 1].EndSec + 5f)
            {
                Array.Clear(_orbs, 0, _count);
                _count = 0;
                _castCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var o = ref _orbs[i];
                sink.SubmitHazard(HazardSpec.Circle(
                    o.OriginXZ, RadiusYalms, o.StartSec, o.EndSec,
                    HazardCertainty.DeterministicStatic, 0UL, o.HazardId, dangerWeight: 2.5f, actionId: AidSpitefulFlame1));
            }
        }
    }

    private sealed class Duel2DynasticFlameComponent : EncounterComponent
    {
        private const uint TetherFireOrbs = 5u;
        private const uint OidVermillionFlame = 0x2E8Fu;
        private const int ClearOrbCount = 4;
        private const float BaitAvoidCenterRadius = 18f;
        private const float OtherTargetRadius = 10f;
        private const float MaxBaitDurationSec = 18f;

        private readonly Vector2 _arenaCenter;
        private bool _active;
        private ulong _targetEntityId;
        private int _orbCount;
        private float _startSec;
        private float _expireSec;

        public Duel2DynasticFlameComponent(EncounterModule module, Vector2 arenaCenter)
            : base(module)
        {
            _arenaCenter = arenaCenter;
        }

        public override void Reset()
        {
            _active = false;
            _targetEntityId = 0UL;
            _orbCount = 0;
            _startSec = 0f;
            _expireSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherFireOrbs);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherFireOrbs)
                return;
            _active = true;
            _targetEntityId = tether.TargetEntityId;
            _orbCount = 0;
            _startSec = nowSec;
            _expireSec = nowSec + MaxBaitDurationSec;
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherFireOrbs)
                return;
            if (_orbCount >= ClearOrbCount)
                ClearBait();
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (!_active || actor.DataId != OidVermillionFlame)
                return;
            if (++_orbCount >= ClearOrbCount)
                ClearBait();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _expireSec)
                ClearBait();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            if (_targetEntityId == world.Player.EntityId)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    _arenaCenter, BaitAvoidCenterRadius, _startSec, _expireSec,
                    HazardCertainty.SelfOwnedDynamic, world.Player.EntityId, 0xD20401u, dangerWeight: 3f));
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0xD20402u,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = _arenaCenter,
                    RadiusYalms = 1f,
                    Label = "BAIT_ORBS_EDGE_RUN",
                    ExpiresAtSec = _expireSec
                });
            }
            else if (world.TryFindActor(_targetEntityId, out var target) && !target.IsDead)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ, OtherTargetRadius, _startSec, _expireSec,
                    HazardCertainty.AllyOwnedDynamic, _targetEntityId, 0xD20403u, dangerWeight: 2f));
            }
        }

        private void ClearBait()
        {
            _active = false;
            _targetEntityId = 0UL;
            _orbCount = 0;
        }
    }

    // =========================================================================
    // Duel 3: Sartauvoir (Bozjan Southern Front, OID 0x2E6E)
    // Source: Shadowbringers/Foray/Duel/Duel3Sartauvoir/
    // =========================================================================

    private sealed class Duel3SartauvoirModule : EncounterModule
    {
        private const uint BossOid = 0x2E6Eu;
        private static readonly Vector2 ArenaCenter = new(-15f, 145f);
        private const float ArenaHalfExtent = 18f;

        private bool _bossSeen;
        private bool _bossDead;

        public Duel3SartauvoirModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, ArenaHalfExtent, ArenaHalfExtent))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        public override void ResetRun()
        {
            _bossSeen = false;
            _bossDead = false;
            base.ResetRun();
        }

        public override void Update(in EncounterWorldView world)
        {
            DuelUpdateBossLifecycle(in world, BossOid, ref _bossSeen, ref _bossDead);
            base.Update(in world);
        }

        public override bool IsEncounterComplete(in EncounterWorldView world) => _bossSeen && _bossDead;

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20644u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // Flashover
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20648u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // FlamingRain
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20642u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // TimeEruption1
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20636u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // TimeEruption2
            ActivatePersistentComponent(new Duel3BackdraftComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20656u, HazardShape.Rect, 44f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // ThermalGust
            ActivatePersistentComponent(new Duel3FlamediveComponent(this));
            ActivatePersistentComponent(new Duel3MeltdownComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 11887u, dropActionId: 0u)); // SearingWind (Peri 0x2E6F)
            ActivatePersistentComponent(new Duel3ThermalWaveComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20646u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false)); // PillarOfFlame
            ActivatePersistentComponent(new Duel3BioIvComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20639u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Duel3BioIvComponent : EncounterComponent
    {
        private const uint SidPoison = 18u;

        private bool _poisoned;
        private float _expireSec;

        public Duel3BioIvComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _poisoned = false;
            _expireSec = 0f;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsPlayer || status.StatusId != SidPoison)
                return;
            _poisoned = true;
            _expireSec = nowSec + MathF.Max(1f, status.RemainingSec);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsPlayer && status.StatusId == SidPoison)
                _poisoned = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (world.TryGetStatus(world.Player.EntityId, SidPoison, out var s))
            {
                _poisoned = true;
                _expireSec = world.NowSec + MathF.Max(0.5f, s.RemainingSec);
            }
            else if (_poisoned && world.NowSec > _expireSec + 0.1f)
            {
                _poisoned = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_poisoned)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Cleanse,
                TargetEntityId = world.Player.EntityId,
                ActionOrStatusId = SidPoison,
                TriggerAtSec = _expireSec,
                Severity = 5,
                HintCode = "bio_iv_cleanse_poison",
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = 0xD30101u,
                Kind = RadarMarkerKind.TextHint,
                PosXZ = world.Player.PosXZ,
                RadiusYalms = 1f,
                Label = "CLEANSE_POISON",
                ExpiresAtSec = _expireSec
            });
        }
    }

    private sealed class Duel3ThermalWaveComponent : EncounterComponent
    {
        private const uint AidThermalWaveVisual3 = 20652u;
        private const uint AidThermalWave = 20651u;
        private const float ConeRadius = 60f;
        private const float ConeHalfAngleRad = MathF.PI * 0.25f;
        private const int MaxCones = 8;

        private struct WaveCone
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly WaveCone[] _cones = new WaveCone[MaxCones];
        private int _count;
        private uint _nextSeq = 1u;

        public Duel3ThermalWaveComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_cones, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidThermalWaveVisual3);
            sink.RegisterOwnedActionId(AidThermalWave);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidThermalWaveVisual3 || _count >= MaxCones)
                return;
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endAt = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            _cones[_count++] = new WaveCone
            {
                HazardId = AidThermalWaveVisual3 ^ (_nextSeq++ * 2654435761u),
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = endAt
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidThermalWave && _count > 0)
                RemoveAt(0);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _cones[i].EndSec + 10f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _cones[i];
                sink.SubmitHazard(HazardSpec.Cone(
                    c.OriginXZ, c.FacingRad, ConeRadius, ConeHalfAngleRad,
                    c.StartSec, c.EndSec, HazardCertainty.DeterministicStatic, 0UL, c.HazardId, dangerWeight: 2f, actionId: AidThermalWave));
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_cones, index + 1, _cones, index, remaining);
            _cones[--_count] = default;
        }
    }

    private sealed class Duel3MeltdownComponent : EncounterComponent
    {
        private const uint AidMeltdown = 20654u;
        private const float CircleRadius = 5f;
        private const int ClearHitCount = 8;
        private const float MatchDistSq = 0.01f;
        private const float StaleTimeoutSec = 30f;
        private const int MaxZones = 8;

        private struct MeltdownZone
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float LastHitSec;
            public int HitCount;
        }

        private readonly MeltdownZone[] _zones = new MeltdownZone[MaxZones];
        private int _count;
        private uint _nextSeq = 1u;

        public Duel3MeltdownComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_zones, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMeltdown);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidMeltdown)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_zones[i].OriginXZ, pos) <= MatchDistSq)
                {
                    _zones[i].LastHitSec = nowSec;
                    if (++_zones[i].HitCount >= ClearHitCount)
                        RemoveAt(i);
                    return;
                }
            }

            if (_count < MaxZones)
            {
                _zones[_count++] = new MeltdownZone
                {
                    HazardId = AidMeltdown ^ (_nextSeq++ * 2654435761u),
                    OriginXZ = pos,
                    StartSec = nowSec,
                    LastHitSec = nowSec,
                    HitCount = 1
                };
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _zones[i].LastHitSec + StaleTimeoutSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var z = ref _zones[i];
                sink.SubmitHazard(HazardSpec.Circle(
                    z.OriginXZ, CircleRadius, z.StartSec, z.LastHitSec + StaleTimeoutSec,
                    HazardCertainty.DeterministicStatic, 0UL, z.HazardId, dangerWeight: 2.5f, actionId: AidMeltdown));
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_zones, index + 1, _zones, index, remaining);
            _zones[--_count] = default;
        }
    }

    private sealed class Duel3FlamediveComponent : EncounterComponent
    {
        private const uint OidHuma = 0x2E70u;
        private const uint AidFlamedive = 20638u;
        private const float RectLength = 55f;
        private const float RectHalfWidth = 3f;
        private const float InitialActivateDelaySec = 9.9f;
        private const float WaveGroupWindowSec = 1.0f;
        private const int MaxBirds = 16;

        private struct DiveEntry
        {
            public ulong EntityId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float ActivateAtSec;
        }

        private readonly DiveEntry[] _entries = new DiveEntry[MaxBirds];
        private int _count;
        private uint _nextSeq = 1u;

        public Duel3FlamediveComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFlamedive);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidHuma || _count >= MaxBirds)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].EntityId == actor.EntityId)
                    return;
            }
            _entries[_count++] = new DiveEntry
            {
                EntityId = actor.EntityId,
                HazardId = AidFlamedive ^ (_nextSeq++ * 2654435761u),
                OriginXZ = actor.PosXZ,
                FacingRad = actor.FacingRad,
                StartSec = nowSec,
                ActivateAtSec = nowSec + InitialActivateDelaySec
            };
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidHuma)
                RemoveByEntity(actor.EntityId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFlamedive)
                return;
            var endAt = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].EntityId == caster.EntityId)
                {
                    _entries[i].OriginXZ = caster.PosXZ;
                    _entries[i].FacingRad = cast.RotationRad;
                    _entries[i].StartSec = nowSec;
                    _entries[i].ActivateAtSec = endAt;
                    return;
                }
            }
            if (_count < MaxBirds)
            {
                _entries[_count++] = new DiveEntry
                {
                    EntityId = caster.EntityId,
                    HazardId = AidFlamedive ^ (_nextSeq++ * 2654435761u),
                    OriginXZ = caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = nowSec,
                    ActivateAtSec = endAt
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFlamedive)
                RemoveByEntity(caster.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].ActivateAtSec + 6f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var earliest = _entries[0].ActivateAtSec;
            for (var i = 1; i < _count; i++)
            {
                if (_entries[i].ActivateAtSec < earliest)
                    earliest = _entries[i].ActivateAtSec;
            }
            var deadline = earliest + WaveGroupWindowSec;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (e.ActivateAtSec >= deadline)
                    continue;
                sink.SubmitHazard(HazardSpec.Rect(
                    e.OriginXZ, e.FacingRad, RectLength, RectHalfWidth,
                    e.StartSec, e.ActivateAtSec, ownerEntityId: e.EntityId, id: e.HazardId, dangerWeight: 2.5f, actionId: AidFlamedive));
            }
        }

        private void RemoveByEntity(ulong entityId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].EntityId == entityId)
                    RemoveAt(i);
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

    private sealed class Duel3BackdraftComponent : EncounterComponent
    {
        private const uint AidBackdraft = 20635u;
        private const float KnockbackDistance = 16f;
        private const float InvSqrt2 = 0.70710678f;

        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public Duel3BackdraftComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _active = false;
            _originXZ = Vector2.Zero;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBackdraft);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBackdraft)
                return;
            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBackdraft)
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

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _originXZ,
                DistanceYalms = KnockbackDistance,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            var rem = MathF.Max(0f, _endSec - world.NowSec);
            if (world.HasKnockbackImmunity(world.Player.EntityId, rem))
                return;

            // Stand on the diagonal corner wedge inside 5y (prefer 4.0y to stay outside Peri's 3y SearingWind)
            // whose 16y radial knockback lands farthest inside the square arena.
            var arena = world.Arena.ToArenaBounds();
            var bestStand = _originXZ + new Vector2(InvSqrt2 * 4.0f, InvSqrt2 * 4.0f);
            var bestScore = float.NegativeInfinity;
            var playerPos = world.Player.PosXZ;

            for (var d = 0; d < 4; d++)
            {
                var sx = (d == 0 || d == 1) ? InvSqrt2 : -InvSqrt2;
                var sz = (d == 0 || d == 3) ? InvSqrt2 : -InvSqrt2;
                var dir = new Vector2(sx, sz);

                for (var rStep = 0; rStep < 2; rStep++)
                {
                    var standRadius = rStep == 0 ? 4.0f : 2.5f;
                    var stand = _originXZ + (dir * standRadius);
                    var landing = stand + (dir * KnockbackDistance);
                    var landingSdf = arena.SignedDistanceInside(landing, applyPlayerInset: true);
                    var distBias = -Vector2.Distance(playerPos, stand) * 0.02f;
                    var voidzoneBonus = rStep == 0 ? 0.5f : 0f;
                    var score = landingSdf + distBias + voidzoneBonus;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestStand = stand;
                    }
                }
            }

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = bestStand,
                RadiusYalms = 1.0f,
                Weight = 20f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = true,
                RequiresExactOccupancy = true,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = 0xD30201u,
                Kind = RadarMarkerKind.Waypoint,
                PosXZ = bestStand,
                RadiusYalms = 1.0f,
                Label = "KB_DIAGONAL_CORNER",
                ExpiresAtSec = _endSec
            });
        }
    }

    // =========================================================================
    // Shared Duel helper
    // =========================================================================

    private static void DuelUpdateBossLifecycle(in EncounterWorldView world, uint bossOid, ref bool seen, ref bool dead)
    {
        var foundAlive = false;
        var foundDead = false;
        var actors = world.Actors;
        for (var i = 0; i < actors.Length; i++)
        {
            ref readonly var a = ref actors[i];
            if (a.DataId != bossOid)
                continue;
            seen = true;
            if (a.IsDead)
                foundDead = true;
            else
                foundAlive = true;
        }
        if (seen && foundDead && !foundAlive)
            dead = true;
        else if (foundAlive)
            dead = false;
    }
}
