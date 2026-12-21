# 亚历山大绝境战（TEA）动态阶段与 v2 蒸馏报告

当前基准：[副本轴](../encounters/ultimate/tea.encounter.json) · [tea 规格](../../tools/specs/ultimate/tea.phases.json) · [样本与判据](../../tools/specs/ultimate/tea.replay.json) · [复跑步骤](../../tools/README.md)。

## 重构前后对比（v1 基准 → v2 玩家响应蒸馏）

| 指标 | 重构前（v1） | 重构后（v2） | 说明 |
|---|---:|---:|---|
| 阶段数 | 7 | 7 | `p1`、`p2`、`p3`、`p4`、`p5`、`p5-end`、`p6`（保留全部现有边界触发器） |
| 保留事件数 | 275（12 可跳过） | 166（6 可跳过） | 4 信号玩家响应蒸馏 + `keepActions` 显式保留关键边界/机制/狂暴（净剪枝 39.6%） |
| 同步点数 | 36 | 36 | 保持全部阶段入口与关键校时点 |
| `unknown_*` 未命名技能 | 15 | 0 | 无伤提示类 `unknown_*` 已由 4 信号蒸馏自动剪除 |
| 击退分类 | 未按玩家防击退校准 | 14 处 `Knockback` | `18484`、`19279`、`18517`、`18519`、`18883` 均带 `"knockback-immune-valid"` |
| 换坦标记（`"tank-swap"`） | 未区分 | 28 处 | 严格按挑衅/退避率与坦克受击率标注 |
| 实体 `targets[]` | 空（`missing-data-id-11349`） | `[{ id: "boss", dataId: 11349, name: "Perfect Alexander" }]` | 补齐完美亚历山大实体映射（`missing-data-id` 归零） |
| `unresolved` 未决项 | 39（38 时序不收敛 + 1 缺实体） | 57（57 时序不收敛 + 0 缺实体） | 44 项为国服日志 `攻击` 平砍受击方差，其余 13 项为机制时间漂移 |
| L1/L2 校验 | 通过 | `PASS`（0 Error, 0 Warning） | `validate --level=L2` 通过（`ScheduleHash: 41fe8ae2b97a0747`） |
| 全量历史回放 | 24/24 + 120/120 | 24/24 + 120/120（144/144，100% PASS） | `replay-baselines.py` 训练集 9/9 + 保留集 15/15 全部通过 |

## 事件构成与 `keepActions` 摘要

- 事件分布（共 166 条）：`TankBuster` 100（含 28 处 `"tank-swap"`；因国服日志平砍名为 `攻击`，其中包含 61 条 `攻击` 平砍记录，另有 1 条 `攻击` 归入 `MultiHit`）、`Raidwide` 26（含 `p2` `keepActions` 保留的 `18492 终审闭庭`）、`MultiHit` 14、`Knockback` 14（均带 `"knockback-immune-valid"`）、`Mechanic` 12（经 `keepActions` 保留：`p3` `18522 时间停止`、`p4` `18543 时空潜行阵列`/`18542 次元断绝阵列`、`p5` `19029 召唤亚历山大`/`18552 神圣审判`、`p6` `18557 终审判决`/`18558 行动命令`/`18559 静止命令`/`18555 未来观测α`/`19219 未来观测β`/`18582 时空干涉`/`18583 时间牢狱` 42s 狂暴读条）。

活体液体缺少可靠退场边沿，以双体旋风确认。终审判决后顺序随机的两种读条不适合校时。 每场按实测边界切段，备用读条按相对时距中位数校时。退场阈值是同一实例不可选中时的血量保护，不是单独的转场条件。

检查集出现零血暂离：19029 后约 9.2 秒暂离、10.4 秒恢复；12 秒只解除保护，不定时切段，必须再遇到同实例低血量退场。两份报告的轨迹近乎完全相同，可能是同一队不同上传。调参后无新增确认集，补做分层三折重合成。

### tea · 合成 9 / 检查 15 / 确认 0（正常 24/24 · 漏读 120/120）

旧轴在 9 条合成日志上最后均处于 `p1`。新轴正常 24/24，逐一漏读 120/120。下表为正常路径相对本段开战的入段范围，恢复等待按漏读路径实测，时钟误差为恢复瞬间最大绝对值。

| 节点 | 入段范围（秒） | 主读条或退场演员 | 备用读条 | 备用等待（秒） | 时钟误差（毫秒） |
|---|---:|---|---|---:|---:|
| p2 | 134.278–164.348 | 18882 | 18494 | 2.955–3.041 | 48 |
| p3 | 273.890–326.815 | 18522 | 19072 | 24.426–24.518 | 47 |
| p4 | 315.925–368.832 | 18543 | 18523 | 15.431–15.485 | 47 |
| p5 | 478.696–531.663 | 19029 | 18552 | 10.403–10.469 | 36 |
| p5-end | 521.647–614.772 | 退场 11347 | — | — | — |
| p6 | 603.021–696.149 | 18557 | 18555 | 48.348–48.749 | 234 |

回放检查阶段顺序、入段时刻和阶段时钟，不验证每次伤害、读条可见性或真机帧。备用锚点出现前存在等待，错过的动作不应补发。

## 历史静态轴与职业草稿（已失效，勿部署）

- 版本：5.1　区域 59　副本 ID 887
- 时长：16:47　事件：359
- 以下旧表仅供对照，不对应当前副本哈希；职业轴需要重新生成和验证。

