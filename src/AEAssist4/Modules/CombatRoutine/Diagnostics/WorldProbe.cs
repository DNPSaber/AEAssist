using System.Text;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine;

// 真机世界探针：把 ACR 每帧看到的 CombatFrame 与提交瞬间读数写成 WORLD 结构化日志（格式见 WorldProbeLines / docs/world-probe.md）。
// 禁用时零分配；所有入口自带异常隔离，不中断战斗链。
[Service(typeof(IWorldProbe))]
public sealed class WorldProbe : IWorldProbe, IDisposable
{
    // 与调度器 attempt 超时窗口（3000ms）一致，超过此时间未等到动作事件记为 miss。
    private const int AcceptWindowMs = 3_000;

    // 待确认提交表与汇总表的容量。提交表只需要覆盖最近几秒，32 条远大于 3 秒内可能提交的动作数；
    // 汇总表按动作 id 记账（一场战斗的动作品种数远小于这个数），超出只影响 summary 的条目数。
    private const int PendingCapacity = 32;
    private const int SummaryActionCapacity = 24;
    private const int StatusCapacity = 48;

    private readonly Configuration _configuration;
    private readonly IMemApiAction _actions;
    private readonly IMemApiAura _auras;
    private readonly RuntimePathLayout? _pathLayout;

    // 环境变量覆盖：`AEASSIST_PROBE=0` 整份关掉、`=1` 强制打开（优先于配置）。
    // 存在的理由是"用户把日志交回来"这条流程里，改配置文件比设一次环境变量麻烦。
    private readonly bool? _environmentOverride;

    private readonly StringBuilder _builder = new(2048);
    private readonly List<PendingUse> _pending = new(PendingCapacity);
    private readonly Dictionary<uint, ActionTally> _tallies = new();
    private LogOnceSet _faultOnce;
    private LogPeriodicGate _faultRepeat;
    private LogChangeGate _blockedGate;

    // 本帧里每个动作已经成功提交掉的充能层数。帧快照是"本帧开始时手里有几层"，
    // 同一帧第二发再读快照就会抄到第一发之前的数；扣掉这里的计数才是"这一发打出前"。
    // 键是声明键；换帧（采样时刻或会话变了）时整表清空。
    private readonly Dictionary<ActionCatalogKey, int> _chargesSpentInFrame = new();
    private long _chargeFrameMs = long.MinValue;
    private ulong _chargeFrameSession;

    private bool _started;
    private long _lastFrameMs;
    private long _lastSampleMs;
    private long _lastTickMs;
    private long _intervalMaxGapMs;
    private long _intervalGapSumMs;
    private int _intervalFrames;
    private long _sessionMaxGapMs;
    private int _ticks;
    private int _uses;
    private int _accepts;
    private int _misses;

    // 动画锁追踪：从"锁从 0 变成非 0"到"回到 0"算一段。真机上正是这段决定了 GCD 会不会被推后。
    private bool _lockActive;
    private long _lockStartedMs;
    private float _lockPeakMs;
    private long _lockGcdRemainingAtStart;
    private long _lockGcdDurationAtStart;
    private long _lockCycleAtStart;
    private uint _lockActionId;
    private string _lockActionKey = string.Empty;

    // 门控/遭遇的变化检测。`flags` 行只在真的变了的时候出现，所以它同时也是"副本/战斗状态时间轴"。
    private int _flagMask;
    private uint _lastTerritory;
    private uint _lastContent;
    private byte? _lastWeather;
    private bool _flagsSeeded;

    // 状态集合的成员指纹（不看剩余时间，那个每帧都在减少）。
    private int _playerStatusPrint;
    private int _targetStatusPrint;
    private bool _statusSeeded;

    // 量谱种类行的变化检测：首帧或 `JobGaugeKind` 变化时写一行。这里只管种类，
    // 职业专属字段由职业定义 tracker 在同一行后追加（诗人见 `BardProbeTracker.EmitGauge`）。
    private bool _gaugeSeeded;
    private JobGaugeKind _lastGaugeKind;
    // 本帧职业 tracker 是否已经写过 `gauge` 行：写过就不再补种类行，保证诗人输出每帧仍只有一行。
    private bool _trackerEmittedGauge;

    // 职业专属探针由内置职业定义提供。宿主只在"帧/提交/被挡/事件"这四个时刻把当前读数交出去；
    // 跨帧比较（上一首歌、上一次诗心）的状态在 tracker 实例里，换职业时换实例。
    //
    // 这里缓存定义引用而不是只缓存 tracker：换职业后要能发现实例已过期。
    private IJobDefinition? _trackerDefinition;
    private IJobProbeTracker? _tracker;
    private readonly ProbeSink _probeSink;
    private bool _disposed;

    // 当前帧的动画锁读数。`link` 行需要它，但它不在 `CombatFrame` 里，只能在宿主读接口时顺手带下去。
    private float? _currentAnimationLockMs;

    // 最近一次提交的动作，供动画锁段落与 `songProc`/`link` 的来源归因。
    private uint _lastUsedId;
    private string _lastUsedKey = string.Empty;
    private Contracts.ActionKind _lastUsedKind;

