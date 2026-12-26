# DSR (幻想龙诗绝境战 · Dragonsong's Reprise) 八位置时间轴主计划

- **Encounter**: `dsr` (`territoryId=968`, `contentId=788`, `encounter=1076`, `encounterHash=cb1838d85b3fac98`, `lengthMs=1267520`, 10 phases: `p1-door -> p1 -> p2 -> p3 -> p4 -> p4-end -> p5 -> p5-end -> p6 -> p7`)
- **等级同步说明**: 游戏内为 **Lv90 同步**，L5 离线模拟器以 **Lv100** 运行。高于 Lv90 的技能已在 `.Note(...)` 与第 5 节明确标注。
- **关键保留**: 全 21 职业 `scripts/dsr/P01_P1.cs` 均逐字保留圣杖 `p1_25308_1` (`Faith Unmoving` / 坚定信仰) 空间防击退逻辑（`GetDistantCastRemainingMs(12602, 25308, 4f)`，不加 `ForPositions`），各职业原上限（`drk=1500`、`pld/blm=3000`、`sch=3500`、其余 `2500`）不变；`ai.ast` 保留 `DisableAutoHealAndStar`，`ai.sch` 保留 `mut.heal.off`；`p1-door_25308_2` 与 `p1-door_25296_1/2` 保持不监听，确保 `DsrSanctityTests` 100% 通过。
- **证据来源**:
  - FFLogs v2 本地缓存统计: `artifacts/pos-evidence/dsr.evidence.md` (**n=9**)
  - 主流攻略交叉核对: ConsoleGamesWiki, Icy Veins, The Balance, Tuufless, MateriaRaiding, NGA 幻想龙诗绝境战攻略

## 1. 伤害属性、不可选中窗口与防击退

- **物理事件 (Physical)**：`Ascalon's Might`、`Holy Shield Bash`、`Holy Bladedance`、`Sacred Sever`、`Faith Unmoving`、`Dark High/Spineshatter/Elusive Jump`、`Mirage Dive`、`Trinity #3 (28065)`、`Touchdown`。
- **魔法事件 (Magical)**：`Holiest of Holy`、`Heavensblaze`、`Hyperdimensional Slash`、`Heavensflame`、`Skyward Leap`、`the Dragon's Rage`、`Ancient Quaga`、`Ultimate End`、`Final Chorus`、`Eye of the Tyrant`、`Soul Tether`、`Resentment`、`Flare Nova/Star`、`Shockwave`、`Brightwing`、`Pure of Heart`、`Spiral Pierce`、`Akh Afah`、`Akh Morn`、`Hallowed Plume`、`Staggering Breath`、`Cauterize`、`Alternative End`、`Trinity #1/#2 (28063/28064)`、`Akh Morn's Edge`、`Gigaflare's Edge`。
- **不可选中窗口规避**：`p1`（`33.8–64.9s`, `101.9–152.5s`）、`p3`（`64.6–84.3s`）、`p4`（`0–0.45s`）、`p5`（`31.9–55.0s`, `92.2–136.8s`）、`p6`（`132.5–133.7s`, `139.9–147.0s`, `159.0–213.3s`）期间绝不放置需要目标的 `reprisal`/`feint`/`addle`/`dismantle`。
- **防击退 (`util.anti_kb`)**：`p1-door_25308_1`（门神坚定信仰，FFLogs 100%）全员监听；`p1_25308_1`（圣杖坚定信仰）逐字保留各职业原有空间防击退回调（间距 232.6s >> 120s CD）。
- **无敌说明**：全脚本严禁调用 `UseCommand("mit.self.{hallowed_ground,holmgang,superbolide,living_dead}")`，仅在 `.Note(...)` 注明可选无敌。

## 2. 换T规划表（全部受 `tank_swap` 选项控制，仅在 `P01_P1.cs` 声明一次）

