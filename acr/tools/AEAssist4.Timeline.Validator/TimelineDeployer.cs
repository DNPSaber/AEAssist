using System.Globalization;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Validation;

namespace AEAssist4.Timeline.Validator;

/// <summary>时间轴一键部署选项。</summary>
public sealed record TimelineDeployOptions
{
    /// <summary>可选副本轴文件路径（<c>.encounter.json</c>）。</summary>
    public string? EncounterPath { get; init; }

    /// <summary>可选职业轴文件路径（<c>.job.json</c>）。</summary>
    public string? JobPath { get; init; }

    /// <summary>目标插件 <c>Timelines/</c> 根目录（缺省时读取用户配置或自动探测）。</summary>
    public string? TimelinesDir { get; init; }

    /// <summary>可选的脚本源根目录（缺省为 <see cref="JobPath"/> 所在目录）。</summary>
    public string? ScriptsBaseDir { get; init; }

    /// <summary>目标时间轴仓库 id（<c>Timelines/&lt;repo&gt;/...</c>）；缺省写入官方 <c>_baseline</c>。</summary>
    public string? Repository { get; init; }

    /// <summary>允许把文件写进官方 <c>_baseline</c> 仓库；第三方作者应改用自己仓库的 id。</summary>
    public bool AllowBaselineDeploy { get; init; }

    /// <summary>覆盖既有文件前是否创建 <c>.bak.&lt;timestamp&gt;</c> 备份（默认 true）。</summary>
    public bool Backup { get; init; } = true;

    /// <summary>可选用户配置文件路径（缺省读取默认路径，便于测试隔离）。</summary>
    public string? CliConfigPath { get; init; }
}

/// <summary>时间轴一键部署结果。</summary>
public sealed record TimelineDeployResult
{
    /// <summary>本次写入或覆盖的目标文件列表（含副本轴、职业轴与关联脚本）。</summary>
    public IReadOnlyList<string> DeployedFiles { get; init; } = [];

    /// <summary>覆盖前生成的备份文件列表。</summary>
    public IReadOnlyList<string> BackupFiles { get; init; } = [];

    /// <summary>副本轴部署目标路径（未部署副本轴时为 null）。</summary>
    public string? EncounterTargetPath { get; init; }

    /// <summary>职业轴部署目标路径（未部署职业轴时为 null）。</summary>
    public string? JobTargetPath { get; init; }

    /// <summary>部署的关联 <c>.cs</c> 脚本目标路径列表。</summary>
    public IReadOnlyList<string> ScriptTargetPaths { get; init; } = [];
}

