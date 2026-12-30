using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E07theidolofdarkness;

/// <summary>
/// Verified encounter script for Eden's Verse: Iconoclasm Normal ('e07theidolofdarkness', T904 / CFC 726).
/// Built from local Lumina geometry and 3 independent FFLogs v2 normal kill logs (diff=100).
/// Strictly isolated from E7S savage-only IDs (removed leaked 19602u).
/// </summary>
public sealed class E07theidolofdarknessEncounterScript : EcsEncounterModule
{
    public const string Key = "e07theidolofdarkness";
    public const uint MapTerritoryId = 904u;

    // Verified E7N OIDs (3/3 FFLogs pulls: 8a6xRWqL1wVbZFd7#1, FjYrB84NaLKXqH7Z#27, K49LxvnXFcJjD6WR#6).
    public const uint OidBoss = 0x2D2Du;      // 11565 The Idol of Darkness
    public const uint OidLightBird = 0x2D2Eu; // 11566 Unforgiven Idolatry (light beam caster)
    public const uint OidDarkBird = 0x2E0Au;  // 11786 Unforgiven Idolatry (dark beam caster)
    public const uint OidAddLeft = 0x2D30u;   // 11568 Idolatry (add phase)
    public const uint OidAddRight = 0x2D31u;  // 11569 Idolatry (add phase)

    // Verified E7N bird/portal line beam actions (all OmenId=0; ER=50/55 or 25, XAxis=10 -> halfWidth=5f).
    public const uint AidSilverTorrentFast = 19490u;      // Light beam (2.0s, 50x10)
    public const uint AidDarkTorrentFast = 19491u;        // Dark beam (2.0s, 50x10)
    public const uint AidSilverTorrentLong = 19516u;      // Light beam (7.0s, 50x10)
    public const uint AidDarkTorrentLong = 19517u;        // Dark beam (7.0s, 50x10)
    public const uint AidSilverTorrentPortal = 19518u;    // Light portal beam (7.0s, 50x10)
    public const uint AidSilverTorrentInstant = 19520u;   // Light portal exit resolve (instant, 55x10)
    public const uint AidDarkTorrentPortal = 19521u;      // Dark portal beam (7.0s, 50x10)
    public const uint AidDarkTorrentInstant = 19523u;     // Dark portal exit resolve (instant, 55x10)
    public const uint AidSilverTorrentHalf = 20067u;      // Light beam to center portal (7.0s, 25x10)

    // Verified E7N core combat actions.
    public const uint AidUnshadowedStakeResolve = 19507u; // Instant TB line (100x6, cast by dynamic helper)
    public const uint AidUnshadowedStakeCast = 19537u;    // Boss TB cast shell (5.0s, paired with tether 37)
    public const uint AidExplosion = 19531u;              // Add phase mitigation check (8.0s)
    public const uint AidAttackManeuverDonut = 19532u;    // Add donut (11.0s, outer=20, inner=8, Omen 220)
    public const uint AidEmptyWave = 19538u;              // Raidwide (4.0s, ER=100)
    public const uint AidEmptyFloodBossShell = 19539u;    // Raidwide cast shell (7.0s, paired with 20052)
    public const uint AidWhiteLightHammer = 19540u;       // Stack circle (5.0s, ER=6, HM 62)
    public const uint AidWhiteLightArrowShell = 20092u;   // Boss cast shell before 20093 (3.0s)
    public const uint AidWhiteLightArrow = 20093u;        // Spread circle (8.0s, ER=6, HM 101)
    public const uint AidEmptyFloodResolve = 20052u;      // Raidwide resolve (7.0s, ER=100)
    public const uint AidEmptyFloodShellAlt = 20054u;     // Paired raidwide cast shell (7.0s)

    // Verified Headmarker, Tether, and Status IDs (3/3 FFLogs pulls).
    public const uint IconStack = 62u;                    // 0x003E -> 19540
    public const uint IconSpread = 101u;                  // 0x0065 -> 20093
    public const uint TetherUnshadowedStake = 37u;        // 0x0025 -> 19537/19507 tankbuster line
    public const uint TetherPortalLink = 113u;            // 0x0071 -> portal NPC to Boss link

