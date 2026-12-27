# TEA (亚历山大绝境战 · The Epic of Alexander) 八位置时间轴主计划

- **Encounter**: `tea` (`territoryId=887`, `contentId=694`, `encounter=1075`, `encounterHash=ed193c0450f54699`, `lengthMs=1007000`, 7 phases: `p1 -> p2 -> p3 -> p4 -> p5 -> p5-end -> p6`)
- **等级同步说明**: 游戏内为 **Lv80 同步**，L5 离线模拟器以 **Lv100** 运行。高于 Lv80 的技能已在 `.Note(...)` 与本文第 5 节明确标注。
- **证据来源**:
  - FFLogs v2 本地缓存统计: `artifacts/pos-evidence/tea.evidence.md` (**n=9**)
  - 主流攻略交叉核对: ConsoleGamesWiki (`The Epic of Alexander (Ultimate)`), Icy Veins TEA Guide, The Balance (TEA Tank/Mit Notes), Tuufless TEA Notes, NGA 亚历山大绝境战攻略

## 1. 伤害属性与不可选中窗口

- **物理事件 (Physical)**：`p1_18864_1/2/3`(Fluid Swing)、`p1_18871_1/2`(Fluid Strike)、`p2_18503_1`(Double Rocket Punch)、`p2_18506_1`(Super Jump)、`p3_18539_1`/`p4_18539_1`(Alpha Sword)、`p4_18506_1/2`(Super Jump)、`p6_18565_1`(J Jump)。
  - `feint` / `bulwark` / `camouflage` **仅**用于目标可选中的 Physical 事件（避开 `p3_18539_1`/`p4_18539_1`/`p6_18565_1` 不可选中窗口）。
- **魔法事件 (Magical)**：Cascade、Hand of Parting/Pain、Protean Wave、Drainage、J Kick、Whirlwind、Photon、Crashing Wave/Thunder、Hidden Mine、Flarethrower、Chastening Heat、Divine Spear、Incinerating Heat、Mega Holy、J Storm/Wave、Divine Judgment、Collective Reprobation、Plaint 系列、Ordained Capital Punishment、Ordained Punishment、Irresistible Grace。
  - `dark_missionary` / `heart_of_light` / `dark_mind` / `addle` / `magick_barrier` **仅**用于目标可选中的 Magical 事件。
- **不可选中窗口规避**：`p1_18516_1`(J Kick)、`p4_19025_1`(Incinerating Heat)、`p5-end_18554_1`(Divine Judgment)、`p6_18530_1/2`(Plaint of Solidarity)、`p6_18565_1`(J Jump) 均不放置 Boss 目标减伤（`reprisal`/`feint`/`addle`/`dismantle`）。
- **防击退 (`util.anti_kb`)**：全员在 `p1_18484_1` (Limit Cut, FFLogs 88%) 与 `p4_18484_1` (Wormhole, FFLogs 100%) 配置 `util.anti_kb`（间距 336.5s >> 120s CD）。
- **无敌逃课说明**：脚本严禁调用 `UseCommand("mit.self.{hallowed_ground,holmgang,superbolide,living_dead}")`，仅在 `.Note(...)` 标注可选无敌。

## 2. 换T规划表（全部受 `tank_swap` 选项控制，交替 MT<->ST 确保退避 120s CD）

| 阶段 | 事件 | 机制 | 类型 | 挑衅 | 退避 | Lead (P/S ms) | shirkOptional | FFLogs 换T率 / 中位偏移 |
|---|---|---|---|---|---|---|---:|---|
| `p1` | `p1_18864_2` | 流体摆动 (Fluid Swing) | `provoke-only` | **ST** | **MT** | 2800/- | `True` | 89%/0%/0% / P=2853ms, S=- |
| `p3` | `p3_19072_1` | 神罚射线 (Chastening Heat) | `full-swap` | **ST** | **MT** | 2500/1000 | `False` | 100%/11%/11% / P=-3401ms, S=-2315ms |
| `p4` | `p4_19074_1` | 圣炎 (Divine Spear) | `full-swap` | **MT** | **ST** | 2500/1000 | `False` | 44%/44%/44% / P=5062ms, S=5770ms |
| `p6` | `p6_18577_1` | 诛罚 #1 (Ordained Punishment #1) | `full-swap` | **ST** | **MT** | 3200/2000 | `False` | 100%/78%/78% / P=-3264ms, S=-2019ms |
| `p6` | `p6_18577_2` | 诛罚 #2 (Ordained Punishment #2) | `full-swap` | **MT** | **ST** | 2900/1300 | `False` | 100%/78%/78% / P=-2861ms, S=-1302ms |
| `p6` | `p6_18577_3` | 诛罚 #3 (Ordained Punishment #3) | `full-swap` | **ST** | **MT** | 3200/500 | `False` | 100%/50%/50% / P=-3275ms, S=-508ms |

