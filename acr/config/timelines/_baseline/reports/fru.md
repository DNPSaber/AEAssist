# 光暗未来绝境战（FRU）动态阶段与 v2 蒸馏报告

当前基准：[副本轴](../encounters/ultimate/fru.encounter.json) · [fru 规格](../../tools/specs/ultimate/fru.phases.json) · [样本与判据](../../tools/specs/ultimate/fru.replay.json) · [复跑步骤](../../tools/README.md)

## 重构前后对比（v1 基准 → v2 玩家响应蒸馏）

| 指标 | 重构前（v1） | 重构后（v2） | 说明 |
|---|---:|---:|---|
| 阶段数 | 7 | 7 | `p1`、`p2`、`p3`、`p3-end`、`p4`、`p4-end`、`p5`（含退场保护段） |
| 保留事件数 | 614（2 可跳过） | 161（0 可跳过） | 4 信号玩家响应蒸馏剔除 0 伤地板提示（剪枝率 73.8%） |
| 同步点数 | 59 | 59 | 阶段骨干同步点完整保留 |
| 关键机制/边界白名单 | — | 4 | `keepActions` 保留 `p2` `40259 光之泛滥`、`p3` `40265 地狱审判`、`p4` `40246 赋形`、`p5` `40328 失乐园` |
| 击退分类 | 未按玩家防击退校准（0） | 1（`40229 神圣之翼`） | 标为 `Knockback` 并附 `"knockback-immune-valid"` |
| 换坦标记（`"tank-swap"`） | 未区分 | 24 处 | 严格限定 `MedianPlayerHitCount <= 2` 与换坦响应信号 |
| `unknown_*` 未命名技能 | 49 | 16 | 仅保留 `p5` `40115 unknown_9cb3`（未编造名称） |
| 实体 `targets[]` | 空（`missing-data-id-17839`） | `[{ id: "boss", dataId: 17839, name: "Pandora" }]` | 消除 `missing-data-id-17839` 未决项 |
| `unresolved` 未决项 | 39（1 缺实体 + 38 时序不收敛） | 19（全为 `unconverged-timing`） | 仅余部分平 A/`罪雷` 时序方差提示 |
| L1/L2 校验 | — | `PASS`（0 Error, 0 Warning） | `validate --level=L2` 通过（`ScheduleHash: e47bc3a6d6a1190c`） |
| 全量历史回放 | 正常 24/24 · 漏读 96/96 | 正常 24/24 · 漏读 96/96（120/120 PASS） | `training` 9/9 + `holdout` 15/15，4 组屏蔽首读条均 24/24（`tolerance=500ms`） |

## 事件构成与 4 信号蒸馏摘要

- 样本来源：9 场 `training` 用于合成、15 场 `holdout` 用于独立验证（共 24 场，`cacheSchemaVersion = 2`）。
- v1 事件分布（共 614 条）：`Mechanic` 479、`Raidwide` 67、`TankBuster` 48、`MultiHit` 20、`Knockback` 0。
- v2 事件分布（共 161 条）：`TankBuster` 81（含 24 处 `"tank-swap"`）、`Raidwide` 62、`MultiHit` 13（含 `hits:2`/`hits:3`/`hits:4`/`hits:8` 折叠）、`Mechanic` 4（`keepActions` 显式保留）、`Knockback` 1（`p4` `40229 神圣之翼` `"knockback-immune-valid"`）。

## 动态阶段边界与独立回放（正常 24/24 + 漏读 96/96）

破坏者退场缺少可靠不可选中边沿，以霜之篡位者读条接续；双体最后一轮才使用低血量保护。每场按实测边界切段，备用读条按相对时距中位数校时。退场阈值是同一实例不可选中时的血量保护，不是单独的转场条件。

### fru · 合成 9 / 检查 15 / 确认 0（120/120 PASS）

旧轴在 9 条合成日志上最后均处于 `p1`。v2 新轴正常 24/24，逐一屏蔽主读条（`40191`、`40265`、`40246`、`40306`）漏读恢复 96/96（总计 120/120 `PASS`，`tolerance=500ms`）。下表为正常路径相对本段开战的入段范围，恢复等待按漏读路径实测，时钟误差为恢复瞬间最大绝对值。

| 节点 | 入段范围（秒） | 主读条或退场演员 | 备用读条 | 备用等待（秒） | 时钟误差（毫秒） |
|---|---:|---|---|---:|---:|
| p2 | 155.909–171.785 | 40191 | 40192 | 6.606–6.648 | 34 |
| p3 | 427.393–443.395 | 40265 | 40266 | 8.212–8.269 | 29 |
| p3-end | 588.637–605.024 | 退场 17831 | — | — | — |
| p4 | 599.253–615.649 | 40246 | 40237 | 14.185–14.232 | 35 |
| p4-end | 759.475–776.801 | 退场 17835 | — | — | — |
| p5 | 841.789–860.007 | 40306 | 40307 | 10.053–10.103 | 32 |

回放检查阶段顺序、入段时刻和阶段时钟，不验证每次伤害、读条可见性或真机帧。备用锚点出现前存在等待，错过的动作不应补发。

## 历史静态轴与职业草稿（已失效，勿部署）

- 版本：7.1　区域 65　副本 ID 1238
- 时长：18:45　事件：584
- 以下旧表仅供对照，不对应当前副本哈希；职业轴需要重新生成和验证。