| 段 | 时间 | 机制 | 读条 | 威胁 |
|---|---|---|---|---|
| p1 | 0:00 | 神圣大审判 | 1500ms | Low |
| p1 | 0:01 | 神圣大审判 | 1500ms | Low |
| p1 | 0:02 | 神圣大审判 | 1500ms | Low |
| p1 | 0:03 | attack | 0ms | Low |
| p1 | 0:03 | 神圣大审判 | 1500ms | Low |
| p1 | 0:04 | 神圣大审判 | 1500ms | Low |
| p1 | 0:06 | 神圣大审判 | 0ms | Low |
| p1 | 0:06 | 株连 | 4961ms | Lethal |
| p1 | 0:06 | attack | 0ms | Low |
| p1 | 0:08 | 神圣大审判 | 0ms | Low |
| p1 | 0:09 | attack | 0ms | Low |
| p1 | 0:10 | 神圣大审判 | 0ms | Low |
| p1 | 0:11 | 流体摆动 | 0ms | High |
| p1 | 0:15 | 倾泻 | 3977ms | High |
| p1 | 0:18 | unknown_4895 | 0ms | Low |
| p1 | 0:20 | attack | 0ms | Low |
| p1 | 0:21 | 时空干涉 | 4959ms | Low |
| p1 | 0:23 | attack | 0ms | Low |
| p1 | 0:25 | attack | 0ms | Low |
| p1 | 0:26 | attack | 0ms | Low |
| p1 | 0:29 | attack | 0ms | Low |
| p1 | 0:29 | 时间牢狱 | 42000ms | Low |
| p1 | 0:33 | 万变水波 | 2998ms | Low |
| p1 | 0:33 | attack | 0ms | Low |
| p1 | 0:34 | attack | 0ms | Low |
| p1 | 0:35 | 离别之手 | 0ms | Low |
| p1 | 0:36 | 万变水波 | 3000ms | Low |
| p1 | 0:37 | 流体摆动 | 0ms | High |
| p1 | 0:37 | 流体强袭 | 0ms | Medium |
| p1 | 0:38 | 万变水波 | 0ms | Lethal |
| p1 | 0:39 | attack | 0ms | Low |
| p1 | 0:39 | 污染蒸汽 | 0ms | Low |
| p1 | 0:39 | 苦痛之手 | 2998ms | Low |
| p1 | 0:40 | attack | 0ms | Low |
| p1 | 0:41 | 填充水压 | 0ms | Low |
| p1 | 0:42 | attack | 0ms | Low |
| p1 | 0:43 | attack | 0ms | Low |
| p1 | 0:45 | attack | 0ms | Low |
| p1 | 0:46 | 复杂性还原 | 0ms | Medium |
| p1 | 0:47 | 复杂性还原 | 0ms | Medium |
| p1 | 0:47 | attack | 0ms | Low |
| p1 | 0:48 | attack | 0ms | Low |
| p1 | 0:50 | 污染蒸汽 | 0ms | Low |
| p1 | 0:50 | attack | 0ms | Low |
| p1 | 0:52 | attack | 0ms | Low |
| p1 | 0:53 | 复杂性还原 | 0ms | Medium |
| p1 | 0:53 | attack | 0ms | Low |
| p1 | 0:54 | 复杂性还原 | 0ms | Low |
| p1 | 0:55 | attack | 0ms | Low |
| p1 | 0:56 | 流体摆动 | 0ms | High |
| p1 | 0:56 | 流体强袭 | 0ms | Low |
| p1 | 0:56 | attack | 0ms | Low |
| p1 | 0:59 | attack | 0ms | High |
| p1 | 1:02 | attack | 0ms | Low |
| p1 | 1:06 | 万变水波 | 2995ms | Low |
| p1 | 1:06 | 苦痛之手 | 2996ms | Low |
| p1 | 1:09 | 万变水波 | 3000ms | Low |
| p1 | 1:11 | attack | 0ms | Low |
| p1 | 1:11 | 万变水波 | 0ms | High |
| p1 | 1:11 | 冲洗 | 3000ms | Low |
| p1 | 1:14 | attack | 0ms | Low |
| p1 | 1:14 | 冲洗 | 3000ms | Low |
| p1 | 1:14 | 万变水波 | 0ms | Low |
| p1 | 1:17 | attack | 0ms | Low |
| p1 | 1:18 | attack | 0ms | Low |
| p1 | 1:20 | attack | 0ms | Low |
| p1 | 1:20 | 溅开 | 0ms | Medium |
| p1 | 1:21 | attack | 0ms | Low |
| p1 | 1:22 | 溅开 | 0ms | Low |
| p1 | 1:23 | 溅开 | 0ms | Low |
| p1 | 1:24 | 溅开 | 0ms | Low |
| p1 | 1:24 | attack | 0ms | Low |
| p1 | 1:25 | 溅开 | 0ms | Low |
| p1 | 1:25 | 苦痛之手 | 2985ms | Low |
| p1 | 1:26 | 排水 | 0ms | High |
| p1 | 1:26 | 溅开 | 0ms | Low |
| p1 | 1:26 | 万变水波 | 3000ms | Low |
| p1 | 1:27 | 倾泻 | 3974ms | Lethal |
| p1 | 1:29 | attack | 0ms | Medium |
| p1 | 1:32 | attack | 0ms | Low |
| p1 | 1:33 | attack | 0ms | Low |
| p1 | 1:35 | 液体监狱 | 0ms | Low |
| p1 | 1:35 | attack | 0ms | Low |
| p1 | 1:39 | attack | 0ms | Low |
| p1 | 1:57 | 鹰式破坏炮 | 0ms | Low |
| p1 | 2:00 | 鹰式破坏炮 | 0ms | Low |
| p1 | 2:02 | 鹰式破坏炮 | 0ms | Low |
| p1 | 2:04 | 鹰式破坏炮 | 0ms | Low |
| p1 | 2:05 | 阿尔法之剑 | 0ms | Medium |
| p1 | 2:06 | 鹰式破坏炮 | 0ms | Low |
| p1 | 2:06 | 超级摧毁者冲击 | 0ms | High |
| p1 | 2:09 | 鹰式破坏炮 | 0ms | Low |
| p1 | 2:10 | 阿尔法之剑 | 0ms | Medium |
| p1 | 2:11 | 鹰式破坏炮 | 0ms | Low |
| p1 | 2:11 | 超级摧毁者冲击 | 0ms | Medium |
| p1 | 2:13 | 鹰式破坏炮 | 0ms | Low |
| p1 | 2:14 | 阿尔法之剑 | 0ms | High |
| p1 | 2:15 | 鹰式破坏炮 | 0ms | Low |
| p1 | 2:16 | 超级摧毁者冲击 | 0ms | Low |
| p1 | 2:17 | 鹰式破坏炮 | 0ms | Low |
| p1 | 2:19 | 阿尔法之剑 | 0ms | Low |
| p1 | 2:20 | 超级摧毁者冲击 | 0ms | Low |
| p1 | 2:24 | 正义飞踢 | 0ms | High |
| p1 | 2:32 | attack | 0ms | Low |
| p1 | 2:32 | 龙卷风 | 3968ms | High |
| p1 | 2:35 | 非最终审判 | 3968ms | Low |
| p1 | 2:39 | attack | 0ms | Low |
| p1 | 2:41 | Combined DoTs | 0ms | Low |
| p1 | 2:42 | attack | 0ms | Low |
| p1 | 2:42 | 系统连接 | 2989ms | Low |
| p1 | 2:45 | attack | 0ms | Low |
| p1 | 2:48 | attack | 0ms | Low |
| p1 | 2:48 | 激光战轮 | 5973ms | Low |
| p1 | 2:51 | attack | 0ms | Low |
| p1 | 2:51 | 制导 | 1962ms | Low |
| p1 | 2:53 | 鹰式破坏炮 | 5000ms | Low |
| p1 | 2:54 | 激光战轮 | 6000ms | Low |
| p1 | 2:55 | 鹰式破坏炮 | 5000ms | Low |
| p1 | 2:57 | 光子炮 | 2985ms | Low |
| p1 | 2:58 | 鹰式破坏炮 | 5000ms | Low |
| p1 | 2:59 | attack | 0ms | Low |
| p1 | 3:00 | 光子炮 | 0ms | Lethal |
| p1 | 3:07 | attack | 0ms | Low |
| p1 | 3:07 | 回旋碎踢 | 2985ms | Low |
| p1 | 3:10 | attack | 0ms | Low |
| p1 | 3:13 | attack | 0ms | Low |
| p1 | 3:15 | 冲击波 | 0ms | High |
| p1 | 3:15 | 冲击雷 | 0ms | High |
| p1 | 3:16 | attack | 0ms | Low |
| p1 | 3:19 | 导弹齐发 | 2988ms | Low |
| p1 | 3:19 | attack | 0ms | Low |
| p1 | 3:22 | attack | 0ms | Medium |
| p1 | 3:23 | 大地导弹 | 2986ms | Low |
| p1 | 3:25 | attack | 0ms | Low |
| p1 | 3:25 | 隐形地雷散布 | 2986ms | Low |
| p1 | 3:26 | 大地导弹 | 3000ms | Low |
| p1 | 3:28 | attack | 0ms | Low |
| p1 | 3:28 | 隐形地雷散布 | 3000ms | Low |
| p1 | 3:30 | 地雷爆炸 | 0ms | High |
| p1 | 3:30 | 寒冰导弹 | 0ms | Low |
| p1 | 3:30 | 计数 | 0ms | Low |
| p1 | 3:31 | 地雷爆炸 | 0ms | Low |
| p1 | 3:31 | attack | 0ms | Low |
| p1 | 3:34 | attack | 0ms | Low |
| p1 | 3:35 | attack | 0ms | Medium |
| p1 | 3:37 | attack | 0ms | Low |
| p1 | 3:42 | 终审开庭 | 3965ms | Low |
| p1 | 3:44 | attack | 0ms | Low |
| p1 | 3:44 | 冲击雷 | 0ms | High |
| p1 | 3:44 | 冲击波 | 0ms | High |
| p1 | 3:47 | attack | 0ms | Low |
| p1 | 3:48 | attack | 0ms | Low |
| p1 | 3:49 | 限制器减档 | 1959ms | Low |
| p1 | 3:49 | 大火炎放射 | 3875ms | Low |
| p1 | 3:53 | 大火炎放射 | 0ms | Medium |
| p1 | 3:54 | attack | 0ms | Low |
| p1 | 3:57 | attack | 0ms | Low |
| p1 | 4:00 | attack | 0ms | Low |
| p1 | 4:01 | 龙卷风 | 3964ms | High |
| p1 | 4:03 | attack | 0ms | Low |
| p1 | 4:04 | attack | 0ms | Low |
| p1 | 4:06 | attack | 0ms | Low |
| p1 | 4:07 | attack | 0ms | Low |
| p1 | 4:09 | attack | 0ms | Low |
| p1 | 4:10 | attack | 0ms | Low |
| p1 | 4:12 | attack | 0ms | Low |
| p1 | 4:13 | attack | 0ms | Low |
| p1 | 4:14 | 冲击雷 | 0ms | High |
| p1 | 4:14 | 冲击波 | 0ms | High |
| p1 | 4:16 | attack | 0ms | Low |
| p1 | 4:19 | attack | 0ms | Low |
| p1 | 4:22 | attack | 0ms | Low |
| p1 | 4:23 | attack | 0ms | Medium |
| p1 | 4:25 | attack | 0ms | Low |
| p1 | 4:27 | 螺旋桨强风 | 5974ms | Low |
| p1 | 4:30 | 终审闭庭 | 4995ms | Low |
| p1 | 4:36 | attack | 0ms | Medium |
| p1 | 4:39 | attack | 0ms | Low |
| p1 | 4:42 | 光子炮 | 2981ms | Low |
| p1 | 4:45 | 光子炮 | 0ms | High |
| p1 | 4:50 | 双重火箭飞拳 | 3963ms | Lethal |
| p1 | 5:02 | 时间停止 | 7976ms | Low |
| p1 | 5:13 | 重罚神判 | 0ms | High |
| p1 | 5:13 | 誓约神判 | 0ms | Low |
| p1 | 5:15 | 大火炎放射 | 0ms | High |
| p1 | 5:15 | 阿尔法之剑 | 0ms | High |
| p1 | 5:16 | 阿尔法之剑 | 0ms | Low |
| p1 | 5:17 | 阿尔法之剑 | 0ms | Low |
| p1 | 5:18 | 大火炎放射 | 0ms | Low |
| p1 | 5:27 | 神罚射线 | 4993ms | Lethal |
| p1 | 5:34 | attack | 0ms | Low |
| p1 | 5:35 | 圣炎 | 0ms | Lethal |
| p1 | 5:37 | 圣炎 | 0ms | Low |
| p1 | 5:39 | 圣炎 | 0ms | Low |
| p1 | 5:41 | attack | 0ms | Low |
| p1 | 5:44 | 时空潜行阵列 | 3967ms | Low |
| p1 | 5:55 | unknown_4871 | 0ms | Low |
| p1 | 6:00 | 审判结晶 | 2987ms | Low |
| p1 | 6:09 | 审判结晶 | 0ms | Medium |
| p1 | 6:09 | 声援 | 0ms | Low |
| p1 | 6:10 | 以太炸弹 | 0ms | Medium |
| p1 | 6:12 | 以太炸弹 | 0ms | Low |
| p1 | 6:13 | 以太炸弹 | 0ms | Low |
| p1 | 6:14 | 结晶破碎 | 0ms | Lethal |
| p1 | 6:15 | unknown_4a4f | 0ms | Low |
| p1 | 6:15 | 结晶破碎 | 0ms | Low |
| p1 | 6:20 | 大火炎放射 | 0ms | Medium |
| p1 | 6:22 | 大火炎放射 | 0ms | Low |
| p1 | 6:24 | 大火炎放射 | 0ms | Low |
| p1 | 6:26 | 时空潜行 | 4988ms | Low |
| p1 | 6:31 | 超级跳跃 | 3868ms | Low |
| p1 | 6:35 | 超级跳跃 | 0ms | High |
| p1 | 6:36 | unknown_4a50 | 0ms | Low |
| p1 | 6:39 | 重罚神判 | 0ms | Medium |
| p1 | 6:39 | 连带神判 | 0ms | Low |
| p1 | 6:39 | 誓约神判 | 0ms | Low |
| p1 | 6:40 | 十字圣礼 | 0ms | Low |
| p1 | 6:46 | 阿尔法之剑 | 0ms | High |
| p1 | 6:47 | 阿尔法之剑 | 0ms | Low |
| p1 | 6:48 | 阿尔法之剑 | 0ms | Low |
| p1 | 6:52 | attack | 0ms | Low |
| p1 | 6:56 | 神罚射线 | 4956ms | Lethal |
| p1 | 7:03 | attack | 0ms | Low |
| p1 | 7:06 | 圣炎 | 0ms | Lethal |
| p1 | 7:08 | 圣炎 | 0ms | Low |
| p1 | 7:11 | 圣炎 | 0ms | Low |
| p1 | 7:13 | attack | 0ms | Low |
| p1 | 7:16 | 次元断绝阵列 | 3963ms | Low |
| p1 | 7:24 | 超级跳跃 | 3879ms | Low |
| p1 | 7:26 | 限制器减档 | 1959ms | Low |
| p1 | 7:28 | 超级跳跃 | 0ms | Low |
| p1 | 7:28 | 系统连接 | 2985ms | Low |
| p1 | 7:30 | 末世宣言 | 0ms | Low |
| p1 | 7:31 | 末世宣言 | 0ms | Low |
| p1 | 7:31 | 忏悔区 | 2982ms | Low |
| p1 | 7:32 | 末世宣言 | 0ms | Low |
| p1 | 7:33 | 末世宣言 | 0ms | Low |
| p1 | 7:34 | 激光战轮 | 5977ms | Low |
| p1 | 7:34 | 末世宣言 | 0ms | Low |
| p1 | 7:35 | 末世宣言 | 0ms | Low |
| p1 | 7:40 | 激光战轮 | 6000ms | Low |
| p1 | 7:41 | 阿尔法之剑 | 0ms | High |
| p1 | 7:42 | 十字圣礼 | 5967ms | Low |
| p1 | 7:43 | 超级摧毁者冲击 | 0ms | Medium |
| p1 | 7:46 | 阿尔法之剑 | 0ms | High |
| p1 | 7:46 | 罪恶感 | 0ms | Medium |
| p1 | 7:47 | 超级摧毁者冲击 | 0ms | Medium |
| p1 | 7:50 | 阿尔法之剑 | 0ms | Medium |
| p1 | 7:50 | 罪恶感 | 0ms | Medium |
| p1 | 7:51 | 超级摧毁者冲击 | 0ms | Low |
| p1 | 7:54 | 导弹齐发 | 2982ms | Low |
| p1 | 7:54 | 阿尔法之剑 | 0ms | Low |
| p1 | 7:55 | 罪恶感 | 0ms | Medium |
| p1 | 7:56 | 净化射线 | 4983ms | High |
| p1 | 7:56 | 超级摧毁者冲击 | 0ms | Low |
| p1 | 8:05 | 计数 | 0ms | Low |
| p1 | 8:05 | attack | 0ms | Low |
| p1 | 8:10 | 百万神圣 | 3965ms | Lethal |
| p1 | 8:16 | attack | 0ms | Low |
| p1 | 8:17 | 百万神圣 | 3964ms | Lethal |
| p1 | 8:19 | attack | 0ms | Low |
| p1 | 8:27 | 召唤亚历山大 | 2984ms | Low |
| p1 | 8:36 | 正义风暴 | 0ms | High |
| p1 | 8:38 | 神圣审判 | 75000ms | Low |
| p1 | 8:38 | 黑暗命运 | 25000ms | Low |
| p1 | 8:41 | 正义震荡波 | 0ms | Medium |
| p1 | 8:45 | 正义震荡波 | 0ms | Medium |
| p1 | 8:48 | 正义震荡波 | 0ms | Medium |
| p1 | 8:51 | 正义震荡波 | 0ms | Medium |
| p1 | 8:54 | 正义震荡波 | 0ms | High |
| p1 | 8:57 | 正义震荡波 | 0ms | High |
| p1 | 9:00 | 正义震荡波 | 0ms | High |
| p1 | 9:03 | 正义震荡波 | 0ms | High |
| p1 | 9:06 | 正义震荡波 | 0ms | Low |
| p1 | 9:46 | 神圣审判 | 0ms | Low |
| p1 | 9:47 | unknown_4a5a | 4998ms | Low |
| p1 | 10:02 | 神圣审判 | 0ms | Lethal |
| p1 | 11:05 | attack | 0ms | Low |
| p1 | 11:10 | 终审判决 | 3966ms | Low |
| p1 | 11:15 | attack | 0ms | Low |
| p1 | 11:17 | 静止命令 | 3962ms | Low |
| p1 | 11:21 | 静止命令 | 0ms | Low |
| p1 | 11:28 | attack | 0ms | Medium |
| p1 | 11:28 | 行动命令 | 3966ms | Low |
| p1 | 11:30 | 静止命令 | 0ms | Low |
| p1 | 11:32 | 行动命令 | 0ms | Low |
| p1 | 11:34 | 行动命令 | 0ms | Low |
| p1 | 11:35 | attack | 0ms | Low |
| p1 | 11:39 | 制导 | 2981ms | Low |
| p1 | 11:44 | 群体断罪 | 0ms | Low |
| p1 | 11:45 | 制导 | 2979ms | Low |
| p1 | 11:49 | attack | 0ms | Low |
| p1 | 11:50 | 个体断罪 | 0ms | High |
| p1 | 11:56 | unknown_4895 | 0ms | Low |
| p1 | 11:58 | 未来观测α | 4980ms | Low |
| p1 | 12:07 | 未来确定α | 22000ms | Low |
| p1 | 12:12 | unknown_4898 | 980ms | Low |
| p1 | 12:19 | unknown_48a4 | 0ms | Low |
| p1 | 12:19 | unknown_48a6 | 0ms | Low |
| p1 | 12:20 | unknown_48a5 | 0ms | Low |
| p1 | 12:20 | unknown_49aa | 982ms | Low |
| p1 | 12:22 | unknown_489f | 0ms | Low |
| p1 | 12:23 | unknown_489f | 0ms | Low |
| p1 | 12:29 | 未来确定α | 22000ms | Low |
| p1 | 12:39 | 污名神判 | 0ms | High |
| p1 | 12:39 | 连带神判 | 0ms | High |
| p1 | 12:40 | 重罚神判 | 0ms | High |
| p1 | 12:40 | 十字圣礼 | 0ms | Low |
| p1 | 12:41 | 十字圣礼 | 0ms | Low |
| p1 | 12:44 | attack | 0ms | Low |
| p1 | 12:49 | 行动命令 | 0ms | Low |
| p1 | 12:51 | 加重诛罚 | 2989ms | Low |
| p1 | 12:57 | 加重诛罚 | 0ms | Medium |
| p1 | 12:58 | 诛罚 | 4956ms | Lethal |
| p1 | 12:58 | 加重诛罚 | 0ms | Low |
| p1 | 12:59 | 加重诛罚 | 0ms | Low |
| p1 | 13:11 | unknown_4895 | 0ms | Low |
| p1 | 13:13 | 未来观测β | 4999ms | Low |
| p1 | 13:22 | 未来确定β | 35000ms | Low |
| p1 | 13:33 | unknown_489c | 0ms | Low |
| p1 | 13:35 | unknown_489c | 0ms | Low |
| p1 | 13:35 | unknown_489b | 0ms | Low |
| p1 | 13:36 | unknown_48a6 | 0ms | Low |
| p1 | 13:37 | unknown_489d | 0ms | Low |
| p1 | 13:48 | unknown_489e | 0ms | Low |
| p1 | 13:56 | 未来确定β | 35000ms | Low |
| p1 | 14:06 | attack | 0ms | Low |
| p1 | 14:09 | 誓约神判 | 0ms | Low |
| p1 | 14:10 | 正义之跃 | 0ms | High |
| p1 | 14:15 | 连带神判 | 0ms | High |
| p1 | 14:21 | 拜火圣礼 | 0ms | Low |
| p1 | 14:31 | 加重诛罚 | 2986ms | Low |
| p1 | 14:34 | attack | 0ms | Low |
| p1 | 14:37 | 加重诛罚 | 0ms | Lethal |
| p1 | 14:38 | 诛罚 | 4961ms | Lethal |
| p1 | 14:38 | 加重诛罚 | 0ms | Low |
| p1 | 14:39 | 加重诛罚 | 0ms | Low |
| p1 | 14:46 | attack | 0ms | Low |
| p1 | 14:50 | 神圣大审判 | 2989ms | Low |
| p1 | 14:55 | attack | 0ms | Low |
| p1 | 14:57 | 神圣大审判 | 1500ms | Low |
| p1 | 14:58 | 神圣大审判 | 1500ms | Low |
| p1 | 14:58 | attack | 0ms | Low |
| p1 | 14:59 | 神圣大审判 | 1500ms | Low |
| p1 | 15:00 | 神圣大审判 | 1500ms | Low |
| p1 | 15:01 | attack | 0ms | Low |
| p1 | 15:02 | 神圣大审判 | 1500ms | Low |
| p1 | 15:05 | 神圣大审判 | 0ms | Low |
| p1 | 15:05 | 株连 | 4999ms | Lethal |
| p1 | 15:07 | 神圣大审判 | 0ms | Low |
| p1 | 15:09 | 神圣大审判 | 0ms | Low |
| p1 | 15:23 | 加重诛罚 | 2983ms | Low |
| p1 | 15:26 | 神圣大审判 | 1476ms | Low |
| p1 | 15:29 | 加重诛罚 | 0ms | Lethal |
| p1 | 15:31 | 诛罚 | 4986ms | Lethal |
| p1 | 15:31 | 加重诛罚 | 0ms | Low |
| p1 | 15:32 | 加重诛罚 | 0ms | Low |
| p1 | 15:32 | 神圣大审判 | 2992ms | Low |
| p1 | 15:49 | attack | 0ms | Low |

