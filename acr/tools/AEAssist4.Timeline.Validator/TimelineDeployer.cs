using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Studio;
using AEAssist4.Timeline.Validator.Validation;

namespace AEAssist4.Timeline.Validator;

/// <summary>时间轴一键部署选项。</summary>
public sealed record TimelineDeployOptions
{
    /// <summary>可选副本轴文件路径（<c>encounter.json</c> 或 <c>*.encounter.json</c>）。</summary>
    public string? EncounterPath { get; init; }

    /// <summary>可选职业轴文件路径（<c>.job.json</c>）。</summary>
    public string? JobPath { get; init; }

    /// <summary>目标用户可写 <c>Packs/</c> 根目录（缺省时读取用户配置或自动探测）。</summary>
    public string? PacksDir { get; init; }

    /// <summary>可选的脚本源根目录（缺省为 <see cref="JobPath"/> 所在目录）。</summary>
    public string? ScriptsBaseDir { get; init; }

    /// <summary>目标受管内容包 id（必填且不得为保留名 <c>local</c> 或只读 <c>_official</c>）。</summary>
    public string? PackId { get; init; }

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
/// 时间轴部署器：先用 <see cref="TimelineDocumentValidator"/> 校验源文档，再按 Pack v2
/// 内容包目录规范写入 <c>Packs/&lt;packId&gt;/duties/&lt;dutyKey&gt;/timeline/encounter.json</c>、
/// <c>Packs/&lt;packId&gt;/duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;/&lt;dutyKey&gt;.job.json</c> 与扁平 <c>P*.cs</c>，并在覆盖前自动备份。
/// 官方包 <c>_official</c> 只读，部署只写用户可写 <c>Packs/</c> 根，永不创建 <c>timeline-repo.json</c>。
/// </summary>
public static class TimelineDeployer
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions FlatJobWriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>执行校验并部署时间轴文件到 AEAssist4 用户 <c>Packs/&lt;packId&gt;/duties/&lt;dutyKey&gt;/timeline/</c> 目录。</summary>
    public static TimelineDeployResult Deploy(TimelineDeployOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var hasEncounter = !string.IsNullOrWhiteSpace(options.EncounterPath);
        var hasJob = !string.IsNullOrWhiteSpace(options.JobPath);
        if (!hasEncounter && !hasJob)
            throw new ArgumentException("At least one of EncounterPath or JobPath must be provided.", nameof(options));

        var packsDir = ResolvePacksDir(options.PacksDir, options.CliConfigPath);
        var packId = ResolvePackId(options, out var packError);
        if (packId is null)
            throw new ArgumentException(packError, nameof(options));

        var deployedFiles = new List<string>();
        var backupFiles = new List<string>();
        var scriptTargets = new List<string>();
        string? encounterTargetPath = null;
        string? jobTargetPath = null;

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

            encounterIdFromEncounter = ReadEncounterId(root, encSourcePath);
            var encDutyKey = encounterIdFromEncounter.ToLowerInvariant();
            if (root.TryGetProperty("schedule", out var deployedScheduleElement))
                deployedEncounterSchedule = TimelineScheduleReader.Read(deployedScheduleElement, encSourcePath);

            encounterTargetPath = Path.GetFullPath(StudioPackLayout.GetDutyEncounterPath(packsDir, packId, encDutyKey));
        }

        string? jobSourcePath = null;
        string? jobJson = null;
        string? deployedJobJson = null;
        string? jobDestDir = null;
        List<ScriptCopy> scriptCopies = [];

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
                && string.Equals(TryGetNonEmptyString(root, "encounterId"), encounterIdFromEncounter, StringComparison.OrdinalIgnoreCase);
            TimelineDocumentValidator.Validate(
                root,
                jobSourcePath,
                requireAcrId: true,
                encounterHasPhaseGraph: hasCompanionEncounter ? deployedEncounterSchedule!.PhaseGraph is not null : null);

            var acrId = SanitizePathSegment(
                TryGetNonEmptyString(root, "acrId")
                ?? throw new FormatException($"{jobSourcePath}: missing required top-level 'acrId'."),
                "acrId");

            var rawEncounterId = TryGetNonEmptyString(root, "encounterId")
                ?? encounterIdFromEncounter
                ?? TryGetNonEmptyString(root, "id")
                ?? StripCompoundExtension(jobSourcePath, ".job");
            var dutyKey = SanitizePathSegment(rawEncounterId, "encounterId").ToLowerInvariant();

            jobDestDir = Path.GetFullPath(StudioPackLayout.GetDutyJobDirectory(packsDir, packId, dutyKey, acrId));
            var jobDestDirWithSep = EnsureTrailingSeparator(jobDestDir);
            jobTargetPath = Path.GetFullPath(StudioPackLayout.GetDutyJobPath(packsDir, packId, dutyKey, acrId));

            var sourceScriptsBase = !string.IsNullOrWhiteSpace(options.ScriptsBaseDir)
                ? Path.GetFullPath(options.ScriptsBaseDir)
                : Path.GetDirectoryName(jobSourcePath)!;
            var sourceScriptsBaseWithSep = EnsureTrailingSeparator(sourceScriptsBase);

