# 欧米茄绝境验证战（TOP）动态阶段与 v2 蒸馏报告

当前基准：[副本轴](../encounters/ultimate/top.encounter.json) · [阶段规格](../../tools/specs/ultimate/top.phases.json) · [独立判据与样本](../../tools/specs/ultimate/top.replay.json) · [复跑步骤](../../tools/README.md)。

## 重构前后对比（v1 基准 → v2 4 信号玩家响应蒸馏）

| 指标 | 重构前（v1） | 重构后（v2） | 说明 |
|---|---:|---:|---|
| 阶段数 | 10（7 主段 + 3 退场） | 10（7 主段 + 3 退场） | 阶段图与转场触发器保持不变 |
| 保留事件数 | 470（4 可跳过） | 120（3 可跳过） | 4 信号玩家响应蒸馏剔除无承伤/无防御噪声（剪枝率 74.5%） |
| 同步点数 | 54 | 54 | 保持主/备锚点与阶段内关键读条同步 |
| 停手窗数 | 9 | 9 | `p1-end`、`p2`、`p2-end`、`p3-end`、`p4`、`p5`、`p6`（3 段） |
| `unknown_*` 未命名技能 | 51 | 0 | 4 信号蒸馏自动滤除全部未命名无伤占位读条 |
| 换坦标记（`"tank-swap"`） | 0 | 21 | 严格限定 `MedianPlayerHitCount <= 2` 与 `TankSwapRate >= 0.35` |
| 实体 `targets[]` | 空（`missing-data-id-15720`） | `[{ id: "boss", dataId: 15720, name: "Omega-M" }]` | v2 分析补齐主实体映射（消除缺失实体未决项） |
| `unresolved` 未决项 | 10（1 缺实体 + 9 时序不收敛） | 13（均为 `unconverged-timing`） | `p3` 平 A/补丁（8）、`p5` 平 A（1）、`p7` 闪光风（4）；缺实体已清零 |
| L1/L2 校验 | 通过 | `PASS`（0 Error, 0 Warning） | `validate --level=L2` 通过（`ScheduleHash: 29a5d731e61be709`） |

## 事件构成与 4 信号蒸馏摘要

- 样本来源：9 场 `training` 用于合成，6 场 `holdout` 独立检查（受 FFLogs 限流，未补齐原计划 15 份），均含 `v2` 玩家防御/减伤/挑衅退避施法流（`hasPlayerResponseTelemetry = true`）。
- 事件分布（共 120 条）：`TankBuster` 79（含 21 处 `"tank-swap"` 死刑/平 A 与 `p7` 末段 16s 狂暴 `31648 代码：＊能＊` `Lethal`）、`Raidwide` 29（含 `p2` `31524 宇宙记忆`、`p3` `31573 你好，世界` / `31588 严重错误`、`p4` `31612 蓝屏`、`p5` `31624`、`p6` `32788` / `32789`、`p7` `31649` / `31670 魔数` 等）、`MultiHit` 12、`Knockback` 0、`Mechanic` 0。
- 阶段边界与退场：双体后等待你好世界；分离巨体第一次退场后的波动炮段，再以太阳射线进入第五阶段。每场按实测边界切段，备用读条按相对时距中位数校时。退场阈值是同一实例不可选中时的血量保护，不是单独的转场条件。

## 全量独立回放（15/15 正常 + 90/90 屏蔽首读条，总计 105/105 PASS）

旧轴在 9 条合成日志上最后均处于 `p1`。v2 副本轴在 `replay-baselines.py`（`tolerance=500ms`）下正常轨迹 `9/9`（training）+ `6/6`（holdout）= `15/15`，逐一漏读 `54/54`（training）+ `36/36`（holdout）= `90/90`。下表为正常路径相对本段开战的入段范围，恢复等待按漏读路径实测，入段误差均为 `0 ms`，时钟误差为恢复瞬间最大绝对值。

| 节点 | 入段范围（秒） | 主读条或退场演员 | 备用读条 | 备用等待（秒） | 训练 / 保留 | 时钟误差（毫秒） |
|---|---:|---|---|---:|---:|---:|
| p1-end | 115.547–126.633 | 退场 15708 | — | — | 9/9 · 6/6 | — |
| p2 | 120.136–131.218 | 31552 | 32362 | 6.140–6.177 | 9/9 · 6/6 | 27 |
| p2-end | 250.329–273.736 | 退场 15712 | — | — | 9/9 · 6/6 | — |
| p3 | 286.970–310.395 | 31573 | 31599 | 19.152–19.203 | 9/9 · 6/6 | 39 |
| p3-end | 424.895–458.574 | 退场 15717 | — | — | 9/9 · 6/6 | — |
| p4 | 441.397–475.113 | 31617 | 31616 | 5.046–5.088 | 9/9 · 6/6 | 32 |
| p5 | 506.809–540.390 | 33196 | 31624 | 16.494–16.775 | 9/9 · 6/6 | 230 |
| p6 | 605.769–639.619 | 32788 | 31603 | 18.307–18.380 | 9/9 · 6/6 | 45 |
| p7 | 851.596–885.240 | 31649 | 31650 | 14.291–14.421 | 9/9 · 6/6 | 73 |

回放检查阶段顺序、入段时刻和阶段时钟，不验证每次伤害、读条可见性或真机帧。备用锚点出现前存在等待，错过的动作不应补发。

## 历史静态轴与职业草稿（已失效，勿部署）

- 版本：6.3　区域 59　副本 ID 1122
- 时长：19:03　事件：497
- 以下旧表仅供对照，不对应当前副本哈希；职业轴需要重新生成和验证。