    public WorldProbe(Configuration configuration, IMemApiAction actions, IMemApiAura auras, RuntimePathLayout? pathLayout = null)
    {
        _configuration = configuration;
        _actions = actions;
        _auras = auras;
        _pathLayout = pathLayout;
        _probeSink = new ProbeSink(this);
        _environmentOverride = ParseEnvironmentOverride(Environment.GetEnvironmentVariable("AEASSIST_PROBE"));
    }

    /// <summary>释放 tracker 与定义引用，换职业或换会话时把跨帧状态整只丢掉。</summary>
    public void ResetTracker()
    {
        Volatile.Write(ref _tracker, null);
        Volatile.Write(ref _trackerDefinition, null);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ResetTracker();
    }

    /// <summary>设置入口。配置里关掉或环境变量 `AEASSIST_PROBE=0` 时，探针只剩每帧一次布尔判断。</summary>
    private ProbeSettings Settings => _configuration.Probe ??= new ProbeSettings();

    public bool IsEnabled => _environmentOverride ?? Settings.Enabled;

    /// <summary>一帧结束时调用（`CombatRoutineService.RunFrame` 的末尾）。读取的都是本帧已发布的事实。</summary>
    public void ObserveFrame(in CombatFrame frame, IReadOnlyDictionary<string, SettingValue>? settings = null)
    {
        if (!IsEnabled)
        {
            ResetTracker();
            return;
        }
        try
        {
            ObserveFrameCore(frame, settings);
        }
        catch (Exception exception)
        {
            ReportFault("frame", exception, frame.Header.SampledAtMs);
        }
    }

    /// <summary>
    /// 一次动作真的交给了游戏（`TryUseAction` 之后）时调用。记录提交瞬间的全部原始读数，
    /// 包括"为什么它是可用的"——这些读数正是模拟环境需要复刻的那一份。
    /// `chgBefore` 是这一发打出前的充能层数：帧在这一发之前采样，不能拿提交之后的实时读数顶替。
    /// </summary>
    public void ObserveUse(in ActionIntent intent, uint actualId, in ResolvedActionTarget target, ActionUseResult result, in CombatFrame frame,
        IReadOnlyDictionary<string, SettingValue>? settings = null)
    {
        if (!IsEnabled)
        {
            ResetTracker();
            return;
        }
        try
        {
            var now = frame.Header.SampledAtMs;
            var tracker = EnsureTracker(frame);
            // 先取"打出前"的层数：`AppendActionFacts` 里的 `chg` 是提交之后实时读的，会少一层。
            var chargeBefore = ChargeBeforeUse(frame, intent.ActionKey, actualId, tracker);
            var builder = WorldProbeLines.Begin(_builder, "use", now);
            WorldProbeLines.Field(builder, "key", intent.ActionKey.Value);
            WorldProbeLines.Field(builder, "id", actualId);
            WorldProbeLines.Field(builder, "kind", intent.Kind.ToString());
            WorldProbeLines.Field(builder, "lane", intent.Lane.ToString());
            WorldProbeLines.Field(builder, "weave", intent.Weave.ToString());
            WorldProbeLines.Field(builder, "source", intent.Source);
            WorldProbeLines.Field(builder, "target", WorldProbeLines.DescribeTarget(target));
            WorldProbeLines.Field(builder, "ok", result.Succeeded);
            WorldProbeLines.Field(builder, "fail", result.Succeeded ? "none" : result.FailureKind.ToString());
            AppendActionFacts(builder, actualId, target, frame, null, intent.Kind is Contracts.ActionKind.Item or Contracts.ActionKind.Potion, chargeBefore);
            Emit(builder);

            _uses++;
            if (result.Succeeded)
            {
                Remember(intent, actualId, now);
                Tally(intent, actualId, frame);
                RememberChargeUse(intent.ActionKey);
            }

            // 职业定义只看"这次提交成功与否"；`use` 行本身仍由宿主写，定义不重复格式化。
            if (tracker is not null)
            {
                tracker.Observe(
                    new JobProbeContext
                    {
                        NowMs = now,
                        Gauge = frame.JobGauge ?? default,
                        HasGauge = frame.JobGauge is not null,
                        Frame = frame,
                        Trigger = JobProbeTrigger.Use,
                        Verbose = _configuration.CombatRoutine.VerboseLog,
                        Settings = settings,
                        Intent = intent,
                        ActualId = actualId,
                        Success = result.Succeeded,
                        AnimationLockMs = _currentAnimationLockMs,
                    },
                    _probeSink);
            }
        }
        catch (Exception exception)
        {
            ReportFault("use", exception, frame.Header.SampledAtMs);
        }
    }

