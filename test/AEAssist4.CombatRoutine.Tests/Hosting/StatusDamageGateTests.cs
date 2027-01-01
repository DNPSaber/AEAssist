using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 状态说明驱动的通用伤害限制：不绑定副本，按状态表文本解析目标状态要求与玩家状态限制。
public sealed class StatusDamageGateTests
{
    private const ulong PlayerId = 1;

    private static readonly StatusTextInfo[] ChineseTexts =
    [
        new(4192, "应战α", "与敌人展开了战斗", 214255),
        new(4193, "求战α", "与敌人展开了战斗，未被赋予应战α状态的对象无法对自身造成伤害", 214252),
        new(4194, "应战β", "与敌人展开了战斗", 214256),
        new(4195, "求战β", "与敌人展开了战斗，未被赋予应战β状态的对象无法对自身造成伤害", 214253),
        new(4196, "应战γ", "与敌人展开了战斗", 214257),
        new(4197, "求战γ", "与敌人展开了战斗，未被赋予应战γ状态的对象无法对自身造成伤害", 214254),
        new(5400, "求战α", "与敌人展开了战斗，未被赋予应战α状态的对象无法对自身造成伤害", 214252),
        new(5401, "求战β", "与敌人展开了战斗，未被赋予应战β状态的对象无法对自身造成伤害", 214253),
        new(5357, "强制死斗", "被强制参与死斗，只能对死斗目标造成伤害", 214399),
        new(5365, "死斗", "强制目标与自己死斗，未被赋予强制死斗状态的对象无法对自身造成伤害", 214400),
        new(2631, "强制死斗", "被强制死斗的状态，任何复活方式均无效", 215366),
        new(2235, "风神的诅咒", "受到风神的诅咒，由命运决定了战斗对象\n无法对迦楼罗之外的敌人造成伤害", 214401),
        new(2236, "火神的诅咒", "受到火神的诅咒，由命运决定了战斗对象\n无法对伊弗利特之外的敌人造成伤害", 214402),
        new(2210, "愤怒", "被愤怒的情绪影响，对愤怒的化身攻击无效", 214403),
        new(2211, "悲叹", "被悲叹的情绪影响，对悲叹的化身攻击无效", 214404),
        new(2208, "愤怒的化身", "愤怒不已，愤怒状态的玩家无法造成伤害", 214405),
        new(2209, "悲叹的化身", "悲叹不已，悲叹状态的玩家无法造成伤害", 214406),
        new(1660, "防护程序M", "防护程序M启动，对欧米茄M的攻击无效", 214407),
    ];

    private static readonly Dictionary<uint, string> ChineseBnpcNames = new()
    {
        [1644] = "迦楼罗",
        [1185] = "伊弗利特",
        [7633] = "欧米茄M",
        [9500] = "愤怒的化身",
        [9501] = "普通敌人",
    };

    [Fact]
    public void ParsesColorRequirementsAndBlocksMismatchedVillains()
    {
        var rules = Rules();
        var alpha = Hostile(10, 9501, 2);
        var beta = Hostile(11, 9501, 4);
        var gamma = Hostile(12, 9501, 6);

        // 应战β：只留下带同色求战β的首领。
        var blocked = Blocked(rules, BuildFrame([alpha, beta, gamma],
        [
            Status(PlayerId, 4194), Status(10, 4193), Status(11, 4195), Status(12, 4197),
        ]));
        Assert.Contains(10UL, blocked);
        Assert.DoesNotContain(11UL, blocked);
        Assert.Contains(12UL, blocked);

        // 妖星乱舞绝境战的求战α/β（5400/5401）与应战α/β共用配对，不依赖副本。
        var epic = Hostile(20, 9501, 2);
        var fated = Hostile(21, 9501, 4);
        blocked = Blocked(rules, BuildFrame([epic, fated],
        [
            Status(PlayerId, 4194), Status(20, 5400), Status(21, 5401),
        ]));
        Assert.Contains(20UL, blocked);
        Assert.DoesNotContain(21UL, blocked);

        // 没有应战状态时，带求战状态的目标全部无法造成伤害。
        blocked = Blocked(rules, BuildFrame([alpha, beta], [Status(10, 4193), Status(11, 4195)]));
        Assert.Contains(10UL, blocked);
        Assert.Contains(11UL, blocked);
    }

