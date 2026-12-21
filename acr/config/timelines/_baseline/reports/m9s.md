# 阿卡狄亚零式登天斗技场 重量级1（M9S）动态阶段与 v2 蒸馏报告

当前基准：[副本轴](../encounters/savage/m9s.encounter.json) · [m9s 规格](../../tools/specs/savage/m9s.phases.json) · [样本与判据](../../tools/specs/savage/m9s.replay.json) · [复跑步骤](../../tools/README.md)

## 重构前后对比（v1 基准 → v2 玩家响应蒸馏）

| 指标 | 重构前（v1） | 重构后（v2） | 说明 |
|---|---:|---:|---|
| 阶段数 | 4（`p1`–`p4`） | 4（`p1`–`p4`） | `p1` 方形擂台 → `p2` 棺材匠 → `p3` 圆形擂台 → `p4` 掉落终盘 |
| 保留事件数 | 351（11 可跳过） | 73（4 可跳过） | 4 信号玩家响应蒸馏剔除无承伤/可躲避读条（剪枝率 79.2%） |
| 同步点数 | 35 | 35 | 各阶段核心读条锚点保持不变 |
| 事件类别分布 | `Mechanic` 307 / `Raidwide` 20 / `TankBuster` 12 / `MultiHit` 12 | `TankBuster` 49 / `Raidwide` 17 / `MultiHit` 7 / `Knockback` 0 / `Mechanic` 0 | 含 `tank-swap` 1 处（`p1` `48039`）、`hits:*` 40 处 |
| `unknown_*` 未命名技能 | 11（`45874` / `45900`） | 0 | 0 伤地板/判定事件已由 4 信号蒸馏过滤 |
| 实体 `targets[]` | 空（`missing-data-id-19167`） | `[{ id: "boss", dataId: 19167, name: "Vamp Fatale" }]` | v2 分析补齐 Boss 实体映射 |
| `unresolved` 未决项 | 15（14 项时间不收敛 + 1 项缺实体） | 8（4 项 `48039` 平砍 + 4 项 `45977`–`45979` 血棘鞭打） | 消除 `missing-data-id-19167` 与全部 9 项 `月之半相` 不收敛 |
| L1/L2 校验 | 通过 | `PASS`（0 Error, 0 Warning） | `validate --level=L2` 通过（`ScheduleHash: ac125c548cd074db`） |
| 历史日志回放 | 正常 40/40 · 屏蔽首读条 120/120 | 正常 40/40（9/9 · 15/15 · 16/16）· 屏蔽首读条 120/120 | 100% PASS（tolerance = 500 ms） |

4 个阶段节点，73 个蒸馏事件（4 个可跳过），35 个同步点，8 项时间不收敛。

棺匠段合并本体和小怪的可选中窗口。两轮闭幕曲可能都读 45889，不以技能变体判轮次，改用首轮全场杀伤与后段掉落定位。 每场按实测边界切段，备用读条按相对时距中位数校时。

检查集 fXT1jn4RJLhCgV2r:2 两次闭幕曲均为 45889，不能按变体判轮次。改用全场杀伤和掉落后，另有 16 份确认日志。

### m9s · 合成 9 / 检查 15 / 确认 16

旧轴在 9 条合成日志上最后均处于 `p1`。新轴正常 40/40，逐一漏读 120/120。下表为正常路径相对本段开战的入段范围，恢复等待按漏读路径实测，时钟误差为恢复瞬间最大绝对值。

| 节点 | 入段范围（秒） | 主读条或退场演员 | 备用读条 | 备用等待（秒） | 时钟误差（毫秒） |
|---|---:|---|---|---:|---:|
| p2 | 63.764–64.522 | 46853 | 46854 | 7.214–7.295 | 73 |
| p3 | 147.455–148.226 | 45886 | 45939 | 25.774–25.876 | 55 |
| p4 | 289.844–290.700 | 45963 | 45965 | 7.571–7.671 | 66 |

回放检查阶段顺序、入段时刻和阶段时钟，不验证每次伤害、读条可见性或真机帧。备用锚点出现前存在等待，错过的动作不应补发。

## 历史静态轴与职业草稿（已失效，勿部署）

- 版本：7.4　区域 73　副本 ID 1321
- 时长：8:27　事件：288
- 以下旧表仅供对照，不对应当前副本哈希；职业轴需要重新生成和验证。

