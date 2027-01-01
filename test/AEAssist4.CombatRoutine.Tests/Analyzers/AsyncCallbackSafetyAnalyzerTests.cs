using System.Linq;
using AEAssist4.Analyzers;
using AEAssist4.Framework.Async;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Analyzers;

/// <summary>
/// 验证 <see cref="AsyncCallbackSafetyAnalyzer"/>（AEAS0013）的五条子规则、白名单豁免与独立抑制语义。
/// </summary>
public sealed class AsyncCallbackSafetyAnalyzerTests
{
    private static readonly MetadataReference CoreAssemblyRef =
        MetadataReference.CreateFromFile(typeof(ContextFreeTask).Assembly.Location);

    private const string ApiStubs = """
        using System;
        using System.Threading.Tasks;

        namespace Dalamud.Plugin
        {
            public interface IDalamudPluginInterface
            {
                void SavePluginConfig(object config);
            }
        }

        namespace Dalamud.Plugin.Services
        {
            public interface IPluginLog
            {
                void Error(string message);
                void Warning(string message);
            }

            public interface IFramework
            {
                bool IsInFrameworkUpdateThread { get; }
                void RunOnFrameworkThread(Action action);
                void RunOnTick(Action action, TimeSpan delay);
            }

            public interface IObjectTable
            {
                object? LocalPlayer { get; }
            }
        }

        namespace ImGuiNET
        {
            public static class ImGui
            {
                public static void Text(string text) { }
            }
        }

        namespace Dalamud.Bindings.ImGui
        {
            public static class ImGui
            {
                public static void Text(string text) { }
            }
        }

        namespace AEAssist4.ImGuiEx
        {
            public static class UiHelper
            {
                public static void Draw() { }
            }
        }

        namespace AEAssist4.Framework.MemApi
        {
            public interface IMemApiSample
            {
                void Do();
                int GetInt();
            }

            public static class MemApiSampleHelper
            {
                public static void Run() { }
            }
        }

        namespace FFXIVClientStructs.FFXIV.Client.Game
        {
            public static class GameMain
            {
                public static void Poke() { }
            }
        }

        namespace AEAssist4.Config
        {
            public sealed class Configuration
            {
                public void Save(Dalamud.Plugin.IDalamudPluginInterface pi) { }
            }
        }

        namespace AEAssist4.Sample
        {
            public sealed class LocalSettings
            {
                public void Save(string dir) { }
            }
        }

        namespace AEAssist4.Framework.Services
        {
            public sealed class FrameworkDispatcher
            {
                public void Post(Action action) { }
                public Task SwitchToFrameworkThread() => Task.CompletedTask;
            }
        }

        public sealed class SyncProgress<T>
        {
            public SyncProgress(Action<T> handler) { }
        }
        """;

