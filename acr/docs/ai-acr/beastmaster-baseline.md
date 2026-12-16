# 驯兽师（BST）Lv 1–50 PvE 循环基线

适用 1–50 级限定职业（FFXIV 7.56/7.58 国服口径），按有效等级、活跃兽笛、技力/魔兽技力与兽心技属性选择动作。循环键 `AEAssist.ACR.BeastmasterAI::ai.bst`，策略包位于 `Output/<配置>/ACR/BeastmasterAI/`（`BeastmasterAI.dll`）。时间轴 `jobGauge` 可查询 7 项自定义字段：`tpGauge`（0..250）、`petTpGauge`（0..250）、`activeBattlehorn`（0..3）、`currentAffinity`（0..6）、`chainCount`（0..10）、`naturalInstinct`（0..3）与 `masteredInstinct`（0..3）。

## 输出与兽心协作逻辑

- **纯优先级规则链、团辅对齐与调试面板**：`BeastmasterPackageEntry` 注册 `ResolverLane.Always`、`ResolverLane.Gcd` 与 `ResolverLane.Ogcd`；`BeastmasterPolicy` 通过 `BeastmasterContext.cs`（`BeastmasterGcdContext` 与 `BeastmasterOgcdContext` 只读栈上下文）驱动 `BeastmasterGcdRules`（7 条规则）与 `BeastmasterOgcdRules`（10 条规则）经 `PriorityChain` 零堆分配求值。oGCD 评估通过 `PartyBurstWindow.Read`（`ExpectedBuffStartMs = 9000`、`CarryHorizonMs = 15000`）追踪团队爆发窗口，对齐 `PotionRule`（配合 `PartyBurstWindow.Phase` 与 `BurstPotionGuard.CanUse`）与 `ShieldBashRule`（`Raid.RemainingMs` / `ExpectedSoon`）。独立调试面板 `BeastmasterDebugPanel`（`bst.debug`）基于 `AcrDebugMonitor<BeastmasterDebugMetrics>` 展示 TP/魔兽 TP 进度条、活跃兽笛、兽心属性、协作连击与本能之心层数、人兽同调状态及最近 24 条决策轨迹。
- **自动召唤魔兽**：开启 `auto-summon-battlehorn`（默认开启）且无活跃魔兽（`ActiveBattlehorn == 0`）时，由 `BeastmasterPolicy.Always` 队列自动施放 `一号兽笛`（`44881`）。脱战时仅在 `0 < PrePullOpenMs ≤ 3000` 且能力技窗口开放时提交 `PrePull` 动作；无倒计时不召唤。进战后仍可在空闲能力技窗口补召。
- **1-2-3 蓄力连击**：按 `碎击斩`（`44879`）→ `碎咬斧`（`44883`）→ `裂盾劈`（`44885`）顺序累积主人技力（TP）与魔兽技力（Pet TP），连击终结技同时刷新 `人兽同调`（`4601`）。
- **兽心技属性循环（`山崩斧`/`寒风斧`/`回旋斧`/`风啸斧` + `大招`）**：
  - 主人技力达到 `100` 时立即优先施放衔接当前属性的兽心技战技（5s 独立复唱组 `CooldownGroup 16`，触发 7s 属性状态与 `兽心技一式/二式` 协作追击）：
    - `翔`（Volant，`4595`）→ `山崩斧`（`44884`，猛 Rampant）
    - `猛`（Rampant，`4596`）→ `寒风斧`（`44887`，坚 Durant）
    - `坚`（Durant，`4597`）→ `回旋斧`（`44888`，魔 Eldritch）
    - `魔`（Eldritch，`4598`）→ `风啸斧`（`44889`，翔 Volant）
    - 无活跃属性时优先以 `风啸斧`（16 级前以 `山崩斧`）起手，低等级同步自动回退至已解锁战技。
  - 魔兽同行且 `PetTP >= 100` 时在 oGCD 窗内穿插 `大招`（`47093`），延续属性循环并积累协作层数。
- **能力技与技力转化**：
  - `声援`（`44904`，40 级）：魔兽技力不足 100 时，按 30 + 70 × 兽灵之心层数判断补充量。通常有层数且不溢出才使用，终战前优先凑够一次大招。
  - `鼓劲`（`44905`，28 级）：主人技力不足 100 时，按 40 + 70 × 御兽之心层数补充。50 级通常留至能补满 250，按生息与死灭选择相反属性的强化斧。终战前优先凑够一次出手。
  - `释放`（`44890`，18 级）与 `借用`（`44895`，22 级）：在 `人兽同调`（`4601`）激活时自动穿插；`盾牌冲击`（`44893`，24 级）在超出近战范围突进、目标周围 2 目标及以上 AoE（`TargetQuery.CountHostileInCircle`）、团辅期/非即将团辅窗或终战前按冷却穿插。
