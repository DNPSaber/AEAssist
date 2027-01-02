using DutyLevelJobIssue = AEAssist4.DutyFlow.DutyLevelJobIssue;

namespace AEAssist4.Framework.MemApi;

/// <summary>任务搜索器排本选项。</summary>
public readonly record struct DutyQueueOptions(
    bool UnrestrictedParty = false,
    bool MinimalItemLevel = false,
    bool SilenceEcho = false,
    bool LevelSync = false,
    bool ExplorerMode = false,
    byte LootRule = 0);

/// <summary>任务搜索器排队状态摘要。</summary>
public enum DutyQueueState : byte
{
    /// <summary>未排本或不可读。</summary>
    Idle = 0,
    /// <summary>排队等待中。</summary>
    Queued = 1,
    /// <summary>已匹配成功等待确认进本。</summary>
    ConfirmReady = 2,
    /// <summary>已确认或正在进入副本。</summary>
    Entering = 3
}

/// <summary>战利品掷骰动作。</summary>
public enum LootRollAction : byte
{
    /// <summary>需求（Need）。</summary>
    Need = 1,
    /// <summary>贪婪（Greed）。</summary>
    Greed = 2,
    /// <summary>放弃（Pass）。</summary>
    Pass = 5
}

/// <summary>单条待掷骰战利品摘要。</summary>
public readonly record struct PendingLootItem(
    int Index,
    uint ItemId,
    uint ChestObjectId,
    bool CanNeed,
    bool CanGreed,
    bool CanPass,
    bool AlreadyRolled);

/// <summary>已装备防具与武器最低耐久摘要。</summary>
public readonly record struct EquipmentDurabilitySummary(
    int EquippedItemCount,
    int LowestConditionPercent,
    int ItemsBelowThresholdCount,
    bool HasBrokenItem);

/// <summary>副本进退本（亲信战友/剧情辅助器/任务搜索器）、复活确认、战利品、剧情跳过与装备修理 MemApi 接口。</summary>
public interface IMemApiDutyControl
{
    /// <summary>进入或离开主随副本时，管理 Daily Routines 过场跳过模块的临时启用状态；释放已完成或无需恢复时返回 true。</summary>
    bool SetAutoCutsceneSkipModuleLease(bool active) => true;

    // ── 亲信战友与剧情辅助器 ───────────────────────────────────────

    /// <summary>通过亲信战友（<c>AgentDawn</c>）选中指定副本、配置队员并登记进本；不可用或副本未找到时返回 false。</summary>
    bool TryQueueTrustDuty(uint contentFinderConditionId, ReadOnlySpan<byte> preferredMemberIds = default);

    /// <summary>通过剧情辅助器（<c>AgentDawnStory</c>）选中指定副本并登记进本；不可用或副本未找到时返回 false。</summary>
    bool TryQueueDutySupport(uint contentFinderConditionId);

    // ── 任务搜索器 ─────────────────────────────────────────────────

    /// <summary>通过任务搜索器排入指定常规副本并应用选项（支持解限/最低品级等）；失败返回 false。</summary>
    bool TryQueueRegularDuty(uint contentFinderConditionId, in DutyQueueOptions options = default);

    /// <summary>
    /// 把任务搜索器选项还原为首次 <see cref="TryQueueRegularDuty"/> 之前的值；没有改过，或玩家期间自己改过时不动。
    /// 仅在不再排本时调用。
    /// </summary>
    void RestoreQueueOptions();

    /// <summary>取消当前任务搜索器排队；不可用时返回 false。</summary>
    bool TryCancelDutyQueue();

    /// <summary>读取当前副本排队状态；不可读时返回 <see cref="DutyQueueState.Idle"/>。</summary>
    DutyQueueState GetQueueState();

    /// <summary>当前是否打开副本确认窗（<c>ContentsFinderConfirm</c>）。</summary>
    bool IsDutyConfirmOpen();

    /// <summary>确认进入已匹配的副本；未打开确认窗或不可用时返回 false。</summary>
    bool TryConfirmDuty();

    /// <summary>主动退出当前副本；不可退出或不可用时返回 false。</summary>
    bool TryLeaveDuty(bool forced = false);

    // ── 复活、过场动画、战利品与装备维护 ───────────────────────────

    /// <summary>当前是否弹出复活或返回起始点确认窗。</summary>
    bool IsRevivePromptOpen();

    /// <summary>确认复活或返回副本起始点；未弹出确认窗或不可用时返回 false。</summary>
    bool TryConfirmRevive();

    /// <summary>当前是否处于过场动画中。</summary>
    bool IsInCutscene();

