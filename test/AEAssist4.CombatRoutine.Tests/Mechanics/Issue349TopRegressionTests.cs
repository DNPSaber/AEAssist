using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #349（绝欧 T1122）宿主与脚本回归测试：
/// 1. 验证 EncounterMechanicSink.ShiftTime 对齐 sub-millisecond IEEE-754 +1 ULP 舍入越界并保留 >=1ms 真实偏移；
/// 2. 验证 TopEncounterScript 全部 SubmitCircleSpreadHazard 均输出非零 actionId 且 OnEventIcon 优先解析 targetEntityId。
/// </summary>
public sealed class Issue349TopRegressionTests
{
    private const uint TerritoryTop = 1122u;
    private const uint AidOptimizedMeteorAOE = 31538u;
    private const uint AidWaveCannonKyrios = 31505u;
    private const uint AidPantokrator = 31499u;
    private const uint AidPartySynergyM = 31550u;
    private const uint AidEfficientBladework = 31526u;
    private const uint AidOptimizedFire = 31535u;
    private const uint AidSpotlight = 31536u;
    private const uint IconWaveCannonKyrios = 23u;
    private const uint IconSpotlight = 100u;
    private const uint IconOptimizedMeteor = 346u;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    private static EncounterScriptLoadResult LoadTopScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_top_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "top", "scripts", "TopEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Top script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static void TryDeleteTempDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
        }
    }

    private static EncounterActor MakePartyMember(ulong id, int slot, Vector2 pos, PartyPosition pp) => new()
    {
        EntityId = id,
        PartySlot = slot,
        PartyPosition = pp,
        PositionYalms = new Vector3(pos.X, 0f, pos.Y),
        IsDead = false,
        IsPlayer = slot == 0
    };

    private static EncounterWorldView MakeWorld(float nowSec, EncounterActor player, EncounterActor[] party, EncounterActor boss) => new()
    {
        NowSec = nowSec,
        DeltaSec = 0.016f,
        TerritoryId = TerritoryTop,
        PhaseId = "p1",
        Player = player,
        PlayerSlot = player.PartySlot,
        PrimaryBoss = boss,
        HasPrimaryBoss = true,
        Party = party,
        Actors = party,
        Arena = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f)
    };

    [Fact]
    public void EncounterMechanicSinkShiftTimeSnapsSubMillisecondUlpJitterAndPreservesRealOffsets()
    {
        var sink = new EncounterMechanicSink();
        const long originMs = 674391L;
        var overshootsBefore = 0;

        for (var m = originMs + 200000L; m <= originMs + 240000L; m += 6L)
        {
            var coordNow = m / 1000f;
            var worldNow = MathF.Max(0f, (m - originMs) * 0.001f);
            var offset = coordNow - worldNow;
            if (worldNow + offset > coordNow)
                overshootsBefore++;

            sink.BeginFrame(coordNow);
            sink.SetEncounterTimeOffset(offset);
            sink.SubmitHazard(HazardSpec.Circle(new Vector2(100f, 100f), 5f, worldNow, worldNow + 8.0f, id: 1u, actionId: 31496u));
            Assert.Equal(coordNow, sink.Hazards[0].StartSec);

            // 真实 >= 1ms 正偏移（例如 +2ms）不得被吸附为 coordNow。
            sink.BeginFrame(coordNow);
            sink.SetEncounterTimeOffset(offset);
            sink.SubmitHazard(HazardSpec.Circle(new Vector2(100f, 100f), 5f, worldNow + 0.002f, worldNow + 8.0f, id: 2u, actionId: 31496u));
            Assert.True(sink.Hazards[0].StartSec > coordNow + 0.001f);
        }

        // 确认测试范围确实覆盖了原生 float32 +1 ULP 越界帧。
        Assert.True(overshootsBefore > 0);
    }

    [Fact]
    public void TopScriptMeteorAndWaveCannonIconResolveTargetEntityIdAndEmitActionId()
    {
        using var loaded = LoadTopScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 0x40001UL, DataId = 15708u, PositionYalms = new Vector3(100f, 0f, 100f), IsDead = false };
            var party = new EncounterActor[]
            {
                MakePartyMember(1001UL, 0, new Vector2(100f, 105f), PartyPosition.D2),
                MakePartyMember(1002UL, 1, new Vector2(108f, 100f), PartyPosition.MT),
                MakePartyMember(1003UL, 2, new Vector2(92f, 100f), PartyPosition.ST)
            };
            var sink = new EncounterMechanicSink();

            // 1) WaveCannonKyrios (icon 23): actor 是 Boss（slot=-1），targetEntityId 指向队友 1002UL（slot=1）。
            module.DispatchEventIcon(in boss, IconWaveCannonKyrios, targetEntityId: 1002UL, nowSec: 10.0f);
            var world1 = MakeWorld(10.1f, party[0], party, boss);
            sink.BeginFrame(10.1f);
            module.Update(in world1);
            module.Emit(in world1, sink);

            var foundWaveCannon = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidWaveCannonKyrios && sink.Hazards[i].OwnerEntityId == 1002UL)
                    foundWaveCannon = true;
            }
            Assert.True(foundWaveCannon);

            // 2) OptimizedMeteor (icon 346): actor 是 Boss，targetEntityId 指向队友 1003UL（slot=2），须发射带 actionId=31538 的 14y 圆。
            module.DispatchEventIcon(in boss, IconOptimizedMeteor, targetEntityId: 1003UL, nowSec: 10.5f);
            var world2 = MakeWorld(10.6f, party[0], party, boss);
            sink.BeginFrame(10.6f);
            module.Update(in world2);
            module.Emit(in world2, sink);

            var foundMeteor = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.Hazards[i].OwnerEntityId == 1003UL && MathF.Abs(sink.Hazards[i].Param1 - 14f) < 0.01f)
                {
                    Assert.Equal(AidOptimizedMeteorAOE, sink.HazardMeta[i].ActionId);
                    foundMeteor = true;
                }
            }
            Assert.True(foundMeteor);

            // 3) PartySynergy Spotlight (icon 100) + EfficientBladework -> OptimizedFire (31535):
            // actor 是 Boss，targetEntityId 指向队友 1002UL（slot=1，位置 108,100）。
            var synergyCast = new ActorCastInfo { ActionId = AidPartySynergyM, EndSec = 25.0f };
            var ebCast = new ActorCastInfo { ActionId = AidEfficientBladework, EndSec = 25.0f };
            module.DispatchCastStarted(in boss, in synergyCast, nowSec: 20.0f);
            module.DispatchCastStarted(in boss, in ebCast, nowSec: 21.0f);
            module.DispatchEventIcon(in boss, IconSpotlight, targetEntityId: 1002UL, nowSec: 22.0f);
            module.DispatchEventCast(in boss, in ebCast, nowSec: 25.0f);
            var world3 = MakeWorld(26.0f, party[0], party, boss);
            sink.BeginFrame(26.0f);
            module.Update(in world3);
            module.Emit(in world3, sink);

            var foundFire = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.Hazards[i].OwnerEntityId == 1002UL && MathF.Abs(sink.Hazards[i].Param1 - 7f) < 0.01f)
                {
                    Assert.Equal(AidOptimizedFire, sink.HazardMeta[i].ActionId);
                    foundFire = true;
                }
            }
            Assert.True(foundFire);

            var foundSpotlight = false;
            for (var i = 0; i < sink.SlotAssignments.Length; i++)
            {
                var sa = sink.SlotAssignments[i];
                if (sa.RuleId == AidSpotlight && sa.SlotCount > 0 && Vector2.Distance(sa.Slots[0].AnchorXZ, party[1].PosXZ) < 0.1f)
                    foundSpotlight = true;
            }
            Assert.True(foundSpotlight);

            // 确保非空 HazardMeta 均携带真实 ActionId（未退化为 0u）。
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(0u, sink.HazardMeta[i].ActionId);

            // 抑制未使用常量告警。
            Assert.True(AidPantokrator > 0u && AidSpotlight > 0u);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
