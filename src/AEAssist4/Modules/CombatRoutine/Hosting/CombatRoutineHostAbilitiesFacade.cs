using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using Dalamud.Game.Command;
using Dalamud.Game.Text;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.CombatRoutine;

// ICombatRoutineHostAbilities 的生产实现：把 Dalamud 原生服务适配成跨 ALC 安全的纯值门面。
// 每个包会话一个实例；会话关闭时调用 Dispose 兜底注销全部指令/IPC，
// 保证 ACR 忘记释放句柄也不会阻塞包 ALC 卸载。
public sealed class CombatRoutineHostAbilitiesFacade : ICombatRoutineHostAbilities, IDisposable
{
    // ACR 日志的限流参数：每窗口 20 条 / 1 秒。正常的事件级输出远低于这个数，
    // 而"每帧一条"是 60 条/秒，会被压成每窗口 20 条 + 一个抑制计数——正是想要的效果。
    //
    // **Debug 与其余三个级别分桶。** 理由：Debug 在 Release 且没开"详细日志"时根本落不了盘
    // （`CoreLogger` 的级别开关会丢掉它），但它照样消耗配额——于是一个每帧 `Log.Debug` 的 ACR
    // 会把 `Log.Warning` / `Log.Error` 饿死，正好把这条通道最该保住的用途堵掉。
    private const int LogWindowMs = 1_000;
    private const int LogWindowQuota = 20;
    private const int LogDebugWindowQuota = 20;
    private const int CombatLogDebugWindowQuota = 60;

    private readonly string _folderName;
    private readonly ICommandManager _commandManager;
    private readonly IChatGui _chatGui;
    private readonly IToastGui _toastGui;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IClock _clock;
    private readonly Dictionary<string, CommandEntry> _commands = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IpcEntry> _ipc = new(StringComparer.Ordinal);
    private long _logWindowStartMs;
    private int _logEmittedInWindow;
    private int _logDebugInWindow;
    private int _logSuppressed;
    private int _logDebugSuppressed;
    private long _combatLogWindowStartMs;
    private int _combatLogDebugInWindow;
    private int _combatLogDebugSuppressed;
    private bool _disposed;

    public CombatRoutineHostAbilitiesFacade(string folderName, ICommandManager commandManager, IChatGui chatGui, IToastGui toastGui, IDalamudPluginInterface pluginInterface, IServiceProvider services)
    {
        _folderName = folderName;
        _commandManager = commandManager;
        _chatGui = chatGui;
        _toastGui = toastGui;
        _pluginInterface = pluginInterface;
        _clock = services.GetRequiredService<IClock>();
        Services = new CombatRoutineHostServicesFacade(this, services);
        Commands = new ChatCommandHost(this);
        Ipc = new InterPluginHost(this);
        Chat = new GameChatHost(this);
        Log = new GameLogHost(this);
    }

