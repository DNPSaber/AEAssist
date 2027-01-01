# GitHub Releases 与 Dalamud 自定义插件仓库

AEAssist4 作为标准 Dalamud 插件（`InternalName: AEAssist4`，`DalamudApiLevel: 15`）通过 GitHub Releases 与 Dalamud Custom Repository（规范见 `https://dalamud.dev/plugin-publishing/custom-repositories`）分发与更新。

## 安装与更新（自定义插件仓库）

在游戏内打开 `/xlsettings` → **实验性（Experimental）** → **自定义插件库（Custom Plugin Repositories）**，添加以下仓库清单地址并保存，即可在 `/xlplugins` 中安装并自动接收更新：

- `https://github.com/AEAssistDev/AEAssist/releases/latest/download/pluginmaster.json`

该 Release 资产清单指向对应版本的不可变插件包链接：`https://github.com/AEAssistDev/AEAssist/releases/download/v<x.y.z>/AEAssist4.zip`（`pluginmaster.json` 仅作为 GitHub Release 资产发布，不提交到源码分支根目录）。

## 扁平插件包结构（`AEAssist4.zip`）

Dalamud 安装器会将 `AEAssist4.zip` 解压到独立的版本目录（如 `installedPlugins/AEAssist4/<AssemblyVersion>/`），因此压缩包采用**无外层目录的扁平结构**：

```text
AEAssist4.zip
├── AEAssist4.dll              # 宿主插件主程序集（实现 IDalamudPlugin）
├── AEAssist4.json             # DalamudPackager 生成的插件清单
├── AEAssist4.deps.json        # 依赖解析清单（ME.DI / Roslyn 等）
├── AEAssist4.*.dll            # Contracts / ContentPacks / Jobs / ImGuiEx / Scripting / Mechanics / DutyFlow 等受管依赖
├── pack-combat-logs.bat       # 战斗日志打包脚本
├── images/icon.png            # 插件安装器图标
├── ACR/<Folder>/<Folder>.dll  # 内置 23 个战斗职业循环包
└── Packs/_official/           # 官方内容包（Pack v2）：pack.json + index/ + global/ + duties/
```

`Packs/_official` 承载 Pack v2 三层 Merkle 索引（L0 `pack.json` + `index/`），全部条目使用唯一根别名 `bundle`、`path=global|duties/...`，涵盖 10 种角色与折叠职业脚本。发布打包要求 `Packs/_official/{pack.json,index,global,duties}` 存在，并对 ZIP 沿 L0→L1→L2 做完整 readback（校验全部逻辑条目、三分支哈希与折叠职业脚本），同时拒绝草稿、缓存与非法目录前缀。详见 [content-packs.md](content-packs.md)。

独立的离线编辑器与校验工具（`TimelineSkills/` 与 `Studio/`，以及共享的 `shared/Microsoft.CodeAnalysis*.dll`）作为单独资产 **`AEAssist4-Tools.zip`** 随 Release 发布，并在插件设置页或点击「打开编辑器」时按需下载至持久化目录 `{DataRoot}/Tools/`。

打包脚本 `tools/package-dalamud-release.ps1` 自动排除 `.pdb`（除非传 `-IncludePdb`）、`.xml`、`Log/`、`*.log`、`*.tmp-*`、`.acr-source.json`，并在插件根目录防御性剔除 Dalamud 运行时共享程序集（`Dalamud*`、`Lumina*`、`FFXIVClientStructs*`、`InteropGenerator.Runtime`、`Serilog*`、`Newtonsoft.Json`、`TerraFX.*`）；`Packs/_official/{pack.json,index,global/duties/manifest.json,duties}` 为必需产物；`-OutputDirectory <dir>` 可显式指定输出目录。打包脚本 `tools/package-studio-tools.ps1` 生成独立 `AEAssist4-Tools.zip` 并对 `Timeline Studio` 与 `AEAssist4.Studio` 执行 HTTP 200 冒烟自检（以临时 `--packs-dir` + `--bundled-packs-dir` 启动）；`tools/package-timeline-skills.ps1` 的 Studio 冒烟使用相同参数。

## 安装目录与持久化用户目录分离

Dalamud 每次升级插件都会切换到新的 `<AssemblyVersion>/` 安装目录并清理旧目录，因此生产运行期将只读随包内容与用户持久化数据分离（由 `RuntimePathLayout` 解析）：

