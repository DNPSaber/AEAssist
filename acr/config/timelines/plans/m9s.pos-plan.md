# M9S (阿卡狄亚零式登天斗技场 重量级1 · Vamp Fatale) 八位置时间轴主计划

- **Encounter**: `m9s` (`territoryId=1321`, `encounterHash=368c71e41a82cf33`, `lengthMs=507000`, 4 phases: `p1..p4`)
- **证据来源**:
  - FFLogs v2 本地缓存统计: `artifacts/pos-evidence/m9s.evidence.md` (**n=9**)
  - 主流攻略交叉核对: ConsoleGamesWiki (`AAC Heavyweight M1 (Savage)`), Icy Veins M9S Guide, Kitten ERP Guides (Game8/Nukemaru EN/JP PF), NGA M9S-M12S 时间轴与团减参考

## 1. 伤害属性与机制核验

- **物理伤害（仅 3 个事件）**: `p4_45963_1` / `p4_45963_2` / `p4_45963_3`（Plummet / 掉落，南北双坦克塔）。
  - 骑士 `mit.self.bulwark` 与绝枪 `mit.self.camouflage` **仅**覆盖 Physical 事件。
- **魔法伤害（其余全部事件）**: 所有 `Raidwide`、`MultiHit`、`Hardcore`、`Aetherletting`、`Ultrasonic Spread/Amp`、`Bloody Bondage`、`Explosion`。
  - `dark_missionary` / `heart_of_light` / `dark_mind` / `addle` / `magick_barrier` / `fey_illumination` 仅用于 Magical 事件。
- **击退免疫**: 核心时间轴无强制击退免疫机制（FFLogs n=9 仅 `p3_45970_2` 出现 11% 可选防击退），因此不自动派发 `util.anti_kb`。
- **无敌逃课说明**: `p1_45951_1` / `p3_45951_1` (Hardcore) 与 `p1_45942_1` (Blast Beat, FFLogs 67% 无敌) 仅在 `.Note(...)` 中注明可选无敌，脚本严禁调用 `UseCommand("mit.self.{hallowed_ground,holmgang,superbolide,living_dead}")`。

## 2. 换T分析（无强制换T）

| 事件 | 机制 | FFLogs 成对换T率 | 结论 |
|---|---|---:|---|
| `p1_45951_1` | 硬核之声 (Hardcore) | `0%/22%/0%` | 仇恨前 2 名同时吃 AoE 死刑；无须强制换T，22% 为开场 ST 退避稳仇恨 |
| `p3_45951_1` | 硬核之声 (Hardcore) | `0%/0%/0%` | 双T同步减伤 + 治疗分别支援 MT/ST |
| `p4_45963_1/2/3` | 掉落 (Plummet ×3) | 最高 `11%/11%/11%` (1/9) | 南北双坦克塔（MT 北 / ST 南），默认不自动挑衅退避 |
| `p4_45956_2` | 魅亡之音 (Killer Voice) | `11%/11%/11%` (1/9) | 非强制换T，保留常规减伤 |
| `p4_47235_1/2` | 音速流散 (Ultrasonic Spread) | `0%/0%/0%` | 狱外职能死刑扇形，双T各自开个人减伤 |

## 3. 核心错峰团减总表（零重叠）

| 技能 | CD | 位次 | 绑定事件（绝对命中时间） |
|---|---:|---|---|
| 雪仇 `reprisal` | 60s | **MT** | `p1_45956_1`(11.1s), `p2_45926_1`(139.4s), `p3_45955_1`(257.8s), `p4_45926_1`(357.6s), `p4_45983_2`(432.4s), `p4_45955_1`(499.7s) |
| 雪仇 `reprisal` | 60s | **ST** | `p1_45955_1`(47.6s), `p3_45935_1`(172.9s), `p3_45938_1`(272.0s), `p4_45933_1`(372.0s), `p4_45985_1`(454.8s) |
| 坦克 90s 团减 | 90s | **MT** | `p1_45926_1`(61.9s), `p3_45935_1`(172.9s), `p3_45938_1`(272.0s), `p4_45936_1`(391.0s), `p4_45955_1`(499.7s) |
| 坦克 90s 团减 | 90s | **ST** | `p1_45955_1`(47.6s), `p3_45933_1`(153.9s), `p3_45955_1`(257.8s), `p4_45926_1`(357.6s), `p4_45985_1`(454.8s) |
| 牵制 `feint` | 90s | **D1** | `p4_45963_1`(297.4s, Physical TB塔) |
| 牵制 `feint` | 90s | **D2** | `p4_45963_2`(315.5s, Physical TB塔) |
| 远敏 90s 团减 | 90s | **D3** | `p1_45955_1`(47.6s), `p3_45935_1`(172.9s), `p3_45938_1`(272.0s), `p4_45936_1`(391.0s), `p4_45955_1`(499.7s) |
| 昏乱 `addle` | 90s | **D4** | `p1_45956_1`(11.1s), `p3_45935_1`(172.9s), `p3_45938_1`(272.0s), `p4_45936_1`(391.0s), `p4_45955_1`(499.7s) |

## 4. 八位点覆盖策略

- **坦克（`ai.war` / `ai.pld` / `ai.drk` / `ai.gnb`）**：全部脚本同时包含 `MT` 与 `ST` 分支；双T均覆盖所有死刑个人减伤，互给支援使用 `TimelineValue.FromUtf8String("cotank")`。
- **治疗（`ai.whm` / `ai.ast` / `ai.sch` / `ai.sge`）**：全部脚本同时覆盖主位（WHM/AST→`H1`，SCH/SGE→`H2`）与备位（`H2`/`H1`）；所有单体 `mit.ally.*` 显式传 `target`（`mt`/`st`），确保双T死刑各自吃到治疗单减。
- **近战（`ai.mnk` / `ai.drg` / `ai.nin` / `ai.sam` / `ai.rpr` / `ai.vpr`）**：全部脚本同时包含 `D1` 与 `D2` 错峰牵制（因 `job-profiles` 将 `feint` 标为 `effectiveDamageTypes=[Physical]`，自动基线绑定至物理死刑塔 `p4_45963_1/2`）；个人减伤仅绑定 `Raidwide`/`MultiHit`（禁止在纯 `TankBuster` 上开个人减伤）。`ai.sam` (`AutoThirdEyeForKenki`) 与 `ai.rpr` (`AutoArcaneCrest`) 由 ACR 内置主动触发，脚本不再重复派发以免 L5 冲突。
- **远敏（`ai.bard` / `ai.mch` / `ai.dnc`）**：全部绑定 `D3`，含 90s 团减与 `natures_minne` / `dismantle` / `curing_waltz` / `improvisation`。
- **法系（`ai.blm` / `ai.smn` / `ai.rdm` / `ai.pct`）**：全部绑定 `D4`，含 90s `addle`、`magick_barrier` / `tempera_grassa` 与仅用于 AoE 的个人护盾。
- **爆发窗（All）**：完整保留各职业原有 `AllowBurstWindow`。
