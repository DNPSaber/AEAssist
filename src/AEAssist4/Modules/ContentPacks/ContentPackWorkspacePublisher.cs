using AEAssist4.Framework.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AEAssist4.ContentPacks;

/// <summary>工作区发布到本地稿的结果。</summary>
public sealed record ContentPackDraftPublishResult(
    bool Succeeded,
    string DraftId,
    string BasePackId,
    string? BaseVersion,
    string? BaseHash,
    string? DraftDirectory,
    string? Error,
    ContentPackDraftState? DraftState = null);

/// <summary>工作区导出为受管内容包（目录或 .zip）的结果。</summary>
public sealed record ContentPackExportResult(
    bool Succeeded,
    string PackId,
    string Version,
    string? OutputPath,
    int EntryCount,
    string? PackHash,
    IReadOnlyList<string> ValidationErrors,
    string? Error);

/// <summary>
/// Studio 工作区发布与导出服务（宿主共享核心，面向 Pack v2 三层索引结构）：
/// 1. <see cref="PublishWorkspaceToDraft"/> 将工作区文件发布为合法的 <c>Packs/local/&lt;draftId&gt;/draft.json</c>
///    并绑定当前基包版本与哈希（不修改 <c>_official</c>，不自动授权）。
/// 2. <see cref="ExportWorkspaceToPackBundle"/> 从工作区暂存纯净 Pack v2 bundle 目录
///    （<c>global/</c>、<c>duties/&lt;dutyKey&gt;/</c>、<c>index/duties/</c>、<c>index/timeline/</c>），
///    排除 <c>.bak.*</c>、临时文件、录制样本与隐藏文件，生成字节确定的 L0/L1/L2 Merkle 索引
///    （无旧 <c>jobScript</c> 角色，折叠进 <c>jobAxis.files[]</c>），经 <see cref="ContentPackValidator.Validate"/> 全量校验后输出目录或 <c>.zip</c>。
/// </summary>
public static partial class ContentPackWorkspacePublisher
{
    private const string DraftSchemaNote = "Draft requires explicit per-character authorization in Host UI before activation.";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly DateTimeOffset DeterministicZipTimestamp = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly Regex PhaseCallRegex = CreatePhaseCallRegex();
    private static readonly Regex ScriptStepCaseRegex = CreateScriptStepCaseRegex();

