# ACR 实战与工程错题集

沉淀全仓 23 个生产 ACR 包的高频故障模式、共享原语接入规范与巡检清单，规则与宿主边界见 [strategy-optimization-playbook.md](strategy-optimization-playbook.md)、[negative-results.md](negative-results.md) 与 [acr/docs/README.md](../README.md)。

---

## 一、错题条目

### 维度 A：脱战过渡与接战衔接

#### P-01 脱战准备未接入 `ResolverLane.Pull` 或空闲 oGCD 缺 `AllowIdleOgcd`
- **根因与规则**：`CombatScheduler` 在脱战且非倒计时期仅扫描 `ResolverLane.Pull`；脱战能力技须设 `AllowIdleOgcd = true` 并注册 `ResolverLane.Always` 兜底，叠加 `InCombat != true`、`TargetSelection.PhaseOf(frame) != TargetSelectionPhase.Countdown`、`Player.IsDead != true`、`Encounter.IsBetweenAreas != true`、`Encounter.DutyState != DutyState.Complete` 守卫（按下一波净收益裁决转换，战斗中短暂停手由 `MotionStateTracker` 防抖）。
- **公共原语**：`RoutineGuard`、`MotionStateTracker`、`SettingQuery.ReadBoolOrDefault`。
- **最小断言**：脱战触发 `Pull` 转换并在回满后返回 `NoDecision`；`DutyState.Complete` 与开关关闭时不误触发。

#### P-02 接战窗口（`PickPrecombatGcd`）状态卡死或硬编码单体目标数
- **根因与规则**：队友开怪而自身未入战时，先刷新 `AcrTimelineView` 并按实际群体命中数分流单/群攻；已有脱战预备态时平稳出手，禁止直接 `NoDecision` 卡死或重复读已完成的进态技。
- **公共原语**：`AoeTargetingHelper.CountCircleHits`、`TargetQuery.CountHostileInCircle`。
- **最小断言**：满层脱战预备态且 `target.InCombat == true` 时首 GCD 立即出手；多目标进战首 GCD 命中群攻。

---

### 维度 B：4 人本场景感知、阵地站定与资源经济

#### P-03 / P-15c 无时间轴小怪残血与 4 人本 Boss 极残血长冷却浪费
- **根因与规则**：4 人本无时间轴（`FightRemainingMs == long.MaxValue`），开启保留开关时须识别非 Boss/高难/训练假人的残血小怪波次，保留长 CD 爆发、产资源技与低余量 DoT（高难/团本/Boss/训练假人自动放行）；无轴 4 人本 Boss `<= 5%` HP 同样保留长 CD 阵地与非应急大招。团队爆发窗、迷宫补仇恨与小队治疗快照统一复用公共原语。
- **公共原语**：`DungeonTrashQuery.IsDungeonTrash` / `Measure().IsDyingPack()`、`SettingQuery.ReadBoolOrDefault`、`PartyBurstWindow`、`TankDungeonEnmity`、`HealerPartySnapshot`。
- **最小断言**：`IsDungeon = true, InBossBattle = false` 残血小怪与 `<= 5%` HP 无轴 Boss 保留长 CD；`InBossBattle = true` 或训练假人正常释放。

#### P-04 阵地/站桩爆发缺站定窗口、零资源落阵或双充能未留层
- **根因与规则**：阵地/站桩爆发须校验持续静止时长（小怪波次 `StationaryDurationMs >= 1_500`）与后续可用输出资源，避免跑图急停或空资源落阵；4 人本小怪 2 层充能技仅在 `CurrentCharges >= 2 || NextChargeRemainingMs <= 15_000` 时交出第 2 层，常驻留 1 层给 Boss。
- **公共原语**：`MotionStateTracker`（`Observe` / `StationaryDurationMs` / `Reset`）、`FrameQuery.Action`。
- **最小断言**：移动中、静止 `< 1_500ms` 或零资源不落阵；小怪 2 层交 1 留 1，Boss 1 层即放。

---

### 维度 C：防溢出、移动瞬发与阶段前置保护

#### P-05 计时/充能防溢出漏检 `RemainingMs` 导致刚满层即泄空
- **根因与规则**：计时/充能型资源防溢出须同时检查剩余计时器（`stacks >= max && remainingMs is > 0 and <= OvercapWindowMs`，或 `charges >= max || (charges == max - 1 && nextChargeRemainingMs <= NearCapMs)`），禁止仅凭满层在长计时剩余时于团辅外泄空。
- **公共原语**：`FrameQuery.Action`、`PartyBurstWindow`。
- **最小断言**：满层但剩余计时长时在团辅外保留并打常规高威力循环；进入溢出窗立即释放。

