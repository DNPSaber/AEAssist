using System.Text.Json;

namespace AEAssist4.DutyDataGen.ContentPacks;

/// <summary>
/// Pack v2 三层 Merkle 索引整包校验器（工具侧）：
/// 校验 L0 <c>pack.json</c> → L1 <c>index/duties/{&lt;dutyKey&gt;,bucket-&lt;exp&gt;}.index.json</c> →
/// L2 <c>index/timeline/&lt;dutyKey&gt;/&lt;acrId&gt;.shard.json</c> 的完整哈希链、作用域一致性、
/// 三分支文件哈希（<c>encounterScript</c> 目录聚合哈希 / <c>jobAxis</c> 单文件+折叠脚本哈希 / 单文件哈希）、
/// 路径安全、overworld 拒绝、重复键/同源冲突以及交叉引用闭合。
/// </summary>
internal static class ContentPackPackValidator
{
    public const string ExpectedSchema = ContentPackSchema.Name;
    public const int ExpectedSchemaVersion = ContentPackSchema.Version;
    public const string ExpectedDutyIndexSchema = ContentPackSchema.DutyIndexSchemaName;
    public const int ExpectedDutyIndexSchemaVersion = ContentPackSchema.DutyIndexSchemaVersion;
    public const string ExpectedBucketIndexSchema = ContentPackSchema.BucketIndexSchemaName;
    public const int ExpectedBucketIndexSchemaVersion = ContentPackSchema.BucketIndexSchemaVersion;
    public const string ExpectedJobShardSchema = ContentPackSchema.JobShardSchemaName;
    public const int ExpectedJobShardSchemaVersion = ContentPackSchema.JobShardSchemaVersion;

    private static readonly HashSet<string> AllowedExpansions = new(StringComparer.Ordinal)
    {
        "arr", "hw", "sb", "shb", "ew", "dt", "global", "overworld",
    };

    /// <summary>校验包目录下的 L0 <c>pack.json</c> 及全部 L1/L2 子索引文件与叶文件内容。</summary>
    public static ContentPackPackValidationResult Validate(string packDirectory, ContentPackRootMap roots, string? expectedSourceId = null)
    {
        var issues = new List<ContentPackIssue>();
        var entries = new List<ContentPackIndexEntry>();
        var dutyIndexes = new List<ContentPackDutyIndexDescriptor>();
        var dutyBuckets = new List<ContentPackDutyBucketDescriptor>();
        var totalJobShards = 0;

        var packPath = Path.Combine(packDirectory, "pack.json");
        if (!File.Exists(packPath))
        {
            issues.Add(new ContentPackIssue("PACK_NOT_FOUND", $"pack.json not found under '{packDirectory}'."));
            return new ContentPackPackValidationResult(null, null, null, null, null, null, null, entries, issues, dutyIndexes, dutyBuckets, totalJobShards);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllText(packPath));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            issues.Add(new ContentPackIssue("PACK_INVALID_JSON", $"pack.json cannot be parsed: {ex.Message}"));
            return new ContentPackPackValidationResult(null, null, null, null, null, null, null, entries, issues, dutyIndexes, dutyBuckets, totalJobShards);
        }

        using (document)
        {
            var rootElement = document.RootElement;
            if (rootElement.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackIssue("PACK_INVALID_JSON", "pack.json root must be a JSON object."));
                return new ContentPackPackValidationResult(null, null, null, null, null, null, null, entries, issues, dutyIndexes, dutyBuckets, totalJobShards);
            }

            var schema = GetString(rootElement, "schema");
            var schemaVersion = GetInt(rootElement, "schemaVersion");
            var packId = GetString(rootElement, "packId");
            var origin = GetString(rootElement, "origin");
            var sourceId = GetString(rootElement, "sourceId");
            var version = GetString(rootElement, "version");
            var priority = GetInt(rootElement, "priority");

            void PackIssue(string code, string message) =>
                issues.Add(new ContentPackIssue(code, message, PackId: packId));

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

            if (!rootElement.TryGetProperty("static", out var staticElement) || staticElement.ValueKind != JsonValueKind.Array)
                PackIssue("PACK_FIELD_INVALID", "static must be an array.");
            if (!rootElement.TryGetProperty("dutyIndexes", out var dutyIndexesElement) || dutyIndexesElement.ValueKind != JsonValueKind.Array)
                PackIssue("PACK_FIELD_INVALID", "dutyIndexes must be an array.");
            if (!rootElement.TryGetProperty("dutyBuckets", out var dutyBucketsElement) || dutyBucketsElement.ValueKind != JsonValueKind.Array)
                PackIssue("PACK_FIELD_INVALID", "dutyBuckets must be an array.");

            var effectiveRoots = string.IsNullOrWhiteSpace(roots.BundleRoot)
                ? new ContentPackRootMap(Path.GetFullPath(packDirectory))
                : roots;
            var overworldKeys = LoadOverworldKeys(effectiveRoots.GlobalRoot);

            var isOfficialPack = string.Equals(packId, "_official", StringComparison.Ordinal)
                && string.Equals(origin, "official", StringComparison.Ordinal);

            if (staticElement.ValueKind == JsonValueKind.Array)
            {
                var idx = 0;
                foreach (var element in staticElement.EnumerateArray())
                {
                    var parsed = ParseEntry(element, idx, packId ?? string.Empty, sourceId ?? string.Empty, effectiveRoots, overworldKeys, issues, shardId: "static", allowOfficialOverworld: isOfficialPack);
                    if (parsed is not null)
                    {
                        if (parsed.Role != ContentPackRoleIds.Static || parsed.DutyKey != "@global")
                            issues.Add(new ContentPackIssue("STATIC_SCOPE_INVALID", "L0 static[] entries must have dutyKey='@global' and role='static'.", idx, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, "static"));
                        entries.Add(parsed);
                    }

                    idx++;
                }
            }

            var seenDutyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenIndexPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (dutyIndexesElement.ValueKind == JsonValueKind.Array)
            {
                totalJobShards += ValidateDutyIndexes(
                    dutyIndexesElement,
                    packDirectory,
                    packId ?? string.Empty,
                    sourceId ?? string.Empty,
                    effectiveRoots,
                    overworldKeys,
                    seenDutyKeys,
                    seenIndexPaths,
                    dutyIndexes,
                    entries,
                    issues);
            }

            if (dutyBucketsElement.ValueKind == JsonValueKind.Array)
            {
                ValidateDutyBuckets(
                    dutyBucketsElement,
                    packDirectory,
                    packId ?? string.Empty,
                    sourceId ?? string.Empty,
                    isOfficialPack,
                    effectiveRoots,
                    overworldKeys,
                    seenDutyKeys,
                    seenIndexPaths,
                    dutyBuckets,
                    entries,
                    issues);
            }

