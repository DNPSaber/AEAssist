using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.Framework.Log;
using Dalamud.Plugin;

namespace AEAssist4.Framework.Lifecycle;

// 可回收插件程序集加载上下文基类：统一宿主共享程序集复用、流式 DLL/PDB 加载与非托管库解析。
// 供 ACR 入口包（PackageAssemblyLoadContext）复用，避免复制一份 ALC 逻辑。
[SuppressMessage("AEAssist4", "AEAS0011",
    Justification = "Assembly resolution can overlap the unload drain; HostSharedAssemblies uses ConcurrentDictionary to keep the shared set consistent.")]
[SuppressMessage("AEAssist4", "AEAS0014",
    Justification = "Seeds host shared FFXIVClientStructs assembly so collectible plugin ALCs reuse the same type identity.")]
public abstract class CollectiblePluginLoadContextBase : AssemblyLoadContext
{
    // 宿主运行时提供的跨 ALC 共享程序集前缀（Dalamud / Lumina / FFXIVClientStructs / Serilog / TerraFX）。
    internal static readonly System.Collections.Immutable.ImmutableArray<string> HostRuntimeSharedPrefixes =
    [
        "Dalamud",
        "Lumina",
        "FFXIVClientStructs",
        "InteropGenerator.Runtime",
        "Serilog",
        "TerraFX.Interop.Windows",
    ];

    // Core 自身与宿主运行时共享前缀（含 AEAssist4.* 公共契约、Jobs、ImGuiEx）；
    // 子类可通过 IsExcludedFromSharing 排除必须按包热重载的公共库。
    private static readonly string[] SharedAssemblyPrefixes =
    [
        .. HostRuntimeSharedPrefixes,
        "AEAssist4",
    ];

    // 宿主共享程序集缓存：种子为 Core 自身引用的 Dalamud/ImGui/Lumina/FFXIVClientStructs，
    // 避免 ACR 先于 Core 触发这些程序集加载时产生跨 ALC 类型身份不一致。
    private static readonly ConcurrentDictionary<string, Assembly> HostSharedAssemblies = new(StringComparer.Ordinal);

    private readonly AssemblyDependencyResolver _resolver;

    static CollectiblePluginLoadContextBase()
    {
        // 测试/宿主编译环境下部分共享程序集可能尚未部署，逐个尝试并忽略无法加载的项。
        TryAddHostAssembly(() => typeof(IDalamudPluginInterface).Assembly);
        TryAddHostAssembly(() => typeof(Dalamud.Bindings.ImGui.ImGui).Assembly);
        TryAddHostAssembly(() => typeof(Lumina.Excel.Sheets.Action).Assembly);
        TryAddHostAssembly(() => typeof(FFXIVClientStructs.FFXIV.Client.Game.GameMain).Assembly);
    }

    protected CollectiblePluginLoadContextBase(string contextName, string entryAssemblyPath)
        : base(contextName, isCollectible: true)
    {
        _resolver = new AssemblyDependencyResolver(entryAssemblyPath);
        PackageDirectory = Path.GetDirectoryName(entryAssemblyPath)
            ?? throw new ArgumentException("The entry assembly path must include a directory.", nameof(entryAssemblyPath));
    }

    protected string PackageDirectory { get; }

    protected virtual string ContextKindLabel => "Plugin";

    protected virtual Assembly? ResolveContractOrSiblingAssembly(string? name) => null;

    protected virtual bool IsExcludedFromSharing(string name) => false;

    protected sealed override Assembly? Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name;
        if (ResolveContractOrSiblingAssembly(name) is { } contractOrSibling)
            return contractOrSibling;

        // 首个插件可能先于 Core 使用宿主侧公共依赖（如契约 ABI），由当前 Core 的上下文按需
        // 解析同一份——冷启动时 Core 整个住在可回收 ALC 里，AppDomain 扫描可能先扫到别处的副本。
        var isShared = IsSharedForThisContext(name);
        if (isShared
            && GetLoadContext(typeof(CollectiblePluginLoadContextBase).Assembly) is { } coreContext
            && !ReferenceEquals(coreContext, this))
        {
            try
            {
                return coreContext.LoadFromAssemblyName(assemblyName);
            }
            catch (FileNotFoundException)
            {
                // Core 上下文中不存在该程序集（如包自带的规划内核），继续回落。
            }
            catch (FileLoadException)
            {
                // 同上：解析失败交由后续步骤决定。
            }
        }

