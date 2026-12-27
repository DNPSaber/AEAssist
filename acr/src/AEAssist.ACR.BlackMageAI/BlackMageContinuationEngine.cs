using System.Diagnostics.CodeAnalysis;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>
/// B15a 离线首步与后续价值实验引擎（仅离线，不接入线上 Resolver，也不改变线上终战/停手触发范围）：
/// 固定真实初始状态、事件带、动作延迟、种子与完整旧轴，保留原策略首步为基准，最多再评估两个可行首步（总路径 ≤ 3）；
/// 所有路径只在深度 0 执行各自首步，之后由同一旧优先级续演；按相同深度轮转展开，基准与全部候选共享 128 节点硬上限；
/// 任何候选缺完整对照、超预算、递归调用待评方案或输入超出可信范围时，整次比较回退基准。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline continuation evaluator only; the thread-static reentrancy guard is never used on the online decision path.")]
public static class BlackMageContinuationEngine
{
    [ThreadStatic] private static int _activeEvaluations;
    [ThreadStatic] private static bool _recursiveCallDetected;

    /// <summary>执行一次离线首步比较；返回基准/替代首步裁决与完整对照（同一线程内禁止重入）。</summary>
    public static BlackMageContinuationResult Evaluate(BlackMageContinuationScenario scenario, IBlackMageContinuationPolicy policy)
    {
        if (_activeEvaluations > 0)
        {
            _recursiveCallDetected = true;
            return new BlackMageContinuationResult
            {
                Decision = BlackMageContinuationDecision.Unverified,
                Reason = BlackMageContinuationReason.RecursiveEvaluation,
            };
        }

        _activeEvaluations = 1;
        _recursiveCallDetected = false;
        try
        {
            return new Evaluation(scenario, policy).Run();
        }
        finally
        {
            _activeEvaluations = 0;
            _recursiveCallDetected = false;
        }
    }

    /// <summary>单次离线实验的求值上下文（保存固定输入、T/T2 边界、路径与节点计数）。</summary>
    private sealed class Evaluation
    {
        private readonly BlackMageContinuationScenario? _scenario;
        private readonly IBlackMageContinuationPolicy? _policy;
        private readonly List<PathState> _paths = [];
        private readonly List<BlackMageContinuationRejectionRecord> _rejections = [];
        private BlackMageContinuationState _initial = new();
        private BlackMageContinuationFirstStep _baseline = new();
        private long _start;
        private int _gcd;
        private long _t;
        private long _t2;
        private long _evaluationEnd;
        private bool _stabilitySample;
        private long _slotCount;
        private int _budget;
        private int _expanded;

        public Evaluation(BlackMageContinuationScenario? scenario, IBlackMageContinuationPolicy? policy)
        {
            _scenario = scenario;
            _policy = policy;
        }

