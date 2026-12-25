using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 标准化 ACR UI 声明流式构建器，帮助各职业策略简洁声明控件、设置、热键、变更、预设、
/// 更新日志及默认的 <c>controls</c> / <c>hotkeys</c> 浮层窗格。
/// </summary>
public sealed class AcrStandardUiBuilder
{
    private readonly List<UiControl> _controls = [];
    private readonly List<UiControl> _settings = [];
    private readonly List<RotationHotkey> _hotkeys = [];
    private readonly List<NamedSettingMutation> _mutations = [];
    private readonly List<NamedSettingPreset> _presets = [];
    private readonly List<PriorityRequestTemplate> _priorityRequests = [];
    private readonly List<RotationChangelogEntry> _changelog = [];
    private readonly List<OverlayPane> _explicitPanes = [];
    private readonly List<string> _overlayToggleKeys = [];
    private readonly List<string> _overlayDefaultHiddenToggleKeys = [];
    private readonly List<string> _overlayHotkeyKeys = [];
    private readonly List<string> _overlayDefaultHiddenHotkeyKeys = [];

    private string _controlsPaneKey = "controls";
    private string _controlsPaneTitleKey = string.Empty;
    private int _controlsPanePerRow = 4;

    private string _hotkeysPaneKey = "hotkeys";
    private string _hotkeysPaneTitleKey = string.Empty;
    private int _hotkeysPanePerRow = 4;

    /// <summary>添加一个公开开关控件，并可选加入默认 <c>controls</c> 浮层窗格（默认在浮层隐藏，可由玩家在面板管理中点亮）。</summary>
    public AcrStandardUiBuilder AddToggle(
        string key,
        string labelKey,
        string? shortLabelKey,
        bool defaultValue,
        string? sectionKey = null,
        string? descriptionKey = null,
        bool includeInOverlay = true,
        IReadOnlyList<UiDependency>? dependencies = null,
        bool defaultHidden = true)
    {
        var control = new UiControl(
            key,
            labelKey,
            UiControlKind.Toggle,
            SettingValue.FromBool(defaultValue),
            Dependencies: dependencies)
        {
            ShortLabelKey = shortLabelKey,
            SectionKey = sectionKey,
            DescriptionKey = descriptionKey,
        };
        _controls.Add(control);
        if (includeInOverlay)
        {
            _overlayToggleKeys.Add(key);
            if (defaultHidden)
                _overlayDefaultHiddenToggleKeys.Add(key);
        }
        return this;
    }

    /// <summary>添加一个公开控件到控制面板集合。</summary>
    public AcrStandardUiBuilder AddControl(UiControl control, bool includeInOverlay = false, bool defaultHidden = true)
    {
        ArgumentNullException.ThrowIfNull(control);
        _controls.Add(control);
        if (includeInOverlay && control.Kind is UiControlKind.Toggle or UiControlKind.Button)
        {
            _overlayToggleKeys.Add(control.Key);
            if (defaultHidden)
                _overlayDefaultHiddenToggleKeys.Add(control.Key);
        }
        return this;
    }

    /// <summary>添加一个触发绑定流的公开按钮控件。</summary>
    public AcrStandardUiBuilder AddButton(
        string key,
        string labelKey,
        Binding binding,
        string? sectionKey = null,
        string? descriptionKey = null,
        IReadOnlyList<UiDependency>? dependencies = null)
    {
        _controls.Add(new UiControl(
            key,
            labelKey,
            UiControlKind.Button,
            SettingValue.FromBool(false),
            Binding: binding,
            Dependencies: dependencies)
        {
            SectionKey = sectionKey,
            DescriptionKey = descriptionKey,
        });
        return this;
    }

    /// <summary>直接添加一个私有设置控件。</summary>
    public AcrStandardUiBuilder AddSetting(UiControl setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        _settings.Add(setting);
        return this;
    }

    /// <summary>添加一个布尔开关型私有设置。</summary>
    public AcrStandardUiBuilder AddToggleSetting(
        string key,
        string labelKey,
        bool defaultValue,
        string? sectionKey = null,
        string? descriptionKey = null,
        IReadOnlyList<UiDependency>? dependencies = null)
    {
        _settings.Add(new UiControl(
            key,
            labelKey,
            UiControlKind.Toggle,
            SettingValue.FromBool(defaultValue),
            Dependencies: dependencies)
        {
            SectionKey = sectionKey,
            DescriptionKey = descriptionKey,
        });
        return this;
    }

    /// <summary>添加一个下拉单选设置（可选放入控制面板或私有设置）。</summary>
    public AcrStandardUiBuilder AddSelectSetting(
        string key,
        string labelKey,
        string defaultOptionKey,
        IReadOnlyList<UiOption> options,
        string? sectionKey = null,
        string? descriptionKey = null,
        bool isControl = false,
        IReadOnlyList<UiDependency>? dependencies = null)
    {
        var control = new UiControl(
            key,
            labelKey,
            UiControlKind.Select,
            SettingValue.FromOptionKey(defaultOptionKey),
            Options: options,
            Dependencies: dependencies)
        {
            SectionKey = sectionKey,
            DescriptionKey = descriptionKey,
        };
        if (isControl)
            _controls.Add(control);
        else
            _settings.Add(control);
        return this;
    }

