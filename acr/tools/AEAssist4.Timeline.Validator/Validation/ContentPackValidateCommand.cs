using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// <c>validate --pack &lt;dir&gt;</c>：对逻辑索引及双根内容做分层校验。
/// <list type="bullet">
/// <item>PACK/L1：索引 schema/字段、受限根别名、根内相对路径与越界/设备名/符号链接、文件存在性、SHA-256、角色关联键、重复键/同源冲突、overworld 拒绝；</item>
/// <item>PACK/L2：副本轴 phaseGraph（TimelineValidatorRunner L1+L2）、flow Script 节点步骤/超时、forecast v1 的 phaseId/槽位/时间绑定（EncounterForecastDocument.Bind）；</item>
/// <item>PACK/L3：索引关联（jobAxis↔encounterAxis 的 encounterHash/phaseIds、jobScript↔jobAxis↔scripts[]、flow↔flowScript、forecast↔encounterAxis/索引条目、strategy/waymark 与实际文件/清单、静态表）；</item>
/// <item>额外对 273 个 jobAxis 运行 TimelineValidatorRunner L1（结构/脚本引用/哈希，不编译 L4/L5；L3–L5 由逐轴 Axis 验证）。</item>
/// </list>
/// 保持旧 <c>--encounter/--job/--file</c> 路径不变。
/// </summary>
internal static class ContentPackValidateCommand
{
    private const string ExpectedSchema = "aeassist4-content-pack-v1";
    private const int ExpectedSchemaVersion = 1;
    private const string ExpectedShardSchema = "aeassist4-content-pack-shard-v1";
    private const int ExpectedShardSchemaVersion = 1;

    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static readonly HashSet<string> KnownRoles = new(StringComparer.Ordinal)
    {
        "encounterScript", "encounterAxis", "jobAxis", "jobScript", "forecast", "flow", "flowScript", "strategy", "waymark", "static",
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
        public string? EncounterHash;
        public string? ScriptKey;
        public string? StrategyId;
        public string? TableId;
        public uint? TerritoryId;
        public uint? CfcId;
        public uint? MapId;
        public string? UnknownStepResult;
        public List<string> ScriptSteps = [];
        public List<string> Scripts = [];
        public List<string> PhaseIds = [];
        public List<FlowNode> ScriptNodes = [];
        public string? ShardId;
        public List<FileRef> Files = [];

        public string Label =>
            $"{(string.IsNullOrWhiteSpace(ShardId) ? string.Empty : $"shard={ShardId} ")}entries[{Index}] (dutyKey={DutyKey}, role={Role}, variant={Variant}, path={Path})";
    }

    private sealed record FileRef(string Path, string Sha256);

    private sealed record FlowNode(string Id, string ScriptKey, string ScriptStep, int? ScriptTimeoutSec);

    private sealed record PackRoots(string BundleRoot)
    {
        public string DutiesRoot => Path.Combine(BundleRoot, "duties");
        public string TimelineRoot => Path.Combine(BundleRoot, "timeline");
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

