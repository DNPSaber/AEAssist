using System.Text.Json.Serialization;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay.Optimize;

/// <summary>单组控制变量实验配置（用于三轴矩阵跑分）。</summary>
public sealed record MatrixVariantSpec(
    string Label,
    TriEngineReplayOptions Options,
    bool IsHoldout = false);

/// <summary>单场战斗回放评分卡摘要（持久化于矩阵报告 JSON）。</summary>
public sealed record FightScorecardSummary
{
    /// <summary>战斗唯一标识。</summary>
    [JsonPropertyName("fightId")]
    public string FightId { get; init; } = string.Empty;

    /// <summary>原 0 死亡真人职业名称。</summary>
    [JsonPropertyName("ghostJob")]
    public string GhostJob { get; init; } = string.Empty;

    /// <summary>替身职业名称。</summary>
    [JsonPropertyName("substituteJob")]
    public string SubstituteJob { get; init; } = string.Empty;

    /// <summary>是否为同职能/同法系对照。</summary>
    [JsonPropertyName("isSameRole")]
    public bool IsSameRole { get; init; }

    /// <summary>可规避非预期受击次数。</summary>
    [JsonPropertyName("unplannedHits")]
    public int UnplannedHits { get; init; }

    /// <summary>致死违例次数。</summary>
    [JsonPropertyName("fatalViolations")]
    public int FatalViolations { get; init; }

    /// <summary>非紧急主动移动造成的读条打断次数。</summary>
    [JsonPropertyName("unforcedInterrupts")]
    public int UnforcedInterrupts { get; init; }

    /// <summary>总读条打断次数。</summary>
    [JsonPropertyName("totalInterrupts")]
    public int TotalInterrupts { get; init; }

    /// <summary>累计移动距离（yalms）。</summary>
    [JsonPropertyName("moveDist")]
    public double MoveDist { get; init; }

    /// <summary>黑魔纹空间加速效率（0.0..1.0）。</summary>
    [JsonPropertyName("llHasteEff")]
    public double LlHasteEff { get; init; } = 1.0;

    /// <summary>原始每秒有效威力（未扣受击惩罚）。</summary>
    [JsonPropertyName("epps")]
    public double Epps { get; init; }

    /// <summary>计入非预期受击伤害降低/致死惩罚后的生存校正每秒有效威力。</summary>
    [JsonPropertyName("survivalAdjustedEpps")]
    public double SurvivalAdjustedEpps { get; init; }

    /// <summary>活跃空间危险原语帧占比（0.0..1.0）。</summary>
    [JsonPropertyName("hazardFrameRatio")]
    public double HazardFrameRatio { get; init; }

    /// <summary>相对真人 GCD 差值（替身 - 真人）。</summary>
    [JsonPropertyName("deltaGcdVsGhost")]
    public int DeltaGcdVsGhost { get; init; }

    /// <summary>回放宿主压制移动请求的帧数。</summary>
    [JsonPropertyName("harnessSuppressedMoveFrames")]
    public long HarnessSuppressedMoveFrames { get; init; }
}

/// <summary>单组实验在多场剧本上的聚合帕累托评分（V2.0 BLM 炮台 CVaR-20% 指标）。</summary>
public sealed record MatrixVariantSummary
{
    /// <summary>实验方案标签。</summary>
    [JsonPropertyName("label")]
    public string Label { get; init; } = string.Empty;

    /// <summary>是否为 Holdout 验证集结果。</summary>
    [JsonPropertyName("isHoldout")]
    public bool IsHoldout { get; init; }

    /// <summary>是否全数通过生存硬门禁（零非预期受击且零致死违例）。</summary>
    [JsonPropertyName("allSurvived")]
    public bool AllSurvived { get; init; }

    /// <summary>总非预期受击次数。</summary>
    [JsonPropertyName("totalUnplannedHits")]
    public int TotalUnplannedHits { get; init; }

    /// <summary>总致死违例数。</summary>
    [JsonPropertyName("totalFatalViolations")]
    public int TotalFatalViolations { get; init; }

    /// <summary>非紧急主动移动造成的读条打断总数。</summary>
    [JsonPropertyName("totalUnforcedCastInterrupts")]
    public int TotalUnforcedCastInterrupts { get; init; }

    /// <summary>是否存在任意场次时间轴脚本发生熔断跳闸。</summary>
    [JsonPropertyName("anyScriptTripped")]
    public bool AnyScriptTripped { get; init; }

    /// <summary>所有需脚本场次是否均成功加载时间轴脚本。</summary>
    [JsonPropertyName("allScriptsLoaded")]
    public bool AllScriptsLoaded { get; init; } = true;

    /// <summary>总浪费位移次数（落地进活跃危险区）。</summary>
    [JsonPropertyName("totalWastedDisplacements")]
    public int TotalWastedDisplacements { get; init; }

    /// <summary>最差 20% 场次的平均每秒有效威力（CVaR-20%）。</summary>
    [JsonPropertyName("cvar20EffectivePotencyPerSec")]
    public double Cvar20EffectivePotencyPerSec { get; init; }

    /// <summary>平均每秒有效威力（零方差加权）。</summary>
    [JsonPropertyName("meanEffectivePotencyPerSec")]
    public double MeanEffectivePotencyPerSec { get; init; }