    private static CSharpCompilation CreateCompilationWithStubs(string source, params MetadataReference[] extraRefs)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        var baseComp = AnalyzerTestHarness.CreateCompilation(ApiStubs, extraRefs);
        return baseComp.AddSyntaxTrees(CSharpSyntaxTree.ParseText(source, parseOptions));
    }

    [Fact]
    public async Task Aeas0013_IsNotSilencedByAeas0010Suppression()
    {
        const string source = """
            using System;
            using System.Diagnostics.CodeAnalysis;
            using System.Threading.Tasks;
            using AEAssist4.Config;
            using Dalamud.Plugin;

            [SuppressMessage("AEAssist4", "AEAS0010", Justification = "Testing independent AEAS0013.")]
            public sealed class SuppressedType
            {
                public void TriggerAll(Task task, Configuration cfg, IDalamudPluginInterface pi)
                {
                    Action asyncVoid = async () => { await Task.CompletedTask; };
                    task.ContinueWith(_ => { });
                    _ = new Progress<int>(_ => { });
                    _ = Task.Run(() => { try { cfg.Save(pi); } catch (Exception) { } });
                    _ = Task.Run(() => { DoWork(); });
                    _ = asyncVoid;
                }

                private static void DoWork() { }
            }
            """;

        var comp = CreateCompilationWithStubs(source);
        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new AsyncCallbackSafetyAnalyzer(),
            comp,
            TestContext.Current.CancellationToken);

        // Rule 1 (1) + Rule 2a+2b (2) + Rule 3 (1) + Rule 4 cfg.Save (1) + Rule 5 unguarded Run (1) = 6
        Assert.Equal(6, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(AsyncCallbackSafetyAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0013_Rule1_ReportsImplicitAsyncVoidAndAllowsTaskReturning()
    {
        const string source = """
            using System;
            using System.Threading.Tasks;
            using AEAssist4.Framework.Async;
            using Dalamud.Plugin.Services;

            public sealed class Rule1Sample
            {
                public void Run(IFramework fw)
                {
                    Action bad1 = async () => { await Task.Yield(); };
                    Action<int> bad2 = async x => { await Task.Yield(); _ = x; };
                    Action bad3 = async delegate { await Task.Yield(); };
                    Action bad4 = async () => { try { await Task.Yield(); } catch (Exception) { } };
                    fw.RunOnFrameworkThread(async () => { try { await Task.Yield(); } catch (Exception) { } });

                    Func<Task> ok1 = async () => await Task.Yield();
                    Func<ValueTask> ok2 = async () => await Task.Yield();
                    Func<ContextFreeTask> ok3 = async () => await Task.Yield();
                    _ = (bad1, bad2, bad3, bad4, ok1, ok2, ok3);
                }
            }
            """;

        var comp = CreateCompilationWithStubs(source, CoreAssemblyRef);
        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new AsyncCallbackSafetyAnalyzer(),
            comp,
            TestContext.Current.CancellationToken);

        // bad1, bad2, bad3, bad4, RunOnFrameworkThread(async () => ...) = 5 Rule-1 diagnostics
        // (Rule 5 passes for RunOnFrameworkThread because its lambda has try/catch)
        Assert.Equal(5, diagnostics.Length);
        Assert.All(diagnostics, d =>
        {
            Assert.Equal(AsyncCallbackSafetyAnalyzer.DiagnosticId, d.Id);
            Assert.Contains("async void", d.GetMessage());
        });
    }

    [Fact]
    public async Task Aeas0013_Rule2_ValidatesContinueWithSchedulerAndExceptionObservation()
    {
        const string source = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            public sealed class Rule2Sample
            {
                public async Task<Task> Run(Task t, Task<int> tInt)
                {
                    // Bad: omitted scheduler + unobserved = 2a + 2b
                    t.ContinueWith(_ => { });
                    // Bad: ambient TaskScheduler.Current + unobserved = 2a + 2b
                    t.ContinueWith(_ => { }, TaskScheduler.Current);
                    // Bad: FromCurrentSynchronizationContext + unobserved = 2a + 2b
                    t.ContinueWith(_ => { }, TaskScheduler.FromCurrentSynchronizationContext());
                    // Bad: OnlyOnRanToCompletion still unobserved = 2b only
                    _ = t.ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
                    // Bad: helper call without observing exception = 2b only
                    _ = t.ContinueWith(static c => Untrack(c), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
                    // Bad: .Status / .IsFaulted alone do NOT mark Task exception as observed in CLR = 2b only
                    _ = t.ContinueWith(c => { _ = c.Status; }, TaskScheduler.Default);
                    _ = t.ContinueWith(static (completed, _) => { if (completed.IsFaulted) { } }, this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                    // Bad: bare .GetAwaiter() without .GetResult() = 2b only
                    _ = t.ContinueWith(c => { _ = c.GetAwaiter(); }, TaskScheduler.Default);
                    // Bad: delegate constructor wrapper bypassing scheduler and observation = 2a + 2b
                    t.ContinueWith(new Action<Task>(_ => { }));

                    // Good: explicit TaskScheduler.Default + observed via .Exception / .GetAwaiter().GetResult() / .Wait() / .Result
                    _ = t.ContinueWith(c => { if (c.IsFaulted) _ = c.Exception; }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
                    _ = tInt.ContinueWith(c => { _ = c.GetAwaiter().GetResult(); }, TaskScheduler.Default);
                    _ = t.ContinueWith(c => { c.Wait(); }, TaskScheduler.Default);
                    _ = tInt.ContinueWith(c => { _ = c.Result; }, TaskScheduler.Default);

                    // Good: result not discarded (assigned / awaited / returned)
                    var tracked = t.ContinueWith(_ => { }, TaskScheduler.Default);
                    await t.ContinueWith(_ => { }, TaskScheduler.Default);
                    _ = tracked;
                    return t.ContinueWith(_ => { }, TaskScheduler.Default);
                }

                private static void Untrack(Task completed) { }
            }
            """;

        var comp = CreateCompilationWithStubs(source);
        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new AsyncCallbackSafetyAnalyzer(),
            comp,
            TestContext.Current.CancellationToken);

        // (2 + 2 + 2 + 1 + 1 + 1 + 1 + 1 + 2) = 13 diagnostics
        Assert.Equal(13, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(AsyncCallbackSafetyAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0013_Rule3_ReportsSystemProgressOnly()
    {
        const string source = """
            using System;

            public sealed class Rule3Sample
            {
                public void Run()
                {
                    var p1 = new Progress<int>(_ => { });
                    Progress<string> p2 = new(_ => { });
                    var ok = new SyncProgress<int>(_ => { });
                    _ = (p1, p2, ok);
                }
            }
            """;

        var comp = CreateCompilationWithStubs(source);
        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new AsyncCallbackSafetyAnalyzer(),
            comp,
            TestContext.Current.CancellationToken);

        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, d =>
        {
            Assert.Equal(AsyncCallbackSafetyAnalyzer.DiagnosticId, d.Id);
            Assert.Contains("Progress<T>", d.GetMessage());
        });
    }

    [Fact]
    public async Task Aeas0013_Rule4_ReportsCrossThreadForbiddenApisAndRespectsExemptions()
    {
        const string source = """
            using System;
            using System.IO;
            using System.Threading;
            using System.Threading.Tasks;
            using AEAssist4.Config;
            using AEAssist4.Framework.MemApi;
            using AEAssist4.Framework.Services;
            using AEAssist4.ImGuiEx;
            using AEAssist4.Sample;
            using Dalamud.Plugin;
            using Dalamud.Plugin.Services;
            using FFXIVClientStructs.FFXIV.Client.Game;

            public sealed class Rule4Sample
            {
                public void BackgroundBad(
                    Configuration cfg,
                    IDalamudPluginInterface pi,
                    IMemApiSample memApi,
                    IObjectTable objects,
                    System.Timers.Timer timer,
                    FileSystemWatcher watcher)
                {
                    _ = Task.Run(() =>
                    {
                        try
                        {
                            cfg.Save(pi);
                            pi.SavePluginConfig(cfg);
                            ImGuiNET.ImGui.Text("x");
                            Dalamud.Bindings.ImGui.ImGui.Text("y");
                            UiHelper.Draw();
                            memApi.Do();
                            MemApiSampleHelper.Run();
                            GameMain.Poke();
                            _ = objects.LocalPlayer;
                        }
                        catch (Exception) { }
                    });

                    var thread = new Thread(WorkerWithSave);
                    _ = thread;
                    timer.Elapsed += (_, _) => cfg.Save(pi);
                    watcher.Changed += (_, _) => memApi.Do();
                    _ = Task.Factory.StartNew(() => cfg.Save(pi));
                    ThreadPool.QueueUserWorkItem(_ => cfg.Save(pi));

                    void WorkerWithSave() => cfg.Save(pi);
                }

                public async Task ContinuationBadAndGood(
                    Configuration cfg,
                    IDalamudPluginInterface pi,
                    FrameworkDispatcher dispatcher)
                {
                    await Task.CompletedTask.ConfigureAwait(false);
                    cfg.Save(pi); // bad: still off framework thread
                    if (true)
                    {
                        await dispatcher.SwitchToFrameworkThread();
                        cfg.Save(pi); // good: inside switched branch
                    }
                    cfg.Save(pi); // bad: conditional switch does not guarantee outer block
                }

                public void Exemptions(
                    Configuration cfg,
                    LocalSettings localSettings,
                    IDalamudPluginInterface pi,
                    IFramework fw,
                    IPluginLog log,
                    FrameworkDispatcher dispatcher)
                {
                    _ = Task.Run(() =>
                    {
                        try
                        {
                            log.Error("ok");
                            _ = fw.IsInFrameworkUpdateThread;
                            localSettings.Save("dir");
                            fw.RunOnFrameworkThread(() => { try { cfg.Save(pi); } catch (Exception) { } });
                            dispatcher.Post(() => ImGuiNET.ImGui.Text("ok"));
                        }
                        catch (Exception) { }
                    });

                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await dispatcher.SwitchToFrameworkThread();
                            cfg.Save(pi);
                        }
                        catch (Exception) { }
                    });
                }
            }
            """;

        var comp = CreateCompilationWithStubs(source);
        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new AsyncCallbackSafetyAnalyzer(),
            comp,
            TestContext.Current.CancellationToken);

        // BackgroundBad: 9 in Task.Run + 1 WorkerWithSave + 1 Elapsed + 1 Changed + 1 StartNew + 1 QueueUserWorkItem = 14
        // ContinuationBadAndGood: 2 (before if, after if)
        // Exemptions: 0
        Assert.Equal(16, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(AsyncCallbackSafetyAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task ManagedWorkAndCleanupCallbacksAreScannedOnceFromEntry()
    {
        const string source = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using AEAssist4.Config;
            using AEAssist4.Framework.Async;
            using AEAssist4.Framework.MemApi;
            using AEAssist4.Framework.Services;

            namespace AEAssist4.Framework.Async
            {
                public sealed class ManagedBackgroundWorkHost
                {
                    public Task Run(Action<CancellationToken> work) => Task.CompletedTask;
                    public Task RunAsync(Func<CancellationToken, Task> work) => Task.CompletedTask;
                    public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work) => throw new NotImplementedException();
                    public void Stop(Action release = null, TimeSpan? timeout = null) { }
                    public void StopWithCleanup(Func<Task> release) { }
                    public Task StopAsync(Func<Task> release) => Task.CompletedTask;
                }
            }

            public sealed class Other
            {
                public void Run(Action work) => work();
                public void Stop(Action release) => release();
            }

            public sealed class Sample
            {
                public void Check(ManagedBackgroundWorkHost host, Configuration config, IMemApiSample mem, FrameworkDispatcher ui)
                {
                    _ = host.Run(token => mem.Do());
                    _ = host.RunAsync(async token =>
                    {
                        mem.Do();
                        await Task.Delay(1, token);
                        config.Save(null);
                    });
                    _ = host.RunAsync<int>(token => Task.FromResult(mem.GetInt()));
                    host.Stop(timeout: TimeSpan.Zero, release: () => config.Save(null));
                    host.StopWithCleanup(() => { mem.Do(); return Task.CompletedTask; });
                    _ = host.StopAsync(Release);
                    Task Release() { ImGuiNET.ImGui.Text("unsafe"); return Task.CompletedTask; }
                    host.Stop(mem.Do);

                    host.Stop();
                    new Other().Run(mem.Do);
                    new Other().Stop(() => mem.Do());
                    _ = host.Run(token => ui.Post(() => mem.Do()));
                    _ = host.RunAsync(async token => { await ui.SwitchToFrameworkThread(); mem.Do(); });
                }
            }
            """;
        var comp = CreateCompilationWithStubs(source);
        Assert.DoesNotContain(comp.GetDiagnostics(TestContext.Current.CancellationToken), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new AsyncCallbackSafetyAnalyzer(), comp, TestContext.Current.CancellationToken);
        Assert.Equal(8, diagnostics.Length);
        Assert.Equal(8, diagnostics.Select(d => d.Location.SourceSpan).Distinct().Count());
        Assert.All(diagnostics, d =>
        {
            Assert.Equal(AsyncCallbackSafetyAnalyzer.DiagnosticId, d.Id);
            Assert.Contains("ManagedBackgroundWorkHost.", d.GetMessage());
        });
    }

    [Fact]
    public async Task Aeas0013_Rule5_RequiresBroadTryCatchOnDiscardedCallbacks()
    {
        const string source = """
            using System;
            using System.Threading.Tasks;
            using Dalamud.Plugin.Services;

            public sealed class Rule5Sample
            {
                private bool _disposed;
                private Task? _tracked;

                public Task Run(IFramework fw)
                {
                    // Bad: expression statement / discard without broad try/catch
                    _ = Task.Run(() => { Do(); });
                    Task.Run(() => Do());
                    _ = Task.Run(() => { try { Do(); } finally { } });
                    _ = Task.Run(() => { try { Do(); } catch (Exception) when (!_disposed) { } });
                    _ = Task.Run(() => { try { Do(); } catch (InvalidOperationException) { } });
                    fw.RunOnFrameworkThread(UnsafeClear);
                    fw.RunOnTick(() => { Do(); }, TimeSpan.Zero);

                    // Good: leading early-return guard + unconditional broad catch, or non-discarded
                    _ = Task.Run(() =>
                    {
                        if (_disposed)
                            return;
                        try
                        {
                            Do();
                        }
                        catch (Exception)
                        {
                        }
                    });
                    _ = Task.Run(() => { try { Do(); } catch { } });
                    fw.RunOnFrameworkThread(SafeClear);
                    _tracked = Task.Run(() => Do());
                    Track(Task.Run(() => Do()));
                    return Task.Run(() => Do());
                }

                private static void Do() { }
                private static void UnsafeClear() { Do(); }
                private static void SafeClear()
                {
                    try { Do(); } catch (Exception) { }
                }
                private static void Track(Task task) { _ = task; }
            }
            """;

        var comp = CreateCompilationWithStubs(source);
        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new AsyncCallbackSafetyAnalyzer(),
            comp,
            TestContext.Current.CancellationToken);

        Assert.Equal(7, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(AsyncCallbackSafetyAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0013_IgnoresNameOfAndHandlesMultipleTreesConcurrently()
    {
        const string sourceA = """
            using System;
            using System.Threading.Tasks;

            public sealed class TreeA
            {
                public string[] Names() => new[]
                {
                    nameof(Task.ContinueWith),
                    nameof(Task.Run),
                    nameof(Progress<int>),
                };
            }
            """;

        const string sourceB = """
            using System.Threading.Tasks;

            public sealed class TreeB
            {
                public void Bad(Task t) => t.ContinueWith(_ => { });
            }
            """;

        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        var comp = AnalyzerTestHarness.CreateCompilation(sourceA)
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText(
                sourceB,
                parseOptions,
                cancellationToken: TestContext.Current.CancellationToken));

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new AsyncCallbackSafetyAnalyzer(),
            comp,
            TestContext.Current.CancellationToken);

        // TreeA: 0 (nameof ignored); TreeB: 2 (Rule 2a + 2b)
        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(AsyncCallbackSafetyAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0013_HandlesDelegateConstructorsControlFlowEagerArgsTupleDiscardAndBareRethrow()
    {
        const string source = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using AEAssist4.Config;
            using AEAssist4.Framework.MemApi;
            using AEAssist4.Framework.Services;
            using Dalamud.Plugin;

            public sealed class EdgeCaseSample
            {
                public void DelegateCtorsAndEagerArgs(Configuration cfg, IDalamudPluginInterface pi, IMemApiSample memApi, FrameworkDispatcher dispatcher)
                {
                    _ = Task.Run(new Action(() =>
                    {
                        try { cfg.Save(pi); } catch (Exception) { }
                    }));
                    _ = new Thread(new ThreadStart(() => cfg.Save(pi)));
                    _ = Task.Run(new Action(() => DoWork()));
                    _ = Task.Run(() =>
                    {
                        try
                        {
                            dispatcher.Post(BuildAction(memApi.GetInt()));
                        }
                        catch (Exception) { }
                    });
                    // Good: local helper defined inside Task.Run only for dispatcher.Post
                    _ = Task.Run(() =>
                    {
                        try
                        {
                            void Draw() => ImGuiNET.ImGui.Text("ok");
                            dispatcher.Post(Draw);
                        }
                        catch (Exception) { }
                    });
                }

                public async Task ControlFlow(Configuration cfg, IDalamudPluginInterface pi, FrameworkDispatcher dispatcher, bool cond)
                {
                    // Good: early return inside branch does not poison outer block
                    if (cond)
                    {
                        await Task.CompletedTask.ConfigureAwait(false);
                        return;
                    }
                    ImGuiNET.ImGui.Text("ok-after-return");

                    // Bad: switch continuation
                    switch (cond)
                    {
                        case true:
                            await Task.CompletedTask.ConfigureAwait(false);
                            cfg.Save(pi);
                            break;
                    }

                    // Bad: try -> catch/finally continuation
                    try
                    {
                        await Task.CompletedTask.ConfigureAwait(false);
                    }
                    catch (Exception)
                    {
                        cfg.Save(pi);
                    }
                    finally
                    {
                        cfg.Save(pi);
                    }

                    // Good: SwitchToFrameworkThread inside using
                    await Task.CompletedTask.ConfigureAwait(false);
                    using (new DummyScope())
                    {
                        await dispatcher.SwitchToFrameworkThread();
                        cfg.Save(pi);
                    }
                }

                public async Task ExprBody() => ImGuiNET.ImGui.Text((await Task.FromResult(1).ConfigureAwait(false)).ToString());

                public void TupleDiscardAndBareRethrow()
                {
                    (var a, _) = (1, Task.Run(() => DoWork()));
                    _ = a;
                    _ = Task.Run(() => { try { DoWork(); } catch { throw; } });
                    _ = Task.Run(() => { try { DoWork(); } catch (Exception) { DoWork(); throw; } });
                }

                private static void DoWork() { }
                private static Action BuildAction(int value) { _ = value; return () => { }; }
                private sealed class DummyScope : IDisposable { public void Dispose() { } }
            }
            """;

        var comp = CreateCompilationWithStubs(source);
        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new AsyncCallbackSafetyAnalyzer(),
            comp,
            TestContext.Current.CancellationToken);

        Assert.All(diagnostics, d => Assert.Equal(AsyncCallbackSafetyAnalyzer.DiagnosticId, d.Id));
        var ct = TestContext.Current.CancellationToken;
        var messages = diagnostics.Select(d => d.GetMessage()).ToArray();
        Assert.Contains(messages, m => m.Contains("Configuration.Save"));
        Assert.Contains(messages, m => m.Contains("IMemApiSample.GetInt"));
        Assert.Contains(messages, m => m.Contains("ImGui.Text") && m.Contains("async continuation"));
        Assert.Contains(messages, m => m.Contains("without unconditional bare rethrow"));
        Assert.DoesNotContain(diagnostics, d =>
        {
            var text = d.Location.SourceTree!.GetText(ct);
            var lineText = text.Lines[d.Location.GetLineSpan().StartLinePosition.Line].ToString();
            return lineText.Contains("ok-after-return", StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Aeas0013_ResolvesCrossFileMethodGroup()
    {
        const string caller = """
            using System.Threading.Tasks;

            public sealed partial class CrossFileSample
            {
                public void Run()
                {
                    _ = Task.Run(SafeHelper);
                    _ = Task.Run(UnsafeHelper);
                }
            }
            """;
        const string helpers = """
            using System;

            public sealed partial class CrossFileSample
            {
                private static void SafeHelper()
                {
                    try { Do(); } catch (Exception) { }
                }

                private static void UnsafeHelper()
                {
                    Do();
                }

                private static void Do() { }
            }
            """;

        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        var comp = CreateCompilationWithStubs(caller)
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText(helpers, parseOptions, "Helpers.cs", cancellationToken: TestContext.Current.CancellationToken));

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new AsyncCallbackSafetyAnalyzer(),
            comp,
            TestContext.Current.CancellationToken);

        var single = Assert.Single(diagnostics);
        Assert.Equal(AsyncCallbackSafetyAnalyzer.DiagnosticId, single.Id);
        Assert.Contains("UnsafeHelper", single.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(single.Location.SourceSpan));
    }
}
