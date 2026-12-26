using AEAssist4.CombatRoutine.Contracts;

using Xunit;
using C = AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Tests;

// 帧查询纯函数：可用性与冷却窗口判定、有没有可攻击目标、读条剩余。
public sealed class FrameQueryTests
{

    [Fact]
    public void ActionReadyReturnsTrueWhenAvailableUnlockedUsable()
    {
        var state = new C.ActionStateSnapshot(new("test"), C.Availability.Available, 1, 42, true, true, null, null, null, null, null, null, null, null, null, ActionTargetCompatibility.Any);
        var frame = FrameWithActions([state]);
        Assert.True(FrameQuery.ActionReady(frame, new ActionCatalogKey("test")));
    }

    [Fact]
    public void ActionReadyReturnsFalseWhenNotUsable()
    {
        var state = new C.ActionStateSnapshot(new("test"), C.Availability.Available, 1, 42, true, false, null, null, null, null, null, null, null, null, null, ActionTargetCompatibility.Any);
        var frame = FrameWithActions([state]);
        Assert.False(FrameQuery.ActionReady(frame, new ActionCatalogKey("test")));
    }

    [Fact]
    public void ActionReadySoonReturnsTrueWhenCooldownWithinWindow()
    {
        var state = new C.ActionStateSnapshot(new("test"), C.Availability.Available, 1, 42, true, true, null, 500, null, null, null, null, null, null, null, ActionTargetCompatibility.Any);
        var frame = FrameWithActions([state]);
        Assert.True(FrameQuery.ActionReadySoon(frame, new ActionCatalogKey("test"), 1000));
    }

    [Fact]
    public void ActionReadySoonReturnsFalseWhenCooldownOutsideWindow()
    {
        var state = new C.ActionStateSnapshot(new("test"), C.Availability.Available, 1, 42, true, true, null, 5000, null, null, null, null, null, null, null, ActionTargetCompatibility.Any);
        var frame = FrameWithActions([state]);
        Assert.False(FrameQuery.ActionReadySoon(frame, new ActionCatalogKey("test"), 1000));
    }

    [Theory]
    [InlineData(true, true, true, false)]   // 已死亡
    [InlineData(false, true, false, false)] // 不可选中
    [InlineData(true, false, false, false)] // 非敌对
    [InlineData(true, true, null, false)]   // 死亡状态未知
    [InlineData(true, true, false, true)]   // 存活可攻击敌对目标
    public void HasAttackableTarget(bool targetable, bool hostile, bool? dead, bool expected)
    {
        var entity = new C.EntitySnapshot(1, 1, 0, null, null, null, null, null, null, null, targetable, hostile, dead, null, null, null, null, null, null);
        var frame = FrameWithEntities([entity]);
        Assert.Equal(expected, FrameQuery.HasAttackableTarget(frame));
    }

    // 读条剩余：没在读条报 null，而不是报 0——0 会被作者读成"读条刚好走到头"。
    [Fact]
    public void CastRemainingIsNullWhenNotCastingAndPresentWhenCasting()
    {
        var idle = default(C.CombatFrame) with { Player = new C.PlayerSnapshot(1, JobId.Bard, 100, null, null, null, null, null, null, false, false, null, null) };
        Assert.Null(FrameQuery.PlayerCastRemainingMs(idle));

        var casting = idle with { Player = idle.Player with { IsCasting = true, CastActionId = 42, CastRemainingMs = 1_200 } };
        Assert.Equal(1_200, FrameQuery.PlayerCastRemainingMs(casting));
    }

    [Fact]
    public void EntityCastRemainingDrivesTheInterruptWindow()
    {
        var entity = new C.EntitySnapshot(7, 1, CombatEntityCategory.Hostile, null, null, null, null, null, 42, 800, null, null, null, null, null, null, null, null, null);
        var frame = FrameWithEntities([entity]);
        Assert.Equal(800, FrameQuery.CastRemainingMs(frame, 7));
        Assert.Null(FrameQuery.CastRemainingMs(frame, 8));
    }

