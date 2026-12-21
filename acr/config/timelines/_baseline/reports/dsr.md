# 幻想龙诗绝境战（DSR）动态阶段与 v2 蒸馏报告

当前基准：[副本轴](../encounters/ultimate/dsr.encounter.json) · [dsr 规格](../../tools/specs/ultimate/dsr.phases.json) · [样本与判据](../../tools/specs/ultimate/dsr.replay.json) · [复跑步骤](../../tools/README.md)

## 重构前后对比（v1 基准 → v2 4 信号玩家响应蒸馏）

| 指标 | 重构前（v1） | 重构后（v2） | 说明 |
|---|---:|---:|---|
| 阶段数 | 9 | 9 | `p1`–`p4`、`p4-end`、`p5`、`p5-end`、`p6`、`p7`（含 8 段 `untargetable` 停手窗） |
| 保留事件数 | 723（21 可跳过） | 188（10 可跳过） | 比 v1 精简 74.0%，保留入段、核心机制与狂暴读条 |
| 同步点数 | 59 | 60 | P1 圣杖补充坚定信仰起手同步点 |
| `unknown_*` 未命名技能 | 32 | 0 | 4 信号蒸馏自动剔除全部未命名/无承伤读条 |
| 击退分类 | 0 条 `Knockback` | 1 条 `Knockback` | `p1` `25308 坚定信仰` 在 141.208 秒开始读条，145.173 秒命中。两条 `25577 神圣彗星` 归为 `Mechanic` |
| 换坦标记（`"tank-swap"`） | 未区分 | 51 处真换坦死刑 | 严格限定 `MedianPlayerHitCount <= 2` 与 `TankHitOrDebuffRate` |
| 实体 `targets[]` | 空（缺实体映射） | `[{ id: "boss", dataId: 12612, name: "尼德霍格" }]` | v2 分析补齐主目标 `12612` 实体映射 |
| `unresolved` 未决项 | 38（37 时序 + 1 缺实体） | 14（均为 `unconverged-timing`） | 消除缺实体未决项，时序未决项减少 62.2% |
| L1/L2 校验 | 通过 | 通过（0 Error, 0 Warning） | `ScheduleHash = 7b52839d016d651f` |
| 历史日志全量回放 | 36/36 + 216/216 | 圣杖修正前 36/36 + 216/216（252/252 PASS） | `replay-baselines.py dsr` 全路径通过（`tolerance=500ms`） |

## 事件构成与 4 信号蒸馏摘要

- **样本来源**：9 场 `training` 用于合成、15 场 `holdout` 检查、12 场 `confirmation` 复核（均为含玩家防御/减伤/挑衅退避/防击退施法流的 v2 缓存）。
- **事件分布（共 188 条，10 条 `skippable`）**：`TankBuster` 122（含 51 处 `"tank-swap"`）、`Raidwide` 33、`MultiHit` 14、`Knockback` 1（`p1` `25308 坚定信仰`）、`Mechanic` 18（`p1` `25555 苍穹之阵：雷枪`、`25569 苍穹之阵：圣杖`、`25577 神圣彗星` ×2；`p2` `26381 堕天龙炎冲`、`29750 绝命怒嚎`；`p4` `25314 战女神之枪`；`p5` `27526 圣徒洗礼`、`27529 至天之阵：风枪`、`27538 至天之阵：死刻`、`27528 以太爆发`；`p6` `27960 冰结环` ×2、`27937 绝命怒嚎`；`p7` `28059 百京核爆剑` ×3、`28206 无尽顿悟剑`）。
- **分段分布**：`p1` 22 条（11 同步点、2 停手窗）、`p2` 17 条（4 同步点）、`p3` 11 条（6 同步点、1 停手窗）、`p4` 9 条（3 同步点、1 停手窗）、`p4-end` 0 条（1 同步点、1 停手窗）、`p5` 21 条（9 同步点、2 停手窗）、`p5-end` 2 条（1 同步点、1 停手窗）、`p6` 33 条（17 同步点、3 停手窗）、`p7` 73 条（8 同步点）。

## 圣杖陨石与二塔

攻略中的 P2 骑神对应检查点后副本轴的 `p1`。事件时刻取自原始阶段记录（`09b88c4f` 的 `p1_ev_96_25308`）。`25577` 是连续落下的神圣彗星，`25308` 才是格里诺施放的坚定信仰。重新合成时应核对这个区别，避免按玩家在陨石期间使用防击退的记录给彗星加上击退标签。后续 `p5` 的同名读条独立处理。

21 个职业的 `P01_P1.cs` 从坚定信仰的开始时刻起检查 6.5 秒，期间要求格里诺（`DataId = 12602`）正在读条。玩家到骑士的三维距离减去骑士判定圈半径达到 4 码才按外场处理。缺少位置、半径或剩余读条时间时不触发。内场保留击退以便进塔。

防击退命令仅在读条剩余超过 650 毫秒且进入职业提前窗时派发一次。暗黑骑士的上限为 1.5 秒，黑魔法师和骑士为 3 秒，学者为 3.5 秒，其余职业为 2.5 秒。框架自动防击退另受其自身开关和预测提前窗控制，圣杖期间同样复核读条与站位。

## 动态阶段回放与备用锚点

按检查点后开战计时。龙眼和双龙以真实施法定位，不以单眼或单龙低血量跳过另一目标。沙里贝尔退场最后一次血量可能滞后近 1 秒（检查集 13.08%），以 20% 配合不可选中边沿排除满血短暂消失。 每场按实测边界切段，备用读条按相对时距中位数校时。退场阈值是同一实例不可选中时的血量保护，不是单独的转场条件。

### dsr · 合成 9 / 检查 15 / 确认 12

旧轴在 9 条合成日志上最后均处于 `p1`。以下是圣杖修正前的历史回放结果，正常路径通过 36/36，逐一漏读通过 216/216。下表为正常路径相对本段开战的入段范围，恢复等待按漏读路径实测，时钟误差为恢复瞬间最大绝对值。

| 节点 | 入段范围（秒） | 主读条或退场演员 | 备用读条 | 备用等待（秒） | 时钟误差（毫秒） |
|---|---:|---|---|---:|---:|
| p2 | 192.690–218.595 | 26381 | 26385 | 18.872–18.932 | 38 |
| p3 | 309.325–342.582 | 25584 | 25585 | 5.283–5.324 | 22 |
| p4 | 386.585–423.248 | 25314 | 25316 | 0.531–0.545 | 10 |
| p4-end | 424.667–461.319 | 退场 12603 | — | — | — |
| p5 | 451.530–488.988 | 27526 | 27527 | 7.111–7.179 | 51 |
| p5-end | 603.757–663.615 | 退场 12611 | — | — | — |
| p6 | 625.586–685.442 | 27960 | 27969 | 17.376–17.462 | 45 |
| p7 | 838.888–909.847 | 28059 | 29453 | 21.171–21.239 | 39 |

回放检查阶段顺序、入段时刻和阶段时钟，不验证每次伤害、读条可见性或真机帧。备用锚点出现前存在等待，错过的动作不应补发。

## 历史静态轴与职业草稿（已失效，勿部署）

- 版本：6.1　区域 59　副本 ID 968
- 时长：18:41　事件：579
- 以下旧表仅供对照，不对应当前副本哈希；职业轴需要重新生成和验证。

