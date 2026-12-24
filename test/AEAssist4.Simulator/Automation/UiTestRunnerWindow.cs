using AEAssist4.Simulator.Automation.Suites;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;

namespace AEAssist4.Simulator.Automation;

// --ui-test 专用 OpenTK 窗口宿主：创建离屏（或 --headed 可视）OpenGL 3.3 Core 上下文，
// 顺序执行选定 UI 自动化套件、导出 JSON/HTML 报告并在控制台打印简要通过情况。
internal sealed class UiTestRunnerWindow : GameWindow
{
    private readonly UiTestOptions _options;

    public bool Passed { get; private set; }
    public UiTestRunReport? Report { get; private set; }

    public UiTestRunnerWindow(UiTestOptions options)
        : base(new GameWindowSettings { UpdateFrequency = 0 },
            new NativeWindowSettings
            {
                ClientSize = new Vector2i(options.ViewportWidth, options.ViewportHeight),
                Title = "AEAssist4 UI Automation Runner",
                API = ContextAPI.OpenGL,
                APIVersion = new Version(3, 3),
                Profile = ContextProfile.Core,
                Flags = ContextFlags.ForwardCompatible,
                StartVisible = options.Headed,
                WindowBorder = WindowBorder.Fixed,
            })
    {
        _options = options;
    }

    protected override void OnLoad()
    {
        base.OnLoad();

        try
        {
            Action<OffscreenFramebuffer>? blitCallback = _options.Headed ? BlitAndPresent : null;
            using var session = new UiTestSession(_options, blitCallback);

            foreach (var suite in SelectSuites(_options.Suite))
                session.RunSuite(suite);

            session.Report.FinishedAtUtc = DateTimeOffset.UtcNow;
            UiTestReportWriter.WriteAll(session.Report, _options.OutputDir);

            Report = session.Report;
            Passed = session.Report.AllPassed;
            PrintSummary(session.Report, _options.OutputDir);
        }
        finally
        {
            Close();
        }
    }

    private void BlitAndPresent(OffscreenFramebuffer fbo)
    {
        fbo.BlitToDefaultFramebuffer(FramebufferSize.X, FramebufferSize.Y);
        SwapBuffers();
        ProcessWindowEvents(false);
    }

    private static IEnumerable<IUiTestSuite> SelectSuites(string suiteFilter) => suiteFilter switch
    {
        "host" => [new MainWindowAndHostModulesSuite()],
        "combat" => [new CombatRoutineMainPanelSuite()],
        "bard" => [new BardThreePopupsSuite()],
        "tank" => [new TankSupportBarSuite()],
        "all" =>
        [
            new MainWindowAndHostModulesSuite(),
            new CombatRoutineMainPanelSuite(),
            new BardThreePopupsSuite(),
            new TankSupportBarSuite(),
        ],
        _ => throw new ArgumentException($"Unknown --suite value '{suiteFilter}'. Expected all|host|combat|bard|tank."),
    };

    private static void PrintSummary(UiTestRunReport report, string outputDir)
    {
        Console.WriteLine($"UI Automation Summary: {(report.AllPassed ? "PASS" : "FAIL")} | Lang={report.Language} | Steps={report.PassedSteps}/{report.TotalSteps} | Screenshots={report.Screenshots.Count} | LayoutErrors={report.ErrorFindings}");
        foreach (var suite in report.Suites)
        {
            var passed = suite.Steps.Count(s => s.Passed);
            Console.WriteLine($"  [{ (suite.Passed ? "PASS" : "FAIL") }] {suite.Key,-8} ({passed}/{suite.Steps.Count})");
            foreach (var step in suite.Steps)
            {
                if (!step.Passed)
                    Console.WriteLine($"    FAIL {step.Name}: {step.ErrorMessage}");
            }
        }
        foreach (var finding in report.LayoutFindings.Where(f => f.IsError))
            Console.WriteLine($"  [LAYOUT {finding.Rule}] {finding.WindowName}: {finding.Message}");
        Console.WriteLine($"Report: {Path.Combine(outputDir, "report.html")}");
    }
}
