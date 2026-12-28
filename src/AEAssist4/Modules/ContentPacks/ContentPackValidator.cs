using System.Text.Json;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包索引校验（宿主侧）：解析 <c>pack.json</c> 并逐条校验字段、角色关联键、受限根别名、
/// 根内路径与符号链接逃逸、文件存在性与 SHA-256、重复键/同源冲突、流程与职业轴的交叉引用；
/// 任何问题都按条目定位（entries[i] + dutyKey/role/variant/path）返回，绝不部分放行一个损坏的包。
/// </summary>
public static class ContentPackValidator
{
    /// <summary>本实现支持的清单 schema 字符串。</summary>
    public const string ExpectedSchema = "aeassist4-content-pack-v1";

    /// <summary>本实现支持的清单 schema 版本。</summary>
    public const int ExpectedSchemaVersion = 1;

    /// <summary>本实现支持的分片清单 schema 字符串。</summary>
    public const string ExpectedShardSchema = "aeassist4-content-pack-shard-v1";

    /// <summary>本实现支持的分片清单 schema 版本。</summary>
    public const int ExpectedShardSchemaVersion = 1;

    /// <summary>校验包目录下的 <c>pack.json</c>。</summary>
    public static ContentPackValidationResult Validate(
        string packDirectory,
        ContentPackRoots roots,
        string? expectedSourceId = null,
        ContentPackValidationMode mode = ContentPackValidationMode.Full)
        => ValidateCore(packDirectory, roots, expectedSourceId, mode, preloadedOverworldKeys: null);

    internal static ContentPackValidationResult ValidateCore(
        string packDirectory,
        ContentPackRoots roots,
        string? expectedSourceId,
        ContentPackValidationMode mode,
        HashSet<string>? preloadedOverworldKeys)
    {
        var verifyFiles = mode == ContentPackValidationMode.Full;
        var issues = new List<ContentPackValidationIssue>();
        var entries = new List<ContentPackEntry>();
        var shards = new List<ContentPackShardDescriptor>();
        var packPath = Path.Combine(packDirectory, "pack.json");
        if (!File.Exists(packPath))
        {
            issues.Add(new ContentPackValidationIssue("PACK_NOT_FOUND", $"pack.json not found under '{packDirectory}'."));
            return new ContentPackValidationResult(null, null, null, null, null, null, null, entries, issues, shards);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllText(packPath));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            issues.Add(new ContentPackValidationIssue("PACK_INVALID_JSON", $"pack.json cannot be parsed: {ex.Message}"));
            return new ContentPackValidationResult(null, null, null, null, null, null, null, entries, issues, shards);
        }

        using (document)
        {
            var rootElement = document.RootElement;
            if (rootElement.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackValidationIssue("PACK_INVALID_JSON", "pack.json root must be a JSON object."));
                return new ContentPackValidationResult(null, null, null, null, null, null, null, entries, issues, shards);
            }

            var schema = GetString(rootElement, "schema");
            var schemaVersion = GetInt(rootElement, "schemaVersion");
            var packId = GetString(rootElement, "packId");
            var origin = GetString(rootElement, "origin");
            var sourceId = GetString(rootElement, "sourceId");
            var version = GetString(rootElement, "version");
            var priority = GetInt(rootElement, "priority");

            void PackIssue(string code, string message) =>
                issues.Add(new ContentPackValidationIssue(code, message, PackId: packId));

            if (!string.Equals(schema, ExpectedSchema, StringComparison.Ordinal))
                PackIssue("SCHEMA_UNSUPPORTED", $"schema must be '{ExpectedSchema}', got '{schema ?? "<missing>"}'.");
            if (schemaVersion != ExpectedSchemaVersion)
                PackIssue("SCHEMA_UNSUPPORTED", $"schemaVersion must be {ExpectedSchemaVersion}, got '{schemaVersion?.ToString() ?? "<missing>"}'.");
            if (!ContentPackPathPolicy.IsValidPackId(packId, out var packIdReason))
                PackIssue("PACK_ID_INVALID", packIdReason ?? "packId is invalid.");
            if (origin is not ("official" or "managed" or "local"))
                PackIssue("ORIGIN_INVALID", $"origin must be official/managed/local, got '{origin ?? "<missing>"}'.");
            if (string.Equals(packId, "_official", StringComparison.OrdinalIgnoreCase) && origin != "official")
                PackIssue("ORIGIN_INVALID", "packId '_official' requires origin 'official'.");
            if (origin == "official" && !string.Equals(packId, "_official", StringComparison.Ordinal))
                PackIssue("ORIGIN_INVALID", "origin 'official' is reserved for packId '_official'.");
            if (string.IsNullOrWhiteSpace(version))
                PackIssue("PACK_FIELD_INVALID", "version is required.");
            if (rootElement.TryGetProperty("priority", out var priorityElement) && priorityElement.ValueKind != JsonValueKind.Number)
                PackIssue("PACK_FIELD_INVALID", "priority must be an integer when present.");

            sourceId = string.IsNullOrWhiteSpace(sourceId) ? packId : sourceId;
            if (string.IsNullOrWhiteSpace(sourceId))
                PackIssue("PACK_FIELD_INVALID", "sourceId is required.");
            if (expectedSourceId is not null && !string.Equals(sourceId, expectedSourceId, StringComparison.OrdinalIgnoreCase))
                PackIssue("SOURCE_ID_MISMATCH", $"pack sourceId '{sourceId}' does not match expected sourceId '{expectedSourceId}'.");

            if (!rootElement.TryGetProperty("entries", out var entriesElement) || entriesElement.ValueKind != JsonValueKind.Array)
            {
                PackIssue("PACK_FIELD_INVALID", "entries must be an array.");
                return new ContentPackValidationResult(schema, schemaVersion, packId, origin, sourceId, version, priority, entries, issues, shards);
            }

            // 每个来源的 bundle 物理根默认即该包目录（未显式传入 BundleRoot 时）。
            var effectiveRoots = string.IsNullOrWhiteSpace(roots.BundleRoot)
                ? roots with { BundleRoot = Path.GetFullPath(packDirectory) }
                : roots;
            var overworldKeys = preloadedOverworldKeys ?? LoadOverworldKeys(effectiveRoots.DutiesRoot);
            var index = 0;
            foreach (var element in entriesElement.EnumerateArray())
            {
                var parsed = ParseEntry(element, index, packId ?? string.Empty, sourceId ?? string.Empty, effectiveRoots, overworldKeys, verifyFiles, issues, shardId: null);
                if (parsed is not null)
                    entries.Add(parsed);
                index++;
            }

