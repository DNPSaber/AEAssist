# 浮岛风格界面

本文描述 AEAssist4 宿主与 ACR 浮岛风格界面的组成、控件分层、设计决策、布局存档与验证方式。具体编码规则见 [`src/AEAssist4.ImGuiEx/AGENTS.md`](../src/AEAssist4.ImGuiEx/AGENTS.md)（硬规则 14–17 与「交互与动效守则」），修改界面配合 skill `aeassist-ui-islands` 使用。

## 1. 设计原则

顺序为**体验第一，风格第二**：

- **状态显式可读**：运行 / 暂停 / 停止同时具备文字、图形与动效差异（环绕光长短、速度与数量），不单独依赖颜色区分。
- **常用外置、细节内收**：战斗常驻状态胶囊与热键/开关浮层，详细设置与管理收在设置面板与主窗口内。
- **可搜索与可撤回**：设置项支持关键字搜索、已修改标记、单项恢复与「仅看已修改」过滤。
- **不干扰战斗操作**：浮层占地紧凑、默认锁定位置、半透明暗底保证任意战斗画面下的可读性。
- **轻量动效反馈**：状态切换提供过渡与少量粒子反馈，热路径零堆分配。

## 2. 界面组成

| 界面 | 职责 | 入口代码（`src/AEAssist4/`） |
|---|---|---|
| 状态胶囊 | 状态点 + 状态文字 + ACR 名 + 暂停/继续 + 停止 + 主动攻击 + 快捷 + 设置；精简模式保留状态、暂停/继续、停止与主动攻击，可选联动暂隐其他战斗浮层 | `Modules/CombatRoutine/Ui/StatusCapsule.cs` |
| 实时决策提示胶囊 | 有宿主控制或 ACR 关键决策时，在状态胶囊正下方平滑弹出单行浮岛胶囊（图标 + 来源标签、依据 → 动作、可选倒计时与 `+N` 并发角标；不显示推理耗时），静默超时或展开快捷/设置面板时自动上收 | `Modules/CombatRoutine/Ui/ActivityCapsule.cs`、`Scheduling/CombatActivityFeed.cs` |
| 快捷面板 | 起手选择、当前时间轴、副本模式、浮层显隐开关、「调整位置」开关与精简模式联动隐藏浮层开关 | `StatusCapsule.cs`（经 `IslandFlyout`） |
| 设置面板 | 循环 / 热键 / 外观 / 日志四页；支持搜索、已修改标记与单项恢复；左下角提供主窗口与宿主设置开关 | `Modules/CombatRoutine/Ui/SettingsDrawer.cs`、`SettingRows.cs` |
| 热键面板、开关面板 | 战斗浮层：44 像素热键格与 4×2 紧凑胶囊开关 | `Modules/CombatRoutine/Ui/RotationOverlayRenderer.cs` |
| 主窗口 | 首页与战斗循环页共用「运行 / 暂停 / 停止 / 主动攻击」胶囊栏（与状态胶囊同步）；左导航（含「界面」与「系统与数据 → 内容包」页签）+ 右内容；宿主设置、[更新日志](github-release-and-custom-repo.md#版本号与主窗口更新日志)与关于页均为内嵌页 | `Framework/Windows/MainWindow.cs`、`ConfigWindow.cs`、`ReleaseNotesPage.cs`、`AboutPage.cs`、`Modules/Interface/InterfaceModule.cs`、`Modules/SystemData/SystemDataModule.cs`、`Modules/ContentPacks/UI/ContentPacksPanel.cs` |
| 全局搜索 | 主窗口左栏或 Ctrl+K。按中英文名称查找模块、页签、宿主设置与当前职业选项。点击或按回车可展开分组、滚动并短暂高亮目标，不会自动开启上级功能。自定义名称和时间轴参数按提供的名称与键名匹配。 | `Framework/Windows/GlobalSearchOverlay.cs`、`SettingSearchCatalog.cs`、`SettingSearch.cs` |
| 近战身位提示器 | 在「界面 → 身位与辅助」启用并编辑样式，默认关闭。背后提示一个区域，侧面提示左右两个区域。箭头表示需要调整，勾号表示角度正确。真北生效或目标无需身位时隐藏。 | `Modules/CombatRoutine/Ui/MeleePositionalOverlay.cs`、`Modules/Interface/InterfaceModule.cs` |
| 坦克支援减热键栏 | 四坦统一的宿主级独立浮层：竖排 7 格对应小队 2–8 号位，骑士在栏头切换干预/保护（保护施放成功后自动切回），键位与位置四坦共享；默认关闭，在「界面 → 浮层与胶囊」启用。 | `Modules/TankSupportBar/TankSupportBarOverlay.cs`、`Modules/Interface/InterfaceModule.cs`、`Config/TankSupportBarSettings.cs` |
| ACR 总览 | 更新日志、设置、热键、样式与独立面板；设置面板内嵌其页签 | `Modules/CombatRoutine/Ui/AcrHubWindow.cs` |

窗口间的显隐切换关系集中在 `Framework/Windows/HostWindowSwitchboard.cs`。

### 浮层显示条件

在「界面与 HUD → 浮层与胶囊」分别设置 AI 控制、AI 热键、状态胶囊、坦克支援减热键栏和 2D 战术雷达。各职业共用设置。已开启的浮层默认始终显示，也可选「仅战斗中显示」「仅副本内显示」或「战斗中或副本内显示」。副本内包括开战前和团灭后的等待时间。雷达与机制避险页共用显示条件设置。另有全域开关「任务对话/过场时隐藏浮层」（默认开启）：处于任务对话或过场动画时全部浮层暂时隐藏，对话结束自动恢复；普通 NPC 对话靠 Talk 对话框可见性判定，骑乘/游泳等占用状态不触发。

自动隐藏保留手动开关、位置和按键绑定，不改变循环运行状态。快捷面板、设置面板和实时决策提示跟随状态胶囊。编辑 HUD 布局时暂时忽略显示条件，手动关闭、精简模式联动与 PvP 限制仍然生效。

编辑 HUD 布局时，可拖动坦克支援减热键栏的空白处调整位置。启用「网格吸附」后，松开鼠标时栏位对齐网格。「重置全部位置」会将支援栏恢复到四个坦克职业共用的默认位置。退出编辑后保留原来的「锁定位置」设置。

### 精简胶囊与雷达

在「界面」的状态胶囊设置里选择精简模式内容。默认保留主动攻击开关，可另选一个常用开关。职业循环提供的开关仅在对应循环可用时显示。量谱微条读取当前职业首个有上限的可用资源，悬停查看数值。战斗中可显示下一机制开始倒计时、禁打副目标数和待切换的强制目标。倒计时按战斗或当前阶段计时，离开战斗后隐藏。

2D 战术雷达可分别开关场标、队友职责和机制箭头。分工未知时用 T、H、D 标出防护、治疗和输出。绿箭头指向分摊位置，紫色虚线指向连线目标，击退箭头标出预计落点。首领朝向和身位默认关闭，启用后黄箭头表示正面，蓝弧表示侧面，绿弧表示背面。全向目标不画身位弧。

### 近战身位提示样式

近战身位提示器总开关和全部样式、辅助范围与玩家判定设置集中在主窗口左侧「界面 → 身位与辅助」页签，无独立配置窗口。可在启用提示器之前调整；关闭总开关会隐藏身位和全部辅助标记，并保留设置。

默认的「扇形填充」从目标中心向外填充整个 90° 扇区，GCD 刚开始时仍显示外框和箭头或勾号。「环形进度」沿内弧显示 GCD 进度，两侧均从前往后点亮。「无进度」仅显示静态弧带和标记。已保存的样式选择会保留。

大小（50%–200%）调整弧带宽度或扇形超出目标圈的距离，不影响身位判定和辅助圈。已到位和需调整可分别选择颜色和填充不透明度（0%–100%），默认使用绿色和琥珀色。线条粗细为 1–6。启用独立边框后，可单独设置外轮廓的颜色、不透明度和粗细。

辅助显示默认关闭。每一项启用后均可独立调整颜色、不透明度和粗细。目标攻击范围圈以当前可选中的存活敌方目标为中心，按「目标判定半径 + 玩家判定半径 + 职能距离」绘制，表示职业的技能参考射程（坦克与近战也作为自动攻击距离参考）：坦克与近战 3 米，其余战斗职能 25 米，未知或非战斗职业不绘制。长臂猿范围圈需先启用目标攻击范围圈，在同一中心上再叠加「增加距离」数值（0–5 米，默认 2）。「以自身高度绘制范围圈」默认开启，开启时两个范围圈的绘制高度使用玩家自身高度，关闭时跟随目标高度。「远程职业不显示范围圈」默认开启，使用远程物理、法系或治疗职业时隐藏目标攻击范围圈和长臂猿范围圈，不影响玩家判定点；关闭后按 25 米绘制。判定点标记玩家脚下的位置，无需选中目标，可设为仅在战斗中显示，并可在进入范围圈时自动改为对应范围圈颜色。

暂停或停止循环时不再提示技能身位，已勾选的辅助项仍按场景显示。切图、死亡、占用或 PvP 时隐藏辅助项。「恢复身位提示默认样式」会还原外观并关闭附加项，保留提示器总开关。

## 3. 控件库分层（`src/AEAssist4.ImGuiEx/`）

| 目录 | 主要类型 | 用途 |
|---|---|---|
| `Layout/` | `IslandTheme` | 全局配色、圆角与间距；每扇窗口绘制前推入 |
| | `IslandPanel` | 无标题无边框浮层面板，内容后垫圆角半透明底；解锁时绘制流动虚线框 |
| | `IslandFlyout` | 自管理开合的浮出普通窗口（非 ImGui 弹出层） |
| | `NavRailLayout`、`SegmentedTabs`、`Card` | 弹簧滑动导航条/页签与带间距淡入卡片 |
| `Controls/` | `ChipToggle`、`IslandSwitch`、`IslandButton`、`IslandSearchBox` | 紧凑胶囊开关、滑动开关、图标/文字按钮与搜索框 |
| `Effects/` | `UiAnim` | 状态过渡：`Toggle` / `Towards`、`Spring`、`Enter` / `Switch` |
| | `UiFx` | 翻转扩散圈与粒子、状态点呼吸、胶囊环绕光、虚线圆角框 |
| | `UiGlass` | 背景模糊与鼠标光；窗口 / 浮层 / 卡片三档不透明度 |
| | `UiScroll` | 平滑滚动与上下边缘渐隐 |
| `Primitives/` | `UiMouse`、`UiFont` | 系统鼠标点击判定与手形光标；按字号选烘焙字体 |
| `Safety/` | `UiColors` | 统一调色板；强调色统一读取 `UiColors.Accent()` |

## 4. 关键设计决策

| 决策 | 原因 |
|---|---|
| 浮层默认锁定；「调整位置」仅允许拖动空白处，内容仍可点击 | 随时可调整位置，同时不阻塞战斗点击 |
| 快捷面板与设置面板使用普通窗口而非 ImGui 弹出层 | 弹出层在其他窗口获焦时会被自动关闭，导致切换浮层时面板消失 |
| 「点别处收起」读取系统鼠标按键 | Dalamud 仅在鼠标位于插件窗口内时将点击交给 ImGui |
| 设置面板贴着胶囊展开，按视口剩余空间选择上下左右方向 | 避免固定侧展开导致贴边遮挡或超出屏幕 |
| 宿主设置并入主窗口；所有窗口入口均为开关语义 | 减少独立窗口数量，重复点击可反向关闭 |
| 插件加载后不自动弹出主窗口 | 屏幕已有状态胶囊与恢复图标入口 |
| 标题栏窗口去掉折叠按钮；主窗口去掉 Dalamud 三条杠菜单 | 主题内边距较大时折叠按钮与关闭点击区易重叠误触 |
| 毛玻璃使用 Dalamud 原生模糊回调并可整体关闭，低模糊同步减轻压暗层 | 复用宿主管线（原生模糊先缩至 1/8 再放大，仅 0 完全清晰） |
| 滚动区边缘通过修改顶点透明度渐隐，背景底块不参与 | 防止半透明底上色带外露或整卡从头淡到尾 |
| 状态三态采用不同环绕光形态，运行与暂停时外圈跑马灯同步当前 ACR 主题色、停止时保持中性灰；实色按钮文字按底色亮度自动选深色/白色 | 兼顾色弱可读性、主题统一与对比度 |

## 5. 存档与默认值

- **悬浮图标与图集回退**：主窗口收起后的悬浮图标默认 48×48，在「界面 → 常规与效果」可调 24–96 逻辑像素。主窗口恢复按钮与模拟器共用内嵌的 `Branding/AE2Logo.png`。热键边框与充能数字分别取自游戏 `IconA_Frame`、`IconA_ChargeIcon` 图集，不可用时由 ImGui 绘制兜底，无需随插件分发图片目录。
- **布局归属**：状态胶囊（`Configuration.StatusCapsule`）、AI 控制与 AI 热键主浮窗（`Configuration.SharedOverlay`）的位置、显隐、锁定、每行个数与不透明度，以及全局外观（`Configuration.OverlayStyle`：主色、图标尺寸、胶囊高度、项间距、背景不透明度、锁定时隐藏标题栏、显示浮层标题、鼠标穿透）均由宿主统一保存并在所有 ACR 间共用；主浮窗共用固定的 ImGui 窗口槽位 ID（`###acr-overlay-controls` / `###acr-overlay-hotkeys`），切换或重载 ACR 不改变其位置与外观。状态胶囊大小（70%–150%，默认 100%）与背景不透明度（0%–100%，默认 78%）同步作用于紧贴其下的实时决策提示胶囊（不影响快捷面板与设置面板），精简联动仅在渲染层暂隐而不改写各浮层显隐存档。各 ACR 自身的 `overlay-layout.json` 仅保存该 ACR 的项顺序、隐藏项、独立工具面板、总览开关及额外的非主自定义窗格。
- **Schema 与迁移**：浮层布局定义在 `Framework/Windows/OverlayLayout.cs`，当前 `SchemaVersion = 8`（暗底 0.72、图标 44、胶囊高 26、间距 10、热键每行 8、默认锁定）。修改默认值时必须同步递增版本号并在 `OverlayLayoutReconcile.cs` 编写仅覆盖旧默认值的兼容迁移，且补充旧存档测试夹具。
- **界面效果配置**：`Config/Configuration.cs` 的 `KeepWindowsInScreen`（默认开启）在 `CoreEntry` 启动时写入 `UiWindow.KeepInViewport`；`GlassEffect`、`GlassOpacity`、`GlassPanelOpacity`、`GlassCardOpacity`、`GlassBlur` 在 `CoreEntry` 启动时写入 `UiGlass`。

## 6. 验证方式

```powershell
# 宿主测试（增量构建 + 相关测试）
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -Fast

# 模拟器界面自动化：默认 --suite=all（4 个 IUiTestSuite，37 步），截图输出至 artifacts/ui-tests/zh-cn/screenshots/
dotnet build test/AEAssist4.Simulator -c Release -p:Platform=x64
powershell -NoProfile -ExecutionPolicy Bypass -File tools/ui-test/run-ui-tests.ps1 -Configuration Release -NoBuild

# 游戏内验证：同时构建 Debug 与 Release 后在 Dalamud 中重载
dotnet build AEAssist4.sln -c Release -p:Platform=x64
dotnet build AEAssist4.sln -c Release -p:Platform=x64
```

- 纯逻辑测试位于 `test/AEAssist4.CombatRoutine.Tests/Ui/`（`IslandFxTests`、`SettingsDrawerTests`、`UiAutomationTests`）与 `OverlayLayoutReconcileTests`。
- 自动化套件位于 `test/AEAssist4.Simulator/Automation/Suites/`：`--suite=all` 运行 4 个 `IUiTestSuite` 共 37 步——`MainWindowAndHostModulesSuite`（14 步，内部调用 `GlobalSearchSuite`）、`CombatRoutineMainPanelSuite`（4 步）、`BardThreePopupsSuite`（13 步）与 `TankSupportBarSuite`（6 步，详见 [imgui-ui-automation.md](imgui-ui-automation.md)）。
- 真机专属验证项（模拟器底色不透明、无游戏字体系统且点击均经 ImGui）：毛玻璃与鼠标光、字体清晰度、点游戏画面收起面板及实际动画手感。