    [Fact]
    public void ForcedDuelRequirementDoesNotAcceptSameNamedUnrelatedStatus()
    {
        var rules = Rules();
        var add = Hostile(10, 9501, 2);

        // 2631 与恩欧讨伐战的「强制死斗」同名，但不是同一状态，不能解除「死斗」的伤害限制。
        Assert.Contains(10UL, Blocked(rules, BuildFrame([add], [Status(PlayerId, 2631), Status(10, 5365)])));
        Assert.Empty(Blocked(rules, BuildFrame([add], [Status(PlayerId, 5357), Status(10, 5365)])));
    }

    [Fact]
    public void ParallelContiguousDuelStatusBlocksPairOneToOneAndMarksMatchedTargetPreferred()
    {
        var texts = new List<StatusTextInfo>();
        for (uint i = 0; i < 8; i++)
        {
            texts.Add(new StatusTextInfo(5357 + i, "强制死斗", "被强制参与死斗，只能对死斗目标造成伤害", 214399));
            texts.Add(new StatusTextInfo(5365 + i, "死斗", "强制目标与自己死斗，未被赋予强制死斗状态的对象无法对自身造成伤害", 214400));
        }
        // 无关同名状态 2631（图标相距 > 8）不得混入连续块。
        texts.Add(new StatusTextInfo(2631, "强制死斗", "被强制死斗的状态，任何复活方式均无效", 215366));
        texts.Add(new StatusTextInfo(2210, "愤怒", "被愤怒的情绪影响，对愤怒的化身攻击无效", 214403));
        texts.Add(new StatusTextInfo(2208, "愤怒的化身", "愤怒不已，愤怒状态的玩家无法造成伤害", 214405));

        var rules = StatusDamageRuleSet.Parse(texts, id => ChineseBnpcNames.GetValueOrDefault(id));
        var entities = new List<EntitySnapshot>(9)
        {
            Hostile(19911, 9501, 9.2f),
        };
        var statuses = new List<StatusSnapshot>(9)
        {
            Status(PlayerId, 5364),
        };
        for (uint i = 0; i < 8; i++)
        {
            var addId = 100UL + i;
            entities.Add(Hostile(addId, 9501, 3.0f + i * 0.1f));
            statuses.Add(Status(addId, 5365 + i));
        }

        var blocked = new HashSet<ulong>();
        var preferred = new HashSet<ulong>();
        rules.CollectTargetGates(BuildFrame(entities.ToArray(), statuses.ToArray()), blocked, preferred);

        // 5364 仅与 5372（addId=107）配对：屏蔽其他 7 只决斗小怪，不误封无决斗状态的 19911，并标记 107 为 preferred。
        for (uint i = 0; i < 7; i++)
            Assert.Contains(100UL + i, blocked);
        Assert.DoesNotContain(107UL, blocked);
        Assert.DoesNotContain(19911UL, blocked);
        Assert.Contains(107UL, preferred);
        Assert.DoesNotContain(19911UL, preferred);
        for (uint i = 0; i < 7; i++)
            Assert.DoesNotContain(100UL + i, preferred);

        // 无关同名状态 2631 不得解除任何死斗限制。
        statuses[0] = Status(PlayerId, 2631);
        blocked.Clear();
        preferred.Clear();
        rules.CollectTargetGates(BuildFrame(entities.ToArray(), statuses.ToArray()), blocked, preferred);
        for (uint i = 0; i < 8; i++)
            Assert.Contains(100UL + i, blocked);
        Assert.Empty(preferred);

        // 若匹配到的 107 同时触发另一条禁止规则（如愤怒/愤怒的化身），应从 preferred 中移除。
        statuses[0] = Status(PlayerId, 5364);
        statuses.Add(Status(PlayerId, 2210));
        statuses.Add(Status(107UL, 2208));
        blocked.Clear();
        preferred.Clear();
        rules.CollectTargetGates(BuildFrame(entities.ToArray(), statuses.ToArray()), blocked, preferred);
        Assert.Contains(107UL, blocked);
        Assert.DoesNotContain(107UL, preferred);
    }

