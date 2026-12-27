using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Simulation;
using Xunit;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B15b 独立职业实验验收（默认关闭、每项独立开关、单项失败关闭单项）：
/// ① 黑魔双点/第二锚点延迟开纹：两锚点有效区间、实际位移/落点、停稳防抖、按段加速收益与回退；
/// ② 武士回返预留：脱离前 1–2 GCD 保留回返的证明条件、不空等/不丢次数/不冲突爆发窗与回退；
/// ③ 武士自动默想（完整闭环）：Always/IdleOgcd 准入、每跳 3s 收益、截止退出、ChannelGuard 旧防抖释放、
///    提前回场首个 GCD 不晚于未引导对照、手动默想不被取消、必要减伤让权；
/// ④ 武士夜天：默认关闭、有效目标 5y/后跳安全/10 剑气/双动作两插槽门控与触发计数；
/// ⑤ 模拟器默想建模：每跳 +10 剑气/+1 剑压（上限 3 层、5 跳）、动作主动打断、到期停止；
/// ⑥ 指标记录 caseId/variant/seed/opportunityId/enabledStrategy/triggerCount（写 artifacts/collaboration/b15b-experiments.json）。
/// </summary>
[Collection("CoreLogger Dalamud sink")]
public sealed class CollaborationExperimentTests
{
    private const string SamKaeshi = "experiment-kaeshi-reserve";
    private const string SamMeditate = "experiment-meditate";
    private const string SamYaten = "experiment-yaten";
    private const string BlmDouble = "experiment-double-ley-lines";

    private const uint FugetsuStatus = 1298;
    private const uint FukaStatus = 1299;
    private const uint TsubameGaeshiReadyStatus = 4216;
    private const uint FeintStatus = 1195;

    private const uint HakazeId = 7477;
    private const uint GyofuId = 36963;
    private const uint HakazeCanonicalId = 7477;
    private const uint ShintenId = 7490;
    private const uint ThirdEyeId = 7498;

    private static readonly uint[] GcdActionIds =
    [
        7477, 36963, 7478, 7479, 7480, 7481, 7482, 7486, 7483, 25780, 7484, 7485,
        7489, 7488, 7487, 36965, 36966, 16485, 16486, 36967, 36968, 25781, 25782,
    ];

    // ── ① 开关声明与默认状态 ──

    [Fact]
    public void ExperimentSwitches_AreDeclaredDefaultOff_AndKeepExistingOverlayControls()
    {
        var sam = SamExperiment.Freeze();
        foreach (var key in new[] { SamKaeshi, SamMeditate, SamYaten })
        {
            var setting = Assert.Single(sam.Ui!.Settings, s => s.Key == key);
            Assert.Equal(UiControlKind.Toggle, setting.Kind);
            Assert.False(setting.DefaultValue.Bool, $"Experiment switch {key} must default off.");
            Assert.DoesNotContain(sam.Ui.Controls, c => c.Key == key);
        }

        var blm = BlmExperiment.Freeze();
        var blmSetting = Assert.Single(blm.Ui!.Settings, s => s.Key == BlmDouble);
        Assert.Equal(UiControlKind.Toggle, blmSetting.Kind);
        Assert.False(blmSetting.DefaultValue.Bool, "BLM double-anchor switch must default off.");
        Assert.DoesNotContain(blm.Ui.Controls, c => c.Key == BlmDouble);

        // 既有公开浮层控制键不变（新增实验项不得改变玩家控制面）。
        Assert.DoesNotContain("experiment-double-ley-lines", blm.Ui.Controls.Select(c => c.Key));
    }

