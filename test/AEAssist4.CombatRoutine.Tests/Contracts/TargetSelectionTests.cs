using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 目标选择法则本身：纯帧操作、确定性、不回退。宿主与包用的是同一份实现，
// 所以这里钉的就是"界面上说的规则"与"代码里的规则"是同一件事。
public sealed class TargetSelectionTests
{
    private const ulong Current = 9;
    private const ulong Listed = 7;
    private const ulong Unlisted = 8;

    // 倒计时：只认当前选中目标，其余敌对一律拒绝（这一条是用户报的那个问题的本体）。
    [Fact]
    public void CountdownAdmitsOnlyTheCurrentTarget()
    {
        var frame = Frame(Entities(Entity(Current), Entity(Listed)), countdownMs: 4_000, current: Current);

        Assert.Equal(TargetSelectionPhase.Countdown, TargetSelection.PhaseOf(frame));
        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(frame, Current));
        Assert.Equal(TargetAdmission.NotCurrentTarget, TargetSelection.Admit(frame, Listed));
    }

    // 倒计时里当前目标可能还没被标成敌对（训练假人的形状），这条不许要求 IsHostile。
    [Fact]
    public void CountdownAdmitsANonHostileCurrentTarget()
    {
        var frame = Frame(Entities(Entity(Current, CombatEntityCategory.Friendly, hostile: false)), countdownMs: 4_000, current: Current);

        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(frame, Current));
    }

    // 队友永远不是合法攻击目标，即使玩家正指着他。
    [Fact]
    public void CountdownRejectsAPartyMemberCurrentTarget()
    {
        var frame = Frame(Entities(Entity(Current, CombatEntityCategory.PartyMember, hostile: false)), countdownMs: 4_000, current: Current);

        Assert.Equal(TargetAdmission.NotHostile, TargetSelection.Admit(frame, Current));
    }

    // 常规接战：列表成员放行，当前目标即使不在列表里也放行，列表外的非当前敌对拒绝。
    [Fact]
    public void DefaultAdmitsListMembersAndTheCurrentTarget()
    {
        var frame = Frame(Entities(Entity(Current), Entity(Listed), Entity(Unlisted)), current: Current, enemyList: EnemyList((Listed, 10)));

        Assert.Equal(TargetSelectionPhase.Default, TargetSelection.PhaseOf(frame));
        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(frame, Current));
        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(frame, Listed));
        Assert.Equal(TargetAdmission.NotListed, TargetSelection.Admit(frame, Unlisted));
    }

    // 列表外、非当前、又不敌对（友好 NPC）：拒绝，且理由是 NotHostile 不是 NotListed。
    [Fact]
    public void DefaultRejectsFriendlyTargetsBeforeListMembership()
    {
        var frame = Frame(Entities(Entity(Current), Entity(Unlisted, CombatEntityCategory.Friendly, hostile: false)), current: Current, enemyList: EnemyList((Unlisted, 10)));

        Assert.Equal(TargetAdmission.NotHostile, TargetSelection.Admit(frame, Unlisted));
    }

    // 来源不支持敌对列表时不构成限制：退化为既有的"可选中 + 存活 + 敌对"。
    [Fact]
    public void UnavailableEnemyListDoesNotRestrictHostileTargets()
    {
        var frame = Frame(Entities(Entity(Current), Entity(Unlisted)), current: Current);

        Assert.False(frame.EnemyList.IsAvailable);
        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(frame, Unlisted));
    }

    // 基础事实先于倒计时/常规规则，且顺序固定：缺失 → 死亡 → 不可选中 → 刚被挡。
    [Fact]
    public void BrokenTargetFactsAreRejectedBeforePhaseRules()
    {
        var frame = Frame(
            Entities(Entity(Current), Entity(Listed, dead: true), Entity(Unlisted, targetable: false)),
            current: Current,
            enemyList: EnemyList((Listed, 10)),
            blocked: [new BlockedTarget(Current, 2_000)]);

        Assert.Equal(TargetAdmission.Missing, TargetSelection.Admit(frame, 123));
        Assert.Equal(TargetAdmission.Dead, TargetSelection.Admit(frame, Listed));
        Assert.Equal(TargetAdmission.NotTargetable, TargetSelection.Admit(frame, Unlisted));
        Assert.Equal(TargetAdmission.Blocked, TargetSelection.Admit(frame, Current));
    }

    // 过期的视线记忆不再拦人；时间基准是帧头的采样时刻。
    [Fact]
    public void ExpiredBlockedTargetIsAdmittedAgain()
    {
        var frame = Frame(Entities(Entity(Current)), current: Current, blocked: [new BlockedTarget(Current, 500)]);

        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(frame, Current));
    }

    // Collect 的顺序：当前目标 → 列表（仇恨降序、ObjectId 升序决胜）。与列表存储顺序无关。
    [Fact]
    public void CollectOrdersCurrentTargetThenEnmityWithObjectIdTieBreak()
    {
        var frame = Frame(Entities(Entity(Current), Entity(3), Entity(4), Entity(5)), current: Current, enemyList: EnemyList((5, 10), (4, 30), (3, 30)));

        Span<ulong> collected = stackalloc ulong[8];
        var count = TargetSelection.Collect(frame, collected);

        Assert.Equal(4, count);
        Assert.Equal(new ulong[] { Current, 3, 4, 5 }, collected[..count].ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvincibleTargetsRemainAvailableForUtilityButNotDamage(bool listed)
    {
        var frame = Frame(
            Entities(Entity(Current) with { IsInvincible = true }, Entity(Listed) with { IsInvincible = true }, Entity(Unlisted)),
            current: Current,
            enemyList: listed ? EnemyList((Current, 30), (Listed, 20), (Unlisted, 10)) : null);

        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(frame, Current));
        Span<ulong> collected = stackalloc ulong[1];
        Assert.Equal(1, TargetSelection.Collect(frame, collected));
        Assert.Equal(Unlisted, collected[0]);
    }

    // 列表顺序被打乱不改变结果：裁决由显式排序决定。
    [Fact]
    public void CollectIsIndependentOfEnemyListStorageOrder()
    {
        var entities = Entities(Entity(3), Entity(4), Entity(5));
        var first = Frame(entities, enemyList: EnemyList((5, 10), (3, 30), (4, 30)));
        var second = Frame(entities, enemyList: EnemyList((4, 30), (5, 10), (3, 30)));

        Span<ulong> a = stackalloc ulong[8];
        Span<ulong> b = stackalloc ulong[8];
        var countA = TargetSelection.Collect(first, a);
        var countB = TargetSelection.Collect(second, b);

        Assert.Equal(countA, countB);
        Assert.Equal(a[..countA].ToArray(), b[..countB].ToArray());
        Assert.Equal(new ulong[] { 3, 4, 5 }, a[..countA].ToArray());
    }

    // 倒计时只收集当前目标，且没有当前目标时返回空（不回退到列表里的任何一个）。
    [Fact]
    public void CollectInCountdownWritesOnlyTheCurrentTargetAndNeverFallsBack()
    {
        var withCurrent = Frame(Entities(Entity(Current), Entity(Listed)), countdownMs: 4_000, current: Current, enemyList: EnemyList((Listed, 10)));
        var withoutCurrent = Frame(Entities(Entity(Listed)), countdownMs: 4_000, enemyList: EnemyList((Listed, 10)));

        Span<ulong> collected = stackalloc ulong[8];
        Assert.Equal(1, TargetSelection.Collect(withCurrent, collected));
        Assert.Equal(Current, collected[0]);
        Assert.Equal(0, TargetSelection.Collect(withoutCurrent, collected));
    }

    // 同时是当前目标又是列表成员时只出现一次；写满即止。
    [Fact]
    public void CollectDeduplicatesAndStopsAtCapacity()
    {
        var frame = Frame(
            Entities(Entity(Current), Entity(Listed), Entity(Unlisted)),
            current: Current,
            enemyList: EnemyList((Current, 30), (Listed, 20), (Unlisted, 10)));

        Span<ulong> collected = stackalloc ulong[2];
        Assert.Equal(2, TargetSelection.Collect(frame, collected));
        Assert.Equal(new ulong[] { Current, Listed }, collected.ToArray());
    }

    // 列表来源不支持时，退化顺序是 ObjectId 升序（与实体表存储顺序无关）。
    [Fact]
    public void CollectWithoutEnemyListUsesObjectIdOrder()
    {
        var frame = Frame(Entities(Entity(5), Entity(3), Entity(4)));

        Span<ulong> collected = stackalloc ulong[8];
        var count = TargetSelection.Collect(frame, collected);

        Assert.Equal(new ulong[] { 3, 4, 5 }, collected[..count].ToArray());
    }

    // PvP 没有仇恨列表（UIState.Hater 为空但分区可用）：非当前敌方玩家应放行且按 ObjectId 升序收集。
    [Fact]
    public void PvpAdmitsAndCollectsHostilePlayersEvenWhenAvailableEnemyListIsEmpty()
    {
        var frame = Frame(
            Entities(
                Entity(5, isPlayerCharacter: true),
                Entity(Current, isPlayerCharacter: true),
                Entity(3, isPlayerCharacter: true)),
            current: Current,
            enemyList: EnemyList(),
            isPvp: true);

        Assert.True(frame.EnemyList.IsAvailable);
        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(frame, Current));
        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(frame, 3));
        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(frame, 5));

        Span<ulong> collected = stackalloc ulong[8];
        var count = TargetSelection.Collect(frame, collected);
        Assert.Equal(new ulong[] { Current, 3, 5 }, collected[..count].ToArray());
    }

    // PvP 下友好玩家（如大战场同联盟友军或围观玩家），即使当前正选中也不允许作为敌对目标。
    [Fact]
    public void PvpRejectsFriendlyAndAlliancePlayersEvenAsCurrentTarget()
    {
        var frame = Frame(
            Entities(
                Entity(Current, CombatEntityCategory.Friendly, hostile: false, isPlayerCharacter: true),
                Entity(Unlisted, CombatEntityCategory.Friendly, hostile: false, isPlayerCharacter: true)),
            current: Current,
            enemyList: EnemyList(),
            isPvp: true);

        Assert.Equal(TargetAdmission.NotHostile, TargetSelection.Admit(frame, Current));
        Assert.Equal(TargetAdmission.NotHostile, TargetSelection.Admit(frame, Unlisted));
    }

    // PvE 回归守卫：PvE 中存在可用的空敌对列表时，非当前敌对目标仍应被 NotListed 拒绝。
    [Fact]
    public void PveEmptyAvailableEnemyListStillRejectsUnlistedHostiles()
    {
        var frame = Frame(
            Entities(Entity(Current), Entity(Unlisted)),
            current: Current,
            enemyList: EnemyList(),
            isPvp: false);

        Assert.Equal(TargetAdmission.Admitted, TargetSelection.Admit(frame, Current));
        Assert.Equal(TargetAdmission.NotListed, TargetSelection.Admit(frame, Unlisted));
    }

    // ── 夹具 ────────────────────────────────────────────────────────

    private static CombatFrame Frame(
        ReadOnlyMemory<EntitySnapshot> entities,
        long? countdownMs = null,
        ulong? current = null,
        EnemyListSnapshot? enemyList = null,
        BlockedTarget[]? blocked = null,
        long frameTimeMs = 1_000,
        bool? isPvp = null)
        => new()
        {
            Header = new(frameTimeMs, 1, 1),
            CurrentTarget = new(current),
            Entities = entities,
            Encounter = default(EncounterSnapshot) with { CountdownRemainingMs = countdownMs, IsPvp = isPvp },
            EnemyList = enemyList ?? new EnemyListSnapshot(Availability.Unavailable, default),
            BlockedTargets = blocked ?? []
        };

    private static ReadOnlyMemory<EntitySnapshot> Entities(params EntitySnapshot[] entities) => entities;

    private static EntitySnapshot Entity(
        ulong objectId,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool targetable = true,
        bool hostile = true,
        bool dead = false,
        bool? isPlayerCharacter = null)
        => new(objectId, 100, category, default, 1, 0, null, null, null, null,
            targetable, hostile, dead, null, null, null, null, null, null)
        {
            IsPlayerCharacter = isPlayerCharacter
        };

    private static EnemyListSnapshot EnemyList(params (ulong ObjectId, int Enmity)[] entries)
    {
        var list = new EnemyListEntry[entries.Length];
        for (var index = 0; index < entries.Length; index++)
            list[index] = new EnemyListEntry(entries[index].ObjectId, entries[index].Enmity);
        return new EnemyListSnapshot(Availability.Available, list);
    }
}