| 类别 | 生产运行期路径 | 说明 |
|---|---|---|
| 插件程序与只读随包内容 | `installedPlugins/AEAssist4/<ver>/` | `AEAssist4.dll`、随包只读 `ACR/`（`BundledAcrRootDirectory`）与官方内容包 `Packs/_official/`（`BundledPacksDirectory`；含 `pack.json`、`index/`、`global/`、`duties/`） |
| 持久化用户数据 | `pluginConfigs/AEAssist4/`（或 `Configuration.DataRootOverride` 指定的绝对路径） | `Log/`（运行与战斗日志）、`ACR/`（外部 ACR，目录加载）、`Packs/`（`PacksDirectory`：受管内容包、`local/` 本地稿与 `Packs/.cache`，经 `IContentPackRuntime` 与「系统与数据 → 内容包」管理）、`DutyFlowRepos/`（第三方 `trust-repo.json` 配置包）、`StudioWorkspace/`、`Tools/`（`AEAssist4-Tools.zip` 解压目录） |

运行时 `OfficialPackDirectory` 优先使用内置 `Packs/_official`（否则使用用户 `Packs/_official`），辅以 `LocalPackDirectory`、`OfficialGlobalDirectory`、`OfficialDutiesDirectory`、`LocalDutiesDirectory`。`EncounterHost`、`EncounterTimelineLoader`、`DutyFlowService` 与 `DutyFlowScriptHost` 均经 `IContentPackRuntime` 解析官方包及当前角色显式授权的叠加包/本地稿；`Mechanics.CustomDutiesDirectory` 与 `DutyFlowSettings.CustomFlowsDirectory` 作为显式自定义覆盖目录。`Timeline Studio` 与 `AEAssist4.Studio` 以 Pack v2 为根（路径指针 `Tools/runtime-paths.json` `schemaVersion=2`、`--packs-dir`/`--bundled-packs-dir`/`--pack-id`，`_official`/内置只读，默认部署至 `local`）。本地开发布局（`Output/<Config>/AEAssist4/` 且未设 `DataRootOverride`）使用单层 `Output/<Config>/{ACR,Packs,DutyFlowRepos,TimelineSkills,Log/AEAssist4}`。

## 版本号与主窗口更新日志

- `version.json`（`schemaVersion: 2`）记录最近一次已发布的 `major.minor.patch` 版本号。
- 构建 `src/AEAssist4` 时按 `AEAssistReleaseVersion`（或 `version.json` + `AEAssistReleaseBump`）同步写入 `AssemblyVersion`（`<x.y.z>.0`，供 Dalamud 插件管理器判更新）、`InformationalVersion`（`<x.y.z>`）与 `BuildDate`。
- `tools/generate-release-notes.mjs` 基于 `tools/release-notes.seed.json` 与 Git 提交历史生成内嵌资源 `AEAssist4.ReleaseNotes.json`（供插件主窗口按 `Configuration.LastSeenReleaseVersion` 增量展示更新日志）与发布 Markdown `Output/Release/ReleaseNotes-<ver>.md`（用于 GitHub Release 正文与 Discord 公告）。`pluginmaster.json` 不携带 `Changelog` 字段，详细更新说明统一在 GitHub Releases 与插件内「更新日志」查看。

## 维护者发布流程

