using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>单次治疗、减伤或覆盖计算所需的存活队员纯值快照。</summary>
public readonly record struct HealerAlly(ulong Id, int Hp, JobRole? Role, Vector3? Position, float HitboxRadius = 0f)
{
    /// <summary>将该队友转为动作提交目标（本地玩家自身返回 <see cref="ActionTarget.Self"/>）。</summary>
    public ActionTarget Target(ICombatFrame frame) =>
        Id == frame.Player.ObjectId ? ActionTarget.Self : ActionTarget.ForObjectId(Id);
}

/// <summary>
/// 治疗职业共用的单帧零分配小队快照：按距离、可选中与视线黑名单筛选存活队友，
/// 并基于 13 字段帧身份缓存复用缓冲区，统一提供最低血量、行尸走肉/死而不僵过滤与范围伤员统计。
/// </summary>
public sealed class HealerPartySnapshot(float healRange = 30f)
{
    private const long NeverMs = long.MinValue;

    private readonly float _healRange = healRange;
    private HealerAlly[] _allies = new HealerAlly[8];
    private int _count;
    private ulong _playerObjectId;
    private Vector3? _playerPosition;
    private long _cachedSampledAtMs = NeverMs;
    private ulong _cachedRuntimeSessionId;
    private long _cachedSamplerGeneration;
    private float? _cachedPlayerHitboxRadius;
    private uint? _cachedPlayerHp;
    private uint? _cachedPlayerMaxHp;
    private bool? _cachedPlayerDead;
    private JobRole? _cachedPlayerRole;
    private ReadOnlyMemory<PartyMemberSnapshot> _cachedParty;
    private ReadOnlyMemory<StatusSnapshot> _cachedStatuses;
    private ReadOnlyMemory<BlockedTarget> _cachedBlockedTargets;

    /// <summary>当前帧可达且存活的本地玩家与小队成员切片。</summary>
    public ReadOnlySpan<HealerAlly> Allies => _allies.AsSpan(0, _count);

    /// <summary>本地玩家自身快照（存活且具有有效 ObjectId 时非空）。</summary>
    public HealerAlly? Self { get; private set; }

    /// <summary>所有可达存活成员中的血量百分比最低者（含行尸走肉与死而不僵）。</summary>
    public HealerAlly? Lowest { get; private set; }

    /// <summary>排除「行尸走肉」与「死而不僵」后的最低血量成员。</summary>
    public HealerAlly? LowestWithoutLivingDead { get; private set; }

    /// <summary>仅排除待触发「行尸走肉」（保留急需奶满的「死而不僵」）的最低血量成员。</summary>
    public HealerAlly? LowestExcludingOnlyLivingDead { get; private set; }

    /// <summary>排除待触发「行尸走肉」后的最低血量坦克成员。</summary>
    public HealerAlly? LowestTank { get; private set; }

    /// <summary>处于「死而不僵」且剩余时间最短（并列取最低血量）的成员。</summary>
    public HealerAlly? WalkingDead { get; private set; }

    /// <summary>处于需抬至满血的「宣告死亡」（1769）且剩余时间最短（并列取最低血量）的成员。</summary>
    public HealerAlly? DoomHealToFull { get; private set; }

    /// <summary>排除 14 个免抢奶状态（剩余超过 1.5s 且无满血死宣）后的最低血量成员。</summary>
    public HealerAlly? LowestExcludingNoHeal { get; private set; }

    /// <summary>作废当前帧缓存（保留已分配数组容量）。</summary>
    public void Invalidate()
    {
        _cachedSampledAtMs = NeverMs;
        _cachedPlayerHitboxRadius = null;
        _cachedParty = default;
        _cachedStatuses = default;
        _cachedBlockedTargets = default;
    }

