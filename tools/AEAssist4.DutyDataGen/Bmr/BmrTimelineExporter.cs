using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// CLI 子命令 <c>export-bmr-timelines</c>：解析全部非平凡 <c>StateMachineBuilder</c>，
/// 导出符合 schema v4 规范的 <c>.encounter.json</c> 草案时间轴及 <c>README.md</c> 索引。
/// </summary>
internal static class BmrTimelineExporter
{
    private static readonly JsonSerializerOptions JsonWriteOptions = new()
    {
        WriteIndented = true
    };

    internal static void PrintUsage()
    {
        Console.WriteLine("  export-bmr-timelines --bmr-dir <path-to-BossmodReborn> --out <dir>");
    }

    internal static int Run(string[] args)
    {
        var opts = Program.ParseStrictOptions(args, ["bmr-dir", "out"], []);
        var bmrDir = opts.GetValueOrDefault("bmr-dir");
        var outDir = opts.GetValueOrDefault("out");

        if (string.IsNullOrWhiteSpace(bmrDir) || string.IsNullOrWhiteSpace(outDir))
        {
            Console.Error.WriteLine("[export-bmr-timelines] Missing required options --bmr-dir and --out.");
            PrintUsage();
            return 1;
        }

        var summary = ExportTimelines(bmrDir, outDir);
        Console.WriteLine($"[export-bmr-timelines] Exported {summary.TimelineCount} timelines across {summary.DutyCount} unique duties (validated={summary.ValidatedCount}, invalid={summary.InvalidCount}, events={summary.TotalEvents}).");
        return summary.InvalidCount == 0 ? 0 : 1;
    }

    internal sealed record TimelineExportSummary(
        int TimelineCount,
        int DutyCount,
        int ValidatedCount,
        int InvalidCount,
        int TotalEvents);

    private sealed record ExtractedEvent(
        string Id,
        int OffsetMs,
        int CastMs,
        uint ActionId,
        string Name,
        string Kind,
        string Severity,
        List<string> Tags);

    private sealed record ExtractedWindow(
        int OffsetMs,
        int DurationMs,
        string Window);

    private sealed record ExportedRow(
        string Id,
        string FileName,
        uint GroupId,
        string Expansion,
        string Category,
        int EventCount,
        int WindowCount,
        int LengthMs,
        bool Valid);

