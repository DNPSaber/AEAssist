using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Scripting;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 宿主侧受控副本机制感知脚本运行时宿：
/// 负责托管 <see cref="CompiledTimelineScript"/>（<see cref="ITimelineEncounterScript"/>）与
/// <see cref="TimelineCompiledEncounterPlan"/> 中的 <c>Observe</c> 回调、
/// 以预分配槽位管理单次 run 归属的 Variables/Flags/Ints 状态并同步至外部变量镜像、
/// 并实现独立异常（连续 3 次或初始化 1 次）与耗时（连续 5 帧 &gt; 1.0ms）熔断器。
/// 熔断后仅停用副本感知回调执行；已有/默认变量、副本时间轴、职业脚本宿与 ACR 照常运行。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0008", Justification = "Measure encounter sensor callback execution duration via Stopwatch.GetTimestamp for circuit breaker threshold (>1.0ms), not frame clock.")]
public sealed class EncounterSensorHost : IDisposable
{
    /// <summary>触发异常熔断的连续异常次数上限。</summary>
    public const int MaxConsecutiveExceptions = 3;

    /// <summary>单帧感知回调总耗时告警/熔断阈值（毫秒）。</summary>
    public const double SlowFrameThresholdMs = 1.0;

    /// <summary>触发性能熔断的连续超时帧数上限。</summary>
    public const int MaxConsecutiveSlowFrames = 5;

    private const double LogMaxTokens = 5.0;
    private const double LogRefillPerMs = 1.0 / 1000.0;

    private CompiledTimelineScript? _compiled;
    private ITimelineEncounterScript[] _directScripts;
    private readonly TimelineCompiledEncounterPlan? _encounterPlan;
    private readonly SensorContext _context;
    private readonly TimelineSchedule? _schedule;
    private readonly Action<string> _logInfo;
    private readonly Action<string> _logWarning;
    private ITimelineBlackboard? _blackboard;

    private readonly Dictionary<string, int> _variableIndexByName;
    private readonly string[] _variableNames;
    private readonly string[] _variableDefaults;
    private readonly TimelineValue[] _variableDefaultTimelineValues;
    private readonly string[] _variableValues;
    private readonly HashSet<string>[] _variableAllowedValues;

    private readonly Dictionary<string, int> _flagIndexByName;
    private readonly string[] _flagNames;
    private readonly bool[] _flagDefaults;
    private readonly bool[] _flagValues;

    private readonly Dictionary<string, int> _intIndexByName;
    private readonly string[] _intNames;
    private readonly long[] _intDefaults;
    private readonly long[] _intValues;

    private readonly Dictionary<string, TimelineValue> _variablesMirror;

    private TimelinePhaseState _currentPhaseState;
    private Dictionary<string, TimelineValue>? _externalVariablesMirror;
    private long _currentSampledAtMs;
    private long _currentCombatElapsedMs;

    private double _infoLogTokens = LogMaxTokens;
    private long _lastInfoLogRefillMs = long.MinValue;
    private double _warnLogTokens = LogMaxTokens;
    private long _lastWarnLogRefillMs = long.MinValue;

    private long _syncedRunGeneration = -1;
    private int _consecutiveExceptions;
    private int _consecutiveSlowFrames;
    private long _currentFrameTicks;
    private bool _inFrame;
    private bool _hadExceptionThisFrame;
    private bool _tripped;
    private string? _tripReason;
    private bool _disposed;

    /// <summary>使用已编译且加载进可回收 ALC 的副本感知脚本集合构造宿主。</summary>
    public EncounterSensorHost(
        CompiledTimelineScript compiled,
        TimelineCompiledEncounterPlan? encounterPlan,
        TimelineSchedule? schedule,
        Action<string>? logInfo = null,
        Action<string>? logWarning = null,
        ITimelineBlackboard? blackboard = null)
        : this(
            compiled ?? throw new ArgumentNullException(nameof(compiled)),
            [],
            encounterPlan,
            schedule,
            logInfo,
            logWarning,
            blackboard)
    {
    }