| 段 | 时间 | 机制 | 读条 | 威胁 |
|---|---|---|---|---|
| p1 | 0:04 | 攻击 | 0ms | Medium |
| p1 | 0:09 | 阿斯卡隆之仁·隐秘 | 2988ms | Low |
| p1 | 0:12 | 阿斯卡隆之仁·隐秘 | 1471ms | Low |
| p1 | 0:13 | 阿斯卡隆之仁·隐秘 | 1500ms | Low |
| p1 | 0:15 | 阿斯卡隆之威 | 0ms | High |
| p1 | 0:17 | 阿斯卡隆之威 | 0ms | Low |
| p1 | 0:18 | 阿斯卡隆之威 | 0ms | Low |
| p1 | 0:22 | unknown_63c4 | 0ms | Low |
| p1 | 0:23 | 圆桌骑士 | 0ms | Low |
| p1 | 0:26 | 苍穹之阵：雷枪 | 3965ms | Low |
| p1 | 0:37 | 百雷 | 5697ms | Low |
| p1 | 0:37 | 螺旋刺 | 6000ms | Low |
| p1 | 0:37 | 沉重冲击 | 5964ms | Low |
| p1 | 0:43 | 螺旋刺 | 6000ms | Low |
| p1 | 0:43 | 百雷 | 0ms | High |
| p1 | 0:45 | 沉重冲击 | 0ms | Low |
| p1 | 0:45 | 阿斯卡隆之仁·隐秘 | 2976ms | Low |
| p1 | 0:47 | 沉重冲击 | 0ms | Low |
| p1 | 0:48 | 阿斯卡隆之仁·隐秘 | 1467ms | Low |
| p1 | 0:48 | 沉重冲击 | 0ms | Low |
| p1 | 0:49 | 阿斯卡隆之仁·隐秘 | 1500ms | Low |
| p1 | 0:50 | 空间破碎 | 9000ms | Low |
| p1 | 0:50 | unknown_63c4 | 0ms | Low |
| p1 | 0:50 | 沉重冲击 | 0ms | Low |
| p1 | 0:52 | 信仰 | 10998ms | Low |
| p1 | 0:53 | 邪龙魔炎 | 4675ms | Low |
| p1 | 0:59 | 空间破碎 | 9000ms | Low |
| p1 | 0:59 | 穿天 | 0ms | Lethal |
| p1 | 0:59 | 圣盾猛击 | 0ms | Medium |
| p1 | 0:59 | 邪龙魔炎 | 0ms | Lethal |
| p1 | 1:00 | 圣盾猛击 | 0ms | Low |
| p1 | 1:01 | 圣光剑舞 | 0ms | Low |
| p1 | 1:02 | 圣光剑舞 | 0ms | Low |
| p1 | 1:02 | unknown_63c4 | 0ms | Low |
| p1 | 1:03 | 信仰 | 11000ms | Low |
| p1 | 1:03 | 圣光剑舞 | 0ms | Low |
| p1 | 1:04 | 圣光剑舞 | 0ms | Low |
| p1 | 1:05 | 古代爆震 | 5976ms | Lethal |
| p1 | 1:15 | 攻击 | 0ms | Medium |
| p1 | 1:17 | 天踵 | 3967ms | Lethal |
| p1 | 1:24 | 阿斯卡隆之威 | 0ms | High |
| p1 | 1:25 | 阿斯卡隆之威 | 0ms | Low |
| p1 | 1:27 | 阿斯卡隆之威 | 0ms | Low |
| p1 | 1:30 | unknown_63c4 | 0ms | Low |
| p1 | 1:31 | 圆桌骑士 | 0ms | Low |
| p1 | 1:34 | 苍穹之阵：圣杖 | 3968ms | Low |
| p1 | 1:47 | 龙眼之邪 | 3973ms | Low |
| p1 | 1:52 | 神圣裂斩 | 0ms | High |
| p1 | 1:52 | 光芒剑 | 0ms | Low |
| p1 | 1:52 | 龙眼之邪 | 0ms | Low |
| p1 | 1:52 | 邪龙目光 | 0ms | Low |
| p1 | 1:53 | 明光散裂 | 1000ms | Low |
| p1 | 1:54 | 光芒剑 | 0ms | Low |
| p1 | 1:54 | 神圣裂斩 | 0ms | High |
| p1 | 1:54 | 明光散裂 | 1000ms | Low |
| p1 | 1:55 | 明光散裂 | 1000ms | Low |
| p1 | 1:55 | 光芒剑 | 0ms | Low |
| p1 | 1:55 | 神圣裂斩 | 0ms | Low |
| p1 | 1:56 | 明光散裂 | 1000ms | Low |
| p1 | 1:57 | 明光散裂 | 1000ms | Low |
| p1 | 1:57 | 神圣裂斩 | 0ms | Low |
| p1 | 1:58 | 明光散裂 | 1000ms | Low |
| p1 | 1:58 | unknown_63c4 | 0ms | Low |
| p1 | 2:02 | 信仰 | 11989ms | Low |
| p1 | 2:02 | 神圣彗星 | 11991ms | Low |
| p1 | 2:02 | 苍穹火刑 | 7495ms | Low |
| p1 | 2:02 | 严冬风暴 | 6961ms | Low |
| p1 | 2:04 | 信仰 | 12000ms | Low |
| p1 | 2:10 | 苍穹火刑 | 7500ms | Low |
| p1 | 2:10 | 严冬风暴 | 0ms | Medium |
| p1 | 2:13 | 信仰 | 12000ms | Low |
| p1 | 2:14 | 信仰 | 12000ms | Low |
| p1 | 2:16 | 神圣彗星 | 0ms | Low |
| p1 | 2:17 | 信仰 | 10966ms | Low |
| p1 | 2:17 | 神圣彗星 | 0ms | Low |
| p1 | 2:19 | 神圣彗星 | 0ms | Low |
| p1 | 2:20 | 神圣彗星 | 0ms | Low |
| p1 | 2:21 | 坚定信仰 | 3965ms | Low |
| p1 | 2:21 | 神圣彗星 | 0ms | Low |
| p1 | 2:23 | 神圣彗星 | 0ms | Low |
| p1 | 2:24 | 神圣彗星 | 0ms | Low |
| p1 | 2:28 | 信仰 | 11000ms | Low |
| p1 | 2:32 | unknown_63bc | 0ms | Low |
| p1 | 2:37 | 万物终结 | 0ms | Low |
| p1 | 2:46 | 万物终结 | 0ms | Lethal |
| p1 | 2:51 | unknown_63bf | 0ms | Low |
| p1 | 3:03 | 灭绝之诗 | 0ms | Low |
| p1 | 3:05 | 灭绝之诗 | 0ms | Lethal |
| p1 | 3:10 | 攻击 | 0ms | Medium |
| p1 | 3:13 | 攻击 | 0ms | Medium |
| p1 | 3:18 | 堕天龙炎冲 | 4992ms | Low |
| p1 | 3:33 | 黑暗高跳 | 0ms | Medium |
| p1 | 3:33 | 黑暗破碎冲 | 0ms | Medium |
| p1 | 3:33 | 黑暗回避跳跃 | 0ms | Low |
| p1 | 3:33 | 暴君之瞳 | 0ms | Lethal |
| p1 | 3:36 | 牙尾连旋 | 7574ms | Low |
| p1 | 3:37 | 黑暗龙炎冲 | 2495ms | Low |
| p1 | 3:39 | 邪尾大回旋 | 0ms | Low |
| p1 | 3:40 | 黑暗龙炎冲 | 2500ms | Low |
| p1 | 3:40 | 锐牙大回旋 | 0ms | Low |
| p1 | 3:42 | 武神枪 | 4461ms | Low |
| p1 | 3:43 | 黑暗破碎冲 | 0ms | Medium |
| p1 | 3:43 | 黑暗回避跳跃 | 0ms | Medium |
| p1 | 3:47 | 武神枪 | 4500ms | Low |
| p1 | 3:47 | 黑暗龙炎冲 | 2500ms | Low |
| p1 | 3:50 | 黑暗龙炎冲 | 2407ms | Low |
| p1 | 3:51 | 黑暗高跳 | 0ms | Medium |
| p1 | 3:52 | 武神枪 | 4500ms | Low |
| p1 | 3:54 | 黑暗高跳 | 0ms | Low |
| p1 | 3:55 | 暴君之瞳 | 0ms | Lethal |
| p1 | 3:57 | 武神枪 | 4411ms | Low |
| p1 | 3:58 | 黑暗龙炎冲 | 2500ms | Low |
| p1 | 4:01 | 黑暗龙炎冲 | 2500ms | Low |
| p1 | 4:01 | 邪尾大回旋 | 0ms | Low |
| p1 | 4:01 | 锐牙大回旋 | 0ms | Low |
| p1 | 4:03 | 武神枪 | 4500ms | Low |
| p1 | 4:05 | 攻击 | 0ms | Medium |
| p1 | 4:08 | 武神枪 | 4500ms | Low |
| p1 | 4:10 | 腾龙枪 | 3480ms | Low |
| p1 | 4:15 | 黑暗龙炎冲 | 4989ms | Low |
| p1 | 4:21 | 武神枪 | 4500ms | Low |
| p1 | 4:27 | 追魂炮 | 0ms | Lethal |
| p1 | 4:27 | 武神枪 | 4500ms | Low |
| p1 | 4:32 | 攻击 | 0ms | Low |
| p1 | 4:35 | 攻击 | 0ms | Low |
| p1 | 4:38 | 攻击 | 0ms | Medium |
| p1 | 4:41 | 攻击 | 0ms | Low |
| p1 | 4:48 | 腾龙枪 | 3474ms | Low |
| p1 | 4:53 | 绝命怒嚎 | 11000ms | Low |
| p1 | 5:11 | unknown_717a | 0ms | Low |
| p1 | 5:14 | 盟友的思念 | 0ms | Low |
| p1 | 5:14 | 巫女的思念 | 0ms | Low |
| p1 | 5:17 | unknown_63f0 | 1960ms | Low |
| p1 | 5:18 | 攻击 | 0ms | Medium |
| p1 | 5:19 | Combined DoTs | 0ms | Low |
| p1 | 5:21 | 苦闷怒嚎 | 0ms | High |
| p1 | 5:22 | 攻击 | 0ms | Low |
| p1 | 5:23 | unknown_63f1 | 1963ms | Low |
| p1 | 5:23 | Bleeding | 0ms | Low |
| p1 | 5:27 | unknown_63f2 | 0ms | Low |
| p1 | 5:27 | 邪龙爪牙 | 3000ms | Low |
| p1 | 5:30 | 邪龙爪牙 | 3000ms | Low |
| p1 | 5:30 | unknown_63f0 | 1958ms | Low |
| p1 | 5:34 | 攻击 | 0ms | Low |
| p1 | 5:35 | unknown_63f1 | 1965ms | Low |
| p1 | 5:37 | 攻击 | 0ms | Low |
| p1 | 5:38 | 核爆灾祸 | 0ms | High |
| p1 | 5:40 | unknown_63f0 | 1961ms | Low |
| p1 | 5:40 | 攻击 | 0ms | Low |
| p1 | 5:43 | 攻击 | 0ms | Low |
| p1 | 5:44 | 耀星 | 0ms | Lethal |
| p1 | 5:45 | unknown_63f1 | 1961ms | Low |
| p1 | 5:47 | 攻击 | 0ms | Low |
| p1 | 5:51 | unknown_63f2 | 0ms | Low |
| p1 | 5:53 | 幻象冲 | 3000ms | Low |
| p1 | 5:54 | unknown_63f0 | 1957ms | Low |
| p1 | 5:56 | 幻象冲 | 3000ms | Low |
| p1 | 5:57 | 幻象冲 | 0ms | High |
| p1 | 5:59 | unknown_63f1 | 1960ms | Low |
| p1 | 6:00 | 攻击 | 0ms | Low |
| p1 | 6:02 | 幻象冲 | 0ms | High |
| p1 | 6:03 | 攻击 | 0ms | Low |
| p1 | 6:04 | unknown_63f0 | 1957ms | Low |
| p1 | 6:06 | 攻击 | 0ms | Low |
| p1 | 6:07 | 幻象冲 | 0ms | High |
| p1 | 6:09 | unknown_63f1 | 1960ms | Low |
| p1 | 6:10 | 攻击 | 0ms | Low |
| p1 | 6:12 | 幻象冲 | 0ms | Low |
| p1 | 6:15 | unknown_63f2 | 0ms | Low |
| p1 | 6:19 | 愤怒波动 | 6000ms | Low |
| p1 | 6:26 | unknown_63f0 | 1957ms | Low |
| p1 | 6:45 | 战女神之枪 | 9981ms | Low |
| p1 | 6:45 | 空间牢狱 | 0ms | Medium |
| p1 | 6:45 | 苍穹光翼 | 0ms | Low |
| p1 | 6:46 | 纯洁心灵 | 35500ms | Low |
| p1 | 6:47 | 空间牢狱 | 0ms | Low |
| p1 | 6:48 | 空间牢狱 | 0ms | Low |
| p1 | 6:49 | 空间牢狱 | 0ms | Low |
| p1 | 6:50 | 空间牢狱 | 0ms | Low |
| p1 | 6:51 | 空间牢狱 | 0ms | Low |
| p1 | 6:52 | 空间牢狱 | 0ms | Low |
| p1 | 6:53 | 空间牢狱 | 0ms | Low |
| p1 | 6:54 | 空间牢狱 | 0ms | Low |
| p1 | 6:55 | 空间牢狱 | 0ms | Low |
| p1 | 6:56 | 空间牢狱 | 0ms | Low |
| p1 | 6:57 | 空间牢狱 | 0ms | Low |
| p1 | 6:57 | 冲击波 | 0ms | High |
| p1 | 6:58 | 空间牢狱 | 0ms | Low |
| p1 | 6:58 | 冲击波 | 0ms | Low |
| p1 | 6:59 | 空间牢狱 | 0ms | Low |
| p1 | 6:59 | 冲击波 | 0ms | Low |
| p1 | 7:00 | 空间牢狱 | 0ms | Low |
| p1 | 7:00 | 冲击波 | 0ms | Medium |
| p1 | 7:01 | 空间牢狱 | 0ms | Low |
| p1 | 7:01 | 光翼闪 | 0ms | High |
| p1 | 7:01 | 冲击波 | 0ms | Low |
| p1 | 7:02 | 空间牢狱 | 0ms | Low |
| p1 | 7:02 | 冲击波 | 0ms | Low |
| p1 | 7:03 | 空间牢狱 | 0ms | Low |
| p1 | 7:03 | 冲击波 | 0ms | Low |
| p1 | 7:04 | 空间牢狱 | 0ms | Low |
| p1 | 7:04 | 冲击波 | 0ms | Low |
| p1 | 7:05 | 空间牢狱 | 0ms | Low |
| p1 | 7:05 | 冲击波 | 0ms | Low |
| p1 | 7:06 | 空间牢狱 | 0ms | Low |
| p1 | 7:06 | 光翼闪 | 0ms | High |
| p1 | 7:06 | 苍穹刻印 | 2496ms | Low |
| p1 | 7:06 | 冲击波 | 0ms | Low |
| p1 | 7:07 | 空间牢狱 | 0ms | Low |
| p1 | 7:08 | 冲击波 | 0ms | Low |
| p1 | 7:08 | 空间牢狱 | 0ms | Low |
| p1 | 7:09 | 冲击波 | 0ms | Low |
| p1 | 7:09 | 空间牢狱 | 0ms | Low |
| p1 | 7:09 | 苍穹刻印 | 2500ms | Low |
| p1 | 7:10 | 冲击波 | 0ms | Low |
| p1 | 7:10 | 空间牢狱 | 0ms | Low |
| p1 | 7:11 | 空间牢狱 | 0ms | Low |
| p1 | 7:11 | 冲击波 | 0ms | Low |
| p1 | 7:11 | 光翼闪 | 0ms | Low |
| p1 | 7:11 | 苍穹刻印 | 2496ms | Low |
| p1 | 7:12 | 空间牢狱 | 0ms | Low |
| p1 | 7:12 | 冲击波 | 0ms | Low |
| p1 | 7:13 | 空间牢狱 | 0ms | Low |
| p1 | 7:13 | 冲击波 | 0ms | Low |
| p1 | 7:14 | 空间牢狱 | 0ms | Low |
| p1 | 7:14 | 苍穹刻印 | 2500ms | Low |
| p1 | 7:14 | 冲击波 | 0ms | Low |
| p1 | 7:15 | 空间牢狱 | 0ms | Low |
| p1 | 7:15 | 冲击波 | 0ms | Low |
| p1 | 7:16 | 空间牢狱 | 0ms | Low |
| p1 | 7:16 | 光翼闪 | 0ms | Low |
| p1 | 7:16 | 冲击波 | 0ms | Low |
| p1 | 7:16 | 苍穹刻印 | 2494ms | Low |
| p1 | 7:17 | 空间牢狱 | 0ms | Low |
| p1 | 7:17 | 冲击波 | 0ms | Low |
| p1 | 7:18 | 空间牢狱 | 0ms | Low |
| p1 | 7:18 | 冲击波 | 0ms | Low |
| p1 | 7:19 | 苍穹刻印 | 2500ms | Low |
| p1 | 7:19 | 冲击波 | 0ms | Low |
| p1 | 7:20 | 冲击波 | 0ms | Low |
| p1 | 7:21 | 纯洁心灵 | 35500ms | Lethal |
| p1 | 7:21 | 冲击波 | 0ms | Low |
| p1 | 7:22 | 苍穹刻印 | 2497ms | Low |
| p1 | 7:23 | 冲击波 | 0ms | Low |
| p1 | 7:24 | 冲击波 | 0ms | Low |
| p1 | 7:24 | 苍穹刻印 | 2500ms | Low |
| p1 | 7:25 | 冲击波 | 0ms | Low |
| p1 | 7:26 | 贯穿 | 11000ms | Low |
| p1 | 7:35 | unknown_6317 | 0ms | Low |
| p1 | 7:50 | 圣徒洗礼 | 3963ms | Low |
| p1 | 7:57 | 龙眼之光 | 2987ms | Low |
| p1 | 8:05 | 攻击 | 0ms | Medium |
| p1 | 8:11 | unknown_63c4 | 0ms | Low |
| p1 | 8:12 | 圆桌骑士 | 0ms | Low |
| p1 | 8:15 | 至天之阵：风枪 | 3968ms | Low |
| p1 | 8:25 | 旋风冲 | 5978ms | Low |
| p1 | 8:28 | 雷光链 | 0ms | Low |
| p1 | 8:31 | 螺旋枪 | 0ms | Lethal |
| p1 | 8:31 | 穿天 | 0ms | Medium |
| p1 | 8:33 | 阿斯卡隆之仁·揭示 | 3258ms | Low |
| p1 | 8:37 | 阿斯卡隆之仁·揭示 | 0ms | Medium |
| p1 | 8:37 | 圣坛核爆 | 4000ms | Low |
| p1 | 8:37 | 苍天火液 | 0ms | Medium |
| p1 | 8:38 | 漆黑俯冲 | 5971ms | Low |
| p1 | 8:38 | 洁白俯冲 | 5971ms | Low |
| p1 | 8:38 | 苍天火液 | 0ms | Low |
| p1 | 8:39 | 圣坛核爆 | 4000ms | Low |
| p1 | 8:39 | 无维空间 | 4993ms | Low |
| p1 | 8:40 | 苍天火液 | 0ms | Low |
| p1 | 8:40 | 圣坛核爆 | 936ms | Low |
| p1 | 8:41 | 苍天火液 | 0ms | Low |
| p1 | 8:42 | 圣坛核爆 | 937ms | Low |
| p1 | 8:42 | 苍天火液 | 0ms | Low |
| p1 | 8:44 | 圣坛核爆 | 4000ms | Low |
| p1 | 8:44 | 雷光链 | 0ms | Low |
| p1 | 8:45 | 雷光链 | 0ms | Low |
| p1 | 8:45 | 古代爆震 | 5972ms | Lethal |
| p1 | 8:46 | 圣坛核爆 | 4000ms | Low |
| p1 | 8:56 | 攻击 | 0ms | Medium |
| p1 | 8:58 | 天踵 | 3962ms | Lethal |
| p1 | 9:05 | 阿斯卡隆之威 | 0ms | Lethal |
| p1 | 9:07 | 阿斯卡隆之威 | 0ms | Low |
| p1 | 9:08 | 阿斯卡隆之威 | 0ms | Low |
| p1 | 9:12 | unknown_63c4 | 0ms | Low |
| p1 | 9:13 | 圆桌骑士 | 0ms | Low |
| p1 | 9:16 | 至天之阵：死刻 | 3969ms | Low |
| p1 | 9:27 | 死亡风暴 | 0ms | Low |
| p1 | 9:30 | 沉重冲击 | 5976ms | Low |
| p1 | 9:32 | 百雷 | 5663ms | Low |
| p1 | 9:32 | 旋风冲 | 5975ms | Low |
| p1 | 9:32 | 漆黑俯冲 | 5975ms | Low |
| p1 | 9:32 | 战女神之枪 | 5975ms | Low |
| p1 | 9:32 | 救世之翼 | 5261ms | Low |
| p1 | 9:38 | 沉重冲击 | 0ms | Low |
| p1 | 9:38 | 救世之翼 | 10000ms | Low |
| p1 | 9:38 | 百雷 | 0ms | High |
| p1 | 9:39 | 沉重冲击 | 0ms | Low |
| p1 | 9:41 | 沉重冲击 | 0ms | Low |
| p1 | 9:43 | 沉重冲击 | 0ms | Low |
| p1 | 9:46 | 天火 | 6957ms | Low |
| p1 | 9:46 | 龙眼之邪 | 3966ms | Low |
| p1 | 9:47 | 坚定信仰 | 3972ms | Low |
| p1 | 9:47 | 陨石圣星 | 7982ms | Low |
| p1 | 9:48 | 救世之翼 | 10000ms | Low |
| p1 | 9:51 | 龙眼之邪 | 0ms | Low |
| p1 | 9:51 | 邪龙目光 | 0ms | Low |
| p1 | 9:53 | 天火 | 0ms | Lethal |
| p1 | 10:09 | 古代爆震 | 5973ms | Lethal |
| p1 | 10:21 | 攻击 | 0ms | Medium |
| p1 | 10:23 | 天踵 | 4000ms | Low |
| p1 | 10:32 | 阿斯卡隆之威 | 0ms | High |
| p1 | 10:34 | 阿斯卡隆之威 | 0ms | Low |
| p1 | 10:35 | unknown_6667 | 0ms | Low |
| p1 | 10:55 | 冰结 | 1000ms | Low |
| p1 | 10:58 | 冰结 | 980ms | Low |
| p1 | 10:58 | 真龙爪击 | 0ms | Low |
| p1 | 11:01 | 冰结 | 981ms | Low |
| p1 | 11:01 | 真龙爪击 | 0ms | Low |
| p1 | 11:04 | 冰结 | 981ms | Low |
| p1 | 11:04 | 邪龙的吐息 | 6281ms | Low |
| p1 | 11:04 | 冰结环 | 6996ms | Low |
| p1 | 11:05 | 圣龙的吐息 | 6281ms | Low |
| p1 | 11:07 | 冰结 | 980ms | Low |
| p1 | 11:10 | Combined DoTs | 0ms | Low |
| p1 | 11:10 | 冰结 | 979ms | Low |
| p1 | 11:11 | 火焰吐息 | 0ms | Medium |
| p1 | 11:11 | 寒冰吐息 | 0ms | High |
| p1 | 11:13 | 冰结 | 980ms | Low |
| p1 | 11:14 | 真龙爪击 | 0ms | Low |
| p1 | 11:16 | 冰结 | 983ms | Low |
| p1 | 11:17 | 真龙爪击 | 0ms | Low |
| p1 | 11:18 | 灭杀的誓言 | 0ms | Low |
| p1 | 11:19 | 冰结 | 980ms | Low |
| p1 | 11:19 | Mortal Vow | 0ms | Low |
| p1 | 11:22 | 无尽轮回 | 7975ms | Low |
| p1 | 11:22 | 冰结 | 981ms | Low |
| p1 | 11:25 | 冰结 | 981ms | Low |
| p1 | 11:28 | 冰结 | 983ms | Low |
| p1 | 11:30 | 无尽轮回 | 0ms | Lethal |
| p1 | 11:31 | 冰结 | 980ms | Low |
| p1 | 11:34 | 冰结 | 980ms | Low |
| p1 | 11:38 | 冰结 | 981ms | Low |
| p1 | 11:39 | 邪炎俯冲 | 4992ms | Low |
| p1 | 11:41 | 冰结 | 984ms | Low |
| p1 | 11:44 | 冰结 | 982ms | Low |
| p1 | 11:44 | 神圣之羽 | 0ms | Lethal |
| p1 | 11:47 | 冰结 | 979ms | Low |
| p1 | 11:49 | 真龙爪击 | 0ms | Low |
| p1 | 11:49 | 神圣之翼 | 0ms | Low |
| p1 | 11:50 | 冰结 | 981ms | Low |
| p1 | 11:52 | 真龙爪击 | 0ms | Low |
| p1 | 11:52 | 灭杀的誓言 | 0ms | Medium |
| p1 | 11:53 | 冰结 | 981ms | Low |
| p1 | 11:55 | 真龙爪击 | 0ms | Low |
| p1 | 11:56 | 邪念之炎 | 2493ms | Low |
| p1 | 11:56 | 冰结 | 979ms | Low |
| p1 | 11:59 | 冰结 | 978ms | Low |
| p1 | 12:01 | 死亡轮回 | 7971ms | High |
| p1 | 12:02 | 冰结 | 980ms | Low |
| p1 | 12:04 | 圣力俯冲 | 4989ms | Low |
| p1 | 12:05 | 冰结 | 979ms | Low |
| p1 | 12:07 | 烈焰十字爆 | 5000ms | Low |
| p1 | 12:08 | 冰结 | 981ms | Low |
| p1 | 12:09 | 神圣之翼 | 0ms | Low |
| p1 | 12:09 | 烈焰十字爆 | 2989ms | Low |
| p1 | 12:09 | 交错吐息 | 0ms | Lethal |
| p1 | 12:10 | 死亡轮回 | 0ms | High |
| p1 | 12:12 | 冰结 | 982ms | Low |
| p1 | 12:12 | 烈焰十字爆 | 5000ms | Low |
| p1 | 12:12 | 死亡轮回 | 0ms | Low |
| p1 | 12:14 | 死亡轮回 | 0ms | Low |
| p1 | 12:14 | 烈焰十字爆 | 5000ms | Low |
| p1 | 12:15 | 冰结 | 980ms | Low |
| p1 | 12:15 | 真龙爪击 | 0ms | Low |
| p1 | 12:16 | 燃烧之翼 | 6469ms | Low |
| p1 | 12:17 | 烈焰十字爆 | 5000ms | Low |
| p1 | 12:18 | 冰结 | 983ms | Low |
| p1 | 12:18 | 真龙爪击 | 0ms | Low |
| p1 | 12:21 | 冰结 | 983ms | Low |
| p1 | 12:21 | 真龙爪击 | 0ms | Low |
| p1 | 12:22 | 燃烧之翼 | 6500ms | Low |
| p1 | 12:23 | 复仇之炎 | 0ms | Low |
| p1 | 12:23 | 同归于尽之炎 | 0ms | High |
| p1 | 12:24 | 冰结 | 981ms | Low |
| p1 | 12:25 | 真龙爪击 | 0ms | Low |
| p1 | 12:26 | 燃烧之尾 | 6458ms | Low |
| p1 | 12:26 | 灭杀的誓言 | 0ms | Low |
| p1 | 12:27 | 冰结 | 979ms | Low |
| p1 | 12:28 | 真龙爪击 | 0ms | Low |
| p1 | 12:30 | 冰结 | 982ms | Low |
| p1 | 12:31 | 无尽轮回 | 7978ms | Low |
| p1 | 12:33 | 冰结 | 982ms | Low |
| p1 | 12:36 | 冰结 | 982ms | Low |
| p1 | 12:39 | 无尽轮回 | 0ms | Lethal |
| p1 | 12:39 | 冰结 | 981ms | Low |
| p1 | 12:42 | 冰结 | 979ms | Low |
| p1 | 12:45 | 冰结 | 982ms | Low |
| p1 | 12:48 | 冰结 | 978ms | Low |
| p1 | 12:52 | 冰结 | 980ms | Low |
| p1 | 12:52 | 神圣之羽 | 0ms | Lethal |
| p1 | 12:55 | 冰结 | 981ms | Low |
| p1 | 12:56 | 真龙爪击 | 0ms | Low |
| p1 | 12:58 | 冰结 | 979ms | Low |
| p1 | 12:59 | 真龙爪击 | 0ms | Low |
| p1 | 13:01 | 灭杀的誓言 | 0ms | Low |
| p1 | 13:01 | 冰结 | 986ms | Low |
| p1 | 13:02 | 真龙爪击 | 0ms | Low |
| p1 | 13:04 | 冰结 | 980ms | Low |
| p1 | 13:05 | 冰结环 | 7000ms | Low |
| p1 | 13:07 | 冰结 | 983ms | Low |
| p1 | 13:10 | 冰结 | 979ms | Low |
| p1 | 13:12 | 寒冰吐息 | 0ms | Medium |
| p1 | 13:12 | 火焰吐息 | 0ms | Medium |
| p1 | 13:13 | 冰结 | 979ms | Low |
| p1 | 13:15 | 真龙爪击 | 0ms | Low |
| p1 | 13:16 | Deep Freeze | 0ms | Low |
| p1 | 13:16 | 冰结 | 982ms | Low |
| p1 | 13:19 | 邪炎俯冲 | 4995ms | High |
| p1 | 13:19 | 圣力俯冲 | 4995ms | Lethal |
| p1 | 13:19 | 冰结 | 981ms | Low |
| p1 | 13:21 | Burns | 0ms | Low |
| p1 | 13:22 | 冰结 | 983ms | Low |
| p1 | 13:25 | 冰结 | 980ms | Low |
| p1 | 13:26 | Frostbite | 0ms | Low |
| p1 | 13:29 | 冰结 | 981ms | Low |
| p1 | 13:30 | 空降 | 0ms | Low |
| p1 | 13:31 | 空降 | 0ms | High |
| p1 | 13:32 | 冰结 | 982ms | Low |
| p1 | 13:33 | 绝命怒嚎 | 25000ms | Low |
| p1 | 13:35 | 冰结 | 982ms | Low |
| p1 | 13:37 | Combined DoTs | 0ms | Low |
| p1 | 13:38 | 冰结 | 982ms | Low |
| p1 | 13:41 | 冰结 | 979ms | Low |
| p1 | 13:44 | 冰结 | 983ms | Low |
| p1 | 13:45 | 苦闷怒嚎 | 0ms | High |
| p1 | 13:45 | unknown_717a | 0ms | Low |
| p1 | 13:47 | Bleeding | 0ms | Low |
| p1 | 13:47 | 冰结 | 980ms | Low |
| p1 | 13:50 | 冰结 | 982ms | Low |
| p1 | 13:53 | Combined DoTs | 0ms | Low |
| p1 | 13:53 | 冰结 | 984ms | Low |
| p1 | 13:56 | 冰结 | 982ms | Low |
| p1 | 13:59 | 冰结 | 981ms | Low |
| p1 | 14:02 | 冲击波 | 0ms | High |
| p1 | 14:03 | 冰结 | 982ms | Low |
| p1 | 14:03 | Bleeding | 0ms | Low |
| p1 | 14:04 | unknown_63f3 | 0ms | Low |
| p1 | 14:04 | unknown_72b5 | 0ms | Low |
| p1 | 14:04 | unknown_63f4 | 0ms | Low |
| p1 | 14:05 | unknown_63f0 | 1963ms | Low |
| p1 | 14:06 | 冰结 | 985ms | Low |
| p1 | 14:09 | 冰结 | 980ms | Low |
| p1 | 14:12 | 冰结 | 982ms | Low |
| p1 | 14:15 | 冰结 | 980ms | Low |
| p1 | 14:18 | 异史终结 | 0ms | Lethal |
| p1 | 14:18 | 冰结 | 980ms | Low |
| p1 | 14:31 | 百京核爆剑 | 6900ms | Low |
| p1 | 14:38 | 百京核爆剑 | 6900ms | Low |
| p1 | 14:40 | 百京核爆剑 | 0ms | Low |
| p1 | 14:42 | 百京核爆剑 | 0ms | Low |
| p1 | 14:44 | 百京核爆剑 | 0ms | Low |
| p1 | 14:45 | 三剑一体 | 0ms | Low |
| p1 | 14:46 | 百京核爆剑 | 0ms | Low |
| p1 | 14:47 | 三剑一体 | 0ms | High |
| p1 | 14:48 | 百京核爆剑 | 0ms | Low |
| p1 | 14:50 | 三剑一体 | 0ms | Low |
| p1 | 14:51 | 三剑一体 | 0ms | Low |
| p1 | 14:53 | 死亡轮回剑 | 6693ms | High |
| p1 | 14:56 | 阿斯卡隆之冰 | 0ms | Low |
| p1 | 15:01 | 死亡轮回剑 | 0ms | High |
| p1 | 15:02 | 死亡轮回剑 | 0ms | Low |
| p1 | 15:03 | 死亡轮回剑 | 0ms | Low |
| p1 | 15:04 | 死亡轮回剑 | 0ms | Low |
| p1 | 15:05 | 死亡轮回剑 | 0ms | Low |
| p1 | 15:06 | 百京核爆剑 | 0ms | Low |
| p1 | 15:09 | 阿斯卡隆之焰 | 0ms | Low |
| p1 | 15:10 | 三剑一体 | 0ms | Low |
| p1 | 15:11 | 三剑一体 | 0ms | High |
| p1 | 15:14 | 三剑一体 | 0ms | Low |
| p1 | 15:15 | 三剑一体 | 0ms | Low |
| p1 | 15:17 | 十亿核爆剑 | 17000ms | Lethal |
| p1 | 15:17 | 百京核爆剑 | 6900ms | Low |
| p1 | 15:26 | 百京核爆剑 | 0ms | Low |
| p1 | 15:30 | 阿斯卡隆之焰 | 0ms | Low |
| p1 | 15:34 | 十亿核爆剑 | 17000ms | Lethal |
| p1 | 15:43 | 三剑一体 | 0ms | Low |
| p1 | 15:44 | 三剑一体 | 0ms | High |
| p1 | 15:47 | 阿斯卡隆之冰 | 0ms | Low |
| p1 | 15:47 | 三剑一体 | 0ms | Low |
| p1 | 15:48 | 三剑一体 | 0ms | Low |
| p1 | 15:49 | 百京核爆剑 | 0ms | Low |
| p1 | 15:50 | 百京核爆剑 | 5975ms | Low |
| p1 | 15:57 | 百京核爆剑 | 6900ms | Low |
| p1 | 15:59 | 百京核爆剑 | 0ms | Low |
| p1 | 16:01 | 百京核爆剑 | 0ms | Low |
| p1 | 16:03 | 百京核爆剑 | 0ms | Low |
| p1 | 16:04 | 三剑一体 | 0ms | Low |
| p1 | 16:05 | 百京核爆剑 | 0ms | Low |
| p1 | 16:06 | 三剑一体 | 0ms | High |
| p1 | 16:07 | 百京核爆剑 | 0ms | Low |
| p1 | 16:08 | 三剑一体 | 0ms | Low |
| p1 | 16:10 | 三剑一体 | 0ms | Low |
| p1 | 16:12 | 死亡轮回剑 | 6691ms | Low |
| p1 | 16:16 | 阿斯卡隆之焰 | 0ms | Low |
| p1 | 16:20 | 死亡轮回剑 | 0ms | High |
| p1 | 16:21 | 百京核爆剑 | 0ms | Low |
| p1 | 16:21 | 死亡轮回剑 | 0ms | Low |
| p1 | 16:22 | 死亡轮回剑 | 0ms | Low |
| p1 | 16:22 | 阿斯卡隆之冰 | 0ms | Low |
| p1 | 16:23 | 死亡轮回剑 | 0ms | Low |
| p1 | 16:24 | 死亡轮回剑 | 0ms | Low |
| p1 | 16:25 | 死亡轮回剑 | 0ms | Low |
| p1 | 16:30 | 三剑一体 | 0ms | Low |
| p1 | 16:31 | 三剑一体 | 0ms | High |
| p1 | 16:34 | 三剑一体 | 0ms | Low |
| p1 | 16:35 | 三剑一体 | 0ms | Low |
| p1 | 16:37 | 十亿核爆剑 | 17000ms | Lethal |
| p1 | 16:37 | 百京核爆剑 | 6900ms | Low |
| p1 | 16:46 | 百京核爆剑 | 0ms | Low |
| p1 | 16:54 | 十亿核爆剑 | 17000ms | High |
| p1 | 16:55 | 百京核爆剑 | 0ms | Low |
| p1 | 17:03 | 三剑一体 | 0ms | Low |
| p1 | 17:04 | 三剑一体 | 0ms | High |
| p1 | 17:07 | 阿斯卡隆之焰 | 0ms | Low |
| p1 | 17:07 | 三剑一体 | 0ms | Low |
| p1 | 17:08 | 三剑一体 | 0ms | Low |
| p1 | 17:10 | 百京核爆剑 | 5972ms | Low |
| p1 | 17:16 | 百京核爆剑 | 0ms | Low |
| p1 | 17:17 | 百京核爆剑 | 6900ms | Low |
| p1 | 17:19 | 百京核爆剑 | 0ms | Low |
| p1 | 17:21 | 百京核爆剑 | 0ms | Low |
| p1 | 17:23 | 百京核爆剑 | 0ms | Low |
| p1 | 17:24 | 三剑一体 | 0ms | Low |
| p1 | 17:25 | 百京核爆剑 | 0ms | Low |
| p1 | 17:26 | 三剑一体 | 0ms | High |
| p1 | 17:27 | 百京核爆剑 | 0ms | Low |
| p1 | 17:28 | 三剑一体 | 0ms | Low |
| p1 | 17:30 | 三剑一体 | 0ms | Low |
| p1 | 17:32 | 死亡轮回剑 | 6683ms | High |
| p1 | 17:36 | 仙光的拥抱 | 0ms | Low |
| p1 | 17:38 | 仙光的拥抱 | 0ms | Low |
| p1 | 17:38 | 血溅 | 0ms | Low |
| p1 | 17:40 | 死亡轮回剑 | 0ms | Lethal |
| p1 | 17:40 | 仙光的拥抱 | 0ms | Low |
| p1 | 17:41 | 精雕怒斩 | 0ms | Low |
| p1 | 17:41 | 死亡轮回剑 | 0ms | Low |
| p1 | 17:42 | 死亡轮回剑 | 0ms | Low |
| p1 | 17:43 | 死亡轮回剑 | 0ms | Low |
| p1 | 17:43 | 强甲破点突 | 0ms | Low |
| p1 | 17:43 | 仙光的拥抱 | 0ms | Low |
| p1 | 17:44 | 死亡轮回剑 | 0ms | Low |
| p1 | 17:45 | 死亡轮回剑 | 0ms | Low |
| p1 | 17:46 | 死亡轮回剑 | 0ms | Low |
| p1 | 17:46 | 仙光的拥抱 | 0ms | Low |
| p1 | 17:47 | 仙光的拥抱 | 0ms | Low |
| p1 | 17:48 | 双刃旋 | 0ms | Low |
| p1 | 17:50 | 绝风 | 0ms | Low |
| p1 | 17:50 | 仙光的拥抱 | 0ms | Low |
| p1 | 17:52 | 旋风刃 | 0ms | Low |
| p1 | 17:52 | 真龙波 | 0ms | Low |
| p1 | 17:54 | 仙光的拥抱 | 0ms | Low |
| p1 | 17:54 | 双刃旋 | 0ms | Low |
| p1 | 17:56 | 真龙波 | 0ms | Low |
| p1 | 17:57 | 仙光的拥抱 | 0ms | Low |
| p1 | 17:59 | 死亡轮回 | 0ms | Low |
| p1 | 17:59 | 真龙波 | 0ms | Low |
| p1 | 18:00 | 仙光的拥抱 | 0ms | Low |
| p1 | 18:02 | 真龙波 | 0ms | Low |
| p1 | 18:04 | 仙光的拥抱 | 0ms | Low |
| p1 | 18:04 | 炽天的幻光 | 0ms | Low |
| p1 | 18:07 | 仙光的拥抱 | 0ms | Low |
| p1 | 18:11 | 炽天的幕帘 | 0ms | Low |
| p1 | 18:13 | 残影镰鼬 | 0ms | Low |
| p1 | 18:16 | 炽天的幕帘 | 0ms | Low |
| p1 | 18:23 | 炽天的幕帘 | 0ms | Low |
| p1 | 18:27 | 炽天的幕帘 | 0ms | Low |
| p1 | 18:29 | 大地之怒 | 0ms | Low |
| p1 | 18:34 | 仙光的拥抱 | 0ms | Low |
| p1 | 18:38 | 仙光的拥抱 | 0ms | Low |