    /// <summary>添加一个浮点滑块设置。</summary>
    public AcrStandardUiBuilder AddSliderSetting(
        string key,
        string labelKey,
        double defaultValue,
        double minimum,
        double maximum,
        double step = 0,
        string? sectionKey = null,
        string? descriptionKey = null,
        bool isControl = false,
        IReadOnlyList<UiDependency>? dependencies = null)
    {
        var control = new UiControl(
            key,
            labelKey,
            UiControlKind.Slider,
            SettingValue.FromFiniteDouble(defaultValue),
            Minimum: minimum,
            Maximum: maximum,
            Step: step,
            Dependencies: dependencies)
        {
            SectionKey = sectionKey,
            DescriptionKey = descriptionKey,
        };
        if (isControl)
            _controls.Add(control);
        else
            _settings.Add(control);
        return this;
    }

    /// <summary>添加一个整数设置。</summary>
    public AcrStandardUiBuilder AddIntSetting(
        string key,
        string labelKey,
        long defaultValue,
        long minimum,
        long maximum,
        long step = 1,
        string? sectionKey = null,
        string? descriptionKey = null,
        bool isControl = false,
        IReadOnlyList<UiDependency>? dependencies = null)
    {
        var control = new UiControl(
            key,
            labelKey,
            UiControlKind.Integer,
            SettingValue.FromInt64(defaultValue),
            Minimum: minimum,
            Maximum: maximum,
            Step: step,
            Dependencies: dependencies)
        {
            SectionKey = sectionKey,
            DescriptionKey = descriptionKey,
        };
        if (isControl)
            _controls.Add(control);
        else
            _settings.Add(control);
        return this;
    }

    /// <summary>添加一个有序去重列表设置。</summary>
    public AcrStandardUiBuilder AddOrderedUniqueListSetting(
        string key,
        string labelKey,
        IReadOnlyList<UiOption> options,
        int capacity,
        IReadOnlyList<string>? defaultItems = null,
        string? sectionKey = null,
        string? descriptionKey = null,
        bool discardUnknownOptionsOnLoad = true,
        bool isControl = false,
        IReadOnlyList<UiDependency>? dependencies = null)
    {
        var control = new UiControl(
            key,
            labelKey,
            UiControlKind.OrderedUniqueList,
            SettingValue.FromOrderedUniqueList(defaultItems ?? []),
            Options: options,
            Dependencies: dependencies,
            Capacity: capacity)
        {
            SectionKey = sectionKey,
            DescriptionKey = descriptionKey,
            DiscardUnknownListOptionsOnLoad = discardUnknownOptionsOnLoad,
        };
        if (isControl)
            _controls.Add(control);
        else
            _settings.Add(control);
        return this;
    }

    /// <summary>添加一个热键声明，并可选加入默认 <c>hotkeys</c> 浮层窗格。</summary>
    public AcrStandardUiBuilder AddHotkey(
        string key,
        string labelKey,
        HotkeyChord defaultChord,
        Binding binding,
        bool defaultEnabled = true,
        int priority = 0,
        HotkeyConsumePolicy consumePolicy = HotkeyConsumePolicy.ConsumeOnAccepted,
        int repeatDelayMs = 0,
        int repeatIntervalMs = 0,
        uint iconId = 0,
        uint iconActionId = 0,
        string? iconFile = null,
        bool combatOnly = true,
        IReadOnlyList<UiDependency>? conditions = null,
        bool includeInOverlay = true,
        bool defaultHidden = false)
    {
        _hotkeys.Add(new RotationHotkey(
            key,
            labelKey,
            defaultChord,
            binding,
            defaultEnabled,
            priority,
            consumePolicy,
            repeatDelayMs,
            repeatIntervalMs,
            conditions,
            iconId,
            combatOnly)
        {
            IconActionId = iconActionId,
            IconFile = iconFile,
        });
        if (includeInOverlay)
        {
            _overlayHotkeyKeys.Add(key);
            if (defaultHidden)
                _overlayDefaultHiddenHotkeyKeys.Add(key);
        }
        return this;
    }

    /// <summary>添加一个热键声明并默认加入浮层窗格，命令名省略时与热键键保持一致。</summary>
    public AcrStandardUiBuilder AddOverlayHotkey(
        string key,
        string labelKey,
        HotkeyChord chord,
        uint iconActionId,
        string? commandName = null) =>
        AddHotkey(
            key,
            labelKey,
            chord,
            new Binding(BindingKind.Command, commandName ?? key),
            iconActionId: iconActionId,
            includeInOverlay: true);