| 段 | 时间 | 机制 | 读条 | 威胁 |
|---|---|---|---|---|
| p1 | 0:06 | 魅亡之音 | 4983ms | High |
| p1 | 0:16 | 硬核之声 | 4987ms | Lethal |
| p1 | 0:21 | 硬核之声 | 5000ms | Low |
| p1 | 0:26 | 血魅的靴踏音 | 4993ms | Low |
| p1 | 0:31 | unknown_b34c | 0ms | Low |
| p1 | 0:33 | 共振波 | 0ms | Low |
| p1 | 0:34 | 共振波 | 982ms | Low |
| p1 | 0:35 | 共振波 | 1000ms | Medium |
| p1 | 0:36 | 共振波 | 0ms | Low |
| p1 | 0:37 | 共振波 | 0ms | Low |
| p1 | 0:38 | 共振波 | 979ms | Low |
| p1 | 0:39 | 共振波 | 1000ms | Low |
| p1 | 0:40 | 共振波 | 0ms | Low |
| p1 | 0:41 | 共振波 | 979ms | Low |
| p1 | 0:42 | 粗暴之雨 | 3788ms | Low |
| p1 | 0:42 | 共振波 | 1000ms | Low |
| p1 | 0:47 | 粗暴之雨 | 0ms | Medium |
| p1 | 0:48 | 粗暴之雨 | 0ms | Low |
| p1 | 0:49 | 粗暴之雨 | 0ms | Low |
| p1 | 0:52 | unknown_b332 | 0ms | Low |
| p1 | 0:55 | 施虐的尖啸 | 4985ms | Low |
| p1 | 1:01 | 施虐的尖啸 | 0ms | High |
| p1 | 1:04 | 前进 | 4986ms | Low |
| p1 | 1:08 | unknown_b332 | 0ms | Low |
| p1 | 1:11 | 冲出 | 5000ms | Low |
| p1 | 1:11 | 月之半相 | 7977ms | Low |
| p1 | 1:14 | 冲出 | 5000ms | Low |
| p1 | 1:16 | 冲出 | 1965ms | Low |
| p1 | 1:19 | 冲出 | 5000ms | Low |
| p1 | 1:21 | 前进 | 4988ms | Low |
| p1 | 1:26 | unknown_b332 | 0ms | Low |
| p1 | 1:28 | 月之半相 | 7976ms | Low |
| p1 | 1:28 | 冲出 | 5000ms | Low |
| p1 | 1:31 | 冲出 | 1960ms | Low |
| p1 | 1:33 | 冲出 | 5000ms | Low |
| p1 | 1:36 | 冲出 | 5000ms | Low |
| p1 | 1:38 | 前进 | 4990ms | Low |
| p1 | 1:43 | unknown_b332 | 0ms | Low |
| p1 | 1:46 | 冲出 | 5000ms | Low |
| p1 | 1:49 | 冲出 | 1962ms | Low |
| p1 | 1:51 | 月之半相 | 7970ms | Low |
| p1 | 1:51 | 冲出 | 5000ms | Low |
| p1 | 2:06 | Attack | 0ms | Low |
| p1 | 2:09 | Attack | 0ms | Low |
| p1 | 2:13 | 施虐的尖啸 | 4987ms | Low |
| p1 | 2:19 | 施虐的尖啸 | 0ms | High |
| p1 | 2:20 | Attack | 0ms | Low |
| p1 | 2:24 | unknown_b332 | 0ms | Low |
| p1 | 2:27 | 全场杀伤 | 490ms | Low |
| p1 | 2:33 | 全场杀伤 | 0ms | High |
| p1 | 2:43 | unknown_b332 | 0ms | Low |
| p1 | 2:46 | 致命的闭幕曲 | 4991ms | Low |
| p1 | 2:52 | 致命的闭幕曲 | 0ms | Lethal |
| p1 | 2:53 | 碎烂脉冲 | 3968ms | Low |
| p1 | 2:54 | Attack | 0ms | Low |
| p1 | 2:57 | 碎烂脉冲 | 4000ms | Low |
| p1 | 2:58 | 以太流失 | 12297ms | Low |
| p1 | 3:02 | 以太流失 | 9000ms | Low |
| p1 | 3:04 | 以太流失 | 9000ms | Low |
| p1 | 3:06 | 以太流失 | 9000ms | Low |
| p1 | 3:08 | 以太流失 | 5000ms | Low |
| p1 | 3:10 | 以太流失 | 5000ms | Low |
| p1 | 3:11 | 以太流失 | 9000ms | Low |
| p1 | 3:12 | 以太流失 | 982ms | High |
| p1 | 3:13 | 以太流失 | 9000ms | Low |
| p1 | 3:14 | 以太流失 | 14000ms | High |
| p1 | 3:15 | 以太流失 | 9000ms | Low |
| p1 | 3:16 | 以太流失 | 14000ms | Low |
| p1 | 3:17 | 以太流失 | 9000ms | Low |
| p1 | 3:18 | 以太流失 | 14000ms | Low |
| p1 | 3:19 | Attack | 0ms | Low |
| p1 | 3:19 | 以太流失 | 5000ms | Low |
| p1 | 3:20 | 以太流失 | 7980ms | Low |
| p1 | 3:22 | Attack | 0ms | Low |
| p1 | 3:25 | Attack | 0ms | Low |
| p1 | 3:28 | Attack | 0ms | Low |
| p1 | 3:28 | 以太流失 | 14000ms | Low |
| p1 | 3:30 | 以太流失 | 14000ms | Low |
| p1 | 3:31 | Attack | 0ms | Low |
| p1 | 3:32 | 以太流失 | 14000ms | Low |
| p1 | 3:34 | 以太流失 | 14000ms | Low |
| p1 | 3:36 | 硬核之声 | 4991ms | Lethal |
| p1 | 3:41 | 硬核之声 | 5000ms | Low |
| p1 | 3:42 | 碎烂脉冲 | 3965ms | Low |
| p1 | 3:46 | 碎烂脉冲 | 4000ms | Low |
| p1 | 3:46 | 血魅的靴踏音 | 4991ms | Low |
| p1 | 3:51 | unknown_b34c | 0ms | Low |
| p1 | 3:53 | 共振波 | 0ms | Medium |
| p1 | 3:54 | 共振波 | 982ms | Low |
| p1 | 3:55 | 共振波 | 1000ms | Low |
| p1 | 3:56 | 共振波 | 0ms | Low |
| p1 | 3:57 | 共振波 | 0ms | Low |
| p1 | 3:58 | 共振波 | 979ms | Low |
| p1 | 3:59 | 共振波 | 1000ms | Low |
| p1 | 4:00 | 共振波 | 0ms | Low |
| p1 | 4:01 | 共振波 | 982ms | Low |
| p1 | 4:02 | 共振波 | 1000ms | Low |
| p1 | 4:12 | 粗暴之雨 | 3791ms | Low |
| p1 | 4:17 | 粗暴之雨 | 0ms | Medium |
| p1 | 4:18 | 粗暴之雨 | 0ms | Low |
| p1 | 4:19 | 粗暴之雨 | 0ms | Low |
| p1 | 4:21 | 粗暴之雨 | 0ms | Low |
| p1 | 4:25 | 贪欲无厌 | 2762ms | Low |
| p1 | 4:31 | 贪欲无厌 | 0ms | High |
| p1 | 4:36 | unknown_b332 | 0ms | Low |
| p1 | 4:39 | 施虐的尖啸 | 4988ms | Low |
| p1 | 4:45 | 施虐的尖啸 | 0ms | High |
| p1 | 4:46 | Attack | 0ms | Low |
| p1 | 4:49 | 蹂躏 | 0ms | Low |
| p1 | 4:49 | Attack | 0ms | Low |
| p1 | 4:50 | 蹂躏 | 0ms | Low |
| p1 | 4:50 | 掉落 | 6988ms | Medium |
| p1 | 4:50 | 感电 | 6988ms | Low |
| p1 | 4:51 | 蹂躏 | 0ms | Low |
| p1 | 4:52 | Attack | 0ms | Low |
| p1 | 4:52 | 蹂躏 | 0ms | Low |
| p1 | 4:53 | 蹂躏 | 0ms | Low |
| p1 | 4:54 | 蹂躏 | 0ms | Low |
| p1 | 4:55 | Attack | 0ms | Low |
| p1 | 4:55 | 蹂躏 | 0ms | Low |
| p1 | 4:56 | 蹂躏 | 0ms | Low |
| p1 | 4:57 | 掉落 | 7000ms | Low |
| p1 | 4:57 | 蹂躏 | 0ms | Low |
| p1 | 4:58 | 刚刺发射 | 16000ms | Low |
| p1 | 4:58 | 蹂躏 | 0ms | Low |
| p1 | 4:59 | 蹂躏 | 0ms | Low |
| p1 | 5:01 | 蹂躏 | 0ms | Low |
| p1 | 5:01 | 魅亡之音 | 4985ms | High |
| p1 | 5:02 | 蹂躏 | 0ms | Low |
| p1 | 5:03 | 蹂躏 | 0ms | Low |
| p1 | 5:04 | 蹂躏 | 0ms | Low |
| p1 | 5:05 | 蹂躏 | 0ms | Low |
| p1 | 5:06 | 蹂躏 | 0ms | Low |
| p1 | 5:06 | Attack | 0ms | Low |
| p1 | 5:07 | 蹂躏 | 0ms | Low |
| p1 | 5:08 | 蹂躏 | 0ms | Low |
| p1 | 5:08 | 掉落 | 6957ms | Medium |
| p1 | 5:08 | 感电 | 6957ms | Low |
| p1 | 5:09 | 蹂躏 | 0ms | Low |
| p1 | 5:09 | Attack | 0ms | Low |
| p1 | 5:10 | 蹂躏 | 0ms | Low |
| p1 | 5:11 | 蹂躏 | 0ms | Low |
| p1 | 5:12 | 蹂躏 | 0ms | Low |
| p1 | 5:12 | Attack | 0ms | Low |
| p1 | 5:13 | 蹂躏 | 0ms | Low |
| p1 | 5:14 | 蹂躏 | 0ms | Low |
| p1 | 5:15 | 掉落 | 7000ms | Low |
| p1 | 5:15 | Attack | 0ms | Low |
| p1 | 5:15 | 蹂躏 | 0ms | Low |
| p1 | 5:16 | 刚刺发射 | 16000ms | Low |
| p1 | 5:16 | 蹂躏 | 0ms | Low |
| p1 | 5:17 | 蹂躏 | 0ms | Low |
| p1 | 5:18 | 蹂躏 | 0ms | Low |
| p1 | 5:19 | 蹂躏 | 0ms | Low |
| p1 | 5:19 | 魅亡之音 | 4990ms | High |
| p1 | 5:20 | 蹂躏 | 0ms | Low |
| p1 | 5:21 | 蹂躏 | 0ms | Low |
| p1 | 5:22 | 蹂躏 | 0ms | Low |
| p1 | 5:23 | 蹂躏 | 0ms | Low |
| p1 | 5:24 | 蹂躏 | 0ms | Low |
| p1 | 5:25 | 蹂躏 | 0ms | Low |
| p1 | 5:26 | 蹂躏 | 0ms | Low |
| p1 | 5:26 | Attack | 0ms | Low |
| p1 | 5:26 | 掉落 | 6960ms | Medium |
| p1 | 5:26 | 感电 | 6960ms | Low |
| p1 | 5:27 | 蹂躏 | 0ms | Low |
| p1 | 5:28 | 蹂躏 | 0ms | Low |
| p1 | 5:29 | Attack | 0ms | Low |
| p1 | 5:29 | 蹂躏 | 0ms | Low |
| p1 | 5:30 | 蹂躏 | 0ms | Low |
| p1 | 5:31 | 蹂躏 | 0ms | Low |
| p1 | 5:32 | 蹂躏 | 0ms | Low |
| p1 | 5:32 | Attack | 0ms | Low |
| p1 | 5:33 | 蹂躏 | 0ms | Low |
| p1 | 5:33 | 掉落 | 7000ms | Low |
| p1 | 5:34 | 蹂躏 | 0ms | Low |
| p1 | 5:34 | 刚刺发射 | 16000ms | Low |
| p1 | 5:35 | 蹂躏 | 0ms | Low |
| p1 | 5:35 | Attack | 0ms | Low |
| p1 | 5:36 | 蹂躏 | 0ms | Low |
| p1 | 5:37 | 蹂躏 | 0ms | Low |
| p1 | 5:38 | 蹂躏 | 0ms | Low |
| p1 | 5:38 | Attack | 0ms | Low |
| p1 | 5:39 | 蹂躏 | 0ms | Low |
| p1 | 5:40 | 蹂躏 | 0ms | Low |
| p1 | 5:41 | 蹂躏 | 0ms | Low |
| p1 | 5:41 | Attack | 0ms | Low |
| p1 | 5:42 | 蹂躏 | 0ms | Low |
| p1 | 5:43 | 蹂躏 | 0ms | Low |
| p1 | 5:44 | Attack | 0ms | Low |
| p1 | 5:44 | 蹂躏 | 0ms | Low |
| p1 | 5:45 | 蹂躏 | 0ms | Low |
| p1 | 5:46 | 蹂躏 | 0ms | Low |
| p1 | 5:47 | 蹂躏 | 0ms | Low |
| p1 | 5:47 | Attack | 0ms | Low |
| p1 | 5:48 | 蹂躏 | 0ms | Low |
| p1 | 5:49 | 蹂躏 | 0ms | Low |
| p1 | 5:50 | 蹂躏 | 0ms | Low |
| p1 | 5:51 | 蹂躏 | 0ms | Low |
| p1 | 5:51 | 施虐的尖啸 | 4988ms | Low |
| p1 | 5:52 | 蹂躏 | 0ms | Low |
| p1 | 5:53 | 蹂躏 | 0ms | Low |
| p1 | 5:54 | 蹂躏 | 0ms | Low |
| p1 | 5:55 | 蹂躏 | 0ms | Low |
| p1 | 5:56 | 蹂躏 | 0ms | Low |
| p1 | 5:57 | 施虐的尖啸 | 0ms | High |
| p1 | 6:02 | unknown_b332 | 0ms | Low |
| p1 | 6:06 | 全场杀伤 | 490ms | Low |
| p1 | 6:12 | 全场杀伤 | 0ms | High |
| p1 | 6:21 | unknown_b332 | 0ms | Low |
| p1 | 6:24 | 致命的闭幕曲 | 4989ms | Low |
| p1 | 6:31 | 致命的闭幕曲 | 0ms | Lethal |
| p1 | 6:31 | 碎烂脉冲 | 3963ms | Low |
| p1 | 6:32 | Attack | 0ms | Low |
| p1 | 6:35 | 碎烂脉冲 | 4000ms | Low |
| p1 | 6:36 | 笼中地狱 | 3785ms | Low |
| p1 | 6:36 | 血锁牢狱 | 4989ms | Low |
| p1 | 6:41 | 血锁牢狱 | 5000ms | Low |
| p1 | 6:44 | 音速流散 | 4994ms | Low |
| p1 | 6:44 | 血棘鞭打 | 0ms | Low |
| p1 | 6:47 | 血棘鞭打 | 0ms | Low |
| p1 | 6:50 | 音速流散 | 0ms | Lethal |
| p1 | 6:50 | 血棘鞭打 | 0ms | Low |
| p1 | 6:51 | 音速集聚 | 4989ms | Low |
| p1 | 6:53 | 血棘鞭打 | 0ms | Low |
| p1 | 6:56 | 血棘鞭打 | 0ms | Low |
| p1 | 6:56 | 音速集聚 | 0ms | High |
| p1 | 6:59 | 笼中地狱 | 3790ms | Low |
| p1 | 6:59 | 血锁牢狱 | 4993ms | Low |
| p1 | 7:04 | 血锁牢狱 | 5000ms | Low |
| p1 | 7:06 | 音速集聚 | 4993ms | Low |
| p1 | 7:07 | 血棘鞭打 | 0ms | Low |
| p1 | 7:10 | 血棘鞭打 | 0ms | Low |
| p1 | 7:12 | 音速集聚 | 0ms | High |
| p1 | 7:12 | 血棘鞭打 | 0ms | Low |
| p1 | 7:13 | 音速流散 | 4995ms | Low |
| p1 | 7:19 | 音速流散 | 0ms | Lethal |
| p1 | 7:20 | 碎烂脉冲 | 3963ms | Low |
| p1 | 7:21 | Attack | 0ms | Low |
| p1 | 7:24 | Attack | 0ms | Low |
| p1 | 7:24 | 碎烂脉冲 | 4000ms | Low |
| p1 | 7:28 | 碎烂脉冲 | 4000ms | Low |
| p1 | 7:29 | 血蝠死斗 | 3787ms | Low |
| p1 | 7:29 | 血锁牢狱 | 4991ms | High |
| p1 | 7:34 | 血锁牢狱 | 5000ms | Low |
| p1 | 7:36 | Attack | 0ms | Low |
| p1 | 7:39 | 嗜血抓挠 | 2985ms | Low |
| p1 | 7:42 | 嗜血抓挠 | 3000ms | Low |
| p1 | 7:43 | 嗜血抓挠 | 0ms | Low |
| p1 | 7:44 | 嗜血抓挠 | 0ms | Low |
| p1 | 7:46 | 嗜血抓挠 | 0ms | Low |
| p1 | 7:48 | 嗜血抓挠 | 0ms | Low |
| p1 | 7:49 | 嗜血抓挠 | 0ms | Low |
| p1 | 7:51 | 嗜血抓挠 | 0ms | Low |
| p1 | 7:53 | Attack | 0ms | Low |
| p1 | 7:53 | 以太碎击 | 983ms | Low |
| p1 | 7:53 | 以太碎拍 | 983ms | Low |
| p1 | 7:57 | 嗜血抓挠 | 2988ms | Low |
| p1 | 8:00 | 嗜血抓挠 | 3000ms | Low |
| p1 | 8:02 | 嗜血抓挠 | 0ms | High |
| p1 | 8:04 | 嗜血抓挠 | 0ms | Low |
| p1 | 8:05 | 嗜血抓挠 | 0ms | Low |
| p1 | 8:07 | 嗜血抓挠 | 0ms | Low |
| p1 | 8:09 | 嗜血抓挠 | 0ms | Low |
| p1 | 8:10 | 嗜血抓挠 | 0ms | Low |
| p1 | 8:11 | Attack | 0ms | Low |
| p1 | 8:12 | 以太碎击 | 982ms | Low |
| p1 | 8:12 | 以太碎拍 | 982ms | Low |
| p1 | 8:13 | 吸血深渊 | 0ms | Low |
| p1 | 8:14 | 粗暴之雨 | 3800ms | Low |
| p1 | 8:15 | 仙光的拥抱 | 0ms | Low |
| p1 | 8:17 | 暗影使者 | 0ms | Low |
| p1 | 8:18 | 仙光的拥抱 | 0ms | Low |
| p1 | 8:19 | 暗影锋 | 0ms | Low |
| p1 | 8:19 | 粗暴之雨 | 0ms | Medium |
| p1 | 8:20 | 礼仪之铃 | 0ms | Low |
| p1 | 8:20 | 粗暴之雨 | 0ms | Low |
| p1 | 8:21 | 仙光的拥抱 | 0ms | Low |
| p1 | 8:21 | 血溅 | 0ms | Low |
| p1 | 8:21 | 粗暴之雨 | 0ms | Low |
| p1 | 8:22 | 礼仪之铃 | 0ms | Low |
| p1 | 8:22 | 粗暴之雨 | 0ms | Low |
| p1 | 8:23 | 铁臂拳 | 0ms | Low |
| p1 | 8:23 | 掠影的蔑视 | 0ms | Low |
| p1 | 8:24 | 粗暴之雨 | 0ms | Low |
| p1 | 8:24 | 铁臂拳 | 0ms | Low |
| p1 | 8:24 | 礼仪之铃 | 0ms | Low |
| p1 | 8:26 | 铁臂拳 | 0ms | Low |

