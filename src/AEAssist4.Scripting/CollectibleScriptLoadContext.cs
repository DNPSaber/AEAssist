using System.Collections.Frozen;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Scripting;

/// <summary>
/// 通用可回收脚本加载上下文（<c>isCollectible: true</c>）：
/// 仅共享受控契约程序集（<c>AEAssist4.CombatRoutine.Contracts</c>、<c>AEAssist4.Jobs</c>、<c>AEAssist4.Scripting</c>）
/// 与调用方显式授权的程序集，保证跨 ALC 类型身份一致；默认拒绝向脚本暴露完整 <c>AEAssist4</c> Core 程序集。
/// </summary>
public class CollectibleScriptLoadContext : AssemblyLoadContext
{
    /// <summary>默认被隔离拒绝的宿主核心程序集简单名。</summary>
    public const string CoreAssemblySimpleName = "AEAssist4";

    private readonly FrozenDictionary<string, Assembly> _sharedAssemblies;
    private readonly bool _denyCoreAssembly;

    /// <summary>构造可回收的隔离脚本加载上下文。</summary>
    /// <param name="name">加载上下文名称。</param>
    /// <param name="sharedAssemblies">额外显式授权共享的契约程序集（键为简单程序集名）。</param>
    /// <param name="denyCoreAssembly">是否拒绝向脚本解析 <c>AEAssist4</c> Core 程序集（默认 <c>true</c>）。</param>
    public CollectibleScriptLoadContext(
        string name,
        IReadOnlyDictionary<string, Assembly>? sharedAssemblies = null,
        bool denyCoreAssembly = true)
        : base(name, isCollectible: true)
    {
        _denyCoreAssembly = denyCoreAssembly;

        var map = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase)
        {
            ["AEAssist4.CombatRoutine.Contracts"] = typeof(ITimelineJobScript).Assembly,
            ["AEAssist4.Jobs"] = typeof(IJobDefinition).Assembly,
            ["AEAssist4.Scripting"] = typeof(CollectibleScriptLoadContext).Assembly,
        };

        if (sharedAssemblies is not null)
        {
            foreach (var pair in sharedAssemblies)
            {
                if (denyCoreAssembly && string.Equals(pair.Key, CoreAssemblySimpleName, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (pair.Value is not null && !string.IsNullOrWhiteSpace(pair.Key))
                    map[pair.Key] = pair.Value;
            }
        }

        _sharedAssemblies = map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name;
        if (string.IsNullOrEmpty(name))
            return null;

        if (_denyCoreAssembly && string.Equals(name, CoreAssemblySimpleName, StringComparison.OrdinalIgnoreCase))
            return null;

        if (_sharedAssemblies.TryGetValue(name, out var shared))
            return shared;

        return null;
    }

    /// <summary>判断指定加载上下文是否属于脚本或外部包隔离上下文。</summary>
    public static bool IsIsolatedContext(AssemblyLoadContext? context)
    {
        if (context is null)
            return false;

        if (context is CollectibleScriptLoadContext or TimelineScriptLoadContext)
            return true;

        var typeName = context.GetType().Name;
        return string.Equals(typeName, "PackageAssemblyLoadContext", StringComparison.Ordinal)
               || string.Equals(typeName, "PhaseSpecLoadContext", StringComparison.Ordinal);
    }
}
