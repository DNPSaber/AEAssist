# AEAssist.ACR.BardAI — 诗人包

产物 `Output/<配置>/ACR/BardAI/BardAI.dll`（`PackageId = "AEAssist.ACR.BardAI"`、`RotationId = "ai.bard"`，1–100 级 PvE）。采用零堆分配纯优先级架构（`PriorityChain` + `readonly ref struct BardContext`）：100 级走完整循环，1–99 级按有效等级自动切换等级同步回退链。总览见 [`bard-baseline`](../../docs/ai-acr/bard-baseline.md)。

## 直属类型

- `BardAiPackageEntry`：`IRoutinePackage` / `ICombatRoutinePackageHost` 入口，跨重建持有 `BardControl`。
- `BardAiRotationEntry`：唯一循环组合入口，每帧一次刷新时间轴投影与运行态、发布 6 项 `bard.*` 实时命名事实（含 `bard.coda_count`）、注册 `BardDebugPanel` 并驱动 GCD / oGCD 两条纯优先级链；按有效等级在 100 级链与 1–99 级回退链间路由。
- `BardAiSettings`：通过 `AcrStandardUiBuilder` 装配三大浮窗（Popup 1 图标/宏热键栏、Popup 2 无圆点胶囊开关栏、Popup 3 更新日志与分段设置），诗人自有浮层开关仅保留 `dot` 与 `hold_apex`，含 `opener`（`1g100`/`2g100`/`3g100`/`4g100`）开关/选项、对称变更键（含 `hold_apex.on`）及 `PresetHighEnd` / `PresetDungeon` 预设，并与 `loc/*.json` 键集严格对称（自动减伤、自动爆发药、自动打断、倒计时开怪与道中留爆发均由宿主框架统一管理，本包仅提供 `util.interrupt` 命令）。
- `BardAiCommands`：参数化/宏控制命令（`bard.cut_song` / `bard.set_song_mode` / `bard.set_song_durations` / `bard.hold_action` / `bard.use_buff` / `bard.set_burst_mode` / `bard.force_iron_jaws` / `bard.dump_apex` / `bard.pool_heartbreak` / `bard.set_opener` / `bard.suppress_burst` / `bard.suppress_dot` / `bard.set_dot_mode` / `bard.hold_apex` / `bard.emergency_ceasefire` / `bard.restore_defaults` / `bard.potion` 及兼容别名）与防御/辅助命令（`mit.party.*` / `util.cleanse.wardens_paean`（支持 `target`/`slot`）/ `util.anti_kb` / `util.interrupt`）。
- `BardActions`（`BardActions.cs`，含 `BardAction`、`BardActionTag`、`BardActionDef`）：位于本包内的动作目录、键反查与标签定义，含 100 级动作与 1–99 级低级替换形态（强力射击/直线射击/毒咬箭/风蚀箭/连珠箭/广域群射/失血箭）；无估值算术，仅群攻动作标为 `IsOffensiveAoe`。
- `AssemblyInfo.cs`：声明 `InternalsVisibleTo`，无顶层类型。

## 目录

| 目录 | 职责 |
|---|---|
| `Core/` | `BardControl`（开关、`BardDotMode`、`BardSongMode`、`BardBurstMode`、自定义战歌时长、单技能暂缓、起手/留绝峰/攒碎心覆盖、限时抑制与切歌/药水/强制续毒/泻绝峰请求窗口）、`BardRuntimeState`（战歌 43/43/34 与自定义周期切点、2s 爆发药防重交、死亡恢复爆发锁、轻量标量快照、`DecisionTraceRing`）、`BardTargetAnalyzer`（主目标、第二焦点 DoT 含双 Boss 免疫小怪干扰、5y 圆 / 12y 扇形群怪计数）、`BardContext`（`readonly ref struct` 栈上帧快照，时间轴视图复用 `AEAssist4.ACR.Common.AcrTimelineView`） |
| `Rules/` | 100 级：`BardGcdRules`（8 条自顶向下 GCD 静态规则）、`BardOgcdRules`（9 条自顶向下 oGCD 静态规则，含倒计时预喝药、停手期战歌保护、1G 压缩与 2 层诗心防九天溢出）；1–99 级：`BardLevelSyncGcdRules` / `BardLevelSyncOgcdRules`（按已解锁/已替换动作自动降级的等级同步回退链）；`BardDefensiveRules`（`SelectMitigation` 与光阴神多目标模式选择） |
| `Ui/` | `BardDebugPanel`（继承 `PriorityDebugPanelBase`，可在 ACR 总览内嵌展示或弹出独立浮窗，显示战歌进度、爆发/CD、灵魂之声/诗心/尾音、双目标 DoT 计时与近期决策轨迹） |
| `loc/` | 内嵌 `zh-CN.json` / `en.json`，两份键集合必须一致 |

## 约定

1. 包内不读文件、不读系统时钟、不在热路径分配托管内存。
2. 职业事实与 ID 唯一源在宿主 `src/AEAssist4.Jobs/Bard/`（`BardJobFacts` / `BardActionIds` / `BardActionTable` / `BardJobStatusIds`）；`BardActions` 位于本包内。
3. 控件与热键必须在两份 `loc/` 中成对存在。
4. 新增低级替换形态时，`BardActions` 的规范 ID 必须与宿主 `BardActionTable` 的升级链一致；100 级链路保持不读回退规则。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.BardAI -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor
```
