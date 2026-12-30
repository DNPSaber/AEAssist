# 机制引擎自动感知边界与组件映射手册

> 供 `aeassist-duty-mechanics-authoring` Skill 的 Step 2 / Step 4 / Step 5 查表使用。所有判定条件、签名、默认值与行号均核实自当前仓库源码及三本试点（`m01nbiackcat` / `d07smileton` / `t04zelenia`）实测经验。

---

## 1. `AutoHazardSensor` 自动覆盖 vs 必须手写判定树

源码依据：
- `src/AEAssist4/Modules/Mechanics/AutoHazardSensor.cs`
- `src/AEAssist4/Modules/Mechanics/AutoHazardSensor.Geometry.cs`
- `src/AEAssist4/Modules/Mechanics/EncounterPerceptionPipeline.cs`
- `src/AEAssist4/Modules/Mechanics/EncounterPerceptionPipeline.Helpers.cs`
- `src/AEAssist4/Framework/MemApi/MemApiData.cs`

### 1.1 已零脚本自动处理（仅当未进入三桶归属时生效）

| 通道 | 精确准入与过滤条件 | 源码位置 |
|---|---|---|
| **施法者准入** | `Category == Hostile`，或不可选中且非小队成员的 `Friendly BattleNpc`（隐形辅助实体）；且 `IsDead != true && IsCasting == true && CastActionId > 0` | `AutoHazardSensor.cs:229-243, 357-373` |
| **几何白名单** | 仅 `CastType ∈ {2,3,4,5,7,8,10,11,12,13,14}`；`CastType 8` 要求 `0 < XAxisModifier*0.5 <= 15` 或 `0.5 < EffectRange <= 44`；其余要求 `EffectRange > 0.5` | `AutoHazardSensor.Geometry.cs:10-22` |
| **圆形上限与 Omen 过滤** | `CastType 2/5/7`（`5` 加 `hitboxRadius`）要求 `< 50y`；跳过 `OmenId ∈ {27, 487}` 与 `OmenId == 181 && r >= 30y`；无 Omen 且非 `TargetArea` 的 `CastType 2/5` 要求 `< 30y` | `AutoHazardSensor.Geometry.cs:24-40`；`AutoHazardSensor.cs:706-708` |
| **扇形/月环/直线/十字** | `3/13` 满圆受 `< 50y` 限制；`3/10/13` 射程上限 `100y`；`4/11/12` 射程 `> 44y` 时须有 Omen/在线白名单且半宽 `<= 15y` | `AutoHazardSensor.Geometry.cs:43-63` |
| **原点与朝向** | `CastType 10/11/12/13/14` 在自目标/无目标或 `TargetArea` 时取 `CastLocation`；**`CastType 3/4` 忽略自目标 `CastLocation` 锚定施法者本体**；`CastType 2/7/8` 若非定点锁定玩家自身则跳过防追逐死循环；`CastType 10` 内径顺序：`DonutInnerRatio * r` → `XAxisModifier` → `min(0.45*r, 5.0)` | `AutoHazardSensor.Geometry.cs:111-432` |
| **延迟快照与穿尾** | `StartSec = max(now, rem - 0.35)`；`CastRemainingMs == 0` 按 `0.25s` 保活；读条消失但未结算且 `LastRemainingSec <= 0.65s` 进穿尾缓冲（封顶 `+0.35s`） | `AutoHazardSensor.cs:245-248, 297-315, 599-650`；`Geometry.cs:141-142` |
| **自动凝视（Auto-Gaze）** | 仅 `Action.VFX.RowId == 25u && actionId is not (27503u or 33626u)`；输出朝施法者 `±45°` `ForbiddenFacingArc` + `KinematicsSpec(Gaze)`；无界场地裁掉距玩家 `> max(50, EffectRange) + 40` 的远距施法者 | `MemApiData.cs:561`；`AutoHazardSensor.cs:259-269, 1085-1131` |
| **通用头标/分摊/连线** | **现为 `suppressGenericEventHazards: false`（三桶逐 ID 精确抑制，不再有脚本即全关）**；仅 `InCombat != false` 生效。跳过非危险头标 `136u/225u`。通用圆形分摊 `62,93,100,161,305,316,317,318,542,543,545,590,608,659`、直线分摊 `525,527,568,719` → 自动注入软目标 `StackOnAlly`（`Weight=5, IsMandatory=false`）。其他头标默认非自身 `5y/5s` 避让圆；其他连线仅物化敌↔友（不含玩家自身）半宽 `2y/6s` 胶囊墙；`MapEffect` 仅自带 `EffectPositionYalms` 时出 `6y/4.5s` 圆 | `EncounterPerceptionPipeline.cs:633, 651-656`；`AutoHazardSensor.cs:406-528, 681-699, 800-916` |
| **无界/全屏后置过滤** | 仅过滤 `HazardSourceKind.AutoCast && Circle`（**绝不过滤脚本声明危险**）：有界覆盖全场地丢弃；无界按 `learnedDeathwall` → 闭合 `DynamicFloorGrid` → 回退阈值（`r>=30 && 距边缘>12`）丢弃 | `EncounterPerceptionPipeline.Helpers.cs:20-126` |

