# ACR 半边

ACR 包半边仓库根，包含独立解决方案 `AEAssist.ACR.sln`、`Directory.Build.props`、`Directory.Build.targets`、文档（`docs/`）、数据（`config/`）与能力规格（`openspec/`）。配置为 `Debug` / `Release`，平台 `x64`。

**跨半依赖**：`acr/` 下全部 `.csproj` 通过 `<ProjectReference>` 引用宿主工程（生产 ACR 对宿主程序集 `AEAssist4.CombatRoutine.Contracts` / `AEAssist4.Jobs` 设 `Private=false`）。`AcrTests.csproj` 支持通过 `HostFixturesDir` 覆盖宿主战斗夹具目录；`GenerateTimelineApiDocs` 默认 `false`（见 `acr/Directory.Build.props`），传 `-p:GenerateTimelineApiDocs=true` 或运行 `Timeline.Validator export-api` 时为 23 个战斗职业包（不含 `BaseClassAI`）生成 `timeline-api.md` 与 `timeline-api.json`。

## 直属子目录与工程表

| 目录 | 职责 |
|---|---|
| `src/AEAssist.ACR.BardAI` | 1–100 级 PvE 诗人包（`BardAI.dll`）：100 级走完整 `PriorityChain`，1–99 级走等级同步回退链；含三大浮窗、`BardDebugPanel`、参数化时间轴命令与 6 项 `bard.*` 事实 |
| `src/AEAssist.ACR.MachinistAI` | 1–100 级 PvE 机工士包（`MachinistAI.dll`）：单体/AoE 循环、倒计时起手、减伤与目标评分 |
| `src/AEAssist.ACR.PictomancerAI` | 绘灵法师包（`PictomancerAI.dll`）：画作调度、循环与减伤 |
| `src/AEAssist.ACR.WhiteMageAI` | 1–100 级 PvE 白魔法师包（`WhiteMageAI.dll`）：治疗、驱散、团减与输出 |
| `src/AEAssist.ACR.WarriorAI` | 1–100 级 PvE 战士包（`WarriorAI.dll`）：单体/AoE、兽魂、仇恨、爆发与自保 |
| `src/AEAssist.ACR.PaladinAI` / `DarkKnightAI` / `GunbreakerAI` | 1–100 级 PvE 骑士/暗黑骑士/绝枪战士坦克包 |
| `src/AEAssist.ACR.ScholarAI` / `AstrologianAI` / `SageAI` | 1–100 级 PvE 学者/占星术士/贤者治疗包 |
| `src/AEAssist.ACR.DancerAI` / `BlackMageAI` / `SummonerAI` / `RedMageAI` | 1–100 级 PvE 舞者/黑魔法师/召唤师/赤魔法师包 |
| `src/AEAssist.ACR.MonkAI` / `DragoonAI` / `NinjaAI` / `SamuraiAI` / `ReaperAI` / `ViperAI` | 1–100 级 PvE 武僧/龙骑士/忍者/武士/钐镰客/蝰蛇剑士近战包 |
| `src/AEAssist.ACR.BlueMageAI` / `BeastmasterAI` | 限定职业包：青魔法师（1–80 级）与驯兽师（1–50 级） |
| `src/AEAssist.ACR.BaseClassAI` | 基础职业包（`BaseClassAI.dll`）：单包实现 9 个基础职业 1–30 级循环与常用职能热键，零特职包依赖、不生成时间轴 API 文档 |
| `src/AEAssist4.ACR.Common` | 生产包共享原语（随包发布）：纯值查询与守卫（`AcrTimelineView`/`RaidBuffQuery`/`TargetQuery`/`StatusQuery`/`ActionReadyQuery`/`PartyQuery`/`InterruptQuery`/`HealerStatusQuery`〔`NoHealStatus` 14 项〕/`HealerThreatQuery`/`EncounterCombatHintsQuery`/`DungeonTrashQuery`/`ChannelGuard`/`RoutineGuard`/`BurstPotionGuard`/`HardcastGuard`/`DamageDashRangeGuard`/`SettingQuery`/`MitigationTiming`〔接入 `ActionApplicationDelayCatalog` 622 技能〕/`TankMitigationPlanner`/`TankMitigationQuery`/`MeleeMitigationQuery`/`MeleePositionalQuery`/`RangedMitigationQuery`/`CasterMitigationQuery`/`TargetedMitigationHelper`/`PendingEffectQuery`）、零分配通道发布器（`AcrMobilityLeasePublisher`/`MeleePositionalPlanPublisher`）、爆发与缓存（`SelfBurstCadence`/`BurstWindowSnapshot`/`FrameMemo`/`GcdForecastMemo`/`GcdForecastFrame`/`TankDungeonEnmity`/`HealerPartySnapshot`/`AoeTargetingHelper`/`AcrResolverRouter`/`AcrCommonCommands`）、状态追踪（`MotionStateTracker`/`CastCancelTracker`/`MeleeEngagementTracker`/`TankHpToOneTracker`）、`Priority/`（`PriorityRule`/`PriorityPhase`/`DecisionTraceRing`）与 `Ui/`（`AcrStandardUiBuilder`/`PriorityDebugPanelBase`/`PriorityDebugSnapshot`/`AcrDebugMonitor`） |
| `test/AEAssist4.CombatRoutine.AcrTests` | 职业端到端场景、纯优先级规则、时间轴联动、生命周期与 UI 接线测试 |
| `test/AEAssist4.CombatRoutine.Benchmarks` | 每帧分配基准（40 档）与协作热路径耗时基准 |
| `tools/AEAssist4.Timeline.Validator` | 时间轴 JSON 生成、五级离线校验（L1–L5）、Studio 服务、`export-api`、`verify-acr`、`eval-bard`、`eval-acr`、`audit-acr`、`eval-worker` 与 `optimize-acr` |
| `docs/` | ACR 现行参考文档，入口 `docs/README.md`；策略优化手册 `docs/ai-acr/strategy-optimization-playbook.md`；错题集 `docs/ai-acr/acr-pitfalls.md` |
| `config/` | 职业能力档案（`job-profiles/*.json`）与离线时间轴作者资产（`timelines/`：`guides/`、`plans/`、`reports/`、`fights.*`、`tools/`、`_bmr_drafts/`）；运行时副本轴/职业轴位于 `data/packs/_official/duties/<dutyKey>/timeline/` |
| `openspec/` | ACR 能力规格 |

