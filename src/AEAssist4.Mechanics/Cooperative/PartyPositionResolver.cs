using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>用户显式小队标位覆盖表。</summary>
public sealed class PartyPositionOverrideTable
{
    /// <summary>按成员实体 ObjectId 显式锁定队内站位。</summary>
    public Dictionary<ulong, PartyPosition> ExplicitRosterByEntityId { get; } = [];
    /// <summary>按小队槽位（1..8）显式锁定队内站位。</summary>
    public Dictionary<byte, PartyPosition> ExplicitRosterBySlot { get; } = [];
    /// <summary>清空全部覆盖项。</summary>
    public void Clear() { ExplicitRosterByEntityId.Clear(); ExplicitRosterBySlot.Clear(); }
}

/// <summary>8 人无碰撞双射小队名册成员条目。</summary>
public readonly struct PartyRosterEntry
{
    /// <summary>实体 ObjectId。</summary>
    public ulong EntityId { get; init; }
    /// <summary>确定性站位标记（MT..D4）。</summary>
    public PartyPosition PartyPosition { get; init; }
    /// <summary>战斗职能。</summary>
    public JobRole Role { get; init; }
    /// <summary>职业 ID。</summary>
    public JobId? JobId { get; init; }
    /// <summary>来源 1-based 小队槽位。</summary>
    public byte Slot { get; init; }
    /// <summary>是否为本机玩家。</summary>
    public bool IsSelf { get; init; }
}

/// <summary>8 名成员内联缓冲。</summary>
[InlineArray(8)]
public struct PartyRosterEntryBuffer8 { private PartyRosterEntry _element0; }

/// <summary>按 PartyPosition 索引的实体 ID 内联表。</summary>
[InlineArray(9)]
public struct PartyPositionEntityMap9 { private ulong _element0; }

/// <summary>全队最多 8 人的无碰撞双射站位快照。</summary>
public readonly struct PartyRosterSnapshot
{
    /// <summary>最大人数。</summary>
    public const int MaxPartySize = 8;
    private readonly PartyRosterEntryBuffer8 _entries;
    private readonly PartyPositionEntityMap9 _entityByPosition;

    internal PartyRosterSnapshot(PartyRosterEntryBuffer8 entries, PartyPositionEntityMap9 entityByPosition,
        int count, ulong selfEntityId, PartyPosition selfPosition, PartyPositionMask assignedMask, bool isCollisionFree)
    {
        _entries = entries; _entityByPosition = entityByPosition; Count = count;
        SelfEntityId = selfEntityId; SelfPosition = selfPosition;
        AssignedPositionMask = assignedMask; IsCollisionFree = isCollisionFree;
    }

    /// <summary>有效成员数。</summary>
    public int Count { get; }
    /// <summary>本机实体 ObjectId。</summary>
    public ulong SelfEntityId { get; }
    /// <summary>本机解析站位。</summary>
    public PartyPosition SelfPosition { get; }
    /// <summary>已分配站位掩码。</summary>
    public PartyPositionMask AssignedPositionMask { get; }
    /// <summary>是否严格无碰撞双射。</summary>
    public bool IsCollisionFree { get; }

    /// <summary>按索引读取条目。</summary>
    public PartyRosterEntry GetEntry(int index) => (uint)index < (uint)Count ? _entries[index] : default;

    /// <summary>按实体 ObjectId 查询站位。</summary>
    public PartyPosition GetPosition(ulong entityId) => TryGetPosition(entityId, out var pos) ? pos : PartyPosition.None;

    /// <summary>尝试按实体 ObjectId 查询站位。</summary>
    public bool TryGetPosition(ulong entityId, out PartyPosition position)
    {
        if (entityId != 0UL)
        {
            for (var i = 0; i < Count; i++)
            {
                if (_entries[i].EntityId == entityId)
                {
                    position = _entries[i].PartyPosition;
                    return position != PartyPosition.None;
                }
            }
        }
        position = PartyPosition.None;
        return false;
    }

    /// <summary>按站位标记 O(1) 反向查询实体 ID。</summary>
    public bool TryGetEntityId(PartyPosition position, out ulong entityId)
    {
        var idx = (int)position;
        if (position is >= PartyPosition.MT and <= PartyPosition.D4 && (uint)idx < 9u && _entityByPosition[idx] != 0UL)
        {
            entityId = _entityByPosition[idx];
            return true;
        }
        entityId = 0UL;
        return false;
    }
}

