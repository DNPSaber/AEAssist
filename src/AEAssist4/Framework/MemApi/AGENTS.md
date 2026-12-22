# Framework / MemApi — Dalamud 访问适配层

所有对 Dalamud 数据、状态、对象、纹理、命令与 FFXIVClientStructs 内存的访问都收敛在本目录，并通过 `IMemApiXxx` 暴露。`MemApi/` 与 `MemApiInterface/` 共用命名空间 `AEAssist4.Framework.MemApi`，业务层“只依赖接口”须按类型名核对。

## 本目录顶层类型

一文件一适配器；除 `MemApiTexture`、原生辅助类与检测器外均标 `[Service(typeof(IMemApiXxx))]`：

- 适配器：`MemApiAction`（冷却/GCD/充能/连击/读条/射程/属性/速度）、`MemApiAura`（战斗/读图/占用）、`MemApiClient`（职业/死亡）、`MemApiCombat`（移动/身位/职能/Boss/训练假人）、`MemApiCombatEventCapture`（原生 `ActorControl`/喊话/场地特效/时间轴同步/导演状态/单钩共享动作效果采集与环形缓冲）、`MemApiCombatFrameSnapshotSource`（帧快照源）、`MemApiCountdown`（倒计时）、`MemApiDamageVfx`（角色伤害特效捕获）、`MemApiData`（技能/状态/基础职业/爆发药表）、`MemApiDuty`（副本/天气/PvP）、`MemApiEnemyActionEffects`（全队 AoE 结算有界队列与唯一 `ActionEffectHandler.Receive` 共享钩子）、`MemApiIcon`、`MemApiJobGauge`（22 职业量谱：21 个经 `IJobGauges.Get<T>` + `Beastmaster` 经 `JobGaugeManager.Instance()->Beastmaster` 原生读取，唯一做枚举镜像与数组摊平）、`MemApiManualActions`（热栏手动按键拦截捕获）、`MemApiTarget`（护盾/身位/目标切换）、`MemApiTargetFacts`（`ITargetFacts` 生产实现）、`MemApiTargetOutline`（非硬目标描边与视口投影）、`MemApiTextures` / `MemApiTexture`。
- 内部辅助：`JobGaugeMapping`、`RecastAdvanceDetector`（含 `RecastGroupBaseline`）、`NativeBattleCast`、`NativeBattleStatuses`、`NativeCaptureMemory`、`NativeDutyHelpers`、`NativeTargetMarkers`。

只有 `MemApiAction` 实现 `IFrameworkUpdate`（优先级 3）：`AnimationLock`、技速/咏速及暴击/直击/信念最多落后一帧，属性取 `UIState.Instance()->PlayerState.Attributes`（`PlayerAttribute` 下标：CriticalHit 27 / DirectHitRate 22 / Determination 44 / SkillSpeed 45 / SpellSpeed 46），与 `ActionManager` 分开判空。`MemApiDuty` 中 `IPartyList.Length` 不含玩家自身。

## 接口层（`MemApiInterface/`）

只放接口、枚举与纯值（无 `unsafe`、无 FFXIVClientStructs；唯一裸句柄是 `IMemApiTexture.ImGuiHandle` 的 `nint`）。接口命名 `IMemApiXxx`（另含 `ITargetFacts`），纯值含 `PlayerInfo`、`PotionItemInfo`、`ActionTarget`、`PhantomActionSlots`、`ManualActionPress` 等。

- 值类型不加 `MemApi` 前缀；量谱直接返回契约类型；公开成员 XML 注释写明不可读返回值（null / 默认值 / `Unavailable`），不用乐观值伪装可用。
- `MemApiTexture.Dispose()` 为空实现（包装共享缓存 wrap）；`FrozenDataId` 用于校验 `ObjectId` 回收后的目标同一性，`ValidateLive` 要求实时 `DataId` 一致，否则报 `TargetUnavailable`。
- 模拟环境替身与窄口子分工见 `test/AEAssist4.Simulator.Mocks/AGENTS.md`。

## 读不到与 `Instance()` 保护

真机窗口期原生地址可能为 0，模拟对象 `Address` 恒为 0；各接口按安全方向返回：
- `GetRemainingGCDMs` → `600f`（`MemApiAction.GcdUnreadableRemainingMs`：`500 < v < 780` 同时关闭双 lane）；`GetCooldownMs` / `GetNextChargeMs` → `float.PositiveInfinity`；`GetGCDDurationMs` → `0f`；`IsMoving` → `null`；`IsTargetable` → `false`；`GetCurrentTerritoryId` → `IClientState.TerritoryType`。

`Instance()` 在脱离游戏进程时抛 `InvalidOperationException`，解析不到返回 null；提交闸门与复唱读数通过 `MemApiAction.ReadableInstance()` 吸收：
- 甲族（`Instance()` 脱离进程直接抛）：紧随其后的 `if (x == null)` 在无头测试中不可达，属于真机防解引用保护分支，禁止删除（如 `MemApiCombat.LastGcdRemainingMs`、`MemApiDuty.LevelSyncLevel` / `GetCurrentTerritoryId`）。
- 乙族（`Address == 0`）：模拟对象恒命中判空分支以防止 NRE（覆盖 `MemApiCombat.IsTargetable` / `SetRotation` / `FaceTarget` / `FaceAwayFromTarget`）。

## 敌对列表、标记与描边

