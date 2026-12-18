using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Scripting;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 阶段感知时间轴执行引擎回归网：
/// 覆盖 <c>OnMechanic</c> 半开窗口与不补放、<c>OnPhaseEnter</c>/<c>AtPhaseTime</c>/<c>OnPhaseFrame</c>、
/// <c>OnStatusApplied</c> 四作用域隔离与边沿重臂、<c>OnBossCast</c>/<c>OnCombatEvent</c> 计数、
/// <c>DeclareFlag</c>/<c>DeclareInt</c> 与 <see cref="RotationFactStore"/> 隔离、静态爆发窗、暂停不补放、
/// 原子发布与稳态零堆分配。
/// </summary>
public sealed class TimelineInterpreterTests
{
    private readonly HeadlessCombatHarness _harness = new();

    [Fact]
    public void OnMechanicResolvesAllThreeOverloadsAndUsesHalfOpenWindowWithoutLateReplay()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace MechScripts;

            public sealed class MechanicWindowScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    // 10_000 - 2_000 = 8_000, window = [8_000, 10_000)
                    plan.OnMechanic("rw-1", TimelineAnchor.Start, leadMs: 2000, windowMs: 2000).UseCommand("cmd.rw");
                    // impact = 15_000 + 3_000 = 18_000, lead = 1_000 -> 17_000, window = [17_000, 18_000)
                    plan.OnMechanic("p1", "tb-1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 1000).UseCommand("cmd.tb");
                    // 2nd occurrence of 20002 at 30_000 -> [28_000, 29_000)
                    plan.OnMechanic("p1", 20002u, occurrence: 2, TimelineAnchor.Start, leadMs: 2000, windowMs: 1000).UseCommand("cmd.aoe2");
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph("p1",
            [
                new TimelinePhase("p1", "Phase 1", null, [],
                [
                    new TimelineEncounterEvent("rw-1", 10_000, 20001, "Raidwide", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                    new TimelineEncounterEvent("tb-1", 15_000, 20002, "Buster 1", 3000, 3000, TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High, "p1"),
                    new TimelineEncounterEvent("aoe-2", 30_000, 20002, "Buster 2", 3000, 3000, TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High, "p1"),
                ], [], []),
            ]));

        using var compiled = CompileScript(source, out var plan, schedule);
        var interpreter = Publish(compiled, plan, schedule);

        // 7_999ms: rw-1 尚未到窗口
        Assert.Empty(Names(TickAt(interpreter, 1000)));
        Assert.Empty(Names(TickAt(interpreter, 8999)));

        // 8_000ms (now=9000): rw-1 命中并仅触发一次
        Assert.Equal(["cmd.rw"], Names(TickAt(interpreter, 9000)));
        Assert.Empty(Names(TickAt(interpreter, 9500)));

        // 直接跳过 tb-1 窗口 [17_000, 18_000) 到 19_000ms (now=20_000): 绝不迟到补放
        Assert.Empty(Names(TickAt(interpreter, 20_000)));

        // 28_000ms (now=29_000): aoe-2 第 2 次出现命中
        Assert.Equal(["cmd.aoe2"], Names(TickAt(interpreter, 29_000)));
        Assert.Empty(Names(TickAt(interpreter, 29_500)));
    }

    [Fact]
    public void PhaseEnterPhaseTimeAndPhaseFrameRespectVisitAndPollSemantics()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace PhaseFlowScripts;