    /// <summary>计入非预期受击伤害降低/致死惩罚后的最差 20% 场次生存校正 EPPS（CVaR-20%）。</summary>
    [JsonPropertyName("cvar20SurvivalAdjustedEpps")]
    public double Cvar20SurvivalAdjustedEpps { get; init; }

    /// <summary>计入非预期受击伤害降低/致死惩罚后的平均生存校正 EPPS。</summary>
    [JsonPropertyName("meanSurvivalAdjustedEpps")]
    public double MeanSurvivalAdjustedEpps { get; init; }

    /// <summary>黑魔纹激活期间处于 3.0y 圈内享受到加速的平均占比。</summary>
    [JsonPropertyName("meanLeyLinesHasteEfficiency")]
    public double MeanLeyLinesHasteEfficiency { get; init; } = 1.0;

    /// <summary>整场保持静止的平均帧占比。</summary>
    [JsonPropertyName("meanStationaryTimeRatio")]
    public double MeanStationaryTimeRatio { get; init; }

    /// <summary>累计总移动距离（yalms）。</summary>
    [JsonPropertyName("totalMoveDistanceYalms")]
    public double TotalMoveDistanceYalms { get; init; }

    /// <summary>平均 GCD 运转率。</summary>
    [JsonPropertyName("meanActiveGcdUptime")]
    public double MeanActiveGcdUptime { get; init; }

    /// <summary>平均减伤覆盖率。</summary>
    [JsonPropertyName("meanMitigationCoverageRate")]
    public double MeanMitigationCoverageRate { get; init; }

    /// <summary>总读条打断次数。</summary>
    [JsonPropertyName("totalCastInterrupts")]
    public int TotalCastInterrupts { get; init; }

    /// <summary>平均相对真人 GCD 差值（全部混合职业场次）。</summary>
    [JsonPropertyName("meanDeltaGcdVsGhost")]
    public double MeanDeltaGcdVsGhost { get; init; }

    /// <summary>平均相对真人 GCD 差值（仅同职能/同法系对照场次）。</summary>
    [JsonPropertyName("meanDeltaGcdSameRole")]
    public double? MeanDeltaGcdSameRole { get; init; }

    /// <summary>同职能/同法系对照场次数量。</summary>
    [JsonPropertyName("sameRoleFightCount")]
    public int SameRoleFightCount { get; init; }

    /// <summary>平均相对真人 GCD 差值（仅跨职能对照场次）。</summary>
    [JsonPropertyName("meanDeltaGcdCrossRole")]
    public double? MeanDeltaGcdCrossRole { get; init; }

    /// <summary>跨职能对照场次数量。</summary>
    [JsonPropertyName("crossRoleFightCount")]
    public int CrossRoleFightCount { get; init; }

    /// <summary>参与评测的剧本/场景数。</summary>
    [JsonPropertyName("tapeCount")]
    public int TapeCount { get; init; }

    /// <summary>单场战斗回放评分卡明细列表。</summary>
    [JsonPropertyName("fightScorecards")]
    public IReadOnlyList<FightScorecardSummary> FightScorecards { get; init; } = [];

    /// <summary>对应的 Holdout 评测汇总（仅 train-holdout 模式填充）。</summary>
    [JsonPropertyName("holdoutSummary")]
    public MatrixVariantSummary? HoldoutSummary { get; init; }

    /// <summary>泛化差距：(trainMeanEpps - holdoutMeanEpps) / trainMeanEpps。</summary>
    [JsonPropertyName("generalizationGap")]
    public double? GeneralizationGap { get; init; }

    /// <summary>是否触发过拟合或 Holdout 硬门禁告警（拒绝晋升）。</summary>
    [JsonPropertyName("overfitAlert")]
    public bool OverfitAlert { get; init; }

    /// <summary>拒绝晋升原因（若有）。</summary>
    [JsonPropertyName("rejectionReason")]
    public string? RejectionReason { get; init; }
}

/// <summary>交叉验证单折报告。</summary>
public sealed record CrossValidationFoldReport
{
    /// <summary>折号（0-indexed）。</summary>
    [JsonPropertyName("foldIndex")]
    public int FoldIndex { get; init; }

    /// <summary>训练集样本数。</summary>
    [JsonPropertyName("trainCount")]
    public int TrainCount { get; init; }

    /// <summary>验证集样本数。</summary>
    [JsonPropertyName("holdoutCount")]
    public int HoldoutCount { get; init; }

    /// <summary>本折获胜方案标签。</summary>
    [JsonPropertyName("winnerLabel")]
    public string WinnerLabel { get; init; } = string.Empty;

    /// <summary>本折泛化差距。</summary>
    [JsonPropertyName("generalizationGap")]
    public double GeneralizationGap { get; init; }

    /// <summary>本折是否触发过拟合告警。</summary>
    [JsonPropertyName("overfitAlert")]
    public bool OverfitAlert { get; init; }
}

/// <summary>Holdout 扰动场景规约（用于在终审验证集上施加确定性队友对抗扰动）。</summary>
public sealed record HoldoutPerturbationCase(
    string Label,
    AllyPerturbationSpec Spec);

/// <summary>三轴控制变量矩阵跑分报告。</summary>
public sealed record TriAxisMatrixReport
{
    /// <summary>被迭代的变量轴名称（acr / timeline / strategy）。</summary>
    [JsonPropertyName("axis")]
    public string Axis { get; init; } = "strategy";

