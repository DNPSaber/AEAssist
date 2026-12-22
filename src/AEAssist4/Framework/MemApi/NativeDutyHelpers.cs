using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace AEAssist4.Framework.MemApi;

// 只在框架线程读取亲信/剧情辅助器/冒险者小队成员 ID。
// Dalamud IBuddyList 仍把 BattleBuddies[0..2] 视作战斗伙伴（实际 [0] 为陆行鸟、[1] 为召唤兽），
// 副本无陆行鸟时 Length 恒为 0 且 8 人亲信讨伐最多有 7 名 NPC；此处直接读取原生 DutyHelperInfo。
internal static unsafe class NativeDutyHelpers
{
    public const int MaxSlots = 7;

    internal delegate int EntityIdReader(Span<uint> destination);

    public static int CopyEntityIds(Span<uint> destination)
    {
        var ui = UIState.StaticAddressPointers.pInstance;
        if (ui == null)
            return 0;

        return CopyEntityIds(&ui->Buddy, destination);
    }

    internal static int CopyEntityIds(Buddy* buddy, Span<uint> destination)
    {
        if (buddy == null || destination.IsEmpty)
            return 0;

        var helpers = buddy->DutyHelperInfo.DutyHelpers;
        if (helpers == null)
            return 0;

        var companionId = buddy->CompanionInfo.Companion != null ? buddy->CompanionInfo.Companion->EntityId : 0u;
        var petId = buddy->PetInfo.Pet != null ? buddy->PetInfo.Pet->EntityId : 0u;
        var slotCount = buddy->DutyHelperInfo.ENpcIds.Length;
        var count = 0;
        for (var index = 0; index < slotCount && count < destination.Length; index++)
        {
            var id = helpers[index].EntityId;
            if (id is 0 or 0xE0000000 || id == companionId || id == petId)
                continue;
            destination[count++] = id;
        }

        return count;
    }
}