            if (rootElement.TryGetProperty("shards", out var shardsElement))
            {
                var descriptors = ParseShardDescriptors(shardsElement, packDirectory, packId ?? string.Empty, sourceId ?? string.Empty, issues);
                shards.AddRange(descriptors);
                if (verifyFiles)
                {
                    foreach (var descriptor in descriptors)
                    {
                        if (TryLoadAndValidateShardCore(packDirectory, effectiveRoots, descriptor, overworldKeys, verifyFiles: true, out var shardEntries, out var shardIssues))
                            entries.AddRange(shardEntries);
                        else
                            issues.AddRange(shardIssues);
                    }
                }
            }

            ValidateCrossEntryRules(entries, issues, packId);
            return new ContentPackValidationResult(schema, schemaVersion, packId, origin, sourceId, version, priority, entries, issues, shards);
        }
    }

    internal static bool TryLoadAndValidateShard(
        string packDirectory,
        ContentPackRoots roots,
        ContentPackShardDescriptor descriptor,
        HashSet<string> overworldKeys,
        IReadOnlyList<ContentPackEntry> rootContextEntries,
        bool verifyFiles,
        out List<ContentPackEntry> shardEntries,
        out List<ContentPackValidationIssue> issues)
    {
        if (!TryLoadAndValidateShardCore(packDirectory, roots, descriptor, overworldKeys, verifyFiles, out shardEntries, out issues))
            return false;

        var hasFlowEntries = false;
        for (var i = 0; i < shardEntries.Count; i++)
        {
            if (shardEntries[i].Role is ContentPackRoles.Flow or ContentPackRoles.FlowScript)
            {
                hasFlowEntries = true;
                break;
            }
        }

        var combined = new List<ContentPackEntry>(rootContextEntries.Count + shardEntries.Count);
        combined.AddRange(rootContextEntries);
        combined.AddRange(shardEntries);
        var crossIssues = new List<ContentPackValidationIssue>();
        ValidateCrossEntryRules(combined, crossIssues, descriptor.PackId, checkFlowClosure: hasFlowEntries);
        if (crossIssues.Count > 0)
        {
            issues.AddRange(crossIssues);
            shardEntries = [];
            return false;
        }

        return true;
    }

    private static List<ContentPackShardDescriptor> ParseShardDescriptors(
        JsonElement shardsElement,
        string packDirectory,
        string packId,
        string sourceId,
        List<ContentPackValidationIssue> issues)
    {
        var result = new List<ContentPackShardDescriptor>();
        if (shardsElement.ValueKind != JsonValueKind.Array)
        {
            issues.Add(new ContentPackValidationIssue("PACK_FIELD_INVALID", "shards must be an array when present.", PackId: packId));
            return result;
        }

        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var shardIndex = 0;
        foreach (var element in shardsElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackValidationIssue("SHARD_INVALID", $"shards[{shardIndex}] must be a JSON object.", PackId: packId));
                shardIndex++;
                continue;
            }

            var id = GetString(element, "id") ?? string.Empty;
            var path = GetString(element, "path") ?? string.Empty;
            var sha256 = GetString(element, "sha256") ?? string.Empty;
            var entryCount = GetInt(element, "entryCount");
            void ShardIssue(string code, string message) =>
                issues.Add(new ContentPackIssueProxy(code, message, path, packId, string.IsNullOrWhiteSpace(id) ? $"shards[{shardIndex}]" : id).ToIssue());

            var valid = true;
            if (string.IsNullOrWhiteSpace(id))
            {
                ShardIssue("SHARD_INVALID", "shard id is required.");
                valid = false;
            }
            else if (!seenIds.Add(id))
            {
                ShardIssue("SHARD_DUPLICATE", $"duplicate shard id '{id}'.");
                valid = false;
            }

            if (!ContentPackPathPolicy.TryValidateRelativePath(path, out var pathCode, out var pathMessage))
            {
                ShardIssue(pathCode, pathMessage);
                valid = false;
            }
            else if (!path.StartsWith("shards/", StringComparison.Ordinal))
            {
                ShardIssue("SHARD_INVALID", $"shard path '{path}' must start with 'shards/'.");
                valid = false;
            }
            else if (!ContentPackPathPolicy.TryResolveWithinRootLexical(packDirectory, path, out _, out var lexCode, out var lexMessage))
            {
                ShardIssue(lexCode, lexMessage);
                valid = false;
            }
            else if (!seenPaths.Add(path))
            {
                ShardIssue("SHARD_DUPLICATE", $"duplicate shard path '{path}'.");
                valid = false;
            }

            if (!ContentPackPathPolicy.IsSha256Hex(sha256))
            {
                ShardIssue("HASH_INVALID", "shard sha256 must be 64 lowercase hexadecimal characters.");
                valid = false;
            }

            if (entryCount is null or < 0)
            {
                ShardIssue("SHARD_INVALID", "shard entryCount must be a non-negative integer.");
                valid = false;
            }

            var roles = ReadStringArray(element, "roles", ShardIssue);
            if (roles.Count == 0)
            {
                ShardIssue("SHARD_INVALID", "shard roles[] must be non-empty.");
                valid = false;
            }
            else
            {
                foreach (var role in roles)
                {
                    if (!ContentPackRoles.IsKnown(role))
                    {
                        ShardIssue("ROLE_UNKNOWN", $"shard declares unknown role '{role}'.");
                        valid = false;
                    }
                }
            }

            var dutyKeys = ReadStringArray(element, "dutyKeys", ShardIssue);
            var territoryIds = ReadUIntArray(element, "territoryIds", ShardIssue);
            var encounterIds = ReadStringArray(element, "encounterIds", ShardIssue);
            var acrIds = ReadStringArray(element, "acrIds", ShardIssue);

            if (valid)
            {
                result.Add(new ContentPackShardDescriptor
                {
                    PackId = packId,
                    SourceId = sourceId,
                    Id = id,
                    Path = path,
                    Sha256 = sha256,
                    EntryCount = entryCount!.Value,
                    Roles = roles,
                    DutyKeys = dutyKeys,
                    TerritoryIds = territoryIds,
                    EncounterIds = encounterIds,
                    AcrIds = acrIds,
                });
            }

            shardIndex++;
        }

        return result;
    }

    private readonly record struct ContentPackIssueProxy(string Code, string Message, string Path, string PackId, string ShardId)
    {
        public ContentPackValidationIssue ToIssue() => new(Code, Message, Path: Path, PackId: PackId, ShardId: ShardId);
    }

    private static bool TryLoadAndValidateShardCore(
        string packDirectory,
        ContentPackRoots effectiveRoots,
        ContentPackShardDescriptor descriptor,
        HashSet<string> overworldKeys,
        bool verifyFiles,
        out List<ContentPackEntry> shardEntries,
        out List<ContentPackValidationIssue> issues)
    {
        shardEntries = [];
        issues = [];
        var issueList = issues;
        void ShardIssue(string code, string message) =>
            issueList.Add(new ContentPackValidationIssue(code, message, Path: descriptor.Path, PackId: descriptor.PackId, ShardId: descriptor.Id));

        if (!ContentPackPathPolicy.TryResolveWithinRoot(packDirectory, descriptor.Path, out var shardFull, out var resolveCode, out var resolveMessage))
        {
            ShardIssue(resolveCode, resolveMessage);
            return false;
        }

        if (!File.Exists(shardFull))
        {
            ShardIssue("SHARD_NOT_FOUND", $"shard file not found: {descriptor.Path}");
            return false;
        }

        string actualHash;
        try
        {
            actualHash = ContentPackPathPolicy.Sha256File(shardFull);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShardIssue("SHARD_INVALID_JSON", $"shard cannot be read: {ex.Message}");
            return false;
        }

        if (!string.Equals(actualHash, descriptor.Sha256, StringComparison.Ordinal))
        {
            ShardIssue("SHARD_HASH_MISMATCH", $"shard hash mismatch (expected {descriptor.Sha256}, actual {actualHash}).");
            return false;
        }

        JsonDocument shardDocument;
        try
        {
            shardDocument = JsonDocument.Parse(File.ReadAllText(shardFull));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            ShardIssue("SHARD_INVALID_JSON", $"shard cannot be parsed: {ex.Message}");
            return false;
        }

        using (shardDocument)
        {
            var shardRoot = shardDocument.RootElement;
            if (shardRoot.ValueKind != JsonValueKind.Object)
            {
                ShardIssue("SHARD_INVALID_JSON", "shard root must be a JSON object.");
                return false;
            }

            var shardSchema = GetString(shardRoot, "schema");
            var shardSchemaVersion = GetInt(shardRoot, "schemaVersion");
            var shardPackId = GetString(shardRoot, "packId");
            var shardSourceId = GetString(shardRoot, "sourceId");
            var shardId = GetString(shardRoot, "shardId");
            if (!string.Equals(shardSchema, ExpectedShardSchema, StringComparison.Ordinal))
                ShardIssue("SCHEMA_UNSUPPORTED", $"shard schema must be '{ExpectedShardSchema}', got '{shardSchema ?? "<missing>"}'.");
            if (shardSchemaVersion != ExpectedShardSchemaVersion)
                ShardIssue("SCHEMA_UNSUPPORTED", $"shard schemaVersion must be {ExpectedShardSchemaVersion}, got '{shardSchemaVersion?.ToString() ?? "<missing>"}'.");
            if (!string.Equals(shardPackId, descriptor.PackId, StringComparison.Ordinal))
                ShardIssue("SHARD_SCOPE_MISMATCH", $"shard packId '{shardPackId}' does not match pack '{descriptor.PackId}'.");
            if (!string.Equals(shardSourceId, descriptor.SourceId, StringComparison.OrdinalIgnoreCase))
                ShardIssue("SHARD_SCOPE_MISMATCH", $"shard sourceId '{shardSourceId}' does not match pack sourceId '{descriptor.SourceId}'.");
            if (!string.Equals(shardId, descriptor.Id, StringComparison.Ordinal))
                ShardIssue("SHARD_SCOPE_MISMATCH", $"shard shardId '{shardId}' does not match descriptor id '{descriptor.Id}'.");

            if (!shardRoot.TryGetProperty("entries", out var shardEntriesElement) || shardEntriesElement.ValueKind != JsonValueKind.Array)
            {
                ShardIssue("SHARD_INVALID", "shard entries must be an array.");
                return false;
            }

            var roleSet = new HashSet<string>(descriptor.Roles, StringComparer.Ordinal);
            var dutyKeySet = descriptor.DutyKeys.Count > 0 ? new HashSet<string>(descriptor.DutyKeys, StringComparer.OrdinalIgnoreCase) : null;
            var territorySet = descriptor.TerritoryIds.Count > 0 ? new HashSet<uint>(descriptor.TerritoryIds) : null;
            var encounterSet = descriptor.EncounterIds.Count > 0 ? new HashSet<string>(descriptor.EncounterIds, StringComparer.OrdinalIgnoreCase) : null;
            var acrSet = descriptor.AcrIds.Count > 0 ? new HashSet<string>(descriptor.AcrIds, StringComparer.OrdinalIgnoreCase) : null;

            var localIndex = 0;
            foreach (var entryElement in shardEntriesElement.EnumerateArray())
            {
                var parsed = ParseEntry(entryElement, localIndex, descriptor.PackId, descriptor.SourceId, effectiveRoots, overworldKeys, verifyFiles, issueList, descriptor.Id);
                if (parsed is not null)
                {
                    if (!roleSet.Contains(parsed.Role))
                        issueList.Add(new ContentPackValidationIssue("SHARD_SCOPE_MISMATCH", $"entry role '{parsed.Role}' is not declared in shard roles[].", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, descriptor.Id));
                    if (dutyKeySet is not null && !dutyKeySet.Contains(parsed.DutyKey))
                        issueList.Add(new ContentPackValidationIssue("SHARD_SCOPE_MISMATCH", $"entry dutyKey '{parsed.DutyKey}' is not declared in shard dutyKeys[].", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, descriptor.Id));
                    if (territorySet is not null && parsed.TerritoryId is { } tid && tid != 0 && !territorySet.Contains(tid))
                        issueList.Add(new ContentPackValidationIssue("SHARD_SCOPE_MISMATCH", $"entry territoryId {tid} is not declared in shard territoryIds[].", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, descriptor.Id));
                    if (encounterSet is not null && !string.IsNullOrWhiteSpace(parsed.EncounterId) && !encounterSet.Contains(parsed.EncounterId))
                        issueList.Add(new ContentPackValidationIssue("SHARD_SCOPE_MISMATCH", $"entry encounterId '{parsed.EncounterId}' is not declared in shard encounterIds[].", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, descriptor.Id));
                    if (acrSet is not null && !string.IsNullOrWhiteSpace(parsed.AcrId) && !acrSet.Contains(parsed.AcrId))
                        issueList.Add(new ContentPackValidationIssue("SHARD_SCOPE_MISMATCH", $"entry acrId '{parsed.AcrId}' is not declared in shard acrIds[].", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, descriptor.Id));
                    shardEntries.Add(parsed);
                }

                localIndex++;
            }

            if (localIndex != descriptor.EntryCount)
                ShardIssue("SHARD_COUNT_MISMATCH", $"shard entryCount mismatch (declared {descriptor.EntryCount}, actual {localIndex}).");
        }

        if (issueList.Count > 0)
        {
            shardEntries = [];
            return false;
        }

        return true;
    }

    private static ContentPackEntry? ParseEntry(
        JsonElement element,
        int index,
        string packId,
        string packSourceId,
        ContentPackRoots roots,
        HashSet<string> overworldKeys,
        bool verifyFiles,
        List<ContentPackValidationIssue> issues,
        string? shardId)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new ContentPackValidationIssue("ENTRY_INVALID", "entry must be a JSON object.", index, PackId: packId, ShardId: shardId));
            return null;
        }

        var dutyKey = GetString(element, "dutyKey") ?? string.Empty;
        var role = GetString(element, "role") ?? string.Empty;
        var variant = GetString(element, "variant") ?? string.Empty;
        var rootAlias = GetString(element, "root") ?? string.Empty;
        var path = GetString(element, "path") ?? string.Empty;
        var sha256 = GetString(element, "sha256") ?? string.Empty;
        var sourceId = GetString(element, "sourceId") ?? packSourceId;

        void Issue(string code, string message) =>
            issues.Add(new ContentPackValidationIssue(code, message, index, dutyKey, role, variant, path, packId, shardId));

        if (string.IsNullOrWhiteSpace(dutyKey))
            Issue("ENTRY_INVALID", "dutyKey is required.");
        if (string.IsNullOrWhiteSpace(variant))
            Issue("ENTRY_INVALID", "variant is required.");
        if (!ContentPackRoles.IsKnown(role))
            Issue("ROLE_UNKNOWN", $"unknown role '{role}'.");
        if (!string.Equals(sourceId, packSourceId, StringComparison.OrdinalIgnoreCase))
            Issue("SOURCE_ID_MISMATCH", $"entry sourceId '{sourceId}' must equal pack sourceId '{packSourceId}'.");
        if (!ContentPackPathPolicy.IsSha256Hex(sha256))
            Issue("HASH_INVALID", "sha256 must be 64 lowercase hexadecimal characters.");

        var rootValid = ContentPackRoots.IsAllowedAlias(rootAlias);
        if (!rootValid)
            Issue("ROOT_ALIAS_INVALID", $"root alias '{rootAlias}' is not allowed (only 'bundle').");

        var pathOk = ContentPackPathPolicy.TryValidateRelativePath(path, out var pathCode, out var pathMessage);
        if (!pathOk)
            Issue(pathCode, pathMessage);

        string? fullPath = null;
        if (rootValid && pathOk && roots.TryGetRoot(rootAlias, out var rootDirectory))
        {
            var resolvedOk = verifyFiles
                ? ContentPackPathPolicy.TryResolveWithinRoot(rootDirectory, path, out var resolved, out var resolveCode, out var resolveMessage)
                : ContentPackPathPolicy.TryResolveWithinRootLexical(rootDirectory, path, out resolved, out resolveCode, out resolveMessage);
            if (!resolvedOk)
            {
                Issue(resolveCode, resolveMessage);
            }
            else
            {
                fullPath = resolved;
                // bundle 是包物理根；包内正文位于 bundle 下的 duties/ 或 timeline/，
                // overworld 判定需按“逻辑根内路径”进行，避免通过 bundle/duties/overworld 或 bundle/duties/scripts/... 绕过。
                var logicalPath = path;
                var underDutiesLogicalRoot = rootAlias == "duties";
                if (rootAlias == "bundle")
                {
                    if (path.StartsWith("duties/", StringComparison.OrdinalIgnoreCase))
                    {
                        underDutiesLogicalRoot = true;
                        logicalPath = path["duties/".Length..];
                    }
                    else if (path.StartsWith("timeline/", StringComparison.OrdinalIgnoreCase))
                    {
                        logicalPath = path["timeline/".Length..];
                    }
                }

                var isOverworldPath = underDutiesLogicalRoot && logicalPath.StartsWith("overworld/", StringComparison.OrdinalIgnoreCase);
                if (isOverworldPath || overworldKeys.Contains(dutyKey) || IsOverworldLookupKeyName(dutyKey) || role == ContentPackRoles.EncounterScript && IsOverworldLookupKey(logicalPath, overworldKeys))
                    Issue("OVERWORLD_NOT_INDEXABLE", "overworld registry/scripts are unverified legacy-only content and must not be indexed or activated by a pack.");
            }
        }

        // 可选关联键
        var territoryId = GetUInt(element, "territoryId");
        var cfcId = GetUInt(element, "cfcId");
        var encounterId = GetString(element, "encounterId");
        var acrId = GetString(element, "acrId");
        var axisId = GetString(element, "axisId");
        var encounterHash = GetString(element, "encounterHash");
        var scriptKey = GetString(element, "scriptKey");
        var scriptStep = GetString(element, "scriptStep");
        var strategyId = GetString(element, "strategyId");
        var scriptDirectory = GetString(element, "scriptDirectory");
        var tableId = GetString(element, "tableId");
        var mapId = GetUInt(element, "mapId");
        var unknownStepResult = GetString(element, "unknownStepResult");

        var scriptSteps = ReadStringArray(element, "scriptSteps", Issue);
        var phaseIds = ReadStringArray(element, "phaseIds", Issue);
        var branchTargets = ReadStringArray(element, "branchTargets", Issue);
        var axisScripts = role == ContentPackRoles.JobAxis ? ReadRawStringArray(element, "scripts", Issue) : [];
        var files = ReadFiles(element, index, dutyKey, role, variant, path, packId, issues, shardId);
        var scriptNodes = ReadScriptNodes(element, index, dutyKey, role, variant, path, packId, issues, shardId);

        // 角色关联键与哈希/文件检查
        string? resolvedRootDirectory = null;
        if (rootValid)
            roots.TryGetRoot(rootAlias, out resolvedRootDirectory);
        if (ContentPackRoles.IsKnown(role))
            ValidateRole(role, variant, path, sha256, fullPath, rootValid, resolvedRootDirectory, verifyFiles, files, scriptSteps, scriptNodes, axisScripts, territoryId, cfcId, encounterId, acrId, encounterHash, scriptKey, scriptStep, strategyId, scriptDirectory, tableId, mapId, Issue);

        return new ContentPackEntry
        {
            SourceId = sourceId,
            PackId = packId,
            DutyKey = dutyKey,
            Role = role,
            Variant = variant,
            RootAlias = rootAlias,
            Path = path,
            Sha256 = sha256,
            TerritoryId = territoryId,
            CfcId = cfcId,
            EncounterId = encounterId,
            AcrId = acrId,
            AxisId = axisId,
            EncounterHash = encounterHash,
            ScriptKey = scriptKey,
            ScriptStep = scriptStep,
            StrategyId = strategyId,
            ScriptDirectory = scriptDirectory,
            TableId = tableId,
            MapId = mapId,
            UnknownStepResult = unknownStepResult,
            ScriptSteps = scriptSteps,
            Scripts = axisScripts,
            PhaseIds = phaseIds,
            BranchTargets = branchTargets,
            ScriptNodes = scriptNodes,
            Files = files,
        };
    }

    private static void ValidateRole(
        string role,
        string variant,
        string path,
        string sha256,
        string? fullPath,
        bool rootValid,
        string? rootDirectory,
        bool verifyFiles,
        IReadOnlyList<ContentPackFile> files,
        IReadOnlyList<string> scriptSteps,
        IReadOnlyList<ContentPackFlowScriptNode> scriptNodes,
        IReadOnlyList<string> axisScripts,
        uint? territoryId,
        uint? cfcId,
        string? encounterId,
        string? acrId,
        string? encounterHash,
        string? scriptKey,
        string? scriptStep,
        string? strategyId,
        string? scriptDirectory,
        string? tableId,
        uint? mapId,
        Action<string, string> issue)
    {
        switch (role)
        {
            case ContentPackRoles.EncounterScript:
                if (string.IsNullOrWhiteSpace(scriptDirectory) || !string.Equals(scriptDirectory, path, StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", "encounterScript requires scriptDirectory equal to path.");
                if (files.Count == 0)
                {
                    issue("FILES_EMPTY", "encounterScript requires a non-empty files[] compilation group.");
                    break;
                }

                var fileSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in files)
                {
                    if (!fileSet.Add(file.Path))
                        issue("FILES_INVALID", $"duplicate file '{file.Path}' in files[].");
                    if (!ContentPackPathPolicy.IsSha256Hex(file.Sha256))
                        issue("HASH_INVALID", $"files[] entry '{file.Path}' has invalid sha256.");
                    if (!file.Path.StartsWith(path + "/", StringComparison.Ordinal))
                        issue("FILES_INVALID", $"files[] entry '{file.Path}' is outside scriptDirectory '{path}'.");
                }

                if (rootValid && rootDirectory is not null && ContentPackPathPolicy.TryValidateRelativePath(path, out _, out _))
                {
                    if (verifyFiles && !Directory.Exists(fullPath))
                        issue("FILE_NOT_FOUND", $"script directory not found: {path}");
                    foreach (var file in files)
                    {
                        var fileOk = verifyFiles
                            ? ContentPackPathPolicy.TryResolveWithinRoot(rootDirectory, file.Path, out var fileFull, out var fileCode, out var fileMessage)
                            : ContentPackPathPolicy.TryResolveWithinRootLexical(rootDirectory, file.Path, out fileFull, out fileCode, out fileMessage);
                        if (!fileOk)
                        {
                            issue(fileCode, $"files[] '{file.Path}': {fileMessage}");
                            continue;
                        }

                        if (!verifyFiles)
                            continue;

                        if (!File.Exists(fileFull))
                        {
                            issue("FILE_NOT_FOUND", $"files[] entry not found: {file.Path}");
                            continue;
                        }

                        if (ContentPackPathPolicy.IsSha256Hex(file.Sha256) && !string.Equals(ContentPackPathPolicy.Sha256File(fileFull), file.Sha256, StringComparison.Ordinal))
                            issue("HASH_MISMATCH", $"files[] hash mismatch for '{file.Path}'.");
                    }

                    if (files.All(f => ContentPackPathPolicy.IsSha256Hex(f.Sha256) && f.Path.StartsWith(path + "/", StringComparison.Ordinal)))
                    {
                        var expectedGroupHash = ContentPackPathPolicy.ComputeScriptGroupHash(files);
                        if (ContentPackPathPolicy.IsSha256Hex(sha256) && !string.Equals(expectedGroupHash, sha256, StringComparison.Ordinal))
                            issue("GROUP_HASH_MISMATCH", $"compilation group hash mismatch (expected {expectedGroupHash}).");
                    }
                }

                break;

            case ContentPackRoles.EncounterAxis:
                if (string.IsNullOrWhiteSpace(encounterId) || !string.Equals(variant, encounterId, StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", "encounterAxis requires encounterId == variant.");
                if (territoryId is null or 0)
                    issue("ROLE_KEY_MISMATCH", "encounterAxis requires territoryId.");
                if (cfcId is null or 0)
                    issue("ROLE_KEY_MISMATCH", "encounterAxis requires cfcId.");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "encounter axis");
                break;

            case ContentPackRoles.JobAxis:
                if (string.IsNullOrWhiteSpace(encounterId))
                    issue("ROLE_KEY_MISMATCH", "jobAxis requires encounterId.");
                if (string.IsNullOrWhiteSpace(acrId) || !string.Equals(variant, acrId, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "jobAxis requires acrId == variant.");
                if (!IsFullHash(encounterHash))
                    issue("ROLE_KEY_MISMATCH", "jobAxis requires a 16-hex encounterHash.");
                if (axisScripts.Count == 0)
                    issue("ROLE_KEY_MISMATCH", "jobAxis requires non-empty scripts[].");
                foreach (var script in axisScripts)
                {
                    if (!ContentPackPathPolicy.TryValidateRelativePath(script, out var code, out var msg))
                        issue(code, $"scripts[] '{script}': {msg}");
                }

                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "job axis");
                break;

            case ContentPackRoles.JobScript:
                if (string.IsNullOrWhiteSpace(acrId) || string.IsNullOrWhiteSpace(encounterId))
                    issue("ROLE_KEY_MISMATCH", "jobScript requires acrId and encounterId.");
                if (!string.IsNullOrWhiteSpace(acrId) && !variant.StartsWith(acrId + "/", StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "jobScript variant must be '<acrId>/<scriptGroup>'.");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "job script");
                break;

            case ContentPackRoles.Forecast:
                if (string.IsNullOrWhiteSpace(encounterId) || !string.Equals(variant, encounterId, StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", "forecast requires encounterId == variant.");
                if (!IsFullHash(encounterHash))
                    issue("ROLE_KEY_MISMATCH", "forecast requires a 16-hex encounterHash.");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "forecast");
                break;

            case ContentPackRoles.Flow:
                if (territoryId is null or 0)
                    issue("ROLE_KEY_MISMATCH", "flow requires territoryId.");
                if (cfcId is null or 0)
                    issue("ROLE_KEY_MISMATCH", "flow requires cfcId.");
                foreach (var node in scriptNodes)
                {
                    if (string.IsNullOrWhiteSpace(node.Id) || string.IsNullOrWhiteSpace(node.ScriptKey) || string.IsNullOrWhiteSpace(node.ScriptStep))
                        issue("ROLE_KEY_MISMATCH", "flow script node requires id/scriptKey/scriptStep.");
                    if (node.ScriptTimeoutSec is null or <= 0)
                        issue("ROLE_KEY_MISMATCH", $"flow script node '{node.Id}' requires scriptTimeoutSec > 0 (timeout branch).");
                }

                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "flow");
                break;

            case ContentPackRoles.FlowScript:
                if (string.IsNullOrWhiteSpace(scriptKey) || !string.Equals(variant, scriptKey, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "flowScript requires scriptKey == variant.");
                if (scriptSteps.Count == 0)
                    issue("ROLE_KEY_MISMATCH", "flowScript requires non-empty scriptSteps[].");
                if (scriptSteps.Count > 0 && scriptStep is not null && !string.Equals(scriptStep, scriptSteps[0], StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", "single scriptStep shorthand must equal scriptSteps[0].");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "flow script");
                break;

            case ContentPackRoles.Strategy:
                if (string.IsNullOrWhiteSpace(strategyId) || !string.Equals(variant, strategyId, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "strategy requires strategyId == variant.");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "strategy preset");
                break;

            case ContentPackRoles.Waymark:
                if (string.IsNullOrWhiteSpace(strategyId) || !string.Equals(variant, strategyId, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "waymark requires strategyId == variant.");
                if (mapId is null)
                    issue("ROLE_KEY_MISMATCH", "waymark requires mapId.");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "waymark preset");
                break;

            case ContentPackRoles.Static:
                if (string.IsNullOrWhiteSpace(tableId))
                    issue("ROLE_KEY_MISMATCH", "static requires tableId.");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "static table");
                break;
        }
    }

    private static void ValidateSingleFile(
        string? fullPath,
        string sha256,
        bool rootValid,
        bool verifyFiles,
        Action<string, string> issue,
        string label)
    {
        if (!verifyFiles || !rootValid || fullPath is null)
            return;

        if (!File.Exists(fullPath))
        {
            issue("FILE_NOT_FOUND", $"{label} file not found.");
            return;
        }

        if (ContentPackPathPolicy.IsSha256Hex(sha256))
        {
            var actual = ContentPackPathPolicy.Sha256File(fullPath);
            if (!string.Equals(actual, sha256, StringComparison.Ordinal))
                issue("HASH_MISMATCH", $"{label} hash mismatch (actual {actual}).");
        }
    }

    private static void ValidateCrossEntryRules(
        IReadOnlyList<ContentPackEntry> entries,
        List<ContentPackValidationIssue> issues,
        string? packId,
        bool checkFlowClosure = true)
    {
        // 1) 同源重复键 / 同键不同内容（同源冲突）
        var byIdentity = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var byPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (string.IsNullOrWhiteSpace(entry.DutyKey) || string.IsNullOrWhiteSpace(entry.Role) || string.IsNullOrWhiteSpace(entry.Variant))
                continue;

            var identity = $"{entry.SourceId}\u0000{entry.DutyKey}\u0000{entry.Role}\u0000{entry.Variant}";
            if (byIdentity.TryGetValue(identity, out var firstIndex))
            {
                var first = entries[firstIndex];
                issues.Add(new ContentPackValidationIssue(
                    "DUPLICATE_KEY",
                    $"duplicate (sourceId,dutyKey,role,variant); first seen at entries[{firstIndex}].",
                    i, entry.DutyKey, entry.Role, entry.Variant, entry.Path, packId));
                if (!string.Equals(first.Sha256, entry.Sha256, StringComparison.Ordinal)
                    || !string.Equals(first.Path, entry.Path, StringComparison.Ordinal)
                    || !string.Equals(first.RootAlias, entry.RootAlias, StringComparison.Ordinal))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "SAME_SOURCE_CONFLICT",
                        $"same-source conflict: duplicate identity at entries[{firstIndex}] has different content/binding.",
                        i, entry.DutyKey, entry.Role, entry.Variant, entry.Path, packId));
                }
            }
            else
            {
                byIdentity[identity] = i;
            }

            if (!string.IsNullOrWhiteSpace(entry.RootAlias) && !string.IsNullOrWhiteSpace(entry.Path))
            {
                var pathKey = $"{entry.SourceId}\u0000{entry.RootAlias}\u0000{entry.Path}";
                if (byPath.TryGetValue(pathKey, out var firstPathIndex))
                {
                    var first = entries[firstPathIndex];
                    var sameIdentity = string.Equals(first.DutyKey, entry.DutyKey, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(first.Role, entry.Role, StringComparison.Ordinal)
                        && string.Equals(first.Variant, entry.Variant, StringComparison.OrdinalIgnoreCase);
                    if (!string.Equals(first.Sha256, entry.Sha256, StringComparison.Ordinal))
                    {
                        issues.Add(new ContentPackValidationIssue(
                            "SAME_SOURCE_CONFLICT",
                            $"same-source conflict: path '{entry.Path}' is claimed with a different sha256 at entries[{firstPathIndex}].",
                            i, entry.DutyKey, entry.Role, entry.Variant, entry.Path, packId));
                    }
                    else if (!sameIdentity && entry.Role is not (ContentPackRoles.Strategy or ContentPackRoles.Waymark))
                    {
                        issues.Add(new ContentPackValidationIssue(
                            "SAME_SOURCE_CONFLICT",
                            $"same-source conflict: path '{entry.Path}' is mapped to multiple identities (first at entries[{firstPathIndex}]).",
                            i, entry.DutyKey, entry.Role, entry.Variant, entry.Path, packId));
                    }
                }
                else
                {
                    byPath[pathKey] = i;
                }
            }
        }

        // 2) 流程 Script 节点 ↔ flowScript 三步骤/超时/失败分支闭合
        var flowScriptByKey = new Dictionary<string, ContentPackEntry>(StringComparer.OrdinalIgnoreCase);
        var flowNodesByKey = new Dictionary<string, List<(ContentPackEntry Flow, ContentPackFlowScriptNode Node)>>(StringComparer.OrdinalIgnoreCase);
        if (checkFlowClosure)
        {
            var flowScripts = entries.Where(e => e.Role == ContentPackRoles.FlowScript).ToList();
            foreach (var fs in flowScripts)
            {
                var key = fs.ScriptKey ?? string.Empty;
                if (!flowScriptByKey.TryAdd(key, fs))
                {
                    issues.Add(new ContentPackValidationIssue("DUPLICATE_KEY", $"duplicate flowScript scriptKey '{key}'.", null, fs.DutyKey, fs.Role, fs.Variant, fs.Path, packId));
                }
            }

            foreach (var flow in entries.Where(e => e.Role == ContentPackRoles.Flow))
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
        }

        foreach (var (key, list) in flowScriptByKey)
        {
            if (!flowNodesByKey.TryGetValue(key, out var nodes) || nodes.Count == 0)
            {
                issues.Add(new ContentPackValidationIssue("CROSS_REFERENCE", $"flowScript '{key}' is not referenced by any flow Script node.", null, list.DutyKey, list.Role, list.Variant, list.Path, packId));
                continue;
            }

            var stepSet = new HashSet<string>(list.ScriptSteps, StringComparer.Ordinal);
            var nodeSteps = nodes.Select(n => n.Node.ScriptStep).ToHashSet(StringComparer.Ordinal);
            if (!stepSet.SetEquals(nodeSteps))
            {
                issues.Add(new ContentPackValidationIssue(
                    "CROSS_REFERENCE",
                    $"flowScript '{key}' steps [{string.Join(",", list.ScriptSteps)}] do not match flow Script node steps [{string.Join(",", nodeSteps.OrderBy(s => s, StringComparer.Ordinal))}].",
                    null, list.DutyKey, list.Role, list.Variant, list.Path, packId));
            }

            foreach (var (flow, node) in nodes)
            {
                if (!string.Equals(flow.DutyKey, list.DutyKey, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"flow '{flow.Variant}' (dutyKey={flow.DutyKey}) step '{node.ScriptStep}' references scriptKey '{key}' owned by dutyKey '{list.DutyKey}'.",
                        null, flow.DutyKey, flow.Role, flow.Variant, flow.Path, packId));
                }
            }
        }

        foreach (var (key, nodes) in flowNodesByKey)
        {
            if (!flowScriptByKey.ContainsKey(key))
            {
                foreach (var (flow, node) in nodes)
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"flow step '{node.ScriptStep}' references missing flowScript scriptKey '{key}'.",
                        null, flow.DutyKey, flow.Role, flow.Variant, flow.Path, packId));
                }
            }
        }

        // 3) jobAxis.scripts[] ↔ jobScript 条目闭合；每个 jobScript 恰好被一个轴引用
        var axes = entries.Where(e => e.Role == ContentPackRoles.JobAxis).ToList();
        var scripts = entries.Where(e => e.Role == ContentPackRoles.JobScript).ToList();
        var scriptByBinding = new Dictionary<string, ContentPackEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var script in scripts)
        {
            var key = $"{script.DutyKey}\u0000{script.AcrId}\u0000{script.Path}";
            if (!scriptByBinding.TryAdd(key, script))
            {
                issues.Add(new ContentPackValidationIssue("DUPLICATE_KEY", $"duplicate jobScript binding for '{script.Path}'.", null, script.DutyKey, script.Role, script.Variant, script.Path, packId));
            }
        }

        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var axis in axes)
        {
            foreach (var scriptPath in axis.Scripts)
            {
                var key = $"{axis.DutyKey}\u0000{axis.AcrId}\u0000{scriptPath}";
                if (!scriptByBinding.TryGetValue(key, out var scriptEntry))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"jobAxis script '{scriptPath}' has no matching jobScript entry (dutyKey={axis.DutyKey}, acrId={axis.AcrId}).",
                        null, axis.DutyKey, axis.Role, axis.Variant, axis.Path, packId));
                    continue;
                }

                referenced.Add(key);
                var expectedVariant = $"{axis.AcrId}/{StemOf(scriptPath)}";
                if (!string.Equals(scriptEntry.Variant, expectedVariant, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"jobScript variant '{scriptEntry.Variant}' should be '{expectedVariant}' for '{scriptPath}'.",
                        null, scriptEntry.DutyKey, scriptEntry.Role, scriptEntry.Variant, scriptEntry.Path, packId));
                }
            }
        }

        foreach (var script in scripts)
        {
            var key = $"{script.DutyKey}\u0000{script.AcrId}\u0000{script.Path}";
            if (!referenced.Contains(key))
            {
                issues.Add(new ContentPackValidationIssue(
                    "CROSS_REFERENCE",
                    $"jobScript '{script.Path}' is not referenced by any jobAxis scripts[] entry.",
                    null, script.DutyKey, script.Role, script.Variant, script.Path, packId));
            }
        }

        // 4) 同一 encounterId 的 21 份职业轴必须绑定同一 encounterHash；jobAxis 的 encounterId 必须存在副本轴。
        foreach (var group in axes.GroupBy(a => a.EncounterId ?? string.Empty, StringComparer.OrdinalIgnoreCase))
        {
            var expectedHash = group.First().EncounterHash;
            foreach (var axis in group.Skip(1))
            {
                if (!string.Equals(axis.EncounterHash, expectedHash, StringComparison.Ordinal))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"encounterHash '{axis.EncounterHash}' differs from '{expectedHash}' used by other axes of encounterId '{group.Key}'.",
                        null, axis.DutyKey, axis.Role, axis.Variant, axis.Path, packId));
                }
            }
        }

        var encounterAxisIds = entries
            .Where(e => e.Role == ContentPackRoles.EncounterAxis && !string.IsNullOrWhiteSpace(e.EncounterId))
            .Select(e => e.EncounterId!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (encounterAxisIds.Count > 0)
        {
            foreach (var axis in axes)
            {
                if (!string.IsNullOrWhiteSpace(axis.EncounterId) && !encounterAxisIds.Contains(axis.EncounterId))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"jobAxis references encounterId '{axis.EncounterId}' with no encounterAxis entry.",
                        null, axis.DutyKey, axis.Role, axis.Variant, axis.Path, packId));
                }
            }
        }

        // 5) 职业脚本声明的阶段集合必须命中绑定 encounterAxis 的 phaseGraph 阶段（如 FRU 的 p3-end/p4-end）。
        var encounterPhases = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var encounter in entries.Where(e => e.Role == ContentPackRoles.EncounterAxis && !string.IsNullOrWhiteSpace(e.EncounterId)))
            encounterPhases[encounter.EncounterId!] = encounter.PhaseIds;
        foreach (var script in scripts)
        {
            if (script.PhaseIds.Count == 0 || string.IsNullOrWhiteSpace(script.EncounterId))
                continue;
            if (!encounterPhases.TryGetValue(script.EncounterId, out var allowed) || allowed.Count == 0)
                continue;
            foreach (var phase in script.PhaseIds)
            {
                if (!allowed.Contains(phase, StringComparer.Ordinal))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"jobScript declares phase '{phase}' which is not in encounterAxis phaseGraph for encounterId '{script.EncounterId}'.",
                        null, script.DutyKey, script.Role, script.Variant, script.Path, packId));
                }
            }
        }
    }

    private static string StemOf(string path)
    {
        var slash = path.LastIndexOf('/');
        var name = slash >= 0 ? path[(slash + 1)..] : path;
        return name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? name[..^3] : name;
    }

    private static bool IsOverworldLookupKey(string path, HashSet<string> overworldKeys)
    {
        if (!path.StartsWith("scripts/", StringComparison.OrdinalIgnoreCase))
            return false;
        var rest = path["scripts/".Length..];
        var slash = rest.IndexOf('/');
        if (slash <= 0)
            return false;
        return overworldKeys.Contains(rest[..slash]);
    }

    private static bool IsOverworldLookupKeyName(string dutyKey) =>
        dutyKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("hunt_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("goldsaucer_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("removed_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("quest_", StringComparison.OrdinalIgnoreCase);

    internal static HashSet<string> LoadOverworldKeys(string dutiesRoot)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var registry = Path.Combine(dutiesRoot, "overworld", "overworld.json");
            if (!File.Exists(registry))
                return keys;
            using var document = JsonDocument.Parse(File.ReadAllText(registry));
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("entries", out var entries)
                || entries.ValueKind != JsonValueKind.Array)
                return keys;
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object)
                    continue;
                var key = GetString(entry, "entryKey");
                if (!string.IsNullOrWhiteSpace(key))
                    keys.Add(key);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Overworld registry 仅用于防御性拒绝；读取失败时仍由路径前缀与其它校验兜底。
        }

        return keys;
    }

    private static bool IsFullHash(string? value)
    {
        if (value is null || value.Length != 16)
            return false;
        foreach (var ch in value)
        {
            if (!(ch is >= '0' and <= '9' or >= 'a' and <= 'f'))
                return false;
        }

        return true;
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? GetInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            return null;
        return value.TryGetInt32(out var result) ? result : null;
    }

    private static uint? GetUInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            return null;
        return value.TryGetUInt32(out var result) ? result : null;
    }

    private static List<string> ReadStringArray(JsonElement element, string name, Action<string, string> issue)
    {
        var result = new List<string>();
        if (!element.TryGetProperty(name, out var value))
            return result;
        if (value.ValueKind != JsonValueKind.Array)
        {
            issue("ROLE_KEY_MISMATCH", $"{name} must be an array of strings.");
            return result;
        }

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
            {
                issue("ROLE_KEY_MISMATCH", $"{name} must contain non-empty strings only.");
                continue;
            }

            result.Add(item.GetString()!);
        }

        return result;
    }

    private static List<string> ReadRawStringArray(JsonElement element, string name, Action<string, string> issue)
    {
        var result = new List<string>();
        if (!element.TryGetProperty(name, out var value))
            return result;
        if (value.ValueKind != JsonValueKind.Array)
        {
            issue("ROLE_KEY_MISMATCH", $"{name} must be an array of strings.");
            return result;
        }

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
            {
                issue("ROLE_KEY_MISMATCH", $"{name} must contain non-empty strings only.");
                continue;
            }

            result.Add(item.GetString()!);
        }

        return result;
    }

    private static List<uint> ReadUIntArray(JsonElement element, string name, Action<string, string> issue)
    {
        var result = new List<uint>();
        if (!element.TryGetProperty(name, out var value))
            return result;
        if (value.ValueKind != JsonValueKind.Array)
        {
            issue("SHARD_INVALID", $"{name} must be an array of unsigned integers.");
            return result;
        }

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetUInt32(out var number))
            {
                issue("SHARD_INVALID", $"{name} must contain unsigned integers only.");
                continue;
            }

            result.Add(number);
        }

        return result;
    }

    private static List<ContentPackFile> ReadFiles(
        JsonElement element,
        int index,
        string dutyKey,
        string role,
        string variant,
        string path,
        string packId,
        List<ContentPackValidationIssue> issues,
        string? shardId)
    {
        var result = new List<ContentPackFile>();
        if (!element.TryGetProperty("files", out var value))
            return result;
        if (value.ValueKind != JsonValueKind.Array)
        {
            issues.Add(new ContentPackValidationIssue("FILES_INVALID", "files must be an array.", index, dutyKey, role, variant, path, packId, shardId));
            return result;
        }

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackValidationIssue("FILES_INVALID", "files[] entry must be an object.", index, dutyKey, role, variant, path, packId, shardId));
                continue;
            }

            var filePath = GetString(item, "path") ?? string.Empty;
            var fileHash = GetString(item, "sha256") ?? string.Empty;
            if (string.IsNullOrWhiteSpace(filePath))
                issues.Add(new ContentPackValidationIssue("FILES_INVALID", "files[] entry requires path.", index, dutyKey, role, variant, path, packId, shardId));
            result.Add(new ContentPackFile(filePath, fileHash));
        }

        return result;
    }

    private static List<ContentPackFlowScriptNode> ReadScriptNodes(
        JsonElement element,
        int index,
        string dutyKey,
        string role,
        string variant,
        string path,
        string packId,
        List<ContentPackValidationIssue> issues,
        string? shardId)
    {
        var result = new List<ContentPackFlowScriptNode>();
        if (!element.TryGetProperty("scriptNodes", out var value))
            return result;
        if (value.ValueKind != JsonValueKind.Array)
        {
            issues.Add(new ContentPackValidationIssue("ROLE_KEY_MISMATCH", "scriptNodes must be an array.", index, dutyKey, role, variant, path, packId, shardId));
            return result;
        }

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackValidationIssue("ROLE_KEY_MISMATCH", "scriptNodes[] entry must be an object.", index, dutyKey, role, variant, path, packId, shardId));
                continue;
            }

            result.Add(new ContentPackFlowScriptNode(
                GetString(item, "id") ?? string.Empty,
                GetString(item, "scriptKey") ?? string.Empty,
                GetString(item, "scriptStep") ?? string.Empty,
                GetInt(item, "scriptTimeoutSec")));
        }

        return result;
    }
}
