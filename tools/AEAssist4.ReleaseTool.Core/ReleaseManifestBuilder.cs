using System.Text.RegularExpressions;

namespace AEAssist4.ReleaseTool.Core;

// 从 OSS staging + 已构建 ACR 目录生成自动更新清单；校验路径、哈希与 ACR 包结构。
public static partial class ReleaseManifestBuilder
{
    private static readonly string[] AllowedAcrExtensions = [".dll", ".json", ".pdb"];

    public static ReleaseBuildResult Build(
        ReleaseBuildOptions options,
        IProgress<ReleaseBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!ReleaseVersionRegex().IsMatch(options.ReleaseVersion))
            throw new InvalidDataException($"release version '{options.ReleaseVersion}' must match [0-9A-Za-z._-]{{1,64}}.");

        var ossDirectory = Path.GetFullPath(options.OssDirectory);
        var ossManifestPath = Path.Combine(ossDirectory, "manifest.json");
        if (!Directory.Exists(ossDirectory))
            throw new DirectoryNotFoundException($"OSS release directory not found: {ossDirectory}");
        if (!File.Exists(ossManifestPath))
            throw new FileNotFoundException("OSS release manifest.json not found.", ossManifestPath);

        var ossManifest = ReleaseManifestJson.Read(ossManifestPath);
        if (ossManifest.SchemaVersion != 1)
            throw new InvalidDataException($"unsupported OSS manifest schemaVersion {ossManifest.SchemaVersion}.");
        if (ossManifest.Files.Count == 0)
            throw new InvalidDataException("OSS manifest.json contains no files.");

        var warnings = new List<string>();
        var acrFiles = EnumerateAcrFiles(options, warnings, cancellationToken);
        var ossLoaderFiles = ossManifest.Loader?.Files ?? [];
        if (ossManifest.Loader is not null)
        {
            if (ossLoaderFiles.Count == 0)
                throw new InvalidDataException("OSS manifest.json loader package contains no files.");

            if (!ReleaseSemanticVersion.TryParse(options.ReleaseVersion, out var loaderVersion)
                || !string.Equals(options.ReleaseVersion, loaderVersion.ToString(), StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    $"release version '{options.ReleaseVersion}' must match major.minor.patch (e.g. 1.0.0) when a loader package is present.");
            }
        }

        var excludedOptionalModules = options.ExcludeOptionalModules
            ? CollectOptionalModuleIds(ossManifest)
            : null;
        var ossFiles = excludedOptionalModules is null
            ? ossManifest.Files
            : ossManifest.Files.Where(entry =>
            {
                var module = entry.Module ?? ReleasePathRules.InferModule(entry.Path);
                return module is null || !excludedOptionalModules.Contains(module);
            }).ToList();

        var total = ossFiles.Count + acrFiles.Count + ossLoaderFiles.Count;
        var completed = 0;

        var files = new List<ReleaseFileEntry>(ossFiles.Count + acrFiles.Count);
        var seenOssPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in ossFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var error = ReleasePathRules.ValidateBundlePath(entry.Path, entry.Module);
            if (error is not null)
                throw new InvalidDataException(error);
            if (!seenOssPaths.Add(entry.Path))
                throw new InvalidDataException($"duplicate manifest path '{entry.Path}'.");

            var fullPath = Path.Combine(ossDirectory, entry.Path.Replace('/', Path.DirectorySeparatorChar));
            var info = new FileInfo(fullPath);
            if (!info.Exists)
                throw new FileNotFoundException($"manifest entry is missing on disk: {entry.Path}", fullPath);
            if (info.Length != entry.Size)
                throw new InvalidDataException($"size mismatch for '{entry.Path}': manifest={entry.Size}, disk={info.Length}.");

            var sha256 = entry.Sha256;
            if (options.VerifyOssHashes)
            {
                sha256 = FileHasher.Sha256Hex(fullPath, cancellationToken);
                if (!string.Equals(sha256, entry.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"sha256 mismatch for '{entry.Path}'.");
            }

            files.Add(new ReleaseFileEntry { Path = entry.Path, Module = entry.Module, Size = info.Length, Sha256 = sha256 });
            progress?.Report(new ReleaseBuildProgress(++completed, total, entry.Path));
        }

        foreach (var acr in acrFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sha256 = FileHasher.Sha256Hex(acr.FullPath, cancellationToken);
            files.Add(new ReleaseFileEntry { Path = acr.BundlePath, Module = "acr", Size = acr.Size, Sha256 = sha256 });
            progress?.Report(new ReleaseBuildProgress(++completed, total, acr.BundlePath));
        }

        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        var duplicate = files
            .GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new InvalidDataException($"duplicate manifest path '{duplicate.Key}'.");

