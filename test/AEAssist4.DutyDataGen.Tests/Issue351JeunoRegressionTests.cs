using System.Collections.Frozen;
using System.Numerics;
using System.Reflection;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>
/// Issue #351 回归测试（a10aquarius，朱诺：第一巡行，Territory 1248）：
/// 复现 2026-12-29 实战日志（0002/0005/0009/0010）中的四王关键事件、坐标与时序，
/// 校验分离多岛屿击退预像求解、法芙尼尔火环收缩与楔形恢复、方舟天使电网边界以及暗之王十亿斩击时序与预站位。
/// </summary>
public sealed class Issue351JeunoRegressionTests
{
    private const float DegToRad = MathF.PI / 180f;

    [Fact]
    public void Prishe_ThornStateB_AuroralUppercut25And38_SolvesViaKnockbackPreImageAndGoal()
    {
        using var duty = new Duty("a10aquarius");
        var m = duty.Stage(0x4673u);
        var center = new Vector2(800f, 400f);

        // 复现日志 0002：preview 0x02000100 -> activate ThornArenaStateB 0x08000400。
        m.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x02000100u, ObservedAtSec = 101.257f });
        m.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x08000400u, ObservedAtSec = 106.308f });
        var arenaB = m.CurrentBounds.ToArenaBounds();
        Assert.Equal(ArenaBoundsKind.ComplexPolygon, arenaB.Kind);

        foreach (var (aid, expectedDist) in new[] { (40951u, 25f), (40952u, 38f) })
        {
            var boss = new EncounterActor
            {
                EntityId = 10UL,
                DataId = 0x4673u,
                PositionYalms = new(center.X, 0f, center.Y),
                IsHostile = true,
                IsTargetable = true,
                CurrentHp = 100
            };
            m.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = aid, EndSec = 122.117f }, nowSec: 109.417f);
            var sink = Step(m, time: 112.0f, x: 803.7f, z: 394.3f);

            Assert.Contains(297u, sink.OwnedTetherIds);
            Assert.Contains(215u, sink.OwnedTetherIds);
            Assert.Contains(40953u, sink.OwnedActionIds);

            var kb = Assert.Single(sink.Kinematics);
            Assert.Equal(expectedDist, kb.DistanceYalms);
            var goal = Assert.Single(sink.Goals);

            // 通过真实 KnockbackPreImage -> HazardPrimitive 路径喂入求解器验证两者一致无冲突。
            var kbPrim = KnockbackPreImage.CreateRadial(center, kb.DistanceYalms, kb.EndSec)
                .ToHazardPrimitive(in arenaB, id: aid);
            Assert.True(kbPrim.SignedDistance(goal.TargetXZ) >= 0f,
                $"AID {aid} goal {goal.TargetXZ} must be accepted by KnockbackPreImage primitive.");

            var domain = WalkableDomain.FromArena(arenaB);
            // AuroralUppercutComponent 在 castEnd 上叠加了 +1.6s（kb.EndSec=123.717s），
            // 在结算前 3.0s（严格处于 L0HorizonSafeSec 内）求解，验证不依赖 Goal 也能靠 KnockbackPreImage 独立解出安全跨隙落点。
            var res = Solve(in domain, [kbPrim], new Vector2(803.7f, 394.3f), nowSec: kb.EndSec - 3.0f);
            Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
            var resDir = Vector2.Normalize(res.TargetPoint - center);
            var landing = res.TargetPoint + (resDir * kb.DistanceYalms);
            Assert.True(arenaB.SignedDistanceInside(landing, applyPlayerInset: false) >= 0f,
                $"AID {aid} solver landing {landing} must remain inside ThornStateB outer island.");

            m.DispatchStatusLose(new EncounterActor { EntityId = 1UL }, new ActorStatusEvent { StatusId = 3517u }, nowSec: 123.5f);
        }
    }

    [Fact]
    public void Fafnir_FireRingClampAndWedgeRecovery_BlocksOuterRingAtLoggedRotation()
    {
        using var duty = new Duty("a10aquarius");
        var m = duty.Stage(0x41E5u);
        var center = new Vector2(-500f, 600f);

        // 复现日志 0005：缩圈至 30 -> 龙吐 40814 -> 火环 EAnim 0x00010002 (rot=0.524) -> 空降 41116 -> 恢复 0x00040008。
        m.DispatchMapEffect(new MapEffectEvent { Index = 0x22, State = 0x00020001u, ObservedAtSec = 9.461f });
        Assert.Equal(30f, m.CurrentBounds.HalfWidthOrRadius);

        m.DispatchCastStarted(
            new EncounterActor { EntityId = 10UL, DataId = 0x41E5u, PositionYalms = new(center.X, 0f, center.Y) },
            new ActorCastInfo { ActionId = 40814u, EndSec = 37.654f },
            nowSec: 28.854f);
        var vz = new EncounterActor
        {
            EntityId = 500UL,
            DataId = 0x1EBCCBu,
            PositionYalms = new(center.X, 0f, center.Y),
            FacingRad = 0.524f
        };
        m.DispatchActorEAnim(in vz, 0x0001, 0x0002, nowSec: 38.556f);
        Assert.Equal(16f, m.CurrentBounds.HalfWidthOrRadius);

        m.DispatchCastStarted(
            new EncounterActor { EntityId = 11UL, DataId = 0x233Cu, PositionYalms = new(center.X, 0f, center.Y) },
            new ActorCastInfo { ActionId = 41116u, HasLocation = true, LocationXZ = center, EndSec = 56.383f },
            nowSec: 47.483f);

        // 火环激活期间，41116 不得诱导角色走出 r=16（日志中曾被推向 r=25.7）。
        var fireSink = Step(m, time: 48.0f, x: -500.0f, z: 590.5f);
        Assert.Contains(40818u, fireSink.OwnedActionIds);
        Assert.Contains(41305u, fireSink.OwnedActionIds);
        var fireDomain = WalkableDomain.FromArena(m.CurrentBounds.ToArenaBounds());
        var fireRes = Solve(in fireDomain, fireSink.Hazards, new Vector2(-500.0f, 590.5f), nowSec: 48.0f);
        Assert.True(Vector2.Distance(fireRes.TargetPoint, center) <= 15.6f,
            $"Player must remain inside r=16 fire ring, got r={Vector2.Distance(fireRes.TargetPoint, center):F2}.");

        // 0x00040008 启动 12s 楔形恢复（rot=0.524 rad = 30 deg，t=+7.07s 时 sweep=210 deg -> [-180, +30] deg 已打开）。
        m.DispatchActorEAnim(in vz, 0x0004, 0x0008, nowSec: 49.568f);
        Step(m, time: 56.642f, x: -500.0f, z: 590.5f);
        var recArena = m.CurrentBounds.ToArenaBounds();
        Assert.Equal(ArenaBoundsKind.ComplexPolygon, recArena.Kind);
        // -90 deg (West) 处于已打开楔形内；+100 deg (East-SE) 仍处于未打开火环带内。
        Assert.True(recArena.SignedDistanceInside(center + new Vector2(-22f, 0f), applyPlayerInset: false) > 0f);
        Assert.True(recArena.SignedDistanceInside(center + new Vector2(22f, 0f), applyPlayerInset: false) < 0f);

        Step(m, time: 62.0f, x: -500.0f, z: 600.0f);
        Assert.Equal(30f, m.CurrentBounds.HalfWidthOrRadius);
    }

    [Fact]
    public void ArkAngels_ElectricFenceShrink_ClampsMeikyoAndHavocTargetsInside24()
    {
        using var duty = new Duty("a10aquarius");
        var m = duty.Stage(0x4685u);
        var center = new Vector2(865f, -820f);

        // 复现日志 0009：MapEffect 0x00 缩至 24.5f（0.5f 内缩后钳制 <= 24.0f，低于 24.16f 感电线）。
        m.DispatchMapEffect(new MapEffectEvent { Index = 0x00, State = 0x00020001u, ObservedAtSec = 14.132f });
        Assert.Equal(24.5f, m.CurrentBounds.HalfWidthOrRadius);
        var domain = WalkableDomain.FromArena(m.CurrentBounds.ToArenaBounds());

        // MeikyoShisui 41085 (872, -813) 曾诱导目标至 r=32.07y。
        m.DispatchCastStarted(
            new EncounterActor { EntityId = 20UL, DataId = 0x233Cu, PositionYalms = new(872f, 0f, -813f) },
            new ActorCastInfo { ActionId = 41085u, HasLocation = true, LocationXZ = new(872f, -813f), EndSec = 42.896f },
            nowSec: 35.196f);
        var meikyoSink = Step(m, time: 36.346f, x: 860.6f, z: -835.2f);
        var meikyoRes = Solve(in domain, meikyoSink.Hazards, new Vector2(860.6f, -835.2f), nowSec: 36.346f);
        Assert.True(Vector2.Distance(meikyoRes.TargetPoint, center) <= 24.05f,
            $"Meikyo target {meikyoRes.TargetPoint} escaped electric fence.");
        m.DispatchCastFinished(new EncounterActor { EntityId = 20UL }, new ActorCastInfo { ActionId = 41085u }, 43.209f);

        // HavocSpiral 41070 曾诱导目标至 r=31.33y。
        m.DispatchCastStarted(new EncounterActor { EntityId = 31UL }, new ActorCastInfo { ActionId = 41070u, RotationRad = 0f, EndSec = 64.548f }, 59.348f);
        m.DispatchCastStarted(new EncounterActor { EntityId = 32UL }, new ActorCastInfo { ActionId = 41070u, RotationRad = 2.094f, EndSec = 64.548f }, 59.348f);
        m.DispatchCastStarted(new EncounterActor { EntityId = 33UL }, new ActorCastInfo { ActionId = 41070u, RotationRad = -2.094f, EndSec = 64.548f }, 59.348f);
        var spiralSink = Step(m, time: 60.0f, x: 866.0f, z: -832.4f);
        var spiralRes = Solve(in domain, spiralSink.Hazards, new Vector2(866.0f, -832.4f), nowSec: 60.0f);
        Assert.True(Vector2.Distance(spiralRes.TargetPoint, center) <= 24.05f,
            $"HavocSpiral target {spiralRes.TargetPoint} escaped electric fence.");
    }

    [Theory]
    [InlineData(40767u, 40770u, 40771u, 150.378f, 795.193f, -3.116f, 9.358f, 11.7f)]
    [InlineData(40766u, 40768u, 40769u, 149.981f, 799.985f, 2.559f, 43.462f, 11.7f)]
    [InlineData(42022u, 42029u, 42030u, 149.981f, 799.985f, 3.074f, 234.295f, 14.7f)]
    public void ShadowLord_GigaSlash_LoggedCombos_HaveAccurateTimingsResyncAndShortCrossingPrePosition(
        uint masterAid,
        uint slash0Aid,
        uint slash1Aid,
        float ox,
        float oz,
        float bossRot,
        float startSec,
        float castDur)
    {
        using var duty = new Duty("a10aquarius");
        var m = duty.Stage(0x4657u);
        var origin = new Vector2(ox, oz);
        var baseEnd = startSec + castDur;

        m.DispatchCastStarted(
            new EncounterActor { EntityId = 10UL, DataId = 0x4657u, PositionYalms = new(origin.X, 0f, origin.Y) },
            new ActorCastInfo { ActionId = masterAid, HasLocation = true, LocationXZ = origin, RotationRad = bossRot, EndSec = baseEnd },
            nowSec: startSec);

        var sink = Step(m, time: startSec + 5.0f, x: ox, z: oz + 4.0f);
        var s0 = Assert.Single(sink.Hazards, h => h.ActionId == slash0Aid);
        var s1 = Assert.Single(sink.FutureHazards, h => h.ActionId == slash1Aid);
        // 核对真实日志结束偏移：+0.3s / +2.4s（修复前 +1.0s / +3.1s 滞后 0.7s）。
        Assert.InRange(s0.EndSec, baseEnd + 0.25f, baseEnd + 0.35f);
        Assert.InRange(s1.EndSec, baseEnd + 2.35f, baseEnd + 2.45f);

        // 预站位必须位于第一刀安全区内，且靠近第二刀安全弧边缘（距第二刀安全弧 <= 2.7y，而非原先对侧约 4.2y）。
        var goal = Assert.Single(sink.Goals);
        Assert.True(s0.ToPrimitive().SignedDistance(goal.TargetXZ) > 0.2f,
            $"Pre-position {goal.TargetXZ} must be strictly outside slash 0.");
        var s1Prim = s1.ToPrimitive();
        var s1SafeAngle = s1.FacingRad + MathF.PI;
        var s1EdgeAngle = s1.FacingRad + s1.Param2;
        var s1EdgeAngleAlt = s1.FacingRad - s1.Param2;
        var standRel = goal.TargetXZ - origin;
        var standAng = MathF.Atan2(standRel.X, standRel.Y);
        var distToEdgeA = Vector2.Distance(goal.TargetXZ, origin + (MechanicsMath.DirectionFromFacing(s1EdgeAngle) * 2.5f));
        var distToEdgeB = Vector2.Distance(goal.TargetXZ, origin + (MechanicsMath.DirectionFromFacing(s1EdgeAngleAlt) * 2.5f));
        var minCrossDist = MathF.Min(distToEdgeA, distToEdgeB);
        Assert.True(minCrossDist <= 2.75f,
            $"Expected short crossing from pre-position (ang={standAng:F2}, s1Safe={s1SafeAngle:F2}) to slash 1 edge, got {minCrossDist:F2}y.");
        Assert.True(s1Prim.SignedDistance(origin + (MechanicsMath.DirectionFromFacing(s1SafeAngle) * 2.5f)) > 0f);

        // 第一刀读条结束后立即将第二刀切入活跃 Hazards（早于其 700ms 真实读条约 1.1s）。
        m.DispatchCastFinished(new EncounterActor { EntityId = 10UL }, new ActorCastInfo { ActionId = slash0Aid }, nowSec: baseEnd + 0.3f);
        var afterS0 = Step(m, time: baseEnd + 0.4f, x: goal.TargetXZ.X, z: goal.TargetXZ.Y);
        Assert.Single(afterS0.Hazards, h => h.ActionId == slash1Aid);

        // 第二刀真实读条到达时必须重同步 EndSec 与 RotationRad。
        var realS1End = baseEnd + 2.42f;
        var realS1Rot = s1.FacingRad + 0.08f;
        m.DispatchCastStarted(
            new EncounterActor { EntityId = 11UL, DataId = 0x233Cu, PositionYalms = new(origin.X, 0f, origin.Y) },
            new ActorCastInfo { ActionId = slash1Aid, HasLocation = true, LocationXZ = origin, RotationRad = realS1Rot, EndSec = realS1End },
            nowSec: baseEnd + 1.4f);
        var resyncSink = Step(m, time: baseEnd + 1.5f, x: goal.TargetXZ.X, z: goal.TargetXZ.Y);
        var resynced = Assert.Single(resyncSink.Hazards, h => h.ActionId == slash1Aid);
        Assert.InRange(resynced.EndSec, realS1End - 0.01f, realS1End + 0.01f);
        Assert.InRange(resynced.FacingRad, realS1Rot - 0.01f, realS1Rot + 0.01f);
    }

    private static SolverResult Solve(in WalkableDomain domain, List<HazardSpec> specs, Vector2 playerPos, float nowSec)
    {
        var haz = new HazardPrimitive[specs.Count];
        for (var i = 0; i < specs.Count; i++)
            haz[i] = specs[i].ToPrimitive();
        return Solve(in domain, haz, playerPos, nowSec);
    }

    private static SolverResult Solve(in WalkableDomain domain, HazardPrimitive[] hazards, Vector2 playerPos, float nowSec)
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(playerPos, 6.0f);
        return solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec, in cfg);
    }

    private static RecordingSink Step(EncounterModule m, float time, float x, float z)
    {
        var player = new EncounterActor { EntityId = 1UL, PartySlot = 0, PositionYalms = new(x, 0f, z) };
        var view = new EncounterWorldView
        {
            Player = player,
            PlayerSlot = 0,
            Actors = [player],
            NowSec = time,
            Arena = m.CurrentBounds,
            RunState = m.RunState
        };
        m.Update(view);
        var sink = new RecordingSink();
        m.Emit(view, sink);
        return sink;
    }

    private sealed class Duty : IDisposable
    {
        private readonly RoslynScriptCompileResult _result;
        private readonly IEncounterScript _script;

        public Duty(string key)
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
                root = root.Parent ?? throw new DirectoryNotFoundException();
            var dir = Path.Combine(root.FullName, "data", "packs", "_official", "duties", key, "scripts");
            var sources = Directory.GetFiles(dir, "*.cs").Order()
                .Select(p => new ScriptSource(Path.GetFileName(p), p, File.ReadAllText(p))).ToArray();
            var mechanics = typeof(EncounterModule).Assembly;
            _result = new RoslynScriptCompiler().CompileOrLoadFromCache(
                sources,
                Path.Combine(root.FullName, "artifacts", "script-validate-cache"),
                new RoslynScriptCompileOptions
                {
                    CacheVersionSalt = "encounter-script-v1",
                    AssemblyNamePrefix = "EncScript_",
                    LoadContextPrefix = "EncScript",
                    SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
                    ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
                    ExtraSharedAssemblies = new Dictionary<string, Assembly> { [mechanics.GetName().Name!] = mechanics }.ToFrozenDictionary()
                });
            Assert.True(_result.Success, string.Join("\n", _result.Diagnostics.Select(d => d.ToString())));
            var type = _result.Assembly!.GetExportedTypes().Single(t => typeof(IEncounterScript).IsAssignableFrom(t) && !t.IsAbstract);
            _script = (IEncounterScript)Activator.CreateInstance(type)!;
        }

        public EncounterModule Stage(uint dataId)
        {
            var boss = new EncounterActor { EntityId = 100UL, DataId = dataId, IsHostile = true };
            var m = Assert.IsAssignableFrom<EncounterModule>(
                ((MultiBossEncounterScript)_script).SyncActiveBoss(new EncounterWorldView { Actors = [boss] }));
            m.ResetRun();
            return m;
        }

        public void Dispose() => _result.LoadContext?.Unload();
    }

    private sealed class RecordingSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<HazardSpec> FutureHazards { get; } = [];
        public List<GoalHintSpec> Goals { get; } = [];
        public List<KinematicsSpec> Kinematics { get; } = [];
        public HashSet<uint> OwnedActionIds { get; } = [];
        public HashSet<uint> OwnedTetherIds { get; } = [];

        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SubmitFutureHazard(in HazardSpec hazard) => FutureHazards.Add(hazard);
        public void SubmitGoal(in GoalHintSpec goal) => Goals.Add(goal);
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) => Kinematics.Add(kinematics);
        public void RegisterOwnedActionId(uint actionId) => OwnedActionIds.Add(actionId);
        public void RegisterOwnedTetherId(uint tetherId) => OwnedTetherIds.Add(tetherId);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) { }
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
    }
}
