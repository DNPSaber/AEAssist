using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatRoutine;

// 客户端可见的技能说明，以及从说明里解析出的威力。
//
// 为什么需要它：`Action` 表没有威力列（只有 `Cast100ms`/`Recast100ms`/`Range` 这些），客户端 tooltip
// 上那句“威力：220”来自 `ActionTransient.Description`。模拟器要一份威力表，只能从这段文本里取；
// 把解析结果和原文一起报出来，才能一眼分清“解析漏了”和“游戏里本来就这么写”。
//
// 条目来自**当前 rotation 的动作表**（帧上的 `ActionStates`），所以这里不写死任何职业的动作 id。
// 说明按客户端语言解析：中文/日文是“威力：N”，英文是“potency of N”。
[Service(typeof(IDebugStateProvider))]
internal sealed partial class ActionPotencyDebugStateProvider(IMemApiData data, ICombatRoutineService service) : IDebugStateProvider
{
    private const string ActionsSection = "actions";

    // `\u5a01\u529b` 是“威力”：字面量里不许出现中文（AEAS0001），正则里用转义。
    // `of` 可选：部分说明写成 “Potency: N” 而不是 “potency of N”。
    [GeneratedRegex(
        @"(?:\u5a01\u529b|potency)\s*(?:of)?\s*[\uFF1A:]?\s*([0-9][0-9,]*)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250)]
    private static partial Regex PotencyRegex();

    private static readonly Regex PotencyPattern = PotencyRegex();

    public IReadOnlyList<DebugSectionInfo> Sections { get; } =
    [
        new(ActionsSection, "Client-visible action tooltip text and the potency numbers parsed from it, for every action in the active rotation's catalog.")
    ];

    public bool Project(string section, JsonObject target, DebugProjectionLimits limits)
    {
        if (section != ActionsSection)
            return false;

        // 帧上的动作表是借用内存（`CombatFrame` 只保证 callback 内有效）；这里读的是发布方复用的
        // 那块缓冲，内容可能已经翻到下一帧，但长度与条目顺序不会变形，作为“列目录”够用。
        var states = service.Snapshot.LastFrame.ActionStates.Span;
        if (states.Length == 0)
            return false;

        var entries = new JsonObject();
        var count = 0;
        foreach (var state in states)
        {
            var id = state.CanonicalId;
            if (id == 0)
                continue;

            // 以 id 为键：`MaxCollectionItems` 只截数组，不截对象；而 Bard 的动作表有 40 条，
            // 用数组会被投影器静默截到 32 条。
            var key = id.ToString(CultureInfo.InvariantCulture);
            if (entries.ContainsKey(key))
                continue;
            if (!data.TryGetActionText(id, out var name, out var description, out var macro))
                continue;

            var potencies = new JsonArray();
            foreach (Match match in PotencyPattern.Matches(description))
            {
                if (int.TryParse(match.Groups[1].Value.Replace(",", string.Empty, StringComparison.Ordinal),
                        NumberStyles.None, CultureInfo.InvariantCulture, out var potency))
                    potencies.Add(potency);
            }

            var entry = new JsonObject
            {
                ["key"] = state.ActionKey.Value,
                ["name"] = name,
                ["potencies"] = potencies,
                ["description"] = description
            };
            // 只给“说明里没解析出威力”的条目附宏表示：数字在中文说明里常是 SeString 参数，
            // `ToString()` 会留下空位。全量附宏会把 section 撑过 64 KB，而被整段判成不可用。
            if (potencies.Count == 0)
                entry["macro"] = macro;
            // 充能读数与 `cd`/`link` 行同源（帧上的动作表），让 RPC 也能回答"碎心箭现在几层、还要多久"。
            if (state.ResolvedId is { } resolvedId)
                entry["resolvedId"] = resolvedId;
            if (state.CurrentCharges is { } currentCharges)
                entry["charges"] = currentCharges;
            if (state.MaximumCharges is { } maximumCharges)
                entry["maxCharges"] = maximumCharges;
            if (state.CooldownRemainingMs is { } cooldownRemaining)
                entry["cooldownRemainingMs"] = cooldownRemaining;
            if (state.CooldownDurationMs is { } cooldownDuration)
                entry["cooldownDurationMs"] = cooldownDuration;
            if (state.IsUsable is { } usable)
                entry["isUsable"] = usable;
            entries[key] = entry;
            count++;
        }

        target["entries"] = entries;
        target["catalogEntries"] = states.Length;
        target["resolved"] = count;
        return true;
    }
}
