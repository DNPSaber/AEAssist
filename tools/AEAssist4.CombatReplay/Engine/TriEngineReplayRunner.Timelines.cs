using System.Text;
using System.Text.Json;
using AEAssist4.ContentPacks;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>Stages timeline files and resolves local encounter paths.</summary>
public sealed partial class TriEngineReplayRunner
{
    /// <summary>
    /// 自动探测匹配指定 <paramref name="territoryId"/> 的官方基线副本时间轴文件（Pack v2 <c>duties/&lt;dutyKey&gt;/timeline/encounter.json</c>）。
    /// </summary>
    public static string? ResolveAutoEncounterTimelinePath(uint territoryId)
    {
        if (territoryId == 0u)
            return null;

        string[] startDirs = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
        var visitedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var start in startDirs)
        {
            var cursor = new DirectoryInfo(start);
            for (var depth = 0; depth < 8 && cursor is not null; depth++, cursor = cursor.Parent)
            {
                var packDuties = Path.Combine(cursor.FullName, "Packs", "_official", "duties");
                if (visitedRoots.Add(packDuties) && TryFindEncounterFileByTerritory(packDuties, territoryId, out var matched))
                    return matched;

                var repoDuties = Path.Combine(cursor.FullName, "data", "packs", "_official", "duties");
                if (visitedRoots.Add(repoDuties) && TryFindEncounterFileByTerritory(repoDuties, territoryId, out var repoMatched))
                    return repoMatched;

                var outputDir = Path.Combine(cursor.FullName, "Output");
                if (Directory.Exists(outputDir))
                {
                    try
                    {
                        foreach (var cfgDir in Directory.EnumerateDirectories(outputDir))
                        {
                            var stagedBaseline = Path.Combine(cfgDir, "Packs", "_official", "duties");
                            if (visitedRoots.Add(stagedBaseline) && TryFindEncounterFileByTerritory(stagedBaseline, territoryId, out var stagedMatched))
                                return stagedMatched;
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }
        }

        return null;
    }

    private static bool TryFindEncounterFileByTerritory(string dutiesRoot, uint territoryId, out string? matchedPath)
    {
        matchedPath = null;
        if (!Directory.Exists(dutiesRoot))
            return false;

        try
        {
            foreach (var dutyDir in Directory.EnumerateDirectories(dutiesRoot))
            {
                var file = Path.Combine(dutyDir, "timeline", "encounter.json");
                if (File.Exists(file) && TryReadEncounterTerritoryId(file, out var docTerritoryId) && docTerritoryId == territoryId)
                {
                    matchedPath = file;
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return false;
    }

    private static bool TryReadEncounterTerritoryId(string filePath, out uint territoryId)
    {
        territoryId = 0u;
        try
        {
            using var stream = File.OpenRead(filePath);
            using var doc = JsonDocument.Parse(stream);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("territoryId", out var prop)
                && prop.ValueKind == JsonValueKind.Number
                && prop.TryGetUInt32(out var parsed))
            {
                territoryId = parsed;
                return true;
            }
        }
        catch
        {
        }

        return false;
    }

    private static bool TryStageAndActivateTimeline(
        string configDir,
        uint territoryId,
        string acrId,
        string? encounterJsonOrPath,
        string? jobJsonOrPath,
        EncounterTimelineLoader timelineLoader,
        IContentPackRuntime contentPackRuntime,
        CombatRoutineService combatService)
    {
        try
        {
            var hasEncounterTimeline = !string.IsNullOrWhiteSpace(encounterJsonOrPath);
            var hasJobTimeline = !string.IsNullOrWhiteSpace(jobJsonOrPath);
            var safeAcrId = SanitizePathSegment(acrId);
            var officialDuties = ReplayActionGeometryFactory.ResolveDutiesDirectory();
            var officialPack = string.IsNullOrWhiteSpace(officialDuties)
                ? null
                : (File.Exists(Path.Combine(officialDuties, "pack.json"))
                    ? officialDuties
                    : Path.GetDirectoryName(officialDuties));

            string? stagedDutyKey = null;
            string? packRootForCandidates = officialPack;

            if (hasEncounterTimeline || hasJobTimeline)
            {
                // B6 信任锚合规：通过会话临时回放覆写（replay-override）注入，绝不伪造 Packs/_official/pack.json。
                var stagingRoot = Path.Combine(configDir, "replay-staging");
                string? encText = null;
                var encIsFile = false;
                (string EncounterId, uint TerritoryId, uint CfcId, List<string> PhaseIds, string? ScheduleHash) encMeta =
                    ("replay", territoryId != 0u ? territoryId : 1u, territoryId != 0u ? territoryId : 1u, [], null);

                if (hasEncounterTimeline)
                {
                    encIsFile = File.Exists(encounterJsonOrPath);
                    encText = NormalizeToLf(encIsFile ? File.ReadAllText(encounterJsonOrPath!) : encounterJsonOrPath!);
                    encMeta = ReadEncounterPackMetadata(encText, encIsFile ? encounterJsonOrPath! : "replay.encounter.json", territoryId);
                }

                string? jobText = null;
                var jobIsFile = false;
                (string EncounterId, uint TerritoryId, string EncounterHash, string? AxisId) jobMeta =
                    ("replay", territoryId != 0u ? territoryId : 1u, "0000000000000000", null);
                if (hasJobTimeline)
                {
                    jobIsFile = File.Exists(jobJsonOrPath!);
                    jobText = NormalizeToLf(jobIsFile ? File.ReadAllText(jobJsonOrPath!) : jobJsonOrPath!);
                    jobMeta = ReadJobPackMetadata(
                        jobText,
                        hasEncounterTimeline ? encMeta.EncounterId : "replay",
                        hasEncounterTimeline && encMeta.TerritoryId != 0u ? encMeta.TerritoryId : territoryId,
                        hasEncounterTimeline && !string.IsNullOrWhiteSpace(encMeta.ScheduleHash) ? encMeta.ScheduleHash! : "0000000000000000");
                }

                var resolvedEncounterId = hasEncounterTimeline
                    ? encMeta.EncounterId
                    : (hasJobTimeline ? jobMeta.EncounterId : "replay");
                var dutyKey = SanitizePathSegment(resolvedEncounterId).ToLowerInvariant();
                stagedDutyKey = dutyKey;

                if (hasEncounterTimeline && encText is not null)
                {
                    var encDir = Path.Combine(stagingRoot, "encounters", dutyKey);
                    Directory.CreateDirectory(encDir);
                    if (!TryCopyReferencedScripts(encIsFile ? encounterJsonOrPath : null, encText, encDir, out var copiedEncScripts))
                        return false;

                    var encRelPath = $"duties/{dutyKey}/timeline/encounter.json";
                    foreach (var rel in copiedEncScripts)
                    {
                        var normRel = rel.Replace('\\', '/');
                        var scriptFull = Path.Combine(encDir, normRel.Replace('/', Path.DirectorySeparatorChar));
                        var bundleRel = $"duties/{dutyKey}/timeline/{normRel}";
                        var scriptStem = Path.GetFileNameWithoutExtension(scriptFull);
                        if (!contentPackRuntime.Lifecycle.SetTemporaryReplayOverride(
                                dutyKey,
                                ContentPackRoles.EncounterScript,
                                scriptStem,
                                "bundle",
                                bundleRel,
                                NormalizeToLf(File.ReadAllText(scriptFull))))
                            return false;
                    }

                    if (!contentPackRuntime.Lifecycle.SetTemporaryReplayOverride(
                            dutyKey,
                            ContentPackRoles.EncounterAxis,
                            resolvedEncounterId,
                            "bundle",
                            encRelPath,
                            encText))
                        return false;
                }

                if (hasJobTimeline && jobText is not null)
                {
                    var jobDir = Path.Combine(stagingRoot, "jobs", dutyKey, safeAcrId);
                    Directory.CreateDirectory(jobDir);
                    if (!TryCopyReferencedScripts(jobIsFile ? jobJsonOrPath : null, jobText, jobDir, out var copiedScriptRels))
                        return false;

                    var jobFileName = $"{dutyKey}.job.json";
                    var jobRelPath = $"duties/{dutyKey}/timeline/jobs/{safeAcrId}/{jobFileName}";
                    if (!contentPackRuntime.Lifecycle.SetTemporaryReplayOverride(
                            dutyKey,
                            ContentPackRoles.JobAxis,
                            safeAcrId,
                            "bundle",
                            jobRelPath,
                            jobText))
                        return false;

                    if (copiedScriptRels.Count > 0
                        && contentPackRuntime.Lifecycle.TryResolveTemporaryOverride(dutyKey, ContentPackRoles.JobAxis, safeAcrId, out var jobOv)
                        && !string.IsNullOrWhiteSpace(jobOv.AbsolutePath))
                    {
                        var ovDir = Path.GetDirectoryName(jobOv.AbsolutePath)!;
                        foreach (var rel in copiedScriptRels)
                        {
                            var normRel = rel.Replace('\\', '/');
                            var srcFull = Path.Combine(jobDir, normRel.Replace('/', Path.DirectorySeparatorChar));
                            var dstFull = Path.Combine(ovDir, normRel.Replace('/', Path.DirectorySeparatorChar));
                            Directory.CreateDirectory(Path.GetDirectoryName(dstFull)!);
                            WriteUtf8Lf(dstFull, NormalizeToLf(File.ReadAllText(srcFull)));
                        }
                    }
                }

                contentPackRuntime.Refresh(ContentPackChangeReason.ReplayOverrideChanged);
                packRootForCandidates = string.Empty;
            }

            if (packRootForCandidates is null)
                return false;

            var candidates = timelineLoader.FindCandidatesInTimelinesRoots(
                packRootForCandidates,
                bundledTimelinesRoot: null,
                territoryId,
                safeAcrId);
            var candidate = candidates.FirstOrDefault(static c => c.Name.Contains("replay", StringComparison.OrdinalIgnoreCase))?.Name
                ?? (stagedDutyKey is not null
                    ? candidates.FirstOrDefault(c => c.Name.Contains(stagedDutyKey, StringComparison.OrdinalIgnoreCase))?.Name
                    : null)
                ?? candidates.FirstOrDefault()?.Name;

            if (!string.IsNullOrWhiteSpace(candidate))
                combatService.SelectTimeline(candidate);

            combatService.ReloadTimeline();
            return !string.IsNullOrWhiteSpace(candidate);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[CombatReplay] Warning: Failed to stage/activate timeline (territory={territoryId}, acrId='{acrId}'): {ex.Message}");
            return false;
        }
    }

    private static string NormalizeToLf(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static void WriteUtf8Lf(string path, string text) =>
        File.WriteAllText(path, NormalizeToLf(text), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    private static (string EncounterId, uint TerritoryId, uint CfcId, List<string> PhaseIds, string? ScheduleHash) ReadEncounterPackMetadata(
        string encText,
        string sourcePathOrFileName,
        uint fallbackTerritoryId)
    {
        var fileName = Path.GetFileName(sourcePathOrFileName);
        var fallbackStem = string.Equals(fileName, "encounter.json", StringComparison.OrdinalIgnoreCase)
            ? TryInferDutyKeyFromEncounterPath(sourcePathOrFileName) ?? "replay"
            : (fileName.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase)
                ? fileName[..^".encounter.json".Length]
                : Path.GetFileNameWithoutExtension(fileName));
        var encId = string.IsNullOrWhiteSpace(fallbackStem) ? "replay" : fallbackStem;
        var territoryId = fallbackTerritoryId != 0u ? fallbackTerritoryId : 1u;
        var cfcId = territoryId;
        var phaseIds = new List<string>();
        string? scheduleHash = null;

        using var doc = JsonDocument.Parse(encText);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            var root = doc.RootElement;
            if (root.TryGetProperty("encounterId", out var eidEl) && eidEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(eidEl.GetString()))
                encId = eidEl.GetString()!;
            else if (root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(idEl.GetString()))
                encId = idEl.GetString()!;

            if (root.TryGetProperty("territoryId", out var tidEl) && tidEl.TryGetUInt32(out var tid) && tid != 0u)
                territoryId = tid;
            if (root.TryGetProperty("cfcId", out var cfcEl) && cfcEl.TryGetUInt32(out var cid) && cid != 0u)
                cfcId = cid;
            else if (root.TryGetProperty("contentId", out var contentEl) && contentEl.TryGetUInt32(out var contentId) && contentId != 0u)
                cfcId = contentId;
            else
                cfcId = territoryId;

            if (root.TryGetProperty("schedule", out var scheduleEl) && scheduleEl.ValueKind == JsonValueKind.Object)
            {
                try
                {
                    var schedule = TimelineScheduleReader.Read(scheduleEl, sourcePathOrFileName);
                    scheduleHash = TimelineScheduleHash.Of(schedule);
                    if (schedule.PhaseGraph is { } graph)
                    {
                        foreach (var phase in graph.Phases)
                        {
                            if (!string.IsNullOrWhiteSpace(phase.Id))
                                phaseIds.Add(phase.Id);
                        }
                    }
                }
                catch
                {
                }
            }

            if (phaseIds.Count == 0 && root.TryGetProperty("phases", out var phasesEl) && phasesEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in phasesEl.EnumerateArray())
                {
                    if (p.ValueKind == JsonValueKind.Object
                        && p.TryGetProperty("id", out var pidEl)
                        && pidEl.ValueKind == JsonValueKind.String
                        && !string.IsNullOrWhiteSpace(pidEl.GetString()))
                    {
                        phaseIds.Add(pidEl.GetString()!);
                    }
                }
            }
        }

        return (encId, territoryId, cfcId, phaseIds, scheduleHash);
    }

    private static string? TryInferDutyKeyFromEncounterPath(string path)
    {
        var timelineDir = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(timelineDir) || !string.Equals(Path.GetFileName(timelineDir), "timeline", StringComparison.OrdinalIgnoreCase))
            return null;
        var dutyDir = Path.GetDirectoryName(timelineDir);
        var key = Path.GetFileName(dutyDir);
        return string.IsNullOrWhiteSpace(key) ? null : key;
    }

    private static (string EncounterId, uint TerritoryId, string EncounterHash, string? AxisId) ReadJobPackMetadata(
        string jobText,
        string fallbackEncounterId,
        uint fallbackTerritoryId,
        string fallbackEncounterHash)
    {
        var encId = string.IsNullOrWhiteSpace(fallbackEncounterId) ? "replay" : fallbackEncounterId;
        var territoryId = fallbackTerritoryId;
        var encHash = fallbackEncounterHash;
        string? axisId = null;

        using var doc = JsonDocument.Parse(jobText);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            var root = doc.RootElement;
            if (root.TryGetProperty("encounterId", out var eidEl) && eidEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(eidEl.GetString()))
                encId = eidEl.GetString()!;
            if (root.TryGetProperty("territoryId", out var tidEl) && tidEl.TryGetUInt32(out var tid) && tid != 0u)
                territoryId = tid;
            if (root.TryGetProperty("encounterHash", out var hashEl) && hashEl.ValueKind == JsonValueKind.String)
            {
                var rawHash = hashEl.GetString();
                if (rawHash is { Length: 16 } && rawHash.All(static c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
                    encHash = rawHash;
            }
            if (root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(idEl.GetString()))
                axisId = idEl.GetString();
        }

        return (encId, territoryId, encHash, axisId);
    }

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static string SanitizePathSegment(string segment)
    {
        if (string.IsNullOrWhiteSpace(segment))
            return "default";

        var invalid = Path.GetInvalidFileNameChars();
        var chars = segment.Trim().ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is '/' or '\\' or ':' || Array.IndexOf(invalid, chars[i]) >= 0)
                chars[i] = '_';
        }

        var cleaned = new string(chars).TrimEnd('.', ' ');
        if (string.IsNullOrWhiteSpace(cleaned) || cleaned is "." or ".." || cleaned.Contains("..", StringComparison.Ordinal))
            return "default";

        var stem = cleaned;
        var dotIdx = stem.IndexOf('.');
        if (dotIdx >= 0)
            stem = stem[..dotIdx];
        if (ReservedDeviceNames.Contains(stem))
            cleaned = "_" + cleaned;

        return cleaned;
    }

    private static bool TryCopyReferencedScripts(
        string? sourceJsonPath,
        string jsonText,
        string destDir,
        out List<string> copiedRelativePaths)
    {
        copiedRelativePaths = [];
        using var doc = JsonDocument.Parse(jsonText);
        if (doc.RootElement.ValueKind != JsonValueKind.Object
            || !doc.RootElement.TryGetProperty("scripts", out var scriptsEl)
            || scriptsEl.ValueKind != JsonValueKind.Array
            || scriptsEl.GetArrayLength() == 0)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(sourceJsonPath))
            return false;

        var sourceDir = Path.GetDirectoryName(Path.GetFullPath(sourceJsonPath));
        if (string.IsNullOrEmpty(sourceDir))
            return false;

        var sourceDirWithSep = sourceDir.EndsWith(Path.DirectorySeparatorChar)
            ? sourceDir
            : sourceDir + Path.DirectorySeparatorChar;
        var destDirFull = Path.GetFullPath(destDir);
        var destDirWithSep = destDirFull.EndsWith(Path.DirectorySeparatorChar)
            ? destDirFull
            : destDirFull + Path.DirectorySeparatorChar;

        foreach (var entry in scriptsEl.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String || entry.GetString() is not { } rawPath)
                return false;

            if (Path.IsPathRooted(rawPath)
                || !TimelineDocumentValidator.TryValidateRelativeScriptPath(rawPath, out var normalizedRel, out _))
            {
                return false;
            }

            var sourceScript = Path.GetFullPath(Path.Combine(sourceDir, normalizedRel));
            var destScript = Path.GetFullPath(Path.Combine(destDirFull, normalizedRel));
            if (!sourceScript.StartsWith(sourceDirWithSep, StringComparison.OrdinalIgnoreCase)
                || !destScript.StartsWith(destDirWithSep, StringComparison.OrdinalIgnoreCase)
                || !File.Exists(sourceScript))
            {
                return false;
            }

            var destSubDir = Path.GetDirectoryName(destScript);
            if (!string.IsNullOrEmpty(destSubDir))
                Directory.CreateDirectory(destSubDir);
            WriteUtf8Lf(destScript, File.ReadAllText(sourceScript));
            copiedRelativePaths.Add(normalizedRel.Replace('\\', '/'));
        }

        return true;
    }
}
