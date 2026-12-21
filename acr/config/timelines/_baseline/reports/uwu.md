# 究极神兵绝境战（UWU）动态阶段与 v2 蒸馏报告

当前基准：[副本轴](../encounters/ultimate/uwu.encounter.json) · [阶段规格](../../tools/specs/ultimate/uwu.phases.json) · [独立判据与样本](../../tools/specs/ultimate/uwu.replay.json) · [机制名覆盖](../../tools/specs/ultimate/uwu.names.json) · [复跑步骤](../../tools/README.md)。

## 重构前后对比（v1 基准 → v2 玩家响应蒸馏 + 乱序池）

| 指标 | 重构前（v1） | 重构后（v2） | 说明 |
|---|---:|---:|---|
| 阶段数 | 10（7 主段 + 3 退场） | 14（7 主段 + 3 退场 + 3 轮盘池 + 狂暴） | 拆分 P8 乱序三蛮神 `pool: "roulette"` 与 P9 `11148` 狂暴 |
| 保留事件数 | 373（44 可跳过） | 84（14 可跳过） | 4 信号玩家响应蒸馏剔除 0 伤地板提示（剪枝率 77.5%） |
| 同步点数 | 43 | 49 | 新增 P8 各轮盘段同步点（每段 2 个） |
| 地板圈噪声（飞翎雨/地火/流沙/地裂） | 大量残存 | 0 | `PlayerResponseAnchored` 自动过滤无承伤/无防御响应读条 |
| `unknown_*` 未命名技能 | 若干 | 0 | `uwu.names.json` 补全 `461`、`11148`、`11154`、`11475–11477` |
| 击退分类 | 未按玩家防击退校准 | `11095`/`11144` → `Knockback`；`11111` → `Raidwide` | 仅真有防击退覆盖（33.3%）标 `Knockback`；`11111` 经 `keepActions` 归为全屏 |
| 换坦标记（`"tank-swap"`） | 未区分 | 6 处真换坦死刑（`11094` 等） | 严格限定 `MedianPlayerHitCount <= 2` 与 `TankHitOrDebuffRate` |
| P4 转场停手窗 | 缺失 | `0–20.1s`、`33.4–83.2s`（`49.841s`） | `windowGameIds: [8732, 8734]` 联合拉哈布雷亚与究极神兵边沿 |
| 实体 `targets[]` | 空（`missing-data-id-8734`） | `[{ id: "boss", dataId: 8734, name: "究极神兵" }]` | Lumina 覆写补齐 UWU 实体表 |
| `unresolved` 未决项 | 23（含 22 项时序不收敛 + 1 项缺实体） | 1（`unconverged-p1-11189-3`） | P8 轮盘时序不收敛全部消除 |
| L1/L2 校验 | 通过 | `PASS`（0 Error, 0 Warning） | `validate --level=L2` 通过（`ScheduleHash: f1b00b5d159c3f2b`） |

## 事件构成与 4 信号蒸馏摘要

- 样本来源：40 场国际服 FFLogs 日志全部重采样至 `cacheSchemaVersion = 2`（含玩家防御/减伤/挑衅退避/防击退施法流，64–162 次/场）。9 场 `training` 用于合成，15 场 `holdout` 检查，16 场 `confirmation` 复核。
- 事件分布（共 84 条）：`Raidwide` 36、`TankBuster` 31、`MultiHit` 8（如 `11288 怒震` 合并为 `"hits:15"` / `"hits:11"` / `"hits:13"`；`11096 火狱之炎` `"hits:6"`；`11145 以太炸弹` `"hits:4"`）、`Knockback` 2（`11095 火神爆裂`、`11144 以太波动` 均带 `"knockback-immune-valid"`）、`Mechanic` 7（含 `keepActions` 保留的 `p4` 毒雾 `11123` 与 `p9-enrage` `11148`/`11154`）。

## 阶段图、P8 乱序池与 P9 狂暴验证

- P1 退场范围 `124.416–153.911s`；P7 三运入段范围 `599.520–664.819s`。入段后以实际阶段时钟驱动机制。
- P8 乱序池（`pool: "roulette"`, `optional: true`）在 40 场正常回放中完整覆盖所有真实分支：
  - `earth->fire->wind` 15 场（含 6 场进 `p9-enrage`）
  - `fire->wind->earth` 11 场（含 5 场进 `p9-enrage`）
  - `wind->fire->earth` 5 场（含 3 场进 `p9-enrage`）
  - 快杀 2 轮盘直斩（`optional` 跳过第 3 蛮神与狂暴）：`wind->fire` 4 场、`earth->fire` 4 场、`fire->wind` 1 场。
- 离线合成 L5 注记：`validate --level=all` 中 L1–L4 零报错，合成 L5 单轨驱动器不主动注入 `ActionEffect`（`11148`），故 `normal` 与分支轨迹在走完 `p8-wind -> p8-fire -> p8-earth` 后停在 `p8-earth`（8 条 `L5-PHASE-TRACKER-STUCK`）；真实日志以 `replay-encounter` 实测为准。

## 全量独立回放（40/40 正常 + 240/240 屏蔽首读条）

| 屏蔽的首次读条 | 备用路径 | 主读条至备用读条（秒） | 训练 / 保留 / 确认 | 最大入段误差 | 最大阶段时钟误差 |
|---|---|---:|---:|---:|---:|
| `0`（正常轨迹） | — | — | 9/9 · 15/15 · 16/16（40/40） | 0 ms | 0 ms |
| `11103` | `11102` | 7.257–7.294 | 9/9 · 15/15 · 16/16（40/40） | 0 ms | 25 ms |
| `11517` | `11152` | 5.416–5.463 | 9/9 · 15/15 · 16/16（40/40） | 0 ms | 30 ms |
| `11122` | 泰坦确认退场后 12.4 s | 无备用读条 | 9/9 · 15/15 · 16/16（40/40） | 379 ms | 281 ms |
| `11143` | `11131` | 9.240–9.556 | 9/9 · 15/15 · 16/16（40/40） | 0 ms | 180 ms |
| `11596` | `11108` | 11.781–11.858 | 9/9 · 15/15 · 16/16（40/40） | 0 ms | 41 ms |
| `11597` | `11097` | 11.799–11.898 | 9/9 · 15/15 · 16/16（40/40） | 0 ms | 68 ms |

入段误差相对该路径的预期确认时刻，非相对漏掉的主读条；恢复前存在等待，不能据此承诺无缝补救。回放验证阶段顺序、乱序池入段和入段时钟（≤500ms），仍需真机核查退场帧、不可选中实体可见性及读条采样。

## 历史静态轴与职业草稿（已失效，勿部署）

- 版本：4.3　区域 59　副本 ID 777
- 时长：13:54　事件：535
- 以下旧表仅供对照，不对应当前副本哈希；职业轴需要重新生成和验证。