/// <summary>全队 8 人确定性无碰撞双射站位解析器（零堆分配）。</summary>
public sealed class PartyPositionResolver
{
    private struct MemberDraft
    {
        public ulong EntityId; public JobId? JobId; public JobRole Role; public byte Slot;
        public bool IsSelf; public PartyPosition PreResolvedPosition; public PartyPosition AssignedPosition; public int JobSortRank;
    }
    [InlineArray(8)] private struct MemberDraftBuffer8 { private MemberDraft _element0; }
    [InlineArray(8)] private struct IntBuffer8 { private int _element0; }

    private static ReadOnlySpan<PartyPosition> TankPrimary => [PartyPosition.MT, PartyPosition.ST];
    private static ReadOnlySpan<PartyPosition> HealerPrimary => [PartyPosition.H1, PartyPosition.H2];
    private static ReadOnlySpan<PartyPosition> MeleePrimary => [PartyPosition.D1, PartyPosition.D2];
    private static ReadOnlySpan<PartyPosition> RangedPrimary => [PartyPosition.D3];
    private static ReadOnlySpan<PartyPosition> CasterPrimary => [PartyPosition.D4];
    private static ReadOnlySpan<PartyPosition> RangedOverflow => [PartyPosition.D3, PartyPosition.D4, PartyPosition.D2, PartyPosition.D1];
    private static ReadOnlySpan<PartyPosition> CasterOverflow => [PartyPosition.D4, PartyPosition.D3, PartyPosition.D2, PartyPosition.D1];
    private static ReadOnlySpan<PartyPosition> MeleeOverflow => [PartyPosition.D1, PartyPosition.D2, PartyPosition.D3, PartyPosition.D4];
    private static ReadOnlySpan<PartyPosition> TankOverflow => [PartyPosition.MT, PartyPosition.ST, PartyPosition.D1, PartyPosition.D2, PartyPosition.D3, PartyPosition.D4, PartyPosition.H1, PartyPosition.H2];
    private static ReadOnlySpan<PartyPosition> HealerOverflow => [PartyPosition.H1, PartyPosition.H2, PartyPosition.D4, PartyPosition.D3, PartyPosition.D2, PartyPosition.D1, PartyPosition.ST, PartyPosition.MT];
    private static ReadOnlySpan<PartyPosition> AllOrdered => [PartyPosition.MT, PartyPosition.ST, PartyPosition.H1, PartyPosition.H2, PartyPosition.D1, PartyPosition.D2, PartyPosition.D3, PartyPosition.D4];

    /// <summary>解析全队 8 人无碰撞确定性站位名册。</summary>
    public PartyRosterSnapshot Resolve(in CombatFrame frame, PartyPositionOverrideTable? overrides = null) =>
        ResolveDeterministic(in frame, overrides);

