using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 复现 Issue #391（T1371 寒风来临之时单人任务）中单人本友方 NPC 队友携带通用分摊头标时，
/// AutoHazardSensor 正确抑制 CastType=2 / CastType=8 分摊读条危险并保留分摊目标的回归测试。
/// </summary>
public sealed class Issue391SoloDutyAutoHazardTests
{
    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong FriendlyNpcAllyId = 0x4000_0101UL;
    private const ulong BossId = 0x4000_0201UL;
    private const uint AidThrallWaterStack = 49854u;
    private const uint AidLineStack = 49843u;
    private const uint CircleStackHeadmarkerId = 62u;
    private const uint LineStackHeadmarkerId = 527u;

    private sealed class StubData(params (uint Id, ActionGeometryInfo Info)[] entries) : IMemApiData
    {
        private readonly Dictionary<uint, ActionGeometryInfo> _map = entries.ToDictionary(e => e.Id, e => e.Info);
        public string? GetActionName(uint actionId) => null;
        public string? GetStatusName(uint statusId) => null;
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];

        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }

        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info) => _map.TryGetValue(actionId, out info);
    }

    private static CombatFrame MakeSoloDutyFrame(
        long sampledAtMs,
        Vector3 playerPos,
        Vector3 npcAllyPos,
        Vector3 bossPos,
        uint bossCastActionId,
        ulong bossCastTargetId,
        CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader(sampledAtMs, 1371u, 1UL),
        Player = new PlayerSnapshot(
            ObjectId: LocalPlayerId,
            JobId: JobId.Warrior,
            Level: 100,
            PositionYalms: playerPos,
            FacingRadians: 0f,
            CurrentHp: 150_000u,
            MaxHp: 150_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            InCombat: true)
        {
            Role = JobRole.Tank,
            HitboxRadiusYalms = 0.5f,
            CurrentTargetObjectId = BossId
        },
        // 单人剧情本中 Party 仅含玩家自身（剧情 NPC 队友在 Entities 中以 Category=Friendly, BattleNpc 存在）。
        Party = new[]
        {
            new PartyMemberSnapshot(
                Slot: 0,
                ObjectId: LocalPlayerId,
                JobId: JobId.Warrior,
                Level: 100,
                CurrentHp: 150_000u,
                MaxHp: 150_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                IsDead: false)
            {
                Role = JobRole.Tank,
                PositionYalms = playerPos,
                FacingRadians = 0f
            }
        },
        Entities = new[]
        {
            new EntitySnapshot
            {
                ObjectId = FriendlyNpcAllyId,
                DataId = 10001u,
                Category = CombatEntityCategory.Friendly,
                ObjectKind = EntityObjectKind.BattleNpc,
                PositionYalms = npcAllyPos,
                HitboxRadiusYalms = 0.5f,
                FacingRadians = 0f,
                IsMoving = false,
                IsCasting = false,
                IsTargetable = true,
                IsHostile = false,
                IsDead = false,
                InCombat = true,
                IsPlayerCharacter = false,
                CurrentHp = 120_000u,
                MaxHp = 120_000u,
                CurrentTargetObjectId = BossId
            },
            new EntitySnapshot
            {
                ObjectId = BossId,
                DataId = 20001u,
                Category = CombatEntityCategory.Hostile,
                ObjectKind = EntityObjectKind.BattleNpc,
                PositionYalms = bossPos,
                HitboxRadiusYalms = 12.0f,
                FacingRadians = 0f,
                IsMoving = false,
                IsCasting = bossCastActionId != 0u,
                CastActionId = bossCastActionId != 0u ? bossCastActionId : null,
                CastRemainingMs = bossCastActionId != 0u ? 3_500L : null,
                CastTargetObjectId = bossCastTargetId != 0UL ? bossCastTargetId : null,
                IsTargetable = true,
                IsHostile = true,
                IsDead = false,
                InCombat = true,
                IsBoss = true,
                CurrentHp = 1_000_000u,
                MaxHp = 1_000_000u,
                CurrentTargetObjectId = LocalPlayerId
            }
        },
        Events = new CombatEventBatch(
            sampledAtMs - 16L,
            sampledAtMs,
            new EventLoss(EventLossKind.Complete, null),
            events)
    };

    [Fact]
    public void SoloDutyFriendlyNpcCircleStackCarrier_SuppressesCastType2AvoidanceCircleAndKeepsStackGoal()
    {
        var data = new StubData(
            (AidThrallWaterStack, new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 100, TargetArea: false, OmenId: 0)));
        var sensor = new AutoHazardSensor(data);
        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];

        var npcPos = new Vector3(106f, 0f, 96f);
        var frame = MakeSoloDutyFrame(
            sampledAtMs: 10_000L,
            playerPos: new Vector3(95f, 0f, 102f),
            npcAllyPos: npcPos,
            bossPos: new Vector3(100f, 0f, 100f),
            bossCastActionId: AidThrallWaterStack,
            bossCastTargetId: FriendlyNpcAllyId,
            events:
            [
                new CombatEvent(
                    CombatEventKind.Headmarker,
                    BossId,
                    CircleStackHeadmarkerId,
                    9_900L,
                    1,
                    1UL,
                    TargetObjectId: FriendlyNpcAllyId)
            ]);

        var count = sensor.SenseHazards(in frame, hazards, meta, nowSec: 10.0f);
        Assert.Equal(0, count);

        Assert.True(sensor.TryBuildAutoStackGoal(in frame, nowSec: 10.0f, out var stackGoal));
        Assert.Equal(GoalHintKind.StackOnAlly, stackGoal.Kind);
        Assert.Equal(FriendlyNpcAllyId, stackGoal.TargetEntityId);
        Assert.Equal(new Vector2(npcPos.X, npcPos.Z), stackGoal.TargetXZ);
    }

    [Fact]
    public void SoloDutyFriendlyNpcLineStackCarrier_SuppressesCastType8AvoidanceRect()
    {
        var data = new StubData(
            (AidLineStack, new ActionGeometryInfo(CastType: 8, EffectRange: 0, XAxisModifier: 8, Range: 100, TargetArea: false, OmenId: 2)));
        var sensor = new AutoHazardSensor(data);
        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];

        var frame = MakeSoloDutyFrame(
            sampledAtMs: 12_000L,
            playerPos: new Vector3(95f, 0f, 102f),
            npcAllyPos: new Vector3(106f, 0f, 96f),
            bossPos: new Vector3(100f, 0f, 100f),
            bossCastActionId: AidLineStack,
            bossCastTargetId: FriendlyNpcAllyId,
            events:
            [
                new CombatEvent(
                    CombatEventKind.Headmarker,
                    BossId,
                    LineStackHeadmarkerId,
                    11_900L,
                    1,
                    2UL,
                    TargetObjectId: FriendlyNpcAllyId)
            ]);

        var count = sensor.SenseHazards(in frame, hazards, meta, nowSec: 12.0f);
        Assert.Equal(0, count);
    }
}