| 段 | 时间 | 机制 | 读条 | 威胁 |
|---|---|---|---|---|
| p1 | 0:03 | 攻击 | 0ms | Low |
| p1 | 0:05 | 真龙波 | 0ms | Low |
| p1 | 0:05 | 螺旋气流 | 2495ms | Low |
| p1 | 0:08 | 真龙波 | 0ms | Low |
| p1 | 0:10 | 死亡轮回 | 0ms | Low |
| p1 | 0:11 | 寒风之歌 | 0ms | Lethal |
| p1 | 0:12 | 真龙波 | 0ms | Low |
| p1 | 0:13 | 攻击 | 0ms | Low |
| p1 | 0:14 | 大龙卷风 | 2976ms | Low |
| p1 | 0:14 | 真龙波 | 0ms | Low |
| p1 | 0:20 | 大龙卷风 | 2982ms | Low |
| p1 | 0:21 | 螺旋气流 | 2494ms | Low |
| p1 | 0:21 | 地狱之火炎 | 0ms | Low |
| p1 | 0:25 | 攻击 | 0ms | Low |
| p1 | 0:26 | 大龙卷风 | 2976ms | Low |
| p1 | 0:27 | 下行突风 | 0ms | Medium |
| p1 | 0:27 | 气旋 | 0ms | High |
| p1 | 0:28 | 攻击 | 0ms | Low |
| p1 | 0:30 | 大地之怒 | 0ms | Low |
| p1 | 0:36 | 飞翎雨 | 1000ms | Low |
| p1 | 0:36 | 气旋 | 0ms | High |
| p1 | 0:37 | 飞翎雨 | 1000ms | Low |
| p1 | 0:38 | 大暴风 | 2987ms | Low |
| p1 | 0:39 | 寒风之啸 | 2978ms | High |
| p1 | 0:41 | 大气爆发 | 0ms | Low |
| p1 | 0:44 | 攻击 | 0ms | Low |
| p1 | 0:47 | 超级气旋 | 0ms | Medium |
| p1 | 0:47 | 攻击 | 0ms | Low |
| p1 | 0:49 | 烈风刃 | 1964ms | High |
| p1 | 0:52 | 攻击 | 0ms | Low |
| p1 | 0:52 | 超级气旋 | 0ms | Low |
| p1 | 0:55 | 烈风刃 | 1955ms | High |
| p1 | 0:55 | 攻击 | 0ms | Low |
| p1 | 0:57 | 死亡轮回 | 0ms | Low |
| p1 | 0:59 | 真龙波 | 0ms | Low |
| p1 | 1:00 | 攻击 | 0ms | Low |
| p1 | 1:00 | 真龙波 | 0ms | Low |
| p1 | 1:00 | 超级气旋 | 0ms | High |
| p1 | 1:03 | 超级气旋 | 0ms | Low |
| p1 | 1:03 | 攻击 | 0ms | Low |
| p1 | 1:03 | 真龙波 | 0ms | Low |
| p1 | 1:06 | 真龙波 | 0ms | Low |
| p1 | 1:11 | 飞翎雨 | 1000ms | Low |
| p1 | 1:12 | 飞翎雨 | 1000ms | Low |
| p1 | 1:13 | 大气爆发 | 2984ms | Lethal |
| p1 | 1:19 | 地狱之火炎 | 0ms | Low |
| p1 | 1:27 | 大气爆发 | 0ms | Low |
| p1 | 1:27 | 大地之怒 | 0ms | Low |
| p1 | 1:28 | 攻击 | 0ms | Low |
| p1 | 1:31 | 攻击 | 0ms | Low |
| p1 | 1:32 | 飞翎雨 | 1000ms | Low |
| p1 | 1:33 | 飞翎雨 | 1000ms | Low |
| p1 | 1:34 | 攻击 | 0ms | Low |
| p1 | 1:37 | 台风眼 | 2995ms | Low |
| p1 | 1:37 | 邪轮旋风 | 2989ms | Low |
| p1 | 1:39 | 寒风之歌 | 0ms | High |
| p1 | 1:43 | 大龙卷风 | 3000ms | Low |
| p1 | 1:43 | 攻击 | 0ms | Low |
| p1 | 1:43 | 飞翎雨 | 1000ms | Low |
| p1 | 1:44 | 飞翎雨 | 1000ms | Low |
| p1 | 1:46 | 大龙卷风 | 3000ms | Low |
| p1 | 1:52 | 攻击 | 0ms | Low |
| p1 | 1:55 | 攻击 | 0ms | Low |
| p1 | 1:59 | 螺旋气流 | 2493ms | Low |
| p1 | 2:00 | 台风眼 | 2986ms | Low |
| p1 | 2:04 | 攻击 | 0ms | Low |
| p1 | 2:05 | 中高压 | 0ms | Medium |
| p1 | 2:05 | 下行突风 | 0ms | High |
| p1 | 2:06 | 超级气旋 | 0ms | Medium |
| p1 | 2:09 | 飞翎雨 | 1000ms | Low |
| p1 | 2:10 | 飞翎雨 | 1000ms | Low |
| p1 | 2:18 | 深红旋风 | 2999ms | Low |
| p1 | 2:18 | 光辉炎柱 | 3981ms | High |
| p1 | 2:21 | 真龙波 | 0ms | Low |
| p1 | 2:22 | 光辉炎柱 | 4000ms | Low |
| p1 | 2:23 | 死亡轮回 | 0ms | Low |
| p1 | 2:25 | 真龙波 | 0ms | Low |
| p1 | 2:25 | 地狱之火炎 | 2990ms | High |
| p1 | 2:27 | 真龙波 | 0ms | Low |
| p1 | 2:30 | 真龙波 | 0ms | Low |
| p1 | 2:37 | 火神爆裂 | 0ms | Low |
| p1 | 2:39 | 烈焰焚烧 | 0ms | Low |
| p1 | 2:43 | 烈焰焚烧 | 0ms | Low |
| p1 | 2:47 | 烈焰焚烧 | 0ms | Low |
| p1 | 2:47 | 地狱之火炎 | 0ms | Low |
| p1 | 2:48 | 大地之怒 | 0ms | Low |
| p1 | 2:50 | attack | 0ms | Low |
| p1 | 2:50 | イフリート：炎獄の楔召喚 | 0ms | Low |
| p1 | 2:53 | attack | 0ms | Low |
| p1 | 2:56 | attack | 0ms | Low |
| p1 | 2:59 | attack | 0ms | Low |
| p1 | 2:59 | 火狱之锁 | 0ms | Low |
| p1 | 2:59 | 灼热咆哮 | 1965ms | Low |
| p1 | 3:01 | Combined DoTs | 0ms | Medium |
| p1 | 3:01 | Infernal Fetters | 0ms | Medium |
| p1 | 3:04 | Searing Wind | 0ms | Low |
| p1 | 3:04 | 地火喷发 | 3000ms | Low |
| p1 | 3:06 | 地火喷发 | 1028ms | Low |
| p1 | 3:07 | 热风 | 0ms | Low |
| p1 | 3:07 | 地火喷发 | 3000ms | Low |
| p1 | 3:08 | 地火喷发 | 986ms | Low |
| p1 | 3:09 | 地火喷发 | 3000ms | Low |
| p1 | 3:09 | attack | 0ms | Low |
| p1 | 3:10 | 地火喷发 | 984ms | Low |
| p1 | 3:11 | 地火喷发 | 3000ms | Low |
| p1 | 3:12 | attack | 0ms | Low |
| p1 | 3:13 | 热风 | 0ms | Low |
| p1 | 3:13 | 地火喷发 | 3000ms | Low |
| p1 | 3:15 | 大气爆发 | 0ms | Low |
| p1 | 3:15 | 火狱之炎 | 0ms | Medium |
| p1 | 3:15 | attack | 0ms | Low |
| p1 | 3:18 | attack | 0ms | Medium |
| p1 | 3:19 | 热风 | 0ms | Low |
| p1 | 3:20 | 火狱之炎 | 0ms | Medium |
| p1 | 3:22 | 火狱之炎 | 0ms | Low |
| p1 | 3:24 | 死亡轮回 | 0ms | Low |
| p1 | 3:26 | 真龙波 | 0ms | Low |
| p1 | 3:27 | 真龙波 | 0ms | Low |
| p1 | 3:28 | 地狱之火炎 | 2991ms | Lethal |
| p1 | 3:30 | 真龙波 | 0ms | Low |
| p1 | 3:33 | 真龙波 | 0ms | Low |
| p1 | 3:38 | 灼热咆哮 | 1965ms | Low |
| p1 | 3:39 | attack | 0ms | Low |
| p1 | 3:41 | 大地之怒 | 0ms | Low |
| p1 | 3:43 | Combined DoTs | 0ms | Low |
| p1 | 3:43 | Searing Wind | 0ms | Low |
| p1 | 3:43 | 地火喷发 | 3000ms | Low |
| p1 | 3:45 | 地火喷发 | 1029ms | Low |
| p1 | 3:46 | 热风 | 0ms | Low |
| p1 | 3:46 | 地火喷发 | 3000ms | Low |
| p1 | 3:47 | 地火喷发 | 983ms | Low |
| p1 | 3:47 | attack | 0ms | Low |
| p1 | 3:48 | 地火喷发 | 3000ms | Low |
| p1 | 3:49 | 地火喷发 | 983ms | Low |
| p1 | 3:49 | attack | 0ms | Low |
| p1 | 3:50 | 地火喷发 | 3000ms | Low |
| p1 | 3:50 | 深红旋风 | 2996ms | Low |
| p1 | 3:50 | 地狱之火炎 | 0ms | Low |
| p1 | 3:52 | 热风 | 0ms | Low |
| p1 | 3:52 | 地火喷发 | 3000ms | Low |
| p1 | 3:53 | 深红旋风 | 3000ms | Low |
| p1 | 3:53 | attack | 0ms | Low |
| p1 | 3:56 | 灼热咆哮 | 1967ms | Low |
| p1 | 3:58 | 热风 | 0ms | Low |
| p1 | 4:05 | 大地粉碎 | 2994ms | Medium |
| p1 | 4:10 | 大地之怒 | 2990ms | Lethal |
| p1 | 4:14 | 大气爆发 | 0ms | Low |
| p1 | 4:18 | 攻击 | 0ms | Low |
| p1 | 4:21 | 攻击 | 0ms | Low |
| p1 | 4:21 | 碎岩 | 0ms | Medium |
| p1 | 4:24 | 山崩 | 0ms | Lethal |
| p1 | 4:27 | 大地之重 | 2998ms | Low |
| p1 | 4:30 | 大地之重 | 3000ms | Low |
| p1 | 4:32 | 大地之重 | 3000ms | Low |
| p1 | 4:33 | 大地之重 | 3000ms | Low |
| p1 | 4:35 | 大地粉碎 | 2994ms | Medium |
| p1 | 4:40 | unknown_2b68 | 0ms | Low |
| p1 | 4:42 | 大怒震 | 3974ms | Medium |
| p1 | 4:43 | 冲击 | 0ms | Low |
| p1 | 4:45 | 大爆炸 | 3485ms | Low |
| p1 | 4:47 | 死亡轮回 | 0ms | Low |
| p1 | 4:48 | 花岗岩牢狱 | 0ms | Low |
| p1 | 4:49 | 大爆炸 | 3500ms | Low |
| p1 | 4:51 | 地裂 | 2190ms | Medium |
| p1 | 4:51 | 真龙波 | 0ms | Low |
| p1 | 4:51 | 冲击 | 0ms | Low |
| p1 | 4:53 | 地裂 | 2200ms | Medium |
| p1 | 4:53 | 大爆炸 | 3487ms | Low |
| p1 | 4:54 | 真龙波 | 0ms | Low |
| p1 | 4:55 | 地裂 | 2192ms | Medium |
| p1 | 4:56 | 花岗岩冲击 | 18000ms | Low |
| p1 | 4:57 | 追踪爆炸 | 0ms | Low |
| p1 | 4:57 | 地裂 | 2200ms | Medium |
| p1 | 4:58 | 追踪爆炸 | 0ms | Low |
| p1 | 4:59 | 追踪爆炸 | 0ms | Low |
| p1 | 4:59 | 真龙波 | 0ms | Low |
| p1 | 5:00 | 怒震 | 0ms | Medium |
| p1 | 5:01 | 怒震 | 0ms | Low |
| p1 | 5:01 | 真龙波 | 0ms | Low |
| p1 | 5:02 | 怒震 | 0ms | Medium |
| p1 | 5:03 | 攻击 | 0ms | Low |
| p1 | 5:03 | 怒震 | 0ms | Medium |
| p1 | 5:04 | 怒震 | 0ms | Low |
| p1 | 5:05 | 怒震 | 0ms | Low |
| p1 | 5:06 | 怒震 | 0ms | Low |
| p1 | 5:07 | 怒震 | 0ms | Low |
| p1 | 5:09 | 大地之重 | 2992ms | Low |
| p1 | 5:09 | 大地之怒 | 0ms | Low |
| p1 | 5:12 | 大地之重 | 2456ms | Low |
| p1 | 5:15 | 大气爆发 | 0ms | Low |
| p1 | 5:15 | 大地之重 | 3000ms | Low |
| p1 | 5:16 | 大地之重 | 2991ms | Low |
| p1 | 5:18 | 大地之重 | 3000ms | Low |
| p1 | 5:18 | 地裂 | 2187ms | Medium |
| p1 | 5:19 | 攻击 | 0ms | Low |
| p1 | 5:20 | 地裂 | 2200ms | Medium |
| p1 | 5:22 | 地裂 | 2000ms | Medium |
| p1 | 5:27 | 攻击 | 0ms | Low |
| p1 | 5:27 | 地狱之火炎 | 0ms | Low |
| p1 | 5:29 | 大地粉碎 | 2993ms | Medium |
| p1 | 5:35 | 花岗岩牢狱 | 0ms | Low |
| p1 | 5:36 | 攻击 | 0ms | Low |
| p1 | 5:40 | 死亡轮回 | 0ms | Low |
| p1 | 5:42 | 花岗岩冲击 | 7000ms | Low |
| p1 | 5:42 | 攻击 | 0ms | Low |
| p1 | 5:44 | 真龙波 | 0ms | Low |
| p1 | 5:46 | 真龙波 | 0ms | Low |
| p1 | 5:47 | 地裂 | 2187ms | Medium |
| p1 | 5:47 | 攻击 | 0ms | Low |
| p1 | 5:49 | 地裂 | 2200ms | Medium |
| p1 | 5:49 | 真龙波 | 0ms | Low |
| p1 | 5:51 | 地裂 | 2000ms | Medium |
| p1 | 5:52 | 真龙波 | 0ms | Low |
| p1 | 5:54 | 攻击 | 0ms | Low |
| p1 | 5:54 | 怒震 | 0ms | Low |
| p1 | 5:55 | 怒震 | 0ms | Low |
| p1 | 5:57 | 怒震 | 0ms | Low |
| p1 | 5:58 | 怒震 | 0ms | Low |
| p1 | 5:59 | 怒震 | 0ms | Low |
| p1 | 6:00 | 怒震 | 0ms | Low |
| p1 | 6:01 | 攻击 | 0ms | Low |
| p1 | 6:02 | 碎岩 | 0ms | Medium |
| p1 | 6:05 | 攻击 | 0ms | Low |
| p1 | 6:07 | 山崩 | 0ms | Lethal |
| p1 | 6:08 | 攻击 | 0ms | Low |
| p1 | 6:11 | unknown_2b68 | 0ms | Low |
| p1 | 6:16 | 大地之怒 | 0ms | Low |
| p1 | 6:29 | 地裂 | 2200ms | Medium |
| p1 | 6:31 | 追踪爆炸 | 0ms | Medium |
| p1 | 6:34 | 死亡轮回 | 0ms | Low |
| p1 | 6:34 | 大地之重 | 3000ms | Low |
| p1 | 6:34 | 雾散爆发 | 12000ms | Low |
| p1 | 6:35 | 冲击 | 0ms | Low |
| p1 | 6:37 | 冲击 | 0ms | Low |
| p1 | 6:37 | 大地之重 | 3000ms | Low |
| p1 | 6:37 | 大爆炸 | 3500ms | Low |
| p1 | 6:39 | 冲击 | 0ms | Low |
| p1 | 6:39 | 大爆炸 | 1472ms | Low |
| p1 | 6:40 | 大地之重 | 2994ms | Low |
| p1 | 6:40 | 地裂 | 2189ms | Medium |
| p1 | 6:41 | 冲击 | 0ms | Low |
| p1 | 6:41 | 大爆炸 | 1474ms | Low |
| p1 | 6:42 | 地裂 | 2200ms | Medium |
| p1 | 6:43 | 大地之重 | 3000ms | Low |
| p1 | 6:43 | 大爆炸 | 1472ms | Low |
| p1 | 6:44 | 大气爆发 | 0ms | Low |
| p1 | 6:44 | 地裂 | 2000ms | Medium |
| p1 | 6:45 | unknown_2b91 | 0ms | Low |
| p1 | 6:45 | 毒雾 | 0ms | Low |
| p1 | 6:46 | 大爆炸 | 1474ms | Low |
| p1 | 6:54 | 冥暗 | 17000ms | Low |
| p1 | 7:00 | unknown_2b91 | 0ms | Low |
| p1 | 7:00 | 地狱之火炎 | 0ms | Low |
| p1 | 7:10 | unknown_2b91 | 0ms | Low |
| p1 | 7:12 | 究极 | 4995ms | Lethal |
| p1 | 7:24 | unknown_2b75 | 0ms | Low |
| p1 | 7:24 | unknown_2c1f | 0ms | Low |
| p1 | 7:24 | unknown_2c20 | 0ms | Low |
| p1 | 7:24 | unknown_2c21 | 0ms | Low |
| p1 | 7:24 | unknown_2db8 | 0ms | Low |
| p1 | 7:33 | 真龙波 | 0ms | Low |
| p1 | 7:37 | 真龙波 | 0ms | Low |
| p1 | 7:39 | 真龙波 | 0ms | Low |
| p1 | 7:43 | 真龙波 | 0ms | Low |
| p1 | 7:57 | 大地之怒 | 0ms | Low |
| p1 | 7:57 | 魔导核爆 | 3971ms | High |
| p1 | 8:03 | attack | 0ms | Low |
| p1 | 8:03 | 吸附式以太炸弹 | 0ms | Low |
| p1 | 8:06 | 追踪射线 | 2994ms | Lethal |
| p1 | 8:12 | attack | 0ms | Low |
| p1 | 8:14 | 引爆吸附式炸弹 | 0ms | Medium |
| p1 | 8:18 | 追击之究极幻想 | 2992ms | Low |
| p1 | 8:24 | 死亡轮回 | 0ms | Low |
| p1 | 8:24 | 邪轮旋风 | 2991ms | Low |
| p1 | 8:26 | 真龙波 | 0ms | Low |
| p1 | 8:28 | 真龙波 | 0ms | Low |
| p1 | 8:29 | 邪气龙卷 | 0ms | Lethal |
| p1 | 8:31 | 真龙波 | 0ms | Low |
| p1 | 8:32 | 深红旋风 | 2991ms | Low |
| p1 | 8:35 | 真龙波 | 0ms | Low |
| p1 | 8:37 | 青磷放射 | 0ms | Low |
| p1 | 8:38 | 深红旋风 | 0ms | Low |
| p1 | 8:38 | 地裂 | 2200ms | Medium |
| p1 | 8:44 | 地裂 | 1966ms | Medium |
| p1 | 8:45 | attack | 0ms | Low |
| p1 | 8:46 | 地火喷发 | 3000ms | Low |
| p1 | 8:46 | 地裂 | 2189ms | Medium |
| p1 | 8:46 | 飞翎雨 | 1000ms | Low |
| p1 | 8:47 | 飞翎雨 | 1000ms | Low |
| p1 | 8:48 | 飞翎雨 | 979ms | Low |
| p1 | 8:48 | unknown_2cd4 | 1965ms | Low |
| p1 | 8:48 | 地裂 | 2200ms | Medium |
| p1 | 8:50 | 地裂 | 2000ms | Medium |
| p1 | 8:51 | 大地之怒 | 0ms | Low |
| p1 | 8:53 | attack | 0ms | Low |
| p1 | 8:54 | 地火喷发 | 2458ms | Low |
| p1 | 8:55 | Combined DoTs | 0ms | Low |
| p1 | 8:56 | attack | 0ms | Low |
| p1 | 8:56 | 地火喷发 | 1027ms | Low |
| p1 | 8:57 | 地火喷发 | 3000ms | Low |
| p1 | 8:58 | 地火喷发 | 985ms | Low |
| p1 | 8:59 | unknown_2cd5 | 1966ms | Low |
| p1 | 8:59 | 地火喷发 | 3000ms | Low |
| p1 | 9:00 | 地火喷发 | 983ms | Low |
| p1 | 9:01 | 地火喷发 | 3000ms | Low |
| p1 | 9:02 | 火狱之锁 | 0ms | Low |
| p1 | 9:03 | 地火喷发 | 3000ms | Low |
| p1 | 9:04 | Infernal Fetters | 0ms | Low |
| p1 | 9:04 | 光辉炎柱 | 4000ms | Low |
| p1 | 9:06 | 地裂 | 2200ms | Medium |
| p1 | 9:08 | 光辉炎柱 | 4000ms | Low |
| p1 | 9:08 | 冲击 | 0ms | Low |
| p1 | 9:09 | 飞翎雨 | 1000ms | Low |
| p1 | 9:10 | unknown_2b68 | 0ms | Low |
| p1 | 9:10 | 地裂 | 2192ms | Medium |
| p1 | 9:10 | 冲击 | 0ms | Low |
| p1 | 9:11 | 大气爆发 | 0ms | Low |
| p1 | 9:12 | 大爆炸 | 1519ms | Low |
| p1 | 9:12 | 地裂 | 2200ms | Medium |
| p1 | 9:15 | attack | 0ms | Low |
| p1 | 9:16 | unknown_2cd3 | 1963ms | Low |
| p1 | 9:16 | 大爆炸 | 3500ms | Low |
| p1 | 9:17 | 怒震 | 0ms | Low |
| p1 | 9:18 | 怒震 | 0ms | Medium |
| p1 | 9:19 | 怒震 | 0ms | Low |
| p1 | 9:20 | 吸附式以太炸弹 | 0ms | Low |
| p1 | 9:20 | 怒震 | 0ms | Low |
| p1 | 9:20 | attack | 0ms | Low |
| p1 | 9:21 | 怒震 | 0ms | Low |
| p1 | 9:22 | 邪轮旋风 | 2989ms | Low |
| p1 | 9:22 | 怒震 | 0ms | Low |
| p1 | 9:24 | attack | 0ms | Low |
| p1 | 9:24 | 怒震 | 0ms | Low |
| p1 | 9:24 | 寒风之啸 | 2993ms | Lethal |
| p1 | 9:24 | 真龙波 | 0ms | Low |
| p1 | 9:25 | 地裂 | 2200ms | Medium |
| p1 | 9:25 | 邪轮旋风 | 3000ms | Low |
| p1 | 9:27 | 死亡轮回 | 0ms | Low |
| p1 | 9:27 | 真龙波 | 0ms | Low |
| p1 | 9:27 | 地狱之火炎 | 0ms | Low |
| p1 | 9:29 | 追踪射线 | 2994ms | Lethal |
| p1 | 9:29 | attack | 0ms | Low |
| p1 | 9:30 | 飞翎雨 | 1000ms | Low |
| p1 | 9:30 | 真龙波 | 0ms | Low |
| p1 | 9:31 | 引爆吸附式炸弹 | 0ms | Lethal |
| p1 | 9:32 | 飞翎雨 | 981ms | Medium |
| p1 | 9:33 | 飞翎雨 | 1000ms | Low |
| p1 | 9:34 | 飞翎雨 | 1000ms | Low |
| p1 | 9:34 | 真龙波 | 0ms | Low |
| p1 | 9:36 | 大地之重 | 3000ms | Low |
| p1 | 9:36 | 爆击之究极幻想 | 2992ms | Low |
| p1 | 9:36 | 地裂 | 2200ms | Medium |
| p1 | 9:38 | 飞翎雨 | 983ms | Low |
| p1 | 9:39 | 地裂 | 2200ms | Medium |
| p1 | 9:41 | 地裂 | 2000ms | Medium |
| p1 | 9:43 | 飞翎雨 | 1000ms | Low |
| p1 | 9:45 | 热风 | 0ms | Low |
| p1 | 9:46 | Combined DoTs | 0ms | Low |
| p1 | 9:47 | attack | 0ms | Low |
| p1 | 9:48 | 大地之重 | 2455ms | Low |
| p1 | 9:48 | 地裂 | 2200ms | Medium |
| p1 | 9:49 | 大地之怒 | 0ms | Low |
| p1 | 9:51 | 大地之重 | 3000ms | Low |
| p1 | 9:51 | 台风眼 | 2995ms | Low |
| p1 | 9:51 | 热风 | 0ms | Low |
| p1 | 9:52 | unknown_2b80 | 0ms | Low |
| p1 | 9:53 | 烈焰碎击 | 0ms | Medium |
| p1 | 9:54 | 大地之重 | 3000ms | Low |
| p1 | 9:54 | Combined DoTs | 0ms | Medium |
| p1 | 9:54 | Accursed Flame | 0ms | Low |
| p1 | 9:56 | 以太炸弹 | 0ms | High |
| p1 | 9:57 | 超级气旋 | 0ms | Low |
| p1 | 9:57 | 灼热咆哮 | 1965ms | Low |
| p1 | 9:58 | unknown_2b80 | 0ms | Low |
| p1 | 10:01 | 中高压 | 0ms | Low |
| p1 | 10:01 | 飞翎雨 | 1000ms | Low |
| p1 | 10:01 | Searing Wind | 0ms | Low |
| p1 | 10:01 | 以太炸弹 | 0ms | High |
| p1 | 10:02 | 深红旋风 | 2991ms | Low |
| p1 | 10:04 | unknown_2b80 | 0ms | Low |
| p1 | 10:05 | 飞翎雨 | 1000ms | Low |
| p1 | 10:07 | 大地之重 | 2988ms | Low |
| p1 | 10:07 | 深红旋风 | 0ms | Low |
| p1 | 10:08 | 热风 | 0ms | Low |
| p1 | 10:08 | 台风眼 | 2988ms | Low |
| p1 | 10:09 | 以太炸弹 | 0ms | High |
| p1 | 10:10 | unknown_2b80 | 0ms | Low |
| p1 | 10:11 | 地裂 | 1964ms | Medium |
| p1 | 10:12 | 魔导核爆 | 3973ms | High |
| p1 | 10:14 | 热风 | 0ms | Low |
| p1 | 10:14 | 以太炸弹 | 0ms | Low |
| p1 | 10:16 | 中高压 | 0ms | Low |
| p1 | 10:17 | 地狱之火炎 | 0ms | Low |
| p1 | 10:18 | 飞翎雨 | 1000ms | Low |
| p1 | 10:19 | 地裂 | 2200ms | Medium |
| p1 | 10:19 | 超级气旋 | 0ms | Low |
| p1 | 10:22 | 飞翎雨 | 1000ms | Low |
| p1 | 10:23 | 飞翎雨 | 980ms | Medium |
| p1 | 10:23 | 热风 | 0ms | Low |
| p1 | 10:24 | 大地之重 | 3000ms | Low |
| p1 | 10:25 | 台风眼 | 2990ms | Low |
| p1 | 10:27 | 大地之重 | 3000ms | Low |
| p1 | 10:28 | 地火喷发 | 3000ms | Low |
| p1 | 10:29 | 追踪射线 | 2991ms | Low |
| p1 | 10:29 | 死亡轮回 | 0ms | Low |
| p1 | 10:29 | attack | 0ms | Low |
| p1 | 10:31 | 飞翎雨 | 1000ms | Low |
| p1 | 10:34 | 乱击之究极幻想 | 2992ms | Low |
| p1 | 10:34 | 地裂 | 2192ms | Medium |
| p1 | 10:36 | 地裂 | 2200ms | Medium |
| p1 | 10:38 | 地裂 | 2000ms | Medium |
| p1 | 10:39 | 飞翎雨 | 1000ms | Low |
| p1 | 10:46 | 地火喷发 | 2459ms | Low |
| p1 | 10:46 | 地裂 | 2200ms | Medium |
| p1 | 10:47 | attack | 0ms | Low |
| p1 | 10:48 | 地火喷发 | 3000ms | Low |
| p1 | 10:48 | 花岗岩牢狱 | 0ms | Low |
| p1 | 10:48 | 飞翎雨 | 1000ms | Low |
| p1 | 10:49 | 地火喷发 | 3000ms | Low |
| p1 | 10:50 | 地火喷发 | 3000ms | Low |
| p1 | 10:51 | 地火喷发 | 3000ms | Low |
| p1 | 10:52 | 地火喷发 | 3000ms | Low |
| p1 | 10:52 | 光柱 | 1969ms | Low |
| p1 | 10:52 | 寒风之歌 | 1968ms | High |
| p1 | 10:52 | Combined DoTs | 0ms | Medium |
| p1 | 10:53 | 地火喷发 | 3000ms | Low |
| p1 | 10:55 | 地火喷发 | 3000ms | Low |
| p1 | 10:55 | 花岗岩冲击 | 7000ms | Low |
| p1 | 10:55 | 大龙卷风 | 3000ms | Low |
| p1 | 10:56 | 光柱 | 980ms | Low |
| p1 | 10:56 | 飞翎雨 | 1000ms | Low |
| p1 | 10:57 | 光柱 | 983ms | Low |
| p1 | 10:57 | 飞翎雨 | 1000ms | Low |
| p1 | 10:58 | 光柱 | 979ms | Low |
| p1 | 10:58 | 大龙卷风 | 2986ms | Low |
| p1 | 10:59 | 光柱 | 983ms | Low |
| p1 | 11:00 | 光柱 | 982ms | Low |
| p1 | 11:01 | 光柱 | 980ms | Low |
| p1 | 11:03 | 飞翎雨 | 1000ms | Low |
| p1 | 11:09 | 魔科学激光 | 2987ms | Low |
| p1 | 11:10 | 地火喷发 | 2997ms | Low |
| p1 | 11:10 | 烈焰碎击 | 0ms | High |
| p1 | 11:11 | 地裂 | 2200ms | Medium |
| p1 | 11:11 | 魔导核爆 | 3979ms | High |
| p1 | 11:11 | 飞翎雨 | 1000ms | Low |
| p1 | 11:12 | 中高压 | 0ms | Low |
| p1 | 11:12 | 羽枪 | 0ms | Lethal |
| p1 | 11:12 | Accursed Flame | 0ms | Low |
| p1 | 11:14 | 飞翎雨 | 1000ms | Low |
| p1 | 11:17 | 飞翎雨 | 1000ms | Low |
| p1 | 11:21 | 飞翎雨 | 1000ms | Low |
| p1 | 11:22 | 究极 | 4991ms | Lethal |
| p1 | 11:23 | 真龙波 | 0ms | Low |
| p1 | 11:26 | 真龙波 | 0ms | Low |
| p1 | 11:29 | 飞翎雨 | 1000ms | Low |
| p1 | 11:30 | 真龙波 | 0ms | Low |
| p1 | 11:33 | 真龙波 | 0ms | Low |
| p1 | 11:33 | 以太波动 | 3976ms | Low |
| p1 | 11:37 | attack | 0ms | Low |
| p1 | 11:40 | 以太炸弹 | 0ms | Lethal |
| p1 | 11:43 | 以太炸弹 | 0ms | Low |
| p1 | 11:44 | attack | 0ms | Low |
| p1 | 11:47 | attack | 0ms | Low |
| p1 | 11:50 | attack | 0ms | Low |
| p1 | 11:53 | attack | 0ms | Low |
| p1 | 11:56 | attack | 0ms | Low |
| p1 | 11:57 | 死亡轮回 | 0ms | Low |
| p1 | 11:58 | 吸附式炸弹 | 0ms | Low |
| p1 | 11:59 | attack | 0ms | Low |
| p1 | 12:02 | attack | 0ms | Low |
| p1 | 12:02 | 地火喷发 | 3000ms | Low |
| p1 | 12:03 | unknown_2cd3 | 1969ms | Low |
| p1 | 12:06 | 地狱之火炎 | 0ms | Low |
| p1 | 12:06 | 邪轮旋风 | 2994ms | Low |
| p1 | 12:10 | attack | 0ms | Low |
| p1 | 12:11 | 邪气龙卷 | 0ms | Low |
| p1 | 12:13 | attack | 0ms | Low |
| p1 | 12:13 | 引爆吸附式炸弹 | 0ms | Medium |
| p1 | 12:13 | unknown_2cd4 | 1967ms | Low |
| p1 | 12:16 | 大气爆发 | 2997ms | Lethal |
| p1 | 12:16 | attack | 0ms | Low |
| p1 | 12:17 | 真龙波 | 0ms | Low |
| p1 | 12:19 | 真龙波 | 0ms | Low |
| p1 | 12:19 | attack | 0ms | Low |
| p1 | 12:19 | 深红旋风 | 2998ms | High |
| p1 | 12:19 | 地火喷发 | 2461ms | Low |
| p1 | 12:22 | 深红旋风 | 3000ms | Low |
| p1 | 12:22 | 地火喷发 | 3000ms | Low |
| p1 | 12:23 | unknown_2cd5 | 1965ms | Low |
| p1 | 12:23 | 大地之重 | 3000ms | Low |
| p1 | 12:24 | 飞翎雨 | 982ms | Low |
| p1 | 12:26 | 飞翎雨 | 1000ms | Low |
| p1 | 12:27 | attack | 0ms | Low |
| p1 | 12:27 | 地狱之火炎 | 2992ms | Lethal |
| p1 | 12:30 | attack | 0ms | Low |
| p1 | 12:33 | 大地之重 | 3000ms | Low |
| p1 | 12:33 | attack | 0ms | Low |
| p1 | 12:35 | 大地之重 | 3000ms | Low |
| p1 | 12:36 | 引爆吸附式炸弹 | 0ms | Medium |
| p1 | 12:36 | attack | 0ms | Low |
| p1 | 12:37 | 大地之重 | 3000ms | Low |
| p1 | 12:38 | 大地之重 | 3000ms | Low |
| p1 | 12:39 | attack | 0ms | Low |
| p1 | 12:40 | 大地之怒 | 3000ms | Low |
| p1 | 12:41 | 大地之重 | 3000ms | Low |
| p1 | 12:41 | 飞翎雨 | 1000ms | Low |
| p1 | 12:42 | 飞翎雨 | 1000ms | Low |
| p1 | 12:43 | 大地之重 | 3000ms | Low |
| p1 | 12:44 | 大地之重 | 3000ms | Low |
| p1 | 12:46 | 真龙波 | 0ms | Low |
| p1 | 12:47 | attack | 0ms | Low |
| p1 | 12:49 | 真龙波 | 0ms | Low |
| p1 | 12:52 | 真龙波 | 0ms | Low |
| p1 | 12:53 | attack | 0ms | Low |
| p1 | 12:54 | attack | 0ms | Low |
| p1 | 12:54 | 真龙波 | 0ms | Low |
| p1 | 12:56 | 引爆吸附式炸弹 | 0ms | Medium |
| p1 | 13:02 | attack | 0ms | Low |
| p1 | 13:05 | attack | 0ms | Low |
| p1 | 13:05 | 大地之怒 | 0ms | Low |
| p1 | 13:10 | unknown_2b8c | 0ms | Low |
| p1 | 13:15 | 死亡轮回 | 0ms | Low |
| p1 | 13:16 | 大气爆发 | 0ms | Low |
| p1 | 13:17 | 邪轮旋风 | 2980ms | Low |
| p1 | 13:24 | 地狱之火炎 | 0ms | Low |
| p1 | 13:35 | unknown_2b92 | 0ms | Low |
| p1 | 13:36 | 死亡轮回 | 0ms | Low |
| p1 | 13:38 | 真龙波 | 0ms | Low |
| p1 | 13:38 | unknown_2b92 | 0ms | Low |
| p1 | 13:40 | 真龙波 | 0ms | Low |
| p1 | 13:44 | 真龙波 | 0ms | Low |
| p1 | 13:46 | unknown_2b92 | 0ms | Low |
| p1 | 13:47 | 真龙波 | 0ms | Low |
| p1 | 13:49 | unknown_2b92 | 0ms | Low |
| p1 | 13:52 | unknown_2b92 | 0ms | Low |

