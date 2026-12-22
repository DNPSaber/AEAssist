# 钐镰客 PvE ACR（7.58 国服）

`ReaperAI` 的循环键为 `AEAssist.ACR.ReaperAI::ai.rpr`，覆盖 1–100 级 PvE。策略包产物位于 `Output/<配置>/ACR/ReaperAI/`（`ReaperAI.dll`、`AEAssist4.ACR.Common.dll` 与 `timeline-api.json` / `timeline-api.md`）。

内置职业定义 `ReaperJobDefinition` 在时间轴 `jobGauge` 中暴露 5 个只读字段：`soul`（0..100）、`shroud`（0..100）、`voidShroud`（0..5）、`lemureShroud`（0..5）与 `enshroudedRemainingMs`（0..30000）。

## 输出与爆发逻辑

- **纯优先级调度、相对爆发时钟与魂衣数学预算（`ReaperPolicy` + `ReaperBudget` + `ReaperContext` + `ReaperGcdRules` / `ReaperOgcdRules`）**：
  - 采用基于 `PriorityChain` 与栈上只读求值上下文（`ReaperGcdContext` / `ReaperOgcdContext`）的零分配纯优先级链；`ReaperPolicy` 维护跨帧时间轴、`ReaperTracker` 相对爆发锚点、`MotionStateTracker` 与切片缓存并驱动 `ReaperGcdRules` / `ReaperOgcdRules` 求值，同时保留 `ReaperMicroRollout`（`ReaperMiniState` 56 B ≤ 64 B）与 `ReaperResidualOverride` 接缝。
  - 通过 `FrameQuery.CannotHardcast` 检查移动禁读条状态，在移动中保护倒计时预拉 `勾刃`、常规远程读条 `勾刃` 及非临期 `团契`（`Communio`），避免硬读条被打断。
  - 新增零分配 `ReaperBudget` 魂衣数学预算引擎：结合相对爆发时钟、停手扣减、未来 `灵魂切割` 充能 / 常规连击产魂 / `暴食` 额外 +10 魂衣与爆发药冷却，在奇数分钟安全倾泻填充附体且绝不饿死 120s 双/三附体，同时保护即将转好的 60s `暴食` 不被 8.5s 附体拖歪。
- **死亡烙印维护（`Death's Design`，+10% 目标易伤）**：单体用 `死亡之影`、3+ 目标（或 2 目标爆发/顺劈窗口、脱离 3 码近战但在 5 码圆圈内）用 `死亡之涡` 保持目标 10% 易伤（单次 30s、上限 60s），并在双目标高威力顺劈前自动补齐副目标缺失的死亡烙印。常规续期阈值默认 `4.5s`（爆发期内自动收紧至 `2.6s` 避免 300 威力技能挤占团辅末拍，可在 `deaths-design-refresh-ms` 中按 `2.0s–8.0s` 调整）；在 `神秘环`/时间轴爆发窗临近 `<= 6.5s` 时按双/三附体目标提前垫至 `>= 24s / >= 30s`（进 `夜游魂衣` 前 `<= 12s` 提前补齐），杜绝长附体连段中途断档；`完人` 校验死亡烙印剩余须超过队列前瞻窗再出手防断档；停手（含 `WorldHints.NextDowntimeInMs`）与终战前按后续价值分级截断（无高价值后续 `< 6.0s`、有高价值后续 `< 3.5s`）不再浪费补烙印。
- **单体、AoE、中距机制兜底与智能身位切换（`ReaperPositional`）**：
  - 单体连击 `切割 -> 增盈切割 -> 地狱切割`；Lv94+ 围绕 `4+` 目标门槛切换 `旋转钐割 -> 噩梦钐割`（30 级以下 2 目标即可，Lv94+ 双目标近战连击段避免继续打 `噩梦钐割`；脱离 3 码近战但处于 5 码圆圈内时允许双目标 `旋转/噩梦钐割` 与 `灵魂钐割` 兜底）。
  - 无强化绞决/缢杀时按 `first-positional`（默认 `auto`）依据当前玩家相对目标扇区直接选侧或选背，减少无谓走位；搭配基于目标朝向与末段插槽（`GcdRemainingMs <= 950ms`）且含 `1500ms` 高延迟防抖与停手止损的自动真北（统一由宿主 `CombatRoutineSettings.AutoTrueNorth` 总开关控制，本包声明 `ManagesAutoTrueNorth()` 保留停手感知与规则优先级），站对身位或全向目标零浪费真北。
  - `灵魂切割` / `灵魂钐割`（30s 充能，Lv78+ 两层）：灵魂 `<= 50` 时防满层溢出并在下波爆发前 15s 短暂蓄 1 层（不饿死 50 魂衣门槛），终战最后 1 GCD 允许 520 威力 `灵魂切割` 覆盖 `切割`/`增盈切割`；支持 `opener-arcane-gcd`（`1g`/`2g`/`3g`）匹配不同团队团辅拍数。
  - `暴食`（60s，Lv96+ 授予 2 层 `处刑人`）与 `隐匿挥割` / `绞决爪` / `缢杀爪` / `束缚挥割`（授予 `妖异之镰`）：严格打完 `绞决`/`缢杀`/`断首`（及其处刑人强化形态）后才切回常规战技；在爆发前 `<= 20s` 且魂衣低于目标阈值（50/100）时主动补齐魂衣，爆发前 18s 富余灵魂蓄至 `>= 90` 进团辅；1–2 目标下仅在 `死亡祭祀 <= 2.5s` 时让位 `大丰收`（3+ 目标群攻下提前至 `<= 4.5s` 让位以最大化顺劈团辅覆盖）；被迫离开 3 码近战但在 8 码扇形内时，支持 `夜游魂钐割`、`束缚挥割` 与双目标/满灵魂 `暴食` 兜底不空转。
