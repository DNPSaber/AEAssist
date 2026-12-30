# 4人/8人普通副本分波推广清单（Rollout Waves）

> 数据源：`artifacts/handoff/01-normal-duties-backlog.json`（HEAD `925722bd0`，**严格程序化生成，零遗漏、零重复**）。
> 已完成试点（3 本，不在下表重复列出）：`m01nbiackcat`（T1225，46→398 行）、`d07smileton`（T976，116→494 行）、`t04zelenia`（T1270，49→261 行）。

---

## 0. 总计校验表

| 波次 | 范围说明 | 副本数 | 建议每批并发 |
|---|---|---:|---:|
| 已完成试点 | `m01nbiackcat`、`d07smileton`、`t04zelenia` | **3** | — |
| **Wave 0** | 元数据修正、引擎小优化与缺失巴哈姆特登记 | 0（治理项） | — |
| **Wave 1** | 高活跃 7.x/6.x 空壳与薄弱 8p 团本/讨伐 | **25** | 4–6 本/批 |
| **Wave 2** | 5.x/4.x/3.x/2.x 空壳与薄弱 8p 团本/讨伐（含 4p 主线讨伐） | **74** | 4–6 本/批 |
| **Wave 3** | 4p 迷宫缺 Boss 模块 / `Unbounded()` / 占位场地 / 薄弱本 | **44** | 4–6 本/批 |
| **Wave 4** | 较完整 `>200` 行巡检与长尾（另单列缺失巴哈 9 本） | **78** | 6–8 本/批 |
| **核心总计** | **剩余 221 + 试点 3 = 224** | **224** | |

---

## 1. Wave 0 — 元数据清理、引擎基座与缺失副本登记

### 1.1 `metadata.json` 标注异常修正（不计入 221）
- `d05origenics`（T1208/C825）：当前 `bmrCategory=Unreal, expansion=Endwalker, groupType=RemovedUnreal, isRemovedUnreal=true` → 修正为 **7.0 Dawntrail 4 人普通迷宫**（`Dungeon`）。
- `a31angramainyu`（T151）、`a11cetus`（T508）：当前 `partySize=8` → 修正为 **24**（24 人团队任务）。
- `c010trash`（T1076/C879）、`v031quaqua`（T1176）：`contentType=DeepDungeon` 误标 → 分别修正为异闻零式 / 多变迷宫。
- `c01ass`/`c02amr`/`c03aai`（`isHighEnd=false`）与 `v1sildihnsubterrane`/`v20shishuchochin`/`v1merchantstale`/`ad01themerchantstale`（`isHighEnd=true`）统一 `isHighEnd` 口径。

### 1.2 引擎与采集工具小优化（来自 `05-pilot-results.md`）
- 评估在 `AutoHazardSensor.IsNonAvoidableCircleOmen` 豁免 `Omen 638/639/640`（1/2/3 人塔 `hori_*trap_o1v`），防止未脚本化 7.x 副本把塔误当避让圆远离。
- 收紧 `ReplayInputLoader.cs:616` 的 `headmarkerTargetId` 判断为 `effSourceId is > 0 ? effSourceId : ...`，防止异常 `sourceID=-1` 屏蔽回退。
- 在 `collect-dossier.mjs` 增加 `OmenPath` 含 `trap`/`tower` 时的显式复核提示。

### 1.3 缺失目录登记（9 个巴哈姆特大迷宫，另立补建任务，不计入 221）
- 邂逅之章：T3
- 侵攻之章：T6、T7、T8、T9
- 真源之章：T10、T11、T12、T13

---

## 2. Wave 1 — 高活跃 7.x/6.x 空壳与薄弱 8p 团本/讨伐（25 本）