> P2 双体（CC/BJ）分别由双T拉开且 `Double Rocket Punch` 为双T分摊死刑，FFLogs 换T率 0%/0%/0%，无强制换T。
> `p6_18577_1` MT 退避 → `p6_18577_3` MT 退避间距 **147.2s >= 120s CD**。

## 3. 核心错峰团减总表（零重叠）

| 技能 | CD | 位次 | 绑定事件 |
|---|---:|---|---|
| 雪仇 `reprisal` | 60s | **MT** | `p1_18470_1`, `p1_18470_2`, `p2_18882_1`, `p2_18882_2`, `p4_19075_1`, `p6_18573_1`, `p6_18580_1` |
| 雪仇 `reprisal` | 60s | **ST** | `p1_18870_1`, `p2_18487_1`, `p2_18496_3`, `p4_19075_2`, `p6_18580_2` |
| 坦克 90s 团减 | 90s | **MT** | `p1_18870_1`, `p1_18516_1`, `p2_18882_2`, `p4_19075_2`, `p5-end_18554_1`, `p6_18573_1`, `p6_18530_2`, `p6_18580_2` |
| 坦克 90s 团减 | 90s | **ST** | `p1_18470_2`, `p2_18496_1`, `p4_18540_1`, `p4_19075_1`, `p6_18530_1`, `p6_18580_1` |
| 牵制 `feint` | 90s | **D1** | `p1_18864_1`, `p2_18503_1` |
| 牵制 `feint` | 90s | **D2** | `p1_18864_2`, `p2_18506_1` |
| 远敏 90s 团减 | 90s | **D3** | `p1_18870_1`, `p1_18516_1`, `p2_18882_2`, `p4_19075_1`, `p5-end_18554_1`, `p6_18573_1`, `p6_18530_2`, `p6_18580_2` |
| 昏乱 `addle` | 90s | **D4** | `p1_18870_1`, `p2_18487_1`, `p4_19075_1`, `p6_18573_1`, `p6_18580_1` |

## 4. 逐阶段八位置矩阵（与 C# 脚本严格同源）

### `p1` (anchor=0.0s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p1_18864_1` | 11.0 | Physical/TankBuster/High | rampart/blackest_night/heart_of_corundum/camouflage... | shadow_wall/blackest_night(cotank)/nebula/camouflage... | exaltation(mt)/protraction(mt)/krasis(mt)/aquaveil(mt) | exaltation(st)/protraction(st)/krasis(st)/aquaveil(st) | feint | - | - | - |
| `p1_18470_1` | 19.1 | Magical/Raidwide/High | reprisal | - | collective_unconscious/sacred_soil/kerachole/plenary | - | - | - | curing_waltz | - |
| `p1_18864_2` | 37.3 | Physical/TankBuster/High | blackest_night(cotank)/heart_of_corundum(cotank)/intervention(cotank)/nascent_flash(cotank) | rampart/blackest_night/provoke/heart_of_corundum... | celestial_intersection(mt)/excogitation(mt)/taurochole(mt)/benison(mt) | celestial_intersection(st)/excogitation(st)/taurochole(st)/benison(st) | - | feint | - | - |
| `p1_18870_1` | 38.3 | Magical/MultiHit/Lethal | dark_missionary/heart_of_light/divine_veil/shake_it_off | reprisal/passage_of_arms | neutral_sect/macrocosmos/fey_illumination/seraph... | collective_unconscious/sacred_soil/expedient/kerachole... | riddle_of_earth/shade_shift | mantra/riddle_of_earth/shade_shift | troubadour/shield_samba/tactician | addle |
| `p1_18471_1` | 86.4 | Magical/TankBuster/High | shadow_wall/blackest_night/dark_mind/nebula... | blackest_night/dark_mind/heart_of_corundum/sheltron... | exaltation(mt)/protraction(mt)/krasis(mt)/aquaveil(mt) | exaltation(st)/protraction(st)/krasis(st)/aquaveil(st) | - | - | - | - |
| `p1_18470_2` | 91.6 | Magical/Raidwide/Lethal | reprisal/passage_of_arms | dark_missionary/heart_of_light/divine_veil/shake_it_off | collective_unconscious/sacred_soil/expedient/kerachole... | neutral_sect/macrocosmos/sacred_soil/fey_illumination... | mantra | - | natures_minne/curing_waltz/improvisation/dismantle | manaward/tempera_grassa/magick_barrier/radiant_aegis |
| `p1_18484_1` | 125.4 | Physical/Knockback/Medium | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb |
| `p1_18516_1` | 144.0 | Magical/Raidwide/High | dark_missionary/heart_of_light/divine_veil/shake_it_off | - | - | sacred_soil/kerachole | - | - | troubadour/shield_samba/tactician | - |

