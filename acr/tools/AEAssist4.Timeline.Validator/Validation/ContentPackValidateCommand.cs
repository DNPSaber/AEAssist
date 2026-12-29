using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// <c>validate --pack &lt;dir&gt;</c>：对 Pack v2 三层 Merkle 索引树（L0 <c>pack.json</c> → L1 副本索引/资料片分桶 → L2 职业分片）及全部物理内容做分层校验。
/// <list type="bullet">
/// <item>PACK/L1：L0/L1/L2 schema/字段/Merkle SHA-256 承诺、受限根别名（仅 <c>bundle</c>）、根内相对路径与越界/设备名/符号链接、三分支哈希（<c>encounterScript</c> 聚合哈希、<c>jobAxis</c> 文件哈希+折叠 <c>files[]</c>、其余单文件哈希）、角色关联键（9 角色，无 <c>jobScript</c>）、重复键/同源冲突、overworld 拒绝；</item>
/// <item>PACK/L2：副本轴 phaseGraph（TimelineValidatorRunner L1+L2）、<c>jobAxis.files[].phaseIds</c> 命中阶段图、flow Script 节点步骤/超时、forecast v1 的 phaseId/槽位/时间绑定（EncounterForecastDocument.Bind）；</item>
/// <item>PACK/L3：索引关联（jobAxis↔encounterAxis 的 encounterHash、jobAxis <c>.job.json</c> <c>scripts[]</c>↔折叠 <c>files[]</c>↔磁盘脚本闭合、flow↔flowScript、forecast↔encounterAxis/伴随 <c>forecast.json</c>、strategy/waymark 与实际文件/清单、静态表）；</item>
/// <item>额外对全部 jobAxis 运行 TimelineValidatorRunner L1（结构/脚本引用/哈希，不编译 L4/L5；L3–L5 由逐轴 Axis 验证）。</item>
/// </list>
/// 保持旧 <c>--encounter/--job/--file</c> 路径不变。
/// </summary>
internal static class ContentPackValidateCommand
{
    private const string ExpectedSchema = "aeassist4-content-pack-v2";
    private const int ExpectedSchemaVersion = 2;
    private const string ExpectedDutyIndexSchema = "aeassist4-content-pack-duty-v2";
    private const string ExpectedBucketSchema = "aeassist4-content-pack-bucket-v2";
    private const string ExpectedJobShardSchema = "aeassist4-content-pack-job-shard-v2";

    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static readonly HashSet<string> KnownRoles = new(StringComparer.Ordinal)
    {
        "encounterScript", "overworldScript", "encounterAxis", "jobAxis", "forecast", "flow", "flowScript", "strategy", "waymark", "static",
    };

    private static readonly HashSet<string> BucketForbiddenRoles = new(StringComparer.Ordinal)
    {
        "static", "encounterAxis", "jobAxis", "forecast",
    };

    private static readonly HashSet<string> ValidExpansions = new(StringComparer.Ordinal)
    {
        "arr", "hw", "sb", "shb", "ew", "dt", "global", "overworld",
    };

    private sealed class PackEntry
    {
        public int Index;
        public string DutyKey = string.Empty;
        public string Role = string.Empty;
        public string Variant = string.Empty;
        public string Root = string.Empty;
        public string Path = string.Empty;
        public string Sha256 = string.Empty;
        public string SourceId = string.Empty;
        public string? EncounterId;
        public string? AcrId;
        public string? AxisId;
        public string? EncounterHash;
        public string? ScriptKey;
        public string? StrategyId;
        public string? TableId;
        public uint? DataId;
        public string? OverworldCategory;
        public string? Maturity;
        public uint? TerritoryId;
        public uint? CfcId;
        public uint? MapId;
        public string? UnknownStepResult;
        public List<string> ScriptSteps = [];
        public List<string> PhaseIds = [];
        public List<FlowNode> ScriptNodes = [];
        public string? ScopeLabel;
        public List<FileRef> Files = [];

        public string Label =>
            $"{(string.IsNullOrWhiteSpace(ScopeLabel) ? string.Empty : $"{ScopeLabel} ")}entries[{Index}] (dutyKey={DutyKey}, role={Role}, variant={Variant}, path={Path})";
    }

    private sealed record FileRef(string Path, string Sha256, IReadOnlyList<string> PhaseIds);

    private sealed record FlowNode(string Id, string ScriptKey, string ScriptStep, int? ScriptTimeoutSec);

    private sealed record PackLoadStats(int DutyIndexCount, int BucketCount, int JobShardCount);

    private sealed record PackRoots(string BundleRoot)
    {
        public string DutiesRoot => Path.Combine(BundleRoot, "duties");
        public string GlobalRoot => Path.Combine(BundleRoot, "global");
        public string IndexRoot => Path.Combine(BundleRoot, "index");
    }

    private static bool IsKnownRootAlias(string? rootAlias) => rootAlias == "bundle";

    private static bool TryGetRootDirectory(PackRoots roots, string? rootAlias, out string rootDirectory)
    {
        switch (rootAlias)
        {
            case "bundle":
                rootDirectory = roots.BundleRoot;
                return true;
            default:
                rootDirectory = string.Empty;
                return false;
        }
    }

    /// <summary>执行 Pack v2 校验。</summary>
    public static int Run(Dictionary<string, string> options, string levelSpec)
    {
        if (!TimelineValidatorRunner.TryParseLevels(levelSpec, out var requestedLevels, out var levelError))
        {
            Console.Error.WriteLine(levelError);
            return 2;
        }

        var packArg = options.GetValueOrDefault("pack");
        if (string.IsNullOrWhiteSpace(packArg))
        {
            Console.Error.WriteLine("error: --pack requires a directory argument.");
            return 2;
        }

        var packDir = Path.GetFullPath(packArg);
        if (!Directory.Exists(Path.Combine(packDir, "duties"))
            || !Directory.Exists(Path.Combine(packDir, "global"))
            || !Directory.Exists(Path.Combine(packDir, "index")))
        {
            Console.Error.WriteLine("error: --pack requires Pack v2 layout: expected '<pack>/duties', '<pack>/global', and '<pack>/index'.");
            return 2;
        }

        var roots = new PackRoots(packDir);
        var allFindings = new List<ValidationFinding>();
        var entries = new List<PackEntry>();
        var packId = Path.GetFileName(Path.TrimEndingDirectorySeparator(packDir));
        var packPath = Path.Combine(packDir, "pack.json");

        var runL1 = requestedLevels.Contains(ValidationLevel.L1);
        var runL2 = requestedLevels.Contains(ValidationLevel.L2);
        var runL3 = requestedLevels.Contains(ValidationLevel.L3);

        var stats = new PackLoadStats(0, 0, 0);
        if (!File.Exists(packPath))
        {
            allFindings.Add(PackFinding(ValidationLevel.L1, "PACK-MANIFEST-MISSING", $"pack.json not found under '{packDir}'.", packPath));
        }
        else if (!TryLoadPack(packPath, roots, entries, allFindings, out packId, out stats))
        {
            // 解析失败仍输出报告与错误。
        }

        if (entries.Count > 0)
        {
            if (runL1)
                ValidateEntityFiles(entries, roots, allFindings);
            if (runL2 || runL3)
            {
                ValidateCrossReferences(entries, roots, runL2, runL3, allFindings);
                ValidateOverworldParity(entries, roots, packId, allFindings);
            }

            // 副本轴：L1+L2（含同目录 forecast.json 伴随的 L1 校验）；job 轴：仅 L1（不编译，避免在 pack 模式触发 1576 份脚本编译）。
            if (runL1 || runL2)
                RunTimelineLevels(entries, roots, requestedLevels, allFindings);

            // forecast v1：L1 结构/白名单/哈希 + L2 phaseId/槽位绑定 + L3 索引关联。
            if (runL1 || runL2 || runL3)
                ValidateForecasts(entries, roots, runL1, runL2, runL3, allFindings);
        }

        var errorCount = allFindings.Count(f => f.Severity == ValidationSeverity.Error);
        var warningCount = allFindings.Count(f => f.Severity == ValidationSeverity.Warning);
        var passed = errorCount == 0;
        var levels = new List<ValidationLevel>();
        if (runL1) levels.Add(ValidationLevel.L1);
        if (runL2) levels.Add(ValidationLevel.L2);
        if (runL3) levels.Add(ValidationLevel.L3);

        foreach (var finding in allFindings)
        {
            var prefix = finding.Severity switch
            {
                ValidationSeverity.Error => "ERR ",
                ValidationSeverity.Warning => "WARN",
                _ => "INFO",
            };
            Console.WriteLine($"{prefix} [{finding.Level}/{finding.Code}] {finding.Message}{(finding.Location is null ? string.Empty : $" ({finding.Location})")}");
        }

        var roleCounts = entries.GroupBy(e => e.Role).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}");
        var indexLabel = $" dutyIndexes={stats.DutyIndexCount} buckets={stats.BucketCount} jobShards={stats.JobShardCount}";
        Console.WriteLine($"PACK {(passed ? "PASS" : "FAIL")} packId={packId}{indexLabel} entries={entries.Count} ({string.Join(", ", roleCounts)}) levels=[{string.Join(",", levels)}] errors={errorCount} warnings={warningCount}");
        Console.WriteLine("PACK coverage: Pack v2 Merkle L0->L1->L2 + manifest L1-L3 + encounter axes L1-L2 (incl forecast companion) + job axes L1; L4/L5 and job L2/L3 capability scripts are validated via per-axis `validate --level=all --encounter ... --job ...`.");

        var jsonPath = options.GetValueOrDefault("json");
        if (!string.IsNullOrWhiteSpace(jsonPath))
        {
            var report = new ValidationReport
            {
                Passed = passed,
                EncounterPath = packPath,
                Levels = levels
                    .Select(l => new ValidationLevelResult(l.ToString(), !allFindings.Any(f => f.Level == l && f.Severity == ValidationSeverity.Error), allFindings.Count(f => f.Level == l && f.Severity == ValidationSeverity.Error), allFindings.Count(f => f.Level == l && f.Severity == ValidationSeverity.Warning), allFindings.Where(f => f.Level == l).ToArray()))
                    .ToArray(),
                Findings = allFindings,
                Summary = $"{(passed ? "PASS" : "FAIL")} pack levels=[{string.Join(",", levels)}] errors={errorCount} warnings={warningCount}",
            };
            var outDir = Path.GetDirectoryName(Path.GetFullPath(jsonPath));
            if (!string.IsNullOrEmpty(outDir))
                Directory.CreateDirectory(outDir);
            File.WriteAllText(jsonPath, ValidationReportSerializer.Serialize(report));
        }

