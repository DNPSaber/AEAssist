using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 不可变快照中已解析且已通过授权/路径/哈希复核的单个内容条目。
/// </summary>
public sealed class ResolvedPackEntry
{
    /// <summary>来源类型（官方/受管/本地稿/临时回放）。</summary>
    public required ContentPackOriginKind OriginKind { get; init; }
    /// <summary>来源标识。</summary>
    public required string SourceId { get; init; }
    /// <summary>所属包 id（临时回放或本地稿可为 replay-override 或 draftId）。</summary>
    public required string PackId { get; init; }
    /// <summary>规范副本键。</summary>
    public required string DutyKey { get; init; }
    /// <summary>角色。</summary>
    public required string Role { get; init; }
    /// <summary>变体。</summary>
    public required string Variant { get; init; }
    /// <summary>根别名（仅 <c>bundle</c>）。</summary>
    public required string RootAlias { get; init; }
    /// <summary>根内相对路径。</summary>
    public required string RelativePath { get; init; }
    /// <summary>已复核的绝对路径（多文件编译组为目录）。</summary>
    public required string AbsolutePath { get; init; }
    /// <summary>文件哈希或编译组聚合哈希。</summary>
    public required string Sha256 { get; init; }
    /// <summary>多文件编译组（如 <c>encounterScript</c> / <c>overworldScript</c>）的已复核绝对文件路径列表。</summary>
    public string[] EntryFiles { get; init; } = [];
    /// <summary>条目声明的文件清单（含 <c>jobAxis.files[]</c> 折叠阶段脚本）。</summary>
    public IReadOnlyList<ContentPackFile> Files { get; init; } = [];
    /// <summary>是否允许编译该条目关联的 <c>jobAxis.files[]</c> 阶段 C# 脚本（官方与回放覆写恒为 true；受管/草稿须显式授权 <see cref="ContentPackAuthorizationScopes.JobAxisScripts"/>）。</summary>
    public bool AllowJobAxisScripts { get; init; }
    /// <summary>所属包目录（用于受控同源关联解析）。</summary>
    public string? PackDirectory { get; init; }
    /// <summary>TerritoryId。</summary>
    public uint? TerritoryId { get; init; }
    /// <summary>ContentFinderConditionId。</summary>
    public uint? CfcId { get; init; }
    /// <summary>副本轴 encounterId。</summary>
    public string? EncounterId { get; init; }
    /// <summary>ACR 包 id。</summary>
    public string? AcrId { get; init; }
    /// <summary>流程脚本键。</summary>
    public string? ScriptKey { get; init; }
    /// <summary>副本轴语义哈希。</summary>
    public string? EncounterHash { get; init; }
    /// <summary>原始条目元数据（仅包条目存在；临时回放可能为 null）。</summary>
    public ContentPackEntry? Entry { get; init; }

    /// <summary>是否为只读官方内容包条目。</summary>
    public bool IsOfficial => OriginKind == ContentPackOriginKind.Official;
}

/// <summary>大小写不敏感的 <c>(dutyKey, role, variant)</c> 零分配索引键。</summary>
public readonly record struct DutyRoleVariantKey(string DutyKey, string Role, string Variant);

/// <summary>大小写不敏感的 <c>(dutyKey, role)</c> 零分配索引键。</summary>
public readonly record struct DutyRoleKey(string DutyKey, string Role);

/// <summary>大小写不敏感的 <c>(encounterId, acrId)</c> 零分配索引键。</summary>
public readonly record struct EncounterAcrKey(string EncounterId, string AcrId);

/// <summary>大小写不敏感的 <c>(dutyKey, role, variant, sourceId)</c> 零分配索引键。</summary>
public readonly record struct DutyRoleVariantSourceKey(string DutyKey, string Role, string Variant, string SourceId);

/// <summary>大小写不敏感的 <c>(dutyKey, role, sourceId)</c> 零分配索引键。</summary>
public readonly record struct DutyRoleSourceKey(string DutyKey, string Role, string SourceId);