## 战士（ai.war）

- 减伤条目 46，爆发窗口 14

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.self.vengeance | 3.0s | 攻击 |
| 0:11 | mit.party.reprisal | 3.0s | 寒风之歌 |
| 0:27 | mit.ally.nascent_flash | 2.0s | 下行突风 |
| 0:36 | mit.self.rampart | 3.0s | 气旋 |
| 0:44 | mit.self.thrill | 2.5s | 攻击 |
| 1:13 | mit.party.reprisal | 3.0s | 大气爆发 |
| 1:28 | mit.self.bloodwhetting | 2.0s | 攻击 |
| 2:04 | mit.ally.nascent_flash | 2.0s | 攻击 |
| 2:18 | mit.self.rampart | 3.0s | 光辉炎柱 |
| 2:25 | mit.party.reprisal | 3.0s | 地狱之火炎 |
| 2:39 | mit.self.bloodwhetting | 2.0s | 烈焰焚烧 |
| 2:50 | mit.self.vengeance | 3.0s | attack |
| 3:09 | mit.ally.nascent_flash | 2.0s | attack |
| 3:28 | mit.party.reprisal | 3.0s | 地狱之火炎 |
| 4:21 | mit.ally.nascent_flash | 2.0s | 碎岩 |
| 4:24 | mit.self.rampart | 3.0s | 山崩 |
| 4:35 | mit.party.reprisal | 3.0s | 大地粉碎 |
| 4:51 | util.anti_kb | 2.5s | 地裂 |
| 5:03 | mit.self.bloodwhetting | 2.0s | 攻击 |
| 5:19 | mit.self.vengeance | 3.0s | 攻击 |
| 5:47 | mit.self.thrill | 2.5s | 攻击 |
| 6:02 | mit.ally.nascent_flash | 2.0s | 碎岩 |
| 6:07 | mit.self.rampart | 3.0s | 山崩 |
| 6:31 | mit.party.shake_it_off | 3.0s | 追踪爆炸 |
| 7:12 | mit.party.reprisal | 3.0s | 究极 |
| 8:03 | mit.ally.nascent_flash | 2.0s | attack |
| 8:06 | mit.self.rampart | 3.0s | 追踪射线 |
| 8:14 | mit.party.reprisal | 3.0s | 引爆吸附式炸弹 |
| 8:29 | mit.self.vengeance | 3.0s | 邪气龙卷 |
| 8:38 | util.anti_kb | 2.5s | 地裂 |
| 9:15 | mit.self.thrill | 2.5s | attack |
| 9:24 | mit.party.reprisal | 3.0s | 寒风之啸 |
| 9:38 | mit.self.rampart | 3.0s | 飞翎雨 |
| 9:53 | mit.party.shake_it_off | 3.0s | 烈焰碎击 |
| 10:01 | mit.ally.nascent_flash | 2.0s | 中高压 |
| 10:38 | util.anti_kb | 2.5s | 地裂 |
| 10:47 | mit.self.vengeance | 3.0s | attack |
| 11:12 | mit.party.reprisal | 3.0s | 羽枪 |
| 11:12 | mit.self.bloodwhetting | 2.0s | 中高压 |
| 11:33 | mit.self.rampart | 3.0s | 以太波动 |
| 11:37 | mit.self.bloodwhetting | 2.0s | attack |
| 11:47 | mit.self.thrill | 2.5s | attack |
| 12:10 | mit.ally.nascent_flash | 2.0s | attack |
| 12:16 | mit.party.reprisal | 3.0s | 大气爆发 |
| 13:02 | mit.self.vengeance | 3.0s | attack |
| 13:05 | mit.self.rampart | 3.0s | attack |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:09、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:20

