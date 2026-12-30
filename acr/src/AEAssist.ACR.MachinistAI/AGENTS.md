# AEAssist.ACR.MachinistAI — 机工士包

产物 `Output/<配置>/ACR/MachinistAI/MachinistAI.dll`；1–100 级 PvE 单体与 AoE ACR，`PackageId = "AEAssist.ACR.MachinistAI"`，`RotationId = "ai.mch"`。对宿主 DLL 一律 `Private=false`，职业事实与动作目录（`MachinistJobFacts`、`MachinistActions`）取自宿主 `src/AEAssist4.Jobs/Machinist/`。循环细节与边界见 [`machinist-baseline.md`](../../docs/ai-acr/machinist-baseline.md)。

## 直属类型

- `MachinistPackageEntry`：`IRoutinePackage` 入口，装配动作目录、标准控件、热键、调试面板与生命周期。
- `MachinistPolicy`：装配会话缓存、AoE 建议复核（`AoeTargetingHelper.TryResolveAdvice`）、`GcdForecastMemo` 前瞻与 `PriorityPhase` 规则链调度；`PreviewGcd` 对 `MachinistTargeting.PreviewFrame` 保持纯函数无副作用，维护野火晚插等待、五步贪心充能预泄与可打时长扩展。
- `MachinistTracker`：跨帧追踪相对爆发锚点、野火单次配对与尾段防重开、死亡重置、整备过渡、倒计时取消与过热尾发。先刷新时间轴，再观测当前帧。
- `MachinistMicroRollout`（含 `MachinistMiniState`）与 `MachinistTuning`：在栈上模拟人偶调度、整备顺延和工具技回转，实战与离线评估共用 16 项参数。
- `MachinistQueenPlanner` 根据停手前、短暂接敌和回场首个插槽前的回电量安排自动召唤。
- `MachinistBarrelPlanner` 根据已知的停手、回场、爆发窗与复唱比较枪管加热的插槽，保护全金属、免费超荷与后续使用次数。
- `MachinistBurstForecast` 区分宿主当前许可和未来窗口预告，供野火留热、晚插和枪管加热顺延判断使用。
- `MachinistTargetTrend` 按对象观测首领与小型敌群的掉血，供缺少预告时复查终战留热和短命目标。仅保存数值，由 `MachinistTracker` 随会话、脱战和死亡重置。
- `MachinistOverdrive` 评估自然收尾、提前结算和共享复唱，保留野火配对插槽。
- `MachinistContext`（含 `MachinistAttackContext`、`MachinistQueenDispatch`、`MachinistSupportWindow`）：零分配只读栈上帧上下文，仅承载轻量帧核、目标与量谱，其余扇形覆盖、小怪健康度、团辅与四分流停手／退场／终战时间轴前瞻按需通过 `readonly` 属性延迟求值并复用 `FrameSliceMemo`。
- `MachinistGcdRules` / `MachinistOgcdRules`：`PriorityPhase<MachinistContext>[]` 分阶段零分配 GCD / oGCD 优先级规则表，包含防溢出人偶先于爆发药与枪管、野火配对超荷及三段连击先于安全掘地补满逻辑。
- `MachinistOpener`：倒计时预拉整备与归零首发，联动 `MachinistTracker` 倒计时取消保护并在进战后交回普通循环。
- `MachinistAoe`：当前目标方向 12 码扇形覆盖、自身毒菌 DoT 刷新，以及自动弩与单体过热弹回转能力技比较。
- `MachinistNoSplashFrame`：禁止溅射时借用当次源帧屏蔽范围伤害动作，为执行、整备与爆发前瞻提供统一动作视图。
- `MachinistConeCoverage`：单次扇形扫描的纯值结果（命中数、是否含主目标、第三目标毒菌剩余与缺口），供选招与选敌共用。
- `MachinistTargeting`（含 `PreviewFrame`）：在框架预过滤候选上复用下一发 GCD 预测与扇形/毒菌评分。
- `MachinistMitigation`：响应宿主 AoE 减伤请求，按减伤覆盖与动作状态选择策动或武装解除。
- `MachinistCommands`（`MachinistCommands.cs`）：统一控制面减伤、防击退与打断命名命令（`MitPartyTactician` / `MitPartyDismantle` / `UtilAntiKb` / `UtilInterrupt`）。
- `MachinistSettings` 管理野火目标限制、召唤电能和 `PresetHighEnd` / `PresetDungeon` 双预设。爆发、AoE、自动爆发药和道中留爆发从宿主战斗帧读取。选敌预览同步转发宿主的自动爆发药、自动真北与道中留爆发开关。

## 目录

| 目录 | 职责 |
|---|---|
| `Ui/` | `MachinistDebugPanel`（继承 `PriorityDebugPanelBase`）与冷路径指标快照 `MachinistDebugMetrics`（热量/电能进度条、过热/人偶/野火/钻头状态与近期决策轨迹） |
| `loc/` | 内嵌 `zh-CN.json` / `en.json` 控件与热键文案 |

## 验证

```powershell
dotnet build acr/AEAssist.ACR.sln -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.MachinistCombatRunTests -class AEAssist4.CombatRoutine.Tests.MachinistStrategyBenchmarkTests
```
