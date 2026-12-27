# 实施任务与验收：先证明缺口，再接管行为

这是实施清单（**22/22 已完成并归档，2026-12-28**）；完成状态以勾选、验收命令与最终读数为准，不以文档齐全代替实施验收。基线 `5d4c7085`；变更原则和指标定义见 [主设计 §8](design.md#8-怎样判定设计有效)。B、S 是两条可独立交付的线。B 不依赖搬目录；S 不依赖全职业升级。两线共用的只有预报 v1 的格式和样本。

> **迁移口径（2026-12-27 修订，优先于下文旧表述）：不为旧版本或旧布局保留兼容层，要改就全量迁移。** 内容资产必须一次迁完：运行时资产物理迁入 `data/packs/_official/{duties,timeline}/...`，迁移完成后删除旧 `data/duties/`、`acr/config/timelines/_baseline/` 以及运行时/发布/组装布局中的旧 `Duties/`、`Timelines/_baseline/`；宿主、校验器、作者工具、构建/打包、`verify`/`gate`/CI、测试、四个时间轴技能与文档统一切到包根。**双根读取、旧根回退、旧索引别名、“旧根仍须可读”“不在本清单中删除旧布局”不再作为验收条件；只搬样本或保留回退不视为迁移完成。** 受影响任务以重写后的 S2 为准。既有 B01/B04/B14 的旧二进制/旧仓库对照结论是已冻结的历史证据，不据此新增旧布局或旧版本兼容层。

## 0. 验收约定和命令字典

以下为 Windows PowerShell 5.1，仓库根执行。每项的“验收”引用这里的函数或原生命令，**逐条运行**。`Check` 必须在对应原生命令后立即执行；有错即停。`+` 标记的类或参数是该任务要先补的验收设施，不代表当前可运行。测试类传通配全名；核对每个类的实际执行总数大于 0、无故跳过为失败。`.agents/scripts/run-tests.ps1:98-121` 的定向模式只转交进程退出码，不能把命令返回 0 当作命中证明。

```powershell
$ErrorActionPreference = 'Stop'
$V = 'Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll'
$R = 'Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll'
$D = 'Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll'
$A = 'Output/Release/ACR'
$T = 'data/packs/_official/timeline' # S2 全量迁移后唯一时间轴根
$Out = 'artifacts/collaboration'
function Check { if ($LASTEXITCODE -ne 0) { throw "exit=$LASTEXITCODE" } }
function VerifyClass([string]$scope,[string]$name) {
    powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Configuration Release -Scope $scope -Class "*$name"
    Check
}
function HostCase([string]$name) { VerifyClass host $name }
function AcrCase([string]$name) { VerifyClass acr $name }
function BuildTool([string]$project) {
    dotnet build $project -c Release -p:Platform=x64
    Check
}
function ReplayGate {
    BuildTool 'tools/AEAssist4.CombatReplay'
    dotnet $R four-axis-bench --json
    Check
}
function Axis([string]$zone,[string]$id,[string]$job) {
    dotnet $V validate --level=all --encounter "$T/encounters/$zone/$id.encounter.json" --job "$T/jobs/$zone/ai.$job/$id.job.json" --acr-dir $A
    Check
}
function EvalJob([string]$job,[string]$run) {
    $base = "$Out/$job-base.json"
    $dest = "$Out/$job-$run.json"
    if (Test-Path $dest) { throw "choose a fresh run id: $dest" }
    $extra = @()
    if ($run -ne 'base') {
        if (!(Test-Path $base)) { throw "missing baseline: $base" }
        $extra = @('--compare',$base,'--fail-below-baseline')
    }
    dotnet $V eval-acr --job $job --acr-dir $A --suite all --seeds 1,2,3 --json $dest @extra
    Check
}
function FullGate {
    powershell -NoProfile -ExecutionPolicy Bypass -File tools/gate/gate-run.ps1 -Subset all -Tier full
    Check
}
```

**使用前提。** `Axis`、`EvalJob` 均先在对应版本执行 `BuildTool 'acr/AEAssist.ACR.sln'`，确认载入的包来自该次构建。基线和候选使用不同输出副本，基线报告只读。每次复测换新 run id。`eval-acr` 要求 `--job`、只有 `--compare` 加载成功才执行比较，且默认阈值允许均值小幅下降（`acr/tools/AEAssist4.Timeline.Validator/Program.cs:1288-1301`、`acr/tools/AEAssist4.Timeline.Validator/Validation/EvalAcrCommand.cs:162-171,240-258`）；还须用 B02 逐场比较。`--dir` 不是这里的 L1–L5；`four-axis-bench` 是固定内置场景，不会读取真实副本输入。禁用旧二进制、空输入或只看均值放行。

### 波次、互斥范围与放行责任

下表指定后续实施时的文件所有权，**不是本次已修改的文件**。统筹人先冻结输入和预期，独立验收人按任务原命令复跑。路径前缀 `Core` 指 `src/AEAssist4/Modules/`，`Acr` 指 `acr/src/`。同一目录有多个任务时串行交接，测试由对应功能负责人补充，验收人只读对照。共享配置、构建与 CI 只由集成人改动。

| 波次 | 主统筹冻结点 | 执行者互斥范围 | 独立复核与通过条件 |
|---|---|---|---|
| B01–B03、B02a | 固定版本、事件带与机会清单 | 评测：`acr/tools/AEAssist4.Timeline.Validator/Validation/`；夹具：`test/AEAssist4.HostTestKit/` 和宿主测试；职业用例：ACR 测试 | B01–B03、B02a 命令；A/A 一致，错误输入必被拦截 |
| B04–B10 | 先冻结 ABI、时钟和预检原因，再接管 | 契约：`src/AEAssist4.CombatRoutine.Contracts/`；宿主：`Core/CombatRoutine/`；空间：`Core/Mechanics/`、`Core/Movement/` 和机制纯库；流程：`Core/DutyFlow/` | 各项 HostCase、B08 跨职业与回放；无重复请求、错误放行或变更旧二进制语义 |
| B11–B15 | 分开确定性修正、职业新能力与独立实验 | BLM、SAM 各自包；公共原语由 `Acr/AEAssist4.ACR.Common/` 单一负责人维护；评测工具和模拟改动另行串行 | 各项 AcrCase、Axis、EvalJob 与全门禁；按真实机会比较，未验证不得扩大范围 |
| S0–S2 | 冻结身份清单，再验选择与安装，全量迁移并退役旧根 | 资产：`data/`、`tools/AEAssist4.DutyDataGen/`；轴：`acr/config/` 与 Validator；宿主：仓库与运行时路径 | S0–S2 命令、跨平台路由和 ZIP 回读；旧根删除后仅包根回读，全部运行时资产生成/读取等价 |

共同条件：构建 0 Error、0 Warning；按现行规格和 `acr/docs/ai-acr/acr-pitfalls.md` 核对反例。涉及 UI 时附双语文案与 `node tools/check-ui-copy.mjs`。涉及结构及契约时执行 `powershell -NoProfile -ExecutionPolicy Bypass -File docs/conventions/check-agents-chains.ps1`，核对架构、选敌、内容包/退役契约、作者指南及四项时间轴技能。不同波次涉及同一目录时，必须在上一项验收后再开始写入。

## 1. B 线：建立可信对照

- [x] **B01 冻结基线和样本。** 依赖：无。保存宿主、ACR、工具、数据版本与运行参数，留存原编译 v1/v2 包及其依赖，不用新引用重新编译。固定绝伊甸黑魔、M10S 武士、无轴副本、外部提示接管、旧包案例及合法取得的本地回放；缺真实输入标未验证。验收：`EvalJob blm base`、`EvalJob sam base`、`Axis ultimate fru blm`、`Axis savage m10s sam`、`ReplayGate`。核对套件、种子、阶段及报告非空；不一致重建基线，不修改预期来适应候选。
- [x] **B02 建立逐事件比较器和负对照。** 依赖：B01。在 ACR 工具侧复用回放与无头 harness，增加 `+CollaborationComparisonTests`，以 16ms、33ms、同毫秒双更新、帧抖动、后台阻塞与高延迟输入计算实际覆盖、误停、位置、分位数和分场差异。验收：`AcrCase CollaborationComparisonTests`。A/A 重放结果一致；人为增加一次受击、一次重复请求、缺一条输入或替换职业版本均须被判失败，不得由其他场景收益抵消。失败时后续只做影子观测。
- [x] **B02a 验证场景真正触发了目标分支。** 依赖：B02。给每个样本附主设计 §8.1 的预期机会和结果，按观察者标识区分“直接注入提示”和“生产感知到职业消费”。验收：`AcrCase CollaborationCoverageTests`（+）、`AcrCase BlackMageLiveAuditRegressionTests`、`HostCase IntentCommitmentP1BTests`。先用非木桩、真实有效机动提示的正例确认覆盖，再故意换成木桩、移除提示或撤销分支；即使 rPPS 不变，缺必需机会也必须拦下。无轴负例则必须命中降级。不接受只有合成注入而没有端到端样本的收益结论。此项是全部策略接管的共同前置。
- [x] **B03 固定现状反例。** 依赖：B01。给现有夹具增加持续解释器、选前/选后提示单次轮询、受限读条改选、暂停旁路竞争、错误候选提前写状态等对照。验收：`HostCase MovementClosedLoopPipelineTests`、`HostCase TargetPipelineFastSwitchTests`、`HostCase CombatSchedulerTests`、`AcrCase BlackMageCombatRunTests`。记录基线与目标差异，已通过的旧能力不重做。用可重复的输入输出证明缺口；未复现项不进入优化名单。

## 2. B 线：契约、同帧约束与影子观测

- [x] **B04 加法 ABI 与生命周期。** 依赖：B03。先增加 v3 只读视图、候选构建/受理通知、未来偏好注册与会话代理，不删除旧公开面。验证声明、清单和旧调用入口。验收：`HostCase ContractVersionHandshakeTests`、`HostCase ContractsAbiPhaseOneTests`、`HostCase WorldHintsTests`、`HostCase LegacyBinaryCollaborationTests`（+最后一类）。未重编 v1/v2 的选择、调用、重载、卸载一致；未标版本按 v1；超范围包在入口前拒绝；旧会话回调为零。失败先撤下 v3 包，不让旧宿主加载新能力。
- [x] **B05 保持执行顺序并共享请求配额。** 依赖：B03。框架更新序号、暂停机制请求合并、P5/P10/P11 发布与失效、排队保护和手操让权。验收：`HostCase MovementClosedLoopPipelineTests`、`HostCase UpdateRequestBudgetTests`（+）。同帧最多一次战斗请求和一次运动裁决，游戏拒绝、重入、跳帧、暂停转恢复、P10 新接敌锚点均覆盖；不阻断独立流程非战斗工作。失败关闭新接管，保留唯一请求保护。
- [x] **B06 同步阶段访问、HP 预报与早期策略。** 依赖：B05。实现单次阶段观测与原子发布，增加静态声明校验和旧监听兼容。验收：`HostCase TimelineDowntimeForecasterTests`、`HostCase TimelineInterpreterTests`、`HostCase TargetPipelineFastSwitchTests`、`HostCase PhaseForecastOrderingTests`（+）。真实多帧过阈值当帧可见，同名重入清旧策略，零偏移只派一次，失目标和暂停不重复推进，外部轮询计数不增。失败停用早期策略，保持旧调度。
- [x] **B07 预报投影和注解 v1。** 依赖：B04、B06。实现按对象/代次/来源的只读查询与旧提示映射，保留短期概率、分段停手、减伤归属；接入可选伴随文件及校验器，不依赖物理搬迁。验收：`HostCase IntentCommitmentP1BTests`、`HostCase StochasticAndSinkP3Tests`、`HostCase EncounterForecastFusionTests`（+）、`Axis ultimate fru blm`、`Axis savage m10s sam`。覆盖 5.5s 重叠、31→30s 唤醒、缺视界、溢出、哈希失配、错误槽位和同名多段。失败隔离注解，保留 v4 和现场提示。
- [x] **B08 分开当前运动约束与未来停步意图。** 依赖：B05、B07。接通纯驻留、实测停稳、起手等待、滑步与额外锁定；异步保鲜不随职业偏好停更。验收：`HostCase MechanicsHostWave2BFixesTests`、`HostCase WallCircleDispatchTests`、`HostCase MotionConstraintBoundaryTests`（+）、`ReplayGate`；另执行 `powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Project test/AEAssist4.Mechanics.Tests -Class '*WallCircleEscapeRegressionTests'`。比较 100/101ms 边界、强制逃生、连续两秒行走、150/151ms 过期、贴墙下一波、暂停及 P11 手操。失败恢复原保守时限，不放宽护栏。
- [x] **B09 纯候选与事务化接受。** 依赖：B04、B08。先在隔离回放运行候选预检，不改变线上提交；通过后仅为试点启用。验收：`HostCase CombatSchedulerTests`、`HostCase SubmissionOutcomePairingTests`、`HostCase ResolverCandidateTransactionTests`（+）。逐项检查 0/1/3/4 项、跨 lane、所有候选无效、首选被环境拒绝、动画锁/资源等待、替换技、最终拒绝、受理通知异常、重复回执。没有副作用泄漏或额外请求；失败退至旧 handler。
- [x] **B10 验证动作方向与位移归属。** 依赖：B08、B09。按候选方向与所有锁向原因预检，关联位移受理、在途、落点核验及过期。验收：`HostCase ForbiddenFacingArcHostTests`、`HostCase MobilityLeaseIntegrationTests`、`HostCase FacingAndLandingTests`（+）、`ReplayGate`。多眼、反向凝视、非眼同向、薄冰叠加、自身与地面动作、滑行跨坑、队友换位、击退重叠、回执先于坐标均需覆盖。失败恢复原禁令与实时护栏；不改变默认角度。

## 3. B 线：职业试点与接管

- [x] **B11 黑魔确定性修正。** 依赖：B02、B03。先统一上下文与追踪器的停手来源，保留 FRU 脚本与团队分工。验收：`AcrCase BlackMageCombatRunTests`、`AcrCase BlackMageIntentCollabP1BTests`、`AcrCase BlackMageForecastBudgetTests`（+）、`EvalJob blm correction`。仅终战已知、冲突可撤销提示、无轴、窗口内、替换目标和被拒绝请求逐项对照。失败撤回该项，不动旧轴。
- [x] **B12 黑魔受限窗口接管。** 依赖：B09、B11。按 [黑魔试点](job-pilots.md) 合并窗口、显式储备与已有风险，补分支视界来源。验收：`AcrCase BlackMageForecastBudgetTests`、`AcrCase CollaborationComparisonTests`、`EvalJob blm candidate`、`Axis ultimate fru blm`。FRU 指令不漏，已知窗口减少误停或断条，未知不放宽，受理与效果分离。失败只退回旧预算。
- [x] **B13 武士有效射程、读条与脱离。** 依赖：B02、B10。按 [武士试点](job-pilots.md) 接入前瞻和排队冻结，保留身位重排、真北与分队减伤。验收：`AcrCase SamuraiCombatRunTests`、`AcrCase SamuraiStrategyBenchmarkTests`、`AcrCase SamuraiDisengageTests`（+）、`EvalJob sam candidate`、`Axis savage m10s sam`。覆盖同步等级、5/6/8/20 码两侧、可转火、剑气不足、无回场、危险落点；未通过禁用新序列。
- [x] **B14 性能、未迁移包和回滚演练。** 依赖：B12、B13。新增三候选、预报投影、预算重算专档和耗时比较，执行 `HostCase RuntimePerfGateTests`、`AcrCase CollaborationComparisonTests`、`FullGate`，另执行 `powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope all -AllTests -Configuration Release`。对照主设计 §8，包括赤魔、治疗、近战及旧 DLL；逐一关闭新增能力，旧行为可恢复。证据不全不得扩大范围。
- [x] **B15a 黑魔离线首步与后续价值实验。** 依赖：B14。按职业专题 §4.1 以最多三种首步、相同后续优先级和相同时间边界对照，短推演总上限 128 节点。验收：`AcrCase BlackMageContinuationTests`（+）、`dotnet $V audit-acr --job blm --acr-dir $A --grid --grid-suite all`、`EvalJob blm continuation`。必须复现窗口内领先、续演后落后的反例；逆序、截断、跨界生效及资源不足不误选。现有网格和评测只防回归，不证明续演被执行。失败保留原规则，不开启线上广义 DFS。
- [x] **B15b 独立职业实验。** 依赖：B14。黑魔双点、武士回返预留、默想或夜天分别开关；先补每跳收益、提前退出、引导防抖与实际位移证据。验收：`AcrCase CollaborationExperimentTests`（+）、`AcrCase CollaborationCoverageTests`、`AcrCase CollaborationComparisonTests`、`FullGate`。每次只改一个变量，记录已启用策略和触发次数，不能仅改运行标签。提前回场首个 GCD 不晚于未引导对照；手动默想不被取消。角度、RTT 和安全边距另需同输入真机记录。单项失败关闭单项。

### 必须随任务复跑的存量行为与新增反例

| 任务 | 实际复跑入口 | 不可省略的断言 |
|---|---|---|
| B06 | `HostCase PhaseForecastOrderingTests` | 同回调读旧事实并请求当前目标，只冻结选后 B；机制抑制时不提前派发 |
| B08 | `HostCase CasterTurretP0Tests`、`HostCase TurretP0V2SafetyTests`、`AcrCase FastMeleePositionalAndSafetyTests` | `test/AEAssist4.CombatRoutine.Tests/Mechanics/CasterTurretP0Tests.cs:155-176` 无下一发可信计划的原例保留 R2；另设已知可读、路径可行例。覆盖净余量 800ms、快照缓冲遮蔽 RTT、2900ms 不开天地人 |
| B08 | `HostCase MovementClosedLoopPipelineTests`、`HostCase MotionConstraintBoundaryTests` | 原 M2 不饿死接敌，180ms 到达提前解除，799/800/801ms 不续锁，真实移动不能被到期放行，StopFlush 超时单独测 |
| B09–B10 | `HostCase BmrWave1To4IntegrationTests`、`HostCase FacingAndLandingTests`、`HostCase MobilityLeaseIntegrationTests` | 必须走自动传感→接收槽→构弧→正式提交，比较双输入的实际时窗与最终并集；`FireAndForget` 未落地不重锚；旧包经上下文发布与撤销租约可见 |
| B11–B12 | `AcrCase BlackMageLiveAuditRegressionTests`、`AcrCase BlackMageForecastBudgetTests`、`AcrCase CollaborationCoverageTests` | 保留无计划且无先验时的保守断言；新增完整覆盖才放宽、视界为零、远期恢复不可提前抵扣、FRU 冰晶转火和队友偏好 |
| B13 | `AcrCase SamuraiDisengageTests`、`AcrCase CollaborationCoverageTests` | 移动 7y 的瞬发回返、过期不空等、追身位不误刹、同步等级、两次 800ms 动画锁与 20 剑气不能漏算 |

## 4. S 线：内容包独立验收

- [x] **S0a 全量资产对账和野外激活验证。** 依赖：无。按内容专题 §2.1 输出逐文件去向及真实激活对照。验收：`HostCase ContentActivationParityTests`（+）、`python acr/config/timelines/tools/audit_pos_matrix.py --slug m10s`。复核 `dsr ↔ dsw2` 别名、未同名预设、八类之外条目、野外 DataId 输入至脚本响应和离场释放、位置规划证据与工具仍可用。辅助方法单测不代替常规切换入口。**最终边界**：S2 后 overworld 195 文件（`overworld.json` + 194 `.cs`）物理位于 `duties/overworld/` 但不入 `pack.json`、不经条目解析；真实激活未验证，不保留旧根读取，也不宣称已验证。
- [x] **S0 双根逻辑索引（历史）；最终改为全量 bundle 索引。** 依赖：S0a。验收：`BuildTool 'tools/AEAssist4.DutyDataGen'`、`dotnet $D validate-pack --pack data/packs/_official`；`dotnet $D index --pack data/packs/_official`，两次生成索引字节一致；`HostCase ContentPackResolutionTests`（+）。同源冲突与路径越界须失败，不同 `sourceId` 同名同哈希并存（校验/核心）；1062 步骤和超时、M10S 各职业和 FRU 分支无缺失。**最终状态**：S0 的“双根、不搬文件、失败继续读原根”未保留；S2 后全部 2446 条 `root=bundle`，旧根/旧别名/回退删除，错误绑定或旧根条目硬失败。
- [x] **S1 角色校验、编辑、部署和回滚（生命周期核心）。** 依赖：S0；预报集成依赖 B07。验收：`HostCase ContentPackLifecycleTests`（+）、`HostCase ContentPackResolutionTests`、`dotnet $V validate --level=all --pack data/packs/_official`（+）。测试安装中断、未授权、撤销、升级冲突、卸载保稿、自定义根保存→重启、临时回放覆写；对两个试点所有职业轴逐对跑 `Axis` 并比对阶段、事件、队位和确认。失败恢复上一完整快照，不回写原包。**最终状态**：`ContentPackLifecycleService` 为可测试核心，生产无调用方、运行时只加载 `_official`，用户包授权/生命周期 UI 未接（未验证）；`EncounterTimelineRepositoryTests` 等 v1 旧仓库测试随安装器退役删除。
- [x] **S1a 增量路由与跨平台独立复核。** 依赖：S1。先接入增量分类和校验路径，再验收 `HostCase EncounterTimelineLoaderTests`、`HostCase ContentPackLifecycleTests`、`HostCase ContentPackIncrementalRouteTests`；Windows 用 `powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1`，Linux 用 `node .agents/scripts/verify.mjs`。分别验证仅改 `data/packs/**`（索引/预报/轴）与作者规划源 `acr/config/timelines/{tools,plans}` 时实际执行的检查名（`test-verify-routes.mjs` 9 样本 PASS）；对照 `gate.yml` 和 `linux-headless.yml` 两条 CI 的输入与报告。**最终状态**：旧 v1 仓库安装、第三方候选与旧根回退随 S2 退役不再验收；候选只来自官方包（`jobAxis` 按 `acrId`+`territoryId` + 未被覆盖的 `encounterAxis`，`Name`=文件 stem、内部来源 `_baseline`），哈希错拒绝、撤权不混编（核心）；两条 CI 仅静态修改、未实际运行（Linux/CI 未跑），跨侧报告绑定对账未实现。
- [x] **S2 全量物理迁移与旧根退役（无旧版本/旧布局兼容）。** 依赖：S1a。**本项取代原“可选物理落位、保留旧路径只读回退、失败退回双根、不在本清单中删除旧布局”口径；此前 116 条 bundle 过渡切片只作中间证据，不视为本项完成。** 已确认执行全量迁移：旧根下全部运行时资产迁入 `data/packs/_official/{duties,timeline}/...`（`data/duties/` 的 manifest/metadata、scripts、flows、flow-scripts、strategies、waymarks、deepdungeon、quest-battles、overworld；`acr/config/timelines/_baseline/` 的 encounters、jobs、i18n/game-dict、timeline-repo.json）。`overworld` 文件随 `duties` 物理迁入 pack 并保持既有按目录读取（仍不进入 pack 索引；其真实激活验活仍为既有未验证边界，不声称已验证）；`guides`/`plans`/`reports`/`fights.*` 等离线作者资产移到 `acr/config/timelines/` 作者源根并更新全部引用。删除旧 `data/duties/`、`acr/config/timelines/_baseline/` 及运行时/发布/组装布局中的旧 `Duties/`、`Timelines/_baseline/`；索引只使用 `bundle` 包根（全部条目 `root=bundle`、`path=duties|timeline/...`），移除 `duties`/`timeline` 旧根别名、旧根回退、双根解析与相关测试/开关（`ContentPackLegacyLookup`/`LegacyFallback` 等删除）。宿主（`ContentPacks`/`EncounterHost`/`EncounterTimelineLoader`/`DutyFlow`/`CombatReplay`/`RuntimePathLayout` 仅 Packs/`App`/`CoreEntry`）、工具（DutyDataGen `index`/`validate-pack`、Timeline.Validator `validate --pack`、词典同步、`stage-dev-timelines.ps1`、`build-release.bat`、打包脚本、`package-studio-tools.ps1`、`verify.ps1`/`verify.mjs`、`gate-run.ps1`/CI）与四个时间轴技能同步切换；不再保留旧根回退测试。**Studio 与旧安装器：** Studio 改接 Packs 包布局（宿主指针 `packsDir`/`bundledPacksDir`、CLI `--packs-dir`/`--bundled-packs-dir`，按 `<packsRoot>/<packId>/timeline/...` 发现/保存，`_official` 只读）；退役旧 v1 时间轴仓库安装器（`TimelineRepositoryService/Installer/UrlResolver/SourceEntry`、UI 页签、设置、测试）与外部 ACR v1 仓库安装器（`AcrRepositoryService/AcrPackageInstaller/AcrRepository*`、UI 页签、设置、测试），保留内置/用户 `ACR/` 目录加载与 `templates/ExternalAcr`。验收：`HostCase ContentPackDistributionTests`（+ 全量迁移/旧根不存在/仅包根回读/无源码依赖）、`ContentPackResolutionTests`、`ContentActivationParityTests`、`ContentPackLifecycleTests`、`RuntimePathLayoutTests`、`EncounterTimelineLoaderTests`、`FullGate`、`cmd /c build-release.bat full`、`powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope all -AllTests -Configuration Release`；解压/隔离运行根在无旧根、无源码目录下回读全部角色与 M10S/FRU/1062 试点；索引两次字节一致（2446 条全 bundle）；隔离副本 `gate-run.ps1 -Subset auto -Tier quick` 放入错误绑定非零并指向条目、恢复后通过；`git grep` 无运行时/构建/门禁旧根硬编码；文档/AGENTS/技能同步。失败直接修复迁移或明确停用，不再退回双根/旧根兼容。**最终验收（2026-12-28）**：`verify.ps1 -Configuration Release -Scope all -AllTests` exit 0/316s/9152 用例 0 failed（host 4307/native 80/ACR 4261/mechanics 335/dutyflow 114/dutydatagen 55）；`gate-run.ps1 -Tier full` 18/18 步 exit 0（Benchmark gate 40/40、24 个 `*decisions` 0.00256）；`build-release.bat full` exit 0/44.1s、`Output/Release` 仅 `Packs/_official`（2660 files）、`AEAssist4.zip` 2746 files/14.24 MB、readback 2446 条全 `root=bundle`、Studio tools zip 25.82 MB/181 files；最终读数亦见 [release-baseline](../../../../docs/combat-routine-release-baseline.md) 与 `artifacts/handoff/s2-full-docs.md`。

## 5. 归档前追踪

| 增量 | 至少需要的任务 |
|---|---|
| [框架顺序](specs/framework-frame-update-pipeline/spec.md)、[调度](specs/combat-routine-scheduling/spec.md) | B03、B05、B08–B10 |
| [执行窗口](specs/combat-routine-execution-windows/spec.md) | B03、B08–B10 |
| [加载](specs/combat-routine-rotation-loading/spec.md)、[快照](specs/combat-routine-combat-snapshot/spec.md) | B04、B07、B14 |
| [副本轴](specs/combat-routine-encounter-timeline/spec.md)、[职业轴](specs/combat-routine-trigger-timeline/spec.md)、[预报](specs/combat-routine-encounter-forecast/spec.md) | B06–B07、S1 |
| [Resolver](specs/combat-routine-resolver-pipeline/spec.md)、[意图](specs/combat-routine-rotation-intent-plan/spec.md) | B04、B08–B10 |
| [黑魔](specs/combat-routine-blm-reliability/spec.md)、[武士](specs/combat-routine-sam-reliability/spec.md) | B01–B03（含 B02a）、B11–B14、B15a/B15b |
| [内容包](specs/content-pack-layout/spec.md) | S0a、S0、S1、S1a、S2（全量迁移与旧根退役） |

每项记录版本、命令、实际匹配数量、逐场结论、失败反例及回滚结果。可选实验未通过时记录禁用结论。本变更已归档（2026-12-28）；未实施且仍需探索的项（如 overworld 激活验证、用户 pack 授权/生命周期 UI 接入、Linux/CI/真机实跑、Studio 浏览器冒烟）保留为边界，不宣称完成。
