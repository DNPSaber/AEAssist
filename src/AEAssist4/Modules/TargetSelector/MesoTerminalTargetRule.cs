using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.TargetSelector;

// 永久幽界中央终端老二：按罪犯被捕状态匹配处刑人，优先击破自己牢狱旁的焦热刑具。
[Service(typeof(IDutyTargetRule))]
internal sealed class MesoTerminalTargetRule : IDutyTargetRule
{
    private const uint TerritoryId = 1292;
    private const uint ContentId = 1028;
    private const uint HellmakerDataId = 18642;
    private const uint PrisonerAlpha = 4542;
    private const uint PrisonerDelta = 4545;
    private const uint FugitiveFromJustice = 4550;
    private const float HellmakerCellRangeYalms = 12f;

    private static readonly DutyTargetRuleInfo RuleInfo = new(
        "meso_terminal",
        "target_selector.duty_rules.meso_terminal.name", // 永久幽界中央终端
        "target_selector.duty_category.dungeon", // 4人迷宫
        "target_selector.duty_rules.meso_terminal.scope", // 老二 · 处刑人
        "target_selector.duty_rules.meso_terminal.desc", // 按「罪犯被捕」状态只打对应处刑人，优先击破牢狱旁焦热刑具
        "target_selector.duty_rules.meso_terminal.detail_desc", // 开场未分配状态时跳过已带「捉拿罪犯」的处刑人
        DisplayOrder: 20);

    public IReadOnlyCollection<uint> TerritoryIds { get; } = [TerritoryId];

    public DutyTargetRuleInfo? Info => RuleInfo;

    public bool IsMechanicTarget(in CombatFrame frame, in EntitySnapshot candidate) =>
        candidate.DataId == HellmakerDataId && Applies(frame);

    public int? GetPriority(in CombatFrame frame, in EntitySnapshot candidate)
    {
        if (!Applies(frame))
            return 0;

        var (prisonerStatus, captorStatus) = HeadsmanStatuses(candidate.DataId);
        var isHellmaker = candidate.DataId == HellmakerDataId;
        if (!isHellmaker && prisonerStatus == 0)
            return 0;

        var playerId = frame.Player.ObjectId;
        if (FrameQuery.Status(frame, playerId, FugitiveFromJustice) is not null)
            return isHellmaker ? null : 0;

        // 罪犯被捕是常驻状态，剩余时间为 0 时也按状态是否存在匹配。
        var assignment = GetPrisonerStatus(frame, playerId);
        if (isHellmaker)
            return assignment != 0 && IsInAssignedCell(frame, candidate, assignment) ? 1 : null;

        if (assignment != 0)
            return assignment == prisonerStatus ? 0 : null;

        // 开场捉拿罪犯生效前可以攻击；敌方已经带标记时等待自己的状态或破狱。
        return FrameQuery.Status(frame, candidate.ObjectId, captorStatus) is null ? 0 : null;
    }

    private static bool Applies(in CombatFrame frame) =>
        frame.Header.TerritoryId == TerritoryId && frame.Encounter.ContentId is null or ContentId;

    private static (uint Prisoner, uint Captor) HeadsmanStatuses(uint dataId) => dataId switch
    {
        18576 => (PrisonerAlpha, 4546), // 绯红 α
        18577 => (4543, 4547),          // 黄褐 β
        18578 => (4544, 4548),          // 苍蓝 γ
        18579 => (PrisonerDelta, 4549), // 翠绿 δ
        _ => default
    };

    private static uint GetPrisonerStatus(in CombatFrame frame, ulong playerId)
    {
        for (var statusId = PrisonerAlpha; statusId <= PrisonerDelta; statusId++)
            if (FrameQuery.Status(frame, playerId, statusId) is not null)
                return statusId;
        return 0;
    }

    private static bool IsInAssignedCell(in CombatFrame frame, in EntitySnapshot hellmaker, uint assignment)
    {
        // 刑具没有分配状态。用对应处刑人的位置区分同场两只刑具，玩家走位时归属不变。
        foreach (ref readonly var entity in frame.Entities.Span)
            if (HeadsmanStatuses(entity.DataId).Prisoner == assignment && entity.IsDead == false
                && FrameQuery.HitboxDistanceYalms(entity, hellmaker) is <= HellmakerCellRangeYalms)
                return true;
        return false;
    }
}
