# Framework / MemApi — Dalamud 访问适配层

仅本目录访问 Dalamud 与 FFXIVClientStructs，业务层只依赖 `IMemApiXxx`。`MemApi/` 与 `MemApiInterface/` 共用命名空间 `AEAssist4.Framework.MemApi`。

## 本目录顶层类型

一文件一适配器；除 `MemApiTexture`、原生辅助类与检测器外均标 `[Service(typeof(IMemApiXxx))]`：

- 适配器：`MemApiAction`（冷却/GCD/充能/连击/读条/射程/属性/速度）、`MemApiAura`（战斗/读图/占用）、`MemApiClient`、`MemApiCollision`（`RaycastMaterialFilter` 实体 `(material&0x2800)==0x2000`；`HasLineOfSight` bit 14 `0x4000`）、`MemApiCombat`、`MemApiCombatEventCapture`（只读钩子：`ActorCast`/`ActorControl`/喊话/`MapEffect`+`MultiMapEffect`(4/8/12)/`SystemLogMessage`/`EffectResult`/`RsvData`/`FateInfo`/`GetActionInRangeOrLoS`/时间轴/导演；零发包/改包）、`NetworkCapture/`（默认关闭 `EnableReadOnlyPacketCapture=false`，仅收包 `ReadOnlyPacketInterceptor`/`CombatIpcDecoder`/`ReadOnlyOpcodeMap`）、`MemApiCombatFrameSnapshotSource`（+ `.EntitiesAndCasts`，`ReadCastRotation` 双零返 `null`）、`MemApiCountdown`、`MemApiDamageVfx`、`MemApiData`（技能/几何 `ActionGeometryInfo.IsAutoGaze`/`VFX==25u`）、`MemApiDeepDungeon`（`IMemApiDeepDungeon`+`PomanderId`）、`MemApiDuty`（`InDeepDungeon` 含死宫 `T607/C218` 与天柱 `T785/C549`）、`MemApiDutyControl`、`MemApiEventDialog`、`MemApiReturn`、`MemApiEnemyActionEffects`、`MemApiFieldMarkers`、`MemApiIcon`、`MemApiJobGauge`（21 `IJobGauges.Get<T>` + `Beastmaster`）、`MemApiManualActions`、`MemApiMovement`（标准按角色、传统按相机、未知停用；`RMIWalk` 须两项许可，`SetFacing` 预锁向；禁 WASD 轮询/`/automove`/`SetPos`）、`MemApiNavigation`（Navex 纯算路 `AEAS0014` 白名单）、`MemApiNpcRepair`、`MemApiTarget`、`MemApiTargetFacts`、`MemApiTargetOutline`、`MemApiTextures`/`MemApiTexture`、`MemApiWorldInteraction`、`MemApiWorldProjection`、`MemApiStatus`。
- 内部辅助：`JobGaugeMapping`、`MovementControlLock`、`RecastAdvanceDetector`、`NativeBattleCast`、`NativeBattleStatuses`、`NativeCaptureMemory`、`NativeConfirmDialog`、`NativeDutyHelpers`、`NativeTargetMarkers`、`TransformationStatusCatalog`（16 个变身/动作替换状态）。

只有 `MemApiAction` 实现 `IFrameworkUpdate`（优先级 3）：`AnimationLock`、技速/咏速及暴击/直击/信念最多落后一帧，属性取 `UIState.Instance()->PlayerState.Attributes`（`PlayerAttribute` 下标：CriticalHit 27 / DirectHitRate 22 / Determination 44 / SkillSpeed 45 / SpellSpeed 46），与 `ActionManager` 分开判空。`MemApiDuty` 中 `IPartyList.Length` 不含玩家自身。

## 接口层（`MemApiInterface/`）

`IMemApiDuty.IsInDutyCondition()` 覆盖 `BoundByDuty`、`BoundByDuty56` 和 `BoundByDuty95`，包括开战前与团灭后。浮层按此判断是否在副本内。

只放接口、枚举与纯值（无 `unsafe`、无 FFXIVClientStructs；唯一裸句柄是 `IMemApiTexture.ImGuiHandle` 的 `nint`）。接口命名 `IMemApiXxx`（另含 `ITargetFacts`），纯值含 `PlayerInfo`、`PotionItemInfo`、`ActionTarget`、`PhantomActionSlots`、`ManualActionPress` 等。

- 值类型不加 `MemApi` 前缀；量谱直接返回契约类型；公开成员 XML 注释写明不可读返回值（null / 默认值 / `Unavailable`），不用乐观值伪装可用。
- `MemApiTexture.Dispose()` 为空实现（包装共享缓存 wrap）；`FrozenDataId` 用于校验 `ObjectId` 回收后的目标同一性，`ValidateLive` 要求实时 `DataId` 一致，否则报 `TargetUnavailable`。
- `NativeActionKind.ExactAction` 仅在调整后 ID 与请求 ID 一致时执行。错配返回 `ActionIdChanged`，`ObservedAdjustedActionId` 记录观测值，`NativeSubmittedActionId` 留空。
- 模拟替身与窄口子分工见 `test/AEAssist4.Simulator.Mocks/AGENTS.md`。

## 读不到与 `Instance()` 保护

