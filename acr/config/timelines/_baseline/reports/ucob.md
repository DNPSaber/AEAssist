# 巴哈姆特绝境战（UCOB）动态阶段与 v2 蒸馏报告

当前基准：[副本轴](../encounters/ultimate/ucob.encounter.json) · [阶段规格](../../tools/specs/ultimate/ucob.phases.json) · [样本与判据](../../tools/specs/ultimate/ucob.replay.json) · [复跑步骤](../../tools/README.md)。

## 重构前后对比（v1 基准 → v2 玩家响应蒸馏）

| 指标 | 重构前（v1） | 重构后（v2） | 说明 |
|---|---:|---:|---|
| 阶段数 | 7 | 7 | `p1`、`p1-end`、`p2`、`p2-end`、`p3`、`p4`、`p5`（含 8 段 `untargetable` 停手窗） |
| 保留事件数 | 415（55 可跳过） | 117（13 可跳过） | 4 信号玩家响应蒸馏剔除无承伤/无防御响应读条（剪枝率 71.8%） |
| 同步点数 | 41 | 41 | 阶段边界、三重奏与黄金巴哈关键读条同步保持完整 |
| 地板圈/纯走位提示噪声 | 311 条 `Mechanic` 混杂其中 | 0 条纯走位 `Mechanic` | `PlayerResponseAnchored` 自动过滤 `旋风`/`低温俯冲`/`百京核爆` 等无承伤读条 |
| `unknown_*` 未命名技能 | — | 0 | 分析样本中仅 `9991 (unknown_2707)` 出现且已被 4 信号自动过滤 |
| 击退分类 | 0 条 `Knockback` | 2 条 `Knockback` | `p4` 八重奏 `9906 旋风冲`（防击退 44%）与 `9950 百万核爆`（防击退 78%）标 `knockback-immune-valid` |
| 换坦标记（`"tank-swap"`） | 未区分 | 23 处真换坦死刑 | 严格限定 `MedianPlayerHitCount <= 2` 与 `TankHitOrDebuffRate` |
| 实体 `targets[]` | 空（`missing-data-id-8168`） | `[{ id: "boss", dataId: 8168, name: "Bahamut Prime" }]` | 补齐主目标 `8168` 实体映射 |
| `unresolved` 未决项 | 31（1 项缺实体 + 30 项时序不收敛） | 8（均为 `unconverged-timing`） | 消除 `missing-data-id-8168` 且时序未决项减少 73.3% |
| L1/L2 校验 | 通过 | `PASS`（0 Error, 0 Warning） | `validate --level=L2` 通过（`ScheduleHash: bfe2c3375f3fd051`） |
| 历史日志全量回放 | 9/9 + 36/36 | 9/9 + 36/36（100% PASS） | `replay-baselines.py ucob` 全路径通过（`tolerance=500ms`） |

## 事件构成与 4 信号蒸馏摘要

- 样本来源：9 场国服 FFLogs 日志（`training`；因限流暂未取得额外检查/确认集）。
- 事件分布（共 117 条，13 条 `skippable`）：`TankBuster` 62（含 23 处 `"tank-swap"`）、`Raidwide` 29、`MultiHit` 24、`Knockback` 2（`p4` `9906 旋风冲`、`9950 百万核爆`，均带 `"knockback-immune-valid"`）、`Mechanic` 0。
- 分段分布：`p1` 20 条（2 同步点）、`p1-end` 4 条（1 同步点、1 停手窗 `0–21.940s`）、`p2` 25 条（5 同步点）、`p2-end` 4 条（1 停手窗 `0–16.359s`）、`p3` 34 条（15 同步点、5 段三重奏停手窗）、`p4` 18 条（8 同步点、1 停手窗 `6.022–59.806s`）、`p5` 12 条（10 同步点）。

## 动态阶段回放与备用锚点

双塔尼亚与奈尔各自退场；八重奏后复活双体参与窗口推导，备用读条取原初阶段内第二次。 每场按实测边界切段，备用读条按相对时距中位数校时。退场阈值是同一实例不可选中时的血量保护，不是单独的转场条件。

FFLogs 限流，未取得额外检查集。另做三折交叉验证：快、中、慢各留 1 份，另 6 份重建轴并重估恢复偏移，三折共 9 条正常和 36 条漏读路径。阶段选择仍基于原 9 份日志，不等同于未见过的样本。

### ucob · 合成 9 / 检查 0 / 确认 0

旧轴在 9 条合成日志上最后均处于 `p1`。新轴正常 9/9，逐一漏读 36/36（总计 45/45 PASS）。下表为正常路径相对本段开战的入段范围，恢复等待按漏读路径实测，时钟误差为恢复瞬间最大绝对值。

| 节点 | 入段范围（秒） | 主读条或退场演员 | 备用读条 | 备用等待（秒） | 时钟误差（毫秒） |
|---|---:|---|---|---:|---:|
| p1-end | 130.701–156.404 | 退场 8159 | — | — | — |
| p2 | 158.855–184.473 | 9922 | 9930 | 19.998–20.079 | 41 |
| p2-end | 267.065–340.970 | 退场 8161 | — | — | — |
| p3 | 293.663–367.579 | 9941 | 9954 | 7.113–7.159 | 23 |
| p4 | 563.500–637.451 | 9959 | 9923 | 12.382–12.429 | 32 |
| p5 | 780.291–869.234 | 9964 | 9962 | 8.109–8.287 | 154 |

回放检查阶段顺序、入段时刻和阶段时钟，不验证每次伤害、读条可见性或真机帧。备用锚点出现前存在等待，错过的动作不应补发。

## 历史静态轴与职业草稿（已失效，勿部署）

- 版本：4.1　区域 59　副本 ID 733
- 时长：17:39　事件：623
- 以下旧表仅供对照，不对应当前副本哈希；职业轴需要重新生成和验证。

