using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// CLI 子命令 <c>audit-bmr</c>：提取 BossModReborn 与 AE4 副本脚本的 Layer 1 规范化事实，
/// 输出分级差异 Markdown 报告与结构化 JSON 报告。
/// </summary>
internal static class BmrAuditCommand
{
    private static readonly HashSet<string> PreservedUltimateKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "ucob", "uwu", "tea", "dsw2", "top", "fru", "dmad"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    internal static void PrintUsage()
    {
        Console.WriteLine("  audit-bmr --bmr-dir <path-to-BossmodReborn> --data <data/packs/_official> [--duty <k1,k2>] [--skip-ultimates] [--report <md>] [--json <json>] [--fail-on p0|p1|none]");
    }

    internal static int Run(string[] args)
    {
        var opts = Program.ParseStrictOptions(args, ["bmr-dir", "data", "duty", "report", "json", "fail-on"], ["skip-ultimates"]);
        var bmrDir = opts.GetValueOrDefault("bmr-dir");
        var dataDir = opts.GetValueOrDefault("data");
        var reportPath = opts.GetValueOrDefault("report");
        var jsonPath = opts.GetValueOrDefault("json");
        var failOn = (opts.GetValueOrDefault("fail-on") ?? "none").ToLowerInvariant();
        var skipUltimates = opts.ContainsKey("skip-ultimates");

        if (string.IsNullOrWhiteSpace(bmrDir) || string.IsNullOrWhiteSpace(dataDir))
        {
            Console.Error.WriteLine("[audit-bmr] Missing required options --bmr-dir and --data.");
            PrintUsage();
            return 1;
        }

        if (failOn is not ("p0" or "p1" or "none"))
            throw new ArgumentException($"--fail-on expects p0|p1|none, got '{failOn}'.");

        HashSet<string>? dutyFilter = null;
        if (opts.TryGetValue("duty", out var dutyRaw))
        {
            dutyFilter = new HashSet<string>(
                dutyRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                StringComparer.OrdinalIgnoreCase);
            if (dutyFilter.Count == 0)
                throw new ArgumentException("--duty was provided without any valid duty keys.");
        }

        var modulesRoot = Directory.Exists(Path.Combine(bmrDir, "BossMod", "Modules"))
            ? Path.Combine(bmrDir, "BossMod", "Modules")
            : bmrDir;

        var fullDataDir = DutyDataValidator.ResolvePackRoot(dataDir);
        var dutiesPath = Path.Combine(fullDataDir, "global", "duties", "metadata.json");
        var dutiesRoot = Path.Combine(fullDataDir, "duties");

        var dutiesDoc = JsonSerializer.Deserialize(File.ReadAllText(dutiesPath), MechanicsJsonContext.Default.DutiesMetadataDocument)
                        ?? throw new InvalidDataException($"Failed to parse {dutiesPath}");

        Console.WriteLine($"[audit-bmr] Extracting BMR facts from {modulesRoot} ...");
        var (cfcFacts, forayFacts) = BmrFactExtractor.ExtractCfcAndForayFacts(modulesRoot);
        var byCfc = GroupByCfc(cfcFacts);
        var byForay = GroupByCfc(forayFacts);
        Console.WriteLine($"[audit-bmr] Extracted {cfcFacts.Count} CFC boss facts ({byCfc.Count} CFC IDs) and {forayFacts.Count} Foray facts ({byForay.Count} CFC IDs).");

        var report = new AuditReport();
        foreach (var duty in dutiesDoc.Duties.OrderBy(d => d.TerritoryId))
        {
            if (dutyFilter is not null && !dutyFilter.Contains(duty.DutyKey))
                continue;

            var lookup = duty.ContentType == DutyContentType.Special && byForay.ContainsKey(duty.ContentFinderConditionId)
                ? byForay
                : byCfc;
            if (!lookup.TryGetValue(duty.ContentFinderConditionId, out var bmrBosses) || bmrBosses.Count == 0)
                continue;

            if (skipUltimates && PreservedUltimateKeys.Contains(duty.DutyKey))
            {
                report.PreservedUltimates.Add(new PreservedUltimateEntry(
                    duty.DutyKey, duty.TerritoryId, duty.ContentFinderConditionId, bmrBosses.Count));
                continue;
            }

            foreach (var b in bmrBosses)
            {
                b.DutyKey = duty.DutyKey;
                b.TerritoryId = duty.TerritoryId;
            }

            var dutyScriptDir = Path.Combine(dutiesRoot, duty.DutyKey, "scripts");
            var ae4Stages = Ae4FactExtractor.ExtractFromDirectory(dutyScriptDir, duty.DutyKey, duty.TerritoryId);
            BmrFactAuditor.AuditDuty(duty.DutyKey, duty.TerritoryId, duty.ContentFinderConditionId, bmrBosses, ae4Stages, report);
        }

        Console.WriteLine($"[audit-bmr] Duties audited     : {report.DutiesAudited}");
        Console.WriteLine($"[audit-bmr] Boss modules       : matched={report.MatchedBossModules}/{report.TotalBmrBossModules}, unmatched={report.UnmatchedBossModules}");
        Console.WriteLine($"[audit-bmr] Preserved ultimates: {report.PreservedUltimates.Count}");
        Console.WriteLine($"[audit-bmr] Findings           : P0={report.P0Count}, P1={report.P1Count}, P2={report.P2Count}");

        foreach (var g in report.Findings.GroupBy(f => (f.Severity, f.RuleCode)).OrderBy(g => g.Key.Severity).ThenBy(g => g.Key.RuleCode))
            Console.WriteLine($"  {g.Key.Severity} {g.Key.RuleCode,-32} : {g.Count()}");

        if (!string.IsNullOrWhiteSpace(reportPath))
        {
            Program.WriteTextAtomic(reportPath, RenderMarkdownReport(report));
            Console.WriteLine($"[audit-bmr] Wrote Markdown report to {reportPath}");
        }

        if (!string.IsNullOrWhiteSpace(jsonPath))
        {
            Program.WriteTextAtomic(jsonPath, JsonSerializer.Serialize(report, JsonOptions));
            Console.WriteLine($"[audit-bmr] Wrote JSON report to {jsonPath}");
        }

        return failOn switch
        {
            "p0" => report.P0Count > 0 ? 1 : 0,
            "p1" => (report.P0Count > 0 || report.P1Count > 0) ? 1 : 0,
            _ => 0
        };
    }

