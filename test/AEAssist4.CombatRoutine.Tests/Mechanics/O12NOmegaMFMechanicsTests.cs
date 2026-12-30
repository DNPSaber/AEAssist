using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>o12nomegamf</c> (Alphascape V4.0 / O12N, Territory 801, CFC 590):
/// verifies Circle(100,100,20f) arena, three-bucket ownership (all 4 headmarkers, Tether 12,
/// 29 shells, zero O12S ID contamination), explicit Lumina SimpleAoe durations,
/// HM 62 stack across 13066/13082/13075, HM 139 Rush spread, HM 96 Superliminal Fire spread,
/// HM 87 Meteor bait-away via anonymous helper, Defense Program invulnerability, and ResetRun cleanup.
/// </summary>
public sealed class O12NOmegaMFMechanicsTests
{
    private const uint TerritoryO12N = 801u;
    private const uint OidOmegaM = 0x247Bu;
    private const uint OidOmegaF = 0x247Cu;
    private const uint OidHelper = 0x1E8493u;

    private const uint AidDischarger = 13046u;
    private const uint AidSwordAction = 13055u;
    private const uint AidShieldComboG = 13056u;
    private const uint AidBlizzardIII = 13059u;
    private const uint AidBladeComboBA = 13062u;
    private const uint AidBladeComboBB = 13063u;
    private const uint AidFloodlight = 13065u;
    private const uint AidSpotlightA = 13066u;
    private const uint AidSuperliminalFire = 13070u;
    private const uint AidElectricSlideStack = 13075u;
    private const uint AidRush = 13076u;
    private const uint AidSpotlightB = 13082u;
    private const uint AidOpticalLaserF = 13088u;
    private const uint AidSagittariusArrow = 13091u;
    private const uint AidMeteor = 13093u;

    private const uint IconStack = 62u;
    private const uint IconMeteor = 87u;
    private const uint IconSpread = 96u;
    private const uint IconRush = 139u;
    private const uint TetherResonance = 12u;
    private const uint StatusDefenseProgramM = 1660u;
    private const uint StatusDefenseProgramF = 1661u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong OmegaMEntityId = 0x4000_0100UL;
    private const ulong OmegaFEntityId = 0x4000_0101UL;
    private const ulong HelperEntityId = 0x4000_0200UL;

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

