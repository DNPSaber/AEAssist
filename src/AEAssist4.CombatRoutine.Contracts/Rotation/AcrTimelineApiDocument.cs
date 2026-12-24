using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>API 文档中的命名命令条目。</summary>
public sealed record AcrTimelineApiCommand(
    // 命令名。
    string Name,
    // 可选命令规格（含摘要、分类、参数与示例）。
    CommandSpec? Spec);

/// <summary>API 文档中的命名事实条目。</summary>
public sealed record AcrTimelineApiFact(
    // 事实名。
    string Name,
    // 事实值种类。
    RotationFactKind Kind,
    // 可选事实说明。
    string? Summary);

/// <summary>API 文档中的设置变更条目。</summary>
public sealed record AcrTimelineApiMutation(
    // mutation 键。
    string Key,
    // 目标设置键。
    string SettingKey,
    // 目标值种类。
    SettingValueKind ValueKind,
    // 固定值预览文本。
    string ValuePreview,
    // 可选说明。
    string? Summary)
{
    /// <summary>可选关联控件的完整标题 i18n key。</summary>
    public string? LabelKey { get; init; }

    /// <summary>可选关联控件的紧凑短标题 i18n key。</summary>
    public string? ShortLabelKey { get; init; }
}

/// <summary>API 文档中的热键条目。</summary>
public sealed record AcrTimelineApiHotkey(
    // 热键键。
    string Key,
    // 绑定目标种类。
    BindingKind BindingKind,
    // 绑定目标名。
    string BindingName,
    // 是否仅战斗中有效。
    bool CombatOnly)
{
    /// <summary>可选热键标题 i18n key。</summary>
    public string? LabelKey { get; init; }
}

