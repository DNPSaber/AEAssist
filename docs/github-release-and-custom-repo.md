# GitHub Releases 与 Dalamud 自定义插件仓库

AEAssist4 作为标准 Dalamud 插件（`InternalName: AEAssist4`，`DalamudApiLevel: 15`）通过 GitHub Releases 与 Dalamud Custom Repository（规范见 `https://dalamud.dev/plugin-publishing/custom-repositories`）分发与更新。

## 安装与更新（自定义插件仓库）

在游戏内打开 `/xlsettings` → **实验性（Experimental）** → **自定义插件库（Custom Plugin Repositories）**，添加以下任一仓库清单地址并保存，即可在 `/xlplugins` 中安装并自动接收更新：

- **GitHub Release 资产（推荐）**：
  `https://github.com/AEAssistDev/AEAssist/releases/latest/download/pluginmaster.json`
- **仓库 `main` 分支直链（便于配合国内镜像/代理访问）**：
  `https://raw.githubusercontent.com/AEAssistDev/AEAssist/main/pluginmaster.json`

两份 `pluginmaster.json` 内容一致，均指向对应版本的不可变 Release 资产链接：`https://github.com/AEAssistDev/AEAssist/releases/download/v<x.y.z>/AEAssist4.zip`。

## 扁平插件包结构（`AEAssist4.zip`）

Dalamud 安装器会将 `AEAssist4.zip` 解压到独立的版本目录（如 `installedPlugins/AEAssist4/<AssemblyVersion>/`），因此压缩包采用**无外层目录的扁平结构**：

```text
AEAssist4.zip
├── AEAssist4.dll              # 宿主插件主程序集（实现 IDalamudPlugin）
├── AEAssist4.json             # DalamudPackager 生成的插件清单
├── AEAssist4.deps.json        # 依赖解析清单（ME.DI / Roslyn 等）
├── AEAssist4.*.dll            # Contracts / Jobs / ImGuiEx / Scripting / Mechanics / DutyFlow 等受管依赖
├── pack-combat-logs.bat       # 战斗日志打包脚本
├── images/icon.png            # 插件安装器图标
├── ACR/<Folder>/<Folder>.dll  # 内置 23 个战斗职业循环包
├── Timelines/_baseline/       # 官方副本时间轴基线仓库
├── Duties/                    # 声明式机制/策略/标点/流程纯数据（来自 data/duties/）
└── TimelineSkills/            # 时间轴创作技能、离线校验 CLI 与本地 Studio 编辑器
```

打包脚本 `tools/package-dalamud-release.ps1` 自动排除 `.pdb`（除非传 `-IncludePdb`）、`.xml`、`Log/`、`*.log`、`*.tmp-*`、`.acr-source.json`，并在插件根目录防御性剔除 Dalamud 运行时共享程序集（`Dalamud*`、`Lumina*`、`FFXIVClientStructs*`、`InteropGenerator.Runtime`、`Serilog*`、`Newtonsoft.Json`、`TerraFX.*`）。打包完成后自动对 `AEAssist4.zip` 与 `pluginmaster.json` 做结构与字段自检。

## 安装目录与持久化用户目录分离

Dalamud 每次升级插件都会切换到新的 `<AssemblyVersion>/` 安装目录并清理旧目录，因此生产运行期将只读随包内容与用户持久化数据分离（由 `RuntimePathLayout` 解析）：

| 类别 | 生产运行期路径 | 说明 |
|---|---|---|
| 插件程序与只读随包内容 | `installedPlugins/AEAssist4/<ver>/` | `AEAssist4.dll`、`Duties/`、`TimelineSkills/`，以及随包只读基线 `ACR/`（`BundledAcrRootDirectory`）与 `Timelines/_baseline/`（`BundledTimelinesDirectory`） |
| 持久化用户数据 | `pluginConfigs/AEAssist4/`（`IDalamudPluginInterface.GetPluginConfigDirectory()`） | `Log/`（运行与战斗日志）、`ACR/`（用户安装或覆盖的外部 ACR）、`Timelines/`（用户自建或第三方时间轴仓库） |

