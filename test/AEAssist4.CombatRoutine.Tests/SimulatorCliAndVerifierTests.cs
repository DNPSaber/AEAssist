using System.Drawing;
using System.Drawing.Imaging;
using AEAssist4.Simulation;
using AEAssist4.Simulator;
using AEAssist4.Simulator.Automation;
using AEAssist4.Simulator.Mocks;
using Xunit;
using ReplayInputLoader = AEAssist4.CombatReplay.ReplayInputLoader;

namespace AEAssist4.CombatRoutine.Tests;

// 离线模拟器命令行解析、截图质量/视觉回归校验器与确定性替身（MockDebouncer / MockPluginInterface）行为测试。
public sealed class SimulatorCliAndVerifierTests
{
    [Theory]
    [InlineData(SimulatorMode.None)]
    [InlineData(SimulatorMode.CombatSmoke, "--combat-smoke")]
    [InlineData(SimulatorMode.HeadlessSmoke, "--HEADLESS-SMOKE")]
    [InlineData(SimulatorMode.UiTest, "--ui-test")]
    [InlineData(SimulatorMode.ReplayCheck, "--replay-check")]
    public void ParseModeSelectsSingleUnattendedModeAndDefaultsToInteractive(SimulatorMode expected, params string[] args)
    {
        Assert.Equal(expected, Program.ParseMode(args));
    }

    [Fact]
    public void ReplayCheckReadsEncounterScheduleAndPrintsWorldPhaseVisits()
    {
        using var directory = new TemporaryDirectory();
        var fightPath = Path.Combine(directory.Path, "TEST_1.json");
        var encounterPath = Path.Combine(directory.Path, "test.encounter.json");
        File.WriteAllText(fightPath, ReplayWorldFixtures.FightJson(castTime: 6_000, fallbackCast: false));
        File.WriteAllText(encounterPath, ReplayWorldFixtures.EncounterJson);

        var schedule = Program.ParseSchedule([$"--encounter={encounterPath}"]);
        Assert.NotNull(schedule);
        Assert.NotNull(schedule!.Timeline.PhaseGraph);
        Assert.Throws<ArgumentException>(() => Program.ParseSchedule(["--schedule=free", $"--encounter={encounterPath}"]));

        var replay = ReplayInputLoader.LoadFromFflogsFiles(fightPath);
        var summary = ReplayCheck.Run(replay, schedule);
        Assert.Contains("replay-check ok", summary);
        Assert.Contains("p1@0(0)", summary);
        Assert.Contains("p5@9000(0)", summary);
        Assert.Contains($"events={replay.Events.Count}/{replay.Events.Count}", summary);
    }

    [Fact]
    public void ParseModeRejectsConflictingModeSwitchesAndInvalidNumericFlags()
    {
        var conflict = Assert.Throws<ArgumentException>(() =>
            Program.ParseMode(["--headless-smoke", "--ui-test"]));
        Assert.Contains("--headless-smoke", conflict.Message);
        Assert.Contains("--ui-test", conflict.Message);
        var replayConflict = Assert.Throws<ArgumentException>(() =>
            Program.ParseMode(["--replay-check", "--headless-smoke"]));
        Assert.Contains("--replay-check", replayConflict.Message);
        Assert.Contains("--headless-smoke", replayConflict.Message);

        Assert.Equal((byte)90, Program.ParseLevel(["--level=90"]));
        Assert.Throws<ArgumentException>(() => Program.ParseLevel(["--level=0"]));
        Assert.Throws<ArgumentException>(() => Program.ParseLevel(["--level=101"]));
        Assert.Throws<ArgumentException>(() => Program.ParseLevel(["--level"]));

        Assert.Equal(1162u, Program.ParseSkillSpeed(["--skill-speed=1162"]));
        Assert.Equal(1162u, Program.ParseSpellSpeed(["--spell-speed=1162"]));
        Assert.Equal(3200u, Program.ParseStat(["--crit=3200"], "crit"));
        Assert.Throws<ArgumentException>(() => Program.ParseSkillSpeed(["--skill-speed=5001"]));
        Assert.Throws<ArgumentException>(() => Program.ParseStringOption(["--folder="], "folder"));
    }

