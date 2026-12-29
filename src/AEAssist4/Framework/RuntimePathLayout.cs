namespace AEAssist4.Framework;

/// <summary>
/// 宿主运行时路径布局：统一解析插件安装目录（只读内置内容：Core、Resources、内置 ACR 与内置 Packs）
/// 与持久化用户数据目录（生产布局默认位于 <c>pluginConfigs/AEAssist4/</c>，可通过 <c>Configuration.DataRootOverride</c> 覆盖：
/// Log、用户/第三方 ACR、Packs 与外部编辑器 Tools），避免 Dalamud 按版本号更新插件目录时覆盖用户数据。
/// 开发布局（<c>Output/&lt;Debug|Release&gt;/AEAssist4</c> 且未设置覆盖根目录）保持原有兄弟目录布局。
/// 官方内容包位于 <c>Packs/_official</c>（Pack v2 正文 <c>global/</c>、<c>duties/</c>、<c>index/</c>）；不再存在旧 <c>Duties/</c>、<c>Timelines/</c> 根。
/// </summary>
public sealed record RuntimePathLayout(
    string RuntimeRoot,
    string CoreDirectory,
    string ResourcesDirectory,
    string AcrRootDirectory,
    string TimelineSkillsDirectory,
    string LogDirectory,
    string PacksDirectory,
    string? BundledAcrRootDirectory = null,
    string? ToolsDirectory = null,
    string? DataRootDirectory = null,
    string? BundledPacksDirectory = null,
    string? DutyFlowReposDirectoryOverride = null)
{
    /// <summary>当前生效的数据根目录（非空；用于展示、快捷打开及判断覆写目录是否变更）。</summary>
    public string EffectiveDataRootDirectory =>
        !string.IsNullOrWhiteSpace(DataRootDirectory)
            ? DataRootDirectory
            : Path.GetDirectoryName(LogDirectory) ?? RuntimeRoot;

    /// <summary>第三方亲信/副本流程配置仓库根目录（生产默认 <c>pluginConfigs/AEAssist4/DutyFlowRepos</c>，开发布局 <c>Output/&lt;Config&gt;/DutyFlowRepos</c>）。</summary>
    public string DutyFlowReposDirectory =>
        !string.IsNullOrWhiteSpace(DutyFlowReposDirectoryOverride)
            ? DutyFlowReposDirectoryOverride
            : Path.Combine(
                Path.GetDirectoryName(NormalizeDirectoryPath(PacksDirectory)) ?? EffectiveDataRootDirectory,
                "DutyFlowRepos");

    /// <summary>内置只读 Packs 下的官方包目录；开发布局/无独立内置目录时为 null。</summary>
    public string? BundledOfficialPackDirectory =>
        string.IsNullOrWhiteSpace(BundledPacksDirectory)
            ? null
            : Path.Combine(BundledPacksDirectory, "_official");

    /// <summary>用户可写 Packs 下的官方包目录（开发布局即真实官方包位置；生产通常由内置目录提供）。</summary>
    public string UserOfficialPackDirectory => Path.Combine(PacksDirectory, "_official");

    /// <summary>解析官方包目录：优先内置 <c>Packs/_official</c>（存在 pack.json），否则用户 <c>Packs/_official</c>；都无时返回内置（或用户）候选路径。</summary>
    public string OfficialPackDirectory => ResolveOfficialPackDirectory();

    /// <summary>用户本地可写内容包目录（<c>Packs/local</c>；仅在写入或显式打开目录时创建，不随插件更新覆盖）。</summary>
    public string LocalPackDirectory => Path.Combine(PacksDirectory, "local");

    /// <summary>官方内容包内的全局共享表目录（<c>Packs/_official/global</c>）。</summary>
    public string OfficialGlobalDirectory => Path.Combine(ResolveOfficialPackDirectory(), "global");

    /// <summary>官方内容包内的 duties 根（<c>Packs/_official/duties</c>）。</summary>
    public string OfficialDutiesDirectory => Path.Combine(ResolveOfficialPackDirectory(), "duties");

    /// <summary>独立编辑器（Studio）与默认录制的可写工作区根目录（<c>{DataRoot}/StudioWorkspace</c>）。</summary>
    public string StudioWorkspaceDirectory => Path.Combine(EffectiveDataRootDirectory, "StudioWorkspace");

    /// <summary>旧版用户本地可写 duties 根（<c>Packs/local/duties</c>）；仅用于迁移检测，运行时不再自动加载。</summary>
    public string LocalDutiesDirectory => Path.Combine(PacksDirectory, "local", "duties");

    /// <summary>解析官方包目录（见 <see cref="OfficialPackDirectory"/>）。</summary>
    public string ResolveOfficialPackDirectory()
    {
        var bundled = BundledOfficialPackDirectory;
        if (!string.IsNullOrWhiteSpace(bundled) && File.Exists(Path.Combine(bundled, "pack.json")))
            return bundled;
        var user = UserOfficialPackDirectory;
        if (File.Exists(Path.Combine(user, "pack.json")))
            return user;
        return bundled ?? user;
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
        string timelineSkillsDirectory;
        string? toolsDirectory;
        string logDirectory;
        string dataRootDirectory;
        string packsDirectory;
        string? bundledPacksDirectory;
        string dutyFlowReposDirectory;

        if (isDevLayout && overrideRoot is null)
        {
            acrRootDirectory = ResolveAcrRootDirectory(runtimeRoot, pluginConfigDirectory: null);
            bundledAcrRootDirectory = null;
            timelineSkillsDirectory = ResolveTimelineSkillsDirectory(runtimeRoot);
            toolsDirectory = null;
            logDirectory = ResolveLogDirectory(runtimeRoot, pluginConfigDirectory: null);
            dataRootDirectory = configDir ?? Directory.GetParent(runtimeRoot)?.FullName ?? runtimeRoot;
            // 开发布局：Output/<Config>/Packs（stage 脚本铺官方包 _official 与 global/duties/index 正文）。
            var devParent = Directory.GetParent(runtimeRoot)?.FullName ?? runtimeRoot;
            packsDirectory = Path.Combine(devParent, "Packs");
            bundledPacksDirectory = null;
            dutyFlowReposDirectory = Path.Combine(devParent, "DutyFlowRepos");
        }
        else if ((overrideRoot ?? configDir) is { } effectiveDataRoot)
        {
            dataRootDirectory = effectiveDataRoot;

            acrRootDirectory = Path.Combine(effectiveDataRoot, "ACR");
            var bundledAcr = ResolveBundledSiblingDirectory(runtimeRoot, "ACR");
            bundledAcrRootDirectory = string.Equals(bundledAcr, acrRootDirectory, StringComparison.OrdinalIgnoreCase)
                ? null
                : bundledAcr;

            packsDirectory = Path.Combine(effectiveDataRoot, "Packs");
            var bundledPacks = ResolveBundledSiblingDirectory(runtimeRoot, "Packs");
            bundledPacksDirectory = string.Equals(bundledPacks, packsDirectory, StringComparison.OrdinalIgnoreCase)
                ? null
                : bundledPacks;

            dutyFlowReposDirectory = Path.Combine(effectiveDataRoot, "DutyFlowRepos");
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
            timelineSkillsDirectory = ResolveTimelineSkillsDirectory(runtimeRoot);
            toolsDirectory = null;
            logDirectory = Path.Combine(runtimeRoot, "Log");
            packsDirectory = Path.Combine(runtimeRoot, "Packs");
            bundledPacksDirectory = null;
            dutyFlowReposDirectory = Path.Combine(runtimeRoot, "DutyFlowRepos");
        }

        return new RuntimePathLayout(
            runtimeRoot,
            coreDirectory,
            resourcesDirectory,
            acrRootDirectory,
            timelineSkillsDirectory,
            logDirectory,
            packsDirectory,
            bundledAcrRootDirectory,
            toolsDirectory,
            dataRootDirectory,
            bundledPacksDirectory,
            dutyFlowReposDirectory);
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