| 批次 | `dutyKey` | T/C | 版本 / 类型 | 行数 / 等级 | A/I/T/M | 特征/告警 | 推荐通道 |
|---|---|---|---|---:|---|---|---|
| B1 | `m04nwickedthunder` | 1231/991 | Dawntrail / 8p团本 | 47 (shell) | 5/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B1 | `m05ndancinggreen` | 1256/1019 | Dawntrail / 8p团本 | 51 (shell) | 12/1/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B1 | `m10ndaringdevils` | 1322/1070 | Dawntrail / 8p团本 | 56 (shell) | 15/1/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B1 | `m02nhoneyblovely` | 1227/987 | Dawntrail / 8p团本 | 60 (weak) | 20/1/0/0 | 薄弱 | FFLogs(diff=100)+Lumina |
| B1 | `m07nbruteabombinator` | 1260/1023 | Dawntrail / 8p团本 | 69 (weak) | 23/1/0/0 | 薄弱 | FFLogs(diff=100)+Lumina |
| B2 | `m08nhowlingblade` | 1262/1025 | Dawntrail / 8p团本 | 71 (weak) | 27/0/0/0 | 薄弱 | FFLogs(diff=100)+Lumina |
| B2 | `t03queeneternal` | 1202/984 | Dawntrail / 8p讨伐 | 127 (weak) | 14/1/0/1 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B2 | `m09nvampfatale` | 1320/1068 | Dawntrail / 8p团本 | 147 (weak) | 17/0/0/1 | 薄弱 | FFLogs(diff=100)+Lumina |
| B2 | `t07doomtrain` | 1307/1076 | Dawntrail / 8p讨伐 | 152 (weak) | 11/1/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B2 | `p1nerichthonios` | 1002/808 | Endwalker / 8p团本 | 48 (shell) | 7/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B3 | `p4nhesperos` | 1008/800 | Endwalker / 8p团本 | 48 (shell) | 8/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B3 | `p12nathena` | 1153/942 | Endwalker / 8p团本 | 51 (shell) | 11/0/1/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B3 | `p5nprotocarbuncle` | 1081/872 | Endwalker / 8p团本 | 51 (shell) | 11/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B3 | `p10npandaemonium` | 1149/938 | Endwalker / 8p团本 | 52 (shell) | 12/1/0/0 | `Unbounded()` | FFLogs(diff=100)+Lumina |
| B3 | `p11nthemis` | 1151/940 | Endwalker / 8p团本 | 52 (shell) | 12/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B4 | `p7nagdistis` | 1085/876 | Endwalker / 8p团本 | 52 (shell) | 11/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B4 | `p8nhephaistos` | 1087/883 | Endwalker / 8p团本 | 54 (shell) | 13/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B4 | `p2nhippokampos` | 1004/810 | Endwalker / 8p团本 | 55 (shell) | 14/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B4 | `p3nphoinix` | 1006/806 | Endwalker / 8p团本 | 57 (shell) | 15/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B4 | `t06golbez` | 1140/949 | Endwalker / 8p讨伐 | 58 (shell) | 19/1/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B5 | `t08asura` | 1136/944 | Endwalker / 8p讨伐 | 59 (shell) | 17/0/0/0 | `Unbounded()` | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B5 | `p9nkokytos` | 1147/936 | Endwalker / 8p团本 | 64 (weak) | 22/0/0/0 | 薄弱 | FFLogs(diff=100)+Lumina |
| B5 | `t05rubicante` | 1095/886 | Endwalker / 8p讨伐 | 64 (weak) | 24/1/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B5 | `t07zeromus` | 1168/964 | Endwalker / 8p讨伐 | 64 (weak) | 20/1/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B5 | `t04barbariccia` | 1071/870 | Endwalker / 8p讨伐 | 65 (weak) | 24/0/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |

---

## 3. Wave 2 — 5.x/4.x/3.x/2.x 空壳与薄弱 8p 团本/讨伐（74 本）