    /// <summary>
    /// 一次提交在 `ValidateLive` 被挡下时调用。与 `use` 行共用同一套原始读数，
    /// 差别只在 `code=`：它回答"想动、但游戏说不行，是哪一条不行"。
    /// </summary>
    public void ObserveBlocked(ErrorCode code, in ActionIntent intent, uint actualId, in ResolvedActionTarget target, in CombatFrame frame, ActionRangeCheck rangeCheck,
        IReadOnlyDictionary<string, SettingValue>? settings = null)
    {
        if (!IsEnabled)
        {
            ResetTracker();
            return;
        }
        try
        {
            var now = frame.Header.SampledAtMs;
            var key = (actualId.GetHashCode() * 397) ^ (int)code;
            if (!_blockedGate.ShouldLog(key, now, 2_000, out var suppressed))
                return;

            var tracker = EnsureTracker(frame);
            // 被挡下的这一发没有消耗层数：这里读到的就是"想打的那一刻手里有几层"。
            var chargeBefore = ChargeBeforeUse(frame, intent.ActionKey, actualId, tracker);
            var builder = WorldProbeLines.Begin(_builder, "blocked", now);
            WorldProbeLines.Field(builder, "code", code.ToString());
            WorldProbeLines.Field(builder, "key", intent.ActionKey.Value);
            WorldProbeLines.Field(builder, "id", actualId);
            WorldProbeLines.Field(builder, "kind", intent.Kind.ToString());
            WorldProbeLines.Field(builder, "source", intent.Source);
            WorldProbeLines.Field(builder, "target", WorldProbeLines.DescribeTarget(target));
            WorldProbeLines.Field(builder, "suppressed", suppressed);
            AppendActionFacts(builder, actualId, target, frame, rangeCheck, intent.Kind is Contracts.ActionKind.Item or Contracts.ActionKind.Potion, chargeBefore);
            Emit(builder);

            if (tracker is not null)
            {
                tracker.Observe(
                    new JobProbeContext
                    {
                        NowMs = now,
                        Gauge = frame.JobGauge ?? default,
                        HasGauge = frame.JobGauge is not null,
                        Frame = frame,
                        Trigger = JobProbeTrigger.Blocked,
                        Verbose = _configuration.CombatRoutine.VerboseLog,
                        Settings = settings,
                        Intent = intent,
                        ActualId = actualId,
                        Success = false,
                        AnimationLockMs = _currentAnimationLockMs,
                    },
                    _probeSink);
            }
        }
        catch (Exception exception)
        {
            ReportFault("blocked", exception, frame.Header.SampledAtMs);
        }
    }

    /// <summary>会话结束前调用（`CoreEntry.Dispose`，此时日志 sink 还活着）。</summary>
    public void FlushSummary()
    {
        if (!IsEnabled || !_started)
        {
            ResetTracker();
            return;
        }
        try
        {
            var builder = WorldProbeLines.Begin(_builder, "stop", _lastFrameMs);
            WorldProbeLines.Field(builder, "ticks", _ticks);
            WorldProbeLines.Field(builder, "uses", _uses);
            WorldProbeLines.Field(builder, "accepts", _accepts);
            WorldProbeLines.Field(builder, "misses", _misses);
            WorldProbeLines.Field(builder, "gapMaxMs", _sessionMaxGapMs);
            builder.Append(" | actions=");
            var index = 0;
            foreach (var pair in _tallies.OrderByDescending(candidate => candidate.Value.Count))
            {
                if (index++ >= SummaryActionCapacity)
                    break;
                if (index > 1)
                    builder.Append(';');
                var tally = pair.Value;
                builder.Append(tally.Key).Append(':')
                    .Append(pair.Key).Append(':')
                    .Append(tally.Count).Append(':')
                    .Append(tally.LockPeak).Append(':')
                    .Append(tally.GcdMin == long.MaxValue ? "-" : tally.GcdMin.ToString(WorldProbeLines.Invariant)).Append(':')
                    .Append(tally.GcdMax == long.MinValue ? "-" : tally.GcdMax.ToString(WorldProbeLines.Invariant)).Append(':')
                    .Append(tally.Duration).Append(':')
                    .Append(tally.Range < 0 ? "-" : tally.Range.ToString("F2", WorldProbeLines.Invariant)).Append(':')
                    .Append(tally.CastMs);
            }

            if (index == 0)
                builder.Append("none");
            Emit(builder);
        }
        catch (Exception exception)
        {
            ReportFault("summary", exception, _lastFrameMs);
        }
        finally
        {
            ResetTracker();
        }
    }

    private void ObserveFrameCore(in CombatFrame frame, IReadOnlyDictionary<string, SettingValue>? settings)
    {
        var now = frame.Header.SampledAtMs;
        if (!_started)
        {
            _started = true;
            EmitStart(now);
        }

        AccumulateFrameGap(now);
        TrackAnimationLock(frame, now);
        TrackFlags(frame, now);
        TrackStatuses(frame, now);
        ObserveTrackerFrame(frame, now);
        EmitGaugeKindLine(frame, now);
        EmitEvents(frame, now, settings);
        ExpirePending(now);

        var interval = Math.Clamp(Settings.SampleIntervalMs, 250, 60_000);
        if (_lastSampleMs == 0 || now - _lastSampleMs >= interval)
        {
            EmitTick(frame, now);
            EmitCooldowns(frame, now);
            _lastSampleMs = now;
            _lastTickMs = now;
            _intervalMaxGapMs = 0;
            _intervalGapSumMs = 0;
            _intervalFrames = 0;
        }

        _lastFrameMs = now;
    }