## 战士（ai.war）

- 减伤条目 43，爆发窗口 17

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.ally.nascent_flash | 2.0s | attack |
| 0:06 | mit.party.reprisal | 3.0s | 株连 |
| 0:20 | mit.self.thrill | 2.5s | attack |
| 0:37 | mit.self.bloodwhetting | 2.0s | 流体摆动 |
| 0:56 | mit.self.rampart | 3.0s | 流体摆动 |
| 0:59 | mit.self.vengeance | 3.0s | attack |
| 1:02 | mit.ally.nascent_flash | 2.0s | attack |
| 1:27 | mit.party.reprisal | 3.0s | 倾泻 |
| 2:10 | mit.ally.nascent_flash | 2.0s | 阿尔法之剑 |
| 2:32 | mit.self.rampart | 3.0s | attack |
| 2:51 | mit.self.thrill | 2.5s | attack |
| 3:00 | mit.party.reprisal | 3.0s | 光子炮 |
| 3:15 | mit.self.bloodwhetting | 2.0s | 冲击雷 |
| 3:30 | mit.self.vengeance | 3.0s | 地雷爆炸 |
| 4:01 | mit.party.reprisal | 3.0s | 龙卷风 |
| 4:45 | mit.ally.nascent_flash | 2.0s | 光子炮 |
| 4:50 | mit.self.rampart | 3.0s | 双重火箭飞拳 |
| 5:13 | mit.self.thrill | 2.5s | 重罚神判 |
| 5:15 | mit.party.reprisal | 3.0s | 大火炎放射 |
| 6:14 | mit.party.shake_it_off | 3.0s | 结晶破碎 |
| 6:35 | mit.ally.nascent_flash | 2.0s | 超级跳跃 |
| 6:46 | mit.party.reprisal | 3.0s | 阿尔法之剑 |
| 6:56 | mit.self.rampart | 3.0s | 神罚射线 |
| 7:06 | mit.self.vengeance | 3.0s | 圣炎 |
| 7:46 | mit.self.bloodwhetting | 2.0s | 阿尔法之剑 |
| 8:05 | mit.self.thrill | 2.5s | attack |
| 8:10 | mit.party.reprisal | 3.0s | 百万神圣 |
| 8:16 | mit.self.bloodwhetting | 2.0s | attack |
| 8:36 | mit.party.shake_it_off | 3.0s | 正义风暴 |
| 10:02 | mit.party.reprisal | 3.0s | 神圣审判 |
| 11:05 | mit.self.rampart | 3.0s | attack |
| 11:15 | mit.ally.nascent_flash | 2.0s | attack |
| 11:50 | mit.party.reprisal | 3.0s | 个体断罪 |
| 12:39 | mit.self.vengeance | 3.0s | 污名神判 |
| 12:44 | mit.ally.nascent_flash | 2.0s | attack |
| 12:57 | mit.party.reprisal | 3.0s | 加重诛罚 |
| 12:58 | mit.self.rampart | 3.0s | 诛罚 |
| 14:06 | mit.self.bloodwhetting | 2.0s | attack |
| 14:37 | mit.self.rampart | 3.0s | 加重诛罚 |
| 14:37 | mit.self.bloodwhetting | 2.0s | 加重诛罚 |
| 14:46 | mit.self.vengeance | 3.0s | attack |
| 15:01 | mit.self.thrill | 2.5s | attack |
| 15:05 | mit.party.reprisal | 3.0s | 株连 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:17、11:05–11:20、12:05–12:20、13:05–13:20、14:05–14:20、15:05–15:20、16:05–16:20

