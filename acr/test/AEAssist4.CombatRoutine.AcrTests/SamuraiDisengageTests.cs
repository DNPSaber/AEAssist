using System.Numerics;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 武士有效射程、读条预算与脱离/回场边界（B13）：
/// 覆盖 S1 读条可行性与纯前瞻（WithOutlook）不写状态/不冻结、S2 按碰撞圈边缘与移动状态评估回返/奥义/燕飞/晓天、
/// 同步等级与剑气不足/危险落点/可转火、以及 S3 默认不自动夜天/默想与手工默想保护。
/// </summary>
[Collection("CoreLogger Dalamud sink")]
public sealed class SamuraiDisengageTests
{
    private const ulong Enemy = 10;
    private const ulong AddA = 11;
    private const ulong AddB = 12;
    private const string PackageFolder = "SamuraiAI";
    private const long SampledAtMs = 5_000;

    private const uint MidareSetsugekkaId = 7487;
    private const uint HiganbanaId = 7489;
    private const uint GyotenId = 7492;
    private const uint KaeshiNamikiriId = 25782;

    private const uint HiganbanaStatus = 1228;
    private const uint MeditateStatus = 1231;
    private const uint EnhancedEnpiStatus = 1236;
    private const uint FugetsuStatus = 1298;
    private const uint FukaStatus = 1299;
    private const uint OgiNamikiriReadyStatus = 2959;
    private const uint KaeshiGokenReadyStatus = 3852;
    private const uint TendoStatus = 3856;
    private const uint TsubameGaeshiReadyStatus = 4216;
    private const uint TendoKaeshiGokenReadyStatus = 4217;
    private const uint TendoKaeshiSetsugekkaReadyStatus = 4218;

    private const string HoldGyotenWhileMovingSetting = "hold-gyoten-moving";

    private static readonly StatusSnapshot[] HealthyBuffs =
    [
        new(1, FugetsuStatus, 1, 30_000, 1),
        new(1, FukaStatus, 1, 30_000, 1),
    ];

    private static readonly string[] LockedAtLevel50 =
    [
        "gyoten", "yaten", "ogi-namikiri", "kaeshi-namikiri", "kaeshi-goken", "kaeshi-setsugekka",
        "tendo-goken", "tendo-setsugekka", "tendo-kaeshi-goken", "tendo-kaeshi-setsugekka",
        "zanshin", "shoha", "senei", "guren", "fuko", "gyofu",
    ];

    // ── S1：读条预算（实际有效读条时长 + 起手等待 + 滑步信用 + 旧保守上限） ──