    /// <summary>执行 pack 校验。</summary>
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
        if (!Directory.Exists(Path.Combine(packDir, "duties")) || !Directory.Exists(Path.Combine(packDir, "timeline")))
        {
            Console.Error.WriteLine("error: --pack requires full bundle layout: expected '<pack>/duties' and '<pack>/timeline'.");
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

        var shardCount = 0;
        if (!File.Exists(packPath))
        {
            allFindings.Add(PackFinding(ValidationLevel.L1, "PACK-MANIFEST-MISSING", $"pack.json not found under '{packDir}'.", packPath));
        }
        else if (!TryLoadPack(packPath, roots, entries, allFindings, out packId, out shardCount))
        {
            // 解析失败仍输出报告与错误。
        }

        if (entries.Count > 0)
        {
            if (runL1)
                ValidateEntityFiles(entries, roots, allFindings);
            if (runL2 || runL3)
                ValidateCrossReferences(entries, roots, runL2, runL3, allFindings);

            // 副本轴：L1+L2（含同目录 forecast 伴随的 L1 校验）；job 轴：仅 L1（不编译，避免在 pack 模式触发 1576 份脚本编译）。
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
        var shardLabel = shardCount > 0 ? $" shards={shardCount}" : string.Empty;
        Console.WriteLine($"PACK {(passed ? "PASS" : "FAIL")} packId={packId}{shardLabel} entries={entries.Count} ({string.Join(", ", roleCounts)}) levels=[{string.Join(",", levels)}] errors={errorCount} warnings={warningCount}");
        Console.WriteLine("PACK coverage: micro-index/manifest L1-L3 + encounter axes L1-L2 (incl forecast companion) + job axes L1; L4/L5 and job L2/L3 capability scripts are validated via per-axis `validate --level=all --encounter ... --job ...`.");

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

    private static bool TryLoadPack(string packPath, PackRoots roots, List<PackEntry> entries, List<ValidationFinding> findings, out string packId, out int shardCount)
    {
        packId = string.Empty;
        shardCount = 0;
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
            var priority = GetInt(root, "priority");

            if (!string.Equals(schema, ExpectedSchema, StringComparison.Ordinal))
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-SCHEMA", $"schema must be '{ExpectedSchema}', got '{schema ?? "<missing>"}'.", packPath));
            if (schemaVersion != ExpectedSchemaVersion)
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-SCHEMA", $"schemaVersion must be {ExpectedSchemaVersion}, got '{schemaVersion?.ToString() ?? "<missing>"}'.", packPath));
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

            if (!root.TryGetProperty("entries", out var entriesElement) || entriesElement.ValueKind != JsonValueKind.Array)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-FIELD", "entries must be an array.", packPath));
                return false;
            }

            var overworldKeys = LoadOverworldKeys(roots.DutiesRoot);
            var index = 0;
            foreach (var element in entriesElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    findings.Add(PackFinding(ValidationLevel.L1, "PACK-ENTRY", $"entries[{index}] must be an object.", packPath));
                    index++;
                    continue;
                }

                var entry = ParseEntry(element, index, sourceId, packPath, roots, overworldKeys, findings, shardId: null);
                entries.Add(entry);
                index++;
            }

            if (root.TryGetProperty("shards", out var shardsElement))
            {
                shardCount = LoadAndValidateShards(shardsElement, packId, sourceId, packPath, roots, overworldKeys, entries, findings);
            }
        }

        return true;
    }

