using System.Linq;
using AEAssist4.Analyzers;
using AEAssist4.Framework.Async;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Analyzers;

/// <summary>
/// 验证 AEAS0010（生产禁用并发/阻塞）与 AEAS0011（生产禁用互斥与线程局部状态）的精确符号匹配与防漏检边界。
/// </summary>
public sealed class ConcurrencyAndSharedStateAnalyzerTests
{
    private static readonly MetadataReference CoreAssemblyRef =
        MetadataReference.CreateFromFile(typeof(ContextFreeTask).Assembly.Location);

    [Fact]
    public async Task Aeas0010_ReportsAllAwaiterGetResultVariants()
    {
        const string source = """
            using System.Threading.Tasks;

            public sealed class Sample
            {
                public int Run()
                {
                    Task.CompletedTask.GetAwaiter().GetResult();
                    _ = Task.FromResult(1).GetAwaiter().GetResult();
                    Task.CompletedTask.ConfigureAwait(false).GetAwaiter().GetResult();
                    _ = Task.FromResult(2).ConfigureAwait(false).GetAwaiter().GetResult();
                    ValueTask.CompletedTask.GetAwaiter().GetResult();
                    _ = new ValueTask<int>(3).GetAwaiter().GetResult();
                    ValueTask.CompletedTask.ConfigureAwait(false).GetAwaiter().GetResult();
                    return new ValueTask<int>(4).ConfigureAwait(false).GetAwaiter().GetResult();
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoConcurrencyInProductionAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        Assert.Equal(8, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoConcurrencyInProductionAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0010_ReportsExplicitAndImplicitObjectCreationIncludingThreadLocalAndTimedCts()
    {
        const string source = """
            using System;
            using System.Threading;

            public sealed class Sample
            {
                private readonly ThreadLocal<int> _tl1 = new ThreadLocal<int>();
                private readonly ThreadLocal<string> _tl2 = new();
                private readonly CancellationTokenSource _plainCts = new();
                private readonly CancellationTokenSource _timedCtsInt = new(100);
                private readonly CancellationTokenSource _timedCtsSpan = new CancellationTokenSource(TimeSpan.FromSeconds(1));

                public void Use(CancellationToken ct)
                {
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    linked.CancelAfter(50);
                    _ = (_tl1, _tl2, _plainCts, _timedCtsInt, _timedCtsSpan);
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoConcurrencyInProductionAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        // _tl1 + _tl2 + _timedCtsInt + _timedCtsSpan + linked.CancelAfter(50) = 5 diagnostics;
        // parameterless new CancellationTokenSource() and CreateLinkedTokenSource(ct) are allowed.
        Assert.Equal(5, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoConcurrencyInProductionAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0010_AllowsContextFreeTaskOnly_ReportsBareTaskValueTaskAndAsyncLambdas()
    {
        const string source = """
            using System;
            using System.Threading.Tasks;
            using AEAssist4.Framework.Async;

            public sealed class Sample
            {
                public async ContextFreeTask Allowed1() => await ValueTask.CompletedTask;
                public async ContextFreeTask<int> Allowed2() => await new ValueTask<int>(1);

                public void AllowedLambdas()
                {
                    Func<ContextFreeTask<int>> f3 = async () => await new ValueTask<int>(2);
                    _ = f3;
                }

                public async Task BadMethod() => await ValueTask.CompletedTask;
                public async void BadVoidMethod() => await ValueTask.CompletedTask;
                public async ValueTask BadValueTaskMethod() => await ValueTask.CompletedTask;
                public async ValueTask<string> BadValueTaskOfTMethod() => await new ValueTask<string>("no");

                public void BadCallables()
                {
                    async Task BadLocal() => await ValueTask.CompletedTask;
                    Func<Task> badParenLambda = async () => await ValueTask.CompletedTask;
                    Func<int, Task<int>> badSimpleLambda = async x => { await ValueTask.CompletedTask; return x; };
                    Action badAnonMethod = async delegate { await ValueTask.CompletedTask; };
                    Func<ValueTask> badValueTaskLambda = async () => await ValueTask.CompletedTask;
                    Func<ValueTask<int>> badValueTaskOfTLambda = async () => await new ValueTask<int>(1);
                    Func<Task> badLocalRef = BadLocal;
                    _ = (badLocalRef, badParenLambda, badSimpleLambda, badAnonMethod, badValueTaskLambda, badValueTaskOfTLambda);
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoConcurrencyInProductionAnalyzer(),
            source,
            TestContext.Current.CancellationToken,
            CoreAssemblyRef);

        Assert.Equal(10, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoConcurrencyInProductionAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0010_ReportsTaskCompletionSourceTimersTimerAndContinueWith()
    {
        const string source = """
            using System.Threading.Tasks;

            public sealed class Sample
            {
                private readonly TaskCompletionSource _tcs = new();
                private readonly TaskCompletionSource<int> _tcsT = new TaskCompletionSource<int>();
                private readonly System.Timers.Timer _timer = new System.Timers.Timer(100);

                public Task Run()
                {
                    _ = _tcs;
                    _ = _tcsT;
                    _ = _timer;
                    _ = Task.CompletedTask.ContinueWith(_ => { });
                    return Task.FromResult(1).ContinueWith(t => t.Result);
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoConcurrencyInProductionAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        // 3 object creations (TaskCompletionSource, TaskCompletionSource<int>, System.Timers.Timer)
        // + 2 ContinueWith calls + 1 t.Result member access = 6 diagnostics.
        Assert.Equal(6, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoConcurrencyInProductionAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0011_ReportsAsyncLocalThreadLocalSystemLockAndConcurrentCollections()
    {
        const string source = """
            using System;
            using System.Collections.Concurrent;
            using System.Threading;

            public sealed class Sample
            {
                [ThreadStatic]
                private static int _ts;

                private readonly AsyncLocal<int> _asyncLocal = new();
                private readonly Lock _gate = new();
                public ThreadLocal<string> Slot { get; } = new();

                public void Run(object obj)
                {
                    lock (obj)
                    {
                        _ts++;
                    }

                    using var scope = _gate.EnterScope();
                    _asyncLocal.Value = 1;
                    _ = Slot.Value;
                    var dict = new ConcurrentDictionary<int, int>();
                    dict.TryAdd(1, 2);
                    UseLock(new Lock());
                }

                private static void UseLock(Lock l) => _ = l;
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoSharedMutableStateAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        // ThreadStatic + _asyncLocal 字段 + _gate 字段 + Slot 属性 + lock 语句 + _gate.EnterScope + _asyncLocal.Value
        // + Slot.Value + dict 局部变量 + dict.TryAdd + new Lock() 独立对象创建 + UseLock(Lock l) 参数声明
        Assert.Equal(12, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoSharedMutableStateAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0011_AllowsVolatileAndInterlockedImmutableSnapshotPublishing()
    {
        const string source = """
            using System.Threading;

            public sealed class Sample
            {
                private string _snapshot = "a";

                public string Swap(string next)
                {
                    var current = Volatile.Read(ref _snapshot);
                    Volatile.Write(ref _snapshot, next);
                    return Interlocked.Exchange(ref _snapshot, current);
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoSharedMutableStateAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Aeas0011_TracksPrivateStaticUsesAcrossPartialTypesAndNestedClasses()
    {
        const string declarations = """
            using System.Collections.Generic;

            partial class Store
            {
                private static int _snapshot, _direct;
                private static readonly Dictionary<int, int> Lookup = new();
                private static Dictionary<int, int> Modified { get; } = new() { [1] = 2 };
                private static readonly HashSet<int> GeneratedWrite = new() { 1 };
                [System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "Explicit")]
                private static int _suppressed;
            }
            """;
        const string uses = """
            using S = Store;
            using Atomic = System.Threading.Interlocked;

            partial class Store
            {
                static Store() => Lookup[1] = 2;
                public static int Read(int _snapshot) => Lookup[1] + _snapshot++;
                public static void SetLocal(int[] Lookup) => Lookup[0]++;
                public static int Swap() => Atomic.Exchange(ref _direct, 3);

                class Nested
                {
                    public void Update()
                    {
                        Atomic.Exchange(ref S._snapshot, 3);
                        S._direct++;
                        S._suppressed++;
                        S.Modified[1]++;
                    }
                }
            }
            """;
        const string generated = """
            partial class Store
            {
                private static int _generatedOnly;
                static void UpdateGenerated() => GeneratedWrite.Clear();
            }
            """;
        var compilation = AnalyzerTestHarness.CreateCompilation(declarations);
        var options = (CSharpParseOptions)compilation.SyntaxTrees.Single().Options;
        var ct = TestContext.Current.CancellationToken;
        compilation = compilation.AddSyntaxTrees(
            CSharpSyntaxTree.ParseText(uses, options, "Uses.cs", cancellationToken: ct),
            CSharpSyntaxTree.ParseText(generated, options, "Generated.g.cs", cancellationToken: ct));

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoSharedMutableStateAnalyzer(), compilation, ct);

        Assert.All(diagnostics, d => Assert.Equal(NoSharedMutableStateAnalyzer.DiagnosticId, d.Id));
        Assert.Equal(["_direct", "Modified", "GeneratedWrite"], diagnostics
            .OrderBy(d => d.Location.SourceSpan.Start)
            .Select(d => d.Location.SourceTree!.GetText(ct).ToString(d.Location.SourceSpan)));
    }

    [Fact]
    public async Task Aeas0011_ReportsStaticAutoPropertyWithMutableCollectionStaticCtorLambdaAndMutableInterfaces()
    {
        const string source = """
            using System.Collections.Generic;

            public sealed class Sample
            {
                private static Dictionary<int, int> AutoProp { get; } = new();
                private static readonly IDictionary<int, int> InterfaceField = new Dictionary<int, int>();
                private static int _counter;

                static Sample()
                {
                    System.Action a = () => _counter++;
                    a();
                }

                public void Use()
                {
                    AutoProp[1] = 2;
                    InterfaceField[1] = 2;
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoSharedMutableStateAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        // AutoProp (static mutable property) + InterfaceField (IDictionary) + _counter (mutated in static ctor lambda)
        Assert.Equal(3, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoSharedMutableStateAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0011_ReportsStaticEvents_AllowsInstanceEventsAndVolatileFields()
    {
        const string source = """
            using System;
            using System.Diagnostics.CodeAnalysis;

            public sealed class Sample
            {
                private static volatile int _generation;
                public event Action? InstanceEvent;
                public static event Action? StaticFieldEvent;
                public static event Action? StaticAccessorEvent
                {
                    add { }
                    remove { }
                }

                [SuppressMessage("AEAssist4", "AEAS0011", Justification = "Explicitly suppressed static event for test.")]
                public static event Action? SuppressedStaticEvent;

                public void Touch()
                {
                    _generation = 1;
                    InstanceEvent?.Invoke();
                    StaticFieldEvent?.Invoke();
                    StaticAccessorEvent += () => { };
                    SuppressedStaticEvent?.Invoke();
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoSharedMutableStateAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoSharedMutableStateAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0011_HasNoHardcodedTypeExemptions_RequiresExplicitSuppressMessage()
    {
        const string source = """
            using System.Collections.Generic;
            using System.Diagnostics.CodeAnalysis;

            namespace AEAssist4
            {
                public static class App
                {
                    private static object? _services;
                    public static void Init(object? s) => _services = s;
                }
            }

            namespace AEAssist4.CombatRoutine
            {
                public static class HotkeyFormatter
                {
                    private static readonly Dictionary<int, string> Cache = new();
                    public static void Put(int k, string v) => Cache[k] = v;
                }
            }

            namespace AEAssist4.CombatRoutine.Ui
            {
                [SuppressMessage("AEAssist4", "AEAS0011", Justification = "Explicit suppression replaces hardcoded exemption.")]
                public static class HotkeyIconResolver
                {
                    private static string? _dir;
                    public static void SetDir(string? d) => _dir = d;
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoSharedMutableStateAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        // AEAssist4.App._services and HotkeyFormatter.Cache are flagged; HotkeyIconResolver has explicit [SuppressMessage].
        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoSharedMutableStateAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0011_IgnoresNameOfReferencesToConcurrentTypesAndPrivateStaticFields()
    {
        const string source = """
            using System.Collections.Concurrent;
            using System.Collections.Generic;
            using System.Threading;

            public sealed class Sample
            {
                private static int _atomicCounter;
                private static readonly Dictionary<int, int> Lookup = new() { [1] = 2 };

                public static string[] Describe()
                {
                    _ = Interlocked.Increment(ref _atomicCounter);
                    _ = Lookup.TryGetValue(1, out _);
                    return
                    [
                        nameof(ConcurrentQueue<int>.Count),
                        nameof(AsyncLocal<int>.Value),
                        nameof(_atomicCounter),
                        nameof(Lookup),
                    ];
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoSharedMutableStateAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics);
    }
}
