# DMAD (妖星乱舞绝境战 · Dancing Mad (Ultimate)) 八位置时间轴主计划

- **Encounter**: `dmad` (`territoryId=1363`, `contentId=1094`, `encounter=1085`, `encounterHash=d3648a607e9dae4f`, `lengthMs=1108000`, 8 phases: `p1 -> p1-end -> p2 -> p3 -> p4 -> p5 -> p5-end -> p6`, 155 events)
- **等级说明**: Patch 7.51 实装 **Lv100** 绝境战，与 L5 模拟器等级一致。
- **证据来源**:
  - FFLogs v2 本地缓存统计: `artifacts/pos-evidence/dmad.evidence.md` (**n=9**)
  - 主流攻略交叉核对: Icy Veins (DMU 7.51), Materia Raiding (DMU), HuijiWiki (`妖星乱舞绝境战`), NGA 攻略与团减轴

## 1. 伤害属性与机制约束

- **物理战斗事件 (Physical)**：仅 `p2_49740_1`、`p2_49740_2`（终末双腕 / Ultimate Embrace）。
  - `bulwark` / `camouflage` **仅**用于上述 2 次物理死刑（间距 157.2s >= 90s CD）。
  - `feint` 直发仅用于上述 2 次物理死刑（D1 / D2 错峰）；其余魔法全团AOE采用命名静态回调 `TryFeint`（条件 5% 魔减，零重叠）。
- **魔法战斗事件 (Magical)**：P1 恶狠狠毁荡/超驱动/制裁之光/爆炸、P2 遗弃末世/咏唱危机/破坏之翼、P4 卡奥斯与艾克斯迪斯全部死刑与AOE、P5 究极连击与扑腾腾究极、P6 魔击与究极连发。
  - `dark_missionary` / `heart_of_light` / `dark_mind` / `addle` / `magick_barrier` **仅**用于 Magical 事件。
- **防击退 (`util.anti_kb`)**：DMAD 副本无独立 `Knockback` 事件，主流攻略指出众神之像击退多不可防击退（FFLogs `Anti-KB` 仅 11%），故不强制绑定 `util.anti_kb`。
- **无敌逃课说明**：脚本严禁调用 `UseCommand("mit.self.{hallowed_ground,holmgang,superbolide,living_dead}")`，仅在 `.Note(...)` 标注可选无敌（如 `p1_50179_2`/`p1_49739_2` 67%，`p4_47884_7` / `p6_47958_1` / `p6_47958_2` / `p6_50771_2..5` 100%）。
- **P4 死刑换T说明**：FFLogs v2 中 `p4_47884_1..10` 换T率仅 0–22%（大多为单吃/无敌，如 `_7/_8` 100% 无敌），故未强制加 `full-swap`，仅在 `.Note(...)` 提示可选无敌或换T。
- **保留定制逻辑**：所有 21 职业保留原 `AllowBurstWindow`/`HoldBurstWindow`（含 P5 `HoldBurstWindow("p5", 7974, 17605)`）；`ai.ast` 保留 `DisableAutoHealAndStar`；`ai.sch` 保留 `mut.heal.off`。

## 2. 换T规划表（全部受 `tank_swap` 选项控制，仅在 `P01_P1.cs` 声明一次避免 `TLPL015`）

| 阶段 | 事件 | 机制 | 类型 | 挑衅 | 退避 | Lead (P/S ms) | shirkOptional | FFLogs 换T率 / 中位偏移 |
|---|---|---|---|---|---|---|---:|---|
| `p1` | `p1_50179_1` | 恶狠狠毁荡 #1 (Revolting Ruin III #1) | `full-swap` | **ST** | **MT** | 3400/500 | `False` | 100%/56%/56% / P=-3454.0ms, S=3279.0ms |
| `p1` | `p1_50179_2` | 恶狠狠毁荡 #2 (Revolting Ruin III #2) | `full-swap` | **MT** | **ST** | 4200/500 | `False` | 100%/67%/67% / P=-4256.0ms, S=3946.0ms |
| `p6` | `p6_47955_1` | P6 连续死刑 #1 (47954/47955/47958) | `full-swap` | **ST** | **MT** | 2000/500 | `False` | 100%/78%/78% / P=-1957.0ms, S=-492.0ms |
| `p6` | `p6_47955_2` | P6 连续死刑 #2 (47955/47958) | `full-swap` | **MT** | **ST** | 1600/700 | `False` | 100%/89%/89% / P=-1561.0ms, S=-668.5ms |

## 3. 核心错峰团减总表（零重叠）