/// <summary>
/// 不可变的内容包运行时快照：
/// 受管包/本地稿/临时回放叠加层构建为 <see cref="FrozenDictionary{TKey, TValue}"/>；
/// 官方包 <c>_official</c> 保持 Pack v2 <see cref="ContentPackValidationMode.IndexOnly"/> 惰性解析（启动 0 个 L1/L2 读盘），
/// 按需命中的官方条目缓存于本代快照中以保持稳态热路径零分配 O(1) 查询。
/// </summary>
public sealed class ContentPackRuntimeSnapshot
{
    private static readonly DutyRoleVariantKeyComparer VariantKeyComparer = new();
    private static readonly DutyRoleKeyComparer RoleKeyComparer = new();
    private static readonly EncounterAcrKeyComparer EncAcrKeyComparer = new();
    private static readonly DutyRoleVariantSourceKeyComparer VariantSourceKeyComparer = new();
    private static readonly DutyRoleSourceKeyComparer RoleSourceKeyComparer = new();

    private static readonly ResolvedPackEntry MissingSentinel = new()
    {
        OriginKind = ContentPackOriginKind.Official,
        SourceId = string.Empty,
        PackId = string.Empty,
        DutyKey = string.Empty,
        Role = string.Empty,
        Variant = string.Empty,
        RootAlias = string.Empty,
        RelativePath = string.Empty,
        AbsolutePath = string.Empty,
        Sha256 = string.Empty,
    };

    private readonly FrozenDictionary<DutyRoleVariantKey, ResolvedPackEntry> _byDutyRoleVariant;
    private readonly FrozenDictionary<DutyRoleKey, ResolvedPackEntry> _byDutyRoleUnique;
    private readonly FrozenDictionary<DutyRoleVariantSourceKey, ResolvedPackEntry> _byDutyRoleVariantSource;
    private readonly FrozenDictionary<DutyRoleSourceKey, ResolvedPackEntry> _byDutyRoleSource;
    private readonly FrozenDictionary<string, ResolvedPackEntry> _byEncounterId;
    private readonly FrozenSet<string> _encIdAmbiguous;
    private readonly FrozenDictionary<EncounterAcrKey, ResolvedPackEntry> _byEncounterAcr;
    private readonly FrozenSet<EncounterAcrKey> _encAcrAmbiguous;
    private readonly FrozenDictionary<string, ResolvedPackEntry> _byFlowScriptKey;
    private readonly FrozenSet<string> _flowScriptAmbiguous;
    private readonly FrozenDictionary<string, ResolvedPackEntry> _staticEntries;
    private readonly FrozenDictionary<DutyRoleVariantKey, ContentPackConflict> _conflicts;
    private readonly FrozenSet<string> _overworldKeys;
    private readonly ResolvedPackEntry[] _overlayEntries;
    private readonly OfficialLazyCache _officialCache = new();
    private readonly record struct FlowScriptLookup(string Key, string? Duty, uint Territory);

    /// <summary>按需惰性官方条目缓存（供框架线程与后台预热线程并发只读/幂等填充，保持稳态查询零分配）。</summary>
    [SuppressMessage("AEAssist4", "AEAS0011",
        Justification = "Lock-free concurrent memoization cache for lazy Pack v2 official entries read by framework and background prewarm threads.")]
    private sealed class OfficialLazyCache
    {
        private readonly ConcurrentDictionary<DutyRoleVariantKey, ResolvedPackEntry> _byVariant = new(VariantKeyComparer);
        private readonly ConcurrentDictionary<DutyRoleKey, ResolvedPackEntry> _byRole = new(RoleKeyComparer);
        private readonly ConcurrentDictionary<string, ResolvedPackEntry> _byEncounterId = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<EncounterAcrKey, ResolvedPackEntry> _byEncounterAcr = new(EncAcrKeyComparer);
        private readonly ConcurrentDictionary<FlowScriptLookup, ResolvedPackEntry> _byFlowScript = new(new FlowScriptLookupComparer());
        private readonly ConcurrentDictionary<string, ResolvedPackEntry> _byStatic = new(StringComparer.OrdinalIgnoreCase);

