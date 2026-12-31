using System.Runtime.InteropServices;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina;
using Lumina.Data;
using Lumina.Excel;
using Xunit;

namespace AEAssist4.NativeLayout.Tests;

/// <summary>验证 MemApiAction.CanQueueGcd 的 500ms 队列窗对齐（与 CombatScheduler.ActionQueueWindowMs 一致）。</summary>
[CollectionDefinition("NativeActionManagerStubs", DisableParallelization = true)]
public sealed class NativeActionManagerStubsCollection;

/// <summary>验证 MemApiAction 500ms GCD 队列窗与边界条件行为。</summary>
[Collection("NativeActionManagerStubs")]
public sealed class MemApiActionQueueLeadRegressionTests
{
    [ThreadStatic]
    private static StubState? _stub;

    [Fact]
    public void CanQueueGcdAccepts480MsAnd500MsWithinAligned500MsWindowAndRejects510Ms()
    {
        var player = DispatchProxyStub.Create<IPlayerCharacter>((m, _) => DispatchProxyStub.Default(m.ReturnType));
        var objects = DispatchProxyStub.Create<IObjectTable>((m, _) => m.Name == "get_LocalPlayer" ? player : DispatchProxyStub.Default(m.ReturnType));
        var playerState = DispatchProxyStub.Create<IPlayerState>((m, _) => DispatchProxyStub.Default(m.ReturnType));
        var clock = DispatchProxyStub.Create<IClock>((m, _) => DispatchProxyStub.Default(m.ReturnType));
        var api = new MemApiAction(new NullDataManager(), objects, playerState, clock);

        var state = new StubState
        {
            Manager = new ActionManager { ActionQueued = false },
            GroupDurationSeconds = { [57] = 2.14f },
            GroupDetails = { [57] = new RecastDetail { IsActive = true, ActionId = 7485, Elapsed = 1.65f, Total = 2.14f } }
        };

        WithNativeStub(state, () =>
        {
            // Remaining GCD = (2.14 - 1.65) * 1000 = 490ms -> inside aligned 500ms lead window!
            Assert.True(api.CanQueueGcd(36965u, cooldownRemainingMs: 490f, targetObjectId: 0xE000_0000UL));
            Assert.True(api.CanQueueGcd(7488u, cooldownRemainingMs: 480f, targetObjectId: 0xE000_0000UL));
            // Cooldown exceeding remaining GCD + 1ms is still rejected.
            Assert.False(api.CanQueueGcd(36965u, cooldownRemainingMs: 495f, targetObjectId: 0xE000_0000UL));
        });

        var state510 = new StubState
        {
            Manager = new ActionManager { ActionQueued = false },
            GroupDurationSeconds = { [57] = 2.14f },
            GroupDetails = { [57] = new RecastDetail { IsActive = true, ActionId = 7485, Elapsed = 1.63f, Total = 2.14f } }
        };

        WithNativeStub(state510, () =>
        {
            // Remaining GCD = 510ms -> outside 500ms lead window.
            Assert.False(api.CanQueueGcd(36965u, cooldownRemainingMs: 510f, targetObjectId: 0xE000_0000UL));
        });
    }

    private static unsafe void WithNativeStub(StubState state, Action body)
    {
        var pinnedDetails = new GCHandle[64];
        var managerPin = default(GCHandle);
        try
        {
            foreach (var pair in state.GroupDetails)
            {
                var boxed = new[] { pair.Value };
                var handle = GCHandle.Alloc(boxed, GCHandleType.Pinned);
                pinnedDetails[pair.Key] = handle;
                state.GroupDetailPointers[pair.Key] = (nint)handle.AddrOfPinnedObject();
            }

            var managerBox = new[] { state.Manager };
            managerPin = GCHandle.Alloc(managerBox, GCHandleType.Pinned);
            state.ManagerPointer = (nint)managerPin.AddrOfPinnedObject();

            _stub = state;
            ActionManager.Addresses.Instance.Value = state.ManagerPointer;
            ActionManager.Addresses.GetAdjustedActionId.Value = (nint)(delegate* unmanaged<ActionManager*, uint, uint>)&StubGetAdjustedActionId;
            ActionManager.Addresses.GetRecastGroupDetail.Value = (nint)(delegate* unmanaged<ActionManager*, int, RecastDetail*>)&StubGetRecastGroupDetail;
            ActionManager.Addresses.GetRecastTimeForGroup.Value = (nint)(delegate* unmanaged<ActionManager*, int, float>)&StubGetRecastTimeForGroup;
            ActionManager.Addresses.GetActionStatus.Value = (nint)(delegate* unmanaged<ActionManager*, ActionType, uint, ulong, byte, byte, uint*, uint>)&StubGetActionStatus;

            body();
        }
        finally
        {
            _stub = null;
            ActionManager.Addresses.Instance.Value = 0;
            ActionManager.Addresses.GetAdjustedActionId.Value = 0;
            ActionManager.Addresses.GetRecastGroupDetail.Value = 0;
            ActionManager.Addresses.GetRecastTimeForGroup.Value = 0;
            ActionManager.Addresses.GetActionStatus.Value = 0;

            if (managerPin.IsAllocated)
                managerPin.Free();
            for (var i = 0; i < pinnedDetails.Length; i++)
            {
                if (pinnedDetails[i].IsAllocated)
                    pinnedDetails[i].Free();
            }
        }
    }

    [UnmanagedCallersOnly]
    private static unsafe uint StubGetAdjustedActionId(ActionManager* _, uint actionId) => actionId;

    [UnmanagedCallersOnly]
    private static unsafe RecastDetail* StubGetRecastGroupDetail(ActionManager* _, int group) =>
        _stub is { } s && s.GroupDetailPointers.TryGetValue(group, out var ptr) ? (RecastDetail*)ptr : null;

    [UnmanagedCallersOnly]
    private static unsafe float StubGetRecastTimeForGroup(ActionManager* _, int group) =>
        _stub is { } s && s.GroupDurationSeconds.TryGetValue(group, out var sec) ? sec : 2.5f;

    [UnmanagedCallersOnly]
    private static unsafe uint StubGetActionStatus(ActionManager* _, ActionType __, uint ___, ulong ____, byte _____, byte ______, uint* _______) => 0u;

    private sealed class StubState
    {
        public ActionManager Manager;
        public nint ManagerPointer;
        public Dictionary<int, float> GroupDurationSeconds { get; } = [];
        public Dictionary<int, RecastDetail> GroupDetails { get; } = [];
        public Dictionary<int, nint> GroupDetailPointers { get; } = [];
    }

    private sealed class NullDataManager : IDataManager
    {
        public ExcelModule Excel => null!;
        public GameData GameData => null!;
        public bool HasModifiedGameDataFiles => false;
        public ClientLanguage Language => ClientLanguage.English;
        public bool FileExists(string path) => false;
        public FileResource GetFile(string path) => throw new NotImplementedException();
        public T GetFile<T>(string path) where T : FileResource => throw new NotImplementedException();
        public Task<T> GetFileAsync<T>(string path, CancellationToken cancellationToken) where T : FileResource => throw new NotImplementedException();
        public ExcelSheet<T> GetExcelSheet<T>(ClientLanguage? language = null, string? name = null) where T : struct, IExcelRow<T> => null!;
        public SubrowExcelSheet<T> GetSubrowExcelSheet<T>(ClientLanguage? language = null, string? name = null) where T : struct, IExcelSubrow<T> => null!;
    }
}
