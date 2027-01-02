using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>第 0 波架构止血回归测试：切图门禁、冷启背景怪过滤、语义 contentHash 与选敌排除集无早退污染。</summary>
public sealed class Wave0ArchitectureRegressionTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void NativeReadinessGuardDetectsBothBetweenAreasFlags(bool flag45, bool flag51, bool expected)
    {
        var condition = DispatchProxyStub.Create<ICondition>((method, args) =>
        {
            if (method.Name == "get_Item" && args is [ConditionFlag flag])
            {
                return flag switch
                {
                    ConditionFlag.BetweenAreas => flag45,
                    ConditionFlag.BetweenAreas51 => flag51,
                    _ => false
                };
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

        Assert.Equal(expected, NativeReadinessGuard.IsBetweenAreas(condition));
    }

    [Theory]
    [InlineData(false, false, true, false, false, false, false, false, false)] // 背景互殴不可选中演出 NPC：排除
    [InlineData(false, false, true, false, false, true, false, true, true)]    // 正攻击小队的不可选中交战怪：保留
    [InlineData(false, false, false, false, false, false, true, true, true)]   // 跟踪中的首领：保留
    [InlineData(true, true, true, false, true, true, true, false, false)]      // 小队召唤物/宠物：排除
    [InlineData(false, true, true, false, true, false, false, true, true)]     // 普通敌对可攻击怪：保留
    [InlineData(false, false, false, true, false, false, false, true, false)]  // 尸体：保留供战后状态判定，但不标敌对
    public void ColdStartBattleNpcFilterMatchesWorldSensorAndExcludesAmbientFighters(
        bool isOwnedByParty,
        bool isHostileFlag,
        bool inCombat,
        bool isDead,
        bool isTargetable,
        bool isTargetingParty,
        bool matchesTrackedBoss,
        bool expectedInclude,
        bool expectedHostile)
    {
        var included = DutyFlowWorldSensor.ShouldIncludeColdStartBattleNpc(
            isOwnedByParty,
            isHostileFlag,
            inCombat,
            isDead,
            isTargetable,
            isTargetingParty,
            matchesTrackedBoss,
            out var effectiveHostile);

        Assert.Equal(expectedInclude, included);
        Assert.Equal(expectedHostile, effectiveHostile);
    }

    [Fact]
    public void ForecastContentHashIsCanonicalAndRejectsTamperedActionSets()
    {
        var h1 = ForecastCastProfile.ComputeContentHash([30, 10, 0, 10], [20], [50, 40], [60]);
        var h2 = ForecastCastProfile.ComputeContentHash([10, 30], [20, 20], [40, 50], [60, 0]);
        Assert.Equal(h1, h2);
        Assert.Equal(64, h1.Length);

        var validJson = $$$"""
            {
              "schemaVersion":1,"dutyKey":"wave0","encounterId":"ecs-wave0","encounterHash":"{{{h1[..16]}}}",
              "coverage":[],"windows":[],
              "liveCasts":{"contentHash":"{{{h1}}}","cast":[10,30],"area":[20],"damage":[40,50],"knockback":[60]}
            }
            """;
        Assert.True(EncounterForecastDocument.TryParse(validJson, out var parsed, out var issues), string.Join(",", issues));
        Assert.Equal(h1, parsed!.LiveCasts!.ContentHash);

        var tamperedJson = validJson.Replace("[60]", "[61]", StringComparison.Ordinal);
        Assert.False(EncounterForecastDocument.TryParse(tamperedJson, out _, out var tamperedIssues));
        Assert.Contains(tamperedIssues, i => i.Code == "FORECAST-HASH");
    }

    [Fact]
    public void TargetSelectorKeepsExclusionsFreshUnderKeepCurrentTarget()
    {
        var targets = DispatchProxyStub.Create<IMemApiTarget>((_, _) => false);
        var config = new Configuration { TargetSelector = new() { Enabled = true, KeepCurrentTarget = true } };
        var selector = new TargetSelectorService(config, targets, []);

        var boss = new EntitySnapshot
        {
            ObjectId = 11, DataId = 1001, Category = CombatEntityCategory.Hostile, IsHostile = true,
            IsDead = false, CurrentHp = 1000, MaxHp = 1000, IsTargetable = true, InCombat = true,
            PositionYalms = new Vector3(2, 0, 0)
        };
        var protectedAdd = boss with { ObjectId = 12, DataId = 1002, CurrentHp = 1, PositionYalms = new Vector3(4, 0, 0) };
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000, 70, 1),
            Player = default(PlayerSnapshot) with { ObjectId = 1, PositionYalms = Vector3.Zero, InCombat = true, IsDead = false, CurrentTargetObjectId = 11 },
            CurrentTarget = new CurrentTargetSnapshot(11),
            Encounter = default(EncounterSnapshot) with { InCombat = true, DutyState = DutyState.InProgress, IsPvp = false },
            Entities = new[] { boss, protectedAdd }
        };

        Assert.False(selector.TrySelectTarget(frame, out _));
        Assert.True(selector.IsDamageExcluded(in frame, in protectedAdd));

        // 脱战后即使仍持有 KeepCurrentTarget，排除集也必须清零。
        var oocFrame = frame with
        {
            Header = frame.Header with { SampledAtMs = 2_000 },
            Player = frame.Player with { InCombat = false },
            Encounter = frame.Encounter with { InCombat = false },
            Entities = new[] { protectedAdd with { IsHostile = false, Category = CombatEntityCategory.Friendly, CurrentHp = 1000 } }
        };
        Assert.False(selector.TrySelectTarget(oocFrame, out _));
        Assert.False(selector.IsDamageExcluded(in oocFrame, in protectedAdd));
    }
}
