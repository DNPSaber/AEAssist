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

    // 远敏三职业 10% 减伤互相互斥，职业事实中会引用同职能另两个职业的状态 ID 用于判重。
    private static readonly HashSet<(JobId Job, uint StatusId)> AllowedCrossJobStatuses =
    [
        (JobId.Bard, 1826u),      // Shield Samba (DNC)
        (JobId.Bard, 1951u),      // Tactician (MCH)
        (JobId.Dancer, 1934u),    // Troubadour (BRD)
        (JobId.Dancer, 1951u),    // Tactician (MCH)
        (JobId.Machinist, 1934u), // Troubadour (BRD)
        (JobId.Machinist, 1826u), // Shield Samba (DNC)
    ];

    // 明确允许的间接/召唤物/变身派生 AoE 技能：玩家施放命令本身的 Lumina EffectRange=0，实际 AoE 伤害由派生动作、地面区域引爆或召唤物/分身技能打出。
    private static readonly HashSet<uint> AllowedIndirectAoeActionIds =
    [
        37022u, // AST Minor Arcana：热键栏命令本身无范围，实际切出王冠之领主（20m AoE）结算伤害
        25755u, // DRK Salt and Darkness：引爆地面腐秽大地（Salted Earth）区域触发 5m 间接 AoE，玩家命令本身 EffectRange=0
        25774u, // NIN Phantom Kamaitachi：命令分身（Bunshin）发动 5m AoE，玩家本体命令 EffectRange=0
        25805u, // SMN Summon Ifrit：召唤技能本身 EffectRange=0，实际 5m AoE 由火神出场技打出
        25838u, // SMN Summon Ifrit II：同上，升级版火神召唤技能本身 EffectRange=0
        25806u, // SMN Summon Titan：召唤技能本身 EffectRange=0，实际 5m AoE 由土神出场技打出
        25839u, // SMN Summon Titan II：同上，升级版土神召唤技能本身 EffectRange=0
        25807u, // SMN Summon Garuda：召唤技能本身 EffectRange=0，实际 5m AoE 由风神出场技打出
        25840u, // SMN Summon Garuda II：同上，升级版风神召唤技能本身 EffectRange=0
        7429u,  // SMN Enkindle Bahamut：指令巴哈姆特释放死星核爆（5m AoE），玩家指令本身 EffectRange=0
        16516u, // SMN Enkindle Phoenix：指令不死鸟释放灵泉之炎（5m AoE），玩家指令本身 EffectRange=0
        36998u, // SMN Enkindle Solar Bahamut：指令烈日巴哈姆特释放极光核爆（5m AoE），玩家指令本身 EffectRange=0
    ];

    // 23 个内置职业在 Lumina ClassJobCategory 中合法出现的职业/基础职业缩写集合。
    private static readonly Dictionary<JobId, string[]> JobClassAbbreviations = new()
    {
        [JobId.Astrologian] = ["AST"],
        [JobId.Bard] = ["ARC", "BRD"],
        [JobId.Beastmaster] = ["BST"],
        [JobId.BlackMage] = ["THM", "BLM"],
        [JobId.BlueMage] = ["BLU"],
        [JobId.Dancer] = ["DNC"],
        [JobId.DarkKnight] = ["DRK"],
        [JobId.Dragoon] = ["LNC", "DRG"],
        [JobId.Gunbreaker] = ["GNB"],
        [JobId.Machinist] = ["MCH"],
        [JobId.Monk] = ["PGL", "MNK"],
        [JobId.Ninja] = ["ROG", "NIN"],
        [JobId.Paladin] = ["GLA", "PLD"],
        [JobId.Pictomancer] = ["PCT"],
        [JobId.Reaper] = ["RPR"],
        [JobId.RedMage] = ["RDM"],
        [JobId.Sage] = ["SGE"],
        [JobId.Samurai] = ["SAM"],
        [JobId.Scholar] = ["ACN", "SCH"],
        [JobId.Summoner] = ["ACN", "SMN"],
        [JobId.Viper] = ["VPR"],
        [JobId.Warrior] = ["MRD", "WAR"],
        [JobId.WhiteMage] = ["CNJ", "WHM"],
    };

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
                if (entry.AreaDamageReplacementId is > 0 and var areaDamageId)
                    actionIds.Add(areaDamageId);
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

    [Fact]
    public void EveryJobActionAndStatusMatchesJobClassCategory()
    {
        var snapshot = CachedSnapshot.Value;
        var violations = new List<string>();

        foreach (var jobDef in JobCatalog.All.OrderBy(j => j.Job.ToString(), StringComparer.Ordinal))
        {
            Assert.True(JobClassAbbreviations.ContainsKey(jobDef.Job), $"Missing ClassJobCategory mapping for {jobDef.Job}");
            var reflection = InspectJobNamespace(jobDef);

            foreach (var actionConst in reflection.ActionConsts)
            {
                if (actionConst.Id == 0)
                    continue;

                var key = actionConst.Id.ToString(CultureInfo.InvariantCulture);
                if (snapshot.Actions.TryGetValue(key, out var actionFact)
                    && !IsClassJobCategoryCompatible(jobDef.Job, actionFact.ClassJobCategory, allowEmpty: false))
                {
                    violations.Add(
                        $"{jobDef.Job}: action const {actionConst.TypeName}.{actionConst.FieldName} = {actionConst.Id} ({actionFact.Name}) has incompatible ClassJobCategory '{actionFact.ClassJobCategory}'");
                }
            }

            foreach (var statusConst in reflection.StatusConsts)
            {
                if (statusConst.Id == 0 || (!statusConst.IsPublic && statusConst.Id >= SyntheticSimulatorStatusThreshold))
                    continue;

                if (AllowedCrossJobStatuses.Contains((jobDef.Job, statusConst.Id)))
                    continue;

                var key = statusConst.Id.ToString(CultureInfo.InvariantCulture);
                if (snapshot.Statuses.TryGetValue(key, out var statusFact)
                    && !IsClassJobCategoryCompatible(jobDef.Job, statusFact.ClassJobCategory, allowEmpty: true))
                {
                    violations.Add(
                        $"{jobDef.Job}: status const {statusConst.TypeName}.{statusConst.FieldName} = {statusConst.Id} ({statusFact.Name}) has incompatible ClassJobCategory '{statusFact.ClassJobCategory}'");
                }
            }

            foreach (var entry in reflection.CatalogEntries)
            {
                if (entry.Kind is ActionKind.Item or ActionKind.Potion or ActionKind.Virtual)
                    continue;

                CheckCatalogActionCategory(snapshot, jobDef.Job, entry.Key.Value, entry.CanonicalId, "CanonicalId", violations);
                if (entry.AoeReplacementId is > 0 and var aoeId)
                    CheckCatalogActionCategory(snapshot, jobDef.Job, entry.Key.Value, aoeId, "AoeReplacementId", violations);
                if (entry.AreaDamageReplacementId is > 0 and var areaDamageId)
                    CheckCatalogActionCategory(snapshot, jobDef.Job, entry.Key.Value, areaDamageId, "AreaDamageReplacementId", violations);
            }

            var modeledStatuses = new HashSet<uint>();
            foreach (var spec in jobDef.World.ActionsForLevel(100))
            {
                if (spec.Kind is not (SimulatedActionKind.Item or SimulatedActionKind.Potion))
                {
                    CheckSpecActionCategory(snapshot, jobDef.Job, spec.ActionId, "ActionId", violations);
                    if (spec.CanonicalId > 0)
                        CheckSpecActionCategory(snapshot, jobDef.Job, spec.CanonicalId, "CanonicalId", violations);
                    if (spec.ReplacementInto > 0)
                        CheckSpecActionCategory(snapshot, jobDef.Job, spec.ReplacementInto, "ReplacementInto", violations);
                }

                CollectModeledStatuses(spec, modeledStatuses);
            }

            foreach (var statusId in modeledStatuses.Order())
            {
                if (statusId >= SyntheticSimulatorStatusThreshold || AllowedCrossJobStatuses.Contains((jobDef.Job, statusId)))
                    continue;

                var key = statusId.ToString(CultureInfo.InvariantCulture);
                if (snapshot.Statuses.TryGetValue(key, out var statusFact)
                    && !IsClassJobCategoryCompatible(jobDef.Job, statusFact.ClassJobCategory, allowEmpty: true))
                {
                    violations.Add(
                        $"{jobDef.Job}: modeled status {statusId} ({statusFact.Name}) has incompatible ClassJobCategory '{statusFact.ClassJobCategory}'");
                }
            }
        }

        if (violations.Count > 0)
            Assert.Fail($"Job ClassJobCategory compatibility violations ({violations.Count}):\n" + string.Join("\n", violations));
    }

    [Fact]
    public void EverySimulatedActionSpecRespectsSnapshotCastAoeAndStackBounds()
    {
        var snapshot = CachedSnapshot.Value;
        var violations = new List<string>();

        foreach (var jobDef in JobCatalog.All.OrderBy(j => j.Job.ToString(), StringComparer.Ordinal))
        {
            foreach (var spec in jobDef.World.ActionsForLevel(100))
            {
                if (spec.Kind is SimulatedActionKind.Item or SimulatedActionKind.Potion || spec.ActionId == 0)
                    continue;

                var actionKey = spec.ActionId.ToString(CultureInfo.InvariantCulture);
                if (snapshot.Actions.TryGetValue(actionKey, out var actionFact))
                {
                    // 特性只会缩短或免除咏唱，绝不会把瞬发技能或短读条技能加长到超过 Lumina 基线。
                    if (spec.CastMs > actionFact.CastMs)
                    {
                        violations.Add(
                            $"{jobDef.Job}: action {spec.ActionId} ({actionFact.Name}) CastMs={spec.CastMs} exceeds snapshot CastMs={actionFact.CastMs}");
                    }

                    // 单体技能（EffectRange=0）不应被错误建模为 AoE（扇形/直线/圆半径均需对应非零 EffectRange），
                    // 仅放行通过召唤物、分身、地面引爆或指令变身间接造成 AoE 的白名单技能。
                    if (spec.AoeRadiusYalms > 0f
                        && actionFact.EffectRange <= 0
                        && !AllowedIndirectAoeActionIds.Contains(spec.ActionId))
                    {
                        violations.Add(
                            $"{jobDef.Job}: action {spec.ActionId} ({actionFact.Name}) declares AoeRadiusYalms={spec.AoeRadiusYalms} but snapshot EffectRange={actionFact.EffectRange}");
                    }
                }

                if (spec.AppliedStatuses is null)
                    continue;

                foreach (var app in spec.AppliedStatuses)
                {
                    if (app.StatusId == 0 || app.StatusId >= SyntheticSimulatorStatusThreshold)
                        continue;

                    var statusKey = app.StatusId.ToString(CultureInfo.InvariantCulture);
                    if (!snapshot.Statuses.TryGetValue(statusKey, out var statusFact))
                        continue;

                    var maxAllowedStacks = Math.Max(1, statusFact.MaxStacks);
                    if (app.Stacks > maxAllowedStacks)
                    {
                        violations.Add(
                            $"{jobDef.Job}: action {spec.ActionId} applies status {app.StatusId} ({statusFact.Name}) with Stacks={app.Stacks}, exceeding snapshot MaxStacks={statusFact.MaxStacks}");
                    }
                }
            }
        }

        if (violations.Count > 0)
            Assert.Fail($"SimulatedActionSpec snapshot bounds violations ({violations.Count}):\n" + string.Join("\n", violations));
    }

    private static void CheckCatalogActionCategory(
        GameFactsSnapshot snapshot, JobId job, string entryKey, uint actionId, string fieldName, List<string> violations)
    {
        if (actionId == 0)
            return;

        var key = actionId.ToString(CultureInfo.InvariantCulture);
        if (!snapshot.Actions.TryGetValue(key, out var actionFact))
        {
            violations.Add($"{job}: catalog entry '{entryKey}' {fieldName}={actionId} missing from snapshot.actions");
            return;
        }

        if (actionFact.IsPvP)
        {
            violations.Add($"{job}: catalog entry '{entryKey}' {fieldName}={actionId} ({actionFact.Name}) is PvP");
        }
        else if (!IsClassJobCategoryCompatible(job, actionFact.ClassJobCategory, allowEmpty: false))
        {
            violations.Add(
                $"{job}: catalog entry '{entryKey}' {fieldName}={actionId} ({actionFact.Name}) has incompatible ClassJobCategory '{actionFact.ClassJobCategory}'");
        }
    }

    private static void CheckSpecActionCategory(
        GameFactsSnapshot snapshot, JobId job, uint actionId, string fieldName, List<string> violations)
    {
        if (actionId == 0)
            return;

        var key = actionId.ToString(CultureInfo.InvariantCulture);
        if (snapshot.Actions.TryGetValue(key, out var actionFact)
            && !IsClassJobCategoryCompatible(job, actionFact.ClassJobCategory, allowEmpty: false))
        {
            violations.Add(
                $"{job}: SimulatedActionSpec {fieldName}={actionId} ({actionFact.Name}) has incompatible ClassJobCategory '{actionFact.ClassJobCategory}'");
        }
    }

    private static bool IsClassJobCategoryCompatible(JobId job, string category, bool allowEmpty)
    {
        if (string.IsNullOrWhiteSpace(category))
            return allowEmpty;

        if (string.Equals(category, "All Classes", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!JobClassAbbreviations.TryGetValue(job, out var allowedCodes))
            return false;

        foreach (var token in category.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var code in allowedCodes)
            {
                if (string.Equals(token, code, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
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
