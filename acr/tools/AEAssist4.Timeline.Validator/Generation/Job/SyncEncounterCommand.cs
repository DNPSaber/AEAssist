using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Validation;

namespace AEAssist4.Timeline.Validator.Generation.Job;

/// <summary>
/// <c>sync-encounter</c> 命令实现：先对副本轴跑 L1+L2，再按 <c>encounterId</c> 发现匹配的 <c>.job.json</c>，
/// 在内存中修补 <c>encounterHash</c> 并执行 L1+L2+L3 校验；仅全部无误且非 <c>--dry-run</c> 时回写磁盘，
/// 任何 L1–L3 错误均归类为 <see cref="SyncJobOutcome.Broken"/> 并绝对保留原磁盘文件。
/// </summary>
public static class SyncEncounterCommand
{
    private static readonly JsonSerializerOptions PatchedJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>执行一次 <c>sync-encounter</c> 同步并返回退出码（0/1/2）与结构化报告。</summary>
    public static (int ExitCode, SyncEncounterReport? Report) Run(SyncEncounterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.EncounterPath))
            throw new ArgumentException("EncounterPath is required.", nameof(options));

        var fullEncounterPath = Path.GetFullPath(options.EncounterPath);
        if (!File.Exists(fullEncounterPath))
            throw new FileNotFoundException($"Encounter file not found: {fullEncounterPath}", fullEncounterPath);

        string? explicitJobsDir = null;
        if (!string.IsNullOrWhiteSpace(options.JobsDirectory))
        {
            explicitJobsDir = Path.GetFullPath(options.JobsDirectory);
            if (!Directory.Exists(explicitJobsDir))
                throw new DirectoryNotFoundException($"Jobs directory not found: {explicitJobsDir}");
        }

        var encounterJson = File.ReadAllText(fullEncounterPath, Encoding.UTF8);

        // 1. 先对副本轴跑 L1+L2；非法时直接退出 1，绝不触碰任何 .job.json。
        var encValidation = TimelineValidatorRunner.Run(new ValidationRequest
        {
            EncounterPath = fullEncounterPath,
            EncounterJson = encounterJson,
            Level = "L1,L2",
        });

        var encFindings = encValidation.Findings
            .Select(static f => new SyncEncounterFinding(
                f.Level.ToString(),
                f.Severity.ToString().ToLowerInvariant(),
                f.Code,
                f.Message,
                f.Location))
            .ToArray();

        if (!encValidation.Passed)
        {
            var invalidReport = new SyncEncounterReport
            {
                EncounterPath = fullEncounterPath,
                EncounterId = TryReadTopLevelString(encounterJson, "id"),
                EncounterValid = false,
                DryRun = options.DryRun,
                EncounterDiagnostics = encFindings,
                Summary = $"FAIL encounter L1+L2 failed ({encFindings.Length} diagnostics); no .job.json files touched.",
            };
            WriteOptionalReport(options.JsonReportPath, invalidReport);
            return (1, invalidReport);
        }

        string encounterId;
        string newHash;
        using (var encDoc = JsonDocument.Parse(encounterJson))
        {
            var root = encDoc.RootElement;
            encounterId = root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                ? idEl.GetString() ?? string.Empty
                : string.Empty;

            if (string.IsNullOrWhiteSpace(encounterId) || !root.TryGetProperty("schedule", out var scheduleEl))
            {
                var missingMeta = new SyncEncounterReport
                {
                    EncounterPath = fullEncounterPath,
                    EncounterId = string.IsNullOrWhiteSpace(encounterId) ? null : encounterId,
                    EncounterValid = false,
                    DryRun = options.DryRun,
                    EncounterDiagnostics =
                    [
                        new SyncEncounterFinding(
                            "L1",
                            "error",
                            "L1-ENCOUNTER-SCHEMA",
                            "Encounter document is missing top-level 'id' or 'schedule'.",
                            fullEncounterPath),
                    ],
                    Summary = "FAIL encounter missing 'id' or 'schedule'; no .job.json files touched.",
                };
                WriteOptionalReport(options.JsonReportPath, missingMeta);
                return (1, missingMeta);
            }

            var schedule = TimelineScheduleReader.Read(scheduleEl, fullEncounterPath);
            newHash = TimelineScheduleHash.Of(schedule);
        }

        // 2. 发现匹配 encounterId 的 .job.json 文件（排除 *.bak*）。
        var jobsScanDir = explicitJobsDir ?? DiscoverRepoJobsDirectory(fullEncounterPath);
        var candidateJobFiles = jobsScanDir is not null && Directory.Exists(jobsScanDir)
            ? DiscoverMatchingJobFiles(jobsScanDir, encounterId)
            : [];

        // 3. 对每个匹配的 .job.json 在内存修补 encounterHash 并跑 L1+L2+L3。
        var jobResults = new List<SyncJobEntryResult>(candidateJobFiles.Count);
        var upToDateCount = 0;
        var updatedCount = 0;
        var brokenCount = 0;

        foreach (var jobPath in candidateJobFiles)
        {
            var originalText = File.ReadAllText(jobPath, Encoding.UTF8);
            var (patchedJson, originalHash, acrId, jobEncounterId, patchError) = PatchEncounterHashInMemory(originalText, newHash);

            if (patchError is not null || patchedJson is null)
            {
                brokenCount++;
                jobResults.Add(new SyncJobEntryResult(
                    jobPath,
                    acrId,
                    jobEncounterId,
                    originalHash,
                    newHash,
                    SyncJobOutcome.Broken,
                    WrittenToDisk: false,
                    Errors:
                    [
                        new SyncEncounterFinding(
                            "L1",
                            "error",
                            "L1-JOB-SCHEMA",
                            patchError ?? "Failed to patch encounterHash in job JSON.",
                            jobPath),
                    ],
                    Warnings: []));
                continue;
            }

            var hashChanged = !string.Equals(originalHash, newHash, StringComparison.Ordinal);
            var validationInputJson = hashChanged ? patchedJson : originalText;

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = fullEncounterPath,
                EncounterJson = encounterJson,
                JobPath = jobPath,
                JobJson = validationInputJson,
                Level = "L1,L2,L3",
                CapabilitiesPath = options.CapabilitiesPath,
                AcrDirectory = options.AcrDirectory,
            });

            var errors = report.Findings
                .Where(static f => f.Severity == ValidationSeverity.Error)
                .Select(static f => new SyncEncounterFinding(
                    f.Level.ToString(),
                    "error",
                    f.Code,
                    f.Message,
                    f.Location))
                .ToArray();

            var warnings = report.Findings
                .Where(static f => f.Severity == ValidationSeverity.Warning)
                .Select(static f => new SyncEncounterFinding(
                    f.Level.ToString(),
                    "warning",
                    f.Code,
                    f.Message,
                    f.Location))
                .ToArray();

            if (errors.Length > 0)
            {
                brokenCount++;
                jobResults.Add(new SyncJobEntryResult(
                    jobPath,
                    acrId,
                    jobEncounterId,
                    originalHash,
                    newHash,
                    SyncJobOutcome.Broken,
                    WrittenToDisk: false,
                    errors,
                    warnings));
                continue;
            }

            if (!hashChanged)
            {
                upToDateCount++;
                jobResults.Add(new SyncJobEntryResult(
                    jobPath,
                    acrId,
                    jobEncounterId,
                    originalHash,
                    newHash,
                    SyncJobOutcome.AlreadyUpToDate,
                    WrittenToDisk: false,
                    errors,
                    warnings));
                continue;
            }

            var written = false;
            if (!options.DryRun)
            {
                File.WriteAllText(jobPath, patchedJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                written = true;
            }

            updatedCount++;
            jobResults.Add(new SyncJobEntryResult(
                jobPath,
                acrId,
                jobEncounterId,
                originalHash,
                newHash,
                SyncJobOutcome.Updated,
                WrittenToDisk: written,
                errors,
                warnings));
        }

        var syncReport = new SyncEncounterReport
        {
            EncounterPath = fullEncounterPath,
            EncounterId = encounterId,
            NewHash = newHash,
            EncounterValid = true,
            DryRun = options.DryRun,
            MatchedCount = jobResults.Count,
            AlreadyUpToDateCount = upToDateCount,
            UpdatedCount = updatedCount,
            BrokenCount = brokenCount,
            EncounterDiagnostics = encFindings,
            Jobs = jobResults,
            Summary = $"{(brokenCount == 0 ? "PASS" : "FAIL")} encounter={encounterId} newHash={newHash} "
                + $"matched={jobResults.Count} updated={updatedCount} upToDate={upToDateCount} broken={brokenCount}"
                + (options.DryRun ? " (dry-run)" : string.Empty),
        };

        WriteOptionalReport(options.JsonReportPath, syncReport);
        return (brokenCount == 0 ? 0 : 1, syncReport);
    }

    internal static string? DiscoverRepoJobsDirectory(string fullEncounterPath)
    {
        // Pack v2 布局：<pack>/duties/<dutyKey>/timeline/encounter.json，职业轴位于同级 jobs/ 目录。
        var encDir = Path.GetDirectoryName(Path.GetFullPath(fullEncounterPath));
        if (!string.IsNullOrEmpty(encDir))
        {
            var siblingJobs = Path.Combine(encDir, "jobs");
            if (Directory.Exists(siblingJobs))
                return siblingJobs;
        }

        // 兼容外部独立工作目录（encounters/ 与 jobs/ 同级）。
        var cursor = encDir;
        while (!string.IsNullOrEmpty(cursor))
        {
            var encountersDir = Path.Combine(cursor, "encounters");
            var jobsDir = Path.Combine(cursor, "jobs");
            if (Directory.Exists(encountersDir) && Directory.Exists(jobsDir))
                return jobsDir;

            cursor = Path.GetDirectoryName(cursor);
        }

        return null;
    }

    private static List<string> DiscoverMatchingJobFiles(string jobsDir, string encounterId)
    {
        var matches = new List<string>();
        foreach (var file in Directory.EnumerateFiles(jobsDir, "*.job.json", SearchOption.AllDirectories)
                     .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase))
        {
            var fileName = Path.GetFileName(file);
            if (fileName.Contains(".bak", StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                var json = File.ReadAllText(file, Encoding.UTF8);
                var jobEncId = TryReadTopLevelString(json, "encounterId");
                if (string.Equals(jobEncId, encounterId, StringComparison.OrdinalIgnoreCase))
                    matches.Add(Path.GetFullPath(file));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // 跳过不可读或损坏的非目标文件。
            }
        }

        return matches;
    }

    private static (string? PatchedJson, string? OriginalHash, string? AcrId, string? EncounterId, string? Error)
        PatchEncounterHashInMemory(string originalText, string newHash)
    {
        try
        {
            var parsed = JsonNode.Parse(originalText, new JsonNodeOptions { PropertyNameCaseInsensitive = false });
            if (parsed is not JsonObject root)
                return (null, null, null, null, "Top-level JSON value must be an object.");

            var originalHash = root["encounterHash"] is JsonValue hashVal && hashVal.TryGetValue<string>(out var h)
                ? h
                : null;
            var acrId = root["acrId"] is JsonValue acrVal && acrVal.TryGetValue<string>(out var a)
                ? a
                : null;
            var encounterId = root["encounterId"] is JsonValue encVal && encVal.TryGetValue<string>(out var e)
                ? e
                : null;

            root["encounterHash"] = newHash;

            var serialized = root.ToJsonString(PatchedJsonOptions);
            if (originalText.Contains("\r\n", StringComparison.Ordinal))
                serialized = serialized.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);

            if (originalText.EndsWith("\r\n", StringComparison.Ordinal))
                serialized += "\r\n";
            else if (originalText.EndsWith('\n'))
                serialized += "\n";

            return (serialized, originalHash, acrId, encounterId, null);
        }
        catch (JsonException ex)
        {
            return (null, null, null, null, $"Invalid JSON: {ex.Message}");
        }
    }

    private static string? TryReadTopLevelString(string json, string propertyName)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty(propertyName, out var el)
                && el.ValueKind == JsonValueKind.String
                ? el.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void WriteOptionalReport(string? jsonReportPath, SyncEncounterReport report)
    {
        if (string.IsNullOrWhiteSpace(jsonReportPath))
            return;

        var fullOut = Path.GetFullPath(jsonReportPath);
        var dir = Path.GetDirectoryName(fullOut);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(fullOut, SyncEncounterSerializer.Serialize(report), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