职业攻略：[guides/ai.war.md](../guides/ai.war.md)

## 骑士（ai.pld）

- 减伤条目 71，爆发窗口 17

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.ally.intervention | 3.0s | attack |
| 0:06 | mit.party.reprisal | 3.0s | 株连 |
| 0:06 | mit.ally.cover | 3.0s | attack |
| 0:11 | mit.self.sheltron | 3.0s | 流体摆动 |
| 0:37 | mit.self.sentinel | 3.0s | 流体摆动 |
| 0:37 | mit.ally.intervention | 3.0s | 流体强袭 |
| 0:38 | mit.party.divine_veil | 3.0s | 万变水波 |
| 0:56 | mit.self.sheltron | 3.0s | 流体摆动 |
| 0:59 | mit.self.rampart | 3.0s | attack |
| 1:11 | mit.ally.intervention | 3.0s | attack |
| 1:11 | mit.party.passage_of_arms | 3.0s | 万变水波 |
| 1:27 | mit.party.reprisal | 3.0s | 倾泻 |
| 1:29 | mit.self.sheltron | 3.0s | attack |
| 2:10 | mit.ally.intervention | 3.0s | 阿尔法之剑 |
| 2:11 | mit.ally.cover | 3.0s | 超级摧毁者冲击 |
| 2:14 | mit.self.sheltron | 3.0s | 阿尔法之剑 |
| 2:32 | mit.party.reprisal | 3.0s | 龙卷风 |
| 2:39 | mit.self.sentinel | 3.0s | attack |
| 2:42 | mit.ally.intervention | 3.0s | attack |
| 3:00 | mit.party.divine_veil | 3.0s | 光子炮 |
| 3:15 | mit.self.sheltron | 3.0s | 冲击雷 |
| 3:22 | mit.ally.intervention | 3.0s | attack |
| 3:30 | mit.self.rampart | 3.0s | 地雷爆炸 |
| 3:44 | mit.party.reprisal | 3.0s | 冲击波 |
| 3:53 | mit.ally.intervention | 3.0s | 大火炎放射 |
| 4:01 | mit.party.passage_of_arms | 3.0s | 龙卷风 |
| 4:14 | mit.self.sheltron | 3.0s | 冲击雷 |
| 4:45 | mit.ally.intervention | 3.0s | 光子炮 |
| 4:50 | mit.self.sentinel | 3.0s | 双重火箭飞拳 |
| 4:50 | mit.self.sheltron | 3.0s | 双重火箭飞拳 |
| 5:13 | mit.ally.cover | 3.0s | 重罚神判 |
| 5:15 | mit.party.reprisal | 3.0s | 大火炎放射 |
| 5:27 | mit.self.rampart | 3.0s | 神罚射线 |
| 5:27 | mit.self.sheltron | 3.0s | 神罚射线 |
| 5:34 | mit.ally.intervention | 3.0s | attack |
| 6:14 | mit.party.divine_veil | 3.0s | 结晶破碎 |
| 6:35 | mit.ally.intervention | 3.0s | 超级跳跃 |
| 6:46 | mit.party.reprisal | 3.0s | 阿尔法之剑 |
| 6:56 | mit.self.sentinel | 3.0s | 神罚射线 |
| 6:56 | mit.self.sheltron | 3.0s | 神罚射线 |
| 7:06 | mit.self.rampart | 3.0s | 圣炎 |
| 7:13 | mit.ally.intervention | 3.0s | attack |
| 7:41 | mit.party.passage_of_arms | 3.0s | 阿尔法之剑 |
| 7:46 | mit.self.sheltron | 3.0s | 阿尔法之剑 |
| 7:47 | mit.ally.intervention | 3.0s | 超级摧毁者冲击 |
| 7:50 | mit.ally.cover | 3.0s | 阿尔法之剑 |
| 8:10 | mit.party.divine_veil | 3.0s | 百万神圣 |
| 8:17 | mit.party.reprisal | 3.0s | 百万神圣 |
| 8:19 | mit.self.sheltron | 3.0s | attack |
| 10:02 | mit.party.reprisal | 3.0s | 神圣审判 |
| 11:05 | mit.self.rampart | 3.0s | attack |
| 11:15 | mit.self.bulwark | 3.0s | attack |
| 11:28 | mit.self.sheltron | 3.0s | attack |
| 11:35 | mit.ally.intervention | 3.0s | attack |
| 11:49 | mit.ally.cover | 3.0s | attack |
| 11:50 | mit.party.reprisal | 3.0s | 个体断罪 |
| 12:39 | mit.self.rampart | 3.0s | 污名神判 |
| 12:39 | mit.party.divine_veil | 3.0s | 连带神判 |
| 12:44 | mit.ally.intervention | 3.0s | attack |
| 12:58 | mit.self.sentinel | 3.0s | 诛罚 |
| 12:58 | mit.self.sheltron | 3.0s | 诛罚 |
| 14:06 | mit.self.sheltron | 3.0s | attack |
| 14:10 | mit.party.divine_veil | 3.0s | 正义之跃 |
| 14:34 | mit.ally.intervention | 3.0s | attack |
| 14:37 | mit.self.rampart | 3.0s | 加重诛罚 |
| 14:37 | mit.self.sheltron | 3.0s | 加重诛罚 |
| 15:05 | mit.party.reprisal | 3.0s | 株连 |
| 15:29 | mit.self.sentinel | 3.0s | 加重诛罚 |
| 15:29 | mit.self.sheltron | 3.0s | 加重诛罚 |
| 15:31 | mit.ally.cover | 3.0s | 诛罚 |
| 15:31 | mit.ally.intervention | 3.0s | 诛罚 |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:17、11:05–11:20、12:05–12:20、13:05–13:20、14:05–14:20、15:05–15:20、16:05–16:20