职业攻略：[guides/ai.war.md](../guides/ai.war.md)

## 骑士（ai.pld）

- 减伤条目 79，爆发窗口 14

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.self.bulwark | 3.0s | 攻击 |
| 0:11 | mit.party.reprisal | 3.0s | 寒风之歌 |
| 0:25 | mit.ally.intervention | 3.0s | 攻击 |
| 0:27 | mit.self.rampart | 3.0s | 下行突风 |
| 0:27 | mit.self.sheltron | 3.0s | 气旋 |
| 0:28 | mit.ally.cover | 3.0s | 攻击 |
| 0:36 | mit.self.sentinel | 3.0s | 气旋 |
| 0:39 | mit.party.passage_of_arms | 3.0s | 寒风之啸 |
| 1:00 | mit.self.sheltron | 3.0s | 攻击 |
| 1:03 | mit.ally.intervention | 3.0s | 攻击 |
| 1:13 | mit.party.divine_veil | 3.0s | 大气爆发 |
| 1:31 | mit.self.sheltron | 3.0s | 攻击 |
| 1:34 | mit.self.bulwark | 3.0s | 攻击 |
| 1:43 | mit.ally.intervention | 3.0s | 攻击 |
| 2:05 | mit.self.sheltron | 3.0s | 下行突风 |
| 2:18 | mit.self.rampart | 3.0s | 光辉炎柱 |
| 2:25 | mit.party.reprisal | 3.0s | 地狱之火炎 |
| 2:39 | mit.self.sheltron | 3.0s | 烈焰焚烧 |
| 2:43 | mit.ally.intervention | 3.0s | 烈焰焚烧 |
| 2:50 | mit.ally.cover | 3.0s | attack |
| 3:01 | mit.party.passage_of_arms | 3.0s | Combined DoTs |
| 3:09 | mit.self.bulwark | 3.0s | attack |
| 3:15 | mit.ally.intervention | 3.0s | attack |
| 3:18 | mit.self.sheltron | 3.0s | attack |
| 3:28 | mit.party.divine_veil | 3.0s | 地狱之火炎 |
| 3:47 | mit.ally.intervention | 3.0s | attack |
| 3:49 | mit.self.sheltron | 3.0s | attack |
| 4:10 | mit.party.reprisal | 3.0s | 大地之怒 |
| 4:18 | mit.ally.intervention | 3.0s | 攻击 |
| 4:21 | mit.self.rampart | 3.0s | 碎岩 |
| 4:24 | mit.self.sentinel | 3.0s | 山崩 |
| 4:24 | mit.self.sheltron | 3.0s | 山崩 |
| 4:51 | util.anti_kb | 3.0s | 地裂 |
| 5:00 | mit.party.divine_veil | 3.0s | 怒震 |
| 5:03 | mit.self.sheltron | 3.0s | 攻击 |
| 5:19 | mit.ally.intervention | 3.0s | 攻击 |
| 5:27 | mit.ally.cover | 3.0s | 攻击 |
| 5:29 | mit.party.reprisal | 3.0s | 大地粉碎 |
| 5:36 | mit.self.sheltron | 3.0s | 攻击 |
| 5:54 | mit.ally.intervention | 3.0s | 攻击 |
| 6:02 | mit.self.bulwark | 3.0s | 碎岩 |
| 6:07 | mit.self.rampart | 3.0s | 山崩 |
| 6:07 | mit.self.sheltron | 3.0s | 山崩 |
| 6:31 | mit.party.divine_veil | 3.0s | 追踪爆炸 |
| 7:12 | mit.party.reprisal | 3.0s | 究极 |
| 7:57 | mit.party.passage_of_arms | 3.0s | 魔导核爆 |
| 8:03 | mit.ally.intervention | 3.0s | attack |
| 8:06 | mit.self.sentinel | 3.0s | 追踪射线 |
| 8:06 | mit.self.sheltron | 3.0s | 追踪射线 |
| 8:14 | mit.party.reprisal | 3.0s | 引爆吸附式炸弹 |
| 8:29 | mit.self.rampart | 3.0s | 邪气龙卷 |
| 8:38 | util.anti_kb | 3.0s | 地裂 |
| 8:45 | mit.self.sheltron | 3.0s | attack |
| 8:53 | mit.ally.intervention | 3.0s | attack |
| 9:24 | mit.party.divine_veil | 3.0s | 寒风之啸 |
| 9:29 | mit.self.sheltron | 3.0s | 追踪射线 |
| 9:31 | mit.ally.cover | 3.0s | 引爆吸附式炸弹 |
| 9:31 | mit.ally.intervention | 3.0s | 引爆吸附式炸弹 |
| 9:56 | mit.party.reprisal | 3.0s | 以太炸弹 |
| 10:01 | mit.self.rampart | 3.0s | 中高压 |
| 10:23 | mit.self.sheltron | 3.0s | 飞翎雨 |
| 10:29 | mit.self.sentinel | 3.0s | 追踪射线 |
| 10:38 | util.anti_kb | 3.0s | 地裂 |
| 11:12 | mit.self.sheltron | 3.0s | 中高压 |
| 11:12 | mit.party.reprisal | 3.0s | 羽枪 |
| 11:22 | mit.party.divine_veil | 3.0s | 究极 |
| 11:33 | mit.self.rampart | 3.0s | 以太波动 |
| 11:37 | mit.ally.intervention | 3.0s | attack |
| 11:40 | mit.party.passage_of_arms | 3.0s | 以太炸弹 |
| 11:44 | mit.self.sheltron | 3.0s | attack |
| 11:47 | mit.ally.cover | 3.0s | attack |
| 12:10 | mit.ally.intervention | 3.0s | attack |
| 12:16 | mit.party.reprisal | 3.0s | 大气爆发 |
| 12:19 | mit.self.sheltron | 3.0s | 深红旋风 |
| 12:30 | mit.self.sentinel | 3.0s | attack |
| 12:47 | mit.ally.intervention | 3.0s | attack |
| 12:53 | mit.self.sheltron | 3.0s | attack |
| 12:56 | mit.party.divine_veil | 3.0s | 引爆吸附式炸弹 |
| 13:05 | mit.self.rampart | 3.0s | attack |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:09、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:20

