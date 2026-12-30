using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M05ndancinggreen;

/// <summary>
/// AAC Cruiserweight M1 (Normal) / Dancing Green (m05ndancinggreen, Territory 1256, CFC 1019).
/// Covers FFLogs v2 + Lumina verified normal-mode mechanics:
/// Moonburn lanes (42783/42784), Do the Hustle 180-deg cones (42697/42698),
/// Two-Snap / Four-Snap Twist sequences (16 verified casts with delayed snapshot and opposite-flip lookahead),
/// Deep Cut tankbuster (42694/42695, HM 471), Full Beat stack (42750/42751, HM 317),
/// Eighth Beats spread (42754/42755, HM 376), Frogtourage tether ownership (334),
/// and non-destructive hints for Disco Infernal / Funky Floor / Ride the Waves / Let's Dance / Grooving (4460).
/// Unverified runtime signals (MapEffect hex states, Frogtourage ModelState numbers, HM 601 semantics)
/// are intentionally omitted to prevent Savage (m5s) cross-contamination.
/// </summary>
public sealed class M05ndancinggreenEncounterScript : EcsEncounterModule
{
    public const string Key = "m05ndancinggreen";
    public const uint MapTerritoryId = 1256u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtentYalms = 20f;

    // Actor OIDs (FFLogs v2 + metadata.json verified).
    public const uint OidBoss = 0x47B6u;        // 18358 Dancing Green
    public const uint OidFrogtourage = 0x47B7u; // 18359 Frogtourage helper (Tether 334 source)

    // Core action IDs (FFLogs v2 K97kN6Mwg2GmdxQy#17 / Brxb9TfQH8PFMYmJ#1 + Lumina verified).
    public const uint AidDeepCutVisual = 42694u;
    public const uint AidDeepCut = 42695u;
    public const uint AidCelebrateGoodTimes = 42696u;
    public const uint AidDoTheHustleA = 42697u;
    public const uint AidDoTheHustleB = 42698u;
    public const uint AidFunkyFloorVisual = 42741u;
    public const uint AidFunkyFloor = 42742u;
    public const uint AidRideTheWavesVisual = 42743u;
    public const uint AidRideTheWaves = 42744u;
    public const uint AidDiscoInfernal = 42745u;
    public const uint AidFullBeatVisual = 42750u;
    public const uint AidFullBeat = 42751u;
    public const uint AidEighthBeatsVisual = 42754u;
    public const uint AidEighthBeats = 42755u;
    public const uint AidLetsDanceVisual = 42772u;
    public const uint AidLetsDanceStepA = 42775u;
    public const uint AidLetsDanceStepB = 42776u;
    public const uint AidLetsDanceResolve = 39900u;
    public const uint AidLetsPoseA = 42777u;
    public const uint AidLetsPoseB = 42778u;
    public const uint AidMoonburnA = 42783u;
    public const uint AidMoonburnB = 42784u;

    // Two-Snap Twist (first 5.0s: CT=12, ER=20, XA=40; follow-ups: CT=12, ER=25, XA=50).
    public const uint AidTwoSnapFirst1 = 42198u;
    public const uint AidTwoSnapFirst2 = 42700u;
    public const uint AidTwoSnapFirst3 = 42701u;
    public const uint AidTwoSnapFirst4 = 42702u;
    public const uint AidTwoSnapFirst5 = 42704u;
    public const uint AidTwoSnapFollow1 = 42705u; // 1.5s
    public const uint AidTwoSnapFollow2 = 42706u; // 3.5s (opposite flip)

    // Four-Snap Twist (first 5.0s: CT=12, ER=20, XA=40; follow-ups: CT=12, ER=25, XA=50).
    public const uint AidFourSnapFirst1 = 42201u;
    public const uint AidFourSnapFirst2 = 42716u;
    public const uint AidFourSnapFirst3 = 42718u;
    public const uint AidFourSnapFirst4 = 42720u;
    public const uint AidFourSnapFirst5 = 42721u;
    public const uint AidFourSnapFollow1 = 42722u; // 1.0s
    public const uint AidFourSnapFollow2 = 42723u; // 1.5s
    public const uint AidFourSnapFollow3 = 42724u; // 2.0s
    public const uint AidFourSnapFollow4 = 42725u; // 3.5s (opposite flip)

    // Headmarker IDs (FFLogs v2 verified).
    public const uint IconFullBeatStack = 317u;
    public const uint IconEighthBeatsSpread = 376u;
    public const uint IconDeepCut = 471u;

    // Tether IDs (FFLogs v2 verified).
    public const uint TetherFrogtourage = 334u;