| 段 | 时间 | 机制 | 读条 | 威胁 |
|---|---|---|---|---|
| p1 | 0:00 | Attack | 0ms | Medium |
| p1 | 0:02 | 星体爆炸 | 0ms | Low |
| p1 | 0:03 | 仙光的拥抱 | 0ms | Low |
| p1 | 0:03 | 无尽顿悟 | 5970ms | Lethal |
| p1 | 0:03 | Attack | 0ms | Low |
| p1 | 0:05 | 百京核爆 | 0ms | Low |
| p1 | 0:06 | 百京核爆 | 0ms | Low |
| p1 | 0:06 | 真龙波 | 0ms | Low |
| p1 | 0:06 | Attack | 0ms | Low |
| p1 | 0:06 | 垂直下落 | 0ms | Medium |
| p1 | 0:07 | 百京核爆 | 0ms | Low |
| p1 | 0:08 | 百京核爆 | 0ms | Low |
| p1 | 0:09 | 仙光的拥抱 | 0ms | Low |
| p1 | 0:10 | 真龙波 | 0ms | Low |
| p1 | 0:11 | 旋风 | 1969ms | Low |
| p1 | 0:11 | 死亡轮回 | 3961ms | Lethal |
| p1 | 0:11 | 仙光的低语 | 0ms | Low |
| p1 | 0:12 | Attack | 0ms | Medium |
| p1 | 0:13 | 仙光的拥抱 | 0ms | Low |
| p1 | 0:13 | 真龙波 | 0ms | Low |
| p1 | 0:14 | 百京核爆 | 3959ms | Low |
| p1 | 0:15 | 百京核爆 | 4000ms | Low |
| p1 | 0:15 | 大地之怒 | 0ms | Low |
| p1 | 0:15 | 仙光的拥抱 | 0ms | Low |
| p1 | 0:15 | 真龙波 | 0ms | Low |
| p1 | 0:16 | 真龙波 | 0ms | Low |
| p1 | 0:16 | Attack | 0ms | Low |
| p1 | 0:16 | 火球 | 0ms | Lethal |
| p1 | 0:16 | 百京核爆 | 4000ms | Low |
| p1 | 0:16 | 异想的融光 | 0ms | Low |
| p1 | 0:17 | 死亡轮回 | 0ms | Medium |
| p1 | 0:18 | 百京核爆 | 4000ms | Low |
| p1 | 0:18 | 死亡轮回 | 0ms | Low |
| p1 | 0:18 | Attack | 0ms | Low |
| p1 | 0:19 | Attack | 0ms | Low |
| p1 | 0:19 | 死亡轮回 | 0ms | Low |
| p1 | 0:19 | 百京核爆 | 935ms | Low |
| p1 | 0:20 | 百京核爆 | 4000ms | Low |
| p1 | 0:20 | 死刑 | 3955ms | High |
| p1 | 0:20 | 死亡轮回 | 0ms | Low |
| p1 | 0:21 | 百京核爆 | 0ms | Low |
| p1 | 0:21 | 死亡轮回 | 0ms | Low |
| p1 | 0:22 | 百京核爆 | 0ms | Low |
| p1 | 0:23 | 地狱之火炎 | 0ms | Low |
| p1 | 0:24 | 百京核爆 | 0ms | Low |
| p1 | 0:25 | Attack | 0ms | Medium |
| p1 | 0:28 | 真龙波 | 0ms | Low |
| p1 | 0:28 | 大地之怒 | 0ms | Low |
| p1 | 0:30 | Attack | 0ms | Low |
| p1 | 0:31 | 真龙波 | 0ms | Low |
| p1 | 0:33 | Attack | 0ms | Low |
| p1 | 0:35 | 液体地狱 | 0ms | Low |
| p1 | 0:36 | 百京核爆 | 0ms | Low |
| p1 | 0:36 | Attack | 0ms | Low |
| p1 | 0:37 | 液体地狱 | 0ms | Low |
| p1 | 0:38 | 液体地狱 | 0ms | Low |
| p1 | 0:39 | 液体地狱 | 0ms | Low |
| p1 | 0:40 | 液体地狱 | 0ms | Low |
| p1 | 0:41 | 魔力炼成 | 3012ms | Low |
| p1 | 0:42 | 大气爆发 | 0ms | Low |
| p1 | 0:44 | Attack | 0ms | Low |
| p1 | 0:45 | Attack | 0ms | Low |
| p1 | 0:47 | 魔力爆散 | 0ms | Low |
| p1 | 0:47 | Attack | 0ms | Low |
| p1 | 0:48 | 液体地狱 | 0ms | Low |
| p1 | 0:48 | Attack | 0ms | Low |
| p1 | 0:49 | 液体地狱 | 0ms | Low |
| p1 | 0:50 | 液体地狱 | 0ms | Low |
| p1 | 0:51 | 百京核爆 | 0ms | Low |
| p1 | 0:51 | 液体地狱 | 0ms | Low |
| p1 | 0:51 | 星体破裂 | 0ms | Low |
| p1 | 0:52 | Attack | 0ms | Low |
| p1 | 0:52 | 百京核爆 | 0ms | Low |
| p1 | 0:52 | 液体地狱 | 0ms | Low |
| p1 | 0:53 | 无尽顿悟 | 6000ms | Low |
| p1 | 0:54 | 百京核爆 | 0ms | Low |
| p1 | 0:55 | 死刑 | 3995ms | High |
| p1 | 0:58 | 死亡轮回 | 0ms | Low |
| p1 | 1:00 | 真龙波 | 0ms | Low |
| p1 | 1:01 | Attack | 0ms | Low |
| p1 | 1:02 | 真龙波 | 0ms | Low |
| p1 | 1:03 | 魔力炼成 | 2967ms | Low |
| p1 | 1:05 | 真龙波 | 0ms | Low |
| p1 | 1:08 | Attack | 0ms | Low |
| p1 | 1:08 | 真龙波 | 0ms | Low |
| p1 | 1:11 | 魔力爆散 | 0ms | Low |
| p1 | 1:12 | Attack | 0ms | Low |
| p1 | 1:15 | Attack | 0ms | Low |
| p1 | 1:17 | 液体地狱 | 0ms | Low |
| p1 | 1:18 | 液体地狱 | 0ms | Low |
| p1 | 1:18 | 地狱之火炎 | 0ms | Low |
| p1 | 1:19 | Attack | 0ms | Low |
| p1 | 1:19 | 液体地狱 | 0ms | Low |
| p1 | 1:20 | 液体地狱 | 0ms | Low |
| p1 | 1:21 | 大地之怒 | 0ms | Low |
| p1 | 1:22 | 液体地狱 | 0ms | Low |
| p1 | 1:23 | 魔力炼成 | 2984ms | Low |
| p1 | 1:28 | Attack | 0ms | Low |
| p1 | 1:29 | 液体地狱 | 0ms | Low |
| p1 | 1:30 | 魔力爆散 | 0ms | Low |
| p1 | 1:30 | 液体地狱 | 0ms | Low |
| p1 | 1:31 | 魔力爆散 | 0ms | Low |
| p1 | 1:32 | 液体地狱 | 0ms | Low |
| p1 | 1:32 | 大气爆发 | 0ms | Low |
| p1 | 1:33 | 液体地狱 | 0ms | Low |
| p1 | 1:34 | 液体地狱 | 0ms | Low |
| p1 | 1:36 | 火球 | 0ms | Lethal |
| p1 | 1:38 | Attack | 0ms | Low |
| p1 | 1:41 | 死刑 | 3963ms | Lethal |
| p1 | 1:48 | 垂直下落 | 0ms | Medium |
| p1 | 1:49 | Attack | 0ms | Medium |
| p1 | 1:49 | 死亡轮回 | 0ms | Low |
| p1 | 1:51 | 真龙波 | 0ms | Low |
| p1 | 1:53 | 魔力炼成 | 2959ms | Low |
| p1 | 1:53 | 真龙波 | 0ms | Low |
| p1 | 1:56 | 旋风 | 1960ms | Low |
| p1 | 1:56 | 真龙波 | 0ms | Low |
| p1 | 2:00 | Attack | 0ms | Low |
| p1 | 2:00 | 真龙波 | 0ms | Low |
| p1 | 2:00 | 魔力爆散 | 0ms | Low |
| p1 | 2:01 | 魔力爆散 | 0ms | Low |
| p1 | 2:03 | Attack | 0ms | Low |
| p1 | 2:04 | 垂直下落 | 0ms | Medium |
| p1 | 2:06 | Attack | 0ms | Low |
| p1 | 2:06 | 液体地狱 | 0ms | Low |
| p1 | 2:07 | 液体地狱 | 0ms | Low |
| p1 | 2:08 | 液体地狱 | 0ms | Low |
| p1 | 2:09 | Attack | 0ms | Low |
| p1 | 2:10 | 液体地狱 | 0ms | Low |
| p1 | 2:11 | 液体地狱 | 0ms | Low |
| p1 | 2:16 | 魔力炼成 | 2997ms | Low |
| p1 | 2:24 | 天崩地裂 | 0ms | High |
| p1 | 2:25 | 守护之光 | 0ms | Low |
| p1 | 2:28 | 热离子爆发 | 2986ms | Low |
| p1 | 2:29 | 陨石流 | 0ms | High |
| p1 | 2:31 | 热离子爆发 | 3000ms | Low |
| p1 | 2:32 | 热离子爆发 | 2969ms | Low |
| p1 | 2:32 | 陨石流 | 0ms | Low |
| p1 | 2:34 | 大地之怒 | 0ms | Low |
| p1 | 2:35 | 热离子爆发 | 3000ms | Low |
| p1 | 2:35 | 月华冲 | 0ms | High |
| p1 | 2:37 | Attack | 0ms | Low |
| p1 | 2:37 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 2:38 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 2:39 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 2:40 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 2:40 | Attack | 0ms | Low |
| p1 | 2:41 | 地狱之火炎 | 0ms | Low |
| p1 | 2:43 | 龙神的加护 | 2970ms | Low |
| p1 | 2:46 | 死亡轮回 | 0ms | Low |
| p1 | 2:47 | 真龙波 | 0ms | Low |
| p1 | 2:49 | Attack | 0ms | Low |
| p1 | 2:49 | 真龙波 | 0ms | Low |
| p1 | 2:52 | Attack | 0ms | Low |
| p1 | 2:52 | 真龙波 | 0ms | Low |
| p1 | 2:53 | 雷光链 | 0ms | Low |
| p1 | 2:55 | Attack | 0ms | Low |
| p1 | 2:56 | 真龙波 | 0ms | Low |
| p1 | 2:56 | 寒冰球 | 0ms | Low |
| p1 | 2:58 | 寒冰球 | 0ms | Low |
| p1 | 2:59 | 雷光链 | 0ms | Low |
| p1 | 2:59 | 月流电圈 | 0ms | Low |
| p1 | 3:00 | 寒冰球 | 0ms | Low |
| p1 | 3:02 | 寒冰球 | 0ms | Low |
| p1 | 3:03 | 死亡风暴 | 0ms | Low |
| p1 | 3:03 | 救世之翼 | 2976ms | Low |
| p1 | 3:05 | 烈火球 | 0ms | Low |
| p1 | 3:06 | Attack | 0ms | Low |
| p1 | 3:07 | 钢铁战车 | 0ms | Low |
| p1 | 3:07 | 大地之怒 | 0ms | Low |
| p1 | 3:07 | 救世之翼 | 2975ms | Low |
| p1 | 3:09 | Attack | 0ms | Low |
| p1 | 3:12 | 寒冰球 | 0ms | Low |
| p1 | 3:12 | Attack | 0ms | Low |
| p1 | 3:14 | 寒冰球 | 0ms | Low |
| p1 | 3:14 | 巴哈姆特之爪 | 0ms | Medium |
| p1 | 3:15 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 3:15 | Attack | 0ms | Low |
| p1 | 3:16 | 寒冰球 | 0ms | Low |
| p1 | 3:16 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 3:17 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 3:18 | Attack | 0ms | Low |
| p1 | 3:18 | 寒冰球 | 0ms | Low |
| p1 | 3:18 | 地狱之火炎 | 0ms | Low |
| p1 | 3:18 | 雷光链 | 0ms | Low |
| p1 | 3:21 | 烈火球 | 0ms | Low |
| p1 | 3:21 | Attack | 0ms | Low |
| p1 | 3:21 | 大气爆发 | 0ms | Low |
| p1 | 3:24 | 热离子光束 | 0ms | High |
| p1 | 3:25 | 雷光链 | 0ms | Low |
| p1 | 3:25 | Attack | 0ms | Low |
| p1 | 3:32 | 救世之翼 | 3024ms | Low |
| p1 | 3:32 | 死亡风暴 | 0ms | Low |
| p1 | 3:34 | Attack | 0ms | Low |
| p1 | 3:36 | 救世之翼 | 2959ms | Low |
| p1 | 3:37 | Attack | 0ms | Low |
| p1 | 3:38 | 真龙波 | 0ms | Low |
| p1 | 3:38 | 雷光链 | 0ms | Low |
| p1 | 3:38 | 寒冰球 | 0ms | Low |
| p1 | 3:40 | 寒冰球 | 0ms | Low |
| p1 | 3:40 | 救世之翼 | 2950ms | Low |
| p1 | 3:40 | Attack | 0ms | Low |
| p1 | 3:41 | 真龙波 | 0ms | Low |
| p1 | 3:42 | 寒冰球 | 0ms | Low |
| p1 | 3:43 | Attack | 0ms | Low |
| p1 | 3:44 | 雷光链 | 0ms | Low |
| p1 | 3:44 | 真龙波 | 0ms | Low |
| p1 | 3:44 | 寒冰球 | 0ms | Low |
| p1 | 3:46 | Attack | 0ms | Low |
| p1 | 3:47 | 真龙波 | 0ms | Low |
| p1 | 3:47 | 烈火球 | 0ms | Low |
| p1 | 3:48 | 死亡轮回 | 0ms | Low |
| p1 | 3:49 | Attack | 0ms | Medium |
| p1 | 3:50 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 3:51 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 3:52 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 3:52 | 月流电圈 | 0ms | Low |
| p1 | 3:52 | Attack | 0ms | Low |
| p1 | 3:53 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 3:56 | Attack | 0ms | Low |
| p1 | 3:59 | 寒冰球 | 0ms | Low |
| p1 | 4:01 | 凶鸟冲 | 0ms | Low |
| p1 | 4:01 | 寒冰球 | 0ms | Low |
| p1 | 4:03 | 寒冰球 | 0ms | Low |
| p1 | 4:04 | 大地之怒 | 0ms | Low |
| p1 | 4:05 | 雷光链 | 0ms | Low |
| p1 | 4:05 | 寒冰球 | 0ms | Low |
| p1 | 4:07 | Attack | 0ms | Low |
| p1 | 4:08 | 烈火球 | 0ms | Low |
| p1 | 4:08 | 救世之翼 | 2990ms | Low |
| p1 | 4:09 | 死亡风暴 | 0ms | Low |
| p1 | 4:09 | 大气爆发 | 0ms | Low |
| p1 | 4:10 | 雷光链 | 0ms | Low |
| p1 | 4:10 | Attack | 0ms | Low |
| p1 | 4:11 | 雷光链 | 0ms | Low |
| p1 | 4:12 | 救世之翼 | 3001ms | Low |
| p1 | 4:13 | Attack | 0ms | Low |
| p1 | 4:14 | 寒冰球 | 0ms | Low |
| p1 | 4:15 | 寒冰球 | 0ms | Low |
| p1 | 4:16 | 寒冰球 | 0ms | Low |
| p1 | 4:16 | Attack | 0ms | Low |
| p1 | 4:16 | 救世之翼 | 2997ms | Low |
| p1 | 4:17 | 寒冰球 | 0ms | Low |
| p1 | 4:18 | 寒冰球 | 0ms | Low |
| p1 | 4:18 | 地狱之火炎 | 0ms | Low |
| p1 | 4:19 | 寒冰球 | 0ms | Low |
| p1 | 4:20 | 寒冰球 | 0ms | Low |
| p1 | 4:21 | Attack | 0ms | Low |
| p1 | 4:21 | 寒冰球 | 0ms | Low |
| p1 | 4:25 | 凶鸟尖喙 | 3964ms | High |
| p1 | 4:34 | Attack | 0ms | Low |
| p1 | 4:50 | 真龙波 | 0ms | Low |
| p1 | 4:51 | 钢铁战车 | 0ms | Low |
| p1 | 4:53 | 死亡轮回 | 0ms | Low |
| p1 | 4:53 | Attack | 0ms | Low |
| p1 | 4:54 | 真龙波 | 0ms | Low |
| p1 | 4:56 | 真龙波 | 0ms | Low |
| p1 | 4:56 | 热离子光束 | 0ms | High |
| p1 | 5:00 | 超新星 | 0ms | Low |
| p1 | 5:02 | 超新星 | 0ms | Low |
| p1 | 5:03 | 低温俯冲 | 3972ms | Low |
| p1 | 5:04 | 超新星 | 0ms | Low |
| p1 | 5:04 | 真龙波 | 0ms | Low |
| p1 | 5:05 | 超新星 | 0ms | Low |
| p1 | 5:06 | 第七灵灾 | 0ms | High |
| p1 | 5:07 | 低温俯冲 | 3960ms | Low |
| p1 | 5:09 | 灵灾之炎 | 0ms | High |
| p1 | 5:10 | 灵灾之炎 | 0ms | Low |
| p1 | 5:11 | 低温俯冲 | 3979ms | Low |
| p1 | 5:11 | 灵灾之炎 | 0ms | Low |
| p1 | 5:14 | 灵灾之焰 | 0ms | Lethal |
| p1 | 5:17 | Attack | 0ms | Low |
| p1 | 5:17 | 巴哈姆特之爪 | 0ms | Medium |
| p1 | 5:18 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 5:19 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 5:20 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 5:20 | Attack | 0ms | Low |
| p1 | 5:21 | 大地之怒 | 0ms | Low |
| p1 | 5:23 | Attack | 0ms | Low |
| p1 | 5:23 | 核爆吐息 | 0ms | Lethal |
| p1 | 5:27 | 夷为平地 | 3966ms | Lethal |
| p1 | 5:33 | 大气爆发 | 0ms | Low |
| p1 | 5:33 | Attack | 0ms | Low |
| p1 | 5:34 | 进军的三重奏 | 3953ms | Low |
| p1 | 5:37 | 地狱之火炎 | 0ms | Low |
| p1 | 5:43 | 旋风冲 | 3971ms | Low |
| p1 | 5:43 | 月流冲 | 3971ms | Low |
| p1 | 5:43 | 百万核爆冲 | 3971ms | Low |
| p1 | 5:50 | 百万核爆 | 2979ms | Low |
| p1 | 5:51 | 百万核爆 | 0ms | High |
| p1 | 5:53 | 百万核爆 | 3000ms | Low |
| p1 | 5:53 | 液体地狱 | 0ms | Low |
| p1 | 5:54 | 液体地狱 | 0ms | Low |
| p1 | 5:55 | 百万核爆 | 0ms | High |
| p1 | 5:55 | 液体地狱 | 0ms | Low |
| p1 | 5:57 | 液体地狱 | 0ms | Low |
| p1 | 5:57 | 大地摇动 | 0ms | High |
| p1 | 5:58 | 液体地狱 | 0ms | Low |
| p1 | 5:59 | 风暴之翼 | 0ms | High |
| p1 | 6:00 | 风暴之翼 | 0ms | Low |
| p1 | 6:01 | 风暴之翼 | 0ms | Low |
| p1 | 6:01 | Attack | 0ms | Low |
| p1 | 6:03 | 核爆吐息 | 0ms | Medium |
| p1 | 6:04 | Attack | 0ms | Low |
| p1 | 6:07 | 夷为平地 | 3978ms | Lethal |
| p1 | 6:08 | 死亡轮回 | 0ms | Low |
| p1 | 6:10 | 真龙波 | 0ms | Low |
| p1 | 6:13 | 真龙波 | 0ms | Low |
| p1 | 6:14 | Attack | 0ms | Low |
| p1 | 6:16 | 黑炎的三重奏 | 3970ms | Low |
| p1 | 6:16 | 真龙波 | 0ms | Low |
| p1 | 6:24 | 百万核爆冲 | 3952ms | Low |
| p1 | 6:30 | 百万核爆 | 7973ms | Medium |
| p1 | 6:31 | 真龙波 | 0ms | Low |
| p1 | 6:32 | 热离子光束 | 0ms | High |
| p1 | 6:36 | 百万核爆 | 0ms | High |
| p1 | 6:38 | 大地之怒 | 0ms | Low |
| p1 | 6:38 | 百万核爆 | 8000ms | Low |
| p1 | 6:38 | Attack | 0ms | Low |
| p1 | 6:38 | 十亿核爆 | 5963ms | Lethal |
| p1 | 6:46 | 地狱之火炎 | 0ms | Low |
| p1 | 6:47 | Attack | 0ms | Low |
| p1 | 6:49 | 月流电圈 | 0ms | Low |
| p1 | 6:50 | Attack | 0ms | Low |
| p1 | 6:53 | Attack | 0ms | Low |
| p1 | 6:54 | 核爆吐息 | 0ms | Medium |
| p1 | 6:54 | 大气爆发 | 0ms | Low |
| p1 | 6:56 | 核爆吐息 | 0ms | Low |
| p1 | 6:56 | Attack | 0ms | Low |
| p1 | 6:58 | 核爆吐息 | 0ms | Low |
| p1 | 6:58 | 陨石流 | 0ms | High |
| p1 | 7:03 | Attack | 0ms | Low |
| p1 | 7:06 | Attack | 0ms | Low |
| p1 | 7:07 | 灾厄的三重奏 | 3953ms | Low |
| p1 | 7:10 | 死亡轮回 | 0ms | Low |
| p1 | 7:14 | 真龙波 | 0ms | Low |
| p1 | 7:14 | 超新星 | 0ms | Low |
| p1 | 7:15 | 超新星 | 0ms | Low |
| p1 | 7:16 | 真龙波 | 0ms | Low |
| p1 | 7:17 | 超新星 | 0ms | Low |
| p1 | 7:21 | 凶鸟冲 | 0ms | Low |
| p1 | 7:22 | 以太失控 | 5002ms | Medium |
| p1 | 7:24 | 真龙波 | 0ms | Low |
| p1 | 7:26 | 风暴之翼 | 0ms | High |
| p1 | 7:27 | 风暴之翼 | 0ms | Low |
| p1 | 7:28 | 风暴之翼 | 0ms | Low |
| p1 | 7:29 | 十亿核爆 | 5973ms | Lethal |
| p1 | 7:31 | 真龙波 | 0ms | Low |
| p1 | 7:35 | Attack | 0ms | Low |
| p1 | 7:37 | 地狱之火炎 | 0ms | Low |
| p1 | 7:38 | Attack | 0ms | Low |
| p1 | 7:41 | 核爆吐息 | 0ms | Medium |
| p1 | 7:42 | Attack | 0ms | Low |
| p1 | 7:42 | 大地之怒 | 0ms | Low |
| p1 | 7:44 | 百万核爆 | 2998ms | Low |
| p1 | 7:46 | 夷为平地 | 3957ms | Lethal |
| p1 | 7:55 | 核爆吐息 | 0ms | Medium |
| p1 | 7:56 | Attack | 0ms | Low |
| p1 | 7:59 | 天地的三重奏 | 3963ms | Low |
| p1 | 8:03 | 火球 | 0ms | High |
| p1 | 8:08 | 旋风冲 | 3970ms | Low |
| p1 | 8:08 | 百万核爆冲 | 3970ms | Low |
| p1 | 8:11 | Attack | 0ms | Low |
| p1 | 8:14 | 百万核爆 | 7970ms | Medium |
| p1 | 8:14 | 死亡轮回 | 0ms | Low |
| p1 | 8:14 | 天崩地裂 | 2992ms | Low |
| p1 | 8:16 | 真龙波 | 0ms | Low |
| p1 | 8:18 | 百万核爆 | 3000ms | Low |
| p1 | 8:18 | 真龙波 | 0ms | Low |
| p1 | 8:19 | 天崩地裂 | 0ms | Lethal |
| p1 | 8:21 | 真龙波 | 0ms | Low |
| p1 | 8:22 | 百万核爆 | 8000ms | Low |
| p1 | 8:23 | 热离子爆发 | 3000ms | Low |
| p1 | 8:25 | 热离子爆发 | 3000ms | Low |
| p1 | 8:26 | 热离子爆发 | 3000ms | Low |
| p1 | 8:27 | 热离子爆发 | 3000ms | Low |
| p1 | 8:27 | 真龙波 | 0ms | Low |
| p1 | 8:28 | 热离子爆发 | 3000ms | Low |
| p1 | 8:29 | 热离子爆发 | 3000ms | Low |
| p1 | 8:30 | 热离子爆发 | 3000ms | Low |
| p1 | 8:31 | 热离子爆发 | 3000ms | Low |
| p1 | 8:33 | Attack | 0ms | Low |
| p1 | 8:33 | 十亿核爆 | 5969ms | Lethal |
| p1 | 8:40 | 陨石流 | 0ms | High |
| p1 | 8:41 | 陨石流 | 0ms | Medium |
| p1 | 8:42 | Attack | 0ms | Medium |
| p1 | 8:42 | 陨石流 | 0ms | Medium |
| p1 | 8:43 | 陨石流 | 0ms | Low |
| p1 | 8:43 | 魔力爆散 | 0ms | Low |
| p1 | 8:45 | Attack | 0ms | Low |
| p1 | 8:48 | Attack | 0ms | Low |
| p1 | 8:48 | 核爆吐息 | 0ms | High |
| p1 | 8:50 | 核爆吐息 | 0ms | Low |
| p1 | 8:51 | Attack | 0ms | Low |
| p1 | 8:52 | 核爆吐息 | 0ms | Low |
| p1 | 9:00 | 连击的三重奏 | 3975ms | Low |
| p1 | 9:02 | 大地之怒 | 0ms | Low |
| p1 | 9:02 | Attack | 0ms | Low |
| p1 | 9:09 | 魔力炼成 | 3001ms | Low |
| p1 | 9:11 | Attack | 0ms | Medium |
| p1 | 9:12 | 死亡轮回 | 0ms | Low |
| p1 | 9:13 | 陨石流 | 0ms | Low |
| p1 | 9:14 | 陨石流 | 0ms | Low |
| p1 | 9:14 | 真龙波 | 0ms | Low |
| p1 | 9:15 | 陨石流 | 0ms | Low |
| p1 | 9:15 | 魔力爆散 | 0ms | Low |
| p1 | 9:16 | 陨石流 | 0ms | Low |
| p1 | 9:16 | 真龙波 | 0ms | Low |
| p1 | 9:18 | 魔力爆散 | 0ms | Low |
| p1 | 9:19 | 魔力爆散 | 0ms | Low |
| p1 | 9:19 | 真龙波 | 0ms | Low |
| p1 | 9:23 | 地狱之火炎 | 0ms | Low |
| p1 | 9:23 | 大气爆发 | 0ms | Low |
| p1 | 9:25 | 真龙波 | 0ms | Low |
| p1 | 9:26 | 大地摇动 | 0ms | Lethal |
| p1 | 9:31 | 大地摇动 | 0ms | High |
| p1 | 9:33 | Attack | 0ms | Low |
| p1 | 9:33 | 十亿核爆 | 5960ms | Lethal |
| p1 | 9:46 | 夷为平地 | 3959ms | Lethal |
| p1 | 9:52 | 魔力炼成 | 2993ms | Low |
| p1 | 9:53 | 核爆吐息 | 0ms | Medium |
| p1 | 9:57 | 大地之怒 | 0ms | Low |
| p1 | 9:57 | 群龙的八重奏 | 3981ms | Low |
| p1 | 10:10 | 月流冲 | 3959ms | Low |
| p1 | 10:24 | Attack | 0ms | Low |
| p1 | 10:27 | 百万核爆冲 | 3967ms | Low |
| p1 | 10:28 | Attack | 0ms | Low |
| p1 | 10:30 | Attack | 0ms | Low |
| p1 | 10:31 | Attack | 0ms | Low |
| p1 | 10:31 | 真龙波 | 0ms | Low |
| p1 | 10:32 | 地狱之火炎 | 0ms | Low |
| p1 | 10:33 | 百万核爆 | 7964ms | Medium |
| p1 | 10:34 | 死亡轮回 | 0ms | Low |
| p1 | 10:36 | 真龙波 | 0ms | Low |
| p1 | 10:36 | 旋风冲 | 3971ms | Low |
| p1 | 10:38 | 真龙波 | 0ms | Low |
| p1 | 10:38 | 液体地狱 | 0ms | Low |
| p1 | 10:38 | Attack | 0ms | Low |
| p1 | 10:39 | 液体地狱 | 0ms | Low |
| p1 | 10:39 | 百万核爆 | 0ms | Lethal |
| p1 | 10:40 | 液体地狱 | 0ms | Low |
| p1 | 10:41 | 百万核爆 | 8000ms | Low |
| p1 | 10:41 | 液体地狱 | 0ms | Low |
| p1 | 10:41 | 真龙波 | 0ms | Low |
| p1 | 10:42 | 液体地狱 | 0ms | Low |
| p1 | 10:42 | Attack | 0ms | Low |
| p1 | 10:45 | Attack | 0ms | Low |
| p1 | 10:47 | 旋风 | 1953ms | Low |
| p1 | 10:48 | Attack | 0ms | Low |
| p1 | 10:49 | 魔力爆散 | 0ms | Low |
| p1 | 10:50 | 魔力爆散 | 0ms | Low |
| p1 | 10:51 | Attack | 0ms | Low |
| p1 | 10:56 | 龙神的加护 | 0ms | Low |
| p1 | 11:03 | Attack | 0ms | Low |
| p1 | 11:05 | 热离子光束 | 0ms | High |
| p1 | 11:05 | 垂直下落 | 0ms | Medium |
| p1 | 11:06 | Attack | 0ms | Low |
| p1 | 11:09 | Attack | 0ms | Medium |
| p1 | 11:13 | Attack | 0ms | Low |
| p1 | 11:18 | Attack | 0ms | Low |
| p1 | 11:19 | Attack | 0ms | Low |
| p1 | 11:20 | 旋风 | 1970ms | Low |
| p1 | 11:23 | 魔力爆散 | 0ms | Low |
| p1 | 11:23 | Attack | 0ms | Medium |
| p1 | 11:23 | 死亡轮回 | 0ms | Low |
| p1 | 11:25 | 真龙波 | 0ms | Low |
| p1 | 11:26 | Attack | 0ms | Low |
| p1 | 11:26 | 真龙波 | 0ms | Low |
| p1 | 11:28 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 11:29 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 11:29 | Attack | 0ms | Medium |
| p1 | 11:30 | 真龙波 | 0ms | Low |
| p1 | 11:30 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 11:31 | 巴哈姆特之爪 | 0ms | Low |
| p1 | 11:33 | Attack | 0ms | Medium |
| p1 | 11:33 | 凶鸟冲 | 0ms | Low |
| p1 | 11:34 | 地狱之火炎 | 0ms | Low |
| p1 | 11:36 | Attack | 0ms | Low |
| p1 | 11:38 | 死刑 | 3969ms | High |
| p1 | 11:41 | Attack | 0ms | Low |
| p1 | 11:42 | 大地之怒 | 0ms | Low |
| p1 | 11:43 | Attack | 0ms | Low |
| p1 | 11:44 | Attack | 0ms | Low |
| p1 | 11:44 | 魔力炼成 | 2996ms | Low |
| p1 | 11:45 | 百万核爆 | 4978ms | Lethal |
| p1 | 11:47 | Attack | 0ms | Low |
| p1 | 11:48 | 液体地狱 | 0ms | Low |
| p1 | 11:49 | 液体地狱 | 0ms | Low |
| p1 | 11:50 | Attack | 0ms | Low |
| p1 | 11:50 | 真龙波 | 0ms | Low |
| p1 | 11:50 | 旋风 | 1961ms | Low |
| p1 | 11:51 | 液体地狱 | 0ms | Low |
| p1 | 11:52 | 液体地狱 | 0ms | Low |
| p1 | 11:53 | 液体地狱 | 0ms | Low |
| p1 | 11:54 | Attack | 0ms | Medium |
| p1 | 11:54 | 凶鸟尖喙 | 3971ms | Lethal |
| p1 | 11:56 | 大气爆发 | 0ms | Low |
| p1 | 11:58 | Attack | 0ms | Low |
| p1 | 12:00 | Attack | 0ms | Medium |
| p1 | 12:00 | 魔力爆散 | 0ms | Low |
| p1 | 12:01 | Attack | 0ms | Low |
| p1 | 12:02 | 垂直下落 | 0ms | Medium |
| p1 | 12:03 | 魔力爆散 | 0ms | Low |
| p1 | 12:03 | Attack | 0ms | Low |
| p1 | 12:04 | Attack | 0ms | Low |
| p1 | 12:06 | Attack | 0ms | Low |
| p1 | 12:09 | Attack | 0ms | Low |
| p1 | 12:11 | Attack | 0ms | Low |
| p1 | 12:12 | Attack | 0ms | Low |
| p1 | 12:13 | 大地之怒 | 0ms | Low |
| p1 | 12:14 | Attack | 0ms | Low |
| p1 | 12:17 | Attack | 0ms | Low |
| p1 | 12:20 | Attack | 0ms | Low |
| p1 | 12:21 | Attack | 0ms | Low |
| p1 | 12:24 | Attack | 0ms | Low |
| p1 | 12:26 | Attack | 0ms | Low |
| p1 | 12:27 | 旋风 | 1961ms | Low |
| p1 | 12:28 | 魔力爆散 | 0ms | Low |
| p1 | 12:32 | Attack | 0ms | Low |
| p1 | 12:35 | Attack | 0ms | Low |
| p1 | 12:38 | Attack | 0ms | Low |
| p1 | 12:39 | 凶鸟冲 | 0ms | Low |
| p1 | 12:41 | Attack | 0ms | Low |
| p1 | 13:04 | 万亿核爆 | 0ms | Lethal |
| p1 | 13:06 | 真龙波 | 0ms | Low |
| p1 | 13:06 | 地狱之火炎 | 0ms | Low |
| p1 | 13:08 | 死亡轮回 | 0ms | Low |
| p1 | 13:10 | 真龙波 | 0ms | Low |
| p1 | 13:12 | 真龙波 | 0ms | Low |
| p1 | 13:16 | 真龙波 | 0ms | Low |
| p1 | 13:20 | Attack | 0ms | Low |
| p1 | 13:29 | 转生之炎 | 0ms | Low |
| p1 | 13:35 | unknown_2707 | 0ms | Low |
| p1 | 13:41 | Attack | 0ms | Low |
| p1 | 13:49 | 无尽顿悟 | 5973ms | Lethal |
| p1 | 13:55 | 大气爆发 | 0ms | Low |
| p1 | 13:57 | 死亡轮回 | 3965ms | Lethal |
| p1 | 14:04 | 死亡轮回 | 0ms | Medium |
| p1 | 14:05 | 死亡轮回 | 0ms | Low |
| p1 | 14:06 | Attack | 0ms | Low |
| p1 | 14:10 | 百京核爆 | 3974ms | Low |
| p1 | 14:12 | 百京核爆 | 4000ms | Low |
| p1 | 14:13 | 死亡轮回 | 0ms | Low |
| p1 | 14:15 | 百京核爆 | 934ms | Low |
| p1 | 14:16 | Attack | 0ms | Low |
| p1 | 14:16 | 百京核爆 | 4000ms | Low |
| p1 | 14:17 | 真龙波 | 0ms | Low |
| p1 | 14:17 | 百京核爆 | 0ms | Low |
| p1 | 14:18 | 百京核爆 | 978ms | Low |
| p1 | 14:19 | Attack | 0ms | Low |
| p1 | 14:19 | 百京核爆 | 4000ms | Low |
| p1 | 14:20 | 真龙波 | 0ms | Low |
| p1 | 14:20 | 百京核爆 | 0ms | Low |
| p1 | 14:22 | 百京核爆 | 4000ms | Low |
| p1 | 14:22 | Attack | 0ms | Low |
| p1 | 14:23 | 真龙波 | 0ms | Low |
| p1 | 14:23 | 百京核爆 | 0ms | Low |
| p1 | 14:25 | 百京核爆 | 0ms | Low |
| p1 | 14:25 | Attack | 0ms | Low |
| p1 | 14:26 | 百京核爆 | 0ms | Low |
| p1 | 14:28 | 百京核爆 | 0ms | Low |
| p1 | 14:29 | 死亡轮回 | 3966ms | Lethal |
| p1 | 14:29 | 百京核爆 | 0ms | Low |
| p1 | 14:35 | 死亡轮回 | 0ms | Lethal |
| p1 | 14:36 | 死亡轮回 | 0ms | Low |
| p1 | 14:37 | 死亡轮回 | 0ms | Low |
| p1 | 14:38 | Attack | 0ms | Low |
| p1 | 14:41 | 真龙波 | 0ms | Low |
| p1 | 14:41 | Attack | 0ms | Low |
| p1 | 14:44 | 无尽顿悟 | 5959ms | Lethal |
| p1 | 14:53 | Attack | 0ms | Low |
| p1 | 14:58 | 百京核爆 | 3962ms | Low |
| p1 | 15:00 | 百京核爆 | 4000ms | Low |
| p1 | 15:03 | Attack | 0ms | Low |
| p1 | 15:03 | 百京核爆 | 940ms | Low |
| p1 | 15:04 | 百京核爆 | 4000ms | Low |
| p1 | 15:06 | 百京核爆 | 985ms | Low |
| p1 | 15:06 | Attack | 0ms | Low |
| p1 | 15:07 | 百京核爆 | 4000ms | Low |
| p1 | 15:08 | 百京核爆 | 0ms | Low |
| p1 | 15:09 | 百京核爆 | 0ms | Low |
| p1 | 15:09 | Attack | 0ms | Low |
| p1 | 15:10 | 百京核爆 | 4000ms | Low |
| p1 | 15:11 | 百京核爆 | 0ms | Low |
| p1 | 15:12 | 百京核爆 | 0ms | Low |
| p1 | 15:12 | Attack | 0ms | Low |
| p1 | 15:13 | 百京核爆 | 0ms | Low |
| p1 | 15:14 | 百京核爆 | 0ms | Low |
| p1 | 15:15 | 百京核爆 | 0ms | Low |
| p1 | 15:16 | 百京核爆 | 0ms | Low |
| p1 | 15:18 | 无尽顿悟 | 5959ms | Low |
| p1 | 15:18 | 百京核爆 | 0ms | Low |
| p1 | 15:20 | 真龙波 | 0ms | Low |
| p1 | 15:23 | 真龙波 | 0ms | Low |
| p1 | 15:24 | Attack | 0ms | Low |
| p1 | 15:25 | 死亡轮回 | 0ms | Low |
| p1 | 15:28 | 真龙波 | 0ms | Low |
| p1 | 15:28 | Attack | 0ms | Low |
| p1 | 15:32 | 死亡轮回 | 3964ms | Low |
| p1 | 15:38 | 死亡轮回 | 0ms | Low |
| p1 | 15:39 | 死亡轮回 | 0ms | Low |
| p1 | 15:40 | 死亡轮回 | 0ms | Low |
| p1 | 15:41 | 死亡轮回 | 0ms | Low |
| p1 | 15:42 | Attack | 0ms | Low |
| p1 | 15:45 | Attack | 0ms | Low |
| p1 | 15:48 | 百京核爆 | 3971ms | Low |
| p1 | 15:50 | 百京核爆 | 4000ms | Low |
| p1 | 15:53 | 百京核爆 | 937ms | Low |
| p1 | 15:54 | 百京核爆 | 4000ms | Low |
| p1 | 15:55 | Attack | 0ms | Low |
| p1 | 15:56 | 百京核爆 | 980ms | Low |
| p1 | 15:57 | 百京核爆 | 4000ms | Low |
| p1 | 15:58 | Attack | 0ms | Low |
| p1 | 15:59 | 百京核爆 | 0ms | Low |
| p1 | 16:00 | 百京核爆 | 4000ms | Low |
| p1 | 16:01 | Attack | 0ms | Low |
| p1 | 16:02 | 百京核爆 | 0ms | Low |
| p1 | 16:03 | 百京核爆 | 0ms | Low |
| p1 | 16:05 | 百京核爆 | 0ms | Low |
| p1 | 16:06 | 百京核爆 | 0ms | Low |
| p1 | 16:07 | 无尽顿悟 | 5967ms | Lethal |
| p1 | 16:08 | 百京核爆 | 0ms | Low |
| p1 | 16:24 | 死亡轮回 | 4000ms | Low |

