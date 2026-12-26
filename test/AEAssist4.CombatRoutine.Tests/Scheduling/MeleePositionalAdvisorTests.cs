using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Dragoon;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Viper;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 近战身位预测器行为测试：覆盖 22 个有身位战技查表、6 近战职业第二层前瞻与真北/脱战/PvP 抑制条件。
public sealed class MeleePositionalAdvisorTests
{
    private const ulong PlayerId = 1;
    private const ulong EnemyId = 9;
    private const ulong AllyId = 10;

    [Theory]
    [InlineData(MonkJobFacts.DemolishId, MeleePositionalAdvisor.Rear)]
    [InlineData(DragoonJobFacts.ChaosThrustId, MeleePositionalAdvisor.Rear)]
    [InlineData(DragoonJobFacts.ChaoticSpringId, MeleePositionalAdvisor.Rear)]
    [InlineData(DragoonJobFacts.WheelingThrustId, MeleePositionalAdvisor.Rear)]
    [InlineData(2255u, MeleePositionalAdvisor.Rear)]
    [InlineData(2258u, MeleePositionalAdvisor.Rear)]
    [InlineData(7481u, MeleePositionalAdvisor.Rear)]
    [InlineData(ReaperJobFacts.GallowsId, MeleePositionalAdvisor.Rear)]
    [InlineData(ReaperJobFacts.ExecutionersGallowsId, MeleePositionalAdvisor.Rear)]
    [InlineData(34612u, MeleePositionalAdvisor.Rear)]
    [InlineData(34613u, MeleePositionalAdvisor.Rear)]
    [InlineData(34622u, MeleePositionalAdvisor.Rear)]
    [InlineData(MonkJobFacts.SnapPunchId, MeleePositionalAdvisor.Flank)]
    [InlineData(MonkJobFacts.PouncingCoeurlId, MeleePositionalAdvisor.Flank)]
    [InlineData(DragoonJobFacts.FangAndClawId, MeleePositionalAdvisor.Flank)]
    [InlineData(3563u, MeleePositionalAdvisor.Flank)]
    [InlineData(7482u, MeleePositionalAdvisor.Flank)]
    [InlineData(ReaperJobFacts.GibbetId, MeleePositionalAdvisor.Flank)]
    [InlineData(ReaperJobFacts.ExecutionersGibbetId, MeleePositionalAdvisor.Flank)]
    [InlineData(34610u, MeleePositionalAdvisor.Flank)]
    [InlineData(34611u, MeleePositionalAdvisor.Flank)]
    [InlineData(34621u, MeleePositionalAdvisor.Flank)]
    [InlineData(MonkJobFacts.BootshineId, MeleePositionalAdvisor.None)]
    [InlineData(DragoonJobFacts.TrueThrustId, MeleePositionalAdvisor.None)]
    [InlineData(97u, MeleePositionalAdvisor.None)]
    public void MapsAllTwentyTwoPositionalActionsAndReturnsNoneForOthers(uint actionId, byte expected)
        => Assert.Equal(expected, MeleePositionalAdvisor.GetActionPositional(actionId));

