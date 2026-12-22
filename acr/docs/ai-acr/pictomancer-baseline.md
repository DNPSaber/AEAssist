# 绘灵法师 PvE ACR

`PictomancerAI` 的循环键为 `AEAssist.ACR.PictomancerAI::ai.pct`，按有效等级覆盖 1–100 级，策略包位于 `Output/<配置>/ACR/PictomancerAI/`（`PictomancerAI.dll`）。设置中的「倒计时预读彩虹点滴」（`countdown-pull`）与「脱战自动补画布」（`auto-paint`）默认启用。

- 脱战时在开启 `auto-paint` 后可无目标补画动物、武器和风景（脱战画作为瞬发，公共复唱 1.5 秒，移动中同样照常补画；进入战斗或战内停机仍遵循移动禁读条保护）。无倒计时且双方均未进战时，默认只补画；开启宿主「主动攻击」后，补画完成即可攻击选中的敌人。若队友已开怪，则优先参战；倒计时仍按起手计划（`PictomancerOpener`）补画并预读彩虹点滴，两者均不受该开关影响。
- 满级优先把五层绘灵幻景用在减色魔法、天星棱光与彗星之黑，接瞬发彩虹和重锤三连。动物构想与肖像在团辅、充能上限和肖像覆盖之间调度。
- 平时按以太色调接续红绿蓝或青黄紫，按充能和下次团辅补画。通过黑白颜料、已预备的重锤和即刻咏唱维持移动输出。
- 启用宿主目标选择器（`PictomancerTargeting`）后，副本战斗中按下一发范围魔法或能力技的预期总威力选择施法对象，圆形按目标周围五米计算，彩虹点滴及两种肖像按玩家朝向的 25×4 雅尔姆直线计算。评分计入副目标威力衰减、碰撞箱、射程与副本排除规则，收益相同时保留当前目标。独立选择的施法对象不会切换硬目标。
- 群体填充按可用的圆形覆盖与技能解锁等级选择。**战前补画与战斗 `AoeDisabled` 区分**：战前补画（`PictomancerGcdRules.PrecombatPaint`）属于零伤害准备动作，即使开启 `AoeDisabled` 仍照常绘制动物、武器与风景画布（`BurstDisabled` 时仅跳过风景画布）；进入战斗后，`AoeDisabled` 停用带范围溅射的动物/武器战内作画、重锤构想与范围输出魔法/能力技，保留风景画布与星空窗口、单目标减色混合与单体调色魔法继续循环。
- 开启宿主「自动减伤」后，`PictomancerMitigation` 对可达的团伤读条来源使用昏乱（`Addle`）。已有坦培拉涂层且附近有队友时可直接转为油性坦培拉涂层。无法使用昏乱时先上个人盾，达到有效等级 88 且赶得上下一个插槽时再转团盾。`PictomancerCommands` 注册 4 项标准命令（均附 `CommandSpec` 与热键 `Ctrl+Alt+1..4`）：`mit.party.addle`（昏乱）、`mit.party.tempera_grassa`（油性坦培拉涂层，未激活涂层时先开涂层）、`mit.self.tempera_coat`（坦培拉涂层）与 `util.anti_kb`（沉稳咏唱）。
- 内置 `PictomancerJobDefinition` 提供 `palette`、`paint`、`canvasFlags` 和 `creatureFlags` 时间轴字段。减色混合与色调反转在国服可显示为零秒，ACR 按状态是否存在判断。