职业攻略：[guides/ai.pld.md](../guides/ai.pld.md)

## 白魔法师（ai.whm）

- 减伤条目 49，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.ally.benison | 2.5s | attack |
| 0:06 | mit.party.temperance | 3.0s | 株连 |
| 0:11 | mit.ally.aquaveil | 2.5s | 流体摆动 |
| 0:37 | mit.ally.benison | 2.5s | 流体摆动 |
| 0:38 | mit.party.liturgy | 3.0s | 万变水波 |
| 1:26 | mit.ally.aquaveil | 2.5s | 排水 |
| 1:27 | mit.party.plenary | 2.5s | 倾泻 |
| 1:29 | mit.ally.benison | 2.5s | attack |
| 2:14 | mit.ally.benison | 2.5s | 阿尔法之剑 |
| 2:32 | mit.party.plenary | 2.5s | 龙卷风 |
| 2:45 | mit.ally.benison | 2.5s | attack |
| 3:00 | mit.party.temperance | 3.0s | 光子炮 |
| 3:15 | mit.ally.aquaveil | 2.5s | 冲击雷 |
| 3:30 | mit.ally.benison | 2.5s | 地雷爆炸 |
| 3:44 | mit.party.liturgy | 3.0s | 冲击波 |
| 4:01 | mit.party.plenary | 2.5s | 龙卷风 |
| 4:14 | mit.ally.benison | 2.5s | 冲击雷 |
| 4:45 | mit.ally.benison | 2.5s | 光子炮 |
| 4:50 | mit.ally.aquaveil | 2.5s | 双重火箭飞拳 |
| 5:15 | mit.party.plenary | 2.5s | 大火炎放射 |
| 5:27 | mit.ally.benison | 2.5s | 神罚射线 |
| 6:14 | mit.party.temperance | 3.0s | 结晶破碎 |
| 6:35 | mit.ally.benison | 2.5s | 超级跳跃 |
| 6:46 | mit.party.plenary | 2.5s | 阿尔法之剑 |
| 6:56 | mit.ally.aquaveil | 2.5s | 神罚射线 |
| 7:06 | mit.ally.benison | 2.5s | 圣炎 |
| 7:46 | mit.ally.benison | 2.5s | 阿尔法之剑 |
| 7:56 | mit.party.plenary | 2.5s | 净化射线 |
| 8:05 | mit.ally.aquaveil | 2.5s | attack |
| 8:10 | mit.party.liturgy | 3.0s | 百万神圣 |
| 8:17 | mit.party.temperance | 3.0s | 百万神圣 |
| 8:19 | mit.ally.benison | 2.5s | attack |
| 8:57 | mit.party.plenary | 2.5s | 正义震荡波 |
| 10:02 | mit.party.plenary | 2.5s | 神圣审判 |
| 11:05 | mit.ally.benison | 2.5s | attack |
| 11:28 | mit.ally.aquaveil | 2.5s | attack |
| 11:35 | mit.ally.benison | 2.5s | attack |
| 11:50 | mit.party.temperance | 3.0s | 个体断罪 |
| 12:39 | mit.ally.benison | 2.5s | 污名神判 |
| 12:39 | mit.party.liturgy | 3.0s | 连带神判 |
| 12:57 | mit.party.plenary | 2.5s | 加重诛罚 |
| 12:58 | mit.ally.aquaveil | 2.5s | 诛罚 |
| 14:06 | mit.ally.benison | 2.5s | attack |
| 14:10 | mit.party.plenary | 2.5s | 正义之跃 |
| 14:37 | mit.ally.aquaveil | 2.5s | 加重诛罚 |
| 14:38 | mit.ally.benison | 2.5s | 诛罚 |
| 15:05 | mit.party.temperance | 3.0s | 株连 |
| 15:29 | mit.ally.benison | 2.5s | 加重诛罚 |
| 15:49 | mit.ally.aquaveil | 2.5s | attack |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:17、12:05–12:20、14:05–14:20、16:05–16:20