    [Theory]
    [InlineData(4.9f, false)]
    [InlineData(5f, true)]
    [InlineData(5.1f, true)]
    public void DistantCastUsesThreeDimensionalDistanceToCasterHitbox(float centerDistance, bool expected)
    {
        var caster = CastingEntity() with { PositionYalms = new(0, centerDistance, 0) };
        var frame = FrameWithEntities([caster]) with
        {
            Player = default(PlayerSnapshot) with { PositionYalms = new(0, 0, 0), HitboxRadiusYalms = 10f },
        };

        Assert.Equal(expected ? 800L : (long?)null, frame.GetDistantCastRemainingMs(1, 42, 4f));
    }

    [Fact]
    public void DistantCastRequiresOneMatchingActiveCaster()
    {
        var caster = CastingEntity();
        var frame = FrameWithEntities([caster]) with { Player = default(PlayerSnapshot) with { PositionYalms = new(0, 0, 0) } };

        Assert.Null(frame.GetDistantCastRemainingMs(2, 42, 4f));
        Assert.Null(frame.GetDistantCastRemainingMs(1, 43, 4f));
        Assert.Null(frame.GetDistantCastRemainingMs(0, 42, 4f));
        Assert.Null(frame.GetDistantCastRemainingMs(1, 0, 4f));
        Assert.Null(frame.GetDistantCastRemainingMs(1, 42, -1f));
        Assert.Null(frame.GetDistantCastRemainingMs(1, 42, float.NaN));

        var invalidCasters = new[]
        {
            caster with { IsDead = true },
            caster with { IsCasting = false },
            caster with { IsCasting = null },
            caster with { CastRemainingMs = null },
            caster with { CastRemainingMs = 0 },
            caster with { PositionYalms = null },
            caster with { PositionYalms = new(float.PositiveInfinity, 0, 0) },
            caster with { HitboxRadiusYalms = null },
            caster with { HitboxRadiusYalms = -1f },
            caster with { HitboxRadiusYalms = float.NaN },
        };

        foreach (var invalid in invalidCasters)
            Assert.Null((frame with { Entities = new[] { invalid } }).GetDistantCastRemainingMs(1, 42, 4f));

        var ambiguous = frame with { Entities = new[] { caster, caster with { ObjectId = 8, PositionYalms = new(0, 1, 0) } } };
        Assert.Null(ambiguous.GetDistantCastRemainingMs(1, 42, 4f));

        var unknownPlayer = frame with { Player = frame.Player with { PositionYalms = null } };
        Assert.Null(unknownPlayer.GetDistantCastRemainingMs(1, 42, 4f));
        var invalidPlayer = frame with { Player = frame.Player with { PositionYalms = new(float.NaN, 0, 0) } };
        Assert.Null(invalidPlayer.GetDistantCastRemainingMs(1, 42, 4f));
    }

    private static EntitySnapshot CastingEntity()
        => new()
        {
            ObjectId = 7, DataId = 1, PositionYalms = new(0, 5, 0), HitboxRadiusYalms = 1f,
            IsCasting = true, CastActionId = 42, CastRemainingMs = 800,
            IsTargetable = false, IsHostile = false,
        };

    [Fact]
    public void ActionBlockedByNamesTheFirstReasonInsteadOfJustUnusable()
    {
        var frame = FrameWithActions([State(usable: false, offCooldown: false, resource: true)]);
        Assert.Equal(ActionBlockReason.OnCooldown, FrameQuery.ActionBlockedBy(frame, new ActionCatalogKey("test")));

        frame = FrameWithActions([State(usable: false, offCooldown: true, resource: false)]);
        Assert.Equal(ActionBlockReason.InsufficientResource, FrameQuery.ActionBlockedBy(frame, new ActionCatalogKey("test")));

        frame = FrameWithActions([State(usable: true, offCooldown: true, resource: true)]);
        Assert.Equal(ActionBlockReason.None, FrameQuery.ActionBlockedBy(frame, new ActionCatalogKey("test")));

        Assert.Equal(ActionBlockReason.NotDeclared, FrameQuery.ActionBlockedBy(default(C.CombatFrame), new ActionCatalogKey("missing")));
    }

    [Fact]
    public void CurrentTargetIsDummyIsUnknownRatherThanFalseWhenNotSampled()
    {
        var dummy = new C.EntitySnapshot(1, 1, 0, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, IsDummy: true);
        Assert.True(FrameQuery.CurrentTargetIsDummy(FrameWithEntities([dummy])));
        // 实体存在但这一项读不到 → null，不能报 false。
        Assert.Null(FrameQuery.CurrentTargetIsDummy(FrameWithEntities([new C.EntitySnapshot(1, 1, 0, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null)])));
    }