机制与威力以国服 EXD 和实机为准。满级爆发结构参考 [The Balance 绘灵起手](https://www.thebalanceffxiv.com/jobs/casters/pictomancer/openers/) 和 [Icy Veins 7.55 循环](https://www.icy-veins.com/ffxiv/pictomancer-pve-dps-rotation-openers-abilities)。画布与状态机制另对照 [官方职业指南](https://na.finalfantasyxiv.com/jobguide/pictomancer/)。

## 策略机制与时间轴感知

- **纯优先级规则链、22 维 `PictomancerTuning`、栈上微前瞻与调试面板**：`PictomancerPackageEntry` 注册 `ResolverLane.Pull`、`ResolverLane.Always`、`ResolverLane.Gcd` 与 `ResolverLane.Ogcd`；`PictomancerPolicy` 通过只读栈上下文 `PictomancerContext` 驱动 `PictomancerGcdRules`（`PrecombatRules`、`DowntimeRules`、`UrgentProcRules`、`StarryRules`、`Rules`）与 `PictomancerOgcdRules`（`Rules`）经 `PriorityChain` 零堆分配求值。新增 `PictomancerMiniState`（≤ 64 B）与 `PictomancerMicroRollout`（生物构想充能溢出余量推演、星空爆发药前置 `PotionPreStartMs` 与加速期重锤保护）及 22 维栈上只读调参结构体 `PictomancerTuning`（暴露 `ParameterNames`/`DefaultValues`/`SetValues` 接入 `optimize-acr --mode param` Route B 寻优，收敛 `WeaponReserveMs = 13000`）。独立调试面板 `PictomancerDebugPanel`（`pct.debug`）基于 `AcrDebugMonitor<PictomancerDebugMetrics>` 展示调色板、白画颜料、星空冷却/剩余时间、三幅画布状态、减色混合及最近 24 条决策轨迹。
- **时间轴前瞻与团辅感知**：通过 `ICombatRoutinePackageHost` 接入 `ICombatTimeline`，使用 `AcrTimelineView` 按引用对比零分配刷新。遵守副本 `BurstWindows`（临近允许爆发窗时顺延 `StarryMuse` 并对齐蓄能阈值）；临近停手（`NextDowntimeInMs <= 10s`）不开启整轮星空；临近终战（`FightRemainingMs <= 12s`）跳过无法兑现的彩绘并倾泻瞬发高威（`Comet`、`Hammer`、`Holy`、肖像与构想）。同步接入 `RaidBuffQuery.ActiveRemainingMs(..., excludePlayerSource: true)`，在队友高增伤团辅期间优先兑现 `Comet`、肖像与 `Living Muse`。
- **临期预备抢救与充能防溢出**：将 `Star Prism`（`PrismReady <= 4.5s`）与 `Rainbow Drip`（`RainbowReady <= 4.5s`）设为高优先级抢救规则（`UrgentProcRules`）以维持 `ExpiredProcs == 0`；扩大 `Living Muse` 防溢出彩绘窗口与即将满层能力技优先级，在不浪费星空覆盖的前提下消解充能溢出；在 Lv86+ 消耗不挤占下轮星空的第二层 `Hammer Muse` 充能（`starryCd > 30s && WillCap`），使星空内平均 GCD 稳定在 8.5–9.0。
- **2+ / 3+ 目标顺劈收益边界与单目标黑/白画经济**：在 `AoeDisabled == false` 下，对 2 目标顺劈在颜料富余时启用 `Holy in White`（570p + 35% 溅射 = 769.5p），在 3+ 目标下于幻景加速期间也让 `Holy in White` 优于普通范围减色；单目标满 uptime 下取消仅因 `Paint == 5` 或在星空幻景加速期误打低威力的 `Holy in White`（将 `Holy` 保留给 2+ 目标顺劈、无即刻走位与终战抢拍），同时在单目标存在团辅对齐时分别以 `PaletteReserveMs = 22s`、`CometReserveMs = 28s` 与星空内 `SubtractivePalette > Potion` 织入顺位对齐 `Comet in Black` 与减色爆发，提前 `StarrySkyMotif` 绘制窗口避免被压入团辅期。
- **未满 100 级的星空插入与空闲能力技链**：未满 100 级没有 `Star Prism` 的瞬发窗口；星空给 5 层加速后，加速读条后的剩余 GCD 插不下能力技，白拿的 `Subtractive Palette` 会被拖到加速层耗尽（90 级同步的 DSR 等副本里表现为团辅窗内只剩红绿蓝填充）。现改为：星空内「已预备的重锤/白圣」优先开插槽，或让出 GCD 队列等转好后经 `IdleOgcd` 专属 `IdleRules` 把 `Subtractive Palette` 以 `AllowIdleOgcd` 空插出去；100 级仍由 `Star Prism` 先行，流程不变。另：`BurstDisabled`（手动关闭爆发或时间轴暂缓）期间重锤作画继续放行，`TimelineBurstHold` 临近允许窗时允许预先绘制风景并预留重锤（`ReserveWeapon` 同步放行），避免暂缓期停画重锤、提前打掉三连锤或允许窗开启后再读 3 秒风景；量谱 ≥50 时的第二发减色同样走瞬发开槽或空闲空插。
- **4 人本小怪停稳、残血保留、可选爆发药与双预设隔离**：在 `PictomancerPackageEntry` 接入 `MotionStateTracker`，4 人本非 Boss 小怪波次（`pack.IsDungeonTrash`）施放 `StarryMuse` 要求连续静止 `>= 1.5s`（`motion.IsSettled(frame, 1_500)`），避免拉怪跑图途中空下星空阵；开启 `dungeon-save-burst` 时对残血收尾小怪保留星空、生物/肖像构想、重锤与战内读条作画，并对双充能生物构想常驻留 1 层给 Boss；Boss / 高难 / 训练假人场景自动放行。另提供默认关闭的可选开关 `potion`（`"potion"`），开启后在双数分钟星空爆发窗口（`PartyBurstWindow.Phase <= 22_000`）经 `BurstPotionGuard.CanUse` 安全织入智力爆发药；已核对 7.58 模拟事实中 `RainbowReady > Swift` 消耗顺序及 `Smudge` 技能表对齐。`PictomancerSettings` 提供 `preset.high_end`（开启 `countdown-pull` 与 `auto-paint`，关闭 `dungeon-save-burst`）与 `preset.dungeon`（关闭 `countdown-pull` 与 `potion`，开启 `auto-paint` 与 `dungeon-save-burst`）一键切换，全部设置读取与可达性判定分别统一走 `SettingQuery.ReadBoolOrDefault` 与 `TargetQuery.CanReach`。

## 多轴基准快照（`eval-acr --job pct --seeds 1,2,3`，Release x64）

- **最新策略优化**：
  - `PictomancerPolicy` 新增 `NextDowntimeDurationMs` 与 `HoldPaintBeforeDowntime`：临近长停机（`<= 10s`）且停机时长足以画完全部缺画（+4s 余量）时跳过战内动物/武器彩绘，把 4.0s 可攻击时间留给输出魔法并在停机中白嫖补画；
  - 新增终战/长停机前 **`Swiftcast -> Rainbow Drip`（1000p 瞬发）** 收尾与残窗读条抢救（`IsFinalGcdForSwiftRainbow` / `SwiftRainbowFinisher`），同步修正 `HolyRule` 的 `EffectiveWindowRemainingMs`；
  - 新增 `CanFinishCreaturePortraitInFightEnd`（终战 5.5–12s 且生物充能就绪时放行可补出肖像的 `Wing`/`Maw` 彩绘，450–475 PPS）；
  - 修复 `IsOpening` 超时护栏，引入 `NeedsInstantWeaveForHighSpeed` 与 `FillerHammer` `GcdDurationMs >= 2_250` 保护彻底消除高咏速卡插（`speed1200` `290.76 -> 363.47`、`speed2000` `313.67 -> 431.85`）；
  - 非 AoE 星空药水窗通过 `NeedsHammerForPotionWeave` / `StarryPotionHammer` 在 `Star Prism` 后插 `HammerMuse -> Hammer Stamp (2.5s)` 双插 `SubtractivePalette + BurstPotion`，同步将 `MedicatedLeft` 接入 `Comet`/`UrgentHammer`/`PictomancerMicroRollout` 并将 `CreatureOgcdCapGuardMs` 提至 `6_500ms` 彻底消除战中生物构想充能溢出（`LivingMuseOvercapMs` `1816.67 -> 1600.00`）。

| 指标 | 当前基线（Release x64） |
|---|---:|
| Mean rPPS（default 6 场景） | **`389.50`**（较基线 `389.21` **`+0.29` / `+0.07%`**，`m2s` `351.55 -> 355.70` [`+4.15`]） |
| Mean rPPS（stress 4 场景） | **`358.54`**（`0.00%`，`--fail-below-baseline` PASS） |
| Audit `free-390` (150s+Pot) | **`403.09`**（较基线 `401.52` **`+1.57`**，反超 Oracle `403.43` / `contrib 67699.2 vs 67657.6`，`gap +0.31% -> -0.06%`，**20/20 网格全通**，`m2s-lv100-timeline +14.00`） |
| Mean Contribution | `175929.0`（`+230.1` / `+0.13%`） |
| Support Window Share | `32.14%` |
| `StarryAvgGcds` | `8.83` |
| `ExpiredProcs` | `0.00` |
| `LivingMuseOvercapMs` | **`1600.00`**（战中零溢出，较 `1816.67` `-216.67ms`） |
| `FailedActions` / Tests / `verify-acr` | `0` / `54+4 PASS` / `OK (0 warnings)` |

| Scenario | Mode | rPPS | Contribution | Supp% | StarryAvgGcds | Failed |
|---|---|---:|---:|---:|---:|---:|
| free-390 | reactive | `364.59` | `158273` | `36.8%` | `8.8` | `0` |
| lindwurm | timeline | `374.13` | `157579` | `36.6%` | `8.8` | `0` |
| m1s | timeline | `362.87` | `208043` | `34.8%` | `9.0` | `0` |
| m2s | timeline | `355.70` | `214362` | `22.5%` | `9.0` | `0` |
| m3s | timeline | `356.66` | `248395` | `31.5%` | `8.5` | `0` |
| aoe-3target | reactive | `523.06` | `68923` | `30.8%` | `9.0` | `0` |

## 验证

绘灵回归用例经宿主装载实际 ACR，并使用内置职业定义，覆盖空画布倒计时、星空爆发、两分钟循环、等级同步和群攻开关。副本夹具验证范围魔法与能力技可独立选择主目标，以及排除标记会否决有误伤风险的选点。模拟假设角色在星空艺术空间内；训练假人结果适用于持续可攻击的单体场景，副本停机、移动和团队开辅时点会改变技能排序。国服 100 级训练假人（约 2.45 秒基础 GCD）实机校验覆盖空画布 15 秒倒计时起手，两轮星空间隔 121.63 秒，每轮均在星空增伤消失前确认第 9 个 GCD（首轮莫古力激流、第二轮马蒂恩惩罚入星空）。

```powershell
dotnet build AEAssist4.sln -c Release -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.PictomancerCombatRunTests -class AEAssist4.CombatRoutine.Tests.PictomancerStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job pct --acr-dir Output/Release/ACR --schedules-dir test/AEAssist4.Simulation/Schedules --seeds 1,2,3
```
