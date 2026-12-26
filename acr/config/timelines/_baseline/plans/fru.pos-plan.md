# 光暗未来绝境战 (FRU) · 八位置 (MT..D4) 减伤与换T总计划

- **Encounter**: `ultimate/fru` (`territoryId=1238`, `encounterHash=508e4171ceb50a9f`)
- **Data Sources**:
  - FFLogs v2 (`n=9`): `artifacts/pos-evidence/fru.evidence.md`
  - EN Guides: The Balance / LPDU / Icy Veins / Tuufless / ConsoleGamesWiki / Materia Raiding
  - CN Guides: NGA / Huiji Wiki / 17173 光暗未来绝境战（绝伊甸）攻略
- **Scope**: 21 职业全覆盖（105 份脚本，共 `949` 条 Watch），保留全部既有爆发/停手窗口与职业专属逻辑（BLM 黑魔纹/瞬发/以太步/冰晶转火、AST 关闭自动地星与大宇宙、SCH 关闭自动治疗与深谋、DRK 黑盾 MP 守卫、NIN 结印保护）。

## 一、换T方案（全局选项 `tank_swap = on|off`，仅于 `P01_P1.cs` 声明）

| ID | Phase / Event | 机制 | 类型 | Provoker | Shirker | Anchor / Lead (P / S) | shirkOptional | FFLogs (P/S/Pair, P@Imp/S@Imp, Invuln) |
|---|---|---|---|---|---|---|---|---|
| `swap_p1_powder_mark_1` | `p1/p1_40168_1` | 连锁爆印铭刻 #1（粉印死刑换T） (Powder Mark Trail #1) | `buster-swap` | **ST** | **MT** | `Impact` `-3200ms` / `-500ms` | `false` | 67%/56%/56%, -3473.0/2347.0, Invuln=33% |
| `swap_p1_powder_mark_2` | `p1/p1_40168_2` | 连锁爆印铭刻 #2（二轮粉印换回） (Powder Mark Trail #2) | `buster-swap` | **MT** | **ST** | `Impact` `-3500ms` / `-1500ms` | `true` | 67%/11%/11%, -3778.5/-2038.0, Invuln=67% |
| `swap_p2_quadruple_slap` | `p2/p2_40192_1` | 四剑斩 #2（开场物理双段死刑换T） (Quadruple Slap #2) | `post-buster-swap` | **ST** | **MT** | `Impact` `-2000ms` / `-500ms` | `false` | 67%/56%/56%, 1003.0/3507.0, Invuln=100% |
| `swap_p5_fulgent_blade_1` | `p5/p5_40306_1` | 光尘之剑 #1（P5 开场接怪换T） (Fulgent Blade #1) | `phase-opener-swap` | **MT** | **ST** | `Impact` `-4500ms` / `-1500ms` | `true` | 89%/22%/22%, -8779.0/329.0 |
| `swap_p5_wings_1` | `p5/p5_40315_1` | 光与暗的孤翼 #1（双翼死刑换T） (Wings Dark and Light #1) | `buster-swap` | **ST** | **MT** | `Impact` `-2500ms` / `-500ms` | `true` | 56%/33%/0%, -2009.0/6707.0, Invuln=100% |
| `swap_p5_wings_2` | `p5/p5_40315_2` | 光与暗的孤翼 #2（二轮双翼换回） (Wings Dark and Light #2) | `buster-swap` | **MT** | **ST** | `Impact` `-2500ms` / `-500ms` | `true` | 44%/11%/11%, -3007.0/-1472.0, Invuln=89% |

> **无敌说明**：全 21 职业 **零** `UseCommand("mit.self.{hallowed_ground,holmgang,superbolide,living_dead}")`。P1 粉印、P2 四剑斩、P4 真夜舞蹈、P5 双翼死刑的可选无敌处理仅写于 `.Note()`，使用无敌时可将 `tank_swap` 设为 `off`。
>
> **CD 校验**：双T Provoke (30s) 与 Shirk (120s) 严格交替：`MT` 退避于 `p1_40168_1` → `p2_40192_1` (+152s) → `p5_40315_1` (+486s)；`ST` 退避于 `p1_40168_2` → `p5_40306_1` (+487s) → `p5_40315_2` (+164s)。

