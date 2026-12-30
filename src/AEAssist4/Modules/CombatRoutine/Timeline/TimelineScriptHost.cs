using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Scripting;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 宿主侧受控 C# 时间轴脚本运行时宿：
/// 负责托管 <see cref="CompiledTimelineScript"/>（<see cref="ITimelineJobScript"/>）与
/// <see cref="TimelineCompiledJobPlan"/> 中的 <c>Run</c>/<c>Poll</c> 回调、
/// 以预分配槽位管理单次 run 归属的 Flags/Ints 状态、
/// 以零堆分配方式缓冲与按白名单校验脚本输出、并实现异常（连续 3 次或初始化 1 次）与耗时（连续 5 帧 &gt; 1.0ms）熔断器。
/// 熔断后仅停用脚本回调执行，声明式时间轴与 ACR 照常运行。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0008", Justification = "Measure script callback execution duration via Stopwatch.GetTimestamp for circuit breaker threshold (>1.0ms), not frame clock.")]
public sealed class TimelineScriptHost : IDisposable
{
    /// <summary>触发异常熔断的连续异常次数上限。</summary>
    public const int MaxConsecutiveExceptions = 3;

    /// <summary>单帧脚本回调总耗时告警/熔断阈值（毫秒）。</summary>
    public const double SlowFrameThresholdMs = 1.0;

    /// <summary>触发性能熔断的连续超时帧数上限。</summary>
    public const int MaxConsecutiveSlowFrames = 5;

    /// <summary>受控原生界面提示的最小节流间隔（毫秒）。</summary>
    public const long NotifyCooldownMs = 2_000;

    /// <summary>受控目标请求允许的最大 TTL 上限（毫秒）。</summary>
    public const long MaxRequestedTargetTtlMs = 10_000;

    /// <summary>炮台引导通道请求允许的最大 TTL 上限（毫秒）。</summary>
    public const long MaxGuidanceTtlMs = 60_000;

    /// <summary>HoldBurst 允许的最大持续时间上限（毫秒）。</summary>
    public const long MaxHoldBurstDurationMs = 300_000;

    /// <summary>SetTargetSwitchPolicy 允许的最大索敌距离上限（米）。</summary>
    public const float MaxTargetSwitchRangeYalms = 100f;

    private const int MaxCommandArgPoolRetained = 128;
    private const double LogMaxTokens = 5.0;
    private const double LogRefillPerMs = 1.0 / 1000.0;

    private CompiledTimelineScript? _compiled;
    private ITimelineJobScript[] _directScripts;
    private readonly TimelineCompiledJobPlan? _jobPlan;
    private readonly JobContext _context;
    private readonly TimelineSchedule? _schedule;
    private readonly IReadOnlySet<string> _mutationKeys;
    private readonly IReadOnlySet<string> _commandNames;
    private readonly IReadOnlyDictionary<string, CommandSpec>? _commandSpecs;
    private readonly IReadOnlySet<string> _hotkeyKeys;
    private readonly Action<string> _logInfo;
    private readonly Action<string> _logWarning;
    private readonly Action<string, TimelineNotifyKind>? _notifySink;
    private ITimelineBlackboardRead? _blackboard;

    private readonly Dictionary<string, int> _flagIndexByName;
    private readonly string[] _flagNames;
    private readonly bool[] _flagDefaults;
    private readonly bool[] _flagValues;

    private readonly Dictionary<string, int> _intIndexByName;
    private readonly string[] _intNames;
    private readonly long[] _intDefaults;
    private readonly long[] _intValues;

    private readonly Dictionary<string, TimelineDeclaredOption> _optionDefs;
    private readonly Dictionary<string, string> _optionValues;

    private readonly Dictionary<string, TimelineValue> _variablesMirror;

    private readonly List<string> _pendingMutations = [];
    private readonly List<string> _pendingCommands = [];
    private readonly List<TimelineScriptCommandCall> _pendingCommandCalls = [];
    private readonly List<Dictionary<string, TimelineValue>> _commandArgPool = [];
    private int _commandArgPoolUsed;
    private readonly List<string> _pendingHotkeys = [];
    private bool? _pendingBurstHold;
    private long _pendingBurstMaxDurationMs;
    private bool _pendingBurstPhaseBound;
    private bool? _pendingAutoTargetSuspend;
    private bool _pendingAutoTargetSuspendPhaseBound;
    private TimelineTargetPriority? _pendingTargetPriority;
    private bool _pendingTargetPriorityPhaseBound;
    private ulong _pendingRequestedTargetId;
    private long _pendingRequestedTargetTtlMs;
    private bool _pendingTurretPrePosSet;
    private bool _pendingTurretPrePosClear;
    private float _pendingTurretPrePosX;
    private float _pendingTurretPrePosZ;
    private float _pendingTurretPrePosTolerance;
    private float _pendingTurretPrePosMaxDetour;
    private long _pendingTurretPrePosTtlMs;
    private bool _pendingTurretPrePosPhaseBound;
    private TimelineTurretHoldMode? _pendingTurretHoldMode;
    private long _pendingTurretHoldTtlMs;
    private bool _pendingTurretHoldPhaseBound;
    private PartyPositionMask? _pendingAmPreferredMask;
    private bool _pendingAmPreferClosest;
    private long _pendingAmPreferredTtlMs;
    private bool _pendingAmPreferredPhaseBound;
    private TimelineTargetSwitchPolicy? _pendingTargetSwitchPolicy;
    private float _pendingTargetSwitchMaxRangeYalms;
    private bool _pendingTargetSwitchPhaseBound;
    private bool _hasPendingMobilityLease;
    private MobilityLease _pendingMobilityLease;
    private bool _pendingMobilityLeasePhaseBound;
    private readonly TimelineTrueNorthReservation[] _pendingTrueNorthReservations = new TimelineTrueNorthReservation[TimelinePositionalGuidanceSnapshot.MaxReservations];
    private int _pendingTrueNorthReservationCount;
    private readonly TimelinePositionalLockWindow[] _pendingPositionalLockWindows = new TimelinePositionalLockWindow[TimelinePositionalGuidanceSnapshot.MaxLockWindows];
    private int _pendingPositionalLockWindowCount;
    private TimelineTrueNorthPolicy? _pendingTrueNorthPolicy;
    private long _pendingTrueNorthPolicyTtlMs;
    private bool _pendingTrueNorthPolicyPhaseBound;

    private TimelinePhaseState _currentPhaseState;
    private ITimelineFactSource? _currentFacts;
    private Dictionary<string, TimelineValue>? _externalVariablesMirror;
    private long _currentSampledAtMs;
    private long _currentCombatElapsedMs;
    private PartyPosition _currentPartyPosition;

    private double _infoLogTokens = LogMaxTokens;
    private long _lastInfoLogRefillMs = long.MinValue;
    private double _warnLogTokens = LogMaxTokens;
    private long _lastWarnLogRefillMs = long.MinValue;
    private long _lastNotifyAtMs = long.MinValue;

    private long _syncedRunGeneration = -1;
    private int _consecutiveExceptions;
    private int _consecutiveSlowFrames;
    private long _currentFrameTicks;
    private bool _inFrame;
    private bool _hadExceptionThisFrame;
    private bool _tripped;
    private string? _tripReason;
    private bool _disposed;

    /// <summary>使用已编译且加载进可回收 ALC 的脚本集合构造宿主。</summary>
    public TimelineScriptHost(
        CompiledTimelineScript compiled,
        TimelineCompiledJobPlan? jobPlan,
        TimelineSchedule? schedule,
        IReadOnlySet<string> mutationKeys,
        IReadOnlySet<string> commandNames,
        IReadOnlySet<string> hotkeyKeys,
        Action<string>? logInfo = null,
        Action<string>? logWarning = null,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs = null,
        IReadOnlyDictionary<string, string>? optionOverrides = null,
        Action<string, TimelineNotifyKind>? notifySink = null,
        ITimelineBlackboardRead? blackboard = null)
        : this(
            compiled ?? throw new ArgumentNullException(nameof(compiled)),
            [],
            jobPlan,
            schedule,
            mutationKeys,
            commandNames,
            hotkeyKeys,
            logInfo,
            logWarning,
            commandSpecs,
            optionOverrides,
            notifySink,
            blackboard)
    {
    }