            public sealed class PhaseFlowScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.DeclareInt("pollCalls", 0);
                    plan.OnPhaseEnter("p1").UseCommand("enter.p1");
                    plan.OnPhaseEnter("p2").UseCommand("enter.p2");
                    plan.AtPhaseTime("p1", 500, windowMs: 500).Poll(PollUntilReady);
                    plan.OnPhaseFrame("p2").UseCommand("frame.p2");
                }

                private static bool PollUntilReady(in CombatFrame frame, ITimelineJobContext context)
                {
                    var calls = context.GetInt("pollCalls") + 1;
                    context.SetInt("pollCalls", calls);
                    if (calls < 2)
                        return false;
                    context.InvokeCommand("poll.done");
                    return true;
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph("p1",
            [
                new TimelinePhase("p1", "P1", null, [], [], [new("p2", TimelinePhaseTrigger.Time(1200))], []),
                new TimelinePhase("p2", "P2", null, [], [], [new("p1", TimelinePhaseTrigger.Time(300))], [], reentrant: true),
            ]));

        using var compiled = CompileScript(source, out var plan, schedule);
        using var host = CreateHost(compiled, plan, schedule, "enter.p1", "enter.p2", "poll.done", "frame.p2");
        var interpreter = Publish(compiled, plan, schedule);

        // 倒计时期间不触发任何阶段动作
        Assert.Empty(TickCountdown(interpreter, 500, 3000, host));

        // 进战进入 p1 (elapsed=0)
        Assert.Equal(["enter.p1"], TickWithHost(interpreter, 1000, host));
        Assert.Empty(TickWithHost(interpreter, 1499, host));

        // 500ms: 首次轮询返回 false
        Assert.Empty(TickWithHost(interpreter, 1500, host));
        Assert.Equal(1L, interpreter.Variables["pollCalls"].Int64);

        // 600ms: 第二次轮询返回 true 并触发 poll.done
        Assert.Equal(["poll.done"], TickWithHost(interpreter, 1600, host));
        Assert.Equal(2L, interpreter.Variables["pollCalls"].Int64);

        // 已完成本次访问的 Poll，不再重复调用
        Assert.Empty(TickWithHost(interpreter, 1700, host));
        Assert.Equal(2L, interpreter.Variables["pollCalls"].Int64);

        // 1200ms (now=2200): 转入 p2，触发 OnPhaseEnter("p2") 与 OnPhaseFrame("p2")
        Assert.Equal(["enter.p2", "frame.p2"], TickWithHost(interpreter, 2200, host));
        Assert.Equal(["frame.p2"], TickWithHost(interpreter, 2300, host));

        // 300ms in p2 (now=2500): 重入 p1，enter.p1 再次触发
        Assert.Equal(["enter.p1"], TickWithHost(interpreter, 2500, host));
    }

    [Fact]
    public void OnStatusAppliedIsolatesScopesThresholdsAndRearmsOnEdge()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace StatusScripts;

            public sealed class StatusScopeScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("global");
                    plan.OnStatusApplied("global", 101u, TimelineStatusScope.Player, minStacks: 2, minRemainingMs: 3000).UseCommand("cmd.player");
                    plan.OnStatusApplied("global", 102u, TimelineStatusScope.CurrentTarget).UseCommand("cmd.target");
                    plan.OnStatusApplied("global", 103u, TimelineStatusScope.Boss).UseCommand("cmd.boss");
                    plan.OnStatusApplied("global", 104u, TimelineStatusScope.AnyParty).UseCommand("cmd.party");
                }
            }
            """;

        using var compiled = CompileScript(source, out var plan);
        var interpreter = Publish(compiled, plan);

        _harness.Entities.Clear();
        _harness.Entities.Add(new EntitySnapshot(10, 100, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, false, null, null, true, true, false, true, 1000, 1000, 0, 0, null) { IsBoss = true });
        _harness.Entities.Add(new EntitySnapshot(20, 200, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, false, null, null, true, true, false, true, 1000, 1000, 0, 0, null) { IsBoss = false });
        _harness.Party.Clear();
        _harness.Party.Add(new PartyMemberSnapshot(2, 2, JobId.WhiteMage, 100, 100, 100, 1000, 1000, false));
        _harness.CurrentTarget = new CurrentTargetSnapshot(20);

        // 非玩家身上的 101、非 Boss 身上的 103、层数/剩余时间不足的 101 均不得误触发
        _harness.Statuses.Clear();
        _harness.Statuses.Add(new StatusSnapshot(20, 101u, 1, 5000, Stacks: 3));
        _harness.Statuses.Add(new StatusSnapshot(1, 101u, 1, 2000, Stacks: 2));
        _harness.Statuses.Add(new StatusSnapshot(20, 103u, 1, 5000, Stacks: 1));
        Assert.Empty(Names(TickAt(interpreter, 1000)));

        // 四个作用域同时精确满足条件 -> 全部触发一次
        _harness.Statuses.Clear();
        _harness.Statuses.Add(new StatusSnapshot(1, 101u, 1, 4000, Stacks: 2));
        _harness.Statuses.Add(new StatusSnapshot(20, 102u, 1, 4000, Stacks: 1));
        _harness.Statuses.Add(new StatusSnapshot(10, 103u, 1, 4000, Stacks: 1));
        _harness.Statuses.Add(new StatusSnapshot(2, 104u, 1, 4000, Stacks: 1));
        Assert.Equal(["cmd.player", "cmd.target", "cmd.boss", "cmd.party"], Names(TickAt(interpreter, 1100)));

        // 持续存在 -> 上升沿不再重复触发
        Assert.Empty(Names(TickAt(interpreter, 1200)));

        // 玩家 101 消失后再重新获得 -> 重新触发 cmd.player
        _harness.Statuses.RemoveAt(0);
        Assert.Empty(Names(TickAt(interpreter, 1300)));
        _harness.Statuses.Add(new StatusSnapshot(1, 101u, 1, 5000, Stacks: 2));
        Assert.Equal(["cmd.player"], Names(TickAt(interpreter, 1400)));
    }

    [Fact]
    public void OnBossCastAndOnCombatEventRespectStagesOccurrencesAndActorFilter()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace CastEventScripts;

            public sealed class CastAndEventScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnBossCast("p1", 5001u, TimelineCastStage.Start, occurrence: 2).UseCommand("cast.start.2");
                    plan.OnBossCast("p1", 5001u, TimelineCastStage.Finish, occurrence: 0).UseCommand("cast.finish.all");
                    plan.OnCombatEvent("p1", CombatEventKind.MapEffect, actionId: 0x00020001u, occurrence: 1).UseCommand("map.once");
                    plan.OnCombatEvent("p1", CombatEventKind.Headmarker, actionId: 139u, actorDataId: 100u, occurrence: 0).UseCommand("hm.boss");
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));

        using var compiled = CompileScript(source, out var plan, schedule);
        var interpreter = Publish(compiled, plan, schedule);

        _harness.Entities.Clear();
        _harness.Entities.Add(new EntitySnapshot(10, 100, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, true, 5001u, 2000, true, true, false, true, 1000, 1000, 0, 0, null) { IsBoss = true });
        _harness.Entities.Add(new EntitySnapshot(20, 200, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, true, 5001u, 2000, true, true, false, true, 1000, 1000, 0, 0, null) { IsBoss = false });

        // Frame 1: Boss 第 1 次开始读条（小怪读条必须被忽略），MapEffect 命中
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.MapEffect, 0, 0x00020001u, 1000, 1, 1));
        _harness.Events.Add(new CombatEvent(CombatEventKind.Headmarker, 20, 139u, 1000, 1, 2)); // actorDataId=200 不匹配 100
        Assert.Equal(["map.once"], Names(TickAt(interpreter, 1000)));

        // Frame 2: Boss 仍在读条 5001 -> 不会重复计为第 2 次；重复 MapEffect 也不再触发 occurrence=1
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.MapEffect, 0, 0x00020001u, 1100, 1, 3));
        Assert.Empty(Names(TickAt(interpreter, 1100)));

        // Frame 3: CastFinished + Headmarker on Boss(10)
        _harness.Entities[0] = _harness.Entities[0] with { IsCasting = false, CastActionId = null };
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.CastFinished, 10, 5001u, 1200, 1, 4));
        _harness.Events.Add(new CombatEvent(CombatEventKind.Headmarker, 10, 139u, 1200, 1, 5));
        Assert.Equal(["cast.finish.all", "hm.boss"], Names(TickAt(interpreter, 1200)));

        // Frame 4: Boss 第 2 次开始读条 5001 -> 命中 occurrence=2
        _harness.Entities[0] = _harness.Entities[0] with { IsCasting = true, CastActionId = 5001u };
        _harness.Events.Clear();
        Assert.Equal(["cast.start.2"], Names(TickAt(interpreter, 1300)));
    }

    [Fact]
    public void FlagsIntsBurstWindowsAndFactsSyncAndResetAcrossRuns()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace StateScripts;

            public sealed class StateAndBurstScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.DeclareFlag("rouletteUsed", defaultValue: false);
                    plan.DeclareInt("step", defaultValue: 7);
                    plan.HoldBurstWindow("p1", 1000, 2000);
                    plan.AllowBurstWindow("p1", 1500, 2500);
                    plan.OnPhaseEnter("p1").Run(OnEnter);
                    plan.OnPhaseFrame("p1").Run(OnFrame);
                }

                private static void OnEnter(in CombatFrame frame, ITimelineJobContext context)
                {
                    if (context.GetFlag("rouletteUsed"))
                        return;
                    context.SetFlag("rouletteUsed", true);
                    context.SetInt("step", context.GetInt("step") + 1);
                    context.InvokeCommand("armed.once");
                }

                private static void OnFrame(in CombatFrame frame, ITimelineJobContext context)
                {
                    if (context.TryGetFact("burst.ready", out var val) && val.Bool)
                        context.InvokeCommand("fact.armed");
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));

        using var compiled = CompileScript(source, out var plan, schedule);
        using var host = CreateHost(compiled, plan, schedule, "armed.once", "fact.armed");
        var interpreter = Publish(compiled, plan, schedule);
        var facts = new RotationFactStore([new RotationFactDeclaration("burst.ready", RotationFactKind.Bool)], interpreter);

        // 第 1 帧 (elapsed=0): OnEnter 设置 Flag=true、Int=8 并同帧立即生效，fact 尚未写入 -> 仅派发 armed.once
        Assert.Equal(["armed.once"], TickWithHost(interpreter, 1000, host, facts));
        Assert.True(interpreter.Variables["rouletteUsed"].Bool);
        Assert.Equal(8L, interpreter.Variables["step"].Int64);
        Assert.True(facts.TryGet("rouletteUsed", out var mirrorFlag) && mirrorFlag.Bool);
        Assert.True(facts.TryGet("step", out var mirrorInt) && mirrorInt.Integer == 8L);
        Assert.False(interpreter.ScopeHoldsBurst);

        // 写入 fact 后下一帧读到；elapsed=1000..1499 命中 HoldBurstWindow
        facts.SetFact("burst.ready", SettingValue.FromBool(true));
        Assert.Equal(["fact.armed"], TickWithHost(interpreter, 2000, host, facts));
        Assert.True(interpreter.ScopeHoldsBurst);

        // elapsed=1500 落入后声明的 AllowBurstWindow [1500, 2500) -> 解除静态 hold
        Assert.Equal(["fact.armed"], TickWithHost(interpreter, 2500, host, facts));
        Assert.False(interpreter.ScopeHoldsBurst);

        // 暂停状态下脱战仍须立即复位 run，使 Flag/Int 与 Fact 全部回到默认值/Unknown
        interpreter.SetPaused(true);
        Assert.Empty(TickWithHost(interpreter, 2600, host, facts, inCombat: false));
        interpreter.SetPaused(false);

        Assert.False(interpreter.Variables["rouletteUsed"].Bool);
        Assert.Equal(7L, interpreter.Variables["step"].Int64);
        Assert.False(facts.TryGetFact("burst.ready", out _));

        // 下一场重新进战：armed.once 再次触发，而旧 fact 不复存在
        Assert.Equal(["armed.once"], TickWithHost(interpreter, 3000, host, facts));
    }

    [Fact]
    public void PauseSuppressesDispatchAndDoesNotReplayAfterResume()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace PauseScripts;

            public sealed class PauseScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("global");
                    plan.OnCombatEvent("global", CombatEventKind.ActionEffect, actionId: 42u).UseCommand("reacted");
                }
            }
            """;

        using var compiled = CompileScript(source, out var plan);
        var interpreter = Publish(compiled, plan);

        interpreter.SetPaused(true);
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 7, 42u, 10, 1, 1));
        Assert.Empty(Names(TickAt(interpreter, 1000)));

        interpreter.SetPaused(false);
        _harness.Events.Clear();
        Assert.Empty(Names(TickAt(interpreter, 1100)));

        _harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 7, 42u, 20, 1, 2));
        Assert.Equal(["reacted"], Names(TickAt(interpreter, 1200)));
    }

    [Fact]
    public void PublishRejectsStaleOwnerOverCapacityAndMissingPhaseGraphForPhaseBound()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace ValidationScripts;

            public sealed class TwoWatchScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.OnPhaseFrame("*").UseCommand("good");
                    plan.OnPhaseEnter("*").UseCommand("extra");
                }
            }
            """;

        using var compiled = CompileScript(source, out var plan);
        var owner = PackageSessionKey.Create("owner");
        var interpreter = new TimelineInterpreter();

        Assert.Equal(
            TimelineRejectionReason.StaleOwner,
            interpreter.Publish(new TimelinePublication(owner, null, ["S.cs"], plan, compiled), PackageSessionKey.Create("other")));

        var tinyWatch = new TimelineInterpreter(watchCapacity: 1);
        Assert.Equal(
            TimelineRejectionReason.CapacityExceeded,
            tinyWatch.Publish(new TimelinePublication(owner, null, ["S.cs"], plan, compiled), owner));

        // 合法发布先落地
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(new TimelinePublication(owner, null, ["S.cs"], plan, compiled), owner));
        Assert.Contains("good", Names(TickAt(interpreter, 1000)));

        // 无 phaseGraph 的发布若含 phaseBound: true -> 原子拒绝并保留上一份有效计划
        const string badBoundSource = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace ValidationScripts;

            public sealed class BadBoundScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.OnPhaseEnter("*").HoldBurst(500, phaseBound: true);
                }
            }
            """;
        using var badCompiled = CompileScript(badBoundSource, out var badPlan);
        Assert.Equal(
            TimelineRejectionReason.InvalidValue,
            interpreter.Publish(new TimelinePublication(owner, null, ["Bad.cs"], badPlan, badCompiled), owner));

        Assert.Contains("good", Names(TickAt(interpreter, 1100)));
    }

    [Fact]
    public void SteadyStateTickWithActiveScriptAndWatchesAllocatesZeroBytes()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace PerfScripts;

            public sealed class ZeroAllocWatchScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.DeclareFlag("seen", false);
                    plan.DeclareInt("ticks", 0);
                    plan.HoldBurstWindow("p1", 5000, 10000);
                    plan.OnPhaseEnter("p1").Run(OnEnter);
                    plan.OnStatusApplied("p1", 555u, TimelineStatusScope.Boss).Run(OnBossDebuff);
                    plan.OnBossCast("p1", 9001u, TimelineCastStage.Start).Run(OnCast);
                    plan.OnPhaseFrame("p1").Run(OnFrame);
                }

                private static void OnEnter(in CombatFrame frame, ITimelineJobContext ctx) => ctx.SetFlag("seen", true);
                private static void OnBossDebuff(in CombatFrame frame, ITimelineJobContext ctx) => ctx.SetFlag("seen", true);
                private static void OnCast(in CombatFrame frame, ITimelineJobContext ctx) => ctx.SetFlag("seen", true);
                private static void OnFrame(in CombatFrame frame, ITimelineJobContext ctx)
                {
                    if (frame.HasBossStatus(555u) && frame.HasTargetableEnemy(100u))
                        ctx.SetInt("ticks", ctx.GetInt("ticks") + 1);
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));

        using var compiled = CompileScript(source, out var plan, schedule);
        using var host = CreateHost(compiled, plan, schedule);
        var interpreter = Publish(compiled, plan, schedule);

        _harness.Entities.Clear();
        _harness.Entities.Add(new EntitySnapshot(10, 100, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, false, null, null, true, true, false, true, 1000, 1000, 0, 0, null) { IsBoss = true });
        _harness.Statuses.Clear();
        _harness.Statuses.Add(new StatusSnapshot(10, 555u, 1, 5000, 1));

        for (var i = 0; i < 64; i++)
        {
            _harness.NowMs += 16;
            Assert.True(_harness.Publish(frame =>
            {
                interpreter.Tick(in frame, null, host);
                _ = interpreter.DrainDispatched();
                host.ClearBufferedOutputs();
            }));
        }

        var minAllocated = long.MaxValue;
        for (var round = 0; round < 5; round++)
        {
            long allocated = 0;
            Assert.True(_harness.Publish(frame =>
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 100; i++)
                {
                    interpreter.Tick(in frame, null, host);
                    _ = interpreter.DrainDispatched();
                    host.ClearBufferedOutputs();
                }
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            }));
            minAllocated = Math.Min(minAllocated, allocated);
        }

        Assert.Equal(0, minAllocated);
        Assert.True(interpreter.Variables["ticks"].Int64 > 0);
    }

    [Fact]
    public void TimelineFrameQueryExtensionsWorkZeroAllocationOnCombatFrame()
    {
        _harness.Entities.Clear();
        _harness.Entities.Add(new EntitySnapshot(10, 100, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, false, null, null, true, true, false, true, 1000, 1000, 0, 0, null) { IsBoss = true });
        _harness.Entities.Add(new EntitySnapshot(20, 200, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, false, null, null, true, true, false, true, 1000, 1000, 0, 0, null) { IsBoss = false });
        _harness.Party.Clear();
        _harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.Bard, 100, 500, 1000, 10_000, 10_000, false));
        _harness.Party.Add(new PartyMemberSnapshot(2, 2, JobId.WhiteMage, 100, 900, 1000, 10_000, 10_000, false));
        _harness.Statuses.Clear();
        _harness.Statuses.Add(new StatusSnapshot(1, 11u, 1, 5000, 1));
        _harness.Statuses.Add(new StatusSnapshot(2, 22u, 1, 1500, 1));
        _harness.Statuses.Add(new StatusSnapshot(10, 33u, 1, 4000, 1));

        Assert.True(_harness.Publish(frame =>
        {
            Assert.True(frame.HasPlayerStatus(11u, 3000));
            Assert.False(frame.HasPlayerStatus(11u, 6000));
            Assert.True(frame.HasPartyStatus(22u, 1000));
            Assert.True(frame.HasBossStatus(33u, 3000));
            Assert.True(frame.HasTargetableEnemy(200u));
            Assert.False(frame.HasTargetableEnemy(999u));
            Assert.Equal(1, frame.CountInjuredParty(0.75, out var spread));
            Assert.Equal(0.4, spread, 3);
        }));
    }

    [Fact]
    public void LiveBurstStateFollowsEarlyPhaseTransitionOverlapOrderAndDynamicHold()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace BurstStateScripts;

            public sealed class MultiPhaseBurstScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    // p1 声明 [0, 20000) 允许；验证覆盖顺序与实时残余。
                    plan.AllowBurstWindow("p1", 0, 20_000);
                    plan.HoldBurstWindow("p1", 10_000, 12_000);
                    // p2 先禁后开：后声明的 Allow [5000, 25000) 覆盖前面重叠区间 [0, 10000)。
                    plan.HoldBurstWindow("p2", 0, 10_000);
                    plan.AllowBurstWindow("p2", 5_000, 25_000);
                    // 阶段进入 p1 时 4000..4500ms 动态压制爆发，验证动态租约压过静态允许窗。
                    plan.AtPhaseTime("p1", 4_000, windowMs: 100).HoldBurst(maxDurationMs: 1_500, phaseBound: true);
                }
            }
            """;

        var bossId = 9001UL;
        _harness.Entities.Clear();
        _harness.Entities.Add(new EntitySnapshot(bossId, 100, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null) { IsBoss = true });

        var graph = new TimelinePhaseGraph(
            "p1",
            [
                new TimelinePhase(
                    "p1",
                    "P1",
                    null,
                    [],
                    [],
                    [new("p2", TimelinePhaseTrigger.HpBelow(80f, 100u))],
                    [])
                {
                    ExpectedDurationMs = 60_000,
                },
                new TimelinePhase("p2", "P2", null, [], [], [], []),
            ]);
        var schedule = new TimelineSchedule(180_000, [], [], [], [], [], graph);

        using var compiled = CompileScript(source, out var plan, schedule);
        using var host = CreateHost(compiled, plan, schedule);
        var interpreter = Publish(compiled, plan, schedule);

        // t=1000 (p1 elapsed=0): 在 p1 首个 Allowed [0, 10000) 内，残余 10000。
        TickWithHost(interpreter, 1_000, host);
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);
        Assert.True(interpreter.BurstState.HasBurstWindows);
        Assert.Equal(TimelineBurstPolicy.Allowed, interpreter.BurstState.Policy);
        Assert.Equal(10_000L, interpreter.BurstState.WindowRemainingMs);
        Assert.Equal(0L, interpreter.BurstState.WindowElapsedMs);
        Assert.Equal(0L, interpreter.BurstState.NextWindowInMs);

        // t=5000 (p1 elapsed=4000): 触发 HoldBurst(maxDurationMs=1500) 动态压制静态允许窗。
        TickWithHost(interpreter, 5_000, host);
        Assert.Equal(TimelineBurstPolicy.Forbidden, interpreter.BurstState.Policy);
        Assert.Equal(0L, interpreter.BurstState.WindowRemainingMs);
        Assert.Null(interpreter.BurstState.WindowElapsedMs);

        // t=12000 (p1 elapsed=11000): 命中 p1 显式 Hold [10000, 12000)，下一恢复允许段在 12000 (1000ms 后)。
        TickWithHost(interpreter, 12_000, host);
        Assert.True(interpreter.ScopeHoldsBurst);
        Assert.Equal(TimelineBurstPolicy.Forbidden, interpreter.BurstState.Policy);
        Assert.Equal(1_000L, interpreter.BurstState.NextWindowInMs);

        // t=14000 (p1 elapsed=13000): 进入恢复段 [12000, 20000)，elapsed=1000，remaining=7000。
        TickWithHost(interpreter, 14_000, host);
        Assert.False(interpreter.ScopeHoldsBurst);
        Assert.Equal(TimelineBurstPolicy.Allowed, interpreter.BurstState.Policy);
        Assert.Equal(7_000L, interpreter.BurstState.WindowRemainingMs);
        Assert.Equal(1_000L, interpreter.BurstState.WindowElapsedMs);

        // t=31000 (p1 elapsed=30000): p1 本阶段无后续允许窗，跨阶段前瞻估算 (60000-30000) + 5000 = 35000。
        TickWithHost(interpreter, 31_000, host);
        Assert.False(interpreter.ScopeHoldsBurst);
        Assert.Equal(TimelineBurstPolicy.Forbidden, interpreter.BurstState.Policy);
        Assert.Equal(35_000L, interpreter.BurstState.NextWindowInMs);

        // t=41000 (提前压阶段：Boss 血量降至 75%，立刻切入 p2 elapsed=0):
        // p2 处于 [0, 5000) 禁止窗，NextWindowInMs 立即变为 5000（而非名义全局时刻 65000）。
        _harness.Entities.Clear();
        _harness.Entities.Add(new EntitySnapshot(bossId, 100, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, false, null, null, true, true, false, true, 75_000, 100_000, 0, 0, null) { IsBoss = true });
        TickWithHost(interpreter, 41_000, host);
        Assert.Equal("p2", interpreter.PhaseState.PhaseId);
        Assert.Equal(0L, interpreter.PhaseState.PhaseElapsedMs);
        Assert.True(interpreter.ScopeHoldsBurst);
        Assert.Equal(TimelineBurstPolicy.Forbidden, interpreter.BurstState.Policy);
        Assert.Equal(5_000L, interpreter.BurstState.NextWindowInMs);

        // t=46000 (p2 elapsed=5000): 进入后声明的 Allow [5000, 25000)，覆盖原有 Hold。
        TickWithHost(interpreter, 46_000, host);
        Assert.False(interpreter.ScopeHoldsBurst);
        Assert.Equal(TimelineBurstPolicy.Allowed, interpreter.BurstState.Policy);
        Assert.Equal(20_000L, interpreter.BurstState.WindowRemainingMs);
        Assert.Equal(0L, interpreter.BurstState.WindowElapsedMs);
    }

    private static CompiledTimelineScript CompileScript(string source, out TimelineCompiledJobPlan plan, TimelineSchedule? schedule = null)
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "Script.cs");
        File.WriteAllText(path, source);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("Script.cs", path, source)],
            Path.Combine(temp.Path, ".cache"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        var extraction = TimelineScriptPlanExtractor.Extract(compile.Compiled!, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        plan = extraction.Plan!;
        return compile.Compiled!;
    }

    private static TimelineScriptHost CreateHost(
        CompiledTimelineScript compiled,
        TimelineCompiledJobPlan plan,
        TimelineSchedule? schedule = null,
        params string[] commandNames)
        => new(
            compiled,
            plan,
            schedule,
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(commandNames, StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal));

    private static TimelineInterpreter Publish(CompiledTimelineScript compiled, TimelineCompiledJobPlan plan, TimelineSchedule? schedule = null)
    {
        var owner = PackageSessionKey.Create("test");
        var interpreter = new TimelineInterpreter();
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(new TimelinePublication(owner, schedule, ["Script.cs"], plan, compiled), owner));
        return interpreter;
    }

    private IReadOnlyList<TimelineTriggerAction> TickAt(TimelineInterpreter interpreter, long nowMs, bool inCombat = true, ITimelineFactSource? facts = null)
    {
        _harness.NowMs = nowMs;
        _harness.Encounter = new EncounterSnapshot(inCombat, Math.Max(0, nowMs - 1000), null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        IReadOnlyList<TimelineTriggerAction> dispatched = [];
        Assert.True(_harness.Publish(frame =>
        {
            interpreter.Tick(in frame, facts);
            dispatched = interpreter.DrainDispatched().ToArray();
        }));
        return dispatched;
    }

    private string[] TickWithHost(
        TimelineInterpreter interpreter,
        long nowMs,
        TimelineScriptHost host,
        ITimelineFactSource? facts = null,
        bool inCombat = true)
    {
        _harness.NowMs = nowMs;
        _harness.Encounter = new EncounterSnapshot(inCombat, Math.Max(0, nowMs - 1000), null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        var list = new List<string>();
        Assert.True(_harness.Publish(frame =>
        {
            interpreter.Tick(in frame, facts, host);
            foreach (var a in interpreter.DrainDispatched())
            {
                if (a is NamedCommandInvocationAction cmd)
                    list.Add(cmd.Name);
            }
            for (var i = 0; i < host.PendingCommands.Count; i++)
                list.Add(host.PendingCommands[i]);
            host.ClearBufferedOutputs();
        }));
        return list.ToArray();
    }

    private string[] TickCountdown(TimelineInterpreter interpreter, long nowMs, long remainingMs, TimelineScriptHost? host = null)
    {
        _harness.NowMs = nowMs;
        _harness.Encounter = new EncounterSnapshot(false, null, remainingMs, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        var list = new List<string>();
        Assert.True(_harness.Publish(frame =>
        {
            interpreter.Tick(in frame, null, host);
            foreach (var a in interpreter.DrainDispatched())
            {
                if (a is NamedCommandInvocationAction cmd)
                    list.Add(cmd.Name);
            }
            if (host is not null)
            {
                for (var i = 0; i < host.PendingCommands.Count; i++)
                    list.Add(host.PendingCommands[i]);
                host.ClearBufferedOutputs();
            }
        }));
        return list.ToArray();
    }

    private static string[] Names(IReadOnlyList<TimelineTriggerAction> actions)
        => actions.OfType<NamedCommandInvocationAction>().Select(static a => a.Name).ToArray();
}
