# 妖星乱舞绝境战（DMAD）动态阶段与 v2 蒸馏报告

当前基准：[副本轴](../encounters/ultimate/dmad.encounter.json) · [dmad 规格](../../tools/specs/ultimate/dmad.phases.json) · [样本与判据](../../tools/specs/ultimate/dmad.replay.json) · [复跑步骤](../../tools/README.md)

## 重构前后对比（v1 基准 → v2 玩家响应蒸馏）

| 指标 | 重构前（v1） | 重构后（v2） | 说明 |
|---|---:|---:|---|
| 阶段数 | 8 | 8 | `p1`、`p1-end`、`p2`、`p3`、`p4`、`p5`、`p5-end`、`p6`（含退场保护段与转场） |
| 保留事件数 | 454（2 可跳过） | 234（0 可跳过） | 4 信号玩家响应蒸馏剔除 0 伤/无防御响应读条（剪枝率 48.5%） |
| 同步点数 | 53 | 53 | 各阶段主/备锚点与关键同步点保持不变 |
| 关键机制/边界白名单 | — | 6 | `keepActions` 保留 `p3` `50167 疼飕飕暴风`/`47842`、`p4` `49890`、`p5` `49884`、`p6` `47936` 与 `47930`（26s 狂暴读条） |
| 换坦标记（`"tank-swap"`） | 0 | 25 | 严格限定 `MedianPlayerHitCount <= 2` 与换坦响应信号 |
| 多段折叠（`hits:*`） | 0 | 71 | 跨波/多段伤害合并标签 |
| `unknown_*` 未命名技能 | 26（6 类） | 0 | 4 信号蒸馏已滤除 `unknown_*` 占位；`_rsv_*` 按原样保留，未编造名称 |
| 实体 `targets[]` | 空（`missing-data-id-19504`） | `[{ id: "boss", dataId: 19504, name: "Kefka" }]` | v2 分析补齐主实体映射，消除缺失实体未决项 |
| `unresolved` 未决项 | 66（1 缺实体 + 65 时序不收敛） | 81（全为 `unconverged-timing`） | 消除 `missing-data-id-19504`；余项为平 A（`攻击` 57）、`魔击`（12）、`未来/过去终结`（6）及少数机制（6）时序方差提示 |
| L1/L2 校验 | 通过 | `PASS`（0 Error, 0 Warning） | `validate --level=L2` 通过（`ScheduleHash: f9fd8cb55fb4f7d2`） |
| 全量历史回放 | 正常 24/24 · 漏读 120/120 | 正常 24/24 · 漏读 120/120（144/144 PASS） | `training` 9/9 + `holdout` 15/15，5 组屏蔽首读条均 24/24（`tolerance=500ms`） |

## 事件构成与 4 信号蒸馏摘要

- 样本来源：9 场 `training` 用于合成、15 场 `holdout` 用于独立验证（共 24 场，`cacheSchemaVersion = 2`）。
- v1 事件分布（共 454 条）：`Mechanic` 327、`TankBuster` 52、`Raidwide` 45、`MultiHit` 30、`Knockback` 0。
- v2 事件分布（共 234 条）：`TankBuster` 158（含 25 处 `"tank-swap"`）、`Raidwide` 46、`MultiHit` 22、`Mechanic` 8（`keepActions` 显式保留 `50167`/`47842`/`49890`/`49884`/`47936`/`47930`）、`Knockback` 0。

## 动态阶段边界与独立回放（正常 24/24 + 漏读 120/120）

凯夫卡各形态分别跟踪；双体先后差不足一帧到数帧，选卡奥斯为主锚，另选后续读条恢复。每场按实测边界切段，备用读条按相对时距中位数校时。退场阈值是同一实例不可选中时的血量保护，不是单独的转场条件。

### dmad · 合成 9 / 检查 15 / 确认 0

旧轴在 9 条合成日志上最后均处于 `p1`。新轴正常 24/24，逐一漏读 120/120。下表为正常路径相对本段开战的入段范围，恢复等待按漏读路径实测，时钟误差为恢复瞬间最大绝对值。

| 节点 | 入段范围（秒） | 主读条或退场演员 | 备用读条 | 备用等待（秒） | 时钟误差（毫秒） |
|---|---:|---|---|---:|---:|
| p1-end | 198.165–199.229 | 退场 19504 | — | — | — |
| p2 | 215.758–216.841 | 49740 | 47804 | 13.195–13.246 | 29 |
| p3 | 384.107–385.840 | 50167 | 47842 | 36.576–36.639 | 41 |
| p4 | 427.929–429.647 | 49890 | 50516 | 4.185–4.309 | 74 |
| p5 | 729.406–737.275 | 49884 | 47892 | 9.940–10.036 | 51 |
| p5-end | 856.234–864.317 | 退场 18475 | — | — | — |
| p6 | 890.343–898.438 | 47936 | 49471 | 16.515–16.587 | 56 |

回放检查阶段顺序、入段时刻和阶段时钟，不验证每次伤害、读条可见性或真机帧。备用锚点出现前存在等待，错过的动作不应补发。

## 历史静态轴与职业草稿（已失效，勿部署）

- 版本：7.51　区域 76　副本 ID 1363
- 时长：18:28　事件：526
- 以下旧表仅供对照，不对应当前副本哈希；职业轴需要重新生成和验证。