| 技能 | CD | 位次 | 绑定事件 |
|---|---:|---|---|
| 雪仇 `reprisal` | 60s | **MT** | `p1_47786_1`, `p1_50722_2`, `p2_47804_1`, `p4_47864_1`, `p4_47868_2`, `p4_47875_1`, `p5_47905_1`, `p5_49738_2`, `p6_47925_1` |
| 雪仇 `reprisal` | 60s | **ST** | `p1_50722_1`, `p2_47805_1`, `p4_47858_1`, `p4_47850_1`, `p4_47868_4`, `p5_47892_1`, `p5_49738_1`, `p6_47937_2`, `p6_47926_2` |
| 牵制 `feint` | 90s | **D1** | `p1_47786_1`, `p2_49740_1`, `p2_47805_1`, `p4_47864_1`, `p5_47892_1`, `p6_47937_2` |
| 牵制 `feint` | 90s | **D2** | `p1_50722_1`, `p2_47804_1`, `p2_49740_2`, `p4_47868_2`, `p5_49738_1`, `p6_47926_1` |
| 远敏 90s 团减 | 90s | **D3** | `p1_47786_1`, `p2_47804_1`, `p2_47805_1`, `p4_47864_1`, `p4_47868_2`, `p5_49738_1`, `p6_47926_1` |
| 昏乱 `addle` | 90s | **D4** | `p1_50722_1`, `p2_47804_1`, `p2_47805_1`, `p4_47864_1`, `p4_47868_2`, `p5_47892_3`, `p6_47929_2` |

## 4. 逐阶段八位置矩阵（与 C# 脚本同源生成）

### `p1` (anchor=0.0s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p1_50179_1` | 16.0 | Magical/TankBuster/Lethal | ShirkOtherTank/rampart/bloodwhetting/sheltron... | provoke/nascent_flash(cotank)/sheltron/intervention(cotank)... | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p1_50401_1` | 19.2 | Magical/TankBuster/Lethal | intervention(cotank) | thrill/dark_mind | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p1_47786_1` | 46.7 | Magical/MultiHit/Lethal | shake_it_off/divine_veil/dark_missionary/heart_of_light... | - | temperance/neutral_sect/fey_illumination/holos | plenary/collective_unconscious/sacred_soil/kerachole | feint/mantra/riddle_of_earth/shade_shift | - | troubadour/tactician/shield_samba | magick_barrier/tempera_grassa |
| `p1_50722_1` | 63.5 | Magical/Raidwide/Lethal | - | shake_it_off/divine_veil/dark_missionary/heart_of_light... | plenary/collective_unconscious/sacred_soil/kerachole | temperance/neutral_sect/expedient/panhaima | - | feint | - | addle/manaward/radiant_aegis |
| `p1_49739_1` | 66.7 | Magical/TankBuster/Lethal | vengeance/bloodwhetting/sentinel/sheltron... | nascent_flash(cotank)/sheltron/intervention(cotank)/blackest_night(cotank)... | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p1_50179_2` | 98.1 | Magical/TankBuster/Lethal | provoke/nascent_flash(cotank)/sheltron/intervention(cotank)... | ShirkOtherTank/rampart/bloodwhetting/sheltron... | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p1_50401_2` | 101.4 | Magical/TankBuster/Lethal | thrill/dark_mind | intervention(cotank) | - | - | - | - | - | - |
| `p1_50722_2` | 133.3 | Magical/Raidwide/Lethal | reprisal | - | plenary/collective_unconscious/sacred_soil/kerachole | liturgy/macrocosmos/seraph/philosophia | - | riddle_of_earth/shade_shift | dismantle/natures_minne/curing_waltz/improvisation | - |
| `p1_49739_2` | 136.5 | Magical/TankBuster/Lethal | rampart/bloodwhetting/sheltron/blackest_night... | nascent_flash(cotank)/sheltron/intervention(cotank)/blackest_night(cotank)... | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |

