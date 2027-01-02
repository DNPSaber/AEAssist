# AEAssist4.ImGuiEx — ImGui 安全封装层

独立 UI 库（`net10.0-windows`）：不引用 Core、DI、i18n 或 `Configuration`；引用 Dalamud dev DLL（`Dalamud`、`Dalamud.Bindings.ImGui`、`Dalamud.Bindings.ImPlot`），接入 `AEAssist4.Analyzers`。本目录无直属 `.cs` 文件。

## 直属子目录

- `Primitives/` — DPI 缩放 + `ImRaii`/值类型 `using` 作用域：`ClipRectScope`、`UiFont`（小字/标题烘焙、折行、`PickScaledFont` 缩放选字与零分配 Span 测量/绘制）、`UiImage`、`UiInput`、`UiLayout`（`TreeNode`/`Child`）、`UiMouse`（`ClickedAnywhere`/手型光标）、`UiPopup`、`UiSelect`、`UiText`（`TextUnformatted`/`VisibleSpan`/`Bullet`）、`UiTooltip`、`UiWindow`、`UiWorldMarker`。
- `Layout/` — `Card`、`CardHeightCache`、`CollapsibleCard`（可折叠分类卡片）、`IslandPanel`（无原生框浮岛：半透明垫底、流动虚线框、`DragSurfaceAt` 与 `Popup`）、`IslandFlyout`（自管开合普通浮出窗）、`IslandTheme`（强调色取 `UiColors.Accent()`）、`NavRailLayout`（双栏隔离滚动）、`SegmentedTabs`。
- `Controls/` — `ConfigCheckbox`、`KeyCap`、`MetricGrid`、`PillToggle`、`ChipToggle`、`IslandButton`（`IslandGlyph`/`IslandButtonKind`，`Draw` 支持可选 `contentScale`）、`IslandGlyphs`、`IslandSwitch`、`IslandSearchBox`、`RadarCanvasTransform`（`RadarOrientationMode`）、`ScaledButton`、`SegmentedStateBar`、`SettingRow`、`StatusBadge`、`UiBanner`、`UiDangerButton`（`UiDangerButtonState`）、`UiEmptyState`、`UiSearchInput`、`UiSectionHeader`、`UiToast`。
- `Effects/` — `UiFx`（零分配翻转、`AddDashedRoundedRect`、`DrawStatusDot`、`DrawOrbit`）、`UiAnim`（固定容量过渡与弹簧）、`UiGlass`（毛玻璃与鼠标柔光）、`UiScroll`（平滑滚轮与顶点边缘渐隐）、`ToggleFxTracker`、`StadiumShape`、`RoundedRectShape`。
- `Safety/` — `UiColors`（集中颜色表，禁在业务 UI 散落 `Vector4`）、`DrawListChannelsScope`（值类型 `ref struct` 封装 `ChannelsSplit`/`ChannelsMerge` 与通道切换）。
- `Automation/` — 零开销语义化 UI 探针（`UiAutomationProbe`/`UiWidgetNode`/`UiWidgetRole`）与布局审计（`UiLayoutAuditor`），仅 `--ui-test` 启用并在 `EndFrame()` 发布不可变快照。

## 硬规则

