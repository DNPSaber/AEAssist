using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>描述单个坦克职业用于自动化减伤编排的技能与状态映射（栈上零分配只读结构）。</summary>
public readonly ref struct TankSelfMitigationSet
{
    /// <summary>短冷却主动减伤/护盾技能（如原初的血气、圣盾阵、至黑之夜、刚玉之心）。</summary>
    public ActionCatalogEntry ShortAction { get; init; }

    /// <summary>为其他用途保留短减资源，仍识别已生效和已提交的短减。</summary>
    public bool HoldShortAction { get; init; }

    /// <summary>短冷却技能对应的自身覆盖状态 ID 列表。</summary>
    public ReadOnlySpan<uint> ShortStatuses { get; init; }

    /// <summary>共通长减伤技能（铁壁）。</summary>
    public ActionCatalogEntry RampartAction { get; init; }

    /// <summary>铁壁状态 ID。</summary>
    public uint RampartStatus { get; init; }

    /// <summary>120 秒职业大减技能（如复仇/戮罪、预警/极致防御、暗影墙/暗影卫、星云/大星云）。</summary>
    public ActionCatalogEntry MajorAction { get; init; }

    /// <summary>120 秒大减对应的自身状态 ID 列表。</summary>
    public ReadOnlySpan<uint> MajorStatuses { get; init; }

    /// <summary>可选次级长减伤或强化生存技能（如战栗、壁垒、弃明投暗、伪装）。</summary>
    public ActionCatalogEntry? SecondaryAction { get; init; }

    /// <summary>次级技能对应的状态 ID。</summary>
    public uint SecondaryStatus { get; init; }

    /// <summary>次级技能是否偏重魔法减伤（如暗黑骑士弃明投暗，纯物理死刑时不作长减覆盖）。</summary>
    public bool SecondaryPrefersMagic { get; init; }

    /// <summary>可选第三顺位长减伤技能（如暗黑骑士献奉）。</summary>
    public ActionCatalogEntry? TertiaryAction { get; init; }

    /// <summary>第三顺位技能对应的状态 ID。</summary>
    public uint TertiaryStatus { get; init; }

    /// <summary>无敌保命技能（死斗、神圣领域、行尸走肉、超火流星）。</summary>
    public ActionCatalogEntry InvulnAction { get; init; }

    /// <summary>无敌技能对应的状态 ID 列表。</summary>
    public ReadOnlySpan<uint> InvulnStatuses { get; init; }

    /// <summary>是否允许自动减伤在低血量且无其他减伤可用时自动使用无敌保命（关闭时仍尊重已生效/刚提交的无敌）。</summary>
    public bool AllowInvuln { get; init; }
}

/// <summary>描述坦克 4 人本小怪群减伤互斥轮转所需的技能与状态映射（栈上零分配只读结构）。</summary>
public readonly ref struct TankTrashMitigationSet
{
    /// <summary>共通长减伤技能（铁壁）。</summary>
    public ActionCatalogEntry RampartAction { get; init; }

    /// <summary>铁壁状态 ID。</summary>
    public uint RampartStatus { get; init; }

    /// <summary>可选 120 秒职业大减技能（如预警/极致防御、复仇/戮罪、暗影墙/暗影卫、星云/大星云）。</summary>
    public ActionCatalogEntry? MajorAction { get; init; }

    /// <summary>120 秒大减对应的自身状态 ID 列表。</summary>
    public ReadOnlySpan<uint> MajorStatuses { get; init; }

    /// <summary>可选次级自保技能（如壁垒、战栗、伪装、弃明投暗）。</summary>
    public ActionCatalogEntry? SecondaryAction { get; init; }

    /// <summary>次级技能对应的状态 ID。</summary>
    public uint SecondaryStatus { get; init; }

    /// <summary>可选亲疏自行技能（对近战小怪施加 20% 减速）。</summary>
    public ActionCatalogEntry? ArmsLengthAction { get; init; }

    /// <summary>亲疏自行状态 ID。</summary>
    public uint ArmsLengthStatus { get; init; }

    /// <summary>共通群减技能（雪仇）。</summary>
    public ActionCatalogEntry ReprisalAction { get; init; }

    /// <summary>雪仇状态 ID。</summary>
    public uint ReprisalStatus { get; init; }

    /// <summary>自身无敌状态 ID 列表（无敌期间不开小怪减伤）。</summary>
    public ReadOnlySpan<uint> InvulnStatuses { get; init; }

    /// <summary>可选无敌保命技能（刚提交无敌且状态尚未落地时，禁止叠加小怪减伤）。</summary>
    public ActionCatalogEntry? InvulnAction { get; init; }

    /// <summary>触发小怪减伤的最低健康小怪数量（≤ 0 时默认 4）。</summary>
    public int MinHealthyCount { get; init; }

    /// <summary>判定小怪健康的最低血量百分比（≤ 0 时默认 40）。</summary>
    public int MinMobHpPercent { get; init; }
}