        if (name != null && TryGetHostSharedAssembly(name, out var hostAssembly))
            return hostAssembly;

        if (isShared)
        {
            var shared = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(assembly => !assembly.IsDynamic
                    && !assembly.IsCollectible
                    && GetLoadContext(assembly) is not CollectiblePluginLoadContextBase
                    && string.Equals(assembly.GetName().Name, name, StringComparison.Ordinal));
            if (shared != null)
                return shared;
        }

        if (IsRuntimeAssemblyName(name))
            return null;

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        if (path == null && name != null)
        {
            var sibling = Path.Combine(PackageDirectory, name + ".dll");
            if (File.Exists(sibling))
                path = sibling;
        }

        return path is null ? null : LoadManagedFile(path);
    }

    // 立即关闭输入文件，避免 Windows 在运行时锁住 DLL；符号缺失或读失败时仍可无行号加载。
    internal Assembly LoadManagedFile(string path)
    {
        var symbolPath = Path.ChangeExtension(path, ".pdb");
        if (File.Exists(symbolPath))
        {
            try
            {
                using var assemblyStream = File.OpenRead(path);
                using var symbolStream = File.OpenRead(symbolPath);
                return LoadFromStream(assemblyStream, symbolStream);
            }
            catch (Exception exception) when (exception is BadImageFormatException or IOException or UnauthorizedAccessException)
            {
                CoreLogger.Warning($"{ContextKindLabel} symbols {Path.GetFileName(symbolPath)} beside {Path.GetFileName(path)} could not be used; {Name} is loaded without line numbers. {exception.Message}");
            }
        }

        using var stream = File.OpenRead(path);
        return LoadFromStream(stream);
    }

    protected sealed override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        if (path == null
            && !string.IsNullOrWhiteSpace(unmanagedDllName)
            && unmanagedDllName.IndexOfAny(['/', '\\']) < 0
            && !unmanagedDllName.Contains("..", StringComparison.Ordinal))
        {
            var fileName = Path.HasExtension(unmanagedDllName) ? unmanagedDllName : unmanagedDllName + ".dll";
            var rootWithSep = Path.TrimEndingDirectorySeparator(Path.GetFullPath(PackageDirectory)) + Path.DirectorySeparatorChar;
            var sibling = Path.GetFullPath(Path.Combine(PackageDirectory, fileName));
            if (sibling.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase) && File.Exists(sibling))
                path = sibling;
        }

        return path == null ? 0 : LoadUnmanagedDllFromPath(path);
    }

    internal static bool IsRuntimeAssemblyName(string? name) =>
        name is "netstandard" or "mscorlib"
        || name?.StartsWith("System.", StringComparison.Ordinal) == true
        || name?.StartsWith("Microsoft.", StringComparison.Ordinal) == true;

    internal static bool IsSharedAssemblyName(string? name) =>
        name != null && SharedAssemblyPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));

    internal static bool TryGetHostSharedAssembly(string name, [NotNullWhen(true)] out Assembly? assembly) =>
        HostSharedAssemblies.TryGetValue(name, out assembly);

    // 登记宿主固定共享程序集（Dalamud/ImGui/Lumina/FFXIVClientStructs），供可回收 ALC 复用。
    internal static void AddHostAssembly(Assembly assembly)
    {
        HostSharedAssemblies[assembly.GetName().Name!] = assembly;
    }

    private bool IsSharedForThisContext(string? name) =>
        name != null && !IsExcludedFromSharing(name) && IsSharedAssemblyName(name);

    private static void TryAddHostAssembly(Func<Assembly> assemblyFactory)
    {
        try
        {
            AddHostAssembly(assemblyFactory());
        }
        catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException or TypeLoadException)
        {
            // 忽略共享程序集不可用的环境（如未部署 Lumina/FFXIVClientStructs 的单元测试）。
        }
    }
}