## 二、属性与不可选中窗口约束

- **Physical 事件**：`p2_40191_1/40192_1`（四剑斩）、`p3_40290_1`（黑色光环）、`p3_40289_1`（碎灵一击）、`p3_40182_1`（暗夜舞蹈）、`p4_40289_1/2`（碎灵一击）、`p4_40284_1/40285_1`（真夜舞蹈）、`p5_40306_1/2/3`（光尘之剑）、`p5_40315_1/2` & `p5_40314_1/2`（光与暗的孤翼·物理段）。
- **Magical 事件**：其余全部关键全屏与死刑。
- **不可选中窗口**：P1 `35.7–80.9s`、P2 `28.9–65.8s / 125.6–154.7s / 179.0–204.8s`、P4 `94.3–143.1s`。P4 CT 期间 `p4_40280_1`、`p4_40332_2` 严禁依赖 Boss 目标型 debuff（`reprisal`/`feint`/`addle`/`dismantle`），已全部改由双T 90s、奶妈团减、远敏 90s、赤魔/绘灵 120s 覆盖。
- **防击退**：全 21 职业在 `p4_40229_1` 绑定 `util.anti_kb`（可选用于时间结晶风击退）。

## 三、分阶段八位置减伤矩阵摘要

### Phase `p1`

| Event | 名称 | 属性/类型/危度 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---|---|---|---|---|---|---|---|---|---|
| `p1_40149_1` | 罪雷 | Magical/MultiHit/High | reprisal | - | collective_unconscious / sacred_soil / kerachole / plenary | sacred_soil / kerachole | - | - | - | - |
| `p1_40168_1` | 连锁爆印铭刻 | Magical/TankBuster/Lethal | ShirkOtherTank / dark_mind / rampart / oblation (+4) | provoke / dark_mind / rampart / oblation(cotank) (+5) | exaltation(mt) / celestial_intersection(mt) / excogitation(mt) / protraction(mt) (+5) | exaltation(st) / celestial_intersection(st) / excogitation(st) / protraction(st) (+5) | - | - | - | - |
| `p1_40169_1` | 爆印 | Magical/TankBuster/Lethal | shadow_wall / blackest_night / nebula / sentinel (+2) | shadow_wall / nebula / sentinel / sheltron (+1) | celestial_intersection(mt) / benison(mt) | celestial_intersection(st) / benison(st) | - | - | - | - |
| `p1_40170_1` | 光焰圆光 | Magical/Raidwide/Lethal | reprisal / dark_missionary / heart_of_light / divine_veil (+2) | - | collective_unconscious / neutral_sect / sacred_soil / fey_illumination (+5) | macrocosmos / sacred_soil / seraphism / kerachole (+2) | mantra / riddle_of_earth / shade_shift | riddle_of_earth / shade_shift | troubadour / shield_samba / tactician | addle / radiant_aegis |
| `p1_40142_1` | 罪雷 | Magical/TankBuster/High | blackest_night | thrill | celestial_intersection(mt) / benison(mt) | celestial_intersection(st) / benison(st) | - | - | - | - |
| `p1_40170_2` | 光焰圆光 | Magical/Raidwide/Lethal | - | reprisal / dark_missionary / heart_of_light / divine_veil (+2) | macrocosmos / sacred_soil / seraphism / kerachole (+2) | collective_unconscious / neutral_sect / sacred_soil / seraph (+4) | - | mantra | natures_minne / curing_waltz / improvisation / dismantle | manaward / tempera_grassa / magick_barrier / radiant_aegis |
| `p1_40168_2` | 连锁爆印铭刻 | Magical/TankBuster/Lethal | provoke / dark_mind / oblation / blackest_night (+3) | ShirkOtherTank / dark_mind / oblation(cotank) / blackest_night(cotank) (+3) | - | - | - | - | - | - |

### Phase `p2`