## 战士（ai.war）

- 减伤条目 51，爆发窗口 19

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.ally.nascent_flash | 0.0s | Attack |
| 0:03 | mit.party.reprisal | 3.0s | 无尽顿悟 |
| 0:11 | mit.self.rampart | 3.0s | 死亡轮回 |
| 0:20 | mit.self.vengeance | 3.0s | 死刑 |
| 0:55 | mit.self.bloodwhetting | 2.0s | 死刑 |
| 1:36 | mit.party.reprisal | 3.0s | 火球 |
| 1:41 | mit.self.rampart | 3.0s | 死刑 |
| 1:41 | mit.self.bloodwhetting | 2.0s | 死刑 |
| 2:04 | mit.self.thrill | 2.5s | 垂直下落 |
| 2:35 | mit.self.bloodwhetting | 2.0s | 月华冲 |
| 2:49 | mit.self.vengeance | 3.0s | Attack |
| 3:06 | mit.ally.nascent_flash | 2.0s | Attack |
| 3:12 | mit.self.rampart | 3.0s | Attack |
| 3:24 | mit.party.reprisal | 3.0s | 热离子光束 |
| 3:37 | mit.self.thrill | 2.5s | Attack |
| 5:14 | mit.party.reprisal | 3.0s | 灵灾之焰 |
| 5:17 | mit.self.thrill | 2.5s | Attack |
| 5:27 | mit.self.rampart | 3.0s | 夷为平地 |
| 6:38 | mit.party.reprisal | 3.0s | 十亿核爆 |
| 6:38 | mit.ally.nascent_flash | 2.0s | Attack |
| 7:26 | mit.self.vengeance | 3.0s | 风暴之翼 |
| 7:41 | mit.ally.nascent_flash | 2.0s | 核爆吐息 |
| 7:46 | mit.self.rampart | 3.0s | 夷为平地 |
| 7:55 | mit.self.thrill | 2.5s | 核爆吐息 |
| 8:14 | mit.party.shake_it_off | 3.0s | 百万核爆 |
| 8:19 | mit.party.reprisal | 3.0s | 天崩地裂 |
| 8:41 | mit.ally.nascent_flash | 2.0s | 陨石流 |
| 9:26 | mit.party.reprisal | 3.0s | 大地摇动 |
| 9:33 | mit.self.thrill | 2.5s | Attack |
| 9:46 | mit.self.rampart | 3.0s | 夷为平地 |
| 9:46 | mit.self.bloodwhetting | 2.0s | 夷为平地 |
| 10:33 | mit.party.reprisal | 3.0s | 百万核爆 |
| 11:05 | mit.self.bloodwhetting | 2.0s | 垂直下落 |
| 11:23 | mit.self.thrill | 2.5s | Attack |
| 11:38 | mit.self.vengeance | 3.0s | 死刑 |
| 11:45 | mit.party.reprisal | 3.0s | 百万核爆 |
| 11:54 | mit.self.rampart | 3.0s | 凶鸟尖喙 |
| 11:54 | mit.ally.nascent_flash | 2.0s | Attack |
| 12:20 | mit.self.bloodwhetting | 2.0s | Attack |
| 13:04 | mit.party.reprisal | 3.0s | 万亿核爆 |
| 13:20 | mit.self.bloodwhetting | 2.0s | Attack |
| 13:41 | mit.self.vengeance | 3.0s | Attack |
| 13:57 | mit.self.rampart | 3.0s | 死亡轮回 |
| 13:57 | mit.self.bloodwhetting | 2.0s | 死亡轮回 |
| 14:16 | mit.self.thrill | 2.5s | Attack |
| 14:44 | mit.party.reprisal | 3.0s | 无尽顿悟 |
| 15:03 | mit.self.bloodwhetting | 2.0s | Attack |
| 15:28 | mit.self.rampart | 3.0s | Attack |
| 15:32 | mit.self.bloodwhetting | 2.0s | 死亡轮回 |
| 15:42 | mit.self.vengeance | 3.0s | Attack |
| 16:07 | mit.party.reprisal | 3.0s | 无尽顿悟 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:32–13:47、14:32–14:47、15:32–15:47、16:32–16:47、17:32–17:39

