using System.Text.RegularExpressions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.TargetSelector;

// 从状态表说明解析出的通用伤害限制：目标带「未持有指定状态则免伤」状态，或玩家带「只能/不能伤害某目标」状态。
internal sealed class StatusDamageRuleSet
{
    // 同名状态（例如不同版本的同名「强制死斗」）按图标相邻消歧；找不到相邻图标时回退到全部同名状态。
    private const long IconPairDistance = 8;

    // 说明文本来自客户端状态表，正则里的中文按 AEAS0001 用 \uXXXX 转义（同样处理全角标点）。
    private static readonly Regex RequiredCn = new(@"\u672A\u88AB\u8D4B\u4E88(?<name>[^\uFF0C\u3002\uFF1B]+?)\u72B6\u6001\u7684\u5BF9\u8C61\u65E0\u6CD5\u5BF9\u81EA\u8EAB\u9020\u6210\u4F24\u5BB3", RegexOptions.Compiled);
    private static readonly Regex RequiredEn = new(@"not been dubbed (?<name>.+?) is nullified", RegexOptions.Compiled);
    private static readonly Regex BlockedByPlayerCn = new(@"(?<name>[^\uFF0C\u3002\uFF1B]+?)\u72B6\u6001\u7684\u73A9\u5BB6\u65E0\u6CD5\u9020\u6210\u4F24\u5BB3", RegexOptions.Compiled);
    private static readonly Regex BlockedByPlayerEn = new(@"players under a (?<name>.+?) are ineffective", RegexOptions.Compiled);
    private static readonly Regex AllowedTargetCn = new(@"\u65E0\u6CD5\u5BF9(?<name>[^\uFF0C\u3002\uFF1B]+?)\u4E4B\u5916\u7684\u654C\u4EBA\u9020\u6210\u4F24\u5BB3", RegexOptions.Compiled);
    private static readonly Regex AllowedTargetEn = new(@"fight only (?<name>.+?)\.", RegexOptions.Compiled);
    private static readonly Regex BlockedTargetCn = new(@"\u5BF9(?<name>[^\uFF0C\u3002\uFF1B]+?)\u7684?\u653B\u51FB\u65E0\u6548", RegexOptions.Compiled);
    private static readonly Regex BlockedTargetEn = new(@"ineffective against targets (?<name>.+?)\.", RegexOptions.Compiled);
    private static readonly Regex BlockedTargetEn2 = new(@"dealing of damage to (?<name>.+?)\.", RegexOptions.Compiled);
    private static readonly Regex GateHint = new(@"\u4F24\u5BB3|\u65E0\u6548|damage|ineffective|nullified|fight only",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // 目标状态 → 玩家必须持有的状态（任一即可），缺失时该目标不可受伤。
    private readonly Dictionary<uint, uint[]> _requiredPlayerStatuses = new();
    // 目标状态 → 玩家持有其中之一时该目标不可受伤。
    private readonly Dictionary<uint, uint[]> _blockingPlayerStatuses = new();
    // 玩家状态 → 唯一可伤害的目标名（其余目标全部排除）。
    private readonly Dictionary<uint, string> _allowedTargetNames = new();
    // 玩家状态 → 禁止伤害的目标名。
    private readonly Dictionary<uint, string> _blockedTargetNames = new();
    // 玩家状态 → 禁止伤害的目标状态（按状态名称对应）。
    private readonly Dictionary<uint, uint[]> _blockedTargetStatuses = new();
    private readonly Func<uint, string?> _bnpcNameLookup;
    private readonly Dictionary<uint, string?> _bnpcNameCache = new(64);
    private readonly HashSet<uint> _frameBlockedStatusIds = new();
    private readonly HashSet<string> _frameBlockedNames = new(StringComparer.Ordinal);
    private string? _frameAllowedName;

    private StatusDamageRuleSet(Func<uint, string?> bnpcNameLookup) => _bnpcNameLookup = bnpcNameLookup;

    public int RuleCount => _requiredPlayerStatuses.Count + _blockingPlayerStatuses.Count + _allowedTargetNames.Count
        + _blockedTargetNames.Count + _blockedTargetStatuses.Count;

    public static StatusDamageRuleSet Parse(IReadOnlyList<StatusTextInfo> statuses, Func<uint, string?> bnpcNameLookup)
    {
        var rules = new StatusDamageRuleSet(bnpcNameLookup);
        var byName = new Dictionary<string, List<StatusTextInfo>>(StringComparer.Ordinal);
        foreach (var status in statuses)
        {
            if (status.Name.Length == 0)
                continue;
            if (!byName.TryGetValue(status.Name, out var sameName))
                byName[status.Name] = sameName = new List<StatusTextInfo>(2);
            sameName.Add(status);
        }

        uint[] ResolveStatusIds(string name, in StatusTextInfo source)
        {
            if (!byName.TryGetValue(name, out var sameName) || sameName.Count == 0)
                return [];
            if (sameName.Count == 1)
                return [sameName[0].StatusId];
            var paired = new List<StatusTextInfo>(sameName.Count);
            foreach (var candidate in sameName)
                if (Math.Abs((long)candidate.Icon - source.Icon) <= IconPairDistance)
                    paired.Add(candidate);
            if (paired.Count == 1)
                return [paired[0].StatusId];
            if (paired.Count > 1)
            {
                // 平行连续同名状态块（例如 5357..5364 与 5365..5372）按偏移量一一配对。
                if (TryGetContiguousRun(paired, out var targetRunStart)
                    && source.Name.Length > 0
                    && byName.TryGetValue(source.Name, out var sourceSameName)
                    && sourceSameName.Count >= paired.Count)
                {
                    var sourceGroup = new List<StatusTextInfo>(sourceSameName.Count);
                    foreach (var candidate in sourceSameName)
                        if (Math.Abs((long)candidate.Icon - source.Icon) <= IconPairDistance)
                            sourceGroup.Add(candidate);
                    if (sourceGroup.Count == paired.Count
                        && TryGetContiguousRun(sourceGroup, out var sourceRunStart))
                    {
                        var offset = source.StatusId - sourceRunStart;
                        if (offset < (uint)paired.Count)
                            return [targetRunStart + offset];
                    }
                }

                var pairedIds = new uint[paired.Count];
                for (var i = 0; i < pairedIds.Length; i++)
                    pairedIds[i] = paired[i].StatusId;
                return pairedIds;
            }
            var all = new uint[sameName.Count];
            for (var i = 0; i < all.Length; i++)
                all[i] = sameName[i].StatusId;
            return all;
        }

        static bool TryGetContiguousRun(List<StatusTextInfo> items, out uint runStart)
        {
            runStart = 0;
            if (items.Count <= 1)
                return false;
            var min = items[0].StatusId;
            var max = min;
            for (var i = 1; i < items.Count; i++)
            {
                var id = items[i].StatusId;
                if (id < min)
                    min = id;
                if (id > max)
                    max = id;
            }
            if ((ulong)max - min + 1UL != (ulong)items.Count)
                return false;
            for (var i = 0; i < items.Count; i++)
                for (var j = i + 1; j < items.Count; j++)
                    if (items[i].StatusId == items[j].StatusId)
                        return false;
            runStart = min;
            return true;
        }

        foreach (var status in statuses)
        {
            var description = status.Description;
            if (description.Length == 0 || !MayDescribeDamageGate(description))
                continue;

            var match = RequiredCn.Match(description);
            if (!match.Success)
                match = RequiredEn.Match(description);
            if (match.Success && ResolveStatusIds(match.Groups["name"].Value, in status) is { Length: > 0 } required)
                rules._requiredPlayerStatuses[status.StatusId] = required;

            match = BlockedByPlayerCn.Match(description);
            if (!match.Success)
                match = BlockedByPlayerEn.Match(description);
            if (match.Success && ResolveStatusIds(match.Groups["name"].Value, in status) is { Length: > 0 } blockers)
                rules._blockingPlayerStatuses[status.StatusId] = blockers;

            match = AllowedTargetCn.Match(description);
            if (!match.Success)
                match = AllowedTargetEn.Match(description);
            if (match.Success)
                rules._allowedTargetNames[status.StatusId] = match.Groups["name"].Value;

            match = BlockedTargetCn.Match(description);
            if (!match.Success)
                match = BlockedTargetEn.Match(description);
            if (!match.Success)
                match = BlockedTargetEn2.Match(description);
            if (match.Success)
            {
                var name = match.Groups["name"].Value;
                rules._blockedTargetNames[status.StatusId] = name;
                if (ResolveStatusIds(name, in status) is { Length: > 0 } blockedStatuses)
                    rules._blockedTargetStatuses[status.StatusId] = blockedStatuses;
            }
        }

        return rules;
    }

    private static bool MayDescribeDamageGate(string description) => GateHint.IsMatch(description);

    /// <summary>把当前帧中玩家无法造成伤害的目标 ObjectId 加入 blockedTargets。</summary>
    public void CollectBlockedTargets(in CombatFrame frame, HashSet<ulong> blockedTargets) =>
        CollectTargetGatesCore(frame, blockedTargets, preferredTargets: null);

    /// <summary>收集当前帧中玩家无法造成伤害的目标，以及玩家满足其状态要求的优先目标。</summary>
    public void CollectTargetGates(in CombatFrame frame, HashSet<ulong> blockedTargets, HashSet<ulong> preferredTargets) =>
        CollectTargetGatesCore(frame, blockedTargets, preferredTargets);

    private void CollectTargetGatesCore(in CombatFrame frame, HashSet<ulong> blockedTargets, HashSet<ulong>? preferredTargets)
    {
        if (RuleCount == 0)
            return;

        // 表只提供「目标状态 → 玩家需要什么状态」的配对；能不能打由当前帧里玩家实际持有的状态决定。
        var statuses = frame.Statuses.Span;
        var playerId = frame.Player.ObjectId;

        // 先看玩家当前帧的状态：带「只能伤害某目标」时记录唯一可打的目标名，带「对某目标无效」时记录禁止的目标。
        _frameAllowedName = null;
        _frameBlockedNames.Clear();
        _frameBlockedStatusIds.Clear();
        foreach (ref readonly var status in statuses)
        {
            if (status.TargetObjectId != playerId)
                continue;
            if (_allowedTargetNames.TryGetValue(status.StatusId, out var allowed))
                _frameAllowedName = allowed;
            if (_blockedTargetNames.TryGetValue(status.StatusId, out var blockedName))
                _frameBlockedNames.Add(blockedName);
            if (_blockedTargetStatuses.TryGetValue(status.StatusId, out var blockedStatuses))
                foreach (var blockedStatus in blockedStatuses)
                    _frameBlockedStatusIds.Add(blockedStatus);
        }

        foreach (ref readonly var status in statuses)
        {
            var targetId = status.TargetObjectId;
            if (targetId == playerId || targetId == 0)
                continue;

            var blocked = false;
            var matchedRequirement = false;
            if (_requiredPlayerStatuses.TryGetValue(status.StatusId, out var required))
            {
                if (PlayerHasAnyStatus(frame, required))
                    matchedRequirement = true;
                else
                    blocked = true;
            }
            if (!blocked && _blockingPlayerStatuses.TryGetValue(status.StatusId, out var blockers))
                blocked = PlayerHasAnyStatus(frame, blockers);
            if (!blocked && _frameBlockedStatusIds.Count > 0 && _frameBlockedStatusIds.Contains(status.StatusId))
                blocked = true;
            if (blocked)
            {
                blockedTargets.Add(targetId);
                preferredTargets?.Remove(targetId);
            }
            else if (matchedRequirement && preferredTargets is not null && !blockedTargets.Contains(targetId))
            {
                preferredTargets.Add(targetId);
            }
        }

        if (_frameAllowedName is null && _frameBlockedNames.Count == 0)
            return;

        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == 0 || entity.ObjectId == playerId || entity.BattleNpcNameId is not { } nameId)
                continue;
            var name = ResolveBnpcName(nameId);
            if (_frameAllowedName is not null && !string.Equals(name, _frameAllowedName, StringComparison.Ordinal))
            {
                blockedTargets.Add(entity.ObjectId);
                preferredTargets?.Remove(entity.ObjectId);
            }
            else if (name is not null && _frameBlockedNames.Count > 0 && _frameBlockedNames.Contains(name))
            {
                blockedTargets.Add(entity.ObjectId);
                preferredTargets?.Remove(entity.ObjectId);
            }
        }
    }

    private static bool PlayerHasAnyStatus(in CombatFrame frame, uint[] statusIds)
    {
        var playerId = frame.Player.ObjectId;
        foreach (var statusId in statusIds)
            if (FrameQuery.Status(frame, playerId, statusId) is not null)
                return true;
        return false;
    }

    private string? ResolveBnpcName(uint nameId)
    {
        if (_bnpcNameCache.TryGetValue(nameId, out var name))
            return name;
        name = _bnpcNameLookup(nameId);
        _bnpcNameCache[nameId] = name;
        return name;
    }
}
