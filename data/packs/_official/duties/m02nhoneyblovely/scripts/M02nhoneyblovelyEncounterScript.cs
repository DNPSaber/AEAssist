using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M02nhoneyblovely;

/// <summary>
/// Hand-verified encounter script for AAC Light-heavyweight M2 Normal ('m02nhoneyblovely', T1227 / CFC 987).
/// Built from Lumina geometry and two FFLogs v2 normal kill logs (diff=100: NJpX4RKPxLc7ZFfW#3, hyPzcdbvKr46GBmR#2).
/// Leaves Omen-backed casts to AutoHazardSensor and owns only blind spots, exact donut inner radii,
/// headmarker suppressions, towers, tankbuster cones, raidwide hints, and moving Sweetheart orb hazards.
/// </summary>
public sealed class M02nhoneyblovelyEncounterScript : EcsEncounterModule
{
    public const string Key = "m02nhoneyblovely";
    public const uint MapTerritoryId = 1227u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 20f;

    // Verified M2N object IDs (from FFLogs NJpX4RKPxLc7ZFfW#3 & hyPzcdbvKr46GBmR#2; zero savage IDs).
    public const uint OidBoss = 0x422Au;            // 16938 Honey B. Lovely
    public const uint OidGroupbee = 0x422Bu;        // 16939 Groupbee (Alarm Pheromones adds)
    public const uint OidSweetheart = 0x422Cu;      // 16940 Sweetheart (moving heart orbs)
    public const uint OidPoisonCloud = 0x4230u;     // 16944 Poison Cloud (casts Omen circle 37230)

    // Verified M2N action IDs owned by this script.
    public const uint AidCallMeHoney = 37220u;          // Raidwide (5s cast, CT=2, ER=60)
    public const uint AidSweetheartGustShell = 37223u;  // Tankbuster cone cast shell (4s cast, CT=1)
    public const uint AidSweetheartGustAoe = 37224u;    // Tankbuster cone resolve (0s, CT=13, ER=40, no Omen)
    public const uint AidSplashOfVenomAoe = 37231u;     // 8-player spread (7s cast, CT=2, ER=6, no Omen)
    public const uint AidDropOfVenomAoe = 37232u;       // Party stack (7s cast, CT=2, ER=6, no Omen)
    public const uint AidHoneyBLiveCast = 37234u;       // Intermission/beat cast shell (2s, CT=1)
    public const uint AidHoneyBLiveResolve = 39550u;    // Intermission/beat raidwide hit (0s, CT=2, ER=60)
    public const uint AidFractureTower = 37240u;        // Single-soak tower (8s cast, CT=2, ER=4, no Omen; penalty=37241)
    public const uint AidHeartsoreAoe = 37242u;         // 8-player spread (7s cast, CT=2, ER=6, no Omen)
    public const uint AidHoneyBFinale = 37243u;         // Raidwide (5s cast, CT=2, ER=60)
    public const uint AidSweetheartTouch = 37244u;      // Moving Sweetheart contact hit (0s, CT=1, ER=0, no Omen)
    public const uint AidTemptingTwistAoe1 = 39738u;    // Donut outer=30y, inner=7y (CT=10, XA=0 -> AutoSensor would guess 5y)
    public const uint AidTemptingTwistAoe2 = 39740u;    // Donut outer=30y, inner=7y (venom variant, CT=10, XA=0)
    public const uint AidHeartsickAoe = 39821u;         // 2-player concurrent party stacks (7s cast, CT=2, ER=6, no Omen)

    // Verified M2N headmarker IDs (from both FFLogs v2 normal kill logs).
    public const uint IconSweetheartGustTb = 230u;      // 0x00E6 (2 tanks -> 37224, +5.0s)
    public const uint IconDropOfVenom = 317u;           // 0x013D (1 player -> 37232, +7.0s)
    public const uint IconSplashOfVenom = 375u;         // 0x0177 (8 players -> 37231, +7.0s)
    public const uint IconHeartsore = 515u;             // 0x0203 (8 players -> 37242, +7.0s)
    public const uint IconHeartsick = 517u;             // 0x0205 (2 players -> 39821, +7.0s)