原生地址可能为 0，模拟对象 `Address` 恒为 0。不可读时：
- `GetRemainingGCDMs` → `600f`（private const `GcdUnreadableRemainingMs`：`500 < v < 780` 关双 lane）；`GetCooldownMs`/`GetNextChargeMs` → `+∞`；`GetGCDDurationMs` → `0f`；`IsMoving` → `null`；`IsTargetable` → `false`；`GetCurrentTerritoryId` → `IClientState.TerritoryType`。

`Instance()` 脱进程抛 `InvalidOperationException`，解析不到返回 null；闸门与复唱经 `MemApiAction.ReadableInstance()` 吸收：
- 甲族（脱离进程直抛）：紧随的 `if (x == null)` 无头不可达但属真机防解引用保护，禁删（如 `MemApiCombat.LastGcdRemainingMs`、`MemApiDuty.LevelSyncLevel`/`GetCurrentTerritoryId`）。
- 乙族（`Address == 0`）：模拟对象恒命中判空防 NRE（如 `MemApiCombat.IsTargetable`/`SetRotation`）。

## 敌对列表、标记与描边

- 非小队 `BattleNpc` 通过 `CanUseActionOnTarget(7411, target)` 判定敌对，训练假人（private const `TrainingDummyNameId = 541`）单独标为可攻击目标；PvP 场景（`duty.IsPvP()`）下非小队 `ObjectKind.Pc` 经 `CanAttackPlayer` 复用同探针区分敌方玩家与同联盟友军（PvE 不探针玩家）；原始敌对标志仅用于区分副本敌对列表外的机制目标。
- 敌对列表只读 `UIState.Instance()->Hater`（32 槽，仅 `EntityId` 与 `Enmity`，须结合实体分区与 `CheckActionRange` 判定）；不用 `AgentHUD` 仇恨条。它归属 `ICombatFrameSnapshotSource`（`SupportsEnemyList` + `TryCopyEnemyList`），采样失败整帧跳过，不发“0 敌人”可信帧。
- `NativeTargetMarkers` 在框架线程借用 `MarkingController` 目标标记表（攻击 1–8 槽位 `[0,1,2,3,4,14,15,16]`，禁止 `[8,9]`）。
- `MemApiTarget.TrySetHostileTarget` 复核实时 `DataId`、敌对/训练假人性质、存活、可选性与预期硬目标一致后再切换，并读回确认。
- `MemApiTargetOutline` 每帧按实例 ID 与 `DataId` 重查原生模型并仅清除自身写入的颜色；浮层标记按当帧活动相机投影为可空视口坐标。
- `MemApiWorldProjection` 框架线程采样活动相机矩阵与视口，值类型 `WorldProjection` 区分有效投影与视口内坐标；不可用时返回 false。
- `NativeDutyHelpers` 读 `UIState.StaticAddressPointers.pInstance->Buddy.DutyHelperInfo` 获取亲信/辅助器/小队 NPC（≤7 槽，排陆行鸟与召唤兽）；不用 `IBuddyList`（仅 `[0..2]` 且无陆行鸟时为 0）。

## 充能、复唱组、事件与 `ITargetFacts`

- `Elapsed` 为已积攒时间，消耗一层扣单次复唱（`Total` 等级同步下可能按满层记账）；多充能取 `GetAdjustedRecastTime` 与有效等级层数，单充能优先读组时长，组时长为 0 时取动作的调整后复唱，公共 GCD 始终读组时长；剩余时间 = `max(0, 单次复唱 − Elapsed)`，附加复唱组取较大者。
- `CheckActionRange` 仅按 `ActionManager.GetActionInRangeOrLoS` 返回码分流（566 → `OutOfRange`，562 → `LineOfSightBlocked`），不自建射线。
- `CastRemainingMs` 非玩家加 `0.3s`（`NpcCastFinishDelaySeconds`）。`NativeBattleCast`/`NativeBattleStatuses` 判空有界复制，不阻断帧发布；`NativeCaptureMemory` 仅 Windows 调 `kernel32.dll`（非 Windows `IsExecutable=false`，判空后直接拷贝）。
- `CopyEvents` 合并 `RequestAccepted`（序号 `1`）、`IMemApiCombatEventCapture` 环形缓冲（`2`，未 `OnPublished()` 不推进，溢出报 `Partial`/`"RingBufferOverflow"`）与读条/状态边沿差分（`3`），按 `(ObservedAtMs, SourceOrdinal, SourceSequence)` 排序；`ActionManager` 不可用报 `Unavailable`；`RecastAdvanceDetector` 按 `ActionId` 变更或 `Elapsed` 回退判定并每帧刷新基线。
- 爆发药 `CanonicalId == 0` 每帧解析；未命中报 `ResolvedId = null`，`Freeze` 返回 `ActionUnavailable`。
- `ITargetFacts` 仅暴露 `MemApiTarget` 原始值（`CanUseActionOn` / `ShieldPercent` / `HasPositional`）。
- `MemApiCombatEventCapture` 环形缓冲记录本地多目标命中顺序与 `AnimationTargetId`（发布仅推游标，覆盖/停采清空）；`GetActionEffectTargets` 仅返回同事件列表，无效或不在列表返回 0，公开事件记首个有效目标。
- Debug 且战斗/Debug 日志均开时，`AOEPROBE` 记录多目标与钐镰客单目标对照（`animationTargetId`、`animationTargetPosition` 1-based，未找到 0）。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
```
