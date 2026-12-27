using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework;
using AEAssist4.Jobs;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>导出的 ACR 包元数据与能力清单。</summary>
public sealed record ExportedAcrPackage(
    string FolderName,
    string FolderPath,
    string EntryAssemblyPath,
    RotationIdentity Identity,
    RotationInfo Info,
    JobId PrimaryJob,
    AcrCapabilityManifest Manifest)
{
    /// <summary>编译期时间轴 API 文档模型（含命令参数规格、事实说明与示例）。</summary>
    public AcrTimelineApiDocument? ApiDocument { get; init; }

    /// <summary>包首个导出的循环保留原有时间轴 API 文件名。</summary>
    public bool IsPrimaryRotation { get; init; }

    /// <summary>循环动作目录键到规范技能 ID 的映射（供 Studio 多语言技能名解析）。</summary>
    public IReadOnlyDictionary<string, uint>? ActionKeysToCanonicalIds { get; init; }

    /// <summary>ACR 程序集内嵌多语言文案表（<c>zh-CN</c> / <c>en</c>）。</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Localization { get; init; }
}

/// <summary>
/// <c>export-capabilities</c> 子命令实现与能力清单解析器：
/// 通过宿主 <see cref="PackageAssemblyLoadContext"/> 加载 ACR 包，查询内置职业表，
/// 调用 <see cref="AcrCapabilityExporter.FromRotation"/> 导出标准化能力清单 JSON。
/// </summary>
public static class CapabilitiesCommand
{
    private static readonly ConcurrentDictionary<string, CachedAcrDirectoryExport> ExportCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>解析 ACR 目录（未显式指定时按默认路径探测 Output/Release/ACR 或 Output/Debug/ACR）。</summary>
    public static string? TryResolveAcrDirectory(string? explicitAcrDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitAcrDir))
        {
            var full = Path.GetFullPath(explicitAcrDir);
            return Directory.Exists(full) ? full : null;
        }

        // 从 bin/x64/<配置> 运行时，优先匹配同配置的构建产物，避免选中残留的单职业副本。
        var workingDirectory = Directory.GetCurrentDirectory();
        var starts = new[] { workingDirectory, AppContext.BaseDirectory };
        foreach (var start in starts)
        {
            var app = new DirectoryInfo(start);
            if (app.Parent?.Parent is not { } bin
                || !bin.Name.Equals("bin", StringComparison.OrdinalIgnoreCase)
                || !app.Parent.Name.Equals("x64", StringComparison.OrdinalIgnoreCase)
                || !(app.Name.Equals("Debug", StringComparison.OrdinalIgnoreCase)
                    || app.Name.Equals("Release", StringComparison.OrdinalIgnoreCase)))
                continue;
            for (var root = bin.Parent; root is not null; root = root.Parent)
            {
                var output = Path.Combine(root.FullName, "Output", app.Name, "ACR");
                if (Directory.Exists(output) && HasAnyAcrFolder(output))
                    return output;
            }
        }

        var candidates = new List<string>
        {
            Path.Combine(workingDirectory, "ACR"),
            Path.Combine(AppContext.BaseDirectory, "ACR"),
            Path.Combine(AppContext.BaseDirectory, "..", "ACR"),
        };

        foreach (var start in starts)
        {
            var cursor = start;
            for (var i = 0; i < 8 && !string.IsNullOrEmpty(cursor); i++)
            {
                candidates.Add(Path.Combine(cursor, "Output", "Release", "ACR"));
                candidates.Add(Path.Combine(cursor, "Output", "Debug", "ACR"));
                cursor = Path.GetDirectoryName(cursor);
            }
        }

        foreach (var candidate in candidates)
        {
            if (Directory.Exists(candidate) && HasAnyAcrFolder(candidate))
                return Path.GetFullPath(candidate);
        }

        return null;
    }

    /// <summary>从 ACR 目录加载所有（或指定）ACR 包并导出能力清单。</summary>
    public static IReadOnlyList<ExportedAcrPackage> ExportFromAcrDirectory(
        string acrDir,
        string? acrFilter = null,
        Action<string>? warn = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(acrDir);
        var fullAcrDir = Path.GetFullPath(acrDir);
        if (!Directory.Exists(fullAcrDir))
            throw new DirectoryNotFoundException($"ACR directory not found: {fullAcrDir}");

        var folders = DiscoverAcrFolders(fullAcrDir);
        if (!string.IsNullOrWhiteSpace(acrFilter))
        {
            var exactFolders = folders
                .Where(f => string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(f)), acrFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (exactFolders.Count > 0)
                return FilterPackages(LoadAllPackagesFromFolders(exactFolders, warn), acrFilter);
        }

        if (warn is null)
        {
            var fingerprint = ComputeAcrDirectoryFingerprint(folders);
            if (ExportCache.TryGetValue(fullAcrDir, out var cached)
                && string.Equals(cached.Fingerprint, fingerprint, StringComparison.Ordinal))
            {
                return FilterPackages(cached.Packages, acrFilter);
            }

            var allPackages = LoadAllPackagesFromFolders(folders, warn: null);
            ExportCache[fullAcrDir] = new CachedAcrDirectoryExport(fingerprint, allPackages);
            return FilterPackages(allPackages, acrFilter);
        }

        return FilterPackages(LoadAllPackagesFromFolders(folders, warn), acrFilter);
    }

    private static List<ExportedAcrPackage> LoadAllPackagesFromFolders(List<string> folders, Action<string>? warn)
    {
        var exported = new List<ExportedAcrPackage>();

        foreach (var folder in folders)
        {
            var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
            var entryDll = Path.Combine(folder, folderName + ".dll");
            if (!File.Exists(entryDll))
                continue;

            var sessionKey = PackageSessionKey.Create(folderName);
            var alc = new PackageAssemblyLoadContext(entryDll, sessionKey);
            try
            {
                var asm = alc.LoadFromAssemblyPath(entryDll);
                var contractVersion = ResolveDeclaredContractVersion(asm);
                var packageTypes = asm.GetTypes()
                    .Where(static t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface)
                    .ToArray();

                var asmLoc = LoadEmbeddedLocalization(asm);
                var isPrimaryRotation = true;
                foreach (var packageType in packageTypes)
                {
                    var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
                    foreach (var info in package.GetRotations())
                    {
                        var rotation = package.CreateRotation(info.RotationId);
                        var primaryJob = info.SupportedJobs.Count > 0 ? info.SupportedJobs[0] : default;
                        IJobDefinition? jobDefinition = null;
                        foreach (var job in info.SupportedJobs)
                        {
                            jobDefinition = JobCatalog.For(job);
                            if (jobDefinition is not null)
                                break;
                        }

                        AcrCapabilityManifest manifest;
                        AcrTimelineApiDocument apiDocument;
                        IReadOnlyDictionary<string, uint>? actionKeysMap = null;
                        try
                        {
                            var frozen = rotation.Freeze();
                            manifest = AcrCapabilityExporter.FromFrozenRotation(info, frozen, jobDefinition);
                            apiDocument = AcrCapabilityExporter.ApiDocumentFromFrozenRotation(package.PackageId, info, frozen, jobDefinition, contractVersion);
                            actionKeysMap = ExtractActionKeyMap(frozen.ActionCatalog);
                        }
                        catch
                        {
                            manifest = AcrCapabilityExporter.FromRotation(info, rotation, jobDefinition);
                            apiDocument = AcrCapabilityExporter.ApiDocumentFromRotation(package.PackageId, info, rotation, jobDefinition, contractVersion);
                        }

                        var identity = new RotationIdentity(package.PackageId, info.RotationId);
                        exported.Add(new ExportedAcrPackage(
                            folderName,
                            folder,
                            entryDll,
                            identity,
                            info,
                            primaryJob,
                            manifest)
                        {
                            ApiDocument = apiDocument,
                            IsPrimaryRotation = isPrimaryRotation,
                            ActionKeysToCanonicalIds = actionKeysMap,
                            Localization = asmLoc,
                        });
                        isPrimaryRotation = false;
                    }
                }
            }
            finally
            {
                alc.Unload();
            }
        }

        return exported;
    }

    // 与宿主 DLL 校验（RotationCandidateValidator）同口径：读取程序集自定义特性的命名参数。
    // 未写 ContractVersion 的旧包按 v1（不能用实例化特性的属性初值 Current=3，否则旧包会被误报成新契约）。
    private static int ResolveDeclaredContractVersion(Assembly assembly)
    {
        foreach (var attribute in assembly.GetCustomAttributesData())
        {
            if (attribute.AttributeType != typeof(CombatRoutinePackageAttribute))
                continue;
            foreach (var named in attribute.NamedArguments)
            {
                if (string.Equals(named.MemberName, nameof(CombatRoutinePackageAttribute.ContractVersion), StringComparison.Ordinal)
                    && named.TypedValue.Value is int declaredVersion)
                    return declaredVersion;
            }

            return 1;
        }

        // 无特性（测试兼容动态程序集）与 DLL 校验一致按 v1。
        return 1;
    }

    private static IReadOnlyDictionary<string, uint>? ExtractActionKeyMap(ActionCatalog? catalog)
    {
        if (catalog is null || catalog.Entries.Count == 0)
            return null;

        var map = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (var entry in catalog.Entries)
        {
            if (entry.CanonicalId > 0 && !string.IsNullOrWhiteSpace(entry.Key.Value))
                map[entry.Key.Value] = entry.CanonicalId;
        }
        return map.Count > 0 ? map : null;
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? LoadEmbeddedLocalization(Assembly asm)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var resName in asm.GetManifestResourceNames())
        {
            string? locale = null;
            if (resName.EndsWith(".loc.zh-cn.json", StringComparison.OrdinalIgnoreCase))
                locale = TimelineLocale.ZhCn;
            else if (resName.EndsWith(".loc.en.json", StringComparison.OrdinalIgnoreCase))
                locale = TimelineLocale.En;
            else
                continue;

            try
            {
                using var stream = asm.GetManifestResourceStream(resName);
                if (stream is null)
                    continue;
                var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
                if (dict is { Count: > 0 })
                    result[locale] = dict;
            }
            catch
            {
            }
        }

        return result.Count > 0 ? result : null;
    }

    private static IReadOnlyList<ExportedAcrPackage> FilterPackages(IReadOnlyList<ExportedAcrPackage> packages, string? acrFilter)
    {
        if (string.IsNullOrWhiteSpace(acrFilter))
            return packages;

        return packages
            .Where(p => string.Equals(p.Info.RotationId.Value, acrFilter, StringComparison.OrdinalIgnoreCase)
                     || string.Equals(p.FolderName, acrFilter, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    private static string ComputeAcrDirectoryFingerprint(List<string> folders)
    {
        var sb = new StringBuilder();
        foreach (var folder in folders)
        {
            var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
            var entryDll = Path.Combine(folder, folderName + ".dll");
            var fi = new FileInfo(entryDll);
            sb.Append(folderName)
              .Append('|')
              .Append(fi.Exists ? fi.LastWriteTimeUtc.Ticks : 0L)
              .Append('|')
              .Append(fi.Exists ? fi.Length : -1L)
              .Append(';');
        }

        return sb.ToString();
    }

    private sealed record CachedAcrDirectoryExport(string Fingerprint, IReadOnlyList<ExportedAcrPackage> Packages);

    /// <summary>序列化能力清单为 JSON。</summary>
    public static string SerializeManifest(AcrCapabilityManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return JsonSerializer.Serialize(manifest, JsonOptions);
    }

    /// <summary>从 JSON 反序列化能力清单。</summary>
    public static AcrCapabilityManifest DeserializeManifest(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var manifest = JsonSerializer.Deserialize<AcrCapabilityManifest>(json, JsonOptions)
            ?? throw new FormatException("Invalid capability manifest JSON.");
        if (string.IsNullOrWhiteSpace(manifest.AcrId))
            throw new FormatException("Capability manifest is missing acrId.");
        return manifest;
    }

    /// <summary>按优先级解析指定 <paramref name="acrId"/> 的能力清单。</summary>
    public static AcrCapabilityManifest? ResolveManifestForAcr(
        string acrId,
        string? capabilitiesPath,
        string? acrDir,
        Action<string>? warn = null)
    {
        if (!string.IsNullOrWhiteSpace(capabilitiesPath))
        {
            var resolved = TryLoadFromCapabilitiesPath(capabilitiesPath, acrId);
            if (resolved is not null)
                return resolved;
        }

        var acrResolvedDir = TryResolveAcrDirectory(acrDir);
        if (acrResolvedDir is not null)
        {
            var exported = ExportFromAcrDirectory(acrResolvedDir, acrId, warn);
            if (exported.Count > 0)
                return exported[0].Manifest;
        }

        // 回退检查打包随附的 capabilities/ 目录。
        foreach (var capDir in new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "capabilities"),
            Path.Combine(AppContext.BaseDirectory, "capabilities"),
            Path.Combine(AppContext.BaseDirectory, "..", "capabilities"),
        })
        {
            if (Directory.Exists(capDir))
            {
                var found = TryLoadFromCapabilitiesPath(capDir, acrId);
                if (found is not null)
                    return found;
            }
        }

        return null;
    }

    private static AcrCapabilityManifest? TryLoadFromCapabilitiesPath(string path, string acrId)
    {
        var fullPath = Path.GetFullPath(path);
        if (File.Exists(fullPath))
        {
            var manifest = DeserializeManifest(File.ReadAllText(fullPath));
            return string.Equals(manifest.AcrId, acrId, StringComparison.Ordinal) ? manifest : null;
        }

        if (!Directory.Exists(fullPath))
            return null;

        var directFile = Path.Combine(fullPath, $"acr-capabilities.{acrId}.json");
        if (File.Exists(directFile))
            return DeserializeManifest(File.ReadAllText(directFile));

        foreach (var file in Directory.EnumerateFiles(fullPath, "*.json", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var manifest = DeserializeManifest(File.ReadAllText(file));
                if (string.Equals(manifest.AcrId, acrId, StringComparison.Ordinal))
                    return manifest;
            }
            catch (Exception ex) when (ex is JsonException or FormatException)
            {
                // 跳过非能力清单 JSON 文件。
            }
        }

        return null;
    }

    private static bool HasAnyAcrFolder(string dir)
    {
        var selfName = Path.GetFileName(Path.TrimEndingDirectorySeparator(dir));
        if (File.Exists(Path.Combine(dir, selfName + ".dll")))
            return true;

        foreach (var sub in Directory.EnumerateDirectories(dir))
        {
            var name = Path.GetFileName(sub);
            if (File.Exists(Path.Combine(sub, name + ".dll")))
                return true;
        }

        return false;
    }

    private static List<string> DiscoverAcrFolders(string acrDir)
    {
        var result = new List<string>();
        var selfName = Path.GetFileName(Path.TrimEndingDirectorySeparator(acrDir));
        if (File.Exists(Path.Combine(acrDir, selfName + ".dll")))
        {
            result.Add(acrDir);
            return result;
        }

        foreach (var sub in Directory.EnumerateDirectories(acrDir).OrderBy(static d => d, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(sub);
            if (File.Exists(Path.Combine(sub, name + ".dll")))
                result.Add(sub);
        }

        return result;
    }
}