职业攻略：[guides/ai.war.md](../guides/ai.war.md)

## 骑士（ai.pld）

- 减伤条目 93，爆发窗口 19

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.self.rampart | 0.0s | Attack |
| 0:03 | mit.party.divine_veil | 3.0s | 无尽顿悟 |
| 0:06 | mit.ally.intervention | 3.0s | 垂直下落 |
| 0:11 | mit.self.sentinel | 3.0s | 死亡轮回 |
| 0:11 | mit.self.sheltron | 3.0s | 死亡轮回 |
| 0:12 | mit.ally.cover | 3.0s | Attack |
| 0:16 | mit.party.reprisal | 3.0s | 火球 |
| 0:20 | mit.self.bulwark | 3.0s | 死刑 |
| 0:44 | mit.ally.intervention | 3.0s | Attack |
| 0:55 | mit.self.sheltron | 3.0s | 死刑 |
| 1:15 | mit.ally.intervention | 3.0s | Attack |
| 1:36 | mit.party.divine_veil | 3.0s | 火球 |
| 1:41 | mit.self.rampart | 3.0s | 死刑 |
| 1:41 | mit.self.sheltron | 3.0s | 死刑 |
| 1:48 | mit.ally.intervention | 3.0s | 垂直下落 |
| 2:04 | mit.self.bulwark | 3.0s | 垂直下落 |
| 2:24 | mit.party.reprisal | 3.0s | 天崩地裂 |
| 2:35 | mit.self.sheltron | 3.0s | 月华冲 |
| 2:37 | mit.self.sentinel | 3.0s | Attack |
| 2:37 | mit.ally.intervention | 3.0s | 巴哈姆特之爪 |
| 2:40 | mit.ally.cover | 3.0s | Attack |
| 3:09 | mit.ally.intervention | 3.0s | Attack |
| 3:12 | mit.self.rampart | 3.0s | Attack |
| 3:14 | mit.self.sheltron | 3.0s | 巴哈姆特之爪 |
| 3:24 | mit.party.divine_veil | 3.0s | 热离子光束 |
| 3:34 | mit.self.bulwark | 3.0s | Attack |
| 3:40 | mit.ally.intervention | 3.0s | Attack |
| 3:49 | mit.self.sheltron | 3.0s | Attack |
| 4:10 | mit.ally.intervention | 3.0s | Attack |
| 4:25 | mit.self.sheltron | 3.0s | 凶鸟尖喙 |
| 4:53 | mit.ally.cover | 3.0s | Attack |
| 4:56 | mit.party.passage_of_arms | 3.0s | 热离子光束 |
| 5:14 | mit.party.reprisal | 3.0s | 灵灾之焰 |
| 5:17 | mit.ally.intervention | 3.0s | 巴哈姆特之爪 |
| 5:23 | mit.party.divine_veil | 3.0s | 核爆吐息 |
| 5:27 | mit.self.sentinel | 3.0s | 夷为平地 |
| 5:27 | mit.self.sheltron | 3.0s | 夷为平地 |
| 6:03 | mit.ally.intervention | 3.0s | 核爆吐息 |
| 6:07 | mit.self.rampart | 3.0s | 夷为平地 |
| 6:07 | mit.self.sheltron | 3.0s | 夷为平地 |
| 6:38 | mit.ally.intervention | 3.0s | Attack |
| 6:38 | mit.party.reprisal | 3.0s | 十亿核爆 |
| 6:54 | mit.self.sheltron | 3.0s | 核爆吐息 |
| 7:29 | mit.party.divine_veil | 3.0s | 十亿核爆 |
| 7:35 | mit.ally.intervention | 3.0s | Attack |
| 7:41 | mit.self.rampart | 3.0s | 核爆吐息 |
| 7:46 | mit.self.sentinel | 3.0s | 夷为平地 |
| 7:46 | mit.self.sheltron | 3.0s | 夷为平地 |
| 8:11 | mit.ally.intervention | 3.0s | Attack |
| 8:19 | mit.party.reprisal | 3.0s | 天崩地裂 |
| 8:33 | mit.party.passage_of_arms | 3.0s | 十亿核爆 |
| 8:41 | mit.ally.intervention | 3.0s | 陨石流 |
| 8:42 | mit.ally.cover | 3.0s | Attack |
| 8:48 | mit.self.sheltron | 3.0s | 核爆吐息 |
| 9:26 | mit.party.reprisal | 3.0s | 大地摇动 |
| 9:33 | mit.ally.intervention | 3.0s | Attack |
| 9:33 | mit.party.divine_veil | 3.0s | 十亿核爆 |
| 9:46 | mit.self.sentinel | 3.0s | 夷为平地 |
| 9:46 | mit.self.sheltron | 3.0s | 夷为平地 |
| 10:28 | mit.ally.intervention | 3.0s | Attack |
| 10:39 | mit.self.rampart | 3.0s | 百万核爆 |
| 10:39 | mit.self.sheltron | 3.0s | 百万核爆 |
| 11:05 | mit.party.reprisal | 3.0s | 热离子光束 |
| 11:05 | mit.ally.intervention | 3.0s | 垂直下落 |
| 11:09 | mit.self.sheltron | 3.0s | Attack |
| 11:23 | mit.ally.cover | 3.0s | Attack |
| 11:38 | mit.self.bulwark | 3.0s | 死刑 |
| 11:45 | mit.party.divine_veil | 3.0s | 百万核爆 |
| 11:54 | mit.ally.intervention | 3.0s | Attack |
| 11:54 | mit.self.sentinel | 3.0s | 凶鸟尖喙 |
| 11:54 | mit.self.sheltron | 3.0s | 凶鸟尖喙 |
| 12:11 | mit.self.rampart | 3.0s | Attack |
| 12:26 | mit.self.sheltron | 3.0s | Attack |
| 12:32 | mit.ally.intervention | 3.0s | Attack |
| 13:04 | mit.party.reprisal | 3.0s | 万亿核爆 |
| 13:20 | mit.self.sheltron | 3.0s | Attack |
| 13:41 | mit.ally.intervention | 3.0s | Attack |
| 13:49 | mit.party.divine_veil | 3.0s | 无尽顿悟 |
| 13:57 | mit.self.sentinel | 3.0s | 死亡轮回 |
| 13:57 | mit.self.sheltron | 3.0s | 死亡轮回 |
| 14:06 | mit.ally.cover | 3.0s | Attack |
| 14:16 | mit.ally.intervention | 3.0s | Attack |
| 14:29 | mit.self.rampart | 3.0s | 死亡轮回 |
| 14:29 | mit.self.sheltron | 3.0s | 死亡轮回 |
| 14:44 | mit.party.reprisal | 3.0s | 无尽顿悟 |
| 14:53 | mit.ally.intervention | 3.0s | Attack |
| 15:03 | mit.self.sheltron | 3.0s | Attack |
| 15:24 | mit.ally.intervention | 3.0s | Attack |
| 15:38 | mit.self.sheltron | 3.0s | 死亡轮回 |
| 15:55 | mit.ally.intervention | 3.0s | Attack |
| 15:58 | mit.self.sentinel | 3.0s | Attack |
| 16:01 | mit.self.rampart | 3.0s | Attack |
| 16:07 | mit.party.reprisal | 3.0s | 无尽顿悟 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:32–13:47、14:32–14:47、15:32–15:47、16:32–16:47、17:32–17:39

