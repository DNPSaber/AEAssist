using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay;

/// <summary>Collects samples and deferred actor lifecycle transitions.</summary>
public static partial class ReplayInputLoader
{
    private sealed class ObjectIdAllocator
    {
        private uint _playerSeq;
        private uint _bossSeq;
        private uint _helperSeq;
        private uint _eventObjSeq;
        private uint _otherSeq;

        public ulong Next(ReplayEntityKind kind) => kind switch
        {
            ReplayEntityKind.Player => 0x1000_0000UL + (++_playerSeq),
            ReplayEntityKind.Boss => 0x4000_0000UL + (++_bossSeq),
            ReplayEntityKind.Helper => 0x4100_0000UL + (++_helperSeq),
            ReplayEntityKind.EventObj => 0x5000_0000UL + (++_eventObjSeq),
            _ => 0x6000_0000UL + (++_otherSeq),
        };
    }

    private sealed class ActorTrackBuilder
    {
        public long ActorId { get; init; }
        public ulong ObjectId { get; init; }
        public uint DataId { get; set; }
        public uint RenderFlags { get; set; }
        public uint BattleNpcNameId { get; set; }
        public string Name { get; set; } = string.Empty;
        public ReplayEntityKind Kind { get; set; }
        public bool IsLazyStub { get; set; }
        public JobId JobId { get; set; }
        public JobRole Role { get; set; }
        public PartyPosition PartyPosition { get; set; }
        public float HitboxRadiusYalms { get; set; }
        public uint MaxHp { get; set; }
        public uint? RecordedMaxHp { get; set; }
        public bool InitialTargetable { get; set; }
        public bool IsFriendlyNpc { get; set; }
        public bool TookPlayerDamage { get; set; }
        public bool DealtDamageToPlayer { get; set; }
        public bool CastHostileAtPlayer { get; set; }
        public bool ReceivedPlayerHealOrBuff { get; set; }
        public bool TookNpcDamage { get; set; }
        public bool HasExplicitAugmentTargetability { get; set; }
        public long SpawnAtMs { get; set; }
        public bool PresentAtStart { get; set; }
        public long? DespawnAtMs { get; set; }
        public long? DeathAtMs { get; set; }
        public long? FirstTargetabilityUpdateMs { get; private set; }
        public bool FirstTargetabilityUpdateValue { get; private set; }
        public long? FirstCombatActionMs { get; private set; }
        public long? FirstObservedMs { get; private set; }
        public long? LastObservedMs { get; private set; }
        private bool? _lastTargetable;
        private long _lastWaypointAtMs = long.MinValue;
        public float LastFacing { get; private set; }
        public bool LastTargetable { get => _lastTargetable ?? InitialTargetable; set => _lastTargetable = value; }
        public List<ReplayActorWaypoint> Waypoints { get; } = [];

        public void RecordObserved(long atMs)
        {
            if (!FirstObservedMs.HasValue || atMs < FirstObservedMs.Value)
                FirstObservedMs = atMs;
            if (!LastObservedMs.HasValue || atMs > LastObservedMs.Value)
                LastObservedMs = atMs;
        }

        public void RecordTargetabilityUpdate(long atMs, bool isTargetable)
        {
            RecordObserved(atMs);
            if (FirstTargetabilityUpdateMs.HasValue)
                return;
            FirstTargetabilityUpdateMs = atMs;
            FirstTargetabilityUpdateValue = isTargetable;
        }

        public void RecordCombatAction(long atMs)
        {
            RecordObserved(atMs);
            if (!FirstCombatActionMs.HasValue || atMs < FirstCombatActionMs.Value)
                FirstCombatActionMs = atMs;
        }

        /// <summary>
        /// 对于未标记为开场存在的 Helper/EventObj，若首次观测时间晚于 2s，
        /// 则将 SpawnAtMs 推迟到首次观测前 1s，避免未生成实体在 t=0 停留在 (0,0)。
        /// </summary>
        public void ApplyDeferredSpawn()
        {
            if (Kind is not (ReplayEntityKind.Helper or ReplayEntityKind.EventObj)
                || PresentAtStart
                || HasExplicitAugmentTargetability
                || SpawnAtMs > 0L
                || FirstObservedMs is not { } firstObsMs
                || firstObsMs <= 2_000L)
            {
                return;
            }

            SpawnAtMs = Math.Max(0L, firstObsMs - 1_000L);
        }

