using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Scripting;
using AEAssist4.Timeline.Validator.Generation.Job;
using AEAssist4.Timeline.Validator.Validation;

namespace AEAssist4.Timeline.Validator.Studio;

/// <summary>
/// Timeline Studio 工作区发现与缓存服务：
/// 负责目录解析、副本轴/职业轴扫描（按 mtime + length 缓存元信息）、自动配对、档案与 ACR 能力清单装载，以及工作区快照构建。
/// </summary>
internal sealed class StudioWorkspaceDiscovery
{
    private readonly ConcurrentDictionary<string, CachedFileMeta<DiscoveredEncounterItem>> _encounterCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CachedFileMeta<DiscoveredJobItem>> _jobCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _dutyTierByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, string> _dutyTierByTerritoryId = [];
    private readonly List<DiscoveredJobProfileInfo> _jobProfiles = [];
    private readonly List<AcrCapabilityManifest> _capabilities = [];
    private StudioLocalizationBundle _localization = new();

    /// <summary>解析后的 Packs 根目录（<c>Packs/</c>）。</summary>
    public string PacksDir { get; }

    /// <summary>可选的只读内置 Packs 根目录（与 <see cref="PacksDir"/> 相同时为 null）。</summary>
    public string? BundledPacksDir { get; }

    /// <summary>解析后的 Studio 可写工作区根目录（<c>{DataRoot}/StudioWorkspace</c>）。</summary>
    public string WorkspaceDir { get; }

    /// <summary>解析后的 ACR 能力清单目录。</summary>
    public string? CapabilitiesDir { get; }

    /// <summary>解析后的职业档案目录。</summary>
    public string? JobProfilesDir { get; }

    /// <summary>解析后的 ACR 用户包根目录。</summary>
    public string? AcrDir { get; }

    /// <summary>可选的只读内置 ACR 根目录（与 <see cref="AcrDir"/> 相同时为 null）。</summary>
    public string? BundledAcrDir { get; }