    [Fact]
    public void HardcastBudget_Allows1300AtFinalReadableLimit_AndRejects800()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);

        // 已知同源纯驻留 850ms + 450ms 滑步信用 = 最终可读上限 1300ms：1.3s 居合恰好可选。
        var fits = MidareFrame(frozen, edgeDistance: 2.5f) with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxStationaryMs = 850 },
        };
        var fitsResult = gcd(fits, ctx);
        Assert.Equal(ResolverOutcome.Execute, fitsResult.Outcome);
        Assert.Equal("midare-setsugekka", fitsResult.Intent.ActionKey.Value);

        // 849ms → 最终可读上限 1299ms < 1300ms：不启动读条。
        var justShort = fits with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxStationaryMs = 849 },
        };
        Assert.NotEqual("midare-setsugekka", gcd(justShort, ctx).Intent.ActionKey.Value ?? string.Empty);

        // 最终可读上限 800ms（纯驻留 350ms）不可选。
        var shortWindow = fits with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxStationaryMs = 350 },
        };
        Assert.NotEqual("midare-setsugekka", gcd(shortWindow, ctx).Intent.ActionKey.Value ?? string.Empty);
    }

    [Fact]
    public void HardcastBudget_ConsumesStartDelayOnce_100Fits_101DoesNot()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);
        var baseFrame = MidareFrame(frozen, edgeDistance: 2.5f, gcdRemainingMs: 0);

        // 可站 950ms、起手等待 100ms（当前 GCD 还剩 100ms）：可用 850ms，必要静止 850ms，恰好可行。
        var at100 = baseFrame with
        {
            ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 100, GcdQueueOpenMs = 500 },
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxStationaryMs = 950 },
        };
        Assert.Equal("midare-setsugekka", gcd(at100, ctx).Intent.ActionKey.Value);

        // 多等 1ms：可用 849ms < 必要 850ms，不启动。
        var at101 = at100 with
        {
            ExecutionWindow = at100.ExecutionWindow with { GcdRemainingMs = 101 },
        };
        Assert.NotEqual("midare-setsugekka", gcd(at101, ctx).Intent.ActionKey.Value ?? string.Empty);

        // 滚动 GCD 400ms、纯驻留 1250ms：可用 850ms 恰好可行；1249ms 不可行。
        var rollingFits = baseFrame with
        {
            ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 400 },
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxStationaryMs = 1_250 },
        };
        Assert.Equal("midare-setsugekka", gcd(rollingFits, ctx).Intent.ActionKey.Value);
        var rollingShort = rollingFits with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxStationaryMs = 1_249 },
        };
        Assert.NotEqual("midare-setsugekka", gcd(rollingShort, ctx).Intent.ActionKey.Value ?? string.Empty);
    }

    [Fact]
    public void HardcastBudget_KnownStationaryUsesSlideCredit_UnknownFallsBackToLegacyMaxCast()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);
        var baseFrame = MidareFrame(frozen, edgeDistance: 2.5f);

        // 求解器以“脚下安全停留 850ms”同时发布旧保守上限 850ms 与纯驻留上限 850ms：
        // 已知纯驻留时旧字段不再当纯站立预算重复拦截，450ms 滑步信用放行 1.3s 居合。
        var dwell850 = baseFrame with
        {
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                MaxCastTimeMs = 850,
                MaxStationaryMs = 850,
            },
        };
        Assert.Equal("midare-setsugekka", gcd(dwell850, ctx).Intent.ActionKey.Value);

        // 旧字段单独存在（无纯驻留预算）：1300ms 上限可选，800ms 上限不可选，且不补滑步信用。
        var legacy1300 = baseFrame with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxCastTimeMs = 1_300 },
        };
        Assert.Equal("midare-setsugekka", gcd(legacy1300, ctx).Intent.ActionKey.Value);
        var legacy800 = baseFrame with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxCastTimeMs = 800 },
        };
        Assert.NotEqual("midare-setsugekka", gcd(legacy800, ctx).Intent.ActionKey.Value ?? string.Empty);
        var legacy1299 = baseFrame with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxCastTimeMs = 1_299 },
        };
        Assert.NotEqual("midare-setsugekka", gcd(legacy1299, ctx).Intent.ActionKey.Value ?? string.Empty);

        // 纯驻留未知（null）：仍按旧保守门控，不用 450ms 信用放宽 800ms 上限。
        var unknownStationary = baseFrame with
        {
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                MaxCastTimeMs = 800,
                MaxStationaryMs = null,
            },
        };
        Assert.NotEqual("midare-setsugekka", gcd(unknownStationary, ctx).Intent.ActionKey.Value ?? string.Empty);
    }

    [Fact]
    public void LevelSync50_Uses1800msCast_AndNeverSelectsLockedReturnOrDash()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 50 级：居合读条 1.8s（74 级特性未解锁）。
        var lv50 = MidareFrame(frozen, edgeDistance: 2.5f, level: 50);
        Assert.Equal("midare-setsugekka", gcd(lv50, ctx).Intent.ActionKey.Value);

        var tight = lv50 with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxCastTimeMs = 1_799 },
        };
        Assert.NotEqual("midare-setsugekka", gcd(tight, ctx).Intent.ActionKey.Value ?? string.Empty);
        var exact = lv50 with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxCastTimeMs = 1_800 },
        };
        Assert.Equal("midare-setsugekka", gcd(exact, ctx).Intent.ActionKey.Value);

        // 50 级无回返/奥义/晓天/夜天：按等级解锁锁定动作后，即使量谱/状态被伪造成就绪也不进入候选。
        var lv50Unlocked = Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(50, 0, SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.Namikiri),
            edgeDistance: 2.5f,
            level: 50,
            statuses: [.. HealthyBuffs, new StatusSnapshot(Enemy, HiganbanaStatus, 1, 45_000, 1)],
            actionOverride: LockAtLevel50);
        var fakeReturns = lv50Unlocked with
        {
            Statuses = new[]
            {
                new StatusSnapshot(1, OgiNamikiriReadyStatus, 1, 20_000, 1),
                new StatusSnapshot(1, TendoStatus, 1, 20_000, 1),
                new StatusSnapshot(1, TendoKaeshiSetsugekkaReadyStatus, 1, 20_000, 1),
                new StatusSnapshot(1, TendoKaeshiGokenReadyStatus, 1, 20_000, 1),
                new StatusSnapshot(1, TsubameGaeshiReadyStatus, 1, 20_000, 1),
                new StatusSnapshot(1, KaeshiGokenReadyStatus, 1, 20_000, 1),
            },
        };
        var gcdResult = gcd(fakeReturns, ctx);
        Assert.NotEqual("kaeshi-namikiri", gcdResult.Intent.ActionKey.Value ?? string.Empty);
        Assert.NotEqual("kaeshi-setsugekka", gcdResult.Intent.ActionKey.Value ?? string.Empty);
        Assert.NotEqual("tendo-kaeshi-setsugekka", gcdResult.Intent.ActionKey.Value ?? string.Empty);
        Assert.NotEqual("ogi-namikiri", gcdResult.Intent.ActionKey.Value ?? string.Empty);
        Assert.NotEqual("tendo-setsugekka", gcdResult.Intent.ActionKey.Value ?? string.Empty);

        // 脱离 12y、50 级未解锁晓天/夜天：无论后跳安全与否都不选 gyoten/yaten。
        var disengage = Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(90, 0, SamuraiSen.None, SamuraiKaeshi.None),
            edgeDistance: 12f,
            level: 50,
            statuses: HealthyBuffs,
            worldHints: new WorldHints { IsAvailable = true, IsDashSafe = true, IsBackdashSafe = true },
            actionOverride: LockAtLevel50);
        var ogcdResult = ogcd(disengage, ctx);
        if (ogcdResult.Outcome == ResolverOutcome.Execute)
        {
            Assert.NotEqual("gyoten", ogcdResult.Intent.ActionKey.Value);
            Assert.NotEqual("yaten", ogcdResult.Intent.ActionKey.Value);
        }
    }

    // ── S1：WithOutlook 纯前瞻 ──

    [Theory]
    [InlineData(100, 1_300L)]
    [InlineData(50, 1_800L)]
    public void Outlook_PredictsNextHardcastWithRealCastTimeAndLead(byte level, long expectedCastMs)
    {
        var frozen = Freeze();
        Assert.NotNull(frozen.Outlook);
        var view = default(DecisionView);

        var frame = MidareFrame(frozen, edgeDistance: 2.5f, level: level, gcdRemainingMs: 0);
        var plan = frozen.Outlook!(frame, in view);
        Assert.Equal(OutlookPlan.MaxHorizonMs, plan.HorizonMs);
        Assert.Equal(1, (int)plan.Gcd.Count);
        var step = plan.Gcd.GetStep(0);
        Assert.Equal("midare-setsugekka", step.ActionKey.Value);
        Assert.Equal(expectedCastMs, step.CastTimeMs);
        Assert.Equal(0, step.StartOffsetMs);
        Assert.Equal(ActionTargetKind.ObjectId, step.Target.Kind);
        Assert.Equal(Enemy, step.Target.Value);

        // 滚动 GCD 350ms：起手提前量 350ms，仍带真实读条时长。
        var rolling = frame with
        {
            ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = 350 },
        };
        var rollingPlan = frozen.Outlook!(rolling, in view);
        Assert.Equal(1, (int)rollingPlan.Gcd.Count);
        Assert.Equal(350, rollingPlan.Gcd.GetStep(0).StartOffsetMs);
        Assert.Equal(expectedCastMs, rollingPlan.Gcd.GetStep(0).CastTimeMs);

        // 超过 500ms 视界：不预告（首版纯前瞻不是预测视野）。
        var tooFar = frame with
        {
            ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = 501 },
        };
        Assert.True(frozen.Outlook!(tooFar, in view).IsEmpty);
    }

    [Fact]
    public void Outlook_NoPreviewWhenMovingOutOfRangeTargetMissingOrSelfTargeted()
    {
        var frozen = Freeze();
        var view = default(DecisionView);

        // 1. 持续移动但其余条件可行：纯前瞻仍给出“下一发停步提前量”（供宿主 StopFlush 刹停），
        //    不是动作、不是承诺、也不是冻结；宿主明确 HoldCasts（不可停步）时才不预告。
        var moving = MidareFrame(frozen, edgeDistance: 2.5f, moving: true);
        var movingPlan = frozen.Outlook!(moving, in view);
        Assert.Equal(1, (int)movingPlan.Gcd.Count);
        Assert.Equal("midare-setsugekka", movingPlan.Gcd.GetStep(0).ActionKey.Value);
        Assert.Equal(1_300, movingPlan.Gcd.GetStep(0).CastTimeMs);
        var holdCasts = moving with { HoldCasts = true };
        Assert.True(frozen.Outlook!(holdCasts, in view).IsEmpty);

        // 1b. 移动中目标 7y（雪月花超距）或读条预算不足：不预告。
        var movingOutOfRange = MidareFrame(frozen, edgeDistance: 7f, moving: true);
        Assert.True(frozen.Outlook!(movingOutOfRange, in view).IsEmpty);
        var movingTightBudget = moving with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxStationaryMs = 849 },
        };
        Assert.True(frozen.Outlook!(movingTightBudget, in view).IsEmpty);

        // 2. 3 闪但目标 7y（雪月花 6y 超距）：下一发不是可读条战技，不预告。
        var outOfRange = MidareFrame(frozen, edgeDistance: 7f);
        Assert.True(frozen.Outlook!(outOfRange, in view).IsEmpty);

        // 3. 静止预算放不下：策略不启动读条，也不预告。
        var tightBudget = MidareFrame(frozen, edgeDistance: 2.5f) with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxStationaryMs = 849 },
        };
        Assert.True(frozen.Outlook!(tightBudget, in view).IsEmpty);

        // 4. 无当前目标：无法解析目标，不预告。
        var noTarget = Frame(frozen.ActionCatalog, new SamuraiGauge(20, 0, SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
            edgeDistance: 2.5f, statuses: HealthyBuffs, currentTarget: null);
        Assert.True(frozen.Outlook!(noTarget, in view).IsEmpty);

        // 5. 自身中心 AoE 读条（2 闪 + 3 个真实命中目标的天下五剑）无法证明与当前目标一致：不预告。
        var selfTargeted = Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
            edgeDistance: 2.5f,
            statuses: HealthyBuffs,
            extraEntities:
            [
                Hostile(AddA, new Vector3(2.0f, 0f, 1.5f)),
                Hostile(AddB, new Vector3(1.5f, 0f, -2.0f)),
            ]);
        var gcdResult = frozen.ResolverHandlers["Gcd:samurai-gcd"](selfTargeted, new ResolverContext(1, default));
        Assert.Equal("tenka-goken", gcdResult.Intent.ActionKey.Value);
        Assert.True(frozen.Outlook!(selfTargeted, in view).IsEmpty);
    }

    [Fact]
    public void Outlook_IsPureAndNeverEstablishesPendingState()
    {
        var frozen = Freeze();
        var view = default(DecisionView);
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);
        var lifecycleCtx = new LifecycleContext(1, default);
        var frame = MidareFrame(frozen, edgeDistance: 2.5f);

        // 连续多次前瞻（模拟宿主每帧调用/异常重入）：结果稳定且不产生动作。
        var first = frozen.Outlook!(frame, in view);
        var second = frozen.Outlook!(frame, in view);
        var third = frozen.Outlook!(frame, in view);
        Assert.False(first.IsEmpty);
        Assert.Equal(first, second);
        Assert.Equal(first, third);

        // 前瞻后再走真实 Update/Gcd：读条仍被正常选中（若前瞻写了 PostCast 防重入/承诺会把它挡掉）。
        frozen.Update?.Invoke(frame, lifecycleCtx);
        var result = gcd(frame, ctx);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal("midare-setsugekka", result.Intent.ActionKey.Value);

        // 再次前瞻与真实决策不串：同一帧重复求值仍一致（没有消耗一次性资源或冻结）。
        Assert.Equal(first, frozen.Outlook!(frame, in view));
        Assert.Equal("midare-setsugekka", gcd(frame, ctx).Intent.ActionKey.Value);
    }

    [Fact]
    public void IsCastGcdFlag_NotInheritedByInstantKaeshiStep()
    {
        var channel = new StubPositionalChannel();
        var frozen = Freeze(new StubHost(channel));
        var lifecycleCtx = new LifecycleContext(1, default);
        var frame = MidareFrame(frozen, edgeDistance: 2.5f);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var plan = channel.Current;
        Assert.True(plan.Count >= 2, $"Expected at least 2 positional steps, got {plan.Count}.");
        Assert.True(plan.GetStep(0).IsCastGcd, "Step[0] (Midare) must be marked IsCastGcd.");
        // 紧随读条的瞬发回返（Kaeshi: Setsugekka / Tendo variant）不得继承前置读条的 IsCastGcd 标记；
        // 更后面的步骤若合法地再次进入读条（如第二发雪月花）仍应正常标记。
        Assert.False(plan.GetStep(1).IsCastGcd, "Step[1] (instant Kaeshi) must not inherit IsCastGcd.");
    }

    // ── S2：回返/奥义/五剑/燕飞/晓天 射程与移动状态 ──

    [Fact]
    public void KaeshiSetsugekka_RespectsSixYalms_AndKaeshiNamikiri_EightYalms()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);

        // 回返雪月花：≤6y（含 5y 与 6.0y 边界）可用；6.01y 超距，不能靠虚构读条通过。
        ActionStateSnapshot NoTendoKaeshi(ActionStateSnapshot state) =>
            state.CanonicalId is 36967 or 36968 ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 } : state;
        foreach (var distance in new[] { 5f, 5.99f, 6f })
        {
            var frame = Frame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.Setsugekka),
                edgeDistance: distance, moving: true, statuses: HealthyBuffs, actionOverride: NoTendoKaeshi);
            var result = gcd(frame, ctx);
            Assert.Equal("kaeshi-setsugekka", result.Intent.ActionKey.Value);
        }

        var outOfRange = Frame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.Setsugekka),
            edgeDistance: 6.01f, moving: true, statuses: HealthyBuffs, actionOverride: NoTendoKaeshi);
        var outResult = gcd(outOfRange, ctx);
        Assert.NotEqual("kaeshi-setsugekka", outResult.Intent.ActionKey.Value ?? string.Empty);

        // 回返斩浪：≤8y（7y 持续移动可用；8.0y 边界可用）；8.01y 超距。
        foreach (var distance in new[] { 5f, 7f, 8f })
        {
            var frame = Frame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.Namikiri),
                edgeDistance: distance, moving: true, statuses: HealthyBuffs);
            var result = gcd(frame, ctx);
            Assert.Equal("kaeshi-namikiri", result.Intent.ActionKey.Value);
        }

        var namikiriFar = Frame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.Namikiri),
            edgeDistance: 8.01f, moving: true, statuses: HealthyBuffs);
        Assert.NotEqual("kaeshi-namikiri", gcd(namikiriFar, ctx).Intent.ActionKey.Value ?? string.Empty);
    }

    [Fact]
    public void TendoKaeshiVariants_FollowHitboxRangeAndLevelUnlock()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);

        // 天道回返雪月花：6y 内可用，6.01y 不可用（超距时回退到天道雪月花/燕飞等合法动作，不虚构命中）。
        var close = Frame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.Setsugekka),
            edgeDistance: 5f, moving: true,
            statuses: [.. HealthyBuffs, new StatusSnapshot(1, TendoKaeshiSetsugekkaReadyStatus, 1, 20_000, 1)]);
        Assert.Equal("tendo-kaeshi-setsugekka", gcd(close, ctx).Intent.ActionKey.Value);

        var far = close with
        {
            Entities = MoveTargetEdge(close, 6.01f),
            EntityIndex = default,
        };
        Assert.NotEqual("tendo-kaeshi-setsugekka", gcd(far, ctx).Intent.ActionKey.Value ?? string.Empty);

        // 天道回返五剑：自身中心 8y 圈内真实命中才启用（1 目标为真实命中，3 目标同样命中）。
        var goken = Frame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.Goken),
            edgeDistance: 4f,
            statuses: [.. HealthyBuffs, new StatusSnapshot(1, TendoKaeshiGokenReadyStatus, 1, 20_000, 1)]);
        var gokenPack = goken with
        {
            Entities = new[]
            {
                Hostile(Enemy, new Vector3(5f, 0f, 0f), isBoss: true),
                Hostile(AddA, new Vector3(2f, 0f, 1f)),
                Hostile(AddB, new Vector3(2f, 0f, -1f)),
            },
            EntityIndex = default,
        };
        var gokenPackResult = gcd(gokenPack, ctx);
        Assert.Equal("tendo-kaeshi-goken", gokenPackResult.Intent.ActionKey.Value);

        // 50 级未解锁：即使状态被置位也不选天道回返。
        var lv50 = Frame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.Setsugekka),
            edgeDistance: 5f, level: 50,
            statuses: [.. HealthyBuffs, new StatusSnapshot(1, TendoKaeshiSetsugekkaReadyStatus, 1, 20_000, 1)],
            actionOverride: LockAtLevel50);
        var lv50Result = gcd(lv50, ctx);
        Assert.NotEqual("tendo-kaeshi-setsugekka", lv50Result.Intent.ActionKey.Value ?? string.Empty);
        Assert.NotEqual("kaeshi-setsugekka", lv50Result.Intent.ActionKey.Value ?? string.Empty);
    }

    [Fact]
    public void OgiNamikiri_RequiresEightYalmsAndStationaryBudget()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);

        CombatFrame OgiFrame(float distance, bool moving = false)
        {
            var frame = Frame(
                frozen.ActionCatalog,
                new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.None),
                edgeDistance: distance,
                moving: moving,
                statuses: [.. HealthyBuffs, new StatusSnapshot(1, OgiNamikiriReadyStatus, 1, 20_000, 1)],
                actionOverride: s => s.CanonicalId is 16485 or 16486 or 36967 or 36968 or 25782
                    ? s with { IsUsable = false }
                    : s);
            return frame;
        }

        // 7y 站定可读 8y 奥义锥；8.0y 边界可用；8.01y 超距不可用。
        Assert.Equal("ogi-namikiri", gcd(OgiFrame(7f), ctx).Intent.ActionKey.Value);
        Assert.Equal("ogi-namikiri", gcd(OgiFrame(8f), ctx).Intent.ActionKey.Value);
        Assert.NotEqual("ogi-namikiri", gcd(OgiFrame(8.01f), ctx).Intent.ActionKey.Value ?? string.Empty);

        // 持续移动不启动读条。
        Assert.NotEqual("ogi-namikiri", gcd(OgiFrame(7f, moving: true), ctx).Intent.ActionKey.Value ?? string.Empty);

        // 读条预算：1.3s <= 850+450 可用；849 不可用。
        var fits = OgiFrame(7f) with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxStationaryMs = 850 },
        };
        Assert.Equal("ogi-namikiri", gcd(fits, ctx).Intent.ActionKey.Value);
        var shortBudget = fits with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxStationaryMs = 849 },
        };
        Assert.NotEqual("ogi-namikiri", gcd(shortBudget, ctx).Intent.ActionKey.Value ?? string.Empty);
    }

    [Fact]
    public void MidareAndTendoSetsugekka_RequireSixYalmsAndStationaryBudget()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);

        // 雪月花：5y/6.0y 站定可选；6.01y 超距。
        Assert.Equal("midare-setsugekka", gcd(MidareFrame(frozen, 5f), ctx).Intent.ActionKey.Value);
        Assert.Equal("midare-setsugekka", gcd(MidareFrame(frozen, 6f), ctx).Intent.ActionKey.Value);
        Assert.NotEqual("midare-setsugekka", gcd(MidareFrame(frozen, 6.01f), ctx).Intent.ActionKey.Value ?? string.Empty);
        // 持续移动不读条。
        Assert.NotEqual("midare-setsugekka", gcd(MidareFrame(frozen, 5f, moving: true), ctx).Intent.ActionKey.Value ?? string.Empty);

        // 100 级持天道：6y 内优先天道雪月花，6.01y 超距不虚构读条。
        CombatFrame TendoFrame(float distance) => Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
            edgeDistance: distance,
            statuses: [.. HealthyBuffs, new StatusSnapshot(1, TendoStatus, 1, 20_000, 1)],
            actionOverride: s => s.CanonicalId is 16485 or 16486 or 36967 or 36968 or 25782 or 25781 or 36965
                ? s with { IsUsable = false }
                : s);
        Assert.Equal("tendo-setsugekka", gcd(TendoFrame(5f), ctx).Intent.ActionKey.Value);
        Assert.Equal("tendo-setsugekka", gcd(TendoFrame(6f), ctx).Intent.ActionKey.Value);
        Assert.NotEqual("tendo-setsugekka", gcd(TendoFrame(6.01f), ctx).Intent.ActionKey.Value ?? string.Empty);

        // 读条预算 850/849 与起手等待 100/101 边界（已有同源判定，覆盖 100/101 精确值）。
        var fits = MidareFrame(frozen, 5f) with
        {
            ExecutionWindow = MidareFrame(frozen, 5f).ExecutionWindow with { GcdRemainingMs = 100 },
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxStationaryMs = 950 },
        };
        Assert.Equal("midare-setsugekka", gcd(fits, ctx).Intent.ActionKey.Value);
        var notFits = fits with
        {
            ExecutionWindow = fits.ExecutionWindow with { GcdRemainingMs = 101 },
        };
        Assert.NotEqual("midare-setsugekka", gcd(notFits, ctx).Intent.ActionKey.Value ?? string.Empty);
    }

    [Fact]
    public void GokenFamily_RequiresActualAoeHitsInRange()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);

        // 2 闪 + 天道状态 + 单目标 7y：五剑是自身中心 8y 圈，但只有主目标真实命中（1 目标）时不作为单体收尾。
        var singleTarget = Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
            edgeDistance: 7f,
            statuses: [.. HealthyBuffs, new StatusSnapshot(1, TendoStatus, 1, 20_000, 1)],
            actionOverride: s => s.CanonicalId is 16485 or 16486 or 36967 or 36968 or 25782 or 25781
                ? s with { IsUsable = false }
                : s);
        var singleResult = gcd(singleTarget, ctx);
        Assert.NotEqual("tendo-goken", singleResult.Intent.ActionKey.Value ?? string.Empty);
        Assert.NotEqual("tenka-goken", singleResult.Intent.ActionKey.Value ?? string.Empty);

        // 真实群体命中（3 个可攻击目标都在 8y 圈内）才启用天道五剑；无天道时用普通五剑。
        EntitySnapshot[] pack =
        [
            Hostile(Enemy, new Vector3(5f, 0f, 0f), isBoss: true),
            Hostile(AddA, new Vector3(2f, 0f, 1f)),
            Hostile(AddB, new Vector3(2f, 0f, -1f)),
        ];
        var tendingPack = singleTarget with { Entities = pack, EntityIndex = default };
        Assert.Equal("tendo-goken", gcd(tendingPack, ctx).Intent.ActionKey.Value);

        var noTendo = Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
            edgeDistance: 7f,
            statuses: HealthyBuffs,
            actionOverride: s => s.CanonicalId is 16485 or 16486 or 36967 or 36968 or 25782 or 25781 or 36965 or 36966
                ? s with { IsUsable = false }
                : s) with { Entities = pack, EntityIndex = default };
        Assert.Equal("tenka-goken", gcd(noTendo, ctx).Intent.ActionKey.Value);
    }

    [Fact]
    public void EnpiRange_EnhancedAndUnenhanced_20YalmsBothSides_NoPreSpentEnhanced()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);
        var fillerOff = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            [MobilitySettingKeys.AutoRangedFiller] = SettingValue.FromBool(false),
        });

        CombatFrame EnpiFrame(float distance, bool enhanced) => Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            edgeDistance: distance,
            statuses: enhanced ? [new StatusSnapshot(1, EnhancedEnpiStatus, 1, 15_000, 1)] : []);

        // 强化燕飞：9y/12y/20.0y 可用（20y 边界含）；20.01y 不可用。
        foreach (var distance in new[] { 9f, 12f, 20f })
            Assert.Equal("enpi", gcd(EnpiFrame(distance, enhanced: true), ctx).Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(EnpiFrame(20.01f, enhanced: true), ctx).Outcome);

        // 普通燕飞：既有填充策略允许（默认开启）时 9y/12y/20y 可用；20.01y 不可用。
        foreach (var distance in new[] { 9f, 12f, 20f })
            Assert.Equal("enpi", gcd(EnpiFrame(distance, enhanced: false), ctx).Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(EnpiFrame(20.01f, enhanced: false), ctx).Outcome);

        // 关闭普通燕飞填充且没有强化状态：12y 不预支强化燕飞，直接无决策（等待合法回场/接近）。
        Assert.Equal(ResolverOutcome.NoDecision, gcd(EnpiFrame(12f, enhanced: false), fillerOff).Outcome);
        // 持有真实强化状态时仍可打强化燕飞。
        Assert.Equal("enpi", gcd(EnpiFrame(12f, enhanced: true), fillerOff).Intent.ActionKey.Value);
    }

    [Fact]
    public void Gyoten_RangeAndSafetyLandingGates()
    {
        var frozen = Freeze();
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var ctx = new ResolverContext(1, default);

        CombatFrame GyotenFrame(
            float distance,
            bool moving = false,
            bool? dashSafe = true,
            bool? backdashSafe = true,
            WorldSpecialMode special = WorldSpecialMode.None,
            float? damageDashMaxRange = null)
        {
            var frame = Frame(
                frozen.ActionCatalog,
                new SamuraiGauge(50, 0, SamuraiSen.None, SamuraiKaeshi.None),
                edgeDistance: distance,
                moving: moving,
                statuses: HealthyBuffs,
                worldHints: new WorldHints
                {
                    IsAvailable = true,
                    IsDashSafe = dashSafe,
                    IsBackdashSafe = backdashSafe,
                    ImminentSpecialMode = special,
                },
                actionOverride: OnlyOgcd("gyoten"));
            return damageDashMaxRange is { } max ? frame with { DamageDashMaxRangeYalms = max } : frame;
        }

        // 12y / 20.0y 安全且静止：晓天回场可用；20.01y 超距不可用。
        Assert.Equal("gyoten", ogcd(GyotenFrame(12f), ctx).Intent.ActionKey.Value);
        Assert.Equal("gyoten", ogcd(GyotenFrame(20f), ctx).Intent.ActionKey.Value);
        Assert.NotEqual("gyoten", ogcd(GyotenFrame(20.01f), ctx).Intent.ActionKey.Value ?? string.Empty);

        // 宿主带伤害突进距离上限（15y）：12y 放行，18y 拒绝。
        Assert.Equal("gyoten", ogcd(GyotenFrame(12f, damageDashMaxRange: 15f), ctx).Intent.ActionKey.Value);
        Assert.NotEqual("gyoten", ogcd(GyotenFrame(18f, damageDashMaxRange: 15f), ctx).Intent.ActionKey.Value ?? string.Empty);

        // 危险落点/无回场：IsDashSafe=false 与 NoMovement 一律否决；晓天为前向突进，不受后跳标记 IsBackdashSafe=false 阻断。
        Assert.NotEqual("gyoten", ogcd(GyotenFrame(12f, dashSafe: false), ctx).Intent.ActionKey.Value ?? string.Empty);
        Assert.Equal("gyoten", ogcd(GyotenFrame(12f, dashSafe: true, backdashSafe: false), ctx).Intent.ActionKey.Value);
        Assert.NotEqual("gyoten", ogcd(GyotenFrame(12f, special: WorldSpecialMode.NoMovement), ctx).Intent.ActionKey.Value ?? string.Empty);

        // 人工/实测移动中：默认 HoldGyotenWhileMoving 一律否决（不自动突进）。
        Assert.NotEqual("gyoten", ogcd(GyotenFrame(12f, moving: true), ctx).Intent.ActionKey.Value ?? string.Empty);

        // 用户显式关闭自动晓天开关：不突进。
        var autoDashOff = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            [MobilitySettingKeys.AutoDamageDash] = SettingValue.FromBool(false),
        });
        Assert.NotEqual("gyoten", ogcd(GyotenFrame(12f), autoDashOff).Intent.ActionKey.Value ?? string.Empty);
    }

    [Fact]
    public void Gyoten_KenkiInFlightAndWeaveSlots_SharedBudgetNotDoubleReserved()
    {
        var frozen = Freeze();
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var ctx = new ResolverContext(1, default);

        CombatFrame GyotenFrame(byte kenki, ExecutionHistory? history = null, int weaveCapacity = 2, long gcdRemainingMs = 0)
        {
            var frame = Frame(
                frozen.ActionCatalog,
                new SamuraiGauge(kenki, 0, SamuraiSen.None, SamuraiKaeshi.None),
                edgeDistance: 12f,
                statuses: HealthyBuffs,
                gcdRemainingMs: gcdRemainingMs,
                remainingWeaveCapacity: weaveCapacity,
                worldHints: new WorldHints { IsAvailable = true, IsDashSafe = true, IsBackdashSafe = true },
                executionHistory: history,
                actionOverride: OnlyOgcd("gyoten"));
            return frame;
        }

        // 正常 10 剑气可回场。
        Assert.Equal("gyoten", ogcd(GyotenFrame(50), ctx).Intent.ActionKey.Value);
        // 剑气不足（5 < 10）。
        Assert.NotEqual("gyoten", ogcd(GyotenFrame(5), ctx).Intent.ActionKey.Value ?? string.Empty);

        // 先扣在途支出再验：在途震天（25）占 25 剑气，剩 5 不可回场；剩 15（总 40）才可回场。
        var inFlightShinten = History(Entry("shinten", 7490, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted));
        Assert.NotEqual("gyoten", ogcd(GyotenFrame(30, inFlightShinten), ctx).Intent.ActionKey.Value ?? string.Empty);
        Assert.Equal("gyoten", ogcd(GyotenFrame(40, inFlightShinten), ctx).Intent.ActionKey.Value);

        // 双动作不得共用同一份剑气：在途夜天（10）后只剩 10，仅够回场一次；同一份 10 剑气不能既算夜天又算晓天。
        var inFlightYaten = History(Entry("yaten", 7493, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted));
        Assert.NotEqual("gyoten", ogcd(GyotenFrame(10, inFlightYaten), ctx).Intent.ActionKey.Value ?? string.Empty);
        Assert.Equal("gyoten", ogcd(GyotenFrame(20, inFlightYaten), ctx).Intent.ActionKey.Value);

        // 两次插槽：只剩 1 插且 GCD 剩 500ms（<850ms）时晓天 800ms 动画锁放不下，不突进；
        // 同 1 插但 GCD 剩 900ms 或仍有 2 插时放行。
        Assert.NotEqual("gyoten", ogcd(GyotenFrame(50, weaveCapacity: 1, gcdRemainingMs: 500), ctx).Intent.ActionKey.Value ?? string.Empty);
        Assert.Equal("gyoten", ogcd(GyotenFrame(50, weaveCapacity: 1, gcdRemainingMs: 900), ctx).Intent.ActionKey.Value);
        Assert.Equal("gyoten", ogcd(GyotenFrame(50, weaveCapacity: 2, gcdRemainingMs: 500), ctx).Intent.ActionKey.Value);
    }

    // ── S3：默认关闭自动夜天/默想；手工默想仍受 ChannelGuard 保护 ──

    [Fact]
    public void DefaultSettings_NeverAutoYatenOrMeditate_AndManualMeditateStillProtected()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 默认设置下即使目标 4y 内、后跳安全且夜天可用，也不自动施放夜天。
        var yatenCandidate = Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(50, 0, SamuraiSen.None, SamuraiKaeshi.None),
            edgeDistance: 4f,
            statuses: HealthyBuffs,
            worldHints: new WorldHints { IsAvailable = true, IsDashSafe = true, IsBackdashSafe = true },
            actionOverride: OnlyOgcd("yaten"));
        var yatenResult = ogcd(yatenCandidate, ctx);
        if (yatenResult.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("yaten", yatenResult.Intent.ActionKey.Value);
        // 也不预支 15s 强化燕飞：12y 无强化状态且关闭填充时不打燕飞。
        var fillerOff = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            [MobilitySettingKeys.AutoRangedFiller] = SettingValue.FromBool(false),
        });
        Assert.Equal(ResolverOutcome.NoDecision, gcd(Frame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            edgeDistance: 12f), fillerOff).Outcome);

        // 2. 默认设置下无目标/长时间上天也不自动施放默想。
        var noTargetFrame = Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            edgeDistance: 12f,
            statuses: [],
            currentTarget: null,
            actionOverride: OnlyOgcd("meditate"));
        var idleGcd = gcd(noTargetFrame, ctx);
        Assert.False(idleGcd.Outcome == ResolverOutcome.Execute && idleGcd.Intent.ActionKey.Value == "meditate");
        var idleOgcd = ogcd(noTargetFrame, ctx);
        Assert.False(idleOgcd.Outcome == ResolverOutcome.Execute && idleOgcd.Intent.ActionKey.Value == "meditate");

        // 3. 手工默想引导中：GCD/oGCD 都被 ChannelGuard 挂起（StopLane），不会被自动规则打断或“自动取消”。
        var manualMeditate = Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            edgeDistance: 2.5f,
            statuses: [new StatusSnapshot(1, MeditateStatus, 1, 10_000, 1)]);
        Assert.Equal(ResolverOutcome.StopLane, gcd(manualMeditate, ctx).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, ogcd(manualMeditate, ctx).Outcome);
    }

    // ── S2：DowntimeInMs 与“是否仍有可攻击目标”分开（可转火不停手） ──

    [Fact]
    public void DowntimeWindowWithAttackableAdd_DoesNotStopDumpOrWasteSen()
    {
        var channel = new StubPositionalChannel();
        // M10S watery_grave 形态：主目标不可选中窗口内仍有水牢可打（时间轴窗口 339713–391826，取其中段）。
        var schedule = new TimelineSchedule(
            lengthMs: 521_791,
            segments: [new TimelineSegment(339_713, 391_826, TimelineWindowFlags.Untargetable)],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);
        var frozen = Freeze(new StubHost(channel, schedule));
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var ctx = new ResolverContext(1, default);

        CombatFrame AddFrame(
            SamuraiGauge gauge,
            StatusSnapshot[] statuses,
            Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
            ulong? currentTarget = AddA,
            Func<CombatFrame, CombatFrame>? mutate = null)
        {
            var frame = Frame(
                frozen.ActionCatalog,
                gauge,
                edgeDistance: 2.5f,
                statuses: statuses,
                extraEntities: [Hostile(AddA, new Vector3(3.5f, 0f, 0f))],
                currentTarget: currentTarget,
                actionOverride: actionOverride);
            frame = frame with
            {
                Encounter = frame.Encounter with { CombatElapsedMs = 350_000 },
            };
            return mutate is null ? frame : mutate(frame);
        }

        // 1. 水牢可打：1 闪无彼岸花 + 双 buff → 继续挂彼岸花（不因主目标不可选中而跳过 DoT）。
        var higanbanaFrame = AddFrame(
            new SamuraiGauge(20, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            HealthyBuffs,
            actionOverride: s => s.CanonicalId is MidareSetsugekkaId or 25781 or 25782 or 16485 or 16486 or 36967 or 36968 or 36965 or 36966
                ? s with { IsUsable = false }
                : s);
        var higanbanaResult = gcd(higanbanaFrame, ctx);
        Assert.Equal("higanbana", higanbanaResult.Intent.ActionKey.Value);

        // 2. 水牢可打：意气冲天仍按可用开启（旧口径把主目标退场当 0ms 停手会错过）。
        var ikishotenFrame = AddFrame(
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            [],
            actionOverride: OnlyOgcd("ikishoten"));
        Assert.Equal("ikishoten", ogcd(ikishotenFrame, ctx).Intent.ActionKey.Value);

        // 3. 水牢可打：不得把余闪叶隐折算成剑气（只有在确定停手/终战前才折算）。
        var hagakureFrame = AddFrame(
            new SamuraiGauge(90, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            HealthyBuffs,
            actionOverride: OnlyOgcd("hagakure"));
        Assert.NotEqual("hagakure", ogcd(hagakureFrame, ctx).Intent.ActionKey.Value ?? string.Empty);

        // 对照：终战前（FightRemaining <= 1 GCD）同一叶隐规则确实会触发，证明上面的否定有真实机会。
        var endOfFightSchedule = new TimelineSchedule(
            lengthMs: 351_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);
        var endFrozen = Freeze(new StubHost(new StubPositionalChannel(), endOfFightSchedule));
        var endFrame = Frame(
            endFrozen.ActionCatalog,
            new SamuraiGauge(90, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            edgeDistance: 2.5f,
            statuses: HealthyBuffs,
            actionOverride: OnlyOgcd("hagakure"));
        endFrame = endFrame with { Encounter = endFrame.Encounter with { CombatElapsedMs = 350_000 } };
        Assert.Equal("hagakure", endFrozen.ResolverHandlers["Ogcd:samurai-ogcd"](endFrame, ctx).Intent.ActionKey.Value);

        // 4. 对照：真正没有可攻击目标（水牢也未出现/不可选中）时，停手窗口按全局停手处理：
        //    1 闪彼岸花因 DoT 视界不足被跳过（不提前挂），而不是按“可打”处理。
        var noAddSchedule = new TimelineSchedule(
            lengthMs: 521_791,
            segments: [new TimelineSegment(339_713, 391_826, TimelineWindowFlags.Untargetable)],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);
        var noAddFrozen = Freeze(new StubHost(new StubPositionalChannel(), noAddSchedule));
        var noAddFrame = Frame(
            noAddFrozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            edgeDistance: 2.5f,
            statuses: HealthyBuffs,
            actionOverride: s => s.CanonicalId is MidareSetsugekkaId or 25781 or 25782 or 16485 or 16486 or 36967 or 36968 or 36965 or 36966
                ? s with { IsUsable = false }
                : s);
        noAddFrame = noAddFrame with
        {
            Encounter = noAddFrame.Encounter with { CombatElapsedMs = 350_000 },
            Entities = new[] { Hostile(Enemy, new Vector3(3.5f, 0f, 0f), targetable: false, isBoss: true) },
            EntityIndex = default,
        };
        Assert.NotEqual("higanbana", noAddFrozen.ResolverHandlers["Gcd:samurai-gcd"](noAddFrame, ctx).Intent.ActionKey.Value ?? string.Empty);
    }

    // ── 受理/拒绝/超时无残留（ACR 侧：PostCast 只由真实 Cast/History 观测派生） ──

    [Fact]
    public void RejectedOrTimedOutCast_LeavesNoPostCastSuppressionOrStaleOutlook()
    {
        var frozen = Freeze();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var view = default(DecisionView);
        var ctx = new ResolverContext(1, default);
        var lifecycleCtx = new LifecycleContext(1, default);
        var baseFrame = MidareFrame(frozen, edgeDistance: 2.5f);

        // 1. 只“获选/提交”但尚未观察到读条（RequestAccepted）：不得当作已发生读条，决策不被压制。
        var submittedFrame = baseFrame with
        {
            ExecutionHistory = History(Entry("midare-setsugekka", MidareSetsugekkaId, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, attempt: 1)),
        };
        Assert.Equal("midare-setsugekka", gcd(submittedFrame, ctx).Intent.ActionKey.Value);
        Assert.False(frozen.Outlook!(submittedFrame, in view).IsEmpty);

        // 2. 观察到读条（Cast 证据）但效果尚未落地：PostCast 防重入生效，GCD 暂挂、Outlook 不预告。
        var castFrame = baseFrame with
        {
            Header = baseFrame.Header with { SampledAtMs = SampledAtMs },
            ExecutionHistory = History(
                Entry("midare-setsugekka", MidareSetsugekkaId, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, attempt: 1, occurredAtMs: 4_900),
                Entry("midare-setsugekka", MidareSetsugekkaId, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.Cast, attempt: 1, occurredAtMs: 4_950)),
        };
        frozen.Update?.Invoke(castFrame, lifecycleCtx);
        Assert.NotEqual("midare-setsugekka", gcd(castFrame, ctx).Intent.ActionKey.Value ?? string.Empty);
        Assert.True(frozen.Outlook!(castFrame, in view).IsEmpty);

        // 3. 获选后请求被拒绝（Rejected）：无 PostCast 残留，下一帧立即可重新决策/预告。
        var rejectedFrame = baseFrame with
        {
            ExecutionHistory = History(
                Entry("midare-setsugekka", MidareSetsugekkaId, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, attempt: 2, occurredAtMs: 4_900),
                Entry("midare-setsugekka", MidareSetsugekkaId, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.HostCancellation, attempt: 2, occurredAtMs: 4_950)),
        };
        frozen.Update?.Invoke(rejectedFrame, lifecycleCtx);
        Assert.Equal("midare-setsugekka", gcd(rejectedFrame, ctx).Intent.ActionKey.Value);
        Assert.False(frozen.Outlook!(rejectedFrame, in view).IsEmpty);

        // 4. 获选后超时（TimedOut）：同样无残留、可立即重试。
        var timedOutFrame = baseFrame with
        {
            ExecutionHistory = History(
                Entry("midare-setsugekka", MidareSetsugekkaId, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, attempt: 3, occurredAtMs: 4_900),
                Entry("midare-setsugekka", MidareSetsugekkaId, ExecutionHistoryState.TimedOut, ExecutionEvidenceKind.HostTimeout, attempt: 3, occurredAtMs: 4_950)),
        };
        frozen.Update?.Invoke(timedOutFrame, lifecycleCtx);
        Assert.Equal("midare-setsugekka", gcd(timedOutFrame, ctx).Intent.ActionKey.Value);
        Assert.False(frozen.Outlook!(timedOutFrame, in view).IsEmpty);

        // 5. 取消（Cancelled，如读条被打断）：无 PostCast 残留，恢复后立即可再读条。
        var cancelledFrame = baseFrame with
        {
            ExecutionHistory = History(
                Entry("midare-setsugekka", MidareSetsugekkaId, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, attempt: 4, occurredAtMs: 4_700),
                Entry("midare-setsugekka", MidareSetsugekkaId, ExecutionHistoryState.Cancelled, ExecutionEvidenceKind.HostCancellation, attempt: 4, occurredAtMs: 4_750)),
        };
        frozen.Update?.Invoke(cancelledFrame, lifecycleCtx);
        Assert.Equal("midare-setsugekka", gcd(cancelledFrame, ctx).Intent.ActionKey.Value);
        Assert.False(frozen.Outlook!(cancelledFrame, in view).IsEmpty);

        // 6. 对照：真正生效（3 闪消耗 → 雪月花回返就绪）后 PostCast 解除，回返被正常选中。
        var appliedFrame = Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.Setsugekka),
            edgeDistance: 2.5f,
            statuses: new[] { HealthyBuffs[0], HealthyBuffs[1], new StatusSnapshot(1, TsubameGaeshiReadyStatus, 1, 20_000, 1) },
            actionOverride: s => s.CanonicalId is 36967 or 36968 ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 } : s) with
        {
            ExecutionHistory = History(
                Entry("midare-setsugekka", MidareSetsugekkaId, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, attempt: 5, occurredAtMs: 4_900),
                Entry("midare-setsugekka", MidareSetsugekkaId, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.Cast, attempt: 5, occurredAtMs: 4_950)),
        };
        frozen.Update?.Invoke(appliedFrame, lifecycleCtx);
        Assert.Equal("kaeshi-setsugekka", gcd(appliedFrame, ctx).Intent.ActionKey.Value);
    }

    // ── 辅助：帧构造与包加载 ──

    // ── 宿主可观察断言：纯前瞻停步预告 ≠ 排队冻结；获选受理后才冻结；取消后无残留 ──

    [Fact]
    public void HostObservable_OutlookPreviewDrivesStopFlushWithoutFreeze_ThenAcceptedCastFreezesAndCancelClears()
    {
        // 目标在 5y（近战圈外、居合 6y 内）；关闭普通燕飞填充，使移动中执行模态在“读条不可启动”时保持无决策，
        // 这样纯前瞻的停步预告不会被同帧瞬发动作覆盖，便于宿主可观察断言。
        var world = World(edgeDistance: 5f);
        var playerId = world.Player.ObjectId;
        world.SetStatuses(new[]
        {
            new StatusSnapshot(playerId, FugetsuStatus, playerId, 35_000, 1),
            new StatusSnapshot(playerId, FukaStatus, playerId, 35_000, 1),
        });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new SamuraiGauge(20, 0, SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
        });
        world.SetPlayer(world.Player with { IsMoving = true });

        RunInRotation(world, (host, combat) =>
        {
            var service = Assert.IsType<CombatRoutineService>(combat);
            var sawPreview = false;
            var freezeWhileMoving = false;
            var trace = new List<string>();
            for (var i = 0; i < 6; i++)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
                var hasPreview = service.TryGetOutlookCastPreview(out var preview);
                var freeze = service.IsPendingQueuedCastFreezeActive || service.IsPendingQueuedCastActive;
                var stopFlush = service.IsStopFlushDeferringCastNow;
                trace.Add($"f{i}:prev={hasPreview}:freeze={freeze}:stopFlush={stopFlush}:casting={world.CastingActionId}:moving={combat.Snapshot.LastFrame.Player.IsMoving}:att={combat.Snapshot.Attempts.Count}:rem={combat.Snapshot.Window.GcdRemainingMs}");
                if (hasPreview)
                {
                    sawPreview = true;
                    Assert.Equal("midare-setsugekka", preview.ActionKey.Value);
                    Assert.InRange(preview.CastTimeMs, 1, 3_000);
                    Assert.Equal(Enemy, preview.TargetObjectId);
                    Assert.True(preview.ExpiresAtMs > preview.SampledAtMs);
                    Assert.InRange(preview.StartOffsetMs, 0, preview.HorizonMs);
                    Assert.InRange(preview.HorizonMs, 1, OutlookPlan.MaxHorizonMs);
                }

                // 移动中：只输出纯预告；宿主不据此建立排队冻结/受理待发状态，也不接受该读条请求。
                if (freeze)
                    freezeWhileMoving = true;
            }

            var diag = string.Join(" || ", combat.Snapshot.Diagnostics.TakeLast(30));
            Assert.True(sawPreview, "Expected a pure outlook cast preview while moving. trace=" + string.Join(" | ", trace) + "; diagnostics=" + diag + "; lastFailure=" + world.LastFailureActionId + ":" + world.LastFailureReason);
            Assert.False(freezeWhileMoving, "A pure outlook preview must not establish queued cast freeze. trace=" + string.Join(" | ", trace));
            Assert.DoesNotContain(combat.Snapshot.Attempts, a => a.ActualId == MidareSetsugekkaId);
            Assert.Contains(combat.Snapshot.Diagnostics, d => d.StartsWith("Outlook:Preview:midare-setsugekka", StringComparison.Ordinal));
            Assert.Equal(0u, world.LastFailureActionId);

            // 停步后：候选获选且请求受理记账 → 既有 pending queued cast 路径建立排队冻结。
            world.SetPlayer(world.Player with { IsMoving = false });
            var frozeAfterStop = false;
            for (var i = 0; i < 6 && !frozeAfterStop; i++)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                if (service.IsPendingQueuedCastFreezeActive || service.IsPendingQueuedCastActive)
                {
                    frozeAfterStop = true;
                    break;
                }

                host.MockFramework.TriggerFrame();
            }

            Assert.True(frozeAfterStop, "Expected queued cast freeze after the cast request was accepted. trace=" + string.Join(" | ", trace) + "; diagnostics=" + diag + "; casting=" + world.CastingActionId);
            Assert.Contains(combat.Snapshot.Attempts, a =>
                a.ActualId == MidareSetsugekkaId && a.State is ActionAttemptState.Submitted or ActionAttemptState.Confirmed);

            // 读条已开始后强制移动打断：CastCancelled → 取消/中断后排队冻结与预告无残留。
            for (var i = 0; i < 4 && world.CastingActionId != MidareSetsugekkaId; i++)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(MidareSetsugekkaId, world.CastingActionId);
            // 再让宿主观察一帧“读条进行中”，随后强制移动打断（移动打断早于滑步窗）。
            world.Advance(100);
            host.MockFramework.TriggerFrame();
            host.MockFramework.TriggerFrame();
            Assert.Equal(MidareSetsugekkaId, world.CastingActionId);
            world.SetPlayer(world.Player with { IsMoving = true });
            for (var i = 0; i < 10; i++)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.CastingActionId);
            Assert.False(service.IsPendingQueuedCastFreezeActive, "Cancelled cast must clear queued cast freeze.");
            Assert.False(service.IsPendingQueuedCastActive, "Cancelled cast must clear pending queued cast state.");
            Assert.Contains(combat.Snapshot.Attempts, a => a.ActualId == MidareSetsugekkaId && a.State == ActionAttemptState.Cancelled);
            Assert.Equal(0u, world.LastFailureActionId);
        },
        loaded =>
        {
            Assert.True(loaded.Ui.SetControl(MobilitySettingKeys.AutoRangedFiller, SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
        });
    }

    private static CombatFrame MidareFrame(FrozenRotation frozen, float edgeDistance, byte level = 100, bool moving = false, long gcdRemainingMs = 0)
        => Frame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
            edgeDistance: edgeDistance,
            moving: moving,
            level: level,
            statuses: [.. HealthyBuffs, new StatusSnapshot(Enemy, HiganbanaStatus, 1, 45_000, 1)],
            gcdRemainingMs: gcdRemainingMs,
            actionOverride: s => s.CanonicalId is 16485 or 16486 or 36967 or 36968 or 25781 or 25782 or 36965 or 36966
                ? s with { IsUsable = false }
                : s);

    private static CombatFrame Frame(
        ActionCatalog catalog,
        SamuraiGauge gauge,
        float edgeDistance = 2.5f,
        bool moving = false,
        byte level = 100,
        StatusSnapshot[]? statuses = null,
        WorldHints worldHints = default,
        long gcdRemainingMs = 0,
        int remainingWeaveCapacity = 2,
        EntitySnapshot[]? extraEntities = null,
        ulong? currentTarget = Enemy,
        ExecutionHistory? executionHistory = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = SampledAtMs };
        harness.Player = new PlayerSnapshot(
            1, JobId.Samurai, level, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: currentTarget)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.Samurai, level, 100_000, 100_000, 10_000, 10_000, false));
        harness.Gauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null) { Samurai = gauge };
        harness.Encounter = new EncounterSnapshot(
            InCombat: true,
            CombatElapsedMs: SampledAtMs,
            CountdownRemainingMs: null,
            TerritoryId: 1,
            ContentId: 1,
            DutyState: DutyState.InProgress,
            WeatherId: 1,
            IsPvp: false,
            IsHighEndDuty: true,
            IsLevelSynced: level < 100,
            SyncedLevel: level < 100 ? level : null)
        {
            IsDungeon = false,
            InBossBattle = true,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(currentTarget is > 0 ? currentTarget : null);
        harness.Entities.Clear();
        // 玩家碰撞箱 0.5 + 目标碰撞箱 0.5：目标中心放在 edge + 1.0，使 hitbox 边缘距离精确等于 edge。
        harness.Entities.Add(Hostile(Enemy, new Vector3(edgeDistance + 1.0f, 0f, 0f), isBoss: true));
        if (extraEntities is not null)
            harness.Entities.AddRange(extraEntities);
        harness.Statuses.Clear();
        if (statuses is not null)
            harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        if (actionOverride is not null)
        {
            var overridden = captured.ActionStates.ToArray();
            for (var i = 0; i < overridden.Length; i++)
                overridden[i] = actionOverride(overridden[i]);
            captured = captured with { ActionStates = overridden };
        }

        return captured with
        {
            WorldHints = worldHints,
            ExecutionHistory = executionHistory ?? captured.ExecutionHistory,
            AutoTrueNorthEnabled = true,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_500,
                GcdRemainingMs: gcdRemainingMs,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: 2,
                AllowedWeaves: 2,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: remainingWeaveCapacity,
                CanSubmitGcd: true,
                OgcdQueueOpen: true,
                CanSubmitOgcd: true,
                SecondHalfOpen: false,
                ClosedForCycle: false,
                PrePullOpenMs: null),
        };
    }

    private static EntitySnapshot[] MoveTargetEdge(CombatFrame frame, float edgeDistance)
    {
        var entities = frame.Entities.ToArray();
        for (var i = 0; i < entities.Length; i++)
        {
            if (entities[i].ObjectId == Enemy)
                entities[i] = entities[i] with { PositionYalms = new Vector3(edgeDistance + 1.0f, 0f, 0f) };
        }

        return entities;
    }

    private static EntitySnapshot Hostile(ulong id, Vector3 position, bool targetable = true, bool isBoss = false)
        => new(
            id, (uint)id, CombatEntityCategory.Hostile, position, 0.5f, 0f,
            false, false, null, null, targetable, true, false, true,
            100_000, 100_000, 0, 0, null, IsDummy: false)
        {
            IsBoss = isBoss,
            IsPlayerCharacter = false,
        };

    private static Func<ActionStateSnapshot, ActionStateSnapshot> OnlyOgcd(params string[] enabledKeys)
        => state => state.ActionKey.Value is { Length: > 0 } key
            && key is not "potion"
            && key != "hakaze" && key != "jinpu" && key != "shifu" && key != "yukikaze"
            && key != "gekko" && key != "kasha" && key != "enpi" && key != "fuga" && key != "fuko"
            && key != "mangetsu" && key != "oka" && key != "higanbana" && key != "tenka-goken"
            && key != "midare-setsugekka" && key != "tendo-goken" && key != "tendo-setsugekka"
            && key != "kaeshi-goken" && key != "kaeshi-setsugekka" && key != "tendo-kaeshi-goken"
            && key != "tendo-kaeshi-setsugekka" && key != "ogi-namikiri" && key != "kaeshi-namikiri"
            && !enabledKeys.Contains(key)
            ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
            : state;

    private static ActionStateSnapshot LockAtLevel50(ActionStateSnapshot state)
        => state.ActionKey.Value is { } key && LockedAtLevel50.Contains(key)
            ? state with { IsUsable = false, IsUnlocked = false, ResolvedId = null, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
            : state;

    private static ExecutionHistory History(params ExecutionHistoryEntry[] entries) => new(entries);

    private static ExecutionHistoryEntry Entry(
        string key,
        uint actualId,
        ExecutionHistoryState state,
        ExecutionEvidenceKind evidence,
        long occurredAtMs = 4_900,
        int seq = 1,
        int attempt = 1)
        => new(
            Sequence: seq,
            AttemptId: new AttemptId(1, attempt),
            RequestId: null,
            ActionKey: new ActionCatalogKey(key),
            ActualId: actualId,
            ActorObjectId: 1,
            TargetObjectId: Enemy,
            TargetLocationYalms: null,
            OccurredAtMs: occurredAtMs,
            State: state,
            Evidence: evidence);

    private static FrozenRotation Freeze(ICombatRoutineHostAbilities? host = null)
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        var assemblyPath = Path.Combine(packageDir, "SamuraiAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        if (host is not null && package is ICombatRoutinePackageHost hostAware)
            hostAware.Start(host);
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private const string RotationKey = "AEAssist.ACR.SamuraiAI::ai.sam";

    private static SimulatedCombatWorld World(float edgeDistance = 2.5f)
    {
        var pack = JobCatalog.For(JobId.Samurai)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Samurai, Level = 100, Role = JobRole.MeleeDps, CurrentHp = 100_000 });
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, DutyState = DutyState.InProgress, IsHighEndDuty = true });
        world.DeclareRange(pack.World.ActionsForLevel(100));
        world.DeclareDamageModifiers(pack.World.DamageModifiers.ToArray());
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        world.SetEntities(new[]
        {
            new SimEntity(new EntitySnapshot(
                world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
                false, false, null, null, true, false, false, true,
                100_000, 100_000, 10_000, 10_000, null)
            {
                IsPlayerCharacter = true,
                Role = JobRole.MeleeDps,
            }, "Player"),
            // 玩家碰撞箱 0.5 + 目标碰撞箱 0.5：中心 edge+1.0y → hitbox 边缘恰好 edgeDistance。
            new SimEntity(new EntitySnapshot(
                Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(edgeDistance + 1.0f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, true,
                100_000, 100_000, 0, 0, null, IsDummy: true)
            {
                IsBoss = true,
            }, "Actor 10"),
        });
        return world;
    }

    private static void RunInRotation(
        SimulatedCombatWorld world,
        Action<MockDalamudHost, ICombatRoutineService> run,
        Action<LoadedRotation>? configure = null)
    {
        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
            for (var i = overrides.Count - 1; i >= 0; i--)
            {
                if (overrides[i].ServiceType == typeof(ICombatTimeline))
                    overrides.RemoveAt(i);
            }
            overrides.AddSingleton<ICombatTimeline>(new StaticTimeline(null));
        });
        try
        {
            var manager = App.Resolve<RotationManager>();
            SamuraiCombatRunTests.InstallBuiltSamuraiPackage(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            var loaded = Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation);
            configure?.Invoke(loaded);
            App.Resolve<Configuration>().TargetSelector.Enabled = false;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            host.MockFramework.TriggerFrame();
            combat.IsEnabled = true;
            run(host, combat);
        }
        finally
        {
            core.Dispose();
        }
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, Control: false, Shift: false, Alt: false);
    }

    private sealed class StaticTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    private sealed class StubPositionalChannel : IMeleePositionalPlanChannel
    {
        public MeleePositionalPlan Current { get; private set; }
        public void Publish(in MeleePositionalPlan plan) => Current = plan;
        public void Clear() => Current = MeleePositionalPlan.None;
    }

    private sealed class StubHost(IMeleePositionalPlanChannel channel, TimelineSchedule? schedule = null) : ICombatRoutineHostAbilities
    {
        public ICombatRoutineHostServices Services { get; } = new StubHostServices(channel, schedule);
        public IChatCommandHost Commands => throw new NotSupportedException();
        public IInterPluginHost Ipc => throw new NotSupportedException();
        public IGameChatHost Chat => throw new NotSupportedException();
        public IGameLogHost Log => throw new NotSupportedException();
    }

    private sealed class StubHostServices(IMeleePositionalPlanChannel channel, TimelineSchedule? schedule) : ICombatRoutineHostServices
    {
        private readonly StaticTimeline? _timeline = schedule is null ? null : new StaticTimeline(schedule);

        public T? Get<T>() where T : class =>
            typeof(T) == typeof(IMeleePositionalPlanChannel) ? channel as T
            : typeof(T) == typeof(ICombatTimeline) ? _timeline as T
            : null;

        public object? Get(Type serviceType) =>
            serviceType == typeof(IMeleePositionalPlanChannel) ? channel
            : serviceType == typeof(ICombatTimeline) ? _timeline
            : null;
    }
}
