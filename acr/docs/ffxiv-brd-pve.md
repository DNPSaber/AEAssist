# FF14 诗人（Bard / BRD）PvE 机制参考

- **适用游戏版本**：FFXIV Patch 7.5，100 级 PvE（以当前 `src/AEAssist4.Jobs/Bard/BardActionTable.cs` 与官方 Job Guide 7.5 数值为准；真机行为以 `WORLD` 探针读数为准）。

## 1. 职业核心机制

诗人的满级输出围绕六项联动机制：

1. **三首歌与定时 Repertoire 判定**：每 3 秒一次 80% 判定（剩 42/39/…/3 秒，共 14 次，不含 45s 与 0s）。
2. **资源上限管理**：Pitch Perfect（0–3 层，限 WM）、Heartbreak Shot（3 层充能，15s/层）、Soul Voice（0–100）。
3. **Army's Paeon 与 Army's Muse 加速**：AP 每层减 4%（至多 4 层 = 16%），Muse 按 1/2/3/4 层减 1%/2%/4%/12%（10s）。
4. **双 DoT 维持与 Iron Jaws 快照刷新**：Caustic Bite / Stormbite 各 45s、每 3s 结算一跳。
5. **120s 爆发与 Ready GCD**：RS / BV / RF / Barrage 配合 Apex / Blast / Resonant / Radiant Encore。
6. **Hawk's Eye 触发**：35%（满级单体/Ladonsbite）或 20%（低级填充）概率授予 30s 鹰眼。

## 2. 主要输出技能表（Lv100）

| 技能 | ActionId | 类别 | 复唱 / 充能 | 威力与主要效果 |
|---|---:|---|---|---|
| Burst Shot | 16495 | GCD | 2.5s 基础 | 220；35% 触发 Hawk's Eye (3861, 30s) |
| Refulgent Arrow | 7409 | GCD | 2.5s 基础 | 280；需 Hawk's Eye (3861) 或 Barrage (128)，优先消耗 Barrage（3 段） |
| Caustic Bite | 7406 | GCD | 2.5s 基础 | 直伤 150 + DoT 20/跳 (1200, 45s)；35% Hawk's Eye |
| Stormbite | 7407 | GCD | 2.5s 基础 | 直伤 100 + DoT 25/跳 (1201, 45s)；35% Hawk's Eye |
| Iron Jaws | 3560 | GCD | 2.5s 基础 | 100；仅刷新目标身上已有的自身双 DoT 并重新快照；35% Hawk's Eye |
| Ladonsbite | 25783 | GCD | 2.5s 基础 | 140（AoE）；35% Hawk's Eye |
| Shadowbite | 16494 | GCD | 2.5s 基础 | 200（Barrage 下 300，AoE）；需 Hawk's Eye 或 Barrage |
| Apex Arrow | 16496 | GCD | 2.5s 基础 | 消耗全部 Soul Voice（最低 20），140–700 线性缩放；消耗 ≥ 80 时授予 Blast Arrow Ready (2692, 10s) |
| Blast Arrow | 25784 | GCD | 2.5s 基础 | 700；消耗 Blast Arrow Ready (2692) |
| Resonant Arrow | 36976 | GCD | 2.5s 基础 | 640；消耗 Resonant Arrow Ready (3862) |
| Radiant Encore | 36977 | GCD | 2.5s 基础 | 700 / 800 / 1100（按前次 RF 消耗 1/2/3 种 Coda）；消耗 Radiant Encore Ready (3863) |
| Empyreal Arrow | 3558 | oGCD | 15s | 260；唱歌期间保证触发 1 次 Repertoire（+5 Soul Voice） |
| Pitch Perfect | 7404 | oGCD | 1s | 100 / 220 / 360（按 1/2/3 层诗心）；限 WM 且至少 1 层，消耗全部诗心 |
| Heartbreak Shot | 36975 | oGCD | 15s，3 层 | 180；与 Rain of Death (117, 100 威力) / Bloodletter (110, 130 威力) 共用充能组 |
| Sidewinder | 3562 | oGCD | 60s | 400 |
| The Wanderer's Minuet (WM) | 3559 | oGCD | 120s | 45s；暴击率 +2% (2216)；Repertoire → PP 层数 +1（上限 3）；赋予 Wanderer's Coda |
| Mage's Ballad (MB) | 114 | oGCD | 120s | 45s；伤害 +1% (2217)；Repertoire → Heartbreak/Rain of Death 复唱 -7.5s；赋予 Mage's Coda |
| Army's Paeon (AP) | 116 | oGCD | 120s | 45s；直击率 +3% (2218)；Repertoire → 加速层数 +1（4%/层，上限 4）；赋予 Army's Coda |
| Raging Strikes (RS) | 101 | oGCD | 120s | 自身伤害 +15% (125, 20s) |
| Battle Voice (BV) | 118 | oGCD | 120s | 自身与队友直击率 +20% (141, 20s) |
| Radiant Finale (RF) | 25785 | oGCD | 110s | 自身与队友伤害 +2%/4%/6% (2964, 20s，消耗 1/2/3 种 Coda)；授予 Radiant Encore Ready (3863, 30s) |
| Barrage | 107 | oGCD | 120s | Barrage (128, 10s) + Resonant Arrow Ready (3862, 30s) |

