using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// Update 管线：App 按接口收集每帧服务，注册处必须跟上。
public sealed class UpdatePipelineTests
{
    // 每帧链的失败隔离：一个服务抛异常不许带走本帧其余服务。
    //
    // 抽出来的 `App.RunUpdates` 就是为了这条能被断言——`App` 是静态门面，为测试把它 Initialize 起来
    // 会订阅 `IFramework.Update`、装 `CoreLogger`，而 xUnit 并行跑测试类，那种测试会互相污染。
    [Fact]
    public void AFailingFrameworkUpdateDoesNotSkipTheRest()
    {
        var calls = new List<string>();
        var updates = new IFrameworkUpdate[]
        {
            new RecordingUpdate("first", priority: 1, calls),
            new RecordingUpdate("boom", priority: 3, calls, throws: true),
            new RecordingUpdate("last", priority: 5, calls)
        };
        var failures = new List<(IFrameworkUpdate Update, Exception Error)>();

        App.RunUpdates(updates, (update, error) => failures.Add((update, error)));

        // 抛异常的那个之后的那一个照跑，顺序也不变。
        Assert.Equal(["first", "boom", "last"], calls);
        // 失败带得出是哪个服务、失败内容是什么——否则隔离就成了静默吞掉。
        var failure = Assert.Single(failures);
        Assert.Same(updates[1], failure.Update);
        Assert.IsType<InvalidOperationException>(failure.Error);
    }

    // 环境声明排除：只剔除被声明的那个，其余照旧，顺序不受影响。
    [Fact]
    public void SuppressedUpdatesAreExcludedAndNothingElseIs()
    {
        var kept = new KeptUpdate([]);
        var dropped = new DroppedUpdate([]);
        var later = new LaterUpdate([]);
        IFrameworkUpdate[] updates = [kept, dropped, later];

        var collected = App.CollectUpdates(updates, [new Suppression(typeof(DroppedUpdate), "unit test")]);

        Assert.Equal<IFrameworkUpdate[]>([dropped, kept, later], App.CollectUpdates(updates, []));
        Assert.Equal<IFrameworkUpdate[]>([kept, later], collected);
    }

