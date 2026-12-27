using System.Text;

namespace AEAssist4.CombatRoutine.Tests.Collaboration.Coverage;

/// <summary>
/// §8.1 覆盖证明观察器：按 caseId/variant/seed/opportunityId 汇总观察，按机会令牌去重，
/// 区分直接注入提示与生产感知后职业消费，并给出通过/失败/未验证的门禁结论。
/// 正例缺少必需输入或没有合法机会记未验证；条件满足却未执行应有分支记失败；两者都阻止放行。
/// </summary>
public sealed class CollaborationCoverageObserver
{
    private readonly List<CoverageExpectation> _expectations = [];
    private readonly List<CoverageObservation> _observations = [];

    public CollaborationCoverageObserver(IEnumerable<CoverageExpectation> expectations)
    {
        ArgumentNullException.ThrowIfNull(expectations);
        foreach (var expectation in expectations)
        {
            ArgumentNullException.ThrowIfNull(expectation);
            if (_expectations.Any(e => e.CaseId == expectation.CaseId && e.OpportunityId == expectation.OpportunityId))
                throw new InvalidOperationException($"Duplicate coverage expectation: {expectation.KeyText}");
            _expectations.Add(expectation);
        }
    }

    public IReadOnlyList<CoverageExpectation> Expectations => _expectations;

    public IReadOnlyList<CoverageObservation> Observations => _observations;

    /// <summary>登记一次观察；未事先声明的机会直接拒绝，避免临时补声明凑通过。</summary>
    public void Observe(CoverageObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if (!_expectations.Any(e => e.CaseId == observation.CaseId && e.OpportunityId == observation.OpportunityId))
            throw new InvalidOperationException($"Observation has no declared expectation: {observation.CaseId}/{observation.OpportunityId}");
        _observations.Add(observation);
    }

    /// <summary>对指定键求门禁结论；未记录任何观察时返回未验证而非通过。</summary>
    public CoverageGateResult GateFor(string caseId, string variant, int seed, string opportunityId)
    {
        var expectation = _expectations.SingleOrDefault(e => e.CaseId == caseId && e.OpportunityId == opportunityId)
            ?? throw new InvalidOperationException($"No declared coverage expectation: {caseId}/{opportunityId}");
        var matching = _observations
            .Where(o => o.CaseId == caseId && o.OpportunityId == opportunityId && o.Variant == variant && o.Seed == seed)
            .ToList();
        var record = BuildRecord(expectation, variant, seed, matching);
        return Evaluate(expectation, record);
    }

    /// <summary>门禁未通过时抛出，供正例直接断言；未验证与失败一样阻止放行。</summary>
    public CoverageGateResult AssertPassed(string caseId, string variant, int seed, string opportunityId)
    {
        var gate = GateFor(caseId, variant, seed, opportunityId);
        if (!gate.Passed)
            throw new CoverageGateException(gate);
        return gate;
    }

    /// <summary>汇总所有已记录样本的覆盖记录（不含完全未观测的声明项；后者用 <see cref="GateFor"/> 查看）。</summary>
    public IReadOnlyList<CoverageRecord> Records()
    {
        var records = new List<CoverageRecord>();
        foreach (var expectation in _expectations)
        {
            var matching = _observations
                .Where(o => o.CaseId == expectation.CaseId && o.OpportunityId == expectation.OpportunityId)
                .GroupBy(o => (o.Variant, o.Seed));
            foreach (var group in matching)
                records.Add(BuildRecord(expectation, group.Key.Variant, group.Key.Seed, group.ToList()));
        }
        return records;
    }

    /// <summary>渲染 §8.1 报告行；未观测的声明项以“未验证”出现，绝不隐去。</summary>
    public string RenderReport()
    {
        var builder = new StringBuilder();
        var records = Records();
        foreach (var expectation in _expectations)
        {
            var observed = records
                .Where(r => r.Key.CaseId == expectation.CaseId && r.Key.OpportunityId == expectation.OpportunityId)
                .ToList();
            if (observed.Count == 0)
            {
                var gate = GateFor(expectation.CaseId, "<unobserved>", 0, expectation.OpportunityId);
                builder.Append(gate.Verdict.ToString().ToUpperInvariant())
                    .Append(" | ").Append(expectation.KeyText)
                    .Append(" | observer=").Append(expectation.RequiredObserver)
                    .Append(" | ").Append(gate.Reason)
                    .AppendLine();
                continue;
            }

            foreach (var record in observed)
                builder.AppendLine(RenderRecord(expectation, record));
        }
        return builder.ToString();
    }

    private string RenderRecord(CoverageExpectation expectation, CoverageRecord record)
    {
        var gate = Evaluate(expectation, record);
        var observed = record.ObservedResults.Count == 0 ? "<none>" : string.Join(",", record.ObservedResults);
        return $"{gate.Verdict.ToString().ToUpperInvariant()} | {record.Key} | observer={record.Observer} | state={record.State} | "
            + $"opportunities={record.OpportunityCount} frames={record.FrameCount} | expected={expectation.ExpectedResult} | observed={observed} | {gate.Reason}";
    }

