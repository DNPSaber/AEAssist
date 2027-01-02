using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using static AEAssist.ACR.MachinistAI.MachinistPolicy;

namespace AEAssist.ACR.MachinistAI;

/// <summary>自动人偶转场规划。只在临近最后一个能自然收尾的战技位时推演，平时仍按团辅安排。</summary>
internal static class MachinistQueenPlanner
{
    public static MachinistQueenDispatch? PlanTransition(
        in MachinistContext ctx, in MachinistMiniState state, ActionCatalogEntry? nextGcd)
    {
        if (state.Level < MachinistJobFacts.AutomatonQueenLevel)
            return null;

        var finishMs = (state.Level >= MachinistJobFacts.QueensGambitLevel
            ? MachinistOverdrive.LastHitMs : MachinistOverdrive.PileBunkerMs) + ctx.TimingMarginMs;
        // 本拍的另一插仍属本次规划。下一拍战技与解锁须分别等到采样帧。
        var nextWeaveMs = ctx.NextWeaveDelayMs(forWildfire: false, afterGcd: true);
        var stopMs = state.EffectiveRemainingMs;
        if (stopMs >= finishMs + nextWeaveMs)
            return null;

        var terminal = stopMs == state.FightRemainingMs;
        // 连首击都来不及时，把最后的插槽让给能直接命中的能力技。
        var firstHitMs = MachinistOverdrive.FirstHitMs + ctx.TimingMarginMs;
        if (stopMs <= firstHitMs)
            return default(MachinistQueenDispatch);

        // 普通暂离的最后 7.5 秒仍要留电。只有明确后面再无首击机会时，才越过这层保护。
        var hold = !terminal && stopMs <= DowntimeQueenHoldMs;
        var overcap = state.Battery + state.BatteryGainBeforeWeave > MachinistJobFacts.GaugeMax;
        if (overcap && !hold)
            return null;

        var resumeMs = !terminal && stopMs == state.NextDowntimeInMs ? ctx.DowntimeEndInMs(stopMs) : null;
        if (hold && (resumeMs is null || state.FightRemainingMs == int.MaxValue))
            return default(MachinistQueenDispatch);
        if (terminal || ShouldSpendBeforeReturn(in ctx, in state, nextGcd, resumeMs, firstHitMs, finishMs, hold))
        {
            // 即使下一拍还未溢电，后续回电也可能迫使人偶在无法完整收尾时出场。
            // 只在最后一个可完整收尾的插槽抢在枪管和爆发药前，野火配对仍由规则表优先处理。
            var lastFullWeave = stopMs >= finishMs && NextWeaveLosesFinish(in ctx, in state, finishMs);
            return new MachinistQueenDispatch(overcap || lastFullWeave, true);
        }

        // 能完整输出且不溢电时沿用团辅策略。预告晚到且只能打部分时，带电回场。
        return stopMs >= finishMs ? null : default(MachinistQueenDispatch);
    }

    private static bool NextWeaveLosesFinish(in MachinistContext ctx, in MachinistMiniState state, long finishMs)
    {
        var nextWeave = ctx.NextWeaveDelayMs(forWildfire: false);
        if (ctx.HasSecondWeave && ctx.WillUseBurstPotion)
        {
            // 药锁长于普通能力技。解锁后放不下召唤时，下一次机会要等战技后。
            nextWeave = Math.Max(nextWeave, ctx.AtSample(BurstPotionGuard.AnimationLockMs));
            var lockMs = ctx.Frame.ExecutionWindow.WeaveLockBudgetMs ?? MachinistContext.DefaultWeaveLockBudgetMs;
            if (nextWeave + lockMs + ctx.TimingMarginMs >= ctx.OgcdNextGcdMs)
                nextWeave = ctx.NextWeaveDelayMs(forWildfire: false, afterGcd: true);
        }
        var nextFinish = finishMs + nextWeave;
        var stop = state.EffectiveRemainingMs;
        if (stop >= nextFinish)
            return false;
        if (state.FightRemainingMs < nextFinish || stop != state.NextDowntimeInMs)
            return true;

        // 时间轴只锁玩家时人偶仍可攻击。外部提示只提供停手起点时沿用原有停手边界。
        return ctx.DowntimeEndInMs(stop, targetOnly: true) is { } restart
            ? restart >= nextFinish : !ctx.Timeline.HasFacts;
    }

