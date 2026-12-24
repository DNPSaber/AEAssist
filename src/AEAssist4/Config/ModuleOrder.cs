namespace AEAssist4.Config;

// 模块显示顺序集中常量。越小越靠前。新增模块在此声明。
// 归 Config/ —— 与 UpdatePriorities 同属"需集中定义、人看人改"的配置。
public static class ModuleOrder
{
    public const int Home = 0;
    public const int CombatRoutine = 100;
    public const int Actions = 150;
    public const int TargetSelector = 160;
    public const int Mechanics = 200;
    public const int DutyFlow = 210;
    public const int Automation = 220;
    public const int Interface = 300;
    public const int Integrations = 320;
    public const int SystemData = 350;
    public const int OnlineData = SystemData;
}