| Event | 名称 | 属性/类型/危度 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---|---|---|---|---|---|---|---|---|---|
| `p2_40191_1` | 四剑斩 | Physical/TankBuster/Lethal | shadow_wall / rampart / oblation / blackest_night (+8) | oblation(cotank) / heart_of_corundum(cotank) / aurora(cotank) / intervention(cotank) (+1) | exaltation(mt) / celestial_intersection(mt) / excogitation(mt) / protraction(mt) (+5) | exaltation(st) / celestial_intersection(st) / excogitation(st) / protraction(st) (+5) | feint | - | - | - |
| `p2_40192_1` | 四剑斩 | Physical/TankBuster/Lethal | ShirkOtherTank | provoke / shadow_wall / rampart / blackest_night(cotank) (+5) | - | - | - | - | - | - |
| `p2_40197_1` | 钻石星尘 | Magical/Raidwide/Lethal | reprisal / dark_missionary / heart_of_light / divine_veil (+1) | - | collective_unconscious / sacred_soil / kerachole / plenary | sacred_soil / kerachole | mantra | - | troubadour / shield_samba / tactician | addle / radiant_aegis |
| `p2_40211_1` | 神圣射线 | Magical/Raidwide/Lethal | - | reprisal / dark_missionary / heart_of_light / divine_veil (+1) | sacred_soil / kerachole | collective_unconscious / sacred_soil / kerachole / plenary | - | mantra | curing_waltz | - |
| `p2_40212_1` | 光之失控 | Magical/Raidwide/Lethal | reprisal / dark_missionary / heart_of_light / divine_veil (+2) | - | collective_unconscious / neutral_sect / sacred_soil / fey_illumination (+5) | neutral_sect / sacred_soil / seraph / kerachole (+2) | mantra / riddle_of_earth / shade_shift | riddle_of_earth / shade_shift | troubadour / natures_minne / shield_samba / improvisation (+2) | addle / manaward / tempera_grassa / magick_barrier (+1) |
| `p2_40218_1` | 光流侵蚀 | Magical/TankBuster/Medium | dark_mind / blackest_night | dark_mind | - | - | - | - | - | - |
| `p2_40333_1` | 绝对零度 | Magical/Raidwide/Lethal | - | reprisal / dark_missionary / heart_of_light / divine_veil (+2) | macrocosmos / sacred_soil / seraphism / kerachole (+2) | collective_unconscious / sacred_soil / kerachole / plenary | - | mantra | - | - |
| `p2_40226_1` | 融合光波 | Magical/Raidwide/Lethal | reprisal / dark_missionary / heart_of_light / divine_veil (+1) | - | collective_unconscious / sacred_soil / kerachole / plenary | macrocosmos / sacred_soil / seraphism / kerachole (+2) | mantra | - | troubadour / natures_minne / shield_samba / curing_waltz (+3) | radiant_aegis |

### Phase `p3`

