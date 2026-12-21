using System;
using System.Threading;
using AEAssist4.Loader.Updater;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AEAssist4.Loader;

// IDalamudPlugin 入口：先跑启动内容更新（Core/Resources/TimelineSkills/ACR），再转交 CoreBridge 纯反射加载。
// 服务个数与顺序必须与 CoreBridge.EntrySignature 一致。
public sealed class Plugin : IDalamudPlugin
{
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IFramework _framework;
    private readonly CoreBridge _coreBridge;
    private readonly RuntimeUpdateService _updater;
    private readonly UpdateWindow _updateWindow;
    private volatile bool _disposed;
    private int _coreLoadStarted;

    public Plugin(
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
        _framework = framework;
        _coreBridge = new CoreBridge(
            pluginInterface,
            commandManager,
            framework,
            clientState,
            playerState,
            dataManager,
            textureProvider,
            log,
            objectTable,
            partyList,
            targetManager,
            condition,
            jobGauges,
            chatGui,
            toastGui,
            buddyList,
            keyState,
            gameInteropProvider,
            dutyState,
            dtrBar);

        _updater = new RuntimeUpdateService(pluginInterface, framework, log);
        _updateWindow = new UpdateWindow(_updater);
        _updater.Completed += OnUpdateCompleted;
        pluginInterface.UiBuilder.Draw += _updateWindow.Draw;
        _updater.Start();
    }

    private void OnUpdateCompleted(UpdateOutcome outcome)
    {
        if (_disposed)
            return;

        try
        {
            // Core 初始化与 Dalamud 服务交互必须在宿主框架线程；更新流程本身在后台。
            _ = _framework.RunOnFrameworkThread(() =>
            {
                if (_disposed)
                    return;

                try
                {
                    LoadCore(outcome);
                }
                catch (Exception ex)
                {
                    _updater.ReportCoreLoadFailure($"Core load failed unexpectedly: {ex.Message}");
                }
            });
        }
        catch (Exception ex)
        {
            _updater.ReportCoreLoadFailure($"Failed to dispatch Core load: {ex.Message}");
        }
    }

    private void LoadCore(UpdateOutcome outcome)
    {
        if (_disposed)
            return;

        if (Interlocked.Exchange(ref _coreLoadStarted, 1) != 0)
            return;

        if (_coreBridge.Load(outcome.RuntimeRoot, outcome.ReleaseVersion))
        {
            _updater.ConfirmCoreLoaded();
            return;
        }

        var initialError = _coreBridge.LastError ?? "Core assembly failed to load.";
        if (!outcome.Applied)
        {
            Interlocked.Exchange(ref _coreLoadStarted, 0);
            _updater.ReportCoreLoadFailure(initialError);
            return;
        }

        // 刚应用的更新导致 Core 无法加载：回滚已安装内容；若回滚后存在先前版本再重试加载一次。
        _updater.RollbackAndRetry(
            restoredVersion =>
            {
                if (_disposed)
                {
                    Interlocked.Exchange(ref _coreLoadStarted, 0);
                    return;
                }

                if (!RuntimeLayout.HasInstalledCore(outcome.RuntimeRoot))
                {
                    Interlocked.Exchange(ref _coreLoadStarted, 0);
                    _updater.ReportCoreLoadFailure($"Core assembly failed to load: {initialError}");
                    return;
                }

                if (_coreBridge.Load(outcome.RuntimeRoot, restoredVersion))
                {
                    _updater.ConfirmCoreLoaded();
                    return;
                }

                Interlocked.Exchange(ref _coreLoadStarted, 0);
                var rollbackError = _coreBridge.LastError ?? "unknown error";
                _updater.ReportCoreLoadFailure(
                    $"Core assembly failed to load after rollback. Initial error: {initialError}; Rollback load error: {rollbackError}");
            },
            onAborted: err =>
            {
                Interlocked.Exchange(ref _coreLoadStarted, 0);
                _updater.ReportCoreLoadFailure(err);
            },
            failureReason: initialError);
    }

    public void Dispose()
    {
        _disposed = true;
        _updater.Completed -= OnUpdateCompleted;
        _pluginInterface.UiBuilder.Draw -= _updateWindow.Draw;
        _updater.Dispose();
        _coreBridge.Unload();
    }
}
