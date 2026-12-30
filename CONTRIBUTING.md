# 提交与更新日志

提交标题会进入插件的「更新日志」。用一句话说明**什么情况下，用户能看到什么变化**。例如 `fix(mch): 避免整备被低威力技能提前消耗`，不要写 `fix(mch): 修复一些问题`。实现原理、类名和测试经过写在正文，不会自动展示。

## 首次配置

需要 Git 和 Node.js 20+，无需 npm 安装。在仓库根先运行 `git config --show-origin --get core.hooksPath`、`git config --show-origin --get commit.template`，并检查 `.git/hooks/commit-msg`。如已有自定义配置，请保留原配置，把本仓库的检查接到已有 Hook 中。没有自定义配置时运行：

```powershell
git config --local core.hooksPath .githooks
git config --local commit.template .gitmessage
```

每个新克隆都需单独启用。启用 `.githooks` 后会同时挂载 `commit-msg`（提交信息检查）与 `pre-commit`（UI 文案检查）。Git 编辑器会载入模板；使用 `git commit -m` 也会检查。若 Git 客户端或 Windows 构建进程的 PATH 没有 Node，在能运行 Node 的终端执行 `git config --local aeassist.nodePath (node -p "process.execPath")`（PowerShell）。此路径只保存在本地，Node 移动后重新设置。使用非 Git 编辑器时，模板的 `#` 注释不用复制。

## 标题格式

`type(scope): 中文描述`，使用小写类型、单个小写范围、英文冒号和一个空格。破坏兼容的变化可写 `type(scope)!: 中文描述`，正文给出迁移方法。

| 类型 | 默认展示 |
| --- | --- |
| `feat` | 新增功能 |
| `improve`、`perf` | 功能优化，含性能改进 |
| `balance` | 职业调整，仅限职业缩写、`acr` 或 `jobs` |
| `fix` | 问题修复 |
| `refactor`、`docs`、`test`、`build`、`ci`、`chore`、`style` | 不展示 |

范围优先选最贴近用户的一个（也允许其他单个小写英文/数字/连字符范围，如 `macos`、`updater`；但旧别名如 `bard`、`target-selector` 不可用于新提交）：

- 功能：`ui`、`home`、`settings`、`core`、`loader`、`combat`、`acr`、`target`、`mitigation`、`timeline`、`automation`、`actions`、`jobs`、`online`、`mechanics`、`dutyflow`、`scripting`（用于自动添加中文模块前缀）。
- 职业：`pld war drk gnb`、`whm sch ast sge`、`mnk drg nin sam rpr vpr`、`brd mch dnc`、`blm smn rdm pct blu bst`。职业缩写优先归入「职业调整」，包括该职业的修复。
- 内部：`release build test ui-test ci dev debug tools bench gate workflow trainer repo docs simulator contracts analyzers`，默认不展示，即使类型是 `fix`。其他自定义范围若不希望进入日志，使用 `refactor`/`docs`/`chore` 等内部类型或写 `Release-Note: skip`。

## 覆盖展示文案

面向用户的公开提交（`feat`、`improve`、`perf`、`balance`、`fix` 且非内部范围）**必须**提供纯英文 `Release-Note-en:`，确保 Discord 英文频道与插件英文界面不含任何中文（不会调用大模型或翻译服务，英文缺失时不会回退显示中文）。

- **单条变更**：通常只需写中文标题 + 一行 `Release-Note-en:`（模块名或职业名由生成器自动添加）：

```text
fix(mch): 避免整备被低威力技能提前消耗

Release-Note-en: Prevent Reassemble from being consumed early by low-potency weaponskills.
```

- **多条变更**：一次提交有多个用户可感知的变化时，空一行后逐条成对写 `Release-Note:` 与 `Release-Note-en:`（替代标题）：

```text
feat(ui): 支持自定义主窗口悬浮图标大小

Release-Note: 可在设置中调整悬浮图标的大小。
Release-Note-en: Resize the floating icon in Settings.
Release-Note: 可一键恢复默认大小。
Release-Note-en: Reset the icon to its default size with one click.
```

显式说明也可以让内部改动进入日志，未指定公开类型时归入「功能优化」（职业优先）。不希望展示某次公开提交时，正文单独写 `Release-Note: skip`，不与其他说明并用。不要把内部路径、调试输出等放入展示文案。若历史版本有已合入但缺少英文的提交，可在 `tools/release-notes.seed.json` 的 `enOverrides` 中按完整中文条目补齐英文。

## 验证和发布

```powershell
node tools/check-commits.mjs --file <提交信息文件>
node tools/check-commits.mjs --range <起始完整SHA> <结束完整SHA>
node tools/generate-release-notes.mjs version.json --check
node tools/generate-release-notes.mjs version.json --check --bump patch
node --test tools/generate-release-notes.test.mjs
```

`--range` 检查起点之后到终点的每个非合并提交，两个 SHA 均为 40 位。PR 工作流检查同一区间，合并提交本身跳过，分支内的提交仍检查；Git 自动生成的 `Revert "..."` 标题放行且默认不展示（如需展示可补 `Release-Note:`）；压缩合并时最终标题和说明也应遵守规范。不要使用 `--no-verify` 绕过检查。

`--check` 预览当前待发布版本；只能看到已提交的改动。先提交功能，再运行发布脚本。发布预检要求完整 Git 历史，若待发布区间存在已合入的不规范提交会打印警告但不阻断发布，不要求重写过去版本。规则来源为 [commit-policy.mjs](tools/commit-policy.mjs)，发布流程与版本说明见[GitHub Releases 与自定义插件仓库](docs/github-release-and-custom-repo.md#版本号与主窗口更新日志)。

## UI 文案规范

新增或修改任何 `loc/*.json`（宿主、ACR 与模板）时，请一次写好简洁的玩家语言文案：

- 标签只写名称（不带句号/分号，中文 ≤ 30 字）；提示写清「效果 + 前置/跳过条件」（中文 ≤ 75 字，英文 ≤ 220 字符）；
- 禁用重复样板句、内部开发黑话及非统一术语（如「快捷键」「疾跑」「木人」「意念药」等）；
- 中英文键集合与占位符（`{0}`/`{1}`）必须严格一致。

提交前可手动运行 `node tools/check-ui-copy.mjs`（`.githooks/pre-commit` 与 PR CI 也会自动拦截）。完整规则、句式模板与正反例见 [docs/conventions/comments-and-i18n.md](docs/conventions/comments-and-i18n.md#ui-文案写作规范)。

## Issue 认领

- 在开放且无人负责的 Issue 下单独评论 `/assign`，可将自己设为负责人（避免多人重复开发）。
- 当前负责人单独评论 `/unassign` 可取消自己的认领，释放给其他贡献者接手。
- 该命令仅对 Issue 生效，不处理 PR 评论，也不支持代替他人认领或移除他人。
- 仓库会自动维护 `in-progress` 与 `pr-open` 状态标签：有人认领或存在关联的开放 PR（含 Draft）时自动加上 `in-progress`，关联非 Draft 开放 PR（正文含 `Closes/Fixes/Resolves #<编号>`）时自动加上 `pr-open`，全部释放或 Issue 关闭后自动移除。