    /// <summary>评估模式（standard / train-holdout / k-fold-cv）。</summary>
    [JsonPropertyName("evaluationMode")]
    public string EvaluationMode { get; init; } = "standard";

    /// <summary>最优帕累托获胜方案标签。</summary>
    [JsonPropertyName("winnerLabel")]
    public string WinnerLabel { get; init; } = string.Empty;

    /// <summary>获胜判定原因。</summary>
    [JsonPropertyName("winnerReason")]
    public string WinnerReason { get; init; } = string.Empty;

    /// <summary>是否允许晋升（无过拟合且 Holdout 硬门禁全过时为 true）。</summary>
    [JsonPropertyName("promoted")]
    public bool Promoted { get; init; } = true;

    /// <summary>是否触发过拟合或 Holdout 门禁告警。</summary>
    [JsonPropertyName("overfitAlert")]
    public bool OverfitAlert { get; init; }

    /// <summary>获胜方案泛化差距（(train - holdout) / train）。</summary>
    [JsonPropertyName("generalizationGap")]
    public double? GeneralizationGap { get; init; }

    /// <summary>全部方案按 V2.0 帕累托优先级排序后的汇总。</summary>
    [JsonPropertyName("variants")]
    public IReadOnlyList<MatrixVariantSummary> Variants { get; init; } = [];

    /// <summary>交叉验证各折明细（仅 k-fold-cv 模式填充）。</summary>
    [JsonPropertyName("cvFolds")]
    public IReadOnlyList<CrossValidationFoldReport> CvFolds { get; init; } = [];
}

/// <summary>
/// 三轴联合优化与矩阵跑分器：
/// 支持标准矩阵评测、<c>Train/Holdout</c> 防过拟合门禁与 <c>K-Fold</c> 交叉验证；
/// 采用 V2.0 BLM 炮台 CVaR-20% 严格帕累托字典序进行多目标比较。
/// </summary>
public sealed class TriAxisMatrixRunner
{
    /// <summary>最大允许泛化差距阈值（超过 3.0% 触发过拟合告警拒绝晋升）。</summary>
    public const double MaxGeneralizationGap = 0.03;

    /// <summary>单次可规避非预期受击对应的伤害降低惩罚系数（约 10%）。</summary>
    public const double UnplannedHitPenaltyRate = 0.10;

    /// <summary>单次致死违例对应的惩罚系数（约 35%）。</summary>
    public const double FatalViolationPenaltyRate = 0.35;

    /// <summary>计算计入非预期受击/致死违例惩罚后的生存校正 EPPS。</summary>
    public static double ComputeSurvivalAdjustedEpps(double rawEpps, int unplannedHits, int fatalViolations)
    {
        if (rawEpps <= 0.0)
            return 0.0;
        var clampedFatal = Math.Max(0, fatalViolations);
        var nonFatalHits = Math.Max(0, unplannedHits - clampedFatal);
        var mult = Math.Pow(1.0 - UnplannedHitPenaltyRate, nonFatalHits)
            * Math.Pow(1.0 - FatalViolationPenaltyRate, clampedFatal);
        return rawEpps * mult;
    }

    private readonly TriEngineReplayRunner _runner;
    private readonly Func<EncounterTape, TriEngineReplayOptions, TriEngineReplayReport>? _customExecutor;

    /// <summary>构造默认矩阵跑分器。</summary>
    public TriAxisMatrixRunner(TriEngineReplayRunner? runner = null)
    {
        _runner = runner ?? new TriEngineReplayRunner();
    }

    /// <summary>构造注入自定义回放执行器的确定性测试跑分器。</summary>
    public TriAxisMatrixRunner(Func<EncounterTape, TriEngineReplayOptions, TriEngineReplayReport> customExecutor)
    {
        ArgumentNullException.ThrowIfNull(customExecutor);
        _runner = new TriEngineReplayRunner();
        _customExecutor = customExecutor;
    }

    /// <summary>执行标准控制变量矩阵评测并返回 V2.0 帕累托排序报告。</summary>
    public TriAxisMatrixReport Run(
        string axis,
        IReadOnlyList<EncounterTape> tapes,
        IReadOnlyList<MatrixVariantSpec> variants)
    {
        ArgumentNullException.ThrowIfNull(tapes);
        ArgumentNullException.ThrowIfNull(variants);
        if (tapes.Count == 0)
            throw new ArgumentException("At least one EncounterTape is required.", nameof(tapes));
        if (variants.Count == 0)
            throw new ArgumentException("At least one MatrixVariantSpec is required.", nameof(variants));

        var summaries = new List<MatrixVariantSummary>(variants.Count);
        foreach (var variant in variants)
        {
            var requireTimelineScript = RequiresTimelineScript(variant.Options);
            var reports = RunBatch(tapes, variant.Options);
            summaries.Add(Aggregate(variant.Label, reports, isHoldout: variant.IsHoldout, requireTimelineScript));
        }

        summaries.Sort(CompareParetoV2);
        var winner = summaries[0];
        var promoted = EvaluateHardGateFailure(winner, "train") is null;
        var reason = promoted
            ? "survived+best-pareto-v2"
            : "hard-gate-failed-best-available";

        return new TriAxisMatrixReport
        {
            Axis = axis,
            EvaluationMode = "standard",
            WinnerLabel = winner.Label,
            WinnerReason = reason,
            Promoted = promoted,
            OverfitAlert = false,
            Variants = summaries,
        };
    }