## 战士（ai.war）

- 减伤条目 40，爆发窗口 19

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:04 | mit.ally.nascent_flash | 2.0s | 攻击 |
| 0:59 | mit.party.reprisal | 3.0s | 穿天 |
| 0:59 | mit.self.vengeance | 3.0s | 圣盾猛击 |
| 1:17 | mit.self.rampart | 3.0s | 天踵 |
| 1:17 | mit.self.bloodwhetting | 2.0s | 天踵 |
| 1:52 | mit.party.shake_it_off | 3.0s | 神圣裂斩 |
| 2:46 | mit.party.reprisal | 3.0s | 万物终结 |
| 3:10 | mit.self.bloodwhetting | 2.0s | 攻击 |
| 3:33 | mit.self.thrill | 2.5s | 黑暗回避跳跃 |
| 3:55 | mit.party.reprisal | 3.0s | 暴君之瞳 |
| 4:05 | mit.self.vengeance | 3.0s | 攻击 |
| 4:27 | mit.self.rampart | 3.0s | 追魂炮 |
| 4:27 | mit.self.bloodwhetting | 2.0s | 追魂炮 |
| 5:22 | mit.self.bloodwhetting | 2.0s | 攻击 |
| 5:40 | mit.self.thrill | 2.5s | 攻击 |
| 5:44 | mit.party.reprisal | 3.0s | 耀星 |
| 6:07 | mit.self.rampart | 3.0s | 幻象冲 |
| 7:06 | mit.self.bloodwhetting | 2.0s | 光翼闪 |
| 7:21 | mit.party.reprisal | 3.0s | 纯洁心灵 |
| 8:05 | mit.self.bloodwhetting | 2.0s | 攻击 |
| 8:31 | mit.self.rampart | 3.0s | 螺旋枪 |
| 8:45 | mit.party.reprisal | 3.0s | 古代爆震 |
| 9:51 | mit.self.bloodwhetting | 2.0s | 龙眼之邪 |
| 9:53 | mit.party.reprisal | 3.0s | 天火 |
| 10:21 | mit.ally.nascent_flash | 2.0s | 攻击 |
| 10:58 | mit.self.bloodwhetting | 2.0s | 真龙爪击 |
| 11:14 | mit.self.vengeance | 3.0s | 真龙爪击 |
| 11:30 | mit.party.reprisal | 3.0s | 无尽轮回 |
| 11:44 | mit.self.rampart | 3.0s | 神圣之羽 |
| 11:44 | mit.self.bloodwhetting | 2.0s | 神圣之羽 |
| 12:18 | mit.self.thrill | 2.5s | 真龙爪击 |
| 12:39 | mit.party.reprisal | 3.0s | 无尽轮回 |
| 13:15 | mit.self.rampart | 3.0s | 真龙爪击 |
| 13:19 | mit.party.shake_it_off | 3.0s | 圣力俯冲 |
| 14:18 | mit.party.reprisal | 3.0s | 异史终结 |
| 15:17 | mit.party.shake_it_off | 3.0s | 十亿核爆剑 |
| 15:34 | mit.party.reprisal | 3.0s | 十亿核爆剑 |
| 16:37 | mit.party.reprisal | 3.0s | 十亿核爆剑 |
| 16:54 | mit.party.shake_it_off | 3.0s | 十亿核爆剑 |
| 17:40 | mit.party.reprisal | 3.0s | 死亡轮回剑 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:20、14:05–14:20、15:05–15:20、16:05–16:20、17:05–17:20、18:05–18:20

