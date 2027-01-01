using System;
using Microsoft.CodeAnalysis;

namespace AEAssist4.Analyzers;

/// <summary>
/// 缓存单次编译内 <see cref="AsyncCallbackSafetyAnalyzer"/>（AEAS0013）用到的类型符号与命名空间判定，避免热路径分配 <c>ToDisplayString()</c>。
/// </summary>
internal sealed class AsyncCallbackSymbols
{
    private readonly INamedTypeSymbol? _task;
    private readonly INamedTypeSymbol? _taskOfT;
    private readonly INamedTypeSymbol? _taskFactory;
    private readonly INamedTypeSymbol? _taskFactoryOfT;
    private readonly INamedTypeSymbol? _taskScheduler;
    private readonly INamedTypeSymbol? _threadPool;
    private readonly INamedTypeSymbol? _thread;
    private readonly INamedTypeSymbol? _threadingTimer;
    private readonly INamedTypeSymbol? _timersTimer;
    private readonly INamedTypeSymbol? _fileSystemWatcher;
    private readonly INamedTypeSymbol? _progressOfT;
    private readonly INamedTypeSymbol? _exception;
    private readonly INamedTypeSymbol? _contextFreeTask;
    private readonly INamedTypeSymbol? _contextFreeTaskOfT;
    private readonly INamedTypeSymbol? _frameworkDispatcher;
    private readonly INamedTypeSymbol? _managedWorkHost;
    private readonly INamedTypeSymbol? _iFramework;
    private readonly INamedTypeSymbol? _iPluginLog;
    private readonly INamedTypeSymbol? _iPluginInterface;
    private readonly INamedTypeSymbol? _configuration;

    public AsyncCallbackSymbols(Compilation compilation)
    {
        _task = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task");
        _taskOfT = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task`1");
        _taskFactory = compilation.GetTypeByMetadataName("System.Threading.Tasks.TaskFactory");
        _taskFactoryOfT = compilation.GetTypeByMetadataName("System.Threading.Tasks.TaskFactory`1");
        _taskScheduler = compilation.GetTypeByMetadataName("System.Threading.Tasks.TaskScheduler");
        _threadPool = compilation.GetTypeByMetadataName("System.Threading.ThreadPool");
        _thread = compilation.GetTypeByMetadataName("System.Threading.Thread");
        _threadingTimer = compilation.GetTypeByMetadataName("System.Threading.Timer");
        _timersTimer = compilation.GetTypeByMetadataName("System.Timers.Timer");
        _fileSystemWatcher = compilation.GetTypeByMetadataName("System.IO.FileSystemWatcher");
        _progressOfT = compilation.GetTypeByMetadataName("System.Progress`1");
        _exception = compilation.GetTypeByMetadataName("System.Exception");
        _contextFreeTask = compilation.GetTypeByMetadataName("AEAssist4.Framework.Async.ContextFreeTask");
        _contextFreeTaskOfT = compilation.GetTypeByMetadataName("AEAssist4.Framework.Async.ContextFreeTask`1");
        _frameworkDispatcher = compilation.GetTypeByMetadataName("AEAssist4.Framework.Services.FrameworkDispatcher");
        _managedWorkHost = compilation.GetTypeByMetadataName("AEAssist4.Framework.Async.ManagedBackgroundWorkHost");
        _iFramework = compilation.GetTypeByMetadataName("Dalamud.Plugin.Services.IFramework");
        _iPluginLog = compilation.GetTypeByMetadataName("Dalamud.Plugin.Services.IPluginLog");
        _iPluginInterface = compilation.GetTypeByMetadataName("Dalamud.Plugin.IDalamudPluginInterface");
        _configuration = compilation.GetTypeByMetadataName("AEAssist4.Config.Configuration");
    }

    public bool IsManagedWorkCallback(IMethodSymbol method) =>
        _managedWorkHost is not null
        && method.Name is "Run" or "RunAsync" or "Stop" or "StopWithCleanup" or "StopAsync"
        && SymbolEqualityComparer.Default.Equals(method.ContainingType?.OriginalDefinition, _managedWorkHost);

    public bool IsBackgroundEntryMethod(IMethodSymbol method)
    {
        if (method.ContainingType is not { } owner)
            return false;

        return IsManagedWorkCallback(method)
            || (method.Name == "Run" && IsTask(owner))
            || (method.Name == "ContinueWith" && IsTaskOrTaskOfT(owner))
            || (method.Name == "StartNew" && IsTaskFactory(owner))
            || (method.Name is "QueueUserWorkItem" or "UnsafeQueueUserWorkItem" && IsThreadPool(owner));
    }

