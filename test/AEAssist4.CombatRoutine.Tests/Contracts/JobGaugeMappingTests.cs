using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Sage;
using AEAssist4.Jobs.WhiteMage;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 直接验证内置职业对真实量谱源接口的映射与发布。
public sealed class JobGaugeMappingTests
{
    // JobGaugeKind 的成员名与 JobId 的成员名一一对应（青魔是个例外：它有种类名但没有分区）。
    // 用名字对上，是为了让"加了枚举成员忘了加槽位/忘了接分发"必然打挂下面几条测试。
    private static IEnumerable<(JobId Job, JobGaugeKind Kind)> CombatJobs()
        => Enum.GetValues<JobGaugeKind>()
            .Where(kind => kind != JobGaugeKind.BlueMage)
            .Select(kind => (Enum.Parse<JobId>(kind.ToString()), kind));

    // 每个战斗职业都装得出载荷：种类对得上、只填了那一个槽位、槽位里的值来自同名源属性。
    // 白魔与贤者把客户端读到的"已充能多久"换算成"距下一层还差多久"，只有它们的槽位值不照抄源属性。
    [Fact]
    public void EveryCombatJobBuildsAMatchingPayload()
    {
        var source = new FakeJobGauge();
        var mapped = 0;
        foreach (var (job, kind) in CombatJobs())
        {
            Assert.True(JobGaugeMapping.TryBuild(job, source, out var payload), job.ToString());
            Assert.Equal(kind, payload.Kind);
            Assert.Equal(1, FilledSlotCount(payload));

            if (kind is not (JobGaugeKind.WhiteMage or JobGaugeKind.Sage))
            {
                // 源接口与载荷的属性同名，所以"装错源属性"能被这条抓住。
                var name = kind.ToString();
                var expected = typeof(IJobGaugeSource).GetProperty(name)!.GetValue(source);
                Assert.Equal(expected, typeof(JobGaugePayload).GetProperty(name)!.GetValue(payload));
            }

            mapped++;
        }

        // 22 个带量谱职业，一个不少。写死个数是为了让"加了职业但这条没跟着改"当场可见。
        Assert.Equal(22, mapped);
    }

    // 白魔的百合剩余量在职业定义里换算：满层记 0，未满层记"距下一朵还差多少"。客户端读到的是已充能时间，
    // 两者方向相反，所以这条不能并进上面的同名比对。
    [Theory]
    [InlineData((int)WhiteMageJobFacts.LilyCap, 12_345, 0)]
    [InlineData(1, 5_000, (int)(WhiteMageJobFacts.LilyIntervalMs - 5_000))]
    [InlineData(0, 0, (int)WhiteMageJobFacts.LilyIntervalMs)]
    [InlineData(0, 999_999, 0)]
    public void WhiteMageRemainingLilyTimeIsConvertedFromElapsedTime(int lily, int elapsedMs, int expectedRemainingMs)
    {
        Assert.True(JobGaugeMapping.TryBuild(JobId.WhiteMage, new FakeJobGauge(lily, elapsedMs), out var payload));
        Assert.Equal(JobGaugeKind.WhiteMage, payload.Kind);
        Assert.Equal(expectedRemainingMs, payload.WhiteMage?.LilyRemainingMs);
    }

    // 贤者同理：蛇胆满层记 0，未满层记"距下一颗还差多少"。
    [Theory]
    [InlineData((int)SageJobFacts.AddersgallCap, 12_345, 0)]
    [InlineData(1, 5_000, (int)(SageJobFacts.AddersgallIntervalMs - 5_000))]
    [InlineData(0, 0, (int)SageJobFacts.AddersgallIntervalMs)]
    [InlineData(0, 999_999, 0)]
    public void SageRemainingAddersgallTimeIsConvertedFromElapsedTime(int addersgall, int elapsedMs, int expectedRemainingMs)
    {
        Assert.True(JobGaugeMapping.TryBuild(JobId.Sage, new FakeJobGauge(sageAddersgall: addersgall, sageElapsedMs: elapsedMs), out var payload));
        Assert.Equal(JobGaugeKind.Sage, payload.Kind);
        Assert.Equal(expectedRemainingMs, payload.Sage?.AddersgallRemainingMs);
    }