/// <summary>四名坦克共用的死刑、团伤与小怪群减伤规划器（零堆分配）。</summary>
public static class TankMitigationPlanner
{
    private const int TrashCountThreshold = 4;
    private const int TrashMinHpPercent = 40;
    private const long TrashStatusDelayMs = 1_500;
    private const long StatusLandingDebounceMs = 1_500;

    private enum TrashMitigationState { NotApplicable, Hold, Ready }
    private const long PreparationMarginMs = 1_400;
    private const int EmergencyInvulnHpPercent = 55;
    private const long EmergencyInvulnWindowMs = 1_500;

    /// <summary>小怪群优先铁壁，铁壁不可用时接雪仇。两者的持续时间不重叠。</summary>
    public static ResolverResult? TrashMitigation(
        ICombatFrame frame, in ActionCatalogEntry rampart, uint rampartStatus,
        in ActionCatalogEntry reprisal, uint reprisalStatus)
    {
        if (!frame.AutoMitigationEnabled || frame.Encounter.InCombat != true || frame.Encounter.InBossBattle == true)
            return null;

        var rampartReady = FrameQuery.ActionReady(frame, rampart.Key);
        if ((!rampartReady && !FrameQuery.ActionReady(frame, reprisal.Key))
            || TankMitigationQuery.HasStatusCoveringImpact(frame, frame.Player.ObjectId, rampartStatus, 0)
            || FrameQuery.RecentlyUsedAction(frame, rampart.Key, TrashStatusDelayMs)
            || EvaluateTrash(frame, reprisal.Key, reprisalStatus) != TrashMitigationState.Ready)
            return null;

        return IntentBuild.Ogcd(rampartReady ? rampart.Key : reprisal.Key, target: ActionTarget.Self);
    }

    /// <summary>
    /// 升级版小怪群减伤：拉怪停稳后按 <c>120s 大减 → 铁壁 → 亲疏自行 → 次级减伤 → 雪仇</c> 互斥轮转，
    /// 任一减伤生效中或 1500ms 延迟窗内严格互斥，不叠交。
    /// </summary>
    public static ResolverResult? TrashMitigation(
        ICombatFrame frame,
        in TankTrashMitigationSet set,
        bool isSettled = true)
    {
        if (!frame.AutoMitigationEnabled
            || frame.Encounter.InCombat != true
            || frame.Encounter.InBossBattle == true
            || !isSettled
            || frame.Player.IsMoving == true)
        {
            return null;
        }

        if (HasActiveTrashMitigationLock(frame, in set))
            return null;

        var minCount = set.MinHealthyCount > 0 ? set.MinHealthyCount : TrashCountThreshold;
        var minHp = set.MinMobHpPercent > 0 ? set.MinMobHpPercent : TrashMinHpPercent;
        if (EvaluateTrash(frame, set.ReprisalAction.Key, set.ReprisalStatus, minCount, minHp) != TrashMitigationState.Ready)
            return null;

        if (set.MajorAction is { } major && ActionReadyQuery.IsReady(frame, major))
            return IntentBuild.Ogcd(major.Key, target: ActionTarget.Self);

        if (ActionReadyQuery.IsReady(frame, set.RampartAction))
            return IntentBuild.Ogcd(set.RampartAction.Key, target: ActionTarget.Self);

        // 外部机制提示在线且非 4 人本道中小怪波次时，保留亲疏自行用于机制防击退。
        if (set.ArmsLengthAction is { } arms
            && !(frame.WorldHints.IsAvailable && !TargetSelection.IsDungeonTrashPhase(frame.Encounter))
            && ActionReadyQuery.IsReady(frame, arms))
        {
            return IntentBuild.Ogcd(arms.Key, target: ActionTarget.Self);
        }

        if (set.SecondaryAction is { } secondary && ActionReadyQuery.IsReady(frame, secondary))
            return IntentBuild.Ogcd(secondary.Key, target: ActionTarget.Self);

        return ActionReadyQuery.IsReady(frame, set.ReprisalAction)
            ? IntentBuild.Ogcd(set.ReprisalAction.Key, target: ActionTarget.Self)
            : null;
    }