| 段 | 时间 | 机制 | 读条 | 威胁 |
|---|---|---|---|---|
| p1 | 0:00 | unknown_9cb3 | 0ms | Medium |
| p1 | 0:00 | Attack | 0ms | High |
| p1 | 0:03 | unknown_9cb3 | 0ms | Low |
| p1 | 0:03 | Attack | 0ms | Low |
| p1 | 0:04 | 失乐园 | 21500ms | Low |
| p1 | 0:06 | 吸血深渊 | 0ms | Low |
| p1 | 0:08 | 暗影步 | 0ms | Low |
| p1 | 0:10 | 吸血深渊 | 0ms | Low |
| p1 | 0:11 | 暗影使者 | 0ms | Low |
| p1 | 0:12 | 暗影步 | 0ms | Low |
| p1 | 0:14 | 暗影使者 | 0ms | Low |
| p1 | 0:15 | 暴风破 | 0ms | High |
| p1 | 0:16 | 暗影锋 | 0ms | Low |
| p1 | 0:17 | 暴风破 | 0ms | Low |
| p1 | 0:17 | 罪雷 | 0ms | High |
| p1 | 0:19 | 暴风破 | 0ms | Low |
| p1 | 0:19 | 血溅 | 0ms | Low |
| p1 | 0:19 | 连锁爆印铭刻 | 4992ms | Lethal |
| p1 | 0:21 | 暴风破 | 0ms | Low |
| p1 | 0:21 | 掠影的蔑视 | 0ms | Low |
| p1 | 0:27 | Attack | 0ms | Lethal |
| p1 | 0:28 | unknown_9ced | 0ms | Low |
| p1 | 0:31 | 乐园绝技 | 3967ms | Low |
| p1 | 0:40 | 爆破领域 | 9996ms | Low |
| p1 | 0:40 | 爆印 | 0ms | Lethal |
| p1 | 0:49 | 爆破领域 | 0ms | Low |
| p1 | 0:50 | 罪暴雷 | 0ms | High |
| p1 | 0:50 | 爆破领域 | 10000ms | Low |
| p1 | 0:57 | 暴风破 | 0ms | High |
| p1 | 0:57 | 光轮召唤 | 6970ms | Low |
| p1 | 0:57 | 燃烧击 | 7991ms | Low |
| p1 | 0:57 | 雷燃爆 | 9679ms | Low |
| p1 | 0:59 | 暴风破 | 0ms | Low |
| p1 | 1:01 | 暴风破 | 0ms | Low |
| p1 | 1:03 | 暴风破 | 0ms | Low |
| p1 | 1:03 | 燃烧击 | 7985ms | Low |
| p1 | 1:03 | 火燃爆 | 9981ms | Low |
| p1 | 1:05 | 罪壤刺 | 9983ms | Low |
| p1 | 1:07 | 光炎 | 7985ms | Low |
| p1 | 1:15 | 罪壤刺 | 10000ms | Low |
| p1 | 1:15 | 光炎 | 8000ms | Low |
| p1 | 1:16 | 浮游拘束 | 0ms | Low |
| p1 | 1:18 | 急冲刺 | 0ms | Low |
| p1 | 1:19 | 罪炎 | 0ms | High |
| p1 | 1:22 | Attack | 0ms | Medium |
| p1 | 1:22 | 光焰圆光 | 4976ms | Lethal |
| p1 | 1:28 | Combined DoTs | 0ms | Medium |
| p1 | 1:28 | Bleeding | 0ms | High |
| p1 | 1:30 | Attack | 0ms | Medium |
| p1 | 1:34 | 罪壤断 | 9000ms | Low |
| p1 | 1:35 | 罪壤断 | 9000ms | Low |
| p1 | 1:39 | 罪壤断 | 5877ms | Low |
| p1 | 1:43 | 浮游拘束 | 0ms | Low |
| p1 | 1:44 | 罪壤断 | 9000ms | Low |
| p1 | 1:45 | 急冲刺 | 0ms | Low |
| p1 | 1:46 | 浮游拘束 | 0ms | Low |
| p1 | 1:47 | 急冲刺 | 0ms | Low |
| p1 | 1:47 | 罪烈焰 | 0ms | High |
| p1 | 1:48 | 罪雷 | 0ms | High |
| p1 | 1:48 | 弓形冲波 | 0ms | High |
| p1 | 1:48 | 浮游拘束 | 0ms | Low |
| p1 | 1:50 | 急冲刺 | 0ms | Low |
| p1 | 1:51 | 浮游拘束 | 0ms | Low |
| p1 | 1:52 | 罪烈焰 | 0ms | Low |
| p1 | 1:56 | Attack | 0ms | Medium |
| p1 | 1:57 | 光焰圆光 | 4981ms | Lethal |
| p1 | 2:04 | Combined DoTs | 0ms | Medium |
| p1 | 2:04 | Bleeding | 0ms | High |
| p1 | 2:04 | Attack | 0ms | Medium |
| p1 | 2:06 | 连锁爆印铭刻 | 4980ms | Lethal |
| p1 | 2:11 | 吸血深渊 | 0ms | Low |
| p1 | 2:13 | 暗影步 | 0ms | Low |
| p1 | 2:13 | unknown_9ced | 0ms | Low |
| p1 | 2:13 | Attack | 0ms | Lethal |
| p1 | 2:15 | 暗影使者 | 0ms | Low |
| p1 | 2:17 | 暗影锋 | 0ms | Low |
| p1 | 2:19 | 血溅 | 0ms | Low |
| p1 | 2:21 | 掠影的蔑视 | 0ms | Low |
| p1 | 2:27 | 爆印 | 0ms | Lethal |
| p1 | 2:47 | 四剑斩 | 4990ms | Lethal |
| p1 | 2:54 | 四剑斩 | 2495ms | Lethal |
| p1 | 3:00 | 攻撃 | 0ms | Medium |
| p1 | 3:02 | unknown_9cef | 0ms | Low |
| p1 | 3:03 | 攻撃 | 0ms | Low |
| p1 | 3:03 | 镜中显影 | 2987ms | Low |
| p1 | 3:08 | 钻石星尘 | 4997ms | Lethal |
| p1 | 3:16 | 冰柱冲击 | 9000ms | Low |
| p1 | 3:20 | 镰形回旋踢 | 5981ms | Low |
| p1 | 3:20 | 冰柱冲击 | 9000ms | Low |
| p1 | 3:23 | 光之海啸 | 0ms | High |
| p1 | 3:24 | 冰柱冲击 | 9000ms | Low |
| p1 | 3:24 | 冰石 | 0ms | High |
| p1 | 3:25 | 冰柱冲击 | 9000ms | Low |
| p1 | 3:26 | unknown_9cef | 0ms | Low |
| p1 | 3:27 | 冰针 | 5000ms | Low |
| p1 | 3:27 | 罪神圣 | 4983ms | Low |
| p1 | 3:29 | 天降一击 | 0ms | Low |
| p1 | 3:29 | 冰柱冲击 | 9000ms | Low |
| p1 | 3:30 | 冰针 | 5000ms | Low |
| p1 | 3:32 | 冰针 | 5000ms | Low |
| p1 | 3:33 | 罪神圣 | 0ms | High |
| p1 | 3:33 | 冰柱冲击 | 9000ms | Low |
| p1 | 3:34 | 罪神圣 | 0ms | Low |
| p1 | 3:36 | 罪神圣 | 0ms | Low |
| p1 | 3:37 | 罪神圣 | 0ms | Low |
| p1 | 3:41 | 冰霜护甲 | 0ms | Low |
| p1 | 3:41 | 闪光护甲 | 0ms | Low |
| p1 | 3:55 | 攻撃 | 0ms | Low |
| p1 | 3:56 | 神圣射线 | 4987ms | Low |
| p1 | 4:01 | 神圣射线 | 0ms | Lethal |
| p1 | 4:04 | 攻撃 | 0ms | Medium |
| p1 | 4:07 | 攻撃 | 0ms | Low |
| p1 | 4:07 | 镜中奇遇 | 2984ms | Low |
| p1 | 4:11 | 吸血深渊 | 0ms | Low |
| p1 | 4:13 | 攻撃 | 0ms | Low |
| p1 | 4:13 | 暗影步 | 0ms | Low |
| p1 | 4:15 | 暗影使者 | 0ms | Low |
| p1 | 4:16 | 攻撃 | 0ms | Low |
| p1 | 4:18 | 暗影锋 | 0ms | Low |
| p1 | 4:20 | 血溅 | 0ms | Low |
| p1 | 4:22 | 掠影的蔑视 | 0ms | Low |
| p1 | 4:24 | 连锁反射：镰形回旋踢 | 9991ms | Low |
| p1 | 4:25 | 攻撃 | 0ms | Low |
| p1 | 4:25 | 光之海啸 | 0ms | High |
| p1 | 4:28 | 攻撃 | 0ms | Low |
| p1 | 4:31 | 攻撃 | 0ms | Medium |
| p1 | 4:34 | 攻撃 | 0ms | Low |
| p1 | 4:34 | 连锁反射：镰形回旋踢 | 10000ms | Low |
| p1 | 4:35 | 光之海啸 | 0ms | High |
| p1 | 4:36 | 强放逐 | 4955ms | Low |
| p1 | 4:41 | 分裂强放逐 | 0ms | High |
| p1 | 4:42 | 攻撃 | 0ms | Medium |
| p1 | 4:44 | unknown_9cef | 0ms | Low |
| p1 | 4:45 | 攻撃 | 0ms | Low |
| p1 | 4:45 | 光之失控 | 4956ms | Lethal |
| p1 | 4:53 | 攻撃 | 0ms | Medium |
| p1 | 4:58 | 光流侵蚀 | 0ms | Medium |
| p1 | 5:00 | 光流侵蚀 | 0ms | Medium |
| p1 | 5:01 | 光流侵蚀 | 0ms | Low |
| p1 | 5:01 | 侵蚀光 | 0ms | Medium |
| p1 | 5:03 | 光流侵蚀 | 0ms | Low |
| p1 | 5:04 | 光流侵蚀 | 0ms | Low |
| p1 | 5:04 | 爆炸 | 5000ms | Low |
| p1 | 5:07 | 光爆 | 0ms | High |
| p1 | 5:08 | 爆炸 | 1962ms | Low |
| p1 | 5:09 | 爆炸 | 5000ms | Low |
| p1 | 5:12 | 爆炸 | 5000ms | Low |
| p1 | 5:16 | 侵蚀光 | 0ms | Medium |
| p1 | 5:22 | 攻撃 | 0ms | Medium |
| p1 | 5:22 | 光之海啸 | 4990ms | Low |
| p1 | 5:28 | 光之海啸 | 0ms | High |
| p1 | 5:30 | 攻撃 | 0ms | Medium |
| p1 | 5:33 | 攻撃 | 0ms | Low |
| p1 | 5:34 | unknown_9cef | 0ms | Low |
| p1 | 5:37 | 绝对零度 | 9976ms | Low |
| p1 | 5:47 | 绝对零度 | 0ms | Lethal |
| p1 | 5:49 | Combined DoTs | 0ms | Low |
| p1 | 5:50 | 寒波 | 0ms | Low |
| p1 | 5:50 | Deep Freeze | 0ms | Low |
| p1 | 6:13 | 光之泛滥 | 40000ms | Low |
| p1 | 6:15 | 吸血深渊 | 0ms | Low |
| p1 | 6:17 | 暗影步 | 0ms | Low |
| p1 | 6:18 | 罪冰封 | 3290ms | Low |
| p1 | 6:19 | 严冬风暴 | 3288ms | Low |
| p1 | 6:20 | 暗影使者 | 0ms | Low |
| p1 | 6:22 | 罪冰封 | 3300ms | Low |
| p1 | 6:22 | 暗影锋 | 0ms | Low |
| p1 | 6:23 | 严冬风暴 | 3300ms | Low |
| p1 | 6:24 | 罪冰封 | 3288ms | Low |
| p1 | 6:24 | 血溅 | 0ms | Low |
| p1 | 6:24 | 严冬风暴 | 3300ms | Low |
| p1 | 6:25 | 严冬风暴 | 3300ms | Low |
| p1 | 6:26 | 罪冰封 | 3300ms | Low |
| p1 | 6:26 | 严冬风暴 | 3300ms | Low |
| p1 | 6:27 | 罪冰封 | 3300ms | Low |
| p1 | 6:28 | 罪冰封 | 3286ms | Low |
| p1 | 6:28 | 严冬风暴 | 3300ms | Low |
| p1 | 6:28 | 严冬射线 | 0ms | Medium |
| p1 | 6:29 | 罪冰封 | 3300ms | Low |
| p1 | 6:31 | 罪冰封 | 3300ms | Low |
| p1 | 6:32 | 掠影的蔑视 | 0ms | Low |
| p1 | 6:33 | 罪冰封 | 3300ms | Low |
| p1 | 6:35 | 罪冰封 | 3300ms | Low |
| p1 | 6:36 | 罪冰封 | 3300ms | Low |
| p1 | 6:38 | 罪冰封 | 3300ms | Low |
| p1 | 6:40 | 罪冰封 | 3300ms | Low |
| p1 | 6:42 | 罪冰封 | 3300ms | Low |
| p1 | 6:43 | 罪冰封 | 3300ms | Low |
| p1 | 6:44 | 罪冰封 | 3300ms | Low |
| p1 | 6:45 | 罪冰封 | 3300ms | Low |
| p1 | 6:47 | 罪冰封 | 3300ms | Low |
| p1 | 6:49 | 罪冰封 | 3300ms | Low |
| p1 | 6:50 | 碎冰击 | 0ms | Low |
| p1 | 7:05 | 融合光波 | 0ms | Lethal |
| p1 | 7:19 | 地狱审判 | 3967ms | Low |
| p1 | 7:26 | unknown_9cb5 | 0ms | Low |
| p1 | 7:27 | 时间压缩·绝 | 9971ms | Lethal |
| p1 | 7:42 | 限速 | 5479ms | Low |
| p1 | 7:47 | 神速 | 0ms | Low |
| p1 | 7:47 | 减速 | 0ms | Low |
| p1 | 7:49 | 黑暗爆炎 | 0ms | Lethal |
| p1 | 7:49 | 黑暗神圣 | 0ms | High |
| p1 | 7:50 | 黑暗爆炎 | 0ms | Low |
| p1 | 7:50 | 罪熔毁 | 3967ms | Low |
| p1 | 7:54 | 罪熔毁 | 4000ms | High |
| p1 | 7:56 | 罪熔毁 | 0ms | Low |
| p1 | 7:58 | 罪熔毁 | 0ms | Low |
| p1 | 7:59 | 罪熔毁 | 0ms | Low |
| p1 | 7:59 | 黑暗爆炎 | 0ms | High |
| p1 | 7:59 | 黑暗神圣 | 0ms | High |
| p1 | 7:59 | 黑暗冰封 | 0ms | Low |
| p1 | 8:00 | 黑暗爆炎 | 0ms | High |
| p1 | 8:00 | 罪熔毁 | 3997ms | Low |
| p1 | 8:01 | 罪熔毁 | 0ms | Low |
| p1 | 8:02 | 罪熔毁 | 0ms | Low |
| p1 | 8:03 | 罪熔毁 | 0ms | Low |
| p1 | 8:04 | 罪熔毁 | 4000ms | High |
| p1 | 8:05 | 罪熔毁 | 0ms | Low |
| p1 | 8:07 | 罪熔毁 | 0ms | Low |
| p1 | 8:08 | 罪熔毁 | 0ms | Low |
| p1 | 8:09 | 罪熔毁 | 0ms | Low |
| p1 | 8:09 | 黑暗爆炎 | 0ms | Low |
| p1 | 8:09 | 黑暗神圣 | 0ms | Lethal |
| p1 | 8:10 | 罪熔毁 | 0ms | Low |
| p1 | 8:11 | 罪熔毁 | 3993ms | Low |
| p1 | 8:12 | 罪熔毁 | 0ms | Low |
| p1 | 8:13 | 罪熔毁 | 0ms | Low |
| p1 | 8:14 | 罪熔毁 | 0ms | Low |
| p1 | 8:15 | 罪熔毁 | 4000ms | High |
| p1 | 8:18 | 罪熔毁 | 0ms | Low |
| p1 | 8:19 | 罪熔毁 | 0ms | Low |
| p1 | 8:20 | 罪熔毁 | 0ms | Low |
| p1 | 8:21 | 罪熔毁 | 0ms | Low |
| p1 | 8:21 | 黑暗狂水 | 0ms | Medium |
| p1 | 8:21 | 暗炎喷发 | 0ms | Medium |
| p1 | 8:21 | 暗影之眼 | 0ms | Low |
| p1 | 8:22 | 罪熔毁 | 0ms | Low |
| p1 | 8:22 | 破盾一击 | 2986ms | Low |
| p1 | 8:23 | 罪熔毁 | 0ms | Low |
| p1 | 8:23 | 吸血深渊 | 0ms | Low |
| p1 | 8:24 | 罪熔毁 | 0ms | Low |
| p1 | 8:25 | 罪熔毁 | 0ms | Low |
| p1 | 8:26 | 破盾一击 | 0ms | High |
| p1 | 8:26 | 罪熔毁 | 0ms | Low |
| p1 | 8:28 | 暗影步 | 0ms | Low |
| p1 | 8:29 | Attack | 0ms | Medium |
| p1 | 8:29 | 脉冲星震波 | 4994ms | Lethal |
| p1 | 8:30 | 暗影使者 | 0ms | Low |
| p1 | 8:33 | 暗影锋 | 0ms | Low |
| p1 | 8:35 | 血溅 | 0ms | Low |
| p1 | 8:37 | Attack | 0ms | Low |
| p1 | 8:37 | 黑色光环 | 5256ms | Lethal |
| p1 | 8:45 | Attack | 0ms | Medium |
| p1 | 8:47 | 掠影的蔑视 | 0ms | Low |
| p1 | 8:48 | Attack | 0ms | Medium |
| p1 | 8:49 | 延迟咏唱·递进 | 1961ms | Low |
| p1 | 8:55 | 黑暗狂水 | 4989ms | Low |
| p1 | 9:00 | 黑暗狂水 | 0ms | Low |
| p1 | 9:01 | Attack | 0ms | Low |
| p1 | 9:03 | 启示 | 3966ms | Low |
| p1 | 9:08 | Attack | 0ms | Low |
| p1 | 9:09 | 碎灵一击 | 2990ms | Low |
| p1 | 9:10 | 黑暗狂水 | 0ms | Medium |
| p1 | 9:12 | 碎灵一击 | 0ms | Medium |
| p1 | 9:15 | unknown_9cb5 | 0ms | Low |
| p1 | 9:18 | 暗炎喷发 | 3963ms | Low |
| p1 | 9:21 | 启示 | 0ms | Low |
| p1 | 9:23 | 启示 | 0ms | Low |
| p1 | 9:23 | 暗炎喷发 | 0ms | Medium |
| p1 | 9:25 | 启示 | 0ms | Low |
| p1 | 9:26 | 暗夜舞蹈 | 4995ms | Low |
| p1 | 9:27 | 启示 | 0ms | Low |
| p1 | 9:29 | 启示 | 0ms | Low |
| p1 | 9:29 | 黑暗狂水 | 0ms | Medium |
| p1 | 9:31 | 启示 | 0ms | Low |
| p1 | 9:31 | 暗夜舞蹈 | 0ms | Lethal |
| p1 | 9:34 | 暗夜舞蹈 | 0ms | Low |
| p1 | 9:37 | Attack | 0ms | Medium |
| p1 | 9:38 | 黑暗狂水 | 0ms | High |
| p1 | 9:38 | 脉冲星震波 | 4995ms | Lethal |
| p1 | 9:45 | Attack | 0ms | Medium |
| p1 | 9:47 | 记忆终结 | 9987ms | Low |
| p1 | 9:57 | 记忆终结 | 0ms | Lethal |
| p1 | 10:11 | 赋形 | 2987ms | Low |
| p1 | 10:25 | 忘却的此岸 | 4991ms | Medium |
| p1 | 10:25 | 圣龙护甲 | 0ms | Low |
| p1 | 10:25 | 天光轮回 | 2495ms | Low |
| p1 | 10:28 | 天光轮回 | 2500ms | Low |
| p1 | 10:28 | 攻撃 | 0ms | Medium |
| p1 | 10:29 | 天光轮回 | 0ms | Low |
| p1 | 10:30 | 天光轮回 | 0ms | Low |
| p1 | 10:31 | 天光轮回 | 0ms | Low |
| p1 | 10:31 | 攻撃 | 0ms | Low |
| p1 | 10:32 | 天光轮回 | 0ms | Low |
| p1 | 10:33 | 天光轮回 | 0ms | Low |
| p1 | 10:33 | 吸血深渊 | 0ms | Low |
| p1 | 10:34 | unknown_9cb5 | 0ms | Low |
| p1 | 10:34 | unknown_9cef | 0ms | Low |
| p1 | 10:34 | 攻撃 | 0ms | Low |
| p1 | 10:35 | 光与暗的龙诗 | 4992ms | Lethal |
| p1 | 10:40 | 暗影步 | 0ms | Low |
| p1 | 10:42 | 暗影使者 | 0ms | Low |
| p1 | 10:43 | 光之波动 | 7978ms | Low |
| p1 | 10:44 | 暗影锋 | 0ms | Low |
| p1 | 10:46 | 血溅 | 0ms | Low |
| p1 | 10:51 | 侵蚀光 | 0ms | Low |
| p1 | 10:51 | 碎灵一击 | 2988ms | Low |
| p1 | 10:52 | 光之波动 | 0ms | High |
| p1 | 10:54 | 掠影的蔑视 | 0ms | Low |
| p1 | 10:54 | 碎灵一击 | 0ms | Medium |
| p1 | 10:57 | 真夜舞蹈 | 4997ms | Low |
| p1 | 10:59 | 黑暗狂水 | 0ms | Medium |
| p1 | 11:03 | 真夜舞蹈 | 0ms | Lethal |
| p1 | 11:04 | 忘却的此岸 | 4993ms | Medium |
| p1 | 11:06 | 真夜舞蹈 | 0ms | Lethal |
| p1 | 11:09 | 攻撃 | 0ms | Medium |
| p1 | 11:10 | unknown_9cb5 | 0ms | Low |
| p1 | 11:10 | unknown_9cef | 0ms | Low |
| p1 | 11:12 | 死亡轮回 | 3966ms | Low |
| p1 | 11:16 | 死亡轮回 | 0ms | High |
| p1 | 11:17 | 死亡轮回 | 0ms | Low |
| p1 | 11:19 | 死亡轮回 | 0ms | Low |
| p1 | 11:20 | 死亡轮回 | 0ms | Low |
| p1 | 11:20 | 无尽顿悟 | 5980ms | Low |
| p1 | 11:27 | 无尽顿悟 | 0ms | Lethal |
| p1 | 11:30 | unknown_9cb5 | 0ms | Low |
| p1 | 11:30 | unknown_9cef | 0ms | Low |
| p1 | 11:31 | 时间结晶 | 9990ms | Lethal |
| p1 | 11:42 | 忘却的此岸 | 4994ms | Medium |
| p1 | 11:46 | 限速 | 5482ms | Low |
| p1 | 11:51 | 神速 | 0ms | Low |
| p1 | 11:51 | 减速 | 0ms | Low |
| p1 | 11:52 | 巨漩涡 | 1474ms | Low |
| p1 | 11:53 | 巨漩涡 | 1500ms | Low |
| p1 | 11:54 | 黑暗狂水 | 0ms | Medium |
| p1 | 11:56 | 圣龙气息 | 0ms | High |
| p1 | 11:56 | 暗炎喷发 | 0ms | Medium |
| p1 | 11:56 | 黑暗冰封 | 0ms | High |
| p1 | 11:56 | 黑暗暴风 | 0ms | Lethal |
| p1 | 11:57 | 巨漩涡 | 1469ms | Low |
| p1 | 11:58 | unknown_9cef | 0ms | Low |
| p1 | 11:59 | 巨漩涡 | 1500ms | Low |
| p1 | 11:59 | 黑暗神圣 | 0ms | High |
| p1 | 12:00 | 光之巨浪 | 2986ms | Low |
| p1 | 12:01 | 圣龙气息 | 0ms | Lethal |
| p1 | 12:01 | unknown_9d34 | 0ms | Low |
| p1 | 12:02 | 巨漩涡 | 1470ms | Low |
| p1 | 12:03 | 光之巨浪 | 1961ms | Low |
| p1 | 12:04 | 巨漩涡 | 1500ms | Low |
| p1 | 12:05 | unknown_9cef | 0ms | Low |
| p1 | 12:05 | 光之巨浪 | 1962ms | Low |
| p1 | 12:06 | 光之巨浪 | 2988ms | Low |
| p1 | 12:07 | 光之巨浪 | 1962ms | Low |
| p1 | 12:09 | 光之巨浪 | 1960ms | Medium |
| p1 | 12:11 | 光之巨浪 | 1961ms | Medium |
| p1 | 12:13 | 寂灭 | 0ms | Medium |
| p1 | 12:13 | 光之巨浪 | 1962ms | Low |
| p1 | 12:16 | 碎灵一击 | 2987ms | Low |
| p1 | 12:17 | unknown_9cef | 0ms | Low |
| p1 | 12:18 | 神圣之翼 | 4682ms | Low |
| p1 | 12:19 | 碎灵一击 | 0ms | Medium |
| p1 | 12:24 | 神圣之翼 | 491ms | Medium |
| p1 | 12:26 | 神圣之翼 | 490ms | Low |
| p1 | 12:28 | 神圣之翼 | 489ms | Lethal |
| p1 | 12:33 | unknown_9cb5 | 0ms | Low |
| p1 | 12:33 | unknown_9cef | 0ms | Low |
| p1 | 12:34 | 死亡轮回 | 3967ms | Low |
| p1 | 12:39 | 死亡轮回 | 0ms | High |
| p1 | 12:40 | 死亡轮回 | 0ms | Low |
| p1 | 12:41 | 死亡轮回 | 0ms | Low |
| p1 | 12:41 | 忘却的此岸 | 4991ms | Medium |
| p1 | 12:42 | 死亡轮回 | 0ms | Low |
| p1 | 12:42 | 无尽顿悟 | 5971ms | Low |
| p1 | 12:49 | 无尽顿悟 | 0ms | Lethal |
| p1 | 13:00 | unknown_9d27 | 0ms | Low |
| p1 | 13:01 | unknown_9d28 | 0ms | Low |
| p1 | 14:10 | 吸血深渊 | 0ms | Low |
| p1 | 14:13 | unknown_9cb3 | 0ms | Medium |
| p1 | 14:14 | 光尘之剑 | 5970ms | Lethal |
| p1 | 14:18 | 暗影步 | 0ms | Low |
| p1 | 14:20 | 暗影使者 | 0ms | Low |
| p1 | 14:22 | 暗影锋 | 0ms | Low |
| p1 | 14:24 | unknown_9cb3 | 0ms | Medium |
| p1 | 14:24 | 血溅 | 0ms | Low |
| p1 | 14:24 | 暗之波动 | 7000ms | Low |
| p1 | 14:24 | 光之波动 | 7000ms | Low |
| p1 | 14:27 | unknown_9cb3 | 0ms | Medium |
| p1 | 14:28 | 暗之波动 | 2944ms | Low |
| p1 | 14:28 | 光之波动 | 2944ms | Low |
| p1 | 14:30 | unknown_9cb3 | 0ms | Low |
| p1 | 14:31 | 暗之波动 | 7000ms | Low |
| p1 | 14:31 | 光之波动 | 7000ms | Low |
| p1 | 14:32 | 暗之波动 | 2940ms | Low |
| p1 | 14:32 | 光之波动 | 2940ms | Low |
| p1 | 14:33 | 光之波动 | 0ms | Low |
| p1 | 14:33 | 暗之波动 | 0ms | Low |
| p1 | 14:33 | unknown_9cb3 | 0ms | Medium |
| p1 | 14:35 | 暗之波动 | 7000ms | Low |
| p1 | 14:35 | 光之波动 | 7000ms | Low |
| p1 | 14:36 | 掠影的蔑视 | 0ms | Low |
| p1 | 14:37 | unknown_9cb3 | 0ms | Low |
| p1 | 14:37 | 暗之波动 | 0ms | Low |
| p1 | 14:37 | 光之波动 | 0ms | Low |
| p1 | 14:39 | 死亡轮回 | 7974ms | Low |
| p1 | 14:39 | 暗之波动 | 7000ms | Low |
| p1 | 14:39 | 光之波动 | 7000ms | Low |
| p1 | 14:40 | 光之波动 | 0ms | Low |
| p1 | 14:41 | 光之波动 | 0ms | Low |
| p1 | 14:41 | 暗之波动 | 0ms | Low |
| p1 | 14:42 | 光之波动 | 0ms | Low |
| p1 | 14:42 | 暗之波动 | 0ms | Low |
| p1 | 14:43 | 光之波动 | 0ms | Low |
| p1 | 14:43 | 暗之波动 | 0ms | Low |
| p1 | 14:44 | 光之波动 | 0ms | Low |
| p1 | 14:44 | 暗之波动 | 0ms | Low |
| p1 | 14:45 | 暗之波动 | 0ms | Low |
| p1 | 14:46 | 光之波动 | 0ms | Low |
| p1 | 14:46 | 暗之波动 | 0ms | Low |
| p1 | 14:47 | 死亡轮回 | 0ms | Lethal |
| p1 | 14:48 | 暗之波动 | 0ms | Low |
| p1 | 14:48 | 光之波动 | 0ms | Low |
| p1 | 14:50 | 暗之波动 | 0ms | Low |
| p1 | 14:50 | 光之波动 | 0ms | Low |
| p1 | 14:51 | unknown_9cb3 | 0ms | Medium |
| p1 | 14:51 | 复乐园 | 3968ms | Low |
| p1 | 14:59 | 光与暗的孤翼 | 6870ms | Low |
| p1 | 15:06 | 爆炸 | 0ms | Medium |
| p1 | 15:06 | 光与暗的孤翼 | 0ms | Lethal |
| p1 | 15:07 | 光与暗的孤翼 | 0ms | Lethal |
| p1 | 15:09 | 爆炸 | 0ms | Medium |
| p1 | 15:09 | 光与暗的孤翼 | 0ms | Lethal |
| p1 | 15:10 | 光与暗的孤翼 | 0ms | Lethal |
| p1 | 15:13 | 爆炸 | 0ms | Low |
| p1 | 15:16 | unknown_9cb3 | 0ms | Medium |
| p1 | 15:19 | unknown_9cb3 | 0ms | Low |
| p1 | 15:20 | 星灵之剑 | 6469ms | Low |
| p1 | 15:27 | 光之波涛 | 491ms | High |
| p1 | 15:27 | 暗之波涛 | 491ms | High |
| p1 | 15:29 | 星灵之剑 | 2500ms | Low |
| p1 | 15:29 | 光之波涛 | 0ms | Low |
| p1 | 15:29 | 暗之波涛 | 0ms | Low |
| p1 | 15:31 | 光之波涛 | 489ms | High |
| p1 | 15:31 | 暗之波涛 | 489ms | High |
| p1 | 15:34 | 星灵之剑 | 2456ms | Low |
| p1 | 15:34 | 光之波涛 | 0ms | Low |
| p1 | 15:34 | 暗之波涛 | 0ms | Low |
| p1 | 15:36 | 光之波涛 | 491ms | High |
| p1 | 15:36 | 暗之波涛 | 491ms | High |
| p1 | 15:38 | 星灵之剑 | 2498ms | Low |
| p1 | 15:39 | 光之波涛 | 0ms | Low |
| p1 | 15:39 | 暗之波涛 | 0ms | Low |
| p1 | 15:41 | 光之波涛 | 493ms | High |
| p1 | 15:41 | 暗之波涛 | 493ms | High |
| p1 | 15:43 | 光之波涛 | 0ms | Low |
| p1 | 15:43 | 暗之波涛 | 0ms | Low |
| p1 | 15:44 | unknown_9cb3 | 0ms | Medium |
| p1 | 15:47 | unknown_9cb3 | 0ms | Low |
| p1 | 15:49 | 潘多拉魔盒 | 11966ms | Lethal |
| p1 | 16:07 | 暗之波动 | 7000ms | Low |
| p1 | 16:07 | 光之波动 | 7000ms | Low |
| p1 | 16:07 | 光尘之剑 | 5979ms | Lethal |
| p1 | 16:11 | 吸血深渊 | 0ms | Low |
| p1 | 16:17 | unknown_9cb3 | 0ms | Medium |
| p1 | 16:18 | 暗影步 | 0ms | Low |
| p1 | 16:18 | 光之波动 | 0ms | Low |
| p1 | 16:20 | unknown_9cb3 | 0ms | Medium |
| p1 | 16:20 | 暗影使者 | 0ms | Low |
| p1 | 16:21 | 暗之波动 | 2946ms | Low |
| p1 | 16:21 | 光之波动 | 2946ms | Low |
| p1 | 16:23 | 暗影锋 | 0ms | Low |
| p1 | 16:23 | unknown_9cb3 | 0ms | Medium |
| p1 | 16:24 | 暗之波动 | 7000ms | Low |
| p1 | 16:24 | 光之波动 | 7000ms | Low |
| p1 | 16:25 | 血溅 | 0ms | Low |
| p1 | 16:25 | 暗之波动 | 2940ms | Low |
| p1 | 16:25 | 光之波动 | 2940ms | Low |
| p1 | 16:26 | 光之波动 | 0ms | Low |
| p1 | 16:26 | 暗之波动 | 0ms | Low |
| p1 | 16:27 | unknown_9cb3 | 0ms | Medium |
| p1 | 16:28 | 暗之波动 | 7000ms | Low |
| p1 | 16:28 | 光之波动 | 7000ms | Low |
| p1 | 16:29 | 暗之波动 | 0ms | Low |
| p1 | 16:29 | 光之波动 | 0ms | Low |
| p1 | 16:30 | unknown_9cb3 | 0ms | Low |
| p1 | 16:30 | 光之波动 | 0ms | Low |
| p1 | 16:30 | 暗之波动 | 0ms | Low |
| p1 | 16:31 | 光之波动 | 0ms | Low |
| p1 | 16:31 | 暗之波动 | 0ms | Low |
| p1 | 16:32 | 死亡轮回 | 7971ms | Low |
| p1 | 16:32 | 暗之波动 | 7000ms | Low |
| p1 | 16:32 | 光之波动 | 7000ms | Low |
| p1 | 16:33 | 暗之波动 | 0ms | Low |
| p1 | 16:33 | 光之波动 | 0ms | Low |
| p1 | 16:34 | 光之波动 | 0ms | Low |
| p1 | 16:34 | 暗之波动 | 0ms | Low |
| p1 | 16:35 | 光之波动 | 0ms | Low |
| p1 | 16:35 | 暗之波动 | 0ms | Low |
| p1 | 16:36 | 掠影的蔑视 | 0ms | Low |
| p1 | 16:36 | 光之波动 | 0ms | Low |
| p1 | 16:36 | 暗之波动 | 0ms | Low |
| p1 | 16:37 | 光之波动 | 0ms | Low |
| p1 | 16:37 | 暗之波动 | 0ms | Low |
| p1 | 16:39 | 光之波动 | 0ms | Low |
| p1 | 16:39 | 暗之波动 | 0ms | Low |
| p1 | 16:40 | 死亡轮回 | 0ms | Lethal |
| p1 | 16:41 | 光之波动 | 0ms | Low |
| p1 | 16:41 | 暗之波动 | 0ms | Low |
| p1 | 16:43 | 光之波动 | 0ms | Low |
| p1 | 16:43 | 暗之波动 | 0ms | Low |
| p1 | 16:44 | unknown_9cb3 | 0ms | Medium |
| p1 | 16:45 | 暗之波动 | 0ms | Low |
| p1 | 16:47 | 光之波动 | 0ms | Low |
| p1 | 16:47 | unknown_9cb3 | 0ms | Low |
| p1 | 16:49 | 复乐园 | 3965ms | Low |
| p1 | 17:03 | 光与暗的孤翼 | 0ms | Lethal |
| p1 | 17:03 | 爆炸 | 0ms | Medium |
| p1 | 17:04 | 光与暗的孤翼 | 0ms | Lethal |
| p1 | 17:07 | 爆炸 | 0ms | Medium |
| p1 | 17:07 | 光与暗的孤翼 | 0ms | Lethal |
| p1 | 17:10 | 爆炸 | 0ms | Low |
| p1 | 17:12 | 星灵之剑 | 6497ms | Low |
| p1 | 17:19 | 光之波涛 | 491ms | High |
| p1 | 17:19 | 暗之波涛 | 491ms | High |
| p1 | 17:21 | 星灵之剑 | 2497ms | Low |
| p1 | 17:21 | 光之波涛 | 0ms | Low |
| p1 | 17:21 | 暗之波涛 | 0ms | Low |
| p1 | 17:23 | 光之波涛 | 491ms | High |
| p1 | 17:23 | 暗之波涛 | 491ms | High |
| p1 | 17:25 | 星灵之剑 | 2455ms | Low |
| p1 | 17:26 | 光之波涛 | 0ms | Low |
| p1 | 17:26 | 暗之波涛 | 0ms | Low |
| p1 | 17:28 | 光之波涛 | 492ms | High |
| p1 | 17:28 | 暗之波涛 | 492ms | High |
| p1 | 17:30 | 星灵之剑 | 2500ms | Low |
| p1 | 17:31 | 光之波涛 | 0ms | Low |
| p1 | 17:31 | 暗之波涛 | 0ms | Low |
| p1 | 17:33 | 光之波涛 | 490ms | High |
| p1 | 17:33 | 暗之波涛 | 490ms | High |
| p1 | 17:35 | 光之波涛 | 0ms | Low |
| p1 | 17:35 | 暗之波涛 | 0ms | Low |
| p1 | 17:35 | unknown_9cb3 | 0ms | Medium |
| p1 | 17:38 | 暗之波动 | 7000ms | Low |
| p1 | 17:38 | 光之波动 | 7000ms | Low |
| p1 | 17:38 | 光尘之剑 | 5977ms | Lethal |
| p1 | 17:47 | 暗之波动 | 0ms | Low |
| p1 | 17:48 | unknown_9cb3 | 0ms | Medium |
| p1 | 17:49 | 光之波动 | 0ms | Low |
| p1 | 17:51 | unknown_9cb3 | 0ms | Medium |
| p1 | 17:52 | 暗之波动 | 2987ms | Low |
| p1 | 17:52 | 光之波动 | 2987ms | Low |
| p1 | 17:54 | unknown_9cb3 | 0ms | Low |
| p1 | 17:55 | 暗之波动 | 7000ms | Low |
| p1 | 17:55 | 光之波动 | 7000ms | Low |
| p1 | 17:56 | 暗之波动 | 2986ms | Low |
| p1 | 17:56 | 光之波动 | 2986ms | Low |
| p1 | 17:57 | 光之波动 | 0ms | Low |
| p1 | 17:57 | 暗之波动 | 0ms | Low |
| p1 | 17:57 | unknown_9cb3 | 0ms | Medium |
| p1 | 17:58 | 暗之波动 | 0ms | Low |
| p1 | 17:59 | 暗之波动 | 7000ms | Low |
| p1 | 17:59 | 光之波动 | 7000ms | Low |
| p1 | 18:00 | 光之波动 | 0ms | Low |
| p1 | 18:00 | unknown_9cb3 | 0ms | Low |
| p1 | 18:01 | 暗之波动 | 7000ms | Low |
| p1 | 18:01 | 光之波动 | 7000ms | Low |
| p1 | 18:03 | 暗之波动 | 7000ms | Low |
| p1 | 18:03 | 光之波动 | 7000ms | Low |
| p1 | 18:03 | 死亡轮回 | 7989ms | Low |
| p1 | 18:05 | 吸血深渊 | 0ms | Low |
| p1 | 18:05 | 光之波动 | 0ms | Low |
| p1 | 18:05 | 暗之波动 | 0ms | Low |
| p1 | 18:07 | 光之波动 | 0ms | Low |
| p1 | 18:07 | 暗之波动 | 0ms | Low |
| p1 | 18:08 | 暗之波动 | 0ms | Low |
| p1 | 18:09 | 光之波动 | 0ms | Low |
| p1 | 18:09 | 暗之波动 | 0ms | Low |
| p1 | 18:10 | 暗之波动 | 0ms | Low |
| p1 | 18:11 | 死亡轮回 | 0ms | Lethal |
| p1 | 18:11 | 光之波动 | 0ms | Low |
| p1 | 18:12 | 光之波动 | 0ms | Low |
| p1 | 18:18 | 暗影步 | 0ms | Low |
| p1 | 18:21 | 暗影使者 | 0ms | Low |
| p1 | 18:23 | 暗影锋 | 0ms | Low |
| p1 | 18:25 | 血溅 | 0ms | Low |

