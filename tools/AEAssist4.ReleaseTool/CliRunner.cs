using System.Runtime.InteropServices;
using System.Text;
using AEAssist4.ReleaseTool.Core;
using AEAssist4.ReleaseTool.Services;

namespace AEAssist4.ReleaseTool;

// 无界面发布入口：便于 CI / 本地脚本复用同一套清单与差异逻辑。
internal static class CliRunner
{
    private const int AttachParentProcess = -1;
    private const int KeepVersions = 3;

    public static int Run(string[] args)
    {
        AttachConsole(AttachParentProcess);
        Console.OutputEncoding = Encoding.UTF8;

        Dictionary<string, string?> options;
        try
        {
            options = Parse(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }

        if (options.ContainsKey("help") || options.ContainsKey("h"))
        {
            PrintUsage();
            return 0;
        }

        var publish = options.ContainsKey("publish");
        var dryRun = options.ContainsKey("dry-run");
        var validateOnly = options.ContainsKey("validate-only");
        var deleteVersionArg = options.GetValueOrDefault("delete-version");
        var deleteVersion = !string.IsNullOrWhiteSpace(deleteVersionArg);
        var moduleArg = options.GetValueOrDefault("module");
        var hasModuleFlag = options.ContainsKey("module");
        if (deleteVersion && (publish || dryRun || validateOnly || hasModuleFlag))
        {
            Console.Error.WriteLine("Use --delete-version by itself; it cannot be combined with --publish/--dry-run/--validate-only/--module.");
            return 1;
        }

        if (!publish && !dryRun && !validateOnly && !deleteVersion)
        {
            PrintUsage();
            return 1;
        }

        try
        {
            var configPath = ToolPaths.ResolveConfigPath(options.GetValueOrDefault("config"));
            if (options.ContainsKey("config") && !File.Exists(configPath))
            {
                Console.Error.WriteLine($"Config file not found: {configPath}");
                return 1;
            }

            var config = ReleaseToolConfig.Load(configPath);
            if (deleteVersion)
                return DeletePublishedVersion(options, config, configPath, deleteVersionArg!);

            if (hasModuleFlag)
                return RunModuleMode(options, config, configPath, moduleArg, publish, dryRun, validateOnly);

            var sourceText = options.GetValueOrDefault("source") ?? config.Source;
            if (string.IsNullOrWhiteSpace(sourceText))
                sourceText = ToolPaths.DefaultOssDirectory();
            var acrText = options.GetValueOrDefault("acr") ?? config.Acr;
            if (string.IsNullOrWhiteSpace(acrText))
                acrText = ToolPaths.DefaultAcrDirectory();
            var versionFileText = options.GetValueOrDefault("version-file");
            if (string.IsNullOrWhiteSpace(versionFileText))
                versionFileText = ToolPaths.DefaultVersionFile();
            var versionFile = Path.GetFullPath(ToolPaths.ResolveInputPath(versionFileText));

            var bump = ReleaseVersionBump.Minor;
            if (options.TryGetValue("bump", out var bumpArg))
            {
                if (string.IsNullOrWhiteSpace(bumpArg))
                {
                    Console.Error.WriteLine("--bump requires a value: major, minor, or patch.");
                    return 1;
                }

                bump = ReleaseSemanticVersion.ParseBump(bumpArg);
            }

            ReleaseSemanticVersion? explicitTargetVersion = null;
            if (options.TryGetValue("version", out var versionArg))
            {
                if (string.IsNullOrWhiteSpace(versionArg))
                {
                    Console.Error.WriteLine("--version requires a major.minor.patch value (e.g. 1.1.0).");
                    return 1;
                }

                explicitTargetVersion = ReleaseSemanticVersion.Parse(versionArg);
            }

            var source = Path.GetFullPath(ToolPaths.ResolveInputPath(sourceText));
            var acr = Path.GetFullPath(ToolPaths.ResolveInputPath(acrText));
            var versionDoc = ReleaseVersionFile.Read(versionFile);
            var version = explicitTargetVersion ?? versionDoc.ResolveTargetVersion(bump);
            var nextStored = versionDoc.ResolveNextStoredVersion(version, bump);
            var bucket = options.GetValueOrDefault("bucket") ?? config.Bucket;
            var region = options.GetValueOrDefault("region") ?? config.Region;
            var prefix = options.GetValueOrDefault("prefix") ?? config.Prefix;
            var packagesArg = options.GetValueOrDefault("packages");
            IReadOnlyCollection<string>? packages = !string.IsNullOrWhiteSpace(packagesArg)
                ? packagesArg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : config.Packages.Count > 0 ? config.Packages.ToArray() : null;
            var includePdb = options.ContainsKey("include-pdb") || config.IncludePdb;
            var keepStale = options.ContainsKey("keep-stale") || config.KeepStale;
            var skipModules = options.ContainsKey("skip-modules");
            var force = options.ContainsKey("force");

            Console.WriteLine($"Config : {configPath}");
            Console.WriteLine($"Source : {source}");
            Console.WriteLine($"ACR    : {acr}");
            Console.WriteLine($"Version: {version} (bump={bump.ToString().ToLowerInvariant()}, base={versionDoc.Version}, schema={versionDoc.SchemaVersion}, stored-after={nextStored}, from {versionFile})");

            var result = ReleaseManifestBuilder.Build(
                new ReleaseBuildOptions
                {
                    OssDirectory = source,
                    AcrDirectory = acr,
                    SelectedAcrPackages = packages,
                    IncludePdb = includePdb,
                    ReleaseVersion = version.ToString(),
                    VerifyOssHashes = !options.ContainsKey("no-hash"),
                    ExcludeOptionalModules = true,
                },
                progress: null,
                cancellationToken: CancellationToken.None);

            var outputParent = Path.GetDirectoryName(source.TrimEnd(Path.DirectorySeparatorChar))!;
            var manifestPath = Path.Combine(outputParent, "ReleaseManifest.json");
            ReleaseManifestJson.Write(manifestPath, result.Manifest);
            Console.WriteLine($"Files  : {result.Manifest.Files.Count} ({result.AcrPackages.Count} ACR packages)");
            Console.WriteLine($"Manifest: {manifestPath}  releaseId={result.Manifest.ReleaseId}");
            foreach (var warning in result.Warnings)
                Console.WriteLine($"WARN   : {warning}");

            var modulePreviews = new List<(ReleaseModuleDefinition Definition, ReleaseModuleBuildResult Build)>();
            if (!skipModules)
            {
                foreach (var definition in ReleaseModuleCatalog.All)
                {
                    var moduleDir = Path.Combine(
                        source,
                        definition.BundlePrefix.TrimEnd('/').Replace('/', Path.DirectorySeparatorChar));
                    if (!Directory.Exists(moduleDir))
                        continue;

                    var modBuild = ReleaseManifestBuilder.BuildModule(
                        new ReleaseModuleBuildOptions
                        {
                            ModuleId = definition.Id,
                            SourceDirectory = moduleDir,
                            ReleaseVersion = version.ToString(),
                            IncludePdb = includePdb,
                            DisplayKey = definition.DisplayKey,
                            DefaultSelected = definition.DefaultSelected,
                        },
                        progress: null,
                        cancellationToken: CancellationToken.None);
                    modulePreviews.Add((definition, modBuild));
                    foreach (var warning in modBuild.Warnings)
                        Console.WriteLine($"WARN   : [{definition.Id}] {warning}");
                }
            }

            if (validateOnly)
            {
                foreach (var (definition, modBuild) in modulePreviews)
                {
                    var modManifestPath = Path.Combine(outputParent, $"ReleaseModuleManifest-{definition.Id}.json");
                    ReleaseManifestJson.Write(modManifestPath, modBuild.Manifest);
                    Console.WriteLine($"Module : {definition.Id} ({modBuild.Manifest.Files.Count} files, releaseId={modBuild.Manifest.ReleaseId})");
                }
                Console.WriteLine($"Stored : {nextStored} (version file unchanged)");
                return 0;
            }

            if (!TryResolveCredentials(config, out var secretId, out var secretKey))
                return 1;

            var publisher = new CosReleasePublisher(bucket, region, prefix, secretId, secretKey);
            Console.WriteLine($"Index  : {publisher.IndexUrl}");
            var index = publisher.TryGetIndex(out var indexError);
            if (index is null)
            {
                Console.Error.WriteLine($"Failed to read versions.json: {indexError}");
                return 2;
            }

            var remote = publisher.TryGetRemoteManifest(version.ToString(), out var remoteError);
            if (remoteError is not null)
            {
                Console.Error.WriteLine($"Failed to read remote manifest: {remoteError}");
                return 2;
            }

            var publishedAcrPackages = packages
                ?? result.AcrPackages.Select(package => package.FolderName).ToArray();
            var plan = ReleaseDiff.Compute(
                result.Manifest,
                remote,
                new ReleaseDiffOptions
                {
                    KeepStale = keepStale,
                    SelectedAcrPackages = publishedAcrPackages,
                });

            Console.WriteLine($"Upload : {plan.Upload.Count} files, {plan.UploadBytes / 1024.0 / 1024.0:F2} MB");
            Console.WriteLine($"Delete : {plan.Delete.Count} files, {plan.DeleteBytes / 1024.0 / 1024.0:F2} MB");
            Console.WriteLine($"Skip   : {plan.Unchanged.Count} files{(plan.FirstPublish ? " (first publish of this version)" : string.Empty)}");
            Console.WriteLine($"Retain : latest {KeepVersions} versions");

            var moduleItems = new List<ModulePublishItem>();
            foreach (var (definition, modBuild) in modulePreviews)
            {
                var decision = ReleaseModuleVersioning.ResolveNextVersion(
                    index,
                    definition.Id,
                    modBuild.Manifest.ReleaseId!,
                    explicitVersion: null,
                    force: force,
                    preferredInitialVersion: version.ToString());

                if (decision.IsNoOp)
                {
                    Console.WriteLine($"Module : {definition.Id} unchanged at {decision.Version} (releaseId={modBuild.Manifest.ReleaseId})");
                    continue;
                }

                var modVersion = decision.Version.ToString();
                var modManifest = WithReleaseVersion(modBuild.Manifest, modVersion);
                var modManifestPath = Path.Combine(outputParent, $"ReleaseModuleManifest-{definition.Id}.json");
                ReleaseManifestJson.Write(modManifestPath, modManifest);

                var remoteMod = publisher.TryGetRemoteModuleManifest(definition.Id, modVersion, out var modRemoteError);
                if (modRemoteError is not null)
                {
                    Console.Error.WriteLine($"Failed to read remote module manifest for {definition.Id}/{modVersion}: {modRemoteError}");
                    return 2;
                }

                var modPlan = ReleaseDiff.Compute(modManifest, remoteMod, new ReleaseDiffOptions { KeepStale = keepStale });
                Console.WriteLine(
                    $"Module : {definition.Id} {decision.PreviousVersion ?? "(new)"} -> {modVersion} | " +
                    $"upload {modPlan.Upload.Count} ({modPlan.UploadBytes / 1024.0 / 1024.0:F2} MB), delete {modPlan.Delete.Count}, skip {modPlan.Unchanged.Count}");

                index.UpsertModule(definition.Id, CreateModuleIndexEntry(modManifest));
                moduleItems.Add(CreateModulePublishItem(definition, modVersion, modManifest, modManifestPath, modPlan, modBuild.SourceDirectory));
            }

            if (dryRun)
            {
                Console.WriteLine($"Stored : {nextStored} (version file unchanged)");
                return 0;
            }

            var entry = new ReleaseVersionEntry
            {
                Version = version.ToString(),
                ReleaseId = result.Manifest.ReleaseId ?? string.Empty,
                PublishedAtUtc = DateTimeOffset.UtcNow,
                FileCount = result.Manifest.Files.Count,
                TotalBytes = result.Manifest.Files.Sum(file => file.Size),
            };
            index.Upsert(entry);
            var expired = index.Trim(KeepVersions);

            var progress = new ConsoleProgress();
            publisher.PublishAsync(
                result.Manifest,
                manifestPath,
                plan.Upload,
                plan.Delete,
                path => path.StartsWith("ACR/", StringComparison.Ordinal)
                    ? Path.Combine(acr, path[4..].Replace('/', Path.DirectorySeparatorChar))
                    : Path.Combine(source, path.Replace('/', Path.DirectorySeparatorChar)),
                entry,
                index,
                expired,
                keepStale,
                progress,
                CancellationToken.None,
                moduleItems,
                KeepVersions).GetAwaiter().GetResult();

            ReleaseVersionFile.WriteVersion(versionFile, nextStored, versionDoc.SchemaVersion);
            Console.WriteLine($"Published: {publisher.IndexUrl} ({version})");
            Console.WriteLine($"Version file: {versionFile} -> {nextStored} (commit version.json to git)");
            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Cancelled.");
            return 3;
        }
        catch (Exception ex)
        {
            FileLog.Write($"CLI failed: {ex}");
            Console.Error.WriteLine(ex);
            return 2;
        }
    }

    private static int RunModuleMode(
        Dictionary<string, string?> options,
        ReleaseToolConfig config,
        string configPath,
        string? moduleArg,
        bool publish,
        bool dryRun,
        bool validateOnly)
    {
        var moduleIds = ReleaseModuleCatalog.ParseSelection(moduleArg);
        var moduleDirOverride = options.GetValueOrDefault("module-dir");
        var explicitVersion = options.GetValueOrDefault("module-version");
        if (moduleIds.Count != 1 && (!string.IsNullOrWhiteSpace(moduleDirOverride) || !string.IsNullOrWhiteSpace(explicitVersion)))
        {
            Console.Error.WriteLine("--module-dir and --module-version can only be used when --module targets a single module.");
            return 1;
        }

        if (!string.IsNullOrWhiteSpace(explicitVersion))
            ReleaseSemanticVersion.Parse(explicitVersion);

        var includePdb = options.ContainsKey("include-pdb") || config.IncludePdb;
        var keepStale = options.ContainsKey("keep-stale") || config.KeepStale;
        var force = options.ContainsKey("force");
        var bucket = options.GetValueOrDefault("bucket") ?? config.Bucket;
        var region = options.GetValueOrDefault("region") ?? config.Region;
        var prefix = options.GetValueOrDefault("prefix") ?? config.Prefix;

        var repoRoot = ToolPaths.DetectRepoRoot() ?? Environment.CurrentDirectory;
        var manifestOutputDir = Path.Combine(repoRoot, "Output", "Release");

        Console.WriteLine($"Config : {configPath}");
        Console.WriteLine($"Modules: {string.Join(", ", moduleIds)}");

        var previews = new List<(ReleaseModuleDefinition Definition, ReleaseModuleBuildResult Build)>(moduleIds.Count);
        foreach (var moduleId in moduleIds)
        {
            var definition = ReleaseModuleCatalog.GetRequired(moduleId);
            var sourceDir = !string.IsNullOrWhiteSpace(moduleDirOverride)
                ? Path.GetFullPath(ToolPaths.ResolveInputPath(moduleDirOverride))
                : ToolPaths.DefaultModuleDirectory(definition.Id);

            Console.WriteLine($"Source [{definition.Id}]: {sourceDir}");
            var build = ReleaseManifestBuilder.BuildModule(
                new ReleaseModuleBuildOptions
                {
                    ModuleId = definition.Id,
                    SourceDirectory = sourceDir,
                    ReleaseVersion = string.IsNullOrWhiteSpace(explicitVersion) ? "0.0.0" : ReleaseSemanticVersion.Parse(explicitVersion).ToString(),
                    IncludePdb = includePdb,
                    DisplayKey = definition.DisplayKey,
                    DefaultSelected = definition.DefaultSelected,
                },
                progress: null,
                cancellationToken: CancellationToken.None);

            previews.Add((definition, build));
            foreach (var warning in build.Warnings)
                Console.WriteLine($"WARN   : [{definition.Id}] {warning}");

            if (validateOnly)
            {
                var manifestPath = Path.Combine(manifestOutputDir, $"ReleaseModuleManifest-{definition.Id}.json");
                ReleaseManifestJson.Write(manifestPath, build.Manifest);
                var totalMb = build.Manifest.Files.Sum(static f => f.Size) / 1024.0 / 1024.0;
                Console.WriteLine($"Files  : [{definition.Id}] {build.Manifest.Files.Count} files ({totalMb:F2} MB), releaseId={build.Manifest.ReleaseId}");
                Console.WriteLine($"Manifest: {manifestPath}");
            }
        }

        if (validateOnly)
            return 0;

        if (!TryResolveCredentials(config, out var secretId, out var secretKey))
            return 1;

        var publisher = new CosReleasePublisher(bucket, region, prefix, secretId, secretKey);
        Console.WriteLine($"Index  : {publisher.IndexUrl}");
        var index = publisher.TryGetIndex(out var indexError);
        if (index is null)
        {
            Console.Error.WriteLine($"Failed to read versions.json: {indexError}");
            return 2;
        }

        if (index.Versions.Count == 0)
        {
            Console.Error.WriteLine("Cannot publish an independent module before any Core release exists in versions.json.");
            return 2;
        }

        var items = new List<ModulePublishItem>(previews.Count);
        foreach (var (definition, build) in previews)
        {
            var decision = ReleaseModuleVersioning.ResolveNextVersion(
                index,
                definition.Id,
                build.Manifest.ReleaseId!,
                explicitVersion,
                force);

            if (decision.IsNoOp)
            {
                Console.WriteLine($"Skip   : [{definition.Id}] unchanged at {decision.Version} (releaseId={build.Manifest.ReleaseId})");
                continue;
            }

            var targetVersion = decision.Version.ToString();
            var manifest = WithReleaseVersion(build.Manifest, targetVersion);
            var manifestPath = Path.Combine(manifestOutputDir, $"ReleaseModuleManifest-{definition.Id}.json");
            ReleaseManifestJson.Write(manifestPath, manifest);

            var remote = publisher.TryGetRemoteModuleManifest(definition.Id, targetVersion, out var remoteError);
            if (remoteError is not null)
            {
                Console.Error.WriteLine($"Failed to read remote module manifest for {definition.Id}/{targetVersion}: {remoteError}");
                return 2;
            }

            var plan = ReleaseDiff.Compute(manifest, remote, new ReleaseDiffOptions { KeepStale = keepStale });
            Console.WriteLine(
                $"Module : {definition.Id} {decision.PreviousVersion ?? "(new)"} -> {targetVersion} | " +
                $"upload {plan.Upload.Count} ({plan.UploadBytes / 1024.0 / 1024.0:F2} MB), delete {plan.Delete.Count}, skip {plan.Unchanged.Count}" +
                (plan.FirstPublish ? " (first publish of this version)" : string.Empty));

            index.UpsertModule(definition.Id, CreateModuleIndexEntry(manifest));
            items.Add(CreateModulePublishItem(definition, targetVersion, manifest, manifestPath, plan, build.SourceDirectory));
        }

        if (dryRun)
            return 0;

        if (items.Count == 0)
        {
            Console.WriteLine("No module changes to publish.");
            return 0;
        }

        var progress = new ConsoleProgress();
        publisher.PublishModulesAsync(
            items,
            index,
            KeepVersions,
            keepStale,
            progress,
            CancellationToken.None).GetAwaiter().GetResult();

        Console.WriteLine($"Published modules to {publisher.IndexUrl}: {string.Join(", ", items.Select(static i => $"{i.ModuleId}@{i.Version}"))}");
        return 0;
    }

    private static bool TryResolveCredentials(ReleaseToolConfig config, out string secretId, out string secretKey)
    {
        secretId = config.SecretId;
        secretKey = config.SecretKey;
        if (string.IsNullOrWhiteSpace(secretId))
            secretId = Environment.GetEnvironmentVariable("TENCENTCLOUD_SECRET_ID") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(secretKey))
            secretKey = Environment.GetEnvironmentVariable("TENCENTCLOUD_SECRET_KEY") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(secretId) || string.IsNullOrWhiteSpace(secretKey))
        {
            Console.Error.WriteLine("Missing COS credentials: set secretId/secretKey in the config file or TENCENTCLOUD_SECRET_ID / TENCENTCLOUD_SECRET_KEY.");
            return false;
        }