职业攻略：[guides/ai.war.md](../guides/ai.war.md)

## 骑士（ai.pld）

- 减伤条目 64，爆发窗口 19

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:04 | mit.self.bulwark | 3.0s | 攻击 |
| 0:15 | mit.self.sheltron | 3.0s | 阿斯卡隆之威 |
| 0:59 | mit.party.reprisal | 3.0s | 穿天 |
| 0:59 | mit.party.divine_veil | 3.0s | 邪龙魔炎 |
| 1:05 | mit.party.passage_of_arms | 3.0s | 古代爆震 |
| 1:15 | mit.ally.intervention | 3.0s | 攻击 |
| 1:17 | mit.self.sentinel | 3.0s | 天踵 |
| 1:17 | mit.self.sheltron | 3.0s | 天踵 |
| 1:24 | mit.self.rampart | 3.0s | 阿斯卡隆之威 |
| 2:46 | mit.party.divine_veil | 3.0s | 万物终结 |
| 3:05 | mit.party.reprisal | 3.0s | 灭绝之诗 |
| 3:10 | mit.self.sheltron | 3.0s | 攻击 |
| 3:13 | mit.self.rampart | 3.0s | 攻击 |
| 3:33 | mit.ally.intervention | 3.0s | 黑暗回避跳跃 |
| 3:33 | mit.party.passage_of_arms | 3.0s | 暴君之瞳 |
| 4:27 | mit.self.sentinel | 3.0s | 追魂炮 |
| 4:27 | mit.self.sheltron | 3.0s | 追魂炮 |
| 4:32 | mit.ally.cover | 3.0s | 攻击 |
| 4:38 | mit.ally.intervention | 3.0s | 攻击 |
| 5:21 | mit.party.reprisal | 3.0s | 苦闷怒嚎 |
| 5:22 | mit.self.sheltron | 3.0s | 攻击 |
| 5:37 | mit.self.bulwark | 3.0s | 攻击 |
| 5:38 | mit.party.passage_of_arms | 3.0s | 核爆灾祸 |
| 5:40 | mit.ally.intervention | 3.0s | 攻击 |
| 5:44 | mit.party.divine_veil | 3.0s | 耀星 |
| 6:02 | mit.self.sheltron | 3.0s | 幻象冲 |
| 6:07 | mit.self.rampart | 3.0s | 幻象冲 |
| 7:06 | mit.self.sheltron | 3.0s | 光翼闪 |
| 7:21 | mit.party.reprisal | 3.0s | 纯洁心灵 |
| 8:05 | mit.ally.intervention | 3.0s | 攻击 |
| 8:31 | mit.self.sentinel | 3.0s | 螺旋枪 |
| 8:31 | mit.self.sheltron | 3.0s | 螺旋枪 |
| 8:31 | mit.ally.cover | 3.0s | 穿天 |
| 8:45 | mit.party.reprisal | 3.0s | 古代爆震 |
| 8:56 | mit.ally.intervention | 3.0s | 攻击 |
| 8:58 | mit.self.bulwark | 3.0s | 天踵 |
| 8:58 | mit.self.rampart | 3.0s | 天踵 |
| 9:05 | mit.self.sheltron | 3.0s | 阿斯卡隆之威 |
| 9:38 | mit.party.passage_of_arms | 3.0s | 百雷 |
| 9:51 | mit.self.sheltron | 3.0s | 龙眼之邪 |
| 9:53 | mit.party.divine_veil | 3.0s | 天火 |
| 10:09 | mit.party.reprisal | 3.0s | 古代爆震 |
| 10:21 | mit.ally.intervention | 3.0s | 攻击 |
| 10:32 | mit.self.sheltron | 3.0s | 阿斯卡隆之威 |
| 10:58 | mit.ally.intervention | 3.0s | 真龙爪击 |
| 11:14 | mit.ally.cover | 3.0s | 真龙爪击 |
| 11:30 | mit.party.reprisal | 3.0s | 无尽轮回 |
| 11:44 | mit.self.sentinel | 3.0s | 神圣之羽 |
| 11:44 | mit.self.sheltron | 3.0s | 神圣之羽 |
| 11:52 | mit.ally.intervention | 3.0s | 灭杀的誓言 |
| 12:01 | mit.party.passage_of_arms | 3.0s | 死亡轮回 |
| 12:09 | mit.self.rampart | 3.0s | 交错吐息 |
| 12:15 | mit.self.sheltron | 3.0s | 真龙爪击 |
| 12:39 | mit.party.divine_veil | 3.0s | 无尽轮回 |
| 12:52 | mit.ally.intervention | 3.0s | 神圣之羽 |
| 12:52 | mit.self.sheltron | 3.0s | 神圣之羽 |
| 13:15 | mit.ally.cover | 3.0s | 真龙爪击 |
| 13:19 | mit.party.reprisal | 3.0s | 圣力俯冲 |
| 14:18 | mit.party.divine_veil | 3.0s | 异史终结 |
| 15:17 | mit.party.reprisal | 3.0s | 十亿核爆剑 |
| 15:34 | mit.party.passage_of_arms | 3.0s | 十亿核爆剑 |
| 16:20 | mit.party.reprisal | 3.0s | 死亡轮回剑 |
| 16:37 | mit.party.divine_veil | 3.0s | 十亿核爆剑 |
| 17:40 | mit.party.reprisal | 3.0s | 死亡轮回剑 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:20、14:05–14:20、15:05–15:20、16:05–16:20、17:05–17:20、18:05–18:20