    [Fact]
    public void UiTestOptionsParseAppliesDefaultsAndValidatesViewportAndBaselineRules()
    {
        string[] defaultArgs = ["--ui-test"];
        var defaults = UiTestOptions.Parse(
            defaultArgs,
            name => Program.ParseStringOption(defaultArgs, name),
            acrDirectory: @"d:\acr",
            targetFolder: "BardAI");

        Assert.Equal("all", defaults.Suite);
        Assert.Equal("zh-CN", defaults.Language);
        Assert.Equal(1440, defaults.ViewportWidth);
        Assert.Equal(900, defaults.ViewportHeight);
        Assert.False(defaults.Headed);
        Assert.False(defaults.AnnotateScreenshots);
        Assert.Null(defaults.BaselineDir);
        Assert.False(defaults.UpdateBaselines);
        Assert.Equal(@"d:\acr", defaults.AcrDirectory);
        Assert.Equal("BardAI", defaults.TargetFolder);

        using var dir = new TemporaryDirectory();
        var outPath = Path.Combine(dir.Path, "out");
        var basePath = Path.Combine(dir.Path, "base");
        string[] customArgs =
        [
            "--ui-test",
            "--suite=HOST",
            "--lang=en",
            $"--out={outPath}",
            "--viewport=1920x1080",
            "--headed",
            "--annotate",
            $"--baseline={basePath}",
            "--update-baselines",
        ];

        var parsed = UiTestOptions.Parse(
            customArgs,
            name => Program.ParseStringOption(customArgs, name),
            acrDirectory: null,
            targetFolder: null);
        Assert.Equal("host", parsed.Suite);
        Assert.Equal("en", parsed.Language);
        Assert.Equal(Path.GetFullPath(outPath), parsed.OutputDir);
        Assert.Equal(1920, parsed.ViewportWidth);
        Assert.Equal(1080, parsed.ViewportHeight);
        Assert.True(parsed.Headed);
        Assert.True(parsed.AnnotateScreenshots);
        Assert.Equal(Path.GetFullPath(basePath), parsed.BaselineDir);
        Assert.True(parsed.UpdateBaselines);

        string[] missingBaselineArgs = ["--ui-test", "--update-baselines"];
        Assert.Throws<ArgumentException>(() => UiTestOptions.Parse(
            missingBaselineArgs,
            name => Program.ParseStringOption(missingBaselineArgs, name),
            null,
            null));

        string[] tinyViewportArgs = ["--ui-test", "--viewport=640x480"];
        Assert.Throws<ArgumentException>(() => UiTestOptions.Parse(
            tinyViewportArgs,
            name => Program.ParseStringOption(tinyViewportArgs, name),
            null,
            null));
    }

