using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist.ACR.RedMageAI;

/// <summary>倒计时起手计划：满级自定义起手预读赤暴雷并按固定序列爆发，常规起手按等级选择预读魔法。</summary>
internal static class RedMageOpener
{
    internal const string AutoPull = "countdown-pull";
    private const string PrecastStep = "precast-spell";
    private const int PullLeadMs = 5200;
    private const int CustomLeadMs = 4500;
    private static readonly ActionCatalogEntry[] Sequence = [VeraeroIII, Fleche, GrandImpact, ContreSixte, Swiftcast, VeraeroIII, Embolden, Manafication, EnchantedRiposte, CorpsACorps, EnchantedZwerchhau, Engagement, EnchantedRedoublement, Verflare, Engagement, CorpsACorps, Scorch, Prefulgence, ViceOfThorns, Resolution];

    public static PlanDefinition Build() => PlanDefinition.Create(
            "redmage-countdown", PlanKind.Opener, PlanActivationPolicy.Countdown)
        .WithoutResolverFallback()
        .WithSteps([
            new("prepare-acceleration", CountdownOffsetMs: 15_000),
            new(PrecastStep, CountdownOffsetMs: PullLeadMs),
            new("burst-0"),
            new("burst-1"),
            new("burst-potion"),
            .. Enumerable.Range(2, Sequence.Length - 2).Select(i => new PlanStepDeclaration($"burst-{i}"))
        ]).WithCallback(Advance);

