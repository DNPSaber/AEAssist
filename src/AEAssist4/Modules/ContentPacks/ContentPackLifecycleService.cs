using AEAssist4.Framework.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包生命周期与授权核心：
/// 受管包安装/更新/卸载整组原子替换与失败回滚；
/// schemaVersion=2 按 64 位 <c>ContentId</c> 隔离的角色显式授权（绑定版本+内容哈希，升级/撤权/换角即失效，不迁移旧 v1 全局授权）；
/// 编辑写独立本地稿并绑定基包（升级/卸载后禁用保稿、禁止静默重绑，支持显式 <see cref="RebaseLocalDraft"/> 且清空旧授权）；
/// 官方包 <c>_official</c> 经 <see cref="OfficialPackTrustAnchor"/> 校验只读信任锚；
/// 会话临时回放覆写不落盘。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Serializes temporary override map and authorization/staging disk writes across framework thread, replay tools, and tests.")]
public sealed class ContentPackLifecycleService : IDisposable
{
    private const string LocalFolder = "local";
    private const string AuthorizationsFileName = "authorizations.json";
    private const int AuthorizationSchemaVersion = 2;

    private readonly string _packsRoot;
    private readonly string? _officialPackDirectory;
    private readonly bool _officialDirectoryTrusted;
    private readonly object _lifecycleLock = new();
    private readonly Dictionary<string, ContentPackTemporaryOverride> _temporaryOverrides = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _temporaryOverlayRoot;
    private string? _lastCorruptAuthPathBackedUp;

