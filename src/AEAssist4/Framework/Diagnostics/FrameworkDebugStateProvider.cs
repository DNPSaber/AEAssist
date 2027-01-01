using System.Text.Json.Nodes;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;

namespace AEAssist4.Framework.Diagnostics;

// 框架自身的调试投影（runtime section）：暴露构建目录、日志目录、程序集版本、日志级别与 RPC 状态。
// 直接读取 Core 引导状态而非模块服务，避免业务模块反向依赖框架引导细节。
[Service(typeof(IDebugStateProvider))]
public sealed class FrameworkDebugStateProvider(DebugRpcState state, RuntimePathLayout? pathLayout = null) : IDebugStateProvider
{
    private const string RuntimeSection = "runtime";

    // 版本从程序集读，**不写字面量**：写死的数字会在下一次发版之后安静地变成假话。
    // 它只到 `AssemblyVersion` 这一层，Debug 包与 Release 包的差别要靠 `baseDir` 看出来。
    private static readonly string CoreVersion = typeof(App).Assembly.GetName().Version?.ToString() ?? "unknown";

    public IReadOnlyList<DebugSectionInfo> Sections { get; } =
    [
        new(RuntimeSection, "Which build is running, where its log is, the current log level, and whether the debug endpoint itself is up.")
    ];

    public bool Project(string section, JsonObject target, DebugProjectionLimits limits)
    {
        if (section != RuntimeSection)
            return false;

        // 两个目录优先取 App/注入布局，**不在这里另拼一遍**：`Path.GetDirectoryName`
        // 之类的推导在 Loader 与模拟器下给出的不是同一个根，而"这是哪一份构建"正是靠它答的。
        target["baseDir"] = !string.IsNullOrEmpty(App.BaseDirectory)
            ? App.BaseDirectory
            : pathLayout?.RuntimeRoot ?? string.Empty;
        target["logDir"] = !string.IsNullOrEmpty(App.LogDirectory)
            ? App.LogDirectory
            : pathLayout?.LogDirectory ?? string.Empty;
        target["coreVersion"] = CoreVersion;
        // 级别写成枚举名不写数字：读的人要的是"Debug 还是 Info"，而投影不跑在热路径上。
        target["logLevel"] = CoreLogger.MinimumLevel.ToString();
        // 一次性读取不可变状态快照，避免并发 Start/Stop 时同一 JSON 内四字段撕裂。
        target["boundaryFailures"] = BoundaryDiagnostics.Snapshot(limits.MaxCollectionItems);
        var status = state.Status;
        target["rpc"] = new JsonObject
        {
            ["enabled"] = status.Enabled,
            ["bound"] = status.Bound,
            ["url"] = status.Url,
            ["failureReason"] = status.FailureReason
        };
        return true;
    }
}
