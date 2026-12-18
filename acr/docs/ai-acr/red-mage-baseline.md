# 赤魔法师 PvE ACR

`RedMageAI` 的循环键为 `AEAssist.ACR.RedMageAI::ai.rdm`，按有效等级覆盖国服 7.58 版本 1–100 级，策略包位于 `Output/<配置>/ACR/RedMageAI/`（`RedMageAI.dll`）。「倒计时开怪」（`countdown-pull`）和「自定义起手」（`custom-opener`）默认启用。

- 无倒计时且双方均未进战时，选中敌人不会主动开怪。目标已进战时由常规循环跟进。
- 100 级同时开启 `countdown-pull`、`custom-opener`、爆发与 AoE 时，`RedMageOpener` 按至少 15 秒倒计时规划：剩余 15 秒使用「促进」，剩余 10 秒取消「促进」并保留「显贵冲击预备」，剩余约 4.5 秒预读「赤暴雷」。固定序列执行期间常规循环暂停补位，超出近战距离时跳过「交剑」，开启 `potion` 时可在「飞刺」后安全织入智力爆发药（关闭 `potion` 时序列保持完全不变），计划结束后恢复常规循环。
- 关闭 `custom-opener` 时按实际咏唱时间预读「赤暴风」，低等级按可用魔法降级。
- 核心循环围绕「连续咏唱」织入长读条魔法（激荡/赤火炎/赤飞石 -> 赤暴雷/赤暴风），保持黑白魔元差值小于 30 以避免失衡半减；三目标及以上切换「赤震雷/赤烈风 -> 冲击」群体循环。
- 爆发调度对齐 120 秒「鼓励」（7.58 自身魔法伤害提高 10%、队员伤害提高 5%）与 110 秒「魔元化」（3 档「魔法剑术」免魔元并延长近战连击射程至 25 米），同步打出 Lv92「荆棘环绕」、Lv100「光芒四射」、Lv96「显贵冲击」，并将「短兵相接」与「交剑」充能池对齐至爆发窗且防止满层溢出；「飞刺」（25s）与「六分反击」（35s）卡冷却施放。
- 魔元连击与收尾连击优先顺序为：`魔回刺 -> 魔交击斩 -> 魔连攻`（群体 3+ 目标为 `魔划圆斩·一段 -> 二段 -> 三段`）`-> 赤核爆/赤神圣`（优先补齐较低一侧魔元以必定触发赤火炎/赤飞石预备）`-> 焦热 -> 决断`。
- 启用宿主目标选择器（`RedMageTargeting`）后，副本战斗中按圆形 5m（冲击/散碎/赤核爆/赤神圣/焦热/显贵冲击/荆棘环绕/光芒四射）、圆形 6m（六分反击）、扇形 8m（魔划圆斩三连）及直线 25×4m（决断）计算预期总威力，计入 55% 副目标衰减与排除标记规则。
- `RedMageCommands` 注册标准命令 `mit.party.addle`（昏乱）、`mit.party.magick_barrier`（抗死）与 `util.anti_kb`（沉稳咏唱）；开启宿主「自动减伤」后，`RedMageMitigation` 优先对可达施法源施放「昏乱」，不可达或已有昏乱覆盖时按需切换团队「抗死」。
- **面板开关、位移控制与辅助治疗（`RedMageSettings`）**：
  - 浮层开关：`countdown-pull`（默认开启）、`custom-opener`（默认开启，100 级自定义倒计时起手）、`auto-corps`（默认开启，自动「短兵相接」）、`auto-engagement`（默认开启，自动「交剑」）、`auto-displacement`（默认关闭，自动「移转」）、`reserve-corps`（默认关闭，「短兵相接」保留 1 层充能）、`reserve-displacement`（默认关闭，「移转」与共充能的「交剑」保留 1 层充能）、`dungeon-save-burst`（默认开启，道中留爆发）、`potion`（默认关闭，双数分钟鼓励/魔元化/近战连爆发窗口经 `BurstPotionGuard.CanUse` 饮用智力爆发药）及辅助治疗开关 `heal`（默认关闭，开启后在战斗中非魔元连击且满足站桩或瞬发条件时，对自身或可达队友中血量最低且低于滑块 `heal-threshold`（默认 `40%`，范围 `1–100%`）者施放「赤治疗」）。
  - 私有防误位移开关 `hold-displacement-moving`（默认开启，不入浮层）：开启且处于移动状态时，常规循环与起手锁住带强制位移的「短兵相接」与「移转」，而原地能力技「交剑」仍照常释放。
  - 双模式预设：`preset.high_end`（开启 `countdown-pull`、`custom-opener` 与 `hold-displacement-moving`，关闭 `dungeon-save-burst` 与 `heal`）与 `preset.dungeon`（关闭 `countdown-pull`、`custom-opener` 与 `potion`，开启 `dungeon-save-burst` 与 `hold-displacement-moving`，关闭 `heal`），并在 4 人本残血收尾保留「鼓励」「魔元化」「荆棘环绕」「光芒四射」「促进」「即刻咏唱」与近战连击。
- 内置 `RedMageJobDefinition` 提供 `whiteMana`、`blackMana` 与 `manaStacks` 三个量谱字段与探针追踪，供时间轴条件与独立调试面板 `RedMageDebugPanel`（`rdm.debug`）读取。

## 策略机制与时间轴感知

