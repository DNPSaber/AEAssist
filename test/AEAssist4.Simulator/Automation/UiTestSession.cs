using System.Collections.Immutable;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.Simulator.Rendering;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Microsoft.Extensions.DependencyInjection;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace AEAssist4.Simulator.Automation;

// ImGui 自动化测试同步会话：负责隔离装配 Core + Mocks + 离屏 OpenGL 帧缓冲，驱动确定性帧步进、
// 语义控件定位交互、布局审计与针对性像素级截图采集。
internal sealed class UiTestSession : IDisposable
{
    private readonly Action<OffscreenFramebuffer>? _onFrameRendered;
    private readonly string _screenshotsDir;
    private readonly string _annotatedDir;
    private readonly string _diffDir;
    private readonly OffscreenFramebuffer? _fbo;
    private readonly ImGuiRenderer? _renderer;
    private readonly GlIconProvider? _iconProvider;
    private readonly SimulatedCombatWorld _world;
    private readonly MockDalamudHost? _host;
    private readonly MockWindowHost? _windowHost;
    private readonly IDisposable? _coreEntry;
    private readonly FrameCapture? _capture;
    private bool _hasImGuiContext;

    public UiTestOptions Options { get; }
    public SyntheticInputDriver Input { get; } = new();
    public UiTestRunReport Report { get; }
    public IReadOnlyList<ImGuiWindowSnapshot> CurrentWindows { get; private set; } = [];
    public IReadOnlyList<UiWidgetNode> CurrentNodes { get; private set; } = [];

    public ModuleManager Modules { get; }
    public RotationManager Rotations { get; }
    public ICombatRoutineService CombatRoutine { get; }
    public Configuration Configuration { get; }
    internal MainWindow MainWindow { get; }
    internal AboutPage AboutPage { get; }
    internal ReleaseNotes[] EmbeddedReleases { get; }
    internal string ReleaseNotesLatestVersion { get; }
    internal string ReleaseNotesMiddleVersion { get; }
    internal string ReleaseNotesOldestVersion { get; }
    internal List<string> OpenedUrls { get; } = [];
    public SimulatedCombatWorld World => _world;
    public MockKeyState KeyState => _host!.MockKeyState;
    internal Configuration? ReadSavedConfiguration() => _host!.PluginInterface.GetPluginConfig() as Configuration;

    private UiTestSuiteReport? _activeSuite;
    private bool _disposed;

