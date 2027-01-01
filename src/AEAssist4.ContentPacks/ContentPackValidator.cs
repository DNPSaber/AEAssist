using System.Text.Json;

namespace AEAssist4.ContentPacks;

/// <summary>
/// Validates the Pack v2 Merkle tree from the root through duty indexes and job shards.
/// Checks bundle containment, role-specific hashes, duplicate keys and cross-references.
/// Reports invalid entries and shards before the host can publish the pack.
/// </summary>
public static class ContentPackValidator
{
    /// <summary>Pack v2 L0 根清单 schema 字符串。</summary>
    public const string ExpectedSchema = "aeassist4-content-pack-v2";

    /// <summary>Pack v2 L0 根清单 schema 版本。</summary>
    public const int ExpectedSchemaVersion = 2;

    /// <summary>Pack v2 L1 高难副本索引 schema 字符串。</summary>
    public const string ExpectedDutyIndexSchema = "aeassist4-content-pack-duty-v2";

    /// <summary>Pack v2 L1 高难副本索引 schema 版本。</summary>
    public const int ExpectedDutyIndexSchemaVersion = 2;

    /// <summary>Pack v2 L1 资料片分桶索引 schema 字符串。</summary>
    public const string ExpectedBucketIndexSchema = "aeassist4-content-pack-bucket-v2";

    /// <summary>Pack v2 L1 资料片分桶索引 schema 版本。</summary>
    public const int ExpectedBucketIndexSchemaVersion = 2;

    /// <summary>Pack v2 L2 职业轴分片 schema 字符串。</summary>
    public const string ExpectedJobShardSchema = "aeassist4-content-pack-job-shard-v2";

    /// <summary>Pack v2 L2 职业轴分片 schema 版本。</summary>
    public const int ExpectedJobShardSchemaVersion = 2;

    /// <summary>校验包目录下的 Pack v2 <c>pack.json</c>。</summary>
    public static ContentPackValidationResult Validate(
        string packDirectory,
        ContentPackRoots roots,
        string? expectedSourceId = null,
        ContentPackValidationMode mode = ContentPackValidationMode.Full)
        => ValidateCore(packDirectory, roots, expectedSourceId, mode, preloadedOverworldKeys: null);

    /// <summary>Validate a self-contained release, including references normally resolved across installed packs.</summary>
    public static ContentPackValidationResult ValidateForDistribution(string packDirectory, ContentPackRoots roots) =>
        ValidateCore(packDirectory, roots, null, ContentPackValidationMode.Full, null, forDistribution: true);

    internal static ContentPackValidationResult ValidateCore(
        string packDirectory,
        ContentPackRoots roots,
        string? expectedSourceId,
        ContentPackValidationMode mode,
        HashSet<string>? preloadedOverworldKeys,
        bool forDistribution = false)
    {
        var verifyFiles = mode == ContentPackValidationMode.Full;
        var issues = new List<ContentPackValidationIssue>();
        var entries = new List<ContentPackEntry>();
        var staticEntries = new List<ContentPackEntry>();
        var dutyIndexes = new List<ContentPackDutyIndexDescriptor>();
        var dutyBuckets = new List<ContentPackBucketDescriptor>();
        var jobShards = new List<ContentPackJobShardDescriptor>();

        var packPath = Path.Combine(packDirectory, "pack.json");
        if (!File.Exists(packPath))
        {
            issues.Add(new ContentPackValidationIssue("PACK_NOT_FOUND", $"pack.json not found under '{packDirectory}'."));
            return new ContentPackValidationResult(null, null, null, null, null, null, null, entries, issues, staticEntries, dutyIndexes, dutyBuckets, jobShards);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllText(packPath));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            issues.Add(new ContentPackValidationIssue("PACK_INVALID_JSON", $"pack.json cannot be parsed: {ex.Message}"));
            return new ContentPackValidationResult(null, null, null, null, null, null, null, entries, issues, staticEntries, dutyIndexes, dutyBuckets, jobShards);
        }

