using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Interface;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>单个 ACR 的离线自检结果记录。</summary>
public sealed record VerifyAcrEntryReport(
    string FolderName,
    string FolderPath,
    string? PackageId,
    string? RotationId,
    bool Passed,
    string LoadReason,
    string LoadMessage,
    string SmokeMode,
    int Casts,
    int ActionCatalogCount,
    int CommandCount,
    int MutationCount,
    int HotkeyCount,
    string? CapabilitiesExportPath,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors);

/// <summary><c>verify-acr</c> 命令的汇总自检报告。</summary>
public sealed record VerifyAcrReport(
    bool Passed,
    string AcrDirectory,
    int DurationSec,
    int TestedCount,
    int PassedCount,
    int FailedCount,
    int WarningCount,
    string Summary,
    IReadOnlyList<VerifyAcrEntryReport> Results,
    IReadOnlyList<string> Errors);

/// <summary>
/// <c>verify-acr</c> 离线自检命令：
/// 对外部或内置 ACR 目录依次执行宿主级加载与冻结校验（<see cref="RotationManager"/>）、
/// 能力清单导出校验（<see cref="AcrCapabilityExporter"/>）与无头战斗烟雾测试（<see cref="SimulatedCombatWorld"/>）。
/// </summary>
public static class VerifyAcrCommand
{
    private const ulong PlayerObjectId = 1;
    private const ulong BossObjectId = 10;
    private const uint BossMaxHp = 10_000_000;
    private const long StepMs = 100;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>执行 <c>verify-acr</c> 校验并返回退出码（0=全过，1=校验失败，2=参数错误）与结构化报告。</summary>
    public static (int ExitCode, VerifyAcrReport? Report) Run(
        string? explicitAcrDir,
        string? acrFilter = null,
        int durationSec = 30,
        string? exportCapabilitiesPath = null,
        string? jsonReportPath = null)
    {
        if (durationSec <= 0)
        {
            Console.Error.WriteLine($"error: --duration-sec must be positive (got {durationSec}).");
            return (2, null);
        }

        var resolvedAcrDir = CapabilitiesCommand.TryResolveAcrDirectory(explicitAcrDir);
        if (resolvedAcrDir is null)
        {
            Console.Error.WriteLine($"error: ACR directory not found ({explicitAcrDir ?? "Output/Release/ACR or Output/Debug/ACR"}).");
            return (2, null);
        }

        var exportIsSingleFile = !string.IsNullOrWhiteSpace(exportCapabilitiesPath)
            && exportCapabilitiesPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

        var candidateFolders = DiscoverCandidateFolders(resolvedAcrDir, acrFilter);
        if (candidateFolders.Count == 0)
        {
            var errMsg = string.IsNullOrWhiteSpace(acrFilter)
                ? $"No ACR folders found in '{resolvedAcrDir}'."
                : $"No ACR folder or rotation matching '{acrFilter}' was found in '{resolvedAcrDir}'.";
            var emptyReport = new VerifyAcrReport(
                Passed: false,
                AcrDirectory: resolvedAcrDir,
                DurationSec: durationSec,
                TestedCount: 0,
                PassedCount: 0,
                FailedCount: 1,
                WarningCount: 0,
                Summary: $"FAIL 0 ACRs tested: {errMsg}",
                Results: [],
                Errors: [errMsg]);
            WriteJsonReport(jsonReportPath, emptyReport);
            Console.Error.WriteLine($"FAIL {errMsg}");
            return (1, emptyReport);
        }

        var results = new List<VerifyAcrEntryReport>();
        var topErrors = new List<string>();
        var pendingExports = new List<(string FolderName, string? RotationId, bool MultipleInFolder, AcrCapabilityManifest Manifest)>();

        foreach (var folder in candidateFolders)
        {
            var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
            var folderFilter = string.Equals(folderName, acrFilter, StringComparison.OrdinalIgnoreCase)
                ? null
                : acrFilter;

            var folderOutcomes = VerifySingleFolder(folder, folderName, folderFilter, durationSec);
            foreach (var outcome in folderOutcomes)
            {
                results.Add(outcome.Entry);
                if (outcome.Manifest is not null)
                {
                    pendingExports.Add((
                        outcome.Entry.FolderName,
                        outcome.Entry.RotationId,
                        folderOutcomes.Count > 1,
                        outcome.Manifest));
                }
            }
        }

        if (results.Count == 0)
        {
            var errMsg = string.IsNullOrWhiteSpace(acrFilter)
                ? $"No valid ACR rotations matched in '{resolvedAcrDir}'."
                : $"No ACR folder or rotation matching '{acrFilter}' was found in '{resolvedAcrDir}'.";
            topErrors.Add(errMsg);
        }

        if (exportIsSingleFile && results.Count > 1)
        {
            Console.Error.WriteLine($"error: --export-capabilities '{exportCapabilitiesPath}' is a single .json file, but {results.Count} ACR rotations matched. Pass --acr <folder|id> or specify an output directory.");
            return (2, null);
        }

        if (!string.IsNullOrWhiteSpace(exportCapabilitiesPath) && pendingExports.Count > 0)
        {
            var exportMap = WriteCapabilitiesExports(exportCapabilitiesPath, exportIsSingleFile, pendingExports);
            for (var i = 0; i < results.Count; i++)
            {
                var entry = results[i];
                var exportKey = (entry.FolderName, entry.RotationId);
                if (exportMap.TryGetValue(exportKey, out var writtenPath))
                    results[i] = entry with { CapabilitiesExportPath = writtenPath };
            }
        }

        var passedCount = results.Count(static r => r.Passed);
        var failedCount = results.Count - passedCount + topErrors.Count;
        var warningCount = results.Sum(static r => r.Warnings.Count);
        var allPassed = results.Count >= 1 && failedCount == 0;
        var summary = $"{(allPassed ? "OK  " : "FAIL")} {passedCount}/{results.Count} ACR(s) passed, {failedCount} failed, {warningCount} warning(s)";

        var report = new VerifyAcrReport(
            Passed: allPassed,
            AcrDirectory: resolvedAcrDir,
            DurationSec: durationSec,
            TestedCount: results.Count,
            PassedCount: passedCount,
            FailedCount: failedCount,
            WarningCount: warningCount,
            Summary: summary,
            Results: results,
            Errors: topErrors);

        WriteJsonReport(jsonReportPath, report);
        return (allPassed ? 0 : 1, report);
    }