## 战士（ai.war）

- 减伤条目 24，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:06 | mit.party.reprisal | 3.0s | 魅亡之音 |
| 0:16 | mit.self.rampart | 3.0s | 硬核之声 |
| 0:16 | mit.self.bloodwhetting | 2.0s | 硬核之声 |
| 1:01 | mit.party.shake_it_off | 3.0s | 施虐的尖啸 |
| 2:06 | mit.self.bloodwhetting | 2.0s | Attack |
| 2:20 | mit.self.thrill | 2.5s | Attack |
| 2:52 | mit.party.reprisal | 3.0s | 致命的闭幕曲 |
| 2:54 | mit.self.bloodwhetting | 2.0s | Attack |
| 3:12 | mit.self.vengeance | 3.0s | 以太流失 |
| 3:36 | mit.self.rampart | 3.0s | 硬核之声 |
| 3:53 | mit.party.shake_it_off | 3.0s | 共振波 |
| 4:31 | mit.party.reprisal | 3.0s | 贪欲无厌 |
| 4:46 | mit.ally.nascent_flash | 2.0s | Attack |
| 5:06 | mit.self.thrill | 2.5s | Attack |
| 5:08 | mit.self.rampart | 3.0s | 掉落 |
| 5:35 | mit.self.vengeance | 3.0s | Attack |
| 5:57 | mit.party.shake_it_off | 3.0s | 施虐的尖啸 |
| 6:31 | mit.party.reprisal | 3.0s | 致命的闭幕曲 |
| 6:32 | mit.ally.nascent_flash | 2.0s | Attack |
| 6:50 | mit.self.rampart | 3.0s | 音速流散 |
| 7:36 | mit.self.vengeance | 3.0s | Attack |
| 7:53 | mit.self.bloodwhetting | 2.0s | Attack |
| 8:02 | mit.party.reprisal | 3.0s | 嗜血抓挠 |
| 8:19 | mit.party.shake_it_off | 3.0s | 粗暴之雨 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20