        public bool TryGetVariant(DutyRoleVariantKey key, out ResolvedPackEntry? entry) => _byVariant.TryGetValue(key, out entry);
        public void AddVariant(DutyRoleVariantKey key, ResolvedPackEntry entry) => _byVariant.TryAdd(key, entry);
        public bool TryGetRole(DutyRoleKey key, out ResolvedPackEntry? entry) => _byRole.TryGetValue(key, out entry);
        public void AddRole(DutyRoleKey key, ResolvedPackEntry entry) => _byRole.TryAdd(key, entry);
        public bool TryGetEncounterId(string key, out ResolvedPackEntry? entry) => _byEncounterId.TryGetValue(key, out entry);
        public void AddEncounterId(string key, ResolvedPackEntry entry) => _byEncounterId.TryAdd(key, entry);
        public bool TryGetEncounterAcr(EncounterAcrKey key, out ResolvedPackEntry? entry) => _byEncounterAcr.TryGetValue(key, out entry);
        public void AddEncounterAcr(EncounterAcrKey key, ResolvedPackEntry entry) => _byEncounterAcr.TryAdd(key, entry);
        public bool TryGetFlowScript(FlowScriptLookup key, out ResolvedPackEntry? entry) => _byFlowScript.TryGetValue(key, out entry);
        public void AddFlowScript(FlowScriptLookup key, ResolvedPackEntry entry) => _byFlowScript.TryAdd(key, entry);
        public bool TryGetStatic(string key, out ResolvedPackEntry? entry) => _byStatic.TryGetValue(key, out entry);
        public void AddStatic(string key, ResolvedPackEntry entry) => _byStatic.TryAdd(key, entry);
    }

    /// <summary>空快照单例（无官方包且无受管/草稿/覆写）。</summary>
    public static ContentPackRuntimeSnapshot Empty { get; } = new(
        generation: 0,
        characterContentId: 0UL,
        officialPackDirectory: null,
        officialResolver: null,
        loadIssues: [],
        ambiguousSources: [],
        byDutyRoleVariant: FrozenDictionary<DutyRoleVariantKey, ResolvedPackEntry>.Empty,
        byDutyRoleUnique: FrozenDictionary<DutyRoleKey, ResolvedPackEntry>.Empty,
        byDutyRoleVariantSource: FrozenDictionary<DutyRoleVariantSourceKey, ResolvedPackEntry>.Empty,
        byDutyRoleSource: FrozenDictionary<DutyRoleSourceKey, ResolvedPackEntry>.Empty,
        byEncounterId: FrozenDictionary<string, ResolvedPackEntry>.Empty,
        encIdAmbiguous: FrozenSet<string>.Empty,
        byEncounterAcr: FrozenDictionary<EncounterAcrKey, ResolvedPackEntry>.Empty,
        encAcrAmbiguous: FrozenSet<EncounterAcrKey>.Empty,
        byFlowScriptKey: FrozenDictionary<string, ResolvedPackEntry>.Empty,
        flowScriptAmbiguous: FrozenSet<string>.Empty,
        staticEntries: FrozenDictionary<string, ResolvedPackEntry>.Empty,
        conflicts: FrozenDictionary<DutyRoleVariantKey, ContentPackConflict>.Empty,
        overworldKeys: FrozenSet<string>.Empty,
        overlayEntries: [],
        jobAxisEntries: [],
        encounterAxisEntries: [],
        flowEntries: []);

    internal ContentPackRuntimeSnapshot(
        long generation,
        ulong characterContentId,
        string? officialPackDirectory,
        ContentPackResolver? officialResolver,
        ContentPackValidationIssue[] loadIssues,
        ContentPackConflict[] ambiguousSources,
        FrozenDictionary<DutyRoleVariantKey, ResolvedPackEntry> byDutyRoleVariant,
        FrozenDictionary<DutyRoleKey, ResolvedPackEntry> byDutyRoleUnique,
        FrozenDictionary<DutyRoleVariantSourceKey, ResolvedPackEntry> byDutyRoleVariantSource,
        FrozenDictionary<DutyRoleSourceKey, ResolvedPackEntry> byDutyRoleSource,
        FrozenDictionary<string, ResolvedPackEntry> byEncounterId,
        FrozenSet<string> encIdAmbiguous,
        FrozenDictionary<EncounterAcrKey, ResolvedPackEntry> byEncounterAcr,
        FrozenSet<EncounterAcrKey> encAcrAmbiguous,
        FrozenDictionary<string, ResolvedPackEntry> byFlowScriptKey,
        FrozenSet<string> flowScriptAmbiguous,
        FrozenDictionary<string, ResolvedPackEntry> staticEntries,
        FrozenDictionary<DutyRoleVariantKey, ContentPackConflict> conflicts,
        FrozenSet<string> overworldKeys,
        ResolvedPackEntry[] overlayEntries,
        ResolvedPackEntry[] jobAxisEntries,
        ResolvedPackEntry[] encounterAxisEntries,
        ResolvedPackEntry[] flowEntries)
    {
        Generation = generation;
        CharacterContentId = characterContentId;
        OfficialPackDirectory = officialPackDirectory;
        OfficialResolver = officialResolver;
        LoadIssues = loadIssues;
        AmbiguousSources = ambiguousSources;
        _byDutyRoleVariant = byDutyRoleVariant;
        _byDutyRoleUnique = byDutyRoleUnique;
        _byDutyRoleVariantSource = byDutyRoleVariantSource;
        _byDutyRoleSource = byDutyRoleSource;
        _byEncounterId = byEncounterId;
        _encIdAmbiguous = encIdAmbiguous;
        _byEncounterAcr = byEncounterAcr;
        _encAcrAmbiguous = encAcrAmbiguous;
        _byFlowScriptKey = byFlowScriptKey;
        _flowScriptAmbiguous = flowScriptAmbiguous;
        _staticEntries = staticEntries;
        _conflicts = conflicts;
        _overworldKeys = overworldKeys;
        _overlayEntries = overlayEntries;
        JobAxisEntries = jobAxisEntries;
        EncounterAxisEntries = encounterAxisEntries;
        FlowEntries = flowEntries;
    }

