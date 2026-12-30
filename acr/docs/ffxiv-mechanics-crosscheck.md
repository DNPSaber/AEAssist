# 世界机制的外部核对表（诗人 Lv100 / Patch 7.5）

本表核对模拟战斗世界与诗人职业定义的数值事实，记录多源交叉核对结果、故意差异项与单一来源建模假设。变更客户端版本时按表逐条复核。

- **G7.5**：官方 [Bard Job Guide](https://na.finalfantasyxiv.com/jobguide/bard/)（Patch 7.5，Lv100）。
- **XIV**：[xivanalysis](https://github.com/xivanalysis/xivanalysis)（提交 `f532855`，`dawntrail` 分支；策略基线与评估口径见 `ai-acr/bard-baseline.md` 与 `ai-acr/strategy-optimization-playbook.md`）。
- **本仓**：`src/AEAssist4.Jobs/Bard/` 与 `src/AEAssist4.Jobs/` 现行代码。

## 1. 状态与时长

| 事实 | G7.5 | XIV | 本仓落点 |
|---|---|---|---|
| Hawk's Eye `3861`（30s） | ✔ | ✔ `STATUSES/root/BRD.ts` | `BardActionTable.BardDefaults`（heavy-shot / quick-nock / iron-jaws / caustic-bite / stormbite / burst-shot / ladonsbite 的 `AppliedStatuses`） |
| Blast Arrow Ready `2692`（10s，Apex ≥80） | ✔ | ✔ | `BardActionTable.BardDefaults`（apex-arrow 的 `AppliedStatuses`） |
| Resonant Arrow Ready `3862`（30s，Barrage 附带） | ✔ | ✔ | `BardActionTable.BardDefaults`（barrage 的 `AppliedStatuses`） |
| Radiant Encore Ready `3863`（30s，RF 附带） | ✔ | ✔ | `BardActionTable.BardDefaults`（radiant-finale 的 `AppliedStatuses`） |
| Barrage `128`（10s） | ✔ | ✔ | `BardActionTable.BardDefaults`（barrage 的 `AppliedStatuses`） |
| 三首歌各 45s / RS `125` 20s / BV `141` 20s / RF `2964` 20s | ✔ | ✔ | `BardActionTable.BardDefaults`（raging-strikes / mages-ballad / armys-paeon / battle-voice / wanderers-minuet / radiant-finale）、`BardGaugeFacts.SongDurationMs` |
| Army's Muse `1932`（10s）/ Army's Ethos `1933`（30s） | ✔ | ✔ | `BardGaugeFacts.MuseDurationMs` / `BardGaugeFacts.EthosDurationMs`、`BardGaugeModel` 的 Muse/Ethos 计时字段 |

## 2. 威力、复唱与倍率

| 事实 | G7.5 | XIV | 本仓落点 |
|---|---|---|---|
| Caustic Bite 直伤 150 + DoT 20/跳；Stormbite 直伤 100 + DoT 25/跳 | ✔ | XIV `potency` 仅记 DoT 20/25 | `BardActionTable.CausticBiteBasePotency` / `CausticTickPotency` / `StormbiteBasePotency` / `StormTickPotency`、`BardActionTable.BardDefaults`（caustic-bite / stormbite） |
| Refulgent 280 / Burst 220 / Ladonsbite 140 / Shadowbite 200（Barrage 300）/ IJ 100 | ✔ | ✔ | `BardActionTable.IronJawsBasePotency`、`BardActionTable.BardDefaults`（refulgent-arrow / shadowbite / burst-shot / ladonsbite）、`BardActionTable.BardPotencyScalings`（shadowbite） |
| Apex 140–700 / Blast 700 / Resonant 640 / Encore 700-800-1100 | ✔ | ⚠ XIV 为旧版展示值（600/600/500-600-900） | `BardActionTable.BardDefaults`（apex-arrow / blast-arrow / resonant-arrow / radiant-encore）、`BardActionTable.BardLinearPotencyScalings`（apex-arrow）、`BardActionTable.BardPotencyScalings`（radiant-encore）（以 G7.5 为准） |
| Pitch Perfect 100 / 220 / 360，复唱 1s | ✔ | ✔ | `BardActionTable.BardDefaults`（pitch-perfect）、`BardActionTable.BardPotencyScalings`（pitch-perfect） |
| Empyreal 260 / Sidewinder 400 / Bloodletter 130 / Rain of Death 100 / Heartbreak 180 | ✔ | ✔ | `BardActionTable.BardDefaults`（bloodletter / rain-of-death / empyreal-arrow / sidewinder / heartbreak-shot） |
| Bloodletter / Rain of Death / Heartbreak 共用 3 充能、15s | ✔ | ✔ | `BardActionTable.BardDefaults`（bloodletter / rain-of-death / heartbreak-shot，`RecastGroup = 9`） |
| Radiant Finale 复唱 110s，增伤 2%/4%/6%；RS +15%；MB +1% | ✔ | ✔ | `BardActionTable.BardDefaults`（radiant-finale）、`BardActionTable.BardDamageModifiers` |
| WM 暴击 +2%、AP 直击 +3%、BV 直击 +20% | ✔ | ✔ | `BardActionTable.BardRateModifiers` |
| Army's Muse 加速曲线：1/2/3/4 层 = 1%/2%/4%/12%（10s） | ✔ | ✔ | `BardGaugeFacts.MuseSpeedFor` / `MuseSpeedPercentByStack` / `MuseDurationMs`、`BardGaugeModel.ActionSpeedMultiplier` |

- **故意不一致**：XIV `ACTIONS/root/BRD.ts` 中 Blast (600)、Resonant (600)、Encore (500/600/900) 为旧补丁展示值，本仓按 G7.5 取 700 / 640 / 700-800-1100。

## 3. 速度公式（精确一致）

- XIV `src/utilities/speedStatMapper.ts`：`attributeMultiplier = 1000 - floor(130 * (speed - 420) / 2780)`，`duration = floor(attributeMultiplier * base / 1000)`。
- 本仓 `SimulatedActionTiming.SpeedScaledMs`（`src/AEAssist4.Jobs/SimulatedActionTiming.cs`）：`base * (1000 + ceil(130 * (420 - speed) / 2780)) / 1000` 向下取整。基准 GCD = `2500ms`（420 技能速度）；1162 技能速度下两边均得 `2415ms`。

## 4. 建模约定与单一来源项

| 机制 | 本仓现行口径 | 落点与说明 |
|---|---|---|
| Army's Ethos 速度 | 不带加速，仅存层数等下一次切歌换 Muse | `BardGaugeModel.EthosDurationMs`、`BardGaugeModel.GrantMuse` |
| DoT 3s 跳伤相位 | 全局 3s 时钟，刷新不重置相位 | `SimulatedCombatWorld.Time.cs`、`SimulatedActionTiming.DefaultDotTickMs` |
| 歌曲 Repertoire 网格 | 挂在歌自身 3s 计时器上，45s 共 14 次判定（剩 42/39/…/3s），与 DoT 时钟解耦 | `BardGaugeModel.cs` |
| Hawk's Eye 概率 | 真概率采样（350‰ / 200‰），支持 `SimulatedProcScript` 覆盖 | `BardActionTable.BardDefaults`（heavy-shot 200‰、burst-shot 等 350‰ 的 `ProcPermille`） |
| 动画锁 | `DefaultAnimationLockMs = 600`（真机 `ActionManager.AnimationLock` 峰值约 589–593ms）；喝药 `800ms` | `SimulatedActionTiming.DefaultAnimationLockMs`、`BardActionTable.BardPotionAnimationLockMs` |
| 状态落地延迟 | 服务器固定 `StatusLandDelayMs = 300ms`（`WorldEventKind.StatusLand`），网络抖动不建模 | `SimulatedCombatWorld.StatusLandDelayMs` |
| 辅助/防御技效果 | Peloton / Warden's Paean / Troubadour / Nature's Minne 仅复唱进表，减伤/治疗/移速效果不进威力账 | `BardActionTable.BardDefaults`（wardens-paean、troubadour 至 peloton 各条） |
| 药水建模 | 4 级巧力之宝药（item `49235`，status `49`，HQ 复唱 270s，持续 30s），折算 ×1.10 定时增伤 | `BardActionTable.BardPotionItemId` … `BardActionTable.BardPotion`、`BardActionTable.BardDamageModifiers` |
