using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AEAssist4.DutyFlow;

/// <summary>副本流程步骤自动命名的输出语言。</summary>
public enum DutyFlowLabelLanguage : byte
{
    /// <summary>简体中文（如 <c>Boss1前·路径点1 (清怪)</c>）。</summary>
    Zh = 0,

    /// <summary>英文（如 <c>Pre-Boss 1 · Waypoint 1 (Clear)</c>）。</summary>
    En = 1
}

/// <summary>嵌入式步骤命名模板包（单语言）。</summary>
internal sealed class DutyFlowLabelPack
{
    public string PreBossPrefix { get; init; } = string.Empty;
    public string PostBossPrefix { get; init; } = string.Empty;
    public string BossLabel { get; init; } = string.Empty;
    public string Waypoint { get; init; } = string.Empty;
    public string TagClear { get; init; } = string.Empty;
    public string TagPortal { get; init; } = string.Empty;
    public string TagLift { get; init; } = string.Empty;
    public string TagDoor { get; init; } = string.Empty;
    public string TagLever { get; init; } = string.Empty;
    public string TagChest { get; init; } = string.Empty;
    public string TagNpc { get; init; } = string.Empty;
    public string TagInteractShortcut { get; init; } = string.Empty;
    public string TagInteractGeneric { get; init; } = string.Empty;
    public string TagTransition { get; init; } = string.Empty;
    public string TagReturnTransition { get; init; } = string.Empty;
    public string TagShortcut { get; init; } = string.Empty;
    public string TagWaitPartyGathered { get; init; } = string.Empty;
    public string TagWaitOutOfCombat { get; init; } = string.Empty;
    public string TagWaitAreaChanged { get; init; } = string.Empty;
    public string TagWaitHealerMp { get; init; } = string.Empty;
    public string TagWaitInCombat { get; init; } = string.Empty;
    public string TagWaitDefault { get; init; } = string.Empty;
    public string TagScript { get; init; } = string.Empty;
}

/// <summary>嵌入式步骤命名模板根文档（反序列化自 <c>Loc/node-labels.json</c>）。</summary>
internal sealed class DutyFlowLabelCatalogFile
{
    public DutyFlowLabelPack Zh { get; init; } = new();
    public DutyFlowLabelPack En { get; init; } = new();
}

/// <summary>步骤命名模板 JSON 源生成序列化上下文。</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(DutyFlowLabelCatalogFile))]
internal sealed partial class DutyFlowLabelJsonContext : JsonSerializerContext
{
}

/// <summary>
/// 副本流程步骤可读命名器：按 <see cref="DutyFlowNodeKind.BossArena"/> 将节点序列划分为
/// Boss 前 / Boss 本身 / Boss 后阶段，为每个步骤生成简洁直观的语义名称，同时保持 <see cref="DutyFlowNode.Id"/> 稳定不变。
/// </summary>
public static partial class DutyFlowNodeLabeler
{
    private const string LabelResourceName = "AEAssist4.DutyFlow.Loc.node-labels.json";
    private const string CutsceneTransitionSentinel = "cutscene_transition";

    private static readonly DutyFlowLabelCatalogFile LabelCatalog = LoadLabelCatalog();