### `p2` (anchor=152.2s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p2_18882_1` | 156.2 | Magical/Raidwide/High | reprisal | - | collective_unconscious/plenary | - | - | - | - | - |
| `p2_18487_1` | 180.8 | Magical/MultiHit/Lethal | - | reprisal/passage_of_arms | neutral_sect/sacred_soil/fey_illumination/seraph... | collective_unconscious/sacred_soil/expedient/kerachole... | riddle_of_earth/shade_shift | mantra/riddle_of_earth/shade_shift | curing_waltz | addle/radiant_aegis |
| `p2_18496_1` | 195.2 | Magical/Raidwide/High | - | dark_missionary/heart_of_light/divine_veil/shake_it_off | - | - | mantra | - | - | - |
| `p2_18497_1` | 195.2 | Magical/TankBuster/High | blackest_night/heart_of_corundum/sheltron/bloodwhetting | blackest_night/heart_of_corundum/sheltron/bloodwhetting | celestial_intersection(mt)/excogitation(mt)/taurochole(mt)/benison(mt) | celestial_intersection(st)/excogitation(st)/taurochole(st)/benison(st) | - | - | - | - |
| `p2_18514_1` | 212.4 | Magical/TankBuster/High | rampart | - | - | - | - | - | - | - |
| `p2_18497_2` | 224.9 | Magical/TankBuster/High | blackest_night/dark_mind/heart_of_corundum/sheltron... | blackest_night/dark_mind/heart_of_corundum/sheltron... | celestial_intersection(mt)/benison(mt) | celestial_intersection(st)/benison(st) | - | - | - | - |
| `p2_18496_2` | 225.0 | Magical/Raidwide/High | - | - | sacred_soil/kerachole | - | - | - | - | - |
| `p2_18882_2` | 245.9 | Magical/Raidwide/High | reprisal/dark_missionary/heart_of_light/divine_veil... | - | collective_unconscious/macrocosmos/expedient/holos... | collective_unconscious/neutral_sect/sacred_soil/fey_illumination... | - | - | troubadour/natures_minne/shield_samba/curing_waltz... | manaward/tempera_grassa/magick_barrier/radiant_aegis |
| `p2_18497_3` | 254.7 | Magical/TankBuster/High | blackest_night/heart_of_corundum/sheltron/bloodwhetting | blackest_night/heart_of_corundum/sheltron/bloodwhetting | celestial_intersection(mt)/excogitation(mt)/taurochole(mt)/benison(mt) | celestial_intersection(st)/excogitation(st)/taurochole(st)/benison(st) | - | - | - | - |
| `p2_18496_3` | 254.7 | Magical/Raidwide/High | - | reprisal | - | - | - | - | - | - |
| `p2_18503_1` | 293.3 | Physical/TankBuster/Lethal | shadow_wall/blackest_night/nebula/heart_of_corundum... | rampart/shadow_wall/blackest_night/nebula... | exaltation(mt)/protraction(mt)/krasis(mt)/aquaveil(mt) | exaltation(st)/protraction(st)/krasis(st)/aquaveil(st) | feint | - | - | - |
| `p2_18506_1` | 300.8 | Physical/TankBuster/High | - | - | - | - | - | feint | - | - |

### `p3` (anchor=302.8s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p3_19072_1` | 332.2 | Magical/TankBuster/Lethal | rampart/dark_mind/blackest_night(cotank)/ShirkOtherTank... | blackest_night/dark_mind/provoke/heart_of_corundum... | celestial_intersection(mt)/excogitation(mt)/taurochole(mt)/benison(mt) | celestial_intersection(st)/excogitation(st)/taurochole(st)/benison(st) | - | - | - | - |