    /// <summary>添加一条命名设置变更。</summary>
    public AcrStandardUiBuilder AddMutation(string key, string settingKey, SettingValue value, string? summary = null)
    {
        _mutations.Add(new NamedSettingMutation(key, settingKey, value) { Summary = summary });
        return this;
    }

    /// <summary>成对添加布尔设置的开启/关闭两条命名设置变更。</summary>
    public AcrStandardUiBuilder AddBoolMutations(
        string onKey,
        string offKey,
        string targetKey,
        string onSummary,
        string offSummary) =>
        AddMutation(onKey, targetKey, SettingValue.FromBool(true), onSummary)
            .AddMutation(offKey, targetKey, SettingValue.FromBool(false), offSummary);

    /// <summary>添加一条具名预设。</summary>
    public AcrStandardUiBuilder AddPreset(string key, params string[] mutationKeys)
    {
        ArgumentNullException.ThrowIfNull(mutationKeys);
        _presets.Add(new NamedSettingPreset(key, mutationKeys));
        return this;
    }

    /// <summary>添加一条优先级请求模板。</summary>
    public AcrStandardUiBuilder AddPriorityRequest(PriorityRequestTemplate template)
    {
        _priorityRequests.Add(template);
        return this;
    }

    /// <summary>添加一条版本更新日志。</summary>
    public AcrStandardUiBuilder AddChangelog(string version, string date, string titleKey, params string[] itemKeys)
    {
        ArgumentNullException.ThrowIfNull(itemKeys);
        _changelog.Add(new RotationChangelogEntry(version, date, titleKey, itemKeys));
        return this;
    }

    /// <summary>显式添加一个浮层窗格；若显式添加过至少一个窗格，则原样保留，不再自动合成。</summary>
    public AcrStandardUiBuilder AddOverlayPane(OverlayPane pane)
    {
        ArgumentNullException.ThrowIfNull(pane);
        _explicitPanes.Add(pane);
        return this;
    }

    /// <summary>配置自动合成的开关浮层窗格键、标题与每行数量。</summary>
    public AcrStandardUiBuilder ConfigureControlsPane(string key = "controls", string titleKey = "", int defaultPerRow = 4)
    {
        _controlsPaneKey = key;
        _controlsPaneTitleKey = titleKey;
        _controlsPanePerRow = defaultPerRow;
        return this;
    }

    /// <summary>配置自动合成的热键浮层窗格键、标题与每行数量。</summary>
    public AcrStandardUiBuilder ConfigureHotkeysPane(string key = "hotkeys", string titleKey = "", int defaultPerRow = 4)
    {
        _hotkeysPaneKey = key;
        _hotkeysPaneTitleKey = titleKey;
        _hotkeysPanePerRow = defaultPerRow;
        return this;
    }

    /// <summary>按统一本地化前缀配置默认的 <c>controls</c> 与 <c>hotkeys</c> 浮层窗格标题及每行数量。</summary>
    public AcrStandardUiBuilder ConfigureStandardOverlayPanes(string locPrefix, int controlsPerRow = 4, int hotkeysPerRow = 4)
    {
        var prefix = locPrefix.TrimEnd('.');
        return ConfigureControlsPane("controls", $"{prefix}.overlay.controls_title", controlsPerRow)
            .ConfigureHotkeysPane("hotkeys", $"{prefix}.overlay.hotkeys_title", hotkeysPerRow);
    }

    /// <summary>构建不可变的 <see cref="RotationUi"/> 声明。</summary>
    public RotationUi Build()
    {
        IReadOnlyList<OverlayPane> panes;
        if (_explicitPanes.Count > 0)
        {
            panes = _explicitPanes.ToArray();
        }
        else
        {
            var built = new List<OverlayPane>(2)
            {
                new(_controlsPaneKey, _controlsPaneTitleKey, OverlayPaneKind.Controls, _overlayToggleKeys.ToArray(), _controlsPanePerRow)
                {
                    DefaultHiddenKeys = _overlayDefaultHiddenToggleKeys.ToArray(),
                },
            };
            if (_overlayHotkeyKeys.Count > 0)
            {
                built.Add(new(_hotkeysPaneKey, _hotkeysPaneTitleKey, OverlayPaneKind.Hotkeys, _overlayHotkeyKeys.ToArray(), _hotkeysPanePerRow)
                {
                    DefaultHiddenKeys = _overlayDefaultHiddenHotkeyKeys.ToArray(),
                });
            }
            panes = built.ToArray();
        }

        return new RotationUi(
            _controls.ToArray(),
            _settings.ToArray(),
            _hotkeys.ToArray(),
            _mutations.ToArray(),
            _priorityRequests.ToArray())
        {
            Presets = _presets.ToArray(),
            Panes = panes,
            Changelog = _changelog.ToArray(),
        };
    }
}