    /// <summary>
    /// 判断节点标签是否为空白或机械自动生成的占位名（如 <c>pull_1</c>、<c>route-1</c>、<c>record-event-3</c>、<c>f1_east_hall</c>、<c>Boss1</c>）。
    /// 校验器功能哨兵 <c>cutscene_transition</c> 与手工编写的自然语言标签返回 <c>false</c>。
    /// </summary>
    public static bool IsMechanicalLabel(string? label, string? nodeId = null)
    {
        if (string.IsNullOrWhiteSpace(label))
            return true;

        var trimmed = label.Trim();
        if (IsValidatorSentinel(trimmed))
            return false;

        if (!string.IsNullOrWhiteSpace(nodeId)
            && string.Equals(trimmed, nodeId.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (IsFixedMechanicalWord(trimmed))
            return true;

        return NumberedMechanicalPattern().IsMatch(trimmed)
            || PrefixedIdentifierPattern().IsMatch(trimmed);
    }

    /// <summary>
    /// 按节点序列生成与索引一一对应的规范可读名称数组。
    /// 对于已设置有效自定义名称的 <see cref="DutyFlowNodeKind.BossArena"/> 节点，保留原首领名；其余节点按阶段与语义生成。
    /// </summary>
    public static string[] GenerateLabels(
        IReadOnlyList<DutyFlowNode> nodes,
        DutyFlowLabelLanguage language = DutyFlowLabelLanguage.Zh)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (nodes.Count == 0)
            return [];

        var pack = GetPack(language);
        var totalBosses = 0;
        for (var i = 0; i < nodes.Count; i++)
        {
            if (nodes[i]?.Kind == DutyFlowNodeKind.BossArena)
                totalBosses++;
        }

        var labels = new string[nodes.Count];
        var seenBosses = 0;
        var stepInPhase = 0;

        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i] ?? throw new ArgumentException($"Node at index {i} is null.", nameof(nodes));
            if (node.Kind == DutyFlowNodeKind.BossArena)
            {
                seenBosses++;
                stepInPhase = 0;
                labels[i] = !IsMechanicalLabel(node.Label, node.Id)
                    ? node.Label!.Trim()
                    : FormatTemplate(pack.BossLabel, seenBosses);
                continue;
            }

            stepInPhase++;
            var phasePrefix = totalBosses == 0
                ? string.Empty
                : seenBosses < totalBosses
                    ? FormatTemplate(pack.PreBossPrefix, seenBosses + 1)
                    : FormatTemplate(pack.PostBossPrefix, totalBosses);

            var baseName = string.Concat(phasePrefix, FormatTemplate(pack.Waypoint, stepInPhase));
            var tag = ResolveSemanticTag(node, pack);
            labels[i] = string.IsNullOrEmpty(tag) ? baseName : $"{baseName} ({tag})";
        }