    // ── 派生量 helper：从帧里已有的字段算得出来，所以不占 ABI 字段，也不该让每个 ACR 各写一遍 ──

    [Fact]
    public void HpPercentIsRoundedDownAndReportsNullWhenMaxIsUnusable()
    {
        // 1/3 报 33（向下取整），不是 33.33；满血报 100。
        Assert.Equal(33, FrameQuery.HpPercent(new C.PlayerSnapshot(1, null, null, null, null, 1, 3, null, null)));
        Assert.Equal(100, FrameQuery.HpPercent(new C.PartyMemberSnapshot(1, 2, null, null, 3, 3, null, null, false)));
        Assert.Equal(50, FrameQuery.HpPercent(Entity(currentHp: 1, maxHp: 2)));
    }

    [Fact]
    public void HpPercentReportsNullRatherThanZeroWhenItCannotBeComputed()
    {
        // 0 会被读成"濒死"，所以读不到就报 null（作者据此跳过这个目标），而不是给一个默认值。
        Assert.Null(FrameQuery.HpPercent(new C.PlayerSnapshot(1, null, null, null, null, 0, 0, null, null)));
        Assert.Null(FrameQuery.HpPercent(new C.PlayerSnapshot(1, null, null, null, null, null, 100, null, null)));
        Assert.Null(FrameQuery.HpPercent(new C.PartyMemberSnapshot(1, 2, null, null, 5, 0, null, null, false)));
    }

    [Fact]
    public void MpPercentFollowsTheSameRules()
    {
        Assert.Equal(25, FrameQuery.MpPercent(new C.PlayerSnapshot(1, null, null, null, null, null, null, 1, 4)));
        Assert.Null(FrameQuery.MpPercent(Entity(currentMp: 9)));
    }

    [Fact]
    public void HitboxDistanceSubtractsBothHitboxesAndFloorsAtZero()
    {
        var player = new C.PlayerSnapshot(1, null, null, new(0f, 0f, 0f), null, null, null, null, null) { HitboxRadiusYalms = 0.5f };
        // 中心距 5，扣掉 0.5 + 1.5 → 3。
        var far = new C.PartyMemberSnapshot(1, 2, null, null, null, null, null, null, false) { PositionYalms = new(3f, 0f, 4f), HitboxRadiusYalms = 1.5f };
        Assert.Equal(3f, FrameQuery.HitboxDistanceYalms(player, far));

        // 叠在一起时是 0，不是什么"负数距离"。
        var overlapping = new C.PartyMemberSnapshot(2, 3, null, null, null, null, null, null, false) { PositionYalms = new(0.1f, 0f, 0f), HitboxRadiusYalms = 2f };
        Assert.Equal(0f, FrameQuery.HitboxDistanceYalms(player, overlapping));
    }

    [Fact]
    public void HitboxDistanceReportsNullWhenPositionIsMissing()
    {
        var player = new C.PlayerSnapshot(1, null, null, null, null, null, null, null, null);
        var member = new C.PartyMemberSnapshot(1, 2, null, null, null, null, null, null, false) { PositionYalms = new(3f, 0f, 4f) };
        Assert.Null(FrameQuery.HitboxDistanceYalms(player, member));
    }

    [Fact]
    public void TryPartyEntityFindsTheEntityBehindAMember()
    {
        var member = new C.PartyMemberSnapshot(1, 7, null, null, null, null, null, null, false);
        var entity = Entity(objectId: 7, dataId: 100);
        Assert.True(FrameQuery.TryPartyEntity(FrameWith([member], [entity]), member, out var found));
        Assert.Equal(100u, found.DataId);

        // ObjectId 为 0 的成员不该匹配到任何东西。
        Assert.False(FrameQuery.TryPartyEntity(FrameWith([member], [entity]), new C.PartyMemberSnapshot(1, 0, null, null, null, null, null, null, false), out _));
    }