职业攻略：[guides/ai.war.md](../guides/ai.war.md)

## 骑士（ai.pld）

- 减伤条目 38，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:06 | mit.party.reprisal | 3.0s | 魅亡之音 |
| 0:16 | mit.self.sentinel | 3.0s | 硬核之声 |
| 0:16 | mit.self.sheltron | 3.0s | 硬核之声 |
| 1:01 | mit.party.divine_veil | 3.0s | 施虐的尖啸 |
| 2:06 | mit.self.sheltron | 3.0s | Attack |
| 2:19 | mit.party.reprisal | 3.0s | 施虐的尖啸 |
| 2:33 | mit.party.passage_of_arms | 3.0s | 全场杀伤 |
| 2:52 | mit.party.divine_veil | 3.0s | 致命的闭幕曲 |
| 2:54 | mit.self.sheltron | 3.0s | Attack |
| 3:12 | mit.self.rampart | 3.0s | 以太流失 |
| 3:19 | mit.ally.intervention | 3.0s | Attack |
| 3:22 | mit.ally.cover | 3.0s | Attack |
| 3:36 | mit.self.sentinel | 3.0s | 硬核之声 |
| 3:36 | mit.self.sheltron | 3.0s | 硬核之声 |
| 3:53 | mit.party.reprisal | 3.0s | 共振波 |
| 4:31 | mit.party.divine_veil | 3.0s | 贪欲无厌 |
| 4:49 | mit.ally.intervention | 3.0s | Attack |
| 4:50 | mit.self.sheltron | 3.0s | 掉落 |
| 5:01 | mit.party.reprisal | 3.0s | 魅亡之音 |
| 5:08 | mit.self.rampart | 3.0s | 掉落 |
| 5:19 | mit.party.passage_of_arms | 3.0s | 魅亡之音 |
| 5:26 | mit.ally.intervention | 3.0s | Attack |
| 5:26 | mit.self.sheltron | 3.0s | 掉落 |
| 5:29 | mit.ally.cover | 3.0s | Attack |
| 6:12 | mit.party.reprisal | 3.0s | 全场杀伤 |
| 6:31 | mit.party.divine_veil | 3.0s | 致命的闭幕曲 |
| 6:32 | mit.ally.intervention | 3.0s | Attack |
| 6:50 | mit.self.sentinel | 3.0s | 音速流散 |
| 6:50 | mit.self.sheltron | 3.0s | 音速流散 |
| 7:12 | mit.party.reprisal | 3.0s | 音速集聚 |
| 7:19 | mit.self.rampart | 3.0s | 音速流散 |
| 7:21 | mit.self.sheltron | 3.0s | Attack |
| 7:24 | mit.ally.intervention | 3.0s | Attack |
| 7:29 | mit.party.passage_of_arms | 3.0s | 血锁牢狱 |
| 7:36 | mit.ally.cover | 3.0s | Attack |
| 7:53 | mit.self.sheltron | 3.0s | Attack |
| 8:02 | mit.party.divine_veil | 3.0s | 嗜血抓挠 |
| 8:11 | mit.ally.intervention | 3.0s | Attack |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20