| 批次 | `dutyKey` | T/C | 版本 / 类型 | 行数 / 等级 | A/I/T/M | 特征/告警 | 推荐通道 |
|---|---|---|---|---:|---|---|---|
| B1 | `e02voidwalker` | 850/684 | Shadowbringers / 8p团本 | 50 (shell) | 7/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B1 | `e05ramuh` | 902/715 | Shadowbringers / 8p团本 | 50 (shell) | 9/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B1 | `e07theidolofdarkness` | 904/726 | Shadowbringers / 8p团本 | 51 (shell) | 10/0/1/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B1 | `e03leviathan` | 851/682 | Shadowbringers / 8p团本 | 52 (shell) | 10/1/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B1 | `e09cloudofdarkness` | 942/749 | Shadowbringers / 8p团本 | 56 (shell) | 14/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B1 | `e10shadowkeeper` | 943/747 | Shadowbringers / 8p团本 | 57 (shell) | 17/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B2 | `e11fatebreaker` | 944/751 | Shadowbringers / 8p团本 | 57 (shell) | 15/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B2 | `e04titan` | 852/689 | Shadowbringers / 8p团本 | 58 (shell) | 18/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B2 | `e06garuda` | 903/719 | Shadowbringers / 8p团本 | 58 (shell) | 19/0/3/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B2 | `t02innocence` | 846/666 | Shadowbringers / 8p讨伐 | 60 (weak) | 19/1/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B2 | `e01edenprime` | 849/653 | Shadowbringers / 8p团本 | 61 (weak) | 15/1/1/0 | 薄弱 | FFLogs(diff=100)+Lumina |
| B2 | `t01titania` | 845/657 | Shadowbringers / 8p讨伐 | 61 (weak) | 20/1/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B3 | `e08shiva` | 905/728 | Shadowbringers / 8p团本 | 62 (weak) | 20/1/0/0 | 薄弱 | FFLogs(diff=100)+Lumina |
| B3 | `t05rubyweapon` | 897/717 | Shadowbringers / 8p讨伐 | 62 (weak) | 19/0/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B3 | `e12edenspromise` | 945/758 | Shadowbringers / 8p团本 | 66 (weak) | 25/1/0/0 | 薄弱 | FFLogs(diff=100)+Lumina |
| B3 | `t03hades` | 847/687 | Shadowbringers / 8p讨伐 | 67 (weak) | 29/2/1/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B3 | `t06emeraldweapon` | 934/762 | Shadowbringers / 8p讨伐 | 68 (weak) | 26/0/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B3 | `t07diamondweapon` | 950/781 | Shadowbringers / 8p讨伐 | 113 (weak) | 14/0/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B4 | `t04warrioroflight` | 922/738 | Shadowbringers / 8p讨伐 | 135 (weak) | 23/2/1/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B4 | `o3nhalicarnassus` | 693/254 | Stormblood / 8p团本 | 35 (shell) | 6/0/0/0 | 占位场地 | FFLogs(diff=100)+Lumina |
| B4 | `o5nphantomtrain` | 748/286 | Stormblood / 8p团本 | 46 (shell) | 2/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B4 | `o6nchadarnook` | 749/287 | Stormblood / 8p团本 | 47 (shell) | 7/1/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B4 | `o2ncatastrophe` | 692/253 | Stormblood / 8p团本 | 48 (shell) | 5/0/0/0 | 占位场地 | FFLogs(diff=100)+Lumina |
| B4 | `o1nalteroite` | 691/252 | Stormblood / 8p团本 | 49 (shell) | 5/0/0/0 | 占位场地 | FFLogs(diff=100)+Lumina |
| B5 | `t01susano` | 674/243 | Stormblood / 8p讨伐 | 49 (shell) | 8/0/0/0 | 占位场地 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B5 | `t05yojimbo` | 806/595 | Stormblood / 8p讨伐 | 49 (shell) | 6/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B5 | `t06rathalos` | 761/474 | Stormblood / 8p讨伐 | 49 (shell) | 7/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B5 | `t02lakshmi` | 719/263 | Stormblood / 8p讨伐 | 51 (shell) | 7/0/0/0 | 占位场地 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B5 | `o4nexdeath` | 694/255 | Stormblood / 8p团本 | 52 (shell) | 9/1/0/0 | 占位场地 | FFLogs(diff=100)+Lumina |
| B5 | `o7nguardian` | 750/288 | Stormblood / 8p团本 | 53 (shell) | 13/0/0/0 | 占位场地 | FFLogs(diff=100)+Lumina |
| B6 | `t07byakko` | 746/290 | Stormblood / 8p讨伐 | 55 (shell) | 10/0/0/0 | 占位场地 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B6 | `t08suzaku` | 810/596 | Stormblood / 8p讨伐 | 55 (shell) | 12/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B6 | `o11nomega` | 800/589 | Stormblood / 8p团本 | 56 (shell) | 15/1/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B6 | `o8nkefka` | 751/289 | Stormblood / 8p团本 | 57 (shell) | 15/0/0/0 | 占位场地 | FFLogs(diff=100)+Lumina |
| B6 | `o9nchaos` | 798/587 | Stormblood / 8p团本 | 57 (shell) | 16/2/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B6 | `t04tsukuyomi` | 778/537 | Stormblood / 8p讨伐 | 58 (shell) | 16/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B7 | `o12nomegamf` | 801/590 | Stormblood / 8p团本 | 65 (weak) | 24/0/0/0 | 薄弱 | FFLogs(diff=100)+Lumina |
| B7 | `t03shinryu` | 679/239 | Stormblood / 8p讨伐 | 71 (weak) | 23/1/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B7 | `t09seiryu` | 824/637 | Stormblood / 8p讨伐 | 92 (weak) | 17/0/1/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B7 | `a2ngobwalkers` | 443/113 | Heavensward / 8p团本 | 43 (shell) | 2/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B7 | `a5nratfinxtwinkledinks` | 520/136 | Heavensward / 8p团本 | 45 (shell) | 3/1/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B7 | `a10nlamebrix` | 581/187 | Heavensward / 8p团本 | 46 (shell) | 3/0/1/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B8 | `a3nlivingliquid` | 444/114 | Heavensward / 8p团本 | 47 (shell) | 5/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B8 | `a9nrefurbisher0` | 580/186 | Heavensward / 8p团本 | 47 (shell) | 4/0/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B8 | `a7nquickthinx` | 522/138 | Heavensward / 8p团本 | 48 (shell) | 6/1/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B8 | `a12nalexanderprime` | 583/189 | Heavensward / 8p团本 | 49 (shell) | 4/0/1/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B8 | `a4nmanipulator` | 445/115 | Heavensward / 8p团本 | 49 (shell) | 5/0/1/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B8 | `t06sophia` | 576/183 | Heavensward / 8p讨伐 | 50 (shell) | 8/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B9 | `a11ncruisechaser` | 582/188 | Heavensward / 8p团本 | 55 (shell) | 12/1/0/0 | 空壳 | FFLogs(diff=100)+Lumina |
| B9 | `t04sephirot` | 517/134 | Heavensward / 8p讨伐 | 55 (shell) | 11/1/0/0 | 占位场地 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B9 | `t05nidhogg` | 559/169 | Heavensward / 8p讨伐 | 57 (shell) | 10/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B9 | `t07zurvan` | 637/223 | Heavensward / 8p讨伐 | 57 (shell) | 9/0/0/0 | 占位场地 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B9 | `t01ravana` | 432/86 | Heavensward / 8p讨伐 | 58 (shell) | 13/0/1/0 | 占位场地 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B9 | `a1nfaust` | 442/112 | Heavensward / 8p团本 | 90 (weak) | 4/0/0/0 | 薄弱 | FFLogs(diff=100)+Lumina |
| B10 | `a8nbrutejustice` | 523/139 | Heavensward / 8p团本 | 108 (weak) | 11/0/0/0 | 薄弱 | FFLogs(diff=100)+Lumina |
| B10 | `a6nblaster` | 521/137 | Heavensward / 8p团本 | 144 (weak) | 5/0/0/0 | 薄弱 | FFLogs(diff=100)+Lumina |
| B10 | `t05ifrith` | 292/59 | RealmReborn / 8p讨伐 | 43 (shell) | 2/0/0/0 | `Unbounded()` | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B10 | `t09whorleaterh` | 281/72 | RealmReborn / 8p讨伐 | 43 (shell) | 3/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B10 | `t07titanh` | 293/60 | RealmReborn / 8p讨伐 | 44 (shell) | 2/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B10 | `t06garudah` | 294/61 | RealmReborn / 8p讨伐 | 47 (shell) | 4/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B11 | `t11shivah` | 377/79 | RealmReborn / 8p讨伐 | 47 (shell) | 2/0/0/0 | 占位场地 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B11 | `t16gilgamesh` | 366/76 | RealmReborn / 8p讨伐 | 47 (shell) | 5/0/0/0 | `Unbounded()` | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B11 | `t18urthsfount` | 394/82 | RealmReborn / 8p讨伐 | 48 (shell) | 5/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B11 | `t14chimera` | 368/74 | RealmReborn / 8p讨伐 | 50 (shell) | 9/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B11 | `t15hydra` | 369/75 | RealmReborn / 8p讨伐 | 50 (shell) | 7/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B11 | `t13ultrostyphon` | 142/81 | RealmReborn / 8p讨伐 | 52 (shell) | 9/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B12 | `t08thornmarchh` | 1067/66 | RealmReborn / 8p讨伐 | 54 (shell) | 14/0/0/0 | 空壳 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B12 | `t12nabriales` | 426/84 | RealmReborn / 8p讨伐 | 64 (weak) | 5/0/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B12 | `t_s1fa_1046` | 1046/57 | RealmReborn / 4p主线讨伐 | 82 (weak) | 0/0/0/0 | 占位场地 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B12 | `t_w1fa_1045` | 1045/56 | RealmReborn / 4p主线讨伐 | 83 (weak) | 0/0/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B12 | `t17bigkeep` | 396/85 | RealmReborn / 8p讨伐 | 98 (weak) | 15/0/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B12 | `t10ramuhh` | 374/77 | RealmReborn / 8p讨伐 | 151 (weak) | 6/2/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B13 | `t_r1fa_1047` | 1047/58 | RealmReborn / 4p主线讨伐 | 157 (weak) | 4/0/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B13 | `t04gauntlet` | 244/96 | RealmReborn / 8p团本 | 185 (weak) | 3/0/0/0 | 薄弱 | Lumina+Wiki+OSS+实录（ARR 无 FFLogs Zone） |