    [Fact]
    public void ScreenshotVerifierValidatesSanityUpdatesBaselinesAndEmitsDiffImagesOnRegression()
    {
        using var dir = new TemporaryDirectory();
        var missing = ScreenshotVerifier.VerifySanity(Path.Combine(dir.Path, "missing.png"));
        Assert.False(missing.Passed);

        var blankPath = Path.Combine(dir.Path, "blank.png");
        SaveTestImage(blankPath, 80, 40, (_, _) => Color.FromArgb(255, 20, 22, 30));
        var blankSanity = ScreenshotVerifier.VerifySanity(blankPath);
        Assert.False(blankSanity.Passed);

        var richPath = Path.Combine(dir.Path, "rich.png");
        SaveTestImage(richPath, 80, 40, (x, y) =>
            x < 10 && y < 10
                ? Color.FromArgb(255, 20, 22, 30)
                : Color.FromArgb(255, (x * 19) % 256, (y * 31) % 256, ((x + y) * 17) % 256));
        var richSanity = ScreenshotVerifier.VerifySanity(richPath);
        Assert.True(richSanity.Passed);
        Assert.Equal(80, richSanity.Width);
        Assert.Equal(40, richSanity.Height);
        Assert.True(richSanity.DistinctColorBuckets >= 8);

        var baselinePath = Path.Combine(dir.Path, "baselines", "rich.png");
        var diffPath = Path.Combine(dir.Path, "diff", "rich.png");

        var missingBaseline = ScreenshotVerifier.CompareOrUpdateBaseline(richPath, baselinePath, diffPath, updateBaselines: false);
        Assert.False(missingBaseline.Matched);

        var updated = ScreenshotVerifier.CompareOrUpdateBaseline(richPath, baselinePath, diffPath, updateBaselines: true);
        Assert.True(updated.Matched);
        Assert.True(updated.BaselineUpdated);
        Assert.True(File.Exists(baselinePath));

        var exactMatch = ScreenshotVerifier.CompareOrUpdateBaseline(richPath, baselinePath, diffPath, updateBaselines: false);
        Assert.True(exactMatch.Matched);
        Assert.Equal(0d, exactMatch.DiffRatio);
        Assert.Null(exactMatch.DiffImagePath);

        var regressedPath = Path.Combine(dir.Path, "regressed.png");
        SaveTestImage(regressedPath, 80, 40, (_, _) => Color.FromArgb(255, 240, 240, 240));
        var regressed = ScreenshotVerifier.CompareOrUpdateBaseline(regressedPath, baselinePath, diffPath, updateBaselines: false);
        Assert.False(regressed.Matched);
        Assert.True(regressed.DiffRatio > 0.005);
        Assert.Equal(diffPath, regressed.DiffImagePath);
        Assert.True(File.Exists(diffPath));
    }

    [Fact]
    public void MockDebouncerFiresDeterministicallyOnVirtualClockAndMockPluginInterfaceCleansOwnedTempDirectory()
    {
        var world = new SimulatedCombatWorld();
        string autoConfigDir;
        using (var host = new MockDalamudHost(world))
        {
            autoConfigDir = host.PluginInterface.GetPluginConfigDirectory();
            Assert.True(Directory.Exists(autoConfigDir));

            var firedCount = 0;
            var firedThreadId = 0;
            using var debouncer = host.MockFramework.CreateDebouncer(TimeSpan.FromMilliseconds(200), () =>
            {
                firedCount++;
                firedThreadId = Environment.CurrentManagedThreadId;
            });

            debouncer.Debounce();
            Assert.True(debouncer.IsPending);

            world.Advance(100);
            host.MockFramework.TriggerFrame();
            Assert.Equal(0, firedCount);

            // 重置防抖计时：新的截止时刻顺延到 t = 300ms。
            debouncer.Debounce();
            world.Advance(150);
            host.MockFramework.TriggerFrame();
            Assert.Equal(0, firedCount);

            world.Advance(50);
            host.MockFramework.TriggerFrame();
            Assert.Equal(1, firedCount);
            Assert.Equal(Environment.CurrentManagedThreadId, firedThreadId);
            Assert.False(debouncer.IsPending);

            debouncer.Debounce();
            debouncer.Cancel();
            Assert.False(debouncer.IsPending);
            world.Advance(500);
            host.MockFramework.TriggerFrame();
            Assert.Equal(1, firedCount);
        }

        Assert.False(Directory.Exists(autoConfigDir));
    }

    [Fact]
    public void MockPluginInterfaceRespectsIsolateRuntimeDirectoryFlag()
    {
        using var dir = new TemporaryDirectory();
        var uiBuilder = new MockUiBuilder();

        var isolated = new MockPluginInterface(uiBuilder, configDirectory: dir.Path, isolateRuntimeDirectory: true);
        Assert.Equal(Path.Combine(dir.Path, "AEAssist4.dll"), isolated.AssemblyLocation.FullName);

        var sharedRuntime = new MockPluginInterface(uiBuilder, configDirectory: dir.Path, isolateRuntimeDirectory: false);
        Assert.Equal(Path.Combine(dir.Path, "Runtime", "AEAssist4.dll"), sharedRuntime.AssemblyLocation.FullName);
    }

    private static void SaveTestImage(string path, int width, int height, Func<int, int, Color> pixelAt)
    {
        using var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
                bmp.SetPixel(x, y, pixelAt(x, y));
        }
        bmp.Save(path, ImageFormat.Png);
    }
}
