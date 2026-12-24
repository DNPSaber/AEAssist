using System.Collections.ObjectModel;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// ACR 对外可调度与可观测的能力清单纯值：包含稳定 <see cref="AcrId"/>、动作键、设置变更键（含框架爆发开关）、
/// 命名命令名、热键键、命名事实名与职业量谱字段名，供时间轴编辑器与离线校验工具使用。
/// </summary>
public sealed record AcrCapabilityManifest(
    string AcrId,
    IReadOnlyList<string> ActionKeys,
    IReadOnlyList<string> MutationKeys,
    IReadOnlyList<string> CommandNames,
    IReadOnlyList<string> HotkeyKeys,
    IReadOnlyList<string> FactNames,
    IReadOnlyList<string> JobGaugeFields)
{
    /// <summary>从 <see cref="RotationInfo"/>、未冻结或已声明的 <see cref="Rotation"/> 与可选量谱字段集合构建能力清单。</summary>
    public static AcrCapabilityManifest FromRotation(
        RotationInfo info,
        Rotation rotation,
        IReadOnlyList<string>? jobGaugeFields = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(rotation);
        return rotation.ExportCapabilityManifest(info, jobGaugeFields);
    }

    /// <summary>从已冻结的 <see cref="FrozenRotation"/> 构建能力清单。</summary>
    public static AcrCapabilityManifest FromFrozenRotation(
        RotationInfo info,
        FrozenRotation rotation,
        IReadOnlyList<string>? jobGaugeFields = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(rotation);
        return Build(
            info.RotationId.Value,
            rotation.ActionCatalog.Entries,
            rotation.Ui,
            rotation.Commands,
            rotation.Facts,
            jobGaugeFields);
    }

    internal static readonly System.Collections.Immutable.ImmutableArray<(string Key, string SettingKey, string ValuePreview, string Summary)> FrameworkMutations =
    [
        (FrameworkBurst.Enable, "framework.burst", "true", "Enable automatic burst actions."),
        (FrameworkBurst.Disable, "framework.burst", "false", "Suppress automatic burst actions."),
        (FrameworkInterrupt.Enable, "framework.interrupt", "true", "Enable automatic interrupt actions."),
        (FrameworkInterrupt.Disable, "framework.interrupt", "false", "Suppress automatic interrupt actions."),
        (FrameworkAoe.Enable, "framework.aoe", "true", "Enable automatic AoE actions."),
        (FrameworkAoe.Disable, "framework.aoe", "false", "Suppress automatic AoE actions."),
    ];

    internal static AcrCapabilityManifest Build(
        string acrId,
        IReadOnlyList<ActionCatalogEntry> actions,
        RotationUi? ui,
        IReadOnlyList<Command> commands,
        IReadOnlyList<RotationFactDeclaration> facts,
        IReadOnlyList<string>? jobGaugeFields)
    {
        var actionKeys = DistinctSorted(actions.Select(static a => a.Key.Value));

        var mutationList = new List<string>();
        if (ui is not null)
        {
            for (var index = 0; index < ui.Mutations.Count; index++)
                mutationList.Add(ui.Mutations[index].Key);
        }
        for (var index = 0; index < FrameworkMutations.Length; index++)
            mutationList.Add(FrameworkMutations[index].Key);
        var mutationKeys = DistinctSorted(mutationList);

        var commandNames = DistinctSorted(commands.Select(static c => c.Name).Concat(FrameworkHostCommands.All));
        var hotkeyKeys = DistinctSorted(ui?.Hotkeys.Select(static h => h.Key));
        var factNames = DistinctSorted(facts.Select(static f => f.Name));
        var gaugeFields = DistinctSorted(jobGaugeFields);

        return new AcrCapabilityManifest(
            acrId,
            actionKeys,
            mutationKeys,
            commandNames,
            hotkeyKeys,
            factNames,
            gaugeFields);
    }

    internal static ReadOnlyCollection<string> DistinctSorted(IEnumerable<string>? items)
    {
        if (items is null)
            return ReadOnlyCollection<string>.Empty;

        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (!string.IsNullOrWhiteSpace(item))
                set.Add(item);
        }

        if (set.Count == 0)
            return ReadOnlyCollection<string>.Empty;

        var result = set.ToArray();
        Array.Sort(result, StringComparer.Ordinal);
        return Array.AsReadOnly(result);
    }
}