    private void EmitStart(long now)
    {
        var builder = WorldProbeLines.Begin(_builder, "start", now);
        WorldProbeLines.Field(builder, "version", typeof(WorldProbe).Assembly.GetName().Version?.ToString() ?? "-");
        WorldProbeLines.Field(builder, "intervalMs", Settings.SampleIntervalMs);
        WorldProbeLines.Field(builder, "statuses", Settings.IncludeStatuses);
        WorldProbeLines.Field(builder, "logLevel", CoreLogger.MinimumLevel.ToString());
        WorldProbeLines.Field(builder, "verboseLog", _configuration.CombatRoutine.VerboseLog);
        WorldProbeLines.Field(builder, "env", _environmentOverride?.ToString() ?? "config");
        var baseDir = !string.IsNullOrEmpty(App.BaseDirectory)
            ? App.BaseDirectory
            : _pathLayout?.RuntimeRoot ?? string.Empty;
        builder.Append(" | baseDir=").Append(baseDir);
        Emit(builder);
    }

    private void EmitTick(in CombatFrame frame, long now)
    {
        var builder = WorldProbeLines.Begin(_builder, "tick", now);
        WorldProbeLines.Field(builder, "dt", _lastTickMs == 0 ? 0 : now - _lastTickMs);
        WorldProbeLines.Field(builder, "frames", _intervalFrames);
        WorldProbeLines.Field(builder, "gapMaxMs", _intervalMaxGapMs);
        WorldProbeLines.Field(builder, "gapAvgMs", _intervalFrames == 0 ? 0f : (float)((double)_intervalGapSumMs / _intervalFrames));
        builder.Append(" | session=").Append(frame.Header.RuntimeSessionId);
        WorldProbeLines.AppendWindow(builder, frame.ExecutionWindow);
        WorldProbeLines.AppendPlayer(builder, frame.Player);
        WorldProbeLines.AppendTarget(builder, frame);
        WorldProbeLines.AppendEncounter(builder, frame.Encounter, IsOccupied());
        WorldProbeLines.AppendGauge(builder, frame.JobGauge);
        WorldProbeLines.AppendFrameCounts(builder, frame);
        Emit(builder);
        _ticks++;
    }

    // 复唱表：只报"还在转"或"充能没满"的条目。全部条目每秒一条会把日志写得很长，
    // 而"已经转好"的条目不携带信息（它在下一次 `use` 里还有一份读数）。
    private void EmitCooldowns(in CombatFrame frame, long now)
    {
        var states = frame.ActionStates.Span;
        var count = 0;
        foreach (var state in states)
        {
            if (IsCooldownInteresting(state))
                count++;
        }

        var builder = WorldProbeLines.Begin(_builder, "cd", now);
        builder.Append(" | n=").Append(count).Append(" | entries=");
        if (count == 0)
        {
            builder.Append("none");
        }
        else
        {
            var written = 0;
            foreach (var state in states)
            {
                if (!IsCooldownInteresting(state))
                    continue;
                if (written++ > 0)
                    builder.Append(';');
                WorldProbeLines.AppendActionState(builder, state);
            }
        }

        Emit(builder);
    }

    // 只报"还在转"或"多充能未满"的条目。**单充能动作的 `CurrentCharges` 就绪时也是 0/1**
    // （游戏报的是"这一层用掉的进度"，不是"手里有几层"），拿 `current < max` 当条件会把所有 GCD
    // 都算成"充能未满"，`cd` 于是退化成整张动作表——真机实测 29 条里 20 多条是就绪的武器技。
    private static bool IsCooldownInteresting(in ActionStateSnapshot state) =>
        (state.CooldownRemainingMs ?? 0) > 0
        || (state.CurrentCharges is { } current
            && state.MaximumCharges is { } maximum
            && maximum > 1
            && current < maximum);

    private void EmitEvents(in CombatFrame frame, long now, IReadOnlyDictionary<string, SettingValue>? settings)
    {
        var tracker = EnsureTracker(frame);
        var batch = frame.Events;
        if (batch.Loss.Kind != EventLossKind.Complete)
        {
            var builder = WorldProbeLines.Begin(_builder, "events", now);
            WorldProbeLines.Field(builder, "loss", batch.Loss.Kind.ToString());
            WorldProbeLines.Field(builder, "reason", batch.Loss.Reason);
            WorldProbeLines.Field(builder, "n", batch.Events.Length);
            Emit(builder);
        }

        foreach (var combatEvent in batch.Events.Span)
        {
            var builder = WorldProbeLines.Begin(_builder, "accept", now);
            WorldProbeLines.Field(builder, "kind", combatEvent.Kind.ToString());
            WorldProbeLines.Field(builder, "id", combatEvent.ActionId);
            WorldProbeLines.Field(builder, "seq", combatEvent.SourceSequence);
            WorldProbeLines.Field(builder, "at", combatEvent.ObservedAtMs);
            if (combatEvent.Kind == CombatEventKind.RequestAccepted)
            {
                _accepts++;
                var match = TakePending(combatEvent.ActionId);
                WorldProbeLines.Field(builder, "pending", match is not null);
                WorldProbeLines.Field(builder, "key", match?.Key);
                if (match is { } pending)
                    WorldProbeLines.Field(builder, "lagMs", combatEvent.ObservedAtMs - pending.AtMs);
                else
                    WorldProbeLines.Field(builder, "lagMs", (long?)null);
            }

            var window = frame.ExecutionWindow;
            builder.Append(" | gcd=").Append(window.GcdRemainingMs?.ToString(WorldProbeLines.Invariant) ?? "-")
                .Append('/').Append(window.GcdDurationMs?.ToString(WorldProbeLines.Invariant) ?? "-")
                .Append(" | lock=").Append(window.AnimationLockRemainingMs?.ToString(WorldProbeLines.Invariant) ?? "-")
                .Append(" | cycle=").Append(window.GcdCycle);
            WorldProbeLines.AppendGauge(builder, frame.JobGauge);
            Emit(builder);

            // 动作事件也交给职业定义：机工的AoE复盘行靠"手动施放没有决策帧"时的事件来补。
            // 过滤条件在定义内，宿主不认识任何具体动作 id。
            if (tracker is not null)
            {
                tracker.Observe(
                    new JobProbeContext
                    {
                        NowMs = now,
                        Gauge = frame.JobGauge ?? default,
                        HasGauge = frame.JobGauge is not null,
                        Frame = frame,
                        Trigger = JobProbeTrigger.Event,
                        Verbose = _configuration.CombatRoutine.VerboseLog,
                        Settings = settings,
                        Event = combatEvent,
                        AnimationLockMs = _currentAnimationLockMs,
                    },
                    _probeSink);
            }
        }
    }