    public const uint StatusAstralLight = 2238u;          // Light vulnerability (take Dark beam to flip)
    public const uint StatusUmbralDark = 2239u;           // Dark vulnerability (take Light beam to flip)
    public const uint StatusForwardWithThee = 2240u;      // Forced teleport forward (15y)
    public const uint StatusBackWithThee = 2241u;         // Forced teleport backward (15y)
    public const uint StatusLeftWithThee = 2242u;         // Forced teleport left (15y)
    public const uint StatusRightWithThee = 2243u;        // Forced teleport right (15y)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E07theidolofdarknessEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Rect 40x40 (hw=20, hl=20) verified by planmap.lgb LVD_gimmick_02 (19.9x19.9)
        // and FFLogs player cast envelope X=[82.26,119.37], Z=[84.79,114.55].
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidLightBird, 5, isBoss: false);
        b.Oid(OidDarkBird, 5, isBoss: false);

        // Explicit 11.0s duration for 19532u (avoids SimpleAoe 4.0s default truncation).
        // Clean Omen=1 AoEs 19533u (5s, ER=12) and 19541u (4s, ER=6, targetArea) are left unowned
        // so AutoHazardSensor handles them natively.
        b.SimpleAoe(AidAttackManeuverDonut, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 11.0f);

        // Combat hints. Note: Mitigation visual ID 19531u is also manually registered in IdolOwnershipComponent.
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidExplosion, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidUnshadowedStakeCast, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEmptyWave, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEmptyFloodBossShell, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEmptyFloodResolve, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEmptyFloodShellAlt, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidAddLeft, OidAddRight], priority: 10));

        // Stack (19540u, 5.0s, HM 62) and Spread (20093u, 8.0s, HM 101). Removed leaked E7S 19602u.
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidWhiteLightHammer, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconStack, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidWhiteLightArrow, 6f, suppressHeadmarkerId: IconSpread, defaultDurationSec: 8.0f));

        // Forced teleport (Away With Thee: 15y relative direction, open-edge arena -> stopAtWall=false).
        ActivatePersistentComponent(new ForcedMarchComponent(
            this, StatusForwardWithThee, StatusBackWithThee, StatusLeftWithThee, StatusRightWithThee,
            marchDistanceYalms: 15f, stopAtWall: false));

        // Custom color-aware beam tracker for Omen=0 bird/portal line AoEs (19490/19491/19516/19517/19518/19521/20067).
        ActivatePersistentComponent(new ColorBeamComponent(this));

        // Custom Unshadowed Stake tether bait that clears on OnEventCast(19507u) from any anonymous helper entity.
        ActivatePersistentComponent(new UnshadowedStakeBaitComponent(this));

        // Explicit ownership for Mitigation hint (19531u), verified non-hazard shells, instant portal resolves, and portal tether (113u).
        ActivatePersistentComponent(new IdolOwnershipComponent(this));
    }

    /// <summary>
    /// Tracks E7N Omen=0 bird/portal line beams (19490/19491/19516/19517/19518/19521/20067).
    /// When the player holds Astral (2238u) or Umbral (2239u) debuff, beams of the safe opposite
    /// element are omitted so the solver can soak them to flip polarity; otherwise all beams emit as hazards.
    /// </summary>
    private sealed class ColorBeamComponent : EncounterComponent
    {
        private const int MaxBeams = 16;
        private const float HalfWidthYalms = 5f;
        private const float SnapshotWindowSec = 0.35f;

        private struct BeamEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float LengthYalms;
            public float EndSec;
            public bool IsLight;
        }

        private readonly BeamEntry[] _beams = new BeamEntry[MaxBeams];
        private int _count;
        private uint _nextSeq = 1u;

        public ColorBeamComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_beams, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSilverTorrentFast);
            sink.RegisterOwnedActionId(AidDarkTorrentFast);
            sink.RegisterOwnedActionId(AidSilverTorrentLong);
            sink.RegisterOwnedActionId(AidDarkTorrentLong);
            sink.RegisterOwnedActionId(AidSilverTorrentPortal);
            sink.RegisterOwnedActionId(AidDarkTorrentPortal);
            sink.RegisterOwnedActionId(AidSilverTorrentHalf);
            sink.RegisterOwnedActionId(AidSilverTorrentInstant);
            sink.RegisterOwnedActionId(AidDarkTorrentInstant);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!TryClassifyBeam(cast.ActionId, out var isLight, out var length, out var defaultDur))
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + defaultDur;

            for (var i = 0; i < _count; i++)
            {
                if (_beams[i].CasterId == caster.EntityId && _beams[i].ActionId == cast.ActionId)
                {
                    _beams[i].OriginXZ = origin;
                    _beams[i].FacingRad = cast.RotationRad;
                    _beams[i].LengthYalms = length;
                    _beams[i].EndSec = endSec;
                    _beams[i].IsLight = isLight;
                    return;
                }
            }

            if (_count >= MaxBeams)
                return;

            _beams[_count++] = new BeamEntry
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                HazardId = cast.ActionId ^ (_nextSeq++ * 0x9E3779B9u),
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                LengthYalms = length,
                EndSec = endSec,
                IsLight = isLight
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            => RemoveByCasterAction(caster.EntityId, cast.ActionId);

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            => RemoveByCasterAction(caster.EntityId, cast.ActionId);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            => RemoveByCasterAction(caster.EntityId, cast.ActionId);

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_beams[i].CasterId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _beams[i].EndSec + 0.35f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var hasLightVuln = world.HasStatus(world.Player.EntityId, StatusAstralLight);
            var hasDarkVuln = world.HasStatus(world.Player.EntityId, StatusUmbralDark);
            var polarityActive = hasLightVuln ^ hasDarkVuln;
            var dangerWeight = polarityActive ? 8f : 4f;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var b = ref _beams[i];
                // Opposite-color beams flip the debuff safely and reduce damage; omit them from fatal hazards.
                if (polarityActive && ((hasLightVuln && !b.IsLight) || (hasDarkVuln && b.IsLight)))
                    continue;

                var startSec = MathF.Max(world.NowSec, b.EndSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    originXZ: b.OriginXZ,
                    facingRad: b.FacingRad,
                    lengthYalms: b.LengthYalms,
                    halfWidthYalms: HalfWidthYalms,
                    startSec: startSec,
                    endSec: b.EndSec,
                    id: b.HazardId,
                    dangerWeight: dangerWeight,
                    actionId: b.ActionId));
            }
        }

        private static bool TryClassifyBeam(uint actionId, out bool isLight, out float lengthYalms, out float defaultDurationSec)
        {
            switch (actionId)
            {
                case AidSilverTorrentFast:
                    isLight = true; lengthYalms = 50f; defaultDurationSec = 2.0f; return true;
                case AidDarkTorrentFast:
                    isLight = false; lengthYalms = 50f; defaultDurationSec = 2.0f; return true;
                case AidSilverTorrentLong:
                case AidSilverTorrentPortal:
                    isLight = true; lengthYalms = 50f; defaultDurationSec = 7.0f; return true;
                case AidDarkTorrentLong:
                case AidDarkTorrentPortal:
                    isLight = false; lengthYalms = 50f; defaultDurationSec = 7.0f; return true;
                case AidSilverTorrentHalf:
                    isLight = true; lengthYalms = 25f; defaultDurationSec = 7.0f; return true;
                default:
                    isLight = false; lengthYalms = 0f; defaultDurationSec = 0f; return false;
            }
        }

        private void RemoveByCasterAction(ulong casterId, uint actionId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_beams[i].CasterId == casterId && _beams[i].ActionId == actionId)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_beams, index + 1, _beams, index, remaining);
            _beams[--_count] = default;
        }
    }

    /// <summary>
    /// Tracks Unshadowed Stake (tether 37u -> boss cast 19537u -> dynamic helper resolve 19507u).
    /// Unlike BaitAwayComponent (which binds IconSourceDataId==0 to PrimaryBoss.EntityId), this clears
    /// cleanly on OnEventCast(19507u) regardless of the anonymous helper EntityId issuing the resolve hit.
    /// </summary>
    private sealed class UnshadowedStakeBaitComponent : EncounterComponent
    {
        private const int MaxBaits = 4;
        private const float DefaultDurationSec = 5.5f;
        private const float SnapshotWindowSec = 0.35f;
        private const float LengthYalms = 100f;
        private const float HalfWidthYalms = 3f;

        private struct StakeEntry
        {
            public ulong SourceId;
            public ulong TargetId;
            public float EndSec;
            public bool Untethered;
        }

        private readonly StakeEntry[] _baits = new StakeEntry[MaxBaits];
        private int _count;

        public UnshadowedStakeBaitComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_baits, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherUnshadowedStake);
            sink.RegisterOwnedActionId(AidUnshadowedStakeResolve);
            sink.RegisterOwnedActionId(AidUnshadowedStakeCast);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherUnshadowedStake || tether.TargetEntityId == 0UL)
                return;

            var srcId = source.EntityId;
            var tgtId = tether.TargetEntityId;
            if (source.IsLocalPlayer || source.PartySlot >= 0)
            {
                srcId = tether.TargetEntityId;
                tgtId = source.EntityId;
            }

            var endSec = nowSec + DefaultDurationSec;
            for (var i = 0; i < _count; i++)
            {
                if (_baits[i].TargetId == tgtId)
                {
                    _baits[i].SourceId = srcId;
                    _baits[i].EndSec = endSec;
                    _baits[i].Untethered = false;
                    return;
                }
            }

            if (_count >= MaxBaits)
                return;

            _baits[_count++] = new StakeEntry
            {
                SourceId = srcId,
                TargetId = tgtId,
                EndSec = endSec
            };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidUnshadowedStakeCast)
                return;

            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
            for (var i = 0; i < _count; i++)
            {
                if (_baits[i].SourceId == 0UL || _baits[i].SourceId == caster.EntityId)
                    _baits[i].EndSec = castEnd;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidUnshadowedStakeResolve)
                return;

            // Clear regardless of caster.EntityId because 19507u resolves from an anonymous per-pull helper entity.
            if (cast.TargetEntityId != 0UL)
            {
                var matched = false;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_baits[i].TargetId == cast.TargetEntityId)
                    {
                        RemoveAt(i);
                        matched = true;
                    }
                }
                if (matched)
                    return;
            }

            // Fallback when FFLogs/combat-log reports Environment target (-1 / 0).
            Reset();
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherUnshadowedStake)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                var matchDirect = _baits[i].SourceId == source.EntityId
                    && (tether.TargetEntityId == 0UL || _baits[i].TargetId == tether.TargetEntityId);
                var matchReverse = _baits[i].TargetId == source.EntityId
                    && (tether.TargetEntityId == 0UL || _baits[i].SourceId == tether.TargetEntityId);
                if ((matchDirect || matchReverse) && !_baits[i].Untethered)
                {
                    _baits[i].Untethered = true;
                    _baits[i].EndSec = MathF.Min(_baits[i].EndSec, nowSec + 0.5f);
                }
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_baits[i].SourceId == actor.EntityId || _baits[i].TargetId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                var expiry = _baits[i].Untethered ? _baits[i].EndSec : _baits[i].EndSec + 0.5f;
                if (world.NowSec > expiry)
                {
                    RemoveAt(i);
                    continue;
                }

                if (_baits[i].SourceId != 0UL
                    && _baits[i].SourceId != _baits[i].TargetId
                    && world.TryFindPartySlot(_baits[i].SourceId, out _)
                    && !world.TryFindPartySlot(_baits[i].TargetId, out _))
                {
                    (_baits[i].SourceId, _baits[i].TargetId) = (_baits[i].TargetId, _baits[i].SourceId);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var b = ref _baits[i];
                if (!world.TryFindActor(b.TargetId, out var target) || target.IsDead)
                    continue;

                var hasSrc = false;
                EncounterActor src = default;
                if (b.SourceId != 0UL && world.TryFindActor(b.SourceId, out var foundSrc) && foundSrc.IsAlive)
                {
                    src = foundSrc;
                    hasSrc = true;
                }
                else if (world.HasPrimaryBoss && world.PrimaryBoss.IsAlive)
                {
                    src = world.PrimaryBoss;
                    hasSrc = true;
                }

                var targetMask = world.TryFindPartySlot(b.TargetId, out var slot)
                    ? PartyBitMask.FromSlot(slot)
                    : PartyBitMask.Empty;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = hasSrc ? src.EntityId : 0UL,
                    TargetEntityId = b.TargetId,
                    TargetPartyMask = targetMask,
                    ActionOrStatusId = AidUnshadowedStakeResolve,
                    TriggerAtSec = b.EndSec,
                    Severity = 4,
                    HintCode = "tankbuster"
                });

                if (b.TargetId == selfId || !hasSrc || Vector2.DistanceSquared(src.PosXZ, target.PosXZ) <= 1e-6f)
                    continue;

                var facing = MechanicsMath.FacingBetween(src.PosXZ, target.PosXZ);
                var startSec = MathF.Max(world.NowSec, b.EndSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    originXZ: src.PosXZ,
                    facingRad: facing,
                    lengthYalms: LengthYalms,
                    halfWidthYalms: HalfWidthYalms,
                    startSec: startSec,
                    endSec: b.EndSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: b.TargetId,
                    id: AidUnshadowedStakeResolve ^ unchecked((uint)b.TargetId),
                    dangerWeight: 6f,
                    actionId: AidUnshadowedStakeResolve));
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_baits, index + 1, _baits, index, remaining);
            _baits[--_count] = default;
        }
    }

    /// <summary>
    /// Manually registers Mitigation visual ID 19531u, verified non-hazard cast shells,
    /// and portal link tether 113u so AutoHazardSensor does not emit spurious walls/hazards.
    /// Clean Omen=1 actions 19533u and 19541u remain intentionally unowned for AutoHazardSensor.
    /// </summary>
    private sealed class IdolOwnershipComponent : EncounterComponent
    {
        public IdolOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // CombatHintsComponent does not auto-register Mitigation visual IDs.
            sink.RegisterOwnedActionId(AidExplosion);

            // Verified non-hazard cast shells and helper events across 3/3 E7N FFLogs pulls.
            sink.RegisterOwnedActionId(19499u); // Words of Motion cast shell (2.5s)
            sink.RegisterOwnedActionId(19500u); // Words of Night cast shell (2.5s)
            sink.RegisterOwnedActionId(19504u); // Phase transition helper
            sink.RegisterOwnedActionId(19506u); // Add spawn helper
            sink.RegisterOwnedActionId(19510u); // Polarity resolve helper paired with 19515u
            sink.RegisterOwnedActionId(19511u); // Light bird spawn/charge helper
            sink.RegisterOwnedActionId(19512u); // Dark bird spawn/charge helper
            sink.RegisterOwnedActionId(19513u); // Away With Thee cast shell (3.0s -> statuses 2240-2243)
            sink.RegisterOwnedActionId(19514u); // Add appearance helper
            sink.RegisterOwnedActionId(19515u); // Astral/Umbral debuff cast shell (4.0s -> 2238/2239)
            sink.RegisterOwnedActionId(19542u); // Instant helper AoE (ER=5, pending combat-log-v1 confirmation)
            sink.RegisterOwnedActionId(19545u); // Stygian Sword/Twilight maneuver cast shell (3.0s)
            sink.RegisterOwnedActionId(19704u); // Portal summon helper paired with tether 113u
            sink.RegisterOwnedActionId(19722u); // Add phase helper
            sink.RegisterOwnedActionId(19723u); // Post-add phase helper
            sink.RegisterOwnedActionId(AidWhiteLightArrowShell); // 20092u boss cast shell before 20093u
            sink.RegisterOwnedActionId(20094u); // Paired Away With Thee cast shell (3.0s)

            // NPC->Boss portal link tether (prevents AutoHazardSensor from spawning spurious walls).
            sink.RegisterOwnedTetherId(TetherPortalLink);
        }
    }
}