职业攻略：[guides/ai.pld.md](../guides/ai.pld.md)

## 白魔法师（ai.whm）

- 减伤条目 54，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.party.temperance | 3.0s | 无尽顿悟 |
| 0:11 | mit.ally.aquaveil | 2.5s | 死亡轮回 |
| 0:16 | mit.party.liturgy | 3.0s | 火球 |
| 0:20 | mit.ally.benison | 2.5s | 死刑 |
| 0:55 | mit.ally.benison | 2.5s | 死刑 |
| 1:36 | mit.party.plenary | 2.5s | 火球 |
| 1:41 | mit.ally.aquaveil | 2.5s | 死刑 |
| 1:48 | mit.ally.benison | 2.5s | 垂直下落 |
| 2:24 | mit.party.temperance | 3.0s | 天崩地裂 |
| 2:35 | mit.ally.benison | 2.5s | 月华冲 |
| 3:06 | mit.ally.benison | 2.5s | Attack |
| 3:14 | mit.ally.aquaveil | 2.5s | 巴哈姆特之爪 |
| 3:24 | mit.party.plenary | 2.5s | 热离子光束 |
| 3:49 | mit.ally.benison | 2.5s | Attack |
| 4:21 | mit.ally.benison | 2.5s | Attack |
| 4:25 | mit.ally.aquaveil | 2.5s | 凶鸟尖喙 |
| 4:56 | mit.party.plenary | 2.5s | 热离子光束 |
| 5:14 | mit.party.temperance | 3.0s | 灵灾之焰 |
| 5:17 | mit.ally.benison | 2.5s | 巴哈姆特之爪 |
| 5:23 | mit.party.liturgy | 3.0s | 核爆吐息 |
| 5:27 | mit.ally.aquaveil | 2.5s | 夷为平地 |
| 6:07 | mit.ally.benison | 2.5s | 夷为平地 |
| 6:38 | mit.ally.aquaveil | 2.5s | Attack |
| 6:38 | mit.party.plenary | 2.5s | 十亿核爆 |
| 6:54 | mit.ally.benison | 2.5s | 核爆吐息 |
| 7:26 | mit.ally.benison | 2.5s | 风暴之翼 |
| 7:29 | mit.party.temperance | 3.0s | 十亿核爆 |
| 7:46 | mit.ally.aquaveil | 2.5s | 夷为平地 |
| 8:11 | mit.ally.benison | 2.5s | Attack |
| 8:19 | mit.party.plenary | 2.5s | 天崩地裂 |
| 8:33 | mit.party.liturgy | 3.0s | 十亿核爆 |
| 8:48 | mit.ally.benison | 2.5s | 核爆吐息 |
| 9:26 | mit.party.plenary | 2.5s | 大地摇动 |
| 9:33 | mit.party.temperance | 3.0s | 十亿核爆 |
| 9:46 | mit.ally.aquaveil | 2.5s | 夷为平地 |
| 9:53 | mit.ally.benison | 2.5s | 核爆吐息 |
| 10:39 | mit.ally.benison | 2.5s | 百万核爆 |
| 10:48 | mit.ally.aquaveil | 2.5s | Attack |
| 11:05 | mit.party.plenary | 2.5s | 热离子光束 |
| 11:38 | mit.ally.benison | 2.5s | 死刑 |
| 11:45 | mit.party.temperance | 3.0s | 百万核爆 |
| 11:54 | mit.ally.aquaveil | 2.5s | 凶鸟尖喙 |
| 12:09 | mit.ally.benison | 2.5s | Attack |
| 12:41 | mit.ally.benison | 2.5s | Attack |
| 13:04 | mit.party.liturgy | 3.0s | 万亿核爆 |
| 13:20 | mit.ally.benison | 2.5s | Attack |
| 13:49 | mit.party.temperance | 3.0s | 无尽顿悟 |
| 13:57 | mit.ally.aquaveil | 2.5s | 死亡轮回 |
| 14:29 | mit.ally.benison | 2.5s | 死亡轮回 |
| 14:44 | mit.party.plenary | 2.5s | 无尽顿悟 |
| 15:03 | mit.ally.aquaveil | 2.5s | Attack |
| 15:06 | mit.ally.benison | 2.5s | Attack |
| 15:38 | mit.ally.benison | 2.5s | 死亡轮回 |
| 16:07 | mit.party.temperance | 3.0s | 无尽顿悟 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:05–14:20、16:05–16:20

