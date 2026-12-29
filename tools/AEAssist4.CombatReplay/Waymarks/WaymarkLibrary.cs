using System.Text;
using System.Text.Json;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Waymarks;

/// <summary>
/// 分副本与攻略策略的场地标点分层解析库：
/// 对齐 <c>data/packs/_official/duties/&lt;dutyKey&gt;/waymarks.json</c>（真实 CFC <c>mapId</c>）与用户覆写目录；
/// 显式参数仅接受纯 JSON 文本（拒绝文件路径绕过）；落盘使用随机 <c>.tmp.&lt;guid&gt;</c> 原子替换。
/// </summary>
public sealed class WaymarkLibrary
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private readonly string? _builtInRoot;
    private readonly string? _userOverrideRoot;
    private readonly Dictionary<string, DutyWaymarksDocument> _dutyDocs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, string> _dutyByMapId = new();

    /// <summary>构造标点库。</summary>
    public WaymarkLibrary(string? builtInRoot = null, string? userOverrideRoot = null)
    {
        _builtInRoot = ResolveBuiltInRoot(builtInRoot);
        _userOverrideRoot = userOverrideRoot;
        Index = LoadBuiltInDocuments(_builtInRoot, _dutyDocs, _dutyByMapId);
    }

    /// <summary>内置标点根目录（可能不存在）。</summary>
    public string? BuiltInRoot => _builtInRoot;

    /// <summary>用户覆写标点根目录（可能不存在）。</summary>
    public string? UserOverrideRoot => _userOverrideRoot;

    /// <summary>已加载的索引元数据。</summary>
    public WaymarkIndexFile Index { get; }

    /// <summary>
    /// 按优先级解析指定副本与攻略策略的标点预设；无匹配时安全返回 <see cref="WaymarkResolutionResult.None"/>。
    /// <paramref name="explicitJson"/> 仅接受以 <c>{</c> 或 <c>[</c> 开头的纯 JSON 文本（严禁读取任意本地文件路径）。
    /// </summary>
    public WaymarkResolutionResult Resolve(
        string? encounterKey,
        string? strategyId = null,
        uint mapId = 0,
        string? explicitJson = null,
        bool disableWaymarks = false)
    {
        if (disableWaymarks)
            return WaymarkResolutionResult.None;

        if (!string.IsNullOrWhiteSpace(explicitJson))
        {
            var trimmed = explicitJson.Trim();
            if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
            {
                var parsed = WaymarkPresetCodec.ParseSingle(trimmed);
                return parsed.HasAnyActive
                    ? new WaymarkResolutionResult(parsed, "explicit-json")
                    : WaymarkResolutionResult.None;
            }

            // 安全拒绝：不接受任意本地文件路径绕过。
            return WaymarkResolutionResult.None;
        }

        var canonicalKey = CanonicalizeEncounterKey(encounterKey, mapId);
        if (string.IsNullOrWhiteSpace(canonicalKey))
            return WaymarkResolutionResult.None;

        var stratSlug = NormalizeSlug(strategyId);

        if (!string.IsNullOrWhiteSpace(_userOverrideRoot))
        {
            if (TryLoadFromDirectory(_userOverrideRoot, canonicalKey, stratSlug, "user-override", out var userHit))
                return userHit;
            if (stratSlug != "default" && TryLoadFromDirectory(_userOverrideRoot, canonicalKey, "default", "user-override-default", out var userDefault))
                return userDefault;
        }

        if (_dutyDocs.TryGetValue(canonicalKey, out var doc))
        {
            var builtInPath = Path.Combine(_builtInRoot ?? string.Empty, doc.DutyKey, "waymarks.json");
            var exact = FindPreset(doc, stratSlug);
            if (exact is not null)
                return new WaymarkResolutionResult(exact, "built-in", builtInPath);
            if (stratSlug != "default")
            {
                var fallback = FindPreset(doc, "default");
                if (fallback is not null)
                    return new WaymarkResolutionResult(fallback, "built-in-default", builtInPath);
            }
        }

        return WaymarkResolutionResult.None;
    }

    /// <summary>列出指定副本可用的全部标点策略名。</summary>
    public IReadOnlyList<string> ListStrategies(string? encounterKey, uint mapId = 0)
    {
        var canonicalKey = CanonicalizeEncounterKey(encounterKey, mapId);
        if (string.IsNullOrWhiteSpace(canonicalKey))
            return [];

        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_dutyDocs.TryGetValue(canonicalKey, out var doc))
        {
            foreach (var preset in doc.Presets)
            {
                if (!string.IsNullOrWhiteSpace(preset.StrategyId))
                    set.Add(preset.StrategyId);
            }
        }

        CollectStrategyNames(_userOverrideRoot, canonicalKey, set);
        var list = set.ToList();
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }

    /// <summary>将副本别名或真实 CFC MapID 归一化为规范短键。</summary>
    public string? CanonicalizeEncounterKey(string? encounterKey, uint mapId = 0)
    {
        if (!string.IsNullOrWhiteSpace(encounterKey))
        {
            var normalized = NormalizeSlug(encounterKey);
            if (normalized == "dsr")
                normalized = "dsw2";
            if (_dutyDocs.ContainsKey(normalized))
                return normalized;
            return normalized;
        }

        if (mapId != 0u && _dutyByMapId.TryGetValue(mapId, out var key))
            return key;

        return null;
    }

    /// <summary>校验并以随机临时文件原子替换写入用户覆写标点 JSON。</summary>
    public string SaveUserOverride(string encounterKey, string strategyId, WaymarkPresetDocument preset)
    {
        if (string.IsNullOrWhiteSpace(_userOverrideRoot))
            throw new InvalidOperationException("User override root is not configured.");

        var enc = CanonicalizeEncounterKey(encounterKey, preset.MapId);
        if (string.IsNullOrWhiteSpace(enc) || !IsSafeSlug(enc))
            throw new ArgumentException($"Invalid encounter key '{encounterKey}'.", nameof(encounterKey));

        var strat = NormalizeSlug(strategyId);
        if (!IsSafeSlug(strat))
            throw new ArgumentException($"Invalid strategy id '{strategyId}'.", nameof(strategyId));

        var targetDir = Path.Combine(_userOverrideRoot, enc);
        Directory.CreateDirectory(targetDir);
        var fullPath = Path.Combine(targetDir, $"{strat}.json");
        var tempPath = $"{fullPath}.tmp.{Guid.NewGuid():N}";
        try
        {
            var bytes = Utf8NoBom.GetBytes(WaymarkPresetCodec.Serialize(preset));
            using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tempPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
        }

        return fullPath;
    }

    /// <summary>清除用户覆写目录下的标点文件（不存在时返回 false）。</summary>
    public bool DeleteUserOverride(string encounterKey, string strategyId)
    {
        if (string.IsNullOrWhiteSpace(_userOverrideRoot))
            return false;

        var enc = CanonicalizeEncounterKey(encounterKey);
        var strat = NormalizeSlug(strategyId);
        if (string.IsNullOrWhiteSpace(enc) || !IsSafeSlug(enc) || !IsSafeSlug(strat))
            return false;

        var fullPath = Path.Combine(_userOverrideRoot, enc, $"{strat}.json");
        if (!File.Exists(fullPath))
            return false;

        File.Delete(fullPath);
        return true;
    }

    /// <summary>探测官方内容包 duties 根（<c>Packs/_official/duties</c> 或仓库 <c>data/packs/_official/duties</c>）。</summary>
    public static string? ResolveBuiltInRoot(string? explicitRoot = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitRoot))
        {
            var full = Path.GetFullPath(explicitRoot);
            var nestedDuties = Path.Combine(full, "duties");
            if (File.Exists(Path.Combine(full, "pack.json")) && Directory.Exists(nestedDuties))
                return nestedDuties;
            return full;
        }

        string[] startDirs = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
        foreach (var start in startDirs)
        {
            var cursor = new DirectoryInfo(start);
            for (var depth = 0; depth < 8 && cursor is not null; depth++, cursor = cursor.Parent)
            {
                foreach (var packDirectory in new[]
                         {
                             Path.Combine(cursor.FullName, "Packs", "_official"),
                             Path.Combine(cursor.FullName, "data", "packs", "_official"),
                             Path.Combine(cursor.FullName, "_official"),
                         })
                {
                    var candidate = Path.Combine(packDirectory, "duties");
                    if (Directory.Exists(candidate)
                        && (File.Exists(Path.Combine(packDirectory, "pack.json"))
                            || File.Exists(Path.Combine(packDirectory, "global", "duties", "manifest.json"))))
                    {
                        return candidate;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>检查标点 slug 是否为安全的 ASCII 单段名称且非 Windows 保留设备名。</summary>
    public static bool IsSafeSlug(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug) || slug.Length > 64 || ReservedDeviceNames.Contains(slug))
            return false;

        for (var i = 0; i < slug.Length; i++)
        {
            var ch = slug[i];
            if (!((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '_'))
                return false;
        }

        return true;
    }

    private static WaymarkIndexFile LoadBuiltInDocuments(
        string? root,
        Dictionary<string, DutyWaymarksDocument> docs,
        Dictionary<uint, string> byMapId)
    {
        var entries = new List<WaymarkIndexEntry>();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            return new WaymarkIndexFile { Encounters = entries };

        foreach (var dutyDir in Directory.EnumerateDirectories(root).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase))
        {
            var file = Path.Combine(dutyDir, "waymarks.json");
            if (!File.Exists(file))
                continue;
            try
            {
                var json = File.ReadAllText(file);
                var doc = JsonSerializer.Deserialize<DutyWaymarksDocument>(json, JsonOptions);
                if (doc is null || string.IsNullOrWhiteSpace(doc.DutyKey))
                    continue;

                docs[doc.DutyKey] = doc;
                if (doc.MapId != 0u)
                    byMapId[doc.MapId] = doc.DutyKey;

                entries.Add(new WaymarkIndexEntry
                {
                    EncounterKey = doc.DutyKey,
                    MapId = doc.MapId,
                    Aliases = string.Equals(doc.DutyKey, "dsw2", StringComparison.OrdinalIgnoreCase) ? ["dsr"] : [],
                });
            }
            catch (Exception ex) when (ex is JsonException or FormatException or IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"[Waymarks] Warning: skipped malformed built-in waymark file '{file}': {ex.Message}");
            }
        }

        return new WaymarkIndexFile { Encounters = entries };
    }

    private static WaymarkPresetDocument? FindPreset(DutyWaymarksDocument doc, string strategySlug)
    {
        foreach (var preset in doc.Presets)
        {
            var slug = NormalizeSlug(preset.StrategyId);
            if (!string.Equals(slug, strategySlug, StringComparison.OrdinalIgnoreCase))
                continue;

            var converted = ConvertPreset(doc.MapId, preset);
            if (converted.HasAnyActive)
                return converted;
        }

        return null;
    }

    private static WaymarkPresetDocument ConvertPreset(uint defaultMapId, DutyWaymarkPreset preset)
    {
        static WaymarkSlotJson? MapSlot(DutyWaymarkPreset src, string key, int slotId)
        {
            if (!src.Marks.TryGetValue(key, out var pt))
                return null;
            return new WaymarkSlotJson { X = pt.X, Y = pt.Y, Z = pt.Z, Id = slotId, Active = true };
        }

        return new WaymarkPresetDocument
        {
            Name = preset.Name,
            MapId = preset.MapId != 0u ? preset.MapId : defaultMapId,
            A = MapSlot(preset, "A", 0),
            B = MapSlot(preset, "B", 1),
            C = MapSlot(preset, "C", 2),
            D = MapSlot(preset, "D", 3),
            One = MapSlot(preset, "1", 4),
            Two = MapSlot(preset, "2", 5),
            Three = MapSlot(preset, "3", 6),
            Four = MapSlot(preset, "4", 7),
        };
    }

    private static bool TryLoadFromDirectory(
        string root,
        string enc,
        string strat,
        string sourceLabel,
        out WaymarkResolutionResult result)
    {
        result = WaymarkResolutionResult.None;
        if (!IsSafeSlug(enc) || !IsSafeSlug(strat))
            return false;

        var path = Path.Combine(root, enc, $"{strat}.json");
        if (!File.Exists(path))
            return false;

        WaymarkPresetDocument parsed;
        try
        {
            parsed = WaymarkPresetCodec.ParseSingle(File.ReadAllText(path, Utf8NoBom));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[Waymarks] Warning: skipped malformed user-override waymark file '{path}': {ex.Message}");
            return false;
        }

        if (!parsed.HasAnyActive)
            return false;

        result = new WaymarkResolutionResult(parsed, sourceLabel, path);
        return true;
    }

    private static void CollectStrategyNames(string? root, string enc, HashSet<string> target)
    {
        if (string.IsNullOrWhiteSpace(root) || !IsSafeSlug(enc))
            return;

        var dir = Path.Combine(root, enc);
        if (!Directory.Exists(dir))
            return;

        foreach (var file in Directory.EnumerateFiles(dir, "*.json", SearchOption.TopDirectoryOnly))
            target.Add(Path.GetFileNameWithoutExtension(file));
    }

    private static string NormalizeSlug(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "default";

        var lower = raw.Trim().ToLowerInvariant();
        return lower switch
        {
            "cn-pug" or "cnpug" or "cn-moogle" or "moogle" => "moogle",
            "cn-wild" or "wild" or "wildunified" or "wild-unified" => "wild-unified",
            "jp-game8" or "game8" => "game8",
            "na-pf" or "napf" or "na-naur" or "naur" => "na-pf",
            _ => lower,
        };
    }
}
