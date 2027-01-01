# 目标选择器

目标选择器位于 `src/AEAssist4/Modules/TargetSelector/`，配置类型 `TargetSelectorSettings`（`src/AEAssist4/Config/TargetSelectorSettings.cs`），可独立于 ACR 运行。开启 ACR 时，选敌在同帧早于时间轴与调度器执行，后续阶段直接看到已确认的新目标。

## 设置与通用过滤

Dalamud 服务器信息栏（DTR Bar）的 `AEAssist4` 条目同时显示战斗循环状态和自动选敌总开关，例如「AE4 运行 · 选敌开」。右键切换并保存「自动选择敌人」，保留其他选敌设置。左键在运行时暂停循环，暂停时恢复，停止时启用。Shift + 左键停止循环。暂停或停止循环时，自动选敌仍按总开关独立运行。

也可以通过斜杠命令切换并立即保存配置：

- `/ae target`（或 `/ae target toggle`）：切换「自动选择敌人」总开关；`/ae target on` / `/ae target off` 显式开启或关闭。
- `/ae target priority`（或 `/ae target priority next` / `prev`）：按枚举顺序循环切换「固定选敌优先级」；`/ae target priority <nearest|highest_max_hp|lowest_max_hp|highest_current_hp|lowest_current_hp>` 显式指定模式。

主窗口左侧「目标选择器」采用浮岛三页签结构（「常规配置」/「副本特殊规则」/「场景规则」）。「副本特殊规则」会自动列出所有提供 `Info` 元数据的内置 `IDutyTargetRule` 规则（支持按名称、类型、适用范围与关键词检索），并在玩家身处对应副本时高亮置顶显示。「常规配置」提供以下配置项（默认按场景自动选敌，无单独的智能开关）：

| 设置项 | 属性名 | 默认值 | 说明 |
|---|---|---|---|
| 自动选择敌人 | `Enabled` | `false` | 允许插件自动选中、切换或清除硬目标 |
| 死亡时自动关闭 | `DisableOnDeath` | `false` | 角色死亡时关闭并保存「自动选择敌人」，复活后需手动重新开启；不影响战斗循环 |
| 优先选中攻击标记目标 | `PrioritizeAttackMarkers` | `false` | 在允许候选中优先选「攻击 1」–「攻击 8」（按编号升序），再按其他条件排序 |
| 排除带禁止标记的目标 | `ExcludeIgnoreMarkedTargets` | `false` | 从自动选敌与 AoE 选优中排除带「禁止 1」/「禁止 2」的敌人 |
| 排除训练假人 | `ExcludeTrainingDummies` | `false` | 按帧中 `IsDummy` 标记排除训练假人，不强制清除手动选中的训练假人 |
| 深层迷宫允许选择未进战敌人 | `AllowUnengagedInDeepDungeon` | `false` | 没有合格的已进战敌人时，自动选中最近的未进战敌人。脱战时是否主动开怪仍由战斗循环的「主动攻击」控制 |
| 当前有目标时不切换 | `KeepCurrentTarget` | `false` | 保留已有硬目标（含自动选中的目标），清空后恢复自动选敌。中央终端被捕时可转火本牢房的焦热刑具，日影地坦伽塔无敌时可转火怨火或毒火 |
| 选中队友时仍自动对敌施法 | `AttackEnemiesWhileTargetingAlly` | `false` | 硬目标为队友或友方时保留硬目标不变，改为在后台自动选中敌对目标供战斗循环攻击（不修改游戏硬目标）；队友治疗与自定义热键仍以真实硬目标为准 |
| 固定选敌优先级 | `Priority` | `Nearest` | 供普通副本场景排序：最近、最大生命值最高/最低、当前生命值最高/最低 |

### 高难副本

自动模式读取客户端高难标记和已加载的副本元数据。明确选择「高难」或「日常」时沿用用户选择。高难模式下，普通距离、血量、攻击标记和范围攻击选优均不能自行发起转火。没有规则命中时保留玩家选择，空目标也可保持为空。范围攻击建议与描边独立计算，不改动游戏硬目标。

