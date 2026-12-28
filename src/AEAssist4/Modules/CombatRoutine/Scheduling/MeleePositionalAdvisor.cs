using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Dragoon;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Viper;

namespace AEAssist4.CombatRoutine;

/// <summary>近战身位预测器：依次采用已决策 GCD 动作、ACR 预报事实与宿主零分配前瞻下一跳身位（0=无, 1=背, 2=侧, 3=正）。</summary>
internal static class MeleePositionalAdvisor
{
    internal const byte None = 0;
    internal const byte Rear = 1;
    internal const byte Flank = 2;
    internal const byte Front = 3;

    /// <summary>将具体近战战技 ID 映射为 BMR 线缆协议身位字节。</summary>
    public static byte GetActionPositional(uint actionId) => JobActionPositional.Of(actionId);

    /// <summary>评估当前帧应对外广播的近战身位需求（0=无, 1=背, 2=侧）。</summary>
    public static byte Evaluate(in CombatFrame frame, uint resolvedGcdActionId = 0, byte? acrForecastPositional = null)
    {
        if (frame.Encounter.InCombat != true
            || frame.Encounter.IsPvp == true
            || frame.Player.Role != JobRole.MeleeDps
            || frame.Player.IsDead == true)
        {
            return None;
        }

        if (frame.CurrentTarget.ObjectId is not { } targetId || targetId == 0)
            return None;

        if (FrameQuery.TryFindEntity(in frame, targetId, out var targetEntity)
            && (targetEntity.IsHostile == false || targetEntity.IsDead == true
                || targetEntity.IsInvincible || JobActionPositional.IsTargetOmnidirectional(in frame, in targetEntity)))
        {
            return None;
        }

        var playerId = frame.Player.ObjectId;
        if (FrameQuery.Status(in frame, playerId, JobActionPositional.TrueNorthStatusId) is not null)
            return None;

        // 第一层：本 GCD 周期内已经由调度器选中精确 GCD 技能时，直接返回该技能真实身位。
        if (resolvedGcdActionId != 0)
            return JobActionPositional.Of(resolvedGcdActionId);

        // 第二层：ACR 通过命名事实主动预报的下一跳身位。
        if (acrForecastPositional is { } forecast)
            return forecast;

        // 第三层：GCD 冷却前半段尚无决策且 ACR 未预报时，依据连击、状态与量谱做低成本前瞻。
        var hasCoeurlForm = false;
        var hasPerfectBalance = false;
        var hasMudraOrTcj = false;
        var hasMeikyo = false;
        var hasSoulReaverOrExecutioner = false;
        var hasEnshrouded = false;
        var hasEnhancedGallows = false;
        var hasReawakened = false;
        var huntersInstinctMs = 0L;
        var swiftscaledMs = 0L;

        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId != playerId)
                continue;

