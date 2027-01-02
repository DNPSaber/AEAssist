# AEAssist4.Studio — 本地内容包、时间轴与副本流程可视化工作台

独立桌面 CLI 与本地回环 HTTP 工作台（`net10.0-windows`，`x64`，输出 `Output/Tools/Studio/`），根目录可通过 `open-studio.bat` 启动。引用 Core、`Contracts`、`DutyFlow`、`Mechanics`、`Scripting`、`ContentPacks`、`CombatReplay` 及 `AEAssist4.Analyzers`（编译期分析器）。

## 顶层类型与直属子目录

直属子目录：
- `StudioAssets/` — 内嵌前端。入口 `index.html` 通过浏览器原生 ES 模块加载 `studio-app.js`。流程、机制、回放、导轴和画布各自独立，`studio-*.js` 自动嵌入，无需打包。

直属 `.cs`：
- `Program` — CLI 参数解析（`--port`/`--packs-dir`/`--bundled-packs-dir`/`--workspace-dir`/`--project`/`--overrides-dir`/`--logs-dir`/`--cache-dir`/`--acr-dir`/`--user-acr-dir`/`--open-duty`/`--open-latest-replay`/`--lang` 等）与本地 HTTP 服务托管。
- `SharedAssemblyResolver` — 运行期共享程序集回退解析。
- `StudioOptions` / `StudioModels` / `StudioPathGuard` / `StudioStaticAssets` — 启动选项、API 数据模型、根内路径安全守卫与内嵌静态资产读取。
- `StudioWorkspace` / `StudioProjector` / `StudioServer` — 工作区管理、副本/流程/时间轴投影与 HTTP API 路由（含 `/api/flow/validate`、`/api/flow/save`）。
- `StudioCombatLogParser` / `StarterMitigationPlanGenerator` / `TargetResolverExtensions` — 战斗日志导入解析、初始减伤计划生成与目标解析扩展。
- `StudioServer.Replay` / `StudioReplayTape` — 已结束日志、脱敏夹具与 FFLogs 原始轨迹预览。
- `StudioServer.Timeline` / `StudioTimelineAnalyzer` / `StudioTimelineDraft` / `StudioDraftPhase` / `StudioDraftEvent` — 导入、分阶段、伤害归因和时间点编辑。
- `StudioTimelineComposer` / `StudioGeneratedPlan` / `StudioTimelineTools` — v4 副本轴、职业窗口偏移和独立校验器调用。HTTP 只收结构化编辑，职业模板和工具路径来自本机。

## 验证

```powershell
dotnet build tools/AEAssist4.Studio -c Release -p:Platform=x64
node --test tools/AEAssist4.Studio/studio-playback.test.mjs
```
