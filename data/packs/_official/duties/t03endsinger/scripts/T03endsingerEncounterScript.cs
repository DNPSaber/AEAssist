using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03endsinger;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 796 for duty 't03endsinger' (Territory 997).
/// </summary>
public sealed class T03endsingerEncounterScript : EcsEncounterModule
{
    public const string Key = "t03endsinger";
    public const uint MapTerritoryId = 997u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T03endsingerEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Trial/T03Endsinger/T03Endsinger.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x34F3u, 10, isBoss: true);
        // Real AoE hazards are registered as explicit SimpleAoeComponents in RegisterComponents.
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26207u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26208u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26209u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27481u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26156u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26618u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26187u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26242u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26203u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26206u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponents aligned with CN Lumina cast durations and targetArea origins (ta=false -> SourceActor).
        ActivatePersistentComponent(new SimpleAoeComponent(this, 24142u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26199u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 9.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26619u, HazardShape.Rect, 40f, 14f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26182u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26188u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26174u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26175u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26179u, HazardShape.Rect, 40f, 6.5f, 40f, AoeOriginSource.CastLocation, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26180u, HazardShape.Rect, 40f, 7f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26164u, HazardShape.Rect, 80f, 11f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26158u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 7.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26171u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2.0f));

        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26205u, 6f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26197u, 6f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26190u, 6f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 26195u, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new KnockbackComponent(this, 27754u, 13f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new EkstasisExpandingPoolsComponent(this));
    }

    /// <summary>
    /// Tracks Ekstasis (26181 -> 26182 -> 26183 -> 26184) 5-head expanding dark-water pools.
    /// After the five 6y landing circles (26182), five head actors (0x34F5 / 13557) fire 26183,
    /// gain status 2056, and ~4.55s later their helpers pulse uncast 26184 (14 ticks, ~1.07s cadence)
    /// while AreaOfInfluenceUp (1749) grows from 1 to 11 stacks (up to 13y around center + four 8.5y diagonals).
    /// Emits the full 13y max radius up front so the solver and 2D radar guide directly to a cardinal safe edge.
    /// </summary>
    private sealed class EkstasisExpandingPoolsComponent : EncounterComponent
    {
        private const uint AidEkstasis = 26181u;
        private const uint AidEkstasisSpawn = 26183u;
        private const uint AidEkstasisExpand = 26184u;
        private const uint SidAreaOfInfluenceUp = 1749u;
        private const uint SidHeadActive = 2056u;
        private const uint HeadDataId = 13557u;

        private static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
        private const float ArenaMaxDistSq = 25f * 25f;
        private const float MatchToleranceSq = 1.5f * 1.5f;
        private const float MaxPoolRadiusYalms = 13.0f;
        private const float SpawnToFirstTickSec = 4.5f;
        private const float SpawnToExpireSec = 19.5f;
        private const float ActiveFromFirstTickSec = 15.5f;
        private const float ActiveFromStack1Sec = 14.5f;
        private const float MinTickGapSec = 0.5f;
        private const float StatusLoseMinAgeSec = 10.0f;
        private const float PoolDangerWeight = 5.0f;
        private const byte MaxPoolTicks = 14;
        private const byte MaxStacks = 11;
        private const int MaxEntries = 8;

        private struct PoolEntry
        {
            public ulong HeadEntityId;
            public ulong HelperEntityId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public float FirstActiveSec;
            public float LastTickSec;
            public byte TickCount;
            public byte Stacks;
            public bool IsActive;
        }

        private readonly PoolEntry[] _entries = new PoolEntry[MaxEntries];
        private int _count;

        public EkstasisExpandingPoolsComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidEkstasis);
            sink.RegisterOwnedActionId(AidEkstasisSpawn);
            sink.RegisterOwnedActionId(AidEkstasisExpand);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidEkstasisSpawn)
            {
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                if (!IsInsideArenaVicinity(origin))
                    return;

                var idx = FindEntry(caster.EntityId, origin);
                if (idx >= 0)
                {
                    ref var e = ref _entries[idx];
                    e.HeadEntityId = caster.EntityId;
                    e.HelperEntityId = 0UL;
                    e.OriginXZ = origin;
                    e.StartSec = nowSec + SpawnToFirstTickSec;
                    e.EndSec = nowSec + SpawnToExpireSec;
                    e.FirstActiveSec = 0f;
                    e.LastTickSec = float.NegativeInfinity;
                    e.TickCount = 0;
                    e.Stacks = 0;
                    e.IsActive = false;
                    return;
                }

                if (_count < MaxEntries)
                {
                    _entries[_count++] = new PoolEntry
                    {
                        HeadEntityId = caster.EntityId,
                        OriginXZ = origin,
                        StartSec = nowSec + SpawnToFirstTickSec,
                        EndSec = nowSec + SpawnToExpireSec,
                        LastTickSec = float.NegativeInfinity
                    };
                }
                return;
            }

            if (cast.ActionId != AidEkstasisExpand)
                return;

            var expandOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var expandIdx = FindEntry(caster.EntityId, expandOrigin);
            if (expandIdx < 0)
            {
                if (!IsInsideArenaVicinity(expandOrigin) || _count >= MaxEntries)
                    return;

                expandIdx = _count++;
                _entries[expandIdx] = new PoolEntry
                {
                    HelperEntityId = caster.EntityId,
                    OriginXZ = expandOrigin,
                    StartSec = nowSec + 3.0f,
                    EndSec = nowSec + ActiveFromFirstTickSec,
                    FirstActiveSec = nowSec,
                    LastTickSec = float.NegativeInfinity,
                    IsActive = true
                };
            }

            ref var entry = ref _entries[expandIdx];
            entry.HelperEntityId = caster.EntityId;
            if (!entry.IsActive)
            {
                entry.IsActive = true;
                entry.FirstActiveSec = nowSec;
                entry.EndSec = nowSec + ActiveFromFirstTickSec;
            }
            if (entry.Stacks >= MaxStacks && entry.StartSec > nowSec)
                entry.StartSec = nowSec;

            if (entry.TickCount == 0 || nowSec - entry.LastTickSec > MinTickGapSec)
            {
                entry.TickCount++;
                entry.LastTickSec = nowSec;
            }

            if (entry.TickCount >= MaxPoolTicks)
                RemoveAt(expandIdx);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer || actor.PartySlot >= 0)
                return;

            if (status.StatusId == SidHeadActive && actor.DataId == HeadDataId)
            {
                var headIdx = FindEntry(actor.EntityId, actor.PosXZ);
                if (headIdx >= 0)
                    _entries[headIdx].HeadEntityId = actor.EntityId;
                return;
            }

            if (status.StatusId != SidAreaOfInfluenceUp)
                return;

            var stacks = status.ExtraParam > 0 ? status.ExtraParam : (ushort)status.Stacks;
            var idx = FindEntry(actor.EntityId, actor.PosXZ);
            if (idx < 0)
            {
                if (!IsInsideArenaVicinity(actor.PosXZ) || _count >= MaxEntries)
                    return;

                var clampedStacks = Math.Min(stacks, (ushort)MaxStacks);
                var leadSec = Math.Clamp((MaxStacks - clampedStacks) * 0.5f, 0f, 3.0f);
                idx = _count++;
                _entries[idx] = new PoolEntry
                {
                    HelperEntityId = actor.EntityId,
                    OriginXZ = actor.PosXZ,
                    StartSec = nowSec + leadSec,
                    EndSec = nowSec + ActiveFromStack1Sec,
                    FirstActiveSec = nowSec,
                    LastTickSec = float.NegativeInfinity,
                    IsActive = true
                };
            }

            ref var e = ref _entries[idx];
            e.HelperEntityId = actor.EntityId;
            if (!e.IsActive)
            {
                e.IsActive = true;
                e.FirstActiveSec = nowSec;
            }
            if (e.Stacks == 0 && stacks <= 1)
                e.EndSec = nowSec + ActiveFromStack1Sec;
            if (stacks > e.Stacks)
                e.Stacks = (byte)Math.Min(stacks, (ushort)MaxStacks);
            if (e.Stacks >= MaxStacks && e.StartSec > nowSec)
                e.StartSec = nowSec;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer || actor.PartySlot >= 0)
                return;

            if (status.StatusId == SidHeadActive && actor.DataId == HeadDataId)
            {
                var headIdx = FindEntry(actor.EntityId, actor.PosXZ);
                if (headIdx >= 0)
                    RemoveAt(headIdx);
                return;
            }

            if (status.StatusId != SidAreaOfInfluenceUp)
                return;

            var idx = FindEntry(actor.EntityId, actor.PosXZ);
            if (idx < 0)
                return;

            ref readonly var e = ref _entries[idx];
            if (e.IsActive && (e.TickCount >= MaxPoolTicks - 2 || nowSec >= e.FirstActiveSec + StatusLoseMinAgeSec))
                RemoveAt(idx);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var startSec = MathF.Max(world.NowSec, e.StartSec);
                var endSec = MathF.Max(e.EndSec, world.NowSec + 0.5f);
                var qx = unchecked((uint)(int)MathF.Round(e.OriginXZ.X * 10f));
                var qz = unchecked((uint)(int)MathF.Round(e.OriginXZ.Y * 10f));
                var id = AidEkstasisExpand ^ (qx * 73856093u) ^ (qz * 19349663u);

                var hazard = HazardSpec.Circle(
                    e.OriginXZ,
                    MaxPoolRadiusYalms,
                    startSec,
                    endSec,
                    id: id,
                    dangerWeight: PoolDangerWeight,
                    actionId: AidEkstasisExpand);
                sink.SubmitHazard(in hazard);
            }
        }

        private static bool IsInsideArenaVicinity(Vector2 pos) =>
            Vector2.DistanceSquared(pos, ArenaCenterXZ) <= ArenaMaxDistSq;

        private int FindEntry(ulong entityId, Vector2 pos)
        {
            if (entityId != 0UL)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].HeadEntityId == entityId || _entries[i].HelperEntityId == entityId)
                        return i;
                }
            }

            if (pos != Vector2.Zero)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_entries[i].OriginXZ, pos) <= MatchToleranceSq)
                        return i;
                }
            }

            return -1;
        }

        private void RemoveAt(int idx)
        {
            _count--;
            if (idx < _count)
                _entries[idx] = _entries[_count];
            _entries[_count] = default;
        }
    }
}
