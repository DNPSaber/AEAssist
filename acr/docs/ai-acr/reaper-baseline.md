# 钐镰客 PvE ACR（7.58 国服）

`ReaperAI` 的循环键为 `AEAssist.ACR.ReaperAI::ai.rpr`，覆盖 1–100 级 PvE。策略包产物位于 `Output/<配置>/ACR/ReaperAI/`（`ReaperAI.dll`、`AEAssist4.ACR.Common.dll` 与 `timeline-api.json` / `timeline-api.md`）。

内置职业定义 `ReaperJobDefinition` 在时间轴 `jobGauge` 中暴露 5 个只读字段：`soul`（0..100）、`shroud`（0..100）、`voidShroud`（0..5）、`lemureShroud`（0..5）与 `enshroudedRemainingMs`（0..30000）。

## 输出与爆发逻辑

- **纯优先级调度与读条门控（`ReaperPolicy` + `ReaperContext` + `ReaperGcdRules` / `ReaperOgcdRules`）**：
  - 采用基于 `PriorityChain` 与栈上只读求值上下文（`ReaperGcdContext` / `ReaperOgcdContext`）的零分配纯优先级链；`ReaperPolicy` 维护跨帧时间轴与切片缓存并驱动 `ReaperGcdRules` / `ReaperOgcdRules` 求值。
  - 通过 `FrameQuery.CannotHardcast` 检查移动禁读条状态，在移动中保护倒计时预拉 `勾刃`、常规远程读条 `勾刃` 及非临期 `团契`（`Communio`），避免硬读条被打断。
- **死亡烙印维护（`Death's Design`，+10% 目标易伤）**：单体用 `死亡之影`、3+ 目标（或 2 目标爆发/顺劈窗口）用 `死亡之涡` 保持目标 10% 易伤（单次 30s、上限 60s）。缺失或剩余 `<= 4.5s` 时立即补齐；在 `神秘环`/时间轴爆发窗临近 `<= 4.5–5.0s`（剩余 `<= 20s`）或进入 `夜游魂衣` 前（剩余 `<= 12s`）提前续期至无浪费覆盖；`完人` 校验死亡烙印剩余须超过队列前瞻窗再出手防断档；停手（含 `WorldHints.NextDowntimeInMs`）与终战前若剩余时长足够覆盖不再重复补。
- **单体与 AoE 切换**：
  - 单体连击 `切割 -> 增盈切割 -> 地狱切割`；Lv94+ 围绕 `4+` 目标门槛切换 `旋转钐割 -> 噩梦钐割`（30 级以下 2 目标即可，Lv94+ 双目标连击段避免继续打 `噩梦钐割`）。
  - `灵魂切割` / `灵魂钐割`（30s 充能，Lv78+ 两层）：灵魂 `<= 50` 时防满层溢出并在 `神秘环` 前 15s 短暂蓄 1 层。
  - `暴食`（60s，Lv96+ 授予 2 层 `处刑人`）与 `隐匿挥割` / `绞决爪` / `缢杀爪` / `束缚挥割`（授予 `妖异之镰`）：严格打完 `绞决`/`缢杀`/`断首`（及其处刑人强化形态）后才切回常规战技，避免被其他战技或远程勾刃取消；当 `神秘环` 临近 `<= 10s` 且魂衣不足 `50` 时主动用 50 灵魂换 10 魂衣以保证双附体起手。
- **神秘环与双夜游魂衣（Lv80–100，`PartyBuffOverlapQuery` + `AcrTimelineView`）**：
  - `神秘环`（120s，全队 +3% 伤害；Lv88+ 授予 `祭祀环` 与 6s `死亡祭祀` 并累积 `死亡祭品`）优先级高于夜游魂内插槽能力技，开启前经 `PartyBuffOverlapQuery.HasOtherPartyMemberBuff` 检查避让同队其他钐镰客，并与 `AcrTimelineView` 允许爆发窗、停手约束及 `FrameMemo.GetRaidBuffRemainingMs` / `RaidBuffQuery.CycleMs` 对齐，消除团辅偏移。
  - 支持团辅前（含时间轴 `NextAllowedBurst <= 3.0s` 窗前）`<= 3.0s` 提前以 50 `魂衣` 进入第一次 `夜游魂衣`（高难开药时于 `<= 4.5s` 提前落药），并在神秘环前 `<= 22s` 蓄积魂衣；`祭牲` 仅在 `LemureShroud == 5` 尚未开始首轮收割时等待临近团辅，避免占用后续 4 个收割窗口导致 `夜游魂切割` 溢出；`死亡祭祀` 剩余 `<= 2.5s` 或已解锁 `大丰收`/`夜游魂衣预备` 时，`暴食` 与 `隐匿挥割` 统一让位给 `大丰收` + 第二次 `夜游魂衣` + `团契` + `完人`（Lv100，1300 威力）。
  - 保护机制：移动时保护最后 1 层 `夜游魂` 不被虚空/交错收割吞掉以留待 `团契`；`团契` 与 `完人` 优先于死亡烙印续期及下一次 `夜游魂衣`/`暴食`/`隐匿挥割`（远离近战或残血波次时 `完人` 不空等不可达的死亡烙印），防止顶掉 `完人预备`。