    [Fact]
    public void ParallelContiguousEnglishDuelStatusBlocksPairOneToOne()
    {
        var texts = new List<StatusTextInfo>();
        for (uint i = 0; i < 8; i++)
        {
            texts.Add(new StatusTextInfo(5357 + i, "Forced Duel", "Forced into a duel.", 214399));
            texts.Add(new StatusTextInfo(5365 + i, "Duel", "Damage from those who have not been dubbed Forced Duel is nullified.", 214400));
        }

        var rules = StatusDamageRuleSet.Parse(texts, static _ => null);
        var blocked = new HashSet<ulong>();
        var preferred = new HashSet<ulong>();
        rules.CollectTargetGates(
            BuildFrame([Hostile(10, 1, 2), Hostile(11, 1, 4)], [Status(PlayerId, 5364), Status(10, 5365), Status(11, 5372)]),
            blocked,
            preferred);

        Assert.Contains(10UL, blocked);
        Assert.DoesNotContain(11UL, blocked);
        Assert.Contains(11UL, preferred);
        Assert.DoesNotContain(10UL, preferred);
    }

    [Fact]
    public void TargetStatusBlocksPlayersHoldingTheNamedStatus()
    {
        var rules = Rules();
        var avatar = Hostile(10, 9500, 2);

        Assert.Contains(10UL, Blocked(rules, BuildFrame([avatar], [Status(PlayerId, 2210), Status(10, 2208)])));
        Assert.Empty(Blocked(rules, BuildFrame([avatar], [Status(10, 2208)])));
    }

    [Fact]
    public void PlayerSideRestrictionsLimitAllowedAndBlockedTargetNames()
    {
        var rules = Rules();
        var garuda = Hostile(10, 1644, 2);
        var ifrit = Hostile(11, 1185, 4);
        var other = Hostile(12, 9501, 6);

        // 风神的诅咒：只能伤害迦楼罗。
        var blocked = Blocked(rules, BuildFrame([garuda, ifrit, other], [Status(PlayerId, 2235)]));
        Assert.DoesNotContain(10UL, blocked);
        Assert.Contains(11UL, blocked);
        Assert.Contains(12UL, blocked);

        // 火神的诅咒：只能伤害伊弗利特。
        blocked = Blocked(rules, BuildFrame([garuda, ifrit, other], [Status(PlayerId, 2236)]));
        Assert.Contains(10UL, blocked);
        Assert.DoesNotContain(11UL, blocked);
        Assert.Contains(12UL, blocked);

        // 愤怒：按目标名或目标状态名都能识别「愤怒的化身」。
        var namedAvatar = Hostile(20, 9500, 2);
        var statusAvatar = Hostile(21, 9501, 4);
        blocked = Blocked(rules, BuildFrame([namedAvatar, statusAvatar, ifrit],
        [
            Status(PlayerId, 2210), Status(21, 2208),
        ]));
        Assert.Contains(20UL, blocked);
        Assert.Contains(21UL, blocked);
        Assert.DoesNotContain(11UL, blocked);

        // 防护程序M：对欧米茄M的攻击无效。
        var omegaM = Hostile(30, 7633, 2);
        blocked = Blocked(rules, BuildFrame([omegaM, ifrit], [Status(PlayerId, 1660)]));
        Assert.Contains(30UL, blocked);
        Assert.DoesNotContain(11UL, blocked);
    }