    private static List<string> DiscoverCandidateFolders(string acrDir, string? acrFilter)
    {
        var selfName = Path.GetFileName(Path.TrimEndingDirectorySeparator(acrDir));
        var isSingleFolder = File.Exists(Path.Combine(acrDir, selfName + ".dll"));

        if (isSingleFolder)
        {
            if (string.IsNullOrWhiteSpace(acrFilter)
                || string.Equals(selfName, acrFilter, StringComparison.OrdinalIgnoreCase))
            {
                return [acrDir];
            }

            // --acr 可能是 rotationId，仍交给单目录加载后按 rotationId 过滤。
            return [acrDir];
        }

        var subdirs = Directory.EnumerateDirectories(acrDir)
            .OrderBy(static d => d, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (!string.IsNullOrWhiteSpace(acrFilter))
        {
            var exactFolder = subdirs.FirstOrDefault(d =>
                string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(d)), acrFilter, StringComparison.OrdinalIgnoreCase));
            if (exactFolder is not null)
                return [exactFolder];
        }

        return subdirs;
    }

    private static List<(VerifyAcrEntryReport Entry, AcrCapabilityManifest? Manifest)> VerifySingleFolder(
        string folderPath,
        string folderName,
        string? rotationFilter,
        int durationSec)
    {
        // 先尝试通过 CapabilitiesCommand 解析能力清单与主职业（若加载失败则继续交给 RotationManager 产出结构化失败原因）。
        IReadOnlyList<ExportedAcrPackage>? inspected = null;
        Exception? inspectFailure = null;
        try
        {
            inspected = CapabilitiesCommand.ExportFromAcrDirectory(folderPath, rotationFilter);
        }
        catch (Exception ex)
        {
            inspectFailure = ex;
        }

        if (inspected is not null && inspected.Count == 0 && !string.IsNullOrWhiteSpace(rotationFilter))
            return [];

        var primaryCandidate = inspected is { Count: > 0 } ? inspected[0] : null;
        var targetJob = primaryCandidate?.PrimaryJob ?? JobId.Bard;
        var targetLevel = primaryCandidate is not null
            ? (byte)Math.Clamp(primaryCandidate.Info.MaxLevel, 1, 100)
            : (byte)100;

        var tempConfigDir = Path.Combine(Path.GetTempPath(), "ae-verify-acr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempConfigDir);

        try
        {
            var jobDefinition = JobCatalog.For(targetJob);
            var smokeMode = jobDefinition is not null ? "simulation" : "contract-only";

            var world = new SimulatedCombatWorld();
            var role = InferJobRole(targetJob);
            world.SetPlayer(SimulatedPlayer.Default with { Job = targetJob, Level = targetLevel, Role = role });
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress, IsHighEndDuty = false });

            if (jobDefinition is not null)
            {
                world.DeclareRange(jobDefinition.World.ActionsForLevel(targetLevel));
                world.SetGauge(jobDefinition.World.CreateGaugeModel().GetPayload());
            }

            var boss = CreateTargetDummy(targetJob);
            var party = BuildParty(targetJob, role);
            world.SetParty(party);
            world.SetEntities(BuildWorldEntities(world.Player, boss, party));
            world.SetCurrentTarget(BossObjectId);
            world.SetUserTargetObservation(TargetObservationOrigin.User, BossObjectId, CombatEntityCategory.Hostile);

            var recordingLog = new RecordingPluginLog();
            var innerHost = new MockDalamudHost(world, tempConfigDir);
            var host = new VerifyDalamudHost(innerHost, recordingLog.Log);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);

            using var core = CoreEntry.Initialize(services, overrides =>
            {
                overrides.AddSingleton(world);
                SimulatorEnvironment.Apply(overrides, world);
                overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
            });

            var config = App.Resolve<Configuration>();
            config.Probe.Enabled = false;

            var acrRoot = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folderPath)) ?? folderPath;
            var manager = App.Resolve<RotationManager>();
            // 先消耗首帧 CombatRoutineFrameCoordinator 的自动 ReloadAll，避免后续仿真首帧把目标目录全量重载成新会话。
            var warmupAcrDir = Path.Combine(tempConfigDir, "empty-acr");
            Directory.CreateDirectory(warmupAcrDir);
            manager.SetAcrRootDirectory(warmupAcrDir);
            host.MockFramework.TriggerFrame();

            manager.SetAcrRootDirectory(acrRoot);
            manager.ReloadAll([folderPath]);

            var snapshot = manager.Snapshot;
            var failedRecord = snapshot.Records.LastOrDefault(r =>
                string.Equals(r.FolderName, folderName, StringComparison.OrdinalIgnoreCase)
                && r.State == RotationLoadState.Failed);

            if (failedRecord is not null)
            {
                var message = inspectFailure is not null && failedRecord.Reason == PackageResultReason.PrepareFailed
                    ? $"{failedRecord.Message} ({inspectFailure.GetType().Name}: {inspectFailure.Message})"
                    : failedRecord.Message;
                return
                [
                    (new VerifyAcrEntryReport(
                        FolderName: folderName,
                        FolderPath: folderPath,
                        PackageId: primaryCandidate?.Identity.PackageId.Value,
                        RotationId: primaryCandidate?.Identity.RotationId.Value,
                        Passed: false,
                        LoadReason: failedRecord.Reason.ToString(),
                        LoadMessage: message,
                        SmokeMode: "skipped",
                        Casts: 0,
                        ActionCatalogCount: primaryCandidate?.Manifest.ActionKeys.Count ?? 0,
                        CommandCount: primaryCandidate?.Manifest.CommandNames.Count ?? 0,
                        MutationCount: primaryCandidate?.Manifest.MutationKeys.Count ?? 0,
                        HotkeyCount: primaryCandidate?.Manifest.HotkeyKeys.Count ?? 0,
                        CapabilitiesExportPath: null,
                        Warnings: [],
                        Errors: [$"{failedRecord.Reason}: {message}"]), null)
                ];
            }

            var loadedRotations = snapshot.LoadedRotations
                .Where(r => string.Equals(r.FolderName, folderName, StringComparison.OrdinalIgnoreCase)
                            && (rotationFilter is null || string.Equals(r.Identity.RotationId.Value, rotationFilter, StringComparison.OrdinalIgnoreCase)))
                .ToArray();

            if (loadedRotations.Length == 0)
            {
                if (!string.IsNullOrWhiteSpace(rotationFilter))
                    return [];

                return
                [
                    (new VerifyAcrEntryReport(
                        FolderName: folderName,
                        FolderPath: folderPath,
                        PackageId: null,
                        RotationId: null,
                        Passed: false,
                        LoadReason: PackageResultReason.InvalidEntry.ToString(),
                        LoadMessage: "No rotation was loaded from folder.",
                        SmokeMode: "skipped",
                        Casts: 0,
                        ActionCatalogCount: 0,
                        CommandCount: 0,
                        MutationCount: 0,
                        HotkeyCount: 0,
                        CapabilitiesExportPath: null,
                        Warnings: [],
                        Errors: ["No rotation was loaded from folder."]), null)
                ];
            }

            var combat = App.Resolve<ICombatRoutineService>();
            var uiService = App.Resolve<IRotationUiService>();
            var dispatcher = App.Resolve<IBindingDispatcher>();

            var outcomes = new List<(VerifyAcrEntryReport, AcrCapabilityManifest?)>(loadedRotations.Length);
            foreach (var loaded in loadedRotations)
            {
                var exportedPkg = inspected?.FirstOrDefault(p =>
                    string.Equals(p.Info.RotationId.Value, loaded.Identity.RotationId.Value, StringComparison.Ordinal));
                var manifest = exportedPkg?.Manifest;

                var warnings = new List<string>();
                var errors = new List<string>();

                var actionCount = manifest?.ActionKeys.Count ?? loaded.Rotation.ActionCatalog.Entries.Count;
                var commandCount = manifest?.CommandNames.Count ?? loaded.Rotation.NamedCommands.Count;
                var mutationCount = manifest?.MutationKeys.Count ?? 0;
                var hotkeyCount = manifest?.HotkeyKeys.Count ?? 0;

                var hasStandardCommands = (manifest?.CommandNames ?? loaded.Rotation.NamedCommands.Select(static c => c.Name))
                    .Any(static c => c.StartsWith("mit.", StringComparison.Ordinal) || c.StartsWith("util.", StringComparison.Ordinal));
                if (!hasStandardCommands)
                    warnings.Add("No standardized 'mit.*' or 'util.*' commands declared; timelines cannot trigger mitigation/utility automatically.");

                // 切换玩家职业与动作表以匹配当前 rotation（若同目录存在多个不同职业的 rotation）。
                var rotJob = loaded.SupportedJobs.Count > 0 ? loaded.SupportedJobs[0] : JobId.Bard;
                var rotLevel = (byte)Math.Clamp(loaded.MaxLevel, 1, 100);
                var rotRole = InferJobRole(rotJob);
                var rotDefinition = JobCatalog.For(rotJob);
                var rotSmokeMode = rotDefinition is not null ? "simulation" : "contract-only";
                world.Reset();
                world.SetPlayer(SimulatedPlayer.Default with { Job = rotJob, Level = rotLevel, Role = rotRole });
                world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress, IsHighEndDuty = false });
                if (rotDefinition is not null)
                {
                    world.DeclareRange(rotDefinition.World.ActionsForLevel(rotLevel));
                    world.SetGauge(rotDefinition.World.CreateGaugeModel().GetPayload());
                }
                else
                {
                    DeclareSyntheticCatalogActions(world, loaded.Rotation.ActionCatalog);
                }

                var rotParty = BuildParty(rotJob, rotRole);
                world.SetParty(rotParty);
                world.SetEntities(BuildWorldEntities(world.Player, CreateTargetDummy(rotJob), rotParty));
                world.SetCurrentTarget(BossObjectId);
                world.SetUserTargetObservation(TargetObservationOrigin.User, BossObjectId, CombatEntityCategory.Hostile);

                if (!manager.SelectRotationByKey(loaded.Key))
                {
                    errors.Add($"SelectRotationByKey('{loaded.Key}') failed ({loaded.Rotation.FaultDetail ?? "OnEnter fault or job/level mismatch"}).");
                }
                else
                {
                    if (uiService.Current is null)
                        errors.Add("IRotationUiService.Current remained null after selecting rotation.");

                    combat.IsEnabled = true;
                    combat.IsBurstEnabled = true;
                    combat.IsAoeEnabled = true;

                    var commandsTested = false;
                    var totalMs = durationSec * 1000L;
                    for (long elapsed = 0; elapsed <= totalMs; elapsed += StepMs)
                    {
                        world.Advance(StepMs);
                        host.MockFramework.TriggerFrame();

                        if (loaded.Rotation.Faulted)
                        {
                            errors.Add($"SettingFault detected during simulation at {elapsed}ms: {loaded.Rotation.FaultDetail ?? "SettingAccessException"}");
                            break;
                        }

                        if (manager.Snapshot.CurrentRotation is null)
                        {
                            errors.Add($"Rotation '{loaded.Key}' was unexpectedly deselected at {elapsed}ms.");
                            break;
                        }

                        // 在首秒过后触发一次所有声明的命名命令，验证命令绑定查找与回调执行无异常或 SettingFault。
                        if (!commandsTested && elapsed >= 1000)
                        {
                            commandsTested = true;
                            foreach (var cmd in loaded.Rotation.NamedCommands)
                            {
                                var dispatchResult = dispatcher.Dispatch(new Binding(BindingKind.Command, cmd.Name), loaded.SessionKey, "verify-acr");
                                if (dispatchResult.Outcome == BindingDispatchOutcome.Unavailable)
                                    errors.Add($"Command '{cmd.Name}' binding was unavailable during dispatch.");
                            }

                            if (loaded.Rotation.Faulted)
                            {
                                errors.Add($"SettingFault detected after command dispatch: {loaded.Rotation.FaultDetail ?? "SettingAccessException"}");
                                break;
                            }
                        }
                    }
                }

                // 校验整个会话期间没有任何隔离的未处理回调异常或设置访问故障日志。
                foreach (var msg in recordingLog.Messages)
                {
                    if (msg.Contains("ACR callback ", StringComparison.Ordinal) && msg.Contains(" faulted;", StringComparison.Ordinal))
                        errors.Add($"Unhandled callback exception: {msg}");
                    else if (msg.Contains("failed to read a setting", StringComparison.OrdinalIgnoreCase))
                        errors.Add($"SettingFault logged: {msg}");
                }

                var casts = world.UseLog.Count;
                var passed = errors.Count == 0;
                var loadReason = loaded.Rotation.Faulted
                    ? PackageResultReason.SettingFault.ToString()
                    : PackageResultReason.None.ToString();
                var loadMsg = passed
                    ? $"loaded & verified ({rotSmokeMode}, casts={casts})"
                    : errors[0];

                outcomes.Add((new VerifyAcrEntryReport(
                    FolderName: folderName,
                    FolderPath: folderPath,
                    PackageId: loaded.Identity.PackageId.Value,
                    RotationId: loaded.Identity.RotationId.Value,
                    Passed: passed,
                    LoadReason: loadReason,
                    LoadMessage: loadMsg,
                    SmokeMode: rotSmokeMode,
                    Casts: casts,
                    ActionCatalogCount: actionCount,
                    CommandCount: commandCount,
                    MutationCount: mutationCount,
                    HotkeyCount: hotkeyCount,
                    CapabilitiesExportPath: null,
                    Warnings: warnings,
                    Errors: errors), passed ? manifest : null));
            }

            return outcomes;
        }
        finally
        {
            if (Directory.Exists(tempConfigDir))
            {
                try { Directory.Delete(tempConfigDir, recursive: true); }
                catch { /* ignore temp cleanup failure */ }
            }
        }
    }

    private static Dictionary<(string FolderName, string? RotationId), string> WriteCapabilitiesExports(
        string exportPath,
        bool isSingleFile,
        List<(string FolderName, string? RotationId, bool MultipleInFolder, AcrCapabilityManifest Manifest)> items)
    {
        var written = new Dictionary<(string, string?), string>();

        if (isSingleFile)
        {
            var full = Path.GetFullPath(exportPath);
            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(full, CapabilitiesCommand.SerializeManifest(items[0].Manifest));
            written[(items[0].FolderName, items[0].RotationId)] = full;
            return written;
        }

        var fullDir = Path.GetFullPath(exportPath);
        Directory.CreateDirectory(fullDir);
        foreach (var item in items)
        {
            var fileName = item.MultipleInFolder && !string.IsNullOrWhiteSpace(item.RotationId)
                ? $"{item.FolderName}.{item.RotationId}.capabilities.json"
                : $"{item.FolderName}.capabilities.json";
            var path = Path.Combine(fullDir, fileName);
            File.WriteAllText(path, CapabilitiesCommand.SerializeManifest(item.Manifest));
            written[(item.FolderName, item.RotationId)] = path;
        }

        return written;
    }

    private static void DeclareSyntheticCatalogActions(SimulatedCombatWorld world, ActionCatalog catalog)
    {
        var seenIds = new HashSet<uint>();
        foreach (var entry in catalog.Entries)
        {
            if (entry.CanonicalId == 0 || entry.Kind is ActionKind.Virtual or ActionKind.Item or ActionKind.Potion)
                continue;
            if (!seenIds.Add(entry.CanonicalId))
                continue;

            var spec = entry.Kind == ActionKind.Gcd
                ? SimulatedActionSpec.Gcd(entry.CanonicalId) with { Level = 1, Potency = 100 }
                : SimulatedActionSpec.Ogcd(entry.CanonicalId) with { Level = 1 };
            world.Declare(spec);
        }
    }

    private static SimEntity CreateTargetDummy(JobId job) =>
        new(new EntitySnapshot(
            BossObjectId,
            19287u,
            CombatEntityCategory.Hostile,
            new Vector3(0, 0, 2.5f),
            1f,
            0f,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: BossMaxHp,
            MaxHp: BossMaxHp,
            CurrentMp: null,
            MaxMp: null,
            CurrentTargetObjectId: PlayerObjectId,
            IsDummy: true)
        {
            IsBoss = true,
        }, $"Target Dummy ({job})");

    private static PartyMemberSnapshot[] BuildParty(JobId playerJob, JobRole playerRole) =>
    [
        new(1, PlayerObjectId, playerJob, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            Role = playerRole,
            PositionYalms = Vector3.Zero,
            IsTargetable = true,
        },
        new(2, 2, JobId.Warrior, 100, 85_000, 100_000, 10_000, 10_000, false)
        {
            Role = JobRole.Tank,
            PositionYalms = new Vector3(2f, 0, 0),
            IsTargetable = true,
        },
        new(3, 3, JobId.WhiteMage, 100, 95_000, 100_000, 10_000, 10_000, false)
        {
            Role = JobRole.Healer,
            PositionYalms = new Vector3(-2f, 0, 0),
            IsTargetable = true,
        },
    ];

    private static SimEntity[] BuildWorldEntities(
        SimulatedPlayer player,
        SimEntity boss,
        PartyMemberSnapshot[] party)
    {
        var list = new List<SimEntity>(4)
        {
            new(new EntitySnapshot(
                player.ObjectId,
                (uint)player.Job,
                CombatEntityCategory.PartyMember,
                Vector3.Zero,
                0.5f,
                0f,
                false,
                false,
                null,
                null,
                true,
                false,
                false,
                true,
                100_000,
                100_000,
                10_000,
                10_000,
                BossObjectId), player.Name),
            boss,
        };

        foreach (var member in party)
        {
            if (member.ObjectId == player.ObjectId)
                continue;
            list.Add(new SimEntity(new EntitySnapshot(
                member.ObjectId,
                (uint)(member.JobId ?? JobId.Paladin),
                CombatEntityCategory.PartyMember,
                member.PositionYalms ?? Vector3.Zero,
                0.5f,
                0f,
                false,
                false,
                null,
                null,
                true,
                false,
                false,
                true,
                member.CurrentHp,
                member.MaxHp,
                member.CurrentMp,
                member.MaxMp,
                BossObjectId), $"Ally-{member.Slot}"));
        }

        return list.ToArray();
    }

    private static JobRole InferJobRole(JobId job)
    {
        var role = JobRoleFacts.RoleOf(job);
        return role == JobRole.None ? JobRole.MeleeDps : role;
    }

    private static void WriteJsonReport(string? jsonPath, VerifyAcrReport report)
    {
        if (string.IsNullOrWhiteSpace(jsonPath))
            return;

        var full = Path.GetFullPath(jsonPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(full, JsonSerializer.Serialize(report, JsonOptions));
    }

    private sealed class VerifyDalamudHost(MockDalamudHost inner, IPluginLog log) : IDalamudHost
    {
        public IDalamudPluginInterface PluginInterface => inner.PluginInterface;
        public IUiBuilder UiBuilder => inner.UiBuilder;
        public ICommandManager CommandManager => inner.CommandManager;
        public IFramework Framework => inner.Framework;
        public IClientState ClientState => inner.ClientState;
        public IPlayerState PlayerState => inner.PlayerState;
        public IDataManager DataManager => inner.DataManager;
        public ITextureProvider TextureProvider => inner.TextureProvider;
        public IPluginLog Log => log;
        public IObjectTable ObjectTable => inner.ObjectTable;
        public IPartyList PartyList => inner.PartyList;
        public ITargetManager TargetManager => inner.TargetManager;
        public ICondition Condition => inner.Condition;
        public IJobGauges JobGauges => inner.JobGauges;
        public IChatGui ChatGui => inner.ChatGui;
        public IToastGui ToastGui => inner.ToastGui;
        public IBuddyList BuddyList => inner.BuddyList;
        public IKeyState KeyState => inner.KeyState;
        public IGameInteropProvider GameInteropProvider => inner.GameInteropProvider;
        public ISigScanner SigScanner => inner.SigScanner;
        public IDutyState DutyState => inner.DutyState;
        public IDtrBar DtrBar => inner.DtrBar;
        public IGameConfig GameConfig => inner.GameConfig;
        public MockFramework MockFramework => inner.MockFramework;
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> EmptyKeys = [];

        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: EmptyKeys, Control: false, Shift: false, Alt: false);
    }
}
