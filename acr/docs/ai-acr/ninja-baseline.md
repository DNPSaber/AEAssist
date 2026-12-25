# 忍者 PvE 循环（7.58 国服）

适用 1–100 级国服 PvE，按有效等级和游戏就绪状态选招。循环键 `AEAssist.ACR.NinjaAI::ai.nin`，策略包位于 `Output/<配置>/ACR/NinjaAI/`（`NinjaAI.dll`）。忍气与风缠在时间轴 `jobGauge` 中分别使用 `ninki`（0–100）与 `kazematoi`（0–5）字段。

## 输出与爆发逻辑

- **纯优先级调度、栈上微前瞻与 Route A 接缝（`NinjaPolicy` + `NinjaContext` + `NinjaGcdRules` / `NinjaOgcdRules` + `NinjaMicroRollout` + `NinjaResidualOverride`）**：
  - 采用基于 `PriorityChain`、栈上只读求值上下文（`NinjaGcdContext` / `NinjaOgcdContext`）与紧凑值类型微前瞻（`NinjaMiniState` / `NinjaMicroRollout`）的零分配纯优先级链；`NinjaPolicy` 追踪结印意图与倒计时状态并驱动 `NinjaGcdRules` / `NinjaOgcdRules` 求值。
  - `BurstHoldArriveThresholdMs` 收敛至 `600ms` 消除团辅抢跑，开战持水遁且爆发药就绪前优先抢插 `Potion -> Dokumori -> Bunshin`；引入 `WaitForKunaiHead` 守卫（受 `!HoldBurstForRaid` 约束）避免 `介毒之术` 刚落时抢打非溢层 `雷遁之术` 延后 `百雷铳`/`生杀予夺`，在有时间轴终战窗口时向 1m/2m `百雷铳` 池化双层结印，开场后若 `分身之术` 就绪则由 `OgcdPreDokumoriNinki` 让位分身、爆发期优先在 `Ninki <= 50` 且有富余织入/下 GCD 仍在爆发窗内先交 `命水` 增幅 `是生灭法`；3 目标且已挂 `土遁之术` 时天地人切换 `风魔手里剑(地) → 火遁之术 → 水遁之术` 避免重复落土遁，并融合 `frame.WorldHints.NextDowntimeInMs` 感知停手倒计时；近战拉远（8y–15y）时优先消耗 `Raiton`/`Raiju`/`Phantom Kamaitachi` 并收紧单目标远距蛙（仅 `EffectiveNinki >= 90`/防溢出/终战停手倾泻）；`NinjaResidualOverride` 暴露 `GcdFeatureNames`(33)/`OgcdFeatureNames`(40) 与 `ResolveLaneAndActionCode` 接缝供离线 Route A 验证。
  - Release x64 实测（`seeds=1,2,3`）：`eval-acr` 6 场景均值 **`428.39 rPPS`**（vs baseline `+1.60` / `+0.37%`, `contrib=190205.6` `+563.6`, `supp=34.84%` `+0.34pp`, `failed=0`）、`--suite stress` **`439.59 rPPS`**（`+0.01`, `failed=0`）、`audit-acr` 150s+药 **`508.63 rPPS`**（`gap 11.94%`, `20/20 PASS`, `m1s-speed1200 +6.06`, `dt-68-75 +7.04`, `aoe-3target +4.67`）。
  - 单体遵循「双刃旋 → 绝风 → 旋风刃 / 强甲破点突」，风缠在 ≤ 2 层（且非爆发窗口内）或 0 层时通过强甲破点突补 2 层（上限 5 层），其余时间打旋风刃消耗 1 层风缠获得 +100 威力。自身周围 5 码内可攻击目标 ≥ 3（或非首领/训练假人小怪 ≥ 2）时切「血雨飞花 → 八卦无刃杀」。