    private static int LoadAndValidateShards(
        JsonElement shardsElement,
        string packId,
        string sourceId,
        string packPath,
        PackRoots roots,
        HashSet<string> overworldKeys,
        List<PackEntry> entries,
        List<ValidationFinding> findings)
    {
        if (shardsElement.ValueKind != JsonValueKind.Array)
        {
            findings.Add(PackFinding(ValidationLevel.L1, "PACK-FIELD", "shards must be an array when present.", packPath));
            return 0;
        }

        var loaded = 0;
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var shardIndex = 0;
        foreach (var element in shardsElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-SHARD", $"shards[{shardIndex}] must be an object.", packPath));
                shardIndex++;
                continue;
            }

            var id = GetString(element, "id") ?? string.Empty;
            var shardPath = GetString(element, "path") ?? string.Empty;
            var sha256 = GetString(element, "sha256") ?? string.Empty;
            var entryCount = GetInt(element, "entryCount");
            var label = $"shards[{shardIndex}] ({(string.IsNullOrWhiteSpace(id) ? "?" : id)})";
            void ShardErr(string code, string message) =>
                findings.Add(PackFinding(ValidationLevel.L1, code, $"{label}: {message}", shardPath.Length > 0 ? shardPath : packPath));

            var valid = true;
            if (string.IsNullOrWhiteSpace(id))
            {
                ShardErr("PACK-SHARD", "shard id is required.");
                valid = false;
            }
            else if (!seenIds.Add(id))
            {
                ShardErr("PACK-SHARD-DUPLICATE", $"duplicate shard id '{id}'.");
                valid = false;
            }

            if (!TryValidateRelativePath(shardPath, out var pathCode, out var pathMessage))
            {
                ShardErr(pathCode, pathMessage);
                valid = false;
            }
            else if (!shardPath.StartsWith("shards/", StringComparison.Ordinal))
            {
                ShardErr("PACK-SHARD", $"shard path '{shardPath}' must start with 'shards/'.");
                valid = false;
            }
            else if (!seenPaths.Add(shardPath))
            {
                ShardErr("PACK-SHARD-DUPLICATE", $"duplicate shard path '{shardPath}'.");
                valid = false;
            }

            if (!IsSha256Hex(sha256))
            {
                ShardErr("PACK-HASH-FORMAT", "shard sha256 must be 64 lowercase hex characters.");
                valid = false;
            }

            if (entryCount is null or < 0)
            {
                ShardErr("PACK-SHARD", "shard entryCount must be a non-negative integer.");
                valid = false;
            }

            var roles = ReadStringList(element, "roles");
            if (roles.Count == 0)
            {
                ShardErr("PACK-SHARD", "shard roles[] must be non-empty.");
                valid = false;
            }
            else
            {
                foreach (var role in roles)
                {
                    if (!KnownRoles.Contains(role))
                    {
                        ShardErr("PACK-ROLE", $"shard declares unknown role '{role}'.");
                        valid = false;
                    }
                }
            }

            var dutyKeys = ReadStringList(element, "dutyKeys");
            var territoryIds = ReadUIntList(element, "territoryIds");
            var encounterIds = ReadStringList(element, "encounterIds");
            var acrIds = ReadStringList(element, "acrIds");

            if (!valid)
            {
                shardIndex++;
                continue;
            }

            if (!TryResolveWithinRoot(roots.BundleRoot, shardPath, out var shardFull, out var resolveCode, out var resolveMessage))
            {
                ShardErr(resolveCode, resolveMessage);
                shardIndex++;
                continue;
            }

            if (!File.Exists(shardFull))
            {
                ShardErr("PACK-SHARD-MISSING", $"shard file not found: {shardPath}");
                shardIndex++;
                continue;
            }

            var actualHash = Sha256File(shardFull);
            if (!string.Equals(actualHash, sha256, StringComparison.Ordinal))
            {
                ShardErr("PACK-SHARD-HASH", $"shard hash mismatch (expected {sha256}, actual {actualHash}).");
                shardIndex++;
                continue;
            }

            JsonDocument shardDoc;
            try
            {
                shardDoc = JsonDocument.Parse(File.ReadAllText(shardFull));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                ShardErr("PACK-SHARD-JSON", $"shard cannot be parsed: {ex.Message}");
                shardIndex++;
                continue;
            }

            using (shardDoc)
            {
                var shardRoot = shardDoc.RootElement;
                if (shardRoot.ValueKind != JsonValueKind.Object)
                {
                    ShardErr("PACK-SHARD-JSON", "shard root must be an object.");
                    shardIndex++;
                    continue;
                }

                var shardSchema = GetString(shardRoot, "schema");
                var shardSchemaVersion = GetInt(shardRoot, "schemaVersion");
                var shardPackId = GetString(shardRoot, "packId");
                var shardSourceId = GetString(shardRoot, "sourceId");
                var shardId = GetString(shardRoot, "shardId");
                if (!string.Equals(shardSchema, ExpectedShardSchema, StringComparison.Ordinal))
                    ShardErr("PACK-SCHEMA", $"shard schema must be '{ExpectedShardSchema}', got '{shardSchema ?? "<missing>"}'.");
                if (shardSchemaVersion != ExpectedShardSchemaVersion)
                    ShardErr("PACK-SCHEMA", $"shard schemaVersion must be {ExpectedShardSchemaVersion}, got '{shardSchemaVersion?.ToString() ?? "<missing>"}'.");
                if (!string.Equals(shardPackId, packId, StringComparison.Ordinal))
                    ShardErr("PACK-SHARD-SCOPE", $"shard packId '{shardPackId}' does not match pack '{packId}'.");
                if (!string.Equals(shardSourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                    ShardErr("PACK-SHARD-SCOPE", $"shard sourceId '{shardSourceId}' does not match pack sourceId '{sourceId}'.");
                if (!string.Equals(shardId, id, StringComparison.Ordinal))
                    ShardErr("PACK-SHARD-SCOPE", $"shard shardId '{shardId}' does not match descriptor id '{id}'.");

                if (!shardRoot.TryGetProperty("entries", out var shardEntriesElement) || shardEntriesElement.ValueKind != JsonValueKind.Array)
                {
                    ShardErr("PACK-SHARD", "shard entries must be an array.");
                    shardIndex++;
                    continue;
                }

                var roleSet = new HashSet<string>(roles, StringComparer.Ordinal);
                var dutyKeySet = dutyKeys.Count > 0 ? new HashSet<string>(dutyKeys, StringComparer.OrdinalIgnoreCase) : null;
                var territorySet = territoryIds.Count > 0 ? new HashSet<uint>(territoryIds) : null;
                var encounterSet = encounterIds.Count > 0 ? new HashSet<string>(encounterIds, StringComparer.OrdinalIgnoreCase) : null;
                var acrSet = acrIds.Count > 0 ? new HashSet<string>(acrIds, StringComparer.OrdinalIgnoreCase) : null;

                var localIndex = 0;
                foreach (var entryElement in shardEntriesElement.EnumerateArray())
                {
                    if (entryElement.ValueKind != JsonValueKind.Object)
                    {
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-ENTRY", $"shard={id} entries[{localIndex}] must be an object.", shardPath));
                        localIndex++;
                        continue;
                    }

                    var entry = ParseEntry(entryElement, localIndex, sourceId, shardPath, roots, overworldKeys, findings, shardId: id);
                    if (!roleSet.Contains(entry.Role))
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-SHARD-SCOPE", $"{entry.Label}: entry role '{entry.Role}' is not declared in shard roles[].", shardPath));
                    if (dutyKeySet is not null && !dutyKeySet.Contains(entry.DutyKey))
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-SHARD-SCOPE", $"{entry.Label}: entry dutyKey '{entry.DutyKey}' is not declared in shard dutyKeys[].", shardPath));
                    if (territorySet is not null && entry.TerritoryId is { } tid && tid != 0 && !territorySet.Contains(tid))
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-SHARD-SCOPE", $"{entry.Label}: entry territoryId {tid} is not declared in shard territoryIds[].", shardPath));
                    if (encounterSet is not null && !string.IsNullOrWhiteSpace(entry.EncounterId) && !encounterSet.Contains(entry.EncounterId))
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-SHARD-SCOPE", $"{entry.Label}: entry encounterId '{entry.EncounterId}' is not declared in shard encounterIds[].", shardPath));
                    if (acrSet is not null && !string.IsNullOrWhiteSpace(entry.AcrId) && !acrSet.Contains(entry.AcrId))
                        findings.Add(PackFinding(ValidationLevel.L1, "PACK-SHARD-SCOPE", $"{entry.Label}: entry acrId '{entry.AcrId}' is not declared in shard acrIds[].", shardPath));
                    entries.Add(entry);
                    localIndex++;
                }

                if (localIndex != entryCount!.Value)
                    ShardErr("PACK-SHARD-COUNT", $"shard entryCount mismatch (declared {entryCount.Value}, actual {localIndex}).");
            }

            loaded++;
            shardIndex++;
        }

        return loaded;
    }

    private static PackEntry ParseEntry(JsonElement element, int index, string packSourceId, string packPath, PackRoots roots, HashSet<string> overworldKeys, List<ValidationFinding> findings, string? shardId)
    {
        var entry = new PackEntry
        {
            Index = index,
            ShardId = shardId,
            DutyKey = GetString(element, "dutyKey") ?? string.Empty,
            Role = GetString(element, "role") ?? string.Empty,
            Variant = GetString(element, "variant") ?? string.Empty,
            Root = GetString(element, "root") ?? string.Empty,
            Path = GetString(element, "path") ?? string.Empty,
            Sha256 = GetString(element, "sha256") ?? string.Empty,
            SourceId = GetString(element, "sourceId") ?? packSourceId,
            EncounterId = GetString(element, "encounterId"),
            AcrId = GetString(element, "acrId"),
            EncounterHash = GetString(element, "encounterHash"),
            ScriptKey = GetString(element, "scriptKey"),
            StrategyId = GetString(element, "strategyId"),
            TableId = GetString(element, "tableId"),
            TerritoryId = GetUInt(element, "territoryId"),
            CfcId = GetUInt(element, "cfcId"),
            MapId = GetUInt(element, "mapId"),
            UnknownStepResult = GetString(element, "unknownStepResult"),
            ScriptSteps = ReadStringList(element, "scriptSteps"),
            Scripts = ReadStringList(element, "scripts"),
            PhaseIds = ReadStringList(element, "phaseIds"),
        };

        void Err(string code, string message) =>
            findings.Add(PackFinding(ValidationLevel.L1, code, $"{entry.Label}: {message}", packPath));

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

        if (!TryValidateRelativePath(entry.Path, out var pathCode, out var pathMessage))
            Err(pathCode, pathMessage);

        var rootValid = IsKnownRootAlias(entry.Root);
        string? fullPath = null;
        if (rootValid && TryGetRootDirectory(roots, entry.Root, out var rootDirectory))
        {
            var pathValid = TryValidateRelativePath(entry.Path, out _, out _);
            if (pathValid)
            {
                if (TryResolveWithinRoot(rootDirectory, entry.Path, out var resolved, out var resolveCode, out var resolveMessage))
                    fullPath = resolved;
                else
                    Err(resolveCode, resolveMessage);
            }
        }

        // bundle 是唯一物理根；逻辑根内路径用于 overworld 判定（duties/overworld 或 duties/scripts/... 不得绕过）。
        var logicalPath = entry.Path;
        var underDutiesLogicalRoot = entry.Path.StartsWith("duties/", StringComparison.OrdinalIgnoreCase);
        if (underDutiesLogicalRoot)
        {
            logicalPath = entry.Path["duties/".Length..];
        }
        else if (entry.Path.StartsWith("timeline/", StringComparison.OrdinalIgnoreCase))
        {
            logicalPath = entry.Path["timeline/".Length..];
        }

        if ((underDutiesLogicalRoot && logicalPath.StartsWith("overworld/", StringComparison.OrdinalIgnoreCase)) || overworldKeys.Contains(entry.DutyKey) || IsOverworldKey(entry.DutyKey))
            Err("PACK-OVERWORLD", "overworld registry/scripts are unverified legacy-only content and must not be indexed.");

        if (!IsSha256Hex(entry.Sha256))
            Err("PACK-HASH-FORMAT", "sha256 must be 64 lowercase hex characters.");

        // 读取角色关联键与文件列表（无则空）。
        if (element.TryGetProperty("scriptNodes", out var nodesElement) && nodesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var node in nodesElement.EnumerateArray())
            {
                entry.ScriptNodes.Add(new FlowNode(GetString(node, "id") ?? string.Empty, GetString(node, "scriptKey") ?? string.Empty, GetString(node, "scriptStep") ?? string.Empty, GetInt(node, "scriptTimeoutSec")));
            }
        }

        if (element.TryGetProperty("files", out var filesElement) && filesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var file in filesElement.EnumerateArray())
            {
                var filePath = GetString(file, "path") ?? string.Empty;
                var fileSha = GetString(file, "sha256") ?? string.Empty;
                if (string.IsNullOrWhiteSpace(filePath) || !IsSha256Hex(fileSha))
                    Err("PACK-FILES", "files[] entry requires path and 64-hex sha256.");
                entry.Files.Add(new FileRef(filePath, fileSha));
            }
        }

