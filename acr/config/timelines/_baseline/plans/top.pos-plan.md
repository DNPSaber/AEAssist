# TOP (欧米茄绝境验证战 / The Omega Protocol) 8-Position Master Plan

- **Encounter**: `ultimate/top` (`territoryId=1122`, `encounterHash=d2b7ba9d983c385a`)
- **Level Sync**: Lv90 in-game (L5 simulates at Lv100)
- **Sources**:
  - Local FFLogs v2 cache (`9` logs): `artifacts/pos-evidence/top.evidence.md`
  - Icy Veins / The Balance / Tuufless / ConsoleGamesWiki TOP guides
  - NGA 绝欧米茄减伤轴与 P6 闪光风 / 换T 参考

## Lv90 Sync Caveats

- **Omitted Lv100 skills**: `ai.sch` omits `mit.party.seraphism`; `ai.sge` omits `mit.party.philosophia`.
- **Lv90 <-> Lv100 name mapping**: WAR `vengeance` (Lv90 复仇 / Lv100 戮罪), PLD `sentinel` (Lv90 预警 / Lv100 极端防御), DRK `shadow_wall` (Lv90 暗影墙 / Lv100 暗影卫), GNB `nebula` (Lv90 星云 / Lv100 大星云), SAM `tengentsu` (Lv90 心眼).
- **PCT `tempera_grassa`**: Lv88 skill, available at Lv90; used as party shield (avoids sharing 120s recast with `tempera_coat`).
- **P6 Alpha Omega `Flash Gale` auto-attacks**: One hits highest enmity (MT), the second hits the **farthest player** (OT). OT must drop tank stance and stay outside the hitbox opposite the party.
- **Tank invulns**: NEVER emitted via unconditional `UseCommand`; optional invulns are documented in `.Note()` only (`P1 p1_31504_2`, `P5/P6 Solar Ray #1-#4`, `P7 Wave Cannon #1/#2`).

## Tank Swaps (4 Full-Swap Solar Ray Pairs)

| Phase | Event (Pair) | Name | Swap Type | Provoker | Shirker | Provoke/Shirk Lead | FFLogs Swap Rate | Median Offset (P/S) |
|---|---|---|---|---|---|---:|---|---|
| `p5` | `p5_31489_1` (`p5_33196_1`) | 太阳射线 #1 (德尔塔前) | `full-swap` | ST | MT | 2500ms / 1500ms | 44%/22%/22% (p5_33196_1: 100%/44%/44%) | 2568.5ms / 3767.0ms |
| `p5` | `p5_31489_2` (`p5_33196_2`) | 太阳射线 #2 (德尔塔后) | `full-swap` | MT | ST | 2500ms / 1500ms | 33%/33%/22% (p5_33196_2: 56%/33%/33%) | 1701.0ms / 3890.0ms |
| `p6` | `p6_31490_1` (`p6_33197_1`) | 太阳射线 #3 (西格玛后) | `full-swap` | ST | MT | 2500ms / 1500ms | 33%/33%/0% (p6_33197_1: 78%/44%/44%) | 1866.0ms / -2051.0ms |
| `p6` | `p6_31490_2` (`p6_33197_2`) | 太阳射线 #4 (欧米茄后) | `full-swap` | MT | ST | 2500ms / 1500ms | 22%/56%/11% (p6_33197_2: 100%/56%/56%) | -3529.0ms / -3042.0ms |

- `plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off");` is declared in **`P06_P5.cs` ONLY** (avoiding `TLPL015`); `P07_P6.cs` reads the same plan-wide option.
- Note: `p6_31626_3` (`p6@148589ms`) carries a `tank-swap` tag inside the untargetable Omega trio window; MT pickup is naturally handled after the boss reappears for `p6_33197_2` / Swap #4.

## Damage Types & Knockback Windows

- **Physical**: `p2_31528_1` (Beyond Defense, targetable — `feint` unconditional, PLD `bulwark`, GNB `camouflage`), `p5_31528_1` (Beyond Defense, untargetable — self buffs only).
- **Magical**: All other events (`p1`–`p7`). `feint` uses conditional `TryUseFeint` (5% magical reduction in TOP, L3 Warning only, 0 Errors) and strict D1/D2 alternation.
- **Knockback**: `p2_31534_1` (Discharger, optional) and `p6_31534_1` (Sigma Discharger, required for tower stability) are typed `TankBuster` in `top.encounter.json`, so `util.anti_kb` is bound via `plan.AtPhaseTime` (`p2@49048ms` for tanks, `p6@33393ms` for all 8 positions).

## Bespoke Job Hooks Preserved

- `ai.ast`: `P01_P1.cs` `OnPhaseEnter("p1").Run(DisableAutoHealAndStar)`; `TryMacrocosmos` poll (`MacrocosmosStatusId = 2718u`).
- `ai.drk`: `TryBlackestNight` poll (`CurrentMp >= 3000`).
- `ai.nin`: `TryUseFeint` & `TryUseShadeShift` guarded by `MudraStatusId = 496u` / `TenChiJinStatusId = 1186u`.
- All 21 jobs: existing `AllowBurstWindow` / `HoldBurstWindow` calls preserved verbatim.

## 8-Position Phase Summary (MT..D4)

- **Tanks (`MT`/`ST`)**: Staggered 60s `reprisal` and 90s party mits (`shake_it_off`/`divine_veil`/`dark_missionary`/`heart_of_light`); PLD adds 120s `passage_of_arms`; co-tank `mit.ally.*` uses `"target" = "cotank"` on non-recast-conflicting TBs (`p1_31498_1`, `p5_31528_1`, `p6_31602_1`, `p6_33040_2`).
- **Healers (`H1`/`H2`)**: Both primary and alternate slots covered (WHM/AST, SCH/SGE); targeted `mit.ally.*` uses `"mt"`/`"st"`/`"boss_target"`.
- **Melees (`D1`/`D2`)**: Non-overlapping staggered `feint` (D1 on `p2_31528_1` Physical + alternating Magical raidwides); zero personal mit on pure `TankBuster`.
- **Ranged (`D3`)**: 90s `troubadour`/`tactician`/`shield_samba` + 120s `natures_minne`/`dismantle`/`improvisation` (+ DNC `curing_waltz`); zero personal mit on `TankBuster`.
- **Casters (`D4`)**: 90s `addle` + RDM `magick_barrier` / PCT `tempera_grassa` (+ personal `manaward`/`radiant_aegis` on `Raidwide` ONLY, zero on `TankBuster`).

Full machine-readable matrix: `acr/config/timelines/_baseline/plans/top.pos-plan.json`.