    // Verified M2N Honey B. Live heart status IDs and Sweetheart activation timeline (from live log T1227).
    public const uint SidHearts0 = 3916u;
    public const uint SidHearts1 = 3917u;
    public const uint SidHearts2 = 3918u;
    public const uint SidHearts3 = 3919u;
    public const uint SidInfatuated = 3920u;
    public const ushort TimelineSweetheartActivate = 4563;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M02nhoneyblovelyEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));
        b.Oid(OidBoss, 10, isBoss: true);

        // Keep Tempting Twist donuts in script because Lumina XAxisModifier=0 would cause
        // AutoHazardSensor to fall back to innerRadius=5y instead of the true 7y inner safe ring.
        // Omen-backed casts (37230, 37235, 37237, 37238, 37239, 39525, 39526, 39617, 39737, 39739)
        // are intentionally left to AutoHazardSensor (which also avoids dropping the 9th concurrent 37239 cast).
        b.SimpleAoe(AidTemptingTwistAoe1, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidTemptingTwistAoe2, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        b.CombatHint(CombatHintKind.TankBuster, actionId: AidSweetheartGustShell, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCallMeHoney, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHoneyBLiveCast, statusId: 0u, severity: 3, hintCode: "raidwide", resolveActionId: AidHoneyBLiveResolve);
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHoneyBFinale, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Sweetheart Gust: dual tankbuster cones (HM 230 -> 37224 at +5.0s).
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Cone, 40f, 0.262f,
            actionId: AidSweetheartGustAoe, iconId: IconSweetheartGustTb, tetherId: 0u,
            isTankBuster: true, defaultDurationSec: 5.0f));

        // Splash of Venom: 8-player 6y spread (suppresses HM 375 so AutoHazardSensor emits no duplicate circles).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidSplashOfVenomAoe, 6f,
            suppressHeadmarkerId: IconSplashOfVenom, defaultDurationSec: 7.0f));

        // Drop of Venom: single 6y party stack (suppresses universal stack HM 317 to avoid duplicate goal).
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidDropOfVenomAoe, 6f,
            isDonutStack: false, donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconDropOfVenom, defaultDurationSec: 7.0f));

        // Heartsore: 8-player 6y spread (suppresses HM 515 so AutoHazardSensor emits no duplicate circles).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidHeartsoreAoe, 6f,
            suppressHeadmarkerId: IconHeartsore, defaultDurationSec: 7.0f));

        // Heartsick: 2 concurrent 6y party stacks (suppresses HM 517 so AutoHazardSensor does not draw avoid circles).
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidHeartsickAoe, 6f,
            isDonutStack: false, donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconHeartsick, defaultDurationSec: 7.0f));

        // Fracture: 4 simultaneous + 6 staggered 4y single-soak towers (no Omen; unsoaked penalty is 37241).
        ActivatePersistentComponent(new M2nFractureTowersComponent(this));

        // Honey B. Live Sweetheart orbs: moving entities dealing instant 37244 contact hits (no cast/Omen).
        ActivatePersistentComponent(new SweetheartTouchComponent(this));
    }

    /// <summary>
    /// Tracks Fracture single-soak towers (37240), partitions staggered waves by ResolveAtSec
    /// into isolated StageIndex single-soaker tower sets, and forbids players with too many
    /// Honey B. Live hearts (3916-3920) so they avoid soaking into Infatuated (3920).
    /// </summary>
    private sealed class M2nFractureTowersComponent : EncounterComponent
    {
        private const int MaxTowers = 16;
        private const float TowerRadiusYalms = 4f;
        private const float WaveGroupToleranceSec = 0.5f;

        private struct TowerEntry
        {
            public ulong SourceEntityId;
            public Vector2 CenterXZ;
            public float ResolveAtSec;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
        private int _towerCount;

        public M2nFractureTowersComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_towers, 0, _towerCount);
            _towerCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFractureTower);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFractureTower)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var resolveAtSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            if (caster.EntityId != 0UL)
            {
                for (var i = 0; i < _towerCount; i++)
                {
                    if (_towers[i].SourceEntityId == caster.EntityId)
                    {
                        _towers[i].CenterXZ = pos;
                        _towers[i].ResolveAtSec = resolveAtSec;
                        return;
                    }
                }
            }

            if (_towerCount >= MaxTowers)
                return;

            _towers[_towerCount++] = new TowerEntry
            {
                SourceEntityId = caster.EntityId,
                CenterXZ = pos,
                ResolveAtSec = resolveAtSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHoneyBFinale)
            {
                Reset();
                return;
            }
            if (cast.ActionId != AidFractureTower)
                return;
            RemoveTower(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFractureTower)
                return;
            RemoveTower(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHoneyBFinale)
            {
                Reset();
                return;
            }
            if (cast.ActionId != AidFractureTower)
                return;
            RemoveTower(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByEntity(actor.EntityId);

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByEntity(actor.EntityId);

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _towers[i].ResolveAtSec + 0.15f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_towerCount == 0)
                return;

            // Read party and local player heart counts from live statuses (0-3; Infatuated treated as 3).
            Span<int> slotHearts = stackalloc int[8];
            Span<bool> slotAlive = stackalloc bool[8];
            Span<bool> slotInfatuated = stackalloc bool[8];
            slotHearts.Clear();
            slotAlive.Clear();
            slotInfatuated.Clear();

            var party = world.Party;
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var p = ref party[i];
                var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                if ((uint)slot >= 8u)
                    continue;
                slotAlive[slot] = !p.IsDead;
                var infatuated = p.EntityId != 0UL && world.HasStatus(p.EntityId, SidInfatuated);
                slotInfatuated[slot] = infatuated;
                slotHearts[slot] = ResolveHeartCount(in world, p.EntityId, infatuated);
            }

            var selfSlot = world.PlayerSlot;
            if ((uint)selfSlot < 8u)
            {
                slotAlive[selfSlot] = !world.Player.IsDead;
                var selfInfatuated = world.Player.EntityId != 0UL && world.HasStatus(world.Player.EntityId, SidInfatuated);
                slotInfatuated[selfSlot] = selfInfatuated;
                slotHearts[selfSlot] = ResolveHeartCount(in world, world.Player.EntityId, selfInfatuated);
            }

            var zeroCount = 0;
            var underTwoCount = 0;
            var hasAnyHearts = false;
            for (var s = 0; s < 8; s++)
            {
                if (!slotAlive[s])
                    continue;
                var h = slotHearts[s];
                if (h >= 1)
                    hasAnyHearts = true;
                if (slotInfatuated[s])
                    continue;
                if (h == 0)
                    zeroCount++;
                if (h <= 1)
                    underTwoCount++;
            }

            // Sort active tower indices by ResolveAtSec ascending on the stack.
            Span<int> order = stackalloc int[_towerCount];
            for (var i = 0; i < _towerCount; i++)
            {
                var insert = i;
                var keySec = _towers[i].ResolveAtSec;
                while (insert > 0 && _towers[order[insert - 1]].ResolveAtSec > keySec)
                {
                    order[insert] = order[insert - 1];
                    insert--;
                }
                order[insert] = i;
            }

            var stageIdx = 0;
            var cursor = 0;
            while (cursor < _towerCount && stageIdx < 8)
            {
                var waveResolveAt = _towers[order[cursor]].ResolveAtSec;
                var waveEnd = cursor + 1;
                while (waveEnd < _towerCount && _towers[order[waveEnd]].ResolveAtSec - waveResolveAt <= WaveGroupToleranceSec)
                    waveEnd++;
                var waveCount = waveEnd - cursor;

                var maxAllowedHearts = hasAnyHearts && zeroCount >= waveCount
                    ? 0
                    : (underTwoCount >= waveCount ? 1 : 2);

                var forbidden = PartyBitMask.Empty;
                for (var s = 0; s < 8; s++)
                {
                    if (slotInfatuated[s] || slotHearts[s] > maxAllowedHearts)
                        forbidden |= PartyBitMask.FromSlot(s);
                }

                var selfForbidden = (uint)selfSlot < 8u && forbidden.Has(selfSlot);
                var slots = default(SlotCandidateBuffer16);
                for (var w = 0; w < waveCount; w++)
                {
                    ref readonly var tower = ref _towers[order[cursor + w]];
                    if (selfForbidden)
                    {
                        var hazId = tower.SourceEntityId != 0UL
                            ? 7000u ^ unchecked((uint)tower.SourceEntityId)
                            : (uint)(7000 + cursor + w);
                        var startSec = MathF.Max(world.NowSec, tower.ResolveAtSec - 0.35f);
                        sink.SubmitHazard(HazardSpec.Circle(
                            tower.CenterXZ,
                            TowerRadiusYalms,
                            startSec,
                            tower.ResolveAtSec,
                            id: hazId,
                            dangerWeight: 5f,
                            actionId: AidFractureTower));
                    }

                    slots[w] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)w,
                        AnchorXZ = tower.CenterXZ,
                        CoreRadiusYalms = TowerRadiusYalms,
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = forbidden,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidFractureTower,
                    StageIndex = (byte)stageIdx,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)waveCount,
                    Slots = slots,
                    ResolveAtSec = waveResolveAt,
                    AllowedPartyMask = ~forbidden & PartyBitMask.All8,
                    IsSingleSoakerTowerSet = true
                });

                cursor = waveEnd;
                stageIdx++;
            }
        }

        private static int ResolveHeartCount(in EncounterWorldView world, ulong entityId, bool infatuated)
        {
            if (infatuated)
                return 3;
            if (entityId == 0UL)
                return 0;
            if (world.HasStatus(entityId, SidHearts3))
                return 3;
            if (world.HasStatus(entityId, SidHearts2))
                return 2;
            if (world.HasStatus(entityId, SidHearts1))
                return 1;
            return 0;
        }

        private void RemoveTower(ulong sourceEntityId, Vector2 posXZ)
        {
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                var matchByEntity = sourceEntityId != 0UL && _towers[i].SourceEntityId == sourceEntityId;
                var matchByPos = sourceEntityId == 0UL && Vector2.DistanceSquared(_towers[i].CenterXZ, posXZ) <= 0.25f;
                if (!matchByEntity && !matchByPos)
                    continue;
                RemoveAt(i);
                return;
            }
        }

        private void RemoveByEntity(ulong sourceEntityId)
        {
            if (sourceEntityId == 0UL)
                return;
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (_towers[i].SourceEntityId == sourceEntityId)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _towerCount - index - 1;
            if (remaining > 0)
                Array.Copy(_towers, index + 1, _towers, index, remaining);
            _towers[--_towerCount] = default;
        }
    }

    /// <summary>
    /// Tracks Honey B. Live Sweetheart orbs (0x422C) from activation (PlayActionTimeline 4563)
    /// or real movement, predicts linear trajectory with a moving circle plus forward capsule,
    /// ignores pre-spawned idle orbs parked at the arena center, and immediately clears consumed
    /// orbs on ActionEffect 37244 or stall timeout (zero-alloc).
    /// </summary>
    private sealed class SweetheartTouchComponent : EncounterComponent
    {
        private enum OrbState : byte
        {
            Inactive = 0,
            Activated = 1,
            Moving = 2,
            Consumed = 3
        }

        private struct OrbTrack
        {
            public ulong EntityId;
            public OrbState State;
            public Vector2 LastPosXZ;
            public Vector2 VelocityXZ;
            public float ActivatedSec;
            public float LastSeenSec;
            public float LastMovedSec;
            public float MovingDistAccum;
        }

        private const int MaxTrackedOrbs = 48;
        private const float OrbRadiusYalms = 1.85f;
        private const float CruiseSpeedYps = 1.5f;
        private const float LaunchDelaySec = 2.5f;
        private const float MoveHorizonSec = 3.0f;
        private const float SweepHorizonSec = 3.0f;
        private const float CapsuleLeadStartSec = 1.0f;
        private const float StallRetireSec = 0.85f;
        private const float ActivateNoMoveTimeoutSec = 4.5f;
        private const float MaxOrbLifetimeSec = 28.0f;
        private const float MissingActorPruneSec = 1.0f;
        private const float TeleportIgnoreDist = 5.0f;
        private const float FallbackActivateDist = 0.25f;
        private const float OuterRetireDistSq = (ArenaRadiusYalms + 3.0f) * (ArenaRadiusYalms + 3.0f);
        private const float OuterHeadingRetireDistSq = (ArenaRadiusYalms + 1.0f) * (ArenaRadiusYalms + 1.0f);

        private readonly OrbTrack[] _tracks = new OrbTrack[MaxTrackedOrbs];
        private int _trackCount;

        public SweetheartTouchComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_tracks, 0, _trackCount);
            _trackCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSweetheartTouch);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId != OidSweetheart || timelineId != TimelineSweetheartActivate || actor.EntityId == 0UL)
                return;

            var vel = MechanicsMath.DirectionFromFacing(actor.FacingRad) * CruiseSpeedYps;
            var idx = FindTrackIndex(actor.EntityId);
            if (idx < 0)
            {
                if (_trackCount >= MaxTrackedOrbs)
                    return;
                idx = _trackCount++;
            }

            _tracks[idx] = new OrbTrack
            {
                EntityId = actor.EntityId,
                State = OrbState.Activated,
                LastPosXZ = actor.PosXZ,
                VelocityXZ = vel,
                ActivatedSec = nowSec,
                LastSeenSec = nowSec,
                LastMovedSec = nowSec,
                MovingDistAccum = 0f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHoneyBFinale)
            {
                Reset();
                return;
            }
            if (cast.ActionId != AidSweetheartTouch || caster.EntityId == 0UL)
                return;

            var idx = FindTrackIndex(caster.EntityId);
            if (idx >= 0)
            {
                _tracks[idx].State = OrbState.Consumed;
                _tracks[idx].LastSeenSec = nowSec;
            }
            else if (_trackCount < MaxTrackedOrbs)
            {
                _tracks[_trackCount++] = new OrbTrack
                {
                    EntityId = caster.EntityId,
                    State = OrbState.Consumed,
                    LastPosXZ = caster.PosXZ,
                    LastSeenSec = nowSec
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHoneyBFinale)
                Reset();
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByEntity(actor.EntityId);

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByEntity(actor.EntityId);

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId != OidSweetheart || actor.EntityId == 0UL)
                    continue;

                var idx = FindTrackIndex(actor.EntityId);
                if (actor.IsDead)
                {
                    if (idx >= 0)
                        _tracks[idx].State = OrbState.Consumed;
                    continue;
                }

                if (idx < 0)
                {
                    if (_trackCount < MaxTrackedOrbs)
                    {
                        _tracks[_trackCount++] = new OrbTrack
                        {
                            EntityId = actor.EntityId,
                            State = OrbState.Inactive,
                            LastPosXZ = actor.PosXZ,
                            VelocityXZ = Vector2.Zero,
                            LastSeenSec = nowSec
                        };
                    }
                    continue;
                }

                ref var track = ref _tracks[idx];
                var dt = nowSec - track.LastSeenSec;
                var delta = actor.PosXZ - track.LastPosXZ;
                var dist = delta.Length();

                if (dist > TeleportIgnoreDist)
                {
                    track.LastPosXZ = actor.PosXZ;
                    track.LastSeenSec = nowSec;
                    if (track.State == OrbState.Activated)
                        track.VelocityXZ = MechanicsMath.DirectionFromFacing(actor.FacingRad) * CruiseSpeedYps;
                    continue;
                }

                switch (track.State)
                {
                    case OrbState.Inactive:
                        if (dt is >= 0.01f and <= 1.5f && dist >= 0.02f)
                        {
                            var spd = dist / dt;
                            if (spd is >= 0.35f and <= 8.0f)
                            {
                                track.MovingDistAccum += dist;
                                if (track.MovingDistAccum >= FallbackActivateDist)
                                {
                                    track.State = OrbState.Moving;
                                    track.ActivatedSec = nowSec;
                                    track.LastMovedSec = nowSec;
                                    track.VelocityXZ = delta / dt;
                                }
                            }
                        }
                        break;

                    case OrbState.Activated:
                    case OrbState.Moving:
                        if (dt is >= 0.005f and <= 1.5f && dist >= 0.02f)
                        {
                            var spd = dist / dt;
                            if (spd is >= 0.3f and <= 8.0f)
                            {
                                var measured = delta / dt;
                                track.VelocityXZ = track.State == OrbState.Moving
                                    ? Vector2.Lerp(track.VelocityXZ, measured, 0.35f)
                                    : measured;
                                track.State = OrbState.Moving;
                                track.LastMovedSec = nowSec;
                            }
                        }
                        else if (track.State == OrbState.Activated)
                        {
                            track.VelocityXZ = MechanicsMath.DirectionFromFacing(actor.FacingRad) * CruiseSpeedYps;
                        }
                        break;

                    case OrbState.Consumed:
                        break;
                }

                track.LastPosXZ = actor.PosXZ;
                track.LastSeenSec = nowSec;
            }

            for (var i = _trackCount - 1; i >= 0; i--)
            {
                ref var track = ref _tracks[i];
                if (nowSec - track.LastSeenSec > MissingActorPruneSec)
                {
                    RemoveAt(i);
                    continue;
                }

                if (track.State == OrbState.Moving && nowSec - track.LastMovedSec >= StallRetireSec)
                {
                    track.State = OrbState.Consumed;
                    continue;
                }

                if (track.State == OrbState.Activated && nowSec - track.ActivatedSec >= ActivateNoMoveTimeoutSec)
                {
                    track.State = OrbState.Consumed;
                    continue;
                }

                if (track.State is OrbState.Activated or OrbState.Moving)
                {
                    if (nowSec - track.ActivatedSec >= MaxOrbLifetimeSec)
                    {
                        track.State = OrbState.Consumed;
                        continue;
                    }

                    var centerDistSq = Vector2.DistanceSquared(track.LastPosXZ, ArenaCenterXZ);
                    if (centerDistSq > OuterRetireDistSq
                        || (centerDistSq > OuterHeadingRetireDistSq
                            && Vector2.Dot(track.LastPosXZ - ArenaCenterXZ, track.VelocityXZ) > 0f))
                    {
                        track.State = OrbState.Consumed;
                    }
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            for (var i = 0; i < _trackCount; i++)
            {
                ref readonly var track = ref _tracks[i];
                if (track.State is not (OrbState.Activated or OrbState.Moving))
                    continue;
                if (nowSec - track.LastSeenSec > 0.5f)
                    continue;

                var pos = track.LastPosXZ;
                var vel = track.VelocityXZ;
                var baseId = AidSweetheartTouch ^ unchecked((uint)track.EntityId);
                var isLaunched = track.State == OrbState.Moving || (nowSec - track.ActivatedSec >= LaunchDelaySec);

                if (isLaunched)
                {
                    var movingCircle = HazardSpec.Circle(
                        pos,
                        OrbRadiusYalms,
                        nowSec,
                        nowSec + MoveHorizonSec,
                        HazardCertainty.DeterministicStatic,
                        track.EntityId,
                        baseId,
                        dangerWeight: 1.5f,
                        actionId: AidSweetheartTouch) with
                    {
                        IsMovingOrRotating = true,
                        LinearVelocity = vel,
                        MotionRefSec = nowSec
                    };
                    sink.SubmitHazard(in movingCircle);

                    var capsule = new HazardSpec
                    {
                        Id = baseId ^ 0x4000_0000u,
                        ActionId = AidSweetheartTouch,
                        Shape = HazardShape.Capsule,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = pos,
                        SecondaryXZ = pos + (vel * SweepHorizonSec),
                        Param1 = OrbRadiusYalms,
                        OwnerEntityId = track.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = nowSec + CapsuleLeadStartSec,
                        EndSec = nowSec + SweepHorizonSec,
                        DangerWeight = 1.2f
                    };
                    sink.SubmitHazard(in capsule);
                }
                else
                {
                    var remainDelay = MathF.Max(0f, LaunchDelaySec - (nowSec - track.ActivatedSec));
                    sink.SubmitHazard(HazardSpec.Circle(
                        pos,
                        OrbRadiusYalms,
                        nowSec,
                        nowSec + remainDelay + 0.5f,
                        HazardCertainty.DeterministicStatic,
                        track.EntityId,
                        baseId,
                        dangerWeight: 1.2f,
                        actionId: AidSweetheartTouch));

                    var capsule = new HazardSpec
                    {
                        Id = baseId ^ 0x4000_0000u,
                        ActionId = AidSweetheartTouch,
                        Shape = HazardShape.Capsule,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = pos,
                        SecondaryXZ = pos + (vel * SweepHorizonSec),
                        Param1 = OrbRadiusYalms,
                        OwnerEntityId = track.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = nowSec + MathF.Max(CapsuleLeadStartSec, remainDelay),
                        EndSec = nowSec + remainDelay + SweepHorizonSec,
                        DangerWeight = 1.0f
                    };
                    sink.SubmitHazard(in capsule);
                }
            }
        }

        private int FindTrackIndex(ulong entityId)
        {
            for (var i = 0; i < _trackCount; i++)
            {
                if (_tracks[i].EntityId == entityId)
                    return i;
            }
            return -1;
        }

        private void RemoveByEntity(ulong entityId)
        {
            if (entityId == 0UL)
                return;
            var idx = FindTrackIndex(entityId);
            if (idx >= 0)
                RemoveAt(idx);
        }

        private void RemoveAt(int index)
        {
            var remaining = _trackCount - index - 1;
            if (remaining > 0)
                Array.Copy(_tracks, index + 1, _tracks, index, remaining);
            _tracks[--_trackCount] = default;
        }
    }
}