    [Fact]
    public void ParsesEnglishDescriptionsWithTheSameSemantics()
    {
        StatusTextInfo[] texts =
        [
            new(4192, "Epic Hero", "Dueling in a decisive battle.", 214255),
            new(4193, "Epic Villain", "Dueling in a decisive battle. Damage from those who have not been dubbed Epic Hero is nullified.", 214252),
            new(4194, "Fated Hero", "Dueling in a decisive battle.", 214256),
            new(4195, "Fated Villain", "Dueling in a decisive battle. Damage from those who have not been dubbed Fated Hero is nullified.", 214253),
            new(2208, "Blind to Rage", "So consumed by inner rage that the feelings of others pale by comparison. Attacks of players under a Pall of Rage are ineffective.", 214405),
            new(2210, "Pall of Rage", "Afflicted with an unaccountable feeling of anger. Attacks are ineffective against targets Blind to Rage.", 214403),
            new(2235, "Hated of the Vortex", "The accursed taunt of the winds spurs you to fight only Garuda. Damage against all other targets is nullified.", 214401),
            new(1660, "Packet Filter M", "Firewall is preventing the dealing of damage to Omega-M.", 214407),
        ];
        Dictionary<uint, string> names = new() { [1] = "Garuda", [2] = "Ifrit", [3] = "Omega-M" };
        var rules = StatusDamageRuleSet.Parse(texts, id => names.GetValueOrDefault(id));

        var garuda = Hostile(10, 1, 2);
        var ifrit = Hostile(11, 2, 4);
        var blocked = Blocked(rules, BuildFrame([garuda, ifrit],
        [
            Status(PlayerId, 4192), Status(10, 4193), Status(11, 4195),
        ]));
        Assert.DoesNotContain(10UL, blocked);
        Assert.Contains(11UL, blocked);

        blocked = Blocked(rules, BuildFrame([garuda, ifrit], [Status(PlayerId, 2235)]));
        Assert.DoesNotContain(10UL, blocked);
        Assert.Contains(11UL, blocked);

        var blind = Hostile(20, 1, 2);
        blocked = Blocked(rules, BuildFrame([blind], [Status(PlayerId, 2210), Status(20, 2208)]));
        Assert.Contains(20UL, blocked);

        var omega = Hostile(30, 3, 2);
        blocked = Blocked(rules, BuildFrame([omega], [Status(PlayerId, 1660)]));
        Assert.Contains(30UL, blocked);
    }

    [Fact]
    public void SelectorUsesStatusGateWithoutDutyRulesAndSwitchesWhenTheMarkChanges()
    {
        var gate = new StatusDamageGate(CreateData(ChineseTexts, ChineseBnpcNames));
        var world = GateWorld();
        world.SetStatuses([Status(PlayerId, 4194), Status(10, 4193), Status(11, 4195), Status(12, 4197)]);

        var selector = new TargetSelectorService(EnabledConfiguration(), AcceptingTargets, [], statusDamageGate: gate);
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        ulong picked = 0;
        var switched = false;
        Assert.True(publisher.TryPublish(frame => switched = selector.TrySelectTarget(frame, out picked)));
        Assert.True(switched);
        Assert.Equal(11UL, picked);

        // 应战换成 α：切到带求战α的首领（10），排除 11 与 12。
        world.SetStatuses([Status(PlayerId, 4192), Status(10, 4193), Status(11, 4195), Status(12, 4197)]);
        world.Advance(300);
        Assert.True(publisher.TryPublish(frame => switched = selector.TrySelectTarget(frame, out picked)));
        Assert.True(switched);
        Assert.Equal(10UL, picked);
    }

