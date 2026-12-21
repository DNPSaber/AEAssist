using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.Loader.Updater;

namespace AEAssist4.Loader;

// 纯反射加载器：对 AEAssist4 零编译期依赖。
// 仅按约定（类型名 "AEAssist4.CoreEntry" + Initialize 的 Dalamud 类型签名）反射调用，
// 因此 Loader 不引用 Core 项目，Core 只被收集 ALC 加载一次，配合 Dalamud 程序集共享，跨 ALC 类型身份统一。
public class CoreBridge
{
    private const string CoreEntryTypeName = "AEAssist4.CoreEntry";

    private static readonly Type[] LegacyEntrySignature =
    [
        typeof(IDalamudPluginInterface),
        typeof(ICommandManager),
        typeof(IFramework),
        typeof(IClientState),
        typeof(IPlayerState),
        typeof(IDataManager),
        typeof(ITextureProvider),
        typeof(IPluginLog),
        typeof(IObjectTable),
        typeof(IPartyList),
        typeof(ITargetManager),
        typeof(ICondition),
        typeof(IJobGauges),
        typeof(IChatGui),
        typeof(IToastGui),
        typeof(IBuddyList),
        typeof(IKeyState),
        typeof(IGameInteropProvider),
        typeof(IDutyState),
    ];

    internal static readonly Type[] EntrySignature = [.. LegacyEntrySignature, typeof(IDtrBar)];

    internal static readonly Type[] EntrySignatureWithRuntimeRoot =
    [
        .. EntrySignature,
        typeof(string),
    ];

    internal static readonly Type[] EntrySignatureWithReleaseVersion = [.. EntrySignatureWithRuntimeRoot, typeof(string)];

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly object[] _services;
    private readonly IPluginLog _log;
    private CoreAssemblyLoadContext? _loadContext;
    private IDisposable? _coreEntry;

    public string? LastError { get; private set; }

    public CoreBridge(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IFramework framework,
        IClientState clientState,
        IPlayerState playerState,
        IDataManager dataManager,
        ITextureProvider textureProvider,
        IPluginLog log,
        IObjectTable objectTable,
        IPartyList partyList,
        ITargetManager targetManager,
        ICondition condition,
        IJobGauges jobGauges,
        IChatGui chatGui,
        IToastGui toastGui,
        IBuddyList buddyList,
        IKeyState keyState,
        IGameInteropProvider gameInteropProvider,
        IDutyState dutyState,
        IDtrBar dtrBar)
    {
        _pluginInterface = pluginInterface;
        _services = [pluginInterface, commandManager, framework, clientState, playerState, dataManager, textureProvider, log,
            objectTable, partyList, targetManager, condition, jobGauges, chatGui, toastGui, buddyList, keyState, gameInteropProvider,
            dutyState, dtrBar];
        _log = log;
    }

    public bool Load(string? runtimeRoot = null, string? releaseVersion = null)
    {
        var loaded = false;
        LastError = null;
        if (_loadContext is not null)
            ReleaseLoadContext();
        try
        {
            if (!TryResolveCorePaths(runtimeRoot, out var resolvedRuntimeRoot, out var coreDir, out var corePath))
            {
                LastError = $"Core assembly not found: {corePath}";
                _log.Error(LastError);
                return false;
            }

            var loaderDir = _pluginInterface.AssemblyLocation.Directory?.FullName;
            _loadContext = new CoreAssemblyLoadContext(coreDir, resolvedRuntimeRoot, loaderDir);

            var assembly = LoadAssemblyFromFile(_loadContext, corePath);

            var entryType = assembly.GetType(CoreEntryTypeName);
            if (entryType == null)
            {
                LastError = "CoreEntry type not found in Core assembly.";
                _log.Error("CoreEntry type not found in Core assembly");
                return false;
            }

            // 优先传实际发布版本，兼容仅接收路径或尚未接入 DTR 的旧 Core。
            object?[] services = _services;
            var init = entryType.GetMethod("Initialize", EntrySignatureWithReleaseVersion)
                ?? entryType.GetMethod("Initialize", EntrySignatureWithRuntimeRoot)
                ?? entryType.GetMethod("Initialize", EntrySignature);
            if (init == null)
            {
                services = _services[..LegacyEntrySignature.Length];
                init = entryType.GetMethod("Initialize", [.. LegacyEntrySignature, typeof(string)])
                    ?? entryType.GetMethod("Initialize", LegacyEntrySignature);
            }
            if (init == null)
            {
                LastError = "Initialize(Dalamud services...) method not found on CoreEntry.";
                _log.Error("Initialize(Dalamud services...) method not found on CoreEntry");
                return false;
            }

            object?[] arguments = (init.GetParameters().Length - services.Length) switch
            {
                2 => [.. services, resolvedRuntimeRoot, releaseVersion],
                1 => [.. services, resolvedRuntimeRoot],
                _ => services,
            };
            _coreEntry = init.Invoke(null, arguments) as IDisposable;

            if (_coreEntry == null)
            {
                LastError = "CoreEntry.Initialize did not return an IDisposable.";
                _log.Error("CoreEntry.Initialize did not return an IDisposable");
                return false;
            }

            loaded = true;
            _log.Information($"AEAssist4 loaded successfully from {corePath}");
        }
        catch (Exception ex)
        {
            var root = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
            LastError = $"{root.GetType().Name}: {root.Message}";
            _log.Error($"Failed to load AEAssist4: {ex}");
        }
        finally
        {
            // 任何失败路径都必须卸载 ALC，避免半成品上下文常驻泄漏。
            if (!loaded)
                ReleaseLoadContext();
        }

        return loaded;
    }

