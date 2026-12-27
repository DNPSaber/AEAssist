using AEAssist4.CombatRoutine.Contracts;

using AEAssist4.Framework.Log;

namespace AEAssist4.CombatRoutine;

// package 回调类型（delegate-first）。除注册表主类外的其余类型都是其共享访问辅助类型。
public enum PackageCallbackKind
{
    /// <summary>配置回调。</summary>
    Configure,
    /// <summary>解析回调。</summary>
    Resolve,
    /// <summary>计划步骤回调。</summary>
    PlanStep,
    /// <summary>命名命令回调。</summary>
    NamedCommand,
    /// <summary>"进入"生命周期通知回调。</summary>
    Enter,
    /// <summary>"退出"生命周期通知回调。</summary>
    Exit,
    /// <summary>每帧生命周期回调。</summary>
    Update,
    /// <summary>执行事件回调。</summary>
    ExecutionEvent,
    /// <summary>释放回调。</summary>
    Dispose,
    /// <summary>只读AoE目标评估。</summary>
    AoeTargeting,
    /// <summary>自动AoE减伤决策。</summary>
    Mitigation,
    /// <summary>自定义 UI 页签绘制。</summary>
    CustomUiTab,
    /// <summary>ACR 独立工具面板绘制。</summary>
    StandalonePanel,
    /// <summary>v3 候选构建（附加到普通 Gcd/Ogcd resolver 键）。</summary>
    CandidateBuild,
    /// <summary>v3 候选受理通知（请求受理且记账后一次）。</summary>
    CandidateAccepted,
    /// <summary>v3 纯前瞻（每次有效决策至多一次）。</summary>
    Outlook
}

// 全局唯一的回调单元 id。
public readonly record struct CallbackId(
    // 回调 GUID。
    Guid Value)
{
    /// <summary>创建新的回调 id。</summary>
    public static CallbackId Create() => new(Guid.NewGuid());
}

// 包回调结果（成功与否 + 拒绝原因 + 可选产出值 + 失败时的原始异常）。
public readonly record struct InvocationResult<T>(
    // 是否成功。
    bool Succeeded,
    // 拒绝/失败原因。
    PackageResultReason Reason,
    // 成功时的产出值。
    T? Value,
    // 失败时的原始异常（供调用方判断 selection 成败与记录详情）；成功或被拒时为 null。
    Exception? Fault = null);

// 进行中回调的借用租约，Dispose 归还并可能触发关闭收尾。
public sealed class InvocationLease : IDisposable
{
    private Action? _release;
    internal InvocationLease(CallbackId callbackId, PackageCallbackKind kind, Delegate callback, Action release)
    {
        CallbackId = callbackId; Kind = kind; Callback = callback; _release = release;
    }
    public CallbackId CallbackId { get; }
    public PackageCallbackKind Kind { get; }
    internal Delegate Callback { get; }
    public void Dispose() { var release = _release; _release = null; release?.Invoke(); }
}

// 包回调注册表：注册/租借/关闭回调，隔离异常并防护 ALC 卸载竞态。
public sealed class PackageInvocationRegistry
{
    // 负责宿主侧四项正确性协议（非安全沙箱）：
    // 1) 异常隔离：Invoke 边界捕获回调异常转为失败结果，防止打断框架主循环；
    // 2) ALC 卸载竞态防护：Closing 拒新请求，待 Active 归零后 CompleteClose 才卸载 ALC；
    // 3) Close-from-callback 重入延迟：Completing 标志确保最外层调用返回后再清理；
    // 4) Exit-only 例外：关闭阶段仅放行一次 Exit 生命周期回调（AllowExit）。
    private readonly Dictionary<CallbackId, CallbackCell> _callbacks = [];
    private readonly Dictionary<PackageSessionKey, SessionState> _sessions = [];
    private readonly List<string> _diagnostics = [];
    public int CallbackCount => _callbacks.Count;
    public int SessionCount => _sessions.Count;
    public IReadOnlyList<string> Diagnostics => _diagnostics;
    public PackageRegistryRootCount RootCount => new(_sessions.Count, _callbacks.Count, _sessions.Values.Sum(session => session.Active));

    /// <summary>记录一条宿主侧诊断（如候选批次整批拒绝原因）；与回调失败诊断共用同一有界缓冲。</summary>
    public void RecordDiagnostic(string value) => Record(value);

