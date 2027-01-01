using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.TargetSelector;

/// <summary>
/// 友方硬目标下后台自动对敌选敌回归测试（Issue #344）：
/// 验证保持队友/友方/自身硬目标不被覆盖、连续帧与切换队友不中断攻击、
/// 敌方切友方无缝延续、死亡/无目标/KeepCurrentTarget、机制优先目标与 AoE 建议、
/// 以及动作目标解析与自定义热键仍保留真实硬目标语义。
/// </summary>
public sealed class AllyHardTargetAttackTests
{
    private const uint DutyTerritoryId = 1234;
    private const ulong PlayerId = 100;
    private const ulong TankId = 200;
    private const ulong DpsAllyId = 201;
    private const ulong FriendlyNpcId = 202;
    private const ulong EnemyAId = 300;
    private const ulong EnemyBId = 301;
    private const ulong BossId = 302;
    private const uint EnemyDataId = 9001;
    private const uint BossDataId = 9002;

    [Fact]
    public void DisabledSetting_TargetingAlly_DoesNotSelectEnemy()
    {
        var calls = new List<ulong>();
        var selector = new TargetSelectorService(
            Config(attackWhileTargetingAlly: false),
            RecordingTargets(calls),
            dutyRules: []);

        var frame = BuildFrame(1_000, currentTargetId: TankId,
            [PartyMember(TankId), Hostile(EnemyAId, EnemyDataId, new Vector3(5f, 0f, 0f))],
            enemyIds: [EnemyAId]);

        Assert.False(selector.TrySelectTarget(in frame, out var selected));
        Assert.Equal(0UL, selected);
        Assert.False(selector.LastSelectionIsVirtualTarget);
        Assert.Empty(calls);
    }

    [Fact]
    public void EnabledSetting_TargetingAllyOrFriendlyOrSelf_ReturnsVirtualEnemyWithoutTouchingHardTarget()
    {
        var calls = new List<ulong>();
        var selector = new TargetSelectorService(
            Config(attackWhileTargetingAlly: true),
            RecordingTargets(calls),
            dutyRules: []);

        var enemyA = Hostile(EnemyAId, EnemyDataId, new Vector3(5f, 0f, 0f));
        var enemyB = Hostile(EnemyBId, EnemyDataId, new Vector3(12f, 0f, 0f));
        var entities = new[] { PartyMember(TankId), PartyMember(DpsAllyId), FriendlyNpc(FriendlyNpcId), enemyA, enemyB };

        // 1) 硬目标为小队坦克：后台选中最近敌人 EnemyA，不调用硬目标写入 API。
        var frame1 = BuildFrame(1_000, currentTargetId: TankId, entities, enemyIds: [EnemyAId, EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame1, out var selected1));
        Assert.Equal(EnemyAId, selected1);
        Assert.True(selector.LastSelectionIsVirtualTarget);
        Assert.Empty(calls);

        // 2) 节流窗口内的连续帧（1_016 ms）：仍持续返回虚拟攻击目标 EnemyA，使 ACR 每帧都能出手。
        var frame2 = BuildFrame(1_016, currentTargetId: TankId, entities, enemyIds: [EnemyAId, EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame2, out var selected2));
        Assert.Equal(EnemyAId, selected2);
        Assert.True(selector.LastSelectionIsVirtualTarget);
        Assert.Empty(calls);

        // 3) 手柄切换硬目标到另一队友 DpsAllyId：无缝维持虚拟目标 EnemyA，不中断也不改硬目标。
        var frame3 = BuildFrame(1_032, currentTargetId: DpsAllyId, entities, enemyIds: [EnemyAId, EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame3, out var selected3));
        Assert.Equal(EnemyAId, selected3);
        Assert.True(selector.LastSelectionIsVirtualTarget);
        Assert.Empty(calls);

        // 4) 硬目标切到非小队友方 NPC 或自身，仍持续返回虚拟目标。
        var frame4 = BuildFrame(1_048, currentTargetId: FriendlyNpcId, entities, enemyIds: [EnemyAId, EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame4, out var selected4));
        Assert.Equal(EnemyAId, selected4);
        Assert.True(selector.LastSelectionIsVirtualTarget);

        var frame5 = BuildFrame(1_064, currentTargetId: PlayerId, entities, enemyIds: [EnemyAId, EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame5, out var selected5));
        Assert.Equal(EnemyAId, selected5);
        Assert.True(selector.LastSelectionIsVirtualTarget);
        Assert.Empty(calls);
    }