    [Theory]
    [InlineData(true, false, JobRole.MeleeDps, false, EnemyId, true, false, false, false)]
    [InlineData(false, false, JobRole.MeleeDps, false, EnemyId, true, false, false, false)]
    [InlineData(true, true, JobRole.MeleeDps, false, EnemyId, true, false, false, false)]
    [InlineData(true, false, JobRole.Tank, false, EnemyId, true, false, false, false)]
    [InlineData(true, false, JobRole.MeleeDps, true, EnemyId, true, false, false, false)]
    [InlineData(true, false, JobRole.MeleeDps, false, 0ul, true, false, false, false)]
    [InlineData(true, false, JobRole.MeleeDps, false, AllyId, false, false, false, false)]
    [InlineData(true, false, JobRole.MeleeDps, false, EnemyId, true, true, false, false)]
    [InlineData(true, false, JobRole.MeleeDps, false, EnemyId, true, false, true, false)]
    [InlineData(true, false, JobRole.MeleeDps, false, EnemyId, true, false, false, true)]
    public void SuppressesPositionalWhenGuardrailBlocksPositionalRequirement(
        bool inCombat, bool isPvp, JobRole role, bool isDead,
        ulong targetId, bool targetHostile, bool targetDead, bool hasTrueNorth, bool targetOmnidirectional)
    {
        var frame = Frame(
            job: JobId.Samurai,
            role: role,
            inCombat: inCombat,
            isPvp: isPvp,
            isDead: isDead,
            targetId: targetId == 0 ? null : targetId,
            targetHostile: targetHostile,
            targetDead: targetDead,
            targetOmnidirectional: targetOmnidirectional,
            comboActionId: SamuraiActions.Jinpu.CanonicalId,
            statuses: hasTrueNorth ? [new(PlayerId, JobActionPositional.TrueNorthStatusId, PlayerId, 5_000, 0)] : []);

        var expected = inCombat && !isPvp && role == JobRole.MeleeDps && !isDead && targetId != 0 && targetHostile && !targetDead && !hasTrueNorth && !targetOmnidirectional
            ? MeleePositionalAdvisor.Rear
            : MeleePositionalAdvisor.None;

        var desired = MeleePositionalAdvisor.Evaluate(in frame);
        Assert.Equal(expected, desired);
        Assert.Equal(expected != MeleePositionalAdvisor.None,
            MeleePositionalHint.Capture(in frame, desired, default, new TestCamera()).HasValue);
    }