- **神秘环、双/三夜游魂衣与爆发药节奏（Lv80–100，`PartyBuffOverlapQuery` + `AcrTimelineView`）**：
  - `神秘环`（120s，全队 +3% 伤害；Lv88+ 授予 `祭祀环` 与 6s `死亡祭祀` 并累积 `死亡祭品`）优先级高于夜游魂内插槽能力技，开启前经 `PartyBuffOverlapQuery.HasOtherPartyMemberBuff` 检查避让同队其他钐镰客，并与 `AcrTimelineView` 允许爆发窗、停手约束及 `BurstAnchorTracker` 对齐。
  - 支持 `burst-mode`（`auto` / `double` / `triple` / `standard`）：默认 `auto` 配合 `0-6` 爆发药稳健保障 50 魂衣双附体（`<= 3.0s` 精准提前进第一附体以最大化 20s 团辅覆盖率，`祭牲` 在首拍前 `<= 4.5s` 临窗微等团辅而不占唯四单插窗，仅在 `死亡祭祀` 结束后执行 Order B 让位大丰收，终战 23s 内切回 Order A 省去完人后拖尾 GCD）；切换 `potion-cadence=2-8` 或 `burst-mode=triple` 时在时间轴允许窗内自动蓄满 100 魂衣升级三附体（`<= 4.0s` 提前进窗，优先在第一附体前的 2.5s 常规 GCD 织入 800ms 力量爆发药以吃满 30s 药效且不挤占附体内单插窗，遵循 Order B 顺序：`一附体 → 神秘环 → 大丰收 → 免费二附体 → 完人 → 三附体`）。
  - 保护机制：移动时保护最后 1 层 `夜游魂` 不被虚空/交错收割吞掉以留待 `团契`，但若移动中附体剩余仅 `<= 1.8s`（已无法读完 `团契`）则自动放行瞬发收割避免过期拿 0 威力；终战/停手 `< 1.4s` 不足完成 `团契` 读条时自动回退瞬发收割；持有 `祭牲预备`（`Oblatio`）且无 `完人预备` 时不提前团契吞掉 700 威力祭牲；非终战停手前 `< 8.5s` 严禁新开常规填充附体，终战 `>= 1.6s` 允许收尾附体打出收割 + 祭牲/团契；暴食冷却 `<= 14s` 且无灵魂切割补位时保护 50 灵魂避免暴食干等漂移。