前置环境：Windows 10+ x64、.NET 10 SDK、Node.js 20+、XIVLauncherCN Dalamud dev DLL、已安装并登录的 [GitHub CLI (`gh`)](https://cli.github.com/)（`gh auth login`）。

### 仅构建与打包（不发布）

```powershell
.\build-release.bat        # 快速增量构建（仅宿主 + 内置 ACR + Packs/_official staging，跳过测试、工具与 zip）
.\build-release.bat full   # 完整构建并打包（含测试/工具、CLI 冒烟与全部 zip）
```

默认快速模式通过 `tools/build-fast.proj` 在单次并行 MSBuild 图中编译宿主与内置 ACR（可追加 `host` / `acr` 缩小范围，`rebuild` / `clean` / `restore` 按需使用），并将 `data/packs/_official` 镜像到 `Output/Release/Packs/_official`；传 `full` 时依次编译 `AEAssist4.sln`、`acr/AEAssist.ACR.sln`，打包 `TimelineSkills/`（含 CLI 冒烟），镜像 `Packs/_official`，并调用 `tools/package-dalamud-release.ps1` 与 `tools/package-studio-tools.ps1` 生成 `Output/Release/AEAssist4.zip`、`Output/Release/AEAssist4-Tools.zip` 与 `Output/Release/pluginmaster.json`（附带完整 ZIP L0→L1→L2 readback 校验）。

### 一键发布至 GitHub Releases

`publish-release.bat`（委托 `tools/publish-release.ps1`）与 `publish-small.bat`（委托 `tools/publish-small.ps1`）**默认走云端发版**（通过环境变量 `AEASSIST4_RELEASE_DEFAULT_CLOUD=1` 开启，无需本机安装 `.NET` 或 `gh`）：仅在本地完成更新日志预检、提交 `version.json` 并推送 `v<ver>` Tag，触发 `.github/workflows/release.yml` 在云端完成编译打包与发布。传 `-Local` 可切换回本地构建打包并用 `gh` 发布；分阶段日志写入 `artifacts/agent-logs/<publish-release|publish-small>.{notes,build,package,git,release}.log`。

```powershell
.\publish-release.bat                 # 常规版本（y+1, z=0）：默认推 Tag 触发云端构建发版
.\publish-small.bat                   # 小版本（仅 z+1）：默认推 Tag 触发云端构建发版
.\publish-release.bat -Bump major     # 大版本（x+1, y=0, z=0）：默认推 Tag 触发云端构建发版
.\publish-release.bat -DryRun         # 预检更新日志并预览云端推 Tag 命令，不改动 git / version.json / GitHub
.\publish-release.bat -Local          # 强制在本地构建打包并通过 gh 创建 Release
.\publish-release.bat -Local -DryRun  # 仅本地构建打包并预览产物与 gh 命令
.\publish-release.bat -NoPrompt       # 无弹窗模式（脚本/自动化调用）
```

**本地模式（`-Local`）执行顺序**：

1. **预检**：检查 `git`、`dotnet`、`gh auth status`、工作区干净性（可通过 `-AllowDirty` 放宽）、本地 Tag 未冲突，并运行 `generate-release-notes.mjs --check --markdown Output/Release/ReleaseNotes-<ver>.md`。
2. **构建与打包**：携带锁定目标版本执行 `build-release.bat release`（加 `-FullBuild` 走 `full`），产出 `Output/Release/AEAssist4.zip`、`Output/Release/AEAssist4-Tools.zip` 与 `Output/Release/pluginmaster.json` 并核对。
3. **DryRun 出口**：传 `-DryRun` 时打印目标版本、zip 体积、`pluginmaster.json` 预览与 `gh release create` 命令后退出，不触碰 `version.json`、git 或 GitHub。
4. **写回与推送**：仅写回并提交 `version.json`（`chore(release): 更新发布版本号为 <ver>`），创建 Tag `v<ver>` 并推送分支与 Tag 至 `origin`。
5. **创建 Release**：执行 `gh release create v<ver> Output/Release/AEAssist4.zip Output/Release/AEAssist4-Tools.zip Output/Release/pluginmaster.json --title "AEAssist4 v<ver>" --notes-file Output/Release/ReleaseNotes-<ver>.md`。交互模式成功后自动将更新日志 Markdown 复制到剪贴板并弹窗汇报。

### 云端编译发版（推 Tag 触发 GitHub Actions）

仓库提供 `.github/workflows/release.yml`，由 `publish-release.bat` / `publish-small.bat` 默认触发（直接调用 `.ps1` 脚本时可显式传 `-Cloud`）：在本地只提交版本号与推送 Tag，由 GitHub 托管的 `windows-latest` Runner 完成云端编译、打包、校验与发布（无需本机安装游戏或 `gh` CLI）。

也可以手动更新并提交 `version.json`（`schemaVersion: 2`、`version: "<x.y.z>"`）后推送匹配的正式版本 Tag `v<x.y.z>`。云端工作流会依次执行：

1. **校验 Tag 与 `version.json`**：要求 Tag 严格匹配 `vX.Y.Z` 且与检出的 `version.json` 一致。
2. **拉取编译期 Dalamud dev DLL**：通过 `tools/setup-dalamud-dev.mjs` 自动下载并缓存（默认国服 `cn` + `latest`）。
3. **更新日志预检与构建打包**：运行 `generate-release-notes.mjs --check` 并执行 `build-release.bat release`（传入绝对路径 `AEAssistVersionFile` 与 `AEAssistNotesMode=strict`），核对 `AEAssist4.zip`、`AEAssist4-Tools.zip`、`pluginmaster.json` 与 `ReleaseNotes-<ver>.md`。
4. **发布与后置联动**：使用 `gh release create` 创建 Release（若同名 Release 已存在则拒绝覆盖）。由于 GitHub Actions 中使用默认 `GITHUB_TOKEN` 创建的 Release 不会二次触发其他 `release.published` 工作流，`.github/workflows/release.yml` 会在发布成功后直接串行调用 `tools/notify-discord-release.mjs`（失败不阻断整体发布，可手动补发）与 `tools/cleanup-releases.mjs`。

**手动补发 / 重跑 / 云端预演（`workflow_dispatch`）**：在 Actions 页面手动触发 `Release` 工作流时支持以下参数：

- `tag`：要构建发布的版本 Tag（如 `v1.9.0`；在 tag ref 上触发时可留空）。
- `dalamud_region`：`cn`（默认）或 `global`。
- `dalamud_tag`：国服 Dalamud Release 标签（默认 `latest`，仅 `cn` 生效，可用于在上游突变时锁定稳定版本）。
- `dry_run`：仅完成云端编译打包并上传 Actions Artifact（保留 7 天），不创建 Release、不推送 Discord、不清理旧 Release。
- `skip_discord`：跳过 Discord 更新日志推送。

### 自动清理历史 Release

仓库配置了 `.github/workflows/cleanup-releases.yml` 与脚本 `tools/cleanup-releases.mjs`：每次新版本 Release 发布（`release` 的 `published` 事件）后自动运行，仅对版本标签（`vX.Y.Z*`）保留最新的 3 个已发布 GitHub Release：

- **非版本 Release 豁免**：`discord-issue-attachments` 等非版本用途的辅助 Release 完全跳过，不计入 3 个保留配额，也不会被清理。
- **草稿与 `latest` 保护**：跳过草稿（draft）不计入也不删除；始终保护当前 `latest` 正式版 Release，避免后续发布 prerelease 时导致 `releases/latest/download/pluginmaster.json` 失效。
- **保留 Git Tag**：仅删除旧版本 GitHub Release 对象，不删除对应的 Git Tag。
- **手动触发**：可在 Actions 页面通过 `workflow_dispatch` 手动执行，支持 `keep_count`（默认 `3`）与 `dry_run`（仅预览待删除列表，不实际删除）。

### 自动清理 Discord Issue 附件

仓库配置了 `.github/workflows/issue-attachments-cleanup.yml` 与脚本 `tools/issue-attachments-cleanup.mjs`：当 Issue 关闭或删除时自动清理其在 `discord-issue-attachments`（及 `discord-issue-attachments-*`）中引用的附件资产：

- **共享引用与并发保护**：清理前检查所有开放 Issue（含评论）的引用，保留仍被其他开放 Issue 使用的资产；删除后重新查询 Release，仅在剩余资产为 0 时同步删除空 Release 与对应的 Git Tag。
- **手动触发与兜底巡检**：可在 Actions 页面通过 `workflow_dispatch` 指定 `issue_number` 按单个已关闭 Issue 清理，或留空执行孤儿附件巡检（带 15 分钟宽限期），支持 `dry_run` 预览。

### 自动推送更新日志到 Discord

仓库配置了 `.github/workflows/notify-discord-release.yml` 与脚本 `tools/notify-discord-release.mjs`：每次新的**正式版本 Release**（tag 匹配 `vX.Y.Z` 且非 draft、非 prerelease）发布后自动向已配置的 Discord 频道推送更新日志；`discord-issue-attachments` 等非版本标签及 prerelease / draft 会自动跳过：

- **GitHub Secrets 配置**：在仓库 Settings → Secrets and variables → Actions 中按需添加 `DISCORD_WEBHOOK_ZH`（中文频道）与 `DISCORD_WEBHOOK_EN`（英文频道）；两者均为可选，未配置时自动跳过且不报错，支持带 `?thread_id=` 的论坛/子区 Webhook URL。
- **双语内容来源**：中文频道优先发送 GitHub Release 正文（为空时回退至本地 `generate-release-notes.mjs` 输出）；英文频道直接读取本地 `generate-release-notes.mjs` 的英文结果（仅包含纯英文条目，来源为提交中的 `Release-Note-en` 与 `tools/release-notes.seed.json` 的 `enOverrides`，绝不混入或回退中文；插件内英文「更新日志」页亦遵守相同规则，不调用外部翻译 API）。
- **超长自动分段与安全**：单条消息严格控制在 2000 字符以内，自动在换行处分段、避免标题孤立在段尾、保持代码块闭合，并设置 `allowed_mentions.parse: []` 禁用 `@everyone` / `@here` 提及。
- **手动触发与本地预览**：可在 Actions 页面通过 `workflow_dispatch` 指定 `tag`（留空取最新 Release）、`channels`（`both` / `zh` / `en`）与 `dry_run`；本地预览可执行 `node tools/notify-discord-release.mjs --tag v<ver> --dry-run`。