- 脚本的 `SubmitPriorityTarget`、独占与禁打规则、限时 `RequestTarget` 仍按原有的资格、手动保护、读条及凝视约束裁决。状态胶囊只提示当前有效且尚未选中的转火目标。
- 副本轴的 `schedule.targets` 只在 `focus` 的存活期与可选区间内授权主目标。`aoe` 不授权转火。并列时保留当前目标。没有目标表时，脚本可以显式指定 `SetTargetSelectorPriority`，撤销后停止按该优先级选敌。
- 当前阶段的 `DutyEcsBuilder.TargetRule` 可指定状态条件和目标编号。`Oid` 的正 `priorityHint` 参与排序。没有目标表时，战斗中允许用脚本显式标注的 `isBoss` 补回空目标或失效目标。只标注首领不会覆盖有效的手动目标。换阶段、换图或卸载脚本时停止使用旧规则。

### 通用规则与节流

- **距离与排除**：上限固定为 30 米（水平命中圈间距）。已死亡、不可选中、超距、近期视线被阻挡、当前 HP 为 1，以及带有在线无敌名单（`OnlineDataCenter.InvincibleStatus`，来源 `AEAssistDev/Resources/InvincibleStatus.json`，断网沿用缓存；含剩余时间为 0 的常驻效果）状态的敌人均不参与选敌与 AoE 选优。
- **无敌期间**，宿主每帧根据状态设置 `EntitySnapshot.IsInvincible`，关闭自动选敌时也生效。职业循环暂停对该目标的攻击，继续处理资源、治疗、减伤和机制。没有合格目标时保持选中。开启「当前有目标时不切换」时，仅允许内置副本规则指定的转火。无敌解除后目标立即恢复攻击资格。
- 提交自动攻击前，宿主按最终目标复查无敌状态。手动点击按钮与使用热键遵循相同的目标规则。打断、挑衅、治疗用途的魂灵风息等不依赖伤害的动作可通过 `ActionIntent.AllowInvincibleTarget` 保留敌方目标，仍须满足距离、可选中和技能可用性等条件。
- 多变迷宫和新月岛的自动输出技能也跳过无敌目标。近战暂停对该目标追侧背和自动使用真北，场上没有可伤害的敌人时不自动使用浴血。方向招架和机制避险仍按各自条件处理。
- 自动目标的 HP 降至 1、带有被排除的禁止标记或超出当前场景允许范围时，选择器会切换至其他候选。没有替代目标时释放该自动目标。
- **节流与保留**：默认每 150 ms 评估一次（`TargetSelectorService.EvaluationIntervalMs`）；当前 FATE、排除集合、状态匹配优先集合、策略/AoE 提供者变化或深层迷宫自动目标脱战时立即重评。保留玩家手动选中的友方或交互对象；手动切换到有效敌对目标后保留 1.2 秒（`ManualSelectionHoldMs`）。对于被动的时间轴 `focus` 提权（`TimelineFocusPriorityBoost`），只要玩家手动点选的当前目标仍存活且有效，就不会被其抢回（实时的 `IDutyTargetRule`、状态匹配优先目标 `StatusMatchedPriorityBoost`、攻击标记与用户 `Priority` 仍正常生效）。机制多槽优先目标同优先级并列时，若当前目标已是该优先级下的合格候选，则继续保留而不强制切回首位。倒计时、PvP、死亡、读图与玩家被占用时暂停切换；读条期间仍可自动获取和切换硬目标。同级优先保留当前目标，其余并列在智能场景按距离、在固定场景按最小实体 ID 决胜。

## 按场景自动选敌

`Enabled` 开启时，`SmartTargetContext.Resolve` 按以下顺序判定场景，距离上限、无敌/1 HP 过滤、标记设置、手动宽限期与「当前有目标时不切换」均生效：