    public ICombatRoutineHostServices Services { get; }
    public IChatCommandHost Commands { get; }
    public IInterPluginHost Ipc { get; }
    public IGameChatHost Chat { get; }
    public IGameLogHost Log { get; }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var command in _commands.Keys.ToArray())
        {
            try { UnregisterCommand(command); }
            catch (Exception ex) { CoreLogger.Error($"ACR[{_folderName}] command cleanup failed for {command}: {ex}"); }
        }
        foreach (var channel in _ipc.Keys.ToArray())
        {
            try { Unsubscribe(channel); }
            catch (Exception ex) { CoreLogger.Error($"ACR[{_folderName}] IPC cleanup failed for {channel}: {ex}"); }
        }
    }

    private static string NormalizeCommand(string command)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        return command.StartsWith('/') ? command : "/" + command;
    }

    private ChatCommandRegistrationImpl RegisterCommand(string command, ChatCommandHandler handler)
    {
        ThrowIfDisposed();
        var normalized = NormalizeCommand(command);
        ArgumentNullException.ThrowIfNull(handler);
        UnregisterCommand(normalized);
        if (!_commandManager.AddHandler(normalized, new CommandInfo(Handle) { HelpMessage = "ACR command", ShowInHelp = false }))
            throw new InvalidOperationException($"Cannot register chat command {normalized}.");
        var registration = new ChatCommandRegistrationImpl(normalized, () => UnregisterCommand(normalized));
        _commands[normalized] = new(normalized, handler, registration);
        return registration;

        void Handle(string _, string arguments)
        {
            try { handler(arguments); }
            catch (Exception ex) { CoreLogger.Warning($"ACR[{_folderName}] chat command '{normalized}' handler faulted: {ex}"); }
        }
    }

    private void UnregisterCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command))
            return;
        var normalized = command.StartsWith('/') ? command : "/" + command;
        if (_commands.Remove(normalized, out var entry))
        {
            entry.Registration.MarkReleased();
            _commandManager.RemoveHandler(entry.Command);
        }
    }

    private static void ValidateIpcChannel(string channel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        if (channel.StartsWith("AEAssist4.", StringComparison.OrdinalIgnoreCase)
            || channel.StartsWith("BossMod.", StringComparison.OrdinalIgnoreCase)
            || channel.StartsWith("BossModReborn.", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"IPC channel '{channel}' is reserved by the host.", nameof(channel));
        }
    }

    private IpcSubscriptionImpl Subscribe(string channel, IpcMessageHandler handler)
    {
        ThrowIfDisposed();
        ValidateIpcChannel(channel);
        ArgumentNullException.ThrowIfNull(handler);
        Unsubscribe(channel);
        var provider = _pluginInterface.GetIpcProvider<string, string>(channel);
        void OnMessage(string message)
        {
            try { handler(channel, message); }
            catch (Exception ex) { CoreLogger.Warning($"ACR[{_folderName}] IPC channel '{channel}' handler faulted: {ex}"); }
        }
        provider.RegisterAction(OnMessage);
        var subscription = new IpcSubscriptionImpl(channel, () => Unsubscribe(channel));
        _ipc[channel] = new(provider, OnMessage, subscription);
        return subscription;
    }

    private void Unsubscribe(string channel)
    {
        if (_ipc.Remove(channel, out var entry))
        {
            entry.Subscription.MarkReleased();
            entry.Provider.UnregisterAction();
        }
    }

    private void Send(string channel, string message)
    {
        ThrowIfDisposed();
        ValidateIpcChannel(channel);
        _pluginInterface.GetIpcProvider<string, string>(channel).SendMessage(message);
    }

    // ACR 日志的统一落点。限流在这里做而不是在 ACR 侧：主日志的 async sink 队列满了之后
    // 是**静默丢行**，一个每帧打日志的 ACR 会把宿主自己的日志一起冲掉，而且丢的时候不会报错。
    // 计数不做原子读改写——限流只需要近似正确，不值得为它引入锁。
    private void EmitLog(LogLevel level, string message)
    {
        ThrowIfDisposed();
        var isDebug = level == LogLevel.Debug;
        var nowMs = _clock.ElapsedMs;
        var text = message ?? string.Empty;
        EmitToCombatLog(level, isDebug, nowMs, text);

        if (nowMs - _logWindowStartMs >= LogWindowMs)
        {
            _logWindowStartMs = nowMs;
            _logEmittedInWindow = 0;
            _logDebugInWindow = 0;
        }

        if (isDebug)
        {
            if (_logDebugInWindow >= LogDebugWindowQuota)
            {
                _logDebugSuppressed++;
                return;
            }

            _logDebugInWindow++;
        }
        else
        {
            if (_logEmittedInWindow >= LogWindowQuota)
            {
                _logSuppressed++;
                return;
            }

            _logEmittedInWindow++;
        }

        var suppressed = isDebug ? _logDebugSuppressed : _logSuppressed;
        if (isDebug)
            _logDebugSuppressed = 0;
        else
            _logSuppressed = 0;

        var line = suppressed > 0
            ? $"ACR[{_folderName}] {text} (+{suppressed} suppressed)"
            : $"ACR[{_folderName}] {text}";
        switch (level)
        {
            case LogLevel.Debug: CoreLogger.Debug(line); break;
            case LogLevel.Warning: CoreLogger.Warning(line); break;
            case LogLevel.Error: CoreLogger.Error(line); break;
            default: CoreLogger.Info(line); break;
        }
    }

    // 战斗日志独立限流与路由：Debug 与非 Debug 均按秒窗口独立限流，防止异常 ACR 刷爆结构化日志。
    private int _combatLogOtherInWindow;
    private int _combatLogOtherSuppressed;

    private void EmitToCombatLog(LogLevel level, bool isDebug, long nowMs, string text)
    {
        if (!CombatLog.IsActive)
            return;

        if (nowMs - _combatLogWindowStartMs >= LogWindowMs)
        {
            _combatLogWindowStartMs = nowMs;
            _combatLogDebugInWindow = 0;
            _combatLogOtherInWindow = 0;
        }

        int suppressed;
        if (isDebug)
        {
            if (_combatLogDebugInWindow >= CombatLogDebugWindowQuota)
            {
                _combatLogDebugSuppressed++;
                return;
            }

            _combatLogDebugInWindow++;
            suppressed = _combatLogDebugSuppressed;
            _combatLogDebugSuppressed = 0;
        }
        else
        {
            if (_combatLogOtherInWindow >= LogWindowQuota)
            {
                _combatLogOtherSuppressed++;
                return;
            }

            _combatLogOtherInWindow++;
            suppressed = _combatLogOtherSuppressed;
            _combatLogOtherSuppressed = 0;
        }

        var mappedLevel = level switch
        {
            LogLevel.Debug => CombatLogLevel.Debug,
            LogLevel.Warning => CombatLogLevel.Warning,
            LogLevel.Error => CombatLogLevel.Error,
            _ => CombatLogLevel.Info,
        };

        if (suppressed > 0)
        {
            CombatLog.Write(
                mappedLevel,
                CombatLogCategory.Acr,
                "acr.log",
                _folderName,
                text,
                CombatLog.Field("suppressed", suppressed));
        }
        else
        {
            CombatLog.Write(mappedLevel, CombatLogCategory.Acr, "acr.log", _folderName, text);
        }
    }

    private void Print(string message) { ThrowIfDisposed(); _chatGui.Print(new XivChatEntry { Message = message ?? string.Empty, Type = XivChatType.Echo }); }
    private void ShowError(string message) { ThrowIfDisposed(); _chatGui.PrintError(message ?? string.Empty); }
    private void ShowToast(string message) { ThrowIfDisposed(); _toastGui.ShowNormal(message ?? string.Empty); }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    // 内部结构：聊天命令注册项（持有句柄以在替换或注销时失效旧句柄，避免旧句柄 Dispose 误删新注册）。
    private sealed record CommandEntry(
        string Command,
        ChatCommandHandler Handler,
        ChatCommandRegistrationImpl Registration);

    // 内部结构：IPC 通道注册项。
    private sealed record IpcEntry(
        ICallGateProvider<string, string> Provider,
        Action<string> Handler,
        IpcSubscriptionImpl Subscription);

    // 跨 ALC 的注册句柄：ACR 调用 Dispose 时回调回 facade 注销，Released 防重复。
    private sealed class IpcSubscriptionImpl(string channel, Action onDispose) : IpcSubscription
    {
        private bool _released;
        public override string Channel => channel;
        public override void Dispose()
        {
            if (_released) return;
            _released = true;
            onDispose();
        }
        public void MarkReleased() => _released = true;
    }

    // 聊天命令注册门面：把注册/注销转发给 owner。
    private sealed class ChatCommandHost(CombatRoutineHostAbilitiesFacade owner) : IChatCommandHost
    {
        public ChatCommandRegistration Register(string command, ChatCommandHandler handler)
            => owner.RegisterCommand(command, handler);
        public void Unregister(string command) => owner.UnregisterCommand(command);
    }

    // 聊天命令注册句柄：Dispose 时回调注销对应命令。
    private sealed class ChatCommandRegistrationImpl(string command, Action onDispose) : ChatCommandRegistration
    {
        private bool _released;
        public override string Command => command;
        public override void Dispose()
        {
            if (_released) return;
            _released = true;
            onDispose();
        }
        public void MarkReleased() => _released = true;
    }

    // IPC 通道门面：订阅/退订/发送都转发给 owner。
    private sealed class InterPluginHost(CombatRoutineHostAbilitiesFacade owner) : IInterPluginHost
    {
        public IpcSubscription Subscribe(string channel, IpcMessageHandler handler) => owner.Subscribe(channel, handler);
        public void Unsubscribe(IpcSubscription subscription)
        {
            if (subscription is IpcSubscriptionImpl handle && owner._ipc.TryGetValue(handle.Channel, out var entry)
                && ReferenceEquals(entry.Subscription, handle))
                owner.Unsubscribe(handle.Channel);
        }
        public void Send(string channel, string message) => owner.Send(channel, message);
    }

    // 游戏聊天门面：打印普通/错误/Toast 消息。
    private sealed class GameChatHost(CombatRoutineHostAbilitiesFacade owner) : IGameChatHost
    {
        public void Print(string message) => owner.Print(message);
        public void ShowError(string message) => owner.ShowError(message);
        public void ShowToast(string message) => owner.ShowToast(message);
    }

    // 日志门面：四个级别都转发给 owner 的限流落点。
    private sealed class GameLogHost(CombatRoutineHostAbilitiesFacade owner) : IGameLogHost
    {
        public void Debug(string message) => owner.EmitLog(LogLevel.Debug, message);
        public void Info(string message) => owner.EmitLog(LogLevel.Info, message);
        public void Warning(string message) => owner.EmitLog(LogLevel.Warning, message);
        public void Error(string message) => owner.EmitLog(LogLevel.Error, message);
    }

    // 宿主服务访问门面实现：仅放行白名单内的 Contracts 服务与无事件/无原生钩子的受控 Dalamud 服务
    // （其中 ITargetManager 保留给现有目标查询/切换兼容需求），
    // 拦截 Core 内部服务与危险事件源（如 IFramework/IClientState/ICondition/IDutyState/IGameInteropProvider 等），
    // 防止 ACR 绕过受管门面或订阅事件导致 ALC 卸载钉死。
    private sealed class CombatRoutineHostServicesFacade(CombatRoutineHostAbilitiesFacade owner, IServiceProvider services) : ICombatRoutineHostServices
    {
        private static readonly HashSet<Type> AllowedServices =
        [
            typeof(ICombatTimeline),
            typeof(ICasterMoveCommitmentChannel),
            typeof(IMeleePositionalPlanChannel),
            typeof(IFaceAwayControl),
            typeof(IOwnStatusControl),
            typeof(ICombatRoutineClock),
            typeof(IDataManager),
            typeof(ITextureProvider),
            typeof(IObjectTable),
            typeof(IPartyList),
            typeof(ITargetManager),
            typeof(IJobGauges),
            typeof(IPlayerState),
            typeof(IBuddyList),
            typeof(IKeyState),
        ];

        public T? Get<T>() where T : class =>
            owner._disposed || !AllowedServices.Contains(typeof(T)) ? null : services.GetService<T>();

        public object? Get(Type serviceType) =>
            owner._disposed || serviceType is null || !AllowedServices.Contains(serviceType) ? null : services.GetService(serviceType);
    }
}
