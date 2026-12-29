using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 通用头顶标点非危险视觉反馈过滤回归测试：
/// 验证 Dawntrail 持续移动/防冻结提示头标 225（0xE1，如艳翼蛇鸟 36177/36848 结冰尘）
/// 不会被 <see cref="AutoHazardSensor"/> 误物化为队友 5y 移动圆禁区。
/// </summary>
public sealed class AutoHazardSensorNonHazardHeadmarkerTests
{
    private const uint TerritoryT1195 = 1195u;
    private const uint FreezingKeepMovingHeadmarkerId = 225u;
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong Ally1Id = 1073762425UL;
    private const ulong Ally2Id = 1073762426UL;
    private const ulong Ally3Id = 1073762427UL;

    private static IMemApiData CreateEmptyActionGeometryData() =>
        DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 })
            {
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

    private static PlayerSnapshot MakeGnbPlayer(Vector3 pos) =>
        new(LocalPlayerId, JobId.Gunbreaker, 100, pos, 0f, 180_000u, 180_000u, 10_000u, 10_000u, InCombat: true)
        {
            Role = JobRole.Tank
        };

    private static EntitySnapshot MakeAllyEntity(ulong id, Vector3 pos, JobRole role) =>
        new(id, 0u, CombatEntityCategory.PartyMember, pos, 0.5f, 0f, false, false, null, null,
            true, false, false, true, 120_000u, 120_000u, 10_000u, 10_000u, null)
        {
            Role = role,
            ObjectKind = EntityObjectKind.Player
        };

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos, JobId job, JobRole role) =>
        new(slot, id, job, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = role
        };

    [Fact]
    public void AutoHazardSensor_IgnoresFreezingKeepMovingHeadmarker225OnAllPartyMembers()
    {
        var sensor = new AutoHazardSensor(CreateEmptyActionGeometryData());
        var playerPos = new Vector3(104.4f, 0f, 103.3f);
        var ally1Pos = new Vector3(100.0f, 0f, 100.0f);
        var ally2Pos = new Vector3(102.0f, 0f, 101.0f);
        var ally3Pos = new Vector3(98.5f, 0f, 102.0f);

        var entities = new[]
        {
            MakeAllyEntity(Ally1Id, ally1Pos, JobRole.Healer),
            MakeAllyEntity(Ally2Id, ally2Pos, JobRole.MeleeDps),
            MakeAllyEntity(Ally3Id, ally3Pos, JobRole.RangedDps)
        };
        var party = new[]
        {
            MakePartyMember(0, LocalPlayerId, playerPos, JobId.Gunbreaker, JobRole.Tank),
            MakePartyMember(1, Ally1Id, ally1Pos, JobId.WhiteMage, JobRole.Healer),
            MakePartyMember(2, Ally2Id, ally2Pos, JobId.Viper, JobRole.MeleeDps),
            MakePartyMember(3, Ally3Id, ally3Pos, JobId.Bard, JobRole.RangedDps)
        };

        Span<HazardPrimitive> dest = new HazardPrimitive[16];
        Span<HazardMetadata> meta = new HazardMetadata[16];

        // 即使脚本未注册 225u 归属，通用传感也必须直接忽略 225 (0xE1) 持续移动提示头标，零 AutoEvent 禁区。
        var fMark = new CombatFrame
        {
            Header = new CombatFrameHeader(72_024L, TerritoryT1195, 1UL),
            Player = MakeGnbPlayer(playerPos),
            Entities = entities,
            Party = party,
            Events = new CombatEventBatch(72_000L, 72_024L, new EventLoss(EventLossKind.Complete, null),
                new[]
                {
                    new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, FreezingKeepMovingHeadmarkerId, 72_024L, 1, 1, TargetObjectId: LocalPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, Ally1Id, FreezingKeepMovingHeadmarkerId, 72_024L, 1, 2, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.Headmarker, Ally2Id, FreezingKeepMovingHeadmarkerId, 72_024L, 1, 3, TargetObjectId: Ally2Id),
                    new CombatEvent(CombatEventKind.Headmarker, Ally3Id, FreezingKeepMovingHeadmarkerId, 72_024L, 1, 4, TargetObjectId: Ally3Id)
                })
        };

        var countOnEventFrame = sensor.SenseHazards(in fMark, dest, meta, nowSec: 72.024f);
        Assert.Equal(0, countOnEventFrame);

        // 后续帧中也不应出现任何残留的 225u 幽灵圆。
        var fFollowUp = new CombatFrame
        {
            Header = new CombatFrameHeader(72_500L, TerritoryT1195, 1UL),
            Player = MakeGnbPlayer(playerPos),
            Entities = entities,
            Party = party
        };
        var countOnFollowUp = sensor.SenseHazards(in fFollowUp, dest, meta, nowSec: 72.5f);
        Assert.Equal(0, countOnFollowUp);
    }
}