    /// <summary>初始化工作区发现服务并加载预置职业档案与 ACR 能力清单。</summary>
    public StudioWorkspaceDiscovery(TimelineStudioOptions options)
    {
        PacksDir = ResolvePacksDir(options.PacksDir, options.CliConfigPath);
        var rawBundledPacks = !string.IsNullOrWhiteSpace(options.BundledPacksDir)
            ? options.BundledPacksDir
            : TimelineCliConfig.DetectDefaultBundledPacksDir();
        if (!string.IsNullOrWhiteSpace(rawBundledPacks))
        {
            var fullBundled = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawBundledPacks));
            var fullPrimary = Path.TrimEndingDirectorySeparator(Path.GetFullPath(PacksDir));
            BundledPacksDir = string.Equals(fullBundled, fullPrimary, StringComparison.OrdinalIgnoreCase)
                ? null
                : fullBundled;
        }

        var rawWorkspace = !string.IsNullOrWhiteSpace(options.WorkspaceDir)
            ? options.WorkspaceDir
            : TimelineCliConfig.DetectDefaultStudioWorkspaceDir();
        if (!string.IsNullOrWhiteSpace(rawWorkspace))
        {
            WorkspaceDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawWorkspace));
        }
        else
        {
            var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(PacksDir)));
            WorkspaceDir = !string.IsNullOrEmpty(parent)
                ? Path.GetFullPath(Path.Combine(parent, "StudioWorkspace"))
                : Path.GetFullPath(Path.Combine(PacksDir, "StudioWorkspace"));
        }

        CapabilitiesDir = ResolveCapabilitiesDir(options.CapabilitiesDir, options.CliConfigPath);
        JobProfilesDir = ResolveJobProfilesDir(options.JobProfilesDir, options.CliConfigPath);
        AcrDir = !string.IsNullOrWhiteSpace(options.AcrDir)
            ? CapabilitiesCommand.TryResolveAcrDirectory(options.AcrDir)
            : TimelineCliConfig.DetectDefaultAcrDir() ?? CapabilitiesCommand.TryResolveAcrDirectory(null);
        var rawBundledAcr = !string.IsNullOrWhiteSpace(options.BundledAcrDir)
            ? options.BundledAcrDir
            : TimelineCliConfig.DetectDefaultBundledAcrDir();
        if (!string.IsNullOrWhiteSpace(rawBundledAcr))
        {
            var resolvedBundledAcr = CapabilitiesCommand.TryResolveAcrDirectory(rawBundledAcr);
            BundledAcrDir = resolvedBundledAcr is not null
                && !string.Equals(
                    Path.TrimEndingDirectorySeparator(resolvedBundledAcr),
                    Path.TrimEndingDirectorySeparator(AcrDir ?? string.Empty),
                    StringComparison.OrdinalIgnoreCase)
                ? resolvedBundledAcr
                : null;
        }

        LoadDutyMetadataTiers();
        LoadJobProfiles();
        LoadCapabilities();
        BuildLocalizationBundle();
    }

    /// <summary>按需返回包含 ACR 包的有效目录（优先用户 <see cref="AcrDir"/>，缺失或未包含目标包时回退 <see cref="BundledAcrDir"/>）。</summary>
    public string? ResolveAcrDirFor(string? acrId = null)
    {
        var userHasDir = !string.IsNullOrWhiteSpace(AcrDir) && Directory.Exists(AcrDir);
        var bundledHasDir = !string.IsNullOrWhiteSpace(BundledAcrDir) && Directory.Exists(BundledAcrDir);
        if (!userHasDir && !bundledHasDir)
            return null;
        if (!userHasDir)
            return BundledAcrDir;
        if (!bundledHasDir)
            return AcrDir;

        if (!string.IsNullOrWhiteSpace(acrId))
        {
            var (userManifest, _) = TimelineValidatorRunner.ResolveCapabilitiesAndSpecs(acrId, null, AcrDir);
            if (userManifest is not null)
                return AcrDir;
            var (bundledManifest, _) = TimelineValidatorRunner.ResolveCapabilitiesAndSpecs(acrId, null, BundledAcrDir);
            if (bundledManifest is not null)
                return BundledAcrDir;
        }

        // 无特定 acrId 时：用户目录存在任何 ACR 包子目录则优先，否则回退内置只读目录。
        try
        {
            if (Directory.EnumerateDirectories(AcrDir!).Any())
                return AcrDir;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return BundledAcrDir;
    }

    /// <summary>从职业轴 JSON 推断 <c>acrId</c> 并解析生效 ACR 目录。</summary>
    public string? ResolveAcrDirForJobJson(string? jobJson)
    {
        if (string.IsNullOrWhiteSpace(jobJson))
            return ResolveAcrDirFor();

        var (acrId, _, _) = TryInspectJob(jobJson);
        return ResolveAcrDirFor(acrId);
    }

    /// <summary>构建发送给前端的工作区状态快照。</summary>
    public StudioStateResponse BuildStateSnapshot(
        string? currentEncPath,
        string? currentJobPath,
        bool skipParse = false,
        string defaultLang = TimelineLocale.En,
        string langSource = "os")
    {
        var encounters = DiscoverEncounters(currentEncPath);
        var jobs = DiscoverJobs(currentJobPath);

        LoadedEncounterState? encState = null;
        if (currentEncPath is not null && File.Exists(currentEncPath))
        {
            var json = File.ReadAllText(currentEncPath);
            var (encId, encHash) = TryInspectEncounter(json, currentEncPath);
            encState = new LoadedEncounterState(currentEncPath, json, encId, encHash);
        }

        LoadedJobState? jobState = null;
        var scripts = new List<LoadedScriptState>();
        if (currentJobPath is not null && File.Exists(currentJobPath))
        {
            var json = File.ReadAllText(currentJobPath);
            var (acrId, encId, scriptPaths) = TryInspectJob(json);
            jobState = new LoadedJobState(currentJobPath, json, acrId, encId);

            var jobDir = Path.GetDirectoryName(currentJobPath)!;
            var jobDirWithSep = StudioPathGuard.EnsureTrailingSeparator(jobDir);
            foreach (var rawScript in scriptPaths)
            {
                if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(rawScript, out var normalized, out _))
                    continue;

                var fullScript = Path.GetFullPath(Path.Combine(jobDir, normalized));
                if (!fullScript.StartsWith(jobDirWithSep, StringComparison.OrdinalIgnoreCase))
                    continue;

                var content = File.Exists(fullScript) ? File.ReadAllText(fullScript) : string.Empty;
                scripts.Add(new LoadedScriptState(fullScript, normalized, content));
            }
        }

        JobPlanProjection? projection = null;
        IReadOnlyList<ParseJobDiagnosticProjection>? parseDiagnostics = null;
        if (!skipParse && encState is not null && jobState is not null)
        {
            var parsed = ParseJobDraft(encState.Json, encState.Path, jobState.Json, jobState.Path, scriptOverrides: null);
            projection = parsed.Projection;
            parseDiagnostics = parsed.Diagnostics;
        }

        return new StudioStateResponse
        {
            Ok = true,
            PacksDir = PacksDir,
            DefaultLang = defaultLang,
            LangSource = langSource,
            Localization = _localization,
            DiscoveredEncounters = encounters,
            DiscoveredJobs = jobs,
            Encounter = encState,
            Job = jobState,
            Scripts = scripts,
            Projection = projection,
            ParseDiagnostics = parseDiagnostics,
            JobProfiles = _jobProfiles,
            Capabilities = _capabilities,
        };
    }

    /// <summary>编译并提取职业脚本计划，生成只读 <see cref="JobPlanProjection"/> 与诊断列表。</summary>
    public (bool Ok, JobPlanProjection? Projection, IReadOnlyList<ParseJobDiagnosticProjection> Diagnostics) ParseJobDraft(
        string? encounterJson,
        string? encounterPath,
        string? jobJson,
        string? jobPath,
        IReadOnlyList<(string RelativePath, string Content)>? scriptOverrides)
    {
        if (string.IsNullOrWhiteSpace(jobJson))
            return (false, null, []);

        string? cacheDir = null;
        CompiledTimelineScript? compiled = null;
        try
        {
            JobProfileDocument? profile = null;
            var profilePath = TryMatchProfilePathForJobJson(jobJson);
            if (!string.IsNullOrWhiteSpace(profilePath) && File.Exists(profilePath))
            {
                try
                {
                    profile = JobProfileLoader.Load(profilePath);
                }
                catch
                {
                }
            }

            var findings = new List<ValidationFinding>();
            var (l1Findings, context) = TimelineL1Validator.Validate(
                encounterJson,
                encounterPath,
                jobJson,
                jobPath,
                scriptOverrides);
            findings.AddRange(l1Findings);

            if (context.JobRoot is not null && context.ResolvedScriptSources.Count > 0)
            {
                cacheDir = Path.Combine(Path.GetTempPath(), "ae-studio-parse-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(cacheDir);
                var compileResult = TimelineScriptCompiler.CompileOrLoadFromCache(
                    context.ResolvedScriptSources,
                    cacheDir,
                    bypassCache: true);

                if (compileResult.Success && compileResult.Compiled is not null)
                {
                    compiled = compileResult.Compiled;
                    var extraction = TimelineScriptPlanExtractor.Extract(compiled, context.Schedule);
                    context = context with
                    {
                        CompiledScript = compiled,
                        JobPlan = extraction.Plan,
                        ScriptCompileDiagnostics = compileResult.Diagnostics,
                        PlanExtractionDiagnostics = extraction.Diagnostics,
                        ScriptCompileAttempted = true,
                        ScriptCompileSucceeded = true,
                        SharedScriptCacheDir = cacheDir,
                    };
                }
                else
                {
                    compileResult.Compiled?.Dispose();
                    context = context with
                    {
                        CompiledScript = null,
                        JobPlan = null,
                        ScriptCompileDiagnostics = compileResult.Diagnostics,
                        PlanExtractionDiagnostics = [],
                        ScriptCompileAttempted = true,
                        ScriptCompileSucceeded = false,
                        SharedScriptCacheDir = cacheDir,
                    };
                }
            }

            TimelinePublication? publication = null;
            if (context.Schedule is not null || context.JobRoot is not null)
            {
                var (l2Findings, lowered) = TimelineL2Validator.Validate(context, jobPath);
                publication = lowered;
                findings.AddRange(l2Findings);
            }

            AcrCapabilityManifest? manifest = null;
            IReadOnlyDictionary<string, CommandSpec>? commandSpecs = null;
            if (!string.IsNullOrWhiteSpace(context.AcrId))
            {
                var effectiveAcrDir = ResolveAcrDirFor(context.AcrId);
                (manifest, commandSpecs) = TimelineValidatorRunner.ResolveCapabilitiesAndSpecs(
                    context.AcrId!,
                    CapabilitiesDir,
                    effectiveAcrDir);
                manifest ??= _capabilities.FirstOrDefault(
                    m => string.Equals(m.AcrId, context.AcrId, StringComparison.Ordinal));

                var hasCapabilities = manifest is not null
                    || !string.IsNullOrWhiteSpace(CapabilitiesDir)
                    || !string.IsNullOrWhiteSpace(effectiveAcrDir);
                if (hasCapabilities)
                {
                    var l3Findings = TimelineL3Validator.Validate(
                        context,
                        publication,
                        manifest,
                        profile,
                        jobPath,
                        commandSpecs);
                    findings.AddRange(l3Findings);
                }
            }

            var diagnostics = findings
                .Select(static f => new ParseJobDiagnosticProjection(
                    f.Level.ToString(),
                    f.Severity.ToString().ToLowerInvariant(),
                    f.Code,
                    f.Message,
                    f.Location,
                    f.Args))
                .ToArray();

            JobPlanProjection? projection = null;
            if (context.JobPlan is { } jobPlan)
            {
                var declaredHash = context.JobRoot is { } jr
                    && jr.TryGetProperty("encounterHash", out var hEl)
                    && hEl.ValueKind == JsonValueKind.String
                    ? hEl.GetString()
                    : null;

                projection = JobPlanProjector.Project(
                    context.Schedule,
                    jobPlan,
                    manifest,
                    profile,
                    compiled,
                    context.EncounterId,
                    context.Schedule is not null ? TimelineScheduleHash.Of(context.Schedule) : declaredHash,
                    context.AcrId);
            }

            var ok = !findings.Any(static f => f.Severity == ValidationSeverity.Error) && projection is not null;
            return (ok, projection, diagnostics);
        }
        finally
        {
            compiled?.Dispose();
            if (cacheDir is not null)
                StudioPathGuard.DeleteDirectoryQuietly(cacheDir);
        }
    }

    /// <summary>根据职业轴 JSON 中的 <c>acrId</c> 匹配对应职业档案路径。</summary>
    public string? TryMatchProfilePathForJobJson(string? jobJson)
    {
        if (string.IsNullOrWhiteSpace(jobJson))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(jobJson);
            if (!doc.RootElement.TryGetProperty("acrId", out var acrEl) || acrEl.ValueKind != JsonValueKind.String)
                return null;

            var acrId = acrEl.GetString();
            if (string.IsNullOrWhiteSpace(acrId))
                return null;

            var matched = _jobProfiles.FirstOrDefault(p => string.Equals(p.AcrId, acrId, StringComparison.OrdinalIgnoreCase));
            return matched?.Path;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>按同 <c>encounterId</c>（并回退同 <c>territoryId</c> 与文件名）尝试为指定职业轴自动配对副本时间轴。</summary>
    public string? TryAutoPairEncounter(string jobPath)
    {
        string? encounterId = null;
        uint? jobTerritoryId = null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jobPath));
            var root = doc.RootElement;
            if (root.TryGetProperty("encounterId", out var encEl) && encEl.ValueKind == JsonValueKind.String)
                encounterId = encEl.GetString();
            if (root.TryGetProperty("territoryId", out var tidEl) && tidEl.ValueKind == JsonValueKind.Number && tidEl.TryGetUInt32(out var tid))
                jobTerritoryId = tid;
        }
        catch
        {
            return null;
        }

        var jobStem = StripCompoundExtension(jobPath, ".job");
        jobTerritoryId ??= TryParseAncestorTerritoryId(jobPath);
        if (string.IsNullOrWhiteSpace(encounterId))
            encounterId = jobStem;
        if (string.IsNullOrWhiteSpace(encounterId) && (jobTerritoryId is null || jobTerritoryId == 0))
            return null;

        var candidateFiles = new List<string>();
        var jobDir = Path.GetDirectoryName(Path.GetFullPath(jobPath));
        if (!string.IsNullOrEmpty(jobDir))
        {
            // Pack v2 快速配对：<pack>/duties/<dutyKey>/timeline/jobs/<acrId>/<dutyKey>.job.json -> ../../encounter.json
            var directPackEnc = Path.GetFullPath(Path.Combine(jobDir, "..", "..", StudioPackLayout.EncounterFileName));
            if (File.Exists(directPackEnc))
                candidateFiles.Add(directPackEnc);
        }

        candidateFiles.AddRange(EnumeratePackEncounterFiles());

        if (!string.IsNullOrEmpty(jobDir))
        {
            var localDirs = new List<string> { jobDir };
            var cursor = jobDir;
            for (var depth = 0; depth < 4; depth++)
            {
                var parent = Path.GetDirectoryName(cursor);
                if (string.IsNullOrEmpty(parent))
                    break;
                localDirs.Add(parent);
                var siblingTimeline = Path.Combine(parent, StudioPackLayout.TimelineFolderName);
                if (Directory.Exists(siblingTimeline))
                    localDirs.Add(siblingTimeline);
                var siblingEnc = Path.Combine(parent, "encounters");
                if (Directory.Exists(siblingEnc))
                    localDirs.Add(siblingEnc);
                cursor = parent;
            }

            foreach (var dir in localDirs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(dir))
                    continue;
                foreach (var file in EnumerateEncounterFilesInDirectory(dir))
                    candidateFiles.Add(file);
            }
        }

        string? territorySlugFallback = null;
        string? territoryOnlyFallback = null;

        foreach (var file in candidateFiles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.Equals(file, jobPath, StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                if (!root.TryGetProperty("schedule", out _))
                    continue;
                if (root.TryGetProperty("kind", out var kEl) && kEl.ValueKind == JsonValueKind.String
                    && string.Equals(kEl.GetString(), "job", StringComparison.OrdinalIgnoreCase))
                    continue;

                var fileStem = StudioPackLayout.InferEncounterIdFromPath(file);
                var candidateId = root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                    ? idEl.GetString()
                    : fileStem;

                if (!string.IsNullOrWhiteSpace(encounterId)
                    && (string.Equals(candidateId, encounterId, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(fileStem, encounterId, StringComparison.OrdinalIgnoreCase)))
                {
                    return Path.GetFullPath(file);
                }

                if (jobTerritoryId is > 0)
                {
                    uint? candTid = root.TryGetProperty("territoryId", out var cTidEl) && cTidEl.ValueKind == JsonValueKind.Number && cTidEl.TryGetUInt32(out var parsedTid)
                        ? parsedTid
                        : TryParseParentTerritoryId(file);
                    if (candTid == jobTerritoryId)
                    {
                        if (!string.IsNullOrWhiteSpace(jobStem)
                            && (string.Equals(fileStem, jobStem, StringComparison.OrdinalIgnoreCase)
                                || string.Equals(candidateId, jobStem, StringComparison.OrdinalIgnoreCase)))
                        {
                            territorySlugFallback ??= Path.GetFullPath(file);
                        }
                        else
                        {
                            territoryOnlyFallback ??= Path.GetFullPath(file);
                        }
                    }
                }
            }
            catch
            {
            }
        }

        return territorySlugFallback ?? territoryOnlyFallback;
    }

    /// <summary>判断副本时间轴与职业时间轴是否指向同一 <c>encounterId</c>。</summary>
    public static bool EncounterMatchesJob(string encPath, string jobPath)
    {
        try
        {
            var (encId, _) = TryInspectEncounter(File.ReadAllText(encPath), encPath);
            var (_, jobEncId, _) = TryInspectJob(File.ReadAllText(jobPath));
            return !string.IsNullOrWhiteSpace(encId)
                && !string.IsNullOrWhiteSpace(jobEncId)
                && string.Equals(encId, jobEncId, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private List<DiscoveredEncounterItem> DiscoverEncounters(string? currentEncPath)
    {
        var items = new List<DiscoveredEncounterItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in EnumeratePackEncounterFiles())
        {
            if (seen.Add(file))
                items.Add(ReadDiscoveredEncounterItem(file));
        }

        if (!string.IsNullOrWhiteSpace(currentEncPath) && File.Exists(currentEncPath) && seen.Add(currentEncPath))
            items.Add(ReadDiscoveredEncounterItem(currentEncPath));

        items.Sort(static (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return items;
    }

    private List<DiscoveredJobItem> DiscoverJobs(string? currentJobPath)
    {
        var items = new List<DiscoveredJobItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in EnumeratePackJobFiles())
        {
            if (seen.Add(file))
                items.Add(ReadDiscoveredJobItem(file));
        }

        if (!string.IsNullOrWhiteSpace(currentJobPath) && File.Exists(currentJobPath) && seen.Add(currentJobPath))
            items.Add(ReadDiscoveredJobItem(currentJobPath));

        items.Sort(static (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return items;
    }

    // 内容包按 Pack v2 布局：<packsRoot>/<packId>/duties/<dutyKey>/timeline/{encounter.json,jobs/<acrId>/*.job.json}；
    // 用户 Packs 根优先于只读内置 Packs 根，且不盲扫 duties/ 下的 flow.json / strategies.json / waymarks.json / forecast.json。
    private IEnumerable<(string PacksRoot, string PackId)> EnumeratePacks()
    {
        foreach (var root in EnumeratePacksRoots())
        {
            if (!Directory.Exists(root))
                continue;

            IEnumerable<string> packDirs;
            try
            {
                packDirs = Directory.EnumerateDirectories(root).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var sub in packDirs)
            {
                var packId = Path.GetFileName(sub);
                if (string.IsNullOrEmpty(packId) || packId.StartsWith('.'))
                    continue;
                yield return (root, packId);
            }
        }
    }

    // 扫描顺序：可写 StudioWorkspace -> 只读官方包 _official -> 含合法 pack.json 的受管包 -> 只读检查 Packs/local/<draftId>/draft.json。
    // 绝不将无 draft.json/pack.json 的旧版自由目录 Packs/local/{duties,timeline} 视为内容包。
    private IEnumerable<string> EnumerateDutiesDirectories()
    {
        if (!string.IsNullOrWhiteSpace(WorkspaceDir) && Directory.Exists(WorkspaceDir))
        {
            var directDuties = Path.Combine(WorkspaceDir, StudioPackLayout.DutiesFolderName);
            if (Directory.Exists(directDuties))
                yield return directDuties;

            IEnumerable<string> projects;
            try
            {
                projects = Directory.EnumerateDirectories(WorkspaceDir).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                projects = [];
            }

            foreach (var proj in projects)
            {
                var name = Path.GetFileName(proj);
                if (string.IsNullOrEmpty(name)
                    || name.StartsWith('.')
                    || string.Equals(name, StudioPackLayout.DutiesFolderName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, StudioPackLayout.TimelineFolderName, StringComparison.OrdinalIgnoreCase))
                    continue;
                var projDuties = Path.Combine(proj, StudioPackLayout.DutiesFolderName);
                if (Directory.Exists(projDuties))
                    yield return projDuties;
            }
        }

        foreach (var (root, packId) in EnumeratePacks())
        {
            var packDir = StudioPackLayout.GetPackDirectory(root, packId);
            if (string.Equals(packId, StudioPackLayout.LocalDraftsFolderName, StringComparison.OrdinalIgnoreCase))
            {
                IEnumerable<string> draftDirs;
                try
                {
                    draftDirs = Directory.EnumerateDirectories(packDir).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                foreach (var draftDir in draftDirs)
                {
                    var draftName = Path.GetFileName(draftDir);
                    if (string.IsNullOrEmpty(draftName) || draftName.StartsWith('.'))
                        continue;
                    if (!File.Exists(Path.Combine(draftDir, "draft.json")))
                        continue;
                    var draftDuties = Path.Combine(draftDir, "files", "bundle", StudioPackLayout.DutiesFolderName);
                    if (Directory.Exists(draftDuties))
                        yield return draftDuties;
                }
                continue;
            }

            // 仅扫描含合法 pack.json 的官方包与受管包。
            if (!File.Exists(Path.Combine(packDir, StudioPackLayout.PackManifestFileName)))
                continue;

            var dutiesDir = StudioPackLayout.GetDutiesDirectory(root, packId);
            if (Directory.Exists(dutiesDir))
                yield return dutiesDir;
        }
    }

    private IEnumerable<string> EnumeratePackEncounterFiles()
    {
        foreach (var dutiesDir in EnumerateDutiesDirectories())
        {
            IEnumerable<string> dutyDirs;
            try
            {
                dutyDirs = Directory.EnumerateDirectories(dutiesDir).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var dutyDir in dutyDirs)
            {
                var dutyKey = Path.GetFileName(dutyDir);
                if (string.IsNullOrEmpty(dutyKey) || dutyKey.StartsWith('.'))
                    continue;
                var encounterPath = Path.Combine(dutyDir, StudioPackLayout.TimelineFolderName, StudioPackLayout.EncounterFileName);
                if (File.Exists(encounterPath))
                    yield return Path.GetFullPath(encounterPath);
            }
        }
    }

    private IEnumerable<string> EnumeratePackJobFiles()
    {
        foreach (var dutiesDir in EnumerateDutiesDirectories())
        {
            IEnumerable<string> dutyDirs;
            try
            {
                dutyDirs = Directory.EnumerateDirectories(dutiesDir).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var dutyDir in dutyDirs)
            {
                var dutyKey = Path.GetFileName(dutyDir);
                if (string.IsNullOrEmpty(dutyKey) || dutyKey.StartsWith('.'))
                    continue;
                var jobsDir = Path.Combine(dutyDir, StudioPackLayout.TimelineFolderName, StudioPackLayout.JobsFolderName);
                if (!Directory.Exists(jobsDir))
                    continue;

                IEnumerable<string> acrDirs;
                try
                {
                    acrDirs = Directory.EnumerateDirectories(jobsDir).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                foreach (var acrDir in acrDirs)
                {
                    var acrName = Path.GetFileName(acrDir);
                    if (string.IsNullOrEmpty(acrName) || acrName.StartsWith('.'))
                        continue;

                    IEnumerable<string> files;
                    try
                    {
                        files = Directory.EnumerateFiles(acrDir, "*.job.json", SearchOption.TopDirectoryOnly)
                            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        continue;
                    }

                    foreach (var file in files)
                    {
                        if (file.Contains(".bak.", StringComparison.OrdinalIgnoreCase))
                            continue;
                        yield return Path.GetFullPath(file);
                    }
                }
            }
        }
    }

    private void LoadDutyMetadataTiers()
    {
        _dutyTierByKey.Clear();
        _dutyTierByTerritoryId.Clear();

        // 优先从官方包 global/duties/metadata.json 读取难度分组，再补充其他内容包。
        var candidates = new List<string>();
        foreach (var root in EnumeratePacksRoots())
            candidates.Add(StudioPackLayout.GetDutiesMetadataPath(root, StudioPackLayout.OfficialPackId));
        foreach (var (root, packId) in EnumeratePacks())
        {
            if (!StudioPackLayout.IsOfficialPackId(packId))
                candidates.Add(StudioPackLayout.GetDutiesMetadataPath(root, packId));
        }

        foreach (var path in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(path))
                continue;

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (!doc.RootElement.TryGetProperty("duties", out var dutiesEl) || dutiesEl.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var duty in dutiesEl.EnumerateArray())
                {
                    if (duty.ValueKind != JsonValueKind.Object)
                        continue;

                    var tier = MapMetadataToTier(duty);
                    if (tier is null)
                        continue;

                    if (duty.TryGetProperty("dutyKey", out var keyEl) && keyEl.ValueKind == JsonValueKind.String
                        && keyEl.GetString() is { Length: > 0 } key)
                    {
                        _dutyTierByKey.TryAdd(key.Trim(), tier);
                    }

                    if (duty.TryGetProperty("territoryId", out var tidEl) && tidEl.ValueKind == JsonValueKind.Number
                        && tidEl.TryGetUInt32(out var tid) && tid > 0)
                    {
                        _dutyTierByTerritoryId.TryAdd(tid, tier);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
            }
        }
    }

    private static string? MapMetadataToTier(JsonElement duty)
    {
        if (duty.TryGetProperty("bmrCategory", out var catEl) && catEl.ValueKind == JsonValueKind.String)
        {
            var mapped = NormalizeTierName(catEl.GetString());
            if (mapped is not null)
                return mapped;
        }

        if (duty.TryGetProperty("contentType", out var typeEl) && typeEl.ValueKind == JsonValueKind.String)
        {
            var mapped = NormalizeTierName(typeEl.GetString());
            if (mapped is not null)
                return mapped;
        }

        return null;
    }

    private static string? NormalizeTierName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        if (string.Equals(raw, "Ultimate", StringComparison.OrdinalIgnoreCase))
            return "ultimate";
        if (string.Equals(raw, "Savage", StringComparison.OrdinalIgnoreCase))
            return "savage";
        if (string.Equals(raw, "Extreme", StringComparison.OrdinalIgnoreCase))
            return "extreme";
        return null;
    }

    private IEnumerable<string> EnumeratePacksRoots()
    {
        if (!string.IsNullOrWhiteSpace(PacksDir))
            yield return PacksDir;
        if (!string.IsNullOrWhiteSpace(BundledPacksDir))
            yield return BundledPacksDir;
    }

    /// <summary>仅 StudioWorkspace 内文件可原位编辑；官方包、内置 Packs、受管包与 local 草稿均为只读。</summary>
    private bool IsReadOnlyPath(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        var full = Path.GetFullPath(filePath);
        if (!string.IsNullOrWhiteSpace(WorkspaceDir))
        {
            var workspaceWithSep = StudioPathGuard.EnsureTrailingSeparator(WorkspaceDir);
            if (full.StartsWith(workspaceWithSep, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        foreach (var root in EnumeratePacksRoots())
        {
            if (string.IsNullOrWhiteSpace(root))
                continue;
            var rootWithSep = StudioPathGuard.EnsureTrailingSeparator(Path.GetFullPath(root));
            if (full.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>返回文件所属内容包 id（相对用户/内置 Packs 根的首段目录）；不在 Packs 根下时返回 null。</summary>
    public string? TryGetPackId(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return null;

        var full = Path.GetFullPath(filePath);
        foreach (var root in EnumeratePacksRoots())
        {
            if (string.IsNullOrWhiteSpace(root))
                continue;
            var rootWithSep = StudioPathGuard.EnsureTrailingSeparator(Path.GetFullPath(root));
            if (!full.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
                continue;

            var rel = full[rootWithSep.Length..];
            var sepIdx = rel.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
            return sepIdx > 0 ? rel[..sepIdx] : null;
        }

        return null;
    }

    private DiscoveredEncounterItem ReadDiscoveredEncounterItem(string filePath)
    {
        var fi = new FileInfo(filePath);
        var mtime = fi.Exists ? fi.LastWriteTimeUtc.Ticks : 0L;
        var len = fi.Exists ? fi.Length : -1L;
        if (_encounterCache.TryGetValue(filePath, out var cached)
            && cached.LastWriteTicksUtc == mtime
            && cached.Length == len)
        {
            return cached.Item;
        }

        string name = Path.GetFileName(filePath);
        uint? territoryId = null;
        uint? contentId = null;
        string? encounterId = null;
        IReadOnlyDictionary<string, string>? titleI18n = null;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(filePath));
            var root = doc.RootElement;
            if (root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String)
                encounterId = idEl.GetString();
            if (root.TryGetProperty("title", out var titleEl) && titleEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(titleEl.GetString()))
                name = titleEl.GetString()!;
            else if (!string.IsNullOrWhiteSpace(encounterId))
                name = encounterId!;

            titleI18n = TryReadI18nMap(root, "titleI18n");

            if (root.TryGetProperty("territoryId", out var tidEl) && tidEl.ValueKind == JsonValueKind.Number && tidEl.TryGetUInt32(out var tid))
                territoryId = tid;
            if (root.TryGetProperty("contentId", out var cidEl) && cidEl.ValueKind == JsonValueKind.Number && cidEl.TryGetUInt32(out var cid))
                contentId = cid;
        }
        catch
        {
        }

        territoryId ??= TryParseParentTerritoryId(filePath);
        encounterId ??= StudioPackLayout.InferEncounterIdFromPath(filePath);
        var tier = ResolveTier(filePath, encounterId, territoryId);
        var isReadOnly = IsReadOnlyPath(filePath);
        var packId = TryGetPackId(filePath);
        var item = new DiscoveredEncounterItem(name, filePath, territoryId, encounterId, titleI18n, contentId, tier, isReadOnly, packId);
        _encounterCache[filePath] = new CachedFileMeta<DiscoveredEncounterItem>(mtime, len, item);
        return item;
    }

    private DiscoveredJobItem ReadDiscoveredJobItem(string filePath)
    {
        var fi = new FileInfo(filePath);
        var mtime = fi.Exists ? fi.LastWriteTimeUtc.Ticks : 0L;
        var len = fi.Exists ? fi.Length : -1L;
        if (_jobCache.TryGetValue(filePath, out var cached)
            && cached.LastWriteTicksUtc == mtime
            && cached.Length == len)
        {
            return cached.Item;
        }

        string name = Path.GetFileName(filePath);
        uint? territoryId = null;
        string? acrId = null;
        string? encounterId = null;
        IReadOnlyDictionary<string, string>? titleI18n = null;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(filePath));
            var root = doc.RootElement;
            if (root.TryGetProperty("acrId", out var acrEl) && acrEl.ValueKind == JsonValueKind.String)
                acrId = acrEl.GetString();
            if (root.TryGetProperty("encounterId", out var encEl) && encEl.ValueKind == JsonValueKind.String)
                encounterId = encEl.GetString();
            if (root.TryGetProperty("territoryId", out var tidEl) && tidEl.ValueKind == JsonValueKind.Number && tidEl.TryGetUInt32(out var tid))
                territoryId = tid;
            if (root.TryGetProperty("title", out var titleEl) && titleEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(titleEl.GetString()))
                name = titleEl.GetString()!;
            else if (acrId is not null && encounterId is not null)
                name = $"{acrId} / {encounterId}";

            titleI18n = TryReadI18nMap(root, "titleI18n");
        }
        catch
        {
        }

        territoryId ??= TryParseAncestorTerritoryId(filePath);
        encounterId ??= StripCompoundExtension(filePath, ".job");
        var tier = ResolveTier(filePath, encounterId, territoryId);
        var isReadOnly = IsReadOnlyPath(filePath);
        var packId = TryGetPackId(filePath);
        var item = new DiscoveredJobItem(name, filePath, territoryId, acrId, encounterId, titleI18n, tier, isReadOnly, packId);
        _jobCache[filePath] = new CachedFileMeta<DiscoveredJobItem>(mtime, len, item);
        return item;
    }

    private void LoadJobProfiles()
    {
        _jobProfiles.Clear();
        if (string.IsNullOrWhiteSpace(JobProfilesDir) || !Directory.Exists(JobProfilesDir))
            return;

        foreach (var file in Directory.EnumerateFiles(JobProfilesDir, "*.json", SearchOption.TopDirectoryOnly).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var doc = JobProfileLoader.Load(file);
                var name = Path.GetFileNameWithoutExtension(file);
                _jobProfiles.Add(new DiscoveredJobProfileInfo(
                    name,
                    Path.GetFullPath(file),
                    doc.AcrId,
                    doc.JobName,
                    doc.Role,
                    doc.BurstProfile,
                    doc.MitigationProfile));
            }
            catch
            {
            }
        }
    }

    private void LoadCapabilities()
    {
        _capabilities.Clear();
        var loadedByAcr = new Dictionary<string, AcrCapabilityManifest>(StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(CapabilitiesDir) && Directory.Exists(CapabilitiesDir))
        {
            foreach (var file in Directory.EnumerateFiles(CapabilitiesDir, "*.json", SearchOption.TopDirectoryOnly).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var manifest = CapabilitiesCommand.DeserializeManifest(File.ReadAllText(file));
                    loadedByAcr[manifest.AcrId] = manifest;
                }
                catch
                {
                }
            }
        }

        if (loadedByAcr.Count == 0 && !string.IsNullOrWhiteSpace(BundledAcrDir) && Directory.Exists(BundledAcrDir))
        {
            try
            {
                foreach (var pkg in CapabilitiesCommand.ExportFromAcrDirectory(BundledAcrDir))
                    loadedByAcr[pkg.Manifest.AcrId] = pkg.Manifest;
            }
            catch
            {
            }
        }

        // 即使已加载静态 capabilities/ 基线 JSON，仍始终扫描用户可写 ACR 目录以发现并覆盖外部 ACR 能力清单。
        if (!string.IsNullOrWhiteSpace(AcrDir) && Directory.Exists(AcrDir) && HasAnyNonHiddenSubdirectory(AcrDir))
        {
            try
            {
                foreach (var pkg in CapabilitiesCommand.ExportFromAcrDirectory(AcrDir))
                    loadedByAcr[pkg.Manifest.AcrId] = pkg.Manifest;
            }
            catch
            {
            }
        }

        _capabilities.AddRange(loadedByAcr.Values.OrderBy(static m => m.AcrId, StringComparer.Ordinal));
    }

    private static bool HasAnyNonHiddenSubdirectory(string directory)
    {
        try
        {
            foreach (var sub in Directory.EnumerateDirectories(directory))
            {
                var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(sub));
                if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith('.'))
                    return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return false;
    }

    private IEnumerable<string> EnumerateAcrDirsBundledFirst()
    {
        if (!string.IsNullOrWhiteSpace(BundledAcrDir) && Directory.Exists(BundledAcrDir))
            yield return BundledAcrDir;
        if (!string.IsNullOrWhiteSpace(AcrDir) && Directory.Exists(AcrDir))
            yield return AcrDir;
    }

    private void BuildLocalizationBundle()
    {
        var gameDict = StudioGameDictionaryLoader.Load(PacksDir, BundledPacksDir);

        var actionKeys = new Dictionary<string, Dictionary<string, uint>>(StringComparer.Ordinal);
        foreach (var (acrId, map) in StudioGameDictionaryLoader.GetBuiltinActionKeys())
            actionKeys[acrId] = new Dictionary<string, uint>(map, StringComparer.Ordinal);

        var commandActionKeys = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var profile in _jobProfiles)
        {
            if (string.IsNullOrWhiteSpace(profile.AcrId) || profile.MitigationProfile.Count == 0)
                continue;
            var cmdMap = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var mit in profile.MitigationProfile)
            {
                if (!string.IsNullOrWhiteSpace(mit.Command) && !string.IsNullOrWhiteSpace(mit.ActionKey))
                    cmdMap[mit.Command] = mit.ActionKey;
            }
            if (cmdMap.Count > 0)
                commandActionKeys[profile.AcrId] = cmdMap;
        }

        var acrLoc = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>>(StringComparer.Ordinal);
        var mutationLabelKeys = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        var hotkeyLabelKeys = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

        foreach (var acrRoot in EnumerateAcrDirsBundledFirst())
        {
            try
            {
                foreach (var pkg in CapabilitiesCommand.ExportFromAcrDirectory(acrRoot))
                {
                    var acrId = pkg.Manifest.AcrId;
                    if (string.IsNullOrWhiteSpace(acrId))
                        continue;

                    if (pkg.ActionKeysToCanonicalIds is { Count: > 0 } pkgActionKeys)
                    {
                        if (!actionKeys.TryGetValue(acrId, out var targetMap))
                        {
                            targetMap = new Dictionary<string, uint>(StringComparer.Ordinal);
                            actionKeys[acrId] = targetMap;
                        }
                        foreach (var (k, id) in pkgActionKeys)
                            targetMap[k] = id;
                    }

                    if (pkg.Localization is { Count: > 0 } loc)
                        acrLoc[acrId] = loc;

                    if (pkg.ApiDocument is { } apiDoc)
                    {
                        var mutLabels = new Dictionary<string, string>(StringComparer.Ordinal);
                        foreach (var m in apiDoc.Mutations)
                        {
                            var labelKey = !string.IsNullOrWhiteSpace(m.ShortLabelKey) ? m.ShortLabelKey : m.LabelKey;
                            if (!string.IsNullOrWhiteSpace(labelKey))
                                mutLabels[m.Key] = labelKey!;
                        }
                        if (mutLabels.Count > 0)
                            mutationLabelKeys[acrId] = mutLabels;

                        var hkLabels = new Dictionary<string, string>(StringComparer.Ordinal);
                        foreach (var h in apiDoc.Hotkeys)
                        {
                            if (!string.IsNullOrWhiteSpace(h.LabelKey))
                                hkLabels[h.Key] = h.LabelKey!;
                        }
                        if (hkLabels.Count > 0)
                            hotkeyLabelKeys[acrId] = hkLabels;
                    }
                }
            }
            catch
            {
            }
        }

        var readonlyActionKeys = actionKeys.ToDictionary(
            static kv => kv.Key,
            static kv => (IReadOnlyDictionary<string, uint>)kv.Value,
            StringComparer.Ordinal);

        _localization = new StudioLocalizationBundle
        {
            GameDict = gameDict,
            ActionKeys = readonlyActionKeys,
            CommandActionKeys = commandActionKeys,
            AcrLoc = acrLoc,
            MutationLabelKeys = mutationLabelKeys,
            HotkeyLabelKeys = hotkeyLabelKeys,
        };
    }

    private static IReadOnlyDictionary<string, string>? TryReadI18nMap(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var el) || el.ValueKind != JsonValueKind.Object)
            return null;

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var prop in el.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(prop.Value.GetString()))
                map[prop.Name] = prop.Value.GetString()!;
        }
        return map.Count > 0 ? map : null;
    }

    private string ResolveTier(string filePath, string? encounterId, uint? territoryId)
    {
        if (!string.IsNullOrWhiteSpace(encounterId) && _dutyTierByKey.TryGetValue(encounterId.Trim(), out var byId))
            return byId;

        var inferredKey = TryExtractDutyKeyFromPackPath(filePath);
        if (!string.IsNullOrWhiteSpace(inferredKey) && _dutyTierByKey.TryGetValue(inferredKey, out var byPathKey))
            return byPathKey;

        if (territoryId is > 0 && _dutyTierByTerritoryId.TryGetValue(territoryId.Value, out var byTid))
            return byTid;

        return InferTierFromPath(filePath);
    }

    private static string? TryExtractDutyKeyFromPackPath(string filePath)
    {
        var segments = filePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 2 < segments.Length; i++)
        {
            if (string.Equals(segments[i], StudioPackLayout.DutiesFolderName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(segments[i + 2], StudioPackLayout.TimelineFolderName, StringComparison.OrdinalIgnoreCase))
            {
                return segments[i + 1];
            }
        }

        return null;
    }

    private static string InferTierFromPath(string filePath)
    {
        var segments = filePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var seg in segments)
        {
            if (string.Equals(seg, "ultimate", StringComparison.OrdinalIgnoreCase))
                return "ultimate";
            if (string.Equals(seg, "savage", StringComparison.OrdinalIgnoreCase))
                return "savage";
            if (string.Equals(seg, "extreme", StringComparison.OrdinalIgnoreCase))
                return "extreme";
        }
        return "custom";
    }

    private static IEnumerable<string> EnumerateEncounterFilesInDirectory(string root)
    {
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(root, "*.json", SearchOption.TopDirectoryOnly);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var file in files)
        {
            if (file.Contains(".bak.", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!StudioPackLayout.IsEncounterFileName(file))
                continue;
            yield return Path.GetFullPath(file);
        }
    }

    private static (string? EncounterId, string? EncounterHash) TryInspectEncounter(string json, string origin)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string? encId = root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                ? idEl.GetString()
                : StudioPackLayout.InferEncounterIdFromPath(origin);

            string? encHash = null;
            if (root.TryGetProperty("schedule", out var schedEl))
            {
                var schedule = TimelineScheduleReader.Read(schedEl, origin);
                encHash = TimelineScheduleHash.Of(schedule);
            }

            return (encId, encHash);
        }
        catch
        {
            return (null, null);
        }
    }

    internal static (string? AcrId, string? EncounterId, List<string> ScriptPaths) TryInspectJob(string json)
    {
        var scripts = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var acrId = root.TryGetProperty("acrId", out var acrEl) && acrEl.ValueKind == JsonValueKind.String
                ? acrEl.GetString()
                : null;
            var encId = root.TryGetProperty("encounterId", out var encEl) && encEl.ValueKind == JsonValueKind.String
                ? encEl.GetString()
                : null;

            if (root.TryGetProperty("scripts", out var scriptsEl) && scriptsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in scriptsEl.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.String && entry.GetString() is { Length: > 0 } p)
                        scripts.Add(p);
                }
            }

            return (acrId, encId, scripts);
        }
        catch
        {
            return (null, null, scripts);
        }
    }

    private static string ResolvePacksDir(string? explicitDir, string? cliConfigPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        var cfg = TimelineCliConfig.Load(cliConfigPath);
        if (!string.IsNullOrWhiteSpace(cfg.PacksDir))
            return Path.GetFullPath(cfg.PacksDir);

        return Path.GetFullPath(TimelineCliConfig.DetectDefaultPacksDir());
    }

    private static string? ResolveCapabilitiesDir(string? explicitDir, string? cliConfigPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
        {
            var full = Path.GetFullPath(explicitDir);
            return Directory.Exists(full) ? full : null;
        }

        var cfg = TimelineCliConfig.Load(cliConfigPath);
        if (!string.IsNullOrWhiteSpace(cfg.CapabilitiesDir) && Directory.Exists(cfg.CapabilitiesDir))
            return Path.GetFullPath(cfg.CapabilitiesDir);

        foreach (var candidate in new[]
        {
            Path.Combine(AppContext.BaseDirectory, "capabilities"),
            Path.Combine(AppContext.BaseDirectory, "..", "capabilities"),
            Path.Combine(Directory.GetCurrentDirectory(), "capabilities"),
        })
        {
            if (Directory.Exists(candidate))
                return Path.GetFullPath(candidate);
        }

        return null;
    }

    private static string? ResolveJobProfilesDir(string? explicitDir, string? cliConfigPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
        {
            var full = Path.GetFullPath(explicitDir);
            return Directory.Exists(full) ? full : null;
        }

        var cfg = TimelineCliConfig.Load(cliConfigPath);
        if (!string.IsNullOrWhiteSpace(cfg.JobProfilesDir) && Directory.Exists(cfg.JobProfilesDir))
            return Path.GetFullPath(cfg.JobProfilesDir);

        var candidates = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, "job-profiles"),
            Path.Combine(AppContext.BaseDirectory, "..", "job-profiles"),
            Path.Combine(Directory.GetCurrentDirectory(), "job-profiles"),
            Path.Combine(Directory.GetCurrentDirectory(), "acr", "config", "job-profiles"),
        };

        var cursor = AppContext.BaseDirectory;
        for (var i = 0; i < 8 && !string.IsNullOrEmpty(cursor); i++)
        {
            candidates.Add(Path.Combine(cursor, "acr", "config", "job-profiles"));
            cursor = Path.GetDirectoryName(cursor);
        }

        foreach (var candidate in candidates)
        {
            if (Directory.Exists(candidate))
                return Path.GetFullPath(candidate);
        }

        return null;
    }

    private static uint? TryParseParentTerritoryId(string filePath)
    {
        var dir = Path.GetFileName(Path.GetDirectoryName(filePath) ?? string.Empty);
        return uint.TryParse(dir, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tid) ? tid : null;
    }

    private static uint? TryParseAncestorTerritoryId(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        for (var i = 0; i < 2 && !string.IsNullOrEmpty(dir); i++)
        {
            var seg = Path.GetFileName(dir);
            if (uint.TryParse(seg, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tid))
                return tid;
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    private static string StripCompoundExtension(string filePath, string suffix)
    {
        var name = Path.GetFileNameWithoutExtension(filePath);
        if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            name = name[..^suffix.Length];
        return name;
    }

    private readonly record struct CachedFileMeta<T>(long LastWriteTicksUtc, long Length, T Item);
}