| 段 | 时间 | 机制 | 读条 | 威胁 |
|---|---|---|---|---|
| p1 | 0:00 | 代码：＊能＊ | 16000ms | Lethal |
| p1 | 0:01 | 暗影使者 | 0ms | Low |
| p1 | 0:03 | attack | 0ms | Low |
| p1 | 0:05 | 月影雷兽牙 | 0ms | Low |
| p1 | 0:06 | 吸血深渊 | 0ms | Low |
| p1 | 0:06 | attack | 0ms | Low |
| p1 | 0:08 | 暗影步 | 0ms | Low |
| p1 | 0:08 | 精雕怒斩 | 0ms | Low |
| p1 | 0:10 | 暗影使者 | 0ms | Low |
| p1 | 0:10 | 循环程序 | 3967ms | Low |
| p1 | 0:12 | 暗影锋 | 0ms | Low |
| p1 | 0:14 | 血溅 | 0ms | Low |
| p1 | 0:17 | 精雕怒斩 | 0ms | Low |
| p1 | 0:17 | attack | 0ms | Medium |
| p1 | 0:21 | 冲击波 | 7880ms | Low |
| p1 | 0:29 | 清除记忆污染S | 0ms | Medium |
| p1 | 0:29 | 冲击波 | 0ms | Lethal |
| p1 | 0:38 | 清除记忆污染S | 0ms | Medium |
| p1 | 0:38 | 冲击波 | 0ms | Lethal |
| p1 | 0:47 | 清除记忆污染S | 0ms | Medium |
| p1 | 0:47 | 冲击波 | 0ms | Lethal |
| p1 | 0:56 | 冲击波 | 0ms | Lethal |
| p1 | 0:56 | 清除记忆污染S | 0ms | Medium |
| p1 | 1:04 | 全能之主 | 4994ms | Low |
| p1 | 1:11 | 火炎放射 | 4001ms | Low |
| p1 | 1:13 | 火炎放射 | 4000ms | Low |
| p1 | 1:15 | 火炎放射 | 4000ms | Low |
| p1 | 1:17 | 火炎放射 | 4000ms | Low |
| p1 | 1:18 | 导弹命中P | 3000ms | Low |
| p1 | 1:19 | 火炎放射 | 4000ms | Low |
| p1 | 1:20 | 导弹命中P | 982ms | Low |
| p1 | 1:21 | 跟踪导弹P | 0ms | High |
| p1 | 1:21 | 大功率波动炮P | 0ms | High |
| p1 | 1:21 | 火炎放射 | 4000ms | Low |
| p1 | 1:21 | 导弹命中P | 3000ms | Low |
| p1 | 1:22 | 导弹命中P | 979ms | Low |
| p1 | 1:23 | 火炎放射 | 4000ms | Low |
| p1 | 1:23 | 导弹命中P | 3000ms | Low |
| p1 | 1:24 | 导弹命中P | 981ms | Low |
| p1 | 1:25 | 火炎放射 | 4000ms | Low |
| p1 | 1:25 | 导弹命中P | 3000ms | Low |
| p1 | 1:26 | 导弹命中P | 980ms | Low |
| p1 | 1:27 | 跟踪导弹P | 0ms | High |
| p1 | 1:27 | 大功率波动炮P | 0ms | High |
| p1 | 1:27 | 火炎放射 | 4000ms | Low |
| p1 | 1:27 | 导弹命中P | 3000ms | Low |
| p1 | 1:28 | 导弹命中P | 978ms | Low |
| p1 | 1:29 | 火炎放射 | 4000ms | Low |
| p1 | 1:29 | 导弹命中P | 3000ms | Low |
| p1 | 1:30 | 导弹命中P | 976ms | Low |
| p1 | 1:31 | 火炎放射 | 4000ms | Low |
| p1 | 1:31 | 导弹命中P | 3000ms | Low |
| p1 | 1:32 | 导弹命中P | 978ms | Low |
| p1 | 1:33 | 跟踪导弹P | 0ms | High |
| p1 | 1:33 | 大功率波动炮P | 0ms | High |
| p1 | 1:33 | 火炎放射 | 4000ms | Low |
| p1 | 1:33 | 导弹命中P | 3000ms | Low |
| p1 | 1:34 | 导弹命中P | 3000ms | Low |
| p1 | 1:35 | 火炎放射 | 4000ms | Low |
| p1 | 1:35 | 导弹命中P | 3000ms | Low |
| p1 | 1:36 | 导弹命中P | 3000ms | Low |
| p1 | 1:37 | 火炎放射 | 4000ms | Low |
| p1 | 1:37 | 导弹命中P | 3000ms | Low |
| p1 | 1:39 | 跟踪导弹P | 0ms | High |
| p1 | 1:39 | 大功率波动炮P | 0ms | High |
| p1 | 1:39 | 火炎放射 | 4000ms | Low |
| p1 | 1:39 | 导弹命中P | 3000ms | Low |
| p1 | 1:41 | 火炎放射 | 4000ms | Low |
| p1 | 1:48 | 扩散波动炮P | 0ms | Lethal |
| p1 | 1:48 | 波动炮P | 0ms | Medium |
| p1 | 1:50 | 扩散波动炮P | 0ms | Lethal |
| p1 | 1:52 | 扩散波动炮P | 0ms | Low |
| p1 | 1:54 | 扩散波动炮P | 0ms | Low |
| p1 | 1:56 | 扩散波动炮P | 0ms | Low |
| p1 | 1:57 | 波动炮P | 0ms | Medium |
| p1 | 2:08 | 防御程序 | 2975ms | Low |
| p1 | 2:09 | 吸血深渊 | 0ms | Low |
| p1 | 2:11 | 暗影步 | 0ms | Low |
| p1 | 2:13 | 暗影使者 | 0ms | Low |
| p1 | 2:14 | 太阳射线 | 4977ms | Lethal |
| p1 | 2:16 | 暗影锋 | 0ms | Low |
| p1 | 2:18 | 血溅 | 0ms | Low |
| p1 | 2:20 | 精雕怒斩 | 0ms | Low |
| p1 | 2:24 | attack | 0ms | Medium |
| p1 | 2:27 | attack | 0ms | Medium |
| p1 | 2:32 | 协作程序PT | 2979ms | Low |
| p1 | 2:45 | 变形F | 0ms | Low |
| p1 | 2:45 | 变形M | 0ms | Low |
| p1 | 2:45 | 欧米茄冰封 | 1470ms | Low |
| p1 | 2:46 | unknown_7b14 | 0ms | Low |
| p1 | 2:46 | unknown_7b15 | 0ms | Low |
| p1 | 2:47 | unknown_7b16 | 0ms | Low |
| p1 | 2:47 | unknown_7b17 | 0ms | Low |
| p1 | 2:51 | 光学射线F | 1290ms | Low |
| p1 | 2:51 | unknown_7b1d | 0ms | Low |
| p1 | 2:51 | unknown_7b1e | 0ms | Low |
| p1 | 2:52 | 欧米茄烈炎 | 0ms | Medium |
| p1 | 2:54 | unknown_7b14 | 0ms | Low |
| p1 | 2:55 | unknown_7b15 | 0ms | Low |
| p1 | 2:55 | unknown_7b1f | 0ms | Low |
| p1 | 2:55 | unknown_7b20 | 0ms | Low |
| p1 | 2:56 | 剑击 | 1467ms | Low |
| p1 | 2:59 | 能量放出 | 0ms | Low |
| p1 | 3:02 | 剑击 | 1500ms | Low |
| p1 | 3:04 | 聚光灯 | 0ms | High |
| p1 | 3:04 | 剑击 | 1500ms | Low |
| p1 | 3:10 | attack | 0ms | High |
| p1 | 3:13 | attack | 0ms | Medium |
| p1 | 3:16 | attack | 0ms | Low |
| p1 | 3:16 | 合成盾 | 978ms | Low |
| p1 | 3:19 | attack | 0ms | Medium |
| p1 | 3:22 | 协作程序LB | 4975ms | Low |
| p1 | 3:31 | unknown_7b42 | 0ms | Low |
| p1 | 3:31 | unknown_7b43 | 0ms | Low |
| p1 | 3:32 | 欧米茄武装戍卫 | 0ms | Low |
| p1 | 3:32 | 激光骤雨 | 60000ms | Low |
| p1 | 3:33 | 欧米茄刀光剑舞 | 7864ms | Low |
| p1 | 3:33 | 合成盾 | 978ms | Low |
| p1 | 3:33 | 欧米茄射手天箭 | 7998ms | Low |
| p1 | 3:41 | 欧米茄刀光剑舞 | 0ms | Lethal |
| p1 | 3:47 | 欧米茄陨石流星 | 7999ms | Low |
| p1 | 3:47 | 盾连击S | 4890ms | Low |
| p1 | 3:52 | 盾连击S | 0ms | Low |
| p1 | 3:53 | unknown_7b12 | 0ms | Low |
| p1 | 3:54 | unknown_7b14 | 0ms | Low |
| p1 | 3:55 | unknown_7b16 | 0ms | Low |
| p1 | 3:55 | 欧米茄陨石流星 | 0ms | Lethal |
| p1 | 3:55 | 能量投射 | 0ms | Medium |
| p1 | 3:59 | 宇宙记忆 | 4976ms | Low |
| p1 | 4:04 | 宇宙记忆 | 1465ms | Lethal |
| p1 | 4:28 | unknown_7b13 | 0ms | Low |
| p1 | 4:29 | unknown_7b15 | 0ms | Low |
| p1 | 4:30 | unknown_7b17 | 0ms | Low |
| p1 | 4:37 | unknown_7b49 | 0ms | Low |
| p1 | 4:37 | unknown_7b4a | 0ms | Low |
| p1 | 4:37 | 速射式波动炮 | 4981ms | Low |
| p1 | 4:40 | unknown_7b4b | 0ms | Low |
| p1 | 4:43 | unknown_7b4c | 0ms | Low |
| p1 | 4:44 | 速射式波动炮 | 0ms | Low |
| p1 | 4:45 | 速射式波动炮 | 4978ms | Low |
| p1 | 4:46 | 速射式波动炮 | 0ms | Low |
| p1 | 4:48 | 速射式波动炮 | 0ms | Low |
| p1 | 4:52 | 巨能爆散 | 2001ms | Low |
| p1 | 4:52 | 速射式波动炮 | 0ms | Low |
| p1 | 4:54 | 巨能爆散 | 2000ms | Low |
| p1 | 4:54 | 速射式波动炮 | 0ms | Low |
| p1 | 4:55 | 巨能爆散 | 2000ms | Low |
| p1 | 4:56 | 狙击式波动炮 | 0ms | Lethal |
| p1 | 4:56 | 狙击式大功率波动炮 | 0ms | Lethal |
| p1 | 4:56 | 速射式波动炮 | 0ms | Low |
| p1 | 4:57 | 巨能爆散 | 2000ms | Low |
| p1 | 5:04 | 你好，世界 | 4994ms | Lethal |
| p1 | 5:05 | 吸血深渊 | 0ms | Low |
| p1 | 5:07 | 暗影步 | 0ms | Low |
| p1 | 5:09 | 暗影使者 | 0ms | Low |
| p1 | 5:11 | 暗影锋 | 0ms | Low |
| p1 | 5:12 | attack | 0ms | Medium |
| p1 | 5:14 | 血溅 | 0ms | Low |
| p1 | 5:15 | attack | 0ms | Medium |
| p1 | 5:16 | 精雕怒斩 | 0ms | Low |
| p1 | 5:18 | attack | 0ms | Medium |
| p1 | 5:23 | 潜在错误：下溢 | 9987ms | Low |
| p1 | 5:23 | 潜在错误：性能 | 9987ms | Low |
| p1 | 5:23 | 潜在错误 | 8961ms | Low |
| p1 | 5:33 | 严重错误：同步 | 0ms | High |
| p1 | 5:33 | 严重错误：上溢 | 0ms | Medium |
| p1 | 5:33 | 潜在错误：下溢 | 10000ms | Low |
| p1 | 5:33 | 潜在错误：性能 | 10000ms | Low |
| p1 | 5:34 | attack | 0ms | Medium |
| p1 | 5:35 | 补丁 | 0ms | Medium |
| p1 | 5:37 | attack | 0ms | Medium |
| p1 | 5:38 | 补丁 | 0ms | Low |
| p1 | 5:39 | 严重错误：下溢 | 0ms | Low |
| p1 | 5:39 | 严重错误：性能 | 0ms | Low |
| p1 | 5:45 | 潜在错误：下溢 | 9980ms | Low |
| p1 | 5:45 | 潜在错误：性能 | 9980ms | Low |
| p1 | 5:45 | 潜在错误 | 8955ms | Low |
| p1 | 5:46 | attack | 0ms | Medium |
| p1 | 5:55 | 严重错误：同步 | 0ms | Medium |
| p1 | 5:55 | 严重错误：上溢 | 0ms | Medium |
| p1 | 5:55 | 潜在错误：下溢 | 10000ms | Low |
| p1 | 5:55 | 潜在错误：性能 | 10000ms | Low |
| p1 | 5:56 | 补丁 | 0ms | Medium |
| p1 | 5:58 | attack | 0ms | Medium |
| p1 | 5:59 | 补丁 | 0ms | Low |
| p1 | 6:02 | 严重错误：性能 | 0ms | Low |
| p1 | 6:02 | 严重错误：下溢 | 0ms | Low |
| p1 | 6:03 | 严重错误：下溢 | 0ms | Low |
| p1 | 6:06 | 潜在错误：下溢 | 9990ms | Low |
| p1 | 6:06 | 潜在错误：性能 | 9991ms | Low |
| p1 | 6:06 | 潜在错误 | 8962ms | Low |
| p1 | 6:06 | attack | 0ms | Medium |
| p1 | 6:16 | 严重错误：同步 | 0ms | Medium |
| p1 | 6:16 | 严重错误：上溢 | 0ms | Medium |
| p1 | 6:16 | 潜在错误：下溢 | 10000ms | Low |
| p1 | 6:16 | 潜在错误：性能 | 10000ms | Low |
| p1 | 6:17 | 补丁 | 0ms | Medium |
| p1 | 6:18 | attack | 0ms | Medium |
| p1 | 6:20 | 补丁 | 0ms | Low |
| p1 | 6:23 | 严重错误：性能 | 0ms | Low |
| p1 | 6:23 | 严重错误：下溢 | 0ms | Low |
| p1 | 6:24 | 严重错误：性能 | 0ms | Low |
| p1 | 6:24 | 严重错误：下溢 | 0ms | Low |
| p1 | 6:27 | 潜在错误：下溢 | 9985ms | Low |
| p1 | 6:27 | 潜在错误：性能 | 9985ms | Low |
| p1 | 6:27 | 潜在错误 | 8965ms | Low |
| p1 | 6:27 | attack | 0ms | Medium |
| p1 | 6:36 | 补丁 | 0ms | Medium |
| p1 | 6:36 | attack | 0ms | Medium |
| p1 | 6:37 | 严重错误：同步 | 0ms | Medium |
| p1 | 6:37 | 严重错误：上溢 | 0ms | Medium |
| p1 | 6:37 | 潜在错误：下溢 | 10000ms | Low |
| p1 | 6:37 | 潜在错误：性能 | 10000ms | Low |
| p1 | 6:39 | 补丁 | 0ms | Low |
| p1 | 6:39 | attack | 0ms | Medium |
| p1 | 6:44 | 严重错误：性能 | 0ms | Low |
| p1 | 6:45 | 严重错误：下溢 | 0ms | Low |
| p1 | 6:49 | attack | 0ms | Medium |
| p1 | 6:50 | 严重错误 | 7979ms | Lethal |
| p1 | 6:57 | attack | 0ms | Medium |
| p1 | 7:08 | unknown_7b46 | 0ms | Low |
| p1 | 7:15 | 吸血深渊 | 0ms | Low |
| p1 | 7:17 | 暗影步 | 0ms | Low |
| p1 | 7:19 | 暗影使者 | 0ms | Low |
| p1 | 7:19 | 探测式波动炮 | 0ms | High |
| p1 | 7:21 | 暗影锋 | 0ms | Low |
| p1 | 7:23 | unknown_7b47 | 0ms | Low |
| p1 | 7:23 | 血溅 | 0ms | Low |
| p1 | 7:30 | unknown_7b7a | 0ms | Low |
| p1 | 7:38 | unknown_7b46 | 0ms | Low |
| p1 | 7:39 | 波动炮 | 4997ms | Low |
| p1 | 7:42 | unknown_5779 | 0ms | Low |
| p1 | 7:44 | 波动炮 | 5257ms | Low |
| p1 | 7:45 | 波动炮 | 0ms | Medium |
| p1 | 7:47 | 精雕怒斩 | 0ms | Low |
| p1 | 7:47 | 速射式波动炮 | 4993ms | Low |
| p1 | 7:49 | 波动炮 | 5300ms | Low |
| p1 | 7:50 | 波动炮 | 5300ms | High |
| p1 | 7:52 | unknown_5779 | 0ms | Low |
| p1 | 7:54 | 波动炮 | 5262ms | Low |
| p1 | 7:54 | 速射式波动炮 | 0ms | Low |
| p1 | 7:55 | 波动炮 | 0ms | Medium |
| p1 | 7:56 | 速射式波动炮 | 0ms | Low |
| p1 | 7:59 | 速射式波动炮 | 0ms | Low |
| p1 | 7:59 | 波动炮 | 5300ms | Low |
| p1 | 8:00 | 波动炮 | 5300ms | High |
| p1 | 8:02 | unknown_5779 | 0ms | Low |
| p1 | 8:04 | 波动炮 | 5262ms | Low |
| p1 | 8:05 | 速射式波动炮 | 4994ms | Low |
| p1 | 8:05 | 波动炮 | 0ms | Medium |
| p1 | 8:09 | 波动炮 | 5300ms | Low |
| p1 | 8:10 | 波动炮 | 5300ms | High |
| p1 | 8:12 | 速射式波动炮 | 0ms | Low |
| p1 | 8:14 | 速射式波动炮 | 0ms | Low |
| p1 | 8:16 | 速射式波动炮 | 0ms | Low |
| p1 | 8:17 | 蓝屏 | 7979ms | Low |
| p1 | 8:25 | 蓝屏 | 984ms | Lethal |
| p1 | 8:32 | unknown_7b85 | 0ms | Low |
| p1 | 8:32 | unknown_7b86 | 0ms | Low |
| p1 | 8:45 | 太阳射线 | 4995ms | Lethal |
| p1 | 8:53 | 太阳射线 | 0ms | Lethal |
| p1 | 9:00 | unknown_7b42 | 0ms | Low |
| p1 | 9:00 | attack | 0ms | Medium |
| p1 | 9:01 | 代码：＊能＊（德尔塔） | 4993ms | Lethal |
| p1 | 9:17 | 生成外设 | 0ms | Low |
| p1 | 9:20 | 手臂归档 | 0ms | Low |
| p1 | 9:28 | 补丁 | 0ms | Medium |
| p1 | 9:28 | 光学射线F | 1287ms | Low |
| p1 | 9:30 | 爆炸 | 3000ms | Low |
| p1 | 9:30 | 盾连击S | 4886ms | Low |
| p1 | 9:31 | 补丁 | 0ms | Low |
| p1 | 9:33 | 爆炸 | 3000ms | Low |
| p1 | 9:35 | 超能脉冲 | 2500ms | Low |
| p1 | 9:35 | 盾连击S | 0ms | Medium |
| p1 | 9:37 | 超能脉冲 | 2500ms | Low |
| p1 | 9:38 | 超能脉冲 | 0ms | Low |
| p1 | 9:39 | 超能脉冲 | 0ms | Low |
| p1 | 9:40 | 超能脉冲 | 0ms | Low |
| p1 | 9:40 | 探测式波动炮 | 0ms | High |
| p1 | 9:40 | 能量投射 | 0ms | High |
| p1 | 9:41 | 探测式波动炮 | 9997ms | Low |
| p1 | 9:49 | 补丁 | 0ms | Medium |
| p1 | 9:54 | 你好，近处世界 | 0ms | High |
| p1 | 9:54 | 你好，远处世界 | 0ms | High |
| p1 | 9:55 | 你好，近处世界 | 0ms | High |
| p1 | 9:55 | 你好，远处世界 | 0ms | High |
| p1 | 9:56 | 你好，近处世界 | 0ms | Low |
| p1 | 9:56 | 你好，远处世界 | 0ms | Low |
| p1 | 10:01 | 补丁 | 0ms | Medium |
| p1 | 10:06 | 吸血深渊 | 0ms | Low |
| p1 | 10:07 | 太阳射线 | 4987ms | Lethal |
| p1 | 10:08 | 暗影步 | 0ms | Low |
| p1 | 10:10 | 暗影使者 | 0ms | Low |
| p1 | 10:12 | 暗影锋 | 0ms | Low |
| p1 | 10:14 | 血溅 | 0ms | Low |
| p1 | 10:15 | 太阳射线 | 0ms | Lethal |
| p1 | 10:17 | attack | 0ms | Medium |
| p1 | 10:19 | 精雕怒斩 | 0ms | Low |
| p1 | 10:22 | unknown_7b42 | 0ms | Low |
| p1 | 10:24 | 代码：＊能＊（西格玛） | 4993ms | Lethal |
| p1 | 10:42 | 波动炮 | 7975ms | Low |
| p1 | 10:46 | 变形F | 0ms | Low |
| p1 | 10:47 | unknown_7b14 | 0ms | Low |
| p1 | 10:47 | 循环程序 | 0ms | Low |
| p1 | 10:48 | unknown_7b16 | 0ms | Low |
| p1 | 10:51 | 超能脉冲 | 0ms | High |
| p1 | 10:51 | 波动炮 | 0ms | High |
| p1 | 10:52 | unknown_7f30 | 0ms | Low |
| p1 | 10:52 | 探测式波动炮 | 9975ms | Low |
| p1 | 10:56 | unknown_7b15 | 0ms | Low |
| p1 | 10:56 | unknown_7b20 | 0ms | Low |
| p1 | 10:58 | unknown_7b43 | 0ms | Low |
| p1 | 10:59 | 能量放出 | 0ms | Low |
| p1 | 11:03 | 清除记忆污染S | 0ms | Medium |
| p1 | 11:15 | 背环激光 | 2977ms | Low |
| p1 | 11:18 | 背环激光 | 0ms | Low |
| p1 | 11:19 | 背环激光 | 0ms | Low |
| p1 | 11:20 | 背环激光 | 0ms | Low |
| p1 | 11:21 | 背环激光 | 0ms | Low |
| p1 | 11:21 | 剑连击B | 1467ms | Low |
| p1 | 11:22 | 背环激光 | 0ms | Low |
| p1 | 11:23 | 背环激光 | 0ms | Low |
| p1 | 11:24 | 背环激光 | 0ms | Low |
| p1 | 11:25 | 背环激光 | 0ms | Low |
| p1 | 11:26 | 欧米茄冰封 | 1467ms | Low |
| p1 | 11:28 | 你好，近处世界 | 0ms | High |
| p1 | 11:28 | 你好，远处世界 | 0ms | Medium |
| p1 | 11:28 | 超能脉冲 | 0ms | High |
| p1 | 11:29 | 你好，近处世界 | 0ms | High |
| p1 | 11:29 | 你好，远处世界 | 0ms | High |
| p1 | 11:30 | 你好，近处世界 | 0ms | Low |
| p1 | 11:30 | 你好，远处世界 | 0ms | Low |
| p1 | 11:36 | 太阳射线 | 4978ms | Lethal |
| p1 | 11:44 | 太阳射线 | 0ms | Lethal |
| p1 | 11:48 | attack | 0ms | Medium |
| p1 | 11:52 | unknown_7b43 | 0ms | Low |
| p1 | 11:53 | 代码：＊能＊（欧米茄） | 4980ms | Lethal |
| p1 | 12:02 | attack | 0ms | Medium |
| p1 | 12:02 | 剑击 | 1500ms | Low |
| p1 | 12:05 | attack | 0ms | Medium |
| p1 | 12:07 | 吸血深渊 | 0ms | Low |
| p1 | 12:08 | attack | 0ms | Medium |
| p1 | 12:10 | 暗影步 | 0ms | Low |
| p1 | 12:11 | attack | 0ms | Medium |
| p1 | 12:12 | 暗影使者 | 0ms | Low |
| p1 | 12:14 | attack | 0ms | Medium |
| p1 | 12:14 | 暗影锋 | 0ms | Low |
| p1 | 12:15 | 扩散波动炮 | 977ms | Low |
| p1 | 12:16 | 扩散波动炮 | 1000ms | Low |
| p1 | 12:17 | attack | 0ms | Low |
| p1 | 12:18 | 血溅 | 0ms | Low |
| p1 | 12:19 | 扩散波动炮 | 978ms | Low |
| p1 | 12:20 | attack | 0ms | Medium |
| p1 | 12:20 | 扩散波动炮 | 1000ms | Low |
| p1 | 12:26 | 精雕怒斩 | 0ms | Low |
| p1 | 12:33 | 你好，近处世界 | 0ms | Low |
| p1 | 12:33 | 你好，远处世界 | 0ms | High |
| p1 | 12:34 | 探测式波动炮 | 0ms | High |
| p1 | 12:34 | 你好，近处世界 | 0ms | High |
| p1 | 12:34 | 你好，远处世界 | 0ms | High |
| p1 | 12:35 | 你好，近处世界 | 0ms | Low |
| p1 | 12:35 | 你好，远处世界 | 0ms | Low |
| p1 | 12:35 | attack | 0ms | Medium |
| p1 | 12:37 | 冲击波 | 11873ms | Low |
| p1 | 12:49 | 冲击波 | 0ms | Lethal |
| p1 | 12:51 | 你好，近处世界 | 0ms | Medium |
| p1 | 12:51 | 你好，远处世界 | 0ms | High |
| p1 | 12:52 | 你好，近处世界 | 0ms | High |
| p1 | 12:52 | 你好，远处世界 | 0ms | High |
| p1 | 12:53 | 你好，近处世界 | 0ms | Low |
| p1 | 12:53 | 你好，远处世界 | 0ms | Low |
| p1 | 13:00 | 太阳射线 | 4989ms | Lethal |
| p1 | 13:08 | 太阳射线 | 0ms | Lethal |
| p1 | 13:15 | unknown_7b43 | 0ms | Low |
| p1 | 13:16 | 盲信 | 9978ms | Low |
| p1 | 13:26 | 盲信 | 1160ms | High |
| p1 | 14:25 | 吸血深渊 | 0ms | Low |
| p1 | 14:29 | 宇宙记忆 | 5973ms | Lethal |
| p1 | 14:34 | 暗影步 | 0ms | Low |
| p1 | 14:36 | 暗影使者 | 0ms | Low |
| p1 | 14:39 | 暗影锋 | 0ms | Low |
| p1 | 14:40 | unknown_7c03 | 0ms | Low |
| p1 | 14:40 | Flash Gale | 0ms | Medium |
| p1 | 14:43 | unknown_7c03 | 0ms | Low |
| p1 | 14:43 | Flash Gale | 0ms | Low |
| p1 | 14:44 | 宇宙天箭 | 8000ms | Low |
| p1 | 14:44 | Inhale | 0ms | Low |
| p1 | 14:45 | 血溅 | 0ms | Low |
| p1 | 14:46 | 宇宙天箭 | 5977ms | Low |
| p1 | 14:46 | Inhale | 3480ms | Low |
| p1 | 14:49 | Inhale | 0ms | Low |
| p1 | 14:50 | 精雕怒斩 | 0ms | Low |
| p1 | 14:51 | Inhale | 0ms | Low |
| p1 | 14:52 | 宇宙天箭 | 8000ms | Low |
| p1 | 14:54 | 宇宙天箭 | 8000ms | Low |
| p1 | 14:56 | 宇宙天箭 | 0ms | Low |
| p1 | 14:58 | 宇宙天箭 | 0ms | Low |
| p1 | 14:59 | 宇宙龙炎 | 5561ms | Low |
| p1 | 15:00 | 宇宙天箭 | 0ms | Low |
| p1 | 15:02 | 宇宙天箭 | 0ms | Low |
| p1 | 15:04 | 宇宙天箭 | 0ms | Low |
| p1 | 15:07 | 宇宙龙炎 | 0ms | Lethal |
| p1 | 15:14 | unknown_7c03 | 0ms | Low |
| p1 | 15:14 | Flash Gale | 0ms | Medium |
| p1 | 15:17 | unknown_7c03 | 0ms | Low |
| p1 | 15:18 | Flash Gale | 0ms | Low |
| p1 | 15:18 | 波动炮：限制解除 | 4981ms | Low |
| p1 | 15:18 | 波动炮 | 12000ms | Low |
| p1 | 15:19 | 波动炮 | 12000ms | Low |
| p1 | 15:20 | 波动炮 | 12000ms | Low |
| p1 | 15:21 | 波动炮 | 8939ms | Low |
| p1 | 15:28 | 波动炮 | 3000ms | Low |
| p1 | 15:30 | 波动炮 | 976ms | Low |
| p1 | 15:31 | 波动炮 | 12000ms | Low |
| p1 | 15:32 | 波动炮 | 12000ms | Low |
| p1 | 15:33 | 波动炮 | 12000ms | Low |
| p1 | 15:34 | 波动炮 | 3000ms | Low |
| p1 | 15:35 | 波动炮 | 3000ms | Low |
| p1 | 15:36 | 波动炮 | 3000ms | Low |
| p1 | 15:37 | 波动炮 | 3000ms | Low |
| p1 | 15:38 | 波动炮 | 3000ms | Low |
| p1 | 15:39 | 波动炮 | 3000ms | Low |
| p1 | 15:41 | 波动炮 | 10881ms | Low |
| p1 | 15:44 | 波动炮 | 0ms | Lethal |
| p1 | 15:46 | 波动炮 | 0ms | Low |
| p1 | 15:49 | 宇宙天箭 | 8000ms | Low |
| p1 | 15:49 | Inhale | 0ms | Low |
| p1 | 15:52 | 波动炮 | 0ms | Lethal |
| p1 | 15:56 | 波动炮 | 3000ms | Low |
| p1 | 15:57 | unknown_7c03 | 0ms | Low |
| p1 | 15:57 | Flash Gale | 0ms | Medium |
| p1 | 16:00 | unknown_7c03 | 0ms | Low |
| p1 | 16:00 | Flash Gale | 0ms | Low |
| p1 | 16:01 | 宇宙天箭 | 5997ms | Low |
| p1 | 16:03 | 宇宙天箭 | 5956ms | Low |
| p1 | 16:03 | Inhale | 3421ms | Low |
| p1 | 16:06 | Inhale | 0ms | Low |
| p1 | 16:07 | 宇宙天箭 | 8000ms | Low |
| p1 | 16:08 | Inhale | 0ms | Low |
| p1 | 16:09 | 宇宙天箭 | 8000ms | Low |
| p1 | 16:11 | 宇宙天箭 | 8000ms | Low |
| p1 | 16:13 | 宇宙天箭 | 0ms | Low |
| p1 | 16:15 | 宇宙天箭 | 0ms | Low |
| p1 | 16:15 | 波动炮 | 10877ms | Low |
| p1 | 16:17 | 宇宙天箭 | 0ms | Low |
| p1 | 16:18 | 波动炮 | 0ms | Lethal |
| p1 | 16:19 | 宇宙天箭 | 0ms | Low |
| p1 | 16:20 | 波动炮 | 0ms | Low |
| p1 | 16:21 | 宇宙天箭 | 0ms | Low |
| p1 | 16:26 | 波动炮 | 0ms | Lethal |
| p1 | 16:29 | 吸血深渊 | 0ms | Low |
| p1 | 16:30 | unknown_7c03 | 0ms | Low |
| p1 | 16:31 | Flash Gale | 0ms | Medium |
| p1 | 16:33 | unknown_7c03 | 0ms | Low |
| p1 | 16:34 | Flash Gale | 0ms | Low |
| p1 | 16:35 | 波动炮：限制解除 | 4986ms | Low |
| p1 | 16:35 | 波动炮 | 12000ms | Low |
| p1 | 16:35 | 暗影步 | 0ms | Low |
| p1 | 16:36 | 波动炮 | 12000ms | Low |
| p1 | 16:37 | 波动炮 | 12000ms | Low |
| p1 | 16:38 | 波动炮 | 8948ms | Low |
| p1 | 16:38 | 暗影锋 | 0ms | Low |
| p1 | 16:38 | 暗影使者 | 0ms | Low |
| p1 | 16:39 | 波动炮 | 3000ms | Low |
| p1 | 16:45 | 波动炮 | 980ms | Low |
| p1 | 16:47 | 波动炮 | 3000ms | Low |
| p1 | 16:47 | 血溅 | 0ms | Low |
| p1 | 16:48 | 波动炮 | 12000ms | Low |
| p1 | 16:49 | 波动炮 | 12000ms | Low |
| p1 | 16:49 | 精雕怒斩 | 0ms | Low |
| p1 | 16:50 | 波动炮 | 12000ms | Low |
| p1 | 16:51 | 波动炮 | 3000ms | Low |
| p1 | 16:52 | 波动炮 | 3000ms | Low |
| p1 | 16:53 | 波动炮 | 3000ms | Low |
| p1 | 16:53 | 宇宙龙炎 | 5566ms | Low |
| p1 | 16:54 | 波动炮 | 3000ms | Low |
| p1 | 16:55 | 波动炮 | 3000ms | Low |
| p1 | 16:56 | 波动炮 | 3000ms | Low |
| p1 | 16:58 | 波动炮 | 3000ms | Low |
| p1 | 17:01 | 宇宙龙炎 | 0ms | Lethal |
| p1 | 17:08 | unknown_7c03 | 0ms | Low |
| p1 | 17:08 | Flash Gale | 0ms | Medium |
| p1 | 17:11 | unknown_7c03 | 0ms | Low |
| p1 | 17:11 | Flash Gale | 0ms | Low |
| p1 | 17:15 | 宇宙流星 | 4996ms | Low |
| p1 | 17:20 | 宇宙流星 | 3970ms | Low |
| p1 | 17:24 | 宇宙流星 | 4000ms | Low |
| p1 | 17:25 | 宇宙流星 | 0ms | Lethal |
| p1 | 17:26 | 宇宙流星 | 0ms | Lethal |
| p1 | 17:31 | 宇宙流星 | 0ms | Lethal |
| p1 | 17:32 | 宇宙流星 | 0ms | Low |
| p1 | 17:43 | 宇宙流星 | 0ms | High |
| p1 | 17:44 | 宇宙流星 | 0ms | Low |
| p1 | 17:50 | 魔数 | 4984ms | Lethal |
| p1 | 18:07 | 魔数 | 4990ms | Lethal |
| p1 | 18:21 | 代码：＊能＊ | 16000ms | Low |
| p1 | 18:29 | 吸血深渊 | 0ms | Low |