| 段 | 时间 | 机制 | 读条 | 威胁 |
|---|---|---|---|---|
| p1 | 0:03 | Attack | 0ms | Low |
| p1 | 0:06 | Attack | 0ms | Low |
| p1 | 0:10 | 恶狠狠毁荡 | 5058ms | Lethal |
| p1 | 0:17 | Attack | 0ms | Medium |
| p1 | 0:19 | 恶狠狠毁荡 | 0ms | Lethal |
| p1 | 0:20 | Attack | 0ms | Medium |
| p1 | 0:25 | Enhanced Thrill Of War II | 0ms | Low |
| p1 | 0:27 | 众神之像 | 2955ms | Low |
| p1 | 0:30 | Attack | 0ms | Medium |
| p1 | 0:33 | 玄乎乎魔法 | 4970ms | Low |
| p1 | 0:33 | 扩大大冰封 | 4970ms | Low |
| p1 | 0:35 | 波动弹 | 0ms | Low |
| p1 | 0:38 | 扩大大冰封 | 5000ms | Low |
| p1 | 0:41 | Attack | 0ms | Medium |
| p1 | 0:42 | 连环环陷阱 | 2955ms | Low |
| p1 | 0:43 | 波动炮 | 0ms | Lethal |
| p1 | 0:43 | 爆炸 | 2955ms | Lethal |
| p1 | 0:46 | 爆炸 | 3000ms | Low |
| p1 | 0:47 | Attack | 0ms | Medium |
| p1 | 0:49 | 玄乎乎魔法 | 4965ms | Low |
| p1 | 0:49 | 劈啪啪暴雷 | 4965ms | Low |
| p1 | 0:49 | 扩大大冰封 | 4965ms | Low |
| p1 | 0:50 | 连环环陷阱 | 0ms | High |
| p1 | 0:54 | 劈啪啪暴雷 | 5000ms | Low |
| p1 | 0:54 | 扩大大冰封 | 5000ms | Low |
| p1 | 0:55 | Attack | 0ms | Medium |
| p1 | 0:58 | 制裁之光 | 4966ms | Lethal |
| p1 | 1:06 | Attack | 0ms | Medium |
| p1 | 1:06 | 超驱动 | 0ms | Lethal |
| p1 | 1:08 | 超驱动 | 0ms | Low |
| p1 | 1:09 | Attack | 0ms | Medium |
| p1 | 1:10 | 超驱动 | 0ms | Low |
| p1 | 1:12 | Attack | 0ms | Medium |
| p1 | 1:16 | Enhanced Thrill Of War II | 0ms | Low |
| p1 | 1:18 | 众神之像 | 2998ms | Low |
| p1 | 1:21 | Attack | 0ms | Medium |
| p1 | 1:23 | 扩大大冰封 | 4967ms | Low |
| p1 | 1:28 | 重力弹 | 0ms | Medium |
| p1 | 1:28 | 扩大大冰封 | 5000ms | Low |
| p1 | 1:29 | Attack | 0ms | Medium |
| p1 | 1:32 | 岩石弹 | 0ms | Low |
| p1 | 1:33 | 恶狠狠毁荡 | 5058ms | Lethal |
| p1 | 1:40 | Attack | 0ms | Medium |
| p1 | 1:41 | 恶狠狠毁荡 | 0ms | Lethal |
| p1 | 1:42 | 重力波 | 0ms | Low |
| p1 | 1:43 | Attack | 0ms | Medium |
| p1 | 1:46 | 重力弹 | 0ms | Low |
| p1 | 1:47 | Attack | 0ms | Medium |
| p1 | 1:50 | Attack | 0ms | Medium |
| p1 | 1:50 | 岩石弹 | 0ms | Low |
| p1 | 1:53 | Attack | 0ms | Low |
| p1 | 1:58 | Attack | 0ms | Medium |
| p1 | 1:59 | 连环环陷阱 | 0ms | High |
| p1 | 2:01 | 强重力 | 0ms | Medium |
| p1 | 2:01 | Attack | 0ms | Medium |
| p1 | 2:02 | 强重力 | 0ms | Low |
| p1 | 2:05 | Attack | 0ms | Medium |
| p1 | 2:08 | 制裁之光 | 4970ms | Lethal |
| p1 | 2:16 | Attack | 0ms | Low |
| p1 | 2:16 | 超驱动 | 0ms | Lethal |
| p1 | 2:18 | 超驱动 | 0ms | Low |
| p1 | 2:19 | Attack | 0ms | Medium |
| p1 | 2:20 | 超驱动 | 0ms | Low |
| p1 | 2:22 | Attack | 0ms | Medium |
| p1 | 2:27 | 唰啦啦传送 | 4964ms | Low |
| p1 | 2:35 | Attack | 0ms | Medium |
| p1 | 2:38 | Attack | 0ms | Medium |
| p1 | 2:40 | 唰啦啦传送 | 0ms | Low |
| p1 | 2:41 | 众神之像 | 2955ms | Low |
| p1 | 2:43 | 唰啦啦传送 | 0ms | Low |
| p1 | 2:46 | unknown_c554 | 2998ms | Low |
| p1 | 2:48 | 连环环陷阱 | 0ms | High |
| p1 | 2:54 | 圣母的神气 | 0ms | Lethal |
| p1 | 2:54 | 睡魔的神气 | 0ms | Lethal |
| p1 | 2:58 | unknown_c555 | 0ms | Low |
| p1 | 3:00 | Enhanced Thrill Of War II | 0ms | Low |
| p1 | 3:01 | 劈啪啪暴雷 | 4967ms | Low |
| p1 | 3:02 | 玄乎乎魔法 | 4967ms | Low |
| p1 | 3:06 | 劈啪啪暴雷 | 5000ms | Low |
| p1 | 3:10 | Attack | 0ms | Medium |
| p1 | 3:14 | Attack | 0ms | Medium |
| p1 | 3:34 | Attack | 0ms | Low |
| p1 | 3:36 | 终末双腕 | 4996ms | Lethal |
| p1 | 3:42 | Attack | 0ms | Medium |
| p1 | 3:45 | Attack | 0ms | Low |
| p1 | 3:49 | 遗弃末世 | 6965ms | Lethal |
| p1 | 3:58 | Attack | 0ms | Medium |
| p1 | 4:01 | Attack | 0ms | Medium |
| p1 | 4:04 | Attack | 0ms | Medium |
| p1 | 4:07 | Attack | 0ms | Medium |
| p1 | 4:09 | 光之波动 | 0ms | Low |
| p1 | 4:10 | 咏唱危机·驱动 | 0ms | High |
| p1 | 4:10 | 咏唱危机·散碎 | 0ms | High |
| p1 | 4:10 | 咏唱危机·波动 | 0ms | High |
| p1 | 4:12 | 过去终结 | 6391ms | Low |
| p1 | 4:19 | 过去终结 | 0ms | High |
| p1 | 4:19 | 光之波动 | 0ms | Low |
| p1 | 4:20 | 咏唱危机·散碎 | 0ms | High |
| p1 | 4:20 | 咏唱危机·波动 | 0ms | High |
| p1 | 4:25 | 消灭之脚 | 5000ms | Low |
| p1 | 4:30 | 消灭之脚 | 5000ms | Low |
| p1 | 4:30 | 光之波动 | 0ms | Low |
| p1 | 4:31 | 咏唱危机·驱动 | 0ms | High |
| p1 | 4:31 | 咏唱危机·散碎 | 0ms | High |
| p1 | 4:31 | 咏唱危机·波动 | 0ms | High |
| p1 | 4:33 | 未来终结 | 6366ms | Low |
| p1 | 4:40 | 未来终结 | 0ms | High |
| p1 | 4:40 | 光之波动 | 0ms | Low |
| p1 | 4:41 | 咏唱危机·散碎 | 0ms | High |
| p1 | 4:41 | 咏唱危机·波动 | 0ms | High |
| p1 | 4:46 | 消灭之脚 | 5000ms | Low |
| p1 | 4:51 | 消灭之脚 | 5000ms | Low |
| p1 | 4:51 | 光之波动 | 0ms | Low |
| p1 | 4:52 | 咏唱危机·驱动 | 0ms | High |
| p1 | 4:52 | 咏唱危机·散碎 | 0ms | High |
| p1 | 4:52 | 咏唱危机·波动 | 0ms | High |
| p1 | 4:54 | 未来终结 | 6364ms | Low |
| p1 | 5:01 | 未来终结 | 0ms | High |
| p1 | 5:01 | 光之波动 | 0ms | Low |
| p1 | 5:02 | 咏唱危机·散碎 | 0ms | High |
| p1 | 5:02 | 咏唱危机·波动 | 0ms | High |
| p1 | 5:07 | 消灭之脚 | 5000ms | Low |
| p1 | 5:12 | 消灭之脚 | 5000ms | Low |
| p1 | 5:12 | 光之波动 | 0ms | Low |
| p1 | 5:13 | 咏唱危机·驱动 | 0ms | High |
| p1 | 5:13 | 咏唱危机·散碎 | 0ms | High |
| p1 | 5:13 | 咏唱危机·波动 | 0ms | High |
| p1 | 5:22 | 光之波动 | 0ms | Low |
| p1 | 5:23 | 咏唱危机·波动 | 0ms | High |
| p1 | 5:23 | 咏唱危机·散碎 | 0ms | High |
| p1 | 5:36 | Attack | 0ms | Low |
| p1 | 5:37 | 制裁之光 | 4963ms | Lethal |
| p1 | 5:44 | Attack | 0ms | Medium |
| p1 | 5:47 | Attack | 0ms | Medium |
| p1 | 5:50 | 异三角 | 2993ms | Low |
| p1 | 5:57 | Attack | 0ms | Medium |
| p1 | 5:57 | 破坏之翼 | 3977ms | Low |
| p1 | 6:04 | Attack | 0ms | Medium |
| p1 | 6:06 | 异三角 | 0ms | Low |
| p1 | 6:07 | 破坏之翼 | 3983ms | Low |
| p1 | 6:08 | 异三角 | 0ms | Low |
| p1 | 6:10 | 异三角 | 0ms | Low |
| p1 | 6:11 | 破坏之翼 | 0ms | Lethal |
| p1 | 6:13 | 终末双腕 | 4964ms | Lethal |
| p1 | 6:19 | Attack | 0ms | Medium |
| p1 | 6:24 | 疼飕飕暴风 | 2989ms | Low |
| p1 | 7:01 | _rsv_47842_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 3967ms | Low |
| p1 | 7:08 | _rsv_49890_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 2992ms | Low |
| p1 | 7:08 | _rsv_49891_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 2992ms | Low |
| p1 | 7:12 | unknown_c554 | 2993ms | Low |
| p1 | 7:15 | Attack | 0ms | Medium |
| p1 | 7:16 | Attack | 0ms | Medium |
| p1 | 7:18 | Attack | 0ms | Medium |
| p1 | 7:19 | Attack | 0ms | Medium |
| p1 | 7:21 | Attack | 0ms | Low |
| p1 | 7:22 | Attack | 0ms | Medium |
| p1 | 7:24 | Attack | 0ms | Medium |
| p1 | 7:26 | _rsv_47858_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4958ms | High |
| p1 | 7:27 | Attack | 0ms | Medium |
| p1 | 7:30 | Attack | 0ms | Low |
| p1 | 7:33 | Attack | 0ms | Medium |
| p1 | 7:36 | Attack | 0ms | Medium |
| p1 | 7:39 | Attack | 0ms | Medium |
| p1 | 7:42 | Attack | 0ms | Medium |
| p1 | 7:43 | _rsv_47890_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 6969ms | Low |
| p1 | 7:45 | Attack | 0ms | Medium |
| p1 | 7:48 | Attack | 0ms | Medium |
| p1 | 7:50 | _rsv_47859_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 7:51 | Attack | 0ms | Medium |
| p1 | 7:51 | _rsv_47860_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 7:54 | _rsv_47881_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4960ms | Low |
| p1 | 7:54 | Attack | 0ms | Low |
| p1 | 7:57 | Attack | 0ms | Low |
| p1 | 7:59 | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 8:02 | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:02 | Attack | 0ms | Medium |
| p1 | 8:05 | Attack | 0ms | Medium |
| p1 | 8:05 | unknown_c555 | 0ms | Low |
| p1 | 8:07 | _rsv_49878_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 3891ms | Low |
| p1 | 8:07 | _rsv_47869_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4964ms | Low |
| p1 | 8:08 | Attack | 0ms | Medium |
| p1 | 8:11 | Attack | 0ms | Medium |
| p1 | 8:13 | _rsv_47871_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:13 | Attack | 0ms | Medium |
| p1 | 8:14 | Attack | 0ms | Medium |
| p1 | 8:15 | _rsv_47871_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:16 | Attack | 0ms | Medium |
| p1 | 8:17 | _rsv_47862_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:17 | Attack | 0ms | Medium |
| p1 | 8:18 | _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 8:19 | Attack | 0ms | Medium |
| p1 | 8:20 | Attack | 0ms | Medium |
| p1 | 8:22 | Attack | 0ms | Medium |
| p1 | 8:23 | Attack | 0ms | Low |
| p1 | 8:27 | _rsv_47872_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4963ms | Low |
| p1 | 8:27 | _rsv_47891_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 7958ms | Low |
| p1 | 8:28 | _rsv_47843_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:30 | _rsv_47843_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:32 | _rsv_47843_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:33 | Attack | 0ms | Low |
| p1 | 8:34 | _rsv_47843_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:36 | _rsv_47843_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:37 | Attack | 0ms | Medium |
| p1 | 8:38 | _rsv_47843_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:39 | _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 8:40 | _rsv_47843_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:40 | _rsv_49892_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:40 | _rsv_49893_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:41 | Attack | 0ms | Medium |
| p1 | 8:42 | Attack | 0ms | Medium |
| p1 | 8:42 | _rsv_47843_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:44 | Attack | 0ms | Medium |
| p1 | 8:45 | Attack | 0ms | Medium |
| p1 | 8:47 | Attack | 0ms | Medium |
| p1 | 8:48 | Attack | 0ms | Medium |
| p1 | 8:50 | Attack | 0ms | Medium |
| p1 | 8:50 | _rsv_47844_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 8:51 | _rsv_47844_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:52 | _rsv_47844_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 8:53 | _rsv_47881_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4965ms | Low |
| p1 | 8:56 | Attack | 0ms | Medium |
| p1 | 8:58 | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 8:59 | Attack | 0ms | Medium |
| p1 | 9:00 | Attack | 0ms | Medium |
| p1 | 9:01 | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 9:03 | _rsv_49890_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 2995ms | Low |
| p1 | 9:03 | _rsv_49891_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 2995ms | Low |
| p1 | 9:08 | Attack | 0ms | Medium |
| p1 | 9:10 | _rsv_47881_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4966ms | Low |
| p1 | 9:11 | Attack | 0ms | Medium |
| p1 | 9:12 | _rsv_47845_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4963ms | Low |
| p1 | 9:15 | _rsv_50545_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4958ms | Low |
| p1 | 9:15 | _rsv_50546_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4958ms | Low |
| p1 | 9:15 | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 9:18 | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 9:26 | _rsv_47866_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Medium |
| p1 | 9:26 | Attack | 0ms | Medium |
| p1 | 9:29 | Attack | 0ms | Medium |
| p1 | 9:31 | _rsv_47866_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 9:31 | _rsv_47846_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4964ms | Low |
| p1 | 9:32 | Attack | 0ms | Medium |
| p1 | 9:35 | Attack | 0ms | Medium |
| p1 | 9:36 | _rsv_47867_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 2998ms | Low |
| p1 | 9:36 | _rsv_47848_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 9:37 | _rsv_47848_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 9:37 | _rsv_47849_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 1475ms | Low |
| p1 | 9:38 | Attack | 0ms | Medium |
| p1 | 9:39 | _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 9:39 | Attack | 0ms | Medium |
| p1 | 9:41 | Attack | 0ms | Medium |
| p1 | 9:42 | Attack | 0ms | Medium |
| p1 | 9:44 | Attack | 0ms | Medium |
| p1 | 9:45 | Attack | 0ms | Medium |
| p1 | 9:46 | _rsv_47847_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4963ms | Low |
| p1 | 9:46 | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 9:46 | _rsv_49892_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 9:46 | _rsv_49893_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 9:47 | Attack | 0ms | Medium |
| p1 | 9:48 | Attack | 0ms | Medium |
| p1 | 9:50 | Attack | 0ms | Medium |
| p1 | 9:51 | _rsv_47881_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4966ms | Low |
| p1 | 9:53 | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 9:54 | _rsv_47851_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 9:56 | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 9:59 | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 10:00 | _rsv_47873_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4966ms | Low |
| p1 | 10:00 | Attack | 0ms | Low |
| p1 | 10:04 | Attack | 0ms | Low |
| p1 | 10:07 | _rsv_47848_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 10:07 | Attack | 0ms | Medium |
| p1 | 10:08 | _rsv_47849_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 1476ms | Low |
| p1 | 10:08 | _rsv_47848_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 10:10 | Attack | 0ms | Medium |
| p1 | 10:17 | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 10:18 | _rsv_47866_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Medium |
| p1 | 10:22 | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 10:23 | _rsv_47866_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Medium |
| p1 | 10:27 | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 10:27 | _rsv_47873_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4965ms | Low |
| p1 | 10:28 | _rsv_47852_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 3983ms | Low |
| p1 | 10:28 | _rsv_47854_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4966ms | Low |
| p1 | 10:28 | _rsv_47866_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 10:32 | Attack | 0ms | Medium |
| p1 | 10:33 | _rsv_47881_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4962ms | Low |
| p1 | 10:35 | Attack | 0ms | Medium |
| p1 | 10:35 | Blackblood | 0ms | Low |
| p1 | 10:38 | Attack | 0ms | Low |
| p1 | 10:38 | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 10:40 | Attack | 0ms | Medium |
| p1 | 10:41 | Attack | 0ms | Low |
| p1 | 10:41 | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 10:43 | Attack | 0ms | Medium |
| p1 | 10:44 | Attack | 0ms | Medium |
| p1 | 10:51 | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 10:52 | _rsv_47866_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Medium |
| p1 | 10:53 | _rsv_49892_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 10:53 | _rsv_49893_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 10:56 | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 10:58 | _rsv_47866_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Medium |
| p1 | 11:01 | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 11:03 | _rsv_47866_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 11:07 | _rsv_48486_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4962ms | Low |
| p1 | 11:13 | _rsv_47871_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 11:14 | _rsv_47848_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 11:15 | _rsv_47871_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 11:15 | _rsv_47848_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 11:16 | _rsv_47849_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 1478ms | Low |
| p1 | 11:16 | _rsv_47848_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 11:16 | Attack | 0ms | Medium |
| p1 | 11:18 | Attack | 0ms | Medium |
| p1 | 11:25 | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 11:26 | _rsv_47866_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Medium |
| p1 | 11:26 | _rsv_47853_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 3986ms | Low |
| p1 | 11:26 | _rsv_47854_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4971ms | Low |
| p1 | 11:32 | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 11:33 | _rsv_47866_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Medium |
| p1 | 11:33 | unknown_c533 | 0ms | Low |
| p1 | 11:35 | Attack | 0ms | Medium |
| p1 | 11:36 | Attack | 0ms | Medium |
| p1 | 11:38 | _rsv_47887_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 2999ms | Low |
| p1 | 11:39 | _rsv_47855_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4964ms | Low |
| p1 | 11:41 | _rsv_47885_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 3000ms | Low |
| p1 | 11:41 | _rsv_47874_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4966ms | Low |
| p1 | 11:42 | Attack | 0ms | Medium |
| p1 | 11:44 | _rsv_47885_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 3000ms | Low |
| p1 | 11:45 | _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 1500ms | Low |
| p1 | 11:45 | Attack | 0ms | Medium |
| p1 | 11:46 | _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 179ms | Lethal |
| p1 | 11:46 | Attack | 0ms | Medium |
| p1 | 11:46 | _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 11:46 | _rsv_47885_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 2997ms | Low |
| p1 | 11:47 | _rsv_47885_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 3000ms | Low |
| p1 | 11:47 | _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 135ms | Lethal |
| p1 | 11:48 | Attack | 0ms | Low |
| p1 | 11:49 | _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 133ms | Lethal |
| p1 | 11:50 | _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 1500ms | Low |
| p1 | 11:51 | _rsv_47889_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 3984ms | Low |
| p1 | 11:51 | _rsv_47877_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4969ms | Low |
| p1 | 11:52 | _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 11:56 | _rsv_47878_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 11:57 | Attack | 0ms | Low |
| p1 | 12:06 | Attack | 0ms | Medium |
| p1 | 12:10 | _rsv_49884_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4999ms | Low |
| p1 | 12:17 | Attack | 0ms | Medium |
| p1 | 12:18 | Enhanced Thrill Of War II | 0ms | Low |
| p1 | 12:19 | 劈啪啪暴雷 | 4960ms | Low |
| p1 | 12:19 | 扩大大冰封 | 4959ms | Low |
| p1 | 12:19 | 玄乎乎魔法 | 4960ms | Low |
| p1 | 12:20 | _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 8981ms | Lethal |
| p1 | 12:23 | 劈啪啪暴雷 | 5000ms | Low |
| p1 | 12:24 | 扩大大冰封 | 5000ms | Low |
| p1 | 12:25 | Attack | 0ms | Medium |
| p1 | 12:28 | Attack | 0ms | Medium |
| p1 | 12:31 | _rsv_47902_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 8984ms | Low |
| p1 | 12:31 | _rsv_47904_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 8984ms | Lethal |
| p1 | 12:33 | 劈啪啪暴雷 | 4960ms | Low |
| p1 | 12:34 | 扩大大冰封 | 4967ms | Low |
| p1 | 12:34 | 玄乎乎魔法 | 4960ms | Low |
| p1 | 12:35 | _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 8981ms | Lethal |
| p1 | 12:38 | 劈啪啪暴雷 | 5000ms | Low |
| p1 | 12:39 | 扩大大冰封 | 5000ms | Low |
| p1 | 12:39 | _rsv_47903_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 8981ms | Low |
| p1 | 12:39 | _rsv_47905_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 8981ms | Lethal |
| p1 | 12:39 | Attack | 0ms | Medium |
| p1 | 12:43 | Attack | 0ms | Medium |
| p1 | 12:46 | Attack | 0ms | Medium |
| p1 | 12:49 | 劈啪啪暴雷 | 4959ms | Low |
| p1 | 12:49 | 扩大大冰封 | 4966ms | Low |
| p1 | 12:49 | 玄乎乎魔法 | 4959ms | Low |
| p1 | 12:50 | _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 8981ms | Lethal |
| p1 | 12:54 | 劈啪啪暴雷 | 5000ms | Low |
| p1 | 12:54 | 扩大大冰封 | 5000ms | Low |
| p1 | 12:57 | Attack | 0ms | Low |
| p1 | 12:58 | unknown_c554 | 2991ms | Low |
| p1 | 13:06 | _rsv_50068_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 5493ms | Low |
| p1 | 13:06 | _rsv_50069_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 5493ms | Medium |
| p1 | 13:06 | _rsv_50070_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 5493ms | Low |
| p1 | 13:14 | unknown_c555 | 0ms | Low |
| p1 | 13:16 | Attack | 0ms | Medium |
| p1 | 13:17 | 魔法储存 | 2999ms | Low |
| p1 | 13:20 | _rsv_47897_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 13:20 | _rsv_47899_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 13:22 | Attack | 0ms | Medium |
| p1 | 13:23 | 劈啪啪暴雷 | 4957ms | Low |
| p1 | 13:29 | _rsv_47895_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 13:30 | Attack | 0ms | Low |
| p1 | 13:33 | 扑腾腾究极 | 4956ms | Lethal |
| p1 | 13:38 | Attack | 0ms | Medium |
| p1 | 13:41 | 扩大大冰封 | 4966ms | Low |
| p1 | 13:46 | Attack | 0ms | Medium |
| p1 | 13:49 | 扩大大冰封 | 4998ms | Low |
| p1 | 13:52 | 魔法放出 | 6970ms | Low |
| p1 | 13:54 | 扩大大冰封 | 5000ms | Low |
| p1 | 13:58 | _rsv_47908_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4998ms | Low |
| p1 | 13:59 | Attack | 0ms | Medium |
| p1 | 14:02 | Attack | 0ms | Medium |
| p1 | 14:03 | _rsv_47908_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 5000ms | Low |
| p1 | 14:10 | Enhanced Thrill Of War II | 0ms | Low |
| p1 | 14:12 | 扑腾腾究极 | 4957ms | Lethal |
| p1 | 14:51 | _rsv_47936_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 3973ms | Low |
| p1 | 14:56 | _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 14:57 | _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 14:58 | _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 15:00 | unknown_c652 | 0ms | Low |
| p1 | 15:01 | 魔击 | 0ms | Lethal |
| p1 | 15:03 | unknown_c652 | 0ms | Low |
| p1 | 15:04 | 魔击 | 0ms | Lethal |
| p1 | 15:06 | unknown_c652 | 0ms | Low |
| p1 | 15:07 | 魔击 | 0ms | Low |
| p1 | 15:07 | 洪水 | 4961ms | Low |
| p1 | 15:07 | unknown_c183 | 0ms | Low |
| p1 | 15:08 | unknown_c183 | 0ms | Low |
| p1 | 15:09 | unknown_c183 | 402ms | Low |
| p1 | 15:10 | unknown_c183 | 491ms | Low |
| p1 | 15:11 | unknown_c183 | 447ms | Low |
| p1 | 15:12 | unknown_c183 | 0ms | Low |
| p1 | 15:13 | _rsv_47951_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Medium |
| p1 | 15:13 | _rsv_49769_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 15:14 | _rsv_47951_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 15:14 | _rsv_49769_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 15:15 | _rsv_47951_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 15:15 | _rsv_49769_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 15:16 | _rsv_47951_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 15:17 | _rsv_49769_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 15:21 | _rsv_47952_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4957ms | Low |
| p1 | 15:26 | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 15:26 | _rsv_47956_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 15:29 | _rsv_47953_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 15:30 | _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 15:30 | _rsv_47956_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 15:33 | _rsv_47957_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 15:33 | _rsv_47958_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 15:37 | unknown_c652 | 0ms | Low |
| p1 | 15:38 | 魔击 | 0ms | Lethal |
| p1 | 15:40 | unknown_c652 | 0ms | Low |
| p1 | 15:41 | 魔击 | 0ms | Low |
| p1 | 15:42 | _rsv_47938_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4958ms | Low |
| p1 | 15:52 | _rsv_49743_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4282ms | Low |
| p1 | 15:56 | _rsv_47939_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 15:56 | _rsv_47940_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 15:56 | _rsv_47941_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 15:57 | _rsv_47947_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:02 | _rsv_47939_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 16:02 | _rsv_47941_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:02 | _rsv_47940_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 16:03 | _rsv_47940_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:08 | _rsv_47941_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 16:08 | _rsv_47939_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 16:08 | _rsv_47940_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 16:13 | _rsv_47936_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 3980ms | Low |
| p1 | 16:18 | _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 16:19 | _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:20 | _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:22 | unknown_c652 | 0ms | Low |
| p1 | 16:23 | 魔击 | 0ms | Lethal |
| p1 | 16:25 | unknown_c652 | 0ms | Low |
| p1 | 16:26 | 魔击 | 0ms | Low |
| p1 | 16:27 | _rsv_47931_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 3974ms | Low |
| p1 | 16:27 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4000ms | Low |
| p1 | 16:30 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 1473ms | Low |
| p1 | 16:31 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4000ms | Low |
| p1 | 16:32 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:32 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 1473ms | Low |
| p1 | 16:33 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:34 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4000ms | Low |
| p1 | 16:34 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:35 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 1475ms | Low |
| p1 | 16:35 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:36 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:36 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4000ms | Low |
| p1 | 16:37 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:37 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 1477ms | Low |
| p1 | 16:38 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:39 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4000ms | Low |
| p1 | 16:39 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:40 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 1474ms | Low |
| p1 | 16:40 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:41 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:41 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4000ms | Low |
| p1 | 16:42 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:43 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:43 | _rsv_47934_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4960ms | Low |
| p1 | 16:44 | _rsv_47932_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4000ms | Low |
| p1 | 16:44 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:45 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:46 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:47 | _rsv_47933_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 16:49 | _rsv_47935_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 16:53 | _rsv_47952_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4966ms | Low |
| p1 | 16:58 | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 16:58 | _rsv_47956_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | High |
| p1 | 17:01 | _rsv_47953_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 17:02 | _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 17:02 | _rsv_47956_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 17:05 | _rsv_47957_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 17:05 | _rsv_47958_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Low |
| p1 | 17:09 | unknown_c652 | 0ms | Low |
| p1 | 17:10 | 魔击 | 0ms | Medium |
| p1 | 17:12 | unknown_c652 | 0ms | Low |
| p1 | 17:13 | 魔击 | 0ms | Lethal |
| p1 | 17:15 | unknown_c652 | 0ms | Low |
| p1 | 17:16 | 魔击 | 0ms | Low |
| p1 | 17:17 | _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 9962ms | Lethal |
| p1 | 17:27 | _rsv_47927_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4963ms | Low |
| p1 | 17:27 | _rsv_47928_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4963ms | Low |
| p1 | 17:32 | _rsv_47927_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 5000ms | Low |
| p1 | 17:32 | _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 17:35 | _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 17:36 | _rsv_47927_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4962ms | Low |
| p1 | 17:36 | _rsv_47928_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4962ms | Low |
| p1 | 17:41 | _rsv_47927_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 5000ms | Low |
| p1 | 17:41 | _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 17:44 | _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 17:44 | _rsv_47927_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4962ms | Low |
| p1 | 17:44 | _rsv_47928_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4962ms | Low |
| p1 | 17:49 | _rsv_47927_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 5000ms | Low |
| p1 | 17:49 | _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 17:52 | _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 17:52 | _rsv_47927_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4964ms | Low |
| p1 | 17:52 | _rsv_47928_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 4964ms | Low |
| p1 | 17:57 | _rsv_47927_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 5000ms | Low |
| p1 | 17:57 | _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 0ms | Lethal |
| p1 | 18:02 | _rsv_47930_-1_4_0_0_SE2DC5B04_EE2DC5B04 | 26000ms | Low |
| p1 | 18:24 | 光芒 | 0ms | Low |
| p1 | 18:24 | 掠影的蔑视 | 0ms | Low |
| p1 | 18:25 | unknown_c61a | 0ms | Low |