    [Fact]
    public void HasDispellableDebuffOnlyCountsKnownDispellableStatuses()
    {
        // CanDispel 是游戏表给的事实：true 算数，false 与"读不到（null）"都不算数。
        var frame = FrameWith([], [], [
            new C.StatusSnapshot(7, 100, 1, 5_000, 1) { CanDispel = true },
            new C.StatusSnapshot(7, 101, 1, 5_000, 1) { CanDispel = false },
            new C.StatusSnapshot(8, 102, 1, 5_000, 1) { CanDispel = null }
        ]);
        Assert.True(FrameQuery.HasDispellableDebuff(frame, 7));
        Assert.False(FrameQuery.HasDispellableDebuff(frame, 8));
        Assert.False(FrameQuery.HasDispellableDebuff(frame, 9));
        Assert.False(FrameQuery.HasDispellableDebuff(frame, 0));
    }

    [Fact]
    public void InvincibleTargetRemainsVisibleToMechanicsButDoesNotCountForDamage()
    {
        var boss = Entity() with
        {
            PositionYalms = new(0, 0, 0),
            HitboxRadiusYalms = 1f,
            IsTargetable = true,
            IsHostile = true,
            IsDead = false,
            IsInvincible = true
        };
        var add = boss with { ObjectId = 2, IsInvincible = false, PositionYalms = new(3, 0, 0) };
        var frame = FrameWithEntities([boss, add]);
        var circle = new AoeCircle(new(0, 0, 0), 5f);
        Assert.False(FrameQuery.HasAttackableTarget(frame));
        Assert.True(FrameQuery.HasAttackableTarget(frame, includeInvincible: true));
        Assert.Equal(1, FrameQuery.CountNearTarget(frame, 5f));
        Assert.Equal(1, FrameQuery.CountHostileHits(frame, circle));
        Assert.Equal(2, FrameQuery.CountHostileHits(frame, circle, includeInvincible: true));
    }

    [Fact]
    public void CountNearTargetExcludesCenterHitboxRadius()
    {
        var boss = Entity(objectId: 1, dataId: 100) with
        {
            PositionYalms = new(0, 0, 0),
            HitboxRadiusYalms = 10f,
            IsTargetable = true,
            IsHostile = true,
            IsDead = false
        };
        var outside = Entity(objectId: 2, dataId: 101) with
        {
            PositionYalms = new(7f, 0, 0),
            HitboxRadiusYalms = 1f,
            IsTargetable = true,
            IsHostile = true,
            IsDead = false
        };
        var inside = Entity(objectId: 3, dataId: 102) with
        {
            PositionYalms = new(5.5f, 0, 0),
            HitboxRadiusYalms = 1f,
            IsTargetable = true,
            IsHostile = true,
            IsDead = false
        };

        var frame = FrameWithEntities([boss, outside, inside]);
        // 仅 boss 自身（距离 0）与 inside（距离 5.5 <= 5 + 1）在 5y 目标圆内；outside（距离 7 > 5 + 1）不应被 centerRadius=10 误计。
        Assert.Equal(2, FrameQuery.CountNearTarget(frame, 5f));
    }

    private static C.CombatFrame FrameWith(C.PartyMemberSnapshot[] party, C.EntitySnapshot[] entities, C.StatusSnapshot[]? statuses = null)
        => default(C.CombatFrame) with { Party = party, Entities = entities, Statuses = statuses ?? [] };

    // 只要 HP/MP 那几项的用例用一个具名工厂，省得每次数 20 个位置实参。
    private static C.EntitySnapshot Entity(ulong objectId = 1, uint dataId = 1, uint? currentHp = null, uint? maxHp = null, uint? currentMp = null, uint? maxMp = null)
        => new(objectId, dataId, C.CombatEntityCategory.Hostile, null, null, null, null, null, null, null, null, null, null, null,
            currentHp, maxHp, currentMp, maxMp, null, null);

    private static C.ActionStateSnapshot State(bool usable, bool offCooldown, bool resource) => new(
        new("test"), C.Availability.Available, 1, 42, true, usable, null, null, null, null, null, null, null, null, null,
        ActionTargetCompatibility.Any, IsOffCooldown: offCooldown, IsResourceSufficient: resource);

    private static C.CombatFrame FrameWithActions(C.ActionStateSnapshot[]? states = null)
    {
        return default(C.CombatFrame) with { ActionStates = states ?? [] };
    }

    private static C.CombatFrame FrameWithEntities(C.EntitySnapshot[] entities)
    {
        return default(C.CombatFrame) with
        {
            Entities = entities,
            CurrentTarget = new C.CurrentTargetSnapshot(1)
        };
    }
}