    /// <summary>使用显式提取的职业计划构造宿主（供无需 Roslyn 编译的单元测试使用）。</summary>
    public TimelineScriptHost(
        TimelineCompiledJobPlan jobPlan,
        TimelineSchedule? schedule,
        IReadOnlySet<string> mutationKeys,
        IReadOnlySet<string> commandNames,
        IReadOnlySet<string> hotkeyKeys,
        Action<string>? logInfo = null,
        Action<string>? logWarning = null,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs = null,
        IReadOnlyDictionary<string, string>? optionOverrides = null,
        Action<string, TimelineNotifyKind>? notifySink = null,
        ITimelineBlackboardRead? blackboard = null)
        : this(
            null,
            [],
            jobPlan ?? throw new ArgumentNullException(nameof(jobPlan)),
            schedule,
            mutationKeys,
            commandNames,
            hotkeyKeys,
            logInfo,
            logWarning,
            commandSpecs,
            optionOverrides,
            notifySink,
            blackboard)
    {
    }

    private TimelineScriptHost(
        CompiledTimelineScript? compiled,
        ITimelineJobScript[] directScripts,
        TimelineCompiledJobPlan? jobPlan,
        TimelineSchedule? schedule,
        IReadOnlySet<string> mutationKeys,
        IReadOnlySet<string> commandNames,
        IReadOnlySet<string> hotkeyKeys,
        Action<string>? logInfo,
        Action<string>? logWarning,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs,
        IReadOnlyDictionary<string, string>? optionOverrides = null,
        Action<string, TimelineNotifyKind>? notifySink = null,
        ITimelineBlackboardRead? blackboard = null)
    {
        _compiled = compiled;
        _directScripts = directScripts;
        _jobPlan = jobPlan;
        _schedule = schedule;
        _mutationKeys = mutationKeys ?? throw new ArgumentNullException(nameof(mutationKeys));
        _commandNames = commandNames ?? throw new ArgumentNullException(nameof(commandNames));
        _commandSpecs = commandSpecs;
        _hotkeyKeys = hotkeyKeys ?? throw new ArgumentNullException(nameof(hotkeyKeys));
        _logInfo = logInfo ?? CoreLogger.Info;
        _logWarning = logWarning ?? CoreLogger.Warning;
        _notifySink = notifySink;
        _blackboard = blackboard;
        _context = new JobContext(this);

        var flagCount = jobPlan?.Flags.Count ?? 0;
        _flagIndexByName = new Dictionary<string, int>(flagCount, StringComparer.Ordinal);
        _flagNames = flagCount > 0 ? new string[flagCount] : [];
        _flagDefaults = flagCount > 0 ? new bool[flagCount] : [];
        _flagValues = flagCount > 0 ? new bool[flagCount] : [];

        var intCount = jobPlan?.Ints.Count ?? 0;
        _intIndexByName = new Dictionary<string, int>(intCount, StringComparer.Ordinal);
        _intNames = intCount > 0 ? new string[intCount] : [];
        _intDefaults = intCount > 0 ? new long[intCount] : [];
        _intValues = intCount > 0 ? new long[intCount] : [];

        var optionCount = jobPlan?.Options.Count ?? 0;
        _optionDefs = new Dictionary<string, TimelineDeclaredOption>(optionCount, StringComparer.Ordinal);
        _optionValues = new Dictionary<string, string>(optionCount, StringComparer.Ordinal);

        _variablesMirror = new Dictionary<string, TimelineValue>(flagCount + intCount, StringComparer.Ordinal);

        if (jobPlan is not null)
        {
            for (var i = 0; i < flagCount; i++)
            {
                var flag = jobPlan.Flags[i];
                _flagIndexByName[flag.Name] = i;
                _flagNames[i] = flag.Name;
                _flagDefaults[i] = flag.DefaultValue;
                _flagValues[i] = flag.DefaultValue;
                _variablesMirror[flag.Name] = TimelineValue.FromBool(flag.DefaultValue);
            }

            for (var i = 0; i < intCount; i++)
            {
                var intState = jobPlan.Ints[i];
                _intIndexByName[intState.Name] = i;
                _intNames[i] = intState.Name;
                _intDefaults[i] = intState.DefaultValue;
                _intValues[i] = intState.DefaultValue;
                _variablesMirror[intState.Name] = TimelineValue.FromInt64(intState.DefaultValue);
            }

            for (var i = 0; i < optionCount; i++)
            {
                var option = jobPlan.Options[i];
                _optionDefs[option.Key] = option;
                var resolved = option.DefaultValue;
                if (optionOverrides is not null
                    && optionOverrides.TryGetValue(option.Key, out var persisted)
                    && IsAllowedOptionValue(option.AllowedValues, persisted))
                {
                    resolved = persisted;
                }
                _optionValues[option.Key] = resolved;
            }
        }
    }