    public UiTestSession(UiTestOptions options, Action<OffscreenFramebuffer>? onFrameRendered = null)
    {
        Options = options;
        _onFrameRendered = onFrameRendered;
        _world = new SimulatedCombatWorld();

        Directory.CreateDirectory(options.OutputDir);
        _screenshotsDir = Path.Combine(options.OutputDir, "screenshots");
        _annotatedDir = Path.Combine(_screenshotsDir, "annotated");
        _diffDir = Path.Combine(options.OutputDir, "diff");
        var simConfigDir = Path.Combine(options.OutputDir, ".sim-config");

        // 仅清理本会话自有的子目录与报告文件，避免 `--out=.` 等路径误删外部源码或构建产物。
        CleanOwnedOutputArtifacts(options.OutputDir, _screenshotsDir, _diffDir, simConfigDir);
        Directory.CreateDirectory(_screenshotsDir);
        Directory.CreateDirectory(simConfigDir);

        Report = new UiTestRunReport
        {
            Language = options.Language,
            SuiteFilter = options.Suite,
            ViewportWidth = options.ViewportWidth,
            ViewportHeight = options.ViewportHeight,
            StartedAtUtc = DateTimeOffset.UtcNow,
        };

        try
        {
            ImGui.CreateContext();
            _hasImGuiContext = true;
            var io = ImGui.GetIO();
            io.BackendFlags |= ImGuiBackendFlags.HasMouseCursors;
            io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;

            var vpSize = new Vector2i(options.ViewportWidth, options.ViewportHeight);
            _renderer = new ImGuiRenderer();
            _renderer.Initialize(vpSize, vpSize);
            DisableIniPersistence(io);

            _fbo = new OffscreenFramebuffer(options.ViewportWidth, options.ViewportHeight);
            _capture = new FrameCapture(_fbo);
            _iconProvider = new GlIconProvider();

            _host = new MockDalamudHost(_world, simConfigDir, options.Language);
            _windowHost = new MockWindowHost();

            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(_host);
            EmbeddedReleases = ReleaseNotes.Load(new Version(int.MaxValue, int.MaxValue, int.MaxValue));
            ReleaseNotesLatestVersion = EmbeddedReleases.Length > 0 ? EmbeddedReleases[0].Version.ToString() : "1.0.3";
            ReleaseNotesMiddleVersion = EmbeddedReleases.Length > 1 ? EmbeddedReleases[1].Version.ToString() : "1.0.2";
            ReleaseNotesOldestVersion = EmbeddedReleases.Length > 2 ? EmbeddedReleases[2].Version.ToString() : "1.0.1";
            _coreEntry = CoreEntry.Initialize(services, s =>
            {
                s.AddSingleton(_world);
                SimulatorEnvironment.Apply(s, _world);
                ReplaceSingleton<IWindowHost>(s, _windowHost);
                if (options.Suite is "host" or "all")
                {
                    // 模拟从最近 3 版中最早一版跨两版升级到最新版，仅写隔离的模拟器配置目录。
                    ReplaceSingleton(s, new CoreVersionInfo($"v{ReleaseNotesLatestVersion}", ReleaseNotesLatestVersion, false));
                    _host.PluginInterface.SavePluginConfig(new Configuration
                    {
                        LastSeenReleaseVersion = ReleaseNotesOldestVersion,
                        OverlayControlsOnboardingCompleted = true,
                    });
                }
                else
                {
                    _host.PluginInterface.SavePluginConfig(new Configuration
                    {
                        OverlayControlsOnboardingCompleted = true,
                    });
                }
                ReplaceSingleton<IMemApiIcon>(s, _iconProvider);
            });

            Modules = App.Resolve<ModuleManager>();
            Rotations = App.Resolve<RotationManager>();
            CombatRoutine = App.Resolve<ICombatRoutineService>();
            Configuration = App.Resolve<Configuration>();
            MainWindow = App.Resolve<MainWindow>();
            AboutPage = App.Resolve<AboutPage>();
            AboutPage.OpenUrl = OpenedUrls.Add;
            if (options.Suite is "host" or "all")
                SeedContributorsForUiTest(simConfigDir);

            MainWindow.IsOpen = true;

            if (!string.IsNullOrWhiteSpace(options.AcrDirectory) && Directory.Exists(options.AcrDirectory))
                Rotations.SetAcrRootDirectory(options.AcrDirectory);
            Rotations.ReloadAll();

            UiAutomationProbe.Enabled = true;
            UiAutomationProbe.WindowContextProvider = ImGuiWindowInspector.ProvideCurrentWindowContext;
            Input.InitializeFocus();

            // 暖机 2 帧，完成首帧布局与缓存初始化。
            StepFrame(2);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>推进并完整渲染 <paramref name="count"/> 帧，同时更新窗口快照与语义控件树。</summary>
    public void StepFrame(int count = 1)
    {
        for (var i = 0; i < count; i++)
        {
            _host!.MockFramework.TriggerFrame();
            Input.BeginFrame(Options.ViewportWidth, Options.ViewportHeight);

            ImGui.NewFrame();
            UiAutomationProbe.BeginFrame();
            try
            {
                _host.MockUiBuilder.NotifyDraw();
                CurrentWindows = ImGuiWindowInspector.Capture();
            }
            finally
            {
                UiAutomationProbe.EndFrame();
            }
            CurrentNodes = UiAutomationProbe.Nodes.ToArray();

            ImGui.Render();

            _fbo!.Bind();
            GL.ClearColor(0.08f, 0.09f, 0.12f, 1.0f);
            GL.Clear(ClearBufferMask.ColorBufferBit);
            _renderer!.Render(Options.ViewportWidth, Options.ViewportHeight);
            _fbo.Unbind();

            _onFrameRendered?.Invoke(_fbo);
        }
    }

    public UiLocator Locate(string? rootSelector = null, UiWidgetRole? role = null, string? label = null, string? labelContains = null, string? idContains = null)
        => new(this, rootSelector, role, label, labelContains, idContains);

    public ImGuiWindowSnapshot? TryFindWindow(string selector) => ImGuiWindowInspector.FindWindow(CurrentWindows, selector);

    public ImGuiWindowSnapshot RequireWindow(string selector)
        => TryFindWindow(selector) ?? throw new InvalidOperationException($"Expected ImGui window matching '{selector}', but it was not found.");

    public void ArrangeWindow(string selector, float x, float y, float? width = null, float? height = null)
    {
        var win = RequireWindow(selector);
        Vector2? size = width.HasValue && height.HasValue ? new Vector2(width.Value, height.Value) : null;
        ImGuiWindowInspector.SetWindowGeometry(win.Name, new Vector2(x, y), size);
        ImGuiWindowInspector.BringToFront(win.Name);
        StepFrame(2);
    }

    /// <summary>推进模拟战斗世界，让 ACR 帧发布、量谱与调试快照产出真实运行态数据。</summary>
    public void AdvanceWorld(int ticks = 5, long stepMs = 100)
    {
        for (var i = 0; i < ticks; i++)
        {
            _world.Advance(stepMs);
            StepFrame(1);
        }
    }

    /// <summary>驱动 MockKeyState 产生真实的按键按下边沿（用于热键录制与触发测试）。</summary>
    public void PressMockKey(VirtualKey key, bool ctrl = false, bool shift = false, bool alt = false)
    {
        KeyState.ClearAll();
        StepFrame(1);

        if (ctrl) KeyState.Set(VirtualKey.CONTROL, true);
        if (shift) KeyState.Set(VirtualKey.SHIFT, true);
        if (alt) KeyState.Set(VirtualKey.MENU, true);
        KeyState.Set(key, true);
        StepFrame(2);

        KeyState.ClearAll();
        StepFrame(2);
    }

    public void RunSuite(Automation.Suites.IUiTestSuite suite)
    {
        var report = new UiTestSuiteReport { Key = suite.Key, Title = suite.Title };
        _activeSuite = report;
        Report.Suites.Add(report);

        try
        {
            suite.Run(this);
        }
        finally
        {
            _activeSuite = null;
        }
    }

    /// <summary>执行并记录一个独立测试步骤，任何断言异常均捕获并附带失败截图。</summary>
    public void RecordStep(string stepName, Action action)
    {
        var suite = _activeSuite ?? throw new InvalidOperationException("RecordStep must run inside RunSuite.");
        var step = new UiTestStepReport { Name = stepName };
        var sw = Stopwatch.StartNew();
        try
        {
            action();
            step.Passed = true;
        }
        catch (Exception ex)
        {
            step.Passed = false;
            step.ErrorMessage = ex.Message;
            CoreLogger.Error($"UI test step '{suite.Key}/{stepName}' failed: {ex}");
            try
            {
                var safeName = SanitizeFileName($"fail_{suite.Key}_{stepName}.png");
                CaptureFullViewport(safeName, auditLayout: false, note: $"Failure snapshot for {stepName}: {ex.Message}");
            }
            catch
            {
                // 兜底截图失败时保留原始步骤失败原因。
            }
        }
        finally
        {
            sw.Stop();
            step.ElapsedMs = sw.ElapsedMilliseconds;
            suite.Steps.Add(step);
        }
    }

    /// <summary>针对性捕获单个窗体的紧致截图，并执行像素质量校验、布局审计与可选视觉基准对比。</summary>
    public void CaptureWindow(string selector, string fileName, bool auditLayout = true)
    {
        StepFrame(2);
        var window = RequireWindow(selector);
        if (!window.Visible)
            throw new InvalidOperationException($"Cannot capture window '{window.Name}' because Visible=false.");

        var pngPath = Path.Combine(_screenshotsDir, fileName);
        var result = _capture!.CaptureWindow(window, pngPath);
        IReadOnlySet<string>? auditTargets = auditLayout
            ? new HashSet<string>(StringComparer.Ordinal) { window.Name }
            : null;
        FinalizeCapture(result, fileName, auditTargets, note: null);
    }

    /// <summary>捕获多个相关窗口组成的联合工作区或全视口图，并对指定根窗口集合做布局审计。</summary>
    public void CaptureFullViewport(string fileName, bool auditLayout = true, string? note = null, IReadOnlySet<string>? auditRoots = null)
    {
        StepFrame(2);
        var pngPath = Path.Combine(_screenshotsDir, fileName);
        var result = _capture!.CaptureFullViewport(pngPath);
        IReadOnlySet<string>? targets = auditLayout
            ? auditRoots ?? CurrentWindows.Where(w => w.Visible && !w.IsChild).Select(w => w.Name).ToHashSet(StringComparer.Ordinal)
            : null;
        FinalizeCapture(result, fileName, targets, note);
    }

    private void FinalizeCapture(
        ScreenshotCaptureResult result,
        string fileName,
        IReadOnlySet<string>? auditRoots,
        string? note)
    {
        string? annotatedRel = null;
        if (Options.AnnotateScreenshots)
        {
            var annotatedPath = Path.Combine(_annotatedDir, fileName);
            var nodesForShot = auditRoots is null
                ? CurrentNodes
                : CurrentNodes.Where(n => auditRoots.Contains(n.RootWindowName)).ToArray();
            FrameCapture.SaveAnnotatedCopy(result.FilePath, annotatedPath, new Vector2(result.OriginX, result.OriginY), nodesForShot);
            annotatedRel = Path.GetRelativePath(Options.OutputDir, annotatedPath);
        }

        var sanity = ScreenshotVerifier.VerifySanity(result.FilePath);
        var baselinePassed = true;
        var diffRatio = 0.0;
        string? diffRel = null;
        var combinedNote = note ?? sanity.FailureReason;

        if (Options.BaselineDir is { } baselineDir)
        {
            var baselinePath = Path.Combine(baselineDir, fileName);
            var diffPath = Path.Combine(_diffDir, fileName);
            var cmp = ScreenshotVerifier.CompareOrUpdateBaseline(
                result.FilePath,
                baselinePath,
                diffPath,
                Options.UpdateBaselines);
            baselinePassed = cmp.Matched;
            diffRatio = cmp.DiffRatio;
            if (cmp.DiffImagePath is not null)
                diffRel = Path.GetRelativePath(Options.OutputDir, cmp.DiffImagePath);
            if (!cmp.Matched && !string.IsNullOrEmpty(cmp.FailureReason))
                combinedNote = string.IsNullOrEmpty(combinedNote) ? cmp.FailureReason : $"{combinedNote}; {cmp.FailureReason}";
        }

        if (auditRoots is { Count: > 0 })
        {
            var windowInfos = CurrentWindows.Select(w => w.ToAuditInfo()).ToArray();
            var findings = UiLayoutAuditor.Audit(windowInfos, CurrentNodes, Options.ViewportWidth, Options.ViewportHeight, auditRoots);
            Report.LayoutFindings.AddRange(findings);
        }

        Report.Screenshots.Add(new UiScreenshotRecord
        {
            Name = Path.GetFileNameWithoutExtension(fileName),
            RelativePath = Path.GetRelativePath(Options.OutputDir, result.FilePath),
            AnnotatedRelativePath = annotatedRel,
            DiffRelativePath = diffRel,
            Width = result.Width,
            Height = result.Height,
            NonBackgroundRatio = sanity.NonBackgroundRatio,
            ColorBuckets = sanity.DistinctColorBuckets,
            SanityPassed = sanity.Passed,
            BaselinePassed = baselinePassed,
            BaselineDiffRatio = diffRatio,
            Note = combinedNote,
        });

        if (!sanity.Passed)
            throw new InvalidOperationException($"Screenshot '{fileName}' failed sanity check: {sanity.FailureReason}");
        if (!baselinePassed)
            throw new InvalidOperationException($"Screenshot '{fileName}' regressed vs baseline: {combinedNote}");
    }

    private static unsafe void DisableIniPersistence(ImGuiIOPtr io)
    {
        io.IniFilename = null;
    }

    private static string SanitizeFileName(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = raw.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(invalid, chars[i]) >= 0 || chars[i] == ' ')
                chars[i] = '_';
        }
        return new string(chars);
    }