### 1.2 必须由脚本显式实现的盲区（重点踩坑）

1. **`Omen 638/639/640`（`hori_trap_o1v` / `hori_2trap_o1v` / `hori_3trap_o1v`）踩塔未豁免**（Phase 3 `t04zelenia` 实测 P0 踩坑）：`AutoHazardSensor.IsNonAvoidableCircleOmen` 目前仅豁免 `27`/`487`，**不豁免 `638/639/640`**，未脚本化时会把 1/2/3 人塔当危险圆远离导致团灭！扫描 `dump-actions` 时凡 Omen 路径含 `trap` / `tower` 必审查并改用 `TowerComponent`。
2. **`CastType == 6`（含 `targetArea=True`）不在白名单**：如 `t04zelenia` `43084/43085`（王国霹雷内圆/月环）与 `43101/43102`（王国暴雷 `Omen 647`），全部会被传感器丢弃，必须显式 `SimpleAoeComponent`。
3. **无读条 / 无 Omen / `CastType == 1` 顺劈与瞬发持续圈**：如 `d07smileton` `26422/26423/26424`（面像无 Omen 诅咒直线）、`t04zelenia` `43058–43063`（`castSec=0` `Shock` 落圈）、`43126`（神圣破）、`43129`（破灵之剑）。
4. **偏置直线 / 缺失 Omen 的双向直线与大月环**（`CastType 3/4` 不吃自目标 `CastLocation`；缺 `DonutInnerRatio` 回退 `min(0.45*r, 5.0)`）。
5. **多波 / 延迟 / 旋转 / Exaflare / 同心环 / 追踪 / 旋风 / 分身复读 / 4×4 碎砖**。
6. **Headmarker 精准分摊/分散/死刑/追击**与 **Tether 拉断/接线/好坏双线**（通用传感无法区分半径与职能语义）。
7. **Knockback / DrawIn / Gaze（非 VFX=25 或反向直视）/ ForcedMarch / ThinIce / StayMove / Misdirection**。
8. **MapEffect 地板格/机关（无坐标字段）/ 精确 `ArenaBounds` / 多岛 / 掩体 LoS / 转火 / 无敌 / 定向招架 / 距离衰减（Omen 27）**。

### 1.3 三桶归属与防冲突不变量