职业攻略：[guides/ai.pld.md](../guides/ai.pld.md)

## 白魔法师（ai.whm）

- 减伤条目 26，爆发窗口 5

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:06 | mit.party.temperance | 3.0s | 魅亡之音 |
| 0:16 | mit.ally.aquaveil | 2.5s | 硬核之声 |
| 0:35 | mit.party.plenary | 2.5s | 共振波 |
| 1:01 | mit.party.liturgy | 3.0s | 施虐的尖啸 |
| 2:06 | mit.ally.aquaveil | 2.5s | Attack |
| 2:09 | mit.ally.benison | 2.5s | Attack |
| 2:19 | mit.party.plenary | 2.5s | 施虐的尖啸 |
| 2:52 | mit.party.temperance | 3.0s | 致命的闭幕曲 |
| 3:12 | mit.ally.benison | 2.5s | 以太流失 |
| 3:36 | mit.ally.aquaveil | 2.5s | 硬核之声 |
| 3:53 | mit.party.plenary | 2.5s | 共振波 |
| 4:31 | mit.party.liturgy | 3.0s | 贪欲无厌 |
| 4:50 | mit.ally.aquaveil | 2.5s | 掉落 |
| 5:01 | mit.party.plenary | 2.5s | 魅亡之音 |
| 5:08 | mit.ally.benison | 2.5s | 掉落 |
| 5:38 | mit.ally.benison | 2.5s | Attack |
| 6:12 | mit.party.plenary | 2.5s | 全场杀伤 |
| 6:31 | mit.party.temperance | 3.0s | 致命的闭幕曲 |
| 6:32 | mit.ally.benison | 2.5s | Attack |
| 6:50 | mit.ally.aquaveil | 2.5s | 音速流散 |
| 7:12 | mit.party.plenary | 2.5s | 音速集聚 |
| 7:19 | mit.ally.benison | 2.5s | 音速流散 |
| 7:53 | mit.ally.aquaveil | 2.5s | Attack |
| 8:02 | mit.party.liturgy | 3.0s | 嗜血抓挠 |
| 8:11 | mit.ally.benison | 2.5s | Attack |
| 8:19 | mit.party.plenary | 2.5s | 粗暴之雨 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20