    /// <summary>无状态静态入口。</summary>
    public static PartyRosterSnapshot ResolveDeterministic(in CombatFrame frame, PartyPositionOverrideTable? overrides = null)
    {
        var drafts = default(MemberDraftBuffer8);
        var count = CollectUniqueMembers(in frame, ref drafts);
        if (count == 0) return default;

        for (var i = 1; i < count; i++)
        {
            var key = drafts[i]; var j = i - 1;
            while (j >= 0 && drafts[j].EntityId > key.EntityId) { drafts[j + 1] = drafts[j]; j--; }
            drafts[j + 1] = key;
        }

        var usedMask = PartyPositionMask.None;
        if (overrides is { ExplicitRosterByEntityId.Count: > 0 })
            for (var i = 0; i < count; i++)
                if (overrides.ExplicitRosterByEntityId.TryGetValue(drafts[i].EntityId, out var p)) TryAssign(ref drafts[i], p, ref usedMask);
        if (overrides is { ExplicitRosterBySlot.Count: > 0 })
            for (var i = 0; i < count; i++)
                if (drafts[i].AssignedPosition == PartyPosition.None && drafts[i].Slot > 0 && overrides.ExplicitRosterBySlot.TryGetValue(drafts[i].Slot, out var p)) TryAssign(ref drafts[i], p, ref usedMask);
        if (frame.Player.PartyPosition != PartyPosition.None)
            for (var i = 0; i < count; i++)
                if (drafts[i].IsSelf) { TryAssign(ref drafts[i], frame.Player.PartyPosition, ref usedMask); break; }
        for (var i = 0; i < count; i++)
            if (drafts[i].AssignedPosition == PartyPosition.None && drafts[i].PreResolvedPosition != PartyPosition.None) TryAssign(ref drafts[i], drafts[i].PreResolvedPosition, ref usedMask);

        AssignRoleBucket(ref drafts, count, JobRole.Tank, TankPrimary, ref usedMask);
        AssignRoleBucket(ref drafts, count, JobRole.Healer, HealerPrimary, ref usedMask);
        AssignRoleBucket(ref drafts, count, JobRole.MeleeDps, MeleePrimary, ref usedMask);
        AssignRoleBucket(ref drafts, count, JobRole.RangedDps, RangedPrimary, ref usedMask);
        AssignRoleBucket(ref drafts, count, JobRole.MagicDps, CasterPrimary, ref usedMask);
        AssignRoleBucket(ref drafts, count, JobRole.RangedDps, RangedOverflow, ref usedMask);
        AssignRoleBucket(ref drafts, count, JobRole.MagicDps, CasterOverflow, ref usedMask);
        AssignRoleBucket(ref drafts, count, JobRole.MeleeDps, MeleeOverflow, ref usedMask);
        AssignRoleBucket(ref drafts, count, JobRole.Tank, TankOverflow, ref usedMask);
        AssignRoleBucket(ref drafts, count, JobRole.Healer, HealerOverflow, ref usedMask);
        AssignRemaining(ref drafts, count, AllOrdered, ref usedMask);

        for (var i = 1; i < count; i++)
        {
            var key = drafts[i]; var j = i - 1;
            while (j >= 0 && ComparePos(in drafts[j], in key) > 0) { drafts[j + 1] = drafts[j]; j--; }
            drafts[j + 1] = key;
        }

        var entries = default(PartyRosterEntryBuffer8);
        var entityByPos = default(PartyPositionEntityMap9);
        var selfPos = PartyPosition.None;
        var seen = PartyPositionMask.None;
        var collisionFree = true;
        for (var i = 0; i < count; i++)
        {
            ref readonly var d = ref drafts[i];
            var m = d.AssignedPosition.ToMask();
            if (m == PartyPositionMask.None || (seen & m) != PartyPositionMask.None) collisionFree = false;
            else seen |= m;
            if (d.AssignedPosition is >= PartyPosition.MT and <= PartyPosition.D4) entityByPos[(int)d.AssignedPosition] = d.EntityId;
            if (d.IsSelf) selfPos = d.AssignedPosition;
            entries[i] = new PartyRosterEntry { EntityId = d.EntityId, PartyPosition = d.AssignedPosition, Role = d.Role, JobId = d.JobId, Slot = d.Slot, IsSelf = d.IsSelf };
        }
        return new PartyRosterSnapshot(entries, entityByPos, count, frame.Player.ObjectId, selfPos, seen, collisionFree);
    }

    /// <summary>推导职业职能。</summary>
    public static JobRole InferRole(JobId? jobId, JobRole? declaredRole)
    {
        if (declaredRole is { } r && r != JobRole.None) return r;
        if (jobId is not { } id) return JobRole.None;
        return id switch
        {
            JobId.Gladiator or JobId.Paladin or JobId.Marauder or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker => JobRole.Tank,
            JobId.Conjurer or JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage => JobRole.Healer,
            JobId.Pugilist or JobId.Monk or JobId.Lancer or JobId.Dragoon or JobId.Rogue or JobId.Ninja or JobId.Samurai or JobId.Reaper or JobId.Viper => JobRole.MeleeDps,
            JobId.Archer or JobId.Bard or JobId.Machinist or JobId.Dancer => JobRole.RangedDps,
            JobId.Thaumaturge or JobId.BlackMage or JobId.Arcanist or JobId.Summoner or JobId.RedMage or JobId.BlueMage or JobId.Pictomancer => JobRole.MagicDps,
            _ => JobRole.None
        };
    }

    /// <summary>跨客户端一致的职业排序权重。</summary>
    public static int GetJobSortRank(JobId? jobId, JobRole role) => jobId is { } id
        ? id switch
        {
            JobId.Warrior or JobId.Marauder => 10, JobId.DarkKnight => 11, JobId.Gunbreaker => 12, JobId.Paladin or JobId.Gladiator => 13,
            JobId.WhiteMage or JobId.Conjurer => 20, JobId.Astrologian => 21, JobId.Scholar => 22, JobId.Sage => 23,
            JobId.Samurai => 30, JobId.Monk or JobId.Pugilist => 31, JobId.Reaper => 32, JobId.Viper => 33, JobId.Dragoon or JobId.Lancer => 34, JobId.Ninja or JobId.Rogue => 35,
            JobId.Bard or JobId.Archer => 40, JobId.Machinist => 41, JobId.Dancer => 42,
            JobId.BlackMage or JobId.Thaumaturge => 50, JobId.Pictomancer => 51, JobId.Summoner or JobId.Arcanist => 52, JobId.RedMage => 53, JobId.BlueMage => 54,
            _ => 90 + ((int)id & 0xFF)
        }
        : role switch { JobRole.Tank => 19, JobRole.Healer => 29, JobRole.MeleeDps => 39, JobRole.RangedDps => 49, JobRole.MagicDps => 59, _ => 999 };