职业攻略：[guides/ai.pld.md](../guides/ai.pld.md)

## 白魔法师（ai.whm）

- 减伤条目 46，爆发窗口 7

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.ally.benison | 2.5s | 攻击 |
| 0:11 | mit.party.temperance | 3.0s | 寒风之歌 |
| 0:27 | mit.ally.aquaveil | 2.5s | 气旋 |
| 0:36 | mit.ally.benison | 2.5s | 气旋 |
| 0:39 | mit.party.plenary | 2.5s | 寒风之啸 |
| 1:13 | mit.party.liturgy | 3.0s | 大气爆发 |
| 1:28 | mit.ally.benison | 2.5s | 攻击 |
| 1:39 | mit.party.plenary | 2.5s | 寒风之歌 |
| 2:05 | mit.ally.aquaveil | 2.5s | 下行突风 |
| 2:18 | mit.ally.benison | 2.5s | 光辉炎柱 |
| 2:50 | mit.ally.benison | 2.5s | attack |
| 3:18 | mit.ally.aquaveil | 2.5s | attack |
| 3:28 | mit.party.temperance | 3.0s | 地狱之火炎 |
| 3:39 | mit.ally.benison | 2.5s | attack |
| 4:10 | mit.party.plenary | 2.5s | 大地之怒 |
| 4:21 | mit.ally.benison | 2.5s | 碎岩 |
| 4:24 | mit.ally.aquaveil | 2.5s | 山崩 |
| 4:35 | mit.party.liturgy | 3.0s | 大地粉碎 |
| 4:51 | util.anti_kb | 2.5s | 地裂 |
| 5:03 | mit.ally.benison | 2.5s | 攻击 |
| 5:29 | mit.party.plenary | 2.5s | 大地粉碎 |
| 6:02 | mit.ally.benison | 2.5s | 碎岩 |
| 6:07 | mit.ally.aquaveil | 2.5s | 山崩 |
| 6:31 | mit.party.plenary | 2.5s | 追踪爆炸 |
| 7:12 | mit.party.temperance | 3.0s | 究极 |
| 7:57 | mit.party.liturgy | 3.0s | 魔导核爆 |
| 8:06 | mit.ally.aquaveil | 2.5s | 追踪射线 |
| 8:14 | mit.party.plenary | 2.5s | 引爆吸附式炸弹 |
| 8:29 | mit.ally.benison | 2.5s | 邪气龙卷 |
| 8:38 | util.anti_kb | 2.5s | 地裂 |
| 9:24 | mit.party.temperance | 3.0s | 寒风之啸 |
| 9:29 | mit.ally.aquaveil | 2.5s | 追踪射线 |
| 9:31 | mit.ally.benison | 2.5s | 引爆吸附式炸弹 |
| 9:56 | mit.party.plenary | 2.5s | 以太炸弹 |
| 10:23 | mit.ally.benison | 2.5s | 飞翎雨 |
| 10:38 | util.anti_kb | 2.5s | 地裂 |
| 10:47 | mit.ally.aquaveil | 2.5s | attack |
| 11:12 | mit.ally.benison | 2.5s | 中高压 |
| 11:12 | mit.party.liturgy | 3.0s | 羽枪 |
| 11:22 | mit.party.plenary | 2.5s | 究极 |
| 11:40 | mit.party.temperance | 3.0s | 以太炸弹 |
| 11:44 | mit.ally.benison | 2.5s | attack |
| 12:16 | mit.ally.benison | 2.5s | attack |
| 12:19 | mit.ally.aquaveil | 2.5s | 深红旋风 |
| 12:27 | mit.party.plenary | 2.5s | 地狱之火炎 |
| 12:47 | mit.ally.benison | 2.5s | attack |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20