### `p4` (anchor=344.8s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p4_18540_1` | 380.4 | Magical/MultiHit/Medium | - | dark_missionary/heart_of_light/divine_veil/shake_it_off | - | - | - | - | - | - |
| `p4_18506_1` | 409.4 | Physical/TankBuster/High | camouflage/bulwark | camouflage/bulwark | - | - | - | - | - | - |
| `p4_19072_1` | 421.7 | Magical/TankBuster/Lethal | shadow_wall/dark_mind/nebula/sentinel... | shadow_wall/dark_mind/nebula/sentinel... | celestial_intersection(mt)/excogitation(mt)/taurochole(mt)/benison(mt) | celestial_intersection(st)/excogitation(st)/taurochole(st)/benison(st) | - | - | - | - |
| `p4_19074_1` | 426.8 | Magical/TankBuster/Lethal | rampart/blackest_night/provoke/heart_of_corundum... | rampart/blackest_night(cotank)/ShirkOtherTank/heart_of_corundum(cotank)... | exaltation(mt)/protraction(mt)/krasis(mt)/aquaveil(mt) | exaltation(st)/protraction(st)/krasis(st)/aquaveil(st) | - | - | - | - |
| `p4_18484_1` | 461.9 | Physical/Knockback/High | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb |
| `p4_19025_1` | 481.0 | Magical/Raidwide/High | - | - | - | collective_unconscious/sacred_soil/kerachole/plenary | - | - | - | - |
| `p4_19075_1` | 493.9 | Magical/Raidwide/Lethal | reprisal/passage_of_arms | dark_missionary/heart_of_light/divine_veil/shake_it_off | collective_unconscious/macrocosmos/sacred_soil/fey_illumination... | neutral_sect/expedient/seraph/holos | mantra/riddle_of_earth/shade_shift | riddle_of_earth/shade_shift | troubadour/shield_samba/curing_waltz/tactician | addle |
| `p4_19075_2` | 501.0 | Magical/Raidwide/Lethal | dark_missionary/heart_of_light/divine_veil/shake_it_off | reprisal/passage_of_arms | neutral_sect/expedient/seraph/holos | macrocosmos/fey_illumination/panhaima/temperance... | - | mantra | natures_minne/improvisation/dismantle | manaward/tempera_grassa/magick_barrier/radiant_aegis |

### `p5-end` (anchor=588.8s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p5-end_18554_1` | 602.3 | Magical/Raidwide/Lethal | dark_missionary/heart_of_light/divine_veil/shake_it_off | - | collective_unconscious/sacred_soil/kerachole/plenary | collective_unconscious/sacred_soil/kerachole/plenary | - | - | troubadour/shield_samba/tactician | radiant_aegis |

