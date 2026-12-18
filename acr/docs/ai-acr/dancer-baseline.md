# 舞者（7.58 国服）PvE 基线

适用 1–100 级 PvE，按客户端有效等级处理等级同步。循环键 `AEAssist.ACR.DancerAI::ai.dnc`，策略包位于 `Output/<配置>/ACR/DancerAI/`（`DancerAI.dll`），职业事实与动作目录集中在宿主 `AEAssist4.Jobs.Dancer`（`DancerJobFacts`、`DancerActions`）。采用基于 `PriorityChain`、栈上只读求值上下文（`DancerGcdContext`、`DancerOgcdContext`）与规则表（`DancerGcdRules`、`DancerOgcdRules`）的零分配纯优先级架构，由 `DancerPolicy` 统一驱动。

## 倒计时起手

- 舞者不注册脱战 `Pull` 队列。玩家与目标均未进战时，仅选中敌人不会起舞或开怪。
- 由 `DancerOpener` 声明宿主 plan 运行：倒计时约 16s 自动以闭式舞姿指定舞伴（近战 > 远敏 > 法系 > 防护），约 15s 预跳标准舞步并完成两步舞步，归零前（`<= 0.5s`）打出双色标准舞步结束开怪。
- 「倒计时双色标准舞步开怪」（`countdown-pull`）控制计划最后的开怪动作，不影响前面的选舞伴和预舞。剩余不足 4.5 秒时不再起标准舞步。当开启「爆发药」（`potion`）时，倒计时约 1.5s 经 `BurstPotionGuard` 自动预饮巧力之宝药并衔接双色标准舞步结束开怪。已进战直接进入常规循环。

## 核心循环（1–100 级）

| 等级 | 阶段变化 |
|---|---|
| 1–14 | 瀑泻 → 喷泉 (2) |
| 15–59 | 15 级标准舞步 + 风车；20 级逆瀑泻；25 级落刃雨；30 级扇舞·序；35/40/45 级升风车/坠喷泉/落血雨；50 级扇舞·破/前冲步；52 级治疗之华尔兹；56 级防守之桑巴 |
| 60–79 | 60 级闭式舞姿（舞伴）；62 级进攻之探戈；66 级扇舞·急；70 级技巧舞步；72 级百花争艳；76 级剑舞（50 伶俐） |
| 80–100 | 80 级即兴表演；82 级提拉纳（+50 伶俐）；86 级扇舞·终；88 级防守之桑巴 90s；90 级流星舞；92 级落幕舞；94 级动感舞者威力强化；96 级结束动作；100 级拂晓舞 |

- **起舞状态机**：`gauge.IsDancing` 为真时严格锁定舞步与结束动作——按 `DancerGauge.NextStepActionId`（`15999` 蔷薇曲脚步 / `16000` 小鸟交叠跳 / `16001` 绿叶小踢腿 / `16002` 金冠趾尖转）推进舞步，完成后施放双色标准舞步结束 / 四色技巧舞步结束，绝不在起舞中误插普通战技或进攻型能力技。
- **爆发窗口与资源调度**：
  - 70 级起进攻之探戈绑定技巧舞步结束的 20s 团辅窗；百花争艳卡 CD 对齐 2 分钟窗口。
  - 时间轴对齐：技巧舞步具备 `6.5s` 四步预跳提前量（`IsTimelineDanceHeld`），临近允许爆发窗 `<= 6.5s` 时提前起跳使技巧舞步结束精准落窗；标准舞步在释放前若已有落幕舞预备且未临近停手/终战，先泄落幕舞再起跳避免 540 威力覆盖；巧力药仅在技巧舞步前夕或主要爆发窗剩余 `>= 10s`（或终战 `<= 32s`）时饮用，避免浪费于爆发尾窗。
  - 爆发期内优先消耗 **拂晓舞**（Lv100，1000p）→ **提拉纳**（防 50 伶俐溢出：`Esprit <= 50` 才优先打提拉纳，否则先打剑舞/拂晓舞泄伶俐）→ **流星舞**（600p 必暴直）→ **结束动作**（Lv96，850p）→ **剑舞**（540p）→ **落幕舞**（Lv92，540p）。
  - 非爆发期将伶俐留至 `>= 80` 防溢出，幻扇蓄层至 4 层后优先倾泻扇舞·序/破（仅次于已持有的扇舞·急与临期扇舞·终）防止浪费 50% 幻扇概率，在技巧舞步/队友团辅窗集中泄扇舞·终 / 扇舞·急 / 扇舞·序/破。
  - 即兴表演引导期间通过 `ChannelGuard` 保护引导不被常规战技/能力技/打断技误中断，同时保留 `ImprovisedFinish` 在目标可攻击或临期时的优先收尾（含空闲窗口让位）。