## 战士（ai.war）

- 减伤条目 55，爆发窗口 20

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.party.reprisal | 0.8s | Attack |
| 0:03 | mit.self.thrill | 2.5s | Attack |
| 0:19 | mit.self.rampart | 3.0s | 连锁爆印铭刻 |
| 0:19 | mit.self.bloodwhetting | 2.0s | 连锁爆印铭刻 |
| 0:40 | mit.self.vengeance | 3.0s | 爆印 |
| 1:22 | mit.party.reprisal | 3.0s | 光焰圆光 |
| 1:22 | mit.self.bloodwhetting | 2.0s | Attack |
| 2:06 | mit.self.rampart | 3.0s | 连锁爆印铭刻 |
| 2:06 | mit.self.bloodwhetting | 2.0s | 连锁爆印铭刻 |
| 2:27 | mit.self.thrill | 2.5s | 爆印 |
| 3:00 | mit.self.vengeance | 3.0s | 攻撃 |
| 3:08 | mit.party.reprisal | 3.0s | 钻石星尘 |
| 3:55 | mit.ally.nascent_flash | 2.0s | 攻撃 |
| 4:13 | mit.self.thrill | 2.5s | 攻撃 |
| 4:25 | mit.party.reprisal | 3.0s | 光之海啸 |
| 4:42 | mit.self.rampart | 3.0s | 攻撃 |
| 4:45 | mit.party.shake_it_off | 3.0s | 光之失控 |
| 5:22 | mit.self.bloodwhetting | 2.0s | 攻撃 |
| 5:47 | mit.party.reprisal | 3.0s | 绝对零度 |
| 6:28 | mit.party.shake_it_off | 3.0s | 严冬射线 |
| 7:05 | mit.party.reprisal | 3.0s | 融合光波 |
| 7:49 | mit.self.rampart | 3.0s | 黑暗爆炎 |
| 7:49 | mit.self.bloodwhetting | 2.0s | 黑暗爆炎 |
| 7:59 | mit.self.vengeance | 3.0s | 黑暗爆炎 |
| 8:09 | mit.party.reprisal | 3.0s | 黑暗神圣 |
| 8:15 | mit.self.thrill | 2.5s | 罪熔毁 |
| 9:08 | mit.ally.nascent_flash | 2.0s | Attack |
| 9:31 | mit.self.rampart | 3.0s | 暗夜舞蹈 |
| 9:38 | mit.party.reprisal | 3.0s | 脉冲星震波 |
| 9:45 | mit.self.thrill | 2.5s | Attack |
| 9:57 | mit.party.shake_it_off | 3.0s | 记忆终结 |
| 10:28 | mit.self.bloodwhetting | 2.0s | 攻撃 |
| 11:03 | mit.self.rampart | 3.0s | 真夜舞蹈 |
| 11:03 | mit.self.bloodwhetting | 2.0s | 真夜舞蹈 |
| 11:16 | mit.self.vengeance | 3.0s | 死亡轮回 |
| 11:27 | mit.party.reprisal | 3.0s | 无尽顿悟 |
| 12:09 | mit.self.thrill | 2.5s | 光之巨浪 |
| 12:28 | mit.party.reprisal | 3.0s | 神圣之翼 |
| 12:39 | mit.self.bloodwhetting | 2.0s | 死亡轮回 |
| 12:49 | mit.party.shake_it_off | 3.0s | 无尽顿悟 |
| 14:13 | mit.self.bloodwhetting | 2.0s | unknown_9cb3 |
| 14:14 | mit.party.reprisal | 3.0s | 光尘之剑 |
| 14:27 | mit.self.vengeance | 3.0s | unknown_9cb3 |
| 14:51 | mit.self.thrill | 2.5s | unknown_9cb3 |
| 15:06 | mit.self.rampart | 3.0s | 光与暗的孤翼 |
| 15:06 | mit.self.bloodwhetting | 2.0s | 光与暗的孤翼 |
| 15:27 | mit.party.shake_it_off | 3.0s | 光之波涛 |
| 15:49 | mit.party.reprisal | 3.0s | 潘多拉魔盒 |
| 16:20 | mit.self.bloodwhetting | 2.0s | unknown_9cb3 |
| 17:03 | mit.self.rampart | 3.0s | 光与暗的孤翼 |
| 17:03 | mit.self.bloodwhetting | 2.0s | 光与暗的孤翼 |
| 17:35 | mit.self.bloodwhetting | 2.0s | unknown_9cb3 |
| 17:38 | mit.party.reprisal | 3.0s | 光尘之剑 |
| 17:51 | mit.self.vengeance | 3.0s | unknown_9cb3 |
| 18:11 | mit.party.shake_it_off | 3.0s | 死亡轮回 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:06–6:21、7:06–7:21、8:06–8:21、9:06–9:21、10:06–10:21、11:06–11:21、12:06–12:21、14:09–14:24、15:09–15:24、16:09–16:24、17:09–17:24、18:09–18:24