    // 唯一派发入口开启每次 Update 独立作用域：重入派发直接返回、不开启新配额，也不执行内层服务。
    [Fact]
    public void RunUpdatesOpensUpdateScope_ReentrantDispatchReturnsWithoutNewQuota()
    {
        var calls = new List<string>();
        var innerCalls = 0;
        var outerSequence = 0L;
        var reentrantSequence = 0L;
        var secondSequence = 0L;
        var reentrantEntered = true;
        IFrameworkUpdate[] inner = [new CallbackUpdate(() => innerCalls++)];

        var first = new CallbackUpdate(() =>
        {
            calls.Add("first");
            outerSequence = FrameworkUpdateScope.Current?.Sequence ?? 0;
            Assert.True(FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.Combat));
            reentrantEntered = FrameworkUpdateScope.TryEnterPipeline(out _);
            App.RunUpdates(inner, static (_, _) => { });
            reentrantSequence = FrameworkUpdateScope.Current?.Sequence ?? 0;
            Assert.False(FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.Combat));
        });
        var second = new CallbackUpdate(() =>
        {
            calls.Add("second");
            secondSequence = FrameworkUpdateScope.Current?.Sequence ?? 0;
        });

        App.RunUpdates([first, second], static (_, _) => { });

        Assert.False(reentrantEntered);
        Assert.Equal(0, innerCalls);
        Assert.Equal(["first", "second"], calls);
        Assert.True(outerSequence > 0);
        Assert.Equal(outerSequence, reentrantSequence);
        Assert.Equal(outerSequence, secondSequence);
        Assert.False(FrameworkUpdateScope.IsActive);

        // 下一次独立派发：新序号、新配额。
        var nextSequence = 0L;
        var nextQuota = false;
        App.RunUpdates(
            [new CallbackUpdate(() =>
            {
                nextSequence = FrameworkUpdateScope.Current?.Sequence ?? 0;
                nextQuota = FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.Combat);
            })],
            static (_, _) => { });
        Assert.True(nextSequence > outerSequence);
        Assert.True(nextQuota);
        Assert.False(FrameworkUpdateScope.IsActive);
    }

    // 无关每帧服务（如 UI/浮层）抛异常时不抹掉本帧已发布的有效战斗运动/副本流程槽；
    // 各发布者已在自身 try/catch 内作废各自槽位，作用域 finally 仍确保下一次 Update 从干净槽开始。
    [Fact]
    public void RunUpdatesUnrelatedFailurePreservesPublications_NextUpdateStartsClean()
    {
        FrameworkUpdateScope? currentScope = null;
        var failingSequence = 0L;
        var afterFailureSawCombat = false;
        var afterFailureSawDuty = false;
        var failures = new List<(IFrameworkUpdate Update, Exception Error)>();
        var publisher = new CallbackUpdate(() =>
        {
            currentScope = FrameworkUpdateScope.Current;
            failingSequence = currentScope!.Sequence;
            var micro = AEAssist4.Movement.MicroMovementRequest.None;
            var range = AEAssist4.Movement.CombatPositioningRangeFeedback.None;
            var macro = AEAssist4.Movement.MacroMovementRequest.None;
            var dutyContext = AEAssist4.Movement.CombatPositioningDutyContext.None;
            currentScope.PublishCombatMovement(in micro, in range, 100);
            currentScope.PublishDutyMovement(in macro, in dutyContext);
            Assert.True(currentScope.TryGetCombatMovement(out _));
            Assert.True(currentScope.TryGetDutyMovement(out _));
        });
        var failingUi = new CallbackUpdate(() => throw new InvalidOperationException("ui boom"));
        var after = new CallbackUpdate(() =>
        {
            Assert.Same(currentScope, FrameworkUpdateScope.Current);
            afterFailureSawCombat = currentScope!.TryGetCombatMovement(out _);
            afterFailureSawDuty = currentScope.TryGetDutyMovement(out _);
        });

        App.RunUpdates([publisher, failingUi, after], (update, error) => failures.Add((update, error)));

        Assert.Single(failures);
        Assert.Same(failingUi, failures[0].Update);
        Assert.IsType<InvalidOperationException>(failures[0].Error);
        Assert.True(afterFailureSawCombat, "Unrelated failing service must not wipe combat movement publication.");
        Assert.True(afterFailureSawDuty, "Unrelated failing service must not wipe duty movement publication.");
        Assert.False(FrameworkUpdateScope.IsActive);

        // 下一次 Update：新序号、新配额，旧发布槽不再残留。
        var recoveredSequence = 0L;
        var recoveredQuota = false;
        var staleCombatVisible = true;
        var staleDutyVisible = true;
        App.RunUpdates(
            [new CallbackUpdate(() =>
            {
                var scope = FrameworkUpdateScope.Current!;
                recoveredSequence = scope.Sequence;
                recoveredQuota = FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.Combat);
                staleCombatVisible = scope.TryGetCombatMovement(out _);
                staleDutyVisible = scope.TryGetDutyMovement(out _);
            })],
            static (_, _) => { });
        Assert.True(recoveredSequence > failingSequence);
        Assert.True(recoveredQuota);
        Assert.False(staleCombatVisible);
        Assert.False(staleDutyVisible);
        Assert.False(FrameworkUpdateScope.IsActive);
    }

    private sealed record Suppression(Type ServiceType, string Why) : IFrameworkUpdateSuppression;

    // 记下"这一帧我被调到了"，可选地在记完之后抛。
    private class RecordingUpdate(string name, int priority, List<string> calls, bool throws = false)
        : IFrameworkUpdate
    {
        public int Priority => priority;

        public void OnFrameworkUpdate()
        {
            calls.Add(name);
            if (throws) throw new InvalidOperationException($"{name} failed");
        }
    }

    // 排除按类型匹配，所以这三个必须各自是不同的类型——共用一个类会把三个一起排除掉。
    private sealed class KeptUpdate(List<string> calls) : RecordingUpdate("kept", 5, calls);
    private sealed class DroppedUpdate(List<string> calls) : RecordingUpdate("dropped", 3, calls);
    private sealed class LaterUpdate(List<string> calls) : RecordingUpdate("later", 7, calls);

    private sealed class CallbackUpdate(Action body) : IFrameworkUpdate
    {
        public int Priority => 0;

        public void OnFrameworkUpdate() => body();
    }
}