职业攻略：[guides/ai.whm.md](../guides/ai.whm.md)

## 学者（ai.sch）

- 减伤条目 28，爆发窗口 5

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:06 | mit.party.sacred_soil | 3.0s | 魅亡之音 |
| 0:16 | mit.ally.excogitation | 3.0s | 硬核之声 |
| 0:35 | mit.party.seraph | 3.0s | 共振波 |
| 1:01 | mit.party.sacred_soil | 3.0s | 施虐的尖啸 |
| 2:06 | mit.ally.excogitation | 3.0s | Attack |
| 2:09 | mit.ally.protraction | 3.0s | Attack |
| 2:19 | mit.party.fey_illumination | 3.0s | 施虐的尖啸 |
| 2:52 | mit.party.sacred_soil | 3.0s | 致命的闭幕曲 |
| 3:12 | mit.ally.protraction | 3.0s | 以太流失 |
| 3:14 | mit.party.seraph | 3.0s | 以太流失 |
| 3:36 | mit.ally.excogitation | 3.0s | 硬核之声 |
| 3:53 | mit.party.sacred_soil | 3.0s | 共振波 |
| 4:31 | mit.party.fey_illumination | 3.0s | 贪欲无厌 |
| 4:50 | mit.ally.excogitation | 3.0s | 掉落 |
| 5:01 | mit.party.sacred_soil | 3.0s | 魅亡之音 |
| 5:08 | mit.ally.protraction | 3.0s | 掉落 |
| 5:19 | mit.party.seraphism | 3.0s | 魅亡之音 |
| 5:35 | mit.ally.excogitation | 3.0s | Attack |
| 5:57 | mit.party.sacred_soil | 3.0s | 施虐的尖啸 |
| 6:12 | mit.party.expedient | 3.0s | 全场杀伤 |
| 6:31 | mit.party.seraph | 3.0s | 致命的闭幕曲 |
| 6:50 | mit.ally.excogitation | 3.0s | 音速流散 |
| 7:12 | mit.party.sacred_soil | 3.0s | 音速集聚 |
| 7:19 | mit.ally.protraction | 3.0s | 音速流散 |
| 7:29 | mit.party.fey_illumination | 3.0s | 血锁牢狱 |
| 7:36 | mit.ally.excogitation | 3.0s | Attack |
| 8:02 | mit.party.sacred_soil | 3.0s | 嗜血抓挠 |
| 8:19 | mit.party.seraphism | 3.0s | 粗暴之雨 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20