    // 没有量谱分区的职业一律报"没有量谱"：部分基础职业、能工采集匠、以及游戏侧就没有分区的青魔。
    [Theory]
    [InlineData(JobId.BlueMage)]
    [InlineData(JobId.Gladiator)]
    [InlineData(JobId.Marauder)]
    [InlineData(JobId.Archer)]
    [InlineData(JobId.Rogue)]
    [InlineData(JobId.Carpenter)]
    [InlineData(JobId.Miner)]
    public void JobsWithoutAGaugePartitionReportNoGauge(JobId job)
        => Assert.False(JobGaugeMapping.TryBuild(job, new FakeJobGauge(), out _));

    // 游戏内格斗家、咒术师、秘术师原生具备对应特职量谱分区，宿主直接按对应特职槽位读取真实量谱。
    [Theory]
    [InlineData(JobId.Pugilist, JobGaugeKind.Monk)]
    [InlineData(JobId.Thaumaturge, JobGaugeKind.BlackMage)]
    [InlineData(JobId.Arcanist, JobGaugeKind.Summoner)]
    public void BaseClassesWithLiveGaugeBuildMatchingPayload(JobId baseClass, JobGaugeKind expectedKind)
    {
        var gauges = new FakeJobGauge();
        Assert.True(JobGaugeMapping.TryBuild(baseClass, gauges, out var payload), baseClass.ToString());
        Assert.Equal(expectedKind, payload.Kind);
        Assert.Equal(1, FilledSlotCount(payload));

        var source = new MappingSource(baseClass, gauges);
        CombatFrame published = default;
        Assert.True(new CombatFramePublisher(source, new TargetMemory()).TryPublish(frame => published = frame), baseClass.ToString());
        Assert.Equal(expectedKind, published.JobGauge?.Kind);
    }

    // 来源抛异常时当帧视为无量谱而不向上抛出（防止发布器整帧跳过丢失其他分区）。
    [Fact]
    public void AThrowingSourceReportsNoGaugeAndStillPublishesTheFrame()
    {
        Assert.False(JobGaugeMapping.TryBuild(JobId.Dancer, new ThrowingJobGauge(), out _));

        var source = new MappingSource(JobId.Dancer, new ThrowingJobGauge());
        Assert.True(new CombatFramePublisher(source, new TargetMemory()).TryPublish(frame => Assert.False(frame.JobGauge.HasValue)));
    }

    // 端到端：映射出来的每一份载荷都必须真的能过发布器的合法性闸门。
    // 这两层分居 MemApi 与 Targeting，只有跑一遍才知道口径没走岔——载荷里多填一个槽位就红了。
    [Fact]
    public void EveryMappedPayloadPassesThePublisherGate()
    {
        var gauges = new FakeJobGauge();
        foreach (var (job, kind) in CombatJobs())
        {
            Assert.True(JobGaugeMapping.TryBuild(job, gauges, out _), job.ToString());
            var source = new MappingSource(job, gauges);
            CombatFrame published = default;
            Assert.True(new CombatFramePublisher(source, new TargetMemory()).TryPublish(frame => published = frame), kind.ToString());
            Assert.Equal(kind, published.JobGauge?.Kind);
        }
    }

    // 只数"职业槽位"：可空属性就是槽位，`Kind` 与 `SchemaVersion` 是载荷自己的字段，不是槽位。
    private static int FilledSlotCount(JobGaugePayload payload)
        => typeof(JobGaugePayload).GetProperties()
            .Where(property => Nullable.GetUnderlyingType(property.PropertyType) is not null)
            .Count(property => property.GetValue(payload) is not null);