    /// <summary>自身半血时也遵守小怪数量和雪仇覆盖限制，Boss 战仍按原有血量兜底。</summary>
    public static bool HoldFallbackRampart(ICombatFrame frame, in ActionCatalogEntry reprisal, uint reprisalStatus) =>
        EvaluateTrash(frame, reprisal.Key, reprisalStatus) == TrashMitigationState.Hold;

    private static bool HasActiveTrashMitigationLock(ICombatFrame frame, in TankTrashMitigationSet set)
    {
        var player = frame.Player.ObjectId;
        if (player == 0)
            return true;

        if (TankMitigationQuery.HasAnyStatusCoveringImpact(frame, player, set.InvulnStatuses, 0)
            || (set.InvulnAction is { } invuln && FrameQuery.RecentlyUsedAction(frame, invuln.Key, TrashStatusDelayMs))
            || TankMitigationQuery.HasStatusCoveringImpact(frame, player, set.RampartStatus, 0)
            || FrameQuery.RecentlyUsedAction(frame, set.RampartAction.Key, TrashStatusDelayMs))
        {
            return true;
        }

        if (TankMitigationQuery.HasAnyStatusCoveringImpact(frame, player, set.MajorStatuses, 0)
            || (set.MajorAction is { } major && FrameQuery.RecentlyUsedAction(frame, major.Key, TrashStatusDelayMs)))
        {
            return true;
        }

        if ((set.ArmsLengthStatus != 0 && TankMitigationQuery.HasStatusCoveringImpact(frame, player, set.ArmsLengthStatus, 0))
            || (set.ArmsLengthAction is { } arms && FrameQuery.RecentlyUsedAction(frame, arms.Key, TrashStatusDelayMs)))
        {
            return true;
        }

        return (set.SecondaryStatus != 0 && TankMitigationQuery.HasStatusCoveringImpact(frame, player, set.SecondaryStatus, 0))
            || (set.SecondaryAction is { } secondary && FrameQuery.RecentlyUsedAction(frame, secondary.Key, TrashStatusDelayMs));
    }

    private static TrashMitigationState EvaluateTrash(
        ICombatFrame frame,
        ActionCatalogKey reprisal,
        uint reprisalStatus,
        int minHealthyCount = TrashCountThreshold,
        int minHpPercent = TrashMinHpPercent)
    {
        if (frame.Encounter.InBossBattle == true || frame.Player.PositionYalms is not { } position)
            return TrashMitigationState.NotApplicable;

        var circle = new AoeCircle(position, TankMitigationQuery.ReprisalRadiusYalms);
        var hasTrash = false;
        var covered = false;
        var healthy = 0;
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            // 不能在数够指定只数时提前返回，远处或暂不可选的 Boss 也可能已进战。
            if (enemy is { IsBoss: true, InCombat: true, IsDead: not true, IsHostile: true })
                return TrashMitigationState.NotApplicable;

            if (enemy.IsDead != false || enemy.IsTargetable != true
                || !TargetSelection.IsDungeonTrash(enemy) || !circle.Contains(enemy))
                continue;

            hasTrash = true;
            covered |= TankMitigationQuery.HasStatusCoveringImpact(frame, enemy.ObjectId, reprisalStatus, 0);
            if (FrameQuery.HpPercent(enemy) is { } hp && hp >= minHpPercent)
                healthy++;
        }