        // 角色键检查（索引级 L1）。
        switch (entry.Role)
        {
            case "encounterScript":
                if (entry.Files.Count == 0)
                    Err("PACK-FILES", "encounterScript requires non-empty files[].");
                if (!string.Equals(element.TryGetProperty("scriptDirectory", out var sd) ? sd.GetString() : null, entry.Path, StringComparison.Ordinal))
                    Err("PACK-ROLE-KEY", "encounterScript requires scriptDirectory == path.");
                foreach (var file in entry.Files)
                {
                    if (!file.Path.StartsWith(entry.Path + "/", StringComparison.Ordinal))
                        Err("PACK-FILES", $"file '{file.Path}' is outside scriptDirectory '{entry.Path}'.");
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
                if (entry.Scripts.Count == 0)
                    Err("PACK-ROLE-KEY", "jobAxis requires non-empty scripts[].");
                break;
            case "jobScript":
                if (string.IsNullOrWhiteSpace(entry.AcrId) || string.IsNullOrWhiteSpace(entry.EncounterId))
                    Err("PACK-ROLE-KEY", "jobScript requires acrId and encounterId.");
                if (!string.IsNullOrWhiteSpace(entry.AcrId) && !entry.Variant.StartsWith(entry.AcrId + "/", StringComparison.OrdinalIgnoreCase))
                    Err("PACK-ROLE-KEY", "jobScript variant must be '<acrId>/<scriptGroup>'.");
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

        // 规范化绝对路径不存入模型；保留在局部由 L1 文件校验统一重算哈希/存在性。
        _ = fullPath;

        // 重复键/同源冲突（索引级）。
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
                    Err("PACK-DUPLICATE-KEY", $"duplicate (sourceId,dutyKey,role,variant); first at entries[{first.Index}].");
                    if (!string.Equals(first.Sha256, entry.Sha256, StringComparison.Ordinal)
                        || !string.Equals(first.Path, entry.Path, StringComparison.Ordinal)
                        || !string.Equals(first.Root, entry.Root, StringComparison.Ordinal))
                        Err("PACK-SAME-SOURCE-CONFLICT", $"duplicate identity differs from entries[{first.Index}] content/binding.");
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
                        Err("PACK-SAME-SOURCE-CONFLICT", $"path '{entry.Path}' claimed with different sha256 (first at entries[{firstPath.Index}]).");
                    else if (!sameIdentity && entry.Role is not ("strategy" or "waymark"))
                        Err("PACK-SAME-SOURCE-CONFLICT", $"path '{entry.Path}' mapped to multiple identities (first at entries[{firstPath.Index}]).");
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

            if (entry.Role == "encounterScript")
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
        var scripts = entries.Where(e => e.Role == "jobScript").ToList();
        var encounters = entries.Where(e => e.Role == "encounterAxis").ToList();

        // flow Script 节点 ↔ flowScript 步骤/超时/失败分支（L2）。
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

        // jobAxis.scripts[] ↔ jobScript 闭合（L3）。
        var scriptByBinding = new Dictionary<string, PackEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var script in scripts)
        {
            var key = $"{script.DutyKey}\u0000{script.AcrId}\u0000{script.Path}";
            if (!scriptByBinding.TryAdd(key, script))
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-DUPLICATE", $"{script.Label}: duplicate jobScript binding for '{script.Path}'.", script.Path));
        }

        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var axis in axes)
        {
            foreach (var scriptPath in axis.Scripts)
            {
                var key = $"{axis.DutyKey}\u0000{axis.AcrId}\u0000{scriptPath}";
                if (!scriptByBinding.TryGetValue(key, out var script))
                {
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-BINDING", $"{axis.Label}: script '{scriptPath}' has no jobScript entry.", axis.Path));
                    continue;
                }

                referenced.Add(key);
                var expectedVariant = $"{axis.AcrId}/{StemOf(scriptPath)}";
                if (!string.Equals(script.Variant, expectedVariant, StringComparison.OrdinalIgnoreCase))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-BINDING", $"{script.Label}: variant should be '{expectedVariant}' for '{scriptPath}'.", script.Path));
            }
        }