        public BlackMageContinuationResult Run()
        {
            if (!Validate(out _))
                return Fail(BlackMageContinuationReason.InvalidScenario);

            _initial = _scenario!.InitialState.Clone();
            var planContext = new BlackMageContinuationPlanContext
            {
                Scenario = _scenario,
                InitialState = _initial.Clone(),
            };

            BlackMageContinuationFirstStep? baseline;
            try
            {
                baseline = _policy!.SelectBaselineFirstStep(planContext);
            }
            catch
            {
                return Fail(BlackMageContinuationReason.PolicyFailure);
            }

            if (_recursiveCallDetected)
                return Fail(BlackMageContinuationReason.RecursiveEvaluation);
            if (baseline is null || string.IsNullOrWhiteSpace(baseline.ActionKey))
                return Fail(BlackMageContinuationReason.InvalidScenario);

            _baseline = baseline;
            var baselineRejection = EvaluateFirstStep(_initial, _baseline);
            if (baselineRejection != BlackMageContinuationRejection.None)
            {
                _rejections.Add(new BlackMageContinuationRejectionRecord
                {
                    ActionKey = _baseline.ActionKey,
                    Rejection = baselineRejection,
                    Stage = "BaselineFirstStep",
                });
                return BuildResult(BlackMageContinuationDecision.KeepBaseline, BlackMageContinuationReason.BaselineRejected, null);
            }

            BlackMageContinuationFirstStep[] rawAlternatives;
            try
            {
                rawAlternatives = _policy!.GetAlternativeFirstSteps(new BlackMageContinuationPlanContext
                {
                    Scenario = _scenario,
                    InitialState = _initial.Clone(),
                    BaselineFirstStep = _baseline,
                }) ?? [];
            }
            catch
            {
                return Fail(BlackMageContinuationReason.PolicyFailure);
            }

            if (_recursiveCallDetected)
                return Fail(BlackMageContinuationReason.RecursiveEvaluation);

            var pool = CanonicalizeAlternatives(_baseline.ActionKey, rawAlternatives);
            var feasiblePool = new List<BlackMageContinuationFirstStep>(pool.Length);
            foreach (var alternative in pool)
            {
                var rejection = EvaluateFirstStep(_initial, alternative);
                if (rejection != BlackMageContinuationRejection.None)
                {
                    _rejections.Add(new BlackMageContinuationRejectionRecord
                    {
                        ActionKey = alternative.ActionKey,
                        Rejection = rejection,
                        Stage = "FirstStep",
                    });
                    continue;
                }

                feasiblePool.Add(alternative);
            }

            var picked = PickAlternatives(feasiblePool.ToArray(), _scenario.Seed);
            if (picked.Length == 0)
            {
                return BuildResult(
                    BlackMageContinuationDecision.KeepBaseline,
                    pool.Length == 0 ? BlackMageContinuationReason.NoFeasibleCandidate : BlackMageContinuationReason.CandidatesRejected,
                    null);
            }

            var geometryReason = ComputeGeometry();
            if (geometryReason != BlackMageContinuationReason.None)
                return BuildResult(BlackMageContinuationDecision.Unverified, geometryReason, null);

            _paths.Clear();
            _paths.Add(new PathState
            {
                IsBaseline = true,
                FirstStep = _baseline,
                State = _initial.Clone(),
            });
            foreach (var alternative in picked)
            {
                _paths.Add(new PathState
                {
                    IsBaseline = false,
                    FirstStep = alternative,
                    State = _initial.Clone(),
                });
            }

            _expanded = 0;
            var budgetExceeded = false;
            for (long depth = 0; depth < _slotCount; depth++)
            {
                var slotStart = SafeAdd(_start, depth * _gcd);
                foreach (var path in _paths)
                {
                    if (path.Stopped)
                        continue;
                    if (_expanded >= _budget)
                    {
                        budgetExceeded = true;
                        break;
                    }

                    var stepContext = new BlackMageContinuationStepContext
                    {
                        Scenario = _scenario,
                        Depth = (int)depth,
                        SlotStartMs = slotStart,
                        State = path.State.Clone(),
                        ForcedFirstStep = depth == 0 ? path.FirstStep : null,
                    };

                    BlackMageContinuationStepResult? step;
                    try
                    {
                        step = _policy.Step(stepContext);
                    }
                    catch
                    {
                        path.Missing = true;
                        path.Malformed = true;
                        break;
                    }

                    _expanded++;
                    path.NodeCount++;
                    if (_recursiveCallDetected)
                        return BuildResult(BlackMageContinuationDecision.Unverified, BlackMageContinuationReason.RecursiveEvaluation, null);

                    ApplyStep(path, (int)depth, slotStart, step);
                }

                if (budgetExceeded)
                    break;
            }

            if (_recursiveCallDetected)
                return BuildResult(BlackMageContinuationDecision.Unverified, BlackMageContinuationReason.RecursiveEvaluation, null);
            if (_paths.Exists(static p => p.Malformed))
                return BuildResult(BlackMageContinuationDecision.Unverified, BlackMageContinuationReason.PolicyFailure, null);
            if (budgetExceeded)
                return BuildResult(BlackMageContinuationDecision.Unverified, BlackMageContinuationReason.NodeBudgetExceeded, null);
            if (_paths.Exists(static p => p.Missing))
                return BuildResult(BlackMageContinuationDecision.Unverified, BlackMageContinuationReason.IncompleteContinuation, null);

            var baselineState = _paths[0];
            if (baselineState.Rejection != BlackMageContinuationRejection.None)
                return BuildResult(BlackMageContinuationDecision.KeepBaseline, BlackMageContinuationReason.BaselineRejected, null);

            foreach (var path in _paths)
            {
                if (path.IsBaseline || path.Rejection == BlackMageContinuationRejection.None)
                    continue;
                _rejections.Add(new BlackMageContinuationRejectionRecord
                {
                    ActionKey = path.FirstStep.ActionKey,
                    Rejection = path.Rejection,
                    Stage = "Continuation",
                });
            }

            foreach (var path in _paths)
            {
                if (path.IsBaseline || path.Rejection != BlackMageContinuationRejection.None)
                    continue;
                if (path.NodeCount != _slotCount)
                    return BuildResult(BlackMageContinuationDecision.Unverified, BlackMageContinuationReason.IncompleteContinuation, null);
            }

            var baselinePath = BuildPath(_paths[0]);
            var candidatePaths = _paths
                .Where(static p => !p.IsBaseline && p.Rejection == BlackMageContinuationRejection.None)
                .Select(BuildPath)
                .ToArray();
            if (candidatePaths.Length == 0)
            {
                var hadContinuationRejection = _rejections.Exists(static r => r.Stage == "Continuation");
                return BuildResult(
                    BlackMageContinuationDecision.KeepBaseline,
                    hadContinuationRejection ? BlackMageContinuationReason.CandidatesRejected : BlackMageContinuationReason.NoFeasibleCandidate,
                    null);
            }

            var bestAtT2 = SelectBest(candidatePaths, baselinePath, extended: false, out var ambiguousAtT2, out var baselineBetterAtT2);
            if (bestAtT2 is null)
            {
                var reason = ambiguousAtT2
                    ? BlackMageContinuationReason.Tie
                    : baselineBetterAtT2 ? BlackMageContinuationReason.BaselinePreferred : BlackMageContinuationReason.Tie;
                return BuildResult(BlackMageContinuationDecision.KeepBaseline, reason, null);
            }

            if (_stabilitySample)
            {
                var bestAtExtended = SelectBest(candidatePaths, baselinePath, extended: true, out var ambiguousExtended, out var baselineBetterExtended);
                if (bestAtExtended is null)
                {
                    var reason = ambiguousExtended
                        ? BlackMageContinuationReason.Tie
                        : baselineBetterExtended ? BlackMageContinuationReason.UnstableRanking : BlackMageContinuationReason.Tie;
                    return BuildResult(BlackMageContinuationDecision.KeepBaseline, reason, null);
                }

                if (!ReferenceEquals(bestAtExtended, bestAtT2))
                    return BuildResult(BlackMageContinuationDecision.KeepBaseline, BlackMageContinuationReason.UnstableRanking, null);
            }

            foreach (var mechanic in (_scenario.KnownMechanics ?? []).OrderBy(static m => m.AtMs).ThenBy(static m => m.SampleAtMs))
            {
                if (mechanic.AtMs < _t)
                    continue;
                if (!bestAtT2.WindowEndState.DiffersFrom(baselinePath.WindowEndState, mechanic.RequiredResources))
                    continue;
                if (!HasMechanicSample(mechanic))
                    return BuildResult(BlackMageContinuationDecision.KeepBaseline, BlackMageContinuationReason.StateDifferenceNeedsSample, null);
            }

            return BuildResult(BlackMageContinuationDecision.SelectAlternative, BlackMageContinuationReason.None, bestAtT2);
        }