职业攻略：[guides/ai.war.md](../guides/ai.war.md)

## 骑士（ai.pld）

- 减伤条目 89，爆发窗口 20

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.party.passage_of_arms | 0.8s | Attack |
| 0:03 | mit.ally.intervention | 3.0s | Attack |
| 0:19 | mit.self.sentinel | 3.0s | 连锁爆印铭刻 |
| 0:19 | mit.self.sheltron | 3.0s | 连锁爆印铭刻 |
| 0:27 | mit.self.bulwark | 3.0s | Attack |
| 0:27 | mit.self.rampart | 3.0s | Attack |
| 0:40 | mit.ally.intervention | 3.0s | 爆印 |
| 0:50 | mit.party.reprisal | 3.0s | 罪暴雷 |
| 1:22 | mit.self.sheltron | 3.0s | Attack |
| 1:22 | mit.party.divine_veil | 3.0s | 光焰圆光 |
| 1:30 | mit.ally.intervention | 3.0s | Attack |
| 1:57 | mit.party.reprisal | 3.0s | 光焰圆光 |
| 2:06 | mit.self.rampart | 3.0s | 连锁爆印铭刻 |
| 2:06 | mit.self.sheltron | 3.0s | 连锁爆印铭刻 |
| 2:13 | mit.ally.intervention | 3.0s | Attack |
| 2:13 | mit.self.bulwark | 3.0s | Attack |
| 2:27 | mit.ally.cover | 3.0s | 爆印 |
| 2:27 | mit.self.sentinel | 3.0s | 爆印 |
| 2:47 | mit.ally.intervention | 3.0s | 四剑斩 |
| 2:47 | mit.self.sheltron | 3.0s | 四剑斩 |
| 3:08 | mit.party.divine_veil | 3.0s | 钻石星尘 |
| 3:55 | mit.self.bulwark | 3.0s | 攻撃 |
| 4:01 | mit.party.reprisal | 3.0s | 神圣射线 |
| 4:04 | mit.self.sheltron | 3.0s | 攻撃 |
| 4:13 | mit.ally.intervention | 3.0s | 攻撃 |
| 4:25 | mit.party.passage_of_arms | 3.0s | 光之海啸 |
| 4:28 | mit.ally.cover | 3.0s | 攻撃 |
| 4:31 | mit.self.sentinel | 3.0s | 攻撃 |
| 4:42 | mit.self.sheltron | 3.0s | 攻撃 |
| 4:45 | mit.party.divine_veil | 3.0s | 光之失控 |
| 4:53 | mit.self.rampart | 3.0s | 攻撃 |
| 5:22 | mit.self.sheltron | 3.0s | 攻撃 |
| 5:30 | mit.self.bulwark | 3.0s | 攻撃 |
| 5:47 | mit.party.reprisal | 3.0s | 绝对零度 |
| 7:05 | mit.party.divine_veil | 3.0s | 融合光波 |
| 7:27 | mit.party.reprisal | 3.0s | 时间压缩·绝 |
| 7:49 | mit.self.sentinel | 3.0s | 黑暗爆炎 |
| 7:49 | mit.self.sheltron | 3.0s | 黑暗爆炎 |
| 8:09 | mit.party.passage_of_arms | 3.0s | 黑暗神圣 |
| 8:15 | mit.ally.intervention | 3.0s | 罪熔毁 |
| 8:29 | mit.ally.cover | 3.0s | Attack |
| 8:29 | mit.party.reprisal | 3.0s | 脉冲星震波 |
| 8:37 | mit.self.rampart | 3.0s | 黑色光环 |
| 8:37 | mit.self.sheltron | 3.0s | 黑色光环 |
| 8:48 | mit.ally.intervention | 3.0s | Attack |
| 9:31 | mit.self.bulwark | 3.0s | 暗夜舞蹈 |
| 9:31 | mit.self.sheltron | 3.0s | 暗夜舞蹈 |
| 9:37 | mit.ally.intervention | 3.0s | Attack |
| 9:38 | mit.party.divine_veil | 3.0s | 脉冲星震波 |
| 9:57 | mit.party.reprisal | 3.0s | 记忆终结 |
| 10:28 | mit.self.sheltron | 3.0s | 攻撃 |
| 10:31 | mit.ally.intervention | 3.0s | 攻撃 |
| 10:35 | mit.party.passage_of_arms | 3.0s | 光与暗的龙诗 |
| 11:03 | mit.self.sentinel | 3.0s | 真夜舞蹈 |
| 11:03 | mit.self.sheltron | 3.0s | 真夜舞蹈 |
| 11:06 | mit.self.bulwark | 3.0s | 真夜舞蹈 |
| 11:06 | mit.self.rampart | 3.0s | 真夜舞蹈 |
| 11:09 | mit.ally.cover | 3.0s | 攻撃 |
| 11:16 | mit.ally.intervention | 3.0s | 死亡轮回 |
| 11:27 | mit.party.divine_veil | 3.0s | 无尽顿悟 |
| 11:31 | mit.party.reprisal | 3.0s | 时间结晶 |
| 11:56 | mit.ally.intervention | 3.0s | 黑暗冰封 |
| 12:01 | mit.self.sheltron | 3.0s | 圣龙气息 |
| 12:39 | mit.self.sheltron | 3.0s | 死亡轮回 |
| 12:41 | mit.party.passage_of_arms | 3.0s | 忘却的此岸 |
| 12:49 | mit.party.reprisal | 3.0s | 无尽顿悟 |
| 14:13 | mit.self.sheltron | 3.0s | unknown_9cb3 |
| 14:14 | mit.party.reprisal | 3.0s | 光尘之剑 |
| 14:27 | mit.ally.intervention | 3.0s | unknown_9cb3 |
| 14:47 | mit.party.divine_veil | 3.0s | 死亡轮回 |
| 15:06 | mit.self.sentinel | 3.0s | 光与暗的孤翼 |
| 15:06 | mit.self.sheltron | 3.0s | 光与暗的孤翼 |
| 15:07 | mit.self.rampart | 3.0s | 光与暗的孤翼 |
| 15:09 | mit.ally.cover | 3.0s | 光与暗的孤翼 |
| 15:09 | mit.ally.intervention | 3.0s | 光与暗的孤翼 |
| 15:49 | mit.party.reprisal | 3.0s | 潘多拉魔盒 |
| 16:07 | mit.party.passage_of_arms | 3.0s | 光尘之剑 |
| 16:20 | mit.self.sheltron | 3.0s | unknown_9cb3 |
| 16:23 | mit.ally.intervention | 3.0s | unknown_9cb3 |
| 16:40 | mit.party.divine_veil | 3.0s | 死亡轮回 |
| 17:03 | mit.self.rampart | 3.0s | 光与暗的孤翼 |
| 17:03 | mit.self.sheltron | 3.0s | 光与暗的孤翼 |
| 17:04 | mit.ally.intervention | 3.0s | 光与暗的孤翼 |
| 17:07 | mit.self.sentinel | 3.0s | 光与暗的孤翼 |
| 17:35 | mit.self.sheltron | 3.0s | unknown_9cb3 |
| 17:38 | mit.party.reprisal | 3.0s | 光尘之剑 |
| 17:51 | mit.ally.intervention | 3.0s | unknown_9cb3 |
| 17:57 | mit.ally.cover | 3.0s | unknown_9cb3 |
| 18:11 | mit.party.divine_veil | 3.0s | 死亡轮回 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:06–6:21、7:06–7:21、8:06–8:21、9:06–9:21、10:06–10:21、11:06–11:21、12:06–12:21、14:09–14:24、15:09–15:24、16:09–16:24、17:09–17:24、18:09–18:24