    /// <summary>使用显式提取的副本感知计划构造宿主（供无需 Roslyn 编译的单元测试使用）。</summary>
    public EncounterSensorHost(
        TimelineCompiledEncounterPlan encounterPlan,
        TimelineSchedule? schedule,
        Action<string>? logInfo = null,
        Action<string>? logWarning = null,
        ITimelineBlackboard? blackboard = null)
        : this(
            null,
            [],
            encounterPlan ?? throw new ArgumentNullException(nameof(encounterPlan)),
            schedule,
            logInfo,
            logWarning,
            blackboard)
    {
    }

    private EncounterSensorHost(
        CompiledTimelineScript? compiled,
        ITimelineEncounterScript[] directScripts,
        TimelineCompiledEncounterPlan? encounterPlan,
        TimelineSchedule? schedule,
        Action<string>? logInfo,
        Action<string>? logWarning,
        ITimelineBlackboard? blackboard = null)
    {
        _compiled = compiled;
        _directScripts = directScripts;
        _encounterPlan = encounterPlan;
        _schedule = schedule;
        _logInfo = logInfo ?? CoreLogger.Info;
        _logWarning = logWarning ?? CoreLogger.Warning;
        _blackboard = blackboard;
        _context = new SensorContext(this);

        var varCount = encounterPlan?.Variables.Count ?? 0;
        _variableIndexByName = new Dictionary<string, int>(varCount, StringComparer.Ordinal);
        _variableNames = varCount > 0 ? new string[varCount] : [];
        _variableDefaults = varCount > 0 ? new string[varCount] : [];
        _variableDefaultTimelineValues = varCount > 0 ? new TimelineValue[varCount] : [];
        _variableValues = varCount > 0 ? new string[varCount] : [];
        _variableAllowedValues = varCount > 0 ? new HashSet<string>[varCount] : [];

        var flagCount = encounterPlan?.Flags.Count ?? 0;
        _flagIndexByName = new Dictionary<string, int>(flagCount, StringComparer.Ordinal);
        _flagNames = flagCount > 0 ? new string[flagCount] : [];
        _flagDefaults = flagCount > 0 ? new bool[flagCount] : [];
        _flagValues = flagCount > 0 ? new bool[flagCount] : [];

        var intCount = encounterPlan?.Ints.Count ?? 0;
        _intIndexByName = new Dictionary<string, int>(intCount, StringComparer.Ordinal);
        _intNames = intCount > 0 ? new string[intCount] : [];
        _intDefaults = intCount > 0 ? new long[intCount] : [];
        _intValues = intCount > 0 ? new long[intCount] : [];

        _variablesMirror = new Dictionary<string, TimelineValue>(varCount + flagCount + intCount, StringComparer.Ordinal);

        if (encounterPlan is not null)
        {
            for (var i = 0; i < varCount; i++)
            {
                var variable = encounterPlan.Variables[i];
                _variableIndexByName[variable.Name] = i;
                _variableNames[i] = variable.Name;
                _variableDefaults[i] = variable.DefaultValue;
                _variableValues[i] = variable.DefaultValue;

                var defaultTv = TimelineValue.FromUtf8String(variable.DefaultValue);
                _variableDefaultTimelineValues[i] = defaultTv;
                _variablesMirror[variable.Name] = defaultTv;

                var allowed = new HashSet<string>(variable.AllowedValues.Count + 1, StringComparer.Ordinal)
                {
                    variable.DefaultValue
                };
                for (var a = 0; a < variable.AllowedValues.Count; a++)
                    allowed.Add(variable.AllowedValues[a]);
                _variableAllowedValues[i] = allowed;
            }

            for (var i = 0; i < flagCount; i++)
            {
                var flag = encounterPlan.Flags[i];
                _flagIndexByName[flag.Name] = i;
                _flagNames[i] = flag.Name;
                _flagDefaults[i] = flag.DefaultValue;
                _flagValues[i] = flag.DefaultValue;
                _variablesMirror[flag.Name] = TimelineValue.FromBool(flag.DefaultValue);
            }

            for (var i = 0; i < intCount; i++)
            {
                var intState = encounterPlan.Ints[i];
                _intIndexByName[intState.Name] = i;
                _intNames[i] = intState.Name;
                _intDefaults[i] = intState.DefaultValue;
                _intValues[i] = intState.DefaultValue;
                _variablesMirror[intState.Name] = TimelineValue.FromInt64(intState.DefaultValue);
            }
        }
    }

