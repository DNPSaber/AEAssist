using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Scripting;

/// <summary>
/// 可回收的时间轴脚本加载上下文：
/// 仅共享受控契约程序集（<c>AEAssist4.CombatRoutine.Contracts</c>、<c>AEAssist4.Jobs</c>、<c>AEAssist4.Scripting</c>），
/// 显式拒绝 <c>AEAssist4</c> Core、<c>Dalamud</c> 与 <c>FFXIVClientStructs</c>；脚本卸载时可被 GC 完整回收。
/// </summary>
public sealed class TimelineScriptLoadContext : AssemblyLoadContext
{
    /// <summary>构造可回收的时间轴脚本加载上下文。</summary>
    public TimelineScriptLoadContext(string name)
        : base(name, isCollectible: true)
    {
    }

    /// <inheritdoc />
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name;
        if (string.IsNullOrEmpty(name))
            return null;

        if (string.Equals(name, CollectibleScriptLoadContext.CoreAssemblySimpleName, StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Dalamud", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("FFXIVClientStructs", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (string.Equals(name, "AEAssist4.CombatRoutine.Contracts", StringComparison.Ordinal))
            return typeof(ITimelineJobScript).Assembly;

        if (string.Equals(name, "AEAssist4.Jobs", StringComparison.Ordinal))
            return typeof(IJobDefinition).Assembly;

        if (string.Equals(name, "AEAssist4.Scripting", StringComparison.Ordinal))
            return typeof(TimelineScriptLoadContext).Assembly;

        return null;
    }
}
