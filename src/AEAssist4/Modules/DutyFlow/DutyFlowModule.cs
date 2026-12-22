using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.Movement;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

namespace AEAssist4.DutyFlow;

/// <summary>纯 JSON 副本流程与自动进退本设置页。</summary>
internal sealed class DutyFlowModule : IModule
{
    private const float FoodComboWidth = 320f;
    private const float FoodIconSize = 24f;
    private const long FoodRefreshIntervalMs = 2_000;

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly DutyFlowService _service;
    private readonly MovementArbiter _movementArbiter;
    private readonly IMemApiData _data;
    private readonly IMemApiAction _action;
    private readonly IMemApiIcon _icons;
    private readonly IMemApiTextures _textures;
    private readonly IClock _clock;
    private readonly Action _drawCoreCard;
    private readonly Action _drawFoodOptions;
    private readonly List<FoodItemInfo> _ownedFoods = [];
    private readonly Dictionary<uint, (string Name, uint ItemLevel, string Label)> _foodItemLabels = [];

    private string? _cachedFoodEntryTemplate;
    private bool _changed;
    private long _nextFoodRefreshMs;

    /// <summary>构造副本流程设置模块。</summary>
    public DutyFlowModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        DutyFlowService service,
        MovementArbiter movementArbiter,
        IMemApiData data,
        IMemApiAction action,
        IMemApiIcon icons,
        IMemApiTextures textures,
        IClock clock)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _service = service;
        _movementArbiter = movementArbiter;
        _data = data;
        _action = action;
        _icons = icons;
        _textures = textures;
        _clock = clock;
        _drawCoreCard = DrawCoreCardContent;
        _drawFoodOptions = DrawFoodOptions;
    }

    /// <inheritdoc />
    public ModuleInfo Info { get; } = new("dutyflow", "module.dutyflow", ModuleOrder.DutyFlow); // 副本流程

    /// <inheritdoc />
    public void DrawContent()
    {
        _changed = false;

        new Card
        {
            Id = "dutyflow_core_card",
            Label = App.Loc("dutyflow.core_card"), // 副本流程控制
            ContentsAction = _drawCoreCard
        }.Draw();

        if (_changed)
        {
            _configuration.DutyFlow.Normalize();
            _configuration.Save(_pluginInterface);
        }
    }

    /// <inheritdoc />
    public void OnSelected() => RefreshOwnedFoods();

    /// <inheritdoc />
    public void OnDeselected() { }

    private void DrawCoreCardContent()
    {
        var settings = _configuration.DutyFlow;
        var enabled = settings.Enabled;
        if (ConfigCheckbox.Draw(App.Loc("dutyflow.enabled"), ref enabled)) // 启用自动副本流程
        {
            if (enabled)
                _service.StartCycle();
            else
                _service.StopCycle();
            _changed = true;
        }

        var runPlan = settings.GetActiveRunPlan();
        var runCount = runPlan.TargetRunCount;
        using (UiLayout.Disabled(enabled))
        {
            if (UiInput.SliderInt(App.Loc("dutyflow.run_count"), ref runCount, 0, DutyRunPlan.MaxTargetRunCount)) // 运行次数（0 为一直运行）
            {
                runPlan.TargetRunCount = runCount;
                _changed = true;
            }

            using (UiLayout.WithItemWidth(FoodComboWidth))
                UiSelect.Combo(App.Loc("dutyflow.food"), FoodPreview(runPlan.FoodItemId), _drawFoodOptions); // 排本前自动吃食物
            UiTooltip.ForLast(App.Loc("dutyflow.food_hint")); // 进食增益剩余不足 5 分钟时，在排本前吃所选食物（只列出背包里有的，优先 HQ）。
        }

        if (_service.FoodIssue == DutyFoodIssue.NotOwned)
            UiText.Wrapped(App.Loc("dutyflow.food_not_owned")); // 背包里没有所选食物，本次未进食
        else if (_service.FoodIssue == DutyFoodIssue.NotConfirmed)
            UiText.Wrapped(App.Loc("dutyflow.food_not_confirmed")); // 没能吃上所选食物，本次未进食

        UiText.Label(App.Loc(
            "dutyflow.status_line",
            _service.CycleState.ToString(),
            _service.CurrentNodeIndex,
            _service.TotalNodes,
            _movementArbiter.Owner.ToString())); // 状态：{0} | 节点：{1}/{2} | 移动：{3}
        if (_service.ErrorDetail.Length > 0)
            UiText.Wrapped(App.Loc("dutyflow.stopped_reason", _service.ErrorDetail)); // 停止原因：{0}
    }

    private void DrawFoodOptions()
    {
        // 选项打开期间背包可能变化，限频重扫即可。
        if (_clock.ElapsedMs >= _nextFoodRefreshMs)
            RefreshOwnedFoods();

        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        if (UiSelect.Selectable(App.Loc("dutyflow.food_off"), plan.FoodItemId == 0u)) // 不吃
            ChooseFood(plan, 0u);
        for (var i = 0; i < _ownedFoods.Count; i++)
        {
            var food = _ownedFoods[i];
            if (DrawFoodRow(food, plan.FoodItemId))
                ChooseFood(plan, food.ItemId);
        }
    }

    private bool DrawFoodRow(FoodItemInfo item, uint chosen)
    {
        if (TryGetItemIconHandle(item.ItemId) is { } handle)
        {
            UiImage.Scaled(handle, FoodIconSize);
            UiLayout.SameLine();
        }

        return UiSelect.Selectable(ResolveFoodItemLabel(item), item.ItemId == chosen);
    }

    private string ResolveFoodItemLabel(FoodItemInfo item)
    {
        var template = App.Loc("config.potion_entry"); // {0}（品级 {1}）
        if (!string.Equals(_cachedFoodEntryTemplate, template, StringComparison.Ordinal))
        {
            _cachedFoodEntryTemplate = template;
            _foodItemLabels.Clear();
        }

        if (_foodItemLabels.TryGetValue(item.ItemId, out var cached)
            && string.Equals(cached.Name, item.Name, StringComparison.Ordinal)
            && cached.ItemLevel == item.ItemLevel)
        {
            return cached.Label;
        }

        var label = $"{App.Loc("config.potion_entry", item.Name, item.ItemLevel)}##{item.ItemId}"; // {0}（品级 {1}）
        _foodItemLabels[item.ItemId] = (item.Name, item.ItemLevel, label);
        return label;
    }

    private ImTextureID? TryGetItemIconHandle(uint itemId)
    {
        var iconId = _icons.GetPotionIconId(itemId);
        if (iconId <= 0 || _textures.GetIcon((uint)iconId) is not { } icon)
            return null;
        return new ImTextureID(icon.ImGuiHandle);
    }

    private void ChooseFood(DutyRunPlan plan, uint itemId)
    {
        plan.FoodItemId = itemId;
        _changed = true;
    }

    private void RefreshOwnedFoods()
    {
        _nextFoodRefreshMs = _clock.ElapsedMs + FoodRefreshIntervalMs;
        _ownedFoods.Clear();
        foreach (var food in _data.GetFoodItems())
        {
            if (_action.ReadItemState(food.ItemId).Owned)
                _ownedFoods.Add(food);
        }
    }

    private string FoodPreview(uint itemId)
    {
        if (itemId == 0u)
            return App.Loc("dutyflow.food_off"); // 不吃

        var foods = _data.GetFoodItems();
        for (var i = 0; i < foods.Count; i++)
        {
            if (foods[i].ItemId == itemId)
                return foods[i].Name;
        }

        return _data.GetItemName(itemId) ?? App.Loc("config.potion_unknown"); // （已失效，请重新选择）
    }
}