    /// <summary>
    /// 执行严格隔离的 Train / Holdout 双阶段验证：
    /// Stage 1 仅基于 <paramref name="trainTapes"/> 排序选型；
    /// Stage 2 在 <paramref name="holdoutTapes"/>（叠加可选队友对抗扰动）上独立终审并校验 3% 泛化差距与硬门禁。
    /// </summary>
    public TriAxisMatrixReport RunTrainHoldout(
        string axis,
        IReadOnlyList<EncounterTape> trainTapes,
        IReadOnlyList<EncounterTape> holdoutTapes,
        IReadOnlyList<MatrixVariantSpec> variants,
        IReadOnlyList<HoldoutPerturbationCase>? holdoutPerturbations = null)
    {
        ArgumentNullException.ThrowIfNull(trainTapes);
        ArgumentNullException.ThrowIfNull(holdoutTapes);
        ArgumentNullException.ThrowIfNull(variants);
        if (trainTapes.Count == 0)
            throw new ArgumentException("At least one training EncounterTape is required.", nameof(trainTapes));
        if (holdoutTapes.Count == 0)
            throw new ArgumentException("At least one holdout EncounterTape is required.", nameof(holdoutTapes));
        if (variants.Count == 0)
            throw new ArgumentException("At least one MatrixVariantSpec is required.", nameof(variants));

        var results = new List<MatrixVariantSummary>(variants.Count);
        foreach (var variant in variants)
        {
            var requireTimelineScript = RequiresTimelineScript(variant.Options);
            var trainReports = RunBatch(trainTapes, variant.Options);
            var trainSummary = Aggregate(variant.Label, trainReports, isHoldout: false, requireTimelineScript);

            var holdoutReports = RunBatch(holdoutTapes, variant.Options);
            if (holdoutPerturbations is { Count: > 0 })
            {
                foreach (var p in holdoutPerturbations)
                {
                    var pOpts = CloneWithPerturbation(variant.Options, p.Spec);
                    holdoutReports.AddRange(RunBatch(holdoutTapes, pOpts));
                }
            }

            var holdoutSummary = Aggregate(variant.Label, holdoutReports, isHoldout: true, requireTimelineScript);
            var gap = ComputeGeneralizationGap(trainSummary.MeanEffectivePotencyPerSec, holdoutSummary.MeanEffectivePotencyPerSec);
            var (overfit, rejectReason) = EvaluateHoldoutGate(holdoutSummary, gap);

            results.Add(trainSummary with
            {
                HoldoutSummary = holdoutSummary,
                GeneralizationGap = gap,
                OverfitAlert = overfit,
                RejectionReason = rejectReason,
            });
        }

        // Stage 1 严格仅使用训练集评分排序，杜绝依据 Holdout 反向调序。
        results.Sort(CompareParetoV2);
        var winner = results[0];
        var holdoutFailure = winner.HoldoutSummary is not null
            ? EvaluateHardGateFailure(winner.HoldoutSummary, "holdout")
            : null;
        var trainFailure = EvaluateHardGateFailure(winner, "train");
        var promoted = !winner.OverfitAlert && holdoutFailure is null && trainFailure is null;
        var winnerReason = winner.OverfitAlert
            ? winner.RejectionReason ?? "overfit-alert"
            : holdoutFailure ?? trainFailure ?? "train-selected+holdout-verified";

        return new TriAxisMatrixReport
        {
            Axis = axis,
            EvaluationMode = "train-holdout",
            WinnerLabel = winner.Label,
            WinnerReason = winnerReason,
            Promoted = promoted,
            OverfitAlert = winner.OverfitAlert,
            GeneralizationGap = winner.GeneralizationGap,
            Variants = results,
        };
    }