    private static void ReplaceSingleton<TService>(IServiceCollection services, TService instance) where TService : class
    {
        for (var i = services.Count - 1; i >= 0; i--)
        {
            if (services[i].ServiceType == typeof(TService))
                services.RemoveAt(i);
        }
        services.AddSingleton(instance);
    }

    private static void SeedContributorsForUiTest(string simConfigDir)
    {
        var avatarsDir = Path.Combine(simConfigDir, "OnlineData", "Avatars");
        Directory.CreateDirectory(avatarsDir);

        var avatar1 = CreateSampleAvatarPng(avatarsDir, 1001, System.Drawing.Color.FromArgb(99, 102, 241), System.Drawing.Color.FromArgb(56, 189, 248), "AE");
        var avatar2 = CreateSampleAvatarPng(avatarsDir, 1002, System.Drawing.Color.FromArgb(20, 184, 166), System.Drawing.Color.FromArgb(52, 211, 153), "NG");
        var avatar3 = CreateSampleAvatarPng(avatarsDir, 1003, System.Drawing.Color.FromArgb(244, 63, 94), System.Drawing.Color.FromArgb(251, 146, 60), "BS");
        var avatar4 = CreateSampleAvatarPng(avatarsDir, 1004, System.Drawing.Color.FromArgb(139, 92, 246), System.Drawing.Color.FromArgb(236, 72, 153), "NC");

        ImmutableArray<GitHubContributor> contributors =
        [
            new(1001, "AnotherEnd", 443, "https://avatars.githubusercontent.com/u/1001?v=4", "https://github.com/AnotherEnd", avatar1),
            new(1002, "NiGuangOwO", 97, "https://avatars.githubusercontent.com/u/1002?v=4", "https://github.com/NiGuangOwO", avatar2),
            new(1003, "Big-Shu", 5, "https://avatars.githubusercontent.com/u/1003?v=4", "https://github.com/Big-Shu", avatar3),
            new(1004, "NicoCHANY", 4, "https://avatars.githubusercontent.com/u/1004?v=4", "https://github.com/NicoCHANY", avatar4),
            new(1005, "Shiron510", 2, "https://avatars.githubusercontent.com/u/1005?v=4", "https://github.com/Shiron510", null),
            new(1006, "Kirei1i", 1, "https://avatars.githubusercontent.com/u/1006?v=4", "https://github.com/Kirei1i", null),
        ];

        App.Resolve<GitHubContributorsService>().SeedSnapshot(
            new GitHubContributorsSnapshot(contributors, IsLoading: false, UpdatedAtUtc: DateTimeOffset.UtcNow, Failure: null));
    }

