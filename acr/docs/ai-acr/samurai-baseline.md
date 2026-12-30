# 武士 PvE 基线（国服 7.58）

适用 1–100 级 PvE，按有效等级与游戏实时状态选招。循环键 `AEAssist.ACR.SamuraiAI::ai.sam`，策略包位于 `Output/<配置>/ACR/SamuraiAI/`（`SamuraiAI.dll`）。时间轴 `jobGauge` 导出 `kenki`（0–100）、`meditation`（0–3）、`sen`（0–7）与 `kaeshi`（0–4）四个字段。

## 输出与爆发逻辑

- **纯优先级调度与三闪循环（`SamuraiPolicy` + `SamuraiContext` + `SamuraiGcdRules` / `SamuraiOgcdRules` + `SamuraiMicroRollout`）**：
  - 采用基于 `PriorityChain`、栈上只读求值上下文（`SamuraiGcdContext` / `SamuraiOgcdContext`）与栈上微前瞻（`SamuraiMiniState` 60 B / `SamuraiMicroRollout`）的零分配纯优先级链；同时保留 `SamuraiResidualOverride` 离线注入接缝。
  - 单体连击以 `刃风` / `晓风`（Lv92）起手，按 `风月`（+13% 伤害）、`风花`（13% 加速）与缺闪顺序推进 `阵风 → 月光`（月闪）、`士风 → 花车`（花闪）与 `雪风`（雪闪）；3 闪齐备后打出 `纷乱雪月花` 或 `天道雪月花`（Lv100 明镜止水赋予 `天道`）并立即接续对应回返。
  - 3+ 目标切入 `风雅` / `风光`（Lv86）→ `满月` / `樱花` 循环，2 闪打 `天下五剑` / `天道五剑` 并接续对应回返；当目标位于 `3.1–5.0y` 且开启群攻时以 `风光 → 满月/樱花` 与 8y 五剑 / 6y 居合维持输出。
- **读条门控、有效射程与彼岸花 DoT**：
  - 读条可行性统一走 `SamuraiContext.CanStartHardcast(castMs)`：非 `ForecastUnconstrained` 且移动中、停手/`HoldCasts`/位置不安全/断条防抖（250ms 宽限）时不可读；已知 `WorldHints.MaxStationaryMs` 时按 450ms 滑步信用折算 `requiredStill = castMs - min(castMs, 450ms)` 并扣除单次起手等待 `max(0, GcdRemainingMs)`；未知纯驻留回退保守 `MaxCastTimeMs`（不含滑步信用）。
  - 有效射程与在途剑气：居合/回返居合 6y、`奥义斩浪`/回返斩浪/五剑 8y、`燕飞` 20y、`晓天` 受 `WorldHints` 安全门控与 `DamageDashMaxRangeYalms` 约束；`EffectiveKenki` 计入在途剑气消耗避免双算超发。
  - 1 闪 `彼岸花` 要求持有 `风月`、非明镜连击中、目标未进 `DotBlacklist` 且剩余战斗/停手/离场时长 `>= 24s`；残余 `<= 5s`（团辅末窗 `<= 8s`）刷新，双 Boss（如 `m2s`）支持对 6y 内副目标补挂 `彼岸花`。非首领/训练假人/玩家的小怪仅最大生命达到玩家最大生命 `trash-higanbana-hp-multiple` 倍（默认 5，范围 2–20）时放行，四人本残血波次与高难非首领低血量跳过。
- **爆发对齐、通道保护与资源倾泻**：
  - 爆发时钟由 `SelfBurstCadenceTracker` 与 `BurstWindowSnapshot` 驱动（`OwnBurstLeadDelayMs = 4.3s`，长停手错位或终战自动切 `0ms` 恢复）；全局停手与可攻击目标分离为 `GlobalDowntimeInMs` 以支持可转火小怪场景。
  - `意气冲天`（120s，+50 剑气）在剑气 `<= 50` 且非禁止爆发时开启，触发 `奥义斩浪` → `回返斩浪` 与 `残心`（Lv96，50 剑气）；`震天`/`九天` 为 `残心` 预留 50 剑气、为 `闪影`/`红莲`（Lv94 起 60s 复唱）预留 25 剑气，剑气 `>= 90` 或 `意气冲天` 前防溢出倾泻；存在团辅队友或时间轴爆发窗时保留奇数分钟 `明镜止水` 层数保障 2m 双 `天道雪月花`；`照破` 满 3 层剑压优先倾泻防溢出；终战/停手不足读条时以 `叶隐` 折算余闪。
  - `Gcd`、`Ogcd` 与 `SamuraiMitigation` 入口接入 `ChannelGuard` 保护手动「默想」（状态 `1231`）不被常规技能或自动减伤打断；`必杀剑·晓天` 受 `hold-gyoten-moving`（默认开）与 `WorldHints` 安全门控约束；爆发药经 `BurstPotionGuard` 对齐偶数分钟爆发窗。