        return passed ? 0 : 1;
    }

    private static ValidationFinding PackFinding(ValidationLevel level, string code, string message, string? location = null) =>
        new(level, ValidationSeverity.Error, code, message, location);

    private static bool TryLoadPack(
        string packPath,
        PackRoots roots,
        List<PackEntry> entries,
        List<ValidationFinding> findings,
        out string packId,
        out PackLoadStats stats)
    {
        packId = string.Empty;
        stats = new PackLoadStats(0, 0, 0);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllText(packPath));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            findings.Add(PackFinding(ValidationLevel.L1, "PACK-MANIFEST-JSON", $"pack.json cannot be parsed: {ex.Message}", packPath));
            return false;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-MANIFEST-JSON", "pack.json root must be an object.", packPath));
                return false;
            }

            var schema = GetString(root, "schema");
            var schemaVersion = GetInt(root, "schemaVersion");
            packId = GetString(root, "packId") ?? string.Empty;
            var origin = GetString(root, "origin");
            var sourceId = GetString(root, "sourceId") ?? packId;
            var version = GetString(root, "version");

            if (!string.Equals(schema, ExpectedSchema, StringComparison.Ordinal))
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-SCHEMA", $"schema must be '{ExpectedSchema}', got '{schema ?? "<missing>"}'.", packPath));
            if (schemaVersion != ExpectedSchemaVersion)
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-SCHEMA", $"schemaVersion must be {ExpectedSchemaVersion}, got '{schemaVersion?.ToString() ?? "<missing>"}'.", packPath));
            if (root.TryGetProperty("entries", out _) || root.TryGetProperty("shards", out _))
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-SCHEMA", "v1 top-level 'entries'/'shards' are not allowed in Pack v2; use static[], dutyIndexes[], dutyBuckets[].", packPath));
            if (string.IsNullOrWhiteSpace(packId))
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-PACKID", "packId is required.", packPath));
            if (origin is not ("official" or "managed" or "local"))
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-ORIGIN", $"origin must be official/managed/local, got '{origin ?? "<missing>"}'.", packPath));
            if (string.Equals(packId, "_official", StringComparison.OrdinalIgnoreCase) && origin != "official")
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-ORIGIN", "packId '_official' requires origin 'official'.", packPath));
            if (origin == "official" && !string.Equals(packId, "_official", StringComparison.OrdinalIgnoreCase))
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-ORIGIN", "origin 'official' is reserved for packId '_official'.", packPath));
            if (string.IsNullOrWhiteSpace(version))
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-FIELD", "version is required.", packPath));
            if (root.TryGetProperty("priority", out var priorityElement) && priorityElement.ValueKind != JsonValueKind.Number)
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-FIELD", "priority must be an integer when present.", packPath));
            if (string.IsNullOrWhiteSpace(sourceId))
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-FIELD", "sourceId is required.", packPath));

            var hasStatic = root.TryGetProperty("static", out var staticElement) && staticElement.ValueKind == JsonValueKind.Array;
            var hasDutyIndexes = root.TryGetProperty("dutyIndexes", out var dutyIndexesElement) && dutyIndexesElement.ValueKind == JsonValueKind.Array;
            var hasDutyBuckets = root.TryGetProperty("dutyBuckets", out var dutyBucketsElement) && dutyBucketsElement.ValueKind == JsonValueKind.Array;
            if (!hasStatic)
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-FIELD", "static must be an array.", packPath));
            if (!hasDutyIndexes)
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-FIELD", "dutyIndexes must be an array.", packPath));
            if (!hasDutyBuckets)
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-FIELD", "dutyBuckets must be an array.", packPath));
            if (!hasStatic || !hasDutyIndexes || !hasDutyBuckets)
                return false;

            var overworldKeys = LoadOverworldKeys(roots.GlobalRoot);
            var isOfficialPack = string.Equals(packId, "_official", StringComparison.Ordinal)
                && string.Equals(origin, "official", StringComparison.Ordinal);
            var seenDutyKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var seenIndexPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var staticIdx = 0;
            foreach (var element in staticElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    findings.Add(PackFinding(ValidationLevel.L1, "PACK-ENTRY", $"static[{staticIdx}] must be an object.", packPath));
                    staticIdx++;
                    continue;
                }

                var entry = ParseEntry(element, staticIdx, sourceId, packPath, roots, overworldKeys, findings, scopeLabel: "static", allowOfficialOverworld: isOfficialPack);
                if (entry.Role != "static")
                    findings.Add(PackFinding(ValidationLevel.L1, "PACK-ROLE", $"{entry.Label}: L0 static[] only permits role 'static'.", packPath));
                if (!string.Equals(entry.DutyKey, "@global", StringComparison.Ordinal))
                    findings.Add(PackFinding(ValidationLevel.L1, "PACK-ENTRY-FIELD", $"{entry.Label}: static entry dutyKey must be '@global'.", packPath));
                entries.Add(entry);
                staticIdx++;
            }

            var (dutyIndexCount, jobShardCount) = LoadAndValidateDutyIndexes(
                dutyIndexesElement,
                packId,
                sourceId,
                packPath,
                roots,
                overworldKeys,
                seenDutyKeys,
                seenIndexPaths,
                entries,
                findings);

            var bucketCount = LoadAndValidateDutyBuckets(
                dutyBucketsElement,
                packId,
                sourceId,
                isOfficialPack,
                packPath,
                roots,
                overworldKeys,
                seenDutyKeys,
                seenIndexPaths,
                entries,
                findings);

            stats = new PackLoadStats(dutyIndexCount, bucketCount, jobShardCount);
        }

        return true;
    }

    private static (int DutyIndexCount, int JobShardCount) LoadAndValidateDutyIndexes(
        JsonElement dutyIndexesElement,
        string packId,
        string sourceId,
        string packPath,
        PackRoots roots,
        HashSet<string> overworldKeys,
        Dictionary<string, string> seenDutyKeys,
        HashSet<string> seenIndexPaths,
        List<PackEntry> entries,
        List<ValidationFinding> findings)
    {
        var loadedDuties = 0;
        var loadedJobShards = 0;
        var idx = 0;
        foreach (var desc in dutyIndexesElement.EnumerateArray())
        {
            if (desc.ValueKind != JsonValueKind.Object)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-INDEX", $"dutyIndexes[{idx}] must be an object.", packPath));
                idx++;
                continue;
            }

            var dutyKey = GetString(desc, "dutyKey") ?? string.Empty;
            var indexPath = GetString(desc, "path") ?? string.Empty;
            var sha256 = GetString(desc, "sha256") ?? string.Empty;
            var entryCount = GetInt(desc, "entryCount");
            var jobShardCount = GetInt(desc, "jobShardCount");
            var territoryId = GetUInt(desc, "territoryId");
            var cfcId = GetUInt(desc, "cfcId");
            var encounterId = GetString(desc, "encounterId");
            var roles = ReadStringList(desc, "roles");
            var label = $"dutyIndexes[{idx}] ({(string.IsNullOrWhiteSpace(dutyKey) ? "?" : dutyKey)})";

            void IdxErr(string code, string message) =>
                findings.Add(PackFinding(ValidationLevel.L1, code, $"{label}: {message}", indexPath.Length > 0 ? indexPath : packPath));

            var valid = true;
            if (string.IsNullOrWhiteSpace(dutyKey))
            {
                IdxErr("PACK-INDEX", "dutyKey is required.");
                valid = false;
            }
            else
            {
                if (overworldKeys.Contains(dutyKey) || IsOverworldKey(dutyKey))
                {
                    IdxErr("PACK-OVERWORLD", $"overworld dutyKey '{dutyKey}' must not be indexed.");
                    valid = false;
                }

                if (seenDutyKeys.TryGetValue(dutyKey, out var existingOwner))
                {
                    IdxErr("PACK-INDEX-DUPLICATE", $"dutyKey '{dutyKey}' already declared in {existingOwner}.");
                    valid = false;
                }
                else
                {
                    seenDutyKeys[dutyKey] = label;
                }
            }

            var expectedPath = $"index/duties/{dutyKey}.index.json";
            if (!TryValidateRelativePath(indexPath, out var pathCode, out var pathMessage))
            {
                IdxErr(pathCode, pathMessage);
                valid = false;
            }
            else if (!string.IsNullOrWhiteSpace(dutyKey) && !string.Equals(indexPath, expectedPath, StringComparison.Ordinal))
            {
                IdxErr("PACK-INDEX", $"duty index path must be '{expectedPath}', got '{indexPath}'.");
                valid = false;
            }
            else if (!seenIndexPaths.Add(indexPath))
            {
                IdxErr("PACK-INDEX-DUPLICATE", $"duplicate index path '{indexPath}'.");
                valid = false;
            }

            if (!IsSha256Hex(sha256))
            {
                IdxErr("PACK-HASH-FORMAT", "duty index sha256 must be 64 lowercase hex characters.");
                valid = false;
            }

            if (entryCount is null or < 0)
            {
                IdxErr("PACK-INDEX", "entryCount must be a non-negative integer.");
                valid = false;
            }

            if (jobShardCount is null or < 0)
            {
                IdxErr("PACK-INDEX", "jobShardCount must be a non-negative integer.");
                valid = false;
            }

            if (roles.Count == 0)
            {
                IdxErr("PACK-INDEX", "roles[] must be non-empty.");
                valid = false;
            }
            else
            {
                foreach (var role in roles)
                {
                    if (!KnownRoles.Contains(role))
                    {
                        IdxErr("PACK-ROLE", $"declares unknown role '{role}'.");
                        valid = false;
                    }
                    else if (role == "static")
                    {
                        IdxErr("PACK-ROLE", "duty index must not declare role 'static'.");
                        valid = false;
                    }
                }
            }

            if (!valid)
            {
                idx++;
                continue;
            }

            if (!TryResolveWithinRoot(roots.BundleRoot, indexPath, out var l1Full, out var resolveCode, out var resolveMessage))
            {
                IdxErr(resolveCode, resolveMessage);
                idx++;
                continue;
            }

            if (!File.Exists(l1Full))
            {
                IdxErr("PACK-INDEX-MISSING", $"L1 duty index file not found: {indexPath}");
                idx++;
                continue;
            }

            var actualL1Hash = Sha256File(l1Full);
            if (!string.Equals(actualL1Hash, sha256, StringComparison.Ordinal))
            {
                IdxErr("PACK-INDEX-HASH", $"L1 duty index hash mismatch (expected {sha256}, actual {actualL1Hash}).");
                idx++;
                continue;
            }

            JsonDocument l1Doc;
            try
            {
                l1Doc = JsonDocument.Parse(File.ReadAllText(l1Full));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                IdxErr("PACK-INDEX-JSON", $"L1 duty index cannot be parsed: {ex.Message}");
                idx++;
                continue;
            }

            using (l1Doc)
            {
                var l1Root = l1Doc.RootElement;
                if (l1Root.ValueKind != JsonValueKind.Object)
                {
                    IdxErr("PACK-INDEX-JSON", "L1 duty index root must be an object.");
                    idx++;
                    continue;
                }

                if (!string.Equals(GetString(l1Root, "schema"), ExpectedDutyIndexSchema, StringComparison.Ordinal))
                    IdxErr("PACK-SCHEMA", $"L1 schema must be '{ExpectedDutyIndexSchema}', got '{GetString(l1Root, "schema") ?? "<missing>"}'.");
                if (GetInt(l1Root, "schemaVersion") != ExpectedSchemaVersion)
                    IdxErr("PACK-SCHEMA", $"L1 schemaVersion must be {ExpectedSchemaVersion}.");
                if (!string.Equals(GetString(l1Root, "packId"), packId, StringComparison.Ordinal))
                    IdxErr("PACK-INDEX-SCOPE", $"L1 packId '{GetString(l1Root, "packId")}' does not match '{packId}'.");
                if (!string.Equals(GetString(l1Root, "sourceId"), sourceId, StringComparison.OrdinalIgnoreCase))
                    IdxErr("PACK-INDEX-SCOPE", $"L1 sourceId '{GetString(l1Root, "sourceId")}' does not match '{sourceId}'.");
                if (!string.Equals(GetString(l1Root, "dutyKey"), dutyKey, StringComparison.Ordinal))
                    IdxErr("PACK-INDEX-SCOPE", $"L1 dutyKey '{GetString(l1Root, "dutyKey")}' does not match descriptor '{dutyKey}'.");
                if (GetUInt(l1Root, "territoryId") != territoryId)
                    IdxErr("PACK-INDEX-SCOPE", $"L1 territoryId does not match L0 descriptor ({territoryId?.ToString() ?? "null"}).");
                if (GetUInt(l1Root, "cfcId") != cfcId)
                    IdxErr("PACK-INDEX-SCOPE", $"L1 cfcId does not match L0 descriptor ({cfcId?.ToString() ?? "null"}).");
                if (!string.Equals(GetString(l1Root, "encounterId"), encounterId, StringComparison.Ordinal))
                    IdxErr("PACK-INDEX-SCOPE", $"L1 encounterId does not match L0 descriptor ('{encounterId ?? "null"}').");

                var actualRoles = new HashSet<string>(StringComparer.Ordinal);
                if (!l1Root.TryGetProperty("entries", out var l1EntriesEl) || l1EntriesEl.ValueKind != JsonValueKind.Array)
                {
                    IdxErr("PACK-INDEX", "L1 entries must be an array.");
                }
                else
                {
                    var localIndex = 0;
                    foreach (var entryEl in l1EntriesEl.EnumerateArray())
                    {
                        if (entryEl.ValueKind != JsonValueKind.Object)
                        {
                            findings.Add(PackFinding(ValidationLevel.L1, "PACK-ENTRY", $"duty={dutyKey} entries[{localIndex}] must be an object.", indexPath));
                            localIndex++;
                            continue;
                        }

                        var entry = ParseEntry(entryEl, localIndex, sourceId, indexPath, roots, overworldKeys, findings, scopeLabel: $"duty={dutyKey}");
                        if (!string.Equals(entry.DutyKey, dutyKey, StringComparison.Ordinal))
                            findings.Add(PackFinding(ValidationLevel.L1, "PACK-INDEX-SCOPE", $"{entry.Label}: dutyKey must match L1 duty '{dutyKey}'.", indexPath));
                        if (entry.Role is "static" or "jobAxis")
                            findings.Add(PackFinding(ValidationLevel.L1, "PACK-INDEX-SCOPE", $"{entry.Label}: role '{entry.Role}' is forbidden in L1 duty entries[].", indexPath));
                        actualRoles.Add(entry.Role);
                        entries.Add(entry);
                        localIndex++;
                    }

                    if (localIndex != entryCount!.Value)
                        IdxErr("PACK-INDEX-COUNT", $"L1 entryCount mismatch (declared {entryCount.Value}, actual {localIndex}).");
                }

                if (!l1Root.TryGetProperty("jobShards", out var jobShardsEl) || jobShardsEl.ValueKind != JsonValueKind.Array)
                {
                    IdxErr("PACK-INDEX", "L1 jobShards must be an array.");
                }
                else
                {
                    var seenAcrIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var shardIdx = 0;
                    foreach (var jsEl in jobShardsEl.EnumerateArray())
                    {
                        var shardEntriesLoaded = LoadAndValidateL2JobShard(
                            jsEl,
                            shardIdx,
                            packId,
                            sourceId,
                            dutyKey,
                            indexPath,
                            roots,
                            overworldKeys,
                            seenAcrIds,
                            seenIndexPaths,
                            entries,
                            actualRoles,
                            findings);
                        if (shardEntriesLoaded)
                            loadedJobShards++;
                        shardIdx++;
                    }

                    if (shardIdx != jobShardCount!.Value)
                        IdxErr("PACK-INDEX-COUNT", $"L1 jobShardCount mismatch (declared {jobShardCount.Value}, actual {shardIdx}).");
                }

                var declaredRoles = new HashSet<string>(roles, StringComparer.Ordinal);
                if (!declaredRoles.SetEquals(actualRoles))
                    IdxErr("PACK-INDEX-SCOPE", $"L0 roles [{string.Join(",", roles)}] do not match actual L1+L2 roles [{string.Join(",", actualRoles.OrderBy(static r => r, StringComparer.Ordinal))}].");
            }

            loadedDuties++;
            idx++;
        }

        return (loadedDuties, loadedJobShards);
    }

    private static bool LoadAndValidateL2JobShard(
        JsonElement desc,
        int shardIdx,
        string packId,
        string sourceId,
        string dutyKey,
        string l1Path,
        PackRoots roots,
        HashSet<string> overworldKeys,
        HashSet<string> seenAcrIds,
        HashSet<string> seenIndexPaths,
        List<PackEntry> entries,
        HashSet<string> actualDutyRoles,
        List<ValidationFinding> findings)
    {
        if (desc.ValueKind != JsonValueKind.Object)
        {
            findings.Add(PackFinding(ValidationLevel.L1, "PACK-SHARD", $"duty={dutyKey} jobShards[{shardIdx}] must be an object.", l1Path));
            return false;
        }

        var acrId = GetString(desc, "acrId") ?? string.Empty;
        var shardPath = GetString(desc, "path") ?? string.Empty;
        var sha256 = GetString(desc, "sha256") ?? string.Empty;
        var entryCount = GetInt(desc, "entryCount");
        var label = $"duty={dutyKey} jobShards[{shardIdx}] ({(string.IsNullOrWhiteSpace(acrId) ? "?" : acrId)})";

        void ShardErr(string code, string message) =>
            findings.Add(PackFinding(ValidationLevel.L1, code, $"{label}: {message}", shardPath.Length > 0 ? shardPath : l1Path));

        var valid = true;
        if (string.IsNullOrWhiteSpace(acrId))
        {
            ShardErr("PACK-SHARD", "acrId is required.");
            valid = false;
        }
        else if (!seenAcrIds.Add(acrId))
        {
            ShardErr("PACK-SHARD-DUPLICATE", $"duplicate job shard acrId '{acrId}' in duty '{dutyKey}'.");
            valid = false;
        }

        var expectedPath = $"index/timeline/{dutyKey}/{acrId}.shard.json";
        if (!TryValidateRelativePath(shardPath, out var pathCode, out var pathMessage))
        {
            ShardErr(pathCode, pathMessage);
            valid = false;
        }
        else if (!string.IsNullOrWhiteSpace(acrId) && !string.Equals(shardPath, expectedPath, StringComparison.Ordinal))
        {
            ShardErr("PACK-SHARD", $"L2 job shard path must be '{expectedPath}', got '{shardPath}'.");
            valid = false;
        }
        else if (!seenIndexPaths.Add(shardPath))
        {
            ShardErr("PACK-SHARD-DUPLICATE", $"duplicate index path '{shardPath}'.");
            valid = false;
        }

        if (!IsSha256Hex(sha256))
        {
            ShardErr("PACK-HASH-FORMAT", "L2 job shard sha256 must be 64 lowercase hex characters.");
            valid = false;
        }

        if (entryCount is null or < 0)
        {
            ShardErr("PACK-SHARD", "L2 job shard entryCount must be a non-negative integer.");
            valid = false;
        }

        if (!valid)
            return false;

        if (!TryResolveWithinRoot(roots.BundleRoot, shardPath, out var l2Full, out var resolveCode, out var resolveMessage))
        {
            ShardErr(resolveCode, resolveMessage);
            return false;
        }

        if (!File.Exists(l2Full))
        {
            ShardErr("PACK-SHARD-MISSING", $"L2 job shard file not found: {shardPath}");
            return false;
        }

        var actualHash = Sha256File(l2Full);
        if (!string.Equals(actualHash, sha256, StringComparison.Ordinal))
        {
            ShardErr("PACK-SHARD-HASH", $"L2 job shard hash mismatch (expected {sha256}, actual {actualHash}).");
            return false;
        }

        JsonDocument l2Doc;
        try
        {
            l2Doc = JsonDocument.Parse(File.ReadAllText(l2Full));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            ShardErr("PACK-SHARD-JSON", $"L2 job shard cannot be parsed: {ex.Message}");
            return false;
        }

        using (l2Doc)
        {
            var l2Root = l2Doc.RootElement;
            if (l2Root.ValueKind != JsonValueKind.Object)
            {
                ShardErr("PACK-SHARD-JSON", "L2 job shard root must be an object.");
                return false;
            }

            if (!string.Equals(GetString(l2Root, "schema"), ExpectedJobShardSchema, StringComparison.Ordinal))
                ShardErr("PACK-SCHEMA", $"L2 schema must be '{ExpectedJobShardSchema}', got '{GetString(l2Root, "schema") ?? "<missing>"}'.");
            if (GetInt(l2Root, "schemaVersion") != ExpectedSchemaVersion)
                ShardErr("PACK-SCHEMA", $"L2 schemaVersion must be {ExpectedSchemaVersion}.");
            if (!string.Equals(GetString(l2Root, "packId"), packId, StringComparison.Ordinal))
                ShardErr("PACK-SHARD-SCOPE", $"L2 packId '{GetString(l2Root, "packId")}' does not match '{packId}'.");
            if (!string.Equals(GetString(l2Root, "sourceId"), sourceId, StringComparison.OrdinalIgnoreCase))
                ShardErr("PACK-SHARD-SCOPE", $"L2 sourceId '{GetString(l2Root, "sourceId")}' does not match '{sourceId}'.");
            if (!string.Equals(GetString(l2Root, "dutyKey"), dutyKey, StringComparison.Ordinal))
                ShardErr("PACK-SHARD-SCOPE", $"L2 dutyKey '{GetString(l2Root, "dutyKey")}' does not match '{dutyKey}'.");
            if (!string.Equals(GetString(l2Root, "acrId"), acrId, StringComparison.Ordinal))
                ShardErr("PACK-SHARD-SCOPE", $"L2 acrId '{GetString(l2Root, "acrId")}' does not match '{acrId}'.");

            if (!l2Root.TryGetProperty("entries", out var l2EntriesEl) || l2EntriesEl.ValueKind != JsonValueKind.Array)
            {
                ShardErr("PACK-SHARD", "L2 entries must be an array.");
                return false;
            }

            var localIndex = 0;
            foreach (var entryEl in l2EntriesEl.EnumerateArray())
            {
                if (entryEl.ValueKind != JsonValueKind.Object)
                {
                    findings.Add(PackFinding(ValidationLevel.L1, "PACK-ENTRY", $"shard={dutyKey}/{acrId} entries[{localIndex}] must be an object.", shardPath));
                    localIndex++;
                    continue;
                }

                var entry = ParseEntry(entryEl, localIndex, sourceId, shardPath, roots, overworldKeys, findings, scopeLabel: $"shard={dutyKey}/{acrId}");
                if (entry.Role != "jobAxis")
                    findings.Add(PackFinding(ValidationLevel.L1, "PACK-SHARD-SCOPE", $"{entry.Label}: L2 job shard only permits role 'jobAxis'.", shardPath));
                if (!string.Equals(entry.DutyKey, dutyKey, StringComparison.Ordinal))
                    findings.Add(PackFinding(ValidationLevel.L1, "PACK-SHARD-SCOPE", $"{entry.Label}: dutyKey must match L2 dutyKey '{dutyKey}'.", shardPath));
                if (!string.Equals(entry.AcrId, acrId, StringComparison.Ordinal))
                    findings.Add(PackFinding(ValidationLevel.L1, "PACK-SHARD-SCOPE", $"{entry.Label}: acrId must match L2 acrId '{acrId}'.", shardPath));
                actualDutyRoles.Add(entry.Role);
                entries.Add(entry);
                localIndex++;
            }

            if (localIndex != entryCount!.Value)
                ShardErr("PACK-SHARD-COUNT", $"L2 entryCount mismatch (declared {entryCount.Value}, actual {localIndex}).");
        }

        return true;
    }

    private static int LoadAndValidateDutyBuckets(
        JsonElement dutyBucketsElement,
        string packId,
        string sourceId,
        bool isOfficialPack,
        string packPath,
        PackRoots roots,
        HashSet<string> overworldKeys,
        Dictionary<string, string> seenDutyKeys,
        HashSet<string> seenIndexPaths,
        List<PackEntry> entries,
        List<ValidationFinding> findings)
    {
        var loaded = 0;
        var seenBucketIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var idx = 0;
        foreach (var desc in dutyBucketsElement.EnumerateArray())
        {
            if (desc.ValueKind != JsonValueKind.Object)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-BUCKET", $"dutyBuckets[{idx}] must be an object.", packPath));
                idx++;
                continue;
            }

            var id = GetString(desc, "id") ?? string.Empty;
            var expansion = GetString(desc, "expansion") ?? string.Empty;
            var bucketPath = GetString(desc, "path") ?? string.Empty;
            var sha256 = GetString(desc, "sha256") ?? string.Empty;
            var entryCount = GetInt(desc, "entryCount");
            var roles = ReadStringList(desc, "roles");
            var dutyKeys = ReadStringList(desc, "dutyKeys");
            var territoryIds = ReadUIntList(desc, "territoryIds");
            var scriptKeys = ReadStringList(desc, "scriptKeys");
            var label = $"dutyBuckets[{idx}] ({(string.IsNullOrWhiteSpace(id) ? "?" : id)})";
            var isOverworldBucket = string.Equals(expansion, "overworld", StringComparison.Ordinal);

            void BucketErr(string code, string message) =>
                findings.Add(PackFinding(ValidationLevel.L1, code, $"{label}: {message}", bucketPath.Length > 0 ? bucketPath : packPath));

            var valid = true;
            if (!ValidExpansions.Contains(expansion))
            {
                BucketErr("PACK-BUCKET", $"invalid expansion '{expansion}' (expected arr|hw|sb|shb|ew|dt|global|overworld).");
                valid = false;
            }
            else if (isOverworldBucket && !isOfficialPack)
            {
                BucketErr("PACK-OVERWORLD", "bucket-overworld is only allowed in official '_official' pack.");
                valid = false;
            }

            var expectedId = $"duties/bucket-{expansion}";
            if (string.IsNullOrWhiteSpace(id))
            {
                BucketErr("PACK-BUCKET", "bucket id is required.");
                valid = false;
            }
            else if (ValidExpansions.Contains(expansion) && !string.Equals(id, expectedId, StringComparison.Ordinal))
            {
                BucketErr("PACK-BUCKET", $"bucket id must be '{expectedId}', got '{id}'.");
                valid = false;
            }
            else if (!seenBucketIds.Add(id))
            {
                BucketErr("PACK-BUCKET-DUPLICATE", $"duplicate bucket id '{id}'.");
                valid = false;
            }

            var expectedPath = $"index/duties/bucket-{expansion}.index.json";
            if (!TryValidateRelativePath(bucketPath, out var pathCode, out var pathMessage))
            {
                BucketErr(pathCode, pathMessage);
                valid = false;
            }
            else if (ValidExpansions.Contains(expansion) && !string.Equals(bucketPath, expectedPath, StringComparison.Ordinal))
            {
                BucketErr("PACK-BUCKET", $"bucket path must be '{expectedPath}', got '{bucketPath}'.");
                valid = false;
            }
            else if (!seenIndexPaths.Add(bucketPath))
            {
                BucketErr("PACK-BUCKET-DUPLICATE", $"duplicate index path '{bucketPath}'.");
                valid = false;
            }

            if (!IsSha256Hex(sha256))
            {
                BucketErr("PACK-HASH-FORMAT", "bucket sha256 must be 64 lowercase hex characters.");
                valid = false;
            }

            if (entryCount is null or <= 0)
            {
                BucketErr("PACK-BUCKET", "bucket entryCount must be a positive integer (empty buckets must not be emitted).");
                valid = false;
            }

            if (roles.Count == 0)
            {
                BucketErr("PACK-BUCKET", "bucket roles[] must be non-empty.");
                valid = false;
            }
            else
            {
                foreach (var role in roles)
                {
                    if (!KnownRoles.Contains(role))
                    {
                        BucketErr("PACK-ROLE", $"bucket declares unknown role '{role}'.");
                        valid = false;
                    }
                    else if (BucketForbiddenRoles.Contains(role))
                    {
                        BucketErr("PACK-ROLE", $"bucket must not declare role '{role}'.");
                        valid = false;
                    }
                    else if (isOverworldBucket && role != "overworldScript")
                    {
                        BucketErr("PACK-ROLE", $"bucket-overworld allows only role 'overworldScript', got '{role}'.");
                        valid = false;
                    }
                    else if (!isOverworldBucket && role == "overworldScript")
                    {
                        BucketErr("PACK-ROLE", $"non-overworld bucket '{id}' must not declare role 'overworldScript'.");
                        valid = false;
                    }
                }
            }

            if (dutyKeys.Count == 0)
            {
                BucketErr("PACK-BUCKET", "bucket dutyKeys[] must be non-empty.");
                valid = false;
            }
            else
            {
                foreach (var dk in dutyKeys)
                {
                    if (!isOverworldBucket && (overworldKeys.Contains(dk) || IsOverworldKey(dk)))
                    {
                        BucketErr("PACK-OVERWORLD", $"overworld dutyKey '{dk}' must not be indexed.");
                        valid = false;
                    }

                    if (seenDutyKeys.TryGetValue(dk, out var existingOwner))
                    {
                        BucketErr("PACK-INDEX-DUPLICATE", $"dutyKey '{dk}' already declared in {existingOwner} (dutyIndexes and dutyBuckets must be disjoint).");
                        valid = false;
                    }
                    else
                    {
                        seenDutyKeys[dk] = label;
                    }
                }
            }

            if (!valid)
            {
                idx++;
                continue;
            }

            if (!TryResolveWithinRoot(roots.BundleRoot, bucketPath, out var bucketFull, out var resolveCode, out var resolveMessage))
            {
                BucketErr(resolveCode, resolveMessage);
                idx++;
                continue;
            }

            if (!File.Exists(bucketFull))
            {
                BucketErr("PACK-BUCKET-MISSING", $"L1 bucket file not found: {bucketPath}");
                idx++;
                continue;
            }

            var actualHash = Sha256File(bucketFull);
            if (!string.Equals(actualHash, sha256, StringComparison.Ordinal))
            {
                BucketErr("PACK-BUCKET-HASH", $"L1 bucket hash mismatch (expected {sha256}, actual {actualHash}).");
                idx++;
                continue;
            }

            JsonDocument bucketDoc;
            try
            {
                bucketDoc = JsonDocument.Parse(File.ReadAllText(bucketFull));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                BucketErr("PACK-BUCKET-JSON", $"L1 bucket cannot be parsed: {ex.Message}");
                idx++;
                continue;
            }

            using (bucketDoc)
            {
                var bRoot = bucketDoc.RootElement;
                if (bRoot.ValueKind != JsonValueKind.Object)
                {
                    BucketErr("PACK-BUCKET-JSON", "L1 bucket root must be an object.");
                    idx++;
                    continue;
                }

                if (!string.Equals(GetString(bRoot, "schema"), ExpectedBucketSchema, StringComparison.Ordinal))
                    BucketErr("PACK-SCHEMA", $"L1 bucket schema must be '{ExpectedBucketSchema}', got '{GetString(bRoot, "schema") ?? "<missing>"}'.");
                if (GetInt(bRoot, "schemaVersion") != ExpectedSchemaVersion)
                    BucketErr("PACK-SCHEMA", $"L1 bucket schemaVersion must be {ExpectedSchemaVersion}.");
                if (!string.Equals(GetString(bRoot, "packId"), packId, StringComparison.Ordinal))
                    BucketErr("PACK-BUCKET-SCOPE", $"L1 bucket packId '{GetString(bRoot, "packId")}' does not match '{packId}'.");
                if (!string.Equals(GetString(bRoot, "sourceId"), sourceId, StringComparison.OrdinalIgnoreCase))
                    BucketErr("PACK-BUCKET-SCOPE", $"L1 bucket sourceId '{GetString(bRoot, "sourceId")}' does not match '{sourceId}'.");
                if (!string.Equals(GetString(bRoot, "bucketId"), id, StringComparison.Ordinal))
                    BucketErr("PACK-BUCKET-SCOPE", $"L1 bucketId '{GetString(bRoot, "bucketId")}' does not match descriptor '{id}'.");
                if (!string.Equals(GetString(bRoot, "expansion"), expansion, StringComparison.Ordinal))
                    BucketErr("PACK-BUCKET-SCOPE", $"L1 bucket expansion '{GetString(bRoot, "expansion")}' does not match descriptor '{expansion}'.");

                if (!bRoot.TryGetProperty("entries", out var bEntriesEl) || bEntriesEl.ValueKind != JsonValueKind.Array)
                {
                    BucketErr("PACK-BUCKET", "L1 bucket entries must be an array.");
                    idx++;
                    continue;
                }

                var declaredRoles = new HashSet<string>(roles, StringComparer.Ordinal);
                var declaredDutyKeys = new HashSet<string>(dutyKeys, StringComparer.OrdinalIgnoreCase);
                var declaredTerritories = new HashSet<uint>(territoryIds);
                var declaredScriptKeys = new HashSet<string>(scriptKeys, StringComparer.OrdinalIgnoreCase);

                var actualRoles = new HashSet<string>(StringComparer.Ordinal);
                var actualDutyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var actualTerritories = new HashSet<uint>();
                var actualScriptKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var seenOverworldDataIds = new HashSet<uint>();

                var localIndex = 0;
                foreach (var entryEl in bEntriesEl.EnumerateArray())
                {
                    if (entryEl.ValueKind != JsonValueKind.Object)
                    {
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-ENTRY", $"bucket={id} entries[{localIndex}] must be an object.", bucketPath));
                        localIndex++;
                        continue;
                    }

                    var entry = ParseEntry(entryEl, localIndex, sourceId, bucketPath, roots, overworldKeys, findings, scopeLabel: $"bucket={id}", allowOfficialOverworld: isOverworldBucket && isOfficialPack);
                    if (BucketForbiddenRoles.Contains(entry.Role))
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-BUCKET-SCOPE", $"{entry.Label}: role '{entry.Role}' is forbidden in expansion buckets.", bucketPath));
                    else if (isOverworldBucket && entry.Role != "overworldScript")
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-BUCKET-SCOPE", $"{entry.Label}: bucket-overworld allows only role 'overworldScript'.", bucketPath));
                    else if (!isOverworldBucket && entry.Role == "overworldScript")
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-BUCKET-SCOPE", $"{entry.Label}: non-overworld bucket '{id}' must not contain role 'overworldScript'.", bucketPath));
                    if (isOverworldBucket && entry.Role == "overworldScript" && entry.DataId is > 0 and var oid && !seenOverworldDataIds.Add(oid))
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-DUPLICATE-KEY", $"{entry.Label}: duplicate overworldScript dataId {oid}.", bucketPath));
                    if (!declaredRoles.Contains(entry.Role))
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-BUCKET-SCOPE", $"{entry.Label}: role '{entry.Role}' is not declared in bucket roles[].", bucketPath));
                    if (!declaredDutyKeys.Contains(entry.DutyKey))
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-BUCKET-SCOPE", $"{entry.Label}: dutyKey '{entry.DutyKey}' is not declared in bucket dutyKeys[].", bucketPath));
                    if (entry.TerritoryId is { } tid && tid != 0)
                    {
                        actualTerritories.Add(tid);
                        if (!declaredTerritories.Contains(tid))
                            findings.Add(PackFinding(ValidationLevel.L1, "PACK-BUCKET-SCOPE", $"{entry.Label}: territoryId {tid} is not declared in bucket territoryIds[].", bucketPath));
                    }

                    if (entry.Role == "flowScript" && !string.IsNullOrWhiteSpace(entry.ScriptKey))
                    {
                        actualScriptKeys.Add(entry.ScriptKey);
                        if (!declaredScriptKeys.Contains(entry.ScriptKey))
                            findings.Add(PackFinding(ValidationLevel.L1, "PACK-BUCKET-SCOPE", $"{entry.Label}: scriptKey '{entry.ScriptKey}' is not declared in bucket scriptKeys[].", bucketPath));
                    }

                    actualRoles.Add(entry.Role);
                    actualDutyKeys.Add(entry.DutyKey);
                    entries.Add(entry);
                    localIndex++;
                }

                if (localIndex != entryCount!.Value)
                    BucketErr("PACK-BUCKET-COUNT", $"bucket entryCount mismatch (declared {entryCount.Value}, actual {localIndex}).");
                if (!declaredRoles.SetEquals(actualRoles))
                    BucketErr("PACK-BUCKET-SCOPE", $"bucket roles[] does not match actual entry roles.");
                if (!declaredDutyKeys.SetEquals(actualDutyKeys))
                    BucketErr("PACK-BUCKET-SCOPE", $"bucket dutyKeys[] does not match actual entry dutyKeys.");
                if (!declaredTerritories.SetEquals(actualTerritories))
                    BucketErr("PACK-BUCKET-SCOPE", $"bucket territoryIds[] does not match actual entry territoryIds.");
                if (!declaredScriptKeys.SetEquals(actualScriptKeys))
                    BucketErr("PACK-BUCKET-SCOPE", $"bucket scriptKeys[] does not match actual flowScript scriptKeys.");
            }

            loaded++;
            idx++;
        }

        return loaded;
    }

    private static PackEntry ParseEntry(
        JsonElement element,
        int index,
        string packSourceId,
        string manifestPath,
        PackRoots roots,
        HashSet<string> overworldKeys,
        List<ValidationFinding> findings,
        string? scopeLabel,
        bool allowOfficialOverworld = false)
    {
        var entry = new PackEntry
        {
            Index = index,
            ScopeLabel = scopeLabel,
            DutyKey = GetString(element, "dutyKey") ?? string.Empty,
            Role = GetString(element, "role") ?? string.Empty,
            Variant = GetString(element, "variant") ?? string.Empty,
            Root = GetString(element, "root") ?? string.Empty,
            Path = GetString(element, "path") ?? string.Empty,
            Sha256 = GetString(element, "sha256") ?? string.Empty,
            SourceId = GetString(element, "sourceId") ?? packSourceId,
            EncounterId = GetString(element, "encounterId"),
            AcrId = GetString(element, "acrId"),
            AxisId = GetString(element, "axisId"),
            EncounterHash = GetString(element, "encounterHash"),
            ScriptKey = GetString(element, "scriptKey"),
            StrategyId = GetString(element, "strategyId"),
            TableId = GetString(element, "tableId"),
            DataId = GetUInt(element, "dataId"),
            OverworldCategory = GetString(element, "overworldCategory"),
            Maturity = GetString(element, "maturity"),
            TerritoryId = GetUInt(element, "territoryId"),
            CfcId = GetUInt(element, "cfcId"),
            MapId = GetUInt(element, "mapId"),
            UnknownStepResult = GetString(element, "unknownStepResult"),
            ScriptSteps = ReadStringList(element, "scriptSteps"),
            PhaseIds = ReadStringList(element, "phaseIds"),
        };

        void Err(string code, string message) =>
            findings.Add(PackFinding(ValidationLevel.L1, code, $"{entry.Label}: {message}", manifestPath));

        if (string.IsNullOrWhiteSpace(entry.DutyKey))
            Err("PACK-ENTRY-FIELD", "dutyKey is required.");
        if (string.IsNullOrWhiteSpace(entry.Variant))
            Err("PACK-ENTRY-FIELD", "variant is required.");
        if (!KnownRoles.Contains(entry.Role))
            Err("PACK-ROLE", $"unknown role '{entry.Role}'.");
        if (!string.Equals(entry.SourceId, packSourceId, StringComparison.OrdinalIgnoreCase))
            Err("PACK-SOURCE", $"entry sourceId '{entry.SourceId}' must equal pack sourceId '{packSourceId}'.");

        if (!IsKnownRootAlias(entry.Root))
            Err("PACK-ROOT", $"root alias '{entry.Root}' is not allowed (only bundle).");

        var pathValid = TryValidateRelativePath(entry.Path, out var pathCode, out var pathMessage);
        if (!pathValid)
            Err(pathCode, pathMessage);

        if (IsKnownRootAlias(entry.Root) && pathValid && TryGetRootDirectory(roots, entry.Root, out var rootDirectory))
        {
            if (!TryResolveWithinRoot(rootDirectory, entry.Path, out _, out var resolveCode, out var resolveMessage))
                Err(resolveCode, resolveMessage);
        }

        var isOfficialOverworldRegistry = allowOfficialOverworld
            && entry.Role == "static"
            && string.Equals(entry.DutyKey, "@global", StringComparison.Ordinal)
            && string.Equals(entry.Variant, "overworld/registry", StringComparison.Ordinal)
            && string.Equals(entry.Path, "global/overworld/overworld.json", StringComparison.Ordinal);
        var isOfficialOverworldScript = allowOfficialOverworld
            && entry.Role == "overworldScript"
            && string.Equals(entry.Path, $"global/overworld/scripts/{entry.DutyKey}", StringComparison.Ordinal);

        // Pack v2 路径前缀与 overworld 禁区策略（spec §5.6）。
        if (pathValid)
        {
            if (string.Equals(entry.Path, "pack.json", StringComparison.OrdinalIgnoreCase)
                || entry.Path.StartsWith("index/", StringComparison.OrdinalIgnoreCase)
                || entry.Path.StartsWith("shards/", StringComparison.OrdinalIgnoreCase)
                || entry.Path.StartsWith("timeline/", StringComparison.OrdinalIgnoreCase))
            {
                Err("PACK-PATH-PREFIX", $"path '{entry.Path}' uses a forbidden or legacy prefix in Pack v2.");
            }
            else if (entry.Role == "static")
            {
                if (!entry.Path.StartsWith("global/", StringComparison.OrdinalIgnoreCase))
                    Err("PACK-PATH-PREFIX", $"static entry path '{entry.Path}' must start with 'global/'.");
            }
            else if (entry.Role == "overworldScript")
            {
                if (!isOfficialOverworldScript)
                    Err("PACK-OVERWORLD", $"overworldScript path '{entry.Path}' must equal 'global/overworld/scripts/{entry.DutyKey}' inside official '_official' pack.");
            }
            else if (KnownRoles.Contains(entry.Role) && !string.IsNullOrWhiteSpace(entry.DutyKey))
            {
                var expectedPrefix = $"duties/{entry.DutyKey}/";
                if (!entry.Path.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
                    Err("PACK-PATH-PREFIX", $"non-static entry path '{entry.Path}' must start with '{expectedPrefix}'.");
            }
        }

        if (!isOfficialOverworldRegistry && !isOfficialOverworldScript
            && (entry.Path.StartsWith("global/overworld/", StringComparison.OrdinalIgnoreCase)
                || entry.Path.StartsWith("duties/overworld/", StringComparison.OrdinalIgnoreCase)
                || overworldKeys.Contains(entry.DutyKey)
                || IsOverworldKey(entry.DutyKey)))
        {
            Err("PACK-OVERWORLD", "overworld registry/scripts are only allowed in official '_official' pack at canonical global/overworld/ paths.");
        }

        if (!IsSha256Hex(entry.Sha256))
            Err("PACK-HASH-FORMAT", "sha256 must be 64 lowercase hex characters.");

        if (element.TryGetProperty("scriptNodes", out var nodesElement) && nodesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var node in nodesElement.EnumerateArray())
            {
                entry.ScriptNodes.Add(new FlowNode(
                    GetString(node, "id") ?? string.Empty,
                    GetString(node, "scriptKey") ?? string.Empty,
                    GetString(node, "scriptStep") ?? string.Empty,
                    GetInt(node, "scriptTimeoutSec")));
            }
        }

        if (element.TryGetProperty("files", out var filesElement) && filesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var file in filesElement.EnumerateArray())
            {
                var filePath = GetString(file, "path") ?? string.Empty;
                var fileSha = GetString(file, "sha256") ?? string.Empty;
                var filePhases = ReadStringList(file, "phaseIds");
                if (string.IsNullOrWhiteSpace(filePath) || !IsSha256Hex(fileSha))
                    Err("PACK-FILES", "files[] entry requires path and 64-hex sha256.");
                entry.Files.Add(new FileRef(filePath, fileSha, filePhases));
            }
        }

        // 角色键检查（索引级 L1）。
        switch (entry.Role)
        {
            case "encounterScript":
            case "overworldScript":
                if (entry.Role == "overworldScript")
                {
                    if (entry.DataId is null or 0u)
                        Err("PACK-ROLE-KEY", "overworldScript requires a non-zero dataId.");
                    if (entry.OverworldCategory is not ("fate" or "hunt" or "quest" or "goldsaucer" or "removed"))
                        Err("PACK-ROLE-KEY", $"overworldScript overworldCategory '{entry.OverworldCategory ?? "<missing>"}' must be fate/hunt/quest/goldsaucer/removed.");
                    else if (!string.Equals(ExpectedOverworldCategoryForKey(entry.DutyKey), entry.OverworldCategory, StringComparison.Ordinal))
                        Err("PACK-ROLE-KEY", $"overworldScript overworldCategory '{entry.OverworldCategory}' does not match dutyKey prefix of '{entry.DutyKey}'.");
                    if (entry.Maturity is not ("Verified" or "Contributed" or "WIP"))
                        Err("PACK-ROLE-KEY", $"overworldScript maturity '{entry.Maturity ?? "<missing>"}' must be Verified/Contributed/WIP.");
                }
                if (entry.Files.Count == 0)
                    Err("PACK-FILES", $"{entry.Role} requires non-empty files[].");
                if (!string.Equals(GetString(element, "scriptDirectory"), entry.Path, StringComparison.Ordinal))
                    Err("PACK-ROLE-KEY", $"{entry.Role} requires scriptDirectory == path.");
                foreach (var file in entry.Files)
                {
                    if (!file.Path.StartsWith(entry.Path + "/", StringComparison.Ordinal))
                        Err("PACK-FILES", $"file '{file.Path}' is outside scriptDirectory '{entry.Path}'.");
                    if (!file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                        Err("PACK-FILES", $"{entry.Role} file '{file.Path}' must end with '.cs'.");
                }

                break;
            case "encounterAxis":
                if (string.IsNullOrWhiteSpace(entry.EncounterId) || !string.Equals(entry.Variant, entry.EncounterId, StringComparison.Ordinal))
                    Err("PACK-ROLE-KEY", "encounterAxis requires encounterId == variant.");
                if (entry.TerritoryId is null or 0 || entry.CfcId is null or 0)
                    Err("PACK-ROLE-KEY", "encounterAxis requires territoryId and cfcId.");
                break;
            case "jobAxis":
                if (string.IsNullOrWhiteSpace(entry.AcrId) || !string.Equals(entry.Variant, entry.AcrId, StringComparison.OrdinalIgnoreCase))
                    Err("PACK-ROLE-KEY", "jobAxis requires acrId == variant.");
                if (string.IsNullOrWhiteSpace(entry.EncounterId) || !IsHex16(entry.EncounterHash))
                    Err("PACK-ROLE-KEY", "jobAxis requires encounterId and 16-hex encounterHash.");
                if (element.TryGetProperty("scripts", out _))
                    Err("PACK-ROLE-KEY", "Pack v2 jobAxis must use folded files[] instead of legacy scripts[].");
                if (entry.Files.Count == 0)
                    Err("PACK-FILES", "jobAxis requires non-empty folded files[].");
                var jobDirPrefix = DirOf(entry.Path);
                if (string.IsNullOrEmpty(jobDirPrefix))
                {
                    Err("PACK-PATH-PREFIX", "jobAxis path must be inside a job directory.");
                }
                else
                {
                    var expectedFilePrefix = jobDirPrefix + "/";
                    foreach (var file in entry.Files)
                    {
                        if (!file.Path.StartsWith(expectedFilePrefix, StringComparison.Ordinal))
                            Err("PACK-FILES", $"folded job script '{file.Path}' is outside job directory '{jobDirPrefix}'.");
                        if (!file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                            Err("PACK-FILES", $"folded job script '{file.Path}' must end with '.cs'.");
                    }
                }

                break;
            case "forecast":
                if (string.IsNullOrWhiteSpace(entry.EncounterId) || !string.Equals(entry.Variant, entry.EncounterId, StringComparison.Ordinal))
                    Err("PACK-ROLE-KEY", "forecast requires encounterId == variant.");
                if (!IsHex16(entry.EncounterHash))
                    Err("PACK-ROLE-KEY", "forecast requires 16-hex encounterHash.");
                break;
            case "flow":
                if (entry.TerritoryId is null or 0 || entry.CfcId is null or 0)
                    Err("PACK-ROLE-KEY", "flow requires territoryId and cfcId.");
                foreach (var node in entry.ScriptNodes)
                {
                    if (string.IsNullOrWhiteSpace(node.Id) || string.IsNullOrWhiteSpace(node.ScriptKey) || string.IsNullOrWhiteSpace(node.ScriptStep))
                        Err("PACK-ROLE-KEY", "flow script node requires id/scriptKey/scriptStep.");
                    if (node.ScriptTimeoutSec is null or <= 0)
                        Err("PACK-ROLE-KEY", $"flow script node '{node.Id}' requires scriptTimeoutSec > 0 (timeout branch).");
                }

                break;
            case "flowScript":
                if (string.IsNullOrWhiteSpace(entry.ScriptKey) || !string.Equals(entry.Variant, entry.ScriptKey, StringComparison.OrdinalIgnoreCase))
                    Err("PACK-ROLE-KEY", "flowScript requires scriptKey == variant.");
                if (entry.ScriptSteps.Count == 0)
                    Err("PACK-ROLE-KEY", "flowScript requires non-empty scriptSteps[].");
                break;
            case "strategy":
                if (string.IsNullOrWhiteSpace(entry.StrategyId) || !string.Equals(entry.Variant, entry.StrategyId, StringComparison.OrdinalIgnoreCase))
                    Err("PACK-ROLE-KEY", "strategy requires strategyId == variant.");
                break;
            case "waymark":
                if (string.IsNullOrWhiteSpace(entry.StrategyId) || !string.Equals(entry.Variant, entry.StrategyId, StringComparison.OrdinalIgnoreCase))
                    Err("PACK-ROLE-KEY", "waymark requires strategyId == variant.");
                if (entry.MapId is null)
                    Err("PACK-ROLE-KEY", "waymark requires mapId.");
                break;
            case "static":
                if (string.IsNullOrWhiteSpace(entry.TableId))
                    Err("PACK-ROLE-KEY", "static requires tableId.");
                break;
        }

        return entry;
    }

    private static void ValidateEntityFiles(List<PackEntry> entries, PackRoots roots, List<ValidationFinding> findings)
    {
        var byKey = new Dictionary<string, PackEntry>(StringComparer.OrdinalIgnoreCase);
        var byPath = new Dictionary<string, PackEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            void Err(string code, string message) => findings.Add(PackFinding(ValidationLevel.L1, code, $"{entry.Label}: {message}", entry.Path));
            if (!string.IsNullOrWhiteSpace(entry.DutyKey) && !string.IsNullOrWhiteSpace(entry.Role) && !string.IsNullOrWhiteSpace(entry.Variant))
            {
                var identity = $"{entry.SourceId}\u0000{entry.DutyKey}\u0000{entry.Role}\u0000{entry.Variant}";
                if (byKey.TryGetValue(identity, out var first))
                {
                    Err("PACK-DUPLICATE-KEY", $"duplicate (sourceId,dutyKey,role,variant); first at {first.Label}.");
                    if (!string.Equals(first.Sha256, entry.Sha256, StringComparison.Ordinal)
                        || !string.Equals(first.Path, entry.Path, StringComparison.Ordinal)
                        || !string.Equals(first.Root, entry.Root, StringComparison.Ordinal))
                        Err("PACK-SAME-SOURCE-CONFLICT", $"duplicate identity differs from {first.Label} content/binding.");
                }
                else
                {
                    byKey[identity] = entry;
                }
            }

            if (IsKnownRootAlias(entry.Root) && !string.IsNullOrWhiteSpace(entry.Path))
            {
                var pathKey = $"{entry.SourceId}\u0000{entry.Root}\u0000{entry.Path}";
                if (byPath.TryGetValue(pathKey, out var firstPath))
                {
                    var sameIdentity = string.Equals(firstPath.DutyKey, entry.DutyKey, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(firstPath.Role, entry.Role, StringComparison.Ordinal)
                        && string.Equals(firstPath.Variant, entry.Variant, StringComparison.OrdinalIgnoreCase);
                    if (!string.Equals(firstPath.Sha256, entry.Sha256, StringComparison.Ordinal))
                        Err("PACK-SAME-SOURCE-CONFLICT", $"path '{entry.Path}' claimed with different sha256 (first at {firstPath.Label}).");
                    else if (!sameIdentity && entry.Role is not ("strategy" or "waymark"))
                        Err("PACK-SAME-SOURCE-CONFLICT", $"path '{entry.Path}' mapped to multiple identities (first at {firstPath.Label}).");
                }
                else
                {
                    byPath[pathKey] = entry;
                }
            }

            if (!IsKnownRootAlias(entry.Root) || !TryValidateRelativePath(entry.Path, out _, out _))
                continue;
            if (!TryGetRootDirectory(roots, entry.Root, out var rootDirectory))
                continue;
            if (!TryResolveWithinRoot(rootDirectory, entry.Path, out var fullPath, out var resolveCode, out var resolveMessage))
            {
                Err(resolveCode, resolveMessage);
                continue;
            }

            // 三分支哈希校验（spec §5.5）：
            // 1) encounterScript：目录 + files[] 单文件哈希 + ComputeScriptGroupHash(files) 聚合哈希；
            // 2) jobAxis：.job.json 文件本身哈希（非聚合哈希）+ 折叠 files[] 逐文件存在性与 SHA-256；
            // 3) 其余角色：单文件存在性与 SHA-256。
            if (entry.Role is "encounterScript" or "overworldScript")
            {
                if (!Directory.Exists(fullPath))
                {
                    Err("PACK-FILE-NOT-FOUND", $"script directory not found: {entry.Path}.");
                    continue;
                }

                var computed = new List<FileRef>();
                foreach (var file in entry.Files)
                {
                    if (!TryValidateRelativePath(file.Path, out var fileCode, out var fileMessage))
                    {
                        Err(fileCode, $"files[] '{file.Path}': {fileMessage}");
                        continue;
                    }

                    if (!TryResolveWithinRoot(rootDirectory, file.Path, out var fileFull, out var fileResolveCode, out var fileResolveMessage))
                    {
                        Err(fileResolveCode, $"files[] '{file.Path}': {fileResolveMessage}");
                        continue;
                    }

                    if (!File.Exists(fileFull))
                    {
                        Err("PACK-FILE-NOT-FOUND", $"files[] entry not found: {file.Path}.");
                        continue;
                    }

                    var actual = Sha256File(fileFull);
                    if (!string.Equals(actual, file.Sha256, StringComparison.Ordinal))
                        Err("PACK-HASH-MISMATCH", $"files[] hash mismatch for '{file.Path}' (actual {actual}).");
                    computed.Add(file);
                }

                if (computed.Count == entry.Files.Count && entry.Files.All(f => IsSha256Hex(f.Sha256)))
                {
                    var expected = ComputeScriptGroupHash(entry.Files);
                    if (!string.Equals(expected, entry.Sha256, StringComparison.Ordinal))
                        Err("PACK-GROUP-HASH-MISMATCH", $"compilation group hash mismatch (expected {expected}).");
                }

                continue;
            }

            if (entry.Role == "jobAxis")
            {
                if (!File.Exists(fullPath))
                {
                    Err("PACK-FILE-NOT-FOUND", $"job axis file not found: {entry.Path}.");
                }
                else if (IsSha256Hex(entry.Sha256))
                {
                    var actualJobHash = Sha256File(fullPath);
                    if (!string.Equals(actualJobHash, entry.Sha256, StringComparison.Ordinal))
                        Err("PACK-HASH-MISMATCH", $"jobAxis .job.json hash mismatch (actual {actualJobHash}).");
                }

                var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in entry.Files)
                {
                    if (!seenFiles.Add(file.Path))
                        Err("PACK-FILES", $"duplicate folded script path '{file.Path}' in jobAxis files[].");

                    if (!TryValidateRelativePath(file.Path, out var fileCode, out var fileMessage))
                    {
                        Err(fileCode, $"files[] '{file.Path}': {fileMessage}");
                        continue;
                    }

                    if (!TryResolveWithinRoot(rootDirectory, file.Path, out var fileFull, out var fileResolveCode, out var fileResolveMessage))
                    {
                        Err(fileResolveCode, $"files[] '{file.Path}': {fileResolveMessage}");
                        continue;
                    }

                    if (!File.Exists(fileFull))
                    {
                        Err("PACK-FILE-NOT-FOUND", $"folded job script not found: {file.Path}.");
                        continue;
                    }

                    var actualScriptHash = Sha256File(fileFull);
                    if (!string.Equals(actualScriptHash, file.Sha256, StringComparison.Ordinal))
                        Err("PACK-HASH-MISMATCH", $"folded job script hash mismatch for '{file.Path}' (actual {actualScriptHash}).");
                }

                continue;
            }

            if (!File.Exists(fullPath))
            {
                Err("PACK-FILE-NOT-FOUND", $"file not found: {entry.Path}.");
                continue;
            }

            if (IsSha256Hex(entry.Sha256))
            {
                var actual = Sha256File(fullPath);
                if (!string.Equals(actual, entry.Sha256, StringComparison.Ordinal))
                    Err("PACK-HASH-MISMATCH", $"hash mismatch (actual {actual}).");
            }
        }
    }

    private static void ValidateCrossReferences(List<PackEntry> entries, PackRoots roots, bool runL2, bool runL3, List<ValidationFinding> findings)
    {
        var flows = entries.Where(e => e.Role == "flow").ToList();
        var flowScripts = entries.Where(e => e.Role == "flowScript").ToList();
        var axes = entries.Where(e => e.Role == "jobAxis").ToList();
        var encounters = entries.Where(e => e.Role == "encounterAxis").ToList();

        // flow Script 节点 ↔ flowScript 步骤/超时/失败分支（L2/L3）。
        var flowScriptByKey = new Dictionary<string, PackEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var fs in flowScripts)
        {
            if (!flowScriptByKey.TryAdd(fs.ScriptKey ?? string.Empty, fs))
                findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOWSCRIPT-DUPLICATE", $"{fs.Label}: duplicate flowScript scriptKey '{fs.ScriptKey}'.", fs.Path));
        }

        var flowNodesByKey = new Dictionary<string, List<(PackEntry Flow, FlowNode Node)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var flow in flows)
        {
            foreach (var node in flow.ScriptNodes)
            {
                if (!flowNodesByKey.TryGetValue(node.ScriptKey, out var list))
                {
                    list = [];
                    flowNodesByKey[node.ScriptKey] = list;
                }

                list.Add((flow, node));
            }
        }

        foreach (var (key, fs) in flowScriptByKey)
        {
            if (!flowNodesByKey.TryGetValue(key, out var nodes) || nodes.Count == 0)
            {
                findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOW-REF", $"{fs.Label}: flowScript scriptKey '{key}' is not referenced by any flow Script node.", fs.Path));
                continue;
            }

            var stepSet = new HashSet<string>(fs.ScriptSteps, StringComparer.Ordinal);
            var nodeSteps = nodes.Select(n => n.Node.ScriptStep).ToHashSet(StringComparer.Ordinal);
            if (!stepSet.SetEquals(nodeSteps))
                findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOW-REF", $"{fs.Label}: scriptSteps [{string.Join(",", fs.ScriptSteps)}] do not match flow Script node steps [{string.Join(",", nodeSteps)}].", fs.Path));
            if (!string.Equals(fs.UnknownStepResult, "fail", StringComparison.OrdinalIgnoreCase))
                findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOW-FAILURE", $"{fs.Label}: flowScript must declare unknownStepResult='fail' (failure branch).", fs.Path));
            foreach (var (flow, node) in nodes)
            {
                if (node.ScriptTimeoutSec is null or <= 0)
                    findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOW-TIMEOUT", $"{flow.Label}: node '{node.Id}' missing scriptTimeoutSec > 0.", flow.Path));
                if (!string.Equals(flow.DutyKey, fs.DutyKey, StringComparison.OrdinalIgnoreCase))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-FLOW-BINDING", $"{flow.Label}: node '{node.Id}' references scriptKey '{key}' owned by dutyKey '{fs.DutyKey}'.", flow.Path));
            }
        }

        foreach (var (key, nodes) in flowNodesByKey)
        {
            if (flowScriptByKey.ContainsKey(key))
                continue;
            foreach (var (flow, node) in nodes)
                findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOW-REF", $"{flow.Label}: step '{node.ScriptStep}' references missing flowScript scriptKey '{key}'.", flow.Path));
        }

        // Pack v2 jobAxis .job.json scripts[] ↔ 折叠 files[] ↔ 磁盘 .cs 闭合（L3，spec §5.5）。
        if (runL3)
        {
            foreach (var axis in axes)
            {
                if (!IsKnownRootAlias(axis.Root) || !TryGetRootDirectory(roots, axis.Root, out var rootDirectory))
                    continue;
                if (!TryResolveWithinRoot(rootDirectory, axis.Path, out var jobFull, out _, out _) || !File.Exists(jobFull))
                    continue;

                var jobDirRel = DirOf(axis.Path);
                var declaredInJobJson = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(jobFull));
                    if (doc.RootElement.TryGetProperty("scripts", out var scriptsEl) && scriptsEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in scriptsEl.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                                continue;
                            if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(item.GetString()!, out var cleanRel, out _))
                                continue;
                            var bundleRel = string.IsNullOrEmpty(jobDirRel) ? cleanRel : $"{jobDirRel}/{cleanRel}";
                            declaredInJobJson.Add(bundleRel);
                        }
                    }
                }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
                {
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-BINDING", $"{axis.Label}: cannot read .job.json scripts[]: {ex.Message}", axis.Path));
                    continue;
                }

                var indexedFiles = axis.Files.Select(static f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var scriptPath in declaredInJobJson)
                {
                    if (!indexedFiles.Contains(scriptPath))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-BINDING", $"{axis.Label}: script '{scriptPath}' declared in .job.json is missing from jobAxis files[].", axis.Path));
                }

                foreach (var indexedPath in indexedFiles)
                {
                    if (!declaredInJobJson.Contains(indexedPath))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-BINDING", $"{axis.Label}: folded file '{indexedPath}' is not referenced by .job.json scripts[].", axis.Path));
                }

                var jobDirFull = Path.GetDirectoryName(jobFull);
                if (!string.IsNullOrEmpty(jobDirFull) && Directory.Exists(jobDirFull))
                {
                    foreach (var csFull in Directory.EnumerateFiles(jobDirFull, "*.cs", SearchOption.AllDirectories))
                    {
                        var relToBundle = Path.GetRelativePath(roots.BundleRoot, csFull).Replace('\\', '/');
                        if (!indexedFiles.Contains(relToBundle))
                            findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-ORPHAN", $"{axis.Label}: unindexed orphan script on disk '{relToBundle}'.", relToBundle));
                    }
                }
            }
        }

        // 副本轴/职业轴关联：encounterId 必须存在；全部职业轴同 hash；hash 必须等于实际副本轴的 TimelineScheduleHash；折叠脚本 phaseIds 命中阶段图。
        var encounterByVariant = new Dictionary<string, PackEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var encounter in encounters)
        {
            if (!string.IsNullOrWhiteSpace(encounter.EncounterId) && !encounterByVariant.TryAdd(encounter.EncounterId, encounter))
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-ENCOUNTER-DUPLICATE", $"{encounter.Label}: duplicate encounterId '{encounter.EncounterId}'.", encounter.Path));
        }

        var actualHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var encounter in encounters)
        {
            if (string.IsNullOrWhiteSpace(encounter.EncounterId) || !IsKnownRootAlias(encounter.Root))
                continue;
            if (!TryGetRootDirectory(roots, encounter.Root, out var rootDirectory))
                continue;
            if (!TryResolveWithinRoot(rootDirectory, encounter.Path, out var fullPath, out _, out _) || !File.Exists(fullPath))
                continue;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(fullPath));
                var schedule = TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), fullPath);
                var actualHash = TimelineScheduleHash.Of(schedule);
                actualHashes[encounter.EncounterId] = actualHash;
                if (runL2)
                {
                    var phases = schedule.PhaseGraph?.Phases.Select(p => p.Id).ToHashSet(StringComparer.Ordinal) ?? [];
                    foreach (var axis in axes.Where(a => string.Equals(a.EncounterId, encounter.EncounterId, StringComparison.OrdinalIgnoreCase)))
                    {
                        foreach (var file in axis.Files)
                        {
                            foreach (var phase in file.PhaseIds)
                            {
                                if (phases.Count > 0 && !phases.Contains(phase))
                                    findings.Add(PackFinding(ValidationLevel.L2, "PACK-PHASE-REF", $"{axis.Label}: file '{file.Path}' phaseIds contains '{phase}' not present in encounterAxis '{encounter.EncounterId}' phaseGraph.", file.Path));
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-ENCOUNTER-READ", $"{encounter.Label}: cannot read schedule: {ex.Message}", encounter.Path));
            }
        }

        if (runL3)
        {
            foreach (var group in axes.GroupBy(a => a.EncounterId ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(group.Key))
                    continue;
                if (!encounterByVariant.ContainsKey(group.Key))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-ENCOUNTER-BINDING", $"jobAxis entries reference encounterId '{group.Key}' with no encounterAxis entry.", group.First().Path));
                var firstHash = group.First().EncounterHash;
                foreach (var axis in group.Skip(1))
                {
                    if (!string.Equals(axis.EncounterHash, firstHash, StringComparison.Ordinal))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-ENCOUNTER-HASH", $"{axis.Label}: encounterHash '{axis.EncounterHash}' differs from '{firstHash}' used by other axes of '{group.Key}'.", axis.Path));
                }

                if (actualHashes.TryGetValue(group.Key, out var actual))
                {
                    foreach (var axis in group)
                    {
                        if (!string.Equals(axis.EncounterHash, actual, StringComparison.Ordinal))
                            findings.Add(PackFinding(ValidationLevel.L3, "PACK-ENCOUNTER-HASH", $"{axis.Label}: encounterHash '{axis.EncounterHash}' does not match actual schedule hash '{actual}' of encounterId '{group.Key}'.", axis.Path));
                    }
                }
            }

            // strategy / waymark 与实际文件及 global/duties/manifest.json 绑定（L3）。
            var manifestDutyKeys = LoadManifestDutyKeys(ResolveManifestFilePath(entries, roots));
            foreach (var entry in entries.Where(e => e.Role is "strategy" or "waymark"))
            {
                if (manifestDutyKeys.Count > 0 && !manifestDutyKeys.Contains(entry.DutyKey))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-PRESET-BINDING", $"{entry.Label}: dutyKey not present in duties manifest."));
                if (!TryValidateRelativePath(entry.Path, out _, out _))
                    continue;
                if (!TryGetRootDirectory(roots, entry.Root, out var rootDirectory))
                    continue;
                if (!TryResolveWithinRoot(rootDirectory, entry.Path, out var fullPath, out _, out _) || !File.Exists(fullPath))
                    continue;
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(fullPath));
                    var arrayName = entry.Role == "strategy" ? "strategies" : "presets";
                    if (!doc.RootElement.TryGetProperty(arrayName, out var array) || array.ValueKind != JsonValueKind.Array)
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-PRESET-BINDING", $"{entry.Label}: file '{entry.Path}' has no {arrayName}[] array."));
                    else
                    {
                        var found = array.EnumerateArray().Any(item => string.Equals(GetString(item, "strategyId"), entry.StrategyId, StringComparison.OrdinalIgnoreCase));
                        if (!found)
                            findings.Add(PackFinding(ValidationLevel.L3, "PACK-PRESET-BINDING", $"{entry.Label}: strategyId '{entry.StrategyId}' not found in '{entry.Path}'."));
                    }

                    if (entry.Role == "waymark")
                    {
                        var actualMapId = GetUInt(doc.RootElement, "mapId");
                        if (entry.MapId is { } expected && actualMapId != expected)
                            findings.Add(PackFinding(ValidationLevel.L3, "PACK-PRESET-BINDING", $"{entry.Label}: mapId {expected} does not match file mapId {actualMapId?.ToString() ?? "null"}."));
                    }
                }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
                {
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-PRESET-BINDING", $"{entry.Label}: cannot read preset file: {ex.Message}"));
                }
            }
        }
    }

    private static string? ExpectedOverworldCategoryForKey(string dutyKey)
    {
        if (dutyKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase)) return "fate";
        if (dutyKey.StartsWith("hunt_", StringComparison.OrdinalIgnoreCase)) return "hunt";
        if (dutyKey.StartsWith("quest_", StringComparison.OrdinalIgnoreCase)) return "quest";
        if (dutyKey.StartsWith("goldsaucer_", StringComparison.OrdinalIgnoreCase)) return "goldsaucer";
        if (dutyKey.StartsWith("removed_", StringComparison.OrdinalIgnoreCase)) return "removed";
        return null;
    }

    private static void ValidateOverworldParity(List<PackEntry> entries, PackRoots roots, string packId, List<ValidationFinding> findings)
    {
        var registryEntries = entries.Where(e => e.Role == "static" && string.Equals(e.Variant, "overworld/registry", StringComparison.Ordinal)).ToList();
        var overworldScripts = entries.Where(e => e.Role == "overworldScript").ToList();
        if (registryEntries.Count == 0 && overworldScripts.Count == 0)
            return;

        if (!string.Equals(packId, "_official", StringComparison.Ordinal))
        {
            findings.Add(PackFinding(ValidationLevel.L3, "PACK-OVERWORLD", "static:overworld/registry and overworldScript are only allowed in official '_official' pack."));
            return;
        }

        if (registryEntries.Count != 1)
        {
            findings.Add(PackFinding(ValidationLevel.L3, "PACK-OVERWORLD-PARITY", $"expected exactly 1 static:overworld/registry entry, got {registryEntries.Count}."));
            return;
        }

        var registryPath = Path.Combine(roots.GlobalRoot, "overworld", "overworld.json");
        if (!File.Exists(registryPath))
        {
            findings.Add(PackFinding(ValidationLevel.L3, "PACK-OVERWORLD-PARITY", "global/overworld/overworld.json not found.", registryPath));
            return;
        }

        var byKey = new Dictionary<string, PackEntry>(StringComparer.OrdinalIgnoreCase);
        var seenDataIds = new HashSet<uint>();
        foreach (var ow in overworldScripts)
        {
            byKey[ow.DutyKey] = ow;
            if (ow.DataId is > 0 and var oid && !seenDataIds.Add(oid))
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-DUPLICATE-KEY", $"{ow.Label}: duplicate overworldScript dataId {oid}.", ow.Path));
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(registryPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("entries", out var jsonEntries)
                || jsonEntries.ValueKind != JsonValueKind.Array)
            {
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-OVERWORLD-PARITY", "global/overworld/overworld.json must contain entries[].", registryPath));
                return;
            }

            var jsonKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in jsonEntries.EnumerateArray())
            {
                var key = GetString(item, "entryKey");
                var dataId = GetUInt(item, "dataId");
                var maturity = GetString(item, "maturity");
                if (string.IsNullOrWhiteSpace(key))
                    continue;
                jsonKeys.Add(key);
                if (!byKey.TryGetValue(key, out var matched))
                {
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-OVERWORLD-PARITY", $"overworld.json entry '{key}' has no matching overworldScript in bucket-overworld.", registryPath));
                    continue;
                }

                if (dataId is > 0 && matched.DataId != dataId)
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-OVERWORLD-PARITY", $"{matched.Label}: dataId {matched.DataId?.ToString() ?? "null"} does not match overworld.json {dataId}.", matched.Path));
                if (!string.IsNullOrWhiteSpace(maturity) && !string.Equals(matched.Maturity, maturity, StringComparison.Ordinal))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-OVERWORLD-PARITY", $"{matched.Label}: maturity '{matched.Maturity ?? "null"}' does not match overworld.json '{maturity}'.", matched.Path));
            }

            foreach (var ow in overworldScripts)
            {
                if (!jsonKeys.Contains(ow.DutyKey))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-OVERWORLD-PARITY", $"{ow.Label}: overworldScript not present in overworld.json.", ow.Path));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            findings.Add(PackFinding(ValidationLevel.L3, "PACK-OVERWORLD-PARITY", $"cannot read overworld.json: {ex.Message}", registryPath));
        }
    }

    private static void RunTimelineLevels(List<PackEntry> entries, PackRoots roots, HashSet<ValidationLevel> requestedLevels, List<ValidationFinding> findings)
    {
        var encounters = entries.Where(e => e.Role == "encounterAxis").ToList();
        var encounterPathByVariant = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var encounter in encounters)
        {
            if (string.IsNullOrWhiteSpace(encounter.EncounterId) || !IsKnownRootAlias(encounter.Root))
                continue;
            if (!TryGetRootDirectory(roots, encounter.Root, out var rootDirectory))
                continue;
            if (!TryResolveWithinRoot(rootDirectory, encounter.Path, out var fullPath, out _, out _) || !File.Exists(fullPath))
                continue;
            encounterPathByVariant[encounter.EncounterId] = fullPath;
            var level = requestedLevels.Contains(ValidationLevel.L2) ? "L1,L2" : "L1";
            try
            {
                var report = TimelineValidatorRunner.Run(new ValidationRequest { EncounterPath = fullPath, Level = level });
                AddRunnerFindings(report, encounter.Label, findings);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-RUNNER", $"{encounter.Label}: timeline validation failed: {ex.Message}", fullPath));
            }
        }

        foreach (var axis in entries.Where(e => e.Role == "jobAxis"))
        {
            if (string.IsNullOrWhiteSpace(axis.EncounterId) || string.IsNullOrWhiteSpace(axis.AcrId))
                continue;
            if (!encounterPathByVariant.TryGetValue(axis.EncounterId, out var encounterPath))
                continue;
            if (!TryGetRootDirectory(roots, axis.Root, out var rootDirectory))
                continue;
            if (!TryResolveWithinRoot(rootDirectory, axis.Path, out var jobPath, out _, out _) || !File.Exists(jobPath))
                continue;
            try
            {
                // 仅 L1（结构与脚本引用/哈希）；L2 需要编译全部脚本（1576 份），L3–L5 由逐轴 Axis 验收。
                var report = TimelineValidatorRunner.Run(new ValidationRequest { EncounterPath = encounterPath, JobPath = jobPath, Level = "L1" });
                AddRunnerFindings(report, axis.Label, findings);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-RUNNER", $"{axis.Label}: timeline validation failed: {ex.Message}", jobPath));
            }
        }
    }

    private static void AddRunnerFindings(ValidationReport report, string label, List<ValidationFinding> findings)
    {
        foreach (var f in report.Findings)
        {
            if (f.Severity == ValidationSeverity.Info)
                continue;
            findings.Add(new ValidationFinding(f.Level, f.Severity, f.Code, $"{label}: {f.Message}", f.Location, f.Args));
        }
    }

    private static void ValidateForecasts(List<PackEntry> entries, PackRoots roots, bool runL1, bool runL2, bool runL3, List<ValidationFinding> findings)
    {
        var forecasts = entries.Where(e => e.Role == "forecast").ToList();
        var encounters = entries.Where(e => e.Role == "encounterAxis").ToDictionary(e => e.EncounterId ?? e.Variant, StringComparer.OrdinalIgnoreCase);
        foreach (var forecast in forecasts)
        {
            var encounterId = forecast.EncounterId ?? forecast.Variant;
            if (!encounters.TryGetValue(encounterId, out var encounter))
            {
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{forecast.Label}: no encounterAxis entry for encounterId '{encounterId}'.", forecast.Path));
                continue;
            }

            if (!IsKnownRootAlias(forecast.Root) || !TryGetRootDirectory(roots, forecast.Root, out var rootDirectory))
                continue;
            if (!TryResolveWithinRoot(rootDirectory, forecast.Path, out var forecastPath, out _, out _) || !File.Exists(forecastPath))
                continue;
            if (!IsKnownRootAlias(encounter.Root) || !TryGetRootDirectory(roots, encounter.Root, out var encounterRoot))
                continue;
            if (!TryResolveWithinRoot(encounterRoot, encounter.Path, out var encounterPath, out _, out _) || !File.Exists(encounterPath))
                continue;

            // L3 索引关联：Pack v2 副本轴为 encounter.json 时伴随文件为同目录 forecast.json。
            var expectedPath = ResolveExpectedForecastPath(encounterPath, encounterId);
            if (!string.Equals(Path.GetFullPath(expectedPath), Path.GetFullPath(forecastPath), StringComparison.OrdinalIgnoreCase))
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{forecast.Label}: forecast must be same-directory companion '{Path.GetFileName(expectedPath)}' of encounterAxis '{encounter.Path}'.", forecast.Path));

            TimelineSchedule schedule;
            try
            {
                using var encDoc = JsonDocument.Parse(File.ReadAllText(encounterPath));
                schedule = TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encounterPath);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-FORECAST-READ", $"{forecast.Label}: cannot read bound encounter schedule: {ex.Message}", encounterPath));
                continue;
            }

            var actualHash = TimelineScheduleHash.Of(schedule);
            if (runL3 && !string.Equals(forecast.EncounterHash, actualHash, StringComparison.Ordinal))
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-HASH", $"{forecast.Label}: entry encounterHash '{forecast.EncounterHash}' does not match actual schedule hash '{actualHash}'.", forecast.Path));
            if (runL3 && !string.Equals(forecast.DutyKey, encounter.DutyKey, StringComparison.OrdinalIgnoreCase))
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{forecast.Label}: dutyKey '{forecast.DutyKey}' does not match encounterAxis dutyKey '{encounter.DutyKey}'.", forecast.Path));

            string json;
            try
            {
                var info = new FileInfo(forecastPath);
                if (info.Length > 2 * 1024 * 1024)
                {
                    findings.Add(PackFinding(ValidationLevel.L1, "PACK-FORECAST-SIZE", $"{forecast.Label}: forecast exceeds 2 MiB limit.", forecast.Path));
                    continue;
                }

                json = File.ReadAllText(forecastPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-FORECAST-READ", $"{forecast.Label}: forecast read failed: {ex.Message}", forecast.Path));
                continue;
            }

            if (runL1)
            {
                if (!EncounterForecastDocument.TryParse(json, out var annotation, out var parseIssues, forecastPath) || annotation is null)
                {
                    foreach (var issue in parseIssues)
                        findings.Add(new ValidationFinding(ValidationLevel.L1, issue.IsError ? ValidationSeverity.Error : ValidationSeverity.Warning, "PACK-" + issue.Code, $"{forecast.Label}: {issue.Message}", forecastPath));
                    continue;
                }

                if (runL3)
                {
                    if (!string.Equals(annotation.EncounterId, encounterId, StringComparison.OrdinalIgnoreCase))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{forecast.Label}: annotation encounterId '{annotation.EncounterId}' != index encounterId '{encounterId}'.", forecastPath));
                    if (!string.Equals(annotation.DutyKey, forecast.DutyKey, StringComparison.OrdinalIgnoreCase))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{forecast.Label}: annotation dutyKey '{annotation.DutyKey}' != index dutyKey '{forecast.DutyKey}'.", forecastPath));
                    if (!string.Equals(annotation.EncounterHash, forecast.EncounterHash, StringComparison.OrdinalIgnoreCase))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-HASH", $"{forecast.Label}: annotation encounterHash '{annotation.EncounterHash}' != index entry '{forecast.EncounterHash}'.", forecastPath));
                }

                if (runL2)
                {
                    var bindIssues = EncounterForecastDocument.Bind(annotation, encounter.DutyKey, encounterId, actualHash, schedule, strategyId: null, out _);
                    foreach (var issue in bindIssues)
                        findings.Add(new ValidationFinding(ValidationLevel.L2, issue.IsError ? ValidationSeverity.Error : ValidationSeverity.Warning, "PACK-" + issue.Code, $"{forecast.Label}: {issue.Message}", forecastPath));
                }
            }
        }

        // 伴随文件存在于 encounter 目录时，索引必须有条目（L3 无损）。
        if (runL3)
        {
            foreach (var encounter in entries.Where(e => e.Role == "encounterAxis" && IsKnownRootAlias(e.Root)))
            {
                if (string.IsNullOrWhiteSpace(encounter.EncounterId))
                    continue;
                if (!TryGetRootDirectory(roots, encounter.Root, out var rootDirectory))
                    continue;
                if (!TryResolveWithinRoot(rootDirectory, encounter.Path, out var encounterPath, out _, out _))
                    continue;
                var companion = ResolveExpectedForecastPath(encounterPath, encounter.EncounterId);
                if (File.Exists(companion) && !forecasts.Any(f => string.Equals(f.EncounterId ?? f.Variant, encounter.EncounterId, StringComparison.OrdinalIgnoreCase)))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{encounter.Label}: companion '{Path.GetFileName(companion)}' exists but has no forecast index entry.", companion));
            }
        }
    }

    private static string ResolveExpectedForecastPath(string encounterPath, string encounterId)
    {
        var dir = Path.GetDirectoryName(encounterPath)!;
        var fileName = Path.GetFileName(encounterPath);
        return string.Equals(fileName, "encounter.json", StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(dir, "forecast.json")
            : Path.Combine(dir, $"{encounterId}.forecast.json");
    }

    private static HashSet<string> LoadOverworldKeys(string globalRoot)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var registry = Path.Combine(globalRoot, "overworld", "overworld.json");
            if (!File.Exists(registry))
                return keys;
            using var doc = JsonDocument.Parse(File.ReadAllText(registry));
            if (!doc.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
                return keys;
            foreach (var entry in entries.EnumerateArray())
            {
                var key = GetString(entry, "entryKey");
                if (!string.IsNullOrWhiteSpace(key))
                    keys.Add(key);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return keys;
    }

    /// <summary>duties manifest 的实际路径：索引中 static manifest 解析出的 bundle 路径；缺失时回退 <c>global/duties/manifest.json</c>。</summary>
    private static string ResolveManifestFilePath(IReadOnlyList<PackEntry> entries, PackRoots roots)
    {
        var manifest = entries.FirstOrDefault(e => e.Role == "static" && e.TableId == "manifest" && IsKnownRootAlias(e.Root));
        if (manifest is not null
            && TryGetRootDirectory(roots, manifest.Root, out var rootDirectory)
            && TryResolveWithinRoot(rootDirectory, manifest.Path, out var fullPath, out _, out _)
            && File.Exists(fullPath))
            return fullPath;
        return Path.Combine(roots.GlobalRoot, "duties", "manifest.json");
    }

    private static HashSet<string> LoadManifestDutyKeys(string manifestPath)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(manifestPath))
                return keys;
            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            if (!doc.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
                return keys;
            foreach (var entry in entries.EnumerateArray())
            {
                var key = GetString(entry, "dutyKey");
                if (!string.IsNullOrWhiteSpace(key))
                    keys.Add(key);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return keys;
    }

    private static bool IsOverworldKey(string dutyKey) =>
        dutyKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("hunt_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("goldsaucer_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("removed_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("quest_", StringComparison.OrdinalIgnoreCase);

    private static string DirOf(string relativePath)
    {
        var slash = relativePath.LastIndexOf('/');
        return slash > 0 ? relativePath[..slash] : string.Empty;
    }

    private static bool TryValidateRelativePath(string? path, out string code, out string message)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            code = "PACK-PATH-INVALID";
            message = "path is empty";
            return false;
        }

        if (path.Any(char.IsControl) || path.Contains('\\') || path.Contains(':'))
        {
            code = "PACK-PATH-INVALID";
            message = "path must use '/' separators and contain no control characters or ':'.";
            return false;
        }

        if (path.StartsWith('/') || (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':'))
        {
            code = "PACK-PATH-ABSOLUTE";
            message = "absolute paths are forbidden in pack entries.";
            return false;
        }

        foreach (var segment in path.Split('/'))
        {
            if (segment.Length == 0 || segment == ".")
            {
                code = "PACK-PATH-INVALID";
                message = "path contains an empty or '.' segment.";
                return false;
            }

            if (segment == "..")
            {
                code = "PACK-PATH-TRAVERSAL";
                message = "path contains a '..' traversal segment.";
                return false;
            }

            if (segment.EndsWith('.') || segment.EndsWith(' '))
            {
                code = "PACK-PATH-INVALID";
                message = $"path segment '{segment}' ends with a dot or space.";
                return false;
            }

            var trimmed = segment.TrimEnd(' ', '.');
            var dot = trimmed.IndexOf('.');
            var stem = dot >= 0 ? trimmed[..dot] : trimmed;
            if (DeviceNames.Contains(stem.Trim()))
            {
                code = "PACK-DEVICE-NAME";
                message = $"path segment '{segment}' is a reserved Windows device name.";
                return false;
            }
        }

        code = string.Empty;
        message = string.Empty;
        return true;
    }

    private static bool TryResolveWithinRoot(string rootDirectory, string relativePath, out string fullPath, out string code, out string message)
    {
        fullPath = string.Empty;
        if (!TryValidateRelativePath(relativePath, out code, out message))
            return false;
        var rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory));
        var candidate = Path.GetFullPath(Path.Combine(rootFull, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!string.Equals(candidate, rootFull, StringComparison.OrdinalIgnoreCase)
            && !candidate.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            code = "PACK-PATH-TRAVERSAL";
            message = $"resolved path escapes root '{rootDirectory}'.";
            return false;
        }

        var cursor = rootFull;
        foreach (var segment in relativePath.Split('/'))
        {
            cursor = Path.Combine(cursor, segment);
            if (!File.Exists(cursor) && !Directory.Exists(cursor))
                break;
            try
            {
                if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                {
                    code = "PACK-SYMLINK-ESCAPE";
                    message = $"path segment '{segment}' is a symbolic link/reparse point inside the content root.";
                    return false;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                code = "PACK-PATH-INVALID";
                message = $"cannot inspect path segment '{segment}': {ex.Message}";
                return false;
            }
        }

        fullPath = candidate;
        code = string.Empty;
        message = string.Empty;
        return true;
    }

    private static string Sha256File(string fullPath)
    {
        using var stream = File.OpenRead(fullPath);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static string ComputeScriptGroupHash(IEnumerable<FileRef> files)
    {
        var builder = new StringBuilder();
        foreach (var file in files.OrderBy(f => f.Path, StringComparer.Ordinal))
            builder.Append(file.Path).Append('\0').Append(file.Sha256).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }

    private static bool IsSha256Hex(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool IsHex16(string? value) => value is { Length: 16 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static List<string> ReadStringList(JsonElement element, string name)
    {
        var result = new List<string>();
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
            return result;
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                result.Add(item.GetString()!);
        }

        return result;
    }

    private static List<uint> ReadUIntList(JsonElement element, string name)
    {
        var result = new List<uint>();
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
            return result;
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetUInt32(out var number))
                result.Add(number);
        }

        return result;
    }

    private static string? GetString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? GetInt(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            return null;
        return value.TryGetInt32(out var result) ? result : null;
    }

    private static uint? GetUInt(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            return null;
        return value.TryGetUInt32(out var result) ? result : null;
    }
}