    /// <summary>尝试跳过当前可跳过的过场动画；未出现跳过窗口或不可用时返回 false。</summary>
    bool TrySkipCutscene();

    /// <summary>将当前战利品列表中待处理条目写入目标缓冲区，返回实际写入数量。</summary>
    int CopyPendingLoot(Span<PendingLootItem> destination);

    /// <summary>对指定槽位的战利品执行需求/贪婪/放弃操作；窗口未就绪或槽位无效返回 false。</summary>
    bool TryRollLoot(int lootIndex, LootRollAction action);

    /// <summary>读取当前已装备物品耐久摘要（<paramref name="thresholdPercent"/> 为告警阈值 0–100）；不可读返回全 0 摘要。</summary>
    EquipmentDurabilitySummary ReadEquippedDurability(int thresholdPercent = 20);

    /// <summary>读取玩家当前平均装等（按游戏口径：12 个部位平均，无副手时主手计两次）；不可读时返回 0。</summary>
    int ReadAverageItemLevel() => 0;

    /// <summary>读取副本需求装等（<c>ContentFinderCondition.ItemLevelRequired</c>）；无需求或不可读时返回 0。</summary>
    int GetDutyItemLevelRequired(uint contentFinderConditionId) => 0;

    /// <summary>查询是否为练级随机中的迷宫，数据不可读时返回 false。</summary>
    bool IsLevelingDungeon(uint contentFinderConditionId) => false;

    /// <summary>查询指定副本是否已解锁；离线或原生状态不可读时返回 true 以免误拦截。</summary>
    bool IsDutyUnlocked(uint contentFinderConditionId) => true;

    /// <summary>使当前缓存的平均装等失效，下次读取时立即重算。</summary>
    void InvalidateItemLevelCache() { }

    /// <summary>尝试执行自身修理已装备物品；不可用或修理失败返回 false。</summary>
    bool TrySelfRepairEquipped();

    /// <summary>本次自修仍在等待修理界面或确认框，下一帧继续推进。</summary>
    bool SelfRepairPending => false;

    /// <summary>上一次自修仍在收尾关闭原生修理窗口，重启前应等待清理完成。</summary>
    bool SelfRepairCancelling => false;

    /// <summary>冻结或恢复已提交的自修计时，不影响取消后的窗口清理。</summary>
    void SetSelfRepairPaused(bool paused) { }

    /// <summary>结束本次自修，仅清理自己打开的修理窗口。</summary>
    void CancelSelfRepair() { }

    /// <summary>确认框关闭可能跨帧，继续清理已中止的自修窗口。</summary>
    void ContinueSelfRepairCleanup() { }

    /// <summary>只在确认本角色实际换上更优装备后返回 true。无升级、不可用或尚在等待时返回 false。</summary>
    bool TryEquipRecommendedGear();

    /// <summary>从背包及兵装库推荐时不能悄悄改用原生来源。旧实现仅支持原生推荐。</summary>
    bool TryEquipRecommendedGear(bool fromBags) => !fromBags && TryEquipRecommendedGear();

    /// <summary>背包检查失败的原因。正常无升级时返回 null，旧实现明确报告不支持。</summary>
    string? RecommendedGearFailure => "Backpack gear checks are unavailable.";

    /// <summary>仍在等待推荐结果或换装落地。</summary>
    bool RecommendedGearPending => false;

    /// <summary>已经提交换装但尚未核实，不能按无升级处理。</summary>
    bool RecommendedGearSubmitted => false;

    /// <summary>冻结或恢复进行中的推荐换装计时，避免长暂停后误判超时。</summary>
    void SetRecommendedGearPaused(bool paused) { }

    /// <summary>清除当前角色的换装观察状态，不再使用旧的推荐结果。</summary>
    void CancelRecommendedGear() { }

    // ── 自动练级与换职 ─────────────────────────────────────────────

    /// <summary>实际职业等级，0 未解锁，null 表示暂时无法读取。</summary>
    int? ReadJobLevel(byte jobId) => null;

    /// <summary>只读检查指定职业的已保存套装。暂时无法读取返回 Unavailable。</summary>
    DutyLevelJobIssue CheckLevelJobGearset(byte jobId) => DutyLevelJobIssue.Unavailable;

    /// <summary>需要提示时读取问题套装的缺失装备基础物品 ID，不可读或无缺失时返回空数组。</summary>
    uint[] ReadMissingLevelGear(byte jobId) => [];

    /// <summary>尝试使用已保存的套装切职。false 表示被拒，null 表示暂时忙碌。</summary>
    bool? EquipLevelJob(byte jobId) => false;
}
