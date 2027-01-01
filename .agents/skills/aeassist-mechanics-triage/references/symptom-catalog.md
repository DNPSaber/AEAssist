# 机制避险故障模式库（按六层归类）

本文件沉淀跨副本通用的机制避险故障模式、日志特征与核查不变量。每次排查出新的通用根因时，按文末模板追加；单一主题条目增多后可拆分为 `references/<topic>.md`。

---

## 层 1：脚本与感知层

### 1.1 重复发圈（`AutoHazardSensor` 未抑制）
- **现象特征**：`CastStarted` 瞬间目标点突然偏移或高频来回跳变。
- **日志信号**：同一技能读条开始时 `trust.move.plan` 的 `hazards` 计数出现非预期倍增。
- **核查不变量**：脚本组件必须通过 `RegisterOwnedIds` 声明其接管的全部 `ActionId`（含纯视觉读条）、`HeadmarkerId` 与 `TetherId`。

### 1.2 脚本几何 / 原点 / 预测计时失配
- **现象特征**：`trust.hit.unplanned` 报告 `script_active_hit_outside`，或提前跳回正在判定的 AoE。
- **日志信号**：对照 `enc.event`（`CastStarted`）的 `castX`/`castZ`/`castRot`/`castType`/`effectRange`/`xAxis`/`omenId`/`targetArea`，与脚本发射参数或 `CastFinished` 实际结束时刻不一致。
- **核查不变量**：形状、半径/半宽、原点来源须与 Lumina 一致；预测倒计时在真实 `OnCastStarted` 到达后必须重同步。
- **易踩陷阱**　长条的 `effectRange` 是长度，侧移距离看 `xAxis` 的一半。头标的事件主体可能是被点名队员，定向扇形应从施法者指向该队员。
- **同心圈复核**　对整组共用起手圆心的机制，分别按效果先到和读条结束先到重放。结算事件可能携带接近原点的位置，推进波次时保留起手圆心。新一轮仍读取自己的起手位置，避免全局排除合法的零坐标。见 `TangataConcentricTests`。

### 1.3 场地边界 / 空洞失配
- **现象特征**：贴边或跨平台时求解器把玩家引向虚空或误判场地外。
- **日志信号**：`trust.arena_mismatch`（`script_walkable_but_floor_missing` 或 `script_outside_but_floor_solid`）。
- **地面缺失**　场内至少 3 个阻挡格共边连通，或玩家脚下单格被阻挡时告警。`insideBlockedCells` 是场内计入的总格数，`playerX/Z` 是玩家位置。孤立阻挡格仍参与寻路判定。脚本预热期间仅校验生效的场地。
- **核查不变量**：多腔体/岛屿场地避免用跨虚空的大矩形替代；动态挖空或切换阶段需对齐场地边界与 `BossArenaGate`。同时核对全场（含小怪/通道转场阶段）玩家与敌人的 `X/Z` 坐标极值，避免在转场进入走廊或第二房间后仍保留固定半径 `Circle(R)` 修饰器（否则触发 `script_outside_but_floor_solid` 把玩家往回拉），该阶段应切换为 `ArenaBoundsSpec.Unbounded()` 或精确走廊边界并在回主场地时清除修饰器。

### 1.4 脚本缺少归因标识
- **现象特征**：受击复盘日志无法把脚本危险区精确关联到对应技能。
- **核查不变量**：所有 `HazardSpec` 构造函数尽量显式传入 `actionId:`（见 `data/packs/AGENTS.md`）。

### 1.5 离开首领场地后仍沿用禁打规则
- **现象特征**　手选小怪后可以输出，目标死亡后无法自动接敌。
- **日志信号**　`trust.context` 仍显示上一阶段，玩家已在场外，后续战斗缺少 `target.switch`。
- **核查不变量**　无首领匹配、已脱战且越过场地缓冲区时释放旧阶段。战斗中首领暂时消失时保留阶段。

### 1.6 缺脚本副本回退 `AutoHazardSensor` 的连锁症状
- **现象特征**：未接入脚本的副本（常见于新增普通/极神讨伐战）出现成簇异常：站吃瞬发追踪 AoE、被无害预告连线推入致死危险区、宽扇弧/交错旋转扇形触发 `Unavoidable` 与护栏回退、躲开小队分摊头标。
- **日志信号**：`trust.context` 显示 `scriptState=None`、`dutyKey=-`、`arena=Unbounded`；`trust.hit.unplanned` 出现 `untracked_no_cast`；`trust.guard.fallback` 出现 `ImminentHazardReflexFallback`；`enc.event` 含未归属的 `Tether`、`Headmarker`、`castType=10`（`DonutSector` 弧线）或长读条重叠的 `castType=13` 扇形。
- **易踩陷阱**：误把 `AutoHazardSensor` 的回退失真（无害预告连线→2y 胶囊、`ct=10` 弧线→满 360° 月环、未收录分摊头标如 `719`→5y 躲避圆）当成求解器或护栏缺陷；漏查同系列姐妹难度（如极神 vs 普通）是否已有脚本——既可作参考，也可能存在同源机制缺陷。
- **核查不变量**：排查起点先看 `trust.context` 并检索 `data/packs/_official/duties/` 是否有姐妹难度脚本；确认为缺脚本时，依据全场 `enc.event`（`CastStarted`/`ActionEffect`/`Headmarker`/`Tether`/`MapEffect`）补齐 `global/duties/manifest.json`、`global/duties/metadata.json` 与 `duties/<dutyKey>/scripts/*EncounterScript.cs`。若遇通用分摊头标（如 `62`/`161`/`305`/`719`）被误判为躲避圆，须同步加入 `AutoHazardSensor.IsKnownPartyStackHeadmarker` 以惠及所有无脚本副本。

### 1.7 瞬发无读条追踪波（Chasing AoE）二段续跑、`TetherBroken` 与前瞻步进
- **现象特征**：多波次追踪 AoE 第一波能躲开，二段重连时却原地吃满连击，或刚走出当前圆边缘半步就吃到下一跳脉冲。
- **日志信号**：`enc.event` 显示首波有初始读条，随后转为周期性无读条瞬发 `ActionEffect`（约 0.6–1.0s 间隔、2.5–3.5y 步长）；二段 `Tether` 重定向到已在场的追踪实体后 `<1s` 内继续判定（无首波 5–6s 读条延迟）；实战 `TetherBroken` 到达时 `TetherId == 0u`。
- **易踩陷阱**：用全局连线计数区分波次并在二段重连时误套用首波约 6s 启动延迟；在 `OnUntethered` 中按 `tether.TetherId == X` 过滤（漏掉 `TetherId == 0u` 的实战断线事件，残留幽灵追踪圆）；仅把 `+1` 预测步提交给 `SubmitFutureHazard`，导致求解器停在当前圆外半步并吃到下一跳瞬发判定。
- **核查不变量**：按 `SourceId`（`source.EntityId`）键控追踪槽位，二段重连时延续当前脉冲节拍（`+StepSec`），仅在真实 `OnCastStarted` 到达时重同步；`OnUntethered` 按 `source.EntityId` 清理（不依赖 `TetherId != 0u`）并保留超时兜底；高频步进追踪波同时将当前圆与 `+1` 预测步经 `SubmitHazard` 提交，驱使求解器主动拉距风筝；将无害预告连线 ID 登记进 `RegisterOwnedIds`，防止 `AutoHazardSensor` 发射假胶囊。