| Event | 名称 | 属性/类型/危度 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---|---|---|---|---|---|---|---|---|---|
| `p3_40266_1` | 时间压缩·绝 | Magical/Raidwide/Lethal | - | reprisal / dark_missionary / heart_of_light / divine_veil (+1) | sacred_soil / kerachole | collective_unconscious / neutral_sect / sacred_soil / seraph (+4) | riddle_of_earth / shade_shift | mantra / riddle_of_earth / shade_shift | - | addle / manaward / tempera_grassa / magick_barrier |
| `p3_40276_1` | 黑暗爆炎 | Magical/TankBuster/Lethal | dark_mind | dark_mind | - | - | - | - | - | - |
| `p3_40277_3` | 黑暗神圣 | Magical/Raidwide/Lethal | reprisal | - | sacred_soil / kerachole | - | - | - | - | - |
| `p3_40282_1` | 脉冲星震波 | Magical/Raidwide/Lethal | passage_of_arms | - | collective_unconscious / neutral_sect / fey_illumination / expedient (+3) | sacred_soil / kerachole | - | - | - | radiant_aegis |
| `p3_40290_1` | 黑色光环 | Physical/TankBuster/Lethal | shadow_wall / rampart / oblation / blackest_night (+8) | rampart / oblation(cotank) / blackest_night(cotank) / heart_of_corundum(cotank) (+3) | exaltation(mt) / celestial_intersection(mt) / excogitation(mt) / protraction(mt) (+5) | exaltation(st) / celestial_intersection(st) / excogitation(st) / protraction(st) (+5) | feint | - | - | - |
| `p3_40289_1` | 碎灵一击 | Physical/TankBuster/Medium | - | thrill | - | - | - | - | - | - |
| `p3_40182_1` | 暗夜舞蹈 | Physical/TankBuster/Lethal | heart_of_corundum(cotank) / intervention(cotank) / nascent_flash(cotank) | heart_of_corundum / sheltron / bloodwhetting | - | - | - | feint | - | - |
| `p3_40282_2` | 脉冲星震波 | Magical/Raidwide/Lethal | dark_missionary / heart_of_light / divine_veil / shake_it_off | reprisal / passage_of_arms | collective_unconscious / sacred_soil / kerachole / plenary | sacred_soil / kerachole | mantra | mantra | troubadour / natures_minne / shield_samba / curing_waltz (+3) | addle / radiant_aegis |
| `p3_40335_1` | 记忆终结 | Magical/Raidwide/Lethal | reprisal | dark_missionary / heart_of_light / divine_veil / shake_it_off | - | - | - | - | - | - |

### Phase `p4`

| Event | 名称 | 属性/类型/危度 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---|---|---|---|---|---|---|---|---|---|
| `p4_40239_1` | 光与暗的龙诗 | Magical/Raidwide/Lethal | - | - | macrocosmos / sacred_soil / seraphism / kerachole (+2) | collective_unconscious / neutral_sect / sacred_soil / seraph (+4) | - | - | - | - |
| `p4_40284_1` | 真夜舞蹈 | Physical/TankBuster/Lethal | rampart / oblation / blackest_night / camouflage (+4) | shadow_wall / oblation(cotank) / blackest_night(cotank) / nebula (+5) | exaltation(mt) / celestial_intersection(mt) / excogitation(mt) / protraction(mt) (+5) | exaltation(st) / celestial_intersection(st) / excogitation(st) / protraction(st) (+5) | feint | - | - | - |
| `p4_40285_1` | 真夜舞蹈 | Physical/TankBuster/Lethal | - | rampart / camouflage / bulwark | - | - | - | - | - | - |
| `p4_40250_1` | 无尽顿悟 | Magical/Raidwide/Lethal | - | reprisal | collective_unconscious / sacred_soil / kerachole / plenary | - | mantra | mantra | troubadour / shield_samba / tactician | addle |
| `p4_40298_1` | 时间结晶 | Magical/Raidwide/Lethal | reprisal | - | neutral_sect / fey_illumination / expedient / holos (+1) | - | - | - | - | - |
| `p4_40241_1` | 圣龙气息 | Magical/TankBuster/High | dark_mind | dark_mind | - | - | - | - | - | - |
| `p4_40280_1` | 黑暗暴风 | Magical/Raidwide/Lethal | dark_missionary / heart_of_light / divine_veil / shake_it_off | - | - | collective_unconscious / macrocosmos / sacred_soil / seraphism (+4) | riddle_of_earth | riddle_of_earth | curing_waltz | manaward / tempera_grassa / magick_barrier / radiant_aegis |
| `p4_40229_1` | 神圣之翼 | Magical/Raidwide/Medium | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb | anti_kb |
| `p4_40332_2` | 神圣之翼 | Magical/Raidwide/Lethal | - | dark_missionary / heart_of_light / divine_veil / passage_of_arms (+1) | sacred_soil / kerachole | sacred_soil / kerachole | shade_shift | shade_shift | - | - |
| `p4_40250_2` | 无尽顿悟 | Magical/Raidwide/Lethal | - | reprisal | collective_unconscious / plenary | - | - | - | natures_minne / improvisation / dismantle | - |

### Phase `p5`