## 战士（ai.war）

- 减伤条目 49，爆发窗口 19

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:10 | mit.self.rampart | 3.0s | 恶狠狠毁荡 |
| 0:10 | mit.self.bloodwhetting | 2.0s | 恶狠狠毁荡 |
| 0:20 | mit.self.vengeance | 3.0s | Attack |
| 0:43 | mit.party.reprisal | 3.0s | 波动炮 |
| 0:55 | mit.self.thrill | 2.5s | Attack |
| 1:41 | mit.self.rampart | 3.0s | 恶狠狠毁荡 |
| 2:08 | mit.party.reprisal | 3.0s | 制裁之光 |
| 2:35 | mit.self.thrill | 2.5s | Attack |
| 3:10 | mit.self.bloodwhetting | 2.0s | Attack |
| 3:36 | mit.self.rampart | 3.0s | 终末双腕 |
| 3:49 | mit.party.reprisal | 3.0s | 遗弃末世 |
| 4:20 | mit.self.vengeance | 3.0s | 咏唱危机·散碎 |
| 4:52 | mit.self.thrill | 2.5s | 咏唱危机·散碎 |
| 5:37 | mit.party.reprisal | 3.0s | 制裁之光 |
| 5:44 | mit.self.bloodwhetting | 2.0s | Attack |
| 6:11 | mit.self.rampart | 3.0s | 破坏之翼 |
| 7:15 | mit.self.bloodwhetting | 2.0s | Attack |
| 7:24 | mit.self.thrill | 2.5s | Attack |
| 7:42 | mit.ally.nascent_flash | 2.0s | Attack |
| 7:50 | mit.party.reprisal | 3.0s | _rsv_47859_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 7:59 | mit.self.rampart | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:18 | mit.self.vengeance | 3.0s | _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:08 | mit.self.thrill | 2.5s | Attack |
| 9:26 | mit.self.bloodwhetting | 2.0s | Attack |
| 9:39 | mit.party.reprisal | 3.0s | _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:56 | mit.self.rampart | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:56 | mit.self.bloodwhetting | 2.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:51 | mit.party.reprisal | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:32 | mit.self.rampart | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:35 | mit.self.thrill | 2.5s | Attack |
| 11:46 | mit.self.vengeance | 3.0s | _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:06 | mit.self.bloodwhetting | 2.0s | Attack |
| 12:20 | mit.party.reprisal | 3.0s | _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:50 | mit.party.shake_it_off | 3.0s | _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:16 | mit.self.rampart | 3.0s | Attack |
| 13:20 | mit.party.reprisal | 3.0s | _rsv_47897_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:20 | mit.self.bloodwhetting | 2.0s | _rsv_47899_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:38 | mit.self.thrill | 2.5s | Attack |
| 13:59 | mit.self.bloodwhetting | 2.0s | Attack |
| 15:01 | mit.party.reprisal | 3.0s | 魔击 |
| 15:04 | mit.self.rampart | 3.0s | 魔击 |
| 15:04 | mit.self.bloodwhetting | 2.0s | 魔击 |
| 15:26 | mit.self.vengeance | 3.0s | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 16:23 | mit.party.reprisal | 3.0s | 魔击 |
| 16:58 | mit.self.rampart | 3.0s | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 16:58 | mit.self.bloodwhetting | 2.0s | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:13 | mit.self.thrill | 2.5s | 魔击 |
| 17:32 | mit.party.shake_it_off | 3.0s | _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:35 | mit.party.reprisal | 3.0s | _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:20、14:05–14:20、15:05–15:20、16:05–16:20、17:05–17:20、18:05–18:20