    [Fact]
    public void SamuraiExperimentFacts_DefaultOff_ReportStrategyOffAndZeroTriggers()
    {
        var frozen = SamExperiment.Freeze();
        SamExperiment.Reset(frozen);
        var frame = SamExperiment.Frame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None));
        var lifecycle = SamExperiment.Lifecycle(null, out var sink);
        frozen.Update?.Invoke(frame, lifecycle);

        Assert.Equal("off", sink.Text("sam.experiment.kaeshi_reserve_strategy"));
        Assert.Equal("off", sink.Text("sam.experiment.meditate_strategy"));
        Assert.Equal("off", sink.Text("sam.experiment.yaten_strategy"));
        Assert.Equal(0, sink.Int64("sam.experiment.kaeshi_reserve_triggers"));
        Assert.Equal(0, sink.Int64("sam.experiment.meditate_triggers"));
        Assert.Equal(0, sink.Int64("sam.experiment.meditate_ticks"));
        Assert.Equal(0, sink.Int64("sam.experiment.yaten_triggers"));
    }

    // ── ② 武士回返预留 ──

    [Fact]
    public void KaeshiReserve_DefaultOff_UsesReadyKaeshiImmediately()
    {
        var frozen = SamExperiment.Freeze();
        SamExperiment.Reset(frozen);
        var ctx = new ResolverContext(1, default);
        var frame = KaeshiFrame(frozen, KaeshiHints(ReserveMovePlan()));
        var result = frozen.ResolverHandlers["Gcd:samurai-gcd"](frame, ctx);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal("kaeshi-setsugekka", result.Intent.ActionKey.Value);
    }

    [Fact]
    public void KaeshiReserve_Enabled_HoldsKaeshiForMovement_ThenUsesItWhileMoving()
    {
        var frozen = SamExperiment.Freeze();
        SamExperiment.Reset(frozen);
        var settings = ExperimentSupport.Settings((SamKaeshi, true));
        var ctx = new ResolverContext(1, default, settings);
        var lifecycle = SamExperiment.Lifecycle(settings, out var sink);
        var plan = ReserveMovePlan();

        // 1. 静止、移动段 1–2 GCD 内开始、回返 20s 有效、射程内、无爆发冲突、有合法填充：保留回返，改打填充 GCD。
        var stationary = KaeshiFrame(frozen, KaeshiHints(plan), nowMs: 60_000);
        frozen.Update?.Invoke(stationary, lifecycle);
        var reserved = frozen.ResolverHandlers["Gcd:samurai-gcd"](stationary, ctx);
        Assert.Equal(ResolverOutcome.Execute, reserved.Outcome);
        Assert.NotEqual("kaeshi-setsugekka", reserved.Intent.ActionKey.Value);
        Assert.Equal("hakaze", reserved.Intent.ActionKey.Value);
        // 事实在每帧 Update 发布：解析触发后重新发布一帧再读取触发计数。
        frozen.Update?.Invoke(stationary, lifecycle);
        Assert.Equal("reserve-kaeshi-before-movement", sink.Text("sam.experiment.kaeshi_reserve_strategy"));
        Assert.Equal(1, sink.Int64("sam.experiment.kaeshi_reserve_triggers"));

        // 2. 同一连续预留窗口重复求值（同帧/连续帧）不重复计数。
        frozen.Update?.Invoke(stationary, lifecycle);
        var again = frozen.ResolverHandlers["Gcd:samurai-gcd"](stationary, ctx);
        Assert.Equal("hakaze", again.Intent.ActionKey.Value);
        Assert.Equal(1, sink.Int64("sam.experiment.kaeshi_reserve_triggers"));

        // 3. 移动期：回返仍就绪且在射程内 → 立即打出回返（保留到移动期的目的达成）。
        var moving = KaeshiFrame(frozen, KaeshiHints(plan), moving: true, nowMs: 62_000);
        frozen.Update?.Invoke(moving, lifecycle);
        var usedDuringMove = frozen.ResolverHandlers["Gcd:samurai-gcd"](moving, ctx);
        Assert.Equal("kaeshi-setsugekka", usedDuringMove.Intent.ActionKey.Value);
        Assert.Equal(1, sink.Int64("sam.experiment.kaeshi_reserve_triggers"));
    }

    [Fact]
    public void KaeshiReserve_FallsBackImmediately_WhenAnyProofIsMissing()
    {
        var frozen = SamExperiment.Freeze();

        void AssertFallsBack(CombatFrame frame, string scenario, bool enable = true)
        {
            SamExperiment.Reset(frozen);
            var settings = ExperimentSupport.Settings((SamKaeshi, enable));
            var ctx = new ResolverContext(1, default, settings);
            var lifecycle = SamExperiment.Lifecycle(settings, out var sink);
            frozen.Update?.Invoke(frame, lifecycle);
            var result = frozen.ResolverHandlers["Gcd:samurai-gcd"](frame, ctx);
            Assert.True(result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey.Value == "kaeshi-setsugekka",
                $"{scenario}: expected immediate Kaeshi fallback, got {result.Outcome}:{result.Intent.ActionKey.Value}");
            if (enable)
            {
                // 回退时不虚构触发次数。
                Assert.Equal(0, sink.Int64("sam.experiment.kaeshi_reserve_triggers"));
            }
        }

        // 无移动计划。
        AssertFallsBack(KaeshiFrame(frozen, new WorldHints { IsAvailable = true, IsPositionSafe = true }), "no-movement-plan");
        // 移动段在 2 GCD 之后（> 2 * 2500ms）才开始。
        AssertFallsBack(KaeshiFrame(frozen, KaeshiHints(ReserveMovePlan(startEarliestMs: 6_000, deadlineMs: 8_500))), "too-far-ahead");
        // 仅随机/未来前瞻位移段，不能证明。
        AssertFallsBack(KaeshiFrame(frozen, KaeshiHints(ReserveMovePlan(flags: MovementSegmentFlags.IsStochastic))), "stochastic-segment");
        AssertFallsBack(KaeshiFrame(frozen, KaeshiHints(ReserveMovePlan(flags: MovementSegmentFlags.IsFutureLookahead))), "future-lookahead");
        // 回返将在移动结束前过期（剩余 2.5s <= deadline 2.5s + 0.5s 余量）。
        AssertFallsBack(KaeshiFrame(frozen, KaeshiHints(ReserveMovePlan()), kaeshiRemainingMs: 2_500), "kaeshi-expires-before-move");
        // 移动后超出回返射程（5.5y + 2y > 6y）。
        AssertFallsBack(KaeshiFrame(frozen, KaeshiHints(ReserveMovePlan()), edgeDistance: 5.5f), "out-of-range-after-move");
        // 当前处于爆发窗（active raid buff）→ 不得为脱离预留而错过爆发。
        AssertFallsBack(
            KaeshiFrame(frozen, KaeshiHints(ReserveMovePlan()), extraStatuses: [new StatusSnapshot(1, 141, 1, 10_000, 1)]),
            "active-burst-window");
        // 无任何合法非回返填充 GCD → 不空等，按原顺序用掉。
        AssertFallsBack(KaeshiFrame(frozen, KaeshiHints(ReserveMovePlan()), extraOverride: DisableAllFillers), "no-filler");
        // 开关默认关闭：即使所有证据齐全也不预留。
        AssertFallsBack(KaeshiFrame(frozen, KaeshiHints(ReserveMovePlan())), "switch-off", enable: false);
    }

    [Fact]
    public void KaeshiReserve_KeepsPositionalsTrueNorthAndMitigationContract()
    {
        // 实验开启不得改写身位事实/真北/减伤选择（身位重排、真北、分队减伤保持）。
        var frozen = SamExperiment.Freeze();
        var frame = SamExperiment.Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.Setsu | SamuraiSen.Getsu, SamuraiKaeshi.None),
            statuses: [new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1), new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)],
            worldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true });
        var off = ExperimentSupport.Settings((SamKaeshi, false), (SamMeditate, false), (SamYaten, false));
        var on = ExperimentSupport.Settings((SamKaeshi, true), (SamMeditate, true), (SamYaten, true));
        var lifecycleOff = SamExperiment.Lifecycle(off, out var sinkOff);
        var lifecycleOn = SamExperiment.Lifecycle(on, out var sinkOn);

        SamExperiment.Reset(frozen);
        frozen.Update?.Invoke(frame, lifecycleOff);
        Assert.True(sinkOff.TryGet("melee.desired_positional", out var positionalOff));

        SamExperiment.Reset(frozen);
        frozen.Update?.Invoke(frame, lifecycleOn);
        Assert.True(sinkOn.TryGet("melee.desired_positional", out var positionalOn));
        Assert.Equal(positionalOff, positionalOn);

        // 无默想引导时，减伤选择与开关无关（同一目标/请求下结果一致）。
        var request = new MitigationRequest(ExperimentSupport.Enemy, 42, 7_000);
        var offMit = frozen.Mitigation!(frame, new ResolverContext(1, default, off), request);
        var onMit = frozen.Mitigation!(frame, new ResolverContext(1, default, on), request);
        Assert.Equal(offMit?.ActionKey, onMit?.ActionKey);
    }

    // ── ③ 武士自动默想（单元） ──

    [Fact]
    public void Meditate_DefaultOff_NeverStartsAutomatically_AndManualMeditateStaysProtected()
    {
        var frozen = SamExperiment.Freeze();

        // 默认关闭：即使处于已知长无目标窗口且默想就绪，也不自动起手。
        SamExperiment.Reset(frozen);
        var idle = MeditateIdleFrame(frozen);
        var ctxOff = new ResolverContext(1, default);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Always:samurai-idle-ogcd"](idle, ctxOff).Outcome);

        // 开启但当前为手动默想（状态 1231 存在、无自动选择记录）：Always 不接管，GCD/oGCD 仍 StopLane（手动不被取消）。
        SamExperiment.Reset(frozen);
        var settings = ExperimentSupport.Settings((SamMeditate, true));
        var ctxOn = new ResolverContext(1, default, settings);
        var manual = MeditateIdleFrame(frozen, statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 10_000, 1)]);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Always:samurai-idle-ogcd"](manual, ctxOn).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, frozen.ResolverHandlers["Gcd:samurai-gcd"](manual, ctxOn).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, frozen.ResolverHandlers["Ogcd:samurai-ogcd"](manual, ctxOn).Outcome);

        // 手动默想在“目标恢复”帧仍保持保护：不因自动实验把状态当作自动通道而放行。
        var manualTargetBack = MeditateIdleFrame(frozen, statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 10_000, 1)], targetAttackable: true);
        Assert.Equal(ResolverOutcome.StopLane, frozen.ResolverHandlers["Gcd:samurai-gcd"](manualTargetBack, ctxOn).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, frozen.ResolverHandlers["Ogcd:samurai-ogcd"](manualTargetBack, ctxOn).Outcome);
    }

    [Fact]
    public void Meditate_StartsOnlyWithKnownWindowAndOneUsefulUncappedTick()
    {
        var frozen = SamExperiment.Freeze();
        var settings = ExperimentSupport.Settings((SamMeditate, true));
        var ctx = new ResolverContext(1, default, settings);
        var always = frozen.ResolverHandlers["Always:samurai-idle-ogcd"];

        ResolverResult Resolve(CombatFrame frame)
        {
            SamExperiment.Reset(frozen);
            return always(frame, ctx);
        }

        // 1. 已知 12s 无目标窗口、0 剑气 0 剑压 → 至少 3 跳有效收益，带 AllowIdleOgcd 起手。
        var ok = Resolve(MeditateIdleFrame(frozen, nowMs: 5_000));
        Assert.Equal(ResolverOutcome.Execute, ok.Outcome);
        Assert.Equal("meditate", ok.Intent.ActionKey.Value);
        Assert.True(ok.Intent.AllowIdleOgcd);

        // 2. 窗口未知（无时间轴、无世界提示）→ 不启动。
        Assert.Equal(ResolverOutcome.NoDecision,
            Resolve(MeditateIdleFrame(frozen, hints: new WorldHints { IsAvailable = true, IsPositionSafe = true })).Outcome);
        // 3. 窗口过短：3000ms 首跳 + 350ms 退出余量放不下 → 不启动。
        Assert.Equal(ResolverOutcome.NoDecision,
            Resolve(MeditateIdleFrame(frozen, hints: MeditateHints(windowMs: 3_200, maxStationaryMs: 3_200))).Outcome);
        // 4. 必须移动截止过短（纯驻留 3200ms）→ 不启动。
        Assert.Equal(ResolverOutcome.NoDecision,
            Resolve(MeditateIdleFrame(frozen, hints: MeditateHints(windowMs: 12_000, maxStationaryMs: 3_200))).Outcome);
        // 5. 移动中 / 位置不安全 / 禁移机制 → 不启动。
        Assert.Equal(ResolverOutcome.NoDecision, Resolve(MeditateIdleFrame(frozen, moving: true)).Outcome);
        Assert.Equal(ResolverOutcome.NoDecision,
            Resolve(MeditateIdleFrame(frozen, hints: MeditateHints(12_000, 12_000, isPositionSafe: false))).Outcome);
        Assert.Equal(ResolverOutcome.NoDecision,
            Resolve(MeditateIdleFrame(frozen, hints: MeditateHints(12_000, 12_000, specialMode: WorldSpecialMode.NoMovement))).Outcome);
        // 6. 仍有可攻击目标（目标可选）→ 不是无目标窗口，不启动。
        Assert.Equal(ResolverOutcome.NoDecision, Resolve(MeditateIdleFrame(frozen, targetAttackable: true)).Outcome);
        // 7. 剑气/剑压都已满 → 没有任何未溢出的有效跳，不启动。
        Assert.Equal(ResolverOutcome.NoDecision,
            Resolve(MeditateIdleFrame(frozen, gauge: new SamuraiGauge(100, 3, SamuraiSen.None, SamuraiKaeshi.None))).Outcome);
        // 8. 剑气满但剑压 2 层：仍有一跳有效（+1 剑压），若窗口足够则启动。
        var oneUseful = Resolve(MeditateIdleFrame(frozen, gauge: new SamuraiGauge(100, 2, SamuraiSen.None, SamuraiKaeshi.None)));
        Assert.Equal(ResolverOutcome.Execute, oneUseful.Outcome);
        Assert.Equal("meditate", oneUseful.Intent.ActionKey.Value);
        // 9. 默想未就绪（冷却/未解锁）→ 不启动。
        Assert.Equal(ResolverOutcome.NoDecision,
            Resolve(MeditateIdleFrame(frozen, actionOverride: NotReady("meditate"))).Outcome);
        // 10. 目标死亡/非战斗（无 InCombat）不可能起手（Always 仅在战斗中扫描；帧构造保证 InCombat=true，此由真机宿主约束）。
    }

    [Fact]
    public void Meditate_AutoChannel_ProtectsUntilExit_ThenReleasesForFirstGcd_AndManualStillProtected()
    {
        var frozen = SamExperiment.Freeze();
        var settings = ExperimentSupport.Settings((SamMeditate, true));
        var ctx = new ResolverContext(1, default, settings);
        var always = frozen.ResolverHandlers["Always:samurai-idle-ogcd"];
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];

        SamExperiment.Reset(frozen);
        // 帧 1：空闲窗口选中默想（IdleOgcd 通道）；尚无历史/状态。
        var frame1 = MeditateIdleFrame(frozen, nowMs: 5_000);
        Assert.Equal("meditate", always(frame1, ctx).Intent.ActionKey.Value);

        // 帧 2：宿主已受理并记账（Submitted），状态 1231 落地，但目标仍未恢复。
        var frame2 = MeditateIdleFrame(frozen, nowMs: 5_100, statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 14_500, 1)],
            executionHistory: SamExperiment.History(SamExperiment.MeditateSubmitted(5_050)));
        var lifecycle = SamExperiment.Lifecycle(settings, out var sink);
        frozen.Update?.Invoke(frame2, lifecycle);
        Assert.Equal("auto-meditate-idle-window", sink.Text("sam.experiment.meditate_strategy"));
        Assert.Equal(1, sink.Int64("sam.experiment.meditate_triggers"));
        Assert.Equal(0, sink.Int64("sam.experiment.meditate_exits"));
        Assert.Equal(ResolverOutcome.NoDecision, always(frame2, ctx).Outcome);
        // 自动保持期间：普通 GCD/oGCD 仍被通道守卫挂起（保护引导）。
        Assert.Equal(ResolverOutcome.StopLane, gcd(frame2, ctx).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, ogcd(frame2, ctx).Outcome);

        // 帧 3：目标提前恢复可攻击（状态尚未消失）→ 立即撤销自动保持；首个合法 GCD 不被旧启动防抖/状态阻塞。
        var frame3 = MeditateIdleFrame(frozen, nowMs: 5_600, targetAttackable: true,
            statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 14_000, 1)],
            executionHistory: SamExperiment.History(SamExperiment.MeditateSubmitted(5_050)),
            gauge: new SamuraiGauge(10, 1, SamuraiSen.None, SamuraiKaeshi.None));
        frozen.Update?.Invoke(frame3, lifecycle);
        Assert.Equal(1, sink.Int64("sam.experiment.meditate_exits"));
        Assert.Equal(1, sink.Int64("sam.experiment.meditate_triggers"));
        var firstGcd = gcd(frame3, ctx);
        Assert.Equal(ResolverOutcome.Execute, firstGcd.Outcome);
        Assert.NotEqual("meditate", firstGcd.Intent.ActionKey.Value);
        Assert.Contains(firstGcd.Intent.ActionKey.Value, new[] { "hakaze", "jinpu", "shifu", "gekko", "kasha", "enpi" });
        Assert.Equal(ResolverOutcome.NoDecision, always(frame3, ctx).Outcome);

        // 帧 4：首个 GCD 出手后状态消失（动作打断）→ 按观测到的资源增量结算每跳收益并清理。
        var frame4 = MeditateIdleFrame(frozen, nowMs: 5_700, targetAttackable: true,
            statuses: [], gauge: new SamuraiGauge(10, 1, SamuraiSen.None, SamuraiKaeshi.None));
        frozen.Update?.Invoke(frame4, lifecycle);
        Assert.Equal(1, sink.Int64("sam.experiment.meditate_ticks"));
        Assert.Equal(1, sink.Int64("sam.experiment.meditate_triggers"));
        Assert.Equal(1, sink.Int64("sam.experiment.meditate_exits"));

        // 对照：手动默想（无自动选择/受理记录）在同样“目标恢复 + 状态仍在”的帧继续被保护，不自动取消。
        SamExperiment.Reset(frozen);
        var manual = MeditateIdleFrame(frozen, nowMs: 5_600, targetAttackable: true,
            statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 14_000, 1)]);
        frozen.Update?.Invoke(manual, lifecycle);
        Assert.Equal(ResolverOutcome.StopLane, gcd(manual, ctx).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, ogcd(manual, ctx).Outcome);
    }

    [Fact]
    public void Meditate_ExitsWhenNextTickWouldCrossDeadline_ReleasingGuardBeforeTargetReturn()
    {
        var frozen = SamExperiment.Freeze();
        var settings = ExperimentSupport.Settings((SamMeditate, true));
        var ctx = new ResolverContext(1, default, settings);
        var always = frozen.ResolverHandlers["Always:samurai-idle-ogcd"];
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];

        SamExperiment.Reset(frozen);
        // 选择 + 受理：窗口在 now=5_000 时还有 9_000ms（目标 14_000 恢复）。
        var selected = MeditateIdleFrame(frozen, nowMs: 5_000, hints: MeditateHints(windowMs: 9_000, maxStationaryMs: 9_000));
        Assert.Equal("meditate", always(selected, ctx).Intent.ActionKey.Value);

        var lifecycle = SamExperiment.Lifecycle(settings, out var sink);
        var claimed = MeditateIdleFrame(frozen, nowMs: 5_100, hints: MeditateHints(windowMs: 8_900, maxStationaryMs: 8_900),
            statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 14_500, 1)],
            executionHistory: SamExperiment.History(SamExperiment.MeditateSubmitted(5_050)));
        frozen.Update?.Invoke(claimed, lifecycle);
        Assert.Equal(1, sink.Int64("sam.experiment.meditate_triggers"));
        Assert.Equal(0, sink.Int64("sam.experiment.meditate_exits"));

        // now=8_000：已过 3s 一跳（下一次 11_000，截止 14_000-350=13_650）→ 不退出，仍在引导保护中。
        var before = MeditateIdleFrame(frozen, nowMs: 8_000, hints: MeditateHints(windowMs: 6_000, maxStationaryMs: 6_000),
            statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 11_500, 1)],
            executionHistory: SamExperiment.History(SamExperiment.MeditateSubmitted(5_050)),
            gauge: new SamuraiGauge(10, 1, SamuraiSen.None, SamuraiKaeshi.None));
        frozen.Update?.Invoke(before, lifecycle);
        Assert.Equal(0, sink.Int64("sam.experiment.meditate_exits"));
        Assert.Equal(ResolverOutcome.StopLane, gcd(before, ctx).Outcome);

        // now=8_200：下一次有效跳 5_100+6_000=11_100 仍早于截止；推进到 now=9_200（下一跳 11_100 ≤ 13_650 仍需等）。
        // 用窗口在 now=9_200 时只剩 4_800ms（目标 14_000 恢复）：下一跳 11_100 已晚于 14_000-350=13_650？不晚。
        // 取 now=10_600：下一次跳点 11_100，剩余窗口 3_400ms（14_000-10_600=3_400）→ 11_100 > 13_650? 否，仍不晚；
        // 因此将窗口在 now=11_100 时设为只剩 2_000ms（目标 13_100 恢复）：下一跳 14_100 > 13_100-350=12_750 → 退出。
        var atCutoff = MeditateIdleFrame(frozen, nowMs: 11_100, hints: MeditateHints(windowMs: 2_000, maxStationaryMs: 2_000),
            statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 8_400, 1)],
            executionHistory: SamExperiment.History(SamExperiment.MeditateSubmitted(5_050)),
            gauge: new SamuraiGauge(20, 2, SamuraiSen.None, SamuraiKaeshi.None));
        frozen.Update?.Invoke(atCutoff, lifecycle);
        Assert.Equal(1, sink.Int64("sam.experiment.meditate_exits"));

        // 退出已请求（目标尚未恢复）：通道守卫已释放，不会用旧防抖阻塞后续合法 GCD。
        // 目标在 13_100 恢复；此帧状态尚未消失但已请求退出 → 普通 GCD 可直接出手（无通道 StopLane）。
        var targetBack = MeditateIdleFrame(frozen, nowMs: 13_100, targetAttackable: true,
            statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 6_400, 1)],
            executionHistory: SamExperiment.History(SamExperiment.MeditateSubmitted(5_050)),
            gauge: new SamuraiGauge(30, 3, SamuraiSen.None, SamuraiKaeshi.None));
        frozen.Update?.Invoke(targetBack, lifecycle);
        var result = gcd(targetBack, ctx);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.NotEqual("meditate", result.Intent.ActionKey.Value);
    }

    [Fact]
    public void Meditate_NecessaryMitigationYieldsAutoChannel_ButManualChannelStaysProtected()
    {
        var frozen = SamExperiment.Freeze();
        var settings = ExperimentSupport.Settings((SamMeditate, true));
        var ctx = new ResolverContext(1, default, settings);
        var always = frozen.ResolverHandlers["Always:samurai-idle-ogcd"];

        // 目标 3y、Feint 已覆盖 → 减伤回退到心眼/天眼通；请求 3s 后命中（≤ 心眼持续 4s）。
        var mitFrame = MitigationFrame(frozen, statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 10_000, 1)], feintCovered: true);
        var request = new MitigationRequest(ExperimentSupport.Enemy, 42, 7_500);

        // 手动默想：减伤仍被 ChannelGuard 保护（返回 null），手动不被自动取消。
        Assert.Null(frozen.Mitigation!(mitFrame, ctx, request));

        // 自动默想：选择/受理后进入自动保持；必要减伤到达时让权并请求退出 → 本次减伤可执行。
        SamExperiment.Reset(frozen);
        var selected = MeditateIdleFrame(frozen, nowMs: 5_000);
        Assert.Equal("meditate", always(selected, ctx).Intent.ActionKey.Value);
        var held = MeditateIdleFrame(frozen, nowMs: 5_100, statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 14_500, 1)],
            executionHistory: SamExperiment.History(SamExperiment.MeditateSubmitted(5_050)));
        var lifecycle = SamExperiment.Lifecycle(settings, out var sink);
        frozen.Update?.Invoke(held, lifecycle);
        var autoMitFrame = MitigationFrame(frozen, statuses: [new StatusSnapshot(1, ExperimentSupport.MeditateStatus, 1, 14_500, 1)], feintCovered: true);
        var autoMit = frozen.Mitigation!(autoMitFrame, ctx, request);
        Assert.NotNull(autoMit);
        Assert.Equal("third-eye", autoMit?.ActionKey.Value);
        frozen.Update?.Invoke(held, lifecycle);
        Assert.Equal(1, sink.Int64("sam.experiment.meditate_exits"));
    }

    // ── ④ 武士夜天（默认关闭 + 独立门控） ──

    [Fact]
    public void Yaten_DefaultOff_NeverFires_AndEnabledRequiresAllGates()
    {
        var frozen = SamExperiment.Freeze();
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];

        ResolverResult Resolve(CombatFrame frame, bool enabled)
        {
            SamExperiment.Reset(frozen);
            var settings = ExperimentSupport.Settings((SamYaten, enabled));
            return ogcd(frame, new ResolverContext(1, default, settings));
        }

        bool IsYaten(ResolverResult result) => result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey.Value == "yaten";

        // 默认关闭：4y、后跳安全、50 剑气、2 插槽也不自动夜天。
        Assert.False(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 4f, kenki: 50), enabled: false)));
        // 开启后满足全部证据：4y 内、IsBackdashSafe=true、10 剑气、双动作预算 20、2 插槽、燕飞可用 → 夜天。
        var enabledResult = Resolve(YatenFrame(frozen, edgeDistance: 4f, kenki: 20), enabled: true);
        Assert.True(IsYaten(enabledResult), $"expected yaten, got {enabledResult.Outcome}:{enabledResult.Intent.ActionKey.Value}");
        Assert.Equal("yaten", enabledResult.Intent.ActionKey.Value);

        // 触发次数与策略名：一次门控片段只计一次。
        var settings = ExperimentSupport.Settings((SamYaten, true));
        var lifecycle = SamExperiment.Lifecycle(settings, out var sink);
        SamExperiment.Reset(frozen);
        var frame = YatenFrame(frozen, edgeDistance: 4f, kenki: 20);
        frozen.Update?.Invoke(frame, lifecycle);
        var first = ogcd(frame, new ResolverContext(1, default, settings));
        Assert.True(IsYaten(first));
        frozen.Update?.Invoke(frame, lifecycle);
        _ = ogcd(frame, new ResolverContext(1, default, settings));
        Assert.Equal("yaten-gated-backdash", sink.Text("sam.experiment.yaten_strategy"));
        Assert.Equal(1, sink.Int64("sam.experiment.yaten_triggers"));

        // 负例：任一条件不成立都不使用夜天（也不能以“仅射程”代替后跳安全/剑气/插槽/落点证据）。
        Assert.False(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 5.1f, kenki: 50), enabled: true)), "beyond-5y");
        Assert.False(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 5.0f, kenki: 50, hints: new WorldHints { IsAvailable = true, IsPositionSafe = true, IsDashSafe = true, IsBackdashSafe = false }), enabled: true)), "backdash-unsafe-explicit");
        Assert.False(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 5.0f, kenki: 50, hints: new WorldHints { IsAvailable = true, IsPositionSafe = true, IsDashSafe = true }), enabled: true)), "backdash-unknown");
        Assert.False(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 4f, kenki: 10), enabled: true)), "only-10-kenki-not-two-actions");
        Assert.False(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 4f, kenki: 50, weave: 1), enabled: true)), "single-weave-slot");
        Assert.False(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 4f, kenki: 50, moving: true), enabled: true)), "moving");
        Assert.False(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 4f, kenki: 50, hints: new WorldHints { IsAvailable = true, IsPositionSafe = true, IsDashSafe = true, IsBackdashSafe = true, ImminentSpecialMode = WorldSpecialMode.NoMovement }), enabled: true)), "no-movement");
        // 在途支出：待确认震天已占 25 剑气 → 50-25=25 仍够；44-25=19 不足双动作预算 → 不用夜天。
        var inFlight = SamExperiment.History(SamExperiment.Entry("shinten", ShintenId, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, occurredAtMs: 59_900));
        Assert.True(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 4f, kenki: 50, history: inFlight), enabled: true)));
        Assert.False(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 4f, kenki: 44, history: inFlight), enabled: true)), "pending-kenki-cost");
        // 燕飞不可用无法建立强化燕飞回场时序 → 不用夜天。
        Assert.False(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 4f, kenki: 50, extraOverride: NotReady("enpi")), enabled: true)), "enpi-unavailable");
        // 无有效敌方目标 → 不用夜天。
        Assert.False(IsYaten(Resolve(YatenFrame(frozen, edgeDistance: 4f, kenki: 50, targetAttackable: false), enabled: true)), "no-valid-target");
    }

    // ── ⑤ 模拟器默想建模（每跳/打断/到期） ──

    [Fact]
    public void Simulator_Meditate_ModelsPerTickGainsCapsAndExpiry()
    {
        var world = SamExperiment.World(edgeDistance: 2.5f);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        Assert.True(world.TryUseAction(ExperimentSupport.MeditateId, MemActionKind.Action, self).Succeeded, world.LastFailureReason);

        // 3s/跳：+10 剑气、+1 剑压；5 跳共 50 剑气 / 3 剑压（剑压上限 3）。
        Assert.True(world.TryReadCustomGaugeField(0, out var kenki));
        Assert.True(world.TryReadCustomGaugeField(1, out var meditation));
        Assert.Equal(0, kenki);
        Assert.Equal(0, meditation);
        for (var tick = 1; tick <= 5; tick++)
        {
            world.Advance(3_000);
            Assert.True(world.TryReadCustomGaugeField(0, out kenki));
            Assert.True(world.TryReadCustomGaugeField(1, out meditation));
            Assert.Equal(Math.Min(50, tick * 10), kenki);
            Assert.Equal(Math.Min(3, tick), meditation);
        }

        // 15s 到期后继续推进：不再有额外跳点（不会超过 50 剑气 / 3 剑压）。
        world.Advance(6_000);
        Assert.True(world.TryReadCustomGaugeField(0, out kenki));
        Assert.True(world.TryReadCustomGaugeField(1, out meditation));
        Assert.Equal(50, kenki);
        Assert.Equal(3, meditation);
        Assert.False(world.HasPlayerStatus(ExperimentSupport.MeditateStatus));
    }

    [Fact]
    public void Simulator_Meditate_ActiveActionInterruptsChannel_AndStopsFurtherTicks()
    {
        var world = SamExperiment.World(edgeDistance: 2.5f);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(ExperimentSupport.Enemy);
        Assert.True(world.TryUseAction(ExperimentSupport.MeditateId, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(3_000);
        Assert.True(world.TryReadCustomGaugeField(0, out var kenkiAfterTick));
        Assert.True(world.TryReadCustomGaugeField(1, out var medAfterTick));
        Assert.Equal(10, kenkiAfterTick);
        Assert.Equal(1, medAfterTick);
        Assert.True(world.HasPlayerStatus(ExperimentSupport.MeditateStatus));

        // 任意其他动作立即解除默想（主动打断）；从此刻起不再补跳。
        Assert.True(world.TryUseAction(GyofuId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.False(world.HasPlayerStatus(ExperimentSupport.MeditateStatus));
        world.Advance(9_000);
        Assert.True(world.TryReadCustomGaugeField(0, out var kenkiAfterInterrupt));
        Assert.True(world.TryReadCustomGaugeField(1, out var medAfterInterrupt));
        // 仅得到首跳 10 剑气 + 刃风/晓风 5 剑气；剑压停在 1（没有继续跳）。
        Assert.Equal(15, kenkiAfterInterrupt);
        Assert.Equal(1, medAfterInterrupt);
    }

    [Fact]
    public void Simulator_Meditate_ManualEarlyCancelByMovementEndsChannel()
    {
        // 真机：移动/转身/取消会立即结束默想；模拟器以移除状态表达该主动打断，后续不补跳。
        var world = SamExperiment.World(edgeDistance: 2.5f);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        Assert.True(world.TryUseAction(ExperimentSupport.MeditateId, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(4_000);
        Assert.True(world.TryReadCustomGaugeField(0, out var kenkiBefore));
        Assert.Equal(10, kenkiBefore);
        Assert.True(world.TryReadCustomGaugeField(1, out var medBefore));
        Assert.Equal(1, medBefore);

        world.RemovePlayerStatus(ExperimentSupport.MeditateStatus);
        world.Advance(8_000);
        Assert.True(world.TryReadCustomGaugeField(0, out var kenkiAfter));
        Assert.True(world.TryReadCustomGaugeField(1, out var medAfter));
        Assert.Equal(10, kenkiAfter);
        Assert.Equal(1, medAfter);
    }

    // ── ⑥ 真实宿主闭环：自动默想 vs 对照首 GCD；手动默想不被取消 ──

    [Fact]
    public void HostObservable_AutoMeditate_FirstGcdNotLaterThanControl_AndManualMeditateNotCancelled()
    {
        var control = RunMeditateHostScenario(autoEnabled: false, manualStatus: false);
        var auto = RunMeditateHostScenario(autoEnabled: true, manualStatus: false);
        var manual = RunMeditateHostScenario(autoEnabled: true, manualStatus: true);

        // 自动默想真实起手并在窗口内获得有效跳点。
        Assert.True(auto.MeditateAtMs >= 0, $"auto scenario never cast Meditate; useLog={auto.Trace}");
        Assert.True(auto.KenkiBeforeReturn >= 30, $"expected >=3 Meditate ticks (+30 Kenki); got {auto.KenkiBeforeReturn}; trace={auto.Trace}");
        Assert.Equal(3, auto.MeditationBeforeReturn);
        Assert.True(auto.MeditateAttempts >= 1);

        // 对照（未引导）不得起手默想，且在目标恢复时立即出招。
        Assert.Equal(-1, control.MeditateAtMs);
        Assert.True(control.FirstGcdAtMs >= 0, $"control never produced a GCD; trace={control.Trace}");
        Assert.True(control.FirstGcdAtMs >= 12_000, $"control GCD before target return; trace={control.Trace}");

        // 提前回场首个 GCD 不晚于未引导对照（不为等待收益继续锁住输出）。
        Assert.True(auto.FirstGcdAtMs >= 0, $"auto scenario produced no GCD after return; trace={auto.Trace}");
        Assert.True(auto.FirstGcdAtMs <= control.FirstGcdAtMs,
            $"auto first GCD {auto.FirstGcdAtMs} must not be later than control {control.FirstGcdAtMs}; auto={auto.Trace}; control={control.Trace}");

        // 手动默想：自动开关开启也不被取消/接管；目标恢复帧仍由 ChannelGuard 保护，引导期内不出手。
        Assert.Equal(-1, manual.MeditateAtMs);
        Assert.True(manual.ManualStatusStillActiveMs > 0, $"manual Meditate status was cancelled; trace={manual.Trace}");
        Assert.True(manual.ManualActionsBeforeExpiry == 0, $"manual Meditate was not protected; trace={manual.Trace}");
    }

    // ── ⑦ 黑魔双锚点实验 ──

    [Fact]
    public void BlmDoubleLeyLines_DefaultOff_UsesOriginalRule_WithFullEvidence()
    {
        var frozen = BlmExperiment.Freeze();
        var (frameA, frameB) = DoubleLeyLinesFrames(frozen, nowB: 30_000);
        var off = new ResolverContext(1, default);
        var lifecycle = SamExperiment.Lifecycle(null, out var sink);
        SamExperiment.Reset(frozen);
        frozen.Update?.Invoke(frameA, lifecycle);
        frozen.Update?.Invoke(frameB, lifecycle);
        var result = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frameB, off);
        Assert.NotEqual("ley-lines", result.Outcome == ResolverOutcome.Execute ? result.Intent.ActionKey.Value : null);
        Assert.Equal("off", sink.Text("blm.experiment.double_ley_lines_strategy"));
        Assert.Equal(0, sink.Int64("blm.experiment.double_ley_lines_triggers"));
    }

    [Fact]
    public void BlmDoubleLeyLines_Enabled_RequiresTwoAnchorEvidence_AndRecordsSegmentBenefit()
    {
        var frozen = BlmExperiment.Freeze();
        var settings = ExperimentSupport.Settings((BlmDouble, true));
        var ctx = new ResolverContext(1, default, settings);

        // 正例：两锚点均 18s 有效停留、已实际位移 2y/2s、停稳 ≥1.5s、30s 内、按段 ≥4 个加速 GCD。
        var (frameA, frameB) = DoubleLeyLinesFrames(frozen, nowB: 30_000);
        var lifecycle = SamExperiment.Lifecycle(settings, out var sink);
        SamExperiment.Reset(frozen);
        frozen.Update?.Invoke(frameA, lifecycle);
        frozen.Update?.Invoke(frameB, lifecycle);
        var result = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frameB, ctx);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal("ley-lines", result.Intent.ActionKey.Value);
        frozen.Update?.Invoke(frameB, lifecycle);
        Assert.Equal("double-anchor-second-ley-lines", sink.Text("blm.experiment.double_ley_lines_strategy"));
        Assert.Equal(1, sink.Int64("blm.experiment.double_ley_lines_triggers"));
        var hastedGcds = sink.Int64("blm.experiment.double_ley_lines_hasted_gcds");
        var savedMs = sink.Int64("blm.experiment.double_ley_lines_saved_ms");
        Assert.True(hastedGcds >= 4, $"expected >=4 hasted GCDs in second anchor; got {hastedGcds}");
        Assert.True(savedMs > 0, $"expected positive estimated saved ms; got {savedMs}");

        // 同帧重复求值不重复计触发。
        frozen.Update?.Invoke(frameB, lifecycle);
        _ = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frameB, ctx);
        Assert.Equal(1, sink.Int64("blm.experiment.double_ley_lines_triggers"));
    }

    [Fact]
    public void BlmDoubleLeyLines_FallsBackWhenAnchorIntervalTransferDebounceWindowOrBenefitUnproven()
    {
        var frozen = BlmExperiment.Freeze();
        var settings = ExperimentSupport.Settings((BlmDouble, true));
        var ctx = new ResolverContext(1, default, settings);

        // 基线：证据齐全时应触发（避免负例因其它原因恒为 false 而假通过）。
        Assert.True(ProbeDoubleLeyLines(frozen, settings, ctx, nowB: 30_000), "positive control must trigger");

        // 1. 第一锚点有效区间不足（3s < 6s）。
        Assert.False(ProbeDoubleLeyLines(BlmExperiment.Freeze(), settings, ctx, nowB: 30_000, firstAnchorDwellMs: 3_000), "first-anchor-dwell-short");
        // 2. 第二锚点有效区间不足（7s → 扣除余量后仅 3 个加速 GCD < 4）。
        Assert.False(ProbeDoubleLeyLines(BlmExperiment.Freeze(), settings, ctx, nowB: 30_000, secondAnchorDwellMs: 7_000), "second-anchor-benefit-short");
        // 3. 没有实际位移（同一站位 + 位移时长 0）→ 缺转移/落点证据。
        Assert.False(ProbeDoubleLeyLines(BlmExperiment.Freeze(), settings, ctx, nowB: 30_000, stationDisplacedMs: 0, secondPositionX: 0f), "no-actual-displacement");
        // 4. 未停稳（未经过 1.5s 停稳防抖：只在结束帧单次观测）。
        Assert.False(ProbeDoubleLeyLines(BlmExperiment.Freeze(), settings, ctx, nowB: 30_000, settledFrames: 0), "not-settled-debounce");
        // 5. 超过 30s 双点窗口（第一锚点观测后 31s）。
        Assert.False(ProbeDoubleLeyLines(BlmExperiment.Freeze(), settings, ctx, nowB: 36_000), "outside-30s-window");
        // 6. 机动/空间提示不可用（无锚点证据）。
        Assert.False(ProbeDoubleLeyLines(BlmExperiment.Freeze(), settings, ctx, nowB: 30_000, mobilityAvailable: false), "mobility-unavailable");
        // 7. 第二锚点强制移动截止过短（5s < 6s，提前退出/过期不可证）。
        Assert.False(ProbeDoubleLeyLines(BlmExperiment.Freeze(), settings, ctx, nowB: 30_000, secondDeadlineMs: 5_000), "second-anchor-deadline-short");
        // 8. 随机先验显示锚点驻留概率不足 0.65 → 不臆造覆盖。
        Assert.False(ProbeDoubleLeyLines(BlmExperiment.Freeze(), settings, ctx, nowB: 30_000, stochasticDwellProb: 0.3f), "stochastic-dwell-unsafe");
        // 9. 实验开关关闭（证据齐全也不触发）。
        var offSettings = ExperimentSupport.Settings((BlmDouble, false));
        Assert.False(ProbeDoubleLeyLines(BlmExperiment.Freeze(), offSettings, new ResolverContext(1, default, offSettings), nowB: 30_000), "switch-off");
    }

    // ── ⑧ 指标产物 ──

    [Fact]
    public void ExperimentMetrics_WriteArtifactWithCaseVariantSeedOpportunityStrategyAndTriggerCounts()
    {
        var records = new List<ExperimentMetrics.Record>();

        // BLM 双点：关闭/开启（开启时真实触发 1 次第二锚点）。
        var blm = BlmExperiment.Freeze();
        var blmOn = ExperimentSupport.Settings((BlmDouble, true));
        var blmTriggered = ProbeDoubleLeyLines(blm, blmOn, new ResolverContext(1, default, blmOn), nowB: 30_000);
        records.Add(new("blm-double-ley-lines", "A-off", 1, "blm.second-anchor.window",
            "off", 0, "baseline rule; no second-anchor placement"));
        records.Add(new("blm-double-ley-lines", "B-on", 1, "blm.second-anchor.window",
            blmTriggered ? "double-anchor-second-ley-lines" : "off",
            blmTriggered ? 1 : 0, "two anchors 18s dwell each, actual displacement 2y/2s, settled >=1.5s, >=4 hasted GCDs"));

        // SAM 回返预留：关闭/开启（开启时真实保留 1 次）。
        var samKaeshi = SamExperiment.Freeze();
        var kaeshiTriggerCount = KaeshiReserveTriggered(samKaeshi);
        records.Add(new("sam-kaeshi-reserve", "A-off", 1, "sam.kaeshi.disengage-1-2-gcd",
            "off", 0, "immediate Kaeshi"));
        records.Add(new("sam-kaeshi-reserve", "B-on", 1, "sam.kaeshi.disengage-1-2-gcd",
            kaeshiTriggerCount > 0 ? "reserve-kaeshi-before-movement" : "off",
            kaeshiTriggerCount, "ready Kaeshi held only for proven movement window; filler GCD then Kaeshi while moving"));

        // SAM 自动默想：开关/起手/每跳/退出与首 GCD 对照。
        var meditate = MeditateMetricCounts();
        records.Add(new("sam-auto-meditate", "A-off", 1, "sam.meditate.idle-no-target-window",
            "off", 0, "no automatic Meditate; manual protected"));
        records.Add(new("sam-auto-meditate", "B-on", 1, "sam.meditate.idle-no-target-window",
            meditate.Starts > 0 ? "auto-meditate-idle-window" : "off",
            meditate.Starts, $"simulator ticks={meditate.SimulatorTicks}; observed gains +10 Kenki/+1 Meditation per 3s, cap 3; action interrupt stops ticks"));
        records.Add(new("sam-auto-meditate", "B-on", 2, "sam.meditate.first-gcd-vs-control",
            "auto-meditate-idle-window", meditate.HostTriggers,
            $"auto firstGcd={meditate.AutoFirstGcdAtMs}ms <= control firstGcd={meditate.ControlFirstGcdAtMs}ms; manual status stays active={meditate.ManualProtected}; real-game angles/RTT/margins unverified"));

        // SAM 夜天：关闭/开启（开启时门控触发 1 次；落点/强化燕飞真机时序未验证）。
        var samYaten = SamExperiment.Freeze();
        var yatenTriggered = YatenTriggered(samYaten);
        records.Add(new("sam-yaten", "A-off", 1, "sam.yaten.within-5y-safe-backdash",
            "off", 0, "no automatic Yaten"));
        records.Add(new("sam-yaten", "B-on", 1, "sam.yaten.within-5y-safe-backdash",
            yatenTriggered > 0 ? "yaten-gated-backdash" : "off",
            yatenTriggered, "gate only: valid target <=5y, IsBackdashSafe=true, 10 Kenki + return budget (20), 2 weave slots, Enpi available; landing/displacement not simulated -> not accepted for production"));

        ExperimentMetrics.Write(records);
        Assert.True(File.Exists(ExperimentMetrics.ArtifactPath()), $"metrics artifact not written: {ExperimentMetrics.ArtifactPath()}");
        var json = File.ReadAllText(ExperimentMetrics.ArtifactPath());
        Assert.Contains("blm-double-ley-lines", json);
        Assert.Contains("sam-kaeshi-reserve", json);
        Assert.Contains("sam-auto-meditate", json);
        Assert.Contains("sam-yaten", json);
        Assert.Contains("opportunityId", json);
        Assert.Contains("triggerCount", json);
        Assert.Contains("enabledStrategy", json);
    }

    // ── 辅助 ──

    private static readonly WorldHints KaeshiBaseHints = new() { IsAvailable = true, IsPositionSafe = true };

    private static MovementSegment[] ReserveSegments() =>
    [
        new()
        {
            StartEarliestMs = 0,
            DeadlineMs = 2_500,
            DistanceYalms = 2f,
            Probability = 1f,
            MaxSingleStopMs = 0,
            Flags = MovementSegmentFlags.None,
        },
    ];

    private static MovementPlanIntent ReserveMovePlan(
        int startEarliestMs = 0,
        int deadlineMs = 2_500,
        MovementSegmentFlags flags = MovementSegmentFlags.None,
        float distanceYalms = 2f)
        => MovementPlanIntent.Create(
            -1,
            0,
            10_000,
            TargetabilityFlags.HasValidTarget,
            MovementIntentFlags.IsAvailable,
            [
                new MovementSegment
                {
                    StartEarliestMs = startEarliestMs,
                    DeadlineMs = deadlineMs,
                    DistanceYalms = distanceYalms,
                    Probability = 1f,
                    MaxSingleStopMs = 0,
                    Flags = flags,
                },
            ]);

    private static WorldHints KaeshiHints(MovementPlanIntent plan) => KaeshiBaseHints with { MovementPlan = plan };

    private static ActionStateSnapshot KaeshiOverride(ActionStateSnapshot s) => s.ActionKey.Value switch
    {
        "tendo-kaeshi-setsugekka" or "tendo-kaeshi-goken" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 },
        "ikishoten" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000, CooldownDurationMs = 120_000 },
        _ => s,
    };

    private static ActionStateSnapshot DisableAllFillers(ActionStateSnapshot s) => s.ActionKey.Value switch
    {
        "hakaze" or "jinpu" or "shifu" or "yukikaze" or "gekko" or "kasha" or "enpi" or "fuga" or "fuko"
            or "mangetsu" or "oka" or "higanbana" or "tenka-goken" or "midare-setsugekka" or "tendo-goken"
            or "tendo-setsugekka" or "ogi-namikiri" or "kaeshi-namikiri" or "meikyo-shisui"
            => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 },
        _ => s,
    };

    private static Func<ActionStateSnapshot, ActionStateSnapshot> NotReady(string key) =>
        s => s.ActionKey.Value == key
            ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
            : s;

    private static CombatFrame KaeshiFrame(
        FrozenRotation frozen,
        WorldHints hints,
        long kaeshiRemainingMs = 20_000,
        float edgeDistance = 2.5f,
        bool moving = false,
        long nowMs = 60_000,
        Func<ActionStateSnapshot, ActionStateSnapshot>? extraOverride = null,
        StatusSnapshot[]? extraStatuses = null)
    {
        var statuses = new List<StatusSnapshot>
        {
            new(1, FugetsuStatus, 1, 30_000, 1),
            new(1, FukaStatus, 1, 30_000, 1),
            new(1, TsubameGaeshiReadyStatus, 1, kaeshiRemainingMs, 1),
        };
        if (extraStatuses is not null)
            statuses.AddRange(extraStatuses);
        Func<ActionStateSnapshot, ActionStateSnapshot> actionOverride = KaeshiOverride;
        if (extraOverride is not null)
        {
            var inner = actionOverride;
            actionOverride = s => extraOverride(inner(s));
        }

        return SamExperiment.Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.None),
            edgeDistance: edgeDistance,
            moving: moving,
            statuses: statuses.ToArray(),
            worldHints: hints,
            actionOverride: actionOverride,
            nowMs: nowMs);
    }

    private static CombatFrame YatenFrame(
        FrozenRotation frozen,
        float edgeDistance = 4f,
        int kenki = 50,
        bool moving = false,
        WorldHints? hints = null,
        ExecutionHistory? history = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? extraOverride = null,
        int weave = 2,
        bool targetAttackable = true,
        long nowMs = 60_000)
    {
        var statuses = new StatusSnapshot[] { new(1, FugetsuStatus, 1, 30_000, 1), new(1, FukaStatus, 1, 30_000, 1) };
        Func<ActionStateSnapshot, ActionStateSnapshot> baseOverride = s => SamExperiment.OnlyOgcd("yaten", "gyoten", "enpi")(s);
        Func<ActionStateSnapshot, ActionStateSnapshot> actionOverride = baseOverride;
        if (extraOverride is not null)
        {
            var inner = baseOverride;
            actionOverride = s => extraOverride(inner(s));
        }

        return SamExperiment.Frame(
            frozen.ActionCatalog,
            new SamuraiGauge((byte)kenki, 0, SamuraiSen.None, SamuraiKaeshi.None),
            edgeDistance: edgeDistance,
            moving: moving,
            statuses: statuses,
            worldHints: hints ?? new WorldHints { IsAvailable = true, IsPositionSafe = true, IsDashSafe = true, IsBackdashSafe = true },
            executionHistory: history,
            actionOverride: actionOverride,
            remainingWeaveCapacity: weave,
            currentTarget: targetAttackable ? ExperimentSupport.Enemy : null,
            nowMs: nowMs);
    }

    private static WorldHints MeditateHints(
        int windowMs = 12_000,
        int maxStationaryMs = 12_000,
        bool isPositionSafe = true,
        WorldSpecialMode specialMode = WorldSpecialMode.None)
        => new()
        {
            IsAvailable = true,
            IsPositionSafe = isPositionSafe,
            ImminentSpecialMode = specialMode,
            NextDowntimeInMs = 0,
            NextDowntimeEndInMs = windowMs,
            MaxStationaryMs = maxStationaryMs,
        };

    private static CombatFrame MeditateIdleFrame(
        FrozenRotation frozen,
        long nowMs = 5_000,
        WorldHints? hints = null,
        bool moving = false,
        bool targetAttackable = false,
        SamuraiGauge? gauge = null,
        StatusSnapshot[]? statuses = null,
        ExecutionHistory? executionHistory = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        return SamExperiment.Frame(
            frozen.ActionCatalog,
            gauge ?? new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            edgeDistance: 2.5f,
            moving: moving,
            statuses: statuses ?? [],
            worldHints: hints ?? MeditateHints(),
            executionHistory: executionHistory,
            actionOverride: actionOverride,
            canSubmitGcd: targetAttackable,
            canSubmitOgcd: false,
            canSubmitIdleOgcd: true,
            nowMs: nowMs,
            currentTarget: targetAttackable ? ExperimentSupport.Enemy : null,
            entities: targetAttackable
                ? [ExperimentSupport.Hostile(ExperimentSupport.Enemy, new Vector3(3.5f, 0f, 0f))]
                : [],
            gcdCycle: (int)(nowMs / 2_500));
    }

    private static CombatFrame MitigationFrame(FrozenRotation frozen, StatusSnapshot[] statuses, bool feintCovered)
    {
        var list = new List<StatusSnapshot>(statuses);
        if (feintCovered)
            list.Add(new StatusSnapshot(ExperimentSupport.Enemy, FeintStatus, 2, 5_000, 1));
        return SamExperiment.Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.None),
            edgeDistance: 2.5f,
            statuses: list.ToArray(),
            worldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true },
            nowMs: 5_100);
    }

    private static (long FirstGcdAtMs, long MeditateAtMs, int KenkiBeforeReturn, int MeditationBeforeReturn, int MeditateAttempts, long ManualStatusStillActiveMs, int ManualActionsBeforeExpiry, string Trace) RunMeditateHostScenario(
        bool autoEnabled,
        bool manualStatus)
    {
        var schedule = new TimelineSchedule(
            lengthMs: 60_000,
            segments: [new TimelineSegment(0, 12_000, TimelineWindowFlags.Untargetable)],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);
        var world = SamExperiment.World(edgeDistance: 2.5f, enemyTargetable: false);
        if (manualStatus)
            world.ApplyPlayerStatus(ExperimentSupport.MeditateStatus, 15_000);

        var targetable = false;
        var kenkiBefore = 0;
        var meditationBefore = 0;
        var diagnostics = string.Empty;
        SamExperiment.RunInRotation(world, (host, combat) =>
        {
            for (var step = 0; step < 140; step++)
            {
                world.Advance(100);
                if (!targetable && world.MonotonicTimeMs >= 12_000)
                {
                    targetable = true;
                    world.SetEntities(SamExperiment.Entities(world, 2.5f, true));
                    world.SetCurrentTarget(ExperimentSupport.Enemy);
                    _ = world.TryReadCustomGaugeField(0, out kenkiBefore);
                    _ = world.TryReadCustomGaugeField(1, out meditationBefore);
                }

                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }
            diagnostics = string.Join(" | ", combat.Snapshot.Diagnostics.TakeLast(8));
        }, loaded =>
        {
            loaded.Ui.SetSetting(SamMeditate, SettingValue.FromBool(autoEnabled));
            loaded.Ui.PublishFrame();
        }, schedule);

        long firstGcdAt = -1;
        long meditateAt = -1;
        var meditateAttempts = 0;
        var manualActions = 0;
        var trace = string.Join(",", world.UseLog.TakeLast(12).Select(e => $"{e.AtMs}:{e.ActionId}"))
            + $"; uses={world.UseLog.Count}; diag={diagnostics}; lastFail={world.LastFailureActionId}";
        foreach (var (atMs, actionId) in world.UseLog)
        {
            if (actionId == ExperimentSupport.MeditateId)
            {
                meditateAttempts++;
                if (meditateAt < 0)
                    meditateAt = atMs;
            }

            if (actionId == HakazeId || actionId == GyofuId || GcdActionIds.Contains(actionId))
            {
                if (manualStatus && atMs < 15_000)
                    manualActions++;
                if (!manualStatus && atMs >= 12_000 && firstGcdAt < 0)
                    firstGcdAt = atMs;
            }
        }

        var manualStillActive = 0L;
        if (manualStatus)
        {
            if (world.TryGetStatus(ExperimentSupport.MeditateStatus, (uint)world.Player.ObjectId, out var remaining))
                manualStillActive = remaining;
        }

        return (firstGcdAt, meditateAt, kenkiBefore, meditationBefore, meditateAttempts, manualStillActive, manualActions, trace);
    }

    // BLM 双锚点辅助：先在 5_000 观测第一锚点（状态 737），再在 nowB 观测第二锚点并求值。
    private static (CombatFrame FrameA, CombatFrame FrameB) DoubleLeyLinesFrames(FrozenRotation frozen, long nowB)
        => DoubleLeyLinesFrames(frozen, nowB, 18_000, 18_000, 2_000, 2f, mobilityAvailable: true, stochasticDwellProb: 0f);

    private static (CombatFrame FrameA, CombatFrame FrameB) DoubleLeyLinesFrames(
        FrozenRotation frozen,
        long nowB,
        int firstAnchorDwellMs,
        int secondAnchorDwellMs,
        int stationDisplacedMs,
        float secondPositionX,
        bool mobilityAvailable,
        float stochasticDwellProb,
        int secondDeadlineMs = 18_000,
        int secondAnchorUpcomingDeadlineMs = 18_000,
        bool moveFirstAnchorFrame = false)
    {
        var gauge = new BlackMageGauge(0, 0, 3, 0, 1, 20_000, false, false, true, true);
        var mobA = BlmExperiment.AnchorMobility(expectedDwellMs: firstAnchorDwellMs, upcomingMoveDeadlineMs: firstAnchorDwellMs);
        if (!mobilityAvailable)
            mobA = default;
        var hintsA = new WorldHints
        {
            IsAvailable = true,
            IsPositionSafe = true,
            NextDowntimeInMs = 14_000,
            CasterMobility = mobA,
        };
        var frameA = BlmExperiment.Frame(
            gauge,
            mp: 8_000,
            nowMs: 5_000,
            statuses: [new StatusSnapshot(1, ExperimentSupport.LeyLinesStatus, 1, 15_000, 1)],
            worldHints: hintsA,
            playerPosition: Vector3.Zero,
            moving: moveFirstAnchorFrame,
            actionOverride: BlmExperiment.OneChargeLeyLines);

        var mobB = BlmExperiment.AnchorMobility(
            expectedDwellMs: secondAnchorDwellMs,
            upcomingMoveDeadlineMs: secondAnchorUpcomingDeadlineMs,
            stationDisplacedMs: stationDisplacedMs,
            timeUntilMandatoryMoveMs: secondDeadlineMs);
        if (stochasticDwellProb > 0f)
        {
            mobB = mobB with
            {
                Flags = mobB.Flags | CasterMobilityFlags.HasStochasticPrior,
                StochasticStationDwellProb = stochasticDwellProb,
            };
        }

        if (!mobilityAvailable)
            mobB = default;
        var hintsB = new WorldHints
        {
            IsAvailable = true,
            IsPositionSafe = true,
            NextDowntimeInMs = 14_000,
            CasterMobility = mobB,
        };
        var frameB = BlmExperiment.Frame(
            gauge,
            mp: 8_000,
            nowMs: nowB,
            statuses: [],
            worldHints: hintsB,
            playerPosition: new Vector3(secondPositionX, 0f, 0f),
            actionOverride: BlmExperiment.OneChargeLeyLines);
        return (frameA, frameB);
    }

    private static bool ProbeDoubleLeyLines(
        FrozenRotation frozen,
        IReadOnlyDictionary<string, SettingValue> settings,
        ResolverContext ctx,
        long nowB,
        int firstAnchorDwellMs = 18_000,
        int secondAnchorDwellMs = 18_000,
        int stationDisplacedMs = 2_000,
        float secondPositionX = 2f,
        int settledFrames = 2,
        bool mobilityAvailable = true,
        int secondDeadlineMs = 18_000,
        float stochasticDwellProb = 0f)
    {
        SamExperiment.Reset(frozen);
        var lifecycle = SamExperiment.Lifecycle(settings, out _);
        var (frameA, frameB) = DoubleLeyLinesFrames(
            frozen,
            nowB: nowB,
            firstAnchorDwellMs: firstAnchorDwellMs,
            secondAnchorDwellMs: secondAnchorDwellMs,
            stationDisplacedMs: stationDisplacedMs,
            secondPositionX: secondPositionX,
            mobilityAvailable: mobilityAvailable,
            stochasticDwellProb: stochasticDwellProb,
            secondDeadlineMs: secondDeadlineMs,
            moveFirstAnchorFrame: settledFrames == 0);
        frozen.Update?.Invoke(frameA, lifecycle);
        // 第二锚点前插入若干停稳观测帧（同一站位、未处于移动）。
        var settled = Math.Max(0, settledFrames);
        for (var i = 1; i <= settled; i++)
        {
            var stepNow = nowB - (settled - i + 1) * 1_000L;
            if (stepNow <= 5_000)
                continue;
            var (_, settledFrame) = DoubleLeyLinesFrames(
                frozen,
                nowB: stepNow,
                firstAnchorDwellMs: firstAnchorDwellMs,
                secondAnchorDwellMs: secondAnchorDwellMs,
                stationDisplacedMs: stationDisplacedMs,
                secondPositionX: secondPositionX,
                mobilityAvailable: mobilityAvailable,
                stochasticDwellProb: stochasticDwellProb,
                secondDeadlineMs: secondDeadlineMs,
                moveFirstAnchorFrame: false);
            frozen.Update?.Invoke(settledFrame, lifecycle);
        }

        frozen.Update?.Invoke(frameB, lifecycle);
        var result = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frameB, ctx);
        return result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey.Value == "ley-lines";
    }

    private static int KaeshiReserveTriggered(FrozenRotation frozen)
    {
        SamExperiment.Reset(frozen);
        var settings = ExperimentSupport.Settings((SamKaeshi, true));
        var ctx = new ResolverContext(1, default, settings);
        var lifecycle = SamExperiment.Lifecycle(settings, out var sink);
        var frame = KaeshiFrame(frozen, KaeshiHints(ReserveMovePlan()));
        frozen.Update?.Invoke(frame, lifecycle);
        _ = frozen.ResolverHandlers["Gcd:samurai-gcd"](frame, ctx);
        frozen.Update?.Invoke(frame, lifecycle);
        return (int)sink.Int64("sam.experiment.kaeshi_reserve_triggers");
    }

    private static int YatenTriggered(FrozenRotation frozen)
    {
        SamExperiment.Reset(frozen);
        var settings = ExperimentSupport.Settings((SamYaten, true));
        var ctx = new ResolverContext(1, default, settings);
        var lifecycle = SamExperiment.Lifecycle(settings, out var sink);
        var frame = YatenFrame(frozen, edgeDistance: 4f, kenki: 20);
        frozen.Update?.Invoke(frame, lifecycle);
        _ = frozen.ResolverHandlers["Ogcd:samurai-ogcd"](frame, ctx);
        frozen.Update?.Invoke(frame, lifecycle);
        return (int)sink.Int64("sam.experiment.yaten_triggers");
    }

    private static (int Starts, int SimulatorTicks, int HostTriggers, long AutoFirstGcdAtMs, long ControlFirstGcdAtMs, bool ManualProtected) MeditateMetricCounts()
    {
        var frozen = SamExperiment.Freeze();
        SamExperiment.Reset(frozen);
        var settings = ExperimentSupport.Settings((SamMeditate, true));
        var ctx = new ResolverContext(1, default, settings);
        var idle = MeditateIdleFrame(frozen);
        var starts = frozen.ResolverHandlers["Always:samurai-idle-ogcd"](idle, ctx).Outcome == ResolverOutcome.Execute ? 1 : 0;

        // 模拟器每跳：直接驱动世界（5 跳）。
        var world = SamExperiment.World(edgeDistance: 2.5f);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        _ = world.TryUseAction(ExperimentSupport.MeditateId, MemActionKind.Action, self);
        for (var i = 0; i < 5; i++)
            world.Advance(3_000);
        _ = world.TryReadCustomGaugeField(0, out var kenki);
        _ = world.TryReadCustomGaugeField(1, out var med);
        var ticks = Math.Max(kenki / 10, med);

        var auto = RunMeditateHostScenario(autoEnabled: true, manualStatus: false);
        var control = RunMeditateHostScenario(autoEnabled: false, manualStatus: false);
        var manual = RunMeditateHostScenario(autoEnabled: true, manualStatus: true);
        return (starts, ticks, auto.MeditateAttempts, auto.FirstGcdAtMs, control.FirstGcdAtMs, manual.ManualActionsBeforeExpiry == 0 && manual.ManualStatusStillActiveMs > 0);
    }
}