    internal static TimelineExportSummary ExportTimelines(string bmrDir, string outDir)
    {
        var modulesRoot = Directory.Exists(Path.Combine(bmrDir, "BossMod", "Modules"))
            ? Path.Combine(bmrDir, "BossMod", "Modules")
            : bmrDir;

        var fullOut = Path.GetFullPath(outDir);
        Directory.CreateDirectory(fullOut);

        var (entries, nsIndexes) = BmrAstParser.IndexDirectory(modulesRoot);
        var rows = new List<ExportedRow>();
        var dutyIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var totalEvents = 0;
        var validatedCount = 0;
        var invalidCount = 0;

        foreach (var entry in entries.OrderBy(e => e.ClassDecl.Identifier.ValueText, StringComparer.Ordinal))
        {
            var scope = BmrAstParser.BuildEffectiveScope(entry.Index, entry.Usings, nsIndexes, entry.Namespace);
            var cls = entry.ClassDecl;
            var modName = cls.Identifier.ValueText;
            var rel = Path.GetRelativePath(modulesRoot, entry.File).Replace('\\', '/');
            var parts = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var expansion = parts.Length >= 1 ? parts[0] : "Global";
            var category = parts.Length >= 2 ? parts[1] : "Uncategorized";

            uint groupId = 0u;
            string groupType = string.Empty;
            string? statesTypeName = null;
            if (entry.ModuleInfoAttr.ArgumentList is not null)
            {
                foreach (var arg in entry.ModuleInfoAttr.ArgumentList.Arguments)
                {
                    if (arg.NameEquals is null) continue;
                    var prop = arg.NameEquals.Name.Identifier.ValueText;
                    if (prop == "GroupID")
                        BmrAstParser.TryEvalUInt(arg.Expression, scope, modName, out groupId);
                    else if (prop == "GroupType")
                        groupType = BmrAstParser.LastSegment(arg.Expression.ToString());
                    else if (prop == "StatesType" && arg.Expression is TypeOfExpressionSyntax toe)
                        statesTypeName = BmrAstParser.LastSegment(toe.Type.ToString());
                    else if (prop == "Expansion")
                        expansion = BmrAstParser.LastSegment(arg.Expression.ToString());
                    else if (prop == "Category")
                        category = BmrAstParser.LastSegment(arg.Expression.ToString());
                }
            }

            statesTypeName ??= $"{modName}States";
            if (!scope.Classes.TryGetValue(statesTypeName, out var statesCls))
                continue;

            var statesChain = CollectStatesChain(statesCls, scope);
            if (!IsNonTrivialStateMachine(statesChain))
                continue;

            var (events, windows, lengthMs) = ExtractTimelineFromStates(statesChain, scope, modName);

            var baseId = SanitizeId(modName);
            var docId = baseId;
            var suffix = 2;
            while (!usedIds.Add(docId))
                docId = $"{baseId}_{suffix++}";

            var dutyKey = groupId > 0u ? $"{groupType}_{groupId}" : $"{category}_{expansion}_{baseId}";
            dutyIds.Add(dutyKey);

            var catDir = Path.Combine(fullOut, category.ToLowerInvariant());
            Directory.CreateDirectory(catDir);
            var fileName = $"{docId}.encounter.json";
            var filePath = Path.Combine(catDir, fileName);

            var jsonObj = BuildSchemaV4Document(docId, modName, groupId, expansion, events, windows, lengthMs);
            var json = jsonObj.ToJsonString(JsonWriteOptions);

            var valid = false;
            try
            {
                TimelineDocumentValidator.Validate(json, fileName, requireAcrId: false);
                valid = true;
                validatedCount++;
            }
            catch
            {
                invalidCount++;
            }

            Program.WriteTextAtomic(filePath, json);
            totalEvents += events.Count;
            rows.Add(new ExportedRow(
                docId,
                $"{category.ToLowerInvariant()}/{fileName}",
                groupId,
                expansion,
                category,
                events.Count,
                windows.Count,
                lengthMs,
                valid));
        }

        WriteReadme(Path.Combine(fullOut, "README.md"), rows, dutyIds.Count, validatedCount, invalidCount);
        return new TimelineExportSummary(rows.Count, dutyIds.Count, validatedCount, invalidCount, totalEvents);
    }

    private static List<ClassDeclarationSyntax> CollectStatesChain(ClassDeclarationSyntax start, BmrAstParser.NamespaceIndex scope)
    {
        var chain = new List<ClassDeclarationSyntax>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        ClassDeclarationSyntax? cur = start;
        while (cur is not null && visited.Add(cur.Identifier.ValueText))
        {
            chain.Add(cur);
            var bt = cur.BaseList?.Types.FirstOrDefault();
            var bName = bt is null ? string.Empty : BmrAstParser.StripGenericArgs(BmrAstParser.LastSegment(bt.Type.ToString()));
            if (string.IsNullOrEmpty(bName) || bName == "StateMachineBuilder")
                break;
            cur = scope.Classes.GetValueOrDefault(bName);
        }
        return chain;
    }