    /// <summary>执行 K 折交叉验证（默认 5 折），缓存单场仿真结果避免重复计算。</summary>
    public TriAxisMatrixReport RunCrossValidation(
        string axis,
        IReadOnlyList<EncounterTape> tapes,
        IReadOnlyList<MatrixVariantSpec> variants,
        int folds = 5)
    {
        ArgumentNullException.ThrowIfNull(tapes);
        ArgumentNullException.ThrowIfNull(variants);
        if (folds < 2)
            throw new ArgumentOutOfRangeException(nameof(folds), "folds must be at least 2.");
        if (tapes.Count < folds)
            throw new ArgumentException($"At least {folds} EncounterTapes are required for {folds}-fold cross-validation.", nameof(tapes));
        if (variants.Count == 0)
            throw new ArgumentException("At least one MatrixVariantSpec is required.", nameof(variants));

        // 预先执行并缓存 (variantIdx, tapeIdx) 回放结果。
        var matrix = new TriEngineReplayReport[variants.Count][];
        for (var v = 0; v < variants.Count; v++)
        {
            var row = new TriEngineReplayReport[tapes.Count];
            for (var t = 0; t < tapes.Count; t++)
                row[t] = ExecuteOne(tapes[t], variants[v].Options);
            matrix[v] = row;
        }

        var foldReports = new List<CrossValidationFoldReport>(folds);
        var perVariantTrainGaps = Enumerable.Range(0, variants.Count).Select(_ => new List<double>(folds)).ToArray();
        var perVariantOverfit = new bool[variants.Count];
        var perVariantRejectReason = new string?[variants.Count];

        for (var f = 0; f < folds; f++)
        {
            var foldSummaries = new List<MatrixVariantSummary>(variants.Count);
            var trainCount = 0;
            var holdoutCount = 0;

            for (var v = 0; v < variants.Count; v++)
            {
                var trainList = new List<TriEngineReplayReport>(tapes.Count);
                var holdoutList = new List<TriEngineReplayReport>(tapes.Count / folds + 1);
                for (var t = 0; t < tapes.Count; t++)
                {
                    if (t % folds == f)
                        holdoutList.Add(matrix[v][t]);
                    else
                        trainList.Add(matrix[v][t]);
                }

                trainCount = trainList.Count;
                holdoutCount = holdoutList.Count;

                var requireTimelineScript = RequiresTimelineScript(variants[v].Options);
                var tr = Aggregate(variants[v].Label, trainList, isHoldout: false, requireTimelineScript);
                var ho = Aggregate(variants[v].Label, holdoutList, isHoldout: true, requireTimelineScript);
                var gap = ComputeGeneralizationGap(tr.MeanEffectivePotencyPerSec, ho.MeanEffectivePotencyPerSec);
                var (overfit, rejectReason) = EvaluateHoldoutGate(ho, gap);

                perVariantTrainGaps[v].Add(gap);
                if (overfit)
                {
                    perVariantOverfit[v] = true;
                    perVariantRejectReason[v] ??= $"fold{f}:{rejectReason}";
                }

                foldSummaries.Add(tr with
                {
                    HoldoutSummary = ho,
                    GeneralizationGap = gap,
                    OverfitAlert = overfit,
                    RejectionReason = rejectReason,
                });
            }

            foldSummaries.Sort(CompareParetoV2);
            var fw = foldSummaries[0];
            foldReports.Add(new CrossValidationFoldReport
            {
                FoldIndex = f,
                TrainCount = trainCount,
                HoldoutCount = holdoutCount,
                WinnerLabel = fw.Label,
                GeneralizationGap = fw.GeneralizationGap ?? 0.0,
                OverfitAlert = fw.OverfitAlert,
            });
        }

        var overallSummaries = new List<MatrixVariantSummary>(variants.Count);
        for (var v = 0; v < variants.Count; v++)
        {
            var agg = Aggregate(variants[v].Label, matrix[v], isHoldout: false, RequiresTimelineScript(variants[v].Options));
            var meanGap = perVariantTrainGaps[v].Average();
            overallSummaries.Add(agg with
            {
                GeneralizationGap = meanGap,
                OverfitAlert = perVariantOverfit[v],
                RejectionReason = perVariantRejectReason[v],
            });
        }

        overallSummaries.Sort(CompareParetoV2);
        var winner = overallSummaries[0];
        var cvFailure = EvaluateHardGateFailure(winner, "cv");
        var promoted = !winner.OverfitAlert && cvFailure is null;
        var winnerReason = winner.OverfitAlert
            ? winner.RejectionReason ?? "cv-overfit-alert"
            : cvFailure ?? "cv-verified";

        return new TriAxisMatrixReport
        {
            Axis = axis,
            EvaluationMode = $"{folds}-fold-cv",
            WinnerLabel = winner.Label,
            WinnerReason = winnerReason,
            Promoted = promoted,
            OverfitAlert = winner.OverfitAlert,
            GeneralizationGap = winner.GeneralizationGap,
            Variants = overallSummaries,
            CvFolds = foldReports,
        };
    }

    /// <summary>
    /// V2.0 BLM 炮台 CVaR-20% 严格帕累托字典序比较器：
    /// <c>AllSurvived</c> → <c>UnforcedCastInterrupts == 0</c> → <c>!AnyScriptTripped</c> →
    /// <c>UnplannedHits</c> → <c>Fatal</c> → <c>WastedDisplacements</c> → <c>Cvar20Epps</c> →
    /// <c>MeanEpps</c> → <c>LeyLinesHasteEff</c> → <c>StationaryRatio</c> → <c>MoveDist</c>。
    /// </summary>
    public static int CompareParetoV2(MatrixVariantSummary a, MatrixVariantSummary b)
    {
        var aSurvived = IsCleanSurvival(a);
        var bSurvived = IsCleanSurvival(b);
        var c = bSurvived.CompareTo(aSurvived);
        if (c != 0) return c;
        c = (b.TotalUnforcedCastInterrupts == 0).CompareTo(a.TotalUnforcedCastInterrupts == 0);
        if (c != 0) return c;
        c = (!b.AnyScriptTripped).CompareTo(!a.AnyScriptTripped);
        if (c != 0) return c;
        c = a.TotalUnplannedHits.CompareTo(b.TotalUnplannedHits);
        if (c != 0) return c;
        c = a.TotalFatalViolations.CompareTo(b.TotalFatalViolations);
        if (c != 0) return c;
        c = a.TotalWastedDisplacements.CompareTo(b.TotalWastedDisplacements);
        if (c != 0) return c;
        // 未通过生存硬门禁且已填充生存校正 EPPS 时，优先按生存校正 EPPS 比较。
        var bCvar = !bSurvived && b.Cvar20SurvivalAdjustedEpps > 0.0 ? b.Cvar20SurvivalAdjustedEpps : b.Cvar20EffectivePotencyPerSec;
        var aCvar = !aSurvived && a.Cvar20SurvivalAdjustedEpps > 0.0 ? a.Cvar20SurvivalAdjustedEpps : a.Cvar20EffectivePotencyPerSec;
        c = QuantizeDesc(bCvar, aCvar, 0.5);
        if (c != 0) return c;
        var bMean = !bSurvived && b.MeanSurvivalAdjustedEpps > 0.0 ? b.MeanSurvivalAdjustedEpps : b.MeanEffectivePotencyPerSec;
        var aMean = !aSurvived && a.MeanSurvivalAdjustedEpps > 0.0 ? a.MeanSurvivalAdjustedEpps : a.MeanEffectivePotencyPerSec;
        c = QuantizeDesc(bMean, aMean, 0.5);
        if (c != 0) return c;
        c = QuantizeDesc(b.MeanLeyLinesHasteEfficiency, a.MeanLeyLinesHasteEfficiency, 0.01);
        if (c != 0) return c;
        c = QuantizeDesc(b.MeanStationaryTimeRatio, a.MeanStationaryTimeRatio, 0.01);
        if (c != 0) return c;
        return QuantizeAsc(a.TotalMoveDistanceYalms, b.TotalMoveDistanceYalms, 0.5);
    }

