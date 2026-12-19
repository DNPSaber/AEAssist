<p align="center">
  <img src="src/AEAssist4/Branding/AE2Logo.png" width="156" height="156" alt="AEAssist Logo">
</p>

<h1 align="center">AEAssist4</h1>

<p align="center">
  基于 Dalamud 的《最终幻想 XIV》模块化战斗辅助插件<br>
  <sub>全 23 战斗职业循环　·　副本与职业时间轴　·　自动选敌　·　离线战斗模拟</sub>
</p>

<p align="center">
  <a href="version.json"><img src="https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fraw.githubusercontent.com%2FAEAssistDev%2FAEAssist%2Fmain%2Fversion.json&amp;query=%24.version&amp;prefix=v&amp;style=flat-square&amp;label=Version&amp;color=6366F1" alt="Version"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/AEAssistDev/AEAssist?style=flat-square&amp;label=License&amp;color=2EA44F" alt="License"></a>
  <a href="https://github.com/AEAssistDev/AEAssist/stargazers"><img src="https://img.shields.io/github/stars/AEAssistDev/AEAssist?style=flat-square&amp;logo=github&amp;label=Stars&amp;color=181717" alt="GitHub Stars"></a>
  <a href="https://github.com/AEAssistDev/AEAssist/commits/main"><img src="https://img.shields.io/github/last-commit/AEAssistDev/AEAssist?style=flat-square&amp;label=Last%20Commit&amp;color=0EA5E9" alt="Last Commit"></a>
  <a href="https://github.com/AEAssistDev/AEAssist/graphs/contributors"><img src="https://img.shields.io/github/contributors/AEAssistDev/AEAssist?style=flat-square&amp;label=Contributors&amp;color=3B82F6" alt="Contributors"></a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&amp;logo=dotnet&amp;logoColor=white" alt=".NET 10">
  <img src="https://img.shields.io/badge/Dalamud-FFXIV-1E293B?style=flat-square" alt="Dalamud FFXIV">
  <img src="https://img.shields.io/badge/Platform-Windows%20x64-0078D6?style=flat-square" alt="Platform Windows x64">
  <a href="#macos-开发指引社群实测"><img src="https://img.shields.io/badge/macOS-macos%20%E5%88%86%E6%94%AF-000000?style=flat-square&amp;logo=apple&amp;logoColor=white" alt="macOS (macos 分支)"></a>
  <a href="acr/src/"><img src="https://img.shields.io/badge/ACR-23%20%E8%81%8C%E4%B8%9A-F59E0B?style=flat-square" alt="ACR 23 职业"></a>
</p>

<p align="center">
  <a href="https://discord.gg/9zKsK9b6ba"><img src="https://img.shields.io/badge/Discord-%E5%8A%A0%E5%85%A5%E6%9C%8D%E5%8A%A1%E5%99%A8-5865F2?style=for-the-badge&amp;logo=discord&amp;logoColor=white" alt="Discord 加入服务器"></a>
  <a href="https://ifdian.net/a/aeassist"><img src="https://img.shields.io/badge/%E7%88%B1%E5%8F%91%E7%94%B5-%E8%B5%9E%E5%8A%A9%E6%94%AF%E6%8C%81-946CE6?style=for-the-badge" alt="爱发电 赞助支持"></a>
</p>

<p align="center">
  <a href="#功能介绍"><strong>功能介绍</strong></a>　·　<a href="#快速开始">快速开始</a>　·　<a href="#开发指南">开发指南</a>　·　<a href="docs/README.md">宿主文档</a>　·　<a href="acr/docs/README.md">ACR 文档</a>　·　<a href="CONTRIBUTING.md">参与贡献</a>　·　<a href="#社区与赞助">社区与赞助</a>
</p>

## 功能介绍

| 功能 | 说明 |
| --- | --- |
| **职业循环（ACR）** | 内置全 23 个战斗职业循环包。战斗中依据技能冷却、职业量谱、状态效果与目标信息实时决策下一技能，由宿主统一调度执行；同时支持通过独立仓库扩展外部 ACR。 |
| **副本与职业时间轴** | 用副本轴标注首领机制与时间节点，用职业轴编排减伤、爆发与指定技能；两类轴既可独立维护也可合并为单文件，并支持通过 C# 脚本处理多阶段分支。 |
| **自动选敌** | 针对副本、临危受命（FATE）、狩猎与木桩练习等场景提供独立选敌策略。选敌开关与职业循环解耦，暂停循环时仍可维持自动选敌。 |
| **浮岛界面与快捷控制** | 采用浮岛风格的状态胶囊与快捷面板，同时支持在 Dalamud 服务器信息栏直接操控——左键启动、暂停或恢复循环，<kbd>Shift</kbd> + 左键停止循环，右键独立切换自动选敌。 |
| **离线战斗模拟** | 无需启动游戏即可在本地模拟战斗并运行职业循环，支持图形界面调试、单职业冒烟测试与批量加载校验，策略改动可即时验证。 |
| **热重载与运行时更新** | Loader 通过可回收 `AssemblyLoadContext` 装载核心模块，支持运行时检测更新、就地替换与自动回滚。 |