职业攻略：[guides/ai.whm.md](../guides/ai.whm.md)

## 学者（ai.sch）

- 减伤条目 52，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.party.seraph | 3.0s | 无尽顿悟 |
| 0:11 | mit.ally.excogitation | 3.0s | 死亡轮回 |
| 0:16 | mit.party.sacred_soil | 3.0s | 火球 |
| 0:20 | mit.ally.protraction | 3.0s | 死刑 |
| 1:36 | mit.party.sacred_soil | 3.0s | 火球 |
| 1:41 | mit.ally.excogitation | 3.0s | 死刑 |
| 1:48 | mit.ally.protraction | 3.0s | 垂直下落 |
| 2:24 | mit.party.sacred_soil | 3.0s | 天崩地裂 |
| 2:35 | mit.ally.excogitation | 3.0s | 月华冲 |
| 3:14 | mit.ally.protraction | 3.0s | 巴哈姆特之爪 |
| 3:21 | mit.ally.excogitation | 3.0s | Attack |
| 3:24 | mit.party.seraph | 3.0s | 热离子光束 |
| 4:16 | mit.ally.protraction | 3.0s | Attack |
| 4:25 | mit.ally.excogitation | 3.0s | 凶鸟尖喙 |
| 4:56 | mit.party.seraphism | 3.0s | 热离子光束 |
| 5:14 | mit.party.sacred_soil | 3.0s | 灵灾之焰 |
| 5:23 | mit.party.fey_illumination | 3.0s | 核爆吐息 |
| 5:27 | mit.ally.excogitation | 3.0s | 夷为平地 |
| 5:51 | mit.party.sacred_soil | 3.0s | 百万核爆 |
| 6:07 | mit.ally.protraction | 3.0s | 夷为平地 |
| 6:32 | mit.party.expedient | 3.0s | 热离子光束 |
| 6:38 | mit.party.sacred_soil | 3.0s | 十亿核爆 |
| 6:54 | mit.ally.excogitation | 3.0s | 核爆吐息 |
| 7:26 | mit.ally.protraction | 3.0s | 风暴之翼 |
| 7:29 | mit.party.sacred_soil | 3.0s | 十亿核爆 |
| 7:46 | mit.ally.excogitation | 3.0s | 夷为平地 |
| 8:03 | mit.party.seraphism | 3.0s | 火球 |
| 8:19 | mit.party.seraph | 3.0s | 天崩地裂 |
| 8:33 | mit.party.sacred_soil | 3.0s | 十亿核爆 |
| 8:41 | mit.ally.protraction | 3.0s | 陨石流 |
| 8:48 | mit.ally.excogitation | 3.0s | 核爆吐息 |
| 9:26 | mit.party.sacred_soil | 3.0s | 大地摇动 |
| 9:33 | mit.party.fey_illumination | 3.0s | 十亿核爆 |
| 9:46 | mit.ally.excogitation | 3.0s | 夷为平地 |
| 9:53 | mit.ally.protraction | 3.0s | 核爆吐息 |
| 10:33 | mit.party.sacred_soil | 3.0s | 百万核爆 |
| 10:39 | mit.ally.excogitation | 3.0s | 百万核爆 |
| 11:05 | mit.party.sacred_soil | 3.0s | 热离子光束 |
| 11:38 | mit.ally.protraction | 3.0s | 死刑 |
| 11:45 | mit.party.fey_illumination | 3.0s | 百万核爆 |
| 11:54 | mit.ally.excogitation | 3.0s | 凶鸟尖喙 |
| 12:41 | mit.ally.excogitation | 3.0s | Attack |
| 13:04 | mit.party.sacred_soil | 3.0s | 万亿核爆 |
| 13:20 | mit.ally.protraction | 3.0s | Attack |
| 13:49 | mit.party.fey_illumination | 3.0s | 无尽顿悟 |
| 13:57 | mit.ally.excogitation | 3.0s | 死亡轮回 |
| 14:29 | mit.ally.protraction | 3.0s | 死亡轮回 |
| 14:44 | mit.party.sacred_soil | 3.0s | 无尽顿悟 |
| 14:53 | mit.ally.excogitation | 3.0s | Attack |
| 15:32 | mit.ally.protraction | 3.0s | 死亡轮回 |
| 15:42 | mit.ally.excogitation | 3.0s | Attack |
| 16:07 | mit.party.sacred_soil | 3.0s | 无尽顿悟 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:05–14:20、16:05–16:20