    private void TrackAnimationLock(in CombatFrame frame, long now)
    {
        if (!TryRead(() => _actions.AnimationLock, out var lockMs))
            return;
        _currentAnimationLockMs = lockMs;

        if (lockMs > 0.5f)
        {
            if (!_lockActive)
            {
                _lockActive = true;
                _lockStartedMs = now;
                _lockPeakMs = lockMs;
                _lockGcdRemainingAtStart = frame.ExecutionWindow.GcdRemainingMs ?? -1;
                _lockGcdDurationAtStart = frame.ExecutionWindow.GcdDurationMs ?? -1;
                _lockCycleAtStart = frame.ExecutionWindow.GcdCycle;
                _lockActionId = _lastUsedId;
                _lockActionKey = _lastUsedKey;
            }
            else if (lockMs > _lockPeakMs)
            {
                _lockPeakMs = lockMs;
            }

            return;
        }

        if (!_lockActive)
            return;
        _lockActive = false;
        var builder = WorldProbeLines.Begin(_builder, "lock", now);
        WorldProbeLines.Field(builder, "id", _lockActionId);
        WorldProbeLines.Field(builder, "key", _lockActionKey);
        WorldProbeLines.Field(builder, "peak", _lockPeakMs);
        WorldProbeLines.Field(builder, "spanMs", now - _lockStartedMs);
        builder.Append(" | gcdStart=").Append(_lockGcdRemainingAtStart).Append('/').Append(_lockGcdDurationAtStart)
            .Append(" | gcdEnd=").Append(frame.ExecutionWindow.GcdRemainingMs ?? -1).Append('/').Append(frame.ExecutionWindow.GcdDurationMs ?? -1)
            .Append(" | cycleStart=").Append(_lockCycleAtStart)
            .Append(" | cycleEnd=").Append(frame.ExecutionWindow.GcdCycle);
        Emit(builder);
        if (_tallies.TryGetValue(_lockActionId, out var tally) && (long)_lockPeakMs > tally.LockPeak)
            tally.LockPeak = (long)_lockPeakMs;
    }

    private void TrackFlags(in CombatFrame frame, long now)
    {
        var encounter = frame.Encounter;
        var occupied = IsOccupied();
        var mask = (encounter.InCombat == true ? 1 : 0)
                   | (encounter.InBossBattle == true ? 2 : 0)
                   | (encounter.InMission == true ? 4 : 0)
                   | (encounter.InDeepDungeon == true ? 8 : 0)
                   | (encounter.IsPvp == true ? 16 : 0)
                   | (encounter.IsHighEndDuty == true ? 32 : 0)
                   | (encounter.IsLevelSynced == true ? 64 : 0)
                   | (encounter.IsBetweenAreas == true ? 128 : 0)
                   | (occupied ? 256 : 0)
                   | (encounter.CountdownRemainingMs is not null ? 512 : 0)
                   | (encounter.DutyState == DutyState.InProgress ? 1024 : 0)
                   | (encounter.DutyState == DutyState.Complete ? 2048 : 0);
        var territory = encounter.TerritoryId ?? 0;
        var content = encounter.ContentId ?? 0;
        var weather = encounter.WeatherId;
        if (_flagsSeeded && mask == _flagMask && territory == _lastTerritory && content == _lastContent && weather == _lastWeather)
            return;

        _flagsSeeded = true;
        _flagMask = mask;
        _lastTerritory = territory;
        _lastContent = content;
        _lastWeather = weather;

        var builder = WorldProbeLines.Begin(_builder, "flags", now);
        WorldProbeLines.AppendEncounter(builder, encounter, occupied);
        Emit(builder);
    }

