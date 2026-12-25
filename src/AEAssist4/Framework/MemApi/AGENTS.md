# Framework / MemApi — Dalamud 访问适配层

仅本目录可访问 Dalamud 数据、状态、对象、纹理、命令与 FFXIVClientStructs 内存，对外提供 `IMemApiXxx`。`MemApi/` 与 `MemApiInterface/` 共用 `AEAssist4.Framework.MemApi`，须按类型名核对业务层只依赖接口。

## 本目录顶层类型

一文件一适配器；除 `MemApiTexture`、原生辅助类与检测器外均标 `[Service(typeof(IMemApiXxx))]`：

- 适配器：`MemApiAction`（冷却/GCD/充能/连击/读条/射程/属性/速度）、`MemApiAura`（战斗/读图/占用）、`MemApiClient`（职业/死亡）、`MemApiCombat`（移动/身位/职能/Boss/假人）、`MemApiCombatEventCapture`（`ActorControl`/喊话/场地特效/时间轴同步/导演状态/单钩动作效果环形缓冲）、`MemApiCombatFrameSnapshotSource`（帧快照源，含 `SetTrustActiveSampling` 抑制脱战降频）、`MemApiCountdown`、`MemApiDamageVfx`（伤害特效）、`MemApiData`（技能/几何/状态/基础职业/爆发药表）、`MemApiDuty`（副本/天气/PvP）、`MemApiDutyControl`（亲信/辅助器/排退本/掷骰/战备）、`MemApiEventDialog`（只识别并回答由场景交互弹出的 `SelectYesno`）、`MemApiReturn`（使用返回并确认其弹窗）、`MemApiEnemyActionEffects`（全队 AoE 队列与 `ActionEffectHandler.Receive` 共享钩子）、`MemApiFieldMarkers`、`MemApiIcon`、`MemApiJobGauge`（22 量谱：21 个 `IJobGauges.Get<T>` + `Beastmaster` 原生 `JobGaugeManager` 读取）、`MemApiManualActions`（手动热栏拦截）、`MemApiMovement`（主线程原生 `RMIWalk` Hook 合法输入、`SetFacing(radians)` 预锁向、`IsManualMovementActive()` 抢占检测；零 WASD 轮询/`/automove`/`SetPos`）、`MemApiNavigation`（Navex `Nav.*` / `Query.Ground.*` / `Plan.*` 纯算路 IPC，不绑定 `Move.*`，`AEAS0014` 白名单）、`MemApiNpcRepair`（按 `ENpcBase` 事件识别修理 NPC 并驱动修理窗口）、`MemApiTarget`（护盾/身位/切目标）、`MemApiTargetFacts`（`ITargetFacts`）、`MemApiTargetOutline`（描边与投影）、`MemApiTextures`/`MemApiTexture`、`MemApiWorldInteraction`（脱战宝箱/机关/NPC 交互）、`MemApiWorldProjection`、`MemApiStatus`（取消自身状态，走原生 `ExecuteStatusOff`）。
- 内部辅助：`JobGaugeMapping`、`RecastAdvanceDetector`（含 `RecastGroupBaseline`）、`NativeBattleCast`、`NativeBattleStatuses`、`NativeCaptureMemory`、`NativeConfirmDialog`、`NativeDutyHelpers`、`NativeTargetMarkers`。

只有 `MemApiAction` 实现 `IFrameworkUpdate`（优先级 3）：`AnimationLock`、技速/咏速及暴击/直击/信念最多落后一帧，属性取 `UIState.Instance()->PlayerState.Attributes`（`PlayerAttribute` 下标：CriticalHit 27 / DirectHitRate 22 / Determination 44 / SkillSpeed 45 / SpellSpeed 46），与 `ActionManager` 分开判空。`MemApiDuty` 中 `IPartyList.Length` 不含玩家自身。

## 接口层（`MemApiInterface/`）

只放接口、枚举与纯值（无 `unsafe`、无 FFXIVClientStructs；唯一裸句柄是 `IMemApiTexture.ImGuiHandle` 的 `nint`）。接口命名 `IMemApiXxx`（另含 `ITargetFacts`），纯值含 `PlayerInfo`、`PotionItemInfo`、`ActionTarget`、`PhantomActionSlots`、`ManualActionPress` 等。

- 值类型不加 `MemApi` 前缀；量谱直接返回契约类型；公开成员 XML 注释写明不可读返回值（null / 默认值 / `Unavailable`），不用乐观值伪装可用。
- `MemApiTexture.Dispose()` 为空实现（包装共享缓存 wrap）；`FrozenDataId` 用于校验 `ObjectId` 回收后的目标同一性，`ValidateLive` 要求实时 `DataId` 一致，否则报 `TargetUnavailable`。
- 模拟环境替身与窄口子分工见 `test/AEAssist4.Simulator.Mocks/AGENTS.md`。

## 读不到与 `Instance()` 保护

真机窗口期原生地址可能为 0，模拟对象 `Address` 恒为 0；各接口按安全方向返回：
- `GetRemainingGCDMs` → `600f`（private const `GcdUnreadableRemainingMs`：`500 < v < 780` 关双 lane）；`GetCooldownMs` / `GetNextChargeMs` → `float.PositiveInfinity`；`GetGCDDurationMs` → `0f`；`IsMoving` → `null`；`IsTargetable` → `false`；`GetCurrentTerritoryId` → `IClientState.TerritoryType`。

