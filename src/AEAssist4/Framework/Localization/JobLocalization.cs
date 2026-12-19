using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Framework.Localization;

/// <summary>游戏职业显示名本地化助手：按 <see cref="JobId"/> 映射 <c>job.name.*</c> 文案键。</summary>
public static class JobLocalization
{
    /// <summary>返回指定职业的本地化键；未收录时返回 <see langword="null"/>。</summary>
    public static string? GetKey(JobId job) => job switch
    {
        JobId.Gladiator => "job.name.gladiator",
        JobId.Pugilist => "job.name.pugilist",
        JobId.Marauder => "job.name.marauder",
        JobId.Lancer => "job.name.lancer",
        JobId.Archer => "job.name.archer",
        JobId.Conjurer => "job.name.conjurer",
        JobId.Thaumaturge => "job.name.thaumaturge",
        JobId.Carpenter => "job.name.carpenter",
        JobId.Blacksmith => "job.name.blacksmith",
        JobId.Armorer => "job.name.armorer",
        JobId.Goldsmith => "job.name.goldsmith",
        JobId.Leatherworker => "job.name.leatherworker",
        JobId.Weaver => "job.name.weaver",
        JobId.Alchemist => "job.name.alchemist",
        JobId.Culinarian => "job.name.culinarian",
        JobId.Miner => "job.name.miner",
        JobId.Botanist => "job.name.botanist",
        JobId.Fisher => "job.name.fisher",
        JobId.Paladin => "job.name.paladin",
        JobId.Monk => "job.name.monk",
        JobId.Warrior => "job.name.warrior",
        JobId.Dragoon => "job.name.dragoon",
        JobId.Bard => "job.name.bard",
        JobId.WhiteMage => "job.name.white_mage",
        JobId.BlackMage => "job.name.black_mage",
        JobId.Arcanist => "job.name.arcanist",
        JobId.Summoner => "job.name.summoner",
        JobId.Scholar => "job.name.scholar",
        JobId.Rogue => "job.name.rogue",
        JobId.Ninja => "job.name.ninja",
        JobId.Machinist => "job.name.machinist",
        JobId.DarkKnight => "job.name.dark_knight",
        JobId.Astrologian => "job.name.astrologian",
        JobId.Samurai => "job.name.samurai",
        JobId.RedMage => "job.name.red_mage",
        JobId.BlueMage => "job.name.blue_mage",
        JobId.Gunbreaker => "job.name.gunbreaker",
        JobId.Dancer => "job.name.dancer",
        JobId.Reaper => "job.name.reaper",
        JobId.Sage => "job.name.sage",
        JobId.Viper => "job.name.viper",
        JobId.Pictomancer => "job.name.pictomancer",
        JobId.Beastmaster => "job.name.beastmaster",
        _ => null,
    };

    /// <summary>按当前插件界面语言返回职业显示名；缺失键时回退枚举名。</summary>
    public static string GetDisplayName(JobId job) => GetDisplayName(job, App.Loc);

    /// <summary>使用指定翻译委托返回职业显示名；缺失键时回退枚举名。</summary>
    public static string GetDisplayName(JobId job, Func<string, object?[], string> localize)
    {
        ArgumentNullException.ThrowIfNull(localize);

        var key = GetKey(job);
        if (key is null)
            return job.ToString();

        var translated = localize(key, []);
        return string.IsNullOrWhiteSpace(translated) || string.Equals(translated, key, StringComparison.Ordinal)
            ? job.ToString()
            : translated;
    }
}