    // Status IDs (FFLogs v2 + Lumina verified).
    public const uint SidGrooving = 4460u;

    private const float SnapshotWindowSec = 0.35f;
    private const float NinetyDegRad = 1.5707964f;
    private const float TankBusterHalfAngleRad = 0.3926991f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M05ndancinggreenEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms));
        b.Oid(OidBoss, 10, isBoss: true);

        // Moonburn lane rects (ER=40, XA=15 -> half-width 7.5y).
        b.SimpleAoe(AidMoonburnB, HazardShape.Rect, 40f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidMoonburnA, HazardShape.Rect, 40f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Do the Hustle half-room cones (ER=50, half-angle 90 deg).
        b.SimpleAoe(AidDoTheHustleA, HazardShape.Cone, 50f, NinetyDegRad, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidDoTheHustleB, HazardShape.Cone, 50f, NinetyDegRad, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Raidwide and tankbuster telegraph hints.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCelebrateGoodTimes, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiscoInfernal, statusId: 0u, severity: 3, hintCode: "disco_infernal");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLetsPoseA, statusId: 0u, severity: 3, hintCode: "lets_pose");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLetsPoseB, statusId: 0u, severity: 3, hintCode: "lets_pose");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidDeepCutVisual, statusId: 0u, severity: 3, hintCode: "deep_cut");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidFullBeatVisual, statusId: 0u, severity: 3, hintCode: "full_beat");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidEighthBeatsVisual, statusId: 0u, severity: 2, hintCode: "eighth_beats");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidFunkyFloorVisual, statusId: 0u, severity: 2, hintCode: "funky_floor");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidRideTheWavesVisual, statusId: 0u, severity: 2, hintCode: "ride_the_waves");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidLetsDanceVisual, statusId: 0u, severity: 3, hintCode: "lets_dance");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidEighthBeats, 5f, suppressHeadmarkerId: IconEighthBeatsSpread));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidFullBeat, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: IconFullBeatStack));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Cone, 60f, TankBusterHalfAngleRad,
            actionId: AidDeepCut, iconId: IconDeepCut, tetherId: 0u,
            isTankBuster: true, defaultDurationSec: 5.7f));
        ActivatePersistentComponent(new SnapTwistComponent(this));
        ActivatePersistentComponent(new FrogtourageOwnershipComponent(this));
        ActivatePersistentComponent(new GroovingStatusHintComponent(this));
    }

    /// <summary>
    /// Tracks normal-mode Two-Snap Twist and Four-Snap Twist half-room rects (Omen=0):
    /// emits delayed-snapshot active rect on first/follow-up casts and predicts the opposite flip via SubmitFutureHazard.
    /// </summary>
    private sealed class SnapTwistComponent : EncounterComponent
    {
        private const int MaxEntries = 8;

        private struct Entry
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float LengthYalms;
            public float HalfWidthYalms;
            public float EndSec;
            public bool IsFirstCast;
            public bool EmitOppositeFuture;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public SnapTwistComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTwoSnapFirst1);
            sink.RegisterOwnedActionId(AidTwoSnapFirst2);
            sink.RegisterOwnedActionId(AidTwoSnapFirst3);
            sink.RegisterOwnedActionId(AidTwoSnapFirst4);
            sink.RegisterOwnedActionId(AidTwoSnapFirst5);
            sink.RegisterOwnedActionId(AidTwoSnapFollow1);
            sink.RegisterOwnedActionId(AidTwoSnapFollow2);
            sink.RegisterOwnedActionId(AidFourSnapFirst1);
            sink.RegisterOwnedActionId(AidFourSnapFirst2);
            sink.RegisterOwnedActionId(AidFourSnapFirst3);
            sink.RegisterOwnedActionId(AidFourSnapFirst4);
            sink.RegisterOwnedActionId(AidFourSnapFirst5);
            sink.RegisterOwnedActionId(AidFourSnapFollow1);
            sink.RegisterOwnedActionId(AidFourSnapFollow2);
            sink.RegisterOwnedActionId(AidFourSnapFollow3);
            sink.RegisterOwnedActionId(AidFourSnapFollow4);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var isFirst = IsFirstSnapCast(cast.ActionId);
            var isFollow = !isFirst && IsFollowSnapCast(cast.ActionId);
            if (!isFirst && !isFollow)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (isFirst ? 5.0f : 2.0f);
            var len = isFirst ? 20f : 25f;
            var hw = isFirst ? 20f : 25f;

            // Replace any prior pending entry from the same caster to avoid stale stacked predictions.
            RemoveByCaster(caster.EntityId);
            if (_count >= MaxEntries)
                return;

            _entries[_count++] = new Entry
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                LengthYalms = len,
                HalfWidthYalms = hw,
                EndSec = endSec,
                IsFirstCast = isFirst,
                EmitOppositeFuture = isFirst
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (IsFirstSnapCast(cast.ActionId) || IsFollowSnapCast(cast.ActionId))
                RemoveByAction(caster.EntityId, cast.ActionId);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (IsFirstSnapCast(cast.ActionId) || IsFollowSnapCast(cast.ActionId))
                RemoveByAction(caster.EntityId, cast.ActionId);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByCaster(actor.EntityId);
        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByCaster(actor.EntityId);

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.35f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                var hazardId = e.ActionId ^ (_nextSeq * 0x101u + (uint)i);
                sink.SubmitHazard(HazardSpec.Rect(
                    e.OriginXZ, e.FacingRad, e.LengthYalms, e.HalfWidthYalms,
                    startSec, e.EndSec, backLengthYalms: 0f,
                    ownerEntityId: e.CasterId, id: hazardId, dangerWeight: 2.5f, actionId: e.ActionId));

                if (e.EmitOppositeFuture)
                {
                    var dir = MechanicsMath.DirectionFromFacing(e.FacingRad);
                    var flipOrigin = e.OriginXZ - (5f * dir);
                    var flipFacing = MechanicsMath.NormalizeSignedAngle(e.FacingRad + MathF.PI);
                    sink.SubmitFutureHazard(HazardSpec.Rect(
                        flipOrigin, flipFacing, 20f, 20f,
                        e.EndSec, e.EndSec + 3.5f, backLengthYalms: 0f,
                        ownerEntityId: e.CasterId, id: hazardId ^ 0x80000000u, dangerWeight: 2.0f, actionId: e.ActionId));
                }
            }
        }

        private static bool IsFirstSnapCast(uint actionId) => actionId is
            AidTwoSnapFirst1 or AidTwoSnapFirst2 or AidTwoSnapFirst3 or AidTwoSnapFirst4 or AidTwoSnapFirst5 or
            AidFourSnapFirst1 or AidFourSnapFirst2 or AidFourSnapFirst3 or AidFourSnapFirst4 or AidFourSnapFirst5;

        private static bool IsFollowSnapCast(uint actionId) => actionId is
            AidTwoSnapFollow1 or AidTwoSnapFollow2 or
            AidFourSnapFollow1 or AidFourSnapFollow2 or AidFourSnapFollow3 or AidFourSnapFollow4;

        private void RemoveByCaster(ulong casterId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].CasterId == casterId)
                    RemoveAt(i);
            }
        }

        private void RemoveByAction(ulong casterId, uint actionId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].CasterId == casterId && _entries[i].ActionId == actionId)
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

    /// <summary>
    /// Registers verified normal-mode Frogtourage tether (334) and instant CastType 1/6 resolve IDs
    /// whose runtime MapEffect/ModelState encodings await combat-log-v1 confirmation.
    /// </summary>
    private sealed class FrogtourageOwnershipComponent : EncounterComponent
    {
        public FrogtourageOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherFrogtourage);
            sink.RegisterOwnedActionId(AidFunkyFloorVisual);
            sink.RegisterOwnedActionId(AidFunkyFloor);
            sink.RegisterOwnedActionId(AidRideTheWavesVisual);
            sink.RegisterOwnedActionId(AidRideTheWaves);
            sink.RegisterOwnedActionId(AidFullBeatVisual);
            sink.RegisterOwnedActionId(AidEighthBeatsVisual);
            sink.RegisterOwnedActionId(AidLetsDanceVisual);
            sink.RegisterOwnedActionId(AidLetsDanceResolve);
            sink.RegisterOwnedActionId(AidLetsDanceStepA);
            sink.RegisterOwnedActionId(AidLetsDanceStepB);
        }
    }

    /// <summary>
    /// Emits a non-destructive mitigation hint while the local player holds Grooving (4460).
    /// </summary>
    private sealed class GroovingStatusHintComponent : EncounterComponent
    {
        private bool _active;
        private float _endSec;

        public GroovingStatusHintComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _endSec = 0f;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && status.StatusId == SidGrooving)
            {
                _active = true;
                _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && status.StatusId == SidGrooving)
                _active = false;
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
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                ActionOrStatusId = SidGrooving,
                TargetEntityId = world.Player.EntityId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                TriggerAtSec = MathF.Max(world.NowSec, _endSec),
                Severity = 2,
                HintCode = "grooving_spotlight"
            });
        }
    }
}
