# 机制避险坐标复现与验证手册

本手册规范机制避险排障后的测试写法、常见坑点与 Windows PowerShell 5.1 串行验证命令。

## 1. 回归测试编写规范

只写**业务行为测试**（输入真实场景 → 断言求解层级、目标点、是否等待、计划保活、推荐结果或命中计数），不测内部私有实现细节：

- **纯库几何 / 多波 / 护栏 / 轨迹回归**：放在 `test/AEAssist4.Mechanics.Tests/`，通过 `HybridAvoidanceSolver`、`TacticalPipelineKernel`、`SyncRealtimeGuard` 等公开 API 复现日志中的真实场地边界、玩家坐标、AoE 几何与相对时间戳。
- **宿主接线 / 受击追踪 / 提示推荐回归**：放在 `test/AEAssist4.CombatRoutine.Tests/Mechanics/HostMechanicsWiringTests.cs`（或对应专项测试类），覆盖双重载与真实快照结构。
- **成对正负例**：涉及过滤/豁免逻辑（如过滤友方宠物 Buff）时，必须同时断言「应该忽略的正例」与「绝不能误删的反例（如不可选中敌方辅助实体）」。

## 2. 高频构建与测试坑点

1. **直调 `TacticalPipelineKernel.Solve` 后喂给 `SyncRealtimeGuard`**
   - 内核本身不写入 `Epoch`、`Generation`、`InputSampledAtMs`（线上由 `AsyncTacticalComputeHost` 写入）。
   - 离线测试在调用 `guard.Evaluate(...)` 前必须手动补齐这三个头字段，否则会被护栏因纪元不匹配静默丢弃。
2. **Windows 下严禁并发运行多个 `dotnet build`**
   - 并发构建易触发 MSBuild `MSB4166` 子节点提前退出；所有构建与验证命令一律串行执行。
3. **`run-tests.ps1 -Class` / `verify.ps1 -Class` 传完整限定类名（FQCN）**
   - 传短类名可能匹配 `Total: 0` 而误以为通过；务必检查输出中的实际 `Total:` 计数并使用完整命名空间类名（如 `AEAssist4.CombatRoutine.Tests.Mechanics.HostMechanicsWiringTests`）。
4. **`AEAS0001` 与纯 ASCII 约束**
   - C# 代码与测试断言消息中禁止中文字面量（注释用中文）；`data/duties/scripts/` 下脚本保持纯 ASCII 且无 `TODO`。
5. **注意 `AEAssist4.Mechanics.Tests` 的产物路径**
   - DLL 位于 `test/AEAssist4.Mechanics.Tests/bin/x64/Debug/AEAssist4.Mechanics.Tests.dll`（不在 `Output/Debug/Tests/` 下）。

## 3. 按改动层分级的串行验证模板

```powershell
# ① 改动 src/AEAssist4.Mechanics/：构建并跑全量机制纯库测试
dotnet build test/AEAssist4.Mechanics.Tests -c Debug -p:Platform=x64
if ($LASTEXITCODE -eq 0) { powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/run-tests.ps1 -Dll test/AEAssist4.Mechanics.Tests/bin/x64/Debug/AEAssist4.Mechanics.Tests.dll }

# ② 改动 src/AEAssist4/Modules/Mechanics/：先编译并定向跑核心宿主测试类（确认 Total > 0）
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Project test/AEAssist4.CombatRoutine.Tests -Class AEAssist4.CombatRoutine.Tests.Mechanics.HostMechanicsWiringTests
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/run-tests.ps1 -Dll test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -Class AEAssist4.CombatRoutine.Tests.Mechanics.MechanicsAndMovementFixRegressionTests
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/run-tests.ps1 -Dll test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -Class AEAssist4.CombatRoutine.Tests.Hosting.AvoidancePipelineRegressionTests

# ③ 改动 data/duties/scripts/：执行全量副本脚本校验（含 Roslyn 编译与安全门）
dotnet build tools/AEAssist4.DutyDataGen -c Debug -p:Platform=x64
if ($LASTEXITCODE -eq 0) { dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/duties }

# ④ 收尾宿主全量快速回归
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -Fast
```

## 4. 新增坑点模板

发现新的通用构建/测试/验证陷阱时，直接追加到第 2 节：

```markdown
N. **<一句话坑点标题>**
   - <触发条件与典型报错/假象>
   - <正确做法>
```
