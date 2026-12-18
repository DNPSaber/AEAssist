using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 离线游戏事实快照门禁测试：基于 <c>config/game-facts-snapshot.json</c> 校验全部 23 个职业的
/// PvE 触发状态建模完整性、动作与状态常量有效性以及同名 PvE 预备状态族完备性。
/// </summary>
public sealed class GameFactsSnapshotTests
{
    private const uint SyntheticSimulatorStatusThreshold = 90_000;

    // 明确允许未建模的极少数低价值随机 proc（仅白魔免费救疗、占星强化福星）。
    private static readonly HashSet<(JobId Job, uint ActionId, uint ProcStatusId)> AllowedUnmodeledProcStatuses =
    [
        (JobId.WhiteMage, 135u, 155u), // Cure II <- Freecure
        (JobId.Astrologian, 3610u, 815u), // Benefic II <- Enhanced Benefic II
    ];

    private static readonly Lazy<GameFactsSnapshot> CachedSnapshot = new(LoadSnapshot);

    [Fact]
    public void EveryPveActionProcStatusIsModeledInJobFacts()
    {
        var snapshot = CachedSnapshot.Value;
        var violations = new List<string>();

        foreach (var jobDef in JobCatalog.All.OrderBy(j => j.Job.ToString(), StringComparer.Ordinal))
        {
            var reflection = InspectJobNamespace(jobDef);
            var level100Actions = jobDef.World.ActionsForLevel(100);
            var actionIds = new HashSet<uint>();
            var modeledStatuses = new HashSet<uint>();

            foreach (var spec in level100Actions)
            {
                if (spec.Kind is not (SimulatedActionKind.Item or SimulatedActionKind.Potion))
                {
                    if (spec.ActionId > 0)
                        actionIds.Add(spec.ActionId);
                }

                CollectModeledStatuses(spec, modeledStatuses);
            }

            foreach (var entry in reflection.CatalogEntries)
            {
                if (entry.Kind is ActionKind.Item or ActionKind.Potion or ActionKind.Virtual)
                    continue;

                if (entry.CanonicalId > 0)
                    actionIds.Add(entry.CanonicalId);
                if (entry.AoeReplacementId is > 0 and var aoeId)
                    actionIds.Add(aoeId);
            }

            var hasHooks = jobDef.World.SimulationHooks is not null;

            foreach (var actionId in actionIds.Order())
            {
                var key = actionId.ToString(CultureInfo.InvariantCulture);
                if (!snapshot.Actions.TryGetValue(key, out var actionFact))
                {
                    violations.Add($"{jobDef.Job}: action {actionId} missing from game-facts-snapshot.json");
                    continue;
                }

                if (actionFact.IsPvP || actionFact.ProcStatusId == 0)
                    continue;

                var procStatusId = actionFact.ProcStatusId;
                if (AllowedUnmodeledProcStatuses.Contains((jobDef.Job, actionId, procStatusId)))
                    continue;

                if (!reflection.AllConstUints.Contains(procStatusId))
                {
                    var statusName = snapshot.Statuses.TryGetValue(
                        procStatusId.ToString(CultureInfo.InvariantCulture),
                        out var st)
                        ? st.Name
                        : "unknown";
                    violations.Add(
                        $"{jobDef.Job}: action {actionId} ({actionFact.Name}) requires proc status {procStatusId} ({statusName}), which is not defined as a const uint in {jobDef.GetType().Namespace}");
                    continue;
                }

                if (!modeledStatuses.Contains(procStatusId) && !hasHooks)
                {
                    violations.Add(
                        $"{jobDef.Job}: action {actionId} ({actionFact.Name}) proc status {procStatusId} is not modeled in ActionsForLevel(100) and job has no SimulationHooks");
                }
            }
        }

        if (violations.Count > 0)
            Assert.Fail($"Unmodeled PvE ActionProcStatus violations ({violations.Count}):\n" + string.Join("\n", violations));
    }

