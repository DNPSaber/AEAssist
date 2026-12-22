# CombatRoutine 发布与客户端基线

## 支持范围

- **Contracts ABI 版本握手**：`CombatRoutineContractVersion`（`Current = 2`、`MinSupported = 1`）与 `[assembly: CombatRoutinePackage(..., ContractVersion = ...)]`。宿主加载包时校验版本兼容性，不兼容即拒绝加载；Contracts 程序集始终由宿主默认加载上下文提供，保证类型身份唯一。
- **ACR 信任模型**：仓库与发布流程控制的同进程受信任内部 DLL，不做安全沙箱、签名或程序集黑名单。
- **生产 ACR identity**（23 个）：
  - 防护职能：骑士 `AEAssist.ACR.PaladinAI::ai.pld`、战士 `AEAssist.ACR.WarriorAI::ai.war`、暗黑骑士 `AEAssist.ACR.DarkKnightAI::ai.drk`、绝枪战士 `AEAssist.ACR.GunbreakerAI::ai.gnb`
  - 治疗职能：白魔法师 `AEAssist.ACR.WhiteMageAI::ai.whm`、学者 `AEAssist.ACR.ScholarAI::ai.sch`、占星术士 `AEAssist.ACR.AstrologianAI::ai.ast`、贤者 `AEAssist.ACR.SageAI::ai.sge`
  - 近战输出：武僧 `AEAssist.ACR.MonkAI::ai.mnk`、龙骑士 `AEAssist.ACR.DragoonAI::ai.drg`、忍者 `AEAssist.ACR.NinjaAI::ai.nin`、武士 `AEAssist.ACR.SamuraiAI::ai.sam`、钐镰客 `AEAssist.ACR.ReaperAI::ai.rpr`、蝰蛇剑士 `AEAssist.ACR.ViperAI::ai.vpr`
  - 远程物理：吟游诗人 `AEAssist.ACR.BardAI::ai.bard`、机工士 `AEAssist.ACR.MachinistAI::ai.mch`、舞者 `AEAssist.ACR.DancerAI::ai.dnc`
  - 远程魔法：黑魔法师 `AEAssist.ACR.BlackMageAI::ai.blm`、召唤师 `AEAssist.ACR.SummonerAI::ai.smn`、赤魔法师 `AEAssist.ACR.RedMageAI::ai.rdm`、绘灵法师 `AEAssist.ACR.PictomancerAI::ai.pct`
  - 设限特职：青魔法师 `AEAssist.ACR.BlueMageAI::ai.blu`、驯兽师 `AEAssist.ACR.BeastmasterAI::ai.bst`
- **游戏客户端**：Dawntrail 7.x，等级同步 1–100，动作与状态数据以当前客户端为准。
- **运行环境**：Windows 10+ x64、.NET 10 SDK、XIVLauncherCN / Dalamud dev API（`%AppData%\XIVLauncherCN\addon\Hooks\dev\`）。

## 发布门禁

仓库为单仓双根（宿主 `AEAssist4.sln`、ACR `acr/AEAssist.ACR.sln`），构建顺序**先宿主、后 ACR**，配置仅 `Debug` / `Release`，平台固定 `x64`。

```powershell
# 1) 宿主整体重建（-t:Rebuild 确保分析器与源生成器全量运行）
dotnet build AEAssist4.sln -c Release -p:Platform=x64 -t:Rebuild

# 2) ACR 半边重建（包输出到 Output/<配置>/ACR/<目录名>/）
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64 -t:Rebuild

# 3) 宿主与 ACR 自动化测试（-p:Platform=x64 必填，使用 in-process runner）
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -automated -noColor
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -class AEAssist4.CombatRoutine.Tests.RuntimePerfGateTests -automated -noColor
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor

# 4) 时间轴 schema v4 与 ACR 无头校验
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll --dir test/AEAssist4.Simulation/Schedules
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr=BardAI --duration-sec=10

# 5) 性能分配门禁（超基线阈值即 exit 1）
dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks

# 6) 职业无关模拟器校验（无头 / OpenGL 窗口）
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --headless-smoke
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --combat-smoke