    /// <summary>计算最差 20% 场次均值（CVaR-20%）。</summary>
    public static double ComputeCvar20(IReadOnlyList<double> values)
    {
        if (values is null || values.Count == 0)
            return 0.0;

        var sorted = values.OrderBy(static v => v).ToArray();
        var tailCount = Math.Max(1, (int)Math.Ceiling(0.20 * sorted.Length));
        double sum = 0.0;
        for (var i = 0; i < tailCount; i++)
            sum += sorted[i];
        return sum / tailCount;
    }

    /// <summary>将基础变体扩展为 <c>D4+D1..D3</c> 四视角置换矩阵。</summary>
    public static IReadOnlyList<MatrixVariantSpec> ExpandPerspectives(
        IReadOnlyList<MatrixVariantSpec> baseVariants,
        IReadOnlyList<PartyPosition>? positions = null)
    {
        ArgumentNullException.ThrowIfNull(baseVariants);
        var targetPositions = positions is { Count: > 0 }
            ? positions
            : [PartyPosition.D4, PartyPosition.D1, PartyPosition.D2, PartyPosition.D3];

        var expanded = new List<MatrixVariantSpec>(baseVariants.Count * targetPositions.Count);
        foreach (var v in baseVariants)
        {
            foreach (var pos in targetPositions)
            {
                expanded.Add(new MatrixVariantSpec(
                    $"{v.Label}:{pos}",
                    CloneWithPosition(v.Options, pos),
                    v.IsHoldout));
            }
        }

        return expanded;
    }

    /// <summary>构造 Holdout 默认 3 类确定性队友对抗扰动（0.8s 迟疑、错占槽位、关键前击杀搭档）。</summary>
    public static IReadOnlyList<HoldoutPerturbationCase> BuildDefaultHoldoutPerturbations(
        PartyPosition perspective = PartyPosition.D4,
        long killAllyAtMs = 60_000L)
    {
        var otherAlly = perspective == PartyPosition.D1 ? PartyPosition.D2 : PartyPosition.D1;
        var partnerAlly = perspective == PartyPosition.H1 ? PartyPosition.H2 : PartyPosition.H1;

        return
        [
            new HoldoutPerturbationCase(
                "lag-0.8s",
                new AllyPerturbationSpec { DelayAllySec = 0.8f }),
            new HoldoutPerturbationCase(
                "wrong-slot",
                new AllyPerturbationSpec { WrongSlotAllyPos = otherAlly }),
            new HoldoutPerturbationCase(
                "pre-key-ally-death",
                new AllyPerturbationSpec { KillAllyPosition = partnerAlly, KillAllyAtMs = Math.Max(1_000L, killAllyAtMs) }),
        ];
    }

    private List<TriEngineReplayReport> RunBatch(IReadOnlyList<EncounterTape> tapes, TriEngineReplayOptions options)
    {
        var list = new List<TriEngineReplayReport>(tapes.Count);
        foreach (var tape in tapes)
            list.Add(ExecuteOne(tape, options));
        return list;
    }

    private TriEngineReplayReport ExecuteOne(EncounterTape tape, TriEngineReplayOptions options) =>
        _customExecutor is not null
            ? _customExecutor(tape, options)
            : _runner.Run(tape, options);

    private static bool RequiresTimelineScript(TriEngineReplayOptions options) =>
        options.EnableTimeline && !string.IsNullOrWhiteSpace(options.JobTimelineJson);

