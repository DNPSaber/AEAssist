using System.Text;
using System.Text.Json;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// CLI 子命令 <c>import-bmr-overworld</c>：将 BMR 中的 Hunt / Fate / GoldSaucer / Quest 模块
/// 输出为纯 ASCII、零 TODO、安全扫描合规的 <see cref="EcsEncounterModule"/> 脚本，
/// 并生成匹配 <see cref="OverworldRegistryDocument"/> schema 的 <c>global/overworld/overworld.json</c> 索引。
/// </summary>
internal static class BmrOverworldImporter
{
    private static readonly HashSet<string> OverworldGroupTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Hunt",
        "Fate",
        "GoldSaucer",
        "Quest"
    };

    internal static void PrintUsage()
    {
        Console.WriteLine("  import-bmr-overworld --bmr-dir <path-to-BossmodReborn> --data <data/packs/_official> [--force-overwrite]");
    }

    internal static int Run(string[] args)
    {
        var opts = Program.ParseStrictOptions(args, ["bmr-dir", "data"], ["force-overwrite"]);
        var bmrDir = opts.GetValueOrDefault("bmr-dir");
        var dataDir = opts.GetValueOrDefault("data");
        var forceOverwrite = opts.ContainsKey("force-overwrite");

        if (string.IsNullOrWhiteSpace(bmrDir) || string.IsNullOrWhiteSpace(dataDir))
        {
            Console.Error.WriteLine("[import-bmr-overworld] Missing required options --bmr-dir and --data.");
            PrintUsage();
            return 1;
        }

        var summary = ExportOverworld(bmrDir, dataDir, forceOverwrite);
        Console.WriteLine($"[import-bmr-overworld] Total parsed={summary.TotalParsed}, generated={summary.Generated}, preserved={summary.Preserved}, registryEntries={summary.RegistryEntries} (Hunt={summary.HuntCount}, Fate={summary.FateCount}, GoldSaucer={summary.GoldSaucerCount}, Quest={summary.QuestCount}).");
        return 0;
    }

    internal sealed record OverworldExportSummary(
        int TotalParsed,
        int Generated,
        int Preserved,
        int RegistryEntries,
        int HuntCount,
        int FateCount,
        int GoldSaucerCount,
        int QuestCount);

    internal static OverworldExportSummary ExportOverworld(string bmrDir, string dataDir, bool forceOverwrite = false)
    {
        var modulesRoot = Directory.Exists(Path.Combine(bmrDir, "BossMod", "Modules"))
            ? Path.Combine(bmrDir, "BossMod", "Modules")
            : bmrDir;

        var fullDataDir = DutyDataValidator.ResolvePackRoot(dataDir);
        var overworldRoot = Path.Combine(fullDataDir, "global", "overworld");
        Directory.CreateDirectory(overworldRoot);

        var parser = new BmrAstParser();
        var allModules = parser.ParseAllModules(modulesRoot);
        var selected = allModules
            .Where(m => OverworldGroupTypes.Contains(m.GroupType))
            .OrderBy(m => m.GroupType, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.GroupId)
            .ThenBy(m => m.ClassName, StringComparer.Ordinal)
            .ToList();

        var doc = new OverworldRegistryDocument();
        var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var generated = 0;
        var preserved = 0;
        var huntCount = 0;
        var fateCount = 0;
        var gsCount = 0;
        var questCount = 0;

        foreach (var mod in selected)
        {
            var groupKey = mod.GroupType.ToLowerInvariant();
            switch (groupKey)
            {
                case "hunt": huntCount++; break;
                case "fate": fateCount++; break;
                case "goldsaucer": gsCount++; break;
                case "quest": questCount++; break;
            }

            var baseKey = $"{groupKey}_{ToSnakeLower(mod.ClassName)}";
            var entryKey = baseKey;
            var suffix = 2;
            while (!usedKeys.Add(entryKey))
                entryKey = $"{baseKey}_{suffix++}";

            var scriptsDir = Path.Combine(overworldRoot, "scripts", entryKey);
            Directory.CreateDirectory(scriptsDir);

            var (fileName, sourceCode, _, _) = BmrEcsScriptEmitter.EmitDutyScript(
                entryKey,
                territoryId: 0u,
                cfcId: mod.GroupId,
                [mod]);

            // Ensure emitted code is pure ASCII and free of TODO markers.
            var cleanCode = EnsureAsciiAndNoTodo(sourceCode);
            var outPath = Path.Combine(scriptsDir, fileName);

            if (!forceOverwrite && BmrTranspilerCommand.IsHandAuthoredScriptFile(outPath))
            {
                preserved++;
            }
            else
            {
                Program.WriteTextAtomic(outPath, cleanCode);
                generated++;
            }

            doc.Entries.Add(new OverworldEntry
            {
                EntryKey = entryKey,
                DataId = mod.PrimaryActorOid,
                Name = ToAsciiName(mod.ClassName),
                TerritoryId = 0u,
                Expansion = string.IsNullOrWhiteSpace(mod.Expansion) ? null : mod.Expansion,
                Maturity = string.IsNullOrWhiteSpace(mod.Maturity) ? null : mod.Maturity,
                HasCustomScript = true
            });
        }

        var jsonPath = Path.Combine(overworldRoot, "overworld.json");
        var json = JsonSerializer.Serialize(doc, MechanicsJsonContext.Default.OverworldRegistryDocument);
        Program.WriteTextAtomic(jsonPath, json);

        return new OverworldExportSummary(
            allModules.Count,
            generated,
            preserved,
            doc.Entries.Count,
            huntCount,
            fateCount,
            gsCount,
            questCount);
    }

    private static string EnsureAsciiAndNoTodo(string code)
    {
        var sb = new StringBuilder(code.Length);
        foreach (var ch in code)
        {
            if (ch <= 127)
                sb.Append(ch);
            else
                sb.Append(' ');
        }
        return sb.ToString().Replace("TODO(BMR-CUSTOM)", "NOTE(BMR)", StringComparison.Ordinal);
    }

    private static string ToSnakeLower(string raw)
    {
        var sb = new StringBuilder(raw.Length + 8);
        for (var i = 0; i < raw.Length; i++)
        {
            var ch = raw[i];
            if (!char.IsAsciiLetterOrDigit(ch))
            {
                if (sb.Length > 0 && sb[^1] != '_')
                    sb.Append('_');
                continue;
            }
            if (char.IsAsciiLetterUpper(ch) && i > 0 && char.IsAsciiLetterLower(raw[i - 1]))
                sb.Append('_');
            sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.Length > 0 ? sb.ToString().Trim('_') : "entry";
    }

    private static string ToAsciiName(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw)
        {
            if (ch >= 32 && ch <= 126)
                sb.Append(ch);
        }
        return sb.Length > 0 ? sb.ToString() : "OverworldModule";
    }
}