## 战士（ai.war）

- 减伤条目 50，爆发窗口 20

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.self.bloodwhetting | 0.0s | 代码：＊能＊ |
| 0:00 | mit.self.rampart | 0.0s | 代码：＊能＊ |
| 0:38 | mit.self.thrill | 2.5s | 冲击波 |
| 1:21 | mit.self.bloodwhetting | 2.0s | 跟踪导弹P |
| 1:48 | mit.party.reprisal | 3.0s | 扩散波动炮P |
| 1:50 | mit.self.rampart | 3.0s | 扩散波动炮P |
| 2:14 | mit.self.vengeance | 3.0s | 太阳射线 |
| 2:52 | mit.party.reprisal | 3.0s | 欧米茄烈炎 |
| 3:10 | mit.self.bloodwhetting | 2.0s | attack |
| 3:19 | mit.self.thrill | 2.5s | attack |
| 3:41 | mit.self.rampart | 3.0s | 欧米茄刀光剑舞 |
| 3:41 | mit.self.bloodwhetting | 2.0s | 欧米茄刀光剑舞 |
| 3:55 | mit.party.reprisal | 3.0s | 欧米茄陨石流星 |
| 4:04 | mit.party.shake_it_off | 3.0s | 宇宙记忆 |
| 4:56 | mit.party.reprisal | 3.0s | 狙击式波动炮 |
| 5:12 | mit.self.bloodwhetting | 2.0s | attack |
| 5:15 | mit.self.rampart | 3.0s | attack |
| 5:34 | mit.self.vengeance | 3.0s | attack |
| 5:46 | mit.ally.nascent_flash | 2.0s | attack |
| 6:36 | mit.self.thrill | 2.5s | attack |
| 6:49 | mit.self.rampart | 3.0s | attack |
| 6:50 | mit.party.reprisal | 3.0s | 严重错误 |
| 6:57 | mit.self.bloodwhetting | 2.0s | attack |
| 7:19 | mit.party.shake_it_off | 3.0s | 探测式波动炮 |
| 8:25 | mit.party.reprisal | 3.0s | 蓝屏 |
| 8:45 | mit.self.rampart | 3.0s | 太阳射线 |
| 8:45 | mit.self.bloodwhetting | 2.0s | 太阳射线 |
| 9:00 | mit.self.vengeance | 3.0s | attack |
| 9:35 | mit.self.bloodwhetting | 2.0s | 盾连击S |
| 9:54 | mit.self.thrill | 2.5s | 你好，近处世界 |
| 10:15 | mit.self.rampart | 3.0s | 太阳射线 |
| 10:24 | mit.party.reprisal | 3.0s | 代码：＊能＊（西格玛） |
| 10:51 | mit.self.bloodwhetting | 2.0s | 超能脉冲 |
| 11:03 | mit.party.shake_it_off | 3.0s | 清除记忆污染S |
| 11:53 | mit.party.reprisal | 3.0s | 代码：＊能＊（欧米茄） |
| 12:02 | mit.self.bloodwhetting | 2.0s | attack |
| 12:34 | mit.self.thrill | 2.5s | 探测式波动炮 |
| 12:33 | mit.ally.nascent_flash | 2.0s | 你好，远处世界 |
| 12:49 | mit.self.rampart | 3.0s | 冲击波 |
| 13:00 | mit.self.vengeance | 3.0s | 太阳射线 |
| 13:26 | mit.party.reprisal | 3.0s | 盲信 |
| 14:29 | mit.party.reprisal | 3.0s | 宇宙记忆 |
| 15:07 | mit.self.rampart | 3.0s | 宇宙龙炎 |
| 15:07 | mit.self.bloodwhetting | 2.0s | 宇宙龙炎 |
| 15:44 | mit.party.reprisal | 3.0s | 波动炮 |
| 15:52 | mit.party.shake_it_off | 3.0s | 波动炮 |
| 17:01 | mit.self.rampart | 3.0s | 宇宙龙炎 |
| 17:01 | mit.self.bloodwhetting | 2.0s | 宇宙龙炎 |
| 17:25 | mit.party.shake_it_off | 3.0s | 宇宙流星 |
| 17:26 | mit.party.reprisal | 3.0s | 宇宙流星 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:19、14:15–14:30、15:15–15:30、16:15–16:30、17:15–17:30、18:15–18:30