    [Fact]
    public void EveryJobActionAndStatusConstantIsValidPveEntry()
    {
        var snapshot = CachedSnapshot.Value;
        var violations = new List<string>();

        foreach (var jobDef in JobCatalog.All.OrderBy(j => j.Job.ToString(), StringComparer.Ordinal))
        {
            var reflection = InspectJobNamespace(jobDef);

            foreach (var actionConst in reflection.ActionConsts)
            {
                if (actionConst.Id == 0)
                    continue;

                var key = actionConst.Id.ToString(CultureInfo.InvariantCulture);
                if (!snapshot.Actions.TryGetValue(key, out var actionFact))
                {
                    violations.Add(
                        $"{jobDef.Job}: action const {actionConst.TypeName}.{actionConst.FieldName} = {actionConst.Id} not found in snapshot.actions");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(actionFact.Name))
                {
                    violations.Add(
                        $"{jobDef.Job}: action const {actionConst.TypeName}.{actionConst.FieldName} = {actionConst.Id} has empty name in snapshot.actions");
                }

                if (actionFact.IsPvP)
                {
                    violations.Add(
                        $"{jobDef.Job}: action const {actionConst.TypeName}.{actionConst.FieldName} = {actionConst.Id} ({actionFact.Name}) is PvP");
                }
            }

            foreach (var statusConst in reflection.StatusConsts)
            {
                if (statusConst.Id == 0)
                    continue;

                // 非公开的模拟器内部占位状态（如 ViperSimulationHooks 90_001..90_004、MonkJobFacts 900_001）不对应游戏表行。
                if (!statusConst.IsPublic && statusConst.Id >= SyntheticSimulatorStatusThreshold)
                    continue;

                var key = statusConst.Id.ToString(CultureInfo.InvariantCulture);
                if (!snapshot.Statuses.TryGetValue(key, out var statusFact))
                {
                    violations.Add(
                        $"{jobDef.Job}: status const {statusConst.TypeName}.{statusConst.FieldName} = {statusConst.Id} not found in snapshot.statuses");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(statusFact.Name))
                {
                    violations.Add(
                        $"{jobDef.Job}: status const {statusConst.TypeName}.{statusConst.FieldName} = {statusConst.Id} has empty name in snapshot.statuses");
                }

                if (statusFact.IsPvP)
                {
                    violations.Add(
                        $"{jobDef.Job}: status const {statusConst.TypeName}.{statusConst.FieldName} = {statusConst.Id} ({statusFact.Name}) is PvP");
                }
            }
        }

        if (violations.Count > 0)
            Assert.Fail($"Invalid or PvP job constant violations ({violations.Count}):\n" + string.Join("\n", violations));
    }

    [Fact]
    public void SameNamePveProcStatusFamiliesAreComplete()
    {
        var snapshot = CachedSnapshot.Value;
        var multiMemberFamilies = snapshot.PveProcStatusFamilies
            .Where(kv => kv.Value.Count >= 2)
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .ToArray();

        Assert.NotEmpty(multiMemberFamilies);

        var violations = new List<string>();

        foreach (var jobDef in JobCatalog.All.OrderBy(j => j.Job.ToString(), StringComparer.Ordinal))
        {
            var reflection = InspectJobNamespace(jobDef);
            var definedStatusIds = reflection.StatusConsts.Select(c => c.Id).ToHashSet();

            foreach (var (familyKey, memberIds) in multiMemberFamilies)
            {
                var present = memberIds.Where(definedStatusIds.Contains).ToArray();
                if (present.Length == 0 || present.Length == memberIds.Count)
                    continue;

                var missing = memberIds.Where(id => !definedStatusIds.Contains(id)).ToArray();
                violations.Add(
                    $"{jobDef.Job}: family '{familyKey}' has [{string.Join(", ", present)}] defined, but is missing [{string.Join(", ", missing)}]");
            }
        }

        if (violations.Count > 0)
            Assert.Fail($"Incomplete PvE proc status family violations ({violations.Count}):\n" + string.Join("\n", violations));
    }

