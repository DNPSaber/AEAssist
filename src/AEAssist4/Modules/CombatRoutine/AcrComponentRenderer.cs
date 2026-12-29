using System.Collections.ObjectModel;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Localization;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// ACR 作者面板的控件渲染器与辅助方法。运行状态与分组/热键角标缓存归属 <see cref="RotationUiService"/> 实例与会话。
/// 从 CombatRoutineModule 中提取，便于独立测试和复用。
/// </summary>
internal static class AcrComponentRenderer
{
    // 无 DI 容器启动的纯单元测试回退服务实例；生产与集成环境均走会话关联的 RotationUiService 实例。
    private static readonly RotationUiService DetachedFallbackUiService = new();
    [System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only bounded control ID cache.")]
    private static readonly Dictionary<(string Rotation, string Key), string> ControlIdCache = new();
    [System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only bounded card ID cache.")]
    private static readonly Dictionary<(string Prefix, string Rotation, int Index), string> CardIdCache = new();

    private static string CachedControlId(string rotation, string key)
    {
        var cacheKey = (rotation, key);
        if (ControlIdCache.TryGetValue(cacheKey, out var cached))
            return cached;
        var created = $"rotation-ui-{rotation}-{key}";
        if (ControlIdCache.Count >= 512)
            ControlIdCache.Clear();
        ControlIdCache[cacheKey] = created;
        return created;
    }

    private static string CachedCardId(string prefix, string rotation, int index)
    {
        var cacheKey = (prefix, rotation, index);
        if (CardIdCache.TryGetValue(cacheKey, out var cached))
            return cached;
        var created = $"{prefix}-{rotation}-{index}";
        if (CardIdCache.Count >= 256)
            CardIdCache.Clear();
        CardIdCache[cacheKey] = created;
        return created;
    }

    private static RotationUiService ResolveUiService(IRotationUiSession? ui = null) =>
        RotationUiService.TryGetOwnerService(ui)
        ?? App.GetService<IRotationUiService>() as RotationUiService
        ?? DetachedFallbackUiService;

    /// <summary>记录一次作者控件/按钮被拒绝的提示，保持 2500ms。</summary>
    internal static void RecordRejection(PackageSessionKey sessionKey, string controlKey, string messageKey, long nowMs, IRotationUiSession? ui = null)
        => ResolveUiService(ui).RecordRejectionNotice(sessionKey, controlKey, messageKey, nowMs);

    /// <summary>查询指定控件当前尚未过期的拒绝提示键；已过期或无记录时返回 null。</summary>
    internal static string? ActiveRejectionMessageKey(PackageSessionKey sessionKey, string controlKey, long nowMs, IRotationUiSession? ui = null)
        => ResolveUiService(ui).GetActiveRejectionMessageKey(sessionKey, controlKey, nowMs);

    /// <summary>清空拒绝提示状态（供单元测试隔离）。</summary>
    internal static void ClearRejectionForTests(IRotationUiSession? ui = null)
    {
        RotationUiService.TryGetOwnerService(ui)?.ClearRejectionNotice();
        (App.GetService<IRotationUiService>() as RotationUiService)?.ClearRejectionNotice();
        DetachedFallbackUiService.ClearRejectionNotice();
    }

    /// <summary>按分段将 ACR 声明式控件分组渲染到独立 <see cref="Card"/> 容器中。</summary>
    public static void DrawComponentsInCards(
        IRotationUiSession ui,
        IReadOnlyList<Contracts.UiControl> definitions,
        bool settings,
        IBindingDispatcher dispatcher,
        string cardIdPrefix,
        string fallbackTitle,
        IClock? clock = null)
    {
        if (definitions.Count == 0)
            return;

        var snapshot = settings ? ui.Snapshot.Settings : ui.Snapshot.Controls;
        var chords = RotationUiService.GetCachedControlChords(ui, settings);
        var sections = RotationUiService.GetCachedSections(ui, definitions);

        for (var sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
        {
            var section = sections[sectionIndex];
            var title = section.Key is { } key ? LocalizeLabel(key, ui) : fallbackTitle;
            var controls = section.Controls;
            new Card
            {
                Id = CachedCardId(cardIdPrefix, ui.Owner.Rotation.ToString(), sectionIndex),
                Label = title,
                ContentsAction = () =>
                {
                    for (var i = 0; i < controls.Count; i++)
                        DrawOne(ui, snapshot, controls[i], settings, dispatcher, chords, clock);
                },
            }.Draw();
            UiLayout.Spacer();
        }
    }

    /// <summary>
    /// 只画控件本身（不带悬停说明与键位角标），标题由调用方自己排版——设置抽屉的行用它来放下拉、滑块这类控件。
    /// 写回、校验与"被拒绝"提示仍走同一条路径。<paramref name="widgetLabel"/> 以 `##` 开头时不显示文字。
    /// </summary>
    internal static void DrawWidgetOnly(IRotationUiSession ui, Contracts.UiControl definition, bool settings, IBindingDispatcher dispatcher, string widgetLabel, IClock? clock = null,
        float selectWidthLogical = SelectWidgetWidth)
        => DrawOne(ui, settings ? ui.Snapshot.Settings : ui.Snapshot.Controls, definition, settings, dispatcher, ReadOnlyDictionary<string, IReadOnlyList<string>>.Empty, clock, widgetLabel, decorations: false, selectWidthLogical);

    private static void DrawOne(IRotationUiSession ui, SettingSnapshot snapshot, Contracts.UiControl definition, bool settings, IBindingDispatcher dispatcher, IReadOnlyDictionary<string, IReadOnlyList<string>> chords, IClock? clock,
        string? labelOverride = null, bool decorations = true, float selectWidthLogical = SelectWidgetWidth)
    {
        // 用 ImRaii 而不是手写 PushID/PopID：派发与写回都会走进别的代码，手工配对漏一处就是 ID 栈泄漏，
        // 而这种泄漏在没有 ImGui context 的无头测试里查不出来（进程级访问违例，连 catch 都走不到）。
        using var id = ImRaii.PushId(CachedControlId(ui.Owner.Rotation.ToString(), definition.Key));
        var label = labelOverride ?? LocalizeLabel(definition.LabelKey, ui);
        var read = snapshot.Read(definition.Key, ExpectedKind(definition.Kind));
        var resolvedClock = clock ?? App.GetService<IClock>();
        var applicable = ui.IsApplicable(definition.Key);
        string? immediateRejectionKey = null;

        using (UiLayout.Disabled(!applicable))
        {
            if (definition.Kind == Contracts.UiControlKind.Button)
            {
                if (definition.Binding is { } binding && ScaledButton.Draw(label))
                {
                    if (!dispatcher.Dispatch(binding, ui.SessionKey).Accepted)
                    {
                        immediateRejectionKey = "combat.authoring_request_rejected";
                        if (resolvedClock is not null)
                            RecordRejection(ui.SessionKey, definition.Key, immediateRejectionKey, resolvedClock.ElapsedMs, ui);
                    }
                }
            }
            else if (read.Kind == SettingReadStatus.Found)
            {
                var changed = definition.Kind switch
                {
                    Contracts.UiControlKind.Toggle => DrawToggle(label, ref read),
                    Contracts.UiControlKind.Select => DrawSelect(label, definition, ref read, selectWidthLogical),
                    Contracts.UiControlKind.Slider => DrawSlider(label, definition, ref read),
                    Contracts.UiControlKind.Text => DrawText(label, ref read),
                    Contracts.UiControlKind.Integer => DrawInteger(label, definition, ref read),
                    Contracts.UiControlKind.OrderedUniqueList => DrawOrderedUniqueList(label, definition, ref read),
                    Contracts.UiControlKind.StructuredList => DrawStructuredList(label, ref read),
                    _ => false
                };
                if (changed)
                {
                    var persisted = settings
                        ? ui.SetSetting(definition.Key, read.Value)
                        : ui.SetControl(definition.Key, read.Value);
                    if (!persisted)
                    {
                        immediateRejectionKey = "combat.authoring_value_rejected";
                        if (resolvedClock is not null)
                            RecordRejection(ui.SessionKey, definition.Key, immediateRejectionKey, resolvedClock.ElapsedMs, ui);
                    }
                }
            }
            else
                UiText.Label(App.Loc("combat.authoring_value_unavailable", label)); // 控件值不可用：{0}
        }

        if (decorations)
        {
            ShowDescription(definition, ui);
            // 在 ShowDescription 之后同行绘制缩写键位角标（ShowDescription 内依赖 IsItemHovered()）。
            if (chords.TryGetValue(definition.Key, out var controlChords))
                UiLayout.SameLine(() => DrawChordCaps(controlChords));
        }

        var activeRejectionKey = resolvedClock is not null
            ? ActiveRejectionMessageKey(ui.SessionKey, definition.Key, resolvedClock.ElapsedMs, ui)
            : immediateRejectionKey;
        if (activeRejectionKey is not null)
            StatusBadge.Warning(App.Loc(activeRejectionKey)); // 请求或设置值被拒绝
    }

    // 一行并排的键位角标。一个设置可以被**多条**热键驱动（爆发开 / 爆发关挂在同一个开关上），
    // 所以角标要能排成一串，而不是把键位拼成一句" / "分隔的文本。
    private static void DrawChordCaps(IReadOnlyList<string> chords)
    {
        for (var index = 0; index < chords.Count; index++)
        {
            if (index > 0)
                ImGui.SameLine();
            KeyCap.Draw(chords[index]);
        }
    }

    // 悬停说明只在鼠标真的落在控件上时弹。空键不弹：没有描述就该安静，而不是弹一个空框。
    private static void ShowDescription(Contracts.UiControl definition, IRotationUiSession? ui = null)
    {
        if (string.IsNullOrEmpty(definition.DescriptionKey))
            return;
        UiTooltip.ForLast(LocalizeLabel(definition.DescriptionKey, ui));
    }

    /// <summary>返回 ACR 设置保存失败提示；全部持久化文件正常时返回 null（纯函数，便于无头测试）。</summary>
    internal static string? UnsavedSettingsNotice(IRotationUiSession ui)
    {
        var persistence = ui.Persistence;
        return DescribeFailure(persistence.Controls, RotationUiService.ControlPanelFile)
            ?? DescribeFailure(persistence.Settings, RotationUiService.PrivateSettingsFile)
            ?? DescribeFailure(persistence.Preferences, RotationUiService.HostPreferencesFile)
            ?? DescribeFailure(persistence.Hotkeys, RotationUiService.HotkeysFile);
    }

    private static string? DescribeFailure(AtomicJsonStoreState state, string file) => state.HasFailure ? $"{file} ({state.LastFailure})" : null;

    internal static Contracts.SettingValueKind ExpectedKind(Contracts.UiControlKind kind) => kind switch
    {
        Contracts.UiControlKind.Toggle => Contracts.SettingValueKind.Bool,
        Contracts.UiControlKind.Select => Contracts.SettingValueKind.OptionKey,
        Contracts.UiControlKind.Slider => Contracts.SettingValueKind.FiniteDouble,
        Contracts.UiControlKind.Text => Contracts.SettingValueKind.Text,
        Contracts.UiControlKind.Integer => Contracts.SettingValueKind.Int64,
        Contracts.UiControlKind.OrderedUniqueList => Contracts.SettingValueKind.OrderedUniqueList,
        Contracts.UiControlKind.StructuredList => Contracts.SettingValueKind.CustomOpenerSteps,
        _ => default
    };

    // 数值类控件的固定宽度（逻辑像素），避免 DragInt/SliderFloat 占满整行显得空旷。
    internal const float NumericWidgetWidth = 120f;
    internal const float SelectWidgetWidth = 200f;

    private static bool DrawToggle(string label, ref SettingRead read)
    {
        var value = read.Value.Bool;
        var pressed = ConfigCheckbox.Draw(label, ref value);
        if (!pressed)
            return false;
        read = read with { Value = Contracts.SettingValue.FromBool(value) };
        return true;
    }

    private static bool DrawSelect(string label, Contracts.UiControl definition, ref SettingRead read, float widthLogical = SelectWidgetWidth)
    {
        var value = read.Value.Text!;
        var selectedLabel = value;
        for (var index = 0; index < definition.Options.Count; index++)
        {
            var option = definition.Options[index];
            if (string.Equals(value, option.Key, StringComparison.Ordinal))
            {
                selectedLabel = LocalizeLabel(option.LabelKey);
                break;
            }
        }
        // 选中项在 lambda 里算，写回留到 lambda 外：`read` 是 ref 参数，C# 不允许在 lambda 里碰它（CS1628）。
        string? picked = null;
        // 下拉框尽量放得下当前选中项，但在窄窗口/高缩放下仍受本行剩余可用宽度限制，避免右端越界。
        var scale = Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale;
        var style = ImGui.GetStyle();
        var fitLogical = (ImGui.CalcTextSize(selectedLabel).X + ImGui.GetFrameHeight() + style.FramePadding.X * 2f) / scale;
        var labelWidth = ImGui.CalcTextSize(label, true).X;
        var availLogical = (ImGui.GetContentRegionAvail().X - (labelWidth > 0f ? labelWidth + style.ItemInnerSpacing.X : 0f)) / scale;
        widthLogical = ComputeSelectWidthLogical(widthLogical, fitLogical, availLogical);
        UiLayout.Width(widthLogical, () =>
        {
            UiSelect.Combo(label, selectedLabel, () =>
            {
                foreach (var option in definition.Options)
                {
                    if (UiSelect.Selectable(LocalizeLabel(option.LabelKey), string.Equals(value, option.Key, StringComparison.Ordinal)))
                        picked = option.Key;
                }
            });
        });

        if (picked is null)
            return false;
        read = read with { Value = Contracts.SettingValue.FromOptionKey(picked) };
        return true;
    }

    internal static float ComputeSelectWidthLogical(float defaultWidthLogical, float fitLogical, float availLogical)
    {
        var desired = MathF.Max(defaultWidthLogical, fitLogical);
        if (!float.IsFinite(availLogical) || availLogical <= 0f)
            return desired;

        var minLogical = MathF.Min(defaultWidthLogical, 48f);
        return MathF.Min(desired, MathF.Max(minLogical, availLogical));
    }

    private static bool DrawSlider(string label, Contracts.UiControl definition, ref SettingRead read)
    {
        var value = (float)read.Value.Number;
        // 格式串由作者声明的 Step 决定（DragFormat）。
        var format = DragFormat(definition.Step);
        bool changed;
        using (UiLayout.WithLabeledItemWidth(NumericWidgetWidth, label))
        {
            if (HasFiniteSliderBounds(definition))
                changed = UiInput.SliderFloat(label, ref value, (float)definition.Minimum, (float)definition.Maximum, format);
            else
                changed = UiInput.DragFloat(label, ref value, SliderSpeed(definition), (float)definition.Minimum, (float)definition.Maximum, format);
        }

        if (!changed)
            return false;
        read = read with { Value = Contracts.SettingValue.FromFiniteDouble(SnapSliderValue(value, definition)) };
        return true;
    }

    internal static bool HasFiniteSliderBounds(Contracts.UiControl definition)
        => double.IsFinite(definition.Minimum) && double.IsFinite(definition.Maximum) && definition.Minimum < definition.Maximum;

    internal static double SnapSliderValue(double raw, Contracts.UiControl definition)
    {
        var min = double.IsFinite(definition.Minimum) ? definition.Minimum : raw;
        var max = double.IsFinite(definition.Maximum) ? definition.Maximum : raw;
        if (min > max)
            return raw;

        var clamped = Math.Clamp(raw, min, max);
        if (definition.Step > 0 && double.IsFinite(definition.Step))
        {
            var snapped = min + Math.Round((clamped - min) / definition.Step) * definition.Step;
            clamped = Math.Clamp(snapped, min, max);
        }
        return clamped;
    }

    // 拖动速度与格式串消费 UiControl.Step（纯函数以便无头测试断言）。
    internal static float SliderSpeed(Contracts.UiControl definition)
        => definition.Step > 0
            ? (float)definition.Step
            : Math.Max((float)(definition.Maximum - definition.Minimum) / 100f, 0.01f);

    internal static float IntegerSpeed(Contracts.UiControl definition) => (float)Math.Max(definition.Step, 1);

    // 步长小数位格式常量：避免每帧通过字符串插值重复分配。
    private const string DragFormatZeroDecimals = "%.0f";
    private const string DragFormatOneDecimal = "%.1f";
    private const string DragFormatTwoDecimals = "%.2f";

    // 步长决定显示几位小数：步长 ≥1 零位、≥0.1 一位、否则两位。写死两位会让整数设置看起来像浮点。
    internal static string DragFormat(double step) => step >= 1
        ? DragFormatZeroDecimals
        : step >= 0.1
            ? DragFormatOneDecimal
            : DragFormatTwoDecimals;

    private static bool DrawText(string label, ref SettingRead read)
    {
        var value = read.Value.Text!;
        bool changed;
        using (UiLayout.WithLabeledItemWidth(200f, label))
            changed = UiInput.Text(label, ref value);
        if (!changed)
            return false;
        read = read with { Value = Contracts.SettingValue.FromText(value) };
        return true;
    }

    private static bool DrawInteger(string label, Contracts.UiControl definition, ref SettingRead read)
    {
        var value = (int)read.Value.Integer;
        var min = (int)definition.Minimum;
        var max = (int)definition.Maximum;
        // 拖动速度消费作者声明的 Step，所以作者写的 step 不会变成死字段。
        var speed = IntegerSpeed(definition);
        bool changed;
        using (UiLayout.WithLabeledItemWidth(NumericWidgetWidth, label))
            changed = UiInput.DragInt(label, ref value, speed, min, max);
        if (!changed)
            return false;
        read = read with { Value = Contracts.SettingValue.FromInt64(value) };
        return true;
    }

    // 有序列表写回仅更新 read 由 DrawOne 统一持久化；使用 ImRaii.PushId 防止 ID 栈泄漏。
    private static bool DrawOrderedUniqueList(string label, Contracts.UiControl definition, ref SettingRead read)
    {
        var items = read.Value.Items ?? [];
        IReadOnlyList<string>? next = null;

        UiText.Label(label);
        for (var index = 0; index < items.Count; index++)
        {
            using var row = ImRaii.PushId($"{definition.Key}-{index}");
            // 显示选项声明里的中文标签而不是存储键：用户看到 `wanderer` 时没有任何线索知道那是哪首歌。
            UiText.Label(DisplayName(definition, items[index]));

            var at = index;
            UiLayout.SameLine(() =>
            {
                if (next is null && ScaledButton.Small(App.Loc("combat.list_move_up"))) // 上移
                    next = OrderedListEdit.Move(items, at, at - 1);
            });
            UiLayout.SameLine(() =>
            {
                if (next is null && ScaledButton.Small(App.Loc("combat.list_move_down"))) // 下移
                    next = OrderedListEdit.Move(items, at, at + 1);
            });
            UiLayout.SameLine(() =>
            {
                if (next is null && ScaledButton.Small(App.Loc("combat.list_remove"))) // 移除
                    next = OrderedListEdit.Remove(items, at);
            });

            // 点到任何一个按钮就当帧收工：后面那些行下一帧照旧画。
            if (next is not null)
                break;
        }

        var atCapacity = definition.Capacity > 0 && items.Count >= definition.Capacity;
        var hasRemaining = HasRemainingOptions(definition, items);
        string? added = null;
        using (UiLayout.Disabled(atCapacity || !hasRemaining))
        {
            UiLayout.Width(200f, () =>
            {
                UiSelect.Combo($"##{definition.Key}-add", App.Loc("combat.list_add"), () => // + 添加
                {
                    for (var i = 0; i < definition.Options.Count; i++)
                    {
                        var option = definition.Options[i];
                        if (ContainsItem(items, option.Key))
                            continue;
                        if (UiSelect.Selectable(LocalizeLabel(option.LabelKey), selected: false))
                            added = option.Key;
                    }
                });
            });
        }

        if (next is null && added is not null)
            next = OrderedListEdit.Add(items, added, definition.Capacity);

        if (next is null)
            return false;
        read = read with { Value = Contracts.SettingValue.FromOrderedUniqueList(next) };
        return true;
    }

    private static bool HasRemainingOptions(Contracts.UiControl definition, IReadOnlyList<string> items)
    {
        for (var i = 0; i < definition.Options.Count; i++)
        {
            if (!ContainsItem(items, definition.Options[i].Key))
                return true;
        }
        return false;
    }

    private static bool ContainsItem(IReadOnlyList<string> items, string key)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i], key, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    // 存储键 → 控件声明的显示名。查不到就退回原始键——不猜，也不藏：
    // 藏起来会让人以为设置里没有这一项，猜一个名字则更糟。
    private static string DisplayName(Contracts.UiControl definition, string item)
    {
        foreach (var option in definition.Options)
            if (string.Equals(option.Key, item, StringComparison.Ordinal))
                return LocalizeLabel(option.LabelKey);
        return item;
    }

    private static bool DrawStructuredList(string label, ref SettingRead read)
    {
        var steps = read.Value.OpenerSteps ?? [];
        // 结构化列表（起手序列）在宿主这一侧只有一行只读读数：真正的编辑入口在作者自己的 tab 里。
        UiText.Label($"{label}: {App.Loc("combat.list_step_count", steps.Count)}"); // 已配的步数
        return false;
    }

    internal static string LocalizeLabel(string key) => LocalizeLabel(key, null);

    internal static string LocalizeLabel(string key, IRotationUiSession? ui)
    {
        var label = App.Loc(key); // ACR 控件标签
        if (!string.Equals(label, key, StringComparison.Ordinal))
            return label;

        if (ResolveUiService(ui).TryRecordMissingLabel(key))
            CoreLogger.Warning($"Missing ACR localization key: {key}");
        return $"[{key}]";
    }
}
