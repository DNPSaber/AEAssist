using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// CLI 子命令 <c>diff-facts</c>：跨版本对比两个 <c>data/packs/_official</c> 目录的元数据与全部 Boss 阶段基础事实，
/// 防止架构重构意外丢失或篡改技能 ID、范围参数、原点策略、状态极性、场地边界或协同提示。
/// </summary>
internal static class Ae4FactDiffCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    internal static void PrintUsage()
    {
        Console.WriteLine("  diff-facts --base <base-data/packs/_official> --head <head-data/packs/_official> [--duty <k1,k2>] [--json <out.json>] [--fail-on-regression]");
    }

    internal static int Run(string[] args)
    {
        var opts = Program.ParseStrictOptions(args, ["base", "head", "duty", "json"], ["fail-on-regression"]);
        var baseDir = opts.GetValueOrDefault("base");
        var headDir = opts.GetValueOrDefault("head");
        var jsonPath = opts.GetValueOrDefault("json");
        var failOnRegression = opts.ContainsKey("fail-on-regression");

        if (string.IsNullOrWhiteSpace(baseDir) || string.IsNullOrWhiteSpace(headDir))
        {
            Console.Error.WriteLine("[diff-facts] Missing required options --base and --head.");
            PrintUsage();
            return 1;
        }

        var fullBaseDir = DutyDataValidator.ResolvePackRoot(baseDir);
        var fullHeadDir = DutyDataValidator.ResolvePackRoot(headDir);
        var baseDutiesPath = Path.Combine(fullBaseDir, "global", "duties", "metadata.json");
        var headDutiesPath = Path.Combine(fullHeadDir, "global", "duties", "metadata.json");
        if (!File.Exists(baseDutiesPath))
            throw new FileNotFoundException($"Base duties.json not found: {baseDutiesPath}");
        if (!File.Exists(headDutiesPath))
            throw new FileNotFoundException($"Head duties.json not found: {headDutiesPath}");

        HashSet<string>? dutyFilter = null;
        if (opts.TryGetValue("duty", out var dutyRaw))
        {
            dutyFilter = new HashSet<string>(
                dutyRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                StringComparer.OrdinalIgnoreCase);
            if (dutyFilter.Count == 0)
                throw new ArgumentException("--duty was provided without any valid duty keys.");
        }

        var baseDoc = JsonSerializer.Deserialize(File.ReadAllText(baseDutiesPath), MechanicsJsonContext.Default.DutiesMetadataDocument)
                      ?? throw new InvalidDataException($"Failed to parse {baseDutiesPath}");
        var headDoc = JsonSerializer.Deserialize(File.ReadAllText(headDutiesPath), MechanicsJsonContext.Default.DutiesMetadataDocument)
                      ?? throw new InvalidDataException($"Failed to parse {headDutiesPath}");

        var headByKey = headDoc.Duties.ToDictionary(d => d.DutyKey, StringComparer.OrdinalIgnoreCase);
        var report = new FactDiffReport();

        var baseDutiesRoot = Path.Combine(fullBaseDir, "duties");
        var headDutiesRoot = Path.Combine(fullHeadDir, "duties");

        foreach (var bDuty in baseDoc.Duties.OrderBy(d => d.DutyKey, StringComparer.OrdinalIgnoreCase))
        {
            if (dutyFilter is not null && !dutyFilter.Contains(bDuty.DutyKey))
                continue;

            if (!headByKey.TryGetValue(bDuty.DutyKey, out var hDuty))
            {
                report.Findings.Add(new FactDiffFinding(
                    FactDiffSeverity.Regression,
                    "REG_MISSING_DUTY",
                    bDuty.DutyKey,
                    "<metadata>",
                    $"Duty '{bDuty.DutyKey}' exists in base metadata but is missing in head.",
                    $"tid={bDuty.TerritoryId},cfc={bDuty.ContentFinderConditionId}",
                    "<missing>"));
                continue;
            }

            if (bDuty.TerritoryId != hDuty.TerritoryId || bDuty.ContentFinderConditionId != hDuty.ContentFinderConditionId)
            {
                report.Findings.Add(new FactDiffFinding(
                    FactDiffSeverity.Regression,
                    "REG_METADATA_MISMATCH",
                    bDuty.DutyKey,
                    "<metadata>",
                    $"Duty '{bDuty.DutyKey}' metadata IDs changed.",
                    $"tid={bDuty.TerritoryId},cfc={bDuty.ContentFinderConditionId}",
                    $"tid={hDuty.TerritoryId},cfc={hDuty.ContentFinderConditionId}"));
            }

            var bStages = Ae4FactExtractor.ExtractFromDirectory(Path.Combine(baseDutiesRoot, bDuty.DutyKey, "scripts"), bDuty.DutyKey, bDuty.TerritoryId);
            var hStages = Ae4FactExtractor.ExtractFromDirectory(Path.Combine(headDutiesRoot, bDuty.DutyKey, "scripts"), bDuty.DutyKey, hDuty.TerritoryId);
            Ae4FactDiffer.CompareDutyStages(bDuty.DutyKey, bStages, hStages, report);
        }

        Console.WriteLine($"[diff-facts] DutiesCompared  : {report.DutiesCompared}");
        Console.WriteLine($"[diff-facts] StagesCompared  : {report.StagesCompared}");
        Console.WriteLine($"[diff-facts] VerifiedFacts   : oids={report.OidsVerified}, arenas={report.ArenasVerified}, aoes={report.AoesVerified}, spreadStack={report.SpreadStacksVerified}, kb={report.KnockbacksVerified}, gaze={report.GazesVerified}, towers={report.TowersVerified}, voidzones={report.VoidzonesVerified}, stayMove={report.StayMovesVerified}, hints={report.CombatHintsVerified}");
        Console.WriteLine($"[diff-facts] Findings        : regressions={report.RegressionCount}, warnings={report.WarningCount}");

        foreach (var g in report.Findings.GroupBy(f => (f.Severity, f.RuleCode)).OrderBy(g => g.Key.Severity).ThenBy(g => g.Key.RuleCode))
            Console.WriteLine($"  {g.Key.Severity} {g.Key.RuleCode,-28} : {g.Count()}");

        foreach (var f in report.Findings.Where(x => x.Severity == FactDiffSeverity.Regression).Take(40))
            Console.Error.WriteLine($"  REG [{f.RuleCode}] {f.DutyKey}/{f.StageName}: {f.Message}");

        foreach (var w in report.Findings.Where(x => x.Severity == FactDiffSeverity.Warning).Take(40))
            Console.WriteLine($"  WARN [{w.RuleCode}] {w.DutyKey}/{w.StageName}: {w.Message}");

        if (!string.IsNullOrWhiteSpace(jsonPath))
        {
            Program.WriteTextAtomic(jsonPath, JsonSerializer.Serialize(report, JsonOptions));
            Console.WriteLine($"[diff-facts] Wrote JSON report to {jsonPath}");
        }

        return failOnRegression && report.RegressionCount > 0 ? 1 : 0;
    }
}
