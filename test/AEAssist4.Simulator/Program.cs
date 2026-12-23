using System.Runtime.CompilerServices;
using System.Text.Json;
using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Automation;

[assembly: InternalsVisibleTo("AEAssist4.CombatRoutine.Tests")]

namespace AEAssist4.Simulator;

// 模拟器程序入口：CLI 解析、无头健康验证与窗口壳启动。
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var acrDirectory = ParseStringOption(args, "acr");
        var effectiveAcrDir = string.IsNullOrWhiteSpace(acrDirectory) ? AcrRootDirectory : Path.GetFullPath(acrDirectory);
        var mode = ParseMode(args);
        var level = ParseLevel(args);
        var skillSpeed = ParseSkillSpeed(args);
        var spellSpeed = ParseSpellSpeed(args);
        var criticalHit = ParseStat(args, "crit");
        var directHit = ParseStat(args, "dh");
        var determination = ParseStat(args, "det");
        var schedule = ParseSchedule(args);
        var replayPath = ParseStringOption(args, "replay");

        if (mode == SimulatorMode.HeadlessSmoke)
        {
            HeadlessSmokeCheck.Run(acrDirectory, level, skillSpeed, spellSpeed, criticalHit, directHit, determination, schedule, effectiveAcrDir);
            return 0;
        }

        if (mode == SimulatorMode.ReplayCheck)
        {
            if (string.IsNullOrWhiteSpace(replayPath))
                throw new ArgumentException("--replay-check requires --replay=<fight.json>.");
            ReplayCheck.Run(LoadReplayFile(replayPath), schedule);
            return 0;
        }

        var targetFolder = ParseStringOption(args, "folder");
        if (mode == SimulatorMode.UiTest)
        {
            var uiOptions = UiTestOptions.Parse(args, name => ParseStringOption(args, name), effectiveAcrDir, targetFolder);
            using var runner = new UiTestRunnerWindow(uiOptions);
            runner.Run();
            return runner.Passed ? 0 : 1;
        }

        var smoke = args.Contains("--smoke", StringComparer.OrdinalIgnoreCase)
            || mode is not SimulatorMode.None
            || string.Equals(Environment.GetEnvironmentVariable("AEASSIST_SIMULATOR_SMOKE"), "1", StringComparison.Ordinal);

        using var window = new SimulatorWindow(
            smoke,
            mode,
            level,
            skillSpeed,
            spellSpeed,
            criticalHit,
            directHit,
            determination,
            schedule,
            acrDirectory,
            targetFolder,
            string.IsNullOrWhiteSpace(replayPath) ? null : LoadReplayFile(replayPath));
        window.Run();
        if (smoke && !window.SmokeSucceeded)
            throw new InvalidOperationException("Simulator smoke mode exited before rendering its first frame.");
        return 0;
    }

    internal static SimulatorMode ParseMode(string[] args)
    {
        var modes = new List<(SimulatorMode Mode, string Switch)>(4);
        if (args.Contains("--combat-smoke", StringComparer.OrdinalIgnoreCase))
            modes.Add((SimulatorMode.CombatSmoke, "--combat-smoke"));
        if (args.Contains("--headless-smoke", StringComparer.OrdinalIgnoreCase))
            modes.Add((SimulatorMode.HeadlessSmoke, "--headless-smoke"));
        if (args.Contains("--ui-test", StringComparer.OrdinalIgnoreCase))
            modes.Add((SimulatorMode.UiTest, "--ui-test"));
        if (args.Contains("--replay-check", StringComparer.OrdinalIgnoreCase))
            modes.Add((SimulatorMode.ReplayCheck, "--replay-check"));

        if (modes.Count > 1)
        {
            var switches = string.Join(" / ", modes.Select(entry => entry.Switch));
            throw new ArgumentException($"Conflicting simulator mode switches: {switches}. Specify at most one.");
        }

        return modes.Count == 1 ? modes[0].Mode : SimulatorMode.None;
    }

    internal static string? ParseStringOption(string[] args, string name)
    {
        var switchName = $"--{name}";
        var prefix = $"{switchName}=";
        var raw = args.FirstOrDefault(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (raw is null)
        {
            if (args.Contains(switchName, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException($"{switchName} must be written as {prefix}<value>.");
            return null;
        }

        var value = raw[prefix.Length..].Trim();
        if (value.Length == 0)
            throw new ArgumentException($"{prefix}<value> cannot be empty.");
        return value;
    }

    internal static FightSchedule? ParseSchedule(string[] args)
    {
        var schedule = ParseStringOption(args, "schedule");
        var encounter = ParseStringOption(args, "encounter");
        if (schedule is not null && encounter is not null)
            throw new ArgumentException("--schedule and --encounter are mutually exclusive.");
        if (encounter is not null)
            return LoadEncounterSchedule(encounter);
        if (schedule is null)
            return null;

        FightSchedules.LoadDirectory(SchedulesDirectory);
        return FightSchedules.Resolve(schedule);
    }

    /// <summary>按扩展名分派回放输入：<c>.jsonl</c> 走 combat-log-v1，其余按 FFLogs 缓存加载。</summary>
    internal static ReplayFightTimeline LoadReplayFile(string path) =>
        string.Equals(Path.GetExtension(path), ".jsonl", StringComparison.OrdinalIgnoreCase)
            ? ReplayInputLoader.LoadFromCombatLogFile(path)
            : ReplayInputLoader.LoadFromFflogsFiles(path);

    /// <summary>读取一份 <c>*.encounter.json</c> 的 <c>schedule</c>（含阶段图）作为模拟世界时间轴。</summary>
    internal static FightSchedule LoadEncounterSchedule(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (!document.RootElement.TryGetProperty("schedule", out var scheduleElement))
            throw new InvalidDataException($"Encounter file '{path}' has no 'schedule' property.");
        var timeline = TimelineScheduleReader.Read(scheduleElement, path);
        return new FightSchedule(timeline);
    }

    /// <summary>
    /// ACR 根目录。开发布局（<c>Output/&lt;Cfg&gt;/Simulator/</c>）里 ACR 与模拟器目录同级
    /// （<c>Output/&lt;Cfg&gt;/ACR</c>，按配置分）；真机布局里退两级到 Dalamud 根。
    /// 与宿主 <c>RotationManager.ResolveAcrRootDirectory</c> 同一口径。
    /// </summary>
    private static string AcrRootDirectory
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            var parent = directory.Parent;
            var root = parent is not null && parent.Name is "Debug" or "Release"
                ? parent
                : parent?.Parent;
            return Path.Combine(root?.FullName ?? directory.FullName, "ACR");
        }
    }

    private static string SchedulesDirectory
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AEAssist4.sln")))
                directory = directory.Parent;
            if (directory is null)
                throw new DirectoryNotFoundException($"AEAssist4.sln not found above {AppContext.BaseDirectory}.");
            return Path.Combine(directory.FullName, "test", "AEAssist4.Simulation", "Schedules");
        }
    }

    internal static byte? ParseLevel(string[] args)
    {
        var raw = args.FirstOrDefault(x => x.StartsWith("--level=", StringComparison.OrdinalIgnoreCase));
        if (raw is null)
        {
            if (args.Contains("--level", StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("--level must be written as --level=<1..100>.");
            return null;
        }

        var text = raw["--level=".Length..];
        if (!byte.TryParse(text, out var level) || level is < 1 or > 100)
            throw new ArgumentException($"--level must be an integer in 1..100: '{text}'.");
        return level;
    }

    internal static uint? ParseSkillSpeed(string[] args)
    {
        var raw = args.FirstOrDefault(x => x.StartsWith("--skill-speed=", StringComparison.OrdinalIgnoreCase));
        if (raw is null)
        {
            if (args.Contains("--skill-speed", StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("--skill-speed must be written as --skill-speed=<1..5000>.");
            return null;
        }

        var text = raw["--skill-speed=".Length..];
        if (!uint.TryParse(text, out var value) || value is < 1 or > 5000)
            throw new ArgumentException($"--skill-speed must be an integer in 1..5000: '{text}'.");
        return value;
    }

    internal static uint? ParseSpellSpeed(string[] args)
    {
        var raw = args.FirstOrDefault(x => x.StartsWith("--spell-speed=", StringComparison.OrdinalIgnoreCase));
        if (raw is null)
        {
            if (args.Contains("--spell-speed", StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("--spell-speed must be written as --spell-speed=<1..5000>.");
            return null;
        }

        var text = raw["--spell-speed=".Length..];
        if (!uint.TryParse(text, out var value) || value is < 1 or > 5000)
            throw new ArgumentException($"--spell-speed must be an integer in 1..5000: '{text}'.");
        return value;
    }

    internal static uint? ParseStat(string[] args, string name)
    {
        var switchName = $"--{name}";
        var prefix = $"{switchName}=";
        var raw = args.FirstOrDefault(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (raw is null)
        {
            if (args.Contains(switchName, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException($"{switchName} must be written as {prefix}<1..10000>.");
            return null;
        }

        var text = raw[prefix.Length..];
        if (!uint.TryParse(text, out var value) || value is < 1 or > 10_000)
            throw new ArgumentException($"{prefix}<value> must be an integer in 1..10000: '{text}'.");
        return value;
    }
}
