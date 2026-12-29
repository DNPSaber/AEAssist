using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包生命周期与授权的可测试核心（S1 部分，尚未接 UI/仓库下载器）：
/// 受管包安装/更新/卸载整组原子替换与失败回滚；角色显式授权（绑定版本+内容哈希，升级/撤权即失效）；
/// 编辑写独立本地稿并绑定基包（升级/卸载后禁用保稿、不自动重绑）；保存→重启持久化；临时回放覆写不落盘。
/// 官方包只读，不接受安装/卸载/原地写。
/// </summary>
public sealed class ContentPackLifecycleService : IDisposable
{
    private const string LocalFolder = "local";
    private const string AuthorizationsFileName = "authorizations.json";

    private readonly string _packsRoot;
    private readonly string? _officialPackDirectory;
    private readonly Dictionary<string, (string Root, string Path, string FullPath)> _temporaryOverrides = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _temporaryOverlayRoot;

    /// <summary>构造生命周期服务；<paramref name="packsRoot"/> 下保存受管包、授权记录与本地稿。</summary>
    public ContentPackLifecycleService(string packsRoot, string? officialPackDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packsRoot);
        _packsRoot = Path.GetFullPath(packsRoot);
        _officialPackDirectory = string.IsNullOrWhiteSpace(officialPackDirectory) ? null : Path.GetFullPath(officialPackDirectory);
        _temporaryOverlayRoot = Path.Combine(Path.GetTempPath(), $"ae4-replay-overlay-{Guid.NewGuid():N}");
    }

    /// <summary>受管包根目录。</summary>
    public string PacksRoot => _packsRoot;

    /// <summary>受管包目录。</summary>
    public string ManagedPackDirectory(string packId) => Path.Combine(_packsRoot, packId);

    /// <summary>本地稿根目录。</summary>
    public string LocalDraftsRoot => Path.Combine(_packsRoot, LocalFolder);

    /// <summary>安装或更新一个自包含受管包（目录含 Pack v2 <c>pack.json</c>、<c>index/</c>、<c>global/</c> 与 <c>duties/</c>）；整组暂存校验后原子替换，失败回滚旧包。</summary>
    public ContentPackInstallResult InstallPack(string sourceDirectory, Action<string>? beforeCommit = null)
    {
        if (string.IsNullOrWhiteSpace(sourceDirectory) || !Directory.Exists(sourceDirectory))
            return new ContentPackInstallResult(false, string.Empty, null, null, "source pack directory not found", false);

        var source = Path.GetFullPath(sourceDirectory);
        var manifest = Path.Combine(source, "pack.json");
        if (!File.Exists(manifest))
            return new ContentPackInstallResult(false, string.Empty, null, null, "pack.json not found in source", false);

        string packId;
        string version;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return new ContentPackInstallResult(false, string.Empty, null, null, "pack.json root must be a JSON object", false);
            packId = document.RootElement.TryGetProperty("packId", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? string.Empty : string.Empty;
            version = document.RootElement.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new ContentPackInstallResult(false, string.Empty, null, null, $"pack.json invalid: {ex.Message}", false);
        }

        if (!ContentPackPathPolicy.IsValidPackId(packId, out var packIdReason))
            return new ContentPackInstallResult(false, packId, null, null, packIdReason ?? "invalid packId", false);
        if (string.Equals(packId, "_official", StringComparison.OrdinalIgnoreCase))
            return new ContentPackInstallResult(false, packId, null, null, "_official is read-only and cannot be installed/uninstalled", false);
        if (string.IsNullOrWhiteSpace(version))
            return new ContentPackInstallResult(false, packId, null, null, "pack version is required", false);

        var sourceValidation = ContentPackValidator.Validate(source, RootsFor(source));
        if (!sourceValidation.IsValid)
            return new ContentPackInstallResult(false, packId, version, null, $"source pack invalid: {sourceValidation.Issues[0].Format()}", false);

        Directory.CreateDirectory(_packsRoot);
        var stagingRoot = Path.Combine(_packsRoot, ".staging");
        var staging = Path.Combine(stagingRoot, $"{packId}-{Guid.NewGuid():N}");
        var target = ManagedPackDirectory(packId);
        var backupRoot = Path.Combine(_packsRoot, ".backups");
        var backup = Path.Combine(backupRoot, $"{packId}-{Guid.NewGuid():N}");
        var wasUpdate = Directory.Exists(target);

        try
        {
            CopyTree(source, staging);
            var stagedValidation = ContentPackValidator.Validate(staging, RootsFor(staging));
            if (!stagedValidation.IsValid)
                return new ContentPackInstallResult(false, packId, version, null, $"staged pack invalid: {stagedValidation.Issues[0].Format()}", wasUpdate);

            if (wasUpdate)
            {
                Directory.CreateDirectory(backupRoot);
                Directory.Move(target, backup);
            }

            try
            {
                beforeCommit?.Invoke(packId);
                Directory.Move(staging, target);
            }
            catch (Exception ex)
            {
                // 失败回滚：恢复旧包，不留下半安装状态；回滚自身若受文件锁阻挡，保留 backup 供恢复且保留原错误。
                var rolledBack = true;
                if (Directory.Exists(target))
                    TryDelete(target);
                if (wasUpdate && Directory.Exists(backup) && !Directory.Exists(target))
                {
                    try
                    {
                        Directory.Move(backup, target);
                    }
                    catch (Exception rollbackEx) when (rollbackEx is IOException or UnauthorizedAccessException)
                    {
                        rolledBack = false;
                    }
                }

                var prefix = rolledBack
                    ? "commit failed and rolled back"
                    : "commit failed (rollback incomplete, backup preserved)";
                return new ContentPackInstallResult(false, packId, version, null, $"{prefix}: {ex.Message}", wasUpdate);
            }

            if (wasUpdate && Directory.Exists(backup))
                TryDelete(backup);
            var hash = FileSha256(Path.Combine(target, "pack.json"));
            return new ContentPackInstallResult(true, packId, version, hash, null, wasUpdate);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ContentPackInstallResult(false, packId, version, null, ex.Message, wasUpdate);
        }
        finally
        {
            if (Directory.Exists(staging))
                TryDelete(staging);
        }
    }

    /// <summary>卸载受管包（拒绝 _official）；删除受管包与授权，但保留本地稿文件（随后被评估为 Disabled）。</summary>
    public bool UninstallPack(string packId)
    {
        if (string.Equals(packId, "_official", StringComparison.OrdinalIgnoreCase) || !ContentPackPathPolicy.IsValidPackId(packId, out _))
            return false;
        var target = ManagedPackDirectory(packId);
        if (!Directory.Exists(target))
            return false;

        var trashRoot = Path.Combine(_packsRoot, ".trash");
        var trash = Path.Combine(trashRoot, $"{packId}-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(trashRoot);
            Directory.Move(target, trash);
            TryDelete(trash);
            RemoveAuthorization(packId);
            return !Directory.Exists(target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (Directory.Exists(trash) && !Directory.Exists(target))
                try { Directory.Move(trash, target); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return false;
        }
    }

    /// <summary>列出受管包 id（不含 _official 与隐藏/暂存/备份目录）。</summary>
    public IReadOnlyList<string> ListInstalledPacks()
    {
        if (!Directory.Exists(_packsRoot))
            return [];
        var result = new List<string>();
        foreach (var dir in Directory.EnumerateDirectories(_packsRoot))
        {
            var name = Path.GetFileName(dir);
            if (name.StartsWith('.') || string.Equals(name, LocalFolder, StringComparison.OrdinalIgnoreCase))
                continue;
            if (File.Exists(Path.Combine(dir, "pack.json")))
                result.Add(name);
        }

        return result.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>读取受管包当前版本与内容哈希（pack.json SHA-256）；无效返回 false。</summary>
    public bool TryGetInstalledPackInfo(string packId, out string version, out string contentHash, out string? error)
    {
        version = string.Empty;
        contentHash = string.Empty;
        error = null;
        var dir = ManagedPackDirectory(packId);
        if (!Directory.Exists(dir) || !File.Exists(Path.Combine(dir, "pack.json")))
        {
            error = "pack not installed";
            return false;
        }

        var validation = ContentPackValidator.Validate(dir, RootsFor(dir));
        if (!validation.IsValid)
        {
            error = validation.Issues[0].Format();
            return false;
        }

        version = validation.Version ?? string.Empty;
        contentHash = FileSha256(Path.Combine(dir, "pack.json"));
        return true;
    }

    /// <summary>显式授权某包的一组角色（绑定当前 version + contentHash）；需重新授权才能跟随更新。</summary>
    public ContentPackAuthorizationRecord? AuthorizePack(string packId, IEnumerable<string> roles)
    {
        var roleList = roles.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.Ordinal).OrderBy(r => r, StringComparer.Ordinal).ToArray();
        if (roleList.Length == 0)
            return null;

        string version;
        string contentHash;
        if (string.Equals(packId, "_official", StringComparison.OrdinalIgnoreCase))
        {
            if (_officialPackDirectory is null || !File.Exists(Path.Combine(_officialPackDirectory, "pack.json")))
                return null;
            contentHash = FileSha256(Path.Combine(_officialPackDirectory, "pack.json"));
            version = ReadVersion(Path.Combine(_officialPackDirectory, "pack.json")) ?? "1.0.0";
        }
        else if (!TryGetInstalledPackInfo(packId, out version, out contentHash, out _))
        {
            return null;
        }

        var record = new ContentPackAuthorizationRecord(packId, version, contentHash, roleList);
        if (!TryLoadAuthorizations(out var records))
            return null;
        records.RemoveAll(r => string.Equals(r.PackId, packId, StringComparison.OrdinalIgnoreCase));
        records.Add(record);
        SaveAuthorizations(records);
        return record;
    }

    /// <summary>撤销整个包的授权并持久化。</summary>
    public bool RevokePack(string packId)
    {
        if (!TryLoadAuthorizations(out var records))
            return false;
        var removed = records.RemoveAll(r => string.Equals(r.PackId, packId, StringComparison.OrdinalIgnoreCase)) > 0;
        if (removed)
            SaveAuthorizations(records);
        return removed;
    }

    /// <summary>撤销某包的一个角色授权；剩余角色保留。</summary>
    public bool RevokeRole(string packId, string role)
    {
        if (!TryLoadAuthorizations(out var records))
            return false;
        var record = records.FirstOrDefault(r => string.Equals(r.PackId, packId, StringComparison.OrdinalIgnoreCase));
        if (record is null || !record.Roles.Contains(role, StringComparer.Ordinal))
            return false;
        var remaining = record.Roles.Where(r => !string.Equals(r, role, StringComparison.Ordinal)).ToArray();
        records.Remove(record);
        if (remaining.Length > 0)
            records.Add(record with { Roles = remaining });
        SaveAuthorizations(records);
        return true;
    }

    /// <summary>取某包当前授权记录（重启后从磁盘读回）。</summary>
    public ContentPackAuthorizationRecord? GetAuthorization(string packId) =>
        LoadAuthorizations().FirstOrDefault(r => string.Equals(r.PackId, packId, StringComparison.OrdinalIgnoreCase));

    /// <summary>判断某包某角色当前是否已授权：授权必须绑定当前 version/contentHash；升级/撤权后自动失效。</summary>
    public bool IsRoleAuthorized(string packId, string role)
    {
        if (string.Equals(packId, "_official", StringComparison.OrdinalIgnoreCase))
            return _officialPackDirectory is not null && File.Exists(Path.Combine(_officialPackDirectory, "pack.json"));

        var record = GetAuthorization(packId);
        if (record is null || !record.Roles.Contains(role, StringComparer.Ordinal))
            return false;
        if (!TryGetInstalledPackInfo(packId, out var version, out var hash, out _))
            return false;
        return string.Equals(record.Version, version, StringComparison.Ordinal)
            && string.Equals(record.ContentHash, hash, StringComparison.Ordinal);
    }

    /// <summary>
    /// 解析已授权受管包内容（官方包信任只读位置；未授权/无效/未命中不返回路径）。
    /// 解析顺序：临时回放覆写 → 受管包（按 packId 排序，首个命中且角色已授权且哈希复核通过的条目）。
    /// </summary>
    public bool TryResolveAuthorized(string dutyKey, string role, string? variant, out ContentPackLifecycleResolution resolution)
    {
        resolution = new ContentPackLifecycleResolution(false, dutyKey, role, variant, null, null, null, null, null, "unresolved");
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role))
            return false;

        var tempKey = $"{dutyKey}\u0000{role}\u0000{variant ?? "*"}";
        if (_temporaryOverrides.TryGetValue(tempKey, out var overlay) && File.Exists(overlay.FullPath))
        {
            resolution = new ContentPackLifecycleResolution(true, dutyKey, role, variant, null, "replay-override", overlay.Root, overlay.Path, overlay.FullPath, null);
            return true;
        }

        string? denyReason = null;
        foreach (var packId in ListInstalledPacks())
        {
            var packDir = ManagedPackDirectory(packId);
            var validation = ContentPackValidator.Validate(packDir, RootsFor(packDir));
            if (!validation.IsValid)
            {
                denyReason ??= "pack-invalid";
                continue;
            }

            var match = validation.Entries.FirstOrDefault(e =>
                string.Equals(e.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase)
                && string.Equals(e.Role, role, StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrWhiteSpace(variant) || string.Equals(e.Variant, variant, StringComparison.OrdinalIgnoreCase)));
            if (match is null)
                continue;
            if (!IsRoleAuthorized(packId, role))
            {
                denyReason = "unauthorized";
                continue;
            }

            var rootDir = match.RootAlias switch
            {
                "bundle" => packDir,
                _ => string.Empty,
            };
            if (rootDir.Length == 0)
            {
                denyReason = "root-not-configured";
                continue;
            }

            if (!ContentPackPathPolicy.TryResolveWithinRoot(rootDir, match.Path, out var fullPath, out var pathCode, out _) || !File.Exists(fullPath))
            {
                denyReason = pathCode;
                continue;
            }

            if (!string.Equals(ContentPackPathPolicy.Sha256File(fullPath), match.Sha256, StringComparison.Ordinal))
            {
                denyReason = "hash-mismatch";
                continue;
            }

            resolution = new ContentPackLifecycleResolution(true, match.DutyKey, match.Role, match.Variant, match.PackId, match.SourceId, match.RootAlias, match.Path, fullPath, null);
            return true;
        }

        resolution = resolution with { Reason = denyReason ?? "not-found" };
        return false;
    }

    /// <summary>为本地稿授权角色（绑定本地稿内容哈希）；未授权本地稿不生效。</summary>
    public ContentPackAuthorizationRecord? AuthorizeDraft(string draftId, IEnumerable<string> roles)
    {
        var record = LoadDraftRecord(draftId);
        if (record is null)
            return null;
        var roleList = roles.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.Ordinal).OrderBy(r => r, StringComparer.Ordinal).ToArray();
        if (roleList.Length == 0)
            return null;
        var authorization = new ContentPackAuthorizationRecord(draftId, "draft", DraftContentHash(record), roleList);
        if (!TryLoadAuthorizations(out var records))
            return null;
        records.RemoveAll(r => string.Equals(r.PackId, draftId, StringComparison.OrdinalIgnoreCase));
        records.Add(authorization);
        SaveAuthorizations(records);
        return authorization;
    }

    /// <summary>判断本地稿某角色当前是否已授权且基包绑定仍有效。</summary>
    public bool IsDraftRoleAuthorized(string draftId, string role)
    {
        var state = GetDraftState(draftId);
        if (state is null || state.Status != ContentPackDraftStatus.Active)
            return false;
        var record = LoadDraftRecord(draftId);
        if (record is null)
            return false;
        var authorization = GetAuthorization(draftId);
        return authorization is not null
            && authorization.Roles.Contains(role, StringComparer.Ordinal)
            && string.Equals(authorization.ContentHash, DraftContentHash(record), StringComparison.Ordinal);
    }

    /// <summary>
    /// 保存本地稿编辑：不原地改写基包；写入独立 <c>local/&lt;draftId&gt;/files/...</c>，
    /// draft.json 绑定 basePackId/baseVersion/baseHash。基包已变化时拒绝自动重绑。
    /// </summary>
    public ContentPackDraftState? SaveLocalDraft(string basePackId, string draftId, string rootAlias, string relativePath, string content)
    {
        if (!ContentPackPathPolicy.IsValidPackId(draftId, out _))
            return null;
        if (!ContentPackRoots.IsAllowedAlias(rootAlias) || !ContentPackPathPolicy.TryValidateRelativePath(relativePath, out _, out _))
            return null;
        if (!TryGetBasePackInfo(basePackId, out var baseVersion, out var baseHash, out var baseDir))
            return null;
        if (!BasePackContainsFile(baseDir, rootAlias, relativePath))
            return null;

        var existing = LoadDraftRecord(draftId);
        if (existing is not null && (!string.Equals(existing.BasePackId, basePackId, StringComparison.OrdinalIgnoreCase) || !string.Equals(existing.BaseHash, baseHash, StringComparison.Ordinal)))
            return null; // 已禁用/冲突的本地稿必须显式 rebase，禁止静默改绑新基包。

        var files = existing?.Files.ToList() ?? [];
        files.RemoveAll(f => string.Equals(f.Root, rootAlias, StringComparison.Ordinal) && string.Equals(f.Path, relativePath, StringComparison.Ordinal));
        var draftDir = Path.Combine(LocalDraftsRoot, draftId);
        var targetFile = Path.Combine(draftDir, "files", rootAlias, relativePath.Replace('/', Path.DirectorySeparatorChar));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
            File.WriteAllText(targetFile, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            files.Add(new ContentPackDraftFile(rootAlias, relativePath, ContentPackPathPolicy.Sha256File(targetFile)));
            var record = new ContentPackDraftRecord(draftId, basePackId, baseVersion, baseHash, files.OrderBy(f => f.Root, StringComparer.Ordinal).ThenBy(f => f.Path, StringComparer.Ordinal).ToArray());
            WriteDraftRecord(record);
            return GetDraftState(draftId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>读取本地稿状态；基包升级/卸载/缺失时返回 Disabled（文件保留，不自动生效）。</summary>
    public ContentPackDraftState? GetDraftState(string draftId)
    {
        var record = LoadDraftRecord(draftId);
        if (record is null)
            return null;
        if (!TryGetBasePackInfo(record.BasePackId, out var version, out var baseHash, out _))
            return new ContentPackDraftState(record.DraftId, record.BasePackId, record.BaseVersion, record.BaseHash, ContentPackDraftStatus.Disabled, "base-pack-missing", record.Files);
        if (!string.Equals(version, record.BaseVersion, StringComparison.Ordinal) || !string.Equals(baseHash, record.BaseHash, StringComparison.Ordinal))
            return new ContentPackDraftState(record.DraftId, record.BasePackId, record.BaseVersion, record.BaseHash, ContentPackDraftStatus.Disabled, "base-pack-changed", record.Files);
        return new ContentPackDraftState(record.DraftId, record.BasePackId, record.BaseVersion, record.BaseHash, ContentPackDraftStatus.Active, null, record.Files);
    }

    /// <summary>列出全部本地稿状态（重启后从磁盘重新评估）。</summary>
    public IReadOnlyList<ContentPackDraftState> ListDraftStates()
    {
        if (!Directory.Exists(LocalDraftsRoot))
            return [];
        var result = new List<ContentPackDraftState>();
        foreach (var dir in Directory.EnumerateDirectories(LocalDraftsRoot).OrderBy(p => p, StringComparer.Ordinal))
        {
            if (Path.GetFileName(dir).StartsWith('.'))
                continue;
            var state = GetDraftState(Path.GetFileName(dir));
            if (state is not null)
                result.Add(state);
        }

        return result;
    }

    /// <summary>解析已授权且仍 Active 的本地稿文件；未授权/基包冲突禁用时返回 false。</summary>
    public bool TryResolveDraftFile(string draftId, string role, string? rootAlias, string? relativePath, out string? fullPath, out string? reason)
    {
        fullPath = null;
        var state = GetDraftState(draftId);
        if (state is null)
        {
            reason = "draft-missing";
            return false;
        }

        if (state.Status != ContentPackDraftStatus.Active)
        {
            reason = state.Reason ?? "draft-disabled";
            return false;
        }

        if (!IsDraftRoleAuthorized(draftId, role))
        {
            reason = "unauthorized";
            return false;
        }

        var files = state.Files;
        var file = files.FirstOrDefault(f =>
            (rootAlias is null || string.Equals(f.Root, rootAlias, StringComparison.Ordinal))
            && (relativePath is null || string.Equals(f.Path, relativePath, StringComparison.OrdinalIgnoreCase)));
        if (file is null)
        {
            reason = "draft-file-not-found";
            return false;
        }

        var candidate = Path.Combine(LocalDraftsRoot, draftId, "files", file.Root, file.Path.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(candidate))
        {
            reason = "draft-file-missing";
            return false;
        }

        if (!string.Equals(ContentPackPathPolicy.Sha256File(candidate), file.Sha256, StringComparison.Ordinal))
        {
            reason = "hash-mismatch";
            return false;
        }

        fullPath = candidate;
        reason = null;
        return true;
    }

    /// <summary>设置临时回放覆写（仅当前服务实例/会话内存+临时目录，不写入包或本地稿，重启不可见）。</summary>
    public bool SetTemporaryReplayOverride(string dutyKey, string role, string? variant, string rootAlias, string relativePath, string content)
    {
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role))
            return false;
        if (!ContentPackRoots.IsAllowedAlias(rootAlias) || !ContentPackPathPolicy.TryValidateRelativePath(relativePath, out _, out _))
            return false;
        try
        {
            var full = Path.Combine(_temporaryOverlayRoot, rootAlias, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            _temporaryOverrides[$"{dutyKey}\u0000{role}\u0000{variant ?? "*"}"] = (rootAlias, relativePath, full);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>清除当前会话全部临时回放覆写并删除临时文件。</summary>
    public void ClearTemporaryReplayOverrides()
    {
        _temporaryOverrides.Clear();
        TryDelete(_temporaryOverlayRoot);
    }

    /// <summary>清理超过保留期的 <c>.staging</c>、<c>.trash</c> 与 <c>.backups</c> 目录；活跃包缺失时保留对应备份。</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0008",
        Justification = "Stale staging/backup pruning evaluates folder age on a maintenance path outside combat frames.")]
    public void PruneStaleFolders(int maxAgeMinutes = 60) =>
        PruneStaleFoldersBefore(DateTime.UtcNow.AddMinutes(-Math.Max(1, maxAgeMinutes)));

    internal void PruneStaleFoldersBefore(DateTime cutoffUtc)
    {
        if (!Directory.Exists(_packsRoot))
            return;

        PruneStaleSubdirectories(Path.Combine(_packsRoot, ".staging"), cutoffUtc, checkActivePack: false);
        PruneStaleSubdirectories(Path.Combine(_packsRoot, ".trash"), cutoffUtc, checkActivePack: false);
        PruneStaleSubdirectories(Path.Combine(_packsRoot, ".backups"), cutoffUtc, checkActivePack: true);
    }

    private void PruneStaleSubdirectories(string containerDir, DateTime cutoffUtc, bool checkActivePack)
    {
        if (!Directory.Exists(containerDir))
            return;

        try
        {
            foreach (var dir in Directory.EnumerateDirectories(containerDir, "*", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(dir) > cutoffUtc)
                        continue;

                    if (checkActivePack)
                    {
                        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(dir));
                        var dash = name.LastIndexOf('-');
                        if (dash <= 0 || dash + 33 != name.Length || !Guid.TryParseExact(name.AsSpan(dash + 1), "N", out _))
                            continue;
                        var packId = name[..dash];
                        if (!ContentPackPathPolicy.IsValidPackId(packId, out _))
                            continue;
                        var activePackManifest = Path.Combine(ManagedPackDirectory(packId), "pack.json");
                        if (new FileInfo(activePackManifest) is not { Exists: true, Length: > 0 })
                            continue;
                    }

                    TryDelete(dir);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <inheritdoc />
    public void Dispose() => ClearTemporaryReplayOverrides();

    private string? ReadVersion(string packPath)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(packPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return null;
            return doc.RootElement.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private bool TryGetBasePackInfo(string basePackId, out string version, out string baseHash, out string baseDir)
    {
        version = string.Empty;
        baseHash = string.Empty;
        baseDir = string.Empty;
        if (string.Equals(basePackId, "_official", StringComparison.OrdinalIgnoreCase))
        {
            if (_officialPackDirectory is null || !File.Exists(Path.Combine(_officialPackDirectory, "pack.json")))
                return false;
            baseDir = _officialPackDirectory;
            version = ReadVersion(Path.Combine(baseDir, "pack.json")) ?? "1.0.0";
            baseHash = FileSha256(Path.Combine(baseDir, "pack.json"));
            return true;
        }

        if (!TryGetInstalledPackInfo(basePackId, out version, out baseHash, out _))
            return false;
        baseDir = ManagedPackDirectory(basePackId);
        return true;
    }

    private static bool BasePackContainsFile(string baseDir, string rootAlias, string relativePath)
    {
        if (!string.Equals(rootAlias, "bundle", StringComparison.Ordinal))
            return false;
        if (ContentPackPathPolicy.IsForbiddenContentPath(relativePath))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(baseDir, "pack.json")));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return false;

            // L0 static[]
            if (doc.RootElement.TryGetProperty("static", out var staticEntries)
                && staticEntries.ValueKind == JsonValueKind.Array
                && EntriesArrayContainsFile(staticEntries, rootAlias, relativePath))
                return true;

            // L0 dutyIndexes[] -> L1 duty index -> L2 jobShards[]
            if (doc.RootElement.TryGetProperty("dutyIndexes", out var dutyIndexes)
                && dutyIndexes.ValueKind == JsonValueKind.Array)
            {
                foreach (var dutyDesc in dutyIndexes.EnumerateArray())
                {
                    if (dutyDesc.ValueKind != JsonValueKind.Object)
                        continue;
                    var indexPath = dutyDesc.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
                    if (string.IsNullOrWhiteSpace(indexPath)
                        || !indexPath.StartsWith("index/duties/", StringComparison.Ordinal)
                        || !ContentPackPathPolicy.TryResolveWithinRoot(baseDir, indexPath, out var indexFull, out _, out _)
                        || !File.Exists(indexFull))
                        continue;
                    using var dutyDoc = JsonDocument.Parse(File.ReadAllText(indexFull));
                    if (dutyDoc.RootElement.ValueKind != JsonValueKind.Object)
                        continue;
                    if (dutyDoc.RootElement.TryGetProperty("entries", out var dutyEntries)
                        && dutyEntries.ValueKind == JsonValueKind.Array
                        && EntriesArrayContainsFile(dutyEntries, rootAlias, relativePath))
                        return true;
                    if (dutyDoc.RootElement.TryGetProperty("jobShards", out var jobShards)
                        && jobShards.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var js in jobShards.EnumerateArray())
                        {
                            if (js.ValueKind != JsonValueKind.Object)
                                continue;
                            var jsPath = js.TryGetProperty("path", out var jp) && jp.ValueKind == JsonValueKind.String ? jp.GetString() : null;
                            if (string.IsNullOrWhiteSpace(jsPath)
                                || !jsPath.StartsWith("index/timeline/", StringComparison.Ordinal)
                                || !ContentPackPathPolicy.TryResolveWithinRoot(baseDir, jsPath, out var jsFull, out _, out _)
                                || !File.Exists(jsFull))
                                continue;
                            using var jsDoc = JsonDocument.Parse(File.ReadAllText(jsFull));
                            if (jsDoc.RootElement.ValueKind == JsonValueKind.Object
                                && jsDoc.RootElement.TryGetProperty("entries", out var jsEntries)
                                && jsEntries.ValueKind == JsonValueKind.Array
                                && EntriesArrayContainsFile(jsEntries, rootAlias, relativePath))
                                return true;
                        }
                    }
                }
            }

            // L0 dutyBuckets[] -> L1 bucket index
            if (doc.RootElement.TryGetProperty("dutyBuckets", out var dutyBuckets)
                && dutyBuckets.ValueKind == JsonValueKind.Array)
            {
                foreach (var bucketDesc in dutyBuckets.EnumerateArray())
                {
                    if (bucketDesc.ValueKind != JsonValueKind.Object)
                        continue;
                    var bucketPath = bucketDesc.TryGetProperty("path", out var bp) && bp.ValueKind == JsonValueKind.String ? bp.GetString() : null;
                    if (string.IsNullOrWhiteSpace(bucketPath)
                        || !bucketPath.StartsWith("index/duties/", StringComparison.Ordinal)
                        || !ContentPackPathPolicy.TryResolveWithinRoot(baseDir, bucketPath, out var bucketFull, out _, out _)
                        || !File.Exists(bucketFull))
                        continue;
                    using var bucketDoc = JsonDocument.Parse(File.ReadAllText(bucketFull));
                    if (bucketDoc.RootElement.ValueKind == JsonValueKind.Object
                        && bucketDoc.RootElement.TryGetProperty("entries", out var bucketEntries)
                        && bucketEntries.ValueKind == JsonValueKind.Array
                        && EntriesArrayContainsFile(bucketEntries, rootAlias, relativePath))
                        return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return false;
    }

    private static bool EntriesArrayContainsFile(JsonElement entries, string rootAlias, string relativePath)
    {
        foreach (var entry in entries.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                continue;
            var root = entry.TryGetProperty("root", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
            var path = entry.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            if (!string.Equals(root, rootAlias, StringComparison.Ordinal) || string.IsNullOrEmpty(path))
                continue;
            if (string.Equals(path, relativePath, StringComparison.OrdinalIgnoreCase))
                return true;
            if (entry.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
            {
                foreach (var file in files.EnumerateArray())
                {
                    if (file.ValueKind == JsonValueKind.Object
                        && file.TryGetProperty("path", out var fp)
                        && fp.ValueKind == JsonValueKind.String
                        && string.Equals(fp.GetString(), relativePath, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }

        return false;
    }

    private ContentPackDraftRecord? LoadDraftRecord(string draftId)
    {
        var path = Path.Combine(LocalDraftsRoot, draftId, "draft.json");
        if (!File.Exists(path))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;
            var files = new List<ContentPackDraftFile>();
            if (root.TryGetProperty("files", out var filesElement) && filesElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var file in filesElement.EnumerateArray())
                {
                    if (file.ValueKind != JsonValueKind.Object)
                        continue;
                    var rootAlias = file.TryGetProperty("root", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
                    var rel = file.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
                    var sha = file.TryGetProperty("sha256", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(rootAlias) && !string.IsNullOrWhiteSpace(rel) && !string.IsNullOrWhiteSpace(sha))
                        files.Add(new ContentPackDraftFile(rootAlias, rel, sha));
                }
            }

            return new ContentPackDraftRecord(
                root.TryGetProperty("draftId", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() ?? draftId : draftId,
                root.TryGetProperty("basePackId", out var bp) && bp.ValueKind == JsonValueKind.String ? bp.GetString() ?? string.Empty : string.Empty,
                root.TryGetProperty("baseVersion", out var bv) && bv.ValueKind == JsonValueKind.String ? bv.GetString() ?? string.Empty : string.Empty,
                root.TryGetProperty("baseHash", out var bh) && bh.ValueKind == JsonValueKind.String ? bh.GetString() ?? string.Empty : string.Empty,
                files);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private void WriteDraftRecord(ContentPackDraftRecord record)
    {
        var draftDir = Path.Combine(LocalDraftsRoot, record.DraftId);
        Directory.CreateDirectory(draftDir);
        var json = new JsonObject
        {
            ["draftId"] = record.DraftId,
            ["basePackId"] = record.BasePackId,
            ["baseVersion"] = record.BaseVersion,
            ["baseHash"] = record.BaseHash,
            ["files"] = new JsonArray(record.Files.Select(f => (JsonNode)new JsonObject
            {
                ["root"] = f.Root,
                ["path"] = f.Path,
                ["sha256"] = f.Sha256,
            }).ToArray()),
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
        WriteTextAtomic(Path.Combine(draftDir, "draft.json"), json);
    }

    private static string DraftContentHash(ContentPackDraftRecord record)
    {
        var builder = new StringBuilder();
        builder.Append(record.BasePackId).Append('|').Append(record.BaseVersion).Append('|').Append(record.BaseHash).Append('\n');
        foreach (var file in record.Files.OrderBy(f => f.Root, StringComparer.Ordinal).ThenBy(f => f.Path, StringComparer.Ordinal))
            builder.Append(file.Root).Append('\0').Append(file.Path).Append('\0').Append(file.Sha256).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }

    private List<ContentPackAuthorizationRecord> LoadAuthorizations() =>
        TryLoadAuthorizations(out var records) ? records : [];

    // 区分“文件不存在（合法为空）”与“文件存在但暂时不可读（IO/权限异常）”，防止写入路径用空列表覆盖磁盘上其他包的授权。
    private bool TryLoadAuthorizations(out List<ContentPackAuthorizationRecord> records)
    {
        records = [];
        var file = Path.Combine(_packsRoot, AuthorizationsFileName);
        if (!File.Exists(file))
            return true;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("records", out var recordsElement)
                || recordsElement.ValueKind != JsonValueKind.Array)
                return true;
            foreach (var item in recordsElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;
                var packId = item.TryGetProperty("packId", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
                if (string.IsNullOrWhiteSpace(packId))
                    continue;
                var roles = new List<string>();
                if (item.TryGetProperty("roles", out var rolesElement) && rolesElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var role in rolesElement.EnumerateArray())
                        if (role.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(role.GetString()))
                            roles.Add(role.GetString()!);
                }

                records.Add(new ContentPackAuthorizationRecord(
                    packId,
                    item.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty,
                    item.TryGetProperty("contentHash", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() ?? string.Empty : string.Empty,
                    roles));
            }

            return true;
        }
        catch (JsonException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void SaveAuthorizations(List<ContentPackAuthorizationRecord> records)
    {
        Directory.CreateDirectory(_packsRoot);
        var array = new JsonArray(records.OrderBy(r => r.PackId, StringComparer.OrdinalIgnoreCase).Select(r => (JsonNode)new JsonObject
        {
            ["packId"] = r.PackId,
            ["version"] = r.Version,
            ["contentHash"] = r.ContentHash,
            ["roles"] = new JsonArray(r.Roles.Select(role => (JsonNode)JsonValue.Create(role)!).ToArray()),
        }).ToArray());
        var json = new JsonObject { ["schemaVersion"] = 1, ["records"] = array }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
        WriteTextAtomic(Path.Combine(_packsRoot, AuthorizationsFileName), json);
    }

    private void RemoveAuthorization(string packId)
    {
        if (!TryLoadAuthorizations(out var records))
            return;
        if (records.RemoveAll(r => string.Equals(r.PackId, packId, StringComparison.OrdinalIgnoreCase)) > 0)
            SaveAuthorizations(records);
    }

    private static ContentPackRoots RootsFor(string packDir) =>
        new(packDir);

    private static string FileSha256(string path) => ContentPackPathPolicy.Sha256File(path);

    private static void CopyTree(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, directory);
            if (relative.Split(Path.DirectorySeparatorChar).Any(s => s.StartsWith('.')))
                continue;
            Directory.CreateDirectory(Path.Combine(destination, relative));
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(s => s.StartsWith('.')))
                continue;
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            else if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void WriteTextAtomic(string path, string content)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir ?? ".", $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, full, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }
}
