using System.Reflection;

namespace AEAssist4.Framework;

// 读取当前加载的 Core 程序集展示版本、构建日期与可选 Git 短提交哈希。
public sealed record CoreVersionInfo(
    string DisplayText,
    string VersionNumber,
    bool IsDebug,
    string? BuildDate = null,
    string? GitCommit = null)
{
    public static CoreVersionInfo Create()
    {
        var assembly = typeof(CoreVersionInfo).Assembly;
        var build = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        var metadata = assembly.GetCustomAttributes<AssemblyMetadataAttribute>();
        string? date = null;
        string? commit = null;
        foreach (var item in metadata)
        {
            if (item.Key == "BuildDate" && !string.IsNullOrWhiteSpace(item.Value))
                date = item.Value.Trim();
            else if (item.Key == "GitCommit" && !string.IsNullOrWhiteSpace(item.Value))
                commit = item.Value.Trim();
        }
#if DEBUG
        const bool debug = true;
#else
        const bool debug = false;
#endif
        return new(Format(build, debug, date), build, debug, date, commit);
    }

    internal static string Format(string version, bool debug, string? date)
    {
        var label = debug ? $"v{version} Debug" : $"v{version}";
        return string.IsNullOrEmpty(date) ? label : $"{label} · {date}";
    }

    internal string FormatLogHeader(string? buildUtc = null)
    {
        var header = $"# AEAssist4 version={DisplayText} number={VersionNumber}";
        if (!string.IsNullOrWhiteSpace(GitCommit))
            header += $" commit={GitCommit}";
        if (!string.IsNullOrWhiteSpace(buildUtc) && buildUtc != "-")
            header += $" buildUtc={buildUtc}";
        return header;
    }
}