/// <summary>
/// ACR 编译期时间轴 API 文档纯值模型：
/// 聚合包与循环元数据、带参数规格的命令、命名事实、设置变更、热键、动作键与职业量谱字段，
/// 提供确定性的 Markdown 与 JSON 序列化输出（无时间戳，全部按 Ordinal 排序）。
/// </summary>
public sealed record AcrTimelineApiDocument(
    // 包标识。
    string PackageId,
    // 循环标识。
    string RotationId,
    // 循环显示名称。
    string DisplayName,
    // 作者名。
    string Author,
    // 支持的职业列表（按数值升序）。
    IReadOnlyList<JobId> SupportedJobs,
    // 最低等级。
    int MinLevel,
    // 最高等级。
    int MaxLevel,
    // 契约 ABI 版本。
    int ContractVersion,
    // 已声明命令列表（按 Name 升序）。
    IReadOnlyList<AcrTimelineApiCommand> Commands,
    // 已声明命名事实列表（按 Name 升序）。
    IReadOnlyList<AcrTimelineApiFact> Facts,
    // 已声明设置变更列表（按 Key 升序，含框架爆发开关）。
    IReadOnlyList<AcrTimelineApiMutation> Mutations,
    // 已声明热键列表（按 Key 升序）。
    IReadOnlyList<AcrTimelineApiHotkey> Hotkeys,
    // 已声明动作目录键列表（按 Ordinal 升序）。
    IReadOnlyList<string> ActionKeys,
    // 已声明职业量谱字段列表（按 Ordinal 升序）。
    IReadOnlyList<string> JobGaugeFields)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>从 <see cref="PackageId"/>、<see cref="RotationInfo"/>、<see cref="Rotation"/> 与可选量谱字段构造 API 文档。</summary>
    public static AcrTimelineApiDocument FromRotation(
        PackageId packageId,
        RotationInfo info,
        Rotation rotation,
        IReadOnlyList<string>? jobGaugeFields = null,
        int contractVersion = CombatRoutineContractVersion.Current)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(rotation);
        return rotation.ExportTimelineApiDocument(packageId, info, jobGaugeFields, contractVersion);
    }

    /// <summary>从 <see cref="PackageId"/>、<see cref="RotationInfo"/>、已冻结 <see cref="FrozenRotation"/> 与可选量谱字段构造 API 文档。</summary>
    public static AcrTimelineApiDocument FromFrozenRotation(
        PackageId packageId,
        RotationInfo info,
        FrozenRotation rotation,
        IReadOnlyList<string>? jobGaugeFields = null,
        int contractVersion = CombatRoutineContractVersion.Current)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(rotation);
        return Build(
            packageId,
            info,
            rotation.ActionCatalog.Entries,
            rotation.Ui,
            rotation.Commands,
            rotation.Facts,
            jobGaugeFields,
            contractVersion);
    }

    internal static AcrTimelineApiDocument Build(
        PackageId packageId,
        RotationInfo info,
        IReadOnlyList<ActionCatalogEntry> actions,
        RotationUi? ui,
        IReadOnlyList<Command> commands,
        IReadOnlyList<RotationFactDeclaration> facts,
        IReadOnlyList<string>? jobGaugeFields,
        int contractVersion)
    {
        var jobs = info.SupportedJobs
            .Distinct()
            .OrderBy(static j => (uint)j)
            .ToArray();

        var commandMap = new Dictionary<string, AcrTimelineApiCommand>(StringComparer.Ordinal);
        foreach (var c in commands)
        {
            if (!string.IsNullOrWhiteSpace(c.Name))
                commandMap[c.Name] = new AcrTimelineApiCommand(c.Name, NormalizeSpec(c.Spec));
        }
        foreach (var hostCmd in FrameworkHostCommands.All)
        {
            commandMap[hostCmd] = new AcrTimelineApiCommand(hostCmd, NormalizeSpec(FrameworkHostCommands.TryGetSpec(hostCmd)));
        }

        var commandDocs = commandMap.Values
            .OrderBy(static c => c.Name, StringComparer.Ordinal)
            .ToArray();

        var factMap = new Dictionary<string, AcrTimelineApiFact>(StringComparer.Ordinal);
        foreach (var f in facts)
        {
            if (!string.IsNullOrWhiteSpace(f.Name))
                factMap.TryAdd(f.Name, new AcrTimelineApiFact(f.Name, f.Kind, f.Summary));
        }
        var factDocs = factMap.Values
            .OrderBy(static f => f.Name, StringComparer.Ordinal)
            .ToArray();

        var controlByKey = new Dictionary<string, UiControl>(StringComparer.Ordinal);
        if (ui is not null)
        {
            foreach (var control in ui.Controls)
            {
                if (!string.IsNullOrWhiteSpace(control.Key))
                    controlByKey.TryAdd(control.Key, control);
            }
            foreach (var setting in ui.Settings)
            {
                if (!string.IsNullOrWhiteSpace(setting.Key))
                    controlByKey.TryAdd(setting.Key, setting);
            }
        }

        var mutationMap = new Dictionary<string, AcrTimelineApiMutation>(StringComparer.Ordinal);
        if (ui is not null)
        {
            foreach (var m in ui.Mutations)
            {
                if (string.IsNullOrWhiteSpace(m.Key))
                    continue;
                controlByKey.TryGetValue(m.SettingKey, out var linkedControl);
                mutationMap[m.Key] = new AcrTimelineApiMutation(
                    m.Key,
                    m.SettingKey,
                    m.Value.Kind,
                    FormatSettingValue(m.Value),
                    m.Summary)
                {
                    LabelKey = string.IsNullOrWhiteSpace(linkedControl?.LabelKey) ? null : linkedControl.LabelKey,
                    ShortLabelKey = string.IsNullOrWhiteSpace(linkedControl?.ShortLabelKey) ? null : linkedControl.ShortLabelKey,
                };
            }
        }
        for (var i = 0; i < AcrCapabilityManifest.FrameworkMutations.Length; i++)
        {
            var fm = AcrCapabilityManifest.FrameworkMutations[i];
            mutationMap[fm.Key] = new AcrTimelineApiMutation(fm.Key, fm.SettingKey, SettingValueKind.Bool, fm.ValuePreview, fm.Summary);
        }

        var mutationDocs = mutationMap.Values
            .OrderBy(static m => m.Key, StringComparer.Ordinal)
            .ToArray();

        var hotkeyMap = new Dictionary<string, AcrTimelineApiHotkey>(StringComparer.Ordinal);
        if (ui is not null)
        {
            foreach (var h in ui.Hotkeys)
            {
                if (!string.IsNullOrWhiteSpace(h.Key))
                {
                    hotkeyMap.TryAdd(h.Key, new AcrTimelineApiHotkey(h.Key, h.Binding.Kind, h.Binding.Name, h.CombatOnly)
                    {
                        LabelKey = string.IsNullOrWhiteSpace(h.LabelKey) ? null : h.LabelKey,
                    });
                }
            }
        }
        var hotkeyDocs = hotkeyMap.Values
            .OrderBy(static h => h.Key, StringComparer.Ordinal)
            .ToArray();

        var actionKeys = AcrCapabilityManifest.DistinctSorted(actions.Select(static a => a.Key.Value));
        var gaugeFields = AcrCapabilityManifest.DistinctSorted(jobGaugeFields);

        return new AcrTimelineApiDocument(
            packageId.Value,
            info.RotationId.Value,
            info.Name,
            info.Author,
            Array.AsReadOnly(jobs),
            info.MinLevel,
            info.MaxLevel,
            contractVersion,
            Array.AsReadOnly(commandDocs),
            Array.AsReadOnly(factDocs),
            Array.AsReadOnly(mutationDocs),
            Array.AsReadOnly(hotkeyDocs),
            actionKeys,
            gaugeFields);
    }

    /// <summary>生成确定性的 JSON 字符串（CamelCase、枚举字符串化、换行统一为 LF、无时间戳）。</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions) + "\n";

    /// <summary>生成确定性的 Markdown API 文档，含最小脚本模板、分类命令与参数调用片段、事实、量谱、变更与热键。</summary>
    public string ToMarkdown()
    {
        var sb = new StringBuilder(2048);
        sb.Append("# ").Append(EscapeMarkdownInline(DisplayName)).Append(" (`").Append(EscapeMarkdownInline(RotationId)).Append("`)\n\n");
        sb.Append("- **PackageId**: `").Append(EscapeMarkdownInline(PackageId)).Append("`\n");
        sb.Append("- **RotationId**: `").Append(EscapeMarkdownInline(RotationId)).Append("`\n");
        sb.Append("- **Author**: ").Append(EscapeMarkdownInline(Author)).Append('\n');
        sb.Append("- **SupportedJobs**: ").Append(SupportedJobs.Count == 0 ? "(none)" : string.Join(", ", SupportedJobs.Select(static j => $"`{j}`"))).Append('\n');
        sb.Append("- **LevelRange**: ").Append(MinLevel.ToString(CultureInfo.InvariantCulture)).Append("..").Append(MaxLevel.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("- **ContractVersion**: ").Append(ContractVersion.ToString(CultureInfo.InvariantCulture)).Append("\n\n");

        AppendScriptTemplate(sb);
        AppendCommandsSection(sb);
        AppendFactsSection(sb);
        AppendGaugeFieldsSection(sb);
        AppendMutationsSection(sb);
        AppendHotkeysSection(sb);
        AppendActionKeysSection(sb);

        return sb.ToString();
    }

    private void AppendScriptTemplate(StringBuilder sb)
    {
        sb.Append("## Minimal `ITimelineJobScript` Template\n\n");
        sb.Append("```csharp\n");
        sb.Append("using AEAssist4.CombatRoutine.Contracts;\n\n");
        sb.Append("namespace TimelineScripts;\n\n");
        sb.Append("public sealed class EncounterScript : ITimelineJobScript\n");
        sb.Append("{\n");
        sb.Append("    public void Configure(ITimelineJobPlan plan)\n");
        sb.Append("    {\n");
        sb.Append("        plan.Phases(\"p1\");\n");
        sb.Append("        plan.OnMechanic(\"p1\", 10001).Run(OnCustomCheck);\n");
        if (Commands.Count > 0)
        {
            sb.Append("        // plan.OnMechanic(\"p1\", 10001, leadMs: 2000).").Append(BuildUseCommandSnippet(Commands[0])).Append(";\n");
        }
        sb.Append("    }\n\n");
        sb.Append("    private static void OnCustomCheck(in CombatFrame frame, ITimelineJobContext context)\n");
        sb.Append("    {\n");
        if (Facts.Count > 0)
        {
            sb.Append("        if (context.TryGetFact(\"").Append(EscapeCSharpString(Facts[0].Name)).Append("\", out var factVal))\n");
            sb.Append("        {\n");
            sb.Append("            // React to ACR fact value\n");
            sb.Append("        }\n");
        }
        if (Commands.Count > 0)
        {
            sb.Append("        // ").Append(BuildInvokeSnippet(Commands[0])).Append('\n');
        }
        sb.Append("    }\n");
        sb.Append("}\n");
        sb.Append("```\n\n");
    }

    private void AppendCommandsSection(StringBuilder sb)
    {
        sb.Append("## Commands (`").Append(Commands.Count.ToString(CultureInfo.InvariantCulture)).Append("`)\n\n");
        if (Commands.Count == 0)
        {
            sb.Append("_No commands declared._\n\n");
            return;
        }

        var groups = Commands
            .GroupBy(static c => string.IsNullOrWhiteSpace(c.Spec?.Category) ? "general" : c.Spec!.Category!, StringComparer.Ordinal)
            .OrderBy(static g => g.Key, StringComparer.Ordinal);

        foreach (var group in groups)
        {
            sb.Append("### Category: `").Append(EscapeMarkdownInline(group.Key)).Append("`\n\n");
            sb.Append("| Command | Summary | Parameters | C# Call |\n");
            sb.Append("|---|---|---|---|\n");
            foreach (var cmd in group.OrderBy(static c => c.Name, StringComparer.Ordinal))
            {
                var summary = cmd.Spec?.Summary ?? string.Empty;
                var paramSummary = cmd.Spec?.Parameters is { Count: > 0 } ps
                    ? string.Join(", ", ps.Select(static p => $"`{EscapeMarkdownInline(p.Name)}`: `{p.Kind}`{(p.Required ? string.Empty : "?")}"))
                    : "(none)";
                var snippet = BuildInvokeSnippet(cmd);
                sb.Append("| `").Append(EscapeMarkdownCell(cmd.Name)).Append("` | ")
                  .Append(EscapeMarkdownCell(summary)).Append(" | ")
                  .Append(EscapeMarkdownCell(paramSummary)).Append(" | `")
                  .Append(EscapeMarkdownCell(snippet)).Append("` |\n");
            }
            sb.Append('\n');

            foreach (var cmd in group.OrderBy(static c => c.Name, StringComparer.Ordinal))
            {
                if (cmd.Spec is null)
                    continue;

                sb.Append("#### `").Append(EscapeMarkdownInline(cmd.Name)).Append("`\n\n");
                if (!string.IsNullOrWhiteSpace(cmd.Spec.Summary))
                    sb.Append(cmd.Spec.Summary).Append("\n\n");

                if (cmd.Spec.Parameters is { Count: > 0 } parameters)
                {
                    sb.Append("| Parameter | Kind | Required | Default | AllowedValues | Description |\n");
                    sb.Append("|---|---|---|---|---|---|\n");
                    foreach (var p in parameters)
                    {
                        var defText = p.DefaultValue is { } dv ? FormatTimelineValueDisplay(dv) : string.Empty;
                        var allowedText = p.AllowedValues is { Count: > 0 } av ? string.Join(", ", av.Select(static v => $"`{EscapeMarkdownInline(v)}`")) : string.Empty;
                        sb.Append("| `").Append(EscapeMarkdownCell(p.Name)).Append("` | `")
                          .Append(p.Kind.ToString()).Append("` | ")
                          .Append(p.Required ? "true" : "false").Append(" | ")
                          .Append(EscapeMarkdownCell(defText)).Append(" | ")
                          .Append(EscapeMarkdownCell(allowedText)).Append(" | ")
                          .Append(EscapeMarkdownCell(p.Description ?? string.Empty)).Append(" |\n");
                    }
                    sb.Append('\n');
                }

                sb.Append("```csharp\n");
                sb.Append(BuildInvokeSnippet(cmd)).Append('\n');
                sb.Append("```\n\n");

                if (!string.IsNullOrWhiteSpace(cmd.Spec.UsageExample))
                    sb.Append("Example: `").Append(EscapeMarkdownInline(cmd.Spec.UsageExample)).Append("`\n\n");
            }
        }
    }

    private void AppendFactsSection(StringBuilder sb)
    {
        sb.Append("## Facts (`").Append(Facts.Count.ToString(CultureInfo.InvariantCulture)).Append("`)\n\n");
        if (Facts.Count == 0)
        {
            sb.Append("_No named facts declared._\n\n");
            return;
        }

        sb.Append("| Fact | Kind | Summary | C# Read |\n");
        sb.Append("|---|---|---|---|\n");
        foreach (var fact in Facts)
        {
            var snippet = $"context.TryGetFact(\"{EscapeCSharpString(fact.Name)}\", out var value)";
            sb.Append("| `").Append(EscapeMarkdownCell(fact.Name)).Append("` | `")
              .Append(fact.Kind.ToString()).Append("` | ")
              .Append(EscapeMarkdownCell(fact.Summary ?? string.Empty)).Append(" | `")
              .Append(EscapeMarkdownCell(snippet)).Append("` |\n");
        }
        sb.Append('\n');
    }

    private void AppendGaugeFieldsSection(StringBuilder sb)
    {
        sb.Append("## Job Gauge Fields (`").Append(JobGaugeFields.Count.ToString(CultureInfo.InvariantCulture)).Append("`)\n\n");
        if (JobGaugeFields.Count == 0)
        {
            sb.Append("_No job gauge fields declared._\n\n");
            return;
        }

        foreach (var field in JobGaugeFields)
            sb.Append("- `").Append(EscapeMarkdownInline(field)).Append("`\n");
        sb.Append('\n');
    }

    private void AppendMutationsSection(StringBuilder sb)
    {
        sb.Append("## Mutations (`").Append(Mutations.Count.ToString(CultureInfo.InvariantCulture)).Append("`)\n\n");
        if (Mutations.Count == 0)
        {
            sb.Append("_No mutations declared._\n\n");
            return;
        }

        sb.Append("| Key | SettingKey | Kind | Value | Summary | C# Call |\n");
        sb.Append("|---|---|---|---|---|---|\n");
        foreach (var mut in Mutations)
        {
            var snippet = $"context.ApplyMutation(\"{EscapeCSharpString(mut.Key)}\");";
            sb.Append("| `").Append(EscapeMarkdownCell(mut.Key)).Append("` | `")
              .Append(EscapeMarkdownCell(mut.SettingKey)).Append("` | `")
              .Append(mut.ValueKind.ToString()).Append("` | `")
              .Append(EscapeMarkdownCell(mut.ValuePreview)).Append("` | ")
              .Append(EscapeMarkdownCell(mut.Summary ?? string.Empty)).Append(" | `")
              .Append(EscapeMarkdownCell(snippet)).Append("` |\n");
        }
        sb.Append('\n');
    }

    private void AppendHotkeysSection(StringBuilder sb)
    {
        sb.Append("## Hotkeys (`").Append(Hotkeys.Count.ToString(CultureInfo.InvariantCulture)).Append("`)\n\n");
        if (Hotkeys.Count == 0)
        {
            sb.Append("_No hotkeys declared._\n\n");
            return;
        }

        sb.Append("| Key | BindingKind | BindingName | CombatOnly | C# Call |\n");
        sb.Append("|---|---|---|---|---|\n");
        foreach (var hk in Hotkeys)
        {
            var snippet = $"context.InvokeHotkey(\"{EscapeCSharpString(hk.Key)}\");";
            sb.Append("| `").Append(EscapeMarkdownCell(hk.Key)).Append("` | `")
              .Append(hk.BindingKind.ToString()).Append("` | `")
              .Append(EscapeMarkdownCell(hk.BindingName)).Append("` | ")
              .Append(hk.CombatOnly ? "true" : "false").Append(" | `")
              .Append(EscapeMarkdownCell(snippet)).Append("` |\n");
        }
        sb.Append('\n');
    }

    private void AppendActionKeysSection(StringBuilder sb)
    {
        sb.Append("## Action Keys (`").Append(ActionKeys.Count.ToString(CultureInfo.InvariantCulture)).Append("`)\n\n");
        if (ActionKeys.Count == 0)
        {
            sb.Append("_No actions declared._\n\n");
            return;
        }

        foreach (var actionKey in ActionKeys)
            sb.Append("- `").Append(EscapeMarkdownInline(actionKey)).Append("`\n");
        sb.Append('\n');
    }

    private static CommandSpec? NormalizeSpec(CommandSpec? spec)
    {
        if (spec is null)
            return null;

        if (spec.Parameters is null)
            return spec;

        var normalizedParams = spec.Parameters
            .Select(static p => p.AllowedValues is null
                ? p
                : p with { AllowedValues = Array.AsReadOnly(p.AllowedValues.OrderBy(static v => v, StringComparer.Ordinal).ToArray()) })
            .ToArray();
        return spec with { Parameters = Array.AsReadOnly(normalizedParams) };
    }

    private static string BuildUseCommandSnippet(AcrTimelineApiCommand cmd)
    {
        var escapedName = EscapeCSharpString(cmd.Name);
        var parameters = cmd.Spec?.Parameters;
        if (parameters is null || parameters.Count == 0)
            return $"UseCommand(\"{escapedName}\")";

        if (parameters.Count == 1)
        {
            var p = parameters[0];
            return $"UseCommand(\"{escapedName}\", \"{EscapeCSharpString(p.Name)}\", {FormatTimelineValueCSharp(p)})";
        }

        var args = string.Join(", ", parameters.Select(static p => $"(\"{EscapeCSharpString(p.Name)}\", {FormatTimelineValueCSharp(p)})"));
        return $"UseCommand(\"{escapedName}\", {args})";
    }

    private static string BuildInvokeSnippet(AcrTimelineApiCommand cmd)
    {
        var escapedName = EscapeCSharpString(cmd.Name);
        var parameters = cmd.Spec?.Parameters;
        if (parameters is null || parameters.Count == 0)
            return $"context.InvokeCommand(\"{escapedName}\");";

        if (parameters.Count == 1)
        {
            var p = parameters[0];
            return $"context.InvokeCommand(\"{escapedName}\", \"{EscapeCSharpString(p.Name)}\", {FormatTimelineValueCSharp(p)});";
        }

        var args = string.Join(", ", parameters.Select(static p => $"(\"{EscapeCSharpString(p.Name)}\", {FormatTimelineValueCSharp(p)})"));
        return $"context.InvokeCommand(\"{escapedName}\", {args});";
    }

    private static string FormatTimelineValueCSharp(CommandParameterSpec parameter)
    {
        if (parameter.DefaultValue is { } def && def.Kind == parameter.Kind)
            return FormatTimelineValueCSharpLiteral(def);

        return parameter.Kind switch
        {
            TimelineValueKind.Bool => "TimelineValue.FromBool(true)",
            TimelineValueKind.Int64 => "TimelineValue.FromInt64(0)",
            TimelineValueKind.FiniteDouble => "TimelineValue.FromFiniteDouble(1.0)",
            TimelineValueKind.Utf8String => parameter.AllowedValues is { Count: > 0 }
                ? $"TimelineValue.FromUtf8String(\"{EscapeCSharpString(parameter.AllowedValues[0])}\")"
                : "TimelineValue.FromUtf8String(\"value\")",
            TimelineValueKind.DurationMs => "TimelineValue.FromDurationMs(5000)",
            _ => "default",
        };
    }

    private static string FormatTimelineValueCSharpLiteral(TimelineValue value) => value.Kind switch
    {
        TimelineValueKind.Bool => $"TimelineValue.FromBool({(value.Bool ? "true" : "false")})",
        TimelineValueKind.Int64 => $"TimelineValue.FromInt64({value.Int64.ToString(CultureInfo.InvariantCulture)})",
        TimelineValueKind.FiniteDouble => double.IsFinite(value.FiniteDouble)
            ? $"TimelineValue.FromFiniteDouble({value.FiniteDouble.ToString(CultureInfo.InvariantCulture)})"
            : "TimelineValue.FromFiniteDouble(0)",
        TimelineValueKind.Utf8String => $"TimelineValue.FromUtf8String(\"{EscapeCSharpString(value.Utf8String ?? string.Empty)}\")",
        TimelineValueKind.DurationMs => $"TimelineValue.FromDurationMs({value.Int64.ToString(CultureInfo.InvariantCulture)})",
        _ => "default",
    };

    private static string FormatTimelineValueDisplay(TimelineValue value) => value.Kind switch
    {
        TimelineValueKind.Bool => value.Bool ? "true" : "false",
        TimelineValueKind.Int64 => value.Int64.ToString(CultureInfo.InvariantCulture),
        TimelineValueKind.FiniteDouble => value.FiniteDouble.ToString(CultureInfo.InvariantCulture),
        TimelineValueKind.Utf8String => value.Utf8String ?? string.Empty,
        TimelineValueKind.DurationMs => $"{value.Int64.ToString(CultureInfo.InvariantCulture)}ms",
        _ => string.Empty,
    };

    private static string FormatSettingValue(SettingValue value) => value.Kind switch
    {
        SettingValueKind.Bool => value.Bool ? "true" : "false",
        SettingValueKind.OptionKey => value.Text ?? string.Empty,
        SettingValueKind.FiniteDouble => value.Number.ToString(CultureInfo.InvariantCulture),
        SettingValueKind.Text => value.Text ?? string.Empty,
        SettingValueKind.Int64 => value.Integer.ToString(CultureInfo.InvariantCulture),
        SettingValueKind.OrderedUniqueList => $"[{string.Join(", ", value.Items ?? [])}]",
        SettingValueKind.CustomOpenerSteps => $"[{value.OpenerSteps?.Count ?? 0} steps]",
        _ => string.Empty,
    };

    private static string EscapeMarkdownCell(string text)
        => text.Replace("\\", "\\\\", StringComparison.Ordinal)
               .Replace("|", "\\|", StringComparison.Ordinal)
               .Replace("`", "'", StringComparison.Ordinal)
               .Replace("\r", " ", StringComparison.Ordinal)
               .Replace("\n", " ", StringComparison.Ordinal);

    private static string EscapeMarkdownInline(string text)
        => text.Replace("`", "'", StringComparison.Ordinal)
               .Replace("\r", " ", StringComparison.Ordinal)
               .Replace("\n", " ", StringComparison.Ordinal);

    private static string EscapeCSharpString(string text)
        => text.Replace("\\", "\\\\", StringComparison.Ordinal)
               .Replace("\"", "\\\"", StringComparison.Ordinal)
               .Replace("\r", "\\r", StringComparison.Ordinal)
               .Replace("\n", "\\n", StringComparison.Ordinal)
               .Replace("\t", "\\t", StringComparison.Ordinal);
}
