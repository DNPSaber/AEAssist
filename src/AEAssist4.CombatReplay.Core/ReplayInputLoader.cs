using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay;

/// <summary>
/// 回放输入解析层：
/// 1. 100% 兼容加载标准 <see cref="FflogsCachedFightBundle"/> JSON 及可选 <c>.replay-augment.json</c> 增补文件；
/// 2. 直接导入标准 <c>combat-log-v1</c> <c>.jsonl</c> 战斗日志并转为统一 <see cref="ReplayFightTimeline"/>，
///    实现 FFLogs 与本地真机日志双输入通路闭环。
/// </summary>
public static partial class ReplayInputLoader
{
    /// <summary>默认 FFLogs JSON 最大允许输入字节数（128 MiB）。</summary>
    public const long DefaultMaxFflogsFileBytes = 128L * 1024 * 1024;

    /// <summary>默认 combat-log-v1 JSONL 最大允许输入字节数（256 MiB）。</summary>
    public const long DefaultMaxCombatLogFileBytes = 256L * 1024 * 1024;

    private const int SupportedCombatLogSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>从磁盘读取 FFLogs 缓存 JSON 与可选增补 JSON 并构建统一时间线。</summary>
    public static ReplayFightTimeline LoadFromFflogsFiles(
        string fflogsPath,
        string? augmentPath = null,
        long maxBytes = DefaultMaxFflogsFileBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fflogsPath);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);

        var fflogsInfo = new FileInfo(fflogsPath);
        if (fflogsInfo.Exists && fflogsInfo.Length > maxBytes)
            throw new InvalidDataException($"FFLogs bundle file '{fflogsPath}' exceeds max allowed size ({fflogsInfo.Length} > {maxBytes} bytes).");

        FflogsCachedFightBundle bundle;
        using (var stream = new FileStream(fflogsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bundle = JsonSerializer.Deserialize<FflogsCachedFightBundle>(stream, JsonOptions)
                ?? throw new FormatException("Failed to deserialize FflogsCachedFightBundle JSON.");
        }

        ReplayAugmentDocument? augment = null;
        if (!string.IsNullOrWhiteSpace(augmentPath) && File.Exists(augmentPath))
        {
            var augmentInfo = new FileInfo(augmentPath);
            if (augmentInfo.Length > maxBytes)
                throw new InvalidDataException($"Replay augment file '{augmentPath}' exceeds max allowed size ({augmentInfo.Length} > {maxBytes} bytes).");

            using var augStream = new FileStream(augmentPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            augment = JsonSerializer.Deserialize<ReplayAugmentDocument>(augStream, JsonOptions)
                ?? throw new FormatException("Failed to deserialize ReplayAugmentDocument JSON.");
        }

        return BuildFromFflogs(bundle, augment);
    }

    /// <summary>从内存 FFLogs 缓存 JSON 字符串与可选增补 JSON 构建统一时间线。</summary>
    public static ReplayFightTimeline LoadFromFflogsJson(string fflogsJson, string? augmentJson = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fflogsJson);
        var strippedFflogs = StripBom(fflogsJson);
        var bundle = JsonSerializer.Deserialize<FflogsCachedFightBundle>(strippedFflogs, JsonOptions)
            ?? throw new FormatException("Failed to deserialize FflogsCachedFightBundle JSON.");

        ReplayAugmentDocument? augment = null;
        if (!string.IsNullOrWhiteSpace(augmentJson))
        {
            var strippedAugment = StripBom(augmentJson);
            augment = JsonSerializer.Deserialize<ReplayAugmentDocument>(strippedAugment, JsonOptions)
                ?? throw new FormatException("Failed to deserialize ReplayAugmentDocument JSON.");
        }

        return BuildFromFflogs(bundle, augment);
    }

    /// <summary>从反序列化后的 <see cref="FflogsCachedFightBundle"/> 与可选增补文档构建统一时间线。</summary>
    public static ReplayFightTimeline BuildFromFflogs(FflogsCachedFightBundle bundle, ReplayAugmentDocument? augment = null)
    {
        ArgumentNullException.ThrowIfNull(bundle);

        if (bundle.CacheSchemaVersion < 0 || bundle.CacheSchemaVersion > FflogsCachedFightBundle.CurrentCacheSchemaVersion)
        {
            throw new InvalidDataException(
                $"Unsupported FFLogs cache schema version {bundle.CacheSchemaVersion} (supported: 0..{FflogsCachedFightBundle.CurrentCacheSchemaVersion}).");
        }

        return new FflogsReader(bundle, augment).Read();
    }

    /// <summary>从磁盘读取标准 <c>combat-log-v1</c> <c>.jsonl</c> 文件或打包的 <c>.zip</c> 归档并转为统一时间线（流式读取）。</summary>
    public static ReplayFightTimeline LoadFromCombatLogFile(string jsonlPath, long maxBytes = DefaultMaxCombatLogFileBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jsonlPath);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);

        var fileInfo = new FileInfo(jsonlPath);
        if (fileInfo.Exists && fileInfo.Length > maxBytes)
            throw new InvalidDataException($"Combat log file '{jsonlPath}' exceeds max allowed size ({fileInfo.Length} > {maxBytes} bytes).");

        using var stream = new FileStream(jsonlPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (Path.GetExtension(jsonlPath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
            ZipArchiveEntry? jsonlEntry = null;
            for (var i = 0; i < archive.Entries.Count; i++)
            {
                var candidate = archive.Entries[i];
                if (!string.IsNullOrEmpty(candidate.Name)
                    && candidate.Name.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
                {
                    jsonlEntry = candidate;
                    break;
                }
            }

            if (jsonlEntry is null)
                throw new InvalidDataException($"Zip archive '{jsonlPath}' does not contain any .jsonl entry.");

            if (jsonlEntry.Length > maxBytes)
                throw new InvalidDataException($"Combat log entry '{jsonlEntry.FullName}' in '{jsonlPath}' exceeds max allowed size ({jsonlEntry.Length} > {maxBytes} bytes).");

            var entryKey = Path.GetFileNameWithoutExtension(jsonlEntry.Name);
            var fallbackKey = string.IsNullOrWhiteSpace(entryKey)
                ? Path.GetFileNameWithoutExtension(jsonlPath)
                : entryKey;

            using var entryStream = jsonlEntry.Open();
            using var zipReader = new StreamReader(entryStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return LoadFromCombatLogReader(zipReader, fallbackKey);
        }

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return LoadFromCombatLogReader(reader, Path.GetFileNameWithoutExtension(jsonlPath));
    }

    /// <summary>从标准 <c>combat-log-v1</c> <c>.jsonl</c> 文本流解析并构建统一时间线。</summary>
    public static ReplayFightTimeline LoadFromCombatLogJsonl(string jsonlContent, string? fallbackFightKey = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jsonlContent);
        using var reader = new StringReader(StripBom(jsonlContent));
        return LoadFromCombatLogReader(reader, fallbackFightKey);
    }

    private static ReplayFightTimeline LoadFromCombatLogReader(TextReader reader, string? fallbackFightKey) =>
        new CombatLogReader(fallbackFightKey).Read(reader);

    /// <summary>按小队站位提供默认代表职业 ID。</summary>
    public static JobId DefaultJobForPosition(PartyPosition pos) => pos switch
    {
        PartyPosition.MT => JobId.Paladin,
        PartyPosition.ST => JobId.Warrior,
        PartyPosition.H1 => JobId.WhiteMage,
        PartyPosition.H2 => JobId.Scholar,
        PartyPosition.D1 => JobId.Dragoon,
        PartyPosition.D2 => JobId.Ninja,
        PartyPosition.D3 => JobId.Bard,
        PartyPosition.D4 => JobId.BlackMage,
        _ => JobId.Dragoon,
    };

    /// <summary>由职业 ID 推导标准战斗职能。</summary>
    public static JobRole ResolveJobRole(JobId jobId) => jobId switch
    {
        JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker
            or JobId.Gladiator or JobId.Marauder => JobRole.Tank,
        JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage
            or JobId.Conjurer => JobRole.Healer,
        JobId.Monk or JobId.Dragoon or JobId.Ninja or JobId.Samurai or JobId.Reaper or JobId.Viper
            or JobId.Beastmaster or JobId.Pugilist or JobId.Lancer or JobId.Rogue => JobRole.MeleeDps,
        JobId.Bard or JobId.Machinist or JobId.Dancer or JobId.Archer => JobRole.RangedDps,
        JobId.BlackMage or JobId.Summoner or JobId.RedMage or JobId.Pictomancer or JobId.BlueMage
            or JobId.Thaumaturge or JobId.Arcanist => JobRole.MagicDps,
        _ => JobRole.None,
    };

    /// <summary>将职业代码/枚举名（如 <c>Paladin</c>、<c>DRG</c>、<c>BlackMage</c>、<c>BST</c>）解析为 <see cref="JobId"/>。</summary>
    public static JobId ParseJobId(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return default;

        var trimmed = raw.AsSpan().Trim();
        if (Enum.TryParse<JobId>(trimmed, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
            return parsed;

        if (EqualsIgnoreCase(trimmed, "PLD")) return JobId.Paladin;
        if (EqualsIgnoreCase(trimmed, "WAR")) return JobId.Warrior;
        if (EqualsIgnoreCase(trimmed, "DRK")) return JobId.DarkKnight;
        if (EqualsIgnoreCase(trimmed, "GNB")) return JobId.Gunbreaker;
        if (EqualsIgnoreCase(trimmed, "WHM")) return JobId.WhiteMage;
        if (EqualsIgnoreCase(trimmed, "SCH")) return JobId.Scholar;
        if (EqualsIgnoreCase(trimmed, "AST")) return JobId.Astrologian;
        if (EqualsIgnoreCase(trimmed, "SGE")) return JobId.Sage;
        if (EqualsIgnoreCase(trimmed, "MNK")) return JobId.Monk;
        if (EqualsIgnoreCase(trimmed, "DRG")) return JobId.Dragoon;
        if (EqualsIgnoreCase(trimmed, "NIN")) return JobId.Ninja;
        if (EqualsIgnoreCase(trimmed, "SAM")) return JobId.Samurai;
        if (EqualsIgnoreCase(trimmed, "RPR")) return JobId.Reaper;
        if (EqualsIgnoreCase(trimmed, "VPR")) return JobId.Viper;
        if (EqualsIgnoreCase(trimmed, "BRD")) return JobId.Bard;
        if (EqualsIgnoreCase(trimmed, "MCH")) return JobId.Machinist;
        if (EqualsIgnoreCase(trimmed, "DNC")) return JobId.Dancer;
        if (EqualsIgnoreCase(trimmed, "BLM")) return JobId.BlackMage;
        if (EqualsIgnoreCase(trimmed, "SMN")) return JobId.Summoner;
        if (EqualsIgnoreCase(trimmed, "RDM")) return JobId.RedMage;
        if (EqualsIgnoreCase(trimmed, "PCT")) return JobId.Pictomancer;
        if (EqualsIgnoreCase(trimmed, "BLU")) return JobId.BlueMage;
        if (EqualsIgnoreCase(trimmed, "BST")) return JobId.Beastmaster;
        return default;
    }

    /// <summary>解析标准小队位置字符串（MT..D4）。</summary>
    public static PartyPosition ParsePartyPosition(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return PartyPosition.None;

        return Enum.TryParse<PartyPosition>(raw.Trim(), ignoreCase: true, out var parsed)
            ? parsed
            : PartyPosition.None;
    }
}
