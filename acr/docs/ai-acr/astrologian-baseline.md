# 占星术士 PvE 基线

适用 1–100 级 PvE，按国服 7.58 客户端数据与同步等级计算伤害、治疗与发卡收益。循环键 `AEAssist.ACR.AstrologianAI::ai.ast`，策略包位于 `Output/<配置>/ACR/AstrologianAI/`（`AstrologianAI.dll`）。

## 模块分工

| 职责 | 实现 |
|---|---|
| 包入口与时间轴 | `AstrologianPackageEntry` 实现 `ICombatRoutinePackageHost`，注册 7 个标准化减伤/防击退命令和 1 个手动引爆命令，均带 `CommandSpec`，注入 `ICombatTimeline` 并在 `OnEnter` / `OnUpdate` 零分配刷新 `AcrTimelineView` |
| 规则调度 | `AstrologianPolicy` 维护 `HealerPartySnapshot` 并构建单帧栈上下文 `AstrologianContext`，通过 `PriorityChain` 调度 `AstrologianGcdRules` 与 `AstrologianOgcdRules` |
| 职业事实与模拟 | 宿主 `AEAssist4.Jobs.Astrologian`（`AstrologianActionTable`、`AstrologianGaugeModel`、`AstrologianSimulationHooks`、`AstrologianJobWorld`）声明 1–100 级动作/升级链/射程/DoT/状态、量谱字段（`card1` / `card2` / `card3` / `crownCard` / `activeDraw`）、抽卡出卡结算与占卜全队 +6% 增伤 |
| 输出与发卡 | `AstrologianDamage` 以 `PriorityChain` + `readonly ref struct` 零分配求值：覆盖倒计时 1.5s 预读落陷凶星与脱战 `ResolverLane.Pull` 星极抽卡、焚灼（主目标 + 2–4 目标首领/假人多目标维护 + `2400ms + GcdLeadMs` 续跳 + 动态按重力对比威力计算回本跳数 + 12s 停手回本线 + 移动续期 + 黑名单/停手/终战感知）、中重力（2+ 目标，280p > 270p 落陷凶星）、落陷凶星、占卜（开场 4.5s 对齐）+ 进攻发卡（`AstrologianCardTargeting`：在近战组与法系/远敏合并的远程满收益池内优先避开已持同卡与衰弱/濒死队友，按扣除职业固有基础血量偏移与临时增血 Buff（生命回生法/战栗）后的等效装等 `MaxHp` 及 ≤1.5% 职业输出微调择优发卡）优先于神谕 + 王冠之领主入占卜与团辅对齐、光速（爆发双插/爆发药前 2.5s 预开/移动且下一发非瞬发焚灼/防溢出）与地星蓄力引爆 |
| 治疗与减伤 | `AstrologianHealing` 消费 `HealerPartySnapshot` 按血线、`HealerStatusQuery`（死而不僵优先抢救；`LowestWithoutLivingDead`、死刑前瞻 `Exaltation`/`CelestialIntersection` 与最低血坦克 `CelestialIntersection` 均跳过未触发 `LivingDead` 行尸走肉）、位置覆盖与减伤请求调度治疗/减伤能力技与 GCD 群抬；`Mitigation` 回调在命运之轮生效后继续按伤害落点判断减伤覆盖，冷却读数滞后时也避免重复施放 |
| 驱散与调试 | 自动康复已收归宿主「共通技能 → 自动康复」统一管理（命运之轮引导期间跳过）；`AstrologianSettings` 与 `AstrologianDebugPanel`（`ast.debug`）声明 `heal` / `divination_star` / `potion`（双数分钟意念药，默认关）/ `dungeon-save-burst` 开关、`preset.high_end` / `preset.dungeon` 双预设、热键与调试面板 |

