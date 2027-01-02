# AEAssist4.Simulator — 职业无关离线 ImGui 模拟器

`WinExe`（`net10.0-windows`，`x64`），输出至 `Output/<Config>/Simulator/`。脱离 FFXIV 进程运行 Core 与 ACR，并绘制宿主配置窗口与通用模拟控制面板。引用 Core、`AEAssist4.CombatReplay.Core`、`AEAssist4.Simulation`、`AEAssist4.Simulator.Mocks` 与 OpenTK 4.9.3；职业数据来自宿主内置的 `AEAssist4.Jobs`，不引用任何 `acr/` 工程。

## 目录与直属类型

| 子目录 | 职责 |
|---|---|
| `Automation/` | `--ui-test` ImGui Playwright 风格自动化引擎：`UiTestSession`、`UiLocator`、`OffscreenFramebuffer`、`ImGuiWindowInspector`、`SyntheticInputDriver`、`FrameCapture`、`ScreenshotVerifier`、`GlIconProvider`、`Suites/` |
| `Replay/` | `ReplayPreviewPlayer`、`ReplayPreviewWindow`、`ReplayPreviewScene` 在独立模拟世界播放 2D / 3D 轨迹，支持拖动与倍速 |
| `Rendering/` | `ImGuiRenderer`：`Dalamud.Bindings.ImGui` 的 OpenGL 3.3 Core 渲染后端（Shader、VBO/IBO、高 DPI 与中文字体图集） |

直属 `.cs` 顶层类型：
- `Program` — CLI 解析、无头健康检查分派与窗口壳启动
- `SimulatorMode` — 互斥无人值守模式枚举：`None`（交互窗口）、`CombatSmoke`、`HeadlessSmoke`、`UiTest`、`ReplayCheck`
- `SimulatorWindow` — OpenTK `GameWindow` 宿主壳，驱动 `MockFramework`、宿主 UI 与模拟器工具面板
- `CombatSmokeCheck` — `--combat-smoke` 职业无关三步校验（选中战斗模块 → 选中指定或首个 ACR → 验证面板跟随）
- `HeadlessSmokeCheck` — `--headless-smoke` 无窗口无 OpenGL 健康校验（装配 Core + 推进 10×100ms 虚拟帧）
- `ReplayCheck` — `--replay-check` 无头回放校验：用共享 `ReplayInputLoader` 加载上游 `ReplayFightTimeline`，经 `ReplayWorldPlayer` 跑完整场回放并打印阶段轨迹
- `MockKeyboardPanel` — 绑定 `MockKeyState` 单例的模拟键盘切换面板

## 模式与命令

```powershell
dotnet build test/AEAssist4.Simulator -c Release -p:Platform=x64
dotnet run --project test/AEAssist4.Simulator -p:Platform=x64 -- --smoke
dotnet run --project test/AEAssist4.Simulator -p:Platform=x64 -- --combat-smoke
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --headless-smoke
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --replay-check --replay=<fight.json> --encounter=<encounter.json>
powershell -NoProfile -ExecutionPolicy Bypass -File tools/ui-test/run-ui-tests.ps1 -NoBuild -Configuration Release
```