    private static string CreateSampleAvatarPng(
        string avatarsDir,
        long id,
        System.Drawing.Color topColor,
        System.Drawing.Color bottomColor,
        string monogram)
    {
        var path = Path.Combine(avatarsDir, $"{id}.png");
        using var bmp = new Bitmap(64, 64, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var bgBrush = new LinearGradientBrush(new Rectangle(0, 0, 64, 64), topColor, bottomColor, 45f);
            g.FillRectangle(bgBrush, 0, 0, 64, 64);

            using var highlight = new SolidBrush(System.Drawing.Color.FromArgb(42, 255, 255, 255));
            g.FillEllipse(highlight, -10, -12, 48, 48);

            using var font = new Font("Segoe UI", 18f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(System.Drawing.Color.FromArgb(245, 250, 252, 255));
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(monogram, font, textBrush, new RectangleF(0, 0, 64, 64), sf);
        }

        bmp.Save(path, ImageFormat.Png);
        return path;
    }

    private static void CleanOwnedOutputArtifacts(string outputDir, params string[] ownedSubdirectories)
    {
        foreach (var subdir in ownedSubdirectories)
        {
            if (Directory.Exists(subdir))
                Directory.Delete(subdir, recursive: true);
        }

        string[] ownedFiles =
        [
            Path.Combine(outputDir, "report.json"),
            Path.Combine(outputDir, "report.html"),
        ];
        foreach (var file in ownedFiles)
        {
            if (File.Exists(file))
                File.Delete(file);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        UiAutomationProbe.Enabled = false;
        UiAutomationProbe.WindowContextProvider = null;

        _coreEntry?.Dispose();
        _host?.Dispose();
        _iconProvider?.Dispose();
        _fbo?.Dispose();
        _renderer?.Dispose();
        if (_hasImGuiContext)
        {
            _hasImGuiContext = false;
            if (!ImGui.GetCurrentContext().IsNull)
                ImGui.DestroyContext();
        }
    }
}