- **结印与忍术（`Ten` / `Chi` / `Jin` → `Ninjutsu`）**：
  - 60 秒百雷铳/攻其不备真正可用前约 6 秒内才结成「水遁之术」（天→地→人）挂上忍隐，供百雷铳立即触发，避免 20 秒忍隐在等待时间轴窗口时过期；4 人本小怪阶段跳过水遁与百雷铳预铺，改用群体忍术与群体循环；残血收尾（开启 `dungeon-save-burst`）时同样跳过水遁改打火遁/雷遁收尾。
  - 「生杀予夺」期间无视结印充能消费：单体结成「冰晶乱流之术」（天→人），≥ 2 目标（目标中心 5 码圆）结成「劫火灭却之术」（地→天）。
  - 常规窗口优先防结印满层溢出与爆发期内打「雷遁之术」（触发月影雷兽爪/牙），多目标按自身中心圆（`Doton`，4 人本小怪经 `MotionStateTracker` 停稳 ≥ 1.5s 且怪群非临死 `!pack.IsDyingPack()`）或目标中心圆（`Katon`）动态切换；`月影雷兽爪`（突进）受宿主 `frame.WorldHints` 安全门控（`IsDashSafe != false` 且 `ImminentSpecialMode != WorldSpecialMode.NoMovement`）约束。
- **天地人、分身与秘技忍气消费**：
  - 120 秒爆发轴对齐「介毒之术」（+5% 团队易伤、+40 忍气、赋予「秘技预备」）、开场前置「分身之术」（百雷铳前开启）与「百雷铳」（+10% 个人增伤），接生杀予夺（冰晶乱流）→ 梦幻三段（百雷铳窗初段余量 ≥ 6s 先交，防被天地人拖出窗外）→ 天地人（风魔手里剑 → 雷遁 → 水遁/土遁，四人本小怪停稳 ≥ 1.5s 且非临死方落土遁）→ 天理人道 → 命水（将忍隐转化为 +50 忍气与命水增伤；爆发期内若忍气 > 50 且命水就绪则先用六道腾出空间）→ 是生灭法 / 六道轮回 → 残影镰鼬（支持 20 码远程兜底与团辅携带）与月影雷兽牙。
  - 百雷铳即将转好或还需水遁铺垫、且开启天地人会占满当前允许爆发窗时，天地人让位给百雷铳，避免 60 秒爆发被 120 秒天地人挤出时间轴窗口。
  - 结印状态或天地人状态下严格禁止穿插能力技、减伤与手动命令，杜绝打断忍术或变兔子；当只剩最后 1 层可用结印（含 `CurrentCharges == 0` 预输入队列窗）且下层来不及赶上水遁预备时为百雷铳留印，时间轴爆发窗前 15s 内（未近溢层）保留结印进团辅。
  - 爆发期真北移至能力技后段，避免抢占爆发药、介毒之术、分身之术与百雷铳的首段能力技织入槽；忍气在距团辅 ≤ 18s 或百雷铳 ≤ 14s 时保留非溢出忍气（近战 1-2 段防溢出上限定 85 / 团辅 2.5s 内非终结技放宽至 90），风缠剩 1 层且剩余战斗 > 5 个 GCD 时用旋风刃收尾避免浪费威力。
  - 4 人本小怪阶段不预铺水遁、不打百雷铳/攻其不备，改用群体忍术与群体循环；开启 `dungeon-save-burst` 时另按怪群健康度与残血收尾门控（`DungeonTrashQuery`）保留介毒之术/夺取、天地人、命水、分身之术、生杀予夺与梦幻三段（高难/Boss/训练假人自动放行）。
- **团辅与时间轴对齐（`PartyBurstWindow` + `AcrTimelineView`）**：
  - 优先通过 `PartyBurstWindow.Read` 与 `AcrTimelineView` 统一读取 `RaidBuffQuery` 团辅剩余时长及时间轴的爆发窗/停手/终战信息，并用 `PartyBurstWindow.Phase` 对齐偶数分钟爆发药：开场或团辅即将到来时短暂对齐介毒之术、百雷铳、生杀予夺与天地人；停手或终战前倾泻结印、月影雷兽、残影镰鼬与忍气资源。
  - FFLogs M9S 调优实测（`v12`，6 场景 × 3 种子）：`Mean rPPS` `415.09 → 427.07`（`+11.98 / +2.89%`），`Mean Contribution` `184094.6 → 189875.7`（`+3.14%`），`Support Share` `34.26% → 34.54%`（`+0.28pp`），`Failed = 0`；开场爆发药从 GCD 17（`18.1s`）前移至 GCD 5（`3.6s`），分身从 `20.1s` 前移至 `6.4s`（FFLogs 中位 `7.4s`），梦幻三段从 `20.7s` 前移至 `11.0s`（FFLogs 中位 `11.6s`），`m1s` 模拟由 `422.84 / 235159.5` 提升至 `433.18 / 240906.9`。