## 快速开始

> [!NOTE]
> AEAssist4 不在 Dalamud 官方插件库分发，面向源码构建与本地开发测试。首次上手建议先跑离线模拟器验证职业包，无需启动游戏。

![OS Windows x64](https://img.shields.io/badge/OS-Windows%20x64-0078D6?style=flat-square)
![.NET SDK 10](https://img.shields.io/badge/.NET%20SDK-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Node.js 20+](https://img.shields.io/badge/Node.js-20%2B-339933?style=flat-square&logo=nodedotjs&logoColor=white)
![Dalamud XIVLauncherCN](https://img.shields.io/badge/Dalamud-XIVLauncherCN-1E293B?style=flat-square)

仓库采用双解决方案结构：`AEAssist4.sln` 为宿主核心，`acr/AEAssist.ACR.sln` 为内置 23 个职业循环包。克隆仓库后，在根目录打开 PowerShell 依次构建：

```powershell
git clone https://github.com/AEAssistDev/AEAssist.git
cd AEAssist
dotnet build AEAssist4.sln -c Debug -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Debug -p:Platform=x64
```

### 离线运行

以下命令直接启动图形界面模拟器，也可展开示例从命令行校验加载或测试单个职业。

```powershell
dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll
```

<details>
<summary>命令行示例：检查职业包加载、测试吟游诗人循环</summary>

**检查加载** — 模拟器推进 10 帧，输出帧数和已加载的职业包数量。

```powershell
dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll --headless-smoke
```

**测试单个职业** — 以吟游诗人为例，将 `BardAI` 替换为目标职业包目录名即可。

```powershell
dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll --combat-smoke --folder=BardAI
```

更多运行模式与参数见[模拟器运行模式](docs/combat-routine-simulator-fixtures.md)。

</details>

### 游戏内加载

1. 在仓库根目录运行以下命令，获取 `AEAssist4.Loader.dll` 的完整路径：

   ```powershell
   (Resolve-Path .\Output\Debug\AEAssist4\AEAssist4.Loader.dll).Path
   ```

2. 游戏内输入 `/xlsettings`，前往 **Experimental → Dev Plugin Locations**，将该路径添加到开发插件列表并保存。

### macOS 开发指引（社群实测）

> [!TIP]
> 官方开发环境为 Windows x64。以下步骤经 Apple Silicon Mac + XIV on Mac（国际服 Dalamud）实测可行，`main` 分支不承诺 macOS 支持。模拟器与时间轴工具链的 macOS 支持在官方 `macos` 分支维护（Studio 原生 arm64、模拟器经 Rosetta 运行、一键启动脚本），Mac 使用者请切换到该分支并参阅其 README。

![macOS Apple Silicon](https://img.shields.io/badge/macOS-Apple%20Silicon-000000?style=flat-square&logo=apple&logoColor=white)
![Dalamud XIV on Mac](https://img.shields.io/badge/Dalamud-XIV%20on%20Mac-1E293B?style=flat-square)
![.NET SDK 10 osx-arm64](https://img.shields.io/badge/.NET%20SDK-10%20osx--arm64-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Node.js 20+](https://img.shields.io/badge/Node.js-20%2B-339933?style=flat-square&logo=nodedotjs&logoColor=white)

1. **获取源码**：使用 `git clone` 获取仓库，勿下载 GitHub ZIP（ZIP 内路径为反斜线，macOS Finder 解压会产生含反斜线的异常文件名）。
2. **构建宿主与 ACR**：`DalamudDevPath` 默认指向 XIVLauncherCN，macOS 请通过命令行参数 `-p:DalamudDevPath=...` 指定 XIV on Mac 的 Dalamud 目录（版本号依实际安装为准），无需改动 `Directory.Build.props`，也不会误提交本地路径。此外需加 `-p:EnableWindowsTargeting=true`；ACR 还需加 `-p:GenerateTimelineApiDocs=false`（Timeline Validator 仅生成时间轴 API 文档，在 macOS 下会因 Windows 目标而崩溃）。

   ```bash
   dotnet build AEAssist4.sln -c Debug -p:Platform=x64 -p:EnableWindowsTargeting=true -p:DalamudDevPath="$HOME/Library/Application Support/XIV on Mac/dalamud/Hooks/15.0.4.3"
   dotnet build acr/AEAssist.ACR.sln -c Debug -p:Platform=x64 -p:EnableWindowsTargeting=true -p:GenerateTimelineApiDocs=false -p:DalamudDevPath="$HOME/Library/Application Support/XIV on Mac/dalamud/Hooks/15.0.4.3"
   ```

3. **游戏内加载与防覆盖**：在 `/xlsettings` → **Experimental → Dev Plugin Locations** 中添加 Loader 的 Wine 路径 `Z:\Users\<用户>\<仓库路径>\Output\Debug\AEAssist4\AEAssist4.Loader.dll`；并将 `~/Library/Application Support/XIV on Mac/pluginConfigs/AEAssist4.Loader/loader.config.json` 中的 `autoUpdate` 设为 `false`，避免推送版本覆盖本地编译产物。
4. **准备时间轴数据**：构建产物不包含时间轴数据，请从推送版本复制 `Timelines/` 到 `Output/Debug/AEAssist4/`，或在插件「可选内容」页下载官方时间轴。

**已知限制**

- `main` 分支的离线模拟器与时间轴 Studio 仅针对 Windows 构建，macOS 支持见 `macos` 分支。
- 后续更新只需执行 `git pull` 并重新构建，无需暂存本地路径修改。

## 开发指南

| 方向 | 入口与参考文档 |
| --- | --- |
| **内置职业循环** | [现有职业包](acr/src/) · [ACR 文档索引](acr/docs/README.md) · [职业动作与量谱契约](docs/contracts/jobs.md) |
| **外部 ACR 开发** | [外部 ACR 起步模板](templates/ExternalAcr/README.md) · [ACR 编写指南](docs/combat-routine-package-authoring.md) · [外部 ACR 仓库规范](docs/contracts/external-acr-repo-v1.md) |
| **战斗时间轴** | [时间轴格式说明](docs/combat-routine-timeline-format.md) · [时间轴仓库规范](docs/contracts/timeline-repository-v1.md) |
| **宿主架构与界面** | [宿主架构](docs/architecture.md) · [浮岛界面指南](docs/ui-islands.md) · [宿主文档索引](docs/README.md) |
| **选敌与真机排障** | [自动选敌规则](docs/target-selector.md) · [真机排障指南](docs/field-testing.md) |

<details>
<summary><strong>提交前验证</strong></summary>

运行以下脚本，按当前 Git 改动增量构建受影响工程并执行对应测试：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1
```

提交信息请遵守 [CONTRIBUTING.md](CONTRIBUTING.md)（首次克隆建议先启用本地提交检查钩子）。相关规范：[仓库约定](AGENTS.md) · [测试规范](docs/conventions/testing.md) · [发布门禁](docs/combat-routine-release-baseline.md)。

</details>

<details>
<summary><strong>维护者：构建 Release 与发布新版本</strong></summary>

仅需本地构建与打包时，运行：

```powershell
.\build-release.bat
```

宿主的 `Output/Release/OssRelease/` 包含 `Core/`、`Loader/`、`TimelineSkills/` 与官方副本轴 `Timelines/_baseline/`，**不包含 ACR**。更新流程见[运行时更新机制](docs/runtime-auto-update.md)。

正式发布前，请参照[配置示例](tools/AEAssist4.ReleaseTool/release.config.example.json)填写本地 `config/local/release.json`，再按版本号递增方式运行对应脚本：

```powershell
.\publish-release.bat   # 常规版本（y+1, z=0）
.\publish-small.bat     # 小版本（仅 z+1）
```

</details>

## 社区与赞助

<p>
  <a href="https://discord.gg/9zKsK9b6ba"><img src="https://img.shields.io/badge/Discord-%E6%9C%8D%E5%8A%A1%E5%99%A8-5865F2?style=for-the-badge&amp;logo=discord&amp;logoColor=white" alt="Discord 服务器"></a>
  <a href="https://ifdian.net/a/aeassist"><img src="https://img.shields.io/badge/%E7%88%B1%E5%8F%91%E7%94%B5-%E8%B5%9E%E5%8A%A9-946CE6?style=for-the-badge" alt="爱发电赞助"></a>
  <a href="https://github.com/AEAssistDev/AEAssist/graphs/contributors"><img src="https://img.shields.io/badge/GitHub-Contributors-181717?style=for-the-badge&amp;logo=github&amp;logoColor=white" alt="GitHub Contributors"></a>
</p>

| 渠道 | 说明 |
| --- | --- |
| **Discord 社区** | 欢迎加入 [Discord 服务器](https://discord.gg/9zKsK9b6ba)交流使用心得、反馈问题与获取最新动态。 |
| **赞助支持** | 如果 AEAssist4 为你带来了帮助，欢迎通过[爱发电](https://ifdian.net/a/aeassist)赞助支持项目持续开发与维护。 |
| **参与贡献** | 阅读[参与贡献](CONTRIBUTING.md)并查看 [GitHub Contributors](https://github.com/AEAssistDev/AEAssist/graphs/contributors)，一起让 AEAssist4 变得更好。 |

## 开源协议

本项目基于 [BSD 3-Clause License](LICENSE) 开源。