职业攻略：[guides/ai.sch.md](../guides/ai.sch.md)

## 武士（ai.sam）

- 减伤条目 52，爆发窗口 19

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.self.tengentsu | 0.0s | Attack |
| 0:20 | mit.self.tengentsu | 2.0s | 死刑 |
| 0:36 | mit.self.tengentsu | 2.0s | Attack |
| 0:55 | mit.self.tengentsu | 2.0s | 死刑 |
| 1:12 | mit.self.tengentsu | 2.0s | Attack |
| 1:28 | mit.self.tengentsu | 2.0s | Attack |
| 1:41 | mit.party.feint | 3.0s | 死刑 |
| 1:48 | mit.self.tengentsu | 2.0s | 垂直下落 |
| 2:04 | mit.self.tengentsu | 2.0s | 垂直下落 |
| 2:35 | mit.self.tengentsu | 2.0s | 月华冲 |
| 2:52 | mit.self.tengentsu | 2.0s | Attack |
| 3:09 | mit.self.tengentsu | 2.0s | Attack |
| 3:14 | mit.party.feint | 3.0s | 巴哈姆特之爪 |
| 3:25 | mit.self.tengentsu | 2.0s | Attack |
| 3:49 | mit.self.tengentsu | 2.0s | Attack |
| 4:07 | mit.self.tengentsu | 2.0s | Attack |
| 4:25 | mit.self.tengentsu | 2.0s | 凶鸟尖喙 |
| 4:53 | mit.self.tengentsu | 2.0s | Attack |
| 5:17 | mit.self.tengentsu | 2.0s | 巴哈姆特之爪 |
| 5:27 | mit.party.feint | 3.0s | 夷为平地 |
| 5:33 | mit.self.tengentsu | 2.0s | Attack |
| 6:07 | mit.self.tengentsu | 2.0s | 夷为平地 |
| 6:38 | mit.self.tengentsu | 2.0s | Attack |
| 6:54 | mit.self.tengentsu | 2.0s | 核爆吐息 |
| 7:26 | mit.self.tengentsu | 2.0s | 风暴之翼 |
| 7:46 | mit.party.feint | 3.0s | 夷为平地 |
| 7:55 | mit.self.tengentsu | 2.0s | 核爆吐息 |
| 8:11 | mit.self.tengentsu | 2.0s | Attack |
| 8:33 | mit.self.tengentsu | 2.0s | Attack |
| 8:48 | mit.self.tengentsu | 2.0s | 核爆吐息 |
| 9:11 | mit.self.tengentsu | 2.0s | Attack |
| 9:33 | mit.self.tengentsu | 2.0s | Attack |
| 9:46 | mit.party.feint | 3.0s | 夷为平地 |
| 9:53 | mit.self.tengentsu | 2.0s | 核爆吐息 |
| 10:39 | mit.self.tengentsu | 2.0s | 百万核爆 |
| 11:05 | mit.self.tengentsu | 2.0s | 垂直下落 |
| 11:23 | mit.self.tengentsu | 2.0s | Attack |
| 11:38 | mit.self.tengentsu | 2.0s | 死刑 |
| 11:54 | mit.party.feint | 3.0s | 凶鸟尖喙 |
| 11:54 | mit.self.tengentsu | 2.0s | Attack |
| 12:11 | mit.self.tengentsu | 2.0s | Attack |
| 12:32 | mit.self.tengentsu | 2.0s | Attack |
| 13:20 | mit.self.tengentsu | 2.0s | Attack |
| 13:41 | mit.self.tengentsu | 2.0s | Attack |
| 14:06 | mit.self.tengentsu | 2.0s | Attack |
| 14:29 | mit.self.tengentsu | 2.0s | 死亡轮回 |
| 14:53 | mit.self.tengentsu | 2.0s | Attack |
| 15:09 | mit.self.tengentsu | 2.0s | Attack |
| 15:24 | mit.self.tengentsu | 2.0s | Attack |
| 15:28 | mit.party.feint | 3.0s | Attack |
| 15:42 | mit.self.tengentsu | 2.0s | Attack |
| 15:58 | mit.self.tengentsu | 2.0s | Attack |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:32–13:47、14:32–14:47、15:32–15:47、16:32–16:47、17:32–17:39

