namespace AEAssist4.Config;

// Update 管线优先级集中定义。越小越先执行。
// IFrameworkUpdate.Priority 引用这些常量；新增每帧服务时在此声明，编号**追加到现有最大值之后**（2 与 4 是历史空槽，不复用）。
public static class UpdatePriorities
{
    public const int SyncContextDrain = 0;
    public const int Timer = 1;
    // 槽位 2 与 4 是历史空槽。**编号不复用**：把别的服务塞进去会让已经写进文档与架构图的编号
    // 变成另一个意思；新增的任何服务都往现有最大值之后排。
    public const int MemApiActionTracking = 3;
    public const int CombatRoutine = 5;
    public const int ModuleUpdate = 6;
    // 浮层布局的节流落盘（`Modules/CombatRoutine/Ui/RotationOverlayRenderer`）：拖动窗格之后最多每
    // 500ms 落盘一次。放在 ModuleUpdate 之后是因为它**不参与任何决策**——它只把渲染器攒下的
    // 位置写进 `overlay-layout.json`，早一点晚一点不影响本帧任何结果。
    public const int OverlayLayoutFlush = 7;
    public const int DtrBar = 8;
    public const int WaymarkPeerDiscovery = 9;
    // 副本流程自动化帧驱动：在脱战或 ACR 暂停态按需运行，只产出移动意图。
    public const int DutyFlowFrameUpdate = 10;
    // 统一运动仲裁：排在避险求解（随 CombatRoutine）与副本流程之后，用当帧意图驱动移动。
    public const int MovementArbitration = 11;
    // 日志脱敏名单同步：低频（约 1 秒）同步本地角色名与真实小队成员名至 LogSanitizer。
    public const int LogSanitizerSync = 12;
    // 内容包角色身份同步：零分配读取登录态与 64 位 ContentId，变更时刷新按角色隔离的内容包快照。
    public const int ContentPackCharacterSync = 13;
}