        private bool Validate(out BlackMageContinuationReason reason)
        {
            reason = BlackMageContinuationReason.InvalidScenario;
            if (_scenario is null || _policy is null || _scenario.InitialState is null)
                return false;

            var scenario = _scenario;
            if (scenario.BaseGcdMs <= 0 || scenario.FirstWindowGcds <= 0 || scenario.FirstWindowGcds > 100)
                return false;
            if (scenario.StartMs < 0 || scenario.ActionDelayMs < 0)
                return false;
            if (scenario.NodeBudget <= 0)
                return false;
            if (scenario.TrustedUntilMs < scenario.StartMs || scenario.AxisCoverageEndMs < scenario.StartMs)
                return false;
            if (scenario.FightEndMs != long.MaxValue && scenario.FightEndMs <= scenario.StartMs)
                return false;

            foreach (var axisEvent in scenario.OldAxis ?? Array.Empty<BlackMageContinuationAxisEvent>())
            {
                if (axisEvent is null || axisEvent.StartMs < 0 || axisEvent.StartMs > axisEvent.EndMs)
                    return false;
            }

            foreach (var mechanic in scenario.KnownMechanics ?? Array.Empty<BlackMageContinuationMechanic>())
            {
                if (mechanic is null || mechanic.AtMs < scenario.StartMs || mechanic.SampleAtMs < mechanic.AtMs)
                    return false;
            }

            _budget = Math.Min(scenario.NodeBudget, BlackMageContinuationScenario.MaxNodeBudget);
            _gcd = scenario.BaseGcdMs;
            _start = scenario.StartMs;
            return true;
        }