        public bool TryGetLatestWaypointAtOrBefore(long atMs, out ReplayActorWaypoint result)
        {
            var found = false;
            var bestAtMs = long.MinValue;
            result = default;
            for (var i = 0; i < Waypoints.Count; i++)
            {
                var wp = Waypoints[i];
                if (wp.AtMs <= atMs && (!found || wp.AtMs >= bestAtMs))
                {
                    found = true;
                    bestAtMs = wp.AtMs;
                    result = wp;
                }
            }
            return found;
        }

        /// <summary>
        /// 若非玩家 Boss/Helper 首次 targetabilityupdate 为可选中且晚于 5s，且此前无 begincast/cast/damage 事件，
        /// 则将其初始状态及该时刻之前的轨迹点修正为不可选中（避免 P2–P5 Boss 在 P1 被误选）。
        /// </summary>
        public void ApplyDeferredTargetability()
        {
            if (Kind is not (ReplayEntityKind.Boss or ReplayEntityKind.Helper)
                || HasExplicitAugmentTargetability
                || FirstTargetabilityUpdateMs is not { } firstTuMs
                || firstTuMs <= 5_000L
                || !FirstTargetabilityUpdateValue)
            {
                return;
            }

            if (FirstCombatActionMs is { } firstActMs && firstActMs < firstTuMs)
                return;

            InitialTargetable = false;
            Waypoints.Sort(static (a, b) => a.AtMs.CompareTo(b.AtMs));
            for (var i = 0; i < Waypoints.Count; i++)
            {
                if (Waypoints[i].AtMs < firstTuMs)
                    Waypoints[i] = Waypoints[i] with { IsTargetable = false };
            }

            if (Waypoints.Count > 0 && Waypoints[0].AtMs >= firstTuMs)
            {
                var earliest = Waypoints[0];
                Waypoints.Insert(0, new ReplayActorWaypoint(
                    Math.Max(0L, firstTuMs - 1L),
                    earliest.X,
                    earliest.Z,
                    earliest.FacingRad,
                    IsTargetable: false));
            }
        }

        public void AddWaypoint(ReplayActorWaypoint wp)
        {
            RecordObserved(wp.AtMs);
            if (wp.AtMs >= _lastWaypointAtMs)
            {
                _lastWaypointAtMs = wp.AtMs;
                LastFacing = wp.FacingRad;
                LastTargetable = wp.IsTargetable;
            }

            if (Waypoints.Count > 0 && Waypoints[^1].AtMs == wp.AtMs)
                Waypoints[^1] = MergeWaypoint(Waypoints[^1], wp);
            else
                Waypoints.Add(wp);
        }

        private static ReplayActorWaypoint MergeWaypoint(ReplayActorWaypoint existing, ReplayActorWaypoint incoming)
            => incoming with
            {
                CurrentHp = incoming.CurrentHp ?? existing.CurrentHp,
                RenderFlags = incoming.RenderFlags != 0u ? incoming.RenderFlags : existing.RenderFlags,
                BattleNpcNameId = incoming.BattleNpcNameId != 0u ? incoming.BattleNpcNameId : existing.BattleNpcNameId,
            };

        public ReplayActorTrack Build()
        {
            Waypoints.Sort(static (a, b) => a.AtMs.CompareTo(b.AtMs));

            ReplayActorWaypoint[] merged;
            if (Waypoints.Count <= 1)
            {
                merged = Waypoints.ToArray();
            }
            else
            {
                var compact = new List<ReplayActorWaypoint>(Waypoints.Count) { Waypoints[0] };
                for (var i = 1; i < Waypoints.Count; i++)
                {
                    var wp = Waypoints[i];
                    if (compact[^1].AtMs == wp.AtMs)
                        compact[^1] = MergeWaypoint(compact[^1], wp);
                    else
                        compact.Add(wp);
                }
                merged = compact.ToArray();
            }

            return new ReplayActorTrack
            {
                ActorId = ActorId,
                ObjectId = ObjectId,
                DataId = DataId,
                RenderFlags = RenderFlags,
                BattleNpcNameId = BattleNpcNameId,
                Name = Name,
                Kind = Kind,
                JobId = JobId,
                Role = Role,
                PartyPosition = PartyPosition,
                HitboxRadiusYalms = HitboxRadiusYalms,
                MaxHp = MaxHp,
                RecordedMaxHp = RecordedMaxHp,
                InitialTargetable = InitialTargetable,
                IsFriendlyNpc = IsFriendlyNpc,
                SpawnAtMs = SpawnAtMs,
                PresentAtStart = PresentAtStart,
                DespawnAtMs = DespawnAtMs,
                DeathAtMs = DeathAtMs,
                Waypoints = merged,
            };
        }
    }
}