    [Fact]
    public void TerritoriesWithDedicatedDutyRules_KeepStatusGateUnlessEntityIsBypassed()
    {
        var gate = new StatusDamageGate(CreateData(ChineseTexts, ChineseBnpcNames));
        var world = GateWorld();
        world.SetStatuses([Status(PlayerId, 4194), Status(10, 4193), Status(11, 4195), Status(12, 4197)]);

        // 无逐实体豁免时，通用 StatusDamageGate 依然生效：选中满足要求的 11，排除 10 与 12。
        var selector = new TargetSelectorService(EnabledConfiguration(), AcceptingTargets, [new NeutralRule(999)], statusDamageGate: gate);
        ulong picked = 0;
        var switched = false;
        Assert.True(new CombatFramePublisher(world, new TargetMemory()).TryPublish(
            frame => switched = selector.TrySelectTarget(frame, out picked)));
        Assert.True(switched);
        Assert.Equal(11UL, picked);

        // 显式逐实体豁免 10 时（将 11 与 12 均挂阻断状态 4197）：仅 10 跳过 StatusDamageGate 被选中，11/12 仍被阻断。
        world.SetStatuses([Status(PlayerId, 4194), Status(10, 4193), Status(11, 4197), Status(12, 4197)]);
        world.Advance(300);
        var bypassSelector = new TargetSelectorService(EnabledConfiguration(), AcceptingTargets, [new NeutralRule(999, bypassEntityId: 10UL)], statusDamageGate: gate);
        ulong bypassedPicked = 0;
        var bypassSwitched = false;
        Assert.True(new CombatFramePublisher(world, new TargetMemory()).TryPublish(
            frame => bypassSwitched = bypassSelector.TrySelectTarget(frame, out bypassedPicked)));
        Assert.True(bypassSwitched);
        Assert.Equal(10UL, bypassedPicked);

        // 无豁免时，10、11、12 均被阻断，不会选中任何目标。
        var strictSelector = new TargetSelectorService(EnabledConfiguration(), AcceptingTargets, [new NeutralRule(999)], statusDamageGate: gate);
        ulong strictPicked = 0;
        var strictSelected = false;
        Assert.True(new CombatFramePublisher(world, new TargetMemory()).TryPublish(
            frame => strictSelected = strictSelector.TrySelectTarget(frame, out strictPicked)));
        Assert.False(strictSelected);
        Assert.Equal(0UL, strictPicked);
    }