`RotationManager` 与时间轴加载器合并读取随包目录与用户目录；同名包或同名仓库以用户目录优先，确保升级插件不会清空外部 ACR、第三方时间轴与历史日志。本地开发布局（`Output/<Config>/AEAssist4/`）仍使用单层 `Output/<Config>/{ACR,Timelines,Duties,TimelineSkills,Log/AEAssist4}`。

## 版本号与主窗口更新日志

- `version.json`（`schemaVersion: 2`）记录最近一次已发布的 `major.minor.patch` 版本号（如 `1.3.1`）。
- 构建 `src/AEAssist4` 时按 `AEAssistReleaseVersion`（或 `version.json` + `AEAssistReleaseBump`）同步写入 `AssemblyVersion`（`<x.y.z>.0`，供 Dalamud 插件管理器判更新）、`InformationalVersion`（`<x.y.z>`）与 `BuildDate`。
- `tools/generate-release-notes.mjs` 基于 `tools/release-notes.seed.json` 与 Git 提交历史生成内嵌资源 `AEAssist4.ReleaseNotes.json`（供插件主窗口按 `Configuration.LastSeenReleaseVersion` 增量展示更新日志）与发布 Markdown `Output/Release/ReleaseNotes-<ver>.md`（用于 GitHub Release 正文、Discord 公告与 `pluginmaster.json` 的 `Changelog` 字段）。

## 维护者发布流程

前置环境：Windows 10+ x64、.NET 10 SDK、Node.js 20+、XIVLauncherCN Dalamud dev DLL、已安装并登录的 [GitHub CLI (`gh`)](https://cli.github.com/)（`gh auth login`）。

### 仅构建与打包（不发布）

```powershell
.\build-release.bat
```

依次编译 `AEAssist4.sln`、`acr/AEAssist.ACR.sln`，打包 `TimelineSkills/`，暂存 `Timelines/_baseline/` 与 `Duties/`，并调用 `tools/package-dalamud-release.ps1` 生成 `Output/Release/AEAssist4.zip` 与 `Output/Release/pluginmaster.json`。

### 一键发布至 GitHub Releases

```powershell
.\publish-release.bat                 # 常规版本（y+1, z=0）
.\publish-small.bat                   # 小版本（仅 z+1）
.\publish-release.bat -Bump major     # 大版本（x+1, y=0, z=0）
.\publish-release.bat -DryRun         # 仅构建打包并预览产物与 gh 命令，不改动 git / version.json / GitHub
.\publish-release.bat -NoPrompt       # 无弹窗模式（脚本/自动化调用）
```

`publish-release.bat`（委托 `tools/publish-release.ps1`）与 `publish-small.bat`（委托 `tools/publish-small.ps1`）按以下顺序执行，并将分阶段完整日志写入 `artifacts/agent-logs/<publish-release|publish-small>.{notes,build,package,git,release}.log`：

1. **预检**：检查 `git`、`dotnet`、`gh auth status`、工作区干净性（可通过 `-AllowDirty` 放宽）、本地 Tag 未冲突，并运行 `generate-release-notes.mjs --check --markdown Output/Release/ReleaseNotes-<ver>.md`。
2. **构建与打包**：携带锁定目标版本执行 `build-release.bat`，产出 `Output/Release/AEAssist4.zip` 与 `Output/Release/pluginmaster.json` 并核对。
3. **DryRun 出口**：传 `-DryRun` 时打印目标版本、zip 体积、`pluginmaster.json` 预览与 `gh release create` 命令后退出，不触碰 `version.json`、根目录 `pluginmaster.json`、git 或 GitHub。
4. **写回与推送**：写回 `version.json`，复制 `Output/Release/pluginmaster.json` 至仓库根 `pluginmaster.json`，提交 `chore(release): 更新发布版本号为 <ver>`，创建 Tag `v<ver>` 并推送分支与 Tag 至 `origin`。
5. **创建 Release**：执行 `gh release create v<ver> Output/Release/AEAssist4.zip Output/Release/pluginmaster.json --title "AEAssist4 v<ver>" --notes-file Output/Release/ReleaseNotes-<ver>.md`。交互模式成功后自动将更新日志 Markdown 复制到剪贴板并弹窗汇报。
