namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// ACR 仓库根的发现。宿主测试有一份同名工具，但两边认的 sln 不同：这里认 `AEAssist.ACR.sln`。
/// </summary>
public static class RepositoryRoots
{
    /// <summary>从测试输出目录向上找 ACR 解决方案；找不到就让测试失败，别静默跳过。</summary>
    public static string Find()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AEAssist.ACR.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("AEAssist.ACR.sln not found above " + AppContext.BaseDirectory);
    }

    /// <summary>官方内容包根（Pack v2）：<c>&lt;repo&gt;/data/packs/_official</c>。</summary>
    public static string PackRoot => Path.Combine(Path.GetDirectoryName(Find())!, "data", "packs", "_official");

    /// <summary>官方内容包副本资产根（Pack v2）：<c>&lt;repo&gt;/data/packs/_official/duties</c>。</summary>
    public static string PackDutiesRoot => Path.Combine(PackRoot, "duties");

    /// <summary>官方内容包全局多语言游戏词典：<c>&lt;repo&gt;/data/packs/_official/global/i18n/game-dict.json</c>。</summary>
    public static string PackGameDictPath => Path.Combine(PackRoot, "global", "i18n", "game-dict.json");

    /// <summary>官方内容包指定副本的副本轴路径：<c>duties/&lt;dutyKey&gt;/timeline/encounter.json</c>。</summary>
    public static string DutyEncounterPath(string dutyKey)
        => Path.Combine(PackDutiesRoot, dutyKey, "timeline", "encounter.json");

    /// <summary>官方内容包指定副本与 ACR 的职业轴目录：<c>duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;</c>。</summary>
    public static string DutyJobDirectory(string dutyKey, string acrId)
        => Path.Combine(PackDutiesRoot, dutyKey, "timeline", "jobs", acrId);

    /// <summary>官方内容包指定副本与 ACR 的职业轴路径：<c>duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;/&lt;dutyKey&gt;.job.json</c>。</summary>
    public static string DutyJobPath(string dutyKey, string acrId)
        => Path.Combine(DutyJobDirectory(dutyKey, acrId), $"{dutyKey}.job.json");

    /// <summary>
    /// 找一个含 `Output/&lt;配置&gt;/ACR` 的目录：本仓开发时 ACR 包落在宿主仓根的
    /// `Output/Debug|Release/ACR/`，独立成仓后就在 ACR 仓自己根下，两种布局都要认。
    /// </summary>
    public static string OutputRoot()
    {
        var acrRoot = Find();
        foreach (var candidate in new[] { acrRoot, Path.GetDirectoryName(acrRoot) })
        {
            if (candidate is not null && Directory.Exists(Path.Combine(candidate, "Output", Configuration, "ACR")))
            {
                return candidate;
            }
        }

        return acrRoot;
    }

    /// <summary>宿主夹具目录（构建期复制到输出目录的 <c>host-fixtures/</c>）。</summary>
    public static string HostFixtures => Path.Combine(AppContext.BaseDirectory, "host-fixtures");

    /// <summary>宿主 Boss 副本轴夹具目录。</summary>
    public static string HostSchedulesDirectory => Path.Combine(HostFixtures, "Schedules");

    /// <summary>
    /// 测试程序集所在配置（Debug / Release）。ACR 包与日志都按配置分目录，
    /// 所以读产物之前要先知道自己这一份是哪一档。
    /// </summary>
    public static string Configuration
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                if (directory.Name is "Debug" or "Release")
                {
                    return directory.Name;
                }

                directory = directory.Parent;
            }

            return "Release";
        }
    }
}