    [Fact]
    public void MissingStatusTextsLeaveAllTargetsEligible()
    {
        var gate = new StatusDamageGate(CreateData([], ChineseBnpcNames));
        var blocked = new HashSet<ulong>();
        gate.CollectBlockedTargets(BuildFrame([Hostile(10, 9501, 2)], [Status(PlayerId, 4194), Status(10, 4193)]), blocked);

        Assert.Empty(blocked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MesoTerminalSwitchesToAssignedHellmakerWhenHeadsmanHasStatusMatchedBoost(bool keepCurrentTarget)
    {
        StatusTextInfo[] mesoTexts =
        [
            new(4542, "罪犯被捕α", "被处刑人擒获，只能对特定目标造成伤害", 214255),
            new(4543, "罪犯被捕β", "被处刑人擒获，只能对特定目标造成伤害", 214255),
            new(4544, "罪犯被捕γ", "被处刑人擒获，只能对特定目标造成伤害", 214255),
            new(4545, "罪犯被捕δ", "被处刑人擒获，只能对特定目标造成伤害", 214255),
            new(4546, "捉拿罪犯α", "捉拿了罪犯，未被赋予罪犯被捕α状态的对象无法对自身造成伤害", 214252),
            new(4547, "捉拿罪犯β", "捉拿了罪犯，未被赋予罪犯被捕β状态的对象无法对自身造成伤害", 214252),
            new(4548, "捉拿罪犯γ", "捉拿了罪犯，未被赋予罪犯被捕γ状态的对象无法对自身造成伤害", 214252),
            new(4549, "捉拿罪犯δ", "捉拿了罪犯，未被赋予罪犯被捕δ状态的对象无法对自身造成伤害", 214252),
            new(4550, "破狱", "击败了擒获自己的处刑人，可以对所有处刑人造成伤害", 214293),
        ];

        var gate = new StatusDamageGate(CreateData(mesoTexts, []));
        var world = new SimulatedCombatWorld();
        world.SetHeader(1292, 1);
        world.SetPlayer(SimulatedPlayer.Default);
        world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = true,
            IsPvp = false,
            ContentId = 1028,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true,
        });

        var bossAlpha = new SimEntity(EnemyTargetRankerTests.Enemy(11, 10) with { DataId = 18576 }, "Headsman Alpha");
        var bossBeta = new SimEntity(EnemyTargetRankerTests.Enemy(12, 24) with { DataId = 18577 }, "Headsman Beta");
        var bossGamma = new SimEntity(EnemyTargetRankerTests.Enemy(13, 25) with { DataId = 18578 }, "Headsman Gamma");
        var bossDelta = new SimEntity(EnemyTargetRankerTests.Enemy(14, 26) with { DataId = 18579 }, "Headsman Delta");
        var ownHellmaker = new SimEntity(EnemyTargetRankerTests.Enemy(21, 18) with
        {
            DataId = 18642,
            Category = CombatEntityCategory.Friendly,
            IsHostile = false,
            InCombat = false,
        }, "Own Hellmaker") { ObjectKind = SimObjectKind.BattleNpc };
        var otherHellmaker = new SimEntity(EnemyTargetRankerTests.Enemy(22, 28) with
        {
            DataId = 18642,
            Category = CombatEntityCategory.Friendly,
            IsHostile = false,
            InCombat = false,
        }, "Other Hellmaker") { ObjectKind = SimObjectKind.BattleNpc };

        var playerId = world.Player.ObjectId;
        StatusSnapshot[] captorStatuses =
        [
            Status(11, 4546), Status(12, 4547), Status(13, 4548), Status(14, 4549),
        ];

        var targets = DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                SetWorldTarget(world, (ulong)args![0]!),
            nameof(IMemApiTarget.TryClearTarget) => ClearWorldTarget(world),
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var config = new Configuration
        {
            TargetSelector = new TargetSelectorSettings { Enabled = true, KeepCurrentTarget = keepCurrentTarget }
        };
        var selector = new TargetSelectorService(
            config,
            targets,
            [BuiltInDutyTargetRuleCatalog.CreateMesoTerminal()],
            statusDamageGate: gate);
        var publisher = new CombatFramePublisher(world, new TargetMemory());

        // 阶段 1：玩家带罪犯被捕α（4542），对应处刑人 11 进入 preferredTargets（+200），其余 3 名被屏蔽。
        world.SetEntities([bossAlpha, bossBeta, bossGamma, bossDelta]);
        world.SetEnemyList([11, 12, 13, 14]);
        world.SetStatuses([.. captorStatuses, Status(playerId, 4542)]);
        world.SetCurrentTarget(null);
        Assert.True(publisher.TryPublish(frame => selector.TrySelectTarget(frame, out _)));
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        // 阶段 2：本牢房 12m 内刷出中立且不在仇恨列表的焦热刑具 21，另有远端刑具 22。
        // 即使处刑人 11 享有 StatusMatchedPriorityBoost（+200），显式副本规则提权的焦热刑具 21（+1）仍须胜出。
        world.SetEntities([bossAlpha, bossBeta, bossGamma, bossDelta, ownHellmaker, otherHellmaker]);
        world.Advance(160);
        Assert.True(publisher.TryPublish(frame => selector.TrySelectTarget(frame, out _)));
        Assert.Equal(21UL, world.CurrentTargetObjectId);

        // 阶段 3：击破焦热刑具 21 后切回本牢房处刑人 11（KeepCurrentTarget 模式下模拟目标死亡后客户端清空当前目标）。
        world.SetEntities([
            bossAlpha, bossBeta, bossGamma, bossDelta,
            ownHellmaker with { Snapshot = ownHellmaker.Snapshot with { CurrentHp = 0, IsDead = true } },
            otherHellmaker,
        ]);
        if (keepCurrentTarget)
            world.SetCurrentTarget(null);
        world.Advance(160);
        Assert.True(publisher.TryPublish(frame => selector.TrySelectTarget(frame, out _)));
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        // 阶段 4：击破本牢房处刑人并获得破狱（4550）后，切到其他仍存活的处刑人，不切其他牢房刑具。
        if (!keepCurrentTarget)
        {
            world.SetEntities([
                bossAlpha with { Snapshot = bossAlpha.Snapshot with { CurrentHp = 0, IsDead = true } },
                bossBeta, bossGamma, bossDelta,
                otherHellmaker,
            ]);
            world.SetEnemyList([12, 13, 14]);
            world.SetStatuses([Status(12, 4547), Status(13, 4548), Status(14, 4549), Status(playerId, 4550)]);
            world.Advance(160);
            Assert.True(publisher.TryPublish(frame => selector.TrySelectTarget(frame, out _)));
            Assert.Equal(12UL, world.CurrentTargetObjectId);
        }

        static bool SetWorldTarget(SimulatedCombatWorld w, ulong id)
        {
            w.SetCurrentTarget(id);
            return true;
        }

        static bool ClearWorldTarget(SimulatedCombatWorld w)
        {
            w.SetCurrentTarget(null);
            return true;
        }
    }

