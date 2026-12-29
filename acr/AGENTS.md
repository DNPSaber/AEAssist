# ACR 半边

ACR 包半边仓库根，包含独立解决方案 `AEAssist.ACR.sln`、`Directory.Build.props`、文档（`docs/`）、数据（`config/`）与能力规格（`openspec/`）。配置为 `Debug` / `Release`，平台 `x64`。

**跨半依赖**：`acr/` 下全部 `.csproj` 无条件通过 `<ProjectReference>` 引用宿主工程（生产 ACR 对宿主程序集 `AEAssist4.CombatRoutine.Contracts` / `AEAssist4.Jobs` 设 `Private=false`）。`AcrTests.csproj` 支持通过 `HostFixturesDir` 覆盖宿主战斗夹具目录；23 个生产 ACR 工程均启用 `GenerateTimelineApiDocs=true`，编译期自动在包输出目录生成 `timeline-api.md` 与 `timeline-api.json`。

## 目录表

| 目录 | 职责 |
|---|---|
| `src/AEAssist.ACR.BardAI` | 1–100 级 PvE 诗人包（`BardAI.dll`）：100 级走完整 `PriorityChain` 优先级循环，1–99 级走等级同步回退链；含三大浮窗、`BardDebugPanel`、参数化时间轴命令与 6 项 `bard.*` 实时事实 |
| `src/AEAssist.ACR.MachinistAI` | 1–100 级 PvE 机工士包（`MachinistAI.dll`）：单体与 AoE 循环、倒计时起手、减伤与目标评分 |
| `src/AEAssist.ACR.PictomancerAI` | 绘灵法师包（`PictomancerAI.dll`）：画作调度、循环与减伤 |
| `src/AEAssist.ACR.WhiteMageAI` | 1–100 级 PvE 白魔法师包（`WhiteMageAI.dll`）：治疗、驱散、团减与输出 |
| `src/AEAssist.ACR.WarriorAI` | 1–100 级 PvE 战士包（`WarriorAI.dll`）：单体、AoE、兽魂、仇恨、爆发与自保 |
| `src/AEAssist.ACR.PaladinAI` / `DarkKnightAI` / `GunbreakerAI` | 1–100 级 PvE 骑士/暗黑骑士/绝枪战士坦克包 |
| `src/AEAssist.ACR.ScholarAI` / `AstrologianAI` / `SageAI` | 1–100 级 PvE 学者/占星术士/贤者治疗包 |
| `src/AEAssist.ACR.DancerAI` / `BlackMageAI` / `SummonerAI` / `RedMageAI` | 1–100 级 PvE 舞者/黑魔法师/召唤师/赤魔法师包 |
| `src/AEAssist.ACR.MonkAI` / `DragoonAI` / `NinjaAI` / `SamuraiAI` / `ReaperAI` / `ViperAI` | 1–100 级 PvE 武僧/龙骑士/忍者/武士/钐镰客/蝰蛇剑士近战包 |
| `src/AEAssist.ACR.BlueMageAI` / `BeastmasterAI` | 限定职业策略包：青魔法师（1–80 级）与驯兽师（1–50 级） |
| `src/AEAssist.ACR.BaseClassAI` | 独立基础职业包（`BaseClassAI.dll`）：在一个包内独立实现九个基础职业 1–30 级循环与常用职能热键，零特职包依赖、不生成时间轴 API 文档 |
| `src/AEAssist4.ACR.Common` | 生产包共享原语：纯值查询与守卫（`AcrTimelineView` / `RaidBuffQuery` / `TargetQuery` / `ActionReadyQuery` / `PartyQuery` / `InterruptQuery` / `HealerStatusQuery`〔`NoHealStatus` **14** 项、康复去重、宣告死亡 `1769`〕 / `HealerThreatQuery` / `EncounterCombatHintsQuery` / `DungeonTrashQuery` / `ChannelGuard` / `RoutineGuard` / `SettingQuery` / `MitigationTiming`〔接入 `ActionApplicationDelayCatalog` 622 技能延迟〕 / `TankMitigationPlanner` / `TankMitigationQuery` / `MeleeMitigationQuery` / `MeleePositionalQuery`〔4 步 `MeleePositionalPlan` 前瞻、消费 `WorldHints.MeleePositional` 的 `TryGetRecommendedSide` 安全重排与 `ShouldWeaveTrueNorth` 指令仲裁〕/ `RangedMitigationQuery` / `CasterMitigationQuery` / `PendingEffectQuery`）、零分配通道发布器（`AcrMobilityLeasePublisher`、`MeleePositionalPlanPublisher`〔延迟解析 `IMeleePositionalPlanChannel` 零分配发布 4 步近战身位计划并安全空降级〕）、自身爆发节奏与统一爆发快照（`SelfBurstCadenceTracker` / `SelfBurstCadenceSnapshot`、`BurstWindowSnapshot` / `BurstWindowOptions` / `BurstSource` / `TimelineBurstState`）、单帧缓存与公共调度（`FrameSliceMemo` / `FrameMemo` / `GcdForecastMemo` / `GcdEvalMode` / `TankDungeonEnmity` / `TankEnmitySpec` / `HealerPartySnapshot` / `HealerAlly` / `AoeTargetingHelper`（含 `TryResolveAdvice`）/ `AcrResolverRouter` / `AcrCommonCommands`）、状态追踪（`MotionStateTracker` / `TankHpToOneTracker`）、`Priority/`（`PriorityRule` / `PriorityPhase` / `PriorityChain` / `DecisionTraceRing`）与 `Ui/`（`AcrStandardUiBuilder` / `PriorityDebugPanelBase` / `PriorityDebugSnapshot` / `AcrDebugMonitor`），随包发布 |
| `test/AEAssist4.CombatRoutine.AcrTests` | 职业端到端场景、纯优先级规则、时间轴联动、生命周期与 UI 接线测试 |
| `test/AEAssist4.CombatRoutine.Benchmarks` | 每帧分配基准（40 档，覆盖全部 23 个职业决策热路径与 17 档公共调度/高密度场景） |
| `tools/AEAssist4.Timeline.Validator` | 时间轴 JSON 生成、五级离线校验（L1–L5）、Studio 编辑器、`export-api`、`verify-acr`、`eval-bard`、`eval-acr`、`audit-acr`（含 19 格 `--grid`）、`eval-worker` 与 `optimize-acr` |
| `docs/` | ACR 现行参考文档，入口 `docs/README.md`；策略优化手册 `docs/ai-acr/strategy-optimization-playbook.md`；跨职业错题集与巡检清单 `docs/ai-acr/acr-pitfalls.md` |
| `config/` | 职业能力档案（`job-profiles/*.json`）；离线时间轴作者资产（`timelines/`：`guides/`、`plans/`、`reports/`、`fights.*`、`tools/` 与独立隔离的 `_bmr_drafts/` **160** 份 BMR StateMachine 草稿 / 96 副本 / 1,724 事件 / 82 窗口，L1+L2 通过）；运行时副本轴/职业轴已迁入 `data/packs/_official/duties/<dutyKey>/timeline/`，见 `config/README.md` 与 `config/timelines/BASELINE-README.md` |
| `openspec/` | ACR 能力规格 |