| 阶段 | 事件 | 机制 | 类型 | 挑衅 | 退避 | Lead (P/S ms) | shirkOptional | FFLogs 换T率 / 中位偏移 |
|---|---|---|---|---|---|---|---:|---|
| `p1` | `p1_25541_2` | 天踵 -> 阿斯卡隆之威 #2 (Heavenly Heel -> Ascalon's Might #2) | `full-swap` | **ST** | **MT** | 1500/500 | `False` | 33%/33%/33% / P=1692ms, S=5789ms |
| `p5` | `p5_25541_1` | 天踵 #1 -> 阿斯卡隆之威 #1 (P5 Heavenly Heel #1 -> Ascalon's Might #1) | `full-swap` | **MT** | **ST** | 1500/500 | `False` | 0%/0%/0% (guide-verified) / P=-, S=- |
| `p5` | `p5_25541_2` | 天踵 #2 -> 阿斯卡隆之威 #2 (P5 Heavenly Heel #2 -> Ascalon's Might #2) | `full-swap` | **ST** | **MT** | 1500/500 | `False` | 0%/0%/0% (guide-verified) / P=-, S=- |
| `p7` | `p7_28063_2` | 三剑一体 #1b (Trinity Swap #1) | `provoke-only` | **ST** | **MT** | 2500/- | `True` | 67%/33%/22% / P=3482ms, S=- |
| `p7` | `p7_28063_4` | 三剑一体 #2b (Trinity Swap #2) | `provoke-only` | **MT** | **ST** | 2500/- | `True` | 100%/0%/0% / P=3178ms, S=- |
| `p7` | `p7_28063_6` | 三剑一体 #3b (Trinity Swap #3) | `provoke-only` | **ST** | **MT** | 2500/- | `True` | 89%/0%/0% / P=3600ms, S=- |
| `p7` | `p7_28063_8` | 三剑一体 #4b (Trinity Swap #4) | `provoke-only` | **MT** | **ST** | 2500/- | `True` | 67%/11%/11% / P=2744ms, S=- |
| `p7` | `p7_28063_10` | 三剑一体 #5b (Trinity Swap #5) | `provoke-only` | **ST** | **MT** | 2500/- | `True` | 89%/0%/0% / P=4394ms, S=- |
| `p7` | `p7_28063_12` | 三剑一体 #6b (Trinity Swap #6) | `provoke-only` | **MT** | **ST** | 2500/- | `True` | 100%/0%/0% / P=3561ms, S=- |
| `p7` | `p7_28063_14` | 三剑一体 #7b (Trinity Swap #7) | `provoke-only` | **ST** | **MT** | 2500/- | `True` | 44%/0%/0% / P=4363ms, S=- |
| `p7` | `p7_28063_16` | 三剑一体 #8b (Trinity Swap #8, skippable) | `provoke-only` | **MT** | **ST** | 2500/- | `True` | 17%/0%/0% / P=-, S=- |

> - `p1_25541_1` 开场顺劈死刑为可选换T（默认 MT 吃 + ST 支援），标准换T在天踵 `p1_25543_1` 后、阿斯卡隆之威 `p1_25541_2` 前完成。
> - `p2_26396_1` (Soul Tether) 与 `p6_27965_1` (Staggering Breath) 为双T各接一边/双目标，无强制挑衅换T。
> - `p7` 三剑一体每组间隔 4s 交替光/暗易伤，退避 CD(120s) 不足以每组使用，故采用 `provoke-only` (`shirkOptional=true`)，单T挑衅间距 46.7s–58.8s >> 30s CD。

## 3. 核心错峰团减总表（零重叠）