#### P-06 / P-13 移动恐慌抢交瞬发增益与 oGCD 缺少 `forecast: true` 前瞻
- **根因与规则**：`PickOgcd` 查询手头瞬发 GCD 必传 `forecast: true`（走 `ActionReadyQuery.TryReadyByResolved(..., GcdRemainingMs, ...)` 前瞻转好时刻），避免 GCD 复唱期误判无瞬发而抢交 `Swiftcast` / `Triplecast`。已有可用瞬发或残血小怪不交瞬发增益；单发走位优先轻量 `Swiftcast`；站定释放瞬发增益前须用 `PickGcd(..., forecast: true)` 核验下发确实 `CastTimeMs > 0`。
- **公共原语**：`ActionReadyQuery`、`FrameQuery.CannotHardcast`。
- **最小断言**：GCD 复唱期移动且下发为瞬发 GCD 时不交 `Swiftcast`/`Triplecast`；站定下发为瞬发 GCD 时 oGCD 跳过瞬发增益。

#### P-07 / P-14 / P-15ab 阶段前置、中间层升层、失目标防抖与战复低蓝门控
- **根因与规则**：前置未完备时禁止提前退阶段或在零资源收尾消耗跨循环触发；`!readyToLeave` 须补全中间层升层出口（防满资源卡死 `NoDecision`）；战斗内失目标切态经 `MotionStateTracker` 防抖 `>= 1_500ms`，与脱战 `Pull` 即时重置区分；战复低蓝进态前校验安全 MP 下限，移动补 DoT 限余量 `<= 12_000ms`。
- **公共原语**：`MotionStateTracker`（`TargetLostDurationMs` / `Reset`）、`RoutineGuard`。
- **最小断言**：中间层满资源输出升层技；单帧失目标不切态，连续 `>= 1_500ms` 才放行；低蓝战复走回蓝分支。

---

### 维度 D：队列让位、目标预测与外部世界守卫

#### P-08 多目标威力边界、`IdleOgcd` 让位与 `forecast` 预测解耦
- **根因与规则**：按现行威力区分 2 目标顺劈与 3+ 目标群怪边界；需通过 `AllowIdleOgcd = true` 能力技切态再打 AoE 时，`PickGcd` 在 `!forecast` 返回 `NoDecision` 让位，在 `forecast: true` 返回期望 AoE 技供选敌复用。
- **公共原语**：`AoeTargetingHelper`、`TargetQuery`。
- **最小断言**：满足切态条件时实发 `Gcd` 让位、`IdleOgcd` 返回切态技，且 AoE 选敌仍选出最佳聚怪目标。

#### P-09 非自动替换低阶技缺少上限等级守卫
- **根因与规则**：所有不会自动升级替换的独立低阶技在兜底分支须加 `level < NextTierLevel` 上限守卫，防满级因蓝量或目标闪烁瞬时不可用时退化提交低阶技报 `RequestNotAccepted`。
- **公共原语**：`RoutineGuard.EffectiveLevel` / `RoutineGuard.TryActiveLevel`。
- **最小断言**：高阶技瞬时不可用或空资源的满级帧下，`Gcd` 永不返回低阶兜底技。

#### P-10 热路径设置读取未做空字典回退导致 `SettingAccessException`
- **根因与规则**：禁止热路径直接调 `context.ReadBool`（轻量单测 `new ResolverContext(1, default)` 会抛 `SettingAccessException`），统一经安全读取原语回退与 `RotationUi` 一致的默认值。
- **公共原语**：`SettingQuery.ReadBoolOrDefault` / `ReadIntOrDefault` / `ReadOptionOrDefault`。
- **最小断言**：空 `ResolverContext` 与显式关闭开关的 `ResolverContext` 均不抛异常且行为符合预期。

