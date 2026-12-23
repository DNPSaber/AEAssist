# 龙骑士 PvE ACR（国服 7.58）

适用 1–100 级 PvE，按有效等级与游戏实时就绪状态选招。循环键 `AEAssist.ACR.DragoonAI::ai.drg`，策略包位于 `Output/<配置>/ACR/DragoonAI/`（`DragoonAI.dll`）。量谱在时间轴 `jobGauge` 中暴露 `eyeCount`、`firstmindsFocus`、`lifeActive` 与 `lifeRemainingMs` 四个字段。

## 输出与爆发逻辑

- **纯优先级调度、栈上微前瞻与单体五段双循环（`DragoonPolicy` + `DragoonContext` + `DragoonGcdRules` / `DragoonOgcdRules` + `DragoonMicroRollout`）**：
  - 采用基于 `PriorityChain`、栈上只读求值上下文（`DragoonGcdContext` / `DragoonOgcdContext`）与紧凑栈上微前瞻（`DragoonMiniState` `<= 48 B` / `DragoonMicroRollout`）的零分配纯优先级链；`DragoonPolicy` 统一维护时间轴、`frame.WorldHints.NextDowntimeInMs` 融合停手倒计时、高难空 `IsBoss` 兼容（`AllowNullBossInHighEndDuty`）与切片缓存并驱动 `DragoonGcdRules` / `DragoonOgcdRules` 求值。
  - 单体根据 `龙枪`（30s，+10% 增伤；余量已覆盖终战则不重复刷新）与 `樱花怒放/樱花缭乱` DoT（24s，精确 `14.5s` 盈亏平衡且避开主目标即将不可选中窗口）剩余时长自动交替执行两套 5 段连击：`精准刺/龙眼雷电 → 螺旋击 → 樱花缭乱 → 龙尾大回旋 → 云蒸龙变` 与 `龙眼雷电 → 前冲刺 → 苍穹刺 → 龙牙龙爪 → 云蒸龙变`。`云蒸龙变` 赋予 `龙眼` 预备状态并将下次 `精准刺` 替换为 `龙眼雷电`（每发提供 1 层 `天龙眼`）。
  - 群体在开启群攻且 10×4 米直线命中至少 3 个目标时切换 `死天枪/龙眼苍穹 → 音速刺 → 山境酷刑`。远离 3 米近战范围时，若主目标在 10 米内且 `龙枪` 临期（≤ 5s），以 `死天枪/龙眼苍穹 → 音速刺` 续期 `龙枪`，否则以 `贯穿尖` 过渡。