| 技能 | CD | 位次 | 绑定事件 |
|---|---:|---|---|
| 雪仇 `reprisal` | 60s | **MT** | `p1-door_25300_1`, `p1-door_25300_3`, `p1_25542_1`, `p1_26377_1`, `p5_25316_1`, `p6_27970_1`, `p6_27970_2`, `p7_28058_1`, `p7_28058_2` |
| 雪仇 `reprisal` | 60s | **ST** | `p1-door_25300_2`, `p1_25534_1`, `p2_26388_2`, `p3_26810_1`, `p5_25542_1`, `p7_28115_1` |
| 坦克 90s 团减 | 90s | **MT** | `p1-door_25300_2`, `p1_25565_1`, `p1_25534_1`, `p3_26813_1`, `p5_25542_2`, `p6_27972_2`, `p6_29752_1`, `p7_28058_2` |
| 坦克 90s 团减 | 90s | **ST** | `p1-door_25310_1`, `p1_25551_1`, `p1_26377_1`, `p3_26810_1`, `p5_25316_1`, `p6_27972_1`, `p6_27967_1`, `p7_28114_1` |
| 牵制 `feint` | 90s | **D1** | `p1_25541_1`, `p2_26382_1`, `p3_26820_1`, `p5_25543_1`, `p7_28065_1` |
| 牵制 `feint` | 90s | **D2** | `p1_25543_1`, `p2_26383_2`, `p3_26820_2`, `p5_25541_1`, `p7_28065_9` |
| 远敏 90s 团减 | 90s | **D3** | `p1-door_25309_1`, `p1_25565_1`, `p2_26388_2`, `p5_25542_1`, `p6_27970_1`, `p6_27967_1`, `p7_28114_1`, `p7_29453_3` |
| 昏乱 `addle` | 90s | **D4** | `p1-door_25302_1`, `p1_25542_1`, `p1_26377_1`, `p3_26810_1`, `p5_25542_1`, `p6_27972_1`, `p7_28058_1`, `p7_29453_3` |

## 4. 逐阶段八位置矩阵（与 C# 脚本严格同源）

### `p1-door` (anchor=0.0s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p1-door_25300_1` | 9.4 | Magical/Raidwide/High | reprisal | - | - | sacred_soil/kerachole | - | - | - | - |
| `p1-door_25309_1` | 27.6 | Magical/MultiHit/High | - | - | sacred_soil/kerachole | - | - | - | troubadour/tactician/shield_samba | - |
| `p1-door_25302_1` | 43.0 | Magical/MultiHit/High | - | - | - | - | - | - | curing_waltz | addle |
| `p1-door_25308_1` | 59.1 | Physical/Knockback/Medium | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb |
| `p1-door_25300_2` | 60.1 | Magical/Raidwide/High | shake_it_off/divine_veil/dark_missionary/heart_of_light | reprisal | - | sacred_soil/kerachole | - | - | - | - |
| `p1-door_25310_1` | 87.2 | Magical/Raidwide/High | - | shake_it_off/divine_veil/dark_missionary/heart_of_light | plenary/collective_unconscious | - | mantra | - | - | - |
| `p1-door_25300_3` | 101.6 | Magical/Raidwide/High | reprisal | - | - | sacred_soil/kerachole | - | - | - | - |