### `p2` (anchor=216.2s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p2_49740_1` | 221.2 | Physical/TankBuster/Lethal | vengeance/thrill/bloodwhetting/sentinel... | vengeance/thrill/nascent_flash(cotank)/sentinel... | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | feint | - | - | - |
| `p2_47804_1` | 236.4 | Magical/Raidwide/Lethal | shake_it_off/divine_veil/dark_missionary/heart_of_light... | - | temperance/neutral_sect/fey_illumination/holos | plenary/collective_unconscious/sacred_soil/kerachole | mantra/riddle_of_earth/shade_shift | feint | troubadour/tactician/shield_samba | addle/magick_barrier/tempera_grassa |
| `p2_47809_1` | 250.3 | Magical/TankBuster/High | rampart/bloodwhetting/sheltron/blackest_night... | nascent_flash(cotank)/sheltron/intervention(cotank)/blackest_night(cotank)... | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p2_47810_4` | 281.3 | Magical/TankBuster/High | bloodwhetting/sheltron/intervention(cotank)/blackest_night... | sheltron | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p2_47810_7` | 313.4 | Magical/TankBuster/High | bloodwhetting/sheltron/blackest_night/heart_of_corundum | nascent_flash(cotank)/sheltron/intervention(cotank)/blackest_night(cotank)... | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p2_47805_1` | 342.7 | Magical/Raidwide/Lethal | - | shake_it_off/divine_veil/dark_missionary/heart_of_light... | plenary/collective_unconscious/sacred_soil/kerachole | temperance/neutral_sect/expedient/panhaima | feint | - | troubadour/tactician/shield_samba | addle/manaward/radiant_aegis |
| `p2_47823_1` | 371.3 | Magical/TankBuster/Lethal | rampart/bloodwhetting/sheltron/intervention(cotank)... | rampart/nascent_flash(cotank)/sheltron/intervention(cotank)... | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p2_49740_2` | 378.4 | Physical/TankBuster/Lethal | vengeance/thrill/sentinel/bulwark... | vengeance/thrill/sentinel/bulwark... | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | feint | - | - |

### `p4` (anchor=428.7s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p4_47858_1` | 451.1 | Magical/Raidwide/High | - | reprisal | plenary/collective_unconscious/sacred_soil/kerachole | - | - | - | - | - |
| `p4_47884_1` | 479.6 | Magical/TankBuster/Lethal | rampart/bloodwhetting/sheltron/intervention(cotank)... | rampart/nascent_flash(cotank)/sheltron/intervention(cotank)... | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p4_47861_1` | 498.3 | Magical/TankBuster/Lethal | thrill/dark_mind | thrill/dark_mind | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p4_47864_1` | 519.5 | Magical/MultiHit/Lethal | shake_it_off/divine_veil/dark_missionary/heart_of_light... | - | temperance/neutral_sect/fey_illumination/holos | plenary/collective_unconscious/sacred_soil/kerachole | feint/mantra/riddle_of_earth/shade_shift | - | troubadour/tactician/shield_samba/dismantle... | addle/magick_barrier/tempera_grassa |
| `p4_47884_3` | 538.2 | Magical/TankBuster/Lethal | vengeance/bloodwhetting/sentinel/sheltron... | vengeance/nascent_flash(cotank)/sentinel/sheltron... | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p4_47850_1` | 579.3 | Magical/Raidwide/Lethal | - | shake_it_off/divine_veil/dark_missionary/heart_of_light... | plenary/collective_unconscious/sacred_soil/kerachole | temperance/neutral_sect/expedient/panhaima | - | - | - | manaward/radiant_aegis |
| `p4_47884_7` | 596.9 | Magical/TankBuster/Lethal | rampart/bloodwhetting/sheltron/blackest_night... | rampart/sheltron | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p4_47868_2` | 622.2 | Magical/MultiHit/Lethal | shake_it_off/divine_veil/dark_missionary/heart_of_light... | - | liturgy/macrocosmos/seraph/philosophia | plenary/collective_unconscious/sacred_soil/kerachole | - | feint | troubadour/tactician/shield_samba | addle |
| `p4_47884_9` | 638.2 | Magical/TankBuster/Lethal | bloodwhetting/sheltron/intervention(cotank)/blackest_night... | nascent_flash(cotank)/sheltron/intervention(cotank)/blackest_night(cotank)... | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p4_47868_4` | 661.5 | Magical/MultiHit/Lethal | - | reprisal/passage_of_arms | plenary/collective_unconscious/sacred_soil/kerachole | - | - | riddle_of_earth/shade_shift | dismantle/natures_minne/curing_waltz/improvisation | magick_barrier/tempera_grassa |
| `p4_47868_5` | 692.0 | Magical/TankBuster/Lethal | rampart/bloodwhetting/sheltron/blackest_night... | rampart/sheltron | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p4_47875_1` | 706.5 | Magical/Raidwide/Lethal | reprisal | - | - | - | - | - | - | - |
| `p4_47856_3` | 709.2 | Magical/Raidwide/Lethal | - | shake_it_off/divine_veil/dark_missionary/heart_of_light | - | - | - | - | - | manaward/radiant_aegis |

