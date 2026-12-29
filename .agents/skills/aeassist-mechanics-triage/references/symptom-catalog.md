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
- **现象特征**：无脚本副本中，长射程直线/扇形/月环（`EffectRange > 44`）漏发危险区；缺 `DonutInnerRatio` 且 `XAxisModifier == 0` 的月环内圈估值失真；不可躲避圆形预警（距离衰减 `OmenId=27`、陨石/视野阻挡 `OmenId=181`、踩塔/流星 `OmenId=487`）把玩家推向场地外缘；或 7.x 分摊头标（`318`/`527`/`719`）及其对应点名目标圆被当成躲避圈。
- **日志信号**：`trust.context` 为 `scriptState=None`、`arena=Unbounded`；`enc.event` 中 `CastType=10/12/13` 且 `EffectRange=60–100` 的技能在 `trust.move.plan` 中 `hazards=0`；或 `Headmarker 318/527/719` 触发反向远离分摊队友。
- **易踩陷阱**：放宽 `EffectRange` 上限时切忌一并放宽 `CastType=2/5/7` 满圆上限（否则全屏 AOE 又被当成可躲避大圆）；月环内半径缺省兜底必须只在 Omen 未解析出 `DonutInnerRatio` 且 `XAxisModifier <= 0` 时生效，不得覆盖 Omen 比例或显式 `XAxisModifier`；严禁硬编码 `TerritoryId`/`ActionId`。
- **核查不变量**：`AutoHazardSensor` 允许长射程方向性/月环（`CastType 3/10/13` 限 `100y`，`4/11/12` 校验 Omen/白名单与窄半宽）；`CastType=2` 过滤通用非躲避圆形 `OmenId`（`27`/`181`/`487`）；月环在缺 `DonutInnerRatio` 且 `XAxisModifier <= 0` 时使用保守内径兜底（`min(range*0.45, 5y)`）；通用分摊头标（`62`/`161`/`305`/`318`/`527`/`719`）既不发躲避圆，也将携带者在短窗内记为分摊宿主以抑制指向该宿主的 `AllyOwnedDynamic` 点名圆。

### 1.9 动态地面采样器漏扫与无界场地防坠崖缺口
- **现象特征**：(a) 同中心有界场地发生形状/半径/挖洞变更，或副本仅通过 `DirectorUpdate 0x8000000D` 切换地貌（无 `MapEffect`）时，旧 `DynamicFloorGrid` 残留不刷新；(b) 无界场地 4-邻域 BFS 漏探正方形/圆形凸角外侧对角格（保持 `Unknown`），叠加无界 `Unknown` 乐观放行或应急逃生未约束到已探明 `Walkable`，导致角色从场边或角落坠崖；(c) 本地玩家阵亡帧早退跳过 `RuntimeDeathwallLearner.Observe`，导致即死边界学习器对自身摔死完全失明；(d) 30y 无界全屏自动圆在 `distToEdge > 8y` 时穿透无界过滤把人推出场外。
- **日志信号**：`enc.event` 出现 `DirectorUpdate`（`ActionId=0x8000000D`）后无 `trust.terrain.diff`；`trust.context` 呈 `arena=Unbounded` 且角色持续沿场边向外移动直至 `IsDead=true`；死亡后 `RuntimeDeathwallLearner.HasLearnedBounds` 仍为 `false`。
- **易踩陷阱**：监听 `DirectorUpdate` 必须按通用地形相关命令白名单过滤（如 `0x8000000D` 场地/环境切换、`0x40000001`/`0x40000006` 屏障开关），切忌放行高频非地形命令（如 `0x8000000C` 副本量谱心跳或 `0x80000027` 音效指令），否则每战触发数十次无谓重扫。
- **核查不变量**：`DynamicFloorSampler` 对有界场地比对几何指纹（含 `Kind`/中心/参数/旋转/顶点/洞），同中心变形即时触发重扫；`CollectMapEffects` 接纳通用地形 `DirectorUpdate`；无界 `Walkable` 扩展采用 8-邻域探测以封死对角悬崖角（`Blocked` 不外扩）；`EncounterPerceptionPipeline` 在 `isDead` 早退前仍须向 `RuntimeDeathwallLearner` 上报本地玩家死亡边沿，并收紧无界自动全屏圆过滤阈值为 `r >= 24y` 且 `distToEdge > 8y`。