    private static int CollectUniqueMembers(in CombatFrame frame, ref MemberDraftBuffer8 drafts)
    {
        var count = 0;
        if (frame.Player.ObjectId != 0UL)
        {
            var r = InferRole(frame.Player.JobId, frame.Player.Role);
            drafts[count++] = new MemberDraft { EntityId = frame.Player.ObjectId, JobId = frame.Player.JobId, Role = r, Slot = 1, IsSelf = true, JobSortRank = GetJobSortRank(frame.Player.JobId, r) };
        }
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var pm = ref party[i];
            if (pm.ObjectId == 0UL) continue;
            var existingIdx = -1;
            for (var j = 0; j < count; j++) if (drafts[j].EntityId == pm.ObjectId) { existingIdx = j; break; }
            if (existingIdx >= 0)
            {
                ref var ex = ref drafts[existingIdx];
                if (pm.Slot > 0) ex.Slot = pm.Slot;
                if (!ex.JobId.HasValue && pm.JobId.HasValue) ex.JobId = pm.JobId;
                if (ex.Role == JobRole.None) ex.Role = InferRole(ex.JobId, pm.Role);
                ex.JobSortRank = GetJobSortRank(ex.JobId, ex.Role);
                if (ex.PreResolvedPosition == PartyPosition.None && pm.ResolvedPartyPosition != PartyPosition.None) ex.PreResolvedPosition = pm.ResolvedPartyPosition;
                continue;
            }
            if (count >= PartyRosterSnapshot.MaxPartySize) break;
            var role = InferRole(pm.JobId, pm.Role);
            drafts[count++] = new MemberDraft { EntityId = pm.ObjectId, JobId = pm.JobId, Role = role, Slot = pm.Slot, PreResolvedPosition = pm.ResolvedPartyPosition, JobSortRank = GetJobSortRank(pm.JobId, role) };
        }
        return count;
    }

    private static int ComparePos(in MemberDraft a, in MemberDraft b)
    {
        var cmp = (a.AssignedPosition == PartyPosition.None ? 99 : (int)a.AssignedPosition).CompareTo(b.AssignedPosition == PartyPosition.None ? 99 : (int)b.AssignedPosition);
        return cmp != 0 ? cmp : a.EntityId.CompareTo(b.EntityId);
    }

    private static void TryAssign(ref MemberDraft d, PartyPosition pos, ref PartyPositionMask used)
    {
        if (d.AssignedPosition != PartyPosition.None || pos is < PartyPosition.MT or > PartyPosition.D4) return;
        var mask = pos.ToMask();
        if ((used & mask) != PartyPositionMask.None) return;
        d.AssignedPosition = pos;
        used |= mask;
    }

    private static void AssignRoleBucket(ref MemberDraftBuffer8 drafts, int count, JobRole role, ReadOnlySpan<PartyPosition> candidates, ref PartyPositionMask used)
    {
        var indices = default(IntBuffer8); var n = 0;
        for (var i = 0; i < count; i++)
            if (drafts[i].AssignedPosition == PartyPosition.None && drafts[i].Role == role) indices[n++] = i;
        if (n == 0) return;
        SortAndAssign(ref drafts, ref indices, n, candidates, ref used);
    }

    private static void AssignRemaining(ref MemberDraftBuffer8 drafts, int count, ReadOnlySpan<PartyPosition> candidates, ref PartyPositionMask used)
    {
        var indices = default(IntBuffer8); var n = 0;
        for (var i = 0; i < count; i++)
            if (drafts[i].AssignedPosition == PartyPosition.None) indices[n++] = i;
        if (n == 0) return;
        SortAndAssign(ref drafts, ref indices, n, candidates, ref used);
    }

    private static void SortAndAssign(ref MemberDraftBuffer8 drafts, ref IntBuffer8 indices, int n, ReadOnlySpan<PartyPosition> candidates, ref PartyPositionMask used)
    {
        for (var i = 1; i < n; i++)
        {
            var ki = indices[i]; var kr = drafts[ki].JobSortRank; var kid = drafts[ki].EntityId; var j = i - 1;
            while (j >= 0 && (drafts[indices[j]].JobSortRank > kr || (drafts[indices[j]].JobSortRank == kr && drafts[indices[j]].EntityId > kid)))
            {
                indices[j + 1] = indices[j]; j--;
            }
            indices[j + 1] = ki;
        }
        var cur = 0;
        for (var c = 0; c < n; c++)
        {
            while (cur < candidates.Length && (used & candidates[cur].ToMask()) != PartyPositionMask.None) cur++;
            if (cur >= candidates.Length) break;
            TryAssign(ref drafts[indices[c]], candidates[cur++], ref used);
        }
    }
}
