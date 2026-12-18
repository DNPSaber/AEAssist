using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Timeline.Scripting;

/// <summary>
/// 可回收的时间轴脚本加载上下文：
/// 共享宿主当前已加载的契约、Core、Dalamud 及运行期程序集，保证跨 ALC 类型身份一致；
/// 其余运行时程序集交回默认上下文，脚本卸载时可被 GC 完整回收。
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
        if (string.Equals(name, "AEAssist4.CombatRoutine.Contracts", StringComparison.Ordinal))
            return typeof(ITimelineJobScript).Assembly;

        if (string.Equals(name, "AEAssist4.Jobs", StringComparison.Ordinal))
            return typeof(IJobDefinition).Assembly;

        if (string.Equals(name, "AEAssist4.Timeline.Scripting", StringComparison.Ordinal))
            return typeof(TimelineScriptLoadContext).Assembly;

        if (GetLoadContext(typeof(TimelineScriptLoadContext).Assembly) is { } hostContext
            && !ReferenceEquals(hostContext, Default)
            && !ReferenceEquals(hostContext, this))
        {
            try
            {
                return hostContext.LoadFromAssemblyName(assemblyName);
            }
            catch (FileNotFoundException)
            {
            }
            catch (FileLoadException)
            {
            }
        }

        if (!string.IsNullOrEmpty(name))
        {
            var loaded = AppDomain.CurrentDomain.GetAssemblies();
            for (var i = 0; i < loaded.Length; i++)
            {
                var candidate = loaded[i];
                if (candidate.IsDynamic || IsIsolatedScriptOrPackageContext(GetLoadContext(candidate)))
                    continue;

                if (string.Equals(candidate.GetName().Name, name, StringComparison.Ordinal))
                    return candidate;
            }
        }

        return null;
    }

    private static bool IsIsolatedScriptOrPackageContext(AssemblyLoadContext? context)
    {
        if (context is null)
            return false;
        if (context is TimelineScriptLoadContext)
            return true;

        var typeName = context.GetType().Name;
        return string.Equals(typeName, "PackageAssemblyLoadContext", StringComparison.Ordinal)
            || string.Equals(typeName, "PhaseSpecLoadContext", StringComparison.Ordinal);
    }
}