职业攻略：[guides/ai.war.md](../guides/ai.war.md)

## 骑士（ai.pld）

- 减伤条目 77，爆发窗口 20

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.self.sentinel | 0.0s | 代码：＊能＊ |
| 0:00 | mit.self.sheltron | 0.0s | 代码：＊能＊ |
| 0:03 | mit.ally.intervention | 3.0s | attack |
| 0:29 | mit.self.rampart | 3.0s | 冲击波 |
| 0:38 | mit.self.sheltron | 3.0s | 冲击波 |
| 0:47 | mit.ally.cover | 3.0s | 冲击波 |
| 0:47 | mit.ally.intervention | 3.0s | 冲击波 |
| 1:21 | mit.party.divine_veil | 3.0s | 大功率波动炮P |
| 1:48 | mit.party.reprisal | 3.0s | 扩散波动炮P |
| 1:50 | mit.ally.intervention | 3.0s | 扩散波动炮P |
| 1:50 | mit.self.sheltron | 3.0s | 扩散波动炮P |
| 2:14 | mit.self.rampart | 3.0s | 太阳射线 |
| 2:14 | mit.self.sentinel | 3.0s | 太阳射线 |
| 2:24 | mit.self.sheltron | 3.0s | attack |
| 2:27 | mit.ally.intervention | 3.0s | attack |
| 2:52 | mit.party.reprisal | 3.0s | 欧米茄烈炎 |
| 3:10 | mit.self.sheltron | 3.0s | attack |
| 3:13 | mit.ally.intervention | 3.0s | attack |
| 3:19 | mit.ally.cover | 3.0s | attack |
| 3:41 | mit.self.bulwark | 3.0s | 欧米茄刀光剑舞 |
| 3:41 | mit.self.sheltron | 3.0s | 欧米茄刀光剑舞 |
| 3:52 | mit.ally.intervention | 3.0s | 盾连击S |
| 3:55 | mit.party.reprisal | 3.0s | 欧米茄陨石流星 |
| 4:04 | mit.party.divine_veil | 3.0s | 宇宙记忆 |
| 4:56 | mit.party.reprisal | 3.0s | 狙击式波动炮 |
| 4:56 | mit.party.passage_of_arms | 3.0s | 狙击式大功率波动炮 |
| 5:12 | mit.self.sheltron | 3.0s | attack |
| 5:15 | mit.self.sentinel | 3.0s | attack |
| 5:18 | mit.self.rampart | 3.0s | attack |
| 5:34 | mit.self.bulwark | 3.0s | attack |
| 5:35 | mit.party.divine_veil | 3.0s | 补丁 |
| 5:37 | mit.ally.intervention | 3.0s | attack |
| 5:46 | mit.self.sheltron | 3.0s | attack |
| 5:58 | mit.ally.cover | 3.0s | attack |
| 6:18 | mit.self.sheltron | 3.0s | attack |
| 6:27 | mit.ally.intervention | 3.0s | attack |
| 6:49 | mit.self.sheltron | 3.0s | attack |
| 6:50 | mit.party.reprisal | 3.0s | 严重错误 |
| 6:57 | mit.self.rampart | 3.0s | attack |
| 7:19 | mit.party.divine_veil | 3.0s | 探测式波动炮 |
| 7:50 | mit.party.passage_of_arms | 3.0s | 波动炮 |
| 8:25 | mit.party.reprisal | 3.0s | 蓝屏 |
| 8:45 | mit.self.sentinel | 3.0s | 太阳射线 |
| 8:45 | mit.self.sheltron | 3.0s | 太阳射线 |
| 8:53 | mit.self.rampart | 3.0s | 太阳射线 |
| 9:00 | mit.ally.intervention | 3.0s | attack |
| 9:01 | mit.party.divine_veil | 3.0s | 代码：＊能＊（德尔塔） |
| 9:35 | mit.self.sheltron | 3.0s | 盾连击S |
| 9:55 | mit.party.passage_of_arms | 3.0s | 你好，近处世界 |
| 10:07 | mit.self.sheltron | 3.0s | 太阳射线 |
| 10:15 | mit.ally.cover | 3.0s | 太阳射线 |
| 10:15 | mit.ally.intervention | 3.0s | 太阳射线 |
| 10:24 | mit.party.reprisal | 3.0s | 代码：＊能＊（西格玛） |
| 10:51 | mit.self.sheltron | 3.0s | 超能脉冲 |
| 10:51 | mit.party.divine_veil | 3.0s | 波动炮 |
| 11:28 | mit.ally.intervention | 3.0s | 你好，近处世界 |
| 11:36 | mit.self.sentinel | 3.0s | 太阳射线 |
| 11:36 | mit.self.sheltron | 3.0s | 太阳射线 |
| 11:44 | mit.self.rampart | 3.0s | 太阳射线 |
| 11:53 | mit.party.reprisal | 3.0s | 代码：＊能＊（欧米茄） |
| 12:02 | mit.ally.intervention | 3.0s | attack |
| 12:08 | mit.self.sheltron | 3.0s | attack |
| 12:34 | mit.party.divine_veil | 3.0s | 你好，近处世界 |
| 12:49 | mit.ally.intervention | 3.0s | 冲击波 |
| 12:49 | mit.self.sheltron | 3.0s | 冲击波 |
| 13:00 | mit.ally.cover | 3.0s | 太阳射线 |
| 13:26 | mit.party.reprisal | 3.0s | 盲信 |
| 14:29 | mit.party.reprisal | 3.0s | 宇宙记忆 |
| 15:07 | mit.self.sentinel | 3.0s | 宇宙龙炎 |
| 15:07 | mit.self.sheltron | 3.0s | 宇宙龙炎 |
| 15:44 | mit.party.divine_veil | 3.0s | 波动炮 |
| 15:52 | mit.party.reprisal | 3.0s | 波动炮 |
| 16:18 | mit.party.passage_of_arms | 3.0s | 波动炮 |
| 17:01 | mit.self.rampart | 3.0s | 宇宙龙炎 |
| 17:01 | mit.self.sheltron | 3.0s | 宇宙龙炎 |
| 17:25 | mit.party.divine_veil | 3.0s | 宇宙流星 |
| 17:26 | mit.party.reprisal | 3.0s | 宇宙流星 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:19、14:15–14:30、15:15–15:30、16:15–16:30、17:15–17:30、18:15–18:30