            var statusId = status.StatusId;
            if (statusId == MonkJobFacts.CoeurlFormStatus)
                hasCoeurlForm = true;
            else if (statusId == MonkJobFacts.PerfectBalanceStatus)
                hasPerfectBalance = true;
            else if (statusId == NinjaJobFacts.MudraStatus || statusId == NinjaJobFacts.TenChiJinStatus)
                hasMudraOrTcj = true;
            else if (statusId == SamuraiJobFacts.MeikyoShisuiStatus)
                hasMeikyo = true;
            else if (statusId == ReaperJobFacts.SoulReaverStatus || statusId == ReaperJobFacts.ExecutionerStatus)
                hasSoulReaverOrExecutioner = true;
            else if (statusId == ReaperJobFacts.EnshroudedStatus)
                hasEnshrouded = true;
            else if (statusId == ReaperJobFacts.EnhancedGallowsStatus)
                hasEnhancedGallows = true;
            else if (statusId == ViperJobFacts.ReawakenedStatus)
                hasReawakened = true;
            else if (statusId == ViperJobFacts.HuntersInstinctStatus)
                huntersInstinctMs = Math.Max(huntersInstinctMs, status.RemainingMs ?? 0L);
            else if (statusId == ViperJobFacts.SwiftscaledStatus)
                swiftscaledMs = Math.Max(swiftscaledMs, status.RemainingMs ?? 0L);
        }
        var level = JobMobilityProfile.EffectivePlayerLevel(in frame, 100);
        var comboId = frame.Player.Combo is { RemainingMs: > 0 } combo ? combo.LastActionId : 0u;

        return frame.Player.JobId switch
        {
            JobId.Monk => EvaluateMonk(hasCoeurlForm, hasPerfectBalance, frame.JobGauge?.Monk, level),
            JobId.Dragoon => EvaluateDragoon(comboId, level),
            JobId.Ninja => EvaluateNinja(hasMudraOrTcj, comboId, frame.JobGauge?.Ninja, level),
            JobId.Samurai => EvaluateSamurai(hasMeikyo, comboId, frame.JobGauge?.Samurai, level),
            JobId.Reaper => EvaluateReaper(hasSoulReaverOrExecutioner, hasEnshrouded, hasEnhancedGallows),
            JobId.Viper => EvaluateViper(hasReawakened, comboId, frame.JobGauge?.Viper, huntersInstinctMs, swiftscaledMs, level),
            _ => None
        };
    }

    private static byte EvaluateMonk(bool hasCoeurlForm, bool hasPerfectBalance, MonkGauge? gauge, byte level)
    {
        // Layer 3 仅为 ACR 未发布 melee.desired_positional 时的保守兜底：
        // 震脚只免除身形前置而不免除猛豹身位，但兜底状态未知震脚下是打 Opo/Raptor/必杀还是猛豹技，故退回 None 交由 Layer 2 ACR 精确预报。
        if (!hasCoeurlForm || hasPerfectBalance)
            return None;
        if (gauge is { CoeurlFury: 0 } && level >= MonkJobFacts.DemolishLevel)
            return Rear;
        return Flank;
    }

    private static byte EvaluateDragoon(uint comboId, byte level)
    {
        if ((comboId == DragoonJobFacts.DisembowelId || comboId == DragoonJobFacts.SpiralBlowId) && level >= DragoonJobFacts.ChaosThrustLevel)
            return Rear;
        if ((comboId == DragoonJobFacts.ChaosThrustId || comboId == DragoonJobFacts.ChaoticSpringId) && level >= DragoonJobFacts.WheelingThrustLevel)
            return Rear;
        if ((comboId == DragoonJobFacts.FullThrustId || comboId == DragoonJobFacts.HeavensThrustId) && level >= DragoonJobFacts.FangAndClawLevel)
            return Flank;
        return None;
    }

    private static byte EvaluateNinja(bool hasMudraOrTcj, uint comboId, NinjaGauge? gauge, byte level)
    {
        if (hasMudraOrTcj || comboId != NinjaActions.GustSlash.CanonicalId)
            return None;
        // Layer 3 兜底无法预知 ACR 是否提前续风缠，仅在 Kazematoi 为 0 时保守按 0 层优先侧面续风缠（Armor Crush），其余策略由 Layer 2 ACR 精确预报。
        if (level >= NinjaJobFacts.ArmorCrushLevel && gauge is { Kazematoi: 0 })
            return Flank;
        return level >= NinjaJobFacts.AeolianEdgeLevel ? Rear : None;
    }

    private static byte EvaluateSamurai(bool hasMeikyo, uint comboId, SamuraiGauge? gauge, byte level)
    {
        if (hasMeikyo && gauge is { } sam)
        {
            if ((sam.Sen & SamuraiSen.Getsu) == 0 && level >= SamuraiJobFacts.GekkoLevel)
                return Rear;
            if ((sam.Sen & SamuraiSen.Ka) == 0 && level >= SamuraiJobFacts.KashaLevel)
                return Flank;
            return None;
        }

        if (comboId == SamuraiActions.Jinpu.CanonicalId && level >= SamuraiJobFacts.GekkoLevel)
            return Rear;
        if (comboId == SamuraiActions.Shifu.CanonicalId && level >= SamuraiJobFacts.KashaLevel)
            return Flank;
        return None;
    }

    private static byte EvaluateReaper(bool hasSoulReaverOrExecutioner, bool hasEnshrouded, bool hasEnhancedGallows)
    {
        if (!hasSoulReaverOrExecutioner || hasEnshrouded)
            return None;
        // 无强化增益时按起手默认优先侧面（Gibbet）与 ReaperGcdRules 对齐，仅持有强化缢杀时去背面。
        return hasEnhancedGallows ? Rear : Flank;
    }

    private static byte EvaluateViper(bool hasReawakened, uint comboId, ViperGauge? gauge, long huntersInstinctMs, long swiftscaledMs, byte level)
    {
        if (hasReawakened)
            return None;

        if (gauge is { } viper)
        {
            switch (viper.DreadCombo)
            {
                case ViperDreadCombo.HuntersCoil:
                    return Rear;
                case ViperDreadCombo.SwiftskinsCoil:
                    return Flank;
                case ViperDreadCombo.Dreadwinder:
                    return swiftscaledMs < huntersInstinctMs ? Rear : Flank;
            }
        }

        if (level >= ViperJobFacts.FinisherLevel)
        {
            if (comboId == ViperActions.HuntersSting.CanonicalId)
                return Flank;
            if (comboId == ViperActions.SwiftskinsSting.CanonicalId)
                return Rear;
        }

        return None;
    }
}