- **播魂种、收获月、位移强化勾刃与四人本残血保护**：脱战 `ResolverLane.Pull` 自动瞬发 `播魂种`，倒计时预拉若玩家已提前挂好 `强化勾刃`（0s 瞬发）则自动收紧至 `<= 300ms` 并支持移动中拉怪；战斗中全图无可攻击目标（典型上天/转场停手）且静止、无 `夜游魂附体`/`处刑人`/`妖异之镰` 时自动 5s 读条 `播魂种` 白嫖 800 威力 `收获月`；脱离近战同时持有临期 `强化勾刃`（`<= 3s`）与 `收获月` 时先打瞬发 `强化勾刃` 吃 -5s 位移减 CD 再留 `收获月`；`收获月`（800 威力 + 10 灵魂瞬发，始终以 `Hostile` 键提交）按 `harvest-moon-mode` 施放：默认 `smart` 仅在双目标顺劈、停手/终战前或脱离近战范围时施放，不在爆发空档或爆发结束后提前消耗，保留给后续机制止损；可选 `burst-gap` 会在夜游魂附体核心窗口结束后或爆发结束后提前消耗，适合追求木桩峰值；四人本非 Boss 残血波次（`dungeon-save-burst` 默认开启）自动保留核心爆发并常驻留 1 层灵魂切割给 Boss，全流程保持纯绿玩零 Hook。

## 减伤、控制面命令与设置

- **自动减伤（`ReaperMitigation`）**：响应宿主团伤请求时优先对 10 码内施法者施放 `牵制`（Lv98+ 持续 15s），目标已覆盖或不可达时在命中前 `5s` 内补 `神秘纹`（守护纹 10% 护盾，Lv84+ 破盾转全队 `活性纹`）。`浴血` 由宿主共通技能统一管理。
- **标准化命名命令（含 `CommandSpec`）**：`mit.party.feint`、`mit.self.arcane_crest`、`util.true_north`、`util.anti_kb` 及显式位移命令 `util.hells_ingress`、`util.hells_egress`、`util.regress`（仅在玩家/时间轴显式触发且 `util.regress` 具备阈值状态时执行，绝不在常规循环中自动乱冲）。
- **UI 与设置（`ReaperSettings` + `ReaperDebugPanel`）**：`AcrStandardUiBuilder` 注册 4 个浮窗开关（`countdown-pull`、`auto-soulsow`、`potion`、`auto-enshroud`；道中留爆发收归宿主 `CombatRoutineSettings.DungeonSaveBurst`，自动真北收归宿主共通动作 `CombatRoutineSettings.AutoTrueNorth` 统一管理）、策略设置项（`burst-mode`、`potion-cadence`、`opener-arcane-gcd`、`first-positional`、`harvest-moon-mode`、`deaths-design-refresh-ms`）、4 个控制面热键及 `preset.high_end` / `preset.dungeon` 双预设；独立 `ReaperDebugPanel` 实时展示灵魂/魂衣进度条、夜游魂/虚空魂、死亡烙印、神秘环、暴食与最近 24 条决策轨迹。

## 六场景与基准快照（Release x64，`eval-acr` Seeds=`1,2,3` + `audit-acr --grid`）