| 顺序 | 场景 | 判定与选敌策略 |
|---|---|---|
| 1 | 深层迷宫 | `InDeepDungeon == true`。默认只选已进战敌人（含其他玩家拉进战斗的敌人），同级按距离最近排序。开启「深层迷宫允许选择未进战敌人」后，仅在没有合格的已进战目标时才选择最近的未进战敌人。 |
| 2 | FATE | `ActiveFateId > 0`；仅选同 FATE ID 的敌对单位，优先级为敌对列表内 > 正在攻击自己 > 其他，同组按当前生命值最低排序；无候选时等待。 |
| 3 | 普通副本 | `DutyState == InProgress`、`IsDutyStarted.HasValue` 或 `ContentId > 0`；等起始圈解开后选敌，先比较副本机制优先级，再按攻击标记与 `Priority` 排序。带 `ContentId` 的正式副本战斗中允许已进战且正以本队成员或友方战斗 NPC 为目标的列表外敌人，以及原始敌对标志缺失但能被热分裂弹指定的战斗 NPC；非迷宫且无其他联盟玩家的首领场地战斗中，也允许未入列表的敌对增援（未进战增援排序低于已入表或已交战目标，避免老 8 人团本跨群拉怪）；敌对列表不可用或脱战时可按实体快照回退。 |
| 4 | 野外精英狩猎 | 存在存活且可选中的非 FATE 狩猎怪（`NotoriousMonster` 核对 BaseId 与 NameId）且计入高度差的命中圈间距 ≤ 20 米时进入；仅选狩猎怪，当前已选中狩猎怪保留距离放宽至 25 米。 |
| 5 | 普通野外与房区 | 优先敌对列表内以自己为目标的敌人，再按距离排序。敌对列表为空且未勾选「排除训练假人」时，可选中 30 米内的训练假人（含住宅区训练假人，由 `MemApiCombat.IsDummy` 按 `NameId == 541` 识别）。 |

深层迷宫的未进战备选只用于硬目标，要求明确读到敌人未进战，仍遵守 30 米、无敌、禁止标记、视线与副本排除规则。备选不会参与 AoE 选优。手动选敌保护与「当前有目标时不切换」仍生效。切换此选项不会更改「主动攻击」。

野外挖宝触发无 `ContentId` 的副本绑定时，带宝箱标记的敌对怪物（`IsTreasureHuntEnemy`）在进入敌对列表前亦可入选；其余非机制目标与非本队交战目标仍严格受敌对列表约束，且不启用无敌对标志战斗 NPC 通道或列表不可用/脱战回退，避免收尾或间隙误切周围普通野怪。

## 接入副本规则（`IDutyTargetRule`）

1. 在 Core 实现 `IDutyTargetRule` 并标注 `[Service(typeof(IDutyTargetRule))]`，在 `TerritoryIds` 中声明适用区域（同地图多内容时在规则内复核 `frame.Encounter.ContentId`）。
2. `GetPriority` 只读当前帧，返回 `null` 排除、`0` 无偏好、正数提高优先级、负数降低优先级；同地图多条规则的优先级相加，任一返回 `null` 即排除。
3. `GetExclusiveTarget` 可返回当前机制要求唯一考虑的目标 ID（目标暂时不可选时等待）。
4. `IsMechanicTarget` 可显式确认特殊机制单位的选敌资格。战斗帧使用客户端对热分裂弹（动作 7411）的目标兼容性判断敌对，训练假人保留单独识别。写入机制目标时经 `IMemApiTarget.TrySetMechanicTarget` 复核战斗 NPC 类型与身份。
5. `GetLockedTargetReplacementDataId` 默认返回 0，保留当前目标。仅中央终端的牢房规则启用 `AllowProximityAddWhileTargetLocked`，返回的刑具仍须通过通用过滤和本牢房的距离判定。
6. 实现 `Info`（`DutyTargetRuleInfo`）并提供对应的中英文词条（名称、类型、适用范围、核心规则与可选补充说明），目标选择器界面会自动将其列入「副本特殊规则」页签。

规则按 `TerritoryId` 预分组，单帧线性遍历复用工作表，通用排序无堆分配。

## 联动 ACR 的 AoE 选优