            // 先校验所有脚本路径和源存在性，并将 legacy scripts/<slug>/... 拍平到 <jobDestDir>/<fileName>.cs。
            scriptCopies = CollectScriptCopies(root, jobSourcePath, sourceScriptsBase, sourceScriptsBaseWithSep, jobDestDir, jobDestDirWithSep);
            deployedJobJson = RewriteScriptsIfFlattened(jobJson, scriptCopies);
        }

        ValidateBeforeDeploy(encJson, encSourcePath, deployedJobJson, jobSourcePath, scriptCopies);

        if (hasEncounter && encounterTargetPath is not null && encJson is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(encounterTargetPath)!);
            if (BackupIfExists(encounterTargetPath, options.Backup) is { } encBackup)
                backupFiles.Add(encBackup);
            File.WriteAllText(encounterTargetPath, encJson, Utf8NoBom);
            deployedFiles.Add(encounterTargetPath);
        }

        if (hasJob && jobDestDir is not null && jobTargetPath is not null && deployedJobJson is not null)
        {
            Directory.CreateDirectory(jobDestDir);
            if (BackupIfExists(jobTargetPath, options.Backup) is { } jobBackup)
                backupFiles.Add(jobBackup);
            File.WriteAllText(jobTargetPath, deployedJobJson, Utf8NoBom);
            deployedFiles.Add(jobTargetPath);

            foreach (var copy in scriptCopies)
            {
                var destParent = Path.GetDirectoryName(copy.DestPath);
                if (!string.IsNullOrEmpty(destParent))
                    Directory.CreateDirectory(destParent);

                if (BackupIfExists(copy.DestPath, options.Backup) is { } scriptBackup)
                    backupFiles.Add(scriptBackup);

                File.Copy(copy.SourcePath, copy.DestPath, overwrite: true);
                scriptTargets.Add(copy.DestPath);
                deployedFiles.Add(copy.DestPath);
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

    private sealed record ScriptCopy(string OriginalRelativePath, string DeployedRelativePath, string SourcePath, string DestPath);

    private static string RewriteScriptsIfFlattened(string originalJobJson, List<ScriptCopy> scriptCopies)
    {
        if (scriptCopies.Count == 0 || scriptCopies.All(static c => string.Equals(c.OriginalRelativePath, c.DeployedRelativePath, StringComparison.Ordinal)))
            return originalJobJson;

        var parsed = JsonNode.Parse(originalJobJson) as JsonObject
            ?? throw new FormatException("Job timeline JSON root must be an object.");
        var flatArray = new JsonArray();
        foreach (var copy in scriptCopies)
            flatArray.Add(copy.DeployedRelativePath);
        parsed["scripts"] = flatArray;

        return parsed.ToJsonString(FlatJobWriteOptions).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    private static void ValidateBeforeDeploy(
        string? encJson,
        string? encSourcePath,
        string? jobJson,
        string? jobSourcePath,
        List<ScriptCopy> scriptCopies)
    {
        IReadOnlyList<(string RelativePath, string Content)>? scriptOverrides = scriptCopies.Count > 0
            ? scriptCopies.Select(static s => (s.DeployedRelativePath, File.ReadAllText(s.SourcePath))).ToArray()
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

    private static string? ResolvePackId(TimelineDeployOptions options, out string? error)
    {
        if (string.IsNullOrWhiteSpace(options.PackId))
        {
            error = "Explicit non-reserved --pack-id is required (cannot default to 'local' or '_official').";
            return null;
        }

        var packId = options.PackId.Trim();
        return StudioPackLayout.TryValidateUserPackId(packId, out error) ? packId : null;
    }

    private static string ResolvePacksDir(string? explicitDir, string? cliConfigPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        var cfg = TimelineCliConfig.Load(cliConfigPath);
        if (!string.IsNullOrWhiteSpace(cfg.PacksDir))
            return Path.GetFullPath(cfg.PacksDir);

        return Path.GetFullPath(TimelineCliConfig.DetectDefaultPacksDir());
    }

    private static List<ScriptCopy> CollectScriptCopies(
        JsonElement jobRoot,
        string jobSourcePath,
        string sourceBaseDir,
        string sourceBaseWithSep,
        string destJobDir,
        string destJobDirWithSep)
    {
        var copies = new List<ScriptCopy>();
        if (!jobRoot.TryGetProperty("scripts", out var scriptsEl) || scriptsEl.ValueKind != JsonValueKind.Array)
            return copies;

        var seenFlatNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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

            // Pack v2 职业脚本平铺到 <jobDestDir>/<fileName>.cs。
            var flatName = Path.GetFileName(normalized);
            if (!seenFlatNames.Add(flatName))
                throw new FormatException($"{jobSourcePath}: duplicate flattened script filename '{flatName}' from '{rawPath}'.");

            var destFull = Path.GetFullPath(Path.Combine(destJobDir, flatName));
            if (!destFull.StartsWith(destJobDirWithSep, StringComparison.OrdinalIgnoreCase))
                throw new FormatException($"{jobSourcePath}: script path '{rawPath}' escapes target job directory.");

            copies.Add(new ScriptCopy(normalized, flatName, srcFull, destFull));
        }

        return copies;
    }

    private static string ReadEncounterId(JsonElement root, string sourcePath)
    {
        var raw = TryGetNonEmptyString(root, "encounterId")
            ?? TryGetNonEmptyString(root, "id")
            ?? StudioPackLayout.InferEncounterIdFromPath(sourcePath);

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