- **本轮策略打磨（2026-12）**：
  - **错位爆发、暴食防漂移与药水窗口倾泻（`ReaperBudget` / `ReaperOgcdRules`）**：将 `shouldHoldGluttonyForBurst` 窗由 `4.5s` 收紧至 `3.0s` 防止 60s `暴食` 在奇数分钟被不必要推迟；`PreBurstEnshroudReady` 允许 `burstWaitMs >= 0` 并配合 `OgcdArcaneCircle` 在错位长停手归来且已备齐 50 魂衣/10s 烙印时优先走一附体再开 `神秘环`；`OgcdBloodStalk` 接入 `Medicated` 爆发药窗口主动倾泻并在距下波团辅 `> 3.5s` 时放行 `Soul >= 90` 防溢。
  - **停手死亡烙印修补、读条前瞻与脱离近战优化（`ReaperGcdRules` / `ReaperMicroRollout`）**：修复 `PickDeathsDesign` 与 `ShouldSkipDeathsDesignForEndWindow` 仅看 `FightRemainingMs` 导致停手前误补 `死亡之影` 的问题（统一以 `Math.Min(FightRemainingMs, DowntimeInMs)` 截断）；`canFinishCommunioCast` 补入 `GcdLeadMs + 1.35s` 防终战/停手卡断；持续移动切瞬发收割阈值由 `3.0s` 调优至 `1.6s`、持续脱离近战切 `勾刃` 阈值由 `2.5s` 收紧至 `1.5s`；双目标奇数分钟在 `暴食` 临近或 50 魂衣备齐且副目标缺烙印时自动补 `死亡之涡`。
- **`eval-acr` 默认 6 场景（Seeds=`1,2,3`）**：Mean rPPS **`471.27`**（vs 基线 `471.27`，`0.00%`）| Mean Contribution `211779.8` | Support Share `30.37%` | Failed `0`（`free-390 484.04`、`lindwurm 487.72`、`m1s 481.43`、`m2s 312.10`、`m3s 478.16`、`aoe-3target 584.15`）
- **`eval-acr --suite stress`（4 场景，Seeds=`1,2,3`）**：Mean rPPS **`458.65`**（vs 基线 `458.36`，**`+0.29` / `+0.06%`**）| Mean Contribution `139929.8`（`+74.5`）| Support Share `27.70%` | Failed `0`（`stress-long-move 449.05`、`stress-buff-drift 483.66`、`stress-add-execute 481.20` `+1.04`、`stress-melee-disengage 420.67`）
- **`audit-acr --grid`（`free-390`, `horizon=150s`, `beam=96`, `potion=true`）**：`acr_rpps=511.97`（vs Oracle `487.72`，`gap=-4.92%`）| **Grid `20/20 PASS`**（`minRpps=215.63`、`minUptime=100.0%`、`failedActions=0`）| 热路径零分配 `0.00 B/frame`（`ReaperMiniState` 56 B ≤ 64 B）。

| 场景 | 模式 | rPPS（无药） | 总贡献（无药） | 团辅占比 | GCD CPM | 失败动作 |
|---|---|---:|---:|---:|---:|---:|
| `free-390` | reactive | `484.04` | `206285` | `30.9%` | `26.5` | `0` |
| `lindwurm` | timeline | `487.72` | `201778` | `32.6%` | `26.8` | `0` |
| `m1s` | timeline | `481.43` | `271435` | `30.4%` | `26.5` | `0` |
| `m2s`（双目标） | timeline | `312.10` | `186613` | `20.2%` | `24.2` | `0` |
| `m3s` | timeline | `478.16` | `328326` | `31.1%` | `26.4` | `0` |
| `aoe-3target` | reactive | `584.15` | `76241` | `36.9%` | `26.0` | `0` |

### 历史参考（Phase 3 / `potion=true` 0-6）

- **Phase 3 栈上微前瞻与 Route A 接缝（`ReaperMicroRollout` / `ReaperMiniState` ≤ 64 B + `ReaperResidualOverride`）**：保留 `ReaperMiniState`（56 B）与 `ReaperMicroRollout`（长移动窗释放最后 1 层 `夜游魂`、脱离近战 `8y–15y` 护资源）及 `ReaperResidualOverride`（34 GCD / 34 oGCD 特征、`Batch2OptimizationRegressionTests` 与 `0.00 B/frame`）。
- 6 场景均值（开启 `potion=true` / `0-6`）：`rPPS 482.58` | 总贡献 `215864.4` | 失败动作 `0`。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.ReaperAI/AEAssist.ACR.ReaperAI.csproj -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.ReaperCombatRunTests -class AEAssist4.CombatRoutine.Tests.ReaperStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job rpr --configuration Release --workers 4
```

动作 ID、等级特性、威力与状态 ID 核对自国服 7.58 客户端 EXD 数据。