| Event | 名称 | 属性/类型/危度 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---|---|---|---|---|---|---|---|---|---|
| `p5_40306_1` | 光尘之剑 | Physical/Raidwide/Lethal | provoke / reprisal / passage_of_arms | ShirkOtherTank | - | collective_unconscious / neutral_sect / seraph / panhaima (+2) | feint / mantra | - | troubadour / shield_samba / tactician | radiant_aegis |
| `p5_40311_1` | 死亡轮回 | Magical/Raidwide/Lethal | - | - | sacred_soil / kerachole | - | - | - | - | addle |
| `p5_40312_1` | 死亡轮回 | Magical/Raidwide/Lethal | - | - | - | sacred_soil / kerachole | - | mantra | - | - |
| `p5_40315_1` | 光与暗的孤翼 | Physical/TankBuster/Lethal | ShirkOtherTank / shadow_wall / rampart / oblation (+9) | provoke / rampart / oblation(cotank) / blackest_night(cotank) (+5) | exaltation(mt) / celestial_intersection(mt) / excogitation(mt) / protraction(mt) (+5) | exaltation(st) / celestial_intersection(st) / excogitation(st) / protraction(st) (+5) | - | feint | - | - |
| `p5_39880_1` | 光与暗的孤翼 | Magical/TankBuster/Lethal | dark_mind | dark_mind | - | - | - | - | - | - |
| `p5_40314_1` | 光与暗的孤翼 | Physical/TankBuster/Lethal | - | camouflage / bulwark | - | - | - | - | - | - |
| `p5_40326_1` | 潘多拉魔盒 | Magical/Raidwide/Lethal | reprisal | dark_missionary / heart_of_light / divine_veil / shake_it_off | sacred_soil / kerachole | - | - | - | - | - |
| `p5_40306_2` | 光尘之剑 | Physical/Raidwide/Lethal | - | reprisal | macrocosmos / seraphism / philosophia / liturgy | collective_unconscious / sacred_soil / kerachole / plenary | feint / mantra / riddle_of_earth / shade_shift | riddle_of_earth / shade_shift | troubadour / shield_samba / curing_waltz / tactician | manaward / radiant_aegis |
| `p5_40311_2` | 死亡轮回 | Magical/Raidwide/Lethal | dark_missionary / heart_of_light / divine_veil / shake_it_off | - | - | - | - | - | - | - |
| `p5_40312_2` | 死亡轮回 | Magical/Raidwide/Lethal | - | passage_of_arms | collective_unconscious / neutral_sect / sacred_soil / fey_illumination (+5) | - | - | mantra | natures_minne / improvisation / dismantle | addle / tempera_grassa / magick_barrier |
| `p5_40315_2` | 光与暗的孤翼 | Physical/TankBuster/Lethal | provoke / rampart / oblation / blackest_night (+5) | ShirkOtherTank / shadow_wall / rampart / oblation(cotank) (+9) | exaltation(mt) / celestial_intersection(mt) / excogitation(mt) / protraction(mt) (+4) | exaltation(st) / celestial_intersection(st) / excogitation(st) / protraction(st) (+4) | - | feint | - | - |
| `p5_39880_2` | 光与暗的孤翼 | Magical/TankBuster/Lethal | dark_mind | dark_mind | - | - | - | - | - | - |
| `p5_40314_2` | 光与暗的孤翼 | Physical/TankBuster/Lethal | - | camouflage / bulwark | - | - | - | - | - | - |
| `p5_40306_3` | 光尘之剑 | Physical/Raidwide/Lethal | reprisal / passage_of_arms | - | sacred_soil / kerachole | collective_unconscious / neutral_sect / macrocosmos / seraph (+6) | feint / mantra | - | troubadour / shield_samba / tactician | radiant_aegis |
| `p5_40311_3` | 死亡轮回 | Magical/Raidwide/Lethal | dark_missionary / heart_of_light / divine_veil / shake_it_off | reprisal | - | sacred_soil / kerachole | - | - | - | - |
| `p5_40312_3` | 死亡轮回 | Magical/Raidwide/Lethal | - | dark_missionary / heart_of_light / divine_veil / shake_it_off | collective_unconscious / plenary | - | - | mantra | - | addle |

