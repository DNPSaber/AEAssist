# AEAssist4.DutyDataGen.Lumina — 独立 Lumina/sqpack 元数据与碰撞提取 CLI

独立离线工具工程（`net10.0`，`x64`），输出隔离至 `artifacts/bin/DutyDataGen.Lumina/`，零 `ProjectReference` 到 `src/`，仅直接引用 `$(DalamudDevPath)` 的 `Lumina.dll` 与 `Lumina.Excel.dll`。本目录无直属源码子目录。

## 顶层类型

- `Program` — CLI 入口与命令路由：`sync-metadata`、`sync-cfc`、`sync-localized-names`、`extract-flows`、`extract-terrain`、`extract-deathwall-prior`、`import-trust`、`import-autoduty`、`audit-flows`、`audit-arenas`、`dump-mapeffects`、`audit-mapeffects`、`check-mapeffects`、`dump-actions`、`dump-statuses`。
- `FlowModels` / `FlowGroundingAuditor` — 3D 流程模型与基于 sqpack 静态碰撞的接地审计器。
- `ArenaTopologyAuditor` — Boss 场地静态碰撞拓扑体检（`audit-arenas`）。
- `SgbTimelineParser` / `MapEffectExtractor` — `SGB1` 二进制 Timeline（`TMLB`/`C018`/`C055`/`C082`）解析与 `ContentDirectorManagedSG` 离线 `MapEffect` 导出及盲区审计（`dump-mapeffects`、`audit-mapeffects`）。
- `PcbCollisionParser` / `SqpackCollisionLoader` / `SpatialCollisionWorld` / `TerrainExtractor` / `DeathwallPriorExtractor` — `list.pcb`/`tr*.pcb`、`terrain.tera`、LGB/递归 SGB 与静态地板碰撞加载、地形网格及死亡之墙先验提取。
- `TrustImporter` / `TrustModels` / `AutoDutyImporter` — 亲信与 AutoDuty 流程导入与审计。
- `ExcelSheetDumper` — `Action`/`Status` 等 Lumina Excel 表离线导出。

- `MapEffectCoverage` 记录场地碰撞范围和已知盲区。`audit-mapeffects --coverage-out <fixture>` 需本机游戏数据，`check-mapeffects --fixture <fixture>` 在离线 CI 对照当前场地目录，新增缺口返回非零。

## 验证

```powershell
dotnet build tools/AEAssist4.DutyDataGen.Lumina -c Release -p:Platform=x64
```