        return true;
    }

    private static ReleaseManifest WithReleaseVersion(ReleaseManifest source, string version) => new()
    {
        SchemaVersion = source.SchemaVersion,
        Version = source.Version,
        ContractVersion = source.ContractVersion,
        MinLoaderVersion = source.MinLoaderVersion,
        ReleaseVersion = version,
        ReleaseId = source.ReleaseId,
        RuntimeIgnoredPaths = source.RuntimeIgnoredPaths,
        OptionalModules = source.OptionalModules,
        Loader = source.Loader,
        Files = source.Files,
    };

    private static ReleaseModuleIndexEntry CreateModuleIndexEntry(ReleaseManifest manifest)
    {
        var moduleMeta = manifest.OptionalModules[0];
        return new ReleaseModuleIndexEntry
        {
            Version = manifest.ReleaseVersion ?? string.Empty,
            ReleaseId = manifest.ReleaseId ?? string.Empty,
            DisplayKey = moduleMeta.DisplayKey,
            DefaultSelected = moduleMeta.DefaultSelected,
            PublishedAtUtc = DateTimeOffset.UtcNow,
            FileCount = manifest.Files.Count,
            SizeBytes = manifest.Files.Sum(static f => f.Size),
        };
    }

    private static ModulePublishItem CreateModulePublishItem(
        ReleaseModuleDefinition definition,
        string version,
        ReleaseManifest manifest,
        string manifestPath,
        ReleasePlan plan,
        string sourceDirectory)
    {
        return new ModulePublishItem(
            definition.Id,
            version,
            manifest,
            manifestPath,
            plan.Upload,
            plan.Delete,
            path =>
            {
                var rel = path.StartsWith(definition.BundlePrefix, StringComparison.Ordinal)
                    ? path[definition.BundlePrefix.Length..]
                    : path;
                return Path.Combine(sourceDirectory, rel.Replace('/', Path.DirectorySeparatorChar));
            });
    }

    private static int DeletePublishedVersion(
        Dictionary<string, string?> options,
        ReleaseToolConfig config,
        string configPath,
        string version)
    {
        var bucket = options.GetValueOrDefault("bucket") ?? config.Bucket;
        var region = options.GetValueOrDefault("region") ?? config.Region;
        var prefix = options.GetValueOrDefault("prefix") ?? config.Prefix;
        var secretId = config.SecretId;
        var secretKey = config.SecretKey;
        if (string.IsNullOrWhiteSpace(secretId))
            secretId = Environment.GetEnvironmentVariable("TENCENTCLOUD_SECRET_ID") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(secretKey))
            secretKey = Environment.GetEnvironmentVariable("TENCENTCLOUD_SECRET_KEY") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(secretId) || string.IsNullOrWhiteSpace(secretKey))
        {
            Console.Error.WriteLine("Missing COS credentials: set secretId/secretKey in the config file or TENCENTCLOUD_SECRET_ID / TENCENTCLOUD_SECRET_KEY.");
            return 1;
        }

        var publisher = new CosReleasePublisher(bucket, region, prefix, secretId, secretKey);
        Console.WriteLine($"Config : {configPath}");
        Console.WriteLine($"Delete : {version} from {publisher.IndexUrl}");
        publisher.DeletePublishedVersion(version, CancellationToken.None);
        Console.WriteLine($"Deleted: {version} (also removed from versions.json)");
        return 0;
    }

    private static Dictionary<string, string?> Parse(string[] args)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Unexpected argument: {arg}");

            var body = arg[2..];
            var equals = body.IndexOf('=');
            if (equals >= 0)
            {
                result[body[..equals]] = body[(equals + 1)..];
                continue;
            }

            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                result[body] = args[++i];
                continue;
            }

            result[body] = null;
        }

        return result;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            AEAssist4.ReleaseTool --validate-only | --dry-run | --publish | --delete-version <ver> [options]

              --config <file>       Config file (default: config/local/release.json)
              --delete-version <v>  Delete <prefix>/<v>/ and remove <v> from versions.json
              --source <dir>        OssRelease directory (default: config source, then Output/Release/OssRelease)
              --acr <dir>           ACR directory (default: config acr, then Output/Release/ACR)
              --version-file <file> Version file (default: version.json at repo root)
              --bump <mode>         Version bump mode: minor (y+1, z=0, default), patch (z+1), or major (x+1, y=0, z=0)
              --version <v>         Explicit major.minor.patch target version override for full releases
              --packages a,b        ACR package folder names (default: config packages, then all)
              --module <id|all>     Standalone optional module mode (timelines, timeline-skills, or all)
              --module-dir <dir>    Custom source directory for a single --module target
              --module-version <v>  Explicit major.minor.patch version for a single --module target
              --force               Publish even if remote releaseId already matches local files
              --skip-modules        In full-release mode, skip syncing optional modules to modules/<id>/
              --include-pdb         Include .pdb files in the manifest
              --keep-stale          Do not delete stale files inside the version directory
              --no-hash             Skip OSS SHA-256 verification
              --bucket/--region/--prefix
                                    COS target (default: config values, then aeassist-4-1257185819 / ap-hongkong / AEAssist4/Release)

            Full releases upload to <prefix>/<version>/..., sync changed optional modules to <prefix>/modules/<id>/<modVer>/...,
            write versions.json, and keep the latest 3 versions. Standalone --module leaves version.json untouched.
            Credentials: config secretId/secretKey, falling back to TENCENTCLOUD_SECRET_ID / TENCENTCLOUD_SECRET_KEY.
            Config path can also be set with AEASSIST4_RELEASE_CONFIG.
            """);
    }

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    private sealed class ConsoleProgress : IProgress<ReleaseProgress>
    {
        public void Report(ReleaseProgress value)
        {
            if (value.Fraction >= 0)
                Console.WriteLine($"[{value.Stage}] {value.Message} ({value.Fraction:P0})");
            else
                Console.WriteLine($"[{value.Stage}] {value.Message}");
        }
    }
}