    private static StatusDamageRuleSet Rules() =>
        StatusDamageRuleSet.Parse(ChineseTexts, id => ChineseBnpcNames.GetValueOrDefault(id));

    private static IMemApiData CreateData(StatusTextInfo[] texts, Dictionary<uint, string> names) =>
        DispatchProxyStub.Create<IMemApiData>((method, args) => method.Name switch
        {
            nameof(IMemApiData.GetStatusTexts) => texts,
            nameof(IMemApiData.GetBnpcName) => names.GetValueOrDefault((uint)args![0]!),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private static readonly IMemApiTarget AcceptingTargets = DispatchProxyStub.Create<IMemApiTarget>((method, _) => method.Name switch
    {
        nameof(IMemApiTarget.TrySetHostileTarget) => true,
        nameof(IMemApiTarget.TrySetMechanicTarget) => true,
        nameof(IMemApiTarget.TryClearTarget) => true,
        nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
        _ => DispatchProxyStub.Default(method.ReturnType),
    });

    private static Configuration EnabledConfiguration() =>
        new() { TargetSelector = new TargetSelectorSettings { Enabled = true } };

    private static SimulatedCombatWorld GateWorld()
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(999, 1);
        world.SetPlayer(SimulatedPlayer.Default);
        world.SetCurrentTarget(null);
        world.SetEncounter(default(EncounterSnapshot) with { InCombat = true, IsPvp = false, ContentId = 9999 });
        world.SetEntities([
            new SimEntity(EnemyTargetRankerTests.Enemy(10, 2) with { BattleNpcNameId = 9501 }, "alpha"),
            new SimEntity(EnemyTargetRankerTests.Enemy(11, 4) with { BattleNpcNameId = 9501 }, "beta"),
            new SimEntity(EnemyTargetRankerTests.Enemy(12, 6) with { BattleNpcNameId = 9501 }, "gamma"),
        ]);
        world.SetEnemyList([10, 11, 12]);
        return world;
    }

    private static HashSet<ulong> Blocked(StatusDamageRuleSet rules, CombatFrame frame)
    {
        var blocked = new HashSet<ulong>();
        rules.CollectBlockedTargets(frame, blocked);
        return blocked;
    }

    private static StatusSnapshot Status(ulong targetId, uint statusId) => new(targetId, statusId, null, null, null);

    private static CombatFrame BuildFrame(EntitySnapshot[] entities, StatusSnapshot[] statuses) =>
        default(CombatFrame) with
        {
            Header = new CombatFrameHeader(1_000, 999, 1),
            Player = new PlayerSnapshot(
                1, JobId.Bard, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: 10)
            {
                HitboxRadiusYalms = 0.5f,
            },
            CurrentTarget = new CurrentTargetSnapshot(10),
            Encounter = new EncounterSnapshot(true, 5_000, null, 999, 9999, DutyState.InProgress, 1, false, false, false, null),
            EnemyList = new EnemyListSnapshot(Availability.Unavailable, default),
            Entities = entities,
            Statuses = statuses,
        };

    private static EntitySnapshot Hostile(ulong objectId, uint nameId, float distance) =>
        new(
            objectId, 1, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 0.5f, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            100_000, 100_000, 0, 0, null)
        {
            BattleNpcNameId = nameId,
        };

    // 专属副本规则的替身：对本图所有目标都返回中立 0，可选仅豁免单个实体。
    private sealed class NeutralRule(uint territoryId, ulong bypassEntityId = 0UL) : IDutyTargetRule
    {
        public IReadOnlyCollection<uint> TerritoryIds { get; } = [territoryId];
        public int? GetPriority(in CombatFrame frame, in EntitySnapshot candidate) => 0;
        public bool BypassStatusDamageGate(in CombatFrame frame, in EntitySnapshot candidate) =>
            bypassEntityId != 0UL && candidate.ObjectId == bypassEntityId;
    }
}
