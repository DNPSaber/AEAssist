using System.Numerics;
using System.Text.Json;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics.HostWiring;

/// <summary>
/// 防击退（Plan A）与击退预定位（Plan B）协同测试：
/// 验证 &gt;1.2s 抑制 KnockbackPreImage 保输出、在途防抖、&lt;1.2s 未生效立即回退保命，以及不可防击退不浪费 CD。
/// </summary>
public sealed class AntiKnockbackCoordinationTests
{
    private const ulong PlayerId = 7001UL;
    private const ulong BossId = 8001UL;
    private const uint BlockableKbCastId = 56001u;
    private const uint UnblockableKbCastId = 56002u;

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class EmptyGeometryData : IMemApiData
    {
        public string? GetActionName(uint id) => null;
        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            info = default;
            return false;
        }
    }

    private sealed class AntiKnockbackActionStub(Func<bool> isReady, Func<float> getCooldownMs) : IMemApiAction
    {
        public float AnimationLock => 0f;
        public uint? SkillSpeed => 420;
        public uint? SpellSpeed => 420;
        public uint? CriticalHit => 2000;
        public uint? DirectHit => 1500;
        public uint? Determination => 1500;
        public bool IsUnlocked(uint spellId) => true;
        public bool IsReady(uint spellId) => isReady();
        public bool AreUseConditionsMet(uint spellId, bool targetSelf = false) => true;
        public bool IsLevelEnough(uint spellId) => true;
        public bool IsActionOffCooldown(uint spellId) => isReady();
        public bool IsResourceSufficient(uint spellId) => true;
        public float GetGCDDurationMs() => 2500f;
        public float GetRemainingGCDMs() => 0f;
        public float GetCooldownMs(uint spellId) => getCooldownMs();
        public float GetNextChargeMs(uint spellId) => 0f;
        public TimeSpan GetRecastTime(uint spellId) => TimeSpan.FromSeconds(120);
        public uint CurrentCharges(uint spellId) => isReady() ? 1u : 0u;
        public int MaxCharges(uint spellId) => 1;
        public uint CheckActionChange(uint spellId) => spellId;
        public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget) => ActionRangeCheck.Ok;
        public float GetActionRange(uint spellId) => 0f;
        public ushort? RecastGroup(uint spellId) => 57;
        public uint CurrentCastingActionId() => 0;
        public long GetCastTimeMs(uint spellId) => 0;
        public ItemStateRead ReadItemState(uint itemId) => new(true, true, 0f, 0f);
        public ActionSequenceRead ReadActionSequence() => new(true, false, 0, 0);
        public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target)
            => new(true, ActionUseFailureKind.None, null);
    }

    [Fact]
    public void PlanASuppressesKnockbackPreImageAbove1200MsAndFallsBackImmediatelyBelow1200Ms()
    {
        const uint territoryId = 9943u;
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-antikb-wire-" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(tempDir, "scripts", "antikb_wire");
        Directory.CreateDirectory(scriptDir);
        try
        {
            WriteKnockbackScript(tempDir, scriptDir, territoryId, BlockableKbCastId, ignoreImmunity: false);

            var antiKbReady = true;
            var antiKbCooldownMs = 0f;
            var actionsStub = new AntiKnockbackActionStub(() => antiKbReady, () => antiKbCooldownMs);

            var config = new Configuration();
            config.CombatRoutine.AutoAntiKnockback = true;
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.AutoApproachTargetInCombat = false;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.CustomDutiesDirectory = tempDir;

            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock);
            Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
            var channel = new MechanicsWorldHintsChannel();
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var coord = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new EmptyGeometryData()),
                dispatcher,
                channel,
                new MechanicsUnplannedHitTracker(),
                actions: actionsStub);

            var decision = new FrameworkActionDecision(config.CombatRoutine, actionsStub);

            // 1. t=10.0s，击退在 13.0s 结算（剩余 3.0s > 1.2s），亲疏自行就绪 -> Plan A 抑制 KnockbackPreImage，不拉离 Boss。
            var frame1 = MakeKbFrame(10_000L, territoryId, BlockableKbCastId, castRemMs: 3_000L, emitCastStarted: true);
            coord.OnCombatFrame(in frame1, isCombatPaused: false, isCombatStopped: false);

            Assert.Equal(AntiKnockbackPlanMode.PlanAUseAntiKnockback, coord.LastAntiKnockbackPlan);
            Assert.False(HasKnockbackPreImage(coord));
            Assert.False(coord.LastTakeoverActive);
            Assert.Equal(13_000L, channel.LatestOutput.KnockbackAtMs);
            Assert.Equal(AntiKnockbackPlanMode.PlanAUseAntiKnockback, channel.AntiKnockbackPlan);

            // FrameworkActionDecision.Select 同步识别并提交亲疏自行（7548）。
            var frameWithHints = frame1 with { WorldHints = channel.LatestOutput.WorldHints };
            var choice = decision.Select(in frameWithHints, canUseOgcd: true, out _, knockbackAtMs: channel.LatestOutput.KnockbackAtMs);
            Assert.NotNull(choice);
            Assert.Equal(FrameworkActionDecision.ArmsLengthId, choice.Value.ActionId);

            // 2. t=11.0s（剩余 2.0s > 1.2s），模拟刚按出亲疏自行、冷却刚起转（119.5s）但 Buff 尚未回包：
            //    在途保护须继续抑制 KnockbackPreImage，防止 200ms 回包延迟抖动拉离 Boss。
            antiKbReady = false;
            antiKbCooldownMs = 119_500f;
            var frameInFlight = MakeKbFrame(11_000L, territoryId, BlockableKbCastId, castRemMs: 2_000L, emitCastStarted: false);
            coord.OnCombatFrame(in frameInFlight, isCombatPaused: false, isCombatStopped: false);
            Assert.Equal(AntiKnockbackPlanMode.PlanAUseAntiKnockback, coord.LastAntiKnockbackPlan);
            Assert.False(HasKnockbackPreImage(coord));

            // 3. t=11.9s（剩余 1.1s < 1.2s），仍未观测到防击退免疫 Buff -> 立即回退 Plan B 注入 KnockbackPreImage 并接管走位保命。
            var frameFallback = MakeKbFrame(11_900L, territoryId, BlockableKbCastId, castRemMs: 1_100L, emitCastStarted: false);
            coord.OnCombatFrame(in frameFallback, isCombatPaused: false, isCombatStopped: false);
            Assert.Equal(AntiKnockbackPlanMode.PlanBFallbackPrePosition, coord.LastAntiKnockbackPlan);
            Assert.True(HasKnockbackPreImage(coord));
            Assert.True(coord.LastTakeoverActive);

            // 4. 若免疫 Buff 确实覆盖至结算，立即解除击退逆像。
            var frameImmune = frameFallback with
            {
                Header = frameFallback.Header with { SampledAtMs = 12_000L },
                Statuses = new[] { new StatusSnapshot(PlayerId, KnockbackPreImage.ArmsLengthStatusId, PlayerId, RemainingMs: 5_000L, Stacks: null) }
            };
            coord.OnCombatFrame(in frameImmune, isCombatPaused: false, isCombatStopped: false);
            Assert.False(HasKnockbackPreImage(coord));
            Assert.False(coord.LastTakeoverActive);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void UnblockableKnockbackUsesPreImageImmediatelyAndPreventsWastingAntiKnockbackCooldown()
    {
        const uint territoryId = 9944u;
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-unblockkb-wire-" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(tempDir, "scripts", "unblockkb_wire");
        Directory.CreateDirectory(scriptDir);
        try
        {
            WriteKnockbackScript(tempDir, scriptDir, territoryId, UnblockableKbCastId, ignoreImmunity: true);

            var actionsStub = new AntiKnockbackActionStub(() => true, () => 0f);

            var config = new Configuration();
            config.CombatRoutine.AutoAntiKnockback = true;
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.AutoApproachTargetInCombat = false;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.CustomDutiesDirectory = tempDir;

            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock);
            Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
            var channel = new MechanicsWorldHintsChannel();
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var coord = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new EmptyGeometryData()),
                dispatcher,
                channel,
                new MechanicsUnplannedHitTracker(),
                actions: actionsStub);

            var frame = MakeKbFrame(10_000L, territoryId, UnblockableKbCastId, castRemMs: 2_500L, emitCastStarted: true);
            coord.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

            // 不可免疫击退：必须立即注入 KnockbackPreImage，且不得向 SelectAntiKnockback 广播防击退触发时刻。
            Assert.Equal(AntiKnockbackPlanMode.PlanBIntentionalPosition, coord.LastAntiKnockbackPlan);
            Assert.True(HasKnockbackPreImage(coord));
            Assert.Null(channel.LatestOutput.KnockbackAtMs);

            // 即使外部仍传入了 knockbackAtMs，PlanBIntentionalPosition 也须阻止 SelectAntiKnockback 浪费 120s 冷却。
            var decision = new FrameworkActionDecision(config.CombatRoutine, actionsStub);
            var framePlanB = frame with { WorldHints = channel.LatestOutput.WorldHints };
            Assert.Null(decision.Select(in framePlanB, canUseOgcd: true, out _, knockbackAtMs: 12_500L));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void AntiKnockbackOnCooldownFallsBackToPreImageImmediatelyWithoutWaitingFor1200Ms()
    {
        var actionsStub = new AntiKnockbackActionStub(() => false, () => 60_000f);
        var settings = new CombatRoutineSettings { AutoAntiKnockback = true };
        var frame = MakeKbFrame(10_000L, 100u, BlockableKbCastId, castRemMs: 3_000L, emitCastStarted: false);

        Assert.False(FrameworkActionDecision.IsAntiKnockbackPlanAAvailable(in frame, settings, actionsStub, kbRemainingSec: 3.0f));
    }

    [Fact]
    public void PraetoriumNeroAugmentedSuffering_SageWeaveFrame_TriggersPlanAAndSurecast()
    {
        const uint territoryId = 1044u;
        const uint neroDataId = 0x3873u;
        const uint augmentedSufferingActionId = 28476u;

        var actionsStub = new AntiKnockbackActionStub(() => true, () => 0f);
        var config = new Configuration();
        config.CombatRoutine.AutoAntiKnockback = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = false;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.CustomDutiesDirectory = Path.Combine(RepoPaths.FindRepoRoot(), "data", "packs", "_official", "duties");

        var clock = new ZeroClock();
        var cacheDir = Path.Combine(Path.GetTempPath(), "ae4-praetorium-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cacheDir);
        try
        {
            using var host = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: cacheDir);
            Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
            var channel = new MechanicsWorldHintsChannel();
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var coord = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new EmptyGeometryData()),
                dispatcher,
                channel,
                new MechanicsUnplannedHitTracker(),
                actions: actionsStub);

            var decision = new FrameworkActionDecision(config.CombatRoutine, actionsStub);

            // Nero arena center (-164, 0), closed to 20y circle via MapEffect (0x00, 0x00020001).
            // Sage stands ~6.19y from Nero on a weave frame (isCasting == false).
            var startFrame = MakePraetoriumNeroFrame(
                nowMs: 10_000L,
                territoryId: territoryId,
                neroDataId: neroDataId,
                actionId: augmentedSufferingActionId,
                castRemMs: 4_500L,
                emitArenaAndCastStart: true);
            coord.OnCombatFrame(in startFrame, isCombatPaused: false, isCombatStopped: false);

            // Advance into the default 3s Surecast lead window (2.5s remaining, > 1.2s fallback threshold).
            var weaveFrame = MakePraetoriumNeroFrame(
                nowMs: 12_000L,
                territoryId: territoryId,
                neroDataId: neroDataId,
                actionId: augmentedSufferingActionId,
                castRemMs: 2_500L,
                emitArenaAndCastStart: false);
            coord.OnCombatFrame(in weaveFrame, isCombatPaused: false, isCombatStopped: false);

            Assert.Equal(KnockbackArbitrationMode.PlanA_UseAntiKnockback, coord.LastKnockbackPlan.Mode);
            Assert.Equal(AntiKnockbackPlanMode.PlanAUseAntiKnockback, coord.LastAntiKnockbackPlan);
            Assert.NotNull(channel.LatestOutput.KnockbackAtMs);

            var frameWithHints = weaveFrame with { WorldHints = channel.LatestOutput.WorldHints };
            var choice = decision.Select(in frameWithHints, canUseOgcd: true, out _, knockbackAtMs: channel.LatestOutput.KnockbackAtMs);
            Assert.NotNull(choice);
            Assert.Equal(FrameworkActionDecision.SurecastId, choice.Value.ActionId);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, recursive: true);
        }
    }

    private static CombatFrame MakePraetoriumNeroFrame(
        long nowMs,
        uint territoryId,
        uint neroDataId,
        uint actionId,
        long castRemMs,
        bool emitArenaAndCastStart)
    {
        var nero = new EntitySnapshot(
            BossId, neroDataId, CombatEntityCategory.Hostile, new Vector3(-164f, 0f, 0f), 4.0f, 0f,
            false, true, actionId, castRemMs, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true,
            CastTotalMs = 4_500L
        };
        var events = emitArenaAndCastStart
            ? new CombatEventBatch(nowMs - 16L, nowMs, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.MapEffect, 0UL, 0x00020001u, nowMs, 1, 1, AuxiliaryValue: 0x00u),
                    new(CombatEventKind.CastStarted, BossId, actionId, nowMs, 1, 2)
                })
            : default;
        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = territoryId, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = new PlayerSnapshot(PlayerId, JobId.Sage, 50, new Vector3(-164f, 0f, 6.19f), 0f, 10_000u, 10_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            {
                Role = JobRole.Healer,
                CastActionId = null,
                CastRemainingMs = null
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { nero },
            Events = events
        };
    }

    private static bool HasKnockbackPreImage(MechanicsCoordinator coord)
    {
        Span<HazardPrimitive> resolved = new HazardPrimitive[16];
        var count = coord.CopyResolvedHazardPrimitives(resolved);
        for (var i = 0; i < count; i++)
        {
            if (resolved[i].Kind == HazardKind.KnockbackPreImage)
                return true;
        }
        return false;
    }

    private static CombatFrame MakeKbFrame(long nowMs, uint territoryId, uint castId, long castRemMs, bool emitCastStarted)
    {
        var boss = new EntitySnapshot(
            BossId, 1u, CombatEntityCategory.Hostile, Vector3.Zero, 2.0f, 0f,
            false, true, castId, castRemMs, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true,
            CastTotalMs = 3_000L
        };
        var events = emitCastStarted
            ? new CombatEventBatch(nowMs - 16L, nowMs, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[] { new(CombatEventKind.CastStarted, BossId, castId, nowMs, 1, 1) })
            : default;
        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = territoryId, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = new PlayerSnapshot(PlayerId, JobId.Samurai, 100, new Vector3(10f, 0f, 0f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false) { Role = JobRole.MeleeDps },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss },
            Events = events
        };
    }

    private static void WriteKnockbackScript(string tempDir, string scriptDir, uint territoryId, uint castId, bool ignoreImmunity)
    {
        var manifest = new DutyManifest
        {
            Entries =
            [
                new DutyManifestEntry
                {
                    DutyKey = "kb_coord_test",
                    TerritoryId = territoryId,
                    HasCustomScript = true,
                    ScriptDirectory = "scripts/" + Path.GetFileName(scriptDir)
                }
            ]
        };
        var manifestDir = Path.Combine(tempDir, "global", "duties");
        Directory.CreateDirectory(manifestDir);
        File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(scriptDir, "KbCoordScript.cs"), $$"""
            using AEAssist4.Mechanics;

            namespace TestKbCoordScripts;

            public sealed class KbCoordScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "kb_coord_test";
                public uint TerritoryId => {{territoryId}}u;

                public KbCoordScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 15f, 15f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents()
                {
                    ActivatePersistentComponent(new KnockbackComponent(this, {{castId}}u, distanceYalms: 15f, isRadial: true, ignoreImmunity: {{(ignoreImmunity ? "true" : "false")}}));
                }

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
            }
            """);
    }
}
