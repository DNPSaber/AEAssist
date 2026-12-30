using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lumina;
using Lumina.Data;
using Lumina.Excel.Sheets;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>
/// Read-only Lumina Excel dumper for <c>Action</c> and <c>Status</c> sheets.
/// Supports filtering by explicit IDs, ID file, exact/substring CN names, and ID ranges.
/// </summary>
internal static class ExcelSheetDumper
{
    private const int DefaultMaxRows = 5000;

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    private static readonly string[] AutoDetectGamePaths =
    [
        @"G:\FF14国服\最终幻想XIV",
        @"D:\FF14国服\最终幻想XIV",
        @"E:\FF14国服\最终幻想XIV",
        @"F:\FF14国服\最终幻想XIV",
        @"C:\FF14国服\最终幻想XIV",
        @"D:\FF14",
        @"C:\Program Files (x86)\SquareEnix\FINAL FANTASY XIV - A Realm Reborn",
    ];

    internal sealed record ActionDumpRow(
        uint ActionId,
        string NameZh,
        ushort Cast100ms,
        float CastSec,
        byte CastType,
        sbyte Range,
        byte EffectRange,
        byte XAxisModifier,
        uint OmenId,
        string OmenPath,
        string OmenPathAlly,
        bool TargetArea,
        uint ActionCategory,
        uint VfxId,
        bool IsAutoGaze,
        bool IsPlayerAction);

    internal sealed record StatusDumpRow(
        uint StatusId,
        string NameZh,
        string DescriptionZh,
        bool InflictedByActor,
        bool CanDispel,
        byte MaxStacks);

    internal sealed record ActionDumpDocument(
        int SchemaVersion,
        string Sheet,
        string GameDir,
        string Language,
        int TotalMatched,
        bool Truncated,
        List<ActionDumpRow> Rows);

    internal sealed record StatusDumpDocument(
        int SchemaVersion,
        string Sheet,
        string GameDir,
        string Language,
        int TotalMatched,
        bool Truncated,
        List<StatusDumpRow> Rows);