        return labels;
    }

    /// <summary>
    /// 计算每个节点用于界面展示的可读名称：保留有效的手工标签，仅对空白、机械标签或功能哨兵使用自动生成名称。
    /// </summary>
    public static string[] ResolveDisplayLabels(
        IReadOnlyList<DutyFlowNode> nodes,
        DutyFlowLabelLanguage language = DutyFlowLabelLanguage.Zh)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (nodes.Count == 0)
            return [];

        var generated = GenerateLabels(nodes, language);
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (!IsMechanicalLabel(node.Label, node.Id) && !IsValidatorSentinel(node.Label))
                generated[i] = node.Label!.Trim();
        }

        return generated;
    }

    /// <summary>
    /// 为文档中的节点原地填充可读 <see cref="DutyFlowNode.Label"/>（不修改 <see cref="DutyFlowNode.Id"/>），返回实际发生变更的节点数。
    /// 默认仅替换空白或机械标签；<paramref name="overwriteExisting"/> 为 <c>true</c> 时覆写手工标签（仍保护校验哨兵与自定义首领名）。
    /// </summary>
    public static int ApplyAutoLabels(
        DutyFlowDocument document,
        bool overwriteExisting = false,
        DutyFlowLabelLanguage language = DutyFlowLabelLanguage.Zh)
    {
        ArgumentNullException.ThrowIfNull(document);
        return ApplyAutoLabels(document.Nodes, overwriteExisting, language);
    }

    /// <summary>
    /// 为节点列表原地填充可读 <see cref="DutyFlowNode.Label"/>（不修改 <see cref="DutyFlowNode.Id"/>），返回实际发生变更的节点数。
    /// </summary>
    public static int ApplyAutoLabels(
        IReadOnlyList<DutyFlowNode> nodes,
        bool overwriteExisting = false,
        DutyFlowLabelLanguage language = DutyFlowLabelLanguage.Zh)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (nodes.Count == 0)
            return 0;

        var generated = GenerateLabels(nodes, language);
        var updated = 0;

        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (IsValidatorSentinel(node.Label))
                continue;

            if (!overwriteExisting && !IsMechanicalLabel(node.Label, node.Id))
                continue;

            var nextLabel = generated[i];
            if (!string.Equals(node.Label, nextLabel, StringComparison.Ordinal))
            {
                node.Label = nextLabel;
                updated++;
            }
        }

        return updated;
    }

    private static DutyFlowLabelPack GetPack(DutyFlowLabelLanguage language) => language switch
    {
        DutyFlowLabelLanguage.En => LabelCatalog.En,
        _ => LabelCatalog.Zh
    };

    private static string ResolveSemanticTag(DutyFlowNode node, DutyFlowLabelPack pack) => node.Kind switch
    {
        DutyFlowNodeKind.PullAnchor => node.ClearRadiusYalms > 0f ? pack.TagClear : string.Empty,
        DutyFlowNodeKind.Interactable => node.InteractableKind switch
        {
            DutyInteractableKind.Portal => pack.TagPortal,
            DutyInteractableKind.Lift => pack.TagLift,
            DutyInteractableKind.Door => pack.TagDoor,
            DutyInteractableKind.Lever => pack.TagLever,
            DutyInteractableKind.Chest => pack.TagChest,
            DutyInteractableKind.Npc => pack.TagNpc,
            DutyInteractableKind.Shortcut => pack.TagInteractShortcut,
            _ => pack.TagInteractGeneric
        },
        DutyFlowNodeKind.Transition => node.UseReturnSpell ? pack.TagReturnTransition : pack.TagTransition,
        DutyFlowNodeKind.Shortcut => pack.TagShortcut,
        DutyFlowNodeKind.Wait => node.WaitCondition switch
        {
            DutyFlowWaitCondition.PartyGathered => pack.TagWaitPartyGathered,
            DutyFlowWaitCondition.OutOfCombat => pack.TagWaitOutOfCombat,
            DutyFlowWaitCondition.AreaChanged => pack.TagWaitAreaChanged,
            DutyFlowWaitCondition.HealerMp => pack.TagWaitHealerMp,
            DutyFlowWaitCondition.InCombat => pack.TagWaitInCombat,
            _ => pack.TagWaitDefault
        },
        DutyFlowNodeKind.Script => pack.TagScript,
        _ => string.Empty
    };

    private static string FormatTemplate(string template, int number) =>
        string.Format(CultureInfo.InvariantCulture, template, number);

    private static bool IsValidatorSentinel(string? label) =>
        !string.IsNullOrWhiteSpace(label)
        && string.Equals(label.Trim(), CutsceneTransitionSentinel, StringComparison.OrdinalIgnoreCase);

    private static bool IsFixedMechanicalWord(string trimmed) =>
        trimmed.Equals("start", StringComparison.OrdinalIgnoreCase)
        || trimmed.Equals("landing", StringComparison.OrdinalIgnoreCase)
        || trimmed.Equals("teleport", StringComparison.OrdinalIgnoreCase)
        || trimmed.Equals("area-warp", StringComparison.OrdinalIgnoreCase)
        || trimmed.Equals("area_warp", StringComparison.OrdinalIgnoreCase);

    private static DutyFlowLabelCatalogFile LoadLabelCatalog()
    {
        using var stream = typeof(DutyFlowNodeLabeler).Assembly.GetManifestResourceStream(LabelResourceName)
            ?? throw new InvalidOperationException($"Missing embedded resource '{LabelResourceName}'.");
        return JsonSerializer.Deserialize(stream, DutyFlowLabelJsonContext.Default.DutyFlowLabelCatalogFile)
            ?? throw new InvalidOperationException($"Failed to deserialize embedded resource '{LabelResourceName}'.");
    }

    [GeneratedRegex(
        @"^(?:record[-_](?:event|route|jump)|pull|route|node|step|wp|waypoint|interact|interactable|boss|warp|transition|shortcut|wait|chest|door|lever|portal|lift|npc|event|jump|anchor|point|marker|manual)[\s_-]*\d+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberedMechanicalPattern();

    [GeneratedRegex(
        @"^(?:(?:lgb|record|wp|pull|boss|interact|warp|shortcut|transition|wait|chest|door|lever|portal|lift)[-_][a-z0-9_-]+|[fb]\d+_[a-z0-9_-]+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrefixedIdentifierPattern();
}