- **三桶注册**：`EncounterModule.Emit` 自动调用每个组件的 `RegisterOwnedIds(sink)`：`RegisterOwnedActionId` / `RegisterOwnedHeadmarkerId` / `RegisterOwnedTetherId`。
- **`EcsEncounterModule` 现状（Phase 2 已修复）**：`EcsEncounterModule.Emit`（`EcsEncounterModule.cs:160-165`）现已同时注册 `OwnedActionIds`、`OwnedIconIds` 与 **`OwnedTetherIds`**（`MechWorld.RegisterOwnedTetherId`）。
- **勿过度吞圈**：带清晰 Omen 且无需特殊处理的普通 AoE（如 `t04zelenia` `43074/43092/43117`、`m01nbiackcat` `37642–37646`）**刻意不进三桶**，继续交给 `AutoHazardSensor` 自动跟踪。
- **显式 `actionId:`**：`HazardSpec.*` / `SubmitFutureHazard` / `CombatHintSpec` 务必传 `actionId:` 供日志归因与去重。
- **延迟快照 `StartSec`**：瞬时 AoE 用 `MathF.Max(world.NowSec, endSec - 0.35f)`；持续地面障碍（毒池/坑洞）用 `world.NowSec`。
- **头标目标权威性**：`OnEventIcon(in actor, iconId, targetEntityId, nowSec)` 中 **`actor` 可能是队友或 Boss**，一律取 `targetEntityId`！

---

## 2. 三类脚本模板选型矩阵

| 基类 | 适用场景 | 生命周期与要点 |
|---|---|---|
| **`EncounterModule`** | 单 Boss / 单阶段（或状态机多阶段）8p 讨伐、团本首选 | 常驻池（`ActivatePersistentComponent`）跨转阶段保留，阶段池（`ActivateStageComponent`）转阶段卸载；16 槽 `SetArenaModifier/ClearArenaModifier`；私有 `RunState`；派发 25+ 类事件 |
| **`MultiBossEncounterScript`** | 4p 迷宫（3 Boss）及同区多场地副本首选 | `RegisterBoss(module, bossDataId(s), triggerBounds?)`；仅活跃 Boss 接收事件派发；256 位完成掩码；缓存 `TriggerBounds.ToArenaBounds()`（含 `2y` 滞回） |
| **`EcsEncounterModule`** | 数据驱动蓝图（`DutyEcsBuilder` + `MechWorld` S1–S8 管线） | 继承 `EncounterModule`，可混搭组件；**Phase 2 已补齐 `OwnedTetherIds` 注册**（`FrameIngestSystem.Run` 每帧清空，需在组件 `RegisterOwnedIds` 或覆写 `Emit` 中注册） |

---

## 3. 常用零分配组件核实签名与关键不变量

> 构造签名均省略首个固定的 `EncounterModule module`。所有参数与默认值核实自 `src/AEAssist4.Mechanics/Components/`。

### 3.1 基础 AoE / 场地 / 掩体
| 组件 | 构造关键参数与默认值 | 归属 / 坑点与不变量 |
|---|---|---|
| `SimpleAoeComponent` | `(actionId, shape, param1, param2=0f, param3=0f, originSource=SourceActor, isChargeRect=false, facingOffsetRad=0f, defaultDurationSec=4f, dangerWeight=1f, gateWhileCastingActionIds=null, delayAfterCastSec=0f, staggerStepSec=0f, clearOnEventCastActionId=0u, followSourceActor=false, maxCasts=32, riskyWithSecondsLeft=0f, maxRisky=32)` | 注册 `ActionId` + `clearOnEventCastActionId`；**Donut 传参为 `(outerR, innerR)`**，内部映射为 `HazardSpec.Donut(origin, inner, outer)`（输出 `Param1=outer, Param2=inner`） |
| `CleaveComponent` | `(actionId, shape, param1, param2, activeOnlyDuringCast=true, enemyOids=null, originAtTarget=false, activeWhileCasting=true)` | 注册 `ActionId`；无读条/常驻顺劈 |
| `VoidzoneComponent` | `(radiusYalms, entityDataId=0u, dropActionId=0u, dropDurationSec=30f, dangerWeight=5f, despawnEventState=0x0004, requireZeroRenderFlags=false, moveHintLength=0f, inverted=false, entityDataIds=null, dropActionIds=null)` | 注册 `dropActionId`；`StartSec = nowSec` 持续障碍；最多 32 个 |
| `ArenaObstacleTracker` | `(baseOuterBounds, obstacleDataIds, cutoutDefs=null, modifierId=0x7001, modifierPriority=15)` | 追踪岩石/柱子销毁并折叠多洞 `CustomMultiDiff`（≤16 洞） |
| `TileGridMapEffectComponent` | `(in TileGridMapEffectConfig config)`（工厂 `CreateRegularGrid` / `CreateCustomCells`） | **Phase 2 已修**：`RegisterOwnedIds` 现同时注册 `HazardActionId` 与 **`ResetAllOnCastFinishedActionId`**（`TileGridMapEffectComponent.cs:237-243`）；≤32 格，>16 洞自动降级为 Voidzone |
| `LineOfSightAoeComponent` | `(actionId, maxRangeYalms, blockerDataIds, mode=Radial, halfWidthYalms=0f, safeInsideHitbox=false, blockersImpassable=true, excludeAnimState1=null, excludeAnimState2=null, excludeEventState=null, gateMapEffectIndex=null, gateMapEffectState=null, defaultDurationSec=7f, dangerWeight=6f, segmentBlockers=null)` | 注册 `ActionId`；单原语 `SubmitLineOfSightShelter` 表达多掩体阴影 |