- **爆发窗口、突进安全与能力技对齐**：
  - 起手在 `开膛枪/螺旋击` 施加 `龙枪` 后开启 `猛枪`（60s，+10% 增伤）与 `战斗连祷`（120s，全队 +10% 暴击率），`BurstBuffRules` 以 `战斗连祷` 优先于 `猛枪` 以消除 2m/4m/6m/8m 连祷漂移；`武神枪`（60s）等待 `猛枪` 与即将就位的 `战斗连祷` 后释放，激活 `苍天龙血`（20s，+15% 自身伤害）与 `死者之岸预备` 并完整对齐 `战斗连祷` 窗口。
  - `苍天龙血` 期间依优先级倾泻 `渡星冲`（100 级，由 `坠星冲` 触发）、`死者之岸`、`坠星冲`，随后优先抢出 `高跳/跳跃`（30s CD，17 次/场），再接 `龙炎冲` 与 `龙炎升`（四人本非 Boss 小怪阶段不使用 `龙炎冲`，留待首领战）；高跳按 30s 冷却转好即打，仅当猛枪/战斗连祷/武神枪会在本 GCD 剩余时间加下一个 GCD 首插位（600ms 提前量、整体上限 3s）内就绪时才顺延到同一个 GCD 跟在爆发后面，团辅预测沿用 2.5s 上限，无 GCD 周期时退回 1.2s；存在未消耗的幻象冲预备时高跳让位给幻象冲；`坠星冲` 与 `龙炎冲` 均受宿主 `frame.WorldHints` 突进安全门控（`IsDashSafe != false` 且 `ImminentSpecialMode != WorldSpecialMode.NoMovement`）约束。`坠星冲` 正常路径仅在干净首插位释放：默认沿用上游门槛 `1200ms` 且动作表保持上游 `800ms` 模型；开启 ACR 选项 `stardiver-strict-single-weave`（默认关）后按约 1.5s 长动画锁要求 GCD 剩余 `>= max(1700ms, 1500ms + 宿主 EstimatedLatencyMs + SafetyMarginMs)`，并用 `StardiverWeaveBlocked` 阻止猛枪/战斗连祷/武神枪等常规规则同 GCD 补插。按上游原设计，临期 `<= 6s`（`StardiverBurst` 紧急分支）/ `<= 4.5s`（`UrgentProcs` 顶层抢救）以及终战、停手前允许跳过 clean-weave 进行抢救（应急双插/接受顶 GCD，两个模式均保留）；插槽数量（含宿主 `CombatRoutineSettings.AllowTripleWeave` 的“允许第三插”）不在龙骑 ACR 内封顶，统一由 `ExecutionWindow` 的 `AllowedWeaves` / `RemainingWeaveCapacity` 裁决。`渡星冲` 额外要求 `苍天龙血` 仍在持续（与游戏“效果随苍天龙血结束而消失”一致）。
  - `高跳/跳跃` 移除了停手前自相矛盾的 `!DowntimeImminent` 门控（仅停手 `<= 800ms` 前收手），确保停手前不漏跳并按需消耗 `幻象冲预备` 向 `猛枪 / 武神枪` 爆发窗对齐打出 `幻象冲`（保留 `<= 4.5s` 临期抢救）。
  - `天龙点睛` 经 `DragoonMicroRollout.ShouldHoldWyrmwindForBurst` 在 `天龙眼 = 2` 时统筹爆发对齐、临近终战/停手倾泻或下一发 `龙眼雷电/龙眼苍穹` 即将溢出前消耗（四人本残血小怪不溢出时留层至后续战斗）。
  - `龙剑`（88 级起 2 层充能）经 `DragoonMicroRollout.ShouldHoldLifeSurgeForBurst` 按当前连击步距（2/3/5 GCD）与 `BurstClock.ExpectedInMs` 优先覆盖爆发窗内 `苍穹刺`、`云蒸龙变` 与 `山境酷刑`，在非爆发期保留非溢出充能进即将到来的爆发窗；88+ 四人本小怪波次常驻留 1 层给 Boss。
- **双目标副目标 DoT 与时间轴/副本感知**：
  - 在 `双目标` 近战场景（如 `m2s`），主目标 `樱花缭乱/樱花怒放` DoT 仍充裕且副目标 DoT 临期（`<= 11s`）且未来 `14.5s` 内仍保持可选中时自动分支打出 `螺旋击 → 樱花缭乱` 并直接对副目标挂毒（`ActionTarget.ForObjectId`），不切换玩家当前主目标。
  - 通过 `ICombatRoutinePackageHost` 接入 `ICombatTimeline`，以 `AcrTimelineView` 零分配感知 `BurstWindows`（2 分钟爆发窗前 35s 内顺延 `战斗连祷`、前 30s 内顺延 `猛枪/武神枪`）、不可选中停手窗（停手前 ≤ 10s 不开长爆发、≤ 4.5s 抢救临期预备）、`DotBlacklist` 与终战止损（< 12s 跳过 DoT 挂毒并倾泻资源）；同时通过 `FrameMemo.GetRaidBuffRemainingMs` 读取队友团辅剩余时长；4 人本无时间轴时通过 `DungeonTrashQuery` 对残血道中小怪保留核心爆发与非溢出 `天龙点睛`。
- **AOE 选敌（`DragoonTargeting`）**：
  - 启用宿主目标选择器且场上存在多目标时，按 `10×4` / `15×4` 米直线矩形与 `5` 米圆形溅射（计入副目标衰减）选择总威力最高的范围目标；仅 2 目标时保留单体 GCD 连击，仅对直线/圆形范围能力技独立选点。

## 减伤、控制面与设置

- **自动减伤与标准化命令（`DragoonMitigation` / `DragoonCommands`）**：
  - 响应宿主团伤请求，对 10 米内施法者施放 `牵制`（`mit.party.feint`），施放前检查目标是否已被其他 `牵制` 覆盖至伤害落地及 `1.5s` 本地防抖（`PendingEffectQuery.IsActionOnDebounce`）。
  - 注册带 `CommandSpec` 的标准化命名命令：`mit.party.feint`（牵制）、`util.true_north`（真北）、`util.anti_kb`（亲疏自行）。
  - 自动真北：本包未声明 `ManagesAutoTrueNorth()`，在 `OnUpdate` 发布 `melee.desired_positional` 后由宿主共通动作 `CombatRoutineSettings.AutoTrueNorth` 在 post-ACR 末段插槽兜底补发。