    // 每个属性都给一个能一眼认出来的值，装错源属性时断言会立刻发现。
    // 白魔的百合、贤者的蛇胆各有字段可调，用于覆盖"满层/未满层"的换算分支。
    private class FakeJobGauge(int lily = 63, int lilyElapsedMs = 65, int sageAddersgall = 69, int sageElapsedMs = 71)
        : IMemApiJobGauge
    {
        public PaladinGauge Paladin => new(11);
        public WarriorGauge Warrior => new(12);
        public DarkKnightGauge DarkKnight => new(13, true, 14, 15, DarkKnightDeliriumStep.Torcleaver);
        public GunbreakerGauge Gunbreaker => new(16, 17);
        public MonkGauge Monk => new(18, MonkBeastChakra.OpoOpo, MonkBeastChakra.Raptor, MonkBeastChakra.Coeurl, MonkNadi.Solar, 19, 20, 21, 22);
        public DragoonGauge Dragoon => new(23, 24, true, 25);
        public NinjaGauge Ninja => new(26, 27);
        public SamuraiGauge Samurai => new(28, 29, SamuraiSen.Setsu | SamuraiSen.Ka, SamuraiKaeshi.Namikiri);
        public ReaperGauge Reaper => new(30, 31, 32, 33, 34);
        public ViperGauge Viper => new(35, 36, 37, ViperDreadCombo.HuntersDen, ViperSerpentCombo.FourthLegacy);
        // 魂之声与诗心必须落在发布器认的范围内，否则"过闸门"那条测的就不是映射而是边界。
        public BardGauge Bard => new(BardSong.ArmysPaeon, 38, 2, 40, BardCoda.Mage, BardCoda.Army, BardCoda.Wanderer) { LastSong = BardSong.MagesBallad };
        public MachinistGauge Machinist => new(41, 42, true, false, 43, 44, 45);
        public DancerGauge Dancer => new(46, 47, 48, true, 49);
        public BlackMageGauge BlackMage => new(50, 51, 52, 53, 54, 55, true, false, true, false);
        public SummonerGauge Summoner => new(56, 57, 58, 59, true, SummonerPet.Carbuncle, SummonerPetGlam.Garuda, SummonerAttunement.Titan,
            true, false, true, false, true, false, true, false);
        public RedMageGauge RedMage => new(60, 61, 62);
        public WhiteMageGauge WhiteMage => new((byte)lily, 64, lilyElapsedMs);
        public ScholarGauge Scholar => new(66, 67, 68, ScholarDismissedFairy.Selene);
        public AstrologianGauge Astrologian => new(AstrologianCard.Balance, AstrologianCard.Lord, AstrologianCard.None, AstrologianCard.Lady, AstrologianDraw.Umbral);
        public SageGauge Sage => new((byte)sageAddersgall, 70, true, sageElapsedMs);
        public PictomancerGauge Pictomancer => new(72, 73, PictomancerCanvasFlags.Weapon, PictomancerCreatureFlags.MadeenPortrait);
        public BeastmasterGauge Beastmaster => new(74, 75, 76, 1, 2, BeastmasterAffinity.Rampant, 3, 0x21, 0x09);
        public bool HasPet => true;
    }

    private sealed class ThrowingJobGauge : IMemApiJobGauge
    {
        private static T Fail<T>() => throw new InvalidOperationException("模拟量谱来源故障");
        public PaladinGauge Paladin => Fail<PaladinGauge>();
        public WarriorGauge Warrior => Fail<WarriorGauge>();
        public DarkKnightGauge DarkKnight => Fail<DarkKnightGauge>();
        public GunbreakerGauge Gunbreaker => Fail<GunbreakerGauge>();
        public MonkGauge Monk => Fail<MonkGauge>();
        public DragoonGauge Dragoon => Fail<DragoonGauge>();
        public NinjaGauge Ninja => Fail<NinjaGauge>();
        public SamuraiGauge Samurai => Fail<SamuraiGauge>();
        public ReaperGauge Reaper => Fail<ReaperGauge>();
        public ViperGauge Viper => Fail<ViperGauge>();
        public BardGauge Bard => Fail<BardGauge>();
        public MachinistGauge Machinist => Fail<MachinistGauge>();
        public DancerGauge Dancer => Fail<DancerGauge>();
        public BlackMageGauge BlackMage => Fail<BlackMageGauge>();
        public SummonerGauge Summoner => Fail<SummonerGauge>();
        public RedMageGauge RedMage => Fail<RedMageGauge>();
        public WhiteMageGauge WhiteMage => Fail<WhiteMageGauge>();
        public ScholarGauge Scholar => Fail<ScholarGauge>();
        public AstrologianGauge Astrologian => Fail<AstrologianGauge>();
        public SageGauge Sage => Fail<SageGauge>();
        public PictomancerGauge Pictomancer => Fail<PictomancerGauge>();
        public BeastmasterGauge Beastmaster => Fail<BeastmasterGauge>();
        public bool HasPet => Fail<bool>();
    }

    // 与真实采样器同形状：量谱这一项直接走 JobGaugeMapping，映射失败就是"这一帧没有量谱"。
    // 其余分区一律报"有、但是空的"，玩家必须有（否则发布器整帧跳过，那就测不到量谱这条了）。
    private sealed class MappingSource(JobId job, IMemApiJobGauge gauges) : ICombatFrameSnapshotSource
    {
        public long MonotonicTimeMs => 100;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);
        public PlayerSnapshot? ReadPlayer() => new(1, null, null, Vector3.Zero, 0, 100, 100, null, null);
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return true; }
        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss) { loss = new(EventLossKind.Complete, null); return 0; }
        public bool TryReadGauge(out JobGaugePayload value) => JobGaugeMapping.TryBuild(job, gauges, out value);
    }
}
