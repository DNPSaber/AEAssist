namespace AEAssist4.CombatReplay.Engine;

/// <summary>防御与反击退动作类别。</summary>
public enum DefensiveActionCategory : byte
{
    /// <summary>非防御技能。</summary>
    None = 0,

    /// <summary>个人减伤或护盾。</summary>
    PersonalMitigation = 1,

    /// <summary>团队减伤或团队护盾。</summary>
    PartyMitigation = 2,

    /// <summary>目标减伤（牵制/昏乱/雪仇）。</summary>
    TargetDebuffMitigation = 3,

    /// <summary>防击退免疫（亲疏自行/沉稳咏唱/原初的解放/钢铁意志）。</summary>
    KnockbackImmunity = 4,

    /// <summary>疾跑。</summary>
    Sprint = 5,
}

/// <summary>防御技能定义（含预期生效时长）。</summary>
public readonly record struct DefensiveActionSpec(
    uint ActionId,
    uint StatusId,
    string Name,
    DefensiveActionCategory Category,
    long DurationMs);

/// <summary>
/// 全职业减伤、防击退与疾跑目录：
/// 用于零伤害裁判器判定“高难死刑/全屏 AOE 结算帧减伤覆盖率”与“击退免疫原地站桩收益”。
/// </summary>
public static class DefensiveActionMap
{
    private static readonly DefensiveActionSpec[] Specs =
    [
        // Knockback immunity
        new(7548u, 1209u, "Arm's Length", DefensiveActionCategory.KnockbackImmunity, 6_000L),
        new(7559u, 160u, "Surecast", DefensiveActionCategory.KnockbackImmunity, 6_000L),
        new(7389u, 1177u, "Inner Release", DefensiveActionCategory.KnockbackImmunity, 15_000L),
        // Sprint
        new(3u, 50u, "Sprint", DefensiveActionCategory.Sprint, 10_000L),
        // Role & Target mitigations
        new(7531u, 1191u, "Rampart", DefensiveActionCategory.PersonalMitigation, 20_000L),
        new(7535u, 1193u, "Reprisal", DefensiveActionCategory.TargetDebuffMitigation, 15_000L),
        new(7549u, 1195u, "Feint", DefensiveActionCategory.TargetDebuffMitigation, 15_000L),
        new(7560u, 1203u, "Addle", DefensiveActionCategory.TargetDebuffMitigation, 15_000L),
        new(7541u, 1250u, "Second Wind", DefensiveActionCategory.None, 1_000L),
        new(7542u, 1192u, "Bloodbath", DefensiveActionCategory.None, 20_000L),
        // Tank personal & party mitigations
        new(17u, 74u, "Sentinel", DefensiveActionCategory.PersonalMitigation, 15_000L),
        new(36920u, 3829u, "Guardian", DefensiveActionCategory.PersonalMitigation, 15_000L),
        new(7381u, 1174u, "Passage of Arms", DefensiveActionCategory.PartyMitigation, 18_000L),
        new(7385u, 1362u, "Divine Veil", DefensiveActionCategory.PartyMitigation, 30_000L),
        new(44u, 89u, "Vengeance", DefensiveActionCategory.PersonalMitigation, 15_000L),
        new(36923u, 3832u, "Damnation", DefensiveActionCategory.PersonalMitigation, 15_000L),
        new(7388u, 1457u, "Shake It Off", DefensiveActionCategory.PartyMitigation, 15_000L),
        new(3634u, 747u, "Shadow Wall", DefensiveActionCategory.PersonalMitigation, 15_000L),
        new(36927u, 3835u, "Shadowed Vigil", DefensiveActionCategory.PersonalMitigation, 15_000L),
        new(16471u, 1894u, "Dark Missionary", DefensiveActionCategory.PartyMitigation, 15_000L),
        new(16148u, 1834u, "Nebula", DefensiveActionCategory.PersonalMitigation, 15_000L),
        new(36935u, 3838u, "Great Nebula", DefensiveActionCategory.PersonalMitigation, 15_000L),
        new(16160u, 1839u, "Heart of Light", DefensiveActionCategory.PartyMitigation, 15_000L),
        // DPS party / personal mitigations
        new(7405u, 1934u, "Troubadour", DefensiveActionCategory.PartyMitigation, 15_000L),
        new(16889u, 1951u, "Tactician", DefensiveActionCategory.PartyMitigation, 15_000L),
        new(16012u, 1826u, "Shield Samba", DefensiveActionCategory.PartyMitigation, 15_000L),
        new(7399u, 1188u, "Riddle of Earth", DefensiveActionCategory.PersonalMitigation, 10_000L),
        new(7498u, 1240u, "Third Eye", DefensiveActionCategory.PersonalMitigation, 4_000L),
        new(24407u, 2597u, "Arcane Crest", DefensiveActionCategory.PersonalMitigation, 5_000L),
        new(157u, 168u, "Manaward", DefensiveActionCategory.PersonalMitigation, 20_000L),
        new(25824u, 2708u, "Magick Barrier", DefensiveActionCategory.PartyMitigation, 10_000L),
        new(34685u, 3689u, "Tempera Coat", DefensiveActionCategory.PersonalMitigation, 10_000L),
        // Healer party mitigations
        new(16536u, 1873u, "Temperance", DefensiveActionCategory.PartyMitigation, 20_000L),
        new(16545u, 1875u, "Expedient", DefensiveActionCategory.PartyMitigation, 20_000L),
        new(24317u, 2618u, "Holos", DefensiveActionCategory.PartyMitigation, 20_000L),
        new(24311u, 2617u, "Kerachole", DefensiveActionCategory.PartyMitigation, 15_000L),
        new(7434u, 299u, "Sacred Soil", DefensiveActionCategory.PartyMitigation, 15_000L),
        new(16556u, 1918u, "Collective Unconscious", DefensiveActionCategory.PartyMitigation, 18_000L),
    ];

    private static readonly Dictionary<uint, DefensiveActionSpec> ByActionId =
        Specs.ToDictionary(static s => s.ActionId);

    private static readonly HashSet<uint> KnockbackStatusIds = new(
        Specs.Where(static s => s.Category == DefensiveActionCategory.KnockbackImmunity).Select(static s => s.StatusId));

    private static readonly HashSet<uint> PlayerMitigationStatusIds = new(
        Specs.Where(static s => s.Category is DefensiveActionCategory.PersonalMitigation or DefensiveActionCategory.PartyMitigation)
            .Select(static s => s.StatusId));

    private static readonly HashSet<uint> TargetMitigationStatusIds = new(
        Specs.Where(static s => s.Category == DefensiveActionCategory.TargetDebuffMitigation)
            .Select(static s => s.StatusId));

    /// <summary>尝试按技能 ID 查询防御分类规格。</summary>
    public static bool TryGet(uint actionId, out DefensiveActionSpec spec) =>
        ByActionId.TryGetValue(actionId, out spec);

    /// <summary>判断状态 ID 是否属于防击退免疫状态。</summary>
    public static bool IsKnockbackImmunityStatus(uint statusId) =>
        KnockbackStatusIds.Contains(statusId);

    /// <summary>判断玩家身上的状态 ID 是否属于个人或团队减伤/护盾。</summary>
    public static bool IsPlayerMitigationStatus(uint statusId) =>
        PlayerMitigationStatusIds.Contains(statusId);

    /// <summary>判断目标身上的状态 ID 是否属于牵制/昏乱/雪仇等目标减伤。</summary>
    public static bool IsTargetDebuffMitigationStatus(uint statusId) =>
        TargetMitigationStatusIds.Contains(statusId);
}
