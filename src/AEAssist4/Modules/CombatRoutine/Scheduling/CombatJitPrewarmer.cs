using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Mechanics;
using AEAssist4.TargetSelector;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 进本与切职业后台 Tier-0 JIT 预热服务：
/// 在后台线程对核心战斗调度、减伤、选敌、机制管线及当前活跃 ACR 包的具体非泛型方法执行
/// <see cref="RuntimeHelpers.PrepareMethod(RuntimeMethodHandle)"/>，并按需预热 BossModReborn 反射表达式委托；
/// 全程零副作用、零 Dalamud/MemApi 调用，且绝不跨任务保留对可回收 ACR 程序集上下文的强引用。
/// </summary>
[Service]
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "Background Tier-0 JIT warmup via RuntimeHelpers.PrepareMethod runs off the framework thread on duty entry and ACR switch.")]
[SuppressMessage("AEAssist4", "AEAS0011",
    Justification = "Dedicated dedup lock and cancellation state for idempotent background JIT prewarm tasks.")]
public sealed class CombatJitPrewarmer : IDisposable
{
    private const BindingFlags DeclaredMethodFlags =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Type[] CoreHotTypes =
    [
        typeof(CombatScheduler),
        typeof(IncomingDamageMitigation),
        typeof(ResolverLaneRunner),
        typeof(ResolverCandidateGate),
        typeof(PlanCoordinator),
        typeof(ExecutionWindowGates),
        typeof(CastSubmissionGate),
        typeof(EnemyTargetRanker),
        typeof(TargetSelectorService),
        typeof(CombatObjectiveBuilder),
        typeof(TacticalPlannerRuntime),
        typeof(TacticalActuationBridge),
        typeof(EncounterPerceptionPipeline),
        typeof(BossModRebornReflectionFallback)
    ];

    private readonly object _lock = new();
    private readonly HashSet<PackageSessionKey> _preparedSessions = [];
    private CancellationTokenSource? _cts;
    private int _corePrewarmStarted;
    private int _preparedCoreMethodCount;
    private int _preparedRotationMethodCount;
    private int _bmrPrewarmCount;
    private Task? _lastCoreTask;
    private Task? _lastRotationTask;
    private Task? _lastBmrTask;
    private int _disposed;

    /// <summary>已预热的核心战斗管线方法数量（仅供诊断与单测观测）。</summary>
    internal int PreparedCoreMethodCount => Volatile.Read(ref _preparedCoreMethodCount);

    /// <summary>已预热的 ACR 包方法数量（仅供诊断与单测观测）。</summary>
    internal int PreparedRotationMethodCount => Volatile.Read(ref _preparedRotationMethodCount);

    /// <summary>已触发的 BossModReborn 反射兜底预热次数（仅供诊断与单测观测）。</summary>
    internal int BmrPrewarmCount => Volatile.Read(ref _bmrPrewarmCount);

    /// <summary>最近一次核心方法 JIT 预热后台任务（仅供确定性单测等待）。</summary>
    internal Task? LastCoreWarmupTaskForTest => Volatile.Read(ref _lastCoreTask);

    /// <summary>最近一次 ACR 方法 JIT 预热后台任务（仅供确定性单测等待）。</summary>
    internal Task? LastRotationWarmupTaskForTest => Volatile.Read(ref _lastRotationTask);

    /// <summary>最近一次 BMR 反射预热后台任务（仅供确定性单测等待）。</summary>
    internal Task? LastBmrWarmupTaskForTest => Volatile.Read(ref _lastBmrTask);

    /// <summary>一次性在后台线程预热核心战斗调度、减伤、选敌与机制管线类型方法。</summary>
    public void PrewarmCoreAsync()
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        if (Interlocked.CompareExchange(ref _corePrewarmStarted, 1, 0) != 0)
            return;

        var token = GetOrCreateToken();
        if (token.IsCancellationRequested)
            return;