职业攻略：[guides/ai.sam.md](../guides/ai.sam.md)

## 诗人（ai.bard）

- 减伤条目 15，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.party.troubadour | 3.0s | 无尽顿悟 |
| 0:16 | mit.party.natures_minne | 3.0s | 火球 |
| 1:36 | mit.party.troubadour | 3.0s | 火球 |
| 2:24 | mit.party.natures_minne | 3.0s | 天崩地裂 |
| 3:24 | mit.party.troubadour | 3.0s | 热离子光束 |
| 5:14 | mit.party.troubadour | 3.0s | 灵灾之焰 |
| 5:23 | mit.party.natures_minne | 3.0s | 核爆吐息 |
| 7:29 | mit.party.troubadour | 3.0s | 十亿核爆 |
| 8:19 | mit.party.natures_minne | 3.0s | 天崩地裂 |
| 9:26 | mit.party.troubadour | 3.0s | 大地摇动 |
| 10:33 | mit.party.natures_minne | 3.0s | 百万核爆 |
| 11:45 | mit.party.troubadour | 3.0s | 百万核爆 |
| 13:04 | mit.party.natures_minne | 3.0s | 万亿核爆 |
| 13:49 | mit.party.troubadour | 3.0s | 无尽顿悟 |
| 16:07 | mit.party.troubadour | 3.0s | 无尽顿悟 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:25、12:05–12:25、14:05–14:25、16:05–16:25

职业攻略：[guides/ai.bard.md](../guides/ai.bard.md)

## 机工士（ai.mch）

- 减伤条目 17，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.party.tactician | 3.0s | 无尽顿悟 |
| 0:11 | mit.party.dismantle | 3.0s | 死亡轮回 |
| 1:36 | mit.party.tactician | 3.0s | 火球 |
| 2:35 | mit.party.dismantle | 3.0s | 月华冲 |
| 3:24 | mit.party.tactician | 3.0s | 热离子光束 |
| 5:14 | mit.party.tactician | 3.0s | 灵灾之焰 |
| 5:27 | mit.party.dismantle | 3.0s | 夷为平地 |
| 7:29 | mit.party.tactician | 3.0s | 十亿核爆 |
| 7:46 | mit.party.dismantle | 3.0s | 夷为平地 |
| 9:26 | mit.party.tactician | 3.0s | 大地摇动 |
| 9:46 | mit.party.dismantle | 3.0s | 夷为平地 |
| 11:45 | mit.party.tactician | 3.0s | 百万核爆 |
| 11:54 | mit.party.dismantle | 3.0s | 凶鸟尖喙 |
| 13:49 | mit.party.tactician | 3.0s | 无尽顿悟 |
| 13:57 | mit.party.dismantle | 3.0s | 死亡轮回 |
| 15:58 | mit.party.dismantle | 3.0s | Attack |
| 16:07 | mit.party.tactician | 3.0s | 无尽顿悟 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:05–14:20、16:05–16:20

职业攻略：[guides/ai.mch.md](../guides/ai.mch.md)

## 黑魔法师（ai.blm）

- 减伤条目 16，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.party.addle | 3.0s | 无尽顿悟 |
| 0:11 | mit.self.manaward | 3.0s | 死亡轮回 |
| 1:36 | mit.party.addle | 3.0s | 火球 |
| 2:35 | mit.self.manaward | 3.0s | 月华冲 |
| 3:24 | mit.party.addle | 3.0s | 热离子光束 |
| 5:14 | mit.party.addle | 3.0s | 灵灾之焰 |
| 5:27 | mit.self.manaward | 3.0s | 夷为平地 |
| 7:29 | mit.party.addle | 3.0s | 十亿核爆 |
| 7:46 | mit.self.manaward | 3.0s | 夷为平地 |
| 9:46 | mit.self.manaward | 3.0s | 夷为平地 |
| 11:45 | mit.party.addle | 3.0s | 百万核爆 |
| 11:54 | mit.self.manaward | 3.0s | 凶鸟尖喙 |
| 13:49 | mit.party.addle | 3.0s | 无尽顿悟 |
| 13:57 | mit.self.manaward | 3.0s | 死亡轮回 |
| 15:58 | mit.self.manaward | 3.0s | Attack |
| 16:07 | mit.party.addle | 3.0s | 无尽顿悟 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:25、12:05–12:25、14:05–14:25、16:05–16:25

职业攻略：[guides/ai.blm.md](../guides/ai.blm.md)