        foreach (var script in scripts)
        {
            var key = $"{script.DutyKey}\u0000{script.AcrId}\u0000{script.Path}";
            if (!referenced.Contains(key))
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-BINDING", $"{script.Label}: jobScript is not referenced by any jobAxis scripts[].", script.Path));
        }

        // 副本轴/职业轴关联：encounterId 必须存在；21 轴同 hash；hash 必须等于实际副本轴的 TimelineScheduleHash。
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
                // 索引中记录的职业脚本阶段必须命中 phaseGraph（L2）。
                var phases = schedule.PhaseGraph?.Phases.Select(p => p.Id).ToHashSet(StringComparer.Ordinal) ?? [];
                foreach (var script in scripts.Where(s => string.Equals(s.EncounterId, encounter.EncounterId, StringComparison.OrdinalIgnoreCase)))
                {
                    foreach (var phase in script.PhaseIds)
                    {
                        if (phases.Count > 0 && !phases.Contains(phase))
                            findings.Add(PackFinding(ValidationLevel.L2, "PACK-PHASE-REF", $"{script.Label}: phaseIds contains '{phase}' not present in encounterAxis '{encounter.EncounterId}' phaseGraph.", script.Path));
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-ENCOUNTER-READ", $"{encounter.Label}: cannot read schedule: {ex.Message}", encounter.Path));
            }
        }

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