职业攻略：[guides/ai.whm.md](../guides/ai.whm.md)

## 学者（ai.sch）

- 减伤条目 47，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:06 | mit.party.sacred_soil | 3.0s | 株连 |
| 0:11 | mit.ally.excogitation | 3.0s | 流体摆动 |
| 0:37 | mit.ally.protraction | 3.0s | 流体摆动 |
| 0:38 | mit.party.fey_illumination | 3.0s | 万变水波 |
| 0:56 | mit.ally.excogitation | 3.0s | 流体摆动 |
| 1:11 | mit.party.seraph | 3.0s | 万变水波 |
| 1:27 | mit.party.sacred_soil | 3.0s | 倾泻 |
| 2:06 | mit.party.sacred_soil | 3.0s | 超级摧毁者冲击 |
| 2:10 | mit.ally.protraction | 3.0s | 阿尔法之剑 |
| 2:14 | mit.ally.excogitation | 3.0s | 阿尔法之剑 |
| 2:24 | mit.party.seraphism | 3.0s | 正义飞踢 |
| 3:00 | mit.party.fey_illumination | 3.0s | 光子炮 |
| 3:15 | mit.ally.excogitation | 3.0s | 冲击雷 |
| 3:30 | mit.ally.protraction | 3.0s | 地雷爆炸 |
| 3:44 | mit.party.sacred_soil | 3.0s | 冲击波 |
| 4:00 | mit.ally.excogitation | 3.0s | attack |
| 4:01 | mit.party.seraph | 3.0s | 龙卷风 |
| 4:50 | mit.ally.excogitation | 3.0s | 双重火箭飞拳 |
| 5:15 | mit.party.sacred_soil | 3.0s | 大火炎放射 |
| 5:27 | mit.ally.protraction | 3.0s | 神罚射线 |
| 5:35 | mit.ally.excogitation | 3.0s | 圣炎 |
| 6:09 | mit.party.sacred_soil | 3.0s | 审判结晶 |
| 6:14 | mit.party.seraph | 3.0s | 结晶破碎 |
| 6:46 | mit.party.sacred_soil | 3.0s | 阿尔法之剑 |
| 6:56 | mit.ally.excogitation | 3.0s | 神罚射线 |
| 7:06 | mit.ally.protraction | 3.0s | 圣炎 |
| 7:41 | mit.party.fey_illumination | 3.0s | 阿尔法之剑 |
| 7:46 | mit.ally.excogitation | 3.0s | 阿尔法之剑 |
| 8:10 | mit.party.sacred_soil | 3.0s | 百万神圣 |
| 8:16 | mit.ally.protraction | 3.0s | attack |
| 8:17 | mit.party.seraph | 3.0s | 百万神圣 |
| 8:45 | mit.party.seraphism | 3.0s | 正义震荡波 |
| 8:54 | mit.party.sacred_soil | 3.0s | 正义震荡波 |
| 10:02 | mit.party.sacred_soil | 3.0s | 神圣审判 |
| 11:05 | mit.ally.protraction | 3.0s | attack |
| 11:28 | mit.ally.excogitation | 3.0s | attack |
| 11:50 | mit.party.sacred_soil | 3.0s | 个体断罪 |
| 12:39 | mit.ally.protraction | 3.0s | 污名神判 |
| 12:39 | mit.party.sacred_soil | 3.0s | 连带神判 |
| 12:57 | mit.party.fey_illumination | 3.0s | 加重诛罚 |
| 12:58 | mit.ally.excogitation | 3.0s | 诛罚 |
| 14:10 | mit.party.sacred_soil | 3.0s | 正义之跃 |
| 14:37 | mit.ally.excogitation | 3.0s | 加重诛罚 |
| 14:38 | mit.ally.protraction | 3.0s | 诛罚 |
| 15:05 | mit.party.sacred_soil | 3.0s | 株连 |
| 15:29 | mit.ally.excogitation | 3.0s | 加重诛罚 |
| 15:49 | mit.ally.protraction | 3.0s | attack |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:17、12:05–12:20、14:05–14:20、16:05–16:20