- **播魂种、收获月与四人本残血保护**：脱战 `ResolverLane.Pull` 自动瞬发 `播魂种`；`收获月`（800 威力瞬发，始终以 `Hostile` 键提交）在爆发期、双目标顺劈、停手/终战前或脱离近战范围时施放，更远处回落 `勾刃`；四人本非 Boss 残血波次（`dungeon-save-burst` 默认开启）自动保留 `神秘环`、`暴食`、`夜游魂衣`、`收获月` 与新补 `死亡烙印`，双充能灵魂技常驻留 1 层给 Boss，且全流程保持纯绿玩零 Hook。

## 减伤、控制面命令与设置

- **自动减伤（`ReaperMitigation` + 个人自保）**：响应宿主团伤请求时优先对 10 码内施法者施放 `牵制`（Lv98+ 持续 15s），目标已覆盖或不可达时在命中前 `5s` 内补 `神秘纹`（守护纹 10% 护盾，Lv84+ 破盾转全队 `活性纹`）。开启宿主自动减伤时，血量 `<= 65%` 且附近有敌人时使用 `浴血`。
- **标准化命名命令（含 `CommandSpec`）**：`mit.party.feint`、`mit.self.arcane_crest`、`util.true_north`、`util.anti_kb`。
- **UI 与设置（`ReaperSettings` + `ReaperDebugPanel`）**：`AcrStandardUiBuilder` 注册 `countdown-pull`（倒计时结束前 1.4s 预读 `勾刃`）、`auto-soulsow`（脱战自动 `播魂种`）、`potion`（爆发窗口力量药，经 `BurstPotionGuard` 校验 800ms 织入窗、2s 防重交与 >15s 余量）、`dungeon-save-burst`（四人本残血留爆发）、4 个控制面热键及 `preset.high_end` / `preset.dungeon` 双预设；独立 `ReaperDebugPanel` 实时展示灵魂/魂衣进度条、夜游魂/虚空魂、死亡烙印、神秘环、暴食与最近 24 条决策轨迹。

## 六场景与基准快照（`eval-acr v3`，Seeds 1,2,3）

- **Phase 3 栈上微前瞻与 Route A 接缝（`ReaperMicroRollout` / `ReaperMiniState` ≤ 64 B + `ReaperResidualOverride`）**：新增 `ReaperMiniState`（56 B）与 `ReaperMicroRollout`，修复 `LemureShroud == 1` 在 10s 长移动窗内死等 `Communio` 造成卡 GCD 问题，并接入 `ReaperResidualOverride`（34 GCD / 34 oGCD 特征、`Batch2OptimizationRegressionTests` 与 `0.00 B/frame`）。`eval-acr` 6 场景均值 **`465.93 rPPS`**（Phase 2 `465.49`）、`--suite stress` **`457.41 rPPS`**（Phase 2 `452.43`；`stress-long-move 428.87 -> 448.80`，CPM `24.5 -> 26.25`）、`audit-acr --grid --grid-suite all` **`23/23 PASS`**。
- 6 场景均值：`rPPS 465.49`（基线 `458.16`，`+7.33` / `+1.60%`）| 总贡献 `208819.9`（基线 `204297.2`，`+4522.7` / `+2.21%`）| 团辅占比 `29.50%`（`+1.14pp`）| 失败动作 `0`。
- M9S/M1S 含药对照（`JobSimDump`）：`rPPS 486.88`（基线 `485.01`，`+1.87`）| 总贡献 `274466.3`（基线 `273406.4`，`+1059.9`）| 团辅占比 `30.63%`（`+1.72pp`）| `完人` 爆发窗命中 `20% -> 100%` | `神秘环` 对齐 `40% -> 80%`。

| 场景 | 模式 | rPPS | 总贡献 | 团辅占比 | 失败动作 |
|---|---|---:|---:|---:|---:|
| `free-390` | reactive | `478.58` | `203989` | `30.8%` | `0` |
| `lindwurm` | timeline | `487.82` | `201818` | `32.6%` | `0` |
| `m1s` | timeline | `479.19` | `270186` | `30.6%` | `0` |
| `m2s`（双目标） | timeline | `287.81` | `172362` | `18.0%` | `0` |
| `m3s` | timeline | `478.80` | `328761` | `30.9%` | `0` |
| `aoe-3target` | reactive | `580.77` | `75804` | `34.0%` | `0` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.ReaperAI/AEAssist.ACR.ReaperAI.csproj -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.ReaperCombatRunTests -class AEAssist4.CombatRoutine.Tests.ReaperStrategyBenchmarkTests
```

动作 ID、等级特性、威力与状态 ID 核对自国服 7.58 客户端 EXD 数据。