    private static MatrixVariantSummary Aggregate(
        string label,
        IReadOnlyList<TriEngineReplayReport> reports,
        bool isHoldout,
        bool requireTimelineScript = false)
    {
        var totalHits = reports.Sum(static r => r.Scorecard.UnplannedHits);
        var totalFatal = reports.Sum(static r => r.Scorecard.FatalViolations);
        var totalUnforced = reports.Sum(static r => r.Scorecard.UnforcedCastInterrupts);
        var anyTripped = reports.Any(static r => r.TimelineScriptTripped);
        var allScriptsLoaded = requireTimelineScript
            ? reports.All(static r => r.TimelineLoaded && r.TimelineScriptLoaded)
            : reports.All(static r => !r.TimelineLoaded || r.TimelineScriptLoaded);
        var eppsValues = reports.Select(static r => r.Scorecard.EffectivePotencyPerSec).ToArray();
        var fightScorecards = reports.Select(static r =>
        {
            var isSameRole = IsSameRoleComparison(r);
            var adjustedEpps = ComputeSurvivalAdjustedEpps(
                r.Scorecard.EffectivePotencyPerSec,
                r.Scorecard.UnplannedHits,
                r.Scorecard.FatalViolations);
            return new FightScorecardSummary
            {
                FightId = r.FightKey,
                GhostJob = r.GhostComparison.GhostJob,
                SubstituteJob = r.GhostComparison.SubstituteJob,
                IsSameRole = isSameRole,
                UnplannedHits = r.Scorecard.UnplannedHits,
                FatalViolations = r.Scorecard.FatalViolations,
                UnforcedInterrupts = r.Scorecard.UnforcedCastInterrupts,
                TotalInterrupts = r.Scorecard.CastInterrupts,
                MoveDist = r.Scorecard.TotalMoveDistanceYalms,
                LlHasteEff = r.Scorecard.LeyLinesSpatialHasteEfficiency,
                Epps = r.Scorecard.EffectivePotencyPerSec,
                SurvivalAdjustedEpps = adjustedEpps,
                HazardFrameRatio = r.Scorecard.HazardActiveFrameRatio,
                DeltaGcdVsGhost = r.GhostComparison.DeltaGcdCount,
                HarnessSuppressedMoveFrames = r.Scorecard.HarnessSuppressedMoveFrames,
            };
        }).ToList();

        var adjustedEppsValues = fightScorecards.Select(static f => f.SurvivalAdjustedEpps).ToArray();
        var sameRoleScorecards = fightScorecards.Where(static f => f.IsSameRole).ToList();
        var crossRoleScorecards = fightScorecards.Where(static f => !f.IsSameRole).ToList();

        return new MatrixVariantSummary
        {
            Label = label,
            IsHoldout = isHoldout,
            AllSurvived = totalHits == 0 && totalFatal == 0,
            TotalUnplannedHits = totalHits,
            TotalFatalViolations = totalFatal,
            TotalUnforcedCastInterrupts = totalUnforced,
            AnyScriptTripped = anyTripped,
            AllScriptsLoaded = allScriptsLoaded,
            TotalWastedDisplacements = reports.Sum(static r => r.Scorecard.WastedDisplacements),
            Cvar20EffectivePotencyPerSec = ComputeCvar20(eppsValues),
            MeanEffectivePotencyPerSec = eppsValues.Average(),
            Cvar20SurvivalAdjustedEpps = ComputeCvar20(adjustedEppsValues),
            MeanSurvivalAdjustedEpps = adjustedEppsValues.Average(),
            MeanLeyLinesHasteEfficiency = reports.Average(static r => r.Scorecard.LeyLinesSpatialHasteEfficiency),
            MeanStationaryTimeRatio = reports.Average(static r => r.Scorecard.StationaryTimeRatio),
            TotalMoveDistanceYalms = reports.Sum(static r => r.Scorecard.TotalMoveDistanceYalms),
            MeanActiveGcdUptime = reports.Average(static r => r.Scorecard.ActiveGcdUptime),
            MeanMitigationCoverageRate = reports.Average(static r => r.Scorecard.MitigationCoverageRate),
            TotalCastInterrupts = reports.Sum(static r => r.Scorecard.CastInterrupts),
            MeanDeltaGcdVsGhost = reports.Average(static r => (double)r.GhostComparison.DeltaGcdCount),
            MeanDeltaGcdSameRole = sameRoleScorecards.Count > 0 ? sameRoleScorecards.Average(static f => (double)f.DeltaGcdVsGhost) : null,
            SameRoleFightCount = sameRoleScorecards.Count,
            MeanDeltaGcdCrossRole = crossRoleScorecards.Count > 0 ? crossRoleScorecards.Average(static f => (double)f.DeltaGcdVsGhost) : null,
            CrossRoleFightCount = crossRoleScorecards.Count,
            TapeCount = reports.Count,
            FightScorecards = fightScorecards,
        };
    }

    private static bool IsSameRoleComparison(TriEngineReplayReport report)
    {
        var diff = report.GhostComparison;
        if (Enum.TryParse<JobId>(diff.GhostJob, ignoreCase: true, out var ghostJob)
            && Enum.TryParse<JobId>(diff.SubstituteJob, ignoreCase: true, out var subJob))
        {
            var ghostRole = ReplayInputLoader.ResolveJobRole(ghostJob);
            var subRole = ReplayInputLoader.ResolveJobRole(subJob);
            if (ghostRole != JobRole.None && subRole != JobRole.None)
                return ghostRole == subRole;
        }

        return diff.Fidelity is SubstitutionFidelity.ExactJob or SubstitutionFidelity.SameSubRole;
    }

    private static double ComputeGeneralizationGap(double trainMeanEpps, double holdoutMeanEpps)
    {
        if (trainMeanEpps <= 0.0)
            return holdoutMeanEpps < trainMeanEpps ? 1.0 : 0.0;
        return (trainMeanEpps - holdoutMeanEpps) / trainMeanEpps;
    }

    private static bool IsCleanSurvival(MatrixVariantSummary summary) =>
        summary.AllSurvived && summary.TotalUnplannedHits == 0 && summary.TotalFatalViolations == 0;