开启「启用 AoE」后，选择器在副本战斗中（`DutyState == InProgress && InCombat == true`）、玩家未读条、ACR 启用且无活动序列时调用当前 ACR 的可选 `IAoeTargetingProvider`（经 `.AoeTargeting(callback)` 注册）。关闭「自动选择敌人」时，AoE 建议与技能目标描边照常生效：

- 副本排除规则先执行，仅最高副本优先级的候选参与 AoE 主目标比较，其余可攻击敌人计入覆盖统计；
- AoE 建议须覆盖至少 2 个允许攻击的敌人，且避开副本排除、禁止标记、无敌和视线阻挡单位。符合范围和副本规则的敌对列表外单位也计入溅射覆盖；
- 硬目标仍按副本与用户策略排序，AoE 建议独立下发给同帧 ACR 供对应技能使用；
- 候选与覆盖缓冲固定为 256 槽，超容回退通用排序；评估受 150 ms 节流控制。

ACR 通过 `.AoeTargeting((frame, context, targets) => decision)` 结合 `AEAssist4.ACR.Common` 的 `AoeTargetingHelper`（含 `TryResolveAdvice` 与目标侧 DoT 增量评分）、`GcdForecastFrame`（GCD 滚动期零分配前瞻帧）与 `AoeTargetingQuery.Score`/`IsBetter`，按即将施放的 AoE 几何形状（圆形、扇形、直线）评估 `targets.Candidates` 与 `targets.Enemies` 的总威力及 DoT 续时收益，同时避开 `targets.ExcludedEnemies`。目前全仓 23 个生产 ACR（坦克 4、治疗 4、输出与限定职业 15）均已接入该回调与 `TryResolveAdvice` 消费路径：

- **机工士**：按散射/霰弹枪/自动弩/毒菌冲击扇形、回转飞锯直线及掘地飞轮/全金属爆发目标圆形预估下一发 GCD 总威力（含命中圈、次要目标衰减与毒菌增益时长）。
- **绘灵法师**：按即将施放的魔法或能力技评估总威力，肖像与彩虹点滴取玩家朝主目标的直线，其余范围输出取目标圆形（见[绘灵法师 PvE ACR](../acr/docs/ai-acr/pictomancer-baseline.md)）。

## 内置副本规则

`[Service]` 单例 `BuiltInDutyTargetRuleCatalog` 以纯 C# `DutyTargetRuleSpec`（`AEAssist4.Mechanics`）集中定义副本规则，由 `DeclarativeDutyTargetRule` 执行。

| 工厂方法 | 适用内容 | 选敌规则 |
|---|---|---|
| `CreateHalatali()` | 魔兽领域日影地修炼所（区域 1245，内容 7） | 坦伽塔（17989）带「火灵的守护」（4175）时，手动选敌宽限期结束后可从锁定的坦伽塔切到怨火（17990）或毒火（17991）。两类小怪均可在敌对列表外入选，仍须通过通用过滤。 |
| `CreateTitanHard()` | 泰坦歼灭战（区域 293，内容 60） | `DataIdTargetRule`：花岗石牢（`DataId` 1505）可在敌对列表外参与选敌，进入可选状态后优先击破，随后恢复常规选敌。 |
| `CreateMandragoraCrew()` | 10 个挖宝副本（区域 558/712/725/794/879/924/1000/1123/1209/1279） | `BattleNpcNameOrderRule`：按 `BNpcName` 连续 ID 顺序独占锁定（洋葱 → 茄子 → 蒜头 → 番茄 → 王后），当前顺位存活期间仅考虑该单位，清完恢复常规选敌。 |
| `CreateWindurstAlexander()` | 温达斯第三巡行（区域 1368，内容 1117） | `DataIdTargetRule`：戈耳狄系统（`DataId` 19805）带绝对防御状态 5377 时排除、无盾时优先级 +1；亚历山大（`DataId` 19804）带状态 5376 时排除。读取帧内状态（含剩余时间 0），移除后立即恢复。 |
| `CreatePilgrimsTraverse()` | 朝圣交错路 91–100 层（1290/1041）、卓异的悲寂歼灭战（1333/1065）与深想战（1311/1063） | `DataIdTargetRule`：卓异的悲寂（`DataId` 18666/18670）要求玩家带光之回音（4560），被侵蚀的食罪灵（18667/18671）要求暗之回音（4559）；不满足或目标停在 1 HP 时排除。 |
| `CreateMesoTerminal()` | 永久幽界中央终端老二（区域 1292，内容 1028） | 「罪犯被捕」α/β/γ/δ（4542–4545）分别对应处刑人（`DataId` 18576–18579）。优先选对应处刑人 12 米内的焦热刑具（18642），包括未标为敌对的刑具。开启「当前有目标时不切换」时，战斗中仅允许从对应处刑人切到本牢房的有效刑具，仍保留手动选敌的 1.2 秒宽限。获得「破狱」（4550）后可打全部处刑人。开场未分配时跳过带「捉拿罪犯」（4546–4549）的处刑人。 |
| `CreateEnuoExtreme()` | 恩欧歼殛战（区域 1362，内容 1116） | `StatusPairTargetRule`：P2 踩塔携带「强制死斗」（5357–5364）期间按偏移量一对一独占锁定配对的「死斗」（5365–5372）小怪并排除其他目标（目标已死或锁 1 HP 时抑制空独占）；未携带时排除其他队友的决斗小怪。 |