## 3. 三首歌、Muse / Ethos 与资源联动

- **歌曲循环**：三首均持续 45s、独立 120s 复唱，标准循环 `WM → MB → AP → WM`（43s / 43s / 34s = 120s）。每次自然或 EA 触发 Repertoire 额外 +5 Soul Voice。
- **Army's Muse (1932, 10s)**：AP 生效且至少 1 层时切到 WM/MB 获得，按 1/2/3/4 层提供 1%/2%/4%/12% 加速。
- **Army's Ethos (1933, 30s)**：AP 自然到期且未切歌时获得，保存到期时的层数（本身不带加速），随后唱 WM/MB 时消耗并转为对应层数的 Army's Muse。
- **爆发药（模拟世界口径）**：4 级巧力之宝药（item `49235`），状态 `49`（30s），复唱 270s（HQ），动画锁 800ms，模拟世界折算为 ×1.10 增伤。

## 4. 双 DoT、快照与落地延迟

- **Iron Jaws 行为**：仅刷新目标身上已有的自身 Caustic Bite / Stormbite 并以施放结算时的 buff 重新快照；缺失的 DoT 不会由 IJ 补齐。
- **DoT 跳伤时钟**：全局 3 秒周期时钟，刷新不重置跳伤相位。
- **效果落地延迟**：真机技能 `use` 后添加的 buff/DoT 经网络延迟 + 服务器固定 **0.3s** 落地；模拟世界建模为 `SimulatedCombatWorld.StatusLandDelayMs = 300`（`WorldEventKind.StatusLand` 事件落地时才挂状态、拍快照并起算 45s 计时）。

## 5. 两分钟爆发结构

- **buff 性质**：RS 为自身增伤 +15%；BV 为团队直击率 +20%；RF 为团队增伤 +2%/4%/6%（复唱 110s，常规对齐 120s 团辅窗）；WM 提供暴击率 +2%。
- **六个关键爆发 GCD**：Apex Arrow（≥ 80 SV 解锁 Blast）、Blast Arrow（10s 期限）、Barrage 强化 Refulgent Arrow（10s 期限）、Resonant Arrow（30s 期限）、Radiant Encore（30s 期限，威力随消耗 Coda 数 700/800/1100）、Iron Jaws（在增益落地后重新快照）。

## 6. 参考来源

- 官方 [Bard Job Guide](https://na.finalfantasyxiv.com/jobguide/bard/)（Patch 7.5，Lv100 数值）
- The Balance [Basic Guide](https://www.thebalanceffxiv.com/jobs/ranged/bard/basic-guide/) / [Skills Overview](https://www.thebalanceffxiv.com/jobs/ranged/bard/skills-overview/) / [FAQ](https://www.thebalanceffxiv.com/jobs/ranged/bard/faq/)
- 仓库实现唯一源：`src/AEAssist4.Jobs/Bard/BardActionTable.cs`、`BardGaugeModel.cs`、`BardGaugeFacts.cs`、`BardJobFacts.cs`