        ReleaseLoaderPackage? loaderPackage = null;
        if (ossLoaderFiles.Count > 0)
        {
            var loaderFiles = new List<ReleaseFileEntry>(ossLoaderFiles.Count);
            var seenLoaderPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in ossLoaderFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var error = ReleasePathRules.ValidateLoaderPath(entry.Path);
                if (error is not null)
                    throw new InvalidDataException(error);

                if (!string.IsNullOrWhiteSpace(entry.Module)
                    && !string.Equals(entry.Module, "loader", StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"loader path '{entry.Path}' declares unexpected module '{entry.Module}'.");
                }
                if (!seenLoaderPaths.Add(entry.Path))
                    throw new InvalidDataException($"duplicate loader manifest path '{entry.Path}'.");

                var fullPath = Path.Combine(ossDirectory, entry.Path.Replace('/', Path.DirectorySeparatorChar));
                var info = new FileInfo(fullPath);
                if (!info.Exists)
                    throw new FileNotFoundException($"loader entry is missing on disk: {entry.Path}", fullPath);
                if (info.Length != entry.Size)
                    throw new InvalidDataException($"size mismatch for '{entry.Path}': manifest={entry.Size}, disk={info.Length}.");

                var sha256 = entry.Sha256;
                if (options.VerifyOssHashes)
                {
                    sha256 = FileHasher.Sha256Hex(fullPath, cancellationToken);
                    if (!string.Equals(sha256, entry.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"sha256 mismatch for '{entry.Path}'.");
                }

                loaderFiles.Add(new ReleaseFileEntry { Path = entry.Path, Module = "loader", Size = info.Length, Sha256 = sha256 });
                progress?.Report(new ReleaseBuildProgress(++completed, total, entry.Path));
            }

            loaderFiles.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
            var duplicateLoader = loaderFiles
                .GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(g => g.Count() > 1);
            if (duplicateLoader is not null)
                throw new InvalidDataException($"duplicate loader manifest path '{duplicateLoader.Key}'.");

            if (!loaderFiles.Any(f => string.Equals(f.Path, "Loader/AEAssist4.Loader.dll", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("loader package must include 'Loader/AEAssist4.Loader.dll'.");

            loaderPackage = new ReleaseLoaderPackage
            {
                Version = options.ReleaseVersion,
                Files = loaderFiles,
            };
        }

        var manifest = new ReleaseManifest
        {
            SchemaVersion = 1,
            Version = ossManifest.Version,
            ContractVersion = ossManifest.ContractVersion,
            MinLoaderVersion = ossManifest.MinLoaderVersion,
            RuntimeIgnoredPaths = ossManifest.RuntimeIgnoredPaths,
            OptionalModules = options.ExcludeOptionalModules ? [] : ossManifest.OptionalModules,
            Loader = loaderPackage,
            ReleaseVersion = options.ReleaseVersion,
            ReleaseId = ReleaseId.Compute(loaderPackage is null ? files : files.Concat(loaderPackage.Files)),
            Files = files,
        };

        return new ReleaseBuildResult
        {
            Manifest = manifest,
            Warnings = warnings,
            AcrPackages = acrFiles
                .GroupBy(f => f.PackageName, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new AcrPackageInfo
                {
                    FolderName = g.Key,
                    FileCount = g.Count(),
                    TotalBytes = g.Sum(f => f.Size),
                })
                .ToList(),
        };
    }

    // 为单个独立可选内容包（timelines / timeline-skills）构建专用的 schema v1 清单。
    public static ReleaseModuleBuildResult BuildModule(
        ReleaseModuleBuildOptions options,
        IProgress<ReleaseBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var definition = ReleaseModuleCatalog.GetRequired(options.ModuleId);
        if (!ReleaseVersionRegex().IsMatch(options.ReleaseVersion))
            throw new InvalidDataException($"release version '{options.ReleaseVersion}' must match [0-9A-Za-z._-]{{1,64}}.");

        var sourceDirectory = Path.GetFullPath(options.SourceDirectory);
        if (!Directory.Exists(sourceDirectory))
            throw new DirectoryNotFoundException($"Module '{definition.Id}' source directory not found: {sourceDirectory}");

        var warnings = new List<string>();
        var collected = definition.Id switch
        {
            ReleaseModuleCatalog.TimelinesId => EnumerateTimelinesFiles(sourceDirectory, warnings),
            ReleaseModuleCatalog.TimelineSkillsId => EnumerateTimelineSkillsFiles(sourceDirectory, options.IncludePdb),
            _ => throw new InvalidDataException($"Unsupported optional module '{definition.Id}'."),
        };

        if (collected.Count == 0)
            throw new InvalidDataException($"Module '{definition.Id}' directory contains no publishable files: {sourceDirectory}");

        var total = collected.Count;
        var completed = 0;
        var files = new List<ReleaseFileEntry>(total);

        foreach (var item in collected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bundlePath = definition.BundlePrefix + item.RelativePosix;
            var error = ReleasePathRules.ValidateBundlePath(bundlePath, definition.Id);
            if (error is not null)
                throw new InvalidDataException(error);

            var info = new FileInfo(item.FullPath);
            var sha256 = FileHasher.Sha256Hex(item.FullPath, cancellationToken);
            files.Add(new ReleaseFileEntry
            {
                Path = bundlePath,
                Module = definition.Id,
                Size = info.Length,
                Sha256 = sha256,
            });
            progress?.Report(new ReleaseBuildProgress(++completed, total, bundlePath));
        }

        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        var duplicate = files
            .GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new InvalidDataException($"duplicate module manifest path '{duplicate.Key}'.");

        var displayKey = string.IsNullOrWhiteSpace(options.DisplayKey) ? definition.DisplayKey : options.DisplayKey;
        var defaultSelected = options.DefaultSelected ?? definition.DefaultSelected;
        var totalBytes = files.Sum(static f => f.Size);

        var manifest = new ReleaseManifest
        {
            SchemaVersion = 1,
            ReleaseVersion = options.ReleaseVersion,
            ReleaseId = ReleaseId.Compute(files),
            RuntimeIgnoredPaths = ["Log/", "OnlineData/", "CombatRoutine/", "ACR/"],
            OptionalModules =
            [
                new ReleaseOptionalModule
                {
                    Id = definition.Id,
                    DisplayKey = displayKey,
                    DefaultSelected = defaultSelected,
                    FileCount = files.Count,
                    SizeBytes = totalBytes,
                },
            ],
            Loader = null,
            Files = files,
        };

        return new ReleaseModuleBuildResult
        {
            ModuleId = definition.Id,
            Manifest = manifest,
            SourceDirectory = sourceDirectory,
            Warnings = warnings,
        };
    }

    private static HashSet<string> CollectOptionalModuleIds(ReleaseManifest ossManifest)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var module in ossManifest.OptionalModules ?? [])
        {
            if (ReleaseModuleCatalog.IsValidModuleId(module.Id))
                ids.Add(module.Id);
        }

        foreach (var known in ReleaseModuleCatalog.All)
            ids.Add(known.Id);

        return ids;
    }

