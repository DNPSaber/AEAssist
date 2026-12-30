# ACR 发布与门禁基线

ACR 半边（`acr/AEAssist.ACR.sln`）的构建、测试与数据门禁。宿主侧门禁与共同前提（客户端版本、Contracts ABI 信任模型、配置一致性）见 `../../docs/combat-routine-release-baseline.md`。

## 构建顺序

ACR 工程通过 `ProjectReference` 依赖宿主公共工程（宿主程序集 `Private=false`），配置仅包含 `Debug` / `Release`（平台 `x64`）。ACR 包输出到 `Output/<配置>/ACR/<包目录名>/<包目录名>.dll`，不随包复制宿主的 `AEAssist4.Jobs.dll`，工具输出到 `Output/Tools/`（与配置无关）。

```powershell
# 直接构建 ACR（经 ProjectReference 自动编译所需宿主工程；干净重建/警告基线加 -t:Rebuild）
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64 -p:GenerateTimelineApiDocs=false
```

## CI 门禁流水线（`.github/workflows/gate.yml` `acr` job）

`.github/workflows/gate.yml` 支持 `workflow_dispatch` 输入 `subset`（`all|host|acr`，默认 `all`）与 `rebuild`（`true|false`，默认 `false`）。`acr` job 按以下顺序执行：

| 步骤 | CI 命令（`gate.yml`） | 判定 |
|---|---|---|
| Build ACR | `dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64 -p:GenerateTimelineApiDocs=false`（`rebuild=true` 时加 `-t:Rebuild`） | 0 error |
| Export timeline API docs | `dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll export-api --acr-dir Output/Release/ACR` | 单次批量导出（满足 `AcrTests` 文档断言，自动跳过 `BaseClassAI`） |
| Timeline sync overrides check | `python acr/config/timelines/tools/apply-sync-overrides.py --check` | 覆盖表与 Pack v2 副本轴一致 |
| Timeline sync override tests | `python acr/config/timelines/tools/test_apply_sync_overrides.py` | 脚本单测通过 |
| Timeline audit legacy tests | `python acr/config/timelines/tools/test_audit_legacy.py` | 审计脚本单测通过 |
| Timeline pos-plan audit | `python acr/config/timelines/tools/audit_pos_matrix.py --slug m10s` | 位置矩阵规划源审计通过 |
| Timeline schema verify | `dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll --dir test/AEAssist4.Simulation/Schedules` | schema v4 校验通过 |
| Timeline content pack validate | `dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official` | Pack v2 索引 L1–L3、forecast 与轴绑定校验通过 |
| Test ACR | `powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/run-tests.ps1 -Dll acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll` | 分片并行全部通过 |
| Verify ACR | `dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr=BardAI --duration-sec=10` | 诗人包校验无告警 |
| Benchmark gate | `dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks` | 40 档每帧分配与 GC 代次达标 |

## 本机等价门禁（`tools/gate/gate-run.ps1 -Subset acr`）

日常本机验证统一跑 `tools/gate/gate-run.ps1 -Tier quick|perf|std|full -Subset acr|auto`（或 `-Changed` 自动按 `git diff` 增量路由；测试走 xUnit v3 in-process runner，并按依赖关系并行）：

1. **前置静态检查**：`check-powershell.ps1` 与 `check-ui-copy.mjs`（`-Subset auto` 下仅按改动文件触发）。
2. **构建**：`-Subset acr` 直接构建 `acr/AEAssist.ACR.sln -c Release -p:Platform=x64 -p:GenerateTimelineApiDocs=false`（跳过 `AEAssist4.sln` 与宿主布局门禁）；仅 `-Tier full` 或 `-Rebuild` 传 `-t:Rebuild`，`-Incremental`/`-NoBuild` 可显式覆盖。`-Subset auto` 在非 `full` 档检测到纯作者规划源 `acr/config/timelines/{tools,plans}/**` 改动时自动窄化为 `timeline-only`（产物已存在时跳过编译，仅跑 `Timeline.Validator --dir`、覆盖校验、规划源审计、两侧 pack 校验与 `*Baseline*,*Timeline*` 测试）；纯 `data/packs/**` 改动走 `content-pack-only`（两侧 pack 校验 + 规划源审计）。
3. **第一组并行**（仅依赖构建产物）：`Timeline schema verify`、`Timeline sync overrides`、`Timeline sync override tests`、`Timeline audit legacy tests`、`Timeline pos-plan audit`、`Timeline content pack validate`、`Test ACR`（`quick` 跳 `suite=slow`），以及 `std|full` 下的 `Verify ACR`。
4. **串行性能门禁**（`-Tier perf|std|full`）：`-Subset host|all` 运行宿主 `Perf & GC gate`；`-Subset acr|all` 运行权威全量 `Benchmark gate`（`10000`/`100000` 帧）。

- `-p:Platform=x64` 在构建与运行中不可省略，用于指向 `bin/x64/Release` 产物。

## 门禁数据与内容范围

- 职业能力档案与时间轴离线作者资产位于 `acr/config/`，见 `acr/config/README.md`；运行时官方内容包（Pack v2）位于 `data/packs/_official/`。
- ACR 入口包（23 个特职包 + `BaseClassAI`）、共享库 `AEAssist4.ACR.Common`、测试、时间轴校验器，以及 `acr/openspec/` 规格均随 `acr/` 管理。项目列表见 [ACR 半边](../README.md)。
- ACR 包仅通过 `InternalsVisibleTo("AEAssist4.CombatRoutine.AcrTests")` 向 ACR 测试暴露内部成员，对宿主对象一律经 `AEAssist4.HostTestKit` 公开面访问。