    /// <summary>单调递增的快照代次。</summary>
    public long Generation { get; }

    /// <summary>本快照对应的登录角色 64 位 ContentId（0 表示未登录，仅官方包与临时回放生效）。</summary>
    public ulong CharacterContentId { get; }

    /// <summary>受信任的官方包目录（无受信任官方包时为 null）。</summary>
    public string? OfficialPackDirectory { get; }

    /// <summary>是否存在受信任且通过 L0 校验的官方内容包。</summary>
    public bool HasOfficialPack => OfficialPackDirectory is not null;

    /// <summary>官方包 Pack v2 惰性低层解析器（<see cref="ContentPackValidationMode.IndexOnly"/>；仅按需加载分片）。</summary>
    internal ContentPackResolver? OfficialResolver { get; }

    /// <summary>本代快照加载/校验问题。</summary>
    public IReadOnlyList<ContentPackValidationIssue> LoadIssues { get; }

    /// <summary>本代快照中出现的多源歧义冲突列表。</summary>
    public IReadOnlyList<ContentPackConflict> AmbiguousSources { get; }

    /// <summary>本代快照叠加层（已授权受管包、Active 本地稿、临时回放覆写及 L0 官方静态表）条目集合；不触发官方包 L1/L2 读盘。</summary>
    public IReadOnlyList<ResolvedPackEntry> AllEntries => _overlayEntries;

    /// <summary>本代快照叠加层中预切片的 <c>jobAxis</c> 条目集合（零筛选分配，不触发官方包 L1/L2 读盘）。</summary>
    public IReadOnlyList<ResolvedPackEntry> JobAxisEntries { get; }

    /// <summary>本代快照叠加层中预切片的 <c>encounterAxis</c> 条目集合（零筛选分配，不触发官方包 L1/L2 读盘）。</summary>
    public IReadOnlyList<ResolvedPackEntry> EncounterAxisEntries { get; }

    /// <summary>本代快照叠加层中预切片的 <c>flow</c> 条目集合（零筛选分配，不触发官方包 L1/L2 读盘）。</summary>
    public IReadOnlyList<ResolvedPackEntry> FlowEntries { get; }

    /// <summary>格式化本代加载问题摘要（无问题返回空串）。</summary>
    public string FormatLoadIssuesSummary(int maxIssues = 3)
    {
        if (LoadIssues.Count == 0)
            return string.Empty;

        var take = Math.Clamp(maxIssues, 1, LoadIssues.Count);
        var parts = new string[take];
        for (var i = 0; i < take; i++)
            parts[i] = $"{LoadIssues[i].Code}: {LoadIssues[i].Message}";

        var suffix = LoadIssues.Count > take ? $" (+{LoadIssues.Count - take} more)" : string.Empty;
        return $"{LoadIssues.Count} issue(s): {string.Join(" | ", parts)}{suffix}";
    }