### `p5` (anchor=730.1s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p5_47892_1` | 749.1 | Magical/Raidwide/Lethal | - | reprisal | - | plenary/collective_unconscious/sacred_soil/kerachole | feint | - | - | - |
| `p5_47904_1` | 754.2 | Magical/Raidwide/Lethal | - | - | plenary/collective_unconscious/sacred_soil/kerachole | - | - | - | - | - |
| `p5_47892_2` | 764.1 | Magical/Raidwide/Lethal | - | - | temperance/neutral_sect/fey_illumination/holos | - | - | - | - | - |
| `p5_47905_1` | 769.2 | Magical/Raidwide/Lethal | reprisal | - | - | temperance/neutral_sect/expedient/panhaima | - | - | - | - |
| `p5_47892_3` | 779.1 | Magical/Raidwide/Lethal | - | - | - | - | - | - | - | addle |
| `p5_49738_1` | 818.3 | Magical/Raidwide/Lethal | shake_it_off/divine_veil/dark_missionary/heart_of_light... | reprisal | plenary/collective_unconscious/sacred_soil/kerachole | - | mantra/riddle_of_earth/shade_shift | feint | troubadour/tactician/shield_samba/dismantle... | magick_barrier/tempera_grassa |
| `p5_49738_2` | 857.1 | Magical/Raidwide/Lethal | reprisal | shake_it_off/divine_veil/dark_missionary/heart_of_light | - | plenary/collective_unconscious/sacred_soil/kerachole | - | - | - | manaward/radiant_aegis |

### `p6` (anchor=891.2s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p6_50771_1` | 901.2 | Magical/TankBuster/Lethal | rampart/bloodwhetting/sheltron/intervention(cotank)... | rampart/nascent_flash(cotank)/sheltron/intervention(cotank)... | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p6_47954_1` | 926.8 | Magical/TankBuster/Lethal | sheltron | bloodwhetting/sheltron/blackest_night/heart_of_corundum | - | - | - | - | - | - |
| `p6_47955_1` | 930.0 | Magical/TankBuster/Lethal | ShirkOtherTank/thrill/nascent_flash(cotank)/intervention(cotank)... | provoke/thrill/dark_mind | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p6_50771_2` | 938.1 | Magical/TankBuster/Lethal | vengeance/sentinel/shadow_wall/nebula | vengeance/sentinel/shadow_wall/nebula | - | - | - | - | - | - |
| `p6_47939_1` | 956.8 | Magical/TankBuster/High | bloodwhetting/sheltron/blackest_night/heart_of_corundum | nascent_flash(cotank)/sheltron/intervention(cotank)/blackest_night(cotank)... | - | - | - | - | - | - |
| `p6_47937_2` | 978.3 | Magical/MultiHit/High | - | reprisal | plenary/collective_unconscious/sacred_soil/kerachole | - | feint | - | - | - |
| `p6_50771_3` | 983.1 | Magical/TankBuster/Lethal | bloodwhetting/sheltron/intervention(cotank)/blackest_night... | nascent_flash(cotank)/sheltron/intervention(cotank)/blackest_night(cotank)... | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p6_47955_2` | 1022.1 | Magical/TankBuster/Lethal | provoke/rampart/bloodwhetting/sheltron... | ShirkOtherTank/rampart/nascent_flash(cotank)/sheltron... | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p6_50771_5` | 1031.7 | Magical/TankBuster/Lethal | thrill/dark_mind | thrill/dark_mind | - | - | - | - | - | - |
| `p6_47925_1` | 1047.7 | Magical/Raidwide/Lethal | reprisal/shake_it_off/divine_veil/dark_missionary... | - | temperance/neutral_sect/fey_illumination/holos | - | mantra/riddle_of_earth/shade_shift | - | - | manaward/radiant_aegis |
| `p6_47929_1` | 1052.9 | Magical/Raidwide/Lethal | - | shake_it_off/divine_veil/dark_missionary/heart_of_light | liturgy/macrocosmos/seraph/philosophia | - | - | - | - | - |
| `p6_47926_1` | 1055.9 | Magical/Raidwide/Lethal | - | - | - | - | - | feint | troubadour/tactician/shield_samba | - |
| `p6_47929_2` | 1061.0 | Magical/Raidwide/Lethal | - | - | - | temperance/neutral_sect/expedient/panhaima | - | - | - | addle |
| `p6_47926_2` | 1064.1 | Magical/Raidwide/Lethal | - | reprisal | - | - | - | - | dismantle/natures_minne/curing_waltz/improvisation | magick_barrier/tempera_grassa |
| `p6_47929_3` | 1069.2 | Magical/Raidwide/Lethal | - | - | plenary/collective_unconscious/sacred_soil/kerachole | - | - | - | - | - |
| `p6_47926_3` | 1072.2 | Magical/Raidwide/Lethal | - | - | - | plenary/collective_unconscious/sacred_soil/kerachole | - | - | - | - |
| `p6_47929_4` | 1077.3 | Magical/Raidwide/Lethal | - | - | - | liturgy/macrocosmos/seraphism/philosophia | - | - | - | - |