            ValidateCrossEntryRules(entries, effectiveRoots, issues, packId);
            ValidateOverworldParity(effectiveRoots, entries, issues, packId, isOfficialPack);
            return new ContentPackPackValidationResult(schema, schemaVersion, packId, origin, sourceId, version, priority, entries, issues, dutyIndexes, dutyBuckets, totalJobShards);
        }
    }

    private static int ValidateDutyIndexes(
        JsonElement dutyIndexesElement,
        string packDirectory,
        string packId,
        string sourceId,
        ContentPackRootMap effectiveRoots,
        HashSet<string> overworldKeys,
        HashSet<string> seenDutyKeys,
        HashSet<string> seenIndexPaths,
        List<ContentPackDutyIndexDescriptor> descriptors,
        List<ContentPackIndexEntry> entries,
        List<ContentPackIssue> issues)
    {
        var totalJobShards = 0;
        var idx = 0;
        foreach (var element in dutyIndexesElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackIssue("INDEX_INVALID", $"dutyIndexes[{idx}] must be a JSON object.", PackId: packId));
                idx++;
                continue;
            }

            var dutyKey = GetString(element, "dutyKey") ?? string.Empty;
            var territoryId = GetUInt(element, "territoryId");
            var cfcId = GetUInt(element, "cfcId");
            var encounterId = GetString(element, "encounterId");
            var path = GetString(element, "path") ?? string.Empty;
            var sha256 = GetString(element, "sha256") ?? string.Empty;
            var entryCount = GetInt(element, "entryCount");
            var jobShardCount = GetInt(element, "jobShardCount") ?? 0;
            var labelId = string.IsNullOrWhiteSpace(dutyKey) ? $"dutyIndexes[{idx}]" : $"duties/{dutyKey}";

            void IndexIssue(string code, string message) =>
                issues.Add(new ContentPackIssue(code, message, DutyKey: dutyKey, Path: path, PackId: packId, ShardId: labelId));

            var ok = true;
            if (string.IsNullOrWhiteSpace(dutyKey))
            {
                IndexIssue("INDEX_INVALID", "dutyIndex requires dutyKey.");
                ok = false;
            }
            else if (!seenDutyKeys.Add(dutyKey))
            {
                IndexIssue("INDEX_DUPLICATE", $"duplicate dutyKey '{dutyKey}' across L0 dutyIndexes/dutyBuckets.");
                ok = false;
            }

            var expectedPath = $"index/duties/{dutyKey}.index.json";
            if (!ContentPackPathPolicy.TryValidateRelativePath(path, out var pathCode, out var pathMsg))
            {
                IndexIssue(pathCode, pathMsg);
                ok = false;
            }
            else if (!string.Equals(path, expectedPath, StringComparison.Ordinal))
            {
                IndexIssue("INDEX_INVALID", $"dutyIndex path '{path}' must equal '{expectedPath}'.");
                ok = false;
            }
            else if (!seenIndexPaths.Add(path))
            {
                IndexIssue("INDEX_DUPLICATE", $"duplicate index path '{path}'.");
                ok = false;
            }

            if (!ContentPackPathPolicy.IsSha256Hex(sha256))
            {
                IndexIssue("HASH_INVALID", "dutyIndex sha256 must be 64 lowercase hex chars.");
                ok = false;
            }

            if (entryCount is null or < 0)
            {
                IndexIssue("INDEX_INVALID", "dutyIndex entryCount must be a non-negative integer.");
                ok = false;
            }

            if (jobShardCount < 0)
            {
                IndexIssue("INDEX_INVALID", "dutyIndex jobShardCount must be a non-negative integer.");
                ok = false;
            }

            var roles = ReadStringArray(element, "roles", IndexIssue);
            if (roles.Count == 0)
            {
                IndexIssue("INDEX_INVALID", "dutyIndex roles[] must be non-empty.");
                ok = false;
            }
            else
            {
                foreach (var r in roles)
                {
                    if (!ContentPackRoleIds.IsKnown(r))
                    {
                        IndexIssue("ROLE_UNKNOWN", $"dutyIndex declares unknown role '{r}'.");
                        ok = false;
                    }
                }
            }

            descriptors.Add(new ContentPackDutyIndexDescriptor
            {
                DutyKey = dutyKey,
                TerritoryId = territoryId,
                CfcId = cfcId,
                EncounterId = encounterId,
                Path = path,
                Sha256 = sha256,
                EntryCount = entryCount ?? 0,
                JobShardCount = jobShardCount,
                Roles = roles,
            });

            if (!ok)
            {
                idx++;
                continue;
            }

            if (!ContentPackPathPolicy.TryResolveWithinRoot(packDirectory, path, out var indexFull, out var resCode, out var resMsg))
            {
                IndexIssue(resCode, resMsg);
                idx++;
                continue;
            }

            if (!File.Exists(indexFull))
            {
                IndexIssue("INDEX_NOT_FOUND", $"L1 duty index file not found: {path}");
                idx++;
                continue;
            }

            var actualHash = ContentPackPathPolicy.Sha256File(indexFull);
            if (!string.Equals(actualHash, sha256, StringComparison.Ordinal))
            {
                IndexIssue("INDEX_HASH_MISMATCH", $"L1 duty index hash mismatch (expected {sha256}, actual {actualHash}).");
                idx++;
                continue;
            }

            JsonDocument l1Doc;
            try
            {
                l1Doc = JsonDocument.Parse(File.ReadAllText(indexFull));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                IndexIssue("INDEX_INVALID_JSON", $"L1 duty index cannot be parsed: {ex.Message}");
                idx++;
                continue;
            }

            using (l1Doc)
            {
                var l1Root = l1Doc.RootElement;
                if (l1Root.ValueKind != JsonValueKind.Object)
                {
                    IndexIssue("INDEX_INVALID_JSON", "L1 duty index root must be a JSON object.");
                    idx++;
                    continue;
                }

                if (!string.Equals(GetString(l1Root, "schema"), ExpectedDutyIndexSchema, StringComparison.Ordinal)
                    || GetInt(l1Root, "schemaVersion") != ExpectedDutyIndexSchemaVersion)
                {
                    IndexIssue("SCHEMA_UNSUPPORTED", $"L1 duty index schema must be '{ExpectedDutyIndexSchema}' v{ExpectedDutyIndexSchemaVersion}.");
                }

                if (!string.Equals(GetString(l1Root, "packId"), packId, StringComparison.Ordinal))
                    IndexIssue("INDEX_SCOPE_MISMATCH", "L1 duty index packId does not match L0 packId.");
                if (!string.Equals(GetString(l1Root, "sourceId"), sourceId, StringComparison.OrdinalIgnoreCase))
                    IndexIssue("INDEX_SCOPE_MISMATCH", "L1 duty index sourceId does not match L0 sourceId.");
                if (!string.Equals(GetString(l1Root, "dutyKey"), dutyKey, StringComparison.Ordinal))
                    IndexIssue("INDEX_SCOPE_MISMATCH", "L1 duty index dutyKey does not match L0 descriptor.");
                if (GetUInt(l1Root, "territoryId") != territoryId || GetUInt(l1Root, "cfcId") != cfcId
                    || !string.Equals(GetString(l1Root, "encounterId"), encounterId, StringComparison.Ordinal))
                {
                    IndexIssue("INDEX_SCOPE_MISMATCH", "L1 duty index territoryId/cfcId/encounterId does not match L0 descriptor.");
                }

                var actualRoles = new HashSet<string>(StringComparer.Ordinal);
                if (!l1Root.TryGetProperty("entries", out var l1EntriesEl) || l1EntriesEl.ValueKind != JsonValueKind.Array)
                {
                    IndexIssue("INDEX_INVALID", "L1 duty index entries must be an array.");
                }
                else
                {
                    var localIndex = 0;
                    foreach (var entryEl in l1EntriesEl.EnumerateArray())
                    {
                        var parsed = ParseEntry(entryEl, localIndex, packId, sourceId, effectiveRoots, overworldKeys, issues, shardId: labelId);
                        if (parsed is not null)
                        {
                            if (!string.Equals(parsed.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                                issues.Add(new ContentPackIssue("INDEX_SCOPE_MISMATCH", $"entry dutyKey '{parsed.DutyKey}' != L1 dutyKey '{dutyKey}'.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, labelId));
                            if (parsed.Role is ContentPackRoleIds.Static or ContentPackRoleIds.JobAxis)
                                issues.Add(new ContentPackIssue("INDEX_SCOPE_MISMATCH", $"role '{parsed.Role}' is not allowed directly in L1 duty entries[].", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, labelId));
                            actualRoles.Add(parsed.Role);
                            entries.Add(parsed);
                        }

                        localIndex++;
                    }

                    if (localIndex != entryCount)
                        IndexIssue("INDEX_COUNT_MISMATCH", $"L1 duty index entryCount mismatch (declared {entryCount}, actual {localIndex}).");
                }

                if (!l1Root.TryGetProperty("jobShards", out var jobShardsEl) || jobShardsEl.ValueKind != JsonValueKind.Array)
                {
                    IndexIssue("INDEX_INVALID", "L1 duty index jobShards must be an array.");
                }
                else
                {
                    var shardCount = ValidateJobShards(
                        jobShardsEl,
                        packDirectory,
                        packId,
                        sourceId,
                        dutyKey,
                        effectiveRoots,
                        overworldKeys,
                        seenIndexPaths,
                        actualRoles,
                        entries,
                        issues);
                    totalJobShards += shardCount;
                    if (shardCount != jobShardCount)
                        IndexIssue("INDEX_COUNT_MISMATCH", $"L1 duty index jobShardCount mismatch (declared {jobShardCount}, actual {shardCount}).");
                }

                var declaredRoles = new HashSet<string>(roles, StringComparer.Ordinal);
                if (!declaredRoles.SetEquals(actualRoles))
                    IndexIssue("INDEX_SCOPE_MISMATCH", $"L0 roles [{string.Join(",", roles)}] do not match actual L1+L2 roles [{string.Join(",", actualRoles.OrderBy(r => r, StringComparer.Ordinal))}].");
            }

            idx++;
        }

        return totalJobShards;
    }

    private static int ValidateJobShards(
        JsonElement jobShardsElement,
        string packDirectory,
        string packId,
        string sourceId,
        string dutyKey,
        ContentPackRootMap effectiveRoots,
        HashSet<string> overworldKeys,
        HashSet<string> seenIndexPaths,
        HashSet<string> actualDutyRoles,
        List<ContentPackIndexEntry> entries,
        List<ContentPackIssue> issues)
    {
        var seenAcrs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var count = 0;
        foreach (var element in jobShardsElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackIssue("SHARD_INVALID", $"jobShards[{count}] must be a JSON object.", DutyKey: dutyKey, PackId: packId, ShardId: $"duties/{dutyKey}"));
                count++;
                continue;
            }

            var acrId = GetString(element, "acrId") ?? string.Empty;
            var path = GetString(element, "path") ?? string.Empty;
            var sha256 = GetString(element, "sha256") ?? string.Empty;
            var entryCount = GetInt(element, "entryCount");
            var shardId = $"timeline/{dutyKey}/{acrId}";

            void ShardIssue(string code, string message) =>
                issues.Add(new ContentPackIssue(code, message, DutyKey: dutyKey, Path: path, PackId: packId, ShardId: shardId));

            var ok = true;
            if (string.IsNullOrWhiteSpace(acrId))
            {
                ShardIssue("SHARD_INVALID", "jobShard requires acrId.");
                ok = false;
            }
            else if (!seenAcrs.Add(acrId))
            {
                ShardIssue("SHARD_DUPLICATE", $"duplicate acrId '{acrId}' under duty '{dutyKey}'.");
                ok = false;
            }

            var expectedPath = $"index/timeline/{dutyKey}/{acrId}.shard.json";
            if (!ContentPackPathPolicy.TryValidateRelativePath(path, out var pathCode, out var pathMsg))
            {
                ShardIssue(pathCode, pathMsg);
                ok = false;
            }
            else if (!string.Equals(path, expectedPath, StringComparison.Ordinal))
            {
                ShardIssue("SHARD_INVALID", $"jobShard path '{path}' must equal '{expectedPath}'.");
                ok = false;
            }
            else if (!seenIndexPaths.Add(path))
            {
                ShardIssue("SHARD_DUPLICATE", $"duplicate shard path '{path}'.");
                ok = false;
            }

            if (!ContentPackPathPolicy.IsSha256Hex(sha256))
            {
                ShardIssue("HASH_INVALID", "jobShard sha256 must be 64 lowercase hex chars.");
                ok = false;
            }

            if (entryCount is null or <= 0)
            {
                ShardIssue("SHARD_INVALID", "jobShard entryCount must be a positive integer.");
                ok = false;
            }

            if (!ok)
            {
                count++;
                continue;
            }

            if (!ContentPackPathPolicy.TryResolveWithinRoot(packDirectory, path, out var shardFull, out var resCode, out var resMsg))
            {
                ShardIssue(resCode, resMsg);
                count++;
                continue;
            }

            if (!File.Exists(shardFull))
            {
                ShardIssue("SHARD_NOT_FOUND", $"L2 job shard not found: {path}");
                count++;
                continue;
            }

            var actualHash = ContentPackPathPolicy.Sha256File(shardFull);
            if (!string.Equals(actualHash, sha256, StringComparison.Ordinal))
            {
                ShardIssue("SHARD_HASH_MISMATCH", $"L2 job shard hash mismatch (expected {sha256}, actual {actualHash}).");
                count++;
                continue;
            }

            JsonDocument l2Doc;
            try
            {
                l2Doc = JsonDocument.Parse(File.ReadAllText(shardFull));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                ShardIssue("SHARD_INVALID_JSON", $"L2 job shard cannot be parsed: {ex.Message}");
                count++;
                continue;
            }

            using (l2Doc)
            {
                var l2Root = l2Doc.RootElement;
                if (l2Root.ValueKind != JsonValueKind.Object)
                {
                    ShardIssue("SHARD_INVALID_JSON", "L2 job shard root must be a JSON object.");
                    count++;
                    continue;
                }

                if (!string.Equals(GetString(l2Root, "schema"), ExpectedJobShardSchema, StringComparison.Ordinal)
                    || GetInt(l2Root, "schemaVersion") != ExpectedJobShardSchemaVersion)
                {
                    ShardIssue("SCHEMA_UNSUPPORTED", $"L2 job shard schema must be '{ExpectedJobShardSchema}' v{ExpectedJobShardSchemaVersion}.");
                }

                if (!string.Equals(GetString(l2Root, "packId"), packId, StringComparison.Ordinal))
                    ShardIssue("SHARD_SCOPE_MISMATCH", "L2 job shard packId does not match L0 packId.");
                if (!string.Equals(GetString(l2Root, "sourceId"), sourceId, StringComparison.OrdinalIgnoreCase))
                    ShardIssue("SHARD_SCOPE_MISMATCH", "L2 job shard sourceId does not match L0 sourceId.");
                if (!string.Equals(GetString(l2Root, "dutyKey"), dutyKey, StringComparison.Ordinal))
                    ShardIssue("SHARD_SCOPE_MISMATCH", "L2 job shard dutyKey does not match parent L1 dutyKey.");
                if (!string.Equals(GetString(l2Root, "acrId"), acrId, StringComparison.Ordinal))
                    ShardIssue("SHARD_SCOPE_MISMATCH", "L2 job shard acrId does not match descriptor acrId.");

                if (!l2Root.TryGetProperty("entries", out var l2EntriesEl) || l2EntriesEl.ValueKind != JsonValueKind.Array)
                {
                    ShardIssue("SHARD_INVALID", "L2 job shard entries must be an array.");
                }
                else
                {
                    var localIndex = 0;
                    foreach (var entryEl in l2EntriesEl.EnumerateArray())
                    {
                        var parsed = ParseEntry(entryEl, localIndex, packId, sourceId, effectiveRoots, overworldKeys, issues, shardId: shardId);
                        if (parsed is not null)
                        {
                            if (parsed.Role != ContentPackRoleIds.JobAxis)
                                issues.Add(new ContentPackIssue("SHARD_SCOPE_MISMATCH", $"L2 job shard only allows role='jobAxis', got '{parsed.Role}'.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, shardId));
                            if (!string.Equals(parsed.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                                issues.Add(new ContentPackIssue("SHARD_SCOPE_MISMATCH", $"entry dutyKey '{parsed.DutyKey}' != L2 dutyKey '{dutyKey}'.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, shardId));
                            if (!string.Equals(parsed.AcrId, acrId, StringComparison.OrdinalIgnoreCase))
                                issues.Add(new ContentPackIssue("SHARD_SCOPE_MISMATCH", $"entry acrId '{parsed.AcrId}' != L2 acrId '{acrId}'.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, shardId));
                            actualDutyRoles.Add(parsed.Role);
                            entries.Add(parsed);
                        }

                        localIndex++;
                    }

                    if (localIndex != entryCount)
                        ShardIssue("SHARD_COUNT_MISMATCH", $"L2 job shard entryCount mismatch (declared {entryCount}, actual {localIndex}).");
                }
            }

            count++;
        }

        return count;
    }

    private static void ValidateDutyBuckets(
        JsonElement dutyBucketsElement,
        string packDirectory,
        string packId,
        string sourceId,
        bool isOfficialPack,
        ContentPackRootMap effectiveRoots,
        HashSet<string> overworldKeys,
        HashSet<string> seenDutyKeys,
        HashSet<string> seenIndexPaths,
        List<ContentPackDutyBucketDescriptor> descriptors,
        List<ContentPackIndexEntry> entries,
        List<ContentPackIssue> issues)
    {
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var idx = 0;
        foreach (var element in dutyBucketsElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackIssue("BUCKET_INVALID", $"dutyBuckets[{idx}] must be a JSON object.", PackId: packId));
                idx++;
                continue;
            }

            var id = GetString(element, "id") ?? string.Empty;
            var expansion = GetString(element, "expansion") ?? string.Empty;
            var path = GetString(element, "path") ?? string.Empty;
            var sha256 = GetString(element, "sha256") ?? string.Empty;
            var entryCount = GetInt(element, "entryCount");
            var labelId = string.IsNullOrWhiteSpace(id) ? $"dutyBuckets[{idx}]" : id;
            var isOverworldBucket = string.Equals(expansion, "overworld", StringComparison.Ordinal);

            void BucketIssue(string code, string message) =>
                issues.Add(new ContentPackIssue(code, message, Path: path, PackId: packId, ShardId: labelId));

            var ok = true;
            if (!AllowedExpansions.Contains(expansion))
            {
                BucketIssue("BUCKET_INVALID", $"unknown bucket expansion '{expansion}'.");
                ok = false;
            }
            else if (isOverworldBucket && !isOfficialPack)
            {
                BucketIssue("OVERWORLD_NOT_INDEXABLE", "bucket-overworld is only allowed in official '_official' pack.");
                ok = false;
            }

            var expectedId = $"duties/bucket-{expansion}";
            if (!string.Equals(id, expectedId, StringComparison.Ordinal))
            {
                BucketIssue("BUCKET_INVALID", $"bucket id '{id}' must equal '{expectedId}'.");
                ok = false;
            }
            else if (!seenIds.Add(id))
            {
                BucketIssue("BUCKET_DUPLICATE", $"duplicate bucket id '{id}'.");
                ok = false;
            }

            var expectedPath = $"index/duties/bucket-{expansion}.index.json";
            if (!ContentPackPathPolicy.TryValidateRelativePath(path, out var pathCode, out var pathMsg))
            {
                BucketIssue(pathCode, pathMsg);
                ok = false;
            }
            else if (!string.Equals(path, expectedPath, StringComparison.Ordinal))
            {
                BucketIssue("BUCKET_INVALID", $"bucket path '{path}' must equal '{expectedPath}'.");
                ok = false;
            }
            else if (!seenIndexPaths.Add(path))
            {
                BucketIssue("BUCKET_DUPLICATE", $"duplicate bucket path '{path}'.");
                ok = false;
            }

            if (!ContentPackPathPolicy.IsSha256Hex(sha256))
            {
                BucketIssue("HASH_INVALID", "bucket sha256 must be 64 lowercase hex chars.");
                ok = false;
            }

            if (entryCount is null or <= 0)
            {
                BucketIssue("BUCKET_INVALID", "bucket entryCount must be a positive integer.");
                ok = false;
            }

            var roles = ReadStringArray(element, "roles", BucketIssue);
            var territoryIds = ReadUIntArray(element, "territoryIds", BucketIssue);
            var dutyKeys = ReadStringArray(element, "dutyKeys", BucketIssue);
            var scriptKeys = ReadStringArray(element, "scriptKeys", BucketIssue);

            if (roles.Count == 0)
            {
                BucketIssue("BUCKET_INVALID", "bucket roles[] must be non-empty.");
                ok = false;
            }
            else
            {
                foreach (var r in roles)
                {
                    if (!ContentPackRoleIds.IsKnown(r))
                    {
                        BucketIssue("ROLE_UNKNOWN", $"bucket declares unknown role '{r}'.");
                        ok = false;
                    }
                    else if (isOverworldBucket && r != ContentPackRoleIds.OverworldScript)
                    {
                        BucketIssue("BUCKET_INVALID", $"bucket-overworld allows only role 'overworldScript', got '{r}'.");
                        ok = false;
                    }
                    else if (!isOverworldBucket && r == ContentPackRoleIds.OverworldScript)
                    {
                        BucketIssue("BUCKET_INVALID", $"non-overworld bucket '{id}' must not declare role 'overworldScript'.");
                        ok = false;
                    }
                }
            }

            foreach (var dk in dutyKeys)
            {
                if (!seenDutyKeys.Add(dk))
                {
                    BucketIssue("INDEX_DUPLICATE", $"duplicate dutyKey '{dk}' across L0 dutyIndexes/dutyBuckets.");
                    ok = false;
                }
            }

            descriptors.Add(new ContentPackDutyBucketDescriptor
            {
                Id = id,
                Expansion = expansion,
                Path = path,
                Sha256 = sha256,
                EntryCount = entryCount ?? 0,
                Roles = roles,
                TerritoryIds = territoryIds,
                DutyKeys = dutyKeys,
                ScriptKeys = scriptKeys,
            });

            if (!ok)
            {
                idx++;
                continue;
            }

            if (!ContentPackPathPolicy.TryResolveWithinRoot(packDirectory, path, out var bucketFull, out var resCode, out var resMsg))
            {
                BucketIssue(resCode, resMsg);
                idx++;
                continue;
            }

            if (!File.Exists(bucketFull))
            {
                BucketIssue("BUCKET_NOT_FOUND", $"L1 bucket file not found: {path}");
                idx++;
                continue;
            }

            var actualHash = ContentPackPathPolicy.Sha256File(bucketFull);
            if (!string.Equals(actualHash, sha256, StringComparison.Ordinal))
            {
                BucketIssue("BUCKET_HASH_MISMATCH", $"L1 bucket hash mismatch (expected {sha256}, actual {actualHash}).");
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
                BucketIssue("BUCKET_INVALID_JSON", $"L1 bucket cannot be parsed: {ex.Message}");
                idx++;
                continue;
            }

            using (bucketDoc)
            {
                var bRoot = bucketDoc.RootElement;
                if (bRoot.ValueKind != JsonValueKind.Object)
                {
                    BucketIssue("BUCKET_INVALID_JSON", "L1 bucket root must be a JSON object.");
                    idx++;
                    continue;
                }

                if (!string.Equals(GetString(bRoot, "schema"), ExpectedBucketIndexSchema, StringComparison.Ordinal)
                    || GetInt(bRoot, "schemaVersion") != ExpectedBucketIndexSchemaVersion)
                {
                    BucketIssue("SCHEMA_UNSUPPORTED", $"L1 bucket schema must be '{ExpectedBucketIndexSchema}' v{ExpectedBucketIndexSchemaVersion}.");
                }

                if (!string.Equals(GetString(bRoot, "packId"), packId, StringComparison.Ordinal))
                    BucketIssue("BUCKET_SCOPE_MISMATCH", "L1 bucket packId does not match L0 packId.");
                if (!string.Equals(GetString(bRoot, "sourceId"), sourceId, StringComparison.OrdinalIgnoreCase))
                    BucketIssue("BUCKET_SCOPE_MISMATCH", "L1 bucket sourceId does not match L0 sourceId.");
                if (!string.Equals(GetString(bRoot, "bucketId"), id, StringComparison.Ordinal))
                    BucketIssue("BUCKET_SCOPE_MISMATCH", "L1 bucket bucketId does not match L0 id.");
                if (!string.Equals(GetString(bRoot, "expansion"), expansion, StringComparison.Ordinal))
                    BucketIssue("BUCKET_SCOPE_MISMATCH", "L1 bucket expansion does not match L0 expansion.");

                if (!bRoot.TryGetProperty("entries", out var bEntriesEl) || bEntriesEl.ValueKind != JsonValueKind.Array)
                {
                    BucketIssue("BUCKET_INVALID", "L1 bucket entries must be an array.");
                }
                else
                {
                    var roleSet = new HashSet<string>(roles, StringComparer.Ordinal);
                    var dutyKeySet = new HashSet<string>(dutyKeys, StringComparer.OrdinalIgnoreCase);
                    var territorySet = new HashSet<uint>(territoryIds);
                    var scriptKeySet = new HashSet<string>(scriptKeys, StringComparer.OrdinalIgnoreCase);
                    var actualRoles = new HashSet<string>(StringComparer.Ordinal);
                    var actualDutyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var actualScriptKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var seenOverworldDataIds = new HashSet<uint>();

                    var localIndex = 0;
                    foreach (var entryEl in bEntriesEl.EnumerateArray())
                    {
                        var parsed = ParseEntry(entryEl, localIndex, packId, sourceId, effectiveRoots, overworldKeys, issues, shardId: labelId, allowOfficialOverworld: isOverworldBucket && isOfficialPack);
                        if (parsed is not null)
                        {
                            if (parsed.Role is ContentPackRoleIds.Static or ContentPackRoleIds.EncounterAxis or ContentPackRoleIds.JobAxis or ContentPackRoleIds.Forecast)
                                issues.Add(new ContentPackIssue("BUCKET_SCOPE_MISMATCH", $"role '{parsed.Role}' is not allowed in L1 duty bucket.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, labelId));
                            else if (isOverworldBucket && parsed.Role != ContentPackRoleIds.OverworldScript)
                                issues.Add(new ContentPackIssue("BUCKET_SCOPE_MISMATCH", $"bucket-overworld allows only role 'overworldScript', got '{parsed.Role}'.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, labelId));
                            else if (!isOverworldBucket && parsed.Role == ContentPackRoleIds.OverworldScript)
                                issues.Add(new ContentPackIssue("BUCKET_SCOPE_MISMATCH", $"non-overworld bucket '{id}' must not contain role 'overworldScript'.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, labelId));
                            if (isOverworldBucket && parsed.Role == ContentPackRoleIds.OverworldScript && parsed.DataId is > 0 and var oid && !seenOverworldDataIds.Add(oid))
                                issues.Add(new ContentPackIssue("DUPLICATE_KEY", $"duplicate overworldScript dataId {oid} in bucket-overworld.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, labelId));
                            if (!roleSet.Contains(parsed.Role))
                                issues.Add(new ContentPackIssue("BUCKET_SCOPE_MISMATCH", $"entry role '{parsed.Role}' not declared in bucket roles[].", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, labelId));
                            if (!dutyKeySet.Contains(parsed.DutyKey))
                                issues.Add(new ContentPackIssue("BUCKET_SCOPE_MISMATCH", $"entry dutyKey '{parsed.DutyKey}' not declared in bucket dutyKeys[].", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, labelId));
                            if (parsed.TerritoryId is { } tid && tid > 0 && !territorySet.Contains(tid))
                                issues.Add(new ContentPackIssue("BUCKET_SCOPE_MISMATCH", $"entry territoryId {tid} not declared in bucket territoryIds[].", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, labelId));
                            if (parsed.Role == ContentPackRoleIds.FlowScript && !string.IsNullOrWhiteSpace(parsed.ScriptKey))
                            {
                                actualScriptKeys.Add(parsed.ScriptKey);
                                if (!scriptKeySet.Contains(parsed.ScriptKey))
                                    issues.Add(new ContentPackIssue("BUCKET_SCOPE_MISMATCH", $"flowScript scriptKey '{parsed.ScriptKey}' not declared in bucket scriptKeys[].", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, labelId));
                            }

                            actualRoles.Add(parsed.Role);
                            actualDutyKeys.Add(parsed.DutyKey);
                            entries.Add(parsed);
                        }

                        localIndex++;
                    }

                    if (localIndex != entryCount)
                        BucketIssue("BUCKET_COUNT_MISMATCH", $"L1 bucket entryCount mismatch (declared {entryCount}, actual {localIndex}).");
                    if (!roleSet.SetEquals(actualRoles))
                        BucketIssue("BUCKET_SCOPE_MISMATCH", "L0 bucket roles[] does not match actual bucket entry roles.");
                    if (!dutyKeySet.SetEquals(actualDutyKeys))
                        BucketIssue("BUCKET_SCOPE_MISMATCH", "L0 bucket dutyKeys[] does not match actual bucket entry dutyKeys.");
                    if (!scriptKeySet.SetEquals(actualScriptKeys))
                        BucketIssue("BUCKET_SCOPE_MISMATCH", "L0 bucket scriptKeys[] does not match actual bucket flowScript scriptKeys.");
                }
            }

            idx++;
        }
    }

    private static ContentPackIndexEntry? ParseEntry(
        JsonElement element,
        int index,
        string packId,
        string packSourceId,
        ContentPackRootMap roots,
        HashSet<string> overworldKeys,
        List<ContentPackIssue> issues,
        string? shardId,
        bool allowOfficialOverworld = false)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new ContentPackIssue("ENTRY_INVALID", "entry must be a JSON object.", index, PackId: packId, ShardId: shardId));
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
            issues.Add(new ContentPackIssue(code, message, index, dutyKey, role, variant, path, packId, shardId));

        if (string.IsNullOrWhiteSpace(dutyKey))
            Issue("ENTRY_INVALID", "dutyKey is required.");
        if (string.IsNullOrWhiteSpace(variant))
            Issue("ENTRY_INVALID", "variant is required.");
        if (!ContentPackRoleIds.IsKnown(role))
            Issue("ROLE_UNKNOWN", $"unknown role '{role}'.");
        if (!string.Equals(sourceId, packSourceId, StringComparison.OrdinalIgnoreCase))
            Issue("SOURCE_ID_MISMATCH", $"entry sourceId '{sourceId}' must equal pack sourceId '{packSourceId}'.");
        if (!ContentPackPathPolicy.IsSha256Hex(sha256))
            Issue("HASH_INVALID", "sha256 must be 64 lowercase hexadecimal characters.");

        var rootValid = ContentPackRootMap.IsAllowedAlias(rootAlias);
        if (!rootValid)
            Issue("ROOT_ALIAS_INVALID", $"root alias '{rootAlias}' is not allowed (only 'bundle').");

        var pathOk = ContentPackPathPolicy.TryValidateRelativePath(path, out var pathCode, out var pathMessage);
        if (!pathOk)
            Issue(pathCode, pathMessage);

        string? fullPath = null;
        if (rootValid && pathOk && roots.TryGetRoot(rootAlias, out var rootDirectory))
        {
            if (!ContentPackPathPolicy.TryResolveWithinRoot(rootDirectory, path, out var resolved, out var resolveCode, out var resolveMessage))
            {
                Issue(resolveCode, resolveMessage);
            }
            else
            {
                fullPath = resolved;
                // 前缀与 overworld 边界校验
                var isOfficialOverworldRegistry = allowOfficialOverworld
                    && role == ContentPackRoleIds.Static
                    && string.Equals(dutyKey, "@global", StringComparison.Ordinal)
                    && string.Equals(variant, "overworld/registry", StringComparison.Ordinal)
                    && string.Equals(path, "global/overworld/overworld.json", StringComparison.Ordinal);
                var isOfficialOverworldScript = allowOfficialOverworld
                    && role == ContentPackRoleIds.OverworldScript
                    && string.Equals(path, $"global/overworld/scripts/{dutyKey}", StringComparison.Ordinal);
                var isOverworldPath = path.StartsWith("global/overworld/", StringComparison.OrdinalIgnoreCase)
                    || path.StartsWith("duties/overworld/", StringComparison.OrdinalIgnoreCase);
                if (!isOfficialOverworldRegistry && !isOfficialOverworldScript
                    && (isOverworldPath || overworldKeys.Contains(dutyKey) || IsOverworldLookupKeyName(dutyKey)))
                    Issue("OVERWORLD_NOT_INDEXABLE", "overworld registry/scripts are only allowed in official '_official' pack at canonical global/overworld/ paths.");

                if (role == ContentPackRoleIds.Static)
                {
                    if (!path.StartsWith("global/", StringComparison.Ordinal))
                        Issue("PATH_PREFIX_INVALID", $"static entry path '{path}' must start with 'global/'.");
                }
                else if (role == ContentPackRoleIds.OverworldScript)
                {
                    if (!isOfficialOverworldScript)
                        Issue("OVERWORLD_NOT_INDEXABLE", $"overworldScript path '{path}' must equal 'global/overworld/scripts/{dutyKey}' inside official '_official' pack.");
                }
                else if (ContentPackRoleIds.IsKnown(role))
                {
                    if (!path.StartsWith("duties/", StringComparison.Ordinal))
                        Issue("PATH_PREFIX_INVALID", $"duty entry path '{path}' must start with 'duties/'.");
                }
            }
        }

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
        var dataId = GetUInt(element, "dataId");
        var overworldCategory = GetString(element, "overworldCategory");
        var maturity = GetString(element, "maturity");
        var tableId = GetString(element, "tableId");
        var mapId = GetUInt(element, "mapId");
        var unknownStepResult = GetString(element, "unknownStepResult");

        var scriptSteps = ReadStringArray(element, "scriptSteps", Issue);
        var phaseIds = ReadStringArray(element, "phaseIds", Issue);
        var branchTargets = ReadStringArray(element, "branchTargets", Issue);
        var files = ReadFiles(element, index, dutyKey, role, variant, path, packId, issues, shardId);
        var scriptNodes = ReadScriptNodes(element, index, dutyKey, role, variant, path, packId, issues, shardId);

        string? resolvedRootDirectory = null;
        if (rootValid)
            roots.TryGetRoot(rootAlias, out resolvedRootDirectory);
        if (ContentPackRoleIds.IsKnown(role))
            ValidateRole(dutyKey, role, variant, path, sha256, fullPath, rootValid, resolvedRootDirectory, files, scriptSteps, scriptNodes, territoryId, cfcId, encounterId, acrId, encounterHash, scriptKey, scriptStep, strategyId, scriptDirectory, dataId, overworldCategory, maturity, tableId, mapId, Issue);

        return new ContentPackIndexEntry
        {
            PackId = packId,
            SourceId = sourceId,
            DutyKey = dutyKey,
            Role = role,
            Variant = variant,
            Root = rootAlias,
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
            DataId = dataId,
            OverworldCategory = overworldCategory,
            Maturity = maturity,
            TableId = tableId,
            MapId = mapId,
            UnknownStepResult = unknownStepResult,
            ScriptSteps = scriptSteps,
            PhaseIds = phaseIds,
            BranchTargets = branchTargets,
            ScriptNodes = scriptNodes,
            Files = files,
        };
    }

    private static void ValidateRole(
        string dutyKey,
        string role,
        string variant,
        string path,
        string sha256,
        string? fullPath,
        bool rootValid,
        string? rootDirectory,
        IReadOnlyList<ContentPackFileRef> files,
        IReadOnlyList<string> scriptSteps,
        IReadOnlyList<ContentPackFlowNode> scriptNodes,
        uint? territoryId,
        uint? cfcId,
        string? encounterId,
        string? acrId,
        string? encounterHash,
        string? scriptKey,
        string? scriptStep,
        string? strategyId,
        string? scriptDirectory,
        uint? dataId,
        string? overworldCategory,
        string? maturity,
        string? tableId,
        uint? mapId,
        Action<string, string> issue)
    {
        switch (role)
        {
            case ContentPackRoleIds.EncounterScript:
            case ContentPackRoleIds.OverworldScript:
                var isOverworldScript = role == ContentPackRoleIds.OverworldScript;
                if (string.IsNullOrWhiteSpace(scriptDirectory) || !string.Equals(scriptDirectory, path, StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", $"{role} requires scriptDirectory equal to path.");
                if (isOverworldScript)
                {
                    if (dataId is null or 0u)
                        issue("ROLE_KEY_MISMATCH", "overworldScript requires a non-zero dataId.");
                    if (!IsValidOverworldCategory(overworldCategory))
                        issue("ROLE_KEY_MISMATCH", $"overworldScript overworldCategory '{overworldCategory ?? "<missing>"}' must be fate/hunt/quest/goldsaucer/removed.");
                    else if (!string.Equals(ExpectedOverworldCategoryForKey(dutyKey), overworldCategory, StringComparison.Ordinal))
                        issue("ROLE_KEY_MISMATCH", $"overworldScript overworldCategory '{overworldCategory}' does not match dutyKey prefix of '{dutyKey}'.");
                    if (maturity is not ("Verified" or "Contributed" or "WIP"))
                        issue("ROLE_KEY_MISMATCH", $"overworldScript maturity '{maturity ?? "<missing>"}' must be Verified/Contributed/WIP.");
                }
                if (files.Count == 0)
                {
                    issue("FILES_EMPTY", $"{role} requires a non-empty files[] compilation group.");
                    break;
                }

                var encFileSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in files)
                {
                    if (!encFileSet.Add(file.Path))
                        issue("FILES_INVALID", $"duplicate file '{file.Path}' in files[].");
                    if (!ContentPackPathPolicy.IsSha256Hex(file.Sha256))
                        issue("HASH_INVALID", $"files[] entry '{file.Path}' has invalid sha256.");
                    if (!file.Path.StartsWith(path + "/", StringComparison.Ordinal))
                        issue("FILES_INVALID", $"files[] entry '{file.Path}' is outside scriptDirectory '{path}'.");
                    if (!file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                        issue("FILES_INVALID", $"files[] entry '{file.Path}' must end with .cs.");
                }

                if (rootValid && rootDirectory is not null && ContentPackPathPolicy.TryValidateRelativePath(path, out _, out _))
                {
                    if (!Directory.Exists(fullPath))
                        issue("FILE_NOT_FOUND", $"script directory not found: {path}");
                    foreach (var file in files)
                    {
                        if (!ContentPackPathPolicy.TryResolveWithinRoot(rootDirectory, file.Path, out var fileFull, out var fileCode, out var fileMessage))
                        {
                            issue(fileCode, $"files[] '{file.Path}': {fileMessage}");
                            continue;
                        }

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

            case ContentPackRoleIds.EncounterAxis:
                if (string.IsNullOrWhiteSpace(encounterId) || !string.Equals(variant, encounterId, StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", "encounterAxis requires encounterId == variant.");
                if (territoryId is null or 0)
                    issue("ROLE_KEY_MISMATCH", "encounterAxis requires territoryId.");
                if (cfcId is null or 0)
                    issue("ROLE_KEY_MISMATCH", "encounterAxis requires cfcId.");
                ValidateSingleFile(fullPath, sha256, rootValid, issue, "encounter axis");
                break;

            case ContentPackRoleIds.JobAxis:
                if (string.IsNullOrWhiteSpace(encounterId))
                    issue("ROLE_KEY_MISMATCH", "jobAxis requires encounterId.");
                if (string.IsNullOrWhiteSpace(acrId) || !string.Equals(variant, acrId, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "jobAxis requires acrId == variant.");
                if (!IsFullHash(encounterHash))
                    issue("ROLE_KEY_MISMATCH", "jobAxis requires a 16-hex encounterHash.");
                if (files.Count == 0)
                    issue("FILES_EMPTY", "jobAxis requires non-empty folded files[] script entries.");

                // 1) jobAxis 本体是 .job.json 单文件，验证单文件哈希（非目录聚合哈希）
                ValidateSingleFile(fullPath, sha256, rootValid, issue, "job axis");

                // 2) 校验所有折叠脚本路径/哈希，并与 .job.json 内 scripts[] 逐一双向闭合
                var jobParentDirRel = GetParentRelativeDir(path);
                var jobFileSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in files)
                {
                    if (!jobFileSet.Add(file.Path))
                        issue("FILES_INVALID", $"duplicate folded job script '{file.Path}' in files[].");
                    if (!ContentPackPathPolicy.IsSha256Hex(file.Sha256))
                        issue("HASH_INVALID", $"folded job script '{file.Path}' has invalid sha256.");
                    if (!file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                        issue("FILES_INVALID", $"folded job script '{file.Path}' must end with .cs.");
                    if (!string.IsNullOrEmpty(jobParentDirRel) && !file.Path.StartsWith(jobParentDirRel + "/", StringComparison.Ordinal))
                        issue("FILES_INVALID", $"folded job script '{file.Path}' is outside job directory '{jobParentDirRel}'.");

                    if (rootValid && rootDirectory is not null)
                    {
                        if (!ContentPackPathPolicy.TryResolveWithinRoot(rootDirectory, file.Path, out var scriptFull, out var scCode, out var scMsg))
                        {
                            issue(scCode, $"folded job script '{file.Path}': {scMsg}");
                            continue;
                        }

                        if (!File.Exists(scriptFull))
                        {
                            issue("FILE_NOT_FOUND", $"folded job script not found: {file.Path}");
                            continue;
                        }

                        if (ContentPackPathPolicy.IsSha256Hex(file.Sha256)
                            && !string.Equals(ContentPackPathPolicy.Sha256File(scriptFull), file.Sha256, StringComparison.Ordinal))
                        {
                            issue("HASH_MISMATCH", $"folded job script hash mismatch for '{file.Path}'.");
                        }
                    }
                }

                // 校验 .job.json scripts[] 与折叠 files[] 一致
                if (rootValid && rootDirectory is not null && fullPath is not null && File.Exists(fullPath))
                {
                    try
                    {
                        using var jDoc = JsonDocument.Parse(File.ReadAllText(fullPath));
                        if (jDoc.RootElement.TryGetProperty("scripts", out var scriptsEl) && scriptsEl.ValueKind == JsonValueKind.Array)
                        {
                            var jobDirFull = Path.GetDirectoryName(fullPath)!;
                            var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var item in scriptsEl.EnumerateArray())
                            {
                                if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                                    continue;
                                var rel = item.GetString()!.Replace('\\', '/');
                                if (ContentPackPathPolicy.TryResolveWithinRoot(jobDirFull, rel, out var sFull, out _, out _))
                                {
                                    var bundleRel = Path.GetRelativePath(Path.GetFullPath(rootDirectory), sFull).Replace('\\', '/');
                                    declared.Add(bundleRel);
                                }
                            }

                            if (!declared.SetEquals(jobFileSet))
                            {
                                issue("CROSS_REFERENCE", $"jobAxis folded files[] ({jobFileSet.Count}) do not match .job.json scripts[] ({declared.Count}) for '{dutyKey}/{acrId}'.");
                            }
                        }
                    }
                    catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
                    {
                        issue("FILE_INVALID_JSON", $"job axis JSON could not be parsed: {ex.Message}");
                    }
                }

                break;

            case ContentPackRoleIds.Forecast:
                if (string.IsNullOrWhiteSpace(encounterId) || !string.Equals(variant, encounterId, StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", "forecast requires encounterId == variant.");
                if (!IsFullHash(encounterHash))
                    issue("ROLE_KEY_MISMATCH", "forecast requires a 16-hex encounterHash.");
                ValidateSingleFile(fullPath, sha256, rootValid, issue, "forecast");
                break;

            case ContentPackRoleIds.Flow:
                if (territoryId is null or 0)
                    issue("ROLE_KEY_MISMATCH", "flow requires territoryId.");
                if (cfcId is null or 0)
                    issue("ROLE_KEY_MISMATCH", "flow requires cfcId.");
                foreach (var node in scriptNodes)
                {
                    if (string.IsNullOrWhiteSpace(node.Id) || string.IsNullOrWhiteSpace(node.ScriptKey) || string.IsNullOrWhiteSpace(node.ScriptStep))
                        issue("ROLE_KEY_MISMATCH", "flow script node requires id/scriptKey/scriptStep.");
                    if (node.ScriptTimeoutSec is null or <= 0)
                        issue("ROLE_KEY_MISMATCH", $"flow script node '{node.Id}' requires scriptTimeoutSec > 0.");
                }

                ValidateSingleFile(fullPath, sha256, rootValid, issue, "flow");
                break;

            case ContentPackRoleIds.FlowScript:
                if (string.IsNullOrWhiteSpace(scriptKey) || !string.Equals(variant, scriptKey, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "flowScript requires scriptKey == variant.");
                if (scriptSteps.Count == 0)
                    issue("ROLE_KEY_MISMATCH", "flowScript requires non-empty scriptSteps[].");
                if (scriptSteps.Count > 0 && scriptStep is not null && !string.Equals(scriptStep, scriptSteps[0], StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", "single scriptStep shorthand must equal scriptSteps[0].");
                ValidateSingleFile(fullPath, sha256, rootValid, issue, "flow script");
                break;

            case ContentPackRoleIds.Strategy:
                if (string.IsNullOrWhiteSpace(strategyId) || !string.Equals(variant, strategyId, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "strategy requires strategyId == variant.");
                ValidateSingleFile(fullPath, sha256, rootValid, issue, "strategy preset");
                break;

            case ContentPackRoleIds.Waymark:
                if (string.IsNullOrWhiteSpace(strategyId) || !string.Equals(variant, strategyId, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "waymark requires strategyId == variant.");
                if (mapId is null)
                    issue("ROLE_KEY_MISMATCH", "waymark requires mapId.");
                ValidateSingleFile(fullPath, sha256, rootValid, issue, "waymark preset");
                break;

            case ContentPackRoleIds.Static:
                if (string.IsNullOrWhiteSpace(tableId))
                    issue("ROLE_KEY_MISMATCH", "static requires tableId.");
                ValidateSingleFile(fullPath, sha256, rootValid, issue, "static table");
                break;
        }
    }

    private static void ValidateSingleFile(
        string? fullPath,
        string sha256,
        bool rootValid,
        Action<string, string> issue,
        string label)
    {
        if (!rootValid || fullPath is null)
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
        IReadOnlyList<ContentPackIndexEntry> entries,
        ContentPackRootMap roots,
        List<ContentPackIssue> issues,
        string? packId)
    {
        // 1) 同源重复键 / 同路径不同内容冲突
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
                issues.Add(new ContentPackIssue(
                    "DUPLICATE_KEY",
                    $"duplicate (sourceId,dutyKey,role,variant); first seen at entries[{firstIndex}].",
                    i, entry.DutyKey, entry.Role, entry.Variant, entry.Path, packId));
                if (!string.Equals(first.Sha256, entry.Sha256, StringComparison.Ordinal)
                    || !string.Equals(first.Path, entry.Path, StringComparison.Ordinal)
                    || !string.Equals(first.Root, entry.Root, StringComparison.Ordinal))
                {
                    issues.Add(new ContentPackIssue(
                        "SAME_SOURCE_CONFLICT",
                        $"same-source conflict: duplicate identity at entries[{firstIndex}] has different content/binding.",
                        i, entry.DutyKey, entry.Role, entry.Variant, entry.Path, packId));
                }
            }
            else
            {
                byIdentity[identity] = i;
            }

            if (!string.IsNullOrWhiteSpace(entry.Root) && !string.IsNullOrWhiteSpace(entry.Path))
            {
                var pathKey = $"{entry.SourceId}\u0000{entry.Root}\u0000{entry.Path}";
                if (byPath.TryGetValue(pathKey, out var firstPathIndex))
                {
                    var first = entries[firstPathIndex];
                    var sameIdentity = string.Equals(first.DutyKey, entry.DutyKey, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(first.Role, entry.Role, StringComparison.Ordinal)
                        && string.Equals(first.Variant, entry.Variant, StringComparison.OrdinalIgnoreCase);
                    if (!string.Equals(first.Sha256, entry.Sha256, StringComparison.Ordinal))
                    {
                        issues.Add(new ContentPackIssue(
                            "SAME_SOURCE_CONFLICT",
                            $"same-source conflict: path '{entry.Path}' is claimed with a different sha256 at entries[{firstPathIndex}].",
                            i, entry.DutyKey, entry.Role, entry.Variant, entry.Path, packId));
                    }
                    else if (!sameIdentity && entry.Role is not (ContentPackRoleIds.Strategy or ContentPackRoleIds.Waymark))
                    {
                        issues.Add(new ContentPackIssue(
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

        // 2) flow Script 节点 ↔ flowScript 闭合
        var flowScripts = entries.Where(e => e.Role == ContentPackRoleIds.FlowScript).ToList();
        var flowScriptByKey = new Dictionary<string, ContentPackIndexEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var fs in flowScripts)
        {
            var key = fs.ScriptKey ?? string.Empty;
            if (!flowScriptByKey.TryAdd(key, fs))
                issues.Add(new ContentPackIssue("DUPLICATE_KEY", $"duplicate flowScript scriptKey '{key}'.", null, fs.DutyKey, fs.Role, fs.Variant, fs.Path, packId));
        }

        var flowNodesByKey = new Dictionary<string, List<(ContentPackIndexEntry Flow, ContentPackFlowNode Node)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var flow in entries.Where(e => e.Role == ContentPackRoleIds.Flow))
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
                issues.Add(new ContentPackIssue("CROSS_REFERENCE", $"flowScript '{key}' is not referenced by any flow Script node.", null, fs.DutyKey, fs.Role, fs.Variant, fs.Path, packId));
                continue;
            }

            var stepSet = new HashSet<string>(fs.ScriptSteps, StringComparer.Ordinal);
            var nodeSteps = nodes.Select(n => n.Node.ScriptStep).ToHashSet(StringComparer.Ordinal);
            if (!stepSet.SetEquals(nodeSteps))
            {
                issues.Add(new ContentPackIssue(
                    "CROSS_REFERENCE",
                    $"flowScript '{key}' steps [{string.Join(",", fs.ScriptSteps)}] do not match flow Script node steps [{string.Join(",", nodeSteps.OrderBy(s => s, StringComparer.Ordinal))}].",
                    null, fs.DutyKey, fs.Role, fs.Variant, fs.Path, packId));
            }

            foreach (var (flow, node) in nodes)
            {
                if (!string.Equals(flow.DutyKey, fs.DutyKey, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new ContentPackIssue(
                        "CROSS_REFERENCE",
                        $"flow '{flow.Variant}' (dutyKey={flow.DutyKey}) step '{node.ScriptStep}' references scriptKey '{key}' owned by dutyKey '{fs.DutyKey}'.",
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
                    issues.Add(new ContentPackIssue(
                        "CROSS_REFERENCE",
                        $"flow step '{node.ScriptStep}' references missing flowScript scriptKey '{key}'.",
                        null, flow.DutyKey, flow.Role, flow.Variant, flow.Path, packId));
                }
            }
        }

        // 3) jobAxis 绑定 encounterAxis：同 encounterId 共享 encounterHash；所有折叠文件 phaseIds ⊆ encounterAxis.phaseIds
        var axes = entries.Where(e => e.Role == ContentPackRoleIds.JobAxis).ToList();
        foreach (var group in axes.GroupBy(a => a.EncounterId ?? string.Empty, StringComparer.OrdinalIgnoreCase))
        {
            var expectedHash = group.First().EncounterHash;
            foreach (var axis in group.Skip(1))
            {
                if (!string.Equals(axis.EncounterHash, expectedHash, StringComparison.Ordinal))
                {
                    issues.Add(new ContentPackIssue(
                        "CROSS_REFERENCE",
                        $"encounterHash '{axis.EncounterHash}' differs from '{expectedHash}' used by other axes of encounterId '{group.Key}'.",
                        null, axis.DutyKey, axis.Role, axis.Variant, axis.Path, packId));
                }
            }
        }

        var encounterPhases = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var encounter in entries.Where(e => e.Role == ContentPackRoleIds.EncounterAxis && !string.IsNullOrWhiteSpace(e.EncounterId)))
            encounterPhases[encounter.EncounterId!] = encounter.PhaseIds;

        if (encounterPhases.Count > 0)
        {
            foreach (var axis in axes)
            {
                if (string.IsNullOrWhiteSpace(axis.EncounterId) || !encounterPhases.TryGetValue(axis.EncounterId, out var allowedPhases))
                {
                    issues.Add(new ContentPackIssue(
                        "CROSS_REFERENCE",
                        $"jobAxis references encounterId '{axis.EncounterId}' with no encounterAxis entry.",
                        null, axis.DutyKey, axis.Role, axis.Variant, axis.Path, packId));
                    continue;
                }

                if (allowedPhases.Count == 0)
                    continue;
                foreach (var file in axis.Files)
                {
                    if (file.PhaseIds is null or { Count: 0 })
                        continue;
                    foreach (var phase in file.PhaseIds)
                    {
                        if (!allowedPhases.Contains(phase, StringComparer.Ordinal))
                        {
                            issues.Add(new ContentPackIssue(
                                "CROSS_REFERENCE",
                                $"folded job script '{file.Path}' declares phase '{phase}' not in encounterAxis phaseGraph for '{axis.EncounterId}'.",
                                null, axis.DutyKey, axis.Role, axis.Variant, file.Path, packId));
                        }
                    }
                }
            }
        }

        // 4) forecast 必须绑定已存在的 encounterAxis
        foreach (var forecast in entries.Where(e => e.Role == ContentPackRoleIds.Forecast))
        {
            if (string.IsNullOrWhiteSpace(forecast.EncounterId) || !encounterPhases.ContainsKey(forecast.EncounterId))
            {
                issues.Add(new ContentPackIssue(
                    "CROSS_REFERENCE",
                    $"forecast references encounterId '{forecast.EncounterId}' with no encounterAxis entry.",
                    null, forecast.DutyKey, forecast.Role, forecast.Variant, forecast.Path, packId));
            }
        }

        _ = roots;
    }

    private static bool IsValidOverworldCategory(string? category) =>
        category is "fate" or "hunt" or "quest" or "goldsaucer" or "removed";

    private static string? ExpectedOverworldCategoryForKey(string dutyKey)
    {
        if (dutyKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase)) return "fate";
        if (dutyKey.StartsWith("hunt_", StringComparison.OrdinalIgnoreCase)) return "hunt";
        if (dutyKey.StartsWith("quest_", StringComparison.OrdinalIgnoreCase)) return "quest";
        if (dutyKey.StartsWith("goldsaucer_", StringComparison.OrdinalIgnoreCase)) return "goldsaucer";
        if (dutyKey.StartsWith("removed_", StringComparison.OrdinalIgnoreCase)) return "removed";
        return null;
    }

    private static void ValidateOverworldParity(
        ContentPackRootMap effectiveRoots,
        IReadOnlyList<ContentPackIndexEntry> entries,
        List<ContentPackIssue> issues,
        string? packId,
        bool isOfficialPack)
    {
        var registryEntries = entries
            .Where(e => e.Role == ContentPackRoleIds.Static && string.Equals(e.Variant, "overworld/registry", StringComparison.Ordinal))
            .ToList();
        var overworldScripts = entries
            .Where(e => e.Role == ContentPackRoleIds.OverworldScript)
            .ToList();

        if (registryEntries.Count == 0 && overworldScripts.Count == 0)
            return;

        if (!isOfficialPack)
        {
            if (!issues.Any(i => i.Code == "OVERWORLD_NOT_INDEXABLE"))
                issues.Add(new ContentPackIssue("OVERWORLD_NOT_INDEXABLE", "static:overworld/registry and overworldScript are only allowed in official '_official' pack.", PackId: packId));
            return;
        }

        if (registryEntries.Count != 1)
        {
            issues.Add(new ContentPackIssue("CROSS_REFERENCE", $"official pack with overworldScript requires exactly 1 static:overworld/registry entry, got {registryEntries.Count}.", PackId: packId));
            return;
        }

        var registryPath = Path.Combine(effectiveRoots.GlobalRoot, "overworld", "overworld.json");
        if (!File.Exists(registryPath))
        {
            issues.Add(new ContentPackIssue("FILE_NOT_FOUND", "global/overworld/overworld.json not found for overworld parity check.", DutyKey: "@global", Role: ContentPackRoleIds.Static, Variant: "overworld/registry", Path: "global/overworld/overworld.json", PackId: packId));
            return;
        }

        var scriptByKey = new Dictionary<string, ContentPackIndexEntry>(StringComparer.OrdinalIgnoreCase);
        var seenDataIds = new HashSet<uint>();
        foreach (var ow in overworldScripts)
        {
            scriptByKey[ow.DutyKey] = ow;
            if (ow.DataId is > 0 and var oid && !seenDataIds.Add(oid))
                issues.Add(new ContentPackIssue("DUPLICATE_KEY", $"duplicate overworldScript dataId {oid}.", DutyKey: ow.DutyKey, Role: ow.Role, Variant: ow.Variant, Path: ow.Path, PackId: packId));
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(registryPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("entries", out var jsonEntries)
                || jsonEntries.ValueKind != JsonValueKind.Array)
            {
                issues.Add(new ContentPackIssue("CROSS_REFERENCE", "global/overworld/overworld.json must contain an entries[] array.", DutyKey: "@global", Role: ContentPackRoleIds.Static, Variant: "overworld/registry", Path: "global/overworld/overworld.json", PackId: packId));
                return;
            }

            var jsonKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in jsonEntries.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;
                var key = GetString(item, "entryKey");
                var dataId = GetUInt(item, "dataId");
                var maturity = GetString(item, "maturity");
                if (string.IsNullOrWhiteSpace(key))
                    continue;
                jsonKeys.Add(key);

                if (!scriptByKey.TryGetValue(key, out var matched))
                {
                    issues.Add(new ContentPackIssue("CROSS_REFERENCE", $"overworld.json entry '{key}' has no matching overworldScript entry in bucket-overworld.", DutyKey: key, Role: ContentPackRoleIds.OverworldScript, Variant: "main", Path: $"global/overworld/scripts/{key}", PackId: packId));
                    continue;
                }

                if (dataId is > 0 && matched.DataId != dataId)
                    issues.Add(new ContentPackIssue("CROSS_REFERENCE", $"overworldScript '{key}' dataId {matched.DataId?.ToString() ?? "null"} does not match overworld.json dataId {dataId}.", DutyKey: key, Role: matched.Role, Variant: matched.Variant, Path: matched.Path, PackId: packId));

                if (!string.IsNullOrWhiteSpace(maturity) && !string.Equals(matched.Maturity, maturity, StringComparison.Ordinal))
                    issues.Add(new ContentPackIssue("CROSS_REFERENCE", $"overworldScript '{key}' maturity '{matched.Maturity ?? "null"}' does not match overworld.json maturity '{maturity}'.", DutyKey: key, Role: matched.Role, Variant: matched.Variant, Path: matched.Path, PackId: packId));
            }

            foreach (var ow in overworldScripts)
            {
                if (!jsonKeys.Contains(ow.DutyKey))
                    issues.Add(new ContentPackIssue("CROSS_REFERENCE", $"overworldScript '{ow.DutyKey}' is not present in overworld.json.", DutyKey: ow.DutyKey, Role: ow.Role, Variant: ow.Variant, Path: ow.Path, PackId: packId));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            issues.Add(new ContentPackIssue("CROSS_REFERENCE", $"cannot read overworld.json for cross-reference check: {ex.Message}", DutyKey: "@global", Role: ContentPackRoleIds.Static, Variant: "overworld/registry", Path: "global/overworld/overworld.json", PackId: packId));
        }
    }

    private static string GetParentRelativeDir(string relativePath)
    {
        var slash = relativePath.LastIndexOf('/');
        return slash > 0 ? relativePath[..slash] : string.Empty;
    }

    private static bool IsOverworldLookupKeyName(string dutyKey) =>
        dutyKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("hunt_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("goldsaucer_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("removed_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("quest_", StringComparison.OrdinalIgnoreCase);

    private static HashSet<string> LoadOverworldKeys(string globalRoot)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var registry = Path.Combine(globalRoot, "overworld", "overworld.json");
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

    private static List<uint> ReadUIntArray(JsonElement element, string name, Action<string, string> issue)
    {
        var result = new List<uint>();
        if (!element.TryGetProperty(name, out var value))
            return result;
        if (value.ValueKind != JsonValueKind.Array)
        {
            issue("INDEX_INVALID", $"{name} must be an array of unsigned integers.");
            return result;
        }

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetUInt32(out var number))
            {
                issue("INDEX_INVALID", $"{name} must contain unsigned integers only.");
                continue;
            }

            result.Add(number);
        }

        return result;
    }

    private static List<ContentPackFileRef> ReadFiles(
        JsonElement element,
        int index,
        string dutyKey,
        string role,
        string variant,
        string path,
        string packId,
        List<ContentPackIssue> issues,
        string? shardId)
    {
        var result = new List<ContentPackFileRef>();
        if (!element.TryGetProperty("files", out var value))
            return result;
        if (value.ValueKind != JsonValueKind.Array)
        {
            issues.Add(new ContentPackIssue("FILES_INVALID", "files must be an array.", index, dutyKey, role, variant, path, packId, shardId));
            return result;
        }

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackIssue("FILES_INVALID", "files[] entry must be an object.", index, dutyKey, role, variant, path, packId, shardId));
                continue;
            }

            var filePath = GetString(item, "path") ?? string.Empty;
            var fileHash = GetString(item, "sha256") ?? string.Empty;
            if (string.IsNullOrWhiteSpace(filePath))
                issues.Add(new ContentPackIssue("FILES_INVALID", "files[] entry requires path.", index, dutyKey, role, variant, path, packId, shardId));

            List<string>? phaseIds = null;
            if (item.TryGetProperty("phaseIds", out var phaseEl))
            {
                if (phaseEl.ValueKind != JsonValueKind.Array)
                {
                    issues.Add(new ContentPackIssue("FILES_INVALID", $"files[] '{filePath}' phaseIds must be an array.", index, dutyKey, role, variant, path, packId, shardId));
                }
                else
                {
                    phaseIds = [];
                    foreach (var p in phaseEl.EnumerateArray())
                    {
                        if (p.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.GetString()))
                            phaseIds.Add(p.GetString()!);
                        else
                            issues.Add(new ContentPackIssue("FILES_INVALID", $"files[] '{filePath}' phaseIds must contain non-empty strings.", index, dutyKey, role, variant, path, packId, shardId));
                    }
                }
            }

            result.Add(new ContentPackFileRef(filePath, fileHash, phaseIds));
        }

        return result;
    }

    private static List<ContentPackFlowNode> ReadScriptNodes(
        JsonElement element,
        int index,
        string dutyKey,
        string role,
        string variant,
        string path,
        string packId,
        List<ContentPackIssue> issues,
        string? shardId)
    {
        var result = new List<ContentPackFlowNode>();
        if (!element.TryGetProperty("scriptNodes", out var value))
            return result;
        if (value.ValueKind != JsonValueKind.Array)
        {
            issues.Add(new ContentPackIssue("ROLE_KEY_MISMATCH", "scriptNodes must be an array.", index, dutyKey, role, variant, path, packId, shardId));
            return result;
        }

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackIssue("ROLE_KEY_MISMATCH", "scriptNodes[] entry must be an object.", index, dutyKey, role, variant, path, packId, shardId));
                continue;
            }

            result.Add(new ContentPackFlowNode(
                GetString(item, "id") ?? string.Empty,
                GetString(item, "scriptKey") ?? string.Empty,
                GetString(item, "scriptStep") ?? string.Empty,
                GetInt(item, "scriptTimeoutSec")));
        }

        return result;
    }
}