# 7) 规格校验（需本地安装 openspec CLI）
openspec validate --all --strict
```

### 配置与重载约束

- **宿主与 ACR 配置必须一致**：`Output/<配置>/ACR/` 按配置分层，Release 宿主只读取 `Output/Release/ACR/`。配置不一致会导致包缺席或加载期契约成员不匹配。
- **修改 Contracts 需重载插件**：Core 与 Contracts 在插件加载时装配，仅点击「重载 ACR」不会刷新已加载的 Contracts，需在 `/xlplugins` 中重新加载插件。
- **发布目录约束**：每个 ACR 包位于 `Output/<配置>/ACR/<目录名>/<目录名>.dll`（目录名等于入口程序集名，同目录放必要私有依赖），不得包含 `AEAssist4.CombatRoutine.Contracts.dll` 或 `AEAssist4.Jobs.dll`。
- **break-before-make 重载**：候选目录校验或容量失败时撤掉该候选全部资源，本轮该目录缺席，不保留旧 publication。

### 性能门禁口径

`AEAssist4.CombatRoutine.Benchmarks` 对比 `acr/test/AEAssist4.CombatRoutine.Benchmarks/Assets/benchmark-baseline.json` 的每档 `B/frame`：任一档同时超过相对 `+20%` 且绝对 `+0.05 B/frame` 时返回退出码 1；基线文件缺失同样返回 1。`cap <= 32` 的零分配档位在测量窗口内不允许触发任何 GC（`Gen0 == 0 && Gen1 == 0 && Gen2 == 0`），其余档位不允许触发 `Gen2` GC。门禁只比较分配量与 GC 代次、不比较耗时。有意的分配变动需显式运行 `--update-baseline` 并随代码提交。

宿主侧另由 `RuntimePerfGateTests`（`Perf & GC gate`）守卫核心热路径零分配、快照/IPC 调用次数复杂度与可回收 ALC 卸载。

## 动画锁读数

`WORLD lock` 探针记录每次动作提交后的 `peak`（期间 `ActionManager.AnimationLock` 最大值）与 `spanMs`（非零跨度）。两次真机样本（195 s / 347 次提交 / 20 动作；2026-11-23 `Log-2026112301.log`，205 s / 134 次提交 / 19 动作）实测：

- 全部测试动作 `peak` 落在 **582–593 ms**（2026-11-23 样本全域 588.95–592.96 ms），逐动作差异小于采样噪声。
- 实测双插中位延迟：GCD 后第一发 oGCD 139 ms、第二发 666 ms。
- 模拟世界 `SimulatedActionTiming.DefaultAnimationLockMs = 600` 与调度器 `ActionExecutionHost.WeaveLockBudgetMs = 600` 均为 0.6 s 建模档位，不设按动作分表；真机运行期 `AnimationLockMs` 由 `MemApiAction` 直接读取 `ActionManager.AnimationLock`。

## CI

PR 提交检查独立运行：`.github/workflows/commit-messages.yml` 在 GitHub 托管的 Ubuntu 上检查[提交规范](../CONTRIBUTING.md)并运行更新日志测试，无需 Dalamud。

构建门禁流水线为 `.github/workflows/gate.yml`（仅支持 `workflow_dispatch` 手动触发，未配置 `push`/`pull_request` 自动触发；日常门禁在本地运行 `tools/gate/gate-run.ps1` 或 `.agents/scripts/verify.ps1 -Full`），拆分为 `host` 与 `acr` 两个独立 job，均运行在自建 runner `[self-hosted, windows, x64, dalamud-dev]`，所有 `run` 步骤显式指定 `shell: powershell`（Windows PowerShell 5.1）。

| job | 步骤名 | 执行命令 / 口径 |
|---|---|---|
| `host` | `Verify Dalamud dev assemblies` | 检查 `%AppData%\XIVLauncherCN\addon\Hooks\dev`（或 `DALAMUD_HOME`）存在 `Dalamud.dll`、`Lumina.dll`、`Dalamud.Bindings.ImGui.dll` |
| `host` | `Build host` | `dotnet build AEAssist4.sln -c Release -p:Platform=x64 -t:Rebuild` |
| `host` | `Test host` | `dotnet test test/AEAssist4.CombatRoutine.Tests -c Release -p:Platform=x64 --no-build` |
| `host` | `Perf & GC gate` | `dotnet test test/AEAssist4.CombatRoutine.Tests -c Release -p:Platform=x64 --no-build --filter FullyQualifiedName~RuntimePerfGateTests` |
| `acr` | `Verify Dalamud dev assemblies` | 同上 |
| `acr` | `Build host` | `dotnet build AEAssist4.sln -c Release -p:Platform=x64 -t:Rebuild` |
| `acr` | `Build ACR` | `dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64 -t:Rebuild` |
| `acr` | `Timeline schema verify` | `dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll --dir test/AEAssist4.Simulation/Schedules` |
| `acr` | `Test ACR` | `dotnet test acr/test/AEAssist4.CombatRoutine.AcrTests -c Release -p:Platform=x64 --no-build` |
| `acr` | `Verify ACR` | `dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr=BardAI --duration-sec=10` |
| `acr` | `Benchmark gate` | `dotnet run --project acr/test/AEAssist4.CombatRoutine.Benchmarks -c Release -p:Platform=x64 --no-build -- --output artifacts/CombatRoutineBenchmarks` |
| `acr` | `Upload benchmark report` | `if: always()` 上传 `artifacts/CombatRoutineBenchmarks` |

未进 CI 的两项：
- `--combat-smoke` 需要 OpenGL 窗口环境，本地验证；无头健康校验可用 `--headless-smoke`。
- `openspec validate --all --strict` 依赖外部 CLI，本地执行。

### 本地等价脚本（`tools/gate/gate-run.ps1`）

本地开发机若遇到 VSTest testhost 权限受限（`Win32Exception (5)`）或 `%TEMP%` 不可写，使用 `tools/gate/gate-run.ps1`：

- 将 `$env:TEMP` / `$env:TMP` 重定向至 `.tmp\ae4test`。
- 测试套件直接运行 xUnit v3 in-process runner（`dotnet bin/x64/Release/<工程>.dll -automated -noColor`），绕过 testhost 与沙箱 apphost 限制。
- 通过 `-Subset host|acr|all`（默认 `all`）选择宿主、ACR 或全量；`-Tier quick|perf|std|full`（默认 `std`）分级：`quick` 仅构建与第一组并行验证（跳过 `Verify ACR`、`Perf & GC gate` 与 `Benchmark gate`）；`perf` 构建后直接运行 `Perf & GC gate` 与权威全量 `Benchmark gate`（`10000`/`100000` 帧），跳过全量单元测试与 `Verify ACR`；`std` 与 `full` 在 `quick` 基础上追加 `Verify ACR`、`Perf & GC gate` 与权威全量 `Benchmark gate`（`10000`/`100000` 帧）。
- 构建完成后按依赖分组执行：`Timeline schema verify`、`Test ACR`、`Test host` 并行跑完后，再按 `-Tier` 依次执行 `Verify ACR`、`Perf & GC gate` 与 `Benchmark gate`（不包含 `--headless-smoke`，需单独执行）。