    /// <summary>查询指定目录是否仍有尚未完成关闭的会话（含正在排空中的关闭会话）。</summary>
    public bool HasActiveSessionForFolder(string folderName)
    {
        foreach (var pair in _sessions)
            if (string.Equals(pair.Key.FolderName, folderName, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>查询指定目录当前仍处于借用中的租约总数。</summary>
    public int GetActiveLeasesForFolder(string folderName)
    {
        var active = 0;
        foreach (var pair in _sessions)
            if (string.Equals(pair.Key.FolderName, folderName, StringComparison.OrdinalIgnoreCase))
                active += pair.Value.Active;
        return active;
    }

    public void RegisterSession(PackageSessionKey sessionKey, Action release)
    {
        _sessions.Add(sessionKey, new SessionState(release));
    }

    public CallbackId Register(PackageSessionKey owner, PackageCallbackKind kind, Delegate callback)
    {
        if (!_sessions.ContainsKey(owner))
            throw new InvalidOperationException("Session is not registered.");
        var id = CallbackId.Create();
        _callbacks.Add(id, new(owner, kind, callback));
        return id;
    }

    public InvocationResult<T> Invoke<T>(CallbackId id, PackageSessionKey owner, PackageCallbackKind kind, Func<Delegate, T> invoke)
        => Invoke(id, owner, kind, in invoke, static (callback, fn) => fn(callback));

    /// <summary>
    /// 零分配包回调调用：以泛型状态参数配合静态委托消除调用方闭包，并在方法内以 try/finally
    /// 直接维护会话活跃计数与关闭排空，不再每次回调分配 InvocationLease 与 Release 闭包。
    /// </summary>
    public InvocationResult<TResult> Invoke<TState, TResult>(
        CallbackId id,
        PackageSessionKey owner,
        PackageCallbackKind kind,
        in TState state,
        Func<Delegate, TState, TResult> invoke)
    {
        if (!_callbacks.TryGetValue(id, out var cell)
            || cell.Owner != owner
            || cell.Kind != kind
            || !_sessions.TryGetValue(owner, out var session)
            || session.Closing && !(session.AllowExit && kind == PackageCallbackKind.Exit))
        {
            Record($"CallbackRejected:{kind}");
            return new(false, PackageResultReason.CallbackRejected, default);
        }

        session.Active++;
        try
        {
            return new(true, PackageResultReason.None, invoke(cell.Callback, state));
        }
        catch (SettingAccessException exception)
        {
            // 设置读取出错是作者写错了 key 或 reader，不能跟普通回调异常一样静默吞掉——否则表现
            // 成"开关点了没反应"，没人查得出来。单独归类，由 PackageRotationProxy 把该 rotation 停掉。
            // 原文随结果交回调用方（`Fault`），proxy 从这里取详情打日志。
            Record($"SettingFault:{exception.Message}");
            return new(false, PackageResultReason.SettingFault, default, exception);
        }
        catch (Exception exception)
        {
            // 隔离回调异常并按 session+(kind, 异常类型) 限流记录 Warning，防止每帧 OnUpdate 异常刷满日志。
            if (ShouldLogFault(session, kind, exception))
                CoreLogger.Warning($"ACR callback {kind} faulted; the fault is isolated at the invocation boundary and the host continues. {exception}");
            Record($"CallbackFailed:{kind}");
            return new(false, PackageResultReason.CallbackFailed, default, exception);
        }
        finally
        {
            Release(owner, session);
        }
    }

    public InvocationLease? TryAcquire(CallbackId id, PackageSessionKey owner, PackageCallbackKind kind)
    {
        // 职责 2/3 的入口闸：关闭中的 session 拒绝新 lease（唯一例外是关闭阶段放行的一次
        // Exit 生命周期回调：AllowExit && kind==Exit）。这保证 ALC 不会被在它仍被
        // 调用时卸载。Owner/Kind 复核是宿主侧接线 bug 兜底（防止把别的 session 或别的
        // callback 类型的 id 误传进来），不是 ACR 不可信。
        if (!_callbacks.TryGetValue(id, out var cell)
            || cell.Owner != owner
            || cell.Kind != kind
            || !_sessions.TryGetValue(owner, out var session)
            || session.Closing && !(session.AllowExit && kind == PackageCallbackKind.Exit))
            return null;

        session.Active++;
        return new(id, kind, cell.Callback, () => Release(owner, session));
    }

    private void Release(PackageSessionKey owner, SessionState session)
    {
        // 职责 2/3：lease 归还时递减进行中计数；若关闭已请求且这是最后一个进行中的回调，
        // 由它负责触发 CompleteClose——这保证 ALC 卸载发生在最后一个回调返回之后。
        // Completing 检查防止 AfterDrain（Exit 回调）期间 Release 重入 CompleteClose。
        session.Active--;
        if (session.Closing && !session.Completing && session.Active == 0)
            CompleteClose(owner, session);
    }

    public void Close(PackageSessionKey sessionKey, Action? afterDrain = null)
    {
        if (!_sessions.TryGetValue(sessionKey, out var session) || session.Closing)
            return;
        // 关闭 gate 先立：置 Closing=true，此后 TryAcquire 拒绝新回调（职责 2）。
        // afterDrain 在 CompleteClose 里、移除回调 cell 之前执行，用于投递唯一允许的 Exit
        // 生命周期回调并做 owned-work 清理。若此刻已无进行中的回调则直接收尾；否则等最后一个
        // lease 归还时由 Release 触发 CompleteClose（make-before-drain-then-unload）。
        session.Closing = true;
        session.AfterDrain = afterDrain;
        if (session.Active == 0)
            CompleteClose(sessionKey, session);
    }

    private void CompleteClose(PackageSessionKey sessionKey, SessionState session)
    {
        // 此时 gate 已关且普通 lease 全部 drain 完。按严格顺序收尾，顺序不可调：
        // 1) Completing=true 阻止 Release 重入；AllowExit=true 仅放行 afterDrain 里的 Exit。
        // 2) 先跑 afterDrain（owner 清理 + 唯一 Exit 生命周期回调），失败只记诊断不中断顺序。
        // 3) 再移除该 session 的全部 callback cell——必须在 Exit 投递之后，否则 Exit 找不到 cell。
        // 4) 最后才调用 session.Release()（触发 collectible ALC.Unload）。若先 unload，
        //    afterDrain 的代码就运行在已卸载的 ALC 里（职责 2 防的崩溃）。
        session.Completing = true;
        session.AllowExit = true;
        try { session.AfterDrain?.Invoke(); }
        catch (Exception exception)
        {
            CoreLogger.Error($"Package session {sessionKey} AfterDrain cleanup failed. {exception}");
            Record("CloseCleanupFailed");
        }
        finally { session.AllowExit = false; }

        var callbacks = _callbacks.ToArray();
        for (var index = 0; index < callbacks.Length; index++)
        {
            var callback = callbacks[index];
            if (callback.Value.Owner == sessionKey)
                _callbacks.Remove(callback.Key);
        }

        _sessions.Remove(sessionKey);
        // 最后一步：释放 package root，触发 collectible ALC 卸载。
        // 这一步失败必须留痕：它的后果是那次 `Unload()` 没发生（闭包中途抛了）。`_diagnostics` 里的字符串
        // 没有生产读取方，`CloseReleaseFailed` 更不会有人读到，所以这一类的失败一律 Error + Record 两条都写。
        try { session.Release(); }
        catch (Exception exception)
        {
            CoreLogger.Error($"Package session {sessionKey} release failed; the package ALC was not unloaded. {exception}");
            Record("CloseReleaseFailed");
        }
    }

    private void Record(string value)
    {
        const int capacity = 128;
        if (_diagnostics.Count == capacity)
            _diagnostics.RemoveAt(0);
        _diagnostics.Add(value);
    }

    // 按会话维度门控（同一 session 内每种 (kind, 异常类型) 只打一条 Warning），随会话关闭重置。
    private static bool ShouldLogFault(SessionState session, PackageCallbackKind kind, Exception exception)
    {
        session.FaultLogKeys ??= [];
        return session.FaultLogKeys.Add(HashCode.Combine((int)kind, exception.GetType()));
    }
    // 内部结构：回调单元（owner/kind/委托）。
    private sealed record CallbackCell(
        // 所属会话。
        PackageSessionKey Owner,
        // 回调种类。
        PackageCallbackKind Kind,
        // 回调委托。
        Delegate Callback);
    // 关闭协议的状态机字段：Active=进行中的 lease 计数（drain 判据）；Closing=已请求关闭
    // （TryAcquire 拒新 lease）；Completing=正在执行 CompleteClose（阻止 Release 重入）；
    // AllowExit=仅在 afterDrain 期间为 true，放行唯一 Exit 生命周期回调；AfterDrain=关闭时
    // owner 注册的清理 + Exit 投递回调；FaultLogKeys=故障日志门控的键集（见 ShouldLogFault）。
    private sealed class SessionState(Action release)
    {
        public int Active;
        public bool Closing;
        public bool Completing;
        public bool AllowExit;
        public Action? AfterDrain;
        public Action Release { get; } = release;
        public HashSet<int>? FaultLogKeys;
    }
}

// 根计数快照（供诊断/容量展示）。
public readonly record struct PackageRegistryRootCount(
    // 活跃会话数。
    int Sessions,
    // 回调单元数。
    int CallbackCells,
    // 进行中的租约数。
    int ActiveLeases);
