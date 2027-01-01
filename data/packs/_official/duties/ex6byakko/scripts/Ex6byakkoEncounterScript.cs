using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex6byakko;

/// <summary>
/// Encounter script for The Jade Stoa (Extreme) ('ex6byakko', Territory 758 / CFC 291).
/// Covers verified intermission orbs (10223 -> 10224), intermission arena shrink/restore (EAnim 0x1EA1A1),
/// 3-wave Aratama Puddle bait (Icon 4 -> 9821), Hundredfold Havoc exaflare (10213/10214),
/// Highest Stakes tower soak (Icon 62 -> 10211), Ominous Wind bubbles (SID 1481),
/// Gale Force (Icon 101 -> 10216), White Herald (Icon 87 -> 10234), voidzones, and combat hints.
/// Strictly isolated from Normal (T746) and Unreal Byakko IDs.
/// </summary>
public sealed class Ex6byakkoEncounterScript : EcsEncounterModule
{
    public const string Key = "ex6byakko";
    public const uint MapTerritoryId = 758u;

    // Verified Ex6 Extreme OIDs (BMR CFC 291).
    private const uint OidBoss = 0x20F3u;              // Byakko (8435)
    private const uint OidHakutei = 0x20F4u;           // Hakutei tiger add (8436)
    private const uint OidAratamaForce = 8437u;        // Moving orb voidzone (0x20F5)
    private const uint OidAratamaPuddle = 2002601u;    // Ground puddle voidzone (0x1E8EA9)
    private const uint OidVacuumClaw = 2009431u;       // Growing claw voidzone (0x1EA957)
    private const uint OidArenaFeatures = 0x1EA1A1u;   // Intermission arena shrink/restore feature (2007457)

    // Verified Ex6 Extreme Action IDs (BMR CFC 291 + T758 live combat log cross-check).
    private const uint AidTeleportBoss = 10071u;
    private const uint AidTeleportAdd = 9822u;
    private const uint AidDanceOfTheIncomplete = 9681u;
    private const uint AidAddAppear = 9679u;
    private const uint AidAratamaPuddle = 9821u;
    private const uint AidStateOfShockSecond = 10070u;
    private const uint AidFireAndLightningBoss = 10201u;
    private const uint AidHeavenlyStrike = 10202u;
    private const uint AidSweepTheLegBoss = 10203u;
    private const uint AidStormPulse = 10204u;
    private const uint AidDistantClap = 10205u;
    private const uint AidFireAndLightningAdd = 10206u;
    private const uint AidSteelClaw = 10207u;
    private const uint AidStateOfShock = 10208u;
    private const uint AidClutch = 10209u;
    private const uint AidHighestStakes = 10210u;
    private const uint AidHighestStakesAoe = 10211u;
    private const uint AidAnswerOnHigh = 10212u;
    private const uint AidHundredfoldHavocFirst = 10213u;
    private const uint AidHundredfoldHavocRest = 10214u;
    private const uint AidBombogenesis = 10215u;
    private const uint AidGaleForce = 10216u;
    private const uint AidVacuumClaw = 10217u;
    private const uint AidVacuumBlade = 10218u;
    private const uint AidOminousWind = 10219u;
    private const uint AidOminousWindAoe = 10220u;
    private const uint AidUnrelentingAnguish = 10221u;
    private const uint AidIntermissionOrbVisual = 10222u;
    private const uint AidIntermissionOrbSpawn = 10223u;
    private const uint AidIntermissionOrbAratama = 10224u;
    private const uint AidImperialGuard = 10225u;
    private const uint AidIntermissionSweepVisual = 10227u;
    private const uint AidIntermissionSweepTheLeg = 10228u;
    private const uint AidUnrelentingAnguishAratama = 10230u;
    private const uint AidVoiceOfThunder = 10231u;
    private const uint AidVoiceOfThunderAratamaFail = 10232u;
    private const uint AidRoarOfThunder = 10233u;
    private const uint AidWhiteHerald = 10234u;
    private const uint AidFellSwoop = 10235u;
    private const uint AidStormPulseRepeat = 10564u;
    private const uint AidVoiceOfThunderAratama = 10659u;
    private const uint AidRoarOfThunderEnd2 = 10724u;
    private const uint AidRoarOfThunderEnd1 = 10725u;
    private const uint AidIntermissionEnd = 10794u;

