using AEAssist4.Framework.Di;
using FFXIVClientStructs.FFXIV.Client.Game.Event;

namespace AEAssist4.Framework.MemApi;

/// <summary>深层迷宫 <c>InstanceContentDeepDungeon</c> 只读适配器（仅主框架线程安全查询）。</summary>
[Service(typeof(IMemApiDeepDungeon))]
internal sealed unsafe class MemApiDeepDungeon : IMemApiDeepDungeon
{
    private const ulong InvalidEntityId = 0xE000_0000;
    private const int PassageOpenFlagOffset = 0x20C6;

    public bool TryReadSnapshot(DeepDungeonSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        try
        {
            var eventFramework = EventFramework.Instance();
            if (eventFramework == null)
                return false;

            var dd = eventFramework->GetInstanceContentDeepDungeon();
            if (dd == null)
                return false;

            snapshot.DeepDungeonId = dd->DeepDungeonId;
            snapshot.Floor = dd->Floor;
            snapshot.Tileset = dd->LayoutInitializationType switch
            {
                1 => 0,
                2 => 1,
                5 => 2,
                _ => 0xFF
            };
            snapshot.WeaponLevel = dd->WeaponLevel;
            snapshot.ArmorLevel = dd->ArmorLevel;
            snapshot.SyncedGearLevel = dd->SyncedGearLevel;
            snapshot.HoardCount = dd->HoardCount;
            snapshot.ReturnProgress = dd->ReturnProgress;
            snapshot.PassageProgress = dd->PassageProgress;

            byte passageFlag = 0;
            if (NativeCaptureMemory.TryCopy((byte*)dd + PassageOpenFlagOffset, new Span<byte>(ref passageFlag)))
                snapshot.PassageOpen = (passageFlag & 1) != 0;
            else
                snapshot.PassageOpen = false;

            var roomCount = Math.Min(snapshot.RoomFlags.Length, dd->MapData.Length);
            for (var i = 0; i < roomCount; i++)
                snapshot.RoomFlags[i] = (byte)dd->MapData[i];
            for (var i = roomCount; i < snapshot.RoomFlags.Length; i++)
                snapshot.RoomFlags[i] = 0;

            var partyCount = Math.Min(snapshot.PartyRooms.Length, dd->Party.Length);
            for (var i = 0; i < partyCount; i++)
            {
                ref var member = ref dd->Party[i];
                var entityId = member.EntityId == InvalidEntityId ? 0UL : member.EntityId;
                snapshot.PartyRooms[i] = new DeepDungeonPartyRoomState(entityId, SanitizeRoom(member.RoomIndex));
            }
            for (var i = partyCount; i < snapshot.PartyRooms.Length; i++)
                snapshot.PartyRooms[i] = default;

            var pomanderCount = Math.Min(snapshot.Pomanders.Length, dd->Items.Length);
            for (var i = 0; i < pomanderCount; i++)
            {
                ref var item = ref dd->Items[i];
                snapshot.Pomanders[i] = new DeepDungeonPomanderState(item.Count, item.Flags);
            }
            for (var i = pomanderCount; i < snapshot.Pomanders.Length; i++)
                snapshot.Pomanders[i] = default;

            var chestCount = Math.Min(snapshot.Chests.Length, dd->Chests.Length);
            for (var i = 0; i < chestCount; i++)
            {
                ref var chest = ref dd->Chests[i];
                snapshot.Chests[i] = new DeepDungeonChestState(chest.ChestType, SanitizeRoom(chest.RoomIndex));
            }
            for (var i = chestCount; i < snapshot.Chests.Length; i++)
                snapshot.Chests[i] = default;

            var magiciteCount = Math.Min(snapshot.Magicite.Length, dd->Magicite.Length);
            for (var i = 0; i < magiciteCount; i++)
                snapshot.Magicite[i] = dd->Magicite[i];
            for (var i = magiciteCount; i < snapshot.Magicite.Length; i++)
                snapshot.Magicite[i] = 0;

            return true;
        }
        catch (InvalidOperationException)
        {
            // 脱离游戏进程（无头测试 / 模拟器）时 EventFramework.Instance() 抛 InvalidOperationException。
            return false;
        }
    }

    private static byte SanitizeRoom(sbyte roomIndex) => roomIndex < 0 ? (byte)0 : (byte)roomIndex;
}