        using (document)
        {
            var rootElement = document.RootElement;
            if (rootElement.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackValidationIssue("PACK_INVALID_JSON", "pack.json root must be a JSON object."));
                return new ContentPackValidationResult(null, null, null, null, null, null, null, entries, issues, staticEntries, dutyIndexes, dutyBuckets, jobShards);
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
            if (forDistribution && (rootElement.TryGetProperty("entries", out _) || rootElement.TryGetProperty("shards", out _)))
                PackIssue("LEGACY_MANIFEST_FIELD", "Pack v2 does not allow top-level 'entries' or 'shards'.");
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

            var hasStatic = rootElement.TryGetProperty("static", out var staticElement) && staticElement.ValueKind == JsonValueKind.Array;
            if (!hasStatic)
                PackIssue("PACK_FIELD_INVALID", "static must be an array.");

            var hasDutyIndexes = rootElement.TryGetProperty("dutyIndexes", out var dutyIndexesElement) && dutyIndexesElement.ValueKind == JsonValueKind.Array;
            if (!hasDutyIndexes)
                PackIssue("PACK_FIELD_INVALID", "dutyIndexes must be an array.");

            var hasDutyBuckets = rootElement.TryGetProperty("dutyBuckets", out var dutyBucketsElement) && dutyBucketsElement.ValueKind == JsonValueKind.Array;
            if (!hasDutyBuckets)
                PackIssue("PACK_FIELD_INVALID", "dutyBuckets must be an array.");

            if (!hasStatic || !hasDutyIndexes || !hasDutyBuckets)
                return new ContentPackValidationResult(schema, schemaVersion, packId, origin, sourceId, version, priority, entries, issues, staticEntries, dutyIndexes, dutyBuckets, jobShards);

            var effectiveRoots = string.IsNullOrWhiteSpace(roots.BundleRoot)
                ? roots with { BundleRoot = Path.GetFullPath(packDirectory) }
                : roots;
            var overworldKeys = preloadedOverworldKeys ?? LoadOverworldKeys(effectiveRoots.OverworldRegistryPath);

            var isOfficialPack = string.Equals(packId, "_official", StringComparison.Ordinal)
                && string.Equals(origin, "official", StringComparison.Ordinal);

            // 1) L0 static[] 条目
            var staticIndex = 0;
            foreach (var element in staticElement.EnumerateArray())
            {
                var parsed = ParseEntry(
                    element,
                    staticIndex,
                    packId ?? string.Empty,
                    sourceId ?? string.Empty,
                    effectiveRoots,
                    overworldKeys,
                    verifyFiles,
                    issues,
                    shardId: "static",
                    allowOfficialOverworld: isOfficialPack);
                if (parsed is not null)
                {
                    if (!string.Equals(parsed.Role, ContentPackRoles.Static, StringComparison.Ordinal))
                    {
                        issues.Add(new ContentPackValidationIssue(
                            "ROLE_KEY_MISMATCH",
                            $"pack.json static[] allows only role 'static', got '{parsed.Role}'.",
                            staticIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, "static"));
                    }

                    if (!string.Equals(parsed.DutyKey, "@global", StringComparison.Ordinal))
                    {
                        issues.Add(new ContentPackValidationIssue(
                            "ROLE_KEY_MISMATCH",
                            $"static entry requires dutyKey '@global', got '{parsed.DutyKey}'.",
                            staticIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, packId, "static"));
                    }

                    staticEntries.Add(parsed);
                    entries.Add(parsed);
                }

                staticIndex++;
            }

            // 2) L0 dutyIndexes[] 与 dutyBuckets[] 描述符及副本键互斥性校验
            var seenIndexPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenDutyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var parsedDutyIndexes = ParseDutyIndexDescriptors(
                dutyIndexesElement,
                packDirectory,
                packId ?? string.Empty,
                sourceId ?? string.Empty,
                overworldKeys,
                seenIndexPaths,
                seenDutyKeys,
                issues);
            dutyIndexes.AddRange(parsedDutyIndexes);

            var parsedBuckets = ParseBucketDescriptors(
                dutyBucketsElement,
                packDirectory,
                packId ?? string.Empty,
                sourceId ?? string.Empty,
                isOfficialPack,
                overworldKeys,
                seenIndexPaths,
                seenDutyKeys,
                issues);
            dutyBuckets.AddRange(parsedBuckets);

            // 3) Full 模式下递归校验 L0 → L1 → L2 → 叶子文件哈希
            if (verifyFiles)
            {
                foreach (var dutyDesc in dutyIndexes)
                {
                    if (!TryLoadAndValidateDutyIndex(
                            packDirectory,
                            effectiveRoots,
                            dutyDesc,
                            overworldKeys,
                            verifyFiles: true,
                            out var dutyEntries,
                            out var dutyJobShards,
                            out var dutyIssues))
                    {
                        issues.AddRange(dutyIssues);
                        continue;
                    }

                    entries.AddRange(dutyEntries);
                    jobShards.AddRange(dutyJobShards);

                    ContentPackEntry? encounterAxis = null;
                    for (var i = 0; i < dutyEntries.Count; i++)
                    {
                        if (dutyEntries[i].Role == ContentPackRoles.EncounterAxis)
                        {
                            encounterAxis = dutyEntries[i];
                            break;
                        }
                    }

                    foreach (var jobShard in dutyJobShards)
                    {
                        if (!TryLoadAndValidateJobShard(
                                packDirectory,
                                effectiveRoots,
                                jobShard,
                                overworldKeys,
                                encounterAxis,
                                verifyFiles: true,
                                out var jobEntries,
                                out var jobIssues))
                        {
                            issues.AddRange(jobIssues);
                            continue;
                        }

                        entries.AddRange(jobEntries);
                    }
                }

                foreach (var bucketDesc in dutyBuckets)
                {
                    if (!TryLoadAndValidateBucketIndex(
                            packDirectory,
                            effectiveRoots,
                            bucketDesc,
                            overworldKeys,
                            verifyFiles: true,
                            out var bucketEntries,
                            out var bucketIssues))
                    {
                        issues.AddRange(bucketIssues);
                        continue;
                    }

                    entries.AddRange(bucketEntries);
                }
            }

            ValidateCrossEntryRules(entries, issues, packId, checkFlowClosure: verifyFiles);
            if (forDistribution)
                ValidateForecastAxes(entries, issues, packId);
            if (verifyFiles)
                ValidateOverworldParity(effectiveRoots, entries, issues, packId, isOfficialPack);
            return new ContentPackValidationResult(schema, schemaVersion, packId, origin, sourceId, version, priority, entries, issues, staticEntries, dutyIndexes, dutyBuckets, jobShards);
        }
    }

    internal static bool TryLoadAndValidateDutyIndex(
        string packDirectory,
        ContentPackRoots effectiveRoots,
        ContentPackDutyIndexDescriptor descriptor,
        HashSet<string> overworldKeys,
        bool verifyFiles,
        out List<ContentPackEntry> dutyEntries,
        out List<ContentPackJobShardDescriptor> jobShards,
        out List<ContentPackValidationIssue> issues)
    {
        dutyEntries = [];
        jobShards = [];
        issues = [];
        var issueList = issues;
        var shardLabel = $"duties/{descriptor.DutyKey}";

        void IndexIssue(string code, string message) =>
            issueList.Add(new ContentPackValidationIssue(code, message, DutyKey: descriptor.DutyKey, Path: descriptor.Path, PackId: descriptor.PackId, ShardId: shardLabel));

        if (!TryOpenVerifiedJson(packDirectory, descriptor.Path, descriptor.Sha256, IndexIssue, out var doc))
            return false;

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                IndexIssue("SHARD_INVALID_JSON", "duty index root must be a JSON object.");
                return false;
            }

            var schema = GetString(root, "schema");
            var schemaVersion = GetInt(root, "schemaVersion");
            var packId = GetString(root, "packId");
            var sourceId = GetString(root, "sourceId");
            var dutyKey = GetString(root, "dutyKey");
            var territoryId = GetUInt(root, "territoryId");
            var cfcId = GetUInt(root, "cfcId");
            var encounterId = GetString(root, "encounterId");

            if (!string.Equals(schema, ExpectedDutyIndexSchema, StringComparison.Ordinal))
                IndexIssue("SCHEMA_UNSUPPORTED", $"duty index schema must be '{ExpectedDutyIndexSchema}', got '{schema ?? "<missing>"}'.");
            if (schemaVersion != ExpectedDutyIndexSchemaVersion)
                IndexIssue("SCHEMA_UNSUPPORTED", $"duty index schemaVersion must be {ExpectedDutyIndexSchemaVersion}, got '{schemaVersion?.ToString() ?? "<missing>"}'.");
            if (!string.Equals(packId, descriptor.PackId, StringComparison.Ordinal))
                IndexIssue("SHARD_SCOPE_MISMATCH", $"duty index packId '{packId}' does not match pack '{descriptor.PackId}'.");
            if (!string.Equals(sourceId, descriptor.SourceId, StringComparison.OrdinalIgnoreCase))
                IndexIssue("SHARD_SCOPE_MISMATCH", $"duty index sourceId '{sourceId}' does not match pack sourceId '{descriptor.SourceId}'.");
            if (!string.Equals(dutyKey, descriptor.DutyKey, StringComparison.Ordinal))
                IndexIssue("SHARD_SCOPE_MISMATCH", $"duty index dutyKey '{dutyKey}' does not match descriptor '{descriptor.DutyKey}'.");
            if (territoryId != descriptor.TerritoryId)
                IndexIssue("SHARD_SCOPE_MISMATCH", $"duty index territoryId '{territoryId}' does not match descriptor '{descriptor.TerritoryId}'.");
            if (cfcId != descriptor.CfcId)
                IndexIssue("SHARD_SCOPE_MISMATCH", $"duty index cfcId '{cfcId}' does not match descriptor '{descriptor.CfcId}'.");
            if (!string.Equals(encounterId, descriptor.EncounterId, StringComparison.Ordinal))
                IndexIssue("SHARD_SCOPE_MISMATCH", $"duty index encounterId '{encounterId}' does not match descriptor '{descriptor.EncounterId}'.");

            if (!root.TryGetProperty("entries", out var entriesElement) || entriesElement.ValueKind != JsonValueKind.Array)
            {
                IndexIssue("SHARD_INVALID", "duty index entries must be an array.");
                return false;
            }

            if (!root.TryGetProperty("jobShards", out var jobShardsElement) || jobShardsElement.ValueKind != JsonValueKind.Array)
            {
                IndexIssue("SHARD_INVALID", "duty index jobShards must be an array.");
                return false;
            }

            var actualRoles = new HashSet<string>(StringComparer.Ordinal);
            var localIndex = 0;
            var hasFlow = false;
            foreach (var entryElement in entriesElement.EnumerateArray())
            {
                var parsed = ParseEntry(entryElement, localIndex, descriptor.PackId, descriptor.SourceId, effectiveRoots, overworldKeys, verifyFiles, issueList, shardLabel);
                if (parsed is not null)
                {
                    if (!string.Equals(parsed.DutyKey, descriptor.DutyKey, StringComparison.Ordinal))
                        issueList.Add(new ContentPackValidationIssue("SHARD_SCOPE_MISMATCH", $"entry dutyKey '{parsed.DutyKey}' must equal '{descriptor.DutyKey}'.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, shardLabel));
                    if (parsed.Role is ContentPackRoles.Static or ContentPackRoles.JobAxis or ContentPackRoles.OverworldScript)
                        issueList.Add(new ContentPackValidationIssue("SHARD_SCOPE_MISMATCH", $"duty index entries[] must not contain role '{parsed.Role}'.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, shardLabel));
                    actualRoles.Add(parsed.Role);
                    if (parsed.Role is ContentPackRoles.Flow or ContentPackRoles.FlowScript)
                        hasFlow = true;
                    dutyEntries.Add(parsed);
                }

                localIndex++;
            }

            if (localIndex != descriptor.EntryCount)
                IndexIssue("SHARD_COUNT_MISMATCH", $"duty index entryCount mismatch (declared {descriptor.EntryCount}, actual {localIndex}).");

            var seenAcrIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var jobShardIndex = 0;
            var hasJobAxisEntries = false;
            foreach (var jsElement in jobShardsElement.EnumerateArray())
            {
                if (jsElement.ValueKind != JsonValueKind.Object)
                {
                    IndexIssue("SHARD_INVALID", $"jobShards[{jobShardIndex}] must be a JSON object.");
                    jobShardIndex++;
                    continue;
                }

                var acrId = GetString(jsElement, "acrId") ?? string.Empty;
                var jsPath = GetString(jsElement, "path") ?? string.Empty;
                var jsSha = GetString(jsElement, "sha256") ?? string.Empty;
                var jsCount = GetInt(jsElement, "entryCount");
                var jsValid = true;
                var jsLabel = string.IsNullOrWhiteSpace(acrId) ? $"{shardLabel}/jobShards[{jobShardIndex}]" : $"timeline/{descriptor.DutyKey}/{acrId}";

                void JobDescIssue(string code, string message) =>
                    issueList.Add(new ContentPackValidationIssue(code, message, DutyKey: descriptor.DutyKey, Role: ContentPackRoles.JobAxis, Variant: acrId, Path: jsPath, PackId: descriptor.PackId, ShardId: jsLabel));

                if (string.IsNullOrWhiteSpace(acrId))
                {
                    JobDescIssue("SHARD_INVALID", "jobShard acrId is required.");
                    jsValid = false;
                }
                else if (!seenAcrIds.Add(acrId))
                {
                    JobDescIssue("SHARD_DUPLICATE", $"duplicate jobShard acrId '{acrId}' in duty '{descriptor.DutyKey}'.");
                    jsValid = false;
                }

                if (!ContentPackPathPolicy.TryValidateJobShardPath(descriptor.DutyKey, acrId, jsPath, out var pathCode, out var pathMsg))
                {
                    JobDescIssue(pathCode, pathMsg);
                    jsValid = false;
                }
                else if (!ContentPackPathPolicy.TryResolveWithinRootLexical(packDirectory, jsPath, out _, out var lexCode, out var lexMsg))
                {
                    JobDescIssue(lexCode, lexMsg);
                    jsValid = false;
                }

                if (!ContentPackPathPolicy.IsSha256Hex(jsSha))
                {
                    JobDescIssue("HASH_INVALID", "jobShard sha256 must be 64 lowercase hexadecimal characters.");
                    jsValid = false;
                }

                if (jsCount is null or < 0)
                {
                    JobDescIssue("SHARD_INVALID", "jobShard entryCount must be a non-negative integer.");
                    jsValid = false;
                }

                if (jsValid)
                {
                    if (jsCount!.Value > 0)
                        hasJobAxisEntries = true;
                    jobShards.Add(new ContentPackJobShardDescriptor
                    {
                        PackId = descriptor.PackId,
                        SourceId = descriptor.SourceId,
                        DutyKey = descriptor.DutyKey,
                        AcrId = acrId,
                        Path = jsPath,
                        Sha256 = jsSha,
                        EntryCount = jsCount.Value,
                    });
                }

                jobShardIndex++;
            }

            if (jobShardIndex != descriptor.JobShardCount)
                IndexIssue("SHARD_COUNT_MISMATCH", $"duty index jobShardCount mismatch (declared {descriptor.JobShardCount}, actual {jobShardIndex}).");

            if (hasJobAxisEntries)
                actualRoles.Add(ContentPackRoles.JobAxis);

            var declaredRoles = new HashSet<string>(descriptor.Roles, StringComparer.Ordinal);
            if (!actualRoles.SetEquals(declaredRoles))
            {
                IndexIssue(
                    "SHARD_SCOPE_MISMATCH",
                    $"duty index roles mismatch (declared [{string.Join(",", descriptor.Roles)}], actual [{string.Join(",", actualRoles.OrderBy(r => r, StringComparer.Ordinal))}]).");
            }

            if (issueList.Count == 0)
                ValidateCrossEntryRules(dutyEntries, issueList, descriptor.PackId, checkFlowClosure: hasFlow);
            if (issueList.Count == 0)
                ContentPackForecastBinding.Validate(dutyEntries, issueList, effectiveRoots.BundleRoot, verifyFiles);
        }

        if (issueList.Count > 0)
        {
            dutyEntries = [];
            jobShards = [];
            return false;
        }

        return true;
    }

    internal static bool TryLoadAndValidateBucketIndex(
        string packDirectory,
        ContentPackRoots effectiveRoots,
        ContentPackBucketDescriptor descriptor,
        HashSet<string> overworldKeys,
        bool verifyFiles,
        out List<ContentPackEntry> bucketEntries,
        out List<ContentPackValidationIssue> issues)
    {
        bucketEntries = [];
        issues = [];
        var issueList = issues;

        void BucketIssue(string code, string message) =>
            issueList.Add(new ContentPackValidationIssue(code, message, Path: descriptor.Path, PackId: descriptor.PackId, ShardId: descriptor.Id));

        if (!TryOpenVerifiedJson(packDirectory, descriptor.Path, descriptor.Sha256, BucketIssue, out var doc))
            return false;

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                BucketIssue("SHARD_INVALID_JSON", "bucket index root must be a JSON object.");
                return false;
            }

            var schema = GetString(root, "schema");
            var schemaVersion = GetInt(root, "schemaVersion");
            var packId = GetString(root, "packId");
            var sourceId = GetString(root, "sourceId");
            var bucketId = GetString(root, "bucketId");
            var expansion = GetString(root, "expansion");

            if (!string.Equals(schema, ExpectedBucketIndexSchema, StringComparison.Ordinal))
                BucketIssue("SCHEMA_UNSUPPORTED", $"bucket schema must be '{ExpectedBucketIndexSchema}', got '{schema ?? "<missing>"}'.");
            if (schemaVersion != ExpectedBucketIndexSchemaVersion)
                BucketIssue("SCHEMA_UNSUPPORTED", $"bucket schemaVersion must be {ExpectedBucketIndexSchemaVersion}, got '{schemaVersion?.ToString() ?? "<missing>"}'.");
            if (!string.Equals(packId, descriptor.PackId, StringComparison.Ordinal))
                BucketIssue("SHARD_SCOPE_MISMATCH", $"bucket packId '{packId}' does not match pack '{descriptor.PackId}'.");
            if (!string.Equals(sourceId, descriptor.SourceId, StringComparison.OrdinalIgnoreCase))
                BucketIssue("SHARD_SCOPE_MISMATCH", $"bucket sourceId '{sourceId}' does not match pack sourceId '{descriptor.SourceId}'.");
            if (!string.Equals(bucketId, descriptor.Id, StringComparison.Ordinal))
                BucketIssue("SHARD_SCOPE_MISMATCH", $"bucket bucketId '{bucketId}' does not match descriptor id '{descriptor.Id}'.");
            if (!string.Equals(expansion, descriptor.Expansion, StringComparison.Ordinal))
                BucketIssue("SHARD_SCOPE_MISMATCH", $"bucket expansion '{expansion}' does not match descriptor '{descriptor.Expansion}'.");

            if (!root.TryGetProperty("entries", out var entriesElement) || entriesElement.ValueKind != JsonValueKind.Array)
            {
                BucketIssue("SHARD_INVALID", "bucket entries must be an array.");
                return false;
            }

            var isOverworldBucket = string.Equals(descriptor.Expansion, "overworld", StringComparison.Ordinal);
            var isOfficialOverworldBucket = isOverworldBucket && string.Equals(descriptor.PackId, "_official", StringComparison.Ordinal);
            if (isOverworldBucket && !isOfficialOverworldBucket)
                BucketIssue("OVERWORLD_NOT_INDEXABLE", "bucket-overworld is only allowed in official '_official' pack.");

            var actualRoles = new HashSet<string>(StringComparer.Ordinal);
            var actualDutyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var actualTerritoryIds = new HashSet<uint>();
            var actualScriptKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenOverworldDataIds = new HashSet<uint>();
            var hasFlow = false;

            var localIndex = 0;
            foreach (var entryElement in entriesElement.EnumerateArray())
            {
                var parsed = ParseEntry(
                    entryElement,
                    localIndex,
                    descriptor.PackId,
                    descriptor.SourceId,
                    effectiveRoots,
                    overworldKeys,
                    verifyFiles,
                    issueList,
                    descriptor.Id,
                    allowOfficialOverworld: isOfficialOverworldBucket);
                if (parsed is not null)
                {
                    if (parsed.Role is ContentPackRoles.Static or ContentPackRoles.EncounterAxis or ContentPackRoles.JobAxis
                        || parsed.Role == ContentPackRoles.Forecast && !ContentPackForecastBinding.IsScriptOnly(parsed))
                    {
                        issueList.Add(new ContentPackValidationIssue(
                            "SHARD_SCOPE_MISMATCH",
                            $"bucket index entries[] must not contain role '{parsed.Role}'.",
                            localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, descriptor.Id));
                    }
                    else if (isOverworldBucket && parsed.Role != ContentPackRoles.OverworldScript)
                    {
                        issueList.Add(new ContentPackValidationIssue(
                            "SHARD_SCOPE_MISMATCH",
                            $"bucket-overworld entries[] allows only role 'overworldScript', got '{parsed.Role}'.",
                            localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, descriptor.Id));
                    }
                    else if (!isOverworldBucket && parsed.Role == ContentPackRoles.OverworldScript)
                    {
                        issueList.Add(new ContentPackValidationIssue(
                            "SHARD_SCOPE_MISMATCH",
                            $"non-overworld bucket '{descriptor.Id}' must not contain role 'overworldScript'.",
                            localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, descriptor.Id));
                    }

                    if (isOverworldBucket && parsed.Role == ContentPackRoles.OverworldScript && parsed.DataId is > 0 and var oid && !seenOverworldDataIds.Add(oid))
                    {
                        issueList.Add(new ContentPackValidationIssue(
                            "DUPLICATE_KEY",
                            $"duplicate overworldScript dataId {oid} in bucket-overworld.",
                            localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, descriptor.Id));
                    }

                    actualRoles.Add(parsed.Role);
                    actualDutyKeys.Add(parsed.DutyKey);
                    if (parsed.TerritoryId is { } tid && tid != 0u)
                        actualTerritoryIds.Add(tid);
                    if (parsed.Role == ContentPackRoles.FlowScript && !string.IsNullOrWhiteSpace(parsed.ScriptKey))
                        actualScriptKeys.Add(parsed.ScriptKey);
                    if (parsed.Role is ContentPackRoles.Flow or ContentPackRoles.FlowScript)
                        hasFlow = true;
                    bucketEntries.Add(parsed);
                }

                localIndex++;
            }

            if (localIndex != descriptor.EntryCount)
                BucketIssue("SHARD_COUNT_MISMATCH", $"bucket entryCount mismatch (declared {descriptor.EntryCount}, actual {localIndex}).");

            var declaredRoles = new HashSet<string>(descriptor.Roles, StringComparer.Ordinal);
            if (!actualRoles.SetEquals(declaredRoles))
                BucketIssue("SHARD_SCOPE_MISMATCH", $"bucket roles mismatch (declared [{string.Join(",", descriptor.Roles)}], actual [{string.Join(",", actualRoles.OrderBy(r => r, StringComparer.Ordinal))}]).");

            var declaredDutyKeys = new HashSet<string>(descriptor.DutyKeys, StringComparer.OrdinalIgnoreCase);
            if (!actualDutyKeys.SetEquals(declaredDutyKeys))
                BucketIssue("SHARD_SCOPE_MISMATCH", "bucket dutyKeys[] do not match L0 descriptor.");

            var declaredTerritoryIds = new HashSet<uint>(descriptor.TerritoryIds);
            if (!actualTerritoryIds.SetEquals(declaredTerritoryIds))
                BucketIssue("SHARD_SCOPE_MISMATCH", "bucket territoryIds[] do not match L0 descriptor.");

            var declaredScriptKeys = new HashSet<string>(descriptor.ScriptKeys, StringComparer.OrdinalIgnoreCase);
            if (!actualScriptKeys.SetEquals(declaredScriptKeys))
                BucketIssue("SHARD_SCOPE_MISMATCH", "bucket scriptKeys[] do not match L0 descriptor.");

            if (issueList.Count == 0)
                ValidateCrossEntryRules(bucketEntries, issueList, descriptor.PackId, checkFlowClosure: hasFlow);
            if (issueList.Count == 0)
                ContentPackForecastBinding.Validate(bucketEntries, issueList, effectiveRoots.BundleRoot, verifyFiles);
        }

        if (issueList.Count > 0)
        {
            bucketEntries = [];
            return false;
        }

        return true;
    }

    internal static bool TryLoadAndValidateJobShard(
        string packDirectory,
        ContentPackRoots effectiveRoots,
        ContentPackJobShardDescriptor descriptor,
        HashSet<string> overworldKeys,
        ContentPackEntry? encounterAxis,
        bool verifyFiles,
        out List<ContentPackEntry> jobEntries,
        out List<ContentPackValidationIssue> issues)
    {
        jobEntries = [];
        issues = [];
        var issueList = issues;
        var shardLabel = $"timeline/{descriptor.DutyKey}/{descriptor.AcrId}";

        void ShardIssue(string code, string message) =>
            issueList.Add(new ContentPackValidationIssue(code, message, DutyKey: descriptor.DutyKey, Role: ContentPackRoles.JobAxis, Variant: descriptor.AcrId, Path: descriptor.Path, PackId: descriptor.PackId, ShardId: shardLabel));

        if (!TryOpenVerifiedJson(packDirectory, descriptor.Path, descriptor.Sha256, ShardIssue, out var doc))
            return false;

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                ShardIssue("SHARD_INVALID_JSON", "job shard root must be a JSON object.");
                return false;
            }

            var schema = GetString(root, "schema");
            var schemaVersion = GetInt(root, "schemaVersion");
            var packId = GetString(root, "packId");
            var sourceId = GetString(root, "sourceId");
            var dutyKey = GetString(root, "dutyKey");
            var acrId = GetString(root, "acrId");

            if (!string.Equals(schema, ExpectedJobShardSchema, StringComparison.Ordinal))
                ShardIssue("SCHEMA_UNSUPPORTED", $"job shard schema must be '{ExpectedJobShardSchema}', got '{schema ?? "<missing>"}'.");
            if (schemaVersion != ExpectedJobShardSchemaVersion)
                ShardIssue("SCHEMA_UNSUPPORTED", $"job shard schemaVersion must be {ExpectedJobShardSchemaVersion}, got '{schemaVersion?.ToString() ?? "<missing>"}'.");
            if (!string.Equals(packId, descriptor.PackId, StringComparison.Ordinal))
                ShardIssue("SHARD_SCOPE_MISMATCH", $"job shard packId '{packId}' does not match pack '{descriptor.PackId}'.");
            if (!string.Equals(sourceId, descriptor.SourceId, StringComparison.OrdinalIgnoreCase))
                ShardIssue("SHARD_SCOPE_MISMATCH", $"job shard sourceId '{sourceId}' does not match pack sourceId '{descriptor.SourceId}'.");
            if (!string.Equals(dutyKey, descriptor.DutyKey, StringComparison.Ordinal))
                ShardIssue("SHARD_SCOPE_MISMATCH", $"job shard dutyKey '{dutyKey}' does not match descriptor '{descriptor.DutyKey}'.");
            if (!string.Equals(acrId, descriptor.AcrId, StringComparison.OrdinalIgnoreCase))
                ShardIssue("SHARD_SCOPE_MISMATCH", $"job shard acrId '{acrId}' does not match descriptor '{descriptor.AcrId}'.");

            if (!root.TryGetProperty("entries", out var entriesElement) || entriesElement.ValueKind != JsonValueKind.Array)
            {
                ShardIssue("SHARD_INVALID", "job shard entries must be an array.");
                return false;
            }

            var localIndex = 0;
            foreach (var entryElement in entriesElement.EnumerateArray())
            {
                var parsed = ParseEntry(entryElement, localIndex, descriptor.PackId, descriptor.SourceId, effectiveRoots, overworldKeys, verifyFiles, issueList, shardLabel);
                if (parsed is not null)
                {
                    if (!string.Equals(parsed.Role, ContentPackRoles.JobAxis, StringComparison.Ordinal))
                        issueList.Add(new ContentPackValidationIssue("SHARD_SCOPE_MISMATCH", $"job shard entry role must be 'jobAxis', got '{parsed.Role}'.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, shardLabel));
                    if (!string.Equals(parsed.DutyKey, descriptor.DutyKey, StringComparison.Ordinal))
                        issueList.Add(new ContentPackValidationIssue("SHARD_SCOPE_MISMATCH", $"job shard entry dutyKey '{parsed.DutyKey}' must equal '{descriptor.DutyKey}'.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, shardLabel));
                    if (!string.Equals(parsed.AcrId, descriptor.AcrId, StringComparison.OrdinalIgnoreCase))
                        issueList.Add(new ContentPackValidationIssue("SHARD_SCOPE_MISMATCH", $"job shard entry acrId '{parsed.AcrId}' must equal '{descriptor.AcrId}'.", localIndex, parsed.DutyKey, parsed.Role, parsed.Variant, parsed.Path, descriptor.PackId, shardLabel));

                    if (encounterAxis is not null)
                        ValidateJobAxisAgainstEncounter(parsed, encounterAxis, issueList, descriptor.PackId, shardLabel);

                    jobEntries.Add(parsed);
                }

                localIndex++;
            }

            if (localIndex != descriptor.EntryCount)
                ShardIssue("SHARD_COUNT_MISMATCH", $"job shard entryCount mismatch (declared {descriptor.EntryCount}, actual {localIndex}).");

            if (issueList.Count == 0 && jobEntries.Count > 1)
                ValidateCrossEntryRules(jobEntries, issueList, descriptor.PackId, checkFlowClosure: false);
        }

        if (issueList.Count > 0)
        {
            jobEntries = [];
            return false;
        }

        return true;
    }

    private static bool TryOpenVerifiedJson(
        string packDirectory,
        string relativePath,
        string expectedSha256,
        Action<string, string> issue,
        out JsonDocument document)
    {
        document = null!;
        if (!ContentPackPathPolicy.TryResolveWithinRoot(packDirectory, relativePath, out var fullPath, out var resolveCode, out var resolveMsg))
        {
            issue(resolveCode, resolveMsg);
            return false;
        }

        if (!File.Exists(fullPath))
        {
            issue("SHARD_NOT_FOUND", $"index file not found: {relativePath}");
            return false;
        }

        string actualHash;
        try
        {
            actualHash = ContentPackPathPolicy.Sha256File(fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            issue("SHARD_INVALID_JSON", $"index file cannot be read: {ex.Message}");
            return false;
        }

        if (!string.Equals(actualHash, expectedSha256, StringComparison.Ordinal))
        {
            issue("SHARD_HASH_MISMATCH", $"index hash mismatch (expected {expectedSha256}, actual {actualHash}).");
            return false;
        }

        try
        {
            document = JsonDocument.Parse(File.ReadAllText(fullPath));
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            issue("SHARD_INVALID_JSON", $"index file cannot be parsed: {ex.Message}");
            return false;
        }
    }

    private static List<ContentPackDutyIndexDescriptor> ParseDutyIndexDescriptors(
        JsonElement element,
        string packDirectory,
        string packId,
        string sourceId,
        HashSet<string> overworldKeys,
        HashSet<string> seenIndexPaths,
        HashSet<string> seenDutyKeys,
        List<ContentPackValidationIssue> issues)
    {
        var result = new List<ContentPackDutyIndexDescriptor>();
        var idx = 0;
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackValidationIssue("SHARD_INVALID", $"dutyIndexes[{idx}] must be a JSON object.", PackId: packId));
                idx++;
                continue;
            }

            var dutyKey = GetString(item, "dutyKey") ?? string.Empty;
            var path = GetString(item, "path") ?? string.Empty;
            var sha256 = GetString(item, "sha256") ?? string.Empty;
            var entryCount = GetInt(item, "entryCount");
            var jobShardCount = GetInt(item, "jobShardCount");
            var territoryId = GetUInt(item, "territoryId");
            var cfcId = GetUInt(item, "cfcId");
            var encounterId = GetString(item, "encounterId");
            var label = string.IsNullOrWhiteSpace(dutyKey) ? $"dutyIndexes[{idx}]" : $"duties/{dutyKey}";

            void DescIssue(string code, string message) =>
                issues.Add(new ContentPackValidationIssue(code, message, DutyKey: dutyKey, Path: path, PackId: packId, ShardId: label));

            var valid = true;
            if (string.IsNullOrWhiteSpace(dutyKey) || string.Equals(dutyKey, "@global", StringComparison.Ordinal))
            {
                DescIssue("SHARD_INVALID", "dutyIndex dutyKey is required and must not be '@global'.");
                valid = false;
            }
            else if (overworldKeys.Contains(dutyKey) || IsOverworldLookupKeyName(dutyKey))
            {
                DescIssue("OVERWORLD_NOT_INDEXABLE", $"overworld dutyKey '{dutyKey}' must not be indexed.");
                valid = false;
            }
            else if (!seenDutyKeys.Add(dutyKey))
            {
                DescIssue("SHARD_DUPLICATE", $"duplicate dutyKey '{dutyKey}' across L0 descriptors.");
                valid = false;
            }

            if (!ContentPackPathPolicy.TryValidateDutyIndexPath(dutyKey, path, out var pathCode, out var pathMsg))
            {
                DescIssue(pathCode, pathMsg);
                valid = false;
            }
            else if (!ContentPackPathPolicy.TryResolveWithinRootLexical(packDirectory, path, out _, out var lexCode, out var lexMsg))
            {
                DescIssue(lexCode, lexMsg);
                valid = false;
            }
            else if (!seenIndexPaths.Add(path))
            {
                DescIssue("SHARD_DUPLICATE", $"duplicate index path '{path}'.");
                valid = false;
            }

            if (!ContentPackPathPolicy.IsSha256Hex(sha256))
            {
                DescIssue("HASH_INVALID", "dutyIndex sha256 must be 64 lowercase hexadecimal characters.");
                valid = false;
            }

            if (entryCount is null or < 0)
            {
                DescIssue("SHARD_INVALID", "dutyIndex entryCount must be a non-negative integer.");
                valid = false;
            }

            if (jobShardCount is null or < 0)
            {
                DescIssue("SHARD_INVALID", "dutyIndex jobShardCount must be a non-negative integer.");
                valid = false;
            }

            var roles = ReadStringArray(item, "roles", DescIssue);
            if (roles.Count == 0)
            {
                DescIssue("SHARD_INVALID", "dutyIndex roles[] must be non-empty.");
                valid = false;
            }
            else
            {
                foreach (var role in roles)
                {
                    if (!ContentPackRoles.IsKnown(role))
                    {
                        DescIssue("ROLE_UNKNOWN", $"dutyIndex declares unknown role '{role}'.");
                        valid = false;
                    }
                    else if (role is ContentPackRoles.Static or ContentPackRoles.OverworldScript)
                    {
                        DescIssue("SHARD_INVALID", $"dutyIndex roles[] must not include '{role}'.");
                        valid = false;
                    }
                }
            }

            if (valid)
            {
                result.Add(new ContentPackDutyIndexDescriptor
                {
                    PackId = packId,
                    SourceId = sourceId,
                    DutyKey = dutyKey,
                    TerritoryId = territoryId,
                    CfcId = cfcId,
                    EncounterId = encounterId,
                    Path = path,
                    Sha256 = sha256,
                    EntryCount = entryCount!.Value,
                    JobShardCount = jobShardCount!.Value,
                    Roles = roles,
                });
            }

            idx++;
        }

        return result;
    }

    private static List<ContentPackBucketDescriptor> ParseBucketDescriptors(
        JsonElement element,
        string packDirectory,
        string packId,
        string sourceId,
        bool isOfficialPack,
        HashSet<string> overworldKeys,
        HashSet<string> seenIndexPaths,
        HashSet<string> seenDutyKeys,
        List<ContentPackValidationIssue> issues)
    {
        var result = new List<ContentPackBucketDescriptor>();
        var seenBucketIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenExpansions = new HashSet<string>(StringComparer.Ordinal);
        var idx = 0;

        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new ContentPackValidationIssue("SHARD_INVALID", $"dutyBuckets[{idx}] must be a JSON object.", PackId: packId));
                idx++;
                continue;
            }

            var id = GetString(item, "id") ?? string.Empty;
            var expansion = GetString(item, "expansion") ?? string.Empty;
            var path = GetString(item, "path") ?? string.Empty;
            var sha256 = GetString(item, "sha256") ?? string.Empty;
            var entryCount = GetInt(item, "entryCount");
            var label = string.IsNullOrWhiteSpace(id) ? $"dutyBuckets[{idx}]" : id;
            var isOverworldBucket = string.Equals(expansion, "overworld", StringComparison.Ordinal);

            void DescIssue(string code, string message) =>
                issues.Add(new ContentPackValidationIssue(code, message, Path: path, PackId: packId, ShardId: label));

            var valid = true;
            if (!ContentPackPathPolicy.IsAllowedExpansionSlug(expansion))
            {
                DescIssue("SHARD_INVALID", $"bucket expansion '{expansion}' is invalid.");
                valid = false;
            }
            else if (!seenExpansions.Add(expansion))
            {
                DescIssue("SHARD_DUPLICATE", $"duplicate bucket expansion '{expansion}'.");
                valid = false;
            }
            else if (isOverworldBucket && !isOfficialPack)
            {
                DescIssue("OVERWORLD_NOT_INDEXABLE", "bucket-overworld is only allowed in official '_official' pack.");
                valid = false;
            }

            var expectedId = $"duties/bucket-{expansion}";
            if (string.IsNullOrWhiteSpace(id) || (ContentPackPathPolicy.IsAllowedExpansionSlug(expansion) && !string.Equals(id, expectedId, StringComparison.Ordinal)))
            {
                DescIssue("SHARD_INVALID", $"bucket id '{id}' must equal '{expectedId}'.");
                valid = false;
            }
            else if (!seenBucketIds.Add(id))
            {
                DescIssue("SHARD_DUPLICATE", $"duplicate bucket id '{id}'.");
                valid = false;
            }

            if (!ContentPackPathPolicy.TryValidateBucketIndexPath(expansion, path, out var pathCode, out var pathMsg))
            {
                DescIssue(pathCode, pathMsg);
                valid = false;
            }
            else if (!ContentPackPathPolicy.TryResolveWithinRootLexical(packDirectory, path, out _, out var lexCode, out var lexMsg))
            {
                DescIssue(lexCode, lexMsg);
                valid = false;
            }
            else if (!seenIndexPaths.Add(path))
            {
                DescIssue("SHARD_DUPLICATE", $"duplicate index path '{path}'.");
                valid = false;
            }

            if (!ContentPackPathPolicy.IsSha256Hex(sha256))
            {
                DescIssue("HASH_INVALID", "bucket sha256 must be 64 lowercase hexadecimal characters.");
                valid = false;
            }

            if (entryCount is null or <= 0)
            {
                DescIssue("SHARD_INVALID", "bucket entryCount must be a positive integer (empty buckets must not be emitted).");
                valid = false;
            }

            var roles = ReadStringArray(item, "roles", DescIssue);
            if (roles.Count == 0)
            {
                DescIssue("SHARD_INVALID", "bucket roles[] must be non-empty.");
                valid = false;
            }
            else
            {
                foreach (var role in roles)
                {
                    if (!ContentPackRoles.IsKnown(role))
                    {
                        DescIssue("ROLE_UNKNOWN", $"bucket declares unknown role '{role}'.");
                        valid = false;
                    }
                    else if (role is ContentPackRoles.Static or ContentPackRoles.EncounterAxis or ContentPackRoles.JobAxis)
                    {
                        DescIssue("SHARD_INVALID", $"bucket roles[] must not include '{role}'.");
                        valid = false;
                    }
                    else if (isOverworldBucket && role != ContentPackRoles.OverworldScript)
                    {
                        DescIssue("SHARD_INVALID", $"bucket-overworld roles[] allows only 'overworldScript', got '{role}'.");
                        valid = false;
                    }
                    else if (!isOverworldBucket && role == ContentPackRoles.OverworldScript)
                    {
                        DescIssue("SHARD_INVALID", $"bucket '{id}' must not include 'overworldScript'.");
                        valid = false;
                    }
                }
            }

            if (!item.TryGetProperty("territoryIds", out _))
            {
                DescIssue("SHARD_INVALID", "bucket territoryIds[] is required.");
                valid = false;
            }

            var territoryIds = ReadUIntArray(item, "territoryIds", DescIssue);
            var dutyKeys = ReadStringArray(item, "dutyKeys", DescIssue);
            if (dutyKeys.Count == 0)
            {
                DescIssue("SHARD_INVALID", "bucket dutyKeys[] must be non-empty.");
                valid = false;
            }
            else
            {
                foreach (var dk in dutyKeys)
                {
                    if (string.Equals(dk, "@global", StringComparison.Ordinal))
                    {
                        DescIssue("SHARD_INVALID", "bucket dutyKeys[] must not contain '@global'.");
                        valid = false;
                    }
                    else if (!isOverworldBucket && (overworldKeys.Contains(dk) || IsOverworldLookupKeyName(dk)))
                    {
                        DescIssue("OVERWORLD_NOT_INDEXABLE", $"overworld dutyKey '{dk}' must not be indexed in bucket.");
                        valid = false;
                    }
                    else if (!seenDutyKeys.Add(dk))
                    {
                        DescIssue("SHARD_DUPLICATE", $"dutyKey '{dk}' collides with another L0 dutyIndex or dutyBucket.");
                        valid = false;
                    }
                }
            }

            var scriptKeys = ReadStringArray(item, "scriptKeys", DescIssue);

            if (valid)
            {
                result.Add(new ContentPackBucketDescriptor
                {
                    PackId = packId,
                    SourceId = sourceId,
                    Id = id,
                    Expansion = expansion,
                    Path = path,
                    Sha256 = sha256,
                    EntryCount = entryCount!.Value,
                    Roles = roles,
                    TerritoryIds = territoryIds,
                    DutyKeys = dutyKeys,
                    ScriptKeys = scriptKeys,
                });
            }

            idx++;
        }

        return result;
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
        string? shardId,
        bool allowOfficialOverworld = false)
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

        var pathOk = ContentPackPathPolicy.TryValidateContentEntryPath(role, dutyKey, path, out var pathCode, out var pathMessage, allowOfficialOverworld, variant);
        if (!pathOk)
            Issue(pathCode, pathMessage);

        var isAllowedOverworldEntry = allowOfficialOverworld
            && (ContentPackPathPolicy.IsOfficialOverworldRegistryEntry(role, dutyKey, variant, path)
                || ContentPackPathPolicy.IsOfficialOverworldScriptPath(role, dutyKey, path));
        if (!isAllowedOverworldEntry && (overworldKeys.Contains(dutyKey) || IsOverworldLookupKeyName(dutyKey)))
            Issue("OVERWORLD_NOT_INDEXABLE", "overworld registry/scripts are only allowed in official '_official' pack as static:overworld/registry or overworldScript.");

        string? fullPath = null;
        if (rootValid && pathOk && roots.TryGetRoot(rootAlias, out var rootDirectory))
        {
            var resolvedOk = verifyFiles
                ? ContentPackPathPolicy.TryResolveWithinRoot(rootDirectory, path, out var resolved, out var resolveCode, out var resolveMessage)
                : ContentPackPathPolicy.TryResolveWithinRootLexical(rootDirectory, path, out resolved, out resolveCode, out resolveMessage);
            if (!resolvedOk)
                Issue(resolveCode, resolveMessage);
            else
                fullPath = resolved;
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

        if (role == ContentPackRoles.JobAxis && element.TryGetProperty("scripts", out _))
            Issue("ROLE_KEY_MISMATCH", "Pack v2 jobAxis must fold scripts into files[] and omit redundant scripts[].");

        string? resolvedRootDirectory = null;
        if (rootValid)
            roots.TryGetRoot(rootAlias, out resolvedRootDirectory);
        if (ContentPackRoles.IsKnown(role))
        {
            ValidateRole(
                role,
                dutyKey,
                variant,
                path,
                sha256,
                fullPath,
                rootValid,
                resolvedRootDirectory,
                verifyFiles,
                files,
                scriptSteps,
                scriptNodes,
                territoryId,
                cfcId,
                encounterId,
                acrId,
                encounterHash,
                scriptKey,
                scriptStep,
                strategyId,
                scriptDirectory,
                dataId,
                overworldCategory,
                maturity,
                tableId,
                mapId,
                Issue);
        }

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
        string role,
        string dutyKey,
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
            // 分支 1：encounterScript / overworldScript 为目录 + 编译组聚合哈希
            case ContentPackRoles.EncounterScript:
            case ContentPackRoles.OverworldScript:
                var isOverworldScript = role == ContentPackRoles.OverworldScript;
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

                var scriptFileSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in files)
                {
                    if (!scriptFileSet.Add(file.Path))
                        issue("FILES_INVALID", $"duplicate file '{file.Path}' in files[].");
                    if (!ContentPackPathPolicy.IsSha256Hex(file.Sha256))
                        issue("HASH_INVALID", $"files[] entry '{file.Path}' has invalid sha256.");
                    if (!file.Path.StartsWith(path + "/", StringComparison.Ordinal))
                        issue("FILES_INVALID", $"files[] entry '{file.Path}' is outside scriptDirectory '{path}'.");
                    if (!file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                        issue("FILES_INVALID", $"encounterScript files[] entry '{file.Path}' must end with '.cs'.");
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

            // 分支 2：jobAxis 为 .job.json 单文件哈希 + 折叠 files[] 逐文件哈希与 scripts[] 闭合校验
            case ContentPackRoles.JobAxis:
                if (string.IsNullOrWhiteSpace(encounterId))
                    issue("ROLE_KEY_MISMATCH", "jobAxis requires encounterId.");
                if (string.IsNullOrWhiteSpace(acrId) || !string.Equals(variant, acrId, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "jobAxis requires acrId == variant.");
                if (!IsFullHash(encounterHash))
                    issue("ROLE_KEY_MISMATCH", "jobAxis requires a 16-hex encounterHash.");
                if (files.Count == 0)
                    issue("FILES_EMPTY", "jobAxis requires non-empty folded files[].");

                var jobDirPrefix = GetParentPrefix(path);
                var jobFileSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in files)
                {
                    if (!jobFileSet.Add(file.Path))
                        issue("FILES_INVALID", $"duplicate file '{file.Path}' in jobAxis files[].");
                    if (!ContentPackPathPolicy.IsSha256Hex(file.Sha256))
                        issue("HASH_INVALID", $"jobAxis files[] entry '{file.Path}' has invalid sha256.");
                    if (!ContentPackPathPolicy.TryValidateRelativePath(file.Path, out var fCode, out var fMsg))
                        issue(fCode, $"jobAxis files[] '{file.Path}': {fMsg}");
                    if (jobDirPrefix.Length > 0 && !file.Path.StartsWith(jobDirPrefix, StringComparison.Ordinal))
                        issue("FILES_INVALID", $"jobAxis files[] entry '{file.Path}' must be inside '{jobDirPrefix}'.");
                    if (!file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                        issue("FILES_INVALID", $"jobAxis files[] entry '{file.Path}' must end with '.cs'.");

                    if (rootValid && rootDirectory is not null && ContentPackPathPolicy.TryValidateRelativePath(file.Path, out _, out _))
                    {
                        var fileOk = verifyFiles
                            ? ContentPackPathPolicy.TryResolveWithinRoot(rootDirectory, file.Path, out var fileFull, out var fileCode, out var fileMessage)
                            : ContentPackPathPolicy.TryResolveWithinRootLexical(rootDirectory, file.Path, out fileFull, out fileCode, out fileMessage);
                        if (!fileOk)
                        {
                            issue(fileCode, $"jobAxis files[] '{file.Path}': {fileMessage}");
                        }
                        else if (verifyFiles)
                        {
                            if (!File.Exists(fileFull))
                                issue("FILE_NOT_FOUND", $"jobAxis script file not found: {file.Path}");
                            else if (ContentPackPathPolicy.IsSha256Hex(file.Sha256)
                                     && !string.Equals(ContentPackPathPolicy.Sha256File(fileFull), file.Sha256, StringComparison.Ordinal))
                                issue("HASH_MISMATCH", $"jobAxis script hash mismatch for '{file.Path}'.");
                        }
                    }
                }

                // .job.json 自身使用单文件 SHA-256（绝不是聚合哈希）
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "job axis");

                if (verifyFiles && rootValid && fullPath is not null && File.Exists(fullPath))
                    ValidateJobAxisJsonScriptsClosure(fullPath, jobDirPrefix, jobFileSet, issue);
                break;

            // 分支 3：其余全部角色为单文件 SHA-256 且不带 files[]
            case ContentPackRoles.EncounterAxis:
                if (files.Count > 0)
                    issue("FILES_INVALID", "encounterAxis must not declare files[].");
                if (string.IsNullOrWhiteSpace(encounterId) || !string.Equals(variant, encounterId, StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", "encounterAxis requires encounterId == variant.");
                if (territoryId is null or 0)
                    issue("ROLE_KEY_MISMATCH", "encounterAxis requires territoryId.");
                if (cfcId is null or 0)
                    issue("ROLE_KEY_MISMATCH", "encounterAxis requires cfcId.");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "encounter axis");
                break;

            case ContentPackRoles.Forecast:
                if (files.Count > 0)
                    issue("FILES_INVALID", "forecast must not declare files[].");
                if (string.IsNullOrWhiteSpace(encounterId) || !string.Equals(variant, encounterId, StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", "forecast requires encounterId == variant.");
                if (!IsFullHash(encounterHash))
                    issue("ROLE_KEY_MISMATCH", "forecast requires a 16-hex encounterHash.");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "forecast");
                break;

            case ContentPackRoles.Flow:
                if (files.Count > 0)
                    issue("FILES_INVALID", "flow must not declare files[].");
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
                if (files.Count > 0)
                    issue("FILES_INVALID", "flowScript must not declare files[].");
                if (string.IsNullOrWhiteSpace(scriptKey) || !string.Equals(variant, scriptKey, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "flowScript requires scriptKey == variant.");
                if (scriptSteps.Count == 0)
                    issue("ROLE_KEY_MISMATCH", "flowScript requires non-empty scriptSteps[].");
                if (scriptSteps.Count > 0 && scriptStep is not null && !string.Equals(scriptStep, scriptSteps[0], StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", "single scriptStep shorthand must equal scriptSteps[0].");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "flow script");
                break;

            case ContentPackRoles.Strategy:
                if (files.Count > 0)
                    issue("FILES_INVALID", "strategy must not declare files[].");
                if (string.IsNullOrWhiteSpace(strategyId) || !string.Equals(variant, strategyId, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "strategy requires strategyId == variant.");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "strategy preset");
                break;

            case ContentPackRoles.Waymark:
                if (files.Count > 0)
                    issue("FILES_INVALID", "waymark must not declare files[].");
                if (string.IsNullOrWhiteSpace(strategyId) || !string.Equals(variant, strategyId, StringComparison.OrdinalIgnoreCase))
                    issue("ROLE_KEY_MISMATCH", "waymark requires strategyId == variant.");
                if (mapId is null)
                    issue("ROLE_KEY_MISMATCH", "waymark requires mapId.");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "waymark preset");
                break;

            case ContentPackRoles.Static:
                if (files.Count > 0)
                    issue("FILES_INVALID", "static must not declare files[].");
                if (!string.Equals(dutyKey, "@global", StringComparison.Ordinal))
                    issue("ROLE_KEY_MISMATCH", "static requires dutyKey '@global'.");
                if (string.IsNullOrWhiteSpace(tableId))
                    issue("ROLE_KEY_MISMATCH", "static requires tableId.");
                ValidateSingleFile(fullPath, sha256, rootValid, verifyFiles, issue, "static table");
                break;
        }
    }

    private static void ValidateJobAxisJsonScriptsClosure(
        string jobJsonFullPath,
        string jobDirPrefix,
        HashSet<string> indexedFilesSet,
        Action<string, string> issue)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jobJsonFullPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                issue("ENTRY_INVALID", "job axis JSON root must be an object.");
                return;
            }

            var declaredScriptsSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (doc.RootElement.TryGetProperty("scripts", out var scriptsEl) && scriptsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in scriptsEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                        continue;
                    var raw = item.GetString()!.Replace('\\', '/').TrimStart('/');
                    var resolved = jobDirPrefix + raw;
                    if (!ContentPackPathPolicy.TryValidateRelativePath(resolved, out var pCode, out var pMsg))
                    {
                        issue(pCode, $"job JSON scripts[] entry '{raw}': {pMsg}");
                        continue;
                    }

                    declaredScriptsSet.Add(resolved);
                }
            }

            foreach (var scriptPath in declaredScriptsSet)
            {
                if (!indexedFilesSet.Contains(scriptPath))
                    issue("CROSS_REFERENCE", $"job JSON scripts[] references '{scriptPath}' which is missing from jobAxis.files[].");
            }

            foreach (var indexedPath in indexedFilesSet)
            {
                if (!declaredScriptsSet.Contains(indexedPath))
                    issue("CROSS_REFERENCE", $"jobAxis.files[] entry '{indexedPath}' is not referenced by job JSON scripts[].");
            }

            var jobDirFull = Path.GetDirectoryName(jobJsonFullPath);
            if (!string.IsNullOrEmpty(jobDirFull) && Directory.Exists(jobDirFull))
            {
                foreach (var csOnDisk in Directory.EnumerateFiles(jobDirFull, "*.cs", SearchOption.TopDirectoryOnly))
                {
                    var diskRel = jobDirPrefix + Path.GetFileName(csOnDisk);
                    if (!indexedFilesSet.Contains(diskRel))
                        issue("CROSS_REFERENCE", $"orphan script file '{diskRel}' exists on disk but is not indexed in jobAxis.files[].");
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            issue("ENTRY_INVALID", $"job axis JSON cannot be read for scripts[] verification: {ex.Message}");
        }
    }

    private static void ValidateJobAxisAgainstEncounter(
        ContentPackEntry jobAxis,
        ContentPackEntry encounterAxis,
        List<ContentPackValidationIssue> issues,
        string? packId,
        string? shardId)
    {
        if (!string.IsNullOrWhiteSpace(jobAxis.EncounterId)
            && !string.IsNullOrWhiteSpace(encounterAxis.EncounterId)
            && !string.Equals(jobAxis.EncounterId, encounterAxis.EncounterId, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new ContentPackValidationIssue(
                "CROSS_REFERENCE",
                $"jobAxis encounterId '{jobAxis.EncounterId}' does not match encounterAxis '{encounterAxis.EncounterId}'.",
                null, jobAxis.DutyKey, jobAxis.Role, jobAxis.Variant, jobAxis.Path, packId, shardId));
        }

        if (encounterAxis.PhaseIds.Count == 0)
            return;

        for (var i = 0; i < jobAxis.Files.Count; i++)
        {
            var phases = jobAxis.Files[i].EffectivePhaseIds;
            for (var p = 0; p < phases.Count; p++)
            {
                if (!encounterAxis.PhaseIds.Contains(phases[p], StringComparer.Ordinal))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"jobAxis file '{jobAxis.Files[i].Path}' declares phase '{phases[p]}' which is not in encounterAxis phaseGraph for encounterId '{encounterAxis.EncounterId}'.",
                        null, jobAxis.DutyKey, jobAxis.Role, jobAxis.Variant, jobAxis.Files[i].Path, packId, shardId));
                }
            }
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

    private static readonly IEqualityComparer<ContentPackEntry> EncounterIdentity =
        EqualityComparer<ContentPackEntry>.Create(
            static (a, b) => ReferenceEquals(a, b) || a is not null && b is not null
                && StringComparer.OrdinalIgnoreCase.Equals(a.SourceId, b.SourceId)
                && StringComparer.OrdinalIgnoreCase.Equals(a.DutyKey, b.DutyKey)
                && StringComparer.OrdinalIgnoreCase.Equals(a.EncounterId ?? a.Variant, b.EncounterId ?? b.Variant),
            static e => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(e.SourceId),
                StringComparer.OrdinalIgnoreCase.GetHashCode(e.DutyKey),
                StringComparer.OrdinalIgnoreCase.GetHashCode(e.EncounterId ?? e.Variant)));

    /// <summary>Use TryGetValue with a forecast to resolve its axis within the same source and duty.</summary>
    public static HashSet<ContentPackEntry> IndexEncounterAxes(IEnumerable<ContentPackEntry> entries) =>
        entries.Where(e => e.Role == ContentPackRoles.EncounterAxis).ToHashSet(EncounterIdentity);

    private static void ValidateForecastAxes(
        List<ContentPackEntry> entries, List<ContentPackValidationIssue> issues, string? packId)
    {
        var axes = IndexEncounterAxes(entries);
        foreach (var forecast in entries)
        {
            if (forecast.Role != ContentPackRoles.Forecast || ContentPackForecastBinding.IsScriptOnly(forecast))
                continue;
            if (!axes.Contains(forecast))
                issues.Add(new ContentPackValidationIssue("CROSS_REFERENCE",
                    $"forecast references encounterId '{forecast.EncounterId}' with no encounterAxis in this duty.",
                    null, forecast.DutyKey, forecast.Role, forecast.Variant, forecast.Path, packId));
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

        // 2) 流程 Script 节点 ↔ flowScript 闭合
        if (checkFlowClosure)
        {
            var flowScriptByKey = new Dictionary<string, ContentPackEntry>(StringComparer.OrdinalIgnoreCase);
            var flowNodesByKey = new Dictionary<string, List<(ContentPackEntry Flow, ContentPackFlowScriptNode Node)>>(StringComparer.OrdinalIgnoreCase);

            foreach (var fs in entries.Where(e => e.Role == ContentPackRoles.FlowScript))
            {
                var key = fs.ScriptKey ?? string.Empty;
                if (!flowScriptByKey.TryAdd(key, fs))
                    issues.Add(new ContentPackValidationIssue("DUPLICATE_KEY", $"duplicate flowScript scriptKey '{key}'.", null, fs.DutyKey, fs.Role, fs.Variant, fs.Path, packId));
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

            foreach (var (key, fs) in flowScriptByKey)
            {
                if (!flowNodesByKey.TryGetValue(key, out var nodes) || nodes.Count == 0)
                {
                    issues.Add(new ContentPackValidationIssue("CROSS_REFERENCE", $"flowScript '{key}' is not referenced by any flow Script node.", null, fs.DutyKey, fs.Role, fs.Variant, fs.Path, packId));
                    continue;
                }

                var stepSet = new HashSet<string>(fs.ScriptSteps, StringComparer.Ordinal);
                var nodeSteps = nodes.Select(n => n.Node.ScriptStep).ToHashSet(StringComparer.Ordinal);
                if (!stepSet.SetEquals(nodeSteps))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"flowScript '{key}' steps [{string.Join(",", fs.ScriptSteps)}] do not match flow Script node steps [{string.Join(",", nodeSteps.OrderBy(s => s, StringComparer.Ordinal))}].",
                        null, fs.DutyKey, fs.Role, fs.Variant, fs.Path, packId));
                }

                foreach (var (flow, node) in nodes)
                {
                    if (!string.Equals(flow.DutyKey, fs.DutyKey, StringComparison.OrdinalIgnoreCase))
                    {
                        issues.Add(new ContentPackValidationIssue(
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
                        issues.Add(new ContentPackValidationIssue(
                            "CROSS_REFERENCE",
                            $"flow step '{node.ScriptStep}' references missing flowScript scriptKey '{key}'.",
                            null, flow.DutyKey, flow.Role, flow.Variant, flow.Path, packId));
                    }
                }
            }
        }

        // 3) 同一 encounterId 的职业轴必须绑定同一 encounterHash；jobAxis 的 encounterId 必须存在副本轴
        var axes = entries.Where(e => e.Role == ContentPackRoles.JobAxis).ToList();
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

        var encounterAxesById = new Dictionary<string, ContentPackEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var encounter in entries.Where(e => e.Role == ContentPackRoles.EncounterAxis && !string.IsNullOrWhiteSpace(e.EncounterId)))
            encounterAxesById[encounter.EncounterId!] = encounter;

        if (encounterAxesById.Count > 0)
        {
            foreach (var axis in axes)
            {
                if (!string.IsNullOrWhiteSpace(axis.EncounterId) && !encounterAxesById.ContainsKey(axis.EncounterId))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"jobAxis references encounterId '{axis.EncounterId}' with no encounterAxis entry.",
                        null, axis.DutyKey, axis.Role, axis.Variant, axis.Path, packId));
                }
            }
        }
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
        ContentPackRoots effectiveRoots,
        IReadOnlyList<ContentPackEntry> entries,
        List<ContentPackValidationIssue> issues,
        string? packId,
        bool isOfficialPack)
    {
        var registryEntries = entries
            .Where(e => e.Role == ContentPackRoles.Static && string.Equals(e.Variant, "overworld/registry", StringComparison.Ordinal))
            .ToList();
        var overworldScripts = entries
            .Where(e => e.Role == ContentPackRoles.OverworldScript)
            .ToList();

        if (registryEntries.Count == 0 && overworldScripts.Count == 0)
            return;

        if (!isOfficialPack)
        {
            if (!issues.Any(i => i.Code == "OVERWORLD_NOT_INDEXABLE"))
            {
                issues.Add(new ContentPackValidationIssue(
                    "OVERWORLD_NOT_INDEXABLE",
                    "static:overworld/registry and overworldScript are only allowed in official '_official' pack.",
                    PackId: packId));
            }
            return;
        }

        if (registryEntries.Count != 1)
        {
            issues.Add(new ContentPackValidationIssue(
                "CROSS_REFERENCE",
                $"official pack with overworldScript requires exactly 1 static:overworld/registry entry, got {registryEntries.Count}.",
                PackId: packId));
            return;
        }

        var registryPath = effectiveRoots.OverworldRegistryPath;
        if (!File.Exists(registryPath))
        {
            issues.Add(new ContentPackValidationIssue(
                "FILE_NOT_FOUND",
                "global/overworld/overworld.json not found for overworld parity check.",
                DutyKey: "@global", Role: ContentPackRoles.Static, Variant: "overworld/registry", Path: "global/overworld/overworld.json", PackId: packId));
            return;
        }

        var scriptByKey = new Dictionary<string, ContentPackEntry>(StringComparer.OrdinalIgnoreCase);
        var seenDataIds = new HashSet<uint>();
        foreach (var ow in overworldScripts)
        {
            scriptByKey[ow.DutyKey] = ow;
            if (ow.DataId is > 0 and var oid && !seenDataIds.Add(oid))
            {
                issues.Add(new ContentPackValidationIssue(
                    "DUPLICATE_KEY",
                    $"duplicate overworldScript dataId {oid}.",
                    DutyKey: ow.DutyKey, Role: ow.Role, Variant: ow.Variant, Path: ow.Path, PackId: packId));
            }
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(registryPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("entries", out var jsonEntries)
                || jsonEntries.ValueKind != JsonValueKind.Array)
            {
                issues.Add(new ContentPackValidationIssue(
                    "CROSS_REFERENCE",
                    "global/overworld/overworld.json must contain an entries[] array.",
                    DutyKey: "@global", Role: ContentPackRoles.Static, Variant: "overworld/registry", Path: "global/overworld/overworld.json", PackId: packId));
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
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"overworld.json entry '{key}' has no matching overworldScript entry in bucket-overworld.",
                        DutyKey: key, Role: ContentPackRoles.OverworldScript, Variant: "main", Path: $"global/overworld/scripts/{key}", PackId: packId));
                    continue;
                }

                if (dataId is > 0 && matched.DataId != dataId)
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"overworldScript '{key}' dataId {matched.DataId?.ToString() ?? "null"} does not match overworld.json dataId {dataId}.",
                        DutyKey: key, Role: matched.Role, Variant: matched.Variant, Path: matched.Path, PackId: packId));
                }

                if (!string.IsNullOrWhiteSpace(maturity) && !string.Equals(matched.Maturity, maturity, StringComparison.Ordinal))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"overworldScript '{key}' maturity '{matched.Maturity ?? "null"}' does not match overworld.json maturity '{maturity}'.",
                        DutyKey: key, Role: matched.Role, Variant: matched.Variant, Path: matched.Path, PackId: packId));
                }
            }

            foreach (var ow in overworldScripts)
            {
                if (!jsonKeys.Contains(ow.DutyKey))
                {
                    issues.Add(new ContentPackValidationIssue(
                        "CROSS_REFERENCE",
                        $"overworldScript '{ow.DutyKey}' is not present in overworld.json.",
                        DutyKey: ow.DutyKey, Role: ow.Role, Variant: ow.Variant, Path: ow.Path, PackId: packId));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            issues.Add(new ContentPackValidationIssue(
                "CROSS_REFERENCE",
                $"cannot read overworld.json for cross-reference check: {ex.Message}",
                DutyKey: "@global", Role: ContentPackRoles.Static, Variant: "overworld/registry", Path: "global/overworld/overworld.json", PackId: packId));
        }
    }

    private static string GetParentPrefix(string relativePath)
    {
        var slash = relativePath.LastIndexOf('/');
        return slash > 0 ? relativePath[..(slash + 1)] : string.Empty;
    }

    private static bool IsOverworldLookupKeyName(string dutyKey) =>
        dutyKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("hunt_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("goldsaucer_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("removed_", StringComparison.OrdinalIgnoreCase)
        || dutyKey.StartsWith("quest_", StringComparison.OrdinalIgnoreCase);

    public static HashSet<string> LoadOverworldKeys(string overworldRegistryPath)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (string.IsNullOrWhiteSpace(overworldRegistryPath) || !File.Exists(overworldRegistryPath))
                return keys;
            using var document = JsonDocument.Parse(File.ReadAllText(overworldRegistryPath));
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

            IReadOnlyList<string>? phaseIds = null;
            if (item.TryGetProperty("phaseIds", out var phasesEl))
            {
                if (phasesEl.ValueKind != JsonValueKind.Array)
                {
                    issues.Add(new ContentPackValidationIssue("FILES_INVALID", "files[] phaseIds must be an array of strings.", index, dutyKey, role, variant, filePath, packId, shardId));
                }
                else
                {
                    var list = new List<string>();
                    foreach (var p in phasesEl.EnumerateArray())
                    {
                        if (p.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.GetString()))
                            list.Add(p.GetString()!);
                        else
                            issues.Add(new ContentPackValidationIssue("FILES_INVALID", "files[] phaseIds must contain non-empty strings only.", index, dutyKey, role, variant, filePath, packId, shardId));
                    }

                    phaseIds = list;
                }
            }

            result.Add(new ContentPackFile(filePath, fileHash, phaseIds));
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
