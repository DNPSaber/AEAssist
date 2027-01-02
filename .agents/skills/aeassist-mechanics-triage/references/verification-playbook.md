# 机制避险坐标复现与验证手册

本手册规范机制避险排障后的测试写法、常见坑点与 Windows PowerShell 5.1 串行验证命令。

## 1. 回归测试编写规范

只写**业务行为测试**（输入真实场景 → 断言求解层级、目标点、是否等待、计划保活、推荐结果或命中计数），不测内部私有实现细节：

- **纯库几何 / 多波 / 护栏 / 轨迹回归**：放在 `test/AEAssist4.Mechanics.Tests/`，通过 `HybridAvoidanceSolver`、`TacticalPipelineKernel`、`SyncRealtimeGuard` 等公开 API 复现日志中的真实场地边界、玩家坐标、AoE 几何与相对时间戳。
- **宿主接线 / 受击追踪 / 提示推荐回归**：放在 `test/AEAssist4.CombatRoutine.Tests/Mechanics/HostMechanicsWiringTests.cs`（或对应专项测试类），覆盖双重载与真实快照结构。
- **成对正负例**：涉及过滤/豁免逻辑（如过滤友方宠物 Buff）时，必须同时断言「应该忽略的正例」与「绝不能误删的反例（如不可选中敌方辅助实体）」。
- **共性修复双维度验证**：触发副本的真实坐标复现测试之外，凡上收至引擎/感知/基类组件/护栏的通用修复，须另补纯库或组件单元测试（成对覆盖新不变量与既有边界，如光束宽限防早删 vs 追踪波 `TetherId == 0u` 及时清理、接管态护栏告警 vs 非接管态静默）；同轮批修的同源脚本一并纳入 `DutyDataGen validate --duty <k1> --duty <k2>`；暂缓处理的高风险存量候选须在结论中列出清单与暂缓原因。

## 2. 高频构建与测试坑点

1. **直调 `TacticalPipelineKernel.Solve` 后喂给 `SyncRealtimeGuard`**
   - 内核本身不写入 `Epoch`、`Generation`、`InputSampledAtMs`（线上由 `AsyncTacticalComputeHost` 写入）。
   - 离线测试在调用 `guard.Evaluate(...)` 前必须手动补齐这三个头字段，否则会被护栏因纪元不匹配静默丢弃。
2. **Windows 下严禁并发运行多个 `dotnet build`**
   - 并发构建易触发 MSBuild `MSB4166` 子节点提前退出；所有构建与验证命令一律串行执行。
3. **`run-tests.ps1 -Class` / `verify.ps1 -Class` 传完整限定类名（FQCN）**
   - 传短类名可能匹配 `Total: 0` 而误以为通过；务必检查输出中的实际 `Total:` 计数并使用完整命名空间类名（如 `AEAssist4.CombatRoutine.Tests.Mechanics.HostMechanicsWiringTests`）。
4. **`AEAS0001` 与纯 ASCII 约束**
   - C# 代码与测试断言消息中禁止中文字面量（注释用中文）；`data/packs/_official/duties/*/scripts/` 下脚本保持纯 ASCII 且无 `TODO`。
5. **注意 `AEAssist4.Mechanics.Tests` 的产物路径**
   - DLL 位于 `test/AEAssist4.Mechanics.Tests/bin/x64/Release/AEAssist4.Mechanics.Tests.dll`（不在 `Output/Release/Tests/` 下）。
6. **新增副本脚本须同步计数断言、文档与 Release 分发目录**
   - 新增脚本后若不同步更新，会卡在 `DutyDataIntegrityRegressionTests` 失败、文档规模漂移，以及游戏仍加载旧版 `Output/Release/Packs/_official/`。
   - 同步更新 `test/AEAssist4.DutyDataGen.Tests/DutyDataIntegrityRegressionTests.cs` 中的硬编码脚本数断言（`Assert.Equal(N, scriptsProbed)`）与 `data/packs/AGENTS.md` 计数，执行 `DutyDataGen validate --data data/packs/_official --duty <key> --strict-warnings`（默认启用 SHA-256 磁盘缓存，多副本可重复传 `--duty` 或逗号分隔；仅怀疑缓存陈旧或发布前复核时加 `--no-script-cache`），重建索引 `DutyDataGen index --pack data/packs/_official`，并跑 `cmd /c build-release.bat host` 刷新 `Output/Release/Packs/_official/`。
7. **`HazardPrimitive` 是托管结构体，测试中不可 `stackalloc`**
   - 在测试代码中写 `stackalloc HazardPrimitive[N]` 会报 `CS0208`（无法获取托管类型的地址或大小）。
   - 改用数组分配 `new HazardPrimitive[N]`。
8. **Windows PowerShell 5.1 日志分析避开 `node -e` 双引号剥离与并发重命令**
   - PS 5.1 调用原生可执行文件时会剥离 `"`，导致 `node -e "..."` 报 JS `SyntaxError`；同时并发启动多个重型 PowerShell / `git grep` 任务易卡顿超时。
   - 临时分析脚本改用单引号 here-string 管道 `@' ... '@ | node`（或优先使用 `tools/combat-log-analyzer.mjs`），重型检索与构建命令串行执行。

## 3. 按改动层分级的串行验证模板

```powershell
# ① 改动 src/AEAssist4.Mechanics/：构建并跑全量机制纯库测试
dotnet build test/AEAssist4.Mechanics.Tests -c Release -p:Platform=x64
if ($LASTEXITCODE -eq 0) { powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/run-tests.ps1 -Dll test/AEAssist4.Mechanics.Tests/bin/x64/Release/AEAssist4.Mechanics.Tests.dll }

# ② 改动 src/AEAssist4/Modules/Mechanics/：先编译并定向跑核心宿主测试类（确认 Total > 0）
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Project test/AEAssist4.CombatRoutine.Tests -Class AEAssist4.CombatRoutine.Tests.Mechanics.HostMechanicsWiringTests
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/run-tests.ps1 -Dll test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -Class AEAssist4.CombatRoutine.Tests.Mechanics.MechanicsAndMovementFixRegressionTests
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/run-tests.ps1 -Dll test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -Class AEAssist4.CombatRoutine.Tests.Hosting.AvoidancePipelineRegressionTests

# ③ 改动 data/packs/_official/duties/*/scripts/：默认启用 SHA-256 磁盘缓存按副本校验（支持重复 --duty 或逗号分隔）；
#    仅排查缓存陈旧或发布前全量复核时加 --no-script-cache
dotnet build tools/AEAssist4.DutyDataGen -c Release -p:Platform=x64
if ($LASTEXITCODE -eq 0) { dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official --duty <key> --strict-warnings }
if ($LASTEXITCODE -eq 0) { dotnet build test/AEAssist4.DutyDataGen.Tests -c Release -p:Platform=x64 }
if ($LASTEXITCODE -eq 0) { powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/run-tests.ps1 -Dll test/AEAssist4.DutyDataGen.Tests/bin/x64/Release/AEAssist4.DutyDataGen.Tests.dll }
# 需供 Release 实战加载时，额外执行：cmd /c build-release.bat host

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