        private BlackMageContinuationReason ComputeGeometry()
        {
            var scenario = _scenario!;
            var nominalT = SafeAdd(_start, (long)scenario.FirstWindowGcds * _gcd);
            _t = scenario.FightEndMs != long.MaxValue && scenario.FightEndMs < nominalT ? scenario.FightEndMs : nominalT;

            long nominalT2;
            if (scenario.FightEndMs != long.MaxValue && scenario.FightEndMs <= _t)
            {
                nominalT2 = _t;
            }
            else
            {
                nominalT2 = ComputeNominalT2(_t);
                if (nominalT2 < 0)
                    return BlackMageContinuationReason.InvalidScenario;
            }

            _t2 = scenario.FightEndMs != long.MaxValue && scenario.FightEndMs < nominalT2 ? scenario.FightEndMs : nominalT2;
            _stabilitySample = scenario.FightEndMs == long.MaxValue || scenario.FightEndMs > _t2;
            if (_stabilitySample)
            {
                var extended = SafeAdd(_t2, _gcd);
                _evaluationEnd = scenario.FightEndMs == long.MaxValue ? extended : Math.Min(extended, scenario.FightEndMs);
            }
            else
            {
                _evaluationEnd = _t2;
            }

            var needed = _stabilitySample ? _evaluationEnd : _t2;
            if (scenario.AxisCoverageEndMs < needed)
                return BlackMageContinuationReason.TruncatedAxis;
            if (scenario.TrustedUntilMs < needed)
                return BlackMageContinuationReason.UntrustedHorizon;

            _slotCount = _evaluationEnd > _start ? ((_evaluationEnd - _start) + _gcd - 1) / _gcd : 0;
            return BlackMageContinuationReason.None;
        }

        /// <summary>按固定规则计算名义 T2：至少再覆盖六个可选 GCD；覆盖相关移动后的第一发合法 GCD 与最近受影响团辅窗结束。</summary>
        private long ComputeNominalT2(long t)
        {
            var scenario = _scenario!;
            var end = SafeAdd(t, (long)BlackMageContinuationScenario.MinimumContinuationGcds * _gcd);
            for (var iteration = 0; iteration < 512; iteration++)
            {
                var previous = end;

                var selectable = 0;
                var slot = FirstSlotAtOrAfter(t);
                while (slot != long.MaxValue && SafeAdd(slot, _gcd) <= end)
                {
                    if (!IsSlotUnavailable(slot))
                        selectable++;
                    if (selectable >= BlackMageContinuationScenario.MinimumContinuationGcds)
                        break;
                    slot = SafeAdd(slot, _gcd);
                }

                if (selectable < BlackMageContinuationScenario.MinimumContinuationGcds)
                {
                    end = SafeAdd(end, _gcd);
                    if (end == long.MaxValue)
                        return -1;
                    continue;
                }

                foreach (var axisEvent in scenario.OldAxis ?? Array.Empty<BlackMageContinuationAxisEvent>())
                {
                    if (axisEvent.Kind != BlackMageContinuationAxisEventKind.ForcedMovement)
                        continue;
                    if (axisEvent.EndMs <= axisEvent.StartMs || axisEvent.EndMs <= t || axisEvent.StartMs >= end)
                        continue;
                    var firstLegal = FirstLegalSlotAtOrAfter(axisEvent.EndMs);
                    if (firstLegal == long.MaxValue)
                        return -1;
                    var required = SafeAdd(firstLegal, _gcd);
                    if (required > end)
                        end = required;
                }

                foreach (var axisEvent in scenario.OldAxis ?? Array.Empty<BlackMageContinuationAxisEvent>())
                {
                    if (axisEvent.Kind != BlackMageContinuationAxisEventKind.BuffWindow)
                        continue;
                    if (axisEvent.EndMs <= axisEvent.StartMs || axisEvent.EndMs <= t || axisEvent.StartMs >= end)
                        continue;
                    if (axisEvent.EndMs > end)
                        end = axisEvent.EndMs;
                }

                if (end == previous)
                    return end;
            }

            return -1;
        }