职业攻略：[guides/ai.pld.md](../guides/ai.pld.md)

## 白魔法师（ai.whm）

- 减伤条目 47，爆发窗口 10

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:04 | mit.ally.benison | 2.5s | 攻击 |
| 0:15 | mit.ally.aquaveil | 2.5s | 阿斯卡隆之威 |
| 0:59 | mit.party.temperance | 3.0s | 穿天 |
| 0:59 | mit.party.liturgy | 3.0s | 邪龙魔炎 |
| 1:05 | mit.party.plenary | 2.5s | 古代爆震 |
| 1:17 | mit.ally.aquaveil | 2.5s | 天踵 |
| 1:24 | mit.ally.benison | 2.5s | 阿斯卡隆之威 |
| 2:46 | mit.party.plenary | 2.5s | 万物终结 |
| 3:05 | mit.party.temperance | 3.0s | 灭绝之诗 |
| 3:10 | mit.ally.aquaveil | 2.5s | 攻击 |
| 3:13 | mit.ally.benison | 2.5s | 攻击 |
| 3:55 | mit.party.plenary | 2.5s | 暴君之瞳 |
| 4:05 | mit.ally.benison | 2.5s | 攻击 |
| 4:27 | mit.ally.aquaveil | 2.5s | 追魂炮 |
| 4:38 | mit.ally.benison | 2.5s | 攻击 |
| 5:21 | mit.party.plenary | 2.5s | 苦闷怒嚎 |
| 5:22 | mit.ally.benison | 2.5s | 攻击 |
| 5:44 | mit.party.temperance | 3.0s | 耀星 |
| 6:02 | mit.ally.aquaveil | 2.5s | 幻象冲 |
| 6:07 | mit.ally.benison | 2.5s | 幻象冲 |
| 6:57 | mit.party.plenary | 2.5s | 冲击波 |
| 7:06 | mit.ally.aquaveil | 2.5s | 光翼闪 |
| 7:21 | mit.party.liturgy | 3.0s | 纯洁心灵 |
| 8:05 | mit.ally.benison | 2.5s | 攻击 |
| 8:31 | mit.ally.aquaveil | 2.5s | 螺旋枪 |
| 8:37 | mit.party.plenary | 2.5s | 阿斯卡隆之仁·揭示 |
| 8:45 | mit.party.temperance | 3.0s | 古代爆震 |
| 8:58 | mit.ally.benison | 2.5s | 天踵 |
| 9:51 | mit.ally.benison | 2.5s | 龙眼之邪 |
| 9:53 | mit.party.plenary | 2.5s | 天火 |
| 10:21 | mit.ally.benison | 2.5s | 攻击 |
| 10:32 | mit.ally.aquaveil | 2.5s | 阿斯卡隆之威 |
| 10:58 | mit.ally.benison | 2.5s | 真龙爪击 |
| 11:11 | mit.party.plenary | 2.5s | 寒冰吐息 |
| 11:30 | mit.party.temperance | 3.0s | 无尽轮回 |
| 11:44 | mit.ally.aquaveil | 2.5s | 神圣之羽 |
| 12:09 | mit.ally.benison | 2.5s | 交错吐息 |
| 12:39 | mit.party.liturgy | 3.0s | 无尽轮回 |
| 12:52 | mit.ally.aquaveil | 2.5s | 神圣之羽 |
| 12:56 | mit.ally.benison | 2.5s | 真龙爪击 |
| 13:19 | mit.party.plenary | 2.5s | 圣力俯冲 |
| 14:18 | mit.party.temperance | 3.0s | 异史终结 |
| 15:17 | mit.party.plenary | 2.5s | 十亿核爆剑 |
| 16:20 | mit.party.plenary | 2.5s | 死亡轮回剑 |
| 16:37 | mit.party.temperance | 3.0s | 十亿核爆剑 |
| 17:26 | mit.party.plenary | 2.5s | 三剑一体 |
| 17:40 | mit.party.liturgy | 3.0s | 死亡轮回剑 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:05–14:20、16:05–16:20、18:05–18:20