职业攻略：[guides/ai.pld.md](../guides/ai.pld.md)

## 白魔法师（ai.whm）

- 减伤条目 51，爆发窗口 12

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.party.plenary | 0.8s | Attack |
| 0:19 | mit.ally.aquaveil | 2.5s | 连锁爆印铭刻 |
| 0:27 | mit.ally.benison | 2.5s | Attack |
| 1:22 | mit.party.temperance | 3.0s | 光焰圆光 |
| 1:22 | mit.ally.benison | 2.5s | Attack |
| 1:47 | mit.party.plenary | 2.5s | 罪烈焰 |
| 1:57 | mit.party.liturgy | 3.0s | 光焰圆光 |
| 2:06 | mit.ally.aquaveil | 2.5s | 连锁爆印铭刻 |
| 2:13 | mit.ally.benison | 2.5s | Attack |
| 2:47 | mit.ally.benison | 2.5s | 四剑斩 |
| 3:08 | mit.party.plenary | 2.5s | 钻石星尘 |
| 3:55 | mit.ally.benison | 2.5s | 攻撃 |
| 4:01 | mit.party.temperance | 3.0s | 神圣射线 |
| 4:04 | mit.ally.aquaveil | 2.5s | 攻撃 |
| 4:31 | mit.ally.benison | 2.5s | 攻撃 |
| 4:45 | mit.party.plenary | 2.5s | 光之失控 |
| 5:22 | mit.ally.aquaveil | 2.5s | 攻撃 |
| 5:30 | mit.ally.benison | 2.5s | 攻撃 |
| 5:47 | mit.party.liturgy | 3.0s | 绝对零度 |
| 7:05 | mit.party.temperance | 3.0s | 融合光波 |
| 7:27 | mit.party.plenary | 2.5s | 时间压缩·绝 |
| 7:49 | mit.ally.aquaveil | 2.5s | 黑暗爆炎 |
| 7:59 | mit.ally.benison | 2.5s | 黑暗爆炎 |
| 8:29 | mit.party.plenary | 2.5s | 脉冲星震波 |
| 8:37 | mit.ally.benison | 2.5s | 黑色光环 |
| 9:29 | mit.party.plenary | 2.5s | 黑暗狂水 |
| 9:31 | mit.ally.aquaveil | 2.5s | 暗夜舞蹈 |
| 9:37 | mit.ally.benison | 2.5s | Attack |
| 9:38 | mit.party.temperance | 3.0s | 脉冲星震波 |
| 9:57 | mit.party.liturgy | 3.0s | 记忆终结 |
| 10:28 | mit.ally.benison | 2.5s | 攻撃 |
| 10:35 | mit.party.plenary | 2.5s | 光与暗的龙诗 |
| 11:03 | mit.ally.aquaveil | 2.5s | 真夜舞蹈 |
| 11:06 | mit.ally.benison | 2.5s | 真夜舞蹈 |
| 11:56 | mit.party.temperance | 3.0s | 黑暗暴风 |
| 12:01 | mit.ally.benison | 2.5s | 圣龙气息 |
| 12:28 | mit.party.plenary | 2.5s | 神圣之翼 |
| 12:39 | mit.ally.aquaveil | 2.5s | 死亡轮回 |
| 14:13 | mit.ally.benison | 2.5s | unknown_9cb3 |
| 14:14 | mit.party.temperance | 3.0s | 光尘之剑 |
| 14:47 | mit.party.liturgy | 3.0s | 死亡轮回 |
| 15:06 | mit.ally.aquaveil | 2.5s | 光与暗的孤翼 |
| 15:07 | mit.ally.benison | 2.5s | 光与暗的孤翼 |
| 15:49 | mit.party.plenary | 2.5s | 潘多拉魔盒 |
| 16:20 | mit.ally.benison | 2.5s | unknown_9cb3 |
| 16:40 | mit.party.temperance | 3.0s | 死亡轮回 |
| 17:03 | mit.ally.aquaveil | 2.5s | 光与暗的孤翼 |
| 17:04 | mit.ally.benison | 2.5s | 光与暗的孤翼 |
| 17:35 | mit.ally.benison | 2.5s | unknown_9cb3 |
| 17:38 | mit.party.plenary | 2.5s | 光尘之剑 |
| 18:11 | mit.party.liturgy | 3.0s | 死亡轮回 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:06–6:21、8:06–8:21、10:06–10:21、12:06–12:21、14:09–14:24、16:09–16:24、18:09–18:24

