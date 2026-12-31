using AEAssist4.Framework.Async;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包本地导入与远程安全安装/更新服务契约。
/// </summary>
public interface IContentPackInstallService
{
    /// <summary>当前后台安装/更新任务状态的不可变快照。</summary>
    ContentPackInstallJobSnapshot JobStatus { get; }

    /// <summary>当前已检测到的远端可用更新（按 packId 大小写不敏感索引）。</summary>
    IReadOnlyDictionary<string, ContentPackUpdateInfo> AvailableUpdates { get; }

    /// <summary>后台安装/更新任务状态变更事件（若配置了调度器，在框架线程派发）。</summary>
    event Action<ContentPackInstallJobSnapshot>? JobStatusChanged;

    /// <summary>从本地 <c>.zip</c> 文件或内容包目录导入并原子安装。</summary>
    ContextFreeTask<ContentPackInstallResult> InstallFromLocalPathAsync(string zipOrDirectoryPath, CancellationToken ct = default);

    /// <summary>拉取并校验 <c>aeassist4-pack-index-v1</c> 远程索引。</summary>
    ContextFreeTask<ContentPackIndexFetchResult> FetchRemoteIndexAsync(string indexUrl, string? etag = null, CancellationToken ct = default);

    /// <summary>从远程归档 URL 安全下载、校验哈希与身份后原子安装。</summary>
    ContextFreeTask<ContentPackInstallResult> InstallFromRemoteArchiveAsync(
        string archiveUrl,
        string? expectedSha256,
        string? expectedSourceId,
        string? expectedPackManifestSha256 = null,
        string? indexUrl = null,
        CancellationToken ct = default);

    /// <summary>检查全部已追踪远程来源的可用更新。</summary>
    ContextFreeTask<ContentPackUpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default);

    /// <summary>下载并原子更新指定受管包至最近检测到的可用版本。</summary>
    ContextFreeTask<ContentPackInstallResult> UpdateInstalledPackAsync(string packId, CancellationToken ct = default);

    /// <summary>列出全部远程来源追踪记录。</summary>
    IReadOnlyList<ContentPackSourceTracking> ListTrackedSources();

    /// <summary>获取指定受管包的远程来源追踪记录。</summary>
    ContentPackSourceTracking? GetTrackedSource(string packId);

    /// <summary>移除指定受管包的远程来源追踪记录。</summary>
    bool RemoveTrackedSource(string packId);

    /// <summary>当前已配置的远程内容包仓库源快照列表（首次访问时惰性加载，不发起网络请求）。</summary>
    IReadOnlyList<ContentPackRepositorySourceSnapshot> RepositorySources { get; }

    /// <summary>仓库源列表或探查状态变更事件（若配置了调度器，在框架线程派发）。</summary>
    event Action? RepositorySourcesChanged;

    /// <summary>添加并持久化一条远程内容包仓库源，随后在后台发起清单探查。</summary>
    bool TryAddRepositorySource(string indexUrl, string? label, out string? error);

    /// <summary>移除指定远程内容包仓库源（不卸载已安装的受管包）。</summary>
    bool RemoveRepositorySource(string indexUrl);

    /// <summary>触发单个仓库源的后台清单探查。</summary>
    void ProbeRepositorySource(string indexUrl);

    /// <summary>触发全部已配置仓库源的后台清单探查。</summary>
    void ProbeAllRepositorySources();

    /// <summary>从指定已探查仓库源下载并安装单个配置包。</summary>
    ContextFreeTask<ContentPackInstallResult> InstallPackFromRepositoryAsync(
        string indexUrl,
        string packId,
        CancellationToken ct = default);
}