### 1.8 `AutoHazardSensor` 通用回退覆盖缺口与误避分摊
- **现象特征**：无脚本副本中，长射程直线/扇形/月环（`EffectRange > 44`）漏发危险区；缺 `DonutInnerRatio` 且 `XAxisModifier == 0` 的月环内圈估值失真；不可躲避圆形预警（距离衰减 `OmenId=27`、半径 ≥ 30y 的超大陨石/视野阻挡 `OmenId=181`、踩塔/流星 `OmenId=487`）把玩家推向场地外缘；若误将通用标准橙圈 `OmenId=181`（`er_general_1f`）无条件屏蔽，则会连带漏掉 7y–20y 常规躲避圆；无界野外/挖宝/深宫小怪层未裁掉百米外远距施法者时，超远 FATE/邻房读条会污染 `hazards`；或 7.x 分摊头标（`318`/`527`/`719`）及其对应点名目标圆被当成躲避圈。
- **日志信号**：`trust.context` 为 `scriptState=None`、`arena=Unbounded`；`enc.event` 中 `CastType=10/12/13` 且 `EffectRange=60–100`（或 `CastType=2` 且 `OmenId=181`、`EffectRange < 30`）的技能在 `trust.move.plan` 中 `hazards=0`；或 `Headmarker 318/527/719` 触发反向远离分摊队友。
- **易踩陷阱**：放宽 `EffectRange` 上限时切忌一并放宽 `CastType=2/5/7` 满圆上限（否则全屏 AOE 又被当成可躲避大圆）；切忌把 `OmenId=181`（标准橙圈 `er_general_1f`）按全半径无条件屏蔽（仅当 `effectiveRadius >= 30y` 时按大范围掩体/衰减冲击抑制）；月环内半径缺省兜底必须只在 Omen 未解析出 `DonutInnerRatio` 且 `XAxisModifier <= 0` 时生效，不得覆盖 Omen 比例或显式 `XAxisModifier`；严禁硬编码 `TerritoryId`/`ActionId`。
- **核查不变量**：`AutoHazardSensor` 允许长射程方向性/月环（`CastType 3/10/13` 限 `100y`，`4/11/12` 校验 Omen/白名单与窄半宽）；`CastType=2/5/7` 过滤通用非躲避圆形 `OmenId`（`27`/`487` 无条件过滤，`181` 仅在 `effectiveRadius >= 30y` 时过滤）；无界场地开启远距施法者裁剪（`dist > boundingRadius + 40y`）；月环在缺 `DonutInnerRatio` 且 `XAxisModifier <= 0` 时使用保守内径兜底（`min(range*0.45, 5y)`）；通用分摊头标（`62`/`161`/`305`/`318`/`527`/`719`）既不发躲避圆，也将携带者在短窗内记为分摊宿主以抑制指向该宿主的 `AllyOwnedDynamic` 点名圆。

### 1.9 动态地面采样器漏扫与无界场地防坠崖缺口
- **现象特征**：(a) 同中心有界场地发生形状/半径/挖洞变更，或副本仅通过 `DirectorUpdate 0x8000000D` 切换地貌（无 `MapEffect`）时，旧 `DynamicFloorGrid` 残留不刷新；(b) 无界场地 4-邻域 BFS 漏探正方形/圆形凸角外侧对角格（保持 `Unknown`），叠加无界 `Unknown` 乐观放行或应急逃生未约束到已探明 `Walkable`，导致角色从场边或角落坠崖；(c) 本地玩家阵亡帧早退跳过 `RuntimeDeathwallLearner.Observe`，导致即死边界学习器对自身摔死完全失明；(d) 30y 无界全屏自动圆在 `distToEdge > 8y` 时穿透无界过滤把人推出场外。
- **日志信号**：`enc.event` 出现 `DirectorUpdate`（`ActionId=0x8000000D`）后无 `trust.terrain.diff`；`trust.context` 呈 `arena=Unbounded` 且角色持续沿场边向外移动直至 `IsDead=true`；死亡后 `RuntimeDeathwallLearner.HasLearnedBounds` 仍为 `false`。
- **易踩陷阱**：监听 `DirectorUpdate` 必须按通用地形相关命令白名单过滤（如 `0x8000000D` 场地/环境切换、`0x40000001`/`0x40000006` 屏障开关），切忌放行高频非地形命令（如 `0x8000000C` 副本量谱心跳或 `0x80000027` 音效指令），否则每战触发数十次无谓重扫。
- **核查不变量**：`DynamicFloorSampler` 对有界场地比对几何指纹（含 `Kind`/中心/参数/旋转/顶点/洞），同中心变形即时触发重扫；`CollectMapEffects` 接纳通用地形 `DirectorUpdate`；无界 `Walkable` 扩展采用 8-邻域探测以封死对角悬崖角（`Blocked` 不外扩）；`EncounterPerceptionPipeline` 在 `isDead` 早退前仍须向 `RuntimeDeathwallLearner` 上报本地玩家死亡边沿，并收紧无界自动全屏圆过滤阈值为 `r >= 24y` 且 `distToEdge > 8y`。