/// <summary>
/// 时间轴部署器：先用 <see cref="TimelineDocumentValidator"/> 校验源文档，再按宿主
/// <see cref="AEAssist4.CombatRoutine.Timeline"/> 目录规范写入 <c>Timelines/&lt;repo&gt;/encounters/</c>、
/// <c>Timelines/&lt;repo&gt;/jobs/</c> 与关联 <c>scripts[]</c>，并在覆盖前自动备份。
/// </summary>
public static class TimelineDeployer
{
    /// <summary>执行校验并部署时间轴文件到 AEAssist4 <c>Timelines/</c> 目录。</summary>
    public static TimelineDeployResult Deploy(TimelineDeployOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var hasEncounter = !string.IsNullOrWhiteSpace(options.EncounterPath);
        var hasJob = !string.IsNullOrWhiteSpace(options.JobPath);
        if (!hasEncounter && !hasJob)
            throw new ArgumentException("At least one of EncounterPath or JobPath must be provided.", nameof(options));

        var timelinesDir = ResolveTimelinesDir(options.TimelinesDir, options.CliConfigPath);
        var repositoryId = ResolveRepositoryId(options, out var repositoryError);
        if (repositoryId is null)
            throw new ArgumentException(repositoryError, nameof(options));

        var deployedFiles = new List<string>();
        var backupFiles = new List<string>();
        var scriptTargets = new List<string>();
        string? encounterTargetPath = null;
        string? jobTargetPath = null;

        string territoryFolder = "default";
        string? encSourcePath = null;
        string? encJson = null;
        string? encounterIdFromEncounter = null;
        TimelineSchedule? deployedEncounterSchedule = null;

        if (hasEncounter)
        {
            encSourcePath = Path.GetFullPath(options.EncounterPath!);
            if (!File.Exists(encSourcePath))
                throw new FileNotFoundException($"Encounter file not found: {encSourcePath}", encSourcePath);

            encJson = File.ReadAllText(encSourcePath);
            TimelineDocumentValidator.Validate(encJson, encSourcePath, requireAcrId: false);

            using var encDoc = JsonDocument.Parse(encJson);
            var root = encDoc.RootElement;

            if (TryReadTerritoryId(root, out var tid))
                territoryFolder = tid.ToString(CultureInfo.InvariantCulture);

            encounterIdFromEncounter = ReadEncounterId(root, encSourcePath, ".encounter");
            if (root.TryGetProperty("schedule", out var deployedScheduleElement))
                deployedEncounterSchedule = TimelineScheduleReader.Read(deployedScheduleElement, encSourcePath);
            var encDestDir = Path.Combine(timelinesDir, repositoryId, "encounters", territoryFolder);
            encounterTargetPath = Path.GetFullPath(Path.Combine(encDestDir, $"{encounterIdFromEncounter}.encounter.json"));
        }

        string? jobSourcePath = null;
        string? jobJson = null;
        string? jobDestDir = null;
        List<(string RelativePath, string SourcePath, string DestPath)> scriptCopies = [];

        if (hasJob)
        {
            jobSourcePath = Path.GetFullPath(options.JobPath!);
            if (!File.Exists(jobSourcePath))
                throw new FileNotFoundException($"Job file not found: {jobSourcePath}", jobSourcePath);

            jobJson = File.ReadAllText(jobSourcePath);
            using var jobDoc = JsonDocument.Parse(jobJson);
            var root = jobDoc.RootElement;

            // 只有职业轴声明的 encounterId 命中本次部署的副本轴，副本轴才是它的配套轴；
            // 配套轴已知时下传 phaseGraph 可用性，未知时交给校验器按文档内联 schedule 推断。
            var hasCompanionEncounter = deployedEncounterSchedule is not null
                && string.Equals(TryGetNonEmptyString(root, "encounterId"), encounterIdFromEncounter, StringComparison.Ordinal);
            TimelineDocumentValidator.Validate(
                root,
                jobSourcePath,
                requireAcrId: true,
                encounterHasPhaseGraph: hasCompanionEncounter ? deployedEncounterSchedule!.PhaseGraph is not null : null);

            if (territoryFolder == "default" && TryReadTerritoryId(root, out var jobTid))
                territoryFolder = jobTid.ToString(CultureInfo.InvariantCulture);

            var acrId = SanitizePathSegment(
                TryGetNonEmptyString(root, "acrId")
                ?? throw new FormatException($"{jobSourcePath}: missing required top-level 'acrId'."),
                "acrId");

            var encounterId = SanitizePathSegment(
                TryGetNonEmptyString(root, "encounterId")
                ?? encounterIdFromEncounter
                ?? TryGetNonEmptyString(root, "id")
                ?? StripCompoundExtension(jobSourcePath, ".job"),
                "encounterId");

            jobDestDir = Path.GetFullPath(Path.Combine(timelinesDir, repositoryId, "jobs", territoryFolder, acrId));
            var jobDestDirWithSep = EnsureTrailingSeparator(jobDestDir);
            jobTargetPath = Path.GetFullPath(Path.Combine(jobDestDir, $"{encounterId}.job.json"));

            var sourceScriptsBase = !string.IsNullOrWhiteSpace(options.ScriptsBaseDir)
                ? Path.GetFullPath(options.ScriptsBaseDir)
                : Path.GetDirectoryName(jobSourcePath)!;
            var sourceScriptsBaseWithSep = EnsureTrailingSeparator(sourceScriptsBase);

            // 先校验所有脚本路径和源存在性，避免部分写入后失败。
            scriptCopies = CollectScriptCopies(root, jobSourcePath, sourceScriptsBase, sourceScriptsBaseWithSep, jobDestDir, jobDestDirWithSep);
        }

        ValidateBeforeDeploy(encJson, encSourcePath, jobJson, jobSourcePath, scriptCopies);

        EnsureRepositoryManifest(timelinesDir, repositoryId);

        if (hasEncounter && encounterTargetPath is not null && encJson is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(encounterTargetPath)!);
            if (BackupIfExists(encounterTargetPath, options.Backup) is { } encBackup)
                backupFiles.Add(encBackup);
            File.WriteAllText(encounterTargetPath, encJson);
            deployedFiles.Add(encounterTargetPath);
        }