        var task = Task.Run(() =>
        {
            try
            {
                var prepared = 0;
                for (var i = 0; i < CoreHotTypes.Length; i++)
                {
                    if (token.IsCancellationRequested || Volatile.Read(ref _disposed) != 0)
                        return;
                    prepared += PrepareTypeMethods(CoreHotTypes[i], token);
                }

                Interlocked.Add(ref _preparedCoreMethodCount, prepared);
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"Core JIT prewarm failed: {ex.Message}");
            }
        });
        Volatile.Write(ref _lastCoreTask, task);
    }

    /// <summary>
    /// 按 <see cref="PackageSessionKey"/> 去重，在后台线程预热当前活跃 ACR 包程序集与委托类型方法。
    /// 仅捕获弱引用与程序集上下文名称，绝不钉死可回收 <see cref="PackageAssemblyLoadContext"/>。
    /// </summary>
    public void PrewarmRotationAsync(LoadedRotation? rotation)
    {
        if (rotation is null || Volatile.Read(ref _disposed) != 0)
            return;

        var sessionKey = rotation.SessionKey;
        lock (_lock)
        {
            if (Volatile.Read(ref _disposed) != 0)
                return;
            if (!_preparedSessions.Add(sessionKey))
                return;
            // 控制去重集合上界，避免长时间会话下重复重载无限增长。
            if (_preparedSessions.Count > 64)
            {
                _preparedSessions.Clear();
                _preparedSessions.Add(sessionKey);
            }
        }

        var token = GetOrCreateToken();
        if (token.IsCancellationRequested)
            return;

        var assemblyFileStem = string.IsNullOrWhiteSpace(rotation.AssemblyPath)
            ? null
            : Path.GetFileNameWithoutExtension(rotation.AssemblyPath);
        var expectedAlcName = string.IsNullOrWhiteSpace(assemblyFileStem)
            ? null
            : $"AEAssist4.ACR.{assemblyFileStem}.{sessionKey.Generation}";
        var weakRotationType = new WeakReference<Type>(rotation.Rotation.GetType());

        var task = Task.Run(() =>
        {
            try
            {
                if (token.IsCancellationRequested || Volatile.Read(ref _disposed) != 0)
                    return;

                var prepared = 0;
                if (!string.IsNullOrEmpty(expectedAlcName))
                {
                    var matchedAlc = FindPackageLoadContext(expectedAlcName);
                    if (matchedAlc is not null)
                        prepared += PrepareLoadContextAssemblies(matchedAlc, token);
                }

                // 兼容非 PackageRotationProxy 的宿主内嵌或单测自定义旋转实现。
                if (!token.IsCancellationRequested
                    && weakRotationType.TryGetTarget(out var rotType)
                    && rotType != typeof(PackageRotationProxy))
                {
                    prepared += PrepareTypeMethods(rotType, token);
                }

                Interlocked.Add(ref _preparedRotationMethodCount, prepared);
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"ACR JIT prewarm failed: {ex.Message}");
            }
        });
        Volatile.Write(ref _lastRotationTask, task);
    }

    /// <summary>在后台线程提前绑定 <see cref="BossModRebornReflectionFallback"/> 表达式委托，避免首次进战斗才冷编译。</summary>
    internal void PrewarmBmrFallbackAsync(BossModRebornReflectionFallback? fallback)
    {
        if (fallback is null || fallback.IsBound || Volatile.Read(ref _disposed) != 0)
            return;

        var token = GetOrCreateToken();
        if (token.IsCancellationRequested)
            return;

        var task = Task.Run(() =>
        {
            try
            {
                if (token.IsCancellationRequested || Volatile.Read(ref _disposed) != 0)
                    return;

                fallback.Prewarm();
                Interlocked.Increment(ref _bmrPrewarmCount);
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"BMR reflection fallback prewarm failed: {ex.Message}");
            }
        });
        Volatile.Write(ref _lastBmrTask, task);
    }

    private CancellationToken GetOrCreateToken()
    {
        lock (_lock)
        {
            if (Volatile.Read(ref _disposed) != 0)
                return new CancellationToken(canceled: true);
            _cts ??= new CancellationTokenSource();
            return _cts.Token;
        }
    }

    private static AssemblyLoadContext? FindPackageLoadContext(string expectedAlcName)
    {
        foreach (var alc in AssemblyLoadContext.All)
        {
            if (string.Equals(alc.Name, expectedAlcName, StringComparison.Ordinal))
                return alc;
        }
        return null;
    }

    private static int PrepareLoadContextAssemblies(AssemblyLoadContext alc, CancellationToken token)
    {
        var prepared = 0;
        foreach (var assembly in alc.Assemblies)
        {
            if (token.IsCancellationRequested)
                return prepared;

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(static t => t is not null).Cast<Type>().ToArray();
            }
            catch (Exception)
            {
                continue;
            }

            for (var i = 0; i < types.Length; i++)
            {
                if (token.IsCancellationRequested)
                    return prepared;
                prepared += PrepareTypeMethods(types[i], token);
            }
        }
        return prepared;
    }

    private static int PrepareTypeMethods(Type type, CancellationToken token)
    {
        if (type.ContainsGenericParameters || type.IsInterface)
            return 0;

        var prepared = 0;
        MethodInfo[] methods;
        try
        {
            methods = type.GetMethods(DeclaredMethodFlags);
        }
        catch (Exception)
        {
            return 0;
        }

        for (var i = 0; i < methods.Length; i++)
        {
            if (token.IsCancellationRequested)
                return prepared;

            var method = methods[i];
            if (method.IsAbstract
                || method.ContainsGenericParameters
                || (method.Attributes & MethodAttributes.PinvokeImpl) != 0
                || (method.GetMethodImplementationFlags() & MethodImplAttributes.Runtime) != 0)
            {
                continue;
            }

            try
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
                prepared++;
            }
            catch (Exception)
            {
                // 个别无法预编译的特殊方法跳过即可，不影响其余热路径预热。
            }
        }

        return prepared;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        CancellationTokenSource? cts;
        lock (_lock)
        {
            cts = _cts;
            _cts = null;
            _preparedSessions.Clear();
        }

        if (cts is not null)
        {
            try { cts.Cancel(); }
            catch (ObjectDisposedException) { }
            try { cts.Dispose(); }
            catch (ObjectDisposedException) { }
        }
    }
}
