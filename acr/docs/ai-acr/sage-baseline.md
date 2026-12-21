# 贤者 PvE 基线

适用 1–100 级 PvE，按客户端解锁与同步等级计算伤害与减伤收益。循环键 `AEAssist.ACR.SageAI::ai.sge`，策略包位于 `Output/<配置>/ACR/SageAI/`（`SageAI.dll`）。

## 模块分工

| 职责 | 实现 |
|---|---|
| 包入口与时间轴 | `SagePackageEntry` 实现 `ICombatRoutinePackageHost`，将宿主 `ICombatTimeline` 注入 `SagePolicy` 并在 `OnEnter` / `OnUpdate` 零分配刷新 `AcrTimelineView`；注册 8 条带 `CommandSpec` 的命名命令与 `SageDebugPanel`（`sge.debug`） |
| 规则调度 | `SagePolicy` 维护 `HealerPartySnapshot` 并构建单帧栈上下文 `SageContext`，通过 `PriorityChain` 调度 `SageGcdRules` 与 `SageOgcdRules` |
| 职业事实与模拟钩子 | 宿主 `AEAssist4.Jobs.Sage`（`SageActionTable`、`SageGaugeModel`、`SageSimulationHooks`、`SageJobWorld`）声明 7.58 国服 1–100 级动作/威力/DoT/状态、蛇胆（20 秒充能）/蛇刺/均衡与 4 项自定义时间轴字段，并结算均衡变招、蛇胆/蛇刺消耗、根素回复、拯救与活化 |
| 输出与时机 | `SageDamage` 以 `PriorityChain` + `readonly ref struct` 零分配求值：结合 `AcrTimelineView`（终战/停手/爆发窗/DoT 黑名单）、`RaidBuffQuery`（2m 团辅对齐，爆发药 `Medicated` 不再污染自身爆发节拍）、`DungeonTrashQuery`（4 人本非 Boss 小怪且开启 `dungeon-save-burst` 时对 `HP <= 25%` 跳过 DoT，残血收尾保留 `心神风息`/`魂灵风息`/DoT）、`TargetQuery.CanReach`、`发炎III` 精确充能回满计算（`nextBurst >= nextCharge + 30s`）与按层数动态缩放停手前倾泻窗、`心神风息` 解除时间轴奇数分钟硬封锁（60s CD 奇数分钟正常释放，仅在距下轮爆发 <= 10–25s 时短暂池化对齐 2m 团辅）、`魂灵风息` 120s 多目标爆发对齐（`NextBurst > 55s` 才错峰）、`均衡注药III` 3 目标 Boss/假人多目标维护（`3×900p > 均衡失衡 + 2×失衡II`，4 目标起切 `均衡失衡`，`3400ms + GcdLeadMs` 续跳与 15s/18s 回本线，团辅宽裕窗优先补断 DoT）、单目标站桩保留满层蛇刺供移动瞬发与多目标团辅池化 |
| 治疗、心关与减伤 | `SageHealing` 消费 `HealerPartySnapshot` 并接入 `HealerStatusQuery`：开启 `Eukrasia` 均衡状态时优先检查并施放 `EukrasianDiagnosis` 抢救 `WalkingDead`（先于常规紧急治疗与群奶），非紧急单/群盾前通过 `HasShieldBarrier(frame, ..., 2_500)` 门控防顶学者鼓舞与未到期均衡盾，未触发 `LivingDead` 期间暂缓核心单奶/死刑单保；分级处理紧急/群体/单体治疗、蛇胆 3 豆、2 豆 3 秒内临满防溢出（自然回蓝高蓝量保护）或 2 豆 5.5 秒临溢出且 `MP <= 90%` 优先 `灵橡清汁` 回蓝 + `根素` 充能（残血停手保留）、能力技织入窗自动 `心关` 挂给存活坦克，以及多段分摊/团伤机制回调 |
| 驱散 | 自动康复已收归宿主「共通技能 → 自动康复」统一管理（默认开启，H1 从上到下、H2 从下到上） |
| 玩家控制 | `SageSettings` 提供 `heal`（自动治疗）、`auto_kardia`（自动心关）、`potion`（双数分钟爆发意念药，默认关）与 `dungeon-save-burst`（道中留爆发，默认开）开关、4 组减伤热键及 `preset.high_end`（`heal=false, auto_kardia=true, dungeon-save-burst=false`）/ `preset.dungeon`（`heal=true, auto_kardia=true, dungeon-save-burst=true, potion=false`）双预设；全部设置通过 `SettingQuery.ReadBoolOrDefault` 零分配安全读取 |

