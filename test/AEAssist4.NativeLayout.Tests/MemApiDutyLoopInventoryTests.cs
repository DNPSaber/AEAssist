using System.Runtime.InteropServices;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Xunit;

namespace AEAssist4.NativeLayout.Tests;

/// <summary>Inventory counts and company data must come from a complete sample.</summary>
[Collection("NativeActionManagerStubs")]
public sealed unsafe class MemApiDutyLoopInventoryTests
{
    [Fact]
    public void IncompleteBagDiscardsEarlierCountsAndCompanyState()
    {
        var player = DispatchProxyStub.Create<IPlayerState>((method, _) => method.Name switch
        {
            "get_IsLoaded" => true,
            "get_ContentId" => 17UL,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var conditions = DispatchProxyStub.Create<ICondition>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var port = new MemApiDutyLoop(null!, player, null!, conditions, null!, null!, null!);
        InventoryContainer* bags = stackalloc InventoryContainer[4];
        InventoryItem* items = stackalloc InventoryItem[140];
        new Span<InventoryItem>(items, 140).Clear();
        for (var i = 0; i < 4; i++)
            bags[i] = new InventoryContainer { IsLoaded = true, Size = 35, Items = items + 35 * i };
        items[0] = new InventoryItem { ItemId = 10, Quantity = 3 };
        items[34] = new InventoryItem { ItemId = 11, Quantity = 9 };
        items[139] = new InventoryItem { ItemId = 10, Quantity = 4 };
        var inventory = new InventoryManager { Inventories = bags };
        var state = new PlayerState { GrandCompany = 2 };
        try
        {
            InventoryManager.Addresses.Instance.Value = (nint)(&inventory);
            PlayerState.Addresses.Instance.Value = (nint)(&state);
            InventoryManager.Addresses.GetInventoryContainer.Value = (nint)(delegate* unmanaged<InventoryManager*, InventoryType, InventoryContainer*>)&Container;
            InventoryManager.Addresses.GetEmptySlotsInBag.Value = (nint)(delegate* unmanaged<InventoryManager*, uint>)&Free;
            InventoryManager.Addresses.GetCompanySeals.Value = (nint)(delegate* unmanaged<InventoryManager*, byte, uint>)&Seals;
            InventoryManager.Addresses.GetMaxCompanySeals.Value = (nint)(delegate* unmanaged<InventoryManager*, byte, uint>)&MaxSeals;
            PlayerState.Addresses.GetGrandCompanyRank.Value = (nint)(delegate* unmanaged<PlayerState*, byte>)&Rank;

            Assert.True(port.TryRead(out var snapshot));
            Assert.Equal(new DutyLoopSnapshot(137, 200, 2000), snapshot);
            Assert.True(port.TryCount(10, out var count));
            Assert.Equal(7, count);
            Assert.True(port.TryCount(12, out count));
            Assert.Equal(0, count);

            var delivery = port.Start(DutyLoopAction.TurnIn, new DutyLoopOptions());
            Assert.Equal("Grand Company rank is too low for expert delivery.", delivery.Reason);

            bags[3].IsLoaded = false;
            Assert.False(port.TryCount(10, out count));
            Assert.Equal(0, count);
            Assert.False(port.TryRead(out snapshot));
            Assert.Equal(default, snapshot);
        }
        finally
        {
            InventoryManager.Addresses.Instance.Value = 0;
            PlayerState.Addresses.Instance.Value = 0;
            InventoryManager.Addresses.GetInventoryContainer.Value = 0;
            InventoryManager.Addresses.GetEmptySlotsInBag.Value = 0;
            InventoryManager.Addresses.GetCompanySeals.Value = 0;
            InventoryManager.Addresses.GetMaxCompanySeals.Value = 0;
            PlayerState.Addresses.GetGrandCompanyRank.Value = 0;
        }
    }

    [UnmanagedCallersOnly]
    private static InventoryContainer* Container(InventoryManager* inventory, InventoryType type) =>
        (uint)type < 4 ? inventory->Inventories + (int)type : null;

    [UnmanagedCallersOnly]
    private static uint Free(InventoryManager* _) => 137;

    [UnmanagedCallersOnly]
    private static uint Seals(InventoryManager* _, byte company) => 100u * company;

    [UnmanagedCallersOnly]
    private static uint MaxSeals(InventoryManager* _, byte company) => 1000u * company;

    [UnmanagedCallersOnly]
    private static byte Rank(PlayerState* _) => 5;
}
