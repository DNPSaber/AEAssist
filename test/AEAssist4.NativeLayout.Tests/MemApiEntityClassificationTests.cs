using System.Numerics;
using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Party;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Xunit;
using NativeCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace AEAssist4.NativeLayout.Tests;

/// <summary>验证真机帧适配器的敌对分类、读条目标和目标标记。</summary>
public sealed class MemApiEntityClassificationTests
{
    [Theory]
    [InlineData(0, 1, false)]
    [InlineData(4, 5, false)]
    [InlineData(5, null, false)]
    [InlineData(8, null, true)]
    [InlineData(9, null, true)]
    [InlineData(13, null, false)]
    [InlineData(14, 6, false)]
    [InlineData(16, 8, false)]
    public void NativeTargetMarkersRecognizeAttackAndIgnoreSlotsByFullObjectId(int slot, int? attackNumber, bool ignore)
    {
        const ulong gameObjectId = 0x200000007;
        var controller = new MarkingController();
        controller.Markers[slot].Id = gameObjectId;

        Assert.Equal(attackNumber, (int?)NativeTargetMarkers.AttackNumberOf(controller.Markers, gameObjectId));
        Assert.Equal(ignore, NativeTargetMarkers.HasIgnoreMarker(controller.Markers, gameObjectId));
        Assert.Null(NativeTargetMarkers.AttackNumberOf(controller.Markers, 7));
        Assert.False(NativeTargetMarkers.HasIgnoreMarker(controller.Markers, 7));
    }

    [Fact]
    public unsafe void NativeDutyHelpersReadsOnlyDutyHelpersFromNativeBuddyLayout()
    {
        var buddy = default(Buddy);
        Span<uint> ids = stackalloc uint[NativeDutyHelpers.MaxSlots];
        fixed (Buddy.BuddyMember* slots = buddy.BattleBuddies)
        {
            buddy.CompanionInfo.Companion = &slots[0];
            buddy.PetInfo.Pet = &slots[1];
            buddy.DutyHelperInfo.DutyHelpers = &slots[2];

            // 4 人亲信副本（SCH-T1114 布局）：[0] 无陆行鸟、[1] 小仙女、[2..4] 三名 NPC。
            slots[0].EntityId = 0xE0000000u;
            slots[1].EntityId = 1073778511u;
            slots[2].EntityId = 1073778496u;
            slots[3].EntityId = 1073778497u;
            slots[4].EntityId = 1073778498u;
            for (var i = 5; i < 9; i++)
                slots[i].EntityId = 0xE0000000u;

            Assert.Equal(3, NativeDutyHelpers.CopyEntityIds(&buddy, ids));
            Assert.Equal([1073778496u, 1073778497u, 1073778498u], ids[..3].ToArray());

            // 野外带陆行鸟与召唤兽时不得误把前两槽当作小队成员。
            slots[0].EntityId = 200u;
            slots[1].EntityId = 201u;
            for (var i = 2; i < 9; i++)
                slots[i].EntityId = 0xE0000000u;

            Assert.Equal(0, NativeDutyHelpers.CopyEntityIds(&buddy, ids));

            // 8 人剧情辅助器讨伐：全部 7 名 NPC 都应保留，且中间空槽不提前截断。
            slots[0].EntityId = 0xE0000000u;
            slots[1].EntityId = 0xE0000000u;
            for (var i = 0; i < 7; i++)
                slots[2 + i].EntityId = 301u + (uint)i;

            Assert.Equal(7, NativeDutyHelpers.CopyEntityIds(&buddy, ids));
            Assert.Equal([301u, 302u, 303u, 304u, 305u, 306u, 307u], ids[..7].ToArray());

            slots[4].EntityId = 0xE0000000u;
            Assert.Equal(6, NativeDutyHelpers.CopyEntityIds(&buddy, ids));
            Assert.Equal([301u, 302u, 304u, 305u, 306u, 307u], ids[..6].ToArray());

            // 原生指针缺失时安全返回 0。
            buddy.DutyHelperInfo.DutyHelpers = null;
            Assert.Equal(0, NativeDutyHelpers.CopyEntityIds(&buddy, ids));
        }
    }

