# ACR Package 作者指南

参考实现：`acr/src/AEAssist.ACR.BardAI`（规划与策略决策参考）、`acr/src/AEAssist.ACR.MachinistAI`（含 AoE 选敌联动）、`acr/src/AEAssist.ACR.PictomancerAI`（咏唱与画布状态联动）、`acr/src/AEAssist.ACR.WhiteMageAI`（治疗与减伤）、`acr/src/AEAssist.ACR.WarriorAI`（坦克、死刑减伤与拉怪）。技能与状态译名规范见 [ffxiv-cn-terminology-sources.md](ffxiv-cn-terminology-sources.md)。

## 边界与 ABI

- **版本握手**：包程序集必须标注 `[assembly: CombatRoutinePackage("PackageId")]`（可选命名参数 `ContractVersion`）。宿主按程序集自定义特性的命名参数解析版本：未显式写 `ContractVersion = ...` 的旧包按 v1 加载（`CombatRoutinePackageAttribute.ContractVersion` 的属性初值虽等于 `Current`，不构成隐式声明）；显式声明须落在 `[CombatRoutineContractVersion.MinSupported, CombatRoutineContractVersion.Current]`（当前为 `[1, 3]`），不兼容在实例化入口前直接拒载。新包应写 `[assembly: CombatRoutinePackage("PackageId", ContractVersion = CombatRoutineContractVersion.Current)]`；旧 v1/v2 包不重编仍可加载并保持旧回调。
- **引用边界（开源源码开发）**：外部 ACR 通过 `<ProjectReference>` 直接引用开源仓库中的 `AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Jobs`（均设 `Private=false`），可按需引用 `AEAssist4.ACR.Common`（`Private=true` 随包发布）与 `AEAssist4.ImGuiEx`（`Private=false`），并接入 `AEAssist4.Analyzers`；禁止引用 `AEAssist4` Core 或向包目录复制宿主契约 DLL。模板见 `templates/ExternalAcr/`。已有策略见[迁移步骤](simulation-add-a-job.md)；职业定义由宿主提供，策略不能通过携带 DLL 增加或替换职业。
- **外部 ACR 分发（`ACR/` 目录加载）**：外部 ACR 不包含在宿主 OSS 发布包内；把构建产物（`<Name>.dll`、`AEAssist4.ACR.Common.dll`、可选 `.pdb`）放进 `ACR/<Name>/` 目录即可被宿主加载——生产为 `pluginConfigs/AEAssist4/ACR/`，开发为 `Output/<Config>/ACR/`；在「战斗循环 → 开发者」点 **Reload All ACR** 热重载。旧 `acr-repo.json` v1 仓库安装器（GitHub/Gitee 探测/下载/更新、`tools/package-acr-repo.ps1`、界面外部 ACR 仓库页签）已退役，[contracts/external-acr-repo-v1.md](contracts/external-acr-repo-v1.md) 仅作历史参考。
- **信任与加载**：ACR 是同进程受信任内部 DLL，必须包含唯一 `IRoutinePackage`。宿主仅从 `ACR/{目录名}/{目录名}.dll` 加载，复用宿主的 Contracts、AEAssist4.Jobs 与 Dalamud/Lumina 程序集，其余依赖从包目录私有解析；目录内不得复制宿主契约 DLL。
- **生命周期借用约束**：`CombatFrame`、借用集合与回调上下文仅在当前回调返回前有效。跨帧只保存标量，禁止缓存 frame、memory、context、delegate 或宿主对象。
- **宿主时间轴早期策略**：副本轴 `schedule.earlyPolicies` 为仅声明、无回调的静态策略（允许输入仅阶段/阶段时间窗/队内槽位/感知对象；允许输出仅目标偏好/暂缓自动选敌/可撤销预站位），由宿主在选敌前求值；非法引用或输出在装载期停用该策略并记诊断（不拒整轴、不影响旧监听），不参与 `TimelineScheduleHash`。JSON 语法与拒绝原因见 [contracts/fight-schedule.md](contracts/fight-schedule.md#earlypolicies)。
- **宿主时间轴预报伴随文件**：同目录 `<slug>.forecast.json` v1 为只读预报注解（coverage/windows `move`/`disengage`/`station`），不携带回调、不是候选、不参与 `TimelineScheduleHash`；解析/哈希/阶段失配整份隔离而不拒绝 v4 轴，缺失按旧轴运行。当前运行时 `strategyId` 选择、`targetKey`/`anchorKey` 解析与清单 `role=forecast` 尚未接线（未验证）。schema 与 L1 错误见 [contracts/fight-schedule.md](contracts/fight-schedule.md) 的「可选预报伴随文件」。

### v3 协作 ABI（`WithCandidates` / `WithOutlook`）

`Contracts/Collaboration/` 是 v3 加法 ABI，不删除旧公开面。`DecisionView`（`Forecast`、`Constraints`、`InvocationKey`、`ExecutionEpoch`、`SettingsRead`）、`ActionConstraintView`、`EncounterForecastView`（`ForecastViews.cs`：`ForecastWindow`/`ForecastWindowList`/`ForecastQuery`/`ForecastEvidence` 等）、`AcceptedCandidate`/`FrozenTarget`、`PlannedGcdPlan`/`OutlookPlan` 均为只读纯值，仅在当前回调内有效，不得跨帧保存；视图不提供切目标、提交动作、发布租约或写状态入口。宿主已接入预报投影（B07）：回调栈上的 `DecisionView.Forecast`/`Constraints` 由 `IEncounterForecastSource` 按当帧观测与可选注解填充（无来源/会话故障时保留未知默认）；可用 `Query`/`CanHardcastAt`/`IsTargetableAt` 按分区、对象、代次与来源查询，`Unknown` 不得当作允许或伪造预测；投影只读，不提交动作或减伤。B08 起 `Constraints` 还会与当前运动约束（`MaxStationaryMs`、保守旧 `MaxCastTimeMs`、`HoldCasts`/硬阻塞）合并：只收紧不放宽、未知不伪造可用值；`ActionConstraintView` 是只读参考，实际提交仍由宿主 `CastSubmissionGate` 裁决，旧 `WorldHints`/旧 `ICombatFrame` 语义不变、旧包不迁移。B12/B13 另有 `Mobility/OutlookCastPreview.cs` 的只读 `OutlookCastPreview`/`IOutlookCastPreviewChannel` 停步预告通道（见「执行窗口与提交门」的 Outlook 条目），不属于 `DecisionView` 投影。

- **候选**：`Rotation.WithCandidates(lane, name, build, accepted)` 附加到同键已声明的普通 `Gcd:<name>`/`Ogcd:<name>` resolver，每键一次；错误 lane、非法名称、空回调、悬空键或重复声明在 `Freeze` 时整批拒绝（映射为 `InvalidDefinition`）。`build` 经 `CandidateWriter.TryAdd` 写入：单次最多 3 项、同 lane、当次局部 `LocalId` 唯一、动作键须在动作目录内，可带 ≤8 步 `PlannedGcdPlan`；任一非法写入立即使整批无效（`Error` 非 `None`），宿主拒绝整批且不返回部分结果。`accepted` 仅在游戏接受请求且宿主已记账后调用一次，`AcceptedCandidate` 携带 `LocalId`、`AttemptId`、`ActualId`、`FrozenTarget`、`SubmittedAtMs` 与可选 `Plan`；受理不等于效果已确认，命中、资源与位移须由终态或后续实测确认。
- **候选事务（B09 已接调度）**：仅在普通战斗循环且无激活 Plan 时，候选键才走候选路径；每键只调用一次 `BuildCandidates`，绝不并行调用旧 `Resolve`。`build` 返回 0 项按 `NoDecision` 继续扫描下一条规则；1–3 项按声明顺序经 `ResolverCandidateGate` 只读预检，仅**明确**的环境冲突跳过（已知读条/位置锁放不下、目标超距、视线阻挡、同源禁向/锁向（B10 `FacingGateEvaluator`）、当前帧明确的位移路径不安全），不切目标、不冻结目标、不占请求配额、不写拒绝记忆/射程反馈/计划或状态。4 项、跨 lane、重复 `LocalId`、动作键不在目录、计划步数超限等非法整批拒绝且不执行部分结果；`build` 未支持/被拒/抛异常同样不回退该键旧 handler。**资源、动画锁、窗口/排队等待、`HoldCasts`、用户禁令、目标冻结/实时校验失败不参与只读跳过**：首个未被预检跳过的候选进入唯一正式提交；校验失败即停，不试下一候选、不回退。合法非空批次全部被预检跳过时结束本帧新动作，不回退旧 handler 或低优先级规则；仅当首选是唯一超距证据时经 `LatestRangeFeedback` 发布只读接敌需求，不建 attempt、不占配额、不写拒绝记忆。选中后若宿主替换为另一实际动作，仍按实际动作做 `ValidateLive` 与提交门复验，失败不回退。`NotifyCandidateAccepted` 仅在请求成功且 attempt 已记账后、原 `Submitted` 事件之前调用一次；`Plan` 只随本次受理传递。通知抛异常或返回失败只记诊断：不回滚已发请求、不改账本终态、不重试、不重发；重复回执、超时、停止、换代均不产生第二次通知或恢复计划。未声明候选的键、旧 v1/v2 包、激活 Plan、脱战/倒计时预拉等仍走旧 `Resolve` 路径。
- **纯前瞻**：`Rotation.WithOutlook(callback)` 声明纯前瞻回调，每次有效决策至多调用一次，返回 `OutlookPlan`（`HorizonMs` 在 `(0, 500]` ms，未来 GCD 前缀 ≤8 步，可选 `StationPreference` 驻留偏好），不产生动作、不写状态、不回写已完成求解；视界越界或步数超限时整份丢弃。B09 仅完成代理侧 `InvokeOutlook` 调用能力；**B12/B13 起调度器已调用它**（普通战斗 Resolver 决策点至多一次，仅 v3 且显式 `WithOutlook`），只消费首步可信读条并发布只读停步预告：不是受理承诺、不建冻结、不写承诺、不授滑步信用、不证明停稳；旧 v1/v2/无 `WithOutlook` 零行为变化。详见「执行窗口与提交门」的 Outlook 条目。
- **兼容与现状**：旧 v1/v2 通道保持不变；v1/v2 包声明 `WithCandidates`/`WithOutlook` 以 `InvalidDefinition` 整目录拒绝，不降级启用或静默忽略。v3 包也须显式注册才启用候选/前瞻；未附加候选的键仍走旧 handler。**B09 已接通候选构建/受理的调度事务**（`PackageRotationProxy`/`RotationManager`/`ResolverCandidateGate`/`CombatScheduler`），并覆盖动态 v3 测试包经真实 `RotationManager`+`PackageRotationProxy`+`CombatScheduler`，以及真实 `CombatRoutineService` 宿主路径的端到端候选用例；**B12/B13 已接通 `InvokeOutlook` 调度**与只读预告桥。B10 已接共享方向门与位移归属（见上）；B11 已完成黑魔确定性修正；B12 黑魔仅受限窗口 `Gcd:blackmage-gcd-window` 声明 `WithCandidates`+`WithOutlook`（旧 `Gcd:blackmage-gcd`/`Ogcd:blackmage-ogcd`/`Always:blackmage-idle-ogcd`/`Pull:blackmage-pull` 未迁移），B13 武士仅声明 `WithOutlook`（未上 `WithCandidates`）；其余 21 个生产 ACR 未声明，完整迁移未完成。

## 框架扩展回调与共通技能

### AoE 选敌建议

使用 `rotation.AoeTargeting((frame, context, targets) => decision)` 接入框架目标选择器：

- `targets.Candidates` 已通过通用检查与最高副本优先级过滤，`targets.Enemies` 为可计入伤害的敌人，`targets.ExcludedEnemies` 用于排除会波及受保护或未进战敌人的范围；包不得引入候选外的主目标。
- `AoeTargetingQuery.Score` 支持圆形、扇形、直线等 `IAoeShape`（计入主次目标威力与自身 DoT 续时增量）；`IsBetter` 按收益、当前目标、用户优先级与实体 ID 稳定决胜。
- 有效的 `AoeTargetingDecision` 经 `ICombatFrame.AoeTargeting` 回传给循环；硬目标仍按通用及副本规则独立选择。仅在目标选择器开启、活动 ACR 运行且无活动序列的副本战斗中调用。

### 自动 AoE 减伤与死刑减伤

- **团伤减伤**：`rotation.Mitigation((frame, context, request) => action)`。开启宿主「自动减伤」后，框架按在线 `AoeActions.json`、已加载时间轴 `Events`（`Raidwide`/`MultiHit`/`Bleed`/`Stack`/`Spread`）识别副本敌方读条（3 秒前置窗），并按在线资源识别普通分摊、连续分摊（`MitigationRequest.MarkerKind == MultiHitStack`）与分散特效或 BossModReborn 预测。仅观察到特效时 `CasterObjectId` 与动作 ID 为 0，框架按观察时刻加 3 秒估算 `ImpactAtMs`。
  - 宿主会在 `MitigationRequest.Forecast` 上附带本地玩家的存活预测（`PredictedDamage` / `EffectiveHp` / `Lethal`，致死判定含 5% 伤害浮动余量）。基线来自同动作历史实际受伤（按观测时减伤还原），再按当前覆盖命中时刻的玩家减伤、施法者伤害下降与护盾折算；没有同动作样本或非本地目标时为 `null`。循环可用它在常规减伤之外决定是否补个人盾或无敌。
  - 回调返回 `new MitigationAction(key, ActionTarget.Self)` 或（`CasterObjectId` 有效时）`ActionTarget.ForObjectId(request.CasterObjectId)`；`key` 必须是当前目录已声明的 oGCD。不适用时返回 `null`。同一读条或同批标记成功提交后去重。
  - 需要连续施放时，将前置动作的 `IsPreparation` 设为 `true`，并在包上显式声明 `ContractVersion` 为 2 或更高版本（当前 `Current = 3`）。宿主等待该动作确认，随后可针对仍在有效窗口内的同一机制重新调用回调，例如先上个人盾再转团盾，或坦克先开长减再补短减。后续动作走常规插槽检查，成功提交后去重。
- **死刑减伤**：坦克循环通过 `rotation.TankBusterMitigation(callback, includePartyTargets: false)` 在 4.5 秒前置窗内接收宿主匹配的 `TankDeathSentence.json` 读条、已加载时间轴 `TankBuster` 事件、周围 Boss 对坦克的非可打断单体读条兜底、`TankBusterVfx.json` 特效或 BossModReborn 预测，确认目标位于 `MitigationRequest.TargetObjectId`（命中时间轴事件时附带 `DamageType`、`Severity` 与 `IsMultiHit`）。`includePartyTargets: true` 时在自身死刑与团伤之后额外处理指向队友的死刑；仅靠特效标记或 BossMod 唯一读条反推的候选只保护坦克队友，非坦克队友需由死刑名单读条/时间轴或 BossMod 受击人位掩码明确点名才会触发。
- **循环内读取开关**：通过 `ICombatFrame.AutoMitigationEnabled` 读取本帧「自动减伤」状态；通过 `ICombatFrame.AutoPotionEnabled` 读取宿主「自动爆发药」（`CombatRoutineSettings.AutoPotion`，默认关闭，作为浮层第 5 个框架开关 `FrameworkCombatToggle.AutoPotion` 下发）状态；通过 `ICombatFrame.DungeonSaveBurstDisabled` 读取宿主「副本道中保留爆发」（`CombatRoutineSettings.DungeonSaveBurst`，默认开启）状态，全职业共用一份设置且不重复声明在各 ACR 中。
- **停手状态**：ACR 处于运行或手动暂停时，命中以下任一条件即暂停动作提交与时间轴派发，并取消当前读条、原生队列动作与战斗动作（开启 `AutoAutos` 时同时抑制平 A），条件消失后恢复：
  - 在线 `AEAssistDev/Resources/main/NoCastingStatusV2.json` 停手规则表（旧版 `NoCastingStatus.json` 保留给未升级客户端），区分全程停手（`FullDuration`，如热病）与结束判定停手（`OnExpire`，如加速度炸弹、极度警戒）：前者在状态存在期间全程抑制，后者在剩余时间进入提前停手窗（默认 `1.5s`，可按规则覆盖 `leadMs`）或剩余时间未知时才触发抑制，并在倒计时期间收紧 `MaxCastTimeMs` 避免长读条跨过判定时刻。`OnExpire` 规则可带可选 `hazard`（`facingCone` / `selfCircle`，只有会波及队友时才停手）与 `holdMovement`；规则级 `holdMovement` 与顶层 `holdMovement` 数组在状态存在期间通过 `WorldHints.ImminentSpecialMode = NoMovement` 禁止 ACR 突进/位移技能，不停动作、不锁玩家手动移动；
  - BossModReborn IPC：`BossModReborn.Hints.ForceCancelCastMechanic` / `ForceCancelCastMechanicAI`（兼容旧版 `BossMod.Hints.*`，`ForceCancelCast`）取消当前读条并拦截新读条；`BossModReborn.Hints.SpecialModeType` 为热病（`Pyretic = 1`）或冻结（`Freezing = 3`）且 `SpecialModeIn <= 1.0s` 时触发动作抑制（`SuppressActions`）；
  - 反向 IPC 端点 `AEAssist4.TriggerNoCasting`（定时抑制，上限 30 秒）与 `AEAssist4.EndNoCasting`（提前解除）。
- **本地记录**：在「在线数据中心 → 本地记录」可记录未收录的副本敌方群体伤害技能至配置目录 `OnlineData/RecordedAoeActions.json`（要求同笔结算对至少 4 人小队全员造成伤害）。

### 框架共通技能

「共通技能」页配置对全部职业生效，ACR 无需在动作目录中声明这些技能：

- **手动技能插队**（`QueueManualActions`）：ACR 运行时将 PvE 战斗中手动按下的热栏技能排入下一可用窗口（地面技能保留原生操作）；配套开关 `ClipGcdOnManualMovement`（默认关闭）开启后，前冲步、以太变移、回避跳跃、地狱入境、地狱出境与速涂不等插入窗口立即释放（会推迟下一发 GCD）。
  - 角色静止、所在走廊地格尚未采明且没有其他危险或限制时，手动热栏读条可忽略单由该地格产生的零时限。自动动作、移动保护、状态限制、强制断法和游戏自身的施放检查照常生效。
- **自动盾姿**（`AutoTankStance`）：启用战斗调度后，坦克在 PvE 战斗内外自动开启盾姿（无需选择 ACR）；优先读取内置职业定义的 `IJobClient.TankStance`，未提供盾姿时按基础职业回退至宿主内置盾姿映射（剑术师/斧术师/暗黑骑士/绝枪战士）。
- **自动平 A 管理**（`AutoAutos`）：启用战斗调度后，在开怪倒计时或停手抑制期间自动关闭平 A。
- **恢复与驱散**：自动康复（`AutoCleanse`，默认开启）使治疗职业在 PvE 战斗内外自动对持有可驱散负面状态的小队成员使用康复（H1 按小队列表从上到下，H2 从下到上，占星命运之轮引导期间跳过；内置 4 个治疗 ACR 已统一收归宿主管理，外部 ACR 若显式声明 `esuna` 设置则避让）；内丹血量阈值（默认 30%，0 关闭）、浴血血量阈值（默认 50%，0 关闭，仅近战且存在可攻击敌人时）与醒梦 MP 阈值（默认 80%，0 关闭）在 PvE 战斗中按职能与阈值自动施放。
- **自动复活**：默认开启（允许读条复活默认关闭），范围可选仅小队 / 小队和团队 / 所有玩家，在 PvE 战斗内外按「治疗 → 坦克 → 其他职能」与「小队 → 团队 → 其他玩家」排序，跳过超距、视线阻挡或已有复活邀请的目标。
- **移动与防击退**：远敏 PvE 非战斗移动中自动速行（`AutoPeloton`）；启用战斗调度且接入 BossModReborn 时，`AutoAntiKnockback` 在预测击退前（3 秒前置窗）自动使用亲疏自行或沉稳咏唱。
- **打断**：统一由宿主「自动打断读条」（`AutoInterrupt`，默认开启）控制，在 PvE 战斗中按职能使用伤头（远敏）或插言（坦克），优先打断射程内、视线可达的当前目标，其次选剩余读条最短者（保留当前目标），并自动跳过骑士武装戍卫、机工火焰喷射器与舞者跳舞/即兴表演期间；支持浮层快捷开关与时间轴 `interrupt.on`/`interrupt.off` 控制，若外部 ACR 显式声明了 `"auto-interrupt"` 设置则仍自动让权。
- **读条保护**：`CastSettleHoldMs`（断条防抖窗口，默认 `500 ms`，范围 `0–2000 ms`，`0` 关闭）在战斗读条因移动被打断后暂缓新读条，期间仍允许瞬发与能力技；`CancelCastOnDeadTarget`（默认开启）在战斗读条期间若目标死亡，或复活目标已存活/已有复活状态（`148`/`1140`）时自动打断当前读条并清理待发队列（忽略坐骑与任务道具）。

## 加载与热重载

```mermaid
sequenceDiagram
    participant Host as RotationManager
    participant ALC as 可回收 ALC
    participant Entry as PackageEntry
    participant Session as RotationSession
    Host->>Session: 拒新回调，drain，投递 Exit
    Host->>Host: 移出 registry，注销翻译表与聊天指令
    Host->>ALC: 释放 package root 后 Unload
    Host->>ALC: 以 stream 加载 目录名.dll
    ALC->>Entry: 校验 ContractVersion 与 package id 后创建唯一入口
    Entry-->>Host: RotationInfo 与 fluent Rotation
    Host->>Session: Freeze 并校验 callback、UI、binding、动作目录
    Host->>Host: 原子发布完整 snapshot
```

- **break-before-make**：先彻底关闭旧会话并卸载旧 ALC，再流式加载磁盘新 DLL（`File.OpenRead` + `LoadFromStream`，不锁盘）。同目录同名 `.pdb` 存在时一并流式读入；读取失败或与 DLL 不匹配时记 Warning 并退回无符号加载；不存在时静默退回。
- **目录事务边界**：任一 rotation、callback、schema、action catalog 或容量校验失败时整目录拒载并回滚全部已分配资源，本轮该目录缺席。`ReloadAll` 原子替换 snapshot（读者可见完整旧、空、完整新三种状态）。
- **重载入口**：仅通过游戏内 ImGui「重载全部 ACR」/「重载指定 ACR」触发，无作者侧重载 API，启动不自动加载。指定目录重载失败时不悄悄切换到其他目录。

## Update

一帧内的阶段顺序见 [combat-routine-frame.svg](diagrams/combat-routine-frame.svg)。核心约束：**每帧至多一次动作提交**；请求被接受仅表示 `Submitted`，同一 attempt 最终恰好一次进入 `Confirmed`、`Rejected`、`TimedOut` 或 `Cancelled`。解析、实时校验或提交失败即结束本帧新动作路径，不自动重试。

### 规则触发序列（Plan Trigger）

resolver 可返回 `ResolverResult.RequestPlan(planRequest)` 请求激活已声明的 plan：`Accepted` 时本帧不出动作，下一帧起由 plan 接管；`Busy` 或 `UnknownPlan` 返回结构化拒绝并继续后续规则。触发条件必须可被序列自身解除以防重触发。外来提交（强制请求、宿主 utility 或普通规则）不推进也不失败活动中的 plan。

### `ActionCatalogKey` 与动作 ID

- `ActionCatalogKey` 是跨等级同步、跨补丁的稳定声明身份：用于 `RequiresReplacementResolution` 升级解析、多规则映射到同一实际 ID 的防重记录（`ExecutionHistory.ActionKey`）、区分 Action/Item 命名空间，以及自定义 opener、i18n、外部时间轴与诊断日志。
- 技能允许升级或变形时，设置 `RequiresReplacementResolution`。常规敌方 GCD 只允许使用目录中的规范 ID 时，设置 `RequiresExactActionId`。两项默认关闭，不能同时开启。同一规范 ID 的所有声明必须一致。
- 两种模式都会采样实际 ID。需精确匹配的技能发生替换时，选招和前瞻应跳过该候选，继续评估其他技能。若错配发生在提交前，宿主会拦截该次常规请求。手动输入、计划及预拉不走这条提交保护路径。
- 裸 `uint` ID 仅用于游戏权威接口：事件关联、`ActualId`、实时校验、`UseAction` 与状态 ID。

### 宿主运行前提

宿主保证进入普通 resolver 与 Plan 推进时满足：
1. `SupportedJobs` 匹配当前职业（切职自动 `Exit`）。
   `RotationInfo.ContentKind` 可选声明 `Both`（默认）/ `Normal` / `HighEnd` / `Pvp`：宿主按当前副本是否高难过滤日常/高难首选列表，并在场景切换时把不兼容的当前 rotation 替换为首选或兼容候选。
2. 玩家存活且未处于读图过渡。
3. 战斗相关性 gate 通过：玩家自身或当前目标进战（`FrameQuery.IsCurrentTargetInCombat`）；倒计时期间仅接受 `PrePull` 动作，倒计时末尾开怪窗口允许正常起手，已激活 Plan 可继续完成。
   调度运行时，若玩家和当前目标均未进战、无倒计时、不在开怪窗口且无激活的 Plan，宿主优先调用 `Pull` 队列做脱战准备。若没有决策且已开启主动攻击并选中有效敌人，宿主会按常规顺序调用 `Always → Gcd → Ogcd`（受执行窗口限制）。这时 `ICombatFrame.IsProactiveAttack` 为真，`Encounter.InCombat` 仍为假；复用战斗连击与量谱规则，不重置战斗计时，不启动爆发、药品或计划，不切换攻击目标。坦克的迷宫道中小怪不走这条回退路径。宿主「主动攻击」默认关闭，关闭时仍允许非伤害的自身或友方准备动作。坦克在迷宫道中的自动拉怪独立受职业开关控制，拉怪意图（包括自身中心 AoE）须标记 `DungeonTrash`。请在动作目录中正确声明目标类型、`IsOffensiveAoe` 和 `AoeReplacementId`。开启仅授予开怪权限，不会启动或恢复循环。倒计时起手与跟随已进战的目标参战不受该开关影响。

Forced 请求、High 请求、宿主 utility、`OnUpdate` 与 timeline 不受战斗相关性 gate 阻拦。

### 执行窗口（`ExecutionWindow`）

- **时间推导插槽容量**：每插消耗 `WeaveLockBudgetMs`（600 ms），`WeavesThatFit = ⌊(GcdRemaining − AnimationLock − Latency − SafetyMargin) / WeaveLockBudgetMs⌋`，并由宿主策略上限封顶。
- **不与 GCD 排队重叠**：GCD 剩余进入排队窗口（`ActionQueueWindowMs = 500ms`）后关闭 oGCD 队列（`CanSubmitOgcd == false`）。
- **插槽时机（`WeaveTiming`）**：`Asap`（有位即放）与 `SecondHalf`（`GcdRemaining ≤ (GcdDuration − 后摇估计) / 2` 后开启；进入后半段后后续插槽按 `Asap` 处理）。
- **第三插**：常规决策受 `CombatRoutineSettings.AllowTripleWeave`（默认关闭）封顶；plan 连续声明的 oGCD 步骤不受此开关限制，只要物理时间容得下即放行。
- **周期校准**：`GcdCycle` 由宿主检测 GCD 结束时刻跳变递增，自动归位周期计数；plan 的 GCD 步骤携带 `HoldGcdCycle` 时关闭本周期剩余窗口直至进入排队窗或周期翻页。
- **当前运动约束与提交门（B08）**：`CastSubmissionGate` 优先使用 `ExecutionHostState.MaxStationaryMs`（同源纯驻留上限，由 `MotionConstraintBudget` 计算；配 `ExternalMaxCastTimeMs` 与 `StartDelayMs`），否则回退旧 `MaxCastTimeMs`/`slackToDeadlineSec` 路径（旧字段保守、不含滑步信用，不放宽）。可滑步读条（`castTimeMs > 0` 且位置锁为 0）经 `MotionConstraintBudget` 按 `VerifiedSlideMs` 折算必要静止时间：**设计/单测口径 400ms**，求解器默认滑步窗 450ms、提交门默认 `DefaultSlidecastWindowMs = 450`；位置锁（含读条后额外位置锁）、引导与旧字段不享滑步信用，瞬发不受读条预算限制。有 `MaxStationaryMs` 时允许后仍以旧 `slackToDeadlineSec` + `IsActionLockedByDeadline` 作硬约束；100/101ms 起手等待边界仅在预算单测覆盖（宿主 `StartDelayMs` 当前恒 0，起手等待尚未接源）。
- **实测移动与 800ms 起步锁存（B08）**：`IsMoving == true` 或 XZ 速度平方 `>= 0.25`（约 `0.5 y/s`）判为实测移动；此时 `castTimeMs > 0` 直接以 `MeasuredMovement` 拦截（即使起步锁存到期或采样过期），瞬发放行。`MovementStartLatch`（800ms）对同一次移动请求只武装一次、重复采样不刷新期限，到期后同一持续饥饿信号不重新武装；到达并释放、请求撤销、手动接管、请求/目标/会话变化提前解除；活动期作为 `HoldCasts` 阻断硬读条。
- **StopFlush 边界（B08）**：`MovementArbiter` 在 GCD 归零后连续停步超 150ms 自动破锁并进入 600ms 冷却，`out_of_range`/`los_blocked` 豁免，到达后清理；与 800ms 起步锁存相互独立。`CombatScheduler.IsStopFlushDeferringCast` 在需停手且 `PlannedNextCastMs > 0` 且（GCD 余量 > margin、玩家移动中或等待仲裁停步）时暂缓提交。
- **共享方向门与位移归属（B10）**：`CombatObjectiveBuilder` 逐帧发布 `FacingConstraintSnapshot`（多眼/反向/非眼同向/薄冰/强制移动/显式锁向/格挡/全局禁向保留原因与时窗；同观测宽窄弧按生效窗去重且只计一次；可行弧取交集，无安全交集 `NoSafeArc`），经 `MechanicsSolverHintsAdapter → WorldHintsFrameOutput.FacingGate → ExecutionHostState.FacingGate` 同源供 B09 候选只读预检与 B08 正式提交门/`ValidateLive` 共用（`FacingGateEvaluator`）；快照不可用/未解析/读条未知回退旧 `SuppressTargetFacingActions` 与实时护栏，外部/手操背对始终阻断，不改变默认角度。`MechanicsActuationCoordinator` 在位移受理记账后登记预期，`TacticalActuationBridge` 逐帧观测实测落点：仅回执已到、坐标进入匹配且安全的落点才确认并允许重锚（`ReanchorAllowed`）；FireAndForget 未落地、回执先于坐标、坐标先于回执、击退重叠、队友换位、滑行跨坑、落点越界/坑内、拒绝/超时/取消/换代/会话变化/过期均不重锚；到期只清空间预期、不改账本终态。
- **Outlook 纯前瞻与受理后冻结（B12/B13）**：`CombatScheduler` 在普通 Resolver 决策点（`candidatePathAllowed`：非脱战/非预拉/无激活 Plan，且未被 Forced/热栏/宿主 utility/预约冲刺/机制技/位移/减伤/框架技/姿态/副本技能/Plan 抢占）于候选构建/旧 `Resolve` **之前**调用 `InvokeOutlook` 一次（`SupportsOutlook` 为真，即 v3 且显式 `WithOutlook`）；暂停/停止/禁用/死亡/切图/占用/无目标时 `ExecuteFrame` 提前返回而不调用；v1/v2/无 `WithOutlook` 无调用、无诊断、零行为变化。`InvokeOutlook` 异常或返回 `Faulted/Rejected/Invalid/NoPlan` 只隔离为诊断并撤销旧预告，不中断候选/旧 `Resolve`、不当作安全证明、不加请求/不占配额。只消费 `Gcd.GetStep(0)`：`CastTimeMs>0`、`0≤StartOffsetMs≤HorizonMs≤500`、首步目标为当前目标、当帧动作采样 `Availability==Available`/`IsUnlocked!=false`/`IsResourceSufficient!=false`/`ResolvedId>0||CanonicalId>0` 才发布；**不要求 `IsUsable`/`IsOffCooldown`**，`PositionLockMs` 随预告携带但不据此冻结。预告经 `OutlookCastPreviewChannel`（`IOutlookCastPreviewChannel`/`OutlookCastPreview`）发布：`Generation` 发布递增，过期或时钟回退清除。P11 `MovementService` 与 P5 `CombatRoutineService` 仅在真实移动、非危险/非紧急破锁、非手动接管时只读消费 StopFlush 余量/预停，`CombatObjectiveBuilder` 只读消费预告（仅无承诺/未读条/无 pending 硬读条/目标匹配时填 `NextCastDurationMs`/`StopFlushMarginSec`）；均不建冻结、不写 `CasterMoveCommitment`、不置 `IsCasting`、不授滑步信用（`NextCastSlidecastEligible` 仍只来自承诺）、不证明停稳。**未获选/仅预告/请求被拒不冻结**：`_pendingQueuedCast` 只在 `host.Request` 成功且 attempt 记账后，对实际提交的硬读条 GCD（`queuedHardcastMs>0`）建立，并由 P5 置 pending freeze；瞬发 GCD 受理清旧待发。请求受理/提交失败在 `Commit` 的 `Submit` 后撤销（`castDeferred` 保留预告继续驱动 StopFlush）；暂停/停止/禁用/手操待选/换目标/切阶段（轴/阶段/代次）/attempt 拒绝/超时/取消、Restart/Unload/换 scope/`ExecuteFrame` 提前返回均撤销预告与 pending。观测：`TryGetOutlookCastPreview`/`IsPendingQueuedCastFreezeActive`/`IsPendingQueuedCastActive`/`IsStopFlushDeferringCastNow`。
- **B08 未验证边界**：全量 23 职业 ACR 未运行/未迁移，生产 ACR 仍只读旧 `MaxCastTimeMs`；宿主 `StartDelayMs` 当前恒 0；180ms 到达提前解除仅锁存状态机断言；v3 `ActionConstraintView` 合并未端到端验证；B09 已接候选调度，`InvokeOutlook` 已由 B12/B13 接入；B08 范围内无生产 ACR 试点；异步 150/151ms 与连续 2s 为对应单测/调度器测试，不等于全职业实战验证。
- **B09 边界**：候选事务在宿主测试与动态 v3 测试包/真实服务宿主路径中验证；B09 时无生产 ACR 声明候选，B12 起黑魔仅受限窗口声明；`WithOutlook` 已由 B12/B13 接入（B09 时仅代理可调用）；B10 的共享方向门与位移归属已接（见上），候选预检的禁向/锁向判定与正式提交门同源；`ResolverCandidateTransactionTests` 不等于全职业实战或回放验证。
- **B10 边界**：全量 23 职业 ACR 未运行/未迁移，ACR 试点已推进至 B11–B13（B12/B13 见下）；`ReanchorAllowed` 仅在 `MechanicsCoordinator`/`TacticalActuationBridge` 暴露，`SyncRealtimeGuard` 尚未消费，重锚决策仍走旧逻辑；attempt 终态（拒绝/超时/取消）到 `DisplacementAttributionTracker` 的实时回调未接，终态清理当前依赖显式调用与位置/击退观测；方向约束只覆盖宿主共享门与候选预检，不改变默认角度/实时护栏；旧包经回调上下文发布/撤销的位移租约在自动凝视感知→接收槽→构弧与方向门链路中仍可见、可撤销并到期失效；`FacingAndLandingTests`/`ForbiddenFacingArcHostTests`/`MobilityLeaseIntegrationTests` 为宿主测试，不等于全职业实战或回放验证。
- **B12/B13 边界**：黑魔仅受限窗口 `Gcd:blackmage-gcd-window` 声明候选+纯前瞻，完整 Gcd/Ogcd 迁移未做，旧 `Gcd:blackmage-gcd`/`Ogcd:blackmage-ogcd`/`Always:blackmage-idle-ogcd`/`Pull:blackmage-pull` 未迁移；非受限帧候选探针（`SupportsCandidates` 查询 + 0 项返回）每帧调用未按原 100ms 帧口径量化。黑魔 `eval-acr` `rPPS=409.26`（`+0.00%`）仅不退化、不是收益证明；FRU Axis 为离线 L1–L5（既有 1 warning）。武士仅 `WithOutlook`、未上 `WithCandidates`；自动夜天/默想为 B15b 默认关闭的独立私有设置实验（夜天仅门控级验证，不进入公开浮层控件，见 `acr/docs/ai-acr/samurai-baseline.md`），`SamuraiResidualOverride` 仍仅离线；`eval-acr` `rPPS=468.47`（`0.00%`）仅不退化，M10S Axis 离线 PASS 0 warning。Outlook 在真实 Movement/P11/StopFlush 完整链路、真机/RTT/真实请求拒绝/超时回包与真实回放未验证；`eval-acr` 内置 10 场景不含 FRU。

### 帧输入面（`ICombatFrame`）与派生查询（`FrameQuery`）

- **玩家**：身份、职业、等级、`Role`（按职业消歧后的 1 坦克 / 2 近战 / 3 远程物理 / 4 治疗 / 5 法系；游戏 `ClassJob.Role` 把远程物理与法系都记为 3）、位置/朝向/hitbox、HP/MP、读条、移动、死亡、战斗状态、当前目标。
- **小队**：槽位（1..8）、ObjectId、职业、`Role`、等级、HP/MP、位置/朝向/hitbox、读条、可选中、死亡。
- **实体**：位置/朝向/hitbox、读条、可选中、敌对、死亡、HP/MP、目标、训练假人、Boss 标记、护盾百分比。
- **无敌目标**仍可选中。`EntitySnapshot.IsInvincible` 为真时，`TargetSelection.Collect` 和默认范围命中统计会跳过该实体。自行遍历实体的输出规则也应检查此标记。需要敌方目标且效果不依赖伤害的自动动作可设置 `ActionIntent.AllowInvincibleTarget`，其余准入条件照常生效。
- **状态**：挂载者、状态 ID、施加者、剩余毫秒、层数、可驱散；按 `(targetObjectId, statusId)` 查询使用 `FrameQuery.Status`。
- **动作状态**：解析后 ID、解锁、可用、冷却、充能、复唱组、咏唱、射程、目标兼容性；需按游戏射程与视线实时判定时调用 `frame.IsActionTargetReachable(actionKey, targetObjectId)`（帧内缓存，返回 `null` 时回退距离筛选）。
- 同一目标的同一常规 GCD 至少连续被本地拒绝 3 次，且首末拒绝间隔达到 40 毫秒时，宿主暂缓重试 500 毫秒。常规 GCD 回调可通过 `frame.IsGcdRetryDeferred(actionKey, targetObjectId)` 查询候选，返回 `true` 时继续评估其他动作或目标。该提示不改写动作采样和执行历史。手动、计划、预拉与前瞻不应将它视为技能冷却。未实现该查询的帧默认返回 `false`。
- **遭遇**：战斗状态、`CombatElapsedMs`、倒计时、区域/内容、副本状态、天气、PvP、高难、等级同步与同步等级、Boss 战/副本任务/深层迷宫、读图过渡。
- **调度开关与外部提示**：`AutoMitigationEnabled`（全局自动减伤）、`BurstDisabled`（禁止爆发与爆发药）、`AoeDisabled`（禁止范围伤害动作与 AoE 推荐）、`IsProactiveAttack`（脱战主动攻击授权）、`HoldCasts`（因移动断条防抖或外部机制禁止发起新读条）、`HasAnyDispellableStatus`（全场可驱散状态预聚合，`null` 表示未预聚合），以及 `WorldHints`（来自 BossModReborn 与内置机制的摘要：`IsAvailable`、`MaxCastTimeMs`（保守上限，不含滑步信用）、`MaxStationaryMs`（同源纯驻留上限，已扣可行行程/必要等待/一次退出余量；无硬截止且安全未知为 `null`；不含滑步信用）、下次停手/易伤窗口、`ImminentSpecialMode`、方向禁区、`ShouldCleansePlayers`、站位与位移安全标志）。`MovementPlan` 等未来停步意图不是当前可读条授权，当前约束以 `MaxStationaryMs`、实测移动与提交门为准。
- **职业量谱（`frame.JobGauge`）**：覆盖除青魔外的全部战斗职业，按种类读取（如 `frame.JobGauge?.Dancer is { } gauge`），不匹配或缺失为 `null`。
- **通用派生 helper（`FrameQuery`）**：`HpPercent` / `MpPercent`（分母缺失或 ≤0 返回 `null`）、`HitboxDistanceYalms`、`TryPartyEntity`、`HasDispellableDebuff`、`CodaCount`。

当前帧不提供的字段（勿写依赖分支）：

| 缺失项 | 说明 |
|---|---|
| 逐实体移动标志 | 仅玩家级可读，实体字段恒 `null`（角色 `InCombat` 读 `StatusFlags.InCombat`，非角色为 `null`） |
| 青魔法师量谱 | 游戏与 Dalamud 无该量谱结构 |
| 骑士忏悔连击段、枪刃连击计时上限、舞者完整舞步数组 | 底层 API 未暴露或单位/宽度不一致（舞者核心五字段已提供） |
| 条件位集（受控/骑乘/剧情等） | 仅提供读图过渡；控制类走状态表 |
| 互动物件细分类、仇恨（enmity）、地面 AoE 落点 | 无来源 |

## 作者交互与 UI

Standard 是唯一作者 UI，运行期统一渲染为三大独立浮窗：**Popup 1（`hotkeys` 图标热键栏）**、**Popup 2（`controls` 无圆点胶囊开关栏，由 `UiControl.ShortLabelKey` 提供短标签）** 与 **Popup 3（ACR 总览窗：更新日志 `Changelog` + 分段设置 `SectionKey`/`DescriptionKey` + 自定义面板 + 样式 + 内嵌/可弹出独立面板）**。

- 包可直接使用 `AEAssist4.ACR.Common` 的 `AcrStandardUiBuilder` 流式装配 `RotationUi`，并继承 `PriorityDebugPanelBase` 实现可弹出独立调试面板经 `rotation.StandalonePanels(...)` 注册。
- 所有 `loc/*.json` 用户可见文案须遵守 [docs/conventions/comments-and-i18n.md](conventions/comments-and-i18n.md#ui-文案写作规范)（标签只写名称、提示简洁、术语统一、双语键与占位符一致），改动后通过 `node tools/check-ui-copy.mjs` 校验。
- 回调经 `AEAssist4.CombatRoutine.Contracts.Authoring` 扩展方法读取本帧不可变设置快照：`ReadBool` / `ReadInt` / `ReadFloat` / `ReadString`（仅 Text）/ `ReadOption`（仅 Select）/ `ReadStringList` / `ReadSteps`。修改在下一帧 publication 生效。
- 命名命令支持附加 `CommandSpec`（摘要、分类、参数声明与示例），供 C# 时间轴脚本参数校验与 `timeline-api.md` / `timeline-api.json` 文档自动导出；`rotation.Facts(...)` 声明 `Bool` / `Int64` / `FiniteDouble` / `Text` 实时命名事实，在 `OnUpdate` 中以静态常量无分配写入 `context.SetFact(...)`。

### 自绘面板同步宿主全局开关与副本模式

自定义页签（`ICustomUiTab`）与独立面板（`IAcrStandalonePanel`）在单次 `Draw` 调用内可通过 `context.HostControls`（`IHostCombatControls`）读写 AE4 的 7 项全局战斗开关（`Burst`、`Aoe`、`AutoInterrupt`、`AutoMitigation`、`AutoPotion`、`DungeonSaveBurst`、`AutoPeloton`）与副本战斗模式（`CombatDutyMode`）。

- `HostControls` 仅在当次 `Draw` 作用域内有效，切勿跨帧或静态缓存；循环暂停、停手或禁用期间仍可读写，可经 `RunState` 展示当前运行态。
- `HostToggleState` 区分玩家偏好（`Setting`）与当前生效状态（`Effective`）：当时间轴暂缓（`Timeline`）、命令爆发抑制（`CommandSuppression`）或依赖开关未生效（`DependencyDisabled`）时，`Setting` 保持为 `true` 而 `Effective` 为 `false`，面板应展示「全局已开，当前受限」。面板写入只修改玩家偏好，不会清除临时限制。
- 切换 `CombatDutyMode` 后，若当前 ACR 不支持目标模式或用户配置了不同的首选，下一帧宿主会按原生规则切换循环。

```csharp
var host = context.HostControls;
if (host.IsAvailable && host.TryReadToggle(HostCombatToggle.Burst, out var burst))
{
    var label = burst.Setting && !burst.Effective ? "Burst (Held)" : "Burst";
    var enabled = burst.Setting;
    if (ImGui.Checkbox(label, ref enabled))
        host.SetToggle(HostCombatToggle.Burst, enabled);
}
```

### 三档绑定

| 档 | 决策方 | 行为 |
|---|---|---|
| `PriorityRequest` | 声明 | 纯值动作模板，目标声明期固定 |
| `Mutation` | 声明 | 写入已声明设置值，下一帧由 ACR 读设置决策 |
| `Command` | 代码 | 回调读帧并返回 `Execute(intent)`（经宿主包装为 Forced 请求走同一校验链）、`Completed`、`Rejected` 或 `RequestPlan` |

plan 无对外绑定名，仅能由 ACR 自身通过 resolver 或 command 按 plan key 请求；外部通过 `Mutation` 影响激活。

### 热键与图标解析

- 同一热键两次成功派发间隔不少于 **1 秒**（宿主兜底，`RepeatDelayMs`/`RepeatIntervalMs` 只能更长）。
- `CombatOnly == false` 的热键在 freeze 期限制为只能绑定 `Command`/`Mutation`。
- 图标解析顺序（`HotkeyIconResolver`）：`IconFile`（内置兼容映射 `Spells/LB.png` → 103、`Spells/Sprint.png` → 104、`Spells/Potion.png` → 20709 到游戏图标；其余相对路径仅按可选外部 `Resources/` 目录回退读取，宿主不随包分发 `Resources/`，并拒绝绝对路径、URI 与 `..`）→ `IconId` → `IconActionId` → `PriorityRequest` 绑定动作的 `CanonicalId` → 退回文本。

### 设置访问失败语义

读取未声明 key 或 reader 与控件类型不匹配时抛出 `SettingAccessException`（暴露 `Key` / `Expected` / `Actual`）。宿主将该 rotation 置为停用（`PackageResultReason.SettingFault`）、记录 Error 与聊天提示并退出当前 rotation，同包其余 rotation 不受影响；需重载恢复。

### Delegate-first 注册示例

```csharp
var rotation = Rotation.Create();
ResolverSetup.Register(rotation);
return rotation
    .ActionCatalog(catalog)
    .Ui(ui)
    .Plans(plans)
    .Command(commands.StartOpener)
    .OnExit(lifecycle.OnExit)
    .OnUpdate(lifecycle.OnUpdate)
    .Events(state.OnExecutionEvent);
```

## 标准 ACR 代码结构范式（`Context + GcdRules + OgcdRules + PriorityPhase`）

全仓 23 个生产 ACR 包与外部模板 `templates/ExternalAcr/StarterAcr/` 统一采用「轻量帧核上下文 + 分层模态规则链 + 单帧前瞻缓存」职责拆分（`BardAI` 同时保留 `Core/`、`Rules/` 子目录命名兼容）：

### 职责拆分与入口装配

| 文件 | 职责 |
|---|---|
| `<Job>Context.cs` | 定义轻量帧核 `internal readonly ref struct` 单帧只读上下文（可按 lane 拆为 `<Job>GcdContext` / `<Job>OgcdContext`），仅直接携带核心帧、目标与量谱字段，高频派生查询按需通过 `readonly` 成员结合 `FrameSliceMemo` 延迟求值。 |
| `<Job>GcdRules.cs` | 声明 `PriorityPhase<TContext>[]` 分层阶段表（组合 `PriorityPhase.Table`、`PriorityPhase.SubChain` 与 `PriorityPhase.Rule` 及阶段守卫），只放 `static` 无捕获求值与守卫方法，通过 `PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId)` 自顶向下顺序裁决 GCD 动作。 |
| `<Job>OgcdRules.cs` | 与 GCD 规则表对称，声明 oGCD `PriorityPhase<TContext>[]` 与 `Evaluate(in ctx, out matchedRuleId)`。 |
| `<Job>Policy.cs` | 读取帧快照、构建单帧上下文并持有 `FrameSliceMemo` 与 `GcdForecastMemo`；通过 `GcdEvalMode`（`Execute` / `ForecastConstrained` / `ForecastLosslessInstant` / `ForecastUnconstrained`）驱动同套 GCD 规则链完成前瞻预测，替代手写镜像逻辑；最小外部包也可将其逻辑直接内联于 `<Job>Package.cs`。 |
| `<Job>Tracker.cs` | （按需）纯标量跨帧状态追踪器（如战斗起算时刻、execution `epoch` 与确认记录）；在 `OnUpdate` / 观测入口写入状态，求值与前瞻调用通过只读快照或纯函数读取，保持零可变写入副作用。 |
| `<Job>PackageEntry.cs` | 唯一 `IRoutinePackage`（及可选 `ICombatRoutinePackageHost`）入口，装配 `ActionCatalog`、`RotationUi`、`StandalonePanels`、命名命令、`OnUpdate` 与各 `ResolverLane`。 |

### 零堆分配热路径与规则命名约定

- **栈上上下文与无捕获委托**：上下文类型必须为 `readonly ref struct`（借助 `allows ref struct` 约束传入 `PriorityRule<TContext>` 与 `PriorityPhase<TContext>`）；阶段守卫、规则表与子链委托均须绑定 `static` 方法，禁止闭包捕获、LINQ 与每帧堆分配。
- **单帧缓存、前瞻与调试监控**：同一帧内重复查询敌人、小队或团辅状态时，使用 `FrameSliceMemo<TSlice, TValue>`（或 `FrameMemo`）按帧头身份与切片复用结果；多模态 GCD 前瞻使用内联 4 槽位值类型 `GcdForecastMemo`（按帧头、动作状态切片、目标键、`GcdEvalMode` 与附加标志隔离缓存）；调试面板遥测统一使用 `AcrDebugMonitor<TMetrics>` 按帧头去重采样，并在各 `Resolver` 回调中调用 `monitor.Record(frame.Header.SampledAtMs, lane, ruleId, in result)`。
- **规则 ID 规范**：每条规则使用稳定的小写点分标识 `"<job>.<lane>.<rule>"`（例如 `"war.gcd.combo"`、`"starter.gcd.burst-shot"`），命中后由 `AcrDebugMonitor<TMetrics>` 自动写入定容零分配 `DecisionTraceRing`，供调试面板展示与单测断言。

### 核心宿主与公共 API 工具箱（`AEAssist4.ACR.Common`）

新包或策略重构应直接组合公共原语，避免重复实现：

- `PriorityPhase<TContext>` / `PriorityChain.EvaluatePhases`：通过 `PriorityPhase.Table`、`PriorityPhase.SubChain` 与 `PriorityPhase.Rule` 配合守卫零分配组合分层模态决策链。
- `GcdForecastMemo`（配 `GcdEvalMode`）：内联 4 槽位单帧 GCD 前瞻缓存，配合 `Execute` 与 `Forecast*` 模态统一驱动 AoE 复核、身位预测与技能前瞻，替代手写镜像。
- `MeleePositionalQuery`：`CanEvaluate` 与 `FromPredictedGcd` 基于前瞻 GCD 决策统一推导近战下一发期望身位（处理真北豁免与全向目标排除）。
- `AcrResolverRouter`：`FilterIdleOgcd` 统一过滤空闲窗口插入的 oGCD 决策（仅保留并透传声明 `ActionIntent.AllowIdleOgcd` 的执行意图）。
- `PartyBurstWindow`（配 `PartyBurstOptions`）：统一读取团辅状态表、时间轴爆发窗与 120 秒相位，输出 `RemainingMs` / `ExpectedInMs` 及 `ExpectedSoon` / `CanCarry` 判定。
- `TankDungeonEnmity`（配 `TankEnmitySpec`）：迷宫道中全坦克共用的开怪、拉怪与一仇补仇恨查询（覆盖 `Pull`、`Always` 空闲挑衅、`Gcd` 与 `Ogcd`）。
- `HealerPartySnapshot`（含 `HealerAlly`）：治疗职业共用的 13 字段帧身份缓存小队快照，零分配统计存活可达队友、最低血量与范围伤员数。
- `AoeTargetingHelper`：统一 AoE 选敌准入校验、几何命中计数（圆/矩形/扇形）、基于 `SimulatedActionSpec` 的威力评分，以及 `TryResolveAdvice`（校验并消费 `ICombatFrame.AoeTargeting` 建议，回调复核通过后锁定建议目标）。
- `AcrCommonCommands`：提供标准化 `MitigationSpec` / `UtilitySpec` 与 `ExecuteSelfOgcd` / `ExecuteInterrupt` / `ExecuteShirkCoTank` / `ExecuteAllyMitigation`。
- `AcrStandardUiBuilder`：流式声明 `UiControl`、私有设置、热键、`Mutation`、`Preset`、`Changelog` 与默认 `controls` / `hotkeys` 浮层窗格。

## 验证

```powershell
dotnet build AEAssist4.sln -c Release -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor
```

发布目录约束与完整门禁见 [combat-routine-release-baseline.md](combat-routine-release-baseline.md)。