    // Verified Ex6 Extreme Headmarker & Status IDs.
    private const uint IconAratamaPuddle = 4u;
    private const uint IconHighestStakes = 62u;
    private const uint IconWhiteHerald = 87u;
    private const uint IconBombogenesis = 101u;
    private const uint SidOminousWind = 1481u;

    // Intermission arena EAnim states on OID 0x1EA1A1.
    private const uint EAnimShrink = 0x00040008u;
    private const uint EAnimRestore = 0x00100020u;
    private const ushort IntermissionArenaModifierId = 1;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex6byakkoEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Extreme/Ex6Byakko/Ex6Byakko.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f));
        b.Oid(OidBoss, 10, isBoss: true);

        b.SimpleAoe(AidDistantClap, HazardShape.Donut, 25f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidFireAndLightningBoss, HazardShape.Rect, 54.3f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidFireAndLightningAdd, HazardShape.Rect, 54.75f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidIntermissionSweepTheLeg, HazardShape.Donut, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.1f);
        b.SimpleAoe(AidImperialGuard, HazardShape.Rect, 44.75f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidSweepTheLegBoss, HazardShape.Cone, 28.3f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStormPulse, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStormPulseRepeat, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRoarOfThunder, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFellSwoop, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidHeavenlyStrike, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: OidAratamaForce, dropActionId: 0u, moveHintLength: 2f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: AidHeavenlyStrike, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new AratamaPuddleBaitComponent(this));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: OidAratamaPuddle, dropActionId: 0u));
        ActivatePersistentComponent(new CleaveComponent(this, AidSteelClaw, HazardShape.Cone, 17.75f, 1.047f, activeOnlyDuringCast: false, enemyOids: [OidHakutei], originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconWhiteHerald, 15f, durationSec: 5.1f, clearActionId: AidWhiteHerald));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconBombogenesis, 6f, durationSec: 8.1f, clearActionId: AidGaleForce));
        ActivatePersistentComponent(new VoidzoneComponent(this, 12f, entityDataId: OidVacuumClaw, dropActionId: 0u));
        ActivatePersistentComponent(new IntermissionArenaComponent(this));
        ActivatePersistentComponent(new IntermissionOrbAratamaComponent(this));
        ActivatePersistentComponent(new ExaflareComponent(this, AidHundredfoldHavocFirst, AidHundredfoldHavocRest, radiusYalms: 5f, stepDistanceYalms: 5f, intervalSec: 1.1f, totalExplosions: 4));
        ActivatePersistentComponent(new HighestStakesComponent(this));
        ActivatePersistentComponent(new OminousWindComponent(this));
        ActivatePersistentComponent(new Ex6ByakkoOwnershipComponent(this));
    }

    /// <summary>
    /// Tracks intermission arena shrink (r=15f) and restore (r=19.5f) driven by EAnim on OID 0x1EA1A1.
    /// </summary>
    private sealed class IntermissionArenaComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset() => Module.ClearArenaModifier(IntermissionArenaModifierId);

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            if (actor.DataId != OidArenaFeatures)
                return;

            var state = ((uint)param1 << 16) | param2;
            if (state == EAnimShrink)
            {
                var bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 15f);
                Module.SetArenaModifier(IntermissionArenaModifierId, priority: 10, ArenaModifierOp.ReplaceOuter, in bounds);
            }
            else if (state == EAnimRestore)
            {
                Module.ClearArenaModifier(IntermissionArenaModifierId);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidIntermissionEnd)
                Module.ClearArenaModifier(IntermissionArenaModifierId);
        }
    }

    /// <summary>
    /// Tracks intermission Aratama orbs spawned via 10223u and resolved via 10224u (Circle r=2f, 5.1s telegraph).
    /// Zero-allocation fixed ring buffer with FIFO match preferring same CasterId then origin distance <= 1.5y.
    /// Emits delayed-snapshot active hazards within 3.6s (with BlinkBarrier) and future hazards beyond 3.6s.
    /// </summary>
    private sealed class IntermissionOrbAratamaComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxOrbs = 64;
        private const float OrbRadiusYalms = 2f;
        private const float OrbDelaySec = 5.1f;
        private const float SnapshotWindowSec = 0.35f;
        private const float ActiveLookaheadSec = 3.6f;
        private const float MatchDistSq = 2.25f;
        private const float ExpireGraceSec = 0.8f;

        private struct OrbEntry
        {
            public uint Id;
            public ulong CasterId;
            public Vector2 Origin;
            public float EndSec;
        }

        private readonly OrbEntry[] _orbs = new OrbEntry[MaxOrbs];
        private int _count;
        private uint _nextId = 1u;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _count = 0;
            _nextId = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidIntermissionOrbVisual);
            sink.RegisterOwnedActionId(AidIntermissionOrbSpawn);
            sink.RegisterOwnedActionId(AidIntermissionOrbAratama);
            sink.RegisterOwnedActionId(AidIntermissionSweepVisual);
            sink.RegisterOwnedActionId(AidIntermissionEnd);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidIntermissionOrbSpawn:
                {
                    var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    if (_count >= MaxOrbs)
                        RemoveAt(0);
                    _orbs[_count++] = new OrbEntry
                    {
                        Id = _nextId++,
                        CasterId = caster.EntityId,
                        Origin = origin,
                        EndSec = nowSec + OrbDelaySec
                    };
                    break;
                }
                case AidIntermissionOrbAratama:
                {
                    var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var matchIdx = -1;
                    for (var i = 0; i < _count; i++)
                    {
                        if (_orbs[i].CasterId == caster.EntityId
                            && Vector2.DistanceSquared(_orbs[i].Origin, origin) <= MatchDistSq)
                        {
                            matchIdx = i;
                            break;
                        }
                    }

                    if (matchIdx < 0)
                    {
                        for (var i = 0; i < _count; i++)
                        {
                            if (Vector2.DistanceSquared(_orbs[i].Origin, origin) <= MatchDistSq)
                            {
                                matchIdx = i;
                                break;
                            }
                        }
                    }

                    if (matchIdx >= 0)
                        RemoveAt(matchIdx);
                    break;
                }
                case AidIntermissionEnd:
                    _count = 0;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _orbs[i].EndSec + ExpireGraceSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var orb = ref _orbs[i];
                var startSec = MathF.Max(nowSec, orb.EndSec - SnapshotWindowSec);
                var spec = HazardSpec.Circle(
                    orb.Origin,
                    OrbRadiusYalms,
                    startSec,
                    orb.EndSec,
                    HazardCertainty.DeterministicStatic,
                    id: orb.Id,
                    actionId: AidIntermissionOrbAratama);
                if (orb.EndSec - nowSec <= ActiveLookaheadSec)
                    sink.SubmitHazard(spec with { BlinkBarrier = new BlinkBarrier(startSec, orb.EndSec) });
                else
                    sink.SubmitFutureHazard(spec);
            }
        }

        private void RemoveAt(int index)
        {
            for (var i = index; i < _count - 1; i++)
                _orbs[i] = _orbs[i + 1];
            _count--;
        }
    }

    /// <summary>
    /// Tracks 3-wave Aratama Puddle spread markers (Icon 4 -> 9821u), keeping markers active until all 3 drops complete.
    /// </summary>
    private sealed class AratamaPuddleBaitComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxEntries = 8;
        private const float PuddleRadiusYalms = 4f;
        private const float InitialDurationSec = 5.1f;
        private const float NextWaveDurationSec = 1.6f;
        private const float WaveDebounceSec = 0.5f;
        private const float ExpireGraceSec = 2.0f;

        private struct BaitEntry
        {
            public uint Id;
            public ulong TargetEntityId;
            public float EndSec;
        }

        private readonly BaitEntry[] _entries = new BaitEntry[MaxEntries];
        private int _count;
        private int _finishedWaves;
        private float _nextWaveAllowedSec;
        private uint _nextId = 1u;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _count = 0;
            _finishedWaves = 0;
            _nextWaveAllowedSec = 0f;
            _nextId = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconAratamaPuddle);
            sink.RegisterOwnedActionId(AidAratamaPuddle);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconAratamaPuddle)
                return;

            var targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetEntityId == targetId)
                {
                    _entries[i].EndSec = nowSec + InitialDurationSec;
                    _finishedWaves = 0;
                    _nextWaveAllowedSec = 0f;
                    return;
                }
            }

            if (_count >= MaxEntries)
                return;

            _entries[_count++] = new BaitEntry
            {
                Id = _nextId++,
                TargetEntityId = targetId,
                EndSec = nowSec + InitialDurationSec
            };
            _finishedWaves = 0;
            _nextWaveAllowedSec = 0f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidAratamaPuddle || _count == 0 || nowSec < _nextWaveAllowedSec)
                return;

            _finishedWaves++;
            if (_finishedWaves >= 3)
            {
                _count = 0;
                _finishedWaves = 0;
                _nextWaveAllowedSec = 0f;
            }
            else
            {
                _nextWaveAllowedSec = nowSec + WaveDebounceSec;
                for (var i = 0; i < _count; i++)
                    _entries[i].EndSec = nowSec + NextWaveDurationSec;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + ExpireGraceSec)
                {
                    for (var j = i; j < _count - 1; j++)
                        _entries[j] = _entries[j + 1];
                    _count--;
                }
            }
            if (_count == 0)
            {
                _finishedWaves = 0;
                _nextWaveAllowedSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var entry = ref _entries[i];
                if (!world.TryFindActorPosition(entry.TargetEntityId, out var pos))
                    continue;

                PartyBitMask? targetMask = null;
                if (world.TryFindPartySlot(entry.TargetEntityId, out var slot) && slot >= 0)
                    targetMask = PartyBitMask.All8 & ~PartyBitMask.FromSlot(slot);

                var startSec = MathF.Max(nowSec, entry.EndSec - 0.5f);
                sink.SubmitHazard(HazardSpec.Circle(
                    pos,
                    PuddleRadiusYalms,
                    startSec,
                    entry.EndSec,
                    HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: entry.TargetEntityId,
                    id: entry.Id,
                    targetPartyMask: targetMask,
                    actionId: AidAratamaPuddle));
            }
        }
    }

    /// <summary>
    /// Tracks Highest Stakes tower soak (Icon 62 -> 10211u, r=6f) with forbidden mask for previously soaked party slots.
    /// </summary>
    private sealed class HighestStakesComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float TowerRadiusYalms = 6f;
        private const float TowerDurationSec = 6.1f;

        private bool _active;
        private ulong _targetEntityId;
        private Vector2 _fallbackOrigin;
        private float _startSec;
        private float _endSec;
        private readonly ulong[] _forbiddenEntityIds = new ulong[8];
        private int _forbiddenCount;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _targetEntityId = 0UL;
            _fallbackOrigin = Vector2.Zero;
            _startSec = 0f;
            _endSec = 0f;
            _forbiddenCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconHighestStakes);
            sink.RegisterOwnedActionId(AidHighestStakes);
            sink.RegisterOwnedActionId(AidHighestStakesAoe);
            sink.RegisterOwnedActionId(AidStateOfShock);
            sink.RegisterOwnedActionId(AidStateOfShockSecond);
            sink.RegisterOwnedActionId(AidClutch);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidStateOfShock)
                _forbiddenCount = 0;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconHighestStakes)
                return;

            _active = true;
            _targetEntityId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _fallbackOrigin = actor.PosXZ;
            _startSec = nowSec;
            _endSec = nowSec + TowerDurationSec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidHighestStakesAoe)
                return;

            _active = false;
            if (cast.TargetEntityId != 0UL && _forbiddenCount < _forbiddenEntityIds.Length)
            {
                var exists = false;
                for (var i = 0; i < _forbiddenCount; i++)
                {
                    if (_forbiddenEntityIds[i] == cast.TargetEntityId)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists)
                    _forbiddenEntityIds[_forbiddenCount++] = cast.TargetEntityId;
            }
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

            var origin = _fallbackOrigin;
            if (_targetEntityId != 0UL && world.TryFindActorPosition(_targetEntityId, out var livePos))
                origin = livePos;

            PartyBitMask forbiddenMask = default;
            for (var i = 0; i < _forbiddenCount; i++)
            {
                if (world.TryFindPartySlot(_forbiddenEntityIds[i], out var slot) && slot >= 0)
                    forbiddenMask |= PartyBitMask.FromSlot(slot);
            }

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = origin,
                RadiusYalms = TowerRadiusYalms,
                TargetEntityId = 0UL,
                TargetPartyMask = PartyBitMask.All8 & ~forbiddenMask,
                Weight = 5f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = true
            });
        }
    }

    /// <summary>
    /// Tracks Ominous Wind bubbles (SID 1481u): players with the status must stay 6y apart from other affected players.
    /// </summary>
    private sealed class OminousWindComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float BubbleRadiusYalms = 6f;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidOminousWind);
            sink.RegisterOwnedActionId(AidOminousWindAoe);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var localSlot = world.PlayerSlot;
            if (localSlot < 0)
                return;

            var localHasWind = false;
            var statuses = world.Statuses;
            for (var i = 0; i < statuses.Length; i++)
            {
                if (statuses[i].StatusId == SidOminousWind && statuses[i].TargetEntityId == world.Player.EntityId)
                {
                    localHasWind = true;
                    break;
                }
            }

            if (!localHasWind)
                return;

            var nowSec = world.NowSec;
            var party = world.Party;
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var member = ref party[i];
                if (member.EntityId == world.Player.EntityId)
                    continue;

                var memberHasWind = false;
                for (var s = 0; s < statuses.Length; s++)
                {
                    if (statuses[s].StatusId == SidOminousWind && statuses[s].TargetEntityId == member.EntityId)
                    {
                        memberHasWind = true;
                        break;
                    }
                }

                if (!memberHasWind)
                    continue;

                sink.SubmitHazard(HazardSpec.Circle(
                    member.PosXZ,
                    BubbleRadiusYalms,
                    nowSec,
                    nowSec + 1.0f,
                    HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: member.EntityId,
                    id: (uint)(i + 1),
                    actionId: AidOminousWindAoe));
            }
        }
    }

    /// <summary>
    /// Explicitly owns verified Ex6 visual/non-avoidable instant cast shells to prevent duplicate AutoHazardSensor emissions.
    /// </summary>
    private sealed class Ex6ByakkoOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAddAppear);
            sink.RegisterOwnedActionId(AidDanceOfTheIncomplete);
            sink.RegisterOwnedActionId(AidTeleportAdd);
            sink.RegisterOwnedActionId(AidTeleportBoss);
            sink.RegisterOwnedActionId(AidAnswerOnHigh);
            sink.RegisterOwnedActionId(AidBombogenesis);
            sink.RegisterOwnedActionId(AidVacuumClaw);
            sink.RegisterOwnedActionId(AidVacuumBlade);
            sink.RegisterOwnedActionId(AidUnrelentingAnguish);
            sink.RegisterOwnedActionId(AidUnrelentingAnguishAratama);
            sink.RegisterOwnedActionId(AidVoiceOfThunder);
            sink.RegisterOwnedActionId(AidVoiceOfThunderAratamaFail);
            sink.RegisterOwnedActionId(AidVoiceOfThunderAratama);
            sink.RegisterOwnedActionId(AidRoarOfThunderEnd2);
            sink.RegisterOwnedActionId(AidRoarOfThunderEnd1);
        }
    }
}
