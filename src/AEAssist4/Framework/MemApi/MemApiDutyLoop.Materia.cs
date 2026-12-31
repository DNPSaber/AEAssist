using AEAssist4.DutyFlow;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;
using static AEAssist4.DutyFlow.DutyFlowPortResult;

namespace AEAssist4.Framework.MemApi;

internal sealed unsafe partial class MemApiDutyLoop
{
    private const string DrExtract = "/pdr materialize";
    private static readonly InventoryType[] GearPages =
    [
        InventoryType.EquippedItems, InventoryType.Inventory1, InventoryType.Inventory2,
        InventoryType.Inventory3, InventoryType.Inventory4, InventoryType.ArmoryMainHand,
        InventoryType.ArmoryOffHand, InventoryType.ArmoryHead, InventoryType.ArmoryBody,
        InventoryType.ArmoryHands, InventoryType.ArmoryLegs, InventoryType.ArmoryFeets,
        InventoryType.ArmoryEar, InventoryType.ArmoryNeck, InventoryType.ArmoryWrist, InventoryType.ArmoryRings
    ];

    // DR 将已启用模块的子命令动态列在 /pdr 帮助中。只检查完整命令，不假定装了插件就有该功能。
    internal static bool AdvertisesMateria(string? help)
    {
        foreach (var line in help.AsSpan().EnumerateLines())
        {
            var text = line.TrimStart();
            if (text.StartsWith(DrExtract, StringComparison.OrdinalIgnoreCase) &&
                (text.Length == DrExtract.Length || char.IsWhiteSpace(text[DrExtract.Length]))) return true;
        }
        return false;
    }

    internal static bool HasDrMateria(IDalamudPluginInterface plugin, ICommandManager? manager)
        => manager != null && plugin.InstalledPlugins.Any(p => p.IsLoaded && p.InternalName == "DailyRoutines") &&
           manager.Commands.TryGetValue("/pdr", out var command) && AdvertisesMateria(command.HelpMessage);

    private readonly record struct GearSlot(InventoryType Page, int Index, uint Item, ulong Crafter, bool Hq);
    private readonly List<GearSlot> _bonded = [];
    private HashSet<uint>? _materiaIds;
    private int _initialMateria;

    private bool ReadMateria(bool first, out int remaining, out int count)
    {
        remaining = count = 0;
        var inventory = InventoryManager.Instance();
        if (inventory == null) return false;
        if (_materiaIds == null)
        {
            var ids = new HashSet<uint>();
            foreach (var row in data.GetExcelSheet<Materia>())
                foreach (var item in row.Item)
                    if (item.RowId != 0) ids.Add(item.RowId);
            if (ids.Count == 0) return false;
            _materiaIds = ids;
        }
        foreach (var page in GearPages)
        {
            var bag = inventory->GetInventoryContainer(page);
            if (bag == null || !bag->IsLoaded || bag->Items == null || bag->Size <= 0) return false;
            var mainBag = page is >= InventoryType.Inventory1 and <= InventoryType.Inventory4;
            if (!first && !mainBag) continue;
            for (var i = 0; i < bag->Size; i++)
            {
                var slot = &bag->Items[i];
                if (slot->ItemId == 0 || slot->IsSymbolic) continue;
                if (mainBag && _materiaIds.Contains(slot->ItemId)) count += slot->Quantity;
                if (!first || slot->SpiritbondOrCollectability != 10000 || slot->Quantity != 1) continue;
                if (!data.GetExcelSheet<Item>().TryGetRow(slot->ItemId, out var item)) return false;
                if (item.EquipSlotCategory.RowId != 0)
                    _bonded.Add(new(page, i, slot->ItemId, slot->CrafterContentId, slot->IsHighQuality()));
            }
        }
        foreach (var gear in _bonded)
        {
            var bag = inventory->GetInventoryContainer(gear.Page);
            if (bag == null || bag->Items == null || gear.Index >= bag->Size) return false;
            var slot = &bag->Items[gear.Index];
            if (slot->ItemId != gear.Item || slot->CrafterContentId != gear.Crafter ||
                slot->IsHighQuality() != gear.Hq || slot->IsSymbolic || slot->SpiritbondOrCollectability > 10000)
                return false;
            if (slot->SpiritbondOrCollectability == 10000) remaining++;
        }
        return true;
    }

    private DutyFlowPortResult StartDrMateria()
    {
        _bonded.Clear();
        if (!HasDrMateria(plugins, commands)) return Failed("Daily Routines · /pdr materialize unavailable.");
        if (!ReadMateria(true, out var remaining, out _initialMateria)) return Failed("Cannot read gear or inventory.");
        if (remaining == 0) return Succeeded;
        if (_initial.FreeSlots == 0) return Failed("No free inventory slots for materia.");
        var agent = AgentMaterialize.Instance();
        if (agent == null || agent->IsAgentActive()) return Failed("Materia extraction window is already in use.");
        Begin(Stage.DrMateria);
        if (TryRunCommand(DrExtract))
            return Waiting("Daily Routines · materialize");
        _stage = Stage.Idle;
        _bonded.Clear();
        return Failed("Materia command rejected.");
    }

    // 装备精炼度和背包中的魔晶石可能分帧更新。命令已接收不等于所有物品已精炼。
    internal static bool ExtractionConfirmed(int expected, int remaining, int gained, bool active)
        => expected > 0 && remaining == 0 && gained == expected && !active;

    private DutyFlowPortResult PollDrMateria()
    {
        if (!TryRead(out _) || !ReadMateria(false, out var remaining, out var count))
            return Failed("Materia extraction interrupted or equipment changed.");
        var agent = AgentMaterialize.Instance();
        if (agent == null) return Failed("Materia extraction window unavailable.");
        if (!ExtractionConfirmed(_bonded.Count, remaining, count - _initialMateria, agent->IsAgentActive()))
            return Waiting("Daily Routines · materialize");
        _bonded.Clear();
        _stage = Stage.Idle;
        return Succeeded;
    }
}