职业攻略：[guides/ai.whm.md](../guides/ai.whm.md)

## 学者（ai.sch）

- 减伤条目 58，爆发窗口 10

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:04 | mit.ally.protraction | 3.0s | 攻击 |
| 0:15 | mit.ally.excogitation | 3.0s | 阿斯卡隆之威 |
| 0:43 | mit.party.seraphism | 3.0s | 百雷 |
| 0:59 | mit.party.sacred_soil | 3.0s | 穿天 |
| 0:59 | mit.party.fey_illumination | 3.0s | 邪龙魔炎 |
| 1:05 | mit.party.seraph | 3.0s | 古代爆震 |
| 1:17 | mit.ally.excogitation | 3.0s | 天踵 |
| 1:24 | mit.ally.protraction | 3.0s | 阿斯卡隆之威 |
| 1:52 | mit.party.sacred_soil | 3.0s | 神圣裂斩 |
| 2:10 | mit.party.expedient | 3.0s | 严冬风暴 |
| 2:46 | mit.party.sacred_soil | 3.0s | 万物终结 |
| 3:05 | mit.party.fey_illumination | 3.0s | 灭绝之诗 |
| 3:10 | mit.ally.excogitation | 3.0s | 攻击 |
| 3:13 | mit.ally.protraction | 3.0s | 攻击 |
| 3:33 | mit.party.seraph | 3.0s | 暴君之瞳 |
| 3:55 | mit.party.sacred_soil | 3.0s | 暴君之瞳 |
| 4:27 | mit.ally.excogitation | 3.0s | 追魂炮 |
| 4:38 | mit.ally.protraction | 3.0s | 攻击 |
| 5:18 | mit.party.expedient | 3.0s | 攻击 |
| 5:21 | mit.party.sacred_soil | 3.0s | 苦闷怒嚎 |
| 5:38 | mit.party.seraph | 3.0s | 核爆灾祸 |
| 5:44 | mit.party.fey_illumination | 3.0s | 耀星 |
| 6:02 | mit.ally.excogitation | 3.0s | 幻象冲 |
| 6:07 | mit.ally.protraction | 3.0s | 幻象冲 |
| 6:45 | mit.party.sacred_soil | 3.0s | 空间牢狱 |
| 6:57 | mit.party.seraphism | 3.0s | 冲击波 |
| 7:06 | mit.ally.excogitation | 3.0s | 光翼闪 |
| 7:21 | mit.party.sacred_soil | 3.0s | 纯洁心灵 |
| 8:31 | mit.ally.excogitation | 3.0s | 螺旋枪 |
| 8:37 | mit.party.seraph | 3.0s | 阿斯卡隆之仁·揭示 |
| 8:45 | mit.party.sacred_soil | 3.0s | 古代爆震 |
| 8:58 | mit.ally.protraction | 3.0s | 天踵 |
| 9:38 | mit.party.sacred_soil | 3.0s | 百雷 |
| 9:53 | mit.party.fey_illumination | 3.0s | 天火 |
| 10:09 | mit.party.sacred_soil | 3.0s | 古代爆震 |
| 10:21 | mit.ally.protraction | 3.0s | 攻击 |
| 10:32 | mit.ally.excogitation | 3.0s | 阿斯卡隆之威 |
| 11:11 | mit.party.seraph | 3.0s | 寒冰吐息 |
| 11:30 | mit.party.sacred_soil | 3.0s | 无尽轮回 |
| 11:44 | mit.ally.excogitation | 3.0s | 神圣之羽 |
| 12:01 | mit.party.sacred_soil | 3.0s | 死亡轮回 |
| 12:09 | mit.ally.protraction | 3.0s | 交错吐息 |
| 12:23 | mit.party.fey_illumination | 3.0s | 同归于尽之炎 |
| 12:39 | mit.party.sacred_soil | 3.0s | 无尽轮回 |
| 12:52 | mit.ally.excogitation | 3.0s | 神圣之羽 |
| 13:12 | mit.party.sacred_soil | 3.0s | 寒冰吐息 |
| 13:15 | mit.ally.protraction | 3.0s | 真龙爪击 |
| 13:19 | mit.party.seraph | 3.0s | 圣力俯冲 |
| 14:02 | mit.party.seraphism | 3.0s | 冲击波 |
| 14:18 | mit.party.sacred_soil | 3.0s | 异史终结 |
| 14:47 | mit.party.expedient | 3.0s | 三剑一体 |
| 15:17 | mit.party.fey_illumination | 3.0s | 十亿核爆剑 |
| 15:34 | mit.party.sacred_soil | 3.0s | 十亿核爆剑 |
| 16:06 | mit.party.seraph | 3.0s | 三剑一体 |
| 16:37 | mit.party.sacred_soil | 3.0s | 十亿核爆剑 |
| 16:54 | mit.party.expedient | 3.0s | 十亿核爆剑 |
| 17:26 | mit.party.fey_illumination | 3.0s | 三剑一体 |
| 17:40 | mit.party.sacred_soil | 3.0s | 死亡轮回剑 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:05–14:20、16:05–16:20、18:05–18:20