- **AoE 与目标覆盖**：
  - 以自身为圆心 5 米内存在 `>= 2` 名可攻击敌人且开启「启用 AoE」时，填充切换为风车/落刃雨/升风车/落血雨与扇舞·破。
  - 宿主开启目标选择器时，`DancerTargeting` 按圆形（剑舞/拂晓舞/落幕舞/扇舞·急）、15 米扇形（扇舞·终）与 25×4 米直线（流星舞）评估期望总威力最高的敌对目标。

## 设置、命令、减伤、调试面板与时间轴联动

- **面板设置与调试视图（`DancerSettings` + `DancerDebugPanel`）**：
  - `countdown-pull`（倒计时双色标准舞步开怪，默认开启）
  - `auto-pre-dance`（脱战自动预跳标准舞步，默认关闭，不入浮层）
  - `auto-partner`（自动闭式舞姿，默认开启，按近战 > 远敏 > 法系 > 防护自动指定舞伴）
  - `auto-improvisation`（自动即兴表演，默认开启：非爆发双插填充窗自动开启即兴表演并立刻转为即兴表演结束套盾；停手空窗自动引导并在临期或恢复可攻击时结束）
  - `potion`（双数分钟爆发使用巧力药，默认关闭，入 `controls` 浮层：在技巧舞步前夕或爆发窗口内经 `BurstPotionGuard` 对首领/木桩自动饮用巧力之宝药）
  - `auto-interrupt`（自动打断，默认开启：非起舞且非即兴引导期间自动使用伤头打断 25m 内可打断敌对读条）
  - `dungeon-save-burst`（副本道中保留爆发，默认开启：四人本小怪残血收尾及无轴四人本 Boss `<= 5%` 血量时保留技巧舞步、标准舞步、进攻之探戈、百花争艳与即兴表演）
  - **模式预设与调试面板**：提供 `preset.high_end`（高难预设：开启倒计时开怪，关闭脱战预跳 `auto-pre-dance` 与道中留爆发）与 `preset.dungeon`（四人本预设：开启 `auto-pre-dance` 与道中留爆发，关闭 `potion`）；独立调试面板 `dnc.debug`（`DancerDebugPanel`）展示伶俐与幻扇进度条、标准/技巧舞步与进攻之探戈状态、舞伴及近期 24 条决策轨迹。
- **标准化控制面命令（`DancerCommands`）**：
  - `mit.party.shield_samba`（防守之桑巴）
  - `mit.party.improvisation`（即兴表演 / 即兴表演结束）
  - `mit.party.curing_waltz`（治疗之华尔兹）
  - `util.anti_kb`（亲疏自行）
  - `util.interrupt`（伤头打断）
- **自动减伤（`DancerMitigation`）**：先以 `ChannelGuard.IsChanneling(frame, ChannelGuard.DancerImprovisationStatus)` 守卫即兴表演引导状态（引导期间且非起舞时仅允许收尾 `即兴表演结束`，阻止其他减伤打断引导）；识别团伤时优先检查远敏互斥减伤（策动/行吟/防守之桑巴）避免顶掉，可用时施放防守之桑巴；若桑巴冷却且无远敏团减覆盖则补即兴表演并在下一窗口转即兴表演结束，或在临近命中且小队掉血时补治疗之华尔兹。
- **时间轴与团辅感知**：通过 `AcrTimelineView` 消费 `BurstWindows`、停手窗口（`NextDowntimeInMs`，无轴时回退消费 `WorldHints.NextDowntimeInMs`）与终战倾泻（`FightRemainingMs <= 12s`），并结合 `RaidBuffQuery` 感知队友高增伤团辅。内置 `DancerJobDefinition` 对外提供 `esprit`、`feathers`、`completedSteps`、`isDancing`、`nextStepActionId` 五项时间轴与调试字段。

## Phase 4 微前瞻与 16 维 Route B 快照

- **架构改进（`DancerMiniState` 48 B + `DancerMicroRollout` + `DancerTuning` 16 维）**：修复 `BestPartner` 在模拟器缺省队员字段时未回退 `FrameQuery.TryPartyEntity` 导致未挂舞伴的问题；按无卡 GCD 顺序对齐大舞/探戈/闭式舞姿，收紧 `PreTechEspritHoldMs = 30000ms` 伶俐蓄能与 `FinishingMove`/`Flourish`/`LastDance` 爆发对齐，并补齐终战 `<= 6*GcdMs` 微前瞻收尾（`Phase4OptimizationRegressionTests` 与 `0.00 B/frame`）。
- **基准读数**：`eval-acr` 6 场景均值 **`308.40 -> 309.84 rPPS`**（`m2s` `277.10 -> 278.84`，`failed=0`）、`--suite stress` **`270.86 -> 272.12 rPPS`**（`add-execute` `281.22 -> 286.52`）、`audit-acr --grid --grid-suite all` **`23/23 PASS`**。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.DancerAI/AEAssist.ACR.DancerAI.csproj -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.DancerCombatRunTests -class AEAssist4.CombatRoutine.Tests.DancerStrategyBenchmarkTests
```