### 3.2 分散 / 分摊 / 引导 / 死刑
| 组件 | 构造关键参数与默认值 | 归属 / 坑点与不变量 |
|---|---|---|
| `SpreadFromCastComponent` | `(actionId, radiusYalms, suppressHeadmarkerId=0u, protectObstacleDataIds=null, skipCoveredByActionIds=null, skipCoveringRadiusYalms=5f, defaultDurationSec=5f, includePlayerHitbox=true)` | 注册 `ActionId` + `suppressHeadmarkerId` |
| `SpreadFromIconComponent` | `(iconId, radiusYalms, durationSec=5f, clearActionId=0u, protectObstacleDataIds=null, skipCoveredByActionIds=null, skipCoveringRadiusYalms=5f)` | 注册 `IconId` + `ClearActionId` |
| `StackWithCastComponent` | `(actionId, radiusYalms, repeatActionId=0u, repeatCount=1, isDonutStack=false, donutInnerRadiusYalms=0f, suppressHeadmarkerId=0u, defaultDurationSec=5f, minSize=0, maxSize=int.MaxValue, forbiddenPlayers=default)` | **Phase 3 实测坑点**：① **目标半径内缩 `0.8f`**（`goalRadius = MathF.Max(1f, RadiusYalms * 0.8f)`，如 `8f → 6.4f`，`StackWithCastComponent.cs:337`）；② **仅在 `OnEventCast` 或 `nowSec > EndSec + 1.0f` 超时宽限退场**，不随 `OnCastFinished` 提前清除；③ 单圈全队分摊标 `IsPartyStack=true` |
| `StackWithIconComponent` | `(iconId, resolveActionId, radiusYalms, durationSec=5f, repeatCount=1, isDonutStack=false, donutInnerRadiusYalms=0f, minSize=0, maxSize=int.MaxValue, forbiddenPlayers=default)` | 注册 `IconId` + `ResolveActionId`；单圈全队分摊标 `IsPartyStack=true` |
| `StackTogetherComponent` | `(iconId, statusId=0u, radiusYalms=5f, durationSec=5f, resolveActionId=0u)` | 唯一支持可选 `statusId` 的集合组件 |
| `LineStackComponent` | `(iconId, resolveActionId, lengthYalms=50f, halfWidthYalms=2.5f, durationSec=6.2f, protectObstacleDataIds=null, skipCoveredByActionIds=null, skipCoveringRadiusYalms=5f, castActionId=0u, maxCasts=1, minStackSize=0, markerIsFinalTarget=true)` | 支持隐形辅助 `castActionId`（如 `26708u`）；护岩锥显式传 `actionId: 0u` |
| `WildChargeComponent` | `(actionId, halfWidthYalms, lengthYalms=50f, iconId=0u, inverse=false, defaultDurationSec=5f)` | 注册 `ActionId` + `IconId`（不支持 Tether 触发） |
| `BaitAwayComponent` | `(shape, param1, param2=0f, actionId=0u, iconId=0u, tetherId=0u, isTankBuster=false, protectObstacleDataIds=null, skipCoveredByActionIds=null, skipCoveringRadiusYalms=5f, defaultDurationSec=5f, centerAtTarget=false, forbiddenPlayers=default, offset=default, customRotationRad=null, maxCasts=8, iconIds=null, expandBaitCone=false)` + `init IconSourceDataId` | `IsTankBuster && Circle` 走坦克圆形死刑分流，定向 `Cone/Rect/DonutSector` 保持 `AllyOwnedDynamic` 走 SRD；`OnEventCast` 仅清精确目标及 `<=0.6s` 近同步项 |
| `SharedTankbusterComponent` | `(radiusYalms, actionId=0u, iconId=0u, defaultDurationSec=5f, shape=Circle, param2=0f, originAtTarget=true)` | 注册 `ActionId` + `IconId` |
| `Protean` | `(actionId, radiusYalms, halfAngleRad, clockSpotRadiusYalms=6f, stageIndex=0)` | 仅咏唱触发（不支持头标/连线） |