    /// <summary>判断 dutyKey 是否属于野外登记组（仅官方包的 <c>overworldScript</c> 与 <c>static:overworld/registry</c> 可解析；<c>removed_*</c> 恒拒绝）。</summary>
    public bool IsOverworldDutyKey(string? dutyKey)
    {
        if (string.IsNullOrWhiteSpace(dutyKey))
            return false;
        if (_overworldKeys.Contains(dutyKey))
            return true;
        if (OfficialResolver is not null && OfficialResolver.IsOverworldDutyKey(dutyKey))
            return true;
        return dutyKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase)
               || dutyKey.StartsWith("hunt_", StringComparison.OrdinalIgnoreCase)
               || dutyKey.StartsWith("goldsaucer_", StringComparison.OrdinalIgnoreCase)
               || dutyKey.StartsWith("removed_", StringComparison.OrdinalIgnoreCase)
               || dutyKey.StartsWith("quest_", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsAllowedOverworldQuery(string dutyKey, string role, string? variant) =>
        (string.Equals(role, ContentPackRoles.OverworldScript, StringComparison.OrdinalIgnoreCase)
            && !ContentPackResolver.IsRemovedOverworldDutyKey(dutyKey))
        || (string.Equals(dutyKey, "@global", StringComparison.Ordinal)
            && string.Equals(role, ContentPackRoles.Static, StringComparison.OrdinalIgnoreCase)
            && string.Equals(variant, "overworld/registry", StringComparison.OrdinalIgnoreCase));

    /// <summary>零分配按 <c>(dutyKey, role, variant, sourceId?)</c> 解析条目（官方包按需惰性加载并缓存）。</summary>
    public bool TryResolve(
        string dutyKey,
        string role,
        string? variant,
        string? sourceId,
        out ResolvedPackEntry? entry,
        out string? reason)
    {
        entry = null;
        reason = null;

        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role))
        {
            reason = "invalid-key";
            return false;
        }

        if (ContentPackResolver.IsRemovedOverworldDutyKey(dutyKey))
        {
            reason = "overworld-removed";
            return false;
        }

