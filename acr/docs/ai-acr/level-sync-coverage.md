# 等级同步覆盖矩阵

本文记录全职业 ACR 的等级同步测试基础设施、覆盖口径与维护约定。

## 覆盖范围

- 23 个战斗职业包均声明最低 1 级；上限按职业事实：驯兽师 1–50、青魔 1–80，其余 1–100（基础职业 1–30 级由独立 `BaseClassAI` 覆盖，见 [base-classes.md](base-classes.md)）。
- 动作可用性由 `ICombatFrame.Player.Level` 与 `EncounterSnapshot.IsLevelSynced/SyncedLevel` 推导的有效等级决定；等级同步时取同步等级。
- 各职业循环通过 `IsReady`、`ActionReadyQuery` 与宿主职业动作表的替换链读取当前等级实际解析到的动作。

## 测试入口

| 测试类 | 作用 | 运行方式 |
|---|---|---|
| `LevelSyncMatrixTests` | 23 职业在代表性等级（1/50/70/90/满级）跑单目标、三目标与倒计时预拉检查；`suite=slow` 用例覆盖全部动作括号边界等级，并额外检查 30 秒单目标 DoT 与 30 秒三目标群攻的使用 | 常规套件 / 完整门禁 |
| `LevelSyncJobTableTests` | 校验每个职业每级的动作表只暴露已解锁动作、无重复动作 ID、替换边目标存在且不会早于目标解锁等级生效 | 常规套件 |
| 各职业 `LevelSync*` 用例 | 验证具体等级下的连击、DoT、量谱、群攻与爆发动作选择 | 常规套件 |
| `BlueMageCombatRunTests.LevelSyncUsesOnlyEquippedSpells*` | 青魔在多个等级只装配一个伤害法术或一个 DoT 法术时仍持续出手，且不提交未装配技能 | 常规套件 |

`LevelSyncMatrixTests` 默认按动作表签名变化计算括号边界；设置环境变量 `AE4_LEVELSYNC_ALL_LEVELS=1` 后，慢速用例改为逐级覆盖 1..满级（用于本地全量核查）。

## 矩阵断言

每个职业×等级×场景执行约 8 秒木桩，断言：

1. 能选中对应生产包循环；
2. 没有 `Rejected` / `TimedOut` 的提交尝试，`LastFailureActionId == 0`；
3. 至少产生一次 GCD 尝试（计入 `Submitted` / `Confirmed`）；
4. 三目标场景与单目标场景使用同一套等级动作表与队友配置，便于发现群攻分支的等级错误。

`suite=slow` 用例在 30 秒窗口内检查：存在无条件的单体 DoT 法术时至少施加一次；存在无条件的群攻 GCD 时至少使用一次。青魔的技能池由装配决定，不参与通用 DoT 断言，由装配技能专项用例覆盖。

矩阵不判断最优输出：低等级 DoT 持续维持、群攻阈值、爆发对齐、倒计时开拉动作与真机差异由各职业专项用例和实机验证负责。

## 维护约定

- 修改宿主动作表的 `Level`、`ReplacementInto`、`ReplacementMinLevel`、触发前提或量谱效果后，运行 `LevelSyncJobTableTests` 与 `LevelSyncMatrixTests`。
- 新增职业或动作时，把职业加入两张矩阵表，并至少覆盖一个动作括号边界等级。
- 若某个职业的低等级规则新增了无替换关系的动作，在职业 ACR 内补充按 `IsReady` 守卫的优先级阶段，不放宽矩阵断言。