### 1.10 开发态 `Output/<Config>/Packs/_official/` 资产漂移导致 `scriptState=None`
- **现象特征**：仓库 `data/packs/_official/global/duties/manifest.json` 已收录目标副本且脚本完备，真机战斗日志 `trust.context` 却仍报 `dutyKey=- scriptState=None arena=Unbounded`，且 `trust.load`/`trust.compile` 计数为 0。
- **日志信号**：对比 `data/packs/_official/global/duties/manifest.json` 与 `Output/<Config>/Packs/_official/global/duties/manifest.json` 出现副本条目缺失或时间戳/哈希落后；或 `manifest.json` 声明 `hasCustomScript=true` 但对应 `duties/<dutyKey>/scripts/*.cs` 缺失；或 `pack.json` / `index/` 哈希与文件不一致（`pack-entry-invalid`）。
- **易踩陷阱**：运行时只读 `Packs/_official`（开发布局 `Output/<Config>/Packs/_official` 优先于源码 `data/packs/_official`）；仅改 `data/packs/_official/{global,duties}/` 未重跑 staging/构建或未重建 `pack.json` + `index/` 索引会导致新脚本在真机不生效。
- **核查不变量**：真机出现 `scriptState=None` 时第一步核对 `Output/<Config>/Packs/_official/`（及 `%AppData%\XIVLauncherCN\pluginConfigs\AEAssist4\Packs\_official\` 若有）与 `data/packs/_official/` 是否同步、`pack.json` 与 `index/` 哈希是否匹配；`EncounterHost` 在目录缺失、首次加载、副本未收录与 `HasCustomScript=true` 但脚本文件缺失时必须输出明确诊断日志（并将缺文件态置为 `Failed` 而非静默 `None`）。

### 1.11 矩形提前结束或半场随事件顺序翻转
- **现象特征**　矩形向后延伸的长度随战斗时间增长，或同波事件换个顺序后安全侧互换。
- **日志信号**　矩形的 `StartSec` 为 0，`Param3` 却与结算秒数相同。同波施法者本体位于同侧，技能落点分布在中线两侧。
- **核查不变量**　用非零战斗时间核对 `HazardSpec.Rect` 的起止时间和反向长度。区分决定半场的施法者位置与每个圆的落点，正序、反序和缺失施法者坐标分别验证。见 `DutyRectangleSnapshotTests`。

### 1.12 无读条顺劈缺常驻开关与非地面 `ActionEffect` 零坐标污染毒池
- **现象特征**：(a) 脚本已声明 `CleaveComponent`，但小怪/首领无读条顺劈命中非主坦队员时 `activeHazardCount=0` 且报 `script_owned_not_active`；(b) 非地面目标技能结算时在 `(0,0)` 生成持久幽灵毒池，或同时配置 `entityDataId` 与 `dropActionId` 时叠加双倍毒池。
- **日志信号**：`CleaveComponent` 构造未传 `activeOnlyDuringCast: false`（默认为 `true` 仅咏唱期激活）；`trust.move.plan` 或雷达出现原点 `ox=0, oz=0` 且远离有界场地中心的 `Voidzone`。
- **易踩陷阱**：开启 `activeOnlyDuringCast: false` 时必须确保主坦（`TargetId == selfId`）不生成躲避危险区（防拉转 Boss），未仇恨目标（`TargetId == 0`）不发幽灵扇形，且不在每帧持续发高危死刑提示；过滤 `(0,0,0)` 时不得误伤真实 `TargetArea=true` 且场地以 `(0,0)` 为中心的地面技能。
- **核查不变量**：BMR `Components.Cleave` 固定发射 `activeOnlyDuringCast: false` 并透传 `activeWhileCasting`；`MemApiCombatEventCapture.OnActionEffect` 结合 `IMemApiData.TryGetActionGeometry` 的 `TargetArea` 裁决 `EffectPositionYalms`；`Voidzone.OnEventCast` 拒绝显著越出有界场地的 `(0,0)`、对同点投放去重，并在真实 `EObj`/实体毒池出现时清理被接管的旧投放区。

### 1.13 `OnEventIcon` / `Cat 34` 误读 `actor.PartySlot` 忽略 `targetEntityId`
- **现象特征**：头标点名机制将危险/禁踩掩码/分摊或引导目标错分给他人，甚至自己明明被点名却未触发对应躲避或留场逻辑。
- **日志信号**：`enc.event`（`Headmarker` / `ActorControl category 34`）中 `p2 != 0 && p2 != actorId`，真正受标者为 `ev.TargetObjectId` 而非 `ev.ActorObjectId`。
- **易踩陷阱**：切忌把 `EncounterWorldTracker.DispatchEventIcon` 的 `actor` 参数改为 `targetId`——多个共享组件（`BaitAwayComponent`、`LineStackComponent`、`SharedTankbusterComponent`、`WildChargeComponent`）及大量存量脚本依赖 `actor` 保持包源/施法者（`ev.ActorObjectId`）语义；同时 `ev.TargetObjectId` 可能为 `0UL`（可空非 null），漏判会丢回 `0`。
- **核查不变量**：保持 `DispatchEventIcon` 契约明确——`actor = source`（`ev.ActorObjectId`，仅在 `0UL` 时回退 `targetId`）、`targetEntityId = recipient`（`ev.TargetObjectId` 为 null 或 `0UL` 时回退 `ev.ActorObjectId`）。脚本与组件需要受标者槽位时必须按 `targetEntityId` 解析，需要施法者/源实体时继续读取 `actor`。

### 1.14 `OnUntethered` / `TetherBroken` 在 `ActionEffect` 前零宽限即删光束/射线/诱导危险区
- **现象特征**：连线类光束、射线或诱导直线在结算命中前的一瞬危险区突然消失，角色停在或走回危险路径上吃到全额伤害。
- **日志信号**：`TetherBroken` 早于对应 `ActionEffect` 约 100–300ms 抵达，`trust.hit.unplanned` 报告 `script_owned_not_active` 且命中前数帧 `activeHazardCount` 归零。
- **易踩陷阱**：必须与 **1.7**（瞬发无读条追踪波）严格区分——追踪波须在 `OnUntethered` 按 `source.EntityId`（不依赖 `TetherId != 0u`）及时清理追踪槽位以防残留幽灵圆；而携带一次性/延时判定的光束、射线与诱导连线则绝不能在 `TetherBroken` 瞬间零宽限删除活跃危险区。
- **核查不变量**：共享 `TetherComponent` 与 `Chains`（`TetherAndTowerComponents.cs`）提供可选 `untetherGraceSec`（默认 `0f` 保持即时清理，兼容追踪波/瞬时连线）。对发射 AoE/射线/诱导的连线机制显式传入正宽限窗（或在脚本 `OnUntethered` 中保留至对应 `OnEventCast` / `EndSec` 超时再移除），并避免重复断线延长窗口。

### 1.15 多阶段脚本跨阶段复用 `ActionId` 缺阶段门控误触发
- **现象特征**：尚未进入对应阶段时突然冒出跨阶段的塔、连线或引导目标，将玩家拉入当前阶段的致死危险区。
- **日志信号**：`enc.event` 显示上一/当前阶段读条了某个通用技能 `ActionId` 后，日志立即出现属于另一阶段的 `trust.slot.assign` / 塔或目标提示。
- **易踩陷阱**：同一脚本内多个组件分别监听相同 `ActionId` 并不一定是 Bug（部分组件合法共听同一读条用于不同表现）；须逐一核对是否影响状态机初始化与阶段归属，避免盲目加锁打断正常共听。
- **核查不变量**：跨阶段复用的 `ActionId` 在触发阶段专属初始化（如建塔、切换场地规则、重置关键状态）前必须有显式阶段状态门控，且阶段状态须在转场与 `Reset` 时成对置位/复位。

### 1.16 已写入但从未读取的状态数组/掩码与未注册 `Icon*`/`Tether*` 常量洪水污染
- **现象特征**：(a) 持有特殊状态（如浮空、禁踩、已处理）的玩家仍被引导去执行相反机制动作；(b) 全员同时点名或连线瞬间 `hazards` 计数暴涨，触发无关避让甚至把真实致命地面危险挤出求解器上限（联动 **2.8**）。
- **日志信号**：(a) 状态事件已记录，但对应决策分支未发生变化，或一次单人结算意外清空全队 bitmask；(b) `trust.move.plan` 的 `hazards` 计数在 `Headmarker`/`Tether` 抵达帧成倍激增（常见跳增 +4～+8）。
- **易踩陷阱**：只在 `RegisterOwnedIds` 登记动作 ID 却漏掉已定义常量的 `Icon*`/`Tether*`，或用单次事件直接将全员共享掩码置 0（`_mask = 0`）而非清除对应 slot bit。
- **核查不变量**：排查时静态交叉核对「声明的 `Icon*`/`Tether*` 常量 ↔ `RegisterOwned*`/抑制参数」与「回调写入的状态数组/掩码 ↔ `Emit()` 实际读取点」；按 slot 位精确清理状态，避免单次命中清空全队。

### 1.17 直线分摊/点名忽略小队分组及旋转十字空洞误用轴对齐矩形洞
- **现象特征**：(a) 中线附近队员在直线分摊/点名或锥形预告期被误拉向另一轻锐组；(b) 站在明显存在的斜向/对角线实体地面上，却不断被场地边界往回推。
- **日志信号**：(a) `trust.move.plan` 指向对组治疗/集合点，或 `SlotAssignmentMode.PriorityQueue` 配 `PartyPositionMask.All` 跨组重绑；(b) `trust.arena_mismatch` 报告 `script_outside_but_floor_solid`，坐标落在旋转平台的斜边带内。
- **易踩陷阱**：直接按 `DistanceSquared` 取最近治疗/队友会在中线（`x=100` 等）附近引发单帧跨组抖动；用多个轴对齐矩形洞近似旋转 45° 的 X 形/十字平台会误切真实可站地面。
- **核查不变量**：固定分组机制须按小队 `PartyPosition` / 轻锐掩码绑定（仅在 `None` 或对应队友阵亡时带迟滞回退），并在预告期同步提交本组侧软引导；旋转/复杂场地须核对姐妹难度脚本与实测坐标极值，改用精确多边形（如 `ComplexPolygonArena`）描述。
### 1.18 假身/虚像未认领抑制 + 击退逆像原语丢失扩展物理约束
- **现象特征**　副本脚本已加载（`scriptState=Loaded`），但假身/虚像/辅助实体咏唱覆盖全场安全通道导致 `Unavoidable` 与大幅乱跑；或配置了 `SafeWalls`/`ScopeShape`/`StopAtWall` 的击退在雷达上正确、在求解器中却按无阻挡/全局击退判定。
- **日志信号**　`trust.move.plan` 的 `hazards` 数翻倍且来源含 `AutoCast`，与队友实际安全站位矛盾（假身常具独立 `ActionId`、不同 `DataId`、隐藏 `Status`/`PlayActionTimeline` 或 `MapEffect` 状态）；击退阶段 `ToHazardPrimitive()` 丢失安全墙或局部作用范围，导致几乎全场判 `OutOfBounds` 或多向击退冲突不发走位计划。
- **核查不变量**　对零伤害假身/辅助咏唱的独立 `ActionId` 显式通过 `RegisterOwnedActionId` 认领抑制；`KnockbackPreImageExtras`（`SafeWalls`/`StopAtWall`/`StopAfterWall`/`MinDistanceYalms`/`ScopeShape`）须经 `HazardPrimitive` 与 `HazardGeometrySoa` 冷池无损透传至求解器（`SignedDistance`、`ComputeLandingPointFromPrimitive`、候选投影），禁止仅在 `EvaluateLandingSafety` 生效。见 `D05OrigenicsIssue341RegressionTests`。

### 1.19 多波/多施法者视线遮挡（LoS）单槽覆写与无差别清空
- **现象特征**：多波正交或错峰并发的同 `ActionId` 视线遮挡技能（如极北造物院尾王赫尔墨斯文集 `27836`）中，玩家在第一波结算前 ~1s 突然离开第一波阴影安全区吃满第一波，并在第一波结束瞬间离开仍剩数秒的第二波安全区吃满第二波。
- **日志信号**：`CastStarted` 中第二波在第一波结算前以相同 `ActionId`、不同方向开读，第一波 `CastFinished` 早于第二波结算数秒；`LineOfSightAoeComponent` 若为单槽则覆写前波方向与时间，且无差别清空后波。
- **易踩陷阱**：直接按所有施法者并发发射多份完全同波矩形阴影会占用 `HazardGeometrySoa.LoSPool` 槽位，需在组件 `Emit` 中按 `EndSec` 升序对同波等价施法者（全场平行平面矩形或近原点径向）去重合并，并保留 `ActionId` 归因与读条末帧保活。
- **核查不变量**：`LineOfSightAoeComponent` 按 `CasterId` 多槽追踪并发施法（上限 `MaxActiveCasts`），`OnCastFinished`/`OnCastCancelled`/`OnActorDeath`/`OnActorDestroyed` 仅清理对应施法者；`Update` 对仍读同技能的施法者续期；`Emit` 输出合并后的独立波次并显式携带 `ActionId`。见 `LineOfSightMultiWaveRegressionTests`。

### 1.20 实心地板外圈电/火/毒环被 `ArenaPhysicsValidator` 失配自愈误降级为 `Unbounded`
- **现象特征**：脚本已正确声明内圈安全边界，但玩家被击退、减速或短暂误踩出边界进入外圈电环/火墙/毒环超过 `1.5s` 后，避险不再把角色拉回安全区，角色在实心地板电环内持续吃 DoT 直至阵亡。
- **日志信号**：`trust.arena_mismatch` 报 `script_outside_but_floor_solid`，随后 `ArenaPhysicsValidator.IsScriptBoundsFallbackActive` 置 `true` 且 `EncounterPerceptionPipeline` 将有界场地降级为 `ArenaBounds.CreateUnbounded()`；同期存在非友方环境 DoT（如 `感电 (288)`）。
- **易踩陷阱**：外圈电/火/毒环下方的物理碰撞地板通常是连续实心 `Walkable`（并非悬崖虚空）；不能仅凭「脚下地板实心」就判定脚本逻辑边界失效。
- **核查不变量**：当本地玩家正持有边界 DoT（`RuntimeDeathwallLearner.IsBoundaryDotStatus`）或 `RuntimeDeathwallLearner.HasLearnedBounds` 激活时，必须抑制 `script_outside_but_floor_solid` 与 `IsScriptBoundsFallbackActive`（并即时撤销已激活的回退），禁止把有效逻辑场地边界降级为 `Unbounded`。

### 1.21 BMR 转译器父命名空间共享场地丢失与同心多阶段坐标回退歧义
- **现象特征**：共享同一父命名空间场地常量类（如 `Layouts.CircleSmall` / `LayoutBigQuad`）的多关卡副本（典型如天青斗场 60 关、宝物库）被批量转译为 `ArenaBoundsSpec.Unbounded()`，或圆形外框叠加旋转矩形挖洞时挖洞/旋转角丢失；恢复有界场地后，同心多阶段脚本在首领未刷新或 Act 切换间隙误激活 `_stages[0]` 的大圆边界。
- **日志信号**：`trust.context` 显示 `scriptState=Loaded` 但 `arena=Unbounded`；或刚切阶段时 `activeModule` 跳回首阶段且外圈半径偏大。
- **易踩陷阱**：`BmrAstParser.BuildEffectiveScope` 仅合并显式 `using` 而不沿 C# 词法作用域向上遍历父命名空间；`FormatArenaBounds` 仅在 `BmrArenaKind.Custom` 分支处理 `Cutouts` 且单洞误用无旋转参数的 `CustomDiff`；`MultiBossEncounterScript.ResolveStageByPosition` 在多个同心阶段同时包含玩家坐标时会命中首个阶段。
- **核查不变量**：BMR 作用域合并须按「本命名空间 > 最近父命名空间 > 外层父命名空间 > 显式 using」顺序解析；`FormatArenaBounds` 对任意有界形状的 `Cutouts.Count > 0` 统一输出 `CustomDiff`（单洞零旋转）或 `CustomMultiDiff`（多洞或含旋转）；同心多阶段副本须在 `MultiBossEncounterScript` 禁用歧义坐标回退（`AllowPositionStageFallback => false` 且多阶段同时命中坐标时拒绝盲切）。

### 1.22 纯视觉 VFX 外圈电/毒环 `MapEffect` 与碰撞型 `MapEffect` 的离线审计盲区差异
- **现象特征**：离线 `audit-mapeffects` 与 `audit-arenas` 均未报 `HighRisk`，但副本实战中仍通过 `MapEffect` 开启外圈火/电/水环缩圈（如 `m10ndaringdevils`、`c01ass`、`c02amr`、`d_w1d2_1245`）；或脚本只处理了部分碰撞 `MapEffect` 索引却因布尔 `UsesMapEffect=true` 被误判为 `CoveredByScript`。
- **日志信号**：`dump-mapeffects` 显示对应 Index 为 `AffectsCollision=false` 的 `sgvf_*` / VFX 资产但具备多条 SGB Timeline 状态，且物理碰撞 `audit-arenas` 呈实心地板 `Ok`。
- **易踩陷阱**：允许玩家踏入吃 DoT/即死的外圈特效环通常不带 `CollisionBox(PushPlayerOut)` 或 `BG(ColReplace/ColBox)`；同时 `ExtractClassFeatures` 若漏扫 `ArenaObstacleTracker` 或同文件外置组件类（如 `m4s`），会产生反向误报。
- **核查不变量**：离线审计须区分碰撞型 `HighRisk`、仅覆盖子集索引的 `PartialCoverage` 与非碰撞环形特效 `VfxOnlyWarning` 三类信号；脚本特征提取须同时识别 `TileGridMapEffectComponent`、`ArenaObstacleTracker` 与模块实例化的同文件外置组件类。

### 1.23 常驻无读条顺劈/持久破洞误设短滚动 `EndSec` 诱发 SIPP 原地无限 `Wait`
- **现象特征**：近战躲完机制回归时长期停在 Boss 正面顺劈外缘（或持久破洞边缘）持续扔远程飞刀，即使手动微挪一步后仍立刻退回外缘原地站定。
- **日志信号**：`trust.move.plan` 显示 `hazards=1` 且来源为常驻 `Cleave`（`activeOnlyDuringCast: false`）或持久破洞降级 `Voidzone`；若组件每帧把 `EndSec` 刷为 `nowSec + 1.0~1.5f`，会落入 `AftermathMaxWaitSec`（2.2s）与 SIPP 位图，欺骗求解器输出首段 `Wait` → `SyncRealtimeGuard` 输出 `NeedsMove=false` → `takeover=None` 无限续期冻住。
- **易踩陷阱**：只修单副本或仅调大 `AftermathMaxWaitSec` 无法根治，须把所有无明确结算时刻的常驻/持久危险统一对齐 `Voidzone` 长期视界（`3600f`）。
- **核查不变量**：常驻无读条顺劈（`Cleave.PersistentCleaveDurationSec`）与持久破洞降级危险（`TileGridMapEffectComponent.PersistentBrokenTileDurationSec`）统一使用 `nowSec + 3600f`（有读条顺劈与有限警告格保持真实 `EndSec`）；同时近战超距回归须采用进出双阈值迟滞内收（并在活跃近身危险阻挡内收点时安全解除锁存），避免回归后卡在 `2.83~2.92y` 外缘。见 `Issue399MeleeCleaveReEngageRegressionTests`。

### 1.24 EventObj EAnim/EState 驱动塌板不触发 `DynamicFloorSampler` 重扫与扇形塌区缺失
- **现象特征**：场地外圈扇区/砖块先裂纹预警再塌成空洞（脚本仅声明静态外圈边界，未建模塌板扇区），玩家在塌洞发生数秒乃至十几秒后躲地面圈时被求解器引导走进已塌空洞坠落即死；或站上尚在 5s 裂纹预警期、即将掉落的砖块被困坠落。
- **日志信号**：塌板前后只有 `enc.event` 的 `EventObjectAnimation`（`actionId` 为 `(p1<<16)|p2` 打包值，注意高 16 位 `param1`、低 16 位 `param2`）与场地重置期的 `EventObjectState`，长时间无任何 `MapEffect`/`LegacyMapEffect`；`trust.terrain.diff` 直到很久后首次 MapEffect 才出现，且只报 `restoredCells`；玩家坠亡表现为一帧满血直接 `hp=0`（无任何伤害 `ActionEffect` 命中），死后坐标按恒定水平速度继续漂移数秒才瞬移回出生点。
- **易踩陷阱**：把塌板 EventObj 的 `PosXZ` 当成塌洞圆心发小圆毒池——EventObj 常只是控制器/挂点（位置与真实塌区可能相差十几米甚至反象限），真实塌区几何须以 BMR 对应模块（如 `P1Platforms` 的原点扇形 `AOEShapeCone(20, 45°)` + 固定 `dir` 朝向）或全体队友在预警期的实际避让方位核对；把 EventObj 名称里的 E/N/W 直接对应到世界坐标东/北/西（方向以 `dir` 与实测为准）；接入全量高频 EAnim/EState 后，在冷却期 `!_waveInProgress` 分支误置 `_pendingResampleAfterWave = true` 会被同帧后续 `!_waveInProgress && _pendingResampleAfterWave && !startedNewWave` 立即消费，完全绕过 `MapEffectResampleCooldownSec`（0.75s）造成每次装饰动画两轮全图重扫。
- **核查不变量**：`DynamicFloorSampler.CollectMapEffects` 除 MapEffect 与白名单 `DirectorUpdate` 外，还必须响应 `EventObjectAnimation`/`EventObjectState`；非波次冷却期不得置 `_pendingResampleAfterWave`（波次进行中亦仅在 `canImmediateResample` 时置位），改由 `_delayedVerifyPending` 在 `_delayedVerifyAtSec = max(now + DelayedMapEffectVerifySec, _lastMapEffectResampleSec + MapEffectResampleCooldownSec)` 合并重扫（保留 `_delayedVerifyScheduledAtSec` 时钟回退检测），且延迟校验、波末合并与 `stageChanged` 实际启动 `EnqueueResampleWave` 时同步刷新 `_lastMapEffectResampleSec = nowSec`。脚本按 BMR 扇形几何同时建模：裂纹预警发延迟快照扇形危险（`StartSec = max(now, warnUntil - 0.35f)`，`EndSec = warnUntil`），塌落事件到达（或预警超时未收到塌落包兜底晋升）转 `nowSec` 起、`+3600s` 视界、带 `BlocksKnockbackTransit` 的持久破洞危险；持久破洞 ID 采用 `0x71000000..0x7100001F` 降级地砖 Voidzone 段可同时豁免 `ArenaPhysicsValidator` 的 `script_walkable_but_floor_missing` 告警。生命周期恢复 `OnActorEState` 或 `Reset` 时同步清除，并在第三平台裂纹/塌落或 `AidPurge` 结算时停用旧 P1 顺劈。见 `T07ZurvanMechanicsTests`、`DynamicTerrainIntegrationTests`（含高频 EAnim 节流单测）。

---

## 层 2–3：目标构造、纯库几何与多波求解层

### 2.1 重叠长短读条主轮视界截断
- **现象特征**：短读条与长读条重叠时，玩家先反向跑进长读条死角，或在边缘触发 20–30ms 高频乒乓。
- **日志信号**：刚踩入或离开短读条边缘的帧内，`trust.move.plan` 的 `TargetPoint` 在两个相距很远的点间瞬间翻转。
- **核查不变量**：首轮求解（`allowWave0Relaxation=true`）在无紧迫未满足硬目标时，必须强制覆盖完整联合视界 `nowSec + L0HorizonSafeSec`（`enforceJointHorizon` 须同时透传至 L0、`EvaluateAftermathCandidates`、`CoarseSippPlanner.Search`、`AnalyticRefiner.RefineCorridor/RefinePoint` 与 L2 验收）；确实无联合安全区时再跌落 `TryBuildWave0RelaxedPass`。

### 2.2 多重叠未来波次缺少方向梯度
- **现象特征**：多波降级阶段，玩家在多个等价危险位置之间无法偏向下一波真正安全的象限。
- **日志信号**：Wave 0 逃生方向随机或偏向远离下一波安全区的角落。
- **核查不变量**：`MultiWaveLookahead.EvaluateSingleFutureWaveEscape` 在单步/交替投影无法逃离多重叠未来威胁（如多十字簇）时，在有界场地内须有兜底采样以输出真实距离梯度，避免退化为平顶罚分。

### 2.3 切线拉直等待点违反运动学可达性
- **现象特征**：目标点很远（`dist > 10y`），却突然 `takeover=None`，甚至开疾跑原地罚站。
- **日志信号**：`trust.move.plan` 显示远距目标但 `takeover=None`，玩家坐标长时间静止。
- **核查不变量**：
  - `AnalyticRefiner.RefineCorridor` 的 `canWaitAtAnchor` 必须校验 `dist(anchor, candidate) / effSpeed <= (relT - departT) + 0.05f`，严禁丢弃前段接近路径并把 `Wait` 拉回起点。
  - `HybridAvoidanceSolver` L2 验收的 `arriveSec` 必须计入各航点累计等待时长 `totalWaitRel`。

### 2.4 SIPP / L2 放行晚到或危险格内原地等待
- **现象特征**：临近判定时求解器给出 `Unavoidable` 并让玩家原地站定直到吃死，或规划“等当前 AoE 炸完再迈一步”。
- **日志信号**：`playerMoving=false`、目标距当前位置很近且处于待结算威胁内，直到 `ActionEffect` 命中。
- **核查不变量**：
  - `CoarseSippPlanner.Search` 与 L2 验收须**硬拒绝** `arrivedAfterEarliestThreat`（不可仅靠软罚分）。
  - `CoarseSippPlanner` 在当前节点处于危险格（`IntervalId == 255`）时禁止原地等待危险结束（`maxDepart <= cur.ArrivalTimeSec + 0.05f`）。
  - L2 在 `alreadyMissedSnapshot` 时不得接受起点 `Wait` 计划，应交由 `ComputeEmergencyEscapePoint` 立即移动，并检查应急迟滞是否锁死在微小死区。

### 2.5 贴墙圆的撤离终点仍在圈内
- **现象特征**　角色身处静态圆内，径向出口受边界限制，最后几帧的指引转回圈内。
- **日志信号**　当前帧已进入快照缓冲，预计到达时间不早于 `EndSec`，目标到圆心的距离小于半径。
- **核查不变量**　分开核对当前圆的几何出口与抵达时的危险。常规投影受阻时，侧向出口按跑速检查后续危险。保留限时分摊、移动圆和全场无解时的原有决策。用 `WallCircleEscapeRegressionTests` 和 `WallCircleDispatchTests` 复核。

### 2.6 多座单人塔把唯一踩塔者调去已有人站的塔
- **现象特征**　角色已经站在塔内，走位或位移仍指向另一座塔。连续两轮同一技能时更明显。
- **日志信号**　按每轮读条的结束时间分组，对照 `frame.actors`、`trust.slot.assign`、`trust.slot.rebind` 与 `trust.move.plan`。队友进塔后按塔心坐标追踪剩余目标，检查最后半秒内角色是否在塔边丢失目标。
- **核查不变量**　同轮普通单人圆塔按全队位置分配，排除缺少坐标、禁踩和赶不到的队员。塔的顺序或数量变化时，归属和驻留跟随塔心。原踩塔者仍能进塔或贴边回正时保留目标，只有新补位者需要额外时间余量。换轮后重新分配，指定攻略沿用原策略。见 `SingleSoakerTowerAssignmentTests`、`ThordanAvoidanceTests` 与 `M9nVampFataleTests`。

### 2.7 长读条大范围危险视界截断与双核 `Wait` 承诺失配乒乓
- **现象特征**：(a) 10s+ 覆盖半场/全场的大范围读条开始后前 3–4s 求解器一直输出 `L0Stay`，角色原地不动直到临近截止才起跑；(b) 多波激光/红圈错峰重叠期间，求解器每 ~250ms 在立即走 `L0Analytic` 与原地等 `L2AnalyticRefined(Wait)` 间反复交替，触发 `takeover=None` 原地急停卡死。
- **日志信号**：`CastStarted` 剩余时长 `> 6.8s` 且玩家已在矩形/大圆内部，但 `trust.move.plan` 长时间保持 `L0Stay`；或 `trust.move.plan` 以 ~250ms 周期在 `L0Analytic` 与 `L2AnalyticRefined(takeover=None)` 间来回跳变、角色位移几乎为零。
- **易踩陷阱**：不可无条件拉大所有场景的 `L0HorizonSafeSec`（会破坏 `Wave 0` 降级与法系短步滑步保护）；`ApplyExternalCommitment` 在同步/异步双核间透传承诺时绝不能丢弃 `hasWait` 与 `tier` 标志。
- **核查不变量**：仅对命中当前站位的 `DeterministicStatic` 长读条危险（`6s..MaxLongCastHorizonSec`，默认 12s，且受 SIPP 64-bit 时间位图封顶）动态扩展驻留感知视界，法系仍经 `BuildResult` 的 `TurretHold`/`SlidecastRatchet` 保护不早断条；`TacticalInputSlot` / `MechanicsSolveDispatcher.Snapshot` / `ApplyExternalCommitment` 必须完整透传 `CommittedTargetHasWait` 与 `CommittedTargetTier`，且在已承诺非等待逃生且死线临近时禁止 Aftermath `Wait` 反向抢占急停。

### 2.8 持久危险区（Voidzone）低 `DangerWeight` 在超 64 危险时被最先淘汰
- **现象特征**：场内危险数量密集（或叠加未注册头标/连线洪水）时，角色突然无视已经存在的致命持久毒池/旋风直接穿入。
- **日志信号**：活跃危险接近或超过 `SolverWorkspace.MaxHazards`（64）；被丢弃的持久地面危险 `DangerWeight` 通常 `<= 1.5f`。
- **易踩陷阱**：误以为 `DangerWeight` 用于软目标评分权衡；实际上在 `HybridAvoidanceSolver` 中它仅作 `> 0f` 有效性判断及超 64 危险时的淘汰键（同优先档内低权重先淘汰、同权重按更晚 `StartSec`）。
- **核查不变量**：`Voidzone` / `VoidzoneComponent` 默认与兜底权重为 `5.0f`，`HybridAvoidanceSolver` 超 64 淘汰时优先保留当前活跃/迫近危险（`StartSec <= nowSec + 2.0f`）高于远期危险（`> nowSec + 2.0f`），同档再按 `(DangerWeight desc, StartSec asc)` 排序；脚本仍应为致命持久地面危险配置足够高的权重，并同步排查 **1.16** 消除异常头标洪水源头。

### 2.9 逐个击碎的多波顺序掩体塞入单一无序 `LineOfSightShelterSpec`
- **现象特征**：需要按顺序逐波躲避并击碎的掩体机制中，求解器跳过距离玩家更近、即将生效的下一波掩体，转而走向更远或更深的后续掩体。
- **日志信号**：多颗掩体同时处于同一 `LineOfSightShelterSpec`；目标点落在非当前波掩体后方阴影深处，而更近的当前波掩体后方明明安全可达。
- **易踩陷阱**：`SignedDistanceLineOfSight` 对所有掩体取并集 `MathF.Max`，且 `LineOfSightBlocker` 无波次/优先级字段；`EmitLineOfSightEscapeCandidates` 虽按玩家距离排序，仍会把全部掩体候选点交给求解器，最终可能因距原点更近或阴影更宽而舍近求远。同时须确认「同时生效的静态多掩体」不应误改。
- **核查不变量**：读条期间按顺序击碎的多波掩体应按击碎顺序/真实单波施法逐波提交当前排有效掩体（并将后续波次留待前排销毁后激活），移除已碎掩体时兼顾实体 ID 与坐标匹配以防残留假掩体。

### 2.10 `Unbounded` 场地 `LearnedDeathwall` 调度空闲早退与环境 DoT 被普攻误抑制
- **现象特征**：在无界场地（`arena=Unbounded`）踩入外圈电/火/毒环吃到 `感电 (288)` 等环境 DoT 后，即使 AoE 已经结束，角色仍原地站定不回安全区，或法系不打断读条撤出。
- **日志信号**：`StatusApplied` 显示 `actorId=0`（环境源）的场边 DoT，但 `RuntimeDeathwallLearner.HasLearnedBounds` 仍为 `false`；或已学出 `LearnedDeathwall` 后，在 `hazards=0` 的帧内 `MechanicsSolveDispatcher` 直接短接输出 `L0Stay`。
- **易踩陷阱**：(a) `RuntimeDeathwallLearner.IsBoundaryDotStatus` 与离线 `DeathwallMiningOptions` 漏收 `288`（感电）等 Lumina 标准场边 DoT 族 ID；(b) 单人本/主坦每 1–3s 都在吃平 A，`hasRecentEnemyAttack`（1.5s 窗）与单帧边沿触发 `gainedNewDot` 叠加会永久吞掉环境 DoT 学习；(c) `MechanicsSolveDispatcher` 的 `playerWithinArena` 与 `HybridAvoidanceSolver.BuildResult` 仅检查 `domain.Arena` 而漏判 `domain.LearnedDeathwall`。
- **核查不变量**：环境源（`SourceObjectId == 0`）边界 DoT 通道不受普通敌方普攻/技能窗口阻断，并在持续受 DoT 滞留外圈时允许按冷却周期重触发收紧；`MechanicsSolveDispatcher` 的空闲早退与 `HybridAvoidanceSolver.BuildResult` 的紧急断条判据必须同时检查 `domain.Arena` 与 `domain.LearnedDeathwall`。

### 2.11 静态延迟快照 AoE 在激活缓冲窗前误施单调远离约束导致穿集群绕大圈
- **现象特征**：全队在场中集中诱导多颗重叠黄圈（如核心熔毁 `50041`）后再向八方分散时，角色先朝八方点的反方向跑出黄圈再绕大弧线折返，导致赶八方时间紧张。
- **日志信号**：`trust.move.plan` 首帧目标点朝向与强制八方槽位方向相反（顺着中心黄圈集群外法线弹出），随后走大弧线；对应地面圈 `StartSec - SnapshotCushionSec > nowSec` 尚未激活，且脚下位置被其他偏移黄圈覆盖。
- **易踩陷阱**：若在 `AnalyticRefiner.IsSegmentClear` 对所有 `delayedOccupiedMask`（含尚未进入快照缓冲窗的静态未来 AoE）从 `t = 0` 起强检单调远离，会比「起点在圈外、激活前直穿」更严苛；同时脚本对延迟地面圈若把 `StartSec` 过早提前（如 `endSec - 1.10s`），也会叠加提前封死直穿走廊。
- **核查不变量**：`AnalyticRefiner.IsSegmentClear` 仅对滑步、动态移动/旋转危险以及已进入快照缓冲窗（`evalSec >= h.StartSec - cfg.SnapshotCushionSec`）的静态延迟危险施加单调远离，激活缓冲窗前允许步行先穿出集群，同时保持 `h.StartSec` 精确插值点与 `[activeStart, EndSec]` 全程安全脱出不变量。见 `DelayedHazardPreActiveCrossingRegressionTests`。

### 2.12 常驻无读条追踪顺劈的 `StartSec` 与离散快照死线混淆（`alreadyMissedSnapshot` 误判 vs 伪造未来 `StartSec` 回归）
- **现象特征**：非主目标在开场或站位微调时进入/擦进常驻追踪顺劈扇形，若常驻顺劈用 `StartSec = nowSec` 而无额外语义标记，会因 `EvaluateHorizonMinSdf` 的 `threatSec = max(nowSec, StartSec)` 落在快照缓冲窗内而触发 `alreadyMissedSnapshot`，给出 `Unavoidable`、`NoSolution`/`Unreachable` 与 `survival` 疾跑、紧急目标跳变。
- **日志信号**：`trust.move.plan` 在顺劈追踪帧出现 `kind=Unavoidable, urgency=10, topHazardActionId=<常驻Cleave>`，`trust.sprint.plan` 出现针对顺劈的 `reason=survival` 疾跑请求。
- **易踩陷阱**：为绕开 `alreadyMissedSnapshot` 在组件层伪造滚动 `StartSec = nowSec + lead`（如 2.5s）会造成三类全仓共享层回归：① `AnalyticRefiner`/`CoarseSippPlanner` 按 `StartSec - SnapshotCushionSec` 把激活前时间标为可通行，短路径（`< lead - cushion`）直接横穿实时顺劈，`SyncRealtimeGuard` 的 0.30s 迫近护栏也不触发；② 炮台法系 `slackSec` 为正且永不衰减，命中 `CanDelayMoveForKnownNextCast` 在常驻顺劈内无限 `TurretHold` 开读条（非炮台读条 `holdingNonEmergencyCast` 也推迟离场）；③ `TryBuildWave0RelaxedPass` 的 `wave0CutoffSec <= now + 1.5 < StartSec` 把实时顺劈降级进 `futureHazards` 丢弃出 Wave 0 硬障碍。同理普通 `Voidzone` 不应被连带改成此语义。
- **核查不变量**：非读条常驻顺劈（`Cleave` `activeOnlyDuringCast: false` 的非读条分支）保持持续障碍约定 `StartSec = world.NowSec`、`EndSec = nowSec + 3600s`，并显式标记 `HazardSpec.IsContinuousAvoidance = true`（透传至 `HazardPrimitive.IsContinuousAvoidance` 与 `HazardGeometrySoa`；有读条顺劈和普通 `Voidzone` 默认 `false` 不受影响）。求解层中：`EvaluateHorizonMinSdf` 对 `IsContinuousAvoidance` 仍计 `minSdf` 但不贡献离散快照 `earliestThreatSec`（三处 `alreadyMissedSnapshot` 因此豁免，L0/L2 正常返回 `L0Analytic`/`L2AnalyticRefined`）；`BuildResult` 在玩家起点处于活跃常驻规避危险内且 L0/L2 已求得 `planNeedsMove` 脱出路径、且**无并发紧迫离散死线**（`!hasUrgentDiscreteDeadline`：`slackSec >= 0`、`wantSprint == false`、读条可等待且不越已学致死墙；`wantSprint` 本身始终按正常规则计算不额外压制）时统一输出 `PlannedInstant`（`NeedsMove = MovePermittedNow = true`、`TimeUntilMandatoryMoveSec = 0`、`MustInterruptCast = false`、非 `Unavoidable` urgency，纯常驻顺劈 `effectiveDeadlineSec` 为 `+Infinity` 时 `Comfortable`），既立即撤离并禁起新读条，又不触发 `NoSolution`/`EmergencyBreak`/`survival` 疾跑；若并发紧迫离散 AoE/紧迫硬目标/越致死墙，则保留原正常 `EmergencyBreak`/`MustInterruptCast` 与 `WantSprint`/`SprintRequired`。脚本通过 `CleaveComponent.Enabled` 在第三平台裂纹/塌落或 `AidPurge` 后关闭残留 P1 顺劈。见 `Issue432PersistentCleaveTests`。

### 2.13 场边障碍物占住了寻路格中心
- **现象特征**　角色向平台边缘移动，或停在箱子旁吃到射线，场内仍有时间绕到安全区。
- **日志信号**　`trust.move.plan` 在读条结束前已给出贴边的 `Unavoidable` 目标。用 `frame.actors` 和同波读条坐标重现，比较格中心与 `ClampWalkable` 修正后的实际落点。
- **易踩陷阱**　扩大外框会抵消玩家的安全距离。仅按格中心排除障碍会封死窄缝，仅按格子外接圆判定又会让整格都被箱子盖住的路线耗尽重试次数。等距采样可能漏掉两点之间擦过的箱角。
- **核查不变量**　场地取实际边界并保留内缩。先将格子裁到场内，再排除整格被挡的路线。检查线段到矩形障碍的最短距离，并按实际落点检查危险和目标约束。复测窄缝、双向射线、60 帧和受限重算，见 `Issue469ProjectedLandingTests`、`Ex74MechanicsTests`。

---

## 层 4–5：轨迹封装、实时护栏、离散位移与执行提示层

### 4.1 携带救命位移的短距保底计划被提前过期或误熔断
- **现象特征**：已有可用救命位移且目标安全，但技能始终没有被提交。
- **日志信号**：`trust.move.plan` 在极短时间内反复切换，`trust.guard.fallback` 出现 `ImminentHazardReflexFallback` 或 `LateCommitMismatch`。
- **核查不变量**：
  - `TacticalPipelineKernel` 在 `res.PlannedMobility.HasAction` 时，须保证末段 `DepartAtSec` 至少覆盖 `max(startSec + 0.5f, ExecuteAtSec + 0.5f)`，避免短距保底步行计划在下帧立即过期。
  - `SyncRealtimeGuard` 的 `IsLateCommitSpliceCompatible` 与 `ImminentHazardReflexFallback` 判定中，当存在 `PlannedMobility.HasAction && IsSurvivalMandatory` 且 `LandingPosXZ` 安全（且偏差仍在 `MaxTrackingDeviationYalms` 内）时须放行，避免在 `MobilityFsmSystem` 提交前丢弃救援计划。

### 4.2 `Unavoidable` 危局未推荐安全队友传送
- **现象特征**：步行已无法脱险（`Tier == Unavoidable`），安全队友在技能射程内但传送推荐为空或增益不足未触发。
- **日志信号**：`RecommendedTeleportAllyObjectId == 0` 或 `TeleportGainYalms` 为负。
- **核查不变量**：`WorldHintsAndEdgeLogSystem.BuildHintsContext` / `TrySelectRecommendedTeleportAlly` 在 `Tier == Unavoidable` 且步行目标本身不安全时，不应因短距门槛跳过推荐，也不能按「步行距 − 队友距不安全目标」得出负收益而扼杀救援。

### 4.3 高速位移 / 外部干扰引发护栏频繁回退
- **现象特征**：执行位移技能或受到击退后短时间内连续触发 `trust.guard.fallback`。
- **日志信号**：密集出现 `TrackingDeviationFallback`（偏离原步行轨迹）、`LateCommitMismatch`（晚落地拼接超容差）或 `ImminentHazardReflexFallback`。
- **核查不变量**：排查滑行/位移窗口与轨迹重建时机，先确认是否是上层规划错误诱发了多余的紧急位移（如 2.1）。

### 4.4 离散位移可用性五门核查顺序
排查「救命位移为何没放」时，按以下顺序逐门检查，避免跳步漏看：
1. `CombatObjectiveBuilder.BuildMobilityOptions` / `CollectSafeAlliesForMobility`（射程、安全窗、`IsSurvivalOnly`）
2. `MobilityEdgePlanner.ValidateDisplacementKinematics`（`SlideDash` 全程清障、`landSec` 早于死线缓冲）
3. `TacticalPipelineKernel` 轨迹保活（见 4.1）
4. `SyncRealtimeGuard` 接管与防误熔断（见 4.1）
5. `WorldHintsAndEdgeLogSystem` 推荐提示 / `MobilityFsmSystem` 提交门控

### 4.5 对敌位移的目标与落点
- **现象特征**　禁打时仍请求对敌位移，或后跳落点与预期方向相反。
- **日志信号**　对照 `trust.context`、位移目标、施放距离和 `sched.submit.fail`。
- **核查不变量**　对敌位移遵守当帧禁打规则。后跳按目标距离检查射程，按远离目标的固定距离计算落点。执行前按当前目标重算落点。无界场地已有采样时，滑步只能落在已确认且可达的地面上。

### 4.6 持续移动早于本人状态结束
- **现象特征**　读条后角色已经走动，最后一小段却停下并冻结。
- **日志信号**　对照本人获得和移除状态的事件、移动执行回执、坐标及冻结起点。单看 `L0Stay` 无法确认最终是否移动。
- **核查不变量**　读条可用于预告，持续时间需覆盖本人状态。其他队员的获得与移除不能改变本人的提示。分别验证事件早到、丢失、重复快照、过期和重置。见 `ValigarmandaFreezingTests`。

### 4.7 短距离返场误交疾跑
- **现象特征**　刚越出场地或被机制拖过队友区域就交了疾跑，数帧后走位计划结束。
- **日志信号**　对照 `trust.context` 的场地边界和 `trust.move.plan` 的起点与目标点，核对 `trust.sprint.plan` 的 `ttiSec` 与 `sched.submit.ok`。危险区数量为零时仍需查限时目标和场边伤害。
- **核查不变量**　越界要立即动身，疾跑按实际威胁或目标时限判断。分配区域按本人归属和落地状态启用。同步与异步路径均需验证。见 `SprintSchedulingWiringTests`。

### 4.8 读条快结束时的短步打断施法
- **现象特征**　角色只挪了一小步，随后重新施放同一技能。
- **日志信号**　对照 `cast_interrupted` 的 `cause`、自动和手动移动帧数、剩余读条时间，与前几帧 `trust.move.plan` 的接管状态和距离。区分走位计划与实际起步。
- **核查不变量**　进入滑步窗口后，只有读完仍能安全走到、且下一次公共冷却前能停稳时才延后短步。检查当前危险、紧急断条和多步路线仍可及时起步。用 `SlidecastPhysicsP1ATests` 核实上一帧的移动也已停下。

### 4.9 非接管态（`controlMovement=false`）下 `SyncRealtimeGuard` 仍触发护栏回退与多余同步重解
- **现象特征**：仅辅助/非接管模式（手动走位）下，战斗日志仍按高频刷出护栏回退告警，并伴随大量不必要的同步重解开销。
- **日志信号**：`controlMovement=false` 期间密集出现 `trust.guard.fallback`（`LateCommitMismatch` / `TrackingDeviationFallback`），耗时远低于计算预算却频繁清空 `_activePlan` 回落 `SolveSync`。
- **易踩陷阱**：切忌为了消噪而在 `controlMovement=true` 接管态下放宽真实轨迹偏离或晚落地护栏阈值；真正根因是护栏/调度层未区分接管与辅助语义。
- **核查不变量**：调度层向 `SyncRealtimeGuard` 透传接管语义——非接管态下按当前手动站位平滑重规划而不报 `LateCommitMismatch` / `TrackingDeviationFallback` 异常与无效回退计数；接管态下保持全部真实护栏保护不变。

### 4.10 脱战后长时间停在走廊，防卡时间没有累积
- **现象特征**　副本处于 `RunningNode`，角色离目标尚远，Navex 空闲且角色不动。
- **日志信号**　连续快照中 `takeoverActive=false`，移动权仍为 `MicroSolver`，`MicroHoldClear` 的保持时间反复刷新，防卡剩余时间接近上限。
- **核查不变量**　区分当前走廊探针、动态地格及相邻落点的可达性。全图格数无法证明脚下是否受阻。无战斗、危险和强制约束时检查残留计划能否退让给已核验路径，同时验证无法确认落点、隔墙及重新进战时的保护。

---

## 层 6：受击追踪与复盘层

### 6.1 友方宠物与有益 Buff 误报意外受击
- **现象特征**：战斗中无明显伤害却频发 `trust.hit.unplanned`（`status_only` / `status_applied`）。
- **日志信号**：源实体为队友召唤物/宠物，或应用的是增益类状态。
- **易踩陷阱**：`MemApiCombatFrameSnapshotSource.GetCategory` 会把**不可选中敌方 Boss 辅助实体**也标为 `CombatEntityCategory.Friendly` / `IsHostile == false`！**严禁**按 `Category == Friendly` 或 `IsHostile == false` 过滤，否则会漏报真实机制伤害与易伤。
- **核查不变量**：
  - 仅按 `OwnerObjectId` 归属玩家/小队、`Category == PartyMember` 与 `IMemApiData.GetStatusCategory(statusId) == 1`（有益 Buff）过滤。
  - `MechanicsUnplannedHitTracker` 存在**两个** `ObserveFrame` 重载（在线帧版与复盘帧版），任何过滤规则修改必须两边同步更新。

### 6.2 成功回避凝视后仍记录受击
- **现象特征**　结算时朝向安全，玩家未受伤也没有新增负面状态。
- **日志信号**　`trust.hit.unplanned` 将对应凝视的零伤害效果记为受击。
- **核查不变量**　按施法者、动作和结算时间匹配凝视，区分正视与背对要求。`CastFinished` 可能早于效果回执。实际伤害与负面状态独立记录。

### 6.3 全盾吸收零伤害命中误记为 `status_only`
- **现象特征**：玩家套盾吃下距离衰减全屏或普通技能，`damage=0` 且未获得任何负面状态，却被记为 `trust.hit.unplanned`。
- **日志信号**：`hitKind="status_only"`、`damage=0`，且同帧及短窗内无对应敌方负面 `StatusApplied`。
- **核查不变量**：`ActionEffect` 零伤害命中仅在属于未规避凝视（`cast.HasGaze`）或同帧伴随敌方非有益 `StatusApplied` 时才按 `status_only` 记账；延迟抵达的负面状态由 `StatusApplied` 分支独立准确捕获。

---

## 新增条目模板

追加新模式时复制以下结构，聚焦可跨副本复用的不变量而非单个技能流水账：

```markdown
### X.Y <通用故障模式名称>
- **现象特征**：<用户或日志里看到的典型症状>
- **日志信号**：<关键事件名、字段值或时间关系>
- **易踩陷阱**：<可选，容易误改或漏改的边界>
- **核查不变量**：<通用修复原则与对应模块>
```