    private static CoverageRecord BuildRecord(
        CoverageExpectation expectation,
        string variant,
        int seed,
        IReadOnlyList<CoverageObservation> observations)
    {
        var key = new CoverageKey(expectation.CaseId, variant, seed, expectation.OpportunityId);
        if (observations.Count == 0)
        {
            return new CoverageRecord(
                key,
                expectation.RequiredObserver,
                CoverageState.InputNotSupplied,
                OpportunityCount: 0,
                FrameCount: 0,
                SuppliedCount: 0,
                ConditionMetCount: 0,
                TriggeredCount: 0,
                MatchedCount: 0,
                ForbiddenObserved: false,
                expectation.ExpectedResult,
                [],
                "未记录到任何观察帧");
        }

        // 同一机会（同一 OpportunityToken）在同一窗口连跑多帧只算一次机会；帧数仅作分母。
        var tokens = observations
            .GroupBy(o => o.OpportunityToken.Length == 0 ? $"frame:{o.FrameIndex}" : o.OpportunityToken)
            .Select(g => g.ToList())
            .ToList();

        var supplied = 0;
        var conditionMet = 0;
        var triggered = 0;
        var matched = 0;
        var forbidden = false;
        var observedResults = new List<string>();
        var details = new List<string>();

        foreach (var token in tokens)
        {
            if (token.Any(o => o.InputSupplied)) supplied++;
            if (token.Any(o => o.ConditionMet)) conditionMet++;
            if (token.Any(o => o.Triggered)) triggered++;
            if (token.Any(o => o.ResultMatched)) matched++;

            foreach (var observation in token)
            {
                if (!string.IsNullOrEmpty(observation.ObservedResult))
                    observedResults.Add(observation.ObservedResult);
                if (expectation.ForbiddenResults.Contains(observation.ObservedResult, StringComparer.Ordinal))
                    forbidden = true;
                if (!string.IsNullOrWhiteSpace(observation.Detail))
                    details.Add(observation.Detail);
            }
        }

        var state = matched == tokens.Count && tokens.Count > 0
            ? CoverageState.ResultMatched
            : triggered > 0
                ? CoverageState.Triggered
                : conditionMet > 0
                    ? CoverageState.ConditionMetNotTriggered
                    : supplied > 0
                        ? CoverageState.ConditionNotMet
                        : CoverageState.InputNotSupplied;

        return new CoverageRecord(
            key,
            observations[0].Observer,
            state,
            OpportunityCount: tokens.Count,
            FrameCount: observations.Count,
            SuppliedCount: supplied,
            ConditionMetCount: conditionMet,
            TriggeredCount: triggered,
            MatchedCount: matched,
            ForbiddenObserved: forbidden,
            expectation.ExpectedResult,
            observedResults.Distinct(StringComparer.Ordinal).ToList(),
            string.Join(" | ", details.Distinct(StringComparer.Ordinal)));
    }

    private static CoverageGateResult Evaluate(CoverageExpectation expectation, CoverageRecord record)
    {
        if (record.OpportunityCount == 0)
            return new CoverageGateResult(record.Key, expectation.RequiredObserver, CoverageVerdict.Unverified,
                CoverageState.InputNotSupplied, "未观测到声明机会（未验证，阻止放行）", record);

        if (record.Observer != expectation.RequiredObserver)
            return new CoverageGateResult(record.Key, expectation.RequiredObserver, CoverageVerdict.Unverified, record.State,
                $"观察者不匹配：记录={record.Observer}，要求={expectation.RequiredObserver}；仅有非端到端/合成注入证据不算通过", record);

        if (record.SuppliedCount == 0)
            return new CoverageGateResult(record.Key, expectation.RequiredObserver, CoverageVerdict.Unverified,
                CoverageState.InputNotSupplied, "输入未供给：必需的提示/帧/感知输入未同时出现（未验证，阻止放行）", record);

        if (record.ConditionMetCount == 0)
            return new CoverageGateResult(record.Key, expectation.RequiredObserver, CoverageVerdict.Unverified,
                CoverageState.ConditionNotMet, "条件不成立：未形成合法机会（无合法目标或前提不成立），不能凭结果为零通过", record);

        if (record.ForbiddenObserved)
            return new CoverageGateResult(record.Key, expectation.RequiredObserver, CoverageVerdict.Failed, record.State,
                $"命中禁止结果：应为 {expectation.ExpectedResult}，实际 {string.Join(",", record.ObservedResults)}", record);

        if (record.MatchedCount == record.OpportunityCount)
            return new CoverageGateResult(record.Key, expectation.RequiredObserver, CoverageVerdict.Passed,
                CoverageState.ResultMatched, $"已触发且结果匹配：{expectation.ExpectedResult}", record);

        return new CoverageGateResult(record.Key, expectation.RequiredObserver, CoverageVerdict.Failed, record.State,
            $"条件已满足但未执行应有分支或结果不匹配：应为 {expectation.ExpectedResult}，实际 {string.Join(",", record.ObservedResults)}", record);
    }
}