    /// <summary>按 13 字段帧身份按需刷新小队成员快照；同帧重复调用直接零分配返回。</summary>
    public void Refresh(ICombatFrame frame)
    {
        if (IsCachedFor(frame))
            return;

        _count = 0;
        _playerObjectId = frame.Player.ObjectId;
        _playerPosition = frame.Player.PositionYalms;
        Self = null;
        Lowest = null;
        LowestWithoutLivingDead = null;
        LowestExcludingOnlyLivingDead = null;
        LowestTank = null;
        WalkingDead = null;
        DoomHealToFull = null;
        LowestExcludingNoHeal = null;
        var bestWalkingDeadRemain = long.MaxValue;
        var bestDoomRemain = long.MaxValue;
        const long noHealSkipThresholdMs = 1_500;

        if (ReadSelf(frame) is { } self)
        {
            Self = self;
            AddAlly(in self);
            Lowest = self;

            var hasWalkingDead = HealerStatusQuery.HasWalkingDead(frame, self.Id, out var selfWdRemain);
            var isLivingDead = !hasWalkingDead && HealerStatusQuery.HasLivingDead(frame, self.Id);
            var hasDoom = HealerStatusQuery.HasHealToFullDoom(frame, self.Id, out var selfDoomRemain);
            var hasNoHeal = HealerStatusQuery.HasNoHealStatus(frame, self.Id, out var selfNoHealRemain);
            if (hasWalkingDead)
            {
                WalkingDead = self;
                bestWalkingDeadRemain = selfWdRemain;
            }
            else if (!isLivingDead)
            {
                LowestWithoutLivingDead = self;
            }

            if (hasDoom)
            {
                DoomHealToFull = self;
                bestDoomRemain = selfDoomRemain;
            }

            if (hasDoom || !(hasNoHeal && selfNoHealRemain > noHealSkipThresholdMs))
                LowestExcludingNoHeal = self;

            if (!isLivingDead)
            {
                LowestExcludingOnlyLivingDead = self;
                if (self.Role == JobRole.Tank)
                    LowestTank = self;
            }
        }

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (!TryRead(frame, member, out var ally, _healRange))
                continue;

            AddAlly(in ally);
            if (Lowest is not { } previous || ally.Hp < previous.Hp)
                Lowest = ally;

            var hasWalkingDead = HealerStatusQuery.HasWalkingDead(frame, ally.Id, out var wdRemain);
            var isLivingDead = !hasWalkingDead && HealerStatusQuery.HasLivingDead(frame, ally.Id);
            var hasDoom = HealerStatusQuery.HasHealToFullDoom(frame, ally.Id, out var doomRemain);
            var hasNoHeal = HealerStatusQuery.HasNoHealStatus(frame, ally.Id, out var noHealRemain);
            if (hasWalkingDead)
            {
                if (WalkingDead is not { } prevWd
                    || wdRemain < bestWalkingDeadRemain
                    || (wdRemain == bestWalkingDeadRemain && ally.Hp < prevWd.Hp))
                {
                    WalkingDead = ally;
                    bestWalkingDeadRemain = wdRemain;
                }
            }
            else if (!isLivingDead)
            {
                if (LowestWithoutLivingDead is not { } prevNormal || ally.Hp < prevNormal.Hp)
                    LowestWithoutLivingDead = ally;
            }

            if (hasDoom)
            {
                if (DoomHealToFull is not { } prevDoom
                    || doomRemain < bestDoomRemain
                    || (doomRemain == bestDoomRemain && ally.Hp < prevDoom.Hp))
                {
                    DoomHealToFull = ally;
                    bestDoomRemain = doomRemain;
                }
            }

            if (hasDoom || !(hasNoHeal && noHealRemain > noHealSkipThresholdMs))
            {
                if (LowestExcludingNoHeal is not { } prevEligible || ally.Hp < prevEligible.Hp)
                    LowestExcludingNoHeal = ally;
            }

            if (!isLivingDead)
            {
                if (LowestExcludingOnlyLivingDead is not { } prevEx || ally.Hp < prevEx.Hp)
                    LowestExcludingOnlyLivingDead = ally;

                if (ally.Role == JobRole.Tank && (LowestTank is not { } prevTank || ally.Hp < prevTank.Hp))
                    LowestTank = ally;
            }
        }

