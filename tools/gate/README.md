# Gate 门禁工具集（`tools/gate/`）

| 脚本 | 职责 |
|---|---|
| `gate-run.ps1` | 本地完整发布门禁（与 `.github/workflows/gate.yml` 同口径，支持 `-Subset host\|acr\|all\|auto`、`-Tier quick\|perf\|std\|full`、`-Changed`），详见 [docs/combat-routine-release-baseline.md](../../docs/combat-routine-release-baseline.md) |
| `check-powershell.ps1` | PowerShell AST 静态语法与变量遮蔽检查 |
| `test-verify-routes.mjs` | 校验 `.agents/scripts/verify.ps1` 与 `verify.mjs` 增量路由同构 |
| `Summarize-Gate.ps1` | 只读评测汇总器（见下节） |

## `Summarize-Gate.ps1`

只读汇总脚本：读取 `fflogs-benchmark --out` JSON 与 `eval kpi --json` JSON，输出 `gate-summary-v1` 机读报告，不重跑任何评测命令。

### 环境变量输入

脚本不设 `param` 块，便于通过 scriptblock 调用绕开未签名脚本执行策略：

- `GATE_BENCH`：逗号分隔的 benchmark JSON 路径
- `GATE_KPI`：`eval kpi` JSON 路径（可空）
- `GATE_OUT`：输出报告路径
- `GATE_NO_FAIL`：设为 `1` 时报告中仍记录 `exitCode` 与 `hardFailures`，但 `$global:GateExitCode` 置 `0`

### 硬项与退出码

- 硬项失败（`exitCode = 1`）：benchmark 存在 `rows[].ledgerClosed == false`；KPI 任一场景 `control-violations > 0`；KPI 任一场景 `dot-uptime < 0.95`（`status == "measured"`）。
- 输入文件缺失时以退出码 `2` 结束；无硬项失败时 `exitCode = 0`。
- `aiRatio` 与 `submission` 仅写入报告，不参与硬项判定。
- 在 scriptblock 中运行时结果写入 `$global:GateExitCode`，避免裸 `exit` 终止调用方 shell。

### 调用示例

```powershell
$env:GATE_BENCH = '.tmp\m2s-base.json'
$env:GATE_KPI   = 'artifacts\reports\kpi\ci.json'
$env:GATE_OUT   = 'artifacts\reports\gate\gate-summary.json'
& ([scriptblock]::Create((Get-Content tools\gate\Summarize-Gate.ps1 -Raw -Encoding UTF8)))
```
