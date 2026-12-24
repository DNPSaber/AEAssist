namespace AEAssist.ACR.MonkAI;

/// <summary>武僧起手必杀技的太阴/太阳命轮组合选项。</summary>
internal enum MonkOpenerBlitzPattern : byte
{
    /// <summary>自动：按团辅、时间轴与副本类型沿用现有策略。</summary>
    Auto = 0,
    /// <summary>阴阳：先太阴、后太阳。</summary>
    YinYang = 1,
    /// <summary>阳阴：先太阳、后太阴。</summary>
    YangYin = 2,
    /// <summary>双阴：连续两次太阴、再太阳。</summary>
    DoubleYin = 3,
    /// <summary>双阳：连续两次太阳、再太阴。</summary>
    DoubleYang = 4,
}

/// <summary>武僧起手必杀技命轮组合的纯判定：按当前命轮与已执行必杀技数决定是否构筑三异形查克拉。</summary>
internal static class MonkOpenerBlitzPlan
{
    /// <summary>判断本次震脚构筑是否应走三异形（太阳）而非三同形（太阴）。</summary>
    public static bool WantDistinct(
        MonkOpenerBlitzPattern pattern,
        bool lunarOpen,
        bool solarOpen,
        int blitzCount,
        bool preferDoubleLunarOpener)
    {
        // blitzCount 为本场战斗已执行的必杀技数（含梦幻斗舞）：0 为第一发，1 为第二发，以此类推。
        if (lunarOpen && solarOpen)
            return false;

        return pattern switch
        {
            MonkOpenerBlitzPattern.YinYang => lunarOpen && !solarOpen,
            MonkOpenerBlitzPattern.YangYin => blitzCount <= 1 ? !solarOpen : lunarOpen && !solarOpen,
            MonkOpenerBlitzPattern.DoubleYin => blitzCount switch
            {
                <= 1 => false,
                <= 2 => true,
                _ => lunarOpen && !solarOpen,
            },
            MonkOpenerBlitzPattern.DoubleYang => blitzCount switch
            {
                <= 1 => true,
                <= 2 => false,
                _ => lunarOpen && !solarOpen,
            },
            _ => lunarOpen && !solarOpen && !preferDoubleLunarOpener,
        };
    }
}