`Instance()` 在脱离游戏进程时抛 `InvalidOperationException`，解析不到返回 null；提交闸门与复唱读数通过 `MemApiAction.ReadableInstance()` 吸收：
- 甲族（`Instance()` 脱离进程直接抛）：紧随其后的 `if (x == null)` 在无头测试中不可达，属于真机防解引用保护分支，禁止删除（如 `MemApiCombat.LastGcdRemainingMs`、`MemApiDuty.LevelSyncLevel` / `GetCurrentTerritoryId`）。
- 乙族（`Address == 0`）：模拟对象恒命中判空防 NRE（如 `MemApiCombat.IsTargetable` / `SetRotation`；已删 `IsBehind`/`IsFront`/`IsFlanking`/`FaceTarget`/`FaceAwayFromTarget`/`CurrentHpPercent`）。

## 敌对列表、标记与描边

- 非小队 `BattleNpc` 通过 `CanUseActionOnTarget(7411, target)` 判定敌对，训练假人（private const `TrainingDummyNameId = 541`）单独标为可攻击目标；PvP 场景（`duty.IsPvP()`）下非小队 `ObjectKind.Pc` 经 `CanAttackPlayer` 复用同探针区分敌方玩家与同联盟友军（PvE 不探针玩家）；原始敌对标志仅用于区分副本敌对列表外的机制目标。
- 敌对列表只读 `UIState.Instance()->Hater`（32 槽，仅 `EntityId` 与 `Enmity`，须结合实体分区与 `CheckActionRange` 判定）；不用 `AgentHUD` 仇恨条。它归属 `ICombatFrameSnapshotSource`（`SupportsEnemyList` + `TryCopyEnemyList`），采样失败整帧跳过，不发“0 敌人”可信帧。
- `NativeTargetMarkers` 在框架线程借用 `MarkingController` 目标标记表（攻击 1–8 槽位 `[0,1,2,3,4,14,15,16]`，禁止 `[8,9]`）。
- `MemApiTarget.TrySetHostileTarget` 复核实时 `DataId`、敌对/训练假人性质、存活、可选性与预期硬目标一致后再切换，并读回确认。
- `MemApiTargetOutline` 每帧按实例 ID 与 `DataId` 重查原生模型并仅清除自身写入的颜色；浮层标记按当帧活动相机投影为可空视口坐标。
- `MemApiWorldProjection` 框架线程采样活动相机矩阵与视口，值类型 `WorldProjection` 区分有效投影与视口内坐标；不可用时返回 false。
- `NativeDutyHelpers` 读 `UIState.StaticAddressPointers.pInstance->Buddy.DutyHelperInfo` 获取亲信/辅助器/小队 NPC（≤7 槽，排除陆行鸟与召唤兽）；不用 `IBuddyList`（仅读 `[0..2]` 且无陆行鸟时为 0）。

## 充能、复唱组、事件与 `ITargetFacts`

- `Elapsed` 为已积攒时间，消耗一层扣单次复唱（`Total` 等级同步下可能按满层记账）；多充能取 `GetAdjustedRecastTime` 与有效等级层数，普通/公共 GCD 读组时长；剩余时间 = `max(0, 单次复唱 − Elapsed)`，附加复唱组取较大者。
- `CheckActionRange` 仅按 `ActionManager.GetActionInRangeOrLoS` 返回码分流（566 → `OutOfRange`，562 → `LineOfSightBlocked`），不自建射线。
- `CastRemainingMs` 非玩家加 `0.3s`（`NpcCastFinishDelaySeconds`）。`NativeBattleCast`/`NativeBattleStatuses` 判空有界复制，不阻断帧发布；`NativeCaptureMemory` 仅 Windows 调 `kernel32.dll`（非 Windows `IsExecutable=false`，判空后直接拷贝）。
- `CopyEvents` 合并 `RequestAccepted`（序号 `1`）、`IMemApiCombatEventCapture` 环形缓冲（序号 `2`，未 `OnPublished()` 不推进，溢出报 `Partial`/`"RingBufferOverflow"`）与读条/状态边沿差分（序号 `3`），按 `(ObservedAtMs, SourceOrdinal, SourceSequence)` 排序提交；`ActionManager` 不可用报 `Unavailable`；`RecastAdvanceDetector` 按 `ActionId` 变更或 `Elapsed` 回退两级判定并每帧刷新基线。
- 爆发药 `CanonicalId == 0` 由宿主每帧解析；解析不到报 `ResolvedId = null`，`Freeze` 返回 `ActionUnavailable`。
- `ITargetFacts` 仅提供 `MemApiTarget` 原始值（`CanUseActionOn` / `ShieldPercent` / `HasPositional`）。
- `MemApiCombatEventCapture` 预分配环形缓冲保存本地玩家多目标命中顺序与原始 `AnimationTargetId`（发布仅推游标，覆盖/停采清空）。`GetActionEffectTargets` 只返回同事件列表，动画目标无效或不在列表返回 0，公开事件记首个有效目标。
- Debug 且战斗日志与 Debug 日志均开启时，`AOEPROBE` 记录本地多目标与钐镰客单目标对照（`animationTargetId` 原始 ID、`animationTargetPosition` 1-based，未找到 0）。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
```