### `p6` (anchor=670.3s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p6_18573_1` | 704.8 | Magical/MultiHit/Low | reprisal/dark_missionary/heart_of_light/divine_veil... | - | - | collective_unconscious/sacred_soil/kerachole/plenary | - | - | troubadour/shield_samba/tactician | addle |
| `p6_18530_1` | 759.7 | Magical/Raidwide/High | - | dark_missionary/heart_of_light/divine_veil/shake_it_off | collective_unconscious/sacred_soil/kerachole/plenary | sacred_soil/kerachole | - | - | curing_waltz | radiant_aegis |
| `p6_18579_1` | 777.6 | Magical/TankBuster/High | rampart/blackest_night/dark_mind/heart_of_corundum... | blackest_night/dark_mind/heart_of_corundum/sheltron... | exaltation(mt)/protraction(mt)/krasis(mt)/aquaveil(mt) | exaltation(st)/protraction(st)/krasis(st)/aquaveil(st) | - | - | - | - |
| `p6_18577_1` | 783.6 | Magical/TankBuster/Lethal | shadow_wall/ShirkOtherTank/nebula/sentinel... | rampart/shadow_wall/provoke/nebula... | celestial_intersection(mt)/excogitation(mt)/taurochole(mt)/benison(mt) | celestial_intersection(st)/excogitation(st)/taurochole(st)/benison(st) | - | - | - | - |
| `p6_18530_2` | 849.1 | Magical/Raidwide/High | dark_missionary/heart_of_light/divine_veil/shake_it_off | - | collective_unconscious/sacred_soil/kerachole/plenary | sacred_soil/kerachole | - | - | troubadour/shield_samba/curing_waltz/tactician | - |
| `p6_18579_2` | 877.6 | Magical/TankBuster/Lethal | rampart/blackest_night/dark_mind/heart_of_corundum... | blackest_night/dark_mind/heart_of_corundum/sheltron... | exaltation(mt)/protraction(mt)/krasis(mt)/aquaveil(mt) | exaltation(st)/protraction(st)/krasis(st)/aquaveil(st) | - | - | - | - |
| `p6_18577_2` | 883.6 | Magical/TankBuster/Lethal | provoke | ShirkOtherTank | celestial_intersection(mt)/benison(mt) | celestial_intersection(st)/benison(st) | - | - | - | - |
| `p6_18580_1` | 910.0 | Magical/Raidwide/Lethal | reprisal/passage_of_arms | dark_missionary/heart_of_light/divine_veil/shake_it_off | collective_unconscious/macrocosmos/sacred_soil/fey_illumination... | neutral_sect/sacred_soil/expedient/seraph... | mantra/riddle_of_earth/shade_shift | riddle_of_earth/shade_shift | natures_minne/curing_waltz/improvisation/dismantle | addle/manaward |
| `p6_18579_3` | 923.3 | Magical/TankBuster/Lethal | shadow_wall/blackest_night/nebula/heart_of_corundum... | rampart/shadow_wall/blackest_night/nebula... | celestial_intersection(mt)/excogitation(mt)/taurochole(mt)/benison(mt) | celestial_intersection(st)/excogitation(st)/taurochole(st)/benison(st) | - | - | - | - |
| `p6_18577_3` | 929.3 | Magical/TankBuster/Lethal | ShirkOtherTank | provoke | - | - | - | - | - | - |
| `p6_18580_2` | 954.6 | Magical/Raidwide/Lethal | dark_missionary/heart_of_light/divine_veil/shake_it_off | reprisal/passage_of_arms | neutral_sect/sacred_soil/expedient/seraph... | collective_unconscious/macrocosmos/sacred_soil/fey_illumination... | - | mantra | troubadour/shield_samba/tactician | tempera_grassa/magick_barrier/radiant_aegis |

## 5. Lv80 同步可用性提醒（L5 模拟器运行于 Lv100）

| 职业 | 技能 | 说明 |
|---|---|---|
| `ai.war` | `mit.self.bloodwhetting` | Lv82；Lv80同步为原初的直觉 (Raw Intuition，同 actionKey)。 |
| `ai.pld` | `mit.self.sheltron` | Lv80为盾阵 (Sheltron)；Lv82才升级为圣盾阵。 |
| `ai.drk` | `mit.self.shadow_wall` | Lv80为暗影墙 (Shadow Wall)；Lv92才升级为暗影卫。 |
| `ai.gnb` | `mit.self.heart_of_corundum` | Lv82；Lv80同步为石之心 (Heart of Stone，同 actionKey)。 |
| `ai.whm` | `mit.ally.aquaveil / mit.party.liturgy` | 水流幕 Lv86、礼仪之铃 Lv90、神祝祷2层 Lv88；Lv80实战仅可用节制/全大赦/单层神祝祷。 |
| `ai.ast` | `mit.ally.exaltation / mit.party.macrocosmos` | 擢升 Lv86、大宇宙 Lv90、天星交错2层 Lv88；Lv80实战仅可用命运之轮/中间学派/单层天星交错。 |
| `ai.sch` | `mit.ally.protraction / mit.party.expedient` | 生命回生法 Lv86、疾风怒涛之计 Lv90、炽天附体 Lv100；Lv80实战可用野战治疗阵/异想幻光/炽天召唤/深谋远虑。 |
| `ai.sge` | `mit.ally.krasis` | 自生 Lv86、智慧之爱 Lv100；Lv80实战可用坚角清汁/整体论/泛输血/白牛清汁/输血。 |
| `ai.sam` | `mit.self.tengentsu` | Lv82；Lv80同步为心眼 (Third Eye，同 actionKey)。 |
| `ai.rdm` | `mit.party.magick_barrier` | Lv86技能；Lv80同步不可用。 |
| `ai.pct` | `mit.party.tempera_grassa` | Lv88技能；Lv80同步不可用（涂层 Lv10 可用）。 |