        if (IsOverworldDutyKey(dutyKey) && !IsAllowedOverworldQuery(dutyKey, role, variant))
        {
            reason = "overworld-legacy-only";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(sourceId))
        {
            if (string.Equals(sourceId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
            {
                if (TryResolveOfficial(dutyKey, role, variant, out entry))
                    return true;
                reason = "not-found";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(variant))
            {
                if (_byDutyRoleVariantSource.TryGetValue(new DutyRoleVariantSourceKey(dutyKey, role, variant, sourceId), out entry))
                    return true;
                reason = "not-found";
                return false;
            }

            if (_byDutyRoleSource.TryGetValue(new DutyRoleSourceKey(dutyKey, role, sourceId), out entry))
                return true;
            reason = "not-found";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(variant))
        {
            var vk = new DutyRoleVariantKey(dutyKey, role, variant);
            if (_byDutyRoleVariant.TryGetValue(vk, out entry))
                return true;

            if (_conflicts.ContainsKey(vk))
            {
                if (TryResolveOfficial(dutyKey, role, variant, out entry))
                {
                    reason = "ambiguous-sources-fallback-official";
                    return true;
                }

                reason = "ambiguous-sources";
                return false;
            }

            if (TryResolveOfficial(dutyKey, role, variant, out entry))
                return true;

            reason = "not-found";
            return false;
        }

        if (_byDutyRoleUnique.TryGetValue(new DutyRoleKey(dutyKey, role), out entry))
            return true;

        if (TryResolveOfficial(dutyKey, role, variant: null, out entry))
            return true;

        reason = "not-found";
        return false;
    }

    /// <summary>零分配查询某键是否存在多源歧义冲突。</summary>
    public bool TryGetConflict(string dutyKey, string role, string variant, out ContentPackConflict? conflict)
        => _conflicts.TryGetValue(new DutyRoleVariantKey(dutyKey, role, variant), out conflict);

    /// <summary>零分配按 <c>encounterId</c> 解析副本轴条目（叠加层优先，未命中惰性回退官方包）。</summary>
    public bool TryResolveEncounterAxis(string encounterId, out ResolvedPackEntry? entry)
    {
        entry = null;
        if (string.IsNullOrWhiteSpace(encounterId))
            return false;

        if (_byEncounterId.TryGetValue(encounterId, out entry))
            return true;

        if (OfficialResolver is null)
            return false;

        if (_officialCache.TryGetEncounterId(encounterId, out var cached))
        {
            if (ReferenceEquals(cached, MissingSentinel))
                return false;
            entry = cached;
            return true;
        }

        ResolvedPackEntry? resolved = null;
        if (OfficialResolver.TryResolveEncounterAxis(encounterId, out var res)
            && res.Kind == ContentPackResolutionKind.Pack
            && res.Entry is not null
            && !string.IsNullOrWhiteSpace(res.AbsolutePath))
        {
            resolved = MaterializeOfficialEntry(OfficialResolver, OfficialPackDirectory, res.Entry, res.AbsolutePath);
        }

        _officialCache.AddEncounterId(encounterId, resolved ?? MissingSentinel);
        if (resolved is null)
            return false;

        entry = resolved;
        return true;
    }

    /// <summary>零分配按 <c>(encounterId, acrId)</c> 解析职业轴条目（叠加层优先，未命中惰性回退官方包）。</summary>
    public bool TryResolveJobAxis(string encounterId, string acrId, out ResolvedPackEntry? entry)
    {
        entry = null;
        if (string.IsNullOrWhiteSpace(encounterId) || string.IsNullOrWhiteSpace(acrId))
            return false;

        var key = new EncounterAcrKey(encounterId, acrId);
        if (_byEncounterAcr.TryGetValue(key, out entry))
            return true;

        if (OfficialResolver is null)
            return false;

        if (_officialCache.TryGetEncounterAcr(key, out var cached))
        {
            if (ReferenceEquals(cached, MissingSentinel))
                return false;
            entry = cached;
            return true;
        }

        ResolvedPackEntry? resolved = null;
        if (OfficialResolver.TryResolveJobAxis(encounterId, acrId, out var res)
            && res.Kind == ContentPackResolutionKind.Pack
            && res.Entry is not null
            && !string.IsNullOrWhiteSpace(res.AbsolutePath))
        {
            resolved = MaterializeOfficialEntry(OfficialResolver, OfficialPackDirectory, res.Entry, res.AbsolutePath);
        }

        _officialCache.AddEncounterAcr(key, resolved ?? MissingSentinel);
        if (resolved is null)
            return false;

        entry = resolved;
        return true;
    }

    /// <summary>零分配按 <c>scriptKey</c> 解析流程脚本条目（叠加层优先，未命中惰性回退官方包）。</summary>
    public bool TryResolveFlowScript(string scriptKey, out ResolvedPackEntry? entry)
        => TryResolveFlowScript(scriptKey, dutyKey: null, territoryId: 0u, out entry);

    /// <summary>按 <c>(scriptKey, dutyKey?, territoryId)</c> 解析流程脚本条目（叠加层优先，未命中惰性回退官方包且至多加载 1 个 L1）。</summary>
    public bool TryResolveFlowScript(string scriptKey, string? dutyKey, uint territoryId, out ResolvedPackEntry? entry)
    {
        entry = null;
        if (string.IsNullOrWhiteSpace(scriptKey))
            return false;

        if (_byFlowScriptKey.TryGetValue(scriptKey, out var local)
            && (string.IsNullOrWhiteSpace(dutyKey) || string.Equals(local.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase))
            && (territoryId == 0u || local.TerritoryId is null or 0u || local.TerritoryId == territoryId))
        {
            entry = local;
            return true;
        }

        if (_flowScriptAmbiguous.Contains(scriptKey) && OfficialResolver is null)
            return false;

        if (OfficialResolver is null)
            return false;

        // A miss for one duty must not poison lookups for another.
        var cacheKey = new FlowScriptLookup(scriptKey, dutyKey, territoryId);
        if (_officialCache.TryGetFlowScript(cacheKey, out var cached))
        {
            if (ReferenceEquals(cached, MissingSentinel))
                return false;
            entry = cached;
            return true;
        }

        ResolvedPackEntry? resolved = null;
        if (OfficialResolver.TryResolveFlowScript(scriptKey, dutyKey, territoryId, out var res)
            && res.Kind == ContentPackResolutionKind.Pack
            && res.Entry is not null
            && !string.IsNullOrWhiteSpace(res.AbsolutePath))
        {
            resolved = MaterializeOfficialEntry(OfficialResolver, OfficialPackDirectory, res.Entry, res.AbsolutePath);
        }

        _officialCache.AddFlowScript(cacheKey, resolved ?? MissingSentinel);
        if (resolved is null)
            return false;

        entry = resolved;
        return true;
    }

    /// <summary>零分配按静态表变体名解析 <c>static</c> 条目（叠加层优先，未命中惰性回退官方包 L0）。</summary>
    public bool TryResolveStatic(string variant, out ResolvedPackEntry? entry)
    {
        entry = null;
        if (string.IsNullOrWhiteSpace(variant))
            return false;

        if (_staticEntries.TryGetValue(variant, out entry))
            return true;

        if (OfficialResolver is null)
            return false;

        if (_officialCache.TryGetStatic(variant, out var cached))
        {
            if (ReferenceEquals(cached, MissingSentinel))
                return false;
            entry = cached;
            return true;
        }

        ResolvedPackEntry? resolved = null;
        if (OfficialResolver.TryResolve("@global", ContentPackRoles.Static, variant, OfficialPackTrustAnchor.OfficialPackId, out var res)
            && res.Kind == ContentPackResolutionKind.Pack
            && res.Entry is not null
            && !string.IsNullOrWhiteSpace(res.AbsolutePath))
        {
            resolved = MaterializeOfficialEntry(OfficialResolver, OfficialPackDirectory, res.Entry, res.AbsolutePath);
        }

        _officialCache.AddStatic(variant, resolved ?? MissingSentinel);
        if (resolved is null)
            return false;

        entry = resolved;
        return true;
    }

    /// <summary>按 <c>encounterId</c> 判断叠加层中是否存在多源歧义。</summary>
    internal bool IsEncounterIdAmbiguous(string encounterId) => _encIdAmbiguous.Contains(encounterId);

    /// <summary>按 <c>(encounterId, acrId)</c> 判断叠加层中是否存在多源歧义。</summary>
    internal bool IsEncounterAcrAmbiguous(string encounterId, string acrId) => _encAcrAmbiguous.Contains(new EncounterAcrKey(encounterId, acrId));

    private bool TryResolveOfficial(string dutyKey, string role, string? variant, out ResolvedPackEntry? entry)
    {
        entry = null;
        if (OfficialResolver is null)
            return false;

        if (!string.IsNullOrWhiteSpace(variant))
        {
            var vk = new DutyRoleVariantKey(dutyKey, role, variant);
            if (_officialCache.TryGetVariant(vk, out var cached))
            {
                if (ReferenceEquals(cached, MissingSentinel))
                    return false;
                entry = cached;
                return true;
            }

            ResolvedPackEntry? resolved = null;
            if (OfficialResolver.TryResolve(dutyKey, role, variant, OfficialPackTrustAnchor.OfficialPackId, out var res)
                && res.Kind == ContentPackResolutionKind.Pack
                && res.Entry is not null
                && !string.IsNullOrWhiteSpace(res.AbsolutePath))
            {
                resolved = MaterializeOfficialEntry(OfficialResolver, OfficialPackDirectory, res.Entry, res.AbsolutePath);
            }

            _officialCache.AddVariant(vk, resolved ?? MissingSentinel);
            if (resolved is null)
                return false;

            entry = resolved;
            return true;
        }

        var rk = new DutyRoleKey(dutyKey, role);
        if (_officialCache.TryGetRole(rk, out var cachedRole))
        {
            if (ReferenceEquals(cachedRole, MissingSentinel))
                return false;
            entry = cachedRole;
            return true;
        }

        ResolvedPackEntry? resolvedRole = null;
        if (OfficialResolver.TryResolve(dutyKey, role, variant: null, OfficialPackTrustAnchor.OfficialPackId, out var roleRes)
            && roleRes.Kind == ContentPackResolutionKind.Pack
            && roleRes.Entry is not null
            && !string.IsNullOrWhiteSpace(roleRes.AbsolutePath))
        {
            resolvedRole = MaterializeOfficialEntry(OfficialResolver, OfficialPackDirectory, roleRes.Entry, roleRes.AbsolutePath);
        }

        _officialCache.AddRole(rk, resolvedRole ?? MissingSentinel);
        if (resolvedRole is null)
            return false;

        entry = resolvedRole;
        return true;
    }

    private static ResolvedPackEntry? MaterializeOfficialEntry(
        ContentPackResolver resolver,
        string? officialDir,
        ContentPackEntry entry,
        string absolutePath)
    {
        string[] entryFiles = [];
        if (entry.Role is ContentPackRoles.EncounterScript or ContentPackRoles.OverworldScript)
        {
            if (!resolver.TryResolveEntryFiles(entry, out var files))
                return null;
            entryFiles = files.ToArray();
        }

        return new ResolvedPackEntry
        {
            OriginKind = ContentPackOriginKind.Official,
            SourceId = entry.SourceId,
            PackId = entry.PackId,
            DutyKey = entry.DutyKey,
            Role = entry.Role,
            Variant = entry.Variant,
            RootAlias = entry.RootAlias,
            RelativePath = entry.Path,
            AbsolutePath = absolutePath,
            Sha256 = entry.Sha256,
            EntryFiles = entryFiles,
            Files = entry.Files,
            AllowJobAxisScripts = true,
            PackDirectory = officialDir,
            TerritoryId = entry.TerritoryId,
            CfcId = entry.CfcId,
            EncounterId = entry.EncounterId,
            AcrId = entry.AcrId,
            ScriptKey = entry.ScriptKey,
            EncounterHash = entry.EncounterHash,
            Entry = entry,
        };
    }

    internal static IEqualityComparer<DutyRoleVariantKey> DutyRoleVariantComparer => VariantKeyComparer;
    internal static IEqualityComparer<DutyRoleKey> DutyRoleComparer => RoleKeyComparer;
    internal static IEqualityComparer<EncounterAcrKey> EncounterAcrComparer => EncAcrKeyComparer;
    internal static IEqualityComparer<DutyRoleVariantSourceKey> DutyRoleVariantSourceComparer => VariantSourceKeyComparer;
    internal static IEqualityComparer<DutyRoleSourceKey> DutyRoleSourceComparer => RoleSourceKeyComparer;

    private sealed class FlowScriptLookupComparer : IEqualityComparer<FlowScriptLookup>
    {
        public bool Equals(FlowScriptLookup x, FlowScriptLookup y)
            => x.Territory == y.Territory
               && StringComparer.OrdinalIgnoreCase.Equals(x.Key, y.Key)
               && StringComparer.OrdinalIgnoreCase.Equals(x.Duty, y.Duty);

        public int GetHashCode(FlowScriptLookup obj)
            => HashCode.Combine(obj.Territory, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Key),
                obj.Duty is null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Duty));
    }

    private sealed class DutyRoleVariantKeyComparer : IEqualityComparer<DutyRoleVariantKey>
    {
        public bool Equals(DutyRoleVariantKey x, DutyRoleVariantKey y)
            => StringComparer.OrdinalIgnoreCase.Equals(x.DutyKey, y.DutyKey)
               && StringComparer.OrdinalIgnoreCase.Equals(x.Role, y.Role)
               && StringComparer.OrdinalIgnoreCase.Equals(x.Variant, y.Variant);

        public int GetHashCode(DutyRoleVariantKey obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.DutyKey),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Role),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Variant));
    }

    private sealed class DutyRoleKeyComparer : IEqualityComparer<DutyRoleKey>
    {
        public bool Equals(DutyRoleKey x, DutyRoleKey y)
            => StringComparer.OrdinalIgnoreCase.Equals(x.DutyKey, y.DutyKey)
               && StringComparer.OrdinalIgnoreCase.Equals(x.Role, y.Role);

        public int GetHashCode(DutyRoleKey obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.DutyKey),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Role));
    }

    private sealed class EncounterAcrKeyComparer : IEqualityComparer<EncounterAcrKey>
    {
        public bool Equals(EncounterAcrKey x, EncounterAcrKey y)
            => StringComparer.OrdinalIgnoreCase.Equals(x.EncounterId, y.EncounterId)
               && StringComparer.OrdinalIgnoreCase.Equals(x.AcrId, y.AcrId);

        public int GetHashCode(EncounterAcrKey obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.EncounterId),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.AcrId));
    }

    private sealed class DutyRoleVariantSourceKeyComparer : IEqualityComparer<DutyRoleVariantSourceKey>
    {
        public bool Equals(DutyRoleVariantSourceKey x, DutyRoleVariantSourceKey y)
            => StringComparer.OrdinalIgnoreCase.Equals(x.DutyKey, y.DutyKey)
               && StringComparer.OrdinalIgnoreCase.Equals(x.Role, y.Role)
               && StringComparer.OrdinalIgnoreCase.Equals(x.Variant, y.Variant)
               && StringComparer.OrdinalIgnoreCase.Equals(x.SourceId, y.SourceId);

        public int GetHashCode(DutyRoleVariantSourceKey obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.DutyKey),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Role),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Variant),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.SourceId));
    }

    private sealed class DutyRoleSourceKeyComparer : IEqualityComparer<DutyRoleSourceKey>
    {
        public bool Equals(DutyRoleSourceKey x, DutyRoleSourceKey y)
            => StringComparer.OrdinalIgnoreCase.Equals(x.DutyKey, y.DutyKey)
               && StringComparer.OrdinalIgnoreCase.Equals(x.Role, y.Role)
               && StringComparer.OrdinalIgnoreCase.Equals(x.SourceId, y.SourceId);

        public int GetHashCode(DutyRoleSourceKey obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.DutyKey),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Role),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.SourceId));
    }
}