        private long FirstSlotAtOrAfter(long time)
        {
            if (time <= _start)
                return _start;
            var delta = time - _start;
            var steps = (delta + _gcd - 1) / _gcd;
            if (steps > (long.MaxValue - _start) / _gcd - 1)
                return long.MaxValue;
            return SafeAdd(_start, steps * _gcd);
        }

        private long FirstLegalSlotAtOrAfter(long time)
        {
            var slot = FirstSlotAtOrAfter(time);
            for (var guard = 0; guard < 10_000 && slot != long.MaxValue; guard++)
            {
                if (!IsSlotUnavailable(slot))
                    return slot;
                slot = SafeAdd(slot, _gcd);
            }

            return long.MaxValue;
        }

        private bool IsSlotUnavailable(long slotStart)
        {
            var slotEnd = SafeAdd(slotStart, _gcd);
            foreach (var axisEvent in _scenario!.OldAxis ?? Array.Empty<BlackMageContinuationAxisEvent>())
            {
                if (axisEvent.Kind != BlackMageContinuationAxisEventKind.Downtime)
                    continue;
                if (slotStart < axisEvent.EndMs && slotEnd > axisEvent.StartMs)
                    return true;
            }

            return false;
        }

        private BlackMageContinuationRejection EvaluateFirstStep(BlackMageContinuationState state, BlackMageContinuationFirstStep step)
        {
            var rejection = step.Rejection;
            if (step.ExpiresAtMs < _start)
                rejection |= BlackMageContinuationRejection.Expired;
            if (state.Mp < step.MpCost)
                rejection |= BlackMageContinuationRejection.InsufficientResource;
            else if (state.Mp - step.MpCost < step.MinimumMpAfter)
                rejection |= BlackMageContinuationRejection.ResourceFloorUnmet;
            if (state.PolyglotStacks < step.PolyglotCost
                || state.TriplecastCharges < step.TriplecastCost
                || state.ActiveInstantStacks < step.ActiveInstantCost)
                rejection |= BlackMageContinuationRejection.InsufficientResource;
            if (step.RequiresInstant && !state.HasInstantResource)
                rejection |= BlackMageContinuationRejection.InsufficientResource;
            return rejection;
        }

        private static BlackMageContinuationFirstStep[] CanonicalizeAlternatives(string baselineKey, BlackMageContinuationFirstStep[] raw)
        {
            var unique = new Dictionary<string, BlackMageContinuationFirstStep>(StringComparer.Ordinal);
            foreach (var alternative in raw)
            {
                if (alternative is null || string.IsNullOrWhiteSpace(alternative.ActionKey))
                    continue;
                if (string.Equals(alternative.ActionKey, baselineKey, StringComparison.Ordinal))
                    continue;
                unique.TryAdd(alternative.ActionKey, alternative);
            }

            return unique.Values.OrderBy(static a => a.ActionKey, StringComparer.Ordinal).ToArray();
        }

        /// <summary>候选池超过两个时先规范排序再按固定种子做确定性洗牌，保留两个后再规范排序；输入顺序不影响结果。</summary>
        private static BlackMageContinuationFirstStep[] PickAlternatives(BlackMageContinuationFirstStep[] sorted, int seed)
        {
            if (sorted.Length <= BlackMageContinuationScenario.MaxAlternativeFirstSteps)
                return sorted;

            var order = new int[sorted.Length];
            for (var i = 0; i < order.Length; i++)
                order[i] = i;
            var state = unchecked((uint)seed);
            for (var i = order.Length - 1; i > 0; i--)
            {
                state = unchecked(state * 1_664_525u + 1_013_904_223u);
                var j = (int)(state % (uint)(i + 1));
                (order[i], order[j]) = (order[j], order[i]);
            }

            return order
                .Take(BlackMageContinuationScenario.MaxAlternativeFirstSteps)
                .Select(i => sorted[i])
                .OrderBy(static a => a.ActionKey, StringComparer.Ordinal)
                .ToArray();
        }

