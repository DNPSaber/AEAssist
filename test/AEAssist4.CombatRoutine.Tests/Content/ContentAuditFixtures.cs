using System.Numerics;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// S0a 内容资产对账测试夹具：定位仓库根、读取 JSON、枚举资产目录，并构造真实
/// <see cref="CombatFrame"/>（含区域/内容/事件/敌对 DataId）供常规切换入口测试使用。
/// </summary>
internal static class ContentAuditFixtures
{
    /// <summary>测试用本地玩家 ObjectId。</summary>
    public const ulong LocalPlayerId = 0x1001UL;

    /// <summary>测试用野外/副本敌对实体 ObjectId。</summary>
    public const ulong HostileObjectId = 0x2001UL;

    /// <summary>从测试输出目录向上定位包含 AEAssist4.sln 与官方内容包 data/packs/_official/pack.json 的仓库根。</summary>
    public static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln"))
                && File.Exists(Path.Combine(dir.FullName, "data", "packs", "_official", "pack.json")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("无法定位包含 data/packs/_official/pack.json 的仓库根。");
    }

    /// <summary>按仓库根拼接相对路径。</summary>
    public static string RepoPath(params string[] segments)
    {
        var all = new string[segments.Length + 1];
        all[0] = FindRepoRoot();
        Array.Copy(segments, 0, all, 1, segments.Length);
        return Path.Combine(all);
    }

    /// <summary>读取并解析 JSON 节点。</summary>
    public static JsonNode ReadJson(string absolutePath) =>
        JsonNode.Parse(File.ReadAllText(absolutePath))
        ?? throw new InvalidDataException($"JSON 为空：{absolutePath}");

    /// <summary>枚举相对仓库目录下的文件，忽略隐藏目录/文件（如 .cache）。</summary>
    public static string[] Files(string relativeDirectory, string pattern, bool recursive = false)
    {
        var dir = RepoPath(relativeDirectory);
        if (!Directory.Exists(dir))
            return [];

        return Directory
            .GetFiles(dir, pattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            .Where(p => !Path.GetRelativePath(dir, p).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(s => s.StartsWith('.') || string.Equals(s, "__pycache__", StringComparison.OrdinalIgnoreCase)))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>枚举相对仓库目录下的直接子目录，忽略隐藏目录。</summary>
    public static string[] Directories(string relativeDirectory)
    {
        var dir = RepoPath(relativeDirectory);
        if (!Directory.Exists(dir))
            return [];

        return Directory
            .GetDirectories(dir)
            .Where(d => !Path.GetFileName(d).StartsWith('.') && !string.Equals(Path.GetFileName(d), "__pycache__", StringComparison.OrdinalIgnoreCase))
            .OrderBy(d => d, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>构造一个真实敌对实体（携带 DataId，可被野外注册表/脚本识别）。</summary>
    public static EntitySnapshot MakeHostile(uint dataId) => new(
        HostileObjectId,
        dataId,
        CombatEntityCategory.Hostile,
        new Vector3(100f, 0f, 100f),
        4f,
        0f,
        false,
        false,
        null,
        null,
        true,
        true,
        false,
        true,
        100u,
        100u,
        0u,
        0u,
        null);

    /// <summary>构造带区域/内容/事件/实体的战斗帧，供 EncounterHost 常规切换入口消费。</summary>
    public static CombatFrame MakeFrame(
        uint territoryId,
        ulong runtimeSessionId,
        long sampledAtMs = 1_000L,
        uint? contentId = null,
        CombatEvent[]? events = null,
        params EntitySnapshot[] entities) => new()
    {
        Header = new CombatFrameHeader(sampledAtMs, territoryId, runtimeSessionId),
        Player = new PlayerSnapshot(
            LocalPlayerId,
            JobId.Samurai,
            100,
            new Vector3(100f, 0f, 100f),
            0f,
            100_000u,
            100_000u,
            10_000u,
            10_000u,
            InCombat: true),
        Entities = entities,
        Encounter = new EncounterSnapshot(
            InCombat: true,
            CombatElapsedMs: sampledAtMs,
            CountdownRemainingMs: null,
            TerritoryId: territoryId,
            ContentId: contentId,
            DutyState: null,
            WeatherId: null,
            IsPvp: null,
            IsHighEndDuty: null,
            IsLevelSynced: null,
            SyncedLevel: null),
        Events = events is null
            ? default
            : new CombatEventBatch(
                sampledAtMs - 1,
                sampledAtMs,
                new EventLoss(EventLossKind.Complete, null),
                events),
    };
}