- **模式互斥**：`--combat-smoke`、`--headless-smoke`、`--ui-test` 与 `--replay-check` 互斥，同时指定在 `Program.ParseMode` 抛 `ArgumentException`。
- `--ui-test`：开启 `UiAutomationProbe`，用离屏 RGBA8 FBO + `ImGuiIO` 合成输入自动测试全模块与三大 ACR 弹窗，产出针对性截图与 `report.html`。详见 `docs/imgui-ui-automation.md`。
- `--smoke`（或环境变量 `AEASSIST_SIMULATOR_SMOKE=1`）：打开窗口，渲染首帧后退出（`SimulatorWindow.OnRenderFrame`）；首帧前退出抛异常（`Program.Main`）。
- `--combat-smoke`（可选 `--folder=<包目录名>`）：切到 `CombatRoutineModule`、选中目标或首个已加载 rotation、断言 `CurrentRotationKey` 跟随切换后退出（`CombatSmokeCheck.Advance`）。
- `--headless-smoke`：不开窗口、不触碰 OpenGL，以 `dotnet <dll>` 执行即可获取 stdout 输出（`WinExe` 直接运行无控制台输出）；加载 ACR 并推进 10 步 × 100ms 虚拟帧验证管线无异常（`HeadlessSmokeCheck.Run`）。
- `--replay-check`（配 `--replay=<fight.json>`，可选 `--encounter=<encounter.json>`）：无头回放模式；把 `ReplayFightTimeline` 喂给 `SimulatedCombatWorld`，打印事件数、仿真时长与阶段轨迹（`ReplayCheck.Run`）。
- 通用参数：`--acr=<目录>`、`--folder=<包目录名>`、`--schedule=<free|demo|immune|boss-id>`、`--encounter=<encounter.json>`（与 `--schedule` 互斥）、`--replay=<fight.json>`、`--level=<1..100>`、`--skill-speed=<1..5000>`、`--spell-speed=<1..5000>`、`--crit=<1..10000>`、`--dh=<1..10000>`、`--det=<1..10000>`（`Program` 各 `Parse*` 方法）。

## 生命周期与渲染约定

1. **状态单一出处**：模拟器本身不持有会随战斗变化的状态；战斗状态归 `SimulatedCombatWorld`，Dalamud/MemApi 替身与环境替换表归 `AEAssist4.Simulator.Mocks`（`SimulatorEnvironment.Apply`）。
2. **装配与帧循环**（`SimulatorWindow.OnLoad` / `OnUpdateFrame`）：`OnLoad` 创建 `SimulatedCombatWorld` 与 `MockDalamudHost`，调 `CoreEntry.Initialize` 并在覆盖回调中执行 `SimulatorEnvironment.Apply` 与 `ReplaceSingleton<IWindowHost>(new MockWindowHost())`；`OnUpdateFrame`（60Hz）调用 `MockFramework.TriggerFrame()`。
3. **单一渲染路径**（`SimulatorWindow.OnRenderFrame`）：`ImGui.NewFrame()` → `_host.MockUiBuilder.NotifyDraw()` → `DrawSimulatorTools()` → `ImGui.Render()` → OpenGL 渲染。窗口与浮层均经 `IUiBuilder.Draw` 渲染，避免同帧双绘冲突。
4. **键盘单例**：`MockKeyboardPanel.Draw` 直接读写 `MockDalamudHost.MockKeyState`，不缓存第二份按键状态。
5. **高 DPI 与图集**（`ImGuiRenderer.Initialize` / `AddFonts`）：`DisplaySize = ClientSize`（客户区，不传含标题栏和边框的 `Size`，否则渲染与鼠标命中错位）、`DisplayFramebufferScale = framebufferSize / clientSize`、`GL.Viewport` 使用 `FramebufferSize`；`TexDesiredWidth = 4096` 使完整中文范围保持在单张 4k 纹理页内；`io.IniFilename` 固定为 `AppContext.BaseDirectory/simulator_imgui.ini` 并在销毁前清零；中文字体按 XIVLauncherCN/XIVLauncher `NotoSansCJKsc` → `msyh.ttc`/`simhei.ttf` → 默认字体回退。

## 失败模式

- `SimulatorWindow.OnRenderFrame` 仅在 `_smokeMode` 重抛异常，交互模式只记 `CoreLogger.Error`；画面空白优先查 `Output/<Config>/Log/Simulator/` 中的 `OnRenderFrame error`。
- `MockWindowHost` 必须替换生产 `DalamudWindowHost`，否则 `WindowSystem.Draw()` 在 Dalamud 进程外永久阻塞。
- 依赖本机 `$(DalamudDevPath)` 中的 dev DLL（含 `cimgui.dll`）与 `Output/<Config>/ACR/` 下的编译产物。