- **决策优先级（`SagePolicy` / `SageGcdRules` / `SageOgcdRules`）**：紧急治疗能力技窗口让渡 → 紧急治疗 GCD（均衡激活时优先 `WalkingDead` 均衡诊断急救）→ 常规治疗 GCD（均衡盾受 `HasShieldBarrier` 非紧急盾门控）→ 输出 GCD（`eukrasian-dyskrasia-finish` → `eukrasian-dosis-finish` → `phlegma-burst-or-cap` → `pneuma-burst` → `eukrasia-aoe-dot` → `eukrasia-dot-primary` → `eukrasia-dot-secondary` → `toxikon-aoe-or-dump` → `dyskrasia-aoe` → `pneuma-filler` → `dosis-filler` → `toxikon-movement` → `eukrasia-movement-dot` → `dyskrasia-movement`）→ 空闲 oGCD（`AllowIdleOgcd`）；自动康复由宿主「共通技能 → 自动康复」统一调度；oGCD lane 优先紧急/常规治疗减伤、自动心关与低蓝（`MP < 900`）根素急救 → 输出能力技（经 `BurstPotionGuard` 对齐 2 分钟爆发窗的 `potion` → `心神风息`）→ 非紧急蛇胆防溢出与根素充能（`sge.ogcd.addersgall`）。
- **时间轴字段**：蛇胆/蛇刺/均衡在 `jobGauge` 中公开 `addersgall`（0–3）、`addersting`（0–3）、`eukrasia`（0–1）、`addersgallTimerMs`（0–20000，满蛇胆时为 0）。
- **控制命令**：`mit.party.kerachole`、`mit.party.holos`、`mit.party.panhaima`、`mit.party.philosophia`、`mit.ally.taurochole`、`mit.ally.haima`、`mit.ally.krasis`、`util.anti_kb`。

## Release 六场景回归汇总（Release x64 `eval-acr`，`seeds=1,2,3`）

- Default Mean `rPPS`：`264.21`（基线 `256.69`，**`+7.52` / `+2.93%`**）| Mean `Contribution`：`114647.0`（基线 `111693.5`，**`+2953.5` / `+2.64%`**）| `Support Share`：`24.70%`（基线 `25.33%`，`-0.63pp`；修复时间轴奇数分钟 `心神风息` 被拦截的 P0 缺陷后新增 3–4 发奇数分钟 `心神风息` 使总贡献分母大幅提升，绝对团辅内贡献同步高于基线）| `Failed`：`0`。
- Stress Mean `rPPS`：`239.46`（基线 `239.46`，`0.00`）| `Contribution`：`71812.8` | `Failed`：`0`。
- **`audit-acr --scenario free-390 --horizon-sec 150 --potion true --grid`**：`rPPS 255.47`、`m1s` `254.77`（`+5.70`）、`m2s` `265.65`（`+11.88`）、`aoe-3target` `387.50`（`+16.07`）、`GRID 20/20 PASS`（`minUptime 100.0%`，`Failed = 0`）。

| 场景 | 模式 | rPPS | Contribution | Support Share | GCD CPM | Failed |
|---|---|---:|---:|---:|---:|---:|
| `free-390` | reactive | `244.11` | `102628` | `26.8%` | `26.0` | `0` |
| `lindwurm` | timeline | `244.23` (base `237.12`) | `99627` | `26.6%` | `26.0` | `0` |
| `m1s` | timeline | `242.24` (base `235.61`) | `134718` | `25.5%` | `25.9` | `0` |
| `m2s` | timeline | `234.25` (base `226.95`) | `137849` | `19.3%` | `25.1` | `0` |
| `m3s` | timeline | `242.36` (base `235.56`) | `164152` | `25.1%` | `26.0` | `0` |
| `aoe-3target` | reactive | `378.09` (base `360.77`) | `48909` | `24.9%` | `30.0` | `0` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.SageAI/AEAssist.ACR.SageAI.csproj -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.SageCombatRunTests -class AEAssist4.CombatRoutine.Tests.SageStrategyBenchmarkTests
```

技能 ID、等级、咏唱/复唱、充能层数、射程与状态 ID 均核对自国服 7.58 Lumina 数据（`SGE.json`、`role-actions.json`、`statuses.json` 及 `Action` / `Trait` / `Status` 表）。