    private static void CollectModeledStatuses(SimulatedActionSpec spec, HashSet<uint> target)
    {
        if (spec.Preconditions is not null)
        {
            foreach (var cond in spec.Preconditions)
                CollectConditionStatuses(cond, target);
        }

        if (spec.AppliedStatuses is not null)
        {
            foreach (var app in spec.AppliedStatuses)
            {
                if (app.StatusId > 0)
                    target.Add(app.StatusId);
                if (app.Condition is { } cond)
                    CollectConditionStatuses(cond, target);
            }
        }

        if (spec.ConsumedStatuses is not null)
        {
            foreach (var id in spec.ConsumedStatuses)
            {
                if (id > 0)
                    target.Add(id);
            }
        }

        if (spec.ConsumedStatusStack > 0)
            target.Add(spec.ConsumedStatusStack);
        if (spec.InstantCastStatus > 0)
            target.Add(spec.InstantCastStatus);
        if (spec.FreeResourceStatus > 0)
            target.Add(spec.FreeResourceStatus);
        if (spec.GuaranteedCriticalDirectHitStatus > 0)
            target.Add(spec.GuaranteedCriticalDirectHitStatus);
        if (spec.GuaranteedCriticalHitStatus > 0)
            target.Add(spec.GuaranteedCriticalHitStatus);
    }

    private static void CollectConditionStatuses(in SimulatedActionCondition cond, HashSet<uint> target)
    {
        if (cond.Kind == SimulatedConditionKind.ComboAfter)
            return;

        if (cond.StatusId > 0)
            target.Add(cond.StatusId);
        if (cond.Kind == SimulatedConditionKind.OwnsAnyStatus && cond.Value > 0)
            target.Add((uint)cond.Value);
    }

    private static JobNamespaceInspection InspectJobNamespace(IJobDefinition jobDef)
    {
        var jobNs = jobDef.GetType().Namespace;
        var jobsAssembly = typeof(JobCatalog).Assembly;
        var nsTypes = jobsAssembly.GetTypes()
            .Where(t => string.Equals(t.Namespace, jobNs, StringComparison.Ordinal))
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .ToArray();

        var catalogEntries = new List<ActionCatalogEntry>();
        var seenCatalog = new HashSet<string>(StringComparer.Ordinal);
        var actionConsts = new List<ConstEntry>();
        var statusConsts = new List<ConstEntry>();
        var allConstUints = new HashSet<uint>();

        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var type in nsTypes)
        {
            foreach (var field in type.GetFields(flags))
            {
                if (field.FieldType == typeof(ActionCatalog) && field.GetValue(null) is ActionCatalog cat)
                {
                    foreach (var entry in cat.Entries)
                    {
                        if (seenCatalog.Add(entry.Key.Value))
                            catalogEntries.Add(entry);
                    }
                }
                else if (field.IsLiteral && !field.IsInitOnly && field.FieldType == typeof(uint))
                {
                    var val = (uint)field.GetRawConstantValue()!;
                    allConstUints.Add(val);

                    var name = field.Name;
                    var typeName = type.Name;
                    if (name.EndsWith("Status", StringComparison.Ordinal)
                        || name.EndsWith("StatusId", StringComparison.Ordinal)
                        || typeName.Contains("StatusIds", StringComparison.Ordinal))
                    {
                        statusConsts.Add(new ConstEntry(typeName, name, val, field.IsPublic));
                    }
                    else if ((name.EndsWith("Id", StringComparison.Ordinal)
                            && !name.EndsWith("ItemId", StringComparison.Ordinal)
                            && !name.StartsWith("Max", StringComparison.Ordinal)
                            && !name.StartsWith("Min", StringComparison.Ordinal))
                        || typeName.Contains("ActionIds", StringComparison.Ordinal))
                    {
                        actionConsts.Add(new ConstEntry(typeName, name, val, field.IsPublic));
                    }
                }
            }

            foreach (var prop in type.GetProperties(flags))
            {
                if (prop.PropertyType == typeof(ActionCatalog)
                    && prop.GetIndexParameters().Length == 0
                    && prop.GetValue(null) is ActionCatalog cat)
                {
                    foreach (var entry in cat.Entries)
                    {
                        if (seenCatalog.Add(entry.Key.Value))
                            catalogEntries.Add(entry);
                    }
                }
            }
        }