- **决策优先级（`AstrologianPolicy` / `AstrologianGcdRules` / `AstrologianOgcdRules`）**：脱战 `ResolverLane.Pull` 空手预抽星极抽卡；命运之轮提交后短暂等待首次生效→ 倒计时 `<= 1.5s` 预读落陷凶星 → 死而不僵最高优先急救 → 紧急治疗 GCD → 常规治疗 GCD → 输出 GCD（`dot-primary` → `dot-secondary` → `gravity`（2+ 目标）→ `filler` → `dot-movement`）→ 空闲 oGCD（`AllowIdleOgcd`）；oGCD lane 优先治疗/减伤能力技，空余插槽执行 `divination` → `potion` → `lightspeed` → `play-offensive-card` → `oracle` → `lord-of-crowns` → `stellar-detonation` → `draw` → `earthly-star`。
- **命运之轮**：仅在自身最近一次提交仍待确认且尚未观察到自身效果时等待，最长 1200 毫秒。动作确认或自身施加的引导（`848`）、减伤（`849`）、持续治疗（`956`）任一出现后，按正常动画锁和可用窗口继续治疗、输出及减伤。手动开轮同样不会让循环等待整个引导结束。
- **标准化控制面命令**：`mit.party.collective_unconscious`、`mit.party.neutral_sect`、`mit.party.macrocosmos`、`mit.party.earthly_star`、`ast.detonate_star`、`mit.ally.exaltation`、`mit.ally.celestial_intersection`、`util.anti_kb`（均附完整 `CommandSpec`）。
- **4 人本小怪经济与预设（`DungeonTrashQuery` + `MotionStateTracker`）**：默认开启「道中留爆发」（`dungeon-save-burst`），4 人本非 Boss 小怪波次进入残血收尾（`IsDyingPack()`）时保留占卜、光速、地星与低余量焚灼（单目标 `<= 25%` 或群体平均 `<= 30%`）；高难、团本、Boss 与训练假人自动放行。设置读取全量经 `SettingQuery.ReadBoolOrDefault` 安全回退，并配备 `preset.high_end`（`heal=false, dungeon-save-burst=false, divination_star=false`）与 `preset.dungeon`（`heal=true, dungeon-save-burst=true, divination_star=false, potion=false`）双预设。
- **地星**：所有放置均以射程内当前敌人的脚下为落点，无有效目标时跳过。「占卜地星」（`divination_star`）默认关闭。关闭时，目标为小怪须等玩家经 `MotionStateTracker`（`IsSettled(frame, 1_000)`）与连续静止计时确认站稳（1.5 秒）后才可放置，再次移动则重新计时。小怪移动或切换目标不重置计时，首领、高难、训练假人与占卜联动预放不受限制。普通模式下治疗和输出仅可在巨星阶段自动引爆，急救和终战也不例外。开启后仅在允许爆发时，争取在预计占卜前 10 秒预放，常规起手约倒数 5.5 秒，无倒计时则在战斗中尽早放置。预放失败不推迟占卜。绑定期间不主动引爆，地星在放置约 20 秒后自然爆炸。AI 热键「引爆地星」（`ast.detonate_star`，默认 Ctrl+Alt+5）可在小地星和巨星两个阶段主动引爆，倒计时及脱战时也可使用，场上没有地星时无动作。
- **时间轴字段**：占星量谱在 `jobGauge` 中使用 `card1`、`card2`、`card3`、`crownCard`（`0..8`）与 `activeDraw`（`0=Astral, 1=Umbral`）。

## 无头基准快照（Release x64 `eval-acr`，seeds=1,2,3）

| 场景 | Mode | rPPS | Contrib | Supp% | GcdCpm | Failed |
|---|---|---:|---:|---:|---:|---:|
| `free-390` | reactive | `186.73` (base `186.33`) | `84552` (base `84384`) | `30.7%` | `24.0` | `0` |
| `lindwurm` | timeline | `187.70` (base `187.29`) | `82615` (base `82447`) | `30.7%` | `23.9` | `0` |
| `m1s` | timeline | `184.66` (base `184.29`) | `110258` (base `110049`) | `29.3%` | `24.0` | `0` |
| `m2s` | timeline | `189.43` (base `188.24`) | `117522` (base `116824`) | `22.8%` | `21.5` | `0` |
| `m3s` | timeline | `184.96` (base `184.58`) | `134289` (base `134029`) | `28.8%` | `24.1` | `0` |
| `aoe-3target` | reactive | `311.41` (base `287.76`) | `41796` (base `38737`) | `29.3%` | `24.0` | `0` |
| **Default Mean** | — | **`207.49`** (`+4.41` / `+2.17%`) | **`95175.0`** (`+763.4` / `+0.81%`) | **`28.58%`** (`-0.07pp`) | — | **`0`** |
| **Stress Mean (4 场景)** | reactive | **`184.68`** (`+0.09` / `+0.05%`) | **`59085.5`** (`+34.7` / `+0.06%`) | **`26.60%`** (`-0.05pp`) | — | **`0`** |

- **`audit-acr --scenario free-390 --horizon-sec 150 --potion true --grid`**：`rPPS 200.74`（base `200.20`，`+0.54`），`speed2000` `215.15`（`+14.25`），`aoe-3target` `323.43`（`+24.62`），`GRID 20/20 PASS`（`Failed = 0`）。

## 无头回归门禁（`AstrologianStrategyBenchmarkTests`）

| 场景 | 焚灼覆盖率 | rPPS 下限 | 占卜/神谕/红王冠对齐 | 失败动作 / 过期神谕 |
|---|---:|---:|---:|---:|
| `free` (390s, reactive) | `>= 98%` | `>= 165.0` | `>= 95%` | `0 / 0` |
| `lindwurm` (390s, timeline) | `>= 90%` | `>= 165.0` | 神谕 `>= 95%` | `0 / 0` |
| `m1s` (515.9s, timeline) | `>= 96%` | `>= 160.0` | 神谕 `>= 95%` | `0 / 0` |
| `m2s` (573.3s, timeline, 双目标) | `>= 90%` | `>= 170.0` | 正向 `PartyBuffDamage` | `0 / 0` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.AstrologianAI/AEAssist.ACR.AstrologianAI.csproj -c Debug -p:Platform=x64
```

技能 ID、状态与等级按国服 7.58 客户端数据核对。