### 1.10 开发态 `Output/<Config>/Packs/_official/` 资产漂移导致 `scriptState=None`
- **现象特征**：仓库 `data/packs/_official/global/duties/manifest.json` 已收录目标副本且脚本完备，真机战斗日志 `trust.context` 却仍报 `dutyKey=- scriptState=None arena=Unbounded`，且 `trust.load`/`trust.compile` 计数为 0。
- **日志信号**：对比 `data/packs/_official/global/duties/manifest.json` 与 `Output/<Config>/Packs/_official/global/duties/manifest.json` 出现副本条目缺失或时间戳/哈希落后；或 `manifest.json` 声明 `hasCustomScript=true` 但对应 `duties/<dutyKey>/scripts/*.cs` 缺失；或 `pack.json` / `index/` 哈希与文件不一致（`pack-entry-invalid`）。
- **易踩陷阱**：运行时只读 `Packs/_official`（开发布局 `Output/<Config>/Packs/_official` 优先于源码 `data/packs/_official`，无旧 `Duties/` 回退）；仅改 `data/packs/_official/{global,duties}/` 未重跑 staging/构建或未重建 `pack.json` + `index/` 索引会导致新脚本在真机不生效。
- **核查不变量**：真机出现 `scriptState=None` 时第一步核对 `Output/<Config>/Packs/_official/`（及 `%AppData%\XIVLauncherCN\pluginConfigs\AEAssist4\Packs\_official\` 若有）与 `data/packs/_official/` 是否同步、`pack.json` 与 `index/` 哈希是否匹配；`EncounterHost` 在目录缺失、首次加载、副本未收录与 `HasCustomScript=true` 但脚本文件缺失时必须输出明确诊断日志（并将缺文件态置为 `Failed` 而非静默 `None`）。

### 1.11 矩形提前结束或半场随事件顺序翻转
- **现象特征**　矩形向后延伸的长度随战斗时间增长，或同波事件换个顺序后安全侧互换。
- **日志信号**　矩形的 `StartSec` 为 0，`Param3` 却与结算秒数相同。同波施法者本体位于同侧，技能落点分布在中线两侧。
- **核查不变量**　用非零战斗时间核对 `HazardSpec.Rect` 的起止时间和反向长度。区分决定半场的施法者位置与每个圆的落点，正序、反序和缺失施法者坐标分别验证。见 `DutyRectangleSnapshotTests`。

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

---

## 层 6：受击追踪与复盘层

### 6.1 友方宠物与有益 Buff 误报意外受击
- **现象特征**：战斗中无明显伤害却频发 `trust.hit.unplanned`（`status_only` / `status_applied`）。
- **日志信号**：源实体为队友召唤物/宠物，或应用的是增益类状态。
- **易踩陷阱**：`MemApiCombatFrameSnapshotSource.GetCategory` 会把**不可选中敌方 Boss 辅助实体**也标为 `CombatEntityCategory.Friendly` / `IsHostile == false`！**严禁**按 `Category == Friendly` 或 `IsHostile == false` 过滤，否则会漏报真实机制伤害与易伤。
- **核查不变量**：
  - 仅按 `OwnerObjectId` 归属玩家/小队、`Category == PartyMember` 与 `IMemApiData.GetStatusCategory(statusId) == 1`（有益 Buff）过滤。
  - `MechanicsUnplannedHitTracker` 存在**两个** `ObserveFrame` 重载（旧版与复盘版），任何过滤规则修改必须两边同步更新。

### 6.2 成功回避凝视后仍记录受击
- **现象特征**　结算时朝向安全，玩家未受伤也没有新增负面状态。
- **日志信号**　`trust.hit.unplanned` 将对应凝视的零伤害效果记为受击。
- **核查不变量**　按施法者、动作和结算时间匹配凝视，区分正视与背对要求。`CastFinished` 可能早于效果回执。实际伤害与负面状态独立记录。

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