职业攻略：[guides/ai.whm.md](../guides/ai.whm.md)

## 学者（ai.sch）

- 减伤条目 50，爆发窗口 7

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:11 | mit.party.sacred_soil | 3.0s | 寒风之歌 |
| 0:27 | mit.ally.excogitation | 3.0s | 气旋 |
| 0:36 | mit.ally.protraction | 3.0s | 气旋 |
| 0:39 | mit.party.seraph | 3.0s | 寒风之啸 |
| 1:13 | mit.party.sacred_soil | 3.0s | 大气爆发 |
| 1:39 | mit.party.seraphism | 3.0s | 寒风之歌 |
| 2:05 | mit.party.expedient | 3.0s | 中高压 |
| 2:05 | mit.ally.excogitation | 3.0s | 下行突风 |
| 2:18 | mit.ally.protraction | 3.0s | 光辉炎柱 |
| 2:25 | mit.party.sacred_soil | 3.0s | 地狱之火炎 |
| 3:01 | mit.party.seraph | 3.0s | Combined DoTs |
| 3:18 | mit.ally.excogitation | 3.0s | attack |
| 3:28 | mit.party.fey_illumination | 3.0s | 地狱之火炎 |
| 4:10 | mit.party.sacred_soil | 3.0s | 大地之怒 |
| 4:21 | mit.ally.protraction | 3.0s | 碎岩 |
| 4:24 | mit.ally.excogitation | 3.0s | 山崩 |
| 4:35 | mit.party.expedient | 3.0s | 大地粉碎 |
| 4:51 | util.anti_kb | 3.0s | 地裂 |
| 5:00 | mit.party.sacred_soil | 3.0s | 怒震 |
| 5:19 | mit.ally.excogitation | 3.0s | 攻击 |
| 5:29 | mit.party.seraph | 3.0s | 大地粉碎 |
| 6:02 | mit.ally.protraction | 3.0s | 碎岩 |
| 6:07 | mit.ally.excogitation | 3.0s | 山崩 |
| 6:31 | mit.party.sacred_soil | 3.0s | 追踪爆炸 |
| 7:12 | mit.party.sacred_soil | 3.0s | 究极 |
| 7:57 | mit.party.sacred_soil | 3.0s | 魔导核爆 |
| 8:06 | mit.ally.excogitation | 3.0s | 追踪射线 |
| 8:14 | mit.party.fey_illumination | 3.0s | 引爆吸附式炸弹 |
| 8:29 | mit.ally.protraction | 3.0s | 邪气龙卷 |
| 8:38 | util.anti_kb | 3.0s | 地裂 |
| 9:18 | mit.party.seraph | 3.0s | 怒震 |
| 9:24 | mit.party.sacred_soil | 3.0s | 寒风之啸 |
| 9:29 | mit.ally.excogitation | 3.0s | 追踪射线 |
| 9:31 | mit.ally.protraction | 3.0s | 引爆吸附式炸弹 |
| 9:56 | mit.party.sacred_soil | 3.0s | 以太炸弹 |
| 10:09 | mit.party.expedient | 3.0s | 以太炸弹 |
| 10:23 | mit.ally.excogitation | 3.0s | 飞翎雨 |
| 10:38 | util.anti_kb | 3.0s | 地裂 |
| 10:47 | mit.ally.protraction | 3.0s | attack |
| 11:12 | mit.ally.excogitation | 3.0s | 中高压 |
| 11:12 | mit.party.sacred_soil | 3.0s | 羽枪 |
| 11:22 | mit.party.seraph | 3.0s | 究极 |
| 11:40 | mit.party.fey_illumination | 3.0s | 以太炸弹 |
| 11:47 | mit.ally.protraction | 3.0s | attack |
| 12:16 | mit.party.sacred_soil | 3.0s | 大气爆发 |
| 12:19 | mit.ally.excogitation | 3.0s | 深红旋风 |
| 12:27 | mit.party.seraphism | 3.0s | 地狱之火炎 |
| 12:47 | mit.ally.protraction | 3.0s | attack |
| 12:56 | mit.party.sacred_soil | 3.0s | 引爆吸附式炸弹 |
| 13:05 | mit.ally.excogitation | 3.0s | attack |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20

