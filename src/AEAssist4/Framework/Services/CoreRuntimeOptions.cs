namespace AEAssist4.Framework.Services;

// 核心运行时开关选项：生产路径不注册此项（默认全开），无头模拟测试可按需关闭文件日志与结构化战斗日志落盘。
public sealed record CoreRuntimeOptions(bool EnableFileLogging = true, bool EnableCombatLog = true);
