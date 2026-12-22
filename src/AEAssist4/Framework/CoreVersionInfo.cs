using System.Reflection;

namespace AEAssist4.Framework;

// 读取当前加载的 Core 程序集展示版本与构建日期。
internal sealed record CoreVersionInfo(string DisplayText, string VersionNumber, bool IsDebug)
{
    public static CoreVersionInfo Create()
    {
        var assembly = typeof(CoreVersionInfo).Assembly;
        var build = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        var date = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "BuildDate")?.Value;
#if DEBUG
        const bool debug = true;
#else
        const bool debug = false;
#endif
        return new(Format(build, debug, date), build, debug);
    }

    internal static string Format(string version, bool debug, string? date)
    {
        var label = debug ? $"v{version} Debug" : $"v{version}";
        return string.IsNullOrEmpty(date) ? label : $"{label} · {date}";
    }
}
