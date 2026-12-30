using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// M1S (Black Cat, Territory 1226, CFC 986) mechanics regression tests:
/// covers instant EventCast LineStacks (Overshadow/Tempestuous Tear), Nine Lives isolation across
/// QuadrupleCrossing &amp; OneTwoPaw (including wave 3 = 24, Boss Leaping Aoe, and timeouts),
/// ElevateAndEviscerate facing control + hard lethal cracked tiles + target cleanup,
/// RainingCats tether-swap/MTTT + Slashing Res Down + LP masks, Mouser cell-index pop,
/// PredaceousPounce timeout pruning, BiscuitMaker ownership, and external strategies/waymarks.
/// </summary>
public sealed class M1sMechanicsTests
{
    private const uint TerritoryM1s = 1226u;
    private const uint CfcM1s = 986u;
    private const uint OidBoss = 0x4329u;
    private const uint OidSoulshade = 0x432Cu;

    private const uint AidBiscuitMaker = 38037u;
    private const uint AidNineLives = 37985u;
    private const uint AidQuadrupleCrossingFirst = 37948u;
    private const uint AidQuadrupleCrossingProtean = 37951u;
    private const uint AidLeapingQuadrupleCrossingBossL = 37975u;
    private const uint AidLeapingQuadrupleCrossingBossProtean = 37979u;
    private const uint AidLeapingQuadrupleCrossingShadeProtean = 38013u;

    private const uint AidOneTwoPawBossRL = 37942u;
    private const uint AidOneTwoPawBossAoeRFirst = 37943u;
    private const uint AidOneTwoPawBossAoeLSecond = 37944u;
    private const uint AidOneTwoPawShadeAoeRFirst = 37989u;
    private const uint AidLeapingOneTwoPawBossLRL = 37965u;
    private const uint AidLeapingOneTwoPawBossAoeRFirst = 37970u;
    private const uint AidLeapingOneTwoPawBossAoeLSecond = 37971u;

    private const uint AidTempestuousTearTargetSelect = 34722u;
    private const uint AidTempestuousTearAoe = 38020u;
    private const uint AidOvershadowTargetSelect = 26708u;
    private const uint AidOvershadowAoe = 38040u;

    private const uint AidMouserTelegraphFirst = 37955u;
    private const uint AidElevateAndEviscerateKnockback = 37958u;
    private const uint AidElevateAndEviscerateImpactKnockback = 39251u;
    private const uint AidSplinteringNails = 38041u;
    private const uint AidSplinteringNailsAoe = 38042u;

    private const uint AidRainingCatsFirst = 39611u;
    private const uint AidRainingCatsMid = 39612u;
    private const uint AidRainingCatsStack = 38047u;

    private const uint AidPredaceousPounceTelegraphCircle1 = 38027u;

    private const uint SidSlashingResDown = 3130u;
    private const uint IconBiscuitMaker = 218u;
    private const uint IconElevateAndEviscerate = 538u;
    private const uint TetherSoulshade = 102u;
    private const uint TetherRainingCats = 89u;

    private const ulong BossId = 0x4000_0001UL;
    private const ulong Shade1Id = 0x4000_0011UL;
    private const ulong Shade2Id = 0x4000_0012UL;
    private const ulong MtId = 0x1000_0001UL;
    private const ulong StId = 0x1000_0002UL;
    private const ulong H1Id = 0x1000_0003UL;
    private const ulong H2Id = 0x1000_0004UL;
    private const ulong D1Id = 0x1000_0005UL;
    private const ulong D2Id = 0x1000_0006UL;
    private const ulong D3Id = 0x1000_0007UL;
    private const ulong D4Id = 0x1000_0008UL;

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

    private static EncounterScriptLoadResult LoadM1sScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m1s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m1s", "scripts", "M1sEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"M1S script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachM1sStrategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "m1s", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "m1s", "waymarks.json");
        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
        var wmDoc = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        Assert.NotNull(stratDoc);
        Assert.NotNull(wmDoc);
        module.AttachExternalStrategyCatalog(new DutyStrategyCatalog(stratDoc!.Strategies), wmDoc);
        return (stratDoc, wmDoc!);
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

