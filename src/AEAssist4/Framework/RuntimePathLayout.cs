namespace AEAssist4.Framework;

/// <summary>
/// 宿主运行时路径布局：统一解析插件安装目录（只读内置内容：Core、Resources、内置 ACR、基线 Timelines 与内置 Duties）
/// 与持久化用户数据目录（生产布局默认位于 <c>pluginConfigs/AEAssist4/</c>，可通过 <c>Configuration.DataRootOverride</c> 覆盖：
/// Log、用户/第三方 ACR、时间轴、流程/机制与外部编辑器 Tools），避免 Dalamud 按版本号更新插件目录时覆盖用户数据。
/// 开发布局（<c>Output/&lt;Debug|Release&gt;/AEAssist4</c> 且未设置覆盖根目录）保持原有兄弟目录布局。
/// </summary>
public sealed record RuntimePathLayout(
    string RuntimeRoot,
    string CoreDirectory,
    string ResourcesDirectory,
    string AcrRootDirectory,
    string TimelineSkillsDirectory,
    string TimelinesDirectory,
    string LogDirectory,
    string DutiesDirectory,
    string? BundledAcrRootDirectory = null,
    string? BundledTimelinesDirectory = null,
    string? BundledDutiesDirectory = null,
    string? ToolsDirectory = null,
    string? DataRootDirectory = null)
{
    /// <summary>当前生效的数据根目录（非空；用于展示、快捷打开及判断覆写目录是否变更）。</summary>
    public string EffectiveDataRootDirectory =>
        !string.IsNullOrWhiteSpace(DataRootDirectory)
            ? DataRootDirectory
            : Path.GetDirectoryName(LogDirectory) ?? RuntimeRoot;

    /// <summary>兼容旧版 7 参数构造：自动按运行时根目录解析 <see cref="DutiesDirectory"/>。</summary>
    public RuntimePathLayout(
        string RuntimeRoot,
        string CoreDirectory,
        string ResourcesDirectory,
        string AcrRootDirectory,
        string TimelineSkillsDirectory,
        string TimelinesDirectory,
        string LogDirectory)
        : this(
            RuntimeRoot,
            CoreDirectory,
            ResourcesDirectory,
            AcrRootDirectory,
            TimelineSkillsDirectory,
            TimelinesDirectory,
            LogDirectory,
            ResolveDutiesDirectory(RuntimeRoot))
    {
    }

    /// <summary>按插件程序集所在目录、插件配置目录与可选自定义用户数据根解析统一路径布局。</summary>
    public static RuntimePathLayout Resolve(
        string? assemblyDirectory,
        string? pluginConfigDirectory,
        string? dataRootOverride = null)
    {
        var rawRoot = !string.IsNullOrWhiteSpace(assemblyDirectory)
            ? assemblyDirectory
            : ResolveFallbackAssemblyDirectory();

        var runtimeRoot = NormalizeDirectoryPath(Path.GetFullPath(rawRoot));
        var configDir = TryNormalizeRootedDirectory(pluginConfigDirectory);
        var overrideRoot = TryNormalizeRootedDirectory(dataRootOverride);
        var isDevLayout = IsDevLayout(runtimeRoot);

        var coreDirectory = ResolveCoreDirectory(runtimeRoot);
        var resourcesDirectory = ResolveResourcesDirectory(runtimeRoot, coreDirectory);

        string acrRootDirectory;
        string? bundledAcrRootDirectory;
        string timelinesDirectory;
        string? bundledTimelinesDirectory;
        string dutiesDirectory;
        string? bundledDutiesDirectory;
        string timelineSkillsDirectory;
        string? toolsDirectory;
        string logDirectory;
        string dataRootDirectory;

        if (isDevLayout && overrideRoot is null)
        {
            acrRootDirectory = ResolveAcrRootDirectory(runtimeRoot, pluginConfigDirectory: null);
            bundledAcrRootDirectory = null;
            timelinesDirectory = ResolveTimelinesDirectory(runtimeRoot, pluginConfigDirectory: null);
            bundledTimelinesDirectory = null;
            dutiesDirectory = ResolveDutiesDirectory(runtimeRoot);
            bundledDutiesDirectory = null;
            timelineSkillsDirectory = ResolveTimelineSkillsDirectory(runtimeRoot);
            toolsDirectory = null;
            logDirectory = ResolveLogDirectory(runtimeRoot, pluginConfigDirectory: null);
            dataRootDirectory = configDir ?? Directory.GetParent(runtimeRoot)?.FullName ?? runtimeRoot;
        }
        else if ((overrideRoot ?? configDir) is { } effectiveDataRoot)
        {
            dataRootDirectory = effectiveDataRoot;

            acrRootDirectory = Path.Combine(effectiveDataRoot, "ACR");
            var bundledAcr = ResolveBundledSiblingDirectory(runtimeRoot, "ACR");
            bundledAcrRootDirectory = string.Equals(bundledAcr, acrRootDirectory, StringComparison.OrdinalIgnoreCase)
                ? null
                : bundledAcr;

            timelinesDirectory = Path.Combine(effectiveDataRoot, "Timelines");
            var bundledTimelines = ResolveBundledSiblingDirectory(runtimeRoot, "Timelines");
            bundledTimelinesDirectory = string.Equals(bundledTimelines, timelinesDirectory, StringComparison.OrdinalIgnoreCase)
                ? null
                : bundledTimelines;

            dutiesDirectory = Path.Combine(effectiveDataRoot, "Duties");
            var bundledDuties = ResolveDutiesDirectory(runtimeRoot);
            bundledDutiesDirectory = string.Equals(bundledDuties, dutiesDirectory, StringComparison.OrdinalIgnoreCase)
                ? null
                : bundledDuties;

            logDirectory = Path.Combine(effectiveDataRoot, "Log");

            if (string.Equals(effectiveDataRoot, runtimeRoot, StringComparison.OrdinalIgnoreCase))
            {
                toolsDirectory = null;
                timelineSkillsDirectory = ResolveTimelineSkillsDirectory(runtimeRoot);
            }
            else
            {
                toolsDirectory = Path.Combine(effectiveDataRoot, "Tools");
                timelineSkillsDirectory = Path.Combine(toolsDirectory, "TimelineSkills");
            }
        }
        else
        {
            dataRootDirectory = runtimeRoot;
            acrRootDirectory = Path.Combine(runtimeRoot, "ACR");
            bundledAcrRootDirectory = null;
            timelinesDirectory = Path.Combine(runtimeRoot, "Timelines");
            bundledTimelinesDirectory = null;
            dutiesDirectory = ResolveDutiesDirectory(runtimeRoot);
            bundledDutiesDirectory = null;
            timelineSkillsDirectory = ResolveTimelineSkillsDirectory(runtimeRoot);
            toolsDirectory = null;
            logDirectory = Path.Combine(runtimeRoot, "Log");
        }

        return new RuntimePathLayout(
            runtimeRoot,
            coreDirectory,
            resourcesDirectory,
            acrRootDirectory,
            timelineSkillsDirectory,
            timelinesDirectory,
            logDirectory,
            dutiesDirectory,
            bundledAcrRootDirectory,
            bundledTimelinesDirectory,
            bundledDutiesDirectory,
            toolsDirectory,
            dataRootDirectory);
    }

    /// <summary>
    /// 解析 Duties 数据目录：优先取运行时根目录下的 <c>Duties</c>，
    /// 其次识别 <c>Output/&lt;Cfg&gt;/</c> 开发布局兄弟目录；若位于源码仓库开发输出目录且存在 <c>data/duties</c>，
    /// 则回退到仓库内的 <c>data/duties</c>。
    /// </summary>
    public static string ResolveDutiesDirectory(string runtimeRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeRoot);

        var normalized = NormalizeDirectoryPath(Path.GetFullPath(runtimeRoot));
        var direct = Path.Combine(normalized, "Duties");
        if (Directory.Exists(direct))
            return direct;

        var parent = Directory.GetParent(normalized);
        if (parent is not null && IsBuildConfigurationDirectory(parent.Name))
        {
            var devSibling = Path.Combine(parent.FullName, "Duties");
            if (Directory.Exists(devSibling))
                return devSibling;

            var outputDir = parent.Parent;
            var repoRoot = outputDir?.Parent;
            if (outputDir is not null
                && string.Equals(outputDir.Name, "Output", StringComparison.OrdinalIgnoreCase)
                && repoRoot is not null
                && File.Exists(Path.Combine(repoRoot.FullName, "AEAssist4.sln")))
            {
                var repoDuties = Path.Combine(repoRoot.FullName, "data", "duties");
                if (Directory.Exists(repoDuties))
                    return repoDuties;
            }

            return devSibling;
        }

        return direct;
    }

    /// <summary>
    /// 解析 TimelineSkills 目录：优先取运行时根目录下的 <c>TimelineSkills</c>，
    /// 其次识别 <c>Output/&lt;Cfg&gt;/</c> 开发布局。
    /// </summary>
    public static string ResolveTimelineSkillsDirectory(string runtimeRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeRoot);

        var normalized = NormalizeDirectoryPath(Path.GetFullPath(runtimeRoot));
        var direct = Path.Combine(normalized, "TimelineSkills");
        if (Directory.Exists(direct))
            return direct;

        var parent = Directory.GetParent(normalized);
        if (parent is not null && IsBuildConfigurationDirectory(parent.Name))
            return Path.Combine(parent.FullName, "TimelineSkills");

        return direct;
    }

    /// <summary>
    /// 解析可写时间轴根目录：开发布局取 <c>Output/&lt;Cfg&gt;/Timelines</c>（或直接子目录）；
    /// 生产布局在插件配置目录可用时落 <c>{pluginConfigDirectory}/Timelines</c>，避免 Dalamud 升级清空第三方/自建时间轴。
    /// </summary>
    public static string ResolveTimelinesDirectory(string runtimeRoot, string? pluginConfigDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeRoot);

        var normalized = NormalizeDirectoryPath(Path.GetFullPath(runtimeRoot));
        var parent = Directory.GetParent(normalized);
        if (parent is not null && IsBuildConfigurationDirectory(parent.Name))
        {
            var devDirect = Path.Combine(normalized, "Timelines");
            if (Directory.Exists(devDirect))
                return devDirect;

            return Path.Combine(parent.FullName, "Timelines");
        }

        if (!string.IsNullOrWhiteSpace(pluginConfigDirectory))
            return Path.Combine(NormalizeDirectoryPath(Path.GetFullPath(pluginConfigDirectory)), "Timelines");

        return Path.Combine(normalized, "Timelines");
    }

    /// <summary>
    /// 解析可写 ACR 根目录：开发布局取 <c>Output/&lt;Cfg&gt;/ACR</c>（或直接子目录）；
    /// 生产布局在插件配置目录可用时落 <c>{pluginConfigDirectory}/ACR</c>，避免 Dalamud 升级清空外部 ACR。
    /// </summary>
    public static string ResolveAcrRootDirectory(string baseDirectory, string? pluginConfigDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

        var normalized = NormalizeDirectoryPath(Path.GetFullPath(baseDirectory));
        var parent = Directory.GetParent(normalized);
        if (parent is not null && IsBuildConfigurationDirectory(parent.Name))
        {
            var devDirect = Path.Combine(normalized, "ACR");
            if (Directory.Exists(devDirect))
                return devDirect;

            return Path.Combine(parent.FullName, "ACR");
        }

        if (!string.IsNullOrWhiteSpace(pluginConfigDirectory))
            return Path.Combine(NormalizeDirectoryPath(Path.GetFullPath(pluginConfigDirectory)), "ACR");

        return Path.Combine(normalized, "ACR");
    }

    /// <summary>定位 Core 主程序集文件：优先探测平铺 <c>AEAssist4.dll</c>，仅在不存在时回退旧式 <c>Core/</c> 与程序集反射路径。</summary>
    public static string? ResolveCoreAssemblyFilePath(string? baseDir, string? assemblyLocation)
    {
        if (!string.IsNullOrWhiteSpace(baseDir))
        {
            var normalized = NormalizeDirectoryPath(baseDir);
            var directCorePath = Path.Combine(normalized, "AEAssist4.dll");
            if (File.Exists(directCorePath))
                return directCorePath;

            var legacySubdirPath = Path.Combine(normalized, "Core", "AEAssist4.dll");
            if (File.Exists(legacySubdirPath))
                return legacySubdirPath;
        }

        if (!string.IsNullOrWhiteSpace(assemblyLocation) && File.Exists(assemblyLocation))
            return assemblyLocation;

        var reflectedLocation = typeof(CoreEntry).Assembly.Location;
        return !string.IsNullOrEmpty(reflectedLocation) && File.Exists(reflectedLocation)
            ? reflectedLocation
            : null;
    }

    private static string ResolveFallbackAssemblyDirectory()
    {
        var locationDir = Path.GetDirectoryName(typeof(CoreEntry).Assembly.Location);
        return !string.IsNullOrWhiteSpace(locationDir) ? locationDir : AppContext.BaseDirectory;
    }

    // 标准 Dalamud 插件下 `AEAssist4.dll` 直接平铺在插件根目录；
    // 仅当根目录不存在 `AEAssist4.dll` 且存在旧式 `Core/AEAssist4.dll` 时回退。
    private static string ResolveCoreDirectory(string runtimeRoot)
    {
        if (File.Exists(Path.Combine(runtimeRoot, "AEAssist4.dll")))
            return runtimeRoot;

        var legacyCoreDir = Path.Combine(runtimeRoot, "Core");
        if (File.Exists(Path.Combine(legacyCoreDir, "AEAssist4.dll")))
            return legacyCoreDir;

        return runtimeRoot;
    }

    private static string ResolveResourcesDirectory(string runtimeRoot, string coreDirectory)
    {
        var direct = Path.Combine(runtimeRoot, "Resources");
        if (Directory.Exists(direct))
            return direct;

        var inCore = Path.Combine(coreDirectory, "Resources");
        if (Directory.Exists(inCore))
            return inCore;

        return direct;
    }

    private static string ResolveLogDirectory(string runtimeRoot, string? pluginConfigDirectory)
    {
        var parent = Directory.GetParent(runtimeRoot);
        if (parent is not null && IsBuildConfigurationDirectory(parent.Name))
            return Path.Combine(parent.FullName, "Log", new DirectoryInfo(runtimeRoot).Name);

        if (!string.IsNullOrWhiteSpace(pluginConfigDirectory))
            return Path.Combine(NormalizeDirectoryPath(Path.GetFullPath(pluginConfigDirectory)), "Log");

        return Path.Combine(runtimeRoot, "Log");
    }

    /// <summary>校验并规范化绝对路径；为空、相对路径或格式非法时返回 null。</summary>
    public static string? TryNormalizeRootedDirectory(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            return null;

        var trimmed = rawPath.Trim();
        if (!Path.IsPathRooted(trimmed))
            return null;

        try
        {
            return NormalizeDirectoryPath(Path.GetFullPath(trimmed));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static string ResolveBundledSiblingDirectory(string runtimeRoot, string folderName)
    {
        var direct = Path.Combine(runtimeRoot, folderName);
        if (Directory.Exists(direct))
            return direct;

        var parent = Directory.GetParent(runtimeRoot);
        if (parent is not null && IsBuildConfigurationDirectory(parent.Name))
            return Path.Combine(parent.FullName, folderName);

        return direct;
    }

    private static bool IsDevLayout(string runtimeRoot)
        => Directory.GetParent(runtimeRoot) is { } parent && IsBuildConfigurationDirectory(parent.Name);

    private static bool IsBuildConfigurationDirectory(string name) => name is "Debug" or "Release";

    private static string NormalizeDirectoryPath(string path) => Path.TrimEndingDirectorySeparator(path);
}
