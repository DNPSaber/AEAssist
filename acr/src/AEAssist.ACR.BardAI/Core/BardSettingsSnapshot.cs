using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.BardAI.Core;

/// <summary>诗人面板设置单帧只读快照（紧凑值类型，由 <see cref="SettingQuery"/> 统一安全读取）。</summary>
public readonly record struct BardSettingsSnapshot(
    bool DotEnabled,
    bool AutoPotion,
    bool AutoMitigation,
    bool HoldApex,
    bool DungeonSaveBurst,
    long IronJawsSafetyMs,
    byte BurstStartGcd)
{
    /// <summary>与默认设置面板一致的初始快照。</summary>
    public static BardSettingsSnapshot Default => new(
        DotEnabled: true,
        AutoPotion: true,
        AutoMitigation: true,
        HoldApex: false,
        DungeonSaveBurst: true,
        IronJawsSafetyMs: BardAiSettings.DefaultIronJawsSafetyMs,
        BurstStartGcd: BardAiSettings.DefaultBurstStartGcd);

    /// <summary>从回调上下文读取最新设置，缺失键安全回退至既有快照或默认值，并同步解析禁用技能位图。</summary>
    public static BardSettingsSnapshot Read(
        ICallbackContext context,
        in BardSettingsSnapshot previous,
        ulong currentBannedMask,
        out ulong bannedMask)
    {
        var dotEnabled = SettingQuery.ReadBoolOrDefault(context, BardAiSettings.DotEnabled, previous.DotEnabled);
        var autoPotion = SettingQuery.ReadBoolOrDefault(context, BardAiSettings.AutoPotion, previous.AutoPotion);
        var autoMitigation = SettingQuery.ReadBoolOrDefault(context, BardAiSettings.AutoMitigation, previous.AutoMitigation);
        var holdApex = SettingQuery.ReadBoolOrDefault(context, BardAiSettings.HoldApex, previous.HoldApex);
        var dungeonSaveBurst = SettingQuery.ReadBoolOrDefault(context, BardAiSettings.DungeonSaveBurst, previous.DungeonSaveBurst);

        var ironJawsSafetyMs = previous.IronJawsSafetyMs;
        if (context.TryGetSetting(BardAiSettings.IronJawsSafety, out var safetyVal) && safetyVal.Kind == SettingValueKind.FiniteDouble)
            ironJawsSafetyMs = BardAiSettings.ClampSafetyMs(safetyVal.Number);

        var burstStart = BardAiSettings.DefaultBurstStartGcd;
        var opener = SettingQuery.ReadOptionOrDefault(context, BardAiSettings.Opener, string.Empty);
        if (opener.Length > 0)
        {
            burstStart = OpenerToBurstStartGcd(opener);
        }
        else if (context.TryGetSetting(BardAiSettings.BurstStartGcd, out var burstGcdVal) && burstGcdVal.Kind == SettingValueKind.FiniteDouble)
        {
            burstStart = BardAiSettings.ClampBurstStartGcd((long)Math.Round(burstGcdVal.Number));
        }

        bannedMask = currentBannedMask;
        if (context.TryGetSetting(BardAiSettings.BannedActions, out var bannedVal)
            && bannedVal.Kind == SettingValueKind.OrderedUniqueList
            && bannedVal.Items is { } items)
        {
            bannedMask = BardControl.ParseBannedActions(items);
        }

        return new BardSettingsSnapshot(
            dotEnabled,
            autoPotion,
            autoMitigation,
            holdApex,
            dungeonSaveBurst,
            ironJawsSafetyMs,
            burstStart);
    }

    private static byte OpenerToBurstStartGcd(string? opener) => opener switch
    {
        "1g100" => 1,
        "2g100" => 2,
        "4g100" => 4,
        _ => BardAiSettings.DefaultBurstStartGcd,
    };
}