### 3.3 运动 / 控场 / 连线 / 塔 / 序列 / 提示
| 组件 | 构造关键参数与默认值 | 归属 / 坑点与不变量 |
|---|---|---|
| `KnockbackComponent` | `(actionId, distanceYalms, isRadial=true, ignoreImmunity=false, isDrawIn=false, fixedDirectionRad=null, isSplitLeftRight=false, fixedOriginXZ=null, safeWalls=null, stopAtWall=false, stopAfterWall=false, minDistanceYalms=0f, isPerpendicularPull=false, scopeShape=null, scopeRectLengthYalms=0f, scopeRectHalfWidthYalms=0f)` | 注册 `ActionId`；最多 4 并发来源、8 条安全墙 |
| `ForcedMarchComponent` | `(forwardStatusId, backwardStatusId=0u, leftStatusId=0u, rightStatusId=0u, marchDistanceYalms=12f, stopAtWall=false, stopAfterWall=false)` | 监听 `StatusGain`，最多 4 段串联 |
| `Gaze` | `(actionId, invertLookAt=false, rangeYalms=0f, forwardOffsetRad=0f)` | 注册 `ActionId`；`OnCastFinished` 保留宽限窗 |
| `StayMoveComponent` | `(pyreticStatusId=0u, noMovementStatusId=0u, freezingStatusId=0u)` | `Freezing` 要求持续移动，不进 `StillnessWindow` |
| `ThinIceComponent` | `(statusId, slideDistanceYalms=10f, stopAtWall=false, createForbiddenZones=false)` | `ExtraParam > 0` 时取 `0.1f * ExtraParam` 滑行距 |
| `MisdirectionComponent` | `(statusId, angularSpeedRadPerSec=2.0f)` | 监听本地玩家旋转指针状态 |
| `TetherComponent` | `(tetherId, kind, distanceYalms=20f, durationSec=15f, tanksOnlyIntercept=true, actionId=0u, relativeBreakDeltaYalms=0f, useRelativeBreakDistance=false, spreadChains=true, badTetherId=0u, knockbackImmunity=false, aoeShape=null, aoeParam1=0f, aoeParam2=0f, untetherGraceSec=0f)` | 注册 `TetherId` + `BadTetherId` + `ActionId`；支持拉远/接线/锁链/死刑线、好坏双线与 `untetherGraceSec` |
| `Chains` | `(tetherId, breakDistanceYalms=20f, durationSec=15f, actionId=0u, relativeBreakDeltaYalms=0f, useRelativeBreakDistance=false, untetherGraceSec=0f)` | 轻量锁链拉断（最多 8 条） |
| `TowerComponent` | `(actionId=0u, defaultRadiusYalms=3f, defaultMinSoakers=1, defaultMaxSoakers=1, stageIndex=0, defaultShape=Circle, defaultParam2=0f, prioritizeInsufficient=false)` | 注册 `ActionId`；单塔出 `SoakDisk` Goal，多塔出 `SlotAssignmentSpec`；**同一施法者多座塔结束时需逐座 `CastFinished` 移除** |
| `TankSwap` | `(tankbusterActionId=0u, vulnStatusId=0u, minVulnStacks=1)` | 注册 `TankbusterActionId` |
| `ExaflareComponent` | `(firstActionId, restActionId, radiusYalms, stepDistanceYalms, intervalSec, totalExplosions=5, advanceOnCastFinished=false, shape=Circle, param2=0f, param3=0f)` | 注册双 ID；自动 `SubmitFutureHazard` 前瞻 2 步 |
| `ConcentricAoeComponent` | `(actionIds, innerRadii, outerRadii, intervalSec=2f, reverseOrder=false, shape=Donut, param3=0f)` | 注册全部 `actionIds` |
| `RotatingAoeComponent` | `(startActionId, stepActionId, shape, param1, param2, incrementRad, timeBetweenActivationsSec, maxRotations=8, advanceByActorId=false, param3=0f)` | `incrementRad` 正=顺时针、负=逆时针 |
| `ChasingAoeComponent` | `(firstActionId, repeatActionId, radiusYalms, intervalSec=1.2f, numHits=4, iconId=0u, tetherId=0u, initialDelaySec=0f, moveDistanceYalms=0f, shape=Circle, param2=0f)` | 速度 EMA 估算 + 1–2 跳前瞻 |
| `TwisterComponent` | `(castActionId, radiusYalms=2f, durationSec=4f, twisterActorDataId=0u, spawnDelaySec=0f, predictBeforeSpawn=false)` | 支持持久实体 OID（`EventState==7` 退场） |
| `AddsPriorityComponent` | `(addDataIds, priority=10, kind=FocusAdd, reasonCode="focus_add")` | 仅针对存活/可选中/敌对实体 |
| `InvincibleStatusComponent` | `(statusId=325u, reasonCode="invincible_status")` | 发射 `Forbidden`（priority=100） |
| `DirectionalParryComponent` | `(statusId, directionOffsetRad=0f, halfAngleRad=π/4)` | `ExtraParam & 0xF`（1=前 2=后 4=左 8=右） |
| `CombatHintsComponent` | `(CombatHintRule[] rules)` | 注册 `ActionId`/`HeadmarkerId`；非破坏提示 |