    private static EncounterScriptLoadResult LoadScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o12nomegamf_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o12nomegamf", "scripts", "O12nomegamfEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o12nomegamf script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient temp cleanup failures.
        }
    }

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        bool isTargetable = true,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null,
        ulong? castTargetId = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 3.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: isTargetable,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 8_000_000u,
        MaxHp: 8_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: castTargetId ?? SelfPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryO12N, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 100,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 120_000u,
                MaxHp: 120_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsDead: false,
                InCombat: true,
                CurrentTargetObjectId: OmegaMEntityId)
            {
                Role = JobRole.Tank
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.Sage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void OwnedIds_IncludeHeadmarkersTetherAndShells_ExcludeO12S()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(100f, 106f), new Vector2(108f, 100f),
                new EntitySnapshot[] { MakeNpc(OmegaMEntityId, OidOmegaM, new Vector2(100f, 100f)), MakeNpc(OmegaFEntityId, OidOmegaF, new Vector2(110f, 100f)) },
                Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(20f, bounds.Param1, 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(118f, 100f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(121f, 100f)));

            uint[] expectedActions =
            [
                AidDischarger, AidSwordAction, AidShieldComboG, AidBlizzardIII,
                AidBladeComboBA, AidBladeComboBB, AidFloodlight, AidSpotlightA,
                AidSuperliminalFire, AidElectricSlideStack, AidRush, AidSpotlightB,
                AidOpticalLaserF, AidSagittariusArrow, AidMeteor,
                13041u, 13043u, 13064u, 13067u, 13068u, 13069u, 13078u, 13092u, 13204u, 13205u, 13516u
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing owned ActionId {expectedActions[i]}");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconStack));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconMeteor));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSpread));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconRush));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherResonance));

            // Strictly zero O12S Savage ID contamination.
            uint[] o12sIds = [13040u, 13060u, 13095u, 13096u, 13098u, 13104u, 13107u, 13108u, 13112u, 13127u, 13130u, 13135u, 13146u, 13153u, 13164u, 13200u, 13201u, 13212u];
            for (var i = 0; i < o12sIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, o12sIds[i]), $"O12S ID {o12sIds[i]} leaked into O12N script");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeDurations_MatchLuminaValues()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var actions = module.Blueprint.Actions;
            var checkedCount = 0;

            for (var i = 0; i < actions.Count; i++)
            {
                switch (actions[i].ActionId)
                {
                    case AidSwordAction:
                    case AidShieldComboG:
                        Assert.Equal(4.0f, actions[i].DefaultDurationSec, 2);
                        checkedCount++;
                        break;
                    case AidBlizzardIII:
                    case AidBladeComboBA:
                    case AidBladeComboBB:
                    case AidFloodlight:
                        Assert.Equal(3.0f, actions[i].DefaultDurationSec, 2);
                        checkedCount++;
                        break;
                    case AidOpticalLaserF:
                    case AidSagittariusArrow:
                        Assert.Equal(5.0f, actions[i].DefaultDurationSec, 2);
                        checkedCount++;
                        break;
                }
            }

            Assert.Equal(8, checkedCount);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void StackHeadmarker62_AndRush139_AndSpread96_WorkCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;
            var npcs = new EntitySnapshot[]
            {
                MakeNpc(OmegaMEntityId, OidOmegaM, new Vector2(100f, 100f)),
                MakeNpc(OmegaFEntityId, OidOmegaF, new Vector2(110f, 100f)),
                MakeNpc(HelperEntityId, OidHelper, new Vector2(100f, 100f), isTargetable: false)
            };

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f), npcs, Array.Empty<CombatEvent>());

            // HM 62 + HM 139 split: stack resolves on instant 13075, Rush spreads on 13076.
            Step(module, tracker, sink, 145_860L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f), npcs,
                [
                    new CombatEvent(CombatEventKind.Headmarker, OmegaMEntityId, IconStack, 145_860L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.Headmarker, OmegaFEntityId, IconRush, 145_860L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.True(sink.HasGoal);
            Assert.True(sink.HasPartyStackSubmission);
            Assert.True(sink.Hazards.Length >= 1);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6f, sink.Hazards[0].Param1, 2);

            // Step past 0.2s stack confirmation hysteresis.
            Step(module, tracker, sink, 146_110L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f), npcs, Array.Empty<CombatEvent>());
            Assert.True(sink.Goal.IsPartyStack);
            Assert.Equal(new Vector2(108f, 100f), sink.Goal.TargetPosition);

            // Resolve both 13075 and 13076.
            Step(module, tracker, sink, 150_980L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f), npcs,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, OmegaMEntityId, AidElectricSlideStack, 150_980L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.ActionEffect, OmegaFEntityId, AidRush, 150_980L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.Hazards.Length);

            // Spotlight 13066 and 13082 also clear HM 62 immediately on ActionEffect.
            Step(module, tracker, sink, 160_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f), npcs,
                [
                    new CombatEvent(CombatEventKind.Headmarker, OmegaMEntityId, IconStack, 160_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.True(sink.HasGoal);
            Step(module, tracker, sink, 161_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f), npcs,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, OmegaMEntityId, AidSpotlightA, 161_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.False(sink.HasGoal);

            Step(module, tracker, sink, 165_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f), npcs,
                [
                    new CombatEvent(CombatEventKind.Headmarker, OmegaFEntityId, IconStack, 165_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.True(sink.HasGoal);
            Step(module, tracker, sink, 166_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f), npcs,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, OmegaFEntityId, AidSpotlightB, 166_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.False(sink.HasGoal);

            // SpreadFromCast 13070 suppresses HM 96 and includes player hitbox (+0.5f -> 5.5f).
            Step(module, tracker, sink, 170_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f), npcs,
                [
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidSuperliminalFire, 170_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(5.5f, sink.Hazards[0].Param1, 2);
            Step(module, tracker, sink, 175_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f), npcs,
                [
                    new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidSuperliminalFire, 175_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MeteorBaitAway_DefenseProgramInvincible_AndResetRun_WorkCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var npcsWithHelper = new EntitySnapshot[]
            {
                MakeNpc(OmegaMEntityId, OidOmegaM, new Vector2(100f, 100f),
                    isCasting: true, castActionId: AidDischarger, castRemainingMs: 1_000L, castTargetId: OmegaMEntityId),
                MakeNpc(OmegaFEntityId, OidOmegaF, new Vector2(110f, 100f)),
                MakeNpc(HelperEntityId, OidHelper, new Vector2(100f, 100f), isTargetable: false,
                    isCasting: true, castActionId: AidMeteor, castRemainingMs: 5_000L, castTargetId: SelfPlayerId)
            };
            var invulnStatuses = new StatusSnapshot[]
            {
                new(OmegaMEntityId, StatusDefenseProgramM, OmegaMEntityId, 30_000L, 1),
                new(OmegaFEntityId, StatusDefenseProgramF, OmegaFEntityId, 30_000L, 1)
            };

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                npcsWithHelper,
                [
                    new CombatEvent(CombatEventKind.CastStarted, OmegaMEntityId, AidDischarger, 1_000L, 0, seq++, TargetObjectId: OmegaMEntityId),
                    new CombatEvent(CombatEventKind.Headmarker, OmegaFEntityId, IconMeteor, 1_000L, 0, seq++, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidMeteor, 1_000L, 0, seq++, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.StatusApplied, OmegaMEntityId, StatusDefenseProgramM, 1_000L, 0, seq++, TargetObjectId: OmegaMEntityId),
                    new CombatEvent(CombatEventKind.StatusApplied, OmegaFEntityId, StatusDefenseProgramF, 1_000L, 0, seq++, TargetObjectId: OmegaFEntityId)
                ],
                invulnStatuses);

            Assert.Contains(AidDischarger, sink.KnownRaidwideActionIds.ToArray());
            Assert.Contains(SelfPlayerId, sink.LiveTankBusterTargetIds.ToArray());
            Assert.True(sink.ForbiddenTargets.Length >= 2);
            Assert.Equal(PriorityTargetKind.Forbidden, sink.ForbiddenTargets[0].Kind);
            Assert.Equal(PriorityTargetKind.Forbidden, sink.ForbiddenTargets[1].Kind);

            module.ResetRun();
            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                new EntitySnapshot[] { MakeNpc(OmegaMEntityId, OidOmegaM, new Vector2(100f, 100f)) },
                Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.ForbiddenTargets.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