职业攻略：[guides/ai.war.md](../guides/ai.war.md)

## 骑士（ai.pld）

- 减伤条目 103，爆发窗口 19

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:10 | mit.self.sentinel | 3.0s | 恶狠狠毁荡 |
| 0:10 | mit.self.sheltron | 3.0s | 恶狠狠毁荡 |
| 0:17 | mit.ally.intervention | 3.0s | Attack |
| 0:19 | mit.self.rampart | 3.0s | 恶狠狠毁荡 |
| 0:43 | mit.party.divine_veil | 3.0s | 波动炮 |
| 0:43 | mit.party.reprisal | 3.0s | 爆炸 |
| 0:55 | mit.ally.intervention | 3.0s | Attack |
| 0:58 | mit.party.passage_of_arms | 3.0s | 制裁之光 |
| 1:06 | mit.self.sheltron | 3.0s | 超驱动 |
| 1:33 | mit.ally.cover | 3.0s | 恶狠狠毁荡 |
| 1:33 | mit.ally.intervention | 3.0s | 恶狠狠毁荡 |
| 1:41 | mit.self.sheltron | 3.0s | 恶狠狠毁荡 |
| 1:50 | mit.self.rampart | 3.0s | Attack |
| 1:58 | mit.self.bulwark | 3.0s | Attack |
| 2:05 | mit.ally.intervention | 3.0s | Attack |
| 2:08 | mit.party.reprisal | 3.0s | 制裁之光 |
| 2:16 | mit.self.sentinel | 3.0s | 超驱动 |
| 2:16 | mit.self.sheltron | 3.0s | 超驱动 |
| 2:35 | mit.ally.intervention | 3.0s | Attack |
| 2:54 | mit.party.divine_veil | 3.0s | 圣母的神气 |
| 3:10 | mit.ally.intervention | 3.0s | Attack |
| 3:36 | mit.self.rampart | 3.0s | 终末双腕 |
| 3:36 | mit.self.sheltron | 3.0s | 终末双腕 |
| 3:42 | mit.ally.intervention | 3.0s | Attack |
| 3:49 | mit.party.reprisal | 3.0s | 遗弃末世 |
| 4:10 | mit.party.passage_of_arms | 3.0s | 咏唱危机·驱动 |
| 4:10 | mit.self.sheltron | 3.0s | 咏唱危机·散碎 |
| 4:20 | mit.ally.cover | 3.0s | 咏唱危机·波动 |
| 4:20 | mit.ally.intervention | 3.0s | 咏唱危机·散碎 |
| 4:31 | mit.party.divine_veil | 3.0s | 咏唱危机·驱动 |
| 4:41 | mit.self.sheltron | 3.0s | 咏唱危机·散碎 |
| 4:52 | mit.ally.intervention | 3.0s | 咏唱危机·散碎 |
| 5:13 | mit.self.sheltron | 3.0s | 咏唱危机·散碎 |
| 5:23 | mit.ally.intervention | 3.0s | 咏唱危机·波动 |
| 5:37 | mit.party.reprisal | 3.0s | 制裁之光 |
| 5:57 | mit.ally.intervention | 3.0s | Attack |
| 6:11 | mit.self.sentinel | 3.0s | 破坏之翼 |
| 6:11 | mit.self.sheltron | 3.0s | 破坏之翼 |
| 6:13 | mit.self.bulwark | 3.0s | 终末双腕 |
| 6:13 | mit.self.rampart | 3.0s | 终末双腕 |
| 7:15 | mit.self.sheltron | 3.0s | Attack |
| 7:16 | mit.ally.intervention | 3.0s | Attack |
| 7:18 | mit.ally.cover | 3.0s | Attack |
| 7:26 | mit.party.passage_of_arms | 3.0s | _rsv_47858_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 7:48 | mit.ally.intervention | 3.0s | Attack |
| 7:50 | mit.party.reprisal | 3.0s | _rsv_47859_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 7:59 | mit.self.rampart | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 7:59 | mit.self.sheltron | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:18 | mit.self.sentinel | 3.0s | _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:19 | mit.ally.intervention | 3.0s | Attack |
| 8:39 | mit.party.divine_veil | 3.0s | _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:50 | mit.ally.intervention | 3.0s | Attack |
| 8:58 | mit.self.sheltron | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:26 | mit.ally.intervention | 3.0s | Attack |
| 9:29 | mit.ally.cover | 3.0s | Attack |
| 9:39 | mit.party.reprisal | 3.0s | _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:48 | mit.self.bulwark | 3.0s | Attack |
| 9:54 | mit.party.passage_of_arms | 3.0s | _rsv_47851_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:56 | mit.self.rampart | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:56 | mit.self.sheltron | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:07 | mit.ally.intervention | 3.0s | Attack |
| 10:17 | mit.party.divine_veil | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:38 | mit.self.sentinel | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:38 | mit.self.sheltron | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:40 | mit.ally.intervention | 3.0s | Attack |
| 10:51 | mit.party.reprisal | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:25 | mit.self.sheltron | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:32 | mit.ally.intervention | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:32 | mit.self.rampart | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:46 | mit.ally.cover | 3.0s | _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:49 | mit.party.divine_veil | 3.0s | _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:06 | mit.self.sheltron | 3.0s | Attack |
| 12:17 | mit.ally.intervention | 3.0s | Attack |
| 12:20 | mit.party.reprisal | 3.0s | _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:31 | mit.party.passage_of_arms | 3.0s | _rsv_47904_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:39 | mit.self.sheltron | 3.0s | Attack |
| 12:43 | mit.self.sentinel | 3.0s | Attack |
| 12:57 | mit.ally.intervention | 3.0s | Attack |
| 13:16 | mit.self.rampart | 3.0s | Attack |
| 13:20 | mit.self.sheltron | 3.0s | _rsv_47899_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:20 | mit.party.divine_veil | 3.0s | _rsv_47897_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:22 | mit.self.bulwark | 3.0s | Attack |
| 13:33 | mit.party.reprisal | 3.0s | 扑腾腾究极 |
| 13:38 | mit.ally.intervention | 3.0s | Attack |
| 13:59 | mit.self.sheltron | 3.0s | Attack |
| 14:56 | mit.party.reprisal | 3.0s | _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 15:01 | mit.party.divine_veil | 3.0s | 魔击 |
| 15:04 | mit.self.sentinel | 3.0s | 魔击 |
| 15:04 | mit.self.sheltron | 3.0s | 魔击 |
| 15:26 | mit.self.rampart | 3.0s | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 15:30 | mit.ally.cover | 3.0s | _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 15:30 | mit.ally.intervention | 3.0s | _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 15:38 | mit.self.sheltron | 3.0s | 魔击 |
| 16:02 | mit.ally.intervention | 3.0s | _rsv_47940_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 16:08 | mit.self.sheltron | 3.0s | _rsv_47941_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 16:23 | mit.party.reprisal | 3.0s | 魔击 |
| 16:58 | mit.self.rampart | 3.0s | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 16:58 | mit.self.sheltron | 3.0s | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:05 | mit.ally.intervention | 3.0s | _rsv_47957_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:13 | mit.self.sentinel | 3.0s | 魔击 |
| 17:17 | mit.party.divine_veil | 3.0s | _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:32 | mit.party.reprisal | 3.0s | _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:35 | mit.party.passage_of_arms | 3.0s | _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:20、14:05–14:20、15:05–15:20、16:05–16:20、17:05–17:20、18:05–18:20