职业攻略：[guides/ai.sch.md](../guides/ai.sch.md)

## 武士（ai.sam）

- 减伤条目 30，爆发窗口 17

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.self.tengentsu | 2.0s | attack |
| 0:11 | mit.party.feint | 3.0s | 流体摆动 |
| 0:20 | mit.self.tengentsu | 2.0s | attack |
| 0:37 | mit.self.tengentsu | 2.0s | 流体摆动 |
| 0:56 | mit.self.tengentsu | 2.0s | 流体摆动 |
| 1:26 | mit.self.tengentsu | 2.0s | 排水 |
| 2:10 | mit.self.tengentsu | 2.0s | 阿尔法之剑 |
| 2:14 | mit.party.feint | 3.0s | 阿尔法之剑 |
| 2:32 | mit.self.tengentsu | 2.0s | attack |
| 2:48 | mit.self.tengentsu | 2.0s | attack |
| 3:15 | mit.self.tengentsu | 2.0s | 冲击雷 |
| 3:30 | mit.self.tengentsu | 2.0s | 地雷爆炸 |
| 3:53 | mit.self.tengentsu | 2.0s | 大火炎放射 |
| 4:14 | mit.self.tengentsu | 2.0s | 冲击雷 |
| 4:45 | mit.self.tengentsu | 2.0s | 光子炮 |
| 4:50 | mit.party.feint | 3.0s | 双重火箭飞拳 |
| 5:27 | mit.self.tengentsu | 2.0s | 神罚射线 |
| 6:35 | mit.self.tengentsu | 2.0s | 超级跳跃 |
| 7:06 | mit.self.tengentsu | 2.0s | 圣炎 |
| 7:46 | mit.self.tengentsu | 2.0s | 阿尔法之剑 |
| 8:05 | mit.self.tengentsu | 2.0s | attack |
| 11:05 | mit.self.tengentsu | 2.0s | attack |
| 11:28 | mit.party.feint | 3.0s | attack |
| 11:35 | mit.self.tengentsu | 2.0s | attack |
| 12:39 | mit.self.tengentsu | 2.0s | 污名神判 |
| 14:06 | mit.self.tengentsu | 2.0s | attack |
| 14:38 | mit.self.tengentsu | 2.0s | 诛罚 |
| 14:55 | mit.self.tengentsu | 2.0s | attack |
| 15:29 | mit.self.tengentsu | 2.0s | 加重诛罚 |
| 15:49 | mit.self.tengentsu | 2.0s | attack |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:20、8:05–8:20、9:05–9:20、10:05–10:17、11:05–11:20、12:05–12:20、13:05–13:20、14:05–14:20、15:05–15:20、16:05–16:20