    private static bool ShouldSpendBeforeReturn(
        in MachinistContext ctx, in MachinistMiniState state, ActionCatalogEntry? nextGcd, long? resumeMs,
        long firstHitMs, long finishMs, bool hold)
    {
        var budget = MachinistJobFacts.GaugeMax - state.Battery;
        var forecast = new BatteryForecast(in ctx, in state);
        var normalMs = ctx.NextNormalGcdDurationMs;
        var lockMs = ctx.Frame.ExecutionWindow.WeaveLockBudgetMs ?? MachinistContext.DefaultWeaveLockBudgetMs;
        var unlockDelay = ctx.AtSample(lockMs);
        var now = ctx.EffectiveNowMs;
        long stop = state.EffectiveRemainingMs;
        long at = state.GcdRemainingMs;
        long unlockedAt = 0;
        bool? lastPartial = null;
        while (true)
        {
            // 第一拍复用实际选招，后续只在可攻击时推进战技。短暂停手不会刷新战技复唱或动作锁。
            while (at < stop)
            {
                var action = at == state.GcdRemainingMs ? nextGcd : forecast.Next(at);
                budget -= forecast.Spend(action, at);
                if (budget < 0 && !hold && lastPartial is null)
                    return true;
                unlockedAt = at + unlockDelay;
                at += action == MachinistActions.HeatShot || action == MachinistActions.Crossbow
                    ? MachinistJobFacts.BlazingGcdMs : normalMs;
            }

            if (resumeMs is not { } resume || resume <= stop)
                return !hold && budget < 0;
            if (resume >= state.FightRemainingMs - firstHitMs)
                return lastPartial ?? state.FightRemainingMs != int.MaxValue;

            stop = Math.Min(ctx.Timeline.NextDowntimeStartMs(now, now + resume) - now ?? long.MaxValue,
                state.FightRemainingMs);
            if (stop <= resume)
                return !hold && budget < 0;
            at = Math.Max(at, resume);
            var weave = Math.Max(unlockedAt, resume);
            if (at - weave <= lockMs + ctx.TimingMarginMs && at < stop)
            {
                // 回场前一拍放不下人偶，须等首个战技结算并解锁。
                budget -= forecast.Spend(forecast.Next(at), at);
                unlockedAt = weave = at + unlockDelay;
                at += normalMs;
                if (!ctx.CanWeaveAfterNormalGcd)
                {
                    // 两次锁占满整拍，后续普通战技也没有可靠插槽。未知终战时只加算紧跟的第二拍。
                    if (at < stop)
                        budget -= forecast.Spend(forecast.Next(at), at);
                    return state.FightRemainingMs != int.MaxValue || budget < 0;
                }
            }

            // 本段能打满时，若回场第一插的人偶也会在下次转场丢失末击，继续核算这段的回电。
            // 只看目标确实消失的区间，行动锁或能赶在末击前回场都不能据此提前花电。
            if (state.EffectiveRemainingMs >= finishMs && stop - weave < finishMs)
            {
                if (stop == state.FightRemainingMs)
                    return true;
                if (ctx.DowntimeEndInMs(stop, targetOnly: true) >= weave + finishMs)
                {
                    resumeMs = ctx.DowntimeEndInMs(stop);
                    continue;
                }
            }

            if (stop - weave > firstHitMs)
            {
                if (stop == state.FightRemainingMs || stop - weave > DowntimeQueenHoldMs)
                    return !hold && budget < 0;

                // 这段只能打出首击，若后面再无机会，它自己便是最后一段，届时可以解除暂离保护。
                lastPartial = !hold && budget < 0;
            }
            if (stop == state.FightRemainingMs)
                return lastPartial ?? true;
            resumeMs = ctx.DowntimeEndInMs(stop);
        }
    }

    /// <summary>只存当前帧可见的回转和连击，按可打的战技位扣除工具占用。不会修改量谱或实际选招。</summary>
    private struct BatteryForecast
    {
        private long _anchorMs;
        private long _sawMs;
        private long _drillReadyMs;
        private long _drillCapMs;
        private long _excavatorUntil;
        private long _fullMetalUntil;
        private long _comboUntil;
        private int _combo;
        private readonly bool _isPack;
        private readonly bool _canCombo;
        private readonly bool _canExcavate;
        private readonly long _heatUntil;

