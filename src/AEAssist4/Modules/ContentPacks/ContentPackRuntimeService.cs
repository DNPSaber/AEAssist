using AEAssist4.Framework.Diagnostics;
using System.Collections.Frozen;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包运行时统一服务：
/// 严格懒加载构建不可变 <see cref="ContentPackRuntimeSnapshot"/>（启动期零读盘、零线程、不执行旧目录清理）；
/// 官方包 <c>_official</c> 以 Pack v2 <see cref="ContentPackValidationMode.IndexOnly"/> 惰性解析（快照构建 0 个 L1/L2 读盘）；
/// 仅对已授权受管包、Active 已授权本地稿与临时回放覆写构建不可变叠加层；
/// 按 <c>replay-override &gt; active authorized draft &gt; authorized managed pack (explicit sourceId / 歧义回退 _official) &gt; _official</c>
/// 裁决，并在角色/包/授权/草稿/覆写变更时原子替换快照并通知消费者排空卸载旧 ALC。
/// </summary>
[Service]
public sealed class ContentPackRuntimeService : IContentPackRuntime, IDisposable
{
    private const string SourceSelectionsFileName = "source-selections.json";
    private const int SourceSelectionsSchemaVersion = 1;

    private readonly RuntimePathLayout? _pathLayout;
    private readonly ICharacterIdentityProvider? _characterIdentity;
    private readonly FrameworkDispatcher? _dispatcher;
    private readonly bool _ownsLifecycle;
    private readonly Dictionary<DutyRoleVariantKey, string> _selectedSources = new(ContentPackRuntimeSnapshot.DutyRoleVariantComparer);

    private ContentPackLifecycleService? _lifecycle;
    private ContentPackRuntimeSnapshot? _snapshot;
    private long _generation;
    private bool _sourceSelectionsLoaded;
    private bool _sourceSelectionsCorrupt;
    private string? _lastCorruptSelectionsPathBackedUp;
    private bool _disposed;

    /// <summary>DI 构造函数（严格惰性：不触发任何磁盘 IO 或后台线程）。</summary>
    [ActivatorUtilitiesConstructor]
    public ContentPackRuntimeService(
        RuntimePathLayout pathLayout,
        ICharacterIdentityProvider? characterIdentity = null,
        FrameworkDispatcher? dispatcher = null)
    {
        _pathLayout = pathLayout ?? throw new ArgumentNullException(nameof(pathLayout));
        _characterIdentity = characterIdentity;
        _dispatcher = dispatcher;
        _ownsLifecycle = true;
    }

    /// <summary>显式生命周期构造函数（供离线工具与测试注入独立目录/身份/调度器）。</summary>
    public ContentPackRuntimeService(
        ContentPackLifecycleService lifecycle,
        ICharacterIdentityProvider? characterIdentity = null,
        FrameworkDispatcher? dispatcher = null)
    {
        _lifecycle = lifecycle ?? throw new ArgumentNullException(nameof(lifecycle));
        _characterIdentity = characterIdentity;
        _dispatcher = dispatcher;
        _ownsLifecycle = false;
    }

    /// <inheritdoc />
    public bool IsInitialized => Volatile.Read(ref _snapshot) is not null;

    /// <inheritdoc />
    public ContentPackLifecycleService Lifecycle => EnsureLifecycle();

    /// <inheritdoc />
    public ContentPackRuntimeSnapshot Current
    {
        get
        {
            var current = Volatile.Read(ref _snapshot);
            if (current is not null)
                return current;

            return EnsureInitialized();
        }
    }

    /// <inheritdoc />
    public event Action<ContentPackRuntimeSnapshot, ContentPackChangeReason>? SnapshotChanged;

    /// <inheritdoc />
    public bool TryResolve(
        string dutyKey,
        string role,
        string? variant,
        string? sourceId,
        out ResolvedPackEntry? entry,
        out string? reason)
        => Current.TryResolve(dutyKey, role, variant, sourceId, out entry, out reason);

    /// <inheritdoc />
    public bool TryResolveEncounterAxis(string encounterId, out ResolvedPackEntry? entry)
        => Current.TryResolveEncounterAxis(encounterId, out entry);

    /// <inheritdoc />
    public bool TryResolveJobAxis(string encounterId, string acrId, out ResolvedPackEntry? entry)
        => Current.TryResolveJobAxis(encounterId, acrId, out entry);

    /// <inheritdoc />
    public bool TryResolveFlowScript(string scriptKey, out ResolvedPackEntry? entry)
        => Current.TryResolveFlowScript(scriptKey, out entry);

    /// <inheritdoc />
    public bool TryResolveStatic(string variant, out ResolvedPackEntry? entry)
        => Current.TryResolveStatic(variant, out entry);