    private static Dictionary<uint, List<BmrBossFact>> GroupByCfc(List<BmrBossFact> facts)
    {
        var map = new Dictionary<uint, List<BmrBossFact>>();
        foreach (var f in facts)
        {
            if (!map.TryGetValue(f.CfcId, out var list))
            {
                list = [];
                map[f.CfcId] = list;
            }
            list.Add(f);
        }
        return map;
    }

    private static string RenderMarkdownReport(AuditReport report)
    {
        var sb = new StringBuilder(32768);
        sb.AppendLine("# BMR Layer 1 Fact-IR Audit Report");
        sb.AppendLine();
        sb.AppendLine($"Generated: `{report.GeneratedAtUtc}`");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine("| Metric | Count |");
        sb.AppendLine("|---|---:|");
        sb.AppendLine($"| Duties Audited | {report.DutiesAudited} |");
        sb.AppendLine($"| Total BMR Boss Modules | {report.TotalBmrBossModules} |");
        sb.AppendLine($"| Matched Boss Modules | {report.MatchedBossModules} |");
        sb.AppendLine($"| Unmatched Boss Modules | {report.UnmatchedBossModules} |");
        sb.AppendLine($"| Preserved Ultimates | {report.PreservedUltimates.Count} |");
        sb.AppendLine($"| **P0 Findings** | **{report.P0Count}** |");
        sb.AppendLine($"| **P1 Findings** | **{report.P1Count}** |");
        sb.AppendLine($"| P2 Findings | {report.P2Count} |");
        sb.AppendLine();

        sb.AppendLine("## Findings by Rule");
        sb.AppendLine();
        sb.AppendLine("| Severity | Rule | Count | Affected Duties |");
        sb.AppendLine("|---|---|---:|---:|");
        foreach (var g in report.Findings.GroupBy(f => (f.Severity, f.RuleCode)).OrderBy(g => g.Key.Severity).ThenBy(g => g.Key.RuleCode))
        {
            var duties = g.Select(x => x.DutyKey).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            sb.AppendLine($"| {g.Key.Severity} | `{g.Key.RuleCode}` | {g.Count()} | {duties} |");
        }
        sb.AppendLine();

        sb.AppendLine("## Preserved Ultimates");
        sb.AppendLine();
        if (report.PreservedUltimates.Count == 0)
        {
            sb.AppendLine("_None._");
        }
        else
        {
            foreach (var u in report.PreservedUltimates)
                sb.AppendLine($"- `{u.DutyKey}` (Terr={u.TerritoryId}, CFC={u.CfcId}, BmrBosses={u.BmrBossCount})");
        }
        sb.AppendLine();

        if (report.UnmatchedBosses.Count > 0)
        {
            sb.AppendLine("## Unmatched BMR Boss Modules");
            sb.AppendLine();
            sb.AppendLine("| DutyKey | Terr | CFC | BossClass | OID | Source |");
            sb.AppendLine("|---|---:|---:|---|---|---|");
            foreach (var u in report.UnmatchedBosses)
                sb.AppendLine($"| `{u.DutyKey}` | {u.TerritoryId} | {u.CfcId} | `{u.BossClassName}` | `0x{u.PrimaryActorOid:X}` | `{u.RelativePath}` |");
            sb.AppendLine();
        }

        AppendSeveritySection(sb, "P0 Findings (Critical)", report.Findings.Where(f => f.Severity == AuditSeverity.P0).ToList());
        AppendSeveritySection(sb, "P1 Findings (High-Impact)", report.Findings.Where(f => f.Severity == AuditSeverity.P1).ToList());
        AppendSeveritySection(sb, "P2 Findings (Info)", report.Findings.Where(f => f.Severity == AuditSeverity.P2).ToList(), limit: 100);

        return sb.ToString();
    }

    private static void AppendSeveritySection(StringBuilder sb, string title, List<AuditFinding> items, int limit = 400)
    {
        sb.AppendLine($"## {title} ({items.Count})");
        sb.AppendLine();
        if (items.Count == 0)
        {
            sb.AppendLine("_None._");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("| DutyKey | Rule | Boss / Stage | BMR | AE4 | Message |");
        sb.AppendLine("|---|---|---|---|---|---|");
        foreach (var f in items.Take(limit))
        {
            var msg = f.Message.Replace("|", "/");
            sb.AppendLine($"| `{f.DutyKey}` | `{f.RuleCode}` | `{f.BossName}` / `{f.StageName}` | `{f.BmrValue}` | `{f.Ae4Value}` | {msg} |");
        }
        if (items.Count > limit)
            sb.AppendLine($"\n_... and {items.Count - limit} more findings in JSON report._");
        sb.AppendLine();
    }
}