## 状态说明驱动的伤害限制

选择器会读取客户端状态表的名称与说明文本，自动排除玩家当前无法造成伤害的目标；特定副本规则仅通过 `IDutyTargetRule.BypassStatusDamageGate` 逐实体放行例外（如 `BuiltInDutyTargetRuleCatalog.CreateMesoTerminal()` 的「破狱」焦热刑具），不按整张地图屏蔽通用保护。

- **目标带要求状态**：说明为「未被赋予某状态的对象无法对自身造成伤害」（英文 `…have not been dubbed X is nullified`）的目标，只有玩家持有说明中点名的状态时才可选中。状态按名称解析，同名状态用图标相邻消歧（例如不同版本的同名「强制死斗」）；当目标与来源状态各自形成等长的连续同名状态块时（例如恩欧讨伐战 `5357..5364`「强制死斗」↔ `5365..5372`「死斗」），按编号偏移量一一配对，避免误放行其他 7 只决斗小怪。未带该状态的其他单位（如可继续受击的 `虚无巨影`）不会被误封禁；而玩家实际满足要求的目标会进入 `preferredTargets`，获得 `StatusMatchedPriorityBoost`（+200，高于时间轴被动 `focus` 的 +100），确保自动选敌与手动点选都能稳定锁定自己的决斗目标。同时，内置副本规则（`IDutyTargetRule`）显式返回的优先级位于独立更高层级，优先于通用的 `StatusMatchedPriorityBoost` 与时间轴被动 `focus`（例如永久幽界中央终端老二中本牢房的焦热刑具始终优先于已状态配对的处刑人）。覆盖应战/求战 α/β/γ（朱诺：第一巡行、妖星乱舞绝境战）以及无专属规则副本中的强制死斗/死斗（如恩欧讨伐战）等同类机制；恩欧歼殛战已由纯 C# 规则 `BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme()`（经 `DeclarativeDutyTargetRule` 执行）承接。
- **目标按玩家状态免伤**：说明为「某状态的玩家无法造成伤害」（英文 `players under a … are ineffective`）的目标，在玩家持有该状态时排除。
- **玩家只能伤害指定目标**：说明为「无法对某之外的敌人造成伤害」（英文 `fight only X`）的玩家状态，只保留名称匹配的目标（例如伊甸零式希望乐园 共鸣之章2 的风神/火神的诅咒）。
- **玩家无法伤害指定目标**：说明为「对某的攻击无效」（英文 `ineffective against targets X`、`dealing of damage to X`）的玩家状态，按目标名或目标状态名排除对应目标（例如愤怒/悲叹、防护程序M/F）。