    private sealed record QueryFilter(
        HashSet<uint> Ids,
        List<string> NameContains,
        HashSet<string> NameExact,
        uint? IdMin,
        uint? IdMax,
        int Limit)
    {
        public bool HasAnyConstraint =>
            Ids.Count > 0 || NameContains.Count > 0 || NameExact.Count > 0 || IdMin.HasValue || IdMax.HasValue;

        public bool Matches(uint id, string name)
        {
            if (Ids.Count > 0 && Ids.Contains(id))
                return true;

            var hasRange = IdMin.HasValue || IdMax.HasValue;
            var hasName = NameContains.Count > 0 || NameExact.Count > 0;
            if (!hasRange && !hasName)
                return false;

            if (IdMin.HasValue && id < IdMin.Value)
                return false;
            if (IdMax.HasValue && id > IdMax.Value)
                return false;

            if (!hasName)
                return true;

            if (NameExact.Count > 0 && NameExact.Contains(name))
                return true;
            for (var i = 0; i < NameContains.Count; i++)
            {
                if (name.Contains(NameContains[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }

    /// <summary>Executes <c>dump-actions</c> subcommand.</summary>
    public static int RunDumpActions(Dictionary<string, string> opts)
    {
        var gameDir = ResolveGameDir(opts);
        var filter = ParseFilter(opts);
        opts.TryGetValue("out", out var outPath);

        if (!filter.HasAnyConstraint)
            throw new ArgumentException("At least one filter is required: --ids, --ids-file, --name-contains, --name-exact, --id-min, or --id-max.");

        var rows = new List<ActionDumpRow>();
        var seen = new HashSet<uint>();
        var truncated = false;

        using (var gameData = Program.OpenGameData(gameDir, Language.ChineseSimplified))
        {
            var sheet = gameData.GetExcelSheet<global::Lumina.Excel.Sheets.Action>(Language.ChineseSimplified)
                ?? throw new InvalidOperationException("Failed to load Action sheet (ChineseSimplified).");

            if (filter.Ids.Count > 0 && filter.NameContains.Count == 0 && filter.NameExact.Count == 0 && !filter.IdMin.HasValue && !filter.IdMax.HasValue)
            {
                foreach (var id in filter.Ids.OrderBy(static x => x))
                {
                    if (sheet.TryGetRow(id, out var row))
                        rows.Add(ToActionRow(row));
                }
            }
            else
            {
                foreach (var row in sheet)
                {
                    if (row.RowId == 0)
                        continue;
                    var name = row.Name.ToString();
                    if (!filter.Matches(row.RowId, name))
                        continue;
                    if (!seen.Add(row.RowId))
                        continue;
                    rows.Add(ToActionRow(row));
                    if (rows.Count >= filter.Limit)
                    {
                        truncated = true;
                        break;
                    }
                }
                rows.Sort(static (a, b) => a.ActionId.CompareTo(b.ActionId));
            }
        }

        var doc = new ActionDumpDocument(
            SchemaVersion: 1,
            Sheet: "Action",
            GameDir: gameDir,
            Language: "ChineseSimplified",
            TotalMatched: rows.Count,
            Truncated: truncated,
            Rows: rows);

        WriteOutput(outPath, JsonSerializer.Serialize(doc, WriteOptions));
        if (!string.IsNullOrWhiteSpace(outPath))
            Console.WriteLine($"[dump-actions] Wrote {rows.Count} action row(s) (truncated={truncated}) -> {Path.GetFullPath(outPath)}");
        return 0;
    }

    /// <summary>Executes <c>dump-statuses</c> subcommand.</summary>
    public static int RunDumpStatuses(Dictionary<string, string> opts)
    {
        var gameDir = ResolveGameDir(opts);
        var filter = ParseFilter(opts);
        opts.TryGetValue("out", out var outPath);

        if (!filter.HasAnyConstraint)
            throw new ArgumentException("At least one filter is required: --ids, --ids-file, --name-contains, --name-exact, --id-min, or --id-max.");

        var rows = new List<StatusDumpRow>();
        var seen = new HashSet<uint>();
        var truncated = false;

        using (var gameData = Program.OpenGameData(gameDir, Language.ChineseSimplified))
        {
            var sheet = gameData.GetExcelSheet<Status>(Language.ChineseSimplified)
                ?? throw new InvalidOperationException("Failed to load Status sheet (ChineseSimplified).");

            if (filter.Ids.Count > 0 && filter.NameContains.Count == 0 && filter.NameExact.Count == 0 && !filter.IdMin.HasValue && !filter.IdMax.HasValue)
            {
                foreach (var id in filter.Ids.OrderBy(static x => x))
                {
                    if (sheet.TryGetRow(id, out var row))
                        rows.Add(ToStatusRow(row));
                }
            }
            else
            {
                foreach (var row in sheet)
                {
                    if (row.RowId == 0)
                        continue;
                    var name = row.Name.ToString();
                    if (!filter.Matches(row.RowId, name))
                        continue;
                    if (!seen.Add(row.RowId))
                        continue;
                    rows.Add(ToStatusRow(row));
                    if (rows.Count >= filter.Limit)
                    {
                        truncated = true;
                        break;
                    }
                }
                rows.Sort(static (a, b) => a.StatusId.CompareTo(b.StatusId));
            }
        }

        var doc = new StatusDumpDocument(
            SchemaVersion: 1,
            Sheet: "Status",
            GameDir: gameDir,
            Language: "ChineseSimplified",
            TotalMatched: rows.Count,
            Truncated: truncated,
            Rows: rows);

        WriteOutput(outPath, JsonSerializer.Serialize(doc, WriteOptions));
        if (!string.IsNullOrWhiteSpace(outPath))
            Console.WriteLine($"[dump-statuses] Wrote {rows.Count} status row(s) (truncated={truncated}) -> {Path.GetFullPath(outPath)}");
        return 0;
    }

    private static ActionDumpRow ToActionRow(global::Lumina.Excel.Sheets.Action row)
    {
        var omenId = row.Omen.RowId;
        var omenPath = omenId != 0 && row.Omen.IsValid ? row.Omen.Value.Path.ToString() : string.Empty;
        var omenPathAlly = omenId != 0 && row.Omen.IsValid ? row.Omen.Value.PathAlly.ToString() : string.Empty;
        var vfxId = row.VFX.RowId;
        var isAutoGaze = vfxId == 25u && row.RowId is not (27503u or 33626u);
        return new ActionDumpRow(
            ActionId: row.RowId,
            NameZh: row.Name.ToString(),
            Cast100ms: row.Cast100ms,
            CastSec: MathF.Round(row.Cast100ms / 10f, 2),
            CastType: row.CastType,
            Range: row.Range,
            EffectRange: row.EffectRange,
            XAxisModifier: row.XAxisModifier,
            OmenId: omenId,
            OmenPath: omenPath,
            OmenPathAlly: omenPathAlly,
            TargetArea: row.TargetArea,
            ActionCategory: row.ActionCategory.RowId,
            VfxId: vfxId,
            IsAutoGaze: isAutoGaze,
            IsPlayerAction: row.IsPlayerAction);
    }

    private static StatusDumpRow ToStatusRow(Status row)
    {
        var desc = row.Description.ToString().Replace("\r\n", " ").Replace("\n", " ");
        return new StatusDumpRow(
            StatusId: row.RowId,
            NameZh: row.Name.ToString(),
            DescriptionZh: desc,
            InflictedByActor: row.InflictedByActor,
            CanDispel: row.CanDispel,
            MaxStacks: row.MaxStacks);
    }

    private static string ResolveGameDir(Dictionary<string, string> opts)
    {
        if (opts.TryGetValue("game-dir", out var gd) && !string.IsNullOrWhiteSpace(gd))
            return gd;
        if (opts.TryGetValue("game", out var g) && !string.IsNullOrWhiteSpace(g))
            return g;

        var env = Environment.GetEnvironmentVariable("FFXIV_GAME_DIR");
        if (!string.IsNullOrWhiteSpace(env) && HasSqpack(env))
            return env;

        foreach (var candidate in AutoDetectGamePaths)
        {
            if (HasSqpack(candidate))
                return candidate;
        }

        throw new DirectoryNotFoundException("Could not auto-detect FFXIV client sqpack directory. Pass --game-dir <path> or set FFXIV_GAME_DIR.");
    }

    private static bool HasSqpack(string dir) =>
        Directory.Exists(Path.Combine(dir, "sqpack"))
        || Directory.Exists(Path.Combine(dir, "game", "sqpack"));

    private static QueryFilter ParseFilter(Dictionary<string, string> opts)
    {
        var ids = new HashSet<uint>();
        if (opts.TryGetValue("ids", out var idsRaw) && !string.IsNullOrWhiteSpace(idsRaw))
            ParseIdList(idsRaw, ids);

        if (opts.TryGetValue("ids-file", out var idsFile) && !string.IsNullOrWhiteSpace(idsFile))
        {
            if (!File.Exists(idsFile))
                throw new FileNotFoundException($"--ids-file not found: {idsFile}");
            var text = File.ReadAllText(idsFile);
            ParseIdList(text, ids);
        }

        var nameContains = new List<string>();
        if (opts.TryGetValue("name-contains", out var ncRaw) && !string.IsNullOrWhiteSpace(ncRaw))
        {
            foreach (var part in ncRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                nameContains.Add(part);
        }

        var nameExact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (opts.TryGetValue("name-exact", out var neRaw) && !string.IsNullOrWhiteSpace(neRaw))
        {
            foreach (var part in neRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                nameExact.Add(part);
        }

        uint? idMin = null;
        if (opts.TryGetValue("id-min", out var minRaw) && !string.IsNullOrWhiteSpace(minRaw))
        {
            if (!uint.TryParse(minRaw, out var v))
                throw new ArgumentException($"Invalid --id-min value: '{minRaw}'.");
            idMin = v;
        }

        uint? idMax = null;
        if (opts.TryGetValue("id-max", out var maxRaw) && !string.IsNullOrWhiteSpace(maxRaw))
        {
            if (!uint.TryParse(maxRaw, out var v))
                throw new ArgumentException($"Invalid --id-max value: '{maxRaw}'.");
            idMax = v;
        }

        if (idMin.HasValue && idMax.HasValue && idMin.Value > idMax.Value)
            throw new ArgumentException($"--id-min ({idMin}) cannot be greater than --id-max ({idMax}).");

        var limit = DefaultMaxRows;
        if (opts.TryGetValue("limit", out var limRaw) && !string.IsNullOrWhiteSpace(limRaw))
        {
            if (!int.TryParse(limRaw, out var v) || v <= 0)
                throw new ArgumentException($"Invalid --limit value: '{limRaw}'.");
            limit = v;
        }

        return new QueryFilter(ids, nameContains, nameExact, idMin, idMax, limit);
    }

    private static void ParseIdList(string raw, HashSet<uint> target)
    {
        var trimmed = raw.Trim();
        if (trimmed.StartsWith('['))
        {
            using var doc = JsonDocument.Parse(trimmed);
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                if (el.ValueKind == JsonValueKind.Number && el.TryGetUInt32(out var id) && id != 0)
                    target.Add(id);
                else if (el.ValueKind == JsonValueKind.String && uint.TryParse(el.GetString(), out var sid) && sid != 0)
                    target.Add(sid);
            }
            return;
        }

        char[] seps = [',', ';', ' ', '\t', '\r', '\n'];
        foreach (var part in raw.Split(seps, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var token = part.EndsWith('u') || part.EndsWith('U') ? part[..^1] : part;
            if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (uint.TryParse(token[2..], System.Globalization.NumberStyles.HexNumber, null, out var hx) && hx != 0)
                    target.Add(hx);
                else
                    throw new ArgumentException($"Invalid hex ID in list: '{part}'.");
            }
            else if (uint.TryParse(token, out var id))
            {
                if (id != 0)
                    target.Add(id);
            }
            else
            {
                throw new ArgumentException($"Invalid ID in list: '{part}'.");
            }
        }
    }

    private static void WriteOutput(string? outPath, string json)
    {
        if (string.IsNullOrWhiteSpace(outPath))
        {
            Console.WriteLine(json);
            return;
        }
        var full = Path.GetFullPath(outPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        FlowJsonOptions.WriteTextAtomic(full, json + "\n");
    }
}