职业攻略：[guides/ai.whm.md](../guides/ai.whm.md)

## 学者（ai.sch）

- 减伤条目 64，爆发窗口 12

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.party.fey_illumination | 0.8s | Attack |
| 0:19 | mit.ally.excogitation | 3.0s | 连锁爆印铭刻 |
| 0:27 | mit.ally.protraction | 3.0s | Attack |
| 0:50 | mit.party.sacred_soil | 3.0s | 罪暴雷 |
| 1:22 | mit.party.seraph | 3.0s | 光焰圆光 |
| 1:48 | mit.party.seraphism | 3.0s | 弓形冲波 |
| 1:57 | mit.party.sacred_soil | 3.0s | 光焰圆光 |
| 2:06 | mit.ally.excogitation | 3.0s | 连锁爆印铭刻 |
| 2:13 | mit.ally.protraction | 3.0s | Attack |
| 2:54 | mit.ally.excogitation | 3.0s | 四剑斩 |
| 3:08 | mit.party.fey_illumination | 3.0s | 钻石星尘 |
| 3:33 | mit.party.expedient | 3.0s | 罪神圣 |
| 4:01 | mit.party.sacred_soil | 3.0s | 神圣射线 |
| 4:04 | mit.ally.excogitation | 3.0s | 攻撃 |
| 4:31 | mit.ally.protraction | 3.0s | 攻撃 |
| 4:35 | mit.party.sacred_soil | 3.0s | 光之海啸 |
| 4:45 | mit.party.seraph | 3.0s | 光之失控 |
| 4:53 | mit.ally.excogitation | 3.0s | 攻撃 |
| 5:16 | mit.party.sacred_soil | 3.0s | 侵蚀光 |
| 5:28 | mit.party.fey_illumination | 3.0s | 光之海啸 |
| 5:47 | mit.party.sacred_soil | 3.0s | 绝对零度 |
| 6:28 | mit.party.sacred_soil | 3.0s | 严冬射线 |
| 7:05 | mit.party.sacred_soil | 3.0s | 融合光波 |
| 7:27 | mit.party.seraph | 3.0s | 时间压缩·绝 |
| 7:49 | mit.ally.excogitation | 3.0s | 黑暗爆炎 |
| 7:54 | mit.party.sacred_soil | 3.0s | 罪熔毁 |
| 7:59 | mit.ally.protraction | 3.0s | 黑暗爆炎 |
| 8:09 | mit.party.fey_illumination | 3.0s | 黑暗神圣 |
| 8:29 | mit.party.sacred_soil | 3.0s | 脉冲星震波 |
| 8:37 | mit.ally.excogitation | 3.0s | 黑色光环 |
| 9:10 | mit.party.expedient | 3.0s | 黑暗狂水 |
| 9:31 | mit.ally.excogitation | 3.0s | 暗夜舞蹈 |
| 9:37 | mit.ally.protraction | 3.0s | Attack |
| 9:38 | mit.party.sacred_soil | 3.0s | 脉冲星震波 |
| 9:57 | mit.party.seraph | 3.0s | 记忆终结 |
| 10:35 | mit.party.fey_illumination | 3.0s | 光与暗的龙诗 |
| 10:52 | mit.party.sacred_soil | 3.0s | 光之波动 |
| 11:03 | mit.ally.excogitation | 3.0s | 真夜舞蹈 |
| 11:06 | mit.ally.protraction | 3.0s | 真夜舞蹈 |
| 11:27 | mit.party.sacred_soil | 3.0s | 无尽顿悟 |
| 11:31 | mit.party.seraphism | 3.0s | 时间结晶 |
| 11:56 | mit.party.expedient | 3.0s | 黑暗暴风 |
| 12:01 | mit.ally.excogitation | 3.0s | 圣龙气息 |
| 12:13 | mit.party.sacred_soil | 3.0s | 寂灭 |
| 12:28 | mit.party.seraph | 3.0s | 神圣之翼 |
| 12:39 | mit.ally.protraction | 3.0s | 死亡轮回 |
| 12:49 | mit.party.sacred_soil | 3.0s | 无尽顿悟 |
| 14:13 | mit.ally.excogitation | 3.0s | unknown_9cb3 |
| 14:14 | mit.party.sacred_soil | 3.0s | 光尘之剑 |
| 14:47 | mit.party.seraph | 3.0s | 死亡轮回 |
| 15:06 | mit.ally.excogitation | 3.0s | 光与暗的孤翼 |
| 15:07 | mit.ally.protraction | 3.0s | 光与暗的孤翼 |
| 15:16 | mit.party.sacred_soil | 3.0s | unknown_9cb3 |
| 15:27 | mit.party.seraphism | 3.0s | 光之波涛 |
| 15:44 | mit.party.expedient | 3.0s | unknown_9cb3 |
| 15:49 | mit.party.sacred_soil | 3.0s | 潘多拉魔盒 |
| 16:07 | mit.party.fey_illumination | 3.0s | 光尘之剑 |
| 16:40 | mit.party.sacred_soil | 3.0s | 死亡轮回 |
| 17:03 | mit.ally.excogitation | 3.0s | 光与暗的孤翼 |
| 17:04 | mit.ally.protraction | 3.0s | 光与暗的孤翼 |
| 17:19 | mit.party.seraph | 3.0s | 光之波涛 |
| 17:38 | mit.party.sacred_soil | 3.0s | 光尘之剑 |
| 17:51 | mit.ally.excogitation | 3.0s | unknown_9cb3 |
| 18:11 | mit.party.sacred_soil | 3.0s | 死亡轮回 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:06–6:21、8:06–8:21、10:06–10:21、12:06–12:21、14:09–14:24、16:09–16:24、18:09–18:24