职业攻略：[guides/ai.pld.md](../guides/ai.pld.md)

## 白魔法师（ai.whm）

- 减伤条目 47，爆发窗口 11

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.ally.aquaveil | 0.0s | 代码：＊能＊ |
| 0:29 | mit.ally.benison | 2.5s | 冲击波 |
| 1:21 | mit.party.plenary | 2.5s | 大功率波动炮P |
| 1:21 | mit.ally.benison | 2.5s | 跟踪导弹P |
| 1:48 | mit.party.temperance | 3.0s | 扩散波动炮P |
| 1:50 | mit.ally.aquaveil | 2.5s | 扩散波动炮P |
| 2:14 | mit.ally.benison | 2.5s | 太阳射线 |
| 3:04 | mit.party.plenary | 2.5s | 聚光灯 |
| 3:10 | mit.ally.benison | 2.5s | attack |
| 3:41 | mit.ally.aquaveil | 2.5s | 欧米茄刀光剑舞 |
| 3:52 | mit.ally.benison | 2.5s | 盾连击S |
| 3:55 | mit.party.temperance | 3.0s | 欧米茄陨石流星 |
| 4:04 | mit.party.liturgy | 3.0s | 宇宙记忆 |
| 4:56 | mit.party.plenary | 2.5s | 狙击式波动炮 |
| 5:12 | mit.ally.aquaveil | 2.5s | attack |
| 5:15 | mit.ally.benison | 2.5s | attack |
| 5:46 | mit.ally.benison | 2.5s | attack |
| 5:56 | mit.party.plenary | 2.5s | 补丁 |
| 6:18 | mit.ally.aquaveil | 2.5s | attack |
| 6:27 | mit.ally.benison | 2.5s | attack |
| 6:50 | mit.party.temperance | 3.0s | 严重错误 |
| 6:57 | mit.ally.benison | 2.5s | attack |
| 7:19 | mit.party.plenary | 2.5s | 探测式波动炮 |
| 8:25 | mit.party.liturgy | 3.0s | 蓝屏 |
| 8:45 | mit.ally.aquaveil | 2.5s | 太阳射线 |
| 8:53 | mit.ally.benison | 2.5s | 太阳射线 |
| 9:01 | mit.party.temperance | 3.0s | 代码：＊能＊（德尔塔） |
| 9:35 | mit.ally.benison | 2.5s | 盾连击S |
| 10:07 | mit.ally.aquaveil | 2.5s | 太阳射线 |
| 10:15 | mit.ally.benison | 2.5s | 太阳射线 |
| 10:24 | mit.party.plenary | 2.5s | 代码：＊能＊（西格玛） |
| 10:51 | mit.ally.benison | 2.5s | 超能脉冲 |
| 11:29 | mit.party.liturgy | 3.0s | 你好，近处世界 |
| 11:36 | mit.ally.aquaveil | 2.5s | 太阳射线 |
| 11:44 | mit.ally.benison | 2.5s | 太阳射线 |
| 11:53 | mit.party.temperance | 3.0s | 代码：＊能＊（欧米茄） |
| 12:20 | mit.ally.benison | 2.5s | attack |
| 12:34 | mit.party.plenary | 2.5s | 你好，近处世界 |
| 12:49 | mit.ally.aquaveil | 2.5s | 冲击波 |
| 13:00 | mit.ally.benison | 2.5s | 太阳射线 |
| 14:29 | mit.party.temperance | 3.0s | 宇宙记忆 |
| 15:07 | mit.ally.aquaveil | 2.5s | 宇宙龙炎 |
| 15:44 | mit.party.liturgy | 3.0s | 波动炮 |
| 15:52 | mit.party.plenary | 2.5s | 波动炮 |
| 17:01 | mit.ally.aquaveil | 2.5s | 宇宙龙炎 |
| 17:25 | mit.party.temperance | 3.0s | 宇宙流星 |
| 17:26 | mit.party.plenary | 2.5s | 宇宙流星 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:15–14:30、16:15–16:30、18:15–18:30

