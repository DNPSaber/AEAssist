using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Repository;

/// <summary>外部时间轴仓库的探查/安装状态。</summary>
public enum TimelineRepositoryState : byte
{
    /// <summary>尚未探查。</summary>
    Idle,
    /// <summary>正在拉取清单。</summary>
    Probing,
    /// <summary>清单有效，可安装。</summary>
    Ready,
    /// <summary>正在下载或替换本地仓库目录。</summary>
    Installing,
    /// <summary>本地已是该版本。</summary>
    Installed,
    /// <summary>本地已安装但远端版本不同。</summary>
    UpdateAvailable,
    /// <summary>探查或安装失败。</summary>
    Failed,
}

/// <summary>单条外部时间轴仓库源的不可变界面状态。</summary>
/// <param name="Url">归一化后的仓库地址。</param>
/// <param name="Label">用户填写的备注名。</param>
/// <param name="RepositoryId">清单中的仓库 id；未探查成功时为 <c>null</c>。</param>
/// <param name="DisplayName">清单中的显示名。</param>
/// <param name="RemoteVersion">远端清单版本。</param>
/// <param name="LocalVersion">本地仓库清单版本。</param>
/// <param name="Installed">本地是否已安装该仓库。</param>
/// <param name="HasUpdate">本地已安装且远端版本不同。</param>
/// <param name="State">当前状态。</param>
/// <param name="Error">失败原因（英文，供日志与工具提示）。</param>
/// <param name="DisplayNameI18n">清单中的多语言显示名映射。</param>
public sealed record TimelineRepositorySourceState(
    string Url,
    string Label,
    string? RepositoryId,
    string? DisplayName,
    string? RemoteVersion,
    string? LocalVersion,
    bool Installed,
    bool HasUpdate,
    TimelineRepositoryState State,
    string? Error,
    IReadOnlyDictionary<string, string>? DisplayNameI18n = null)
{
    /// <summary>按指定界面语言解析仓库显示名（优先 <c>displayNameI18n</c> → <c>displayName</c> → <see cref="Label"/>）。</summary>
    public string GetDisplayName(string? lang)
    {
        var resolved = TimelineLocale.Resolve(DisplayNameI18n, DisplayName, lang);
        return string.IsNullOrWhiteSpace(resolved) ? Label : resolved;
    }
}

/// <summary>外部时间轴仓库服务的不可变快照。</summary>
public sealed record TimelineRepositorySnapshot(IReadOnlyList<TimelineRepositorySourceState> Sources)
{
    /// <summary>空快照。</summary>
    public static readonly TimelineRepositorySnapshot Empty = new([]);
}