---

## 4. Wave 3 — 4p 迷宫缺 Boss / `Unbounded()` / 占位场地 / 薄弱本（44 本）

> 排序优先级：**① 缺 Boss 模块（`d_f1r1_1039` 仅 1 王、`d_f1d1_1037` 仅 2 王） → ② 含 `Unbounded()` → ③ 占位场地 / `placeholder` → ④ 其余薄弱 4p 迷宫**。

| 批次 | `dutyKey` | T/C | 版本 / 类型 | 行数 / 等级 | A/I/T/M | 特征/告警 | 推荐通道 |
|---|---|---|---|---:|---|---|---|
| B1 | `d_f1r1_1039` | 1039/1 | RealmReborn / 4p迷宫 | 45 (shell) | 4/0/0/0 | **仅1王** | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d_f1d1_1037` | 1037/2 | RealmReborn / 4p迷宫 | 61 (weak) | 2/0/0/0 | **仅2王**, `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d07tendervalley` | 1203/834 | Dawntrail / 4p迷宫 | 163 (weak) | 25/1/0/0 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d09yuweyawata_field_station` | 1242/1008 | Dawntrail / 4p迷宫 | 1556 (rich) | 25/0/0/5 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d10fell_court_of_troia` | 1070/869 | Endwalker / 4p迷宫 | 796 (rich) | 12/0/0/1 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d07twinning` | 840/655 | Shadowbringers / 4p迷宫 | 122 (weak) | 10/0/0/0 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d03qitana_ravel` | 823/651 | Shadowbringers / 4p迷宫 | 464 (rich) | 14/0/1/0 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d05mt_gulg` | 822/659 | Shadowbringers / 4p迷宫 | 532 (rich) | 11/0/0/0 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d09saintmociannesarboretum` | 511/41 | Heavensward / 4p迷宫 | 202 (rich) | 16/0/0/0 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d08fractalcontinuum` | 430/35 | Heavensward / 4p迷宫 | 277 (rich) | 21/0/0/0 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d15xelphatol` | 1113/182 | Heavensward / 4p迷宫 | 618 (rich) | 6/0/0/0 | `Unbounded()`, 占位场地 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d13sohr_khai` | 1112/171 | Heavensward / 4p迷宫 | 1223 (rich) | 14/1/0/0 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d06aetherochemical_research_facility` | 1110/38 | Heavensward / 4p迷宫 | 1593 (rich) | 23/2/3/0 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d19haukkemanorhard` | 350/19 | RealmReborn / 4p迷宫 | 113 (weak) | 21/0/0/0 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d17pharossirius` | 160/17 | RealmReborn / 4p迷宫 | 170 (weak) | 15/0/0/0 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d01sastasha` | 1036/4 | RealmReborn / 4p迷宫 | 174 (weak) | 0/0/0/0 | `Unbounded()` | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d11meso_terminal` | 1292/1028 | Dawntrail / 4p迷宫 | 1521 (rich) | 33/0/2/3 | 占位场地 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d08stigma` | 986/784 | Endwalker / 4p迷宫 | 125 (weak) | 25/0/0/0 | 占位场地 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d_w1d2_1245` | 1245/7 | RealmReborn / 4p迷宫 | 303 (rich) | 1/0/0/0 | placeholder | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d07kuganecastle` | 662/262 | Stormblood / 4p迷宫 | 117 (weak) | 14/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d10hellslid` | 742/284 | Stormblood / 4p迷宫 | 118 (weak) | 13/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d11fractalcontinuumhard` | 743/285 | Stormblood / 4p迷宫 | 130 (weak) | 14/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d18sohmalhard` | 617/221 | Heavensward / 4p迷宫 | 123 (weak) | 16/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d12lostcityofamdaporhard` | 519/140 | Heavensward / 4p迷宫 | 125 (weak) | 9/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d07neverreap` | 420/33 | Heavensward / 4p迷宫 | 126 (weak) | 5/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d14hullbreakerislehard` | 557/172 | Heavensward / 4p迷宫 | 131 (weak) | 10/1/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d10pharossiriushard` | 510/40 | Heavensward / 4p迷宫 | 135 (weak) | 12/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d_w1d1_1038` | 1038/3 | RealmReborn / 4p迷宫 | 90 (weak) | 12/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d15wandererspalace` | 159/10 | RealmReborn / 4p迷宫 | 92 (weak) | 2/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d21halatalihard` | 360/21 | RealmReborn / 4p迷宫 | 95 (weak) | 17/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d06haukke` | 1040/6 | RealmReborn / 4p迷宫 | 109 (weak) | 6/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d30wandererspalacehard` | 188/30 | RealmReborn / 4p迷宫 | 109 (weak) | 5/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d23hullbreakerisle` | 361/23 | RealmReborn / 4p迷宫 | 111 (weak) | 7/2/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d11dzemael_darkhold` | 1330/13 | RealmReborn / 4p迷宫 | 113 (weak) | 0/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d27sastashahard` | 387/28 | RealmReborn / 4p迷宫 | 113 (weak) | 7/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d20lostcityofamdapor` | 363/22 | RealmReborn / 4p迷宫 | 118 (weak) | 12/1/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d28sunkentempleofqarnhard` | 367/26 | RealmReborn / 4p迷宫 | 122 (weak) | 6/1/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d22brayfloxslongstophard` | 362/20 | RealmReborn / 4p迷宫 | 123 (weak) | 6/1/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d24tamtaradeepcrofthard` | 373/24 | RealmReborn / 4p迷宫 | 123 (weak) | 6/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d25stonevigilhard` | 365/25 | RealmReborn / 4p迷宫 | 127 (weak) | 13/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d16amdapor` | 167/14 | RealmReborn / 4p迷宫 | 128 (weak) | 13/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d31amdaporkeephard` | 189/29 | RealmReborn / 4p迷宫 | 128 (weak) | 11/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B8 | `d_w1d3_1267` | 1267/9 | RealmReborn / 4p迷宫 | 168 (weak) | 0/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B8 | `d_s1d2_1041` | 1041/8 | RealmReborn / 4p迷宫 | 190 (weak) | 1/0/0/0 | 薄弱 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |

---

## 5. Wave 4 — 较完整 `>200` 行巡检与长尾（78 本）

> 重点关注：`m06nsugarriot`（210 行，含 `Unbounded()`）、`d05origenics`（元数据误标 EW/Unreal 修正）、及新近高活跃副本的巡检与实录报错回归（`d07tendervalley`、`d11meso_terminal`、`d15xelphatol` 因含 `Unbounded()`/占位场地已提前排入 Wave 3）。

| 批次 | `dutyKey` | T/C | 版本 / 类型 | 行数 / 等级 | A/I/T/M | 特征/告警 | 推荐通道 |
|---|---|---|---|---:|---|---|---|
| B1 | `d_y6d1_1167` | 1167/826 | Dawntrail / 4p迷宫 | 462 (rich) | 19/0/1/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d13the_clyteum` | 1345/1011 | Dawntrail / 4p迷宫 | 502 (rich) | 15/2/0/1 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d12mistwake` | 1314/1064 | Dawntrail / 4p迷宫 | 518 (rich) | 30/2/0/3 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d10underkeep` | 1266/1027 | Dawntrail / 4p迷宫 | 558 (rich) | 16/3/3/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d08strayboroughdeadwalk` | 1204/981 | Dawntrail / 4p迷宫 | 954 (rich) | 29/3/2/3 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d03skydeep_cenote` | 1194/829 | Dawntrail / 4p迷宫 | 985 (rich) | 29/0/0/2 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d06alexandria` | 1199/827 | Dawntrail / 4p迷宫 | 1189 (rich) | 24/2/0/5 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B1 | `d02worqor_zormor` | 1193/824 | Dawntrail / 4p迷宫 | 1274 (rich) | 19/1/1/3 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d04vanguard` | 1198/831 | Dawntrail / 4p迷宫 | 1312 (rich) | 29/0/0/3 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d01tower_of_zot` | 952/783 | Endwalker / 4p迷宫 | 252 (rich) | 2/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d05aitiascope` | 978/786 | Endwalker / 4p迷宫 | 451 (rich) | 6/0/0/2 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d06dead_ends` | 973/792 | Endwalker / 4p迷宫 | 484 (rich) | 14/0/0/2 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d13lunar_subterrane` | 1164/823 | Endwalker / 4p迷宫 | 529 (rich) | 17/0/0/3 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d12aetherfont` | 1126/822 | Endwalker / 4p迷宫 | 549 (rich) | 7/0/0/2 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d02tower_of_babil` | 969/785 | Endwalker / 4p迷宫 | 573 (rich) | 20/3/0/4 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B2 | `d04ktisis_hyperboreia` | 974/787 | Endwalker / 4p迷宫 | 595 (rich) | 13/1/0/2 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d05origenics` | 1208/825 | Endwalker / 4p迷宫 | 666 (rich) | 35/0/0/3 | 元数据误标EW/Unreal | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d03vanaspati` | 970/789 | Endwalker / 4p迷宫 | 783 (rich) | 14/0/0/4 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d09alzadaals_legacy` | 1050/844 | Endwalker / 4p迷宫 | 900 (rich) | 20/0/1/3 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d11lapis_manalis` | 1097/896 | Endwalker / 4p迷宫 | 1056 (rich) | 15/3/1/3 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d04malikahs_well` | 836/656 | Shadowbringers / 4p迷宫 | 360 (rich) | 10/2/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d02dohn_mheg` | 821/649 | Shadowbringers / 4p迷宫 | 469 (rich) | 8/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d06amaurot` | 838/652 | Shadowbringers / 4p迷宫 | 506 (rich) | 7/1/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B3 | `d09grand_cosmos` | 884/692 | Shadowbringers / 4p迷宫 | 522 (rich) | 9/5/0/1 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d08akadaemia_anyder` | 841/661 | Shadowbringers / 4p迷宫 | 624 (rich) | 12/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d01holminster` | 837/676 | Shadowbringers / 4p迷宫 | 688 (rich) | 16/2/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d10anamnesis_anyder` | 898/714 | Shadowbringers / 4p迷宫 | 785 (rich) | 16/0/0/6 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d12matoyas_relict` | 933/746 | Shadowbringers / 4p迷宫 | 791 (rich) | 18/0/2/4 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d13paglthan` | 938/777 | Shadowbringers / 4p迷宫 | 930 (rich) | 13/1/0/4 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d11heroes_gauntlet` | 916/737 | Shadowbringers / 4p迷宫 | 1046 (rich) | 20/2/1/2 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d04doma_castle` | 1144/241 | Stormblood / 4p迷宫 | 315 (rich) | 5/0/1/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B4 | `d08temple_of_the_fist` | 663/236 | Stormblood / 4p迷宫 | 326 (rich) | 3/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d_o3d1_1142` | 1142/238 | Stormblood / 4p迷宫 | 328 (rich) | 7/1/1/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d_g3d1_1145` | 1145/242 | Stormblood / 4p迷宫 | 380 (rich) | 8/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d02shisui_of_the_violet_tides` | 1367/235 | Stormblood / 4p迷宫 | 445 (rich) | 11/3/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d13burn` | 1173/585 | Stormblood / 4p迷宫 | 602 (rich) | 10/4/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d03bardams_mettle` | 1143/240 | Stormblood / 4p迷宫 | 605 (rich) | 14/2/1/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d14saint_mociannes_arboretum_hard` | 788/584 | Stormblood / 4p迷宫 | 693 (rich) | 13/3/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d06ala_mhigo` | 1146/247 | Stormblood / 4p迷宫 | 863 (rich) | 21/0/2/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B5 | `d09drowned_city_of_skalla` | 1172/279 | Stormblood / 4p迷宫 | 866 (rich) | 9/4/1/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d12swallows_compass` | 768/536 | Stormblood / 4p迷宫 | 933 (rich) | 12/1/1/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d15ghimlyt_dark` | 1174/611 | Stormblood / 4p迷宫 | 1014 (rich) | 24/2/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d_d2d1_1064` | 1064/37 | Heavensward / 4p迷宫 | 216 (rich) | 6/3/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d_r2d1_1366` | 1366/36 | Heavensward / 4p迷宫 | 357 (rich) | 10/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d_d2d3_1109` | 1109/31 | Heavensward / 4p迷宫 | 418 (rich) | 7/1/1/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d_r2d2_1066` | 1066/34 | Heavensward / 4p迷宫 | 483 (rich) | 10/1/2/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d_d2d2_1065` | 1065/39 | Heavensward / 4p迷宫 | 496 (rich) | 9/0/1/2 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B6 | `d17baelsars_wall` | 1114/219 | Heavensward / 4p迷宫 | 594 (rich) | 9/2/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d11antitower` | 1111/141 | Heavensward / 4p迷宫 | 738 (rich) | 7/1/1/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d16great_gubal_library_hard` | 578/196 | Heavensward / 4p迷宫 | 906 (rich) | 12/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d12aurum_vale` | 1331/5 | RealmReborn / 4p迷宫 | 211 (rich) | 0/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d_w1d4_1043` | 1043/15 | RealmReborn / 4p迷宫 | 228 (rich) | 4/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d18copperbell_mines_hard` | 349/18 | RealmReborn / 4p迷宫 | 244 (rich) | 1/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d10stone_vigil` | 1042/11 | RealmReborn / 4p迷宫 | 256 (rich) | 2/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d29keeper_of_the_lake` | 1063/32 | RealmReborn / 4p迷宫 | 276 (rich) | 8/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B7 | `d09cutters_cry` | 1303/12 | RealmReborn / 4p迷宫 | 297 (rich) | 1/1/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B8 | `d14praetorium` | 1044/16 | RealmReborn / 4p迷宫 | 356 (rich) | 8/0/0/1 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B8 | `d26snowcloak` | 1062/27 | RealmReborn / 4p迷宫 | 399 (rich) | 6/0/0/0 | 巡检 | FFLogs(仅满级本需探测)+Lumina / 练级本走实录 |
| B8 | `m06nsugarriot` | 1258/1021 | Dawntrail / 8p团本 | 210 (rich) | 7/0/0/1 | `Unbounded()` | FFLogs(diff=100)+Lumina |
| B8 | `m12nlindwurm` | 1326/1074 | Dawntrail / 8p团本 | 348 (rich) | 23/4/0/1 | 巡检 | FFLogs(diff=100)+Lumina |
| B8 | `m03nbrutebomber` | 1229/989 | Dawntrail / 8p团本 | 505 (rich) | 16/2/0/1 | 巡检 | FFLogs(diff=100)+Lumina |
| B8 | `m11n` | 1324/1072 | Dawntrail / 8p团本 | 1515 (rich) | 80/6/3/0 | 巡检 | FFLogs(diff=100)+Lumina |
| B8 | `p6nhegemone` | 1083/880 | Endwalker / 8p团本 | 518 (rich) | 14/3/2/1 | 巡检 | FFLogs(diff=100)+Lumina |
| B8 | `o10nmidgardsormr` | 799/588 | Stormblood / 8p团本 | 403 (rich) | 28/2/0/0 | 巡检 | FFLogs(diff=100)+Lumina |
| B9 | `t01caduceus` | 241/93 | RealmReborn / 8p团本 | 385 (rich) | 5/0/0/0 | 巡检 | Lumina+Wiki+OSS+实录（ARR 无 FFLogs Zone） |
| B9 | `t02multiads` | 242/94 | RealmReborn / 8p团本 | 481 (rich) | 5/0/0/0 | 巡检 | Lumina+Wiki+OSS+实录（ARR 无 FFLogs Zone） |
| B9 | `t05twintania` | 245/97 | RealmReborn / 8p团本 | 963 (rich) | 15/1/0/0 | 巡检 | Lumina+Wiki+OSS+实录（ARR 无 FFLogs Zone） |
| B9 | `t_w1d5_1048` | 1048/830 | RealmReborn / 4p主线讨伐 | 235 (rich) | 6/0/0/0 | 巡检 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B9 | `t_x6fa_1200` | 1200/995 | Dawntrail / 8p讨伐 | 792 (rich) | 9/0/1/1 | 巡检 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B9 | `t_y6fa_1195` | 1195/832 | Dawntrail / 8p讨伐 | 1014 (rich) | 22/2/0/1 | 巡检 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B9 | `t_enuo_1361` | 1361/1115 | Dawntrail / 8p讨伐 | 1337 (rich) | 45/3/6/6 | 巡检 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B9 | `t_x6fe_1295` | 1295/1061 | Dawntrail / 8p讨伐 | 1564 (rich) | 22/5/1/3 | 巡检 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B10 | `t06arkveld` | 1300/1043 | Dawntrail / 8p讨伐 | 1908 (rich) | 74/4/0/2 | 巡检 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B10 | `t03endsinger` | 997/796 | Endwalker / 8p讨伐 | 361 (rich) | 31/0/0/0 | 巡检 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B10 | `t_k5fa_995` | 995/790 | Endwalker / 8p讨伐 | 529 (rich) | 12/2/0/0 | 巡检 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B10 | `t01zodiark` | 992/802 | Endwalker / 8p讨伐 | 629 (rich) | 31/2/2/5 | 巡检 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B10 | `t03thordan` | 437/90 | Heavensward / 8p讨伐 | 389 (rich) | 23/0/1/0 | 巡检 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |
| B10 | `t02bismarck` | 436/88 | Heavensward / 8p讨伐 | 586 (rich) | 0/0/1/0 | 巡检 | Lumina+Wiki+OSS+实录（无独立 FFLogs Zone） |