- **面板控件、预设与调试面板（`DragoonSettings` / `DragoonDebugPanel`）**：
  - 倒计时开怪与爆发药由宿主统一管理：倒计时最后 0.5 秒内自动对首领或训练假人使用 `精准刺` / `贯穿尖` 开怪（无倒计时且双方均未进战时仅选中目标不会开怪）；双数分钟 `战斗连祷` 爆发窗口内按需使用宿主配置的力量爆发药，排在 `猛枪` / `战斗连祷` 之后以免延后团辅头，受 `OpenerWaitingPowerSurge` / `StardiverSingleWeaveBusy` 保护，并经 `BurstPotionGuard` 校验 800ms 织入窗、2s 防重交与 >15s 战斗/停手余量。
  - 道中留爆发遵循宿主开关（`ICombatFrame.DungeonSaveBurstDisabled`，默认开启）：四人本残血道中保留 `战斗连祷`、`猛枪`、`武神枪`、`樱花 DoT`、非溢出 `天龙点睛` 与双充能 `龙剑` 留待后续战斗；`龙炎冲` 在四人本整个小怪阶段均不使用。
  - `hold-jump-moving`（私有开关，默认启用）：角色移动时暂缓非临期 `高跳/跳跃`、`龙炎冲` 与 `坠星冲`，防止机制跑位期间误位移或高动画锁僵直。
  - `stardiver-strict-single-weave`（默认关闭）：开启后为 `坠星冲` 约 1.5s 长动画锁叠加更严格的单插窗口与常规规则阻断。
  - 预设：`preset.high_end` 与 `preset.dungeon` 均启用移动防跳锁；浮层热键窗格保持 `牵制` / `真北` / `亲疏自行` 三键精简布局。
  - 独立调试面板 `drg.debug` 展示 `天龙眼`、`苍天龙血`、`龙枪`、`猛枪`、`战斗连祷`、`武神枪`、五项预备状态与最近 24 条决策轨迹。

## 多场景评估快照（`eval-acr`，`seeds=1,2,3`，Release x64）

- 6 场景均值：**rPPS `449.65`**（vs baseline `+0.19` / `+0.04%`）| **TotalContribution `202,205.5`**（`+130.5` / `+0.06%`）| **Support Share `29.82%`**（`+0.08pp`）| **压力 `--suite stress` `432.44 rPPS`**（`+0.99` / `+0.23%`）| **`audit-acr` 150s+药 `490.01 rPPS`**（`gap -4.47%`、`20/20 PASS`、`m2s-lv100-timeline 369.33`）| **Failed `0`**

| Scenario | Mode | rPPS | Contrib | Supp% | GcdCpm | Failed |
|---|---|---:|---:|---:|---:|---:|
| `free-390` | reactive | `451.49` | `195,782` | `31.8%` | `24.0` | `0` |
| `lindwurm` | timeline | `458.97` | `193,187` | `32.9%` | `24.1` | `0` |
| `m1s` | timeline | `444.79` | `254,826` | `30.4%` | `24.1` | `0` |
| `m2s` | timeline | `296.04` | `180,182` | `23.4%` | `21.9` | `0` |
| `m3s` | timeline | `444.36` | `309,858` | `29.8%` | `24.1` | `0` |
| `aoe-3target` | reactive | `602.24` | `79,398` | `30.6%` | `24.0` | `0` |

- **M9S（Enc 101）FFLogs 对齐要点（`m1s`, `preset.high_end` + 爆发药）**：`rPPS 451.37`（vs `450.96`）、`TotalContrib 258,484.5`（vs `258,219.5`）、`SuppShare 30.38%`（vs `30.22%`）；`战斗连祷` W2–W5 零漂移（`125.6s / 245.6s / 365.6s / 485.6s`），`龙剑` 爆发窗命中率由 `50.0%` 提升至 `78.6%`（FFLogs Top-20 `90.4%`），`高跳` 顺位提前至 `11.2s`（保证 17 发满覆盖）。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.DragoonAI/AEAssist.ACR.DragoonAI.csproj -c Debug -p:Platform=x64
```

动作、威力与状态核对国服 7.58 数据与官方 [龙骑士职业指南](https://na.finalfantasyxiv.com/jobguide/dragoon/)。