职业攻略：[guides/ai.sch.md](../guides/ai.sch.md)

## 武士（ai.sam）

- 减伤条目 14，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 2:06 | mit.self.tengentsu | 2.0s | Attack |
| 2:54 | mit.self.tengentsu | 2.0s | Attack |
| 3:12 | mit.self.tengentsu | 2.0s | 以太流失 |
| 3:28 | mit.self.tengentsu | 2.0s | Attack |
| 4:50 | mit.self.tengentsu | 2.0s | 掉落 |
| 5:06 | mit.self.tengentsu | 2.0s | Attack |
| 5:08 | mit.party.feint | 3.0s | 掉落 |
| 5:26 | mit.self.tengentsu | 2.0s | 掉落 |
| 5:41 | mit.self.tengentsu | 2.0s | Attack |
| 6:32 | mit.self.tengentsu | 2.0s | Attack |
| 7:19 | mit.self.tengentsu | 2.0s | 音速流散 |
| 7:36 | mit.self.tengentsu | 2.0s | Attack |
| 7:53 | mit.self.tengentsu | 2.0s | Attack |
| 8:11 | mit.self.tengentsu | 2.0s | Attack |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20

职业攻略：[guides/ai.sam.md](../guides/ai.sam.md)

## 诗人（ai.bard）