职业攻略：[guides/ai.sch.md](../guides/ai.sch.md)

## 武士（ai.sam）

- 减伤条目 25，爆发窗口 19

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:15 | mit.self.tengentsu | 2.0s | 阿斯卡隆之威 |
| 0:59 | mit.self.tengentsu | 2.0s | 圣盾猛击 |
| 1:17 | mit.party.feint | 3.0s | 天踵 |
| 1:24 | mit.self.tengentsu | 2.0s | 阿斯卡隆之威 |
| 3:10 | mit.self.tengentsu | 2.0s | 攻击 |
| 3:33 | mit.self.tengentsu | 2.0s | 黑暗回避跳跃 |
| 4:05 | mit.self.tengentsu | 2.0s | 攻击 |
| 4:38 | mit.self.tengentsu | 2.0s | 攻击 |
| 5:22 | mit.self.tengentsu | 2.0s | 攻击 |
| 5:37 | mit.self.tengentsu | 2.0s | 攻击 |
| 6:02 | mit.party.feint | 3.0s | 幻象冲 |
| 6:07 | mit.self.tengentsu | 2.0s | 幻象冲 |
| 7:06 | mit.self.tengentsu | 2.0s | 光翼闪 |
| 8:05 | mit.self.tengentsu | 2.0s | 攻击 |
| 8:31 | mit.self.tengentsu | 2.0s | 穿天 |
| 8:58 | mit.self.tengentsu | 2.0s | 天踵 |
| 9:51 | mit.self.tengentsu | 2.0s | 龙眼之邪 |
| 10:32 | mit.self.tengentsu | 2.0s | 阿斯卡隆之威 |
| 10:58 | mit.self.tengentsu | 2.0s | 真龙爪击 |
| 11:14 | mit.self.tengentsu | 2.0s | 真龙爪击 |
| 11:52 | mit.self.tengentsu | 2.0s | 灭杀的誓言 |
| 12:09 | mit.self.tengentsu | 2.0s | 交错吐息 |
| 12:25 | mit.self.tengentsu | 2.0s | 真龙爪击 |
| 12:52 | mit.self.tengentsu | 2.0s | 神圣之羽 |
| 13:15 | mit.party.feint | 3.0s | 真龙爪击 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:20、14:05–14:20、15:05–15:20、16:05–16:20、17:05–17:20、18:05–18:20