## 防御、命令、设置与调试面板

- **自动减伤与个人自保（`NinjaMitigation`）**：响应宿主识别的团队伤害时优先对 10 码内施法者施放「牵制」，否则开启「残影」；开启宿主「自动减伤」后低血量自动穿插「残影」（≤ 65%）（「浴血」由宿主共通技能统一管理）。入口统一采用 `NinjaPolicy.IsMudraOrTcjLocked(frame)`（覆盖本地挂起与服务器状态窗），杜绝减伤在结印/天地人首帧插队引发变兔子或断天地人。
- **标准化控制面命令（带 `CommandSpec`）**：
  - `mit.party.feint`（牵制）
  - `mit.self.shade_shift`（残影）
  - `util.true_north`（真北）
  - `util.anti_kb`（亲疏自行）
- **面板控件、预设与调试视图（`NinjaSettings` + `NinjaDebugPanel`）**：
  - `countdown-pull`（默认开启，仅首领或训练假人）：倒计时最后 3.5 秒内开始结印，最后 1.3 秒内释放水遁。取消倒计时且双方均未进战时，即使已结印也不再续印或释放水遁。
  - `auto-hide`（默认开启）：脱战非倒计时且结印充能 < 2 层时以 `AllowIdleOgcd` 施放隐遁刷满忍术；充能刷满后自动取消隐遁，手动隐遁不干预。
  - `potion`（双数分钟爆发使用巧力药，默认关闭；已前置至 `介毒之术`/`百雷铳` 之前，并经 `BurstPotionGuard` 校验 800ms 织入窗、防重交与 >15s 余量）
  - 自动真北统一由宿主共通动作 `CombatRoutineSettings.AutoTrueNorth` 控制（本包通过 `ManagesAutoTrueNorth()` 保留 `SuppressedOgcdMask` 与规则优先级）
  - `dungeon-save-burst`（副本道中保留爆发，默认开启）
  - **双预设隔离与通用查询**：`preset.high_end`（关闭 `dungeon-save-burst`，开启 `countdown-pull`/`auto-hide`）与 `preset.dungeon`（开启 `dungeon-save-burst`/`auto-hide`，关闭 `potion`）；全部设置经 `SettingQuery` 安全读取，射程与可达性经 `TargetQuery.CanReach` 校验。
  - **独立调试面板（`NinjaDebugPanel` / `nin.debug`）**：展示忍气与风缠进度条、忍隐剩余时间、百雷铳/介毒之术冷却、结印充能、近期 24 条决策轨迹与采集开关。

## 多轴基准门禁（`NinjaStrategyBenchmarkTests`，Seed=1）

| 场景 | rPPS 下限 | 团辅窗占比下限 | 百雷铳团辅对齐下限 | 天理人道团辅对齐下限 | 失败动作上限 |
|---|---:|---:|---:|---:|---:|
| `free`（390s reactive） | `>= 400.0` | `>= 25%` | `>= 40%` | `>= 50%` | `0` |
| `lindwurm`（390s timeline） | `>= 380.0` | `>= 25%` | `—` | `>= 50%` | `0` |
| `m1s`（515.9s timeline） | `>= 350.0` | `>= 25%` | `—` | `—` | `0` |
| `m2s`（573.3s timeline） | `>= 200.0` | `>= 12%` | `—` | `—` | `0` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.NinjaAI/AEAssist.ACR.NinjaAI.csproj -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.NinjaCombatRunTests -class AEAssist4.CombatRoutine.Tests.NinjaStrategyBenchmarkTests
```

动作、威力与状态核对国服 7.58 客户端数据与官方 [忍者职业指南](https://na.finalfantasyxiv.com/jobguide/ninja/)；循环优先级参考 The Balance 7.x 忍者攻略。
