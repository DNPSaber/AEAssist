# 旧 v2 Contracts DLL 快照

- SHA256：`10b9f66b6aae231fe547c9e3f018d0bea0225bcda70251c17c8c00ae4ca7b341`；699392 B（未重编的 v2 Contracts 二进制快照）。
- 用途：`ContractsPublicSurfaceTests` 在测试运行期把嵌入字节载入独立可回收 ALC，反射复核 `../contracts-surface/LegacyContractsV2Surface.txt`，并验证 v2 公开表面是当前表面的子集。
- 该 DLL 不被宿主运行时加载（ACR 运行时共享宿主当前 Contracts）；仅用于表面提取与兼容测试。