    /// <summary>
    /// 校验并将一组工作区文件发布为受管本地稿 <c>Packs/local/&lt;draftId&gt;/{draft.json, files/bundle/...}</c>。
    /// 始终绑定基包当前版本与哈希，绝不改写 <c>_official</c>，绝不自动写入授权。
    /// 若目标草稿已存在且绑定的基包 id 或哈希与当前不同，则拒绝静默重绑。
    /// </summary>
    public static ContentPackDraftPublishResult PublishWorkspaceToDraft(
        ContentPackLifecycleService lifecycle,
        string basePackId,
        string draftId,
        IReadOnlyList<(string RootAlias, string RelativePath, string Content)> files)
    {
        ArgumentNullException.ThrowIfNull(lifecycle);

        if (string.IsNullOrWhiteSpace(basePackId))
            return FailDraft(draftId, basePackId, "basePackId is required.");

        if (!TryValidateWritablePackOrDraftId(draftId, "draftId", out var idError))
            return FailDraft(draftId, basePackId, idError);

        if (files is null || files.Count == 0)
            return FailDraft(draftId, basePackId, "At least one file is required to publish a draft.");

        // 校验全部输入项的根别名与相对路径，防止部分落盘。
        var normalizedFiles = new List<(string RootAlias, string RelativePath, string Content)>(files.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (rootAlias, relativePath, content) in files)
        {
            if (!ContentPackRoots.IsAllowedAlias(rootAlias))
                return FailDraft(draftId, basePackId, $"Invalid root alias '{rootAlias}'; only 'bundle' is allowed.");

            if (!ContentPackPathPolicy.TryValidateRelativePath(relativePath, out var pathCode, out var pathMsg))
                return FailDraft(draftId, basePackId, $"Invalid relative path '{relativePath}': {pathCode}: {pathMsg}");

            if (content is null)
                return FailDraft(draftId, basePackId, $"Content cannot be null for '{relativePath}'.");

            var dedupKey = $"{rootAlias}\0{relativePath}";
            if (!seen.Add(dedupKey))
                return FailDraft(draftId, basePackId, $"Duplicate draft file entry '{rootAlias}:{relativePath}'.");

            normalizedFiles.Add((rootAlias, relativePath, content));
        }

        if (!TryResolveBasePackInfo(lifecycle, basePackId, out var baseVersion, out var baseHash, out var baseError))
            return FailDraft(draftId, basePackId, baseError ?? $"Base pack '{basePackId}' is unavailable.");

        var draftDir = Path.Combine(lifecycle.LocalDraftsRoot, draftId);
        var draftManifestPath = Path.Combine(draftDir, "draft.json");

        // 禁止静默重绑：若草稿已存在且绑定的基包 id/version/hash 已变更，必须先显式 rebase。
        if (File.Exists(draftManifestPath) && !OfficialPackTrustAnchor.IsReparsePoint(draftManifestPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(draftManifestPath, Utf8NoBom));
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    var existingBaseId = GetString(root, "basePackId");
                    var existingBaseHash = GetString(root, "baseHash");
                    if (!string.Equals(existingBaseId, basePackId, StringComparison.OrdinalIgnoreCase)
                        || !string.Equals(existingBaseHash, baseHash, StringComparison.Ordinal))
                    {
                        return new ContentPackDraftPublishResult(
                            false,
                            draftId,
                            basePackId,
                            baseVersion,
                            baseHash,
                            draftDir,
                            $"Draft '{draftId}' is bound to '{existingBaseId}' ({existingBaseHash}); explicit rebase is required.");
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                return FailDraft(draftId, basePackId, $"Existing draft.json cannot be read: {ex.Message}");
            }
        }

        // 先在同级暂存目录写齐并校验路径/哈希，再整组原子切换至 Packs/local/<draftId>/（清除过期旧文件，失败自动回滚）。
        var draftParentDir = lifecycle.LocalDraftsRoot;
        Directory.CreateDirectory(draftParentDir);
        var stageDir = Path.Combine(draftParentDir, $".staging-{draftId}-{Guid.NewGuid():N}");
        var backupDir = Path.Combine(draftParentDir, $".backup-{draftId}-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(stageDir);
            var draftFiles = new List<ContentPackDraftFile>(normalizedFiles.Count);
            foreach (var (rootAlias, relativePath, content) in normalizedFiles)
            {
                var stageRoot = Path.Combine(stageDir, "files", rootAlias);
                if (!ContentPackPathPolicy.TryResolveWithinRoot(stageRoot, relativePath, out var stageFile, out var code, out var msg))
                    return FailDraft(draftId, basePackId, $"{code}: {msg}");

                var parent = Path.GetDirectoryName(stageFile);
                if (!string.IsNullOrEmpty(parent))
                    Directory.CreateDirectory(parent);

                var normalizedContent = NormalizeLf(content);
                File.WriteAllText(stageFile, normalizedContent, Utf8NoBom);
                draftFiles.Add(new ContentPackDraftFile(rootAlias, relativePath, ContentPackPathPolicy.Sha256File(stageFile)));
            }

            var orderedFiles = draftFiles
                .OrderBy(static f => f.Root, StringComparer.Ordinal)
                .ThenBy(static f => f.Path, StringComparer.Ordinal)
                .ToArray();

            var draftJson = BuildDraftJson(draftId, basePackId, baseVersion, baseHash, orderedFiles);
            WriteTextAtomic(Path.Combine(stageDir, "draft.json"), draftJson);

            // 整组原子提交至 Packs/local/<draftId>/（绝不触碰 authorizations.json 或 _official）。
            if (Directory.Exists(draftDir) && OfficialPackTrustAnchor.IsReparsePoint(draftDir))
                return FailDraft(draftId, basePackId, $"Draft directory '{draftDir}' cannot be a reparse point.");

            var hadExisting = Directory.Exists(draftDir);
            if (hadExisting)
                Directory.Move(draftDir, backupDir);

            try
            {
                Directory.Move(stageDir, draftDir);
            }
            catch
            {
                if (hadExisting && Directory.Exists(backupDir) && !Directory.Exists(draftDir))
                {
                    try { Directory.Move(backupDir, draftDir); }
                    catch (IOException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
                    catch (UnauthorizedAccessException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
                }
                throw;
            }

            if (hadExisting)
                TryDeleteDirectory(backupDir);

            var state = lifecycle.GetDraftState(draftId);
            if (state is null || state.Status != ContentPackDraftStatus.Active)
            {
                return new ContentPackDraftPublishResult(
                    false,
                    draftId,
                    basePackId,
                    baseVersion,
                    baseHash,
                    draftDir,
                    $"Published draft '{draftId}' is not active: {state?.Reason ?? "unknown"}.",
                    state);
            }

            _ = DraftSchemaNote;
            return new ContentPackDraftPublishResult(
                true,
                draftId,
                basePackId,
                baseVersion,
                baseHash,
                draftDir,
                null,
                state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return FailDraft(draftId, basePackId, ex.Message);
        }
        finally
        {
            TryDeleteDirectory(stageDir);
        }
    }

    /// <summary>
    /// 从工作区源目录导出一个纯净且通过 <see cref="ContentPackValidator.Validate"/> 校验的 Pack v2 受管内容包（目录或 <c>.zip</c>）。
    /// 拒绝 <c>_official</c> 与 <c>local</c> 包 id；自动排除 <c>.bak.*</c>、临时文件、录制样本及隐藏文件；
    /// 生成字节确定的 L0 <c>pack.json</c>、L1 <c>index/duties/</c> 与 L2 <c>index/timeline/</c>
    /// （固定字段顺序、2 空格缩进、LF、UTF-8 无 BOM、序数排序）。
    /// </summary>
    public static ContentPackExportResult ExportWorkspaceToPackBundle(
        string workspaceSourceDir,
        string packId,
        string version,
        string sourceId,
        string? displayName,
        string outputTargetDirOrZip,
        bool exportAsZip)
    {
        if (!TryValidateWritablePackOrDraftId(packId, "packId", out var packIdError))
            return FailExport(packId, version, packIdError);

        if (string.IsNullOrWhiteSpace(version))
            return FailExport(packId, version, "version is required.");

        if (string.IsNullOrWhiteSpace(sourceId))
            return FailExport(packId, version, "sourceId is required.");

        if (string.IsNullOrWhiteSpace(workspaceSourceDir) || !Directory.Exists(workspaceSourceDir))
            return FailExport(packId, version, $"Workspace source directory not found: '{workspaceSourceDir}'.");

        if (string.IsNullOrWhiteSpace(outputTargetDirOrZip))
            return FailExport(packId, version, "outputTargetDirOrZip is required.");

        var fullSource = Path.GetFullPath(workspaceSourceDir);
        var fullOutput = Path.GetFullPath(outputTargetDirOrZip);
        if (OfficialPackTrustAnchor.IsReparsePoint(fullSource))
            return FailExport(packId, version, "Workspace source directory cannot be a symlink or reparse point.");

        var trimmedPackId = packId.Trim();
        var trimmedVersion = version.Trim();
        var trimmedSourceId = sourceId.Trim();
        var trimmedDisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();

        var stageDir = Path.Combine(Path.GetTempPath(), $"ae4-pack-export-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(stageDir);

            // 仅复制纯净的 global/ 与 duties/ 正文，排除备份、临时、录制样本、隐藏文件与 overworld/。
            CopyBundleSubtreeIfExists(fullSource, stageDir, "global");
            CopyBundleSubtreeIfExists(fullSource, stageDir, "duties");

            var entries = BuildExportEntries(stageDir, trimmedSourceId, out var indexErrors);
            if (indexErrors.Count > 0)
            {
                return new ContentPackExportResult(
                    false,
                    trimmedPackId,
                    trimmedVersion,
                    null,
                    entries.Count,
                    null,
                    indexErrors,
                    indexErrors[0]);
            }

            WritePackV2Indexes(stageDir, trimmedPackId, trimmedSourceId, trimmedVersion, trimmedDisplayName, entries);

            var validation = ContentPackValidator.Validate(stageDir, new ContentPackRoots(stageDir), expectedSourceId: trimmedSourceId);
            if (!validation.IsValid)
            {
                var errors = validation.Issues.Select(static i => i.Format()).ToArray();
                return new ContentPackExportResult(
                    false,
                    trimmedPackId,
                    trimmedVersion,
                    null,
                    entries.Count,
                    null,
                    errors,
                    errors[0]);
            }

            var packHash = ContentPackPathPolicy.Sha256File(Path.Combine(stageDir, "pack.json"));

            if (exportAsZip)
            {
                var outParent = Path.GetDirectoryName(fullOutput);
                if (!string.IsNullOrEmpty(outParent))
                    Directory.CreateDirectory(outParent);

                var tempZip = $"{fullOutput}.{Guid.NewGuid():N}.tmp";
                try
                {
                    CreateDeterministicZip(stageDir, tempZip);
                    File.Move(tempZip, fullOutput, overwrite: true);
                }
                finally
                {
                    TryDeleteFile(tempZip);
                }
            }
            else
            {
                var outParent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(fullOutput));
                if (!string.IsNullOrEmpty(outParent))
                    Directory.CreateDirectory(outParent);

                var backupDir = $"{Path.TrimEndingDirectorySeparator(fullOutput)}.bak.{Guid.NewGuid():N}";
                var hadExisting = Directory.Exists(fullOutput);
                if (hadExisting)
                    Directory.Move(fullOutput, backupDir);

                try
                {
                    Directory.Move(stageDir, fullOutput);
                }
                catch
                {
                    if (hadExisting && Directory.Exists(backupDir) && !Directory.Exists(fullOutput))
                    {
                        try { Directory.Move(backupDir, fullOutput); }
                        catch (IOException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
                        catch (UnauthorizedAccessException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
                    }
                    throw;
                }

                if (hadExisting)
                    TryDeleteDirectory(backupDir);
            }

            return new ContentPackExportResult(
                true,
                trimmedPackId,
                trimmedVersion,
                fullOutput,
                entries.Count,
                packHash,
                [],
                null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return FailExport(trimmedPackId, trimmedVersion, ex.Message);
        }
        finally
        {
            TryDeleteDirectory(stageDir);
        }
    }

    /// <summary>判断文件或目录名是否属于应排除的备份/临时/隐藏/草稿辅助文件。</summary>
    public static bool IsExcludedWorkspaceArtifact(string pathOrName)
    {
        var name = Path.GetFileName(pathOrName);
        if (string.IsNullOrEmpty(name))
            return true;

        if (name.StartsWith('.'))
            return true;

        if (name.Contains(".bak.", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".swp", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".swo", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith('~')
            || name.EndsWith(".recording.json", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "recording.json", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(name, "draft.json", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "authorizations.json", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "pack.json", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    /// <summary>校验可写用户包 id 或草稿 id（同时拒绝 <c>_official</c> 与 <c>local</c> 等保留名）。</summary>
    public static bool TryValidateWritablePackOrDraftId(string? rawId, string fieldName, out string error)
    {
        if (string.IsNullOrWhiteSpace(rawId))
        {
            error = $"{fieldName} is required.";
            return false;
        }

        var trimmed = rawId.Trim();
        if (string.Equals(trimmed, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
        {
            error = $"{fieldName} cannot be '_official' (read-only official pack).";
            return false;
        }

        if (!ContentPackPathPolicy.IsValidPackId(trimmed, out var reason))
        {
            error = reason ?? $"{fieldName} '{trimmed}' is invalid.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryResolveBasePackInfo(
        ContentPackLifecycleService lifecycle,
        string basePackId,
        out string version,
        out string contentHash,
        out string? error)
    {
        version = string.Empty;
        contentHash = string.Empty;
        error = null;

        if (string.Equals(basePackId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
        {
            var officialDir = lifecycle.TrustedOfficialPackDirectory;
            if (string.IsNullOrWhiteSpace(officialDir))
            {
                error = "Trusted official pack directory is not configured.";
                return false;
            }

            var manifestPath = Path.Combine(officialDir, "pack.json");
            if (!File.Exists(manifestPath))
            {
                error = $"Official pack manifest not found at '{manifestPath}'.";
                return false;
            }

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath, Utf8NoBom));
                version = GetString(doc.RootElement, "version") ?? "1.0.0";
                contentHash = ContentPackPathPolicy.Sha256File(manifestPath);
                return true;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                error = $"Failed to read official pack manifest: {ex.Message}";
                return false;
            }
        }

        return lifecycle.TryGetInstalledPackInfo(basePackId, out version, out contentHash, out error);
    }

    private static void CopyBundleSubtreeIfExists(string workspaceSourceDir, string stageDir, string folderName)
    {
        var sourceSub = Path.Combine(workspaceSourceDir, folderName);
        if (!Directory.Exists(sourceSub) || OfficialPackTrustAnchor.IsReparsePoint(sourceSub))
            return;

        var destSub = Path.Combine(stageDir, folderName);
        CopyDirectoryClean(sourceSub, destSub);
    }

    private static void CopyDirectoryClean(string sourceDir, string destDir)
    {
        if (OfficialPackTrustAnchor.IsReparsePoint(sourceDir))
            return;

        foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.TopDirectoryOnly))
        {
            if (OfficialPackTrustAnchor.IsReparsePoint(file) || IsExcludedWorkspaceArtifact(file))
                continue;

            Directory.CreateDirectory(destDir);
            var destFile = Path.Combine(destDir, Path.GetFileName(file));
            File.Copy(file, destFile, overwrite: false);
        }

        foreach (var subDir in Directory.EnumerateDirectories(sourceDir, "*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(subDir);
            if (OfficialPackTrustAnchor.IsReparsePoint(subDir) || name.StartsWith('.'))
                continue;

            // 排除 overworld/ 未核验野外遗留内容，避免非官方导出校验失败。
            if (string.Equals(name, "overworld", StringComparison.OrdinalIgnoreCase))
                continue;

            CopyDirectoryClean(subDir, Path.Combine(destDir, name));
        }
    }

    private static List<ContentPackEntry> BuildExportEntries(string stageDir, string sourceId, out List<string> errors)
    {
        errors = [];
        var entries = new List<ContentPackEntry>();

        // ── 1. global/** static entries ──
        var globalRoot = Path.Combine(stageDir, "global");
        if (Directory.Exists(globalRoot))
        {
            foreach (var file in EnumerateFilesRecursiveOrdinal(globalRoot, "*.json"))
            {
                var rel = ToBundleRelative(stageDir, file);
                if (ContentPackPathPolicy.IsOverworldPath(rel))
                    continue;
                var tableRel = rel["global/".Length..];
                var variant = tableRel.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                    ? tableRel[..^".json".Length]
                    : tableRel;
                var tableId = Path.GetFileNameWithoutExtension(file);
                entries.Add(new ContentPackEntry
                {
                    SourceId = sourceId,
                    PackId = string.Empty,
                    DutyKey = "@global",
                    Role = ContentPackRoles.Static,
                    Variant = variant,
                    RootAlias = "bundle",
                    Path = rel,
                    Sha256 = ContentPackPathPolicy.Sha256File(file),
                    TableId = tableId,
                });
            }
        }

        // ── 2. duties/<dutyKey>/** Pack v2 entries ──
        var dutiesRoot = Path.Combine(stageDir, "duties");
        if (Directory.Exists(dutiesRoot))
        {
            foreach (var dutyDir in Directory.EnumerateDirectories(dutiesRoot).OrderBy(static d => d, StringComparer.Ordinal))
            {
                var dutyKey = Path.GetFileName(dutyDir);
                if (string.IsNullOrWhiteSpace(dutyKey) || dutyKey.StartsWith('.'))
                    continue;
                if (string.Equals(dutyKey, "overworld", StringComparison.OrdinalIgnoreCase))
                    continue;

                uint? dutyTerritoryId = null;
                uint? dutyCfcId = null;
                string? dutyEncounterId = null;

                // 2a. duties/<dutyKey>/flow.json
                var flowFile = Path.Combine(dutyDir, "flow.json");
                if (File.Exists(flowFile))
                {
                    var rel = ToBundleRelative(stageDir, flowFile);
                    using var doc = JsonDocument.Parse(File.ReadAllText(flowFile, Utf8NoBom));
                    var root = doc.RootElement;
                    var territoryId = GetUInt(root, "territoryId") ?? 0u;
                    var cfcId = GetUInt(root, "contentFinderConditionId") ?? 0u;
                    if (territoryId == 0u || cfcId == 0u)
                    {
                        errors.Add($"Flow '{rel}' must specify non-zero territoryId and contentFinderConditionId.");
                    }
                    else
                    {
                        dutyTerritoryId ??= territoryId;
                        dutyCfcId ??= cfcId;
                        var scriptNodes = ReadFlowScriptNodes(root);
                        var scriptSteps = scriptNodes.Select(static n => n.ScriptStep).Distinct(StringComparer.Ordinal).OrderBy(static s => s, StringComparer.Ordinal).ToArray();
                        entries.Add(new ContentPackEntry
                        {
                            SourceId = sourceId,
                            PackId = string.Empty,
                            DutyKey = dutyKey,
                            Role = ContentPackRoles.Flow,
                            Variant = "default",
                            RootAlias = "bundle",
                            Path = rel,
                            Sha256 = ContentPackPathPolicy.Sha256File(flowFile),
                            TerritoryId = territoryId,
                            CfcId = cfcId,
                            ScriptSteps = scriptSteps,
                            ScriptNodes = scriptNodes,
                        });
                    }
                }

                // 2b. duties/<dutyKey>/flow-script.cs
                var flowScriptFile = Path.Combine(dutyDir, "flow-script.cs");
                if (File.Exists(flowScriptFile))
                {
                    var rel = ToBundleRelative(stageDir, flowScriptFile);
                    var sourceText = File.ReadAllText(flowScriptFile, Utf8NoBom);
                    var steps = ParseScriptSteps(sourceText);
                    var scriptKey = dutyKey;
                    entries.Add(new ContentPackEntry
                    {
                        SourceId = sourceId,
                        PackId = string.Empty,
                        DutyKey = dutyKey,
                        Role = ContentPackRoles.FlowScript,
                        Variant = scriptKey,
                        RootAlias = "bundle",
                        Path = rel,
                        Sha256 = ContentPackPathPolicy.Sha256File(flowScriptFile),
                        TerritoryId = dutyTerritoryId,
                        ScriptKey = scriptKey,
                        ScriptStep = steps.Count > 0 ? steps[0] : null,
                        ScriptSteps = steps,
                    });
                }

                // 2c. duties/<dutyKey>/strategies.json
                var strategiesFile = Path.Combine(dutyDir, "strategies.json");
                if (File.Exists(strategiesFile))
                {
                    var rel = ToBundleRelative(stageDir, strategiesFile);
                    var sha = ContentPackPathPolicy.Sha256File(strategiesFile);
                    var strategyIds = ReadStrategyIds(strategiesFile);
                    foreach (var stratId in strategyIds)
                    {
                        entries.Add(new ContentPackEntry
                        {
                            SourceId = sourceId,
                            PackId = string.Empty,
                            DutyKey = dutyKey,
                            Role = ContentPackRoles.Strategy,
                            Variant = stratId,
                            RootAlias = "bundle",
                            Path = rel,
                            Sha256 = sha,
                            StrategyId = stratId,
                        });
                    }
                }

                // 2d. duties/<dutyKey>/waymarks.json
                var waymarksFile = Path.Combine(dutyDir, "waymarks.json");
                if (File.Exists(waymarksFile))
                {
                    var rel = ToBundleRelative(stageDir, waymarksFile);
                    var sha = ContentPackPathPolicy.Sha256File(waymarksFile);
                    var presets = ReadWaymarkPresets(waymarksFile, dutyCfcId);
                    foreach (var (stratId, mapId, cfcId) in presets)
                    {
                        entries.Add(new ContentPackEntry
                        {
                            SourceId = sourceId,
                            PackId = string.Empty,
                            DutyKey = dutyKey,
                            Role = ContentPackRoles.Waymark,
                            Variant = stratId,
                            RootAlias = "bundle",
                            Path = rel,
                            Sha256 = sha,
                            CfcId = cfcId,
                            MapId = mapId,
                            StrategyId = stratId,
                        });
                    }
                }

                // 2e. duties/<dutyKey>/timeline/{encounter.json,forecast.json,jobs/<acrId>/*.job.json}
                var timelineDir = Path.Combine(dutyDir, "timeline");
                if (Directory.Exists(timelineDir))
                {
                    IReadOnlyList<string> encounterPhases = [];
                    var encounterFile = Path.Combine(timelineDir, "encounter.json");
                    if (File.Exists(encounterFile))
                    {
                        var rel = ToBundleRelative(stageDir, encounterFile);
                        using var doc = JsonDocument.Parse(File.ReadAllText(encounterFile, Utf8NoBom));
                        var root = doc.RootElement;
                        var id = GetString(root, "id");
                        var territoryId = GetUInt(root, "territoryId") ?? 0u;
                        var cfcId = GetUInt(root, "contentId") ?? GetUInt(root, "cfcId") ?? 0u;
                        if (string.IsNullOrWhiteSpace(id) || territoryId == 0u || cfcId == 0u)
                        {
                            errors.Add($"Encounter axis '{rel}' requires id, territoryId > 0, and contentId > 0.");
                        }
                        else
                        {
                            dutyEncounterId = id;
                            dutyTerritoryId = territoryId;
                            dutyCfcId = cfcId;
                            var phaseIds = ReadPhaseIds(root, out var branchTargets);
                            encounterPhases = phaseIds;
                            entries.Add(new ContentPackEntry
                            {
                                SourceId = sourceId,
                                PackId = string.Empty,
                                DutyKey = dutyKey,
                                Role = ContentPackRoles.EncounterAxis,
                                Variant = id,
                                RootAlias = "bundle",
                                Path = rel,
                                Sha256 = ContentPackPathPolicy.Sha256File(encounterFile),
                                EncounterId = id,
                                TerritoryId = territoryId,
                                CfcId = cfcId,
                                PhaseIds = phaseIds,
                                BranchTargets = branchTargets,
                            });
                        }
                    }

                    var forecastFile = Path.Combine(timelineDir, "forecast.json");
                    if (File.Exists(forecastFile))
                    {
                        var rel = ToBundleRelative(stageDir, forecastFile);
                        using var doc = JsonDocument.Parse(File.ReadAllText(forecastFile, Utf8NoBom));
                        var root = doc.RootElement;
                        var encId = GetString(root, "encounterId") ?? dutyEncounterId ?? dutyKey;
                        var encHash = GetString(root, "encounterHash") ?? string.Empty;
                        entries.Add(new ContentPackEntry
                        {
                            SourceId = sourceId,
                            PackId = string.Empty,
                            DutyKey = dutyKey,
                            Role = ContentPackRoles.Forecast,
                            TerritoryId = dutyTerritoryId,
                            Variant = encId,
                            RootAlias = "bundle",
                            Path = rel,
                            Sha256 = ContentPackPathPolicy.Sha256File(forecastFile),
                            EncounterId = encId,
                            EncounterHash = encHash,
                        });
                    }

                    var jobsDir = Path.Combine(timelineDir, "jobs");
                    if (Directory.Exists(jobsDir))
                    {
                        var validPhaseSet = new HashSet<string>(encounterPhases, StringComparer.Ordinal);
                        foreach (var jobFile in EnumerateFilesRecursiveOrdinal(jobsDir, "*.job.json"))
                        {
                            var jobEntry = BuildJobAxisEntry(stageDir, dutyKey, jobFile, sourceId, dutyTerritoryId, validPhaseSet, errors);
                            if (jobEntry is not null)
                                entries.Add(jobEntry);
                        }
                    }
                }

                // 2f. duties/<dutyKey>/scripts/*.cs
                var scriptsDir = Path.Combine(dutyDir, "scripts");
                if (Directory.Exists(scriptsDir))
                {
                    var csFiles = EnumerateFilesRecursiveOrdinal(scriptsDir, "*.cs");
                    if (csFiles.Count > 0)
                    {
                        var fileEntries = csFiles
                            .Select(f => new ContentPackFile(ToBundleRelative(stageDir, f), ContentPackPathPolicy.Sha256File(f)))
                            .OrderBy(static f => f.Path, StringComparer.Ordinal)
                            .ToArray();
                        var dirRel = ToBundleRelative(stageDir, scriptsDir);
                        entries.Add(new ContentPackEntry
                        {
                            SourceId = sourceId,
                            PackId = string.Empty,
                            DutyKey = dutyKey,
                            Role = ContentPackRoles.EncounterScript,
                            Variant = "main",
                            RootAlias = "bundle",
                            Path = dirRel,
                            Sha256 = ContentPackPathPolicy.ComputeScriptGroupHash(fileEntries),
                            TerritoryId = dutyTerritoryId,
                            ScriptDirectory = dirRel,
                            Files = fileEntries,
                        });
                    }
                }
            }
        }

        entries.Sort(CompareEntriesOrdinal);
        return entries;
    }

    private static ContentPackEntry? BuildJobAxisEntry(
        string stageDir,
        string dutyKey,
        string jobFile,
        string sourceId,
        uint? fallbackTerritoryId,
        HashSet<string> validPhaseSet,
        List<string> errors)
    {
        var rel = ToBundleRelative(stageDir, jobFile);
        using var doc = JsonDocument.Parse(File.ReadAllText(jobFile, Utf8NoBom));
        var root = doc.RootElement;
        var encounterId = GetString(root, "encounterId");
        var acrId = GetString(root, "acrId");
        var encounterHash = GetString(root, "encounterHash");
        var axisId = GetString(root, "id");
        if (string.IsNullOrWhiteSpace(encounterId) || string.IsNullOrWhiteSpace(acrId) || string.IsNullOrWhiteSpace(encounterHash))
        {
            errors.Add($"Job axis '{rel}' requires encounterId, acrId, and encounterHash.");
            return null;
        }

        var territoryId = fallbackTerritoryId ?? GetUInt(root, "territoryId");
        var foldedFiles = new List<ContentPackFile>();
        var seenScripts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (root.TryGetProperty("scripts", out var scriptsEl) && scriptsEl.ValueKind == JsonValueKind.Array)
        {
            var jobDir = Path.GetDirectoryName(jobFile)!;
            var jobDirRel = ToBundleRelative(stageDir, jobDir);
            foreach (var s in scriptsEl.EnumerateArray())
            {
                var sRaw = s.ValueKind == JsonValueKind.String ? s.GetString() : null;
                if (string.IsNullOrWhiteSpace(sRaw))
                    continue;

                // 先校验相对路径与 stageDir 根边界（含重解析点），严禁在校验前读取或哈希根外文件。
                var normalizedRaw = sRaw.Replace('\\', '/');
                if (!ContentPackPathPolicy.TryValidateRelativePath(normalizedRaw, out var rawCode, out var rawMsg))
                {
                    errors.Add($"Job axis '{rel}' references invalid script path '{sRaw}': {rawCode}: {rawMsg}");
                    continue;
                }

                var scriptRel = $"{jobDirRel}/{normalizedRaw}";
                if (!ContentPackPathPolicy.TryResolveWithinRoot(stageDir, scriptRel, out var scriptFull, out var resCode, out var resMsg))
                {
                    errors.Add($"Job axis '{rel}' references script escaping bundle root '{sRaw}': {resCode}: {resMsg}");
                    continue;
                }

                if (!File.Exists(scriptFull))
                {
                    errors.Add($"Job axis '{rel}' references missing script '{sRaw}'.");
                    continue;
                }

                if (!seenScripts.Add(scriptRel))
                    continue;

                var phases = ParsePhases(File.ReadAllText(scriptFull, Utf8NoBom));
                var filteredPhases = validPhaseSet.Count > 0
                    ? phases.Where(p => validPhaseSet.Contains(p)).ToArray()
                    : phases;
                foldedFiles.Add(new ContentPackFile(
                    scriptRel,
                    ContentPackPathPolicy.Sha256File(scriptFull),
                    filteredPhases.Count > 0 ? filteredPhases : null));
            }
        }

        foldedFiles.Sort(static (a, b) => string.Compare(a.Path, b.Path, StringComparison.Ordinal));
        return new ContentPackEntry
        {
            SourceId = sourceId,
            PackId = string.Empty,
            DutyKey = dutyKey,
            Role = ContentPackRoles.JobAxis,
            Variant = acrId,
            RootAlias = "bundle",
            Path = rel,
            Sha256 = ContentPackPathPolicy.Sha256File(jobFile),
            EncounterId = encounterId,
            AcrId = acrId,
            AxisId = string.IsNullOrWhiteSpace(axisId) ? $"{acrId}-{dutyKey}" : axisId,
            EncounterHash = encounterHash,
            TerritoryId = territoryId,
            Files = foldedFiles,
        };
    }

    private static void WritePackV2Indexes(
        string stageDir,
        string packId,
        string sourceId,
        string version,
        string? displayName,
        IReadOnlyList<ContentPackEntry> entries)
    {
        var staticEntries = new List<ContentPackEntry>();
        var byDuty = new SortedDictionary<string, List<ContentPackEntry>>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (entry.Role == ContentPackRoles.Static)
            {
                staticEntries.Add(entry);
                continue;
            }

            if (!byDuty.TryGetValue(entry.DutyKey, out var list))
            {
                list = [];
                byDuty[entry.DutyKey] = list;
            }

            list.Add(entry);
        }

        staticEntries.Sort(CompareEntriesOrdinal);

        var dutyIndexDescs = new List<JsonObject>();
        var bucketEntries = new List<ContentPackEntry>();

        foreach (var (dutyKey, dutyEntries) in byDuty)
        {
            var isTimelineDuty = dutyEntries.Any(static e =>
                e.Role is ContentPackRoles.EncounterAxis or ContentPackRoles.JobAxis
                || e.Role == ContentPackRoles.Forecast && !ContentPackForecastBinding.IsScriptOnly(e));

            if (!isTimelineDuty)
            {
                bucketEntries.AddRange(dutyEntries);
                continue;
            }

            var directEntries = dutyEntries
                .Where(static e => e.Role != ContentPackRoles.JobAxis)
                .ToList();
            directEntries.Sort(CompareEntriesOrdinal);
            var jobEntries = dutyEntries
                .Where(static e => e.Role == ContentPackRoles.JobAxis)
                .ToList();
            jobEntries.Sort(CompareEntriesOrdinal);

            var jobByAcr = new SortedDictionary<string, List<ContentPackEntry>>(StringComparer.Ordinal);
            foreach (var je in jobEntries)
            {
                var acrKey = je.AcrId ?? je.Variant;
                if (!jobByAcr.TryGetValue(acrKey, out var jList))
                {
                    jList = [];
                    jobByAcr[acrKey] = jList;
                }

                jList.Add(je);
            }

            var jobShardDescs = new List<JsonObject>();
            var roles = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var de in directEntries)
                roles.Add(de.Role);

            foreach (var (acrId, shardEntries) in jobByAcr)
            {
                var shardRel = $"index/timeline/{dutyKey}/{acrId}.shard.json";
                var shardJson = SerializeJobShardJson(packId, sourceId, dutyKey, acrId, shardEntries);
                var shardFull = Path.Combine(stageDir, shardRel.Replace('/', Path.DirectorySeparatorChar));
                WriteTextAtomic(shardFull, shardJson);
                var shardSha = ContentPackPathPolicy.Sha256File(shardFull);
                if (shardEntries.Count > 0)
                    roles.Add(ContentPackRoles.JobAxis);
                jobShardDescs.Add(new JsonObject
                {
                    ["acrId"] = acrId,
                    ["path"] = shardRel,
                    ["sha256"] = shardSha,
                    ["entryCount"] = shardEntries.Count,
                });
            }

            var encAxis = directEntries.FirstOrDefault(static e => e.Role == ContentPackRoles.EncounterAxis);
            var dutyTid = encAxis?.TerritoryId ?? directEntries.FirstOrDefault(static e => e.TerritoryId is > 0)?.TerritoryId;
            var dutyCfc = encAxis?.CfcId ?? directEntries.FirstOrDefault(static e => e.CfcId is > 0)?.CfcId;
            var dutyEncId = encAxis?.EncounterId;

            var dutyRel = $"index/duties/{dutyKey}.index.json";
            var dutyJson = SerializeDutyIndexJson(packId, sourceId, dutyKey, dutyTid, dutyCfc, dutyEncId, directEntries, jobShardDescs);
            var dutyFull = Path.Combine(stageDir, dutyRel.Replace('/', Path.DirectorySeparatorChar));
            WriteTextAtomic(dutyFull, dutyJson);
            var dutySha = ContentPackPathPolicy.Sha256File(dutyFull);

            var desc = new JsonObject
            {
                ["dutyKey"] = dutyKey,
            };
            if (dutyTid is { } tid)
                desc["territoryId"] = tid;
            if (dutyCfc is { } cfc)
                desc["cfcId"] = cfc;
            if (!string.IsNullOrWhiteSpace(dutyEncId))
                desc["encounterId"] = dutyEncId;
            desc["path"] = dutyRel;
            desc["sha256"] = dutySha;
            desc["entryCount"] = directEntries.Count;
            desc["jobShardCount"] = jobShardDescs.Count;
            var rolesArr = new JsonArray();
            foreach (var r in roles)
                rolesArr.Add(r);
            desc["roles"] = rolesArr;
            dutyIndexDescs.Add(desc);
        }

        var bucketDescs = new List<JsonObject>();
        if (bucketEntries.Count > 0)
        {
            bucketEntries.Sort(CompareEntriesOrdinal);
            const string expansion = "global";
            const string bucketId = "duties/bucket-global";
            const string bucketRel = "index/duties/bucket-global.index.json";
            var bucketJson = SerializeBucketIndexJson(packId, sourceId, bucketId, expansion, bucketEntries);
            var bucketFull = Path.Combine(stageDir, bucketRel.Replace('/', Path.DirectorySeparatorChar));
            WriteTextAtomic(bucketFull, bucketJson);
            var bucketSha = ContentPackPathPolicy.Sha256File(bucketFull);

            var roles = bucketEntries.Select(static e => e.Role).Distinct(StringComparer.Ordinal).OrderBy(static r => r, StringComparer.Ordinal).ToArray();
            var territoryIds = bucketEntries.Where(static e => e.TerritoryId is > 0).Select(static e => e.TerritoryId!.Value).Distinct().OrderBy(static t => t).ToArray();
            var dutyKeys = bucketEntries.Select(static e => e.DutyKey).Distinct(StringComparer.Ordinal).OrderBy(static k => k, StringComparer.Ordinal).ToArray();
            var scriptKeys = bucketEntries.Where(static e => e.Role == ContentPackRoles.FlowScript && !string.IsNullOrWhiteSpace(e.ScriptKey)).Select(static e => e.ScriptKey!).Distinct(StringComparer.Ordinal).OrderBy(static k => k, StringComparer.Ordinal).ToArray();

            var bDesc = new JsonObject
            {
                ["id"] = bucketId,
                ["expansion"] = expansion,
                ["path"] = bucketRel,
                ["sha256"] = bucketSha,
                ["entryCount"] = bucketEntries.Count,
                ["roles"] = new JsonArray(roles.Select(static r => (JsonNode)JsonValue.Create(r)!).ToArray()),
                ["territoryIds"] = new JsonArray(territoryIds.Select(static t => (JsonNode)JsonValue.Create(t)!).ToArray()),
                ["dutyKeys"] = new JsonArray(dutyKeys.Select(static k => (JsonNode)JsonValue.Create(k)!).ToArray()),
                ["scriptKeys"] = new JsonArray(scriptKeys.Select(static k => (JsonNode)JsonValue.Create(k)!).ToArray()),
            };
            bucketDescs.Add(bDesc);
        }

        var packJson = SerializePackV2RootManifest(
            packId,
            origin: "managed",
            sourceId,
            version,
            priority: 0,
            displayName,
            staticEntries,
            dutyIndexDescs,
            bucketDescs);
        WriteTextAtomic(Path.Combine(stageDir, "pack.json"), packJson);
    }

    private static string SerializePackV2RootManifest(
        string packId,
        string origin,
        string sourceId,
        string version,
        int priority,
        string? displayName,
        IReadOnlyList<ContentPackEntry> staticEntries,
        IReadOnlyList<JsonObject> dutyIndexes,
        IReadOnlyList<JsonObject> dutyBuckets)
    {
        var root = new JsonObject
        {
            ["schema"] = ContentPackValidator.ExpectedSchema,
            ["schemaVersion"] = ContentPackValidator.ExpectedSchemaVersion,
            ["packId"] = packId,
            ["origin"] = origin,
            ["sourceId"] = sourceId,
            ["version"] = version,
            ["priority"] = priority,
        };
        if (!string.IsNullOrWhiteSpace(displayName))
            root["displayName"] = displayName;

        var staticArr = new JsonArray();
        foreach (var entry in staticEntries)
            staticArr.Add(BuildEntryJsonObject(entry, sourceId));
        root["static"] = staticArr;

        var dutyArr = new JsonArray();
        foreach (var desc in dutyIndexes)
            dutyArr.Add((JsonObject)desc.DeepClone());
        root["dutyIndexes"] = dutyArr;

        var bucketArr = new JsonArray();
        foreach (var desc in dutyBuckets)
            bucketArr.Add((JsonObject)desc.DeepClone());
        root["dutyBuckets"] = bucketArr;

        return SerializeDeterministicJson(root);
    }

    private static string SerializeDutyIndexJson(
        string packId,
        string sourceId,
        string dutyKey,
        uint? territoryId,
        uint? cfcId,
        string? encounterId,
        IReadOnlyList<ContentPackEntry> entries,
        IReadOnlyList<JsonObject> jobShards)
    {
        var root = new JsonObject
        {
            ["schema"] = ContentPackValidator.ExpectedDutyIndexSchema,
            ["schemaVersion"] = ContentPackValidator.ExpectedDutyIndexSchemaVersion,
            ["packId"] = packId,
            ["sourceId"] = sourceId,
            ["dutyKey"] = dutyKey,
        };
        if (territoryId is { } tid)
            root["territoryId"] = tid;
        if (cfcId is { } cfc)
            root["cfcId"] = cfc;
        if (!string.IsNullOrWhiteSpace(encounterId))
            root["encounterId"] = encounterId;

        var entriesArr = new JsonArray();
        foreach (var entry in entries)
            entriesArr.Add(BuildEntryJsonObject(entry, sourceId));
        root["entries"] = entriesArr;

        var shardArr = new JsonArray();
        foreach (var shard in jobShards)
            shardArr.Add((JsonObject)shard.DeepClone());
        root["jobShards"] = shardArr;

        return SerializeDeterministicJson(root);
    }

    private static string SerializeBucketIndexJson(
        string packId,
        string sourceId,
        string bucketId,
        string expansion,
        IReadOnlyList<ContentPackEntry> entries)
    {
        var root = new JsonObject
        {
            ["schema"] = ContentPackValidator.ExpectedBucketIndexSchema,
            ["schemaVersion"] = ContentPackValidator.ExpectedBucketIndexSchemaVersion,
            ["packId"] = packId,
            ["sourceId"] = sourceId,
            ["bucketId"] = bucketId,
            ["expansion"] = expansion,
        };
        var entriesArr = new JsonArray();
        foreach (var entry in entries)
            entriesArr.Add(BuildEntryJsonObject(entry, sourceId));
        root["entries"] = entriesArr;
        return SerializeDeterministicJson(root);
    }

    private static string SerializeJobShardJson(
        string packId,
        string sourceId,
        string dutyKey,
        string acrId,
        IReadOnlyList<ContentPackEntry> entries)
    {
        var root = new JsonObject
        {
            ["schema"] = ContentPackValidator.ExpectedJobShardSchema,
            ["schemaVersion"] = ContentPackValidator.ExpectedJobShardSchemaVersion,
            ["packId"] = packId,
            ["sourceId"] = sourceId,
            ["dutyKey"] = dutyKey,
            ["acrId"] = acrId,
        };
        var entriesArr = new JsonArray();
        foreach (var entry in entries)
            entriesArr.Add(BuildEntryJsonObject(entry, sourceId));
        root["entries"] = entriesArr;
        return SerializeDeterministicJson(root);
    }

    private static JsonObject BuildEntryJsonObject(ContentPackEntry entry, string sourceId)
    {
        var obj = new JsonObject
        {
            ["dutyKey"] = entry.DutyKey,
            ["role"] = entry.Role,
            ["variant"] = entry.Variant,
            ["root"] = entry.RootAlias,
            ["path"] = entry.Path,
            ["sha256"] = entry.Sha256,
            ["sourceId"] = sourceId,
        };

        if (entry.TerritoryId is { } tid)
            obj["territoryId"] = tid;
        if (entry.CfcId is { } cfc)
            obj["cfcId"] = cfc;
        if (!string.IsNullOrWhiteSpace(entry.EncounterId))
            obj["encounterId"] = entry.EncounterId;
        if (!string.IsNullOrWhiteSpace(entry.AcrId))
            obj["acrId"] = entry.AcrId;
        if (!string.IsNullOrWhiteSpace(entry.AxisId))
            obj["axisId"] = entry.AxisId;
        if (!string.IsNullOrWhiteSpace(entry.EncounterHash))
            obj["encounterHash"] = entry.EncounterHash;
        if (!string.IsNullOrWhiteSpace(entry.ScriptKey))
            obj["scriptKey"] = entry.ScriptKey;
        if (!string.IsNullOrWhiteSpace(entry.ScriptStep))
            obj["scriptStep"] = entry.ScriptStep;
        if (!string.IsNullOrWhiteSpace(entry.StrategyId))
            obj["strategyId"] = entry.StrategyId;
        if (!string.IsNullOrWhiteSpace(entry.ScriptDirectory))
            obj["scriptDirectory"] = entry.ScriptDirectory;
        if (!string.IsNullOrWhiteSpace(entry.TableId))
            obj["tableId"] = entry.TableId;
        if (entry.MapId is { } mapId)
            obj["mapId"] = mapId;
        if (!string.IsNullOrWhiteSpace(entry.UnknownStepResult))
            obj["unknownStepResult"] = entry.UnknownStepResult;

        if (entry.ScriptSteps.Count > 0)
            obj["scriptSteps"] = new JsonArray(entry.ScriptSteps.Select(static s => (JsonNode)JsonValue.Create(s)!).ToArray());
        if (entry.PhaseIds.Count > 0)
            obj["phaseIds"] = new JsonArray(entry.PhaseIds.Select(static s => (JsonNode)JsonValue.Create(s)!).ToArray());
        if (entry.BranchTargets.Count > 0)
            obj["branchTargets"] = new JsonArray(entry.BranchTargets.Select(static s => (JsonNode)JsonValue.Create(s)!).ToArray());

        if (entry.ScriptNodes.Count > 0)
        {
            var nodesArr = new JsonArray();
            foreach (var node in entry.ScriptNodes)
            {
                var nObj = new JsonObject
                {
                    ["id"] = node.Id,
                    ["scriptKey"] = node.ScriptKey,
                    ["scriptStep"] = node.ScriptStep,
                };
                if (node.ScriptTimeoutSec is { } timeout)
                    nObj["scriptTimeoutSec"] = timeout;
                nodesArr.Add(nObj);
            }

            obj["scriptNodes"] = nodesArr;
        }

        if (entry.Files.Count > 0)
        {
            var filesArr = new JsonArray();
            foreach (var file in entry.Files)
            {
                var fObj = new JsonObject
                {
                    ["path"] = file.Path,
                    ["sha256"] = file.Sha256,
                };
                if (file.EffectivePhaseIds.Count > 0)
                    fObj["phaseIds"] = new JsonArray(file.EffectivePhaseIds.Select(static p => (JsonNode)JsonValue.Create(p)!).ToArray());
                filesArr.Add(fObj);
            }

            obj["files"] = filesArr;
        }

        return obj;
    }

    private static string SerializeDeterministicJson(JsonObject root)
    {
        using var stream = new MemoryStream();
        var writerOptions = new JsonWriterOptions
        {
            Indented = true,
            IndentCharacter = ' ',
            IndentSize = 2,
            NewLine = "\n",
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        using (var writer = new Utf8JsonWriter(stream, writerOptions))
            root.WriteTo(writer);
        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static string BuildDraftJson(
        string draftId,
        string basePackId,
        string baseVersion,
        string baseHash,
        IReadOnlyList<ContentPackDraftFile> files)
    {
        var obj = new JsonObject
        {
            ["draftId"] = draftId,
            ["basePackId"] = basePackId,
            ["baseVersion"] = baseVersion,
            ["baseHash"] = baseHash,
            ["files"] = new JsonArray(files.Select(static f => (JsonNode)new JsonObject
            {
                ["root"] = f.Root,
                ["path"] = f.Path,
                ["sha256"] = f.Sha256,
            }).ToArray()),
        };
        return SerializeDeterministicJson(obj);
    }

    private static int CompareEntriesOrdinal(ContentPackEntry a, ContentPackEntry b)
    {
        var cmp = string.Compare(a.DutyKey, b.DutyKey, StringComparison.Ordinal);
        if (cmp != 0) return cmp;
        cmp = string.Compare(a.Role, b.Role, StringComparison.Ordinal);
        if (cmp != 0) return cmp;
        cmp = string.Compare(a.Variant, b.Variant, StringComparison.Ordinal);
        if (cmp != 0) return cmp;
        cmp = string.Compare(a.RootAlias, b.RootAlias, StringComparison.Ordinal);
        if (cmp != 0) return cmp;
        return string.Compare(a.Path, b.Path, StringComparison.Ordinal);
    }

    private static void CreateDeterministicZip(string sourceDir, string zipPath)
    {
        var files = EnumerateFilesRecursiveOrdinal(sourceDir, "*");
        using var fs = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false);
        foreach (var fullPath in files)
        {
            var entryName = ToBundleRelative(sourceDir, fullPath);
            var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
            entry.LastWriteTime = DeterministicZipTimestamp;
            using var entryStream = entry.Open();
            using var fileStream = File.OpenRead(fullPath);
            fileStream.CopyTo(entryStream);
        }
    }

    private static List<string> ReadStrategyIds(string strategiesFile)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(strategiesFile, Utf8NoBom));
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("strategies", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                var ids = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var item in arr.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object)
                    {
                        var id = GetString(item, "id") ?? GetString(item, "strategyId");
                        if (!string.IsNullOrWhiteSpace(id))
                            ids.Add(id);
                    }
                }

                if (ids.Count > 0)
                    return ids.ToList();
            }
        }
        catch (JsonException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
        }

        return ["default"];
    }

    private static List<(string StrategyId, uint MapId, uint? CfcId)> ReadWaymarkPresets(string waymarksFile, uint? fallbackCfcId)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(waymarksFile, Utf8NoBom));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return [("default", 0u, fallbackCfcId)];

            var defaultMapId = GetUInt(root, "mapId") ?? 0u;
            var defaultCfcId = GetUInt(root, "cfcId") ?? GetUInt(root, "contentFinderConditionId") ?? fallbackCfcId;
            if (root.TryGetProperty("presets", out var presets) && presets.ValueKind == JsonValueKind.Array)
            {
                var list = new List<(string StrategyId, uint MapId, uint? CfcId)>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in presets.EnumerateArray())
                {
                    if (p.ValueKind != JsonValueKind.Object)
                        continue;
                    var stratId = GetString(p, "strategyId") ?? GetString(p, "id") ?? "default";
                    if (!seen.Add(stratId))
                        continue;
                    var mapId = GetUInt(p, "mapId") ?? defaultMapId;
                    var cfcId = GetUInt(p, "cfcId") ?? defaultCfcId;
                    list.Add((stratId, mapId, cfcId));
                }

                if (list.Count > 0)
                    return list.OrderBy(static x => x.StrategyId, StringComparer.Ordinal).ToList();
            }

            return [("default", defaultMapId, defaultCfcId)];
        }
        catch (JsonException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return [("default", 0u, fallbackCfcId)];
        }
    }

    private static List<ContentPackFlowScriptNode> ReadFlowScriptNodes(JsonElement root)
    {
        var nodes = new List<ContentPackFlowScriptNode>();
        if (!root.TryGetProperty("nodes", out var nodesEl) || nodesEl.ValueKind != JsonValueKind.Array)
            return nodes;

        foreach (var node in nodesEl.EnumerateArray())
        {
            if (node.ValueKind != JsonValueKind.Object)
                continue;
            var kind = GetString(node, "kind");
            if (!string.Equals(kind, "Script", StringComparison.OrdinalIgnoreCase))
                continue;
            var id = GetString(node, "id") ?? string.Empty;
            var scriptKey = GetString(node, "scriptKey") ?? string.Empty;
            var scriptStep = GetString(node, "scriptStep") ?? string.Empty;
            var timeout = node.TryGetProperty("scriptTimeoutSec", out var tEl) && tEl.ValueKind == JsonValueKind.Number && tEl.TryGetInt32(out var tv)
                ? tv
                : (int?)null;
            nodes.Add(new ContentPackFlowScriptNode(id, scriptKey, scriptStep, timeout));
        }

        return nodes;
    }

    private static IReadOnlyList<string> ReadPhaseIds(JsonElement root, out IReadOnlyList<string> branchTargets)
    {
        var phaseIds = new List<string>();
        var targets = new HashSet<string>(StringComparer.Ordinal);
        if (root.TryGetProperty("schedule", out var schedule)
            && schedule.ValueKind == JsonValueKind.Object
            && schedule.TryGetProperty("phaseGraph", out var pg)
            && pg.ValueKind == JsonValueKind.Object
            && pg.TryGetProperty("phases", out var phases)
            && phases.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in phases.EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.Object)
                    continue;
                var id = GetString(p, "id");
                if (!string.IsNullOrWhiteSpace(id))
                    phaseIds.Add(id);

                if (p.TryGetProperty("transitions", out var transitions) && transitions.ValueKind == JsonValueKind.Array)
                {
                    foreach (var tr in transitions.EnumerateArray())
                    {
                        var to = GetString(tr, "to");
                        if (!string.IsNullOrWhiteSpace(to))
                            targets.Add(to);
                    }
                }
            }
        }