    [Fact]
    public unsafe void DutySupportPartyIncludesOnlyPlayerAndBattleBuddiesInSpawnOrder()
    {
        var player = DispatchProxyStub.Create<IPlayerCharacter>((method, _) =>
            method.Name == "get_EntityId" ? 1u : DispatchProxyStub.Default(method.ReturnType));
        var actors = new[] { 2u, 3u, 4u, 5u, 99u }
            .Select(id => BattleNpc(id, 1000, new(id, 0, 0), StatusFlags.None)).ToArray();
        var buddy = default(Buddy);
        fixed (Buddy.BuddyMember* slots = buddy.BattleBuddies)
        {
            var buddyPtr = &buddy;
            buddy.CompanionInfo.Companion = &slots[0];
            buddy.PetInfo.Pet = &slots[1];
            buddy.DutyHelperInfo.DutyHelpers = &slots[2];
            slots[0].EntityId = 0xE0000000u;
            slots[1].EntityId = 99u;
            slots[2].EntityId = 4u;
            slots[3].EntityId = 2u;
            slots[4].EntityId = 3u;
            for (var i = 5; i < 9; i++)
                slots[i].EntityId = 0xE0000000u;

            var source = Source([player, .. actors], localPlayer: player,
                dutyHelperIds: destination => NativeDutyHelpers.CopyEntityIds(buddyPtr, destination));
            var entities = new EntitySnapshot[6];
            var party = new PartyMemberSnapshot[8];

            Assert.True(source.TryCopyEntities(entities, out _));
            Assert.True(source.TryCopyParty(party, out var count));
            Assert.Equal(4, count);
            Assert.Equal(new ulong[] { 1, 4, 2, 3 }, party[..count].Select(m => m.ObjectId));
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, party[..count].Select(m => m.Slot));
            Assert.All(party[1..count], member =>
            {
                Assert.False(member.IsDead);
                Assert.True(member.IsTargetable);
                Assert.Equal(new Vector3(member.ObjectId, 0, 0), member.PositionYalms);
                Assert.True(source.TryReadLiveEntity(member.ObjectId, out var live));
                Assert.Equal(CombatEntityCategory.PartyMember, live.Category);
            });
            Assert.All(entities[1..4], actor => Assert.Equal(CombatEntityCategory.PartyMember, actor.Category));
            Assert.Equal(CombatEntityCategory.Friendly, entities[4].Category);
            Assert.Equal(CombatEntityCategory.Friendly, entities[5].Category);

            // 转场时槽位短暂重复或失效，上一帧的队员不能残留。
            slots[2].EntityId = 2u;
            slots[3].EntityId = 2u;
            slots[4].EntityId = 0xE0000000u;
            Assert.True(source.TryCopyEntities(entities, out _));
            Assert.True(source.TryCopyParty(party, out count));
            Assert.Equal(new ulong[] { 1, 2 }, party[..count].Select(m => m.ObjectId));
            Assert.Equal(CombatEntityCategory.Friendly, entities[3].Category);

            slots[2].EntityId = 0u;
            slots[3].EntityId = 0u;
            slots[4].EntityId = 0u;
            Assert.True(source.TryCopyParty(party, out count));
            Assert.Equal(1, count);
            Assert.Equal(player.EntityId, party[0].ObjectId);

            // 8 人亲信讨伐（1 玩家 + 7 NPC）应填满 1..8 号槽位。
            for (var i = 0; i < 7; i++)
                slots[2 + i].EntityId = 10u + (uint)i;
            Assert.True(source.TryCopyParty(party, out count));
            Assert.Equal(8, count);
            Assert.Equal(new ulong[] { 1, 10, 11, 12, 13, 14, 15, 16 }, party[..count].Select(m => m.ObjectId));
            Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, party[..count].Select(m => m.Slot));
        }
    }

    [Fact]
    public void UnavailablePartyMembersDoNotDisplaceThePlayerOrOverflowBuddySlots()
    {
        var player = DispatchProxyStub.Create<IPlayerCharacter>((method, _) =>
            method.Name == "get_EntityId" ? 1u : DispatchProxyStub.Default(method.ReturnType));
        var unavailable = DispatchProxyStub.Create<IPartyMember>((method, _) =>
            method.Name == "get_EntityId" ? 0xE0000000u : DispatchProxyStub.Default(method.ReturnType));
        var members = new IPartyMember?[8];
        members[0] = unavailable;
        var partyList = DispatchProxyStub.Create<IPartyList>((method, args) => method.Name switch
        {
            "get_Length" => members.Length,
            "get_Item" => members[(int)args![0]!],
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var unknown = BattleNpc(0xE0000000, 1000, default, StatusFlags.None);
        var source = Source([player, unknown], localPlayer: player,
            dutyHelperIds: destination => { destination[0] = 2u; return 1; }, party: partyList);
        var party = new PartyMemberSnapshot[8];
        Assert.True(source.TryCopyParty(party, out var count));
        Assert.Equal(new ulong[] { 1, 2 }, party[..count].Select(m => m.ObjectId));
        Assert.Equal(new byte[] { 1, 2 }, party[..count].Select(m => m.Slot));
        Assert.True(source.TryReadLiveEntity(unknown.EntityId, out var entity));
        Assert.Equal(CombatEntityCategory.Friendly, entity.Category);

        members[0] = DispatchProxyStub.Create<IPartyMember>((method, _) =>
            method.Name == "get_EntityId" ? 1u : DispatchProxyStub.Default(method.ReturnType));
        members[7] = DispatchProxyStub.Create<IPartyMember>((method, _) =>
            method.Name == "get_EntityId" ? 8u : DispatchProxyStub.Default(method.ReturnType));
        Assert.True(source.TryCopyParty(party, out count));
        Assert.Equal(new ulong[] { 1, 8, 2 }, party[..count].Select(m => m.ObjectId));
        Assert.Equal(new byte[] { 1, 8, 2 }, party[..count].Select(m => m.Slot));
    }

    [Fact]
    public void BossWithFriendlyBattleNpcsCountsAsOneAndTrainingDummiesRemainAttackable()
    {
        const uint dummyId = 5;
        IGameObject[] objects =
        [
            BattleNpc(1, 19063, new(0, 0, 7), StatusFlags.None),
            BattleNpc(2, 1008, new(1, 0, 6), StatusFlags.InCombat | StatusFlags.Hostile),
            BattleNpc(3, 10490, new(-1, 0, 6), StatusFlags.InCombat),
            BattleNpc(4, 19035, new(1, 0, 7), StatusFlags.InCombat),
            BattleNpc(dummyId, 1000, new(0, 0, 20), StatusFlags.None),
        ];
        var source = Source(objects, dummyId, attackableId: 1);
        var entities = new EntitySnapshot[objects.Length];
        Assert.True(source.TryCopyEntities(entities, out var count));
        var frame = default(CombatFrame) with { Entities = entities.AsMemory(0, count) };
        Assert.Equal(1, FrameQuery.CountHostileHits(frame, new AoeCone(Vector3.Zero, 0, 12, MathF.PI / 4)));
        Assert.True(FrameQuery.HasAttackableTarget(frame with { CurrentTarget = new(dummyId) }));
        Assert.True(entities[0].IsHostile);
        Assert.False(entities[1].IsHostile);
        Assert.False(entities[0].InCombat);
        Assert.True(entities[1].InCombat);
        Assert.True(entities[2].InCombat);
        Assert.True(entities[3].InCombat);
        Assert.False(entities[4].InCombat);
    }

    [Theory]
    [InlineData(0x100000007ul, 7ul)]
    [InlineData(0x100000009ul, null)]
    [InlineData(0xE0000000ul, null)]
    public unsafe void ActorWithoutCastInfoDoesNotPreventReadingTheNextActorsCast(ulong castTarget, ulong? expected)
    {
        var noCastVtable = new NativeCharacter.CharacterVirtualTable { GetCastInfo = &MissingCastInfo };
        var noCast = new NativeCharacter { VirtualTable = &noCastVtable };
        var castVtable = new NativeCharacter.CharacterVirtualTable { GetCastInfo = &PresentCastInfo };
        var casting = new CharacterWithCast
        {
            Character = new() { VirtualTable = &castVtable },
            Cast = new() { IsCasting = true, ActionId = 42, TargetId = new() { Id = castTarget },
                CurrentCastTime = 1, TotalCastTime = 2 }
        };
        var companion = BattleNpc(6, 1, Vector3.Zero, StatusFlags.None, address: (nint)(&noCast));
        var target = BattleNpc(7, 1, Vector3.Zero, StatusFlags.None, gameObjectId: 0x100000007ul);
        var selected = BattleNpc(8, 1, Vector3.Zero, StatusFlags.None);
        var boss = BattleNpc(1, 1, Vector3.Zero, StatusFlags.Hostile, address: (nint)(&casting), selected: selected);
        var entities = new EntitySnapshot[4];

        Assert.True(Source([companion, boss, target, selected]).TryCopyEntities(entities, out var count));
        Assert.Equal(4, count);
        Assert.Equal(6ul, entities[0].ObjectId);
        Assert.Null(entities[0].IsCasting);
        Assert.Null(entities[0].CastActionId);
        Assert.Null(entities[0].CastRemainingMs);
        Assert.True(entities[1].IsCasting);
        Assert.Equal(42u, entities[1].CastActionId);
        Assert.Equal(1000L, entities[1].CastRemainingMs);
        Assert.Equal(1300L, entities[1].EffectiveResolveRemainingMs);
        Assert.Equal(8ul, entities[1].CurrentTargetObjectId);
        Assert.Equal(expected, entities[1].CastTargetObjectId);
    }

    [UnmanagedCallersOnly]
    private static unsafe CastInfo* MissingCastInfo(NativeCharacter* _) => null;

    [Fact]
    public unsafe void ActorWithoutStatusManagerDoesNotDiscardOtherActorsStatuses()
    {
        var missing = new NativeCharacter.CharacterVirtualTable { GetStatusManager = &MissingStatusManager };
        var companion = new NativeCharacter { VirtualTable = &missing };
        var present = new NativeCharacter.CharacterVirtualTable { GetStatusManager = &PresentStatusManager };
        var boss = new CharacterWithStatuses { Character = new() { VirtualTable = &present } };
        boss.Statuses.Status[59] = new()
        {
            StatusId = 1457, Param = 280, RemainingTime = -2.5f, SourceObject = new() { Id = 0x100000007UL }
        };
        var source = Source([
            BattleNpc(6, 1, Vector3.Zero, StatusFlags.None, address: (nint)(&companion)),
            BattleNpc(7, 1, Vector3.Zero, StatusFlags.Hostile, address: (nint)(&boss))
        ]);
        var statuses = new StatusSnapshot[1];

        Assert.True(source.TryCopyStatuses(statuses, out var count));
        Assert.Equal(1, count);
        Assert.Equal(new StatusSnapshot(7, 1457, 7, 2500, 255) { CanDispel = true, ExtraParam = 280 }, statuses[0]);
    }

    [Fact]
    public unsafe void CopyCharacterStatusesSanitizesSentinelSourceIdAndZeroRemaining()
    {
        var present = new NativeCharacter.CharacterVirtualTable { GetStatusManager = &PresentStatusManager };
        var actor = new CharacterWithStatuses { Character = new() { VirtualTable = &present } };
        actor.Statuses.Status[0] = new()
        {
            StatusId = 2594, Param = 1, RemainingTime = 0f, SourceObject = new() { Id = 0xE0000000UL }
        };
        var source = Source([
            BattleNpc(1, 1, Vector3.Zero, StatusFlags.None, address: (nint)(&actor))
        ]);
        var statuses = new StatusSnapshot[1];

        Assert.True(source.TryCopyStatuses(statuses, out var count));
        Assert.Equal(1, count);
        Assert.Equal(1UL, statuses[0].TargetObjectId);
        Assert.Equal(2594u, statuses[0].StatusId);
        Assert.Null(statuses[0].SourceObjectId);
        Assert.Equal(0, statuses[0].RemainingMs);
        Assert.True(statuses[0].IsPermanent);
        Assert.Equal((byte)1, statuses[0].Stacks);
    }

    [Fact]
    public void IdleSamplingSkipsHeavyEntityPartyStatusAndActionWorkWhileKeepingDeclarationOrder()
    {
        var objects = new[] { BattleNpc(11, 1, Vector3.Zero, StatusFlags.Hostile) };
        var player = DispatchProxyStub.Create<Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter>(
            (method, _) => method.Name == "get_EntityId" ? 1u : DispatchProxyStub.Default(method.ReturnType));
        var table = DispatchProxyStub.Create<IObjectTable>((method, _) => method.Name switch
        {
            "get_LocalPlayer" => player,
            "GetEnumerator" => ((IEnumerable<IGameObject>)objects).GetEnumerator(),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var client = DispatchProxyStub.Create<IClientState>((method, _) => method.Name == "get_IsLoggedIn"
            ? true : DispatchProxyStub.Default(method.ReturnType));
        var condition = DispatchProxyStub.Create<ICondition>((_, _) => false);
        var countdown = DispatchProxyStub.Create<IMemApiCountdown>((method, _) => method.Name == "IsActive"
            ? false : DispatchProxyStub.Default(method.ReturnType));
        var party = DispatchProxyStub.Create<IPartyList>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var source = new MemApiCombatFrameSnapshotSource(
            clientState: client, playerState: null!, objectTable: table, partyList: party, targetManager: null!,
            condition: condition, jobGauges: null!, countdown: countdown, duty: null!, actions: null!, combat: null!,
            target: null!, potions: null!, clock: null!, data: null!);

        source.SetIdleSampling(true);

        var entities = new EntitySnapshot[4];
        Assert.True(source.TryCopyEntities(entities, out var entityCount));
        Assert.Equal(0, entityCount);

        var partyMembers = new PartyMemberSnapshot[4];
        Assert.True(source.TryCopyParty(partyMembers, out var partyCount));
        Assert.Equal(0, partyCount);

        var statuses = new StatusSnapshot[4];
        Assert.True(source.TryCopyStatuses(statuses, out var statusCount));
        Assert.Equal(0, statusCount);

        var entry = new ActionSamplerEntry(new("action.test"), 42, (byte)AEAssist4.CombatRoutine.Contracts.ActionKind.Gcd,
            (byte)ActionTargetCompatibility.Hostile, false);
        var actionStates = new ActionStateSnapshot[1];
        Assert.True(source.TryCopyActionStates([entry], actionStates, out var actionCount));
        Assert.Equal(1, actionCount);
        Assert.Equal(new("action.test"), actionStates[0].ActionKey);
        Assert.Equal(Availability.Unavailable, actionStates[0].Availability);
    }

    [Fact]
    public void MemApiCombatIsBossOverloadAndRoleSafelyHandleUnbackedClassJob()
    {
        var table = DispatchProxyStub.Create<IObjectTable>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var data = new NullDataManager();
        var combat = new MemApiCombat(table, data);

        var regularMob = DispatchProxyStub.Create<IBattleNpc>((method, _) => method.Name switch
        {
            "get_NameId" => 100u,
            "get_BaseId" => 200u,
            "get_MaxHp" => 1_999_999u,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var hpBoss = DispatchProxyStub.Create<IBattleNpc>((method, _) => method.Name switch
        {
            "get_NameId" => 100u,
            "get_BaseId" => 200u,
            "get_MaxHp" => 2_000_000u,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        Assert.Equal((byte)0, combat.Role(regularMob));
        Assert.False(combat.IsBoss(regularMob, 100_000u));
        Assert.True(combat.IsBoss(hpBoss, 100_000u));
        Assert.False(combat.IsBoss(hpBoss, 0u));
    }

    private sealed class NullDataManager : IDataManager
    {
        public Lumina.Excel.ExcelModule Excel => null!;
        public Lumina.GameData GameData => null!;
        public bool HasModifiedGameDataFiles => false;
        public Dalamud.Game.ClientLanguage Language => Dalamud.Game.ClientLanguage.English;
        public bool FileExists(string path) => false;
        public Lumina.Data.FileResource GetFile(string path) => throw new NotImplementedException();
        public T GetFile<T>(string path) where T : Lumina.Data.FileResource => throw new NotImplementedException();
        public Task<T> GetFileAsync<T>(string path, CancellationToken cancellationToken) where T : Lumina.Data.FileResource => throw new NotImplementedException();
        public Lumina.Excel.ExcelSheet<T> GetExcelSheet<T>(Dalamud.Game.ClientLanguage? language = null, string? name = null)
            where T : struct, Lumina.Excel.IExcelRow<T> => null!;
        public Lumina.Excel.SubrowExcelSheet<T> GetSubrowExcelSheet<T>(Dalamud.Game.ClientLanguage? language = null, string? name = null)
            where T : struct, Lumina.Excel.IExcelSubrow<T> => null!;
    }

    [UnmanagedCallersOnly]
    private static unsafe StatusManager* MissingStatusManager(NativeCharacter* _) => null;

    [UnmanagedCallersOnly]
    private static unsafe StatusManager* PresentStatusManager(NativeCharacter* character) =>
        &((CharacterWithStatuses*)character)->Statuses;

    // 使用真实 SDK 的状态槽位和虚表签名，避免通过托管状态列表夹具绕开原生读取。
    private struct CharacterWithStatuses
    {
        public NativeCharacter Character;
        public StatusManager Statuses;
    }

    [UnmanagedCallersOnly]
    private static unsafe CastInfo* PresentCastInfo(NativeCharacter* character) => &((CharacterWithCast*)character)->Cast;

    // 使用真实 SDK 虚表调用形状，分别模拟缺少读条的角色和普通施法者。
    private struct CharacterWithCast
    {
        public NativeCharacter Character;
        public CastInfo Cast;
    }

    [Fact]
    public void CanAttackPlayerChecksOnlyPlayerCharactersWithHostileProbe()
    {
        uint? lastActionId = null;
        var targetFacts = DispatchProxyStub.Create<ITargetFacts>((method, args) =>
        {
            if (method.Name != nameof(ITargetFacts.TryCanUseActionOn))
                return DispatchProxyStub.Default(method.ReturnType);
            lastActionId = (uint)args![1]!;
            return ((IGameObject)args[0]!).EntityId switch
            {
                2u => true,
                3u => false,
                4u => null,
                _ => true,
            };
        });
        var api = new MemApiTarget(null!, null!, targetFacts, null!);

        var hostilePlayer = PlayerCharacter(2, gameObjectId: 0x100000002);
        var alliancePlayer = PlayerCharacter(3, gameObjectId: 0x100000003);
        var unreadablePlayer = PlayerCharacter(4, gameObjectId: 0x100000004);
        var npc = BattleNpc(5, 1000, Vector3.Zero, StatusFlags.Hostile);

        Assert.True(api.CanAttackPlayer(hostilePlayer));
        Assert.Equal(MemApiTarget.HostileTargetProbeActionId, lastActionId);
        Assert.False(api.CanAttackPlayer(alliancePlayer));
        Assert.False(api.CanAttackPlayer(unreadablePlayer));
        lastActionId = null;
        Assert.False(api.CanAttackPlayer(npc));
        Assert.Null(lastActionId);
    }

    [Fact]
    public void PvpClassifiesEnemyPlayersAsHostileAndAlliancePlayersAsFriendly()
    {
        var localPlayer = PlayerCharacter(1, gameObjectId: 0x100000001);
        var partyMate = PlayerCharacter(2, gameObjectId: 0x100000002);
        var enemyPlayer = PlayerCharacter(3, gameObjectId: 0x100000003);
        var alliancePlayer = PlayerCharacter(4, gameObjectId: 0x100000004);
        var partyMemberStub = DispatchProxyStub.Create<IPartyMember>((method, _) =>
            method.Name == "get_EntityId" ? 2u : DispatchProxyStub.Default(method.ReturnType));
        var party = DispatchProxyStub.Create<IPartyList>((method, args) => method.Name switch
        {
            "get_Length" => 1,
            "get_Item" => partyMemberStub,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        IGameObject? selectedTarget = localPlayer;
        var targetManager = DispatchProxyStub.Create<ITargetManager>((method, _) =>
            method.Name == "get_Target" ? selectedTarget : DispatchProxyStub.Default(method.ReturnType));
        var client = DispatchProxyStub.Create<IClientState>((method, _) =>
            method.Name == "get_IsLoggedIn" ? true : DispatchProxyStub.Default(method.ReturnType));

        var config = new Configuration();
        config.TargetSelector.PrioritizeAttackMarkers = true;
        config.TargetSelector.ExcludeIgnoreMarkedTargets = true;

        var objects = new IGameObject[] { localPlayer, partyMate, enemyPlayer, alliancePlayer };
        var source = Source(
            objects,
            localPlayer: localPlayer,
            party: party,
            isPvp: true,
            attackablePlayerId: enemyPlayer.EntityId,
            targetManager: targetManager,
            clientState: client,
            configuration: config);

        var entities = new EntitySnapshot[objects.Length];
        Assert.True(source.TryCopyEntities(entities, out var count));
        Assert.Equal(4, count);

        Assert.Equal(CombatEntityCategory.PartyMember, entities[0].Category);
        Assert.False(entities[0].IsHostile);
        Assert.Equal(CombatEntityCategory.PartyMember, entities[1].Category);
        Assert.False(entities[1].IsHostile);

        Assert.Equal(CombatEntityCategory.Hostile, entities[2].Category);
        Assert.True(entities[2].IsHostile);
        Assert.True(entities[2].IsPlayerCharacter);
        Assert.Null(entities[2].FateId);
        Assert.Null(entities[2].IsHuntMark);
        Assert.Null(entities[2].IsOmnidirectional);
        Assert.Null(entities[2].IsTreasureHuntEnemy);
        Assert.Null(entities[2].AttackMarkerNumber);
        Assert.False(entities[2].HasIgnoreMarker);

        Assert.Equal(CombatEntityCategory.Friendly, entities[3].Category);
        Assert.False(entities[3].IsHostile);
        Assert.True(entities[3].IsPlayerCharacter);

        Assert.True(source.TryReadLiveEntity(enemyPlayer.EntityId, out var liveEnemy));
        Assert.Equal(CombatEntityCategory.Hostile, liveEnemy.Category);
        Assert.True(liveEnemy.IsHostile);

        Assert.True(source.TryReadLiveEntity(alliancePlayer.EntityId, out var liveAlliance));
        Assert.Equal(CombatEntityCategory.Friendly, liveAlliance.Category);
        Assert.False(liveAlliance.IsHostile);

        // 首次观测只播种，切换选中敌方玩家后应产出 Hostile 目标记忆观测。
        Assert.False(source.TryReadUserTargetObservation(out _));
        selectedTarget = enemyPlayer;
        Assert.True(source.TryReadUserTargetObservation(out var observation));
        Assert.Equal(enemyPlayer.EntityId, observation.ObjectId);
        Assert.Equal(CombatEntityCategory.Hostile, observation.Category);
    }

    [Fact]
    public void PveDoesNotProbePlayersAndKeepsNonPartyPlayersFriendly()
    {
        var localPlayer = PlayerCharacter(1);
        var otherPlayer = PlayerCharacter(2);
        var playerProbeCalls = 0;
        var target = DispatchProxyStub.Create<IMemApiTarget>((method, _) =>
        {
            if (method.Name == nameof(IMemApiTarget.CanAttackPlayer))
            {
                playerProbeCalls++;
                return true;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });
        var duty = DispatchProxyStub.Create<IMemApiDuty>((method, _) =>
            method.Name == nameof(IMemApiDuty.IsPvP) ? false : DispatchProxyStub.Default(method.ReturnType));
        var table = DispatchProxyStub.Create<IObjectTable>((method, args) => method.Name switch
        {
            "GetEnumerator" => ((IEnumerable<IGameObject>)[localPlayer, otherPlayer]).GetEnumerator(),
            "get_LocalPlayer" => localPlayer,
            "SearchByEntityId" => ((uint)args![0]!) == 2u ? otherPlayer : localPlayer,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var source = new MemApiCombatFrameSnapshotSource(
            clientState: null!, playerState: null!, objectTable: table,
            partyList: DispatchProxyStub.Create<IPartyList>((_, _) => DispatchProxyStub.Default(typeof(int))),
            targetManager: null!, condition: null!, jobGauges: null!, countdown: null!, duty: duty,
            actions: null!, combat: DispatchProxyStub.Create<IMemApiCombat>((_, _) => false),
            target: target, potions: null!, clock: null!, data: DispatchProxyStub.Create<IMemApiData>((_, _) => false));

        var entities = new EntitySnapshot[2];
        Assert.True(source.TryCopyEntities(entities, out var count));
        Assert.Equal(2, count);
        Assert.Equal(CombatEntityCategory.Friendly, entities[1].Category);
        Assert.False(entities[1].IsHostile);
        Assert.Equal(0, playerProbeCalls);
    }

    private static MemApiCombatFrameSnapshotSource Source(IGameObject[] objects, uint? dummyId = null, uint? attackableId = null,
        IPlayerCharacter? localPlayer = null, NativeDutyHelpers.EntityIdReader? dutyHelperIds = null, IPartyList? party = null,
        bool isPvp = false, uint? attackablePlayerId = null, ITargetManager? targetManager = null,
        IClientState? clientState = null, Configuration? configuration = null)
    {
        var table = DispatchProxyStub.Create<IObjectTable>((method, args) => method.Name switch
        {
            "GetEnumerator" => ((IEnumerable<IGameObject>)objects).GetEnumerator(),
            "get_LocalPlayer" => localPlayer,
            "SearchByEntityId" => objects.FirstOrDefault(obj => obj.EntityId == (uint)args![0]!),
            "SearchById" => objects.FirstOrDefault(obj => obj.GameObjectId == (ulong)args![0]!),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        party ??= DispatchProxyStub.Create<IPartyList>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var combat = DispatchProxyStub.Create<IMemApiCombat>((method, args) => method.Name == "IsDummy"
            ? args?[0] is IBattleChara actor && actor.EntityId == dummyId : DispatchProxyStub.Default(method.ReturnType));
        var target = DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.CanAttackBattleNpc) => args?[0] is IGameObject actor && actor.EntityId == attackableId,
            nameof(IMemApiTarget.CanAttackPlayer) => args?[0] is IGameObject player && player.EntityId == attackablePlayerId,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var duty = DispatchProxyStub.Create<IMemApiDuty>((method, _) => method.Name == nameof(IMemApiDuty.IsPvP)
            ? isPvp : DispatchProxyStub.Default(method.ReturnType));
        var clock = DispatchProxyStub.Create<IClock>((method, _) => method.Name == "get_ElapsedMs"
            ? 100L : DispatchProxyStub.Default(method.ReturnType));
        var data = DispatchProxyStub.Create<IMemApiData>((method, args) => method.Name == "GetStatusCanDispel"
            ? (bool?)((uint)args![0]! == 1457) : DispatchProxyStub.Default(method.ReturnType));
        return new MemApiCombatFrameSnapshotSource(
            clientState: clientState!, playerState: null!, objectTable: table, partyList: party, targetManager: targetManager!, condition: null!,
            jobGauges: null!, countdown: null!, duty: duty, actions: null!, combat: combat, target: target, potions: null!, clock: clock,
            data: data, configuration: configuration, dutyHelperIdReader: dutyHelperIds);
    }

    private static IPlayerCharacter PlayerCharacter(uint id, ulong? gameObjectId = null, StatusFlags flags = StatusFlags.None) =>
        DispatchProxyStub.Create<IPlayerCharacter>((method, _) => method.Name switch
        {
            "get_EntityId" => id,
            "get_GameObjectId" => gameObjectId ?? id,
            "get_BaseId" => 0u,
            "get_ObjectKind" => ObjectKind.Pc,
            "get_HitboxRadius" => 0.5f,
            "get_IsTargetable" => true,
            "get_CurrentHp" or "get_MaxHp" => 100u,
            "get_StatusFlags" => flags,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private static IBattleNpc BattleNpc(uint id, uint dataId, Vector3 position, StatusFlags flags,
        ulong? gameObjectId = null, nint address = 0, IGameObject? selected = null) =>
        DispatchProxyStub.Create<IBattleNpc>((method, _) => method.Name switch
        {
            "get_Address" => address,
            "get_EntityId" => id,
            "get_GameObjectId" => gameObjectId ?? id,
            "get_BaseId" => dataId,
            "get_ObjectKind" => ObjectKind.BattleNpc,
            "get_Position" => position,
            "get_HitboxRadius" => 0.5f,
            "get_IsTargetable" => true,
            "get_CurrentHp" or "get_MaxHp" => 100u,
            "get_StatusFlags" => flags,
            "get_IsCasting" => throw new NullReferenceException(),
            "get_TargetObjectId" => selected?.GameObjectId ?? 0,
            "get_TargetObject" => selected,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
}