- **纯优先级规则链与调试面板**：`RedMagePackageEntry` 注册 `ResolverLane.Always`、`ResolverLane.Gcd` 与 `ResolverLane.Ogcd`；`RedMagePolicy` 通过只读栈上下文 `RedMageContext` 驱动 `RedMageGcdRules`（13 条规则）与 `RedMageOgcdRules`（15 条规则）经 `PriorityChain` 零堆分配求值。`RedMageDebugPanel`（`rdm.debug`）基于 `AcrDebugMonitor<RedMageDebugMetrics>` 展示白/黑魔元、魔元层数、鼓励冷却与剩余时间、连续咏唱、魔法剑术层数及最近 24 条决策轨迹。
- **时间轴前瞻与团辅感知**：通过 `ICombatRoutinePackageHost` 接入 `ICombatTimeline`，使用 `AcrTimelineView` 按引用对比零分配刷新。遵守副本 `BurstWindows`；临近停手（`NextDowntimeInMs <= 10s`）不开启整轮爆发；临近终战（`FightRemainingMs <= 12s`）倾泻瞬发高威与未完连击。同步接入 `RaidBuffQuery.ActiveRemainingMs(..., excludePlayerSource: true)`，在队友高增伤团辅期间倾泻充能能力技，并在同队双赤魔场景避让队友「鼓励」；无倒计时起手开启 `potion` 时于首轮双插位先织入智力爆发药再接「魔元化」与「鼓励」（对齐 FFLogs GCD 2 药水并覆盖三段远程连与「荆棘环绕」/「光芒四射」）。
- **前瞻移动瞬发、位移安全门控与防卡顿**：`RedMageOgcdRules` 在 `AccelerationRule` 与 `SwiftcastRule` 中通过 `RedMagePolicy.PickGcd(..., forecast: true)` 与 `HasReadyInstantForMovement` 前瞻已有瞬发 GCD（连续咏唱、即刻、促进、显贵冲击、收尾连击、近战连击与进近战窗口），手持可用瞬发时不抢交「促进」「即刻咏唱」；站定施放「即刻咏唱」前前瞻确认下一发确需读条，同时解除「促进」临近满层防溢出被 12 秒短冷却长窗误锁的问题（站定持续战对常规读条强开「即刻咏唱」在 M2S 易引发 `GrandImpactReady` 过期，故保留原爆发/低级触发条件）。`CorpsACorpsRule`（及 `RedMageOpener`）与 `DisplacementRule` 分别检查 `WorldHints.IsDashSafe != false`、`WorldHints.IsBackdashSafe != false` 及 `WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement`，在机制禁位移或突进/后跳危险时阻断强制位移。近战与短程能力技统一经 `TargetQuery.CanReach` 校验原生可达性，设置读取统一走 `SettingQuery`。
- **零分配热路径与编译期检查**：`RedMagePolicy`、`RedMageGcdRules`、`RedMageOgcdRules`、`RedMageTargeting`、`RedMageMitigation` 与 `RedMageCommands` 热路径零堆分配；全包通过 `AEAS0001`、`AEAS0010`、`AEAS0011` 与 `CA2007` 编译期检查，中文文案与 `loc/zh-CN.json`、`loc/en.json` 完全对称。

## 模拟器无头基准快照（`seed=1`）

- **Phase 3 栈上微前瞻与 16 维 Route B（`RedMageMicroRollout` / `RedMageMiniState` ≤ 64 B + `RedMageTuning`）**：新增 `RedMageMiniState`（48 B）与 `RedMageMicroRollout`（双决断前多余魔元连击泄放 `CanSpendExtraMeleeBeforeBurst` 与停手/终战魔续斩裁决）及 16 维只读调参结构体 `RedMageTuning`；同时将 `MeleeEntry` 进近战前对 `GrandImpactReady` 的安全保护统一收紧为 `GrandImpactLeftMs <= 13_500`，消除长魔剑+终结连击期间显贵冲击过期（`Free390` `ExpiredProcs = 0`）。`eval-acr` 6 场景均值 **`384.74 rPPS`**（Phase 2 `384.56`，`contrib=172927.3`，`supp=28.71%`，`failed=0`）、`--suite stress` **`359.40 rPPS`**（Phase 2 `359.36`）、`audit-acr --grid --grid-suite all` **`23/23 PASS`**（`free-390` `390.46` vs Oracle `382.51`，`gap=-2.07%`）。

| Scenario | Mode | rPPS | SupportBuffShare | EmboldenCount | ExpiredProcs | Failed |
|---|---|---:|---:|---:|---:|---:|
| free-390 | reactive | `334.06` | `26.76%` | `4` | `0` | `0` |
| lindwurm | timeline | `347.94` | `29.53%` | `4` | `0` | `0` |
| m1s | timeline | `324.81` | `28.45%` | `5` | `0` | `0` |
| m2s | timeline | `281.23` | `17.32%` | `5` | `0` | `0` |
| m3s | timeline | `311.15` | `25.88%` | `5` | `0` | `0` |

> 已结合 `GrandImpact` 400 MP、自然回蓝 `200 MP/3s` 及自身「鼓励」（1239）1.10x 验证：`eval-acr --job rdm --seeds 1,2,3` 6 场景均值 `rPPS=384.69`（对比基线 `0.00`），`contrib=173003.1`（`+0.0` / `0.00%`），`supp=28.26%`（`+0.00pp`），`failed=0`，`M2S` 零过期 proc；无倒计时起手 `Pot1` 对齐至 GCD 2。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.RedMageAI/AEAssist.ACR.RedMageAI.csproj -c Debug -p:Platform=x64
dotnet build acr/src/AEAssist.ACR.RedMageAI/AEAssist.ACR.RedMageAI.csproj -c Release -p:Platform=x64
```
