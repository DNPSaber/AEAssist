# 旧 v2 Contracts DLL（B01 冻结快照，未重编）

- 来源：`artifacts/collaboration/packages/v2-release/host/AEAssist4.CombatRoutine.Contracts.dll`（B01 于 `fe6b3abaf` 冻结，构建前快照）。
- SHA256：`10b9f66b6aae231fe547c9e3f018d0bea0225bcda70251c17c8c00ae4ca7b341`；699392 B。
- 用途：`ContractsPublicSurfaceTests` 在测试运行期把嵌入字节载入独立可回收 ALC，反射复核 `../contracts-surface/LegacyContractsV2Surface.txt`，并证明旧公开表面是当前表面的子集。
- 该 DLL 不被宿主运行时加载（ACR 运行时共享的是宿主当前 Contracts）；仅用于表面提取与旧 ABI 证据。