    public void Unload()
    {
        try
        {
            _coreEntry?.Dispose();
        }
        catch (Exception ex)
        {
            _log.Error($"Error unloading Core: {ex}");
        }
        _coreEntry = null;

        ReleaseLoadContext();

        _log.Information("AEAssist4 unloaded");
    }

    private void ReleaseLoadContext()
    {
        if (_loadContext == null)
            return;

        _loadContext.Unload();
        _loadContext = null;
    }

    private bool TryResolveCorePaths(string? explicitRuntimeRoot, out string runtimeRoot, out string coreDir, out string corePath)
    {
        var loaderDir = _pluginInterface.AssemblyLocation.Directory?.FullName ?? ".";
        var layout = RuntimeLayout.Resolve(loaderDir, _pluginInterface.GetPluginConfigDirectory(), explicitRuntimeRoot);

        runtimeRoot = layout.RuntimeRoot;
        coreDir = layout.CoreDirectory;
        corePath = Path.Combine(coreDir, "AEAssist4.dll");
        if (File.Exists(corePath))
            return true;

        // 旧式根目录布局：{runtimeRoot}/AEAssist4.dll
        var rootCorePath = Path.Combine(runtimeRoot, "AEAssist4.dll");
        if (File.Exists(rootCorePath))
        {
            coreDir = runtimeRoot;
            corePath = rootCorePath;
            return true;
        }

        return false;
    }

    // 必须重写 AssemblyLoadContext.Load 而不是只挂 Resolving：
    // 若不重写 Load，CLR 会先在非可回收的 AssemblyLoadContext.Default 查找；
    // 一旦 Default 命中了进程里已卸载或他处的可回收程序集（如 ME.DI），就会抛 NotSupportedException。
    private sealed class CoreAssemblyLoadContext(string? coreDir, string? runtimeRoot, string? loaderDir)
        : AssemblyLoadContext("AEAssist4Core", isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            // 只有宿主运行时自己的程序集才跨 ALC 复用（Dalamud/Lumina/ImGui/Serilog 等）；
            // Core 自有依赖（Contracts / ImGuiEx / ME.DI）必须从 Core 所在目录重新读入，
            // 否则会绑到旧 ALC 里的 Contracts，或先落入 Default 引发可回收引用冲突。
            if (IsSharedAssemblyName(name.Name))
            {
                // 不能只扫 AssemblyLoadContext.Default.Assemblies：插件宿主可能把共享程序集
                // 加载在别的自定义 ALC 中，只扫 Default 会漏掉；但须排除可回收 ALC，找不到则回落到 Core 目录探测。
                var shared = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => !a.IsDynamic
                        && !a.IsCollectible
                        && string.Equals(a.GetName().Name, name.Name, StringComparison.Ordinal));
                if (shared != null)
                    return shared;
            }

            if (string.IsNullOrEmpty(name.Name))
                return null;

            // 优先从已解析的 Core 目录与运行时根目录读取，并支持附属文化程序集子目录。
            if (!string.IsNullOrEmpty(coreDir))
            {
                if (!string.IsNullOrEmpty(name.CultureName))
                {
                    var satellitePath = Path.Combine(coreDir, name.CultureName, name.Name + ".dll");
                    if (File.Exists(satellitePath))
                        return LoadAssemblyFromFile(this, satellitePath);
                }

                var coreDllPath = Path.Combine(coreDir, name.Name + ".dll");
                if (File.Exists(coreDllPath))
                    return LoadAssemblyFromFile(this, coreDllPath);
            }

            if (!string.IsNullOrEmpty(runtimeRoot))
            {
                var rootDllPath = Path.Combine(runtimeRoot, name.Name + ".dll");
                if (File.Exists(rootDllPath))
                    return LoadAssemblyFromFile(this, rootDllPath);
            }

            // 兜底：Loader 同级目录、Core/ 与 AEAssist4/ 子目录。
            if (loaderDir != null)
            {
                var dllPath = Path.Combine(loaderDir, name.Name + ".dll");
                if (File.Exists(dllPath))
                    return LoadAssemblyFromFile(this, dllPath);

                dllPath = Path.Combine(loaderDir, "Core", name.Name + ".dll");
                if (File.Exists(dllPath))
                    return LoadAssemblyFromFile(this, dllPath);

                dllPath = Path.Combine(loaderDir, "AEAssist4", name.Name + ".dll");
                if (File.Exists(dllPath))
                    return LoadAssemblyFromFile(this, dllPath);
            }

            // 未命中本地文件（BCL/系统运行时程序集）时返回 null，交由 Default 上下文处理。
            return null;
        }
    }

    // 由宿主运行时提供、可跨 ALC 共享的程序集前缀；其余程序集都属于 Core 自身。
    // 须与 Core 侧 CollectiblePluginLoadContextBase.HostRuntimeSharedPrefixes 保持逐项一致（由单测锁定）。
    internal static readonly string[] SharedAssemblyPrefixes =
    [
        "Dalamud",
        "Lumina",
        "FFXIVClientStructs",
        "InteropGenerator.Runtime",
        "Serilog",
        "TerraFX.Interop.Windows",
    ];

    private static bool IsSharedAssemblyName(string? name) =>
        name != null && SharedAssemblyPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));

    private static Assembly LoadAssemblyFromFile(AssemblyLoadContext context, string path)
    {
        var assemblyBytes = File.ReadAllBytes(path);
        var pdbPath = Path.ChangeExtension(path, ".pdb");

        using var assemblyStream = new MemoryStream(assemblyBytes);
        if (!File.Exists(pdbPath))
            return context.LoadFromStream(assemblyStream);

        var symbolBytes = File.ReadAllBytes(pdbPath);
        using var symbolStream = new MemoryStream(symbolBytes);
        return context.LoadFromStream(assemblyStream, symbolStream);
    }
}