        public BatteryForecast(in MachinistContext ctx, in MachinistMiniState state)
        {
            var frame = ctx.Frame;
            var target = ctx.Attack.NativeTarget;
            _anchorMs = ReadyForGcd(frame, MachinistActions.Anchor, target, state.AnchorCdMs)
                ? state.AnchorCdMs : long.MaxValue;
            _sawMs = ReadyForGcd(frame, MachinistActions.ChainSaw, target, state.ChainSawCdMs)
                ? state.ChainSawCdMs : long.MaxValue;
            _isPack = state.IsPack;
            // 首层可以占用连击的位置，只有满层会抢在飞锯前面。群攻没有连击，也不做满钻保护。
            var drill = FrameQuery.Action(frame, MachinistActions.Drill.Key);
            _drillReadyMs = !_isPack && drill?.CooldownRemainingMs is { } readyMs
                && ReadyForGcd(frame, MachinistActions.Drill, target, readyMs)
                ? readyMs : long.MaxValue;
            _drillCapMs = state.Level >= MachinistJobFacts.EnhancedDrillLevel
                && state.DrillCharges == 0 && state.DrillNextChargeMs < int.MaxValue
                ? (long)state.DrillNextChargeMs + MachinistJobFacts.DrillRecastMs
                : DrillChargeCapMs(drill);
            _canExcavate = state.CanExcavate;
            _excavatorUntil = _canExcavate
                ? FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, MachinistJobFacts.ExcavatorReady) ?? 0
                : 0;
            _fullMetalUntil = state.FullMetalLeftMs;
            var stacks = StatusQuery.OwnedStacks(frame, frame.Player.ObjectId, MachinistJobFacts.OverheatedStatus) is > 0 and var ownedStacks
                ? ownedStacks
                : MachinistJobFacts.OverheatStacks;
            _heatUntil = state.IsOverheated && !ctx.IsLastOverheatStackSpent
                ? Math.Min(ctx.Gauge.OverheatRemainingMs, state.GcdRemainingMs + stacks * MachinistJobFacts.BlazingGcdMs)
                : 0;
            _canCombo = !state.IsPack && ReadyForGcd(frame, MachinistActions.Split, target, state.GcdMs)
                && ReadyForGcd(frame, MachinistActions.Slug, target, state.GcdMs)
                && ReadyForGcd(frame, MachinistActions.Clean, target, state.GcdMs);
            _comboUntil = frame.Player.Combo?.RemainingMs ?? 0;
            _combo = frame.Player.Combo?.LastActionId switch
            {
                MachinistJobFacts.HeatedSplitShot => 1,
                MachinistJobFacts.HeatedSlugShot => 2,
                _ => 0
            };
        }

        public readonly ActionCatalogEntry? Next(long at)
        {
            if (at < _heatUntil)
                return MachinistActions.HeatShot;
            if (_isPack && at < _fullMetalUntil)
                return MachinistActions.FullMetal;
            var drillReady = at >= _drillReadyMs;
            if (PickPriorityTool(_isPack, at >= _anchorMs, at >= _sawMs, at < _excavatorUntil,
                    drillReady && at >= _drillCapMs) is { } tool)
                return tool;
            if (at < _fullMetalUntil)
                return MachinistActions.FullMetal;
            if (drillReady)
                return MachinistActions.Drill;
            if (!_canCombo)
                return null;
            return (at < _comboUntil ? _combo : 0) switch
            {
                1 => MachinistActions.Slug,
                2 => MachinistActions.Clean,
                _ => MachinistActions.Split
            };
        }

        public int Spend(ActionCatalogEntry? action, long at)
        {
            if (action == MachinistActions.Anchor)
                _anchorMs = at + MachinistJobFacts.AirAnchorRecastMs;
            else if (action == MachinistActions.ChainSaw)
            {
                _sawMs = at + MachinistJobFacts.ChainSawRecastMs;
                if (_canExcavate)
                    _excavatorUntil = at + MachinistJobFacts.ReadyDurationMs;
            }
            else if (action == MachinistActions.Drill)
            {
                // 满层打掉一发还有一层；只剩一层时用掉它，原本的满层时刻就变成首层时刻。
                _drillReadyMs = _drillCapMs == long.MaxValue ? at + MachinistJobFacts.DrillRecastMs : _drillCapMs;
                if (_drillCapMs < long.MaxValue - MachinistJobFacts.DrillRecastMs)
                    _drillCapMs = Math.Max(at, _drillCapMs) + MachinistJobFacts.DrillRecastMs;
            }
            else if (action == MachinistActions.Excavator)
                _excavatorUntil = 0;
            else if (action == MachinistActions.FullMetal)
                _fullMetalUntil = 0;
            else if (action == MachinistActions.Slug || action == MachinistActions.Split)
            {
                _combo = action == MachinistActions.Slug ? 2 : 1;
                _comboUntil = at + MachinistJobFacts.ComboDurationMs;
            }
            else if (action == MachinistActions.Clean)
                _combo = 0;
            return BatteryGain(action);
        }
    }
}