        private void ApplyStep(PathState path, int depth, long slotStart, BlackMageContinuationStepResult? step)
        {
            if (step is null)
            {
                path.Missing = true;
                path.Malformed = true;
                return;
            }

            if (depth == 0)
            {
                if (step.Kind == BlackMageContinuationStepKind.Missing)
                {
                    path.Missing = true;
                    return;
                }

                if (step.Kind != BlackMageContinuationStepKind.Action)
                {
                    path.Malformed = true;
                    return;
                }

                if (!string.IsNullOrEmpty(step.ActionKey)
                    && !string.Equals(step.ActionKey, path.FirstStep.ActionKey, StringComparison.Ordinal))
                {
                    path.Malformed = true;
                    return;
                }

                if (step.EffectTimeMs > path.FirstStep.ExpiresAtMs)
                    path.Rejection |= BlackMageContinuationRejection.Expired;
            }

            path.Rejection |= step.Rejection;
            if (step.Kind == BlackMageContinuationStepKind.Missing)
            {
                path.Missing = true;
                return;
            }

            if (step.ReturnDelayMs < 0)
            {
                path.Malformed = true;
                return;
            }

            long effectTime;
            double potency;
            if (step.Kind == BlackMageContinuationStepKind.Action)
            {
                if (!double.IsFinite(step.Potency) || step.Potency < 0
                    || step.EffectTimeMs < slotStart || step.EffectTimeMs < _start)
                {
                    path.Malformed = true;
                    return;
                }

                effectTime = step.EffectTimeMs;
                potency = step.Potency;
            }
            else if (step.Kind == BlackMageContinuationStepKind.Skip)
            {
                effectTime = slotStart;
                potency = 0;
            }
            else
            {
                path.Malformed = true;
                return;
            }

            var nextState = step.NextState?.Clone() ?? path.State.Clone();
            path.Steps.Add(new BlackMageContinuationStepRecord
            {
                Depth = depth,
                SlotStartMs = slotStart,
                Kind = step.Kind,
                ActionKey = step.ActionKey ?? string.Empty,
                EffectTimeMs = effectTime,
                Potency = potency,
                ReturnDelayMs = step.ReturnDelayMs,
                Rejection = step.Rejection,
                StateAfter = nextState.Clone(),
            });
            path.State = nextState;
            if (step.ReturnDelayMs > path.ReturnDelayMs)
                path.ReturnDelayMs = step.ReturnDelayMs;
        }

        private BlackMageContinuationPath BuildPath(PathState path)
        {
            var firstWindow = 0d;
            var continuation = 0d;
            var extended = 0d;
            foreach (var step in path.Steps)
            {
                if (step.Kind != BlackMageContinuationStepKind.Action)
                    continue;
                if (step.EffectTimeMs < _t)
                    firstWindow += step.Potency;
                if (step.EffectTimeMs >= _t && step.EffectTimeMs < _t2)
                    continuation += step.Potency;
                if (step.EffectTimeMs >= _t && step.EffectTimeMs < _evaluationEnd)
                    extended += step.Potency;
            }

            var windowEndState = _initial.Clone();
            var continuationEndState = _initial.Clone();
            foreach (var step in path.Steps)
            {
                if (step.EffectTimeMs < _t)
                    windowEndState = step.StateAfter.Clone();
                if (step.EffectTimeMs < _t2)
                    continuationEndState = step.StateAfter.Clone();
            }

            return new BlackMageContinuationPath
            {
                FirstActionKey = path.FirstStep.ActionKey,
                IsBaseline = path.IsBaseline,
                Rejection = path.Rejection,
                IsComplete = !path.Missing && !path.Malformed && path.Rejection == BlackMageContinuationRejection.None && path.NodeCount == _slotCount,
                NodeCount = path.NodeCount,
                FirstWindowPotency = firstWindow,
                ContinuationPotency = continuation,
                ExtendedContinuationPotency = extended,
                ReturnDelayMs = path.ReturnDelayMs,
                WindowEndState = windowEndState,
                ContinuationEndState = continuationEndState,
                Steps = path.Steps.ToArray(),
            };
        }