职业攻略：[guides/ai.pld.md](../guides/ai.pld.md)

## 白魔法师（ai.whm）

- 减伤条目 61，爆发窗口 10

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:10 | mit.ally.aquaveil | 2.5s | 恶狠狠毁荡 |
| 0:19 | mit.ally.benison | 2.5s | 恶狠狠毁荡 |
| 0:43 | mit.party.temperance | 3.0s | 波动炮 |
| 0:43 | mit.party.liturgy | 3.0s | 爆炸 |
| 0:58 | mit.party.plenary | 2.5s | 制裁之光 |
| 1:06 | mit.ally.benison | 2.5s | 超驱动 |
| 1:33 | mit.ally.aquaveil | 2.5s | 恶狠狠毁荡 |
| 1:41 | mit.ally.benison | 2.5s | 恶狠狠毁荡 |
| 2:08 | mit.party.plenary | 2.5s | 制裁之光 |
| 2:16 | mit.ally.benison | 2.5s | 超驱动 |
| 2:35 | mit.ally.aquaveil | 2.5s | Attack |
| 2:54 | mit.party.temperance | 3.0s | 圣母的神气 |
| 3:10 | mit.ally.benison | 2.5s | Attack |
| 3:36 | mit.ally.aquaveil | 2.5s | 终末双腕 |
| 3:49 | mit.party.liturgy | 3.0s | 遗弃末世 |
| 4:10 | mit.party.plenary | 2.5s | 咏唱危机·驱动 |
| 4:10 | mit.ally.benison | 2.5s | 咏唱危机·散碎 |
| 4:41 | mit.ally.benison | 2.5s | 咏唱危机·波动 |
| 4:41 | mit.ally.aquaveil | 2.5s | 咏唱危机·散碎 |
| 5:13 | mit.ally.benison | 2.5s | 咏唱危机·散碎 |
| 5:13 | mit.party.plenary | 2.5s | 咏唱危机·驱动 |
| 5:37 | mit.party.temperance | 3.0s | 制裁之光 |
| 6:11 | mit.ally.aquaveil | 2.5s | 破坏之翼 |
| 6:13 | mit.ally.benison | 2.5s | 终末双腕 |
| 7:15 | mit.ally.benison | 2.5s | Attack |
| 7:26 | mit.party.plenary | 2.5s | _rsv_47858_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 7:45 | mit.ally.benison | 2.5s | Attack |
| 7:50 | mit.party.temperance | 3.0s | _rsv_47859_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 7:59 | mit.ally.aquaveil | 2.5s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:18 | mit.ally.benison | 2.5s | _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:39 | mit.party.liturgy | 3.0s | _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:58 | mit.ally.benison | 2.5s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:29 | mit.ally.benison | 2.5s | Attack |
| 9:39 | mit.party.plenary | 2.5s | _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:54 | mit.party.temperance | 3.0s | _rsv_47851_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:56 | mit.ally.aquaveil | 2.5s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:07 | mit.ally.benison | 2.5s | Attack |
| 10:38 | mit.ally.benison | 2.5s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:51 | mit.party.plenary | 2.5s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:25 | mit.ally.aquaveil | 2.5s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:32 | mit.ally.benison | 2.5s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:46 | mit.party.liturgy | 3.0s | _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:06 | mit.ally.benison | 2.5s | Attack |
| 12:20 | mit.party.temperance | 3.0s | _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:31 | mit.party.plenary | 2.5s | _rsv_47904_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:39 | mit.ally.benison | 2.5s | Attack |
| 13:16 | mit.ally.benison | 2.5s | Attack |
| 13:20 | mit.ally.aquaveil | 2.5s | _rsv_47899_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:33 | mit.party.plenary | 2.5s | 扑腾腾究极 |
| 13:46 | mit.ally.benison | 2.5s | Attack |
| 14:56 | mit.party.plenary | 2.5s | _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 15:01 | mit.party.temperance | 3.0s | 魔击 |
| 15:04 | mit.ally.aquaveil | 2.5s | 魔击 |
| 15:26 | mit.ally.benison | 2.5s | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 15:56 | mit.party.plenary | 2.5s | _rsv_47941_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 16:02 | mit.ally.benison | 2.5s | _rsv_47940_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 16:23 | mit.party.liturgy | 3.0s | 魔击 |
| 16:58 | mit.ally.aquaveil | 2.5s | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:02 | mit.ally.benison | 2.5s | _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:17 | mit.party.temperance | 3.0s | _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:32 | mit.party.plenary | 2.5s | _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:05–14:20、16:05–16:20、18:05–18:20