职业攻略：[guides/ai.sch.md](../guides/ai.sch.md)

## 武士（ai.sam）

- 减伤条目 33，爆发窗口 20

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.self.tengentsu | 2.0s | Attack |
| 0:27 | mit.self.tengentsu | 2.0s | Attack |
| 1:22 | mit.self.tengentsu | 2.0s | Attack |
| 1:56 | mit.self.tengentsu | 2.0s | Attack |
| 2:13 | mit.self.tengentsu | 2.0s | Attack |
| 2:47 | mit.self.tengentsu | 2.0s | 四剑斩 |
| 3:55 | mit.self.tengentsu | 2.0s | 攻撃 |
| 4:04 | mit.party.feint | 3.0s | 攻撃 |
| 4:13 | mit.self.tengentsu | 2.0s | 攻撃 |
| 4:31 | mit.self.tengentsu | 2.0s | 攻撃 |
| 4:53 | mit.self.tengentsu | 2.0s | 攻撃 |
| 5:22 | mit.self.tengentsu | 2.0s | 攻撃 |
| 7:59 | mit.self.tengentsu | 2.0s | 黑暗爆炎 |
| 8:15 | mit.self.tengentsu | 2.0s | 罪熔毁 |
| 8:37 | mit.self.tengentsu | 2.0s | 黑色光环 |
| 9:01 | mit.self.tengentsu | 2.0s | Attack |
| 9:31 | mit.party.feint | 3.0s | 暗夜舞蹈 |
| 9:37 | mit.self.tengentsu | 2.0s | Attack |
| 10:28 | mit.self.tengentsu | 2.0s | 攻撃 |
| 11:03 | mit.party.feint | 3.0s | 真夜舞蹈 |
| 11:06 | mit.self.tengentsu | 2.0s | 真夜舞蹈 |
| 12:01 | mit.self.tengentsu | 2.0s | 圣龙气息 |
| 12:19 | mit.self.tengentsu | 2.0s | 碎灵一击 |
| 14:13 | mit.self.tengentsu | 2.0s | unknown_9cb3 |
| 14:33 | mit.self.tengentsu | 2.0s | unknown_9cb3 |
| 14:51 | mit.self.tengentsu | 2.0s | unknown_9cb3 |
| 15:06 | mit.party.feint | 3.0s | 光与暗的孤翼 |
| 15:07 | mit.self.tengentsu | 2.0s | 光与暗的孤翼 |
| 16:20 | mit.self.tengentsu | 2.0s | unknown_9cb3 |
| 17:03 | mit.party.feint | 3.0s | 光与暗的孤翼 |
| 17:04 | mit.self.tengentsu | 2.0s | 光与暗的孤翼 |
| 17:35 | mit.self.tengentsu | 2.0s | unknown_9cb3 |
| 17:51 | mit.self.tengentsu | 2.0s | unknown_9cb3 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:06–6:21、7:06–7:21、8:06–8:21、9:06–9:21、10:06–10:21、11:06–11:21、12:06–12:21、14:09–14:24、15:09–15:24、16:09–16:24、17:09–17:24、18:09–18:24