#### P-11 技能射程、原生可达性与自身/目标圆错配
- **根因与规则**：禁止 `withinRange || IsActionTargetReachable(...) == true` 短路放行原生 `false`；禁止经 `Self` 条目提交敌对技；短于入口射程的技能逐项校验（如占星 20m `LordOfCrowns` 不可只看 25m 攻距）；`.WithoutResolverFallback()` 起手超距须 `Complete`；区分自身圆 `AoeTargetingHelper.CountCircleHits` 与目标圆 `TargetQuery.CountHostileInCircle`。用自身圆 AoE 维护主目标 Debuff/DoT（如镰刀死亡之涡）时禁止只看聚合 `CircleHits`，必须显式校验 `new AoeCircle(origin, radius).Contains(ctx.Target)`，防止附近小怪触发无限空刷（`563e1169`）。自身圆判定**不计入玩家自身碰撞半径**，禁止用 `HitboxDistanceYalms(player, entity) <= radius` 替代 `AoeCircle.Contains`（会虚增 0.5–1.0y）；目标圆 `FrameQuery.CountNearTarget` 不计入中心目标半径。
- **公共原语**：`TargetQuery.CanReach`、`TargetQuery.CountHostileInCircle`、`AoeTargetingHelper.CountCircleHits`、`AoeCircle.Contains`。
- **最小断言**：几何在近战距内但 `IsActionTargetReachable == false` 时降级远程；主目标在自身圆外而周围有 1–3 名小怪时不选自身圆 Debuff；`15–25m` 跳过 `12m`/`15m`/`3m` 短程技；自身圆边界处排除玩家碰撞半径。

#### P-12 切态/在途回包宽限与按目标防抖回退屏蔽
- **根因与规则**：提交切态/瞬间回满 oGCD 后至量谱或状态刷新前，用冷却起转或 `PendingEffectQuery` 建立有界宽限，状态/量谱翻转即提前解除并屏蔽旧态抢发或同目标重投；禁止无条件固定帧等待。必须区分两条通道：（1）**`Ogcd()` 通道与 `IsPreparation = true` 的减伤回调**（不受宿主 `_reactions` 单次锁保护，高危自触发连泄/回退，如白魔双充能神名、白魔节制→全大赦、贤者白牛汁→灵橡汁/输血/混合、学者深谋→活性）必须使用 `PendingEffectQuery.IsActionOnDebounce(frame, key, windowMs, targetObjectId)` 同时门控主技与次级回退；（2）**`IsPreparation = false` 的减伤回调**虽有 `_reactions` 锁住单次事件，仍须加防抖以拦截手动/时间轴施法、间隔 >400ms 连发及宠物延迟技（如召唤守护之光）。
- **公共原语**：`PendingEffectQuery`（`IsTransitionPending` / `IsActionOnDebounce`）、`FrameQuery.Action`、`FrameQuery.RecentlyUsedAction`。
- **最小断言**：量谱未翻转但切态 oGCD 刚进冷却宽限窗时不抢发旧态 GCD，翻转后立刻恢复；在途保护/治疗提交后不重复选中同一目标，且不立即回退叠加次级技（如黑骑至黑之夜→献奉、贤者白牛汁→灵橡汁、学者深谋→活性）。

#### P-16 禁读条保护与无轴停手前瞻（`CannotHardcast` / `WorldHints`）
- **根因与规则**：移动、`frame.HoldCasts` 与 `frame.WorldHints.MaxCastTimeMs is <= 0` 均阻断硬读条，统一用 `FrameQuery.CannotHardcast(frame)` 替代零散 `IsMoving` 判断；无轴时若 `WorldHints.IsAvailable` 且 `NextDowntimeInMs >= 0`，按停手前瞻倾泻资源并止损长铺垫读条，`default(WorldHints)` 安全降级。B08 起 `WorldHints.MaxStationaryMs` 为同源纯驻留上限（已扣行程/必等/退出余量；无滑步信用；未知 `null`）；v3 `DecisionView.Constraints` 与预报合并只收紧不放宽、`Unknown` 不得当允许；旧 `MaxCastTimeMs` 仍保守（不含滑步信用，位置锁/引导/旧字段不享信用），未迁移的旧 ACR 继续按旧字段/`CannotHardcast` 运行。
- **公共原语**：`FrameQuery.CannotHardcast`、`WorldHints`（`MaxCastTimeMs` 保守 / `MaxStationaryMs` 纯驻留 / `NextDowntimeInMs`）、v3 `DecisionView.Constraints`。
- **最小断言**：`HoldCasts` 或 `MaxCastTimeMs == 0` 站定不交硬读条；`NextDowntimeInMs` 临近时停交阵地并倾泻瞬发；`MaxStationaryMs` 小于不可滑步读条或动作为位置锁/引导时不交，确认可滑步读条才按滑步信用折算（设计/单测 400ms、默认 450ms 窗口），未知/无预算保守拒绝。