    private static string? EvaluateHardGateFailure(MatrixVariantSummary summary, string scope)
    {
        if (!IsCleanSurvival(summary))
            return $"{scope}-survival-failed(hits={summary.TotalUnplannedHits},fatal={summary.TotalFatalViolations})";
        if (summary.TotalUnforcedCastInterrupts > 0)
            return $"{scope}-unforced-interrupts({summary.TotalUnforcedCastInterrupts})";
        if (summary.AnyScriptTripped)
            return $"{scope}-script-tripped";
        if (!summary.AllScriptsLoaded)
            return $"{scope}-script-not-loaded";
        return null;
    }

    private static (bool OverfitAlert, string? Reason) EvaluateHoldoutGate(MatrixVariantSummary holdout, double gap)
    {
        var hardFailure = EvaluateHardGateFailure(holdout, "holdout");
        if (hardFailure is not null)
            return (true, hardFailure);
        if (gap > MaxGeneralizationGap)
            return (true, $"overfit-gap({gap:P2}>{MaxGeneralizationGap:P2})");
        return (false, null);
    }

    private static int QuantizeDesc(double bVal, double aVal, double bucket)
    {
        var qb = double.IsFinite(bVal) ? (long)Math.Round(bVal / bucket, MidpointRounding.AwayFromZero) : long.MinValue;
        var qa = double.IsFinite(aVal) ? (long)Math.Round(aVal / bucket, MidpointRounding.AwayFromZero) : long.MinValue;
        return qb.CompareTo(qa);
    }

    private static int QuantizeAsc(double aVal, double bVal, double bucket)
    {
        var qa = double.IsFinite(aVal) ? (long)Math.Round(aVal / bucket, MidpointRounding.AwayFromZero) : long.MaxValue;
        var qb = double.IsFinite(bVal) ? (long)Math.Round(bVal / bucket, MidpointRounding.AwayFromZero) : long.MaxValue;
        return qa.CompareTo(qb);
    }

    private static TriEngineReplayOptions CloneWithPosition(TriEngineReplayOptions src, PartyPosition pos) => new()
    {
        RequestedJobId = src.RequestedJobId,
        ExplicitTargetActorId = src.ExplicitTargetActorId,
        ExplicitPartyPosition = pos,
        EnableTrust = src.EnableTrust,
        EnableAcr = src.EnableAcr,
        EnableTimeline = src.EnableTimeline,
        AcrDirectory = src.AcrDirectory,
        RotationId = src.RotationId,
        EncounterTimelineJson = src.EncounterTimelineJson,
        JobTimelineJson = src.JobTimelineJson,
        ModuleInstance = src.ModuleInstance,
        ModuleKey = src.ModuleKey,
        DutiesDirectory = src.DutiesDirectory,
        CustomScriptPath = src.CustomScriptPath,
        StrategyPresetId = src.StrategyPresetId,
        StrategySelection = src.StrategySelection,
        DisableWaymarks = src.DisableWaymarks,
        StepMs = src.StepMs,
        HighFidelity = src.HighFidelity,
        StopFlushFrames = src.StopFlushFrames,
        MaxSimDurationMs = src.MaxSimDurationMs,
        SimulatedComputeLatencyMs = src.SimulatedComputeLatencyMs,
        NetworkProfile = src.NetworkProfile,
        AsyncSolverEnabled = src.AsyncSolverEnabled,
        AdjudicationMode = src.AdjudicationMode,
        Perturbation = src.Perturbation,
        CaptureFrameTrace = src.CaptureFrameTrace,
        TraceSampleEveryTicks = src.TraceSampleEveryTicks,
    };

    private static TriEngineReplayOptions CloneWithPerturbation(TriEngineReplayOptions src, AllyPerturbationSpec spec) => new()
    {
        RequestedJobId = src.RequestedJobId,
        ExplicitTargetActorId = src.ExplicitTargetActorId,
        ExplicitPartyPosition = src.ExplicitPartyPosition,
        EnableTrust = src.EnableTrust,
        EnableAcr = src.EnableAcr,
        EnableTimeline = src.EnableTimeline,
        AcrDirectory = src.AcrDirectory,
        RotationId = src.RotationId,
        EncounterTimelineJson = src.EncounterTimelineJson,
        JobTimelineJson = src.JobTimelineJson,
        ModuleInstance = src.ModuleInstance,
        ModuleKey = src.ModuleKey,
        DutiesDirectory = src.DutiesDirectory,
        CustomScriptPath = src.CustomScriptPath,
        StrategyPresetId = src.StrategyPresetId,
        StrategySelection = src.StrategySelection,
        DisableWaymarks = src.DisableWaymarks,
        StepMs = src.StepMs,
        HighFidelity = src.HighFidelity,
        StopFlushFrames = src.StopFlushFrames,
        MaxSimDurationMs = src.MaxSimDurationMs,
        SimulatedComputeLatencyMs = src.SimulatedComputeLatencyMs,
        NetworkProfile = src.NetworkProfile,
        AsyncSolverEnabled = src.AsyncSolverEnabled,
        AdjudicationMode = src.AdjudicationMode,
        Perturbation = spec,
        CaptureFrameTrace = src.CaptureFrameTrace,
        TraceSampleEveryTicks = src.TraceSampleEveryTicks,
    };
}