- 非小队 `BattleNpc` 通过 `CanUseActionOnTarget(7411, target)` 判定敌对，训练假人（`MemApiCombat.TrainingDummyNameId = 541`）单独标为可攻击目标；PvP 场景（`duty.IsPvP()`）下非小队 `ObjectKind.Pc` 经 `CanAttackPlayer` 复用同探针区分敌方玩家与同联盟友军（PvE 不探针玩家）；原始敌对标志仅用于区分副本敌对列表外的机制目标。
- 敌对列表只读 `UIState.Instance()->Hater`（32 槽，仅 `EntityId` 与 `Enmity`，须结合实体分区与 `CheckActionRange` 判定）；不用 `AgentHUD` 仇恨条。它归属 `ICombatFrameSnapshotSource`（`SupportsEnemyList` + `TryCopyEnemyList`），采样失败整帧跳过，不发“0 敌人”可信帧。
- `NativeTargetMarkers` 在框架线程借用 `MarkingController` 目标标记表（攻击 1–8 槽位 `[0,1,2,3,4,14,15,16]`，禁止 `[8,9]`）。
- `MemApiTarget.TrySetHostileTarget` 复核实时 `DataId`、敌对/训练假人性质、存活、可选性与预期硬目标一致后再切换，并读回确认。
- `MemApiTargetOutline` 每帧按实例 ID 与 `DataId` 重查原生模型并仅清除自身写入的颜色；浮层标记按当帧活动相机投影为可空视口坐标。
- `MemApiWorldProjection` 在框架线程通过 `IMemApiWorldProjection` 采样活动相机的矩阵和视口尺寸。`WorldProjection` 仅保存值，区分有效投影和视口内坐标。原生地址或相机不可用时返回 false，身位浮层跳过当帧。
- 亲信、剧情辅助器与冒险者小队成员由 `NativeDutyHelpers` 直接读取 `UIState.StaticAddressPointers.pInstance->Buddy.DutyHelperInfo`（最多 7 槽，显式排除陆行鸟与召唤兽），不使用 Dalamud `IBuddyList`（其仍索引 `BattleBuddies[0..2]`，副本无陆行鸟时 `Length` 恒为 0 且会截断 8 人讨伐 NPC）。

## 充能、复唱组、事件与 `ITargetFacts`

- `Elapsed` 为已积攒时间，消耗一层扣除单次复唱（`Total` 在等级同步下可能仍按满层记账）。多充能动作单次复唱取 `GetAdjustedRecastTime`、层数上限按有效等级计算；普通动作与公共 GCD 读组时长。剩余可用时间 = `max(0, 单次复唱 − Elapsed)`，附加复唱组与主冷却取较大者。
- `CheckActionRange` 仅按 `ActionManager.GetActionInRangeOrLoS` 返回码分流（566 → `OutOfRange`，562 → `LineOfSightBlocked`），不自建 `BGCollisionModule` 射线。
- `CastRemainingMs` 对非玩家角色加 `0.3s`（`MemApiCombatFrameSnapshotSource.NpcCastFinishDelaySeconds`），补偿客户端读条短报。`NativeBattleCast`/`NativeBattleStatuses` 判空后有界复制，缺失仅缺对应字段而不阻断帧发布；`NativeCaptureMemory` 仅在 Windows 调 `kernel32.dll`（`IsExecutable`/`ReadProcessMemory`），非 Windows 离线测试路径 `IsExecutable` 返回 `false`、`TryCopy` 判空及低页非法地址后直接拷贝托管/栈结构体。
- `CopyEvents` 合并玩家 `RequestAccepted`（`ActionManager.LastUsedActionSequence`，序号 `1`）、`IMemApiCombatEventCapture` 环形缓冲事件（序号 `2`，跳帧未 `OnPublished()` 不推进游标，溢出报 `EventLossKind.Partial` `"RingBufferOverflow"`）与实体读条/状态边沿差分事件（序号 `3`：`CastStarted`/`CastFinished`/`CastCancelled` 与 `StatusApplied`/`StatusRemoved`），按 `(ObservedAtMs, SourceOrdinal, SourceSequence)` 排序并在 `OnPublished()` 提交；`ActionManager` 不可用报 `EventLossKind.Unavailable`；`RecastAdvanceDetector` 两级判定（`ActionId` 变更，或同 `ActionId` 但 `Elapsed` 回退）并每帧刷新基线。
- 爆发药 `CanonicalId == 0` 由宿主每帧解析；解析不到报 `ResolvedId = null`，`Freeze` 返回 `ActionUnavailable`。
- `ITargetFacts` 为 `MemApiTarget` 开出三处原始事实窄口子（`CanUseActionOn` / `ShieldPercent` / `HasPositional`），只传事实不传算法结论。
- `MemApiCombatEventCapture` 在预分配的环形缓冲中按事件序号保存本地玩家多目标效果的完整有效命中顺序和原始 `AnimationTargetId`。发布帧只推进读取位置，记录保留到槽被覆盖或采集停止。
- `GetActionEffectTargets` 只返回同一事件的命中列表。动画目标 ID 通过有效性检查且出现在列表里时才返回该 ID，否则返回 0。公开事件仍记录首个有效命中目标。
- Debug 构建在战斗日志激活且启用 Debug 日志时，用 `AOEPROBE` 记录本地玩家的多目标效果和指定钐镰客技能的单目标对照。`animationTargetId` 是效果包头的原始 ID，`animationTargetPosition` 是其在有效命中列表中的首次位置，从 1 开始，0 表示未找到。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
```