解析只使用状态表的文本（客户端当前语言，已适配简中与英文）；读不到文本、语言不匹配或未命中任何说明句式时不会排除目标。限制随帧内状态实时变化，目标恢复可伤害后立即回到候选。

## 外部 IPC 接口

插件启动后自动注册以下 `AEAssist4.*` Dalamud IPC 端点，仅使用 BCL 基元类型（`bool`、`int`、`string`、`object?`），供外部插件查询运行状态与修改持久化配置。

### 主动攻击 IPC

| 通道名 | 签名 | 说明 |
|---|---|---|
| `AEAssist4.GetProactiveAttackEnabled` | `Func<bool>` | 返回主动攻击开关状态（卸载后返回 `false`） |
| `AEAssist4.SetProactiveAttackEnabled` | `Action<bool>` | 设置主动攻击开关；值变化时保存配置并写入日志，不影响调度启停/暂停状态 |
| `AEAssist4.GetProactiveAttackState` | `Func<string>` | 返回 JSON 对象（卸载后返回 `"{}"`）：`enabled`、`autorotationActive`、`isEnabled`、`isPaused`、`isStopped`、`isActive`（`enabled && autorotationActive`） |

### 目标选择器 IPC

| 通道名 | 签名 | 说明 |
|---|---|---|
| `AEAssist4.GetTargetSelectorEnabled` | `Func<bool>` | 返回自动选敌总开关状态（卸载后返回 `false`） |
| `AEAssist4.SetTargetSelectorEnabled` | `Action<bool>` | 设置自动选敌总开关；值变化时保存配置并令 150 ms 评估节流立即失效 |
| `AEAssist4.GetTargetSelectorPriority` | `Func<int>` | 返回归一后的固定选敌优先级（`0=Nearest`、`1=HighestMaxHp`、`2=LowestMaxHp`、`3=HighestCurrentHp`、`4=LowestCurrentHp`；非法值归一为 `0`） |
| `AEAssist4.SetTargetSelectorPriority` | `Func<int, bool>` | 校验整数是否属于 `0–4`；非法或卸载后返回 `false` 且不修改配置，合法返回 `true`（变更时保存配置并失效节流） |
| `AEAssist4.GetTargetSelectorConfig` | `Func<string>` | 返回包含全部 9 个可写配置字段的 JSON 对象（可直接回传 `SetTargetSelectorConfig`）：`enabled`、`disableOnDeath`、`prioritizeAttackMarkers`、`excludeIgnoreMarkedTargets`、`excludeTrainingDummies`、`allowUnengagedInDeepDungeon`、`keepCurrentTarget`、`attackEnemiesWhileTargetingAlly`、`priority`（`int` 0–4） |
| `AEAssist4.SetTargetSelectorConfig` | `Func<string, bool>` | 接收 JSON 对象执行局部更新（Merge Patch），键名大小写不敏感；`priority` 同时支持整数 `0–4` 与枚举名字符串（忽略 `_`/`-` 且大小写不敏感，如 `"Nearest"`、`"near"`、`"highest_max_hp"`）。先全量校验所有键名、类型与值范围，任一非法（含未知键）或卸载后返回 `false` 且原子不改写任何字段、不落盘；合法且有变化时一次性保存配置并失效节流，空对象 `{}` 或全部同值时幂等返回 `true` 不重复落盘 |
| `AEAssist4.GetTargetSelectorState` | `Func<string>` | 返回运行状态与嵌套 `config` 对象的 JSON：`enabled`、`isActive`（`enabled && !isSuspended`）、`isSuspended`（`isExternalSuspended \|\| isTimelineSuspended`）、`isExternalSuspended`、`isTimelineSuspended`、`activeScene`（`"None"`/`"Fixed"`/`"Fate"`/`"Hunt"`/`"DeepDungeon"`/`"Field"`）、`automaticTargetObjectId`、`virtualAttackTargetObjectId`、`lastSelectionIsVirtualTarget`、`lastSwitchTriggeredByDutyRule`、`lastSwitchDutyRuleNameKey`、`priority`、`priorityName`、`timelinePriorityOverride`、`config` |
