using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Actions;

// 宿主共通技能（打断、复活、康复、醒梦、内丹、浴血、速行、盾姿、防击退、真北）共用的职业引导与舞步/结印破坏保护。
internal static class HostActionDisruptionGuard
{
    public const uint DancerStandardStepStatusId = 1818u;
    public const uint DancerTechnicalStepStatusId = 1819u;
    internal const long TightBurstGcdMaxMs = 1_700L;

    /// <summary>
    /// 判断当前是否处于单插紧爆发窗口（1.5s 复唱且仅剩 ≤1 插槽，如钐镰客夜游魂附体、机工超荷、赤魔近战连、召唤迦楼罗）
    /// 或蝰蛇剑士必插祖灵追击（第一至第四传承），此时宿主非紧急共通技能（内丹/浴血/醒梦/速行）应让位于 ACR 能力技，
    /// 若本帧 ACR 未占用该插槽再由后置兜底补发。
    /// </summary>
    public static bool ShouldDeferNonUrgentUtility(in CombatFrame frame, in ExecutionWindow window)
    {
        if (window.GcdDurationMs is > 0 and <= TightBurstGcdMaxMs && window.RemainingWeaveCapacity <= 1)
            return true;

        return frame.Player.JobId == JobId.Viper
            && frame.JobGauge?.Viper?.SerpentCombo is ViperSerpentCombo.FirstLegacy
                or ViperSerpentCombo.SecondLegacy
                or ViperSerpentCombo.ThirdLegacy
                or ViperSerpentCombo.FourthLegacy;
    }

    /// <summary>
    /// 零分配判断本地玩家当前是否处于会被宿主共通技能打断或破坏的状态：
    /// 涵盖 6 种移动即断引导状态（天地人/默想/命运之轮/火焰喷射器/即兴表演/武装戍卫）及其 800ms 刚提交宽限期、
    /// 忍者结印（496）以及舞者标准/技巧舞步（1818/1819 与量谱 IsDancing）。
    /// 不包含赤魔连咏（1249），避免阻断宿主醒梦/复活利用连咏。
    /// </summary>
    public static bool IsActionDisruptive(in CombatFrame frame)
    {
        var playerId = frame.Player.ObjectId;
        if (playerId == 0UL)
            return false;

        if (frame.Player.JobId == JobId.Dancer && frame.JobGauge?.Dancer?.IsDancing == true)
            return true;

        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId != playerId || !FrameQuery.IsStatusActive(in status))
                continue;

            var statusId = status.StatusId;
            if (SprintJobGuardrails.IsMovementCancellingChannelStatusId(statusId)
                || statusId is SprintJobGuardrails.NinjaMudraStatusId
                    or DancerStandardStepStatusId
                    or DancerTechnicalStepStatusId)
            {
                return true;
            }
        }

        return SprintJobGuardrails.HasRecentMovementCancellingChannelSubmission(in frame);
    }
}
