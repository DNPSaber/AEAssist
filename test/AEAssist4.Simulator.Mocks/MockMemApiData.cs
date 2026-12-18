using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Simulator.Mocks;

// IMemApiData 的富数据 Mock（内置字典查名）。
public sealed class MockMemApiData : IMemApiData
{
    // 模拟器里没有真实物品表，给四个属性各摆一瓶假药，让设置界面能有东西可选。
    // 敏捷那瓶的 id 单独暴露出来：模拟环境里没有"用户配置了哪瓶药"这回事，Bard 场景要拿它当
    // "用户选中的那一瓶"声明给世界（`BardScenarioController`），两处引用同一个常量才不会漂。
    public const uint DexterityPotionItemId = 49235;

    private static readonly List<PotionItemInfo> Potions =
    [
        new(DexterityPotionItemId, "Gemdraught of Dexterity (mock)", PotionStat.Dexterity, 710),
        new(49236, "Gemdraught of Strength (mock)", PotionStat.Strength, 710),
        new(49237, "Gemdraught of Intelligence (mock)", PotionStat.Intelligence, 710),
        new(49238, "Gemdraught of Mind (mock)", PotionStat.Mind, 710),
        new(44163, "Grade 2 Gemdraught of Dexterity (mock)", PotionStat.Dexterity, 640),
    ];

    private static readonly Dictionary<uint, string> Actions = new()
    {
        { 1, "攻击" },
        { 3617, "直线射击" },
        { 7528, "完美咏唱" },
        { 29729, "多变治疗" },
        { 29731, "多变复活" },
        { 29732, "多变精神镖" },
        { 29733, "多变铁壁" },
        { 46942, "多变锐眼追击" },
    };

    private static readonly Dictionary<uint, string> Items = new()
    {
        { 3, "高级恢复药" },
        { 25, "红莲祭的热带榴莲" },
    };

    public string? GetActionName(uint actionId) =>
        Actions.TryGetValue(actionId, out var name) ? name : null;

    public JobId? GetBaseJob(JobId job) => job switch
    {
        JobId.Paladin => JobId.Gladiator,
        JobId.Warrior => JobId.Marauder,
        _ => job
    };

    // 模拟器没有 Lumina 表：说明文本读不到，返回 false 而不是编一段。
    public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
    {
        name = string.Empty;
        description = string.Empty;
        macro = string.Empty;
        return false;
    }

    public string? GetItemName(uint itemId) =>
        Items.TryGetValue(itemId, out var name) ? name : null;

    public IReadOnlyList<PotionItemInfo> GetPotionItems() => Potions;
}