        if (hasJob && jobDestDir is not null && jobTargetPath is not null && jobJson is not null)
        {
            Directory.CreateDirectory(jobDestDir);
            if (BackupIfExists(jobTargetPath, options.Backup) is { } jobBackup)
                backupFiles.Add(jobBackup);
            File.WriteAllText(jobTargetPath, jobJson);
            deployedFiles.Add(jobTargetPath);

            foreach (var (_, srcScript, destScript) in scriptCopies)
            {
                var destParent = Path.GetDirectoryName(destScript);
                if (!string.IsNullOrEmpty(destParent))
                    Directory.CreateDirectory(destParent);

                if (BackupIfExists(destScript, options.Backup) is { } scriptBackup)
                    backupFiles.Add(scriptBackup);

                File.Copy(srcScript, destScript, overwrite: true);
                scriptTargets.Add(destScript);
                deployedFiles.Add(destScript);
            }
        }

        return new TimelineDeployResult
        {
            DeployedFiles = deployedFiles,
            BackupFiles = backupFiles,
            EncounterTargetPath = encounterTargetPath,
            JobTargetPath = jobTargetPath,
            ScriptTargetPaths = scriptTargets,
        };
    }

    // 仓库 id 缺省为官方 `_baseline`；显式指定 `_baseline` 需要 AllowBaselineDeploy（第三方作者必须用自己的仓库 id）。
    // 首次写某个仓库时补一份最小清单，宿主才会把它当仓库扫描；已存在的清单保持不动。
    private static void EnsureRepositoryManifest(string timelinesDir, string repositoryId)
    {
        var repoDir = Path.Combine(timelinesDir, repositoryId);
        var manifestPath = Path.Combine(repoDir, "timeline-repo.json");
        if (File.Exists(manifestPath))
            return;

        Directory.CreateDirectory(repoDir);
        var official = TimelineRepositoryLayout.IsBaselineRepositoryId(repositoryId);
        using var stream = File.Create(manifestPath);
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteString("schema", "aeassist4-timeline-repo-v1");
        writer.WriteString("id", repositoryId);
        writer.WriteString("displayName", official ? "AEAssist4 官方时间轴" : repositoryId);
        if (official)
        {
            writer.WriteStartObject("displayNameI18n");
            writer.WriteString(TimelineLocale.ZhCn, "AEAssist4 官方时间轴");
            writer.WriteString(TimelineLocale.En, "AEAssist4 Official Timelines");
            writer.WriteEndObject();
        }
        writer.WriteBoolean("official", official);
        writer.WriteString("version", "1.0.0");
        writer.WriteString("updatedAt", DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        writer.WriteEndObject();
    }

    private static void ValidateBeforeDeploy(
        string? encJson,
        string? encSourcePath,
        string? jobJson,
        string? jobSourcePath,
        List<(string RelativePath, string SourcePath, string DestPath)> scriptCopies)
    {
        IReadOnlyList<(string RelativePath, string Content)>? scriptOverrides = scriptCopies.Count > 0
            ? scriptCopies.Select(static s => (s.RelativePath, File.ReadAllText(s.SourcePath))).ToArray()
            : null;

        var report = TimelineValidatorRunner.Run(new ValidationRequest
        {
            EncounterPath = encSourcePath,
            JobPath = jobSourcePath,
            EncounterJson = encJson,
            JobJson = jobJson,
            Level = scriptCopies.Count > 0 ? "L1,L2,L4" : "L1,L2",
            ScriptOverrides = scriptOverrides,
        });

        ThrowIfValidationErrors(report.Findings);
    }

    private static void ThrowIfValidationErrors(IReadOnlyList<ValidationFinding> findings)
    {
        var errors = findings.Where(static f => f.Severity == ValidationSeverity.Error).ToList();
        if (errors.Count == 0)
            return;

        var msg = string.Join("; ", errors.Select(static f => $"[{f.Code}] {f.Message}"));
        throw new FormatException(msg);
    }

    private static string? ResolveRepositoryId(TimelineDeployOptions options, out string? error)
    {
        error = null;
        var repository = string.IsNullOrWhiteSpace(options.Repository)
            ? TimelineRepositoryLayout.BaselineRepositoryId
            : options.Repository.Trim();

        if (!TimelineRepositoryLayout.IsBaselineRepositoryId(repository)
            && !TimelineRepositoryLayout.TryValidateRepositoryId(repository, out error))
        {
            return null;
        }

        if (TimelineRepositoryLayout.IsBaselineRepositoryId(repository) && !options.AllowBaselineDeploy)
        {
            error = $"'{TimelineRepositoryLayout.BaselineRepositoryId}' is reserved for the official timeline repository; pass --allow-baseline for official deploys or use your own --repo <id>.";
            return null;
        }

        return repository;
    }

    private static string ResolveTimelinesDir(string? explicitDir, string? cliConfigPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        var cfg = TimelineCliConfig.Load(cliConfigPath);
        if (!string.IsNullOrWhiteSpace(cfg.TimelinesDir))
            return Path.GetFullPath(cfg.TimelinesDir);

        return Path.GetFullPath(TimelineCliConfig.DetectDefaultTimelinesDir());
    }

    private static List<(string RelativePath, string SourcePath, string DestPath)> CollectScriptCopies(
        JsonElement jobRoot,
        string jobSourcePath,
        string sourceBaseDir,
        string sourceBaseWithSep,
        string destJobDir,
        string destJobDirWithSep)
    {
        var copies = new List<(string, string, string)>();
        if (!jobRoot.TryGetProperty("scripts", out var scriptsEl) || scriptsEl.ValueKind != JsonValueKind.Array)
            return copies;

        foreach (var entry in scriptsEl.EnumerateArray())
        {
            string? rawPath = entry.ValueKind switch
            {
                JsonValueKind.String => entry.GetString(),
                JsonValueKind.Object when entry.TryGetProperty("path", out var pathEl) && pathEl.ValueKind == JsonValueKind.String => pathEl.GetString(),
                _ => throw new FormatException($"{jobSourcePath}: invalid scripts entry; expected relative .cs path string."),
            };

            if (string.IsNullOrWhiteSpace(rawPath))
                throw new FormatException($"{jobSourcePath}: script path cannot be empty.");

            if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(rawPath, out var normalized, out var reason))
                throw new FormatException($"{jobSourcePath}: invalid script path '{rawPath}': {reason}");

            var srcFull = Path.GetFullPath(Path.Combine(sourceBaseDir, normalized));
            if (!srcFull.StartsWith(sourceBaseWithSep, StringComparison.OrdinalIgnoreCase))
                throw new FormatException($"{jobSourcePath}: script path '{rawPath}' escapes source directory.");

            if (!File.Exists(srcFull))
                throw new FileNotFoundException($"Referenced timeline script not found: {srcFull}", srcFull);

            var destFull = Path.GetFullPath(Path.Combine(destJobDir, normalized));
            if (!destFull.StartsWith(destJobDirWithSep, StringComparison.OrdinalIgnoreCase))
                throw new FormatException($"{jobSourcePath}: script path '{rawPath}' escapes target job directory.");

            copies.Add((normalized, srcFull, destFull));
        }

        return copies;
    }

    private static bool TryReadTerritoryId(JsonElement root, out uint territoryId)
    {
        territoryId = 0;
        if (!root.TryGetProperty("territoryId", out var tidEl)
            || tidEl.ValueKind != JsonValueKind.Number
            || !tidEl.TryGetUInt32(out var parsed)
            || parsed == 0)
        {
            return false;
        }

        territoryId = parsed;
        return true;
    }

    private static string ReadEncounterId(JsonElement root, string sourcePath, string suffixToStrip)
    {
        var raw = TryGetNonEmptyString(root, "encounterId")
            ?? TryGetNonEmptyString(root, "id")
            ?? StripCompoundExtension(sourcePath, suffixToStrip);

        return SanitizePathSegment(raw, "encounterId");
    }

    private static string? TryGetNonEmptyString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var el) || el.ValueKind != JsonValueKind.String)
            return null;

        var s = el.GetString();
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    private static string StripCompoundExtension(string filePath, string compoundSuffix)
    {
        var name = Path.GetFileNameWithoutExtension(filePath);
        if (name.EndsWith(compoundSuffix, StringComparison.OrdinalIgnoreCase))
            name = name[..^compoundSuffix.Length];
        return name;
    }

    private static string SanitizePathSegment(string raw, string fieldName)
    {
        var trimmed = raw.Trim();
        if (trimmed.Length == 0
            || trimmed is "." or ".."
            || trimmed.Contains("..", StringComparison.Ordinal)
            || trimmed.IndexOfAny(['/', '\\', ':', '\0']) >= 0
            || trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new FormatException($"Invalid {fieldName} '{raw}': contains forbidden path characters.");
        }

        return trimmed;
    }

    private static string EnsureTrailingSeparator(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar) ? path : path + Path.DirectorySeparatorChar;

    private static string? BackupIfExists(string destPath, bool backup)
    {
        if (!backup || !File.Exists(destPath))
            return null;

        var timestamp = DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var candidate = $"{destPath}.bak.{timestamp}";
        var suffix = 1;
        while (File.Exists(candidate))
        {
            candidate = $"{destPath}.bak.{timestamp}.{suffix}";
            suffix++;
        }

        File.Copy(destPath, candidate, overwrite: false);
        return candidate;
    }
}