    private static List<ModuleSourceFile> EnumerateTimelinesFiles(string sourceDirectory, List<string> warnings)
    {
        var repoJson = Path.Combine(sourceDirectory, "timeline-repo.json");
        if (!File.Exists(repoJson))
            throw new FileNotFoundException($"Official baseline timeline manifest missing: {repoJson}", repoJson);

        var encountersDir = Path.Combine(sourceDirectory, "encounters");
        if (!Directory.Exists(encountersDir))
            throw new DirectoryNotFoundException($"Official baseline encounters directory missing: {encountersDir}");

        var encounterCount = Directory.EnumerateFiles(encountersDir, "*.encounter.json", SearchOption.AllDirectories).Count();
        if (encounterCount < 1)
            throw new InvalidDataException($"Official baseline timeline repository has no *.encounter.json files under {encountersDir}.");

        var result = new List<ModuleSourceFile>
        {
            new("timeline-repo.json", repoJson),
        };

        var i18nDir = Path.Combine(sourceDirectory, "i18n");
        var gameDictJson = Path.Combine(i18nDir, "game-dict.json");
        if (!File.Exists(gameDictJson))
            throw new FileNotFoundException($"Official baseline timeline i18n dictionary missing: {gameDictJson}", gameDictJson);

        static bool ShouldSkipTimelineFile(string rel, string file)
        {
            var segments = rel.Split('/');
            if (segments.Any(static s => string.Equals(s, "Log", StringComparison.OrdinalIgnoreCase)))
                return true;

            return Path.GetExtension(file).Equals(".log", StringComparison.OrdinalIgnoreCase);
        }

        foreach (var file in Directory.EnumerateFiles(encountersDir, "*", SearchOption.AllDirectories).OrderBy(static f => f, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(sourceDirectory, file).Replace('\\', '/');
            if (ShouldSkipTimelineFile(rel, file))
                continue;
            result.Add(new ModuleSourceFile(rel, file));
        }

        foreach (var file in Directory.EnumerateFiles(i18nDir, "*", SearchOption.AllDirectories).OrderBy(static f => f, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(sourceDirectory, file).Replace('\\', '/');
            if (ShouldSkipTimelineFile(rel, file))
                continue;
            result.Add(new ModuleSourceFile(rel, file));
        }

        var jobsDir = Path.Combine(sourceDirectory, "jobs");
        var jobCount = 0;
        if (Directory.Exists(jobsDir))
        {
            foreach (var file in Directory.EnumerateFiles(jobsDir, "*", SearchOption.AllDirectories).OrderBy(static f => f, StringComparer.Ordinal))
            {
                var rel = Path.GetRelativePath(sourceDirectory, file).Replace('\\', '/');
                if (ShouldSkipTimelineFile(rel, file))
                    continue;
                result.Add(new ModuleSourceFile(rel, file));
                if (file.EndsWith(".job.json", StringComparison.OrdinalIgnoreCase))
                    jobCount++;
            }
        }

        if (jobCount < 1)
            warnings.Add("Official baseline timeline repository ships encounters only (no *.job.json under jobs/).");

        return result;
    }

    private static List<ModuleSourceFile> EnumerateTimelineSkillsFiles(string sourceDirectory, bool includePdb)
    {
        var openStudio = Path.Combine(sourceDirectory, "open-studio.bat");
        var cliDll = Path.Combine(sourceDirectory, "cli", "AEAssist4.Timeline.Validator.dll");
        if (!File.Exists(openStudio) || !File.Exists(cliDll))
        {
            throw new InvalidDataException(
                $"TimelineSkills output is incomplete under '{sourceDirectory}'. Run tools/package-timeline-skills.ps1 first.");
        }

        var result = new List<ModuleSourceFile>();
        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories).OrderBy(static f => f, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(sourceDirectory, file).Replace('\\', '/');
            var segments = rel.Split('/');
            if (segments.Any(static s => string.Equals(s, "Log", StringComparison.OrdinalIgnoreCase)))
                continue;

            var ext = Path.GetExtension(file);
            if (ext.Equals(".log", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".xml", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!includePdb && ext.Equals(".pdb", StringComparison.OrdinalIgnoreCase))
                continue;

            result.Add(new ModuleSourceFile(rel, file));
        }

        return result;
    }

    private static List<AcrFile> EnumerateAcrFiles(
        ReleaseBuildOptions options,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        var result = new List<AcrFile>();
        var acrDirectory = Path.GetFullPath(options.AcrDirectory);
        if (!Directory.Exists(acrDirectory))
        {
            warnings.Add($"ACR directory not found, publishing without ACR: {acrDirectory}");
            return result;
        }

        var selected = options.SelectedAcrPackages is { Count: > 0 }
            ? new HashSet<string>(options.SelectedAcrPackages, StringComparer.OrdinalIgnoreCase)
            : null;

        foreach (var packageDirectory in Directory.EnumerateDirectories(acrDirectory).OrderBy(d => d, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packageName = Path.GetFileName(packageDirectory);
            if (selected is not null && !selected.Contains(packageName))
                continue;
            if (selected is null && !File.Exists(Path.Combine(packageDirectory, packageName + ".dll")))
                continue;

            var error = ReleasePathRules.ValidateBundlePath($"ACR/{packageName}/x.dll");
            if (error is not null)
            {
                warnings.Add($"skipped ACR package '{packageName}': {error}");
                continue;
            }

            if (File.Exists(Path.Combine(packageDirectory, ".acr-source.json")))
            {
                warnings.Add($"skipped ACR package '{packageName}': managed by the in-game repository (.acr-source.json).");
                continue;
            }

            var entryDll = Path.Combine(packageDirectory, packageName + ".dll");
            if (!File.Exists(entryDll))
            {
                warnings.Add($"skipped ACR package '{packageName}': entry assembly '{packageName}.dll' is missing.");
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(packageDirectory, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(packageDirectory, file).Replace('\\', '/');
                var fileName = Path.GetFileName(file);

                if (fileName.Equals(".acr-source.json", StringComparison.OrdinalIgnoreCase))
                    continue;

                var extension = Path.GetExtension(file);
                if (!AllowedAcrExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                    continue;
                if (!options.IncludePdb && extension.Equals(".pdb", StringComparison.OrdinalIgnoreCase))
                    continue;

                var acrError = ReleasePathRules.ValidateAcrFile(relative);
                if (acrError is not null)
                    throw new InvalidDataException($"ACR package '{packageName}' file '{relative}': {acrError}");

                var bundlePath = $"ACR/{packageName}/{relative}";
                var bundleError = ReleasePathRules.ValidateBundlePath(bundlePath, "acr");
                if (bundleError is not null)
                    throw new InvalidDataException(bundleError);

                result.Add(new AcrFile(
                    packageName,
                    bundlePath,
                    file,
                    new FileInfo(file).Length));
            }
        }

        return result;
    }

    [GeneratedRegex("^[0-9A-Za-z._-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex ReleaseVersionRegex();

    private readonly record struct AcrFile(string PackageName, string BundlePath, string FullPath, long Size);

    private readonly record struct ModuleSourceFile(string RelativePosix, string FullPath);
}