#### P-17 通道引导与减伤互斥（`ChannelGuard`）
- **根因与规则**：需持续引导的技能（武装戍卫、默想、火焰喷射器、即兴表演）在 `Gcd`、`Ogcd` 与 `SelectMitigation` 入口统一检测引导状态并返回 `StopLane` 或 `null`，防常规技或减伤打断引导。
- **占星例外**：命运之轮只保护提交后等待首次生效的短暂窗口。确认施放或观察到自身效果后立即恢复常规判断，避免因引导状态仍在而全程停手。
- **公共原语**：`ChannelGuard.HoldIfChanneling` / `ChannelGuard.IsChanneling`。
- **最小断言**：持续引导时 `Gcd`/`Ogcd` 返回 `StopLane`，`SelectMitigation` 返回 `null`。命运之轮生效后继续出招，已有减伤覆盖伤害落点时不叠交。

#### P-18 位移与突进安全门控（`WorldHints`）
- **根因与规则**：自动突进、固定距离位移或后跳前校验 `ImminentSpecialMode != WorldSpecialMode.NoMovement` 与对应安全标志（`IsDashSafe` / `IsFixedDashSafe` / `IsBackdashSafe` `!= false`）；来源不可用（`null`）时按安全放行。带伤害的目标突进另受宿主下发的独立距离上限 `DamageDashMaxRangeYalms`（默认坦克/近战 5 码（含 2 码容差），其余 25 码）约束，这类规则须再用 `DamageDashRangeGuard.Allows(frame, distance)` 判断；不要与 `IsDashSafe`（BMR 危险区语义）混用，也不要用它限制无伤害位移（如武僧轻身步法）。
- **公共原语**：`WorldHints`。
- **最小断言**：`IsDashSafe == false` 或 `ImminentSpecialMode == NoMovement` 时跳过自动突进；`default(WorldHints)` 放行。

#### P-19 `AoeDisabled` 命中归零污染与 `IsOffensiveAoe` / `DealsAreaDamage` 语义隔离
- **根因与规则**：纯多目标命中计数在 `frame.AoeDisabled` 时归零以维持单体阈值，但禁止复用归零计数拦截自身中心单体必打溅射技（如武僧必杀技、绝枪倍攻/弓形冲波、战士蛮荒怒斩）、近战在场/`HasUptime` 判定（如无情、厄运流转、腐秽大地、分身之术）、DoT 维护（如诗人 4+ 怪关 AoE）或 `*ResidualOverride` 镜像规则。并核查 70/80 级唯一耗能技（如黑魔秽浊、武士红莲）。区分 `IsOffensiveAoe`（受 `AoeDisabled` 拦截）与 `DealsAreaDamage`（供宿主 `AttemptLedger` 在多目标回包缺失 `AnimationTargetId` 时走唯一回退确认）。
- **公共原语**：`ActionCatalogEntry.IsOffensiveAoe` / `DealsAreaDamage` / `HasAreaDamageAt`、非归零的 `HasSplashTarget` / `HasHostileInCircle`。
- **最小断言**：`AoeDisabled = true` 下 `FailedActions == 0`、不卡循环、纯 AoE 不触发、单体必打溅射技与近战在场 Buff 正常释放（参见 `audit-acr` 的 `free-lv100-aoe-disabled` 网格）。

#### P-20 同键多来源状态遮蔽（`StatusQuery` + `AEAS0015`）
- **根因与规则**：同一 `StatusId` 可在玩家、目标或队友身上同时存在多条记录（双同职 HoT/减伤/神秘环、过期 `0ms` 旧条目排在前面）。`FrameQuery.Status` 仅返回首个匹配槽位，导致存在性、来源归属与剩余时间依赖列表顺序。ACR 生产代码一律改用遍历 `StatusIndex` 链（兼容无索引回退）的 `StatusQuery` 或 `FrameQuery.HasOwnedPlayerStatus` / `OwnedStatusRemaining`，由编译期诊断 `AEAS0015` 强制约束（豁免 `StatusQuery`、`*DebugPanel` 与仅读 `.Stacks` 的表达式）。
- **公共原语**：`StatusQuery`（`RemainingMs` / `HasActiveStatus` / `TryGetActive` / `OwnedStacks`）、`FrameQuery.HasOwnedPlayerStatus` / `OwnedStatusRemaining`。
- **最小断言**：槽位 0 为他人来源或已过期/`<= afterMs` 同键状态、槽位 1 为有效状态时，仍返回 `true` 与最长有效剩余时间。