    [Fact]
    public void LayerPriorityPrefersResolvedGcdOverAcrForecastOverFallbackAndRespectsGuardrails()
    {
        var frame = Frame(
            job: JobId.Samurai,
            comboActionId: SamuraiActions.Jinpu.CanonicalId);

        // Layer 3 兜底（Jinpu → Rear）< Layer 2 ACR 预报（Flank）< Layer 1 已决策 GCD（Mangetsu=None / Gekko=Rear）。
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in frame));
        Assert.Equal(MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.Evaluate(in frame, acrForecastPositional: MeleePositionalAdvisor.Flank));
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in frame, SamuraiActions.Gekko.CanonicalId, acrForecastPositional: MeleePositionalAdvisor.Flank));
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in frame, SamuraiActions.Mangetsu.CanonicalId, acrForecastPositional: MeleePositionalAdvisor.Flank));

        // 真北或全向目标下，即便存在 Layer 1 / Layer 2 预报也应统一抑制为 None。
        var trueNorthFrame = frame with
        {
            Statuses = new StatusSnapshot[] { new(PlayerId, JobActionPositional.TrueNorthStatusId, PlayerId, 5_000, 0) }
        };
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in trueNorthFrame, SamuraiActions.Gekko.CanonicalId, acrForecastPositional: MeleePositionalAdvisor.Flank));

        var invincible = frame with { Entities = new[] { frame.Entities.Span[0] with { IsInvincible = true } } };
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in invincible));
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in invincible, acrForecastPositional: MeleePositionalAdvisor.Flank));
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in invincible, SamuraiActions.Gekko.CanonicalId));

        var omniFrame = Frame(
            job: JobId.Samurai,
            targetOmnidirectional: true,
            comboActionId: SamuraiActions.Jinpu.CanonicalId);
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in omniFrame, SamuraiActions.Gekko.CanonicalId, acrForecastPositional: MeleePositionalAdvisor.Flank));
    }

    [Fact]
    public void PredictsMonkPositionalFromCoeurlFormCoeurlFuryAndDemolishLevel()
    {
        var rear = Frame(
            job: JobId.Monk,
            level: MonkJobFacts.DemolishLevel,
            statuses: [new(PlayerId, MonkJobFacts.CoeurlFormStatus, PlayerId, 10_000, 0)],
            gauge: new JobGaugePayload { Kind = JobGaugeKind.Monk, SchemaVersion = 1, Monk = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0) });
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in rear));

        var belowDemolishLevel = rear with
        {
            Player = rear.Player with { Level = (byte)(MonkJobFacts.DemolishLevel - 1) }
        };
        Assert.Equal(MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.Evaluate(in belowDemolishLevel));

        var flank = rear with
        {
            JobGauge = new JobGaugePayload { Kind = JobGaugeKind.Monk, SchemaVersion = 1, Monk = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 1, 0) }
        };
        Assert.Equal(MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.Evaluate(in flank));

        var pb = rear with
        {
            Statuses = new StatusSnapshot[]
            {
                new(PlayerId, MonkJobFacts.CoeurlFormStatus, PlayerId, 10_000, 0),
                new(PlayerId, MonkJobFacts.PerfectBalanceStatus, PlayerId, 10_000, 3)
            }
        };
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in pb));
    }

    [Theory]
    [InlineData(DragoonJobFacts.DisembowelId, (byte)100, MeleePositionalAdvisor.Rear)]
    [InlineData(DragoonJobFacts.SpiralBlowId, (byte)100, MeleePositionalAdvisor.Rear)]
    [InlineData(DragoonJobFacts.ChaosThrustId, (byte)100, MeleePositionalAdvisor.Rear)]
    [InlineData(DragoonJobFacts.ChaoticSpringId, (byte)100, MeleePositionalAdvisor.Rear)]
    [InlineData(DragoonJobFacts.FullThrustId, (byte)100, MeleePositionalAdvisor.Flank)]
    [InlineData(DragoonJobFacts.HeavensThrustId, (byte)100, MeleePositionalAdvisor.Flank)]
    [InlineData(DragoonJobFacts.DisembowelId, (byte)49, MeleePositionalAdvisor.None)]
    [InlineData(DragoonJobFacts.ChaosThrustId, (byte)57, MeleePositionalAdvisor.None)]
    [InlineData(DragoonJobFacts.FullThrustId, (byte)55, MeleePositionalAdvisor.None)]
    public void PredictsDragoonPositionalFromComboAndLevel(uint comboId, byte level, byte expected)
    {
        var frame = Frame(job: JobId.Dragoon, level: level, comboActionId: comboId);
        Assert.Equal(expected, MeleePositionalAdvisor.Evaluate(in frame));
    }

    [Fact]
    public void PredictsNinjaPositionalFromGustSlashAndKazematoi()
    {
        var noKazematoi = Frame(
            job: JobId.Ninja,
            comboActionId: NinjaActions.GustSlash.CanonicalId,
            gauge: new JobGaugePayload { Kind = JobGaugeKind.Ninja, SchemaVersion = 1, Ninja = new NinjaGauge(0, 0) });
        Assert.Equal(MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.Evaluate(in noKazematoi));

        var hasKazematoi = noKazematoi with { JobGauge = new JobGaugePayload { Kind = JobGaugeKind.Ninja, SchemaVersion = 1, Ninja = new NinjaGauge(0, 2) } };
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in hasKazematoi));

        var mudra = noKazematoi with { Statuses = new StatusSnapshot[] { new(PlayerId, NinjaJobFacts.MudraStatus, PlayerId, 5_000, 0) } };
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in mudra));

        var belowArmorCrush = Frame(
            job: JobId.Ninja,
            level: (byte)(NinjaJobFacts.ArmorCrushLevel - 1),
            comboActionId: NinjaActions.GustSlash.CanonicalId,
            gauge: new JobGaugePayload { Kind = JobGaugeKind.Ninja, SchemaVersion = 1, Ninja = new NinjaGauge(0, 0) });
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in belowArmorCrush));
    }

    [Fact]
    public void PredictsSamuraiPositionalFromComboAndMeikyoShisui()
    {
        var jinpu = Frame(job: JobId.Samurai, comboActionId: SamuraiActions.Jinpu.CanonicalId);
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in jinpu));

        var shifu = Frame(job: JobId.Samurai, comboActionId: SamuraiActions.Shifu.CanonicalId);
        Assert.Equal(MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.Evaluate(in shifu));

        var meikyoNeedGetsu = Frame(
            job: JobId.Samurai,
            statuses: [new(PlayerId, SamuraiJobFacts.MeikyoShisuiStatus, PlayerId, 10_000, 3)],
            gauge: new JobGaugePayload { Kind = JobGaugeKind.Samurai, SchemaVersion = 1, Samurai = new SamuraiGauge(0, 0, SamuraiSen.Setsu, SamuraiKaeshi.None) });
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in meikyoNeedGetsu));

        var meikyoNeedKa = meikyoNeedGetsu with
        {
            JobGauge = new JobGaugePayload { Kind = JobGaugeKind.Samurai, SchemaVersion = 1, Samurai = new SamuraiGauge(0, 0, SamuraiSen.Setsu | SamuraiSen.Getsu, SamuraiKaeshi.None) }
        };
        Assert.Equal(MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.Evaluate(in meikyoNeedKa));

        var meikyoFullSen = meikyoNeedGetsu with
        {
            JobGauge = new JobGaugePayload { Kind = JobGaugeKind.Samurai, SchemaVersion = 1, Samurai = new SamuraiGauge(0, 0, SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None) }
        };
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in meikyoFullSen));
    }

    [Fact]
    public void PredictsReaperPositionalFromSoulReaverAndEnhancedBuffs()
    {
        var defaultSoulReaver = Frame(
            job: JobId.Reaper,
            statuses: [new(PlayerId, ReaperJobFacts.SoulReaverStatus, PlayerId, 15_000, 1)]);
        Assert.Equal(MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.Evaluate(in defaultSoulReaver));

        var gibbet = Frame(
            job: JobId.Reaper,
            statuses:
            [
                new(PlayerId, ReaperJobFacts.SoulReaverStatus, PlayerId, 15_000, 1),
                new(PlayerId, ReaperJobFacts.EnhancedGibbetStatus, PlayerId, 30_000, 0)
            ]);
        Assert.Equal(MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.Evaluate(in gibbet));

        var gallows = Frame(
            job: JobId.Reaper,
            statuses:
            [
                new(PlayerId, ReaperJobFacts.ExecutionerStatus, PlayerId, 15_000, 1),
                new(PlayerId, ReaperJobFacts.EnhancedGallowsStatus, PlayerId, 30_000, 0)
            ]);
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in gallows));

        var enshrouded = gibbet with
        {
            Statuses = new StatusSnapshot[]
            {
                new(PlayerId, ReaperJobFacts.SoulReaverStatus, PlayerId, 15_000, 1),
                new(PlayerId, ReaperJobFacts.EnshroudedStatus, PlayerId, 15_000, 0)
            }
        };
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in enshrouded));
    }

    [Fact]
    public void PredictsViperPositionalFromStingComboDreadComboAndBuffTimers()
    {
        var huntersSting = Frame(job: JobId.Viper, comboActionId: ViperActions.HuntersSting.CanonicalId);
        Assert.Equal(MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.Evaluate(in huntersSting));

        var swiftskinsSting = Frame(job: JobId.Viper, comboActionId: ViperActions.SwiftskinsSting.CanonicalId);
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in swiftskinsSting));

        var huntersCoilDone = Frame(
            job: JobId.Viper,
            gauge: new JobGaugePayload { Kind = JobGaugeKind.Viper, SchemaVersion = 1, Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.HuntersCoil, ViperSerpentCombo.None) });
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in huntersCoilDone));

        var swiftskinsCoilDone = Frame(
            job: JobId.Viper,
            gauge: new JobGaugePayload { Kind = JobGaugeKind.Viper, SchemaVersion = 1, Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.SwiftskinsCoil, ViperSerpentCombo.None) });
        Assert.Equal(MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.Evaluate(in swiftskinsCoilDone));

        var dreadwinderNeedSwiftscaled = Frame(
            job: JobId.Viper,
            statuses:
            [
                new(PlayerId, ViperJobFacts.HuntersInstinctStatus, PlayerId, 25_000, 0),
                new(PlayerId, ViperJobFacts.SwiftscaledStatus, PlayerId, 10_000, 0)
            ],
            gauge: new JobGaugePayload { Kind = JobGaugeKind.Viper, SchemaVersion = 1, Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.Dreadwinder, ViperSerpentCombo.None) });
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in dreadwinderNeedSwiftscaled));

        var reawakened = huntersSting with
        {
            Statuses = new StatusSnapshot[] { new(PlayerId, ViperJobFacts.ReawakenedStatus, PlayerId, 20_000, 0) }
        };
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in reawakened));
    }

    [Fact]
    public void ObservesTrueNorthAndJobBuffsBeyondSixtyFourStatuses()
    {
        var statuses = new List<StatusSnapshot>(75);
        for (uint i = 0; i < 70; i++)
            statuses.Add(new StatusSnapshot(EnemyId, 50_000u + i, PlayerId, 30_000, 0));

        statuses.Add(new StatusSnapshot(PlayerId, ReaperJobFacts.SoulReaverStatus, PlayerId, 15_000, 1));
        statuses.Add(new StatusSnapshot(PlayerId, ReaperJobFacts.EnhancedGallowsStatus, PlayerId, 30_000, 0));
        statuses.Add(new StatusSnapshot(PlayerId, JobActionPositional.TrueNorthStatusId, PlayerId, 10_000, 0));

        var withTrueNorth = Frame(job: JobId.Reaper, statuses: [.. statuses]);
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in withTrueNorth));

        statuses.RemoveAt(statuses.Count - 1);
        var withoutTrueNorth = Frame(job: JobId.Reaper, statuses: [.. statuses]);
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in withoutTrueNorth));
    }

    [Theory]
    [InlineData(0f, MeleePositionalAdvisor.Rear, true)]
    [InlineData(0f, MeleePositionalAdvisor.Flank, false)]
    [InlineData(MathF.PI / 2, MeleePositionalAdvisor.Flank, true)]
    [InlineData(-MathF.PI / 2, MeleePositionalAdvisor.Flank, true)]
    [InlineData(MathF.PI, MeleePositionalAdvisor.Rear, false)]
    [InlineData(MathF.PI, MeleePositionalAdvisor.Flank, false)]
    public void IndicatorFollowsTargetRotationAndBothFlanks(float facing, byte desired, bool aligned)
    {
        var frame = Frame(JobId.Reaper);
        var target = frame.Entities.Span[0] with { FacingRadians = facing };
        frame = frame with { Entities = new[] { target } };
        var window = frame.ExecutionWindow with { GcdDurationMs = 2_500, GcdRemainingMs = 625 };
        var hint = MeleePositionalHint.Capture(in frame, desired, window, new TestCamera());

        Assert.True(hint.HasValue);
        Assert.Equal(aligned, hint.Value.Aligned);
        Assert.Equal(0.75f, hint.Value.Progress);
        var forward = Geometry.Direction(facing);
        var first = Geometry.Direction(hint.Value.SectorFacing(0));
        if (desired == MeleePositionalAdvisor.Rear)
        {
            Assert.Equal(1, hint.Value.SectorCount);
            Assert.Equal(-1f, Vector3.Dot(first, forward), 5);
        }
        else
        {
            Assert.Equal(2, hint.Value.SectorCount);
            Assert.Equal(0f, Vector3.Dot(first, forward), 5);
            Assert.Equal(-1f, Vector3.Dot(first, Geometry.Direction(hint.Value.SectorFacing(1))), 5);
        }
    }

    [Theory]
    [InlineData(1f, 1f, false, false)]
    [InlineData(-1f, 1f, false, false)]
    [InlineData(1f, -1f, true, false)]
    [InlineData(-1f, -1f, true, false)]
    [InlineData(1.01f, 1f, false, true)]
    [InlineData(-1.01f, -1f, false, true)]
    [InlineData(0f, 0f, false, false)]
    public void IndicatorKeepsBothBoundariesAndTheCenterOutOfTheFlanks(
        float x, float z, bool atRear, bool atFlank)
    {
        // 目标位于原点，面向 +Z。对角线分别是 ±45°、±135°，中心重合时仍需提示移动。
        var frame = Frame(JobId.Reaper);
        frame = frame with { Player = frame.Player with { PositionYalms = new Vector3(x, 0, z) } };
        var camera = new TestCamera();
        var rear = MeleePositionalHint.Capture(frame, MeleePositionalAdvisor.Rear, default, camera);
        var flank = MeleePositionalHint.Capture(frame, MeleePositionalAdvisor.Flank, default, camera);

        Assert.True(rear.HasValue);
        Assert.True(flank.HasValue);
        Assert.Equal(atRear, rear.Value.Aligned);
        Assert.Equal(atFlank, flank.Value.Aligned);
    }


    [Fact]
    public void IndicatorSkipsUnknownTargetInvalidGeometryAndUnavailableCamera()
    {
        var frame = Frame(JobId.Reaper);
        var camera = new TestCamera();
        var target = frame.Entities.Span[0];
        const byte rear = MeleePositionalAdvisor.Rear;
        var invalidCenter = target with { PositionYalms = new Vector3(0, float.NaN, 0) };
        Assert.Null(MeleePositionalHint.Capture(frame with { Entities = new[] { invalidCenter } }, rear, default, camera));
        var invalidPlayer = frame.Player with { PositionYalms = new Vector3(float.PositiveInfinity, 0, 0) };
        Assert.Null(MeleePositionalHint.Capture(frame with { Player = invalidPlayer }, rear, default, camera));
        Assert.Null(MeleePositionalHint.Capture(frame, rear, default, null));
        Assert.Null(MeleePositionalHint.Capture(frame with { Entities = default }, rear, default, camera));
        Assert.Null(MeleePositionalHint.Capture(frame with { Entities = new[] { target with { IsTargetable = false } } }, rear, default, camera));
        Assert.Null(MeleePositionalHint.Capture(frame with { Entities = new[] { target with { FacingRadians = float.NaN } } }, rear, default, camera));
    }

    [Fact]
    public void PlayerPointCanDrawWithoutTargetAndRespectCombatOnly()
    {
        var frame = Frame(JobId.Reaper, inCombat: false, targetId: null);
        var camera = new TestCamera();
        var style = new MeleePositionalStyle();
        Assert.Null(MeleePositionalGuides.Capture(frame, style, camera, null));
        style.PlayerPoint.Enabled = true;
        var point = MeleePositionalGuides.Capture(frame, style, camera, null);
        Assert.Equal(frame.Player.PositionYalms, point?.Player);
        Assert.Null(point?.Target);
        style.PlayerPointCombatOnly = true;
        Assert.Null(MeleePositionalGuides.Capture(frame, style, camera, null));
        Assert.NotNull(MeleePositionalGuides.Capture(Frame(JobId.Reaper, targetId: null), style, camera, null));
        Assert.Null(MeleePositionalGuides.Capture(Frame(JobId.Reaper, isPvp: true), style, camera, null));
        Assert.Null(MeleePositionalGuides.Capture(Frame(JobId.Reaper, isDead: true), style, camera, null));
    }

    [Fact]
    public void AttackRingsDoNotDependOnAPositionalAndRejectInvalidTargets()
    {
        var camera = new TestCamera();
        var style = new MeleePositionalStyle();
        style.AttackRange.Enabled = true;
        style.GibbonRange.Enabled = true;
        var frame = Frame(JobId.Reaper, targetOmnidirectional: true);
        var guides = MeleePositionalGuides.Capture(frame, style, camera, null);
        Assert.Equal(Vector3.Zero, guides?.Target);
        Assert.Null(guides?.Player);
        Assert.Null(MeleePositionalGuides.Capture(frame, style, null, null));
        Assert.Null(MeleePositionalGuides.Capture(Frame(JobId.Reaper, targetHostile: false), style, camera, null));
        Assert.Null(MeleePositionalGuides.Capture(Frame(JobId.Reaper, targetDead: true), style, camera, null));
        style.AttackRange.Enabled = false;
        Assert.Null(MeleePositionalGuides.Capture(frame, style, camera, null));

        style.AttackRange.Enabled = true;
        style.GibbonRange.Enabled = false;
        var targetFrame = Frame(JobId.Reaper);
        var hint = MeleePositionalHint.Capture(targetFrame, MeleePositionalAdvisor.Rear, default, camera);
        var shared = MeleePositionalGuides.Capture(targetFrame, style, null, hint);
        Assert.NotNull(shared);
        Assert.Equal(hint?.Projection, shared?.Projection);
        Assert.Equal(hint?.Center, shared?.Target);
    }

    [Fact]
    public void NonCombatRoleSkipsRangeRings()
    {
        var camera = new TestCamera();
        var style = new MeleePositionalStyle();
        style.AttackRange.Enabled = true;
        style.GibbonRange.Enabled = true;

        Assert.Null(MeleePositionalGuides.Capture(Frame(JobId.Samurai, role: JobRole.None), style, camera, null));
    }

    [Fact]
    public void InvalidPlayerHitboxRadiusIsIgnoredInAttackRange()
    {
        var camera = new TestCamera();
        var style = new MeleePositionalStyle();
        style.AttackRange.Enabled = true;
        var frame = Frame(JobId.Samurai);
        frame = frame with { Player = frame.Player with { HitboxRadiusYalms = float.NaN } };

        var guides = MeleePositionalGuides.Capture(frame, style, camera, null);

        // 目标判定半径 1 + 非法玩家半径按 0 + 近战距离 3。
        Assert.NotNull(guides);
        Assert.Equal(4f, guides.Value.AttackRadius, 4);
    }

    [Theory]
    [InlineData(JobRole.Tank, 3f)]
    [InlineData(JobRole.MeleeDps, 3f)]
    [InlineData(JobRole.RangedDps, 25f)]
    [InlineData(JobRole.Healer, 25f)]
    [InlineData(JobRole.MagicDps, 25f)]
    public void AttackRangeFollowsRoleDistanceOnTopOfBothHitboxes(JobRole role, float attackRange)
    {
        var camera = new TestCamera();
        var style = new MeleePositionalStyle { HideRangeRingsForRanged = false };
        style.AttackRange.Enabled = true;
        var guides = MeleePositionalGuides.Capture(Frame(JobId.Samurai, role: role), style, camera, null);

        Assert.NotNull(guides);
        // 目标判定半径 1 + 玩家判定半径 0.5。
        Assert.Equal(1.5f + attackRange, guides.Value.AttackRadius, 4);
    }

    [Theory]
    [InlineData(JobRole.RangedDps)]
    [InlineData(JobRole.Healer)]
    [InlineData(JobRole.MagicDps)]
    public void PositionalHintSkipsRangedRoles(JobRole role)
    {
        var frame = Frame(JobId.Bard, role: role);
        var camera = new TestCamera();

        Assert.Null(MeleePositionalHint.Capture(frame, MeleePositionalAdvisor.Rear, default, camera));
        Assert.Null(MeleePositionalHint.Capture(frame, MeleePositionalAdvisor.Flank, default, camera));
    }

    [Theory]
    [InlineData(JobRole.RangedDps)]
    [InlineData(JobRole.Healer)]
    [InlineData(JobRole.MagicDps)]
    public void RangedRolesHideRangeRingsByDefaultWithoutHidingPlayerPoint(JobRole role)
    {
        var frame = Frame(JobId.Bard, role: role);
        var camera = new TestCamera();
        var style = new MeleePositionalStyle();
        style.AttackRange.Enabled = true;
        style.GibbonRange.Enabled = true;

        Assert.True(style.HideRangeRingsForRanged);
        Assert.Null(MeleePositionalGuides.Capture(frame, style, camera, null));

        style.PlayerPoint.Enabled = true;
        var pointOnly = MeleePositionalGuides.Capture(frame, style, camera, null);
        Assert.NotNull(pointOnly);
        Assert.Equal(frame.Player.PositionYalms, pointOnly.Value.Player);
        Assert.Null(pointOnly.Value.Target);
        Assert.Equal(0f, pointOnly.Value.AttackRadius);

        style.HideRangeRingsForRanged = false;
        var withRing = MeleePositionalGuides.Capture(frame, style, camera, null);
        Assert.NotNull(withRing);
        Assert.NotNull(withRing.Value.Target);
        // 目标判定半径 1 + 玩家判定半径 0.5 + 远程距离 25。
        Assert.Equal(26.5f, withRing.Value.AttackRadius, 4);
    }

    [Theory]
    [InlineData(JobRole.Tank)]
    [InlineData(JobRole.MeleeDps)]
    public void MeleeAndTankRolesKeepRangeRingsWhenHideRangedIsEnabled(JobRole role)
    {
        var camera = new TestCamera();
        var style = new MeleePositionalStyle();
        style.AttackRange.Enabled = true;

        Assert.True(style.HideRangeRingsForRanged);
        var guides = MeleePositionalGuides.Capture(Frame(JobId.Samurai, role: role), style, camera, null);

        Assert.NotNull(guides);
        Assert.NotNull(guides.Value.Target);
        // 目标判定半径 1 + 玩家判定半径 0.5 + 近战距离 3。
        Assert.Equal(4.5f, guides.Value.AttackRadius, 4);
    }

    [Fact]
    public void RangeRingsCanFollowPlayerHeightInsteadOfTargetHeight()
    {
        var frame = Frame(JobId.Samurai);
        frame = frame with { Player = frame.Player with { PositionYalms = new Vector3(0f, 3f, -2f) } };
        var style = new MeleePositionalStyle();
        style.AttackRange.Enabled = true;
        var camera = new TestCamera();

        var defaultHeight = MeleePositionalGuides.Capture(frame, style, camera, null);
        Assert.Equal(new Vector3(0f, 3f, 0f), defaultHeight?.Target);

        style.RangeRingAtPlayerHeight = false;
        var targetHeight = MeleePositionalGuides.Capture(frame, style, camera, null);
        Assert.Equal(Vector3.Zero, targetHeight?.Target);
    }

    private sealed class TestCamera : IMemApiWorldProjection
    {
        public bool TryGetProjection(out WorldProjection projection)
        {
            projection = new WorldProjection(Matrix4x4.Identity, new Vector2(800, 600));
            return true;
        }
    }

    private static CombatFrame Frame(
        JobId job,
        JobRole role = JobRole.MeleeDps,
        byte level = 100,
        bool inCombat = true,
        bool isPvp = false,
        bool isDead = false,
        ulong? targetId = EnemyId,
        bool targetHostile = true,
        bool targetDead = false,
        bool targetOmnidirectional = false,
        uint comboActionId = 0,
        StatusSnapshot[]? statuses = null,
        JobGaugePayload? gauge = null)
    {
        var entities = targetId is { } tid and not 0
            ? new EntitySnapshot[]
            {
                new(tid, 100, targetHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
                    new Vector3(0, 0, 0), 1f, 0f, false, false, 0, 0, true, targetHostile, targetDead, inCombat, 100_000, 100_000, 0, 0, null)
                {
                    IsOmnidirectional = targetOmnidirectional
                }
            }
            : [];

        return new CombatFrame(
            new CombatFrameHeader(1_000, 1, 1),
            new PlayerSnapshot(
                PlayerId, job, level,
                new Vector3(0, 0, -2), 0f,
                100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: 0, CastRemainingMs: 0,
                IsDead: isDead, InCombat: inCombat, CurrentTargetObjectId: targetId)
            {
                Role = role,
                HitboxRadiusYalms = 0.5f,
                Combo = new ComboSnapshot(comboActionId, comboActionId == 0 ? 0 : 25_000)
            },
            new CurrentTargetSnapshot(targetId),
            new ReadOnlyMemory<PartyMemberSnapshot>([]),
            new ReadOnlyMemory<EntitySnapshot>(entities),
            new ReadOnlyMemory<StatusSnapshot>(statuses ?? []),
            gauge,
            new ReadOnlyMemory<ActionStateSnapshot>([]),
            new EncounterSnapshot(inCombat, 1000, null, 1, null, DutyState.InProgress, 0, isPvp, false, false, null),
            default,
            default,
            default,
            default,
            default);
    }
}