    /// <inheritdoc />
    public void SelectSource(string dutyKey, string role, string variant, string? sourceId)
    {
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role) || string.IsNullOrWhiteSpace(variant))
            return;

        var lifecycle = EnsureLifecycle();
        EnsureSourceSelectionsLoaded(lifecycle);

        var key = new DutyRoleVariantKey(dutyKey, role, variant);
        if (string.IsNullOrWhiteSpace(sourceId))
            _selectedSources.Remove(key);
        else
            _selectedSources[key] = sourceId.Trim();

        SaveSourceSelections(lifecycle);

        if (IsInitialized)
            Refresh(ContentPackChangeReason.ManualRefresh);
    }

    /// <summary>读取指定 <c>(dutyKey, role, variant)</c> 的显式首选来源（未显式选择返回 null）。</summary>
    internal string? GetSelectedSource(string dutyKey, string role, string variant)
    {
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role) || string.IsNullOrWhiteSpace(variant))
            return null;

        return _selectedSources.TryGetValue(new DutyRoleVariantKey(dutyKey, role, variant), out var sourceId)
            ? sourceId
            : null;
    }

    /// <inheritdoc />
    public ContentPackRuntimeSnapshot Refresh(ContentPackChangeReason reason = ContentPackChangeReason.ManualRefresh)
    {
        if (_disposed)
            return Volatile.Read(ref _snapshot) ?? ContentPackRuntimeSnapshot.Empty;

        var lifecycle = EnsureLifecycle();
        EnsureSourceSelectionsLoaded(lifecycle);
        EnsureSubscriptions(lifecycle);
        var next = BuildSnapshot(lifecycle, _characterIdentity?.CurrentContentId ?? 0UL);
        Volatile.Write(ref _snapshot, next);
        NotifySnapshotChanged(next, reason);
        return next;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_characterIdentity is not null)
            _characterIdentity.CharacterChanged -= OnCharacterChanged;

        if (_lifecycle is not null)
        {
            _lifecycle.StateChanged -= OnLifecycleStateChanged;
            if (_ownsLifecycle)
                _lifecycle.Dispose();
        }
    }

    private ContentPackLifecycleService EnsureLifecycle()
    {
        if (_lifecycle is not null)
        {
            if (_ownsLifecycle && _lifecycle.TrustedOfficialPackDirectory is null && _pathLayout is not null)
            {
                var newlyTrusted = OfficialPackTrustAnchor.ResolveTrustedOfficialPackDirectory(_pathLayout);
                if (newlyTrusted is not null)
                {
                    var allowDev = string.IsNullOrWhiteSpace(_pathLayout.BundledOfficialPackDirectory);
                    _lifecycle.StateChanged -= OnLifecycleStateChanged;
                    _lifecycle.Dispose();
                    _lifecycle = new ContentPackLifecycleService(
                        _pathLayout.PacksDirectory,
                        newlyTrusted,
                        allowDevLayoutOfficialInsidePacksRoot: allowDev);
                    _lifecycle.StateChanged += OnLifecycleStateChanged;
                }
            }
            return _lifecycle;
        }

        var trustedOfficial = OfficialPackTrustAnchor.ResolveTrustedOfficialPackDirectory(_pathLayout);
        var allowDevInsidePacks = _pathLayout is not null
            && string.IsNullOrWhiteSpace(_pathLayout.BundledOfficialPackDirectory)
            && trustedOfficial is not null;

        _lifecycle = new ContentPackLifecycleService(
            _pathLayout!.PacksDirectory,
            trustedOfficial,
            allowDevLayoutOfficialInsidePacksRoot: allowDevInsidePacks);
        return _lifecycle;
    }

    private void EnsureSubscriptions(ContentPackLifecycleService lifecycle)
    {
        if (_characterIdentity is not null)
        {
            _characterIdentity.CharacterChanged -= OnCharacterChanged;
            _characterIdentity.CharacterChanged += OnCharacterChanged;
        }

        lifecycle.StateChanged -= OnLifecycleStateChanged;
        lifecycle.StateChanged += OnLifecycleStateChanged;
    }

    private ContentPackRuntimeSnapshot EnsureInitialized()
    {
        var lifecycle = EnsureLifecycle();
        EnsureSourceSelectionsLoaded(lifecycle);
        EnsureSubscriptions(lifecycle);

        var initial = BuildSnapshot(lifecycle, _characterIdentity?.CurrentContentId ?? 0UL);
        var winner = Interlocked.CompareExchange(ref _snapshot, initial, null);
        if (winner is not null)
            return winner;

        return initial;
    }

    private void OnCharacterChanged(ulong oldContentId, ulong newContentId)
    {
        if (_disposed || oldContentId == newContentId)
            return;

        Refresh(ContentPackChangeReason.CharacterChanged);
    }

    private void OnLifecycleStateChanged(ContentPackChangeReason reason)
    {
        if (_disposed)
            return;

        // 后台安装/更新线程调用 Lifecycle.InstallPack 时，将快照重建与事件派发统一切回框架线程。
        if (_dispatcher is { } dispatcher && !dispatcher.IsFrameworkThread)
        {
            dispatcher.Post(() =>
            {
                if (!_disposed)
                    Refresh(reason);
            });
            return;
        }

        Refresh(reason);
    }

    private void EnsureSourceSelectionsLoaded(ContentPackLifecycleService lifecycle)
    {
        if (_sourceSelectionsLoaded)
            return;

        _sourceSelectionsLoaded = true;
        var file = Path.Combine(lifecycle.PacksRoot, SourceSelectionsFileName);
        if (!File.Exists(file))
            return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                BackupCorruptSourceSelectionsFile(file);
                _sourceSelectionsCorrupt = true;
                return;
            }

            var schemaVersion = root.TryGetProperty("schemaVersion", out var sv)
                && sv.ValueKind == JsonValueKind.Number
                && sv.TryGetInt32(out var parsedSv)
                ? parsedSv
                : 0;
            if (schemaVersion != SourceSelectionsSchemaVersion
                || !root.TryGetProperty("selections", out var selectionsEl)
                || selectionsEl.ValueKind != JsonValueKind.Array)
            {
                BackupCorruptSourceSelectionsFile(file);
                _sourceSelectionsCorrupt = true;
                return;
            }

            foreach (var item in selectionsEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;
                var dutyKey = item.TryGetProperty("dutyKey", out var dk) && dk.ValueKind == JsonValueKind.String ? dk.GetString() : null;
                var role = item.TryGetProperty("role", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
                var variant = item.TryGetProperty("variant", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                var sourceId = item.TryGetProperty("sourceId", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
                if (string.IsNullOrWhiteSpace(dutyKey)
                    || string.IsNullOrWhiteSpace(role)
                    || string.IsNullOrWhiteSpace(variant)
                    || string.IsNullOrWhiteSpace(sourceId))
                {
                    continue;
                }

                _selectedSources[new DutyRoleVariantKey(dutyKey, role, variant)] = sourceId.Trim();
            }
        }
        catch (JsonException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            BackupCorruptSourceSelectionsFile(file);
            _sourceSelectionsCorrupt = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
            _sourceSelectionsCorrupt = true;
        }
    }

    private void SaveSourceSelections(ContentPackLifecycleService lifecycle)
    {
        if (_sourceSelectionsCorrupt)
            return;

        var file = Path.Combine(lifecycle.PacksRoot, SourceSelectionsFileName);
        var array = new JsonArray(_selectedSources
            .OrderBy(kv => kv.Key.DutyKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(kv => kv.Key.Role, StringComparer.Ordinal)
            .ThenBy(kv => kv.Key.Variant, StringComparer.OrdinalIgnoreCase)
            .Select(kv => (JsonNode)new JsonObject
            {
                ["dutyKey"] = kv.Key.DutyKey,
                ["role"] = kv.Key.Role,
                ["variant"] = kv.Key.Variant,
                ["sourceId"] = kv.Value,
            }).ToArray());

        var json = new JsonObject
        {
            ["schemaVersion"] = SourceSelectionsSchemaVersion,
            ["selections"] = array,
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";

        var full = Path.GetFullPath(file);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir ?? ".", $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, full, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private void BackupCorruptSourceSelectionsFile(string file)
    {
        if (string.Equals(_lastCorruptSelectionsPathBackedUp, file, StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            var backup = $"{file}.corrupt-{Guid.NewGuid():N}.bak";
            File.Copy(file, backup, overwrite: false);
            _lastCorruptSelectionsPathBackedUp = file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
        }
    }

    private void NotifySnapshotChanged(ContentPackRuntimeSnapshot snapshot, ContentPackChangeReason reason)
    {
        var handlers = SnapshotChanged;
        if (handlers is null)
            return;

        if (_dispatcher is { } dispatcher && !dispatcher.IsFrameworkThread)
        {
            dispatcher.Post(() =>
            {
                if (!_disposed)
                    handlers.Invoke(snapshot, reason);
            });
            return;
        }

        handlers.Invoke(snapshot, reason);
    }

    private ContentPackRuntimeSnapshot BuildSnapshot(ContentPackLifecycleService lifecycle, ulong characterContentId)
    {
        var generation = Interlocked.Increment(ref _generation);
        var loadIssues = new List<ContentPackValidationIssue>();
        var overworldKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. 受信任官方包（_official）：严格保持 Pack v2 IndexOnly 惰性加载（0 个 L1/L2 读盘）。
        var officialDir = lifecycle.TrustedOfficialPackDirectory;
        ContentPackResolver? officialResolver = null;
        if (officialDir is not null)
        {
            officialResolver = ContentPackResolver.Load(
                [new ContentPackSource(officialDir, OfficialPackTrustAnchor.OfficialPackId)],
                ContentPackValidationMode.IndexOnly);
            if (officialResolver.LoadIssues.Count > 0)
                loadIssues.AddRange(officialResolver.LoadIssues);

            var officialRoots = new ContentPackRoots(officialDir);
            foreach (var key in ContentPackValidator.LoadOverworldKeys(officialRoots.OverworldRegistryPath))
                overworldKeys.Add(key);
        }

        // 叠加层数据结构（仅受管包、本地稿与临时回放；官方条目通过 OfficialResolver 按需惰性解析）。
        var byVariantSource = new Dictionary<DutyRoleVariantSourceKey, ResolvedPackEntry>(ContentPackRuntimeSnapshot.DutyRoleVariantSourceComparer);
        var byRoleSource = new Dictionary<DutyRoleSourceKey, ResolvedPackEntry>(ContentPackRuntimeSnapshot.DutyRoleSourceComparer);

        // 2. 当前角色已授权的第三方受管包
        var managedCandidates = new Dictionary<DutyRoleVariantKey, List<ResolvedPackEntry>>(ContentPackRuntimeSnapshot.DutyRoleVariantComparer);
        if (characterContentId != 0UL)
        {
            var auths = lifecycle.GetAuthorizationsForCharacter(characterContentId);
            foreach (var packId in lifecycle.ListInstalledPacks())
            {
                if (!auths.TryGetValue(packId, out var auth) || auth.Roles.Count == 0)
                    continue;

                var packDir = lifecycle.ManagedPackDirectory(packId);
                var validation = ContentPackValidator.Validate(packDir, new ContentPackRoots(packDir));
                if (!validation.IsValid)
                {
                    loadIssues.AddRange(validation.Issues);
                    continue;
                }

                if (OfficialPackTrustAnchor.ClaimsOfficialIdentity(validation.PackId, validation.Origin))
                    continue;

                var version = validation.Version ?? string.Empty;
                var packHash = ContentPackPathPolicy.Sha256File(Path.Combine(packDir, "pack.json"));
                if (!string.Equals(auth.Version, version, StringComparison.Ordinal)
                    || !string.Equals(auth.ContentHash, packHash, StringComparison.Ordinal))
                {
                    continue;
                }

                var authRoles = new HashSet<string>(auth.Roles, StringComparer.Ordinal);
                var allowJobAxisScripts = authRoles.Contains(ContentPackAuthorizationScopes.JobAxisScripts);
                foreach (var entry in validation.Entries)
                {
                    // 安全门禁：non-official 包绝不允许提供 overworldScript。
                    if (string.Equals(entry.Role, ContentPackRoles.OverworldScript, StringComparison.OrdinalIgnoreCase))
                        continue;

                    // 严格按角色授权：未获授权的角色既不编译也不进入快照。
                    if (!authRoles.Contains(entry.Role))
                        continue;

                    var materialized = TryMaterializeManagedEntry(packDir, entry, ContentPackOriginKind.Managed, allowJobAxisScripts);
                    if (materialized is null)
                        continue;

                    var vk = new DutyRoleVariantKey(materialized.DutyKey, materialized.Role, materialized.Variant);
                    if (!managedCandidates.TryGetValue(vk, out var list))
                    {
                        list = [];
                        managedCandidates[vk] = list;
                    }

                    list.Add(materialized);
                    byVariantSource[new DutyRoleVariantSourceKey(materialized.DutyKey, materialized.Role, materialized.Variant, materialized.SourceId)] = materialized;
                    byRoleSource[new DutyRoleSourceKey(materialized.DutyKey, materialized.Role, materialized.SourceId)] = materialized;
                }
            }
        }

        // 3. 合成受管叠加层，并处理显式 sourceId 与多源歧义（绝不按字母序暗中接管！）
        var effectiveByVariant = new Dictionary<DutyRoleVariantKey, ResolvedPackEntry>(ContentPackRuntimeSnapshot.DutyRoleVariantComparer);
        var conflicts = new Dictionary<DutyRoleVariantKey, ContentPackConflict>(ContentPackRuntimeSnapshot.DutyRoleVariantComparer);

        foreach (var pair in managedCandidates)
        {
            var vk = pair.Key;
            var candidates = pair.Value;
            if (_selectedSources.TryGetValue(vk, out var explicitSourceId))
            {
                if (string.Equals(explicitSourceId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
                {
                    // 显式选择 _official：叠加层留空，查询时直走 OfficialResolver（若不存在则返回 not-found）。
                    continue;
                }

                var explicitMatch = candidates.FirstOrDefault(c =>
                    string.Equals(c.SourceId, explicitSourceId, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(c.PackId, explicitSourceId, StringComparison.OrdinalIgnoreCase));
                if (explicitMatch is not null)
                {
                    effectiveByVariant[vk] = explicitMatch;
                    continue;
                }
            }

            if (candidates.Count == 1)
            {
                effectiveByVariant[vk] = candidates[0];
            }
            else if (candidates.Count > 1)
            {
                var sourceIds = candidates
                    .Select(c => c.SourceId)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                var hasOfficialFallback = officialResolver is not null
                    && officialResolver.TryResolve(vk.DutyKey, vk.Role, vk.Variant, OfficialPackTrustAnchor.OfficialPackId, out var offRes)
                    && offRes.Kind == ContentPackResolutionKind.Pack;
                conflicts[vk] = new ContentPackConflict(
                    vk.DutyKey,
                    vk.Role,
                    vk.Variant,
                    sourceIds,
                    hasOfficialFallback ? "ambiguous-sources-fallback-official" : "ambiguous-sources");
                // 叠加层不收录歧义项：快照 TryResolve 将按 _conflicts 惰性回退 _official 或返回 ambiguous-sources。
            }
        }

        // 4. 当前角色已授权且 Active 的本地草稿（覆盖对应基包条目）
        if (characterContentId != 0UL)
        {
            var auths = lifecycle.GetAuthorizationsForCharacter(characterContentId);
            foreach (var draftState in lifecycle.ListDraftStates())
            {
                if (draftState.Status != ContentPackDraftStatus.Active)
                    continue;
                if (!auths.TryGetValue(draftState.DraftId, out var draftAuth) || draftAuth.Roles.Count == 0)
                    continue;

                var draftHash = lifecycle.ComputeDraftContentHash(draftState.DraftId);
                if (draftHash is null || !string.Equals(draftAuth.ContentHash, draftHash, StringComparison.Ordinal))
                    continue;

                var draftAuthRoles = new HashSet<string>(draftAuth.Roles, StringComparer.Ordinal);
                var allowDraftJobAxisScripts = draftAuthRoles.Contains(ContentPackAuthorizationScopes.JobAxisScripts);
                var baseCandidates = CollectDraftBaseEntries(draftState, effectiveByVariant, officialDir, officialResolver);

                foreach (var draftFile in draftState.Files)
                {
                    foreach (var matchingBase in baseCandidates)
                    {
                        if (string.Equals(matchingBase.Role, ContentPackRoles.OverworldScript, StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (!draftAuthRoles.Contains(matchingBase.Role))
                            continue;
                        if (!string.Equals(draftFile.Root, matchingBase.RootAlias, StringComparison.Ordinal)
                            || !string.Equals(draftFile.Path, matchingBase.RelativePath, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        if (!lifecycle.TryResolveDraftFile(
                                draftState.DraftId,
                                matchingBase.Role,
                                draftFile.Root,
                                draftFile.Path,
                                characterContentId,
                                out var fullPath,
                                out _)
                            || string.IsNullOrWhiteSpace(fullPath))
                        {
                            continue;
                        }

                        var vk = new DutyRoleVariantKey(matchingBase.DutyKey, matchingBase.Role, matchingBase.Variant);
                        var draftEntry = new ResolvedPackEntry
                        {
                            OriginKind = ContentPackOriginKind.Draft,
                            SourceId = draftState.DraftId,
                            PackId = draftState.DraftId,
                            DutyKey = matchingBase.DutyKey,
                            Role = matchingBase.Role,
                            Variant = matchingBase.Variant,
                            RootAlias = draftFile.Root,
                            RelativePath = draftFile.Path,
                            AbsolutePath = fullPath,
                            Sha256 = draftFile.Sha256,
                            Files = matchingBase.Files,
                            AllowJobAxisScripts = allowDraftJobAxisScripts,
                            PackDirectory = Path.Combine(lifecycle.LocalDraftsRoot, draftState.DraftId, "files"),
                            TerritoryId = matchingBase.TerritoryId,
                            CfcId = matchingBase.CfcId,
                            EncounterId = matchingBase.EncounterId,
                            AcrId = matchingBase.AcrId,
                            ScriptKey = matchingBase.ScriptKey,
                            EncounterHash = matchingBase.EncounterHash,
                            Entry = matchingBase.Entry,
                        };
                        effectiveByVariant[vk] = draftEntry;
                        byVariantSource[new DutyRoleVariantSourceKey(draftEntry.DutyKey, draftEntry.Role, draftEntry.Variant, draftEntry.SourceId)] = draftEntry;
                        conflicts.Remove(vk);
                    }
                }
            }
        }

        // 5. 会话临时回放覆写（最高包优先级，不落盘）
        foreach (var ov in lifecycle.ListTemporaryOverrides())
        {
            if (string.Equals(ov.Role, ContentPackRoles.OverworldScript, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!File.Exists(ov.AbsolutePath))
                continue;

            var variant = string.IsNullOrWhiteSpace(ov.Variant) ? "default" : ov.Variant!;
            var vk = new DutyRoleVariantKey(ov.DutyKey, ov.Role, variant);
            uint? ovTerritoryId = null;
            string? ovEncounterId = ov.Role == ContentPackRoles.EncounterAxis ? variant : null;
            string? ovAcrId = ov.Role == ContentPackRoles.JobAxis ? variant : null;
            string? ovScriptKey = ov.Role == ContentPackRoles.FlowScript ? variant : null;
            string? ovEncounterHash = null;
            IReadOnlyList<ContentPackFile> ovFiles = [];

            if (ov.Role is ContentPackRoles.EncounterAxis or ContentPackRoles.JobAxis)
            {
                TryReadReplayAxisMetadata(
                    ov.AbsolutePath,
                    ov.Role,
                    ref ovTerritoryId,
                    ref ovEncounterId,
                    ref ovAcrId,
                    ref ovEncounterHash,
                    ref ovFiles);
            }

            var ovEntry = new ResolvedPackEntry
            {
                OriginKind = ContentPackOriginKind.ReplayOverride,
                SourceId = "replay-override",
                PackId = "replay-override",
                DutyKey = ov.DutyKey,
                Role = ov.Role,
                Variant = variant,
                RootAlias = ov.RootAlias,
                RelativePath = ov.RelativePath,
                AbsolutePath = ov.AbsolutePath,
                Sha256 = ContentPackPathPolicy.Sha256File(ov.AbsolutePath),
                Files = ovFiles,
                AllowJobAxisScripts = true,
                TerritoryId = ovTerritoryId,
                EncounterId = ovEncounterId,
                AcrId = ovAcrId,
                ScriptKey = ovScriptKey,
                EncounterHash = ovEncounterHash,
            };
            effectiveByVariant[vk] = ovEntry;
            byVariantSource[new DutyRoleVariantSourceKey(ovEntry.DutyKey, ovEntry.Role, ovEntry.Variant, ovEntry.SourceId)] = ovEntry;
            conflicts.Remove(vk);
        }

        // 6. 构建叠加层零分配二级索引
        var overlayEntries = effectiveByVariant.Values
            .OrderBy(e => e.DutyKey, StringComparer.Ordinal)
            .ThenBy(e => e.Role, StringComparer.Ordinal)
            .ThenBy(e => e.Variant, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.SourceId, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var dutyRoleCounts = new Dictionary<DutyRoleKey, ResolvedPackEntry?>(ContentPackRuntimeSnapshot.DutyRoleComparer);
        var byEncounterId = new Dictionary<string, ResolvedPackEntry>(StringComparer.OrdinalIgnoreCase);
        var encIdAmbiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var byEncounterAcr = new Dictionary<EncounterAcrKey, ResolvedPackEntry>(ContentPackRuntimeSnapshot.EncounterAcrComparer);
        var encAcrAmbiguous = new HashSet<EncounterAcrKey>(ContentPackRuntimeSnapshot.EncounterAcrComparer);
        var byFlowScriptKey = new Dictionary<string, ResolvedPackEntry>(StringComparer.OrdinalIgnoreCase);
        var flowScriptAmbiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var staticEntries = new Dictionary<string, ResolvedPackEntry>(StringComparer.OrdinalIgnoreCase);
        var jobAxisList = new List<ResolvedPackEntry>();
        var encounterAxisList = new List<ResolvedPackEntry>();
        var flowList = new List<ResolvedPackEntry>();

        foreach (var e in overlayEntries)
        {
            var drk = new DutyRoleKey(e.DutyKey, e.Role);
            if (!dutyRoleCounts.ContainsKey(drk))
                dutyRoleCounts[drk] = e;
            else
                dutyRoleCounts[drk] = null; // 多变体时不作唯一命中

            switch (e.Role)
            {
                case ContentPackRoles.EncounterAxis:
                {
                    encounterAxisList.Add(e);
                    var encId = e.EncounterId ?? e.Variant;
                    if (!string.IsNullOrWhiteSpace(encId) && !encIdAmbiguous.Contains(encId))
                    {
                        if (!byEncounterId.TryAdd(encId, e))
                        {
                            byEncounterId.Remove(encId);
                            encIdAmbiguous.Add(encId);
                        }
                    }
                    break;
                }
                case ContentPackRoles.JobAxis:
                {
                    jobAxisList.Add(e);
                    if (!string.IsNullOrWhiteSpace(e.EncounterId) && !string.IsNullOrWhiteSpace(e.AcrId))
                    {
                        var key = new EncounterAcrKey(e.EncounterId, e.AcrId);
                        if (!encAcrAmbiguous.Contains(key))
                        {
                            if (!byEncounterAcr.TryAdd(key, e))
                            {
                                byEncounterAcr.Remove(key);
                                encAcrAmbiguous.Add(key);
                            }
                        }
                    }
                    break;
                }
                case ContentPackRoles.Flow:
                    flowList.Add(e);
                    break;
                case ContentPackRoles.FlowScript:
                {
                    var sk = e.ScriptKey ?? e.Variant;
                    if (!string.IsNullOrWhiteSpace(sk) && !flowScriptAmbiguous.Contains(sk))
                    {
                        if (!byFlowScriptKey.TryAdd(sk, e))
                        {
                            byFlowScriptKey.Remove(sk);
                            flowScriptAmbiguous.Add(sk);
                        }
                    }
                    break;
                }
                case ContentPackRoles.Static:
                    staticEntries.TryAdd(e.Variant, e);
                    break;
            }
        }

        // 将多源冲突也同步记入 encounterId/encounterAcr/flowScript 歧义集。
        foreach (var conflict in conflicts.Values)
        {
            if (string.Equals(conflict.Role, ContentPackRoles.EncounterAxis, StringComparison.Ordinal))
                encIdAmbiguous.Add(conflict.Variant);
            else if (string.Equals(conflict.Role, ContentPackRoles.FlowScript, StringComparison.Ordinal))
                flowScriptAmbiguous.Add(conflict.Variant);
        }

        var uniqueDutyRole = new Dictionary<DutyRoleKey, ResolvedPackEntry>(ContentPackRuntimeSnapshot.DutyRoleComparer);
        foreach (var pair in dutyRoleCounts)
        {
            if (pair.Value is not null)
                uniqueDutyRole[pair.Key] = pair.Value;
        }

        return new ContentPackRuntimeSnapshot(
            generation,
            characterContentId,
            officialDir,
            officialResolver,
            loadIssues.ToArray(),
            conflicts.Values.ToArray(),
            effectiveByVariant.ToFrozenDictionary(ContentPackRuntimeSnapshot.DutyRoleVariantComparer),
            uniqueDutyRole.ToFrozenDictionary(ContentPackRuntimeSnapshot.DutyRoleComparer),
            byVariantSource.ToFrozenDictionary(ContentPackRuntimeSnapshot.DutyRoleVariantSourceComparer),
            byRoleSource.ToFrozenDictionary(ContentPackRuntimeSnapshot.DutyRoleSourceComparer),
            byEncounterId.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            encIdAmbiguous.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            byEncounterAcr.ToFrozenDictionary(ContentPackRuntimeSnapshot.EncounterAcrComparer),
            encAcrAmbiguous.ToFrozenSet(ContentPackRuntimeSnapshot.EncounterAcrComparer),
            byFlowScriptKey.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            flowScriptAmbiguous.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            staticEntries.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            conflicts.ToFrozenDictionary(ContentPackRuntimeSnapshot.DutyRoleVariantComparer),
            overworldKeys.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            overlayEntries,
            jobAxisList.ToArray(),
            encounterAxisList.ToArray(),
            flowList.ToArray());
    }

    private static List<ResolvedPackEntry> CollectDraftBaseEntries(
        ContentPackDraftState draftState,
        Dictionary<DutyRoleVariantKey, ResolvedPackEntry> effectiveByVariant,
        string? officialDir,
        ContentPackResolver? officialResolver)
    {
        var list = new List<ResolvedPackEntry>(effectiveByVariant.Values);
        // 仅当存在基包为 _official 的已授权 Active 本地稿时，才按需读取官方包元数据以匹配草稿文件。
        if (!string.Equals(draftState.BasePackId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase)
            || officialDir is null
            || officialResolver is null)
        {
            return list;
        }

        var fullOfficial = ContentPackValidator.Validate(officialDir, new ContentPackRoots(officialDir), OfficialPackTrustAnchor.OfficialPackId, ContentPackValidationMode.Full);
        if (!fullOfficial.IsValid)
            return list;

        foreach (var entry in fullOfficial.Entries)
        {
            if (string.Equals(entry.Role, ContentPackRoles.OverworldScript, StringComparison.OrdinalIgnoreCase))
                continue;

            var matchedFile = false;
            foreach (var df in draftState.Files)
            {
                if (string.Equals(df.Root, entry.RootAlias, StringComparison.Ordinal)
                    && string.Equals(df.Path, entry.Path, StringComparison.OrdinalIgnoreCase))
                {
                    matchedFile = true;
                    break;
                }
            }

            if (!matchedFile)
                continue;

            if (!ContentPackPathPolicy.TryResolveWithinRoot(officialDir, entry.Path, out var abs, out _, out _))
                continue;

            list.Add(new ResolvedPackEntry
            {
                OriginKind = ContentPackOriginKind.Official,
                SourceId = entry.SourceId,
                PackId = entry.PackId,
                DutyKey = entry.DutyKey,
                Role = entry.Role,
                Variant = entry.Variant,
                RootAlias = entry.RootAlias,
                RelativePath = entry.Path,
                AbsolutePath = abs,
                Sha256 = entry.Sha256,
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
            });
        }

        return list;
    }

    private static ResolvedPackEntry? TryMaterializeManagedEntry(
        string packDir,
        ContentPackEntry entry,
        ContentPackOriginKind originKind,
        bool allowJobAxisScripts)
    {
        if (entry.RootAlias != "bundle")
            return null;

        if (!ContentPackPathPolicy.TryResolveWithinRoot(packDir, entry.Path, out var fullPath, out _, out _))
            return null;

        string[] entryFiles = [];
        if (entry.Role == ContentPackRoles.EncounterScript)
        {
            if (!Directory.Exists(fullPath) || entry.Files.Count == 0)
                return null;

            var files = new string[entry.Files.Count];
            for (var i = 0; i < entry.Files.Count; i++)
            {
                var f = entry.Files[i];
                if (!ContentPackPathPolicy.TryResolveWithinRoot(packDir, f.Path, out var fFull, out _, out _)
                    || !File.Exists(fFull)
                    || !string.Equals(ContentPackPathPolicy.Sha256File(fFull), f.Sha256, StringComparison.Ordinal))
                {
                    return null;
                }
                files[i] = fFull;
            }

            if (!string.Equals(ContentPackPathPolicy.ComputeScriptGroupHash(entry.Files), entry.Sha256, StringComparison.Ordinal))
                return null;

            entryFiles = files;
        }
        else
        {
            if (!File.Exists(fullPath)
                || !string.Equals(ContentPackPathPolicy.Sha256File(fullPath), entry.Sha256, StringComparison.Ordinal))
            {
                return null;
            }
        }

        return new ResolvedPackEntry
        {
            OriginKind = originKind,
            SourceId = entry.SourceId,
            PackId = entry.PackId,
            DutyKey = entry.DutyKey,
            Role = entry.Role,
            Variant = entry.Variant,
            RootAlias = entry.RootAlias,
            RelativePath = entry.Path,
            AbsolutePath = fullPath,
            Sha256 = entry.Sha256,
            EntryFiles = entryFiles,
            Files = entry.Files,
            AllowJobAxisScripts = allowJobAxisScripts,
            PackDirectory = packDir,
            TerritoryId = entry.TerritoryId,
            CfcId = entry.CfcId,
            EncounterId = entry.EncounterId,
            AcrId = entry.AcrId,
            ScriptKey = entry.ScriptKey,
            EncounterHash = entry.EncounterHash,
            Entry = entry,
        };
    }

    private static void TryReadReplayAxisMetadata(
        string filePath,
        string role,
        ref uint? territoryId,
        ref string? encounterId,
        ref string? acrId,
        ref string? encounterHash,
        ref IReadOnlyList<ContentPackFile> files)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(filePath));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return;

            if (root.TryGetProperty("territoryId", out var tidEl) && tidEl.TryGetUInt32(out var tid) && tid != 0u)
                territoryId = tid;

            if (role == ContentPackRoles.EncounterAxis)
            {
                if (root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(idEl.GetString()))
                    encounterId = idEl.GetString();
                else if (root.TryGetProperty("encounterId", out var eidEl) && eidEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(eidEl.GetString()))
                    encounterId = eidEl.GetString();
            }
            else if (role == ContentPackRoles.JobAxis)
            {
                if (root.TryGetProperty("encounterId", out var eidEl) && eidEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(eidEl.GetString()))
                    encounterId = eidEl.GetString();
                if (root.TryGetProperty("acrId", out var acrEl) && acrEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(acrEl.GetString()))
                    acrId = acrEl.GetString();
                if (root.TryGetProperty("encounterHash", out var ehEl) && ehEl.ValueKind == JsonValueKind.String)
                    encounterHash = ehEl.GetString();
            }

            if (root.TryGetProperty("scripts", out var scEl) && scEl.ValueKind == JsonValueKind.Array)
            {
                var list = new List<ContentPackFile>(scEl.GetArrayLength());
                foreach (var item in scEl.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                        list.Add(new ContentPackFile(item.GetString()!, string.Empty));
                }
                files = list;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            BoundaryDiagnostics.Record(ex);
        }
    }
}