#### P-21 宿主共通技能、高难自动减伤、时间轴无敌与热键对齐
- **根因与规则**：禁止在 ACR 中重复实现已收归宿主的共通技能（康复、浴血、内丹、醒梦、防击退、打断、真北、治疗复活）或冗余开关。`Gcd`/`Ogcd` 通道中的自动减伤/团盾（如舞者即兴表演、贤者坚角/白牛清汁）必须门控 `frame.AutoMitigationEnabled`。四坦自动无敌须在 `Personal` / `EmergencyInvuln` 与 `TankBusterMitigation` 同时接入 `!TankMitigationQuery.TimelineControlsInvulnerability(timeline)`（显式时间轴命令仍照常执行）。时间轴脚本用 `mit.*` 命令监听接管的机制事件，宿主自动减伤不再重复响应：应把该事件交给脚本排布，别在脚本与自动减伤之间抢同一口冷却（未接管的机制仍由自动减伤兜底）。职业轴的窗口型 `mit.*` 命令一律带 `.RetryUntilWindowEnd()`，派发被拒（冷却/资源/目标未就绪）时在触发窗口内重试而非静默丢弃。同职责须对齐浮层热键（坦克齐备退避、雪仇、团减、铁壁、亲疏自行、无敌）。
- **公共原语**：`TankMitigationQuery.TimelineControlsInvulnerability`、`AcrStandardUiBuilder.AddOverlayHotkey`。
- **最小断言**：`AutoMitigationEnabled = false` 时 `Gcd`/`Ogcd` 不触发自动减伤/团盾；时间轴含有效事实时四坦不自动交无敌；脚本 `mit.*` 监听接管的机制事件自动减伤避让、未接管的仍兜底；窗口型 `mit.*` 命令被拒后窗口内重试；全 23 职职责标准浮层热键齐备。

#### P-22 撤离/灵活库存资源的默认保留策略
- **根因与规则**：非自然回复或慢充能的远程/瞬发库存资源（如镰刀收获月、骑士神圣魔法效果提高、蝰蛇飞蛇之尾、绘灵白神圣）默认策略应保留给远离/走位、停手、2+ 目标顺劈、防覆盖或终战，避免在近战爆发空档提前消耗（需要木桩极限时提供显式可选项如 `burst-gap`）。
- **公共原语**：`AcrTimelineView`（`NextDowntimeInMs` / `FightRemainingMs`）。
- **最小断言**：近战正常填充期不提前倾泻最后 1 层灵活库存技；脱离近战、临近覆盖、临期、双目标顺劈或终战时正常释放。

#### P-23 等级同步下的星空窗口：加速读条插不进能力技，先把白拿的减色混合插进去
- **根因与规则**：绘灵法师未满 100 级（含 90 级同步绝境战）没有天星棱光与彩虹点滴的瞬发窗口。星空构想给 5 层加速后，填充魔法的读条与复唱同步缩短，宿主按 `GcdRemaining - 动画锁 - 延迟 - 安全余量` 换算的插槽容量在加速读条后为 0，`SubtractivePalette` 被拖到加速层耗尽才落下。规则：新增 `NeedsStarryPaletteWeave`，星空内未进减色、未反转且减色混合可打时（<100 级；白拿的那份或量谱 ≥50 的第二发均算），优先用已预备的重锤或白圣开插槽；没有瞬发时让出 GCD 队列（`StopLane`）等 GCD 转好，由 `IdleOgcd` 的专属 `IdleRules` 把 `SubtractivePalette` 以 `AllowIdleOgcd` 先插出去（空闲链只保留星空/减色/重锤构想/即刻，避免非空插规则先行遮蔽）。
- **同链路的暂缓态缺口**：`BurstDisabled`（手动关闭爆发或时间轴 `HoldBurstWindow` 暂缓）期间 `PaintWeapon` 缺少放行分支，重锤在关闭爆发/长暂缓期完全停画（而 `HammerMuseRule` 与 `HammerRule` 本就允许使用），`PrepareLandscape` 也被 `!Frame.BurstDisabled` 挡到允许窗开启后才开始 3 秒读条。规则：`PaintWeapon` 在 `Frame.BurstDisabled` 时照常作画；`PrepareLandscape` 改为 `!Frame.BurstDisabled || TimelineBurstHold`，只在临近时间轴允许窗的暂缓期预绘风景；`ReserveWeapon` 同步放行 `TimelineBurstHold`，临近允许窗的暂缓期把重锤留给允许窗内的星空，而不是提前打掉。
- **公共原语**：`PictomancerContext.NeedsStarryPaletteWeave` / `CanCastStarryPalette`、`PictomancerOgcdRules.EvaluateIdle`、`PictomancerPolicy.IdleOgcd`、`PictomancerContext.TimelineBurstHold`。
- **最小断言**：90 级带倒计时起手，星空后 1.5 秒内出现 `SubtractivePalette` 且星空首个 GCD 为青/黄/紫；无倒计时起手 2.5 秒内插出减色；95 级用已预备的 `HammerStamp` 开插槽；五星内打出 `Comet in Black`；关闭爆发期间重锤作画与连段持续；时间轴暂缓且临近允许窗时，风景在窗口开启前已绘制。