1. 成对 `ImGui`/`ImGuiP`/`ImDrawListPtr`/`ImPlot` 走 `ImRaii`、`UiWindow.Scope` 或 `ClipRectScope`（`AEAssist4.ImGuiEx.*` 为 `AEAS0009` 豁免面）。
2. `UiWindow.Begin` 返回 `Scope`（`using var window = ...` 包裹正文），`Dispose` 无条件配对 `End`（`Backdrop` 与钳制异常亦先 `End` 再抛）。`UiWindow.KeepInViewport` 默认开启，自动钳制 `UiWindow.Begin` 与 `IslandPanel.DragSurfaceAt`；Dalamud `Window` 子类在 `PreDraw` 设 `ForceMainWindow = UiWindow.KeepInViewport` 并调 `ClampWindowToViewport`，在 `Draw` 调 `ClampCurrentWindowToViewport`。无配对风险调用直接暴露（如 `UiTooltip.SetTooltip`、`UiLayout.SameLine`、`Divider`），有配对风险收 `Action` 或返回 `IDisposable` 值类型。
3. 界面文案由调用点本地化后传入，异常消息用英文；DPI 缩放仅在本库乘一次 `ImGuiHelpers.GlobalScale`（`UiLayout.Width`/`UiImage.Scaled` 收逻辑像素），调用方不重复缩放。
4. `label` 兼作显示文本与 widget ID，同窗同名控件须 `"文本##固定id"`；自绘文本用 `UiText.VisibleSpan(label)` 剥离 `##` 后再测量绘制；`UiText` 走 `TextUnformatted` 防 printf 吞 `%`。
5. `Card` 子窗 ID 由 `Card.MakeId(id, label)` 派生，高度缓存于 `CardHeightCache`（容量 64、LRU），`id`/`label` 均空抛 `InvalidOperationException`。
6. `SegmentedTabs.Draw`/`ActiveIndex` 按索引记录选中项；`NavRailLayout.DrawNavigation` 以 `ClampSelectedIndex` 钳制索引并以左右双 `ImRaii.Child` 隔离滚动，稳态零闭包/零字符串分配。
7. `PillToggle`/`SegmentedStateBar`/`MetricGrid` 提供纯逻辑尺寸或钳制函数供无头测试；真实绘制走 `MeasureScreen` 与零堆分配 DrawList 原语。
8. `UiPopup.ContextWindow`/`ContextItem` 与 `IslandPanel.EndCore` 用 `try/finally` 保证原生栈成对；本库不吞业务异常。
9. 命名空间固定 `AEAssist4.ImGuiEx.{Sub}`，只封装有真实调用点的能力。
10. 浮岛风格全局生效：每扇窗口打开前推入 `IslandTheme.Push()`（`Window` 子类在 `PreDraw`/`PostDraw`），强调色只读 `UiColors.Accent()`；两态切换经 `UiAnim` 过渡（悬停 0.10s、选中/展开/显隐 0.14s）。
11. 会触发其他窗口显隐的面板用 `IslandFlyout`，不用 `IslandPanel.Popup`（失焦即关，仅用于单选下拉列表）；交互须双向验证并纳入模拟器 UI 自动化套件。
12. `SettingRow.Combo`、`SettingRow.SliderInt`、`SettingRow.SliderFloat` 与 `SettingRow.Custom(Action<float>)` 按设置行右侧的可用宽度限制控件宽度；`UiLayout.Width`/`WithItemWidth`/`WithLabeledItemWidth` 将控件宽度钳制在当前可用宽度内（带可见标签时同时预留右侧标签宽）。`UiSelect.Combo` 为卡片内的弹出列表保留上下边距，避免首尾选项的高亮被裁切。

## 不封装范围

`GetIO`、窗口位置/尺寸、`SetNextWindow*`、`IsKeyPressed`、`ImRaii.PushColor`/`PushId`、OpenGL 后端。

## 交互与动效守则（真机约束）

1. **画面外点击走 `UiMouse.ClickedAnywhere()`**：Dalamud 仅在鼠标悬停插件窗口时向 ImGui 投递点击，点游戏世界时 `ImGui.IsMouseClicked` 恒假。
2. **`IsItemHovered` 只看矩形**：盖在按钮上的拖动区用 `ImGuiP.GetHoveredID() == ImGuiP.GetItemID()` 判自身悬停；可点击自绘控件悬停调 `UiMouse.Hand()`。
3. **动效分类**：开合/悬停/淡入用 `UiAnim.Toggle`/`Towards`（`GlideStep`）；位置/尺寸变化用 `UiAnim.Spring`/`SpringStep`；显式进度用 `Step` 套 `EaseOutCubic`/`EaseOutBack`。
4. **列表圆点与内嵌页签**：圆点用 `UiText.Bullet`（不用 `ImGui.Bullet`）；内嵌页签优先于另开窗口，用 `SegmentedTabs.Draw` 切页并按页宽调 `FitWidth` 收进视口。
5. **毛玻璃与鼠标光**走 `UiGlass`（`PrependBlurBehind`/`AddBlurBehind`）：普通窗口经 `UiWindow.Begin` 自动挂载；Dalamud `Window` 子类设 `AllowBackgroundBlur = false` 并在 `Draw` 首句调 `UiGlass.WindowBackdrop()`；自绘垫底归 `IslandPanel`。仅真机开启（`UiGlass.Supported`），底色走 `UiGlass.SurfaceAlpha`，右键转视角复用最近合法坐标淡出。
6. **滚动容器、拖动与绘制顺序**：滚动容器带 `UiScroll.Flags` 并首句 `using var scroll = UiScroll.Begin();`；`UiScroll` 仅淡出小图元且仅在鼠标停在本窗（或无独立滚动子窗）时接管滚轮；`IslandPanel.DragSurfaceAt` 排在内容后且仅空白处可拖；`NavRailLayout.FlushBar` 在条目画完后调用；带标题栏窗口一律 `NoCollapse`。

## 验证

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Project src/AEAssist4.ImGuiEx
# 或纯逻辑单测：
dotnet build test/AEAssist4.CombatRoutine.Tests -c Release -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -noColor -class AEAssist4.CombatRoutine.Tests.Ui.ImGuiExTests
```

无头进程无 ImGui context，直接调用原生 ImGui 会触发访问违例；`ImGuiExTests` 仅测纯逻辑与数据，视觉效果在模拟器中验证。