## 统一代码范式

输出使用 `TargetQuery.TryAttackTarget`，需要敌方目标的治疗、减伤等功能使用 `TryHostileTarget`。仅当自动动作的效果不依赖伤害时（如挑衅、治疗用途的魂灵风息），才可设置 `ActionIntent.AllowInvincibleTarget`。

全仓 23 个生产 ACR 包（以及外部模板 `templates/ExternalAcr/StarterAcr/`）统一采用分层模态路由范式（`<Job>Context.cs` / `<Job>GcdRules.cs` / `<Job>OgcdRules.cs` / `<Job>Policy.cs` / 可选 `<Job>Tracker.cs` + `<Job>PackageEntry.cs`，`BardAI` 兼容保留 `Core/`、`Rules/` 子目录命名）：规则层使用 `PriorityPhase<TContext>` 与 `PriorityChain.EvaluatePhases` 组合分层模态路由，以 `static` 无捕获委托编写规则并以 `"<job>.<lane>.<rule>"` 写入 `AcrDebugMonitor<TMetrics>`（内置 `DecisionTraceRing`）；帧上下文采用轻量帧核加按需 `readonly ref struct` 延迟求值，跨帧状态隔离在纯标量追踪器 `<Job>Tracker`（观测与纯函数前瞻分离）；同帧高频查询与 GCD 前瞻分别复用 `FrameSliceMemo` 与 `GcdForecastMemo`（`GcdEvalMode`），公共逻辑优先组合 `AEAssist4.ACR.Common` 原语（`SelfBurstCadenceTracker`、`BurstWindowSnapshot`、`TankDungeonEnmity`、`HealerPartySnapshot`、`MeleePositionalQuery`、`AoeTargetingHelper`、`AcrResolverRouter`、`AcrCommonCommands`、`AcrStandardUiBuilder`）。

## 引用与输出约定

- 23 个入口包（含四大旧包、坦克/治疗/远敏/法系/近战全职业及青魔/驯兽师）对宿主 DLL 一律 `Private=false`；共享库 `AEAssist4.ACR.Common` 随入口包发布。
- 职业事实（动作表、公共动作目录如 `MachinistActions`、量谱模型与钳位上界、`IJobWorld` / `IJobClient`、`WORLD` 探针）不在本半边：它们是与 ACR 无关的静态客观事实，位于宿主 `src/AEAssist4.Jobs/<Job>/`（其中 `MachinistActions` 已迁入 `AEAssist4.Jobs.Machinist`），入口包只 `Private=false` 引用 `AEAssist4.Jobs` 并直接取用 `JobCatalog` 与对应动作目录。
- 可执行工程（`Benchmarks`、`AcrTests`、`Timeline.Validator`）复制宿主运行时 DLL 至输出目录（`Private=true`）。
- 生产包输出落点：`Output/<配置>/ACR/<文件夹名>/<文件夹名>.dll`；工具输出在 `Output/Tools/`。
- UI 文案：各包 `loc/{zh-CN,en}.json` 须遵守 `docs/conventions/comments-and-i18n.md`「UI 文案写作规范」并通过 `node tools/check-ui-copy.mjs`。

## 验证

```powershell
dotnet build acr/AEAssist.ACR.sln -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor
```

完整发布门禁清单见 `docs/combat-routine-release-baseline.md`。