        if (!hasTrash)
            return TrashMitigationState.NotApplicable;
        if (healthy < minHealthyCount || covered || FrameQuery.RecentlyUsedAction(frame, reprisal, TrashStatusDelayMs))
            return TrashMitigationState.Hold;
        return TrashMitigationState.Ready;
    }

    /// <summary>
    /// 为自身死刑选择减伤：普通本默认在短减窗口优先单交短减（短减不可用时提前或兜底交长减）；
    /// 高难本、高危/多段死刑或血量偏低时支持先开长减（设 <c>IsPreparation</c>），临近命中再补短减；
    /// 已临近命中且尚无覆盖时先开短减，并对近期提交加落地防抖。
    /// 无敌兜底仅在 <see cref="TankSelfMitigationSet.AllowInvuln"/> 开启时参与，且始终尊重已生效或刚提交的无敌。
    /// </summary>
    public static MitigationAction? SelectSelfTankBuster(
        ICombatFrame frame,
        in MitigationRequest request,
        in TankSelfMitigationSet set)
    {
        var remaining = request.ImpactAtMs - frame.Header.SampledAtMs;
        if (remaining <= 0)
            return null;

        var player = frame.Player.ObjectId;
        if (TankMitigationQuery.HasAnyStatusCoveringImpact(frame, player, set.InvulnStatuses, remaining)
            || (set.InvulnAction.Key.Value is { Length: > 0 } && FrameQuery.RecentlyUsedAction(frame, set.InvulnAction.Key, StatusLandingDebounceMs)))
            return null;

        var shortPending = player != 0
            && PendingEffectQuery.IsActionOnDebounce(frame, set.ShortAction.Key, StatusLandingDebounceMs, player);
        var hasShort = TankMitigationQuery.HasAnyStatusCoveringImpact(frame, player, set.ShortStatuses, remaining)
            || shortPending;
        var hasLong = HasLongCoverage(frame, player, request.DamageType, in set, remaining);
        var longPending = HasLongPending(frame, player, request.DamageType, in set);
        var stack = TankMitigationQuery.ShouldStackTankBuster(frame, request);
        var shortReady = !set.HoldShortAction && FrameQuery.ActionReady(frame, set.ShortAction.Key);

        if (remaining > TankMitigationQuery.ShortMitigationWindowMs)
        {
            if (hasLong)
                return null;

            if (!stack && (hasShort
                || (!set.HoldShortAction && WillShortBeReadyForWindow(frame, set.ShortAction.Key, shortReady, remaining))))
                return null;

            if (PickLongCooldown(frame, player, request.DamageType, in set, remaining) is { } earlyLong)
            {
                var prepareShortFollowUp = stack && remaining >= PreparationMarginMs;
                return new(earlyLong.Key, ActionTarget.Self) { IsPreparation = prepareShortFollowUp };
            }

            return null;
        }

        if (!hasShort && !hasLong)
        {
            if (shortReady)
            {
                var prepareLongFollowUp = stack
                    && remaining >= PreparationMarginMs
                    && PickLongCooldown(frame, player, request.DamageType, in set, remaining) is not null;
                return new(set.ShortAction.Key, ActionTarget.Self) { IsPreparation = prepareLongFollowUp };
            }

            if (PickLongCooldown(frame, player, request.DamageType, in set, remaining) is { } fallbackLong)
                return new(fallbackLong.Key, ActionTarget.Self);

            return EmergencyInvuln(frame, request, in set, remaining, hasCoverage: false, shortPending || longPending);
        }

        if (hasLong && !hasShort)
            return stack && shortReady
                ? new(set.ShortAction.Key, ActionTarget.Self)
                : EmergencyInvuln(frame, request, in set, remaining, hasCoverage: true, shortPending || longPending);

        if (hasShort && !hasLong && stack && PickLongCooldown(frame, player, request.DamageType, in set, remaining) is { } stackLong)
            return new(stackLong.Key, ActionTarget.Self);

        return EmergencyInvuln(frame, request, in set, remaining, hasCoverage: true, shortPending || longPending);
    }

    // 无敌兜底只在临近命中的最后窗口考虑；在途减伤尚未落地时预测未含其减伤，不据此提前交无敌。
    private static MitigationAction? EmergencyInvuln(ICombatFrame frame, in MitigationRequest request,
        in TankSelfMitigationSet set, long remaining, bool hasCoverage, bool hasPending)
    {
        if (!set.AllowInvuln || remaining > EmergencyInvulnWindowMs || hasPending)
            return null;
        if (!FrameQuery.ActionReady(frame, set.InvulnAction.Key))
            return null;
        if (request.Forecast is { Lethal: true })
            return new MitigationAction(set.InvulnAction.Key, ActionTarget.Self);
        // 已有减伤覆盖，或已有基线预测（哪怕是存活）时，不再退回低血量兜底。
        if (hasCoverage || request.Forecast is { HasBaseline: true })
            return null;
        return FrameQuery.HpPercent(frame.Player) is <= EmergencyInvulnHpPercent
            ? new MitigationAction(set.InvulnAction.Key, ActionTarget.Self)
            : null;
    }

    private static bool HasLongPending(ICombatFrame frame, ulong player, TimelineDamageType damageType, in TankSelfMitigationSet set)
    {
        if (PendingEffectQuery.IsActionOnDebounce(frame, set.RampartAction.Key, StatusLandingDebounceMs)
            || PendingEffectQuery.IsActionOnDebounce(frame, set.MajorAction.Key, StatusLandingDebounceMs))
            return true;

        if ((!set.SecondaryPrefersMagic || damageType != TimelineDamageType.Physical)
            && set.SecondaryAction is { } secondary
            && PendingEffectQuery.IsActionOnDebounce(frame, secondary.Key, StatusLandingDebounceMs))
            return true;

        return set.TertiaryAction is { } tertiary
            && player != 0
            && PendingEffectQuery.IsActionOnDebounce(frame, tertiary.Key, StatusLandingDebounceMs, player);
    }

    /// <summary>
    /// 为团队伤害选择减伤：近身优先雪仇，远距或雪仇冷却时开团盾；高威胁或多段分摊允许先后叠加雪仇与团盾。
    /// </summary>
    public static MitigationAction? SelectPartyMitigation(
        ICombatFrame frame,
        in MitigationRequest request,
        in ActionCatalogEntry reprisalAction,
        uint reprisalStatus,
        in ActionCatalogEntry partyShieldAction,
        ReadOnlySpan<uint> partyShieldStatuses,
        bool allowPartyShield = true,
        float reprisalRadiusYalms = TankMitigationQuery.ReprisalRadiusYalms)
    {
        var remaining = request.ImpactAtMs - frame.Header.SampledAtMs;
        if (remaining <= 0)
            return null;

        var player = frame.Player.ObjectId;
        var reprisalPending = PendingEffectQuery.IsActionOnDebounce(frame, reprisalAction.Key, StatusLandingDebounceMs);
        var shieldPending = PendingEffectQuery.IsActionOnDebounce(frame, partyShieldAction.Key, StatusLandingDebounceMs);
        var hasReprisal = reprisalPending
            || (request.CasterObjectId != 0
                ? TankMitigationQuery.HasStatusCoveringImpact(frame, request.CasterObjectId, reprisalStatus, remaining)
                : TankMitigationQuery.HasNearbyReprisalCoveringImpact(frame, reprisalStatus, remaining, reprisalRadiusYalms));
        var hasPartyShield = shieldPending
            || TankMitigationQuery.HasAnyStatusCoveringImpact(frame, player, partyShieldStatuses, remaining);
        var reprisalReady = !reprisalPending
            && FrameQuery.ActionReady(frame, reprisalAction.Key)
            && TankMitigationQuery.CanReprisalHit(frame, request.CasterObjectId, reprisalRadiusYalms);
        var shieldReady = allowPartyShield && !shieldPending && FrameQuery.ActionReady(frame, partyShieldAction.Key);
        var stack = TankMitigationQuery.ShouldStackPartyMitigation(request);

        if (!hasReprisal && !hasPartyShield)
        {
            if (reprisalReady)
            {
                var prepareShield = stack && shieldReady && remaining >= PreparationMarginMs;
                return new(reprisalAction.Key, ActionTarget.Self) { IsPreparation = prepareShield };
            }

            return shieldReady ? new(partyShieldAction.Key, ActionTarget.Self) : null;
        }

        if (hasReprisal && !hasPartyShield)
            return stack && shieldReady ? new(partyShieldAction.Key, ActionTarget.Self) : null;

        if (hasPartyShield && !hasReprisal)
            return stack && reprisalReady ? new(reprisalAction.Key, ActionTarget.Self) : null;

        return null;
    }

    private static bool WillShortBeReadyForWindow(
        ICombatFrame frame,
        ActionCatalogKey shortKey,
        bool shortReady,
        long remaining)
    {
        if (shortReady)
            return true;

        return FrameQuery.Action(frame, shortKey) is
            {
                Availability: Availability.Available,
                IsUnlocked: true,
                ResolvedId: not null,
                IsOffCooldown: false,
                IsResourceSufficient: not false,
                CooldownRemainingMs: > 0 and var cdMs
            }
            && remaining - cdMs >= TankMitigationQuery.ShortMitigationWindowMs;
    }

    private static bool HasLongCoverage(
        ICombatFrame frame,
        ulong player,
        TimelineDamageType damageType,
        in TankSelfMitigationSet set,
        long remaining)
    {
        if (TankMitigationQuery.HasStatusCoveringImpact(frame, player, set.RampartStatus, remaining)
            || PendingEffectQuery.IsActionOnDebounce(frame, set.RampartAction.Key, StatusLandingDebounceMs)
            || TankMitigationQuery.HasAnyStatusCoveringImpact(frame, player, set.MajorStatuses, remaining)
            || PendingEffectQuery.IsActionOnDebounce(frame, set.MajorAction.Key, StatusLandingDebounceMs))
        {
            return true;
        }

        if ((!set.SecondaryPrefersMagic || damageType != TimelineDamageType.Physical)
            && ((set.SecondaryStatus != 0 && TankMitigationQuery.HasStatusCoveringImpact(frame, player, set.SecondaryStatus, remaining))
                || (set.SecondaryAction is { } secondary
                    && PendingEffectQuery.IsActionOnDebounce(frame, secondary.Key, StatusLandingDebounceMs))))
        {
            return true;
        }

        return (set.TertiaryStatus != 0 && TankMitigationQuery.HasStatusCoveringImpact(frame, player, set.TertiaryStatus, remaining))
            || (set.TertiaryAction is { } tertiary
                && player != 0
                && PendingEffectQuery.IsActionOnDebounce(frame, tertiary.Key, StatusLandingDebounceMs, player));
    }

    private static ActionCatalogEntry? PickLongCooldown(
        ICombatFrame frame,
        ulong player,
        TimelineDamageType damageType,
        in TankSelfMitigationSet set,
        long remaining)
    {
        if (set.SecondaryPrefersMagic
            && damageType is TimelineDamageType.Magical or TimelineDamageType.Darkness
            && IsLongCandidateReady(frame, player, set.SecondaryAction, set.SecondaryStatus, remaining))
        {
            return set.SecondaryAction;
        }

        if (IsLongCandidateReady(frame, player, set.RampartAction, set.RampartStatus, remaining))
            return set.RampartAction;

        if (FrameQuery.ActionReady(frame, set.MajorAction.Key)
            && !TankMitigationQuery.HasAnyStatusCoveringImpact(frame, player, set.MajorStatuses, remaining))
        {
            return set.MajorAction;
        }

        if ((!set.SecondaryPrefersMagic || damageType != TimelineDamageType.Physical)
            && IsLongCandidateReady(frame, player, set.SecondaryAction, set.SecondaryStatus, remaining))
        {
            return set.SecondaryAction;
        }

        if (IsLongCandidateReady(frame, player, set.TertiaryAction, set.TertiaryStatus, remaining))
            return set.TertiaryAction;

        return null;
    }

    private static bool IsLongCandidateReady(
        ICombatFrame frame,
        ulong player,
        ActionCatalogEntry? action,
        uint statusId,
        long remaining) =>
        action is { } candidate
        && FrameQuery.ActionReady(frame, candidate.Key)
        && (statusId == 0 || !TankMitigationQuery.HasStatusCoveringImpact(frame, player, statusId, remaining));
}