职业攻略：[guides/ai.sam.md](../guides/ai.sam.md)

## 诗人（ai.bard）

- 减伤条目 15，爆发窗口 10

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:59 | mit.party.troubadour | 3.0s | 穿天 |
| 0:59 | mit.party.natures_minne | 3.0s | 邪龙魔炎 |
| 2:46 | mit.party.troubadour | 3.0s | 万物终结 |
| 3:05 | mit.party.natures_minne | 3.0s | 灭绝之诗 |
| 5:21 | mit.party.natures_minne | 3.0s | 苦闷怒嚎 |
| 5:44 | mit.party.troubadour | 3.0s | 耀星 |
| 7:21 | mit.party.troubadour | 3.0s | 纯洁心灵 |
| 8:45 | mit.party.natures_minne | 3.0s | 古代爆震 |
| 9:53 | mit.party.troubadour | 3.0s | 天火 |
| 11:30 | mit.party.troubadour | 3.0s | 无尽轮回 |
| 12:39 | mit.party.natures_minne | 3.0s | 无尽轮回 |
| 13:19 | mit.party.troubadour | 3.0s | 圣力俯冲 |
| 15:17 | mit.party.troubadour | 3.0s | 十亿核爆剑 |
| 15:34 | mit.party.natures_minne | 3.0s | 十亿核爆剑 |
| 17:40 | mit.party.troubadour | 3.0s | 死亡轮回剑 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:25、12:05–12:25、14:05–14:25、16:05–16:25、18:05–18:25

职业攻略：[guides/ai.bard.md](../guides/ai.bard.md)

## 机工士（ai.mch）

- 减伤条目 15，爆发窗口 10

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:59 | mit.party.tactician | 3.0s | 穿天 |
| 1:17 | mit.party.dismantle | 3.0s | 天踵 |
| 2:46 | mit.party.tactician | 3.0s | 万物终结 |
| 4:27 | mit.party.dismantle | 3.0s | 追魂炮 |
| 5:44 | mit.party.tactician | 3.0s | 耀星 |
| 7:21 | mit.party.tactician | 3.0s | 纯洁心灵 |
| 8:31 | mit.party.dismantle | 3.0s | 螺旋枪 |
| 9:53 | mit.party.tactician | 3.0s | 天火 |
| 11:30 | mit.party.tactician | 3.0s | 无尽轮回 |
| 11:44 | mit.party.dismantle | 3.0s | 神圣之羽 |
| 13:19 | mit.party.tactician | 3.0s | 圣力俯冲 |
| 14:18 | mit.party.dismantle | 3.0s | 异史终结 |
| 15:17 | mit.party.tactician | 3.0s | 十亿核爆剑 |
| 16:37 | mit.party.dismantle | 3.0s | 十亿核爆剑 |
| 17:40 | mit.party.tactician | 3.0s | 死亡轮回剑 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:05–14:20、16:05–16:20、18:05–18:20

职业攻略：[guides/ai.mch.md](../guides/ai.mch.md)

## 黑魔法师（ai.blm）

- 减伤条目 13，爆发窗口 10

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:59 | mit.party.addle | 3.0s | 穿天 |
| 1:17 | mit.self.manaward | 3.0s | 天踵 |
| 2:46 | mit.party.addle | 3.0s | 万物终结 |
| 4:27 | mit.self.manaward | 3.0s | 追魂炮 |
| 5:44 | mit.party.addle | 3.0s | 耀星 |
| 7:21 | mit.party.addle | 3.0s | 纯洁心灵 |
| 8:31 | mit.self.manaward | 3.0s | 螺旋枪 |
| 9:53 | mit.party.addle | 3.0s | 天火 |
| 11:30 | mit.party.addle | 3.0s | 无尽轮回 |
| 11:44 | mit.self.manaward | 3.0s | 神圣之羽 |
| 13:19 | mit.party.addle | 3.0s | 圣力俯冲 |
| 15:17 | mit.party.addle | 3.0s | 十亿核爆剑 |
| 17:40 | mit.party.addle | 3.0s | 死亡轮回剑 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:25、12:05–12:25、14:05–14:25、16:05–16:25、18:05–18:25

职业攻略：[guides/ai.blm.md](../guides/ai.blm.md)