    private void TrackStatuses(in CombatFrame frame, long now)
    {
        if (!Settings.IncludeStatuses)
            return;

        var statuses = frame.Statuses.Span;
        var playerId = frame.Player.ObjectId;
        var targetId = frame.CurrentTarget.ObjectId ?? frame.Player.CurrentTargetObjectId ?? 0;
        var playerPrint = WorldProbeLines.StatusFingerprint(statuses, playerId, 17);
        var targetPrint = targetId == 0 ? 0 : WorldProbeLines.StatusFingerprint(statuses, targetId, 31);
        if (_statusSeeded && playerPrint == _playerStatusPrint && targetPrint == _targetStatusPrint)
            return;

        _statusSeeded = true;
        _playerStatusPrint = playerPrint;
        _targetStatusPrint = targetPrint;

        var builder = WorldProbeLines.Begin(_builder, "status", now);
        WorldProbeLines.AppendStatuses(builder, "player", statuses, playerId, playerId, StatusCapacity);
        if (targetId != 0)
            WorldProbeLines.AppendStatuses(builder, "target", statuses, targetId, playerId, StatusCapacity);
        Emit(builder);
    }

    // 职业专属量谱行由职业定义 tracker 产出。宿主只负责两件职业无关的事：
    // 选对定义（量谱种类优先、职业兜底）和把当前帧的公共读数交出去。
    private void ObserveTrackerFrame(in CombatFrame frame, long now)
    {
        _trackerEmittedGauge = false;
        if (EnsureTracker(frame) is not { } tracker)
            return;

        tracker.Observe(
            new JobProbeContext
            {
                NowMs = now,
                Gauge = frame.JobGauge ?? default,
                HasGauge = frame.JobGauge is not null,
                Frame = frame,
                Trigger = JobProbeTrigger.Frame,
                Verbose = _configuration.CombatRoutine.VerboseLog,
                AnimationLockMs = _currentAnimationLockMs,
            },
            _probeSink);
    }

    private IJobProbeTracker? EnsureTracker(in CombatFrame frame)
    {
        // 量谱种类是更准的信号：`JobId` 在职业切换瞬间会先变一帧，而量谱已经是新职业的形状。
        var definition = frame.JobGauge is { } gauge ? JobCatalog.ForGauge(gauge.Kind) : null;
        // 量谱缺失（切职业的那一帧、或该职业不报量谱）时才退回按职业查定义；`JobId` 是可空的，
        // 读不到职业就当作没有定义，不猜一个默认职业。
        if (definition is null && frame.Player.JobId is { } job)
            definition = JobCatalog.For(job);
        if (definition is null)
        {
            ResetTracker();
            return null;
        }

        // 换职业后，旧 tracker 里的跨帧状态属于旧职业，必须整只换掉而不是复用。
        if (!ReferenceEquals(definition, Volatile.Read(ref _trackerDefinition)))
        {
            Volatile.Write(ref _trackerDefinition, definition);
            Volatile.Write(ref _tracker, definition.Client.CreateProbeTracker());
        }

        return Volatile.Read(ref _tracker);
    }

    // 职业无关的量谱行：首帧、或量谱种类变化时写一行 `gauge=<Kind>`。没有定义也写：
    // "其余职业只报种类"那一行不能因为定义缺席就整体消失。职业专属字段（诗人的 song/last/…）
    // 由职业定义 tracker 写；本帧 tracker 已经发过 `gauge` 行时不再补，否则同一帧会出现两行。
    private void EmitGaugeKindLine(in CombatFrame frame, long now)
    {
        if (frame.JobGauge is not { } gauge)
            return;
        if (_gaugeSeeded && gauge.Kind == _lastGaugeKind)
            return;

        _gaugeSeeded = true;
        _lastGaugeKind = gauge.Kind;
        if (_trackerEmittedGauge)
            return;

        var builder = WorldProbeLines.Begin(_builder, "gauge", now);
        WorldProbeLines.AppendGauge(builder, frame.JobGauge);
        Emit(builder);
    }

    // tracker 由职业定义实现，但输出仍要落在探针同一个日志 sink 上。channel 留着，供以后按 kind 分流；
    // 正文本身已经以 `WORLD <kind>` 开头，所以现在只写正文就能保持逐字不变。
    private sealed class ProbeSink : IJobProbeSink
    {
        private readonly WorldProbe _owner;

        public ProbeSink(WorldProbe owner) => _owner = owner;

        public void Append(string channel, string line)
        {
            if (string.Equals(channel, "gauge", StringComparison.Ordinal))
                _owner._trackerEmittedGauge = true;
            CoreLogger.Info(line);
        }
    }

    private void AccumulateFrameGap(long now)
    {
        if (_lastFrameMs <= 0)
            return;
        var gap = now - _lastFrameMs;
        if (gap <= 0)
            return;
        _intervalFrames++;
        _intervalGapSumMs += gap;
        if (gap > _intervalMaxGapMs)
            _intervalMaxGapMs = gap;
        if (gap > _sessionMaxGapMs)
            _sessionMaxGapMs = gap;
    }