职业攻略：[guides/ai.whm.md](../guides/ai.whm.md)

## 学者（ai.sch）

- 减伤条目 72，爆发窗口 10

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:10 | mit.ally.excogitation | 3.0s | 恶狠狠毁荡 |
| 0:19 | mit.ally.protraction | 3.0s | 恶狠狠毁荡 |
| 0:43 | mit.party.fey_illumination | 3.0s | 波动炮 |
| 0:43 | mit.party.sacred_soil | 3.0s | 爆炸 |
| 0:58 | mit.party.seraph | 3.0s | 制裁之光 |
| 1:06 | mit.ally.excogitation | 3.0s | 超驱动 |
| 1:28 | mit.party.sacred_soil | 3.0s | 重力弹 |
| 1:33 | mit.ally.protraction | 3.0s | 恶狠狠毁荡 |
| 1:59 | mit.party.seraphism | 3.0s | 连环环陷阱 |
| 2:08 | mit.party.sacred_soil | 3.0s | 制裁之光 |
| 2:16 | mit.ally.excogitation | 3.0s | 超驱动 |
| 2:35 | mit.ally.protraction | 3.0s | Attack |
| 2:48 | mit.party.expedient | 3.0s | 连环环陷阱 |
| 2:54 | mit.party.sacred_soil | 3.0s | 圣母的神气 |
| 2:54 | mit.party.fey_illumination | 3.0s | 睡魔的神气 |
| 3:36 | mit.ally.excogitation | 3.0s | 终末双腕 |
| 3:49 | mit.party.sacred_soil | 3.0s | 遗弃末世 |
| 4:10 | mit.party.seraph | 3.0s | 咏唱危机·驱动 |
| 4:10 | mit.ally.protraction | 3.0s | 咏唱危机·散碎 |
| 4:31 | mit.ally.excogitation | 3.0s | 咏唱危机·散碎 |
| 4:40 | mit.party.sacred_soil | 3.0s | 未来终结 |
| 4:52 | mit.party.expedient | 3.0s | 咏唱危机·驱动 |
| 5:13 | mit.ally.protraction | 3.0s | 咏唱危机·散碎 |
| 5:13 | mit.party.fey_illumination | 3.0s | 咏唱危机·驱动 |
| 5:23 | mit.ally.excogitation | 3.0s | 咏唱危机·波动 |
| 5:37 | mit.party.sacred_soil | 3.0s | 制裁之光 |
| 6:11 | mit.ally.excogitation | 3.0s | 破坏之翼 |
| 6:13 | mit.ally.protraction | 3.0s | 终末双腕 |
| 7:15 | mit.ally.protraction | 3.0s | Attack |
| 7:26 | mit.party.seraph | 3.0s | _rsv_47858_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 7:50 | mit.party.sacred_soil | 3.0s | _rsv_47859_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 7:59 | mit.ally.excogitation | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:18 | mit.ally.protraction | 3.0s | _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:39 | mit.party.sacred_soil | 3.0s | _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:58 | mit.ally.excogitation | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:26 | mit.party.sacred_soil | 3.0s | _rsv_47866_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:26 | mit.ally.protraction | 3.0s | Attack |
| 9:39 | mit.party.fey_illumination | 3.0s | _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:54 | mit.party.seraph | 3.0s | _rsv_47851_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:56 | mit.ally.excogitation | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:17 | mit.party.sacred_soil | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:22 | mit.party.seraphism | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:38 | mit.ally.protraction | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:51 | mit.party.sacred_soil | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:56 | mit.party.expedient | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:25 | mit.ally.excogitation | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:46 | mit.ally.protraction | 3.0s | _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:46 | mit.party.sacred_soil | 3.0s | _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:49 | mit.party.fey_illumination | 3.0s | _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:17 | mit.ally.excogitation | 3.0s | Attack |
| 12:20 | mit.party.seraph | 3.0s | _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:31 | mit.party.sacred_soil | 3.0s | _rsv_47904_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:06 | mit.party.expedient | 3.0s | _rsv_50069_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:16 | mit.ally.protraction | 3.0s | Attack |
| 13:20 | mit.ally.excogitation | 3.0s | _rsv_47899_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:20 | mit.party.sacred_soil | 3.0s | _rsv_47897_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:33 | mit.party.seraphism | 3.0s | 扑腾腾究极 |
| 14:12 | mit.party.sacred_soil | 3.0s | 扑腾腾究极 |
| 14:56 | mit.party.sacred_soil | 3.0s | _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 15:01 | mit.party.seraph | 3.0s | 魔击 |
| 15:04 | mit.ally.excogitation | 3.0s | 魔击 |
| 15:26 | mit.ally.protraction | 3.0s | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 15:56 | mit.ally.excogitation | 3.0s | _rsv_47939_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 16:23 | mit.party.sacred_soil | 3.0s | 魔击 |
| 16:58 | mit.party.sacred_soil | 3.0s | _rsv_47956_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 16:58 | mit.ally.excogitation | 3.0s | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:02 | mit.ally.protraction | 3.0s | _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:17 | mit.party.seraph | 3.0s | _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:32 | mit.party.fey_illumination | 3.0s | _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:35 | mit.party.sacred_soil | 3.0s | _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:41 | mit.party.seraphism | 3.0s | _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:44 | mit.party.expedient | 3.0s | _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:05–14:20、16:05–16:20、18:05–18:20