        branchTargets = targets.OrderBy(static s => s, StringComparer.Ordinal).ToArray();
        return phaseIds;
    }

    private static IReadOnlyList<string> ParsePhases(string sourceText)
    {
        var phases = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in PhaseCallRegex.Matches(sourceText))
        {
            foreach (Capture c in m.Groups["phase"].Captures)
            {
                if (!string.IsNullOrWhiteSpace(c.Value))
                    phases.Add(c.Value);
            }
        }

        return phases.OrderBy(static s => s, StringComparer.Ordinal).ToArray();
    }

    private static IReadOnlyList<string> ParseScriptSteps(string sourceText)
    {
        var steps = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in ScriptStepCaseRegex.Matches(sourceText))
        {
            var val = m.Groups["step"].Value;
            if (!string.IsNullOrWhiteSpace(val))
                steps.Add(val);
        }

        return steps.OrderBy(static s => s, StringComparer.Ordinal).ToArray();
    }

    private static List<string> EnumerateFilesRecursiveOrdinal(string dir, string pattern)
        => Directory.EnumerateFiles(dir, pattern, SearchOption.AllDirectories)
            .OrderBy(static f => f, StringComparer.Ordinal)
            .ToList();

    private static string ToBundleRelative(string rootDir, string fullPath)
        => Path.GetRelativePath(rootDir, fullPath).Replace('\\', '/');

    private static string NormalizeLf(string text)
        => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static string? GetString(JsonElement obj, string propertyName)
        => obj.TryGetProperty(propertyName, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;

    private static uint? GetUInt(JsonElement obj, string propertyName)
        => obj.TryGetProperty(propertyName, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetUInt32(out var val)
            ? val
            : null;

    private static ContentPackDraftPublishResult FailDraft(string draftId, string basePackId, string error)
        => new(false, draftId, basePackId, null, null, null, error);

    private static ContentPackExportResult FailExport(string packId, string version, string error)
        => new(false, packId, version, null, 0, null, [error], error);

    private static void WriteTextAtomic(string targetPath, string content)
    {
        var parent = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, content, Utf8NoBom);
            File.Move(tempPath, targetPath, overwrite: true);
        }
        finally
        {
            TryDeleteFile(tempPath);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
        catch (UnauthorizedAccessException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (IOException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
        catch (UnauthorizedAccessException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
    }

    [GeneratedRegex(@"plan\.Phases\s*\(\s*(?:""(?<phase>[^""]+)""\s*,?\s*)+\)", RegexOptions.CultureInvariant)]
    private static partial Regex CreatePhaseCallRegex();

    [GeneratedRegex(@"case\s+""(?<step>[^""]+)""\s*:", RegexOptions.CultureInvariant)]
    private static partial Regex CreateScriptStepCaseRegex();
}