        private static BlackMageContinuationPath? SelectBest(
            BlackMageContinuationPath[] candidates,
            BlackMageContinuationPath baseline,
            bool extended,
            out bool ambiguous,
            out bool baselineStrictlyBetter)
        {
            ambiguous = false;
            baselineStrictlyBetter = false;
            var baselineOutput = extended ? baseline.TotalAtExtendedEnd : baseline.TotalAtT2;
            var baselineDelay = baseline.ReturnDelayMs;
            var better = new List<BlackMageContinuationPath>();
            foreach (var candidate in candidates)
            {
                var output = extended ? candidate.TotalAtExtendedEnd : candidate.TotalAtT2;
                if (output > baselineOutput || (output == baselineOutput && candidate.ReturnDelayMs < baselineDelay))
                {
                    better.Add(candidate);
                }
                else if (output < baselineOutput || candidate.ReturnDelayMs > baselineDelay)
                {
                    baselineStrictlyBetter = true;
                }
                else
                {
                    ambiguous = true;
                }
            }

            if (better.Count == 0)
                return null;

            better.Sort((a, b) =>
            {
                var left = extended ? a.TotalAtExtendedEnd : a.TotalAtT2;
                var right = extended ? b.TotalAtExtendedEnd : b.TotalAtT2;
                var compare = right.CompareTo(left);
                return compare != 0 ? compare : a.ReturnDelayMs.CompareTo(b.ReturnDelayMs);
            });
            if (better.Count > 1)
            {
                var first = better[0];
                var second = better[1];
                var firstOutput = extended ? first.TotalAtExtendedEnd : first.TotalAtT2;
                var secondOutput = extended ? second.TotalAtExtendedEnd : second.TotalAtT2;
                if (firstOutput == secondOutput && first.ReturnDelayMs == second.ReturnDelayMs)
                {
                    ambiguous = true;
                    return null;
                }
            }

            return better[0];
        }

        private bool HasMechanicSample(BlackMageContinuationMechanic mechanic)
        {
            if (mechanic.SampleAtMs >= _t2)
                return false;
            if (mechanic.SampleAtMs > _scenario!.TrustedUntilMs || mechanic.SampleAtMs > _scenario.AxisCoverageEndMs)
                return false;
            return _scenario.FightEndMs == long.MaxValue || mechanic.SampleAtMs <= _scenario.FightEndMs;
        }

        private BlackMageContinuationResult Fail(BlackMageContinuationReason reason) =>
            new()
            {
                Decision = BlackMageContinuationDecision.Unverified,
                Reason = reason,
                SelectedFirstStep = _baseline,
                Seed = _scenario?.Seed ?? 0,
                StartMs = _start,
                T = _t,
                T2 = _t2,
                EvaluationEndMs = _evaluationEnd,
                StabilityChecked = _stabilitySample,
                ExpandedNodes = _expanded,
                NodeBudget = _budget,
                Paths = [],
                Rejections = _rejections.ToArray(),
            };

        private BlackMageContinuationResult BuildResult(
            BlackMageContinuationDecision decision,
            BlackMageContinuationReason reason,
            BlackMageContinuationPath? selectedPath)
        {
            var paths = _paths.Select(BuildPath).ToArray();

            var selectedState = selectedPath is null
                ? _paths.Find(static p => p.IsBaseline)
                : _paths.Find(p => p.IsBaseline == selectedPath.IsBaseline
                    && string.Equals(p.FirstStep.ActionKey, selectedPath.FirstActionKey, StringComparison.Ordinal));
            var selectedStep = selectedState?.FirstStep ?? _baseline;

            return new BlackMageContinuationResult
            {
                Decision = decision,
                Reason = reason,
                SelectedFirstStep = selectedStep,
                Seed = _scenario?.Seed ?? 0,
                StartMs = _start,
                T = _t,
                T2 = _t2,
                EvaluationEndMs = _evaluationEnd,
                StabilityChecked = _stabilitySample,
                ExpandedNodes = _expanded,
                NodeBudget = _budget,
                Paths = paths,
                Rejections = _rejections.ToArray(),
            };
        }
    }

    /// <summary>单条候选路径的可变展开状态（与结果 DTO 分离，供按深度轮转推进）。</summary>
    private sealed class PathState
    {
        public bool IsBaseline;
        public BlackMageContinuationFirstStep FirstStep = new();
        public BlackMageContinuationState State = new();
        public List<BlackMageContinuationStepRecord> Steps = [];
        public BlackMageContinuationRejection Rejection;
        public bool Missing;
        public bool Malformed;
        public long ReturnDelayMs;
        public int NodeCount;
        public bool Stopped => Missing || Malformed || Rejection != BlackMageContinuationRejection.None;
    }

    private static long SafeAdd(long left, long right)
    {
        if (right > 0 && left > long.MaxValue - right)
            return long.MaxValue;
        return left + right;
    }
}