职业攻略：[guides/ai.sch.md](../guides/ai.sch.md)

## 武士（ai.sam）

- 减伤条目 35，爆发窗口 14

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:03 | mit.self.tengentsu | 2.0s | 攻击 |
| 0:36 | mit.self.tengentsu | 2.0s | 气旋 |
| 0:52 | mit.self.tengentsu | 2.0s | 攻击 |
| 1:28 | mit.self.tengentsu | 2.0s | 攻击 |
| 1:43 | mit.self.tengentsu | 2.0s | 攻击 |
| 2:05 | mit.party.feint | 3.0s | 下行突风 |
| 2:18 | mit.self.tengentsu | 2.0s | 光辉炎柱 |
| 2:39 | mit.self.tengentsu | 2.0s | 烈焰焚烧 |
| 2:56 | mit.self.tengentsu | 2.0s | attack |
| 3:18 | mit.self.tengentsu | 2.0s | attack |
| 3:39 | mit.self.tengentsu | 2.0s | attack |
| 4:21 | mit.self.tengentsu | 2.0s | 碎岩 |
| 4:24 | mit.party.feint | 3.0s | 山崩 |
| 4:51 | util.anti_kb | 3.0s | 地裂 |
| 5:03 | mit.self.tengentsu | 2.0s | 攻击 |
| 5:19 | mit.self.tengentsu | 2.0s | 攻击 |
| 5:36 | mit.self.tengentsu | 2.0s | 攻击 |
| 6:02 | mit.self.tengentsu | 2.0s | 碎岩 |
| 6:07 | mit.party.feint | 3.0s | 山崩 |
| 8:03 | mit.self.tengentsu | 2.0s | attack |
| 8:29 | mit.self.tengentsu | 2.0s | 邪气龙卷 |
| 8:38 | util.anti_kb | 3.0s | 地裂 |
| 8:45 | mit.self.tengentsu | 2.0s | attack |
| 9:29 | mit.self.tengentsu | 2.0s | 追踪射线 |
| 9:47 | mit.self.tengentsu | 2.0s | attack |
| 10:29 | mit.self.tengentsu | 2.0s | 追踪射线 |
| 10:38 | util.anti_kb | 3.0s | 地裂 |
| 10:47 | mit.self.tengentsu | 2.0s | attack |
| 11:12 | mit.self.tengentsu | 2.0s | 中高压 |
| 11:33 | mit.self.tengentsu | 2.0s | 以太波动 |
| 11:50 | mit.self.tengentsu | 2.0s | attack |
| 12:10 | mit.self.tengentsu | 2.0s | attack |
| 12:27 | mit.self.tengentsu | 2.0s | attack |
| 12:47 | mit.self.tengentsu | 2.0s | attack |
| 13:05 | mit.self.tengentsu | 2.0s | attack |