---

## 4. 高频普通副本机制映射与引擎缺口（何时写定制组件）

| 机制形态 | 首选方案 | 说明 / 缺口判定 |
|---|---|---|
| Omen 清晰普通 AoE（非 27/487/638–640） | 零脚本自动躲避 | 勿进三桶 |
| `CastType=6` 圆/月环/目标圈、无 Omen 顺劈 | `SimpleAoeComponent` / `CleaveComponent` | 无缺口 |
| `Omen 638/639/640` 1/2/3 人踩塔 | `TowerComponent` | **传感器盲区**，必显式认领 |
| 含 `MapEffect` 可碎地板（≤32 格） | `TileGridMapEffectComponent` | 已修重置动作归属；无 `MapEffect` 证据时用定制组件（见下） |
| 4×4 碎砖按权威 `EventCast` 计耐久 | **定制 `EncounterComponent`** | 参考 `m01nbiackcat` 的 `MouserTileComponent`（预告 + 权威结算去双计 + 破格高权禁区） |
| 按玩家 Buff 颜色动态放行/避让直线 | **定制 `EncounterComponent`** | 参考 `d07smileton` 的 `FaceCurseLinesComponent`（`2763/2764` 动态判定） |
| 瞬发无图标 `castSec=0` 持续落圈 | **定制 `EncounterComponent`** | 参考 `t04zelenia` 的 `ShockPuddleComponent`（仅用 verified ActionId，零臆造 Icon） |
| 距离衰减（Omen 27） | 手写 `HazardSpec.Circle` / `GoalHintKind.StayOutside` | **引擎缺口**：无 `ProximityAoeComponent` |
| 状态触发的分散/分摊/死宣奶满 | 手写 `OnStatusGain` → `SubmitHazard`/`Goal`/`HealCheck` | **引擎缺口**：缺通用状态触发组件 |
| 多岛跳板 / 浮空传送台桥接 | 手写 `sink.SubmitPlatformIsland` + `SubmitAffordance` | **引擎缺口**：仅底层 Payload |
| 基于头标/连线的八方时钟分散 | 手写 `OnEventIcon`/`OnTethered` + `SlotAssignmentSpec` | **引擎缺口**：`Protean` 仅支持咏唱触发 |