职业攻略：[guides/ai.whm.md](../guides/ai.whm.md)

## 学者（ai.sch）

- 减伤条目 59，爆发窗口 11

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.ally.excogitation | 0.0s | 代码：＊能＊ |
| 0:29 | mit.ally.protraction | 3.0s | 冲击波 |
| 0:56 | mit.ally.excogitation | 3.0s | 冲击波 |
| 1:21 | mit.party.seraph | 3.0s | 大功率波动炮P |
| 1:48 | mit.party.sacred_soil | 3.0s | 扩散波动炮P |
| 1:50 | mit.ally.excogitation | 3.0s | 扩散波动炮P |
| 2:14 | mit.ally.protraction | 3.0s | 太阳射线 |
| 2:52 | mit.party.expedient | 3.0s | 欧米茄烈炎 |
| 3:04 | mit.party.sacred_soil | 3.0s | 聚光灯 |
| 3:19 | mit.ally.protraction | 3.0s | attack |
| 3:41 | mit.ally.excogitation | 3.0s | 欧米茄刀光剑舞 |
| 3:55 | mit.party.sacred_soil | 3.0s | 欧米茄陨石流星 |
| 4:04 | mit.party.fey_illumination | 3.0s | 宇宙记忆 |
| 4:56 | mit.party.sacred_soil | 3.0s | 狙击式波动炮 |
| 4:56 | mit.party.seraph | 3.0s | 狙击式大功率波动炮 |
| 5:04 | mit.party.seraphism | 3.0s | 你好，世界 |
| 5:12 | mit.ally.excogitation | 3.0s | attack |
| 5:15 | mit.ally.protraction | 3.0s | attack |
| 5:33 | mit.party.sacred_soil | 3.0s | 严重错误：同步 |
| 5:55 | mit.party.expedient | 3.0s | 严重错误：同步 |
| 5:58 | mit.ally.excogitation | 3.0s | attack |
| 6:16 | mit.party.sacred_soil | 3.0s | 严重错误：同步 |
| 6:18 | mit.ally.protraction | 3.0s | attack |
| 6:49 | mit.ally.excogitation | 3.0s | attack |
| 6:50 | mit.party.sacred_soil | 3.0s | 严重错误 |
| 7:19 | mit.party.seraph | 3.0s | 探测式波动炮 |
| 7:50 | mit.party.fey_illumination | 3.0s | 波动炮 |
| 8:10 | mit.party.seraphism | 3.0s | 波动炮 |
| 8:25 | mit.party.sacred_soil | 3.0s | 蓝屏 |
| 8:45 | mit.ally.excogitation | 3.0s | 太阳射线 |
| 8:53 | mit.ally.protraction | 3.0s | 太阳射线 |
| 9:01 | mit.party.sacred_soil | 3.0s | 代码：＊能＊（德尔塔） |
| 9:28 | mit.party.expedient | 3.0s | 补丁 |
| 9:40 | mit.party.seraph | 3.0s | 探测式波动炮 |
| 10:07 | mit.ally.excogitation | 3.0s | 太阳射线 |
| 10:15 | mit.ally.protraction | 3.0s | 太阳射线 |
| 10:24 | mit.party.sacred_soil | 3.0s | 代码：＊能＊（西格玛） |
| 10:51 | mit.party.fey_illumination | 3.0s | 波动炮 |
| 11:29 | mit.party.seraphism | 3.0s | 你好，近处世界 |
| 11:36 | mit.ally.excogitation | 3.0s | 太阳射线 |
| 11:44 | mit.ally.protraction | 3.0s | 太阳射线 |
| 11:53 | mit.party.sacred_soil | 3.0s | 代码：＊能＊（欧米茄） |
| 12:34 | mit.party.seraph | 3.0s | 你好，近处世界 |
| 12:49 | mit.ally.excogitation | 3.0s | 冲击波 |
| 13:00 | mit.ally.protraction | 3.0s | 太阳射线 |
| 13:26 | mit.party.sacred_soil | 3.0s | 盲信 |
| 14:29 | mit.party.sacred_soil | 3.0s | 宇宙记忆 |
| 15:07 | mit.ally.excogitation | 3.0s | 宇宙龙炎 |
| 15:14 | mit.party.sacred_soil | 3.0s | Flash Gale |
| 15:44 | mit.party.fey_illumination | 3.0s | 波动炮 |
| 15:52 | mit.party.sacred_soil | 3.0s | 波动炮 |
| 16:18 | mit.party.seraph | 3.0s | 波动炮 |
| 16:26 | mit.party.sacred_soil | 3.0s | 波动炮 |
| 17:01 | mit.ally.excogitation | 3.0s | 宇宙龙炎 |
| 17:25 | mit.party.sacred_soil | 3.0s | 宇宙流星 |
| 17:26 | mit.party.seraphism | 3.0s | 宇宙流星 |
| 17:31 | mit.party.expedient | 3.0s | 宇宙流星 |
| 17:50 | mit.party.fey_illumination | 3.0s | 魔数 |
| 18:07 | mit.party.sacred_soil | 3.0s | 魔数 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:15–14:30、16:15–16:30、18:15–18:30

