using System;

namespace AEAssist4.Loader.Updater;

// 更新器时间源：Loader 在 Core 之前运行，拿不到 Core 的 IClock；
// 时间只用于日志与状态诊断、不参与帧逻辑（AEAssist4.Loader 程序集整包豁免 AEAS0008）。
internal static class UpdateClock
{
    public static DateTimeOffset UtcNow => TimeProvider.System.GetUtcNow();

    public static DateTime UtcDateTime => TimeProvider.System.GetUtcNow().UtcDateTime;

    public static long UtcTicks => TimeProvider.System.GetUtcNow().UtcTicks;

    public static DateTime LocalDateTime => TimeProvider.System.GetLocalNow().DateTime;
}