爆发/药水窗口：0:05–0:20、1:05–1:20、2:05–2:20、3:05–3:20、4:05–4:20、5:05–5:20、6:05–6:20、7:05–7:09、8:05–8:20、9:05–9:20、10:05–10:20、11:05–11:20、12:05–12:20、13:05–13:20

职业攻略：[guides/ai.sam.md](../guides/ai.sam.md)

## 诗人（ai.bard）

- 减伤条目 14，爆发窗口 7

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:11 | mit.party.troubadour | 3.0s | 寒风之歌 |
| 1:13 | mit.party.natures_minne | 3.0s | 大气爆发 |
| 3:28 | mit.party.troubadour | 3.0s | 地狱之火炎 |
| 4:10 | mit.party.natures_minne | 3.0s | 大地之怒 |
| 4:51 | util.anti_kb | 2.5s | 地裂 |
| 5:00 | mit.party.troubadour | 3.0s | 怒震 |
| 7:12 | mit.party.troubadour | 3.0s | 究极 |
| 7:57 | mit.party.natures_minne | 3.0s | 魔导核爆 |
| 8:38 | util.anti_kb | 2.5s | 地裂 |
| 9:24 | mit.party.troubadour | 3.0s | 寒风之啸 |
| 10:38 | util.anti_kb | 2.5s | 地裂 |
| 11:12 | mit.party.troubadour | 3.0s | 羽枪 |
| 11:22 | mit.party.natures_minne | 3.0s | 究极 |
| 12:56 | mit.party.troubadour | 3.0s | 引爆吸附式炸弹 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:25、12:05–12:25

职业攻略：[guides/ai.bard.md](../guides/ai.bard.md)

## 机工士（ai.mch）

- 减伤条目 15，爆发窗口 7

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:11 | mit.party.tactician | 3.0s | 寒风之歌 |
| 0:27 | mit.party.dismantle | 3.0s | 气旋 |
| 3:28 | mit.party.tactician | 3.0s | 地狱之火炎 |
| 4:24 | mit.party.dismantle | 3.0s | 山崩 |
| 4:51 | util.anti_kb | 2.5s | 地裂 |
| 5:00 | mit.party.tactician | 3.0s | 怒震 |
| 7:12 | mit.party.tactician | 3.0s | 究极 |
| 8:06 | mit.party.dismantle | 3.0s | 追踪射线 |
| 8:38 | util.anti_kb | 2.5s | 地裂 |
| 9:24 | mit.party.tactician | 3.0s | 寒风之啸 |
| 10:09 | mit.party.dismantle | 3.0s | 以太炸弹 |
| 10:38 | util.anti_kb | 2.5s | 地裂 |
| 11:12 | mit.party.tactician | 3.0s | 羽枪 |
| 12:19 | mit.party.dismantle | 3.0s | 深红旋风 |
| 12:56 | mit.party.tactician | 3.0s | 引爆吸附式炸弹 |

爆发/药水窗口：0:05–0:20、2:05–2:20、4:05–4:20、6:05–6:20、8:05–8:20、10:05–10:20、12:05–12:20

职业攻略：[guides/ai.mch.md](../guides/ai.mch.md)

## 黑魔法师（ai.blm）

- 减伤条目 14，爆发窗口 7

| 时间 | 减伤 | 提前量 | 触发机制 |
|---|---|---|---|
| 0:11 | mit.party.addle | 3.0s | 寒风之歌 |
| 0:27 | mit.self.manaward | 3.0s | 气旋 |
| 3:28 | mit.party.addle | 3.0s | 地狱之火炎 |
| 4:24 | mit.self.manaward | 3.0s | 山崩 |
| 4:51 | util.anti_kb | 3.0s | 地裂 |
| 5:00 | mit.party.addle | 3.0s | 怒震 |
| 7:12 | mit.party.addle | 3.0s | 究极 |
| 8:06 | mit.self.manaward | 3.0s | 追踪射线 |
| 8:38 | util.anti_kb | 3.0s | 地裂 |
| 9:24 | mit.party.addle | 3.0s | 寒风之啸 |
| 10:38 | util.anti_kb | 3.0s | 地裂 |
| 11:12 | mit.party.addle | 3.0s | 羽枪 |
| 12:19 | mit.self.manaward | 3.0s | 深红旋风 |
| 12:56 | mit.party.addle | 3.0s | 引爆吸附式炸弹 |

爆发/药水窗口：0:05–0:25、2:05–2:25、4:05–4:25、6:05–6:25、8:05–8:25、10:05–10:25、12:05–12:25

职业攻略：[guides/ai.blm.md](../guides/ai.blm.md)