    /// <summary>使用工厂创建脚本实例；若构造阶段抛异常则立即触发熔断（1 次初始化异常即停用脚本）。</summary>
    public static TimelineScriptHost CreateWithInitializer(
        Func<ITimelineJobScript> factory,
        TimelineSchedule? schedule,
        IReadOnlySet<string> mutationKeys,
        IReadOnlySet<string> commandNames,
        IReadOnlySet<string> hotkeyKeys,
        Action<string>? logInfo = null,
        Action<string>? logWarning = null,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs = null,
        ITimelineBlackboardRead? blackboard = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var warn = logWarning ?? CoreLogger.Warning;
        try
        {
            var script = factory();
            return new TimelineScriptHost(null, [script], null, schedule, mutationKeys, commandNames, hotkeyKeys, logInfo, warn, commandSpecs, blackboard: blackboard);
        }
        catch (Exception ex)
        {
            var host = new TimelineScriptHost(null, [], null, schedule, mutationKeys, commandNames, hotkeyKeys, logInfo, warn, commandSpecs, blackboard: blackboard);
            if (CombatLog.IsActive)
            {
                CombatLog.Error(
                    CombatLogCategory.Job,
                    "job.script.error",
                    nameof(TimelineScriptHost),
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

    /// <summary>构造一个已处于熔断停用状态的宿主（例如脚本构造阶段异常回退）。</summary>
    public static TimelineScriptHost CreateTripped(
        string reason,
        TimelineSchedule? schedule,
        IReadOnlySet<string> mutationKeys,
        IReadOnlySet<string> commandNames,
        IReadOnlySet<string> hotkeyKeys,
        Action<string>? logInfo = null,
        Action<string>? logWarning = null,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs = null,
        ITimelineBlackboardRead? blackboard = null)
    {
        var host = new TimelineScriptHost(null, [], null, schedule, mutationKeys, commandNames, hotkeyKeys, logInfo, logWarning, commandSpecs, blackboard: blackboard);
        host.Trip(reason, strikes: 1, elapsedMs: 0.0, exceptionType: null, msg: reason);
        return host;
    }

    /// <summary>脚本熔断器是否已跳闸停用。</summary>
    public bool IsTripped => _tripped;

    /// <summary>熔断跳闸原因（未跳闸时为 null）。</summary>
    public string? TripReason => _tripReason;

    /// <summary>脚本扩展当前是否仍处于可用状态。</summary>
    public bool IsActive => !_tripped && !_disposed && HasActiveBacking;

    /// <summary>当前 run 标志与整数状态的只读镜像（供诊断与测试读取）。</summary>
    public IReadOnlyDictionary<string, TimelineValue> Variables => _variablesMirror;

    /// <summary>当前绑定的时间轴单局跨阶段黑板只读视图（直接读取解释器绑定实例，无全局静态回退）。</summary>
    public ITimelineBlackboardRead? Blackboard => _blackboard;

    /// <summary>显式绑定或解绑时间轴单局跨阶段黑板只读视图。</summary>
    public void AttachBlackboard(ITimelineBlackboardRead? blackboard) => _blackboard = blackboard;

    /// <summary>当前缓冲待执行的设置变更列表。</summary>
    public IReadOnlyList<string> PendingMutations => _pendingMutations;

    /// <summary>当前缓冲待调用的命名命令列表。</summary>
    public IReadOnlyList<string> PendingCommands => _pendingCommands;

    /// <summary>当前缓冲待调用的参数化命名命令列表。</summary>
    public IReadOnlyList<TimelineScriptCommandCall> PendingCommandCalls => _pendingCommandCalls;

    /// <summary>当前缓冲待触发的热键列表。</summary>
    public IReadOnlyList<string> PendingHotkeys => _pendingHotkeys;

    /// <summary>当前缓冲待更新的爆发暂缓标志（null 表示本帧未请求更改）。</summary>
    public bool? PendingBurstHold => _pendingBurstHold;

    /// <summary>当前缓冲爆发暂缓的最大持续毫秒数。</summary>
    public long PendingBurstMaxDurationMs => _pendingBurstMaxDurationMs;

    /// <summary>当前缓冲爆发暂缓是否绑定阶段边界。</summary>
    public bool PendingBurstPhaseBound => _pendingBurstPhaseBound;

    /// <summary>当前缓冲待更新的自动选敌暂缓状态（null 表示本帧未请求更改）。</summary>
    public bool? PendingAutoTargetSuspend => _pendingAutoTargetSuspend;

    /// <summary>当前缓冲自动选敌暂缓是否绑定阶段边界。</summary>
    public bool PendingAutoTargetSuspendPhaseBound => _pendingAutoTargetSuspendPhaseBound;

    /// <summary>当前缓冲待更新的选敌优先级覆写（null 表示本帧未请求更改）。</summary>
    public TimelineTargetPriority? PendingTargetPriority => _pendingTargetPriority;

    /// <summary>当前缓冲选敌优先级覆写是否绑定阶段边界。</summary>
    public bool PendingTargetPriorityPhaseBound => _pendingTargetPriorityPhaseBound;

    /// <summary>当前缓冲待请求的独占目标 ObjectId（0 表示本帧未请求）。</summary>
    public ulong PendingRequestedTargetId => _pendingRequestedTargetId;

    /// <summary>当前缓冲独占目标请求的 TTL（毫秒）。</summary>
    public long PendingRequestedTargetTtlMs => _pendingRequestedTargetTtlMs;

    /// <summary>本帧是否缓冲了炮台预站位锚点写入请求。</summary>
    public bool PendingTurretPrePosSet => _pendingTurretPrePosSet;

    /// <summary>本帧是否缓冲了炮台预站位锚点清除请求。</summary>
    public bool PendingTurretPrePosClear => _pendingTurretPrePosClear;

    /// <summary>当前缓冲炮台预站位锚点 X 坐标（yalms）。</summary>
    public float PendingTurretPrePosX => _pendingTurretPrePosX;

    /// <summary>当前缓冲炮台预站位锚点 Z 坐标（yalms）。</summary>
    public float PendingTurretPrePosZ => _pendingTurretPrePosZ;

    /// <summary>当前缓冲炮台预站位锚点容差半径（yalms）。</summary>
    public float PendingTurretPrePosTolerance => _pendingTurretPrePosTolerance;

    /// <summary>当前缓冲炮台预站位锚点最大绕行距离（yalms）。</summary>
    public float PendingTurretPrePosMaxDetour => _pendingTurretPrePosMaxDetour;

    /// <summary>当前缓冲炮台预站位锚点的 TTL（毫秒）。</summary>
    public long PendingTurretPrePosTtlMs => _pendingTurretPrePosTtlMs;

    /// <summary>当前缓冲炮台预站位锚点是否绑定阶段边界。</summary>
    public bool PendingTurretPrePosPhaseBound => _pendingTurretPrePosPhaseBound;

    /// <summary>当前缓冲待更新的炮台站桩/微调移动软策略（null 表示本帧未请求）。</summary>
    public TimelineTurretHoldMode? PendingTurretHoldMode => _pendingTurretHoldMode;

    /// <summary>当前缓冲炮台站桩软策略的 TTL（毫秒）。</summary>
    public long PendingTurretHoldTtlMs => _pendingTurretHoldTtlMs;

    /// <summary>当前缓冲炮台站桩软策略是否绑定阶段边界。</summary>
    public bool PendingTurretHoldPhaseBound => _pendingTurretHoldPhaseBound;

    /// <summary>当前缓冲待更新的以太步推荐队友偏好掩码（null 表示本帧未请求）。</summary>
    public PartyPositionMask? PendingAmPreferredMask => _pendingAmPreferredMask;

    /// <summary>当前缓冲以太步推荐队友偏好是否优先选择掩码内最近队友。</summary>
    public bool PendingAmPreferClosest => _pendingAmPreferClosest;

    /// <summary>当前缓冲以太步推荐队友偏好的 TTL（毫秒）。</summary>
    public long PendingAmPreferredTtlMs => _pendingAmPreferredTtlMs;

    /// <summary>当前缓冲以太步推荐队友偏好是否绑定阶段边界。</summary>
    public bool PendingAmPreferredPhaseBound => _pendingAmPreferredPhaseBound;

    /// <summary>当前缓冲待更新的自动选敌切换时机策略（null 表示本帧未请求）。</summary>
    public TimelineTargetSwitchPolicy? PendingTargetSwitchPolicy => _pendingTargetSwitchPolicy;

    /// <summary>当前缓冲自动选敌切换策略的最大射程限制（yalms；0 表示默认射程）。</summary>
    public float PendingTargetSwitchMaxRangeYalms => _pendingTargetSwitchMaxRangeYalms;

    /// <summary>当前缓冲自动选敌切换策略是否绑定阶段边界。</summary>
    public bool PendingTargetSwitchPhaseBound => _pendingTargetSwitchPhaseBound;

    /// <summary>本帧是否缓冲了待下发的位移租约。</summary>
    public bool HasPendingMobilityLease => _hasPendingMobilityLease;

    /// <summary>本帧缓冲的位移租约快照。</summary>
    public MobilityLease PendingMobilityLease => _pendingMobilityLease;

    /// <summary>本帧缓冲的位移租约是否绑定阶段边界。</summary>
    public bool PendingMobilityLeasePhaseBound => _pendingMobilityLeasePhaseBound;

    /// <summary>本帧缓冲的真北充能保留约束切片（零堆分配）。</summary>
    public ReadOnlySpan<TimelineTrueNorthReservation> PendingTrueNorthReservations =>
        _pendingTrueNorthReservations.AsSpan(0, _pendingTrueNorthReservationCount);

    /// <summary>本帧缓冲的近战身位锁定窗口切片（零堆分配）。</summary>
    public ReadOnlySpan<TimelinePositionalLockWindow> PendingPositionalLockWindows =>
        _pendingPositionalLockWindows.AsSpan(0, _pendingPositionalLockWindowCount);

    /// <summary>本帧缓冲的真北调度软策略覆写（null 表示本帧未请求）。</summary>
    public TimelineTrueNorthPolicy? PendingTrueNorthPolicy => _pendingTrueNorthPolicy;

    /// <summary>本帧缓冲的真北调度软策略 TTL（毫秒）。</summary>
    public long PendingTrueNorthPolicyTtlMs => _pendingTrueNorthPolicyTtlMs;

    /// <summary>本帧缓冲的真北调度软策略是否绑定阶段边界。</summary>
    public bool PendingTrueNorthPolicyPhaseBound => _pendingTrueNorthPolicyPhaseBound;

    /// <summary>更新指定已声明策略选项的运行时取值（校验在允许值列表内）。</summary>
    public bool SetOptionValue(string key, string value)
    {
        if (string.IsNullOrEmpty(key)
            || !_optionDefs.TryGetValue(key, out var def)
            || !IsAllowedOptionValue(def.AllowedValues, value))
        {
            return false;
        }

        _optionValues[key] = value;
        return true;
    }

    /// <summary>读取指定策略选项当前生效值（未声明返回空字符串）。</summary>
    public string GetOptionValue(string key)
        => !string.IsNullOrEmpty(key) && _optionValues.TryGetValue(key, out var val) ? val : string.Empty;

    private static bool IsAllowedOptionValue(IReadOnlyList<string> allowedValues, string? candidate)
    {
        if (string.IsNullOrEmpty(candidate))
            return false;
        for (var i = 0; i < allowedValues.Count; i++)
        {
            if (string.Equals(allowedValues[i], candidate, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>当前帧上下文实例（仅供受控回调与单元测试只读/写入）。</summary>
    internal ITimelineJobContext Context => _context;

    private bool HasActiveBacking =>
        (_compiled is not null && _compiled.Scripts.Count > 0)
        || _directScripts.Length > 0
        || _jobPlan is not null;

    /// <summary>与解释器 <see cref="TimelineInterpreter.RunGeneration"/> 对齐：代次变化时将全部 Flag/Int 复位回声明默认值。</summary>
    internal void SyncRun(long runGeneration)
    {
        if (_syncedRunGeneration == runGeneration)
            return;
        _syncedRunGeneration = runGeneration;
        ResetRun();
    }

    /// <summary>将全部声明的标志/整数复位回默认值并清空未消费的输出缓冲（不重置熔断器状态）。</summary>
    public void ResetRun()
    {
        for (var i = 0; i < _flagValues.Length; i++)
        {
            var value = _flagDefaults[i];
            _flagValues[i] = value;
            _variablesMirror[_flagNames[i]] = TimelineValue.FromBool(value);
        }

        for (var i = 0; i < _intValues.Length; i++)
        {
            var value = _intDefaults[i];
            _intValues[i] = value;
            _variablesMirror[_intNames[i]] = TimelineValue.FromInt64(value);
        }

        _currentPartyPosition = PartyPosition.None;
        _lastNotifyAtMs = long.MinValue;
        ClearBufferedOutputs();
    }

    /// <summary>开始一帧的脚本上下文与耗时计数。</summary>
    public void BeginFrame(
        in CombatFrame frame,
        TimelinePhaseState phaseState,
        ITimelineFactSource? facts = null,
        Dictionary<string, TimelineValue>? variableMirror = null)
    {
        _currentPhaseState = phaseState;
        _currentFacts = facts;
        _externalVariablesMirror = variableMirror;
        _currentSampledAtMs = frame.Header.SampledAtMs;
        _currentCombatElapsedMs = frame.Encounter.CombatElapsedMs ?? 0L;
        _currentPartyPosition = frame.Player.PartyPosition;
        _currentFrameTicks = 0;
        _hadExceptionThisFrame = false;
        _inFrame = true;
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

    /// <summary>以零分配与异常/耗时熔断守卫调用 <c>Run</c> 一次性回调。</summary>
    public void InvokeActionCallback(TimelineActionCallback callback, in CombatFrame frame)
    {
        if (!IsActive || callback is null)
            return;

        var standaloneFrame = !_inFrame;
        if (standaloneFrame)
        {
            _currentSampledAtMs = frame.Header.SampledAtMs;
            _currentCombatElapsedMs = frame.Encounter.CombatElapsedMs ?? 0L;
            _currentPartyPosition = frame.Player.PartyPosition;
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
            HandleCallbackException(callback.Method.DeclaringType?.Name ?? "<script>", callback.Method.Name, ex, elapsedMs);
        }
        finally
        {
            _currentFrameTicks += Stopwatch.GetTimestamp() - start;
            if (standaloneFrame && IsActive)
                EvaluateFrameDuration(_currentFrameTicks);
        }
    }

    /// <summary>以零分配与异常/耗时熔断守卫调用 <c>Poll</c> 轮询回调；返回是否已满足完成条件。</summary>
    public bool InvokePollingCallback(TimelinePollingCallback callback, in CombatFrame frame)
    {
        if (!IsActive || callback is null)
            return false;

        var standaloneFrame = !_inFrame;
        if (standaloneFrame)
        {
            _currentSampledAtMs = frame.Header.SampledAtMs;
            _currentCombatElapsedMs = frame.Encounter.CombatElapsedMs ?? 0L;
            _currentPartyPosition = frame.Player.PartyPosition;
            _currentFrameTicks = 0;
        }

        var start = Stopwatch.GetTimestamp();
        try
        {
            var done = callback(in frame, _context);
            if (standaloneFrame)
                _consecutiveExceptions = 0;
            return done;
        }
        catch (Exception ex)
        {
            if (!standaloneFrame)
                _hadExceptionThisFrame = true;
            var elapsedMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            HandleCallbackException(callback.Method.DeclaringType?.Name ?? "<script>", callback.Method.Name, ex, elapsedMs);
            return false;
        }
        finally
        {
            _currentFrameTicks += Stopwatch.GetTimestamp() - start;
            if (standaloneFrame && IsActive)
                EvaluateFrameDuration(_currentFrameTicks);
        }
    }

    /// <summary>消费本帧缓冲的爆发控制请求（供解释器接管有限租约与阶段边界）。</summary>
    internal bool TryConsumePendingBurstHold(out bool hold, out long maxDurationMs, out bool phaseBound)
    {
        if (_pendingBurstHold is not { } pending)
        {
            hold = false;
            maxDurationMs = 0;
            phaseBound = false;
            return false;
        }

        hold = pending;
        maxDurationMs = _pendingBurstMaxDurationMs;
        phaseBound = _pendingBurstPhaseBound;
        _pendingBurstHold = null;
        _pendingBurstMaxDurationMs = 0;
        _pendingBurstPhaseBound = false;
        return true;
    }

    /// <summary>清空本帧已消费的缓冲输出（不释放集合容量以保持零分配）。</summary>
    public void ClearBufferedOutputs()
    {
        _pendingMutations.Clear();
        _pendingCommands.Clear();
        _pendingCommandCalls.Clear();
        for (var i = 0; i < _commandArgPoolUsed; i++)
            _commandArgPool[i].Clear();
        _commandArgPoolUsed = 0;
        if (_commandArgPool.Count > MaxCommandArgPoolRetained)
            _commandArgPool.RemoveRange(MaxCommandArgPoolRetained, _commandArgPool.Count - MaxCommandArgPoolRetained);
        _pendingHotkeys.Clear();
        _pendingBurstHold = null;
        _pendingBurstMaxDurationMs = 0;
        _pendingBurstPhaseBound = false;
        _pendingAutoTargetSuspend = null;
        _pendingAutoTargetSuspendPhaseBound = false;
        _pendingTargetPriority = null;
        _pendingTargetPriorityPhaseBound = false;
        _pendingRequestedTargetId = 0;
        _pendingRequestedTargetTtlMs = 0;
        _pendingTurretPrePosSet = false;
        _pendingTurretPrePosClear = false;
        _pendingTurretPrePosX = 0f;
        _pendingTurretPrePosZ = 0f;
        _pendingTurretPrePosTolerance = 0f;
        _pendingTurretPrePosMaxDetour = 0f;
        _pendingTurretPrePosTtlMs = 0;
        _pendingTurretPrePosPhaseBound = false;
        _pendingTurretHoldMode = null;
        _pendingTurretHoldTtlMs = 0;
        _pendingTurretHoldPhaseBound = false;
        _pendingAmPreferredMask = null;
        _pendingAmPreferClosest = false;
        _pendingAmPreferredTtlMs = 0;
        _pendingAmPreferredPhaseBound = false;
        _pendingTargetSwitchPolicy = null;
        _pendingTargetSwitchMaxRangeYalms = 0f;
        _pendingTargetSwitchPhaseBound = false;
        _hasPendingMobilityLease = false;
        _pendingMobilityLease = default;
        _pendingMobilityLeasePhaseBound = false;
        if (_pendingTrueNorthReservationCount > 0)
            Array.Clear(_pendingTrueNorthReservations, 0, _pendingTrueNorthReservationCount);
        _pendingTrueNorthReservationCount = 0;
        if (_pendingPositionalLockWindowCount > 0)
            Array.Clear(_pendingPositionalLockWindows, 0, _pendingPositionalLockWindowCount);
        _pendingPositionalLockWindowCount = 0;
        _pendingTrueNorthPolicy = null;
        _pendingTrueNorthPolicyTtlMs = 0;
        _pendingTrueNorthPolicyPhaseBound = false;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _currentPartyPosition = PartyPosition.None;
        ClearBufferedOutputs();
        _currentFacts = null;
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
        _logWarning($"Timeline script '{scriptName}.{methodName}' threw {ex.GetType().Name}: {ex.Message}");
        if (CombatLog.IsActive)
        {
            CombatLog.Error(
                CombatLogCategory.Job,
                "job.script.error",
                nameof(TimelineScriptHost),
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
        _currentPartyPosition = PartyPosition.None;
        ClearBufferedOutputs();
        _logWarning($"Timeline script circuit breaker tripped ({reason}); script disabled while declarative timeline continues.");
        if (CombatLog.IsActive)
        {
            CombatLog.Error(
                CombatLogCategory.Job,
                "job.script.trip",
                nameof(TimelineScriptHost),
                reason,
                CombatLog.Field("reason", reason),
                CombatLog.Field("strikes", (long)strikes),
                CombatLog.Field("elapsedMs", elapsedMs),
                exceptionType is null ? CombatLog.FieldNull("exceptionType") : CombatLog.Field("exceptionType", exceptionType),
                msg is null ? CombatLog.FieldNull("msg") : CombatLog.Field("msg", msg));
        }
    }

    private void EmitActionDrop(string? target, string reason)
    {
        if (!CombatLog.IsActive)
            return;
        CombatLog.Warning(
            CombatLogCategory.Job,
            "job.action.drop",
            nameof(TimelineScriptHost),
            null,
            CombatLog.Field("target", target ?? string.Empty),
            CombatLog.Field("reason", reason),
            CombatLog.Field("phaseId", _currentPhaseState.PhaseId));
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
            _logWarning($"[TimelineScript] {message}");
            if (CombatLog.IsActive)
                CombatLog.Warning(CombatLogCategory.Job, "job.script.log", nameof(TimelineScriptHost), message);
        }
        else
        {
            if (!TryConsumeToken(ref _infoLogTokens, ref _lastInfoLogRefillMs, nowMs))
                return;
            _logInfo($"[TimelineScript] {message}");
            if (CombatLog.IsActive)
                CombatLog.Info(CombatLogCategory.Job, "job.script.log", nameof(TimelineScriptHost), message);
        }
    }

    private void NotifyRateLimited(string message, TimelineNotifyKind kind)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        var normalizedKind = Enum.IsDefined(kind) ? kind : TimelineNotifyKind.Toast;
        var nowMs = _currentSampledAtMs;
        if (_lastNotifyAtMs != long.MinValue)
        {
            if (nowMs < _lastNotifyAtMs)
            {
                _lastNotifyAtMs = nowMs;
                return;
            }
            if (nowMs - _lastNotifyAtMs < NotifyCooldownMs)
                return;
        }

        _lastNotifyAtMs = nowMs;
        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Job,
                "job.script.notify",
                nameof(TimelineScriptHost),
                message,
                CombatLog.Field("kind", normalizedKind.ToString()));
        }

        try
        {
            _notifySink?.Invoke(message, normalizedKind);
        }
        catch (Exception ex)
        {
            _logWarning($"Timeline script notify sink failed ({ex.GetType().Name}: {ex.Message}).");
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

    private sealed class JobContext(TimelineScriptHost host) : ITimelineJobContext
    {
        public TimelinePhaseState PhaseState => host._currentPhaseState;
        public TimelineSchedule? Schedule => host._schedule;
        public long CombatElapsedMs => host._currentCombatElapsedMs;
        public PartyPosition PartyPosition => host._currentPartyPosition;
        public ITimelineBlackboardRead? Blackboard => host.Blackboard;

        public bool GetFlag(string name)
        {
            if (!string.IsNullOrEmpty(name) && host._flagIndexByName.TryGetValue(name, out var idx))
                return host._flagValues[idx];

            host.LogRateLimited(warning: true, $"Dropped undeclared flag read '{name}'.");
            return false;
        }

        public long GetInt(string name)
        {
            if (!string.IsNullOrEmpty(name) && host._intIndexByName.TryGetValue(name, out var idx))
                return host._intValues[idx];

            host.LogRateLimited(warning: true, $"Dropped undeclared int read '{name}'.");
            return 0L;
        }

        public string GetOption(string key)
        {
            if (!string.IsNullOrEmpty(key) && host._optionValues.TryGetValue(key, out var value))
                return value;

            host.LogRateLimited(warning: true, $"Dropped undeclared option read '{key}'.");
            return string.Empty;
        }

        public bool GetOptionEquals(string key, string value)
            => string.Equals(GetOption(key), value, StringComparison.Ordinal);

        public bool TryGetFact(string name, out TimelineValue value)
        {
            if (host._currentFacts is not null && !string.IsNullOrEmpty(name))
                return host._currentFacts.TryGetFact(name, out value);
            value = default;
            return false;
        }

        public void SetFlag(string name, bool value)
        {
            if (string.IsNullOrEmpty(name) || !host._flagIndexByName.TryGetValue(name, out var idx))
            {
                host.LogRateLimited(warning: true, $"Dropped undeclared flag write '{name}'.");
                return;
            }

            host._flagValues[idx] = value;
            var tv = TimelineValue.FromBool(value);
            host._variablesMirror[name] = tv;
            if (host._externalVariablesMirror is not null)
                host._externalVariablesMirror[name] = tv;
        }

        public void SetInt(string name, long value)
        {
            if (string.IsNullOrEmpty(name) || !host._intIndexByName.TryGetValue(name, out var idx))
            {
                host.LogRateLimited(warning: true, $"Dropped undeclared int write '{name}'.");
                return;
            }

            host._intValues[idx] = value;
            var tv = TimelineValue.FromInt64(value);
            host._variablesMirror[name] = tv;
            if (host._externalVariablesMirror is not null)
                host._externalVariablesMirror[name] = tv;
        }

        private bool CanBufferAction(string target)
        {
            var total = host._pendingCommands.Count + host._pendingMutations.Count + host._pendingHotkeys.Count;
            if (total < TimelineLimits.ActionCapacity)
                return true;

            host.LogRateLimited(warning: true, $"Dropped buffered script action '{target}': per-frame capacity {TimelineLimits.ActionCapacity} exceeded.");
            host.EmitActionDrop(target, "action_capacity_exceeded");
            return false;
        }

        public void InvokeCommand(string commandName)
        {
            if (string.IsNullOrWhiteSpace(commandName) || !host._commandNames.Contains(commandName))
            {
                host.LogRateLimited(warning: true, $"Dropped undeclared command '{commandName}'.");
                host.EmitActionDrop(commandName, "undeclared-command");
                return;
            }

            if (host._commandSpecs is not null && host._commandSpecs.TryGetValue(commandName, out var spec)
                && spec.Parameters is { Count: > 0 } parameters)
            {
                for (var i = 0; i < parameters.Count; i++)
                {
                    if (parameters[i].Required)
                    {
                        host.LogRateLimited(warning: true, $"Dropped command '{commandName}': missing required parameter '{parameters[i].Name}'.");
                        host.EmitActionDrop(commandName, "missing-required-parameter");
                        return;
                    }
                }
            }

            if (!CanBufferAction(commandName))
                return;

            host._pendingCommands.Add(commandName);
            host._pendingCommandCalls.Add(new TimelineScriptCommandCall(commandName));
        }

        public void InvokeCommand(string commandName, string argName, TimelineValue argValue)
        {
            if (string.IsNullOrWhiteSpace(commandName) || !host._commandNames.Contains(commandName))
            {
                host.LogRateLimited(warning: true, $"Dropped undeclared command '{commandName}'.");
                host.EmitActionDrop(commandName, "undeclared-command");
                return;
            }

            if (string.IsNullOrWhiteSpace(argName))
            {
                host.LogRateLimited(warning: true, $"Dropped command '{commandName}': blank argument name.");
                host.EmitActionDrop(commandName, "blank-argument-name");
                return;
            }

            if (host._commandSpecs is not null && host._commandSpecs.TryGetValue(commandName, out var spec))
            {
                if (!ValidateSingleArgument(commandName, spec, argName, argValue))
                {
                    host.EmitActionDrop(commandName, "invalid-argument");
                    return;
                }
            }

            if (!CanBufferAction(commandName))
                return;

            var args = RentCommandArgMap(1);
            args[argName] = argValue;
            host._pendingCommands.Add(commandName);
            host._pendingCommandCalls.Add(new TimelineScriptCommandCall(commandName, args));
        }

        public void InvokeCommand(string commandName, params (string Name, TimelineValue Value)[] args)
        {
            if (args is null || args.Length == 0)
            {
                InvokeCommand(commandName);
                return;
            }

            if (string.IsNullOrWhiteSpace(commandName) || !host._commandNames.Contains(commandName))
            {
                host.LogRateLimited(warning: true, $"Dropped undeclared command '{commandName}'.");
                host.EmitActionDrop(commandName, "undeclared-command");
                return;
            }

            if (!CanBufferAction(commandName))
                return;

            var argMap = RentCommandArgMap(args.Length);
            for (var i = 0; i < args.Length; i++)
            {
                var (name, value) = args[i];
                if (string.IsNullOrWhiteSpace(name))
                {
                    ReleaseUnusedCommandArgMap(argMap);
                    host.LogRateLimited(warning: true, $"Dropped command '{commandName}': blank argument name.");
                    host.EmitActionDrop(commandName, "blank-argument-name");
                    return;
                }
                if (!argMap.TryAdd(name, value))
                {
                    ReleaseUnusedCommandArgMap(argMap);
                    host.LogRateLimited(warning: true, $"Dropped command '{commandName}': duplicate argument '{name}'.");
                    host.EmitActionDrop(commandName, "duplicate-argument");
                    return;
                }
            }

            if (host._commandSpecs is not null && host._commandSpecs.TryGetValue(commandName, out var spec))
            {
                if (!ValidateArgumentMap(commandName, spec, argMap))
                {
                    ReleaseUnusedCommandArgMap(argMap);
                    host.EmitActionDrop(commandName, "invalid-argument");
                    return;
                }
            }

            host._pendingCommands.Add(commandName);
            host._pendingCommandCalls.Add(new TimelineScriptCommandCall(commandName, argMap));
        }

        public void ApplyMutation(string mutationKey)
        {
            if (string.IsNullOrWhiteSpace(mutationKey) || !host._mutationKeys.Contains(mutationKey))
            {
                host.LogRateLimited(warning: true, $"Dropped undeclared mutation '{mutationKey}'.");
                host.EmitActionDrop(mutationKey, "undeclared-mutation");
                return;
            }
            if (!CanBufferAction(mutationKey))
                return;
            host._pendingMutations.Add(mutationKey);
        }

        public void InvokeHotkey(string hotkeyKey)
        {
            if (string.IsNullOrWhiteSpace(hotkeyKey) || !host._hotkeyKeys.Contains(hotkeyKey))
            {
                host.LogRateLimited(warning: true, $"Dropped undeclared hotkey '{hotkeyKey}'.");
                host.EmitActionDrop(hotkeyKey, "undeclared-hotkey");
                return;
            }
            if (!CanBufferAction(hotkeyKey))
                return;
            host._pendingHotkeys.Add(hotkeyKey);
        }

        public void HoldBurst(long maxDurationMs = 60_000, bool phaseBound = false)
        {
            if (maxDurationMs <= 0)
            {
                host.LogRateLimited(warning: true, $"Dropped HoldBurst with non-positive duration {maxDurationMs}ms.");
                host.EmitActionDrop("HoldBurst", "non-positive-duration");
                return;
            }
            host._pendingBurstHold = true;
            host._pendingBurstMaxDurationMs = Math.Min(maxDurationMs, MaxHoldBurstDurationMs);
            host._pendingBurstPhaseBound = phaseBound;
        }

        public void ReleaseBurst()
        {
            host._pendingBurstHold = false;
            host._pendingBurstMaxDurationMs = 0;
            host._pendingBurstPhaseBound = false;
        }

        public void SuspendAutoTarget(bool phaseBound = true)
        {
            host._pendingAutoTargetSuspend = true;
            host._pendingAutoTargetSuspendPhaseBound = phaseBound;
        }

        public void ResumeAutoTarget()
        {
            host._pendingAutoTargetSuspend = false;
            host._pendingAutoTargetSuspendPhaseBound = false;
        }

        public void SetTargetSelectorPriority(TimelineTargetPriority priority, bool phaseBound = true)
        {
            if (!Enum.IsDefined(priority))
            {
                host.LogRateLimited(warning: true, $"Dropped invalid target priority '{priority}'.");
                host.EmitActionDrop("SetTargetSelectorPriority", "invalid-priority");
                return;
            }
            host._pendingTargetPriority = priority;
            host._pendingTargetPriorityPhaseBound = phaseBound;
        }

        public void RequestTarget(ulong entityObjectId, long ttlMs = 1500)
        {
            if (entityObjectId == 0)
            {
                host.LogRateLimited(warning: true, "Dropped RequestTarget with zero ObjectId.");
                host.EmitActionDrop("RequestTarget", "zero-object-id");
                return;
            }
            if (ttlMs <= 0)
            {
                host.LogRateLimited(warning: true, $"Dropped RequestTarget with non-positive TTL {ttlMs}ms.");
                host.EmitActionDrop("RequestTarget", "non-positive-ttl");
                return;
            }
            host._pendingRequestedTargetId = entityObjectId;
            host._pendingRequestedTargetTtlMs = Math.Min(ttlMs, MaxRequestedTargetTtlMs);
        }

        public void SetTurretPrePosition(float x, float z, float toleranceYalms = 1.5f, float maxDetourYalms = 0f, long ttlMs = 10_000, bool phaseBound = true)
        {
            if (!float.IsFinite(x) || !float.IsFinite(z) || !float.IsFinite(toleranceYalms) || !float.IsFinite(maxDetourYalms))
            {
                host.LogRateLimited(warning: true, "Dropped SetTurretPrePosition with non-finite coordinate or range.");
                host.EmitActionDrop("SetTurretPrePosition", "non-finite-value");
                return;
            }
            if (toleranceYalms < 0f || maxDetourYalms < 0f)
            {
                host.LogRateLimited(warning: true, "Dropped SetTurretPrePosition with negative tolerance or detour.");
                host.EmitActionDrop("SetTurretPrePosition", "negative-range");
                return;
            }
            if (ttlMs <= 0)
            {
                host.LogRateLimited(warning: true, $"Dropped SetTurretPrePosition with non-positive TTL {ttlMs}ms.");
                host.EmitActionDrop("SetTurretPrePosition", "non-positive-ttl");
                return;
            }

            host._pendingTurretPrePosSet = true;
            host._pendingTurretPrePosClear = false;
            host._pendingTurretPrePosX = x;
            host._pendingTurretPrePosZ = z;
            host._pendingTurretPrePosTolerance = toleranceYalms;
            host._pendingTurretPrePosMaxDetour = maxDetourYalms;
            host._pendingTurretPrePosTtlMs = Math.Min(ttlMs, MaxGuidanceTtlMs);
            host._pendingTurretPrePosPhaseBound = phaseBound;
        }

        public void ClearTurretPrePosition()
        {
            host._pendingTurretPrePosSet = false;
            host._pendingTurretPrePosClear = true;
            host._pendingTurretPrePosX = 0f;
            host._pendingTurretPrePosZ = 0f;
            host._pendingTurretPrePosTolerance = 0f;
            host._pendingTurretPrePosMaxDetour = 0f;
            host._pendingTurretPrePosTtlMs = 0;
            host._pendingTurretPrePosPhaseBound = false;
        }

        public void SetTurretHoldPolicy(TimelineTurretHoldMode mode, long ttlMs = 15_000, bool phaseBound = true)
        {
            if (!Enum.IsDefined(mode))
            {
                host.LogRateLimited(warning: true, $"Dropped invalid turret hold mode '{mode}'.");
                host.EmitActionDrop("SetTurretHoldPolicy", "invalid-hold-mode");
                return;
            }
            if (ttlMs <= 0)
            {
                host.LogRateLimited(warning: true, $"Dropped SetTurretHoldPolicy with non-positive TTL {ttlMs}ms.");
                host.EmitActionDrop("SetTurretHoldPolicy", "non-positive-ttl");
                return;
            }

            host._pendingTurretHoldMode = mode;
            host._pendingTurretHoldTtlMs = Math.Min(ttlMs, MaxGuidanceTtlMs);
            host._pendingTurretHoldPhaseBound = phaseBound;
        }

        public void GrantMobilityLease(
            uint actionId = 0u,
            int validWindowMs = 5_000,
            byte maxChargesToConsume = 1,
            byte minChargesToReserve = 0,
            MobilityUsageFlags allowedUsage = MobilityUsageFlags.All,
            bool allowEarlyDamaging = false,
            bool allowLastCharge = false,
            bool phaseBound = true)
        {
            if (validWindowMs <= 0)
            {
                host.LogRateLimited(warning: true, $"Dropped GrantMobilityLease with non-positive window {validWindowMs}ms.");
                host.EmitActionDrop("GrantMobilityLease", "non-positive-window");
                return;
            }

            var clampedWindow = (int)Math.Min(validWindowMs, MaxGuidanceTtlMs);
            host._pendingMobilityLease = MobilityLease.Grant(
                actionId: actionId,
                allowedUsage: allowedUsage,
                validWindowMs: clampedWindow,
                issuedAtMs: host._currentSampledAtMs,
                maxChargesToConsume: maxChargesToConsume,
                minChargesToReserve: minChargesToReserve,
                maxAllowedTier: MobilityTier.Tier2Damaging,
                allowEarlyDamagingConsumption: allowEarlyDamaging,
                allowLastCharge: allowLastCharge,
                allowEmergencyOnly: false,
                priority: 10);
            host._pendingMobilityLeasePhaseBound = phaseBound;
            host._hasPendingMobilityLease = true;
        }

        public void RevokeMobilityLease(uint actionId = 0u, int validWindowMs = 5_000, bool phaseBound = true)
        {
            if (validWindowMs <= 0)
            {
                host.LogRateLimited(warning: true, $"Dropped RevokeMobilityLease with non-positive window {validWindowMs}ms.");
                host.EmitActionDrop("RevokeMobilityLease", "non-positive-window");
                return;
            }

            var clampedWindow = (int)Math.Min(validWindowMs, MaxGuidanceTtlMs);
            host._pendingMobilityLease = MobilityLease.Revoke(
                actionId: actionId,
                validWindowMs: clampedWindow,
                issuedAtMs: host._currentSampledAtMs,
                priority: byte.MaxValue);
            host._pendingMobilityLeasePhaseBound = phaseBound;
            host._hasPendingMobilityLease = true;
        }

        public void SetPreferredAmAllies(PartyPositionMask preferredMask, bool preferClosestInMask = true, long ttlMs = 15_000, bool phaseBound = true)
        {
            if (ttlMs <= 0)
            {
                host.LogRateLimited(warning: true, $"Dropped SetPreferredAmAllies with non-positive TTL {ttlMs}ms.");
                host.EmitActionDrop("SetPreferredAmAllies", "non-positive-ttl");
                return;
            }

            host._pendingAmPreferredMask = preferredMask;
            host._pendingAmPreferClosest = preferClosestInMask;
            host._pendingAmPreferredTtlMs = Math.Min(ttlMs, MaxGuidanceTtlMs);
            host._pendingAmPreferredPhaseBound = phaseBound;
        }

        public void ReserveTrueNorth(byte minCharges = 1, long untilPhaseOffsetMs = 0, ushort priorityPotency = 100, bool phaseBound = true)
        {
            if (minCharges == 0 || minCharges > 2)
            {
                host.LogRateLimited(warning: true, $"Dropped ReserveTrueNorth with invalid minCharges {minCharges}.");
                host.EmitActionDrop("ReserveTrueNorth", "invalid-min-charges");
                return;
            }
            if (untilPhaseOffsetMs < 0)
            {
                host.LogRateLimited(warning: true, $"Dropped ReserveTrueNorth with negative untilPhaseOffsetMs {untilPhaseOffsetMs}ms.");
                host.EmitActionDrop("ReserveTrueNorth", "negative-offset");
                return;
            }

            var res = new TimelineTrueNorthReservation(minCharges, untilPhaseOffsetMs, priorityPotency, phaseBound);
            if (host._pendingTrueNorthReservationCount < host._pendingTrueNorthReservations.Length)
                host._pendingTrueNorthReservations[host._pendingTrueNorthReservationCount++] = res;
            else
                host._pendingTrueNorthReservations[host._pendingTrueNorthReservations.Length - 1] = res;
        }

        public void PlanTrueNorthWindow(
            long startOffsetMs,
            long durationMs,
            PositionalLockMode mode = PositionalLockMode.AnyLocked,
            byte requiredCharges = 1,
            ushort potencyWeight = 100,
            bool phaseBound = true)
        {
            if (startOffsetMs < 0)
            {
                host.LogRateLimited(warning: true, $"Dropped PlanTrueNorthWindow with negative startOffsetMs {startOffsetMs}ms.");
                host.EmitActionDrop("PlanTrueNorthWindow", "negative-offset");
                return;
            }
            if (durationMs <= 0)
            {
                host.LogRateLimited(warning: true, $"Dropped PlanTrueNorthWindow with non-positive duration {durationMs}ms.");
                host.EmitActionDrop("PlanTrueNorthWindow", "non-positive-duration");
                return;
            }
            if (!Enum.IsDefined(mode))
            {
                host.LogRateLimited(warning: true, $"Dropped PlanTrueNorthWindow with invalid lock mode '{mode}'.");
                host.EmitActionDrop("PlanTrueNorthWindow", "invalid-lock-mode");
                return;
            }
            if (requiredCharges == 0 || requiredCharges > 2)
            {
                host.LogRateLimited(warning: true, $"Dropped PlanTrueNorthWindow with invalid requiredCharges {requiredCharges}.");
                host.EmitActionDrop("PlanTrueNorthWindow", "invalid-required-charges");
                return;
            }

            var win = new TimelinePositionalLockWindow(startOffsetMs, durationMs, mode, requiredCharges, potencyWeight, phaseBound);
            if (host._pendingPositionalLockWindowCount < host._pendingPositionalLockWindows.Length)
                host._pendingPositionalLockWindows[host._pendingPositionalLockWindowCount++] = win;
            else
                host._pendingPositionalLockWindows[host._pendingPositionalLockWindows.Length - 1] = win;
        }

        public void SetTrueNorthPolicy(TimelineTrueNorthPolicy mode, long ttlMs = 15_000, bool phaseBound = true)
        {
            if (!Enum.IsDefined(mode))
            {
                host.LogRateLimited(warning: true, $"Dropped invalid True North policy '{mode}'.");
                host.EmitActionDrop("SetTrueNorthPolicy", "invalid-policy");
                return;
            }
            if (ttlMs <= 0)
            {
                host.LogRateLimited(warning: true, $"Dropped SetTrueNorthPolicy with non-positive TTL {ttlMs}ms.");
                host.EmitActionDrop("SetTrueNorthPolicy", "non-positive-ttl");
                return;
            }

            host._pendingTrueNorthPolicy = mode;
            host._pendingTrueNorthPolicyTtlMs = Math.Min(ttlMs, MaxGuidanceTtlMs);
            host._pendingTrueNorthPolicyPhaseBound = phaseBound;
        }

        public void SetTargetSwitchPolicy(TimelineTargetSwitchPolicy policy, float maxRangeYalms = 0f, bool phaseBound = true)
        {
            if (!Enum.IsDefined(policy))
            {
                host.LogRateLimited(warning: true, $"Dropped invalid target switch policy '{policy}'.");
                host.EmitActionDrop("SetTargetSwitchPolicy", "invalid-switch-policy");
                return;
            }
            if (!float.IsFinite(maxRangeYalms) || maxRangeYalms < 0f)
            {
                host.LogRateLimited(warning: true, $"Dropped SetTargetSwitchPolicy with invalid maxRangeYalms {maxRangeYalms}.");
                host.EmitActionDrop("SetTargetSwitchPolicy", "invalid-range");
                return;
            }

            host._pendingTargetSwitchPolicy = policy;
            host._pendingTargetSwitchMaxRangeYalms = Math.Min(maxRangeYalms, MaxTargetSwitchRangeYalms);
            host._pendingTargetSwitchPhaseBound = phaseBound;
        }

        public void FaceAway(long durationMs)
        {
            if (durationMs < 0)
            {
                host.LogRateLimited(warning: true, $"Dropped FaceAway with negative duration {durationMs}ms.");
                host.EmitActionDrop("FaceAway", "negative-duration");
                return;
            }

            InvokeCommand(
                FrameworkHostCommands.FaceAway,
                FrameworkHostCommands.FaceAwayDurationArgument,
                TimelineValue.FromDurationMs(Math.Min(durationMs, FrameworkHostCommands.FaceAwayMaxDurationMs)));
        }

        public void StopFaceAway() =>
            InvokeCommand(
                FrameworkHostCommands.FaceAway,
                FrameworkHostCommands.FaceAwayDurationArgument,
                TimelineValue.FromDurationMs(0));

        public void Notify(string message, TimelineNotifyKind kind = TimelineNotifyKind.Toast)
            => host.NotifyRateLimited(message, kind);

        public void LogInfo(string message) => host.LogRateLimited(warning: false, message);

        public void LogWarning(string message) => host.LogRateLimited(warning: true, message);

        private Dictionary<string, TimelineValue> RentCommandArgMap(int minCapacity)
        {
            if (host._commandArgPoolUsed < host._commandArgPool.Count)
            {
                var reused = host._commandArgPool[host._commandArgPoolUsed++];
                reused.Clear();
                return reused;
            }

            var created = new Dictionary<string, TimelineValue>(minCapacity, StringComparer.Ordinal);
            host._commandArgPool.Add(created);
            host._commandArgPoolUsed++;
            return created;
        }

        private void ReleaseUnusedCommandArgMap(Dictionary<string, TimelineValue> map)
        {
            map.Clear();
            if (host._commandArgPoolUsed > 0 && ReferenceEquals(host._commandArgPool[host._commandArgPoolUsed - 1], map))
                host._commandArgPoolUsed--;
        }

        private bool ValidateSingleArgument(string commandName, CommandSpec spec, string argName, TimelineValue argValue)
        {
            var parameters = spec.Parameters;
            if (parameters is null || parameters.Count == 0)
            {
                host.LogRateLimited(warning: true, $"Dropped command '{commandName}': undeclared argument '{argName}'.");
                return false;
            }

            CommandParameterSpec? matched = null;
            for (var i = 0; i < parameters.Count; i++)
            {
                var p = parameters[i];
                if (string.Equals(p.Name, argName, StringComparison.Ordinal))
                {
                    matched = p;
                }
                else if (p.Required)
                {
                    host.LogRateLimited(warning: true, $"Dropped command '{commandName}': missing required parameter '{p.Name}'.");
                    return false;
                }
            }

            if (matched is null)
            {
                host.LogRateLimited(warning: true, $"Dropped command '{commandName}': undeclared argument '{argName}'.");
                return false;
            }

            return ValidateParameterValue(commandName, matched, argValue);
        }

        private bool ValidateArgumentMap(string commandName, CommandSpec spec, Dictionary<string, TimelineValue> argMap)
        {
            var parameters = spec.Parameters;
            if (parameters is null || parameters.Count == 0)
            {
                host.LogRateLimited(warning: true, $"Dropped command '{commandName}': command accepts no arguments.");
                return false;
            }

            foreach (var kv in argMap)
            {
                var p = FindParameter(parameters, kv.Key);
                if (p is null)
                {
                    host.LogRateLimited(warning: true, $"Dropped command '{commandName}': undeclared argument '{kv.Key}'.");
                    return false;
                }

                if (!ValidateParameterValue(commandName, p, kv.Value))
                    return false;
            }

            for (var i = 0; i < parameters.Count; i++)
            {
                var p = parameters[i];
                if (p.Required && !argMap.ContainsKey(p.Name))
                {
                    host.LogRateLimited(warning: true, $"Dropped command '{commandName}': missing required parameter '{p.Name}'.");
                    return false;
                }
            }

            return true;
        }

        private bool ValidateParameterValue(string commandName, CommandParameterSpec parameter, TimelineValue value)
        {
            if (value.Kind != parameter.Kind)
            {
                host.LogRateLimited(warning: true, $"Dropped command '{commandName}': argument '{parameter.Name}' expected {parameter.Kind} but got {value.Kind}.");
                return false;
            }

            if (parameter.AllowedValues is { Count: > 0 } allowed && value.Kind == TimelineValueKind.Utf8String)
            {
                var text = value.Utf8String;
                var found = false;
                if (text is not null)
                {
                    for (var i = 0; i < allowed.Count; i++)
                    {
                        if (string.Equals(allowed[i], text, StringComparison.Ordinal))
                        {
                            found = true;
                            break;
                        }
                    }
                }

                if (!found)
                {
                    host.LogRateLimited(warning: true, $"Dropped command '{commandName}': argument '{parameter.Name}' value '{text}' is not in AllowedValues.");
                    return false;
                }
            }

            return true;
        }

        private static CommandParameterSpec? FindParameter(IReadOnlyList<CommandParameterSpec> parameters, string name)
        {
            for (var i = 0; i < parameters.Count; i++)
            {
                if (string.Equals(parameters[i].Name, name, StringComparison.Ordinal))
                    return parameters[i];
            }
            return null;
        }
    }
}