#### P-24 v3 候选/前瞻接线边界与受理语义（B09）
- **根因与规则**：当前仅黑魔（B12 受限窗口）与武士（B13 仅纯前瞻）声明 v3 能力，其余 21 个生产 ACR 未声明 `WithCandidates`/`WithOutlook`；B09 已接通宿主候选事务（普通战斗循环且无激活 Plan 时每候选键只调一次 `BuildCandidates`、不回退旧 handler）；`InvokeOutlook` 已由 B12/B13 接入调度（普通决策点至多一次，仅 v3 `WithOutlook`；只读预告不建冻结）；B10 已接共享方向门与位移归属（见 P-25）；B11 完成黑魔确定性修正。黑魔仅 `Gcd:blackmage-gcd-window` 候选+纯前瞻，旧 `Gcd:blackmage-gcd`/`Ogcd:blackmage-ogcd`/`Always:blackmage-idle-ogcd`/`Pull:blackmage-pull` 未迁移；武士仅 `WithOutlook`、未上 `WithCandidates`，自动夜天/默想为 B15b 默认关闭的独立私有设置实验（见 P-26）。候选只写 1–3 项同 lane 合法动作；只读预检仅跳过明确读条/位置锁放不下、超距/视线、同源禁向/锁向（B10）、明确不安全位移；资源/动画锁/窗口等待/用户禁令/实时校验失败不跳过、失败即停且不试下一候选；全批环境跳过则停帧。受理通知仅在请求受理且 attempt 记账后一次，不得当效果确认；通知异常不回滚不重发，重复回执/停止/换代不重通知。
- **公共原语**：`Rotation.WithCandidates` / `WithOutlook`、`DecisionView.Constraints`、`CandidateWriter`、`AcceptedCandidate`、`WorldHints.MaxStationaryMs`、`OutlookCastPreview`/`IOutlookCastPreviewChannel`（只读停步预告，非承诺/不证明停稳）。
- **最小断言**：未声明候选的键保持旧 `Resolve`；候选键 0 项/非法批次不提交且不回退旧 handler；全批预检跳过不建 attempt/不占配额；正式校验失败不换招；受理通知异常/重复回执/停止/换代不产生第二次通知；`WithOutlook` 已接调度后只对首步可信读条发布只读预告、不建冻结/不写承诺/不证明停稳，仅受理且 attempt 记账后的硬读条 GCD 才置 pending 冻结，未获选/仅预告不冻结；旧 v1/v2/无 `WithOutlook` 原行为；试点未通过前不启用新序列。