职业攻略：[guides/ai.sam.md](../guides/ai.sam.md)

## 诗人（ai.bard）

- 减伤条目 16，爆发窗口 12

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 1:22 | mit.party.troubadour | 3.0s | 光焰圆光 |
| 1:57 | mit.party.natures_minne | 3.0s | 光焰圆光 |
| 3:08 | mit.party.troubadour | 3.0s | 钻石星尘 |
| 4:01 | mit.party.natures_minne | 3.0s | 神圣射线 |
| 4:45 | mit.party.troubadour | 3.0s | 光之失控 |
| 7:05 | mit.party.troubadour | 3.0s | 融合光波 |
| 7:27 | mit.party.natures_minne | 3.0s | 时间压缩·绝 |
| 9:38 | mit.party.troubadour | 3.0s | 脉冲星震波 |
| 9:57 | mit.party.natures_minne | 3.0s | 记忆终结 |
| 11:27 | mit.party.troubadour | 3.0s | 无尽顿悟 |
| 12:28 | mit.party.natures_minne | 3.0s | 神圣之翼 |
| 14:14 | mit.party.troubadour | 3.0s | 光尘之剑 |
| 14:47 | mit.party.natures_minne | 3.0s | 死亡轮回 |
| 15:49 | mit.party.troubadour | 3.0s | 潘多拉魔盒 |
| 17:38 | mit.party.troubadour | 3.0s | 光尘之剑 |
| 18:11 | mit.party.natures_minne | 3.0s | 死亡轮回 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:06–6:26、8:06–8:26、10:06–10:26、12:06–12:26、14:09–14:29、16:09–16:29、18:09–18:29

职业攻略：[guides/ai.bard.md](../guides/ai.bard.md)

## 机工士（ai.mch）

- 减伤条目 16，爆发窗口 12

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:19 | mit.party.dismantle | 3.0s | 连锁爆印铭刻 |
| 1:22 | mit.party.tactician | 3.0s | 光焰圆光 |
| 2:27 | mit.party.dismantle | 3.0s | 爆印 |
| 3:08 | mit.party.tactician | 3.0s | 钻石星尘 |
| 4:31 | mit.party.dismantle | 3.0s | 攻撃 |
| 4:45 | mit.party.tactician | 3.0s | 光之失控 |
| 7:05 | mit.party.tactician | 3.0s | 融合光波 |
| 7:49 | mit.party.dismantle | 3.0s | 黑暗爆炎 |
| 9:38 | mit.party.tactician | 3.0s | 脉冲星震波 |
| 11:03 | mit.party.dismantle | 3.0s | 真夜舞蹈 |
| 11:27 | mit.party.tactician | 3.0s | 无尽顿悟 |
| 14:14 | mit.party.tactician | 3.0s | 光尘之剑 |
| 15:06 | mit.party.dismantle | 3.0s | 光与暗的孤翼 |
| 15:49 | mit.party.tactician | 3.0s | 潘多拉魔盒 |
| 17:07 | mit.party.dismantle | 3.0s | 光与暗的孤翼 |
| 17:38 | mit.party.tactician | 3.0s | 光尘之剑 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:06–6:21、8:06–8:21、10:06–10:21、12:06–12:21、14:09–14:24、16:09–16:24、18:09–18:24

职业攻略：[guides/ai.mch.md](../guides/ai.mch.md)

## 黑魔法师（ai.blm）

- 减伤条目 14，爆发窗口 12

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:19 | mit.self.manaward | 3.0s | 连锁爆印铭刻 |
| 1:22 | mit.party.addle | 3.0s | 光焰圆光 |
| 2:27 | mit.self.manaward | 3.0s | 爆印 |
| 3:08 | mit.party.addle | 3.0s | 钻石星尘 |
| 4:31 | mit.self.manaward | 3.0s | 攻撃 |
| 4:45 | mit.party.addle | 3.0s | 光之失控 |
| 7:05 | mit.party.addle | 3.0s | 融合光波 |
| 7:49 | mit.self.manaward | 3.0s | 黑暗爆炎 |
| 9:38 | mit.party.addle | 3.0s | 脉冲星震波 |
| 11:03 | mit.self.manaward | 3.0s | 真夜舞蹈 |
| 11:27 | mit.party.addle | 3.0s | 无尽顿悟 |
| 15:06 | mit.self.manaward | 3.0s | 光与暗的孤翼 |
| 15:49 | mit.party.addle | 3.0s | 潘多拉魔盒 |
| 17:07 | mit.self.manaward | 3.0s | 光与暗的孤翼 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:06–6:26、8:06–8:26、10:06–10:26、12:06–12:26、14:09–14:29、16:09–16:29、18:09–18:29

职业攻略：[guides/ai.blm.md](../guides/ai.blm.md)