    /// <summary>使用工厂创建副本感知脚本实例；若构造阶段抛异常则立即触发熔断（1 次初始化异常即停用感知回调）。</summary>
    public static EncounterSensorHost CreateWithInitializer(
        Func<ITimelineEncounterScript> factory,
        TimelineSchedule? schedule,
        Action<string>? logInfo = null,
        Action<string>? logWarning = null,
        ITimelineBlackboard? blackboard = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var warn = logWarning ?? CoreLogger.Warning;
        try
        {
            var script = factory();
            return new EncounterSensorHost(null, [script], null, schedule, logInfo, warn, blackboard);
        }
        catch (Exception ex)
        {
            var host = new EncounterSensorHost(null, [], null, schedule, logInfo, warn, blackboard);
            if (CombatLog.IsActive)
            {
                CombatLog.Error(
                    CombatLogCategory.Enc,
                    "enc.sensor.error",
                    nameof(EncounterSensorHost),
                    ex.Message,
                    CombatLog.Field("reason", "initialization"),
                    CombatLog.Field("strikes", 1L),
                    CombatLog.Field("elapsedMs", 0.0),
                    CombatLog.Field("exceptionType", ex.GetType().Name),
                    CombatLog.Field("msg", ex.Message));
            }
            host.Trip($"initialization exception ({ex.GetType().Name}: {ex.Message})", strikes: 1, elapsedMs: 0.0, exceptionType: ex.GetType().Name, msg: ex.Message);
            return host;
        }
    }

    /// <summary>构造一个已处于熔断停用状态的副本感知宿主（例如脚本构造阶段异常回退）。</summary>
    public static EncounterSensorHost CreateTripped(
        string reason,
        TimelineSchedule? schedule,
        Action<string>? logInfo = null,
        Action<string>? logWarning = null,
        ITimelineBlackboard? blackboard = null)
    {
        var host = new EncounterSensorHost(null, [], null, schedule, logInfo, logWarning, blackboard);
        host.Trip(reason, strikes: 1, elapsedMs: 0.0, exceptionType: null, msg: reason);
        return host;
    }

    /// <summary>副本感知熔断器是否已跳闸停用。</summary>
    public bool IsTripped => _tripped;

    /// <summary>熔断跳闸原因（未跳闸时为 null）。</summary>
    public string? TripReason => _tripReason;

    /// <summary>副本感知脚本扩展当前是否仍处于可用状态。</summary>
    public bool IsActive => !_tripped && !_disposed && HasActiveBacking;

    /// <summary>当前 run 变量、标志与整数状态的只读镜像（供诊断与测试读取）。</summary>
    public IReadOnlyDictionary<string, TimelineValue> Variables => _variablesMirror;

    /// <summary>当前绑定的时间轴单局跨阶段黑板（直接读取解释器绑定实例，无全局静态回退）。</summary>
    public ITimelineBlackboard? Blackboard => _blackboard;

    /// <summary>显式绑定或解绑时间轴单局跨阶段黑板。</summary>
    public void AttachBlackboard(ITimelineBlackboard? blackboard) => _blackboard = blackboard;

    /// <summary>当前帧上下文实例（仅供受控回调与单元测试读写）。</summary>
    internal ITimelineEncounterContext Context => _context;