        // strategy / waymark 与实际文件及 duties manifest 绑定（L3）。
        var manifestDutyKeys = LoadManifestDutyKeys(ResolveManifestDutiesRoot(entries, roots));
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

            if (!IsKnownRootAlias(forecast.Root))
                continue;
            if (!TryGetRootDirectory(roots, forecast.Root, out var rootDirectory))
                continue;
            if (!TryResolveWithinRoot(rootDirectory, forecast.Path, out var forecastPath, out _, out _) || !File.Exists(forecastPath))
                continue;
            if (!IsKnownRootAlias(encounter.Root))
                continue;
            if (!TryGetRootDirectory(roots, encounter.Root, out var encounterRoot))
                continue;
            if (!TryResolveWithinRoot(encounterRoot, encounter.Path, out var encounterPath, out _, out _) || !File.Exists(encounterPath))
                continue;

            // L3 索引关联：同目录同名伴随；index dutyKey/encounterId/encounterHash 一致。
            var expectedPath = Path.Combine(Path.GetDirectoryName(encounterPath)!, $"{encounterId}.forecast.json");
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
                    // Bind 校验哈希、阶段 phaseId、槽位、窗口字段与时间范围；其 phaseId/事件引用即 forecast L2 语义。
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
                var companion = Path.Combine(Path.GetDirectoryName(encounterPath)!, $"{encounter.EncounterId}.forecast.json");
                if (File.Exists(companion) && !forecasts.Any(f => string.Equals(f.EncounterId ?? f.Variant, encounter.EncounterId, StringComparison.OrdinalIgnoreCase)))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{encounter.Label}: companion '{Path.GetFileName(companion)}' exists but has no forecast index entry.", companion));
            }
        }
    }

    private static HashSet<string> LoadOverworldKeys(string dutiesRoot)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var registry = Path.Combine(dutiesRoot, "overworld", "overworld.json");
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

    /// <summary>duties manifest 的实际所在根：索引中 static manifest 解析出的 bundle 路径；缺失时取包根 duties。</summary>
    private static string ResolveManifestDutiesRoot(IReadOnlyList<PackEntry> entries, PackRoots roots)
    {
        var manifest = entries.FirstOrDefault(e => e.Role == "static" && e.TableId == "manifest" && IsKnownRootAlias(e.Root));
        if (manifest is not null
            && TryGetRootDirectory(roots, manifest.Root, out var rootDirectory)
            && TryResolveWithinRoot(rootDirectory, manifest.Path, out var fullPath, out _, out _)
            && File.Exists(fullPath))
            return Path.GetDirectoryName(fullPath) ?? roots.DutiesRoot;
        return roots.DutiesRoot;
    }

    private static HashSet<string> LoadManifestDutyKeys(string dutiesRoot)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var manifest = Path.Combine(dutiesRoot, "manifest.json");
            if (!File.Exists(manifest))
                return keys;
            using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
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

    private static string StemOf(string path)
    {
        var slash = path.LastIndexOf('/');
        var name = slash >= 0 ? path[(slash + 1)..] : path;
        return name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? name[..^3] : name;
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