职业攻略：[guides/ai.sch.md](../guides/ai.sch.md)

## 武士（ai.sam）

- 减伤条目 26，爆发窗口 20

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.self.tengentsu | 2.0s | attack |
| 0:29 | mit.self.tengentsu | 2.0s | 冲击波 |
| 0:47 | mit.self.tengentsu | 2.0s | 冲击波 |
| 1:21 | mit.self.tengentsu | 2.0s | 跟踪导弹P |
| 1:39 | mit.self.tengentsu | 2.0s | 跟踪导弹P |
| 2:14 | mit.self.tengentsu | 2.0s | 太阳射线 |
| 3:10 | mit.self.tengentsu | 2.0s | attack |
| 3:41 | mit.party.feint | 3.0s | 欧米茄刀光剑舞 |
| 3:52 | mit.self.tengentsu | 2.0s | 盾连击S |
| 5:12 | mit.party.feint | 3.0s | attack |
| 5:15 | mit.self.tengentsu | 2.0s | attack |
| 5:34 | mit.self.tengentsu | 2.0s | attack |
| 5:58 | mit.self.tengentsu | 2.0s | attack |
| 6:18 | mit.self.tengentsu | 2.0s | attack |
| 6:36 | mit.self.tengentsu | 2.0s | attack |
| 6:49 | mit.party.feint | 3.0s | attack |
| 6:57 | mit.self.tengentsu | 2.0s | attack |
| 8:53 | mit.self.tengentsu | 2.0s | 太阳射线 |
| 9:35 | mit.self.tengentsu | 2.0s | 盾连击S |
| 10:07 | mit.self.tengentsu | 2.0s | 太阳射线 |
| 10:51 | mit.self.tengentsu | 2.0s | 超能脉冲 |
| 11:36 | mit.self.tengentsu | 2.0s | 太阳射线 |
| 12:02 | mit.self.tengentsu | 2.0s | attack |
| 12:17 | mit.self.tengentsu | 2.0s | attack |
| 12:33 | mit.self.tengentsu | 2.0s | 你好，远处世界 |
| 13:00 | mit.self.tengentsu | 2.0s | 太阳射线 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:19、14:15–14:30、15:15–15:30、16:15–16:30、17:15–17:30、18:15–18:30

