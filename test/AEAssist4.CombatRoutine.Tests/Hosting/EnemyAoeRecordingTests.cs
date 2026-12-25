using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.OnlineData;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 覆盖未知全队伤害的记录、去重、持久化，以及不完整结算的排除。
public sealed class EnemyAoeRecordingTests
{
    [Fact]
    public async Task FullPartyDamageFromACorrelatedCastIsPersistedOnce()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "RecordedAoeActions.json");
        var effects = new ActionEffects();
        var settings = new Configuration { RecordEnemyAoes = true };

        using (var recorder = new EnemyAoeRecorder(effects, settings, static () => null, path))
        {
            await recorder.Start();
            recorder.UpdateSetting();
            recorder.Observe(Frame(100, 400));
            Assert.True(effects.CaptureActive);
            effects.Enqueue(400, 200, [1, 2, 3, 4]);
            effects.Enqueue(400, 200, [1, 2, 3, 4]);
            recorder.Observe(Frame(300));
            Assert.Equal(400u, Assert.Single(recorder.Recorded));
            settings.RecordEnemyAoes = false;
            recorder.UpdateSetting();
            Assert.False(effects.CaptureActive);
            await recorder.DisposeAsync();
        }

        using var restored = new EnemyAoeRecorder(effects, settings, static () => null, path);
        await restored.Start();
        Assert.Equal(400u, Assert.Single(restored.Recorded));
    }

    [Theory]
    [InlineData(400, 100, 20, true, 1, 3)] // 未伤到第四名队员。
    [InlineData(401, 100, 20, true, 1, 4)] // 未匹配读条动作。
    [InlineData(400, 100, 21, true, 1, 4)] // 未匹配施法者。
    [InlineData(400, 100, 20, false, 1, 4)] // 友方读条。
    [InlineData(400, 1_301, 20, true, 1, 4)] // 超出读条证据时限。
    [InlineData(400, 100, 20, true, 2, 4)] // 已切换副本。
    [InlineData(402, 100, 20, true, 1, 4)] // 已在在线名单中。
    public async Task UnqualifiedEffectsDoNotCreateEntries(uint action, long receivedAt, ulong source, bool hostile, uint territory, int partyHits)
    {
        using var directory = new TemporaryDirectory();
        var effects = new ActionEffects();
        var settings = new Configuration { RecordEnemyAoes = true };
        using var recorder = new EnemyAoeRecorder(effects, settings, static () => new HashSet<uint> { 402 },
            Path.Combine(directory.Path, "RecordedAoeActions.json"));
        await recorder.Start();
        recorder.UpdateSetting();
        recorder.Observe(Frame(90, action == 402 ? action : 400, hostile));
        ulong[] damaged = partyHits == 4 ? [1, 2, 3, 4] : [1, 2, 3, 99];
        effects.Enqueue(action, receivedAt, damaged, source);

        recorder.Observe(Frame(receivedAt + 10, territory: territory));

        Assert.Empty(recorder.Recorded);
    }

    [Theory]
    [InlineData(500u, 99ul)] // 在死刑名单中，即使误伤全队也不收录为团伤 AoE。
    [InlineData(501u, 2ul)] // 读条明确以坦克队员为目标的死刑 AoE，不收录为团伤 AoE。
    public async Task TankBusterListedOrTankTargetedCastsAreNotRecordedAsAoe(uint actionId, ulong castTarget)
    {
        using var directory = new TemporaryDirectory();
        var effects = new ActionEffects();
        var settings = new Configuration { RecordEnemyAoes = true };
        using var recorder = new EnemyAoeRecorder(
            effects,
            settings,
            static () => null,
            Path.Combine(directory.Path, "RecordedAoeActions.json"),
            static () => new HashSet<uint> { 500u });
        await recorder.Start();
        recorder.UpdateSetting();

        var frame = Frame(90, actionId) with
        {
            Party = new[]
            {
                default(PartyMemberSnapshot) with { ObjectId = 1, Role = JobRole.RangedDps, IsDead = false },
                default(PartyMemberSnapshot) with { ObjectId = 2, Role = JobRole.Tank, IsDead = false },
                default(PartyMemberSnapshot) with { ObjectId = 3, Role = JobRole.Healer, IsDead = false },
                default(PartyMemberSnapshot) with { ObjectId = 4, Role = JobRole.MeleeDps, IsDead = false }
            },
            Entities = new[]
            {
                default(EntitySnapshot) with
                {
                    ObjectId = 20, IsHostile = true, IsCasting = true, CastActionId = actionId, CastTargetObjectId = castTarget
                }
            }
        };
        recorder.Observe(frame);
        effects.Enqueue(actionId, 110, [1, 2, 3, 4], caster: 20);
        recorder.Observe(frame with
        {
            Header = new(120, 1, 1),
            Entities = new[] { default(EntitySnapshot) with { ObjectId = 20, IsHostile = true, IsCasting = false } }
        });

        Assert.Empty(recorder.Recorded);
    }

    private static CombatFrame Frame(long now, uint? casting = null, bool hostile = true, uint territory = 1) => default(CombatFrame) with
    {
        Header = new(now, territory, 1),
        Player = default(PlayerSnapshot) with { ObjectId = 1 },
        Encounter = default(EncounterSnapshot) with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress },
        Party = Enumerable.Range(1, 4).Select(id => default(PartyMemberSnapshot) with { ObjectId = (ulong)id }).ToArray(),
        Entities = new[] { default(EntitySnapshot) with { ObjectId = 20, IsHostile = hostile, IsCasting = casting.HasValue, CastActionId = casting } }
    };

    // 队列只有纯值，用录制器本身校验读条关联与落盘行为。
    private sealed class ActionEffects : IMemApiEnemyActionEffects
    {
        private readonly Queue<EnemyActionEffect> _effects = new();
        public bool CaptureActive { get; set; }
        public string? Start() => null;
        public void Stop() { CaptureActive = false; _effects.Clear(); }
        public bool TryRead(out EnemyActionEffect effect) => _effects.TryDequeue(out effect);
        public void Enqueue(uint action, long at, ulong[] targets, ulong caster = 20) => _effects.Enqueue(new(caster, action, at, targets));
        public string? StartDamageSampling() => null;
        public void StopDamageSampling() => DamageSamplingActive = false;
        public bool DamageSamplingActive { get; set; }
        public bool TryReadDamage(out EnemyActionDamage damage)
        {
            damage = default;
            return false;
        }
    }
}