    private void AppendActionFacts(StringBuilder builder, uint actualId, in ResolvedActionTarget target, in CombatFrame frame, ActionRangeCheck? knownRangeCheck, bool isItem,
        int? chargeBefore)
    {
        if (isItem)
        {
            AppendItemFacts(builder, actualId);
        }
        else
        {
            AppendTri(builder, "unlocked", () => _actions.IsUnlocked(actualId));
            AppendTri(builder, "lvlOk", () => _actions.IsLevelEnough(actualId));
            AppendTri(builder, "ready", () => _actions.IsReady(actualId));
            AppendTri(builder, "offcd", () => _actions.IsActionOffCooldown(actualId));
            AppendTri(builder, "res", () => _actions.IsResourceSufficient(actualId));
            AppendFloat(builder, "cd", () => _actions.GetCooldownMs(actualId));
            AppendFloat(builder, "next", () => _actions.GetNextChargeMs(actualId));
            AppendFloat(builder, "dur", () => (float)_actions.GetRecastTime(actualId).TotalMilliseconds);

            var hasCharges = TryRead(() => _actions.CurrentCharges(actualId), out var current);
            var hasMaximum = TryRead(() => _actions.MaxCharges(actualId), out var maximum);
            if (hasCharges || hasMaximum)
            {
                builder.Append(" | chg=").Append(hasCharges ? current.ToString(WorldProbeLines.Invariant) : "-")
                    .Append('/').Append(hasMaximum ? maximum.ToString(WorldProbeLines.Invariant) : "-");
            }

            // 这一发打出前的层数（见 `ChargeBeforeUse`）。`chg` 是提交之后读的实时值，
            // 多充能动作在这一列上正好少 1；窗口库存账要的是这一列。
            WorldProbeLines.Field(builder, "chgBefore", chargeBefore);

            ushort? recastGroup = null;
            try
            {
                recastGroup = _actions.RecastGroup(actualId);
            }
            catch (Exception boundaryError)
            {
                BoundaryDiagnostics.Record(boundaryError);
                // 读不到就写 `-`：这个字段缺席不影响其余读数。
            }

            WorldProbeLines.Field(builder, "grp", recastGroup);
            AppendLong(builder, "cast", () => _actions.GetCastTimeMs(actualId));
            AppendFloat(builder, "range", () => _actions.GetActionRange(actualId));
            ActionRangeCheck? rangeCheck = knownRangeCheck;
            if (rangeCheck is null)
            {
                // lambda 不能捕获 `in` 形参，先拷贝一份值（结构体，拷贝无副作用）。
                var frozenTarget = target;
                if (TryRead(() => _actions.CheckActionRange(actualId, frozenTarget), out var readCheck))
                    rangeCheck = readCheck;
            }

            WorldProbeLines.Field(builder, "rangeCheck", rangeCheck?.ToString());
        }

        var window = frame.ExecutionWindow;
        builder.Append(" | gcd=").Append(window.GcdRemainingMs?.ToString(WorldProbeLines.Invariant) ?? "-")
            .Append('/').Append(window.GcdDurationMs?.ToString(WorldProbeLines.Invariant) ?? "-")
            .Append(" | cycle=").Append(window.GcdCycle)
            .Append(" | lock=").Append(TryRead(() => _actions.AnimationLock, out var animationLock)
                ? animationLock.ToString("F0", WorldProbeLines.Invariant)
                : "-");

        if (target.Kind == ResolvedActionTargetKind.Location)
        {
            WorldProbeLines.AppendLocationTarget(builder, target);
            return;
        }

        if (!WorldProbeLines.TryFindCombatant(frame, target.ObjectId, out var entity))
            return;
        if (entity.HitboxRadiusYalms is { } hitbox)
            builder.Append(" | hitbox=").Append(hitbox.ToString("F2", WorldProbeLines.Invariant));
        if (entity.PositionYalms is { } targetPosition && frame.Player.PositionYalms is { } playerPosition)
            WorldProbeLines.AppendGeometry(builder, playerPosition, frame.Player.FacingRadians, targetPosition, entity.FacingRadians);
    }

    // 道具/药水的读数走另一条路：`ReadItemState` 读背包与道具复唱，
    // 拿 `GetRecastTime`/`MaxCharges` 去问一个物品 id 只会得到另一套语义的 0。
    private void AppendItemFacts(StringBuilder builder, uint actualId)
    {
        if (!TryRead(() => _actions.ReadItemState(actualId), out var item))
        {
            WorldProbeLines.Field(builder, "owned", (bool?)null);
            return;
        }

        WorldProbeLines.Field(builder, "owned", item.Owned);
        WorldProbeLines.Field(builder, "itemActive", item.RecastActive);
        WorldProbeLines.Field(builder, "itemRemain", item.RecastRemainingMs);
        WorldProbeLines.Field(builder, "itemTotal", item.RecastTotalMs);
        WorldProbeLines.Field(builder, "itemElapsed", item.RecastElapsedMs);
    }

    private void Remember(in ActionIntent intent, uint actualId, long now)
    {
        _lastUsedId = actualId;
        _lastUsedKey = intent.ActionKey.Value;
        _lastUsedKind = intent.Kind;
        if (_pending.Count == PendingCapacity)
            _pending.RemoveAt(0);
        _pending.Add(new PendingUse(actualId, intent.ActionKey.Value, now));
    }

    private PendingUse? TakePending(uint actionId)
    {
        for (var index = 0; index < _pending.Count; index++)
        {
            if (_pending[index].ActionId != actionId)
                continue;
            var pending = _pending[index];
            _pending.RemoveAt(index);
            return pending;
        }

        return null;
    }

    private void ExpirePending(long now)
    {
        for (var index = _pending.Count - 1; index >= 0; index--)
        {
            var pending = _pending[index];
            if (now - pending.AtMs < AcceptWindowMs)
                continue;
            _pending.RemoveAt(index);
            _misses++;
            var builder = WorldProbeLines.Begin(_builder, "miss", now);
            WorldProbeLines.Field(builder, "key", pending.Key);
            WorldProbeLines.Field(builder, "id", pending.ActionId);
            WorldProbeLines.Field(builder, "waitedMs", now - pending.AtMs);
            Emit(builder);
        }
    }

