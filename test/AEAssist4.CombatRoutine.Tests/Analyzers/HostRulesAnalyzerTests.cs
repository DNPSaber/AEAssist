using AEAssist4.Analyzers;
using AEAssist4.CombatRoutine.Contracts;
using Microsoft.CodeAnalysis;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Analyzers;

/// <summary>
/// 验证 AEAS0001–AEAS0004、AEAS0006、AEAS0008、AEAS0009 与 AEAS0012 等宿主/包级诊断规则。
/// </summary>
public sealed class HostRulesAnalyzerTests
{
    private static readonly MetadataReference ContractsAssemblyRef =
        MetadataReference.CreateFromFile(typeof(CallbackContextSettingsExtensions).Assembly.Location);
    [Fact]
    public async Task Aeas0001_ReportsNormalInterpolatedAndUtf8ChineseLiterals_AllowsAsciiAndComments()
    {
        const string source = """
            using System;

            /// 中文文档注释允许
            public sealed class Sample
            {
                public void Run(int n)
                {
                    var ok1 = "ascii";
                    ReadOnlySpan<byte> ok2 = "ascii"u8;
                    var bad1 = "\u4E2D\u6587";
                    var bad2 = $"value=\u6587{n}";
                    ReadOnlySpan<byte> bad3 = "\u4F60\u597D"u8;
                    _ = (ok1, ok2.Length, bad1, bad2, bad3.Length);
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoChineseInStringLiteralsAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        Assert.Equal(3, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoChineseInStringLiteralsAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0001_AllowsHalfwidthKatakana_ReportsCjkAndFullwidthPunctuation()
    {
        const string source = """
            public sealed class Sample
            {
                public void Run()
                {
                    var okHalfwidthKatakana = "\uFF61\uFF71\uFF72\uFF73\uFF9F";
                    var badCjk = "\u4E2D";
                    var badFullwidthBang = "\uFF01";
                    var badFullwidthA = "\uFF21";
                    var badFullwidthYen = "\uFFE5";
                    _ = (okHalfwidthKatakana, badCjk, badFullwidthBang, badFullwidthA, badFullwidthYen);
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoChineseInStringLiteralsAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        Assert.Equal(4, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoChineseInStringLiteralsAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0002_ReportsDalamudPluginServiceAttribute_AllowsCustomAttribute()
    {
        const string source = """
            using System;

            namespace Dalamud.IoC
            {
                [AttributeUsage(AttributeTargets.Property)]
                public sealed class PluginServiceAttribute : Attribute { }
            }

            namespace Custom.Other
            {
                [AttributeUsage(AttributeTargets.Property)]
                public sealed class PluginServiceAttribute : Attribute { }
            }

            namespace SampleApp
            {
                public sealed class Consumer
                {
                    [Dalamud.IoC.PluginService]
                    public object? Bad { get; set; }

                    [Custom.Other.PluginService]
                    public object? Allowed { get; set; }
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoPluginServiceAttributeAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        var diag = Assert.Single(diagnostics);
        Assert.Equal(NoPluginServiceAttributeAnalyzer.DiagnosticId, diag.Id);
    }

    [Fact]
    public async Task Aeas0003_ReportsDirectFrameworkUpdateSubscription_AllowsAppOnly()
    {
        const string source = """
            using System;

            namespace Dalamud.Plugin.Services
            {
                public interface IFramework
                {
                    event Action<IFramework>? Update;
                }
            }

            namespace AEAssist4
            {
                using Dalamud.Plugin.Services;

                public static class App
                {
                    public static void Subscribe(IFramework framework)
                    {
                        framework.Update += OnUpdate;
                    }

                    private static void OnUpdate(IFramework f) { }
                }
            }

            namespace SampleApp
            {
                using Dalamud.Plugin.Services;

                public sealed class BadSubscriber
                {
                    public void Subscribe(IFramework framework)
                    {
                        framework.Update += OnUpdate;
                    }

                    private static void OnUpdate(IFramework f) { }
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoFrameworkUpdateSubscriptionAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        var diag = Assert.Single(diagnostics);
        Assert.Equal(NoFrameworkUpdateSubscriptionAnalyzer.DiagnosticId, diag.Id);
    }

    [Fact]
    public async Task Aeas0004_ReportsDalamudSegmentInAEAssist4Namespace_AllowsVendorAndOtherSegments()
    {
        const string source = """
            namespace AEAssist4.Dalamud.Bridge
            {
                public sealed class Bad1 { }
            }

            namespace AEAssist4.Framework.Dalamud
            {
                public sealed class Bad2 { }
            }

            namespace AEAssist4.Framework.MemApi
            {
                public sealed class Good1 { }
            }

            namespace Dalamud.Plugin
            {
                public sealed class Good2 { }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoDalamudNamespaceSegmentAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoDalamudNamespaceSegmentAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0006_SkipsAbstractBaseClass_ReportsConcreteWithoutService()
    {
        const string source = """
            using System;

            namespace AEAssist4.Framework.Lifecycle
            {
                public interface IFrameworkUpdate { }
            }

            namespace AEAssist4.Framework.Di
            {
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class ServiceAttribute : Attribute { }
            }

            namespace SampleApp
            {
                using AEAssist4.Framework.Di;
                using AEAssist4.Framework.Lifecycle;

                public abstract class BaseUpdater : IFrameworkUpdate { }

                [Service]
                public sealed class GoodUpdater : BaseUpdater { }

                public sealed class BadUpdater : BaseUpdater { }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new FrameworkUpdateServiceAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        var diag = Assert.Single(diagnostics);
        Assert.Equal(FrameworkUpdateServiceAnalyzer.DiagnosticId, diag.Id);
    }

    [Fact]
    public async Task Aeas0008_ReportsNewStopwatchAndTimeProviderSystem_AllowsClockClass()
    {
        const string source = """
            using System;
            using System.Diagnostics;
            using static System.Environment;

            namespace AEAssist4.Framework.Services
            {
                public sealed class Clock
                {
                    private readonly Stopwatch _sw = new();
                    public long NowTicks() => Stopwatch.GetTimestamp() + _sw.ElapsedMilliseconds;
                }
            }

            namespace SampleApp
            {
                public sealed class FakeClock
                {
                    public static int Now => 1;
                    public static int System => 2;
                }

                public sealed class BadConsumer
                {
                    public object Run()
                    {
                        _ = FakeClock.Now + FakeClock.System;
                        var a = TickCount64;
                        var b = DateTime.UtcNow;
                        var c = TimeProvider.System;
                        var sw1 = new Stopwatch();
                        Stopwatch sw2 = new();
                        var sw3 = Stopwatch.StartNew();
                        return (a, b, c, sw1, sw2, sw3);
                    }
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoDirectClockAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        Assert.Equal(6, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoDirectClockAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0008_ExemptsAEAssist4LoaderAssembly()
    {
        const string source = """
            using System;
            using System.Diagnostics;

            namespace AEAssist4.Loader.Updater
            {
                public static class LoaderClockProbe
                {
                    public static object Read() => (
                        DateTime.UtcNow,
                        DateTimeOffset.Now,
                        Stopwatch.GetTimestamp(),
                        Environment.TickCount64,
                        TimeProvider.System);
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoDirectClockAnalyzer(),
            source,
            assemblyName: "AEAssist4.Loader",
            TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Aeas0009_ReportsUsingStaticAndExpandedPairedCalls_ExemptsImGuiExOnly()
    {
        const string source = """
            namespace Dalamud.Bindings.ImGui
            {
                public static class ImGui
                {
                    public static void BeginDisabled() { }
                    public static void EndDisabled() { }
                    public static bool BeginListBox(string id) => true;
                    public static void EndListBox() { }
                    public static bool BeginPopupModal(string id) => true;
                    public static void EndPopup() { }
                    public static bool TreeNodeEx(string id) => true;
                    public static void TreePop() { }
                    public static void Indent() { }
                    public static void Unindent() { }
                    public static void SameLine() { }
                }
            }

            namespace AEAssist4.ImGuiEx.Primitives
            {
                using Dalamud.Bindings.ImGui;

                public static class AllowedWrapper
                {
                    public static void Draw()
                    {
                        ImGui.BeginDisabled();
                        ImGui.Indent();
                        ImGui.Unindent();
                        ImGui.EndDisabled();
                    }
                }
            }

            namespace AEAssist4.ImGuiExExtra
            {
                using static Dalamud.Bindings.ImGui.ImGui;

                public static class NotExemptByPrefixCollision
                {
                    public static void Draw()
                    {
                        SameLine();
                        BeginDisabled();
                        EndDisabled();
                        if (BeginListBox("a")) EndListBox();
                        if (BeginPopupModal("b")) EndPopup();
                        if (TreeNodeEx("c")) TreePop();
                        Indent();
                        Unindent();
                    }
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoManualImGuiPairingAnalyzer(),
            source,
            TestContext.Current.CancellationToken);

        Assert.Equal(10, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoManualImGuiPairingAnalyzer.DiagnosticId, d.Id));
    }

    [Fact]
    public async Task Aeas0012_ReportsLegacySettingsExtensions_AllowsTryGetSetting()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace SampleAcr
            {
                public sealed class Consumer
                {
                    public void Read(ICallbackContext context)
                    {
                        _ = context.ReadBool("b");
                        _ = context.ReadInt("i");
                        _ = context.ReadFloat("f");
                        _ = context.ReadString("s");
                        _ = context.ReadOption("o");
                        _ = context.ReadStringList("l");
                        _ = context.ReadSteps("st");
                        _ = CallbackContextSettingsExtensions.ReadBool(context, "b2");
                        _ = context.TryGetSetting("ok", out _);
                    }
                }
            }
            """;

        var diagnostics = await AnalyzerTestHarness.RunAnalyzerAsync(
            new NoLegacySettingsReadAnalyzer(),
            source,
            TestContext.Current.CancellationToken,
            ContractsAssemblyRef);

        Assert.Equal(8, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal(NoLegacySettingsReadAnalyzer.DiagnosticId, d.Id));
    }
}
