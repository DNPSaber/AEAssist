# AEAssist4 ImGui UI 自动化测试与针对性截图流水线

基于 `AEAssist4.Simulator`（OpenTK + OpenGL 3.3 Core）构建的无侵入、零生产开销 Playwright 风格 ImGui 自动化测试体系。全流程通过离屏 RGBA8 帧缓冲（FBO）渲染与 `ImGuiIO` 合成输入驱动真实交互，对每个宿主模块与 ACR 三大浮窗输出针对性裁剪截图、自动化布局审计、像素级校验与 HTML 视觉报告。

## 核心架构

1. **零开销语义探针（`AEAssist4.ImGuiEx/Automation/`）**
   - `UiAutomationProbe.Enabled` 默认 `false`（生产环境与基准测试下仅为一次静态布尔分支，零堆分配）。
   - `AEAssist4.ImGuiEx` 全控件、容器及 `HotkeyIconSkin` / `AcrComponentRenderer` / `RotationOverlayRenderer` 自动上报角色、可见标签、ID、屏幕矩形、裁切范围与选中/值状态。
2. **OpenGL 离屏 FBO 与 `ImGuiP` 窗口内省（`test/AEAssist4.Simulator/Automation/`）**
   - 默认不可见窗口 + `1440x900` 固定离屏 FBO，不依赖物理桌面 DPI 或鼠标光标。
   - `ImGuiWindowInspector` 通过 `ImGuiP` 读取真实窗口位置、尺寸、滚动与 Z 序，支持精确单窗裁剪与组合工作区截图（`GL.ReadPixels` + `PackAlignment=1`）。
3. **Playwright 风格驱动与纯托管布局审计**
   - `UiLocator` 支持链式按窗口、角色、标签、`##id` 查找，自动滚入滚动区视口，通过 `SyntheticInputDriver` 分帧注入真实鼠标移动/点击/右键、`Ctrl+Click` 滑杆直输与 `Combo` 弹出项选择。
   - `UiLayoutAuditor` 自动检测五类排版缺陷：`WindowOutOfViewport`、`ZeroSizeWidget`、`HorizontalOverflow`、`SiblingOverlap`、`UnresolvedLocKey`。

## 快速运行

```powershell
# 全量构建并运行中文（zh-CN）全套件 + 标注框副本 + 生成 HTML 报告
powershell -NoProfile -ExecutionPolicy Bypass -File tools/ui-test/run-ui-tests.ps1 -Annotate

# 仅运行特定套件或切换英文（en）
powershell -NoProfile -ExecutionPolicy Bypass -File tools/ui-test/run-ui-tests.ps1 -Suite bard -Lang en -NoBuild

# 有头实时预览窗口
powershell -NoProfile -ExecutionPolicy Bypass -File tools/ui-test/run-ui-tests.ps1 -Headed -NoBuild
```

## CLI 参数说明（`AEAssist4.Simulator.dll --ui-test`）

| 参数 | 默认值 | 说明 |
|---|---|---|
| `--suite=<all\|host\|combat\|bard\|tank>` | `all` | 选择运行的自动化套件 |
| `--lang=<zh-CN\|en>` | `zh-CN` | 测试界面本地化语言 |
| `--out=<dir>` | `artifacts/ui-tests/latest` | 报告、截图与临时配置输出目录 |
| `--viewport=<WxH>` | `1440x900` | 离屏 FBO 分辨率（`800x600..3840x2160`） |
| `--headed` | 关 | 同步打开 OpenTK 窗口实时回放渲染帧 |
| `--annotate` | 关 | 在 `screenshots/annotated/` 下额外生成控件包围盒标注图 |
| `--baseline=<dir>` | 无 | 启用基准图逐像素视觉回归对比（差异高亮落盘至 `diff/`） |
| `--update-baselines` | 关 | 使用本次运行截图更新 `--baseline` 目录中的基准 PNG |

## 产出物

- `report.html`：包含汇总指标、步骤断言状态、布局审计列表与可点击缩放的针对性截图画廊。
- `report.json`：机器可读的完整结构化结果，便于 CI 门禁消费。
- `screenshots/*.png`：各模块与弹窗的紧致裁剪截图及联合工作区全图。