- **v3 纯前瞻（`WithOutlook`）**：
  - `SamuraiPackageEntry` 声明 `.WithOutlook(policy.BuildOutlook)`，常规决策继续走标准 `Gcd:samurai-gcd` / `Ogcd:samurai-ogcd` `Resolve`（不声明 `WithCandidates`）。
  - `BuildOutlook` 为只读纯前瞻：在无引导、无读条、非离线残差激活且 `GcdRemainingMs <= 500` 时，按 `ForecastConstrained`（仅前瞻忽略实测移动）预报下一发对当前目标的硬读条（`midare-setsugekka` / `tendo-setsugekka` / `higanbana` / `ogi-namikiri`，`HorizonMs = 500`），不写任何状态或承诺。

## 防御、控制面、设置与私有实验

- **标准化命令（含 `CommandSpec`）**：`mit.party.feint`（牵制）、`mit.self.tengentsu`（天眼通 / 心眼）、`util.true_north`（真北）、`util.anti_kb`（亲疏自行）。
- **自动减伤（`SamuraiMitigation`）**：响应宿主团伤请求时对 10y 内施法者优先施放 `牵制`，否则在 4s 窗口内开启 `心眼`/`天眼通`；个人自保按血线（`<= 35%`）开启 `心眼`/`天眼通`（`浴血` 由宿主共通技能管理）。
- **面板控件、预设与调试面板（`SamuraiSettings` + `SamuraiDebugPanel`）**：
  - 自动真北由宿主共通动作 `CombatRoutineSettings.AutoTrueNorth` 总开关控制，本包声明 `ManagesAutoTrueNorth()` 保留规则优先级。
  - 公开开关：`potion`（默认关）、`countdown-pull`（默认关，倒计时 ≤ 500ms 燕飞开怪）、`dungeon-save-burst`（默认开）、`trash-higanbana-hp-multiple`（默认 5，范围 2–20）；私有开关：`hold-gyoten-moving`（默认开）。
  - 双预设：`preset.high_end` 与 `preset.dungeon`；独立调试面板 `sam.debug` 展示剑气/剑压、三闪、燕回返、风月/风花、明镜/意气冲天冷却与最近 24 条决策轨迹。
- **默认关闭私有实验（`SamuraiExperiments`）**：三项私有设置均默认 `false`、不进入公开 `ui.Controls` 浮层，证据缺失即回退原规则，各发布对应 `sam.experiment.*` 事实：
  - `experiment-kaeshi-reserve`：存在完整确定性移动段证据（`MovementPlan`、未过期、移动后射程内、不冲突爆发窗、有合法填充）时暂缓回返并延迟移动帧释放。
  - `experiment-meditate`：通过 `Always:samurai-idle-ogcd` 在已知无目标停手窗口且截止前至少 1 跳有效时自动引导「默想」（模拟器 `SamuraiGaugeModel.MeditateChannelStartEffect` 按 3s/跳、最多 5 跳建模，目标恢复或减伤需求自动退出，**手动默想永不被自动接管或取消**）。
  - `experiment-yaten`：门控级后跳实验（默认关闭）。

## 计分口径

乱雪月花、回返雪月花、奥义斩浪、回返斩浪及天道两种雪月花在模拟世界按「必暴（不保证直击）」计分；`SamuraiStrategyBenchmarkTests` 回归门禁对应 `free-390 >= 460`、`lindwurm >= 465`、`m1s >= 465`、`m2s >= 250`、`FailedActions == 0`。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.SamuraiAI/AEAssist.ACR.SamuraiAI.csproj -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.SamuraiCombatRunTests -class AEAssist4.CombatRoutine.Tests.SamuraiDisengageTests -class AEAssist4.CombatRoutine.Tests.SamuraiStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job sam --acr-dir Output/Release/ACR --schedules-dir test/AEAssist4.Simulation/Schedules --seeds 1,2,3
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll audit-acr --job sam --acr-dir Output/Release/ACR --grid --grid-suite all
```