#### P-25 B10 共享方向门与位移归属的 ACR 边界
- **根因与规则**：B10 已由宿主/机制侧接线：`FacingConstraintSnapshot`（多眼/反向/非眼同向/薄冰/强制移动/显式锁向/格挡/全局禁向保留原因与时窗；同观测宽窄弧按生效窗去重；无安全交集 `NoSafeArc`）经 `FacingGateEvaluator` 同时供候选预检与正式提交门，未知/快照不可用回退旧禁向与实时护栏，外部/手操背对始终阻断，默认角度不变。`DisplacementAttributionTracker` 仅在受理回执到达且实测进入匹配、安全落点后才暴露 `ReanchorAllowed`；FireAndForget/回执先于坐标/坐标先于回执/击退重叠/队友换位/跨坑/落点越界或坑内/拒绝/超时/取消/换代/过期均不重锚，过期只清空间预期、不改账本终态。`SyncRealtimeGuard` 尚未消费 `ReanchorAllowed`，attempt 终态到跟踪器的实时回调未接；ACR 侧 B11 黑魔确定性修正、B12 黑魔受限窗口、B13 武士纯前瞻与读条/脱离已完成（边界见 P-24 与 package-authoring）；候选完整迁移仍留后续。旧包经回调上下文发布/撤销的位移租约在自动凝视感知→接收槽→构弧与方向门链路中仍可见、可撤销并到期失效。
- **公共原语**：`DecisionView.Constraints`、`WorldHints.MaxStationaryMs`、`FacingConstraintSnapshot`、`MechanicsCoordinator.LastDisplacementReanchorAllowed`（测试/诊断面）。
- **最小断言**：不得把动作受理、回执或 `ReanchorAllowed` 暴露当作已按实测安全落点重锚；方向判定未知时保持旧禁向/实时护栏，不自行放宽默认角度；候选预检与正式提交门方向口径一致；未迁移包保持旧 `Resolve`，试点未通过前不启用新序列。

#### P-26 离线续演与默认关闭实验的边界（B15a/B15b）
- **根因与规则**：B15a 黑魔离线首步续演（`BlackMageContinuationEngine`：128 节点、T/T2、先否决后比较、同旧优先级续演、缺对照/截断/可信越界/递归/超预算整次回退基准）只新增离线模块与 35 例测试，**不接线上 resolver/触发范围/广义 DFS**；`audit-acr --grid` 24/24 与 `eval-acr --tag continuation` `rPPS=409.26`（0.00%）只防回归，不证明续演被线上执行、不是收益证据。B15b 的 BLM 双点（`experiment-double-ley-lines`）、SAM 回返预留（`experiment-kaeshi-reserve`）、自动默想（`experiment-meditate`）、夜天（`experiment-yaten`）均为独立私有设置（`AddToggleSetting`）默认 `false`、不进入 `ui.Controls`/浮层；每项只开一个变量做 A/B 配对，策略名与触发计数事实可观测（默想另有 `ticks`/`exits`，仅按实际观测增量结算、不虚构）；任何证据缺失即回退原规则/不空等/不刹停。自动默想仅在已知无目标窗口启动、退出后目标恢复首个合法 GCD 立即出手，**手动默想永不被自动保持/取消**；夜天仅门控级验证、不是完整闭环。
- **公共原语**：`BlackMageContinuationEngine` / `IBlackMageContinuationPolicy`、`BlackMageContinuationTests`（35）、`CollaborationExperimentTests`（20）、`SamuraiExperiments`、`SamuraiGaugeModel.MeditateChannelStartEffect`、`experiment-*` 私有设置与 `blm.experiment.*`/`sam.experiment.*` 事实。
- **最小断言**：默认关闭时策略 `off`/计数 0/旧行为不变；开启时正例触发计数 ≥1 且同帧/同片段不重复计；负例逐项回退；模拟器默想 5 跳/到期/任意动作打断/移除取消；宿主可观测自动默想首 GCD `12000ms ≤` 未引导对照 `12000ms` 且手动默想 14s 保持 0 动作/0 取消；SAM `FactsHash` 变化经 `JobDefinitionsKeepFactsHashInSyncWithJobFactsHasher` 校验、B01 冻结产物未改；无 Eval/真实回放/真机时不宣称收益。

---

## 二、ACR 横向巡检清单