- 减伤条目 9，爆发窗口 5

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:06 | mit.party.troubadour | 3.0s | 魅亡之音 |
| 1:01 | mit.party.natures_minne | 3.0s | 施虐的尖啸 |
| 2:52 | mit.party.troubadour | 3.0s | 致命的闭幕曲 |
| 3:14 | mit.party.natures_minne | 3.0s | 以太流失 |
| 4:31 | mit.party.troubadour | 3.0s | 贪欲无厌 |
| 5:19 | mit.party.natures_minne | 3.0s | 魅亡之音 |
| 6:31 | mit.party.troubadour | 3.0s | 致命的闭幕曲 |
| 7:29 | mit.party.natures_minne | 3.0s | 血锁牢狱 |
| 8:02 | mit.party.troubadour | 3.0s | 嗜血抓挠 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25

职业攻略：[guides/ai.bard.md](../guides/ai.bard.md)

## 机工士（ai.mch）

- 减伤条目 8，爆发窗口 5

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:06 | mit.party.tactician | 3.0s | 魅亡之音 |
| 0:16 | mit.party.dismantle | 3.0s | 硬核之声 |
| 2:52 | mit.party.tactician | 3.0s | 致命的闭幕曲 |
| 3:36 | mit.party.dismantle | 3.0s | 硬核之声 |
| 4:31 | mit.party.tactician | 3.0s | 贪欲无厌 |
| 6:31 | mit.party.tactician | 3.0s | 致命的闭幕曲 |
| 6:50 | mit.party.dismantle | 3.0s | 音速流散 |
| 8:02 | mit.party.tactician | 3.0s | 嗜血抓挠 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20

职业攻略：[guides/ai.mch.md](../guides/ai.mch.md)

## 黑魔法师（ai.blm）

- 减伤条目 8，爆发窗口 5

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:06 | mit.party.addle | 3.0s | 魅亡之音 |
| 0:16 | mit.self.manaward | 3.0s | 硬核之声 |
| 2:52 | mit.party.addle | 3.0s | 致命的闭幕曲 |
| 3:36 | mit.self.manaward | 3.0s | 硬核之声 |
| 4:31 | mit.party.addle | 3.0s | 贪欲无厌 |
| 6:31 | mit.party.addle | 3.0s | 致命的闭幕曲 |
| 6:50 | mit.self.manaward | 3.0s | 音速流散 |
| 8:02 | mit.party.addle | 3.0s | 嗜血抓挠 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25

职业攻略：[guides/ai.blm.md](../guides/ai.blm.md)