    private static bool IsNonTrivialStateMachine(List<ClassDeclarationSyntax> chain)
    {
        foreach (var cls in chain)
        {
            var text = cls.ToString();
            if (text.Contains("Timeout(", StringComparison.Ordinal)
                || text.Contains("ComponentCondition(", StringComparison.Ordinal)
                || text.Contains("Cast(", StringComparison.Ordinal)
                || text.Contains("CastStart(", StringComparison.Ordinal)
                || text.Contains("CastEnd(", StringComparison.Ordinal)
                || text.Contains("Targetable(", StringComparison.Ordinal)
                || text.Contains("MultiPhase(", StringComparison.Ordinal)
                || text.Contains("DeathPhase(", StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static (List<ExtractedEvent> Events, List<ExtractedWindow> Windows, int LengthMs) ExtractTimelineFromStates(
        List<ClassDeclarationSyntax> chain,
        BmrAstParser.NamespaceIndex scope,
        string owner)
    {
        var events = new List<ExtractedEvent>();
        var windows = new List<ExtractedWindow>();
        var cursorMs = 0;
        var eventSeq = 1;

        foreach (var cls in chain)
        {
            foreach (var inv in cls.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var methodName = inv.Expression switch
                {
                    IdentifierNameSyntax id => id.Identifier.ValueText,
                    MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
                    _ => string.Empty
                };
                var args = inv.ArgumentList.Arguments;
                if (methodName is "Cast" or "CastStart" && args.Count >= 3)
                {
                    BmrAstParser.TryEvalUInt(args[1].Expression, scope, owner, out var aid);
                    var delaySec = BmrAstParser.TryEvalFloat(args[2].Expression, scope, owner, out var d) ? Math.Clamp(d, 0f, 120f) : 0f;
                    var castSec = args.Count >= 4 && BmrAstParser.TryEvalFloat(args[3].Expression, scope, owner, out var c) ? Math.Clamp(c, 0f, 30f) : 0f;
                    var name = args.Count >= 5 && args[4].Expression is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.StringLiteralExpression)
                        ? lit.Token.ValueText
                        : (aid > 0u ? $"Action {aid}" : "Cast");

                    cursorMs += (int)MathF.Round(delaySec * 1000f);
                    var castMs = (int)MathF.Round(castSec * 1000f);

                    // Inspect chained SetHint(...) on the parent invocation.
                    var chainText = inv.Parent?.Parent?.ToString() ?? string.Empty;
                    var kind = "Mechanic";
                    var severity = "Low";
                    var tags = new List<string>();
                    if (chainText.Contains("StateHint.Raidwide", StringComparison.Ordinal) || name.Contains("Raidwide", StringComparison.OrdinalIgnoreCase))
                    {
                        kind = "Raidwide";
                        severity = "High";
                    }
                    else if (chainText.Contains("StateHint.Tankbuster", StringComparison.Ordinal) || name.Contains("Tankbuster", StringComparison.OrdinalIgnoreCase))
                    {
                        kind = "TankBuster";
                        severity = "High";
                    }
                    else if (chainText.Contains("StateHint.Knockback", StringComparison.Ordinal) || name.Contains("Knockback", StringComparison.OrdinalIgnoreCase))
                    {
                        kind = "Knockback";
                        severity = "Medium";
                        tags.Add("knockback-immune-valid");
                    }
                    else if (chainText.Contains("StateHint.PositioningStart", StringComparison.Ordinal))
                    {
                        kind = "Mechanic";
                        tags.Add("positioning-start");
                    }
                    else if (chainText.Contains("StateHint.PositioningEnd", StringComparison.Ordinal))
                    {
                        kind = "Mechanic";
                        tags.Add("positioning-end");
                    }
                    else if (chainText.Contains("StateHint.DowntimeStart", StringComparison.Ordinal))
                    {
                        windows.Add(new ExtractedWindow(cursorMs, 5000, "untargetable"));
                    }
                    else if (chainText.Contains("StateHint.DowntimeEnd", StringComparison.Ordinal))
                    {
                        tags.Add("downtime-end");
                    }

                    events.Add(new ExtractedEvent(
                        $"p1_ev_{eventSeq++}",
                        cursorMs,
                        castMs,
                        aid,
                        SanitizeText(name),
                        kind,
                        severity,
                        tags));
                    cursorMs += castMs;
                }
                else if (methodName == "Targetable" && args.Count >= 3)
                {
                    var delaySec = BmrAstParser.TryEvalFloat(args[2].Expression, scope, owner, out var d) ? Math.Clamp(d, 0f, 120f) : 5f;
                    var becomingTargetable = args[1].Expression.ToString().Contains("true", StringComparison.OrdinalIgnoreCase);
                    if (!becomingTargetable)
                        windows.Add(new ExtractedWindow(cursorMs, Math.Max(1000, (int)MathF.Round(delaySec * 1000f)), "untargetable"));
                    cursorMs += (int)MathF.Round(delaySec * 1000f);
                }
                else if (methodName == "Timeout" && args.Count >= 2)
                {
                    var delaySec = BmrAstParser.TryEvalFloat(args[1].Expression, scope, owner, out var d) ? Math.Clamp(d, 0f, 120f) : 0f;
                    cursorMs += (int)MathF.Round(delaySec * 1000f);
                }
            }
        }

        // Ensure timeline length covers all events and windows with a clean buffer.
        var maxEnd = cursorMs;
        foreach (var e in events)
            maxEnd = Math.Max(maxEnd, e.OffsetMs + e.CastMs);
        foreach (var w in windows)
            maxEnd = Math.Max(maxEnd, w.OffsetMs + w.DurationMs);
        var lengthMs = Math.Max(10000, maxEnd + 5000);

        // Enforce strictly non-decreasing offsets for valid schema-v4 phase events and windows.
        events.Sort((a, b) => a.OffsetMs.CompareTo(b.OffsetMs));
        windows.Sort((a, b) => a.OffsetMs.CompareTo(b.OffsetMs));
        return (events, windows, lengthMs);
    }

    private static JsonObject BuildSchemaV4Document(
        string id,
        string title,
        uint contentId,
        string expansion,
        List<ExtractedEvent> events,
        List<ExtractedWindow> windows,
        int lengthMs)
    {
        var evArray = new JsonArray();
        foreach (var ev in events)
        {
            var obj = new JsonObject
            {
                ["id"] = ev.Id,
                ["offsetMs"] = ev.OffsetMs,
                ["actionId"] = ev.ActionId,
                ["name"] = ev.Name,
                ["castMs"] = ev.CastMs,
                ["impactOffsetMs"] = ev.CastMs,
                ["kind"] = ev.Kind,
                ["severity"] = ev.Severity
            };
            if (ev.Tags.Count > 0)
            {
                var tagArr = new JsonArray();
                foreach (var t in ev.Tags)
                    tagArr.Add(t);
                obj["tags"] = tagArr;
            }
            evArray.Add(obj);
        }

        var winArray = new JsonArray();
        foreach (var w in windows)
        {
            winArray.Add(new JsonObject
            {
                ["offsetMs"] = w.OffsetMs,
                ["durationMs"] = w.DurationMs,
                ["window"] = w.Window
            });
        }

        var phase = new JsonObject
        {
            ["id"] = "p1",
            ["name"] = $"{title} (Draft)",
            ["expectedDurationMs"] = lengthMs,
            ["windows"] = winArray,
            ["events"] = evArray
        };

        var doc = new JsonObject
        {
            ["schemaVersion"] = 4,
            ["kind"] = "encounter",
            ["id"] = id,
            ["title"] = title,
            ["contentId"] = contentId,
            ["patch"] = expansion,
            ["schedule"] = new JsonObject
            {
                ["lengthMs"] = lengthMs,
                ["segments"] = new JsonArray(),
                ["dotBlacklist"] = new JsonArray(),
                ["targets"] = new JsonArray(),
                ["phaseGraph"] = new JsonObject
                {
                    ["initialPhaseId"] = "p1",
                    ["phases"] = new JsonArray(phase)
                }
            }
        };

        return doc;
    }

    private static void WriteReadme(string readmePath, List<ExportedRow> rows, int uniqueDuties, int validCount, int invalidCount)
    {
        var sb = new StringBuilder(8192);
        sb.AppendLine("# BMR Exported Encounter Timelines (Schema v4 Drafts)");
        sb.AppendLine();
        sb.AppendLine($"- Total timelines exported: **{rows.Count}**");
        sb.AppendLine($"- Unique duties covered: **{uniqueDuties}**");
        sb.AppendLine($"- Schema v4 validated: **{validCount}** valid / **{invalidCount}** invalid");
        sb.AppendLine();
        sb.AppendLine("| ID | File | GroupID | Expansion | Category | Events | Windows | Length (ms) | Valid |");
        sb.AppendLine("|---|---|---:|---|---|---:|---:|---:|---|");
        foreach (var r in rows.OrderBy(r => r.Category).ThenBy(r => r.GroupId).ThenBy(r => r.Id))
            sb.AppendLine($"| `{r.Id}` | `{r.FileName}` | {r.GroupId} | {r.Expansion} | {r.Category} | {r.EventCount} | {r.WindowCount} | {r.LengthMs} | {(r.Valid ? "OK" : "FAIL")} |");
        Program.WriteTextAtomic(readmePath, sb.ToString());
    }

    private static string SanitizeId(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw)
        {
            if (char.IsAsciiLetterOrDigit(ch))
                sb.Append(char.ToLowerInvariant(ch));
            else if (sb.Length > 0 && sb[^1] != '_')
                sb.Append('_');
        }
        return sb.Length > 0 ? sb.ToString().Trim('_') : "bmr_timeline";
    }

    private static string SanitizeText(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw)
        {
            if (ch >= 32 && ch <= 126)
                sb.Append(ch);
        }
        return sb.Length > 0 ? sb.ToString().Trim() : "Mechanic";
    }
}