    private static PlanStepResult Advance(ICombatFrame frame, IPlanContext context)
    {
        if (!RedMagePolicy.TryState(frame, out var level, out var gauge))
            return PlanStepResult.Complete;
        var custom = RedMagePolicy.ReadBoolSetting(context, RedMageSettings.CustomOpener);
        if (context.StepKey == "burst-potion")
        {
            if (!custom || level < 100 || frame.BurstDisabled
                || !RedMagePolicy.ReadBoolSetting(context, AutoPull))
                return PlanStepResult.Complete;
            if (frame.Encounter.InCombat != true)
                return PlanStepResult.Wait;
            if (!RedMagePolicy.ReadBoolSetting(context, RedMageSettings.Potion, false)
                || !TargetQuery.TryAttackTarget(frame, out var aimed, out _, SpellRange)
                || !BurstPotionGuard.CanUse(frame, Potion.Key, in aimed, long.MaxValue, long.MaxValue))
                return PlanStepResult.Skip;
            return PlanStepResult.Execute(IntentBuild.Potion(Potion.Key).Intent);
        }
        if (context.StepKey.StartsWith("burst-", StringComparison.Ordinal))
        {
            if (!custom || level < 100 || frame.BurstDisabled
                || !RedMagePolicy.ReadBoolSetting(context, AutoPull))
                return PlanStepResult.Complete;
            if (frame.Encounter.InCombat != true) return PlanStepResult.Wait;
            var index = int.Parse(context.StepKey.AsSpan(6), System.Globalization.CultureInfo.InvariantCulture);
            if (index == 0 && FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, DualcastStatus) is not > 0)
                return PlanStepResult.Wait;
            if (index == 2 && FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, GrandImpactReadyStatus) is not > 0)
                return PlanStepResult.Skip;
            if (index == 5
                && FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, SwiftcastStatus) is not > 0
                && FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, DualcastStatus) is not > 0)
                return PlanStepResult.Wait;
            var action = Sequence[index];
            var corpsInRange = !TargetQuery.TryAttackTarget(frame, out var corpsTarget, out _, SpellRange)
                || DamageDashRangeGuard.Allows(frame, FrameQuery.HitboxDistanceYalms(frame.Player, corpsTarget));
            if ((action.Key == CorpsACorps.Key && (!RedMagePolicy.ReadBoolSetting(context, RedMageSettings.Corps)
                    || frame.WorldHints.IsDashSafe == false
                    || frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement
                    || !corpsInRange
                    || (frame.Player.IsMoving == true
                        && RedMagePolicy.ReadBoolSetting(context, RedMageSettings.HoldDisplacementWhileMoving, true))
                    || !RedMagePolicy.CanSpendCharge(frame, action, RedMagePolicy.ReadBoolSetting(context, RedMageSettings.ReserveCorps, false))))
                || (action.Key == Engagement.Key && (!RedMagePolicy.ReadBoolSetting(context, RedMageSettings.Engage)
                    || !RedMagePolicy.CanSpendCharge(frame, action, RedMagePolicy.ReadBoolSetting(context, RedMageSettings.ReserveDisplace, false)))))
                return PlanStepResult.Skip;
            if (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, ManaficationStatus) > 0)
                action = index switch { 8 => RangedRiposte, 10 => RangedZwerchhau, 12 => RangedRedoublement, _ => action };
            // 手动或普通循环已经开启魔源化时，不再等第二次冷却。
            if (index == 7 && (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, MagickedSwordplayStatus) > 0
                || FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, ManaficationStatus) > 0
                || FrameQuery.Action(frame, Manafication.Key)?.CooldownRemainingMs > 80_000))
                return PlanStepResult.Skip;
            if (index == 8
                && FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, MagickedSwordplayStatus) is not > 0
                && FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, ManaficationStatus) is not > 0)
            {
                if (FrameQuery.Action(frame, Manafication.Key)?.CooldownRemainingMs > 100_000)
                    return PlanStepResult.Wait;
                if (gauge.BlackMana < 50 || gauge.WhiteMana < 50)
                    return PlanStepResult.Complete;
            }
            var self = index is 4 or 6 or 7;
            var gcd = index is 0 or 2 or 5 or 8 or 10 or 12 or 13 or 16 or 19;
            if (!TargetQuery.TryAttackTarget(frame, out var aimed, out var enemy, SpellRange)) return PlanStepResult.Complete;
            if (action.Key == CorpsACorps.Key && !RedMagePolicy.CanReach(frame, action, aimed, SpellRange))
                return PlanStepResult.Skip;
            if (action.Key == Engagement.Key && !RedMagePolicy.CanReach(frame, action, aimed, MeleeRange))
                return PlanStepResult.Skip;
            if (index is 8 or 10 or 12
                && action.Key != RangedRiposte.Key
                && action.Key != RangedZwerchhau.Key
                && action.Key != RangedRedoublement.Key
                && !TargetQuery.CanReach(frame, action.Key, aimed, MeleeRange))
                return PlanStepResult.Complete;
            // GCD 队列尚未开放时先声明槽位，宿主据此暂停步骤预算；真正可提交时再校验可用性。
            if ((!gcd || frame.ExecutionWindow.CanSubmitGcd) && !RedMagePolicy.Ready(frame, action, self ? null : enemy))
                return PlanStepResult.Wait;
            return PlanStepResult.Execute(gcd ? IntentBuild.Gcd(action.Key).Intent : self
                ? IntentBuild.Ogcd(action.Key, target: ActionTarget.Self).Intent : IntentBuild.Ogcd(action.Key).Intent);
        }
        if (frame.Encounter.InCombat == true || FrameQuery.IsCurrentTargetInCombat(frame))
            return PlanStepResult.Complete;

        if (!RedMagePolicy.ReadBoolSetting(context, AutoPull)
            || frame.Player.IsMoving == true || frame.Player.IsCasting == true
            || FrameQuery.CannotHardcast(frame)
            || !TargetQuery.TryAttackTarget(frame, out _, out var target, SpellRange))
            return PlanStepResult.Skip;

        if (context.StepKey == "prepare-acceleration")
        {
            if (!custom || level < 100 || frame.BurstDisabled
                || frame.Encounter.CountdownRemainingMs is not (> 11_000 and <= 15_000)
                || FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, AccelerationStatus) > 0
                || FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, GrandImpactReadyStatus) > 0
                || !RedMagePolicy.Ready(frame, Acceleration))
                return PlanStepResult.Skip;
            return PlanStepResult.Execute(new(Acceleration.Key, ActionKind.Ogcd, ActionLane.Ogcd,
                ActionTarget.Self, PrePull: true));
        }

        var opener = custom && level >= 100 && !frame.BurstDisabled ? VerthunderIII : PickOpenerSpell(frame, level, target);
        if (opener is not { } spell)
            return PlanStepResult.Skip;

        var remaining = frame.Encounter.CountdownRemainingMs ?? frame.ExecutionWindow.PrePullOpenMs;
        var castMs = FrameQuery.Action(frame, spell.Key)?.CastTimeMs ?? LongSpellCastMs;
        var lead = Math.Min(custom ? CustomLeadMs : PullLeadMs, castMs + (frame.ExecutionWindow.EstimatedLatencyMs ?? 0));
        if (remaining > lead)
            return PlanStepResult.Wait;

        return PlanStepResult.Execute(IntentBuild.Gcd(spell.Key, prePull: true).Intent);
    }

    private static ActionCatalogEntry? PickOpenerSpell(ICombatFrame frame, byte level, ulong? target)
    {
        if (level >= VeraeroIIILevel && RedMagePolicy.Ready(frame, VeraeroIII, target))
            return VeraeroIII;
        if (level >= VerthunderIIILevel && RedMagePolicy.Ready(frame, VerthunderIII, target))
            return VerthunderIII;
        if (level >= VeraeroLevel && RedMagePolicy.Ready(frame, Veraero, target))
            return Veraero;
        if (level >= VerthunderLevel && RedMagePolicy.Ready(frame, Verthunder, target))
            return Verthunder;
        if (level >= JoltIIILevel && RedMagePolicy.Ready(frame, JoltIII, target))
            return JoltIII;
        if (level >= JoltIILevel && RedMagePolicy.Ready(frame, JoltII, target))
            return JoltII;
        if (level >= JoltLevel && RedMagePolicy.Ready(frame, Jolt, target))
            return Jolt;
        return null;
    }
}