---

## 5. 离线复现测试最小样板与高频 API 陷阱

### 5.1 高频 API 陷阱清单（Phase 3 全部踩过，务必先看）

1. **`JobRole` 枚举无 `Dps`**：须用 `MeleeDps` / `RangedDps` / `MagicDps` / `Tank` / `Healer`。
2. **`ArenaBounds` / `HazardPrimitive` / `GoalSpec` 字段名**：
   - `ArenaBounds`：`Kind`（`ArenaBoundsKind.Rect` 等）、`Center`、`Param1`、`Param2`（**无** `.Shape`/`.HalfWidthOrRadius`/`.HalfLength`）。
   - `HazardPrimitive`：`Kind`（`HazardKind.Circle`/`Donut` 等，**无** `.Shape`）；**`Donut` 的 `Param1=outerRadius`, `Param2=innerRadius`**。
   - `GoalSpec`：`TargetPosition`（**无** `.Center`）；`StackWithCastComponent` 产生目标半径为 **`RadiusYalms * 0.8f`**。
3. **`ReadOnlyMemory<PartyMemberSnapshot>` 禁用集合表达式 `[]`**：改为 `new PartyMemberSnapshot[] { ... }` 或 `Array.Empty<PartyMemberSnapshot>()`（否则 `CS9174`）。
4. **`CombatEvent.EffectPositionYalms` 为 `init` 属性**：须写 `new CombatEvent(...) { EffectPositionYalms = new Vector3(...) }`（否则 `CS1739`）。
5. **`EncounterWorldTracker` 使用首帧相对纪元 `0f`**（`EncounterWorldTracker.cs:172-179`）：传入的第一帧 `nowMs = 40_000L` 时，`world.NowSec == 0f`！断言请使用 `var nowSec = Step(...);` 而非写死绝对秒数。
6. **纯 ASCII 与零 `AEAS0001`**：脚本与测试均禁用中文字符串字面量；脚本禁用 `TODO`。

### 5.2 可直接复制的最小测试骨架（全链路保真模式）

```csharp
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class SampleDutyMechanicsTests
{
    private const uint TerritoryId = 1270u;
    private const uint OidBoss = 0x47C3u;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong SelfPlayerId = 0x10000001UL;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("AEAssist4.sln not found.");
    }

    private static EncounterScriptLoadResult LoadScript(string dutyKey, string fileName, out string tempDir)
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_{dutyKey}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", dutyKey, "scripts", fileName);
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
        return loaded;
    }

    private static float Step(
        EncounterModule module, EncounterWorldTracker tracker, EncounterMechanicSink sink,
        long nowMs, ref ulong frameIdx, Vector2 playerXZ, EntitySnapshot[] entities, CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(SelfPlayerId, JobId.Paladin, 100, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 150_000u, 150_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }
}
```

### 5.3 必备断言检查项
1. **三桶归属与防过度吞圈**：断言已接管 ID 均在 `EngineOwnedActionIds`/`HeadmarkerIds`/`TetherIds`，仍靠 `AutoHazardSensor` 的 Omen 技能不在三桶内，且零跨难度 ID 污染。
2. **延迟快照与显式 `actionId:`**：瞬时 AoE 满足 `h.StartSec >= h.EndSec - 0.5f`，持续圈满足 `h.StartSec == nowSec`，`sink.HazardMeta[i].ActionId` 准确非零。
3. **几何与求解**：关键坐标/半径/朝向断言（`HazardPrimitive.Kind`, `Donut` `Param1=outer/Param2=inner`, `GoalSpec.TargetPosition`）；必要时接 `HybridAvoidanceSolver` 断言 `Tier != Unavoidable` 且 `SignedDistance(res.TargetPoint) > 0f`。
4. **退场无残留**：推进 `CastFinished`/`CastCancelled`/`EventCast`/`ActorDeath`/`Untethered` 后确认 `Hazards`、`Goal`、`SlotAssignments` 干净清零。
