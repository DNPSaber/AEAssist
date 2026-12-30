# acr/config 数据文件约定

本目录存放时间轴生成器与离线校验器使用的职业能力档案与离线时间轴作者资产。

## 文件清单

| 目录 | 用途 |
|---|---|
| `job-profiles/*.json` | 21 个高难标准战斗职业（坦克 `warrior` / `paladin` / `darkknight` / `gunbreaker`；治疗 `whitemage` / `scholar` / `astrologian` / `sage`；近战 `monk` / `dragoon` / `ninja` / `samurai` / `reaper` / `viper`；远敏 `bard` / `machinist` / `dancer`；法系 `blackmage` / `summoner` / `redmage` / `pictomancer`）能力档案，供 `AEAssist4.Timeline.Validator` 生成和校验 `.job.json` 时间轴 |
| `timelines/` | 离线作者资产（`guides/`、`plans/`、`reports/`、`fights.*`、`_bmr_drafts/`、再生成脚本 `tools/`）；运行时副本轴与职业轴位于官方内容包（Pack v2）`data/packs/_official/duties/<dutyKey>/timeline/`，说明见 `timelines/README.md` 与 `timelines/BASELINE-README.md` |

## 职业档案字段

| 字段 | 说明 |
|---|---|
| `acrId` | ACR 包 id，必须与包内 `AcrId` 一致（如 `ai.war`） |
| `jobName` / `role` | 职业名与角色；`role` 参与排轴（`Tank` 对致死死刑叠第二层、`Ranged` 不强制高威胁减伤） |
| `burstProfile` | 爆发周期、窗口长度、开场偏移、药水冷却与偏好分钟；`cycleMs` 是主循环（全职业 120s，对齐团辅），主循环之间存在短爆发的职业填 `minorCycleMs`（武士/骑士/战士为 60s），脚本据此在两次主爆发中点补一个 `mini-burst` 窗 |
| `mitigationProfile[]` | 每条减伤：`command`（ACR 可绑定命令）、`actionKey`（ACR 声明的动作键，须与 `timeline-api.json` 中 `actionKeys` 一致）、`cooldownMs`、`durationMs`、`leadMs`、`scope`（`party`/`self`/`ally`）与 `effectiveAgainst`（`Raidwide`/`MultiHit`/`Bleed`/`TankBuster`/`Stack`/`Spread`/`Knockback`）、可选的 `effectiveDamageTypes`、`exclusivityGroup` |

`actionKey` 与 `command` 必须能在对应 ACR 的能力清单中找到，否则 L3 报 `L3-UNKNOWN-ACTION` / `L3-CAPABILITY-COMMAND-UNKNOWN`（如学者、黑魔的击退键是 `surecast` 而非 `arms-length`）。