    private static EncounterActor MakeBoss(Vector2 posXZ, float facingRad = 0f) => new()
    {
        EntityId = BossId,
        DataId = OidBoss,
        PartySlot = -1,
        IsHostile = true,
        IsTargetable = true,
        InCombat = true,
        FacingRad = facingRad,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y)
    };

    private static EncounterActor[] MakeParty8(int selfSlot, Vector2? mtPos = null, Vector2? d1Pos = null, Vector2? d3Pos = null, float selfFacing = 0f, bool mtDead = false)
    {
        var mt = mtPos ?? new Vector2(100f, 94f);
        var d1 = d1Pos ?? new Vector2(96f, 104f);
        var d3 = d3Pos ?? new Vector2(92f, 92f);
        return
        [
            new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 0, IsDead = mtDead, FacingRad = selfSlot == 0 ? selfFacing : 0f, PositionYalms = new Vector3(mt.X, 0f, mt.Y) },
            new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 1, FacingRad = selfSlot == 1 ? selfFacing : 0f, PositionYalms = new Vector3(100f, 0f, 106f) },
            new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 2, FacingRad = selfSlot == 2 ? selfFacing : 0f, PositionYalms = new Vector3(92f, 0f, 100f) },
            new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 3, FacingRad = selfSlot == 3 ? selfFacing : 0f, PositionYalms = new Vector3(108f, 0f, 100f) },
            new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 4, FacingRad = selfSlot == 4 ? selfFacing : 0f, PositionYalms = new Vector3(d1.X, 0f, d1.Y) },
            new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 5, FacingRad = selfSlot == 5 ? selfFacing : 0f, PositionYalms = new Vector3(104f, 0f, 104f) },
            new EncounterActor { EntityId = D3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsPlayer = true, IsLocalPlayer = selfSlot == 6, FacingRad = selfSlot == 6 ? selfFacing : 0f, PositionYalms = new Vector3(d3.X, 0f, d3.Y) },
            new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsPlayer = true, IsLocalPlayer = selfSlot == 7, FacingRad = selfSlot == 7 ? selfFacing : 0f, PositionYalms = new Vector3(108f, 0f, 92f) }
        ];
    }

    private static EncounterWorldView BuildWorld(
        float nowSec,
        EncounterActor boss,
        EncounterActor[] party,
        int selfSlot,
        ArenaBoundsSpec arena,
        EncounterActor[]? extraActors = null,
        EncounterStatus[]? statuses = null)
    {
        EncounterActor[] actors = extraActors is { Length: > 0 } ? [boss, .. party, .. extraActors] : [boss, .. party];
        return new EncounterWorldView
        {
            NowSec = nowSec,
            TerritoryId = TerritoryM1s,
            Player = party[selfSlot],
            PlayerSlot = selfSlot,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = actors,
            Statuses = statuses ?? [],
            Arena = arena
        };
    }

    private static EncounterMechanicSink RunEmit(EncounterModule module, in EncounterWorldView world)
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return sink;
    }

    private static List<HazardPrimitive> FindHazardsByAction(EncounterMechanicSink sink, uint actionId)
    {
        var list = new List<HazardPrimitive>();
        var hazards = sink.Hazards;
        var meta = sink.HazardMeta;
        for (var i = 0; i < hazards.Length; i++)
        {
            if (meta[i].ActionId == actionId)
                list.Add(hazards[i]);
        }
        return list;
    }

    [Fact]
    public void M1sLineStacks_OvershadowAndTempestuousTear_ActivateOnInstantEventCastAndClearCleanly()
    {
        using var loaded = LoadM1sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var partyD1 = MakeParty8(4);

            // 1) Overshadow instant cue 26708u activates LineStack for allies and clears on 38040u.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidOvershadowTargetSelect, TargetEntityId = H1Id }, 10f);
            var sinkOver = RunEmit(module, BuildWorld(11f, boss, partyD1, 4, module.CurrentBounds));
            Assert.True(sinkOver.HasGoal, "Overshadow instant EventCast cue (26708u) must activate LineStack goal.");
            Assert.Equal(GoalHintKind.LineStack, sinkOver.LastGoalHintKind);
            Assert.Equal(H1Id, sinkOver.ActiveStackGoalTargetId);

            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidOvershadowAoe, TargetEntityId = H1Id }, 15.1f);
            var sinkOverCleared = RunEmit(module, BuildWorld(15.5f, boss, partyD1, 4, module.CurrentBounds));
            Assert.False(sinkOverCleared.HasGoal, "Overshadow must clear after 38040u EventCast.");

            // 2) Tempestuous Tear instant cues 34722u on H1 & H2 activate LP LineStack (D1 -> H1, avoid H2 line) and clear after 2x 38020u.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidTempestuousTearTargetSelect, TargetEntityId = H1Id }, 20f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidTempestuousTearTargetSelect, TargetEntityId = H2Id }, 20f);
            var sinkTear = RunEmit(module, BuildWorld(21f, boss, partyD1, 4, module.CurrentBounds));
            Assert.True(sinkTear.HasGoal, "Tempestuous Tear instant EventCast cues (34722u) must activate LP LineStack goal.");
            Assert.Equal(GoalHintKind.LineStack, sinkTear.LastGoalHintKind);
            Assert.Equal(H1Id, sinkTear.ActiveStackGoalTargetId);
            Assert.Contains(FindHazardsByAction(sinkTear, AidTempestuousTearAoe), h => h.Kind == HazardKind.Rect);

            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidTempestuousTearAoe, TargetEntityId = H1Id }, 25f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidTempestuousTearAoe, TargetEntityId = H2Id }, 25f);
            var sinkTearCleared = RunEmit(module, BuildWorld(25.5f, boss, partyD1, 4, module.CurrentBounds));
            Assert.False(sinkTearCleared.HasGoal, "Tempestuous Tear must clear after both 38020u EventCasts.");
            Assert.Empty(FindHazardsByAction(sinkTearCleared, AidTempestuousTearAoe));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M1sNineLives_NoCrossContamination_HandlesWave3Proteans_BossLeapingOneTwoPaw_AndTimeoutPruning()
    {
        using var loaded = LoadM1sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var party = MakeParty8(4);

            // Opener Quadruple Crossing (8 proteans).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidQuadrupleCrossingFirst, HasLocation = true, LocationXZ = boss.PosXZ, EndSec = 14f }, 10f);
            for (var i = 0; i < 8; i++)
                module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidQuadrupleCrossingProtean, TargetEntityId = party[i].EntityId }, 15f + (i / 4) * 3f);

            // Nine Lives 1: One-Two Paw + Soulshade tether on Shade1 -> must NOT contaminate QuadrupleCrossing!
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidNineLives, EndSec = 26f }, 22f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidOneTwoPawBossRL, EndSec = 30f }, 26f);
            var shade1 = new EncounterActor { EntityId = Shade1Id, DataId = OidSoulshade, FacingRad = 0f, PositionYalms = new Vector3(100f, 0f, 90f) };
            module.DispatchTethered(in shade1, new ActorTetherEvent { TetherId = TetherSoulshade, TargetEntityId = BossId }, 31f);
            module.DispatchTethered(in shade1, new ActorTetherEvent { TetherId = TetherSoulshade, TargetEntityId = BossId }, 32f);

            var sinkNl1 = RunEmit(module, BuildWorld(33f, boss, party, 4, module.CurrentBounds, [shade1]));
            Assert.Empty(FindHazardsByAction(sinkNl1, AidQuadrupleCrossingProtean));
            Assert.NotEmpty(FindHazardsByAction(sinkNl1, AidOneTwoPawShadeAoeRFirst));

            // Advance past shade1 cleave expiry -> OneTwoPaw Update() must prune stale cleaves!
            var sinkAfterNl1 = RunEmit(module, BuildWorld(60f, boss, party, 4, module.CurrentBounds, [shade1]));
            Assert.Empty(FindHazardsByAction(sinkAfterNl1, AidOneTwoPawShadeAoeRFirst));

            // Nine Lives 2: Leaping QC Boss -> capture Shade2 tether -> activate Shade2 tether (must NOT inject phantom normal OTP shade!).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidNineLives, EndSec = 65f }, 62f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidLeapingQuadrupleCrossingBossL, RotationRad = 0f, EndSec = 70f }, 66f);
            for (var i = 0; i < 8; i++)
                module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidLeapingQuadrupleCrossingBossProtean, TargetEntityId = party[i].EntityId }, 72f + (i / 4) * 3f);

            var shade2 = new EncounterActor { EntityId = Shade2Id, DataId = OidSoulshade, FacingRad = 0f, PositionYalms = new Vector3(100f, 0f, 100f) };
            module.DispatchTethered(in shade2, new ActorTetherEvent { TetherId = TetherSoulshade, TargetEntityId = BossId }, 76f); // capture
            module.DispatchTethered(in shade2, new ActorTetherEvent { TetherId = TetherSoulshade, TargetEntityId = BossId }, 80f); // activate

            var sinkNl2 = RunEmit(module, BuildWorld(82f, boss, party, 4, module.CurrentBounds, [shade2]));
            Assert.NotEmpty(FindHazardsByAction(sinkNl2, AidQuadrupleCrossingProtean));
            Assert.Empty(FindHazardsByAction(sinkNl2, AidOneTwoPawShadeAoeRFirst));

            // Wave 3 (proteans 17..24) must clear active protean origin at _numProteans == 24!
            for (var i = 0; i < 8; i++)
                module.DispatchEventCast(in shade2, new ActorCastInfo { ActionId = AidLeapingQuadrupleCrossingShadeProtean, TargetEntityId = party[i].EntityId }, 97f + (i / 4) * 3f);
            var sinkAfterWave3 = RunEmit(module, BuildWorld(101f, boss, party, 4, module.CurrentBounds, [shade2]));
            Assert.Empty(FindHazardsByAction(sinkAfterWave3, AidQuadrupleCrossingProtean));

            // Boss Leaping One-Two Paw Aoe (37970/37971) resyncs via OnCastStarted and clears matching cleave on finish.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidLeapingOneTwoPawBossLRL, RotationRad = 0f, EndSec = 115f }, 110f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidLeapingOneTwoPawBossAoeRFirst, HasLocation = true, LocationXZ = new Vector2(110f, 100f), RotationRad = -MathF.PI * 0.5f, EndSec = 116.8f }, 116f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidLeapingOneTwoPawBossAoeLSecond, HasLocation = true, LocationXZ = new Vector2(110f, 100f), RotationRad = MathF.PI * 0.5f, EndSec = 118.8f }, 116f);
            var sinkLeapBoss = RunEmit(module, BuildWorld(116.2f, boss, party, 4, module.CurrentBounds));
            Assert.Contains(FindHazardsByAction(sinkLeapBoss, AidLeapingOneTwoPawBossAoeRFirst), h => h.Kind == HazardKind.Cone);

            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = AidLeapingOneTwoPawBossAoeRFirst, HasLocation = true, LocationXZ = new Vector2(110f, 100f), RotationRad = -MathF.PI * 0.5f, EndSec = 116.8f }, 116.8f);
            var sinkLeapBoss2 = RunEmit(module, BuildWorld(117.0f, boss, party, 4, module.CurrentBounds));
            Assert.Empty(FindHazardsByAction(sinkLeapBoss2, AidLeapingOneTwoPawBossAoeRFirst));
            Assert.Contains(FindHazardsByAction(sinkLeapBoss2, AidLeapingOneTwoPawBossAoeLSecond), h => h.Kind == HazardKind.Cone);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M1sElevateAndEviscerate_FacingControlTowardIntactTile_HardCrackedHazards_AndTimeoutDeathCleanup()
    {
        using var loaded = LoadM1sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));

            // Player stands on tile 5 = (95, 95), facing East (+X, FacingRad = +pi/2) toward cracked tile 6 = (105, 95).
            // Crack tile 6 (East) and tile 1 (North); leave tile 9 (South, 95, 105) intact.
            module.DispatchMapEffect(new MapEffectEvent { Index = 6, State = 0x00020001u, ObservedAtSec = 5f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 1, State = 0x00020001u, ObservedAtSec = 5f });

            var partyMt = MakeParty8(0, mtPos: new Vector2(95f, 95f), selfFacing: MathF.PI * 0.5f);
            module.DispatchEventIcon(in partyMt[0], IconElevateAndEviscerate, MtId, 10f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidElevateAndEviscerateKnockback, EndSec = 15.6f }, 10f);

            var sinkSelf = RunEmit(module, BuildWorld(11f, boss, partyMt, 0, module.CurrentBounds));

            // 1) Cracked tiles must be HARD lethal hazards (NOT FutureHazards).
            var crackedHard = FindHazardsByAction(sinkSelf, AidElevateAndEviscerateImpactKnockback);
            Assert.Equal(2, crackedHard.Count);
            Assert.Empty(sinkSelf.FutureHazards.ToArray());

            // 2) ForcedMarch + Knockback kinematics must steer facing AWAY from cracked tile 6 onto an intact tile 10y away!
            var fm = Assert.Single(sinkSelf.ForcedMarches.ToArray());
            var kb = Assert.Single(sinkSelf.Knockbacks.ToArray());
            Assert.Equal(fm.DirectionRad, kb.DirectionRad);
            Assert.False(kb.IsRadial);
            Assert.False(kb.ImmuneCanNegate);

            var landing = new Vector2(95f, 95f) + new Vector2(MathF.Sin(fm.DirectionRad), MathF.Cos(fm.DirectionRad)) * 10f;
            Assert.True(MathF.Abs(landing.X - 100f) <= 19f && MathF.Abs(landing.Y - 100f) <= 19f, $"Landing {landing} must remain inside arena.");
            Assert.True(Vector2.Distance(landing, new Vector2(105f, 95f)) > 5f, $"Landing {landing} must NOT hit cracked tile 6 (105,95).");
            Assert.True(Vector2.Distance(landing, new Vector2(95f, 85f)) > 5f, $"Landing {landing} must NOT hit cracked tile 1 (95,85).");

            // 3) Timeout without 37962u EventCast must clear CurrentTargetId so Overshadow & SplinteringNails stop skipping MT!
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidOvershadowTargetSelect, TargetEntityId = H1Id }, 24f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidSplinteringNails, EndSec = 28f }, 24f);
            var sinkTimedOut = RunEmit(module, BuildWorld(24.5f, boss, partyMt, 0, module.CurrentBounds));
            Assert.True(sinkTimedOut.HasGoal, "After Elevate timeout, MT must no longer be forbidden from Overshadow LineStack.");
            Assert.Equal(GoalHintKind.LineStack, sinkTimedOut.LastGoalHintKind);
            Assert.NotEmpty(FindHazardsByAction(sinkTimedOut, AidSplinteringNailsAoe));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M1sRainingCats_TetherSwapSlashingResDown_MtttOverride_AndLpStackMasks()
    {
        using var loaded = LoadM1sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachM1sStrategies(module);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });

            var boss = MakeBoss(new Vector2(100f, 100f));
            var partyMt = MakeParty8(0, mtPos: new Vector2(100f, 94f), d3Pos: new Vector2(92f, 92f));

            // Wave 1 (tether_swap): D3 has tether -> MT (designated wave 1 tank) gets mandatory midpoint grab goal.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidRainingCatsFirst, EndSec = 15f }, 10f);
            module.DispatchTethered(in boss, new ActorTetherEvent { TetherId = TetherRainingCats, TargetEntityId = D3Id }, 10.5f);
            var sinkW1 = RunEmit(module, BuildWorld(11f, boss, partyMt, 0, module.CurrentBounds));
            Assert.True(sinkW1.HasGoal);
            Assert.Equal(GoalHintKind.PointAnchor, sinkW1.LastGoalHintKind);
            Assert.True(Vector2.Distance(sinkW1.Goal.TargetPosition, new Vector2(96f, 96f)) < 0.2f);

            // Wave 2 (tether_swap): MT now has Slashing Res Down (3130u) -> MT must NOT grab; D1 MUST grab!
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidRainingCatsMid, EndSec = 25f }, 20f);
            var slashStatuses = new[] { new EncounterStatus { TargetEntityId = MtId, StatusId = SidSlashingResDown, RemainingSec = 15f } };
            var sinkW2Mt = RunEmit(module, BuildWorld(21f, boss, partyMt, 0, module.CurrentBounds, statuses: slashStatuses));
            Assert.False(sinkW2Mt.HasGoal, "MT with Slashing Res Down must NOT receive a tether grab goal in tether_swap.");

            var partyD1 = MakeParty8(4, mtPos: new Vector2(100f, 94f), d3Pos: new Vector2(92f, 92f));
            var sinkW2D1 = RunEmit(module, BuildWorld(21f, boss, partyD1, 4, module.CurrentBounds, statuses: slashStatuses));
            Assert.True(sinkW2D1.HasGoal);
            Assert.Equal(GoalHintKind.PointAnchor, sinkW2D1.LastGoalHintKind);

            // Switch to cn_moogle (mttt + lp_close=g2): MT grabs wave 2 tether via invuln even with Slashing Res Down,
            // and stack slots swap Group2 (close) / Group1 (far).
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sinkW2MtMttt = RunEmit(module, BuildWorld(21f, boss, partyMt, 0, module.CurrentBounds, statuses: slashStatuses));
            Assert.True(sinkW2MtMttt.HasGoal);
            Assert.Equal(GoalHintKind.PointAnchor, sinkW2MtMttt.LastGoalHintKind);

            // Verify LP stack masks on non-tethered H1 when tanks hold both tethers.
            module.DispatchUntethered(in boss, new ActorTetherEvent { TetherId = TetherRainingCats, TargetEntityId = D3Id }, 21.5f);
            module.DispatchTethered(in boss, new ActorTetherEvent { TetherId = TetherRainingCats, TargetEntityId = MtId }, 21.6f);
            module.DispatchTethered(in boss, new ActorTetherEvent { TetherId = TetherRainingCats, TargetEntityId = StId }, 21.6f);
            var partyH1 = MakeParty8(2);
            const PartyPositionMask group1Mask = PartyPositionMask.MT | PartyPositionMask.H1 | PartyPositionMask.D1 | PartyPositionMask.D3;
            const PartyPositionMask group2Mask = PartyPositionMask.ST | PartyPositionMask.H2 | PartyPositionMask.D2 | PartyPositionMask.D4;
            var sinkStackCn = RunEmit(module, BuildWorld(22f, boss, partyH1, 2, module.CurrentBounds));
            var slotCn = Assert.Single(sinkStackCn.SlotAssignments.ToArray());
            Assert.Equal(group2Mask, slotCn.Slots[0].AllowedPositions);
            Assert.Equal(group1Mask, slotCn.Slots[1].AllowedPositions);

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            var sinkStackDef = RunEmit(module, BuildWorld(22f, boss, partyH1, 2, module.CurrentBounds));
            var slotDef = Assert.Single(sinkStackDef.SlotAssignments.ToArray());
            Assert.Equal(group1Mask, slotDef.Slots[0].AllowedPositions);
            Assert.Equal(group2Mask, slotDef.Slots[1].AllowedPositions);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M1sQuadrupleCrossing_ClockBaitSlotsSwitchByStrategy_AndP2HygieneChecks()
    {
        using var loaded = LoadM1sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var (stratDoc, wmDoc) = AttachM1sStrategies(module);

            Assert.Equal("m1s", stratDoc.DutyKey);
            Assert.Equal("m1s", wmDoc.DutyKey);
            Assert.Equal(CfcM1s, wmDoc.MapId);
            Assert.Equal(3, stratDoc.Strategies.Count);
            Assert.Equal(3, wmDoc.Presets.Count);
            foreach (var p in stratDoc.Strategies)
            {
                Assert.Equal(8, p.RolePriorityOrder.Distinct().Count());
                Assert.Contains(wmDoc.Presets, w => w.StrategyId == p.StrategyId && w.MapId == CfcM1s);
            }

            var boss = MakeBoss(new Vector2(100f, 100f));
            var partyMt = MakeParty8(0);
            var partyD1 = MakeParty8(4);

            // 1) QC bait order switches between default (th_first) and cn_moogle (dps_first).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidQuadrupleCrossingFirst, HasLocation = true, LocationXZ = boss.PosXZ, EndSec = 15f }, 10f);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            var sinkMtDef = RunEmit(module, BuildWorld(11f, boss, partyMt, 0, module.CurrentBounds));
            var sinkD1Def = RunEmit(module, BuildWorld(11f, boss, partyD1, 4, module.CurrentBounds));
            Assert.True(Vector2.Distance(sinkMtDef.Goal.TargetPosition, boss.PosXZ) < 7f, "MT must bait inner (~5.5y) in th_first.");
            Assert.True(Vector2.Distance(sinkD1Def.Goal.TargetPosition, boss.PosXZ) > 9f, "D1 must wait outer (~11.5y) in th_first.");

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sinkMtCn = RunEmit(module, BuildWorld(11f, boss, partyMt, 0, module.CurrentBounds));
            var sinkD1Cn = RunEmit(module, BuildWorld(11f, boss, partyD1, 4, module.CurrentBounds));
            Assert.True(Vector2.Distance(sinkMtCn.Goal.TargetPosition, boss.PosXZ) > 9f, "MT must wait outer in dps_first.");
            Assert.True(Vector2.Distance(sinkD1Cn.Goal.TargetPosition, boss.PosXZ) < 7f, "D1 must bait inner in dps_first.");

            // 2) BiscuitMaker action & icon owned.
            Assert.Contains(AidBiscuitMaker, sinkMtDef.EngineOwnedActionIds.ToArray());
            Assert.Contains(IconBiscuitMaker, sinkMtDef.EngineOwnedHeadmarkerIds.ToArray());

            // 3) Mouser OnMapEffect matches CellIndex == mapEffect.Index instead of blindly popping _tiles[0].
            module.ResetRun();
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidMouserTelegraphFirst, HasLocation = true, LocationXZ = new Vector2(85f, 85f), EndSec = 30f }, 20f); // cell 0
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidMouserTelegraphFirst, HasLocation = true, LocationXZ = new Vector2(115f, 115f), EndSec = 30f }, 20f); // cell 15
            module.DispatchMapEffect(new MapEffectEvent { Index = 15, State = 0x00020001u, ObservedAtSec = 25f });
            var sinkMouser = RunEmit(module, BuildWorld(26f, boss, partyMt, 0, module.CurrentBounds));
            var mouserHaz = Assert.Single(FindHazardsByAction(sinkMouser, AidMouserTelegraphFirst));
            Assert.Equal(new Vector2(85f, 85f), mouserHaz.Origin);

            // 4) PredaceousPounce Update() prunes expired entries so OneTwoPaw future cleaves resume cleanly.
            module.ResetRun();
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidPredaceousPounceTelegraphCircle1, HasLocation = true, LocationXZ = new Vector2(100f, 100f), EndSec = 35f }, 30f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidOneTwoPawBossAoeRFirst, HasLocation = true, LocationXZ = boss.PosXZ, RotationRad = -MathF.PI * 0.5f, EndSec = 42f }, 37f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidOneTwoPawBossAoeLSecond, HasLocation = true, LocationXZ = boss.PosXZ, RotationRad = MathF.PI * 0.5f, EndSec = 44f }, 37f);
            var sinkPounceExpired = RunEmit(module, BuildWorld(38f, boss, partyMt, 0, module.CurrentBounds));
            Assert.Empty(FindHazardsByAction(sinkPounceExpired, AidPredaceousPounceTelegraphCircle1));
            Assert.Single(sinkPounceExpired.FutureHazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