    public bool IsTask(INamedTypeSymbol type)
        => _task is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _task);

    public bool IsTaskOrTaskOfT(INamedTypeSymbol type)
    {
        var def = type.OriginalDefinition;
        var cmp = SymbolEqualityComparer.Default;
        return (_task is not null && cmp.Equals(def, _task))
            || (_taskOfT is not null && cmp.Equals(def, _taskOfT));
    }

    public bool IsTaskFactory(INamedTypeSymbol type)
    {
        var def = type.OriginalDefinition;
        var cmp = SymbolEqualityComparer.Default;
        return (_taskFactory is not null && cmp.Equals(def, _taskFactory))
            || (_taskFactoryOfT is not null && cmp.Equals(def, _taskFactoryOfT));
    }

    public bool IsTaskScheduler(ITypeSymbol type)
        => _taskScheduler is not null && SymbolEqualityComparer.Default.Equals(type, _taskScheduler);

    public bool IsThreadPool(INamedTypeSymbol type)
        => _threadPool is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _threadPool);

    public bool IsThread(INamedTypeSymbol type)
        => _thread is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _thread);

    public bool IsSystemThreadingTimer(INamedTypeSymbol type)
        => _threadingTimer is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _threadingTimer);

    public bool IsSystemTimersTimer(INamedTypeSymbol type)
        => _timersTimer is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _timersTimer);

    public bool IsFileSystemWatcher(INamedTypeSymbol type)
        => _fileSystemWatcher is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _fileSystemWatcher);

    public bool IsSystemProgressOfT(INamedTypeSymbol type)
        => _progressOfT is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _progressOfT);

    public bool IsSystemException(INamedTypeSymbol type)
        => _exception is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _exception);

    public bool IsContextFreeTask(INamedTypeSymbol type)
    {
        var def = type.OriginalDefinition;
        var cmp = SymbolEqualityComparer.Default;
        return (_contextFreeTask is not null && cmp.Equals(def, _contextFreeTask))
            || (_contextFreeTaskOfT is not null && cmp.Equals(def, _contextFreeTaskOfT));
    }

    public bool IsFrameworkDispatcher(INamedTypeSymbol type)
        => _frameworkDispatcher is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _frameworkDispatcher);

    public bool IsIFramework(INamedTypeSymbol type)
        => _iFramework is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _iFramework);

    public bool TryDescribeForbiddenApi(ISymbol symbol, out string description)
    {
        var owner = symbol.ContainingType;
        if (owner is null)
        {
            description = string.Empty;
            return false;
        }

        var cmp = SymbolEqualityComparer.Default;
        var ownerDef = owner.OriginalDefinition;

        // 配置保存：AEAssist4.Config.Configuration.Save / IDalamudPluginInterface.SavePluginConfig
        if (symbol.Name == "Save" && _configuration is not null && cmp.Equals(ownerDef, _configuration))
        {
            description = "Configuration.Save";
            return true;
        }

        if (symbol.Name == "SavePluginConfig" && _iPluginInterface is not null && cmp.Equals(ownerDef, _iPluginInterface))
        {
            description = "IDalamudPluginInterface.SavePluginConfig";
            return true;
        }

        // Dalamud.Plugin.Services.*（白名单：IPluginLog、IFramework.RunOnFrameworkThread/RunOnTick/IsInFrameworkUpdateThread）
        var ns = owner.ContainingNamespace;
        if (AnalyzerHelpers.IsNamespaceOrChild(ns, "Dalamud", "Plugin", "Services"))
        {
            if (_iPluginLog is not null && cmp.Equals(ownerDef, _iPluginLog))
            {
                description = string.Empty;
                return false;
            }

            if (_iFramework is not null && cmp.Equals(ownerDef, _iFramework)
                && symbol.Name is "RunOnFrameworkThread" or "RunOnTick" or "IsInFrameworkUpdateThread")
            {
                description = string.Empty;
                return false;
            }

            description = $"{owner.Name}.{symbol.Name}";
            return true;
        }

        if (TryDescribeForbiddenType(owner, out var typeDesc))
        {
            description = $"{typeDesc}.{symbol.Name}";
            return true;
        }

        description = string.Empty;
        return false;
    }

    public bool TryDescribeForbiddenType(ITypeSymbol type, out string description)
    {
        var ns = type.ContainingNamespace;
        if (ns is null || ns.IsGlobalNamespace)
        {
            description = string.Empty;
            return false;
        }

        // ImGuiNET.* / Dalamud.Bindings.ImGui.* / Dalamud.Bindings.ImPlot.*
        if (AnalyzerHelpers.IsNamespaceOrChild(ns, "ImGuiNET")
            || AnalyzerHelpers.IsNamespaceOrChild(ns, "Dalamud", "Bindings", "ImGui")
            || AnalyzerHelpers.IsNamespaceOrChild(ns, "Dalamud", "Bindings", "ImPlot"))
        {
            description = type.Name;
            return true;
        }

        // AEAssist4.ImGuiEx.*
        if (AnalyzerHelpers.IsNamespaceOrChild(ns, "AEAssist4", "ImGuiEx"))
        {
            description = type.Name;
            return true;
        }

        // AEAssist4.Framework.MemApi.IMemApi* / MemApi*
        if (AnalyzerHelpers.IsNamespaceOrChild(ns, "AEAssist4", "Framework", "MemApi")
            && (type.Name.StartsWith("IMemApi", StringComparison.Ordinal)
                || type.Name.StartsWith("MemApi", StringComparison.Ordinal)))
        {
            description = type.Name;
            return true;
        }

        // FFXIVClientStructs.*
        if (AnalyzerHelpers.IsNamespaceOrChild(ns, "FFXIVClientStructs"))
        {
            description = type.Name;
            return true;
        }

        description = string.Empty;
        return false;
    }
}