    /// <summary>构造生命周期服务；<paramref name="packsRoot"/> 下保存受管包、授权记录与本地稿。</summary>
    public ContentPackLifecycleService(
        string packsRoot,
        string? officialPackDirectory = null,
        bool allowDevLayoutOfficialInsidePacksRoot = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packsRoot);
        _packsRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(packsRoot));
        _officialPackDirectory = string.IsNullOrWhiteSpace(officialPackDirectory)
            ? null
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(officialPackDirectory));
        _officialDirectoryTrusted = OfficialPackTrustAnchor.IsTrustedForLifecycle(
            _packsRoot,
            _officialPackDirectory,
            allowDevLayoutOfficialInsidePacksRoot);
        _temporaryOverlayRoot = Path.Combine(Path.GetTempPath(), $"ae4-replay-overlay-{Guid.NewGuid():N}");
    }

    /// <summary>受管包根目录。</summary>
    public string PacksRoot => _packsRoot;

    /// <summary>受信任的官方包目录（未通过信任锚检查时为 null）。</summary>
    public string? TrustedOfficialPackDirectory => _officialDirectoryTrusted ? _officialPackDirectory : null;

    /// <summary>受管包目录。</summary>
    public string ManagedPackDirectory(string packId) => Path.Combine(_packsRoot, packId);

    /// <summary>本地稿根目录。</summary>
    public string LocalDraftsRoot => Path.Combine(_packsRoot, LocalFolder);

    /// <summary>生命周期状态变更事件（安装/更新/卸载/授权/撤权/草稿/回放覆写）。</summary>
    public event Action<ContentPackChangeReason>? StateChanged;

    /// <summary>生成 schemaVersion=2 的角色存储键（<c>cid:{contentId:x16}</c>）。</summary>
    public static string FormatCharacterKey(ulong characterContentId) => $"cid:{characterContentId:x16}";

    /// <summary>安装或更新一个自包含受管包（目录含 Pack v2 <c>pack.json</c>、<c>index/</c>、<c>global/</c> 与 <c>duties/</c>）；整组暂存校验后原子替换，失败回滚旧包。</summary>
    public ContentPackInstallResult InstallPack(string sourceDirectory, Action<string>? beforeCommit = null)
    {
        if (string.IsNullOrWhiteSpace(sourceDirectory) || !Directory.Exists(sourceDirectory))
            return new ContentPackInstallResult(false, string.Empty, null, null, "source pack directory not found", false);

        var source = Path.GetFullPath(sourceDirectory);
        if (OfficialPackTrustAnchor.IsReparsePoint(source))
            return new ContentPackInstallResult(false, string.Empty, null, null, "source pack directory cannot be a symlink or reparse point", false);

        var manifest = Path.Combine(source, "pack.json");
        if (!File.Exists(manifest))
            return new ContentPackInstallResult(false, string.Empty, null, null, "pack.json not found in source", false);
        if (OfficialPackTrustAnchor.IsReparsePoint(manifest))
            return new ContentPackInstallResult(false, string.Empty, null, null, "pack.json cannot be a symlink or reparse point", false);

        string packId;
        string version;
        string origin;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return new ContentPackInstallResult(false, string.Empty, null, null, "pack.json root must be a JSON object", false);
            packId = document.RootElement.TryGetProperty("packId", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? string.Empty : string.Empty;
            version = document.RootElement.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
            origin = document.RootElement.TryGetProperty("origin", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() ?? string.Empty : string.Empty;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new ContentPackInstallResult(false, string.Empty, null, null, $"pack.json invalid: {ex.Message}", false);
        }

        if (OfficialPackTrustAnchor.ClaimsOfficialIdentity(packId, origin))
            return new ContentPackInstallResult(false, packId, version, null, "_official is read-only and cannot be installed/uninstalled or spoofed", false);
        if (!ContentPackPathPolicy.IsValidPackId(packId, out var packIdReason))
            return new ContentPackInstallResult(false, packId, null, null, packIdReason ?? "invalid packId", false);
        if (string.IsNullOrWhiteSpace(version))
            return new ContentPackInstallResult(false, packId, null, null, "pack version is required", false);

        var sourceValidation = ContentPackValidator.Validate(source, RootsFor(source));
        if (!sourceValidation.IsValid)
            return new ContentPackInstallResult(false, packId, version, null, $"source pack invalid: {sourceValidation.Issues[0].Format()}", false);

        string hash;
        bool wasUpdate;
        lock (_lifecycleLock)
        {
            Directory.CreateDirectory(_packsRoot);
            var stagingRoot = Path.Combine(_packsRoot, ".staging");
            var staging = Path.Combine(stagingRoot, $"{packId}-{Guid.NewGuid():N}");
            var target = ManagedPackDirectory(packId);
            var backupRoot = Path.Combine(_packsRoot, ".backups");
            var backup = Path.Combine(backupRoot, $"{packId}-{Guid.NewGuid():N}");
            wasUpdate = Directory.Exists(target);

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
                    BoundaryDiagnostics.Record(ex);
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
                            BoundaryDiagnostics.Record(rollbackEx);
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
                hash = FileSha256(Path.Combine(target, "pack.json"));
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

        RaiseStateChanged(ContentPackChangeReason.PackChanged);
        return new ContentPackInstallResult(true, packId, version, hash, null, wasUpdate);
    }

    /// <summary>卸载受管包（拒绝 _official）；删除受管包与所有角色上的对应授权，但保留本地稿文件（随后被评估为 Disabled）。</summary>
    public bool UninstallPack(string packId)
    {
        if (string.Equals(packId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase)
            || !ContentPackPathPolicy.IsValidPackId(packId, out _))
        {
            return false;
        }

        bool uninstalled;
        lock (_lifecycleLock)
        {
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
                RemoveAuthorizationAllCharactersLocked(packId);
                uninstalled = !Directory.Exists(target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                BoundaryDiagnostics.Record(ex);
                if (Directory.Exists(trash) && !Directory.Exists(target))
                    try { Directory.Move(trash, target); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return false;
            }
        }

        if (uninstalled)
            RaiseStateChanged(ContentPackChangeReason.PackChanged);
        return uninstalled;
    }

    /// <summary>列出受管包 id（跳过 _official、local 与隐藏/暂存/备份目录）。</summary>
    public IReadOnlyList<string> ListInstalledPacks()
    {
        if (!Directory.Exists(_packsRoot))
            return [];

        var result = new List<string>();
        foreach (var dir in Directory.EnumerateDirectories(_packsRoot))
        {
            var name = Path.GetFileName(dir);
            if (name.StartsWith('.')
                || string.Equals(name, LocalFolder, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (OfficialPackTrustAnchor.IsReparsePoint(dir))
                continue;

            var manifest = Path.Combine(dir, "pack.json");
            if (File.Exists(manifest) && !OfficialPackTrustAnchor.IsReparsePoint(manifest))
                result.Add(name);
        }

        return result.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>读取受管包当前版本与内容哈希（pack.json SHA-256）；无效或伪造官方身份返回 false。</summary>
    public bool TryGetInstalledPackInfo(string packId, out string version, out string contentHash, out string? error)
    {
        version = string.Empty;
        contentHash = string.Empty;
        error = null;
        if (string.Equals(packId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase)
            || !ContentPackPathPolicy.IsValidPackId(packId, out _))
        {
            error = "invalid or reserved packId";
            return false;
        }

        var dir = ManagedPackDirectory(packId);
        if (!Directory.Exists(dir) || OfficialPackTrustAnchor.IsReparsePoint(dir))
        {
            error = "pack not installed";
            return false;
        }

        var manifest = Path.Combine(dir, "pack.json");
        if (!File.Exists(manifest) || OfficialPackTrustAnchor.IsReparsePoint(manifest))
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

        if (OfficialPackTrustAnchor.ClaimsOfficialIdentity(validation.PackId, validation.Origin))
        {
            error = "spoofed official identity rejected";
            return false;
        }

        version = validation.Version ?? string.Empty;
        contentHash = FileSha256(manifest);
        return true;
    }

    /// <summary>为指定角色显式授权某包的一组角色（绑定 characterContentId + version + contentHash）；ContentId=0 时 fail-closed 返回 null。</summary>
    public ContentPackAuthorizationRecord? AuthorizePack(string packId, IEnumerable<string> roles, ulong characterContentId)
    {
        if (characterContentId == 0UL)
            return null;

        var roleList = roles
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(r => r, StringComparer.Ordinal)
            .ToArray();
        if (roleList.Length == 0)
            return null;

        string version;
        string contentHash;
        if (string.Equals(packId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
        {
            if (TrustedOfficialPackDirectory is not { } officialDir)
                return null;
            var manifest = Path.Combine(officialDir, "pack.json");
            contentHash = FileSha256(manifest);
            version = ReadVersion(manifest) ?? "1.0.0";
        }
        else if (!TryGetInstalledPackInfo(packId, out version, out contentHash, out _))
        {
            return null;
        }

        var record = new ContentPackAuthorizationRecord(packId, version, contentHash, roleList, characterContentId);
        lock (_lifecycleLock)
        {
            if (!TryLoadAuthorizationStoreLocked(out var store))
                return null;

            var charKey = FormatCharacterKey(characterContentId);
            if (!store.TryGetValue(charKey, out var list))
            {
                list = [];
                store[charKey] = list;
            }

            list.RemoveAll(r => string.Equals(r.PackId, packId, StringComparison.OrdinalIgnoreCase));
            list.Add(record);
            SaveAuthorizationStoreLocked(store);
        }

        RaiseStateChanged(ContentPackChangeReason.AuthorizationChanged);
        return record;
    }

    /// <summary>撤销指定角色对整个包的授权并持久化。</summary>
    public bool RevokePack(string packId, ulong characterContentId)
    {
        if (characterContentId == 0UL)
            return false;

        bool removed;
        lock (_lifecycleLock)
        {
            if (!TryLoadAuthorizationStoreLocked(out var store))
                return false;

            var charKey = FormatCharacterKey(characterContentId);
            if (!store.TryGetValue(charKey, out var list))
                return false;

            removed = list.RemoveAll(r => string.Equals(r.PackId, packId, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed)
            {
                if (list.Count == 0)
                    store.Remove(charKey);
                SaveAuthorizationStoreLocked(store);
            }
        }

        if (removed)
            RaiseStateChanged(ContentPackChangeReason.AuthorizationChanged);
        return removed;
    }

    /// <summary>撤销指定角色对某包的一个角色权限；剩余权限保留。</summary>
    public bool RevokeRole(string packId, string role, ulong characterContentId)
    {
        if (characterContentId == 0UL || string.IsNullOrWhiteSpace(role))
            return false;

        bool removed;
        lock (_lifecycleLock)
        {
            if (!TryLoadAuthorizationStoreLocked(out var store))
                return false;

            var charKey = FormatCharacterKey(characterContentId);
            if (!store.TryGetValue(charKey, out var list))
                return false;

            var record = list.FirstOrDefault(r => string.Equals(r.PackId, packId, StringComparison.OrdinalIgnoreCase));
            if (record is null || !record.Roles.Contains(role, StringComparer.Ordinal))
                return false;

            var remaining = record.Roles.Where(r => !string.Equals(r, role, StringComparison.Ordinal)).ToArray();
            list.Remove(record);
            if (remaining.Length > 0)
                list.Add(record with { Roles = remaining });
            else if (list.Count == 0)
                store.Remove(charKey);

            SaveAuthorizationStoreLocked(store);
            removed = true;
        }

        if (removed)
            RaiseStateChanged(ContentPackChangeReason.AuthorizationChanged);
        return removed;
    }

    /// <summary>取指定角色对某包/草稿的当前授权记录（ContentId=0 或损坏文件时 fail-closed 返回 null）。</summary>
    public ContentPackAuthorizationRecord? GetAuthorization(string packId, ulong characterContentId)
    {
        if (characterContentId == 0UL)
            return null;

        lock (_lifecycleLock)
        {
            if (!TryLoadAuthorizationStoreLocked(out var store))
                return null;

            return store.TryGetValue(FormatCharacterKey(characterContentId), out var list)
                ? list.FirstOrDefault(r => string.Equals(r.PackId, packId, StringComparison.OrdinalIgnoreCase))
                : null;
        }
    }

    /// <summary>读取指定角色的全部授权记录映射（packId/draftId -> record），用于构建运行时不可变快照。</summary>
    internal IReadOnlyDictionary<string, ContentPackAuthorizationRecord> GetAuthorizationsForCharacter(ulong characterContentId)
    {
        if (characterContentId == 0UL)
            return new Dictionary<string, ContentPackAuthorizationRecord>(StringComparer.OrdinalIgnoreCase);

        lock (_lifecycleLock)
        {
            if (!TryLoadAuthorizationStoreLocked(out var store))
                return new Dictionary<string, ContentPackAuthorizationRecord>(StringComparer.OrdinalIgnoreCase);

            if (!store.TryGetValue(FormatCharacterKey(characterContentId), out var list) || list.Count == 0)
                return new Dictionary<string, ContentPackAuthorizationRecord>(StringComparer.OrdinalIgnoreCase);

            var map = new Dictionary<string, ContentPackAuthorizationRecord>(list.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var rec in list)
                map[rec.PackId] = rec;
            return map;
        }
    }

    /// <summary>判断某包某角色权限在指定登录角色下当前是否已授权：绑定 version/contentHash 与 characterContentId。</summary>
    public bool IsRoleAuthorized(string packId, string role, ulong characterContentId)
    {
        if (string.Equals(packId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
            return TrustedOfficialPackDirectory is not null;

        if (characterContentId == 0UL)
            return false;

        var record = GetAuthorization(packId, characterContentId);
        if (record is null || !record.Roles.Contains(role, StringComparer.Ordinal))
            return false;

        if (!TryGetInstalledPackInfo(packId, out var version, out var hash, out _))
            return false;

        return string.Equals(record.Version, version, StringComparison.Ordinal)
               && string.Equals(record.ContentHash, hash, StringComparison.Ordinal);
    }

    /// <summary>
    /// 解析已授权受管包内容（仅供低频管理/测试使用；热路径须走 <see cref="IContentPackRuntime"/> 零分配快照）。
    /// 若 ≥2 个已授权受管包命中同一键且未指定 <paramref name="sourceId"/>，返回 <c>ambiguous-sources</c>（绝不按字母序暗中接管）。
    /// </summary>
    public bool TryResolveAuthorized(
        string dutyKey,
        string role,
        string? variant,
        ulong characterContentId,
        out ContentPackLifecycleResolution resolution,
        string? sourceId = null)
    {
        resolution = new ContentPackLifecycleResolution(false, dutyKey, role, variant, null, null, null, null, null, "unresolved");
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role))
            return false;

        if (TryResolveTemporaryOverride(dutyKey, role, variant, out resolution))
            return true;

        if (characterContentId == 0UL)
        {
            resolution = resolution with { Reason = "unauthorized" };
            return false;
        }

        string? denyReason = null;
        var authorizedMatches = new List<ContentPackLifecycleResolution>();
        foreach (var packId in ListInstalledPacks())
        {
            var packDir = ManagedPackDirectory(packId);
            var validation = ContentPackValidator.Validate(packDir, RootsFor(packDir));
            if (!validation.IsValid || OfficialPackTrustAnchor.ClaimsOfficialIdentity(validation.PackId, validation.Origin))
            {
                denyReason ??= "pack-invalid";
                continue;
            }

            if (!string.IsNullOrWhiteSpace(sourceId)
                && !string.Equals(validation.SourceId, sourceId, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(packId, sourceId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var match = validation.Entries.FirstOrDefault(e =>
                string.Equals(e.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase)
                && string.Equals(e.Role, role, StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrWhiteSpace(variant) || string.Equals(e.Variant, variant, StringComparison.OrdinalIgnoreCase)));
            if (match is null)
                continue;

            if (!IsRoleAuthorized(packId, role, characterContentId))
            {
                denyReason = "unauthorized";
                continue;
            }

            if (match.RootAlias != "bundle")
            {
                denyReason = "root-not-configured";
                continue;
            }

            if (!ContentPackPathPolicy.TryResolveWithinRoot(packDir, match.Path, out var fullPath, out var pathCode, out _))
            {
                denyReason = pathCode;
                continue;
            }

            if (match.Role == ContentPackRoles.EncounterScript)
            {
                if (!Directory.Exists(fullPath) || match.Files.Count == 0)
                {
                    denyReason = "FILE_NOT_FOUND";
                    continue;
                }

                var filesValid = true;
                foreach (var f in match.Files)
                {
                    if (!ContentPackPathPolicy.TryResolveWithinRoot(packDir, f.Path, out var fFull, out var fCode, out _)
                        || !File.Exists(fFull)
                        || !string.Equals(ContentPackPathPolicy.Sha256File(fFull), f.Sha256, StringComparison.Ordinal))
                    {
                        denyReason = !File.Exists(fFull) ? "FILE_NOT_FOUND" : (string.IsNullOrEmpty(fCode) ? "hash-mismatch" : fCode);
                        filesValid = false;
                        break;
                    }
                }

                if (!filesValid || !string.Equals(ContentPackPathPolicy.ComputeScriptGroupHash(match.Files), match.Sha256, StringComparison.Ordinal))
                {
                    denyReason ??= "hash-mismatch";
                    continue;
                }
            }
            else
            {
                if (!File.Exists(fullPath))
                {
                    denyReason = "FILE_NOT_FOUND";
                    continue;
                }

                if (!string.Equals(ContentPackPathPolicy.Sha256File(fullPath), match.Sha256, StringComparison.Ordinal))
                {
                    denyReason = "hash-mismatch";
                    continue;
                }
            }

            authorizedMatches.Add(new ContentPackLifecycleResolution(
                true, match.DutyKey, match.Role, match.Variant, match.PackId, match.SourceId, match.RootAlias, match.Path, fullPath, null));
        }

        if (authorizedMatches.Count == 1)
        {
            resolution = authorizedMatches[0];
            return true;
        }

        if (authorizedMatches.Count > 1)
        {
            resolution = resolution with { Reason = "ambiguous-sources" };
            return false;
        }

        resolution = resolution with { Reason = denyReason ?? "not-found" };
        return false;
    }

    /// <summary>尝试解析会话内临时回放覆写。</summary>
    public bool TryResolveTemporaryOverride(
        string dutyKey,
        string role,
        string? variant,
        out ContentPackLifecycleResolution resolution)
    {
        resolution = new ContentPackLifecycleResolution(false, dutyKey, role, variant, null, null, null, null, null, "not-found");
        var tempKey = $"{dutyKey}\u0000{role}\u0000{variant ?? "*"}";
        lock (_lifecycleLock)
        {
            if (_temporaryOverrides.TryGetValue(tempKey, out var overlay) && File.Exists(overlay.AbsolutePath))
            {
                resolution = new ContentPackLifecycleResolution(
                    true, dutyKey, role, variant, null, "replay-override", overlay.RootAlias, overlay.RelativePath, overlay.AbsolutePath, null);
                return true;
            }
        }

        return false;
    }

    /// <summary>列出当前会话全部临时回放覆写快照。</summary>
    public IReadOnlyList<ContentPackTemporaryOverride> ListTemporaryOverrides()
    {
        lock (_lifecycleLock)
            return _temporaryOverrides.Values.ToArray();
    }

    /// <summary>为指定角色授权本地稿（绑定 characterContentId + 本地稿内容哈希）；未授权本地稿不生效。</summary>
    public ContentPackAuthorizationRecord? AuthorizeDraft(string draftId, IEnumerable<string> roles, ulong characterContentId)
    {
        if (characterContentId == 0UL)
            return null;

        var record = LoadDraftRecord(draftId);
        if (record is null)
            return null;

        var roleList = roles
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(r => r, StringComparer.Ordinal)
            .ToArray();
        if (roleList.Length == 0)
            return null;

        var authorization = new ContentPackAuthorizationRecord(draftId, "draft", DraftContentHash(record), roleList, characterContentId);
        lock (_lifecycleLock)
        {
            if (!TryLoadAuthorizationStoreLocked(out var store))
                return null;

            var charKey = FormatCharacterKey(characterContentId);
            if (!store.TryGetValue(charKey, out var list))
            {
                list = [];
                store[charKey] = list;
            }

            list.RemoveAll(r => string.Equals(r.PackId, draftId, StringComparison.OrdinalIgnoreCase));
            list.Add(authorization);
            SaveAuthorizationStoreLocked(store);
        }

        RaiseStateChanged(ContentPackChangeReason.AuthorizationChanged);
        return authorization;
    }

    /// <summary>判断本地稿某角色权限在指定登录角色下当前是否已授权且基包绑定仍有效。</summary>
    public bool IsDraftRoleAuthorized(string draftId, string role, ulong characterContentId)
    {
        if (characterContentId == 0UL)
            return false;

        var state = GetDraftState(draftId);
        if (state is null || state.Status != ContentPackDraftStatus.Active)
            return false;

        var record = LoadDraftRecord(draftId);
        if (record is null)
            return false;

        var authorization = GetAuthorization(draftId, characterContentId);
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

        ContentPackDraftState? result;
        lock (_lifecycleLock)
        {
            var existing = LoadDraftRecord(draftId);
            if (existing is not null
                && (!string.Equals(existing.BasePackId, basePackId, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(existing.BaseHash, baseHash, StringComparison.Ordinal)))
            {
                return null; // 已禁用/冲突的本地稿必须显式 rebase，禁止静默改绑新基包。
            }

            var files = existing?.Files.ToList() ?? [];
            files.RemoveAll(f => string.Equals(f.Root, rootAlias, StringComparison.Ordinal) && string.Equals(f.Path, relativePath, StringComparison.Ordinal));
            var draftFilesRoot = Path.Combine(LocalDraftsRoot, draftId, "files", rootAlias);
            try
            {
                Directory.CreateDirectory(draftFilesRoot);
                if (!ContentPackPathPolicy.TryResolveWithinRoot(draftFilesRoot, relativePath, out var targetFile, out _, out _))
                    return null;

                Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
                File.WriteAllText(targetFile, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                files.Add(new ContentPackDraftFile(rootAlias, relativePath, ContentPackPathPolicy.Sha256File(targetFile)));
                var record = new ContentPackDraftRecord(
                    draftId,
                    basePackId,
                    baseVersion,
                    baseHash,
                    files.OrderBy(f => f.Root, StringComparer.Ordinal).ThenBy(f => f.Path, StringComparer.Ordinal).ToArray());
                WriteDraftRecord(record);
                result = GetDraftState(draftId);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                BoundaryDiagnostics.Record(ex);
                return null;
            }
        }

        if (result is not null)
            RaiseStateChanged(ContentPackChangeReason.DraftChanged);
        return result;
    }

    /// <summary>
    /// 显式将本地稿重新绑定（rebase）到其基包的当前版本/哈希：
    /// 校验草稿内全部文件在当前基包中依然存在，更新 baseVersion/baseHash，
    /// 并<strong>清除所有角色上的旧草稿授权</strong>（强制重新授权，绝不绕过 B6）。
    /// </summary>
    public ContentPackDraftState? RebaseLocalDraft(string draftId, ulong characterContentId = 0UL)
    {
        _ = characterContentId;
        if (!ContentPackPathPolicy.IsValidPackId(draftId, out _))
            return null;

        ContentPackDraftState? state;
        lock (_lifecycleLock)
        {
            var existing = LoadDraftRecord(draftId);
            if (existing is null)
                return null;

            if (!TryGetBasePackInfo(existing.BasePackId, out var currentVersion, out var currentHash, out var baseDir))
                return null;

            foreach (var file in existing.Files)
            {
                if (!ContentPackRoots.IsAllowedAlias(file.Root)
                    || !ContentPackPathPolicy.TryValidateRelativePath(file.Path, out _, out _)
                    || !BasePackContainsFile(baseDir, file.Root, file.Path))
                {
                    return null;
                }
            }

            try
            {
                var updated = existing with
                {
                    BaseVersion = currentVersion,
                    BaseHash = currentHash,
                };
                WriteDraftRecord(updated);
                // 无论 rebase 来自哪个角色，必须清空该草稿在所有角色上的旧授权。
                RemoveAuthorizationAllCharactersLocked(draftId);
                state = GetDraftState(draftId);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                BoundaryDiagnostics.Record(ex);
                return null;
            }
        }

        if (state is not null)
            RaiseStateChanged(ContentPackChangeReason.DraftChanged);
        return state;
    }

    /// <summary>删除指定本地稿目录并清除所有角色上对该草稿的授权；拒绝越界或符号链接路径。</summary>
    public bool DeleteLocalDraft(string draftId)
    {
        if (!ContentPackPathPolicy.IsValidPackId(draftId, out _))
            return false;

        bool deleted;
        lock (_lifecycleLock)
        {
            if (!ContentPackPathPolicy.TryResolveWithinRoot(LocalDraftsRoot, draftId, out var target, out _, out _))
                return false;
            if (!Directory.Exists(target) || OfficialPackTrustAnchor.IsReparsePoint(target))
                return false;

            var trashRoot = Path.Combine(_packsRoot, ".trash");
            var trash = Path.Combine(trashRoot, $"draft-{draftId}-{Guid.NewGuid():N}");
            try
            {
                Directory.CreateDirectory(trashRoot);
                Directory.Move(target, trash);
                TryDelete(trash);
                RemoveAuthorizationAllCharactersLocked(draftId);
                deleted = !Directory.Exists(target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                BoundaryDiagnostics.Record(ex);
                if (Directory.Exists(trash) && !Directory.Exists(target))
                    try { Directory.Move(trash, target); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return false;
            }
        }

        if (deleted)
            RaiseStateChanged(ContentPackChangeReason.DraftChanged);
        return deleted;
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
            var name = Path.GetFileName(dir);
            if (name.StartsWith('.') || OfficialPackTrustAnchor.IsReparsePoint(dir))
                continue;
            var state = GetDraftState(name);
            if (state is not null)
                result.Add(state);
        }

        return result;
    }

    /// <summary>解析指定角色下已授权且仍 Active 的本地稿文件（执行逐段重解析点检查）；未授权/基包冲突禁用时返回 false。</summary>
    public bool TryResolveDraftFile(
        string draftId,
        string role,
        string? rootAlias,
        string? relativePath,
        ulong characterContentId,
        out string? fullPath,
        out string? reason)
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

        if (!IsDraftRoleAuthorized(draftId, role, characterContentId))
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

        var draftFilesRoot = Path.Combine(LocalDraftsRoot, draftId, "files", file.Root);
        if (!ContentPackPathPolicy.TryResolveWithinRoot(draftFilesRoot, file.Path, out var candidate, out var pathCode, out _))
        {
            reason = pathCode;
            return false;
        }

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

    /// <summary>计算当前本地稿内容哈希（供快照构建校验）。</summary>
    internal string? ComputeDraftContentHash(string draftId)
    {
        var record = LoadDraftRecord(draftId);
        return record is null ? null : DraftContentHash(record);
    }

    /// <summary>设置临时回放覆写（仅当前服务实例/会话内存+临时目录，不写入包或本地稿，重启不可见）。</summary>
    public bool SetTemporaryReplayOverride(string dutyKey, string role, string? variant, string rootAlias, string relativePath, string content)
    {
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role))
            return false;
        if (!ContentPackRoots.IsAllowedAlias(rootAlias) || !ContentPackPathPolicy.TryValidateRelativePath(relativePath, out _, out _))
            return false;

        lock (_lifecycleLock)
        {
            try
            {
                var rootDir = Path.Combine(_temporaryOverlayRoot, rootAlias);
                Directory.CreateDirectory(rootDir);
                if (!ContentPackPathPolicy.TryResolveWithinRoot(rootDir, relativePath, out var full, out _, out _))
                    return false;

                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                _temporaryOverrides[$"{dutyKey}\u0000{role}\u0000{variant ?? "*"}"] = new ContentPackTemporaryOverride(
                    dutyKey, role, variant, rootAlias, relativePath, full);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                BoundaryDiagnostics.Record(ex);
                return false;
            }
        }

        RaiseStateChanged(ContentPackChangeReason.ReplayOverrideChanged);
        return true;
    }

    /// <summary>清除当前会话全部临时回放覆写并删除临时文件。</summary>
    public void ClearTemporaryReplayOverrides()
    {
        bool hadAny;
        lock (_lifecycleLock)
        {
            hadAny = _temporaryOverrides.Count > 0;
            _temporaryOverrides.Clear();
            TryDelete(_temporaryOverlayRoot);
        }

        if (hadAny)
            RaiseStateChanged(ContentPackChangeReason.ReplayOverrideChanged);
    }

    /// <summary>清理超过保留期的 <c>.staging</c>、<c>.trash</c> 与 <c>.backups</c> 目录；活跃包缺失时保留对应备份。</summary>
    [SuppressMessage("AEAssist4", "AEAS0008",
        Justification = "Stale staging/backup pruning evaluates folder age on a maintenance path outside combat frames.")]
    public void PruneStaleFolders(int maxAgeMinutes = 60) =>
        PruneStaleFoldersBefore(DateTime.UtcNow.AddMinutes(-Math.Max(1, maxAgeMinutes)));

    internal void PruneStaleFoldersBefore(DateTime cutoffUtc)
    {
        if (!Directory.Exists(_packsRoot))
            return;

        lock (_lifecycleLock)
        {
            PruneStaleSubdirectories(Path.Combine(_packsRoot, ".staging"), cutoffUtc, checkActivePack: false);
            PruneStaleSubdirectories(Path.Combine(_packsRoot, ".trash"), cutoffUtc, checkActivePack: false);
            PruneStaleSubdirectories(Path.Combine(_packsRoot, ".backups"), cutoffUtc, checkActivePack: true);
        }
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
                    BoundaryDiagnostics.Record(ex);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lifecycleLock)
        {
            _temporaryOverrides.Clear();
            TryDelete(_temporaryOverlayRoot);
        }
    }

    private void RaiseStateChanged(ContentPackChangeReason reason) => StateChanged?.Invoke(reason);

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
            BoundaryDiagnostics.Record(ex);
            return null;
        }
    }

    private bool TryGetBasePackInfo(string basePackId, out string version, out string baseHash, out string baseDir)
    {
        version = string.Empty;
        baseHash = string.Empty;
        baseDir = string.Empty;
        if (string.Equals(basePackId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
        {
            if (TrustedOfficialPackDirectory is not { } officialDir)
                return false;
            var manifest = Path.Combine(officialDir, "pack.json");
            baseDir = officialDir;
            version = ReadVersion(manifest) ?? "1.0.0";
            baseHash = FileSha256(manifest);
            return true;
        }

        if (!TryGetInstalledPackInfo(basePackId, out version, out baseHash, out _))
            return false;
        baseDir = ManagedPackDirectory(basePackId);
        return true;
    }

    internal static bool BasePackContainsFile(string baseDir, string rootAlias, string relativePath)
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
            BoundaryDiagnostics.Record(ex);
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
        if (!ContentPackPathPolicy.IsValidPackId(draftId, out _))
            return null;

        var draftDir = Path.Combine(LocalDraftsRoot, draftId);
        if (!Directory.Exists(draftDir) || OfficialPackTrustAnchor.IsReparsePoint(draftDir))
            return null;

        var path = Path.Combine(draftDir, "draft.json");
        if (!File.Exists(path) || OfficialPackTrustAnchor.IsReparsePoint(path))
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
            BoundaryDiagnostics.Record(ex);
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

    // 读取 schemaVersion=2 按 cid:{contentId:x16} 隔离的授权存储：
    // - 文件不存在：合法空表（return true）
    // - v1 旧文件：不自动迁移给所有角色（fail-closed 当空表读取，等待重新显式按角色授权）
    // - 损坏 JSON：备份到 .corrupt-<guid>.bak 并 fail-closed（return false），防止写入路径用空表覆盖磁盘
    // - IO/权限错误：return false，防止写入路径覆盖既有授权
    private bool TryLoadAuthorizationStoreLocked(out Dictionary<string, List<ContentPackAuthorizationRecord>> store)
    {
        store = new Dictionary<string, List<ContentPackAuthorizationRecord>>(StringComparer.OrdinalIgnoreCase);
        var file = Path.Combine(_packsRoot, AuthorizationsFileName);
        if (!File.Exists(file))
            return true;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                BackupCorruptAuthorizationsFile(file);
                return false;
            }

            var schemaVersion = root.TryGetProperty("schemaVersion", out var sv) && sv.ValueKind == JsonValueKind.Number && sv.TryGetInt32(out var parsedSv)
                ? parsedSv
                : 0;
            if (schemaVersion == 1)
            {
                // 安全原则：绝不把旧版 v1 全局授权自动迁移给所有角色；保持为空直到各角色显式重新授权。
                return true;
            }

            if (schemaVersion != AuthorizationSchemaVersion
                || !root.TryGetProperty("characters", out var charsElement)
                || charsElement.ValueKind != JsonValueKind.Object)
            {
                BackupCorruptAuthorizationsFile(file);
                return false;
            }

            foreach (var prop in charsElement.EnumerateObject())
            {
                if (!TryParseCharacterKey(prop.Name, out var cid) || cid == 0UL || prop.Value.ValueKind != JsonValueKind.Array)
                    continue;

                var list = new List<ContentPackAuthorizationRecord>();
                foreach (var item in prop.Value.EnumerateArray())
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
                        {
                            if (role.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(role.GetString()))
                                roles.Add(role.GetString()!);
                        }
                    }

                    list.Add(new ContentPackAuthorizationRecord(
                        packId,
                        item.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty,
                        item.TryGetProperty("contentHash", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() ?? string.Empty : string.Empty,
                        roles,
                        cid));
                }

                if (list.Count > 0)
                    store[prop.Name] = list;
            }

            return true;
        }
        catch (JsonException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            BackupCorruptAuthorizationsFile(file);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
            return false;
        }
    }

    private void BackupCorruptAuthorizationsFile(string file)
    {
        if (string.Equals(_lastCorruptAuthPathBackedUp, file, StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            var backup = $"{file}.corrupt-{Guid.NewGuid():N}.bak";
            File.Copy(file, backup, overwrite: false);
            _lastCorruptAuthPathBackedUp = file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
        }
    }

    private void SaveAuthorizationStoreLocked(Dictionary<string, List<ContentPackAuthorizationRecord>> store)
    {
        Directory.CreateDirectory(_packsRoot);
        var charsObj = new JsonObject();
        foreach (var pair in store.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (pair.Value.Count == 0)
                continue;

            var array = new JsonArray(pair.Value
                .OrderBy(r => r.PackId, StringComparer.OrdinalIgnoreCase)
                .Select(r => (JsonNode)new JsonObject
                {
                    ["packId"] = r.PackId,
                    ["version"] = r.Version,
                    ["contentHash"] = r.ContentHash,
                    ["roles"] = new JsonArray(r.Roles.Select(role => (JsonNode)JsonValue.Create(role)!).ToArray()),
                }).ToArray());
            charsObj[pair.Key] = array;
        }

        var json = new JsonObject
        {
            ["schemaVersion"] = AuthorizationSchemaVersion,
            ["characters"] = charsObj,
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
        WriteTextAtomic(Path.Combine(_packsRoot, AuthorizationsFileName), json);
        _lastCorruptAuthPathBackedUp = null;
    }

    private void RemoveAuthorizationAllCharactersLocked(string packOrDraftId)
    {
        if (!TryLoadAuthorizationStoreLocked(out var store))
            return;

        var changed = false;
        var emptyKeys = new List<string>();
        foreach (var pair in store)
        {
            if (pair.Value.RemoveAll(r => string.Equals(r.PackId, packOrDraftId, StringComparison.OrdinalIgnoreCase)) > 0)
            {
                changed = true;
                if (pair.Value.Count == 0)
                    emptyKeys.Add(pair.Key);
            }
        }

        foreach (var k in emptyKeys)
            store.Remove(k);

        if (changed)
            SaveAuthorizationStoreLocked(store);
    }

    private static bool TryParseCharacterKey(string key, out ulong contentId)
    {
        contentId = 0UL;
        if (key.Length != 20 || !key.StartsWith("cid:", StringComparison.Ordinal))
            return false;

        return ulong.TryParse(key.AsSpan(4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out contentId);
    }

    private static ContentPackRoots RootsFor(string packDir) => new(packDir);

    private static string FileSha256(string path) => ContentPackPathPolicy.Sha256File(path);

    private static void CopyTree(string source, string destination)
    {
        if (OfficialPackTrustAnchor.IsReparsePoint(source))
            throw new IOException("Source directory is a symlink or reparse point.");

        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, directory);
            if (relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(s => s.StartsWith('.')))
                continue;
            if (OfficialPackTrustAnchor.IsReparsePoint(directory))
                throw new IOException($"Symlink or reparse point directory rejected during staging: '{relative}'.");
            Directory.CreateDirectory(Path.Combine(destination, relative));
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(s => s.StartsWith('.')))
                continue;
            if (OfficialPackTrustAnchor.IsReparsePoint(file))
                throw new IOException($"Symlink or reparse point file rejected during staging: '{relative}'.");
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
            BoundaryDiagnostics.Record(ex);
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