---

## 6. 单批并发推进标准作业卡

1. **认领互斥文件**：每批并发 4–6 名作者，**一副本一作者**；每人只允许修改：
   - `data/packs/_official/duties/<dutyKey>/scripts/*EncounterScript.cs`
   - `test/AEAssist4.CombatRoutine.Tests/Mechanics/<DutyName>MechanicsTests.cs`
   - `artifacts/handoff/pilot-<dutyKey>-evidence.md`
   - **严禁**任何作者改动 `pack.json`、`index/`、`metadata.json` 或其他副本目录。
2. **各自独立执行**：按 `SKILL.md` Step 0–4 生成 Dossier、交叉核验 ID、编写纯 ASCII / 0 `TODO` / 完整三桶归属的脚本与离线行为测试；**禁并发执行** `dotnet build AEAssist4.CombatRoutine.Tests` 或 `index --pack`。
3. **统一串行门禁（由独立 `verifier` 收口）**：
   ```powershell
   dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official
   dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
   dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
   node tools/check-pack-hashes.mjs
   dotnet build test/AEAssist4.CombatRoutine.Tests/AEAssist4.CombatRoutine.Tests.csproj -c Debug -p:Platform=x64
   powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/run-tests.ps1 -Dll test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -Class "<本批测试类>"
   ```
4. **收口复核**：检查零凭据泄露、零跨难度串 ID、待实机日志确认项诚实登记；按 `CONTRIBUTING.md` 校验提交消息后再提交。