## 统一代码范式

输出使用 `TargetQuery.TryAttackTarget`，需要敌方目标的治疗、减伤等功能使用 `TryHostileTarget`。仅当自动动作的效果不依赖伤害时（如挑衅、治疗用途的魂灵风息），才可设置 `ActionIntent.AllowInvincibleTarget`。

全部 23 个战斗职业 ACR 包及外部模板 `templates/ExternalAcr/StarterAcr/` 采用分层模态路由范式（`<Job>Context.cs`/`<Job>GcdRules.cs`/`<Job>OgcdRules.cs`/`<Job>Policy.cs`/可选 `<Job>Tracker.cs` + `<Job>PackageEntry.cs`，`BardAI` 采用 `Core/`、`Rules/` 子目录组织）：规则层用 `PriorityPhase<TContext>` 与 `PriorityChain.EvaluatePhases` 组合分层路由，以 `static` 无捕获委托编写规则并以 `"<job>.<lane>.<rule>"` 写入 `AcrDebugMonitor<TMetrics>`；帧上下文用轻量帧核加按需 `readonly ref struct` 延迟求值，跨帧状态隔离在纯标量追踪器 `<Job>Tracker`；同帧高频查询与 GCD 前瞻复用 `FrameSliceMemo` 与 `GcdForecastMemo`，公共逻辑优先复用 `AEAssist4.ACR.Common` 原语。

## 引用与输出约定

- 全部 23 个战斗职业包与 `BaseClassAI` 对宿主 DLL 一律 `Private=false`；共享库 `AEAssist4.ACR.Common` 随入口包发布。
- 职业事实（动作表、公共动作目录如 `AEAssist4.Jobs.Machinist.MachinistActions`、量谱模型与上界、`IJobWorld`/`IJobClient`、`WORLD` 探针）位于宿主 `src/AEAssist4.Jobs/<Job>/`，入口包以 `Private=false` 引用 `AEAssist4.Jobs` 并直接取用 `JobCatalog` 与对应动作目录。
- 可执行工程（`Benchmarks`、`AcrTests`、`Timeline.Validator`）复制宿主运行时 DLL 至输出目录（`Private=true`）。
- 生产包输出落点：`Output/<配置>/ACR/<文件夹名>/<文件夹名>.dll`；工具输出在 `Output/Tools/`。
- UI 文案：各包 `loc/{zh-CN,en}.json` 须遵守 `docs/conventions/comments-and-i18n.md` 并通过 `node tools/check-ui-copy.mjs`。

## 验证

```powershell
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor
```

发布门禁清单见 `docs/combat-routine-release-baseline.md`。