        return new JobNamespaceInspection(catalogEntries, actionConsts, statusConsts, allConstUints);
    }

    private static GameFactsSnapshot LoadSnapshot()
    {
        var repoRoot = LocateRepoRoot();
        var snapshotPath = Path.Combine(repoRoot, "config", "game-facts-snapshot.json");
        if (!File.Exists(snapshotPath))
            throw new FileNotFoundException($"Game facts snapshot not found at {snapshotPath}", snapshotPath);

        var json = File.ReadAllText(snapshotPath);
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        };
        var snapshot = JsonSerializer.Deserialize<GameFactsSnapshot>(json, options)
            ?? throw new InvalidDataException($"Failed to deserialize {snapshotPath}.");

        Assert.Equal(1, snapshot.SchemaVersion);
        Assert.NotEmpty(snapshot.Actions);
        Assert.NotEmpty(snapshot.Statuses);
        return snapshot;
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return dir?.FullName
            ?? throw new DirectoryNotFoundException($"AEAssist4.sln not found above {AppContext.BaseDirectory}");
    }

    private readonly record struct ConstEntry(string TypeName, string FieldName, uint Id, bool IsPublic);

    private sealed record JobNamespaceInspection(
        IReadOnlyList<ActionCatalogEntry> CatalogEntries,
        IReadOnlyList<ConstEntry> ActionConsts,
        IReadOnlyList<ConstEntry> StatusConsts,
        HashSet<uint> AllConstUints);

    private sealed class GameFactsSnapshot
    {
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; }

        [JsonPropertyName("xivapiSchema")]
        public string XivapiSchema { get; set; } = string.Empty;

        [JsonPropertyName("actions")]
        public Dictionary<string, SnapshotAction> Actions { get; set; } = new(StringComparer.Ordinal);

        [JsonPropertyName("statuses")]
        public Dictionary<string, SnapshotStatus> Statuses { get; set; } = new(StringComparer.Ordinal);

        [JsonPropertyName("pveProcStatusFamilies")]
        public Dictionary<string, List<uint>> PveProcStatusFamilies { get; set; } = new(StringComparer.Ordinal);

        [JsonPropertyName("procStatusToActions")]
        public Dictionary<string, List<uint>> ProcStatusToActions { get; set; } = new(StringComparer.Ordinal);
    }

    private sealed class SnapshotAction
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("classJob")]
        public string ClassJob { get; set; } = string.Empty;

        [JsonPropertyName("classJobCategory")]
        public string ClassJobCategory { get; set; } = string.Empty;

        [JsonPropertyName("level")]
        public int Level { get; set; }

        [JsonPropertyName("isPvP")]
        public bool IsPvP { get; set; }

        [JsonPropertyName("procStatusId")]
        public uint ProcStatusId { get; set; }

        [JsonPropertyName("castMs")]
        public int CastMs { get; set; }

        [JsonPropertyName("recastMs")]
        public int RecastMs { get; set; }

        [JsonPropertyName("effectRange")]
        public int EffectRange { get; set; }
    }

    private sealed class SnapshotStatus
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("classJobCategory")]
        public string ClassJobCategory { get; set; } = string.Empty;

        [JsonPropertyName("maxStacks")]
        public int MaxStacks { get; set; }

        [JsonPropertyName("isPvP")]
        public bool IsPvP { get; set; }
    }
}