    private bool HasActiveBacking =>
        (_compiled is not null && _compiled.EncounterScripts.Count > 0)
        || _directScripts.Length > 0
        || _encounterPlan is not null;

    /// <summary>与解释器 <see cref="TimelineInterpreter.RunGeneration"/> 对齐：代次变化时将全部变量/标志/整数复位回声明默认值。</summary>
    public void SyncRun(long runGeneration)
    {
        if (_syncedRunGeneration == runGeneration)
            return;
        _syncedRunGeneration = runGeneration;
        ResetState();
    }

    /// <summary>与解释器 <see cref="TimelineInterpreter.RunGeneration"/> 对齐并将默认值同步到外部变量镜像。</summary>
    internal void SyncRun(long runGeneration, Dictionary<string, TimelineValue>? externalVariablesMirror)
    {
        if (_syncedRunGeneration == runGeneration)
            return;
        _syncedRunGeneration = runGeneration;
        if (externalVariablesMirror is not null)
            _externalVariablesMirror = externalVariablesMirror;
        ResetState();
        if (!_inFrame)
            _externalVariablesMirror = null;
    }

    /// <summary>将全部声明的变量、标志与整数复位回默认值并同步到外部镜像（不重置熔断器状态）。</summary>
    public void ResetState()
    {
        for (var i = 0; i < _variableValues.Length; i++)
        {
            var defaultVal = _variableDefaults[i];
            var defaultTv = _variableDefaultTimelineValues[i];
            _variableValues[i] = defaultVal;
            _variablesMirror[_variableNames[i]] = defaultTv;
            if (_externalVariablesMirror is not null)
                _externalVariablesMirror[_variableNames[i]] = defaultTv;
        }

        for (var i = 0; i < _flagValues.Length; i++)
        {
            var value = _flagDefaults[i];
            var tv = TimelineValue.FromBool(value);
            _flagValues[i] = value;
            _variablesMirror[_flagNames[i]] = tv;
            if (_externalVariablesMirror is not null)
                _externalVariablesMirror[_flagNames[i]] = tv;
        }

        for (var i = 0; i < _intValues.Length; i++)
        {
            var value = _intDefaults[i];
            var tv = TimelineValue.FromInt64(value);
            _intValues[i] = value;
            _variablesMirror[_intNames[i]] = tv;
            if (_externalVariablesMirror is not null)
                _externalVariablesMirror[_intNames[i]] = tv;
        }
    }

    /// <summary>开始一帧的感知上下文与耗时计数。</summary>
    public void BeginFrame(
        in CombatFrame frame,
        TimelinePhaseState phaseState,
        Dictionary<string, TimelineValue>? externalVariablesMirror = null)
    {
        _currentPhaseState = phaseState;
        _externalVariablesMirror = externalVariablesMirror;
        _currentSampledAtMs = frame.Header.SampledAtMs;
        _currentCombatElapsedMs = frame.Encounter.CombatElapsedMs ?? 0L;
        _currentFrameTicks = 0;
        _hadExceptionThisFrame = false;
        _inFrame = true;
    }

    /// <summary>在阶段迁移后刷新本帧内的阶段状态快照（保留本帧累计耗时）。</summary>
    internal void UpdatePhaseState(TimelinePhaseState phaseState)
    {
        _currentPhaseState = phaseState;
    }