职业攻略：[guides/ai.sam.md](../guides/ai.sam.md)

## 诗人（ai.bard）

- 减伤条目 16，爆发窗口 11

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 1:21 | mit.party.natures_minne | 3.0s | 大功率波动炮P |
| 1:48 | mit.party.troubadour | 3.0s | 扩散波动炮P |
| 3:55 | mit.party.troubadour | 3.0s | 欧米茄陨石流星 |
| 4:04 | mit.party.natures_minne | 3.0s | 宇宙记忆 |
| 6:16 | mit.party.natures_minne | 3.0s | 严重错误：同步 |
| 6:50 | mit.party.troubadour | 3.0s | 严重错误 |
| 8:25 | mit.party.troubadour | 3.0s | 蓝屏 |
| 9:01 | mit.party.natures_minne | 3.0s | 代码：＊能＊（德尔塔） |
| 10:24 | mit.party.troubadour | 3.0s | 代码：＊能＊（西格玛） |
| 11:53 | mit.party.natures_minne | 3.0s | 代码：＊能＊（欧米茄） |
| 12:34 | mit.party.troubadour | 3.0s | 你好，近处世界 |
| 14:29 | mit.party.troubadour | 3.0s | 宇宙记忆 |
| 15:44 | mit.party.natures_minne | 3.0s | 波动炮 |
| 16:18 | mit.party.troubadour | 3.0s | 波动炮 |
| 17:50 | mit.party.troubadour | 3.0s | 魔数 |
| 18:07 | mit.party.natures_minne | 3.0s | 魔数 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:25、12:05–12:25、14:15–14:35、16:15–16:35、18:15–18:35

职业攻略：[guides/ai.bard.md](../guides/ai.bard.md)

## 机工士（ai.mch）

- 减伤条目 16，爆发窗口 11

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.party.dismantle | 0.0s | 代码：＊能＊ |
| 1:48 | mit.party.tactician | 3.0s | 扩散波动炮P |
| 2:14 | mit.party.dismantle | 3.0s | 太阳射线 |
| 3:55 | mit.party.tactician | 3.0s | 欧米茄陨石流星 |
| 5:12 | mit.party.dismantle | 3.0s | attack |
| 6:50 | mit.party.tactician | 3.0s | 严重错误 |
| 8:25 | mit.party.tactician | 3.0s | 蓝屏 |
| 8:45 | mit.party.dismantle | 3.0s | 太阳射线 |
| 10:24 | mit.party.tactician | 3.0s | 代码：＊能＊（西格玛） |
| 11:36 | mit.party.dismantle | 3.0s | 太阳射线 |
| 12:34 | mit.party.tactician | 3.0s | 你好，近处世界 |
| 14:29 | mit.party.tactician | 3.0s | 宇宙记忆 |
| 15:07 | mit.party.dismantle | 3.0s | 宇宙龙炎 |
| 16:18 | mit.party.tactician | 3.0s | 波动炮 |
| 17:25 | mit.party.dismantle | 3.0s | 宇宙流星 |
| 17:50 | mit.party.tactician | 3.0s | 魔数 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20、14:15–14:30、16:15–16:30、18:15–18:30

职业攻略：[guides/ai.mch.md](../guides/ai.mch.md)

## 黑魔法师（ai.blm）

- 减伤条目 15，爆发窗口 11

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:00 | mit.self.manaward | 0.0s | 代码：＊能＊ |
| 1:48 | mit.party.addle | 3.0s | 扩散波动炮P |
| 2:14 | mit.self.manaward | 3.0s | 太阳射线 |
| 3:55 | mit.party.addle | 3.0s | 欧米茄陨石流星 |
| 5:12 | mit.self.manaward | 3.0s | attack |
| 6:50 | mit.party.addle | 3.0s | 严重错误 |
| 8:25 | mit.party.addle | 3.0s | 蓝屏 |
| 8:45 | mit.self.manaward | 3.0s | 太阳射线 |
| 10:24 | mit.party.addle | 3.0s | 代码：＊能＊（西格玛） |
| 11:36 | mit.self.manaward | 3.0s | 太阳射线 |
| 12:34 | mit.party.addle | 3.0s | 你好，近处世界 |
| 14:29 | mit.party.addle | 3.0s | 宇宙记忆 |
| 15:07 | mit.self.manaward | 3.0s | 宇宙龙炎 |
| 16:18 | mit.party.addle | 3.0s | 波动炮 |
| 17:50 | mit.party.addle | 3.0s | 魔数 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:25、12:05–12:25、14:15–14:35、16:15–16:35、18:15–18:35

职业攻略：[guides/ai.blm.md](../guides/ai.blm.md)