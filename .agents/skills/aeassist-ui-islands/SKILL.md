---
name: aeassist-ui-islands
description: 修改或新增 AEAssist4 宿主界面（浮岛风格）时使用——状态胶囊、热键/开关浮层、快捷面板、设置面板、主窗口与各模块页面，以及 ImGuiEx 里的控件、主题、动效、毛玻璃、滚动。给出该用哪个现成控件、每类改动必须遵守的规则、以及模拟器与游戏内两段验证流程。
---

# AEAssist4 浮岛风格界面改动指导

让宿主界面改动与现有浮岛风格一致、遵守 ImGuiEx 约束，并完成模拟器与游戏两段验证。

必读约束：
- [AGENTS.md](../../../AGENTS.md)：无中文字面量（`AEAS0001`）、一类一文件、中文注释。
- [`src/AEAssist4.ImGuiEx/AGENTS.md`](../../../src/AEAssist4.ImGuiEx/AGENTS.md)：硬规则 1–11 与「交互与动效守则」1–6，以及完整控件表。
- [`docs/ui-islands.md`](../../../docs/ui-islands.md)：界面全貌、关键决策与已知问题。

## 工作流检查清单

### 1. 范围与选型（先查现成控件）
- 先改用户明确要求的项；额外发现的问题列清单由用户决定。视觉取舍（配色、尺寸、布局）无定案时先出图/截图确认。
- 状态区分不能只靠颜色；浮层占地小且默认锁定。
- 复用 `AEAssist4.ImGuiEx` 现成组件（详表见 `src/AEAssist4.ImGuiEx/AGENTS.md`）：
  - 窗口：`UiWindow.Begin`（Dalamud `Window` 子类：`PreDraw` 推 `IslandTheme.Push()` + `AllowBackgroundBlur = false`，`Draw` 首句 `UiGlass.WindowBackdrop()`）。
  - 浮层与弹出：`IslandPanel`（`DragSurfaceAt`）、`IslandFlyout`（`IslandPanel.Popup` 仅用于单选即关下拉）。
  - 基础控件：`ChipToggle`（浮层）、`IslandSwitch`（设置行）、`IslandButton`、`SegmentedTabs.Draw`、`Card`、`UiScroll`（`UiScroll.Flags` + `UiScroll.Begin()`）。
  - 颜色与交互：`UiColors.Accent()`（不写死 `Vector4`）、`UiGlass.SurfaceAlpha(...)`、`UiMouse.ClickedAnywhere()`、`UiMouse.Hand()`。

### 2. 实现约束
- **状态过渡**：开合/悬停用 `UiAnim.Toggle`/`Towards`，位置/尺寸用 `UiAnim.Spring`（每帧推进，部分帧不可算时复用上次目标如 `NavRailLayout.FlushBar`），切页用 `UiAnim.Enter`/`Switch`。
- **存档迁移**：改默认值须升 `OverlayLayoutLimits.SchemaVersion`，并在 `OverlayLayoutReconcile` 中仅迁移仍为旧默认值的字段，配旧存档测试。
- **双向交互与开关入口**：开/关、显/隐、锁/解、展/收正反双测；窗口经 `HostWindowSwitchboard` 开关控制且默认关闭。
- **渲染与性能**：共用滑动指示条最后画；滚轮事件只归单层消费；`Draw` 热路径零分配（不 `new`/拼串/建委托，缓存 `Action` 字段）。
- **双语文案**：使用 `App.Loc("key")` 并附中文注释，同步更新 `src/AEAssist4/Config/loc/zh-cn.json` 与 `en.json`；遵守 `docs/conventions/comments-and-i18n.md`「UI 文案写作规范」。

### 3. 三段验证

```powershell
# 0) UI 文案校验
node tools/check-ui-copy.mjs

# 1) 宿主测试
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -Fast

# 2) 模拟器界面自动化（截图输出至 artifacts/ui-tests/zh-cn/screenshots/）
dotnet build test/AEAssist4.Simulator -c Debug -p:Platform=x64
powershell -NoProfile -ExecutionPolicy Bypass -File tools/ui-test/run-ui-tests.ps1 -Configuration Debug -NoBuild

# 3) 真机构建验证（Debug 与 Release 同时编译）
dotnet build AEAssist4.sln -c Debug -p:Platform=x64
dotnet build AEAssist4.sln -c Release -p:Platform=x64
```

- 新交互在 `test/AEAssist4.Simulator/Automation/Suites/` 对应套件补充正反双向步骤（现含 4 个 `IUiTestSuite`：`MainWindowAndHostModulesSuite` 含 `GlobalSearchSuite`、`CombatRoutineMainPanelSuite`、`BardThreePopupsSuite`、`TankSupportBarSuite`）；纯布局/迁移逻辑在 `test/AEAssist4.CombatRoutine.Tests/Ui/` 单元测试。
- 自动化验收要求全部套件通过且 `LayoutErrors=0`；须亲自查看生成截图确认视觉细节。
- 真机必查（模拟器不可覆盖）：毛玻璃与鼠标光、字体清晰度、点游戏画面收起面板、动画手感（编译后在 Dalamud 重载 `Output/Debug/AEAssist4/AEAssist4.dll` 或 `Output/Release/AEAssist4/AEAssist4.dll`）。

### 4. 收尾
- 新增通用规则写入 `src/AEAssist4.ImGuiEx/AGENTS.md`，架构决策或已知问题同步 `docs/ui-islands.md`。
- 不提交 `reports/`、`research_notes/`、`artifacts/`；仅在用户要求时执行 git 提交。