        _cachedSampledAtMs = frame.Header.SampledAtMs;
        _cachedRuntimeSessionId = frame.Header.RuntimeSessionId;
        _cachedSamplerGeneration = frame.Header.SamplerGeneration;
        _cachedPlayerHitboxRadius = frame.Player.HitboxRadiusYalms;
        _cachedPlayerHp = frame.Player.CurrentHp;
        _cachedPlayerMaxHp = frame.Player.MaxHp;
        _cachedPlayerDead = frame.Player.IsDead;
        _cachedPlayerRole = frame.Player.Role;
        _cachedParty = frame.Party;
        _cachedStatuses = frame.Statuses;
        _cachedBlockedTargets = frame.BlockedTargets;
    }

    /// <summary>统计以本地玩家为中心、半径 <paramref name="radius"/> 内血量百分比不高于 <paramref name="hp"/> 的成员数。</summary>
    public int HurtNearPlayer(float radius, int hp) =>
        HurtAround(_playerPosition, radius, hp, _playerObjectId);

    /// <summary>统计以指定坐标及中心对象为中心、半径 <paramref name="radius"/> 内血量百分比不高于 <paramref name="hp"/> 的成员数。</summary>
    public int HurtAround(Vector3? position, float radius, int hp, ulong centerObjectId)
    {
        var count = 0;
        for (var i = 0; i < _count; i++)
        {
            if (Covered(_allies[i], position, centerObjectId, radius, hp))
                count++;
        }

        return count;
    }

    /// <summary>在可达队员中选出满足 <paramref name="minimumHits"/> 且覆盖伤员最多的中心队员。</summary>
    public HealerAlly? BestCenter(float radius, int hp, int minimumHits)
    {
        HealerAlly? best = null;
        var hits = minimumHits - 1;
        for (var i = 0; i < _count; i++)
        {
            ref readonly var ally = ref _allies[i];
            if (ally.Position is not { } position || !Geometry.IsFinite(position))
                continue;

            var count = HurtAround(position, radius, hp, ally.Id);
            if (count > hits)
            {
                hits = count;
                best = ally;
            }
        }

        return best;
    }

    /// <summary>读取存活的本地玩家自身快照。</summary>
    public static HealerAlly? ReadSelf(ICombatFrame frame) =>
        frame.Player is { IsDead: false, ObjectId: not 0 } player && FrameQuery.HpPercent(player) is { } hp
            ? new(player.ObjectId, hp, player.Role, player.PositionYalms, ReadHitboxRadius(player.HitboxRadiusYalms))
            : null;

    /// <summary>尝试将可达的存活小队成员读取为 <see cref="HealerAlly"/>。</summary>
    public static bool TryRead(ICombatFrame frame, in PartyMemberSnapshot member, out HealerAlly ally, float healRange = 30f)
    {
        ally = default;
        if (!InReach(frame, member, healRange) || FrameQuery.HpPercent(member) is not { } hp)
            return false;

        ally = new(member.ObjectId, hp, member.Role, member.PositionYalms, ReadHitboxRadius(member.HitboxRadiusYalms));
        return true;
    }

    /// <summary>检查小队成员是否存活、可选中、在治疗射程内且未被视线阻挡。</summary>
    public static bool InReach(ICombatFrame frame, in PartyMemberSnapshot member, float healRange = 30f) =>
        PartyQuery.IsAllyReachable(frame, member, healRange);

    /// <summary>判断队员是否受伤达标并位于指定圆域覆盖范围内。</summary>
    public static bool Covered(in HealerAlly ally, Vector3? center, ulong centerObjectId, float radius, int hp) =>
        ally.Hp <= hp
        && (ally.Id == centerObjectId
            || (center is { } origin
                && ally.Position is { } position
                && new AoeCircle(origin, radius).Distance(position) - ally.HitboxRadius <= 0));

    private static float ReadHitboxRadius(float? radius) =>
        radius is { } value && float.IsFinite(value) && value > 0f ? value : 0f;

    private bool IsCachedFor(ICombatFrame frame) =>
        _cachedSampledAtMs == frame.Header.SampledAtMs
        && _cachedRuntimeSessionId == frame.Header.RuntimeSessionId
        && _cachedSamplerGeneration == frame.Header.SamplerGeneration
        && _cachedPlayerHitboxRadius == frame.Player.HitboxRadiusYalms
        && _playerObjectId == frame.Player.ObjectId
        && _playerPosition == frame.Player.PositionYalms
        && _cachedPlayerHp == frame.Player.CurrentHp
        && _cachedPlayerMaxHp == frame.Player.MaxHp
        && _cachedPlayerDead == frame.Player.IsDead
        && _cachedPlayerRole == frame.Player.Role
        && _cachedParty.Equals(frame.Party)
        && _cachedStatuses.Equals(frame.Statuses)
        && _cachedBlockedTargets.Equals(frame.BlockedTargets);

    private void AddAlly(in HealerAlly ally)
    {
        if (_count == _allies.Length)
            Array.Resize(ref _allies, _allies.Length * 2);
        _allies[_count++] = ally;
    }
}