    [Fact]
    public void SwitchingFromEnemyToAlly_SeedsPreviousEnemy_AndSwitchingBackToEnemyResumesHardTarget()
    {
        var calls = new List<ulong>();
        var selector = new TargetSelectorService(
            Config(attackWhileTargetingAlly: true),
            RecordingTargets(calls),
            dutyRules: []);

        var nearAdd = Hostile(EnemyAId, EnemyDataId, new Vector3(4f, 0f, 0f));
        var boss = Hostile(BossId, BossDataId, new Vector3(15f, 0f, 0f));
        var entities = new[] { PartyMember(TankId), nearAdd, boss };

        // 首帧进入作用域（无目标或初始选到近怪），随后玩家手动将硬目标切到较远的 Boss。
        var initial = BuildFrame(1_000, currentTargetId: null, entities, enemyIds: [EnemyAId, BossId]);
        Assert.True(selector.TrySelectTarget(in initial, out var initialSelected));
        Assert.Equal(EnemyAId, initialSelected);
        Assert.Single(calls);
        calls.Clear();

        var onBoss = BuildFrame(1_016, currentTargetId: BossId, entities, enemyIds: [EnemyAId, BossId]);
        Assert.False(selector.TrySelectTarget(in onBoss, out _));
        Assert.False(selector.LastSelectionIsVirtualTarget);

        // 切硬目标到坦克奶人：无缝延续原目标 Boss，而不是跳到更近的 nearAdd。
        var switchToTank = BuildFrame(1_032, currentTargetId: TankId, entities, enemyIds: [EnemyAId, BossId]);
        Assert.True(selector.TrySelectTarget(in switchToTank, out var virtualTarget));
        Assert.Equal(BossId, virtualTarget);
        Assert.True(selector.LastSelectionIsVirtualTarget);
        Assert.Empty(calls);

        // 奶完后硬目标切回 EnemyA：立刻退出虚拟模式，不抢回 Boss。
        var switchToAdd = BuildFrame(1_048, currentTargetId: EnemyAId, entities, enemyIds: [EnemyAId, BossId]);
        Assert.False(selector.TrySelectTarget(in switchToAdd, out _));
        Assert.False(selector.LastSelectionIsVirtualTarget);
        Assert.Empty(calls);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void HighEndPreservesTheObservedEnemyWhileHealing(bool focus, bool locked)
    {
        var calls = new List<ulong>();
        var selector = new TargetSelectorService(Config(true, locked), RecordingTargets(calls), dutyRules: []);
        if (focus)
            selector.SetTimelineSchedule(new TimelineSchedule(100_000, [], [],
            [
                new TimelineTarget("boss", BossDataId, TimelineTargetRole.Focus, 0, null, []),
                new TimelineTarget("add", EnemyDataId, TimelineTargetRole.Focus, 0, null, [])
            ], []));
        var nearAdd = Hostile(EnemyAId, EnemyDataId, new Vector3(4f, 0f, 0f));
        var boss = Hostile(BossId, BossDataId, new Vector3(15f, 0f, 0f));
        var entities = new[] { PartyMember(TankId), nearAdd, boss };

        CombatFrame Tick(long now, ulong hard)
        {
            var frame = BuildFrame(now, hard, entities, [EnemyAId, BossId]);
            return frame with { Encounter = frame.Encounter with { IsHighEndDuty = true } };
        }

        Assert.False(selector.TrySelectTarget(Tick(1_000, BossId), out _));
        Assert.True(selector.TrySelectTarget(Tick(1_201, TankId), out var attack));
        Assert.Equal(BossId, attack);
        Assert.True(selector.LastSelectionIsVirtualTarget);
        Assert.True(selector.TrySelectTarget(Tick(1_402, TankId), out attack));
        Assert.Equal(BossId, attack);
        Assert.Empty(calls);
    }

    [Theory]
    [InlineData("reused")]
    [InlineData("unlisted")]
    [InlineData("removed")]
    [InlineData("prepull")]
    [InlineData("invincible")]
    [InlineData("hp")]
    [InlineData("ignored")]
    [InlineData("friendly")]
    public void HighEndCannotCarryAnInvalidEnemyAcrossAnAllySwitch(string reason)
    {
        var config = Config(true, keepCurrentTarget: true);
        config.TargetSelector.ExcludeIgnoreMarkedTargets = true;
        var calls = new List<ulong>();
        var selector = new TargetSelectorService(config, RecordingTargets(calls), dutyRules: []);
        var boss = Hostile(BossId, BossDataId, new Vector3(15f, 0f, 0f));
        var ally = PartyMember(TankId);
        var initial = BuildFrame(1_000, BossId, [ally, boss], [BossId]);
        var encounter = initial.Encounter with { IsHighEndDuty = true, InCombat = reason != "prepull" };
        Assert.False(selector.TrySelectTarget(initial with { Encounter = encounter }, out _));
        if (reason is "invincible" or "hp" or "ignored" or "friendly")
        {
            var active = BuildFrame(1_200, TankId, [ally, boss], [BossId]);
            Assert.True(selector.TrySelectTarget(active with { Encounter = encounter }, out var attack));
            Assert.Equal(BossId, attack);
        }
        boss = reason switch
        {
            "reused" => boss with { DataId = EnemyDataId },
            "invincible" => boss with { IsInvincible = true },
            "hp" => boss with { CurrentHp = 1 },
            "ignored" => boss with { HasIgnoreMarker = true },
            "friendly" => boss with { IsHostile = false, Category = CombatEntityCategory.Friendly },
            _ => boss
        };
        var heal = BuildFrame(1_400, TankId, reason == "removed" ? [ally] : [ally, boss],
            reason == "unlisted" ? [] : [BossId]) with { Encounter = encounter };
        Assert.False(selector.TrySelectTarget(in heal, out _));
        Assert.False(selector.LastSelectionIsVirtualTarget);
        Assert.Empty(calls);
    }

    [Fact]
    public void VirtualTargetDies_SwitchesImmediately_AndClearsWithoutCallingTryClearTarget()
    {
        var hardSetCalls = new List<ulong>();
        var clearCalls = 0;
        var selector = new TargetSelectorService(
            Config(attackWhileTargetingAlly: true),
            RecordingTargets(hardSetCalls, () => clearCalls++),
            dutyRules: []);

        var enemyA = Hostile(EnemyAId, EnemyDataId, new Vector3(5f, 0f, 0f));
        var enemyB = Hostile(EnemyBId, EnemyDataId, new Vector3(10f, 0f, 0f));

        // 初始选中 EnemyA。
        var frame1 = BuildFrame(1_000, currentTargetId: TankId,
            [PartyMember(TankId), enemyA, enemyB], enemyIds: [EnemyAId, EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame1, out var first));
        Assert.Equal(EnemyAId, first);
        Assert.True(selector.LastSelectionIsVirtualTarget);

        // 仅 16ms 后 EnemyA 死亡：绕过 150ms 节流立刻切到 EnemyB。
        var deadA = enemyA with { IsDead = true, CurrentHp = 0, IsTargetable = false };
        var frame2 = BuildFrame(1_016, currentTargetId: TankId,
            [PartyMember(TankId), deadA, enemyB], enemyIds: [EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame2, out var second));
        Assert.Equal(EnemyBId, second);
        Assert.True(selector.LastSelectionIsVirtualTarget);

        // EnemyB 也死亡：虚拟目标清空，返回 false，绝不调用 TryClearTarget。
        var deadB = enemyB with { IsDead = true, CurrentHp = 0, IsTargetable = false };
        var frame3 = BuildFrame(1_032, currentTargetId: TankId,
            [PartyMember(TankId), deadA, deadB], enemyIds: []);
        Assert.False(selector.TrySelectTarget(in frame3, out var third));
        Assert.Equal(0UL, third);
        Assert.False(selector.LastSelectionIsVirtualTarget);
        Assert.Empty(hardSetCalls);
        Assert.Equal(0, clearCalls);
    }

    [Fact]
    public void KeepCurrentTargetWithAllyMode_AcquiresInitialEnemyHoldsItAndSwitchesOnDeath()
    {
        var calls = new List<ulong>();
        var selector = new TargetSelectorService(
            Config(attackWhileTargetingAlly: true, keepCurrentTarget: true),
            RecordingTargets(calls),
            dutyRules: []);

        var enemyA = Hostile(EnemyAId, EnemyDataId, new Vector3(10f, 0f, 0f));
        var enemyB = Hostile(EnemyBId, EnemyDataId, new Vector3(3f, 0f, 0f));

        // 初始无虚拟目标：选中唯一敌人 EnemyA。
        var frame1 = BuildFrame(1_000, currentTargetId: TankId,
            [PartyMember(TankId), enemyA], enemyIds: [EnemyAId]);
        Assert.True(selector.TrySelectTarget(in frame1, out var first));
        Assert.Equal(EnemyAId, first);
        Assert.True(selector.LastSelectionIsVirtualTarget);

        // 之后出现更近的 EnemyB：因 KeepCurrentTarget 保持锁定 EnemyA。
        var frame2 = BuildFrame(1_200, currentTargetId: TankId,
            [PartyMember(TankId), enemyA, enemyB], enemyIds: [EnemyAId, EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame2, out var second));
        Assert.Equal(EnemyAId, second);
        Assert.True(selector.LastSelectionIsVirtualTarget);

        // EnemyA 死亡后立即释放并改选 EnemyB。
        var deadA = enemyA with { IsDead = true, CurrentHp = 0, IsTargetable = false };
        var frame3 = BuildFrame(1_216, currentTargetId: TankId,
            [PartyMember(TankId), deadA, enemyB], enemyIds: [EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame3, out var third));
        Assert.Equal(EnemyBId, third);
        Assert.True(selector.LastSelectionIsVirtualTarget);
        Assert.Empty(calls);
    }

    [Fact]
    public void MechanicPriorityTarget_AndAoeAdvice_WorkInVirtualModeWithoutHardTargetWrite()
    {
        var calls = new List<ulong>();
        var sink = new EncounterMechanicSink();
        var selector = new TargetSelectorService(
            Config(attackWhileTargetingAlly: true),
            RecordingTargets(calls),
            dutyRules: [],
            priorityTargetSource: sink);

        var nearEnemy = Hostile(EnemyAId, EnemyDataId, new Vector3(4f, 0f, 0f));
        var priorityBoss = Hostile(BossId, BossDataId, new Vector3(14f, 0f, 0f));
        var aoeProvider = DispatchProxyStub.Create<IAoeTargetingProvider>((method, _) => method.Name switch
        {
            nameof(IAoeTargetingProvider.SelectAoeTarget) => new AoeTargetingDecision(BossId, new ActionCatalogKey("test.aoe"), 400.0, 2),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        sink.BeginFrame(10f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = BossId,
            Priority = 100,
        });

        var frame = BuildFrame(1_000, currentTargetId: TankId,
            [PartyMember(TankId), nearEnemy, priorityBoss], enemyIds: [EnemyAId, BossId]);
        Assert.True(selector.TrySelectTarget(in frame, aoeProvider, 1, out var selected, out var aoe));
        Assert.Equal(BossId, selected);
        Assert.True(selector.LastSelectionIsVirtualTarget);
        Assert.False(aoe.IsValid); // 优先目标提前直通时不强改 hard target
        Assert.Empty(calls);

        // 移除优先目标后，带 AoE 提供者时可正常产出 AoE 建议而不修改硬目标。
        sink.BeginFrame(11f);
        var frame2 = BuildFrame(1_200, currentTargetId: TankId,
            [PartyMember(TankId), nearEnemy, priorityBoss], enemyIds: [EnemyAId, BossId]);
        Assert.True(selector.TrySelectTarget(in frame2, aoeProvider, 1, out var selected2, out var aoe2));
        Assert.Equal(EnemyAId, selected2);
        Assert.True(selector.LastSelectionIsVirtualTarget);
        Assert.True(aoe2.IsValid);
        Assert.Equal(BossId, aoe2.ObjectId);
        Assert.Empty(calls);
    }

    [Fact]
    public void CountdownAndPvpAndDeadAlly_RespectSafetyGuards()
    {
        var calls = new List<ulong>();
        var selector = new TargetSelectorService(
            Config(attackWhileTargetingAlly: true),
            RecordingTargets(calls),
            dutyRules: []);

        var enemy = Hostile(EnemyAId, EnemyDataId, new Vector3(5f, 0f, 0f));
        var tank = PartyMember(TankId);

        // 倒计时期间不启用虚拟选敌。
        var countdownFrame = BuildFrame(1_000, currentTargetId: TankId, [tank, enemy], enemyIds: [EnemyAId]) with
        {
            Encounter = new EncounterSnapshot(false, null, 5_000, DutyTerritoryId, 1, DutyState.InProgress, 1, false, false, false, null),
        };
        Assert.False(selector.TrySelectTarget(in countdownFrame, out _));
        Assert.False(selector.LastSelectionIsVirtualTarget);

        // PvP 中不启用虚拟选敌。
        var pvpFrame = BuildFrame(1_100, currentTargetId: TankId, [tank, enemy], enemyIds: [EnemyAId]) with
        {
            Encounter = new EncounterSnapshot(true, 10_000, null, DutyTerritoryId, 1, DutyState.InProgress, 1, true, false, false, null),
        };
        Assert.False(selector.TrySelectTarget(in pvpFrame, out _));
        Assert.False(selector.LastSelectionIsVirtualTarget);

        // 死亡队友（手柄选中待复活）仍视为友方硬目标，保留硬目标同时可对敌输出。
        var deadTank = tank with { IsDead = true, CurrentHp = 0 };
        var deadAllyFrame = BuildFrame(1_200, currentTargetId: TankId, [deadTank, enemy], enemyIds: [EnemyAId]);
        Assert.True(selector.TrySelectTarget(in deadAllyFrame, out var selected));
        Assert.Equal(EnemyAId, selected);
        Assert.True(selector.LastSelectionIsVirtualTarget);
        Assert.Empty(calls);
    }

    [Fact]
    public void ActionTargetResolver_AndCustomHotkeyResolver_KeepVirtualEnemyAndRealAllyDistinct()
    {
        var tank = PartyMember(TankId);
        var enemy = Hostile(EnemyAId, EnemyDataId, new Vector3(5f, 0f, 0f));

        // 供 ACR 消费的帧将 CurrentTarget 设为虚拟敌方目标 EnemyA。
        var virtualFrame = BuildFrame(1_000, currentTargetId: EnemyAId, [tank, enemy], enemyIds: [EnemyAId]);
        var hostileResolved = ActionTargetResolver.Resolve(in virtualFrame, ActionTarget.CurrentTarget);
        Assert.True(hostileResolved.Succeeded);
        Assert.Equal(EnemyAId, hostileResolved.Target!.Value.ObjectId);
        Assert.Equal(TargetAdmission.Admitted, HostileTargetAdmission.Check(
            new ActionStateSnapshot(new ActionCatalogKey("test.attack"), Availability.Available, EnemyDataId, EnemyDataId, true, true, 0, 0, null, null, null, null, null, null, null, ActionTargetCompatibility.Hostile),
            in virtualFrame,
            hostileResolved.Target));

        // 队友治疗显式传 ObjectId 或 PartySlot，仍精准解析为队友 TankId。
        var healById = ActionTargetResolver.Resolve(in virtualFrame, ActionTarget.ForObjectId(TankId));
        var healBySlot = ActionTargetResolver.Resolve(in virtualFrame, ActionTarget.ForPartySlot(2));
        Assert.True(healById.Succeeded);
        Assert.Equal(TankId, healById.Target!.Value.ObjectId);
        Assert.True(healBySlot.Succeeded);
        Assert.Equal(TankId, healBySlot.Target!.Value.ObjectId);

        // 自定义热键使用恢复后的真实硬目标帧（TankId），CurrentTarget 与 Default 治疗热键均指向队友 TankId。
        var realFrame = BuildFrame(1_000, currentTargetId: TankId, [tank, enemy], enemyIds: [EnemyAId]);
        var healInfo = new ActionTargetInfo(
            CanTargetSelf: true,
            CanTargetParty: true,
            CanTargetAlly: true,
            CanTargetHostile: false,
            CanTargetDead: false,
            TargetArea: false,
            IsGcd: true);
        var hotkeyCurrent = new CustomHotkeyDefinition("hk-heal-current", 120, "Cure", CustomHotkeyTargetKind.CurrentTarget);
        var hotkeyDefault = new CustomHotkeyDefinition("hk-heal-default", 120, "Cure", CustomHotkeyTargetKind.Default);
        var resolvedCurrent = CustomHotkeyTargetResolver.Resolve(in realFrame, hotkeyCurrent, healInfo, null, null);
        var resolvedDefault = CustomHotkeyTargetResolver.Resolve(in realFrame, hotkeyDefault, healInfo, null, null);
        Assert.True(resolvedCurrent.Succeeded);
        Assert.Equal(TankId, resolvedCurrent.Target!.Value.ObjectId);
        Assert.True(resolvedDefault.Succeeded);
        Assert.Equal(TankId, resolvedDefault.Target!.Value.ObjectId);
    }

    private static Configuration Config(bool attackWhileTargetingAlly, bool keepCurrentTarget = false) =>
        new()
        {
            TargetSelector = new TargetSelectorSettings
            {
                Enabled = true,
                KeepCurrentTarget = keepCurrentTarget,
                AttackEnemiesWhileTargetingAlly = attackWhileTargetingAlly,
                Priority = TargetSelectorPriority.Nearest,
            }
        };

    private static IMemApiTarget RecordingTargets(List<ulong> hardSetCalls, Action? onClear = null) =>
        DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                Record(hardSetCalls, args?[0] is ulong id ? id : 0UL),
            nameof(IMemApiTarget.TryClearTarget) => InvokeClear(onClear),
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private static bool Record(List<ulong> list, ulong id)
    {
        list.Add(id);
        return true;
    }

    private static bool InvokeClear(Action? onClear)
    {
        onClear?.Invoke();
        return true;
    }

    private static CombatFrame BuildFrame(
        long sampledAtMs,
        ulong? currentTargetId,
        EntitySnapshot[] entities,
        ulong[] enemyIds)
    {
        var enemyList = new EnemyListEntry[enemyIds.Length];
        for (var i = 0; i < enemyIds.Length; i++)
            enemyList[i] = new EnemyListEntry(enemyIds[i], 100);

        return default(CombatFrame) with
        {
            Header = new CombatFrameHeader(sampledAtMs, DutyTerritoryId, 1),
            Player = new PlayerSnapshot(
                PlayerId, JobId.WhiteMage, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: currentTargetId)
            {
                HitboxRadiusYalms = 0.5f,
            },
            CurrentTarget = new CurrentTargetSnapshot(currentTargetId),
            Encounter = new EncounterSnapshot(true, sampledAtMs, null, DutyTerritoryId, 1, DutyState.InProgress, 1, false, false, false, null),
            EnemyList = new EnemyListSnapshot(Availability.Available, enemyList),
            Party = new PartyMemberSnapshot[]
            {
                new(1, PlayerId, JobId.WhiteMage, 100, 100_000, 100_000, 10_000, 10_000, IsDead: false),
                new(2, TankId, JobId.Paladin, 100, 150_000, 150_000, 10_000, 10_000, IsDead: false),
                new(3, DpsAllyId, JobId.Dragoon, 100, 100_000, 100_000, 10_000, 10_000, IsDead: false),
            },
            Entities = entities,
        };
    }

    private static EntitySnapshot PartyMember(ulong objectId) =>
        new(
            objectId, 0, CombatEntityCategory.PartyMember, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: false, IsDead: false, InCombat: true,
            100_000, 100_000, 0, 0, null)
        {
            IsPlayerCharacter = true,
        };

    private static EntitySnapshot FriendlyNpc(ulong objectId) =>
        new(
            objectId, 500, CombatEntityCategory.Friendly, new Vector3(3f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: false, IsDead: false, InCombat: true,
            100_000, 100_000, 0, 0, null);

    private static EntitySnapshot Hostile(ulong objectId, uint dataId, Vector3 pos) =>
        new(
            objectId, dataId, CombatEntityCategory.Hostile, pos, 1f, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            500_000, 500_000, 0, 0, null);
}