职业攻略：[guides/ai.sch.md](../guides/ai.sch.md)

## 武士（ai.sam）

- 减伤条目 38，爆发窗口 19

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.self.tengentsu | 2.0s | Attack |
| 0:19 | mit.self.tengentsu | 2.0s | 恶狠狠毁荡 |
| 0:41 | mit.self.tengentsu | 2.0s | Attack |
| 1:06 | mit.self.tengentsu | 2.0s | 超驱动 |
| 1:33 | mit.self.tengentsu | 2.0s | 恶狠狠毁荡 |
| 1:50 | mit.self.tengentsu | 2.0s | Attack |
| 2:16 | mit.self.tengentsu | 2.0s | 超驱动 |
| 2:35 | mit.self.tengentsu | 2.0s | Attack |
| 3:10 | mit.self.tengentsu | 2.0s | Attack |
| 3:36 | mit.party.feint | 3.0s | 终末双腕 |
| 3:42 | mit.self.tengentsu | 2.0s | Attack |
| 4:10 | mit.self.tengentsu | 2.0s | 咏唱危机·散碎 |
| 4:31 | mit.self.tengentsu | 2.0s | 咏唱危机·散碎 |
| 4:52 | mit.self.tengentsu | 2.0s | 咏唱危机·散碎 |
| 5:13 | mit.self.tengentsu | 2.0s | 咏唱危机·散碎 |
| 5:44 | mit.self.tengentsu | 2.0s | Attack |
| 6:13 | mit.self.tengentsu | 2.0s | 终末双腕 |
| 7:15 | mit.self.tengentsu | 2.0s | Attack |
| 7:33 | mit.self.tengentsu | 2.0s | Attack |
| 7:48 | mit.self.tengentsu | 2.0s | Attack |
| 8:18 | mit.self.tengentsu | 2.0s | _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:37 | mit.self.tengentsu | 2.0s | Attack |
| 8:58 | mit.self.tengentsu | 2.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:26 | mit.self.tengentsu | 2.0s | Attack |
| 9:41 | mit.self.tengentsu | 2.0s | Attack |
| 10:07 | mit.self.tengentsu | 2.0s | Attack |
| 10:38 | mit.self.tengentsu | 2.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:25 | mit.self.tengentsu | 2.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:46 | mit.self.tengentsu | 2.0s | _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:06 | mit.self.tengentsu | 2.0s | Attack |
| 12:25 | mit.self.tengentsu | 2.0s | Attack |
| 12:43 | mit.self.tengentsu | 2.0s | Attack |
| 13:16 | mit.self.tengentsu | 2.0s | Attack |
| 13:38 | mit.self.tengentsu | 2.0s | Attack |
| 13:59 | mit.self.tengentsu | 2.0s | Attack |
| 15:26 | mit.self.tengentsu | 2.0s | _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 15:56 | mit.self.tengentsu | 2.0s | _rsv_47939_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:02 | mit.self.tengentsu | 2.0s | _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:20、14:05–14:20、15:05–15:20、16:05–16:20、17:05–17:20、18:05–18:20