### `p1` (anchor=146.5s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p1_25541_1` | 161.9 | Physical/TankBuster/High | rampart/bloodwhetting/sheltron/blackest_night... | nascent_flash(cotank)/intervention(cotank)/blackest_night(cotank)/heart_of_corundum(cotank) | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | feint | - | - | - |
| `p1_25565_1` | 206.0 | Magical/MultiHit/Lethal | shake_it_off/divine_veil/dark_missionary/heart_of_light | - | temperance/neutral_sect/fey_illumination/panhaima | sacred_soil/kerachole | mantra/shade_shift | riddle_of_earth | troubadour/tactician/shield_samba | - |
| `p1_25551_1` | 206.4 | Magical/Raidwide/Lethal | - | shake_it_off/divine_veil/dark_missionary/heart_of_light | - | plenary/collective_unconscious/seraph/holos | - | - | - | magick_barrier/tempera_grassa/manaward |
| `p1_25299_1` | 209.7 | Physical/TankBuster/High | vengeance/sentinel/shadow_wall/nebula... | vengeance/sentinel/shadow_wall/nebula... | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p1_25542_1` | 217.5 | Magical/Raidwide/Lethal | reprisal | - | liturgy/macrocosmos | - | - | - | dismantle/curing_waltz | addle/radiant_aegis |
| `p1_25543_1` | 227.7 | Physical/TankBuster/Lethal | bloodwhetting/sheltron/blackest_night/heart_of_corundum... | nascent_flash(cotank)/intervention(cotank)/blackest_night(cotank)/heart_of_corundum(cotank) | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | feint | - | - |
| `p1_25541_2` | 230.8 | Physical/TankBuster/High | ShirkOtherTank | provoke/rampart/sheltron/blackest_night... | - | - | - | - | - | - |
| `p1_25571_1` | 258.9 | Physical/MultiHit/High | - | - | sacred_soil/kerachole | expedient | - | - | natures_minne | - |
| `p1_25553_1` | 259.1 | Magical/TankBuster/Low | bloodwhetting/sheltron/blackest_night/heart_of_corundum | - | - | - | - | - | - | - |
| `p1_25554_1` | 259.1 | Magical/TankBuster/Low | - | bloodwhetting/sheltron/blackest_night/heart_of_corundum | - | - | - | - | - | - |
| `p1_25308_1` | 291.7 | Physical/Knockback/Medium | anti_kb(spatial) | anti_kb(spatial) | anti_kb(spatial) | anti_kb(spatial) | anti_kb(spatial) | anti_kb(spatial) | anti_kb(spatial) | anti_kb(spatial) |
| `p1_25534_1` | 312.6 | Magical/Raidwide/Lethal | shake_it_off/divine_veil/dark_missionary/heart_of_light | reprisal | - | sacred_soil/kerachole | mantra | arcane_crest | improvisation | - |
| `p1_26377_1` | 332.0 | Magical/Raidwide/Lethal | reprisal | shake_it_off/divine_veil/dark_missionary/heart_of_light... | seraph/holos | temperance/neutral_sect/fey_illumination/panhaima | tengentsu | - | - | addle/tempera_coat |

### `p2` (anchor=345.2s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p2_26382_1` | 360.0 | Physical/TankBuster/Medium | bloodwhetting/sheltron/blackest_night/heart_of_corundum | - | - | - | feint | - | - | - |
| `p2_26388_1` | 360.2 | Magical/Raidwide/Lethal | - | - | plenary/collective_unconscious/sacred_soil/kerachole | - | - | - | dismantle/curing_waltz | - |
| `p2_26383_2` | 370.0 | Physical/TankBuster/Medium | - | - | - | - | - | feint | - | - |
| `p2_26388_2` | 381.7 | Magical/Raidwide/Lethal | - | reprisal | - | sacred_soil/kerachole | riddle_of_earth | shade_shift | troubadour/tactician/shield_samba | magick_barrier |
| `p2_26396_1` | 413.9 | Magical/TankBuster/Lethal | vengeance/sentinel/shadow_wall/nebula... | vengeance/sentinel/shadow_wall/nebula... | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |

### `p3` (anchor=461.8s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p3_26810_1` | 466.0 | Magical/Raidwide/High | - | reprisal/shake_it_off/divine_veil/dark_missionary... | liturgy/macrocosmos | sacred_soil/kerachole | - | - | - | addle |
| `p3_26817_1` | 482.3 | Magical/MultiHit/High | - | - | - | - | mantra | - | natures_minne/curing_waltz | - |
| `p3_26815_1` | 488.3 | Magical/MultiHit/High | - | - | - | - | - | arcane_crest | - | manaward/radiant_aegis |
| `p3_26820_1` | 501.2 | Physical/TankBuster/High | rampart/bloodwhetting/sheltron/blackest_night... | nascent_flash(cotank)/intervention(cotank)/blackest_night(cotank)/heart_of_corundum(cotank) | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | feint | - | - | - |
| `p3_26820_2` | 506.4 | Physical/TankBuster/High | - | - | - | - | - | feint | - | - |
| `p3_26820_3` | 511.5 | Physical/TankBuster/High | intervention(cotank)/blackest_night(cotank) | rampart/sheltron/blackest_night/bulwark... | - | - | - | - | - | - |
| `p3_26813_1` | 520.4 | Magical/Raidwide/Low | shake_it_off/divine_veil/dark_missionary/heart_of_light | - | - | - | - | - | - | - |