职业攻略：[guides/ai.sam.md](../guides/ai.sam.md)

## 诗人（ai.bard）

- 减伤条目 12，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:06 | mit.party.troubadour | 3.0s | 株连 |
| 0:38 | mit.party.natures_minne | 3.0s | 万变水波 |
| 3:00 | mit.party.troubadour | 3.0s | 光子炮 |
| 3:15 | mit.party.natures_minne | 3.0s | 冲击波 |
| 5:15 | mit.party.natures_minne | 3.0s | 大火炎放射 |
| 6:14 | mit.party.troubadour | 3.0s | 结晶破碎 |
| 8:10 | mit.party.troubadour | 3.0s | 百万神圣 |
| 8:17 | mit.party.natures_minne | 3.0s | 百万神圣 |
| 10:02 | mit.party.troubadour | 3.0s | 神圣审判 |
| 11:50 | mit.party.troubadour | 3.0s | 个体断罪 |
| 12:39 | mit.party.natures_minne | 3.0s | 连带神判 |
| 15:05 | mit.party.troubadour | 3.0s | 株连 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:17、12:05–12:25、14:05–14:25、16:05–16:25

职业攻略：[guides/ai.bard.md](../guides/ai.bard.md)

## 机工士（ai.mch）

- 减伤条目 14，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:06 | mit.party.tactician | 3.0s | 株连 |
| 0:11 | mit.party.dismantle | 3.0s | 流体摆动 |
| 2:14 | mit.party.dismantle | 3.0s | 阿尔法之剑 |
| 3:00 | mit.party.tactician | 3.0s | 光子炮 |
| 4:50 | mit.party.dismantle | 3.0s | 双重火箭飞拳 |
| 6:14 | mit.party.tactician | 3.0s | 结晶破碎 |
| 6:56 | mit.party.dismantle | 3.0s | 神罚射线 |
| 8:10 | mit.party.tactician | 3.0s | 百万神圣 |
| 8:57 | mit.party.dismantle | 3.0s | 正义震荡波 |
| 10:02 | mit.party.tactician | 3.0s | 神圣审判 |
| 11:50 | mit.party.tactician | 3.0s | 个体断罪 |
| 12:58 | mit.party.dismantle | 3.0s | 诛罚 |
| 15:05 | mit.party.tactician | 3.0s | 株连 |
| 15:29 | mit.party.dismantle | 3.0s | 加重诛罚 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:17、12:05–12:20、14:05–14:20、16:05–16:20

职业攻略：[guides/ai.mch.md](../guides/ai.mch.md)

## 黑魔法师（ai.blm）

- 减伤条目 12，爆发窗口 9

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:06 | mit.party.addle | 3.0s | 株连 |
| 0:11 | mit.self.manaward | 3.0s | 流体摆动 |
| 2:14 | mit.self.manaward | 3.0s | 阿尔法之剑 |
| 4:50 | mit.self.manaward | 3.0s | 双重火箭飞拳 |
| 6:14 | mit.party.addle | 3.0s | 结晶破碎 |
| 6:56 | mit.self.manaward | 3.0s | 神罚射线 |
| 8:10 | mit.party.addle | 3.0s | 百万神圣 |
| 10:02 | mit.party.addle | 3.0s | 神圣审判 |
| 11:50 | mit.party.addle | 3.0s | 个体断罪 |
| 12:58 | mit.self.manaward | 3.0s | 诛罚 |
| 15:05 | mit.party.addle | 3.0s | 株连 |
| 15:29 | mit.self.manaward | 3.0s | 加重诛罚 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:17、12:05–12:25、14:05–14:25、16:05–16:25

职业攻略：[guides/ai.blm.md](../guides/ai.blm.md)