1. - [ ] 需跨波次准备的职业已注册 `ResolverLane.Pull` 与 `ResolverLane.Always`，脱战能力技设 `AllowIdleOgcd = true`，并拦截 `DutyState.Complete` / `Countdown` / `IsBetweenAreas` / `IsDead`。
2. - [ ] 接战预备分支按 `AoeTargetingHelper` 实际命中区分单群，持有预备态不发呆、不重读进态技。
3. - [ ] 4 人本小怪接入 `DungeonTrashQuery`（放行 Boss、高难与训练假人）并遵循宿主 `!frame.DungeonSaveBurstDisabled`。
4. - [ ] 阵地与双充能大招经 `MotionStateTracker` 校验站定窗（`>= 1_500ms`）与可用资源，小怪 2 层留 1 层给 Boss。
5. - [ ] 计时/充能防溢出同步检查 `RemainingMs` / `NextChargeRemainingMs`，非 `stacks >= max` 单边判断。
6. - [ ] `PickOgcd` 查询瞬发 GCD 必传 `forecast: true`，站定交瞬发增益前经 `PickGcd(..., forecast: true)` 核验需读条。
7. - [ ] 硬读条统一经 `FrameQuery.CannotHardcast(frame)` 门控，自动突进/后跳校验 `WorldHints` 位移安全标志；需细粒度预算时读 `WorldHints.MaxStationaryMs`（纯驻留，不含滑步信用）与 v3 `DecisionView.Constraints`（只收紧、未知不放宽），不把滑步信用套到位置锁/引导，也不把 `MovementPlan`/预报当当前执行授权。
8. - [ ] 通道引导技能在 `Gcd`、`Ogcd` 与 `SelectMitigation` 入口均接入 `ChannelGuard`。
9. - [ ] `!readyToLeave` 补全中间层升层出口，战斗失目标切态经 `MotionStateTracker` 防抖 `>= 1_500ms`，拦截低蓝战复误进高耗蓝态。
10. - [ ] 切态 oGCD 具备基于冷却起转的宽限与量谱翻转提前解除；`IdleOgcd` 让位区分 `forecast` 与实发。
11. - [ ] 射程与原生可达性统一经 `TargetQuery.CanReach`（禁 `||` 短路），短程技逐项核验，非替换低阶技补上限等级守卫（`RoutineGuard`）。
12. - [ ] 设置统一经 `SettingQuery` 安全读取（空 `ResolverContext` 不抛异常），代码零汉字字面量（`AEAS0001`）。
13. - [ ] 热路径保持零堆分配（`Benchmarks` 全 23 职 `<= 64 B/frame`），跨帧状态在 `Reset()` 清零，且具备对应单测与训练假人/高难验证。
14. - [ ] `AoeDisabled = true` 下不误拦单体必打溅射技、近战在场 Buff、DoT 与低等级唯一耗能技；敌对溅射技准确标注 `DealsAreaDamage`（`audit-acr` 含 `free-lv100-aoe-disabled` 格）。
15. - [ ] 自身圆维护主目标 Debuff 显式校验 `AoeCircle.Contains(ctx.Target)`；所有自身圆判定不误用 `HitboxDistanceYalms <= radius`；状态存在性/剩余时间统一走 `StatusQuery`（过 `AEAS0015`）。
16. - [ ] `Ogcd()` 通道与 `IsPreparation = true` 减伤回调已通过 `PendingEffectQuery.IsActionOnDebounce(..., targetId)` 同时门控主技与次级回退。
17. - [ ] 宿主共通技无残留重复实现，`Gcd`/`Ogcd` 自动减伤遵守 `AutoMitigationEnabled`，四坦接入 `TimelineControlsInvulnerability`，同职责浮层热键对齐，默认策略保留灵活远离库存技。
18. - [ ] v3 候选/前瞻未迁移的包保持旧 `Resolve`；试点包候选只写 1–3 项合法等价动作，环境预检跳过与正式校验失败都不换招/不回退，受理通知不得当效果确认；`WithOutlook` 已接调度，只读预告不建冻结/不写承诺/不证明停稳，仅受理且 attempt 记账后的硬读条 GCD 才置 pending 冻结，未获选/仅预告不冻结。
19. - [ ] 方向门未知时回退旧禁向/实时护栏，不改变默认角度；位移受理/回执/`ReanchorAllowed` 不得当已落地；`SyncRealtimeGuard` 未消费 `ReanchorAllowed` 前不假定重锚已生效，旧包租约仍经上下文可发布/撤销。
20. - [ ] B12/B13 试点边界：黑魔仅受限窗口候选+纯前瞻、旧 key 未迁移；武士仅纯前瞻；B15b 实验（BLM 双点/SAM 回返预留/默想/夜天）全部默认关闭、独立私有设置；B15a 离线续演不接线上；两职 `eval-acr` 仅不退化非收益证据，真机/RTT/真实回放与非受限帧候选性能未量化。
21. - [ ] 默认关闭实验：私有设置默认 false、不进入公开浮层；每项只改一个变量并记录策略/触发计数；证据缺失回退原规则；自动默想不得取消手动引导；夜天仅门控级、离线续演不接线上；无 Eval/真机不宣称收益。