### `p4` (anchor=546.1s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p4_25368_1` | 558.4 | Magical/MultiHit/High | - | - | temperance/neutral_sect/fey_illumination/panhaima | sacred_soil/kerachole | - | - | - | - |
| `p4_25369_1` | 562.0 | Magical/TankBuster/High | bloodwhetting/sheltron/blackest_night/heart_of_corundum | bloodwhetting/sheltron/blackest_night/heart_of_corundum | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p4_25369_3` | 572.1 | Magical/TankBuster/High | - | - | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | - | - | - | - | - |

### `p5` (anchor=611.1s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p5_25316_1` | 617.7 | Magical/Raidwide/Lethal | reprisal/passage_of_arms | shake_it_off/divine_veil/dark_missionary/heart_of_light | plenary/collective_unconscious | sacred_soil/kerachole | mantra | - | dismantle/improvisation | - |
| `p5_27530_1` | 651.8 | Magical/TankBuster/Lethal | bloodwhetting/sheltron/blackest_night/heart_of_corundum... | bloodwhetting/sheltron/blackest_night/heart_of_corundum... | - | - | - | - | - | - |
| `p5_25542_1` | 672.2 | Magical/Raidwide/Lethal | - | reprisal | sacred_soil/kerachole | seraph/holos | tengentsu | - | troubadour/tactician/shield_samba | addle/magick_barrier/tempera_grassa |
| `p5_25543_1` | 682.6 | Physical/TankBuster/Lethal | nascent_flash(cotank)/intervention(cotank)/blackest_night(cotank)/heart_of_corundum(cotank) | vengeance/sentinel/shadow_wall/nebula... | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | feint | - | - | - |
| `p5_25541_1` | 685.8 | Physical/TankBuster/Lethal | provoke/vengeance/sentinel/shadow_wall... | ShirkOtherTank | - | - | - | feint | - | - |
| `p5_25542_2` | 756.0 | Magical/Raidwide/Lethal | shake_it_off/divine_veil/dark_missionary/heart_of_light | - | temperance/neutral_sect/fey_illumination/panhaima | sacred_soil/kerachole | - | arcane_crest | curing_waltz | - |
| `p5_25543_2` | 762.2 | Physical/TankBuster/High | rampart/bloodwhetting/sheltron/blackest_night... | nascent_flash(cotank)/intervention(cotank)/blackest_night(cotank)/heart_of_corundum(cotank) | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p5_25541_2` | 769.3 | Physical/TankBuster/High | ShirkOtherTank | provoke/rampart/sheltron/blackest_night | - | - | - | - | - | - |

### `p6` (anchor=803.4s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p6_27952_1` | 817.6 | Magical/TankBuster/Low | bloodwhetting/sheltron/blackest_night/heart_of_corundum | - | - | - | - | - | - | - |
| `p6_27970_1` | 829.0 | Magical/Raidwide/Lethal | reprisal | - | liturgy/macrocosmos/sacred_soil/kerachole | - | mantra | - | troubadour/tactician/shield_samba | - |
| `p6_27972_1` | 829.0 | Magical/Raidwide/Lethal | - | shake_it_off/divine_veil/dark_missionary/heart_of_light | - | plenary/collective_unconscious/fey_illumination/panhaima | - | - | - | addle/manaward/radiant_aegis |
| `p6_27945_1` | 842.9 | Magical/TankBuster/Low | bloodwhetting/sheltron/blackest_night/heart_of_corundum | bloodwhetting/sheltron/blackest_night/heart_of_corundum | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p6_27974_1` | 868.0 | Magical/Raidwide/High | - | - | sacred_soil/kerachole | - | shade_shift | riddle_of_earth | curing_waltz | - |
| `p6_27965_1` | 870.6 | Magical/TankBuster/Lethal | vengeance/sentinel/shadow_wall/nebula... | vengeance/sentinel/shadow_wall/nebula... | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p6_27970_2` | 898.2 | Magical/Raidwide/Lethal | reprisal | - | plenary/collective_unconscious/sacred_soil/kerachole | - | - | - | dismantle | - |
| `p6_27972_2` | 898.2 | Magical/Raidwide/Lethal | shake_it_off/divine_veil/dark_missionary/heart_of_light | - | - | seraph/holos | tengentsu | - | natures_minne | - |
| `p6_27945_2` | 911.3 | Magical/TankBuster/Lethal | rampart/bloodwhetting/sheltron/blackest_night... | rampart/bloodwhetting/sheltron/blackest_night... | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p6_27966_1` | 943.3 | Magical/Raidwide/High | - | - | - | - | - | - | improvisation | magick_barrier/tempera_grassa |
| `p6_27967_1` | 943.3 | Magical/Raidwide/Lethal | - | shake_it_off/divine_veil/dark_missionary/heart_of_light | sacred_soil/kerachole | temperance/neutral_sect | - | - | troubadour/tactician/shield_samba | - |
| `p6_26810_1` | 970.6 | Magical/Raidwide/High | - | - | plenary/collective_unconscious | sacred_soil/kerachole | mantra | - | - | - |
| `p6_29156_1` | 987.6 | Magical/Raidwide/High | - | - | - | - | - | arcane_crest | - | - |
| `p6_29752_1` | 1003.3 | Magical/Raidwide/Lethal | shake_it_off/divine_veil/dark_missionary/heart_of_light | passage_of_arms | sacred_soil/kerachole | expedient | - | - | - | - |

### `p7` (anchor=1016.7s)

| 事件 | 命中(s) | 属性/类型/危 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---:|---|---|---|---|---|---|---|---|---|
| `p7_28063_1` | 1031.9 | Magical/TankBuster/High | rampart/sheltron/blackest_night/dark_mind | intervention(cotank)/blackest_night(cotank) | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p7_28065_1` | 1031.9 | Physical/TankBuster/Medium | - | - | - | - | feint | - | - | - |
| `p7_28063_2` | 1035.9 | Magical/TankBuster/High | - | provoke | - | - | - | - | - | - |
| `p7_29453_1` | 1044.6 | Magical/Raidwide/High | - | - | sacred_soil/kerachole | - | - | - | curing_waltz | - |
| `p7_28055_1` | 1046.7 | Magical/TankBuster/High | nascent_flash(cotank)/intervention(cotank)/blackest_night(cotank)/heart_of_corundum(cotank) | vengeance/sentinel/shadow_wall/nebula... | - | - | - | - | - | - |
| `p7_28063_4` | 1060.4 | Magical/TankBuster/High | provoke | - | - | - | - | - | - | - |
| `p7_28058_1` | 1071.3 | Magical/Raidwide/Lethal | reprisal | - | liturgy/macrocosmos | - | mantra | - | dismantle | addle |
| `p7_28114_1` | 1075.3 | Magical/Raidwide/Lethal | - | shake_it_off/divine_veil/dark_missionary/heart_of_light | - | temperance/neutral_sect/fey_illumination/panhaima | shade_shift | riddle_of_earth | troubadour/tactician/shield_samba | - |
| `p7_28115_1` | 1079.3 | Magical/Raidwide/Lethal | passage_of_arms | reprisal | seraph/holos | sacred_soil/kerachole | - | - | - | manaward/radiant_aegis |
| `p7_28063_5` | 1089.6 | Magical/TankBuster/High | bloodwhetting/sheltron/blackest_night/heart_of_corundum | - | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p7_28063_6` | 1093.6 | Magical/TankBuster/High | - | provoke | - | - | - | - | - | - |
| `p7_28063_7` | 1110.8 | Magical/TankBuster/High | - | dark_mind/blackest_night/sheltron | - | - | - | - | - | - |
| `p7_28063_8` | 1114.8 | Magical/TankBuster/High | provoke | - | - | - | - | - | - | - |
| `p7_29453_2` | 1123.5 | Magical/Raidwide/Low | - | - | sacred_soil/kerachole/plenary/collective_unconscious | - | - | - | natures_minne/curing_waltz | - |
| `p7_28055_2` | 1125.7 | Magical/TankBuster/High | rampart/bloodwhetting/sheltron/blackest_night... | nascent_flash(cotank)/intervention(cotank)/blackest_night(cotank)/heart_of_corundum(cotank) | - | - | - | - | - | - |
| `p7_28063_9` | 1136.3 | Magical/TankBuster/High | - | - | aquaveil(mt)/exaltation(mt)/protraction(mt)/krasis(mt) | aquaveil(st)/exaltation(st)/protraction(st)/krasis(st) | - | - | - | - |
| `p7_28065_9` | 1136.3 | Physical/TankBuster/High | bulwark/camouflage | - | - | - | - | feint | - | - |
| `p7_28063_10` | 1140.4 | Magical/TankBuster/High | - | provoke | - | - | - | - | - | - |
| `p7_28058_2` | 1151.3 | Magical/Raidwide/Lethal | reprisal/shake_it_off/divine_veil/dark_missionary... | - | - | plenary/collective_unconscious/sacred_soil/kerachole | tengentsu | - | - | magick_barrier/tempera_grassa |
| `p7_28114_2` | 1155.3 | Magical/Raidwide/High | - | - | - | - | - | arcane_crest | improvisation | - |
| `p7_28115_2` | 1159.3 | Magical/Raidwide/High | - | - | - | seraphism/philosophia | - | - | - | - |
| `p7_28063_11` | 1169.6 | Magical/TankBuster/High | nascent_flash(cotank)/intervention(cotank)/blackest_night(cotank)/heart_of_corundum(cotank) | vengeance/sentinel/shadow_wall/nebula... | - | - | - | - | - | - |
| `p7_28063_12` | 1173.6 | Magical/TankBuster/High | provoke | - | - | - | - | - | - | - |
| `p7_28063_13` | 1190.8 | Magical/TankBuster/High | blackest_night/sheltron | - | benison(mt)/celestial_intersection(mt)/excogitation(mt)/taurochole(mt) | benison(st)/celestial_intersection(st)/excogitation(st)/taurochole(st) | - | - | - | - |
| `p7_28063_14` | 1194.8 | Magical/TankBuster/High | - | provoke | - | - | - | - | - | - |
| `p7_29453_3` | 1203.5 | Magical/Raidwide/Medium | - | - | sacred_soil/kerachole | temperance/neutral_sect/fey_illumination/panhaima | mantra | - | troubadour/tactician/shield_samba/dismantle | addle |
| `p7_28055_3` | 1205.7 | Magical/TankBuster/Lethal | nascent_flash(cotank)/intervention(cotank)/blackest_night(cotank)/heart_of_corundum(cotank) | rampart/bloodwhetting/sheltron/blackest_night... | - | - | - | - | - | - |
| `p7_28063_15` | 1217.3 | Magical/TankBuster/High | - | - | haima(mt) | haima(st) | - | - | - | - |
| `p7_28063_16` | 1221.4 | Magical/TankBuster/High | provoke | - | - | - | - | - | - | - |

## 5. Lv90 同步可用性提醒（L5 模拟器运行于 Lv100）

- **Lv100 专属技能（Lv90 同步不可用）**：`ai.sch` `mit.party.seraphism`（炽天附体）、`ai.sge` `mit.party.philosophia`（智慧之爱）。均已与 Lv90 可用减伤搭配，不作为致命 AOE 的唯一覆盖。
- **Lv92–Lv98 强化特性差异（技能本体可用，效果略弱于 Lv100）**：
  - 坦克大减（`vengeance`/`sentinel`/`shadow_wall`/`nebula`）在 Lv90 为 30% 基础版，无 Lv92 强化特性。
  - `reprisal`/`feint`/`addle` 在 Lv90 持续 **10s**（无 Lv98 的 15s 延长特性）。
  - `rampart` 在 Lv90 无 Lv94 受疗+15% 特性。
- **Lv90 正常可用**：`troubadour`/`tactician`/`shield_samba`（含 Lv88 15%）、`dismantle`、`magick_barrier`、`tempera_grassa`、`liturgy`、`macrocosmos`、`aquaveil`、`exaltation`、`protraction`、`krasis`、`panhaima`、`holos`、`expedient`、`oblation`、`heart_of_corundum`、`bloodwhetting`、`sheltron`、`tengentsu`、`arcane_crest`。