职业攻略：[guides/ai.sam.md](../guides/ai.sam.md)

## 诗人（ai.bard）

- 减伤条目 16，爆发窗口 10

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:43 | mit.party.troubadour | 3.0s | 波动炮 |
| 0:43 | mit.party.natures_minne | 3.0s | 爆炸 |
| 2:54 | mit.party.troubadour | 3.0s | 圣母的神气 |
| 2:54 | mit.party.natures_minne | 3.0s | 睡魔的神气 |
| 5:01 | mit.party.natures_minne | 3.0s | 未来终结 |
| 5:37 | mit.party.troubadour | 3.0s | 制裁之光 |
| 7:50 | mit.party.troubadour | 3.0s | _rsv_47859_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:39 | mit.party.natures_minne | 3.0s | _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:39 | mit.party.troubadour | 3.0s | _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:51 | mit.party.natures_minne | 3.0s | _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:46 | mit.party.troubadour | 3.0s | _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:20 | mit.party.troubadour | 3.0s | _rsv_47897_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 13:33 | mit.party.natures_minne | 3.0s | 扑腾腾究极 |
| 15:01 | mit.party.troubadour | 3.0s | 魔击 |
| 16:23 | mit.party.natures_minne | 3.0s | 魔击 |
| 17:17 | mit.party.troubadour | 3.0s | _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:25、12:05–12:25、14:05–14:24、16:05–16:25、18:05–18:25

职业攻略：[guides/ai.bard.md](../guides/ai.bard.md)

## 机工士（ai.mch）

- 减伤条目 17，爆发窗口 10

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:10 | mit.party.dismantle | 3.0s | 恶狠狠毁荡 |
| 0:43 | mit.party.tactician | 3.0s | 波动炮 |
| 2:16 | mit.party.dismantle | 3.0s | 超驱动 |
| 2:54 | mit.party.tactician | 3.0s | 圣母的神气 |
| 5:37 | mit.party.tactician | 3.0s | 制裁之光 |
| 6:11 | mit.party.dismantle | 3.0s | 破坏之翼 |
| 7:50 | mit.party.tactician | 3.0s | _rsv_47859_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:18 | mit.party.dismantle | 3.0s | _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:39 | mit.party.tactician | 3.0s | _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:38 | mit.party.dismantle | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:46 | mit.party.tactician | 3.0s | _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:39 | mit.party.dismantle | 3.0s | Attack |
| 13:20 | mit.party.tactician | 3.0s | _rsv_47897_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 15:01 | mit.party.tactician | 3.0s | 魔击 |
| 15:04 | mit.party.dismantle | 3.0s | 魔击 |
| 17:05 | mit.party.dismantle | 3.0s | _rsv_47957_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:17 | mit.party.tactician | 3.0s | _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:05–14:20、16:05–16:20、18:05–18:20

职业攻略：[guides/ai.mch.md](../guides/ai.mch.md)

## 黑魔法师（ai.blm）

- 减伤条目 17，爆发窗口 10

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:10 | mit.self.manaward | 3.0s | 恶狠狠毁荡 |
| 0:43 | mit.party.addle | 3.0s | 波动炮 |
| 2:16 | mit.self.manaward | 3.0s | 超驱动 |
| 2:54 | mit.party.addle | 3.0s | 圣母的神气 |
| 5:37 | mit.party.addle | 3.0s | 制裁之光 |
| 6:11 | mit.self.manaward | 3.0s | 破坏之翼 |
| 7:50 | mit.party.addle | 3.0s | _rsv_47859_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 8:18 | mit.self.manaward | 3.0s | _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 9:39 | mit.party.addle | 3.0s | _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 10:38 | mit.self.manaward | 3.0s | _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 11:46 | mit.party.addle | 3.0s | _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 12:39 | mit.self.manaward | 3.0s | Attack |
| 13:20 | mit.party.addle | 3.0s | _rsv_47897_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 15:01 | mit.party.addle | 3.0s | 魔击 |
| 15:04 | mit.self.manaward | 3.0s | 魔击 |
| 17:05 | mit.self.manaward | 3.0s | _rsv_47957_-1_4_0_0_SE2DC5B04_EE2DC5B04 |
| 17:17 | mit.party.addle | 3.0s | _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:25、12:05–12:25、14:05–14:24、16:05–16:25、18:05–18:25

职业攻略：[guides/ai.blm.md](../guides/ai.blm.md)