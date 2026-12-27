using System.Collections.Frozen;

namespace AEAssist4.Framework.MemApi;

/// <summary>会替换玩家默认技能栏或阻断常规技能施放的变身/角色扮演状态目录（对齐 BossModReborn <c>Transformation.cs</c> 的 16 个核心状态）。</summary>
public static class TransformationStatusCatalog
{
    private static readonly uint[] RawStatusIds =
    [
        1534u, // RolePlaying（绝大多数单人剧情战）
        2760u, // BorrowedFlesh（晓月主线冰冷之境）
        2379u, // FreshPerspective（蓝宝石神兵任务）
        2633u, // Program000000（尼尔三号本黑客阶段）
        2632u, // ProgramFFFFFFF（尼尔三号本黑客阶段）
        1448u, // Transfiguration（斯卡拉遗迹二号 Boss）
        565u,  // Transfiguration（死宫变身魔土器）
        439u,  // Toad（死宫青蛙）
        1546u, // Odder（天之御柱水獭）
        3502u, // Owlet（正统优雷卡猫头鹰）
        1284u, // Out of the Action（巴儿达木霸道二号 Boss 等）
        404u,  // Transporting（搬运状态，虽非变身但禁用常规动作）
        4235u, // Rage（新月岛狂战士狂暴，禁用全部动作与移动）
        4376u, // Transporting（新月岛搬运变体）
        4586u, // Away with the Fae（朝圣交错路）
        4708u, // Transfiguration（朝圣交错路变身）
    ];

    /// <summary>全部 16 个变身/动作替换状态 ID 的只读跨度。</summary>
    public static ReadOnlySpan<uint> StatusIds => RawStatusIds;

    /// <summary>O(1) 查找集合。</summary>
    public static FrozenSet<uint> StatusIdSet { get; } = RawStatusIds.ToFrozenSet();

    /// <summary>判断给定状态 ID 是否属于动作替换/阻断型变身状态。</summary>
    public static bool IsTransformationStatus(uint statusId) =>
        statusId != 0 && StatusIdSet.Contains(statusId);
}