    /// <summary>同步解释器执行声明式 <c>SetVariable</c> 传感器后的变量值，保持镜像一致。返回是否通过声明与域校验并被采纳。</summary>
    internal bool ApplyDeclarativeVariable(string name, string value)
    {
        if (_disposed || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(value))
            return false;
        if (!_variableIndexByName.TryGetValue(name, out var idx))
            return false;
        if (!_variableAllowedValues[idx].Contains(value))
            return false;

        var oldVal = _variableValues[idx];
        if (string.Equals(oldVal, value, StringComparison.Ordinal))
            return true;

        _variableValues[idx] = value;
        _variablesMirror[name] = TimelineValue.FromUtf8String(value);
        Blackboard?.SetVariable(name, value, "enc");

        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Enc,
                "enc.sensor.var",
                nameof(EncounterSensorHost),
                null,
                CombatLog.Field("key", name),
                CombatLog.Field("oldVal", oldVal),
                CombatLog.Field("newVal", value),
                CombatLog.Field("kind", "variable"),
                CombatLog.Field("source", "declarative"));
        }

        return true;
    }

    /// <summary>结束一帧的耗时统计并在连续超时达到阈值时熔断。</summary>
    public void EndFrame()
    {
        if (!_inFrame)
            return;
        _inFrame = false;
        _externalVariablesMirror = null;
        if (!_hadExceptionThisFrame)
            _consecutiveExceptions = 0;
        _hadExceptionThisFrame = false;
        EvaluateFrameDuration(_currentFrameTicks);
    }

    /// <summary>以零分配与异常/耗时熔断守卫调用 <c>Observe</c> 感知回调。</summary>
    public void InvokeObserve(TimelineEncounterSensorCallback callback, in CombatFrame frame)
    {
        if (!IsActive || callback is null)
            return;

        var standaloneFrame = !_inFrame;
        if (standaloneFrame)
        {
            _currentSampledAtMs = frame.Header.SampledAtMs;
            _currentCombatElapsedMs = frame.Encounter.CombatElapsedMs ?? 0L;
            _currentFrameTicks = 0;
        }

        var start = Stopwatch.GetTimestamp();
        try
        {
            callback(in frame, _context);
            if (standaloneFrame)
                _consecutiveExceptions = 0;
        }
        catch (Exception ex)
        {
            if (!standaloneFrame)
                _hadExceptionThisFrame = true;
            var elapsedMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            HandleCallbackException(callback.Method.DeclaringType?.Name ?? "<sensor>", callback.Method.Name, ex, elapsedMs);
        }
        finally
        {
            _currentFrameTicks += Stopwatch.GetTimestamp() - start;
            if (standaloneFrame && IsActive)
                EvaluateFrameDuration(_currentFrameTicks);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _inFrame = false;
        _externalVariablesMirror = null;

        Array.Clear(_directScripts);
        _directScripts = [];

        var compiled = _compiled;
        _compiled = null;
        compiled?.Dispose();
    }

    private void HandleCallbackException(string scriptName, string methodName, Exception ex, double elapsedMs)
    {
        _consecutiveExceptions++;
        _logWarning($"Encounter sensor '{scriptName}.{methodName}' threw {ex.GetType().Name}: {ex.Message}");
        if (CombatLog.IsActive)
        {
            CombatLog.Error(
                CombatLogCategory.Enc,
                "enc.sensor.error",
                nameof(EncounterSensorHost),
                ex.Message,
                CombatLog.Field("reason", $"{scriptName}.{methodName}"),
                CombatLog.Field("strikes", (long)_consecutiveExceptions),
                CombatLog.Field("elapsedMs", elapsedMs),
                CombatLog.Field("exceptionType", ex.GetType().Name),
                CombatLog.Field("msg", ex.Message));
        }
        if (_consecutiveExceptions >= MaxConsecutiveExceptions)
        {
            Trip(
                $"consecutive exceptions ({_consecutiveExceptions}) in '{scriptName}.{methodName}'",
                strikes: _consecutiveExceptions,
                elapsedMs: elapsedMs,
                exceptionType: ex.GetType().Name,
                msg: ex.Message);
        }
    }

    private void EvaluateFrameDuration(long ticks)
    {
        if (_tripped || _disposed)
            return;

        var elapsedMs = ticks * 1000.0 / Stopwatch.Frequency;
        if (elapsedMs > SlowFrameThresholdMs)
        {
            _consecutiveSlowFrames++;
            if (_consecutiveSlowFrames >= MaxConsecutiveSlowFrames)
            {
                Trip(
                    $"frame duration {elapsedMs:F2}ms > {SlowFrameThresholdMs:F1}ms for {_consecutiveSlowFrames} consecutive frames",
                    strikes: _consecutiveSlowFrames,
                    elapsedMs: elapsedMs);
            }
        }
        else
        {
            _consecutiveSlowFrames = 0;
        }
    }

    private void Trip(
        string reason,
        int strikes = 0,
        double elapsedMs = 0.0,
        string? exceptionType = null,
        string? msg = null)
    {
        if (_tripped)
            return;
        _tripped = true;
        _tripReason = reason;
        _logWarning($"Encounter sensor circuit breaker tripped ({reason}); sensor callbacks disabled while timeline and ACR continue.");
        if (CombatLog.IsActive)
        {
            CombatLog.Error(
                CombatLogCategory.Enc,
                "enc.sensor.trip",
                nameof(EncounterSensorHost),
                reason,
                CombatLog.Field("reason", reason),
                CombatLog.Field("strikes", (long)strikes),
                CombatLog.Field("elapsedMs", elapsedMs),
                exceptionType is null ? CombatLog.FieldNull("exceptionType") : CombatLog.Field("exceptionType", exceptionType),
                msg is null ? CombatLog.FieldNull("msg") : CombatLog.Field("msg", msg));
        }
    }

    private void LogRateLimited(bool warning, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        var nowMs = _currentSampledAtMs;
        if (warning)
        {
            if (!TryConsumeToken(ref _warnLogTokens, ref _lastWarnLogRefillMs, nowMs))
                return;
            _logWarning($"[EncounterSensor] {message}");
            if (CombatLog.IsActive)
                CombatLog.Warning(CombatLogCategory.Enc, "enc.sensor.log", nameof(EncounterSensorHost), message);
        }
        else
        {
            if (!TryConsumeToken(ref _infoLogTokens, ref _lastInfoLogRefillMs, nowMs))
                return;
            _logInfo($"[EncounterSensor] {message}");
            if (CombatLog.IsActive)
                CombatLog.Info(CombatLogCategory.Enc, "enc.sensor.log", nameof(EncounterSensorHost), message);
        }
    }

    private static bool TryConsumeToken(ref double tokens, ref long lastRefillMs, long nowMs)
    {
        if (lastRefillMs == long.MinValue)
        {
            lastRefillMs = nowMs;
            tokens = LogMaxTokens;
        }
        else if (nowMs > lastRefillMs)
        {
            tokens = Math.Min(LogMaxTokens, tokens + (nowMs - lastRefillMs) * LogRefillPerMs);
            lastRefillMs = nowMs;
        }
        else if (nowMs < lastRefillMs)
        {
            lastRefillMs = nowMs;
        }

        if (tokens < 1.0)
            return false;

        tokens -= 1.0;
        return true;
    }

    private sealed class SensorContext(EncounterSensorHost host) : ITimelineEncounterContext
    {
        public TimelinePhaseState PhaseState => host._currentPhaseState;
        public TimelineSchedule? Schedule => host._schedule;
        public long CombatElapsedMs => host._currentCombatElapsedMs;
        public ITimelineBlackboard? Blackboard => host.Blackboard;

        public string GetVariable(string name)
        {
            if (!string.IsNullOrEmpty(name) && host._variableIndexByName.TryGetValue(name, out var idx))
                return host._variableValues[idx];

            host.LogRateLimited(warning: true, $"Dropped undeclared variable read '{name}'.");
            return string.Empty;
        }

        public void SetVariable(string name, string value)
        {
            if (string.IsNullOrEmpty(name) || !host._variableIndexByName.TryGetValue(name, out var idx))
            {
                host.LogRateLimited(warning: true, $"Dropped undeclared variable write '{name}'.");
                return;
            }

            if (string.IsNullOrEmpty(value) || !host._variableAllowedValues[idx].Contains(value))
            {
                host.LogRateLimited(warning: true, $"Dropped out-of-domain variable write '{name}'='{value}'.");
                return;
            }

            var oldVal = host._variableValues[idx];
            if (string.Equals(oldVal, value, StringComparison.Ordinal))
                return;

            host._variableValues[idx] = value;
            var tv = TimelineValue.FromUtf8String(value);
            host._variablesMirror[name] = tv;
            if (host._externalVariablesMirror is not null)
                host._externalVariablesMirror[name] = tv;
            host.Blackboard?.SetVariable(name, value, "enc");

            if (CombatLog.IsActive)
            {
                CombatLog.Info(
                    CombatLogCategory.Enc,
                    "enc.sensor.var",
                    nameof(EncounterSensorHost),
                    null,
                    CombatLog.Field("key", name),
                    CombatLog.Field("oldVal", oldVal),
                    CombatLog.Field("newVal", value),
                    CombatLog.Field("kind", "variable"),
                    CombatLog.Field("source", "script"));
            }
        }

        public bool GetFlag(string name)
        {
            if (!string.IsNullOrEmpty(name) && host._flagIndexByName.TryGetValue(name, out var idx))
                return host._flagValues[idx];

            host.LogRateLimited(warning: true, $"Dropped undeclared flag read '{name}'.");
            return false;
        }

        public void SetFlag(string name, bool value)
        {
            if (string.IsNullOrEmpty(name) || !host._flagIndexByName.TryGetValue(name, out var idx))
            {
                host.LogRateLimited(warning: true, $"Dropped undeclared flag write '{name}'.");
                return;
            }

            var oldVal = host._flagValues[idx];
            host._flagValues[idx] = value;
            var tv = TimelineValue.FromBool(value);
            host._variablesMirror[name] = tv;
            if (host._externalVariablesMirror is not null)
                host._externalVariablesMirror[name] = tv;
            host.Blackboard?.SetFlag(name, value, "enc");

            if (oldVal != value && CombatLog.IsActive)
            {
                CombatLog.Info(
                    CombatLogCategory.Enc,
                    "enc.sensor.var",
                    nameof(EncounterSensorHost),
                    null,
                    CombatLog.Field("key", name),
                    CombatLog.Field("oldVal", oldVal),
                    CombatLog.Field("newVal", value),
                    CombatLog.Field("kind", "flag"),
                    CombatLog.Field("source", "script"));
            }
        }

        public long GetInt(string name)
        {
            if (!string.IsNullOrEmpty(name) && host._intIndexByName.TryGetValue(name, out var idx))
                return host._intValues[idx];

            host.LogRateLimited(warning: true, $"Dropped undeclared int read '{name}'.");
            return 0L;
        }

        public void SetInt(string name, long value)
        {
            if (string.IsNullOrEmpty(name) || !host._intIndexByName.TryGetValue(name, out var idx))
            {
                host.LogRateLimited(warning: true, $"Dropped undeclared int write '{name}'.");
                return;
            }

            var oldVal = host._intValues[idx];
            host._intValues[idx] = value;
            var tv = TimelineValue.FromInt64(value);
            host._variablesMirror[name] = tv;
            if (host._externalVariablesMirror is not null)
                host._externalVariablesMirror[name] = tv;
            host.Blackboard?.SetInt(name, value, "enc");

            if (oldVal != value && CombatLog.IsActive)
            {
                CombatLog.Info(
                    CombatLogCategory.Enc,
                    "enc.sensor.var",
                    nameof(EncounterSensorHost),
                    null,
                    CombatLog.Field("key", name),
                    CombatLog.Field("oldVal", oldVal),
                    CombatLog.Field("newVal", value),
                    CombatLog.Field("kind", "int"),
                    CombatLog.Field("source", "script"));
            }
        }

        public void LogInfo(string message) => host.LogRateLimited(warning: false, message);

        public void LogWarning(string message) => host.LogRateLimited(warning: true, message);
    }
}