- **4 人本残血留爆发（`DungeonTrashQuery`）**：开启 `dungeon-save-burst`（默认开启）且处于 4 人本非首领小怪残血收尾（`IsDyingPack()`）时，保留大招（`SignatureMove`）、号角/同调爆发冷却（`Cheering`/`Encouragement`/`Release`/进攻向 `Borrow`/`ShieldBash`）、终结技（`FinalSting`）与耗技力兽心技强化斧，转交下波或首领；自保减伤（`BeastmasterDefense.Personal` / 防御向 `Borrow` / 防御向 `BeastTech`）与 `auto-capture` 不受阻断，高难、首领与训练假人自动放行。
- **安全设置与原生射程门控**：全链路统一使用 `SettingQuery.ReadBoolOrDefault` 读取布尔开关（空 `IResolverContext` 安全回退默认值），敌对技能射程统一使用 `TargetQuery.CanReach` 校验（原生返回 `false` 立即拦截，禁止 `withinRange || ...` 短路）。

## 防御、捕获与控制面

- **职能技能说明**：核对 7.58 国服 `role-actions.json`，`内丹`、`浴血`、`真北`、`牵制`、`扫腿`、`亲疏自行` 均不包含 `驯兽师`（`ClassJobCategoryId = 203`），因此不注册跨职业近战职能技能。
- **减伤回调与自保（`BeastmasterDefense`）**：开启宿主「自动减伤」后，团伤回调记下预计命中时刻。没有本能且有活跃兽笛和 `人兽同调` 时，回调可提交能力技 `借用`（`44895`）。GCD 窗口会复查本能、皮肤覆盖与剩余时间，有防御本能且来得及时才用 `魔兽技`（`44886`，`百兽肤` / `百虫肤` / `甲鳞肤`）。血量不高于 65% 时也可自保。防御用途独立于常规 `auto-beast-tech` 开关。
- **命名命令（`BeastmasterCommands`）**：
  - `util.battlehorn_1` / `util.battlehorn_2` / `util.battlehorn_3`：手动召唤一/二/三号兽笛（支持空闲 oGCD 队列）。
  - `mit.self.borrow`：在 `人兽同调` 状态下施放 `借用`。
- **面板控件与热键（`BeastmasterSettings`）**：
  - `auto-summon-battlehorn`（默认开启）：自动召唤一号兽笛。
  - `auto-capture`（默认关闭）：对血量 ≤ 30% 的非首领、非训练假人且未带 `待捕获`（`4626`）目标自动使用 `捕获`（`44880`）。
  - `use-final-sting`（默认关闭）：时间轴终战前（`<= 2 * gcdMs`）使用 `最后一击`（`44891`）收尾。
  - `auto-beast-tech`（默认关闭）：持有借用本能时自动在 GCD 施放 `魔兽技`（`44886`）。
  - `potion`（默认关闭）：团辅/爆发窗使用力量药。
  - `dungeon-save-burst`（默认开启）：4 人本残血小怪保留大招/号角爆发冷却与终结技。
  - **模式预设**：提供 `preset.high_end`（开启自动召唤，关闭 `dungeon-save-burst` 与 `auto-capture`）与 `preset.dungeon`（开启自动召唤与 `dungeon-save-burst`，关闭爆发药与 `use-final-sting`）。
  - 热键：`Ctrl+Alt+1/2/3`（一至三号兽笛）、`Ctrl+Alt+B`（借用本能）。

## Lv 50 多场景回归门禁（`BeastmasterStrategyBenchmarkTests`）

| 场景 | 等级 | 门禁下限（均 0 失败动作） |
|---|---:|---|
| `free`（390s 训练假人） | 50 | `rPPS >= 100.0`，`SupportBuffShare >= 10%`，`FamiliarUptime >= 95%`，`Axis+Signature >= 30` |
| `lindwurm`（390s 时间轴） | 50 | `rPPS >= 100.0`，`SupportBuffShare >= 10%`，`FamiliarUptime >= 95%` |
| `m1s`（515.9s 时间轴） | 50 | `rPPS >= 100.0`，`SupportBuffShare >= 10%`，`FamiliarUptime >= 95%` |
| `m2s`（573.3s 双目标） | 50 | `rPPS >= 35.0`，`FamiliarUptime >= 90%` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.BeastmasterAI/AEAssist.ACR.BeastmasterAI.csproj -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.BeastmasterCombatRunTests -class AEAssist4.CombatRoutine.Tests.BeastmasterStrategyBenchmarkTests
```

动作与状态数据核对国服 7.56/7.58 `BST.json`、`role-actions.json` 与 `statuses.json`。