    // 仅给有充能池的动作输出消费前层数；单层充能池（如九天连箭/侧风诱导箭）需由职业定义声明 HasChargePool。
    private int? ChargeBeforeUse(in CombatFrame frame, ActionCatalogKey key, uint actualId, IJobProbeTracker? tracker)
    {
        var state = FrameQuery.Action(frame, key);
        if (state is not { MaximumCharges: { } maximum, CurrentCharges: { } current })
            return null;
        if (maximum <= 1 && tracker?.HasChargePool(actualId) is not true)
            return null;

        // 换帧就清账：`t` 相同但会话不同也算换帧（宿主重启后 `t` 从头开始）。
        if (_chargeFrameMs != frame.Header.SampledAtMs || _chargeFrameSession != frame.Header.RuntimeSessionId)
        {
            _chargeFrameMs = frame.Header.SampledAtMs;
            _chargeFrameSession = frame.Header.RuntimeSessionId;
            _chargesSpentInFrame.Clear();
        }

        return Math.Max(current - _chargesSpentInFrame.GetValueOrDefault(key), 0);
    }

    // 提交成功才记：被挡下的那一发没有扣层数，记了会让同一帧后面的行少算一层。
    private void RememberChargeUse(ActionCatalogKey key) =>
        _chargesSpentInFrame[key] = _chargesSpentInFrame.GetValueOrDefault(key) + 1;

    private void Tally(in ActionIntent intent, uint actualId, in CombatFrame frame)
    {
        // 道具/药水的复唱在另一张表里，塞进动作汇总只会混进一个语义不同的 `dur`。
        if (intent.Kind is Contracts.ActionKind.Item or Contracts.ActionKind.Potion)
            return;

        if (!_tallies.TryGetValue(actualId, out var tally))
        {
            tally = new ActionTally { Key = intent.ActionKey.Value };
            _tallies[actualId] = tally;
        }

        tally.Count++;
        if (TryRead(() => (long)_actions.GetRecastTime(actualId).TotalMilliseconds, out var duration))
            tally.Duration = duration;
        if (TryRead(() => _actions.GetActionRange(actualId), out var range))
            tally.Range = range;
        if (TryRead(() => _actions.GetCastTimeMs(actualId), out var cast))
            tally.CastMs = cast;
        if (frame.ExecutionWindow.GcdRemainingMs is { } remaining)
        {
            if (remaining < tally.GcdMin)
                tally.GcdMin = remaining;
            if (remaining > tally.GcdMax)
                tally.GcdMax = remaining;
        }
    }

    private bool IsOccupied()
    {
        try
        {
            return _auras.IsPlayerOccupied();
        }
        catch (Exception exception)
        {
            ReportFault("occupancy", exception, _lastFrameMs);
            return false;
        }
    }

    private static bool? ParseEnvironmentOverride(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" => null,
        "0" or "false" or "off" or "no" => false,
        _ => true
    };

    private static void AppendTri(StringBuilder builder, string key, Func<bool> read)
    {
        if (TryRead(read, out var value))
            WorldProbeLines.Field(builder, key, value);
        else
            WorldProbeLines.Field(builder, key, (bool?)null);
    }

    private static void AppendFloat(StringBuilder builder, string key, Func<float> read)
    {
        if (TryRead(read, out var value))
            WorldProbeLines.Field(builder, key, value);
        else
            WorldProbeLines.Field(builder, key, (float?)null);
    }

    private static void AppendLong(StringBuilder builder, string key, Func<long> read)
    {
        if (TryRead(read, out var value))
            WorldProbeLines.Field(builder, key, value);
        else
            WorldProbeLines.Field(builder, key, (long?)null);
    }

    private static bool TryRead<T>(Func<T> read, out T value) where T : struct
    {
        try
        {
            value = read();
            return true;
        }
        catch (Exception)
        {
            value = default;
            return false;
        }
    }

    private static void Emit(StringBuilder builder) => CoreLogger.Info(builder.ToString());

    private void ReportFault(string where, Exception exception, long nowMs)
    {
        var type = exception.GetType().Name;
        if (_faultOnce.ShouldLog(type.GetHashCode()))
            CoreLogger.Warning($"WORLD probe fault in {where}: {exception}");
        else if (_faultRepeat.ShouldLog(nowMs, 3_000))
            CoreLogger.Warning($"WORLD probe fault in {where}: still throwing {type}.");
    }

    // 一次已提交、还在等游戏确认的动作用来算 `lagMs` 与 `miss`。只存值，不存帧引用。
    private readonly record struct PendingUse(uint ActionId, string Key, long AtMs);

    // 会话汇总用：同一个动作在一场战斗里的读数范围。值都是原始读数，不含派生结论。
    private sealed class ActionTally
    {
        public string Key = string.Empty;
        public int Count;
        public long LockPeak;
        public long GcdMin = long.MaxValue;
        public long GcdMax = long.MinValue;
        public long Duration = -1;
        public float Range = -1;
        public long CastMs = -1;
    }
}
