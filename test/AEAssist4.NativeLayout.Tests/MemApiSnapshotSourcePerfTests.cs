using System.Numerics;
using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Xunit;
using NativeCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace AEAssist4.NativeLayout.Tests;

/// <summary>需要 unsafe 原生结构体伪造的快照源调用复杂度门禁测试。</summary>
[Trait("gate", "perf")]
public sealed class MemApiSnapshotSourcePerfTests
{
    [Fact]
    public unsafe void MemApiSnapshotSourceWith200EntitiesAnd8PartyMembersAvoidsSearchByIdAndTargetObjectGetters()
    {
        var searchByIdCalls = 0;
        var searchByEntityIdCalls = 0;
        var targetObjectGetterCalls = 0;
        var partyMemberGameObjectCalls = 0;

        var castVtable = new NativeCharacter.CharacterVirtualTable { GetCastInfo = &PresentCastInfo };
        var castingActor = new CharacterWithCast
        {
            Character = new() { VirtualTable = &castVtable },
            Cast = new()
            {
                IsCasting = true,
                ActionId = 42,
                TargetId = new() { Id = 0x100000001UL },
                CurrentCastTime = 1.0f,
                TotalCastTime = 2.0f
            }
        };
        var castingAddress = (nint)(&castingActor);

        var objects = new IGameObject[200];
        for (var i = 0; i < objects.Length; i++)
        {
            var entityId = (uint)(i + 1);
            var gameObjectId = 0x100000000UL + entityId;
            var targetGameObjectId = 0x100000000UL + (uint)((i + 1) % 200 + 1);
            var address = i % 10 == 0 ? castingAddress : nint.Zero;
            objects[i] = DispatchProxyStub.Create<IBattleNpc>((method, _) =>
            {
                switch (method.Name)
                {
                    case "get_Address":
                        return address;
                    case "get_EntityId":
                        return entityId;
                    case "get_GameObjectId":
                        return gameObjectId;
                    case "get_BaseId":
                        return 1000u + entityId;
                    case "get_ObjectKind":
                        return ObjectKind.BattleNpc;
                    case "get_Position":
                        return new Vector3(i, 0, 0);
                    case "get_HitboxRadius":
                        return 0.5f;
                    case "get_IsTargetable":
                        return true;
                    case "get_CurrentHp":
                    case "get_MaxHp":
                        return 10_000u;
                    case "get_StatusFlags":
                        return StatusFlags.Hostile | StatusFlags.InCombat;
                    case "get_TargetObjectId":
                        return targetGameObjectId;
                    case "get_TargetObject":
                        targetObjectGetterCalls++;
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });
        }

        var partyMembers = new Dalamud.Game.ClientState.Party.IPartyMember[8];
        for (var i = 0; i < partyMembers.Length; i++)
        {
            var memberEntityId = (uint)(i + 1);
            partyMembers[i] = DispatchProxyStub.Create<Dalamud.Game.ClientState.Party.IPartyMember>((method, _) =>
                method.Name switch
                {
                    "get_EntityId" => memberEntityId,
                    "get_GameObject" => CountPartyGameObject(ref partyMemberGameObjectCalls),
                    _ => DispatchProxyStub.Default(method.ReturnType)
                });
        }

        var table = DispatchProxyStub.Create<IObjectTable>((method, _) => method.Name switch
        {
            "get_LocalPlayer" => null,
            "GetEnumerator" => ((IEnumerable<IGameObject>)objects).GetEnumerator(),
            "SearchById" => CountSearchById(ref searchByIdCalls),
            "SearchByEntityId" => CountSearchById(ref searchByEntityIdCalls),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var party = DispatchProxyStub.Create<IPartyList>((method, args) => method.Name switch
        {
            "get_Length" => partyMembers.Length,
            "get_Item" => partyMembers[(int)args![0]!],
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var combat = DispatchProxyStub.Create<IMemApiCombat>((_, _) => false);
        var target = DispatchProxyStub.Create<IMemApiTarget>((method, _) => method.Name == nameof(IMemApiTarget.CanAttackBattleNpc)
            ? true
            : DispatchProxyStub.Default(method.ReturnType));
        var data = DispatchProxyStub.Create<IMemApiData>((_, _) => false);

        var source = new MemApiCombatFrameSnapshotSource(
            clientState: null!, playerState: null!, objectTable: table, partyList: party, targetManager: null!,
            condition: null!, jobGauges: null!, countdown: null!, duty: null!, actions: null!, combat: combat,
            target: target, potions: null!, clock: null!, data: data);

        var entityBuffer = new EntitySnapshot[256];
        var partyBuffer = new PartyMemberSnapshot[8];
        var statusBuffer = new StatusSnapshot[64];

        Assert.True(source.TryCopyEntities(entityBuffer, out var entityCount));
        Assert.True(source.TryCopyParty(partyBuffer, out var partyCount));
        Assert.True(source.TryCopyStatuses(statusBuffer, out var statusCount));

        Assert.Equal(200, entityCount);
        Assert.Equal(8, partyCount);
        Assert.Equal(0, statusCount);
        Assert.Equal(0, searchByIdCalls);
        Assert.Equal(0, searchByEntityIdCalls);
        Assert.Equal(0, targetObjectGetterCalls);
        Assert.Equal(0, partyMemberGameObjectCalls);
        Assert.Equal(1u, entityBuffer[0].CastTargetObjectId);
        Assert.Equal(2u, entityBuffer[0].CurrentTargetObjectId);
    }

    [UnmanagedCallersOnly]
    private static unsafe CastInfo* PresentCastInfo(NativeCharacter* character) =>
        &((CharacterWithCast*)character)->Cast;

    private struct CharacterWithCast
    {
        public NativeCharacter Character;
        public CastInfo Cast;
    }

    private static IGameObject? CountSearchById(ref int counter)
    {
        counter++;
        return null;
    }

    private static IGameObject? CountPartyGameObject(ref int counter)
    {
        counter++;
        return null;
    }
}
